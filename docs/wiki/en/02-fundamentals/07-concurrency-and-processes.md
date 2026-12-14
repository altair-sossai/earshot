# Concurrency and processes

[← .NET publishing](06-dotnet-publishing.md) · [Fundamentals](01-digital-audio.md) · [Home](../README.md) · Next: [WPF and MVVM →](08-wpf-and-mvvm.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Earshot does many things at the same time. It checks the microphone every 2 seconds. It writes two audio files
while sound arrives. It transcribes one meeting while it records the next. It answers `earshot stop` from another
window. It shows a tray icon, listens for a screenshot shortcut and maybe runs a language model in a child process.
All of this happens in one **process**, with many **threads** and **tasks**, while other Earshot processes watch it.

This page teaches the tools .NET gives for that, from zero, and then shows exactly where and why Earshot uses each one.

> 📖 **From scratch:** [Process and thread](../08-concepts/process-and-thread.md),
> [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md),
> [Named kernel objects](../08-concepts/named-kernel-objects.md),
> [Inter-process communication](../08-concepts/inter-process-communication.md) and
> [Producer-consumer queue](../08-concepts/producer-consumer-queue.md).

- [Part 1: the tools](#part-1-the-tools)
- [Part 2: the recorder's threads](#part-2-the-recorders-threads)
- [Part 3: across processes](#part-3-across-processes)
- [Part 4: shutting down](#part-4-shutting-down)
- [What if...?](#what-if)
- [Tests](#tests)
- [Self-check](#self-check)

---

## Part 1: the tools

### Processes and threads

A **process** is a running program. It has its own memory: one process cannot read another's variables. A
**thread** is one path of execution inside a process. All threads of a process share its memory, so they can read
and write the same objects. That sharing is useful and also the source of most bugs in this page.

Windows decides which thread runs on which CPU core, and when. A thread can be stopped in the middle of any line
and resumed later. You never know the order in which two threads run unless you make them agree.

> 💡 **Analogy.** A process is a kitchen; threads are the cooks in it. Cooks share the fridge (memory). Two cooks
> who take the last egg at the same moment is a *race condition*. The analogy stops working at speed: a real
> thread can be interrupted between "look in the fridge" and "take the egg", millions of times a second.

More in [Process and thread](../08-concepts/process-and-thread.md).

### The thread pool

Creating a thread is expensive (about 1 MB of stack and a call into the kernel; *illustrative* figure). So .NET keeps
a **thread pool**: a set of worker threads that it reuses for short jobs. When you write `Task.Run(work)`, `work`
runs on a pool thread. When a timer fires, or an `await` resumes, the code usually continues on a pool thread too.

Earshot creates only a few threads by hand, and each one has a reason (see [Part 2](#part-2-the-recorders-threads)).
Everything else runs on the pool.

### Task and async/await

A `Task` is an object that says "this work will finish later". A `Task<T>` will also give a value. You can wait for
a task, combine tasks, or attach code to run when it ends.

`async` and `await` let you write code that waits without blocking a thread:

```csharp
// RunCommand.cs, PublishStatusAsync (shortened)
while (!engineTask.IsCompleted)
{
    StatusFile.Write(snapshot());
    await Task.WhenAny(engineTask, Task.Delay(1000));
}
```

At `await`, the method returns to its caller. No thread sits waiting for the second to pass. When the delay ends
(or the engine finishes, whichever comes first: that is what `Task.WhenAny` means), the rest of the method runs,
usually on a pool thread.

> ⚠️ **Watch out.** `async` does not mean "on another thread". An `async` method runs on the caller's thread until its
> first `await` of something not finished yet. CPU-heavy work (Whisper, diarization) needs `Task.Run` to leave the
> caller's thread.

#### Inside: what the compiler does

The C# compiler turns an `async` method into a small **state machine**: a class with a field for each local
variable and a number for "where we are". Each `await` becomes "save the state, register a callback on the task,
return". The callback calls the state machine again, which jumps to the saved place. That is why locals survive
across `await`, and why a `lock` cannot contain an `await` (the code after the `await` may run on another thread,
and a `lock` belongs to one thread).

### Timers

| Timer | How it fires | Where in Earshot |
|---|---|---|
| `PeriodicTimer` | You `await timer.WaitForNextTickAsync(token)` in a loop; one tick at a time, never overlapping. | The engine's loop (`RecordingEngine.MicActivityLoopAsync`, every `Trigger.PollSeconds`, 2 s), continuous mode (1 s), `ConfigReloader.RunAsync` (2 s). |
| `Task.Delay` | A task that completes after a time. | Status every 1 s, retention every hour, retry after `RetryDelay` (30 s), update checks. |
| `System.Threading.Timer` | Calls a method on a pool thread at each period; calls *can* overlap. | `DualTrackRecorder`'s pad timer (every 2 s, pads the system track to the clock). |
| `DispatcherTimer` | Fires on the WPF UI thread. | The app's `StatusMonitor` (every 600 ms). |

`PeriodicTimer` is the main choice for loops because a slow tick never overlaps the next one: if a tick takes 5 s,
the timer just reports one tick right away and goes on. `RecordingEngine` builds it with a `TimeProvider`, so tests
can move time forward without waiting (see [Tests](#tests)):

```csharp
// RecordingEngine.cs, MicActivityLoopAsync
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
do
{
    // ... one tick: check the microphone, start/end sessions, sample the title, live transcription
}
while (await timer.WaitForNextTickAsync(cancellationToken));
```

The `do ... while` runs the first tick immediately, then waits for the next.

### Cancellation

.NET stops work by **asking**, not by force. A `CancellationTokenSource` (CTS) is the side that asks; its `Token` is
passed to the work. The work checks the token, or passes it to methods that check it. When cancelled, those methods
throw `OperationCanceledException`.

```mermaid
flowchart LR
    CTS["CancellationTokenSource (cts)"] -- ".Token" --> T1["engine.RunAsync(token)"]
    CTS -- ".Token" --> T2["ReloadLoop(token)"]
    CTS -- ".Token" --> T3["RetentionLoop(token)"]
    X["Ctrl+C / stop event / tray Exit / update"] -- "cts.Cancel()" --> CTS
```

Four patterns appear in Earshot:

1. **One source, many listeners.** `RunEngineAsync` makes one `cts` and passes `cts.Token` to the engine, the
   configuration reloader, the update loop and the retention loop. One `Cancel()` stops them all.
2. **Linked source with a deadline.** `SessionHook` waits for a user command for 30 minutes at most:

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

   The linked source is cancelled when the outer token is cancelled **or** when its own deadline passes.
3. **Exception filters.** `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)`
   swallows the exception only when *we* asked to stop. A cancellation from somewhere else still surfaces as an
   error.
4. **`CancellationToken.None` on purpose.** Some work must *not* stop when asked. The worker reads the queue with
   `ReadAllAsync(CancellationToken.None)`, so it drains the queue even while stopping (see
   [the worker](#the-queue-and-its-worker)).

> ⚠️ **Watch out.** Cancellation is cooperative. Nothing aborts native code (whisper.cpp, sherpa-onnx) from the
> outside. Earshot checks the token before each Whisper chunk and each diarization window (and passes it to
> Whisper.net), so at worst a stop waits for the piece in progress to finish. A diarization window, once started,
> always runs to its end.

More in [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md).

### Sharing data between threads

When two threads touch the same object and at least one writes, you need a rule. These are the tools, from the
simplest:

| Tool | What it guarantees | Where in Earshot |
|---|---|---|
| `lock (obj) { ... }` with `System.Threading.Lock` | One thread at a time inside the block. Others wait. | `RecordingEngine._gate`, `DualTrackRecorder._gate` and each capture's `_sync`, `Log.Gate`, `CtrlCCancellation.Gate`. |
| `volatile` field | Every read sees the latest write (no cached copy). No atomic read-modify-write. | `_stopping` in each capture of `DualTrackRecorder`. |
| `ConcurrentQueue<T>`, `ConcurrentDictionary<K,V>` | Collections safe to use from many threads without a lock. | The last 8 log entries for the status (`RunCommand._events`); the diarization gates. |
| `SemaphoreSlim(1, 1)` | Like a lock, but not tied to a thread, and it has `WaitAsync`. | One diarization of a track at a time (`SpeakerDiarizer.Gates`). |
| `ManualResetEventSlim` | A flag threads can wait on until someone sets it. | `StaMessageLoop._ready`, `FrontWindow`'s stop signal, `stopped` in `RunEngineAsync`. |
| `TaskCompletionSource<T>` | A task you complete by hand, from any thread. | `FrontWindow.TryClaim` waits for its holder thread to say "claimed" or "not claimed". |
| `Channel<T>` | An async queue: writers add, a reader awaits the next item. | The transcription queue (`RecordingEngine._queue`). |
| Reference swap | Replace a whole object at once; readers see either the old or the new one, never half. | `LiveConfig.Apply` swaps whole option sections. |

`System.Threading.Lock` is the dedicated lock type added in .NET 9. `lock (_gate)` on it works like the classic
`lock (object)`, but the compiler uses the faster `Lock.EnterScope()` API. Earshot uses it everywhere instead of
locking on a plain `object`.

#### Inside: why a lock is needed for "just reading"

`RecordingEngine.Status` builds a snapshot from `_current`, `_recorder`, `_transcribingSession`, `_phase` and
others. The worker thread changes `_transcribingSession` and `_phase` while the status thread reads them. Without
the lock, the status could show the phase of one meeting with the id of another. The rule in the engine is simple:
**every field that more than one thread touches is read and written under `_gate`**, and the lock is held only for a
few lines, never around slow work (transcription, disk I/O of audio).

### Across processes

Locks and tasks live inside one process. To coordinate *processes*, you need objects that the Windows kernel keeps
and that any process can find by **name**:

| Kernel object | What it does | Earshot's use |
|---|---|---|
| Named **mutex** | A lock with a name. Windows frees it if its owner dies (the next owner gets an "abandoned" notice). | `Local\Earshot.Run`: "a recorder is running". `Local\Earshot.Dashboard`: "an Earshot window is open". `Local\Earshot.Tasks`: one writer of a task file at a time (recorder and app). |
| Named **event** | A signal with a name. `Set()` in one process wakes a waiter in another. | `Local\Earshot.Stop`, `.Retry`, `.Pause`, `.Skip`; `Local\Earshot.Dashboard.Show`, `.Close`. |
| **File** opened with `FileShare.None` | No one else can open it while you hold it; Windows closes it when the process dies. | `details.lock`: one local language model at a time on the machine (meeting details, task detection's final reading). |
| **Job object** | A group of processes; with "kill on job close" they die when the job's last handle closes. | `ChildProcessJob`: `llama-server.exe` dies with Earshot. |

More in [Named kernel objects](../08-concepts/named-kernel-objects.md), [Job objects](../08-concepts/job-objects.md)
and [Inter-process communication](../08-concepts/inter-process-communication.md).

---

## Part 2: the recorder's threads

The recorder is the process started by `earshot run --background` (see
[Architecture › Process model](../01-overview/02-architecture.md#process-model)). Here is everything that runs in it at
the same time during a meeting:

```mermaid
flowchart TB
    subgraph REC["earshot.exe (recorder)"]
        MAIN["Main thread: awaits engineTask, then exits"]
        subgraph POOL["Thread pool"]
            LOOP["Engine loop: PeriodicTimer 2 s"]
            WORKER["Worker: transcribes the queue"]
            LIVE["Live pass: Task.Run"]
            TASKS["Task check: Task.Run (task detection)"]
            STATUS["Status writer: every 1 s"]
            RELOAD["Config reloader: every 2 s"]
            UPD["Update loop / retention loop"]
            WAITS["Waits on named events"]
        end
        TRAY["STA thread 'Earshot tray'"]
        SHOT["STA thread 'Earshot screenshots'"]
        KEY["STA thread 'Earshot task' (Shift+Win+K)"]
        CAP["WASAPI capture threads (mic, loopback)"]
        NATIVE["Native threads: whisper.cpp, sherpa-onnx"]
    end
```

| Thread | Created by | What it does |
|---|---|---|
| Main thread | Windows | Runs `Program.cs`, then `RunEngineAsync`, which starts the tasks and awaits them. |
| Pool: engine loop | `engine.RunAsync(cts.Token)` | One tick every `Trigger.PollSeconds`; never overlaps itself. |
| Pool: worker | `Task.Run(() => WorkerLoopAsync(...))` | Takes meetings from the queue one at a time. |
| Pool: live pass | `LiveTranscription.TryStartPass` → `Task.Run(() => PassAsync(...))` | Transcribes the meeting being recorded every 2 min (every 15 s with task detection on). |
| Pool: task check | `TaskDetector.OnLivePass` → `Task.Run(() => DetectLiveAsync(meeting))` | Only with task detection on: asks the language model about the lines just transcribed, one check at a time per meeting. |
| Pool: status, reload, update, retention | `RunEngineAsync` | Loops that `await` timers. |
| Pool: event waits | `ThreadPool.RegisterWaitForSingleObject` | Calls `cts.Cancel()`, `engine.RetryFailed()`, `engine.ApplySavedPause()` or `engine.DiscardCurrent()` when another process sets an event. |
| "Earshot tray" (STA) | `TrayIcon` through `StaMessageLoop` | Windows Forms message loop for the icon, its menu and balloons. |
| "Earshot screenshots" (STA) | `ScreenshotHotkey` through `StaMessageLoop` | Message loop that receives the global hotkey message. |
| "Earshot task" (STA) | `GlobalHotkey` through `StaMessageLoop`, only while task detection is on | Receives the "there is a task here" shortcut (`TaskDetection.Hotkey`) and calls `TaskDetector.MarkHere`. |
| WASAPI capture threads | NAudio's `WasapiCapture` / `WasapiLoopbackCapture` | Deliver audio buffers (`DataAvailable`) every 100 ms. |
| Native inference threads | whisper.cpp, sherpa-onnx | Compute on the CPU or GPU; their number comes from settings and `SherpaThreads.For`. |

### The engine's shared state and `_gate`

`RecordingEngine` holds the state of the whole recorder: the current session, the recorder, the live
transcription, the waiting list, the failed list, the last error, the transcription phase. Four kinds of threads
touch it: the loop, the worker, the status writer (through `Status`), and the event callbacks
(`DiscardCurrent`, `RetryFailed`, `Pause`). All of them take `_gate`:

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

The lock is short. Slow work happens outside it: `TranscribeWhileRecording` decides under the lock whether a live
pass should start, but the pass itself runs in `Task.Run`.

### The queue and its worker

The queue is a classic **producer-consumer** (see
[Producer-consumer queue](../08-concepts/producer-consumer-queue.md)). The engine loop produces (a meeting ends →
`Enqueue`); one worker consumes.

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

Why a `_waiting` list beside the channel? A `Channel` cannot be listed. The status needs to show which meetings
wait, and `IsBusy` needs to know if any do. So the engine keeps its own list, under `_gate`, in step with the channel.
`TryWrite` only fails after the writer was completed (Earshot is stopping); then the meeting stays *Pending* on disk
and the next start picks it up.

The consumer:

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

Line by line:

- `ReadAllAsync(CancellationToken.None)`: the loop ends only when the channel is **completed** and empty, not when
  the token is cancelled. This is how stopping drains the queue cleanly.
- `_waiting.Remove`: the meeting is no longer "waiting" — it is being handled (or skipped).
- `if (cancellationToken.IsCancellationRequested) continue;`: while stopping, the remaining meetings are not
  transcribed. Their `session.json` already says *Pending*, so nothing is lost.
- One meeting at a time, then its details: two Whisper models (or a Whisper model and a language model) would not
  fit on most GPUs together.

> ⚠️ **Watch out.** The comment above `Task.Run(() => WorkerLoopAsync(cancellationToken), ...)` in `RunAsync` says
> the worker "gets its own token that is cancelled only after recording is finalized". In the code the worker gets
> the **same** token as the loop. What really keeps it alive while stopping is `ReadAllAsync(CancellationToken.None)`
> and the channel completion order. Trust the code, not that comment.

### Retry later: fire-and-forget with a token

When a transcription fails with attempts left, the engine waits 30 s and queues the meeting again:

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

It is started as `_ = RetryLaterAsync(session, cancellationToken);`. The `_ =` discards the task on purpose
("fire and forget"). That is safe here because the method catches its own exceptions. A fire-and-forget task that
throws would lose the exception silently.

### Live transcription: one pass at a time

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

The field `_pass` remembers the running task. `!_pass.IsCompleted` means "a pass is still running: do not start a
second one". It starts as `Task.CompletedTask`, so the first call goes through. This check runs under the engine's
`_gate` (from `TranscribeWhileRecording`), so two ticks cannot both see "completed" and start two passes.

Stopping it:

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

Cancel, **then wait** for the task to notice, **then** free the model. Freeing a Whisper model while a pass still
uses it would crash in native code. The diarization of a window cannot be cancelled (it is one native call); its
model is freed later, in a `ContinueWith` on `_diarizing`.

Why `StopLive` before each queued transcription? `TranscribeQueuedAsync` calls `await StopLive()` first: "one model
at a time". The live pass resumes at a later tick, when the queue is empty.

### Task detection: beside the engine, never awaited

With task detection on, the engine has a *companion* (`RecordingEngine.Companion`, a `TaskDetector`; see
[Core: pipeline](../03-modules/core-pipeline.md#the-companion-companion-meetingcompanioncs) and
[Core: task detection](../03-modules/core-task-detection.md)). Three rules keep it from slowing or breaking the
recording:

- **The engine never waits for it.** At the end of a pass, `LiveTranscription` calls it on the pass's thread, and
  `OnLivePass` only starts a task and returns. After a transcript, the worker starts
  `_ = TellTranscribedAsync(...)` and goes on with the queue (the same fire-and-forget pattern as `RetryLaterAsync`:
  the method catches its own exceptions).
- **Whatever it throws is only logged**: `CompanionPace` falls back to the engine's own pace, `TellRecordingEnded`,
  `LiveTranscription.Notify` and `TellTranscribedAsync` catch and log.
- **One check at a time per meeting.** The detector keeps, per meeting, the running check (`Running`) and a
  `Pending` flag, under its own `_gate` (a `Lock`):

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

`DetectLiveAsync` loops while `Pending` was set during its check, each time on `meeting.Latest`: passes that end
during a slow answer are not queued one by one, only the newest transcript is read. The end of the meeting is
chained after `Running` too: `OnRecordingEnded` stops the model with `Running.ContinueWith(...)`, and
`OnTranscribedAsync` awaits `Running` before the final reading, so two checks of one meeting never overlap. With
the local model, the final reading then waits for the machine's turn too
([below](#one-language-model-at-a-time-a-lock-file)).

#### Inside: CPU budget while recording

Live diarization runs beside a call. `SherpaThreads.For(background: true)` gives it a quarter of the processors
(4 at most) instead of half (8 at most), "so the call keeps its CPU":

```csharp
// SherpaThreads.cs
public static int For(bool background) => background
    ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
```

### The diarizer's per-file gates

The live pass and the final transcription may both diarize the same `others.wav`, and they share a cache file
(`others.wav.diarization.json`). Two writers of one cache would corrupt it. So each track path gets a
`SemaphoreSlim`:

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

- `ConcurrentDictionary.GetOrAdd` gives the same semaphore to everyone asking for the same full path.
- `SemaphoreSlim(1, 1)` = one holder at a time.
- `Wait` (not `WaitAsync`): this code is synchronous CPU work on a pool thread, so blocking is acceptable.
- `try/finally` releases the gate even if diarization throws.
- The gate is taken **per window** (10 min of audio), not for the whole track, so the final diarization can slip in
  between two live windows.

Why not `lock`? A `lock` would also work for synchronous code. `SemaphoreSlim.Wait(token)` adds what a lock lacks:
waiting can be cancelled.

### Inside the audio capture

NAudio raises `DataAvailable` and `RecordingStopped` on **its own capture thread**. `DualTrackRecorder` must not do
slow work there, and must not dispose the capture there (disposing waits for that very thread: a deadlock). The code
says so:

```csharp
// DualTrackRecorder.cs, CaptureTrack
// Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));
```

`HandleStopped` takes the track's `_sync` lock, checks `_stopping` and that `sender` is still the current capture
(a device switch may already have replaced it), then disposes and schedules a restart 1 s later, again with
`Task.Run`. A `RestartBudget` allows 20 restarts in a row; a minute of stable capture resets it.

`_stopping` is `volatile` so that a capture thread sees `Stop()` at once, even outside the lock. A device switch
(`SwitchMicrophone`, `SwitchOutput`) also uses `Task.Run(() => mic.SwitchTo(id))` (or `system.SwitchTo`), because it
is called under the recorder's `_gate` by the engine loop, and switching takes time.

### Live configuration: a reference swap

The configuration can change while the recorder runs (`earshot config set`, the app, a hand edit).
`ConfigReloader.RunAsync` checks the file every 2 s on a pool thread, while other threads read the options. There is
no lock on the options. Instead, `LiveConfig.Apply` replaces **whole sections**:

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

Writing a reference in .NET is atomic: a reader gets the old `TriggerOptions` object or the new one, never a mix.
Code that needs several values from one section to agree reads the section **once** into a local, then uses the
local. The engine loop does that and notices a reload by identity:

```csharp
// RecordingEngine.cs, MicActivityLoopAsync
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
}
```

Settings that loops are *built on* (the polling interval, the mode, `Screenshots.*`, `Updates.*`...) are
restart-only: changing them live would mean rebuilding the timer or the thread. See
[Configuration](../03-modules/core-configuration.md).

### STA threads for the tray and the hotkey

Windows Forms (the tray icon) and window messages (the global hotkey) need a thread in a **single-threaded
apartment** (STA) that runs a **message loop**. Console programs start in MTA, and the main thread is busy awaiting
the engine. So `StaMessageLoop` makes a dedicated thread:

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

- `IsBackground = true`: the thread does not keep the process alive when the main thread ends.
- `SetApartmentState(ApartmentState.STA)` must be called **before** `Start`.
- `_ready` (`ManualResetEventSlim`) makes `Start` wait until the loop really runs (10 s at most), so the caller can
  use `Invoker` right after.
- `Dispose` asks the loop to exit **on its own thread** (`invoker.Invoke(context.ExitThread)`) and joins the thread
  for 3 s at most.

The tray and the screenshot hotkey each have their own `StaMessageLoop`: two threads, one class. (The message of
commit `6bd4874` says they "share one message loop thread"; the code has two instances.) More in
[Message loop and STA](../08-concepts/message-loop-and-sta.md) and
[CLI: background and tray](../03-modules/cli-background-and-tray.md).

---

## Part 3: across processes

### One recorder: a mutex as a presence token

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

Earshot does not use this mutex to *wait*. It uses its **existence**:

- The recorder creates `Local\Earshot.Run` (`LockName`). If `createdNew` is false, someone else already has it:
  exit with code 1.
- Any other process asks "does it exist?" with `TryOpenExisting`. The name exists while at least one handle is open,
  and Windows closes the recorder's handle when it exits, even if it crashes.

`Release` calls `ReleaseMutex()` inside `try/catch (ApplicationException)`. A mutex belongs to the **thread** that
took it. `TryAcquire` runs before an `await`, and `Release` runs in `Program.cs`'s `finally`, after many `await`s, on
whatever thread resumed. `ReleaseMutex` from another thread throws `ApplicationException`; the code ignores it
because the following `Dispose` closes the handle, and that alone makes the name disappear.

> ⚠️ **Watch out.** Because the name exists while *any* handle is open, a process that is just *probing*
> (`IsRunningElsewhere` opens a handle for an instant) also keeps it alive for that instant. A recorder starting at
> exactly that moment gets `createdNew = false`. This is very rare; it is listed as a point of attention.

### Signals: named auto-reset events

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

- The **recorder** creates each event and registers a wait on the thread pool. `RegisterWaitForSingleObject` does
  not block a thread per event: the pool groups waits and calls `callback` on a pool thread when the event is set.
- **Auto-reset**: one `Set()` wakes one wait, then the event turns off by itself. Ready for the next signal.
- `executeOnlyOnce: true` for Stop (stopping twice makes no sense), `false` for Retry, Pause and Skip.
- A **controller** (`earshot stop`, the app's `EngineClient`, `earshot retry`...) opens the event by name and sets it.
  `TryOpenExisting` returning false means no recorder is listening.

An event carries no data. When the recorder needs data (pause until *when*?), the controller first writes it to a
file (`pause.json`), then sets the event to say "reread it". The status goes the other way, through `status.json`,
written atomically every second. See [Inter-process communication](../08-concepts/inter-process-communication.md).

```mermaid
sequenceDiagram
    participant C as "earshot stop"
    participant K as "Windows kernel"
    participant R as "Recorder (pool thread)"
    C->>K: TryOpenExisting("Local\Earshot.Stop")
    C->>K: Set()
    K-->>R: wait satisfied
    R->>R: Log "Stop requested." then cts.Cancel()
    loop every 250 ms, up to 15 s
        C->>K: TryOpenExisting("Local\Earshot.Run")?
    end
    Note over R: shutdown sequence (Part 4)
    R->>K: handle closed, name gone
    C->>C: "Earshot stopped."
```

`StopCommand` polls `IsRunningElsewhere()` every 250 ms for 15 s at most, then reports.

### One window: a mutex that needs real ownership

`FrontWindow` (the app or the terminal dashboard: only one may be open) uses a mutex differently. Here it must
**wait** for a closing window to hand over, so it needs real ownership. And ownership belongs to a thread, while UI
code hops threads. The fix: a dedicated thread holds the mutex for the window's whole life.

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

- `AbandonedMutexException` is not a failure here: the previous owner died without releasing, and Windows gives the
  mutex to us **with** this exception.
- `TaskCompletionSource<bool> claimed` lets `TryClaim` (on the UI thread) wait for the answer of the holder thread.
  It is created with `RunContinuationsAsynchronously`, so code waiting on it does not run inline on the holder thread.
- `WaitHandle.WaitAny` sleeps until one of several handles is set, and returns its index. Index 0 is the local
  `stop` event (the window is closing): the loop ends and the same thread releases the mutex.

More in [Named kernel objects](../08-concepts/named-kernel-objects.md).

### One language model at a time: a lock file

`DetailsGenerator` may run in the recorder (after a meeting) and in `earshot details run` or the app at the same
time, and task detection reads the end of a meeting while its details are written. Two language models at once would
not fit in memory. A named mutex would work, but ownership by thread clashes with `async` code. A file does not care
about threads:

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

`FileShare.None` makes every other open fail while we hold it. `DeleteOnClose` removes the file when we close it, or
when Windows closes it because the process died. The caller only gets an `IAsyncDisposable` (the `FileStream`) and
holds it with `await using var turn = await LocalModelTurn.TakeAsync(cancellationToken);` (`DetailsGenerator.DescribeAllAsync`).

Task detection's local model takes it **only for the final reading**: `TaskDetector.OnTranscribedAsync`, when
`TaskModels.IsLocal(options)`, takes the turn before `DetectFinalAsync` and gives it back in `finally`, after the model
is stopped. In the recorder that reading runs beside the queue (`_ = TellTranscribedAsync(...)`) while the worker
writes the same meeting's details; the sharing rule applies to every handle, so the two wait for each other inside
one process too. The live checks during the meeting never take it: holding the turn for a whole meeting would make
the previous meeting's details wait, and the transcription queue behind them
([Language models](05-language-models-local-and-api.md#the-lifecycle-earshot-gives-llama-server)).

### Task files: a named mutex shared by the recorder and the app

A meeting's task file (`tasks.json` in the recording folder, then `<transcript>.tasks.json`) has two writers in two
processes: the recorder adds tasks and moves the file next to the transcript; the app marks a task sent, dismissed,
or pauses detection for the meeting. Each one reads the file, changes it and writes it whole; two at once would
lose one change. So every write goes through `TaskStore.Locked`:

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

- Here a named mutex is the right tool, unlike `details.lock`: the code inside is **synchronous** (read, change,
  `SafeFile.WriteAllTextAtomic`), so the same thread takes and releases it.
- It waits at most 30 s, and **never writes without it**: an `IOException` instead, which the callers handle
  (the detector logs it and keeps the change in memory).
- `AbandonedMutexException` means the owner died holding it; the file is whole anyway, because it is written aside
  and then moved in place ([Atomic file writes](../08-concepts/atomic-file-writes.md)).
- `TaskStore.Update`, `UpdateMeeting` (the app, when the file may have just moved: it finds it by `SessionId`) and
  `Move` (the recorder, when the meeting is transcribed: it reads the file **on disk** under the lock, so a task the
  app marked sent a moment before stays sent) all use it.
- The name comes from `EarshotPaths.KernelObjectName`, so a test copy (`EARSHOT_HOME`) has its own.

### Child processes

| Child | Started by | Tied to Earshot? | How it ends |
|---|---|---|---|
| The recorder | `BackgroundMode.Start` (launcher, app, tray, update) | No: it is meant to outlive its starter. | `earshot stop`, tray Exit, logoff. |
| `llama-server.exe` | `LlamaServer` for a batch of meeting details | Yes: `ChildProcessJob.Add(process)`. | `DisposeAsync` kills it (`Kill(entireProcessTree: true)`), or Windows kills it when Earshot dies. |
| `cmd.exe /d /s /c <hook>` | `SessionHook.RunAsync` | No. | It ends on its own; Earshot stops waiting after 30 min. |
| The new version | `UpdateService.Restart` | No. | It waits for the old process (`--after-update <pid>`). |

The recorder is started without a window:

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

#### Inside: the job object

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

`Create` calls `CreateJobObjectW`, then `SetInformationJobObject` with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`
(`0x2000`). The job handle is **never closed** on purpose (`// never closed: Windows closes it when Earshot exits,
which kills the children`). When Earshot exits for any reason — even a crash or Task Manager's "End task" — Windows
closes its handles, the job's last handle goes away, and `llama-server.exe` is killed. Without it, a crash would
leave a process holding gigabytes of memory and the GPU. `Lazy<T>` makes creation thread-safe and happen once.
See [Job objects](../08-concepts/job-objects.md) and [P/Invoke](../08-concepts/p-invoke.md).

---

## Part 4: shutting down

Every way of stopping the recorder ends in the same call: `cts.Cancel()`.

| Trigger | Code | Thread |
|---|---|---|
| Ctrl+C (foreground) | `CtrlCCancellation` via `Ui.CancelOnCtrlC` | Console control thread |
| `earshot stop`, the app's Stop | `EngineControl.ListenForStop(() => cts.Cancel())` | Pool thread (registered wait) |
| Tray menu Exit | `new TrayActions(() => cts.Cancel(), ...)` | "Earshot tray" STA thread |
| Console window closed | `ConsoleWindow.OnClose(...)` | Console control thread |
| An update is ready | `UpdateLoopAsync`: `RestartRequest.Pending = ...; await cts.CancelAsync();` | Pool thread |

Then the shutdown runs in a fixed order:

```mermaid
sequenceDiagram
    participant S as "Stop trigger"
    participant L as "Engine loop"
    participant W as "Worker"
    participant H as "RunEngineAsync"
    participant P as "Program.cs"
    S->>L: cts.Cancel()
    L->>L: WaitForNextTickAsync throws OCE
    L->>L: finally: EndSession(discardIfShort: false)
    Note over L: the meeting being recorded is closed and queued as Pending
    L->>L: _queue.Writer.TryComplete(), state Stopped
    W->>W: running transcription throws OCE, session back to Pending (Attempts--)
    W->>W: skip the rest of the queue, channel completed, loop ends
    L->>L: await worker, then await StopLive()
    L-->>H: engineTask done
    H->>H: await update, retention, status, reload tasks
    H->>H: finally: StatusFile.Delete(), stopped.Set()
    H-->>P: exit code
    P->>P: finally: EngineControl.Release()
    P->>P: RestartRequest.Pending? install and restart
```

Step by step, in `RecordingEngine.RunAsync`:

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

1. `EndSession(discardIfShort: false)` stops the recorder, finalizes both WAV files and saves the session as
   *Pending*. `discardIfShort: false`: a meeting cut by a shutdown is kept even if short; it will be transcribed at
   the next start.
2. `TryComplete()` tells the channel "no more items". The worker's `await foreach` ends when the channel is empty.
3. The worker's current transcription sees the cancelled token at its next check and throws. `SessionTranscriber`
   catches it, sets the session back to *Pending* and gives back the attempt:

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

   `Attempts--` matters: a shutdown is not a failure, so it must not count towards the crash-loop guard (3 attempts).
4. `StopLive()` cancels the live pass and waits until its model is freed.
5. Back in `RunEngineAsync`, the other loops end (they all got `cts.Token`), the `finally` deletes `status.json` (so
   readers see "not running" at once, not after 5 s) and sets `stopped`.
6. `Program.cs`'s `finally` calls `EngineControl.Release()`. The name `Local\Earshot.Run` disappears. Only then, if an
   update asked for it, the new exe is installed and started.

### The console close handler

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

Windows calls the handler on a thread of its own when the console window is closed. When the handler returns, the
process is terminated. So the handler cancels, then **blocks** up to 4 s on `stopped` while the main flow
finalizes the files. `RunEngineAsync` sets `stopped` in its `finally`.

The delegate given to `SetConsoleCtrlHandler` is stored in a static field (`_closeHandler`). Native code holds only a
raw function pointer; without a managed reference the garbage collector could free the delegate, and Windows would
later call freed memory. See [P/Invoke](../08-concepts/p-invoke.md) and
[Console and terminal](../08-concepts/console-and-terminal.md).

> ⚠️ **Watch out.** Microsoft's documentation says that a process that loads `user32.dll` (any process with a window,
> such as the tray icon's Windows Forms) does not receive `CTRL_LOGOFF_EVENT` and `CTRL_SHUTDOWN_EVENT` through this
> handler. In tray mode, a logoff therefore probably ends the recorder without this path; the WAV files are then
> repaired at the next start ([crash recovery](../01-overview/03-life-of-a-meeting.md#crash-recovery)). Not verified by
> running it.

### Inside: Ctrl+C with nested scopes

The default Ctrl+C kills a console program. `CtrlCCancellation` turns it into a cancellation. It is a
`CancellationTokenSource` subclass with a static list of open scopes:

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

- The `CancelKeyPress` handler is added **once** (`_hooked`), not once per scope.
- `e.Cancel = true` keeps the process alive. It is set only when a scope was actually cancelled. With no scope left,
  Ctrl+C ends the process as usual.
- `Dispose` removes the scope from `Open`, so a finished scope "gives the key back". Commit `5ad55f3` explains why:
  in `earshot record`, the recording's scope used to swallow the Ctrl+C meant for the transcription that follows.
- The list is copied under the lock, and cancelled outside it. Cancelling runs callbacks; running unknown code while
  holding a lock invites deadlocks.

---

## What if...?

| Situation | What happens |
|---|---|
| Two `earshot run --background` start at once | Only one gets `createdNew = true`; the other exits with code 1. |
| The recorder crashes | Windows closes its handles: `Local\Earshot.Run` disappears, `details.lock` is deleted, `llama-server.exe` is killed by the job. `status.json` stays but becomes stale after 5 s. Sessions are resumed at the next start. |
| A stop arrives during a Whisper chunk | At the latest, the token check before the next chunk throws; the session goes back to *Pending*. |
| A stop arrives while a window is being diarized live | `StopAsync` cancels and waits for the pass; the diarization of that window finishes on its own and its model is freed in a continuation. |
| `earshot stop` waits 15 s and the recorder is still finishing | It prints "Earshot is still finishing; it will stop in a moment." and exits 1. |
| `status.json` is being replaced while the app reads it | Writes are atomic (temp file + move); readers open with `FileShare.ReadWrite \| FileShare.Delete`; a failed write is retried next second. |
| Two Earshot processes write the log at the same moment | `Log.Gate` only protects threads of one process. An `IOException` from the other process is swallowed: that line is lost. |
| The hook command never ends | `SessionHook` stops waiting after 30 min; the command keeps running (it is not in the job). |
| A configuration reload happens mid-tick | The tick keeps the section objects it already read; the next tick sees the new ones. |
| A live pass ends while a task check is still waiting for the model | `Pending` is set; when the check ends, the next one reads the newest transcript. Passes are never queued. |
| The app marks a task sent while the recorder moves the file next to the transcript | Both take `Local\Earshot.Tasks`; `Move` reads the file on disk under the lock, so the task stays sent. |
| The other process holds the task lock for more than 30 s | `IOException` ("The task files are busy"); nothing is written without the lock. |
| The task detector throws | Logged; the recording and the transcription go on. |

## Tests

| Test class | What it proves |
|---|---|
| `CtrlCCancellationTests` | `A_scope_that_is_done_gives_the_key_to_the_next_one`, `The_first_press_cancels_and_a_second_one_ends_the_process`, `The_outer_token_cancels_it_too`. |
| `StaMessageLoopTests` | `Runs_the_body_on_a_thread_of_its_own_until_disposed`, `A_body_that_gives_up_releases_start_at_once`, plus the tray icon and the screenshot shortcut on their loops. |
| `RecordingEngineLifecycleTests` | The engine end to end with fakes and a fake clock; among others `Stopping_mid_recording_keeps_the_session_pending_for_next_start` and `Continuous_mode_records_without_the_mic_trigger_and_does_not_block_updates`. |
| `EngineHarness` (`tests/Earshot.Tests/Support`) | Not a test: the helper that builds a `RecordingEngine` with fakes for the engine tests. |
| `FrontWindowTests` (app tests) | `OpeningAgainBringsTheOpenWindowForward`, `TheAppCanAskTheDashboardToGiveWay`, `WithoutAnOpenWindowNothingIsSignaled`. |
| `StatusFileTests` | The snapshot round-trips through the file; a missing or corrupt file reads as null; `Delete` tolerates absence; the background process starts hidden and marked. |
| `KernelObjectNameTests` (in `ConfigurationTests.cs`) | `Installed_copy_keeps_the_historical_names` (`Local\Earshot.Run`), `Each_data_folder_gets_its_own_names`. |
| `RecordingEngineCompanionTests` | `A_failing_companion_never_stops_the_recording_or_the_transcript`: a companion that throws everywhere, and the transcript is still written. |
| `TaskDetectorTests` | `A_task_sent_while_the_meeting_is_transcribed_stays_sent_and_is_found_once_its_file_moved`: a change made while the meeting is transcribed survives `Move`, and `UpdateMeeting` finds the moved file. |

See [Tests](../04-tests/01-tests.md) for how the fakes work.

## Self-check

1. Why does the worker read the queue with `ReadAllAsync(CancellationToken.None)` instead of the engine's token?
   <details><summary>Answer</summary>So that it ends only when the channel is completed and empty. When stopping, it
   still takes every queued item, removes it from `_waiting`, and skips it (it stays *Pending* on disk). With the
   engine's token, the loop would throw at once and leave `_waiting` out of step.</details>

2. `EngineControl.Release` catches `ApplicationException` from `ReleaseMutex`. When does that happen, and why is it
   harmless?
   <details><summary>Answer</summary>When `Release` runs on a different thread than `TryAcquire` (after `await`s, the
   code resumes on any pool thread). A mutex is owned by a thread. It is harmless because Earshot uses the mutex as
   a presence token: closing the handle (`Dispose`) is what makes the name disappear.</details>

3. Why does `FrontWindow` create a dedicated thread, when `EngineControl` does not?
   <details><summary>Answer</summary>`FrontWindow` must *wait* for the mutex (a closing window hands over) and hold
   real ownership, and ownership is per thread. UI code hops threads, so one thread takes the mutex, waits for
   Show/Close/stop signals with `WaitHandle.WaitAny` and releases it. `EngineControl` only checks whether the name
   exists.</details>

4. What does `Attempts--` in `SessionTranscriber`'s `OperationCanceledException` handler protect against?
   <details><summary>Answer</summary>A shutdown during transcription is not a failure. Without giving the attempt
   back, three restarts during one transcription would mark the meeting *Failed* by the crash-loop guard.</details>

5. Why is `OnStopped` in `DualTrackRecorder` only a `Task.Run(...)`?
   <details><summary>Answer</summary>NAudio raises it on the capture's own thread. Handling it means disposing that
   capture, and disposing waits for that same thread: a deadlock. So the work moves to a pool thread.</details>

6. How does `LiveConfig` let threads read options without a lock?
   <details><summary>Answer</summary>It never changes a section in place; it replaces the whole section object.
   Reference writes are atomic, so a reader sees the old or the new section. Readers that need consistent values
   read the section once into a local.</details>

7. Why is the job handle in `ChildProcessJob` never closed?
   <details><summary>Answer</summary>Closing the last handle of a job with kill-on-close kills its processes. Earshot
   wants that exactly when it exits, including crashes, so it lets Windows close the handle at process exit.</details>

8. Why does the console close handler block for up to 4 s?
   <details><summary>Answer</summary>Windows ends the process when the handler returns. Blocking on `stopped` gives
   the engine time to finalize the WAV files and save the session before that.</details>

9. Why can `TaskStore` use a named mutex, when `LocalModelTurn` chose a lock file for the same kind of job?
   <details><summary>Answer</summary>A mutex is owned by a thread. `LocalModelTurn.TakeAsync`'s holder `await`s while it holds
   the turn, so it may resume on another thread. `TaskStore.Locked` runs synchronous code only (read, change, write),
   so the thread that waited for the mutex is the one that releases it.</details>
