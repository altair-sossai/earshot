# Inferencia de redes neuronales

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** la *inferencia* es ejecutar una red neuronal ya entrenada sobre una entrada nueva (un tramo de
> audio) para obtener su salida (texto, una probabilidad de voz, una huella de voz): no hay aprendizaje, es "solo"
> una larga secuencia fija de multiplicaciones y sumas con números guardados en el archivo del modelo.

## El problema que resuelve

Earshot necesita convertir sonido en texto, encontrar la voz y distinguir unas voces de otras. Nadie puede escribir
esas reglas a mano ("si la energía en 700 Hz sube mientras...") lo bastante bien. En su lugar, los investigadores
**entrenaron** redes neuronales con cantidades enormes de audio etiquetado. El entrenamiento se hace una vez, en
otro lugar, en máquinas grandes. Earshot solo hace la segunda mitad: **cargar los números entrenados y aplicarlos**
a la reunión del usuario, en local.

## Analogía

> 💡 **Analogía.** Un modelo entrenado es como una receta larguísima cuyas cantidades se ajustaron con millones de
> pruebas. La inferencia es cocinar con esa receta: no cambias las cantidades, solo sigues los pasos con
> ingredientes nuevos. El libro de recetas es el archivo del modelo (`ggml-large-v3-q5_0.bin`). Dónde deja de
> funcionar: una receta se puede leer; los "pasos" de un modelo son miles de millones de números que nadie puede
> leer uno a uno.

## Cómo funciona

### Capas, pesos, tensores

Una red neuronal es una cadena de **capas**. Cada capa recibe una lista (o cuadrícula) de números y produce otra,
multiplicando por sus **pesos** (números aprendidos en el entrenamiento), sumando **sesgos** (biases) y aplicando una
función no lineal sencilla. Los arrays de números de varias dimensiones se llaman **tensores**.

La operación central, repetida miles de millones de veces, es la **multiplicación de matrices**:

```
output[i] = Σ_j weight[i, j] · input[j]  + bias[i]
```

*Ejemplo completo* (números *ilustrativos*, una capa con 2 entradas y 2 salidas):

```
input  = [0.5, -1.0]
weight = [[ 0.2, 0.4],
          [-0.3, 0.1]]
bias   = [0.1, 0.0]

output = [0.2·0.5 + 0.4·(−1.0) + 0.1,  −0.3·0.5 + 0.1·(−1.0) + 0.0]
       = [−0.2, −0.25]
then ReLU (negative → 0) = [0, 0]
```

Whisper `large-v3` tiene unos 1.550 millones de pesos así. Cada trozo transcrito ejecuta su encoder una vez y su
decoder una vez **por cada token** escrito ([Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).

### Por qué ayudan las GPU

La multiplicación de matrices es la misma operación simple sobre miles de números independientes: ideal para una
**GPU**, que tiene miles de núcleos pequeños y una memoria muy rápida. El mismo modelo con el mismo audio, medido en
el README (reunión de 8 minutos, `large-v3-q5_0`): ~9 min en una GPU integrada, 71 s en una RTX 3070 con Vulkan,
37 s con CUDA. Consulta [Runtimes de GPU: CUDA y Vulkan](gpu-runtimes-cuda-vulkan.md).

### Runtimes y formatos de modelo

Un archivo de modelo son solo números más una descripción de las capas. Un **runtime** (motor de inferencia) lo lee
y ejecuta el cálculo en algún hardware. Earshot usa dos motores, con dos formatos de archivo:

| Motor | Formato | Modelos en Earshot | Hardware en Earshot |
|---|---|---|---|
| **whisper.cpp** (sobre la biblioteca de tensores **ggml**), a través de **Whisper.net** | ggml `.bin` | Whisper, Silero VAD | CUDA, Vulkan o CPU |
| **sherpa-onnx** (sobre **ONNX Runtime**) | `.onnx` | segmentación de pyannote, embedding de WeSpeaker | Solo CPU (`Provider = "cpu"`) |
| **llama.cpp** (también ggml) | `.gguf` | modelo de lenguaje local para los detalles de las reuniones | consulta [Modelos de lenguaje](../02-fundamentals/05-language-models-local-and-api.md) |

**ONNX** (Open Neural Network Exchange) es un formato de archivo portable: un modelo entrenado en PyTorch se puede
exportar a `.onnx` y ejecutarlo con ONNX Runtime en C++, C#, Python... Los archivos **ggml** son el formato propio
de whisper.cpp / llama.cpp, diseñado para mapearse en memoria y para contener pesos cuantizados
([Cuantización de modelos](model-quantization.md)).

### El coste de cargar

Cargar un modelo significa leer de cientos de MB a varios GB del disco y, en una GPU, copiarlos a la memoria de la
GPU. Por eso Earshot:

- mantiene un `WhisperFactory` por transcriptor y lo reutiliza para cada trozo de cada pista de la reunión;
- carga **un solo modelo de Whisper a la vez** (la pasada en vivo se detiene antes de la final);
- reutiliza un único `OfflineSpeakerDiarization` de sherpa-onnx para cada ventana, llamando a `SetConfig` en lugar
  de volver a crearlo.

### Código nativo en un programa .NET

Estos motores son bibliotecas de C/C++ (`whisper.dll`, las DLL nativas de sherpa-onnx...). Los wrappers de .NET las
llaman a través de [P/Invoke](p-invoke.md). Consecuencias visibles en el código de Earshot:

- los objetos tienen **memoria nativa** que el recolector de basura no ve: hay que liberarlos con Dispose
  (`WhisperFactory`, `WhisperProcessor`, `OfflineSpeakerDiarization`, `SpeakerEmbeddingExtractor` se liberan
  todos);
- un callback administrado que se entrega a código nativo debe mantenerse vivo (`GC.KeepAlive(callback)` en
  `SherpaSpeakerDiarizer.DiarizeWindow`);
- una llamada nativa normalmente **no se puede cancelar** a medias: una ventana de diarización en curso se ejecuta
  hasta el final (`LiveTranscription.StopAsync` no la espera).

```mermaid
flowchart LR
    A["C# WhisperTranscriber"] -->|P/Invoke| B["whisper.dll<br/>(build CUDA / Vulkan / CPU)"]
    B --> C["backend de ggml"]
    C --> D["GPU o CPU"]
    E["C# SherpaSpeakerDiarizer"] -->|P/Invoke| F["sherpa-onnx nativo"]
    F --> G["ONNX Runtime"]
    G --> H["CPU"]
```

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Carga Whisper con Whisper.net; elige runtime y GPU; ejecuta la inferencia trozo a trozo. |
| [`WhisperTranscriber.CreateVadProcessor`](../03-modules/core-transcription.md#createvadprocessor) | Inferencia de Silero VAD a través de whisper.cpp. |
| [`SherpaSpeakerDiarizer`](../03-modules/core-diarization.md#sherpaspeakerdiarizer) | Inferencia de segmentación + embeddings con sherpa-onnx, con threads de CPU según `SherpaThreads`. |
| [`SherpaVoiceEmbedder`](../03-modules/core-diarization.md#ivoiceembedder-y-sherpavoiceembedder) | Una huella de voz = una inferencia del modelo WeSpeaker sobre tramos elegidos. |
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-y-modelcatalog) | Dónde están los archivos de los modelos (los pesos). |
| [`CudaRuntime`](../03-modules/core-transcription.md#cudaruntime-y-package) | Instala la build CUDA de la biblioteca de inferencia. |

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Escribe la "red" más pequeña posible (una capa, como en el ejemplo completo) y cronometra una
> multiplicación de matrices del tamaño de una de las capas de Whisper. Guárdalo como `infer.cs` y ejecuta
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
> Una pasada completa del encoder de Whisper son decenas de capas así; una GPU lo hace cientos de veces más rápido.

## Para profundizar

- 📚 [whisper.cpp](https://github.com/ggml-org/whisper.cpp) y [ggml](https://github.com/ggml-org/ggml)
- 📚 [ONNX](https://onnx.ai/) y [ONNX Runtime](https://onnxruntime.ai/docs/)
- 📚 [sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/index.html)
- 📚 [Microsoft Learn: AI on Windows](https://learn.microsoft.com/en-us/windows/ai/)
- 📚 [3Blue1Brown: Neural networks (serie de vídeos)](https://www.3blue1brown.com/topics/neural-networks)

## Autoevaluación

1. ¿Cuál es la diferencia entre entrenamiento e inferencia? ¿Cuál hace Earshot?
   <details><summary>Respuesta</summary>El entrenamiento ajusta los pesos a partir de datos etiquetados; la inferencia aplica pesos fijos ya entrenados a una entrada nueva. Earshot solo hace inferencia, en local.</details>
2. ¿Por qué una GPU acelera tanto Whisper?
   <details><summary>Respuesta</summary>La inferencia son sobre todo enormes multiplicaciones de matrices: la misma operación simple sobre muchos números independientes, que los miles de núcleos y la memoria rápida de una GPU hacen en paralelo.</details>
3. Nombra los dos motores de inferencia que usa Earshot para la voz y sus formatos de modelo.
   <details><summary>Respuesta</summary>whisper.cpp (ggml `.bin`) para Whisper y Silero VAD; sherpa-onnx con ONNX Runtime (`.onnx`) para la segmentación y los embeddings de hablantes.</details>
4. ¿Por qué hay que liberar (Dispose) `WhisperFactory` y `OfflineSpeakerDiarization`?
   <details><summary>Respuesta</summary>Tienen memoria nativa (los pesos del modelo, posiblemente en la GPU) que el recolector de basura de .NET no controla.</details>
5. ¿Por qué no se puede cancelar una ventana de diarización en curso?
   <details><summary>Respuesta</summary>Es una única llamada nativa bloqueante a sherpa-onnx sin punto de cancelación; Earshot solo puede comprobar el token de cancelación entre ventanas.</details>
