# GPU runtimes: CUDA and Vulkan

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** CUDA and Vulkan are two different ways for a program to run computations on a graphics card
> (GPU); whisper.cpp is compiled once per way (plus once for the CPU), and Earshot picks, once per process, the
> first build that loads on the user's machine.

## The problem it solves

Whisper runs several times faster on a dedicated GPU than on an integrated one (README, 8-minute meeting: ~9 min on an Intel UHD, 71 s on an RTX 3070 with Vulkan, 37 s with CUDA). But "the GPU"
is not one thing:

- GPUs come from NVIDIA, AMD and Intel, with different instruction sets and drivers;
- a program does not talk to the GPU directly; it goes through a **compute API** offered by the driver;
- a laptop may have **two** GPUs.

Earshot must run on all of them, as fast as each allows, without asking the user to install SDKs.

## Analogy

> 💡 **Analogy.** The GPU is a factory with thousands of workers; the compute API is the language you give orders
> in. **CUDA** is the factory's own native language: only NVIDIA factories speak it, and orders in it are executed
> most efficiently. **Vulkan** is a standard language every modern factory understands: slightly less efficient,
> but works anywhere. The **CPU** build is doing the work yourself in the office. Where it stops working: you can
> speak several languages, but a process loads only one whisper.cpp build, and keeps it.

## How it works

### The APIs

| | CUDA | Vulkan |
|---|---|---|
| By | NVIDIA | Khronos Group (open standard) |
| GPUs | NVIDIA only | NVIDIA, AMD, Intel (any modern GPU) |
| Needs | NVIDIA driver (`nvcuda.dll`) + CUDA runtime (`cudart`) + math libraries (cuBLAS) | only the GPU driver (installed with any GPU) |
| Speed for Whisper on NVIDIA | fastest (37 s in the README test) | about 2× slower (71 s) |
| In Earshot | optional download (`earshot gpu install`, ~550 MB) | shipped in `earshot.exe` |

**cuBLAS** is NVIDIA's library of fast matrix operations (BLAS = Basic Linear Algebra Subprograms): exactly what
neural-network inference is made of ([Neural network inference](neural-network-inference.md)).

### One build per backend

whisper.cpp (through its tensor library ggml) has a **backend** per API. Whisper.net packages each build separately,
as `runtimes/<backend>/win-x64/whisper.dll` plus `ggml-*.dll`:

```
earshot.exe (extracted content)
└── runtimes/
    ├── cpu/win-x64/whisper.dll, ggml-*.dll          ← Whisper.net.Runtime
    └── vulkan/win-x64/whisper.dll, ggml-*.dll       ← Whisper.net.Runtime.Vulkan

%LOCALAPPDATA%\Earshot\models\cuda\                    ← "earshot gpu install"
└── runtimes/cuda/win-x64/
    ├── whisper.dll, ggml-*.dll (CUDA build)
    └── cudart64_13.dll, cublas64_13.dll, cublasLt64_13.dll   ← NVIDIA redistributables
```

### Choosing, once per process

A native DLL, once loaded into a process, cannot be swapped for another of the same name. So the choice is made
**once**, at the first model load:

```mermaid
flowchart TD
    A["Model.Runtimes = Cuda, Vulkan, Cpu"] --> B{"CUDA folder installed?"}
    B -- yes --> C{"load cudart, cublasLt, cublas<br/>by full path"}
    C -- ok --> D["LibraryPath → models\cuda"]
    C -- fails --> E["warn: 'Using the next runtime'"]
    B -- no --> E
    D --> F["Whisper.net tries Cuda"]
    E --> F
    F -- loads --> Z[Cuda]
    F -- fails --> G[tries Vulkan]
    G -- loads --> Y[Vulkan]
    G -- fails --> H["tries Cpu (always appended last)"]
    H --> X[Cpu]
```

The `Cpu` entry is always added at the end by `WhisperTranscriber.ConfigureRuntime`, so a machine with no usable
GPU still transcribes. `Model.Runtimes` also accepts `Cuda12` (an older CUDA build) and `CpuNoAvx` (for processors
without AVX instructions), as listed in `ConfigValidator`.

Why load NVIDIA's DLLs **by full path** first (`CudaRuntime.Prepare`)? Windows looks for a DLL requested *by
name* in a fixed list of folders (the program's folder, system folders, `PATH`...), and the models folder is not
in it. But a DLL already loaded in the process is found by name. Loading them first by full path makes the CUDA
build of `whisper.dll` find them. See [P/Invoke](p-invoke.md).

### Integrated vs dedicated GPU

| | Integrated (iGPU) | Dedicated (dGPU) |
|---|---|---|
| Example | Intel UHD Graphics, AMD Radeon Vega | NVIDIA GeForce RTX 3070 |
| Memory | shares system RAM (**UMA**, unified memory architecture) | its own fast VRAM |
| Speed for Whisper | slow (~9 min in the README test) | fast (71 s Vulkan, 37 s CUDA) |
| Listed by Vulkan | often first (device 0) | often second |

Vulkan's device list says `uma: 1` for integrated GPUs. Earshot reads it from whisper.cpp's log and, if device 0 is
integrated and a dedicated GPU exists, reloads the model on the dedicated one (`GpuDevices.PreferredIndex`,
`WhisperTranscriber.ResolveGpuDevice`). CUDA only lists NVIDIA GPUs, so with CUDA device 0 is already dedicated.

### Flash attention

The attention layers of a transformer compute a large matrix of "how much each position looks at each other". A
straightforward implementation writes that matrix to GPU memory and reads it back. **Flash attention** computes it
in small tiles that stay in the GPU's fast on-chip memory: the same result, less memory traffic, faster. Earshot
turns it on by default on the GPU (`Model.FlashAttention`, *"faster, same text"*).

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`WhisperTranscriber.ConfigureRuntime`](../03-modules/core-transcription.md#configureruntime-runtime-order-once-per-process) | Sets the runtime order (once per process), appends CPU, hooks whisper.cpp's log. |
| [`WhisperTranscriber.ResolveGpuDevice`](../03-modules/core-transcription.md#resolvegpudevice-dedicated-vs-integrated-gpu) | Moves the model to the dedicated GPU. |
| [`GpuDevices`](../03-modules/core-transcription.md#gpudevice-and-gpudevices) | Parses `ggml_vulkan: ... uma:` and CUDA `Device N:` log lines. |
| [`CudaRuntime`](../03-modules/core-transcription.md#cudaruntime-and-package) | Downloads (pinned SHA-256), installs, prepares and removes the CUDA runtime. |
| [`ModelLoadLog`](../03-modules/core-transcription.md#modelloadlog) | Logs `Loaded model ... on runtime Vulkan (NVIDIA ...)`; read by `earshot gpu`. |
| `GpuCommands` ([CLI](../03-modules/cli-program-and-commands.md)) | `earshot gpu`, `gpu install`, `gpu remove`. |
| `Earshot.Cli.csproj` | Ships the CPU and Vulkan runtimes; CUDA only with `-p:EarshotCuda=true`. |
| [Diarization](../03-modules/core-diarization.md) | Runs on the CPU only (`Provider = "cpu"`), leaving the GPU to Whisper. |

## 🧪 Try it

> 🧪 **Try it.** See what Windows knows about your GPUs, and whether the NVIDIA driver (needed for CUDA) is present:
>
> ```powershell
> Get-CimInstance Win32_VideoController | Select-Object Name, AdapterRAM, DriverVersion
> Test-Path "$env:WINDIR\System32\nvcuda.dll"      # True = NVIDIA driver with CUDA support
> ```
>
> (`AdapterRAM` is a 32-bit field and caps at 4 GB; it is only indicative.) The order Windows lists the adapters
> in is often the order Vulkan uses too: if the integrated GPU comes first, that is the case `GpuDevices.PreferredIndex`
> handles. `earshot gpu` shows the runtime and GPU Earshot used last (it reads the log line
> `Loaded model ... on runtime ...`).

## Going deeper

- 📚 [NVIDIA CUDA documentation](https://docs.nvidia.com/cuda/)
- 📚 [cuBLAS](https://docs.nvidia.com/cuda/cublas/)
- 📚 [Vulkan (Khronos)](https://www.vulkan.org/)
- 📚 [whisper.cpp: GPU support](https://github.com/ggml-org/whisper.cpp)
- 📚 [Whisper.net runtimes](https://github.com/sandrohanea/whisper.net)
- 📚 [Microsoft Learn: Dynamic-link library search order](https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order)
- 📚 [FlashAttention paper](https://arxiv.org/abs/2205.14135)

## Self-check

1. Why does Earshot ship Vulkan but not CUDA?
   <details><summary>Answer</summary>Vulkan works on any modern GPU with just the driver. CUDA only helps NVIDIA GPUs and needs ~550 MB of NVIDIA libraries, too big to ship to everyone; it is an optional download.</details>
2. Why does changing `Model.Runtimes` need a restart?
   <details><summary>Answer</summary>The native whisper library is loaded once per process; the runtime order is applied only before that first load.</details>
3. What does `uma: 1` in whisper.cpp's Vulkan log mean, and what does Earshot do with it?
   <details><summary>Answer</summary>Unified memory: an integrated GPU sharing system RAM. If device 0 is integrated and a dedicated GPU exists, Earshot reloads the model on the dedicated one.</details>
4. Why does `CudaRuntime.Prepare` load `cudart64_13.dll` by full path?
   <details><summary>Answer</summary>The CUDA build of whisper.dll asks for it by name, and the models folder is not in Windows' DLL search path. A DLL already loaded in the process is found by name.</details>
5. What happens on a PC with no GPU at all?
   <details><summary>Answer</summary>CUDA and Vulkan fail to load and the CPU build (always appended last) is used.</details>
