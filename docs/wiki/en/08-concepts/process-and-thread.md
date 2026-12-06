# Process and thread

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a *process* is a running program with its own memory, and a *thread* is one path of
> execution inside it; a process has one or more threads, which share its memory.

## The problem it solves

A computer runs many programs at once, and one program often needs to do several things at once. Earshot must
capture audio continuously, check the microphone every 2 seconds, transcribe a finished meeting, and answer a click
on its tray icon — all without one of these freezing the others.

Two needs follow:

- **Isolation between programs.** A crash or a bug in one program must not corrupt another. That is the *process*.
- **Parallel work inside one program.** Several activities must progress at the same time and share data. That is
  the *thread*.

## Analogy

> 💡 **Analogy.** A process is a workshop with its own tools, materials and locked door. Threads are the workers in
> it: they all use the same tools and materials. Two workshops cannot touch each other's materials; to cooperate
> they must send messages through the door (see [Inter-process communication](inter-process-communication.md)).
>
> Where it stops working: real workers see what the others do. Threads do not: two threads can change the same
> object at the same instant without "seeing" each other, unless the code makes them agree (a lock).

## How it works

### A process

When Windows starts a program it creates a **process**. The process gets:

- a private **virtual address space** (its memory; another process cannot read it directly);
- a table of **handles**: numbers that refer to kernel objects it opened (files, events, mutexes, other processes);
- an **access token** (who it runs as);
- an id (**PID**), a command line, environment variables and a current directory;
- at least one **thread**, which starts running at the program's entry point.

When the process ends — normally, by a crash, or killed — Windows frees its memory and **closes all its handles**.
Earshot relies on that last point a lot (named mutexes disappear, lock files are deleted, a job kills the children).

A process can start another: the new one is a **child process**. On Windows, a child is not killed when its parent
ends, unless both agree on it (a [job object](job-objects.md)).

### A thread

A **thread** has its own stack (local variables, return addresses) and its own register values, but shares the
process's heap (all objects). The Windows **scheduler** picks which threads run on which CPU cores, for a few
milliseconds at a time, and can interrupt a thread between any two machine instructions.

```mermaid
flowchart TB
    subgraph P["Process: earshot.exe (PID 4120, illustrative)"]
        H["Heap: RecordingEngine, options, sessions..."]
        T1["Thread: main"] --- H
        T2["Thread: pool worker"] --- H
        T3["Thread: 'Earshot tray' (STA)"] --- H
        T4["Thread: WASAPI capture"] --- H
    end
    subgraph Q["Process: earshot-app.exe"]
        H2["Heap: view models..."]
        U1["Thread: WPF UI"] --- H2
    end
    P -. "only via kernel objects and files" .- Q
```

### Thread kinds in .NET

| Kind | Created by | Notes |
|---|---|---|
| Main thread | Windows, at process start | Runs `Main` (or the top-level statements of `Program.cs`). |
| Dedicated thread | `new Thread(...)` | You control its name, apartment (STA/MTA) and whether it is a *background* thread. |
| Thread-pool thread | `Task.Run`, timers, `await` continuations, `RegisterWaitForSingleObject` | Reused; do not block them for long. |
| Native threads | Native libraries (whisper.cpp, sherpa-onnx, the audio stack) | Not managed by .NET; may call back into .NET code. |

A **background** thread (`IsBackground = true`) does not keep the process alive: when the last foreground thread
ends, the process exits and background threads are stopped. Pool threads are background threads.

### Worked example: Earshot's recorder during a meeting

The real list of threads in `earshot.exe run --background` while a meeting is recorded and the previous one is being
transcribed (from the code; the counts of pool and native threads vary):

| Thread | Source in code | Why it exists |
|---|---|---|
| Main | `Program.cs` → `RunCommand.RunEngineAsync` | Starts everything, then awaits the engine. |
| Engine loop (pool) | `RecordingEngine.MicActivityLoopAsync` | A `PeriodicTimer` tick every 2 s. |
| Worker (pool) | `RecordingEngine.WorkerLoopAsync` via `Task.Run` | Transcribes the queue, one meeting at a time. |
| "Earshot tray" | `StaMessageLoop` in `TrayIcon` | Windows Forms needs an STA thread with a message loop. |
| "Earshot screenshots" | `StaMessageLoop` in `ScreenshotHotkey` | Receives the `WM_HOTKEY` message. |
| Capture threads | NAudio `WasapiCapture`, `WasapiLoopbackCapture` | Deliver audio buffers every 100 ms. |
| Inference threads | whisper.cpp, sherpa-onnx | `SherpaThreads.For(background)`: a quarter of the cores (≤ 4) next to a live call, half (≤ 8) otherwise. |

And the **processes** involved over a day:

| Process | Role |
|---|---|
| `earshot.exe run --background` (short-lived) | The *launcher* started at logon: starts the recorder and exits. |
| `earshot.exe` (recorder) | Holds `Local\Earshot.Run`; records and transcribes. |
| `earshot.exe` (any command) | `earshot`, `earshot stop`, `earshot mcp`...: talk to the recorder. |
| `earshot-app.exe` | The WPF window; reads `status.json`, sends signals. |
| `llama-server.exe` | Child of whoever writes meeting details; in a job, dies with its parent. |
| `cmd.exe` | Runs the user's `OnSessionComplete` command. |

## Where it appears in Earshot

| Class | What it does with processes or threads |
|---|---|
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md) | Starts the recorder as a windowless child (`CreateNoWindow`, `EARSHOT_BACKGROUND=1`). |
| [`RecordingEngine`](../03-modules/core-pipeline.md) | Runs its loop and its worker as tasks on the pool; protects shared fields with `_gate`. |
| [`LiveTranscription`](../03-modules/core-pipeline.md) | Runs each live pass with `Task.Run`, one at a time. |
| [`DualTrackRecorder`](../03-modules/core-audio.md) | Reacts to capture events by moving work off NAudio's capture thread. |
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md) | Creates a named STA background thread with a message loop. |
| [`FrontWindow`](../03-modules/core-platform.md) | A dedicated "Earshot window" thread owns the window mutex. |
| [`ChildProcessJob`](../03-modules/core-platform.md) | Ties `llama-server.exe` to Earshot's lifetime. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Starts `cmd.exe /d /s /c <command>` and waits 30 min at most. |
| [`UpdateService`](../03-modules/core-updates.md) | Starts the new version with `--after-update <pid>`; the new one waits for the old PID to exit. |
| [`SherpaThreads`](../03-modules/core-diarization.md) | Chooses how many native threads diarization may use. |

## 🧪 Try it

**In PowerShell**, look at your own shell's process and threads (read-only):

```powershell
$p = Get-Process -Id $PID
"{0} (PID {1}) has {2} threads and {3} handles" -f $p.ProcessName, $p.Id, $p.Threads.Count, $p.HandleCount
$p.Threads | Select-Object -First 5 Id, ThreadState, WaitReason
```

You can do the same with `Get-Process earshot -ErrorAction SilentlyContinue` to *look at* a running Earshot: it only
reads counters and changes nothing. Do not stop it.

**In C#**, see the main thread, a dedicated thread and pool threads. Save as `app.cs` in an empty folder and run
`dotnet run app.cs`:

```csharp
using System.Threading;

Console.WriteLine($"Main: id {Environment.CurrentManagedThreadId}, pool? {Thread.CurrentThread.IsThreadPoolThread}");

var dedicated = new Thread(() =>
    Console.WriteLine($"Dedicated: id {Environment.CurrentManagedThreadId}, apartment {Thread.CurrentThread.GetApartmentState()}"))
{ IsBackground = true, Name = "demo" };
dedicated.SetApartmentState(ApartmentState.STA); // like Earshot's tray thread
dedicated.Start();
dedicated.Join();

await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
    Console.WriteLine($"Task {i}: id {Environment.CurrentManagedThreadId}, pool? {Thread.CurrentThread.IsThreadPoolThread}"))));

await Task.Delay(100);
Console.WriteLine($"After await: id {Environment.CurrentManagedThreadId} (often not the main thread any more)");
```

Notice the last line: after `await`, a console program usually continues on a pool thread. That is why Earshot's
`EngineControl.Release` must tolerate running on a different thread than the one that took the mutex.

## Going deeper

- 📚 [Processes and threads (Win32)](https://learn.microsoft.com/windows/win32/procthread/processes-and-threads) — Microsoft Learn.
- 📚 [Managed threading basics](https://learn.microsoft.com/dotnet/standard/threading/managed-threading-basics) — .NET.
- 📚 [The managed thread pool](https://learn.microsoft.com/dotnet/standard/threading/the-managed-thread-pool).
- 📚 [Foreground and background threads](https://learn.microsoft.com/dotnet/standard/threading/foreground-and-background-threads).
- In this wiki: [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md),
  [Message loop and STA](message-loop-and-sta.md), [Job objects](job-objects.md).

## Self-check

1. Can the app read the recorder's `RecordingEngine` object directly? Why?
   <details><summary>Answer</summary>No. They are different processes with separate memory. The app reads
   `status.json` and sends named events instead.</details>

2. Why are the tray and screenshot threads created with `IsBackground = true`?
   <details><summary>Answer</summary>So they do not keep the process alive. When the main thread finishes the
   shutdown, the process exits even if a message loop is still running.</details>

3. What does Windows do with a process's handles when the process crashes, and which Earshot features rely on it?
   <details><summary>Answer</summary>It closes them all. The named mutex `Local\Earshot.Run` disappears (so a new
   recorder can start), `details.lock` is deleted (`DeleteOnClose`), and the job object closes, killing
   `llama-server.exe`.</details>

4. Is `llama-server.exe` killed when its parent exits, by default?
   <details><summary>Answer</summary>No: Windows does not kill children with their parent. Earshot puts it in a job
   object with "kill on job close" to get that behaviour.</details>

5. Why does live diarization use fewer threads than the final one?
   <details><summary>Answer</summary>It runs beside a meeting being recorded; `SherpaThreads.For(background: true)`
   leaves CPU to the call (a quarter of the cores, 4 at most).</details>
