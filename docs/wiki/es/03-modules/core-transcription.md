# Transcripción (`Earshot.Core/Transcription`)

[← Audio](core-audio.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Diarización →](core-diarization.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Transcription`](../../../../src/Earshot.Core/Transcription)

```
Transcription/
├── WhisperTranscriber.cs     ← ITranscriber + LiveTrackPass + WhisperTranscriber: VAD → fragmentos → Whisper → segmentos; elección de runtime y GPU
├── SpeechRegions.cs          ← TimeRange + helpers puros que amplían, unen y dividen rangos de voz en fragmentos
├── EnergySpeechDetector.cs   ← detector de actividad de voz de respaldo (RMS por trama de 30 ms) cuando falta Silero
├── ChunkCache.cs             ← me.wav.chunks.json: ventanas de voz y textos de fragmentos ya calculados
├── TranscriptSegment.cs      ← record TranscriptSegment + TranscriptLanguage (auto → "pt") + TranscriptMerger
├── HallucinationFilter.cs    ← descarta frases hechas que Whisper "oye" en el silencio ("Thanks for watching")
├── EchoFilter.cs             ← descarta líneas "Me" que repiten lo que salió por los altavoces
├── VocabularyList.cs         ← edita Transcription.Vocabulary; el presupuesto de ~600 caracteres del prompt
├── ModelCatalog.cs           ← ModelInfo + la lista de modelos Whisper, nombres de archivo, carpetas, URLs de descarga
├── ModelDownloader.cs        ← descarga Whisper, Silero VAD y los dos modelos de diarización; continúa una descarga interrumpida
├── ModelRecommendation.cs    ← qué modelo Whisper le va bien a este ordenador (la primera ejecución no pregunta)
├── ModelRequirements.cs      ← RequiredModel + qué modelos todavía necesita una configuración
├── ModelMover.cs             ← MovedModel + mueve la carpeta de modelos (y CUDA, llama.cpp) a otra unidad
├── GpuDevices.cs             ← GpuDevice + lee las GPUs del log de whisper.cpp; prefiere una GPU dedicada
├── CudaRuntime.cs            ← runtime CUDA opcional: descargar, verificar, instalar, preparar para la carga
└── ModelLoadLog.cs           ← la línea de log "Loaded model ... on runtime ...", escrita e interpretada
```

**Piezas fuera de la carpeta que participan en la transcripción:**

| Pieza | Dónde | Papel |
|---|---|---|
| `SessionTranscriber` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Crea un `WhisperTranscriber` por cada reunión terminada, transcribe cada pista con `useCache: true` y luego ejecuta `EchoFilter`, la diarización y `TranscriptMerger` ([Pipeline](core-pipeline.md)) |
| `LiveTranscription` | [`Pipeline/LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs) | Llama a `PretranscribeAsync` sobre cada pista en crecimiento cada 2 minutos de reunión (cada 15 s con la detección de tareas activada) |
| `RecordingEngine.TranscribeWhileRecording` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Decide cuándo empieza una pasada en vivo (`LivePassInterval` = 2 min, o el ritmo que pide un compañero: [Detección de tareas](core-task-detection.md)) |
| `PcmTrackReader` | [`Audio/WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | Lee un WAV de 16 kHz mono 16 bits como muestras `float` por tiempo; `LiveMargin` = 30 s ([Audio](core-audio.md)) |
| `JsonCacheFile`, `CacheKey` | [`JsonCacheFile.cs`](../../../../src/Earshot.Core/JsonCacheFile.cs) | El archivo de caché JSON que hay debajo de `ChunkCache` y el hash de los ajustes ([Helpers compartidos](core-shared.md)) |
| `HashedDownload` | [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs) | Escribe una descarga en disco por streaming mientras calcula su SHA-256 |
| `ModelOptions`, `TranscriptionOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | Los ajustes `Model.*` y `Transcription.*` ([Configuración](core-configuration.md)) |
| `ConfigValidator` | [`Configuration/ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs) | Valida runtimes, threads, índice de GPU, beam size, idioma |
| Comandos de la CLI | [`TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs), [`GpuCommands.cs`](../../../../src/Earshot.Cli/Commands/GpuCommands.cs), [`ModelsCommands.cs`](../../../../src/Earshot.Cli/Commands/ModelsCommands.cs), [`VocabularyCommands.cs`](../../../../src/Earshot.Cli/Commands/VocabularyCommands.cs) | `earshot transcribe`, `earshot gpu`, `earshot models`, `earshot vocabulary` ([CLI](cli-program-and-commands.md)) |
| `Ui.EnsureModelsAsync` | [`Earshot.Cli/Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs) | Ofrece descargar lo que `ModelRequirements` dice que falta |
| Pruebas | [`tests/Earshot.Tests/Transcription`](../../../../tests/Earshot.Tests/Transcription) | Ver [Pruebas](#pruebas) |

## Para qué sirve

Una reunión deja dos archivos WAV: `me.wav` (tu micrófono) y `others.wav` (lo que reprodujo el equipo). Ambos
son de 16 kHz, mono, 16 bits. Este módulo convierte **una de esas pistas en una lista de frases con tiempos**:
`[00:03:12 → 00:03:15] Others: "Can we ship on Friday?"`.

Lo hace con **Whisper**, una red neuronal de reconocimiento de voz, ejecutada localmente por **whisper.cpp** a
través del wrapper .NET **Whisper.net**. Whisper solo sería lento e inventaría texto en el silencio, así que el
módulo lo envuelve con varias capas:

1. **Saltar el silencio.** Un detector de actividad de voz (Silero VAD, o un detector de energía simple como
   respaldo) encuentra dónde habla la gente. Solo esos tramos van a Whisper.
2. **Cortar la voz en fragmentos** de 28 segundos como máximo, porque Whisper trabaja con ventanas de 30 segundos.
3. **Transcribir cada fragmento** en el mejor hardware disponible (CUDA, Vulkan o CPU), en la GPU dedicada
   cuando un portátil también tiene una integrada.
4. **Limpiar el texto:** descartar alucinaciones conocidas ("Thanks for watching") y, a nivel de reunión,
   descartar líneas "Me" que son solo eco de los altavoces.
5. **Recordar lo que ya se hizo** (`*.chunks.json`), de modo que una reunión transcrita mientras se grababa solo
   necesita transcribir sus últimos minutos cuando termina.

Alrededor de eso, el módulo también se encarga de los **archivos de modelo**: cuáles existen, dónde están,
cómo descargarlos, cómo moverlos y el runtime CUDA opcional.

> 📖 **Desde cero:** [Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md),
> luego [Espectrograma y escala mel](../08-concepts/spectrogram-and-mel.md),
> [Detección de actividad de voz](../08-concepts/voice-activity-detection.md),
> [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md),
> [Cuantización de modelos](../08-concepts/model-quantization.md),
> [Runtimes de GPU: CUDA y Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md) y
> [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md). Para el audio en sí:
> [Muestreo y PCM](../08-concepts/sampling-and-pcm.md) y [RMS y decibelios](../08-concepts/rms-and-decibels.md).

## El flujo de una pista

```mermaid
flowchart TD
    A["me.wav / others.wav<br/>16 kHz mono"] --> B[PcmTrackReader]
    B --> C{"¿ventana VAD de 5 min<br/>completa y en caché?"}
    C -- sí --> D[rangos en caché]
    C -- no --> E{"¿Silero VAD<br/>disponible?"}
    E -- sí --> F[WhisperVadProcessor]
    E -- no --> G[EnergySpeechDetector]
    F --> H[rangos de voz en bruto]
    G --> H
    D --> H
    H --> I["SpeechRegions.Pad 250 ms"]
    I --> J["SpeechRegions.Group<br/>hueco ≤ 1 s, fragmento ≤ 28 s"]
    J --> K{"¿fragmento en<br/>ChunkCache?"}
    K -- sí --> L[segmentos en caché]
    K -- no --> M["WhisperProcessor<br/>(CUDA / Vulkan / CPU)"]
    M --> N[HallucinationFilter]
    N --> O[segmentos del fragmento]
    O --> P[ChunkCache.SetChunk]
    L --> Q[lista de TranscriptSegment]
    O --> Q
```

Después, a nivel de reunión ([Pipeline](core-pipeline.md)): segmentos de ambas pistas → `EchoFilter` → diarización
([Diarización](core-diarization.md)) → `TranscriptMerger` → `TranscriptWriter` ([Salida](core-output.md)).

---

## `ITranscriber`

Archivo: [`WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs), líneas 9–37.

La abstracción de la que depende el pipeline. Las pruebas la sustituyen por fakes (`ScriptedTranscriber` en
`tests/Earshot.Tests/Support/Fakes.cs`), de modo que el pipeline se puede probar sin un modelo.

```csharp
public interface ITranscriber : IDisposable
{
    string? LoadedRuntime { get; }

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken);

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken) =>
        TranscribeTrackAsync(wavPath, speaker, progress, cancellationToken);

    Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) => Task.FromResult(TimeSpan.Zero);

    async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken) =>
        new(await PretranscribeAsync(wavPath, cancellationToken), []);
}

public sealed record LiveTrackPass(TimeSpan Covered, IReadOnlyList<TranscriptSegment> Segments);
```

| Miembro | Significado |
|---|---|
| `LoadedRuntime` | Nombre del runtime nativo con el que se cargó whisper.cpp (`"Cuda"`, `"Vulkan"`, `"Cpu"`...), escrito en la cabecera de la transcripción. |
| `TranscribeTrackAsync(..., cancellationToken)` | Transcribe una pista entera, etiquetando cada segmento con `speaker` ("Me", "Others"). |
| `TranscribeTrackAsync(..., useCache, ...)` | Lo mismo, reutilizando y rellenando el `ChunkCache` de la pista. El **método de interfaz por defecto** simplemente ignora `useCache`, así que los fakes sencillos solo necesitan implementar la primera sobrecarga. |
| `PretranscribeAsync(wavPath, ct)` | Transcribe hacia la caché lo que ya está grabado de una pista en crecimiento; devuelve hasta dónde llegó. Por defecto: no hace nada (devuelve cero). |
| `PretranscribeAsync(wavPath, speaker, margin, ct)` | Lo mismo, dejando fuera solo el último `margin` de la pista, y devolviendo además la voz hasta ahora etiquetada `speaker`: un `LiveTrackPass(Covered, Segments)`. `LiveTranscription` llama a esta; la detección de tareas lee los segmentos. Por defecto: la primera sobrecarga, sin segmentos, así que los fakes siguen funcionando. |

> 💡 **Analogía.** Los métodos de interfaz por defecto son como un formulario con algunos campos ya rellenos: una
> nueva implementación solo rellena los campos que le importan. La analogía deja de funcionar cuando el valor por
> defecto es *incorrecto* para una implementación; aquí los valores por defecto son seguros (sin caché, sin trabajo previo).

---

## `WhisperTranscriber`

Archivo: [`WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs).

**Qué es:** el único `ITranscriber` real. Mantiene un modelo Whisper cargado (`WhisperFactory`) y un modelo
Silero VAD cargado (`WhisperVadFactory`) durante toda su vida.

**Quién lo crea:**

- `SessionTranscriber.For(...)`: `() => new WhisperTranscriber(options.Model, options.Transcription)`, una
  *factory*, de modo que cada reunión terminada recibe una instancia nueva (y lee los ajustes de ese momento).
- `LiveTranscription`: la misma factory, una instancia que se mantiene durante toda la reunión que se está grabando.
- `TranscribeCommand` (`earshot transcribe <file>`): una instancia para un archivo.

Como el modelo es grande (cerca de 1 GB el de por defecto), el pipeline se asegura de que solo haya **un** modelo
Whisper cargado a la vez: la pasada en vivo se detiene antes de la transcripción final de la misma reunión (commit
`8679dc9`: *"Only one Whisper model is loaded at a time: the live pass pauses whenever another meeting is being
transcribed, and stops before the meeting's own transcription."*).

### Constantes

```csharp
private static readonly TimeSpan VadWindow = TimeSpan.FromMinutes(5);
private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(1);
private static readonly TimeSpan MaxChunk = TimeSpan.FromSeconds(28);
private static readonly TimeSpan Padding = TimeSpan.FromMilliseconds(250);
private static readonly TimeSpan MinChunk = TimeSpan.FromSeconds(1.2);

// How Silero VAD tells speech from silence.
private const float VadThreshold = 0.5f;
private static readonly TimeSpan VadMinSpeech = TimeSpan.FromMilliseconds(250);
private static readonly TimeSpan VadMinSilence = TimeSpan.FromMilliseconds(500);
private static readonly TimeSpan VadSpeechPadding = TimeSpan.FromMilliseconds(200);
```

| Constante | Valor | Por qué |
|---|---|---|
| `VadWindow` | 5 min | El VAD analiza la pista en porciones de 5 minutos. Una porción completa siempre da el mismo resultado, así que se guarda en caché y una pista en crecimiento nunca se analiza dos veces. También limita la memoria: 5 min × 16 000 muestras/s × 4 bytes = ~19 MB de `float` por porción. |
| `MaxGap` | 1 s | Dos rangos de voz más cercanos que esto se unen en un solo fragmento (una pausa corta dentro de una frase). |
| `MaxChunk` | 28 s | Ningún fragmento es más largo. Whisper mira **ventanas de 30 segundos**; 28 s mantiene cada fragmento dentro de una ventana con margen (ver [Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)). |
| `Padding` | 250 ms | Se añade antes y después de cada rango de voz, para que una palabra cortada por el VAD o por un límite de ventana se conserve. |
| `MinChunk` | 1.2 s | Un fragmento más corto se rellena con silencio: *"whisper.cpp ignores inputs shorter than ~1 s"* (comentario del código). |
| `VadThreshold` | 0.5 | Silero da una probabilidad de voz por trama; ≥ 0.5 cuenta como voz. |
| `VadMinSpeech` | 250 ms | Las ráfagas más cortas no son voz (un clic, una tos). |
| `VadMinSilence` | 500 ms | Un silencio tiene que durar esto para terminar un rango de voz. |
| `VadSpeechPadding` | 200 ms | El propio relleno de Silero alrededor de cada rango. |

### Estado estático (uno por proceso)

```csharp
// Once per process: the native library loads once, the GPU is picked once, the CUDA hint is given once.
private static readonly Lock RuntimeGate = new();
private static bool _runtimeConfigured;
private static int? _autoGpuDevice;
private static bool _cudaHintShown;
```

La `whisper.dll` nativa solo se puede cargar **una vez por proceso**: después de eso, la elección de runtime
(CUDA, Vulkan, CPU) queda fija hasta que Earshot se reinicie. Por eso la configuración del runtime, la GPU elegida
automáticamente y el aviso "podrías instalar CUDA" viven en campos `static` protegidos por un único `Lock` (el tipo
`System.Threading.Lock` de .NET 9+, usado con la instrucción `lock`).

### Campos de instancia

| Campo | Significado |
|---|---|
| `_model` (`ModelOptions`) | Ajustes `Model.*`: nombre/ruta, runtimes, GPU, threads, VAD activado/desactivado. |
| `_transcription` (`TranscriptionOptions`) | Ajustes `Transcription.*`: idioma, prompt, vocabulario, beam size, filtro de alucinaciones. |
| `_factory` (`WhisperFactory?`) | El modelo Whisper cargado. `null` hasta `EnsureLoaded`. |
| `_vadFactory` (`WhisperVadFactory?`) | El modelo Silero cargado, creado la primera vez que se necesita. |
| `_vadUnavailable` | Se activa cuando Silero falta o no se pudo cargar, para que el aviso se registre una sola vez y a partir de ahí se use el detector de energía. |
| `LoadedRuntime` | Lo define `EnsureLoaded` a partir de `RuntimeOptions.LoadedLibrary`. |
| `ModelPath` | `ModelCatalog.ResolvePath(_model)`. |

### `TranscribeTrackAsync` (el punto de entrada)

```csharp
public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken)
{
    EnsureLoaded();
    using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
    var cache = useCache ? ChunkCache.Load(wavPath, CacheKey()) : null;
    try
    {
        var regions = DetectSpeech(reader, cache);
        var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress, cancellationToken);
        Log.Info($"Track '{Path.GetFileName(wavPath)}': {reader.Duration:hh\\:mm\\:ss} audio, {regions.Count} speech chunk(s)" +
                 (reused > 0 ? $", {reused} already transcribed while recording." : "."));
        return segments;
    }
    finally
    {
        cache?.Save();
    }
}
```

Línea a línea:

1. `EnsureLoaded()` carga el modelo (una vez por instancia). Lanza `FileNotFoundException` cuando falta el archivo
   del modelo, con el comando para arreglarlo.
2. `PcmTrackReader.OpenWhisperTrack` abre el WAV y **lanza una excepción salvo que sea de 16 kHz** 16 bits mono.
   Whisper solo acepta 16 kHz; `earshot transcribe` convierte antes los demás archivos (`WavFile.ConvertToWhisperFormat`).
3. La caché solo se carga cuando se pide (`SessionTranscriber` siempre la pide; `earshot transcribe` nunca).
   `CacheKey()` es un hash de cada ajuste que cambia el texto: una caché hecha con otros ajustes vuelve vacía.
4. `DetectSpeech` → la lista de fragmentos (`TimeRange`s).
5. `TranscribeRegionsAsync` → los segmentos, y cuántos fragmentos vinieron de la caché.
6. La línea de log dice cuántos fragmentos se reutilizaron: la prueba visible de que la transcripción en vivo funcionó.
7. `finally { cache?.Save(); }`: incluso ante una cancelación o un error, los fragmentos hechos hasta ese momento se
   escriben. Una reunión interrumpida al apagar se retoma sin rehacerlos.

La sobrecarga de dos argumentos sin `useCache` llama a esta con `useCache: false`.

### `PretranscribeAsync` (mientras se graba)

```csharp
public async Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) =>
    (await PretranscribeAsync(wavPath, "", PcmTrackReader.LiveMargin, cancellationToken)).Covered;

public async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken)
{
    EnsureLoaded();
    using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
    var cache = ChunkCache.Load(wavPath, CacheKey());
    try
    {
        var stable = reader.Duration - margin;
        var regions = DetectSpeech(reader, cache).Where(r => r.End <= stable).ToList();
        var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress: null, cancellationToken);
        // ... Log.Debug of new chunks
        return new LiveTrackPass(stable > TimeSpan.Zero ? stable : TimeSpan.Zero, segments);
    }
    finally
    {
        cache.Save();
    }
}
```

- La pista **todavía la está escribiendo** el grabador. `PcmTrackReader` la abre con
  `FileShare.ReadWrite | FileShare.Delete` y solo lee hasta donde cubre la última actualización de la cabecera WAV.
- `stable = Duration − margin`, por defecto `LiveMargin` (30 s). Los fragmentos que terminan en los últimos 30
  segundos se dejan en paz: la persona puede seguir hablando, y más audio podría hacer que el fragmento terminara en
  otro punto. El comentario de `LiveMargin` dice que es *"longer than the gap, padding and chunk length that decide
  where a transcription chunk ends"* (1 s + 0.25 s + 28 s < 30 s).
- Con la detección de tareas activada (`TaskDetection.FastMargin`), el margen es de 3 s, así que la voz se transcribe
  en cuanto terminó con una pausa corta. Un fragmento cortado de otra forma ahí no coincide al final (ver
  [`ChunkCache`](#chunkcache)) y se vuelve a transcribir: la transcripción final es la misma.
- La caché guarda texto sin etiquetas de hablante. La sobrecarga de dos argumentos pasa `""`; `LiveTranscription`
  pasa "Me" / "Others" cuando un compañero lee las líneas. La pasada final las pone en cualquier caso.
- El resultado: `Covered` (hasta dónde está hecha la pista) alimenta `LiveTranscription.Covered`; `Segments` (todos los
  segmentos transcritos hasta ahora, reutilizados de la caché o nuevos) alimentan la transcripción en vivo de la
  detección de tareas.

Medido en el commit `8679dc9`: *"on a copy of a 22-minute meeting, 389 segments were identical, and the final
pass took 6 s instead of 138 s."*

### `CacheKey` (qué hace válido un fragmento en caché)

```csharp
private string CacheKey() => Earshot.Core.CacheKey.For(
    Path.GetFileName(ModelPath),
    new FileInfo(ModelPath).Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
    _transcription.Language.ToLowerInvariant(),
    BuildPrompt(_transcription),
    _transcription.BeamSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    _transcription.FilterHallucinations ? "filter" : "raw",
    _model.UseVad && File.Exists(ModelCatalog.VadPath(_model)) ? "silero" : "energy");
```

`CacheKey.For` une las cadenas con el separador de unidad `\u001f`, les aplica SHA-256 y se queda con 16 caracteres
hexadecimales. Todo lo que puede cambiar el texto está ahí: el modelo (nombre **y tamaño**, de modo que un archivo
descargado de nuevo o reemplazado cuenta como distinto), el idioma, el prompt completo (prompt inicial + vocabulario),
el beam size, el filtro de alucinaciones y el tipo de VAD. **No** está: el runtime ni la GPU. Se espera que el texto
sea el mismo en CUDA, Vulkan o CPU; se aceptan pequeñas diferencias numéricas entre ellos.

> ⚠️ **Cuidado.** Añadir un nuevo ajuste que cambie la salida de Whisper (por ejemplo, una temperatura) sin
> añadirlo a `CacheKey()` haría que Earshot reutilizara fragmentos hechos con el valor antiguo.

### `TranscribeRegionsAsync` (fragmento a fragmento)

```csharp
var segments = new List<TranscriptSegment>();
var reused = 0;
WhisperProcessor? processor = null;
try
{
    for (var i = 0; i < regions.Count; i++)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var region = regions[i];
        if (cache?.Chunk(region, speaker) is { } cached)
        {
            segments.AddRange(cached);
            reused++;
            progress?.Report((i + 1d) / regions.Count);
            continue;
        }

        processor ??= BuildProcessor();
        var samples = reader.Read(region.Start, region.Duration);

        var minSamples = (int)(MinChunk.TotalSeconds * reader.SampleRate);
        if (samples.Length < minSamples)
        {
            Array.Resize(ref samples, minSamples); // whisper.cpp ignores inputs shorter than ~1 s
        }

        var chunk = new List<TranscriptSegment>();
        await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
        {
            var text = segment.Text.Trim();
            if (_transcription.FilterHallucinations && HallucinationFilter.IsHallucination(text))
            {
                continue;
            }

            var segmentEnd = region.Start + segment.End;
            chunk.Add(new TranscriptSegment(region.Start + segment.Start, segmentEnd > region.End ? region.End : segmentEnd, speaker, text, segment.Language));
        }

        segments.AddRange(chunk);
        cache?.SetChunk(region, chunk);
        progress?.Report((i + 1d) / regions.Count);
    }
}
finally
{
    if (processor is not null)
    {
        await processor.DisposeAsync();
    }
}
```

Línea a línea:

- `ThrowIfCancellationRequested()` en cada fragmento: cancelar (apagado, reunión descartada) se detiene entre
  fragmentos. Dentro de un fragmento, el token también se pasa a `ProcessAsync`.
- **Acierto de caché:** `cache.Chunk(region, speaker)` devuelve segmentos solo si se guardó un fragmento con
  **exactamente** el mismo inicio y fin (en ticks). Los segmentos vuelven etiquetados con el `speaker` actual.
- `processor ??= BuildProcessor()`: el `WhisperProcessor` (los ajustes de decodificación + el estado de whisper.cpp)
  se construye de forma diferida. Cuando todos los fragmentos vienen de la caché, Whisper ni siquiera llega a ejecutarse.
- `reader.Read(region.Start, region.Duration)`: acceso aleatorio por tiempo.
- **Fragmentos cortos:** `Array.Resize` extiende el array con ceros (silencio) hasta 1.2 s.
- `ProcessAsync` es un `IAsyncEnumerable<SegmentData>`: Whisper.net entrega cada segmento a medida que whisper.cpp
  lo termina. `segment.Start`/`End` son **relativos al fragmento**, así que se suma `region.Start`.
- El fin se **recorta** al fin del fragmento: las marcas de tiempo de Whisper pueden ir más allá del audio real
  (por ejemplo, dentro del relleno de ceros).
- `segment.Language` es el idioma que whisper.cpp usó para este fragmento (útil con `Language = "auto"`).
- Las alucinaciones se descartan **antes** de guardarse en caché, así que la caché almacena el texto filtrado (por
  eso `FilterHallucinations` está en la clave de la caché).
- `cache?.SetChunk(region, chunk)` se llama **incluso cuando `chunk` está vacío**: "transcrito, no se dijo nada"
  también se recuerda, para que un fragmento silencioso no se vuelva a intentar.
- `finally`: el processor tiene memoria nativa y hay que liberarlo (`DisposeAsync`).
- Después del bucle, `if (regions.Count == 0) progress?.Report(1);`: una pista silenciosa también informa 100%.

### `BuildProcessor` (ajustes de decodificación)

```csharp
var builder = _factory!.CreateBuilder();
builder = string.Equals(_transcription.Language, "auto", StringComparison.OrdinalIgnoreCase)
    ? builder.WithLanguageDetection()
    : builder.WithLanguage(_transcription.Language.ToLowerInvariant());
var prompt = BuildPrompt(_transcription);
if (prompt is not null)
{
    builder = builder.WithPrompt(prompt);
}

if (_transcription.BeamSize > 1)
{
    builder = builder.WithBeamSearchSamplingStrategy(beam => beam.WithBeamSize(_transcription.BeamSize));
}

if (_model.Threads > 0)
{
    builder = builder.WithThreads(_model.Threads);
}

return builder.Build();
```

- **Idioma:** `"auto"` → Whisper detecta el idioma (de cada fragmento, ya que cada fragmento es una llamada
  aparte); si no, el código ISO lo fuerza. Forzarlo es más fiable cuando conoces el idioma; auto maneja reuniones
  que cambian de idioma.
- **Prompt:** el prompt inicial + el vocabulario (ver `BuildPrompt`).
- **Beam size:** solo se define cuando es > 1. Con 1, Whisper.net mantiene su estrategia **greedy** por defecto.
  Por qué greedy es el valor por defecto: *"Beam search (`Transcription.BeamSize = 5`) was about 40% slower with no
  better text, and now and then it dropped a phrase"* (README, "Accuracy and speed"; commit `aab6fad`).
- **Threads:** solo cuando están definidos; 0 deja el valor por defecto de Whisper.net.
- Todo lo demás (temperature fallback, umbral de no-voz...) queda con los valores por defecto de whisper.cpp.

### `DetectSpeech` (encontrar los fragmentos)

```csharp
var raw = new List<TimeRange>();
var windowSamples = (int)(VadWindow.TotalSeconds * reader.SampleRate);
WhisperVadProcessor? processor = null;
var vadTried = false;

try
{
    var index = 0;
    for (long start = 0; start < reader.SampleCount; start += windowSamples, index++)
    {
        // A complete window always gives the same speech: keep it, so a growing track is analysed once.
        var complete = start + windowSamples <= reader.SampleCount;
        if (complete && cache?.Window(index) is { } known)
        {
            raw.AddRange(known);
            continue;
        }

        if (!vadTried)
        {
            processor = CreateVadProcessor();
            vadTried = true;
        }

        var samples = reader.Read(start, windowSamples);
        var offset = TimeSpan.FromSeconds((double)start / reader.SampleRate);
        var found = new List<TimeRange>();
        if (processor is not null)
        {
            foreach (var vad in processor.DetectSpeech(samples))
            {
                found.Add(new TimeRange(offset + vad.Start, offset + vad.End));
            }
        }
        else
        {
            found.AddRange(EnergySpeechDetector.Detect(samples, reader.SampleRate, offset));
        }

        if (complete)
        {
            cache?.SetWindow(index, found);
        }

        raw.AddRange(found);
    }
}
finally
{
    processor?.Dispose();
}

// Pad before grouping so words cut at a window/VAD boundary are kept.
return SpeechRegions.Group(SpeechRegions.Pad(raw, Padding, reader.Duration), MaxGap, MaxChunk);
```

Línea a línea:

- El bucle recorre la pista en **ventanas de 5 minutos** (`windowSamples` = 4 800 000 muestras a 16 kHz).
- `complete`: la ventana está grabada por completo. Solo las ventanas completas se guardan en caché. La última
  ventana, parcial, de una pista en crecimiento se analiza de nuevo en cada pasada (cada vez tiene más audio).
- `vadTried`: el processor del VAD se crea como mucho una vez por llamada, y solo si alguna ventana no está en caché.
- `processor.DetectSpeech(samples)`: Silero devuelve rangos relativos a la ventana; `offset` los convierte en absolutos.
- Sin Silero → `EnergySpeechDetector.Detect`.
- Al final: **ampliar y luego agrupar**. El relleno (250 ms) hace que los rangos que tocan un límite de ventana se
  solapen, y `Group` los vuelve a unir en un solo fragmento. Sin ampliar primero, una palabra partida exactamente en
  5:00.000 podría convertirse en dos fragmentos de media palabra.

**Ejemplo resuelto** (tiempos *ilustrativos*). Silero encuentra `[10.0–14.0]`, `[14.6–20.0]`, `[45.0–46.0]`:

| Paso | Rangos |
|---|---|
| en bruto | 10.0–14.0, 14.6–20.0, 45.0–46.0 |
| `Pad` 0.25 s | 9.75–14.25, 14.35–20.25, 44.75–46.25 |
| `Group` hueco ≤ 1 s, longitud ≤ 28 s | **9.75–20.25** (hueco 0.1 s, longitud 10.5 s), **44.75–46.25** (hueco 24.5 s) |
| `TranscribeRegionsAsync` | el fragmento 2 dura 1.5 s ≥ 1.2 s, no se rellena con ceros |

### `CreateVadProcessor`

```csharp
if (!_model.UseVad || _vadUnavailable)
{
    return null;
}

try
{
    if (_vadFactory is null)
    {
        var vadPath = ModelCatalog.VadPath(_model);
        if (!File.Exists(vadPath))
        {
            Log.Warning("Silero VAD model not found; using the energy-based detector. Run 'earshot models download' to fetch it.");
            _vadUnavailable = true;
            return null;
        }

        _vadFactory = WhisperVadFactory.FromPath(vadPath);
    }

    return _vadFactory.CreateBuilder()
        .WithThreshold(VadThreshold)
        .WithMinSpeechDuration(VadMinSpeech)
        .WithMinSilenceDuration(VadMinSilence)
        .WithSpeechPadding(VadSpeechPadding)
        .Build();
}
catch (Exception ex)
{
    Log.Error("Could not load the VAD model; using the energy-based detector.", ex);
    _vadUnavailable = true;
    return null;
}
```

- `Model.UseVad = false` → siempre el detector de energía.
- Archivo ausente o error de carga → aviso/error **una sola vez** (`_vadUnavailable`), y a partir de ahí el detector
  de energía. La transcripción nunca falla por culpa del VAD.
- Silero se ejecuta a través del soporte de VAD propio de whisper.cpp (`WhisperVadFactory`, archivo de modelo
  `ggml-silero-v6.2.0.bin`), no a través de ONNX.

### `BuildPrompt` (prompt inicial + vocabulario)

```csharp
public static string? BuildPrompt(TranscriptionOptions transcription)
{
    var words = transcription.Vocabulary.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    var parts = new List<string>();
    if (!string.IsNullOrWhiteSpace(transcription.InitialPrompt))
    {
        parts.Add(transcription.InitialPrompt.Trim());
    }

    if (words.Count > 0)
    {
        parts.Add(string.Join(", ", words) + ".");
    }

    return parts.Count == 0 ? null : string.Join(" ", parts);
}
```

El prompt es un texto que Whisper "ya ha oído" antes del audio. Inclina la ortografía hacia las palabras que contiene.
El comentario XML explica el orden: *"Whisper keeps only the end of a long prompt, so the vocabulary goes
last."* Ejemplo de la prueba `Prompt_is_the_initial_prompt_then_the_vocabulary`:

- `InitialPrompt = "  Reunião sobre NFS-e.  "`, `Vocabulary = ["Braskem", " SEFIN ", "", "braskem", "Nota do Milhão"]`
- → `"Reunião sobre NFS-e. Braskem, SEFIN, Nota do Milhão."` (sin espacios sobrantes, vacíos descartados, `braskem`
  deduplicado sin distinguir mayúsculas y minúsculas, conservando la primera grafía).

Es `public static` porque `VocabularyList.IsTooLong` y `earshot vocabulary` miden su longitud.

### `EnsureLoaded` (cargar el modelo)

```csharp
if (_factory is not null)
{
    return;
}

var path = ModelPath;
if (!File.Exists(path))
{
    throw new FileNotFoundException($"Whisper model not found at '{path}'. Run 'earshot models download {_model.Name}'.", path);
}

ConfigureRuntime(_model);
int? chosen;
lock (RuntimeGate)
{
    chosen = _autoGpuDevice;
}

var device = _model.GpuDevice >= 0 ? _model.GpuDevice : chosen ?? 0;
_factory = WhisperFactory.FromPath(path, FactoryOptions(device));
LoadedRuntime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
device = ResolveGpuDevice(path, device);

var gpu = _model.UseGpu ? GpuDevices.Name(device) : null;
Log.Info(ModelLoadLog.Message(Path.GetFileName(path), LoadedRuntime, gpu));
SuggestCudaOnce();
```

1. Ya cargado → no hay nada que hacer.
2. Falta el archivo del modelo → un error claro con la solución.
3. `ConfigureRuntime` (una vez por proceso): orden de runtimes, preparación de CUDA, hook de log.
4. En qué GPU empezar: el `Model.GpuDevice` del usuario si está definido (≥ 0); si no, el dispositivo elegido
   antes en este proceso (`_autoGpuDevice`); si no, 0.
5. `WhisperFactory.FromPath` carga el modelo. **Es en este momento cuando whisper.cpp carga `whisper.dll` por primera
   vez** e imprime en el log su lista de GPUs, que `GpuDevices.Observe` lee (ver `ConfigureRuntime`).
6. `RuntimeOptions.LoadedLibrary` dice qué runtime se cargó realmente.
7. `ResolveGpuDevice` puede volver a cargar el modelo en una GPU mejor (abajo).
8. La línea de log `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).`
   la escribe `ModelLoadLog.Message`; `earshot gpu` la vuelve a leer más tarde.
9. `SuggestCudaOnce` puede registrar el aviso de CUDA.

### `ResolveGpuDevice` (GPU dedicada vs integrada)

```csharp
private int ResolveGpuDevice(string path, int device)
{
    if (!_model.UseGpu || _model.GpuDevice >= 0)
    {
        return device;
    }

    int preferred;
    lock (RuntimeGate)
    {
        _autoGpuDevice ??= GpuDevices.PreferredIndex(GpuDevices.Snapshot()) ?? 0;
        preferred = _autoGpuDevice.Value;
    }

    if (preferred != device)
    {
        _factory!.Dispose();
        device = preferred;
        _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
    }

    return device;
}
```

**El problema.** Los portátiles suelen listar la GPU integrada (Intel UHD, parte de la CPU, que comparte la memoria
del sistema) como dispositivo 0 y la GPU dedicada (NVIDIA) como dispositivo 1. whisper.cpp usa el dispositivo 0 por
defecto. Medido en el commit `aab6fad`: *"an 8-minute meeting went from ~9 min on an Intel UHD to 71 s on the RTX 3070
with Vulkan."*

**La solución.** Whisper.net no tiene una API para listar GPUs. Pero whisper.cpp las **escribe en el log** mientras
carga el modelo. Así que:

1. La primera carga ocurre en el dispositivo 0 (todavía no conocemos la lista).
2. Durante esa carga, `GpuDevices` recoge los dispositivos del log.
3. `PreferredIndex`: si el dispositivo 0 es integrado y existe uno dedicado, se elige ese.
4. Si es distinto del dispositivo recién cargado, **se libera y se carga de nuevo** en el correcto. Esto cuesta una
   carga extra, una vez por proceso: las instancias posteriores empiezan directamente en `_autoGpuDevice`.

El usuario puede saltarse todo esto con `Model.GpuDevice` ≥ 0, o desactivar la GPU con `Model.UseGpu = false`.

Por qué la lectura y la escritura de `_autoGpuDevice` ocurren bajo `RuntimeGate`: commit `dd1a897` — *"Before, a
second model loading alongside the first could stay on device 0 (often the integrated GPU)."* Con `??=` bajo el lock,
la primera instancia que llega decide, y cualquier otra instancia que se haya cargado en otro dispositivo se mueve.

### `SuggestCudaOnce`

```csharp
if (!_model.UseGpu || LoadedRuntime == "Cuda" || !_model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase))
{
    return;
}

lock (RuntimeGate)
{
    if (_cudaHintShown || CudaRuntime.IsInstalled(_model) || !CudaRuntime.HasNvidiaDriver())
    {
        return;
    }

    _cudaHintShown = true;
}

Log.Info("NVIDIA GPU found: 'earshot gpu install' adds the CUDA runtime, about twice as fast as Vulkan.");
```

Muestra el aviso solo cuando: la GPU está activada, CUDA no es el runtime cargado, el usuario no quitó `Cuda` de
`Model.Runtimes`, CUDA no está instalado y existe un driver de NVIDIA (`nvcuda.dll` se carga). Una vez por proceso.

### `FactoryOptions`

```csharp
private WhisperFactoryOptions FactoryOptions(int device) => new()
{
    UseGpu = _model.UseGpu,
    GpuDevice = device,
    UseFlashAttention = _model.UseGpu && _model.FlashAttention,
};
```

Flash attention es una forma más rápida de calcular las capas de atención en la GPU, con el mismo resultado ("faster,
same text", según el comentario de documentación del ajuste). Solo se aplica en la GPU.

### `ConfigureRuntime` (orden de runtimes, una vez por proceso)

```csharp
lock (RuntimeGate)
{
    // The native library can only be loaded once per process.
    if (_runtimeConfigured)
    {
        return;
    }

    if (model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase) && CudaRuntime.Prepare(model))
    {
        RuntimeOptions.LibraryPath = CudaRuntime.LoaderPath(model);
    }

    var order = model.Runtimes
        .Select(r => Enum.TryParse<RuntimeLibrary>(r, ignoreCase: true, out var lib) ? lib : (RuntimeLibrary?)null)
        .OfType<RuntimeLibrary>()
        .Distinct()
        .ToList();
    if (!order.Contains(RuntimeLibrary.Cpu))
    {
        order.Add(RuntimeLibrary.Cpu);
    }

    RuntimeOptions.RuntimeLibraryOrder = order;

    // whisper.cpp and the library loader explain here why a runtime (e.g. CUDA) was skipped.
    Whisper.net.Logger.LogProvider.AddLogger((level, message) =>
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            GpuDevices.Observe(message);
            var name = level.ToString();
            var important = name.Contains("Error", StringComparison.OrdinalIgnoreCase) || name.Contains("Warn", StringComparison.OrdinalIgnoreCase);
            Log.Write(important ? LogLevel.Warning : LogLevel.Debug, "whisper: " + message.Trim());
        }
    });
    _runtimeConfigured = true;
}
```

1. **Preparación de CUDA.** Si `Cuda` está en la lista y `earshot gpu install` puso el runtime en la carpeta de
   modelos, `CudaRuntime.Prepare` carga las DLLs de NVIDIA y `RuntimeOptions.LibraryPath` apunta Whisper.net a esa
   carpeta. Whisper.net encuentra entonces `runtimes/cuda/win-x64/whisper.dll` allí.
2. **El orden.** `Model.Runtimes` (por defecto `["Cuda", "Vulkan", "Cpu"]`) se convierte en el
   `RuntimeLibraryOrder` de Whisper.net. Los nombres desconocidos se saltan (el validador ya los rechaza). **La CPU
   siempre se añade al final**, de modo que una máquina sin ningún runtime de GPU sigue transcribiendo.
3. **El hook de log.** Cada mensaje de log nativo va a `GpuDevices.Observe` (para conocer las GPUs) y al log de
   Earshot: errores y avisos como avisos, el resto en nivel Debug. `EARSHOT_LOG_LEVEL=Debug` muestra por qué se
   saltó un runtime (commit `aab6fad`).

Whisper.net prueba entonces cada runtime en orden y se queda con el primero que se carga. El `earshot.exe` de la
release incluye los runtimes de CPU y Vulkan (paquetes `Whisper.net.Runtime` y `Whisper.net.Runtime.Vulkan` en
[`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj)); el paquete CUDA solo se incluye en builds
hechos con `-p:EarshotCuda=true`, porque CUDA es demasiado grande para distribuirlo (ver `CudaRuntime`).

```mermaid
sequenceDiagram
    participant T as WhisperTranscriber
    participant C as CudaRuntime
    participant W as Cargador de Whisper.net
    participant G as GpuDevices
    T->>C: Prepare(model)
    C-->>T: true si está instalado y las DLLs de NVIDIA cargan
    T->>W: RuntimeLibraryOrder = Cuda, Vulkan, Cpu
    T->>W: WhisperFactory.FromPath(model, dispositivo 0)
    W->>W: prueba Cuda → ¿falla? prueba Vulkan → ok
    W-->>G: líneas de log "ggml_vulkan: 0 = Intel... uma: 1"
    W-->>T: LoadedLibrary = Vulkan
    T->>G: PreferredIndex(Snapshot())
    G-->>T: 1 (dedicada)
    T->>W: dispose, FromPath(model, dispositivo 1)
    T->>T: Log "Loaded model ... on runtime Vulkan (NVIDIA ...)"
```

### `Dispose`

Libera `_factory` y `_vadFactory` (ambos tienen memoria nativa: los pesos del modelo, en la GPU cuando se usa una).
`SessionTranscriber` usa `using var transcriber = transcriberFactory();`, así que el modelo se libera cuando termina
la transcripción de la reunión.

---

## `TimeRange` y `SpeechRegions`

Archivo: [`SpeechRegions.cs`](../../../../src/Earshot.Core/Transcription/SpeechRegions.cs).

```csharp
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Duration => End - Start;
}
```

Un `readonly record struct`: un tipo de valor pequeño con igualdad por valor, de modo que `[Range(1, 4), Range(10, 12.5)]`
se puede comparar con `Assert.Equal` en las pruebas. Lo usan el VAD, la caché de fragmentos y `VoiceTeacher`.

`SpeechRegions` es estático y puro (sin E/S), lo que lo hace fácil de probar.

### `Group(ranges, maxGap, maxLength)`

```csharp
foreach (var range in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
{
    if (current is { } c && range.Start - c.End <= maxGap && range.End - c.Start <= maxLength)
    {
        current = new TimeRange(c.Start, range.End > c.End ? range.End : c.End);
        continue;
    }

    if (current is { } done)
    {
        result.Add(done);
    }

    current = range;
}
// ... add the last one
// A single VAD range can itself be longer than maxLength: split it.
return result.SelectMany(range => Split(range, maxLength)).ToList();
```

- Los rangos vacíos o invertidos se descartan; el resto se ordena por inicio.
- Un rango se une al fragmento actual cuando el hueco es ≤ `maxGap` **y** el fragmento unido seguiría siendo
  ≤ `maxLength`. Los rangos que se solapan dan un hueco negativo, así que siempre se unen (si son lo bastante cortos).
- `range.End > c.End ? range.End : c.End` maneja un rango contenido dentro del actual.
- Un solo rango más largo que `maxLength` (alguien que habla un minuto sin una pausa de 500 ms) se corta en
  trozos con `Split`: la prueba `Splits_ranges_longer_than_max_length` convierte 0–70 s en 0–30, 30–60, 60–70 con
  `maxLength` de 30 s.

### `Pad(ranges, padding, duration)`

Añade `padding` a ambos lados, recortado a `[0, duration]`, y descarta los rangos que quedaron vacíos.

| Método | ¿Puro? | Propósito |
|---|---|---|
| `Group` | sí | unir rangos cercanos, limitar la longitud |
| `Pad` | sí | ensanchar rangos, recortar a la pista |
| `Split` (privado) | sí | cortar un rango largo en trozos de `maxLength`, el último más corto |

> ⚠️ **Cuidado.** `Split` corta en tiempos fijos, posiblemente en mitad de una palabra. Whisper puede entonces
> deformar la palabra del corte. Es raro (requiere 28 s sin una pausa de 500 ms) y se acepta.

---

## `EnergySpeechDetector`

Archivo: [`EnergySpeechDetector.cs`](../../../../src/Earshot.Core/Transcription/EnergySpeechDetector.cs).

El VAD de respaldo: sin modelo, solo volumen. Se usa cuando Silero falta o está desactivado, y lo usa `VoiceTeacher`
para encontrar la voz dentro de una línea de la transcripción ([Diarización](core-diarization.md#voiceproblem-voicelesson-y-voiceteacher)).

```csharp
public static IReadOnlyList<TimeRange> Detect(ReadOnlySpan<float> samples, int sampleRate, TimeSpan offset, float threshold = 0.01f)
{
    var frameSize = sampleRate * FrameMilliseconds / 1000;   // 30 ms → 480 samples at 16 kHz
    // ...
    for (var frame = 0; frame < frames; frame++)
    {
        var slice = samples.Slice(frame * frameSize, frameSize);
        var sum = 0d;
        foreach (var sample in slice)
        {
            sum += sample * sample;
        }

        var rms = Math.Sqrt(sum / frameSize);
        if (rms >= threshold)
        {
            speechStartFrame ??= frame;
        }
        else if (speechStartFrame is { } startFrame)
        {
            ranges.Add(ToRange(startFrame, frame, frameSize, sampleRate, offset));
            speechStartFrame = null;
        }
    }
    // a range still open at the end is closed at the last frame
}
```

- Divide las muestras en tramas de 30 ms (480 muestras a 16 kHz).
- Calcula el **RMS** (raíz cuadrática media) de cada trama: el "volumen medio". Las muestras son floats en
  [−1, 1]; `0.01` equivale a unos −40 dBFS (20·log10(0.01)). Ver [RMS y decibelios](../08-concepts/rms-and-decibels.md).
- Una racha de tramas fuertes es un rango. Las muestras finales que no llenan una trama entera se ignoran.
- *"Conservative: it prefers keeping a bit of silence over dropping speech"* (comentario de documentación). Cualquier
  ruido por encima de −40 dBFS cuenta como voz, así que Whisper recibe más audio que con Silero, y más ocasiones de
  alucinar. Esa es una de las razones por las que existe `HallucinationFilter`.

La prueba `Detects_a_loud_region_with_offset` comprueba que un segundo fuerte en 301–302 s (con un offset de 300 s)
se encuentra con una precisión de una trama.

---

## `ChunkCache`

Archivo: [`ChunkCache.cs`](../../../../src/Earshot.Core/Transcription/ChunkCache.cs).

**Qué es:** la memoria de lo que ya se calculó para una pista, guardada a su lado como
`me.wav.chunks.json` / `others.wav.chunks.json`. Dos tipos de entradas:

| Entrada | Clave | Valor | Se escribe cuando |
|---|---|---|---|
| Ventana | índice de una ventana VAD **completa** de 5 minutos | los rangos de voz en bruto encontrados en ella | `DetectSpeech` analizó una ventana completa |
| Fragmento | `Start` y `End` exactos (ticks) | los segmentos (inicio, fin, texto, idioma), sin hablante | se transcribió un fragmento (aunque no tenga texto) |

```csharp
public static ChunkCache Load(string wavPath, string key) => new(JsonCacheFile<CacheData>.Load(PathFor(wavPath), key, "transcription"));

public IReadOnlyList<TranscriptSegment>? Chunk(TimeRange range, string speaker) =>
    Data.Chunks.FirstOrDefault(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks) is { } chunk
        ? chunk.Segments.Select(s => new TranscriptSegment(TimeSpan.FromTicks(s.Start), TimeSpan.FromTicks(s.End), speaker, s.Text, s.Language)).ToList()
        : null;
```

### Las reglas de reutilización

1. **Mismos ajustes o nada.** `JsonCacheFile.Load` compara la `Key` guardada con el `CacheKey()` actual.
   Distinta → toda la caché se trata como vacía (y se sobrescribe en el siguiente guardado). Un archivo ilegible
   (JSON corrupto) también cuenta como vacío, con un aviso.
2. **Coincidencia exacta de fragmento.** Un fragmento solo se reutiliza si existe un fragmento con el *mismo* inicio
   y fin en ticks (1 tick = 100 ns). Prueba: `Range(0.75, 4.3)` no coincide con un `Range(0.75, 4.25)` guardado.
3. **Solo ventanas completas.** Una ventana VAD parcial nunca se guarda.
4. **Los resultados vacíos cuentan.** `Chunk` devuelve una lista vacía (no `null`) para un fragmento transcrito sin texto.
5. **Solo se escribe cuando cambia.** `Save()` escribe (de forma atómica, a través de un archivo temporal) solo cuando
   se llamó a `SetWindow` o `SetChunk` desde el último guardado. Un fallo al escribir solo cuesta tiempo más adelante:
   se registra en el log, nunca se lanza.

Por qué la coincidencia exacta es segura: si la pasada en vivo y la pasada final encuentran la misma voz, producen los
mismos fragmentos y el texto es idéntico. Si algo difiere (más audio cambió dónde termina un fragmento), el fragmento
simplemente no coincide y Whisper se ejecuta de nuevo. El README expone el objetivo: *"reused only when it matches
exactly, so the transcript is the same as one made after the meeting."*

El formato del archivo lo fija una prueba (`The_file_keeps_its_format_and_is_written_only_when_something_changed`):

```json
{"Key":"k","Windows":[{"Index":0,"Ranges":[[10000000,40000000]]}],"Chunks":[{"Start":10000000,"End":40000000,"Segments":[{"Start":10000000,"End":20000000,"Text":"Oi.","Language":"pt"}]}]}
```

| Miembro | Propósito |
|---|---|
| `PathFor(wav)` | `wav + ".chunks.json"` |
| `ChunkCount` | número de fragmentos guardados (pruebas) |
| `Window(index)` / `SetWindow(index, ranges)` | leer / reemplazar los rangos de una ventana |
| `Chunk(range, speaker)` / `SetChunk(range, segments)` | leer / reemplazar los segmentos de un fragmento |
| `Save()` | escribir si cambió |
| `CacheData`, `CachedWindow`, `CachedChunk`, `CachedSegment` | formas JSON privadas (ticks como `long`) |

---

## `TranscriptSegment`, `TranscriptLanguage`, `TranscriptMerger`

Archivo: [`TranscriptSegment.cs`](../../../../src/Earshot.Core/Transcription/TranscriptSegment.cs).

### `TranscriptSegment`

```csharp
public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Speaker, string Text, string? Language = null);
```

Una línea de una transcripción antes de darle formato. Inmutable: el pipeline cambia los hablantes con `segment with { Speaker = ... }`.
`Language` es el código ISO que Whisper usó para ese segmento.

### `TranscriptLanguage.Resolve`

Con `Language = "auto"` la cabecera de la transcripción diría `language: auto`, lo que no dice nada. Desde el commit
`1473a1c` dice el idioma en el que está escrita **la mayor parte del texto**:

```csharp
return segments
    .Where(s => !string.IsNullOrWhiteSpace(s.Language))
    .GroupBy(s => s.Language!.Trim().ToLowerInvariant())
    .OrderByDescending(g => g.Sum(s => s.Text.Length))
    .Select(g => g.Key)
    .FirstOrDefault() ?? configured;
```

Ponderado por caracteres, no por número de segmentos, de modo que muchos "Ok." en inglés no superan en votos a frases
largas en portugués (prueba `Auto_reports_the_language_most_of_the_text_is_in`). Un idioma configurado siempre gana.

### `TranscriptMerger.Merge(segments, joinGap)`

```csharp
foreach (var segment in segments.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Start).ThenBy(s => s.Speaker, StringComparer.Ordinal))
{
    var text = segment.Text.Trim();
    if (result.Count > 0 && result[^1] is var last && last.Speaker == segment.Speaker && segment.Start - last.End <= joinGap)
    {
        result[^1] = last with { End = segment.End > last.End ? segment.End : last.End, Text = $"{last.Text} {text}" };
        continue;
    }

    result.Add(segment with { Text = text });
}
```

Intercala ambas pistas por hora de inicio (los empates se deshacen por nombre de hablante, para que el orden sea
determinista) y une en un solo párrafo los segmentos consecutivos del mismo hablante separados por menos de `joinGap`
(2 s en `SessionTranscriber` y `TranscribeCommand`). Los segmentos en blanco se descartan.

---

## `HallucinationFilter`

Archivo: [`HallucinationFilter.cs`](../../../../src/Earshot.Core/Transcription/HallucinationFilter.cs).

Whisper se entrenó con vídeos de internet con subtítulos. En el silencio o en el ruido a veces "oye" las frases hechas
de esos datos: despedidas de YouTube, créditos de subtítulos. Ver [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md).

```csharp
// Only unambiguous signatures: short real utterances ("obrigado", "thank you", "tchau") are
// common at the end of meetings and must be kept.
private static readonly HashSet<string> KnownPhrases = new(StringComparer.Ordinal)
{
    // English
    "thank you for watching", "thanks for watching", "please subscribe", "subscribe to the channel",
    "like and subscribe", "music", "silence", "applause",
    // Portuguese
    "obrigado por assistir", "obrigada por assistir", "legendas pela comunidade amara org",
    "inscreva se no canal", "se inscreva no canal", "musica", "silencio", "aplausos",
    // Spanish
    "gracias por ver", "subtitulos realizados por la comunidad de amara org", "suscribete al canal",
};

private static readonly string[] KnownFragments = ["amara org", "legendas pela comunidade", "subtitulos realizados por"];

public static bool IsHallucination(string text)
{
    var normalized = Normalize(text);
    return normalized.Length == 0 ||
           KnownPhrases.Contains(normalized) ||
           KnownFragments.Any(fragment => normalized.Contains(fragment, StringComparison.Ordinal));
}
```

Tres reglas: un segmento se descarta cuando (1) no tiene ninguna letra ni dígito (`"..."`, `"  "`), (2) todo su texto
normalizado es una frase conocida, o (3) contiene en cualquier parte un fragmento de créditos de subtítulos. Una frase
conocida *dentro* de una frase real más larga se conserva: solo se comparan segmentos enteros.

### `Normalize`

```csharp
// Lowercase, strip accents and punctuation, collapse whitespace.
var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
// ... skip NonSpacingMark characters (the accents), keep letters and digits, turn every run of anything else into one space
```

`NormalizationForm.FormD` separa `"ç"` en `"c"` + una cedilla combinante; descartar los caracteres `NonSpacingMark`
quita los acentos. Prueba: `"  Música, E... AÇÃO! "` → `"musica e acao"`. `"[Música]"` → `"musica"`, una frase
conocida. `"Amara.org"` → `"amara org"`, un fragmento. `EchoFilter` reutiliza `Normalize` (es `internal`).

---

## `EchoFilter`

Archivo: [`EchoFilter.cs`](../../../../src/Earshot.Core/Transcription/EchoFilter.cs).

Sin auriculares, el micrófono capta a los otros participantes desde los altavoces. Entonces la misma frase está en
ambas pistas, y la transcripción la mostraría dos veces: una como "Others", otra como "Me".

```csharp
private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1.5);
private const double SimilarityThreshold = 0.6;

public static IReadOnlyList<TranscriptSegment> Remove(IReadOnlyList<TranscriptSegment> segments, string meLabel, string othersLabel)
{
    var others = segments.Where(s => s.Speaker == othersLabel).Select(s => (Segment: s, Words: Words(s.Text))).ToList();
    if (others.Count == 0)
    {
        return segments;
    }

    return segments.Where(segment =>
    {
        if (segment.Speaker != meLabel)
        {
            return true;
        }

        var words = Words(segment.Text);
        return !others.Any(other =>
            segment.Start <= other.Segment.End + Tolerance &&
            other.Segment.Start <= segment.End + Tolerance &&
            Similarity(words, other.Words) >= SimilarityThreshold);
    }).ToList();
}

internal static double Similarity(IReadOnlyCollection<string> me, IReadOnlyCollection<string> others)
{
    if (me.Count == 0)
    {
        return 0;
    }

    var set = others.ToHashSet(StringComparer.Ordinal);
    return (double)me.Count(set.Contains) / me.Count;
}
```

Un segmento "Me" se descarta cuando algún segmento "Others":

1. **se solapa con él en el tiempo**, con 1.5 s de tolerancia a cada lado (`a.Start ≤ b.End + 1.5 s` y
   `b.Start ≤ a.End + 1.5 s`), y
2. **dice (casi) las mismas palabras**: al menos el 60% de las palabras de "Me" (normalizadas) aparecen en el segmento "Others".

Solo se descartan segmentos "Me": la pista de loopback ("Others") es el original limpio.

**Ejemplo resuelto** (de la prueba `Drops_me_segments_that_repeat_what_others_said_at_the_same_time`):

- Others (2–8 s): "O cliente precisa de uma integração com a API de pagamentos **a fim** de janeiro."
- Me (2–8 s): "O cliente precisa de uma integração com a API de pagamentos **no final** de janeiro."
- Me tiene 15 palabras; 13 de ellas (todas menos `no`, `final`) están en el conjunto de Others → 13/15 ≈ 0.87 ≥ 0.6 → descartado.
- Me (10–12 s): "Perfeito, eu cuido disso." → ningún segmento Others que se solape → se conserva.

La medida es asimétrica a propósito: pregunta "¿está *mi* línea contenida en la suya?", de modo que un eco que solo
captó parte de una frase larga también se elimina.

`SessionTranscriber` lo ejecuta solo cuando `Transcription.RemoveEcho` está activado (por defecto), sobre las
etiquetas genéricas (antes de que la diarización renombre "Others").

> ⚠️ **Cuidado.** Una respuesta corta y real de "Me" que repite a la otra persona en el mismo momento ("Sim." mientras
> ella dice "Sim.") coincide al 100% y también se descarta. Es el precio de eliminar el eco.

---

## `VocabularyList`

Archivo: [`VocabularyList.cs`](../../../../src/Earshot.Core/Transcription/VocabularyList.cs).

Edita `Transcription.Vocabulary`: palabras que Whisper debe escribir exactamente como están escritas (nombres de
clientes, sistemas, siglas). La usan la CLI (`earshot vocabulary add/remove`) y la app.

```csharp
/// Whisper reads at most 224 prompt tokens and keeps the end of a longer prompt. Portuguese and English text
/// averages roughly 3 characters per token, so past this many characters the first words start to be ignored.
public const int PromptBudgetCharacters = 600;
```

**El presupuesto.** El decodificador de texto de Whisper tiene un contexto de 448 tokens y acepta como prompt la mitad
como máximo (224). Un token es un trozo de palabra. Earshot no ejecuta un tokenizador para contar tokens; estima ~3
caracteres por token, de ahí los 600 caracteres. `IsTooLong` compara el prompt completo (`BuildPrompt`, así que el
prompt inicial también cuenta) con este presupuesto.

| Método | Qué hace |
|---|---|
| `Parse(arguments)` | Cada argumento es un término; las comas separan varios dentro de un argumento; los espacios internos se colapsan; los vacíos se descartan. `["Braskem, SEFIN", "  Nota   do Milhão ", ",", "NFS-e"]` → `["Braskem", "SEFIN", "Nota do Milhão", "NFS-e"]`. |
| `Add(transcription, terms)` | Añade términos nuevos (comprobación sin distinguir mayúsculas y minúsculas). Un término existente escrito de otra forma se **reescribe** con la nueva grafía. Devuelve lo que cambió. |
| `Remove(transcription, terms)` | Elimina sin distinguir mayúsculas y minúsculas; devuelve las grafías guardadas que se eliminaron. |
| `IsTooLong(transcription)` | `BuildPrompt(...).Length > 600`. |

El vocabulario surte efecto "from the next meeting, with no restart" (README): cada `WhisperTranscriber` lee
`options.Transcription` al crearse, y `LiveConfig` sustituye la sección `Transcription` cuando cambia el archivo de
configuración ([Configuración](core-configuration.md)).

---

## `ModelInfo` y `ModelCatalog`

Archivo: [`ModelCatalog.cs`](../../../../src/Earshot.Core/Transcription/ModelCatalog.cs).

```csharp
public sealed record ModelInfo(string Name, string FileName, string Size, string Description)
{
    public Uri DownloadUri => new($"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{FileName}");
}
```

El catálogo lista los modelos ggml oficiales de whisper.cpp en Hugging Face:

| Nombre | Archivo | Tamaño | Descripción (del código) |
|---|---|---|---|
| `large-v3-q5_0` (**por defecto**) | `ggml-large-v3-q5_0.bin` | 1.1 GB | Best accuracy, quantized. Recommended with a GPU. |
| `large-v3-turbo-q5_0` | `ggml-large-v3-turbo-q5_0.bin` | 574 MB | Near large-v3 accuracy, much faster. Good for CPU-only machines. |
| `large-v3-turbo` | `ggml-large-v3-turbo.bin` | 1.6 GB | Turbo, not quantized. |
| `large-v3` | `ggml-large-v3.bin` | 3.1 GB | Best accuracy, not quantized (needs lots of memory). |
| `medium-q5_0` | `ggml-medium-q5_0.bin` | 539 MB | Medium model, quantized. |
| `medium` | `ggml-medium.bin` | 1.5 GB | Medium model. |
| `small-q5_1` | `ggml-small-q5_1.bin` | 190 MB | Small and fast, lower accuracy. |
| `small` | `ggml-small.bin` | 488 MB | Small model. |
| `base-q5_1` | `ggml-base-q5_1.bin` | 60 MB | Very fast, for testing. |
| `base` | `ggml-base.bin` | 148 MB | Very fast, for testing. |
| `tiny` | `ggml-tiny.bin` | 78 MB | Fastest, lowest accuracy. |

"q5_0" / "q5_1" significan **cuantizado** a unos 5 bits por peso: ver [Cuantización de modelos](../08-concepts/model-quantization.md).
El README indica que el `large-v3` sin cuantizar *"wrote almost the same text as `large-v3-q5_0`, more slowly."*

También nombra los demás archivos de modelo:

| Constante | Archivo | Origen |
|---|---|---|
| `VadFileName` | `ggml-silero-v6.2.0.bin` | lo obtiene `WhisperGgmlDownloader` de Whisper.net |
| `SegmentationFileName` | `pyannote-segmentation-3-0.onnx` | `huggingface.co/csukuangfj/sherpa-onnx-pyannote-segmentation-3-0` (MIT) |
| `SpeakerEmbeddingFileName` | `wespeaker_en_voxceleb_resnet34.onnx` | release de sherpa-onnx en GitHub (CC BY 4.0) |

| Método | Qué devuelve |
|---|---|
| `Find(name)` | El modelo por nombre de catálogo **o** por nombre de archivo, sin distinguir mayúsculas y minúsculas. |
| `Directory(options)` | `Model.Directory` (con las variables de entorno expandidas, convertido en absoluto) o `%LOCALAPPDATA%\Earshot\models` (`EarshotPaths.ModelsDir`, que sigue a `EARSHOT_HOME`). |
| `ResolvePath(options)` | `Model.Path` si está definido (un modelo personalizado en cualquier lugar); si no, el archivo del catálogo en la carpeta. Un nombre desconocido se convierte en `ggml-<name>.bin`, así que un modelo con fine-tuning dejado en la carpeta funciona. |
| `FilePath`, `VadPath`, `SegmentationPath`, `SpeakerEmbeddingPath` | Archivos de la carpeta de modelos. |
| `DiarizationModelsPresent(options)` | Ambos archivos ONNX existen. |
| `IsModelFile(fileName)` | Cada archivo que Earshot descarga en la carpeta (incluidos los modelos de detalles a través de `DetailsCatalog`, y cualquier `ggml-*.bin`). Lo usa `ModelMover`. Los archivos `*.partial` **no** son archivos de modelo. |

---

## `ModelDownloader`

Archivo: [`ModelDownloader.cs`](../../../../src/Earshot.Core/Transcription/ModelDownloader.cs).

| Método | Origen | Seguridad |
|---|---|---|
| `DownloadAsync(model, destination, progress, ct)` | `ModelInfo.DownloadUri` | Escribe por streaming en `destination.partial` mediante `HashedDownload.ToStreamAsync`, continuando lo que ya hay; comprueba el número de bytes contra `Content-Length`; luego `File.Move` a su sitio. |
| `DownloadDiarizationModelsAsync(model, ct, progress)` | `SegmentationUri`, `SpeakerEmbeddingUri` | Salta los archivos ya presentes; cada uno como arriba. |
| `DownloadVadAsync(destination, ct)` | `WhisperGgmlDownloader.Default.GetGgmlSileroVadModelAsync(SileroVadType.V6_2_0)` | `.partial` y luego move, siempre desde el principio. |

**Una descarga interrumpida continúa.** El archivo `.partial` se queda en el disco. El siguiente intento lo abre,
retrocede 1 MB (`ResumeOverlap`: un corte de luz puede dejar el final sin escribir) y pide el resto con
`Range: bytes=<start>-`. Si el servidor responde con el archivo entero (sin `206 Partial Content`, o desde otro punto),
empieza de nuevo, y también con `416`, que significa que el archivo del disco es mayor que el verdadero. Una conexión
que se corta, o que se queda muda 60 segundos, o un archivo que termina antes de tiempo es una
`DownloadInterruptedException`: "trying again is enough" (basta con volver a intentarlo).

**Dos Earshots comparten una descarga.** La app y el grabador pueden necesitar el mismo modelo a la vez. Quien abre el
`.partial` (solo para sí: `FileShare.Read | FileShare.Delete`) descarga; el otro recibe una violación de uso
compartido, registra "... is already being downloaded: waiting for it" y vuelve a mirar cada 500 ms, mostrando el
progreso del primero por el tamaño del archivo. Cuando el modelo aparece, termina; cuando el primero se rindió, toma el
relevo y continúa. El archivo terminado se renombra todavía abierto, así que nadie puede llevárselo entremedias.

El patrón `.partial` hace que una descarga cancelada o fallida nunca deje un archivo truncado con el nombre real
(que entonces "existiría" y fallaría al cargarse). `ModelCatalog.IsModelFile` ignora los archivos `.partial`, y la
prueba `Move_transfers_models_and_leaves_everything_else` comprueba que un movimiento deja intacto `ggml-tiny.bin.partial`.

> ⚠️ **Cuidado.** A diferencia de `CudaRuntime`, estas descargas **no** se comprueban contra hashes SHA-256 fijados:
> `DownloadAsync` calcula el hash (`HashedDownload` siempre lo hace) pero lo ignora, y la descarga de VAD ni siquiera
> comprueba el tamaño. Confían en HTTPS y en el origen. Ver los hallazgos en
> [Puntos de atención](../06-security-and-privacy/02-points-of-attention.md).

---

## `ModelRecommendation`

Archivo: [`ModelRecommendation.cs`](../../../../src/Earshot.Core/Transcription/ModelRecommendation.cs).

La primera ejecución de la app no pregunta qué modelo usar: responde `ForThisComputer()`. Con una tarjeta gráfica de al
menos 3,5 GB de memoria propia ("a 4 GB card reports a little less than 4 GB") es `large-v3-q5_0`, el más preciso; si
no, `large-v3-turbo-q5_0`, casi igual de preciso y varias veces más rápido. La memoria se lee del registro, donde la
escribe el controlador de cada tarjeta (`HardwareInformation.qwMemorySize`; cuenta la tarjeta más grande); cuando no se
puede leer, el modelo más rápido es la opción segura. `HasStrongGraphics()` es la misma pregunta para el modelo de los
resúmenes.

---

## `RequiredModel` y `ModelRequirements`

Archivo: [`ModelRequirements.cs`](../../../../src/Earshot.Core/Transcription/ModelRequirements.cs). Commit `a224991`:
*"one rule for which models a configuration still needs"*, compartida por el banner de la app y la línea de comandos.

```csharp
public enum RequiredModel { Whisper, Vad, Diarization, Details }   // in download order
```

```csharp
public static IReadOnlyList<RequiredModel> Missing(EarshotOptions options)
{
    var missing = new List<RequiredModel>();
    if (options.Transcription.Enabled && IsMissing(options, RequiredModel.Whisper)) missing.Add(RequiredModel.Whisper);
    if (options.Transcription.Enabled && options.Model.UseVad && IsMissing(options, RequiredModel.Vad)) missing.Add(RequiredModel.Vad);
    if (UsesDiarization(options) && IsMissing(options, RequiredModel.Diarization)) missing.Add(RequiredModel.Diarization);
    if (options.Details.Generate && !options.Details.UsesApi && IsMissing(options, RequiredModel.Details)) missing.Add(RequiredModel.Details);
    return missing;
}
```

(Abreviado a una línea por `if`; el código real usa llaves.)

| Regla | Por qué |
|---|---|
| Whisper y VAD solo cuando `Transcription.Enabled` | El modo "solo grabar" no necesita ningún modelo. |
| VAD solo cuando `Model.UseVad` | Desactivado significa el detector de energía. `IsMissing(..., Vad)` sigue diciendo la verdad, y `earshot models download` lo descarga de todos modos (comentario en `ModelsDownloadCommand`). |
| Diarización cuando `Diarization` **o** `DiarizeMicrophone` | `UsesDiarization`: hablantes distinguidos en cualquier pista, incluso con la transcripción desactivada. |
| Modelo de detalles solo cuando se generan localmente | La API de un proveedor de IA no necesita descarga. |

---

## `MovedModel` y `ModelMover`

Archivo: [`ModelMover.cs`](../../../../src/Earshot.Core/Transcription/ModelMover.cs). Lo usan `earshot models move <folder>`
y la app, para mover ~1–3 GB de modelos a una unidad más grande.

```csharp
public static IReadOnlyList<MovedModel> Move(string from, string to, Action<string>? onFile = null)
```

1. Misma carpeta (comparada con `EarshotPaths.SameFolder`, que ignora mayúsculas y minúsculas y los separadores
   finales) → nada.
2. Crea el destino; sin origen → nada.
3. Para cada **archivo de modelo** (`ModelCatalog.IsModelFile`): si el destino ya tiene un archivo del mismo tamaño,
   solo borra el origen; si no, `CopySafely` y luego borra. Los archivos no relacionados y las descargas `.partial` se quedan.
4. La carpeta del runtime CUDA (`cuda/runtimes/cuda/win-x64/*`) se mueve con ellos cuando está instalada.
5. La carpeta del runtime de llama.cpp (detalles de la reunión) se mueve con ellos cuando existe.
6. La carpeta de origen se borra si quedó vacía.

```csharp
/// <summary>Copies to a temporary name first, so an interrupted move never leaves a truncated file.</summary>
private static void CopySafely(string file, string destination)
{
    var temp = destination + ".moving";
    File.Copy(file, temp, overwrite: true);
    File.Move(temp, destination, overwrite: true);
}
```

Copiar y luego borrar (no `File.Move`) porque las carpetas suelen estar en unidades distintas, donde un movimiento
*es* de todos modos una copia, y una copia interrumpida a mitad no debe dejar un modelo roto con el nombre real.

`MovedModel(string FileName, long Bytes)` es la fila del informe que imprime la CLI.

---

## `GpuDevice` y `GpuDevices`

Archivo: [`GpuDevices.cs`](../../../../src/Earshot.Core/Transcription/GpuDevices.cs).

```csharp
public sealed record GpuDevice(int Index, string Name, bool Integrated);
```

`GpuDevices` es un registro estático y thread-safe de las GPUs que encontró whisper.cpp, **leído de su log**
(*"Whisper.net has no API for them"*). Entiende dos formatos de log:

```csharp
/// <summary>Vulkan backend: the device name ends at its vendor in parentheses, before "| uma:".</summary>
[GeneratedRegex(@"ggml_vulkan:\s*(\d+)\s*=\s*(.+?)\s*(?:\([^()]*\))?\s*\|\s*uma:\s*(\d)")]
private static partial Regex VulkanLine();

[GeneratedRegex(@"^\s*Device\s+(\d+):\s*([^,]+),\s*compute capability")]
private static partial Regex CudaLine();
```

- Vulkan: `ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | ...` → índice 0, nombre
  `Intel(R) UHD Graphics`, integrada. **`uma`** = *unified memory architecture*: la GPU comparte la RAM del sistema,
  que es lo que hacen las GPUs integradas. `uma: 0` = GPU dedicada con memoria propia.
- CUDA: `  Device 0: NVIDIA GeForce RTX 3070 Laptop GPU, compute capability 8.6, VMM: yes` → dedicada (CUDA solo
  lista GPUs NVIDIA).
- `[GeneratedRegex]` hace que el compilador genere el código de la regex en tiempo de build (más rápido, y compatible
  con trimming).

| Método | Qué hace |
|---|---|
| `Observe(message)` | Analiza cada línea de un mensaje de log; guarda cada dispositivo por índice (bajo `Gate`). |
| `Parse(line)` | Una línea → `GpuDevice` o `null`. Pública para las pruebas. |
| `Snapshot()` | Una copia de los dispositivos, ordenados por índice (`SortedDictionary`). |
| `Name(index)` | El nombre del dispositivo, para la línea de log "Loaded model". |
| `PreferredIndex(devices)` | `null` cuando no hay ningún dispositivo o el dispositivo 0 ya es dedicado; si no, el índice del primero dedicado, o `null` si todos son integrados. |

---

## `CudaRuntime` y `Package`

Archivo: [`CudaRuntime.cs`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs).

**El problema.** whisper.cpp compilado para CUDA es aproximadamente el doble de rápido que Vulkan en GPUs NVIDIA
(README: una reunión de 8 minutos tardó 71 s en Vulkan, 37 s en CUDA, RTX 3070 Laptop). Pero CUDA necesita las
bibliotecas CUDA runtime y cuBLAS de NVIDIA, cientos de MB, demasiado grandes para incluirlas en `earshot.exe` para todos.

**La solución.** `earshot gpu install` descarga bajo demanda tres paquetes en la carpeta de modelos, cada uno fijado
por SHA-256:

```csharp
public sealed record Package(string Name, Uri Uri, string Sha256, long Size, IReadOnlyList<string> Entries);
```

| Paquete | Tamaño (bytes) | Archivos que se toman |
|---|---|---|
| runtime CUDA de whisper.cpp (Whisper.net 1.9.1), NuGet `whisper.net.runtime.cuda.windows` | 142 586 522 | `whisper.dll`, `ggml-whisper.dll`, `ggml-base-whisper.dll`, `ggml-cpu-whisper.dll`, `ggml-cuda-whisper.dll` |
| NVIDIA CUDA runtime 13.0 (`cuda_cudart ... 13.0.96`) | 2 873 447 | `cudart64_13.dll` |
| NVIDIA cuBLAS 13.1 (`libcublas ... 13.1.0.3`) | 403 672 823 | `cublas64_13.dll`, `cublasLt64_13.dll` |

Total 549 132 792 bytes ≈ 550 MB (`DownloadSize`), que coincide con el "about 550 MB" del README.

El build CUDA de Whisper.net **debe coincidir** con la versión de Whisper.net con la que se compila Earshot; una prueba
(`Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with`) lee `Directory.Packages.props` y falla si se
desalinean.

### Estructura

```
<models>\cuda\
└── runtimes\cuda\win-x64\
    ├── whisper.dll, ggml-*.dll        ← whisper.cpp compilado con CUDA
    └── cudart64_13.dll, cublas64_13.dll, cublasLt64_13.dll   ← NVIDIA
```

| Miembro | Valor |
|---|---|
| `Directory(model)` | `<models>\cuda` |
| `LibraryDirectory(dir)` | `<dir>\runtimes\cuda\win-x64`: donde Whisper.net busca el build CUDA |
| `LoaderPath(model)` | `<models>\cuda\whisper.dll` (un archivo que no existe: *"only its folder matters, as the root of 'runtimes'"*) |
| `Files` | los 8 nombres de archivo |
| `IsInstalled` | existen los 8 archivos |

### `HasNvidiaDriver`

Intenta `NativeLibrary.TryLoad("nvcuda.dll")`: la biblioteca del driver CUDA, instalada con cualquier driver de pantalla
de NVIDIA. No hace falta el CUDA Toolkit.

### `Prepare`

```csharp
foreach (var library in NvidiaLibraries)      // ["cudart64_13.dll", "cublasLt64_13.dll", "cublas64_13.dll"]
{
    if (!NativeLibrary.TryLoad(Path.Combine(LibraryDirectory(directory), library), out _))
    {
        Log.Warning($"CUDA: could not load {library} (is the NVIDIA driver up to date?). Using the next runtime.");
        return false;
    }
}

return true;
```

Carga las bibliotecas de NVIDIA **por ruta completa, en orden de dependencia**. Una vez que una DLL está cargada en un
proceso, Windows la vuelve a encontrar por nombre; así que cuando el build CUDA de whisper.cpp pide después
`cudart64_13.dll` por nombre, recibe esta, aunque la carpeta no esté en el `PATH`. Si una biblioteca falla (driver
antiguo), devuelve `false` y Whisper.net prueba el siguiente runtime (Vulkan). Ver [P/Invoke](../08-concepts/p-invoke.md).

### `InstallAsync`

1. Carpeta de preparación nueva `<models>\cuda.partial`.
2. Para cada paquete: descarga a `download.zip` (`DownloadAsync` comprueba el SHA-256 y lanza
   `InvalidDataException` si no coincide), extrae solo las entradas listadas, borra el zip.
3. Mueve los 8 archivos a `runtimes\cuda\win-x64`.
4. `finally`: borra la carpeta de preparación.

### `Remove`

Borra `<models>\cuda`. *"Fails while a running Earshot has the runtime loaded"* (Windows bloquea las DLLs cargadas),
así que `earshot gpu remove` exige primero que Earshot esté cerrado.

---

## `ModelLoadLog`

Archivo: [`ModelLoadLog.cs`](../../../../src/Earshot.Core/Transcription/ModelLoadLog.cs). Commit `fcd216b`: *"the log
messages the dashboard and 'gpu status' read are written and recognized in one place"*.

| Miembro | Qué hace |
|---|---|
| `Message(modelFile, runtime, gpu)` | `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).` |
| `IsLoadLine(line)` | contiene `"Loaded model"` |
| `Parse(line)` | regex `Loaded model '([^']+)' on runtime (.+)\.$` → (modelo, runtime con GPU) |

`earshot gpu` (`GpuStatusCommand.LastLoaded`) recorre los archivos de log más recientes en busca de la última línea de
carga: la única forma de saber, desde otro proceso, dónde ejecutó Whisper el grabador en segundo plano.

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Falta el archivo del modelo Whisper | `EnsureLoaded` lanza `FileNotFoundException` con `earshot models download <name>`. `SessionTranscriber` marca la sesión como fallida o pendiente de reintento. `ModelRequirements.Missing` permite que la app y la CLI ofrezcan antes la descarga. |
| La descarga de un modelo se corta (la red, la ventana cerrada, el ordenador apagado) | El `.partial` se queda; el siguiente intento continúa 1 MB antes de su final. |
| La app y el grabador descargan el mismo modelo a la vez | Uno descarga, el otro espera y muestra el mismo progreso; si el primero se rinde, el segundo toma el relevo. |
| El modelo Silero falta o está roto | Aviso una vez, se usa el detector de energía. Llega más audio a Whisper; el filtro de alucinaciones limpia. |
| CUDA instalado pero el driver de NVIDIA es demasiado antiguo | `Prepare` registra `CUDA: could not load ...` y devuelve false; se usa Vulkan. |
| No hay ninguna GPU | CUDA y Vulkan no se cargan; se carga `Cpu` (siempre añadido al final). Lento, pero funciona. |
| Un portátil lista primero la GPU Intel | Primera carga en el dispositivo 0, luego recarga en la GPU dedicada, una vez por proceso. |
| `Model.Runtimes` cambia mientras Earshot se ejecuta | El runtime queda fijo para el proceso (`_runtimeConfigured`). El nuevo orden se aplica tras un reinicio (`earshot gpu install` lo dice). |
| Una pista no es de 16 kHz | `OpenWhisperTrack` lanza `InvalidDataException("Expected 16000 Hz audio.")`. |
| Un fragmento dura menos de 1.2 s | Se rellena con silencio. |
| Whisper escribe una marca de tiempo después del fin del fragmento | Se recorta al fin del fragmento. |
| El archivo de caché está corrupto | Se trata como vacío con un aviso; se reescribe en el siguiente guardado. |
| Los ajustes cambian durante una reunión (se añade vocabulario) | La clave de caché de la pasada en vivo ya no coincide; la pasada final rehace esos fragmentos con el nuevo prompt. |
| La detección de tareas está activada (una pasada en vivo cada 15 s, margen de 3 s) | Más pasadas en vivo, cada una barata (la caché se reutiliza). Un fragmento cortado cerca del final de lo grabado puede diferir del final; no coincide y se vuelve a transcribir, así que la transcripción es la misma. |
| Apagado durante la transcripción | Cancelación entre fragmentos; `finally` guarda la caché; la sesión vuelve a pendiente y se retoma. |
| Dos modelos cargándose a la vez | `RuntimeGate` serializa la configuración del runtime y la elección de GPU; ambos acaban en la GPU preferida (commit `dd1a897`). |
| Una reunión en dos idiomas con `Language = "auto"` | Cada fragmento detecta su propio idioma; la cabecera muestra el idioma con más caracteres. |
| El vocabulario supera los ~600 caracteres | `earshot vocabulary` avisa; Whisper solo conserva el final del prompt, así que los primeros términos se ignoran. |

## Ajustes que afectan a este módulo

Todos en `config.json`, clases `ModelOptions` y `TranscriptionOptions`
([`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)). `LiveConfig` sustituye en vivo
las secciones `Model` y `Transcription`; cada nuevo `WhisperTranscriber` las lee, así que se aplican a partir de la
siguiente transcripción. Las excepciones se indican abajo.

| Clave | Por defecto | Validación | Efecto |
|---|---|---|---|
| `Model.Name` | `large-v3-q5_0` | `Name` o `Path` debe estar definido | Modelo del catálogo que se carga. |
| `Model.Path` | vacío | — | Archivo de modelo explícito; gana sobre `Name`. |
| `Model.Directory` | vacío (= `%LOCALAPPDATA%\Earshot\models`) | — | Carpeta de modelos (`earshot models move`). |
| `Model.Runtimes` | `["Cuda", "Vulkan", "Cpu"]` | al menos uno; cada uno en `Cuda, Cuda12, Vulkan, Cpu, CpuNoAvx` | Orden de runtimes. **Fijo por proceso**: en la práctica necesita un reinicio. |
| `Model.UseGpu` | `true` | — | GPU activada/desactivada (por carga de modelo). |
| `Model.GpuDevice` | `-1` (automático) | ≥ −1 | Fuerza un índice de GPU. El automático prefiere una GPU dedicada, elegida una vez por proceso. |
| `Model.FlashAttention` | `true` | — | Flash attention en la GPU. |
| `Model.Threads` | `0` (automático) | ≥ 0 | Threads de CPU para Whisper. |
| `Model.UseVad` | `true` | — | Silero VAD vs detector de energía. |
| `Transcription.Enabled` | `true` | — | Desactivado = solo grabar, no hace falta ningún modelo. |
| `Transcription.Language` | `auto` | `auto` o 2–3 letras ASCII | Idioma forzado o detección. |
| `Transcription.InitialPrompt` | vacío | — | Texto colocado antes del vocabulario en el prompt. |
| `Transcription.Vocabulary` | `[]` | — | Términos añadidos al final del prompt. |
| `Transcription.BeamSize` | `1` | 1–10 | 1 = greedy; > 1 = beam search. |
| `Transcription.FilterHallucinations` | `true` | — | `HallucinationFilter` activado/desactivado. |
| `Transcription.WhileRecording` | `true` | — | Transcripción en vivo hacia `ChunkCache` cada 2 minutos ([Pipeline](core-pipeline.md)). |
| `Transcription.RemoveEcho` | `true` | — | `EchoFilter` activado/desactivado. |

Entorno: `EARSHOT_LOG_LEVEL=Debug` muestra los mensajes propios de whisper.cpp (por qué se saltó un runtime);
`EARSHOT_HOME` reubica la carpeta de modelos junto con todos los demás datos.

## Pruebas

En [`tests/Earshot.Tests/Transcription`](../../../../tests/Earshot.Tests/Transcription):

| Clase de prueba (archivo) | Prueba | Qué demuestra |
|---|---|---|
| `AccuracyAndGpuTests` | `Prompt_is_the_initial_prompt_then_the_vocabulary` | Orden del prompt, limpieza de espacios, deduplicación; `null` cuando está vacío. |
| | `Greedy_decoding_and_automatic_gpu_are_the_defaults` | `BeamSize` 1, vocabulario vacío, `GpuDevice` −1, flash attention activado. |
| | `Validates_beam_size_and_gpu_device` | Beam 1–10 y dispositivo ≥ −1 se aceptan, los demás se rechazan. |
| | `Reads_gpus_from_the_whisper_log` | Las líneas de log de Vulkan y CUDA se interpretan; las demás dan `null`. |
| | `Prefers_a_dedicated_gpu_when_an_integrated_one_is_listed_first` | `PreferredIndex` en cuatro casos (iGPU primero, dGPU primero, dos iGPUs, ninguna). |
| | `Vocabulary_terms_are_added_once_and_removed_case_insensitively` | `Parse`, `Add` (reescritura), `Remove`. |
| | `Warns_when_the_prompt_is_longer_than_whisper_reads` | 80 términos superan el presupuesto; 2 no. |
| | `Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with` | La versión del paquete NuGet de CUDA es igual a `Directory.Packages.props`; los hashes tienen 64 caracteres hex; solo HTTPS; los 8 nombres de archivo. |
| | `Cuda_runtime_lives_in_the_models_folder_where_whisper_net_looks` | Estructura de carpetas; `IsInstalled` necesita todos los archivos; `Prepare` es false cuando no está instalado. |
| | `Moving_the_models_takes_the_cuda_runtime_along` | `ModelMover` mueve la carpeta de CUDA. |
| `ChunkCacheTests` | `Keeps_windows_and_chunks_for_the_same_settings` | Ida y vuelta; coincidencia exacta de límites; fragmento vacío ≠ fragmento ausente. |
| | `Drops_everything_made_with_other_settings_or_unreadable` | Otra clave o archivo corrupto → vacío. |
| | `The_key_depends_on_every_setting_and_stays_the_same_across_versions` | `CacheKey.For` es estable (`A58671AD14EE9862`), `null` = `""`, el separador evita que `"ab","c"` = `"a","bc"`. |
| | `The_file_keeps_its_format_and_is_written_only_when_something_changed` | JSON exacto; ninguna escritura sin cambios. |
| | `A_track_can_be_read_while_it_is_being_recorded` | `PcmTrackReader` ve un WAV en crecimiento. |
| `ModelDownloaderTests` | ocho pruebas, con un servidor de archivos de verdad en localhost (`FakeFileServer`) | Se guarda con progreso; una descarga cortada continúa donde paró; empieza de nuevo cuando el servidor no continúa descargas o el archivo del disco es mayor; una segunda descarga del mismo archivo espera, y toma el relevo cuando la primera se rinde; un error del servidor no se guarda como modelo. |
| `ModelRecommendationTests` | `The_model_suits_the_graphics_card` (cuatro cantidades de memoria) | Desde 3,5 GB el modelo preciso; por debajo, o sin saberlo, el rápido. |
| `ModelRequirementsTests` | seis pruebas | Modelos que faltan para una instalación nueva, instalación completa, solo grabar, VAD desactivado, todos presentes, ruta personalizada. |
| `ModelStorageTests` | `Default_directory_is_under_local_app_data`, `Custom_directory_applies_to_every_model_and_expands_variables`, `Recognizes_model_files`, `Move_*`, `Moving_to_the_same_folder_does_nothing` | Carpetas, reconocimiento de archivos, movimientos seguros (no queda ningún `.moving`, `.partial` intacto, misma carpeta ignorada). |
| `TranscriptionTests.cs` → `SpeechRegionsTests` | unión, longitud máxima, división, rangos vacíos, recorte de pad | `Group` y `Pad`. |
| → `EnergySpeechDetectorTests` | silencio, región fuerte con offset | VAD de respaldo. |
| → `HallucinationFilterTests` | frases conocidas descartadas, habla real corta conservada, normalización | `IsHallucination`, `Normalize`. |
| → `TranscriptMergerTests` | intercalado y unión; en blanco descartado | `Merge`. |
| → `EchoFilterTests` | eco descartado; mismo texto en otro momento conservado; habla distinta solapada conservada | `Remove`. |
| → `ModelCatalogTests` | búsqueda por nombre/archivo; la ruta explícita gana; URLs en el repositorio oficial | `ModelCatalog`. |
| → `TranscriptLanguageTests` | el configurado gana; auto por caracteres; auto sin detección sigue siendo auto | `Resolve`. |

Además: `tests/Earshot.Tests/Pipeline/RecordingEngineLiveTranscriptionTests.cs` cubre cuándo se ejecutan las pasadas
en vivo, y `RecordingEngineCompanionTests.cs` el ritmo más rápido que pide la detección de tareas
([Pipeline](core-pipeline.md)). Ninguna prueba carga un modelo Whisper real: las pruebas del pipeline usan fakes,
así que la suite se ejecuta sin GPU ni descargas.

## Autoevaluación

1. ¿Por qué `WhisperTranscriber` corta la voz en fragmentos de 28 segundos como máximo?
   <details><summary>Respuesta</summary>Whisper procesa el audio en ventanas de 30 segundos. Un fragmento de ≤ 28 s cabe en una ventana con margen, así que cada fragmento es una llamada a Whisper sin desplazamientos dentro de él.</details>
2. Un fragmento guardado durante la reunión va de 00:12:03.250 a 00:12:20.750. Al final, `DetectSpeech` produce 00:12:03.250–00:12:21.000. ¿Qué pasa?
   <details><summary>Respuesta</summary>No hay coincidencia exacta, así que Whisper vuelve a transcribir el fragmento. Solo se reutilizan los fragmentos con exactamente el mismo inicio y fin (en ticks), lo que garantiza el mismo texto que una transcripción hecha después de la reunión.</details>
3. ¿Por qué no puede cambiar el runtime (CUDA/Vulkan/CPU) mientras Earshot se está ejecutando?
   <details><summary>Respuesta</summary>La biblioteca nativa de whisper solo se puede cargar una vez por proceso. `ConfigureRuntime` se ejecuta una vez (`_runtimeConfigured`) y define `RuntimeLibraryOrder` antes de la primera carga.</details>
4. ¿Cómo sabe Earshot qué GPU es integrada, si Whisper.net no tiene una API para eso?
   <details><summary>Respuesta</summary>Lee el log de whisper.cpp mientras se carga el modelo (`GpuDevices.Observe`). Las líneas de Vulkan contienen `uma: 1` para las GPUs integradas (memoria unificada). Si el dispositivo 0 es integrado y existe una GPU dedicada, el modelo se vuelve a cargar en ella.</details>
5. ¿Por qué `FilterHallucinations` forma parte de la clave de la caché de fragmentos?
   <details><summary>Respuesta</summary>El filtro se ejecuta antes de guardar el fragmento, así que la caché almacena texto filtrado. Una caché hecha con el filtro desactivado contendría las frases; reutilizarla con el filtro activado (o al revés) daría una transcripción distinta.</details>
6. En el filtro de eco, ¿por qué la similitud es "proporción de *mis* palabras que se encuentran en las suyas" y no simétrica?
   <details><summary>Respuesta</summary>El micrófono a menudo capta solo parte de lo que salió por los altavoces. Preguntar si la línea "Me" está contenida en la línea "Others" elimina esos ecos parciales; una medida simétrica bajaría por las palabras que el micrófono no captó.</details>
7. ¿Por qué `VocabularyList` pone el vocabulario al final del prompt, y por qué 600 caracteres?
   <details><summary>Respuesta</summary>Whisper conserva como máximo 224 tokens de prompt y descarta el principio de un prompt más largo, así que la parte más importante (el vocabulario) va al final. A unos 3 caracteres por token, 224 tokens son unos 600 caracteres.</details>
8. ¿Cuál es el tamaño de descarga del runtime CUDA, y dónde encuentra Whisper.net el build CUDA?
   <details><summary>Respuesta</summary>Unos 550 MB (549 132 792 bytes en tres paquetes). Va a `<models>\cuda\runtimes\cuda\win-x64`; `RuntimeOptions.LibraryPath` se define como `<models>\cuda\whisper.dll`, cuya carpeta es la raíz en la que Whisper.net busca `runtimes\cuda\win-x64`.</details>
