# Inferência de redes neurais

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** *inferência* é rodar uma rede neural já treinada sobre uma entrada nova (um trecho de áudio) para
> obter a sua saída (texto, uma probabilidade de fala, uma impressão de voz): nenhum aprendizado acontece, é "só" uma
> longa sequência fixa de multiplicações e somas com números guardados no arquivo do modelo.

## O problema que resolve

O Earshot precisa transformar som em texto, encontrar fala e distinguir vozes. Ninguém consegue escrever essas regras
à mão ("se a energia em 700 Hz sobe enquanto...") bem o bastante. Em vez disso, pesquisadores **treinaram** redes
neurais com quantidades enormes de áudio rotulado. O treinamento é feito uma vez, em outro lugar, em máquinas grandes.
O Earshot só faz a segunda metade: **carregar os números treinados e aplicá-los** à reunião do usuário, localmente.

## Analogia

> 💡 **Analogia.** Um modelo treinado é como uma receita muito longa cujas quantidades foram ajustadas por milhões de
> tentativas. A inferência é cozinhar seguindo essa receita: você não muda as quantidades, só segue os passos com
> ingredientes novos. O livro de receitas é o arquivo do modelo (`ggml-large-v3-q5_0.bin`). Onde a analogia falha:
> uma receita é legível; os "passos" de um modelo são bilhões de números que ninguém consegue ler um a um.

## Como funciona

### Camadas, pesos, tensores

Uma rede neural é uma cadeia de **camadas**. Cada camada recebe uma lista (ou grade) de números e produz outra,
multiplicando pelos seus **pesos** (números aprendidos no treinamento), somando **vieses** (biases) e aplicando uma
função não linear simples. Arrays multidimensionais de números são chamados de **tensores**.

A operação central, repetida bilhões de vezes, é a **multiplicação de matrizes**:

```
output[i] = Σ_j weight[i, j] · input[j]  + bias[i]
```

*Exemplo completo* (números *ilustrativos*, uma camada com 2 entradas e 2 saídas):

```
input  = [0.5, -1.0]
weight = [[ 0.2, 0.4],
          [-0.3, 0.1]]
bias   = [0.1, 0.0]

output = [0.2·0.5 + 0.4·(−1.0) + 0.1,  −0.3·0.5 + 0.1·(−1.0) + 0.0]
       = [−0.2, −0.25]
then ReLU (negative → 0) = [0, 0]
```

O Whisper `large-v3` tem cerca de 1,55 bilhão de pesos assim. Cada pedaço transcrito roda o seu encoder uma vez e o
seu decoder uma vez **por token** escrito ([Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).

### Por que as GPUs ajudam

A multiplicação de matrizes é a mesma operação simples sobre milhares de números independentes: ideal para uma
**GPU**, que tem milhares de núcleos pequenos e uma memória muito rápida. O mesmo modelo sobre o mesmo áudio, medido no
README (reunião de 8 minutos, `large-v3-q5_0`): ~9 min numa GPU integrada, 71 s numa RTX 3070 com Vulkan, 37 s com
CUDA. Veja [Runtimes de GPU: CUDA e Vulkan](gpu-runtimes-cuda-vulkan.md).

### Runtimes e formatos de modelo

Um arquivo de modelo é só números mais uma descrição das camadas. Um **runtime** (motor de inferência) o lê e roda o
cálculo em algum hardware. O Earshot usa dois motores, com dois formatos de arquivo:

| Motor | Formato | Modelos no Earshot | Hardware no Earshot |
|---|---|---|---|
| **whisper.cpp** (sobre a biblioteca de tensores **ggml**), por meio do **Whisper.net** | ggml `.bin` | Whisper, Silero VAD | CUDA, Vulkan ou CPU |
| **sherpa-onnx** (sobre o **ONNX Runtime**) | `.onnx` | segmentação pyannote, embedding WeSpeaker | Só CPU (`Provider = "cpu"`) |
| **llama.cpp** (também ggml) | `.gguf` | modelo de linguagem local para os detalhes da reunião | veja [Modelos de linguagem](../02-fundamentals/05-language-models-local-and-api.md) |

**ONNX** (Open Neural Network Exchange) é um formato de arquivo portátil: um modelo treinado em PyTorch pode ser
exportado para `.onnx` e rodado pelo ONNX Runtime em C++, C#, Python... Os arquivos **ggml** são o formato próprio do
whisper.cpp / llama.cpp, pensado para ser mapeado em memória e para guardar pesos quantizados
([Quantização de modelos](model-quantization.md)).

### O custo de carregar

Carregar um modelo significa ler de centenas de MB a GB do disco e, numa GPU, copiá-los para a memória da GPU. É por
isso que o Earshot:

- mantém uma `WhisperFactory` por transcritor e a reaproveita para cada pedaço de cada faixa da reunião;
- carrega **só um modelo Whisper por vez** (a passada ao vivo para antes da final);
- reaproveita um único `OfflineSpeakerDiarization` do sherpa-onnx para todas as janelas, chamando `SetConfig` em vez
  de recriá-lo.

### Código nativo num programa .NET

Esses motores são bibliotecas C/C++ (`whisper.dll`, as DLLs nativas do sherpa-onnx...). Os wrappers .NET os chamam
por [P/Invoke](p-invoke.md). Consequências visíveis no código do Earshot:

- os objetos seguram **memória nativa** que o garbage collector não enxerga: eles precisam receber dispose
  (`WhisperFactory`, `WhisperProcessor`, `OfflineSpeakerDiarization`, `SpeakerEmbeddingExtractor` recebem todos
  dispose);
- um callback gerenciado entregue a código nativo precisa ser mantido vivo (`GC.KeepAlive(callback)` em
  `SherpaSpeakerDiarizer.DiarizeWindow`);
- uma chamada nativa normalmente **não pode ser cancelada** no meio: uma janela de diarização em andamento roda até o
  fim (`LiveTranscription.StopAsync` não espera por ela).

```mermaid
flowchart LR
    A["C# WhisperTranscriber"] -->|P/Invoke| B["whisper.dll<br/>(build CUDA / Vulkan / CPU)"]
    B --> C["backend ggml"]
    C --> D["GPU ou CPU"]
    E["C# SherpaSpeakerDiarizer"] -->|P/Invoke| F["sherpa-onnx nativo"]
    F --> G["ONNX Runtime"]
    G --> H["CPU"]
```

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Carrega o Whisper com o Whisper.net; escolhe o runtime e a GPU; roda a inferência pedaço a pedaço. |
| [`WhisperTranscriber.CreateVadProcessor`](../03-modules/core-transcription.md#createvadprocessor) | Inferência do Silero VAD pelo whisper.cpp. |
| [`SherpaSpeakerDiarizer`](../03-modules/core-diarization.md#sherpaspeakerdiarizer) | Inferência de segmentação + embedding com o sherpa-onnx, threads de CPU vindas de `SherpaThreads`. |
| [`SherpaVoiceEmbedder`](../03-modules/core-diarization.md#ivoiceembedder-e-sherpavoiceembedder) | Uma impressão de voz = uma inferência do modelo WeSpeaker sobre trechos escolhidos. |
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-e-modelcatalog) | Onde ficam os arquivos dos modelos (pesos). |
| [`CudaRuntime`](../03-modules/core-transcription.md#cudaruntime-e-package) | Instala o build CUDA da biblioteca de inferência. |

## 🧪 Experimente

> 🧪 **Experimente.** Escreva a menor "rede" possível (uma camada, como no exemplo completo) e cronometre uma
> multiplicação de matrizes do tamanho de uma das camadas do Whisper. Salve como `infer.cs` e rode
> `dotnet run infer.cs`:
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
> Uma passada inteira do encoder do Whisper são dezenas de camadas assim; uma GPU faz isso centenas de vezes mais
> rápido.

## Para ir mais fundo

- 📚 [whisper.cpp](https://github.com/ggml-org/whisper.cpp) e [ggml](https://github.com/ggml-org/ggml)
- 📚 [ONNX](https://onnx.ai/) e [ONNX Runtime](https://onnxruntime.ai/docs/)
- 📚 [sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/index.html)
- 📚 [Microsoft Learn: AI on Windows](https://learn.microsoft.com/en-us/windows/ai/)
- 📚 [3Blue1Brown: Neural networks (série de vídeos)](https://www.3blue1brown.com/topics/neural-networks)

## Autoavaliação

1. Qual a diferença entre treinamento e inferência? Qual dos dois o Earshot faz?
   <details><summary>Resposta</summary>O treinamento ajusta os pesos a partir de dados rotulados; a inferência aplica pesos fixos, já treinados, a uma entrada nova. O Earshot só faz inferência, localmente.</details>
2. Por que uma GPU acelera tanto o Whisper?
   <details><summary>Resposta</summary>A inferência é em grande parte multiplicações de matrizes enormes: a mesma operação simples sobre muitos números independentes, que os milhares de núcleos e a memória rápida de uma GPU fazem em paralelo.</details>
3. Cite os dois motores de inferência que o Earshot usa para fala e os seus formatos de modelo.
   <details><summary>Resposta</summary>whisper.cpp (ggml `.bin`) para o Whisper e o Silero VAD; sherpa-onnx com ONNX Runtime (`.onnx`) para a segmentação e os embeddings de quem fala.</details>
4. Por que `WhisperFactory` e `OfflineSpeakerDiarization` precisam receber dispose?
   <details><summary>Resposta</summary>Eles seguram memória nativa (os pesos do modelo, possivelmente na GPU) que o garbage collector do .NET não acompanha.</details>
5. Por que uma janela de diarização em andamento não pode ser cancelada?
   <details><summary>Resposta</summary>Ela é uma única chamada nativa bloqueante ao sherpa-onnx, sem gancho de cancelamento; o Earshot só consegue conferir o token de cancelamento entre as janelas.</details>
