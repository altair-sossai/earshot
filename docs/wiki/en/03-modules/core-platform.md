# Platform

[← Meeting details](core-details.md) · [Modules](README.md) · [Home](../README.md) · Next: [Retention →](core-retention.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Platform/`](../../../../src/Earshot.Core/Platform/)

```
Platform/
├── EngineControl.cs        ← the one recorder: a named mutex (the lock) and 4 named events (stop, retry, pause, skip)
├── FrontWindow.cs          ← the one Earshot window (app or dashboard): a mutex held by a dedicated thread + show/close events
├── StartupRegistration.cs  ← "start with Windows": a value under HKCU\...\CurrentVersion\Run
├── ApiKeyVault.cs          ← AI providers' API keys in the Windows Credential Manager (advapi32 Cred* functions)
├── ChildProcessJob.cs      ← a Windows job object that kills helper processes when Earshot exits
├── Hotkey.cs               ← HotkeyModifiers enum + Hotkey record: parses "Shift+Win+X" into a virtual-key code
├── AppPageRequest.cs       ← asks the app to show a page ("tasks"): open-page.txt, taken once, ignored after a minute
├── Executables.cs          ← names of earshot.exe / earshot-app.exe; finds one next to the other; ".old" names
├── PowerSource.cs          ← whether the laptop runs on its battery (`IPowerSource`; `WindowsPowerSource` asks `GetSystemPowerStatus`)
└── Shell.cs                ← opens files, folders and links the way Explorer does
```

Pieces outside the folder that take part in the same features:

| Piece | Where | Role |
|---|---|---|
| `EarshotPaths.KernelObjectName`, `InstanceName` | [`Configuration/EarshotPaths.cs`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Per-copy names for every kernel object, the vault and the startup entry |
| `RunCommand`, `StopCommand`, `RecordCommand`, `RetryCommand`, `ControlCommands` | [`src/Earshot.Cli/Commands/`](../../../../src/Earshot.Cli/Commands/) | Take the recorder lock, listen for signals, send signals |
| `EngineClient` | [`src/Earshot.App/Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs) | The app's way to start, stop and signal the recorder |
| `DashboardWindow` | [`src/Earshot.Cli/Infrastructure/DashboardWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/DashboardWindow.cs) | The terminal dashboard's use of `FrontWindow` |
| `App.ClaimWindow` | [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | The app's use of `FrontWindow` |
| `StartupCommands` | [`src/Earshot.Cli/Commands/StartupCommands.cs`](../../../../src/Earshot.Cli/Commands/StartupCommands.cs) | `earshot startup enable / disable / status` |
| `ScreenshotHotkey` | [`src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs) | Registers the parsed `Hotkey` with `RegisterHotKey` |
| `GlobalHotkey` | [`src/Earshot.Cli/Infrastructure/GlobalHotkey.cs`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | Registers `TaskDetection.Hotkey` ("there is a task here") the same way, only while task detection is on |
| `TaskStore` | [`src/Earshot.Core/TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs) | The named mutex `KernelObjectName("Tasks")`: one writer of task files at a time (see [below](#the-tasks-mutex)) |
| `TrayIcon.ShowForPage`, `App.BringToFront` | [`src/Earshot.Cli/Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs), [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | Write and take an `AppPageRequest` |
| `LlamaServer` | [`src/Earshot.Core/Details/LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) | Puts `llama-server.exe` into the `ChildProcessJob` |
| `ApiDetails`, `AiViewModel`, `DetailsKeyCommand` | Core / App / CLI | Read, save and remove API keys through `ApiKeyVault` |
| Tests | `tests/Earshot.Tests/Platform/`, `tests/Earshot.App.Tests/` | `StartupRegistrationTests`, `ShellTests`, `FrontWindowTests`, `ExecutablesTests`, `ApiSettingsTests`, `HotkeyTests` |

## What it is for

> 📖 **From scratch:** [P/Invoke](../08-concepts/p-invoke.md),
> [Named kernel objects](../08-concepts/named-kernel-objects.md),
> [Inter-process communication](../08-concepts/inter-process-communication.md),
> [Windows registry](../08-concepts/windows-registry.md),
> [Credential Manager](../08-concepts/credential-manager.md) and [Job objects](../08-concepts/job-objects.md).

Earshot is not one process. On a normal day there are several:

- the **recorder**, `earshot.exe run --background`, invisible, with a tray icon;
- the **app**, `earshot-app.exe`, a window over the recorder;
- short-lived **commands**: `earshot stop`, `earshot pause`, `earshot config set`...;
- maybe a **terminal dashboard** (`earshot run` in a console);
- maybe a **helper**: `llama-server.exe`, the local language model that writes meeting details.

They must agree on some things without a server between them: there is only one recorder (two would record
the same meeting twice); a command can ask the recorder to stop, pause, retry or skip; there is only one
Earshot window; a helper process must die with Earshot. They also need a few things only Windows offers: start
at logon, a safe place for secrets, a global shortcut, "open this file with its usual program".

This module is the thin layer that talks to Windows for all of that. Each class is small and has one job. Most
of them work through **named kernel objects**: Windows objects (mutexes, events) that any process of the same
user session can open by name. That is how two unrelated processes find each other.

```mermaid
flowchart LR
    subgraph Session["Windows session (Local\\ namespace)"]
        M["mutex Local\\Earshot.Run"]
        S["event ...Stop"]
        R["event ...Retry"]
        P["event ...Pause"]
        K["event ...Skip"]
        D["mutex Local\\Earshot.Dashboard"]
        DS["event ...Dashboard.Show"]
        DC["event ...Dashboard.Close"]
    end
    REC["earshot run --background<br/>(recorder)"] -->|creates, holds| M
    REC -->|waits on| S
    REC -->|waits on| R
    REC -->|waits on| P
    REC -->|waits on| K
    CMD["earshot stop / pause / skip / retry<br/>app buttons"] -->|"exists?"| M
    CMD -->|"Set()"| S
    CMD -->|"Set()"| R
    CMD -->|"Set()"| P
    CMD -->|"Set()"| K
    WIN["app window or dashboard"] -->|owned by a thread| D
    WIN -->|waits on| DS
    WIN -->|waits on| DC
    NEW["second app / dashboard"] -->|"Set()"| DS
    APPNEW["app opening"] -->|"Set()"| DC
```

## EngineControl

File: [`EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs)

> "The one recorder ("earshot run --background") and the signals other processes send it: the command line
> ("earshot stop", "earshot pause"...), the tray menu and the Earshot app all control the same recorder, so two
> of them can never record the same meeting." (class comment)

It moved from the CLI into Core in commit `7415205` ("Move recorder control, the one-window lock and voice
teaching into Core") so the app could use it too.

### The names

```csharp
private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
private static readonly string StopEventName = EarshotPaths.KernelObjectName("Stop");
private static readonly string RetryEventName = EarshotPaths.KernelObjectName("Retry");
private static readonly string PauseEventName = EarshotPaths.KernelObjectName("Pause");
private static readonly string SkipEventName = EarshotPaths.KernelObjectName("Skip");
private static Mutex? _mutex;
```

| Object | Name (installed copy) | Kind | Created by | Opened by |
|---|---|---|---|---|
| The lock | `Local\Earshot.Run` | mutex | the recorder (`TryAcquire`); also `earshot record` and `earshot retry` when no recorder runs | everyone (`IsRunningElsewhere`) |
| Stop | `Local\Earshot.Stop` | auto-reset event | the recorder (`ListenForStop`) | `earshot stop`, the app's Stop/Restart |
| Retry | `Local\Earshot.Retry` | auto-reset event | the recorder | `earshot retry`, the app |
| Pause | `Local\Earshot.Pause` | auto-reset event | the recorder | `earshot pause/resume`, the app |
| Skip | `Local\Earshot.Skip` | auto-reset event | the recorder | `earshot skip`, the app |

With `EARSHOT_HOME` set, each name gets a suffix (`Local\Earshot.Run.` + 16 hex digits), see
[`EarshotPaths`](core-configuration.md#earshot_home-and-the-per-copy-names). `Local\` means "this logon
session": two users logged on to the same PC each have their own recorder. The names are computed once
(`static readonly`), when the class is first used, so `EARSHOT_HOME` must be set before that.

### The lock: "running" means "the mutex exists"

```csharp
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

- If *this* process holds the lock, nobody else runs the recorder: `false`.
- Otherwise, try to **open** the mutex by name. If it does not exist, no recorder runs. If it exists, some
  process created it and still has a handle to it: a recorder runs. Close the handle at once.

Notice that the test is "does the named object exist?", not "is it owned?". A kernel object lives as long as at
least one process has a handle to it, and Windows closes every handle of a process that exits, even one killed
from Task Manager. So a crashed recorder never leaves a stale lock behind (unlike a lock *file*).

```csharp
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

`new Mutex(initiallyOwned: true, name, out createdNew)` calls `CreateMutexW`. If no object with that name
exists, Windows creates it and `createdNew` is `true`: this process is the recorder. If one exists, Windows
returns a handle to the existing one, `createdNew` is `false`, and (per the .NET documentation) the caller does
*not* get ownership; the handle is closed and the caller learns that someone else is the recorder. The
create-or-open is one atomic kernel operation, so two recorders started at the same instant cannot both win.

```csharp
public static void Release()
{
    if (_mutex is null)
    {
        return;
    }

    try
    {
        _mutex.ReleaseMutex();
    }
    catch (ApplicationException)
    {
    }

    _mutex.Dispose();
    _mutex = null;
}
```

`Release` is called from `Program.cs` in a `finally` after `await app.RunAsync(...)`. A mutex is owned by the
**thread** that acquired it, and code after an `await` in a console app can resume on another thread-pool
thread. `ReleaseMutex` from a thread that does not own the mutex throws `ApplicationException`; the empty
`catch` accepts that. What really matters is `Dispose`: it closes the handle, the object disappears, and
`IsRunningElsewhere` turns `false` in every other process. That is also why `Program.cs` releases the lock
*before* starting the updated executable: the new process must be able to create the mutex. (This explanation
of the `catch` is an interpretation of the code; the code has no comment on it.)

### The signals

```csharp
public static bool RequestStop() => Signal(StopEventName);
public static IDisposable ListenForStop(Action onStop) => Listen(StopEventName, onStop, once: true);
public static bool RequestRetry() => Signal(RetryEventName);
public static IDisposable ListenForRetry(Action onRetry) => Listen(RetryEventName, onRetry, once: false);
public static bool RequestPauseReload() => Signal(PauseEventName);
public static IDisposable ListenForPauseReload(Action onPause) => Listen(PauseEventName, onPause, once: false);
public static bool RequestSkip() => Signal(SkipEventName);
public static IDisposable ListenForSkip(Action onSkip) => Listen(SkipEventName, onSkip, once: false);
```

Four pairs, one shape. The listening side:

```csharp
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

1. Create (or open) a named **auto-reset event**, initially not signaled. Auto-reset means: when one waiter is
   released, the event goes back to "not signaled" by itself, so one `Set()` runs the callback once.
2. `ThreadPool.RegisterWaitForSingleObject` asks the thread pool to wait on the handle (no thread of ours is
   blocked) and call `callback` on a pool thread when it is signaled. `Timeout.Infinite` = no timeout.
   `executeOnlyOnce: true` for Stop (stopping twice makes no sense); `false` for the others, which can happen
   many times.
3. Return a `Listener` that, when disposed, unregisters the wait and closes the handle. `RunCommand` holds them
   in `using var` so they disappear with the recorder.

The pause signal carries no data. The command writes the pause state to a file first (`PauseState.Write`),
and the event only says "reread it" (hence the name `RequestPauseReload`).

The sending side:

```csharp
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

The sender **opens** the event; it never creates it. If it does not exist, no recorder listens, and the
caller gets `false` and can say "Earshot is not running" (`StopCommand`), or do the work itself (`RetryCommand`
takes the lock and transcribes the failed meetings in its own process).

### Waiting helpers

```csharp
public static bool WaitUntilRunning(TimeSpan timeout) => WaitFor(IsRunningElsewhere, timeout);
public static bool WaitUntilStopped(TimeSpan timeout) => WaitFor(() => !IsRunningElsewhere(), timeout);
```

`WaitFor` polls the condition every 200 ms until a deadline, then checks once more. Used after starting the
background recorder (`RunCommand`, `EngineClient.Start`: 20 s) and after asking it to stop
(`EngineClient.Stop`: 30 s; `StopCommand` has its own 15-second loop).

> 💡 **Analogy.** The mutex is the key of a meeting room hanging on a hook: whoever holds it is "in the room".
> Anyone can look at the hook to see whether the key is taken. The events are doorbells at the room: pressing
> one does nothing if nobody is inside to hear it, and the person pressing knows it (`Signal` returns
> `false`). Where it stops working: a real key left in a pocket stays lost; a mutex disappears when its holder
> process dies.

## FrontWindow

File: [`FrontWindow.cs`](../../../../src/Earshot.Core/Platform/FrontWindow.cs)

> "Keeps a single Earshot window open: the Earshot app or the command line's live dashboard ("earshot run").
> Opening Earshot again brings the open window to the front instead of stacking another one. The app may also
> ask an open dashboard to close and take its place."

Same building blocks as `EngineControl`, with two twists: the mutex is **owned** by a dedicated thread, and the
"bring to front" request must be allowed to steal the foreground.

### State

```csharp
public static string Name { get; set; } = EarshotPaths.KernelObjectName("Dashboard");
private static string ShowEventName => Name + ".Show";
private static string CloseEventName => Name + ".Close";
private static Thread? _holder;
private static ManualResetEventSlim? _stop;
```

`Name` has a setter so tests can use a unique name (`FrontWindowTests` sets `Local\Earshot.Test.<guid>`) and
never touch a real Earshot window on the developer's machine.

| Object | Name (installed copy) | Kind |
|---|---|---|
| The role | `Local\Earshot.Dashboard` | mutex |
| "Come to the front" | `Local\Earshot.Dashboard.Show` | auto-reset event |
| "Give way" | `Local\Earshot.Dashboard.Close` | auto-reset event (only when the holder accepts it) |

### `TryClaim`

```csharp
public static bool TryClaim(Action bringToFront, Action? onCloseRequested = null, TimeSpan wait = default)
{
    // A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
    // threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
    var claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var stop = new ManualResetEventSlim();
    var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
    holder.Start();
    if (claimed.Task.GetAwaiter().GetResult())
    {
        _holder = holder;
        _stop = stop;
        return true;
    }

    stop.Dispose();
    AskToShow();
    return false;
}
```

The comment states the problem. Unlike `EngineControl`, here *ownership* is used (`WaitOne` succeeds only for
one thread), so the thread that releases must be the one that acquired. WPF and async console code jump between
threads; a dedicated thread does not.

1. A `TaskCompletionSource<bool>` is the "answer slot": the holder thread will put `true` (claimed) or `false`
   (someone else has it) into it. `RunContinuationsAsynchronously` keeps the holder thread from running the
   caller's continuation inline.
2. Start a **background** thread (`IsBackground = true`, so it never keeps the process alive) named
   `"Earshot window"`, which runs `Hold`.
3. Block until the answer arrives (`GetAwaiter().GetResult()`). This is at start-up, before any UI exists,
   so blocking is fine.
4. Claimed: remember the thread and its stop signal. Not claimed: ask the window that holds the role to show
   itself, and return `false` so the caller exits.

### `Hold` — the holder thread

```csharp
private static void Hold(TimeSpan wait, TaskCompletionSource<bool> claimed, ManualResetEventSlim stop, Action bringToFront, Action? onCloseRequested)
{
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
    using var close = onCloseRequested is null ? null : new EventWaitHandle(false, EventResetMode.AutoReset, CloseEventName);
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
}
```

1. Open or create the mutex **without** owning it, then `WaitOne(wait)`: try to own it, waiting at most `wait`.
   `wait` is `TimeSpan.Zero` normally ("is it free right now?"), 5 seconds when the app has just asked a
   dashboard to close, 10 seconds when a window hands over to its newer version (`App.ClaimWindow`,
   `RunCommand`).
2. `AbandonedMutexException` means the previous owner thread ended without releasing (its process crashed or
   exited). Windows still gives ownership to the waiter, flagged as "abandoned". For a "one window" lock that
   is fine: the role is ours.
3. Create the "show" event, and the "close" event **only if** this holder accepts being closed. The app passes
   `onCloseRequested: null`, so a second app cannot close the first one; the dashboard passes a handler, so
   the app can make it give way (tests `TheAppDoesNotCloseWhenAskedToGiveWay`,
   `TheAppCanAskTheDashboardToGiveWay`).
4. Report success, then loop on `WaitHandle.WaitAny`. Index 0 is the private `stop` event (`Release()`),
   index 1 "show", index 2 "close". The callbacks run on this holder thread, so callers marshal to their UI
   thread themselves (`Dispatcher.BeginInvoke(BringToFront)` in the app).
5. On stop: release the mutex from the very thread that owns it.

### Signals and the foreground

```csharp
public static bool AskToShow() => Signal(ShowEventName);
public static bool RequestClose() => Signal(CloseEventName);
public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY

private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        AllowAnyToTakeForeground();
        handle.Set();
    }

    return true;
}

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AllowSetForegroundWindow(int processId);
```

Windows does not let a background process push its window in front of what the user is doing (focus
stealing). It allows it when the *foreground* process grants permission. The process that the user just
started (by clicking the Start menu entry) is the foreground one, so before setting the "show" event it calls
`AllowSetForegroundWindow(ASFW_ANY)` (`-1`, any process). Then the open window's `Activate()` works instead of
only flashing in the taskbar.

`Release()` sets `_stop`, joins the holder thread for up to 2 seconds and clears the fields.

## StartupRegistration

File: [`StartupRegistration.cs`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs)

"Registers Earshot to start with Windows (current user only, no admin rights needed)." It writes one string
value under the per-user **Run** key; Explorer runs every command listed there at logon.

```csharp
private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
private static string ValueName =>
    NameFor(Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable), Environment.GetEnvironmentVariable("EARSHOT_STARTUP_NAME"));

internal static string NameFor(string? home, string? overrideName) =>
    overrideName is { Length: > 0 } ? overrideName : EarshotPaths.InstanceName("Earshot", home is { Length: > 0 } ? home : null);
```

The full path is `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`. `HKCU` belongs to the user,
so no administrator rights are needed (the installer is per-user too, see
[Per-user installers](../08-concepts/per-user-installers.md)).

The value name has a history in three commits:

1. `3bd2d91` (first version): always `"Earshot"`.
2. `f858972` (2026-12-04), "Startup: allow another Run value name for tests": "EARSHOT_STARTUP_NAME renames the
   HKCU Run value, so tests of a copy never touch the installed Earshot's entry." `CliRunner` (the test helper
   that runs the real `earshot.exe`) sets `EARSHOT_STARTUP_NAME=EarshotTests.<guid>`.
3. `ffd3ac5` (2026-12-05, the last commit before this snapshot), "a copy with its own EARSHOT_HOME has a
   start-with-Windows entry of its own, so it never reads, replaces or removes the installed Earshot's". The
   name becomes `InstanceName("Earshot", home)`: `"Earshot"` for the installed copy, `"Earshot."` + 16 hex
   digits for a copy with its own home, exactly like its locks.

| Situation | Value name |
|---|---|
| Installed Earshot | `Earshot` |
| `EARSHOT_HOME=C:\sandbox\home` | `Earshot.` + first 8 bytes of SHA-256 of `C:\SANDBOX\HOME`, in hex |
| `EARSHOT_STARTUP_NAME=Earshot.Tests.1` | `Earshot.Tests.1` (wins over everything) |

The rest is plain `Microsoft.Win32.Registry`:

```csharp
public static string? GetCommand()
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey);
    return key?.GetValue(ValueName) as string;
}

public static bool IsEnabled => GetCommand() is not null;

public static string BuildCommand(string executablePath, string arguments) => $"\"{executablePath}\" {arguments}".TrimEnd();

public static void Enable(string executablePath, string arguments = "run --background")
{
    using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
    key.SetValue(ValueName, BuildCommand(executablePath, arguments), RegistryValueKind.String);
}

public static void Disable()
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
    key?.DeleteValue(ValueName, throwOnMissingValue: false);
}
```

- The value is `"C:\Users\...\Programs\Earshot\earshot.exe" run --background` (*illustrative* path). The exe
  path is quoted because it may contain spaces; `TrimEnd` drops the trailing space when there are no
  arguments.
- `Enable` uses `CreateSubKey`, which opens the key or creates it.
- `Disable` uses `throwOnMissingValue: false`: disabling twice is fine.
- Both the CLI (`earshot startup enable`, the wizard's `OfferStartup`) and the app (`RecordingViewModel`,
  `SetupViewModel`) register the **command line** with `run --background`, never the app (README: "Same
  settings, same startup").

At logon, `earshot.exe run --background` starts *without* the `EARSHOT_BACKGROUND=1` variable, so `RunCommand`
starts an invisible copy of itself (`BackgroundMode.Start`, `CREATE_NO_WINDOW`) and exits. See
[Background and tray](cli-background-and-tray.md).

> ⚠️ **Watch out.** A registry Run entry cannot carry environment variables. The entry a copy with its own
> `EARSHOT_HOME` writes (`Earshot.<hash>`) starts that executable at logon **without** `EARSHOT_HOME` (unless
> the user set the variable for their whole account, in which case the installed Earshot sees it too). That
> copy then uses the default data folders and the default lock. The separate name protects the installed
> entry from being replaced or removed, which is what the commit promises; it does not make the copy's own
> start at logon "portable". (In the findings.)

> ⚠️ **Watch out.** `IsEnabled` only checks that the value exists. It does not check that the path still points
> to an existing `earshot.exe`, nor whether the user turned the entry off in *Settings → Apps → Startup* (Windows
> records that in a separate `StartupApproved` key, which Earshot does not read).

## ApiKeyVault

File: [`ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)

When `Details.Provider` is `anthropic`, `openai` or `google`, Earshot needs that provider's API key. It must
not be in `config.json` (a plain file that users copy, share and back up). The class comment:

> The AI providers' API keys, kept in the Windows Credential Manager (what Windows recommends for desktop
> apps): encrypted by Windows with the user's logon (DPAPI), on this computer only, and never in Earshot's
> files. Each provider has one entry, "Earshot/&lt;provider&gt;" (with a suffix for a copy run with its own
> EARSHOT_HOME, so a test copy never sees the real keys). The user can see or delete them in Control Panel →
> Credential Manager.

and its limit, stated honestly:

> Like any desktop secret store, it does not protect a key from a malicious program already running as the same
> user.

The concept is explained in [Credential Manager](../08-concepts/credential-manager.md). Commit `2d3a5f9`
("Details: write meeting details through an AI provider's API") added it; `c110417` added `Hint`/`TryHint`.

### Constants and construction

```csharp
public const int MaxKeyLength = 512;

private const uint CredTypeGeneric = 1;
private const uint CredPersistLocalMachine = 2; // this computer only: never roams to other computers with the profile
private const int ErrorNotFound = 1168;

private readonly string _prefix;

public ApiKeyVault()
    : this(EarshotPaths.InstanceName("Earshot"))
{
}

public ApiKeyVault(string prefix) => _prefix = prefix;

public string TargetOf(string provider) => $"{_prefix}/{provider}";
```

| Constant | Win32 name | Meaning |
|---|---|---|
| `1` | `CRED_TYPE_GENERIC` | A generic secret for an application (not a Windows logon password) |
| `2` | `CRED_PERSIST_LOCAL_MACHINE` | Kept across logons, on this machine only (not `CRED_PERSIST_ENTERPRISE`, which roams) |
| `1168` | `ERROR_NOT_FOUND` | "Element not found": no such credential |

The target name is `Earshot/anthropic` for the installed copy. Tests use `new ApiKeyVault("EarshotTests." +
guid)` through `TestVault`, which removes its entries at the end.

### The P/Invoke declarations

```csharp
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
private struct Credential
{
    public uint Flags;
    public uint Type;
    public string TargetName;
    public string? Comment;
    public long LastWritten;
    public uint CredentialBlobSize;
    public nint CredentialBlob;
    public uint Persist;
    public uint AttributeCount;
    public nint Attributes;
    public string? TargetAlias;
    public string? UserName;
}

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredWriteW(ref Credential credential, uint flags);

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, uint type, uint flags, out nint credential);

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredDeleteW(string target, uint type, uint flags);

[DllImport("advapi32.dll")]
private static extern void CredFree(nint buffer);
```

`Credential` mirrors the Win32 `CREDENTIALW` structure field by field, in order (`LayoutKind.Sequential`).
`LastWritten` is a `FILETIME` (two 32-bit halves), declared as a 64-bit `long` of the same size.
`CharSet.Unicode` makes the `string` fields marshal as UTF-16 `LPWSTR`, which is what the `W` functions
expect. `SetLastError = true` lets `Marshal.GetLastWin32Error()` read the error code after a failure. See
[P/Invoke](../08-concepts/p-invoke.md).

### `Save`

```csharp
public void Save(string provider, string key)
{
    key = key.Trim();
    if (Problem(key) is { } problem)
    {
        throw new ArgumentException(problem, nameof(key));
    }

    var blob = Encoding.UTF8.GetBytes(key);
    var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
    try
    {
        var credential = new Credential
        {
            Type = CredTypeGeneric,
            TargetName = TargetOf(provider),
            Comment = "Earshot: API key used to write meeting details",
            CredentialBlobSize = (uint)blob.Length,
            CredentialBlob = handle.AddrOfPinnedObject(),
            Persist = CredPersistLocalMachine,
            UserName = provider,
        };
        if (!CredWriteW(ref credential, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
        }
    }
    finally
    {
        CryptographicOperations.ZeroMemory(blob);
        handle.Free();
    }
}
```

1. Trim (a pasted key often has a newline) and check its shape with `Problem`.
2. Encode the key as UTF-8 bytes: the "credential blob" is raw bytes.
3. **Pin** the array (`GCHandle.Alloc(..., Pinned)`): Windows receives the array's address, and the garbage
   collector must not move it while `CredWriteW` reads it.
4. Fill the structure and call `CredWriteW`; it creates or replaces the entry (saving twice replaces, test
   `The_vault_keeps_keys_in_the_credential_manager_apart_per_provider`).
5. In `finally`: overwrite the byte array with zeros (`CryptographicOperations.ZeroMemory`, which the JIT
   will not optimize away) and unpin it. The key's bytes do not linger in managed memory after the call. (The
   `string` itself is immutable and cannot be wiped; that is a limit of .NET strings in general.)

### `Read`, `Has`, `Hint`, `TryHint`, `Remove`

```csharp
public string? Read(string provider)
{
    if (!CredReadW(TargetOf(provider), CredTypeGeneric, 0, out var pointer))
    {
        var error = Marshal.GetLastWin32Error();
        return error == ErrorNotFound ? null : throw new Win32Exception(error, "Windows could not read the key from the Credential Manager.");
    }

    try
    {
        var credential = Marshal.PtrToStructure<Credential>(pointer);
        if (credential.CredentialBlobSize == 0 || credential.CredentialBlob == 0)
        {
            return null;
        }

        var blob = new byte[credential.CredentialBlobSize];
        Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
        try
        {
            return Encoding.UTF8.GetString(blob);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }
    }
    finally
    {
        CredFree(pointer);
    }
}
```

`CredReadW` allocates a `CREDENTIALW` in unmanaged memory and returns its address. The code copies the
structure into a managed `Credential` (`PtrToStructure`), copies the blob bytes into a managed array, decodes
them, wipes the array, and in every case gives the memory back with `CredFree`. "Not found" is a normal answer
(`null`); any other error is an exception.

| Method | Behavior |
|---|---|
| `Has(provider)` | `Read(provider) is not null` |
| `Hint(provider)` | `"…"` + the last 4 characters, or `null` (keys of 4 characters or fewer give `null`) |
| `TryHint(provider)` | like `Hint`, but `null` also when the Credential Manager cannot be read (`Win32Exception`): for screens that only show a state |
| `Remove(provider)` | `CredDeleteW`; `true` when deleted, `false` when there was none, exception on other errors |

`Hint` exists so the app and `earshot details key` can show *which* key is saved ("…WXYZ") without ever
displaying it.

### `Problem` — does it look like a key?

```csharp
public static string? Problem(string key) => key switch
{
    { Length: 0 } => "The key is empty.",
    { Length: > MaxKeyLength } => "The key is too long.",
    _ when key.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > '~') => "The key has spaces or characters that keys do not have.",
    { Length: < 16 } => "The key is too short.",
    _ => null,
};
```

Providers' keys are printable ASCII without spaces (`c > '~'` rejects anything above ASCII 126, such as `é`),
and are about 40 to 200 characters long. The checks run in order, so an empty key says "empty", not "too
short". The goal is to catch a wrong paste (a sentence, a key with a space) before it is stored.

## ChildProcessJob

File: [`ChildProcessJob.cs`](../../../../src/Earshot.Core/Platform/ChildProcessJob.cs)

> "A Windows job that kills the processes added to it when Earshot exits, even when it crashes or is killed, so
> a helper process (the local language model) never outlives it holding memory and the graphics card."

Added with the local language model (commit `db5b6a5`, "started only for the job as a child process tied to
Earshot"). The only caller is `LlamaServer.StartAsync`, right after `process.Start()`. The concept is explained
in [Job objects](../08-concepts/job-objects.md).

Why it is needed: `llama-server.exe` can hold gigabytes of RAM and GPU memory. Earshot stops it in `DisposeAsync`
after each batch, but a crash, a kill from Task Manager or a logoff skips `Dispose`. Windows does **not** kill
child processes when their parent dies. A job object with "kill on close" does.

```csharp
private const int JobObjectExtendedLimitInformation = 9;
private const uint KillOnJobClose = 0x2000;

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

- `Lazy<nint>`: the job is created the first time a helper is added, once per Earshot process, thread-safely.
  A recorder that never writes details never creates one.
- `0` means "creation failed": `Add` returns `false` and the helper still runs, just without the guarantee.
- `process.Handle` throws `InvalidOperationException` if the process has already exited; that is also a quiet
  `false`.

```csharp
private static nint Create()
{
    var job = CreateJobObjectW(0, null);
    if (job == 0)
    {
        return 0;
    }

    var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose } };
    var size = Marshal.SizeOf<ExtendedLimitInformation>();
    var buffer = Marshal.AllocHGlobal(size);
    try
    {
        Marshal.StructureToPtr(info, buffer, false);
        if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)size))
        {
            CloseHandle(job);
            return 0;
        }
    }
    finally
    {
        Marshal.FreeHGlobal(buffer);
    }

    return job; // never closed: Windows closes it when Earshot exits, which kills the children
}
```

1. `CreateJobObjectW(NULL, NULL)`: default security, **no name** (nobody else needs to find it).
2. Build a `JOBOBJECT_EXTENDED_LIMIT_INFORMATION` whose only setting is
   `LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` (`0x2000`).
3. Copy it into unmanaged memory and pass it with information class `9`
   (`JobObjectExtendedLimitInformation`). The kill-on-close flag is only accepted through the *extended*
   structure, which is why the whole structure (with I/O counters and memory limits left at zero) is declared.
4. Never close the handle. When Earshot's process ends (normally or not), Windows closes all its handles; the
   job's last handle goes away, and the kill-on-close limit terminates every process still in the job.

The P/Invoke signatures:

```csharp
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
private static extern nint CreateJobObjectW(nint attributes, string? name);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AssignProcessToJobObject(nint job, nint process);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool CloseHandle(nint handle);
```

The three structures (`BasicLimitInformation`, `IoCounters`, `ExtendedLimitInformation`) copy the Win32
layouts. Fields that are `SIZE_T`/`ULONG_PTR` in C are `nuint` here, so their size follows the process
(8 bytes on x64).

> ⚠️ **Watch out.** The helper is added *after* `process.Start()`. If Earshot died in the microseconds between
> the two calls, the helper would not be in the job. Starting a process directly inside a job needs
> `CreateProcess` with `CREATE_SUSPENDED` (or a `PROC_THREAD_ATTRIBUTE_JOB_LIST`), which `Process.Start` does
> not expose. For a helper started a few times a day the window is negligible.

## Hotkey and HotkeyModifiers

File: [`Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs)

`Screenshots.Hotkey` is text (`"Shift+Win+X"`). Windows' `RegisterHotKey` wants two numbers: a modifier mask and
a virtual-key code. `Hotkey.TryParse` converts one to the other, and gives a readable error for bad input. The
registration itself (`RegisterHotKey`, the message loop) is in the CLI: see [Screenshots](cli-screenshots.md)
and [Global hotkeys](../08-concepts/global-hotkeys.md). Added in commit `6799fa8` ("Capture the foreground
window during a meeting with a global shortcut"). `TaskDetection.Hotkey` (`"Shift+Win+K"`) goes through the same
parser; the CLI's `GlobalHotkey` registers it.

```csharp
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
```

The enum values are exactly Win32's `MOD_ALT`, `MOD_CONTROL`, `MOD_SHIFT`, `MOD_WIN`, so `ScreenshotHotkey`
passes `(uint)_hotkey.Modifiers | ModNoRepeat` straight to `RegisterHotKey`.

### `TryParse`

```csharp
public static bool TryParse(string? text, [NotNullWhen(true)] out Hotkey? hotkey, [NotNullWhen(false)] out string? error)
{
    hotkey = null;
    var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
    if (parts.Length == 0 || parts.Any(p => p.Length == 0))
    {
        error = "expected a shortcut such as \"Shift+Win+X\"";
        return false;
    }
```

Split on `+` and trim spaces (`"win + shift + x"` is fine). Any empty part (`""`, `"Shift+"`) is an error. A
consequence: the `+` key itself cannot be used.

```csharp
    var modifiers = HotkeyModifiers.None;
    foreach (var part in parts[..^1])
    {
        if (!ModifierNames.TryGetValue(part, out var modifier))
        {
            error = $"unknown modifier '{part}' (use Ctrl, Alt, Shift or Win)";
            return false;
        }

        if (modifiers.HasFlag(modifier))
        {
            error = $"modifier '{part}' is repeated";
            return false;
        }

        modifiers |= modifier;
    }
```

Every part but the last must be a modifier: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows` (any case). A
repeated one (`Shift+Shift+X`, or `Ctrl+Control+X`) is refused.

```csharp
    if (!TryParseKey(parts[^1], out var code, out var name))
    {
        error = ModifierNames.ContainsKey(parts[^1])
            ? "the shortcut must end with a key, e.g. \"Shift+Win+X\""
            : $"unknown key '{parts[^1]}' (use A-Z, 0-9, F1-F24, PrintScreen, Space, arrows...)";
        return false;
    }

    var candidate = new Hotkey(modifiers, code, name);
    if (modifiers == HotkeyModifiers.None && !candidate.CanStandAlone)
    {
        error = "add at least one modifier (Ctrl, Alt, Shift or Win) so normal typing is not captured";
        return false;
    }

    hotkey = candidate;
    error = null;
    return true;
}
```

The last part must be a key. If it is a modifier (`Shift+Win`), the message says so specifically. A key with no
modifier is refused unless it "can stand alone":

```csharp
private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24
```

A global hotkey **swallows** the key for every other program. Registering plain `X` would make it impossible
to type an x anywhere. PrintScreen, Pause and F13–F24 (which most keyboards do not even have) are safe alone.
`F5` alone is refused (it is "refresh" everywhere).

`TryParseKey` maps the key name to a virtual-key code:

| Input | Code | Normalized name |
|---|---|---|
| one ASCII letter or digit | its uppercase character code (`'X'` = `0x58`, `'5'` = `0x35`) | the uppercase character |
| `F1`–`F24` | `0x70 + n - 1` (`F9` = `0x78`, `F13` = `0x7C`) | `F<n>` |
| `Space`, `PageUp`, `PageDown`, `End`, `Home`, `Left`, `Up`, `Right`, `Down`, `PrintScreen`/`PrtSc`, `Insert`, `Delete`, `Pause` | from the `NamedKeys` table | the table's name (`PrtSc` → `PrintScreen`) |

The trick for letters and digits: Win32 chose virtual-key codes `0x30`–`0x39` and `0x41`–`0x5A` to equal the
ASCII codes of `0`–`9` and `A`–`Z`, so `code = c` works.

`ToString()` rebuilds a canonical text in a fixed order (`Ctrl`, `Alt`, `Shift`, `Win`, key): `"win + shift +
x"` → `"Shift+Win+X"`, `"Alt+PrtSc"` → `"Alt+PrintScreen"`. The app shows this form.

## The `Tasks` mutex

One more named kernel object lives outside this folder: `TaskStore` (in
[`TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs)) opens the mutex
`EarshotPaths.KernelObjectName("Tasks")` around every write of a task file (`Update`, `UpdateMeeting`, `Move`).
The recorder and the app both write `tasks.json`, so each one reads, changes and writes the file while it owns
the mutex. It waits up to 30 seconds; if it does not get the mutex, it throws an `IOException` ("The task files are
busy") and writes nothing. An `AbandonedMutexException` (the other process died while writing) counts as owned:
the file is whole anyway, written aside first. Unlike `EngineControl`'s lock, this mutex is owned only for the
length of one write, on the calling thread. See [Task detection](core-task-detection.md#files-and-processes).

## AppPageRequest

File: [`AppPageRequest.cs`](../../../../src/Earshot.Core/Platform/AppPageRequest.cs)

> "Asks the Earshot app to show one of its pages (e.g. "tasks", from a tray balloon): the page is written to a
> small file the app reads when it opens or is brought to the front. A request older than a minute is ignored."
> (class comment)

The tray balloon of a task found during a meeting opens the app on its *Tasks* page. The recorder and the app are
two processes, and the app may already be open, so the recorder cannot pass an argument. It writes the page key to
a file instead:

| Member | What it does |
|---|---|
| `FilePath` | `EarshotPaths.LocalDir\open-page.txt` (so a copy with `EARSHOT_HOME` has its own) |
| `Write(page)` | Creates the folder and writes the key. An `IOException` or `UnauthorizedAccessException` is ignored: the app still opens, on its last page. |
| `Take()` | The page asked for, once: reads the file only if it was written less than a minute ago (`MaxAge`), deletes it either way, and returns the trimmed text or `null`. I/O errors give `null`. |

`TrayIcon.OpenApp(page)` calls `Write` and then opens the app (`Shell.Open`), which either starts it or, through
[`FrontWindow`](#frontwindow), brings the open window forward. The app calls `Take()` in two places: `ShowMain`
(when no `EARSHOT_APP_PAGE` is set) and `BringToFront`, then `Navigate(page)`. The one-minute limit keeps an old
request from moving the user to another page much later.

## Executables

File: [`Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs)

> "Earshot ships two programs side by side: the command line (earshot.exe), which also runs the recorder in the
> background, and the app (earshot-app.exe), a window over that same recorder for people who prefer not to use
> a terminal."

| Member | What it is / does |
|---|---|
| `CliFileName` | `"earshot.exe"` |
| `AppFileName` | `"earshot-app.exe"` |
| `CliVariable` | `"EARSHOT_CLI"`: overrides where the app looks for `earshot.exe` (development builds, tests) |
| `FindApp(cliPath = null)` | `earshot-app.exe` in the same folder as the CLI (or this process), if it exists |
| `FindCli(appPath = null)` | `EARSHOT_CLI` if it names an existing file (made absolute); else `earshot.exe` next to the app |
| `InstalledPath(processPath)` | the installed name of a program that may be running from an `.old` file |

`InstalledPath` exists because of how updates work (see [Updates](core-updates.md#swap)): the running file is
renamed to `earshot-app.exe.old` (or `.old2`, `.old3`...), and Windows then reports that name as the process
path.

```csharp
public static string InstalledPath(string processPath)
{
    var name = Path.GetFileName(processPath);
    var old = name.LastIndexOf(".exe.old", StringComparison.OrdinalIgnoreCase);
    return old > 0 && name[(old + ".exe.old".Length)..].All(char.IsAsciiDigit)
        ? Path.Combine(Path.GetDirectoryName(processPath) ?? "", name[..(old + ".exe".Length)])
        : processPath;
}
```

Find `.exe.old`; if everything after it is digits (possibly none), cut the name after `.exe`. So
`earshot-app.exe.old2` → `earshot-app.exe`, but `earshot-app.exe.older` stays as is (test
`AnUpdatedWindowFindsItsInstalledFile`). The app uses it to read the stamp of the *installed* file
(`AppUpdater.Stamp`) and to restart itself from the installed path, not from the `.old` it still runs from.

## Shell

File: [`Shell.cs`](../../../../src/Earshot.Core/Platform/Shell.cs)

"Opens files, folders and links with what Windows uses for them (for the app and the tray icon)." Commit
`295ebd1` ("the app and the tray icon open files and folders through one Shell") merged two copies of this code.

```csharp
public static void Open(string target)
{
    try
    {
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
    {
        Log.Warning($"Could not open '{target}': {ex.Message}");
    }
}
```

`UseShellExecute = true` means "do what a double-click in Explorer does" (`ShellExecuteEx`): a `.md` file opens
in the user's Markdown editor, a folder in Explorer, an `https://` URL in the browser. In .NET Core and later
the default is `false`, so it must be set. A missing file or an unassociated extension is logged, not thrown: a
click on "Open transcript" must never crash the tray icon (test `Opening_what_is_not_there_is_logged_not_thrown`).

| Method | What it does |
|---|---|
| `Reveal(file)` | Starts `explorer.exe /select, "<file>"`: opens the folder with the file selected. `ArgumentList` handles the quoting. |
| `OpenFolder(folder)` | Creates the folder if needed (so "Open transcripts folder" works before the first meeting), then `Open`s it |

> ⚠️ **Watch out.** `Open` passes `target` to the shell as is. Every caller passes a path Earshot built or a
> fixed URL (the providers' key pages, the About page links). Passing text from a transcript would let it
> start any program; no caller does that. Task detection opens its links with `AgentHandoff.Open`, not with
> `Shell`: the prompt is always encoded inside a `codex://`, `claude://` or user link that
> `AgentHandoff.LinkProblem` accepted (see [Task detection](core-task-detection.md#handing-a-task-over)).

## What if...?

| Situation | What happens |
|---|---|
| The recorder crashes or is killed | Windows closes its handles; the `Local\Earshot.Run` mutex disappears; `IsRunningElsewhere()` is `false` at once and a new recorder can start. |
| Two `earshot run --background` start at the same instant | `CreateMutexW` is atomic: exactly one gets `createdNew = true`; the other exits with code 1. |
| `earshot stop` when no recorder runs | `IsRunningElsewhere()` is false → "Earshot is not running.", exit code 0. |
| The recorder runs but its stop event is not there yet (very early in start-up) | `RequestStop()` returns `false`; `StopCommand` says "not running". The lock is taken before the listeners are registered, so the window is short. |
| A development copy with `EARSHOT_HOME` runs beside the installed one | All names carry the copy's suffix: separate lock, signals, window role, vault entries and startup value. |
| A second app window is opened | `TryClaim` fails (the mutex is owned), it sets `...Dashboard.Show` and exits; the first window comes to the front. |
| The app opens while a terminal dashboard is open | `RequestClose()` makes the dashboard give way; the app waits up to 5 s for the role. |
| The previous window crashed | `WaitOne` throws `AbandonedMutexException`; it is caught and the new window takes the role. |
| The Credential Manager is unavailable (policy, roaming profile issue) | `Read`/`Save`/`Remove` throw `Win32Exception` with a message; `TryHint` shows "no key". |
| `llama-server.exe` is running and Earshot is killed | The job's last handle closes; Windows terminates `llama-server.exe`. |
| The recorder and the app write `tasks.json` at the same moment | One waits on the `Tasks` mutex (up to 30 s); the other's change is never lost. |
| The user clicks a task balloon in the tray | `AppPageRequest.Write("tasks")`, then the app opens (or comes forward) and `Take()` moves it to the *Tasks* page. |
| `Screenshots.Hotkey` is `"F5"` | `TryParse` fails ("add at least one modifier"); `ConfigValidator` reports it when `Screenshots.Enabled`. |
| The user moves the install folder | The Run value still points to the old path; `IsEnabled` still says `true`; nothing starts at logon until it is enabled again. |

## Settings that affect this module

| Setting / variable | Used by | Effect |
|---|---|---|
| `Screenshots.Hotkey` | `Hotkey.TryParse` (via validator and `ScreenshotHotkey`) | The shortcut; restart-only |
| `TaskDetection.Hotkey` | `Hotkey.TryParse` (via validator and `GlobalHotkey`) | The "there is a task here" shortcut; live, registered only while `TaskDetection.Enabled` |
| `Details.Provider` | callers of `ApiKeyVault` | Which provider's key is read |
| `EARSHOT_HOME` | `EarshotPaths` → `EngineControl`, `FrontWindow`, `ApiKeyVault`, `StartupRegistration`, `TaskStore`, `AppPageRequest` | Per-copy names (and the folder of `open-page.txt`) |
| `EARSHOT_STARTUP_NAME` | `StartupRegistration` | Overrides the Run value name (tests) |
| `EARSHOT_CLI` | `Executables.FindCli` | Where the app finds `earshot.exe` |

No `EarshotOptions` key changes `EngineControl`, `FrontWindow`, `ChildProcessJob`, `Executables` or `Shell`.

## Tests

| Test class (file) | Test | What it proves |
|---|---|---|
| `StartupRegistrationTests` ([StartupRegistrationTests.cs](../../../../tests/Earshot.Tests/Platform/StartupRegistrationTests.cs)) | `The_installed_earshot_keeps_its_entry_and_a_copy_with_its_own_home_gets_another` | `"Earshot"` without a home; `Earshot.<hash>` with one, the same for the same folder in any case; `EARSHOT_STARTUP_NAME` wins. It tests `NameFor` only: it never writes to the registry. |
| `ShellTests` ([ShellTests.cs](../../../../tests/Earshot.Tests/Platform/ShellTests.cs)) | `Opening_what_is_not_there_is_logged_not_thrown` | a missing file does not throw |
| `FrontWindowTests` ([FrontWindowTests.cs](../../../../tests/Earshot.App.Tests/FrontWindowTests.cs)) | `OpeningAgainBringsTheOpenWindowForward` | a second claim fails and the first holder's `bringToFront` runs |
| | `TheAppCanAskTheDashboardToGiveWay` | `RequestClose` + a claim with a 5 s wait succeeds once the dashboard releases |
| | `WithoutAnOpenWindowNothingIsSignaled` | `AskToShow`/`RequestClose` return `false` with nobody listening |
| | `TheAppDoesNotCloseWhenAskedToGiveWay` | a holder without a close handler has no close event |
| `ExecutablesTests` ([ExecutablesTests.cs](../../../../tests/Earshot.App.Tests/ExecutablesTests.cs)) | `AnUpdatedWindowFindsItsInstalledFile` | `.old`, `.old2` → installed name; `.older` untouched |
| | `FindsTheOtherProgramNextToIt` | `FindApp`/`FindCli` find the sibling only when it exists |
| `ApiSettingsTests` ([ApiSettingsTests.cs](../../../../tests/Earshot.Tests/Details/ApiSettingsTests.cs)) | `The_vault_keeps_keys_in_the_credential_manager_apart_per_provider` | save (trimmed), read, hint `…WXYZ`, replace, remove — against the real Credential Manager with a test prefix |
| | `The_vault_refuses_what_is_not_a_key` | empty, short, spaces, non-ASCII, too long |
| | `A_copy_with_its_own_home_has_its_own_vault` | `InstanceName` with and without a home; `TargetOf` format |
| | `Removing_a_missing_key_from_a_vault_is_not_an_error` | `Remove` returns `false` |
| `HotkeyTests` ([ScreenshotTests.cs](../../../../tests/Earshot.Tests/Screenshots/ScreenshotTests.cs)) | `Parses_shortcuts` | 8 valid forms and their canonical `ToString` |
| | `Rejects_invalid_shortcuts` | `null`, `""`, `Shift+`, `Shift+Win`, `Hyper+X`, `Shift+Shift+X`, `Ctrl+Comma`, `X`, `F5`, `Ctrl+F25` |
| | `Validator_checks_the_shortcut_only_when_screenshots_are_enabled` | the rule is skipped when disabled |

`EngineControl` and `ChildProcessJob` have no unit tests of their own. `EngineControl` is exercised by
`CommandTests` ([`tests/Earshot.Tests/Cli/CommandTests.cs`](../../../../tests/Earshot.Tests/Cli/CommandTests.cs)),
which runs the real `earshot.exe` in a private `EARSHOT_HOME` through `CliRunner`:

| Test | What it proves here |
|---|---|
| `Control_commands_without_earshot_running_say_so_and_succeed` | `earshot skip --yes` and `earshot stop` with no recorder print "Earshot is not running." and exit 0 |
| `Moving_folders_waits_for_earshot_to_be_closed` | the test itself creates `new Mutex(true, EarshotPaths.KernelObjectName("Run", cli.Home))`, i.e. "another Earshot of this folder"; `models move`, `recordings move` and `gpu remove` then refuse with exit code 1. This also shows that the per-home name is what the CLI really uses. |
| `Startup_status_reads_its_own_registry_value` | `earshot startup status` in a copy with its own home and `EARSHOT_STARTUP_NAME` reads its own (absent) value: "disabled" |

See [Tests](../04-tests/01-tests.md) for how `CliRunner` works.

## Self-check

1. Why does `EngineControl` consider the recorder "running" when the mutex *exists*, rather than when it is
   *owned*?
   <details><summary>Answer</summary>Existence is easy to test from any process (<code>TryOpenExisting</code>)
   and disappears automatically when the holder process dies, because Windows closes its handles. Ownership is
   per thread, and the recorder's async code may release from another thread; existence avoids depending on
   that.</details>
2. Why does `FrontWindow` create a dedicated thread just to hold a mutex?
   <details><summary>Answer</summary>A mutex is owned by the thread that acquired it and must be released by
   that same thread. UI and async code move between threads, so one long-lived thread acquires the mutex,
   answers the show/close events and releases it.</details>
3. What would go wrong if `Signal` in `EngineControl` created the event (`new EventWaitHandle(..., name)`)
   instead of opening it?
   <details><summary>Answer</summary>It would always "succeed", even with no recorder, so <code>earshot
   stop</code> could not tell the user that nothing is running, and <code>earshot retry</code> would never
   fall back to doing the work itself.</details>
4. What does `ChildProcessJob` rely on to kill `llama-server.exe` when Earshot is killed from Task Manager?
   <details><summary>Answer</summary>The job is created with <code>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</code>
   and its handle is never closed by Earshot. When the process dies, Windows closes all its handles; the job's
   last handle goes away and Windows terminates every process in the job.</details>
5. Why is `F5` refused as a screenshot shortcut but `PrintScreen` accepted?
   <details><summary>Answer</summary>A registered global hotkey swallows the key everywhere. A key without a
   modifier is only allowed if it is not used in normal typing: PrintScreen, Pause and F13–F24. F5 is used by
   browsers and editors.</details>
6. Which Run value name does a copy started with `EARSHOT_HOME=D:\dev` write, and why?
   <details><summary>Answer</summary><code>Earshot.</code> followed by 16 hex digits from SHA-256 of
   <code>D:\DEV</code> (<code>EarshotPaths.InstanceName</code>). So enabling or disabling start-up in a test
   or development copy never replaces or removes the installed Earshot's <code>Earshot</code> value (commit
   <code>ffd3ac5</code>).</details>
7. After `ApiKeyVault.Save`, which copies of the key remain in Earshot's memory?
   <details><summary>Answer</summary>The UTF-8 byte array is zeroed and unpinned in <code>finally</code>. The
   original <code>string</code> (and its trimmed copy) remain until the garbage collector reuses that memory:
   .NET strings are immutable and cannot be wiped.</details>
