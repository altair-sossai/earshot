# Concurrencia y procesos

[← Publicación en .NET](06-dotnet-publishing.md) · [Fundamentos](01-digital-audio.md) · [Inicio](../README.md) · Siguiente: [WPF y MVVM →](08-wpf-and-mvvm.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Earshot hace muchas cosas a la vez. Comprueba el micrófono cada 2 segundos. Escribe dos archivos de audio mientras
llega el sonido. Transcribe una reunión mientras graba la siguiente. Responde a `earshot stop` desde otra ventana.
Muestra un icono junto al reloj, escucha un atajo de captura de pantalla y quizá ejecuta un modelo de lenguaje en un
proceso hijo. Todo esto ocurre en un solo **proceso**, con muchos **threads** (hilos) y **tasks** (tareas), mientras
otros procesos de Earshot lo vigilan.

Esta página enseña desde cero las herramientas que da .NET para eso y luego muestra exactamente dónde y por qué
Earshot usa cada una.

> 📖 **Desde cero:** [Proceso y thread](../08-concepts/process-and-thread.md),
> [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md),
> [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md),
> [Comunicación entre procesos](../08-concepts/inter-process-communication.md) y
> [Cola productor-consumidor](../08-concepts/producer-consumer-queue.md).

- [Parte 1: las herramientas](#parte-1-las-herramientas)
- [Parte 2: los threads del grabador](#parte-2-los-threads-del-grabador)
- [Parte 3: entre procesos](#parte-3-entre-procesos)
- [Parte 4: el apagado](#parte-4-el-apagado)
- [¿Y si...?](#y-si)
- [Pruebas](#pruebas)
- [Autoevaluación](#autoevaluación)

---

## Parte 1: las herramientas

### Procesos y threads

Un **proceso** es un programa en ejecución. Tiene su propia memoria: un proceso no puede leer las variables de
otro. Un **thread** es un camino de ejecución dentro de un proceso. Todos los threads de un proceso comparten su
memoria, así que pueden leer y escribir los mismos objetos. Esa compartición es útil y también la fuente de la
mayoría de los bugs de esta página.

Windows decide qué thread se ejecuta en qué núcleo de la CPU, y cuándo. Un thread puede detenerse en mitad de
cualquier línea y reanudarse más tarde. Nunca sabes en qué orden se ejecutan dos threads, salvo que hagas que se
pongan de acuerdo.

> 💡 **Analogía.** Un proceso es una cocina; los threads son los cocineros que hay en ella. Los cocineros comparten
> la nevera (la memoria). Dos cocineros que cogen el último huevo en el mismo momento son una *condición de
> carrera* (race condition). La analogía deja de funcionar con la velocidad: un thread real puede ser interrumpido
> entre "mirar en la nevera" y "coger el huevo", millones de veces por segundo.

Más en [Proceso y thread](../08-concepts/process-and-thread.md).

### El thread pool

Crear un thread es caro (alrededor de 1 MB de pila y una llamada al kernel; cifra *ilustrativa*). Por eso .NET
mantiene un **thread pool** (grupo de threads): un conjunto de threads de trabajo que reutiliza para tareas cortas.
Cuando escribes `Task.Run(work)`, `work` se ejecuta en un thread del pool. Cuando un temporizador se dispara, o un
`await` se reanuda, el código normalmente continúa también en un thread del pool.

Earshot crea solo unos pocos threads a mano, y cada uno tiene un motivo (consulta la
[Parte 2](#parte-2-los-threads-del-grabador)). Todo lo demás se ejecuta en el pool.

### Task y async/await

Una `Task` es un objeto que dice "este trabajo terminará más tarde". Una `Task<T>` además dará un valor. Puedes
esperar una task, combinar tasks o adjuntar código que se ejecute cuando termine.

`async` y `await` te permiten escribir código que espera sin bloquear un thread:

```csharp
// RunCommand.cs, PublishStatusAsync (shortened)
while (!engineTask.IsCompleted)
{
    StatusFile.Write(snapshot());
    await Task.WhenAny(engineTask, Task.Delay(1000));
}
```

En el `await`, el método vuelve a quien lo llamó. Ningún thread se queda esperando a que pase el segundo. Cuando el
retardo termina (o el motor acaba, lo que ocurra primero: eso es lo que significa `Task.WhenAny`), el resto del
método se ejecuta, normalmente en un thread del pool.

> ⚠️ **Cuidado.** `async` no significa "en otro thread". Un método `async` se ejecuta en el thread de quien lo llama
> hasta su primer `await` sobre algo que todavía no ha terminado. El trabajo pesado de CPU (Whisper, diarización)
> necesita `Task.Run` para salir del thread de quien llama.

#### Por dentro: qué hace el compilador

El compilador de C# convierte un método `async` en una pequeña **máquina de estados**: una clase con un campo por
cada variable local y un número para "dónde estamos". Cada `await` se convierte en "guardar el estado, registrar un
callback en la task, volver". El callback vuelve a llamar a la máquina de estados, que salta al lugar guardado. Por
eso las variables locales sobreviven a través del `await`, y por eso un `lock` no puede contener un `await` (el
código después del `await` puede ejecutarse en otro thread, y un `lock` pertenece a un thread).

### Temporizadores

| Temporizador | Cómo se dispara | Dónde en Earshot |
|---|---|---|
| `PeriodicTimer` | Haces `await timer.WaitForNextTickAsync(token)` en un bucle; un tick cada vez, nunca solapados. | El bucle del motor (`RecordingEngine.MicActivityLoopAsync`, cada `Trigger.PollSeconds`, 2 s), el modo continuo (1 s), `ConfigReloader.RunAsync` (2 s). |
| `Task.Delay` | Una task que se completa después de un tiempo. | El estado cada 1 s, la retención cada hora, el reintento después de `RetryDelay` (30 s), las comprobaciones de actualizaciones. |
| `System.Threading.Timer` | Llama a un método en un thread del pool en cada periodo; las llamadas *pueden* solaparse. | El temporizador de relleno de `DualTrackRecorder` (cada 2 s, rellena la pista del sistema hasta el reloj). |
| `DispatcherTimer` | Se dispara en el thread de la interfaz de WPF. | El `StatusMonitor` de la app (cada 600 ms). |

`PeriodicTimer` es la opción principal para los bucles porque un tick lento nunca se solapa con el siguiente: si un
tick tarda 5 s, el temporizador simplemente informa de un tick enseguida y sigue. `RecordingEngine` lo construye con
un `TimeProvider`, para que las pruebas puedan hacer avanzar el tiempo sin esperar (consulta [Pruebas](#pruebas)):

```csharp
// RecordingEngine.cs, MicActivityLoopAsync
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
do
{
    // ... one tick: check the microphone, start/end sessions, sample the title, live transcription
}
while (await timer.WaitForNextTickAsync(cancellationToken));
```

El `do ... while` ejecuta el primer tick de inmediato y luego espera al siguiente.

### Cancelación

.NET detiene el trabajo **pidiéndolo**, no por la fuerza. Un `CancellationTokenSource` (CTS) es la parte que lo
pide; su `Token` se pasa al trabajo. El trabajo comprueba el token, o lo pasa a métodos que lo comprueban. Cuando
se cancela, esos métodos lanzan `OperationCanceledException`.

```mermaid
flowchart LR
    CTS["CancellationTokenSource (cts)"] -- ".Token" --> T1["engine.RunAsync(token)"]
    CTS -- ".Token" --> T2["ReloadLoop(token)"]
    CTS -- ".Token" --> T3["RetentionLoop(token)"]
    X["Ctrl+C / evento de parada / Exit del icono / actualización"] -- "cts.Cancel()" --> CTS
```

En Earshot aparecen cuatro patrones:

1. **Una fuente, muchos oyentes.** `RunEngineAsync` crea un `cts` y pasa `cts.Token` al motor, al recargador de la
   configuración, al bucle de actualizaciones y al bucle de retención. Un `Cancel()` los detiene a todos.
2. **Fuente vinculada con un plazo.** `SessionHook` espera un comando del usuario durante 30 minutos como máximo:

   ```csharp
   // SessionHook.cs, RunAsync
   using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
   timeout.CancelAfter(Timeout); // 30 minutes
   try
   {
       await process.WaitForExitAsync(timeout.Token);
   }
   catch (OperationCanceledException)
   {
       Log.Warning($"Session {session.Id}: OnSessionComplete is still running; no longer waiting for it.");
       return null;
   }
   ```

   La fuente vinculada se cancela cuando se cancela el token exterior **o** cuando vence su propio plazo.
3. **Filtros de excepción.** `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)`
   se traga la excepción solo cuando *nosotros* pedimos parar. Una cancelación que venga de otro sitio sigue
   apareciendo como error.
4. **`CancellationToken.None` a propósito.** Hay trabajo que *no* debe detenerse cuando se le pide. El worker lee la
   cola con `ReadAllAsync(CancellationToken.None)`, así que vacía la cola incluso mientras se detiene (consulta
   [el worker](#la-cola-y-su-worker)).

> ⚠️ **Cuidado.** La cancelación es cooperativa. Nada aborta el código nativo (whisper.cpp, sherpa-onnx) desde
> fuera. Earshot comprueba el token antes de cada fragmento de Whisper y de cada ventana de diarización (y se lo
> pasa a Whisper.net), así que, en el peor caso, una parada espera a que termine el fragmento en curso. Una ventana
> de diarización, una vez empezada, siempre llega hasta el final.

Más en [Async/await y cancelación](../08-concepts/async-await-and-cancellation.md).

### Compartir datos entre threads

Cuando dos threads tocan el mismo objeto y al menos uno escribe, necesitas una regla. Estas son las herramientas,
de la más simple a la más elaborada:

| Herramienta | Qué garantiza | Dónde en Earshot |
|---|---|---|
| `lock (obj) { ... }` con `System.Threading.Lock` | Un solo thread a la vez dentro del bloque. Los demás esperan. | `RecordingEngine._gate`, `DualTrackRecorder._gate` y el `_sync` de cada captura, `Log.Gate`, `CtrlCCancellation.Gate`. |
| Campo `volatile` | Cada lectura ve la última escritura (sin copia en caché). Sin lectura-modificación-escritura atómica. | `_stopping` en cada captura de `DualTrackRecorder`. |
| `ConcurrentQueue<T>`, `ConcurrentDictionary<K,V>` | Colecciones seguras para usar desde muchos threads sin lock. | Las últimas 8 entradas del log para el estado (`RunCommand._events`); las compuertas de la diarización. |
| `SemaphoreSlim(1, 1)` | Como un lock, pero no ligado a un thread, y tiene `WaitAsync`. | Una sola diarización de una pista a la vez (`SpeakerDiarizer.Gates`). |
| `ManualResetEventSlim` | Una bandera que los threads pueden esperar hasta que alguien la active. | `StaMessageLoop._ready`, la señal de parada de `FrontWindow`, `stopped` en `RunEngineAsync`. |
| `TaskCompletionSource<T>` | Una task que completas a mano, desde cualquier thread. | `FrontWindow.TryClaim` espera a que su thread poseedor diga "reclamado" o "no reclamado". |
| `Channel<T>` | Una cola asíncrona: los escritores añaden, un lector espera el siguiente elemento. | La cola de transcripción (`RecordingEngine._queue`). |
| Intercambio de referencia | Reemplazar un objeto entero de una vez; los lectores ven el viejo o el nuevo, nunca la mitad. | `LiveConfig.Apply` intercambia secciones enteras de opciones. |

`System.Threading.Lock` es el tipo de lock dedicado que se añadió en .NET 9. `lock (_gate)` sobre él funciona como
el clásico `lock (object)`, pero el compilador usa la API más rápida `Lock.EnterScope()`. Earshot lo usa en todas
partes en lugar de bloquear sobre un `object` simple.

#### Por dentro: por qué hace falta un lock "solo para leer"

`RecordingEngine.Status` construye una instantánea a partir de `_current`, `_recorder`, `_transcribingSession`,
`_phase` y otros. El thread del worker cambia `_transcribingSession` y `_phase` mientras el thread del estado los
lee. Sin el lock, el estado podría mostrar la fase de una reunión con el id de otra. La regla del motor es simple:
**todo campo que toque más de un thread se lee y se escribe bajo `_gate`**, y el lock se mantiene solo durante unas
pocas líneas, nunca alrededor de trabajo lento (transcripción, E/S de disco del audio).

### Entre procesos

Los locks y las tasks viven dentro de un proceso. Para coordinar *procesos* necesitas objetos que mantiene el kernel
de Windows y que cualquier proceso puede encontrar por **nombre**:

| Objeto de kernel | Qué hace | Uso en Earshot |
|---|---|---|
| **Mutex** con nombre | Un lock con nombre. Windows lo libera si su dueño muere (el siguiente dueño recibe un aviso de "abandonado"). | `Local\Earshot.Run`: "hay un grabador en ejecución". `Local\Earshot.Dashboard`: "hay una ventana de Earshot abierta". `Local\Earshot.Tasks`: un solo escritor de un archivo de tareas a la vez (grabador y app). |
| **Evento** con nombre | Una señal con nombre. `Set()` en un proceso despierta a alguien que espera en otro. | `Local\Earshot.Stop`, `.Retry`, `.Pause`, `.Skip`; `Local\Earshot.Dashboard.Show`, `.Close`. |
| **Archivo** abierto con `FileShare.None` | Nadie más puede abrirlo mientras lo tienes; Windows lo cierra cuando el proceso muere. | `details.lock`: un solo modelo de lenguaje local a la vez en la máquina (detalles de la reunión, lectura final de la detección de tareas). |
| **Job object** | Un grupo de procesos; con "kill on job close" mueren cuando se cierra el último handle del job. | `ChildProcessJob`: `llama-server.exe` muere con Earshot. |

Más en [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md), [Job objects](../08-concepts/job-objects.md)
y [Comunicación entre procesos](../08-concepts/inter-process-communication.md).

---

## Parte 2: los threads del grabador

El grabador es el proceso que inicia `earshot run --background` (consulta
[Arquitectura › Modelo de procesos](../01-overview/02-architecture.md#modelo-de-procesos)). Esto es todo lo que se ejecuta
en él a la vez durante una reunión:

```mermaid
flowchart TB
    subgraph REC["earshot.exe (grabador)"]
        MAIN["Thread principal: espera engineTask y sale"]
        subgraph POOL["Thread pool"]
            LOOP["Bucle del motor: PeriodicTimer 2 s"]
            WORKER["Worker: transcribe la cola"]
            LIVE["Pasada en vivo: Task.Run"]
            TASKS["Comprobación de tareas: Task.Run (detección de tareas)"]
            STATUS["Escritor del estado: cada 1 s"]
            RELOAD["Recargador de la config: cada 2 s"]
            UPD["Bucle de actualizaciones / bucle de retención"]
            WAITS["Esperas sobre eventos con nombre"]
        end
        TRAY["Thread STA 'Earshot tray'"]
        SHOT["Thread STA 'Earshot screenshots'"]
        KEY["Thread STA 'Earshot task' (Shift+Win+K)"]
        CAP["Threads de captura WASAPI (micrófono, loopback)"]
        NATIVE["Threads nativos: whisper.cpp, sherpa-onnx"]
    end
```

| Thread | Creado por | Qué hace |
|---|---|---|
| Thread principal | Windows | Ejecuta `Program.cs`, después `RunEngineAsync`, que arranca las tasks y las espera. |
| Pool: bucle del motor | `engine.RunAsync(cts.Token)` | Un tick cada `Trigger.PollSeconds`; nunca se solapa consigo mismo. |
| Pool: worker | `Task.Run(() => WorkerLoopAsync(...))` | Toma las reuniones de la cola una a una. |
| Pool: pasada en vivo | `LiveTranscription.TryStartPass` → `Task.Run(() => PassAsync(...))` | Transcribe la reunión que se está grabando cada 2 min (cada 15 s con la detección de tareas activada). |
| Pool: comprobación de tareas | `TaskDetector.OnLivePass` → `Task.Run(() => DetectLiveAsync(meeting))` | Solo con la detección de tareas activada: pregunta al modelo de lenguaje por las líneas recién transcritas, una comprobación a la vez por reunión. |
| Pool: estado, recarga, actualizaciones, retención | `RunEngineAsync` | Bucles que hacen `await` sobre temporizadores. |
| Pool: esperas de eventos | `ThreadPool.RegisterWaitForSingleObject` | Llama a `cts.Cancel()`, `engine.RetryFailed()`, `engine.ApplySavedPause()` o `engine.DiscardCurrent()` cuando otro proceso activa un evento. |
| "Earshot tray" (STA) | `TrayIcon` a través de `StaMessageLoop` | Bucle de mensajes de Windows Forms para el icono, su menú y sus globos. |
| "Earshot screenshots" (STA) | `ScreenshotHotkey` a través de `StaMessageLoop` | Bucle de mensajes que recibe el mensaje del atajo global. |
| "Earshot task" (STA) | `GlobalHotkey` a través de `StaMessageLoop`, solo mientras la detección de tareas está activada | Recibe el atajo "aquí hay una tarea" (`TaskDetection.Hotkey`) y llama a `TaskDetector.MarkHere`. |
| Threads de captura WASAPI | `WasapiCapture` / `WasapiLoopbackCapture` de NAudio | Entregan buffers de audio (`DataAvailable`) cada 100 ms. |
| Threads nativos de inferencia | whisper.cpp, sherpa-onnx | Calculan en la CPU o la GPU; su número sale de los ajustes y de `SherpaThreads.For`. |

### El estado compartido del motor y `_gate`

`RecordingEngine` guarda el estado de todo el grabador: la sesión actual, el grabador, la transcripción en vivo, la
lista de espera, la lista de fallidas, el último error, la fase de transcripción. Cuatro tipos de threads lo tocan:
el bucle, el worker, el escritor del estado (a través de `Status`) y los callbacks de eventos (`DiscardCurrent`,
`RetryFailed`, `Pause`). Todos toman `_gate`:

```csharp
// RecordingEngine.cs
private readonly Channel<SessionInfo> _queue = Channel.CreateUnbounded<SessionInfo>();
private readonly Lock _gate = new();
```

```csharp
// RecordingEngine.Queue.cs, BeginTranscribing
lock (_gate)
{
    _transcribingSession = session;
    _phase = null;
    _phaseStartedAt = _time.GetUtcNow();
}
```

El lock es corto. El trabajo lento ocurre fuera de él: `TranscribeWhileRecording` decide bajo el lock si debe
empezar una pasada en vivo, pero la pasada en sí se ejecuta en `Task.Run`.

### La cola y su worker

La cola es un **productor-consumidor** clásico (consulta
[Cola productor-consumidor](../08-concepts/producer-consumer-queue.md)). El bucle del motor produce (termina una
reunión → `Enqueue`); un worker consume.

```csharp
// RecordingEngine.Queue.cs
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

¿Por qué una lista `_waiting` junto al channel? Un `Channel` no se puede listar. El estado necesita mostrar qué
reuniones esperan, e `IsBusy` necesita saber si hay alguna. Así que el motor mantiene su propia lista, bajo `_gate`,
sincronizada con el channel. `TryWrite` solo falla después de que el escritor se haya completado (Earshot se está
deteniendo); entonces la reunión se queda *Pending* en disco y el siguiente arranque la recoge.

El consumidor:

```csharp
// RecordingEngine.Queue.cs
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
        if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
        {
            await WriteDetailsAsync(written, cancellationToken);
        }
    }
}
```

Línea a línea:

- `ReadAllAsync(CancellationToken.None)`: el bucle termina solo cuando el channel está **completado** y vacío, no
  cuando se cancela el token. Así es como la parada vacía la cola limpiamente.
- `_waiting.Remove`: la reunión ya no está "esperando" — se está procesando (o saltando).
- `if (cancellationToken.IsCancellationRequested) continue;`: mientras se detiene, las reuniones restantes no se
  transcriben. Su `session.json` ya dice *Pending*, así que no se pierde nada.
- Una reunión a la vez, y después sus detalles: dos modelos de Whisper (o un modelo de Whisper y un modelo de
  lenguaje) no cabrían juntos en la mayoría de las GPU.

> ⚠️ **Cuidado.** El comentario encima de `Task.Run(() => WorkerLoopAsync(cancellationToken), ...)` en `RunAsync`
> dice que el worker "recibe su propio token, que solo se cancela después de finalizar la grabación". En el código,
> el worker recibe el **mismo** token que el bucle. Lo que de verdad lo mantiene vivo mientras se detiene es
> `ReadAllAsync(CancellationToken.None)` y el orden en que se completa el channel. Confía en el código, no en ese
> comentario.

### Reintentar más tarde: fire-and-forget con un token

Cuando una transcripción falla y le quedan intentos, el motor espera 30 s y vuelve a poner la reunión en la cola:

```csharp
// RecordingEngine.Queue.cs
private async Task RetryLaterAsync(SessionInfo session, CancellationToken cancellationToken)
{
    try
    {
        await Task.Delay(RetryDelay, _time, cancellationToken);
        Enqueue(session);
    }
    catch (OperationCanceledException)
    {
        // ...
    }
}
```

Se inicia como `_ = RetryLaterAsync(session, cancellationToken);`. El `_ =` descarta la task a propósito ("fire and
forget", lanzar y olvidar). Aquí es seguro porque el método captura sus propias excepciones. Una task
fire-and-forget que lance una excepción la perdería en silencio.

### Transcripción en vivo: una pasada a la vez

```csharp
// LiveTranscription.cs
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

El campo `_pass` recuerda la task en ejecución. `!_pass.IsCompleted` significa "todavía hay una pasada en marcha:
no empieces una segunda". Empieza como `Task.CompletedTask`, así que la primera llamada pasa. Esta comprobación se
ejecuta bajo el `_gate` del motor (desde `TranscribeWhileRecording`), así que dos ticks no pueden ver los dos
"completada" y arrancar dos pasadas.

Para detenerla:

```csharp
// LiveTranscription.cs, StopAsync (shortened)
await _stop.CancelAsync();
try
{
    await _pass;
}
catch (Exception ex)
{
    Log.Debug($"Live transcription of {session.Id} ended with: {ex.Message}");
}

_transcriber?.Dispose();
```

Cancelar, **luego esperar** a que la task se entere, **luego** liberar el modelo. Liberar un modelo de Whisper
mientras una pasada todavía lo usa provocaría un fallo en código nativo. La diarización de una ventana no se puede
cancelar (es una sola llamada nativa); su modelo se libera más tarde, en un `ContinueWith` sobre `_diarizing`.

¿Por qué `StopLive` antes de cada transcripción de la cola? `TranscribeQueuedAsync` llama primero a
`await StopLive()`: "un modelo a la vez". La pasada en vivo se reanuda en un tick posterior, cuando la cola está
vacía.

### La detección de tareas: junto al motor, nunca esperada

Con la detección de tareas activada, el motor tiene un *compañero* (`RecordingEngine.Companion`, un `TaskDetector`; ver
[Core: pipeline](../03-modules/core-pipeline.md#el-compañero-companion-meetingcompanioncs) y
[Core: detección de tareas](../03-modules/core-task-detection.md)). Tres reglas impiden que ralentice o rompa la
grabación:

- **El motor nunca lo espera.** Al final de una pasada, `LiveTranscription` lo llama en el thread de la pasada, y
  `OnLivePass` solo arranca una task y retorna. Después de una transcripción, el worker arranca
  `_ = TellTranscribedAsync(...)` y sigue con la cola (el mismo patrón fire-and-forget que `RetryLaterAsync`: el
  método captura sus propias excepciones).
- **Lo que lance solo se registra en el log**: `CompanionPace` vuelve al ritmo propio del motor; `TellRecordingEnded`,
  `LiveTranscription.Notify` y `TellTranscribedAsync` capturan y registran.
- **Una comprobación a la vez por reunión.** El detector guarda, por reunión, la comprobación en curso (`Running`) y
  un indicador `Pending`, bajo su propio `_gate` (un `Lock`):

```csharp
// TaskDetector.cs, OnLivePass (shortened)
lock (_gate)
{
    meeting.Latest = transcript;
    if (!meeting.Running.IsCompleted)
    {
        meeting.Pending = true;   // the check under way reads the latest lines again when it ends
        return;
    }

    meeting.Running = Task.Run(() => DetectLiveAsync(meeting));
}
```

`DetectLiveAsync` repite mientras se haya activado `Pending` durante su comprobación, cada vez sobre `meeting.Latest`:
las pasadas que terminan durante una respuesta lenta no se encolan una a una, solo se lee la transcripción más
reciente. El final de la reunión también se encadena después de `Running`: `OnRecordingEnded` detiene el modelo con
`Running.ContinueWith(...)`, y `OnTranscribedAsync` espera a `Running` antes de la lectura final, así que dos
comprobaciones de una misma reunión nunca se solapan. Con el modelo local, la lectura final espera además el turno de
la máquina ([más abajo](#un-solo-modelo-de-lenguaje-a-la-vez-un-archivo-de-bloqueo)).

#### Por dentro: el presupuesto de CPU mientras se graba

La diarización en vivo se ejecuta junto a una llamada. `SherpaThreads.For(background: true)` le da una cuarta parte
de los procesadores (4 como máximo) en lugar de la mitad (8 como máximo), "para que la llamada conserve su CPU":

```csharp
// SherpaThreads.cs
public static int For(bool background) => background
    ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
```

### Las compuertas por archivo del diarizador

La pasada en vivo y la transcripción final pueden diarizar las dos el mismo `others.wav`, y comparten un archivo de
caché (`others.wav.diarization.json`). Dos escritores de una misma caché la corromperían. Así que cada ruta de pista
recibe un `SemaphoreSlim`:

```csharp
// SpeakerDiarizer.cs
private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

// ... in Prediarize (the live, window-by-window diarization)
var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
for (var start = TimeSpan.Zero; start + _window <= stable; start += _window)
{
    cancellationToken.ThrowIfCancellationRequested();
    gate.Wait(cancellationToken);
    try
    {
        var cache = DiarizationCache.Load(wavPath, CacheKey());
        // ... diarize the window if the cache does not have it, then save
    }
    finally
    {
        gate.Release();
    }
    // ...
}
```

- `ConcurrentDictionary.GetOrAdd` da el mismo semáforo a todos los que piden la misma ruta completa.
- `SemaphoreSlim(1, 1)` = un solo poseedor a la vez.
- `Wait` (no `WaitAsync`): este código es trabajo de CPU síncrono en un thread del pool, así que bloquear es
  aceptable.
- `try/finally` libera la compuerta aunque la diarización lance una excepción.
- La compuerta se toma **por ventana** (10 min de audio), no para toda la pista, así que la diarización final puede
  colarse entre dos ventanas en vivo.

¿Por qué no `lock`? Un `lock` también funcionaría para código síncrono. `SemaphoreSlim.Wait(token)` añade lo que le
falta a un lock: la espera se puede cancelar.

### Por dentro de la captura de audio

NAudio lanza `DataAvailable` y `RecordingStopped` en **su propio thread de captura**. `DualTrackRecorder` no debe
hacer trabajo lento ahí, ni debe liberar la captura ahí (liberarla espera a ese mismo thread: un deadlock). El
código lo dice:

```csharp
// DualTrackRecorder.cs, CaptureTrack
// Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));
```

`HandleStopped` toma el lock `_sync` de la pista, comprueba `_stopping` y que `sender` siga siendo la captura actual
(un cambio de dispositivo puede haberla reemplazado ya), luego la libera y programa un reinicio 1 s después, otra
vez con `Task.Run`. Un `RestartBudget` permite 20 reinicios seguidos; un minuto de captura estable lo reinicia.

`_stopping` es `volatile` para que un thread de captura vea `Stop()` al instante, incluso fuera del lock. Un cambio
de dispositivo (`SwitchMicrophone`, `SwitchOutput`) también usa `Task.Run(() => mic.SwitchTo(id))` (o `system.SwitchTo`),
porque el bucle del motor lo llama bajo el `_gate` del grabador, y el cambio tarda.

### Configuración en vivo: un intercambio de referencia

La configuración puede cambiar mientras el grabador está en marcha (`earshot config set`, la app, una edición a
mano). `ConfigReloader.RunAsync` comprueba el archivo cada 2 s en un thread del pool, mientras otros threads leen
las opciones. No hay lock sobre las opciones. En su lugar, `LiveConfig.Apply` reemplaza **secciones enteras**:

```csharp
// LiveConfig.cs, Apply
current.Model = fresh.Model;
current.Transcription = fresh.Transcription;
current.Trigger = fresh.Trigger;
current.Audio = fresh.Audio;
current.Output = fresh.Output;
current.Retention = fresh.Retention;
current.Details = fresh.Details;
```

Escribir una referencia en .NET es atómico: un lector obtiene el objeto `TriggerOptions` viejo o el nuevo, nunca una
mezcla. El código que necesita que varios valores de una sección concuerden lee la sección **una vez** en una
variable local y después usa la variable local. El bucle del motor hace eso y detecta una recarga por identidad:

```csharp
// RecordingEngine.cs, MicActivityLoopAsync
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
}
```

Los ajustes *sobre los que se construyen* los bucles (el intervalo de sondeo, el modo, `Screenshots.*`,
`Updates.*`...) solo se aplican al reiniciar: cambiarlos en vivo significaría reconstruir el temporizador o el
thread. Consulta [Configuración](../03-modules/core-configuration.md).

### Threads STA para el icono junto al reloj y el atajo

Windows Forms (el icono junto al reloj) y los mensajes de ventana (el atajo global) necesitan un thread en un
**apartamento de un solo thread** (STA, single-threaded apartment) que ejecute un **bucle de mensajes**. Los
programas de consola empiezan en MTA, y el thread principal está ocupado esperando al motor. Así que
`StaMessageLoop` crea un thread dedicado:

```csharp
// StaMessageLoop.cs
public StaMessageLoop(string name, ThreadStart body)
{
    _thread = new Thread(body) { IsBackground = true, Name = name };
    _thread.SetApartmentState(ApartmentState.STA);
}

public void Start()
{
    _thread.Start();
    _ready.Wait(TimeSpan.FromSeconds(10));
}

public void Run()
{
    _context = new ApplicationContext();
    _ready.Set();
    Application.Run(_context);
}
```

- `IsBackground = true`: el thread no mantiene vivo el proceso cuando termina el thread principal.
- `SetApartmentState(ApartmentState.STA)` debe llamarse **antes** de `Start`.
- `_ready` (`ManualResetEventSlim`) hace que `Start` espere hasta que el bucle esté realmente en marcha (10 s como
  máximo), para que quien llama pueda usar `Invoker` justo después.
- `Dispose` pide al bucle que salga **en su propio thread** (`invoker.Invoke(context.ExitThread)`) y espera al thread
  (join) durante 3 s como máximo.

El icono junto al reloj y el atajo de captura de pantalla tienen cada uno su propio `StaMessageLoop`: dos threads,
una clase. (El mensaje del commit `6bd4874` dice que "comparten un thread de bucle de mensajes"; el código tiene dos
instancias.) Más en [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md) y
[CLI: segundo plano e icono junto al reloj](../03-modules/cli-background-and-tray.md).

---

## Parte 3: entre procesos

### Un solo grabador: un mutex como señal de presencia

```csharp
// EngineControl.cs
public static bool TryAcquire()
{
    _mutex = new Mutex(initiallyOwned: true, LockName, out var createdNew);
    if (!createdNew)
    {
        _mutex.Dispose();
        _mutex = null;
    }

    return createdNew;
}

public static bool IsRunningElsewhere()
{
    if (_mutex is not null)
    {
        return false;
    }

    if (!Mutex.TryOpenExisting(LockName, out var existing))
    {
        return false;
    }

    existing.Dispose();
    return true;
}
```

Earshot no usa este mutex para *esperar*. Usa su **existencia**:

- El grabador crea `Local\Earshot.Run` (`LockName`). Si `createdNew` es false, otro ya lo tiene: sale con el código 1.
- Cualquier otro proceso pregunta "¿existe?" con `TryOpenExisting`. El nombre existe mientras haya al menos un
  handle abierto, y Windows cierra el handle del grabador cuando este sale, incluso si se cuelga.

`Release` llama a `ReleaseMutex()` dentro de `try/catch (ApplicationException)`. Un mutex pertenece al **thread** que
lo tomó. `TryAcquire` se ejecuta antes de un `await`, y `Release` se ejecuta en el `finally` de `Program.cs`, después
de muchos `await`, en el thread que haya reanudado. `ReleaseMutex` desde otro thread lanza `ApplicationException`; el
código la ignora porque el `Dispose` siguiente cierra el handle, y eso basta para que el nombre desaparezca.

> ⚠️ **Cuidado.** Como el nombre existe mientras *cualquier* handle esté abierto, un proceso que solo está
> *sondeando* (`IsRunningElsewhere` abre un handle durante un instante) también lo mantiene vivo durante ese
> instante. Un grabador que arranque justo en ese momento obtiene `createdNew = false`. Es muy raro; figura como
> punto de atención.

### Señales: eventos con nombre de reinicio automático

```csharp
// EngineControl.cs
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}

private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        handle.Set();
    }

    return true;
}
```

- El **grabador** crea cada evento y registra una espera en el thread pool. `RegisterWaitForSingleObject` no bloquea
  un thread por evento: el pool agrupa las esperas y llama a `callback` en un thread del pool cuando se activa el
  evento.
- **Reinicio automático** (auto-reset): un `Set()` despierta una espera y luego el evento se desactiva solo. Listo
  para la siguiente señal.
- `executeOnlyOnce: true` para Stop (detenerse dos veces no tiene sentido), `false` para Retry, Pause y Skip.
- Un **controlador** (`earshot stop`, el `EngineClient` de la app, `earshot retry`...) abre el evento por nombre y lo
  activa. Si `TryOpenExisting` devuelve false, no hay ningún grabador escuchando.

Un evento no lleva datos. Cuando el grabador necesita datos (¿pausar hasta *cuándo*?), el controlador primero los
escribe en un archivo (`pause.json`) y luego activa el evento para decir "vuelve a leerlo". El estado va en sentido
contrario, a través de `status.json`, escrito de forma atómica cada segundo. Consulta
[Comunicación entre procesos](../08-concepts/inter-process-communication.md).

```mermaid
sequenceDiagram
    participant C as "earshot stop"
    participant K as "Kernel de Windows"
    participant R as "Grabador (thread del pool)"
    C->>K: TryOpenExisting("Local\Earshot.Stop")
    C->>K: Set()
    K-->>R: espera satisfecha
    R->>R: Log "Stop requested." y luego cts.Cancel()
    loop cada 250 ms, hasta 15 s
        C->>K: TryOpenExisting("Local\Earshot.Run")?
    end
    Note over R: secuencia de apagado (Parte 4)
    R->>K: handle cerrado, el nombre desaparece
    C->>C: "Earshot stopped."
```

`StopCommand` sondea `IsRunningElsewhere()` cada 250 ms durante 15 s como máximo y luego informa.

### Una sola ventana: un mutex que necesita propiedad real

`FrontWindow` (la app o el panel de la terminal: solo uno puede estar abierto) usa un mutex de otra forma. Aquí debe
**esperar** a que una ventana que se está cerrando le pase el relevo, así que necesita propiedad real. Y la propiedad
pertenece a un thread, mientras que el código de la interfaz salta de thread en thread. La solución: un thread
dedicado mantiene el mutex durante toda la vida de la ventana.

```csharp
// FrontWindow.cs, Hold (shortened)
using var mutex = new Mutex(initiallyOwned: false, Name);
try
{
    if (!mutex.WaitOne(wait))
    {
        claimed.SetResult(false);
        return;
    }
}
catch (AbandonedMutexException)
{
    // The previous window was closed abruptly (or handed over and exited): the role is ours.
}

using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
// ... close event when the caller can be asked to close
claimed.SetResult(true);
WaitHandle[] handles = close is null ? [stop.WaitHandle, show] : [stop.WaitHandle, show, close];
int signaled;
while ((signaled = WaitHandle.WaitAny(handles)) != 0)
{
    if (signaled == 1)
    {
        bringToFront();
    }
    else
    {
        onCloseRequested!();
    }
}

mutex.ReleaseMutex();
```

- `AbandonedMutexException` no es un fallo aquí: el dueño anterior murió sin liberarlo, y Windows nos da el mutex
  **con** esta excepción.
- `TaskCompletionSource<bool> claimed` permite que `TryClaim` (en el thread de la interfaz) espere la respuesta del
  thread poseedor. Se crea con `RunContinuationsAsynchronously`, para que el código que lo espera no se ejecute en
  línea en el thread poseedor.
- `WaitHandle.WaitAny` duerme hasta que se activa uno de varios handles y devuelve su índice. El índice 0 es el
  evento local `stop` (la ventana se está cerrando): el bucle termina y el mismo thread libera el mutex.

Más en [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md).

### Un solo modelo de lenguaje a la vez: un archivo de bloqueo

`DetailsGenerator` puede ejecutarse en el grabador (después de una reunión) y en `earshot details run` o en la app a
la vez, y la detección de tareas lee el final de una reunión mientras se escriben sus detalles. Dos modelos de lenguaje
a la vez no cabrían en memoria. Un mutex con nombre funcionaría, pero la propiedad por thread choca con el código
`async`. A un archivo no le importan los threads:

```csharp
// LocalModelTurn.cs
public static async Task<IAsyncDisposable> TakeAsync(CancellationToken cancellationToken)
{
    var path = Path.Combine(EarshotPaths.LocalDir, "details.lock");
    Directory.CreateDirectory(EarshotPaths.LocalDir);
    while (true)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // in use (or being deleted) by another process
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
```

`FileShare.None` hace que cualquier otra apertura falle mientras lo tenemos. `DeleteOnClose` elimina el archivo
cuando lo cerramos, o cuando Windows lo cierra porque el proceso murió. Quien llama solo recibe un `IAsyncDisposable`
(el `FileStream`) y lo mantiene con `await using var turn = await LocalModelTurn.TakeAsync(cancellationToken);`
(`DetailsGenerator.DescribeAllAsync`).

El modelo local de la detección de tareas toma este lock **solo para la lectura final**:
`TaskDetector.OnTranscribedAsync`, cuando `TaskModels.IsLocal(options)`, toma el turno antes de `DetectFinalAsync` y lo
devuelve en el `finally`, después de detener el modelo. En el grabador esa lectura corre junto a la cola
(`_ = TellTranscribedAsync(...)`) mientras el worker escribe los detalles de la misma reunión; la regla de compartir
vale para todo handle, así que los dos se esperan también dentro de un mismo proceso. Las comprobaciones en vivo
durante la reunión nunca lo toman: tener el turno durante toda la reunión haría esperar a los detalles de la reunión
anterior, y a la cola de transcripción detrás de ellos
([Modelos de lenguaje](05-language-models-local-and-api.md#el-ciclo-de-vida-que-earshot-le-da-a-llama-server)).

### Archivos de tareas: un mutex con nombre compartido por el grabador y la app

El archivo de tareas de una reunión (`tasks.json` en la carpeta de la grabación, después `<transcripción>.tasks.json`)
tiene dos escritores en dos procesos: el grabador añade tareas y mueve el archivo junto a la transcripción; la app marca
una tarea como enviada o descartada, o pausa la detección para la reunión. Cada uno lee el archivo, lo cambia y lo
escribe entero; dos a la vez perderían un cambio. Por eso toda escritura pasa por `TaskStore.Locked`:

```csharp
// TaskFile.cs
private static T Locked<T>(Func<T> action)
{
    using var mutex = new Mutex(false, EarshotPaths.KernelObjectName("Tasks"));
    bool owned;
    try
    {
        owned = mutex.WaitOne(TimeSpan.FromSeconds(30));
    }
    catch (AbandonedMutexException)
    {
        owned = true; // the other process died while writing: the file is whole anyway (written aside first)
    }

    if (!owned)
    {
        // Never write without the lock: the other writer's change would be lost. Callers handle IOException.
        throw new IOException("The task files are busy: another Earshot process did not let go of them.");
    }

    try
    {
        return action();
    }
    finally
    {
        mutex.ReleaseMutex();
    }
}
```

- Aquí un mutex con nombre es la herramienta adecuada, a diferencia de `details.lock`: el código de dentro es
  **síncrono** (leer, cambiar, `SafeFile.WriteAllTextAtomic`), así que el mismo thread lo toma y lo libera.
- Espera como mucho 30 s, y **nunca escribe sin él**: en su lugar, una `IOException`, que gestionan quienes llaman
  (el detector la registra en el log y conserva el cambio en memoria).
- `AbandonedMutexException` significa que el dueño murió teniéndolo; el archivo está entero de todos modos, porque se
  escribe aparte y después se mueve a su sitio ([Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md)).
- `TaskStore.Update`, `UpdateMeeting` (la app, cuando el archivo puede acabar de moverse: lo encuentra por `SessionId`)
  y `Move` (el grabador, cuando la reunión se transcribe: lee el archivo **en disco** bajo el lock, así que una tarea
  que la app marcó como enviada un momento antes sigue enviada) lo usan todos.
- El nombre sale de `EarshotPaths.KernelObjectName`, así que una copia de prueba (`EARSHOT_HOME`) tiene el suyo.

### Procesos hijos

| Hijo | Iniciado por | ¿Ligado a Earshot? | Cómo termina |
|---|---|---|---|
| El grabador | `BackgroundMode.Start` (lanzador, app, icono junto al reloj, actualización) | No: está pensado para sobrevivir a quien lo inicia. | `earshot stop`, Exit del icono junto al reloj, cierre de sesión. |
| `llama-server.exe` | `LlamaServer` para un lote de detalles de reuniones | Sí: `ChildProcessJob.Add(process)`. | `DisposeAsync` lo mata (`Kill(entireProcessTree: true)`), o Windows lo mata cuando Earshot muere. |
| `cmd.exe /d /s /c <hook>` | `SessionHook.RunAsync` | No. | Termina solo; Earshot deja de esperar después de 30 min. |
| La nueva versión | `UpdateService.Restart` | No. | Espera al proceso viejo (`--after-update <pid>`). |

El grabador se inicia sin ventana:

```csharp
// BackgroundMode.cs, CreateStartInfo
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
};
// ... arguments
info.Environment[Variable] = "1"; // EARSHOT_BACKGROUND=1
```

#### Por dentro: el job object

```csharp
// ChildProcessJob.cs
private static readonly Lazy<nint> Job = new(Create);

public static bool Add(Process process)
{
    try
    {
        return Job.Value != 0 && AssignProcessToJobObject(Job.Value, process.Handle);
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
    {
        return false;
    }
}
```

`Create` llama a `CreateJobObjectW` y luego a `SetInformationJobObject` con `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`
(`0x2000`). El handle del job **nunca se cierra**, a propósito (`// never closed: Windows closes it when Earshot exits,
which kills the children`). Cuando Earshot sale por cualquier motivo — incluso un fallo o "Finalizar tarea" del
Administrador de tareas —, Windows cierra sus handles, el último handle del job desaparece y `llama-server.exe` muere.
Sin esto, un fallo dejaría un proceso ocupando gigabytes de memoria y la GPU. `Lazy<T>` hace que la creación sea
thread-safe y ocurra una sola vez. Consulta [Job objects](../08-concepts/job-objects.md) y
[P/Invoke](../08-concepts/p-invoke.md).

---

## Parte 4: el apagado

Todas las formas de detener el grabador acaban en la misma llamada: `cts.Cancel()`.

| Disparador | Código | Thread |
|---|---|---|
| Ctrl+C (primer plano) | `CtrlCCancellation` vía `Ui.CancelOnCtrlC` | Thread de control de la consola |
| `earshot stop`, detener desde la app | `EngineControl.ListenForStop(() => cts.Cancel())` | Thread del pool (espera registrada) |
| Exit en el menú del icono junto al reloj | `new TrayActions(() => cts.Cancel(), ...)` | Thread STA "Earshot tray" |
| Ventana de consola cerrada | `ConsoleWindow.OnClose(...)` | Thread de control de la consola |
| Hay una actualización lista | `UpdateLoopAsync`: `RestartRequest.Pending = ...; await cts.CancelAsync();` | Thread del pool |

Después, el apagado sigue un orden fijo:

```mermaid
sequenceDiagram
    participant S as "Disparador de parada"
    participant L as "Bucle del motor"
    participant W as "Worker"
    participant H as "RunEngineAsync"
    participant P as "Program.cs"
    S->>L: cts.Cancel()
    L->>L: WaitForNextTickAsync lanza OCE
    L->>L: finally: EndSession(discardIfShort: false)
    Note over L: la reunión en grabación se cierra y se encola como Pending
    L->>L: _queue.Writer.TryComplete(), estado Stopped
    W->>W: la transcripción en curso lanza OCE, la sesión vuelve a Pending (Attempts--)
    W->>W: salta el resto de la cola, channel completado, el bucle termina
    L->>L: await worker, después await StopLive()
    L-->>H: engineTask terminada
    H->>H: await de las tasks de actualizaciones, retención, estado y recarga
    H->>H: finally: StatusFile.Delete(), stopped.Set()
    H-->>P: código de salida
    P->>P: finally: EngineControl.Release()
    P->>P: ¿RestartRequest.Pending? instalar y reiniciar
```

Paso a paso, en `RecordingEngine.RunAsync`:

```csharp
// RecordingEngine.cs, RunAsync (shortened)
try
{
    // ... the loop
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
```

1. `EndSession(discardIfShort: false)` detiene el grabador, finaliza los dos archivos WAV y guarda la sesión como
   *Pending*. `discardIfShort: false`: una reunión cortada por un apagado se conserva aunque sea corta; se
   transcribirá en el siguiente arranque.
2. `TryComplete()` le dice al channel "no hay más elementos". El `await foreach` del worker termina cuando el channel
   queda vacío.
3. La transcripción en curso del worker ve el token cancelado en su siguiente comprobación y lanza una excepción.
   `SessionTranscriber` la captura, vuelve a poner la sesión en *Pending* y devuelve el intento:

   ```csharp
   // SessionTranscriber.cs, TranscribeAsync
   catch (OperationCanceledException)
   {
       // Interrupted (shutdown): leave it pending so it resumes next time.
       session.Status = SessionStatus.Pending;
       session.Attempts--;
       store.Save(session);
       throw;
   }
   ```

   `Attempts--` importa: un apagado no es un fallo, así que no debe contar para la protección contra bucles de
   fallos (3 intentos).
4. `StopLive()` cancela la pasada en vivo y espera hasta que su modelo se libere.
5. De vuelta en `RunEngineAsync`, los demás bucles terminan (todos recibieron `cts.Token`), el `finally` borra
   `status.json` (para que los lectores vean "no está en ejecución" al instante, no después de 5 s) y activa
   `stopped`.
6. El `finally` de `Program.cs` llama a `EngineControl.Release()`. El nombre `Local\Earshot.Run` desaparece. Solo
   entonces, si una actualización lo pidió, se instala y se arranca el nuevo exe.

### El manejador de cierre de la consola

```csharp
// RunCommand.cs, RunEngineAsync
var stopped = new ManualResetEventSlim();
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
```

Windows llama al manejador en un thread propio cuando se cierra la ventana de la consola. Cuando el manejador
vuelve, el proceso se termina. Así que el manejador cancela y luego **se bloquea** hasta 4 s sobre `stopped`
mientras el flujo principal finaliza los archivos. `RunEngineAsync` activa `stopped` en su `finally`.

El delegado que se pasa a `SetConsoleCtrlHandler` se guarda en un campo estático (`_closeHandler`). El código nativo
solo guarda un puntero a función en bruto; sin una referencia administrada, el recolector de basura podría liberar
el delegado, y Windows llamaría más tarde a memoria liberada. Consulta [P/Invoke](../08-concepts/p-invoke.md) y
[Consola y terminal](../08-concepts/console-and-terminal.md).

> ⚠️ **Cuidado.** La documentación de Microsoft dice que un proceso que carga `user32.dll` (cualquier proceso con
> una ventana, como el Windows Forms del icono junto al reloj) no recibe `CTRL_LOGOFF_EVENT` ni
> `CTRL_SHUTDOWN_EVENT` a través de este manejador. En el modo con icono junto al reloj, por tanto, un cierre de
> sesión probablemente termina el grabador sin pasar por aquí; los archivos WAV se reparan entonces en el siguiente
> arranque ([recuperación tras un fallo](../01-overview/03-life-of-a-meeting.md#recuperación-tras-un-fallo)). No se ha verificado
> ejecutándolo.

### Por dentro: Ctrl+C con ámbitos anidados

El Ctrl+C por defecto mata un programa de consola. `CtrlCCancellation` lo convierte en una cancelación. Es una
subclase de `CancellationTokenSource` con una lista estática de ámbitos abiertos:

```csharp
// CtrlCCancellation.cs (shortened)
public CtrlCCancellation(CancellationToken token)
{
    lock (Gate)
    {
        if (!_hooked)
        {
            Console.CancelKeyPress += (_, e) => e.Cancel |= Press();
            _hooked = true;
        }

        Open.Add(this);
    }

    _link = token.Register(static state => ((CtrlCCancellation)state!).CancelQuietly(), this);
}

internal static bool Press()
{
    CtrlCCancellation[] open;
    lock (Gate)
    {
        open = [.. Open.Where(c => !c.IsCancellationRequested)];
    }

    foreach (var scope in open)
    {
        scope.CancelQuietly();
    }

    return open.Length > 0;
}
```

- El manejador de `CancelKeyPress` se añade **una vez** (`_hooked`), no una vez por ámbito.
- `e.Cancel = true` mantiene vivo el proceso. Solo se activa cuando de verdad se canceló algún ámbito. Sin ningún
  ámbito restante, Ctrl+C termina el proceso como de costumbre.
- `Dispose` quita el ámbito de `Open`, así que un ámbito terminado "devuelve la tecla". El commit `5ad55f3` explica
  por qué: en `earshot record`, el ámbito de la grabación se tragaba el Ctrl+C destinado a la transcripción que
  viene después.
- La lista se copia bajo el lock y se cancela fuera de él. Cancelar ejecuta callbacks; ejecutar código desconocido
  mientras se mantiene un lock invita a los deadlocks.

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Dos `earshot run --background` arrancan a la vez | Solo uno obtiene `createdNew = true`; el otro sale con el código 1. |
| El grabador se cuelga | Windows cierra sus handles: `Local\Earshot.Run` desaparece, `details.lock` se borra, el job mata `llama-server.exe`. `status.json` se queda, pero pasa a estar obsoleto después de 5 s. Las sesiones se reanudan en el siguiente arranque. |
| Llega una parada durante un fragmento de Whisper | Como muy tarde, la comprobación del token antes del siguiente fragmento lanza la excepción; la sesión vuelve a *Pending*. |
| Llega una parada mientras se diariza una ventana en vivo | `StopAsync` cancela y espera a la pasada; la diarización de esa ventana termina por su cuenta y su modelo se libera en una continuación. |
| `earshot stop` espera 15 s y el grabador sigue terminando | Imprime "Earshot is still finishing; it will stop in a moment." y sale con 1. |
| `status.json` se está reemplazando mientras la app lo lee | Las escrituras son atómicas (archivo temporal + mover); los lectores abren con `FileShare.ReadWrite \| FileShare.Delete`; una escritura fallida se reintenta al segundo siguiente. |
| Dos procesos de Earshot escriben el log en el mismo momento | `Log.Gate` solo protege los threads de un proceso. Una `IOException` causada por el otro proceso se traga: esa línea se pierde. |
| El comando del hook nunca termina | `SessionHook` deja de esperar después de 30 min; el comando sigue ejecutándose (no está en el job). |
| Una recarga de configuración ocurre en mitad de un tick | El tick conserva los objetos de sección que ya leyó; el siguiente tick ve los nuevos. |
| Una pasada en vivo termina mientras una comprobación de tareas todavía espera al modelo | Se activa `Pending`; cuando la comprobación termina, la siguiente lee la transcripción más reciente. Las pasadas nunca se encolan. |
| La app marca una tarea como enviada mientras el grabador mueve el archivo junto a la transcripción | Los dos toman `Local\Earshot.Tasks`; `Move` lee el archivo en disco bajo el lock, así que la tarea sigue enviada. |
| El otro proceso retiene el lock de las tareas más de 30 s | `IOException` ("The task files are busy"); no se escribe nada sin el lock. |
| El detector de tareas lanza una excepción | En el log; la grabación y la transcripción siguen. |

## Pruebas

| Clase de prueba | Qué demuestra |
|---|---|
| `CtrlCCancellationTests` | `A_scope_that_is_done_gives_the_key_to_the_next_one`, `The_first_press_cancels_and_a_second_one_ends_the_process`, `The_outer_token_cancels_it_too`. |
| `StaMessageLoopTests` | `Runs_the_body_on_a_thread_of_its_own_until_disposed`, `A_body_that_gives_up_releases_start_at_once`, además del icono junto al reloj y el atajo de captura de pantalla en sus bucles. |
| `RecordingEngineLifecycleTests` | El motor de punta a punta con fakes y un reloj falso; entre otras, `Stopping_mid_recording_keeps_the_session_pending_for_next_start` y `Continuous_mode_records_without_the_mic_trigger_and_does_not_block_updates`. |
| `EngineHarness` (`tests/Earshot.Tests/Support`) | No es una prueba: el ayudante que construye un `RecordingEngine` con fakes para las pruebas del motor. |
| `FrontWindowTests` (pruebas de la app) | `OpeningAgainBringsTheOpenWindowForward`, `TheAppCanAskTheDashboardToGiveWay`, `WithoutAnOpenWindowNothingIsSignaled`. |
| `StatusFileTests` | La instantánea hace el viaje de ida y vuelta por el archivo; un archivo ausente o corrupto se lee como null; `Delete` tolera la ausencia; el proceso en segundo plano arranca oculto y marcado. |
| `KernelObjectNameTests` (en `ConfigurationTests.cs`) | `Installed_copy_keeps_the_historical_names` (`Local\Earshot.Run`), `Each_data_folder_gets_its_own_names`. |
| `RecordingEngineCompanionTests` | `A_failing_companion_never_stops_the_recording_or_the_transcript`: un compañero que lanza excepciones en todas partes, y la transcripción se escribe igualmente. |
| `TaskDetectorTests` | `A_task_sent_while_the_meeting_is_transcribed_stays_sent_and_is_found_once_its_file_moved`: un cambio hecho mientras se transcribe la reunión sobrevive a `Move`, y `UpdateMeeting` encuentra el archivo movido. |

Consulta [Pruebas](../04-tests/01-tests.md) para ver cómo funcionan los fakes.

## Autoevaluación

1. ¿Por qué el worker lee la cola con `ReadAllAsync(CancellationToken.None)` en lugar de con el token del motor?
   <details><summary>Respuesta</summary>Para que termine solo cuando el channel esté completado y vacío. Al
   detenerse, sigue tomando cada elemento de la cola, lo quita de `_waiting` y lo salta (se queda *Pending* en
   disco). Con el token del motor, el bucle lanzaría la excepción de inmediato y dejaría `_waiting`
   desincronizado.</details>

2. `EngineControl.Release` captura `ApplicationException` de `ReleaseMutex`. ¿Cuándo ocurre eso y por qué es
   inofensivo?
   <details><summary>Respuesta</summary>Cuando `Release` se ejecuta en un thread distinto del de `TryAcquire`
   (después de los `await`, el código se reanuda en cualquier thread del pool). Un mutex pertenece a un thread. Es
   inofensivo porque Earshot usa el mutex como señal de presencia: cerrar el handle (`Dispose`) es lo que hace
   desaparecer el nombre.</details>

3. ¿Por qué `FrontWindow` crea un thread dedicado y `EngineControl` no?
   <details><summary>Respuesta</summary>`FrontWindow` debe *esperar* el mutex (una ventana que se cierra le pasa el
   relevo) y tener propiedad real, y la propiedad es por thread. El código de la interfaz salta de thread en thread,
   así que un thread toma el mutex, espera las señales Show/Close/stop con `WaitHandle.WaitAny` y lo libera.
   `EngineControl` solo comprueba si el nombre existe.</details>

4. ¿Contra qué protege `Attempts--` en el manejador de `OperationCanceledException` de `SessionTranscriber`?
   <details><summary>Respuesta</summary>Un apagado durante la transcripción no es un fallo. Sin devolver el
   intento, tres reinicios durante una misma transcripción harían que la protección contra bucles de fallos marcara
   la reunión como *Failed*.</details>

5. ¿Por qué `OnStopped` en `DualTrackRecorder` es solo un `Task.Run(...)`?
   <details><summary>Respuesta</summary>NAudio lo lanza en el propio thread de la captura. Procesarlo significa
   liberar esa captura, y liberarla espera a ese mismo thread: un deadlock. Así que el trabajo pasa a un thread del
   pool.</details>

6. ¿Cómo permite `LiveConfig` que los threads lean las opciones sin lock?
   <details><summary>Respuesta</summary>Nunca cambia una sección en su sitio; reemplaza el objeto de la sección
   entero. Las escrituras de referencias son atómicas, así que un lector ve la sección vieja o la nueva. Los
   lectores que necesitan valores coherentes leen la sección una vez en una variable local.</details>

7. ¿Por qué nunca se cierra el handle del job en `ChildProcessJob`?
   <details><summary>Respuesta</summary>Cerrar el último handle de un job con kill-on-close mata sus procesos.
   Earshot quiere exactamente eso cuando sale, incluidos los fallos, así que deja que Windows cierre el handle al
   salir el proceso.</details>

8. ¿Por qué el manejador de cierre de la consola se bloquea hasta 4 s?
   <details><summary>Respuesta</summary>Windows termina el proceso cuando el manejador vuelve. Bloquearse sobre
   `stopped` da al motor tiempo para finalizar los archivos WAV y guardar la sesión antes de eso.</details>

9. ¿Por qué `TaskStore` puede usar un mutex con nombre, cuando `LocalModelTurn` eligió un archivo de bloqueo para el
   mismo tipo de trabajo?
   <details><summary>Respuesta</summary>Un mutex pertenece a un thread. Quien tiene el turno de `LocalModelTurn.TakeAsync` hace
   `await` mientras lo tiene, así que puede reanudarse en otro thread. `TaskStore.Locked` solo ejecuta código síncrono
   (leer, cambiar, escribir), así que el thread que esperó al mutex es el que lo libera.</details>
