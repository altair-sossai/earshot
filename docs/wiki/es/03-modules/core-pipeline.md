# Core: el pipeline de grabación (`Pipeline`)

[← Core: diarización](core-diarization.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Core: salida →](core-output.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Pipeline/`](../../../../src/Earshot.Core/Pipeline/)

```
Pipeline/
├── RecordingEngine.cs           ← el bucle siempre activo: detecta reuniones, las graba, las termina, sigue al micrófono, maneja la suspensión
├── RecordingEngine.Pause.cs     ← (misma clase) la pausa del usuario: hasta cuándo no se graba nada, guardada entre reinicios
├── RecordingEngine.Queue.cs     ← (misma clase) la cola de transcripción: una reunión a la vez, reintentos, reuniones fallidas, detalles
├── SessionInfo.cs               ← SessionStatus, SessionInfo ("session.json"), SessionTrack, SessionScreenshot, SessionStore
├── SessionTranscriber.cs        ← convierte una sesión terminada en una transcripción (Whisper, filtro de eco, diarización, unión, escritura)
├── LiveTranscription.cs         ← transcribe y diariza una reunión mientras todavía se está grabando, un poco por detrás
├── MeetingCompanion.cs          ← IMeetingCompanion, LivePace, LiveTranscript: lo que sigue una reunión junto al motor (detección de tareas)
├── TranscriptionProgress.cs     ← TranscriptionPhase, TranscriptionProgress, QueueEntry, FailedEntry, InlineProgress<T>
├── StatusFile.cs                ← StatusSnapshot / StatusEvent y "status.json", publicado cada segundo para otros procesos
├── PauseState.cs                ← "pause.json": hasta cuándo está en pausa la grabación (ausente = sin pausa)
├── SessionHook.cs               ← ejecuta Output.OnSessionComplete a través de cmd.exe con variables de entorno EARSHOT_*
├── MeetingTitleSampler.cs       ← lee el nombre de la reunión de las ventanas de la app de reuniones cada 10 s, se queda con el más visto
└── EngineEvents.cs              ← los dos mensajes de log que reconoce el dashboard, escritos y reconocidos en un solo lugar
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Papel aquí |
|---|---|
| [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Crea el único `RecordingEngine` del proceso (`RunEngineAsync`), publica `status.json` cada segundo (`PublishStatusAsync`), ejecuta los bucles de retención y de actualización, conecta los listeners de IPC (reintento, recarga de pausa, saltar) y el icono junto al reloj. Ver [CLI: Program y comandos](cli-program-and-commands.md). |
| [`Cli/Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Llama a `engine.Pause`, `Resume`, `DiscardCurrent`, `RetryFailed` desde el menú del icono junto al reloj; lee `status.json`. Ver [CLI: segundo plano e icono junto al reloj](cli-background-and-tray.md). |
| [`Cli/Commands/ControlCommands.cs`](../../../../src/Earshot.Cli/Commands/ControlCommands.cs), [`App/Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs) | Otros procesos: escriben `pause.json` con `PauseState` y avisan al motor (`EngineControl.RequestPauseReload`, `RequestSkip`, `RequestRetry`). |
| [`Cli/Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry`: a través del motor en ejecución, o en el propio proceso con su propio `SessionTranscriber`; `--discard` borra las sesiones fallidas. |
| [`Cli/Commands/RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | `earshot record`: una grabación manual que usa `SessionStore` y `SessionTranscriber` directamente, sin el motor. |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | Lock de instancia única y eventos con nombre entre procesos. Ver [Core: plataforma](core-platform.md). |
| [`Core/Detection/MicActivityTracker.cs`](../../../../src/Earshot.Core/Detection/MicActivityTracker.cs) | Convierte las instantáneas de "quién tiene el micrófono" en eventos `Started` / `Ended` / `Switched`. Ver [Core: detección](core-detection.md). |
| [`Core/Audio/DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs), [`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | `IAudioRecorder` escribe `me.wav` / `others.wav`; `WavFile.RepairHeader` y `WavFile.Truncate`. Ver [Core: audio](core-audio.md). |
| [`Core/Transcription/WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs), `EchoFilter`, `TranscriptMerger` | `ITranscriber.TranscribeTrackAsync` / `PretranscribeAsync`, eliminación del eco, unión. Ver [Core: transcripción](core-transcription.md). |
| [`Core/Diarization/SpeakerDiarizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerDiarizer.cs) y compañía | `ISpeakerDiarizer.Diarize` / `Prediarize`, huellas de voz, voces conocidas. Ver [Core: diarización](core-diarization.md). |
| [`Core/Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | Escribe el archivo de la transcripción. Ver [Core: salida](core-output.md). |
| [`Core/Details/DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) | Escribe el asunto, las etiquetas, las personas y el resumen de una reunión después de su transcripción. Ver [Core: detalles](core-details.md). |
| [`Core/TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs) | El `IMeetingCompanion` que `RunCommand` le da al motor (`Companion = tasks`): pide pasadas en vivo rápidas y encuentra las tareas pedidas en la reunión. Ver [Core: detección de tareas](core-task-detection.md). |
| [`Core/Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs) | En una copia de prueba (`EARSHOT_HOME` y `EARSHOT_REPLAY` definidas), la fuente del micrófono, el grabador y la fuente del título de una reunión grabada que se reproduce de nuevo. Ver [Core: audio](core-audio.md). |
| [`Core/Configuration/LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs) | Sustituye secciones de opciones mientras el motor se ejecuta (el motor detecta una nueva sección `Trigger`). Ver [Core: configuración](core-configuration.md). |
| [`Core/SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs) | `WriteAllTextAtomic` para `session.json`, `status.json`, `pause.json`. Ver [Core: compartido](core-shared.md). |
| Pruebas | [`tests/Earshot.Tests/Pipeline/`](../../../../tests/Earshot.Tests/Pipeline/), helpers [`Support/EngineHarness.cs`](../../../../tests/Earshot.Tests/Support/EngineHarness.cs), [`Support/TestSessions.cs`](../../../../tests/Earshot.Tests/Support/TestSessions.cs), [`Support/Fakes.cs`](../../../../tests/Earshot.Tests/Support/Fakes.cs). |

## Para qué sirve

> 📖 **Desde cero:** [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md), [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md), [async/await y cancelación](../08-concepts/async-await-and-cancellation.md), [Proceso y thread](../08-concepts/process-and-thread.md), [Variables de entorno](../08-concepts/environment-variables.md), y la página de fundamentos [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md).

Cada uno de los demás módulos de Earshot hace *una* cosa: detectar quién usa el micrófono, grabar dos pistas WAV,
ejecutar Whisper, distinguir a los hablantes, escribir un archivo Markdown. Algo tiene que **ejecutarlos en el orden
correcto, todo el día, sin un humano**, y sobrevivir a todo lo que hace un equipo real: dos reuniones seguidas, una
reunión que pasa de un navegador a Teams, la tapa del portátil cerrándose en mitad de una llamada, el usuario diciendo
"no grabes esta", un fallo, una actualización automática, una transcripción que sigue fallando.

Ese algo es el `RecordingEngine`. Tiene dos mitades independientes que se comunican a través de una cola:

1. **La mitad de grabación** (el *productor*). Un bucle se despierta cada `Trigger.PollSeconds` (2 s por defecto),
   pregunta a Windows qué apps tienen el micrófono y empieza o termina una *sesión* (una reunión grabada, una carpeta
   en `Output.AudioDir`). Cuando una sesión termina, se pone en la cola.
2. **La mitad de transcripción** (el *consumidor*). Un worker toma sesiones de la cola **una a la vez** y le pasa cada
   una a `SessionTranscriber`, que escribe la transcripción. Después ejecuta el hook del usuario y, cuando se le pide,
   escribe los detalles de la reunión.

¿Por qué dos mitades? Porque grabar es en tiempo real y no puede esperar, mientras que transcribir es lento (de segundos
a minutos por reunión) y usa la GPU. Si el bucle transcribiera él mismo una reunión, la siguiente reunión no se
detectaría hasta que terminara. Con una cola, una segunda reunión se graba mientras la primera todavía se está transcribiendo.

Todo está **persistido**: cada sesión tiene un `session.json` con su estado (`Recording`, `Pending`,
`Transcribing`, `Done`, `Failed`). Si Earshot muere en cualquier momento, el siguiente arranque encuentra en disco las
sesiones sin terminar y las vuelve a poner en la cola. Nada se guarda solo en memoria.

Dos extras hacen que el final de una reunión sea rápido: mientras una reunión larga todavía se está grabando,
`LiveTranscription` transcribe (y diariza) lo que ya está en disco, un par de minutos por detrás, hacia cachés junto a
cada pista. Cuando la reunión termina, la transcripción final reutiliza esas cachés, así que solo los últimos minutos
pasan por Whisper.

Un *compañero* puede seguir la reunión junto al motor (`IMeetingCompanion`, hoy solo la
[detección de tareas](core-task-detection.md)). Puede pedir pasadas en vivo más rápidas, y se entera de cuándo termina
una pasada, cuándo se detiene la grabación y cuándo se escribe la transcripción. El motor nunca lo espera, y lo que
lance solo se registra en el log. Sin compañero (o cuando responde `null`), el motor funciona exactamente como por sí
solo.

Por último, el motor publica lo que está haciendo (estado, niveles, cola, fallos, pausa) como un `EngineStatus`
inmutable; el proceso anfitrión lo escribe cada segundo en `status.json`, que leen desde otros procesos la ventana del
dashboard, el icono junto al reloj y `earshot status`.

## La visión general

```mermaid
flowchart LR
    subgraph Producer["Mitad de grabación (bucle de sondeo)"]
        Poll["Sondea cada PollSeconds"] --> Tracker["MicActivityTracker.Update"]
        Tracker -->|Started| Start["StartSession"]
        Tracker -->|Ended| End["EndSession"]
        Tracker -->|Switched| End2["EndSession + StartSession"]
        Poll --> Sleep["EndSessionAfterSleep"]
        Poll --> Live["TranscribeWhileRecording"]
        Poll --> Title["SampleTitle"]
    end
    Start --> Rec["IAudioRecorder escribe me.wav / others.wav"]
    End --> Finish["Finish: descarta si es corta, si no RequeuePending"]
    End2 --> Finish
    Sleep --> Finish
    Finish --> Q[("Channel&lt;SessionInfo&gt;")]
    Recover["RecoverUnfinished al arrancar"] --> Q
    Retry["RetryFailed / RetryLaterAsync"] --> Q
    subgraph Consumer["Mitad de transcripción (worker)"]
        Q --> Worker["WorkerLoopAsync"]
        Worker --> ST["SessionTranscriber.TranscribeAsync"]
        ST --> TW["TranscriptWriter.Write"]
        Worker --> Hook["SessionHook.RunAsync"]
        Worker --> Det["DescribeAsync (detalles)"]
    end
    Live -.->|"un modelo a la vez"| ST
    Live -.->|"después de cada pasada (sin await)"| Comp["Compañero (detección de tareas)"]
```

### Estados del motor

`EngineState` es lo que muestran el icono junto al reloj y el dashboard. Solo el motor lo cambia.

```mermaid
stateDiagram-v2
    [*] --> Starting
    Starting --> Listening: empieza RunAsync
    Listening --> Recording: StartSession tuvo éxito
    Recording --> Listening: DetachCurrent (reunión terminada, descartada, suspensión)
    Listening --> Paused: Pause / pausa guardada aplicada
    Recording --> Paused: Pause (antes se termina la reunión)
    Paused --> Listening: Resume / vence la pausa
    Listening --> Stopped: cancelación
    Recording --> Stopped: cancelación (antes se encola la reunión)
    Paused --> Stopped: cancelación
    Stopped --> [*]
```

### Estados de la sesión

`SessionStatus` es lo que dice `session.json`. Sobrevive a los reinicios, así que este diagrama también es la lógica
de recuperación.

```mermaid
stateDiagram-v2
    [*] --> Recording: SessionStore.Create
    Recording --> Pending: Finish / RecoverUnfinished
    Recording --> Deleted: demasiado corta, descartada por el usuario, falló el inicio
    Pending --> Transcribing: SessionTranscriber.TranscribeAsync
    Transcribing --> Done: transcripción escrita (o audio guardado)
    Transcribing --> Pending: error con intentos restantes / apagado
    Transcribing --> Failed: error en el intento 3 / falló 3 veces
    Failed --> Pending: RetryFailed (intentos reiniciados)
    Failed --> Deleted: earshot retry --discard
    Done --> Deleted: KeepAudio desactivado, o retención
    Deleted --> [*]
```

## `EngineState` (enum)

[`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs), al principio del archivo.

| Valor | Significado |
|---|---|
| `Starting` | El objeto del motor existe pero `RunAsync` todavía no ha llegado a su bucle. |
| `Listening` | Vigilando el micrófono; no se está grabando nada. |
| `Recording` | Hay una sesión abierta y el grabador escribe sus pistas. |
| `Paused` | El usuario pausó la grabación hasta `EngineStatus.PausedUntil`. |
| `Stopped` | `RunAsync` salió de su bucle (apagado, actualización, `earshot stop`). |

## `EngineStatus` (record)

Una **instantánea inmutable** del motor, construida bajo el lock del motor por la propiedad `Status`:

```csharp
public sealed record EngineStatus(
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    TimeSpan RecordingElapsed,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null);
```

¿Por qué un record y no "leer los campos"? Los campos del motor cambian en tres threads (bucle de sondeo, worker,
llamadas desde el icono junto al reloj o IPC). Quien leyera `_state`, luego `_current`, luego `_waiting.Count` uno a uno
podría ver una mezcla de dos momentos. La instantánea se construye en un solo bloque `lock (_gate)`, así que es
coherente, y a partir de ahí se puede leer en cualquier lugar (incluido el thread de la interfaz) sin locks. Los tres
últimos parámetros tienen valores por defecto porque se añadieron más tarde (commits `8bd7958`, `1faac82`, `f13cf13`) y
el código antiguo que construye estados (pruebas) sigue compilando.

## `RecordingEngine` (sealed partial class)

[`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs),
[`RecordingEngine.Pause.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Pause.cs),
[`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs).

Una clase en tres archivos (`partial`): el commit `75483ef` movió la pausa y la cola a archivos propios para que cada
asunto se lea por separado, sin cambiar el comportamiento.

**Quién lo crea:** `RunCommand.RunEngineAsync`, una vez por proceso, después de tomar el lock de instancia única:

```csharp
await using var tasks = new TaskDetector(options);
var replay = ReplayRecording.FromEnvironment();
var engine = new RecordingEngine(
    options,
    replay ?? (IMicUsageSource)new CompositeMicUsageSource(
        // The outputs are only read when the meeting app's output is followed (off by default).
        new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
        new RegistryMicUsageSource()),
    replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
    () => new WhisperTranscriber(options.Model, options.Transcription),
    stateDirectory: EarshotPaths.LocalDir,
    titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
    voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
{
    Companion = tasks,
};
```

`replay` es null salvo en una copia de prueba que reproduce de nuevo una reunión grabada (`EARSHOT_REPLAY`, ver
[Core: audio](core-audio.md)). `Companion` es el detector de tareas, creado incluso con la detección desactivada:
entonces responde `null` y no hace nada (ver [El compañero](#el-compañero-companion-meetingcompanioncs)).

Fíjate en las **factories** (`Func<IAudioRecorder>`, `Func<ITranscriber>`): el motor crea un grabador nuevo por
reunión y un transcriptor nuevo por transcripción, de modo que cada uno se libera (y se liberan sus recursos nativos)
cuando termina. Las pruebas pasan fakes por los mismos parámetros (`FakeRecorder`, `ScriptedTranscriber`), además de un
`TimeProvider` para simular el reloj.

### Constantes

| Nombre | Valor | Por qué |
|---|---|---|
| `RetryDelay` | 30 s | Espera antes de volver a intentarlo tras un fallo al iniciar el grabador, y antes de volver a encolar una transcripción fallida. |
| `SleepGapThreshold` | 60 s | Un hueco mayor entre dos sondeos significa que el equipo se suspendió o hibernó (o que Earshot estuvo congelado). |
| `LivePassInterval` | 2 min | Cada cuánto se sigue transcribiendo la reunión que se está grabando, y la duración mínima grabada antes de la primera pasada en vivo. |

### Campos (estado)

| Campo | Qué guarda | Quién lo escribe |
|---|---|---|
| `_options` | Las `EarshotOptions` compartidas. Sus *secciones* pueden ser sustituidas por `LiveConfig.Apply` durante la ejecución. | Constructor; `ConfigReloader` sustituye secciones. |
| `_micSource` | `IMicUsageSource`: quién tiene el micrófono ahora. | Constructor. |
| `_recorderFactory`, `_transcriberFactory` | Las factories descritas arriba. | Constructor. |
| `_store` | `SessionStore` sobre `Output.ExpandedAudioDir`, fijado en la construcción (por eso `Output.AudioDir` es un ajuste que requiere reinicio). | Constructor. |
| `_transcriber` | El `SessionTranscriber` que usa el worker. | Constructor. |
| `_describe` | Escribe los detalles de una transcripción. Por defecto `DescribeAsync`; las pruebas lo sustituyen. | Constructor. |
| `_live` | La `LiveTranscription` de la reunión que se está grabando, o null. | Bucle de sondeo (`TranscribeWhileRecording`), `StopLive`. |
| `_liveStopping` | Task que se completa cuando la última transcripción en vivo descargó su modelo Whisper. | `StopLive`. |
| `_liveReleased` | Task que se completa cuando la última transcripción en vivo soltó todos los archivos, incluida su ventana de diarización. | `StopLive`. |
| `_time` | `TimeProvider` (reloj del sistema en producción). | Constructor. |
| `_queue` | `Channel<SessionInfo>`, sin límite: el traspaso entre las dos mitades. | `Enqueue` escribe, `WorkerLoopAsync` lee. |
| `_gate` | Un `System.Threading.Lock` que protege todos los campos de abajo. | — |
| `_recorder`, `_current`, `_micDeviceId`, `_outputDeviceId` | El grabador, la sesión que se está grabando y el micrófono y la salida desde los que graba. | `StartSession`, `DetachCurrent`, `FollowDevices`. |
| `_titles` | El `MeetingTitleSampler`. | Bucle de sondeo. |
| `_skipCurrentMeeting` | True después de "no grabar esta reunión" hasta que la app suelte el micrófono. | `DiscardCurrent`, bucle de sondeo. |
| `_lastTick`, `_lastTickElapsed` | Cuándo se ejecutó el sondeo anterior, y cuánto se había grabado entonces (para detectar la suspensión). | `RememberTick`. |
| `_lastStartFailure` | Cuándo falló por última vez el inicio de un grabador (para el reintento de 30 s). | `StartSession`. |
| `_state`, `_lastError` | Lo que muestra el estado. | Muchos lugares, siempre bajo `_gate`. |
| `_stateDirectory` | Dónde vive `pause.json` (null en la mayoría de las pruebas = la pausa no se persiste). | Constructor. |
| `_pausedUntil` | Hasta cuándo está pausada la grabación, o null. | Parcial de la pausa. |
| `_transcribingSession`, `_phase`, `_phaseStartedAt` | La reunión en la que está el worker, su progreso actual y cuándo empezó su fase actual. | Parcial de la cola. |
| `_waiting` | Sesiones en el canal que el worker todavía no ha tomado (un espejo mantenido para el estado: un `Channel` no se puede enumerar). | `Enqueue`, worker. |
| `_failed` | Sesiones que fallaron en todos los intentos, para el estado. | `RunAsync`, `RecordFailure`, `RetryFailed`. |
| `_lastTranscript` | Ruta de la última transcripción escrita. | Worker. |

> 💡 **Analogía.** El motor es un restaurante. El bucle de sondeo es el camarero de la puerta: ve llegar e irse a los
> clientes (reuniones), y clava cada comanda terminada (sesión) en el riel (el canal). El worker es el único cocinero:
> una comanda a la vez, en orden. `_waiting` es la copia del riel que tiene el camarero para que el encargado (el
> estado) pueda contar las comandas sin tocar el riel. La analogía deja de funcionar cuando el cocinero empieza a echar
> un vistazo a una comanda que todavía se está comiendo (transcripción en vivo).

### `Status` e `IsBusy`

```csharp
public bool IsBusy
{
    get
    {
        lock (_gate)
        {
            return _current is { Continuous: false } || _transcribingSession is not null || _waiting.Count > 0;
        }
    }
}
```

`IsBusy` responde a una pregunta para `RunCommand.UpdateLoopAsync`: *¿puedo reiniciar ahora para instalar una
actualización?* Es true mientras se graba una reunión o hay reuniones esperando la transcripción o en transcripción. Un
**fragmento continuo no cuenta**: ese modo nunca deja de grabar, así que bloquearía las actualizaciones para siempre; el
fragmento interrumpido se queda en disco y se retoma después del reinicio. Fíjate en lo que *no* cuenta: una sesión que
está esperando su retraso de reintento de 30 s (no está ni en `_waiting` ni en `_transcribingSession`), y el paso de los
detalles (el worker ya llamó a `EndTranscribing`). Ambos son seguros para el audio (una sesión pendiente se recupera en
el siguiente arranque); un reinicio durante el paso de los detalles solo cuesta los detalles de esa reunión.

`Status` construye el `EngineStatus` bajo `_gate`; la parte de la cola viene de `QueueEntries()`:

```csharp
private List<QueueEntry> QueueEntries()
{
    var entries = new List<QueueEntry>();
    if (_transcribingSession is { } current)
    {
        var phase = _phase ?? new TranscriptionProgress(TranscriptionPhase.Transcribing, 0);
        entries.Add(Entry(current, phase.Phase, phase.Value, phase.Step, phase.Steps, _phaseStartedAt));
    }

    entries.AddRange(_waiting.Select(s => Entry(s, TranscriptionPhase.Waiting, 0, 0, 0, null)));
    return entries;
    // ...
}
```

La reunión que se está transcribiendo va primero con su fase; las demás siguen como `Waiting`. Antes de que llegue el
primer informe de progreso, `_phase` es null y la entrada dice "Transcribing, 0".

### `SaveScreenshot`

Lo llama el atajo de teclado de capturas de pantalla (ver [CLI: capturas de pantalla](cli-screenshots.md)) con un PNG y
el título de la ventana. Bajo `_gate`, si se está grabando una reunión, pide a `SessionStore.AddScreenshot` que escriba
la imagen **directamente en la carpeta de transcripciones** en el `_recorder.Elapsed` actual (el mismo reloj que las
marcas de tiempo de la transcripción), y devuelve el `SessionScreenshot`; si no, null (el atajo entonces le dice al
usuario que no se está grabando nada).

### `RunAsync`: toda la vida del motor

```csharp
public async Task RunAsync(CancellationToken cancellationToken)
{
    Directory.CreateDirectory(_store.AudioDir);
    RecoverUnfinished();
    lock (_gate)
    {
        _failed.AddRange(_store.FindFailed());
    }

    // The worker must finish its current step even when stopping, so it gets its own token
    // that is cancelled only after recording is finalized.
    var worker = Task.Run(() => WorkerLoopAsync(cancellationToken), CancellationToken.None);

    SetState(EngineState.Listening);
    ApplySavedPause();
    Log.Info($"Engine started in {_options.Trigger.Mode} mode.");

    try
    {
        if (_options.Trigger.Mode == TriggerMode.Continuous)
        {
            await ContinuousLoopAsync(cancellationToken);
        }
        else
        {
            await MicActivityLoopAsync(cancellationToken);
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
    }
    finally
    {
        EndSession(discardIfShort: false);
        _queue.Writer.TryComplete();
        SetState(EngineState.Stopped);
    }

    try
    {
        await worker;
    }
    catch (OperationCanceledException)
    {
    }

    await StopLive();
    Log.Info("Engine stopped.");
}
```

Línea a línea:

1. `Directory.CreateDirectory(_store.AudioDir)` — la carpeta de grabaciones tiene que existir antes de guardar nada.
2. `RecoverUnfinished()` — las sesiones que una ejecución anterior dejó en `Recording`, `Pending` o `Transcribing`
   vuelven a la cola **antes** de que empiece el bucle (ver [la cola](#la-cola-de-transcripción-recordingenginequeuecs)).
3. `_failed.AddRange(_store.FindFailed())` — las sesiones fallidas de ejecuciones anteriores aparecen en el estado de
   inmediato, para que el icono junto al reloj pueda ofrecer "Retry failed transcriptions (N)".
4. `Task.Run(() => WorkerLoopAsync(cancellationToken), CancellationToken.None)` — el consumidor arranca en el thread
   pool. `CancellationToken.None` para `Task.Run` significa "arráncalo aunque ya se haya pedido la cancelación": el
   worker siempre tiene que ejecutarse, porque es él quien decide qué hacer con el token.
5. `SetState(Listening)` y luego `ApplySavedPause()` — una pausa guardada por una ejecución anterior (o por
   `earshot pause` mientras Earshot estaba cerrado) se aplica antes del primer sondeo, de modo que Earshot nunca empieza
   a grabar por sorpresa después de una actualización.
6. El bucle: `ContinuousLoopAsync` o `MicActivityLoopAsync`. `Trigger.Mode` se lee una sola vez: cambiarlo requiere un
   reinicio (`LiveConfig.RestartOnly`).
7. `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` — la salida normal:
   `PeriodicTimer.WaitForNextTickAsync` lanza una excepción cuando se cancela el token. El filtro `when` hace que
   cualquier *otra* cancelación (un bug) siga fallando de forma ruidosa.
8. `finally`: `EndSession(discardIfShort: false)` finaliza la reunión que se está grabando (nunca se descarta al apagar:
   puede ser una reunión real que un reinicio cortó) y la encola. Después, `_queue.Writer.TryComplete()` le dice al
   worker que no llegarán más elementos. **El orden importa**: la sesión se encola antes de completar el canal, así que
   la escritura tiene éxito; el worker la verá, notará la cancelación y la dejará `Pending` en disco para el siguiente
   arranque.
9. `await worker` — esperar a que el worker termine su paso actual (una transcripción cancelada vuelve a marcar la
   sesión como `Pending`, ver `SessionTranscriber`).
10. `await StopLive()` — descargar el modelo Whisper en vivo, si lo hay.

El handler `ConsoleWindow.OnClose` de `RunCommand` da a esta secuencia 4 segundos cuando Windows cierra la consola o
cierra la sesión, lo que basta para detener el grabador y guardar `session.json`.

### `MicActivityLoopAsync`: el bucle de sondeo

```csharp
private async Task MicActivityLoopAsync(CancellationToken cancellationToken)
{
    var tracker = new MicActivityTracker(
        _options.Trigger.IgnoredApps,
        _options.Trigger.OnlyApps,
        TimeSpan.FromSeconds(_options.Trigger.GraceSeconds),
        Environment.ProcessPath,
        TimeSpan.FromSeconds(_options.Trigger.StartSeconds));

    var trigger = _options.Trigger;
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
    do
    {
        if (!ReferenceEquals(trigger, _options.Trigger))
        {
            // The configuration was reloaded: apply the new app filters and grace period.
            trigger = _options.Trigger;
            tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
        }

        var now = _time.GetLocalNow();
        EndSessionAfterSleep(now);
        EndPauseWhenDue(now);
        var change = tracker.Update(now, _micSource.GetActive());
        if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
        {
            _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
        }

        switch (change)
        {
            case MicActivityEvent.Started:
                Log.Info(EngineEvents.SessionStarting(tracker.CurrentApp));
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.Ended:
                Log.Info("Microphone released. Ending session.");
                EndSession(discardIfShort: true);
                break;
            case MicActivityEvent.Switched:
                Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
                EndSession(discardIfShort: true);
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
                // A previous start failed (e.g. device busy): try again.
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.None:
                FollowDevices(tracker.CurrentDeviceId, AppOutput(tracker));
                break;
        }

        SampleTitle(now, tracker.CurrentUsage);
        TranscribeWhileRecording();

        RememberTick(now);
    }
    while (await timer.WaitForNextTickAsync(cancellationToken));
}
```

Línea a línea:

- **El tracker** se construye a partir de los ajustes del trigger y de `Environment.ProcessPath` (para que Earshot
  nunca se grabe a sí mismo). Solo le pertenece a este bucle, así que no necesita lock.
- **`PeriodicTimer(..., _time)`**: un temporizador que hace tic cada `PollSeconds`. La sobrecarga con `TimeProvider`
  permite que las pruebas controlen el tiempo. `do { } while (await timer.WaitForNextTickAsync(...))` ejecuta el cuerpo
  una vez de inmediato y luego una vez por tic. `PeriodicTimer` nunca solapa tics: si un cuerpo tarda más que el
  periodo, el siguiente tic se dispara una vez cuando termina (los tics no se acumulan).
- **Recarga en vivo**: `LiveConfig.Apply` reemplaza el objeto `Trigger` *entero* cuando cambia un ajuste del trigger
  que se aplica en vivo. `ReferenceEquals(trigger, _options.Trigger)` es una forma barata de notar que "la sección se
  sustituyó"; entonces el tracker se reconfigura. `PollSeconds` en sí no se vuelve a leer (el temporizador ya se
  construyó), por eso requiere reinicio.
- **`now`** se lee una vez por tic y se pasa a todas partes, de modo que cada decisión de un tic usa el mismo instante.
- **`EndSessionAfterSleep(now)` va primero**: si el equipo acaba de despertar, la reunión debe cortarse en la suspensión
  *antes* de que cualquier otra cosa la mire (ver [suspensión](#suspensión-e-hibernación)).
- **`EndPauseWhenDue(now)`**: una pausa con tiempo que ya terminó se reanuda aquí.
- **`tracker.Update(now, _micSource.GetActive())`** devuelve un `MicActivityEvent`. El tracker aplica `IgnoredApps` /
  `OnlyApps`, `StartSeconds` y `GraceSeconds`; el motor solo reacciona.
- **`_skipCurrentMeeting = false`** en `Ended` o `Switched`: "no grabar esta reunión" dura exactamente lo que dura la reunión.
- **`Started`** → log (con el texto exacto que colorea el dashboard, ver `EngineEvents`) y empezar una sesión.
- **`Ended`** → terminar la sesión; `discardIfShort: true` porque un uso del micrófono de 10 segundos no es una reunión.
- **`Switched`** → el traspaso entre reuniones (siguiente sección).
- **`None` mientras el tracker está activo y no se graba nada, y el último fallo fue hace 30 s o más** → empezar (de
  nuevo). Este único `case` cubre tres situaciones: un grabador que no pudo arrancar (dispositivo ocupado) se reintenta
  cada 30 s; después de un corte por suspensión, la llamada que sigue en curso recibe una sesión nueva; después de que
  termina una pausa o de un "resume", la reunión que sigue teniendo el micrófono vuelve a grabarse. (`_lastStartFailure`
  empieza en `DateTimeOffset.MinValue`, así que la condición es verdadera salvo que un inicio haya fallado hace poco.)
- **Cualquier otro `None`** → `FollowDevices`: puede que la app de reuniones se haya pasado a otro micrófono o (con
  `Audio.FollowAppOutput` activado) a otra salida.
- Después del switch: `SampleTitle` (nombre de la reunión), `TranscribeWhileRecording` (pasada en vivo), `RememberTick`
  (para la siguiente comprobación de suspensión).

### El traspaso entre reuniones (`Switched`)

Antes del commit `e4925b2`, cuando salías de una reunión en el navegador y entrabas en una de Teams mientras el
navegador seguía teniendo el micrófono durante unos segundos, la segunda reunión se *añadía* a la primera transcripción.
Ahora el tracker informa `Switched` cuando "la app que empezó la sesión soltó el micrófono mientras otra lo tiene"
durante `GraceSeconds`, y el motor cierra una sesión y abre otra en el mismo tic:

```mermaid
sequenceDiagram
    participant Mic as IMicUsageSource
    participant Loop as Bucle de sondeo
    participant T as MicActivityTracker
    participant Rec as IAudioRecorder
    participant Q as Channel
    Mic->>Loop: [chrome, ms-teams]
    Loop->>T: Update
    T-->>Loop: None (la sesión de chrome continúa)
    Note over Mic: chrome suelta, Teams conserva el micrófono
    Mic->>Loop: [ms-teams] (durante GraceSeconds)
    Loop->>T: Update
    T-->>Loop: Switched (CurrentApp = ms-teams)
    Loop->>Loop: _skipCurrentMeeting = false
    Loop->>Rec: Stop + Dispose (DetachCurrent)
    Loop->>Q: sesión de chrome (salvo que sea más corta que MinSessionSeconds)
    Loop->>Rec: nuevo grabador, Start(dir, micrófono de Teams)
    Note over Loop: State sigue en Recording, nuevo id de sesión
```

Prueba: `RecordingEngineLifecycleTests.Switching_from_one_meeting_app_to_another_writes_two_transcripts`.

### `ContinuousLoopAsync`

```csharp
private async Task ContinuousLoopAsync(CancellationToken cancellationToken)
{
    var chunk = TimeSpan.FromMinutes(_options.Trigger.ChunkMinutes);
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _time);
    do
    {
        var now = _time.GetLocalNow();
        EndSessionAfterSleep(now);
        EndPauseWhenDue(now);
        if (_current is null && now - _lastStartFailure >= RetryDelay)
        {
            StartSession("continuous", continuous: true);
        }
        else if (_current is not null && _recorder is { } recorder && recorder.Elapsed >= chunk)
        {
            EndSession(discardIfShort: false);
            StartSession("continuous", continuous: true);
        }

        TranscribeWhileRecording();
        RememberTick(now);
    }
    while (await timer.WaitForNextTickAsync(cancellationToken));
}
```

`Trigger.Mode = Continuous` ignora el micrófono y graba todo el tiempo, en fragmentos de `ChunkMinutes` (15 por
defecto), comprobando cada segundo. Un fragmento nunca se descarta por corto (`discardIfShort: false`), y la app se
llama `"continuous"`. Un fragmento sin voz no escribe ningún archivo, porque el worker pasa
`writeWhenEmpty: !session.Continuous` (ver `SessionTranscriber`). Aquí `_current` se lee sin el lock: solo este bucle lo
define en este modo, y el icono junto al reloj solo puede vaciarlo, así que el peor caso es un tic de más.

### `StartSession`

```csharp
private void StartSession(string app, bool continuous, string? micDeviceId = null, string? outputDeviceId = null)
{
    lock (_gate)
    {
        if (_current is not null || _pausedUntil is not null || _skipCurrentMeeting)
        {
            return;
        }

        SessionInfo? session = null;
        IAudioRecorder? recorder = null;
        try
        {
            session = _store.Create(app, _time.GetLocalNow(), continuous);
            recorder = _recorderFactory();
            var tracks = recorder.Start(session.Directory, micDeviceId, outputDeviceId);
            session.Tracks.AddRange(tracks.Select(t => new SessionTrack(t.Kind, t.FileName)));
            _store.Save(session);
            _current = session;
            _recorder = recorder;
            _micDeviceId = micDeviceId;
            _outputDeviceId = outputDeviceId;
            _titles.Reset();
            _state = EngineState.Recording;
            _lastError = null;
        }
        catch (Exception ex)
        {
            recorder?.Dispose();
            if (session is not null)
            {
                SessionStore.Delete(session);
            }

            _lastStartFailure = _time.GetLocalNow();
            _lastError = $"Could not start recording: {ex.Message}";
            Log.Error("Could not start recording.", ex);
        }
    }
}
```

- La **guarda** es el único lugar que impone "nunca grabar mientras está en pausa, mientras ya se está grabando una, o
  mientras el usuario dijo que no se grabara esta reunión". Todos los caminos de inicio pasan por ella
  (`StartMeetingSession` es un wrapper de una línea que pasa la app y los ids de micrófono y de salida del tracker; la
  salida mediante `AppOutput`, más abajo).
- `_store.Create` crea la carpeta (`20261205-140000-ms-teams`) y guarda `session.json` con estado `Recording` **antes**
  de que arranque el grabador, de modo que un fallo durante el inicio deja una sesión recuperable.
- `recorder.Start` devuelve los archivos de pista que va a escribir (`me.wav`, y `others.wav` salvo que el audio del
  sistema esté desactivado o falte el loopback); se guardan en la sesión.
- Ante cualquier fallo, la sesión a medio hacer se borra, el grabador se libera y `_lastStartFailure` arma el reintento
  de 30 s. `_lastError` se muestra en el dashboard y en el icono junto al reloj. Prueba:
  `RecordingEngineLifecycleTests.Recorder_failures_are_reported_without_crashing`.

### `FollowDevices`

```csharp
private void FollowDevices(string? micDeviceId, string? outputDeviceId)
{
    lock (_gate)
    {
        if (_recorder is null)
        {
            return;
        }

        if (micDeviceId is not null && !string.Equals(_micDeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _micDeviceId = micDeviceId;
            try
            {
                _recorder.SwitchMicrophone(micDeviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new microphone.", ex);
            }
        }

        if (outputDeviceId is not null && !string.Equals(_outputDeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _outputDeviceId = outputDeviceId;
            try
            {
                _recorder.SwitchOutput(outputDeviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new output.", ex);
            }
        }
    }
}
```

Cuando la app de reuniones se pasa a otro micrófono (se conecta un headset) o suena en otra salida (el usuario elige el
headset en Teams), el tracker informa su nuevo id de dispositivo (`CurrentDeviceId`, `CurrentOutputDeviceId`). La salida
llega a `FollowDevices` (y a `StartSession`) solo mediante `AppOutput`:

```csharp
private string? AppOutput(MicActivityTracker tracker) =>
    _options.Audio.FollowAppOutput ? tracker.CurrentOutputDeviceId : null;
```

Se lee en cada consulta, así que activar o desactivar `Audio.FollowAppOutput` se aplica desde ese momento; null graba la
salida predeterminada de Windows, como siempre (desactivado por defecto). Cada uno se trata por separado: si se conoce y difiere de `_micDeviceId` / `_outputDeviceId` (sin distinguir mayúsculas y minúsculas), el
motor llama a `_recorder.SwitchMicrophone` / `_recorder.SwitchOutput` dentro de la misma sesión (seguimiento del micrófono:
commit `0d850aa`). Un fallo solo se registra en el log: la reunión continúa con el dispositivo antiguo. Pruebas:
`RecordingEngineMicrophoneTests` (`Follows_the_meeting_app_to_another_microphone_without_a_new_session`,
`Follows_the_meeting_app_to_another_output_without_a_new_session` con la opción activada,
`By_default_the_other_participants_come_from_the_Windows_default_output_as_always` con ella desactivada).

### `SampleTitle`

```csharp
private void SampleTitle(DateTimeOffset now, MicUsage? app)
{
    if (_titles.Read(now, app) is not { } titles)
    {
        return;
    }

    lock (_gate)
    {
        if (_current is not { } session || titles.Count == 0)
        {
            return;
        }

        var best = _titles.Add(titles);
        if (best != session.Title)
        {
            session.Title = best;
            _store.Save(session);
            Log.Info($"Meeting name from the {app!.AppName} window: {best}.");
        }
    }
}
```

`_titles.Read` se ejecuta **fuera** del lock: leer los títulos de las ventanas llama a Win32 y puede ser lento; el lock
solo se mantiene para actualizar la sesión. El mejor nombre se guarda en `session.json` de inmediato, así que un fallo
lo conserva. Cómo se reconocen los títulos (Teams, Meet, pestañas del navegador) está en [Core: detección](core-detection.md).

### `TranscribeWhileRecording`: la pasada en vivo

```csharp
private void TranscribeWhileRecording()
{
    lock (_gate)
    {
        if (!_options.Transcription.Enabled || _current is null || _transcribingSession is not null || _waiting.Count > 0)
        {
            return;
        }

        var session = _current;
        var pace = CompanionPace(session);
        var recorded = _recorder?.Elapsed ?? TimeSpan.Zero;
        if ((pace is null && !_options.Transcription.WhileRecording) || recorded < (pace?.FirstPass ?? LivePassInterval))
        {
            return;
        }

        var live = _live ??= new LiveTranscription(
            session,
            _transcriberFactory,
            _transcriber.CreateLiveDiarizer,
            () => _transcriber.DiarizationPaths(session),
            Companion is null ? null : kind => kind == Audio.TrackKind.Me ? _options.Output.MeLabel : _options.Output.OthersLabel,
            Companion is null ? null : OnLivePass);
        var interval = pace?.Interval ?? LivePassInterval;
        if (live.LastPass is not { } last || recorded - last >= interval)
        {
            // The speakers are told apart at the usual pace whatever the pace of the passes (it runs on the processor).
            var diarize = live.LastDiarization is not { } told || recorded - told >= LivePassInterval;
            live.TryStartPass(recorded, pace?.Margin, diarize);
        }
    }
}
```

Condiciones para ejecutar una pasada (commit `8679dc9`, refinado por `e3d025d`):

- la transcripción está activada (el modo solo grabar nunca debe cargar Whisper);
- se está grabando una reunión;
- **no se está transcribiendo ni esperando nada más**: solo hay un modelo Whisper cargado a la vez (la VRAM es
  limitada), y las reuniones terminadas tienen prioridad;
- `WhileRecording` está activado, **o** el compañero pidió un ritmo (la detección de tareas necesita las pasadas en
  vivo incluso cuando el usuario las desactivó);
- se grabó al menos `LivePassInterval` (2 min), o el `FirstPass` del compañero: una reunión corta sale más barata de
  transcribir al final.

`_live ??=` crea la `LiveTranscription` de forma diferida, una vez por reunión (`StopLive` la vuelve a poner a null).
La primera pasada se ejecuta de inmediato (`LastPass` es null); las siguientes, cada 2 minutos de tiempo *grabado*, o
cada `pace.Interval`. Con un ritmo, cada pasada deja fuera solo `pace.Margin` al final de las pistas en lugar de 30 s.
La diarización mantiene su propio ritmo de 2 minutos: una pasada solo diariza cuando `LastDiarization` tiene 2 minutos.
Con un compañero, la transcripción en vivo recibe además las etiquetas de las dos pistas y `OnLivePass` (ver abajo).
`TryStartPass` retorna inmediatamente: la pasada se ejecuta en el thread pool, así que el bucle de sondeo nunca espera
a Whisper.

### El compañero (`Companion`, `MeetingCompanion.cs`)

`public IMeetingCompanion? Companion { get; init; }`, definido una vez por `RunCommand` (el `TaskDetector`).
[`MeetingCompanion.cs`](../../../../src/Earshot.Core/Pipeline/MeetingCompanion.cs) contiene tres tipos:

| Tipo | Qué es |
|---|---|
| `IMeetingCompanion` | `Pace(session)`, `OnLivePass(session, transcript)`, `OnRecordingEnded(session, discarded)`, `OnTranscribedAsync(session, transcriptPath, token)`. |
| `LivePace(Interval, FirstPass, Margin)` | Cómo quiere el compañero que se transcriba la reunión mientras transcurre: una pasada cada `Interval`, la primera cuando se grabó `FirstPass`, dejando fuera solo `Margin`. La detección de tareas responde `LivePace(15 s, 15 s, 3 s)` por defecto (`TaskDetection.IntervalSeconds`, `TaskDetection.FastMargin`). |
| `LiveTranscript(Covered, Segments)` | Lo que una pasada en vivo transcribió hasta ahora: hasta dónde, y las líneas de las dos pistas unidas. `LiveTranscript.Empty` antes de la primera pasada. |

Cada llamada está envuelta para que el compañero nunca pueda detener la grabación ni la transcripción:

| Momento del motor | Llamada | Si falla |
|---|---|---|
| Cada sondeo, en `TranscribeWhileRecording` | `CompanionPace(session)` → `Companion?.Pace(session)` | En el log ("Live transcription pace unavailable"); `null`, así que el ritmo propio del motor. |
| Terminó una pasada en vivo (thread del worker) | `LiveTranscription` llama a `OnLivePass` → `Companion?.OnLivePass` | En el log, por `LiveTranscription.Notify`. |
| La grabación se detuvo: `Finish` (conservada o demasiado corta) y `DiscardCurrentSession` | `TellRecordingEnded(session, discarded)` | En el log ("Could not tell that … ended"). |
| Transcripción escrita, en `WorkerLoopAsync` | `_ = TellTranscribedAsync(companion, session, written, token)`, **sin await** | En el log ("Could not finish following …"); la cancelación se ignora. |

El ritmo rápido solo cambia *cuándo* se transcriben los fragmentos; la transcripción final es la misma. Lo que el
detector hace con estas llamadas está en [Core: detección de tareas](core-task-detection.md).

### `StopLive`, `ReleaseLive`, `WaitForLive`

```csharp
private Task StopLive()
{
    lock (_gate)
    {
        if (_live is { } live)
        {
            _live = null;
            _liveStopping = Task.Run(live.StopAsync);
            _liveReleased = _liveStopping.ContinueWith(_ => live.Diarizing, TaskScheduler.Default).Unwrap();
        }

        return _liveStopping;
    }
}
```

Dos tasks, porque una transcripción en vivo tiene dos tipos de recursos (commit `5ca507b`):

- `_liveStopping` se completa cuando **la pasada de Whisper se cancela y el modelo se descarga**. El worker la espera
  antes de la transcripción final (un modelo a la vez).
- `_liveReleased` se completa cuando, además, la **ventana de diarización** que pueda estar ejecutándose ha terminado.
  Una ventana no se puede cancelar (sherpa-onnx no tiene punto de cancelación), así que se la deja terminar; la
  diarización final la espera y reutiliza su resultado en caché. `ContinueWith(...).Unwrap()` convierte "una task que
  devuelve la task `Diarizing`" en una sola task que se completa cuando lo hace `Diarizing`.

`ReleaseLive()` devuelve ambas. `WaitForLive(task, timeout)` bloquea (30 s por defecto) y se traga la
`AggregateException` que lanzaría una task fallida: esperar es una cortesía, nunca un motivo para fallar.

| Quién llama | Espera a | Por qué |
|---|---|---|
| `EndSession(discardIfShort: true)` | `Stopped` (30 s) | La reunión puede borrarse por demasiado corta: Whisper tiene que soltar antes sus archivos. |
| `EndSessionAt` (suspensión, `Trigger.CutAfterRelease`) | `Stopped` (30 s) | Igual que arriba. Las pistas se cortan después, en la cola. |
| `DiscardCurrentSession` | `Stopped`, y vuelve a borrar después de `Released` | Los archivos se borran ahora; una ventana que todavía se está diarizando mantiene la pista abierta y luego guarda su caché, así que la carpeta se borra una vez más cuando termina. |
| `TranscribeQueuedAsync` | `StopLive()` (await) | Un modelo Whisper a la vez. |
| `TranscribeQueuedAsync`, una sesión con `CutTo` | `Released` (3 min, await) | Cortar las pistas requiere tenerlas en exclusiva, así que también espera a una ventana de diarización (`WaitForTracksAsync`). |

> ⚠️ **Cuidado.** Las tres primeras esperas son síncronas (`Task.Wait`) y ocurren en el thread del bucle de sondeo,
> así que son cortas. La larga (una ventana de diarización, hasta 3 minutos) está en la cola: mientras tanto se detecta
> la reunión siguiente (prueba `The_next_meeting_is_recorded_while_the_one_before_waits_to_be_cut`).

### Suspensión e hibernación

Cuando Windows se suspende, el proceso se congela. Sin embargo, el reloj del grabador se basa en la hora real, así que
al despertar **rellena las pistas con silencio durante toda la pausa**, y la reunión terminaría a la hora de despertar
(o a la mañana siguiente). El commit `d6fa32d` lo arregló con tres métodos:

```csharp
private void RememberTick(DateTimeOffset now)
{
    lock (_gate)
    {
        _lastTick = now;
        _lastTickElapsed = _recorder?.Elapsed ?? TimeSpan.Zero;
    }
}

private void EndSessionAfterSleep(DateTimeOffset now)
{
    DateTimeOffset lastTick;
    TimeSpan recorded;
    lock (_gate)
    {
        if (_lastTick is not { } last || now - last < SleepGapThreshold || _current is null)
        {
            return;
        }

        lastTick = last;
        recorded = _lastTickElapsed;
    }

    Log.Info($"No check for {(now - lastTick).TotalMinutes:0.#} min (the computer slept or Earshot was paused): the meeting ends at {lastTick:HH:mm:ss}; if the microphone is still in use, a new one starts now.");
    EndSessionAt(lastTick, recorded);
}
```

- Al final de cada tic, `RememberTick` guarda la hora y cuánto se había grabado.
- Al principio del tic siguiente, si pasaron más de 60 s (un hueco normal es de 2 s), el equipo se suspendió. La
  reunión **termina en el último tic**, y sus pistas **se cortan a la duración grabada en ese momento**.

```csharp
private void EndSessionAt(DateTimeOffset endedAt, TimeSpan recorded)
{
    if (DetachCurrent() is not { } session)
    {
        return;
    }

    session.EndedAt = endedAt;
    session.CutTo = recorded;
    var (stopped, _) = ReleaseLive();

    // The meeting may be deleted: let the live transcription let go of its files first.
    WaitForLive(stopped);
    Finish(session, discardIfShort: true);
}
```

El mismo tic llama después a `tracker.Update`: la app de reuniones sigue teniendo el micrófono, el tracker dice `None`,
`_current` ahora es null, y el caso "empezar de nuevo" abre una sesión nueva. El README describe el resultado ("a new
one starts on wake-up if the call is still going").

```mermaid
sequenceDiagram
    participant Loop as Bucle de sondeo
    participant Rec as Grabador
    participant Disk as Carpeta de la sesión
    Loop->>Loop: tic a las 14:20:00, RememberTick(grabado 20:00)
    Note over Loop,Rec: Tapa cerrada 45 min: proceso congelado
    Loop->>Loop: tic a las 15:05:02: hueco > 60 s
    Loop->>Rec: DetachCurrent (Stop, Dispose)
    Loop->>Disk: EndedAt = 14:20:00, CutTo = 20:00 (la cola recorta las pistas)
    Loop->>Loop: Finish -> cola de transcripción
    Loop->>Loop: tracker.Update: la app sigue con el micrófono, None
    Loop->>Rec: StartSession: nueva reunión desde las 15:05:02
```

*(Los tiempos son ilustrativos.)* Prueba: `RecordingEnginePauseTests.Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it`
usa un reloj `JumpingTime` cuyo `Offset` salta 45 minutos.

### Terminar una reunión: `EndSession`, `DetachCurrent`, `Finish`

```csharp
private void EndSession(bool discardIfShort)
{
    if (DetachCurrent() is not { } session)
    {
        return;
    }

    session.EndedAt = _time.GetLocalNow();
    var (stopped, _) = ReleaseLive();
    if (discardIfShort && !stopped.IsCompleted)
    {
        // The meeting may be deleted: let the live transcription let go of its files first.
        WaitForLive(stopped);
    }

    Finish(session, discardIfShort);
}
```

`DetachCurrent` es el **único** lugar que le quita la sesión al motor, bajo `_gate`. Detiene el grabador (un error se
registra en el log, nunca se lanza), siempre lo libera (`finally`), vacía `_recorder`, `_current`, `_micDeviceId`,
`_outputDeviceId`, y pasa el estado de `Recording` de vuelta a `Listening` (pero deja `Paused` como está). Como es
atómico, dos llamadas que compiten (el bucle de sondeo terminando una reunión mientras el icono junto al reloj la descarta) no pueden obtener las
dos la sesión: la segunda recibe null y no hace nada.

`Finish` decide el destino de la sesión:

```csharp
private void Finish(SessionInfo session, bool discardIfShort)
{
    if (discardIfShort && session.Screenshots.Count == 0 && session.Duration < TimeSpan.FromSeconds(_options.Trigger.MinSessionSeconds))
    {
        Log.Info($"Session {session.Id} lasted {session.Duration.TotalSeconds:0}s (< {_options.Trigger.MinSessionSeconds}s): discarded.");
        TellRecordingEnded(session, discarded: true);
        SessionStore.Delete(session);
        return;
    }

    TellRecordingEnded(session, discarded: false);
    RequeuePending(session);
}
```

Una sesión más corta que `MinSessionSeconds` (60 s) se borra, **salvo que tenga capturas de pantalla**: el usuario las
pidió, así que es una reunión (commit `98a8412`). Todo lo demás se marca `Pending`, se guarda y se encola.
En los dos casos se avisa antes al compañero (`TellRecordingEnded`, ver [El compañero](#el-compañero-companion-meetingcompanioncs)).

```mermaid
sequenceDiagram
    participant Loop as Bucle de sondeo
    participant Eng as RecordingEngine
    participant Live as LiveTranscription
    participant Store as SessionStore
    participant W as Worker
    participant ST as SessionTranscriber
    Loop->>Eng: el tracker dice Ended
    Eng->>Eng: DetachCurrent (grabador detenido)
    Eng->>Live: StopLive (cancela la pasada, descarga el modelo)
    Eng->>Eng: Finish: ¿suficientemente larga?
    Eng->>Store: Status = Pending, Save
    Eng->>W: Channel.TryWrite(session)
    W->>Eng: BeginTranscribing
    W->>Live: await StopLive (ya detenida)
    W->>ST: TranscribeAsync(progress)
    ST->>Store: Transcribing, Attempts++
    ST-->>W: ruta de la transcripción (Done)
    W->>W: evento TranscriptWritten, SessionHook (sin await)
    W->>W: detalles (si Details.Generate)
```

### Descartar: `DiscardCurrent` y `DiscardCurrentSession`

"Don't record this meeting" (icono junto al reloj, `earshot skip`, la app) llama a `DiscardCurrent`:

```csharp
public bool DiscardCurrent()
{
    lock (_gate)
    {
        if (_current is null)
        {
            return false;
        }

        if (!_current.Continuous)
        {
            _skipCurrentMeeting = true;
        }
    }

    DiscardCurrentSession();
    return true;
}
```

- `_skipCurrentMeeting = true` bloquea `StartSession` hasta que el tracker diga que la reunión terminó o cambió; si no,
  el caso "empezar de nuevo" reiniciaría la grabación 2 segundos después, ya que la app sigue teniendo el micrófono. En
  el modo continuo no hay una "reunión" que saltar, así que el siguiente fragmento empieza de inmediato.
- `DiscardCurrentSession` desconecta la sesión, espera a que Whisper suelte, avisa al compañero
  (`TellRecordingEnded(session, discarded: true)`: la detección de tareas olvida la reunión), borra las capturas de pantalla (ya viven
  en la carpeta de transcripciones) y la carpeta reservada vacía (`DeleteScreenshots`), después la carpeta de la
  sesión, y programa un segundo borrado después de una ventana de diarización en curso (que de otro modo volvería a
  crear su archivo de caché en la carpeta).

El valor de retorno (`false` cuando no se estaba grabando nada) permite que `earshot skip` diga "nothing to skip".
Prueba: `RecordingEnginePauseTests.Discarding_deletes_the_meeting_and_records_nothing_until_the_next_one`.

### La pausa (`RecordingEngine.Pause.cs`)

El commit `f13cf13` añadió "Pause recording for 1 hour" al icono junto al reloj y `earshot pause` / `resume`.

```csharp
public void Pause(TimeSpan duration) => PauseUntil(_time.GetLocalNow() + duration, save: true);

private void PauseUntil(DateTimeOffset until, bool save)
{
    lock (_gate)
    {
        _pausedUntil = until;
    }

    EndSession(discardIfShort: true);
    SetState(EngineState.Paused);
    if (save)
    {
        SavePause();
    }

    Log.Info($"Recording paused until {until:HH:mm}.");
}
```

1. `_pausedUntil` se define **primero**, bajo el lock: desde ese momento `StartSession` se niega a empezar, así que el
   bucle de sondeo no puede colar una sesión nueva entre las dos líneas siguientes.
2. La reunión que se está grabando termina normalmente y **se transcribe** (salvo que sea más corta que
   `MinSessionSeconds` sin capturas de pantalla, como cualquier reunión que termina).
3. Estado `Paused`; se guarda `pause.json` (`SavePause` escribe `_pausedUntil`, o borra el archivo cuando es null).

`Resume()` vacía `_pausedUntil`, pasa de `Paused` a `Listening` y guarda (borra `pause.json`). El siguiente sondeo
empieza a grabar la reunión que sigue teniendo el micrófono, a través del caso "empezar de nuevo".
`EndPauseWhenDue(now)` llama a `Resume()` cuando se acaba el tiempo.

**Entre procesos y reinicios**, la fuente de verdad es `pause.json`:

```csharp
public void ApplySavedPause()
{
    if (_stateDirectory is null)
    {
        return;
    }

    var until = PauseState.Read(_stateDirectory);
    if (until is { } value && value > _time.GetLocalNow())
    {
        DateTimeOffset? current;
        lock (_gate)
        {
            current = _pausedUntil;
        }

        if (current != value)
        {
            PauseUntil(value, save: false);
        }
    }
    else
    {
        Resume();
        PauseState.Clear(_stateDirectory);
    }
}
```

Se ejecuta al arrancar (`RunAsync`) y cada vez que otro proceso señala el evento con nombre de "recarga de pausa"
(`EngineControl.ListenForPauseReload(engine.ApplySavedPause)` en `RunCommand`). `earshot pause` y el
`EngineClient.Pause` de la app escriben `pause.json` y luego señalan; `earshot resume` lo borra y señala. Una fecha
futura en el archivo significa "estar en pausa hasta entonces" (`save: false`: el archivo ya lo dice); una fecha
ausente o pasada significa "reanudar" (y se elimina un archivo obsoleto). Prueba:
`RecordingEnginePauseTests.Pausing_keeps_what_was_recorded_and_records_nothing_until_resumed` arranca un segundo motor
sobre la misma carpeta de estado y comprueba que sigue en pausa.

### La cola de transcripción (`RecordingEngine.Queue.cs`)

> 📖 [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md) explica `Channel<T>` desde cero.

#### `RecoverUnfinished` y `LastWrite`

```csharp
private void RecoverUnfinished()
{
    foreach (var session in _store.FindUnfinished())
    {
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

        if (session.Status == SessionStatus.Recording)
        {
            // The process died mid-recording: the audio up to that point is on disk.
            session.EndedAt ??= LastWrite(session);
        }

        Log.Info($"Resuming unfinished session {session.Id}.");
        RequeuePending(session);
    }
}
```

- `FindUnfinished` devuelve las sesiones en `Recording`, `Pending` o `Transcribing`, de la más antigua a la más reciente.
- **La protección contra el bucle de fallos** (commit `1faac82`): una sesión encontrada en `Transcribing` significa que
  Earshot murió *mientras la transcribía*. `Attempts` se incrementó al principio de ese intento y nunca se decrementó,
  así que un fallo cuenta como un intento. Después de 3 muertes así, la sesión se marca `Failed` en lugar de
  reintentarse en cada arranque (si no, una pista corrupta que hace fallar la biblioteca nativa de Whisper haría fallar
  a Earshot para siempre).
- Una sesión todavía en `Recording` significa que Earshot murió en mitad de una reunión: los WAVs están en disco (se
  escriben de forma segura ante fallos, ver [Core: audio](core-audio.md)), y la hora de fin se toma de la hora de última
  escritura del WAV más reciente (`LastWrite`), o de la hora de inicio si no hay ninguno.

#### `RequeuePending` y `Enqueue`

```csharp
private void RequeuePending(SessionInfo session)
{
    session.Status = SessionStatus.Pending;
    _store.Save(session);
    Enqueue(session);
}

private void Enqueue(SessionInfo session)
{
    lock (_gate)
    {
        _waiting.Add(session);
    }

    if (!_queue.Writer.TryWrite(session))
    {
        lock (_gate)
        {
            _waiting.Remove(session);
        }
    }
}
```

**Primero guardar, después encolar**: si Earshot muere justo después, la sesión está `Pending` en disco y se recupera.
`_waiting` se añade *antes* de `TryWrite` para que el worker (que quita de `_waiting` cuando toma un elemento) nunca
quite algo que todavía no se añadió. `TryWrite` en un canal sin límite solo falla cuando el canal se completó
(apagado); entonces el espejo se deshace y la sesión simplemente se queda `Pending` en disco.

#### `WorkerLoopAsync`

```csharp
private async Task WorkerLoopAsync(CancellationToken cancellationToken)
{
    await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
    {
        lock (_gate)
        {
            _waiting.Remove(session);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            continue; // stays Pending on disk; resumed on next start
        }

        var written = await TranscribeQueuedAsync(session, cancellationToken);
        if (written is not null && Companion is { } companion)
        {
            _ = TellTranscribedAsync(companion, session, written, cancellationToken);
        }

        if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
        {
            await WriteDetailsAsync(written, cancellationToken);
        }
    }
}
```

- `TellTranscribedAsync` se ejecuta **junto a** la cola (`_ =`, nunca con await): la lectura final de la transcripción
  que hace la detección de tareas puede llamar a un modelo de lenguaje, y la siguiente reunión no debe esperarla.
  Registra un fallo en el log e ignora una cancelación.
- `ReadAllAsync(CancellationToken.None)` lee hasta que el canal está **completado y vacío**; no está atado al token de
  apagado, así que el bucle solo termina después de que `RunAsync` llamara a `TryComplete()`.
- Después del apagado, los elementos restantes se vacían sin trabajo (`continue`): están `Pending` en disco.
- Una reunión a la vez: el siguiente elemento solo se lee después de que terminen `TranscribeQueuedAsync` y los
  detalles. Los detalles se ejecutan en la misma cola "so meetings are handled one at a time" (el comentario de
  `DescribeAsync`; commit `db5b6a5`). Por construcción, el modelo de lenguaje de los detalles nunca se ejecuta al mismo
  tiempo que una transcripción Whisper encolada (una pasada en vivo de la reunión que se está grabando sí puede). El
  modelo de la detección de tareas está fuera de la cola y puede ejecutarse junto a los dos.

#### `TranscribeQueuedAsync`

```csharp
private async Task<string?> TranscribeQueuedAsync(SessionInfo session, CancellationToken cancellationToken)
{
    string? written = null;
    BeginTranscribing(session);
    try
    {
        // One model at a time: stop transcribing the meeting being recorded (it resumes afterwards).
        await StopLive();
        if (session.CutTo is not null)
        {
            await WaitForTracksAsync(cancellationToken);
        }

        var path = await _transcriber.TranscribeAsync(
            session, writeWhenEmpty: !session.Continuous, new InlineProgress<TranscriptionProgress>(OnProgress), cancellationToken);
        if (path is not null)
        {
            written = path;
            lock (_gate)
            {
                _lastTranscript = path;
            }

            TranscriptWritten?.Invoke(path);
        }

        if (path is not null || !_options.Transcription.Enabled)
        {
            _ = SessionHook.RunAsync(_options.Output.OnSessionComplete, session, path, CancellationToken.None);
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
        RecordFailure(session, ex, cancellationToken);
    }
    finally
    {
        EndTranscribing();
    }

    return written;
}
```

- `BeginTranscribing` define `_transcribingSession` (para que `IsBusy` sea true y `TranscribeWhileRecording` se quede
  desactivado) y reinicia la fase.
- `await StopLive()`: si la reunión que se está grabando *ahora* tiene una pasada en vivo, se detiene y su modelo se
  descarga antes de cargar el modelo de la reunión encolada. El bucle de sondeo vuelve a arrancar la pasada en vivo
  cuando la cola vuelve a estar vacía; gracias a las cachés no se pierde nada de lo hecho.
- `writeWhenEmpty: !session.Continuous`: una reunión real siempre recibe un archivo ("_No speech detected._"), un
  fragmento continuo silencioso no recibe ninguno.
- `InlineProgress` (no `Progress<T>`) para que los informes de fase lleguen en orden (ver
  [`InlineProgress`](#inlineprogresst)).
- `TranscriptWritten` es un evento de C# que se dispara después de escribir un archivo. Solo el arnés de pruebas se
  suscribe a él.
- **El hook** se ejecuta cuando se escribió una transcripción, o cuando la transcripción está desactivada (solo grabar:
  el audio se guardó). *No se espera* (`_ =`): un comando lento no debe retener la cola. Recibe `CancellationToken.None`
  para que tampoco lo corte el apagado de Earshot.
- `OperationCanceledException` se traga: apagado. El transcriptor ya devolvió la sesión a `Pending`.
- Cualquier otra excepción va a `RecordFailure`.

#### Fallos: `RecordFailure`, `RetryLaterAsync`

`SessionTranscriber` ya decidió el estado antes de lanzar la excepción: `Pending` si quedan intentos, `Failed` en el
tercer intento (`SessionStore.MaxAttempts = 3`). El motor solo reacciona:

```csharp
private void RecordFailure(SessionInfo session, Exception ex, CancellationToken cancellationToken)
{
    lock (_gate)
    {
        if (session.Status == SessionStatus.Failed)
        {
            _failed.RemoveAll(s => s.Id == session.Id);
            _failed.Add(session);
            _lastError = $"Could not transcribe the meeting of {session.StartedAt:dd/MM HH:mm} ({session.App}) after {session.Attempts} attempts: {ex.Message.TrimEnd('.')}. " +
                         "Its audio is kept: retry from the tray menu or with 'earshot retry'.";
        }
        else
        {
            _lastError = $"Transcription failed for {session.Id} (attempt {session.Attempts}, trying again shortly): {ex.Message}";
        }
    }

    if (session.Status == SessionStatus.Pending)
    {
        _ = RetryLaterAsync(session, cancellationToken);
    }
}

private async Task RetryLaterAsync(SessionInfo session, CancellationToken cancellationToken)
{
    try
    {
        await Task.Delay(RetryDelay, _time, cancellationToken);
        Enqueue(session);
    }
    catch (OperationCanceledException)
    {
    }
}
```

Un intento fallido se vuelve a encolar después de 30 s (en segundo plano, así que la cola sigue con la siguiente
reunión). Un tercer fallo pone la reunión en `_failed`: el icono junto al reloj muestra una notificación y "Retry failed
transcriptions (N)"; la retención nunca borra su audio (ver [Core: retención](core-retention.md)).

#### `RetryFailed`

```csharp
public int RetryFailed()
{
    var failed = _store.FindFailed();
    lock (_gate)
    {
        _failed.Clear();
        if (failed.Count > 0)
        {
            _lastError = null;
        }
    }

    foreach (var session in failed)
    {
        session.Attempts = 0;
        session.Error = null;
        Log.Info($"Retrying the transcription of {session.Id}.");
        RequeuePending(session);
    }

    return failed.Count;
}
```

Lee las sesiones fallidas **del disco** (de modo que se incluyen las que marcó como fallidas una ejecución anterior), le
da a cada una tres intentos nuevos y la encola. Lo llaman el icono junto al reloj, el listener de IPC (`earshot retry`
mientras Earshot se ejecuta) y la app. Prueba: `RecordingEngineRetryTests.Retrying_transcribes_failed_meetings_again`
(también comprueba que una segunda llamada devuelve 0).

#### Progreso: `BeginTranscribing`, `OnProgress`, `EndTranscribing`

`OnProgress` guarda el último `TranscriptionProgress` y, cuando **cambia la fase**, la hora en que cambió
(`_phaseStartedAt`, en UTC). El dashboard estima el "tiempo restante" a partir de cuánto tiempo lleva la fase actual y de
cuánto ha avanzado (`QueueEntry.Remaining`). `EndTranscribing` vacía los tres campos en `finally`.

#### Detalles: `WriteDetailsAsync` y `DescribeAsync`

Después de una transcripción, cuando `Details.Generate` está activado, se ejecuta `_describe(transcriptPath, token)`. El
valor por defecto, `DescribeAsync`, primero pregunta a `DetailsGenerator.Problem(_options)` (falta el modelo, no hay
clave de API...) y solo registra un aviso si falta algo; si no, llama a `DetailsGenerator.DescribeAllAsync` para esa
transcripción. `WriteDetailsAsync` registra cualquier fallo y deja que la cola siga (prueba:
`RecordingEngineHandOffTests.Writes_the_meetings_details_after_its_transcript_when_asked`, cuyo fake lanza una excepción
en la segunda reunión). Cómo se generan los detalles está en [Core: detalles](core-details.md).

### Threads y el lock (Por dentro del motor)

| Código | Se ejecuta en |
|---|---|
| `MicActivityLoopAsync` / `ContinuousLoopAsync` | Un thread del thread pool, reanudado después de cada `WaitForNextTickAsync`. Nunca dos tics a la vez. |
| `WorkerLoopAsync` | Otro flujo del thread pool (`Task.Run`). |
| Pasadas y diarización de `LiveTranscription` | Sus propios `Task.Run`. |
| `Companion.OnLivePass`, `TellTranscribedAsync` | El thread de la pasada en vivo (el compañero lanza su propia task y retorna); un flujo junto al worker, nunca con await. |
| `Companion.Pace`, `TellRecordingEnded` | El bucle de sondeo (`Pace` bajo `_gate`, así que debe ser rápido), o quien descarte la reunión. |
| `Pause`, `DiscardCurrent`, `RetryFailed`, `SaveScreenshot` | El thread que los llame: el `Task.Run` del icono junto al reloj, un thread de listener de IPC, el thread del atajo de teclado. |
| `Status`, `IsBusy` | El publicador del estado (cada segundo) y el bucle de actualización. |

Todos los campos compartidos se leen y escriben bajo `_gate` (un `System.Threading.Lock` de .NET 9+; `lock (_gate)`
sobre él se compila a su eficiente `EnterScope`). El trabajo lento (lecturas de ventanas Win32, Whisper, borrado de
archivos de una reunión descartada) se hace **fuera** del lock, así que el estado nunca se congela mucho tiempo. El
lock nunca se mantiene durante un await (C# prohíbe `await` dentro de `lock`).

## `SessionStatus` (enum), `SessionInfo`, `SessionTrack`, `SessionScreenshot`

[`SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs).

`SessionStatus`: `Recording`, `Pending`, `Transcribing`, `Done`, `Failed` (diagrama de arriba). Se serializa como
cadena (`[JsonConverter(typeof(JsonStringEnumConverter<SessionStatus>))]`) para que el archivo siga siendo legible y
reordenar el enum nunca corrompa archivos antiguos.

`SessionInfo` es una grabación, guardada como `session.json` en su carpeta. Un archivo se ve así (forma tomada del
código, valores *ilustrativos*; los nombres de propiedad están en PascalCase porque `ConfigStore.JsonOptions` no tiene
política de nombres):

```json
{
  "Id": "20261205-140000-ms-teams",
  "App": "ms-teams",
  "Title": "Sprint Review",
  "StartedAt": "2026-12-05T14:00:00-03:00",
  "EndedAt": "2026-12-05T14:42:10-03:00",
  "CutTo": null,
  "Status": "Done",
  "Attempts": 1,
  "Continuous": false,
  "Tracks": [
    { "Kind": "Me", "FileName": "me.wav" },
    { "Kind": "Others", "FileName": "others.wav" }
  ],
  "Screenshots": [],
  "OutputBase": null,
  "TranscriptPath": "C:\\Users\\you\\Documents\\Earshot\\Transcripts\\2026-12-05\\1400-ms-teams-sprint-review.md",
  "Error": null
}
```

| Miembro | Notas |
|---|---|
| `Id`, `App`, `StartedAt`, `Continuous` | `init`: fijados al crearse. |
| `Title` | Nombre de la reunión tomado de la ventana, o null. |
| `EndedAt` | Null mientras se graba. |
| `CutTo` | Cuánto de las pistas es la reunión, o null (todo). Se guarda, así que una reunión se recorta aunque Earshot se reinicie antes de transcribirla. |
| `Status`, `Attempts`, `Error` | Estado de la cola. |
| `Tracks` | `SessionTrack(Kind, FileName)`: `TrackKind.Me` / `Others` y el nombre del WAV. |
| `Screenshots` | `SessionScreenshot(Offset, FileName, Window)`. |
| `OutputBase` | La ruta de la transcripción *sin extensión*, reservada por la primera captura de pantalla (ver `SessionStore.AddScreenshot`). |
| `TranscriptPath` | Dónde se escribió la transcripción. |
| `Directory` | `[JsonIgnore]`: se define al cargar, así que mover la carpeta (`recordings move`) no requiere reescribir nada. |
| `Duration` | `[JsonIgnore]`: `(EndedAt ?? Now) - StartedAt` — crece mientras se graba. Se usa para la comprobación de "demasiado corta". |
| `RecordedLength` | `[JsonIgnore]`: `(EndedAt ?? StartedAt) - StartedAt` — cero mientras se graba (commit `37bc899`), se usa para las entradas de la cola y de fallidas. |
| `TrackPath(track)` | `Path.Combine(Directory, track.FileName)` (commit `ced072a`: "a session says where each of its tracks is"). |

`SessionScreenshot.FullPath(session)` maneja el historial: desde el commit `98a8412` el `FileName` es una ruta completa
en la carpeta de transcripciones; las sesiones grabadas por la 0.1.10 tenían un nombre relativo a la carpeta de la
sesión, y `Path.IsPathRooted` las distingue (prueba `SessionStoreTests.Screenshots_saved_by_0_1_10_are_relative_to_the_session`).

## `SessionStore`

La carpeta de todas las sesiones (`Output.AudioDir`). Constantes: `FileName = "session.json"`, `MaxAttempts = 3`.

| Método | Qué hace |
|---|---|
| `Create(app, startedAt, continuous)` | Id = `yyyyMMdd-HHmmss-<app>` (la app pasa por `FileNameTemplate.SanitizeSegment`), carpeta única (`-2`, `-3`... si hay choque), estado `Recording`, guardada de inmediato. |
| `Save(session)` | `SafeFile.WriteAllTextAtomic(session.json, ...)`: un lector (o un fallo) nunca ve medio archivo. Ver [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md). |
| `AddScreenshot(...)` | La primera llamada reserva `OutputBase` con `TranscriptWriter.ReserveBasePath` (para que las imágenes vayan directamente a `2026-12-02/1510-chrome/`), escribe `00-12-34.png` (con nombre único), lo registra y guarda. |
| `ScreenshotFileName(offset)` | `FormatTime(offset)` con `:` reemplazado por `-`: `00-12-34`. |
| `Load(directory)` | Lee `session.json`; null cuando falta o el JSON es inválido (una carpeta rota se ignora, no es fatal). Define `Directory`. |
| `FindUnfinished()` | `Recording`, `Pending`, `Transcribing`. |
| `FindFailed()` | `Failed`. |
| `All()` | Todas las sesiones que se pueden cargar, ordenadas por `StartedAt`. |
| `MoveAll(destination, progress)` | `earshot recordings move`: mueve todas las carpetas (renombra en la misma unidad; copia y borra entre unidades), vuelve a vincular la línea `audio:` de cada transcripción (`TranscriptWriter.RelinkAudio`). |
| `Delete(session)` | Borrado recursivo; los errores de E/S y de acceso se ignoran. |

## `SessionTranscriber`

[`SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs). Convierte una sesión terminada
en una transcripción. Lo usan el worker del motor, `earshot retry` en el propio proceso y `earshot record`.
`SessionTranscriber.For(options, store)` construye el de producción (Whisper + voces conocidas).

Parámetros del constructor (un primary constructor de C# 12): opciones, store, la factory del transcriptor y factories
opcionales de diarizador, voces y embedder (null = las de sherpa-onnx). Existen dos factories de diarizador: la normal y
una *en vivo* (`background: true`, menos threads de CPU, para que una llamada conserve su CPU).

Constantes: `JoinGap = 2 s` (las líneas del mismo hablante más cercanas que esto se unen), `TranscribeStep = 1`,
`DiarizeStep = 2`.

### `TranscribeAsync` línea a línea

```csharp
public async Task<string?> TranscribeAsync(SessionInfo session, bool writeWhenEmpty, IProgress<TranscriptionProgress>? progress, CancellationToken cancellationToken)
{
    session.Status = SessionStatus.Transcribing;
    session.Attempts++;
    session.Error = null;
    store.Save(session);
```

El intento se **cuenta y se guarda antes de cualquier trabajo**. Eso es lo que hace posible la protección contra el
bucle de fallos.

```csharp
    try
    {
        var tracks = session.Tracks.Where(t => File.Exists(session.TrackPath(t))).ToList();
        if (session.CutTo is { } length)
        {
            CutTracks(session, tracks, length);
        }

        if (!options.Transcription.Enabled)
        {
            SaveRecordingOnly(session, tracks, progress);
            return null;
        }
```

Con `CutTo` definido, `CutTracks` recorta antes cada pista a esa longitud (`WavFile.Truncate`); la que no se puede
recortar se registra en el log y se transcribe entera.

Solo las pistas cuyo archivo existe (se tolera que falte el loopback). El modo solo grabar (commit `8873025`) se salta
Whisper por completo: `SaveRecordingOnly` repara las cabeceras WAV, exporta `Output.TranscriptAudio` a la carpeta de la
sesión como `meeting.mp3` / `meeting.me.mp3`..., borra los WAVs cuando `KeepAudio` está desactivado **y** la
exportación produjo algo, y marca la sesión como `Done` sin transcripción.

```csharp
        var steps = DiarizationTargets(tracks).Count > 0 ? DiarizeStep : TranscribeStep;
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Transcribing, 0, TranscribeStep, steps));
        var (segments, runtime) = await TranscribeTracksAsync(session, tracks, steps, progress, cancellationToken);
```

El trabajo tiene 1 paso, o 2 cuando se va a diarizar alguna pista. `TranscribeTracksAsync` crea un transcriptor
(`using`, para que su modelo se libere al final) y, para cada pista: repara la cabecera WAV (un fallo deja mal los
campos de tamaño) y llama a `TranscribeTrackAsync(path, label, trackProgress, useCache: true, ...)`. La etiqueta es la
genérica: `Output.MeLabel` para el micrófono, `Output.OthersLabel` para el loopback. `useCache: true` es lo que
reutiliza los fragmentos de las pasadas en vivo. Cada pista informa su parte: `(index + p) / tracks.Count`, así que dos
pistas van 0 → 0.5 → 1. Devuelve todos los segmentos y `transcriber.LoadedRuntime` (CUDA, Vulkan, CPU...) para el
front matter.

```csharp
        IReadOnlyList<TranscriptSegment> cleaned = options.Transcription.RemoveEcho
            ? EchoFilter.Remove(segments, options.Output.MeLabel, options.Output.OthersLabel)
            : segments;
        cleaned = Diarize(session, tracks, cleaned, progress, cancellationToken);
```

La eliminación del eco descarta las líneas "Me" que son solo el sonido de los altavoces captado por el micrófono (ver
[Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md)). Se ejecuta **antes** de la diarización, mientras las
etiquetas siguen siendo las genéricas "Me" / "Others" que busca el filtro. `Diarize` reemplaza la etiqueta genérica de
las pistas diarizadas por "Speaker 1", "Speaker 2" o el nombre de una persona conocida; cualquier fallo ahí se registra
en el log y se conservan las etiquetas genéricas: **la diarización nunca puede hacer perder una transcripción**.

```csharp
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Saving, 0, steps, steps));
        var merged = TranscriptMerger.Merge(cleaned, JoinGap);
        var images = session.Screenshots
            .Select(s => new TranscriptImage(s.Offset, s.FullPath(session), s.Window))
            .Where(i => File.Exists(i.Source))
            .ToList();
        var transcriptPath = merged.Count > 0 || images.Count > 0 || writeWhenEmpty
            ? WriteTranscript(session, merged, images, runtime)
            : null;
```

`TranscriptMerger.Merge` ordena todos los segmentos por tiempo y une en un solo párrafo los segmentos consecutivos del
mismo hablante separados por menos de 2 s. Las capturas de pantalla que siguen en disco se convierten en
`TranscriptImage`s. Se escribe una transcripción cuando hay voz, una imagen, o quien llama la quiere de todos modos.

`WriteTranscript` construye los `TranscriptMetadata` (app, inicio, fin, idioma resuelto a partir de los segmentos
cuando es `auto` — commit `1473a1c` —, nombre del modelo o nombre de archivo, runtime, la carpeta de la sesión como
`audio:` cuando `KeepAudio`, título) y llama a `TranscriptWriter.Write` con el `OutputBase` reservado y un callback que
exporta el audio de la reunión junto a la transcripción con su nombre definitivo (ver [Core: salida](core-output.md)).

```csharp
        session.Status = SessionStatus.Done;
        session.TranscriptPath = transcriptPath;
        store.Save(session);
        Log.Info(transcriptPath is null
            ? $"Session {session.Id}: no speech, nothing written."
            : EngineEvents.TranscriptWritten(session.Id, merged.Count, images.Count));

        if (!options.Audio.KeepAudio)
        {
            SessionStore.Delete(session);
        }

        return transcriptPath;
    }
```

`Done` solo se guarda **después** de que exista la transcripción. Con `KeepAudio` desactivado, la carpeta de la sesión
(WAVs, cachés, `session.json`) se borra de inmediato; el hook recibe entonces un `EARSHOT_SESSION_DIR` que ya no existe
(el README lo dice, y `SessionHook` usa el perfil del usuario como directorio de trabajo en ese caso).

```csharp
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
}
```

Un apagado **devuelve el intento** (`Attempts--`): detener Earshot tres veces durante una transcripción no debe marcar
una reunión como fallida. Un error real conserva el intento y decide entre `Pending` o `Failed`. Ambos relanzan la
excepción, para que quien llama decida qué decirle al usuario.

### Helpers de diarización

| Método | Qué hace |
|---|---|
| `DiarizationTargets(tracks)` | Las pistas `Others` cuando `Transcription.Diarization`; las pistas `Me` cuando `DiarizeMicrophone`. |
| `DiarizationPaths(session)` | Sus rutas de archivo, que `LiveTranscription` pide en cada pasada (los ajustes pueden cambiar en mitad de una reunión). |
| `CreateLiveDiarizer()` | El diarizador en segundo plano para las ventanas en vivo. |
| `Diarize(...)` | Informa el progreso `Diarizing` por pista objetivo, llama a `DiarizeTrack`; captura todo salvo la cancelación. |
| `DiarizeTrack(...)` | Encuentra los segmentos con la etiqueta genérica de la pista, obtiene los turnos de hablante, las huellas de voz y los nombres conocidos, y luego `SpeakerAssigner.Assign` los reetiqueta. En el micrófono de una reunión con varias pistas la plantilla pasa a ser `"Me / Speaker {n}"`. Guarda las huellas de voz junto al audio (`MeetingVoices.Save`) para que `earshot voices add --transcript` pueda aprender una voz más adelante. |
| `VoicePrints(...)` | Un embedding por hablante (solo cuando hay una biblioteca de voces configurada); un fallo solo cuesta los nombres. |
| `RecognizeVoices(...)` | Carga `VoiceLibrary`, empareja las huellas por encima de `Transcription.VoiceThreshold`, registra a quién se reconoció. |

Los algoritmos se explican en [Core: diarización](core-diarization.md) y en
[Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md).

## `LiveTranscription`

[`LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs), `internal sealed`.
Transcribe la reunión que se está grabando, **un poco por detrás**, hacia la caché de cada pista, y diariza las pistas
que lo necesitan, de modo que al final solo quedan los últimos minutos. El commit `8679dc9` lo midió en una reunión de
22 minutos: la pasada final tardó 6 s en lugar de 138 s, con 389 segmentos idénticos. El commit `5ca507b` añadió la
diarización en vivo: después de una llamada de 75 minutos, la transcripción estuvo lista 99 s después del final en
lugar de unos 12 minutos.

Dos parámetros opcionales del constructor existen para un compañero: `labelOf` (la etiqueta de la voz de una pista,
"Me" u "Others") y `passed` (llamado después de cada pasada con lo transcrito hasta ahora). El motor solo los pasa
cuando tiene un `Companion`.

Estado: `_stop` (un `CancellationTokenSource` para toda la transcripción en vivo), `_transcriber`, `_diarizer`
(cargados en el primer uso, conservados hasta `StopAsync`), `_pass`, `_diarizing` (las tasks en ejecución), contadores
de fallos, y los públicos `LastPass`, `LastDiarization`, `Covered`, `Passes`, `Diarized`, `Transcript` (un
`LiveTranscript`, vacío antes de la primera pasada).

```csharp
public bool TryStartPass(TimeSpan recorded, TimeSpan? margin = null, bool diarize = true)
{
    if (!_pass.IsCompleted || _stop.IsCancellationRequested || _failures >= MaxFailures)
    {
        return false;
    }

    LastPass = recorded;
    if (diarize)
    {
        LastDiarization = recorded;
    }

    var live = margin ?? PcmTrackReader.LiveMargin;
    _pass = Task.Run(() => PassAsync(live, diarize));
    return true;
}
```

Una pasada a la vez; nunca después de `StopAsync`; nunca después de 3 fallos (`MaxFailures`): lo que no se transcribe
en vivo simplemente se transcribe al final.

`PassAsync` carga el transcriptor una vez, llama a `PretranscribeAsync(path, speaker, margin, token)` para cada pista
existente (que transcribe los fragmentos completos hasta `margin` antes del final de lo grabado — por defecto 30 s,
`PcmTrackReader.LiveMargin` en [`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) —, porque la voz del final
mismo puede continuar). Cada llamada devuelve un `LiveTrackPass(Covered, Segments)` (ver
[Core: transcripción](core-transcription.md)); la pasada registra `Covered = MinCovered(covered)`:

```csharp
internal static TimeSpan MinCovered(IReadOnlyCollection<TimeSpan> tracks)
{
    var least = tracks.Count == 0 ? TimeSpan.MaxValue : tracks.Min();
    return least == TimeSpan.MaxValue ? TimeSpan.Zero : least;
}
```

"La reunión solo está hecha hasta donde llega su pista más lenta" (prueba `QueueProgressTests.A_live_pass_is_as_far_as_its_slowest_track`).
Con `passed` definido, construye después `Transcript` con `Merge`: se quita el eco de la reunión en el micrófono
(`EchoFilter.Remove`, cuando se conoce `labelOf`), y las líneas de cada hablante separadas por menos de 2 s se juntan,
en orden de tiempo (`TranscriptMerger.Merge`, `JoinGap`). `Notify` se lo entrega a `passed`; lo que lance se registra
en el log ("quien sigue la reunión nunca debe detener su transcripción").
Después, solo cuando se pidió a la pasada que `diarize`, `StartDiarizing()` lanza `Prediarize` sobre las pistas
diarizadas en su propia task, salvo que ya haya una en ejecución o que haya fallado 3 veces. La diarización se ejecuta
en la CPU junto a Whisper en la GPU.

`StopAsync` cancela `_stop`, espera la pasada, libera el transcriptor (liberando VRAM) y programa la liberación del
diarizador (y de `_stop`) **después** de que termine la ventana en curso: una ventana no se puede interrumpir. Registra
en el log hasta dónde llegó la transcripción en vivo.

```mermaid
sequenceDiagram
    participant Loop as Bucle de sondeo
    participant Live as LiveTranscription
    participant W as Worker
    Loop->>Live: 2:00 grabados: TryStartPass (pasada 1)
    Live->>Live: PretranscribeAsync(me.wav), (others.wav)
    Live->>Live: StartDiarizing (CPU, en paralelo)
    Loop->>Live: 4:00 grabados: TryStartPass (pasada 2)
    Note over W: otra reunión está en la cola
    W->>Live: StopLive: cancela la pasada, descarga el modelo
    Note over Loop: ninguna pasada en vivo mientras la cola está ocupada
    W->>W: transcribe la reunión encolada
    Loop->>Live: cola vacía: nueva LiveTranscription, pasada inmediata (cachés reutilizadas)
```

Prueba: `RecordingEngineLiveTranscriptionTests.Transcribes_a_long_meeting_while_recording_and_unloads_before_the_final_pass`
comprueba el orden exacto: dos pasadas en vivo sobre ambas pistas, el modelo en vivo liberado, y luego la pasada final
con un transcriptor nuevo.

## `TranscriptionPhase`, `TranscriptionProgress`, `QueueEntry`, `FailedEntry`, `InlineProgress<T>`

[`TranscriptionProgress.cs`](../../../../src/Earshot.Core/Pipeline/TranscriptionProgress.cs).

`TranscriptionPhase`: `Waiting`, `Transcribing`, `Diarizing`, `Saving`.

`TranscriptionProgress(Phase, Value, Step = 1, Steps = 1)` es un informe. `Overall` lo traduce al trabajo completo,
de 0 a 1:

```csharp
public double Overall
{
    get
    {
        var value = Math.Clamp(Value, 0, 1);
        return Phase switch
        {
            TranscriptionPhase.Waiting => 0,
            TranscriptionPhase.Transcribing => HasDiarization ? value * TranscribingShare : value * SavingStarts,
            TranscriptionPhase.Diarizing => TranscribingShare + (value * (SavingStarts - TranscribingShare)),
            _ => SavingStarts + (value * SavingShare),
        };
    }
}
```

Con diarización, el reconocimiento cuenta como el primer **tercio** (en una GPU es la parte rápida; la diarización se
ejecuta en la CPU y tarda más); la diarización lleva la barra hasta el 98%; guardar es el último 2%. Sin diarización, el
reconocimiento llega al 98%. Ejemplo resuelto de la prueba `Overall_progress_gives_speech_recognition_a_third_when_speakers_are_identified`:
transcripción a la mitad sin diarización → `0.5 × 0.98 = 0.49`; diarización terminada → `0.98`.

`Describe(phase)` da las palabras que muestra la CLI ("Identifying speakers").

`QueueEntry` es una línea de la cola del dashboard: id, app, inicio, duración del audio, fase, progreso, paso, pasos,
inicio de la fase. `Remaining(now)` estima el tiempo restante de la fase actual por simple proporción,
`elapsed × (1 − p) / p`, solo una vez que se ha hecho el 5% (antes de eso la estimación es ruido) y nunca para
`Waiting`. Ejemplo de `Time_left_is_estimated_from_the_current_phase_once_it_has_progressed`: 25% tras 2 minutos →
`2 × 0.75 / 0.25 = 6` minutos restantes.

`FailedEntry` es una reunión fallida para el estado (id, app, inicio, segundos grabados, error).

### `InlineProgress<T>`

```csharp
public sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
```

El `Progress<T>` de .NET envía cada informe al `SynchronizationContext` capturado — o, cuando no hay ninguno (un worker
en segundo plano), al **thread pool**, donde dos informes pueden ejecutarse en cualquier orden. Un "transcribiendo
100%" tardío podría entonces sobrescribir "guardando 0%" y la barra saltaría hacia atrás. `InlineProgress` llama al
callback de forma síncrona en el thread que informa, así que los informes llegan en orden. Los callbacks que envuelve
(`OnProgress`) son cortos y toman el lock ellos mismos.

## `StatusEvent`, `StatusSnapshot`, `StatusFile`

[`StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs).

`StatusSnapshot` es `EngineStatus` más lo que necesita otro proceso: `Version`, `ProcessId`, `UpdatedAt`, nombre del
modelo, idioma, carpeta de transcripciones y los últimos eventos del log (`StatusEvent(Time, Level, Message)`; el
anfitrión conserva los 8 últimos, `RunCommand.EventLines`). Su comentario de documentación enuncia la regla de
privacidad: **solo metadatos, nunca texto de la transcripción**. `From(...)` copia un `EngineStatus`;
`RecordingElapsed` se guarda como segundos (`RecordingSeconds`) para mantener el JSON simple.

Los nombres de aplicaciones del usuario (`Output.AppNames`) van también en `AppNames`, así que el panel y la bandeja, que
solo leen el estado, los muestran.

`AvailableUpdate` es la versión que el grabador encontró en GitHub y no instala solo (`Updates.AutoInstall` desactivado);
null cuando no hay ninguna. La app la muestra en un banner.

Su campo `Tasks` (un `TaskDetectionStatus`, null cuando la detección de tareas está desactivada), lo pasa
`RunCommand` a `From` desde `TaskDetector.Status()`: estado (`setup`, `ready`, `listening`, `paused`, `error`,
`finishing`), conteos (`Count`, `New`), `Revision`, las rutas del archivo de tareas y de `live.md`, el nombre del
modelo, el problema si lo hay, y `Paused`. Vale la misma regla: conteos y rutas, nunca lo que se dijo. La app vuelve a
leer el archivo de tareas cuando cambia `Revision`. Ver [Core: detección de tareas](core-task-detection.md).

`IsStale(now)` es true cuando `UpdatedAt` tiene más de 5 s (`StaleAfter`): el publicador escribe cada segundo, así que
un archivo más antiguo que eso significa que el grabador ya no está (falló, o lo mataron sin borrar el archivo). Los
lectores (icono junto al reloj, dashboard, `earshot status`, la herramienta MCP `recording_status`) tratan un archivo
obsoleto como "no se está ejecutando".

`StatusFile`:

| Método | Qué hace |
|---|---|
| `DefaultPath` | `%LOCALAPPDATA%\Earshot\status.json` (o bajo `EARSHOT_HOME`). |
| `Write(snapshot, path)` | JSON compacto con los enums como cadenas, escrito de forma atómica (`SafeFile.WriteAllTextAtomic`). |
| `Read(path)` | Abre con `FileShare.ReadWrite \| FileShare.Delete` y deserializa; null ante cualquier error de E/S, de acceso o de JSON. |
| `Delete(path)` | Lo llama `RunCommand` cuando el motor se detiene; ignora los errores. |

¿Por qué `FileShare.Delete` en el lector? El escritor reemplaza el archivo con un *move* encima de él. En Windows, un
archivo abierto sin el permiso de compartición "delete" no se puede reemplazar, así que un lector que casualmente lo
tuviera abierto haría fallar el move del escritor. Con `FileShare.Delete`, el move tiene éxito y el lector sigue leyendo
la versión antigua. `PublishStatusAsync` también ignora un error de E/S ("transient, try again next second"). Ver
[Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md) y
[Comunicación entre procesos](../08-concepts/inter-process-communication.md).

## `PauseState`

[`PauseState.cs`](../../../../src/Earshot.Core/Pipeline/PauseState.cs). `pause.json` en la carpeta de estado guarda una
fecha JSON (`"2026-12-05T15:00:00-03:00"`, *ilustrativo*). `Read` devuelve null cuando el archivo falta o es ilegible (y
registra un aviso si es ilegible); `Write` guarda de forma atómica; `Clear` borra. Los tres registran y se tragan los
errores de E/S: una pausa que no se puede guardar no debe detener el grabador.

## `SessionHook`

[`SessionHook.cs`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs). Ejecuta `Output.OnSessionComplete` después
de que termina una reunión (commit `8873025`), para que otra herramienta pueda recogerla.

```csharp
public static ProcessStartInfo CreateStartInfo(string command, SessionInfo session, string? transcriptPath)
{
    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
    {
        // With /s, cmd removes only the outer quotes and runs the rest exactly as written.
        Arguments = $"/d /s /c \"{command}\"",
        UseShellExecute = false,
        CreateNoWindow = true,
        WorkingDirectory = Directory.Exists(session.Directory) ? session.Directory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    };

    info.Environment[SessionIdVariable] = session.Id;
    info.Environment[SessionDirVariable] = session.Directory;
    info.Environment[AppVariable] = session.App;
    info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
    info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
    if (string.IsNullOrEmpty(transcriptPath))
    {
        info.Environment.Remove(TranscriptVariable);
    }
    else
    {
        info.Environment[TranscriptVariable] = transcriptPath;
    }

    return info;
}
```

- **`cmd.exe` por ruta completa** (`Environment.SystemDirectory`), no "cmd", de modo que nunca se elija un `cmd.exe`
  colocado en la carpeta actual o en el `PATH`.
- **`/d`** se salta los comandos AutoRun del registro de cmd; **`/s /c "..."`**: con `/s`, cmd quita exactamente el par
  de comillas exterior y ejecuta el resto tal como está escrito, así que las comillas propias del usuario sobreviven.
- **Oculto** (`CreateNoWindow`, `UseShellExecute = false`): ninguna consola parpadea después de cada reunión.
- **Directorio de trabajo**: la carpeta de la sesión, o el perfil del usuario cuando ya se borró (`KeepAudio`
  desactivado).
- **Variables de entorno** en lugar de argumentos de línea de comandos: el comando nunca tiene que entrecomillar rutas
  que Earshot insertaría. `info.Environment` empieza como una copia del propio entorno de Earshot; `Remove` asegura que
  un `EARSHOT_TRANSCRIPT` heredado nunca se cuele cuando no hay transcripción.

| Variable | Valor |
|---|---|
| `EARSHOT_SESSION_ID` | `session.Id` |
| `EARSHOT_SESSION_DIR` | `session.Directory` (puede que ya no exista) |
| `EARSHOT_TRANSCRIPT` | La ruta de la transcripción; **no se define** cuando no la hay (solo grabar) |
| `EARSHOT_APP` | `session.App` |
| `EARSHOT_STARTED_AT` / `EARSHOT_ENDED_AT` | Formato de ida y vuelta ISO 8601 (`"O"`), p. ej. `2026-12-04T15:12:00.0000000-05:00` |
| `EARSHOT_DURATION_SECONDS` | `EndedAt - StartedAt` en segundos enteros |
| `EARSHOT_TITLE` | `session.Title` pasado por `MeetingTitle.ForCommandLine`: quien crea la reunión elige su título, así que los caracteres que `cmd.exe` interpreta se vuelven espacios; **no se define** cuando no se conoce |
| `EARSHOT_AUDIO` / `EARSHOT_AUDIO_ME` / `EARSHOT_AUDIO_OTHERS` | `MeetingAudioExporter.FileOf`: los archivos de `Output.TranscriptAudio` junto a la transcripción, o `meeting.*` en la carpeta de la sesión cuando no hay transcripción; cada una **no se define** si ese archivo no se guardó |

`RunAsync(command, session, transcriptPath, token)` devuelve el código de salida, o null cuando no hay comando, no se
pudo iniciar, o sigue ejecutándose después de `Timeout` (30 minutos: Earshot deja de *vigilarlo*, el comando sigue
ejecutándose). **Nunca lanza excepciones**: todo se captura y se registra. El código de salida 0 registra "finished",
los demás un aviso con el código. La salida del comando nunca se lee.

> ⚠️ **Cuidado.** "Las rutas nunca necesitan comillas" se cumple para un script que lee las variables por sí mismo
> (`$env:EARSHOT_TRANSCRIPT` en PowerShell). Si escribes `%EARSHOT_TRANSCRIPT%` directamente en la línea de comandos de
> cmd, cmd lo expande *antes* de analizarla, y una ruta con espacios (`C:\Users\John Smith\...`) debe entrecomillarse
> ahí: `copy "%EARSHOT_TRANSCRIPT%" \\nas\meetings`.

> 🧪 **Pruébalo.** Mira lo que recibe un hook, sin ejecutar Earshot:
> ```powershell
> $env:EARSHOT_TRANSCRIPT = "C:\Temp\demo.md"; $env:EARSHOT_APP = "ms-teams"
> cmd.exe /d /s /c "set EARSHOT_"
> ```
> Las pruebas hacen lo mismo con `set EARSHOT_> "hook.txt"` como comando.

## `MeetingTitleSampler`

[`MeetingTitleSampler.cs`](../../../../src/Earshot.Core/Pipeline/MeetingTitleSampler.cs), `internal`.
Extraído del motor en el commit `75483ef`; las reglas de los títulos en sí están en
[Core: detección](core-detection.md) (`MeetingTitle`, `WindowTitleSource`).

| Miembro | Qué hace |
|---|---|
| `Interval` | 10 s entre dos lecturas. |
| `Reset()` | Olvida los nombres de la reunión anterior; el siguiente `Read` se ejecuta de inmediato (`_last = MinValue`). |
| `Read(now, app)` | Null cuando no hay fuente, no hay app, es demasiado pronto, o la lectura de las ventanas lanzó una `Win32Exception`, `InvalidOperationException` o `ExternalException`. Si no, los nombres de reunión distintos encontrados en los títulos de las ventanas de la app. |
| `Add(titles)` | Los añade a las muestras y devuelve `MeetingTitle.MostSeen(samples)`: el nombre visto más veces (los títulos de las ventanas cambian cuando se abre un chat o se comparte una diapositiva). |

## `EngineEvents`

[`EngineEvents.cs`](../../../../src/Earshot.Core/Pipeline/EngineEvents.cs). El dashboard de la CLI *vuelve a leer* dos
mensajes de log para colorearlos (rojo para "Starting session", verde para "transcript written"). El commit `fcd216b`
puso el escritor y el reconocedor uno al lado del otro, para que un cambio en el texto no pueda romper el coloreado sin
que nadie lo note:

```csharp
public static string SessionStarting(string? app) => $"Microphone in use by '{app}'. Starting session.";
public static bool IsSessionStarting(string message) => message.Contains("Starting session", StringComparison.Ordinal);
```

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Earshot falla en mitad de una reunión | `session.json` dice `Recording`. Siguiente arranque: `RecoverUnfinished` define `EndedAt` a partir de la última escritura de los WAVs y la encola; `RepairHeader` arregla los tamaños de los WAV antes de que Whisper los lea. Prueba: `Resumes_sessions_interrupted_by_a_crash`. |
| Earshot se detiene (Ctrl+C, `earshot stop`, actualización) en mitad de una reunión | El `finally` de `RunAsync` termina la sesión (nunca se descarta) y la encola; el worker la deja `Pending`; el siguiente arranque la transcribe. Prueba: `Stopping_mid_recording_keeps_the_session_pending_for_next_start`. |
| Se detiene en mitad de una transcripción | El camino de cancelación del transcriptor devuelve el intento y guarda `Pending`. |
| La biblioteca nativa de Whisper hace fallar el proceso con una reunión | Cada fallo deja `Transcribing` con un intento más. En el 3.er arranque la sesión se marca `Failed` en su lugar. Prueba: `A_meeting_that_keeps_crashing_the_transcription_is_marked_failed_instead_of_retried_forever`. |
| Una transcripción lanza una excepción (archivo corrupto, falta de memoria) | Intentos 1 y 2: se vuelve a encolar después de 30 s. Intento 3: `Failed`, audio conservado, notificación del icono junto al reloj, `earshot retry`. |
| El dispositivo del micrófono está ocupado cuando empieza una reunión | `StartSession` falla, se muestra `_lastError`, se reintenta cada 30 s mientras la app tenga el micrófono. |
| Dos reuniones seguidas, apps distintas | `Switched`: dos sesiones, dos transcripciones. |
| Una reunión de 40 s | Se borra al final (`MinSessionSeconds` = 60), salvo que se haya hecho una captura de pantalla. |
| El portátil se suspende durante una llamada | La reunión termina donde empezó la suspensión, sus pistas se cortan, y una sesión nueva empieza al despertar si la llamada continúa. |
| El usuario pausa una hora durante una llamada | La parte anterior a la pausa se transcribe; no se graba nada hasta que se reanude o termine la hora; después la llamada (si sigue en curso) se graba como una sesión nueva. La pausa sobrevive a un reinicio. |
| "Don't record this meeting" | La sesión y sus capturas de pantalla se borran, nunca se transcriben; no se graba nada hasta que la app suelte el micrófono. |
| Una segunda reunión termina mientras se transcribe la primera | Espera en `_waiting` (se muestra como `Waiting`); la pasada en vivo de una tercera reunión que se está grabando se pausa hasta que la cola esté vacía. |
| El comando del hook se cuelga | Después de 30 minutos Earshot deja de esperar (registra un aviso); la cola nunca estuvo bloqueada. |
| Un cambio de configuración mientras se graba | `LiveConfig` sustituye las secciones; los cambios de `Trigger` se notan por referencia en el siguiente tic; la mayoría de los demás ajustes se aplican en la siguiente reunión o transcripción. |
| Hay una actualización disponible durante una reunión | `UpdateLoopAsync` espera hasta que `IsBusy` sea false (comprobado cada 10 s). |
| `status.json` está bloqueado por un lector | El move falla, el publicador lo ignora y vuelve a escribir un segundo después. |
| La transcripción está desactivada | Sin Whisper, sin pasadas en vivo; el audio se exporta en la carpeta de la sesión; el hook sigue ejecutándose. |
| La detección de tareas está activada durante una reunión (modelo utilizable, sin pausa) | El ritmo del compañero: una pasada en vivo cada 15 s desde los 15 s, margen de 3 s, incluso con `WhileRecording` desactivado; la diarización sigue cada 2 minutos. La transcripción final es la misma. |
| El compañero lanza una excepción | En el log; el motor vuelve a su propio ritmo, y la grabación y la transcripción siguen. Prueba: `A_failing_companion_never_stops_the_recording_or_the_transcript`. |

## Ajustes que afectan a este módulo

Todos en [`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs); validación en
[`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs); reglas de recarga en vivo en
[`LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs).

| Clave | Por defecto | Validación | Recarga | Efecto aquí |
|---|---|---|---|---|
| `Trigger.Mode` | `MicActivity` | enum | reinicio | Qué bucle ejecuta `RunAsync`. |
| `Trigger.PollSeconds` | `2` | 1–60 | reinicio | Periodo del bucle de sondeo (y por tanto la resolución de la comprobación de suspensión). |
| `Trigger.StartSeconds` | `0` | 0–600 | en vivo (tracker reconfigurado) | Retraso antes de que el uso del micrófono por una app empiece una sesión. |
| `Trigger.GraceSeconds` | `20` | 0–600 | en vivo | Cuánto tiempo tiene que estar libre el micrófono antes de `Ended` / `Switched`. |
| `Trigger.CutAfterRelease` | `false` | — | en vivo | `Ended` termina la reunión donde la app soltó el micrófono (`EndSessionAtRelease`) y sus pistas se recortan ahí; desactivado, el margen queda en la grabación. |
| `Trigger.MinSessionSeconds` | `60` | ≥ 0 | en vivo | `Finish` descarta las sesiones más cortas sin capturas de pantalla. |
| `Trigger.IgnoredApps` / `OnlyApps` | herramientas de dictado / vacío | — | en vivo | Filtros del tracker. |
| `Trigger.ChunkMinutes` | `15` | 1–240 | reinicio | Duración del fragmento continuo. |
| `Transcription.Enabled` | `true` | — | en vivo | Modo solo grabar: sin Whisper, sin pasadas en vivo, audio exportado, el hook sigue ejecutándose. |
| `Transcription.WhileRecording` | `true` | — | en vivo | Pasadas en vivo activadas/desactivadas (el ritmo de un compañero las ejecuta de todos modos). |
| `Transcription.WhileRecordingOnBattery` | `true` | — | en vivo | Desactivado: con batería no empieza ninguna pasada en vivo (`HoldLiveOnBattery`, `RecordingEngine.Power`); la primera tras enchufar se pone al día. El ritmo de un compañero prevalece. |
| `Transcription.RemoveEcho` | `true` | — | en vivo | Filtro de eco en `SessionTranscriber`. |
| `Transcription.Diarization` / `DiarizeMicrophone` | `false` / `false` | — | en vivo | Qué pistas se diarizan (y el número de pasos de progreso). |
| `Transcription.VoiceThreshold` | `0.95` | — | en vivo | Emparejamiento con voces conocidas. |
| `Audio.KeepAudio` | `true` | — | en vivo | Borrar la carpeta de la sesión después de una transcripción correcta; línea `audio:` en el front matter. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | no vacío | reinicio | Carpeta de `SessionStore` (se construye una vez). |
| `Output.OnSessionComplete` | vacío | — | en vivo | El comando del hook. |
| `Output.MeLabel` / `OthersLabel` / `SpeakerLabelTemplate` | `Me` / `Others` / `Speaker {n}` | la plantilla debe contener `{n}` | en vivo | Etiquetas antes y después de la diarización. |
| `Details.Generate` | `false` | — | en vivo | Detalles después de cada transcripción, en la cola. |
| `TaskDetection.Enabled` | `false` | — | en vivo | El ritmo y las llamadas del compañero hacen algo (ver [Core: detección de tareas](core-task-detection.md)). |
| `TaskDetection.IntervalSeconds` / `FastMargin` | `15` / `true` | 5–120 / — | en vivo | El `LivePace` pedido: intervalo y primera pasada, y un margen de 3 s en lugar de 30 s. |

## Pruebas

Todas en [`tests/Earshot.Tests/Pipeline/`](../../../../tests/Earshot.Tests/Pipeline/). Las pruebas del motor usan
`EngineHarness`: arranca un `RecordingEngine` real con fakes (`FakeMicSource`, `FakeRecorder` que escribe un segundo de
silencio, `ScriptedTranscriber`), un sondeo de un segundo, sin periodo de gracia y con un límite de tiempo de 30
segundos. `WaitForPolls(n)` espera hasta que el micrófono falso se haya leído `n + 1` veces más, lo que demuestra que se
ejecutaron `n` sondeos completos. `JumpingTime` es un `TimeProvider` cuyo `Offset` puede saltar hacia delante
(suspensión, vencimiento de la pausa). Ver [Pruebas](../04-tests/01-tests.md) y
[Pruebas automatizadas](../08-concepts/automated-tests.md).

| Clase de prueba | Qué demuestra |
|---|---|
| `RecordingEngineLifecycleTests` | Graba mientras se usa el micrófono y escribe una transcripción unida; el audio conservado queda vinculado; cambiar de app da dos transcripciones; las capturas de pantalla van a la carpeta de transcripciones y conservan las reuniones cortas; las sesiones cortas se descartan; detenerse en mitad de una grabación deja la sesión pendiente; el modo continuo graba sin el trigger y no bloquea las actualizaciones (`IsBusy` false); la transcripción recibe el nombre de la ventana de la reunión; los fallos del grabador se informan sin que nada falle. |
| `RecordingEngineRetryTests` | Recuperación tras un fallo; la protección contra el bucle de fallos (ninguna llamada a Whisper, `Failed` en disco, en `Status.Failed`, no ocupado); `RetryFailed` vuelve a transcribir con intentos nuevos. |
| `RecordingEnginePauseTests` | Corte por suspensión y reinicio; el final de una reunión se recorta donde se soltó el micrófono solo con `CutAfterRelease`, antes de la transcripción, y mientras tanto se graba la reunión siguiente; descartar borra y bloquea hasta la siguiente reunión; la pausa conserva la parte anterior, persiste entre reinicios, reanudar borra `pause.json`; una pausa con tiempo termina sola. |
| `RecordingEngineLiveTranscriptionTests` | Las pasadas en vivo empiezan a los 2 minutos, se repiten cada 2 minutos, el modelo en vivo se libera antes de la pasada final; ninguna pasada en vivo cuando está desactivada, la reunión es demasiado corta o en modo solo grabar. |
| `RecordingEngineCompanionTests` | Con el ritmo de un compañero, las pasadas en vivo empiezan en su `FirstPass` (no después de 2 minutos) y se repiten a su intervalo, incluso con `WhileRecording` desactivado, y el compañero se entera de cada pasada, del final de la grabación y de la transcripción; un ritmo `null` mantiene el del motor; un compañero que lanza excepciones nunca detiene la grabación ni la transcripción. |
| `RecordingEngineMicrophoneTests` | Graba desde el micrófono y (con `Audio.FollowAppOutput` activado) la salida de la app de reuniones; sigue a cada uno a otro sin una sesión nueva; con la opción desactivada, la salida sigue siendo la predeterminada de Windows. |
| `RecordingEngineHandOffTests` | Solo grabar exporta MP3s a la sesión, borra los WAVs con `KeepAudio` desactivado y ejecuta el hook sin `EARSHOT_TRANSCRIPT`; el hook recibe la ruta de la transcripción; los detalles se escriben después de la transcripción y uno que falla nunca detiene la cola. |
| `QueueProgressTests` | Partes de `Overall`; `MinCovered`; `RecordedLength` es cero mientras se graba; estimación del tiempo restante; fases informadas en orden y nunca hacia atrás; la parte de cada pista; el motor lista la reunión en transcripción y luego las que esperan; la cola sobrevive al archivo de estado; renderizado del dashboard. |
| `SessionHookTests` | Ajustes de traspaso desactivados por defecto; rango de `StartSeconds`; sin comando no se ejecuta nada; códigos de salida devueltos, nunca lanza excepciones; los argumentos exactos de `cmd.exe` y las variables; el directorio de trabajo existe incluso cuando la carpeta de la sesión ya no está; sin transcripción → sin variable. |
| `SessionInfoTests`, `SessionStoreTests` | Las pistas viven en la carpeta de la sesión; `session.json` solo contiene sus campos; crear/guardar/encontrar sin terminar y fallidas; las capturas de pantalla van directamente a la carpeta de transcripciones (y las relativas de la 0.1.10 siguen funcionando); los choques de carpeta reciben un número; las carpetas inválidas se ignoran; mover conserva las sesiones sin terminar y vuelve a vincular las transcripciones. |
| `StatusFileTests` | Ida y vuelta a través del archivo; un archivo ausente o corrupto se lee como null; borrar tolera la ausencia. |
| `MeetingTitleSamplerTests` | Como mucho una lectura cada 10 s; nada sin app/fuente/ventanas legibles; el nombre más visto hasta la siguiente reunión; una reunión nueva lee de inmediato. |

## Autoevaluación

1. ¿Por qué `RunAsync` arranca el worker con `Task.Run(..., CancellationToken.None)` y no con el
   token de apagado?
   <details><summary>Respuesta</summary>El worker siempre tiene que ejecutarse y decidir por sí mismo qué hacer con el
   token (terminar su paso, dejar el resto pendiente). Pasar el token a <code>Task.Run</code> haría que ni siquiera
   arrancara si ya se hubiera pedido la cancelación.</details>

2. Se está transcribiendo una reunión cuando el usuario detiene Earshot. ¿Cuál es su estado en disco y cuántos
   intentos tiene?
   <details><summary>Respuesta</summary><code>Pending</code>, con el mismo número de intentos que antes de esa
   ejecución: <code>SessionTranscriber</code> captura <code>OperationCanceledException</code>, decrementa
   <code>Attempts</code> y guarda <code>Pending</code>. El siguiente arranque la recupera.</details>

3. ¿Cómo nota el motor que el equipo se suspendió, y dónde termina la reunión?
   <details><summary>Respuesta</summary>Al principio de un tic, si pasaron más de 60 s (<code>SleepGapThreshold</code>)
   desde el último tic. La reunión termina a la hora del último tic, y sus pistas se cortan a la duración grabada en
   ese momento (<code>WavFile.Truncate</code>).</details>

4. ¿Por qué hay dos tasks, `_liveStopping` y `_liveReleased`?
   <details><summary>Respuesta</summary>La pasada de Whisper se puede cancelar y su modelo descargar rápidamente
   (<code>_liveStopping</code>), pero una ventana de diarización no se puede interrumpir; termina en segundo plano
   (<code>_liveReleased</code>). Quien llama espera a la que necesita: la siguiente transcripción solo necesita la GPU
   libre; cortar o borrar la pista necesita que todos los handles de archivo estén cerrados.</details>

5. Después de "Don't record this meeting", ¿por qué el siguiente sondeo no empieza simplemente una sesión nueva, si la
   app sigue teniendo el micrófono?
   <details><summary>Respuesta</summary><code>DiscardCurrent</code> activa <code>_skipCurrentMeeting</code>, que
   <code>StartSession</code> comprueba. Solo se desactiva cuando el tracker informa <code>Ended</code> o
   <code>Switched</code>.</details>

6. ¿Qué impide que una reunión que hace fallar a Whisper haga fallar a Earshot en cada arranque?
   <details><summary>Respuesta</summary>El intento se cuenta y se guarda antes de que empiece el trabajo. Una sesión
   encontrada en <code>Transcribing</code> al arrancar con 3 intentos la marca como <code>Failed</code>
   <code>RecoverUnfinished</code> en lugar de encolarla.</details>

7. ¿Por qué el motor usa `InlineProgress<T>` en lugar de `Progress<T>`?
   <details><summary>Respuesta</summary><code>Progress&lt;T&gt;</code> sin un contexto de sincronización envía
   cada informe al thread pool, donde pueden ejecutarse desordenados; un "transcribiendo 100%" tardío podría llegar
   después de "guardando". <code>InlineProgress</code> informa de forma síncrona, en orden.</details>

8. ¿Se espera al comando de `OnSessionComplete` antes de transcribir la siguiente reunión?
   <details><summary>Respuesta</summary>No. Se arranca con <code>_ = SessionHook.RunAsync(...)</code>; la cola
   sigue. Earshot lo vigila hasta 30 minutos solo para registrar su código de salida.</details>
