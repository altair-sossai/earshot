# Neural network inference

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** *inference* is running an already-trained neural network on new input (a stretch of audio)
> to get its output (text, a speech probability, a voice print): no learning happens, it is "just" a long fixed
> sequence of multiplications and additions with numbers stored in the model file.

## The problem it solves

Earshot needs to turn sound into text, find speech, and tell voices apart. Nobody can write those rules by hand
("if the energy at 700 Hz rises while...") well enough. Instead, researchers **trained** neural networks on huge
amounts of labelled audio. Training is done once, elsewhere, on big machines. Earshot only does the second half:
**load the trained numbers and apply them** to the user's meeting, locally.

## Analogy

> 💡 **Analogy.** A trained model is like a very long recipe whose quantities were tuned by millions of trials.
> Inference is cooking from that recipe: you do not change the quantities, you just follow the steps with new
> ingredients. The recipe book is the model file (`ggml-large-v3-q5_0.bin`). Where it stops working: a recipe is
> readable; a model's "steps" are billions of numbers nobody can read one by one.

## How it works

### Layers, weights, tensors

A neural network is a chain of **layers**. Each layer takes a list (or grid) of numbers and outputs another, by
multiplying with its **weights** (numbers learned in training), adding **biases**, and applying a simple
non-linear function. Multi-dimensional arrays of numbers are called **tensors**.

The core operation, repeated billions of times, is the **matrix multiplication**:

```
output[i] = Σ_j weight[i, j] · input[j]  + bias[i]
```

*Worked example* (*illustrative* numbers, a layer with 2 inputs and 2 outputs):

```
input  = [0.5, -1.0]
weight = [[ 0.2, 0.4],
          [-0.3, 0.1]]
bias   = [0.1, 0.0]

output = [0.2·0.5 + 0.4·(−1.0) + 0.1,  −0.3·0.5 + 0.1·(−1.0) + 0.0]
       = [−0.2, −0.25]
then ReLU (negative → 0) = [0, 0]
```

Whisper `large-v3` has about 1.55 billion such weights. Each transcribed chunk runs its encoder once and its
decoder once **per token** written ([Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).

### Why GPUs help

Matrix multiplication is the same simple operation on thousands of independent numbers: ideal for a **GPU**, which
has thousands of small cores and very fast memory. The same model on the same audio, measured in the README
(8-minute meeting, `large-v3-q5_0`): ~9 min on an integrated GPU, 71 s on an RTX 3070 with Vulkan, 37 s with CUDA.
See [GPU runtimes: CUDA and Vulkan](gpu-runtimes-cuda-vulkan.md).

### Runtimes and model formats

A model file is just numbers plus a description of the layers. A **runtime** (inference engine) reads it and runs
the computation on some hardware. Earshot uses two engines, with two file formats:

| Engine | Format | Models in Earshot | Hardware in Earshot |
|---|---|---|---|
| **whisper.cpp** (on the **ggml** tensor library), through **Whisper.net** | ggml `.bin` | Whisper, Silero VAD | CUDA, Vulkan or CPU |
| **sherpa-onnx** (on **ONNX Runtime**) | `.onnx` | pyannote segmentation, WeSpeaker embedding | CPU only (`Provider = "cpu"`) |
| **llama.cpp** (also ggml) | `.gguf` | local language model for meeting details | see [Language models](../02-fundamentals/05-language-models-local-and-api.md) |

**ONNX** (Open Neural Network Exchange) is a portable file format: a model trained in PyTorch can be exported to
`.onnx` and run by ONNX Runtime in C++, C#, Python... **ggml** files are whisper.cpp's / llama.cpp's own format,
designed to be memory-mapped and to hold quantized weights ([Model quantization](model-quantization.md)).

### The cost of loading

Loading a model means reading hundreds of MB to GB from disk and, on a GPU, copying them into GPU memory. That is
why Earshot:

- keeps one `WhisperFactory` per transcriber and reuses it for every chunk of every track of the meeting;
- loads **only one Whisper model at a time** (the live pass stops before the final one);
- reuses one sherpa-onnx `OfflineSpeakerDiarization` for every window, calling `SetConfig` instead of re-creating it.

### Native code in a .NET program

These engines are C/C++ libraries (`whisper.dll`, sherpa-onnx's native DLLs...). The .NET wrappers call them through
[P/Invoke](p-invoke.md). Consequences visible in Earshot's code:

- objects hold **native memory** that the garbage collector does not see: they must be disposed
  (`WhisperFactory`, `WhisperProcessor`, `OfflineSpeakerDiarization`, `SpeakerEmbeddingExtractor` are all disposed);
- a managed callback handed to native code must be kept alive (`GC.KeepAlive(callback)` in
  `SherpaSpeakerDiarizer.DiarizeWindow`);
- a native call usually **cannot be cancelled** half-way: a diarization window in progress runs to the end
  (`LiveTranscription.StopAsync` does not wait for it).

```mermaid
flowchart LR
    A["C# WhisperTranscriber"] -->|P/Invoke| B["whisper.dll<br/>(CUDA / Vulkan / CPU build)"]
    B --> C["ggml backend"]
    C --> D["GPU or CPU"]
    E["C# SherpaSpeakerDiarizer"] -->|P/Invoke| F["sherpa-onnx native"]
    F --> G["ONNX Runtime"]
    G --> H["CPU"]
```

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Loads Whisper with Whisper.net; picks runtime and GPU; runs inference chunk by chunk. |
| [`WhisperTranscriber.CreateVadProcessor`](../03-modules/core-transcription.md#createvadprocessor) | Silero VAD inference through whisper.cpp. |
| [`SherpaSpeakerDiarizer`](../03-modules/core-diarization.md#sherpaspeakerdiarizer) | Segmentation + embedding inference with sherpa-onnx, CPU threads from `SherpaThreads`. |
| [`SherpaVoiceEmbedder`](../03-modules/core-diarization.md#ivoiceembedder-and-sherpavoiceembedder) | One voice print = one inference of the WeSpeaker model on chosen stretches. |
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-and-modelcatalog) | Where the model files (weights) are. |
| [`CudaRuntime`](../03-modules/core-transcription.md#cudaruntime-and-package) | Installs the CUDA build of the inference library. |

## 🧪 Try it

> 🧪 **Try it.** Write the smallest possible "network" (one layer, as in the worked example) and time a matrix
> multiplication the size of one of Whisper's layers. Save as `infer.cs` and run `dotnet run infer.cs`:
>
> ```csharp
> using System.Diagnostics;
>
> float[] input = [0.5f, -1.0f];
> float[,] weight = { { 0.2f, 0.4f }, { -0.3f, 0.1f } };
> float[] bias = [0.1f, 0.0f];
> var output = new float[2];
> for (var i = 0; i < 2; i++)
> {
>     var sum = bias[i];
>     for (var j = 0; j < 2; j++) sum += weight[i, j] * input[j];
>     output[i] = Math.Max(0, sum);                       // ReLU
> }
> Console.WriteLine($"[{output[0]}, {output[1]}]");
>
> // One 1280 x 1280 layer applied to 1500 positions (illustrative size, close to Whisper large's width).
> const int n = 1280, positions = 1500;
> var w = new float[n * n]; var x = new float[n]; var y = new float[n];
> var sw = Stopwatch.StartNew();
> for (var p = 0; p < positions; p++)
>     for (var i = 0; i < n; i++)
>     {
>         float s = 0;
>         for (var j = 0; j < n; j++) s += w[i * n + j] * x[j];
>         y[i] = s;
>     }
> Console.WriteLine($"{(double)n * n * positions / 1e9:0.0} billion multiply-adds in {sw.ElapsedMilliseconds} ms on one CPU core");
> ```
>
> A whole Whisper encoder pass is dozens of such layers; a GPU does this hundreds of times faster.

## Going deeper

- 📚 [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and [ggml](https://github.com/ggml-org/ggml)
- 📚 [ONNX](https://onnx.ai/) and [ONNX Runtime](https://onnxruntime.ai/docs/)
- 📚 [sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/index.html)
- 📚 [Microsoft Learn: AI on Windows](https://learn.microsoft.com/en-us/windows/ai/)
- 📚 [3Blue1Brown: Neural networks (video series)](https://www.3blue1brown.com/topics/neural-networks)

## Self-check

1. What is the difference between training and inference? Which one does Earshot do?
   <details><summary>Answer</summary>Training adjusts the weights from labelled data; inference applies fixed, trained weights to new input. Earshot only does inference, locally.</details>
2. Why does a GPU speed up Whisper so much?
   <details><summary>Answer</summary>Inference is mostly huge matrix multiplications: the same simple operation on many independent numbers, which a GPU's thousands of cores and fast memory do in parallel.</details>
3. Name the two inference engines Earshot uses for speech and their model formats.
   <details><summary>Answer</summary>whisper.cpp (ggml `.bin`) for Whisper and Silero VAD; sherpa-onnx with ONNX Runtime (`.onnx`) for segmentation and speaker embeddings.</details>
4. Why must `WhisperFactory` and `OfflineSpeakerDiarization` be disposed?
   <details><summary>Answer</summary>They hold native memory (model weights, possibly on the GPU) that the .NET garbage collector does not track.</details>
5. Why can a diarization window in progress not be cancelled?
   <details><summary>Answer</summary>It is one blocking native call into sherpa-onnx with no cancel hook; Earshot can only check the cancellation token between windows.</details>
