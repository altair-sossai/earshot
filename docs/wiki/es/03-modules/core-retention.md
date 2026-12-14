# Core: retención (`Retention`)

[← Core: plataforma](core-platform.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Core: actualizaciones →](core-updates.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Retention/`](../../../../src/Earshot.Core/Retention/)

```
Retention/
└── RetentionService.cs   ← RetentionResult; borra las transcripciones antiguas de Earshot (y lo que les pertenece), las grabaciones terminadas antiguas y las listas de tareas antiguas
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Papel aquí |
|---|---|
| [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) (`RetentionLoopAsync`) | Ejecuta la retención al arrancar y después cada hora mientras el grabador está en marcha. |
| [`Cli/Commands/CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs) | `earshot cleanup [--dry-run] [--days N]`: la ejecuta una vez, a mano. |
| [`Cli/Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry --discard`: la única forma de borrar grabaciones fallidas. |
| [`Core/Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `RetentionOptions`: `Days`, `DeleteTranscripts`, `DeleteTranscriptAudio`, `DeleteAudio`. |
| [`Core/Output/TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs), `TranscriptFiles.cs`, `TranscriptWriter.cs`, `MeetingSummary.cs`, `MeetingDetails.cs` | La regla del marcador, el listado de archivos, la carpeta de capturas de pantalla, los archivos acompañantes. Consulta [Core: salida](core-output.md). |
| [`Core/TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs) | `TaskStore.All` (todo `*.tasks.json` bajo la carpeta de transcripciones), `TaskStore.Load`, `TaskStore.PathOf`; `TaskDetectionOptions.KeepDays`. Consulta [Detección de tareas](core-task-detection.md). |
| [`Core/Audio/MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) | `FilesOf(transcript)`: el audio guardado junto a una transcripción. |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) | `SessionStore.All()` y `SessionStatus`. Consulta [Core: pipeline](core-pipeline.md). |
| [`Core/SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs) | `SafeFile.Try`: un borrado que falla (bloqueado, protegido, ya no existe) devuelve false en lugar de lanzar una excepción. |
| [`Core/Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs) | `Log.Prune(days)`: los archivos de log antiguos se van con el mismo periodo. |
| Pruebas | [`tests/Earshot.Tests/Retention/RetentionTests.cs`](../../../../tests/Earshot.Tests/Retention/RetentionTests.cs), además de `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` y `TranscriptFilesTests.Only_the_retention_skips_hidden_files`. |

## Para qué sirve

> 📖 **Desde cero:** [Markdown y front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md) (cómo se encuentra el marcador) y [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md) (por qué un borrado puede fallar y no debe hacer caer el programa).

Earshot graba todas las reuniones, todos los días. Sin limpieza, un año de reuniones son unos 230 MB de WAV por
hora de reunión (README, "Going back to the audio"), más los MP3, las capturas de pantalla y las transcripciones. Las reuniones
además son sensibles: guardarlas para siempre es un riesgo para la privacidad. Por eso Earshot borra lo que
tiene más de **30 días**. En una instalación nueva eso es solo el audio (las grabaciones y los MP3 junto a las
transcripciones): los textos ocupan poco, son lo que la gente vuelve a consultar y se conservan hasta que el usuario
decida otra cosa. Una configuración guardada antes de que existiera `DeleteTranscriptAudio` sigue significando lo que
significaba: las transcripciones también se van.

Borrar archivos automáticamente en una carpeta que el usuario también usa es peligroso. Todo el diseño de este módulo
gira en torno a **lo que nunca debe borrar**:

- un archivo de la carpeta de transcripciones que Earshot no escribió (las notas del usuario, un resumen que editó);
- una grabación que todavía no se ha transcrito (`Pending`, `Recording`, `Transcribing`);
- una grabación cuya transcripción **falló** (su audio es todo lo que hay: el commit `1faac82` cambió esto después de que
  el audio de una reunión fallida se borrara 30 días después sin ninguna transcripción);
- una carpeta de capturas de pantalla que también contiene un archivo del usuario;
- la lista de tareas de una reunión que aún no terminó (su `State` no es `Done`).

```mermaid
flowchart TD
    Run["RetentionService.Run(options, now, dryRun)"] --> K{"¿TaskDetection.KeepDays > 0?"}
    K -- sí --> TL["DeleteOldTaskLists: *.tasks.json, State == Done, inicio < now - KeepDays"]
    TL --> D{"¿Days > 0?"}
    K -- no --> D
    D -- no --> Nothing["devuelve (solo las listas de tareas)"]
    D -- sí --> Cut["cutoff = now - Days"]
    Cut --> T{"¿DeleteTranscripts?"}
    T -- sí --> OT["OldTranscripts: .md/.txt, última escritura < cutoff, IsEarshotTranscript"]
    OT --> Each["borra transcripción + capturas + audio + resumen + detalles + tareas"]
    Each --> Empty["RemoveEmptyDirectories (no en dry run)"]
    T -- no --> TA{"¿DeleteTranscriptAudio?"}
    TA -- sí --> AF["DeleteOldTranscriptAudio: el audio junto a las transcripciones antiguas, y los enlaces a él"]
    AF --> Log
    Cut --> A{"¿DeleteAudio?"}
    A -- sí --> OS["SessionStore.All(): Status == Done y terminada < cutoff"]
    OS --> Dir["borra la carpeta de la sesión"]
    Empty --> Log["Log.Prune(Days) + línea de log de resumen (no en dry run)"]
    Dir --> Log
```

## `RetentionResult` (record)

```csharp
public sealed record RetentionResult(IReadOnlyList<string> Transcripts, IReadOnlyList<string> Sessions, long Bytes, IReadOnlyList<string>? Tasks = null, IReadOnlyList<string>? Audio = null)
{
    public IReadOnlyList<string> TaskLists => Tasks ?? [];

    public IReadOnlyList<string> AudioFiles => Audio ?? [];

    public int Count => Transcripts.Count + Sessions.Count + TaskLists.Count + AudioFiles.Count;
}
```

Las transcripciones y las carpetas de sesión borradas (o que *se borrarían*, en un dry run), y los bytes liberados. `Bytes`
incluye los acompañantes (capturas de pantalla, audio, resumen, detalles, tareas) de cada transcripción. `TaskLists`
contiene las listas de tareas borradas **por sí solas** (más antiguas que `TaskDetection.KeepDays`); la lista de
tareas de una transcripción borrada se va con ella y no aparece ahí. `AudioFiles` es lo mismo para el audio borrado
junto a transcripciones que se **conservaron** (`DeleteTranscriptAudio`). `Tasks` y `Audio` son opcionales, así que las
formas antiguas siguen compilando.

## `RetentionService` (static partial class)

[`RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs). Su historia: se añadió con
la diarización en el commit `2f8c862` ("deletes old transcripts written by Earshot and old finished recordings,
hourly while running; never deletes other files or untranscribed sessions"), aprendió a borrar capturas de pantalla
(`6799fa8`), archivos de audio (`18d918e`), resúmenes (`37f142e`) y detalles (`9def4d5`) junto con su transcripción,
a conservar las reuniones fallidas (`1faac82`), se reestructuró en torno a un único `Deleter` (`d3a1c32`), y pasó a compartir la
regla del marcador de la lista de reuniones (`4b647a6`).

### `Run`: línea por línea

```csharp
public static RetentionResult Run(EarshotOptions options, DateTimeOffset now, bool dryRun = false)
{
    var retention = options.Retention;
    var deleter = new Deleter(dryRun);
    var tasks = new List<string>();
    long bytes = 0;
    if (options.TaskDetection.KeepDays > 0)
    {
        try
        {
            bytes += DeleteOldTaskLists(options.Output.ExpandedTranscriptsDir, now - TimeSpan.FromDays(options.TaskDetection.KeepDays), deleter, tasks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The task lists are a side matter: the transcripts and recordings below are still cleaned up.
            Log.Warning($"Retention: could not go through the task lists: {ex.Message}");
        }
        if (!dryRun && tasks.Count > 0)
        {
            Log.Info($"Retention: deleted the tasks of {tasks.Count} meeting(s) older than {options.TaskDetection.KeepDays} day(s).");
        }
    }

    if (retention.Days <= 0)
    {
        return new RetentionResult([], [], bytes, tasks);
    }

    var cutoff = now - TimeSpan.FromDays(retention.Days);
    var transcripts = new List<string>();
    var sessions = new List<string>();
    var audio = new List<string>();
    if (retention.DeleteTranscripts)
    {
        bytes += DeleteOldTranscripts(options.Output.ExpandedTranscriptsDir, cutoff, deleter, transcripts);
    }
    else if (retention.DeleteTranscriptAudio)
    {
        bytes += DeleteOldTranscriptAudio(options.Output.ExpandedTranscriptsDir, cutoff, deleter, audio);
    }

    if (retention.DeleteAudio)
    {
        bytes += DeleteOldRecordings(options.Output.ExpandedAudioDir, cutoff, deleter, sessions);
    }

    if (!dryRun)
    {
        Log.Prune(retention.Days);
        if (transcripts.Count + sessions.Count + audio.Count > 0)
        {
            Log.Info($"Retention: deleted {transcripts.Count} transcript(s), {audio.Count} audio file(s) of kept transcripts and {sessions.Count} recording(s) older than {retention.Days} day(s).");
        }
    }

    return new RetentionResult(transcripts, sessions, bytes, tasks, audio);
}
```

0. **Primero las listas de tareas**, con su propio plazo (`TaskDetection.KeepDays`, 0 = apagado) y su propio
   corte. El `try`/`catch` las vuelve un asunto aparte: una `IOException` o `UnauthorizedAccessException` al
   recorrerlas es una advertencia, y las transcripciones y grabaciones se siguen limpiando. Su línea de log es aparte.
1. `var retention = options.Retention`: la sección se lee **una sola vez**; si la configuración se recarga
   durante la ejecución (`LiveConfig` intercambia secciones), la ejecución sigue siendo coherente.
2. `Days <= 0` significa "conservar para siempre" (la validación admite 0–3650): solo se devuelven las listas de tareas (si las hay).
3. `cutoff = now - Days`. `now` es un parámetro, no `DateTimeOffset.Now` dentro del método, así que las pruebas pasan una fecha fija
   (`2026-12-20 12:00 UTC` en `RetentionTests`).
4. Un único `Deleter` para toda la ejecución: es lo único que sabe si se trata de un dry run.
5. Transcripciones, después grabaciones, cada una tras su propio interruptor. Cuando las transcripciones se conservan,
   `DeleteTranscriptAudio` borra igualmente el audio junto a las antiguas; cuando se borran, su audio se va con ellas de todos modos.
6. Solo una ejecución real poda los logs (`Log.Prune(Days)` borra los archivos `earshot-*.log` más antiguos que el mismo
   periodo) y escribe una línea de log, y solo cuando se borró algo (para que la ejecución de cada hora no llene el
   log de "deleted 0").

### `DeleteOldTranscripts`

```csharp
private static long DeleteOldTranscripts(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var file in OldTranscripts(root, cutoff))
    {
        var size = file.Length;
        if (deleter.Delete(file))
        {
            deleted.Add(file.FullName);
            bytes += size + DeleteScreenshots(file.FullName, deleter) + DeleteAudioFiles(file.FullName, deleter) + deleter.DeleteIfExists(MeetingSummary.PathOf(file.FullName)) + deleter.DeleteIfExists(MeetingDetailsFile.PathOf(file.FullName)) + deleter.DeleteIfExists(TaskDetection.TaskStore.PathOf(file.FullName));
        }
    }

    if (!deleter.DryRun)
    {
        RemoveEmptyDirectories(root);
    }

    return bytes;
}
```

- El tamaño se lee **antes** del borrado (después, `FileInfo.Length` lanzaría una excepción).
- Los acompañantes se borran **solo si la propia transcripción se borró**: una transcripción bloqueada (abierta
  en un editor) conserva sus capturas de pantalla, audio, resumen, detalles y tareas, y se vuelve a intentar a la hora siguiente.
- Lo que pertenece a `2026-12-05\1400-teams.md`:

| Acompañante | Ruta | Regla |
|---|---|---|
| Capturas de pantalla | `1400-teams\*.png` | Solo los PNG con nombre de marca de tiempo (`DeleteScreenshots`). |
| Audio | `1400-teams.mp3`, `.me.mp3`, `.others.mp3` (o `.wav`) | `MeetingAudioExporter.FilesOf`. |
| Resumen | `1400-teams.summary.md` | `MeetingSummary.PathOf`. |
| Detalles | `1400-teams.details.json` | `MeetingDetailsFile.PathOf`. |
| Tareas | `1400-teams.tasks.json` | `TaskStore.PathOf` ([detección de tareas](core-task-detection.md)). |

- Después del bucle, `RemoveEmptyDirectories` elimina las carpetas de fecha (y cualquier otra carpeta) que hayan quedado vacías,
  de la más profunda a la menos profunda (`OrderByDescending(d => d.Length)`: una ruta más larga nunca es padre de una más corta, así que
  los hijos se visitan antes que sus padres).

### `OldTranscripts` y la comprobación del marcador

```csharp
private static IEnumerable<FileInfo> OldTranscripts(string root, DateTimeOffset cutoff)
{
    if (!Directory.Exists(root))
    {
        return [];
    }

    return TranscriptFiles.Enumerate(root, skipInaccessible: true)
        .Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime && IsEarshotTranscript(f.FullName))
        .ToList();
}

public static bool IsEarshotTranscript(string path)
{
    if (MeetingSummary.IsSummary(path))
    {
        return false; // an agent may copy the transcript's front matter into it
    }

    try
    {
        return TranscriptLibrary.IsEarshotTranscript(new FileInfo(path));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
    {
        return false;
    }
}
```

- `skipInaccessible: true`: una carpeta que no se puede leer se omite, y también los **archivos ocultos y de sistema**
  (el valor por defecto de `EnumerationOptions` de .NET), que un usuario no esperaría ver borrados.
- La **antigüedad** de una transcripción es la **hora de última escritura** de su archivo, no la fecha de la reunión en su cabecera. Leer
  la fecha de un archivo es barato; la comprobación del marcador lee el archivo, así que va en segundo lugar en el `&&`.
- `.ToList()` materializa la lista **antes** de borrar nada: borrar mientras se enumera un directorio
  puede hacer que la enumeración se salte o repita entradas.
- `IsEarshotTranscript` es la regla de seguridad:
  1. Un `.summary.md` nunca es una transcripción (un agente puede copiar el front matter de la transcripción, marcador
     incluido, en su resumen: prueba `The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself`).
  2. Si no, **la misma regla que la lista de reuniones** (`TranscriptLibrary.IsEarshotTranscript`, commit
     `4b647a6`): Markdown con `generator: Earshot` dentro de un front matter que empieza en la línea 1, o un archivo de texto
     cuya primera línea es la cabecera de Earshot y cuyas últimas líneas llevan `Generated by Earshot`. Así, "las notas que solo
     mencionan el marcador no son transcripciones" (la prueba con ese nombre, con tres notas engañosas).
  3. Cualquier error de lectura o de análisis → "no es nuestra" → se conserva. **Ante la duda, conservar.**

### `DeleteOldTranscriptAudio`

```csharp
long bytes = 0;
foreach (var transcript in TranscriptFiles.Enumerate(root, skipInaccessible: true).Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime).ToList())
{
    // The audio first: every transcript ever kept is looked at each time, and few of them still have any.
    var files = MeetingAudioExporter.FilesOf(transcript.FullName).Select(f => new FileInfo(f)).ToList();
    if (files.Count == 0 || !IsEarshotTranscript(transcript.FullName))
    {
        continue;
    }

    // The links first: a transcript that cannot be changed now (open in another program) keeps its audio until next time.
    if (!deleter.DryRun && !SafeFile.Try(() => TranscriptWriter.UnlinkAudioFiles(transcript.FullName)))
    {
        Log.Warning($"Retention: {transcript.Name} could not be changed; its audio stays for now.");
        continue;
    }

    foreach (var file in files) { /* deleter.Delete(file), add to deleted, sum the bytes */ }
}
```

Solo se ejecuta cuando las transcripciones se conservan. La antigüedad y la regla del marcador son las de
`OldTranscripts`; lo que cambia es lo que se va: los archivos `.mp3`/`.wav`, no la transcripción, ni sus capturas, su
resumen o sus detalles. Como ahora las transcripciones se acumulan para siempre, la pregunta barata ("¿tiene audio?")
va antes de leer el archivo en busca del marcador. Los enlaces al audio al principio de la transcripción se van
antes (`UnlinkAudioFiles`, que conserva la fecha del archivo, para que la transcripción no parezca reciente). Cuando no se
puede cambiar, porque otro programa la tiene abierta, su audio espera a la siguiente ejecución.

### `DeleteOldTaskLists`

```csharp
private static long DeleteOldTaskLists(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var path in TaskDetection.TaskStore.All(root))
    {
        var file = new FileInfo(path);
        if (!file.Exists || TaskDetection.TaskStore.Load(path) is not { } list || list.State != TaskDetection.TaskFileState.Done)
        {
            continue;
        }

        var started = list.StartedAt != default ? list.StartedAt : new DateTimeOffset(file.LastWriteTimeUtc);
        if (started >= cutoff)
        {
            continue;
        }

        var size = file.Length;
        if (deleter.Delete(file))
        {
            deleted.Add(path);
            bytes += size;
        }
    }

    return bytes;
}
```

- `TaskStore.All(root)` lista todo `*.tasks.json` bajo la carpeta de transcripciones, los más nuevos primero.
  Enumera con `IgnoreInaccessible = true`, así que una carpeta que no se puede leer (`System Volume Information`
  cuando la carpeta de transcripciones es la raíz de una unidad) se salta en lugar de lanzar una excepción. Una
  carpeta que no existe da una lista vacía.
- Solo se toca un archivo que `TaskStore.Load` puede leer como lista de tareas; cualquier otro con ese sufijo se
  deja en paz.
- Solo una reunión que **terminó** (`State == Done`, el archivo ya movido junto a su transcripción): una reunión
  que aún se graba o se transcribe conserva su lista.
- La edad es el **inicio** de la reunión (`StartedAt`), o la fecha de última escritura del archivo si no lo tiene.
- Solo se va la lista de tareas: la transcripción se queda (prueba
  `Task_lists_go_after_their_own_days_even_when_the_transcripts_stay`).

### `DeleteScreenshots`

```csharp
private static long DeleteScreenshots(string transcriptPath, Deleter deleter)
{
    var directory = TranscriptWriter.ImagesDirectory(transcriptPath);
    if (!Directory.Exists(directory))
    {
        return 0;
    }

    var bytes = deleter.DeleteAll(new DirectoryInfo(directory).EnumerateFiles("*.png").Where(f => ScreenshotName().IsMatch(f.Name)).ToList());
    if (!deleter.DryRun && !Directory.EnumerateFileSystemEntries(directory).Any())
    {
        SafeFile.Try(() => Directory.Delete(directory));
    }

    return bytes;
}

[GeneratedRegex(@"^\d{2,}-\d{2}-\d{2}(-\d+)?\.png$", RegexOptions.IgnoreCase)]
private static partial Regex ScreenshotName();
```

Solo se borran los archivos con nombre de captura de pantalla de Earshot: `00-12-34.png`, o `00-12-34-2.png` cuando se
tomaron dos en el mismo segundo (`FileNameTemplate.MakeUnique`). Un `diagram.png` que el usuario dejó en la carpeta se
conserva, y entonces la carpeta también se conserva (no está vacía). Prueba:
`What_belongs_to_an_old_transcript_goes_with_it_and_a_dry_run_counts_the_same`.

### `DeleteOldRecordings`

```csharp
private static long DeleteOldRecordings(string audioDir, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var session in new SessionStore(audioDir).All())
    {
        // Failed meetings have no transcript yet: their audio is all there is, so it waits for a retry
        // ("earshot retry") or an explicit discard ("earshot retry --discard").
        if (session.Status != SessionStatus.Done || (session.EndedAt ?? session.StartedAt) >= cutoff)
        {
            continue;
        }

        var size = DirectorySize(session.Directory);
        if (deleter.DeleteDirectory(session.Directory))
        {
            deleted.Add(session.Directory);
            bytes += size;
        }
    }

    return bytes;
}
```

- **Solo** se borran las sesiones **`Done`**. `Recording`, `Pending`, `Transcribing` y `Failed` se conservan siempre,
  sea cual sea su antigüedad (prueba `Deletes_old_finished_recordings_but_never_pending_or_failed_ones`).
- La antigüedad de una grabación es su **final** (`EndedAt`), o su inicio cuando no se conoce el final.
- `SessionStore.All()` solo devuelve carpetas con un `session.json` válido: una carpeta que Earshot no reconoce
  en la carpeta de grabaciones nunca se toca.
- Se va la carpeta de sesión entera: `me.wav`, `others.wav`, `session.json`, las cachés (`*.chunks.json`,
  `*.diarization.json`) y las huellas de voz.

### El `Deleter` (clase anidada privada): un único lugar para el dry run

```csharp
private sealed class Deleter(bool dryRun)
{
    public bool DryRun { get; } = dryRun;

    public bool Delete(FileInfo file) => DryRun || SafeFile.Try(file.Delete);

    public bool DeleteDirectory(string directory) => DryRun || SafeFile.Try(() => Directory.Delete(directory, recursive: true));

    public long DeleteAll(IEnumerable<FileInfo> files) { /* sums the sizes of the files it deleted */ }

    public long DeleteIfExists(string path) { /* "1400-teams.summary.md", "1400-teams.details.json" */ }
}
```

`DryRun || ...` hace cortocircuito: en un dry run no se llama a nada y cada borrado "tiene éxito". Así **el mismo
camino de código** cuenta archivos y bytes en los dos modos, y la prueba comprueba que un dry run informa exactamente de lo que la
ejecución real borra después (`Assert.Equal(... dry ..., ... real ...)`). Antes del commit `d3a1c32`, cada helper
(`DeleteScreenshots`, `DeleteAudioFiles`, `DeleteSummary`, `DeleteDetails`...) recibía un `bool dryRun` y
repetía su propio `dryRun || SafeFile.Try(...)`; el `Deleter` mantiene esa decisión en un único lugar, para que un nuevo tipo
de archivo acompañante no pueda olvidarla.

`SafeFile.Try` convierte `IOException` y `UnauthorizedAccessException` en `false`: un archivo en uso (un MP3
que se está reproduciendo, una transcripción abierta en un editor que la bloquea) se omite esta hora y se vuelve a intentar la siguiente.

### `RemoveEmptyDirectories` y `DirectorySize`

`RemoveEmptyDirectories(root)` recorre todas las subcarpetas de la carpeta de transcripciones, de la más profunda a la menos profunda, y borra
las que no tienen entradas. `DirectorySize` suma todos los archivos de una carpeta de sesión.

## Cuándo se ejecuta (calendario)

```csharp
private static async Task RetentionLoopAsync(EarshotOptions options, CancellationToken cancellationToken)
{
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (options.Retention.Days > 0 || options.TaskDetection.KeepDays > 0)
                {
                    await Task.Run(() => RetentionService.Run(options, DateTimeOffset.Now), cancellationToken);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Retention cleanup failed: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromHours(1), cancellationToken);
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

En [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs): **al arrancar, y después cada hora**,
en un thread del thread pool (`Task.Run`, para que una carpeta grande nunca retrase los otros bucles del grabador). `options` es
el objeto vivo y recargable, así que un nuevo `Retention.Days` o `TaskDetection.KeepDays` se aplica desde la siguiente ejecución horaria. Un fallo de E/S es una
advertencia, y el bucle continúa. La app y `earshot cleanup` no necesitan que el grabador esté en marcha.

`earshot cleanup` ([`CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs)):

| Opción | Efecto |
|---|---|
| `--dry-run` | Lista líneas "would delete" y el total, no borra nada. |
| `--days N` | Sustituye `Retention.Days` solo en esta ejecución (debe ser al menos 1; el archivo no cambia). `TaskDetection.KeepDays` no se sustituye. |

Imprime cada ruta (transcripciones, audio de las transcripciones conservadas, grabaciones y luego listas de tareas) y un resumen en MB
(`Bytes / (1024 × 1024)`); el resumen nombra solo los tipos que están activados. Con `Days = 0` (y sin `--days`)
**y** `TaskDetection.KeepDays = 0` dice que la retención está desactivada y termina.

> 🧪 **Pruébalo.** Mira qué borraría la retención, sin borrar nada:
> ```powershell
> earshot cleanup --dry-run
> earshot cleanup --dry-run --days 7
> ```
> Los dos son de solo lectura. (Sin `--dry-run` borra de verdad, así que mantén el flag.)

## Lo que nunca se borra (resumen)

| Se conserva | Por qué |
|---|---|
| Archivos de la carpeta de transcripciones sin el marcador de Earshot | No son de Earshot. |
| Archivos `.summary.md` por sí solos (su transcripción es reciente, o se borró a mano) | Nunca son una transcripción; solo se borran junto con una. |
| Archivos ocultos y de sistema, carpetas ilegibles | La enumeración los omite. |
| PNG sin nombre de marca de tiempo, y su carpeta | Son archivos propios del usuario. |
| Grabaciones `Recording`, `Pending`, `Transcribing` | Todavía no se han transcrito. |
| Grabaciones `Failed` | Su audio es todo lo que hay: reintentar o `earshot retry --discard`. |
| Cualquier cosa bloqueada o protegida | `SafeFile.Try`: se reintenta a la hora siguiente. |
| La lista de tareas de una reunión que aún no terminó (`State` distinto de `Done`) | El grabador y la app todavía escriben en ella. |
| Las transcripciones, cuando `DeleteTranscripts = false` (una instalación nueva) | Solo se va su audio, con `DeleteTranscriptAudio`, y los enlaces a él. |
| Todo, cuando `Days = 0` y `TaskDetection.KeepDays = 0` | "Conservar para siempre". |

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| El usuario edita una transcripción antigua | Su hora de última escritura ahora es reciente: se conserva otros `Days` días (la grabación, cuya antigüedad se mide por su hora de fin, puede irse igualmente). |
| Una transcripción está abierta y bloqueada | Se omite, con todos sus acompañantes, y se reintenta a la hora siguiente. |
| `recordings export` añade enlaces de audio a una transcripción antigua | Igual que una edición: la antigüedad de la transcripción vuelve a empezar. |
| `Audio.KeepAudio = false` | Las carpetas de sesión se borran justo después de la transcripción; a la retención le queda poco que hacer ahí. |
| Una reunión falló hace 40 días | Su grabación sigue ahí; el icono junto al reloj sigue ofreciendo reintentarla. |
| La configuración cambia `Days` a 0 con el grabador en marcha | La siguiente ejecución horaria borra solo listas de tareas antiguas, o nada si `TaskDetection.KeepDays` también es 0 (el bucle comprueba ambos cada vez). |
| `DeleteTranscripts = false` y `DeleteTranscriptAudio = false` | Las transcripciones y los MP3 junto a ellas se quedan; solo se van las grabaciones antiguas. |
| `Days = 0` y `TaskDetection.KeepDays = 30` | Las transcripciones se conservan para siempre; sus `.tasks.json` se van a los 30 días. |
| La carpeta de transcripciones es la raíz de una unidad (`System Volume Information` no se puede leer) | `TaskStore.All` salta la carpeta (`IgnoreInaccessible`); cualquier otra `IOException` o `UnauthorizedAccessException` al recorrer las listas de tareas es una advertencia, y el resto de la limpieza se ejecuta igual. |
| La carpeta de transcripciones no existe | No hay nada que hacer (comprobación `Directory.Exists`). |
| Un dry run | Las mismas listas y el mismo recuento de bytes que la ejecución real; no se eliminan carpetas, los logs no se podan. |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Validación | Recarga |
|---|---|---|---|
| `Retention.Days` | `30` | 0 (conservar para siempre) a 3650 | En vivo (siguiente ejecución horaria). |
| `Retention.DeleteTranscripts` | `true` | — | En vivo. |
| `Retention.DeleteTranscriptAudio` | `false` | — | En vivo. Solo importa con `DeleteTranscripts` desactivado. |
| `Retention.DeleteAudio` | `true` | — | En vivo. |
| `TaskDetection.KeepDays` | `30` | 0 (mientras exista la transcripción) a 3650 | En vivo (siguiente ejecución horaria). |
| `Output.TranscriptsDir`, `Output.AudioDir` | consulta [Core: configuración](core-configuration.md) | — | Carpetas donde se busca (los cambios de `AudioDir` necesitan de todos modos reiniciar el grabador). |

Estos son los valores por defecto de un archivo que no tiene las claves. Una instalación nueva se guarda con
`DeleteTranscripts = false` y `DeleteTranscriptAudio = true`
([`EarshotOptions.ForNewInstall`](core-configuration.md#earshotoptions-y-las-clases-de-opciones)).

30 días por defecto desde el commit `8c72795` (antes eran 7): "the transcripts, screenshots and recordings stay 30
days". Prueba: `Audio_and_transcripts_are_kept_for_30_days_by_default`.

## Pruebas

[`RetentionTests.cs`](../../../../tests/Earshot.Tests/Retention/RetentionTests.cs) (`Now` fijo, carpetas temporales,
`File.SetLastWriteTimeUtc` para envejecer archivos):

| Prueba | Qué demuestra |
|---|---|
| `Deletes_old_transcripts_and_keeps_recent_ones` | Las transcripciones antiguas en Markdown y en texto se van, una reciente se queda, la carpeta de fecha vacía se elimina. |
| `Never_touches_files_that_earshot_did_not_write` | Un `my-notes.md` de hace un año se queda. |
| `Notes_that_only_mention_the_marker_are_not_transcripts` | El marcador en el cuerpo del texto, debajo de un front matter propio del usuario, o al final de un archivo de texto que no empieza como una transcripción: todo se conserva. |
| `Deletes_old_finished_recordings_but_never_pending_or_failed_ones` | Solo se va la sesión `Done` antigua; `Failed` y `Pending` (de 30 días) y una `Done` reciente se quedan. |
| `What_belongs_to_an_old_transcript_goes_with_it_and_a_dry_run_counts_the_same` | Las capturas de pantalla (incl. `-2`), el MP3, `.me.wav`, el resumen, los detalles y la sesión se van; `diagram.png` y su carpeta se quedan; el dry run es igual a la ejecución real, bytes incluidos. |
| `Dry_run_reports_without_deleting` | El archivo aparece en la lista y sigue ahí. |
| `Zero_days_keeps_everything_and_switches_can_disable_each_kind` | `Days = 0`, y `DeleteTranscripts = false`. |
| `The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself` | Un resumen con un marcador copiado no es una transcripción; se va con su transcripción antigua; uno reciente se queda. |
| `Task_lists_go_after_their_own_days_even_when_the_transcripts_stay` | Con `Days = 0` y `KeepDays = 30`: la lista de 40 días se va (el dry run lista la misma), su transcripción se queda; una lista reciente y una `Live` de 60 días se quedan; `KeepDays = 0` no borra nada; el valor por defecto es 30. |
| `A_new_install_keeps_the_texts_and_deletes_only_old_audio` | Con `ForNewInstall()`: el MP3 antiguo se va, su transcripción se queda, igual que un MP3 reciente y un MP3 junto a una nota que no es de Earshot; el dry run es igual a la ejecución real. |
| `A_kept_transcript_no_longer_links_the_audio_that_was_deleted` | En Markdown y en texto: borrado el MP3, la transcripción es exactamente la de una reunión que nunca tuvo uno, con la fecha que tenía; la que está abierta en otro programa conserva su MP3. |
| `A_configuration_of_an_older_version_keeps_meaning_what_it_meant` | Un archivo sin `DeleteTranscriptAudio`: si conserva las transcripciones, sus MP3 no se borran; si está vacío (`{}`), las transcripciones se siguen borrando. |
| `Audio_and_transcripts_are_kept_for_30_days_by_default` | Los valores por defecto de la clase de opciones. |

También: `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` y
`TranscriptFilesTests.Only_the_retention_skips_hidden_files`.

## Autoevaluación

1. Una sesión `Failed` de hace 60 días está en la carpeta de grabaciones con `Retention.Days = 30`. ¿Se borra?
   <details><summary>Respuesta</summary>No. Solo se borran las sesiones <code>Done</code>. Una fallida espera a
   <code>earshot retry</code> o a <code>earshot retry --discard</code>.</details>

2. ¿Por qué la retención no busca simplemente el texto `generator: Earshot` en cualquier parte de un archivo `.md`?
   <details><summary>Respuesta</summary>Una nota del usuario puede mencionarlo (documentación, una cabecera copiada). La retención
   usa la regla de la lista de reuniones: el marcador debe estar dentro de un front matter que empieza en la línea 1 (o en la cabecera y el pie
   de la transcripción de texto), y los resúmenes quedan excluidos.</details>

3. ¿Cómo garantiza el dry run que informa exactamente de lo que borraría una ejecución real?
   <details><summary>Respuesta</summary>Las dos ejecutan el mismo código; solo cambia el <code>Deleter</code>:
   <code>DryRun || SafeFile.Try(...)</code> devuelve true sin borrar. Los tamaños se leen de la misma forma en
   las dos.</details>

4. Una transcripción está bloqueada por un editor. ¿Qué pasa con su MP3 y su resumen?
   <details><summary>Respuesta</summary>Se conservan: los acompañantes solo se borran cuando la propia transcripción se
   borró. Todo se vuelve a intentar una hora después.</details>

5. ¿Qué fecha decide la antigüedad de una transcripción, y cuál la de una grabación?
   <details><summary>Respuesta</summary>Una transcripción: la hora de última escritura de su archivo. Una grabación: el
   <code>EndedAt</code> de la sesión (o <code>StartedAt</code>).</details>

6. ¿Cuándo ejecuta el grabador la retención?
   <details><summary>Respuesta</summary>Al arrancar y después cada hora, en un thread del thread pool, mientras
   <code>Retention.Days &gt; 0</code> o <code>TaskDetection.KeepDays &gt; 0</code>.</details>
