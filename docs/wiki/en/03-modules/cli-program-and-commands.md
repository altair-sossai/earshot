# CLI: Program and commands

[← Core: shared helpers](core-shared.md) · [Modules](README.md) · [Home](../README.md) · Next: [CLI: background and tray →](cli-background-and-tray.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Cli`](../../../../src/Earshot.Cli) (the entry point) and [`src/Earshot.Cli/Commands`](../../../../src/Earshot.Cli/Commands)

```
src/Earshot.Cli/
├── Program.cs                 ← entry point: console setup, update clean-up, the command tree, exit code, restart after update
├── Earshot.Cli.csproj         ← earshot.exe: single file, trimming, ReadyToRun, the embedded SKILL.md
└── Commands/
    ├── RunCommand.cs          ← "earshot" / "run": dashboard, --background (tray recorder), --foreground
    ├── StopCommand.cs         ← "stop": signals the recorder and waits up to 15 s
    ├── ControlCommands.cs     ← "pause", "resume", "skip": the tray menu's actions for scripts
    ├── RecordCommand.cs       ← "record": record now (Enter / --seconds), then transcribe
    ├── TranscribeCommand.cs   ← "transcribe": an existing audio file, optional stretch and diarization
    ├── RetryCommand.cs        ← "retry": failed meetings again, through the recorder or here
    ├── StatusCommand.cs       ← "status": settings, pending sessions, recent transcripts
    ├── ConfigCommands.cs      ← "config" (wizard), "config show", "config set", "config path"
    ├── FolderMove.cs          ← shared flow of "models move" and "recordings move"
    ├── ModelsCommands.cs      ← "models list", "models download", "models move"
    ├── RecordingsCommands.cs  ← "recordings move", "recordings export"
    ├── DevicesCommand.cs      ← "devices": microphones and speakers
    ├── StartupCommands.cs     ← "startup enable | disable | status" (HKCU Run key)
    ├── UpdateCommand.cs       ← "update [--check]": GitHub Releases, self-replace
    ├── ConnectCommand.cs      ← "connect claude | codex | all [--remove]": agents search the meetings through MCP
    ├── CleanupCommand.cs      ← "cleanup [--dry-run] [--days N]": the retention policy by hand
    ├── SearchCommands.cs      ← "search" (with highlighting) and "mcp" (MCP server over stdio)
    ├── VoicesCommands.cs      ← "voices list | add | remove": people named by voice
    ├── VocabularyCommands.cs  ← "vocabulary list | add | remove": terms Whisper must spell exactly
    ├── GpuCommands.cs         ← "gpu status | install | remove": the optional CUDA runtime
    ├── DetailsCommands.cs     ← "details models | download | run | key": meeting details (local LLM or API)
    ├── TasksCommands.cs       ← "tasks replay": task detection tried on a recorded meeting, as if it were live
    └── SkillCommand.cs        ← "skill install": writes the embedded analyze-meeting skill for coding agents; "skill remove": takes it out
```

Pieces outside the folder that take part in the same feature:

| Piece | Role here |
|---|---|
| [`Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs) | The one place that prints `✓ ✗ • !`, loads a valid configuration, downloads missing models, builds progress bars and Ctrl+C scopes. See [cli-background-and-tray.md](cli-background-and-tray.md#ui). |
| [`Infrastructure/CtrlCCancellation.cs`](../../../../src/Earshot.Cli/Infrastructure/CtrlCCancellation.cs) | Turns Ctrl+C into a `CancellationToken` for long commands. |
| [`Infrastructure/AfterUpdate.cs`](../../../../src/Earshot.Cli/Infrastructure/AfterUpdate.cs), [`RestartRequest.cs`](../../../../src/Earshot.Cli/Infrastructure/RestartRequest.cs) | Read by `Program.cs` around a self-update. |
| [`Background/BackgroundMode.cs`](../../../../src/Earshot.Cli/Background/BackgroundMode.cs), [`TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Used by `RunCommand`. |
| [`Screenshots/ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs) | Started by `run` and `record`. See [cli-screenshots.md](cli-screenshots.md). |
| [`Infrastructure/GlobalHotkey.cs`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | The task shortcut (`TaskDetection.Hotkey`), started by `run` only while task detection is on. See [global hotkeys](../08-concepts/global-hotkeys.md). |
| [`Core/TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs), [`TaskReplay.cs`](../../../../src/Earshot.Core/TaskDetection/TaskReplay.cs) | The engine's companion created by `run`, and the replay behind `tasks replay`. See [core-task-detection.md](core-task-detection.md). |
| [`Core/Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs) | A recorded meeting played as the meeting being recorded, in a test copy only (`EARSHOT_REPLAY`). |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | The single-recorder lock and the stop/retry/pause/skip signals. See [core-platform.md](core-platform.md). |
| [`Core/Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `status.json`, how other processes see the recorder. |
| [`Core/Configuration/ConfigStore.cs`](../../../../src/Earshot.Core/Configuration/ConfigStore.cs), `ConfigValidator`, `ConfigPath`, `LiveConfig` | Settings read and written by almost every command. See [core-configuration.md](core-configuration.md). |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | Spectre.Console and Spectre.Console.Cli `0.57.2`. |
| [`tests/Earshot.Tests/Cli/*`](../../../../tests/Earshot.Tests/Cli), [`Support/CliRunner.cs`](../../../../tests/Earshot.Tests/Support/CliRunner.cs) | Tests, some of which run the real `earshot.exe` in a folder of its own. |

## What it is for

`earshot.exe` is the program that really does the work: it records, transcribes, and also answers about 40 small
commands (`earshot status`, `earshot config set ...`, `earshot skip`...). The Earshot app (`earshot-app.exe`) is
only a window over the same recorder.

So this module has two jobs:

1. **Parse the command line** into "which command, with which options", check the input, run the command and
   turn the result into an *exit code* (0 = it worked, 1 = it did not) that scripts can test.
2. **Be the recorder's host.** The default command, `run`, starts the long-lived recorder (detection, recording,
   transcription, updates, retention), in one of three shapes: invisible with a tray icon, inside the console,
   or as a dashboard that only *shows* a recorder running in another process.

Every other command is short: it reads `config.json`, calls a class of `Earshot.Core`, prints a few lines and
exits. Commands that touch the running recorder never call it directly: they send it a *signal* through a named
kernel event (`EngineControl`), because the recorder is another process.

> 📖 **From scratch:** [Console apps with Spectre](../02-fundamentals/09-console-apps-with-spectre.md),
> [Console and terminal](../08-concepts/console-and-terminal.md), [Named kernel objects](../08-concepts/named-kernel-objects.md),
> [Inter-process communication](../08-concepts/inter-process-communication.md) and
> [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md).

## The flow of one command

```mermaid
flowchart TD
    A["earshot.exe args"] --> B["Program.cs: UTF-8, QuickEdit off, title, Log.Prune"]
    B --> C{"--after-update pid?"}
    C -- yes --> D["CleanUpAfterUpdate(pid)"]
    C -- no --> E["CleanUpOldVersion()"]
    D --> F["CommandApp.RunAsync(args)"]
    E --> F
    F --> G{"parse (strict)"}
    G -- "unknown option" --> X["CommandParseException → ✗ message, exit 1"]
    G --> H["Settings.Validate()"]
    H -- "Error(...)" --> Y["CommandRuntimeException → ✗ message, exit 1"]
    H --> I["Command.Execute / ExecuteAsync"]
    I -- "returns 0 / 1" --> J["finally: EngineControl.Release()"]
    I -- "other exception" --> Z["Log.Error + ✗ message, exit 1"]
    J --> K{"RestartRequest.Pending?"}
    K -- yes --> L["Install update, Restart same args"]
    K -- no --> M["return exit code"]
    L --> M
```

And the three shapes of `run`:

```mermaid
flowchart TD
    R["earshot run ..."] --> Q{"--background / --minimized?"}
    Q -- yes --> Q1{"EARSHOT_BACKGROUND=1?"}
    Q1 -- yes --> T["RunEngineAsync(Tray): recorder + tray icon"]
    Q1 -- no --> Q2{"recorder running elsewhere?"}
    Q2 -- yes --> OK["exit 0"]
    Q2 -- no --> BG["BackgroundMode.Start(): hidden copy, exit"]
    Q -- no --> F{"--foreground or not interactive?"}
    F -- yes --> LC["RunEngineAsync(LiveConsole or Console)"]
    F -- no --> D1["wizard if no config, models, start background recorder"]
    D1 --> D2{"DashboardWindow.TryClaim?"}
    D2 -- no --> D3["other window brought to front, exit 0"]
    D2 -- yes --> D4["DashboardAsync: draw status.json twice a second"]
```

## Program

[`Program.cs`](../../../../src/Earshot.Cli/Program.cs) uses C# *top-level statements*: there is no `Main` method
written out, the compiler makes one. It runs for **every** command, so everything here must be cheap.

### Console setup (lines 12–15)

```csharp
Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
Log.Prune();
```

| Line | What and why |
|---|---|
| `OutputEncoding = UTF8 (no BOM)` | The output contains `✓ ✗ • ● ━ █` and Portuguese text. Without UTF-8 the console's old code page (often 850 or 437) would print `?`. `false` means "no byte-order mark", so redirected output (`earshot status > file.txt`) does not start with three invisible bytes. |
| `DisableQuickEdit()` | In the classic console, clicking in the window enters "QuickEdit" selection mode, which **freezes every write** to the console until you press a key. The dashboard would stop updating. See [ConsoleWindow](cli-background-and-tray.md#consolewindow). |
| `Console.Title` | The window title shows the version; the dashboard later changes it to `● REC 12:34 - Earshot` while recording. |
| `Log.Prune()` | Deletes log files older than 14 days (`keepDays = 14` in `Log.Prune`). Done on every start, so even a machine that only runs `earshot status` keeps its log folder small. |

### Clean-up after a self-update (lines 17–27)

```csharp
var arguments = AfterUpdate.Strip(args, out var previousProcessId);
if (previousProcessId is not null)
{
    new UpdateService().CleanUpAfterUpdate(previousProcessId);
    Log.Info($"Updated to {AppInfo.Version}.");
}
else
{
    new UpdateService().CleanUpOldVersion();
}
```

When the recorder installs an update, it starts the **new** executable with the same arguments plus
`--after-update <pid>` (see `UpdateService.Restart` in [core-updates.md](core-updates.md)). `AfterUpdate.Strip`
removes those two tokens so Spectre never sees them (strict parsing would reject an unknown option), and returns
the old process id. The new process then waits for the old one to exit and deletes the `earshot.exe.old` file the
swap left behind. On a normal start it still tries to delete leftovers (`CleanUpOldVersion`), because an earlier
clean-up may have failed while the old file was in use.

### The command tree (lines 29–192)

```csharp
var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    config.SetApplicationVersion(AppInfo.Version);
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    config.SetExceptionHandler((ex, _) =>
    {
        // ... (shown below)
    });

    config.AddCommand<RunCommand>("run")
        .WithDescription("Record + transcribe meetings automatically in the background (tray icon) and show the dashboard (default).")
        .WithExample("run")
        // ...
    config.AddBranch("config", branch =>
    {
        branch.SetDescription("Show or change the configuration.");
        branch.SetDefaultCommand<ConfigWizardCommand>();
        branch.AddCommand<ConfigWizardCommand>("wizard").WithDescription("Interactive setup (default).");
        // ...
    });
    // ...
});
```

- `SetDefaultCommand<RunCommand>()`: `earshot` with no arguments runs `run`. That is what the Start menu shortcut
  and a double-click do.
- `AddCommand<T>("name")` registers a leaf command; `AddBranch("name", ...)` a group (`config`, `voices`,
  `models`, `recordings`, `startup`, `skill`, `vocabulary`, `gpu`, `details`, `tasks`). Most branches have their own
  default command, so `earshot config` is the wizard, `earshot voices` lists voices, `earshot gpu` shows the GPU
  status and `earshot skill` installs the skill (`recordings` and `tasks` have none).
- `WithDescription` and `WithExample` only feed the generated help (`earshot --help`, `earshot models --help`).
- `SetApplicationVersion` makes `earshot --version` print `AppInfo.Version`.

The full list of commands, branches and their defaults:

| Command | Class | Default of |
|---|---|---|
| `run` | `RunCommand` | the app (`earshot`) |
| `stop` | `StopCommand` | |
| `record` | `RecordCommand` | |
| `transcribe` | `TranscribeCommand` | |
| `config wizard / show / set / path` | `ConfigWizardCommand`, `ConfigShowCommand`, `ConfigSetCommand`, `ConfigPathCommand` | `config` → wizard |
| `search` | `SearchCommand` | |
| `mcp` | `McpCommand` | |
| `voices list / add / remove` | `VoicesListCommand`, `VoicesAddCommand`, `VoicesRemoveCommand` | `voices` → list |
| `devices` | `DevicesCommand` | |
| `models list / download / move` | `ModelsListCommand`, `ModelsDownloadCommand`, `ModelsMoveCommand` | `models` → list |
| `recordings move / export` | `RecordingsMoveCommand`, `RecordingsExportCommand` | (no default) |
| `startup enable / disable / status` | `StartupEnableCommand`, `StartupDisableCommand`, `StartupStatusCommand` | `startup` → status |
| `update` | `UpdateCommand` | |
| `connect` | `ConnectCommand` | |
| `skill install` | `SkillInstallCommand` | `skill` → install |
| `skill remove` | `SkillRemoveCommand` | `skill` → remove |
| `vocabulary list / add / remove` | `VocabularyListCommand`, `VocabularyAddCommand`, `VocabularyRemoveCommand` | `vocabulary` → list |
| `gpu status / install / remove` | `GpuStatusCommand`, `GpuInstallCommand`, `GpuRemoveCommand` | `gpu` → status |
| `details models / download / run / key` | `DetailsModelsCommand`, `DetailsDownloadCommand`, `DetailsRunCommand`, `DetailsKeyCommand` | `details` → models |
| `tasks replay` | `TasksReplayCommand` | (no default) |
| `cleanup` | `CleanupCommand` | |
| `status` | `StatusCommand` | |
| `pause`, `resume`, `skip` | `PauseCommand`, `ResumeCommand`, `SkipCommand` | |
| `retry` | `RetryCommand` | |

### The unknown-option rule (`UseStrictParsing`)

By default, Spectre.Console.Cli does not fail on an option it does not know: it puts it aside in
`CommandContext.Remaining` and runs the command anyway. For most commands that is harmless. For `cleanup` it was
not: `earshot cleanup --dryrun` (a typo of `--dry-run`) ran a **real** clean-up and deleted files. Commit
`95406e0` ("CLI: an unknown option stops the command instead of being ignored, so 'cleanup --dryrun' no longer
deletes for real") turned on `config.UseStrictParsing()`. Now the parser throws a `CommandParseException`
(`Unknown option 'dryrun'`), the exception handler prints it and the exit code is 1. The test
`A_mistyped_option_stops_the_command_instead_of_being_ignored` creates an old transcript, runs
`cleanup --dryrun`, and checks that the file still exists.

> ⚠️ **Watch out.** Strict parsing only concerns *options*. Commands with a variadic argument
> (`search <query>`, `vocabulary add <TERMS>`, `details run [transcripts]`) still take several words: the same test
> checks that `earshot search deploy budget` is one query of two words.

### The exception handler and the "✗" rule

```csharp
config.SetExceptionHandler((ex, _) =>
{
    // Wrong input (an unknown option, a value a command refuses) is the user's to fix, not an error of Earshot's.
    if (ex is not CommandParseException and not CommandRuntimeException)
    {
        Log.Error("Unhandled error.", ex);
        Log.Exception("Unhandled error details:", ex);
    }

    Ui.Error(ex.Message);
    return 1;
});
```

Spectre calls this for any exception thrown while parsing, validating or executing. Three kinds reach it:

| Exception | Comes from | Logged? |
|---|---|---|
| `CommandParseException` | The parser: unknown option, missing required argument, a value that is not an `int`... | No |
| `CommandRuntimeException` | A `Validate()` that returned `ValidationResult.Error(...)`, e.g. `--days must be at least 1.` | No |
| anything else | A real failure inside a command (I/O error, a bug) | Yes, with the stack trace |

Before commit `b66799f` ("CLI: wrong input is reported with the same "✗" as every other error, and is no longer
logged as an unhandled error") every exception was printed as `Error: ...` and logged as an "Unhandled error",
so a typo filled the log with stack traces. Now every error the user sees starts with the same `✗` that
`Ui.Error` prints everywhere else, and only real failures go to the log. The test
`Wrong_input_is_reported_like_every_other_error` checks both cases (`cleanup --days 0` and `transcribe` of a
missing file) and that the old `Error:` prefix is gone.

### Running, releasing and restarting (lines 194–217)

```csharp
int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}

if (RestartRequest.Pending is { } restart)
{
    var updater = new UpdateService();
    if (restart.NewExecutable is not null)
    {
        Log.Info($"Update install result: {updater.Install(restart.NewExecutable)}.");
    }

    updater.Restart(arguments, BackgroundMode.IsBackgroundProcess
        ? new Dictionary<string, string> { [BackgroundMode.Variable] = "1" }
        : null);
}

return exitCode;
```

1. `app.RunAsync(arguments)` parses and runs one command and returns its `int`. **No `CancellationToken` is
   passed**, so the token every command receives is `CancellationToken.None`. Spectre.Console.Cli itself never
   listens to Ctrl+C (its assembly has no reference to `Console.CancelKeyPress`); Earshot does that with
   [`CtrlCCancellation`](cli-background-and-tray.md#ctrlccancellation).
2. `EngineControl.Release()` in `finally`: commands that took the recorder's lock (`run`, `record`, `retry`)
   release it here, even after an exception. If the process dies, Windows frees the mutex anyway (see
   [named kernel objects](../08-concepts/named-kernel-objects.md)).
3. `RestartRequest.Pending` is set only by `RunCommand.UpdateLoopAsync` when an update was downloaded and the
   recorder is idle. The swap of the executables happens **after** the command returned, so no audio file is
   open any more. The new process gets the same arguments; a background recorder (`EARSHOT_BACKGROUND=1`) is
   restarted hidden, with that variable set again.
4. `return exitCode;` becomes the process exit code (`$LASTEXITCODE` in PowerShell, `%ERRORLEVEL%` in cmd).

## Exit codes at a glance

Earshot uses only **0** and **1**. The rule, made explicit by commit `99cdf06` ("Skip: with Earshot not running
it exits 0 like stop does, since nothing is being recorded"): **0 when what was asked now holds**, even if
nothing had to be done; **1 when it does not**, or the input was wrong.

| Situation | Exit |
|---|---|
| `stop` / `skip` with Earshot not running ("nothing is recorded" holds) | 0 |
| `resume` when not paused, `retry` with no failed meeting, `cleanup` with `Retention.Days` and `TaskDetection.KeepDays` both 0 | 0 |
| `run --background` when a recorder already runs | 0 |
| A second `earshot` when a window is already open (it is brought to the front) | 0 |
| Unknown option, failed `Validate()`, unhandled exception | 1 |
| Invalid configuration (`Ui.LoadValidConfig` returned null) | 1 |
| `stop` when the recorder is still finishing after 15 s | 1 |
| `skip` without `--yes` and without an interactive console | 1 |
| `record` / `run --foreground` when another recorder holds the lock | 1 |
| Ctrl+C during `record`'s transcription, `retry` or `details run` | 1 |
| `connect claude` when Claude is not on this computer, or any place that could not be changed (`connect all` only skips who is not there) | 1 |
| `voices remove` of an unknown name | 1 |

## RunSettings

```csharp
public sealed class RunSettings : CommandSettings
{
    [CommandOption("-b|--background")]
    [Description("Run without a window, as an icon in the notification area (used when starting with Windows).")]
    public bool Background { get; init; }

    [CommandOption("-m|--minimized")]
    [Description("Same as --background (kept for compatibility).")]
    public bool Minimized { get; init; }

    [CommandOption("--foreground")]
    [Description("Record inside this console window instead (closing it stops recording).")]
    public bool Foreground { get; init; }
}
```

Three flags (a `bool` option with no `<VALUE>` is a *flag*). `--minimized` is an old name of `--background`,
kept so start-up entries written by early versions still work.

## EngineHostMode

```csharp
internal enum EngineHostMode { Tray, Console, LiveConsole }
```

| Value | When | What is shown |
|---|---|---|
| `Tray` | `run --background` inside the hidden process | Nothing in a console; a tray icon. |
| `Console` | `run` with output redirected (not interactive) | One line (`Earshot x running (MicActivity). Press Ctrl+C to stop.`), then only the log. |
| `LiveConsole` | `run --foreground` in a real console | The live dashboard, redrawn twice a second, with "Ctrl+C to stop". |

## RunCommand

[`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) is the biggest command. It derives from
`AsyncCommand<RunSettings>`. State: two constants, one `TimeSpan` and a queue of the latest log lines:

| Member | Value | Purpose |
|---|---|---|
| `EventLines` | 8 | How many recent log lines the status (and the dashboard's Events panel) carries. |
| `DashboardHandoverVariable` | `"EARSHOT_DASHBOARD_HANDOVER"` | Set when a dashboard reopens itself as a newer version, so the new one waits for the old one to let go. |
| `FirstUpdateCheckDelay` | 1 minute | The first update check waits, so start-up (at logon) is not slowed down. |
| `_events` | `ConcurrentQueue<LogEntry>` | Filled from `Log.Written`, which can fire on any thread; hence a concurrent queue. |

### ExecuteAsync: choosing the shape

```csharp
if (settings.Background || settings.Minimized)
{
    if (BackgroundMode.IsBackgroundProcess)
    {
        return await RunEngineAsync(EngineHostMode.Tray, cancellationToken);
    }

    if (EngineControl.IsRunningElsewhere())
    {
        return 0;
    }

    EnsureConfigExists(interactive: false);
    return BackgroundMode.Start() ? 0 : 1;
}
```

`earshot.exe` is a **console** program (`<OutputType>Exe</OutputType>`), so Windows gives it a console window
whenever it is not started from one. At logon, the `HKCU\...\Run` entry `"earshot.exe" run --background` would
open a black window. So `--background` has two steps:

1. The first process (with a console window) checks that no recorder runs, writes a default `config.json` if
   there is none (never asks questions: nobody is watching at logon), and starts a **copy of itself** with
   `CREATE_NO_WINDOW` and `EARSHOT_BACKGROUND=1` ([`BackgroundMode.Start`](cli-background-and-tray.md#backgroundmode)).
   Then it exits, and its window disappears.
2. The copy sees `EARSHOT_BACKGROUND=1` and becomes the recorder with a tray icon (`EngineHostMode.Tray`).

```csharp
if (settings.Foreground || !Ui.Interactive)
{
    return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
}
```

`--foreground`, or any run where the output is not a real interactive console (a pipe, a service wrapper, the
tests), records **in this process**, "like a classic CLI".

Everything after that is the **interactive default**: the dashboard.

```csharp
EnsureConfigExists(interactive: true);
var options = Ui.LoadValidConfig(new ConfigStore());
if (options is null)
{
    return 1;
}

using var cts = Ui.CancelOnCtrlC(cancellationToken);
if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
{
    Ui.Error("A Whisper model is required. Run 'earshot models download'.");
    return 1;
}
```

On the very first run there is no `config.json`: the user is welcomed and goes through the
[wizard](#configwizardcommand). Then the configuration is validated and the Whisper model (about 1 GB) is
downloaded *here*, in the window, with a progress bar and a "Download it now?" question. Doing it before
starting the hidden recorder matters: a hidden process cannot ask anything, and a recorder without a model
would fail on its first meeting.

```csharp
if (!EngineControl.IsRunningElsewhere())
{
    Ui.Info("Starting Earshot in the background...");
    if (!BackgroundMode.Start() || !EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20)))
    {
        Ui.Error("Earshot could not start in the background. Try 'earshot run --foreground' and check the logs.");
        return 1;
    }
}
```

The recorder always runs in its own hidden process, never in the dashboard's. `WaitUntilRunning` polls every
200 ms (up to 20 s) until the new process holds the `Local\Earshot.Run` mutex.

```csharp
var handover = Environment.GetEnvironmentVariable(DashboardHandoverVariable) == "1";
if (!DashboardWindow.TryClaim(handover ? TimeSpan.FromSeconds(10) : TimeSpan.Zero))
{
    Ui.Info("Earshot is already open in another window (the Earshot app or a dashboard): it was brought to the front.");
    return 0;
}
```

**One window at a time.** `DashboardWindow.TryClaim` takes a named mutex shared with the WPF app. If another
Earshot window (a dashboard, or the app) holds it, that window is asked to come to the front and this process
exits with 0. A dashboard that reopens itself after an update waits up to 10 s, because the old one is still
closing. See [DashboardWindow](cli-background-and-tray.md#dashboardwindow).

```csharp
var gaveWay = false;
void GiveWay()
{
    gaveWay = true;
    cts.Cancel();
}

DashboardWindow.CloseRequested += GiveWay;
await DashboardAsync(cts.Token);
DashboardWindow.CloseRequested -= GiveWay;
DashboardWindow.Release();
if (gaveWay)
{
    Ui.Info("Earshot is open in its app window. Recording goes on in the background.");
}

return 0;
```

When the user opens the Earshot app, the app signals `Close` to the dashboard; `GiveWay` (called on the window
lock's own thread) cancels the token, the live loop ends, the role is released and the console prints why it
stopped. The recorder is not affected: it lives in another process.

### EnsureConfigExists

```csharp
private static void EnsureConfigExists(bool interactive)
{
    var store = new ConfigStore();
    if (store.Exists)
    {
        return;
    }

    if (interactive)
    {
        AnsiConsole.MarkupLine("[bold]Welcome to Earshot![/] Let's configure it first.");
        ConfigWizardCommand.RunWizard(store);
    }

    if (!store.Exists)
    {
        store.Save(EarshotOptions.ForNewInstall());
        Log.Info($"Created default configuration at {store.Path}.");
    }
}
```

The second `if` covers both "not interactive" and "the wizard did not save" (its answers were invalid): in both
cases what a new install starts with is written (texts kept forever, old audio deleted), so the recorder always has a file to read and to watch for changes.

### DashboardAsync

```csharp
var footer = "[grey]Earshot keeps running as an icon near the clock: close or minimize this window anytime.\n" +
             "To stop recording: right-click the icon → Exit Earshot, or run 'earshot stop'.[/]";
await ShowLiveAsync(
    AnsiConsole.Console,
    footer,
    () => StatusFile.Read(),
    done: () => cancellationToken.IsCancellationRequested,
    wait: async () =>
    {
        try
        {
            await Task.Delay(500, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
    },
    leave: snapshot =>
    {
        if (snapshot is null || snapshot.IsStale(DateTimeOffset.Now) || !DashboardWindow.IsOutdated(snapshot.Version))
        {
            return false;
        }

        // Earshot was updated and restarted while this window stayed open: reopen as the new version.
        Environment.SetEnvironmentVariable(DashboardHandoverVariable, "1");
        DashboardWindow.ReopenWithNewVersion();
        return true;
    });
```

The dashboard **reads a file**: `%LOCALAPPDATA%\Earshot\status.json`, written once a second by the recorder
(`PublishStatusAsync`, below). That is the whole interface between the two processes for display. Twice a second
(`Task.Delay(500)`) the file is read and drawn. The `leave` function checks each snapshot: when the recorder
reports a newer version than this window and the `earshot.exe` on disk is that version, the window sets the
handover variable (inherited by the child process), starts a new `earshot` and leaves.

### ShowLiveAsync

```csharp
internal static Task ShowLiveAsync(
    IAnsiConsole console, string footer, Func<StatusSnapshot?> read, Func<bool> done, Func<Task> wait,
    Func<StatusSnapshot?, bool>? leave = null, bool showLast = false, Action<StatusSnapshot?>? shown = null) =>
    console.Live(RenderSnapshot(read(), footer))
        .AutoClear(false)
        .Overflow(VerticalOverflow.Ellipsis)
        .StartAsync(async live =>
        {
            while (!done())
            {
                var snapshot = read();
                if (leave?.Invoke(snapshot) == true)
                {
                    return;
                }

                live.UpdateTarget(RenderSnapshot(snapshot, footer));
                (shown ?? UpdateTitle)(snapshot);
                await wait();
            }

            if (showLast)
            {
                live.UpdateTarget(RenderSnapshot(read(), footer));
            }
        });
```

One loop serves both the dashboard (reads `status.json`) and `run --foreground` (reads the engine in memory).
Everything that differs is passed in as a function, which is what makes it testable (`RunCommandTests` passes a
fake `read` and counts calls).

| Piece | Meaning |
|---|---|
| `console.Live(initial)` | Spectre's live display: it draws a renderable and can redraw it *in place* by moving the cursor up. The first frame is drawn from a first `read()`. |
| `.AutoClear(false)` | When the loop ends, the last frame stays on screen (with `true` it would be erased). |
| `.Overflow(VerticalOverflow.Ellipsis)` | If the dashboard is taller than the window, the bottom is cut with `...` instead of scrolling (a live display that scrolls cannot redraw in place). |
| `leave` | Lets the caller stop on a snapshot **without drawing it** (the reopen case). |
| `shown ?? UpdateTitle` | By default each shown status updates the console title: `● REC 12:34 - Earshot` while recording. Tests pass their own `shown`. |
| `showLast` | `run --foreground` draws the final status once more after the engine finished, so the last line on screen is "Stopped", not a stale "Recording". |

### RunEngineAsync: the recorder itself

This method is the heart of Earshot's runtime: it wires the Core engine to its loops, its signals and its UI.

```csharp
var liveUi = mode == EngineHostMode.LiveConsole;
if (!EngineControl.TryAcquire())
{
    if (liveUi)
    {
        Ui.Warning("Earshot is already running.");
    }

    return 1;
}
```

**Single recorder.** `TryAcquire` creates the named mutex `Local\Earshot.Run` already owned. If it existed,
another recorder runs and this one exits (silently when there is no console to talk to). This is what guarantees
that a meeting is never recorded twice, whatever starts Earshot (logon, the app, the dashboard, a script).

```csharp
EnsureConfigExists(interactive: liveUi);
var options = Ui.LoadValidConfig(new ConfigStore());
if (options is null)
{
    return 1;
}

using var cts = Ui.CancelOnCtrlC(cancellationToken);
var stopped = new ManualResetEventSlim();
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
using var stopListener = EngineControl.ListenForStop(() =>
{
    Log.Info("Stop requested.");
    cts.Cancel();
});
```

There are **four ways to stop** the recorder, and they all end in the same `cts.Cancel()`:

| Trigger | Mechanism |
|---|---|
| Ctrl+C in the console | `CtrlCCancellation` (first press). |
| Closing the console window, logoff, shutdown | `ConsoleWindow.OnClose`: Windows calls the handler on another thread; it cancels, then **blocks up to 4 s** on `stopped` so the WAV files are finalized before Windows kills the process. |
| `earshot stop` (another process), the app's Exit | `EngineControl.ListenForStop`: a named auto-reset event `Local\Earshot.Stop` waited on by the thread pool. |
| Tray menu "Exit Earshot" | `TrayActions.Exit` → `cts.Cancel()`. |

```csharp
if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: liveUi, cts.Token))
{
    Log.Error("A Whisper model is required but missing.");
    return 1;
}

Log.Written += OnLog;

// Task detection: does nothing unless turned on (TaskDetection.Enabled), and can be turned on and off live.
await using var tasks = new TaskDetector(options);
// A test copy may play a recorded meeting again as the meeting being recorded (EARSHOT_REPLAY): never the real install.
var replay = ReplayRecording.FromEnvironment();
var engine = new RecordingEngine(
    options,
    replay ?? (IMicUsageSource)new CompositeMicUsageSource(
        // The outputs are only read when the meeting app's output is followed (off by default).
        new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
        new RegistryMicUsageSource()),
    replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
    () => new WhisperTranscriber(options.Model, options.Transcription),
    stateDirectory: EarshotPaths.LocalDir,
    titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
    voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
{
    Companion = tasks,
};
```

This is the composition root: the only place where the concrete detection, recording, transcription and voice
classes are chosen and handed to `RecordingEngine` (see [core-pipeline.md](core-pipeline.md),
[core-detection.md](core-detection.md), [core-audio.md](core-audio.md), [core-transcription.md](core-transcription.md)).
Recorder and transcriber are passed as **factories** (`() => new ...`), so the engine creates a fresh one per
meeting and the test harness can pass fakes.

- **The task detector is always created**, even when task detection is off: it reads `options.TaskDetection` on
  each call, so turning it on in the app applies without a restart. It becomes the engine's `Companion`; the
  engine never waits for it and logs whatever it throws. `await using` stops its model when the recorder ends.
  See [core-task-detection.md](core-task-detection.md).
- **`ReplayRecording.FromEnvironment()`** returns null unless both `EARSHOT_HOME` and `EARSHOT_REPLAY` are set.
  Then the same object stands in for the microphone detection, the recorder and the window title, so a recorded
  meeting plays as a live one (`EARSHOT_REPLAY_SPEED`, `EARSHOT_REPLAY_MINUTES`). The real install never takes this path.

```csharp
StatusSnapshot Snapshot() => StatusSnapshot.From(engine.Status, options, _events.ToArray(), DateTimeOffset.Now, TasksStatus(tasks), availableUpdate);

var reloader = new ConfigReloader(new ConfigStore(), options);
var reloadTask = reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token);
var engineTask = engine.RunAsync(cts.Token);
var updateTask = UpdateLoopAsync(options, engine, version => availableUpdate = version, cts);
var retentionTask = RetentionLoopAsync(options, cts.Token);
var statusTask = PublishStatusAsync(Snapshot, engineTask);
using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
```

Five concurrent loops, all ended by the same token:

| Task | Period | Job |
|---|---|---|
| `reloadTask` | 2 s | `ConfigReloader` checks `config.json`'s timestamp and applies a valid change live (`vocabulary add`, `config set`, the app). |
| `engineTask` | — | Detection → recording → queue → transcription. Ends when cancelled and the current recording is finalized. |
| `updateTask` | 1 min, then `Updates.CheckIntervalHours` | Looks for a new release. With `AutoInstall` on, downloads it, waits until idle and asks for a restart; off, publishes it in `status.json` for the app's banner. |
| `retentionTask` | at start, then 1 h | Deletes data older than `Retention.Days`, and task lists older than `TaskDetection.KeepDays`. |
| `statusTask` | 1 s | Writes `status.json` until the engine task completes. |

And three more signals from other processes: `Retry` (`earshot retry`, the app), `Pause` (`earshot pause/resume`
changed the pause file: re-read it) and `Skip` (`earshot skip`: discard the meeting being recorded).

```csharp
using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
        () => cts.Cancel(),
        () => engine.RetryFailed(),
        () => engine.DiscardCurrent(),
        engine.Pause,
        engine.Resume)) : null;
trayIcon?.Start();
using var screenshots = ScreenshotHotkey.Start(options.Screenshots, engine.SaveScreenshot, trayIcon is null ? null : trayIcon.ShowWarning);
```

- The tray icon exists only in `Tray` mode. It reads the same `status.json` the dashboard reads (one source of
  truth for "what the recorder is doing"), and reads `Output.Notifications` **through a lambda**, so turning
  notifications off in `config.json` applies at once.
- The screenshot shortcut works in every mode; its failure notices go to the tray balloon when there is a tray,
  nowhere otherwise (the outline flash and the tone still say it). See [cli-screenshots.md](cli-screenshots.md).
- `using var` disposes both when the method ends, which ends their message loops.

Then the task shortcut and the task balloons:

```csharp
GlobalHotkey? taskHotkey = null;
string? taskKeys = null;
void UpdateTaskHotkey()
{
    var keys = options.TaskDetection.Enabled ? options.TaskDetection.Hotkey : null;
    if (keys == taskKeys)
    {
        return;
    }

    taskHotkey?.Dispose();
    taskKeys = keys;
    taskHotkey = GlobalHotkey.Start(keys, "task", () => MarkTask(tasks, trayIcon), trayIcon is null ? null : trayIcon.ShowWarning);
}

UpdateTaskHotkey();
reloader.Applied += _ => UpdateTaskHotkey();
tasks.Found += (_, task) =>
{
    if (options.TaskDetection.Notify == "each")
    {
        trayIcon?.ShowForPage("Task detected" + (task.At.Length > 0 ? $" ({task.At})" : ""), task.Title, "tasks");
    }
};
tasks.Finished += (file, _) =>
{
    var open = file.Tasks.Count(t => t.State == TaskState.New);
    if (options.TaskDetection.Notify != "off" && open > 0)
    {
        trayIcon?.ShowForPage("Tasks from the meeting", $"{open} task(s) detected in {file.Title ?? file.App}, waiting for you.", "tasks");
    }
};
```

- **The task shortcut follows the settings live.** Unlike `Screenshots.*` (restart-only), `UpdateTaskHotkey` runs
  at start and after every applied reload (`ConfigReloader.Applied`). It registers `TaskDetection.Hotkey`
  (`Shift+Win+K` by default) only while `TaskDetection.Enabled` is true; when the keys change it disposes the old
  `GlobalHotkey` and starts a new one; an empty or invalid value registers nothing. The `finally` block disposes the
  last one.
- **`MarkTask`** calls `TaskDetector.MarkHere()`. With a meeting followed it shows "Task marked" ("Earshot will read
  what was said just before 12:34."); with none, the warning balloon "Task not marked" ("No meeting is being followed
  by task detection right now.").
- **Balloons per `TaskDetection.Notify`**: `each` (default) shows "Task detected (12:34)" with the task's title as
  each one is found, and the end-of-meeting count; `quiet` shows only "Tasks from the meeting" when the task list is
  saved next to the transcript, and only if some are still *New*; `off` shows none. Every task balloon is
  `ShowForPage(..., "tasks")`: a click opens the app on its Tasks page (see
  [cli-background-and-tray.md](cli-background-and-tray.md#notify-showwarning-showforpage-and-openballoontarget)).
  Without a tray (`trayIcon` null) nothing is shown.
- **`TasksStatus(tasks)`** puts `TaskDetector.Status()` into each snapshot (`status.json` → `Tasks`: counts and
  paths only). If it throws, the snapshot is written without it and a Debug line says why.

```csharp
try
{
    if (liveUi)
    {
        const string footer = "[grey]Ctrl+C to stop. Closing the window also stops safely.[/]";
        await ShowLiveAsync(AnsiConsole.Console, footer, Snapshot,
            done: () => engineTask.IsCompleted,
            wait: () => Task.WhenAny(engineTask, Task.Delay(500, CancellationToken.None)),
            showLast: true);
    }
    else if (mode == EngineHostMode.Console)
    {
        AnsiConsole.MarkupLine($"Earshot {AppInfo.Version} running ({options.Trigger.Mode}). Press Ctrl+C to stop.");
    }

    await engineTask;
    await updateTask;
    await retentionTask;
    await statusTask;
    await reloadTask;
}
finally
{
    taskHotkey?.Dispose();
    Log.Written -= OnLog;
    StatusFile.Delete();
    stopped.Set();
}

return 0;
```

- In `LiveConsole` mode the loop reads the engine **in memory** (`Snapshot`), not the file, and its `wait` wakes
  up early when the engine task completes (`Task.WhenAny`).
- The tasks are awaited one by one; each ends quickly once the token is cancelled.
- `finally`: deleting `status.json` is how other processes learn the recorder is gone (the dashboard then shows
  "Earshot is not running."). `stopped.Set()` releases the close handler that is blocking Windows' shutdown.

### PublishStatusAsync

```csharp
while (!engineTask.IsCompleted)
{
    try
    {
        StatusFile.Write(snapshot());
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        // Transient (e.g. a reader has the file open); try again next second.
    }

    await Task.WhenAny(engineTask, Task.Delay(1000));
}
```

`StatusFile.Write` writes atomically (temporary file + rename, see [atomic file writes](../08-concepts/atomic-file-writes.md)).
A reader that has the file open at that instant can make the rename fail; the next second will do. Readers treat a
snapshot older than 5 s (`StatusSnapshot.StaleAfter`) as "not running", which covers a recorder that was killed
before it could delete the file.

### OnLog, UpdateTitle, RenderSnapshot

| Method | What it does |
|---|---|
| `OnLog(LogEntry)` | Adds the entry to `_events` and drops the oldest until 8 remain. The snapshot copies them, so the dashboard and the app show the last 8 log lines. |
| `UpdateTitle(StatusSnapshot?)` | Console title: `● REC 12:34 - Earshot` while recording, `Earshot <version>` otherwise. |
| `RenderSnapshot(status, footer)` | `Dashboard.Render(status, footer, DateTimeOffset.Now)` (see [Dashboard](cli-background-and-tray.md#dashboard)). |

### RetentionLoopAsync

Runs `RetentionService.Run(options, now)` on a thread-pool thread (`Task.Run`: it touches the disk) when
`Retention.Days > 0` or `TaskDetection.KeepDays > 0`, then waits one hour. It reads both settings on each turn, so a
live change applies at the next turn. I/O errors are logged as warnings and do not stop the loop. See
[core-retention.md](core-retention.md).

### UpdateLoopAsync

```csharp
var updater = new UpdateService();
if (!options.Updates.AutoCheck || !updater.CanSelfUpdate || AppInfo.ParsedVersion is not { } current)
{
    return;
}

await Task.Delay(FirstUpdateCheckDelay, cts.Token);
while (!cts.IsCancellationRequested)
{
    try
    {
        var update = await updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cts.Token);
        publish(options.Updates.AutoInstall ? null : update?.Version.ToString());
        if (update is not null)
        {
            Log.Info($"Version {update.Version} is available.");
            if (options.Updates.AutoInstall)
            {
                var file = await updater.DownloadAsync(update, null, cts.Token);
                while (engine.IsBusy)
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), cts.Token);
                }

                Log.Info($"Restarting to install {update.Version}.");
                RestartRequest.Pending = new RestartRequest(file);
                await cts.CancelAsync();
                return;
            }
        }
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
    {
        Log.Warning($"Update check failed: {ex.Message}");
    }

    await Task.Delay(TimeSpan.FromHours(options.Updates.CheckIntervalHours), cts.Token);
}
```

- No check at all when updates are off, when running from source (`CanSelfUpdate` is false under `dotnet run`),
  or when the version cannot be parsed.
- With `AutoInstall` off, the version only goes to `status.json` (`publish`), and the app offers it in a banner.
- The download happens while recording; the **install** waits until `engine.IsBusy` is false (nothing recorded,
  nothing transcribed), checked every 10 s.
- It does not swap the executable here. It records the wish (`RestartRequest.Pending`) and cancels the whole
  recorder **as if the user had stopped it**, so the normal shutdown finalizes everything. `Program.cs` then
  installs and restarts (see [above](#running-releasing-and-restarting-lines-194217)).
- Network and parsing errors are logged and retried at the next interval. `Updates.*` is a restart-only section
  (see [core-configuration.md](core-configuration.md)).

## StopCommand

```csharp
public sealed class StopCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!EngineControl.IsRunningElsewhere() || !EngineControl.RequestStop())
        {
            Ui.Info("Earshot is not running.");
            return 0;
        }

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (EngineControl.IsRunningElsewhere() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(250);
        }

        if (EngineControl.IsRunningElsewhere())
        {
            Ui.Warning("Earshot is still finishing; it will stop in a moment.");
            return 1;
        }

        Ui.Success("Earshot stopped.");
        return 0;
    }
}
```

`EmptyCommandSettings` is Spectre's settings class for a command without arguments. `RequestStop` opens the
named event `Local\Earshot.Stop` and sets it; it returns false when the event does not exist (no recorder
listening). Then the command polls the recorder's mutex every 250 ms for up to 15 s. Stopping takes a moment
because the current recording is finalized (the meeting is transcribed on the next start, see the class comment).
Exit 1 only means "not stopped *yet*".

## PauseSettings and PauseCommand

```csharp
[CommandOption("-m|--minutes <MINUTES>")]
public int Minutes { get; init; } = 60;

public override ValidationResult Validate() =>
    Minutes is < 1 or > 7 * 24 * 60 ? ValidationResult.Error("--minutes must be between 1 and 10080 (a week).") : ValidationResult.Success();
```

```csharp
var until = DateTimeOffset.Now.AddMinutes(settings.Minutes);
PauseState.Write(EarshotPaths.LocalDir, until);
if (EngineControl.IsRunningElsewhere() && EngineControl.RequestPauseReload())
{
    Ui.Success($"Recording paused until {until:HH:mm}. The current meeting (if any) stops here and is transcribed. 'earshot resume' ends the pause.");
}
else
{
    Ui.Success($"Recording will stay paused until {until:HH:mm} when Earshot starts. 'earshot resume' ends the pause.");
}
return 0;
```

The pause is **a file first** (`PauseState`, in `%LOCALAPPDATA%\Earshot`), then a signal. Writing the file first
means the pause survives restarts and works even when Earshot is not running; the `Pause` event only tells a
running recorder to re-read the file (`engine.ApplySavedPause`). Always exit 0.

## ResumeCommand

Reads the pause file to know whether a pause was active (`until > now`), clears it, signals a running recorder
and says either "Recording resumed." or "Recording was not paused." (both exit 0).

## SkipSettings and SkipCommand

```csharp
var status = StatusFile.Read();
if (!EngineControl.IsRunningElsewhere() || status is null || status.IsStale(DateTimeOffset.Now))
{
    Ui.Info("Earshot is not running.");
    return 0; // nothing is being recorded, as with "stop" when nothing runs
}

if (status.State != EngineState.Recording)
{
    Ui.Info("No meeting is being recorded.");
    return 0;
}

var meeting = $"{status.CurrentApp}, {Durations.Short(status.RecordingElapsed)}";
if (!settings.Yes)
{
    if (!Ui.Interactive)
    {
        Ui.Error("Add --yes to confirm deleting the meeting being recorded.");
        return 1;
    }

    if (!AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) and delete what was recorded?", defaultValue: false))
    {
        return 0;
    }
}

EngineControl.RequestSkip();
Ui.Success($"The meeting ({meeting}) was not kept. Earshot records again when the next meeting starts.");
return 0;
```

- It reads `status.json` to know *what* is recorded (`ms-teams, 12:34`) so the question is concrete.
- **Destructive, so it confirms.** `AnsiConsole.Confirm(..., defaultValue: false)` shows `[y/N]`: pressing Enter
  answers *no*. A script must pass `--yes`; without it and without a console the command refuses with exit 1
  rather than hang on a question nobody can answer.
- `Markup.Escape(meeting)`: the app name comes from outside (a process name); a `[` in it would otherwise be read as
  Spectre markup (see [markup escaping](../02-fundamentals/09-console-apps-with-spectre.md#markup-and-escaping)).
- Commit `99cdf06` changed the "not running" case from exit 1 to exit 0, to match `stop`.

## RecordSettings and RecordCommand

| Option | Type | Default | Validation |
|---|---|---|---|
| `-l, --label <LABEL>` | string | `"manual"` | — (used in the file name) |
| `-s, --seconds <SECONDS>` | int? | none | `Seconds is <= 0` → "--seconds must be positive." |
| `--no-transcribe` | flag | false | — |

`record` is the manual recorder (an in-person meeting, a test). It runs in the foreground of this console.

```csharp
// Same single-instance lock as "run": two recorders would capture the same meeting twice.
if (!EngineControl.TryAcquire())
{
    Ui.Warning("Earshot is already running and records meetings automatically. Close it to record manually.");
    return 1;
}
```

Then: load config (1 if invalid), open a Ctrl+C scope, ensure the models (unless `--no-transcribe` or
transcription is off), create a session folder (`SessionStore.Create(label, now)`) and start a
`DualTrackRecorder` on it. If the recorder cannot start (no microphone...), the empty session is deleted and the
command exits 1.

```csharp
var gate = new Lock();
var recording = true;
using var screenshots = ScreenshotHotkey.Start(options.Screenshots, (png, window) =>
{
    lock (gate)
    {
        return recording ? store.AddScreenshot(session, options.Output, recorder.Elapsed, png, window) : null;
    }
}, notify: null);
```

The screenshot shortcut works here too. The sink runs on a thread-pool thread; `gate` and `recording` make sure a
screenshot that arrives *while* the recording stops is refused (returns null → red outline) instead of being
written into a session being closed.

```csharp
var stopOnEnter = Ui.Interactive
    ? Task.Run(() => Console.ReadLine(), CancellationToken.None)
    : Task.Delay(Timeout.Infinite, cts.Token);
var limit = settings.Seconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

bool KeepRecording() => !cts.IsCancellationRequested && !stopOnEnter.IsCompleted && (limit is null || recorder.Elapsed < limit);
```

Three ways to stop, combined in one local function: Ctrl+C, Enter (a blocking `ReadLine` on a pool thread, so
the UI loop keeps running), or the `--seconds` limit. Without a console, "Enter" is replaced by a task that never
completes.

The interactive branch draws a one-line live display every 200 ms: `● REC 00:42  Me ████░░░░  Others ██░░░░░░`
with "Press Enter to stop." (`Ui.Meter` draws the level bars). The non-interactive branch prints one line and
polls.

```csharp
    lock (gate)
    {
        recording = false;
    }

    recorder.Stop();
}

// The recording's Ctrl+C is spent (or was never pressed): the next press stops the transcription below.
cts.Dispose();
```

**Why dispose `cts` here, explicitly, before the `using` would?** Several Ctrl+C scopes can be open at once
([CtrlCCancellation](cli-background-and-tray.md#ctrlccancellation)), and a disposed scope "gives the key back".
The recording's scope is spent once the recording stops; disposing it at once leaves the key to the scope still in
use, the transcription's. Commit `5ad55f3` ("Record: Ctrl+C during the transcription stops it and keeps the audio,
instead of being swallowed by the recording's spent handler") introduced this: "A Ctrl+C scope now gives the key
back when it is disposed, so the first press goes to the scope still in use."

```csharp
session.EndedAt = DateTimeOffset.Now;
session.Status = SessionStatus.Pending;
store.Save(session);
Ui.Success($"Recorded {Durations.Short(session.Duration)}.");

if (settings.NoTranscribe)
{
    Ui.Info($"Audio kept in {session.Directory}. 'earshot run' will transcribe it.");
    return 0;
}
```

The session is saved as `Pending` **before** transcribing: if anything goes wrong from now on, the next
`earshot run` finds it and transcribes it (crash safety by design).

```csharp
var transcriber = SessionTranscriber.For(options, store);
string? path = null;
using var transcribing = Ui.CancelOnCtrlC(cancellationToken);
try
{
    await Ui.TaskProgress()
        .StartAsync(async progressContext =>
        {
            var task = progressContext.AddTask("Transcribing", maxValue: 1);
            var report = new InlineProgress<TranscriptionProgress>(p =>
            {
                task.Description = TranscriptionProgress.Describe(p.Phase);
                task.Value = p.Overall;
            });
            path = await transcriber.TranscribeAsync(session, writeWhenEmpty: true, report, transcribing.Token);
            task.Value = 1;
        });
}
catch (OperationCanceledException) when (transcribing.IsCancellationRequested)
{
    Ui.Warning($"Transcription stopped. Audio kept in {session.Directory}; 'earshot run' will transcribe it.");
    return 1;
}
```

- A new Ctrl+C scope for the transcription.
- `InlineProgress<T>` (Core) calls the lambda **synchronously** on the reporting thread, unlike .NET's
  `Progress<T>` which posts to a captured context; Spectre's progress task is thread-safe, so this is fine and
  keeps the bar in step.
- `writeWhenEmpty: true`: a manual recording always gets a transcript file, even "No speech detected" (the user
  asked for it explicitly).
- `catch ... when (transcribing.IsCancellationRequested)`: an exception filter. Only a cancellation caused by
  *our* Ctrl+C is turned into a friendly message; any other `OperationCanceledException` goes to the global
  handler.

## TranscribeSettings and TranscribeCommand

| Option | Meaning | Validation |
|---|---|---|
| `<FILE>` (argument 0) | Audio file (wav, mp3, m4a...) | Must exist: `File not found: ...` |
| `--language <CODE>` | Overrides `Transcription.Language` for this run | — |
| `--speaker <LABEL>` | Label of every line (default: `Output.OthersLabel`) | — |
| `--model <NAME>` | Overrides the catalog model (and clears `Model.Path`) | — |
| `--print` | Also print the transcript | — |
| `--diarize` | Tell speakers apart | — |
| `--speakers <COUNT>` | Expected count; implies `--diarize` | 1–20 |
| `--from <TIME>`, `--to <TIME>` | Only a stretch: `754`, `12:34` or `1:02:34` | `TranscriptWriter.TryParseTime`; `--to` after `--from` |
| `--no-save` | Print only, write no file | — |

`Validate()` runs **before** `ExecuteAsync`, so a missing file or a bad time is refused with exit 1 before any
model is loaded. The overrides change the in-memory `options` only; `config.json` is never written.

The execution, step by step:

1. **Convert if needed.** `WavFile.IsWhisperFormat(input)` checks for 16 kHz mono PCM. Anything else is converted
   into `%TEMP%\earshot-<guid>.wav` under a spinner (`AnsiConsole.Status()`). See [core-audio.md](core-audio.md)
   and [WAV file format](../08-concepts/wav-file-format.md).
2. **Cut a stretch** when `--from`/`--to` are given: `WavFile.WriteClip(wav, clip, from, to)` writes another
   temporary file and returns the **offset** of the clip, added back to every timestamp later
   (`s with { Start = s.Start + offset, ... }`). That is how `--from 12:20` prints `[00:12:31]`, the time in the
   *full* recording, which the agent skill relies on.
3. **Transcribe** with a `WhisperTranscriber` and a progress bar. The task description is
   `Markup.Escape(Path.GetFileName(input))` because a file name like `call [final].m4a` would break the markup.
4. **Diarize** (optional): `SherpaSpeakerDiarizer` gives speaker turns; if voices were taught, a
   `SherpaVoiceEmbedder` and `SpeakerRecognizer` replace "Speaker 2" with a name; `SpeakerAssigner` labels the
   segments. See [core-diarization.md](core-diarization.md).
5. **Merge and describe**: `TranscriptMerger.Merge(segments, 2 s)` joins close lines of the same speaker into
   paragraphs; `TranscriptMetadata` uses the file name (sanitized), its last-write time as the start, the audio
   duration, the resolved language and the runtime used (CPU, Vulkan, CUDA...).
6. **Output**: `RenderText` to the console with `--print` or `--no-save`; `TranscriptWriter.Write` to the
   transcripts folder unless `--no-save`.
7. `finally`: the temporary files are deleted whatever happened.

`TranscribeCommand` does **not** take the recorder lock: it does not record, so it may run beside a running
Earshot (both would then use the GPU).

## RetrySettings and RetryCommand

`--discard` deletes the audio of failed meetings instead of transcribing them again.

Failed meetings keep their audio (retention leaves them alone; see [core-retention.md](core-retention.md)). The
command:

1. Lists them (`store.FindFailed()`), each with date, app, duration and the error in red.
2. `--discard`: `SessionStore.Delete` each, exit 0.
3. If a recorder runs: `EngineControl.RequestRetry()` → the recorder re-queues them; the progress is visible in
   the tray and the dashboard. Exit 1 only if the signal could not be sent.
4. Otherwise it **becomes** a short-lived recorder: `TryAcquire` (exit 1 with "Earshot is starting" if it lost a
   race), ensure the models, then for each session reset `Attempts = 0`, `Status = Pending`, save, and transcribe
   with a progress bar. `writeWhenEmpty: !session.Continuous` (a silent chunk of continuous mode does not deserve
   a file). Ctrl+C stops with "The rest stays pending"; an error on one meeting is printed and counted, and the
   loop goes on. Exit 1 when any failed.

## StatusCommand

Three blocks, each a private method:

| Method | Shows |
|---|---|
| `ShowOverview` | A `Panel` with a `Grid`: version, config path (or "(defaults, not saved yet)"), mode, language, model `(downloaded)`/`(missing)`, transcripts folder, start with Windows, speakers ("told apart" / "Me / Others"), retention in words (`DescribeRetention`: "keep forever", "delete audio after 30 day(s), keep transcripts" or "delete after 30 day(s)"). |
| `ShowPendingSessions` | A `Table` of every session not `Done` (id, status, duration, error), and a hint about `earshot retry` when one failed. Nothing when there is none. |
| `ShowRecentTranscripts` | The 5 newest transcripts (`RecentTranscripts.List(dir, 5)`). |

It reads files only: it works with or without a running recorder. Note that it calls `configStore.Load()`
directly (not `Ui.LoadValidConfig`): it shows even an invalid configuration, but a file with broken JSON makes
`Load` throw, which the global handler reports.

## ConfigWizardCommand

The interactive setup, `earshot config` (and the first `earshot`). `ExecuteAsync` refuses a non-interactive
console (exit 1) and otherwise runs `RunWizard`, then `EnsureModelsAsync` to download what the answers need.

`RunWizard(ConfigStore store)` is `public static` because `RunCommand` calls it too. It asks thirteen questions,
each in its own small method, always **starting from the current value** so pressing Enter keeps it:

| # | Method | Spectre prompt | Setting |
|---|---|---|---|
| 1 | `AskLanguage` | `SelectionPrompt<(Code, Name)>`, the current language first | `Transcription.Language` |
| 2 | `AskModel` | `SelectionPrompt<ModelInfo>`, page size 12, downloaded ones marked `[downloaded]` | `Model.Name` (and `Model.Path = null`) |
| 3 | `AskModelsFolder` | `TextPrompt<string>` with a default and "Required" validation | `Model.Directory` |
| 4 | `AskTrigger` | `SelectionPrompt<TriggerMode>` | `Trigger.Mode` |
| 5 | `AskMicrophone` | `SelectionPrompt<MicChoice>`: "Same as the meeting app (the Windows default when it is unknown)" + every input device | `Audio.MicDevice` |
| 6 | `AskSystemAudio` | `Confirm` | `Audio.CaptureSystemAudio` |
| 7 | `AskDiarization` | `Confirm`, then a `TextPrompt` that must contain `{n}` | `Transcription.Diarization`, `Output.SpeakerLabelTemplate` |
| 8 | `AskFolders` | two `TextPrompt`s | `Output.TranscriptsDir`, `Output.AudioDir` |
| 9 | `AskVocabularyHint` | `TextPrompt`, `.AllowEmpty().HideDefaultValue()` | `Transcription.InitialPrompt` |
| 10 | `AskTranscriptAudio` | `TextPrompt` validated by `TranscriptAudioKinds.TryParse` | `Output.TranscriptAudio` |
| 11 | `AskKeepAudio` | `Confirm` | `Audio.KeepAudio` |
| 12 | `AskRetention` | `TextPrompt<int>`, `days >= 0` ("Delete the audio of meetings after how many days?"), then, when above 0, `Confirm` "Delete the transcripts (the text) then too?" | `Retention.Days`, `Retention.DeleteTranscripts`; answering no also turns on `Retention.DeleteTranscriptAudio` |
| 13 | `AskUpdates` | `Confirm` | `Updates.AutoInstall` (and `AutoCheck` turned on if install is on) |

Some details worth studying:

- **Putting the current value first.** `AddChoices(Languages.OrderByDescending(l => l.Code == options.Transcription.Language))`
  sorts `true` before `false`, so the current choice is the highlighted first item and Enter keeps it. The test
  presses ↓ once to pick "the one after the current".
- **Converters and escaping.** `UseConverter` turns an item into its display text. The model list escapes the whole
  line (`Markup.Escape($"{m.Name,-20} {m.Size,8}  {m.Description}" + " [downloaded]")`), which is why the literal
  text `[downloaded]` is shown instead of being read as a (non-existent) style. A test checks it appears.
- **Validation loops.** `TextPrompt.Validate(...)` re-asks on an error: the test types `Me, Both`, sees
  `Use Meeting, Me and/or Others` and types again.
- **The models folder is moved only once the answers are valid.** `AskModelsFolder` returns the *old* folder when
  models must move (there are model files, the folder changed, and Earshot is not running; if it runs, a warning
  says to use `earshot models move` later). The move happens after `ConfigValidator.Validate` succeeded:

  ```csharp
  // Only now that the answers can be saved: moved earlier, the models would sit where no settings point.
  if (moveModelsFrom is not null)
  {
      var moved = AnsiConsole.Status().Start("Moving existing models...", _ =>
          ModelMover.Move(moveModelsFrom, Environment.ExpandEnvironmentVariables(options.Model.Directory!)));
      Ui.Success($"Moved {moved.Count} model file(s).");
  }
  ```

  The test `Models_move_to_the_new_folder_only_once_the_answers_are_valid` makes validation fail (an invalid
  `Updates.Repository`, a setting the wizard does not ask) and checks the models stayed where the saved settings
  point.
- **Invalid answers.** Each error is printed with `✗` and `RunWizard` returns null; nothing is saved.
- **OfferStartup.** After saving, when the build can update itself (it is the installed single file) and start-up
  is not enabled yet, it asks "Start Earshot automatically when you log on to Windows?".
- `MicChoice(AudioDeviceInfo? Device)` is a tiny private record so the selection list can hold "no device" (the
  meeting app's microphone, else the Windows default) next to real devices.

## ConfigShowCommand, ConfigSetSettings, ConfigSetCommand, ConfigPathCommand

| Class | Behaviour |
|---|---|
| `ConfigShowCommand` | `store.Load()` (exit 1 on broken JSON), then a two-column table of every `ConfigPath.List(options)` pair, keys and values escaped; then the file path, or "(defaults; no configuration file yet)". |
| `ConfigSetSettings` | `<KEY>` (e.g. `Transcription.Language`) and optional `[VALUE]` ("Omit to clear"; lists are comma-separated). Square brackets in `[VALUE]` make the argument optional; angle brackets make it required. |
| `ConfigSetCommand` | Loads twice (`before` and `options`), `ConfigPath.Set(options, key, value)`, validates, saves, prints `Key = value`. Then `LiveConfig.Changed(before, options)` tells whether the key is **restart-only** (`Trigger.Mode`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`...) and says either "Restart Earshot..." or "A running Earshot applies it within a few seconds". `ArgumentException` (unknown key, bad value) and `InvalidOperationException` (broken file) become `✗` + exit 1. |
| `ConfigPathCommand` | Prints `new ConfigStore().Path` with `AnsiConsole.WriteLine` (plain text, no markup), so scripts can capture it. |

## FolderMove

[`FolderMove.cs`](../../../../src/Earshot.Cli/Commands/FolderMove.cs) is a small template shared by
`models move` and `recordings move`. Both do the same five steps; only the "what" differs, so it is passed as
functions:

```csharp
public static int Run<T>(
    string folder, string what, string closeReason,
    Func<EarshotOptions, string, Action<string>, IReadOnlyList<T>> move,
    Func<Exception, string, string> failure,
    Action<EarshotOptions, string> point,
    Action<IReadOnlyList<T>, string> done)
{
    if (!Ui.RequireEarshotClosed(closeReason))
    {
        return 1;
    }

    var store = new ConfigStore();
    var options = Ui.LoadValidConfig(store);
    if (options is null)
    {
        return 1;
    }

    var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder));
    IReadOnlyList<T> moved = [];
    try
    {
        AnsiConsole.Status().Start($"Moving {what}...", status =>
        {
            moved = move(options, to, item => status.Status($"Moving {Markup.Escape(item)}..."));
        });
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Ui.Error(failure(ex, to));
        return 1;
    }

    point(options, folder);
    store.Save(options);
    done(moved, to);
    return 0;
}
```

1. **Earshot must be closed** (`Ui.RequireEarshotClosed`): a running recorder may have a model loaded or a WAV
   open. The message is `Close Earshot first (<reason>), then run this command again.`
2. Load a valid configuration.
3. Expand `%VARIABLES%` and make the path absolute **for the move**.
4. Move under a spinner whose text follows each item (`status.Status(...)` changes the spinner's label).
5. Point the setting at the folder **as typed** (`point(options, folder)`, not `to`), so a value like
   `%USERPROFILE%\models` stays portable. Save only after a successful move.

| Caller | `move` | `failure` | `point` |
|---|---|---|---|
| `ModelsMoveCommand` | `ModelMover.Move(current models dir, to, moving)` | "Could not move the models: ..." | `Model.Directory = folder` |
| `RecordingsMoveCommand` | `new SessionStore(audioDir).MoveAll(to, moving)` | "...Those already moved are in {to}; run the command again to move the rest." | `Output.AudioDir = folder` |

## ModelsListCommand, ModelsDownloadSettings, ModelsDownloadCommand, ModelsMoveSettings, ModelsMoveCommand

| Class | Behaviour |
|---|---|
| `ModelsListCommand` | Table of `ModelCatalog.Models`: name (bold green when active), size, `downloaded` / `-` and `(active)`, description; then the models folder. "Active" means `Model.Path` is empty and the name matches. |
| `ModelsDownloadSettings` | `[NAME]` (default: the configured model), `--use` (also make it the configured model), `--diarization` (also the diarization models). |
| `ModelsDownloadCommand` | Unknown name → exit 1. Downloads with `Ui.DownloadModelAsync` unless the file exists; `--use` saves the choice. **Always** fetches the small VAD model when missing, even with `Model.UseVad` off (comment in the code: unlike the other commands). Fetches diarization models with `--diarization` or when diarization is configured. Ctrl+C scope around it. |
| `ModelsMoveSettings` | `<FOLDER>`; environment variables allowed. |
| `ModelsMoveCommand` | `FolderMove.Run(...)`, then prints each file moved with its size in MB and a total in GB. |

## RecordingsMoveSettings, RecordingsMoveCommand, RecordingsExportSettings, RecordingsExportCommand

`recordings move` is `FolderMove` over `SessionStore.MoveAll` (it moves pending recordings too).

`recordings export` saves the audio of meetings transcribed **before** `Output.TranscriptAudio` existed (or was
on) next to their transcripts, and links it from them:

```csharp
var kinds = settings.Audio is null ? options.Output.TranscriptAudio : TranscriptAudioKinds.Split(settings.Audio);
if (!kinds.All(TranscriptAudioKinds.IsKnown) || kinds.Count == 0)
{
    Ui.Error($"Choose the audio to save: {string.Join(", ", TranscriptAudioKinds.All)}.");
    return 1;
}
```

Then it selects sessions that are `Done`, whose transcript still exists and has no audio file yet
(`MeetingAudioExporter.FilesOf(...)` is empty), repairs each track's WAV header (`WavFile.RepairHeader`: when the
process died while recording, the header's sizes were never finalized), exports (`Meeting` = both sides mixed, `Me`, `Others`;
MP3 or WAV) and calls `TranscriptWriter.LinkAudioFiles` to add the links to the transcript. Running it twice
does nothing the second time ("Every transcript with a recording already has its audio next to it."). See
[core-audio.md](core-audio.md) and [core-output.md](core-output.md).

`--format <FORMAT>` is typed `AudioFileFormat?` (an enum): Spectre converts `Wav` or `Mp3` itself and refuses
anything else with a parse error.

## DevicesCommand

A table of `AudioDevices.List()`: type (Microphone / Speakers), name, default, and the endpoint id in grey, plus
a hint that part of a name is enough for `Audio.MicDevice`. See [audio endpoints](../08-concepts/audio-endpoints-and-sessions.md).

## StartupEnableCommand, StartupDisableCommand, StartupStatusCommand

| Class | Behaviour |
|---|---|
| `StartupEnableCommand` | Refuses unless the running file is `earshot.exe` (under `dotnet run` the process is `dotnet.exe` or a dll host; registering that would start the wrong thing). Calls `StartupRegistration.Enable(exe)`, which writes `"<exe>" run --background` to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. |
| `StartupDisableCommand` | Deletes the value (no error if missing). |
| `StartupStatusCommand` | Shows the registered command or "disabled". |

The value's name is `Earshot`, or a name derived from `EARSHOT_HOME` for a portable copy (commit `ffd3ac5`), or
`EARSHOT_STARTUP_NAME` (tests), so a test or portable copy never replaces the installed one's entry. See
[Windows registry](../08-concepts/windows-registry.md) and [core-platform.md](core-platform.md).

## UpdateSettings and UpdateCommand

`--check` only checks. The command prints the current version, checks GitHub Releases under a spinner
(`HttpRequestException` → exit 1), and then:

- no update → "You have the latest version.", exit 0;
- `--check` → shows the new version and its release page, exit 0;
- `!updater.CanSelfUpdate` (running from source) → warning, exit 0;
- otherwise downloads with a progress bar (description, bar, percentage, bytes), `updater.Install(file)`
  (the download is checked against the release's `.sha256` file, and refused without one; then the running file is
  renamed to `.old` and the new one moved into place; see [core-updates.md](core-updates.md)), and says that a
  running `earshot run` switches on its next restart. Exit 1 when the install failed.

Unlike the recorder's update loop, the command installs **at once**: the running process is a short command, and
Windows allows renaming a running executable.

## CleanupSettings and CleanupCommand

| Option | Meaning | Validation |
|---|---|---|
| `--dry-run` | Only list what would be deleted | — |
| `--days <DAYS>` | Override `Retention.Days` for this run | `Days is < 1` → "--days must be at least 1." |

`RetentionService.Run(options, now, dryRun)` returns the transcripts, audio files of kept transcripts, sessions and task lists deleted (or that
would be) and their size; each path is printed as `would delete` / `deleted`, then a summary. The summary names
only what is on: "N transcript(s) and N recording(s) older than D day(s)" when `Retention.Days > 0` (with ", N audio
file(s)" in the middle when there were any), "the tasks of N
meeting(s) older than K day(s)" when `TaskDetection.KeepDays > 0`, then the MB. `--days` changes only
`Retention.Days`. With `Retention.Days = 0` (and no `--days`) and `TaskDetection.KeepDays = 0`, nothing is deleted
("Retention is disabled ..."). This is the command that motivated strict parsing.

## TasksReplaySettings and TasksReplayCommand

`earshot tasks replay <meeting>` tries task detection on a recorded meeting, as if it were happening now. The
meeting, its transcript and `config.json` are not changed: `TaskDetection.Enabled` is set to true **for this run
only**, and the tasks go to another folder. The work is done by `TaskReplay.RunAsync`
([core-task-detection.md](core-task-detection.md#trying-it)).

| Option | Default | Meaning |
|---|---|---|
| `<meeting>` | — | A recorded meeting: its folder, or its ID in the recordings folder (`20261209-090057-ms-teams`). |
| `--speed <N>` | 1 | How many times faster than real time; must be more than 0 and at most 20. |
| `--minutes <N>` | all | Only the first N minutes (then the final transcript is not read). |
| `--out <FOLDER>` | `%TEMP%\earshot-replay\<id>-HHmmss` | Where the replay is written. |
| `--provider <ID>` | `TaskDetection.Provider` | `summaries`, `local`, `anthropic`, `openai` or `google`, for this run. |
| `--model <ID>` | the configured one | Goes to `TaskDetection.AnthropicModel`, `OpenAIModel` or `GoogleModel` for that provider, else to `Details.Model` (the local model). |
| `--sensitivity <LEVEL>` | `TaskDetection.Sensitivity` | `strict`, `normal` or `broad`. |

After the overrides the options go through `ConfigValidator.Validate`; any error, an unknown meeting ("No recorded
meeting at ..."), or an `InvalidOperationException`/`IOException` from the replay prints `✗` and exits 1. At the end
it prints a table (said at, found after, task, asked by, project, questions), a summary line (tasks, model checks
and their average time, live passes and Whisper's average time, how long after being said tasks were found), and
writes `replay.json` (settings used, passes, tasks) in the output folder.

## SearchSettings and SearchCommand

| Option | Default | Meaning |
|---|---|---|
| `<query>` (string[]) | — | Words or quoted phrases; every one must appear (case and accents ignored). |
| `--since <WHEN>`, `--until <WHEN>` | — | `2026-12-01`, `today`, `yesterday`, `7d`, `2w`, `3m`. |
| `--app <APP>` | — | App or meeting title contains this. |
| `-n, --limit <N>` | 10 | Maximum meetings. |
| `--lines <N>` | 3 | Matching lines per meeting. |

**Rebuilding the query.** The shell already removed the quotes, so `"nota fiscal"` arrives as one element with a
space. The command puts quotes back around such elements before handing one string to
`TranscriptLibrary.Search`, so the phrase stays a phrase:

```csharp
var query = string.Join(' ', settings.Query.Select(q => q.Contains(' ', StringComparison.Ordinal) ? $"\"{q}\"" : q));
```

Each hit prints date, app, title, duration, the number of matching lines, the path, the meeting's details
(subject, tags...) when present, and the lines with their time and speaker (or `summary`). See
[text normalization and search](../08-concepts/text-normalization-and-search.md) and [core-output.md](core-output.md).

### Excerpt and Highlight

`Excerpt(text, terms, width = 160)` keeps about 160 characters around the first match: it finds the first
occurrence of any term in the **normalized** text (lower case, no accents), starts a third of the width before
it, and adds `…` at the cut ends.

`Highlight(text, terms)` is the interesting one: it must **escape** the text for markup *and* color the matches,
and the matching is accent-insensitive while the display keeps the accents.

```csharp
var plain = new StringBuilder(text.Length);
foreach (var c in text)
{
    var n = TranscriptLibrary.Normalize(c.ToString());
    plain.Append(n.Length == 1 ? n[0] : '\0');
}
```

1. Normalize **letter by letter**, so the folded string has exactly the same length as the original and an index
   in one is an index in the other (`é` → `e`; a character that normalizes to nothing becomes `\0`).
2. Mark every position covered by a term (`bool[] marked`).
3. Walk the text in runs of equally-marked characters, escape each run with `Markup.Escape`, and wrap marked runs
   in `[yellow]...[/]`.

Escaping per run, not the whole line, matters: escaping first and then inserting `[yellow]` would shift the
indexes (`[` becomes `[[`).

## McpCommand

`earshot mcp` is a [Model Context Protocol](../08-concepts/json-rpc-and-mcp.md) server for AI agents. It has two
behaviours, chosen by `Console.IsInputRedirected`:

- **Started by a person** (stdin is the keyboard): it prints how to connect an agent: `earshot connect claude` and
  `earshot connect codex`, and for Cursor, VS Code and others the JSON snippet with the real path of the executable,
  JSON-escaped by `JsonSerializer.Serialize(exe)`, which doubles the backslashes.
- **Started by an agent** (stdin is a pipe): it runs `McpServer.RunAsync(input, output, token)` over stdin/stdout
  with UTF-8 without BOM and `NewLine = "\n"`. The comment says it: *stdout carries the protocol only: nothing
  else may be written to it.* The transcripts folder is read through a lambda (`() => store.Load()...`), so a
  changed setting applies without restarting the server. So is `tasksEnabled: () => store.Load().TaskDetection.Enabled`:
  the task tools (`live_transcript`, `list_tasks`, `get_task`) are offered only while task detection is on. See
  [core-output.md](core-output.md) and [core-task-detection.md](core-task-detection.md).

## VoicesListCommand, VoicesAddSettings, VoicesAddCommand, VoicesRemoveSettings, VoicesRemoveCommand

| Class | Behaviour |
|---|---|
| `VoicesListCommand` | Each known voice with its number of samples and date added; where the library is stored ("on this computer only"). |
| `VoicesAddSettings` | `<name>`, then **either** `--transcript <FILE> --speaker <LABEL>` **or** `--audio <FILE>`. `Validate()` uses a tuple pattern: `({ }, { }, null) or (null, null, { })` is valid; any other combination gets "Use --transcript with --speaker, or --audio." |
| `VoicesAddCommand` | Needs the diarization models; calls `VoiceTeacher.FromAudio` or `FromTranscript`; prints how much speech was used, warns on little speech and on voices that are close to another known one (`SimilarVoices`, with the cosine score). See [core-diarization.md](core-diarization.md) and [embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md). |
| `VoicesRemoveSettings` / `VoicesRemoveCommand` | Removes by name and saves; an unknown name is an `Info` line but exit 1. |

## VocabularyTermsSettings, VocabularyListCommand, VocabularyAddCommand, VocabularyRemoveCommand, VocabularyReport

`<TERMS>` is a `string[]`: quote terms with spaces; commas also separate. Add and remove go through
`VocabularyList.Parse/Add/Remove` (Core) and save `config.json`; the running recorder picks the change up live
through `ConfigReloader` ("Applies from the next meeting").

`VocabularyReport.Print` measures the prompt Whisper will actually get (`WhisperTranscriber.BuildPrompt`) against
`VocabularyList.PromptBudgetCharacters` and warns when it is too long: Whisper reads only the **end** of its
prompt, so the first terms would be ignored. See [core-transcription.md](core-transcription.md).

## GpuStatusCommand, GpuInstallSettings, GpuInstallCommand, GpuRemoveCommand

| Class | Behaviour |
|---|---|
| `GpuStatusCommand` | Table: NVIDIA driver found, CUDA runtime installed (and where) or its download size, `Model.Runtimes` order, GPU choice (`Model.UseGpu`, `Model.GpuDevice`), and **what was last used**, read from the newest log line that `ModelLoadLog.IsLoadLine` recognizes. Suggests `gpu install` when an NVIDIA GPU is there without CUDA. |
| `GpuInstallSettings` | `--force`: download again. |
| `GpuInstallCommand` | No NVIDIA driver → exit 1. Downloads the CUDA packages with one progress bar per package (`ProgressTask` per package, max = its size), then moves `Cuda` to the front of `Model.Runtimes` and saves. Tells to restart a running Earshot. |
| `GpuRemoveCommand` | Needs Earshot closed (the DLLs may be loaded), deletes the runtime folder. |

See [GPU runtimes](../08-concepts/gpu-runtimes-cuda-vulkan.md) and [core-transcription.md](core-transcription.md).

## DetailsModelsCommand, DetailsDownloadSettings, DetailsDownloadCommand, DetailsRunSettings, DetailsRunCommand, DetailsKeySettings, DetailsKeyCommand

"Details" are a meeting's subject, tags, people and summary, written by a local language model (llama.cpp) or an
AI provider's API. These commands are the terminal side of [core-details.md](core-details.md).

| Class | Behaviour |
|---|---|
| `DetailsModelsCommand` | Two tables: the local models (size, in use, downloaded) and the providers' models (key hint like `key …x9F2` or `no key`, `in use` / `chosen`, `most capable` / `cheapest`, cost per hour of meeting). `ModelState` is `internal static` and builds that third column. A chosen model ID that is not in the catalog gets its own row ("see the provider's prices"). |
| `DetailsDownloadSettings` | `[model]`: a local model name (default: `Details.Model`). |
| `DetailsDownloadCommand` | Validates the name (`UnknownModel` builds "Unknown language model 'x'. Valid: ..."), downloads what is missing (llama.cpp and/or the model, SHA-256 checked) with one bar per file, and saves the chosen model **re-loading** the file first (`store.Load()` again) so it only changes `Details.Model`. |
| `DetailsRunSettings` | `[transcripts]`, `--since`, `--force`, `--provider`, `--model`, `--cpu`. |
| `DetailsRunCommand` | `ApplyOverrides` (for this run only), checks that the local model is downloaded or the provider usable (`DetailsGenerator.Problem`), selects transcripts (`SelectTranscripts`: the named ones, each must be an Earshot transcript; else those without details since `--since`), says whether each transcript will be **sent to a provider**, then `DetailsGenerator.DescribeAllAsync` with a callback that prints `3/12 <file> (41s)` and the details. Exit 1 if any failed or on Ctrl+C. |
| `DetailsKeySettings` | `[provider]`, `--remove`, `--test`; `Validate` refuses both flags together. |
| `DetailsKeyCommand` | Lists, tests or removes API keys in the Windows Credential Manager. **Keys are never typed here**: they are added in the app, so they stay out of the shell history (class comment). `--test` sends a one-word request per saved key; without a key nothing is sent. `Win32Exception` from the Credential Manager → exit 1. See [credential manager](../08-concepts/credential-manager.md). |

## ConnectSettings and ConnectCommand

`earshot connect <AGENT> [--remove]` lets Claude and Codex search and read the meetings when the user asks, without
pasting anything in a terminal. `AGENT` is `claude`, `codex` or `all`; `Validate()` refuses anything else. The command
hands the path of the installed `earshot.exe` to `AgentConnector`, prints one line per place changed and installs the
skill for that agent too. The app's setup and its *Connect* buttons run it, and the uninstaller runs
`connect all --remove` and `skill remove`. See [agent-skill.md](agent-skill.md#connecting-claude-and-codex-earshot-connect).

## SkillInstallSettings, SkillTarget, SkillTargets, SkillInstallCommand

Covered in depth in [agent-skill.md](agent-skill.md#how-it-is-installed). In short: `--agent` (validated by
`SkillTargets.TryParse`), `--project [FOLDER]` (a `FlagValue<string>`: the flag may come with or without a value)
and `--print`; the command reads the SKILL.md embedded in `earshot.exe` and writes it to each target folder.

## What if...?

| Situation | What happens |
|---|---|
| A typo in an option (`--dryrun`) | `CommandParseException` → `✗ Unknown option 'dryrun'...`, exit 1, nothing runs. |
| `config.json` has broken JSON | `ConfigStore.Load` throws `InvalidOperationException("Invalid configuration file ...")`. Commands using `Ui.LoadValidConfig` print it and exit 1; a few that call `Load()` directly (`status`, `models list/download`, `update`) let the global handler print it (and log it as unhandled). |
| `config.json` is valid JSON but a value is wrong | `ConfigValidator` lists every problem; the command prints them under "Invalid configuration (path):" and exits 1. The recorder does not start. |
| `earshot` while the recorder runs and a dashboard is open | The new process asks the open window to come forward and exits 0. |
| `earshot` while the Earshot app is open | Same: the app is brought to the front. |
| The Earshot app opens while a dashboard is open | The dashboard gives way ("Earshot is open in its app window...") and exits 0. |
| `earshot run --foreground` while the tray recorder runs | `TryAcquire` fails: "Earshot is already running.", exit 1. |
| The console window of `run --foreground` is closed | `ConsoleWindow.OnClose` cancels and blocks up to 4 s while the recording is finalized. |
| Ctrl+C twice in `record` | First: stops the recording and goes on to transcribe. Second (during transcription): stops it, audio kept. A third press, with no scope left: the process ends. |
| Ctrl+C during `recordings export` or `update` | No Ctrl+C scope there; .NET's default applies and the process ends at once. |
| The recorder is killed | `status.json` stays but becomes stale after 5 s; the dashboard shows "not running"; the mutex is freed by Windows; recordings are recovered at the next start (`RecoverUnfinished`, [core-pipeline.md](core-pipeline.md)). |
| An update is found while recording | Downloaded at once, installed only when the engine is idle, through a normal stop and a restart. |
| Task detection is turned on in the app while the recorder runs | `ConfigReloader` applies it; `UpdateTaskHotkey` registers the task shortcut; the detector follows the next live pass. No restart. |
| Another app already owns the task shortcut | `GlobalHotkey` logs a warning and shows "Shortcut unavailable" (with a tray); detection still runs, only the shortcut is missing. |
| The task shortcut is pressed with no meeting followed | Warning balloon "Task not marked"; nothing is written. |

## Settings that affect this module

| Key | Default | Used by |
|---|---|---|
| `Transcription.Enabled` | true | `run`, `record` (skip model checks when off). |
| `Updates.AutoCheck`, `Updates.AutoInstall`, `Updates.CheckIntervalHours`, `Updates.Repository`, `Updates.IncludePrereleases` | see [core-configuration.md](core-configuration.md) | `UpdateLoopAsync`, `update`. Restart-only. |
| `Retention.*` | 30 days; a new install keeps the transcripts and deletes only audio | `RetentionLoopAsync` (read each hour), `cleanup`, `status`. |
| `TaskDetection.KeepDays` | 30 | `RetentionLoopAsync`, `cleanup`: task lists older than that, once the meeting has ended. |
| `TaskDetection.Enabled`, `TaskDetection.Hotkey` | false, `Shift+Win+K` | The task shortcut of `run`, registered or changed live. `tasks replay` turns detection on for its own run. |
| `TaskDetection.Notify` | `each` | Task balloons: `each`, `quiet` (only the count when the meeting ends) or `off`. Read live. |
| `TaskDetection.Provider`, `Sensitivity`, the model IDs | see [core-configuration.md](core-configuration.md) | Overridden for one run by `tasks replay --provider/--sensitivity/--model`. |
| `Output.Notifications` | see core-configuration | Tray balloons, read live through a lambda. |
| `Screenshots.*` | enabled, `Shift+Win+X` | `run`, `record`. Restart-only. |
| `Output.TranscriptsDir`, `Output.AudioDir` | see core-configuration | Almost every command; `Output.AudioDir` is restart-only for a running recorder. |
| `EARSHOT_HOME` (environment) | unset | Moves all data and suffixes kernel object names, so a test or portable copy runs beside the installed one. See [environment variables](../08-concepts/environment-variables.md). |
| `EARSHOT_CONFIG` (environment) | unset | Points to a specific `config.json`. |
| `EARSHOT_REPLAY`, `EARSHOT_REPLAY_SPEED`, `EARSHOT_REPLAY_MINUTES` (environment) | unset | With `EARSHOT_HOME` only: `run` records a recorded meeting played again instead of a real call. |
| `EARSHOT_BACKGROUND`, `EARSHOT_DASHBOARD_HANDOVER` (environment) | set by Earshot itself | Process roles, see above. |

## Tests

| Test (class.method) | What it proves |
|---|---|
| `CommandTests.Status_shows_the_settings_the_meetings_not_transcribed_and_the_latest_transcripts` | `status` shows retention, a missing model, a failed session with its error and the retry hint, and recent transcripts. |
| `CommandTests.Status_without_pending_meetings_or_transcripts_shows_only_the_settings` | Empty blocks are not printed; "(defaults, not saved yet)". |
| `CommandTests.Exporting_recordings_needs_known_audio` (theory) | `recordings export --audio "Me, nope"` and `" , "` → exit 1 with the list of kinds. |
| `CommandTests.Startup_status_reads_its_own_registry_value` | `startup status` reads the value named by `EARSHOT_STARTUP_NAME`, not the real one. |
| `CommandTests.Models_list_marks_the_downloaded_and_the_configured_model` | The table marks `downloaded (active)` and `-`. |
| `CommandTests.Wrong_input_is_reported_like_every_other_error` | Validation and missing-file errors start with `✗`, exit 1, no `Error:`. |
| `CommandTests.A_mistyped_option_stops_the_command_instead_of_being_ignored` | `cleanup --dryrun` deletes nothing; multi-word `search` still works. |
| `CommandTests.Control_commands_without_earshot_running_say_so_and_succeed` | `skip --yes` and `stop` without a recorder: "Earshot is not running.", exit 0. |
| `CommandTests.Details_key_lists_tests_and_removes_keys_one_mode_at_a_time` | `details key` listing, `--test` without key sends nothing, `--remove` needs a provider, `--test --remove` refused, unknown provider. |
| `CommandTests.Details_models_marks_the_model_in_use_and_the_ones_only_chosen` | `in use` vs `chosen`. |
| `CommandTests.Details_run_says_what_is_wrong_before_writing_anything` | Unknown provider/model, invalid model ID, local model not downloaded. |
| `CommandTests.Models_move_moves_the_files_and_saves_the_new_folder` | Files moved, setting saved as typed. |
| `CommandTests.Moving_folders_waits_for_earshot_to_be_closed` | With the `Run` mutex held, `models move`, `recordings move`, `gpu remove` all refuse with their reason; settings unchanged. |
| `CommandTests.Recordings_move_moves_the_meetings_and_saves_the_new_folder` | A session folder is moved and the setting saved. |
| `CommandTests.Recordings_export_saves_the_audio_next_to_the_transcript_and_links_it` | Unknown kind refused; `Meeting, me` as WAV writes `.wav` and `.me.wav` and links them; a second run does nothing. |
| `ConfigWizardTests.Asks_each_question_in_order_and_saves_the_answers` | The 13 questions in order (keys pushed into a `TestConsole`), a refused answer re-asked, every answer saved. |
| `ConfigWizardTests.The_models_already_downloaded_are_marked_in_the_list` | `[downloaded]` shown literally. |
| `ConfigWizardTests.Models_move_to_the_new_folder_only_once_the_answers_are_valid` | Invalid answers move nothing; valid ones move the models. |
| `RunCommandTests.The_status_is_redrawn_after_each_wait_until_done_and_once_more_at_the_end` | `ShowLiveAsync`: first frame before the loop, one read per turn, last frame with `showLast`. |
| `RunCommandTests.Leaving_on_a_status_does_not_show_it_nor_read_another` | `leave` stops without drawing that snapshot. |
| `RunCommandTests.Nothing_but_the_first_frame_when_already_done` | One read only. |
| `RetentionTextTests` | What `status` says about the retention in four configurations. |
| `ConnectTests.*` | See [agent-skill.md](agent-skill.md#tests). |
| `SkillInstallTests.*` | See [agent-skill.md](agent-skill.md#tests). |

[`CliRunner`](../../../../tests/Earshot.Tests/Support/CliRunner.cs) runs the **real** `earshot.exe` built next
to the tests, with `EARSHOT_HOME` = a temp folder (own settings, data **and kernel object names**, so the
user's running Earshot is never touched), `EARSHOT_STARTUP_NAME` = a random name, `EARSHOT_LANG=en`,
`NO_COLOR=1` and `COLUMNS=240`; stdin is redirected and closed (so `Ui.Interactive` is false), and ANSI escape
codes are stripped from the captured output. The wizard tests instead swap `AnsiConsole.Console` for a
`TestConsole`, which is why they belong to the non-parallel "Static console" collection.

## Self-check

1. Why does `earshot run --background` start a second process instead of becoming the recorder directly?
   <details><summary>Answer</summary>`earshot.exe` is a console program, so when the Run key starts it at logon Windows opens a console window. The first process starts a copy with <code>CREATE_NO_WINDOW</code> and <code>EARSHOT_BACKGROUND=1</code>, then exits so its window disappears; the copy becomes the tray recorder.</details>
2. What did `config.UseStrictParsing()` fix, and why was it dangerous before?
   <details><summary>Answer</summary>Without it, Spectre puts unknown options in <code>Remaining</code> and runs the command anyway. <code>earshot cleanup --dryrun</code> (typo) ran a real clean-up and deleted files. Now it fails with "Unknown option" and exit 1.</details>
3. Which exceptions are *not* written to the log by the exception handler, and why?
   <details><summary>Answer</summary><code>CommandParseException</code> and <code>CommandRuntimeException</code> (parsing and <code>Validate()</code> errors): they are wrong input for the user to fix, not failures of Earshot. They are still shown with "✗".</details>
4. Why does `RecordCommand` call `cts.Dispose()` explicitly after the recording?
   <details><summary>Answer</summary>Ctrl+C goes to every open, not-yet-cancelled scope. Disposing the recording's scope removes it, so the next Ctrl+C reaches the transcription's scope and stops the transcription (keeping the audio) instead of being swallowed.</details>
5. How does the dashboard know what the recorder is doing, and how does it know the recorder died?
   <details><summary>Answer</summary>It reads <code>status.json</code>, written atomically every second by the recorder. On a normal stop the recorder deletes it; if the recorder died, the snapshot's <code>UpdatedAt</code> becomes older than 5 s (<code>IsStale</code>) and the dashboard shows "Earshot is not running."</details>
6. Where is an update actually installed when the recorder finds one, and why there?
   <details><summary>Answer</summary>In <code>Program.cs</code>, after <code>app.RunAsync</code> returned. The update loop only sets <code>RestartRequest.Pending</code> and cancels the recorder once it is idle, so the normal shutdown finalizes the recording; the swap happens with no file open, then the same command is restarted (hidden for the background recorder).</details>
7. What is the exit-code rule for control commands like `stop` and `skip`?
   <details><summary>Answer</summary>0 when what was asked now holds, even if nothing had to be done (nothing is recorded when Earshot is not running); 1 when it does not hold (still finishing) or the input was wrong (e.g. <code>skip</code> without <code>--yes</code> and without a console).</details>
8. Why does `SearchCommand.Highlight` normalize the text character by character?
   <details><summary>Answer</summary>To keep the folded text the same length as the original, so match positions found in the accent-free text are valid positions in the displayed text; then each run is escaped separately so markup tags never shift indexes.</details>
