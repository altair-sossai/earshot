# Modules

[← Console apps with Spectre](../02-fundamentals/09-console-apps-with-spectre.md) · [Home](../README.md) · Next: [Configuration →](core-configuration.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Earshot's code lives in three projects. Each **folder** of a project is a module: a group of classes that
answer one question. This page is the map: what each module answers, its main classes, and how the modules
depend on each other.

## The modules

### `Earshot.Core` — everything that is not a window

| Module | The question it answers | Main classes |
|---|---|---|
| [Configuration](core-configuration.md) | What did the user choose, and where does each file live? | `EarshotOptions`, `ConfigStore`, `ConfigValidator`, `LiveConfig`, `EarshotPaths`, `FileNameTemplate` |
| [Detection](core-detection.md) | Is a meeting going on right now, in which app, and what is it called? | `MicActivityTracker`, `AudioSessionMicUsageSource`, `RegistryMicUsageSource`, `MeetingTitle`, `WindowTitleSource` |
| [Audio](core-audio.md) | How do we record the microphone and the computer's sound as two aligned tracks, and save them safely? | `DualTrackRecorder`, `TrackWriter`, `WavFile`, `SampleConverter`, `MeetingAudioExporter`, `AudioDevices` |
| [Transcription](core-transcription.md) | How does a track become timed lines of text? | `WhisperTranscriber`, `ModelCatalog`, `ModelDownloader`, `ModelRecommendation`, `GpuDevices`, `CudaRuntime`, `EchoFilter`, `HallucinationFilter`, `VocabularyList`, `ChunkCache` |
| [Diarization](core-diarization.md) | Who among the other participants said each line? Is it someone we know? | `SpeakerDiarizer`, `SpeakerLinker`, `SpeakerAssigner`, `VoiceEmbedder`, `VoiceLibrary`, `VoiceTeacher`, `SpeakerRecognizer` |
| [Pipeline](core-pipeline.md) | How do detection, recording, transcription and output work together, one meeting after another? | `RecordingEngine` (three partial files), `SessionTranscriber`, `LiveTranscription`, `IMeetingCompanion`, `StatusFile`, `SessionHook`, `SessionInfo` |
| [Output](core-output.md) | What does a transcript look like, how do we find past meetings, and how do AI agents read them? | `TranscriptWriter`, `TranscriptLibrary`, `TranscriptFormat`, `MeetingDetails`, `McpServer` |
| [Meeting details](core-details.md) | Who writes each meeting's subject, tags, people and summary? | `DetailsGenerator`, `DetailsPrompt`, `LlamaServer`, `ApiDetails`, `ApiCatalog`, `DetailsCatalog`, `DetailsSetup` |
| [Task detection](core-task-detection.md) | While a meeting is recorded, which tasks did someone ask for, and how are they handed to the Codex or Claude app? | `TaskDetector`, `TaskPrompt`, `TaskModels`, `TaskStore`, `AgentHandoff`, `TaskReplay` |
| [Platform](core-platform.md) | Which Windows-specific pieces does Earshot need? | `EngineControl`, `Hotkey`, `FrontWindow`, `StartupRegistration`, `ApiKeyVault`, `ChildProcessJob`, `Executables`, `Shell`, `AppPageRequest` |
| [Retention](core-retention.md) | Which old files can be deleted, and which must never be? | `RetentionService` |
| [Updates](core-updates.md) | Is there a newer version, and how do we install it safely? | `UpdateService`, `HashedDownload` |
| [Shared helpers](core-shared.md) | Small pieces used everywhere | `AppInfo`, `Log`, `SafeFile`, `JsonCacheFile`, `Durations` |

### `Earshot.Cli` — `earshot.exe`

| Module | The question it answers | Main classes |
|---|---|---|
| [Program and commands](cli-program-and-commands.md) | What does each `earshot <command>` do? | `Program`, one class per command in `Commands/` |
| [Background and tray](cli-background-and-tray.md) | How does the recorder live next to the clock, and how is its dashboard shown? | `BackgroundMode`, `TrayIcon`, `Dashboard`, `DashboardWindow`, `StaMessageLoop`, `CtrlCCancellation` |
| [Screenshots](cli-screenshots.md) | How does `Shift+Win+X` put the slide on screen into the transcript? | `ScreenshotHotkey`, `WindowCapture`, `CaptureFeedback`, `Tones` |
| [Agent skill](agent-skill.md) | What does an AI coding agent learn from `analyze-meeting`, how is it installed, and how are Claude and Codex connected to the meetings? | `SKILL.md`, `SkillCommand`, `AgentConnector`, `ConnectCommand` |

### `Earshot.App` — `earshot-app.exe`

| Module | The question it answers | Main classes |
|---|---|---|
| [Shell and services](app-shell-and-services.md) | How does the window start, follow the Windows theme and language, and drive the recorder? | `App`, `EngineClient`, `SettingsService`, `ThemeService`, `Loc`, `Strings`, `SettingRow`, `HelpButton` |
| [Pages](app-pages.md) | What does each page show and do? | `MainViewModel`, `HomeViewModel`, `MeetingsViewModel`, `TasksViewModel`, `AiViewModel`, `TaskSettingsViewModel`, `VoicesViewModel`, ... and their views |

## How to read the tables

Each module is a **folder**. Inside it, the files are named after the class they hold, one class per file
(except a few small records and enums kept next to the class that uses them). There are no `Contracts/` or
`Interfaces/` folders: Earshot declares an interface only where a test needs to replace a piece that touches
hardware, Windows or a model (`IAudioRecorder`, `IMicUsageSource`, `IMeetingTitleSource`, `ITranscriber`,
`ISpeakerDiarizer`, `IVoiceEmbedder`, `ITaskModel`, and `IDialogs` in the app), next to the class that implements it, and
otherwise works with concrete classes and `static` helpers. One more interface is a seam of the design itself:
`IMeetingCompanion`, through which task detection follows the engine without the engine knowing it. The
[Architecture](../01-overview/02-architecture.md) page explains the conventions.

A useful way to group the modules is by their **role**:

| Role | Modules | Characteristic |
|---|---|---|
| Orchestration | Pipeline, CLI background | Decide the order of things and what to do with each result |
| Observing the machine | Detection, Platform | Ask Windows what is happening (audio sessions, registry, windows); change nothing |
| Capturing | Audio, CLI screenshots | Turn what the computer hears and shows into files |
| Understanding | Transcription, Diarization, Details, Task detection | Run models: speech → text, voice → speaker, text → summary, text → tasks |
| Producing | Output, Agent skill | Write and serve what the user and their AI agents read |
| Keeping things tidy | Retention, Updates | Delete what expired; replace the program with a newer one |
| Talking to people | CLI commands, CLI tray, App | Console, tray icon, window, notifications |
| Foundation | Configuration, Shared helpers | Read by every other module |

## Dependencies between modules

The graph below is computed from the `using Earshot.Core.<Module>` lines of each folder (namespace imports),
so an arrow means "this module's code refers to that one". `Diagnostics` (`Log`) is used by almost everyone and
is left out to keep the picture readable.

```mermaid
flowchart TB
    CLI["Earshot.Cli<br/>(earshot.exe)"] --> PIPE
    APP["Earshot.App<br/>(earshot-app.exe)"] --> PLAT
    APP --> CONF
    APP --> DET2[Details]
    CLI --> PLAT
    CLI --> UPD[Updates]
    APP --> UPD
    CLI --> TASK[Task detection]
    APP --> TASK

    PIPE[Pipeline] --> DETE[Detection]
    PIPE --> AUD[Audio]
    PIPE --> TRA[Transcription]
    PIPE --> DIA[Diarization]
    PIPE --> OUT[Output]
    PIPE --> DET2
    PIPE --> CONF[Configuration]

    DIA --> TRA
    DIA --> AUD
    OUT --> TRA
    TRA --> AUD
    DET2 --> OUT
    DET2 --> TRA
    DET2 --> PLAT[Platform]
    RET[Retention] --> OUT
    RET --> AUD

    TASK --> PIPE
    TASK --> OUT
    TASK --> TRA
    TASK --> DET2
    TASK --> PLAT
    TASK --> AUD
    OUT --> TASK

    AUD --> CONF
    TRA --> CONF
    DIA --> CONF
    OUT --> CONF
    PLAT --> CONF
    DET2 --> CONF
    RET --> CONF
    TASK --> CONF
```

What the graph shows:

- **Pipeline is the hub.** It is the only Core module that knows all the others; that is where the order
  "detect → record → transcribe → diarize → write → details → hook" lives.
- **Detection and Updates are leaves.** They depend on nothing but logging, which makes them easy to test
  with fakes.
- **The two executables are thin.** `Earshot.Cli` and `Earshot.App` mostly call Core. The CLI uses Pipeline
  (it runs the recorder); the app never does: it talks to the recorder through
  [Platform](core-platform.md) (`EngineControl`) and the status file, so a meeting can never be recorded twice.
- **Task detection sits beside Pipeline.** It uses Pipeline's types (`IMeetingCompanion`, `SessionInfo`,
  `LiveTranscript`), but Pipeline has no `using` of it: the CLI hands a `TaskDetector` to the engine
  (`RecordingEngine.Companion`), and the engine sees only the interface.
- A few arrows go "backwards" in the namespace imports (for example `Audio` refers to a type in `Pipeline`,
  `Configuration` to one in `Details`). They are type references inside one assembly, not a layering rule
  being enforced; [Points of attention](../06-security-and-privacy/02-points-of-attention.md) lists them.

How much each executable uses each Core module (number of `using` lines, a rough measure of coupling):

| Core module | `Earshot.Cli` | `Earshot.App` |
|---|---|---|
| Configuration | 21 | 15 |
| Platform | 18 | 13 |
| Pipeline | 12 | 4 |
| Transcription | 11 | 4 |
| Diagnostics | 8 | 7 |
| Audio | 6 | 1 |
| Output | 5 | 5 |
| Updates | 5 | 2 |
| Details | 2 | 7 |
| Task detection | 2 | 2 |
| Diarization | 2 | 1 |
| Retention | 2 | 0 |
| Detection | 1 | 0 |

## Suggested order

If you are reading the modules for the first time, follow the path a meeting takes:

1. [Configuration](core-configuration.md): everything else reads it.
2. [Detection](core-detection.md) → [Audio](core-audio.md): the meeting starts and is recorded.
3. [Transcription](core-transcription.md) → [Diarization](core-diarization.md): audio becomes attributed text.
4. [Pipeline](core-pipeline.md): how the pieces above are chained, queued and retried.
5. [Output](core-output.md) → [Meeting details](core-details.md): the transcript and its summary;
   [Task detection](core-task-detection.md): the tasks found while the meeting goes on (optional).
6. [Platform](core-platform.md), [Retention](core-retention.md), [Updates](core-updates.md),
   [Shared helpers](core-shared.md).
7. The executables: [CLI](cli-program-and-commands.md), [background and tray](cli-background-and-tray.md),
   [screenshots](cli-screenshots.md), [app shell](app-shell-and-services.md), [app pages](app-pages.md),
   [agent skill](agent-skill.md).
