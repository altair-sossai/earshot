# Soporte y resolución de problemas

[← Instalador](03-installer.md) · [Inicio](../README.md) · Siguiente: [Modelo de amenazas →](../06-security-and-privacy/01-threat-model.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Desde cero:** [Variables de entorno](../08-concepts/environment-variables.md),
> [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md) (la cola de transcripción) y
> [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md) (cómo se escribe `status.json`).

Esta página es para la persona que tiene que responder "no funciona" sobre Earshot: dónde está la evidencia, qué lee
realmente cada comando de diagnóstico, cómo se reintentan las transcripciones que fallaron, qué significa en el código
cada fila de la tabla de resolución de problemas del README, y cómo reunir información **sin filtrar una reunión**.

| Pieza | Papel |
|---|---|
| [`Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs) | El que escribe el archivo de log |
| [`Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `status.json`: lo que está haciendo el grabador en segundo plano, cada segundo |
| [`Commands/StatusCommand.cs`](../../../../src/Earshot.Cli/Commands/StatusCommand.cs) | `earshot status` |
| [`Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry [--discard]` |
| [`Commands/GpuCommands.cs`](../../../../src/Earshot.Cli/Commands/GpuCommands.cs), [`DevicesCommand.cs`](../../../../src/Earshot.Cli/Commands/DevicesCommand.cs) | `earshot gpu`, `earshot devices` |
| [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs), [`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | Intentos, fallos, reintentos automáticos |
| [`Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Globo "Transcription failed", menú *Retry failed transcriptions* |
| [`TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs), [`Commands/TasksCommands.cs`](../../../../src/Earshot.Cli/Commands/TasksCommands.cs) | Las líneas de log y el estado de la detección de tareas; `earshot tasks replay` |
| `CONTRIBUTING.md`, `SECURITY.md`, `.github/ISSUE_TEMPLATE/bug_report.md` | Qué se pide a los usuarios que envíen, y qué no deben enviar nunca |

---

## Para qué sirve

Earshot se ejecuta sin supervisión, en segundo plano, durante semanas. Cuando algo sale mal (una reunión que no se
grabó, una transcripción que falla, una GPU lenta) nadie está mirando. Por eso el código deja tres tipos de evidencia:

1. **Un archivo de log diario** con eventos operativos (nunca lo que se dijo).
2. **Un archivo de estado** que se reescribe cada segundo mientras el grabador está en ejecución, y que leen el icono
   junto al reloj, el panel y la aplicación.
3. **Las carpetas de sesión** de las reuniones que todavía no se transcribieron, cada una con un `session.json` que
   guarda su estado, sus intentos y el último error.

Y le da al usuario comandos que leen esa evidencia (`earshot status`, `earshot gpu`, `earshot devices`), además de uno
que actúa sobre ella (`earshot retry`).

```mermaid
flowchart LR
    ENG["Grabador en segundo plano<br/>(earshot run)"] -->|"Log.Info/Warning/Error"| LOG[("logs\earshot-yyyyMMdd.log")]
    ENG -->|"cada segundo"| ST[("status.json")]
    ENG -->|"por reunión"| SJ[("recordings\...\session.json")]
    ST --> TRAY["icono junto al reloj / panel / aplicación"]
    SJ --> STATUS["earshot status"]
    SJ --> RETRY["earshot retry"]
    LOG --> GPU["earshot gpu (Last used)"]
    LOG --> HUMAN["una persona leyendo el log"]
```

---

## Dónde están las cosas

Según [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) (ver
[Configuración](../03-modules/core-configuration.md)):

| Qué | Por defecto | Con `EARSHOT_HOME=X` |
|---|---|---|
| Ajustes `config.json` | `%APPDATA%\Earshot` | `X` |
| Logs | `%LOCALAPPDATA%\Earshot\logs` | `X\logs` |
| `status.json`, `voices.json`, `app.json`, locks | `%LOCALAPPDATA%\Earshot` | `X` |
| Grabaciones (carpetas de sesión) | `%LOCALAPPDATA%\Earshot\recordings` (o `Output.AudioDir`) | `X\recordings` |
| Modelos | `%LOCALAPPDATA%\Earshot\models` (o `Model.Directory`) | `X\models` |
| Transcripciones | `Documents\Earshot\Transcripts` (o `Output.TranscriptsDir`) | `X\transcripts` |
| Detección de tareas, durante una reunión | `tasks.json` y `live.md` en la carpeta de grabación de la reunión | lo mismo, en `X\recordings` |
| Detección de tareas, después | `<nombre de la transcripción>.tasks.json` junto a la transcripción | lo mismo, en `X\transcripts` |
| Página que pide un globo de tarea | `open-page.txt` en `%LOCALAPPDATA%\Earshot` (se lee una vez, se ignora pasado un minuto) | `X` |

`earshot config path` imprime el archivo de ajustes; `earshot status` imprime la carpeta de transcripciones.

---

## El log

```csharp
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>
/// Minimal file logger. By design it only receives operational metadata:
/// never write transcript text or audio content here.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static string? _directory;

    public static event Action<LogEntry>? Written;

    /// <summary>Info by default; set EARSHOT_LOG_LEVEL=Debug to troubleshoot (e.g. why a GPU runtime was skipped).</summary>
    public static LogLevel MinimumLevel { get; set; } =
        Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;
```

- Cuatro niveles, ordenados. Todo lo que está por debajo de `MinimumLevel` se descarta.
- **`EARSHOT_LOG_LEVEL`** (`debug`, `Debug`... sin distinguir mayúsculas de minúsculas) se lee **una sola vez**, la
  primera vez que se usa la clase. Cambiarla requiere reiniciar el proceso. Un valor inválido significa `Info`.
- `Written` es un evento que se dispara para cada entrada que pasó el filtro de nivel; el grabador en segundo plano se
  suscribe a él para mostrar los eventos recientes (abajo).

```csharp
    public static void Error(string message, Exception? exception = null) =>
        Write(LogLevel.Error, exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");

    /// <summary>Writes the full exception (with stack trace) to the log file only, for troubleshooting.</summary>
    public static void Exception(string message, Exception exception) =>
        Write(LogLevel.Debug, $"{message}{Environment.NewLine}{exception}", force: true);
```

- `Error` con una excepción agrega solo el **tipo y el mensaje** (una línea).
- `Exception` escribe el **stack trace completo**, en nivel Debug pero **forzado**: se escribe aunque el nivel sea
  Info, y **no** se dispara a través de `Written`, así que los stack traces nunca llegan a `status.json` ni a la
  interfaz. Se usa para un error no manejado del CLI ([`Program.cs`](../../../../src/Earshot.Cli/Program.cs):
  "Unhandled error details:") y para los fallos al exportar audio (`MeetingAudioExporter`).

```csharp
    private static void Write(LogLevel level, string message, bool force)
    {
        if (level < MinimumLevel && !force)
        {
            return;
        }

        var entry = new LogEntry(DateTimeOffset.Now, level, message);
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
                File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
            }
        }
        catch (IOException)
        {
            // Logging must never break recording.
        }
        catch (UnauthorizedAccessException)
        {
        }
        // ...
    }
```

- **Un archivo por día**, con el nombre según la fecha local: `earshot-20261205.log`.
- **Una línea por entrada** (excepto los stack traces forzados): hora local con milisegundos, el nivel en mayúsculas,
  el mensaje. Ejemplo *(valores ilustrativos, formato real)*:

```text
2026-12-05 09:30:12.415 [INFO] Microphone in use by 'ms-teams'. Starting session.
2026-12-05 10:02:47.008 [INFO] Session 20261205-093012: transcript written (84 paragraphs, 2 screenshot(s)).
```

  (Los dos textos de mensaje vienen de [`EngineEvents`](../../../../src/Earshot.Core/Pipeline/EngineEvents.cs).)
- `InvariantCulture`: el mismo formato en Windows de cualquier idioma.
- `lock (Gate)`: los hilos de un mismo proceso no mezclan sus líneas. Varios procesos de Earshot (el grabador, un
  comando del CLI, la aplicación) agregan al mismo archivo; `File.AppendAllText` abre, agrega y cierra cada vez, así
  que se turnan. Si otro tiene el archivo bloqueado por un instante, la `IOException` se traga y esa línea se pierde:
  **"Logging must never break recording."**
- La carpeta se crea cuando hace falta.

**Limpieza.** `Log.Prune(keepDays = 14)` borra los archivos `earshot-*.log` que no se escribieron en 14 días. Se
ejecuta en cada arranque de `earshot.exe` ([`Program.cs`](../../../../src/Earshot.Cli/Program.cs), línea 15), y el
servicio de retención también lo llama con `Retention.Days` cuando la retención está activada.

### Lo que contiene el log, y lo que no

La regla está en el comentario de la clase y en el README ("Logs ... contain operational metadata only, never what
was said"). En la práctica, una línea del log puede contener:

- la **aplicación** que usó el micrófono (`ms-teams`, `chrome`...), ids de sesión (fecha y hora), duraciones,
  cantidades, nombres de modelos, runtimes y nombres de GPU;
- **nombres de archivo de transcripciones**, que por defecto incluyen el título de la reunión cuando la aplicación
  muestra uno (la plantilla de nombre de archivo por defecto es `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}`);
- **rutas de carpetas**, que incluyen el nombre de usuario de Windows;
- **mensajes de excepción** (una línea cada uno);
- cuando los [detalles de las reuniones](../03-modules/core-details.md) están activados, la línea `Details of <file>
  written in <s>s: <subject> · <tags>`, donde el asunto y las etiquetas se generan **a partir de la transcripción**;
- cuando la [detección de tareas](../03-modules/core-task-detection.md) está activada, solo ids, horas, recuentos y
  el modelo: una tarea encontrada se registra como `Task <id> found in <session> at 12:34 (40s after it was said,
  high confidence).`, nunca con su título (el código dice por qué: "the title comes from what was said, and the log
  never holds that"). En cambio, los archivos de tareas (`tasks.json`, `<nombre>.tasks.json`) y `live.md` **sí**
  contienen lo que se dijo.

Conviene conocer los dos últimos puntos antes de pedirle a alguien que comparta un log; ver
[Reunir información de forma segura](#reunir-información-de-forma-segura).

### Nivel Debug: qué agrega

El contenido Debug más útil viene del propio whisper.cpp.
[`WhisperTranscriber`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs) reenvía el log propio de la
biblioteca nativa:

```csharp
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
```

Los errores y advertencias nativos siempre llegan al log (como Warning); el resto (qué DLL se probó, qué GPU se
encontró, detalles de la carga del modelo) solo en Debug. Por eso el README dice: "Set `EARSHOT_LOG_LEVEL=Debug` to
log why a runtime was skipped."

> ⚠️ **Cuidado.** El grabador en segundo plano iniciado al iniciar sesión (clave Run) o desde el instalador **no** ve
> una `$env:EARSHOT_LOG_LEVEL` definida en una terminal. O lo ejecutas desde esa terminal
> (`earshot run --foreground`), o defines la variable para el usuario (*Sistema → Variables de entorno*, o
> `[Environment]::SetEnvironmentVariable('EARSHOT_LOG_LEVEL', 'Debug', 'User')`) y reinicias Earshot. Quítala
> después: los logs en Debug crecen rápido.

---

## El archivo de estado

[`StatusFile`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) es la forma en que los procesos separados (menú
del icono junto al reloj, panel, aplicación) ven lo que está haciendo el grabador:

```csharp
/// <summary>
/// What the background process is doing, published every second so that separate processes
/// (the dashboard window, the tray menu) can show it. Contains metadata only, never transcript text.
/// </summary>
public sealed record StatusSnapshot(
    string Version,
    int ProcessId,
    DateTimeOffset UpdatedAt,
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    double RecordingSeconds,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    string Model,
    string Language,
    string TranscriptsDir,
    IReadOnlyList<StatusEvent> Events,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null,
    TaskDetection.TaskDetectionStatus? Tasks = null,
    IReadOnlyDictionary<string, string>? AppNames = null,
    string? AvailableUpdate = null)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);
    // ...
}
```

- Ruta: `status.json` en la carpeta de datos locales. Se escribe con `SafeFile.WriteAllTextAtomic` (archivo temporal +
  renombrado), así un lector nunca ve medio archivo.
- **`StaleAfter` = 5 s.** Un snapshot más viejo que eso significa que el grabador ya no está (se cayó o se detuvo sin
  borrar el archivo): los lectores lo tratan como "no está en ejecución".
- `Events`: las **últimas 8 entradas del log** del proceso del grabador (`RunCommand.EventLines = 8`, alimentado por
  `Log.Written`). Los stack traces forzados quedan excluidos (ver arriba).
- `LastError` y `Failed`: lo que usa el icono junto al reloj para sus notificaciones.
- `AvailableUpdate`: la versión más nueva encontrada, cuando el usuario tiene que pedirla (`Updates.AutoInstall` desactivado); si no, null.
- `Tasks`: null mientras la detección de tareas está desactivada. Si no, `State` (`setup`, `ready`, `listening`,
  `paused`, `error`, `finishing`), `Count`, `New`, `Revision`, las rutas del archivo de tareas y de `live.md`,
  `Model`, `Problem` (por qué no puede funcionar, o el error de la última verificación) y `Paused`. Solo recuentos y
  rutas, nunca lo que se dijo.
- `Read` devuelve `null` ante cualquier error de E/S o de JSON: "Earshot no está en ejecución" es la interpretación
  segura.

> 🧪 **Pruébalo.** Mientras Earshot está en ejecución, `Get-Content "$env:LOCALAPPDATA\Earshot\status.json" | ConvertFrom-Json |
> Select-Object Version, State, CurrentApp, QueueLength, LastError` muestra el estado en vivo (solo lectura). Cambia
> cada segundo.

---

## `earshot status`

```csharp
public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
{
    var configStore = new ConfigStore();
    var options = configStore.Load();
    ShowOverview(configStore, options);
    ShowPendingSessions(options);
    ShowRecentTranscripts(options);
    return 0;
}
```

Tres partes, todas a partir de archivos (**no** le pregunta nada al grabador en ejecución):

1. **Panel general:** `Version`, `Config` (la ruta, o "(defaults, not saved yet)"), `Mode`, `Language`, `Model` (con
   "(downloaded)" o "(missing)", comprobado en el disco), `Transcripts`, `Start with Windows` (la clave Run),
   `Speakers` ("Me / Others", o "told apart" más una advertencia cuando los modelos de diarización no están
   descargados), `Retention` ("keep forever", "delete audio after 30 day(s), keep transcripts" o "delete after 30
   day(s)").
2. **"Sessions not transcribed yet"**: todas las carpetas de sesión cuyo estado en `session.json` no es `Done`
   (Recording, Pending, Transcribing o Failed), con su duración y el último **mensaje de error**. Cuando una está en
   Failed: "Failed meetings keep their audio: 'earshot retry' transcribes them again ('--discard' deletes them)."
3. **"Recent transcripts"**: los 5 archivos más nuevos de la carpeta de transcripciones.

La línea de la versión es la razón por la que CONTRIBUTING y la plantilla de bug piden "`earshot status`".

---

## Transcripciones fallidas y reintentos

Una transcripción puede fallar: la GPU se queda sin memoria, el disco está lleno, un archivo de modelo está corrupto,
la biblioteca nativa hace caer el proceso. Earshot nunca borra el audio de una reunión que no tiene transcripción.

```mermaid
stateDiagram-v2
    [*] --> Recording
    Recording --> Pending: terminó la reunión
    Pending --> Transcribing: la cola la toma (Attempts++)
    Transcribing --> Done: transcripción escrita
    Transcribing --> Pending: excepción, Attempts < 3 (reintento en 30 s)
    Transcribing --> Failed: excepción, Attempts ≥ 3
    Transcribing --> Pending: apagado (Attempts--)
    Transcribing --> Failed: encontrada en "Transcribing" al arrancar con Attempts ≥ 3 (bucle de caídas)
    Failed --> Pending: earshot retry / icono junto al reloj / aplicación (Attempts = 0)
    Failed --> [*]: earshot retry --discard (carpeta borrada)
    Done --> [*]
```

**Contar los intentos** ([`SessionTranscriber.TranscribeAsync`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs)):

```csharp
session.Status = SessionStatus.Transcribing;
session.Attempts++;
session.Error = null;
store.Save(session);
// ...
catch (OperationCanceledException)
{
    // Interrupted (shutdown): leave it pending so it resumes next time.
    session.Status = SessionStatus.Pending;
    session.Attempts--;
    store.Save(session);
    throw;
}
catch (Exception ex)
{
    session.Error = ex.Message;
    session.Status = session.Attempts >= SessionStore.MaxAttempts ? SessionStatus.Failed : SessionStatus.Pending;
    store.Save(session);
    Log.Error($"Session {session.Id}: transcription failed (attempt {session.Attempts}).", ex);
    throw;
}
```

- `Attempts` se incrementa y se **guarda antes** de que empiece el trabajo. Si el proceso muere a la mitad (una caída
  nativa no se puede capturar), el archivo sigue diciendo `Transcribing` con el intento contado.
- Un apagado no es un fallo: el intento se devuelve.
- Una excepción: se guarda el mensaje y, después de `MaxAttempts` = **3**, la sesión se marca como `Failed`.

**Reintentar más tarde** ([`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs)):
`RecordFailure` define el texto de estado. Si quedan intentos: "Transcription failed for ... (attempt N, trying again
shortly)" y la sesión vuelve a la cola después de `RetryDelay` = **30 s**. Sin intentos: "Could not transcribe the
meeting of ... after 3 attempts: ... Its audio is kept: retry from the tray menu or with 'earshot retry'."

**Protección contra bucles de caídas** (`RecoverUnfinished`, en cada arranque del grabador):

```csharp
if (session.Status == SessionStatus.Transcribing && session.Attempts >= SessionStore.MaxAttempts)
{
    // Earshot died while transcribing it, every time: stop retrying at each start (a crash loop),
    // keep the audio, and let the user retry it.
    session.Status = SessionStatus.Failed;
    session.Error ??= "Earshot stopped while transcribing this meeting.";
    _store.Save(session);
    Log.Warning($"Session {session.Id} was interrupted during transcription {session.Attempts} times: marked as failed.");
    continue;
}
```

Sin esto, una reunión que hace caer a whisper.cpp haría caer a Earshot en cada inicio de sesión, para siempre.

**Lo que ve el usuario:** el globo del icono junto al reloj "Transcription failed" ("... Its audio is kept:
right-click this icon and choose Retry."), el elemento de menú *Retry failed transcriptions (N)*, el botón Reintentar
de la página Inicio de la aplicación y `earshot status`. **La retención nunca borra una sesión fallida** (su audio "is
all there is"; ver [Retención](../03-modules/core-retention.md)).

**`earshot retry`** ([`RetryCommand`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs)):

```mermaid
flowchart TD
    A["earshot retry"] --> B{"¿sesiones fallidas?"}
    B -->|ninguna| OK["No failed transcriptions."]
    B -->|sí| L["las lista (hora, aplicación, duración, error)"]
    L --> D{"¿--discard?"}
    D -->|sí| DEL["borra sus carpetas"]
    D -->|no| R{"¿grabador en ejecución?"}
    R -->|sí| SIG["EngineControl.RequestRetry()<br/>el grabador las vuelve a encolar (Attempts = 0)"]
    R -->|no| LOCK{"TryAcquire del lock"}
    LOCK -->|no| W["Earshot is starting; try again"]
    LOCK -->|sí| T["asegura los modelos, transcribe cada una aquí<br/>con una barra de progreso"]
```

Cuando el grabador está en ejecución, la transcripción tiene que ocurrir **ahí** (un solo modelo en memoria a la vez),
así que el comando solo le avisa (un evento con nombre; ver
[Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md)). Si no, toma el mismo lock que tomaría el
grabador y hace el trabajo él mismo.

---

## La tabla de resolución de problemas del README, vista desde el código

| Fila del README | Qué está pasando en el código | Dónde |
|---|---|---|
| **Notificación "Transcription failed"** → corregir la causa en `earshot status`, luego *Retry* o `earshot retry` | Se usaron los 3 intentos; la sesión está en `Failed` y su `Error` es el mensaje de la última excepción, que muestran `status` y `retry` | Arriba |
| **Un juego o un chat de voz inicia grabaciones** → `Trigger.IgnoredApps` (p. ej. `steam`), o `Trigger.OnlyApps` | La grabación empieza cuando **cualquier** aplicación tiene el micrófono. Los patrones se comparan con el nombre de la aplicación y su clave (ruta) por **inicio de palabra** (`MicActivityTracker.Matches`): `steam` coincide con `Steam\steamapps\game.exe` y `steamwebhelper.exe` pero no con `MSTeams`. Ignoradas por defecto: `earshot`, `handy`, `typeless`, `SpeechUXWiz`, `WindowsSoundRecorder`, `VoiceRecorder` (commit `e4925b2`: "Stop 'steam' from hiding Teams") | [Detección](../03-modules/core-detection.md) |
| **Cada línea aparece dos veces (Me y Others)** → mantener `Transcription.RemoveEcho = true` o usar auriculares | Sin auriculares, el micrófono oye los altavoces. `EchoFilter.Remove` descarta un segmento de *Me* que se superpone con un segmento de *Others* (±1.5 s) y comparte ≥ 60 % de sus palabras | [Transcripción](../03-modules/core-transcription.md) |
| **Palabras incorrectas en nombres y jerga** → `earshot vocabulary add`; definir el idioma | `Transcription.Vocabulary` se agrega al prompt de Whisper ("Whisper reads about 220 tokens of it"); `Language = auto` hace que Whisper adivine el idioma por su cuenta | [Transcripción](../03-modules/core-transcription.md) |
| **La transcripción es lenta** → `earshot gpu`, `earshot gpu install`, un modelo más pequeño, `EARSHOT_LOG_LEVEL=Debug` | `Model.Runtimes` (por defecto `Cuda`, `Vulkan`, `Cpu`) se prueba en orden; si falta el runtime de CUDA se pasa a Vulkan o a CPU. `earshot gpu` muestra el driver de NVIDIA, el runtime de CUDA, el orden, el ajuste de GPU y **Last used**, que se lee de la línea más reciente del log `Loaded model '...' on runtime ...` (`ModelLoadLog`) | [Transcripción](../03-modules/core-transcription.md), [Runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **No se graba nada** → `earshot devices`; revisar `IgnoredApps`; revisar los logs | `earshot devices` lista los micrófonos y altavoces (tipo, nombre, predeterminado, id) y sugiere `config set Audio.MicDevice <name>`. La línea del log "Microphone in use by '...'. Starting session." muestra si la detección se activó o no | [Audio](../03-modules/core-audio.md), [Detección](../03-modules/core-detection.md) |
| **Demasiadas / muy pocas personas** → `Transcription.Speakers`, `DiarizationThreshold`, `DiarizationWindowMinutes = 0` | `Speakers` = 0 significa automático. `DiarizationThreshold` (0.5) es el umbral del clustering: más alto = menos personas. La diarización se ejecuta en ventanas de 10 minutos unidas por la voz; 0 = toda la pista de una vez | [Diarización](../03-modules/core-diarization.md), [Clustering](../08-concepts/clustering.md) |

> ⚠️ **Cuidado.** Los comentarios XML de `IgnoredApps` y `OnlyApps` en `EarshotOptions` todavía dicen "substring
> match, case-insensitive". La regla real es la coincidencia por inicio de palabra (sin distinguir mayúsculas de
> minúsculas). Registrado en los hallazgos.

### Los comandos de diagnóstico de un vistazo

| Comando | Lee | ¿No cambia nada? |
|---|---|---|
| `earshot --version` | La versión informativa compilada | Sí |
| `earshot status` | Configuración, carpetas de sesión, carpeta de transcripciones, clave Run | Sí |
| `earshot gpu` (`gpu status`) | Presencia del driver de NVIDIA, carpeta del runtime de CUDA, configuración, los logs | Sí |
| `earshot devices` | Los dispositivos de audio de Windows | Sí |
| `earshot models list` | Catálogo de modelos y carpeta de modelos | Sí |
| `earshot startup status` | La clave Run | Sí |
| `earshot config show` / `config path` | Los ajustes | Sí |
| `earshot retry` | Las sesiones fallidas | **No**: transcribe o borra |
| `earshot cleanup --dry-run` | Lo que borraría la retención | Sí (sin `--dry-run` borra; desde `95406e0` una opción mal escrita detiene el comando) |
| `earshot tasks replay <meeting>` | Una reunión grabada, los ajustes | Sí para la reunión y los ajustes: solo escribe en una carpeta nueva (`%TEMP%\earshot-replay\...` o `--out`). Con un proveedor, el texto de la reunión **se envía** a él, como en una reunión real |

### Detección de tareas

La detección de tareas viene desactivada (`TaskDetection.Enabled`); todo lo que sigue supone que se activó en la app
(la página *Tareas con IA*). El primer lugar donde mirar es la línea en lo alto de la página Tareas de la app, armada
con las mismas comprobaciones que `status.json` → `Tasks`. Ver [Detección de tareas](../03-modules/core-task-detection.md)
para saber cómo funciona.

| Síntoma | Qué pasa en el código | Qué revisar |
|---|---|---|
| "Activada, pero no puede funcionar: falta la clave de API de ..." | `TaskModels.Problem` → `ApiDetails.Problem`: no hay clave del proveedor en el Administrador de credenciales. `Pace` devuelve null, así que las pasadas en vivo mantienen el ritmo de 2 minutos y no se verifica nada; `Tasks.State` es `setup` | Guardar la clave en la página *Resúmenes con IA*; `earshot details key --test` |
| "... el modelo de lenguaje de esta computadora no está descargado" | Proveedor `local` (o `summaries` que se resuelve en él) y `DetailsCatalog.Missing` no está vacío | `earshot details download`, o la página *Resúmenes con IA* |
| "... la transcripción está desactivada" | La detección necesita la transcripción en vivo: `Transcription.Enabled` es false | La página *Transcripción* |
| El atajo no hace nada | `GlobalHotkey` solo lo registra el grabador (`earshot run`) y solo mientras la detección está activada. Teclas no válidas: `The task shortcut is invalid (...)`. Ocupado: `The task shortcut <keys> is already used by another app...` y un globo "Shortcut unavailable". Ninguna reunión seguida: globo "Task not marked" | El log al arrancar (`Task shortcut: Shift+Win+K.` cuando funcionó); `TaskDetection.Hotkey` (las mismas teclas que `Screenshots.Hotkey` se rechazan mientras las capturas están activadas: "TaskDetection.Hotkey must differ from Screenshots.Hotkey (...)") |
| No se encuentra ninguna tarea | ¿Se siguió la reunión? Entonces las verificaciones corrieron; una verificación que falla se vuelve a intentar, y tras 3 fallos seguidos las verificaciones se pausan un minuto. Desactivar *Detectar tareas en esta reunión* en la página Tareas pausa la detección en esa reunión. `Sensitivity = strict` se queda solo con pedidos explícitos | Las líneas de log de abajo; `EARSHOT_LOG_LEVEL=Debug` para una línea por verificación; `earshot tasks replay <meeting> --sensitivity broad` sobre la misma grabación, que imprime cada tarea con el momento en que se encontró |
| Ningún globo de tareas | `TaskDetection.Notify` es `quiet` (solo el recuento al final) u `off`, o `Output.Notifications` es false, o no hay icono junto al reloj (el grabador corre en una consola) | Los ajustes; la página Tareas sigue mostrando las tarjetas |
| "Could not save the tasks of ..." | `TaskStore.Update` esperó 30 s el mutex `Tasks`, o la carpeta no admite escritura; el cambio queda en memoria | Otro proceso que retiene el archivo; disco y permisos |

Las líneas de log, en el orden en que las produce una reunión:

| Línea | Nivel | Significado |
|---|---|---|
| `Task detection follows <session> (<model> via <provider>).` | Info | La primera pasada en vivo de una reunión seguida. Si falta: la detección estaba desactivada, no podía funcionar, o la reunión estaba en pausa. |
| `Task check of <session> up to 12:34: N new line(s), N task(s), answered in 2.1s.` | Debug | Una verificación del modelo. |
| `Task <id> found in <session> at 12:34 (40s after it was said, high confidence).` | Info | Una tarea conservada (`in the final reading` en lugar del retraso cuando se encuentra después de la reunión). |
| `Task marked by the user at 12:34.` | Info | Se pulsó el atajo. |
| `Task check of <session> failed (N in a row): <message>` | Warning | El error del modelo (red, clave rechazada, respuesta no válida...). También se escribe en el `Error` del archivo, que muestra la app. |
| `Task detection of <session>: N task(s) in N check(s), saved next to the transcript.` | Info | La lectura final terminó y el archivo se movió. |
| `Could not finish following <session>: ...`, `Could not tell that <session> ended: ...` | Warning | El motor capturó una excepción del detector; la grabación y la transcripción siguen. |
| `Live transcription pace unavailable: ...` | Warning | `Pace` lanzó una excepción; el motor mantiene su propio ritmo. |

---

## Reunir información de forma segura

Las reglas del propio proyecto, de tres lugares:

- **CONTRIBUTING.md**: informar la versión (`earshot status`), la versión de Windows, la aplicación de la reunión, si
  usa auriculares o no, qué pasó y "the relevant lines" del log. "**Never attach recordings or transcripts of real
  meetings**, and check that log excerpts and screenshots do not show names or other private information. The logs
  contain operational metadata only, never what was said, but file paths may include your user name."
- **Plantilla de reporte de bug**: los mismos campos, más "GPU / runtime (the `runtime:` line of a transcript)", que
  [`TranscriptWriter`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) escribe en el front matter de cada
  transcripción, y un comentario HTML al principio: "Never attach recordings or transcripts of real meetings."
- **SECURITY.md**: los problemas de seguridad van por un advisory **privado** de GitHub, no por un issue.

Una lista práctica para quien ayuda:

1. Pide **líneas**, no archivos: el fragmento alrededor del momento del problema.
2. Pide al usuario que reemplace su nombre de usuario en las rutas, y los **títulos de las reuniones** en los nombres
   de archivo de las transcripciones.
3. Si los detalles de las reuniones están activados, pídele que quite las líneas `Details of ... written` (el asunto y
   las etiquetas vienen de la transcripción).
4. Para un problema de transcripción, pide la línea `runtime:` y los campos del front matter, nunca el texto.
5. Para reproducir, usa `earshot transcribe` sobre un archivo de audio que hayas grabado **tú**, o el audio sintético
   de las pruebas.
6. Nunca pidas el `config.json` completo: puede contener comandos de `OnSessionComplete` o rutas. Las claves de API no
   están en él (están en el Administrador de credenciales de Windows; ver
   [Administrador de credenciales](../08-concepts/credential-manager.md)).
7. Nunca pidas `tasks.json`, `<nombre>.tasks.json` ni `live.md`: contienen citas y la transcripción en vivo. Para un
   problema de detección de tareas bastan las líneas de log de arriba y `status.json` → `Tasks`.

---

## 🧪 Pruébalo (sobre una carpeta de datos desechable)

Estos comandos usan un `EARSHOT_HOME` temporal, así que no leen ni escriben nada del Earshot real (su lock y sus
nombres reciben un sufijo distinto; ver [Compilar y publicar](01-build-and-publish.md)):

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-support-demo"
earshot status          # defaults, "(defaults, not saved yet)", no sessions
earshot gpu             # driver, runtimes order, "Last used: (no transcription yet)"
earshot devices         # your microphones and speakers (read-only)
Get-ChildItem "$env:EARSHOT_HOME\logs"   # the log of these commands, if any line was written
Remove-Item Env:EARSHOT_HOME
```

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| El disco está lleno | Las líneas del log se pierden en silencio (IOException tragada); los errores de grabación aparecen en `LastError` y en el error de la sesión |
| La carpeta de logs no admite escritura | Lo mismo: el log nunca lanza excepciones |
| Earshot se cae 3 veces mientras transcribe la misma reunión | En el siguiente arranque la reunión se marca como Failed ("Earshot stopped while transcribing this meeting.") en lugar de volver a caerse |
| El usuario ejecuta `earshot retry` mientras el grabador está arrancando | "Earshot is starting; run 'earshot retry' again in a moment." (exit 1) |
| El grabador está en ejecución pero no responde al evento de reintento | "Earshot is running but did not answer. Restart it and try again." |
| `status.json` es de un grabador que se cayó | Más viejo que 5 s → los lectores dicen que no está en ejecución |
| `EARSHOT_LOG_LEVEL=verbose` | No es un nombre de nivel → Info |
| La descarga de un modelo se corta a la mitad | Lo que llegó queda en `<modelo>.partial`; el siguiente intento (la app, `earshot models download` o el grabador al arrancar) escribe "Continuing the download of ... at N MB." y sigue desde ahí |
| Dos partes de Earshot necesitan el mismo modelo a la vez (la configuración inicial y el grabador) | Una descarga, la otra espera: "... is already being downloaded: waiting for it." |
| Claude o Codex no encuentra las reuniones | `earshot connect claude` (o `codex`, o *Conectar* en la página Resúmenes con IA de la app), luego cierra y abre el agente. El log dice qué cambió ("Claude: changed claude_desktop_config.json.") o por qué no ("Could not connect ...") |
| Se necesita un log de hace 3 semanas | Ya no existe: los logs de más de 14 días se borran en cada arranque |
| Se necesita una lista de tareas de hace 2 meses | Se borra pasados `TaskDetection.KeepDays` (30) desde el fin de la reunión, o junto con su transcripción |

---

## Autoevaluación

1. ¿Por qué `session.Attempts` se guarda antes de que empiece la transcripción, y qué pasaría sin eso?
   <details><summary>Respuesta</summary>Una caída nativa mata el proceso sin oportunidad de ejecutar un <code>catch</code>. Guardar primero significa que la caída igual cuenta; después de 3 caídas así, <code>RecoverUnfinished</code> marca la reunión como Failed. Sin eso, Earshot podría caerse en cada arranque para siempre.</details>
2. ¿Por qué `Log.Exception` escribe en nivel Debug con `force: true` en lugar de en Error?
   <details><summary>Respuesta</summary>El stack trace es para resolver problemas y siempre debe llegar al archivo, pero no debe aparecer en la interfaz. <code>force</code> se salta el filtro de nivel y omite el evento <code>Written</code>, así que nunca llega a <code>status.json</code>.</details>
3. Un usuario definió `EARSHOT_LOG_LEVEL=Debug` en una terminal, pero el log no muestra líneas `whisper:`. ¿Por qué?
   <details><summary>Respuesta</summary>El grabador en segundo plano se inició en otro lugar (al iniciar sesión o desde el icono junto al reloj) y no hereda la variable de esa terminal; además, el nivel se lee una sola vez por proceso. Defínela para el usuario y reinicia Earshot, o ejecútalo en primer plano desde esa terminal.</details>
4. ¿Qué lee `earshot gpu` para decir "Last used"?
   <details><summary>Respuesta</summary>Los archivos de log más recientes, buscando la última línea que contiene "Loaded model" y analizando "Loaded model '...' on runtime X (GPU)."</details>
5. ¿Por qué `earshot retry` no transcribe por su cuenta cuando el grabador está en ejecución?
   <details><summary>Respuesta</summary>Solo un proceso debería cargar el modelo y transcribir; el comando avisa al grabador (<code>RequestRetry</code>), que vuelve a encolar las sesiones fallidas con sus intentos reiniciados.</details>
6. Nombra dos cosas de un log que pueden ser privadas aunque los logs "nunca contienen lo que se dijo".
   <details><summary>Respuesta</summary>Rutas con el nombre de usuario de Windows; nombres de archivo de transcripciones con títulos de reuniones; el asunto y las etiquetas de los detalles de las reuniones; mensajes de excepción.</details>
7. ¿Por qué `steam` en `IgnoredApps` no detiene las grabaciones de Teams?
   <details><summary>Respuesta</summary>La coincidencia es por inicio de palabra: "steam" dentro de "MSTeams" no empieza una palabra, así que no coincide.</details>

📚 Para profundizar:
[Reporte privado de vulnerabilidades en GitHub](https://docs.github.com/code-security/security-advisories/guidance-on-reporting-and-writing-information-about-vulnerabilities/privately-reporting-a-security-vulnerability) ·
[`File.AppendAllText`](https://learn.microsoft.com/dotnet/api/system.io.file.appendalltext) ·
[Variables de entorno de un usuario](https://learn.microsoft.com/dotnet/api/system.environment.setenvironmentvariable)
