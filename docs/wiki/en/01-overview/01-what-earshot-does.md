# What Earshot does

[← Home](../README.md) · [Overview](01-what-earshot-does.md) · [Home](../README.md) · Next: [Architecture →](02-architecture.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

This page describes the product **from an engineer's point of view**: the problem it solves, what the code
promises and what it does not, the programs it is made of, every file it reads or writes, and exactly when it
talks to the network. The user-facing version of the same story is the [README](../../../../README.md) and the
[user guide](../../../manual.md).

---

## The problem

People spend hours a day in online meetings (Teams, Google Meet, Zoom, Slack, Discord...). What was decided
lives in someone's memory or in hasty notes. The usual fixes have costs:

| Usual fix | Cost |
|---|---|
| A meeting "bot" that joins the call (cloud note-takers) | Everyone sees it; the audio goes to a company's servers; an account and often a subscription. |
| The meeting app's own recording | Only some apps have it, often only for the organizer, and the file lands in that app's cloud. |
| Pressing "record" in a separate tool | You forget. And you still have to transcribe it. |

Earshot's answer: a small program that **lives next to the clock**, **notices by itself** when a meeting
starts (an app opens the microphone), **records both sides** of the call on the computer, and **transcribes
it on the computer** with an open speech model ([Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).
No bot, no account, no upload.

> 💡 **Analogy.** Earshot is a court stenographer who sits in your office all day. When a call starts they
> start typing; when it ends they put the typed pages in a folder with today's date. They never leave the
> room with the pages. Where the analogy stops working: the stenographer understands what they hear; Earshot
> only turns sound into words, and it can mishear names and jargon (see [What it does not guarantee](#what-it-does-not-guarantee)).

---

## What it does, in one paragraph per step

1. **Detects meetings.** Every `Trigger.PollSeconds` (default 2 s) the recorder asks Windows which processes
   hold an *active capture session* on a microphone (the same data the volume mixer shows), plus the privacy
   registry that drives the taskbar's microphone icon. When a relevant app appears, a **session** starts.
   See [Detection](../03-modules/core-detection.md).
2. **Records both sides.** The microphone the meeting app uses ("Me", `me.wav`) and a *loopback* copy of what
   the speakers or headset play ("Others", `others.wav`) are written as two 16 kHz mono WAV files that share one
   clock. The microphone follows the app if it moves to another one mid-call; the loopback is the Windows default
   output, or, with `Audio.FollowAppOutput` on (off by default), the output the app plays on, followed likewise.
   See [Audio](../03-modules/core-audio.md) and [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md).
3. **Transcribes while recording.** Every 2 minutes of a meeting, what was recorded so far is transcribed (a
   little behind), so that when it ends only the last minutes are left. With task detection on, every 15 s
   instead (step 9). See [Pipeline](../03-modules/core-pipeline.md).
4. **Ends the session** after `Trigger.GraceSeconds` (default 20 s) without any relevant app on the
   microphone, so a mute or a device switch does not split one meeting in two.
5. **Turns audio into text.** Each track goes through voice-activity detection and Whisper; echo and typical
   Whisper "hallucinations" are dropped. See [Transcription](../03-modules/core-transcription.md).
6. **Tells speakers apart** (optional): *Speaker 1*, *Speaker 2*..., or a real name for voices you taught it.
   See [Diarization](../03-modules/core-diarization.md).
7. **Writes the transcript** (Markdown with a YAML header), the meeting's audio as MP3 next to it, and the
   screenshots taken during the meeting. See [Output](../03-modules/core-output.md).
8. **Optionally describes the meeting** (subject, tags, people, summary) with a local language model or an
   AI provider. See [Meeting details](../03-modules/core-details.md).
9. **Optionally points out tasks** while the meeting goes on (`TaskDetection.Enabled`, off by default): a
   language model reads the lines just transcribed, each task someone asked for becomes a card in the app, and
   only a click opens it in the Codex or Claude app with the prompt written, **not sent**. See
   [Task detection](../03-modules/core-task-detection.md).
10. **Cleans up** recordings and MP3s older than `Retention.Days` (default 30), and task lists older than
    `TaskDetection.KeepDays` (default 30). A new install keeps the transcripts; they can be set to go too. See [Retention](../03-modules/core-retention.md).

The full story, step by step and with diagrams, is [The life of a meeting](03-life-of-a-meeting.md).

---

## What it guarantees

These are promises the code is built around. Each one names where it is enforced.

| Guarantee | How the code keeps it |
|---|---|
| **One recorder at a time** (a meeting is never recorded twice) | A named mutex `Local\Earshot.Run` taken by `EngineControl.TryAcquire()`; `earshot run`, `earshot record` and `earshot retry` all need it. The app never records: it starts and drives `earshot.exe`. See [Architecture › One recorder](02-architecture.md#one-recorder-many-controllers). |
| **Audio is on disk while recording** | `TrackWriter` writes straight into the session folder and flushes every 5 s (`FlushInterval`). Nothing is kept only in memory. |
| **A crash, reboot or update loses no meeting** | Each session has a `session.json` with a `Status`. On start, `RecordingEngine.RecoverUnfinished()` queues every session still `Recording`, `Pending` or `Transcribing`. `WavFile.RepairHeader` fixes WAV headers left unfinished. |
| **A crash loop cannot happen** | A session that was `Transcribing` when Earshot died `SessionStore.MaxAttempts` (3) times is marked `Failed` instead of retried at every start (commit `1faac82`). |
| **A failed transcription keeps its audio** | `Failed` sessions are skipped by retention and listed in the tray, the dashboard, `earshot status`; `earshot retry` transcribes them again (commit `1faac82`). |
| **Updates never interrupt a meeting** | The update loop waits while `RecordingEngine.IsBusy` (a meeting being recorded, or meetings waiting for / undergoing transcription). |
| **Logs never contain what was said** | `Log` is documented as "operational metadata only"; `StatusFile` as "metadata only, never transcript text". This is a convention every caller follows, not something the logger can check. The task detection part of `status.json` (`TaskDetectionStatus`) holds counts and paths only, and the detector logs a task by its id, not its title (test `The_log_never_holds_what_was_said`). |
| **Settings changes apply without restart** (most of them) | `ConfigReloader` watches `config.json` every 2 s; `LiveConfig` swaps the sections of the running options. A few keys wait for a restart (see [Architecture › Live configuration](02-architecture.md#live-configuration)). |
| **A portable or test copy never disturbs the installed one** | With `EARSHOT_HOME` set, every kernel object name, the startup entry and the API-key vault get a suffix derived from that folder (`EarshotPaths.InstanceName`, commits `a8bd62d`, `ffd3ac5`). |
| **Task detection never acts by itself, and changes nothing when off** | Off (the default), `TaskDetector.Pace` answers `null` and the engine keeps its own pace; nothing else of it runs. On, a task is only a card: the app opens it in an agent's app on the user's click (`AgentHandoff.Open`), with the prompt written and not sent. The engine never waits for the detector and only logs what it throws (`RecordingEngine.Companion`). |
| **A helper process never outlives Earshot** | `llama-server.exe` is put in a Windows *job object* with "kill on job close" (`ChildProcessJob`). See [Job objects](../08-concepts/job-objects.md). |

## What it does not guarantee

Knowing the limits matters as much as knowing the features. None of these is a bug; they follow from the
design.

| Not guaranteed | Why |
|---|---|
| **Detecting a meeting in which no app opens the microphone** (a webinar you only watch) | The default trigger (`Trigger.Mode = MicActivity`) is "an app captures from a microphone". `Continuous` mode records all the time in chunks instead. |
| **Recording the first seconds** when `Trigger.StartSeconds > 0` | The session only starts after an app held the microphone that long ("The first seconds of a meeting are not recorded", `TriggerOptions`). Default is 0. |
| **Keeping very short sessions** | A session shorter than `Trigger.MinSessionSeconds` (60 s) is deleted, unless it has screenshots (`RecordingEngine.Finish`). |
| **Correct spelling of names and jargon** | Whisper guesses; the vocabulary list (`Transcription.Vocabulary`) helps but cannot promise. |
| **Correct speaker labels** | Diarization is statistical: overlapping speech and similar voices get mixed (README, *Who is speaking?*). Only *Me* vs *Others* is reliable, because those are separate tracks. |
| **Real-time captions** | Live transcription runs every 2 minutes and leaves the last 30 s alone (`PcmTrackReader.LiveMargin`); with task detection on, every 15 s with a 3-s margin (`TaskDetection.IntervalSeconds`, `TaskDetector.FastMargin`). The transcript is complete only after the meeting ends. |
| **Finding every task, and only real ones** | A language model decides (`TaskDetection.Sensitivity`: `strict`, `normal`, `broad`); the shortcut `Shift+Win+K` asks it to look again at the 90 s before it was pressed. |
| **The very last seconds before a hard power-off** | The OS kills the process; audio written since the last flush (at most about 5 s) may be lost. The rest is recovered on the next start. |
| **Protection from malware running as you** | Transcripts are plain files in your profile; the API key is protected by Windows for your logon, which any program running as you can also use (`ApiKeyVault` remarks). |
| **Anything but Windows 10/11 x64** | `Directory.Build.props` targets `net11.0-windows` and `win-x64`; audio capture is WASAPI, detection reads Windows-only data. |

> ⚠️ **Watch out.** Recording a conversation can be illegal without consent. The README's *Privacy and
> consent* section asks users to tell the other participants. The code cannot enforce this.

---

## The three programs

The repository builds **three projects** into **two executables**. The details of why are in
[Architecture](02-architecture.md); here is the user-visible split.

| Project | Output | What it is | Who starts it |
|---|---|---|---|
| [`src/Earshot.Core`](../../../../src/Earshot.Core) | `Earshot.Core.dll` (inside both executables) | Everything that is not a user interface: detection, audio, transcription, diarization, pipeline, output, details, retention, updates, platform glue. | Nobody: it is a library. |
| [`src/Earshot.Cli`](../../../../src/Earshot.Cli) | `earshot.exe` | The command line ([Spectre.Console](../02-fundamentals/09-console-apps-with-spectre.md)), **and** the background recorder with its tray icon (`earshot run --background`), **and** the terminal dashboard (`earshot`), **and** the MCP server (`earshot mcp`). | You, Windows at logon, the app, an AI agent. |
| [`src/Earshot.App`](../../../../src/Earshot.App) | `earshot-app.exe` | A WPF window "over" the recorder: settings, meeting list and search, voices, models, AI summaries, the tasks found in meetings. It **never records**. | You (Start menu), the tray menu (*Open Earshot*). |

```mermaid
flowchart LR
    U((You)) -->|"Start menu"| APP["earshot-app.exe<br/>(window)"]
    U -->|terminal| CLI["earshot.exe &lt;command&gt;"]
    W((Windows logon)) -->|"HKCU Run key"| BG
    APP -->|"starts if not running"| BG["earshot.exe run --background<br/>(THE recorder + tray icon)"]
    CLI -->|"starts / signals"| BG
    AG((AI agent)) -->|stdio| MCP["earshot.exe mcp"]
    BG -->|"status.json"| APP
    BG -->|"status.json"| CLI
    BG -->|"status.json"| MCP
```

Why one executable plays so many roles: a single self-contained `earshot.exe` (about 80 MB, .NET included) is
easy to install, update and put on the `PATH`. Which role it plays is decided by its arguments and by one
environment variable, `EARSHOT_BACKGROUND=1` (see [Architecture › Process model](02-architecture.md#process-model)).

---

## Files on disk

Everything Earshot writes is under the user's profile, so no personal path is ever hard-coded
(`EarshotPaths`). `EARSHOT_HOME` moves **all** of it into one folder (portable mode, tests). `EARSHOT_CONFIG`
points to a specific configuration file.

### Where the folders are

| Name in code | Default | With `EARSHOT_HOME=D:\E` |
|---|---|---|
| `EarshotPaths.ConfigDir` (roaming) | `%APPDATA%\Earshot` | `D:\E` |
| `EarshotPaths.LocalDir` (this machine) | `%LOCALAPPDATA%\Earshot` | `D:\E` |
| `EarshotPaths.ModelsDir` (unless `Model.Directory`) | `%LOCALAPPDATA%\Earshot\models` | `D:\E\models` |
| `EarshotPaths.LogsDir` | `%LOCALAPPDATA%\Earshot\logs` | `D:\E\logs` |
| `EarshotPaths.DefaultAudioDir` (unless `Output.AudioDir`) | `%LOCALAPPDATA%\Earshot\recordings` | `D:\E\recordings` |
| `EarshotPaths.DefaultTranscriptsDir` (unless `Output.TranscriptsDir`) | `Documents\Earshot\Transcripts` | `D:\E\transcripts` |
| Install folder (installer, [Installer](../05-operations/03-installer.md)) | `%LOCALAPPDATA%\Programs\Earshot` | (not affected) |

### Every file, who writes it, who reads it

| File | Folder | Written by | Read by | Content |
|---|---|---|---|---|
| `config.json` | ConfigDir | `ConfigStore.Save` (CLI `config`, app pages, setup) | everyone; `ConfigReloader` in the recorder every 2 s | All settings (`EarshotOptions`). See [Configuration](../03-modules/core-configuration.md). |
| `app.json` | LocalDir | the app (`AppPreferences`) | the app | Theme, accent color, interface language. (The README says "next to `config.json`"; the code puts it in LocalDir. Same folder only with `EARSHOT_HOME`.) |
| `status.json` | LocalDir | the recorder, every second (`StatusFile.Write`) | dashboard, tray, app, `earshot skip`, `earshot mcp` | A `StatusSnapshot`: state, app, levels, queue, failed meetings, pause, last 8 log events, and with task detection on its state, counts and file paths (`Tasks`). Deleted when the recorder stops. |
| `open-page.txt` | LocalDir | the tray, when a task balloon is clicked (`AppPageRequest.Write`) | the app, when it opens or comes to the front (`AppPageRequest.Take`, then deleted) | The page to show (`tasks`). Ignored after a minute. |
| `pause.json` | LocalDir | `earshot pause`, the app, the tray (`PauseState`) | the recorder | Until when recording is paused. Absent = not paused. Survives restarts. |
| `voices.json` | LocalDir | `earshot voices add`, the app (`VoiceLibrary`) | the transcriber | Voice prints (numbers), never audio. |
| `details.lock` | LocalDir | `LocalModelTurn.TakeAsync` (meeting details; task detection's final reading with the local model) | other Earshot processes | An exclusive, delete-on-close file: one local language model at a time on this computer. |
| `logs\earshot-yyyyMMdd.log` | LocalDir | `Log` in every process | you, `earshot gpu status` | One line per event. Kept 14 days (`Log.Prune()` at each CLI start). |
| `models\ggml-*.bin` | models | `ModelDownloader` | `WhisperTranscriber` | Whisper models and the Silero VAD model. |
| `models\*.onnx` | models | `ModelDownloader` | diarization | Segmentation and speaker-embedding models. |
| `models\cuda\...` | models | `earshot gpu install` (`CudaRuntime`) | Whisper.net | Optional NVIDIA runtime. |
| `models\llama.cpp-b13004\`, `models\*.gguf` | models | `DetailsSetup` | `LlamaServer` | llama.cpp and the local language model for meeting details. |
| `recordings\<yyyyMMdd-HHmmss-app>\session.json` | AudioDir | `SessionStore.Save` (atomic) | the recorder, `earshot status`, retention | A `SessionInfo`: app, title, times, status, attempts, tracks, screenshots, error. |
| `...\me.wav`, `...\others.wav` | session folder | `TrackWriter` | transcription, diarization, export | 16 kHz mono 16-bit PCM. |
| `...\me.wav.chunks.json` | session folder | `ChunkCache` | the final transcription | Text already transcribed while recording. |
| `...\others.wav.diarization.json` | session folder | `DiarizationCache` | the final diarization | Speaker windows already done. |
| `...\others.wav.voices.json` | session folder | `MeetingVoices` | `earshot voices add --transcript` | Each speaker's voice print. |
| `...\tasks.json` | session folder | the recorder and the app, through `TaskStore.Update` (named mutex, atomic) | the app's *Tasks* page, `earshot mcp` | Task detection only: the meeting's tasks while it goes on (`TaskFile`). Moved next to the transcript at the end. |
| `...\live.md` | session folder | `TaskDetector`, after each live pass | `earshot mcp` (`live_transcript`) | Task detection only: what is transcribed so far, as transcript lines. |
| `...\meeting.mp3` (etc.) | session folder | `SessionTranscriber.SaveRecordingOnly` | your own tools | Only when `Transcription.Enabled = false`. |
| `<date>\<HHmm-app-title>.md` (or `.txt`) | TranscriptsDir | `TranscriptWriter.Write` | you, the app, search, MCP, retention | The transcript. Carries the marker `generator: Earshot` so retention knows it is Earshot's. |
| `<name>.mp3`, `<name>.me.mp3`, `<name>.others.mp3` | TranscriptsDir | `MeetingAudioExporter` | you | The meeting's audio next to its transcript. |
| `<name>\00-12-34.png` | TranscriptsDir | `SessionStore.AddScreenshot` | the transcript links it | Screenshots taken with `Shift+Win+X`. |
| `<name>.details.json` | TranscriptsDir | `MeetingDetailsFile.Write` | the app, search, MCP | Subject, tags, people, summary. |
| `<name>.tasks.json` | TranscriptsDir | `TaskStore.Move` (the recorder), then `TaskStore.Update` (the app) | the app, MCP, retention | The tasks found in the meeting and their state (new, sent, dismissed). Deleted with the transcript, or after `TaskDetection.KeepDays`. |
| `<name>.summary.md` | TranscriptsDir | an AI agent (the [skill](../03-modules/agent-skill.md)) — **never Earshot** | the app, search, MCP, retention | Human summary with YAML front matter. |
| `earshot.exe.new`, `earshot.exe.old` | install folder | `UpdateService` | the next start (cleanup) | The update being installed / the previous version. |
| `HKCU\...\CurrentVersion\Run` value `Earshot` | registry | `StartupRegistration` | Windows at logon | `"...\earshot.exe" run --background`. See [Windows registry](../08-concepts/windows-registry.md). |
| Credential `Earshot/<provider>` | Credential Manager | the app (`ApiKeyVault`) | `ApiDetails` | An AI provider's API key. See [Credential Manager](../08-concepts/credential-manager.md). |
| An `earshot` entry in `claude_desktop_config.json`, `~\.claude.json` and `~\.codex\config.toml` | Claude's and Codex's settings | [`AgentConnector`](../03-modules/agent-skill.md#connecting-claude-and-codex-earshot-connect), only when you connect one of them | Claude, Codex | Where Earshot's MCP server is. A copy of the file stays next to it (`.earshot-backup`), except `.claude.json`, which Claude Code changes itself; disconnecting or uninstalling takes the entry out. |

> 🧪 **Try it.** See the files a portable copy would create, without touching your real Earshot data:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-play"
> earshot config path        # prints ...\earshot-play\config.json
> earshot status             # reads that folder only
> Get-ChildItem $env:EARSHOT_HOME -Recurse | Select-Object FullName
> Remove-Item Env:EARSHOT_HOME
> ```

---

## Privacy model

Earshot's privacy rests on four decisions, each visible in the code:

1. **Compute where the data is.** Whisper (through Whisper.net/whisper.cpp), the voice-activity model, the
   diarization models (sherpa-onnx) and, optionally, the language model (llama.cpp) all run on the user's
   computer. See [Neural network inference](../08-concepts/neural-network-inference.md).
2. **No telemetry, no account.** There is no code that sends usage data. The only outgoing connections are
   listed in the next section.
3. **Metadata-only side channels.** The log (`Log`), the status file (`StatusFile`) and the tray balloons carry
   app names, times, paths and error messages, never transcript text. `EngineEvents` centralizes the two log
   messages other code parses, so they cannot drift. One exception: the *Task detected* balloon shows the
   task's title, which the language model wrote from what was said.
4. **Secrets in the OS store.** API keys go to the Windows Credential Manager with `CRED_PERSIST_LOCAL_MACHINE`
   ("never roams"), are typed only in the app (not on the command line, so they stay out of shell history), and
   are sent only to the provider's own host over HTTPS (`ApiDetails` guard).

What is **not** protected by Earshot: transcripts and audio are ordinary files readable by anything running as
you; sending a transcript to a cloud AI (chat, agent, `Details.Provider`, or task detection with a provider)
is your choice, and so is sending a task to the Codex or Claude app; the
`Output.OnSessionComplete` command is yours. The security side is covered in depth in the
[threat model](../06-security-and-privacy/01-threat-model.md).

## What goes online, and when

| What | Host (from the code) | When | Verified how |
|---|---|---|---|
| Whisper models | `huggingface.co/ggerganov/whisper.cpp` (`ModelInfo.DownloadUri`) | First run, or `earshot models download` | Size compared with `Content-Length` (no pinned hash). An interrupted download continues. |
| Silero VAD model | via Whisper.net's `WhisperGgmlDownloader` | First run when `Model.UseVad` | — |
| Diarization models | `huggingface.co` and `github.com/k2-fsa/sherpa-onnx` releases (`ModelCatalog`) | When diarization is turned on | — |
| CUDA runtime | `api.nuget.org`, `developer.download.nvidia.com` (`CudaRuntime`) | Only `earshot gpu install` | Pinned SHA-256. |
| llama.cpp and the language model | `github.com/ggml-org/llama.cpp`, `huggingface.co` (`DetailsCatalog`) | Only when downloaded for meeting details | Pinned SHA-256. |
| Update check | `api.github.com/repos/<Updates.Repository>/releases` (`UpdateService.CheckAsync`) | 1 min after start, then every `Updates.CheckIntervalHours` (6 h), if `Updates.AutoCheck` | — |
| Update download | the release assets (HTTPS only) | When a newer version exists and `Updates.AutoInstall` | SHA-256 from the release's `.sha256` asset; a release without it is refused. |
| Meeting transcript text + vocabulary | `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com` (`ApiDetails`) | Only with `Details.Provider` set and a key saved | HTTPS; any other host is refused. |
| The lines just transcribed (and the `TaskDetection.ContextMinutes` before them), the meeting's title, the titles of the tasks already found, your projects' names and keywords | The same three hosts (`TaskModels` → `ApiDetails`) | While a meeting is recorded, every `TaskDetection.IntervalSeconds` (15 s), only with `TaskDetection.Enabled` and a provider: `TaskDetection.Provider`, or the default `summaries`, which follows `Details.Provider` | HTTPS; the same host check. With the local model, nothing leaves the computer. |
| Nothing else | — | — | `llama-server` runs with `--offline` and listens on `127.0.0.1` only. The MCP server talks over stdio; what Claude or Codex reads through it goes to their makers, when you ask them something. A task sent to an agent is a `codex://` or `claude://` link opened by Windows on your click; what that app does next is its own. |

> ⚠️ **Watch out.** "Verified" above means *integrity of the download*, not *authenticity of the author*: a
> checksum published next to a file in the same release protects against a broken download, not against a
> compromised release. Code signing (not active yet, see [Code signing](../08-concepts/code-signing.md)) is what
> would add authenticity. See also [Cryptographic hash](../08-concepts/cryptographic-hash.md).

---

## Where to go next

- How the code is organized: [Architecture](02-architecture.md).
- The journey of one meeting through the code: [The life of a meeting](03-life-of-a-meeting.md).
- A word you do not know: [Glossary](04-glossary.md).

## Self-check

1. Which two sources does the recorder combine to know which app is using the microphone?
   <details><summary>Answer</summary>WASAPI audio sessions (`AudioSessionMicUsageSource`, the volume-mixer data) and the privacy "capability access" registry (`RegistryMicUsageSource`), merged by `CompositeMicUsageSource`.</details>
2. Why can a meeting never be recorded twice, even with the app, the dashboard and a terminal all open?
   <details><summary>Answer</summary>Only the process that holds the named mutex `Local\Earshot.Run` records (`EngineControl.TryAcquire`). The app never records; it starts `earshot run --background` and sends it signals.</details>
3. Earshot crashed in the middle of a meeting. What happens on the next start?
   <details><summary>Answer</summary>`RecoverUnfinished` finds the session with `Status = Recording` in its `session.json`, sets `EndedAt` to the last write time of its WAV files, and queues it. Before transcribing, `WavFile.RepairHeader` fixes the WAV sizes.</details>
4. Where is `app.json`, and where does the README say it is?
   <details><summary>Answer</summary>In `EarshotPaths.LocalDir` (`%LOCALAPPDATA%\Earshot`). The README says "next to `config.json`", which is in `%APPDATA%\Earshot`; they coincide only with `EARSHOT_HOME`.</details>
5. Which outgoing connections can send what was said in a meeting, and what turns them on?
   <details><summary>Answer</summary>Two requests to an AI provider (Anthropic, OpenAI, Google), each needing a key saved in the app: the meeting details, when `Details.Provider` is not `local` (the transcript text and the vocabulary); and task detection, when `TaskDetection.Enabled` is on and its provider (or, with `summaries`, the details' one) is not `local` (the lines just said, every few seconds, while the meeting is recorded).</details>
6. Why does `status.json` exist at all, instead of the app asking the recorder directly?
   <details><summary>Answer</summary>The recorder is another process. Writing a small JSON snapshot every second is the simplest inter-process channel that many readers (tray, dashboard, app, MCP, `earshot skip`) can use without any connection or protocol. See [Inter-process communication](../08-concepts/inter-process-communication.md).</details>
