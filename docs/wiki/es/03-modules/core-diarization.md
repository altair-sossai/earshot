# Diarización (`Earshot.Core/Diarization`)

[← Transcripción](core-transcription.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Pipeline →](core-pipeline.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Carpeta: [`src/Earshot.Core/Diarization`](../../../../src/Earshot.Core/Diarization)

```
Diarization/
├── SpeakerDiarizer.cs     ← SpeakerTurn, ISpeakerDiarizer, SherpaSpeakerDiarizer: ventanas, sherpa-onnx, unión de ventanas
├── SpeakerLinker.cs       ← LocalSpeaker + une los hablantes de las ventanas por huella de voz (nunca dos de una misma ventana)
├── DiarizationCache.cs    ← DiarizedWindow + others.wav.diarization.json: ventanas ya diarizadas
├── SpeakerAssigner.cs     ← da a cada línea de la transcripción el hablante que más habló durante ella; etiquetas "Speaker N"
├── VoiceEmbedder.cs       ← IVoiceEmbedder + SherpaVoiceEmbedder: tramos de voz → huella de voz
├── SpeakerRecognizer.cs   ← de qué tramos se toma una huella; empareja hablantes con voces conocidas
├── VoiceLibrary.cs        ← KnownVoice + voices.json: las personas que Earshot reconoce (huellas, nunca audio)
├── MeetingVoices.cs       ← others.wav.voices.json: la huella de cada hablante en una reunión, por etiqueta
├── VoiceTeacher.cs        ← VoiceProblem, VoiceLesson + aprende una voz a partir de un hablante de una transcripción o de un clip
└── SherpaThreads.cs       ← cuántos threads de CPU usan los modelos de sherpa-onnx (menos durante una llamada)
```

**Piezas fuera de la carpeta que participan en la diarización:**

| Pieza | Dónde | Papel |
|---|---|---|
| `SessionTranscriber.Diarize` / `DiarizeTrack` / `VoicePrints` / `RecognizeVoices` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Después de Whisper: diariza las pistas elegidas, toma huellas, pone nombre a las voces conocidas, reetiqueta las líneas, guarda las huellas ([Pipeline](core-pipeline.md)) |
| `LiveTranscription.StartDiarizing` | [`Pipeline/LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs) | Llama a `Prediarize` después de cada pasada de transcripción en vivo |
| `ModelCatalog` / `ModelDownloader` | [`Transcription/`](../../../../src/Earshot.Core/Transcription) | Rutas y descarga de `pyannote-segmentation-3-0.onnx` y `wespeaker_en_voxceleb_resnet34.onnx` ([Transcripción](core-transcription.md#modelinfo-y-modelcatalog)) |
| `EnergySpeechDetector`, `TimeRange` | [`Transcription/`](../../../../src/Earshot.Core/Transcription) | Los usa `VoiceTeacher` para encontrar la voz dentro de una línea |
| `PcmTrackReader`, `WavFile.ConvertToWhisperFormat` | [`Audio/WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | Lee pistas; convierte un clip para `voices add --audio` |
| `JsonCacheFile`, `CacheKey`, `SafeFile` | [`Earshot.Core/`](../../../../src/Earshot.Core) | Archivo de caché, hash de los ajustes, escrituras atómicas ([Helpers compartidos](core-shared.md)) |
| `TranscriptionOptions` / `OutputOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `Diarization`, `DiarizeMicrophone`, `Speakers`, `DiarizationWindowMinutes`, `DiarizationThreshold`, `VoiceThreshold`, `SpeakerLabelTemplate`, `MeLabel` |
| CLI | [`TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs), [`VoicesCommands.cs`](../../../../src/Earshot.Cli/Commands/VoicesCommands.cs) | `earshot transcribe --diarize/--speakers`, `earshot voices [add/remove]` |
| App | `src/Earshot.App/ViewModels/VoicesViewModel.cs` | La página Personas ([Páginas de la aplicación](app-pages.md)) |
| Pruebas | [`tests/Earshot.Tests/Diarization`](../../../../tests/Earshot.Tests/Diarization) | Ver [Pruebas](#pruebas) |
| NuGet | `org.k2fsa.sherpa.onnx` 2.0.3 | El motor nativo de diarización y de embeddings |

## Para qué sirve

Earshot siempre te distingue **a ti** de **todos los demás**: tu micrófono y el sonido del equipo son pistas
separadas. Pero la pista "Others" mezcla a todos los participantes remotos. La *diarización de hablantes* responde
"quién habló cuándo" dentro de esa pista, sin saber quiénes son las personas: produce turnos anónimos (hablante 0 de
3.0 s a 5.5 s, hablante 1 de 5.5 s a 8.0 s...). Este módulo después:

1. **diariza** una pista con sherpa-onnx (segmentación pyannote + embeddings WeSpeaker + clustering), localmente,
   en la CPU, en **ventanas** de 10 minutos que se pueden procesar mientras la reunión todavía se está grabando;
2. **une los hablantes de las ventanas** en los hablantes de la reunión comparando sus huellas de voz;
3. **asigna** cada línea de la transcripción al hablante que más habló durante ella, y los etiqueta como "Speaker 1",
   "Speaker 2"... en orden de primera aparición;
4. **reconoce a personas conocidas** comparando la huella de voz de cada hablante con las voces que el usuario
   enseñó, de modo que una línea dice "Ana" en lugar de "Speaker 2";
5. **enseña** voces nuevas, a partir de un hablante de una reunión anterior o de una grabación de una sola persona.

Está desactivado por defecto (`Transcription.Diarization = false`).

> 📖 **Desde cero:** [Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md), luego
> [Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md),
> [Clustering](../08-concepts/clustering.md) e [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md).

## El flujo

```mermaid
flowchart TD
    A[others.wav] --> B["Ventanas de 10 min<br/>(la última más corta)"]
    B --> C{"¿ventana en<br/>DiarizationCache?"}
    C -- no --> D["sherpa-onnx<br/>segmentación + embeddings + clustering"]
    D --> E["turnos (hablantes locales)<br/>+ huella de voz por hablante"]
    C -- sí --> E
    E --> F["SpeakerLinker<br/>une ventanas por voz"]
    F --> G[lista de SpeakerTurn de la pista]
    G --> H["SpeakerRecognizer.Prints<br/>(≤ 60 s por hablante)"]
    H --> I["SpeakerRecognizer.Match<br/>vs VoiceLibrary ≥ 0.95"]
    G --> J["SpeakerAssigner<br/>mayor solapamiento por línea"]
    I --> J
    J --> K["líneas etiquetadas<br/>Ana / Speaker 1 / Speaker 2"]
    H --> L[MeetingVoices.Save<br/>others.wav.voices.json]
```

Y a lo largo del tiempo, para una reunión que se está grabando:

```mermaid
sequenceDiagram
    participant R as RecordingEngine
    participant L as LiveTranscription
    participant W as Whisper (GPU)
    participant D as SherpaSpeakerDiarizer (CPU, segundo plano)
    R->>L: cada 2 min: TryStartPass
    L->>W: PretranscribeAsync(me.wav, others.wav)
    L->>D: Prediarize(others.wav) (si no se está ejecutando)
    D->>D: diariza cada ventana completa de 10 min aún no guardada en caché
    D-->>L: Diarized = 10 min, 20 min...
    R->>L: la reunión termina: StopAsync (no espera a D)
    Note over D: una ventana en curso termina por sí sola
    R->>R: SessionTranscriber: Diarize(others.wav)
    Note over R: reutiliza las ventanas en caché, diariza solo la última
```

---

## `SpeakerTurn` e `ISpeakerDiarizer`

Archivo: [`SpeakerDiarizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerDiarizer.cs).

```csharp
/// <summary>A stretch of audio attributed to one (anonymous) speaker.</summary>
public readonly record struct SpeakerTurn(TimeSpan Start, TimeSpan End, int Speaker);

public interface ISpeakerDiarizer : IDisposable
{
    IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken);

    TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken) => TimeSpan.Zero;
}
```

- `Speaker` es solo un número. Significa "la misma voz que otros turnos con este número", nada más.
- `Diarize` es **síncrono**: sherpa-onnx es una llamada nativa bloqueante. Quien lo llama lo ejecuta en un thread de
  trabajo (`Task.Run` en `TranscribeCommand`; `SessionTranscriber` ya se ejecuta en el worker de transcripción).
- `Prediarize` (por defecto: no hace nada) diariza por adelantado lo que está grabado de una pista en crecimiento.
- Las pruebas usan `StubDiarizer` (`Support/Fakes.cs`) y `BlockingDiarizer` (`WindowedDiarizationTests.cs`).

---

## `SherpaSpeakerDiarizer`

**Qué es:** el diarizador real, construido sobre `OfflineSpeakerDiarization` de sherpa-onnx. Todo en la CPU
(`Provider = "cpu"`), completamente local.

**Quién lo crea:**

| Creador | `useCache` | `background` | Por qué |
|---|---|---|---|
| `SessionTranscriber` (pasada final) | `true` | `false` | Grabaciones propias de Earshot: reutiliza ventanas; CPU completa después de la reunión |
| `SessionTranscriber.CreateLiveDiarizer` (usado por `LiveTranscription`) | `true` | `true` | Se ejecuta junto a la llamada: menos threads |
| `TranscribeCommand` (`earshot transcribe --diarize`) | `false` | `false` | No es un archivo de Earshot: no hay caché a su lado |

### Constantes y campos

```csharp
/// <summary>A print for joining windows may come from this little speech (a print for recognizing a voice needs more).</summary>
private static readonly TimeSpan MinLinkSpeech = TimeSpan.FromSeconds(0.5);

/// <summary>The shortest turn a print for joining windows is taken from, when longer ones are too few.</summary>
private static readonly TimeSpan MinLinkTurn = TimeSpan.FromSeconds(0.2);

/// <summary>One diarization of a track at a time (the one while recording and the final one share its cache).</summary>
private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
```

| Campo | Significado |
|---|---|
| `_model`, `_options` | `ModelOptions` (rutas de los modelos) y `TranscriptionOptions` (ajustes de diarización). |
| `_useCache` | Guardar las ventanas junto a la pista (`DiarizationCache.Load`) o mantenerlas en memoria (`InMemory`). |
| `_threads` | `SherpaThreads.For(background)`. |
| `_window` | `WindowOf(options)`: 10 min por defecto; `TimeSpan.MaxValue` = la pista entera. |
| `_diarization` | El motor de sherpa-onnx, creado en el primer uso, reutilizado para cada ventana. |
| `_embedder` | Un `SherpaVoiceEmbedder` para las huellas de las ventanas, creado en el primer uso. |
| `_numClusters` | El número de clusters con el que está configurado `_diarization` (para saber cuándo reconfigurar). |

`Gates` es un **lock por archivo**: el diarizador en vivo (en segundo plano) y el final pueden tocar la misma pista y
el mismo archivo de caché. Un `SemaphoreSlim(1, 1)` por ruta completa hace que se turnen.

### Helpers estáticos

```csharp
public static TimeSpan WindowOf(TranscriptionOptions options) =>
    options.DiarizationWindowMinutes > 0 ? TimeSpan.FromMinutes(options.DiarizationWindowMinutes) : TimeSpan.MaxValue;

public static float LinkSimilarity(TranscriptionOptions options) => Math.Clamp(1.2f - options.DiarizationThreshold, 0.1f, 0.95f);

public static IReadOnlyList<(TimeSpan Start, TimeSpan End)> Windows(TimeSpan duration, TimeSpan window)
{
    var windows = new List<(TimeSpan, TimeSpan)>();
    for (var start = TimeSpan.Zero; start < duration; start = window == TimeSpan.MaxValue ? duration : start + window)
    {
        windows.Add((start, window != TimeSpan.MaxValue && start + window < duration ? start + window : duration));
    }

    return windows;
}
```

- `Windows(25 min, 10 min)` → `0–10, 10–20, 20–25` (prueba `A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter`).
  Una pista vacía → ninguna ventana. `TimeSpan.MaxValue` → una ventana, la pista entera (el código evita con cuidado
  sumar a `MaxValue`, lo que provocaría un desbordamiento).
- `LinkSimilarity`: el **umbral de clustering** (sherpa-onnx, una distancia: más alto = menos hablantes) se convierte en
  un umbral de **similitud** para unir ventanas (más alto = más hablantes). `DiarizationThreshold` por defecto 0.5 →
  `1.2 − 0.5 = 0.7`. Subir el umbral a 0.8 baja la similitud de unión a 0.4: menos hablantes *tanto* dentro de cada
  ventana como entre ventanas (prueba `The_link_threshold_follows_the_clustering_threshold`). La constante 1.2 es una
  decisión de calibración, no se deriva de una fórmula (ver los hallazgos).

### `Diarize` (el método principal)

```csharp
public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
    gate.Wait(cancellationToken);
    try
    {
        TimeSpan duration;
        using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
        {
            duration = reader.Duration;
        }

        var windows = Windows(duration, _window);
        var link = windows.Count > 1;
        var cache = _useCache ? DiarizationCache.Load(wavPath, CacheKey()) : DiarizationCache.InMemory(CacheKey());
        var done = new List<DiarizedWindow>();
        var reused = 0;
        for (var i = 0; i < windows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (start, end) = windows[i];
            var window = cache.Window(start, end);
            if (window is null)
            {
                var index = i;
                var windowProgress = progress is null ? null : new InlineProgress<double>(p => progress.Report((index + p) / windows.Count));
                window = DiarizeWindow(wavPath, start, end, link, windowProgress);
                cache.SetWindow(window);
            }
            else
            {
                reused++;
                if (link && window.Prints is null)
                {
                    window = window with { Prints = Prints(wavPath, window.Turns) };
                    cache.SetWindow(window);
                }
            }

            done.Add(window);
            progress?.Report((double)(i + 1) / windows.Count);
        }

        cache.Save();
        var turns = link ? Join(done) : done.SelectMany(w => w.Turns).ToList();
        progress?.Report(1);
        Log.Info(/* "Diarization of 'others.wav': 3 speaker(s), 142 turn(s); 7 of 8 windows were already diarized ..." */);
        return turns;
    }
    finally
    {
        gate.Release();
    }
}
```

Línea a línea:

1. Cancelar pronto; tomar la barrera de la pista (espera si el diarizador en vivo está en mitad de una ventana de esta pista).
2. Leer solo la duración (el lector se cierra de inmediato; cada ventana vuelve a abrir el archivo).
3. Cortar en ventanas. `link` = más de una ventana: hay que unir los hablantes de las ventanas, así que cada ventana
   necesita **huellas de voz**.
4. Caché: en disco para las grabaciones de Earshot, en memoria en otro caso.
5. Para cada ventana: en caché → se reutiliza (y se le añaden huellas si faltan y hacen falta); no está en caché → se
   diariza y se guarda. `InlineProgress` traduce el progreso 0–1 de la ventana al progreso 0–1 de la pista.
6. Guardar la caché una vez (solo se escribe si algo cambió).
7. Una ventana → sus turnos tal cual. Varias → `Join`.
8. La línea de log dice cuántas ventanas se reutilizaron: la prueba de que la diarización en vivo funcionó.
9. `finally`: liberar la barrera.

### `Prediarize` (mientras se graba)

```csharp
public TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken)
{
    if (!_useCache || _window == TimeSpan.MaxValue)
    {
        return TimeSpan.Zero;
    }

    TimeSpan stable;
    using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
    {
        stable = reader.Duration - PcmTrackReader.LiveMargin;
    }

    var covered = TimeSpan.Zero;
    var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
    for (var start = TimeSpan.Zero; start + _window <= stable; start += _window)
    {
        cancellationToken.ThrowIfCancellationRequested();
        gate.Wait(cancellationToken);
        try
        {
            var cache = DiarizationCache.Load(wavPath, CacheKey());
            if (cache.Window(start, start + _window) is null)
            {
                cache.SetWindow(DiarizeWindow(wavPath, start, start + _window, withPrints: true, null));
                cache.Save();
            }
        }
        finally
        {
            gate.Release();
        }

        covered = start + _window;
    }

    return covered;
}
```

- No hay nada que hacer sin caché (no hay dónde guardar el resultado) ni con diarización de la pista entera (`0` minutos).
- Solo se diarizan las ventanas **completas** que terminan antes de `stable` (duración − 30 s): una ventana de 10
  minutos es definitiva en cuanto esos 10 minutos están grabados.
- La barrera se toma **por ventana**, y la caché se **vuelve a cargar** cada vez: entre dos ventanas, la diarización
  final puede haberse ejecutado y haber escrito el archivo.
- Las ventanas siempre se diarizan con `withPrints: true`, ya que una pista lo bastante larga para tener una ventana
  completa más 30 s tendrá más de una ventana.
- La cancelación solo se comprueba entre ventanas. **Una ventana en curso no se puede interrumpir**: la llamada nativa
  de sherpa-onnx no tiene cancelación. Por eso `LiveTranscription.StopAsync` no la espera; la diarización final espera
  en la barrera y luego reutiliza la ventana (commit `5ca507b`).

¿Por qué ventanas? Commit `5ca507b`: *"Diarization was the slowest step left after a meeting: the whole Others
track was diarized at the end, about 8 minutes for a 75-minute call."* Con ventanas procesadas durante la reunión,
*"after the 75-minute call the transcript was ready 99 s after it ended (12 minutes in the log of the real
meeting)"*. Calidad: *"The speakers agree with diarizing the whole track for 100%, 84% and 87% of the speech
[10, 23, 75-minute calls], about as much as a small change of settings does."* Y: *"Faster embedding models and
more threads were tried and dropped: they gained less than 1.5x and split people apart."*

### `DiarizeWindow`

```csharp
private DiarizedWindow DiarizeWindow(string wavPath, TimeSpan start, TimeSpan end, bool withPrints, IProgress<double>? progress)
{
    float[] samples;
    using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
    {
        samples = reader.Read(start, end - start);
    }

    var turns = new List<SpeakerTurn>();
    if (samples.Length > 0)
    {
        // A known number of speakers holds for the whole meeting, not for each of its windows.
        var diarization = Diarization(withPrints ? -1 : _options.Speakers > 0 ? _options.Speakers : -1);
        // Called from the native side after each chunk; returning 0 lets it continue.
        OfflineSpeakerDiarizationProgressCallback callback = (processed, total, _) =>
        {
            if (total > 0)
            {
                progress?.Report(Math.Clamp((double)processed / total, 0, 1));
            }

            return 0;
        };
        var segments = diarization.ProcessWithCallback(samples, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        turns.AddRange(segments.Select(s => new SpeakerTurn(start + TimeSpan.FromSeconds(s.Start), start + TimeSpan.FromSeconds(s.End), s.Speaker)));
    }

    return new DiarizedWindow(start, end, turns, withPrints ? Prints(wavPath, turns) : null);
}
```

- Lee las muestras de la ventana (10 min × 16 000 = 9.6 millones de floats, ~38 MB).
- **Número de clusters:** `-1` = "decidir por umbral". Cuando se unen ventanas (`withPrints`), cada ventana se agrupa
  automáticamente y `Transcription.Speakers` solo se aplica al unir: tres personas en la reunión pueden ser solo dos
  en una ventana. Con una sola ventana, un `Speakers` conocido se pasa directamente a sherpa-onnx.
- **El callback.** sherpa-onnx vuelve a llamar a .NET después de cada fragmento que procesa. El delegado es un objeto
  administrado que se pasa a código nativo; `GC.KeepAlive(callback)` lo mantiene vivo hasta que `ProcessWithCallback`
  retorna, de modo que el recolector de basura no pueda liberarlo mientras el código nativo todavía tiene un puntero a
  él (ver [P/Invoke](../08-concepts/p-invoke.md)). Devolver `0` significa "continuar".
- sherpa-onnx devuelve segmentos en segundos relativos a la ventana; `start` los convierte en absolutos.
- Los números de hablante son **locales a la ventana**: el hablante 0 de la ventana 1 y el hablante 0 de la ventana 2
  pueden ser personas distintas.

### `Prints` (huellas de voz para unir)

```csharp
private Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns)
{
    var embedder = _embedder ??= new SherpaVoiceEmbedder(_model, _threads);
    return SpeakerRecognizer.Prints(turns, speaker =>
        embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, SpeakerRecognizer.MinTurn))
        ?? embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, MinLinkTurn), MinLinkSpeech));
}
```

Para cada hablante de la ventana, dos intentos:

1. La huella con **calidad de reconocimiento**: hasta 60 s de turnos de ≥ 1 s, que necesita ≥ 3 s de voz en total.
2. Si eso da `null` (alguien que dijo poco en esta ventana), una huella con **calidad de unión**: turnos de ≥ 0.2 s,
   que solo necesita ≥ 0.5 s. Una huella aproximada es mejor que ninguna: sin huella, un hablante nunca se puede unir
   con nadie (commit `2e9b8ff`, *"prints with a fallback"*).

### `Join` (los hablantes de las ventanas pasan a ser los de la reunión)

```csharp
private List<SpeakerTurn> Join(IReadOnlyList<DiarizedWindow> windows)
{
    var locals = new List<LocalSpeaker>();
    var index = new Dictionary<(int Window, int Speaker), int>();
    for (var w = 0; w < windows.Count; w++)
    {
        foreach (var speaker in windows[w].Turns.Select(t => t.Speaker).Distinct().Order())
        {
            index[(w, speaker)] = locals.Count;
            locals.Add(new LocalSpeaker(w, windows[w].Prints?.GetValueOrDefault(speaker)));
        }
    }

    var global = SpeakerLinker.Link(locals, LinkSimilarity(_options), _options.Speakers);
    return windows
        .SelectMany((window, w) => window.Turns.Select(t => t with { Speaker = global[index[(w, t.Speaker)]] }))
        .OrderBy(t => t.Start)
        .ToList();
}
```

1. Aplanar cada par (ventana, hablante local) en una lista de `LocalSpeaker`, recordando la posición de cada uno.
2. `SpeakerLinker.Link` devuelve, para cada hablante local, un número válido para toda la reunión.
3. Reescribir el número de hablante de cada turno y ordenar por tiempo.

### `CacheKey`, `Diarization`, `Config`, `Dispose`

```csharp
private string CacheKey() => Earshot.Core.CacheKey.For(
    "diarization-1",
    _window.Ticks.ToString(CultureInfo.InvariantCulture),
    FileSize(ModelCatalog.SegmentationPath(_model)),
    FileSize(ModelCatalog.SpeakerEmbeddingPath(_model)),
    _options.DiarizationThreshold.ToString(CultureInfo.InvariantCulture),
    _options.Speakers.ToString(CultureInfo.InvariantCulture));
```

`"diarization-1"` es una versión de formato: incrementarla invalida todas las cachés antiguas. Los modelos se
identifican por el tamaño de su archivo (un modelo distinto = un tamaño distinto, en la práctica).

```csharp
var config = new OfflineSpeakerDiarizationConfig();
config.Segmentation.Pyannote.Model = segmentation;
config.Segmentation.NumThreads = _threads;
config.Segmentation.Provider = "cpu";
config.Embedding.Model = embedding;
config.Embedding.NumThreads = _threads;
config.Embedding.Provider = "cpu";
config.Clustering.NumClusters = numClusters;
config.Clustering.Threshold = _options.DiarizationThreshold;
config.MinDurationOn = 0.3f;
config.MinDurationOff = 0.5f;
return config;
```

| Ajuste | Valor | Significado en sherpa-onnx |
|---|---|---|
| `Segmentation.Pyannote.Model` | `pyannote-segmentation-3-0.onnx` | Encuentra voz y cambios de hablante en ventanas de 10 segundos |
| `Embedding.Model` | `wespeaker_en_voxceleb_resnet34.onnx` | Convierte la voz en una huella de voz |
| `Clustering.NumClusters` | `-1` o `Speakers` | `> 0` corta el árbol de clusters en exactamente ese número de hablantes |
| `Clustering.Threshold` | `DiarizationThreshold` (0.5) | Si no, el árbol se corta a esta distancia del coseno |
| `MinDurationOn` | 0.3 s | Los segmentos de voz más cortos se descartan |
| `MinDurationOff` | 0.5 s | Los huecos más cortos que esto entre dos segmentos de un mismo hablante se unen |
| `Provider` | `"cpu"` | Sin GPU para la diarización |

`Config` lanza `FileNotFoundException` cuando falta un archivo de modelo. `Diarization(numClusters)` crea el motor una
vez, y llama a `SetConfig` solo cuando cambia el número de clusters, para que los modelos ONNX no se vuelvan a cargar
en cada ventana. `Dispose` libera el motor y el embedder (memoria nativa).

---

## `LocalSpeaker` y `SpeakerLinker`

Archivo: [`SpeakerLinker.cs`](../../../../src/Earshot.Core/Diarization/SpeakerLinker.cs).

```csharp
/// <summary>A speaker found in one window of a track, with their voice print (null when they spoke too little for one).</summary>
public readonly record struct LocalSpeaker(int Window, float[]? Print);
```

`SpeakerLinker.Link` es un pequeño **clustering aglomerativo** con una restricción
(ver [Clustering](../08-concepts/clustering.md)):

```csharp
public static int[] Link(IReadOnlyList<LocalSpeaker> speakers, float minSimilarity, int count = 0)
{
    var prints = speakers.Select(s => s.Print is null ? null : Normalize(s.Print)).ToList();
    var groups = Enumerable.Range(0, speakers.Count).Select(i => new List<int> { i }).ToList();
    while (count <= 0 || groups.Count > count)
    {
        var best = double.NegativeInfinity;
        (int A, int B)? pair = null;
        for (var a = 0; a < groups.Count; a++)
        {
            for (var b = a + 1; b < groups.Count; b++)
            {
                if (!CanJoin(groups[a], groups[b], speakers, prints))
                {
                    continue;
                }

                var similarity = groups[a].SelectMany(i => groups[b].Select(j => (double)Dot(prints[i]!, prints[j]!))).Average();
                if (similarity > best)
                {
                    best = similarity;
                    pair = (a, b);
                }
            }
        }

        if (pair is not { } join || (count <= 0 && best < minSimilarity))
        {
            break;
        }

        groups[join.A].AddRange(groups[join.B]);
        groups.RemoveAt(join.B);
    }

    // number the groups 0, 1, 2... in the order of their first member
}

private static bool CanJoin(List<int> a, List<int> b, IReadOnlyList<LocalSpeaker> speakers, List<float[]?> prints) =>
    a.All(i => prints[i] is not null) &&
    b.All(i => prints[i] is not null) &&
    !a.Any(i => b.Any(j => speakers[i].Window == speakers[j].Window));
```

Paso a paso:

1. **Normalizar** cada huella a longitud 1. Entonces el producto escalar de dos huellas *es* su similitud del coseno.
2. Empezar con cada hablante local en su propio grupo.
3. Repetir: entre todos los pares de grupos que **pueden** unirse, encontrar el más parecido. "Parecido" = el
   **promedio** del coseno entre cada par de miembros (average linkage).
4. Parar cuando ningún par puede unirse o (sin un número conocido) cuando el mejor par está por debajo de
   `minSimilarity`. Con un `count` conocido, seguir uniendo (sea cual sea la similitud) hasta que haya `count` grupos.
5. Numerar los grupos por el menor índice de sus miembros (es decir, por orden de ventana).

**Pueden unirse** (`CanJoin`): cada miembro tiene una huella, y los dos grupos **no comparten ninguna ventana**. Dos
hablantes de la misma ventana ya los distinguió la diarización, que los vio hablar; el linker confía en eso.

**Ejemplo resuelto** (de la prueba `Joins_the_same_voice_across_windows_and_keeps_different_voices_apart`):

| Hablante local | Ventana | Huella |
|---|---|---|
| 0 | 0 | [1, 0, 0] |
| 1 | 0 | [0, 1, 0] |
| 2 | 1 | [0.05, 1, 0] |
| 3 | 1 | [1, 0.1, 0] |
| 4 | 2 | [0, 0, 1] |

- cos(1, 2) ≈ 0.999 → unir {1, 2}. cos(0, 3) ≈ 0.995 → unir {0, 3}.
- {0, 3} y {1, 2} comparten ventanas → no se pueden unir. {4} frente a los demás: coseno ≈ 0 < 0.7 → parar.
- Resultado `[0, 1, 1, 0, 2]`: tres personas.

El coste es aproximadamente cúbico en el número de hablantes locales, que es pequeño (*ilustrativo*: 8 ventanas × 4
hablantes = 32).

---

## `DiarizedWindow` y `DiarizationCache`

Archivo: [`DiarizationCache.cs`](../../../../src/Earshot.Core/Diarization/DiarizationCache.cs).

```csharp
public sealed record DiarizedWindow(TimeSpan Start, TimeSpan End, IReadOnlyList<SpeakerTurn> Turns, IReadOnlyDictionary<int, float[]>? Prints);
```

La caché de ventanas ya diarizadas, guardada como `others.wav.diarization.json` (o `me.wav.diarization.json`).
Mismo mecanismo que el `ChunkCache` de la transcripción (commit `0077452`: *"the transcription and diarization caches
share one cache file class and one key"*):

| Regla | Cómo |
|---|---|
| Mismos ajustes o nada | `JsonCacheFile.Load` compara la clave guardada con `CacheKey()` |
| Límites exactos de ventana | `Window(start, end)` compara exactamente los ticks de inicio y fin |
| Archivo corrupto = vacío | aviso, y luego se sobrescribe |
| Solo se escribe al cambiar, de forma atómica | `Changed()` + `SafeFile.WriteAllTextAtomic` |
| Variante solo en memoria | `InMemory(key)` para `earshot transcribe` sobre archivos que no son de Earshot |

Forma del JSON: `{"Key":"...","Windows":[{"Start":ticks,"End":ticks,"Turns":[[start,end,speaker],...],"Prints":[{"Speaker":0,"Print":[...]}]}]}`.
Los turnos se guardan como arrays `long[3]` para mantener el archivo compacto.

| Miembro | Propósito |
|---|---|
| `PathFor(wav)` | `wav + ".diarization.json"` |
| `Load(wav, key)` / `InMemory(key)` | Abrir |
| `Count` | Número de ventanas (pruebas) |
| `Window(start, end)` / `SetWindow(window)` | Leer / reemplazar |
| `Save()` | Escribir si cambió; los fallos se registran en el log, no se lanzan |

---

## `SpeakerAssigner`

Archivo: [`SpeakerAssigner.cs`](../../../../src/Earshot.Core/Diarization/SpeakerAssigner.cs).

Los segmentos de Whisper y los turnos de la diarización se producen por separado, con límites distintos.
`SpeakerAssigner` da a cada segmento un hablante.

```csharp
private static int? BestSpeaker(TranscriptSegment segment, IReadOnlyList<SpeakerTurn> turns)
{
    var overlapBySpeaker = new Dictionary<int, double>();
    foreach (var turn in turns)
    {
        var overlap = Overlap(segment.Start, segment.End, turn.Start, turn.End);
        if (overlap > 0)
        {
            overlapBySpeaker[turn.Speaker] = overlapBySpeaker.GetValueOrDefault(turn.Speaker) + overlap;
        }
    }

    if (overlapBySpeaker.Count > 0)
    {
        return overlapBySpeaker.MaxBy(pair => pair.Value).Key;
    }

    // No overlap (segment boundaries are approximate): use the closest turn if it is near.
    var closest = turns.MinBy(turn => Distance(segment, turn));
    return Distance(segment, closest) <= NearbyTolerance ? closest.Speaker : null;
}
```

1. Sumar, por hablante, los segundos en que sus turnos se solapan con el segmento. Gana el hablante con más (un
   segmento que abarca dos turnos va al dominante).
2. Sin ningún solapamiento: tomar el turno más cercano si está dentro de `NearbyTolerance` (1 s).
3. Si no, `null`: el segmento conserva su etiqueta genérica ("Others").

### `Labels` (numeración)

```csharp
var speakerOf = segments.Select(segment => BestSpeaker(segment, turns)).ToList();

// Number speakers in order of first appearance in the transcript.
var numbers = new Dictionary<int, int>();
foreach (var speaker in speakerOf.OfType<int>())
{
    if (names?.ContainsKey(speaker) != true && !numbers.ContainsKey(speaker))
    {
        numbers[speaker] = numbers.Count + 1;
    }
}

return speakerOf.OfType<int>().Distinct().ToDictionary(
    speaker => speaker,
    speaker => names is not null && names.TryGetValue(speaker, out var name) ? name : Label(labelTemplate, numbers[speaker]));
```

- Los números siguen la **primera aparición en la transcripción**, no los números internos de sherpa-onnx: la primera
  persona remota que habla siempre es "Speaker 1".
- Los hablantes reconocidos por la voz reciben su nombre y **no consumen un número**: la prueba
  `Named_speakers_leave_the_numbers_to_the_others` da `["Ana", "Speaker 1", "Speaker 2"]`.
- Los hablantes que nunca ganan un segmento no reciben ninguna etiqueta.

`Label(template, n)` reemplaza `{n}` (sin distinguir mayúsculas y minúsculas) en `Output.SpeakerLabelTemplate` (por
defecto `"Speaker {n}"`; la validación exige `{n}`); una plantilla vacía vuelve a `"Speaker {n}"`.

`Assign` = `Labels` + reemplazar el hablante de cada segmento. Sin turnos devuelve **la misma instancia de lista**
(la prueba `Without_turns_nothing_changes` usa `Assert.Same`).

En `SessionTranscriber.DiarizeTrack`, la plantilla para la pista del **micrófono** de una reunión con otras pistas es
`MeLabel + " / " + SpeakerLabelTemplate` → `"Me / Speaker 1"`: una persona en la sala contigo, en tu micrófono.

---

## `IVoiceEmbedder` y `SherpaVoiceEmbedder`

Archivo: [`VoiceEmbedder.cs`](../../../../src/Earshot.Core/Diarization/VoiceEmbedder.cs).

```csharp
public interface IVoiceEmbedder : IDisposable
{
    float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns);
}
```

Una **huella de voz** (speaker embedding) es un vector de números que describe cómo suena una voz, producido por una
red neuronal de modo que la misma voz da vectores cercanos y voces distintas dan vectores lejanos
([Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md)).

```csharp
public sealed class SherpaVoiceEmbedder(ModelOptions model, int? threads = null) : IVoiceEmbedder
{
    public static readonly TimeSpan MinSpeech = TimeSpan.FromSeconds(3);

    public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns, TimeSpan minSpeech)
    {
        if (turns.Count == 0 || turns.Sum(t => (t.End - t.Start).TotalSeconds) < minSpeech.TotalSeconds)
        {
            return null;
        }

        using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);

        var extractor = _extractor ??= Create();
        using var stream = extractor.CreateStream();
        foreach (var turn in turns)
        {
            var samples = reader.Read(turn.Start, turn.End - turn.Start);
            if (samples.Length > 0)
            {
                stream.AcceptWaveform(reader.SampleRate, samples);
            }
        }

        stream.InputFinished();
        return extractor.IsReady(stream) ? extractor.Compute(stream) : null;
    }
}
```

- Menos de `minSpeech` (3 s por defecto) en total → `null`: *"Less speech than this gives an unreliable print."*
- El audio de los turnos se introduce, uno tras otro, en un mismo stream: la huella describe todo junto.
- `IsReady` es la comprobación de sherpa-onnx de "hay suficiente audio para calcular".
- El mismo modelo WeSpeaker con el que agrupa la diarización: las huellas tomadas aquí y las huellas dentro de
  sherpa-onnx viven en el mismo "espacio de voces".
- Threads: los que se pasen (el diarizador pasa los suyos) o `SherpaThreads.For(background: false)`.

---

## `SpeakerRecognizer`

Archivo: [`SpeakerRecognizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerRecognizer.cs).

### `Sample` (de qué voz se toma una huella)

```csharp
public static readonly TimeSpan SampleLength = TimeSpan.FromSeconds(60);
public static readonly TimeSpan MinTurn = TimeSpan.FromSeconds(1);

public static IReadOnlyList<SpeakerTurn> Sample(IEnumerable<SpeakerTurn> turns, TimeSpan total, TimeSpan minTurn)
{
    var picked = new List<SpeakerTurn>();
    var sum = TimeSpan.Zero;
    foreach (var turn in turns.Where(t => t.End - t.Start >= minTurn).OrderByDescending(t => t.End - t.Start))
    {
        if (sum >= total)
        {
            break;
        }

        var length = turn.End - turn.Start;
        var take = length < total - sum ? length : total - sum;
        picked.Add(turn with { End = turn.Start + take });
        sum += take;
    }

    return picked.OrderBy(t => t.Start).ToList();
}
```

Primero los turnos **más largos** (los turnos largos son voz limpia; los cortos suelen ser una palabra, una risa o un
solapamiento), saltando los turnos por debajo de `minTurn` (*"shorter ones are mostly a word or a noise"*), hasta
alcanzar `total` (60 s); el último turno se recorta para que encaje. El resultado se vuelve a ordenar por tiempo.
Prueba `Voice_prints_come_from_the_longest_turns`: turnos de 0.5, 30, 40 y 5 s → el turno de 40 s + los primeros 20 s
del turno de 30 s.

### `Prints`

```csharp
public static Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns, IVoiceEmbedder embedder) =>
    Prints(turns, speaker => embedder.Embed(wavPath, Sample(speaker, SampleLength, MinTurn)));

public static Dictionary<int, float[]> Prints(IReadOnlyList<SpeakerTurn> turns, Func<IEnumerable<SpeakerTurn>, float[]?> print)
{
    var prints = new Dictionary<int, float[]>();
    foreach (var speaker in turns.GroupBy(t => t.Speaker))
    {
        if (print(speaker) is { } value)
        {
            prints[speaker.Key] = value;
        }
    }

    return prints;
}
```

Una huella por hablante, en orden de primera aparición (`GroupBy` lo conserva); un hablante para el que la función
devuelve `null` queda fuera. La segunda sobrecarga recibe una función para que el diarizador pueda conectar su respaldo.

### `Match` (poner nombre a los hablantes)

```csharp
public static IReadOnlyDictionary<int, (string Name, float Score)> Match(
    IReadOnlyDictionary<int, float[]> speakers,
    IReadOnlyList<KnownVoice> voices,
    float threshold)
{
    var pairs = speakers
        .SelectMany(s => voices.Select(v => (Speaker: s.Key, Voice: v.Name, Score: VoiceLibrary.Similarity(v, s.Value))))
        .Where(p => p.Score >= threshold)
        .OrderByDescending(p => p.Score);
    var result = new Dictionary<int, (string, float)>();
    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var (speaker, voice, score) in pairs)
    {
        if (!result.ContainsKey(speaker) && used.Add(voice))
        {
            result[speaker] = (voice, score);
        }
    }

    return result;
}
```

Un **emparejamiento voraz uno a uno**: puntuar cada par (hablante, voz conocida), quedarse con los ≥ `threshold`, e ir
del más parecido hacia abajo, dando a cada hablante como mucho un nombre y cada nombre como mucho a un hablante. Dos
hablantes que suenan los dos como Ana: solo el más cercano se convierte en "Ana" (prueba
`Each_person_names_one_speaker_the_most_alike_first`). Una persona no puede aparecer dos veces en una pista.

`Recognize(wav, turns, voices, embedder, threshold)` = `Prints` + `Match` (vacío cuando no hay voces o turnos).
`TranscribeCommand` lo usa; `SessionTranscriber` llama a `Prints` y `Match` por separado porque además guarda las huellas.

**El umbral 0.95.** De `TranscriptionOptions.VoiceThreshold`: *"Calibrated on real calls: from 0.95 no one
got a wrong name; below it, different people started to."* (commit `99ef93c`: voces aprendidas de la primera mitad de
tres llamadas reales, reconocidas en la segunda). Un nombre equivocado es peor que "Speaker 2", así que el valor por
defecto es estricto.

---

## `KnownVoice` y `VoiceLibrary`

Archivo: [`VoiceLibrary.cs`](../../../../src/Earshot.Core/Diarization/VoiceLibrary.cs).

```csharp
public sealed record KnownVoice(string Name, List<float[]> Samples, DateTimeOffset Added);
```

Las personas que enseñó el usuario, en `%LOCALAPPDATA%\Earshot\voices.json` (`EarshotPaths.LocalDir`, que sigue a
`EARSHOT_HOME`). **Solo huellas, nunca audio**, y solo en este equipo.

| Miembro | Qué hace |
|---|---|
| `Load(path?)` | Archivo ausente → biblioteca vacía. JSON inválido → `InvalidOperationException("Invalid voices file ...")` (no se vacía en silencio: eso perdería las voces del usuario en el siguiente guardado). |
| `Add(name, embedding)` | Limpia los espacios del nombre (vacío → `ArgumentException`); busca a la persona sin distinguir mayúsculas y minúsculas o la crea; añade la huella **normalizada** (longitud 1). Devuelve la voz. |
| `Remove(name)` / `Find(name)` | Sin distinguir mayúsculas y minúsculas, sin espacios sobrantes. |
| `Save()` | JSON indentado, escrito de forma atómica (`SafeFile.WriteAllTextAtomic`). |
| `Similarity(voice, embedding)` | Coseno entre `embedding` y la **suma de las muestras de la voz** (misma dirección que su promedio). Las muestras de otra longitud se ignoran. |
| `Cosine(a, b)` | Coseno simple; 0 cuando las longitudes difieren o un vector es cero. |

```csharp
public static float Similarity(KnownVoice voice, float[] embedding)
{
    if (voice.Samples.Count == 0)
    {
        return 0;
    }

    var mean = new float[voice.Samples[0].Length];
    foreach (var sample in voice.Samples.Where(s => s.Length == mean.Length))
    {
        for (var i = 0; i < mean.Length; i++)
        {
            mean[i] += sample[i];
        }
    }

    return Cosine(mean, embedding);
}
```

La variable se llama `mean` pero guarda la suma: dividir por la cantidad no cambiaría el coseno, que solo depende de la
dirección. Como las muestras se normalizan antes de guardarse, cada muestra pesa lo mismo en esa dirección. Prueba
`Similarity_is_the_cosine_to_the_average_print`: muestras `[1,0]` y `[0,1]` → `[1,1]` puntúa 1, `[1,0]` puntúa 0.707.

---

## `MeetingVoices`

Archivo: [`MeetingVoices.cs`](../../../../src/Earshot.Core/Diarization/MeetingVoices.cs).

Después de diarizar una pista, `SessionTranscriber.DiarizeTrack` guarda **la huella de cada hablante por etiqueta**
junto al audio: `others.wav.voices.json`, p. ej. `{"Speaker 1":[...],"Ana":[...]}`. Por qué: *"'earshot voices add --transcript'
takes a person's print from here: exactly what recognition compares, without processing the audio again."*

| Método | Qué hace |
|---|---|
| `PathFor(wav)` | `wav + ".voices.json"` |
| `Save(wav, prints)` | Escribe el JSON; un error de E/S es un aviso, no un fallo. |
| `Find(wav, label)` | La huella de una etiqueta (sin distinguir mayúsculas y minúsculas, sin espacios sobrantes); `null` si falta o es ilegible. |

El archivo vive en la carpeta de audio de la reunión, así que la retención lo borra junto con el audio.

---

## `VoiceProblem`, `VoiceLesson` y `VoiceTeacher`

Archivo: [`VoiceTeacher.cs`](../../../../src/Earshot.Core/Diarization/VoiceTeacher.cs). Se movió a Core para que la CLI
y la página Personas de la app lo compartan (commit `7415205`).

```csharp
public enum VoiceProblem { None, NoName, NoSpeakerModels, TooLittleSpeech, FileNotFound, AudioNotLinked, AudioGone, NoLines, NoSpeech }

public sealed record VoiceLesson(
    KnownVoice? Voice,
    string? Error,
    bool FromMeetingPrints = false,
    double Seconds = 0,
    IReadOnlyList<(string Name, float Score)>? SimilarVoices = null,
    VoiceProblem Problem = VoiceProblem.None)
{
    public static VoiceLesson Failed(VoiceProblem problem, string error, double seconds = 0) => new(null, error, Seconds: seconds, Problem: problem);
    public bool Succeeded => Voice is not null;
    public bool LittleSpeech => Voice is not null && !FromMeetingPrints && Seconds < 20;
}
```

`VoiceProblem` permite que la app muestre el motivo **en el idioma del usuario**; `Error` es el texto en inglés para la
CLI. `LittleSpeech` (< 20 s de voz, no a partir de una huella guardada) hace que la interfaz sugiera añadir otra
muestra más adelante.

### Leer una transcripción

```csharp
[GeneratedRegex(@"^(?:\*\*)?\[(\d{2,}:\d{2}:\d{2})\] (.+?):(?:\*\*)? ")]
private static partial Regex LineRegex();
```

Reconoce los dos formatos que escribe `TranscriptWriter`: Markdown `**[00:00:05] Speaker 2:** text` y texto plano
`[00:00:05] Speaker 2: text`. El grupo 1 es la hora, el grupo 2 la etiqueta.

| Método | Qué hace |
|---|---|
| `Speakers(transcript)` | Etiquetas distintas, en orden de aparición. La página Personas las lista. |
| `IsMe(options, label)` | La etiqueta es el usuario: `Output.MeLabel` o uno de los valores por defecto anteriores `Me`, `Eu`, `Yo` (commit `d785746`: después de que "Me" pasara a ser "Eu", las transcripciones antiguas siguen diciendo "Me"). |
| `OnMicrophone(options, label)` | El usuario, o `"<me> / ..."` (una persona separada de la pista del micrófono). Decide entre `me.wav` y `others.wav`. |
| `AudioDirectory(transcript)` | La carpeta de audio de la reunión a partir de las 30 primeras líneas: front matter Markdown `audio: "E:\\...\\<id>"` (sin escapes) o la cabecera de texto `Audio: ...` en las 3 primeras líneas. `null` cuando no se conservó el audio. |

### `FromTranscript` → `FindSpeech` → `Learn`

```csharp
private static VoiceLesson? FindSpeech(EarshotOptions options, string transcript, string speaker, out string wav, out IReadOnlyList<SpeakerTurn> turns, out float[]? saved)
{
    // ... file exists? audio linked? (FileNotFound, AudioNotLinked)
    var label = speaker.Trim();
    wav = Path.Combine(audioDir, OnMicrophone(options, label) ? "me.wav" : "others.wav");
    // ... wav exists? (AudioGone: "retention may have deleted it")

    var timed = File.ReadLines(transcript)
        .Select(l => LineRegex().Match(l))
        .Where(m => m.Success)
        .Select(m => (Start: TimeSpan.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Speaker: m.Groups[2].Value.Trim()))
        .ToList();
    var lines = new List<(TimeSpan Start, TimeSpan End)>();
    for (var i = 0; i < timed.Count; i++)
    {
        if (timed[i].Speaker.Equals(label, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + 1 < timed.Count ? timed[i + 1].Start : timed[i].Start + MaxLine;
            lines.Add((timed[i].Start, end - timed[i].Start > MaxLine ? timed[i].Start + MaxLine : end));
        }
    }

    // ... no lines → NoLines (lists the speakers that exist)

    var track = wav;
    var found = lines.SelectMany(l => Speech(track, l.Start, l.End)).ToList();
    saved = MeetingVoices.Find(wav, label);
    // ... nothing found and no saved print → NoSpeech

    // With the meeting's print, the lines only tell how much the person spoke.
    turns = found.Count > 0 ? found : lines.Select(l => new SpeakerTurn(l.Start, l.End, 0)).ToList();
    return null;
}
```

1. Comprobar la transcripción, la carpeta de audio vinculada y la pista correcta (`me.wav` u `others.wav`).
2. Leer cada línea con hora. Una transcripción solo guarda horas de **inicio**, así que se supone que una línea del
   hablante elegido dura hasta que empieza la siguiente línea, **con un máximo de 20 s** (`MaxLine`: *"the next line
   may be someone else's"*).
3. Dentro del tiempo de cada línea, encontrar la voz real con `Speech` (abajo): el tiempo de una línea incluye pausas,
   y *"silence makes everyone's prints alike"*.
4. Buscar la huella que la reunión guardó para esa etiqueta.
5. Fallar solo si no hay ni voz ni huella guardada.

```csharp
private static List<SpeakerTurn> Speech(string wav, TimeSpan start, TimeSpan end)
{
    using var reader = new PcmTrackReader(wav);
    var samples = reader.Read(start, end - start);
    return Bridge(EnergySpeechDetector.Detect(samples, reader.SampleRate, start), WordGap)
        .Where(r => r.Duration >= TimeSpan.FromSeconds(0.5))
        .Select(r => new SpeakerTurn(r.Start, r.End, 0))
        .ToList();
}

internal static List<TimeRange> Bridge(IReadOnlyList<TimeRange> ranges, TimeSpan gap)
{
    // joins ranges whose gap is shorter than `gap`
}
```

`Bridge` con `WordGap` = 0.3 s: el commit `b5d3d1f` descubrió que el detector de energía *"cut ordinary speech into
pieces too short to count"* (las pausas entre palabras); unir los huecos menores de 0.3 s mantiene una frase entera, y
después se descartan los tramos menores de 0.5 s. Prueba `Pauses_between_words_keep_a_stretch_whole`:
`[0–0.35, 0.5–0.85, 1.0–1.35, 3–3.4]` → `[0–1.35, 3–3.4]`.

```csharp
private static VoiceLesson Learn(EarshotOptions options, VoiceLibrary library, string name, string wav, IReadOnlyList<SpeakerTurn> turns, float[]? saved)
{
    if (string.IsNullOrWhiteSpace(name)) return VoiceLesson.Failed(VoiceProblem.NoName, "Give the person's name.");

    var sample = SpeakerRecognizer.Sample(turns, SpeakerRecognizer.SampleLength, SpeakerRecognizer.MinTurn);
    var seconds = sample.Sum(t => (t.End - t.Start).TotalSeconds);
    var print = saved;
    if (print is null)
    {
        // Only working the print out of the audio needs the speaker models.
        if (!ModelCatalog.DiarizationModelsPresent(options.Model)) return VoiceLesson.Failed(VoiceProblem.NoSpeakerModels, "...");
        using var embedder = new SherpaVoiceEmbedder(options.Model);
        print = embedder.Embed(wav, sample);
    }

    if (print is null) return VoiceLesson.Failed(VoiceProblem.TooLittleSpeech, $"Too little speech to learn the voice ({seconds:0} s; at least 3 s).", seconds);

    var similar = library.Voices
        .Where(v => !v.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
        .Select(v => (v.Name, Score: VoiceLibrary.Similarity(v, print)))
        .Where(v => v.Score >= options.Transcription.VoiceThreshold)
        .OrderByDescending(v => v.Score)
        .ToList();
    var voice = library.Add(name, print);
    library.Save();
    return new VoiceLesson(voice, null, saved is not null, seconds, similar);
}
```

(Abreviado: el código real tiene llaves y los mensajes completos.)

- La **huella guardada gana**: es exactamente lo que comparó el reconocimiento durante esa reunión, y no necesita
  modelos (prueba `The_print_saved_with_the_meeting_is_learned_as_it_is`).
- Si no, la huella se calcula a partir de hasta 60 s de la voz encontrada.
- **Voces parecidas:** si la nueva huella ya está a ≥ `VoiceThreshold` de *otra* persona conocida, la lección igualmente
  tiene éxito pero las informa, para que la CLI avise *"check it is the right person"*.

### `FromAudio`

Convierte cualquier archivo de audio (wav, mp3, m4a...) a un WAV temporal de 16 kHz mono, trata el archivo entero como
un solo turno y llama a `Learn` (que toma sus primeros 60 s como muestra). El archivo temporal siempre se borra. Aquí no
se hace detección de voz: se espera que el clip contenga solo a esa persona hablando (README: "20 s or more of that person").

---

## `SherpaThreads`

Archivo: [`SherpaThreads.cs`](../../../../src/Earshot.Core/Diarization/SherpaThreads.cs).

```csharp
public static int For(bool background) => background
    ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
```

| Máquina | Primer plano (después de la reunión) | Segundo plano (durante la llamada) |
|---|---|---|
| 4 procesadores lógicos | 2 | 1 |
| 8 | 4 | 2 |
| 16 | 8 | 4 |
| 32 | 8 | 4 |

Durante una llamada la CPU se comparte con la app de la reunión (vídeo, codificación de audio); la diarización en
segundo plano no debe hacer que la llamada se entrecorte. Mientras tanto Whisper se ejecuta en la GPU, así que los dos
apenas compiten.

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Faltan los modelos de diarización | `Config` lanza una excepción; `SessionTranscriber.Diarize` la captura, registra *"speaker diarization failed; keeping generic labels"* y mantiene "Others". La transcripción nunca se pierde (prueba `A_diarization_failure_keeps_the_transcript`). |
| El embedder falla (huellas de voz) | `VoicePrints` registra el error y no devuelve ninguna: los hablantes siguen numerados, sin nombres, sin guardar `voices.json` (prueba `A_voice_recognition_failure_keeps_numbered_speakers`). |
| `voices.json` está corrupto | `RecognizeVoices` registra un aviso y no pone nombre a nadie. `earshot voices` falla con el mensaje "Invalid voices file". |
| Un hablante casi no dice nada en una ventana | No hay huella con calidad de reconocimiento; se prueba el respaldo con calidad de unión (≥ 0.5 s); si sigue sin haberla, ese hablante local no se puede unir y se convierte en un hablante aparte de la reunión. |
| `Speakers = 3` pero una ventana dividió a una persona en dos | El linker nunca une dos hablantes de una misma ventana, así que la reunión puede acabar con más de 3 hablantes. |
| La reunión termina mientras se diariza una ventana | No se puede interrumpir. `StopAsync` no espera; el `Diarize` final espera en la barrera de la pista y reutiliza la ventana terminada. |
| Los ajustes de diarización cambian entre la pasada en vivo y la final | La clave de caché difiere, así que todas las ventanas se vuelven a diarizar al final. |
| Una pista más corta que una ventana | Una ventana, sin unión, sin huellas durante la diarización; `Speakers` se pasa directamente a sherpa-onnx. |
| `DiarizationWindowMinutes = 0` | La pista entera de una vez después de la reunión, como antes de que existieran las ventanas. `Prediarize` no hace nada. |
| Dos personas con voces muy parecidas | La diarización puede mezclarlas; el reconocimiento con 0.95 puede no nombrar a ninguna. README: "overlapping speech and very similar voices can be mixed up". |
| Enseñar a partir de una reunión cuyo audio se borró | `AudioGone`: *"retention may have deleted it"*. |
| Enseñar "Speaker 1" cuyas líneas están en silencio pero se guardó una huella | Funciona a partir de la huella guardada. |

## Ajustes que afectan a este módulo

Todos en vivo (los sustituye `LiveConfig`, se leen en la siguiente reunión o transcripción).

| Clave | Por defecto | Validación | Efecto |
|---|---|---|---|
| `Transcription.Diarization` | `false` | — | Diarizar la pista "Others". |
| `Transcription.DiarizeMicrophone` | `false` | — | Diarizar también la pista del micrófono (reuniones presenciales). |
| `Transcription.Speakers` | `0` (automático) | 0–20 | Número conocido de hablantes. |
| `Transcription.DiarizationWindowMinutes` | `10` | 0, o 2–240 | Longitud de la ventana; 0 = la pista entera después de la reunión. |
| `Transcription.DiarizationThreshold` | `0.5` | > 0 y < 2 | Distancia de clustering de sherpa-onnx; también define la similitud de unión (`1.2 − threshold`, recortada a 0.1–0.95). Más alto = menos hablantes. |
| `Transcription.VoiceThreshold` | `0.95` | — (sin comprobación en `ConfigValidator`) | Coseno necesario para poner nombre a un hablante; también el aviso de "voz parecida" al enseñar. |
| `Output.SpeakerLabelTemplate` | `Speaker {n}` | debe contener `{n}` | Etiqueta de los hablantes numerados. |
| `Output.MeLabel` | `Me` (según el idioma en la configuración inicial) | — | Decide en qué pista vive una etiqueta al enseñar. |
| `Model.Directory` | carpeta de modelos | — | Dónde están los dos modelos ONNX. |

Línea de comandos: `earshot transcribe <file> --diarize` (o `--speakers N`, que lo implica); `earshot models download
--diarization`; `earshot voices`, `voices add <name> --transcript <file> --speaker "<label>"`, `voices add <name>
--audio <clip>`, `voices remove <name>`.

## Pruebas

En [`tests/Earshot.Tests/Diarization`](../../../../tests/Earshot.Tests/Diarization):

| Clase (archivo) | Prueba | Qué demuestra |
|---|---|---|
| `SpeakerAssignerTests` (`DiarizationTests.cs`) | `Labels_segments_by_largest_overlap_and_numbers_by_first_appearance` | Los hablantes en bruto 7 y 3 pasan a ser "Pessoa 1" y "Pessoa 2" por primera aparición. |
| | `Segment_spanning_two_turns_goes_to_the_dominant_speaker` | Gana el mayor solapamiento total. |
| | `Uses_a_nearby_turn_when_boundaries_do_not_overlap_and_keeps_label_when_far` | Tolerancia de 1 s; los segmentos lejanos conservan "Others". |
| | `Without_turns_nothing_changes` | Se devuelve la misma instancia. |
| `SessionDiarizationTests` | `Other_participants_get_individual_labels` | Solo se diariza `others.wav`; "Me" intacto. |
| | `Disabled_by_default` | Ninguna llamada al diarizador; líneas unidas bajo "Others". |
| | `Known_voices_get_their_name_and_the_others_are_numbered` | "Ana" reconocida; huellas guardadas por etiqueta en `others.wav.voices.json`. |
| | `Keeps_the_speakers_prints_even_without_known_voices` | Huellas guardadas incluso con una biblioteca vacía. |
| | `A_voice_recognition_failure_keeps_numbered_speakers` | Un fallo del embedder no es fatal. |
| | `A_diarization_failure_keeps_the_transcript` | Un fallo del diarizador mantiene las etiquetas genéricas; sesión `Done`. |
| `VoiceTests` | `Keeps_voices_by_name_across_loads` | Nombres sin distinguir mayúsculas y minúsculas, muestras normalizadas, eliminar, nombre vacío rechazado. |
| | `Similarity_is_the_cosine_to_the_average_print` | Coseno con la huella promedio; longitudes distintas → 0. |
| | `Each_person_names_one_speaker_the_most_alike_first` | Emparejamiento voraz uno a uno con umbral. |
| | `Voice_prints_come_from_the_longest_turns` | `Sample` elige los turnos más largos hasta 60 s. |
| | `Each_speaker_gets_a_print_from_their_turns_of_a_second_or_more` | Turnos < 1 s ignorados; sin huella para ese hablante. |
| | `Prints_follow_the_order_speakers_first_talk_and_leave_out_those_without_one` | Orden y manejo de `null`. |
| | `The_speaker_models_use_fewer_threads_beside_a_meeting` | Fórmula de `SherpaThreads`. |
| | `Named_speakers_leave_the_numbers_to_the_others` | Los nombres no consumen números. |
| `VoiceTeacherTests` | `Speech_with_pauses_between_words_is_found` | Se encuentra la voz (llega hasta el punto de necesitar modelos). |
| | `Silent_lines_and_missing_speakers_say_which_it_is` | `NoSpeech` vs `NoLines` (con la lista de hablantes). |
| | `The_print_saved_with_the_meeting_is_learned_as_it_is` | Se usa la huella guardada sin modelos. |
| | `The_user_is_known_by_the_label_of_older_transcripts_too` | `IsMe` con etiquetas antiguas; "Meire" no es "Me". |
| | `A_person_split_from_an_older_microphone_track_is_learned_from_it` | "Me / Speaker 1" → `me.wav`. |
| | `Pauses_between_words_keep_a_stretch_whole` | `Bridge`. |
| `SpeakerLinkerTests` (`WindowedDiarizationTests.cs`) | cinco pruebas | Unión entre ventanas, nunca dentro de una ventana, umbral, número conocido, hablantes sin huella. |
| `DiarizationWindowsTests` | `A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter`, `Window_minutes_zero_diarizes_the_whole_track_at_once`, `The_link_threshold_follows_the_clustering_threshold`, `The_cache_keeps_windows_by_their_exact_bounds_and_settings`, `An_in_memory_cache_writes_nothing` | Ventanas, validación de ajustes, umbral de unión, reglas de la caché. |
| `LiveDiarizationTests` | `Tracks_that_tell_speakers_apart_are_diarized_after_each_pass` | Una pasada en vivo dispara `Prediarize`; `Diarized` se actualiza. |
| | `Stopping_does_not_wait_for_a_window_being_diarized` | `StopAsync` retorna mientras una ventana se ejecuta; el diarizador se libera cuando esta termina. |
| | `Without_tracks_to_diarize_nothing_is_diarized` | Sin rutas → ninguna llamada. |

Ninguna prueba ejecuta sherpa-onnx en sí: los modelos reales no forman parte de la suite de pruebas.

## Autoevaluación

1. ¿Por qué la pista "Others" se diariza en ventanas de 10 minutos en lugar de toda de una vez?
   <details><summary>Respuesta</summary>Para que cada ventana se pueda diarizar mientras la reunión todavía se está grabando. Cuando la reunión termina solo queda la última ventana: después de una llamada de 75 minutos la transcripción estuvo lista en 99 s en lugar de unos 12 minutos, con hablantes que coinciden con la diarización de la pista entera más o menos tanto como lo hace un pequeño cambio de ajustes.</details>
2. El hablante 0 de la ventana 1 y el hablante 0 de la ventana 2: ¿son la misma persona?
   <details><summary>Respuesta</summary>No necesariamente. Los números de hablante son locales a cada ventana. `SpeakerLinker` decide, a partir de las huellas de voz, qué hablantes locales son la misma persona.</details>
3. ¿Por qué `SpeakerLinker` nunca une dos hablantes de la misma ventana, incluso con huellas casi idénticas?
   <details><summary>Respuesta</summary>La diarización vio a ambos en esa ventana y los distinguió (por ejemplo, por la alternancia de turnos). El linker confía en esa decisión; unirlos contradiría una evidencia que las huellas solas no tienen.</details>
4. ¿Contra qué protege `GC.KeepAlive(callback)` en `DiarizeWindow`?
   <details><summary>Respuesta</summary>El delegado de progreso se pasa a código nativo. Sin una referencia administrada después de la llamada, el recolector de basura podría recogerlo mientras sherpa-onnx todavía lo está llamando, lo que provocaría un fallo. `KeepAlive` lo mantiene alcanzable hasta que `ProcessWithCallback` retorna.</details>
5. Dos hablantes puntúan 0.97 y 0.98 contra "Ana". ¿Qué muestra la transcripción?
   <details><summary>Respuesta</summary>El hablante de 0.98 se convierte en "Ana"; el otro sigue numerado ("Speaker 1"...). `Match` es uno a uno, el más parecido primero.</details>
6. ¿Por qué `VoiceThreshold` es 0.95 por defecto, y qué pasa si se sube?
   <details><summary>Respuesta</summary>Se calibró con llamadas reales: a partir de 0.95 nadie recibió un nombre equivocado. Subirlo da menos nombres y más seguros (más hablantes se quedan como "Speaker N").</details>
7. Al enseñar a partir de una transcripción, ¿por qué Earshot prefiere la huella guardada con la reunión?
   <details><summary>Respuesta</summary>Es exactamente la huella que comparó el reconocimiento durante esa reunión, no necesita modelos de hablante y funciona incluso cuando la persona habló bajo (el detector de energía podría no encontrar voz).</details>
8. ¿Cuántos threads usa la diarización en un portátil de 8 procesadores durante una llamada, y después?
   <details><summary>Respuesta</summary>2 durante la llamada (`8 / 4`, como máximo 4) y 4 después (`8 / 2`, como máximo 8).</details>
