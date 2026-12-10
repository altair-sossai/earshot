# Named kernel objects

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** a named kernel object (a mutex, an event...) is a small object kept by Windows itself, which
> any process of the same user session can find by its name, so separate processes can agree and signal each other.

## The problem it solves

Earshot is several programs: the recorder, the command line (`earshot stop`, `earshot pause`...), the app, the
dashboard. They do not share memory (see [Process and thread](process-and-thread.md)). Yet they must:

- know whether a recorder is already running, so two never record the same meeting;
- tell the recorder "stop", "retry", "reread the pause", "skip this meeting";
- keep a single Earshot window open, and bring it to the front when the user opens Earshot again;
- let the recorder and the app take turns writing the same task file (`tasks.json`), so neither loses the other's change.

A `lock` or a `SemaphoreSlim` lives in one process's memory and cannot do this. The objects must live **outside**
every process: in the Windows kernel.

## Analogy

> 💡 **Analogy.** Picture a hotel's front desk. A guest can leave a named key there ("Earshot.Run"); anyone can ask
> the desk "is there a key called Earshot.Run?" (a mutex). A guest can also ask the desk to ring a named bell
> ("Earshot.Stop") that wakes whoever waits next to it (an event).
>
> Where it stops working: the desk throws a key away the moment its last holder checks out — even one who only
> asked to look at it. And a bell rings for one waiter and then resets itself (auto-reset), unlike a real bell.

## How it works

### Kernel objects and handles

Windows keeps many kinds of objects in the kernel: processes, threads, files, **mutexes**, **events**,
**semaphores**, jobs. A process never touches them directly. It holds a **handle** (a number in its handle table).
When the last handle to an object is closed, Windows deletes the object. When a process ends, Windows closes all its
handles: that is why a crashed Earshot never leaves a stuck lock.

An object can have a **name**. Opening an object by name from another process returns a new handle to the *same*
object.

### Mutex

A **mutex** ("mutual exclusion") is a lock that one thread can own at a time.

- `new Mutex(initiallyOwned, name, out createdNew)` opens it, creating it if needed. `createdNew` says whether *we*
  created it.
- `WaitOne(timeout)` waits to own it. `ReleaseMutex()` gives it up; it must be called on the **thread** that owns it,
  or .NET throws `ApplicationException`.
- If the owning thread ends without releasing it (crash, process killed), the mutex becomes **abandoned**. The next
  `WaitOne` succeeds, but throws `AbandonedMutexException` to warn that the previous owner may have left shared data
  half-changed.
- `Mutex.TryOpenExisting(name, out m)` opens it only if it exists: a way to ask "is anyone holding this name?".

### Event

An **event** is a flag that is *signaled* or *not signaled*. Threads wait on it; `Set()` signals it.

| Kind | After `Set()` |
|---|---|
| Auto-reset (`EventResetMode.AutoReset`) | Wakes **one** waiter, then resets itself to not signaled. If nobody waits, it stays signaled until the next wait, which consumes it. |
| Manual-reset (`EventResetMode.ManualReset`) | Stays signaled, waking every waiter, until someone calls `Reset()`. |

An event carries no data: it says "something happened", nothing more.

### Namespaces and sessions

Windows has **sessions**: session 0 for services, then one session per logged-on user (fast user switching, Remote
Desktop). Names live in a namespace:

| Prefix | Scope | Example |
|---|---|---|
| `Local\` | The current session only. Two users on one PC each get their own object. | `Local\Earshot.Run` |
| `Global\` | All sessions. Used by services to talk to desktop programs. | *(not used by Earshot)* |
| none | Same as `Local\` for a desktop program. | |

Earshot is a per-user program, so it uses `Local\` everywhere. Each signed-in user can run their own Earshot, with
their own `Local\Earshot.Run`, without clashing.

### Three ways Earshot uses a mutex

```mermaid
flowchart LR
    subgraph A["Presence token (EngineControl)"]
        A1["Recorder: new Mutex(true, name, out createdNew)"] --> A2{"createdNew?"}
        A2 -- yes --> A3["I am the recorder"]
        A2 -- no --> A4["exit 1: already running"]
        A5["Others: Mutex.TryOpenExisting(name)"] --> A6["exists = a recorder is running"]
    end
    subgraph B["Real ownership (FrontWindow)"]
        B1["Holder thread: WaitOne(wait)"] --> B2["owns it while the window lives"]
        B2 --> B3["same thread: ReleaseMutex()"]
        B1 -. "AbandonedMutexException" .-> B2
    end
    subgraph C["A lock around one write (TaskStore)"]
        C1["Recorder or app: WaitOne(30 s)"] --> C2["read, change, write tasks.json"]
        C2 --> C3["same thread: ReleaseMutex()"]
        C1 -. "not owned in 30 s" .-> C4["IOException: write nothing"]
    end
```

**Presence token.** `EngineControl` only cares whether the name *exists*. The recorder creates it and keeps the
handle open; everybody else asks `TryOpenExisting`. Since `ReleaseMutex` must run on the owning thread, and the
recorder's `Release()` runs after many `await`s, it catches the `ApplicationException` and simply closes the handle:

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
```

**Real ownership.** `FrontWindow` must *wait* for a closing window to hand over. So one dedicated thread owns the
mutex for the window's whole life, and treats an abandoned mutex as "the role is ours":

```csharp
// FrontWindow.cs, Hold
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
```

**A lock around one write.** `TaskStore` (task detection) uses a mutex the way a `lock` is used inside one
process, but across processes: own it, read the file, change it, write it, release it, all on one thread and
without an `await`. It never writes without the mutex: a write that might undo the other process's change is worse
than a failed one.

```csharp
// TaskFile.cs, TaskStore.Locked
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
```

Here the abandoned mutex is harmless because the file itself is written through a temporary file
([Atomic file writes](atomic-file-writes.md)): a writer that died left the old file or the new one, never half.

### Worked example: the names Earshot uses

All names are built by `EarshotPaths.KernelObjectName`:

```csharp
// EarshotPaths.cs
internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

| Name | Kind | Created by | Used for |
|---|---|---|---|
| `Local\Earshot.Run` | Mutex | The recorder | "A recorder is running." |
| `Local\Earshot.Stop` | Auto-reset event | The recorder | `earshot stop`, the app's Stop. Listened to once. |
| `Local\Earshot.Retry` | Auto-reset event | The recorder | `earshot retry`, the app. |
| `Local\Earshot.Pause` | Auto-reset event | The recorder | "Reread `pause.json`" (pause and resume). |
| `Local\Earshot.Skip` | Auto-reset event | The recorder | "Don't record this meeting." |
| `Local\Earshot.Dashboard` | Mutex | The open window's holder thread | One Earshot window at a time. |
| `Local\Earshot.Dashboard.Show` | Auto-reset event | The open window | "Come to the front." |
| `Local\Earshot.Dashboard.Close` | Auto-reset event | The open dashboard | "Give way to the app." |
| `Local\Earshot.Tasks` | Mutex | Whichever process writes a task file first (recorder or app) | One writer of `tasks.json` / `<name>.tasks.json` at a time. |

With `EARSHOT_HOME=C:\earshot-test` (*illustrative* path), each name gets a suffix: `Local\Earshot.Run.` followed by
16 hex digits (the first 8 bytes of the SHA-256 of the uppercased full path). Commit `a8bd62d` explains why: a
portable or development copy "no longer reports 'already running' (or stops the installed one) while the installed
Earshot is recording". Without `EARSHOT_HOME` the names are unchanged.

### Who waits, and how

The recorder does not dedicate a thread per event. It asks the thread pool to wait for it:

```csharp
// EngineControl.cs
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

`FrontWindow`'s holder thread instead waits on several handles at once with `WaitHandle.WaitAny([stop, show,
close])`, because it already exists to own the mutex.

## Where it appears in Earshot

| Class | What it does with named objects |
|---|---|
| [`EarshotPaths`](../03-modules/core-configuration.md) | Builds every name (`KernelObjectName`, `InstanceName`). |
| [`EngineControl`](../03-modules/core-platform.md) | The `Run` presence mutex; creates, listens to and signals the Stop/Retry/Pause/Skip events. |
| [`FrontWindow`](../03-modules/core-platform.md) | The `Dashboard` mutex with real ownership; Show and Close events; `AllowSetForegroundWindow` before signaling. |
| [`RunCommand`](../03-modules/cli-program-and-commands.md) | `TryAcquire` at start; listeners for the four events; `Release` in `Program.cs`'s `finally`. |
| [`StopCommand`, control commands](../03-modules/cli-program-and-commands.md) | Signal the events; poll `IsRunningElsewhere`. |
| [`EngineClient`](../03-modules/app-shell-and-services.md) | The app's side: `IsRunning`, `Stop`, `Pause`, `Skip`, `RetryFailed` through `EngineControl`. |
| [`ApiKeyVault`](../03-modules/core-platform.md) | Uses `InstanceName` for credential names (not a kernel object, same suffix idea). |
| [`StartupRegistration`](../03-modules/core-platform.md) | Uses `InstanceName` for its Run-key value (commit `ffd3ac5`). |
| [`TaskStore`](../03-modules/core-task-detection.md) | The `Tasks` mutex around every write of a task file (`Update`, `UpdateMeeting`, `Move`); waits up to 30 s. |

## 🧪 Try it

Use your **own** demo names (`Local\EarshotWikiDemo...`), never Earshot's: setting `Local\Earshot.Stop` would stop
the real recorder.

**1. A presence mutex.** Open two PowerShell windows. In the first:

```powershell
$created = $false
$m = [System.Threading.Mutex]::new($true, 'Local\EarshotWikiDemo.Run', [ref]$created)
"created new: $created"   # True
```

In the second, run the same lines: it prints `False`. Then ask "does it exist?":

```powershell
$h = $null
[System.Threading.Mutex]::TryOpenExisting('Local\EarshotWikiDemo.Run', [ref]$h)   # True
$h.Dispose()
```

Close the **first** window and run `TryOpenExisting` again in the second... it still prints `True`, because the
second window also holds a handle from `new Mutex(...)`. Run `$m.Dispose()` there, and now it prints `False`. That
is the "last handle closes it" rule.

**2. An abandoned mutex.** In window A, own a mutex and then close the window with the X:

```powershell
$m = [System.Threading.Mutex]::new($true, 'Local\EarshotWikiDemo.Window')
```

In window B (opened before A closes):

```powershell
$m = [System.Threading.Mutex]::new($false, 'Local\EarshotWikiDemo.Window')
try { $m.WaitOne(5000) } catch { $_.Exception.InnerException.GetType().Name }
```

Before A closes, `WaitOne(5000)` returns `False` after 5 s. After A closes, it prints `AbandonedMutexException` — and
B now owns the mutex, exactly as `FrontWindow` expects.

**3. An auto-reset event across processes.** Window A waits:

```powershell
$e = [System.Threading.EventWaitHandle]::new($false, 'AutoReset', 'Local\EarshotWikiDemo.Stop')
"waiting..."; $e.WaitOne(60000)
```

Window B signals, like `earshot stop` does:

```powershell
$h = $null
if ([System.Threading.EventWaitHandle]::TryOpenExisting('Local\EarshotWikiDemo.Stop', [ref]$h)) { $h.Set(); $h.Dispose(); 'signaled' } else { 'nobody listens' }
```

Window A prints `True` at once.

**4. Look at the real objects (read-only).** Sysinternals [WinObj](https://learn.microsoft.com/sysinternals/downloads/winobj)
shows them under `\Sessions\<your session>\BaseNamedObjects`. Look for `Earshot.Run` while Earshot runs. Only look.

## Going deeper

- 📚 [Mutex objects](https://learn.microsoft.com/windows/win32/sync/mutex-objects) and
  [Event objects](https://learn.microsoft.com/windows/win32/sync/event-objects) — Win32.
- 📚 [Kernel object namespaces](https://learn.microsoft.com/windows/win32/termserv/kernel-object-namespaces) — `Local\` and `Global\`.
- 📚 [`System.Threading.Mutex`](https://learn.microsoft.com/dotnet/api/system.threading.mutex) and
  [`EventWaitHandle`](https://learn.microsoft.com/dotnet/api/system.threading.eventwaithandle).
- 📚 [`ThreadPool.RegisterWaitForSingleObject`](https://learn.microsoft.com/dotnet/api/system.threading.threadpool.registerwaitforsingleobject).
- In this wiki: [Inter-process communication](inter-process-communication.md),
  [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md),
  [Environment variables](environment-variables.md) (for `EARSHOT_HOME`).

## Self-check

1. Why can't the recorder's `lock (_gate)` stop a second recorder from starting?
   <details><summary>Answer</summary>A `lock` lives in one process's memory. A second process has its own memory and
   its own `_gate`. Only an object in the kernel, found by name, is shared.</details>

2. `EngineControl.Release` ignores the `ApplicationException` from `ReleaseMutex`. Why is the recorder still seen
   as stopped?
   <details><summary>Answer</summary>Other processes only check whether the name exists. `Dispose` closes the
   recorder's handle; when the last handle is closed, the object and its name disappear.</details>

3. What is the difference between an auto-reset and a manual-reset event, and why are Earshot's signals
   auto-reset?
   <details><summary>Answer</summary>Auto-reset wakes one waiter and turns itself off; manual-reset stays on until
   reset. Each `earshot retry` should cause exactly one retry, and the event must be ready for the next one without
   anyone resetting it.</details>

4. When does `FrontWindow` get an `AbandonedMutexException`, and what does it do?
   <details><summary>Answer</summary>When the previous window's holder thread ended without releasing the mutex
   (the process was killed or crashed). Windows gives the mutex to the new waiter with that exception; `FrontWindow`
   treats it as "the role is ours".</details>

5. Why do the names carry a suffix when `EARSHOT_HOME` is set?
   <details><summary>Answer</summary>So a portable or test copy has its own lock and signals: it does not report
   "already running", or stop the installed recorder, while the installed Earshot is recording (commit `a8bd62d`).</details>

6. Why `Local\` and not `Global\`?
   <details><summary>Answer</summary>Earshot is per user. `Local\` keeps each signed-in user's objects apart, so two
   users on one PC each have their own recorder.</details>

7. Why does `TaskStore` treat an `AbandonedMutexException` as "owned", and why does it throw instead of writing
   when the wait times out?
   <details><summary>Answer</summary>The task file is written aside and then moved in place, so a writer that died
   left a whole file: taking the mutex over is safe. Writing without it could overwrite a change the other process
   (recorder or app) is making, so it throws an `IOException` and writes nothing.</details>
