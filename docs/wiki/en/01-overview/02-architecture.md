# Architecture

[← What Earshot does](01-what-earshot-does.md) · [Overview](01-what-earshot-does.md) · [Home](../README.md) · Next: [The life of a meeting →](03-life-of-a-meeting.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

This page is the map. It shows how the solution is laid out, why there are three projects, how the folders and
namespaces are organized, how several processes drive **one** recorder, who starts whom, where data lives, how
logging and errors are handled, and which parts of `Earshot.Core` depend on which. Each module has its own page
in [Modules](../03-modules/README.md); this page explains how they fit together.

> 📖 **From scratch:** [Process and thread](../08-concepts/process-and-thread.md),
> [Named kernel objects](../08-concepts/named-kernel-objects.md) and
> [Inter-process communication](../08-concepts/inter-process-communication.md) explain the Windows ideas this
> page uses.

---

## Solution layout

```
Earshot/
├── Earshot.slnx                ← the solution (new XML format): 3 projects in /src/, 2 in /tests/
├── Directory.Build.props       ← settings every project inherits (framework, nullable, warnings as errors...)
├── Directory.Packages.props    ← every NuGet package version, in one place (Central Package Management)
├── .editorconfig               ← style: file-scoped namespaces, 4 spaces, LF line endings
├── config.example.json         ← every configuration key with its default (checked by a test)
├── src/
│   ├── Earshot.Core/           ← library: all logic, no UI
│   ├── Earshot.Cli/            ← earshot.exe: commands, dashboard, background recorder, tray
│   └── Earshot.App/            ← earshot-app.exe: WPF window over the recorder
├── tests/
│   ├── Earshot.Tests/          ← xUnit tests of Core and Cli (synthetic audio only)
│   └── Earshot.App.Tests/      ← xUnit tests of the app (texts, themes, settings, pages)
├── installer/                  ← NSIS per-user installer and its build script
├── skills/analyze-meeting/     ← the agent skill, embedded into earshot.exe
├── .github/workflows/          ← CI, automatic release, release
└── .signpath/                  ← code-signing configuration
```

### `Earshot.slnx`

`.slnx` is the XML solution format that replaces the old text `.sln`. It only lists the projects, grouped in
solution folders `/src/` and `/tests/`, plus "Solution Items" (the two props files, `.editorconfig`,
`.gitignore`). Nothing in the build depends on the solution: `dotnet build` of a project works alone.

### `Directory.Build.props`

MSBuild imports a file with this name automatically into every project below its folder. Earshot's sets:

```xml
<!-- v1 is Windows-only: WASAPI capture + registry-based microphone detection. -->
<TargetFramework>net11.0-windows</TargetFramework>
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
<LangVersion>latest</LangVersion>
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<InvariantGlobalization>false</InvariantGlobalization>
<Deterministic>true</Deterministic>
<DebugType>embedded</DebugType>
<!-- ... -->
<Version>0.1.0</Version>
<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
<!-- Normalizes source paths embedded in binaries (no local folder names in releases). -->
<ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
<PathMap Condition="'$(GITHUB_ACTIONS)' != 'true'">$(MSBuildThisFileDirectory)=/_/</PathMap>
```

What each line buys:

| Setting | Why |
|---|---|
| `net11.0-windows` + `win-x64` | Windows APIs (WASAPI, registry, Credential Manager, WinForms tray, WPF) and one native runtime set. |
| `Nullable=enable` + `TreatWarningsAsErrors` | A possible `null` dereference is a **build error**, not a warning to ignore. |
| `InvariantGlobalization=false` | Real cultures are needed: the app speaks three languages and dates are formatted. |
| `Deterministic`, `PathMap`, `ContinuousIntegrationBuild` | Same source → same binary; no `C:\Users\<name>\...` paths inside released files (privacy). |
| `DebugType=embedded` | The PDB travels inside the DLL: stack traces in the log have line numbers without extra files. |
| `Version` 0.1.0 + `IncludeSourceRevision...=false` | The real version is passed by the release workflow; `AppInfo.Version` reads the informational version and cuts anything after `+`. |

### `Directory.Packages.props`

With `ManagePackageVersionsCentrally=true`, project files say `<PackageReference Include="NAudio.Wasapi" />`
**without** a version; the version lives once in this file. That keeps Core, Cli, App and the tests on the same
version of everything. The packages, grouped by who uses them:

| Used by | Packages |
|---|---|
| Core: audio | `NAudio.Core`, `NAudio.Wasapi` 3.3.0 |
| Core: speech | `Whisper.net` 1.9.1 (runtimes `Whisper.net.Runtime`, `.Vulkan`, optional `.Cuda` are referenced by the Cli, which is the executable that loads them) |
| Core: diarization | `org.k2fsa.sherpa.onnx` 2.0.3 |
| Core: AI providers | `Microsoft.Extensions.AI.Abstractions`, `Anthropic`, `Microsoft.Extensions.AI.OpenAI`, `Google.GenAI` |
| Cli | `Spectre.Console`, `Spectre.Console.Cli` 0.57.2 |
| App | `MahApps.Metro`, `MahApps.Metro.IconPacks.Material`, `CommunityToolkit.Mvvm` |
| Tests | `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `coverlet.collector`, `Spectre.Console.Testing` |

Publishing (single file, trimming, ReadyToRun) is configured in each executable's `.csproj` and explained in
[.NET publishing](../02-fundamentals/06-dotnet-publishing.md) and [Build and publish](../05-operations/01-build-and-publish.md).

---

## Three projects, and why Core has no UI

```mermaid
flowchart TB
    CLI["Earshot.Cli<br/>earshot.exe<br/>Spectre.Console + WinForms tray"] --> CORE["Earshot.Core<br/>(library, no UI)"]
    APP["Earshot.App<br/>earshot-app.exe<br/>WPF + MahApps"] --> CORE
    T1["Earshot.Tests"] --> CORE
    T1 --> CLI
    T2["Earshot.App.Tests"] --> APP
```

- **`Earshot.Core`** is a plain class library. It references audio, speech and AI packages, but **no** UI
  framework: no Spectre, no WinForms, no WPF. It talks to the outside world through return values, events
  (`RecordingEngine.TranscriptWritten`, `Log.Written`), `IProgress<T>` callbacks and files.
- **`Earshot.Cli`** (`AssemblyName` = `earshot`) is the console executable. It also uses Windows Forms, but only
  for the tray icon and the screenshot shortcut (`UseWindowsForms`, with the global `System.Windows.Forms` and
  `System.Drawing` usings removed "to avoid clashes with Spectre types").
- **`Earshot.App`** (`AssemblyName` = `earshot-app`) is a WPF `WinExe`.

Why the split matters:

1. **Two front ends, one engine.** The app arrived after the CLI (commit `38d84ea`, "Add the Earshot app, a
   window over the recorder"). Just before it, commit `7415205` moved "recorder control, the one-window lock and
   voice teaching" from the CLI into Core: "The command line and the coming app need the same pieces". Because
   Core had no UI, the move was a pure relocation.
2. **Testability.** Core can be tested with fakes (`IMicUsageSource`, `IAudioRecorder`, `ITranscriber`,
   `ISpeakerDiarizer`) and a `TimeProvider`, without a console or a window. See [Tests](../04-tests/01-tests.md).
3. **Publishing constraints differ.** The CLI is trimmed and ReadyToRun-compiled; WPF "does not support
   trimming", so the app is not (comments in both `.csproj` files). Keeping UI out of Core keeps Core
   trimming-friendly.
4. **`InternalsVisibleTo`.** Core exposes its `internal` members to `Earshot.Tests`; Cli to `Earshot.Tests`;
   App to `Earshot.App.Tests`. Tests can reach `internal static` helpers (e.g. `LiveTranscription.MinCovered`,
   `EarshotPaths.KernelObjectName(name, home)`) without making them public.

---

## Folders, features and namespaces

The rule is **one folder per feature**, and **the namespace follows the folder** (`Earshot.Core.Audio`,
`Earshot.Cli.Background`...). Files use file-scoped namespaces (`namespace X;`), enforced by `.editorconfig`.
A big class can be split with `partial` into files named after the part: `RecordingEngine.cs`,
`RecordingEngine.Pause.cs`, `RecordingEngine.Queue.cs` (commit `75483ef`, "the engine's pause and queue in
files of their own").

### `src/Earshot.Core`

| Folder / file | Namespace | What lives there | Module page |
|---|---|---|---|
| `Configuration/` | `Earshot.Core.Configuration` | `EarshotOptions` and its sections, `ConfigStore`, `ConfigValidator`, `ConfigPath` (dotted keys), `LiveConfig`/`ConfigReloader`, `EarshotPaths`, `FileNameTemplate` | [core-configuration](../03-modules/core-configuration.md) |
| `Detection/` | `Earshot.Core.Detection` | Who uses the microphone (`AudioSessionMicUsageSource`, `RegistryMicUsageSource`, `CompositeMicUsageSource`), `MicActivityTracker` (start/end/switch events), meeting titles from window titles | [core-detection](../03-modules/core-detection.md) |
| `Audio/` | `Earshot.Core.Audio` | `DualTrackRecorder` (WASAPI mic + loopback), `TrackWriter`, `WavFile`/`PcmTrackReader`, `SampleConverter`, `AudioDevices`, `RestartBudget`, `MeetingAudioExporter` (MP3), `ReplayRecording` (a test copy plays a recorded meeting as if live) | [core-audio](../03-modules/core-audio.md) |
| `Transcription/` | `Earshot.Core.Transcription` | `WhisperTranscriber`, VAD and speech regions, `ChunkCache`, echo and hallucination filters, model catalog/recommendation/download/move, GPU and CUDA runtime, vocabulary, `TranscriptSegment`/`TranscriptMerger` | [core-transcription](../03-modules/core-transcription.md) |
| `Diarization/` | `Earshot.Core.Diarization` | `SherpaSpeakerDiarizer`, windows and their cache, `SpeakerLinker`, `SpeakerAssigner`, voice prints, `VoiceLibrary`, `VoiceTeacher`, `SpeakerRecognizer` | [core-diarization](../03-modules/core-diarization.md) |
| `Pipeline/` | `Earshot.Core.Pipeline` | `RecordingEngine` (the always-on loop), `SessionInfo`/`SessionStore`, `SessionTranscriber`, `LiveTranscription`, `IMeetingCompanion`/`LivePace`/`LiveTranscript` (`MeetingCompanion.cs`), `StatusFile`, `PauseState`, `SessionHook`, progress types | [core-pipeline](../03-modules/core-pipeline.md) |
| `Output/` | `Earshot.Core.Output` | `TranscriptWriter`, `TranscriptFormat`, `TranscriptLibrary` (list and search), meeting details files, `McpServer` | [core-output](../03-modules/core-output.md) |
| `Details/` | `Earshot.Core.Details` | Meeting details: `DetailsGenerator`, `LlamaServer`, `ApiDetails`, prompts and catalogs | [core-details](../03-modules/core-details.md) |
| `TaskDetection/` | `Earshot.Core.TaskDetection` | Task detection (off by default): `TaskDetector` (the companion), `TaskPrompt`, `TaskModels`/`ITaskModel`, `TaskFile`/`TaskStore`, `AgentHandoff`, `TaskReplay` | [core-task-detection](../03-modules/core-task-detection.md) |
| `Platform/` | `Earshot.Core.Platform` | Windows glue: `EngineControl`, `FrontWindow`, `ChildProcessJob`, `Executables`, `StartupRegistration`, `ApiKeyVault`, `Hotkey`, `Shell`, `AppPageRequest` | [core-platform](../03-modules/core-platform.md) |
| `Retention/` | `Earshot.Core.Retention` | `RetentionService` | [core-retention](../03-modules/core-retention.md) |
| `Updates/` | `Earshot.Core.Updates` | `UpdateService` (GitHub Releases, swap of the running exe) | [core-updates](../03-modules/core-updates.md) |
| `Diagnostics/` | `Earshot.Core.Diagnostics` | `Log` | [core-shared](../03-modules/core-shared.md) |
| `Agents/` | `Earshot.Core.Agents` | `AgentConnector` (puts Earshot's MCP server in Claude's and Codex's settings, and takes it out), `ClaudeDesktopConfig`, `CodexConfig` | [agent-skill](../03-modules/agent-skill.md#connecting-claude-and-codex-earshot-connect) |
| root files | `Earshot.Core` | `AppInfo` (name, version), `Durations`, `HashedDownload`/`DownloadInterruptedException`, `JsonCacheFile`/`CacheKey`, `SafeFile` | [core-shared](../03-modules/core-shared.md) |

### `src/Earshot.Cli`

| Folder | Namespace | What lives there | Module page |
|---|---|---|---|
| `Program.cs` | (top-level statements) | Console setup, after-update cleanup, the Spectre `CommandApp` with every command, release of the recorder lock, restart after an update | [cli-program-and-commands](../03-modules/cli-program-and-commands.md) |
| `Commands/` | `Earshot.Cli.Commands` | One file per command or command group (`RunCommand`, `StopCommand`, `ControlCommands` = pause/resume/skip, `RecordCommand`, `TranscribeCommand`, `ConfigCommands`, `ConnectCommand`, `TasksCommands` = `tasks replay`...) | [cli-program-and-commands](../03-modules/cli-program-and-commands.md) |
| `Background/` | `Earshot.Cli.Background` | `BackgroundMode` (start the invisible recorder), `TrayIcon` | [cli-background-and-tray](../03-modules/cli-background-and-tray.md) |
| `Infrastructure/` | `Earshot.Cli.Infrastructure` | `Ui` (messages, config loading, model checks), `Dashboard` (rendering), `DashboardWindow`, `ConsoleWindow` (Win32 console), `CtrlCCancellation`, `StaMessageLoop`, `GlobalHotkey` (the task shortcut), `AfterUpdate`, `RestartRequest` | [cli-program-and-commands](../03-modules/cli-program-and-commands.md), [cli-background-and-tray](../03-modules/cli-background-and-tray.md) |
| `Screenshots/` | `Earshot.Cli.Screenshots` | `ScreenshotHotkey`, `WindowCapture`, `CaptureFeedback`, `Tones` | [cli-screenshots](../03-modules/cli-screenshots.md) |

### `src/Earshot.App`

| Folder | Namespace | What lives there | Module page |
|---|---|---|---|
| `App.xaml(.cs)` | `Earshot.App` | Startup: one window at a time, setup or main window, reopen after update | [app-shell-and-services](../03-modules/app-shell-and-services.md) |
| `Services/` | `Earshot.App.Services` | `EngineClient` (talks to the recorder), `SettingsService`, `AppPreferences`, `ThemeService`, `AppUpdater`, `DetailsService`, `ModelSetup`, `DownloadEstimate`, `DownloadProblem`, `Dialogs` | [app-shell-and-services](../03-modules/app-shell-and-services.md) |
| `ViewModels/` | `Earshot.App.ViewModels` | One view model per page, plus `Common.cs` (`StatusMonitor`, `Notifier`) | [app-pages](../03-modules/app-pages.md) |
| `Views/` | `Earshot.App.Views` | XAML pages and windows | [app-pages](../03-modules/app-pages.md) |
| `Controls/`, `Themes/`, `Localization/` | `Earshot.App.Controls`, `.Localization` | `SettingRow`, `HelpButton`, converters; light/dark resource dictionaries; `Loc` and the strings of three languages | [app-shell-and-services](../03-modules/app-shell-and-services.md) |

---

## Static helpers vs. instances

Core has about 60 `static class`es and about 40 instance classes. The choice follows a simple rule you can
check against any file:

| Kind | When | Examples |
|---|---|---|
| **`static class`** | Pure functions (input → output, no hidden state) | `TranscriptMerger.Merge`, `EchoFilter.Remove`, `SpeakerAssigner.Assign`, `MicActivityTracker.Matches` (an `internal static` helper), `FileNameTemplate`, `ConfigPath` |
| **`static class`** | One-per-process resources, which really are global | `Log` (one log file), `EngineControl` (one recorder lock per process), `FrontWindow` (one window role), `ChildProcessJob` (one job object, created lazily), `EarshotPaths` |
| **`static class`** | Small file formats read/written in one call | `StatusFile`, `PauseState`, `MeetingVoices`, `WavFile`, `TaskStore`, `AppPageRequest` |
| **instance** | Things with a lifetime and resources to release (`IDisposable`) | `DualTrackRecorder`, `TrackWriter`, `WhisperTranscriber` (a loaded model), `SherpaSpeakerDiarizer`, `LlamaServer` (a child process), `PcmTrackReader` |
| **instance** | Things with state that changes over time | `RecordingEngine`, `MicActivityTracker`, `LiveTranscription`, `ConfigReloader`, `SessionStore`, `TaskDetector` |
| **instance behind an interface** | Seams for tests | `IMicUsageSource`, `IAudioRecorder`, `ITranscriber`, `ISpeakerDiarizer`, `IVoiceEmbedder`, `IMeetingTitleSource`, `ITaskModel`, `IMeetingCompanion` (also how task detection plugs into the engine) |

Instances are created by hand (`new`), not by a dependency-injection container. The composition root of the
recorder is one method, `RunCommand.RunEngineAsync`:

```csharp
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

Note the **factories** (`Func<IAudioRecorder>`, `Func<ITranscriber>`): the engine creates a fresh recorder for
each meeting and a fresh transcriber for each job, and disposes it after, so a model or an audio device is held
only while needed. Tests pass factories that return fakes.

`Companion` is the one optional piece: an `IMeetingCompanion` the engine asks for the pace of its live passes and
tells what happens to each meeting, never waiting for it ([Task detection](../03-modules/core-task-detection.md)).
`ReplayRecording` is used only when both `EARSHOT_HOME` and `EARSHOT_REPLAY` are set.

The app's view models use `virtual` methods on `EngineClient` for the same purpose: tests subclass it (see
`tests/Earshot.App.Tests/Support/Fakes.cs`).

---

## One recorder, many controllers

This is the most important architectural idea in Earshot. **Exactly one process records**: the one started as
`earshot run --background` (or `earshot run --foreground`). Everything else (the terminal dashboard, the tray
menu, `earshot stop/pause/resume/skip/retry`, the WPF app, the MCP server) is a **controller** or a
**viewer** of that one process.

```mermaid
flowchart LR
    subgraph REC["Recorder process (earshot.exe run --background)"]
        E[RecordingEngine]
        M(("mutex<br/>Local\Earshot.Run"))
        EV(("events<br/>Stop, Retry,<br/>Pause, Skip"))
        S[PublishStatusAsync]
    end
    SJ[("status.json")]
    PJ[("pause.json")]
    S -->|"every 1 s"| SJ
    CLI["earshot stop / pause /<br/>resume / skip / retry"] -->|"Set()"| EV
    APP["earshot-app.exe<br/>EngineClient"] -->|"Set()"| EV
    CLI -->|write| PJ
    APP -->|write| PJ
    PJ -->|"read on Pause event"| E
    SJ --> APP
    SJ --> DASH["earshot (dashboard)"]
    SJ --> MCP["earshot mcp"]
    APP -.->|"TryOpenExisting = running?"| M
    CLI -.->|"TryOpenExisting = running?"| M
    TJ[("tasks.json<br/>(mutex Local\Earshot.Tasks)")]
    E -->|"task detection"| TJ
    APP -->|"sent, dismissed, paused"| TJ
```

The mechanisms, each from [Inter-process communication](../08-concepts/inter-process-communication.md):

| Need | Mechanism | Code |
|---|---|---|
| "Is the recorder running?" and "only one may run" | A **named mutex** used as a presence token | `EngineControl.TryAcquire`, `IsRunningElsewhere` |
| "Stop", "retry failed", "reread the pause", "skip this meeting" | **Named auto-reset events** | `EngineControl.Request*` / `Listen*` |
| "What is it doing?" | A **JSON file** rewritten every second | `StatusFile.Write` / `Read` |
| Data that goes with a command (until when to pause) | A **JSON file** + an event to say "reread it" | `PauseState` + `RequestPauseReload` |
| Two writers of one file (the recorder adds tasks, the app marks them sent or dismissed) | A **named mutex** `Local\Earshot.Tasks` held while reading, changing and writing, waited up to 30 s, never written without (`IOException` instead) | `TaskStore.Update`, `UpdateMeeting`, `Move` |
| "Open the app on this page" (a tray balloon about a task) | A **small file** read once | `AppPageRequest` (`open-page.txt`, ignored after a minute) |

### The lock: `EngineControl`

```csharp
private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
// ...
/// <summary>True when another process runs the recorder (holds its lock).</summary>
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

/// <summary>Takes the recorder's lock for this process; false when another process holds it.</summary>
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

Line by line:

- `KernelObjectName("Run")` gives `Local\Earshot.Run` (or `Local\Earshot.Run.<16 hex chars>` with
  `EARSHOT_HOME`). `Local\` means "in my logon session", so two users signed in on the same PC each get their
  own recorder. See [Named kernel objects](../08-concepts/named-kernel-objects.md).
- `IsRunningElsewhere` does **not** wait on the mutex. It only asks "does an object with this name exist?". A
  kernel object exists while at least one handle to it is open, and the recorder keeps its handle open for its
  whole life. When the recorder exits (even by a crash), Windows closes its handles and the name disappears.
- `TryAcquire` creates the mutex. `createdNew` is the real answer: `true` means nobody had it. When it is
  `false`, the handle is closed at once, so this process does not keep the object alive.
- The first line of `IsRunningElsewhere` answers `false` inside the recorder itself, so code that checks "is
  another recorder running?" never sees itself.

`Program.cs` releases the lock in a `finally` around the whole command, before an update restart starts the
next version:

```csharp
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}
```

`Release` calls `ReleaseMutex()` inside `try/catch (ApplicationException)`: a mutex belongs to the **thread**
that took it, and after an `await` the code may be running on another thread, where `ReleaseMutex` throws.
Ignoring that is safe here because the mutex is used as a presence token: what matters is `Dispose()`, which
closes the handle and lets the name disappear. (`FrontWindow`, below, needs real ownership and solves the thread
problem differently.)

### The signals: named events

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

private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

- The **recorder creates** each event (`new EventWaitHandle(..., name)` creates or opens) when it starts
  listening. A **controller only opens** it (`TryOpenExisting`); if it does not exist, no recorder is
  listening, and `Request*` returns `false` ("Earshot is not running").
- `AutoReset`: one `Set()` releases exactly one wait and the event goes back to non-signaled by itself.
- `ThreadPool.RegisterWaitForSingleObject` waits **without a dedicated thread**: the thread pool watches many
  handles at once and runs the callback on a pool thread when the event is set. `once: true` for Stop (one stop
  is enough), `false` for the others (they can come many times).

Wiring in `RunCommand.RunEngineAsync`:

```csharp
using var stopListener = EngineControl.ListenForStop(() =>
{
    Log.Info("Stop requested.");
    cts.Cancel();
});
// ...
using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
```

An event carries **no data**. When data is needed, it goes in a file first. "Pause for 30 minutes" is:

```mermaid
sequenceDiagram
    participant C as earshot pause --minutes 30
    participant F as pause.json
    participant R as Recorder
    C->>F: PauseState.Write(LocalDir, now+30min)
    C->>R: EngineControl.RequestPauseReload() (Set event)
    R->>F: ApplySavedPause() → PauseState.Read
    R->>R: PauseUntil(until): EndSession, state = Paused
    Note over R: the next status.json shows PausedUntil
```

The file also makes the pause **survive a restart** (an automatic update restarts the recorder; it reads
`pause.json` at start in `RunAsync` → `ApplySavedPause`), which is why it was chosen over passing the
duration some other way (commit `f13cf13`: "the pause is saved, so a restart (e.g. an automatic update) stays
paused").

### The status: `status.json`

The recorder publishes a `StatusSnapshot` every second:

```csharp
private static async Task PublishStatusAsync(Func<StatusSnapshot> snapshot, Task engineTask)
{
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
}
```

`StatusFile.Write` goes through `SafeFile.WriteAllTextAtomic` (write `status.json.tmp`, then
`File.Move(..., overwrite: true)`), so a reader sees the old snapshot or the new one, never half of one. See
[Atomic file writes](../08-concepts/atomic-file-writes.md). Readers open it with
`FileShare.ReadWrite | FileShare.Delete` so they never block the writer's move, and treat any I/O or JSON error
as "no status" (`null`).

With task detection on, the snapshot also has `Tasks`, a `TaskDetectionStatus` written by `TaskDetector.Status()`:

| Field | Content |
|---|---|
| `State` | `setup` (the model cannot be used: no key, not downloaded, transcription off), `ready`, `listening`, `paused`, `error`, `finishing` |
| `Count`, `New` | How many tasks the current (or last) meeting has, and how many are still new |
| `Revision` | The task file's revision: the app reads the file again only when it changes |
| `File`, `LiveTranscript` | Paths of the meeting's `tasks.json` and `live.md` (the MCP tools `list_tasks` and `live_transcript` read them) |
| `Model`, `Problem`, `Paused` | The model's name, why it cannot run or why the last check failed, and whether the user paused detection for this meeting |

**Never what was said**: counts and paths only. With detection off, `Tasks` is `null`.

A snapshot older than `StatusSnapshot.StaleAfter` (5 s) is considered **stale**: the file may be left over from
a recorder that was killed before its `finally` deleted it. That is why every reader checks **both** the mutex
and the age:

```csharp
// EngineClient (the app)
public virtual StatusSnapshot? Status()
{
    if (!IsRunning)
    {
        return null;
    }

    var status = StatusFile.Read();
    return status is null || status.IsStale(DateTimeOffset.Now) ? null : status;
}
```

### The app's side: `EngineClient`

[`EngineClient`](../../../../src/Earshot.App/Services/EngineClient.cs) is the app's whole contact with the
recorder. Every method maps to one of the mechanisms above:

| Method | Does |
|---|---|
| `IsRunning` | `EngineControl.IsRunningElsewhere()` |
| `Status()` | `StatusFile.Read()` unless stale or not running |
| `Start()` | starts `earshot.exe run --background` with `EARSHOT_BACKGROUND=1` and `CreateNoWindow`, then `EngineControl.WaitUntilRunning(20 s)` |
| `Stop()` | `RequestStop()` then `WaitUntilStopped(30 s)` |
| `Restart()` | `Stop() && Start()` (settings that need a restart) |
| `Pause(d)` / `Resume()` | write or clear `pause.json`, then `RequestPauseReload()` |
| `Skip()` / `RetryFailed()` | `RequestSkip()` / `RequestRetry()` |
| `RunCli(args)` | runs `earshot.exe <args>` hidden and waits up to 10 min (used for `earshot update`) |

The class comment states the design: "The app never records by itself."

### One window at a time: `FrontWindow`

A second, independent lock decides who owns **the Earshot window** (the app or the terminal dashboard). It
uses a mutex `Local\Earshot.Dashboard` and two events, `.Show` and `.Close`. Unlike the recorder lock, this
one needs real ownership (`WaitOne` with a timeout, to wait for a window that is closing), and a mutex belongs
to the thread that took it, so:

```csharp
// A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
// threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
```

The holder thread waits on three handles with `WaitHandle.WaitAny([stop, show, close])` and calls back the UI.
The app asks an open dashboard to close (`FrontWindow.RequestClose()`) and then claims the role, waiting up to
5 s. The full mechanics are in [CLI: background and tray](../03-modules/cli-background-and-tray.md) and
[App: shell and services](../03-modules/app-shell-and-services.md).

---

## Process model

Who starts whom, in a normal day:

```mermaid
flowchart TB
    LOGON((Logon)) -->|"HKCU Run: earshot.exe run --background"| L1["earshot.exe (console, visible briefly)"]
    L1 -->|"BackgroundMode.Start()<br/>CREATE_NO_WINDOW + EARSHOT_BACKGROUND=1"| REC["earshot.exe run --background<br/>THE RECORDER"]
    L1 -->|exits| X1(( ))
    USER((You)) -->|"earshot"| D["earshot.exe (dashboard)"]
    D -->|"starts it if not running"| REC
    USER -->|"Start menu"| APP["earshot-app.exe"]
    APP -->|"EngineClient.Start() if not running"| REC
    APP -->|"RunCli('update')"| UPD["earshot.exe update"]
    REC -->|"Details.Generate or TaskDetection (local)"| LS["llama-server.exe<br/>(in a job object)"]
    REC -->|"Output.OnSessionComplete"| CMD["cmd.exe /d /s /c ..."]
    REC -->|"after an update"| REC2["new earshot.exe run --background<br/>--after-update &lt;pid&gt;"]
    TRAY["tray: Open Earshot,<br/>or a task balloon (open-page.txt)"] -->|"Shell.Open"| APP
    APP -->|"a click on Send: codex:// claude://"| AGAPP["Codex / Claude app"]
    AGENT((AI agent)) -->|stdio| MCP["earshot.exe mcp"]
```

The roles of `earshot.exe`, decided in `RunCommand.ExecuteAsync`:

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

if (settings.Foreground || !Ui.Interactive)
{
    return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
}

// Interactive default: background recorder + dashboard in this window.
```

| Invocation | `EARSHOT_BACKGROUND` | Role |
|---|---|---|
| `earshot run --background` from a console (e.g. at logon) | not set | **Launcher**: starts an invisible copy of itself and exits. |
| `earshot run --background` started by `BackgroundMode.Start` / `EngineClient.Start` / an update restart | `1` | **Recorder** with tray icon (`EngineHostMode.Tray`). |
| `earshot run --foreground` | — | **Recorder** inside this console with a live status (`LiveConsole`). |
| `earshot` / `earshot run` with output redirected | — | **Recorder** printing one line, then only the log (`Console`). |
| `earshot` / `earshot run` interactive | — | **Dashboard**: makes sure the recorder runs, then shows `status.json` twice a second. |
| any other command | — | Short-lived tool; talks to the recorder through the mechanisms above when needed. |

Why the launcher step exists: a program started by the `Run` key is a **console** program, so Windows gives it
a console window. The recorder must have none. `BackgroundMode.Start()` re-launches the same executable with
`CreateNoWindow = true` (the Win32 `CREATE_NO_WINDOW` flag) and an environment variable telling the child its
role (commit `bab1ddf`, "Run in the background with a notification-area (tray) icon").

### Threads inside the recorder

| Thread | Created by | Runs |
|---|---|---|
| Main thread | .NET | `Program.cs` until the first `await`, then waits for `Main` to finish |
| Thread-pool threads | `async` continuations, `Task.Run` | engine loop, worker loop, status publisher, config reloader, update loop, retention loop, event callbacks, live passes, task checks |
| "Earshot tray" (STA) | `StaMessageLoop` | WinForms message loop: `NotifyIcon`, menu, 1-s refresh timer |
| "Earshot screenshots" (STA) | `StaMessageLoop` | the hidden window that receives the global hotkey |
| "Earshot task" (STA) | `GlobalHotkey` | the hidden window that receives `TaskDetection.Hotkey` (`Shift+Win+K`); only while task detection is on |
| WASAPI capture threads | NAudio | `DataAvailable` callbacks for the microphone and the loopback |
| Native threads | whisper.cpp, sherpa-onnx | model inference |

The whole topic is taught in [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md).

### Child processes

| Child | Started by | Tied to Earshot's lifetime? |
|---|---|---|
| `llama-server.exe` | `LlamaServer.StartAsync` (recorder, app or `earshot details run`; also `TaskModels.CreateAsync` for task detection with the local model, stopped when the meeting ends) | **Yes**: `ChildProcessJob.Add` puts it in a job with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`, so it dies even if Earshot crashes. Also killed explicitly by `DisposeAsync`. |
| `cmd.exe` running `Output.OnSessionComplete` | `SessionHook.RunAsync` | **No**: "the command keeps running" after the 30-minute watch timeout; it is the user's command. |
| The recorder | the launcher, the dashboard, the app | **No**: it must outlive them (closing the window never stops recording). |
| The next version after an update | `UpdateService.Restart` | **No**: it replaces the current process. |
| `earshot.exe <command>` | the app (`EngineClient.RunCli`) | No; the app waits for it (10 min max). |
| The Codex or Claude app, or a tool of the user's (`TaskDetection.Tools`) | the app, on a click (`AgentHandoff.Open`: the link through the shell) | **No**: it is the user's app; Earshot only hands it the prompt. |
| `claude mcp add` / `claude mcp remove` (Claude Code's own command) | `AgentConnector`, in `earshot connect claude` | Waited for, and killed after a minute. |

---

## Data folders and portable mode

All paths come from [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs); the table of
every file is in [What Earshot does › Files on disk](01-what-earshot-does.md#files-on-disk).

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;

/// <summary>Roaming data (configuration).</summary>
public static string ConfigDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Earshot");

/// <summary>Machine-local data (models, logs, recordings, updates).</summary>
public static string LocalDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Earshot");
```

The **roaming / local split** follows Windows conventions: `%APPDATA%` (Roaming) may follow the user to another
computer in a domain; `%LOCALAPPDATA%` stays on this machine. Settings are small and personal (roam); models are
gigabytes and recordings are private and big (stay).

`EARSHOT_HOME` replaces both with one folder. Since commit `a8bd62d` it also renames every **kernel object**,
so a portable or test copy can run *beside* the installed one:

```csharp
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

The folder is normalized (full path, no trailing slash, upper case) so `C:\EarshotA` and `c:\earshota\` give the
same name (test `KernelObjectNameTests`), then hashed: a path can contain characters a kernel object name
cannot (`\` has a meaning there), and the hash keeps the name short. 8 bytes = 16 hex characters. The same
`InstanceName` names the startup registry value (commit `ffd3ac5`) and the API-key vault prefix.

---

## Live configuration

The recorder reads `config.json` once at start, then `ConfigReloader.RunAsync` checks the file's
last-write time every 2 s. A valid change is applied by **swapping whole sections** of the shared
`EarshotOptions` object:

```csharp
current.Model = fresh.Model;
current.Transcription = fresh.Transcription;
current.Trigger = fresh.Trigger;
current.Audio = fresh.Audio;
current.Output = fresh.Output;
current.Retention = fresh.Retention;
current.Details = fresh.Details;
current.TaskDetection = fresh.TaskDetection;
```

This works because every component **reads its section when it next needs it** (`_options.Transcription...`
at the next transcription) instead of copying values at construction. Assigning a reference is atomic in .NET,
so a reader on another thread sees either the old section or the new one. The engine's detection loop even
notices the swap by reference:

```csharp
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(...);
}
```

Settings that the running loops are **built on** cannot change live: `Trigger.Mode`, `Trigger.PollSeconds`,
`Trigger.ChunkMinutes`, `Output.AudioDir`, and the whole `Screenshots` and `Updates` sections
(`LiveConfig.RestartOnly`). Their running values are copied back into the fresh object before the swap, and
the log says "Restart Earshot to apply: ..." once per setting (commit `8dfc783`). Details in
[Configuration](../03-modules/core-configuration.md).

---

## Logging

[`Log`](../../../../src/Earshot.Core/Diagnostics/Log.cs) is a 100-line static logger, on purpose: no logging
framework, no configuration file.

```csharp
private static void Write(LogLevel level, string message, bool force)
{
    if (level < MinimumLevel && !force)
    {
        return;
    }

    var entry = new LogEntry(DateTimeOffset.Now, level, message);
    try
    {
        lock (Gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
            File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
        }
    }
    catch (IOException)
    {
        // Logging must never break recording.
    }
    catch (UnauthorizedAccessException)
    {
    }

    if (!force)
    {
        Written?.Invoke(entry);
    }
}
```

| Feature | How |
|---|---|
| One file per day | `earshot-yyyyMMdd.log` in `LogsDir`; `Log.Prune()` deletes files older than 14 days at each CLI start; retention also prunes. |
| Levels | `Debug`, `Info`, `Warning`, `Error`; minimum `Info`, or `EARSHOT_LOG_LEVEL=Debug`. |
| Exceptions | `Log.Error(msg, ex)` writes `msg | Type: Message` (one line). `Log.Exception(msg, ex)` writes the full stack trace, forced, to the file only. |
| Live feed | The `Written` event. The recorder keeps the last 8 entries (`RunCommand.EventLines`) and publishes them in `status.json`, which is how the dashboard shows "recent events". `Log.Exception` does not raise it, so stack traces never reach the status file. |
| Thread safety | `lock (Gate)` inside one process. Several Earshot processes append to the same daily file; a collision makes `AppendAllText` throw `IOException`, which is swallowed (the line is lost, the program goes on). |
| Privacy | "By design it only receives operational metadata: never write transcript text or audio content here." |

Two messages are parsed back by other code (the dashboard colors them, `earshot gpu status` finds the last
model load). They are written **and** recognized in one place each, `EngineEvents` and `ModelLoadLog`, so a
change to the wording cannot silently break the reader (commit `fcd216b`).

---

## Error-handling style

Read a few files and the same patterns appear everywhere:

1. **Exception filters naming the expected failures.** Not `catch (Exception)`, but
   `catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)`. Unexpected exceptions still
   surface.
2. **Degrade, never lose the meeting.** A failure in a secondary step is logged and the main result is kept:
   diarization fails → generic *Others* label ("A diarization failure never loses the transcript");
   voice prints fail → numbered speakers; audio export fails → the transcript is still written
   ("the transcript must never be lost because of its audio"); the tray fails → "recording keeps working without
   it"; the log fails → "Logging must never break recording".
3. **"Never throws" helpers at boundaries.** `SessionHook.RunAsync` ("Never throws"), `StatusFile.Read` (returns
   `null`), `PauseState.Read`, `SafeFile.Try*`. Callers do not need a `try`.
4. **Persist state before risky work.** `SessionTranscriber.TranscribeAsync` saves `Status = Transcribing` and
   `Attempts++` **before** loading Whisper, so a crash during transcription is counted (the crash-loop guard).
   On `OperationCanceledException` it puts the session back to `Pending` and undoes the attempt.
5. **Cancellation is not an error.** `catch (OperationCanceledException) when (token.IsCancellationRequested)`
   is the idiom for "we were asked to stop". See [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md).
6. **User-facing errors at the edge.** In the CLI, a single exception handler in `Program.cs` prints
   `✗ message` and returns exit code 1, and logs only real errors (not wrong input: commit `b66799f`). In the
   app, `DispatcherUnhandledException` logs, shows a message box, and marks the exception handled so the window
   stays open.
7. **Typed outcomes for expected problems.** `InstallResult`, `VoiceProblem`, `LiveConfig.Result`,
   `ConfigValidator.Validate` returning a list of messages: the caller decides how to tell the user, in its
   language.

---

## Dependency map of `Earshot.Core`

Arrows mean "uses a type from" (found from `using` directives and namespace-relative references such as
`Output.TranscriptWriter`). `Diagnostics` (the log) and `Configuration` are used by almost everything, and are
drawn separately to keep the picture readable.

```mermaid
flowchart TB
    Pipeline --> Detection
    Pipeline --> Audio
    Pipeline --> Transcription
    Pipeline --> Diarization
    Pipeline --> Output
    Pipeline --> Details
    Diarization --> Transcription
    Diarization --> Audio
    Diarization -.->|InlineProgress| Pipeline
    Transcription --> Audio
    Transcription -.->|model catalog| Details
    Details --> Output
    Details --> Transcription
    Details --> Platform
    Output --> Transcription
    Output -.->|StatusSnapshot| Pipeline
    Audio -.->|SessionInfo| Pipeline
    Retention --> Output
    Retention --> Pipeline
    Retention --> Audio
    Retention --> TaskDetection
    Updates --> Platform
    TaskDetection --> Pipeline
    TaskDetection --> Output
    TaskDetection --> Transcription
    TaskDetection --> Details
    TaskDetection --> Platform
    TaskDetection --> Audio
    Pipeline -.->|TaskDetectionStatus| TaskDetection
    Output -.->|"TaskStore (MCP)"| TaskDetection
    Audio -->|"ReplayRecording"| Detection
```

```mermaid
flowchart LR
    ALL["every folder"] --> Diagnostics
    ALL --> Configuration
    Diagnostics -->|EarshotPaths| Configuration
    Configuration -.->|"Hotkey (validation)"| Platform
    Configuration -.->|"catalogs (validation)"| Details
    Configuration -.->|"MeetingTitle.Slug"| Detection
    Configuration -.->|"AgentHandoff.LinkProblem (validation)"| TaskDetection
    Platform --> Configuration
```

What the map tells you:

- **`Pipeline` is the hub.** It is the only folder that uses Detection, Audio, Transcription, Diarization,
  Output and Details together: it orchestrates; the others do one job each.
- **`Detection` is a leaf** (it only logs). It can be understood and tested alone.
- **`TaskDetection` sits beside `Pipeline`, not inside it.** The engine knows it only as an `IMeetingCompanion`
  (declared in `Pipeline`); the CLI plugs it in. Off, it changes nothing in the order above.
- **Dotted arrows are back-references**: small types used "upwards" (`Audio` → `Pipeline.SessionInfo` in
  `MeetingAudioExporter`; `Output` → `Pipeline.StatusSnapshot` in `McpServer`; `Diarization` →
  `Pipeline.InlineProgress`; `Configuration` → `Details`/`Platform`/`Detection` for validation and file names;
  `Pipeline` → `TaskDetection.TaskDetectionStatus` in `StatusSnapshot`; `Output` → `TaskStore` in `McpServer`;
  `Configuration` → `AgentHandoff.LinkProblem` to check `TaskDetection.Tools`).
  They form cycles between namespaces. Inside one assembly that compiles fine; it only matters if a folder were
  ever moved to its own project.
- **Root helpers** (`SafeFile`, `CacheKey`, `HashedDownload`, `AppInfo`) are used across folders and depend on
  nothing but .NET (and `Log`).

The executables depend on Core only (`ProjectReference`), never on each other. The app finds `earshot.exe` at
run time, next to itself (`Executables.FindCli`, overridable with `EARSHOT_CLI`).

---

## Self-check

1. Why are the Whisper runtime packages (`Whisper.net.Runtime`, `.Vulkan`) referenced by `Earshot.Cli` and not
   by `Earshot.Core`?
   <details><summary>Answer</summary>They are native libraries that must be copied next to the executable that loads them (and bundled into its single file). Core only needs the managed API (`Whisper.net`). The executable decides which native runtimes ship.</details>
2. A controller calls `EngineControl.RequestStop()` and gets `false`. What does that mean?
   <details><summary>Answer</summary>`EventWaitHandle.TryOpenExisting` found no event with that name: no recorder has registered a stop listener, so none is running (in this logon session and data folder).</details>
3. Why does `FrontWindow` dedicate a thread to its mutex while `EngineControl` does not?
   <details><summary>Answer</summary>`FrontWindow` needs real ownership (it waits with `WaitOne` and must `ReleaseMutex` later), and a mutex belongs to the thread that took it; UI code and `await` continuations hop threads. `EngineControl` uses the mutex only as a presence token (does the name exist?), so the owning thread does not matter; closing the handle is enough.</details>
4. Which settings cannot change while the recorder runs, and why?
   <details><summary>Answer</summary>`Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots.*` and `Updates.*`: the running loops, timers, hotkey and folders are built from them at start (`LiveConfig.RestartOnly`).</details>
5. What would break if `StatusFile.Write` wrote the file directly instead of through a `.tmp` file and a move?
   <details><summary>Answer</summary>A reader (app, dashboard, tray) could open the file while it is half-written and fail to parse it, showing "not running" for a moment. The atomic move makes readers see the old or the new snapshot.</details>
6. Two users are signed in on the same PC (fast user switching). Can both have a recorder?
   <details><summary>Answer</summary>Yes. The names start with `Local\`, which is per logon session, so each session has its own `Earshot.Run` mutex and events.</details>
7. Why does `RecordingEngine` take `Func<IAudioRecorder>` instead of an `IAudioRecorder`?
   <details><summary>Answer</summary>A recorder holds audio devices and files; the engine creates one per meeting and disposes it when the meeting ends. Tests pass a factory that returns fakes.</details>
