# Glossary

[← The life of a meeting](03-life-of-a-meeting.md) · [Overview](01-what-earshot-does.md) · [Home](../README.md) · Next: [Digital audio →](../02-fundamentals/01-digital-audio.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Every term used in this wiki, with a one-line definition and where to read more. Numbers in definitions are the
defaults found in the code. Terms are grouped by subject and sorted alphabetically inside each group; use your
browser's search (`Ctrl+F`) to find one.

- [Earshot's own words](#earshots-own-words)
- [Audio](#audio)
- [Speech recognition and AI](#speech-recognition-and-ai)
- [Windows and .NET](#windows-and-net)
- [User interface](#user-interface)
- [Build, release and security](#build-release-and-security)

---

## Earshot's own words

| Term | Definition | Read more |
|---|---|---|
| **After-update** | The `--after-update <pid>` argument a freshly installed version receives, so it waits for the old process to exit and deletes `earshot.exe.old`. | [Updates](../03-modules/core-updates.md) |
| **App** (the Earshot app) | `earshot-app.exe`, the WPF window over the recorder; it never records by itself. | [App: shell and services](../03-modules/app-shell-and-services.md) |
| **Attempts** | How many times a session's transcription was started (`SessionInfo.Attempts`), saved before each try; at 3 (`SessionStore.MaxAttempts`) it is marked *Failed*. | [Life of a meeting › Crash recovery](03-life-of-a-meeting.md#crash-recovery) |
| **Background mode** | `earshot run --background` with `EARSHOT_BACKGROUND=1`: the recorder without a window, with a tray icon. | [Architecture › Process model](02-architecture.md#process-model) |
| **Busy** | `RecordingEngine.IsBusy`: a meeting is being recorded, or meetings wait for / undergo transcription. Updates wait while busy. | [Pipeline](../03-modules/core-pipeline.md) |
| **Chunk** (continuous) | One piece of a `Continuous`-mode recording, `Trigger.ChunkMinutes` (15) long. | [Life of a meeting › Continuous mode](03-life-of-a-meeting.md#continuous-mode) |
| **Chunk** (speech) | A stretch of speech of at most 28 s, found by VAD, sent to Whisper as one piece; its text is cached in `*.chunks.json`. | [Transcription](../03-modules/core-transcription.md) |
| **Chunk cache** | `ChunkCache`, `me.wav.chunks.json`: the text of each speech chunk already transcribed, reused only when start, end and settings match exactly. | [Transcription](../03-modules/core-transcription.md) |
| **Companion** (meeting companion) | An `IMeetingCompanion` set as `RecordingEngine.Companion`: it follows each meeting beside the engine (sets the live pace, hears each live pass, the end, the transcript); the engine never waits for it and only logs what it throws. Task detection is the one there is. | [Task detection](../03-modules/core-task-detection.md) |
| **Continuous mode** | `Trigger.Mode = Continuous`: record all the time in chunks, with no detection. | [Pipeline](../03-modules/core-pipeline.md) |
| **Controller** | Any process that sends the recorder a signal (`earshot stop/pause/skip/retry`, the app, the tray). | [Architecture › One recorder](02-architecture.md#one-recorder-many-controllers) |
| **Crash-loop guard** | The rule that marks a session *Failed* after Earshot died 3 times while transcribing it, instead of retrying it at every start. | [Life of a meeting › Crash recovery](03-life-of-a-meeting.md#crash-recovery) |
| **Dashboard** | The live status in a terminal (`earshot`), redrawn twice a second from `status.json`. | [CLI: program and commands](../03-modules/cli-program-and-commands.md) |
| **Details** (meeting details) | A meeting's subject, tags, people and summary, in `<name>.details.json` or the front matter of `<name>.summary.md`. | [Meeting details](../03-modules/core-details.md) |
| **Discard / skip** | *Don't record this meeting*: stop recording the current meeting and delete it (`RecordingEngine.DiscardCurrent`). | [Life of a meeting › Skip](03-life-of-a-meeting.md#skip-dont-record-this-meeting) |
| **Done** | Session status after its transcript (or record-only audio) was written. | [Pipeline](../03-modules/core-pipeline.md) |
| **Engine** | `RecordingEngine`, the always-on loop inside the recorder: detection, sessions, queue. | [Pipeline](../03-modules/core-pipeline.md) |
| **Engine state** | `Starting`, `Listening`, `Recording`, `Paused`, `Stopped` (`EngineState`). | [Pipeline](../03-modules/core-pipeline.md) |
| **Failed** | Session status after all attempts failed; its audio is kept until `earshot retry` or `--discard`. | [Pipeline](../03-modules/core-pipeline.md) |
| **Fast margin** | `TaskDetection.FastMargin` (on): with task detection, live passes leave out only the last 3 s of the tracks (`TaskDetector.FastMargin`) instead of 30 s. | [Task detection](../03-modules/core-task-detection.md) |
| **Front window** | The "one Earshot window" role shared by the app and the dashboard (`FrontWindow`, mutex `Local\Earshot.Dashboard`). | [Architecture › One window at a time](02-architecture.md#one-window-at-a-time-frontwindow) |
| **Grace** (grace period) | `Trigger.GraceSeconds` (20): how long the microphone must be free before a session ends, so a mute or device switch does not split a meeting. | [Detection](../03-modules/core-detection.md) |
| **Hook** | `Output.OnSessionComplete`: a command run through `cmd.exe` after each meeting, with `EARSHOT_*` environment variables. | [Life of a meeting › The hook](03-life-of-a-meeting.md#the-onsessioncomplete-hook) |
| **Ignored apps / only apps** | `Trigger.IgnoredApps` / `Trigger.OnlyApps`: apps that never / alone start a session, matched at the start of a word. | [Detection](../03-modules/core-detection.md) |
| **Instance name** | A name with a suffix derived from `EARSHOT_HOME` (`EarshotPaths.InstanceName`), so a portable copy has its own locks, startup entry and key vault. | [Architecture › Data folders](02-architecture.md#data-folders-and-portable-mode) |
| **Known voice** | A person taught with `earshot voices add`, kept as voice prints in `voices.json`. | [Diarization](../03-modules/core-diarization.md) |
| **Label** | The speaker name on a transcript line: `Me`, `Others`, `Speaker N`, or a known name (`Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate`). | [Output](../03-modules/core-output.md) |
| **Launcher** | The short-lived `earshot.exe run --background` started at logon, which only starts the invisible recorder and exits. | [Life of a meeting › Logon](03-life-of-a-meeting.md#1-logon-the-recorder-starts) |
| **Listening** | Engine state while waiting for an app to use the microphone. | [Pipeline](../03-modules/core-pipeline.md) |
| **Live margin** | The last 30 s of a track still being recorded, left alone by live transcription and diarization (`PcmTrackReader.LiveMargin`); 3 s with task detection's fast margin. | [Transcription](../03-modules/core-transcription.md) |
| **Live pace** | `LivePace(Interval, FirstPass, Margin)`: how often a companion wants the meeting transcribed while recorded; task detection asks for 15 s, 15 s, 3 s. `null` keeps the engine's own pace. | [Life of a meeting › Task detection](03-life-of-a-meeting.md#task-detection-optional) |
| **Live pass / live transcription** | Every 2 min of a meeting (`LivePassInterval`), transcribing and diarizing what was recorded so far (`LiveTranscription`); every 15 s with task detection on (diarization stays at 2 min). | [Life of a meeting › Live transcription](03-life-of-a-meeting.md#live-transcription) |
| **Live transcript** | What a live pass has transcribed so far, both tracks merged (`LiveTranscript`); task detection writes it as `live.md` in the recording folder, for the MCP tool `live_transcript`. | [Task detection](../03-modules/core-task-detection.md) |
| **Marked task** | A card added by the shortcut `Shift+Win+K` (`TaskDetection.Hotkey`, `TaskDetector.MarkHere`): "there is a task here"; the next check reads the 90 s before it again (`DetectedTask.Marked`). | [Task detection](../03-modules/core-task-detection.md) |
| **Me / Others** | The two tracks and their default labels: your microphone and the computer's sound. | [Audio](../03-modules/core-audio.md) |
| **Meeting title** | The meeting's name read from the meeting app's window titles (`MeetingTitle`, `MeetingTitleSampler`). | [Detection](../03-modules/core-detection.md) |
| **MicActivity mode** | `Trigger.Mode = MicActivity` (default): a session starts when a relevant app captures from a microphone. | [Detection](../03-modules/core-detection.md) |
| **Min session** | `Trigger.MinSessionSeconds` (60): shorter sessions without screenshots are deleted. | [Pipeline](../03-modules/core-pipeline.md) |
| **Pause** | No meeting is recorded until a time (`pause.json`, `PauseState`); survives restarts. | [Life of a meeting › Pause](03-life-of-a-meeting.md#pause) |
| **Pending** | Session status: recorded, waiting in the queue (also after a shutdown or a failed attempt). | [Pipeline](../03-modules/core-pipeline.md) |
| **Portable mode** | Running with `EARSHOT_HOME` set: all data in one folder, separate locks. | [Environment variables](../08-concepts/environment-variables.md) |
| **Queue** (transcription queue) | The `Channel<SessionInfo>` of ended meetings, transcribed one at a time by the worker. | [Producer-consumer queue](../08-concepts/producer-consumer-queue.md) |
| **Record only** | `Transcription.Enabled = false`: sessions are recorded and their audio saved, never transcribed. | [Life of a meeting › Transcription is off](03-life-of-a-meeting.md#transcription-is-off) |
| **Recorder** | The one process that records: `earshot run --background` (or `--foreground`), holder of `Local\Earshot.Run`. | [Architecture › One recorder](02-architecture.md#one-recorder-many-controllers) |
| **Recording** | Engine state, and session status, while audio is being captured. | [Pipeline](../03-modules/core-pipeline.md) |
| **Restart budget** | `RestartBudget`: a lost capture may restart 20 times in a row; a minute of stable capture resets the count. | [Audio](../03-modules/core-audio.md) |
| **Restart-only setting** | A setting the running loops are built on (`Trigger.Mode`, `PollSeconds`, `ChunkMinutes`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`); applied at the next start. | [Configuration](../03-modules/core-configuration.md) |
| **Retention** | Deleting recordings and MP3s older than `Retention.Days` (30), hourly, and transcripts too when `DeleteTranscripts` is on (off in a new install); never untranscribed sessions. Task lists also go after `TaskDetection.KeepDays` (30). | [Retention](../03-modules/core-retention.md) |
| **Send target** | A button of each task card: `codex`, `claude` or the name of a tool of the user's (`TaskDetection.Tools`); `TaskDetectionOptions.SendTargets()` lists them, the main one (`Target`) first. A click opens it with the prompt written, never sent. | [Task detection](../03-modules/core-task-detection.md) |
| **Session** | One recording: a folder in `Output.AudioDir` with `session.json` and its tracks (`SessionInfo`). | [Pipeline](../03-modules/core-pipeline.md) |
| **Session id** | `yyyyMMdd-HHmmss-<app>` (plus `-2`, `-3`... on a clash): the session folder's name. | [Pipeline](../03-modules/core-pipeline.md) |
| **Shared clock** | The one `Stopwatch` both tracks follow, so the same time means the same instant in `me.wav`, `others.wav` and the transcript. | [Audio](../03-modules/core-audio.md) |
| **Skill** (agent skill) | `analyze-meeting`, a `SKILL.md` that teaches coding agents to turn a transcript into tasks; installed by `earshot skill install` or `earshot connect`. | [Agent skill](../03-modules/agent-skill.md) |
| **Sleep gap** | Two engine ticks more than 60 s apart (`SleepGapThreshold`): the computer slept, so the meeting ends where the gap began. | [Life of a meeting › Sleep](03-life-of-a-meeting.md#sleep-and-hibernation) |
| **Stale status** | A `status.json` older than 5 s (`StatusSnapshot.StaleAfter`): treated as "not running". | [Architecture › The status](02-architecture.md#the-status-statusjson) |
| **Start delay** | `Trigger.StartSeconds` (0): an app must hold the microphone this long before a session starts. | [Detection](../03-modules/core-detection.md) |
| **Status snapshot** | `StatusSnapshot`: what the recorder is doing, written to `status.json` every second; metadata only. | [Pipeline](../03-modules/core-pipeline.md) |
| **Summary** (`.summary.md`) | The human-readable summary an AI agent writes next to a transcript; Earshot never writes it, but reads its front matter. | [Output](../03-modules/core-output.md) |
| **Switched** | Tracker event: the app that started the session let go while another app holds the microphone: end this meeting, start a new one. | [Detection](../03-modules/core-detection.md) |
| **Task** (detected task) | Something someone asked for or took on in a meeting, found by the language model (`DetectedTask`): title, description, quote, who asked, time, project folder, questions; state `New`, `Sent` or `Dismissed`. | [Task detection](../03-modules/core-task-detection.md) |
| **Task detection** | Optional feature, off by default (`TaskDetection.Enabled`): while a meeting is recorded, a language model reads the lines just said and turns tasks into cards; the user hands one to the Codex or Claude app by a click. | [Task detection](../03-modules/core-task-detection.md) |
| **Task file** (task list) | A meeting's `TaskFile`: `tasks.json` in its recording folder while it goes on, then `<name>.tasks.json` next to the transcript; changed only through `TaskStore` (named mutex `Local\Earshot.Tasks`, atomic writes). | [Task detection](../03-modules/core-task-detection.md) |
| **Tick** | One iteration of the engine's loop (every `Trigger.PollSeconds`, 2 s; every 1 s in continuous mode). | [Pipeline](../03-modules/core-pipeline.md) |
| **Track** | One audio file of a session: `me.wav` (Me) or `others.wav` (Others) (`SessionTrack`, `TrackKind`). | [Audio](../03-modules/core-audio.md) |
| **Transcribing** | Session status while its transcription runs; the engine's `TranscribingSession` while it does. | [Pipeline](../03-modules/core-pipeline.md) |
| **Transcript** | The `.md` (or `.txt`) file with YAML header and timestamped lines, marked `generator: Earshot`. | [Output](../03-modules/core-output.md) |
| **Transcript audio** | The `.mp3` (or `.wav`) saved next to a transcript (`Output.TranscriptAudio`: `Meeting`, `Me`, `Others`). | [Output](../03-modules/core-output.md) |
| **Tray** | The notification-area icon of the recorder (`TrayIcon`): badges, balloons, menu. | [CLI: background and tray](../03-modules/cli-background-and-tray.md) |
| **Vocabulary** | `Transcription.Vocabulary`: names and terms Whisper should spell exactly, sent in its prompt. | [Transcription](../03-modules/core-transcription.md) |
| **Voice print** | A speaker embedding: a vector of numbers that describes a voice, saved in `voices.json` or `*.voices.json`. | [Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md) |
| **Window** (diarization) | A stretch of `Transcription.DiarizationWindowMinutes` (10) diarized on its own, cached in `*.diarization.json`, then joined to the others by voice prints. | [Diarization](../03-modules/core-diarization.md) |
| **Window** (VAD) | The 5-minute pieces a track is scanned in for speech (`WhisperTranscriber.VadWindow`). | [Transcription](../03-modules/core-transcription.md) |
| **Worker** | The single consumer task of the transcription queue (`WorkerLoopAsync`). | [Pipeline](../03-modules/core-pipeline.md) |

## Audio

| Term | Definition | Read more |
|---|---|---|
| **Audio endpoint** | A device as Windows sees it (a microphone, a pair of speakers), with an id (`MMDevice.ID`). | [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md) |
| **Audio session** | One app's stream on an endpoint; an *active* capture session means "this process records from this microphone now". | [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md) |
| **Bit depth** | Bits per sample; Earshot writes 16-bit integers. | [Sampling and PCM](../08-concepts/sampling-and-pcm.md) |
| **Bitrate** | Bits per second of compressed audio; Earshot's MP3 is 48 kbps mono. | [MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md) |
| **Channel** (audio) | One signal in a stream (left, right...); Earshot mixes down to mono (1 channel). | [Sampling and PCM](../08-concepts/sampling-and-pcm.md) |
| **Decibel (dB)** | A logarithmic scale for loudness ratios. | [RMS and decibels](../08-concepts/rms-and-decibels.md) |
| **Default device roles** | Windows keeps a default per role: Earshot follows the *Multimedia* output (unless `Audio.FollowAppOutput` gives it the meeting app's) and, while the meeting app's microphone is unknown, the *Communications* microphone. | [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **Level** (meter) | How loud a track is right now (`MicLevel`, `SystemLevel`), shown as the two meters. | [RMS and decibels](../08-concepts/rms-and-decibels.md) |
| **Loopback capture** | Recording what an output device plays (`WasapiLoopbackCapture`): how Earshot hears the other participants. | [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **Media Foundation** | Windows' media framework; Earshot uses its MP3 encoder (`MediaFoundationEncoder`). | [MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md) |
| **Mono** | One channel; both tracks are mono. | [Sampling and PCM](../08-concepts/sampling-and-pcm.md) |
| **MP3** | A lossy compressed audio format; the meeting's audio next to its transcript (about 21 MB/hour). | [MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md) |
| **NAudio** | The .NET audio library Earshot uses for WASAPI capture, WAV files, resampling and MP3. | [Audio](../03-modules/core-audio.md) |
| **Pad to clock** | Writing silence so a track's length matches the shared clock (loopback is silent while nothing plays). | [Audio](../03-modules/core-audio.md) |
| **PCM** | Pulse-code modulation: audio as a plain list of numbers (samples). | [Sampling and PCM](../08-concepts/sampling-and-pcm.md) |
| **Resampling** | Converting audio from one sample rate to another (48 kHz → 16 kHz for Whisper; 16 → 32 kHz for MP3). | [Sampling and PCM](../08-concepts/sampling-and-pcm.md) |
| **RIFF header** | The start of a WAV file, holding its format and sizes; repaired by `WavFile.RepairHeader` after a crash. | [WAV file format](../08-concepts/wav-file-format.md) |
| **RMS** | Root mean square: a measure of a signal's energy. | [RMS and decibels](../08-concepts/rms-and-decibels.md) |
| **Sample rate** | Samples per second; Earshot's tracks are 16,000 Hz (16 kHz). | [Sampling and PCM](../08-concepts/sampling-and-pcm.md) |
| **WASAPI** | Windows Audio Session API, the low-level audio interface Earshot captures with. | [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) |
| **WAV** | The uncompressed audio file format of `me.wav` and `others.wav`. | [WAV file format](../08-concepts/wav-file-format.md) |

## Speech recognition and AI

| Term | Definition | Read more |
|---|---|---|
| **AI provider** | Anthropic, OpenAI or Google, whose API can write meeting details (`Details.Provider`) and detect tasks (`TaskDetection.Provider`) with your own key. | [Language models](../02-fundamentals/05-language-models-local-and-api.md) |
| **API key** | The secret that authorizes requests to a provider; kept in the Windows Credential Manager. | [Credential Manager](../08-concepts/credential-manager.md) |
| **Beam search** | Decoding that keeps several candidate texts; `Transcription.BeamSize` 1 = greedy (the default, faster, no worse in tests). | [Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Clustering** | Grouping voice prints so each group is one speaker. | [Clustering](../08-concepts/clustering.md) |
| **Context size** | How many tokens a language model sees at once; 24,576 for meeting details (`DetailsGenerator.ContextSize`). | [Large language models](../08-concepts/large-language-models.md) |
| **Cosine similarity** | How alike two vectors point (1 = same direction); compares voice prints. | [Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md) |
| **CUDA** | NVIDIA's GPU computing platform; an optional Whisper runtime (`earshot gpu install`). | [GPU runtimes](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Diarization** | Finding *who spoke when* in a recording, without knowing who they are. | [Speaker diarization](../02-fundamentals/04-speaker-diarization.md) |
| **Diarization threshold** | `Transcription.DiarizationThreshold` (0.5): higher = fewer speakers. | [Diarization](../03-modules/core-diarization.md) |
| **Echo** | The others' voices, from your speakers, picked up again by your microphone; removed by `EchoFilter`. | [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md) |
| **Embedding** | A vector of numbers that represents something (here, a voice) so similar things are close. | [Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md) |
| **Energy detector** | `EnergySpeechDetector`, the fallback VAD based on loudness, used when the Silero model is missing. | [Voice activity detection](../08-concepts/voice-activity-detection.md) |
| **Flash attention** | A faster way to compute attention on the GPU, same text (`Model.FlashAttention`). | [Neural network inference](../08-concepts/neural-network-inference.md) |
| **ggml** | The tensor library under whisper.cpp and llama.cpp, and its model file format (`ggml-*.bin`). | [Model quantization](../08-concepts/model-quantization.md) |
| **GGUF** | The model file format of llama.cpp (`*.gguf`). | [Model quantization](../08-concepts/model-quantization.md) |
| **Greedy decoding** | Picking the most likely next token each time (beam size 1). | [Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Hallucination** | Text Whisper "hears" in silence or noise (subtitle credits, outros); dropped by `HallucinationFilter`. | [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md) |
| **IChatClient** | The Microsoft.Extensions.AI interface Earshot uses for all three providers' SDKs. | [Meeting details](../03-modules/core-details.md) |
| **Inference** | Running a trained model on new input. | [Neural network inference](../08-concepts/neural-network-inference.md) |
| **Initial prompt** | Text given to Whisper before the audio (`Transcription.InitialPrompt`, plus the vocabulary) to steer spelling and style. | [Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **Language model (LLM)** | A model that continues text; writes the meeting details. | [Large language models](../08-concepts/large-language-models.md) |
| **llama.cpp / llama-server** | The local LLM engine and its HTTP server, run as a child process for meeting details. | [Meeting details](../03-modules/core-details.md) |
| **Log-mel spectrogram** | The picture of sound (frequency over time, on the mel scale) that Whisper actually reads. | [Spectrogram and mel](../08-concepts/spectrogram-and-mel.md) |
| **MCP** | Model Context Protocol: JSON-RPC over stdio that lets AI agents call `search_meetings`, `list_meetings`, `read_meeting`, `recording_status` (`earshot mcp`), and with task detection on `live_transcript`, `list_tasks`, `get_task`. | [JSON-RPC and MCP](../08-concepts/json-rpc-and-mcp.md) |
| **Model catalog** | The Whisper models Earshot knows (`ModelCatalog`); default `large-v3-q5_0`. | [Transcription](../03-modules/core-transcription.md) |
| **ONNX** | A portable neural-network file format; the diarization models are `.onnx`, run by sherpa-onnx. | [Neural network inference](../08-concepts/neural-network-inference.md) |
| **pyannote segmentation** | The neural model that finds where speakers change (`pyannote-segmentation-3-0.onnx`). | [Speaker diarization](../02-fundamentals/04-speaker-diarization.md) |
| **Quantization** | Storing model weights with fewer bits (`q5_0` = 5 bits) to make models smaller and faster. | [Model quantization](../08-concepts/model-quantization.md) |
| **Runtime** (Whisper) | The native library Whisper runs on: `Cuda`, `Vulkan` or `Cpu`, tried in `Model.Runtimes` order. | [GPU runtimes](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Segment** | A piece of transcript with start, end, speaker and text (`TranscriptSegment`). | [Transcription](../03-modules/core-transcription.md) |
| **sherpa-onnx** | The library that runs the diarization and voice-print models on the CPU. | [Diarization](../03-modules/core-diarization.md) |
| **Silero VAD** | A small neural voice-activity detector (`ggml-silero-v6.2.0.bin`). | [Voice activity detection](../08-concepts/voice-activity-detection.md) |
| **Speaker turn** | A stretch of audio attributed to one anonymous speaker (`SpeakerTurn`). | [Diarization](../03-modules/core-diarization.md) |
| **Token** | The unit a language model reads and writes (a word piece). | [Large language models](../08-concepts/large-language-models.md) |
| **VAD** | Voice activity detection: finding where there is speech, so silence is not sent to Whisper. | [Voice activity detection](../08-concepts/voice-activity-detection.md) |
| **Voice threshold** | `Transcription.VoiceThreshold` (0.95): how alike a voice must be to a known one to get its name. | [Diarization](../03-modules/core-diarization.md) |
| **Vulkan** | A cross-vendor GPU API; Whisper's default GPU runtime. | [GPU runtimes](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **WeSpeaker** | The speaker-embedding model (`wespeaker_en_voxceleb_resnet34.onnx`) that makes voice prints. | [Speaker diarization](../02-fundamentals/04-speaker-diarization.md) |
| **Whisper** | OpenAI's open speech-recognition model, run through whisper.cpp. | [Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md) |
| **whisper.cpp / Whisper.net** | The C/C++ implementation of Whisper, and the .NET wrapper Earshot calls. | [Transcription](../03-modules/core-transcription.md) |

## Windows and .NET

| Term | Definition | Read more |
|---|---|---|
| **async / await** | C# syntax to write code that waits (for I/O, a delay) without blocking a thread. | [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md) |
| **Atomic write** | Writing to a temporary file, then moving it over the real one, so readers never see half a file (`SafeFile.WriteAllTextAtomic`). | [Atomic file writes](../08-concepts/atomic-file-writes.md) |
| **Auto-reset event** | A named event that releases one waiter per `Set()` and resets itself; Earshot's Stop/Retry/Pause/Skip signals. | [Named kernel objects](../08-concepts/named-kernel-objects.md) |
| **CancellationToken** | A .NET object passed to work so it can be asked to stop; `CancellationTokenSource` is the side that asks. | [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md) |
| **Channel** (`System.Threading.Channels`) | A thread-safe async queue; the transcription queue. | [Producer-consumer queue](../08-concepts/producer-consumer-queue.md) |
| **Child process** | A process started by another (`llama-server.exe`, `cmd.exe` for the hook, the recorder). | [Process and thread](../08-concepts/process-and-thread.md) |
| **COM** | Windows' component model; WASAPI and the device enumerator are COM interfaces. | [COM interop](../08-concepts/com-interop.md) |
| **Console control handler** | A callback Windows calls on Ctrl+C, window close, logoff and shutdown (`SetConsoleCtrlHandler`, `ConsoleWindow.OnClose`). | [Console and terminal](../08-concepts/console-and-terminal.md) |
| **CREATE_NO_WINDOW** | Process-creation flag (`ProcessStartInfo.CreateNoWindow`) that starts a console program without a console window. | [Process and thread](../08-concepts/process-and-thread.md) |
| **Credential Manager** | Windows' store for secrets, encrypted with your logon (DPAPI); holds API keys. | [Credential Manager](../08-concepts/credential-manager.md) |
| **Environment variable** | A name=value pair a process inherits; `EARSHOT_HOME`, `EARSHOT_CONFIG`, `EARSHOT_BACKGROUND`, `EARSHOT_LOG_LEVEL`, `EARSHOT_LANG`, `EARSHOT_CLI`, `EARSHOT_REPLAY` (a test copy only). | [Environment variables](../08-concepts/environment-variables.md) |
| **Handle** | A process's reference to a kernel object; the object lives while any handle to it is open. | [Named kernel objects](../08-concepts/named-kernel-objects.md) |
| **IPC** | Inter-process communication: how separate processes exchange signals and data. | [Inter-process communication](../08-concepts/inter-process-communication.md) |
| **Job object** | A Windows group of processes with limits; "kill on job close" makes children die with Earshot (`ChildProcessJob`). | [Job objects](../08-concepts/job-objects.md) |
| **Kernel object namespace** | The prefix of a named object: `Local\` (this logon session) or `Global\` (all sessions). Earshot uses `Local\`. | [Named kernel objects](../08-concepts/named-kernel-objects.md) |
| **Lock** (`lock`, `System.Threading.Lock`) | Mutual exclusion inside one process: one thread at a time runs the protected code. | [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md) |
| **Mutex** (named) | A kernel lock that other processes can find by name; `Local\Earshot.Run` marks the recorder. | [Named kernel objects](../08-concepts/named-kernel-objects.md) |
| **OperationCanceledException** | What cancellable .NET code throws when its token is cancelled. | [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md) |
| **P/Invoke** | Calling a native Windows function from C# (`[DllImport]`). | [P/Invoke](../08-concepts/p-invoke.md) |
| **PeriodicTimer** | A .NET timer you `await` (`WaitForNextTickAsync`); drives the engine's loop. | [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md) |
| **Process** | A running program with its own memory; Earshot runs as several. | [Process and thread](../08-concepts/process-and-thread.md) |
| **Registry Run key** | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`: programs Windows starts at logon. | [Windows registry](../08-concepts/windows-registry.md) |
| **SemaphoreSlim** | A lightweight counting lock that can be awaited; one per track guards diarization. | [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md) |
| **STA** | Single-threaded apartment: the threading model UI code (WinForms, WPF, COM UI) requires. | [Message loop and STA](../08-concepts/message-loop-and-sta.md) |
| **Task** | .NET's object for an operation that will finish later. | [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md) |
| **Thread** | A path of execution inside a process. | [Process and thread](../08-concepts/process-and-thread.md) |
| **Thread pool** | .NET's shared set of worker threads that runs tasks and callbacks. | [Process and thread](../08-concepts/process-and-thread.md) |
| **TimeProvider** | .NET's abstraction of "now" and timers; tests pass a fake one to the engine. | [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md) |
| **%APPDATA% / %LOCALAPPDATA%** | The user's roaming and local application-data folders (configuration vs. models, logs, recordings). | [Environment variables](../08-concepts/environment-variables.md) |

## User interface

| Term | Definition | Read more |
|---|---|---|
| **Accent color** | The highlight color of the app; adjusted to keep text readable (WCAG AA). | [Color contrast (WCAG)](../08-concepts/color-contrast-wcag.md) |
| **Data binding** | Connecting a WPF control to a view-model property so each updates the other. | [Data binding](../08-concepts/data-binding.md) |
| **Dispatcher** | The WPF object that runs code on the UI thread (`DispatcherTimer`, `BeginInvoke`). | [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |
| **Global hotkey** | A shortcut that works in any app (`RegisterHotKey`): `Shift+Win+X` for screenshots, `Shift+Win+K` to mark a task (only while task detection is on). | [Global hotkeys](../08-concepts/global-hotkeys.md) |
| **Localization** | Showing texts in the user's language (English, Portuguese, Spanish: `Loc`). | [Localization and cultures](../08-concepts/localization-and-cultures.md) |
| **MahApps.Metro** | The WPF library that gives the app its window style and controls. | [App: shell and services](../03-modules/app-shell-and-services.md) |
| **Message loop** | The loop that receives a UI thread's window messages (`Application.Run`). | [Message loop and STA](../08-concepts/message-loop-and-sta.md) |
| **MVVM** | Model-View-ViewModel, the pattern of the app: XAML views bound to view models. | [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |
| **NotifyIcon** | The WinForms component behind the tray icon. | [CLI: background and tray](../03-modules/cli-background-and-tray.md) |
| **Spectre.Console** | The .NET library for the CLI's colors, tables, progress bars, live dashboard and command parsing. | [Console apps with Spectre](../02-fundamentals/09-console-apps-with-spectre.md) |
| **UI Automation** | Windows' accessibility API; screen readers hear each setting's name through it. | [Accessibility and UI Automation](../08-concepts/accessibility-and-ui-automation.md) |
| **WPF** | Windows Presentation Foundation, the UI framework of `earshot-app.exe`. | [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md) |

## Build, release and security

| Term | Definition | Read more |
|---|---|---|
| **Central Package Management** | All NuGet versions in `Directory.Packages.props`. | [Architecture](02-architecture.md#directorypackagesprops) |
| **Code signing** | A certificate signature on an executable that proves who published it (SignPath, not active yet). | [Code signing](../08-concepts/code-signing.md) |
| **GitHub Actions** | GitHub's CI service; runs `ci.yml`, `auto-release.yml`, `release.yml`. | [GitHub Actions](../08-concepts/github-actions.md) |
| **NSIS** | The installer builder behind `earshot-setup.exe`. | [Per-user installers](../08-concepts/per-user-installers.md) |
| **ReadyToRun** | Precompiling .NET code to native code at publish time, so commands start faster. | [IL, JIT and ahead-of-time](../08-concepts/il-jit-and-ahead-of-time.md) |
| **Self-contained** | A published app that carries the .NET runtime inside, so nothing else is installed. | [.NET publishing](../02-fundamentals/06-dotnet-publishing.md) |
| **Semantic versioning** | `MAJOR.MINOR.PATCH` versions; releases bump the patch automatically. | [Semantic versioning](../08-concepts/semantic-versioning.md) |
| **SHA-256** | A cryptographic hash; Earshot checks downloads against published or pinned SHA-256 values. | [Cryptographic hash](../08-concepts/cryptographic-hash.md) |
| **Single-file publish** | One `.exe` with all assemblies inside (`PublishSingleFile`). | [.NET publishing](../02-fundamentals/06-dotnet-publishing.md) |
| **Threat model** | The list of what could go wrong security-wise, and what protects against it. | [Threat model](../06-security-and-privacy/01-threat-model.md) |
| **Trimming** | Removing unused code from the published app (`PublishTrimmed`, `TrimMode=partial`). | [.NET publishing](../02-fundamentals/06-dotnet-publishing.md) |
| **xUnit** | The test framework of both test projects (`[Fact]`, `[Theory]`). | [Automated tests](../08-concepts/automated-tests.md) |
| **`.old` / `.new` swap** | How an update replaces the running exe: the new file arrives as `.new`, the running one is renamed `.old`, then the new one takes its name. | [Updates](../03-modules/core-updates.md) |
