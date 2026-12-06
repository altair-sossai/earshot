# Reconocimiento de voz con Whisper

[← Audio de Windows y WASAPI](02-windows-audio-and-wasapi.md) · [Inicio](../README.md) · Siguiente: [Diarización de hablantes →](04-speaker-diarization.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Esta página enseña reconocimiento de voz desde cero, con Whisper como ejemplo, y luego muestra exactamente cómo lo
usa Earshot. El código se explica clase por clase en [Transcripción](../03-modules/core-transcription.md).

> 📖 **Desde cero:** [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) (qué es una pista de 16 kHz), luego
> [Espectrograma y escala mel](../08-concepts/spectrogram-and-mel.md) e
> [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md).

## 1. El problema

Una pista de reunión es una larga lista de números: 16 000 por segundo, cada uno la presión del aire en el
micrófono en ese instante ([Muestreo y PCM](../08-concepts/sampling-and-pcm.md)). Una hora son 57.6 millones de
números. En algún lugar ahí dentro, unas personas dijeron palabras. El **reconocimiento automático del habla**
(ASR, *automatic speech recognition*) convierte esos números en texto.

Es difícil porque:

- la misma palabra nunca produce dos veces los mismos números (voz, velocidad, acento, micrófono, sala);
- las palabras se encadenan unas con otras sin silencio entre ellas;
- hay ruido, música, clics de teclado, dos personas a la vez;
- el significado decide la ortografía ("their" / "there"; en español, "haya" / "halla"), así que el reconocedor
  también debe modelar el *lenguaje*.

Los sistemas antiguos usaban piezas separadas: un modelo acústico (sonidos → fonemas), un diccionario de
pronunciación y un modelo de lenguaje. Los sistemas modernos como Whisper son **end-to-end** (de extremo a extremo):
una sola red neuronal va del sonido al texto.

## 2. Qué es Whisper

**Whisper** es un modelo de reconocimiento de voz publicado por OpenAI en 2022, con pesos abiertos (licencia MIT).
Se entrenó con unas 680 000 horas de audio recogido de internet junto con sus transcripciones (el posterior
`large-v3` usó más). Como los datos son tan variados, maneja razonablemente bien acentos, ruido y ~100 idiomas sin
ningún ajuste, y también puede detectar el idioma y producir marcas de tiempo.

> 💡 **Analogía.** Whisper es como un taquígrafo judicial que ha escuchado una cantidad enorme de televisión con
> subtítulos. Escribe muy bien lo que oye, y conoce muchos idiomas. Pero cuando la sala se queda en silencio, a
> veces escribe lo que solía venir después en la tele ("¡Gracias por ver!"). La analogía deja de funcionar en un
> aspecto: el taquígrafo entiende la reunión; Whisper solo predice texto probable.

### Por dentro: la arquitectura (transformer codificador–decodificador)

```mermaid
flowchart LR
    A["audio<br/>16 kHz, 30 s"] --> B["espectrograma log-mel<br/>3000 frames"]
    B --> C["encoder<br/>(transformer)"]
    C --> D["características del audio<br/>1500 vectores"]
    D --> E["decoder<br/>(transformer)"]
    P["prompt + tokens especiales<br/>&lt;|pt|&gt; &lt;|transcribe|&gt;"] --> E
    E --> F["siguiente token<br/>(uno a la vez)"]
    F -- se añade --> E
    F --> G[texto + marcas de tiempo]
```

1. **Entrada: 30 segundos de audio a 16 kHz.** Whisper siempre trabaja sobre una ventana de 30 segundos. El audio
   más corto se rellena con silencio; el más largo se procesa ventana a ventana.
2. **Espectrograma log-mel.** El audio se convierte en una imagen de "cuánta energía hay en cada tono, en cada
   momento": un frame cada 10 ms (cada uno calculado sobre 25 ms de audio), así que 3000 frames para 30 s, cada uno
   con 80 valores (128 para `large-v3`, la familia predeterminada de Earshot). El eje de frecuencias usa la
   **escala mel**, que espacia los tonos como lo hace el oído humano, y las energías están en escala logarítmica,
   como se percibe la intensidad. Ver [Espectrograma y escala mel](../08-concepts/spectrogram-and-mel.md).
3. **Encoder (codificador).** Dos capas de convolución (la segunda reduce a la mitad la resolución temporal:
   3000 → 1500 posiciones), y luego una pila de bloques transformer. Un bloque **transformer** permite que cada
   posición "mire" a todas las demás posiciones (*self-attention*, autoatención) y mezcle lo que encuentra. La
   salida son 1500 vectores que describen el sonido.
4. **Decoder (decodificador).** Otra pila de transformers que escribe texto **un token a la vez**. En cada paso mira
   los tokens escritos hasta el momento *y* los 1500 vectores del encoder (*cross-attention*, atención cruzada), y
   produce una probabilidad para cada posible token siguiente. Se elige un token, se añade, y el decoder se ejecuta
   de nuevo. Este bucle se llama decodificación **autorregresiva**.

### Por dentro: tokens y tokens especiales

Whisper no escribe letras ni palabras enteras; escribe **tokens**: trozos de palabras de un vocabulario de unas
51 000 entradas (*byte-pair encoding*: las palabras frecuentes son un token, las raras son varios). "transcription"
podría ser un token; "Braskem" serán varios (`Br`, `ask`, `em`, *ilustrativo*). En promedio, el texto en portugués o
inglés ronda los 3–4 caracteres por token, por eso Earshot estima el presupuesto del prompt en caracteres
(ver [Por dentro: el prompt](#por-dentro-el-prompt)).

Además de texto, el vocabulario tiene **tokens especiales** que guían al decoder. Una transcripción empieza así
(secuencia *ilustrativa*):

```
<|startofprev|> Braskem, SEFIN, Nota do Milhão.     ← the prompt (optional)
<|startoftranscript|> <|pt|> <|transcribe|>          ← start, language, task
<|0.00|> Bom dia a todos. <|2.40|>                   ← a segment with start and end timestamps
<|2.40|> Vamos começar pela integração. <|5.10|>
<|endoftext|>
```

- **Token de idioma** (`<|pt|>`, `<|en|>`...): cuando no se indica el idioma, el decoder lo predice primero. Eso es
  la **detección de idioma**: gana el token de idioma más probable.
- **Token de tarea**: `<|transcribe|>` (mismo idioma) o `<|translate|>` (al inglés). Earshot solo transcribe.
- **Tokens de marca de tiempo** (`<|2.40|>`): el decoder predice tiempos, en pasos de 20 ms, entre segmentos. Un
  **segmento** es el texto entre dos marcas de tiempo: lo que Whisper.net devuelve como un `SegmentData` con
  `Start`, `End` y `Text`.

### Por dentro: elegir el siguiente token (greedy, beam search, temperatura)

En cada paso el decoder da una probabilidad a cada token. ¿Cómo elegir?

| Estrategia | Cómo | Compromiso |
|---|---|---|
| **Greedy** (voraz) | Tomar el token más probable, siempre. | La más rápida. Puede meterse sola en un callejón sin salida. |
| **Beam search** (ancho *k*) | Mantener las *k* mejores frases parciales en cada paso; extender cada una; quedarse otra vez con las *k* mejores; devolver la mejor completa. | Explora alternativas. Unas *k* veces más trabajo del decoder. |
| **Muestreo con temperatura** | Elegir al azar según las probabilidades, aplanadas por una temperatura > 0. | Se usa como *respaldo* cuando el primer intento parece malo. |

**Respaldo por temperatura** (*temperature fallback*). La decodificación de referencia de Whisper primero decodifica
a temperatura 0 (determinista). Si el resultado parece roto (la misma frase repetida una y otra vez, o una confianza
muy baja), vuelve a decodificar la ventana con una temperatura más alta (0.2, 0.4...), lo que añade aleatoriedad y
puede salir del bucle. whisper.cpp implementa la misma idea con sus propios umbrales predeterminados; Earshot
mantiene los valores predeterminados de whisper.cpp y no los ajusta.

**Lo que eligió Earshot:** greedy (`Transcription.BeamSize = 1`). El README informa: *"Beam search
(`Transcription.BeamSize = 5`) was about 40% slower with no better text, and now and then it dropped a phrase, so
the default is `1` (greedy)."* (el beam search fue un 40% más lento sin mejor texto, y de vez en cuando se saltaba
una frase, así que el valor predeterminado es `1`; commit `aab6fad`, medido en reuniones reales).

### Por dentro: el prompt

El decoder trata los tokens anteriores a `<|startoftranscript|>` como "texto que vino antes". Está pensado para
arrastrar el texto de la ventana anterior, pero también funciona como **pista**: los nombres que aparecen en el
prompt tienen más probabilidad de escribirse así. Este es el **prompt inicial** (*initial prompt*).

Límites: el contexto de texto del decoder es de 448 tokens, y el prompt puede usar como máximo la mitad,
**224 tokens**. Un prompt más largo se corta **por el principio** (se conserva el final, por ser lo más cercano al
audio). Así que:

- pon las palabras más importantes al final (Earshot pone el vocabulario después del prompt inicial);
- mantenlo corto: unos 600 caracteres (`VocabularyList.PromptBudgetCharacters`, estimado en ~3 caracteres por
  token).

El README también advierte: *"a long list of unrelated words can leak into short, unclear passages"* (una lista
larga de palabras no relacionadas puede filtrarse en pasajes cortos y poco claros). El prompt sesga al decoder; con
poca evidencia en el audio, puede escribir una palabra del prompt que nunca se dijo.

### Tamaños de modelo

Whisper viene en varios tamaños. Más grande = más preciso y más lento. Los recuentos de parámetros vienen de la
model card de OpenAI:

| Tamaño | Parámetros | Nombres en el catálogo de Earshot | Tamaño del archivo en el catálogo de Earshot |
|---|---|---|---|
| tiny | 39 M | `tiny` | 78 MB |
| base | 74 M | `base`, `base-q5_1` | 148 MB / 60 MB |
| small | 244 M | `small`, `small-q5_1` | 488 MB / 190 MB |
| medium | 769 M | `medium`, `medium-q5_0` | 1.5 GB / 539 MB |
| large-v3 | 1 550 M | `large-v3`, `large-v3-q5_0` (**predeterminado**) | 3.1 GB / 1.1 GB |
| large-v3-turbo | 809 M | `large-v3-turbo`, `large-v3-turbo-q5_0` | 1.6 GB / 574 MB |

**Turbo** mantiene el encoder grande pero tiene solo 4 capas de decoder en lugar de 32. Como la decodificación se
ejecuta una vez por token y la codificación una vez por ventana, un decoder más pequeño lo hace mucho más rápido con
una pequeña pérdida de precisión. El catálogo de Earshot lo describe como *"Near large-v3 accuracy, much faster.
Good for CPU-only machines."* (precisión cercana a large-v3, mucho más rápido; bueno para equipos solo con CPU).

Las variantes `-q5_0` / `-q5_1` están **cuantizadas**: cada peso se guarda en unos 5 bits en lugar de 16. Por eso
`large-v3` (3.1 GB) pasa a ser `large-v3-q5_0` (1.1 GB). Ver [Cuantización de modelos](../08-concepts/model-quantization.md).
El README: *"The unquantized `large-v3` (3.1 GB) wrote almost the same text as `large-v3-q5_0`, more slowly."* (el
`large-v3` sin cuantizar escribió casi el mismo texto que `large-v3-q5_0`, pero más lento).

## 3. whisper.cpp y ggml

El código de referencia de OpenAI está en Python con PyTorch: pesado de instalar, incómodo de distribuir dentro de un
`.exe` de Windows. **whisper.cpp** (de Georgi Gerganov) reimplementa la inferencia de Whisper en C/C++ puro, sin
Python. Está construido sobre **ggml**, una pequeña biblioteca de tensores del mismo autor que sabe ejecutar
operaciones de redes neuronales (multiplicación de matrices, atención, convolución) en distinto hardware mediante
**backends**:

| Backend | Hardware | Notas |
|---|---|---|
| CPU | cualquier procesador x64 | Usa instrucciones SIMD (AVX, AVX2) cuando están disponibles; existe una compilación "sin AVX" para CPUs antiguas |
| Vulkan | cualquier GPU moderna (NVIDIA, AMD, Intel) | Una API gráfica/de cómputo multifabricante; los drivers ya vienen instalados con cualquier GPU |
| CUDA | solo GPUs NVIDIA | La plataforma de cómputo propia de NVIDIA; la más rápida en NVIDIA, necesita el runtime de CUDA y las bibliotecas cuBLAS |

Ver [Runtimes de GPU: CUDA y Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md).

whisper.cpp usa su propio formato de archivo de modelo: los **archivos `.bin` de ggml** (`ggml-large-v3-q5_0.bin`),
que contienen los pesos (posiblemente cuantizados), los filtros mel y el vocabulario del tokenizador. El proyecto
whisper.cpp publica modelos convertidos en Hugging Face (`huggingface.co/ggerganov/whisper.cpp`), y ahí es adonde
apunta `ModelInfo.DownloadUri`.

whisper.cpp también incluye un paso de **VAD** (*voice-activity detection*, detección de actividad de voz) con el
modelo **Silero VAD** convertido a ggml (`ggml-silero-v6.2.0.bin`).

## 4. Whisper.net

**Whisper.net** es un wrapper .NET sobre whisper.cpp: clases C# que llaman a la biblioteca nativa mediante
[P/Invoke](../08-concepts/p-invoke.md). Earshot usa la versión 1.9.1 (`Directory.Packages.props`). Sus piezas:

| Tipo de Whisper.net | Qué es | Dónde lo usa Earshot |
|---|---|---|
| `WhisperFactory.FromPath(model, options)` | Carga un archivo de modelo una vez; mantiene los pesos (en la GPU si se usa) | `WhisperTranscriber.EnsureLoaded` |
| `WhisperFactoryOptions` | `UseGpu`, `GpuDevice`, `UseFlashAttention` | `WhisperTranscriber.FactoryOptions` |
| `factory.CreateBuilder()` → `WhisperProcessorBuilder` | Ajustes de decodificación: idioma, prompt, beam search, threads | `BuildProcessor` |
| `WhisperProcessor.ProcessAsync(float[])` | Transcribe muestras; produce `SegmentData` (inicio, fin, texto, idioma) como un stream asíncrono | `TranscribeRegionsAsync` |
| `WhisperVadFactory` / `WhisperVadProcessor.DetectSpeech` | Silero VAD a través de whisper.cpp | `CreateVadProcessor`, `DetectSpeech` |
| `RuntimeOptions.RuntimeLibraryOrder` | Qué compilaciones nativas probar, y en qué orden | `ConfigureRuntime` |
| `RuntimeOptions.LibraryPath` | Dónde buscar `runtimes/<backend>/win-x64` | se apunta a la carpeta de CUDA cuando está instalado |
| `RuntimeOptions.LoadedLibrary` | Qué compilación se cargó realmente | `LoadedRuntime` |
| `Whisper.net.Logger.LogProvider` | Los mensajes de log de whisper.cpp | los lee `GpuDevices`, se escriben en el log de Earshot |
| `WhisperGgmlDownloader` | Descarga el modelo Silero | `ModelDownloader.DownloadVadAsync` |

### Por dentro: los runtimes y cómo se elige uno

El código nativo viene en paquetes NuGet separados, uno por backend, cada uno con un `whisper.dll` compilado para
él: `Whisper.net.Runtime` (CPU), `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`. En disco se organizan como
`runtimes/<backend>/win-x64/whisper.dll`. Cuando se carga el primer modelo, Whisper.net recorre `RuntimeLibraryOrder`;
para cada backend busca en algunas carpetas (la carpeta de `LibraryPath`, la carpeta de la app...), comprueba que esté
soportado (para CUDA, que CUDA esté disponible), intenta cargar la DLL y sus dependencias, y **se queda con la
primera que carga**.

Una DLL nativa, una vez cargada, permanece durante toda la vida del proceso. Así que el backend se elige **una vez
por proceso**.

```mermaid
flowchart TD
    S["Model.Runtimes<br/>Cuda, Vulkan, Cpu"] --> A{"¿CUDA instalado en models\cuda<br/>y cargan las DLL de NVIDIA?"}
    A -- sí --> B["LibraryPath = models\cuda\whisper.dll"]
    A -- no --> C[solo las carpetas predeterminadas]
    B --> D[probar Cuda]
    C --> D
    D -- falla --> E[probar Vulkan]
    E -- falla --> F["probar Cpu (siempre se añade)"]
    D -- ok --> G[LoadedLibrary]
    E -- ok --> G
    F --> G
```

En Earshot:

- `earshot.exe` incluye los runtimes de **CPU y Vulkan**. Vulkan funciona en cualquier GPU con un driver
  actualizado.
- **CUDA es opcional** (`earshot gpu install`): unos 550 MB descargados en la carpeta de modelos, cada archivo
  verificado contra un SHA-256 fijado. Es unas dos veces más rápido que Vulkan en NVIDIA. README, una reunión de
  8 minutos con `large-v3-q5_0`:

  | Configuración | Tiempo |
  |---|---|
  | GPU integrada (Intel UHD, Vulkan) | ~9 min |
  | RTX 3070 Laptop, Vulkan | 71 s |
  | RTX 3070 Laptop, CUDA | 37 s |

- **La CPU es siempre el último recurso** (`ConfigureRuntime` la añade), así que Earshot nunca falla solo porque no
  cargue ningún runtime de GPU.

### Por dentro: qué GPU

Un portátil suele tener dos GPUs: una **integrada** dentro del procesador (Intel UHD, AMD Radeon Vega), que comparte
la memoria del sistema, y una **dedicada** (NVIDIA GeForce) con su propia memoria rápida. Windows y Vulkan a menudo
listan primero la integrada, como dispositivo 0, y whisper.cpp usa el dispositivo 0 por defecto. La tabla anterior
muestra el coste: ~9 min en lugar de 71 s.

Whisper.net no tiene ninguna función para listar GPUs, pero whisper.cpp las **imprime** al cargar:

```
ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | bf16: 0 | warp size: 32
ggml_vulkan: 1 = NVIDIA GeForce RTX 3070 Laptop GPU (NVIDIA) | uma: 0 | fp16: 1 | bf16: 1 | matrix cores: NV_coopmat2
```

`uma: 1` (*unified memory architecture*, arquitectura de memoria unificada) marca la GPU integrada. Earshot lee esas
líneas (`GpuDevices`) y, si el dispositivo 0 es integrado y existe una GPU dedicada, **vuelve a cargar el modelo en
la dedicada**, una vez por proceso. `Model.GpuDevice` anula esa elección. Detalles: [Transcripción › ResolveGpuDevice](../03-modules/core-transcription.md#resolvegpudevice-gpu-dedicada-vs-integrada).

## 5. Silero VAD: saltarse el silencio

Una pista de reunión es sobre todo silencio: en la pista "Me" hablas quizá un tercio del tiempo (*ilustrativo*).
Enviar silencio a Whisper desperdicia tiempo e invita a las **alucinaciones**: Whisper, entrenado con vídeo
subtitulado, tiende a escribir "Gracias por ver" o "[Música]" en el silencio ([Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md)).

Un **detector de actividad de voz** (VAD) responde a una pregunta más simple que el ASR: *¿hay alguien hablando en
este frame corto?* **Silero VAD** es una red neuronal pequeña (alrededor de un megabyte, orden de magnitud
*ilustrativo*) que produce una probabilidad de voz para cada frame corto de audio de 16 kHz. Unas reglas convierten
las probabilidades en rangos. Los ajustes de Earshot (`WhisperTranscriber`):

| Ajuste | Valor | Significado |
|---|---|---|
| threshold | 0.5 | probabilidad ≥ 0.5 = voz |
| min speech | 250 ms | las ráfagas más cortas se ignoran |
| min silence | 500 ms | una pausa debe durar esto para cerrar un rango |
| speech padding | 200 ms | se añade alrededor de cada rango |

Sin el archivo de Silero (o con `Model.UseVad = false`), Earshot usa `EnergySpeechDetector`: los frames de 30 ms
"suficientemente fuertes" cuentan como voz. Ver [Detección de actividad de voz](../08-concepts/voice-activity-detection.md).

## 6. Cómo usa Earshot Whisper, paso a paso

```mermaid
sequenceDiagram
    participant P as SessionTranscriber
    participant T as WhisperTranscriber
    participant C as ChunkCache
    participant V as Silero VAD
    participant W as whisper.cpp
    P->>T: TranscribeTrackAsync(others.wav, "Others", useCache: true)
    T->>T: EnsureLoaded (runtime una vez, elección de GPU)
    T->>C: Load(others.wav.chunks.json, key)
    loop cada ventana de 5 min
        T->>C: Window(i)?
        alt no está en caché
            T->>V: DetectSpeech(samples)
        end
    end
    T->>T: Pad 250 ms, Group (hueco ≤ 1 s, ≤ 28 s)
    loop cada chunk
        T->>C: Chunk(start, end)?
        alt no está en caché
            T->>W: ProcessAsync(samples)
            W-->>T: segmentos
            T->>T: HallucinationFilter
            T->>C: SetChunk
        end
    end
    T-->>P: lista de TranscriptSegment
    P->>P: EchoFilter, diarización, TranscriptMerger
```

1. **Cargar el modelo** una vez por transcriptor: orden de runtimes (una vez por proceso), GPU dedicada, flash
   attention. El log dice `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).`
2. **Encontrar la voz** en ventanas de VAD de 5 minutos (las ventanas completas se guardan en caché).
3. **Formar chunks** (fragmentos): ampliar cada rango de voz 250 ms, unir los rangos separados por menos de 1 s,
   limitar a 28 s. Cada chunk cabe en una ventana de Whisper (30 s). Los chunks de menos de 1.2 s se rellenan con
   silencio (*"whisper.cpp ignores inputs shorter than ~1 s"*: whisper.cpp ignora las entradas de menos de ~1 s).
4. **Transcribir cada chunk** con el idioma (`Transcription.Language`, o detección con `auto`), el prompt (prompt
   inicial + vocabulario) y decodificación greedy. Las marcas de tiempo se desplazan según el inicio del chunk y se
   limitan a su final.
5. **Descartar alucinaciones** (`HallucinationFilter`): segmentos enteros que son frases hechas conocidas.
6. **Guardar en caché** el resultado de cada chunk junto a la pista, con una clave formada por todos los ajustes que
   cambian el texto.
7. A nivel de reunión: **descartar el eco** (`EchoFilter`: líneas de "Me" que repiten "Others"), **diarizar**
   ([Diarización de hablantes](04-speaker-diarization.md)), **combinar** ambas pistas por tiempo.

### Transcribir mientras se graba

Cada 2 minutos de reunión (`RecordingEngine.LivePassInterval`), `LiveTranscription` ejecuta los mismos pasos sobre
lo grabado hasta el momento, dejando fuera los últimos 30 segundos (`PcmTrackReader.LiveMargin`: la voz puede
continuar ahí). Los resultados van a la caché de chunks. Cuando termina la reunión, la transcripción final encuentra
la mayoría de los chunks ya hechos (inicio y fin coinciden **exactamente**) y solo ejecuta Whisper sobre el resto.
Commit `8679dc9`: *"on a copy of a 22-minute meeting, 389 segments were identical, and the final pass took 6 s
instead of 138 s."* (en una copia de una reunión de 22 minutos, 389 segmentos fueron idénticos, y la pasada final
tardó 6 s en lugar de 138 s).

Solo hay un modelo de Whisper en memoria a la vez: la pasada en vivo se detiene antes de la transcripción propia de
la reunión, y se pausa mientras se transcribe otra reunión. Más en [Pipeline](../03-modules/core-pipeline.md).

### Por qué estas elecciones

| Elección | Razón (fuente) |
|---|---|
| Modelo predeterminado `large-v3-q5_0` | La mejor precisión; el texto cuantizado ≈ el no cuantizado, más rápido y 3× más pequeño (README) |
| Decodificación greedy | Beam 5 fue ~40% más lento, no mejor, y a veces se saltaba una frase (README, commit `aab6fad`) |
| VAD antes de Whisper | Más rápido (se salta el silencio) y menos alucinaciones |
| Chunks ≤ 28 s | Una ventana de Whisper por chunk |
| Preferir la GPU dedicada | ~9 min → 71 s en un portátil (commit `aab6fad`) |
| CUDA opcional | ~550 MB, demasiado para incluirlo; ~2× más rápido que Vulkan en NVIDIA (README) |
| Vocabulario en el prompt, al final | Whisper conserva el final de un prompt largo (comentario de `WhisperTranscriber.BuildPrompt`) |
| Caché con clave por ajustes y límites exactos de chunk | La transcripción hecha durante la reunión es igual a una hecha después (README) |

## 7. Límites a tener en cuenta

- **Alucinaciones** en silencio o ruido: reducidas por el VAD y el filtro, no eliminadas.
- **Nombres y jerga**: Whisper adivina; el vocabulario corrige los que listes (README: "C-Fim" → "SEFIN").
- **Voces superpuestas**: Whisper escribe un único flujo de texto; dos personas a la vez pueden mezclarse o una
  puede perderse.
- **Cambio de idioma** (*code-switching*): con `auto`, cada chunk recibe un solo idioma; un chunk que mezcle dos
  idiomas puede escribirse en uno solo.
- **Las marcas de tiempo** son aproximadas (pasos de 20 ms, y el modelo puede desviarse más). Por eso
  `SpeakerAssigner` acepta una tolerancia de 1 segundo al asignar líneas a hablantes.

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Mira el catálogo de modelos y el estado de la GPU de Earshot sin tocar tus datos reales. Apunta
> `EARSHOT_HOME` a una carpeta temporal (Earshot usará ahí una configuración vacía):
>
> ```powershell
> $env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-study"
> earshot models list        # the catalog, sizes, which one is active
> earshot gpu                # NVIDIA driver found? CUDA installed? runtime order
> Remove-Item Env:EARSHOT_HOME
> ```
>
> Para ver una transcripción real, usa un archivo de audio corto tuyo (no la grabación de una reunión) con el mismo
> `EARSHOT_HOME` temporal: `earshot transcribe sample.m4a --model base-q5_1 --no-save --print`. Primero descarga el
> modelo `base-q5_1` de 60 MB en la carpeta temporal. Compara con `--model small-q5_1` para ver la diferencia de
> precisión entre tamaños.

## Para profundizar

- 📚 [Artículo de Whisper: "Robust Speech Recognition via Large-Scale Weak Supervision"](https://arxiv.org/abs/2212.04356)
- 📚 [Repositorio de OpenAI Whisper y model card](https://github.com/openai/whisper)
- 📚 [whisper.cpp](https://github.com/ggml-org/whisper.cpp) y [ggml](https://github.com/ggml-org/ggml)
- 📚 [Modelos de whisper.cpp en Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- 📚 [Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Silero VAD](https://github.com/snakers4/silero-vad)
- 📚 [The Illustrated Transformer (Jay Alammar)](https://jalammar.github.io/illustrated-transformer/)

## Autoevaluación

1. ¿Por qué Whisper siempre trabaja con ventanas de 30 segundos, y cómo se adapta Earshot a eso?
   <details><summary>Respuesta</summary>El modelo se entrenó con entradas de 30 segundos: el encoder espera 3000 frames de espectrograma. Earshot corta la voz en chunks de como máximo 28 s para que cada chunk quepa en una ventana, y rellena con silencio los chunks de menos de 1.2 s.</details>
2. ¿Qué es un token, y por qué Earshot cuenta el prompt en caracteres?
   <details><summary>Respuesta</summary>Un token es un trozo de palabra del vocabulario de ~51 000 entradas de Whisper. El prompt está limitado a 224 tokens; Earshot no ejecuta el tokenizador, así que estima ~3 caracteres por token: unos 600 caracteres.</details>
3. ¿Cuál es la diferencia entre la decodificación greedy y el beam search, y cuál usa Earshot?
   <details><summary>Respuesta</summary>Greedy toma el token más probable en cada paso; beam search mantiene varias frases candidatas y devuelve la mejor completa. Earshot usa greedy (BeamSize 1): beam 5 fue un 40% más lento sin mejor texto.</details>
4. ¿Cómo detecta Whisper el idioma?
   <details><summary>Respuesta</summary>Después del token de inicio, el decoder predice un token de idioma (`<|pt|>`, `<|en|>`...); el más probable es el idioma detectado. Con `Language = "auto"`, Earshot deja que cada chunk detecte el suyo.</details>
5. ¿Por qué Earshot ejecuta un VAD antes de Whisper?
   <details><summary>Respuesta</summary>Para saltarse el silencio (más rápido) y para evitar alucinaciones: Whisper tiende a escribir frases hechas como "Gracias por ver" cuando recibe silencio o ruido.</details>
6. ¿Cuál es la diferencia entre whisper.cpp, ggml y Whisper.net?
   <details><summary>Respuesta</summary>ggml es la biblioteca de tensores en C con backends CPU/Vulkan/CUDA; whisper.cpp implementa Whisper sobre ella y define el formato de modelo `.bin`; Whisper.net es el wrapper .NET que carga la biblioteca nativa y expone `WhisperFactory`, `WhisperProcessor`, etc.</details>
7. ¿Por qué Earshot no puede pasar de Vulkan a CUDA sin reiniciarse?
   <details><summary>Respuesta</summary>La biblioteca nativa de whisper se carga una vez por proceso y permanece cargada; Whisper.net elige el backend en esa primera carga.</details>
8. ¿Qué cambia `large-v3-turbo` en comparación con `large-v3`?
   <details><summary>Respuesta</summary>El decoder tiene 4 capas en lugar de 32 (809 M parámetros en lugar de 1 550 M). El decoder se ejecuta una vez por token, así que turbo es mucho más rápido, con una precisión cercana a la de large-v3.</details>
