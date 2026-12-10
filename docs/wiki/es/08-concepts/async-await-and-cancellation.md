# Async/await y cancelación

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** `async`/`await` permite que un método espere un trabajo lento (un temporizador, un archivo,
> una llamada de red, otra tarea) sin bloquear un thread, y un `CancellationToken` permite a quien llama pedir que
> ese trabajo se detenga antes.

## El problema que resuelve

Casi todo lo que hace Earshot es *esperar*: el siguiente tick de 2 segundos, el siguiente segundo para escribir el
estado, una hora antes de la siguiente pasada de retención, que termine un proceso hijo, una respuesta HTTP de un
modelo de lenguaje. Si cada espera bloqueara un thread, el grabador necesitaría decenas de threads sin hacer nada,
cada uno con su coste de memoria.

Y cada una de estas esperas tiene que ser **interrumpible**: cuando pulsas Ctrl+C, ejecutas `earshot stop` o eliges
Exit en el icono junto al reloj, todas tienen que terminar rápido y en un orden seguro, sin destrozar un archivo WAV
escrito a medias.

## Analogía

> 💡 **Analogía.** Un cocinero mete un pastel en el horno y pone un temporizador. No se queda plantado delante del
> horno (bloqueando); se va a picar verduras, y el temporizador lo vuelve a llamar (`await` + continuación). Cuando
> el restaurante cierra, el encargado grita "¡paren!" (cancelar). Cada cocinero termina el corte que está haciendo,
> deja el cuchillo en un lugar seguro y se va (cancelación cooperativa).
>
> Dónde deja de funcionar: el cocinero que vuelve al horno puede ser *otro* cocinero (el código después de `await`
> suele ejecutarse en otro thread). Y un cocinero metido de lleno en una tarea que no se puede pausar (el código
> nativo de Whisper) no oirá el grito hasta que termine la tarea.

## Cómo funciona

### Task

Una `Task` representa un trabajo que termina más tarde; una `Task<T>` además produce un valor. Una tarea está
*completada* (con un valor, con una excepción o cancelada) o todavía no.

### async/await

```csharp
// LiveConfig.cs, ConfigReloader.RunAsync
public async Task RunAsync(TimeSpan interval, CancellationToken cancellationToken)
{
    try
    {
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            CheckNow();
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

Lo que pasa en tiempo de ejecución:

```mermaid
sequenceDiagram
    participant C as "Quien llama (RunEngineAsync)"
    participant M as "Máquina de estados de RunAsync"
    participant T as "PeriodicTimer"
    participant P as "Thread pool"
    C->>M: RunAsync(2 s, token)
    M->>T: WaitForNextTickAsync(token)
    T-->>M: todavía no completada
    M-->>C: devuelve una Task (no completada)
    Note over C: quien llama sigue: arranca el motor, etc.
    T->>P: 2 s después: tick
    P->>M: reanuda después del await
    M->>M: CheckNow(), vuelve al bucle, await otra vez
```

1. El método se ejecuta de forma **síncrona** hasta el primer `await` de algo que todavía no ha terminado.
2. Ahí registra "llámame de vuelta" en esa tarea y **devuelve** una `Task` sin terminar a quien lo llamó.
3. Cuando lo esperado termina, se ejecuta el resto del método; en un programa de consola, en un thread del thread
   pool.
4. Cuando el método llega al final, su `Task` se completa. Una excepción lanzada dentro se guarda en la tarea y se
   vuelve a lanzar en quien haga `await` sobre ella.

El compilador construye esto como una clase **máquina de estados**: las variables locales se convierten en campos y
cada `await` se convierte en un punto de reanudación numerado.

### ¿Dónde se reanuda el código? SynchronizationContext

| Programa | Contexto | El código después de `await` se ejecuta en |
|---|---|---|
| `earshot.exe` (consola) | Ninguno | Cualquier thread del thread pool. |
| `earshot-app.exe` (WPF), con await desde el thread de la UI | `DispatcherSynchronizationContext` | De vuelta en el thread de la UI. |

Por eso la app puede hacer `await` y después tocar controles, mientras que el código de la CLI nunca supone que está
en un thread concreto. Earshot no usa `ConfigureAwait(false)` en ningún sitio. En los procesos de consola no hay
contexto, así que no cambiaría nada; en la app, reanudar en el thread de la UI suele ser lo que quieren los
view-models.

### Cancelación

```mermaid
flowchart LR
    CTS["CancellationTokenSource"] -->|".Token"| A["bucle del motor"]
    CTS -->|".Token"| B["recargador de configuración"]
    CTS -->|".Token"| C["bucle de actualización"]
    CTS -->|".Token"| D["bucle de retención"]
    L["CTS enlazado + CancelAfter(30 min)"] --> H["hook: WaitForExitAsync"]
    CTS2["token de quien llama"] --> L
```

- **`CancellationTokenSource`** (CTS): es dueño del botón "cancelar": `Cancel()`, `CancelAsync()`,
  `CancelAfter(tiempo)`.
- **`CancellationToken`**: la vista de solo lectura que se entrega al trabajo: `IsCancellationRequested`,
  `ThrowIfCancellationRequested()`, `Register(callback)`.
- **`OperationCanceledException`** (OCE): lo que lanzan los métodos cancelables (`Task.Delay`,
  `WaitForNextTickAsync`, `ReadLineAsync`, `HttpClient`...). `TaskCanceledException` es una subclase.
- **Source enlazado**: `CancellationTokenSource.CreateLinkedTokenSource(token)` se cancela cuando se cancela el
  token exterior, o cuando se cancela él mismo (por ejemplo con `CancelAfter`).

La cancelación es **cooperativa**. No se aborta nada. El código solo se cancela en los puntos donde comprueba el
token.

### Ejemplo práctico: un plazo para un proceso hijo

`SessionHook` ejecuta el comando del usuario después de una reunión y lo espera, pero no para siempre:

```csharp
// SessionHook.cs, RunAsync
using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
timeout.CancelAfter(Timeout); // TimeSpan.FromMinutes(30)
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

Si el comando termina en 3 s (*ilustrativo*), el `await` se completa y se registra en el log el código de salida.
Si sigue ejecutándose después de 30 min, el source enlazado se cancela solo, el `await` lanza OCE y Earshot deja de
esperar. El comando en sí **no** se mata: cancelar una espera no cancela aquello que se esperaba.

### Ejemplo práctico: detener significa "terminar la pieza actual"

Cuando el grabador se detiene mientras se transcribe una reunión:

1. `cts.Cancel()` (Ctrl+C, `earshot stop`, Exit en el icono junto al reloj, actualización).
2. El `WaitForNextTickAsync(token)` del bucle del motor lanza OCE; `RunAsync` la captura **solo** si era nuestro
   token:

   ```csharp
   // RecordingEngine.cs, RunAsync
   catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
   {
   }
   ```

3. Whisper puede estar dentro de código nativo, transcribiendo un fragmento de voz de como mucho 28 s. Earshot pasa
   el token al `ProcessAsync` de Whisper.net y además lo comprueba él mismo antes de cada fragmento
   (`cancellationToken.ThrowIfCancellationRequested()` en `WhisperTranscriber.TranscribeRegionsAsync`). Haga lo que
   haga la biblioteca nativa con el token a mitad de fragmento, la siguiente comprobación lanza la excepción como
   muy tarde.
4. `SessionTranscriber` captura la OCE, devuelve la sesión a *Pending*, devuelve el intento (`Attempts--`), guarda
   y vuelve a lanzar la excepción para que quienes llaman sepan que se canceló.
5. El worker termina; la pasada en vivo se cancela con `await _stop.CancelAsync()` y se **espera** antes de liberar
   su modelo.

### Cosas que Earshot hace a propósito

| Patrón | Ejemplo | Por qué |
|---|---|---|
| `CancellationToken.None` | `_queue.Reader.ReadAllAsync(CancellationToken.None)` | El worker tiene que vaciar el canal incluso mientras se detiene (en su lugar, se salta los elementos). |
| Filtro de excepción `when (token.IsCancellationRequested)` | `RecordingEngine.RunAsync`, `LiveTranscription.PassAsync` | Tragarse solo *nuestra* cancelación; cualquier otra cosa es un error real. |
| Fire-and-forget (lanzar y olvidar) `_ =` | `_ = RetryLaterAsync(session, cancellationToken);` `_ = SessionHook.RunAsync(...)` | Quien llama no debe esperar; estos métodos capturan sus propias excepciones, así que no se pierde ninguna. |
| `Task.WhenAny(task, Task.Delay(...))` | `PublishStatusAsync`, el panel en vivo | "Espera 1 s, o menos si el motor termina antes." |
| `await CancelAsync()` | `LiveTranscription.StopAsync`, el bucle de actualización | Ejecuta los callbacks del token sin bloquear con ellos el thread de quien llama. |
| `InlineProgress<T>` en lugar de `Progress<T>` | Fases de la transcripción | `Progress<T>` publica cada aviso en el pool, así que un "transcribing 100%" tardío podría llegar después de "saving". `InlineProgress` avisa en el thread que llama, en orden. |
| Ámbito de cancelación por Ctrl+C | `CtrlCCancellation` | Ctrl+C cancela los ámbitos abiertos en lugar de matar el proceso; un ámbito terminado devuelve la tecla (commit `5ad55f3`). |

### Trampas

> ⚠️ **Cuidado.** `lock` y `await` no se mezclan: un `lock` pertenece a un thread y, después de `await`, puedes
> estar en otro. El compilador rechaza `await` dentro de `lock`. Earshot mantiene sus bloques `lock (_gate)` cortos y
> síncronos, y usa un *archivo* de bloqueo (`details.lock`, `LocalModelTurn`) donde un método async tiene que mantener un bloqueo entre
> procesos.

> ⚠️ **Cuidado.** Los métodos `async void` no se pueden esperar y sus excepciones tiran abajo el proceso. Earshot
> usa `async void` solo para manejadores de eventos de WPF, donde la firma viene impuesta (por ejemplo
> `AiView.SaveKey_Click`).

> ⚠️ **Cuidado.** Bloquearse sobre una tarea (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) en un thread de UI
> puede provocar un deadlock si la tarea necesita ese thread para terminar. Earshot solo bloquea donde es seguro:
> `FrontWindow.TryClaim` espera un `TaskCompletionSource` completado por un thread *distinto*, creado con
> `RunContinuationsAsynchronously`.

## Dónde aparece en Earshot

| Clase | Qué hace con async/cancelación |
|---|---|
| [`RunCommand`](../03-modules/cli-program-and-commands.md) | Crea el único `cts`, arranca cinco bucles con su token y los espera en orden. |
| [`CtrlCCancellation`](../03-modules/cli-program-and-commands.md) | Una subclase de CTS que Ctrl+C cancela; los ámbitos se anidan. |
| [`RecordingEngine`](../03-modules/core-pipeline.md) | Bucle con `PeriodicTimer`, worker con `Channel`, reintento con `Task.Delay(RetryDelay, _time, token)`. |
| [`SessionTranscriber`](../03-modules/core-pipeline.md) | Con una OCE: vuelta a *Pending*, `Attempts--`, se vuelve a lanzar. |
| [`LiveTranscription`](../03-modules/core-pipeline.md) | CTS propio `_stop`; `StopAsync` cancela y después espera la pasada. |
| [`SessionHook`](../03-modules/core-pipeline.md) | CTS enlazado con `CancelAfter(30 min)`. |
| [`LlamaServer`](../03-modules/core-details.md) | Llamadas de `HttpClient` con el token de quien llama; un CTS de 10 s al esperar a que el servidor termine. |
| [`DetailsGenerator`](../03-modules/core-details.md) | `await using` del archivo de bloqueo y del servidor; `Task.Delay(2 s, token)` entre intentos. |
| [`ConfigReloader`](../03-modules/core-configuration.md) | `PeriodicTimer` cada 2 s hasta que se cancela. |
| [`McpServer`](../03-modules/core-output.md) | Bucle `ReadLineAsync(token)` sobre stdin. |
| [`UpdateService`](../03-modules/core-updates.md) | Descarga async con el token; el bucle de actualización cancela el grabador entero para reiniciarlo. |

## 🧪 Pruébalo

Guarda esto como `app.cs` en una carpeta vacía y ejecuta `dotnet run app.cs`. Pulsa Ctrl+C una vez mientras se
ejecuta.

```csharp
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); Console.WriteLine("Ctrl+C: asking to stop..."); };

var loop = TickAsync(cts.Token);           // like the engine loop
var hook = WaitWithDeadlineAsync(cts.Token); // like SessionHook, with a 5-s deadline
await Task.WhenAll(loop, hook);
Console.WriteLine("Everything stopped cleanly.");

static async Task TickAsync(CancellationToken token)
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
    try
    {
        do
        {
            Console.WriteLine($"tick on thread {Environment.CurrentManagedThreadId}");
            Thread.Sleep(500); // a piece of work that ignores the token, like native Whisper
        }
        while (await timer.WaitForNextTickAsync(token));
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
        Console.WriteLine("loop: cancelled after finishing its current piece");
    }
}

static async Task WaitWithDeadlineAsync(CancellationToken token)
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
    timeout.CancelAfter(TimeSpan.FromSeconds(5));
    try
    {
        await Task.Delay(Timeout.Infinite, timeout.Token); // a "child" that never ends
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine(token.IsCancellationRequested ? "wait: cancelled by Ctrl+C" : "wait: deadline passed, no longer waiting");
    }
}
```

Observa: el id del thread cambia entre ticks; a los 5 s el plazo se cumple sin Ctrl+C; después de Ctrl+C el bucle
termina sus 500 ms de "trabajo" antes de detenerse.

## Para profundizar

- 📚 [Programación asincrónica con async y await](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/) — guía de C#.
- 📚 [Patrón asincrónico basado en tareas (TAP)](https://learn.microsoft.com/dotnet/standard/asynchronous-programming-patterns/task-based-asynchronous-pattern-tap).
- 📚 [Cancelación en subprocesos administrados](https://learn.microsoft.com/dotnet/standard/threading/cancellation-in-managed-threads).
- 📚 [`PeriodicTimer`](https://learn.microsoft.com/dotnet/api/system.threading.periodictimer).
- 📚 [`System.Threading.Channels`](https://learn.microsoft.com/dotnet/core/extensions/channels).
- En esta wiki: [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md),
  [Cola productor-consumidor](producer-consumer-queue.md), [Proceso y thread](process-and-thread.md).

## Autoevaluación

1. En el grabador de consola, ¿en qué thread se ejecuta el código después de un `await`? ¿Y en la app WPF, cuando
   se hace await desde el manejador de un botón?
   <details><summary>Respuesta</summary>Consola: cualquier thread del thread pool (no hay contexto de
   sincronización). WPF: de vuelta en el thread de la UI, a través del contexto de sincronización del
   dispatcher.</details>

2. Después de que se dispara `timeout.CancelAfter(30 min)` en `SessionHook`, ¿sigue ejecutándose el comando del
   usuario?
   <details><summary>Respuesta</summary>Sí. Solo se canceló la *espera*. Earshot registra en el log que ya no lo
   espera; el comando sigue ejecutándose.</details>

3. ¿Por qué `RunAsync` captura la OCE con `when (cancellationToken.IsCancellationRequested)`?
   <details><summary>Respuesta</summary>Para tragarse solo la cancelación que Earshot pidió. Una OCE de otro origen
   (por ejemplo, un timeout interno) seguiría saliendo a la luz como error en lugar de quedar oculta.</details>

4. ¿Por qué una detención puede tardar hasta unos segundos mientras Whisper está trabajando?
   <details><summary>Respuesta</summary>La cancelación es cooperativa. Nada aborta el código nativo desde fuera; el
   token solo se respeta donde el código lo comprueba. Earshot lo comprueba antes de cada fragmento de voz (como
   mucho 28 s de audio), así que en el peor caso primero termina el fragmento en curso.</details>

5. ¿Por qué Earshot usa su propio `InlineProgress<T>` en lugar de `Progress<T>`?
   <details><summary>Respuesta</summary>`Progress<T>` publica cada aviso en el thread pool (en una app de consola),
   así que los avisos pueden llegar desordenados: un "transcribing 100%" tardío después de "saving".
   `InlineProgress<T>` llama al manejador en el thread que avisa, en orden.</details>

6. ¿Qué tiene de malo `lock (_gate) { await SaveAsync(); }`, y qué hace Earshot en su lugar?
   <details><summary>Respuesta</summary>No compila: después de `await` el código puede reanudarse en otro thread, y
   un `lock` tiene que liberarlo el thread que lo tomó. Earshot mantiene los locks cortos y síncronos, y para un
   bloqueo async entre procesos mantiene un archivo abierto con `FileShare.None`.</details>
