# Runtimes de GPU: CUDA e Vulkan

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** CUDA e Vulkan são dois jeitos diferentes de um programa rodar cálculos numa placa de vídeo
> (GPU); o whisper.cpp é compilado uma vez para cada jeito (e mais uma vez para a CPU), e o Earshot escolhe, uma vez
> por processo, o primeiro build que carrega na máquina do usuário.

## O problema que resolve

O Whisper roda várias vezes mais rápido numa GPU dedicada do que numa integrada (README, reunião de 8 minutos: ~9 min numa Intel UHD, 71 s numa RTX 3070 com Vulkan, 37 s com CUDA). Mas "a GPU"
não é uma coisa só:

- as GPUs vêm da NVIDIA, da AMD e da Intel, com conjuntos de instruções e drivers diferentes;
- um programa não conversa com a GPU diretamente; ele passa por uma **API de computação** oferecida pelo driver;
- um notebook pode ter **duas** GPUs.

O Earshot precisa rodar em todas elas, o mais rápido que cada uma permitir, sem pedir ao usuário para instalar SDKs.

## Analogia

> 💡 **Analogia.** A GPU é uma fábrica com milhares de operários; a API de computação é a língua em que você dá as
> ordens. **CUDA** é a língua nativa da própria fábrica: só as fábricas da NVIDIA a falam, e as ordens nela são
> executadas com a máxima eficiência. **Vulkan** é uma língua padrão que toda fábrica moderna entende: um pouco menos
> eficiente, mas funciona em qualquer lugar. O build de **CPU** é fazer o trabalho você mesmo, no escritório. Onde a
> analogia falha: você pode falar várias línguas, mas um processo carrega só um build do whisper.cpp, e fica com ele.

## Como funciona

### As APIs

| | CUDA | Vulkan |
|---|---|---|
| De | NVIDIA | Khronos Group (padrão aberto) |
| GPUs | Só NVIDIA | NVIDIA, AMD, Intel (qualquer GPU moderna) |
| Precisa de | Driver NVIDIA (`nvcuda.dll`) + runtime CUDA (`cudart`) + bibliotecas matemáticas (cuBLAS) | só o driver da GPU (instalado com qualquer GPU) |
| Velocidade do Whisper numa NVIDIA | a mais rápida (37 s no teste do README) | cerca de 2× mais lento (71 s) |
| No Earshot | download opcional (`earshot gpu install`, ~550 MB) | vem dentro do `earshot.exe` |

**cuBLAS** é a biblioteca de operações rápidas com matrizes da NVIDIA (BLAS = Basic Linear Algebra Subprograms):
exatamente aquilo de que a inferência de redes neurais é feita ([Inferência de redes neurais](neural-network-inference.md)).

### Um build por backend

O whisper.cpp (por meio da sua biblioteca de tensores, a ggml) tem um **backend** por API. O Whisper.net empacota
cada build separadamente, como `runtimes/<backend>/win-x64/whisper.dll` mais `ggml-*.dll`:

```
earshot.exe (extracted content)
└── runtimes/
    ├── cpu/win-x64/whisper.dll, ggml-*.dll          ← Whisper.net.Runtime
    └── vulkan/win-x64/whisper.dll, ggml-*.dll       ← Whisper.net.Runtime.Vulkan

%LOCALAPPDATA%\Earshot\models\cuda\                    ← "earshot gpu install"
└── runtimes/cuda/win-x64/
    ├── whisper.dll, ggml-*.dll (CUDA build)
    └── cudart64_13.dll, cublas64_13.dll, cublasLt64_13.dll   ← redistribuíveis da NVIDIA
```

### Escolhendo, uma vez por processo

Uma DLL nativa, depois de carregada num processo, não pode ser trocada por outra de mesmo nome. Então a escolha é
feita **uma vez**, no primeiro carregamento do modelo:

```mermaid
flowchart TD
    A["Model.Runtimes = Cuda, Vulkan, Cpu"] --> B{"pasta CUDA instalada?"}
    B -- sim --> C{"carrega cudart, cublasLt, cublas<br/>pelo caminho completo"}
    C -- ok --> D["LibraryPath → models\cuda"]
    C -- falha --> E["aviso: 'Using the next runtime'"]
    B -- não --> E
    D --> F["Whisper.net tenta Cuda"]
    E --> F
    F -- carrega --> Z[Cuda]
    F -- falha --> G[tenta Vulkan]
    G -- carrega --> Y[Vulkan]
    G -- falha --> H["tenta Cpu (sempre acrescentado por último)"]
    H --> X[Cpu]
```

A entrada `Cpu` é sempre acrescentada no fim por `WhisperTranscriber.ConfigureRuntime`, para que uma máquina sem GPU
utilizável ainda transcreva. `Model.Runtimes` também aceita `Cuda12` (um build CUDA mais antigo) e `CpuNoAvx` (para
processadores sem instruções AVX), conforme listado em `ConfigValidator`.

Por que carregar as DLLs da NVIDIA **pelo caminho completo** primeiro (`CudaRuntime.Prepare`)? O Windows procura uma
DLL pedida *pelo nome* numa lista fixa de pastas (a pasta do programa, as pastas do sistema, o `PATH`...), e a pasta
de modelos não está nela. Mas uma DLL já carregada no processo é encontrada pelo nome. Carregá-las primeiro pelo
caminho completo faz o build CUDA da `whisper.dll` encontrá-las. Veja [P/Invoke](p-invoke.md).

### GPU integrada vs. dedicada

| | Integrada (iGPU) | Dedicada (dGPU) |
|---|---|---|
| Exemplo | Intel UHD Graphics, AMD Radeon Vega | NVIDIA GeForce RTX 3070 |
| Memória | compartilha a RAM do sistema (**UMA**, unified memory architecture, arquitetura de memória unificada) | VRAM própria e rápida |
| Velocidade do Whisper | lenta (~9 min no teste do README) | rápida (71 s com Vulkan, 37 s com CUDA) |
| Listada pelo Vulkan | muitas vezes em primeiro (dispositivo 0) | muitas vezes em segundo |

A lista de dispositivos do Vulkan diz `uma: 1` para GPUs integradas. O Earshot lê isso do log do whisper.cpp e, se o
dispositivo 0 for integrado e existir uma GPU dedicada, recarrega o modelo na dedicada (`GpuDevices.PreferredIndex`,
`WhisperTranscriber.ResolveGpuDevice`). O CUDA só lista GPUs NVIDIA, então, com CUDA, o dispositivo 0 já é dedicado.

### Flash attention

As camadas de atenção de um transformer calculam uma grande matriz de "quanto cada posição olha para cada outra".
Uma implementação direta escreve essa matriz na memória da GPU e a lê de volta. O **flash attention** a calcula em
pequenos blocos que ficam na memória rápida dentro do chip da GPU: o mesmo resultado, menos tráfego de memória, mais
velocidade. O Earshot o liga por padrão na GPU (`Model.FlashAttention`, *"faster, same text"*, mais rápido, mesmo
texto).

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`WhisperTranscriber.ConfigureRuntime`](../03-modules/core-transcription.md#configureruntime-ordem-dos-runtimes-uma-vez-por-processo) | Define a ordem dos runtimes (uma vez por processo), acrescenta a CPU, conecta-se ao log do whisper.cpp. |
| [`WhisperTranscriber.ResolveGpuDevice`](../03-modules/core-transcription.md#resolvegpudevice-gpu-dedicada-vs-integrada) | Move o modelo para a GPU dedicada. |
| [`GpuDevices`](../03-modules/core-transcription.md#gpudevice-e-gpudevices) | Interpreta as linhas de log `ggml_vulkan: ... uma:` e `Device N:` do CUDA. |
| [`CudaRuntime`](../03-modules/core-transcription.md#cudaruntime-e-package) | Baixa (com SHA-256 fixado no código), instala, prepara e remove o runtime CUDA. |
| [`ModelLoadLog`](../03-modules/core-transcription.md#modelloadlog) | Registra `Loaded model ... on runtime Vulkan (NVIDIA ...)` no log; lido pelo `earshot gpu`. |
| `GpuCommands` ([CLI](../03-modules/cli-program-and-commands.md)) | `earshot gpu`, `gpu install`, `gpu remove`. |
| `Earshot.Cli.csproj` | Inclui os runtimes de CPU e Vulkan; o CUDA só com `-p:EarshotCuda=true`. |
| [Diarização](../03-modules/core-diarization.md) | Roda só na CPU (`Provider = "cpu"`), deixando a GPU para o Whisper. |

## 🧪 Experimente

> 🧪 **Experimente.** Veja o que o Windows sabe sobre as suas GPUs, e se o driver NVIDIA (necessário para o CUDA)
> está presente:
>
> ```powershell
> Get-CimInstance Win32_VideoController | Select-Object Name, AdapterRAM, DriverVersion
> Test-Path "$env:WINDIR\System32\nvcuda.dll"      # True = NVIDIA driver with CUDA support
> ```
>
> (`AdapterRAM` é um campo de 32 bits e para em 4 GB; serve só como indicação.) A ordem em que o Windows lista os
> adaptadores muitas vezes também é a ordem que o Vulkan usa: se a GPU integrada vier primeiro, é o caso que
> `GpuDevices.PreferredIndex` trata. `earshot gpu` mostra o runtime e a GPU que o Earshot usou por último (ele lê a
> linha de log `Loaded model ... on runtime ...`).

## Para ir mais fundo

- 📚 [Documentação do NVIDIA CUDA](https://docs.nvidia.com/cuda/)
- 📚 [cuBLAS](https://docs.nvidia.com/cuda/cublas/)
- 📚 [Vulkan (Khronos)](https://www.vulkan.org/)
- 📚 [whisper.cpp: suporte a GPU](https://github.com/ggml-org/whisper.cpp)
- 📚 [Runtimes do Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Microsoft Learn: ordem de pesquisa de bibliotecas de vínculo dinâmico](https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order)
- 📚 [Artigo do FlashAttention](https://arxiv.org/abs/2205.14135)

## Autoavaliação

1. Por que o Earshot inclui o Vulkan, mas não o CUDA?
   <details><summary>Resposta</summary>O Vulkan funciona em qualquer GPU moderna só com o driver. O CUDA só ajuda GPUs NVIDIA e precisa de ~550 MB de bibliotecas da NVIDIA, grande demais para mandar para todo mundo; é um download opcional.</details>
2. Por que mudar `Model.Runtimes` exige reiniciar?
   <details><summary>Resposta</summary>A biblioteca nativa do whisper é carregada uma vez por processo; a ordem dos runtimes só é aplicada antes desse primeiro carregamento.</details>
3. O que significa `uma: 1` no log Vulkan do whisper.cpp, e o que o Earshot faz com isso?
   <details><summary>Resposta</summary>Memória unificada: uma GPU integrada que compartilha a RAM do sistema. Se o dispositivo 0 for integrado e existir uma GPU dedicada, o Earshot recarrega o modelo na dedicada.</details>
4. Por que `CudaRuntime.Prepare` carrega a `cudart64_13.dll` pelo caminho completo?
   <details><summary>Resposta</summary>O build CUDA da whisper.dll a pede pelo nome, e a pasta de modelos não está no caminho de pesquisa de DLLs do Windows. Uma DLL já carregada no processo é encontrada pelo nome.</details>
5. O que acontece num PC sem GPU nenhuma?
   <details><summary>Resposta</summary>O CUDA e o Vulkan não conseguem carregar e o build de CPU (sempre acrescentado por último) é usado.</details>
