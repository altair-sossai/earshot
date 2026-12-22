# La vida de una reunión

[← Arquitectura](02-architecture.md) · [Visión general](01-what-earshot-does.md) · [Inicio](../README.md) · Siguiente: [Glosario →](04-glossary.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Esta página sigue **una reunión** a través del código, desde el momento en que inicias sesión hasta el momento
en que su audio se borra 30 días después. Cada paso dice qué clase hace el trabajo, muestra las líneas
importantes y enlaza con la página del módulo que lo explica a fondo. La segunda mitad cubre lo que pasa cuando
las cosas no salen según lo previsto: fallos, pausa, omitir, detener, suspensión, cambios de dispositivo y
reuniones seguidas.

> 📖 **Desde cero:** [Proceso y thread](../08-concepts/process-and-thread.md),
> [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md),
> [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md) y
> [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md).

---

## El reparto

| Clase | Proyecto / carpeta | Papel en esta historia |
|---|---|---|
| `Program` (top-level statements) | Cli | Arranca `earshot.exe`, elige el comando, libera el lock, reinicia tras una actualización. |
| `RunCommand` | Cli/Commands | Aloja el grabador: construye el motor y sus tareas paralelas (estado, recarga de la configuración, actualizaciones, retención). |
| `BackgroundMode` | Cli/Background | Inicia el proceso grabador invisible. |
| `TrayIcon` | Cli/Background | El icono junto al reloj y sus globos de aviso. |
| `EngineControl` | Core/Platform | El lock de grabador único y las señales de control. |
| `RecordingEngine` | Core/Pipeline | El bucle siempre activo: detección, sesiones, cola. |
| `MicActivityTracker` | Core/Detection | Convierte "quién usa el micrófono ahora" en Started / Ended / Switched. |
| `DualTrackRecorder`, `TrackWriter` | Core/Audio | Graban `me.wav` y `others.wav` con un mismo reloj. |
| `SessionInfo`, `SessionStore` | Core/Pipeline | Una reunión en disco (`session.json`) y su carpeta. |
| `LiveTranscription` | Core/Pipeline | Transcribe y diariza una reunión mientras todavía se está grabando. |
| `SessionTranscriber` | Core/Pipeline | Convierte una sesión terminada en una transcripción. |
| `WhisperTranscriber` | Core/Transcription | Reconocimiento de voz, pista por pista. |
| `SherpaSpeakerDiarizer` | Core/Diarization | Quién habló y cuándo. |
| `TranscriptWriter`, `MeetingAudioExporter` | Core/Output, Core/Audio | El archivo `.md` y su `.mp3`. |
| `SessionHook` | Core/Pipeline | Ejecuta `Output.OnSessionComplete`. |
| `DetailsGenerator` | Core/Details | Asunto, etiquetas, personas, resumen. |
| `TaskDetector` | Core/TaskDetection | Opcional (apagado por defecto): sigue la reunión al lado del motor, pide pasadas en vivo más rápidas, encuentra las tareas que alguien pidió. |
| `RetentionService` | Core/Retention | Borra los datos antiguos. |

Todo el recorrido de un vistazo:

```mermaid
flowchart LR
    A[Inicio de sesión] --> B["earshot run --background"]
    B --> C["Escuchando<br/>sondeo cada 2 s"]
    C -->|"una app abre el micrófono"| D["Grabando<br/>me.wav + others.wav"]
    D -->|"cada 2 min<br/>(15 s con detección de tareas)"| L["Pasada en vivo<br/>(fragmentos + diarización)"]
    L --> D
    L -.->|"detección de tareas activada"| TK["Comprobación de tareas<br/>tasks.json"]
    D -->|"micrófono libre 20 s"| E["Termina la sesión"]
    E -->|"&lt; 60 s, sin capturas"| X[Borrada]
    E --> Q["Cola<br/>(Pending)"]
    Q --> T["Transcribir<br/>VAD + Whisper"]
    T --> R["Filtro de eco<br/>Diarizar<br/>Combinar"]
    R --> W["Escribir .md + .mp3"]
    W --> H["OnSessionComplete"]
    W --> I["Detalles (opcional)"]
    W --> N["Icono del reloj: Transcript ready"]
    W --> Z["Retención: se borra el audio<br/>a los 30 días"]
    W -.-> TM["tasks.json se mueve<br/>junto al .md"]
```

---

## 1. Inicio de sesión: arranca el grabador

Si *Iniciar con Windows* está activado, `StartupRegistration.Enable` escribió este valor en
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`:

```text
"C:\Users\<you>\AppData\Local\Programs\Earshot\earshot.exe" run --background
```

Al iniciar sesión, Windows lo ejecuta. `earshot.exe` es un programa de consola, así que Windows le da una ventana
de consola. Ese primer proceso es solo un **lanzador**:

```mermaid
sequenceDiagram
    participant W as Windows (clave Run)
    participant L as earshot.exe (lanzador)
    participant R as earshot.exe (grabador)
    W->>L: run --background
    L->>L: Program.cs: consola UTF-8, Log.Prune, limpia archivos viejos de actualización
    L->>L: RunCommand: --background, EARSHOT_BACKGROUND no definida
    L->>L: EngineControl.IsRunningElsewhere()? → no
    L->>L: EnsureConfigExists(interactive: false)
    L->>R: BackgroundMode.Start(): mismo exe, "run --background",<br/>CreateNoWindow, EARSHOT_BACKGROUND=1
    L-->>W: exit 0 (se cierra su ventana de consola)
    R->>R: RunCommand: --background y EARSHOT_BACKGROUND=1<br/>→ RunEngineAsync(EngineHostMode.Tray)
```

El mismo grabador lo inician el dashboard (`earshot`), la app (`EngineClient.Start`) cuando no está en marcha, y
un reinicio por actualización. Detalles: [CLI: segundo plano e icono junto al reloj](../03-modules/cli-background-and-tray.md).

### Qué prepara `RunEngineAsync`

En orden (todo en [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs)):

1. `EngineControl.TryAcquire()`: toma `Local\Earshot.Run`. Si otro proceso lo tiene, sale con el código 1 (el
   modo con icono junto al reloj no dice nada; es invisible).
2. Carga y valida `config.json` (`Ui.LoadValidConfig`). Si no es válido → sale con 1.
3. `Ui.CancelOnCtrlC(...)` crea el `CancellationTokenSource` que lo detendrá todo (`cts`).
4. `ConsoleWindow.OnClose(...)`: si la ventana de consola se cierra, cancela y espera hasta 4 s a que el grabador
   termine.
5. `EngineControl.ListenForStop(...)`: `earshot stop`, la orden de detener de la app y una actualización terminan
   todos aquí.
6. `Ui.EnsureModelsAsync`: descarga el modelo de Whisper, el modelo VAD y (si la diarización está activada) los
   modelos de diarización cuando faltan.
7. Se suscribe a `Log.Written` para guardar las últimas 8 líneas del log para el estado.
8. Crea el `TaskDetector` (no hace nada mientras `TaskDetection.Enabled` está desactivado) y construye el
   `RecordingEngine` con él como `Companion` (mira [Arquitectura › Helpers estáticos frente a instancias](02-architecture.md#helpers-estáticos-frente-a-instancias)).
   En una copia de prueba, `EARSHOT_REPLAY` sustituye la fuente del micrófono y el grabador por `ReplayRecording`.
9. Inicia cinco tareas concurrentes: `ConfigReloader.RunAsync` (cada 2 s), `engine.RunAsync`, `UpdateLoopAsync`,
   `RetentionLoopAsync`, `PublishStatusAsync` (cada 1 s).
10. Escucha los eventos Retry, Pause y Skip.
11. Crea el `TrayIcon` (su propio thread STA) y el `ScreenshotHotkey` (otro thread STA). Con la detección de
    tareas activada, también el atajo de tareas (`GlobalHotkey`, un tercer thread STA, registrado de nuevo cuando
    cambian los ajustes) y los globos del icono junto al reloj para las tareas encontradas (`TaskDetector.Found` y
    `Finished`).
12. Hace `await` de las cinco tareas. Cuando terminan, el `finally` borra `status.json`.

### Qué hace primero `RecordingEngine.RunAsync`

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
    // ...
```

- `RecoverUnfinished()` vuelve a poner en cola las reuniones que dejó un fallo (mira [Recuperación tras un fallo](#recuperación-tras-un-fallo)).
- El **worker** es el consumidor de la cola de transcripción; se ejecuta durante toda la vida del motor en el
  thread pool.
- `ApplySavedPause()` lee `pause.json`: si pausaste antes de reiniciar el equipo, Earshot sigue en pausa.

> ⚠️ **Cuidado.** El comentario de arriba dice que el worker "gets its own token", pero el código le pasa el
> **mismo** `cancellationToken`. En la práctica, una transcripción en curso al apagar se cancela y vuelve a
> `Pending`, y se retoma en el siguiente arranque. El comportamiento es seguro; el comentario está desactualizado.

---

## 2. Escuchando: el sondeo de detección

Con `Trigger.Mode = MicActivity` (el valor por defecto), el motor ejecuta `MicActivityLoopAsync`, un
`PeriodicTimer` que hace tic cada `Trigger.PollSeconds` (2 s):

```csharp
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
do
{
    // ... reload filters if the Trigger section was swapped ...
    var now = _time.GetLocalNow();
    EndSessionAfterSleep(now);
    EndPauseWhenDue(now);
    var change = tracker.Update(now, _micSource.GetActive());
    // ...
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
            // ...
            EndSession(discardIfShort: true);
            StartMeetingSession(tracker);
            break;
        // ... retry a failed start, follow the meeting app's microphone (and output, if FollowAppOutput) ...
    }

    SampleTitle(now, tracker.CurrentUsage);
    TranscribeWhileRecording();
    RememberTick(now);
}
while (await timer.WaitForNextTickAsync(cancellationToken));
```

Cada tic pregunta **quién está usando el micrófono**. `_micSource` es un `CompositeMicUsageSource` que combina:

- `AudioSessionMicUsageSource`: enumera todos los dispositivos de captura activos (`MMDeviceEnumerator`) y sus
  **sesiones de audio**; una sesión en estado `Active` pertenece a un proceso que está capturando ahora. Esto
  también da el **id del dispositivo** que usa la app. Con `Audio.FollowAppOutput` activado (desactivado por defecto),
  cuando alguna app captura, las sesiones de las salidas dicen además dónde reproduce a los demás participantes
  (`OutputDeviceIds`) y dónde está sonando ahora mismo (`SoundingOutputDeviceIds`). Mira [Endpoints y sesiones de audio](../08-concepts/audio-endpoints-and-sessions.md).
- `RegistryMicUsageSource`: el almacén de privacidad en
  `HKCU\...\CapabilityAccessManager\ConsentStore\microphone`, donde una app con `LastUsedTimeStop = 0` está usando
  el micrófono ahora (los datos que hay detrás del icono del micrófono de la barra de tareas).

`MicActivityTracker.Update` aplica entonces las reglas. Es "pure logic: no I/O, easy to test":

| Regla | Ajuste | Efecto |
|---|---|---|
| Ignorar a Earshot y a algunas apps | la ruta de su propio exe, `Trigger.IgnoredApps` (herramientas de dictado por defecto) | Nunca inician una sesión. La coincidencia es por **inicio de palabra** (`steam` coincide con `steamwebhelper` pero no con `MSTeams`, commit `e4925b2`). |
| Solo algunas apps | `Trigger.OnlyApps` | Si no está vacío, solo estas inician una. |
| Retraso de inicio | `Trigger.StartSeconds` (0) | La app debe retener el micrófono este tiempo antes. |
| Margen | `Trigger.GraceSeconds` (20) | La sesión termina solo después de que el micrófono haya estado libre este tiempo. |
| Cambio | `GraceSeconds` | La app que empezó lo soltó, pero **otra** app relevante retiene el micrófono durante `GraceSeconds`: una reunión nueva. |

Detalles: [Detección](../03-modules/core-detection.md).

---

## 3. Empieza la sesión

`StartSession` se ejecuta bajo el lock del motor (`_gate`):

```csharp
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
```

1. No empieza nada mientras ya se está grabando una reunión, mientras está en pausa, ni después de *Don't record
   this meeting*.
2. `SessionStore.Create` crea la carpeta `recordings\20261205-140002-ms-teams` (hora de inicio + nombre de la app
   saneado; `-2`, `-3`... si ya existe) y escribe `session.json` con `Status = Recording` **antes** de cualquier
   audio.
3. Un `DualTrackRecorder` nuevo empieza a grabar en el micrófono que usa la app de la reunión (`micDeviceId`) y hace
   loopback de la salida predeterminada de Windows o, con `Audio.FollowAppOutput` activado, de la salida en la que
   suena la app (`outputDeviceId`, que `StartMeetingSession` toma de `AppOutput(tracker)`: null mientras la opción
   está desactivada).
4. Se guarda la lista de pistas, de modo que un fallo a partir de aquí todavía sabe qué archivos pertenecen a la
   reunión.
5. Si algo falla (dispositivo ocupado, sin micrófono), la sesión a medio hacer se borra, el error va al estado, y
   el bucle **lo vuelve a intentar 30 s después** (`RetryDelay`) mientras la app siga reteniendo el micrófono.

El icono junto al reloj nota que `State` pasa a `Recording` en su siguiente refresco y muestra el globo *Recording
started* (mira el [paso 10](#se-avisa-al-usuario)).

---

## 4. Grabación de dos pistas

[`DualTrackRecorder`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) graba:

| Pista | Origen | Archivo |
|---|---|---|
| **Me** | el micrófono, con `WasapiCapture` (dirigido por eventos, buffers de 100 ms) | `me.wav` |
| **Others** | un loopback de la salida por defecto o, con `Audio.FollowAppOutput` activado, de la salida en la que suena la app de la reunión (la por defecto mientras no se conoce), con `WasapiLoopbackCapture` (`Audio.CaptureSystemAudio`) | `others.wav` |

Ambas comparten **un mismo reloj**, un `Stopwatch` iniciado en `Start`. Cada `TrackWriter` convierte lo que recibe
(cualquier frecuencia, cualquier número de canales, float o int) a **PCM de 16 bits mono a 16 kHz**, el formato que
espera Whisper, y mantiene el archivo alineado con el reloj: el loopback no entrega **nada** mientras el equipo
está en silencio, así que un temporizador de 2 s rellena `others.wav` con silencio (`PadToClock`). Por eso
`[00:12:31]` es el mismo instante en ambos archivos y en la transcripción. Cada escritor vuelca a disco cada 5 s.

```mermaid
sequenceDiagram
    participant MIC as thread del micrófono WASAPI
    participant LB as thread de loopback WASAPI
    participant T as temporizador de relleno (2 s)
    participant W1 as TrackWriter me.wav
    participant W2 as TrackWriter others.wav
    participant CLK as Stopwatch
    MIC->>W1: DataAvailable(buffer)
    W1->>CLK: Elapsed? rellena huecos > 300 ms
    W1->>W1: mono → 16 kHz → PCM16, escribe
    LB->>W2: DataAvailable(buffer) (solo cuando algo suena)
    T->>W2: PadToClock(): silencio hasta el reloj
```

El grabador también expone `MicLevel` y `SystemLevel` (los dos medidores del dashboard y de la app) y `Elapsed`.
Detalles: [Audio](../03-modules/core-audio.md), [Muestreo y PCM](../08-concepts/sampling-and-pcm.md),
[Formato de archivo WAV](../08-concepts/wav-file-format.md).

---

## 5. Mientras la reunión sigue

Cada tic de detección hace algo más que vigilar el micrófono.

### El nombre de la reunión

`SampleTitle` pide a `MeetingTitleSampler`, como mucho cada 10 s, los títulos de las ventanas de la app de la
reunión (`WindowTitleSource`), se queda con los nombres de reunión que haya entre ellos
(`MeetingTitle.FromWindowTitle`: "Sprint Review | Microsoft Teams" → "Sprint Review"; los chats y las páginas de la
app no son nombres) y guarda el **visto más a menudo** en `session.Title`. Acaba en el nombre del archivo
(`1400-ms-teams-sprint-review.md`) y en la cabecera de la transcripción.

### Seguir al micrófono y a la salida

Si el tracker informa de que la app de la reunión ahora captura desde **otro dispositivo** (`tracker.CurrentDeviceId`
cambió) o, con `Audio.FollowAppOutput` activado, suena en **otra salida** (`tracker.CurrentOutputDeviceId` cambió,
pasado por `AppOutput`), `FollowDevices` llama a `recorder.SwitchMicrophone(micDeviceId)` o a
`recorder.SwitchOutput(outputDeviceId)`, que traslada esa captura en un thread del pool. Cuando el loopback no es el
de la app (la opción desactivada, o la salida de la app todavía desconocida), si Windows cambia la **salida por
defecto** (se conectan unos auriculares Bluetooth), el `OnDefaultDeviceChanged` del grabador traslada el loopback. Si un dispositivo desaparece, `RecordingStopped`
provoca un reinicio en el dispositivo por defecto actual, como mucho 20 veces seguidas (`RestartBudget`). Mira
[Cambio de dispositivo](#cambio-de-dispositivo).

### Capturas de pantalla

`Shift+Win+X` (el thread de `ScreenshotHotkey`) captura la ventana que está delante y llama a
`engine.SaveScreenshot(png, window)`. Bajo el lock, el motor reserva la ruta futura de la transcripción
(`TranscriptWriter.ReserveBasePath`) y guarda `00-12-34.png` directamente en la carpeta de transcripciones. Una
reunión con una captura de pantalla nunca se descarta por demasiado corta. Mira [CLI: capturas de pantalla](../03-modules/cli-screenshots.md).

### Transcripción en vivo

Cada tic también llama a `TranscribeWhileRecording()`:

```csharp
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

var live = _live ??= new LiveTranscription(/* the session, the transcriber and diarizer factories,
                                              and, with a companion, the track labels and OnLivePass */);
var interval = pace?.Interval ?? LivePassInterval;
if (live.LastPass is not { } last || recorded - last >= interval)
{
    // The speakers are told apart at the usual pace whatever the pace of the passes (it runs on the processor).
    var diarize = live.LastDiarization is not { } told || recorded - told >= LivePassInterval;
    live.TryStartPass(recorded, pace?.Margin, diarize);
}
```

Cada `LivePassInterval` (2 min) de grabación, y solo mientras **no se esté transcribiendo otra reunión** (un modelo
de Whisper a la vez), empieza una pasada en un thread del pool. El acompañante (la detección de tareas,
[más abajo](#detección-de-tareas-opcional)) puede pedir otro ritmo; sin él, o cuando responde `null`, no cambia
nada:

1. `PretranscribeAsync` en cada pista: detección de actividad de voz, y luego Whisper en cada fragmento de voz que
   **termine al menos 30 s antes del final** del archivo (`PcmTrackReader.LiveMargin`, la parte donde una frase
   puede seguir en curso; en su lugar, el margen del acompañante, cuando fijó uno). El texto de cada fragmento se guarda en `me.wav.chunks.json` / `others.wav.chunks.json`
   (`ChunkCache`), con su inicio y su fin exactos y los ajustes como clave.
2. Después, en paralelo y en unos pocos threads de CPU (`SherpaThreads.For(background: true)`), `Prediarize`
   diariza las ventanas completas de 10 minutos de las pistas que distinguen hablantes, en
   `others.wav.diarization.json`.

Cuando la reunión termina, la transcripción final reutiliza todos los fragmentos que coinciden exactamente, así que
solo los últimos minutos necesitan Whisper. El commit que lo introdujo (`8679dc9`) midió "the final pass took 6 s
instead of 138 s" en una reunión de 22 minutos, con un texto idéntico; la diarización por ventanas (`5ca507b`)
llevó una llamada de 75 minutos de unos 12 minutos a "99 s after it ended". Una pasada que falla 3 veces deja de
intentarlo: "Nothing is lost: what is not transcribed now is transcribed when the meeting ends."

### Detección de tareas (opcional)

Con `TaskDetection.Enabled` activado (y un modelo que pueda ejecutarse: una clave guardada, o el modelo local
descargado), `TaskDetector.Pace` responde `LivePace(15 s, primera pasada a los 15 s, margen 3 s)`
(`IntervalSeconds`, `TaskDetector.FastMargin`). El motor pasa entonces cada 15 s desde los primeros 15 s de la
reunión, incluso con `Transcription.WhileRecording` desactivado; la diarización mantiene su ritmo de 2 minutos.
Cada pasada:

1. transcribe los fragmentos nuevos como arriba y devuelve sus líneas (`PretranscribeAsync(wavPath, speaker, margin, ct)`
   → `LiveTrackPass`);
2. construye un `LiveTranscript`: las dos pistas, sin el eco (`EchoFilter.Remove`), las líneas de un mismo hablante
   unidas (`TranscriptMerger.Merge`, 2 s), en orden de tiempo;
3. se lo entrega a `TaskDetector.OnLivePass`, que escribe `live.md` en la carpeta de la grabación e inicia una
   comprobación, o deja una pendiente si todavía hay otra en curso.

Una comprobación envía al modelo de lenguaje las líneas aún no leídas y los `ContextMinutes` (2) anteriores; cada
tarea encontrada se añade a `tasks.json` en la carpeta de la grabación (la página *Tareas* de la app la muestra como
una tarjeta) y lanza `Found`, que muestra el globo *Task detected*. `Shift+Win+K` (`MarkHere`) añade al instante una
tarjeta provisional, y la siguiente comprobación vuelve a leer los últimos 90 s. El ritmo rápido solo cambia
**cuándo** se transcriben los fragmentos: la transcripción final es la misma. Mira
[Detección de tareas](../03-modules/core-task-detection.md).

---

## 6. Termina la sesión

Cuelgas. La app de la reunión suelta el micrófono. Durante 20 s (`GraceSeconds`) el tracker devuelve `None`:
podría ser un silenciado o un cambio de auriculares. Después, `Ended`, y el motor llama a
`EndSession(discardIfShort: true)`:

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

- `DetachCurrent()` (bajo el lock) detiene y libera el grabador, lo que finaliza ambos archivos WAV, y pone
  `_current = null` y el estado de vuelta en `Listening`. Solo un llamador puede ganarlo: una pausa, una omisión y
  el bucle pueden competir, y los demás reciben `null`.
- `EndedAt` es "ahora". Fíjate en que incluye los 20 s de margen (las pistas también: el grabador seguía en marcha).
  Con `Trigger.CutAfterRelease` activado (desactivado por defecto) se ejecuta `EndSessionAtRelease`: `EndedAt` es
  cuando se soltó el micrófono, y `CutTo` le dice a la cola que recorte ahí las pistas.
- `ReleaseLive()` detiene la pasada en vivo (su modelo de Whisper se descarga); una ventana de diarización que ya se
  está ejecutando se deja terminar en segundo plano.
- `Finish` o bien **borra** la sesión (más corta que `MinSessionSeconds` = 60 s y sin capturas de pantalla: una
  prueba de micrófono, un mensaje de voz) o bien llama a `RequeuePending`, que guarda `Status = Pending` y pone la
  sesión en la cola.
- En ambos casos se avisa antes al acompañante (`OnRecordingEnded(session, discarded)`): con la detección de
  tareas, el archivo de tareas pasa a *Finishing* y el modelo se detiene (un servidor local retendría memoria
  gráfica mientras se transcribe la reunión); una reunión descartada se olvida.

---

## 7. La cola

La cola es un `System.Threading.Channels.Channel<SessionInfo>` (sin límite), más una lista `_waiting` que existe
solo para que el estado pueda mostrarla. Un lado productor (`Enqueue`, al que llaman el bucle, los reintentos y la
recuperación) y **un único** consumidor, el worker:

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

Un solo consumidor significa que **las reuniones se transcriben de una en una**, de la más antigua a la más nueva,
y los detalles de la reunión se escriben en la misma línea de trabajo, antes de la siguiente reunión. Al
acompañante se le avisa **al lado** de la cola (`TellTranscribedAsync`, sin `await`; un fallo solo se registra en el
log), así que la detección de tareas nunca retrasa la siguiente reunión.
`ReadAllAsync(CancellationToken.None)` sigue leyendo hasta que el escritor se **completa** (al apagar), no hasta
que salta un token, así que el bucle vacía la cola en lugar de detenerse a mitad de un elemento. Mira
[Cola productor-consumidor](../08-concepts/producer-consumer-queue.md).

---

## 8. Transcripción

`TranscribeQueuedAsync` marca la sesión como "en transcripción" para el estado, **detiene cualquier pasada en
vivo** (`await StopLive()`: un modelo a la vez; la pasada en vivo de una reunión que se está grabando se retoma más
tarde) y llama a `SessionTranscriber.TranscribeAsync`:

```mermaid
sequenceDiagram
    participant WK as Worker
    participant ST as SessionTranscriber
    participant DISK as session.json
    participant WT as WhisperTranscriber
    participant DZ as SherpaSpeakerDiarizer
    participant TW as TranscriptWriter
    WK->>ST: TranscribeAsync(session)
    ST->>DISK: Status=Transcribing, Attempts++ (guardado)
    loop cada pista (me, others)
        ST->>ST: WavFile.RepairHeader
        ST->>WT: TranscribeTrackAsync(etiqueta "Me"/"Others", useCache)
        WT-->>ST: segmentos (fragmentos reutilizados de ChunkCache)
    end
    ST->>ST: EchoFilter.Remove (líneas Me que repiten Others)
    ST->>DZ: Diarize(others.wav) (espera a una ventana en vivo, reutiliza la caché)
    DZ-->>ST: turnos de hablantes
    ST->>ST: huellas de voz → nombres conocidos, SpeakerAssigner
    ST->>ST: TranscriptMerger.Merge(join gap 2 s)
    ST->>TW: Write(.md) + MeetingAudioExporter (.mp3)
    ST->>DISK: Status=Done, TranscriptPath (guardado)
    ST-->>WK: ruta de la transcripción
```

Paso a paso:

1. **Persistir primero.** `Status = Transcribing`, `Attempts++`, guardado. Si Earshot muere ahora, el intento queda
   contado (la protección contra bucles de fallos de [Recuperación tras un fallo](#recuperación-tras-un-fallo)).
2. **Reparar.** `WavFile.RepairHeader` corrige los tamaños RIFF y data a partir de la longitud real del archivo
   (necesario tras un fallo).
3. **Reconocer.** Un único `WhisperTranscriber` (una sola carga del modelo) para todas las pistas. Para cada pista,
   `TranscribeTrackAsync`: encuentra la voz con el VAD Silero (en ventanas de 5 minutos; un detector de energía si
   falta el modelo VAD), une las regiones cercanas, corta fragmentos de 28 s como máximo y envía cada fragmento a
   Whisper salvo que `ChunkCache` ya lo tenga. Cada segmento recibe la etiqueta de la pista, `Output.MeLabel`
   ("Me") u `Output.OthersLabel` ("Others"). Mira [Transcripción](../03-modules/core-transcription.md) y
   [Detección de actividad de voz](../08-concepts/voice-activity-detection.md).
4. **Eco.** Con altavoces en lugar de auriculares, el micrófono también oye a los demás. `EchoFilter.Remove`
   descarta un segmento *Me* que se solapa en el tiempo con un segmento *Others* y dice casi las mismas palabras
   (`Transcription.RemoveEcho`). Mira [Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md).

El progreso que se informa por el camino (`TranscriptionProgress`: Transcribing, Diarizing, Saving, con un paso de
1 o 2) es lo que muestran la barra del dashboard, la insignia naranja del icono junto al reloj y la app. Pasa por
`InlineProgress<T>`, que informa en el thread que llama, en orden: "unlike `Progress<T>`, which posts each report
to the thread pool, so a late 'transcribing 100%' could land after 'saving'".

---

## 9. Diarización, combinación, escritura, exportación

### Diarización (opcional)

Si `Transcription.Diarization` está activado (y `DiarizeMicrophone` para reuniones presenciales), `Diarize` se
ejecuta en las pistas de destino:

1. `SherpaSpeakerDiarizer.Diarize` toma un `SemaphoreSlim` por archivo, así que si una ventana en vivo todavía se
   está diarizando, **la espera** y luego reutiliza su resultado de `others.wav.diarization.json`. Solo se calculan
   las ventanas que aún no están hechas.
2. Las ventanas se unen en los hablantes de la reunión mediante sus huellas de voz (`SpeakerLinker`).
3. La huella de voz de cada hablante se compara con `voices.json` (`SpeakerRecognizer.Match`,
   `Transcription.VoiceThreshold`): una voz conocida recibe su **nombre**.
4. `SpeakerAssigner.Assign` vuelve a etiquetar cada segmento *Others* con el hablante que más se solapa con él
   ("Speaker 1", o el nombre). En el micrófono de una reunión con dos pistas la etiqueta es "Me / Speaker 1".
5. Las huellas se guardan como `others.wav.voices.json`, para que `earshot voices add --transcript` pueda aprender
   una voz de esta reunión más adelante.

Cualquier excepción aquí (salvo la cancelación) se registra en el log y **se conservan las etiquetas genéricas**.
Mira [Diarización](../03-modules/core-diarization.md) y [Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md).

### Combinación

`TranscriptMerger.Merge(segments, JoinGap = 2 s)` intercala todas las pistas por hora de inicio y une los segmentos
consecutivos del mismo hablante separados por menos de 2 s en un solo párrafo.

### Escritura

`TranscriptWriter.Write` elige la ruta a partir de `Output.FileNameTemplate`
(`{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}`), o la que reservó la primera captura de pantalla; copia o enlaza
las capturas; llama a `MeetingAudioExporter.Export` para guardar el audio de la reunión al lado; y luego escribe el
Markdown con su cabecera YAML (app, inicio, fin, duración, idioma detectado, modelo, runtime, carpeta `audio:`,
título) y la marca `generator: Earshot`. Detalles: [Salida](../03-modules/core-output.md),
[Markdown y front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md).

Una reunión **sin voz** también recibe una transcripción (`writeWhenEmpty: !session.Continuous`), para que puedas
ver que se grabó; un fragmento *continuo* en silencio no escribe nada.

### Exportación del audio

`MeetingAudioExporter` mezcla las pistas (comparten el reloj, "so mixing them is just adding them"), remuestrea a
32 kHz (lo que acepta el codificador MP3 de Windows) y codifica MP3 mono a 48 kbps mediante Media Foundation:
"about 21 MB per hour". `Output.TranscriptAudio` elige `Meeting`, `Me`, `Others`; `Output.TranscriptAudioFormat`,
`Mp3` o `Wav`. Un fallo aquí se registra en el log y nunca hace perder la transcripción. Mira
[MP3 y compresión de audio](../08-concepts/mp3-and-audio-compression.md).

### Listo

`Status = Done`, `TranscriptPath` guardado. Con `Audio.KeepAudio = false` la carpeta de la sesión (WAV, cachés) se
borra ahora; si no, se queda hasta la retención, enlazada desde la línea `audio:` de la transcripción.

---

## 10. Después de la transcripción

De vuelta en `TranscribeQueuedAsync`:

```csharp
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
```

### El hook `OnSessionComplete`

Si configuraste un comando, `SessionHook` inicia `cmd.exe /d /s /c "<command>"`, oculto, con la reunión en
variables de entorno (`EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`,
`EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`), "so paths never need quoting". Es **lanzar y olvidar** (`_ =`): la cola
no lo espera. Earshot lo vigila hasta 30 minutos, registra en el log su código de salida y nunca deja que afecte a
la reunión. Mira [Variables de entorno](../08-concepts/environment-variables.md).

> ⚠️ **Cuidado.** El hook empieza **antes** de que se escriban los detalles de la reunión (paso siguiente), así que
> un hook que copie la reunión a otro lugar todavía no encontrará `<name>.details.json`.

### Detalles de la reunión (opcional)

Si `Details.Generate` está activado, el worker llama a continuación a `WriteDetailsAsync` → `DescribeAsync` →
`DetailsGenerator.DescribeAllAsync`. Con el modelo local toma el turno de toda la máquina (`details.lock`), inicia
`llama-server.exe` (proceso hijo en un job object, `127.0.0.1`, clave aleatoria, `--offline`), pide los detalles en
JSON, escribe `<name>.details.json` y mata el servidor. Con un proveedor de IA envía el texto de la transcripción a
su API. Un fallo es una advertencia en el log; la cola sigue. Mira
[Detalles de la reunión](../03-modules/core-details.md) y [Modelos de lenguaje](../02-fundamentals/05-language-models-local-and-api.md).

### Tareas (opcional)

Con la detección de tareas activada, `TaskDetector.OnTranscribedAsync` espera a la última comprobación en vivo, lee
las líneas de la transcripción a las que las pasadas en vivo no habían llegado (una comprobación más, con el modelo
arrancado de nuevo; con el modelo local, antes espera el mismo turno de toda la máquina que los detalles,
`details.lock`, y solo lo devuelve después de detener su servidor, para que dos modelos nunca compartan la tarjeta
gráfica) y mueve el archivo junto a la transcripción como `<name>.tasks.json` con `TaskStore.Move`: bajo
el lock de los archivos de tareas y a partir del archivo en disco, así que una tarea que la app marcó como enviada
mientras tanto sigue enviada. Después, `Finished` muestra el globo *Tasks from the meeting* cuando todavía quedan
tareas nuevas (salvo con `TaskDetection.Notify = off`).

### Se avisa al usuario

Nada en el motor "notifica". Solo cambia su estado; el **publicador del estado** escribe `status.json` cada
segundo; el **icono junto al reloj** (y el dashboard, y la app) lo lee y lo compara con lo que vio la última vez
(`TrayIcon.Notices`):

| Cambio detectado | Globo |
|---|---|
| `State` pasó a `Recording` | *Recording started* — "{app} is using the microphone." |
| `LastTranscript` cambió | *Transcript ready* — al hacer clic se abre el archivo |
| El número de `Failed` creció | *Transcription failed* — "Its audio is kept: right-click this icon and choose Retry." |
| `LastError` cambió | *Earshot problem* |

El icono recibe un punto rojo mientras graba, una insignia gris de pausa mientras está en pausa, y una insignia
naranja que se va llenando con el progreso de la cola mientras transcribe (`TrayIcon.Describe`). Los globos
respetan `Output.Notifications`.

La detección de tareas es la excepción: se ejecuta en el propio proceso del grabador, así que sus globos (*Task
detected*, *Tasks from the meeting*, *Task marked*) vienen directamente de `TaskDetector` (sus eventos `Found` y
`Finished`, y `MarkHere` del atajo) a través de `TrayIcon.ShowForPage`, y un clic abre la app en su página *Tareas*
(`AppPageRequest`).

---

## 11. Treinta días después: la retención

`RunCommand.RetentionLoopAsync` ejecuta `RetentionService.Run` al arrancar y después cada hora (en un thread del
pool, `Task.Run`). Con `Retention.Days = 30` y lo demás como en una instalación nueva, borra:

- los MP3 de las transcripciones de más de 30 días (`DeleteTranscriptAudio`). La transcripción en sí se queda, sin el
  enlace al MP3 y con sus capturas de pantalla, `.summary.md` y `.details.json`; con `DeleteTranscripts` activado, se borra junto con todo eso
  (solo las escritas por Earshot: comprueba la marca `generator: Earshot` dentro del archivo);
- las carpetas de sesión de más de 30 días que están **terminadas**. Las sesiones que aún no se han transcrito,
  incluidas las `Failed`, nunca se borran ("their audio is all there is", commit `1faac82`);
- con `TaskDetection.KeepDays = 30`, las listas de tareas (`<name>.tasks.json`) de reuniones terminadas que
  empezaron hace más de 30 días, aunque su transcripción se quede (`DeleteOldTaskLists`); una transcripción que se
  borra se lleva su lista de tareas.

Mira [Retención](../03-modules/core-retention.md).

---

## Cronología de una reunión

Una llamada de Teams *ilustrativa* de 45 minutos, con los ajustes por defecto, en un equipo con GPU:

| Hora | Qué pasa | Quién |
|---|---|---|
| 13:59:58 | Teams abre el micrófono | — |
| 14:00:00 | Tic: tracker → `Started`; carpeta `20261205-140000-ms-teams`, `session.json` (Recording) | `RecordingEngine`, `SessionStore` |
| 14:00:01 | Globo del icono junto al reloj *Recording started* | `TrayIcon` |
| 14:00:10 | Se lee el título de la ventana: "Sprint Review" | `MeetingTitleSampler` |
| 14:00:15, 14:00:30... | (solo con la detección de tareas activada) Una pasada en vivo cada 15 s, hasta 3 s por detrás; las líneas nuevas van al modelo; una tarea encontrada se vuelve una tarjeta y un globo | `LiveTranscription`, `TaskDetector` |
| 14:02:00 | Primera pasada en vivo: fragmentos hasta las 14:01:30 | `LiveTranscription` |
| 14:04:00, 14:06:00... | Más pasadas; a partir de las 14:10:00 se diariza la primera ventana de 10 minutos | `LiveTranscription` |
| 14:45:00 | Cuelgas; Teams suelta el micrófono | — |
| 14:45:20 | Fin del margen: `Ended`; grabador detenido; pasada en vivo detenida; `Pending`, en cola | `RecordingEngine` |
| 14:45:20 | Worker: `Transcribing`; solo los últimos minutos van a Whisper | `SessionTranscriber` |
| 14:46:30 | Diarización de la última ventana; nombres; combinación; se escriben `.md` + `.mp3`; `Done` | `SessionTranscriber`, `TranscriptWriter` |
| 14:46:31 | Se inicia el hook; globo del icono junto al reloj *Transcript ready* | `SessionHook`, `TrayIcon` |
| 14:46:31 | (detección de tareas activada) Última comprobación sobre la transcripción final; `tasks.json` se mueve junto a ella | `TaskDetector` |
| 14:46:40 | Se escribe `.details.json` (si está activado) | `DetailsGenerator` |
| +30 días | La retención borra el audio (y la transcripción, si así se configura) | `RetentionService` |

---

## Cuando las cosas no salen según lo previsto

### Recuperación tras un fallo

```mermaid
sequenceDiagram
    participant OLD as Grabador (muere)
    participant DISK as recordings\...\session.json
    participant NEW as Grabador (siguiente arranque)
    OLD->>DISK: Status = Recording (pistas escribiéndose)
    Note over OLD: fallo / corte de luz / proceso matado
    NEW->>DISK: FindUnfinished(): Recording, Pending, Transcribing
    alt Transcribing y Attempts ≥ 3
        NEW->>DISK: Status = Failed ("Earshot stopped while transcribing")
    else Recording
        NEW->>DISK: EndedAt = hora de última escritura de los WAV
        NEW->>NEW: RequeuePending → cola
    else Pending / Transcribing (< 3 intentos)
        NEW->>NEW: RequeuePending → cola
    end
```

`RecoverUnfinished` maneja todos los estados interrumpidos. La protección contra un **bucle de fallos** (una
reunión cuya transcripción tumba a Earshot se reintentaría en cada arranque, para siempre) es el contador
`Attempts`, guardado *antes* de cada intento. Tras `SessionStore.MaxAttempts` (3) la reunión queda `Failed`, se
conserva y se muestra en el icono junto al reloj, a la espera de `earshot retry`. El commit `1faac82` describe
cómo se probó "with a corrupt track (three Whisper failures, then a successful retry through the running
recorder)".

Un fallo que **no** es una caída (una excepción) sigue `RecordFailure`: si quedan intentos, la sesión vuelve a
`Pending` y se pone de nuevo en cola tras 30 s (`RetryLaterAsync`); sin intentos, se une a la lista de fallidas y
`LastError` explica cómo reintentar.

Una reunión seguida por la detección de tareas deja `tasks.json` en su carpeta. Si Earshot se reinició entretanto,
el nuevo `TaskDetector` no conoce la reunión; cuando se escribe su transcripción, `OnTranscribedAsync` sigue a
partir de ese archivo (hasta dónde se leyó, `ReadSeconds`), salvo que el usuario hubiera pausado la detección para
ella.

### Pausa

*Pause recording for 1 hour* (menú del icono junto al reloj), `earshot pause --minutes 30`, o la app:

1. El icono junto al reloj llama a `engine.Pause` directamente (mismo proceso); la CLI y la app escriben
   `pause.json` y señalan el evento Pause, y el motor llama a `ApplySavedPause`.
2. `PauseUntil` fija `_pausedUntil`, **termina la reunión actual** con `EndSession(discardIfShort: true)` (lo
   grabado se conserva y se transcribe) y pone el estado en `Paused`.
3. `StartSession` se niega a empezar mientras está en pausa. `EndPauseWhenDue`, en cada tic, reanuda cuando llega
   la hora.
4. La pausa está en `pause.json`, así que un reinicio a mitad (una actualización) sigue en pausa.

### Omitir ("Don't record this meeting")

`earshot skip` / el elemento del menú del icono junto al reloj / la app → `engine.DiscardCurrent()`:

- `_skipCurrentMeeting = true`, para que el bucle **no** inicie una sesión nueva para la misma reunión mientras la
  app siga reteniendo el micrófono;
- `DiscardCurrentSession` detiene el grabador, espera a que la pasada en vivo suelte los archivos, avisa al
  acompañante (la detección de tareas olvida la reunión; su `tasks.json` se va con la carpeta), borra las
  capturas de pantalla y la carpeta de la sesión. Una ventana de diarización que todavía se esté ejecutando vuelve a
  borrar la carpeta cuando termina, para que no quede nada.

El indicador se limpia cuando el tracker informa de `Ended` o `Switched` ("a discarded meeting is over (or another
one began)").

### Detención y apagado

`earshot stop`, *Exit Earshot* en el menú del icono junto al reloj, el reinicio desde la app, `Ctrl+C` en
`--foreground`, cerrar su consola, o una actualización terminan todos en `cts.Cancel()`:

```mermaid
sequenceDiagram
    participant C as earshot stop
    participant EV as evento Stop
    participant RC as RunEngineAsync
    participant EN as RecordingEngine
    participant WK as Worker
    C->>EV: Set()
    EV->>RC: callback: cts.Cancel()
    RC->>EN: PeriodicTimer lanza OperationCanceledException
    EN->>EN: finally: EndSession(discardIfShort: false)<br/>→ sesión Pending (guardada), en cola
    EN->>EN: _queue.Writer.TryComplete(), estado Stopped
    WK->>WK: vacía la cola: token cancelado → la salta (sigue Pending)
    WK-->>EN: el worker termina (una transcripción en curso se<br/>cancela → vuelve a Pending)
    EN->>EN: StopLive()
    RC->>RC: await de todas las tareas, finally: StatusFile.Delete()
    RC-->>C: el proceso termina, se cierra el handle del mutex
    C->>C: consulta IsRunningElsewhere() cada 250 ms (15 s máx.)
```

La reunión que se está grabando **nunca se pierde ni se queda en nada**: se finaliza y pasa a `Pending`, y el
siguiente arranque la transcribe ("an ongoing recording is finalized and transcribed on the next start", README).
Aquí se conserva incluso una muy corta (`discardIfShort: false`).

### Suspensión e hibernación

Mientras el equipo está suspendido no se ejecuta nada, pero el `Stopwatch` de la grabación sigue contando; al
despertar, los `TrackWriter` rellenarían ambas pistas con toda la pausa en silencio, y la reunión "terminaría" a la
mañana siguiente. El commit `d6fa32d` lo corrigió sin ninguna API de eventos de energía, detectando el **hueco
entre tics**:

```csharp
internal static readonly TimeSpan SleepGapThreshold = TimeSpan.FromSeconds(60);

private void EndSessionAfterSleep(DateTimeOffset now)
{
    // ...
    if (_lastTick is not { } last || now - last < SleepGapThreshold || _current is null)
    {
        return;
    }
    // ...
    EndSessionAt(lastTick, recorded);
}
```

`EndSessionAt` termina la reunión **en el último tic antes del hueco** y anota en `CutTo` la longitud grabada en ese
tic; la cola recorta cada pista a esa longitud antes de la transcripción (`WavFile.Truncate`). Si la
app de la reunión sigue reteniendo el micrófono al despertar, el siguiente tic inicia una sesión nueva. El commit
informa de la prueba real: "freezing a recording Earshot for 90 s: the first meeting ended at the freeze with 22 s
of audio, and a second one recorded the rest".

### Cambio de dispositivo

| Evento | Quién lo nota | Qué pasa |
|---|---|---|
| La app de la reunión pasa a otro micrófono | `MicActivityTracker` (`CurrentDeviceId`) | `FollowDevices` → `SwitchMicrophone` → la captura del micrófono se reinicia en ese dispositivo; la pista mantiene su reloj. |
| La app de la reunión cambia a otra salida (altavoces → auriculares), con `Audio.FollowAppOutput` activado | `MicActivityTracker` (`CurrentOutputDeviceId`) | `FollowDevices` → `SwitchOutput` → el loopback se reinicia en esa salida; la pista mantiene su reloj. |
| Windows cambia la salida por defecto (se conectan unos auriculares), mientras el loopback no es el de la app (`Audio.FollowAppOutput` desactivado, lo predeterminado, o la salida de la app desconocida) y `Audio.SystemDevice` no está definido | `DualTrackRecorder.OnDefaultDeviceChanged` (un `IMMNotificationClient`) | El loopback pasa a la nueva salida (commit `0d850aa`: antes, "the rest of the meeting had no 'Others' audio"). |
| Un dispositivo desaparece (desenchufado) | `RecordingStopped` de NAudio | `HandleStopped` → reinicio en el dispositivo por defecto tras 1 s; como mucho 20 reinicios seguidos (`RestartBudget`), y la cuenta se reinicia tras un minuto de captura estable. |
| Un dispositivo fijado (`Audio.MicDevice`, `Audio.SystemDevice`) | — | Se respetan los dispositivos fijados: no se sigue a nadie. |

Los callbacks de Windows llegan en threads de trabajo de audio, que no deben bloquearse, así que cada cambio se
pasa al thread pool con `Task.Run`. Mira [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md).

### Reuniones seguidas

- **Apps distintas** (sales de una pestaña de Meet y entras en Teams): cuando la app que inició la sesión lleva
  `GraceSeconds` sin aparecer mientras otra app relevante retiene el micrófono, el tracker devuelve `Switched`; el
  motor termina la primera sesión e inicia una nueva (commit `e4925b2`). Dos transcripciones.
- **La misma app, con una pausa de más de 20 s entre medias**: `Ended`, y luego `Started`. Dos transcripciones.
- **La misma app, directamente a la siguiente llamada** (el micrófono nunca queda libre 20 s): el tracker no puede
  distinguir las reuniones; se convierten en **una** sola sesión y una sola transcripción.

### La transcripción está desactivada

Con `Transcription.Enabled = false` ("solo grabar"), `SessionTranscriber` guarda los archivos de audio configurados
en la carpeta de la sesión (`meeting.mp3`, `meeting.me.mp3`...), borra los WAV si `Audio.KeepAudio` está
desactivado, marca la sesión como `Done`, y el hook se ejecuta sin `EARSHOT_TRANSCRIPT` (commit `8873025`). La
transcripción en vivo tampoco se ejecuta, ni la detección de tareas (necesita la transcripción: su estado dice
"transcription is off").

### Modo continuo

Con `Trigger.Mode = Continuous`, `ContinuousLoopAsync` hace tic cada segundo y graba sesiones "continuas" de
`Trigger.ChunkMinutes` (15) una tras otra, sin detección. Los fragmentos no cuentan como "ocupado" para las
actualizaciones (`IsBusy`), y los fragmentos en silencio no producen ningún archivo.

### Llega una actualización durante una reunión

`UpdateLoopAsync` descarga la versión nueva pero espera (`while (engine.IsBusy) await Task.Delay(10 s)`) hasta que
no se esté grabando ni transcribiendo ninguna reunión. Entonces pone `RestartRequest.Pending`, cancela `cts`, y se
ejecuta el apagado normal. Tras `EngineControl.Release()`, `Program.cs` instala el ejecutable nuevo y lo inicia con
los mismos argumentos, `EARSHOT_BACKGROUND=1` y `--after-update <old pid>`. El proceso nuevo espera a que el viejo
termine, elimina el archivo `.old` y empieza a grabar. Mira [Actualizaciones](../03-modules/core-updates.md).

---

## Autoevaluación

1. Una reunión duró 45 s y hiciste una captura de pantalla. ¿Se transcribe?
   <details><summary>Respuesta</summary>Sí. `Finish` descarta una sesión más corta que `MinSessionSeconds` solo cuando no tiene capturas de pantalla: "A meeting with screenshots is kept however short it was: the user asked for them."</details>
2. ¿Por qué la transcripción de una reunión aparece solo un minuto o dos después de que termine, aunque haya durado una hora?
   <details><summary>Respuesta</summary>La transcripción en vivo la fue transcribiendo cada 2 minutos en `ChunkCache` y diarizó las ventanas completas en `DiarizationCache`; la pasada final reutiliza todo eso, así que solo se procesan los últimos minutos (más el margen de 30 s).</details>
3. Earshot se detiene en mitad de una reunión con `earshot stop`. ¿Cuál es el estado de la sesión en disco, y cuándo se transcribe?
   <details><summary>Respuesta</summary>`EndSession(discardIfShort: false)` la finaliza y `RequeuePending` guarda `Pending`; el worker ve el token cancelado y la salta. El `RecoverUnfinished` del siguiente arranque la pone en cola.</details>
4. ¿Cómo nota Earshot que el equipo se suspendió, y qué hace?
   <details><summary>Respuesta</summary>Dos tics separados por más de 60 s (`SleepGapThreshold`). Termina la reunión en el último tic antes del hueco, recorta las pistas a lo grabado hasta entonces, e inicia una sesión nueva en el siguiente tic si la app sigue reteniendo el micrófono.</details>
5. ¿Qué impide que una reunión cuya transcripción tumba a Earshot se reintente para siempre?
   <details><summary>Respuesta</summary>`Attempts` se incrementa y se guarda antes de cada intento. `RecoverUnfinished` marca como `Failed` una sesión `Transcribing` con `Attempts ≥ 3` en lugar de ponerla en cola.</details>
6. ¿Quién muestra el globo "Transcript ready", y cómo lo sabe?
   <details><summary>Respuesta</summary>`TrayIcon`, en su refresco de 1 s: lee `status.json`, y `Notices` ve que `LastTranscript` es distinto del de la instantánea anterior.</details>
7. ¿Por qué el motor detiene la pasada en vivo antes de transcribir una reunión de la cola?
   <details><summary>Respuesta</summary>Solo se carga un modelo de Whisper a la vez (memoria y GPU). La pasada en vivo se retoma en un tic posterior, cuando no hay nada transcribiéndose ni esperando.</details>
8. Sales de una llamada de Google Meet y, 5 segundos después, entras en una llamada de Teams. ¿Cuántas transcripciones?
   <details><summary>Respuesta</summary>Dos. Chrome dejó de verse mientras Teams retiene el micrófono; tras `GraceSeconds` (20 s) el tracker devuelve `Switched`. (Si fuera la misma app pasando directamente a otra llamada, sería una sola.)</details>
9. Con la detección de tareas activada, las pasadas en vivo se ejecutan cada 15 s con un margen de 3 s. ¿Cambia la transcripción final?
   <details><summary>Respuesta</summary>No. `ChunkCache` usa como clave de cada fragmento su inicio y su fin exactos: un fragmento cortado de otra forma mientras la reunión seguía simplemente se vuelve a transcribir al final. Solo cambia **cuándo** se transcriben los fragmentos; la diarización mantiene su ritmo de 2 minutos.</details>
