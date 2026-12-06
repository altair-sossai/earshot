# Cola productor-consumidor

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** una cola productor-consumidor permite que una parte de un programa entregue elementos de
> trabajo a otra parte que los procesa a su propio ritmo, de modo que el lado rápido nunca espera al lento.

## El problema que resuelve

Earshot tiene dos tareas con ritmos muy distintos:

- **Grabar** es en tiempo real. Cada 2 segundos el bucle de sondeo debe comprobar el micrófono, y cuando termina una
  reunión la siguiente puede empezar enseguida. Nunca debe bloquearse.
- **Transcribir** es lento y pesado. Una reunión puede tardar segundos o minutos en Whisper, usa la GPU, y solo
  debería haber un modelo de Whisper cargado a la vez.

Si el bucle de grabación transcribiera él mismo cada reunión, se perdería una reunión que empezara mientras se
transcribe la anterior. Si cada reunión terminada arrancara su propio thread de transcripción, dos o tres modelos
de Whisper se pelearían por la misma memoria de la GPU.

La respuesta es **separar los dos con una cola**: el bucle de grabación (el *productor*) deja cada reunión terminada
en la cola y vuelve a escuchar; un worker (el *consumidor*) saca las reuniones una por una.

## Analogía

> 💡 **Analogía.** El mostrador de una panadería con un riel de comandas. El cajero (productor) toma los pedidos tan
> rápido como llegan los clientes y engancha cada comanda en el riel. El panadero (consumidor) toma la comanda más
> antigua, la hornea y luego toma la siguiente. El cajero nunca espera al horno; el panadero nunca tiene dos
> pasteles en el horno a la vez. Cuando la tienda cierra, el cajero deja de enganchar comandas ("completar"), y el
> panadero termina las del riel.
>
> Dónde se detiene la analogía: el riel de Earshot también está apuntado en un cuaderno (el `session.json` de cada
> reunión en el disco). Si la tienda se quema por la noche, el turno de la mañana reconstruye el riel a partir del
> cuaderno. Un riel real de comandas de papel se perdería.

## Cómo funciona

### Las piezas

```mermaid
flowchart LR
    P1["Productor: bucle de sondeo (la reunión terminó)"] -->|TryWrite| Q[("Channel&lt;SessionInfo&gt;")]
    P2["Productor: recuperación tras caída al arrancar"] -->|TryWrite| Q
    P3["Productor: reintento al cabo de 30 s"] -->|TryWrite| Q
    P4["Productor: el usuario reintenta las fallidas"] -->|TryWrite| Q
    Q -->|"ReadAllAsync (una cada vez)"| C["Consumidor: WorkerLoopAsync"]
    C --> W["SessionTranscriber (Whisper)"]
```

- **Cola**: un buffer FIFO (el primero en entrar es el primero en salir) **thread-safe**: varios threads pueden
  añadir y sacar al mismo tiempo sin corromperla.
- **Productores**: cualquier código que añade elementos. En Earshot hay cuatro tipos (arriba), en threads distintos.
- **Consumidor**: el código que saca los elementos y los procesa. Earshot tiene exactamente **uno**, que es lo que
  garantiza "una reunión cada vez".
- **Esperar sin girar en vacío**: cuando la cola está vacía, el consumidor debe *dormir* hasta que llegue un
  elemento, no comprobar en un bucle (lo que gastaría CPU).
- **Finalización**: una forma de que los productores digan "no van a llegar más elementos", para que el consumidor
  pueda terminar lo que queda y detenerse.

### `System.Threading.Channels`

La herramienta moderna de .NET para esto es `Channel<T>` (espacio de nombres `System.Threading.Channels`, parte de
la biblioteca base). Un canal tiene un `Writer` (para los productores) y un `Reader` (para los consumidores):

| Miembro | Qué hace |
|---|---|
| `Channel.CreateUnbounded<T>()` | Un canal sin límite de tamaño: las escrituras siempre tienen éxito (hasta que se completa). |
| `Channel.CreateBounded<T>(n)` | Como mucho `n` elementos: un escritor debe esperar (o descartar) cuando está lleno. Esto es **backpressure** (contrapresión). |
| `Writer.TryWrite(item)` | Añade un elemento; devuelve false si el canal ya se completó. |
| `Writer.WriteAsync(item)` | Lo mismo, pero espera a que haya sitio en un canal acotado. |
| `Writer.TryComplete()` | "No hay más elementos." Los lectores vacían lo que queda y luego sus bucles terminan. |
| `Reader.ReadAsync()` | Espera de forma asíncrona (sin bloquear ningún thread) el siguiente elemento. |
| `Reader.ReadAllAsync()` | Un `IAsyncEnumerable<T>`: `await foreach` sobre cada elemento hasta que el canal se complete y quede vacío. |

El consumidor no bloquea un thread mientras espera: `await foreach` suspende el método, y el thread vuelve al pool
hasta que llega un elemento. Consulta [async/await y cancelación](async-await-and-cancellation.md).

### La versión de Earshot, paso a paso

El canal es un campo del motor:

```csharp
private readonly Channel<SessionInfo> _queue = Channel.CreateUnbounded<SessionInfo>();
```

**Sin límite** es lo correcto aquí: un productor nunca debe esperar (el bucle de sondeo es en tiempo real), y el
número de elementos es diminuto (unas pocas reuniones al día). La memoria no es un problema.

Un productor (`RecordingEngine.Queue.cs`):

```csharp
private void RequeuePending(SessionInfo session)
{
    session.Status = SessionStatus.Pending;
    _store.Save(session);   // 1. write it down (durable)
    Enqueue(session);       // 2. pin it on the rail (in memory)
}
```

El consumidor:

```csharp
private async Task WorkerLoopAsync(CancellationToken cancellationToken)
{
    await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
    {
        // ...
        if (cancellationToken.IsCancellationRequested)
        {
            continue; // stays Pending on disk; resumed on next start
        }

        var written = await TranscribeQueuedAsync(session, cancellationToken);
        // ...
    }
}
```

El apagado, en `RunAsync`:

```csharp
finally
{
    EndSession(discardIfShort: false);   // the last meeting is queued...
    _queue.Writer.TryComplete();         // ...then the rail is closed
    SetState(EngineState.Stopped);
}
// ...
await worker;                             // the consumer drains and ends
```

Una línea de tiempo completa (horas *ilustrativas*):

| Hora | Productor (bucle de sondeo) | Cola | Consumidor (worker) |
|---|---|---|---|
| 10:00 | Termina la reunión A → `TryWrite(A)` | [A] | despierta, toma A, arranca Whisper |
| 10:01 | Empieza a grabarse la reunión B | [] | transcribiendo A |
| 10:20 | Termina la reunión B → `TryWrite(B)` | [B] | sigue transcribiendo A |
| 10:22 | escuchando | [] | A terminada; toma B |
| 10:25 | escuchando | [] | B terminada; `await` (duerme, sin CPU) |

### Tres puntos de diseño que vale la pena estudiar

**1. El disco es la cola real; el canal es solo un timbre.** El estado de cada elemento se guarda *antes* de
escribirlo en el canal. Al arrancar, `RecoverUnfinished` reconstruye la cola a partir de cada `session.json` con
estado `Recording`, `Pending` o `Transcribing`. Así, una caída, un reinicio o una actualización nunca pierden
trabajo, y el canal puede ser una estructura simple en memoria. Es la misma idea que una cola de mensajes
*duradera* (RabbitMQ, Azure Queue Storage), hecha con un archivo JSON por elemento.

**2. Un canal no se puede inspeccionar, así que Earshot mantiene un espejo.** El panel de la terminal muestra "3
reuniones esperando". `Channel<T>` no permite enumerar sus elementos, así que el motor mantiene una
`List<SessionInfo> _waiting`, actualizada bajo un lock: se añade justo *antes* de `TryWrite` y se quita cuando el
worker toma el elemento (y se deshace si `TryWrite` falla). El orden (añadir primero) garantiza que el worker nunca
quite un elemento que aún no se añadió.

**3. Reintentar es simplemente volver a producir más tarde.** Cuando una transcripción falla y quedan intentos, no
pasa nada especial en la cola: una tarea en segundo plano espera 30 s y vuelve a llamar a `Enqueue`.

```csharp
await Task.Delay(RetryDelay, _time, cancellationToken);
Enqueue(session);
```

Mientras tanto, el consumidor pasa a la siguiente reunión: una reunión problemática no bloquea a las demás.

### Un solo consumidor como lock

Tener exactamente un consumidor es una forma sencilla de conseguir **exclusión mutua** sobre un recurso escaso (la
GPU, el modelo de Whisper) sin ningún lock: solo el worker ejecuta una transcripción de la cola. Earshot también
añade el paso de los detalles de la reunión *dentro* del mismo consumidor, "so meetings are handled one at a time"
(para que las reuniones se traten de una en una). La transcripción en vivo de la reunión que se está grabando es un
segundo usuario de Whisper, así que el motor la coordina de forma explícita: el worker la detiene antes de cada
transcripción de la cola (`await StopLive()`), y el bucle de sondeo arranca una pasada en vivo solo cuando la cola
está vacía.

### Variantes que te encontrarás

| Variante | Cuándo |
|---|---|
| Canal acotado con `WriteAsync` | Productores más rápidos que el consumidor durante mucho tiempo (buffers de audio, paquetes de red): el límite impide que la memoria crezca. |
| Varios consumidores | Trabajo independiente que puede ejecutarse en paralelo (miniaturas, llamadas HTTP). |
| `BlockingCollection<T>` | La API más antigua, que bloquea threads (`Take()` bloquea un thread). `Channel<T>` la sustituyó para el código async. |
| `ConcurrentQueue<T>` | Una cola thread-safe sin ninguna espera: quienes la usan la consultan periódicamente. El estado de Earshot guarda en una sus 8 últimos eventos de log. |

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`RecordingEngine`](../03-modules/core-pipeline.md#recordingengine-sealed-partial-class) | `Channel<SessionInfo>` entre el bucle de sondeo y el worker de transcripción; espejo `_waiting` para el estado. |
| [`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | `RecoverUnfinished` (reconstruir desde el disco), `RequeuePending` / `Enqueue` (producir), `WorkerLoopAsync` (consumir), `RetryLaterAsync` (producir más tarde). |
| [`SessionStore`](../03-modules/core-pipeline.md#sessionstore) | El lado duradero: `session.json` con `SessionStatus`. |
| [`RunCommand`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Una `ConcurrentQueue<LogEntry>` recortada a las 8 últimas entradas, que el publicador del estado lee cada segundo. |
| [`EngineHarness`](../../../../tests/Earshot.Tests/Support/EngineHarness.cs) (pruebas) | Un `Channel<string>` de rutas de transcripciones: el evento `TranscriptWritten` produce, `NextTranscriptAsync` consume, para que una prueba pueda hacer `await` de la siguiente transcripción. |

## 🧪 Pruébalo

Guárdalo como `queue.cs` en una carpeta vacía y ejecuta `dotnet run queue.cs` (.NET 10 o posterior ejecuta
programas de un solo archivo). Un productor rápido, un único consumidor lento y un apagado limpio:

```csharp
using System.Threading.Channels;

var queue = Channel.CreateUnbounded<string>();

var consumer = Task.Run(async () =>
{
    await foreach (var meeting in queue.Reader.ReadAllAsync())
    {
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} start  {meeting}");
        await Task.Delay(1500);                      // "Whisper"
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} done   {meeting}");
    }
    Console.WriteLine("consumer: channel completed and empty, stopping");
});

foreach (var name in new[] { "meeting A", "meeting B", "meeting C" })
{
    queue.Writer.TryWrite(name);
    Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} queued {name} (producer did not wait)");
    await Task.Delay(300);
}

queue.Writer.TryComplete();
Console.WriteLine($"TryWrite after complete: {queue.Writer.TryWrite("late meeting")}");
await consumer;
```

Verás las tres líneas "queued" casi a la vez, luego las reuniones procesadas una por una, y después
`TryWrite after complete: False` (exactamente el caso que `Enqueue` gestiona deshaciendo su entrada en
`_waiting`).

## Para profundizar

- 📚 [System.Threading.Channels (Microsoft Learn)](https://learn.microsoft.com/dotnet/core/extensions/channels)
- 📚 [Referencia de la API Channel&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.channels.channel-1)
- 📚 [Iterating with async enumerables (`await foreach`)](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/generate-consume-asynchronous-stream)
- 📚 [BlockingCollection overview](https://learn.microsoft.com/dotnet/standard/collections/thread-safe/blockingcollection-overview) (el enfoque más antiguo)
- En esta wiki: [Concurrencia y procesos](../02-fundamentals/07-concurrency-and-processes.md), [Core: pipeline](../03-modules/core-pipeline.md).

## Autoevaluación

1. ¿Por qué el canal de Earshot es sin límite en lugar de acotado?
   <details><summary>Respuesta</summary>El productor es el bucle de grabación en tiempo real y nunca debe esperar, y
   solo hay unos pocos elementos al día, así que la memoria no es un riesgo.</details>

2. Earshot se cae con tres reuniones en el canal. ¿Se pierden?
   <details><summary>Respuesta</summary>No. Cada una se guardó como <code>Pending</code> en su
   <code>session.json</code> antes de escribirse en el canal. <code>RecoverUnfinished</code> las vuelve a poner en
   cola en el siguiente arranque.</details>

3. ¿Qué cambia `Writer.TryComplete()` para el consumidor?
   <details><summary>Respuesta</summary><code>ReadAllAsync</code> sigue devolviendo los elementos que quedan en el
   canal y luego termina en lugar de esperar para siempre, así que <code>await foreach</code> sale y la tarea del
   worker se completa.</details>

4. ¿Por qué Earshot mantiene una lista `_waiting` aparte?
   <details><summary>Respuesta</summary>Un <code>Channel&lt;T&gt;</code> no se puede enumerar ni contar desde
   fuera; el estado necesita la lista de reuniones en espera para el panel de la terminal.</details>

5. ¿Cómo ayuda tener un solo consumidor con la GPU?
   <details><summary>Respuesta</summary>Solo se ejecuta una transcripción de la cola a la vez, así que solo hay un
   modelo de Whisper cargado para el trabajo de la cola, sin ningún lock explícito.</details>
