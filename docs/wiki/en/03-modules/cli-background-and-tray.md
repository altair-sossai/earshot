# CLI: background mode, tray icon and console infrastructure

[← CLI: Program and commands](cli-program-and-commands.md) · [Modules](README.md) · [Home](../README.md) · Next: [CLI: screenshots →](cli-screenshots.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folders: [`src/Earshot.Cli/Background`](../../../../src/Earshot.Cli/Background) and
[`src/Earshot.Cli/Infrastructure`](../../../../src/Earshot.Cli/Infrastructure)

```
src/Earshot.Cli/
├── Background/
│   ├── BackgroundMode.cs     ← starts "earshot run --background" hidden (CREATE_NO_WINDOW + EARSHOT_BACKGROUND=1)
│   └── TrayIcon.cs           ← notification-area icon: badges, tooltip, balloons, right-click menu
│                               (+ TrayActions, TrayMenuState, TrayBadge, TrayMemory, TrayNotice)
└── Infrastructure/
    ├── AfterUpdate.cs        ← removes "--after-update <pid>" from the arguments
    ├── ConsoleWindow.cs      ← Win32 console: QuickEdit off, close/logoff/shutdown handler, bring to front
    ├── CtrlCCancellation.cs  ← Ctrl+C as a CancellationTokenSource, one per open scope
    ├── Dashboard.cs          ← renders a StatusSnapshot as Spectre panels (state, queue, events)
    ├── DashboardWindow.cs    ← "one Earshot window": claim, give way to the app, reopen after an update
    ├── GlobalHotkey.cs       ← a global shortcut that runs an action (the task shortcut); see global-hotkeys.md
    ├── RestartRequest.cs     ← "install this update and restart after shutdown"
    ├── StaMessageLoop.cs     ← a thread with a Windows Forms message loop (tray, screenshot and task shortcuts)
    └── Ui.cs                 ← ✓ ✗ • ! messages, valid config, model downloads, progress bars, meters
```

Pieces outside these folders that take part:

| Piece | Role here |
|---|---|
| [`Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Creates the tray icon, the dashboard loop, the close handler; see [cli-program-and-commands.md](cli-program-and-commands.md#runcommand). |
| [`Program.cs`](../../../../src/Earshot.Cli/Program.cs) | Calls `ConsoleWindow.DisableQuickEdit`, `AfterUpdate.Strip`, reads `RestartRequest.Pending`. |
| [`Core/Platform/FrontWindow.cs`](../../../../src/Earshot.Core/Platform/FrontWindow.cs) | The kernel objects behind `DashboardWindow`, shared with the WPF app. |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | The recorder's lock and signals (`IsRunningElsewhere`, `ListenForStop`...). |
| [`Core/Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `StatusSnapshot` and `status.json`, read by the tray and the dashboard. |
| [`Core/Platform/Shell.cs`](../../../../src/Earshot.Core/Platform/Shell.cs), [`Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs) | Open a file/folder; find `earshot-app.exe` next to `earshot.exe`. |
| [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | The app's side of the one-window rule (`FrontWindow.RequestClose`, `TryClaim`), and the page asked for by a task balloon (`AppPageRequest.Take`). See [app-shell-and-services.md](app-shell-and-services.md). |
| [`Core/Platform/AppPageRequest.cs`](../../../../src/Earshot.Core/Platform/AppPageRequest.cs) | `open-page.txt` in the local data folder: the page a balloon click asks the app to show. |
| `Output.Notifications` | Balloons on or off (read live). |
| `TaskDetection.Notify` | Which task balloons `RunCommand` asks for (`each`, `quiet`, `off`). |
| Tests | [`TrayIconTests`](../../../../tests/Earshot.Tests/Cli/TrayIconTests.cs), [`StaMessageLoopTests`](../../../../tests/Earshot.Tests/Cli/StaMessageLoopTests.cs), [`CtrlCCancellationTests`](../../../../tests/Earshot.Tests/Cli/CtrlCCancellationTests.cs), [`DashboardWindowTests`](../../../../tests/Earshot.Tests/Cli/DashboardWindowTests.cs). |

## What it is for

Earshot records all day, so it must live **without a window**: a small icon near the clock, a tooltip that says
what it is doing, a red dot while recording, a balloon when a transcript is ready, a menu to pause or skip. That
is the background process and its tray icon.

But Earshot is also a console program. Running `earshot` in a terminal must show a live dashboard of that
invisible recorder; closing the dashboard must not stop recording; opening Earshot twice must not stack two
windows; the WPF app and the dashboard must not both be open. And the console itself has traps on Windows:
clicking in it can freeze the program (QuickEdit), closing it kills the program within seconds, Ctrl+C kills it at
once. This module holds the small pieces that deal with all that.

> 📖 **From scratch:** [Message loop and STA](../08-concepts/message-loop-and-sta.md),
> [Console and terminal](../08-concepts/console-and-terminal.md), [Named kernel objects](../08-concepts/named-kernel-objects.md),
> [Process and thread](../08-concepts/process-and-thread.md), [P/Invoke](../08-concepts/p-invoke.md) and
> [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md).

## How the processes fit together

```mermaid
sequenceDiagram
    participant U as User (Start menu / terminal)
    participant D as earshot (dashboard)
    participant R as earshot run --background (hidden)
    participant T as Tray thread (STA)
    participant F as status.json
    participant A as earshot-app.exe
    U->>D: earshot
    D->>R: BackgroundMode.Start() (CREATE_NO_WINDOW, EARSHOT_BACKGROUND=1)
    R->>R: EngineControl.TryAcquire() (Local\Earshot.Run)
    R->>T: TrayIcon.Start() → StaMessageLoop
    loop every second
        R->>F: StatusFile.Write(snapshot)
        T->>F: StatusFile.Read() → icon, tooltip, balloons
    end
    D->>D: DashboardWindow.TryClaim() (Local\Earshot.Dashboard)
    loop every 500 ms
        D->>F: StatusFile.Read() → Dashboard.Render
    end
    U->>A: opens the app
    A->>D: FrontWindow.RequestClose() (event ...Dashboard.Close)
    D-->>D: CloseRequested → leave, Release()
    A->>A: FrontWindow.TryClaim()
    U->>T: right-click → Exit Earshot
    T->>R: TrayActions.Exit → cts.Cancel()
    R->>F: StatusFile.Delete()
```

## BackgroundMode

[`BackgroundMode.cs`](../../../../src/Earshot.Cli/Background/BackgroundMode.cs), a static class.

```csharp
internal static class BackgroundMode
{
    public const string Variable = "EARSHOT_BACKGROUND";

    public static bool IsBackgroundProcess => Environment.GetEnvironmentVariable(Variable) == "1";

    public static bool Start()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        var info = CreateStartInfo(exe, ["run", "--background"]);
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("Could not start Earshot in the background.", ex);
            return false;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment[Variable] = "1";
        return info;
    }
}
```

Line by line:

- `Environment.ProcessPath`: the full path of the running `earshot.exe`. The background copy is the **same
  executable**, started again.
- `UseShellExecute = false`: start the process directly with `CreateProcess` (not through the Windows shell),
  which is required to set environment variables and `CreateNoWindow`.
- `CreateNoWindow = true`: the `CREATE_NO_WINDOW` flag. A console program normally gets a console window; with
  this flag it gets a console **without a window**. Nothing flashes on screen.
- `WorkingDirectory`: the install folder, not wherever the user's terminal was. A recorder that runs for weeks
  should not keep a random folder "in use" (Windows refuses to delete a folder that is some process's current
  directory).
- `ArgumentList.Add`: each argument is quoted correctly by .NET (no manual quoting of paths with spaces).
- `info.Environment[Variable] = "1"`: the child inherits the parent's environment **plus** this variable. That is
  how the child knows its role: `run --background` with the variable set means "be the recorder"; without it,
  "start a hidden copy". See [environment variables](../08-concepts/environment-variables.md).
- `using var process`: we do not wait for the child; disposing the `Process` object only closes our handle to
  it, the child keeps running.

Callers: `RunCommand` (default and `--background` paths) and, indirectly, the WPF app, which starts
`earshot.exe run --background` itself. `Program.cs` reads `IsBackgroundProcess` to restart a background recorder
hidden after an update.

## TrayIcon

[`TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs). Created by `RunCommand.RunEngineAsync` only
in `EngineHostMode.Tray`:

```csharp
using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
        () => cts.Cancel(),
        () => engine.RetryFailed(),
        () => engine.DiscardCurrent(),
        engine.Pause,
        engine.Resume)) : null;
```

The five delegates fill, in order, `TrayActions(Exit, RetryFailed, DiscardCurrent, Pause, Resume)`.

The tray never talks to the engine to *read* its state: it reads `status.json`, exactly like the dashboard and the
app. It only *calls* the engine for actions, through the `TrayActions` record. Everything it needs comes in as
delegates, which keeps it free of the engine type.

### Fields and constants

| Member | Meaning |
|---|---|
| `_status`, `_notifications`, `_actions` | The three delegates above. |
| `_loop` | `StaMessageLoop("Earshot tray", Run)`: the thread that owns every Windows Forms object of the tray. |
| `_icon` | The `NotifyIcon` (the actual tray icon). |
| `_idleIcon`, `_recordingIcon`, `_pausedIcon` | Pre-drawn icons. |
| `_transcribingIcons` | `Icon?[ProgressSteps + 1]` = 9 slots, drawn lazily, one per eighth of progress. |
| `_last` | `TrayMemory`: what the last status said, to detect what is *new*. |
| `_balloonFile` | The file a click on the current balloon opens (the transcript that is ready). |
| `_balloonPage` | The app page a click on the current balloon opens (`"tasks"` for a task balloon); wins over `_balloonFile`. |
| `BalloonMs = 5000` | How long a balloon asks to stay; Windows decides in the end. |
| `TooltipMax = 120` | Windows refuses a notification icon text of 128 characters or more (`NotifyIcon.Text` throws). |
| `IconSize = 32` | Badges are drawn on a 32×32 copy of the icon. |
| `BadgeHalo (15,15,17,17)`, `BadgeBounds (17,17,13,13)`, `ProgressBounds (19,19,9,9)`, `StartedDot (22,22,3,3)`, `PauseBars` | The badge geometry, in pixels, bottom-right corner. Commit `6d7a9ea` gave them names. |
| `ProgressSteps = 8` | Progress is shown in eighths. |

### Run: the tray's thread body

```csharp
private void Run()
{
    try
    {
        Application.EnableVisualStyles();
        _loop.CreateInvoker();

        _idleIcon = LoadAppIcon();
        _recordingIcon = WithRecordingDot(_idleIcon);
        _pausedIcon = WithPausedBadge(_idleIcon);

        var menu = BuildMenu();

        _icon = new NotifyIcon
        {
            Icon = _idleIcon,
            Text = "Earshot",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ShowStatus();
        _icon.BalloonTipClicked += (_, _) => OpenBalloonTarget();

        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => Refresh();
        timer.Start();

        _loop.Run();

        timer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
    }
    catch (Exception ex)
    {
        // The tray is a convenience: recording keeps working without it.
        Log.Error("Tray icon unavailable.", ex);
        _loop.Release();
    }
}
```

- This runs on the STA thread created by `StaMessageLoop`. **Every** Windows Forms object (icon, menu, timer)
  is created here, because a window belongs to the thread that created it and only that thread may touch it.
- `Application.EnableVisualStyles()`: the menu uses the current Windows theme instead of the Windows 95 look.
- `_loop.CreateInvoker()`: a hidden `Control` whose handle lets *other* threads post work to this one
  (`ShowWarning` and `ShowForPage` use it).
- `System.Windows.Forms.Timer` (not `System.Threading.Timer`): its `Tick` is a `WM_TIMER` message, so `Refresh`
  runs **on this thread**, where touching `_icon` is allowed.
- `_loop.Run()` blocks, pumping messages, until `Dispose`. After it returns, the icon is hidden and disposed:
  without `Visible = false` a "ghost" icon can stay in the tray until the mouse passes over it.
- `catch`: if anything fails (no shell, out of GDI handles...), the error is logged and `Release()` unblocks
  `Start()`. Recording is not affected.

### BuildMenu

```csharp
var menu = new ContextMenuStrip();
var show = new ToolStripMenuItem(Executables.FindApp() is null ? "Show status" : "Open Earshot", null, (_, _) => ShowStatus())
    { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
menu.Items.Add(show);
var last = new ToolStripMenuItem("Open last transcript", null, (_, _) => OpenLastTranscript());
menu.Items.Add(last);
menu.Items.Add(new ToolStripMenuItem("Open transcripts folder", null, (_, _) => OpenTranscripts()));
menu.Items.Add(new ToolStripSeparator());
var discard = new ToolStripMenuItem("Don't record this meeting", null, (_, _) => ConfirmDiscard());
var pause = new ToolStripMenuItem("Pause recording for 1 hour", null, (_, _) => Task.Run(() => _actions.Pause(TimeSpan.FromHours(1))));
var resume = new ToolStripMenuItem("Resume recording", null, (_, _) => Task.Run(_actions.Resume));
var retry = new ToolStripMenuItem("Retry failed transcriptions", null, (_, _) => Task.Run(_actions.RetryFailed));
menu.Items.AddRange([discard, pause, resume, retry]);
menu.Items.Add(new ToolStripSeparator());
menu.Items.Add(new ToolStripMenuItem("Exit Earshot", null, (_, _) => _actions.Exit()));
menu.Opening += (_, _) =>
{
    var status = _status();
    var items = MenuState(status);
    last.Enabled = items.OpenLast;
    discard.Visible = items.Discard;
    pause.Visible = items.Pause;
    resume.Visible = items.Resume;
    resume.Text = items.ResumeText;
    retry.Visible = items.Retry;
    retry.Text = items.RetryText;
};
```

- The first item is bold: by Windows convention the bold item is what a double-click does.
- It says "Open Earshot" when `earshot-app.exe` is installed next to `earshot.exe`, "Show status" otherwise.
- **Actions run on the thread pool** (`Task.Run`): pausing stops a recording and may take a moment; doing that on
  the tray thread would freeze the icon and the menu.
- `menu.Opening` recomputes the menu **each time it opens**, from a fresh status. The decision itself is the pure
  function `MenuState`, which tests call directly.

### MenuState and TrayMenuState

```csharp
internal static TrayMenuState MenuState(StatusSnapshot? status)
{
    var failed = status?.Failed?.Count ?? 0;
    var paused = status?.PausedUntil is not null;
    return new TrayMenuState(
        OpenLast: status is not null,
        Discard: status?.State == EngineState.Recording,
        Pause: status is not null && !paused,
        Resume: paused,
        ResumeText: status?.PausedUntil is { } until ? $"Resume recording (paused until {until:HH:mm})" : "Resume recording",
        Retry: failed > 0,
        RetryText: $"Retry failed transcriptions ({failed})");
}
```

`TrayMenuState` is a record of seven values: which items are enabled or visible, and two texts. "Don't record
this meeting" appears only while recording; "Pause" and "Resume" are exclusive; "Retry" shows the count.

### Refresh

```csharp
private void Refresh()
{
    if (_icon is null || _status() is not { } status)
    {
        return;
    }

    var look = Describe(status);
    _icon.Icon = look.Badge switch
    {
        TrayBadge.Recording => _recordingIcon,
        TrayBadge.Paused => _pausedIcon,
        TrayBadge.Transcribing => _transcribingIcons[look.Step] ??= WithTranscribingBadge(_idleIcon!, look.Step),
        _ => _idleIcon,
    };
    _icon.Text = Truncate(look.Text);

    if (_notifications())
    {
        foreach (var notice in Notices(_last, status))
        {
            Notify(notice.Title, notice.Text, notice.File, notice.Kind);
        }
    }

    _last = TrayMemory.Of(status);
}
```

Once a second: read the status, decide the look (`Describe`), set the icon and the tooltip, show the balloons
that the change calls for (`Notices`), and remember this status. `??=` draws a transcribing icon only the first
time that step is needed, then reuses it: at most 9 are ever drawn. Since the status is read from the file, a
missing file (`null`) leaves the icon as it was.

### Describe: icon and tooltip

```csharp
internal static (TrayBadge Badge, int Step, string Text) Describe(StatusSnapshot status)
{
    var transcribing = status.TranscribingSession is not null;
    var waiting = status.QueueLength > 0 ? $", +{status.QueueLength} waiting" : "";
    var transcribingText = transcribing
        ? $"transcribing {status.TranscribingProgress.ToString("P0", System.Globalization.CultureInfo.InvariantCulture)}{PhaseNote(status)}{waiting}"
        : status.QueueLength > 0 ? $"{status.QueueLength} meeting(s) waiting to be transcribed" : null;

    if (status.PausedUntil is { } pausedUntil && status.State != EngineState.Recording)
    {
        var text = $"Earshot - paused until {pausedUntil:HH:mm} (right-click to resume)";
        return (TrayBadge.Paused, 0, transcribingText is null ? text : $"{text}; {transcribingText}");
    }

    if (status.State == EngineState.Recording)
    {
        var text = $"Earshot - recording {status.CurrentApp} ({Durations.Short(status.RecordingElapsed)})";
        return (TrayBadge.Recording, 0, transcribingText is null ? text : $"{text}; {transcribingText}");
    }

    if (transcribingText is not null)
    {
        var step = transcribing ? (int)Math.Floor(Math.Clamp(status.TranscribingProgress, 0, 1) * ProgressSteps) : 0;
        return (TrayBadge.Transcribing, step, $"Earshot - {transcribingText}");
    }

    return (TrayBadge.None, 0, status.Failed is { Count: > 0 } failed
        ? $"Earshot - listening; {failed.Count} transcription(s) failed (right-click to retry)"
        : "Earshot - listening");
}
```

Priority: **paused** (when not recording) > **recording** > **transcribing** (also when meetings only wait) >
**idle**. The badge shows the most important thing, the tooltip mentions everything (`recording ms-teams (01:05);
transcribing 50%`). The step is `floor(progress × 8)` clamped to 0..8: 40 % is step 3 (three eighths), 120 % is
step 8. `PhaseNote` adds ` (identifying speakers)` while diarizing, read from the queue's first active entry
(older recorders without a queue get nothing).

### Badges: WithBadge, WithRecordingDot, WithPausedBadge, WithTranscribingBadge

```csharp
private static Icon WithBadge(Icon icon, Action<Graphics> badge)
{
    using var bitmap = new Bitmap(IconSize, IconSize);
    using (var g = Graphics.FromImage(bitmap))
    using (var sized = new Icon(icon, IconSize, IconSize))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawIcon(sized, new Rectangle(0, 0, IconSize, IconSize));
        g.FillEllipse(Brushes.White, BadgeHalo);
        badge(g);
    }

    return Icon.FromHandle(bitmap.GetHicon());
}
```

1. A 32×32 transparent bitmap; `new Icon(icon, 32, 32)` picks the 32-pixel image from the `.ico` (an icon file
   holds several sizes).
2. Antialiasing so the circles have smooth edges.
3. Draw the app icon, then a **white halo** (so the badge stands out on any icon colour), then the badge itself.
4. `bitmap.GetHicon()` converts to a Win32 icon handle; `Icon.FromHandle` wraps it.

| Badge | Drawing |
|---|---|
| Recording | Red circle `RGB(230,32,32)` in `BadgeBounds`. |
| Paused | Grey circle `RGB(120,120,120)` and two white bars. |
| Transcribing | Orange circle `RGB(240,120,0)` with a white pie of `360 × step / 8` degrees starting at the top (`-90°`); full circle at step 8; a 3-pixel white dot at step 0 "so the badge never looks empty". |

`LoadAppIcon` extracts the icon embedded in `earshot.exe` (`Icon.ExtractAssociatedIcon`, the `favicon.ico` set by
`<ApplicationIcon>` in the csproj) and falls back to Windows' generic application icon.

### Notices, TrayMemory and TrayNotice: balloons

```csharp
internal static IReadOnlyList<TrayNotice> Notices(TrayMemory previous, StatusSnapshot current)
{
    var notices = new List<TrayNotice>();
    if (current.State == EngineState.Recording && previous.State is not null and not EngineState.Recording)
    {
        notices.Add(new("Recording started", $"{current.CurrentApp} is using the microphone. Earshot is recording this meeting.", null, ToolTipIcon.Info));
    }

    if (current.LastTranscript is { } transcript && transcript != previous.Transcript && previous.State is not null)
    {
        notices.Add(new("Transcript ready", Path.GetFileName(transcript) + " (click to open)", transcript, ToolTipIcon.Info));
    }

    var failed = current.Failed?.Count ?? 0;
    if (failed > (previous.Failed ?? failed) && current.Failed is { Count: > 0 } list)
    {
        var meeting = list[^1];
        notices.Add(new("Transcription failed", $"The meeting of {meeting.StartedAt:dd/MM HH:mm} ({meeting.App}) could not be transcribed. Its audio is kept: right-click this icon and choose Retry.", null, ToolTipIcon.Error));
    }
    else if (current.LastError is { } error && error != previous.Error && previous.State is not null)
    {
        notices.Add(new("Earshot problem", error, null, ToolTipIcon.Warning));
    }

    return notices;
}
```

- `TrayMemory(State, Transcript, Error, Failed)` is a `readonly record struct` of the four things that matter.
  `default(TrayMemory)` has `State == null`: it stands for "the tray has not looked yet".
- **Edge detection, not level detection.** A balloon is shown when something *changes*: recording starts
  (previous state known and not recording), a different last transcript, more failures than before. At the very
  first look (`previous.State is null`) nothing is announced, so starting Earshot does not replay old news.
- A failure count that drops (a retry worked) says nothing; a failure replaces a generic "problem" balloon
  (`else if`), because a failed transcription usually also sets `LastError`.
- Balloons are returned in order; Windows shows them one after the other, a later one replacing an earlier one.
- `TrayNotice(Title, Text, File, Kind)` is the balloon; `Kind` is `ToolTipIcon.Info/Warning/Error`.

Commit `f1de999` ("CLI: the tray decides its balloons in a pure function") pulled this out of `Refresh` so it can
be tested without a tray.

### Notify, ShowWarning, ShowForPage and OpenBalloonTarget

| Method | Behaviour |
|---|---|
| `Notify(title, text, file, kind)` | Remembers `file` in `_balloonFile`, clears `_balloonPage`, and calls `ShowBalloonTip(5000, ...)`. Tray thread only. |
| `ShowWarning(title, text)` | **Any thread** (used by the screenshot and task shortcuts). Ignored when notifications are off or the invoker is not ready; otherwise `invoker.BeginInvoke(() => Notify(...))` posts it to the tray thread. Exceptions from a loop that is shutting down are swallowed. |
| `ShowForPage(title, text, page)` | **Any thread**, same guards as `ShowWarning`. Posts an `Info` balloon and then sets `_balloonPage = page` (after `Notify`, which cleared it). Used for the task balloons. |
| `OpenBalloonTarget()` | On balloon click: with a `_balloonPage`, `OpenApp(page)`; else opens `_balloonFile` if it still exists (`Shell.Open`, i.e. the default app for `.md`). |
| `OpenApp(page)` | `internal static`. `AppPageRequest.Write(page)` writes the page to `open-page.txt`, then `ShowStatus()` opens the app or brings it forward. The app takes the request (`AppPageRequest.Take`) when it starts or comes to the front, and shows that page; a request older than a minute is ignored. Without the app, the dashboard opens and the request ages out. |

The task balloons come from `RunCommand` (see [cli-program-and-commands.md](cli-program-and-commands.md#runengineasync-the-recorder-itself)),
not from `Notices`: they are events of the task detector, not changes in `status.json`.

| Balloon | When | With `TaskDetection.Notify` |
|---|---|---|
| "Task detected (12:34)", text = the task's title | `TaskDetector.Found`: a task was found during the meeting | `each` only |
| "Tasks from the meeting", "N task(s) detected in ..., waiting for you." | `TaskDetector.Finished`: the list was moved next to the transcript, and N > 0 tasks are still *New* | `each` and `quiet` |
| "Task marked", "Earshot will read what was said just before 12:34." | The task shortcut, with a meeting followed | any value |
| "Task not marked" (warning) | The task shortcut, with no meeting followed | any value (`ShowWarning`) |

All of them also need `Output.Notifications` and a tray (`run --background`). A click on any but the last opens the
app on its Tasks page.

### ShowStatus, ConfirmDiscard, OpenLastTranscript, OpenTranscripts, Truncate, Dispose

| Method | Behaviour |
|---|---|
| `ShowStatus()` | The app when installed, else `Shell.Open(earshot.exe)`, which opens a console running `earshot` = the dashboard. Either way the one-window rule brings an open window forward instead of a second one. |
| `ConfirmDiscard()` | A `MessageBox` (Yes/No, **No is the default button**: `MessageBoxDefaultButton.Button2`) naming the app and duration; on Yes, `DiscardCurrent` on the thread pool. A destructive action is never one click away. |
| `OpenLastTranscript()` | The status' last transcript if the file exists, else `RecentTranscripts.Latest(dir)`, else a warning balloon "No transcript yet". |
| `OpenTranscripts()` | `Shell.OpenFolder(status.TranscriptsDir)` (creates it if needed). |
| `Truncate(text)` | Keeps 120 characters, else 117 + `...`. |
| `Dispose()` | `_loop.Dispose()`: ends the message loop; `Run` then hides and disposes the icon. |

### TrayActions and TrayBadge

```csharp
internal sealed record TrayActions(Action Exit, Action RetryFailed, Action DiscardCurrent, Action<TimeSpan> Pause, Action Resume);

internal enum TrayBadge { None, Recording, Transcribing, Paused }
```

## StaMessageLoop

[`StaMessageLoop.cs`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs). The tray icon, the
screenshot shortcut and the task shortcut (`GlobalHotkey`) all need what any Windows GUI needs: a thread in the
**single-threaded apartment** (STA) that runs a **message loop**. Earshot's main thread is busy with async code and
is not STA, so each of them gets its own thread. Commit `6bd4874` extracted this class from the two copies of the
same code the first two had.

```csharp
internal sealed class StaMessageLoop : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private ApplicationContext? _context;

    public StaMessageLoop(string name, ThreadStart body)
    {
        _thread = new Thread(body) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public Control? Invoker { get; private set; }

    public void Start()
    {
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(10));
    }

    public Control CreateInvoker()
    {
        Invoker = new Control();
        Invoker.CreateControl();
        return Invoker;
    }

    public void Run()
    {
        _context = new ApplicationContext();
        _ready.Set();
        Application.Run(_context);
    }

    public void Release() => _ready.Set();

    public void Dispose()
    {
        try
        {
            if (Invoker is { IsHandleCreated: true } invoker && _context is { } context)
            {
                invoker.Invoke(context.ExitThread);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }

        _thread.Join(TimeSpan.FromSeconds(3));
        _ready.Dispose();
    }
}
```

| Line | Why |
|---|---|
| `IsBackground = true` | A background thread does not keep the process alive. If the recorder returns, the process can exit even if the loop is stuck. |
| `SetApartmentState(ApartmentState.STA)` | Must be called **before** `Start`. Windows Forms (and the shell's notification icon, clipboard, drag and drop, COM) require STA. |
| `_ready.Wait(10 s)` in `Start` | `Start` returns only when the body is in its loop (or gave up), so the caller knows the icon exists or the hotkey is registered. The 10 s cap prevents a stuck body from freezing start-up. |
| `CreateInvoker` | A `Control` with a real window handle on this thread. `Control.Invoke/BeginInvoke` from another thread posts a message to that window, so the delegate runs on the loop's thread. This is the standard WinForms way to marshal calls. |
| `Run` | `ApplicationContext` is a message loop with no main form; `Application.Run(context)` pumps messages until `context.ExitThread()`. `_ready.Set()` just before: the loop is about to run. |
| `Release` | For a body that fails or decides not to loop (hotkey already taken): `Start` stops waiting at once instead of after 10 s. |
| `Dispose` | `invoker.Invoke(context.ExitThread)` asks the loop **from its own thread** to end (ending a message loop from another thread is not allowed). Then wait up to 3 s for the thread. Errors if the loop is already gone are ignored. |

## AfterUpdate

```csharp
public static string[] Strip(string[] args, out int? previousProcessId)
{
    previousProcessId = null;
    var result = new List<string>(args.Length);
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] != UpdateService.AfterUpdateArgument)
        {
            result.Add(args[i]);
            continue;
        }

        previousProcessId = 0;
        if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
        {
            previousProcessId = pid;
            i++;
        }
    }

    return [.. result];
}
```

`--after-update` may appear anywhere (it is appended at the end by `UpdateService.Restart`, after the original
arguments). When found, the result is at least `0` (meaning "after an update, pid unknown") and the pid is consumed
if it parses. `CultureInfo.InvariantCulture`: a pid is digits, whatever the user's locale. The remaining arguments
go to Spectre.

## RestartRequest

```csharp
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
```

A one-slot mailbox between `RunCommand.UpdateLoopAsync` (sets it) and the end of `Program.cs` (reads it). A
static is fine: there is one recorder per process. `NewExecutable` is the downloaded file to install; a `null`
would mean "just restart". It got its own file in commit `efa30b8`.

## ConsoleWindow

[`ConsoleWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/ConsoleWindow.cs): three Win32 helpers through
[P/Invoke](../08-concepts/p-invoke.md) (`kernel32.dll`, `user32.dll`).

### DisableQuickEdit

```csharp
public static void DisableQuickEdit()
{
    var handle = GetStdHandle(StdInputHandle);
    if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
    {
        return;
    }

    SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
}
```

`StdInputHandle` is the constant `-10` (`STD_INPUT_HANDLE`). In the classic Windows console (conhost), *QuickEdit mode* lets you select text with the mouse. While a selection
is active, the console **stops reading the program's output**: any `Console.Write` blocks. For a live dashboard
(and the class comment says: "our UI thread") that means a frozen screen after a stray click. The method reads the
input mode, clears `ENABLE_QUICK_EDIT_MODE (0x40)` and sets `ENABLE_EXTENDED_FLAGS (0x80)`, which Windows requires
for the QuickEdit bit to be taken into account. When stdin is not a console (redirected), `GetConsoleMode` fails
and nothing happens. See [console and terminal](../08-concepts/console-and-terminal.md).

> ⚠️ **Watch out.** The console mode belongs to the console, not to the process. Earshot does not restore the
> previous mode when it exits, so in a classic console window QuickEdit stays off after any `earshot` command
> (Windows Terminal has its own selection and is not affected).

### OnClose

```csharp
// Kept alive for the lifetime of the process (the OS calls it from another thread).
private static HandlerRoutine? _closeHandler;

// ...

public static void OnClose(Action onClose)
{
    _closeHandler = controlType =>
    {
        // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
        if (controlType is 2 or 5 or 6)
        {
            onClose();
            return true;
        }

        return false;
    };
    SetConsoleCtrlHandler(_closeHandler, true);
}
```

- `SetConsoleCtrlHandler` registers a function Windows calls **on a new thread** when a console event arrives.
  For close/logoff/shutdown, Windows waits for the handler to return, but only a few seconds (about 5 s for a
  close), then kills the process. `RunCommand`'s handler cancels the recorder and waits up to 4 s for it to
  finalize the WAV files.
- `return true` = "handled". `false` for Ctrl+C (0) and Ctrl+Break (1) lets the next handler (.NET's, which
  raises `Console.CancelKeyPress`) deal with them.
- **Why a static field?** The delegate is converted to a native function pointer. If nothing in .NET kept a
  reference to the delegate, the garbage collector could free it while Windows still holds the pointer; the next
  console event would then crash the process. Storing it in a static field keeps it alive.

> ⚠️ **Watch out.** Microsoft's documentation of `SetConsoleCtrlHandler` says a process that loads `user32.dll` or
> `gdi32.dll` is treated as a GUI application and its handler is **not** called for logoff and shutdown. The tray
> recorder uses Windows Forms, so in practice the handler covers closing a console window (`run --foreground`);
> a shutdown during a meeting relies on Earshot's recovery of unfinished recordings at the next start
> (`RecoverUnfinished`, WAV header repair; see [core-pipeline.md](core-pipeline.md)).

### BringToFront

```csharp
public static void BringToFront()
{
    var console = GetConsoleWindow();
    if (console == IntPtr.Zero)
    {
        return;
    }

    var owner = GetWindow(console, 4); // GW_OWNER
    var window = owner != IntPtr.Zero ? owner : console;
    if (IsIconic(window))
    {
        ShowWindow(window, 9); // SW_RESTORE
    }

    SetForegroundWindow(window);
}
```

Called when another `earshot` asks this dashboard to come forward. In the classic console, `GetConsoleWindow`
is the visible window. In **Windows Terminal**, it is a hidden stand-in ("pseudo console window") whose *owner* is
the real terminal window, so the owner is the one raised. `IsIconic` = minimized; `SW_RESTORE` un-minimizes.
`SetForegroundWindow` only works if Windows allows this process to take the foreground; the process that asked
called `AllowSetForegroundWindow(ASFW_ANY)` first for exactly that reason (see `FrontWindow.Signal`).

## CtrlCCancellation

[`CtrlCCancellation.cs`](../../../../src/Earshot.Cli/Infrastructure/CtrlCCancellation.cs), created through
`Ui.CancelOnCtrlC(token)`.

By default Ctrl+C **kills** a .NET console program immediately. Earshot's long commands want "first Ctrl+C =
stop cleanly" (finalize the recording, keep the audio). .NET exposes this through `Console.CancelKeyPress`: a
handler that sets `e.Cancel = true` keeps the process alive.

```csharp
public sealed class CtrlCCancellation : CancellationTokenSource
{
    private static readonly Lock Gate = new();
    private static readonly List<CtrlCCancellation> Open = [];
    private static bool _hooked;

    private readonly CancellationTokenRegistration _link;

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
    private void CancelQuietly()
    {
        try
        {
            Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the lookup and the cancel: it no longer has anyone to stop.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (Gate)
            {
                Open.Remove(this);
            }

            _link.Dispose();
        }

        base.Dispose(disposing);
    }
}
```

How it works:

1. The class **is** a `CancellationTokenSource`, so callers use it like any other (`cts.Token`, `using`).
2. **One** process-wide `CancelKeyPress` handler, hooked the first time a scope is created (`_hooked`). Each scope
   adds itself to `Open`.
3. A press cancels **every open scope not cancelled yet** and tells .NET to keep the process alive
   (`e.Cancel |= true`) if it cancelled at least one. If all open scopes are already cancelled (the user pressed
   Ctrl+C a second time) or none is open, `Press` returns false, `e.Cancel` stays false and **the process ends**.
   That is the usual console contract: first press = polite stop, second press = hard stop.
4. `token.Register(...)` links an outer token: when it is cancelled, the scope is cancelled too (like
   `CreateLinkedTokenSource`). `static state => ...` avoids capturing `this` in a closure.
5. `Dispose` removes the scope from `Open`, so a finished scope no longer "takes" the key.

The reason for this design is in commit `5ad55f3`. Before, `Ui.CancelOnCtrlC` created a linked source and added
one more `CancelKeyPress` handler per call; handlers were never removed. In `earshot record`, the recording's
handler stayed registered during the transcription: when the user pressed Ctrl+C to stop the transcription, the
old handler (already cancelled, but still the one that answered) swallowed it. Now the recording's scope is
disposed after recording, and the next press reaches the transcription's scope.

```mermaid
sequenceDiagram
    participant U as User
    participant H as CancelKeyPress handler
    participant R as Recording scope
    participant T as Transcribing scope
    Note over R: open
    U->>H: Ctrl+C
    H->>R: Cancel() → recording stops
    Note over R: disposed (removed from Open)
    Note over T: open
    U->>H: Ctrl+C
    H->>T: Cancel() → transcription stops, audio kept
    U->>H: Ctrl+C
    H-->>U: no open scope → e.Cancel = false → process ends
```

## Ui

[`Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs), a static helper used by every command.

| Member | Behaviour |
|---|---|
| `Interactive` | `AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected`: a real console where questions can be answered. False in tests, pipes, the hidden recorder. |
| `Error(message)` | `[red]✗[/] message`; **the message is escaped** (`Markup.Escape`), so any text (paths, exception messages) is safe. |
| `Success`, `Info`, `Warning` | Same with `[green]✓[/]`, `[grey]•[/]`, `[yellow]![/]`. These four symbols are Earshot's whole vocabulary of feedback. |
| `RequireEarshotClosed(reason)` | True when no recorder runs; otherwise `✗ Close Earshot first (<reason>), then run this command again.` |
| `LoadValidConfig(store)` | `store.Load()` (an `InvalidOperationException` for broken JSON becomes `✗` + null), then `ConfigValidator.Validate`; prints `Invalid configuration (path):` and one `-` line per error. Null means "exit 1". |
| `EnsureModelsAsync(options, askFirst, token)` | See below. |
| `TaskProgress()` | A `Progress` display with description, bar, percentage, elapsed time (cleared when done). |
| `DownloadProgress()` | Description, bar, percentage, bytes downloaded, speed, time left; `AutoClear(false)` so it stays on screen. |
| `DownloadModelAsync(model, path, token)` | A download progress bar fed by `ModelDownloader.DownloadAsync`'s `(received, total)` callback; `MaxValue` is set once the total is known (starts at 1). |
| `Meter(level, width = 12)` | A level bar `█████░░░░░░░` from a 0..1 RMS level, using `sqrt(level)` so quiet speech still moves the bar (perceived loudness is not linear; see [RMS and decibels](../08-concepts/rms-and-decibels.md)). |
| `CancelOnCtrlC(token)` | `new CtrlCCancellation(token)`. |

`EnsureModelsAsync` makes sure what transcription needs is on disk:

1. **Whisper model** (`ModelRequirements.IsMissing(options, RequiredModel.Whisper)`): only a catalog model can be
   downloaded (a custom `Model.Path` that is missing is an error). With `askFirst` in an interactive console it
   asks `Model large-v3... (size) is not downloaded yet. Download it now?`; declining returns false.
2. **VAD model** (voice activity detection, when `Model.UseVad`): downloaded under a spinner; on a network error
   only a warning, because the code falls back to an energy-based detector. See
   [voice activity detection](../08-concepts/voice-activity-detection.md).
3. **Diarization models** (~32 MB) when diarization is used; failure is a warning ("speakers will not be told
   apart").

## Dashboard

[`Dashboard.cs`](../../../../src/Earshot.Cli/Infrastructure/Dashboard.cs) turns a `StatusSnapshot` into Spectre
*renderables* (objects that know how to draw themselves). It is pure: same status and `now` in, same drawing out.

```mermaid
flowchart TD
    S["StatusSnapshot?"] --> N{"null or stale?"}
    N -- yes --> P0["Panel: Earshot is not running + footer"]
    N -- no --> O["Overview panel (grid)"]
    O --> Q{"queue or recording?"}
    Q -- yes --> QP["Queue panel (table, one bar per meeting)"]
    Q -- no --> E["Events panel (last 8 log lines)"]
    QP --> E
    E --> FT["footer markup"]
```

### Render

```csharp
public static IRenderable Render(StatusSnapshot? status, string footer, DateTimeOffset now)
{
    if (status is null || status.IsStale(now))
    {
        return new Rows(
            new Panel(new Markup("[yellow]Earshot is not running.[/]\n[grey]Start it with 'earshot' or 'earshot run --background'.[/]"))
                .Header("[bold]Earshot[/]")
                .Border(BoxBorder.Rounded)
                .Expand(),
            new Markup(footer));
    }

    var queue = QueueOf(status);
    var parts = new List<IRenderable> { Overview(status, queue.Count) };
    if (queue.Count > 0 || status.State == EngineState.Recording)
    {
        parts.Add(QueuePanel(status, queue, now));
    }

    parts.Add(EventsPanel(status));
    parts.Add(new Markup(footer));
    return new Rows(parts);
}
```

`Rows` stacks renderables vertically; `Panel` draws a box with a header; `.Expand()` makes it as wide as the
console.

### Overview

A two-column `Grid` (label in grey, value): **State** (`● Recording ms-teams 12:34` in red, `● Listening` in green
with "(waiting for an app to use the microphone)" in mic-activity mode, `❚❚ Paused until 15:30`, `■ Stopped`,
`… Starting`), **Levels** while recording (`Me █████░░ Others ███░░░`), **Transcription** "idle, nothing waiting"
when the queue is empty, **Model** and language, **Transcripts** folder as a `[link]` (a clickable hyperlink in
terminals that support it), **Last** transcript (relative to the transcripts folder when inside it), **Error**,
**Failed** meetings with the `earshot retry` hint. The header shows version and trigger mode.

Every value that comes from outside (app name, paths, error messages, model name) goes through `Markup.Escape`.

### QueuePanel

A borderless `Table` with seven columns: icon, meeting (time + app), audio length, status, progress bar,
percentage, time left. Waiting entries are grey with an empty bar; the active one uses the phase colour
(`deepskyblue1` transcribing, `mediumpurple1` diarizing, `green` saving) and shows `step/steps` when there are
several phases. While recording, a last red row says "queued when the call ends". The header counts meetings and
how many wait.

### EventsPanel and EventColor

The last log lines with their time; errors red, warnings yellow, "transcript written" green, "session starting"
red, others white. `EngineEvents.IsTranscriptWritten/IsSessionStarting` recognize those messages; commit `fcd216b`
put the writing and recognizing of such log messages in one place in Core.

### Helpers

| Helper | Behaviour |
|---|---|
| `QueueOf(status)` | The published queue; for an **older recorder** (no `Queue` in its JSON) rebuilds one from `TranscribingSession` and `QueueLength`. A dashboard of a new version can show an old recorder during an update. |
| `Bar(value, color, width = 24)` | `━` repeated: filled part in the colour, the rest in `grey23`. |
| `Percent(value)` | `P0` in invariant culture with spaces removed (`40%`, not `40 %`). |
| `Left(left)` | `<1 min left`, `~12 min left` (up to 90 min), `~1.5 h left`. |
| `When(time, now)` | `HH:mm` today, `dd/MM HH:mm` another day. |
| `Relative(path, root)` | Path relative to the transcripts folder unless it is outside it. |

## DashboardWindow

[`DashboardWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/DashboardWindow.cs) is the CLI's face of
[`FrontWindow`](../../../../src/Earshot.Core/Platform/FrontWindow.cs) (Core). The rule (README, "The app and the
command line"): **one Earshot window at a time**, the app or the terminal dashboard.

| Member | Behaviour |
|---|---|
| `Name` | Kernel object base name, forwarded to `FrontWindow.Name` (`Local\Earshot.Dashboard`, suffixed for `EARSHOT_HOME`). Tests set a unique one. |
| `CloseRequested` | Event raised (on the holder thread) when the app asks the dashboard to close. |
| `TryClaim(wait)` | `FrontWindow.TryClaim(ConsoleWindow.BringToFront, () => CloseRequested?.Invoke(), wait)`. |
| `IsOutdated(recorderVersion)` | True when the recorder's version is newer than this process **and** the `earshot.exe` on disk (its `ProductVersion`) is at least that version, i.e. the update was installed in place. |
| `ReopenWithNewVersion()` | Releases the role and starts `earshot.exe` again with `UseShellExecute = true` (a new console window). |
| `Release()` | `FrontWindow.Release()`. |

### Inside FrontWindow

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

The key points (see [named kernel objects](../08-concepts/named-kernel-objects.md)):

- **Why a dedicated thread?** A mutex is owned by a *thread*, and only that thread can release it. The dashboard's
  code is `async` and may resume on any thread after an `await`. So one background thread takes the mutex, stays
  alive waiting on events, and releases the mutex itself. It also explains the test: a second `TryClaim` in the
  same process fails, because its new holder thread is not the owner.
- **`AbandonedMutexException`**: thrown when the previous owner thread ended without releasing (process killed,
  or a dashboard that handed over and exited). The wait still succeeded: the role is ours.
- **Three events.** `stop` (local, from `Release`), `...Dashboard.Show` (another Earshot wants this window to come
  forward) and `...Dashboard.Close` (the app wants the dashboard to give way). The app claims with
  `onCloseRequested: null`, so it never listens to `Close`: the app does not give way to a dashboard.
- **Losing the claim** sets the other window's `Show` event (`AskToShow`). `Signal` first calls
  `AllowSetForegroundWindow(ASFW_ANY)`: Windows only lets a process take the foreground if the foreground process
  allows it, and the process that just started (from the user's click) has that right to give.
- `wait`: 0 normally; 10 s for a handover after an update; the app waits 5 s after asking a dashboard to close.

## What if...?

| Situation | What happens |
|---|---|
| The shell (Explorer) is not running when the recorder starts | Creating the `NotifyIcon` may fail; it is logged ("Tray icon unavailable.") and recording continues without an icon. |
| `Output.Notifications` is false | `Refresh`, `ShowWarning` and `ShowForPage` skip balloons; icon and tooltip still update. |
| A task balloon is clicked but the app is not installed | `OpenApp` writes `open-page.txt` and `ShowStatus` opens the console dashboard; the request is ignored after a minute. |
| `status.json` cannot be read for a second | `_status()` returns null; the tray keeps its last look. |
| The tooltip would be 130 characters | Cut to 117 + `...` (Windows would throw at 128). |
| Two dashboards are opened at once | The second's `TryClaim` fails, it signals `Show` and exits; the first comes to the front. |
| The dashboard process is killed | Its holder thread dies without releasing: the next claimer gets `AbandonedMutexException` and takes the role. |
| The user opens the app while a dashboard is open | The app sets `Close`; the dashboard's `GiveWay` cancels its loop, it releases the mutex; the app's claim (waiting up to 5 s) succeeds. |
| Earshot updates itself while a dashboard is open | The new recorder reports a newer version; `IsOutdated` sees the new file on disk; the dashboard sets `EARSHOT_DASHBOARD_HANDOVER=1`, starts a new `earshot` and leaves; the new one waits up to 10 s for the role. |
| Ctrl+C in the dashboard | Cancels its scope: the dashboard ends, the recorder keeps recording (another process). |
| The console window of the dashboard is closed | Only the dashboard dies; no close handler is registered there. |

## Settings that affect this module

| Key | Default | Effect |
|---|---|---|
| `Output.Notifications` | `true` | Tray balloons (live: read through a delegate each second). |
| `TaskDetection.Notify` | `each` | Task balloons: `each` (one per task and the count at the end), `quiet` (only the count at the end), `off`. Read by `RunCommand` on each event. |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | What "Open transcripts folder" and the dashboard show (comes through the status). |
| `EARSHOT_HOME` | unset | Suffixes `Local\Earshot.Dashboard`, `.Run`, `.Stop`..., so a test or portable copy has its own window role and lock. |
| `EARSHOT_BACKGROUND` | set by Earshot | Marks the hidden recorder process. |
| `EARSHOT_DASHBOARD_HANDOVER` | set by Earshot | A dashboard reopening after an update waits for the role. |

## Tests

| Test | What it proves |
|---|---|
| `TrayIconTests.Shows_a_progress_badge_while_transcribing` | 40 % → step 3, 0 % → step 0, 120 % → step 8; tooltip `transcribing 40%`. |
| `TrayIconTests.Queued_meetings_keep_the_badge_and_are_counted` | Waiting meetings show the badge; `+1 waiting`. |
| `TrayIconTests.Recording_wins_over_transcribing_but_the_tooltip_mentions_both` | Badge priority and combined tooltip. |
| `TrayIconTests.Idle_shows_the_plain_icon`, `Tooltip_mentions_failed_transcriptions`, `Paused_icon_and_tooltip` | The other looks. |
| `TrayIconTests.Menu_offers_what_applies_to_the_current_state` | `MenuState` for recording, paused, and no status. |
| `TrayIconTests.A_long_tooltip_is_cut_to_what_windows_accepts` | 120 kept, 130 cut to 117 + `...`, always < 128. |
| `TrayIconTests.Badges_are_drawn_in_their_colors` | Reads pixels of the drawn icons: grey rim and white bar (paused), red dot, orange left half and white right half at step 4. |
| `TrayIconTests.Nothing_is_announced_about_what_was_already_so_when_the_tray_first_looks` | No balloon at the first look, and nothing twice. |
| `TrayIconTests.A_recording_that_starts_and_a_transcript_that_is_ready_are_announced_in_that_order` | Order, texts, the file a click opens. |
| `TrayIconTests.A_failed_transcription_is_announced_instead_of_a_new_problem` | Failure wins over problem; fewer failures are silent; a known problem is not repeated. |
| `StaMessageLoopTests.Runs_the_body_on_a_thread_of_its_own_until_disposed` | Named, background, STA thread; `Invoker.Invoke` runs on it; `Dispose` ends it. |
| `StaMessageLoopTests.A_body_that_gives_up_releases_start_at_once` | `Release` unblocks `Start` well before 10 s. |
| `StaMessageLoopTests.The_tray_icon_starts_and_goes_away` | A real `TrayIcon` starts and stops in under 5 s. |
| `CtrlCCancellationTests.A_scope_that_is_done_gives_the_key_to_the_next_one` | The `record` bug of `5ad55f3`. |
| `CtrlCCancellationTests.The_first_press_cancels_and_a_second_one_ends_the_process` | `Press()` true, then false. |
| `CtrlCCancellationTests.The_outer_token_cancels_it_too` | Linked token; an already-cancelled scope does not take the key. |
| `DashboardWindowTests.Only_one_dashboard_window_at_a_time` | Claim, second claim refused, release, claim again. |
| `DashboardWindowTests.An_older_recorder_never_makes_the_window_reopen` | `IsOutdated` false for an older or unparsable version. |
| `RunCommandTests.*` | `ShowLiveAsync`, see [cli-program-and-commands.md](cli-program-and-commands.md#tests). |

## Self-check

1. Why does the tray icon need a thread of its own, and why must that thread be STA?
   <details><summary>Answer</summary>Windows Forms windows (the hidden window behind the <code>NotifyIcon</code>, the menu, the timer) belong to the thread that created them and only receive events while that thread runs a message loop. Windows Forms and the shell objects it uses require a single-threaded apartment. The main thread is busy with async code and is not STA, so <code>StaMessageLoop</code> creates a dedicated STA thread running <code>Application.Run</code>.</details>
2. How does `ShowWarning`, called from a thread-pool thread, safely show a balloon?
   <details><summary>Answer</summary>It calls <code>BeginInvoke</code> on the loop's invoker control, which posts a message to that control's window; the tray thread's message loop then runs <code>Notify</code> on the tray thread.</details>
3. What is `TrayMemory` for, and what does `default(TrayMemory)` mean?
   <details><summary>Answer</summary>It remembers the state, last transcript, last error and failure count of the previous status, so <code>Notices</code> announces only changes. <code>default</code> has a null state: "the tray has not looked yet", so nothing is announced on the first look.</details>
4. Why does `ConsoleWindow` keep the handler delegate in a static field?
   <details><summary>Answer</summary>Windows keeps a native pointer to it. Without a managed reference the garbage collector could collect the delegate, and the next console event would call freed memory.</details>
5. What happens on the third Ctrl+C in `earshot record`?
   <details><summary>Answer</summary>The first cancels the recording scope, the second (after that scope was disposed) cancels the transcription scope; on the third there is no open, uncancelled scope, so <code>Press</code> returns false, <code>e.Cancel</code> stays false and .NET ends the process.</details>
6. Why does `FrontWindow` take its mutex on a dedicated thread?
   <details><summary>Answer</summary>A mutex is owned by the thread that acquired it and only that thread can release it; async UI code may continue on other threads. A dedicated holder thread acquires, waits for show/close/stop events, and releases.</details>
7. When does a dashboard reopen itself, and why does it check the file on disk?
   <details><summary>Answer</summary>When the recorder reports a newer version than the dashboard. It also checks that the <code>earshot.exe</code> on disk is at least that version, so it only restarts when starting the file really gives the new version (the update was installed in place).</details>
