# Configuration

[← Modules](README.md) · [Modules](README.md) · [Home](../README.md) · Next: [Detection →](core-detection.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Configuration/`](../../../../src/Earshot.Core/Configuration/)

```
Configuration/
├── EarshotOptions.cs     ← every setting: 9 option classes, 3 enums, TranscriptAudioKinds
├── ConfigStore.cs        ← reads and writes config.json (System.Text.Json, comments allowed, atomic save)
├── TaskDetectionOptions.cs ← the TaskDetection section: TaskDetectionOptions, TaskProject, TaskTool
├── ConfigValidator.cs    ← checks a whole EarshotOptions, one message per problem, in settings order
├── ConfigPath.cs         ← "Section.Key" access by reflection: list, get, set from text (earshot config set)
├── LiveConfig.cs         ← LiveConfig (what changed, what applies live) + ConfigReloader (watches the file)
├── EarshotPaths.cs       ← where every file lives; EARSHOT_HOME / EARSHOT_CONFIG; per-copy kernel object names
└── FileNameTemplate.cs   ← turns "{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}" into a safe relative path
```

Pieces outside the folder that take part in the same feature:

| Piece | Where | Role |
|---|---|---|
| `config.example.json` | [repo root](../../../../config.example.json) | Every key with its default, for people who edit by hand |
| `ConfigWizardCommand`, `ConfigShowCommand`, `ConfigSetCommand`, `ConfigPathCommand` | [`src/Earshot.Cli/Commands/ConfigCommands.cs`](../../../../src/Earshot.Cli/Commands/ConfigCommands.cs) | `earshot config` (wizard), `config show`, `config set <key> [value]`, `config path` |
| `RunCommand.RunEngineAsync` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Loads and validates the file, then starts a `ConfigReloader` every 2 seconds |
| `SettingsService` | [`src/Earshot.App/Services/SettingsService.cs`](../../../../src/Earshot.App/Services/SettingsService.cs) | The app edits the same file; uses `ConfigValidator` and `LiveConfig.Changed` |
| `RecordingEngine.MicActivityLoopAsync` | [`src/Earshot.Core/Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Notices a swapped `Trigger` section and reconfigures the microphone tracker |
| `MeetingTitle.Slug` | [`src/Earshot.Core/Detection/MeetingTitle.cs`](../../../../src/Earshot.Core/Detection/MeetingTitle.cs) | Makes the `{title}` token of the file name template |
| `Hotkey.TryParse` | [`src/Earshot.Core/Platform/Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) | Used by the validator for `Screenshots.Hotkey` and `TaskDetection.Hotkey` |
| Tests | [`tests/Earshot.Tests/Configuration/`](../../../../tests/Earshot.Tests/Configuration/) | `ConfigurationTests.cs`, `LiveConfigTests.cs`, `ConfigExampleTests.cs`, `OutputFoldersTests.cs` |

## What it is for

> 📖 **From scratch:** [Environment variables](../08-concepts/environment-variables.md),
> [Atomic file writes](../08-concepts/atomic-file-writes.md) and
> [Named kernel objects](../08-concepts/named-kernel-objects.md).

Earshot has 92 settings in 10 sections: which Whisper model to use, which apps start a recording, where transcripts go,
how often to check for updates, and so on. This module answers four questions:

1. **What are the settings and their defaults?** One C# class per section (`ModelOptions`,
   `TriggerOptions`...), grouped under `EarshotOptions`. The property initializers *are* the defaults: there is
   no other list of defaults.
2. **Where are they stored?** In one JSON file, `config.json`. It is read with
   [System.Text.Json](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/overview) and
   written through a temporary file so a reader never sees half of it.
3. **Are they valid?** `ConfigValidator` lists every problem in words a user can act on ("Trigger.PollSeconds
   must be between 1 and 60.").
4. **Can they change while Earshot runs?** Yes, for most of them. The recorder checks the file's timestamp
   every 2 seconds. When it changed and the new file is valid, the running settings are swapped section by
   section. A few settings are built into running loops and wait for a restart; Earshot says so once.

It also answers "where does each file live?" (`EarshotPaths`) and "what is this meeting's file called?"
(`FileNameTemplate`).

Three programs write this file: the command line (`earshot config set`, `earshot vocabulary add`,
`earshot models move`...), the app (every switch on its pages) and the user with a text editor. Only one
program reads it to *act* on it: the background recorder (`earshot run --background`). That is why live reload
lives here, in Core, and why the app and the CLI never need to talk to the recorder to change a setting: they
just save the file.

```mermaid
sequenceDiagram
    participant U as User / app / CLI
    participant F as config.json
    participant R as ConfigReloader (recorder)
    participant V as ConfigValidator
    participant L as LiveConfig
    participant E as Running components
    U->>F: Save (temp file + move)
    loop every 2 s
        R->>F: last write time changed?
    end
    R->>F: ConfigStore.Load()
    R->>V: Validate(fresh)
    alt invalid JSON or invalid values
        R-->>R: log a warning, keep the current settings
    else valid
        R->>L: Apply(current, fresh)
        L->>L: Changed() = keys that differ
        L->>L: split: live keys / restart-only keys
        L->>E: swap the sections (new objects)
        E-->>E: next meeting / transcription reads the new section
        R-->>R: log "reloaded" + "restart to apply" (once per key)
    end
```

## EarshotOptions and the option classes

File: [`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)

`EarshotOptions` is the root object. It has one property per section, and each section is a plain class with
`get; set;` properties and default values:

```csharp
public sealed class EarshotOptions
{
    public ModelOptions Model { get; set; } = new();
    public TranscriptionOptions Transcription { get; set; } = new();
    public TriggerOptions Trigger { get; set; } = new();
    public AudioOptions Audio { get; set; } = new();
    public OutputOptions Output { get; set; } = new();
    public UpdateOptions Updates { get; set; } = new();
    public RetentionOptions Retention { get; set; } = new();
    public ScreenshotOptions Screenshots { get; set; } = new();
    public DetailsOptions Details { get; set; } = new();
    public TaskDetectionOptions TaskDetection { get; set; } = new();
}
```

`TaskDetectionOptions` is the one section class in a file of its own,
[`TaskDetectionOptions.cs`](../../../../src/Earshot.Core/Configuration/TaskDetectionOptions.cs).

Three design choices matter for the rest of the module:

- **Sections have setters.** `LiveConfig.Apply` replaces a whole section (`current.Trigger = fresh.Trigger`).
  Code that captured the *old* section object keeps reading the old values, and code that compares references
  (`ReferenceEquals(trigger, _options.Trigger)`) can tell that a reload happened. This is the mechanism of live
  reload (see [LiveConfig](#liveconfig)).
- **Every setting is two levels deep:** `Section.Key`. `ConfigPath` and `LiveConfig.Changed` rely on it.
  There is no `Section.Sub.Key`.
- **Defaults are property initializers.** `new EarshotOptions()` is "the defaults", and so is a missing key in
  the file (System.Text.Json leaves the initializer's value when a key is absent).
- **A new install starts a little differently.** `EarshotOptions.ForNewInstall()` is the defaults with
  `Retention.DeleteTranscripts = false` and `Retention.DeleteTranscriptAudio = true`: texts are kept forever and
  only old audio goes. A missing file means this. The initializers were left as they were, because they are what a
  file saved by an older version, or written by hand without these keys, already means.

Who reads which section (when it next needs it):

| Section | Main readers | Module page |
|---|---|---|
| `Model` | `WhisperTranscriber` (built per transcription by a factory lambda `() => new WhisperTranscriber(options.Model, options.Transcription)`), `ModelCatalog` | [Transcription](core-transcription.md) |
| `Transcription` | `WhisperTranscriber`, `SessionTranscriber`, the diarization classes | [Transcription](core-transcription.md), [Diarization](core-diarization.md) |
| `Trigger` | `RecordingEngine`, `MicActivityTracker` | [Pipeline](core-pipeline.md), [Detection](core-detection.md) |
| `Audio` | `DualTrackRecorder` (built per recording: `() => new DualTrackRecorder(options.Audio)`) | [Audio](core-audio.md) |
| `Output` | `TranscriptWriter`, `SessionStore`, `SessionHook`, the tray icon (`Notifications`) | [Output](core-output.md), [Pipeline](core-pipeline.md) |
| `Retention` | `RetentionService` (every hour) | [Retention](core-retention.md) |
| `Screenshots` | `ScreenshotHotkey` (registered once at start) | [CLI screenshots](cli-screenshots.md) |
| `Details` | `DetailsGenerator`, `ApiDetails` | [Meeting details](core-details.md) |
| `TaskDetection` | `TaskDetector`, `TaskModels`, `AgentHandoff`, `RetentionService` (`KeepDays`), `RunCommand` (shortcut, tray balloons), `earshot mcp` (`Enabled`, read from the file on each request), the app's *Tasks* and *AI tasks* pages | [Task detection](core-task-detection.md) |
| `Updates` | `RunCommand.UpdateLoopAsync`, `earshot update`, the app's *Check for updates* | [Updates](core-updates.md) |

### Every key, its default and its rule

The defaults below are copied from the property initializers. "Rule" is what `ConfigValidator` checks;
"Live?" says whether a running recorder applies a change without a restart (see [LiveConfig](#liveconfig)).

#### `Model` — `ModelOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `Name` | `string` | `"large-v3-q5_0"` | Catalog name of the Whisper model (`earshot models list`) | `Name` or `Path` must be set | yes |
| `Path` | `string?` | `null` | Explicit path of a ggml model file; wins over `Name` (environment variables expanded) | — | yes |
| `Directory` | `string?` | `null` | Models folder; empty = `%LOCALAPPDATA%\Earshot\models` (`EarshotPaths.ModelsDir`) | — | yes |
| `Runtimes` | `List<string>` | `["Cuda", "Vulkan", "Cpu"]` | Native runtimes tried in order | not empty; each one of `Cuda`, `Cuda12`, `Vulkan`, `Cpu`, `CpuNoAvx` (any case) | yes |
| `UseGpu` | `bool` | `true` | Use the GPU for Whisper | — | yes |
| `GpuDevice` | `int` | `-1` | GPU index as listed in the log; `-1` = automatic (prefers a dedicated GPU) | `>= -1` | yes |
| `FlashAttention` | `bool` | `true` | Flash attention on the GPU: faster, same text | — | yes |
| `Threads` | `int` | `0` | CPU threads for Whisper; `0` = automatic | `>= 0` | yes |
| `UseVad` | `bool` | `true` | Skip silence with the Silero VAD model | — | yes |

#### `Transcription` — `TranscriptionOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `true` | `false` = record only; the audio of `Output.TranscriptAudio` is saved in the session folder | — | yes |
| `Language` | `string` | `"auto"` | ISO 639-1 code or `auto` | `auto`, or 2–3 ASCII letters | yes |
| `InitialPrompt` | `string?` | `null` | Free text that primes Whisper | — | yes |
| `Vocabulary` | `List<string>` | `[]` | Words Whisper must spell exactly (`earshot vocabulary`) | — | yes |
| `BeamSize` | `int` | `1` | Beam-search width; 1 = greedy | 1–10 | yes |
| `FilterHallucinations` | `bool` | `true` | Drop well-known Whisper hallucinations | — | yes |
| `WhileRecording` | `bool` | `true` | Transcribe during the meeting, a minute or two behind | — | yes |
| `WhileRecordingOnBattery` | `bool` | `true` | With `WhileRecording`, also transcribe during the meeting on battery; off, it waits until the laptop is plugged in and catches up | — | yes |
| `RemoveEcho` | `bool` | `true` | Drop "me" lines that are only the speakers' sound | — | yes |
| `Diarization` | `bool` | `false` | Tell the other participants apart | — | yes |
| `DiarizeMicrophone` | `bool` | `false` | Also diarize the microphone track | — | yes |
| `Speakers` | `int` | `0` | Expected number of other speakers; 0 = automatic | 0–20 | yes |
| `DiarizationWindowMinutes` | `int` | `10` | Diarize in windows this long; 0 = whole track after the meeting | 0, or 2–240 | yes |
| `DiarizationThreshold` | `float` | `0.5` | Clustering threshold; higher = fewer speakers | strictly between 0 and 2 | yes |
| `VoiceThreshold` | `float` | `0.95` | Cosine similarity needed to give a known person's name | — (not validated) | yes |

The XML comments of `BeamSize` and `VoiceThreshold` record measured decisions: "on real meetings 5 was ~40%
slower without being more accurate", and "from 0.95 no one got a wrong name". Those numbers come from the code
comments, not from a test.

#### `Trigger` — `TriggerOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `Mode` | `TriggerMode` | `MicActivity` | `MicActivity` (record while an app uses the mic) or `Continuous` (fixed chunks) | enum name | **restart** |
| `PollSeconds` | `int` | `2` | How often the microphone users are polled | 1–60 | **restart** |
| `StartSeconds` | `int` | `0` | An app must hold the mic this long before a session starts | 0–600 | yes |
| `GraceSeconds` | `int` | `20` | A session ends after the mic is released this long | 0–600 | yes |
| `CutAfterRelease` | `bool` | `false` | Cut what was recorded after the app let go of the mic off the recording | — | yes |
| `MinSessionSeconds` | `int` | `60` | Shorter sessions are discarded | `>= 0` | yes |
| `IgnoredApps` | `List<string>` | `["earshot", "handy", "typeless", "SpeechUXWiz", "WindowsSoundRecorder", "VoiceRecorder"]` | Apps whose mic use never starts a session | — | yes |
| `OnlyApps` | `List<string>` | `[]` | When not empty, only these apps start a session | — | yes |
| `ChunkMinutes` | `int` | `15` | Chunk length in `Continuous` mode | 1–240 | **restart** |

> ⚠️ **Watch out.** The XML comments of `IgnoredApps` and `OnlyApps` say "substring match", but the matcher
> in [`MicActivityTracker`](core-detection.md) requires the pattern to *start a word* of the app name or path
> (the README's table says the same: `steam` matches `steamwebhelper.exe` but not `MSTeams`). Trust the
> tracker.

#### `Audio` — `AudioOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `MicDevice` | `string?` | `null` | Microphone id or part of its name; empty = the meeting app's microphone (followed), else the default communications microphone | — | yes |
| `CaptureSystemAudio` | `bool` | `true` | Record what the computer plays (loopback) | — | yes |
| `SystemDevice` | `string?` | `null` | Output device to loop back; empty = the default output (followed when it changes), or the output the meeting app plays on with `FollowAppOutput` | — | yes |
| `FollowAppOutput` | `bool` | `false` | Record the other participants from the output the meeting app plays on (a headset picked only in Teams), followed when it changes mid-call, instead of the Windows default output. Ignored when `SystemDevice` pins an output (and when `CaptureSystemAudio` is off) | — | yes |
| `KeepAudio` | `bool` | `true` | Keep the WAV files after a successful transcription | — | yes |

#### `Output` — `OutputOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `TranscriptsDir` | `string` | `EarshotPaths.DefaultTranscriptsDir` | Transcripts folder (env vars allowed) | not blank | yes |
| `AudioDir` | `string` | `EarshotPaths.DefaultAudioDir` | Where recordings are written and kept | not blank | **restart** |
| `FileNameTemplate` | `string` | `"{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}"` | Relative transcript name (see [FileNameTemplate](#filenametemplate)) | not blank, renders without error | yes |
| `Format` | `OutputFormat` | `Markdown` | `Markdown` or `Text` | enum name | yes |
| `MeLabel` | `string` | `"Me"` | Label of the microphone track | — | yes |
| `OthersLabel` | `string` | `"Others"` | Label of the system-audio track | — | yes |
| `SpeakerLabelTemplate` | `string` | `"Speaker {n}"` | Label of diarized speakers | must contain `{n}` (any case) | yes |
| `AppNames` | `Dictionary<string, string>` | `{}` | Names of your own for apps, by the short name detection gives ("ms-teams"); shown instead of those of `AppNames` | — | yes |
| `Notifications` | `bool` | `true` | Windows notifications from the tray icon | — | yes |
| `TranscriptAudio` | `List<string>` | `["Meeting"]` | Audio saved next to the transcript: `Meeting`, `Me`, `Others` | each one known (any case); empty = none | yes |
| `TranscriptAudioFormat` | `AudioFileFormat` | `Mp3` | `Mp3` or `Wav` | enum name | yes |
| `OnSessionComplete` | `string?` | `null` | Command run (cmd.exe, hidden) after each meeting, with `EARSHOT_*` variables | — | yes |

`OutputOptions` also has two computed properties marked `[JsonIgnore]`, so they are neither saved nor listed:

```csharp
[JsonIgnore]
public string ExpandedTranscriptsDir => Environment.ExpandEnvironmentVariables(TranscriptsDir);

[JsonIgnore]
public string ExpandedAudioDir => Environment.ExpandEnvironmentVariables(AudioDir);
```

The setting keeps `%USERPROFILE%\...` as written (so the file moves well between machines), and code that needs
the real folder uses the `Expanded...` form. `OutputFoldersTests` checks both halves.

#### `Updates` — `UpdateOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `AutoCheck` | `bool` | `true` | Check GitHub Releases while running | — | **restart** |
| `AutoInstall` | `bool` | `false` | Install automatically when nothing is being recorded or transcribed | — | **restart** |
| `CheckIntervalHours` | `int` | `6` | Hours between checks | 1–720 | **restart** |
| `IncludePrereleases` | `bool` | `false` | Also consider prerelease versions | — | **restart** |
| `Repository` | `string` | `"altair-sossai/earshot"` | GitHub `owner/name` that publishes releases | exactly two non-empty parts split by `/` | **restart** |

#### `Retention` — `RetentionOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `Days` | `int` | `30` | Delete data older than this; 0 = keep forever | 0–3650 | yes |
| `DeleteTranscripts` | `bool` | `true` | Delete old transcripts (only files Earshot wrote) | — | yes |
| `DeleteTranscriptAudio` | `bool` | `false` | Delete the MP3s next to old transcripts even when the transcripts are kept | — | yes |
| `DeleteAudio` | `bool` | `true` | Delete old recordings (never pending ones) | — | yes |

A new install is saved with `DeleteTranscripts = false` and `DeleteTranscriptAudio = true` (`ForNewInstall()`).

#### `Screenshots` — `ScreenshotOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `true` | Capture the foreground window with the shortcut during a meeting | — | **restart** |
| `Hotkey` | `string` | `"Shift+Win+X"` | Global shortcut | parsed by `Hotkey.TryParse`, only when `Enabled` | **restart** |
| `Sound` | `bool` | `true` | Quiet confirmation sound | — | **restart** |
| `Flash` | `bool` | `true` | Brief outline of the captured window | — | **restart** |

#### `Details` — `DetailsOptions`

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `ShowInList` | `bool` | `true` | Show details in the app's meeting list | — | yes |
| `FromSummary` | `bool` | `true` | Use the details at the top of an agent-written `.summary.md` | — | yes |
| `Generate` | `bool` | `false` | Write details after each meeting | — | yes |
| `Model` | `string` | `"qwen3.5-4b"` | Local language model (catalog name) | known to `DetailsCatalog` | yes |
| `UseGpu` | `bool` | `true` | Run the local model on the GPU | — | yes |
| `Provider` | `string` | `"local"` (`ApiCatalog.Local`) | `local`, `anthropic`, `openai` or `google` | known to `ApiCatalog` | yes |
| `AnthropicModel` | `string` | `"claude-opus-5-5"` | Model ID for Anthropic | `ApiCatalog.IsModelId`: 1–100 chars of letters, digits, `. _ - : /` | yes |
| `OpenAIModel` | `string` | `"gpt-6.2-astra"` | Model ID for OpenAI | same | yes |
| `GoogleModel` | `string` | `"gemini-3.8-flash"` | Model ID for Google | same | yes |

`DetailsOptions` also has two helpers, `ApiModel(provider)` and `SetApiModel(provider, model)`, which map a
provider ID to "its" model property (anything else maps to `Model`, the local one), and a `[JsonIgnore]`
computed `UsesApi` (`Provider` is not `local`, ignoring case). API keys are **never** in this file: they live in
the Windows Credential Manager (see [`ApiKeyVault`](core-platform.md#apikeyvault) and
[Credential Manager](../08-concepts/credential-manager.md)).

#### `TaskDetection` — `TaskDetectionOptions`

Off by default; while `Enabled` is `false` (or `Transcription.Enabled` is), nothing of
[task detection](core-task-detection.md) runs.

| Key | Type | Default | Meaning | Rule | Live? |
|---|---|---|---|---|---|
| `Enabled` | `bool` | `false` | Detect tasks during meetings (needs transcription) | — | yes |
| `Provider` | `string` | `"summaries"` (`SummariesProvider`) | Who reads the meeting: `summaries` (the `Details` provider and its key), `local`, `anthropic`, `openai` or `google` | `summaries` or known to `ApiCatalog` | yes |
| `AnthropicModel` | `string` | `"claude-haiku-5-5"` | Model ID for Anthropic (a fast, cheap one: it is asked every few seconds) | `ApiCatalog.IsModelId` | yes |
| `OpenAIModel` | `string` | `"gpt-6-luna"` | Model ID for OpenAI | same | yes |
| `GoogleModel` | `string` | `"gemini-3.5-flash-lite"` | Model ID for Google | same | yes |
| `Sensitivity` | `string` | `"normal"` | `strict` (only explicit requests), `normal` or `broad` (vaguer commitments too) | one of `Sensitivities` (any case) | yes |
| `Notify` | `string` | `"each"` | Tray balloons: `each` (one per task), `quiet` (how many, when the meeting ends) or `off` | one of `NotifyModes` (any case) | yes |
| `Target` | `string` | `"codex"` | The main button of each task: `codex`, `claude` or the `Name` of one of `Tools` | one of `Targets`, or a tool's `Name` | yes |
| `ShowCodex` | `bool` | `true` | Show the "Codex" button on each task | — | yes |
| `ShowClaude` | `bool` | `true` | Show the "Claude" button on each task | — | yes |
| `Tools` | `List<TaskTool>` | `[]` | The user's own tools: a `Name` and a `Link` with `{prompt}` (also `{folder}`, `{title}`) | at most 5 (`MaxTools`); `Name` 1–40 characters, not `codex`/`claude`, no two alike; `AgentHandoff.LinkProblem(Link)` is `null` | yes |
| `ClaudeApp` | `string` | `"code"` | Where the "Claude" button opens: `code` (the Code tab, in the task's folder) or `chat` | one of `ClaudeApps` (any case) | yes |
| `DefaultFolder` | `string?` | `null` | Folder of a task no project matches; `null` = the agent asks | — | yes |
| `Projects` | `List<TaskProject>` | `[]` | The user's projects: `Name`, `Path`, `Keywords` | every project has a `Name` and a `Path` | yes |
| `PromptTemplate` | `string?` | `null` | The prompt for the agent; `null` = the default, in the meetings' language (else the app's) | at most 4000 characters | yes |
| `Hotkey` | `string` | `"Shift+Win+K"` | Shortcut "there is a task here"; empty = none | parsed by `Hotkey.TryParse` when not blank; not the same keys as `Screenshots.Hotkey` while screenshots are enabled | yes |
| `ContextMinutes` | `int` | `2` | Minutes said before the new lines that go along with them | 0–10 | yes |
| `KeepDays` | `int` | `30` | Delete task lists older than this, even when the transcript stays; 0 = as long as the transcript | 0–3650 | yes |
| `IntervalSeconds` | `int` | `15` | Seconds between live passes while detection is on (otherwise 2 minutes) | 5–120 | yes |
| `FastMargin` | `bool` | `true` | Transcribe speech as soon as it ended with a short pause, instead of leaving the last 30 seconds for later | — | yes |

Every key is live: `TaskDetector` reads the section each time it needs it, and `RunCommand` registers the
shortcut again (or removes it) on `ConfigReloader.Applied`. `Tools` and `Projects` are lists of objects, so
`earshot config set` cannot set them ("cannot be set from the command line"); the app's *AI tasks* page and a text
editor can. The class has four helpers: `SendTargets()` (the buttons shown, the main one first), `FindTool(name)`,
`ResolveProvider(details)` (`summaries` → `Details.Provider`) and `ApiModel(provider)`.

### The enums and `TranscriptAudioKinds`

```csharp
[JsonConverter(typeof(JsonStringEnumConverter<TriggerMode>))]
public enum TriggerMode { MicActivity, Continuous }

[JsonConverter(typeof(JsonStringEnumConverter<OutputFormat>))]
public enum OutputFormat { Markdown, Text }

[JsonConverter(typeof(JsonStringEnumConverter<AudioFileFormat>))]
public enum AudioFileFormat { Mp3, Wav }
```

The `[JsonConverter(typeof(JsonStringEnumConverter<T>))]` attribute makes the file say `"Mode": "Continuous"`
instead of `"Mode": 1`. The generic form of the converter is the one that works with
[ahead-of-time compilation](../08-concepts/il-jit-and-ahead-of-time.md) (no reflection over the enum type at
run time).

`TranscriptAudio` is a list of strings rather than a `[Flags]` enum, so the JSON stays readable
(`["Meeting", "Me"]`). `TranscriptAudioKinds` keeps the three names in one place:

| Member | What it does |
|---|---|
| `Meeting`, `Me`, `Others` | The three constant names |
| `All` | `[Meeting, Me, Others]`, used in error messages |
| `IsKnown(kind)` | Whether `kind` is one of `All`, ignoring case |
| `Split(text)` | `"Meeting, Me"` → `["Meeting", "Me"]`; empty entries dropped, spaces trimmed |
| `TryParse(text, out kinds)` | `Split`, then `true` only when every entry `IsKnown` (an empty list is fine) |

The wizard (`AskTranscriptAudio`) validates its prompt with `TryParse`, and `ConfigValidator` uses `IsKnown`
(commit `b352c60`, "the transcript audio kinds are read from a list in one place").

## ConfigStore

File: [`ConfigStore.cs`](../../../../src/Earshot.Core/Configuration/ConfigStore.cs)

`ConfigStore` is a tiny class with a primary constructor that takes the file path. The parameterless
constructor uses `EarshotPaths.ConfigFile`, so production code writes `new ConfigStore()` and tests pass a
temporary path.

### The JSON options

```csharp
public static readonly JsonSerializerOptions JsonOptions = new()
{
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
};
```

Line by line:

- `WriteIndented = true` — the saved file is meant to be read and edited by people.
- `PropertyNameCaseInsensitive = true` — `"language"` or `"LANGUAGE"` in a hand-edited file still binds to
  `Language`.
- `ReadCommentHandling = JsonCommentHandling.Skip` — standard JSON has no comments. This lets
  `config.example.json` start with `// Copy to %APPDATA%\Earshot\config.json ...`, and lets users annotate
  their file. (Comments are lost on the next save: the serializer does not keep them.)
- `AllowTrailingCommas = true` — forgiving for hand edits (`[ "a", "b", ]`).
- `DefaultIgnoreCondition = JsonIgnoreCondition.Never` — `null` values are written (`"Path": null`), so the
  saved file always shows every key, just like the example.

The options object is `public static` because two other classes must serialize *exactly* the same way:
`LiveConfig.Changed` (to compare two configurations) and the app's `SettingsService` (to clone one).

### `Load()`

```csharp
public EarshotOptions Load()
{
    if (!Exists)
    {
        return EarshotOptions.ForNewInstall();
    }

    try
    {
        var json = File.ReadAllText(Path);
        var options = JsonSerializer.Deserialize<EarshotOptions>(json, JsonOptions) ?? new EarshotOptions();
        if (options.Output.FileNameTemplate == FileNameTemplate.LegacyDefault)
        {
            // Saved by the setup with the old default, not chosen: follow the new default (meeting titles).
            options.Output.FileNameTemplate = FileNameTemplate.Default;
        }

        return options;
    }
    catch (JsonException ex)
    {
        throw new InvalidOperationException($"Invalid configuration file '{Path}': {ex.Message}", ex);
    }
}
```

1. **No file → what a new install starts with** (`ForNewInstall()`). Earshot works before any setup; the wizard and `RunCommand.EnsureConfigExists`
   create the file later.
2. **Deserialize.** Keys missing from the file keep their initializer defaults. Keys the file has but the
   class does not are **silently ignored** (no `UnmappedMemberHandling`), so a typo such as `"Langauge"`
   does nothing and raises no error.
3. **`?? new EarshotOptions()`** covers a file whose whole content is `null`.
4. **The legacy-template migration.** Before the `{title}` token existed (commit `1a876cd`, "Name each
   transcript after its meeting when the app shows the meeting's name"), the default was
   `{date:yyyy-MM-dd}/{time:HHmm}-{app}`. Setups saved that default into every `config.json`, so a user who
   never chose a template would never get the new one. `Load` treats the old default as "not chosen" and
   upgrades it in memory. A custom template is left alone (test `The_old_default_template_follows_the_new_one`).
5. **Errors.** A `JsonException` (bad syntax, wrong type such as `"PollSeconds": "two"`) becomes an
   `InvalidOperationException` whose message names the file. Callers catch `InvalidOperationException` to show
   a readable error (`earshot config show`, the wizard's `LoadOrDefaults`, the reloader). I/O errors
   (`IOException`, `UnauthorizedAccessException`) are not wrapped.

### `Save(options)` and `Serialize(options)`

```csharp
public void Save(EarshotOptions options)
{
    var directory = System.IO.Path.GetDirectoryName(Path);
    if (!string.IsNullOrEmpty(directory))
    {
        Directory.CreateDirectory(directory);
    }

    SafeFile.WriteAllTextAtomic(Path, Serialize(options));
}
```

It creates the folder (first run), then writes through `SafeFile.WriteAllTextAtomic`: the JSON goes to
`config.json.tmp` and is then moved over `config.json` in one step. This matters here because the recorder
reads the file every time its timestamp changes: with a plain `File.WriteAllText`, the reloader could read a
half-written file, fail to parse it, and log a warning. See
[`SafeFile`](core-shared.md#safefile) and [Atomic file writes](../08-concepts/atomic-file-writes.md). (Commit
`faf58ca`, "one SafeFile helper deletes files quietly and writes them through a temporary file".)

`Save` does not validate: callers validate first (`ConfigSetCommand`, the wizard, `SettingsService.Save`).

## ConfigValidator

File: [`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs)

A static class with one public method, `Validate(EarshotOptions) → IReadOnlyList<string>`. It does not stop at
the first problem: it returns every message, "in the order of the settings", so the wizard, `config set`, the
app and the reloader can show them all at once. An empty list means valid.

```csharp
public static IReadOnlyList<string> Validate(EarshotOptions options)
{
    var errors = new List<string>();
    ValidateModel(errors, options.Model);
    ValidateTranscription(errors, options.Transcription);
    ValidateTranscriptContent(errors, options.Output);
    CheckRange(errors, "Retention.Days", options.Retention.Days, 0, 3650, "keep forever");
    ValidateTrigger(errors, options.Trigger);
    ValidateFolders(errors, options.Output);
    if (options.Screenshots.Enabled && !Platform.Hotkey.TryParse(options.Screenshots.Hotkey, out _, out var hotkeyError))
    {
        errors.Add($"Screenshots.Hotkey is invalid: {hotkeyError}.");
    }

    ValidateDetails(errors, options.Details);
    ValidateTaskDetection(errors, options.TaskDetection, options.Screenshots);
    ValidateUpdates(errors, options.Updates);
    return errors;
}
```

The order is fixed by the test `Every_problem_is_listed_in_the_order_of_the_settings`, which breaks every rule
at once and compares the full list of 26 messages. It leaves `TaskDetection` valid: the task rules are
tested by `TaskToolsTests.The_settings_check_the_tools` and `The_task_shortcut_cannot_be_the_screenshot_one`.

`CheckRange` produces the uniform message used by most numeric rules:

```csharp
private static void CheckRange(List<string> errors, string key, int value, int min, int max, string? minNote = null)
{
    if (value < min || value > max)
    {
        errors.Add($"{key} must be between {min}{(minNote is null ? "" : $" ({minNote})")} and {max}.");
    }
}
```

`CheckRange(errors, "Transcription.BeamSize", 0, 1, 10, "greedy, default")` gives
`Transcription.BeamSize must be between 1 (greedy, default) and 10.` The note explains what the *lowest*
value means. (Commit `cbf1a36`: "the configuration is checked section by section, ranges from their limits".)

The private helpers:

| Method | What it checks |
|---|---|
| `ValidateModel` | `Name` or `Path` set; `Runtimes` not empty and each in `KnownRuntimes` (`Cuda`, `Cuda12`, `Vulkan`, `Cpu`, `CpuNoAvx`, ignoring case); `Threads >= 0`; `GpuDevice >= -1` |
| `ValidateTranscription` | `BeamSize` 1–10; `Language` is `auto` or 2–3 ASCII letters; `Speakers` 0–20; `DiarizationWindowMinutes` 0 or 2–240; `DiarizationThreshold` in (0, 2) |
| `ValidateTranscriptContent` | `SpeakerLabelTemplate` contains `{n}`; every `TranscriptAudio` entry is known |
| `ValidateTrigger` | `PollSeconds` 1–60; `StartSeconds` 0–600; `GraceSeconds` 0–600; `MinSessionSeconds >= 0`; `ChunkMinutes` 1–240 |
| `ValidateFolders` | `TranscriptsDir`, `AudioDir`, `FileNameTemplate` not blank; the template renders (see below) |
| `ValidateDetails` | `Model` in `DetailsCatalog`; `Provider` known to `ApiCatalog`; each of the 3 API model IDs passes `ApiCatalog.IsModelId` |
| `ValidateTaskDetection` | `Provider` is `summaries` or known to `ApiCatalog`; the 3 API model IDs pass `ApiCatalog.IsModelId`; `Sensitivity`, `Notify` and `ClaudeApp` through `CheckChoice` ("unknown value '…'. Valid: …"); `Target` is `codex`, `claude` or a tool's `Name`; `ContextMinutes` 0–10; `KeepDays` 0–3650; `IntervalSeconds` 5–120; `Hotkey` parses (when not blank) and, while `Screenshots.Enabled`, does not have the same keys as `Screenshots.Hotkey` ("TaskDetection.Hotkey must differ from Screenshots.Hotkey (…)": only one of them could be registered); `PromptTemplate` at most 4000 characters; every project has a `Name` and a `Path` |
| `ValidateTaskTools` | at most `MaxTools` (5); each `Name` 1–40 characters and not `codex`/`claude`; each `Link` accepted by `AgentHandoff.LinkProblem` (a link with `{prompt}`, never a path, a program or `file:`); no two names alike (ignoring case) |
| `ValidateUpdates` | `CheckIntervalHours` 1–720 (`24 * 30`); `Repository` splits into exactly two non-empty parts |

Two rules deserve a closer look.

**The language rule** accepts `auto` or 2–3 ASCII letters. It does not check a list of real languages:

```csharp
if (string.IsNullOrWhiteSpace(language) ||
    (!language.Equals("auto", StringComparison.OrdinalIgnoreCase) && (language.Length is < 2 or > 3 || !language.All(char.IsAsciiLetter))))
```

So `pt` and `en` pass, `portuguese` and `p1` fail (test `Rejects_bad_language`), and `xx` passes (Whisper
would reject it later).

**The template rule** renders the template once, with the current time and the app name `"app"`:

```csharp
try
{
    _ = FileNameTemplate.Render(output.FileNameTemplate, DateTimeOffset.Now, "app");
}
catch (FormatException ex)
{
    errors.Add($"Output.FileNameTemplate is invalid: {ex.Message}");
}
```

Rendering is the validation: unknown tokens (`{whatever}`), bad date formats and templates that render to
nothing all throw `FormatException`. The rule is "if it renders, it is valid", which cannot drift from
what `Render` really accepts.

The `Repository` rule uses a list pattern:

```csharp
if (updates.Repository.Split('/') is not [{ Length: > 0 }, { Length: > 0 }])
```

`"altair-sossai/earshot"` → `["altair-sossai", "earshot"]` matches; `"earshot"` (one part) and
`"a/b/c"` (three parts) do not.

## ConfigPath

File: [`ConfigPath.cs`](../../../../src/Earshot.Core/Configuration/ConfigPath.cs)

`earshot config set Transcription.Language pt` must turn a dotted text key and a text value into a typed
property assignment, for 92 settings, without a giant `switch`. `ConfigPath` does it with
[reflection](https://learn.microsoft.com/dotnet/fundamentals/reflection/reflection): it walks the properties of
`EarshotOptions` (sections) and of each section class (keys).

| Method | What it does |
|---|---|
| `List(options)` | Every `Section.Key` with its value as text (used by `config show` and by `ConfigExampleTests`) |
| `Get(options, key)` | One value as text |
| `Set(options, key, value)` | Parses the text into the property's type and assigns it |

### `List`

```csharp
foreach (var section in typeof(EarshotOptions).GetProperties())
{
    var sectionValue = section.GetValue(options)!;
    foreach (var property in section.PropertyType.GetProperties().Where(p => p.CanWrite))
    {
        result.Add(($"{section.Name}.{property.Name}", Format(property.GetValue(sectionValue))));
    }
}
```

`Where(p => p.CanWrite)` is what keeps computed, get-only properties out: `ExpandedTranscriptsDir`,
`ExpandedAudioDir` and `DetailsOptions.UsesApi` are not settings (test `The_expanded_folders_are_not_settings`).

### `Resolve` — from "Section.Key" to a property

```csharp
var parts = key.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
if (parts.Length != 2)
{
    throw new ArgumentException($"Unknown key '{key}'. Use the form Section.Property, e.g. Transcription.Language.");
}

const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
var section = typeof(EarshotOptions).GetProperty(parts[0], flags)
    ?? throw new ArgumentException($"Unknown section '{parts[0]}'.");
var target = section.GetValue(options)!;
var property = section.PropertyType.GetProperty(parts[1], flags);
if (property is null || !property.CanWrite)
{
    throw new ArgumentException($"Unknown key '{key}'.");
}
```

`BindingFlags.IgnoreCase` makes `audio.keepaudio` work (test `Set_parses_each_supported_type`). All errors
are `ArgumentException`, which `ConfigSetCommand` catches and prints.

### `Parse` — from text to a typed value

| Property type | Accepted text | Result |
|---|---|---|
| `Nullable<T>` | blank → `null`; otherwise parsed as `T` | (no nullable value types exist today) |
| `string` / `string?` | anything; **empty → `null`** | the text |
| `bool` | `true/yes/1/on`, `false/no/0/off` (any case, trimmed) | `true` / `false` |
| `int` | invariant integer | `int.Parse(..., CultureInfo.InvariantCulture)` |
| `float` | invariant number (`0.5`, never `0,5`) | `float.Parse(..., CultureInfo.InvariantCulture)` |
| enum | name, any case | `Enum.Parse(type, value, ignoreCase: true)` |
| `List<string>` | comma-separated | trimmed, empty entries dropped |
| `Dictionary<string, string>` | `name=value, name=value` | keys and values trimmed; an entry without `=` is an error |
| anything else (`TaskDetection.Tools`, `TaskDetection.Projects`) | — | `ArgumentException("... cannot be set from the command line.")` |

`FormatException`, `OverflowException` and `ArgumentException` from the parsers are wrapped into one
`ArgumentException` that names the key and the value. `CultureInfo.InvariantCulture` matters on a Portuguese or
Spanish Windows, where the current culture writes `0,5`: the config file and the command line always use `.`.

`config set` has `[VALUE]` optional: "Omit to clear". For a `string?` like `Audio.MicDevice`, clearing means
`null` (test `Empty_value_clears_optional_strings`). For a list, it means `[]`.

> ⚠️ **Watch out.** Clearing also works on non-nullable strings: `earshot config set Output.SpeakerLabelTemplate`
> sets it to `null`, and `ConfigValidator` then calls `.Contains` on `null`. The same is true of
> `Updates.Repository` (`.Split` on `null`). The resulting `NullReferenceException` is not one of the
> exceptions `ConfigSetCommand` catches, so it reaches the CLI's global handler as an "Unhandled error".
> (Noted in the findings; not reproduced, read from the code.)

### `Format` — from a value to text

```csharp
private static string Format(object? value) => value switch
{
    null => "",
    string s => s,
    bool b => b ? "true" : "false",
    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
    IEnumerable e => string.Join(", ", e.Cast<object>()),
    _ => value.ToString() ?? "",
};
```

The order of the arms matters: `string` is also `IEnumerable` (of `char`), so it must come before the
`IEnumerable` arm. `bool` is checked before `IFormattable` to get lowercase `true`. Numbers and enums are
`IFormattable`, so `0.5f` prints as `0.5` on any culture. Lists print as `Cuda, Vulkan, Cpu`, which is exactly
the format `Parse` accepts back.

## LiveConfig

File: [`LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs) (holds two classes:
`LiveConfig` and `ConfigReloader`)

Commit `8dfc783` (2026-12-04) introduced it: "A running Earshot rereads config.json when it changes and
applies it from the next meeting or transcription [...]. Settings the running loops are built on (trigger
mode, poll and chunk intervals, audio folder, screenshots, updates) wait for a restart, and Earshot says so
once. A file that does not parse or validate is ignored."

### The idea: swap sections, let readers pick them up

The class comment explains the whole design:

> Every component reads its section from the shared `EarshotOptions` when it next needs it (next meeting,
> next transcription), so swapping sections is enough.

The recorder creates **one** `EarshotOptions` at start and passes the same object everywhere. Most components
do not copy values out of it; they read `options.Model`, `options.Audio`... at the moment they need them, often
through a factory lambda:

```csharp
() => new DualTrackRecorder(options.Audio),
() => new WhisperTranscriber(options.Model, options.Transcription),
```

So if `options.Audio` now points to a new `AudioOptions`, the next recording gets the new microphone. Nothing
needs to be notified.

A few loops are different: they were *built* from a value at start. `MicActivityLoopAsync` creates a
`PeriodicTimer` with `PollSeconds`; the `RecordingEngine` constructor creates its `SessionStore` on
`Output.ExpandedAudioDir`; `ScreenshotHotkey` registers the hotkey once; the update loop reads `Updates`.
These settings are "restart-only".

> 💡 **Analogy.** A restaurant menu printed each morning. Changing a price on the master copy (the file)
> changes what the *next* customer is charged, because waiters read the master each time. But the size of the
> tables (restart-only settings) was decided when the room was set up: changing it on paper does nothing until
> the room is rebuilt. The analogy stops working in one place: Earshot also *puts back* the old table size on
> the new paper, so the running copy never claims a value it does not use (see `Keep` below).

### The restart-only table

```csharp
private static readonly (string Key, Action<EarshotOptions, EarshotOptions>? Keep)[] RestartOnlySettings =
[
    ("Trigger.Mode", (current, fresh) => fresh.Trigger.Mode = current.Trigger.Mode),
    ("Trigger.PollSeconds", (current, fresh) => fresh.Trigger.PollSeconds = current.Trigger.PollSeconds),
    ("Trigger.ChunkMinutes", (current, fresh) => fresh.Trigger.ChunkMinutes = current.Trigger.ChunkMinutes),
    ("Output.AudioDir", (current, fresh) => fresh.Output.AudioDir = current.Output.AudioDir),
    ("Screenshots.*", null),
    ("Updates.*", null),
];

public static readonly IReadOnlyList<string> RestartOnly = [.. RestartOnlySettings.Select(s => s.Key)];
```

Each entry pairs a key with **how to keep its running value**. Commit `84d6109` ("the settings that need a
restart and how each keeps its running value in one table") put the two in one table so they cannot drift
apart: adding a restart-only key without its `Keep` action is visible in one place.

- A single key inside a live section (`Trigger.Mode` inside `Trigger`) needs a `Keep` action, because the
  `Trigger` section *will* be swapped (its `IgnoredApps` are live), and the new section must carry the old mode.
- A whole section (`Screenshots.*`, `Updates.*`) has `null`: those sections are simply never swapped.

`IsRestartOnly(key)` matches exact keys and `Section.*` prefixes:

```csharp
public static bool IsRestartOnly(string key) =>
    RestartOnly.Any(r => r.EndsWith(".*", StringComparison.Ordinal)
        ? key.StartsWith(r[..^1], StringComparison.Ordinal)
        : key == r);
```

`r[..^1]` drops the `*`, leaving `"Screenshots."`, so `"Screenshots.Hotkey"` matches but a hypothetical
`"ScreenshotsX.Key"` would not.

### `Changed(a, b)` — which keys differ

```csharp
public static IReadOnlyList<string> Changed(EarshotOptions a, EarshotOptions b)
{
    var left = JsonSerializer.SerializeToNode(a, ConfigStore.JsonOptions)!.AsObject();
    var right = JsonSerializer.SerializeToNode(b, ConfigStore.JsonOptions)!.AsObject();
    var changed = new List<string>();
    foreach (var (section, value) in left)
    {
        if (value is not JsonObject leftSection || right[section] is not JsonObject rightSection)
        {
            continue;
        }

        foreach (var (key, leftValue) in leftSection)
        {
            if (!JsonNode.DeepEquals(leftValue, rightSection[key]))
            {
                changed.Add($"{section}.{key}");
            }
        }
    }

    return changed;
}
```

Instead of comparing 92 properties by hand (and forgetting the 93rd), it serializes both objects to a JSON
tree (`JsonNode`) with the same options as the file, and compares key by key with `JsonNode.DeepEquals`. Lists
compare element by element, enums as their names. A new setting is covered automatically. The app's
`SettingsService` uses the same method to know whether the file on disk differs from what it last saved.

### `Apply(current, fresh)` — the swap

```csharp
public static Result Apply(EarshotOptions current, EarshotOptions fresh)
{
    var changed = Changed(current, fresh);
    var needRestart = changed.Where(IsRestartOnly).ToList();
    var applied = changed.Except(needRestart).ToList();
    if (applied.Count == 0)
    {
        return new Result(applied, needRestart);
    }

    // Keep the running values of what needs a restart, take everything else.
    foreach (var (_, keep) in RestartOnlySettings)
    {
        keep?.Invoke(current, fresh);
    }

    current.Model = fresh.Model;
    current.Transcription = fresh.Transcription;
    current.Trigger = fresh.Trigger;
    current.Audio = fresh.Audio;
    current.Output = fresh.Output;
    current.Retention = fresh.Retention;
    current.Details = fresh.Details;
    current.TaskDetection = fresh.TaskDetection;
    return new Result(applied, needRestart);
}
```

1. Compute the changed keys and split them into "applied" (live) and "need restart".
2. **Nothing live changed → change nothing.** Even the `Trigger` object stays the same instance, so the mic
   loop does not reconfigure for nothing (test `Apply_with_only_restart_settings_changes_nothing`).
3. Run every `Keep` action: `fresh` takes back the running values of the restart-only keys. Note that `fresh`
   is **mutated**; the doc comment says so: "its sections become the running ones".
4. Swap eight sections. `Screenshots` and `Updates` are not in the list: they stay the objects created at start.
5. Return `Result(Applied, NeedRestart)`, a small record.

Why swap *every* live section, even unchanged ones? Simplicity: after the swap, `current` equals the file
except for restart-only keys. The cost is that `Trigger` is replaced whenever any live key changed anywhere,
which makes the mic loop call `tracker.Configure(...)` with the same values. That is harmless.

The mic loop is the one place that *watches* for a swap:

```csharp
var trigger = _options.Trigger;
// ...
if (!ReferenceEquals(trigger, _options.Trigger))
{
    // The configuration was reloaded: apply the new app filters and grace period.
    trigger = _options.Trigger;
    tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
}
```

The test `Apply_swaps_live_sections_and_keeps_restart_only_values` asserts `Assert.NotSame(trigger,
current.Trigger)` with the comment "the mic loop notices a new Trigger and reconfigures": the test pins the
contract the loop depends on.

> ⚠️ **Watch out.** The swap is a plain reference assignment, done on the reloader's thread-pool thread while
> other threads read `options.X`. Reading or writing a reference is atomic in .NET, so a reader sees either
> the old section or the new one, never a mix. But a reader that reads `options.Output` twice in one operation
> may see two different sections. The code tolerates this because sections are read "when next needed".

### ConfigReloader — watching the file

```csharp
public sealed class ConfigReloader(ConfigStore store, EarshotOptions current)
{
    private DateTime _lastWrite = Timestamp(store.Path);
    private readonly HashSet<string> _restartWarned = new(StringComparer.Ordinal);

    public event Action<LiveConfig.Result>? Applied;
    // ...
    private static DateTime Timestamp(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
}
```

It does not use `FileSystemWatcher`. It **polls** the last-write time every 2 seconds
(`reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token)` in `RunCommand`). Polling one timestamp is cheap, and
it avoids the known traps of `FileSystemWatcher` (several events per save, missed events, events for the
`.tmp` file of an atomic write).

`CheckNow()` line by line:

```csharp
public LiveConfig.Result? CheckNow()
{
    var write = Timestamp(store.Path);
    if (write == _lastWrite)
    {
        return null;
    }

    EarshotOptions fresh;
    try
    {
        fresh = store.Load();
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
    {
        // Invalid JSON (or locked): keep the current configuration until the file changes again.
        Log.Warning($"Configuration changed but could not be read: {ex.Message}");
        _lastWrite = write;
        return null;
    }

    _lastWrite = write;
    var errors = ConfigValidator.Validate(fresh);
    if (errors.Count > 0)
    {
        Log.Warning($"Configuration changed but is invalid, keeping the current one: {string.Join(" ", errors)}");
        return null;
    }

    var result = LiveConfig.Apply(current, fresh);
    if (result.Applied.Count > 0)
    {
        Log.Info($"Configuration reloaded: {string.Join(", ", result.Applied)}.");
    }

    // Restart-only settings stay different until a restart: say so once per setting, not on every later edit.
    var newlyPending = result.NeedRestart.Where(_restartWarned.Add).ToList();
    if (newlyPending.Count > 0)
    {
        Log.Warning($"Restart Earshot to apply: {string.Join(", ", newlyPending)}.");
    }

    if (result.Applied.Count + newlyPending.Count == 0)
    {
        return null;
    }

    Applied?.Invoke(result);
    return result;
}
```

1. Same timestamp → nothing to do. This is the fast path, taken almost every time.
2. Load. If the file cannot be read or parsed, log once and **remember the new timestamp**, so the same broken
   file is not re-parsed (and re-logged) every 2 seconds. The next save will change the timestamp again.
3. Validate. An invalid file is ignored as a whole: the recorder never runs with half of a bad change.
4. `Apply`.
5. **Warn once per restart-only key.** After `Apply`, the running options still differ from the file on every
   restart-only key, so every later reload would report them again. `_restartWarned.Add` returns `true` only
   the first time a key is added, which is used as a filter: `Where(_restartWarned.Add)`.
6. Return `null` when nothing new happened; otherwise raise `Applied` and return the result.

`RunAsync` is a `PeriodicTimer` loop that calls `CheckNow()` and ends quietly on cancellation. See
[Async/await and cancellation](../08-concepts/async-await-and-cancellation.md).

The test class `ConfigReloaderTests` sets the file's timestamp forward by hand
(`File.SetLastWriteTimeUtc(store.Path, DateTime.UtcNow.AddSeconds(seconds))`) after each save, so two saves in
the same instant still look like two changes.

### Who tells the user what applies

- `ConfigSetCommand` compares before and after with `LiveConfig.Changed(before, options).Where(LiveConfig.IsRestartOnly)`
  and prints either "Restart Earshot (tray icon → Exit Earshot, then open it again)..." or "A running Earshot
  applies it within a few seconds (from the next meeting or transcription)."
- `SettingsService.Save` (app) returns `NeedsRestart = changed.Any(LiveConfig.IsRestartOnly)`.
- The recorder's log says "Restart Earshot to apply: ..." once per key.

## EarshotPaths

File: [`EarshotPaths.cs`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)

The class comment states its rule: "Everything is derived from the current user's profile so no personal path
is ever hard-coded."

| Member | Value without `EARSHOT_HOME` | With `EARSHOT_HOME=D:\eh` |
|---|---|---|
| `ConfigDir` | `%APPDATA%\Earshot` (roaming) | `D:\eh` |
| `LocalDir` | `%LOCALAPPDATA%\Earshot` (machine-local) | `D:\eh` |
| `ConfigFile` | `EARSHOT_CONFIG` if set, else `ConfigDir\config.json` | same rule |
| `ModelsDir` | `LocalDir\models` | `D:\eh\models` |
| `LogsDir` | `LocalDir\logs` | `D:\eh\logs` |
| `UpdatesDir` | `LocalDir\updates` | `D:\eh\updates` |
| `DefaultAudioDir` | `LocalDir\recordings` | `D:\eh\recordings` |
| `DefaultTranscriptsDir` | `Documents\Earshot\Transcripts` (`SpecialFolder.MyDocuments`) | `D:\eh\transcripts` |

Why two base folders? `%APPDATA%` (Roaming) follows the user to other machines in a domain with roaming
profiles: a small settings file belongs there. `%LOCALAPPDATA%` stays on this machine: gigabytes of models and
recordings must not roam.

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;
```

`Home` is a property, not a field: every access reads the environment variable again. An empty variable
counts as unset. All the derived paths are properties too, so a test that sets `EARSHOT_HOME` sees it at once.

> ⚠️ **Watch out.** `OutputOptions.TranscriptsDir` and `AudioDir` are initialized from `DefaultTranscriptsDir`
> and `DefaultAudioDir` **when the options object is created**, and the absolute result is what gets saved.
> On a machine whose Documents folder is redirected (for example to OneDrive), the saved path is the
> redirected one. That is why `config.example.json` shows `%USERPROFILE%\Documents\...` and the test
> `Example_defaults_match_code_defaults` skips keys ending in `Dir`.

`SameFolder(a, b)` compares two folders the Windows way: full path, trailing separator ignored, case ignored.
It is used when moving models and recordings (commit `c465210`).

### `EARSHOT_HOME` and the per-copy names

Commit `a8bd62d` (2026-12-04), "Let a copy with its own EARSHOT_HOME run beside the installed Earshot":

> The single-instance lock, the stop signal and the dashboard's kernel objects now carry a suffix derived from
> EARSHOT_HOME when it is set, so a portable or development copy no longer reports "already running" (or stops
> the installed one) while the installed Earshot is recording. Without EARSHOT_HOME the names are unchanged.

```csharp
public static string KernelObjectName(string name) => KernelObjectName(name, Home);

internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

public static string InstanceName(string name) => InstanceName(name, Home);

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

Line by line:

1. No `EARSHOT_HOME` → the name is unchanged (`Local\Earshot.Run`), so an installed Earshot keeps the
   "historical names" and an old and a new version still see each other's lock (test
   `Installed_copy_keeps_the_historical_names`).
2. Normalize the folder: full path, no trailing slash, upper case. `C:\EarshotA` and `c:\earshota\` are the
   same folder on Windows and must give the same name (test `Each_data_folder_gets_its_own_names`).
3. Hash it with SHA-256 and keep the first 8 bytes as 16 uppercase hex digits. A path can be long and contain
   characters a kernel object name cannot (`\` is the namespace separator); a hash is short, fixed-length and
   safe. See [Cryptographic hash](../08-concepts/cryptographic-hash.md).
4. Append it: `Local\Earshot.Run.3F2A...` (16 hex digits).

`InstanceName` without the `Local\Earshot.` prefix is reused for things that are not kernel objects: the
Credential Manager prefix of [`ApiKeyVault`](core-platform.md#apikeyvault) and the Run-key value name of
[`StartupRegistration`](core-platform.md#startupregistration). The `Local\` prefix and what it means is
explained in [Named kernel objects](../08-concepts/named-kernel-objects.md).

## FileNameTemplate

File: [`FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs)

A meeting that started on 2026-12-02 at 14:00 in Teams, titled "Sprint Review", becomes
`2026-12-02\1400-ms-teams-sprint-review` (then `.md` is added by the writer). This class does the rendering
and makes sure the result is a **safe relative path**: no `..`, no characters Windows forbids.

```csharp
public const string Default = "{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}";
public const string LegacyDefault = "{date:yyyy-MM-dd}/{time:HHmm}-{app}";
```

### The tokens

| Token | Value | Default format |
|---|---|---|
| `{date}` / `{date:FORMAT}` | the meeting's start, `DateTimeOffset.ToString(FORMAT, InvariantCulture)` | `yyyy-MM-dd` |
| `{time}` / `{time:FORMAT}` | same, a different default | `HHmm` |
| `{app}` | the app that used the microphone (e.g. `ms-teams`) | — |
| `{title}` | `MeetingTitle.Slug(title)`: lowercase ASCII letters and digits, other runs → `-`, accents removed | — |

Token names are case-insensitive (`{DATE}` works). Any other name throws
`FormatException("Unknown token '{x}'. Valid tokens: {date}, {time}, {app}, {title}.")`. `{date}` and `{time}`
are the same value with different defaults: `{date:HH}` is legal.

### `Render` line by line

```csharp
[GeneratedRegex(@"\{(?<name>[a-zA-Z]+)(:(?<format>[^}]*))?\}")]
private static partial Regex TokenRegex();

[GeneratedRegex(@"[-_ .]?\{title\}", RegexOptions.IgnoreCase)]
private static partial Regex TitleTokenRegex();
```

`[GeneratedRegex]` makes the compiler generate the matching code at build time (a source generator) instead of
interpreting the pattern at run time: faster, and friendly to trimming/AOT. `TokenRegex` captures a name and an
optional `:format` up to the next `}`.

```csharp
public static string Render(string template, DateTimeOffset start, string app, string? title = null)
{
    var slug = Detection.MeetingTitle.Slug(title);
    if (slug.Length == 0)
    {
        template = TitleTokenRegex().Replace(template, "");
    }
```

When there is no title (most apps do not show one), `{title}` is removed **together with the separator before
it** (`-`, `_`, space or `.`), so the default gives `1400-ms-teams`, not `1400-ms-teams-`. This keeps the old
file names for meetings without a title (test `Title_token_adds_the_meeting_name_or_disappears`).

```csharp
    var rendered = TokenRegex().Replace(template, match =>
    {
        var name = match.Groups["name"].Value.ToLowerInvariant();
        var format = match.Groups["format"].Success ? match.Groups["format"].Value : null;
        return name switch
        {
            "date" => start.ToString(string.IsNullOrEmpty(format) ? "yyyy-MM-dd" : format, CultureInfo.InvariantCulture),
            "time" => start.ToString(string.IsNullOrEmpty(format) ? "HHmm" : format, CultureInfo.InvariantCulture),
            "app" => app,
            "title" => slug,
            _ => throw new FormatException($"Unknown token '{{{name}}}'. Valid tokens: {{date}}, {{time}}, {{app}}, {{title}}."),
        };
    });
```

Each token is replaced through a `MatchEvaluator`. `InvariantCulture` keeps names stable whatever the Windows
language (no localized month names unless the format asks for `MMMM`, and then in English).

```csharp
    var segments = rendered
        .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
        .Select(SanitizeSegment)
        .Where(segment => segment.Length > 0)
        .ToArray();

    if (segments.Length == 0)
    {
        throw new FormatException("The template renders to an empty file name.");
    }

    return Path.Combine(segments);
}
```

Both `/` and `\` separate folders (users write either). Each segment is sanitized on its own, empty segments
disappear (so `a//b` and a leading `/` are harmless), and the parts are joined with the OS separator. Because
each segment is cleaned separately, the result can never be absolute (`C:` becomes `C_`) and can never climb
out with `..`.

### `SanitizeSegment`

```csharp
public static string SanitizeSegment(string segment)
{
    var invalid = Path.GetInvalidFileNameChars();
    var builder = new StringBuilder(segment.Length);
    foreach (var c in segment)
    {
        builder.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
    }

    // ".." or "." would escape or alias the directory.
    var result = builder.ToString().Trim().TrimEnd('.');
    return result is "." or ".." ? "_" : result;
}
```

- Every character Windows forbids in a file name (`< > : " / \ | ? *` and control characters) becomes `_`.
  So an app called `a:b*c?` becomes `a_b_c_` (test `Sanitizes_invalid_characters_and_traversal`).
- Spaces at both ends and dots at the end are removed: Windows silently strips trailing dots and spaces, so
  `meeting.` and `meeting` would be the same file.
- `TrimEnd('.')` already turns `..` into an empty string (dropped by `Render`); the last line is a second
  guard for callers that use `SanitizeSegment` directly.

### `MakeUnique`

```csharp
public static string MakeUnique(string basePath, string extension)
{
    var candidate = basePath + extension;
    for (var i = 2; File.Exists(candidate); i++)
    {
        candidate = $"{basePath}-{i}{extension}";
    }

    return candidate;
}
```

Two meetings in the same minute in the same app would get the same name; the second becomes `...-2.md`,
then `-3`. There is a small window between `File.Exists` and the actual write in which another writer could
take the name, but only one recorder writes transcripts at a time.

## What if...?

| Situation | What happens |
|---|---|
| There is no `config.json` | `Load()` returns `ForNewInstall()`. `RunCommand.EnsureConfigExists` runs the wizard (interactive) or saves those options (background) before recording. |
| The file has a syntax error | `Load()` throws `InvalidOperationException` naming the file. At start, the CLI refuses to run and says why. While running, the reloader logs "could not be read" once and keeps the current settings. |
| A value is out of range | At start: refused with the validator's messages. While running: "is invalid, keeping the current one", logged with every message. |
| A key is misspelled (`"Langauge"`) | Silently ignored (unknown JSON properties are skipped); the setting keeps its default. |
| A whole section is `null` (`"Trigger": null`) | The deserializer assigns `null` to the section; `ConfigValidator` then dereferences it and throws `NullReferenceException`, which neither `Load` nor `CheckNow` catches. (In the findings.) |
| Only `Trigger.PollSeconds` changed | `Apply` changes nothing; the reloader logs "Restart Earshot to apply: Trigger.PollSeconds." once. |
| A live key and a restart-only key changed together | Live sections are swapped; the new `Trigger` section carries the old `PollSeconds` (the `Keep` action). |
| The user saves twice within 2 seconds | The reloader sees one new timestamp and loads the final content once. |
| `EARSHOT_CONFIG` points to a file in another folder | Only the settings file moves; logs, models and recordings stay in `%LOCALAPPDATA%\Earshot` (or `EARSHOT_HOME`). |
| `EARSHOT_HOME` is a relative path | `ConfigDir`/`LocalDir` are relative to the current directory, and so is the hash in kernel object names (`Path.GetFullPath`). A copy started from another folder would be "another" Earshot. Use an absolute path. |
| The template uses `{title:x}` (with a format) and there is no title | `TitleTokenRegex` only matches the bare `{title}`, so the separator stays (`1400-ms-teams-`); the trailing `-` is not trimmed by `SanitizeSegment`. |
| The template contains `/` inside a date format (`{date:yyyy/MM}`) | The `/` becomes a folder separator after rendering: `2026\12\...`. Useful, not a bug. |

## Settings that affect this module

This module *is* the settings. The ones that change its own behavior:

| Setting / variable | Effect here |
|---|---|
| `EARSHOT_CONFIG` | Path of the settings file (`EarshotPaths.ConfigFile`) |
| `EARSHOT_HOME` | Base of every data folder, default transcripts folder, and suffix of kernel object names, vault prefix and startup entry |
| `Output.FileNameTemplate` | Rendered by `FileNameTemplate.Render`; the legacy default is upgraded by `ConfigStore.Load` |
| `Output.TranscriptsDir` / `AudioDir` | Expanded with `Environment.ExpandEnvironmentVariables` by the `Expanded...` properties |

## Tests

| Test class (file) | Test | What it proves |
|---|---|---|
| `ConfigPathTests` ([ConfigurationTests.cs](../../../../tests/Earshot.Tests/Configuration/ConfigurationTests.cs)) | `Set_parses_each_supported_type` | string, bool (`yes`), int, enum (`continuous`), list (with blanks) and case-insensitive keys |
| | `Empty_value_clears_optional_strings` | `""` sets a `string?` to `null` |
| | `Set_rejects_unknown_keys_and_bad_values` | unknown section/key, a key without a dot, `abc` for an int, `maybe` for a bool, an unknown enum name → `ArgumentException` |
| | `List_exposes_every_section` | keys from several sections are listed |
| `ConfigValidatorTests` | `Defaults_are_valid` | `new EarshotOptions()` passes |
| | `The_details_are_written_on_this_computer_and_each_provider_starts_with_its_best_model` | `Details` defaults and `ApiModel` mapping |
| | `Rejects_bad_language` | `portuguese`, `""`, `p1` |
| | `Rejects_unknown_runtime_and_template_token_and_repository` | three independent rules |
| | `Every_problem_is_listed_in_the_order_of_the_settings` | the exact 26 messages, in order |
| | `Ranges_are_checked_at_both_ends` | for 9 ranges, the maximum is valid and maximum + 1 gives exactly one message |
| `ConfigStoreTests` | `Missing_file_returns_defaults`, `Round_trips_and_accepts_comments`, `Invalid_json_raises_a_readable_error` | load/save, enums as strings, `//` comments, the error names the file |
| `FileNameTemplateTests` | `Renders_default_template`, `Tokens_without_format_use_defaults`, `Sanitizes_invalid_characters_and_traversal`, `Unknown_token_throws`, `MakeUnique_appends_a_counter` | rendering, sanitizing, uniqueness |
| `TitleTemplateTests` | `Title_token_adds_the_meeting_name_or_disappears`, `The_old_default_template_follows_the_new_one` | `{title}` with and without a title; the legacy migration |
| `KernelObjectNameTests` | `Installed_copy_keeps_the_historical_names`, `Each_data_folder_gets_its_own_names` | no suffix without `EARSHOT_HOME`; suffix stable across case and trailing `\` |
| `LiveConfigTests` ([LiveConfigTests.cs](../../../../tests/Earshot.Tests/Configuration/LiveConfigTests.cs)) | `Changed_lists_each_setting_that_differs` | list, enum and string differences found |
| | `Knows_which_settings_need_a_restart` | exact keys and `Section.*` prefixes |
| | `Apply_swaps_live_sections_and_keeps_restart_only_values` | new `Trigger` instance, old `Mode`, old `AudioDir` |
| | `Every_setting_that_needs_a_restart_keeps_its_running_value` | every entry of the table; `Screenshots`/`Updates` keep their instances; the table's exact content |
| | `Apply_with_only_restart_settings_changes_nothing` | same `Trigger` instance |
| `ConfigReloaderTests` | `Applies_a_valid_change_once` | event raised once, `CheckNow` returns `null` afterwards |
| | `Keeps_the_current_configuration_when_the_file_is_invalid` | bad JSON and an invalid value are both ignored; a later valid file applies |
| | `Reports_a_setting_that_needs_a_restart_once` | the warning is not repeated; the running value is kept |
| `ConfigExampleTests` ([ConfigExampleTests.cs](../../../../tests/Earshot.Tests/Configuration/ConfigExampleTests.cs)) | `Example_configuration_is_valid_and_lists_every_key` | the example passes validation and every key name appears in it |
| | `Example_defaults_match_code_defaults` | every value in the example equals the code default (except `...Dir` keys) |
| `OutputFoldersTests` | `The_folders_expand_environment_variables`, `The_expanded_folders_are_not_settings` | expansion works and is never saved or listed |

### Inside the example test

`config.example.json` is a documentation file, and documentation drifts. Two tests keep it honest. The first
finds the repository root by walking up from the test binary until it sees `Earshot.slnx`, loads the example,
validates it, and then checks that every key name appears in the text:

```csharp
foreach (var (key, _) in ConfigPath.List(new EarshotOptions()))
{
    Assert.Contains($"\"{key.Split('.')[1]}\"", text, StringComparison.Ordinal);
}
```

The second compares values: `ConfigPath.Get(example, key)` must equal the default for every key not ending in
`Dir`. Together they mean: add a setting to the code and forget the example → a test fails.

> ⚠️ **Watch out.** The first test searches for the key *name* (`"Enabled"`), not `Section.Key`. A name used in
> two sections (`Enabled` is in `Transcription`, `Screenshots` and `TaskDetection`; `Model` and `UseGpu` are in
> `Model`/`Details`; `Hotkey` in `Screenshots`/`TaskDetection`; the three API model keys in `Details`/`TaskDetection`)
> is found even if one of the two is missing from the example. The second test would not notice either,
> because a missing key loads as its default. (Low risk; in the findings.)

## Self-check

1. Why does `LiveConfig.Apply` replace whole section objects instead of copying values into the existing ones?
   <details><summary>Answer</summary>Because components read <code>options.Section</code> when they next need
   it, a new object is picked up naturally, and code that holds a reference to the old section (like the mic
   loop's <code>trigger</code> variable) can detect the reload with <code>ReferenceEquals</code>. Copying values
   in place would also let a reader see a half-updated section.</details>
2. A user changes `Trigger.PollSeconds` from 2 to 5 and, later, `Transcription.Language` from `auto` to `pt`.
   After the second save, what is the running `PollSeconds`, and how many times was "Restart Earshot to apply"
   logged?
   <details><summary>Answer</summary>Still 2: the <code>Keep</code> action copies the running value into the
   fresh <code>Trigger</code> before it is swapped in. The warning was logged once, after the first save;
   <code>_restartWarned</code> filters it out the second time.</details>
3. Why does `ConfigStore` use `SafeFile.WriteAllTextAtomic` instead of `File.WriteAllText`?
   <details><summary>Answer</summary>The recorder polls the file and parses it as soon as its timestamp changes.
   A direct write could be read half-done and rejected as invalid JSON. Writing to <code>.tmp</code> and moving
   it over the file means a reader sees either the old file or the new one.</details>
4. What two strings does `EarshotPaths.KernelObjectName("Run")` return with and without
   `EARSHOT_HOME=C:\EarshotA`, and why is the folder hashed?
   <details><summary>Answer</summary><code>Local\Earshot.Run</code> without it, and
   <code>Local\Earshot.Run.</code> followed by 16 hex digits (the first 8 bytes of SHA-256 of
   <code>C:\EARSHOTA</code>) with it. Hashing gives a short, fixed-length name without backslashes, and the
   same name for the same folder written in any case.</details>
5. How does `ConfigValidator` check that `Output.FileNameTemplate` is valid?
   <details><summary>Answer</summary>It renders it once with <code>FileNameTemplate.Render</code> (current time,
   app <code>"app"</code>) and turns a <code>FormatException</code> into a message. Whatever renders is
   valid.</details>
6. Why does `ConfigPath.Format` test `string` before `IEnumerable`?
   <details><summary>Answer</summary>A <code>string</code> is an <code>IEnumerable</code> of
   <code>char</code>; testing <code>IEnumerable</code> first would print <code>"auto"</code> as
   <code>a, u, t, o</code>.</details>
7. What does `ConfigStore.Load` do with a file that still holds `{date:yyyy-MM-dd}/{time:HHmm}-{app}`, and why?
   <details><summary>Answer</summary>It replaces it, in memory, with the new default that ends in
   <code>-{title}</code>. That old value was written by the setup as a default, not chosen by the user, so it
   should follow the new default.</details>
