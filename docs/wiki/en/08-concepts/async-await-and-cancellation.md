# Async/await and cancellation

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** `async`/`await` lets a method wait for slow work (a timer, a file, a network call, another
> task) without blocking a thread, and a `CancellationToken` lets the caller ask that work to stop early.

## The problem it solves

Most of what Earshot does is *waiting*: for the next 2-second tick, for the next second to write the status, for an
hour before the next retention pass, for a child process to exit, for an HTTP answer from a language model. If each
wait blocked a thread, the recorder would need dozens of threads doing nothing, each costing memory.

And every one of these waits must be **interruptible**: when you press Ctrl+C, run `earshot stop` or choose Exit in
the tray, all of them must end quickly and in a safe order, without killing a half-written WAV file.

## Analogy

> 💡 **Analogy.** A cook puts a cake in the oven and sets a timer. They do not stand in front of the oven
> (blocking); they go and chop vegetables, and the timer calls them back (`await` + continuation). When the
> restaurant closes, the manager shouts "stop!" (cancel). Each cook finishes the cut in progress, puts the knife
> down safely, and leaves (cooperative cancellation).
>
> Where it stops working: the cook who comes back to the oven may be a *different* cook (the code after `await`
> often runs on another thread). And a cook deep inside a task that cannot be paused (native Whisper code) will not
> hear the shout until the task is done.

## How it works

### Task

A `Task` represents work that finishes later; a `Task<T>` also produces a value. A task is *completed* (with a value,
with an exception, or cancelled) or not yet.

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

What happens at runtime:

```mermaid
sequenceDiagram
    participant C as "Caller (RunEngineAsync)"
    participant M as "RunAsync state machine"
    participant T as "PeriodicTimer"
    participant P as "Thread pool"
    C->>M: RunAsync(2 s, token)
    M->>T: WaitForNextTickAsync(token)
    T-->>M: not completed yet
    M-->>C: returns a Task (not completed)
    Note over C: caller goes on: starts the engine, etc.
    T->>P: 2 s later: tick
    P->>M: resume after await
    M->>M: CheckNow(), loop, await again
```

1. The method runs **synchronously** until the first `await` of something not yet finished.
2. There it registers "call me back" on that task, and **returns** an unfinished `Task` to its caller.
3. When the awaited thing finishes, the rest of the method runs — in a console program, on a thread-pool thread.
4. When the method reaches its end, its `Task` completes. An exception thrown inside is stored in the task and
   re-thrown at whoever `await`s it.

The compiler builds this as a **state machine** class: locals become fields, each `await` becomes a numbered
resume point.

### Where does the code resume? SynchronizationContext

| Program | Context | Code after `await` runs on |
|---|---|---|
| `earshot.exe` (console) | None | Any thread-pool thread. |
| `earshot-app.exe` (WPF), awaited from the UI thread | `DispatcherSynchronizationContext` | Back on the UI thread. |

That is why the app can `await` and then touch controls, while the CLI code never assumes it is on a given thread.
Earshot does not use `ConfigureAwait(false)` anywhere. In the console processes there is no context, so it would
change nothing; in the app, resuming on the UI thread is usually what the view models want.

### Cancellation

```mermaid
flowchart LR
    CTS["CancellationTokenSource"] -->|".Token"| A["engine loop"]
    CTS -->|".Token"| B["config reloader"]
    CTS -->|".Token"| C["update loop"]
    CTS -->|".Token"| D["retention loop"]
    L["Linked CTS + CancelAfter(30 min)"] --> H["hook: WaitForExitAsync"]
    CTS2["caller token"] --> L
```

- **`CancellationTokenSource`** (CTS): owns the "cancel" button: `Cancel()`, `CancelAsync()`, `CancelAfter(time)`.
- **`CancellationToken`**: the read-only view handed to work: `IsCancellationRequested`,
  `ThrowIfCancellationRequested()`, `Register(callback)`.
- **`OperationCanceledException`** (OCE): what cancellable methods throw (`Task.Delay`, `WaitForNextTickAsync`,
  `ReadLineAsync`, `HttpClient`...). `TaskCanceledException` is a subclass.
- **Linked source**: `CancellationTokenSource.CreateLinkedTokenSource(token)` is cancelled when the outer token is,
  or when it is cancelled itself (for example by `CancelAfter`).

Cancellation is **cooperative**. Nothing is aborted. Code is cancelled only at points where it checks the token.

### Worked example: a deadline on a child process

`SessionHook` runs the user's command after a meeting and waits for it, but not forever:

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

If the command finishes in 3 s (*illustrative*), the `await` completes and the exit code is logged. If it is still
running after 30 min, the linked source cancels itself, the `await` throws OCE, and Earshot stops waiting. The
command itself is **not** killed: cancelling a wait does not cancel the thing waited for.

### Worked example: stop means "finish the current piece"

When the recorder stops while a meeting is being transcribed:

1. `cts.Cancel()` (Ctrl+C, `earshot stop`, tray Exit, update).
2. The engine loop's `WaitForNextTickAsync(token)` throws OCE; `RunAsync` catches it **only** if it was our token:

   ```csharp
   // RecordingEngine.cs, RunAsync
   catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
   {
   }
   ```

3. Whisper may be inside native code, transcribing a speech chunk of at most 28 s. Earshot passes the token to
   Whisper.net's `ProcessAsync` and also checks it itself before each chunk
   (`cancellationToken.ThrowIfCancellationRequested()` in `WhisperTranscriber.TranscribeRegionsAsync`). Whatever the
   native library does with the token mid-chunk, the next check throws at the latest.
4. `SessionTranscriber` catches the OCE, puts the session back to *Pending*, gives back the attempt
   (`Attempts--`), saves, and re-throws so callers know it was cancelled.
5. The worker ends; the live pass is cancelled with `await _stop.CancelAsync()` and **awaited** before its model is
   freed.

### Things Earshot does on purpose

| Pattern | Example | Why |
|---|---|---|
| `CancellationToken.None` | `_queue.Reader.ReadAllAsync(CancellationToken.None)` | The worker must drain the channel even while stopping (it skips items instead). |
| Exception filter `when (token.IsCancellationRequested)` | `RecordingEngine.RunAsync`, `LiveTranscription.PassAsync` | Swallow only *our* cancellation; anything else is a real error. |
| Fire-and-forget `_ =` | `_ = RetryLaterAsync(session, cancellationToken);` `_ = SessionHook.RunAsync(...)` | The caller must not wait; these methods catch their own exceptions, so none is lost. |
| `Task.WhenAny(task, Task.Delay(...))` | `PublishStatusAsync`, the live dashboard | "Wait 1 s, or less if the engine ends first." |
| `await CancelAsync()` | `LiveTranscription.StopAsync`, the update loop | Runs the token's callbacks without blocking the caller's thread on them. |
| `InlineProgress<T>` instead of `Progress<T>` | Transcription phases | `Progress<T>` posts each report to the pool, so a late "transcribing 100%" could land after "saving". `InlineProgress` reports on the calling thread, in order. |
| Cancellation scope per Ctrl+C | `CtrlCCancellation` | Ctrl+C cancels the open scopes instead of killing the process; a finished scope gives the key back (commit `5ad55f3`). |

### Pitfalls

> ⚠️ **Watch out.** `lock` and `await` do not mix: a `lock` belongs to a thread, and after `await` you may be on
> another one. The compiler refuses `await` inside `lock`. Earshot keeps its `lock (_gate)` blocks short and
> synchronous, and uses a lock *file* (`details.lock`, `LocalModelTurn`) where an async method must hold a cross-process lock.

> ⚠️ **Watch out.** `async void` methods cannot be awaited and their exceptions crash the process. Earshot uses
> `async void` only for WPF event handlers, where the signature is imposed (for example `AiView.SaveKey_Click`).

> ⚠️ **Watch out.** Blocking on a task (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) on a UI thread can
> deadlock if the task needs that thread to finish. Earshot blocks only where it is safe: `FrontWindow.TryClaim`
> waits for a `TaskCompletionSource` completed by a *separate* thread, created with
> `RunContinuationsAsynchronously`.

## Where it appears in Earshot

| Class | What it does with async/cancellation |
|---|---|
| [`RunCommand`](../03-modules/cli-program-and-commands.md) | Creates the one `cts`, starts five loops with its token, awaits them in order. |
| [`CtrlCCancellation`](../03-modules/cli-program-and-commands.md) | A CTS subclass that Ctrl+C cancels; scopes nest. |
| [`RecordingEngine`](../03-modules/core-pipeline.md) | `PeriodicTimer` loop, `Channel` worker, retry with `Task.Delay(RetryDelay, _time, token)`. |
| [`SessionTranscriber`](../03-modules/core-pipeline.md) | On OCE: back to *Pending*, `Attempts--`, re-throw. |
| [`LiveTranscription`](../03-modules/core-pipeline.md) | Own CTS `_stop`; `StopAsync` cancels then awaits the pass. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Linked CTS with `CancelAfter(30 min)`. |
| [`LlamaServer`](../03-modules/core-details.md) | `HttpClient` calls with the caller's token; a 10-s CTS when waiting for the server to exit. |
| [`DetailsGenerator`](../03-modules/core-details.md) | `await using` the lock file and the server; `Task.Delay(2 s, token)` between tries. |
| [`ConfigReloader`](../03-modules/core-configuration.md) | `PeriodicTimer` every 2 s until cancelled. |
| [`McpServer`](../03-modules/core-output.md) | `ReadLineAsync(token)` loop over stdin. |
| [`UpdateService`](../03-modules/core-updates.md) | Async download with the token; the update loop cancels the whole recorder to restart. |

## 🧪 Try it

Save as `app.cs` in an empty folder and run `dotnet run app.cs`. Press Ctrl+C once while it runs.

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

Watch: the thread id changes between ticks; after 5 s the deadline fires without Ctrl+C; after Ctrl+C the loop
finishes its 500 ms "work" before it stops.

## Going deeper

- 📚 [Asynchronous programming with async and await](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/) — C# guide.
- 📚 [Task-based asynchronous pattern (TAP)](https://learn.microsoft.com/dotnet/standard/asynchronous-programming-patterns/task-based-asynchronous-pattern-tap).
- 📚 [Cancellation in managed threads](https://learn.microsoft.com/dotnet/standard/threading/cancellation-in-managed-threads).
- 📚 [`PeriodicTimer`](https://learn.microsoft.com/dotnet/api/system.threading.periodictimer).
- 📚 [`System.Threading.Channels`](https://learn.microsoft.com/dotnet/core/extensions/channels).
- In this wiki: [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md),
  [Producer-consumer queue](producer-consumer-queue.md), [Process and thread](process-and-thread.md).

## Self-check

1. In the console recorder, on which thread does code after an `await` run? And in the WPF app, when awaited from a
   button handler?
   <details><summary>Answer</summary>Console: any thread-pool thread (there is no synchronization context). WPF: back
   on the UI thread, through the dispatcher's synchronization context.</details>

2. After `timeout.CancelAfter(30 min)` fires in `SessionHook`, is the user's command still running?
   <details><summary>Answer</summary>Yes. Only the *wait* was cancelled. Earshot logs that it is no longer waiting;
   the command keeps running.</details>

3. Why does `RunAsync` catch OCE with `when (cancellationToken.IsCancellationRequested)`?
   <details><summary>Answer</summary>To swallow only the cancellation Earshot asked for. An OCE from elsewhere (say,
   an internal timeout) would then still surface as an error instead of being hidden.</details>

4. Why can a stop take up to a few seconds while Whisper is working?
   <details><summary>Answer</summary>Cancellation is cooperative. Nothing aborts native code from outside; the token
   is only honoured where code checks it. Earshot checks it before each speech chunk (at most 28 s of audio), so at
   worst the chunk in progress finishes first.</details>

5. Why does Earshot use its own `InlineProgress<T>` instead of `Progress<T>`?
   <details><summary>Answer</summary>`Progress<T>` posts each report to the thread pool (in a console app), so reports
   can arrive out of order — a late "transcribing 100%" after "saving". `InlineProgress<T>` calls the handler on
   the reporting thread, in order.</details>

6. What is wrong with `lock (_gate) { await SaveAsync(); }`, and what does Earshot do instead?
   <details><summary>Answer</summary>It does not compile: after `await` the code may resume on another thread, and a
   `lock` must be released by the thread that took it. Earshot keeps locks short and synchronous, and for an async
   cross-process lock it holds a file opened with `FileShare.None`.</details>
