# Producer-consumer queue

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a producer-consumer queue lets one part of a program hand work items to another part
> that processes them at its own pace, so the fast side never waits for the slow side.

## The problem it solves

Earshot has two jobs with very different rhythms:

- **Recording** is real-time. Every 2 seconds the poll loop must check the microphone, and when a meeting
  ends the next one may start at once. It must never block.
- **Transcribing** is slow and heavy. A meeting can take seconds or minutes in Whisper, it uses the GPU, and
  only one Whisper model should be loaded at a time.

If the recording loop transcribed each meeting itself, a meeting that started while the previous one was
being transcribed would be missed. If every finished meeting started its own transcription thread, two or
three Whisper models would fight for the same GPU memory.

The answer is to **separate the two with a queue**: the recording loop (the *producer*) drops each finished
meeting in the queue and goes back to listening; one worker (the *consumer*) takes meetings out one by one.

## Analogy

> 💡 **Analogy.** A bakery counter with a ticket rail. The cashier (producer) takes orders as fast as
> customers come and pins each ticket on the rail. The baker (consumer) takes the oldest ticket, bakes it, then
> takes the next. The cashier never waits for the oven; the baker never has two cakes in the oven at once.
> When the shop closes, the cashier stops pinning tickets ("complete"), and the baker finishes the rail.
>
> Where the analogy stops: Earshot's rail is also written down in a notebook (each meeting's `session.json`
> on disk). If the shop burns down overnight, the morning shift rebuilds the rail from the notebook. A real
> rail of paper tickets would be lost.

## How it works

### The pieces

```mermaid
flowchart LR
    P1["Producer: poll loop (meeting ended)"] -->|TryWrite| Q[("Channel&lt;SessionInfo&gt;")]
    P2["Producer: crash recovery at start"] -->|TryWrite| Q
    P3["Producer: retry after 30 s"] -->|TryWrite| Q
    P4["Producer: user retries failed"] -->|TryWrite| Q
    Q -->|"ReadAllAsync (one at a time)"| C["Consumer: WorkerLoopAsync"]
    C --> W["SessionTranscriber (Whisper)"]
```

- **Queue**: a first-in, first-out (FIFO) buffer that is **thread-safe**: several threads can add and remove
  at the same time without corrupting it.
- **Producers**: any code that adds items. In Earshot there are four kinds (above), on different threads.
- **Consumer**: the code that removes items and processes them. Earshot has exactly **one**, which is what
  guarantees "one meeting at a time".
- **Waiting without spinning**: when the queue is empty, the consumer must *sleep* until an item arrives, not
  check in a loop (which would burn CPU).
- **Completion**: a way for producers to say "no more items will come", so the consumer can finish what is left
  and stop.

### `System.Threading.Channels`

.NET's modern tool for this is `Channel<T>` (namespace `System.Threading.Channels`, part of the base library).
A channel has a `Writer` (for producers) and a `Reader` (for consumers):

| Member | What it does |
|---|---|
| `Channel.CreateUnbounded<T>()` | A channel with no size limit: writes always succeed (until completed). |
| `Channel.CreateBounded<T>(n)` | At most `n` items: a writer must wait (or drop) when full. This is **backpressure**. |
| `Writer.TryWrite(item)` | Adds an item; returns false if the channel was completed. |
| `Writer.WriteAsync(item)` | Same, but waits for room in a bounded channel. |
| `Writer.TryComplete()` | "No more items." Readers drain what is left, then their loops end. |
| `Reader.ReadAsync()` | Waits asynchronously (no thread blocked) for the next item. |
| `Reader.ReadAllAsync()` | An `IAsyncEnumerable<T>`: `await foreach` over every item until the channel is completed and empty. |

The consumer does not block a thread while waiting: `await foreach` suspends the method, and the thread goes
back to the pool until an item arrives. See [async/await and cancellation](async-await-and-cancellation.md).

### Earshot's version, step by step

The channel is a field of the engine:

```csharp
private readonly Channel<SessionInfo> _queue = Channel.CreateUnbounded<SessionInfo>();
```

**Unbounded** is right here: a producer must never wait (the poll loop is real-time), and the number of items
is tiny (a few meetings per day). Memory is not a concern.

A producer (`RecordingEngine.Queue.cs`):

```csharp
private void RequeuePending(SessionInfo session)
{
    session.Status = SessionStatus.Pending;
    _store.Save(session);   // 1. write it down (durable)
    Enqueue(session);       // 2. pin it on the rail (in memory)
}
```

The consumer:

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

Shutdown, in `RunAsync`:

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

A worked timeline (times *illustrative*):

| Time | Producer (poll loop) | Queue | Consumer (worker) |
|---|---|---|---|
| 10:00 | Meeting A ends → `TryWrite(A)` | [A] | wakes, takes A, starts Whisper |
| 10:01 | Meeting B starts recording | [] | transcribing A |
| 10:20 | Meeting B ends → `TryWrite(B)` | [B] | still transcribing A |
| 10:22 | listening | [] | A done; takes B |
| 10:25 | listening | [] | B done; `await` (sleeps, no CPU) |

### Three design points worth studying

**1. The disk is the real queue; the channel is only a doorbell.** Each item's status is saved *before* it is
written to the channel. At start-up, `RecoverUnfinished` rebuilds the queue from every `session.json` with
status `Recording`, `Pending` or `Transcribing`. So a crash, a reboot or an update never loses work, and the
channel can be a simple in-memory structure. This is the same idea as a *durable* message queue (RabbitMQ,
Azure Queue Storage), done with one JSON file per item.

**2. A channel cannot be inspected, so Earshot keeps a mirror.** The dashboard shows "3 meetings waiting".
`Channel<T>` does not let you enumerate its items, so the engine keeps a `List<SessionInfo> _waiting`, updated
under a lock: added just *before* `TryWrite`, removed when the worker takes the item (and undone if
`TryWrite` fails). The order (add first) guarantees the worker never removes an item that was not added yet.

**3. Retrying is just producing again later.** When a transcription fails with attempts left, nothing
special happens in the queue: a background task waits 30 s and calls `Enqueue` again.

```csharp
await Task.Delay(RetryDelay, _time, cancellationToken);
Enqueue(session);
```

Meanwhile the consumer moves on to the next meeting: one bad meeting does not block the others.

### Single consumer as a lock

Having exactly one consumer is a simple way to get **mutual exclusion** over a scarce resource (the GPU, the
Whisper model) without any lock: only the worker ever runs a queued transcription. Earshot also adds the
meeting's details step *inside* the same consumer, "so meetings are handled one at a time". The live
transcription of the meeting being recorded is a second user of Whisper, so the engine coordinates it
explicitly: the worker stops it before each queued transcription (`await StopLive()`), and the poll loop
starts a live pass only when the queue is empty.

### Variants you will meet

| Variant | When |
|---|---|
| Bounded channel with `WriteAsync` | Producers faster than the consumer for a long time (audio buffers, network packets): the bound stops memory from growing. |
| Several consumers | Independent work that can run in parallel (thumbnails, HTTP calls). |
| `BlockingCollection<T>` | The older, thread-blocking API (`Take()` blocks a thread). `Channel<T>` replaced it for async code. |
| `ConcurrentQueue<T>` | A thread-safe queue with no waiting at all: callers poll it. Earshot's status keeps its last 8 log events in one. |

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`RecordingEngine`](../03-modules/core-pipeline.md#recordingengine-sealed-partial-class) | `Channel<SessionInfo>` between the poll loop and the transcription worker; `_waiting` mirror for the status. |
| [`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | `RecoverUnfinished` (rebuild from disk), `RequeuePending` / `Enqueue` (produce), `WorkerLoopAsync` (consume), `RetryLaterAsync` (produce later). |
| [`SessionStore`](../03-modules/core-pipeline.md#sessionstore) | The durable side: `session.json` with `SessionStatus`. |
| [`RunCommand`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | A `ConcurrentQueue<LogEntry>` trimmed to the last 8 entries, read by the status publisher every second. |
| [`EngineHarness`](../../../../tests/Earshot.Tests/Support/EngineHarness.cs) (tests) | A `Channel<string>` of transcript paths: the `TranscriptWritten` event produces, `NextTranscriptAsync` consumes, so a test can `await` the next transcript. |

## 🧪 Try it

Save as `queue.cs` in an empty folder and run `dotnet run queue.cs` (.NET 10 or later runs single-file
programs). A fast producer, a slow single consumer, and a clean shutdown:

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

You will see the three "queued" lines almost at once, then the meetings processed one by one, then
`TryWrite after complete: False` (exactly the case `Enqueue` handles by undoing its `_waiting` entry).

## Going deeper

- 📚 [System.Threading.Channels (Microsoft Learn)](https://learn.microsoft.com/dotnet/core/extensions/channels)
- 📚 [Channel&lt;T&gt; API reference](https://learn.microsoft.com/dotnet/api/system.threading.channels.channel-1)
- 📚 [Iterating with async enumerables (`await foreach`)](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/generate-consume-asynchronous-stream)
- 📚 [BlockingCollection overview](https://learn.microsoft.com/dotnet/standard/collections/thread-safe/blockingcollection-overview) (the older approach)
- In this wiki: [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md), [Core: pipeline](../03-modules/core-pipeline.md).

## Self-check

1. Why is Earshot's channel unbounded instead of bounded?
   <details><summary>Answer</summary>The producer is the real-time recording loop and must never wait, and
   there are only a few items per day, so memory is not a risk.</details>

2. Earshot crashes with three meetings in the channel. Are they lost?
   <details><summary>Answer</summary>No. Each was saved as <code>Pending</code> in its <code>session.json</code>
   before being written to the channel. <code>RecoverUnfinished</code> queues them again at the next start.</details>

3. What does `Writer.TryComplete()` change for the consumer?
   <details><summary>Answer</summary><code>ReadAllAsync</code> keeps returning the items still in the channel,
   then ends instead of waiting forever, so <code>await foreach</code> exits and the worker task completes.</details>

4. Why does Earshot keep a separate `_waiting` list?
   <details><summary>Answer</summary>A <code>Channel&lt;T&gt;</code> cannot be enumerated or counted from
   outside; the status needs the list of waiting meetings for the dashboard.</details>

5. How does having one consumer help with the GPU?
   <details><summary>Answer</summary>Only one queued transcription runs at a time, so only one Whisper model is
   loaded for queued work, with no explicit lock.</details>
