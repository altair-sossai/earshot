# Earshot

**Automatic, private meeting transcription for Windows.** Earshot runs in the background, notices when
an app (Teams, Google Meet, Zoom, Slack, Discord…) starts using your microphone, records both sides of
the call and transcribes it locally with [Whisper](https://github.com/openai/whisper) (via
[whisper.cpp](https://github.com/ggml-org/whisper.cpp) / [Whisper.net](https://github.com/sandrohanea/whisper.net)).
You get one Markdown file per meeting in the folder you choose: ready to read, search or hand to an AI
assistant to turn into notes.

[Leia em português](README.pt-BR.md)

- **Nothing to remember.** Recording starts and stops by itself.
- **Both sides of the call.** Your microphone ("Me") and what the computer plays ("Others") are recorded
  as separate tracks and merged into a single, time-ordered transcript.
- **100% local.** Audio never leaves your machine. No account, no telemetry, no cloud.
- **GPU accelerated.** CUDA, Vulkan or CPU, picked automatically.
- **Silence and echo aware.** Silero voice-activity detection skips silence; speaker echo picked up by the
  microphone (no headphones) is removed.
- **Crash safe.** Audio is written to disk while recording; interrupted sessions are transcribed on the
  next start.
- **Self-updating** from GitHub Releases.

```markdown
---
app: ms-teams
start: 2026-12-02T14:00:00-03:00
end: 2026-12-02T14:42:10-03:00
duration: 00:42:10
language: en
model: large-v3-q5_0
---

# Transcript 2026-12-02 14:00 (ms-teams)

**[00:00:05] Others:** Good morning. Can we start with the payments integration?

**[00:00:11] Me:** Sure. The API needs to be ready by the end of January.
```

## Install

1. Download `earshot-win-x64.exe` from the [latest release](https://github.com/altair-sossai/earshot/releases/latest).
2. Put it in a folder of your choice, for example `%LOCALAPPDATA%\Programs\Earshot\`.
3. Run it. The first start asks a few questions (language, model, transcripts folder…), downloads the
   Whisper model and offers to start Earshot with Windows.

Requirements: Windows 10/11 x64. A GPU is optional but recommended for the large models (any GPU with
Vulkan support works; for CUDA see [Building](#building)).

## Usage

```powershell
earshot                       # same as "earshot run": watch the microphone, record and transcribe
earshot run --minimized       # what "start with Windows" uses
earshot record                # record right now (in-person meetings); Enter stops
earshot transcribe call.m4a   # transcribe an existing audio file
earshot status                # configuration, pending sessions, recent transcripts
earshot config                # interactive setup
earshot config show           # every setting
earshot config set Transcription.Language en
earshot devices               # microphones and speakers
earshot models list           # available Whisper models
earshot models download large-v3-turbo-q5_0 --use
earshot startup enable        # start minimized when you log on (disable / status)
earshot update                # check for and install a new version
```

Closing the window or pressing Ctrl+C stops safely: the current recording is finalized and transcribed
on the next start.

## How it works

1. **Detection.** Every few seconds Earshot asks Windows which processes hold an active capture session
   on any microphone (the same data the volume mixer shows). When a relevant app appears, a session starts.
   Short drops (mute, device switch) do not split the meeting; the session ends after `GraceSeconds`
   without any app using the microphone. Dictation tools are ignored by default (`Trigger.IgnoredApps`).
2. **Recording.** The microphone and a WASAPI loopback of your output device are recorded as two
   16 kHz mono WAV files on a shared clock, so they stay aligned even when the call is silent.
3. **Transcription.** Each track goes through voice-activity detection and Whisper. Segments are merged
   by time, consecutive lines of the same speaker are joined, echo and known Whisper hallucinations are
   dropped, and the transcript is written using `Output.FileNameTemplate`.
4. **Cleanup.** Audio is deleted after a successful transcription unless `Audio.KeepAudio` is true.

`Trigger.Mode = Continuous` records all the time in chunks (`ChunkMinutes`) instead; silent chunks
produce no file.

## Configuration

Settings live in `%APPDATA%\Earshot\config.json` (outside of any repository). Edit it with
`earshot config`, `earshot config set <key> <value>` or by hand; [`config.example.json`](config.example.json)
shows every key. Restart Earshot after changing it.

| Key | Default | Description |
|---|---|---|
| `Model.Name` | `large-v3-q5_0` | Whisper model (see `earshot models list`). |
| `Model.Path` | | Use a custom ggml model file instead. |
| `Model.Runtimes` | `Cuda, Vulkan, Cpu` | Native runtimes to try, in order. |
| `Model.UseVad` | `true` | Skip silence with the Silero VAD model. |
| `Transcription.Language` | `auto` | `auto` or an ISO code such as `en`, `pt`, `es`. |
| `Transcription.InitialPrompt` | | Vocabulary hint: names, products, jargon. |
| `Transcription.RemoveEcho` | `true` | Drop "Me" lines that are just the speakers' sound. |
| `Trigger.Mode` | `MicActivity` | `MicActivity` or `Continuous`. |
| `Trigger.GraceSeconds` | `20` | Microphone silence before a session ends. |
| `Trigger.MinSessionSeconds` | `60` | Shorter sessions are discarded. |
| `Trigger.IgnoredApps` | dictation tools | Apps that never start a session (substring match). |
| `Trigger.OnlyApps` | | When set, only these apps start a session. |
| `Audio.MicDevice` | Windows default | Microphone name (part of it) or id. |
| `Audio.CaptureSystemAudio` | `true` | Record the other participants. |
| `Audio.KeepAudio` | `false` | Keep WAV files after transcription. |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | Where transcripts go. |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}` | Tokens: `{date}`, `{time}`, `{app}`. |
| `Output.Format` | `Markdown` | `Markdown` or `Text`. |
| `Output.MeLabel` / `OthersLabel` | `Me` / `Others` | Speaker labels. |
| `Updates.AutoCheck` / `AutoInstall` | `true` / `true` | Self-update from GitHub Releases. |

Environment variables: `EARSHOT_CONFIG` (configuration file path) and `EARSHOT_HOME` (put all data in one
folder: portable mode).

Data folders: models, logs and in-progress recordings live in `%LOCALAPPDATA%\Earshot`.

## Privacy and consent

Earshot records conversations. **Always tell the other participants that the meeting is being recorded
and transcribed**, and follow the laws that apply to you (GDPR, LGPD, one/two-party consent rules…).

By design:

- audio and transcripts stay on your computer;
- the only network access is downloading models (Hugging Face) and checking/downloading updates
  (GitHub), which you can disable with `Updates.AutoCheck = false`;
- logs (`%LOCALAPPDATA%\Earshot\logs`) contain operational metadata only, never transcript text.

## Tips

- **Use headphones** for the cleanest result. Without them the echo filter removes most duplicated lines.
- Put names of people, clients and products in `Transcription.InitialPrompt`.
- On a machine without a GPU, use `large-v3-turbo-q5_0`: much faster with similar accuracy.
- Games and voice-chat apps also use the microphone; add them to `Trigger.IgnoredApps`
  (for example `steam, discord`) or use `Trigger.OnlyApps`.

## Building

Requires the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test
dotnet run --project src/Earshot.Cli -- status
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish   # single earshot.exe
```

Add `-p:EarshotCuda=true` to bundle the CUDA runtime (requires the
[CUDA Toolkit](https://developer.nvidia.com/cuda-downloads) on the target machine).

### Project layout

```
src/Earshot.Core    detection, audio capture, transcription, pipeline, updates (no UI)
src/Earshot.Cli     console app (Spectre.Console): commands and live dashboard
tests/Earshot.Tests unit and integration tests (synthetic audio only)
```

### Releases

Every push to `main` runs CI. When CI passes, `auto-release` tags the next patch version (`v0.1.x`) and
`release` publishes `earshot-win-x64.exe` plus its SHA-256 checksum. To bump the minor/major version, push a
tag (`git tag v0.2.0 && git push origin v0.2.0`) or run the *Release* workflow manually.

## License

[MIT](LICENSE)
