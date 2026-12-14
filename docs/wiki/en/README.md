# Earshot developer wiki

[Português](../pt-BR/README.md) · [Español](../es/README.md)

Welcome to the developer wiki of **Earshot**, the Windows program that notices when an online meeting starts,
records both sides of the call, and turns it into a transcript on your own computer.

This wiki is written for someone who programs well in C# but does not yet know this code, nor the subjects it
rests on: digital audio, the Windows audio stack (WASAPI), speech recognition with Whisper, speaker
diarization, language models, WPF, single-file publishing, GitHub Actions. Every class is explained, every
decision is justified, and every technology links to its official documentation.

> **Scope:** this wiki explains the **code and the engineering**. To learn how to *use* Earshot, read the
> [user guide](../../manual.md) and the [README](../../../README.md).

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

---

## Where to start

1. [What Earshot does](01-overview/01-what-earshot-does.md)
2. [The life of a meeting](01-overview/03-life-of-a-meeting.md), from the microphone lighting up to the
   transcript on disk
3. [Pipeline](03-modules/core-pipeline.md), the heart of the recorder (`RecordingEngine`)
4. [Transcription](03-modules/core-transcription.md), where audio becomes text

To study in depth, follow the **[Study plan](07-study-plan.md)**.

> **New to audio, speech recognition or Windows internals?** Start with **[Concepts](08-concepts/README.md)**:
> one page per term (sampling, WAV, decibels, audio sessions, spectrogram, embeddings, clustering, mutex, job
> object, hash, MCP...), explained from zero, with an analogy, an example with real values and where it appears
> in Earshot. The other pages link each term there.

### Reading tracks

| If you want to... | Read in this order |
|---|---|
| **Understand the product** (what it guarantees and what it does not) | [What Earshot does](01-overview/01-what-earshot-does.md) → [Life of a meeting](01-overview/03-life-of-a-meeting.md) → [Threat model](06-security-and-privacy/01-threat-model.md) |
| **Change the code** | [Architecture](01-overview/02-architecture.md) → [Module index](03-modules/README.md) → [Tests](04-tests/01-tests.md) → the module you will change |
| **Understand how sound becomes a transcript** | [Digital audio](02-fundamentals/01-digital-audio.md) → [Windows audio and WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) → [Audio](03-modules/core-audio.md) → [Speech recognition with Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) → [Transcription](03-modules/core-transcription.md) → [Speaker diarization](02-fundamentals/04-speaker-diarization.md) → [Diarization](03-modules/core-diarization.md) → [Output](03-modules/core-output.md) |
| **Understand the AI parts** (summaries, tasks, agents) | [Language models](02-fundamentals/05-language-models-local-and-api.md) → [Meeting details](03-modules/core-details.md) → [Task detection](03-modules/core-task-detection.md) → [Output › MCP server](03-modules/core-output.md) → [Agent skill](03-modules/agent-skill.md) |
| **Understand the windows** (tray, dashboard, app) | [Console apps with Spectre](02-fundamentals/09-console-apps-with-spectre.md) → [CLI: program and commands](03-modules/cli-program-and-commands.md) → [CLI: background and tray](03-modules/cli-background-and-tray.md) → [WPF and MVVM](02-fundamentals/08-wpf-and-mvvm.md) → [App: shell and services](03-modules/app-shell-and-services.md) → [App: pages](03-modules/app-pages.md) |
| **Understand how a release is built and shipped** | [.NET publishing](02-fundamentals/06-dotnet-publishing.md) → [Build and publish](05-operations/01-build-and-publish.md) → [CI and release](05-operations/02-ci-and-release.md) → [Installer](05-operations/03-installer.md) → [Updates](03-modules/core-updates.md) |

```mermaid
flowchart LR
    subgraph Fundamentals["2. Fundamentals"]
        F1[Digital audio]
        F2[WASAPI]
        F3[Whisper]
        F4[Diarization]
        F5[Language models]
        F8[WPF and MVVM]
        F9[Spectre.Console]
    end
    subgraph Modules["3. Modules"]
        M1[Detection]
        M2[Audio]
        M3[Transcription]
        M4[Diarization]
        M5[Pipeline]
        M6[Details]
        M7[CLI]
        M8[App]
        M9[Task detection]
    end
    F1 --> M2
    F2 --> M1
    F2 --> M2
    F3 --> M3
    F4 --> M4
    M1 --> M5
    M2 --> M5
    M3 --> M5
    M4 --> M5
    F5 --> M6
    F5 --> M9
    M9 -.->|companion| M5
    F9 --> M7
    F8 --> M8
```

### What you need to follow the examples

Many pages have **🧪 Try it** blocks with commands and small programs. To run them:

| Tool | What for | Where to get it |
|---|---|---|
| .NET 11 SDK | Build Earshot, and run the C# examples with `dotnet run app.cs` (a single `.cs` file, no project) | [Download .NET](https://dotnet.microsoft.com/download) |
| PowerShell | Registry, processes, files, hashes | Comes with Windows |
| A copy of Earshot with its own data folder | Try commands without touching your real meetings: `$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"` | Built from source ([Build and publish](05-operations/01-build-and-publish.md)) |
| Audacity (optional) | Look at the WAV tracks, their waveform and spectrogram | [audacityteam.org](https://www.audacityteam.org) |

⚠️ Never run experiments against your real `%LOCALAPPDATA%\Earshot` or your transcripts folder. Set
`EARSHOT_HOME` to a temporary folder first: the copy then has its own configuration, logs, recordings, lock
and `earshot stop`, and does not disturb the installed Earshot.

---

## Wiki map

### 1. Overview
| Page | Content |
|---|---|
| [What Earshot does](01-overview/01-what-earshot-does.md) | The problem, the guarantees, the three executables, the files on disk, what goes online |
| [Architecture](01-overview/02-architecture.md) | Projects, folders, conventions, one recorder for the CLI and the app, processes, data folders |
| [The life of a meeting](01-overview/03-life-of-a-meeting.md) | Every step, in order, with diagrams |
| [Glossary](01-overview/04-glossary.md) | Audio, Windows, machine learning and Earshot terms |

### 2. Fundamentals
| Page | Subject |
|---|---|
| [Digital audio](02-fundamentals/01-digital-audio.md) | Sampling, PCM, sample rate, channels, resampling, clocks, MP3 |
| [Windows audio and WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) | Endpoints, capture and loopback, audio sessions, the microphone consent store, NAudio |
| [Speech recognition with Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) | The model, whisper.cpp, Whisper.net, prompts, decoding, VAD, runtimes |
| [Speaker diarization](02-fundamentals/04-speaker-diarization.md) | Segmentation, embeddings, clustering, sherpa-onnx, windows, known voices |
| [Language models, local and API](02-fundamentals/05-language-models-local-and-api.md) | LLMs, llama.cpp, GGUF, provider APIs, `IChatClient` |
| [.NET publishing](02-fundamentals/06-dotnet-publishing.md) | Self-contained single file, trimming, ReadyToRun, why not Native AOT |
| [Concurrency and processes](02-fundamentals/07-concurrency-and-processes.md) | Tasks, cancellation, locks, named kernel objects, child processes |
| [WPF and MVVM](02-fundamentals/08-wpf-and-mvvm.md) | XAML, binding, MVVM Toolkit, MahApps.Metro |
| [Console apps with Spectre](02-fundamentals/09-console-apps-with-spectre.md) | Spectre.Console, commands, live rendering, exit codes |

### 3. [Modules](03-modules/README.md)
| Module | Responsibility |
|---|---|
| [Configuration](03-modules/core-configuration.md) | `config.json`, every option, validation, live reload, data folders |
| [Detection](03-modules/core-detection.md) | Which app is using the microphone, when a meeting starts and ends, the meeting's title |
| [Audio](03-modules/core-audio.md) | Two aligned tracks (microphone and loopback), WAV writing, MP3 export |
| [Transcription](03-modules/core-transcription.md) | Whisper, runtimes and GPU, models, VAD, echo and hallucination filters, vocabulary |
| [Diarization](03-modules/core-diarization.md) | Telling speakers apart, windows, known voices |
| [Pipeline](03-modules/core-pipeline.md) | `RecordingEngine`: sessions, queue, live transcription, pause, status, hook, the companion that follows a meeting |
| [Output](03-modules/core-output.md) | The transcript file, the library and search, the MCP server |
| [Meeting details](03-modules/core-details.md) | Subject, tags, people and summary, from a local model or a provider's API |
| [Task detection](03-modules/core-task-detection.md) | Optional, off by default: while a meeting is recorded, tasks someone asked for become cards; a click opens one in the Codex or Claude app, the prompt written and not sent |
| [Platform](03-modules/core-platform.md) | Win32 pieces: lock and signals, hotkeys, windows, startup, credential vault, child processes |
| [Retention](03-modules/core-retention.md) | Deleting old meetings safely |
| [Updates](03-modules/core-updates.md) | Self-update from GitHub Releases |
| [Shared helpers](03-modules/core-shared.md) | `AppInfo`, `Log`, `SafeFile`, `JsonCacheFile`, `HashedDownload`, `Durations` |
| [CLI: program and commands](03-modules/cli-program-and-commands.md) | `earshot.exe` and every command |
| [CLI: background and tray](03-modules/cli-background-and-tray.md) | The recorder in the background, the tray icon, the dashboard |
| [CLI: screenshots](03-modules/cli-screenshots.md) | `Shift+Win+X` during a meeting |
| [App: shell and services](03-modules/app-shell-and-services.md) | `earshot-app.exe`: startup, themes, languages, talking to the recorder |
| [App: pages](03-modules/app-pages.md) | Every page of the window, its view model and its view |
| [Agent skill](03-modules/agent-skill.md) | `analyze-meeting`: what it tells an AI agent and how it is installed; connecting Claude and Codex to the meetings |

### 4. [Tests](04-tests/01-tests.md)

### 5. Operations
| Page | Subject |
|---|---|
| [Build and publish](05-operations/01-build-and-publish.md) | Building, running from source, publishing the two executables |
| [CI and release](05-operations/02-ci-and-release.md) | The three GitHub Actions workflows, automatic versions, code signing |
| [Installer](05-operations/03-installer.md) | The NSIS per-user installer |
| [Support and troubleshooting](05-operations/04-support-and-troubleshooting.md) | Logs, status, failed transcriptions, common problems |

### 6. Security and privacy
| Page | Subject |
|---|---|
| [Threat model](06-security-and-privacy/01-threat-model.md) | What is protected, from whom, and how |
| [Points of attention](06-security-and-privacy/02-points-of-attention.md) | Observations found while writing this wiki |

### 7. [Study plan](07-study-plan.md)

### 8. [Concepts](08-concepts/README.md)
One page per concept, explained from zero: what it is, why it exists, an analogy, an example with values from
the project and where it appears in Earshot.

---

## Quick facts

| Item | Value |
|---|---|
| Kind | Windows tray program + console commands (`earshot.exe`) and a window (`earshot-app.exe`) |
| Runtime | .NET 11 (`net11.0-windows`), `win-x64`, self-contained single-file executables |
| Projects | `Earshot.Core` (no UI), `Earshot.Cli` (Spectre.Console, Windows Forms tray icon), `Earshot.App` (WPF, MahApps.Metro, CommunityToolkit.Mvvm) |
| Speech recognition | whisper.cpp through Whisper.net; runtimes CUDA, Vulkan, CPU; default model `large-v3-q5_0` |
| Diarization | sherpa-onnx: pyannote segmentation 3.0 + WeSpeaker ResNet34 embeddings |
| Meeting details | llama.cpp (`llama-server`) with Qwen 3.5 / Gemma 4, or Anthropic, OpenAI, Google through `Microsoft.Extensions.AI` |
| Audio | NAudio (WASAPI capture and loopback), two 16 kHz mono WAV tracks per meeting |
| Data folders | `%APPDATA%\Earshot\config.json`; `%LOCALAPPDATA%\Earshot` (logs, recordings, models, voices); transcripts in `Documents\Earshot\Transcripts`; everything in one folder with `EARSHOT_HOME` |
| Tests | xUnit, `tests/Earshot.Tests` and `tests/Earshot.App.Tests` (558 `[Fact]`/`[Theory]` on 2026-12-14) |
| CI/CD | GitHub Actions: `ci.yml` on every push and PR; `auto-release.yml` tags the next patch version when CI passes on `main`; `release.yml` publishes the executables, the installer and their SHA-256 |
| Distribution | GitHub Releases: `earshot-setup.exe`, `earshot-win-x64.exe`, `earshot-app-win-x64.exe` (+ `.sha256`) |
| License | MIT-0 |

## Conventions

- Paths are relative to the repository root, for example
  [`src/Earshot.Core/Pipeline/RecordingEngine.cs`](../../../src/Earshot.Core/Pipeline/RecordingEngine.cs).
- Code snippets are copies of the real code, sometimes shortened with `// ...`. XML documentation comments
  (`///`) are omitted when they only repeat the text.
- Diagrams are in [Mermaid](https://mermaid.js.org/), rendered by GitHub.
- **💡 Analogy** explains a concept with a comparison. **⚠️ Watch out** points out pitfalls.
- **🧪 Try it** proposes a command or a short program to observe the concept on your machine.
- **"Inside"** sections go one level deeper; **"What if...?"** sections cover edge cases.
- Numbers marked *illustrative* only make an example concrete; all others were checked in the code, the
  README or the git history.
- **📚** links point to official documentation.
- Technical terms link to their page in [Concepts](08-concepts/README.md). **📖 From scratch** boxes at the
  start of a section say which concept pages to read first.
- The same pages exist in [Portuguese](../pt-BR/README.md) and [Spanish](../es/README.md), with the same file
  names, so a link from one language can be turned into another by changing `en` in the path.
