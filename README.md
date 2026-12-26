<p align="center"><img src="assets/favicon.png" alt="Earshot" width="96"></p>

# Earshot

[![CI](https://github.com/altair-sossai/earshot/actions/workflows/ci.yml/badge.svg)](https://github.com/altair-sossai/earshot/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/altair-sossai/earshot)](https://github.com/altair-sossai/earshot/releases/latest)
[![License: MIT-0](https://img.shields.io/badge/license-MIT--0-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-informational)

**Earshot writes down your online meetings for you, privately, on your own computer.**

Earshot waits quietly next to the clock. When a meeting starts in Teams, Google Meet, Zoom, Slack, Discord or
any other app, it records it by itself. A few seconds after the meeting ends, the transcript is in a folder you
choose: what was said, when, and by whom. No bot joins the call, there is no account to create, and your
meetings never leave your computer.

<p align="center"><img src="docs/images/en/app-search.jpg" alt="The Earshot app: searching what was said in past meetings" width="640"></p>

[Leia em português](README.pt-BR.md) · The [user guide](docs/manual.md) shows every page with screenshots
([português](docs/manual.pt-BR.md), [español](docs/manual.es.md)).

## What it does for you

- **You never have to press "record".** Earshot notices when a meeting app starts using the microphone, and
  stops when the call ends. Back-to-back meetings become separate transcripts.
- **Both sides of the call:** your voice (*Me*) and everyone else's (*Speaker 1*, *Speaker 2*..., or their real
  names once you teach Earshot their voices).
- **Find anything later.** Search for a word across all your meetings. Each meeting can also get a subject,
  tags, the people who took part and a short summary.
- **The audio stays next to the text**, so you can listen again to a passage that came out wrong.
- **Screenshots:** press `Shift + Win + X` during a meeting and the slide on screen goes into the transcript.
- **Ready for your AI assistant:** hand a transcript to ChatGPT, Claude, Gemini or Copilot and ask for the
  minutes, the decisions and your to-do list.
- **Private:** speech recognition runs on your computer. Nothing is uploaded, unless you choose an AI provider
  to write the meeting summaries.
- **In English, Portuguese and Spanish**, light or dark, and it updates with one click.

## Get started in 3 steps

1. Download **`earshot-setup.exe`** from the [latest release](https://github.com/altair-sossai/earshot/releases/latest).
2. Open it. If Windows says *"Windows protected your PC"*, click **More info → Run anyway** (the installer has
   no paid digital signature yet). No administrator password is needed.
3. In the welcome window, check the language of your meetings and click **Download and start**. Earshot
   downloads its speech model once (about 1 GB).

That's it: Earshot is waiting for your next meeting. You need Windows 10 or 11 (64-bit) and about 2 GB of free
space. A graphics card makes transcription faster, but is not required.

## Every day

- **Join your meetings as usual.** The icon near the clock gets a red dot while Earshot records, then an orange
  badge while it writes the transcript.
- **You can close the window.** Recording keeps going in the background. To open the window again, use the
  **Earshot** shortcut in the Start menu, or double-click the icon near the clock.
- **Your transcripts** are in the folder you chose, one folder per day, for example
  `2026-12-04\1400-ms-teams-contract-review.md`: plain text that opens in Notepad, with the meeting's audio
  next to it.
- **Right-click the icon** to pause for an hour, to stop recording a meeting you don't want to keep, or to exit.

![The Earshot app while recording a meeting](docs/images/en/app-home-recording.jpg)

## The app, page by page

| Page | What it is for |
|---|---|
| **Home** | What Earshot is doing now: two meters while it records, pause or discard, your latest meetings. |
| **Meetings** | Every meeting, newest first, with a search over what was said. |
| *Settings:* | |
| **Recording** | When to record (by itself, or always), which microphone, screenshots. |
| **Transcription** | The language of your meetings, and the vocabulary: names and terms that come out wrong. |
| **Models** | The speech model, and using the graphics card. |
| **People** | Telling the speakers apart, your name in the text, teaching Earshot someone's voice. |
| **AI summaries** | Who writes each meeting's subject, tags and summary: this computer, for free, or Claude, GPT or Gemini with your own key. |
| **Files** | Where transcripts and recordings are kept, and when old ones are deleted. |
| **Preferences** | Language, light or dark, accent color, notifications, updates. |
| **About** | The version, help and credits. |

Every option has a round **?** that explains it in plain words, and every change applies right away.

### AI summaries (optional)

On the **AI summaries** page, pick who writes the summaries:

- **This computer**: free and private. Download the suggested language model (3 GB) and you are done.
- **Anthropic (Claude)**, **OpenAI (GPT)** or **Google (Gemini)**: usually better summaries. Click **Get a
  key**, create a key on the company's site, paste it and click **Save**, then pick a model (the page shows
  about how much an hour of meeting costs). The text of each transcript is sent to that company, which charges
  your account. Your key is kept encrypted in the Windows Credential Manager, only on this computer, and Earshot
  only ever shows its last characters.

### Task detection (optional, off by default)

While a meeting is recorded, Earshot can point out the tasks people ask for ("add a *last due date* column to
the billing sheet"). Each one shows up as a card on the **Tasks** page a few seconds after it is said,
and a click opens it in the **Codex app** or the **Claude app** with the prompt already written and not sent:
you read it and send it there. Nothing runs by itself and no terminal opens. It uses the provider and key of the
AI summaries page with a fast model (Claude Haiku 5.5, about US$ 0.10 per hour of meeting), or the language model
on this computer; with a provider, the lines just transcribed are sent to it during the meeting. With it off,
Earshot works exactly as before. See the [user guide](docs/manual.md#task-detection).

## Your privacy

- **Tell the other participants** that the meeting is being recorded and transcribed, and follow your company's
  rules and the law.
- Audio and transcripts stay on your computer. Earshot only goes online to download its models and check for
  updates, and to send transcripts to an AI provider if you choose one.
- Earshot's logs never contain what was said.

To uninstall: **Windows Settings → Apps → Installed apps → Earshot → Uninstall**. Your transcripts are never
deleted.

Questions or problems? See the [user guide](docs/manual.md#troubleshooting) or open an
[issue](https://github.com/altair-sossai/earshot/issues).

---

# For technical users

Everything above can also be done from a terminal with the `earshot` command, and AI coding agents can work
with your meetings directly. This part covers the [features in detail](#features),
[installing without the installer](#installing-in-detail),
[how the app and the command line fit together](#the-app-and-the-command-line),
the [daily workflow with an AI agent](#daily-workflow), every [command](#commands),
[how it works](#how-it-works), the [AI summaries](#meeting-details), the [configuration](#configuration) and
[building from source](#building-from-source).

## Features

| | |
|---|---|
| **Hands-free** | Detects meetings by watching which apps use the microphone; starts and stops by itself, one transcript per meeting even when calls are back to back. |
| **Both sides of the call** | Your microphone (*Me*) and the computer's sound (*Others*) are recorded as separate tracks and merged in time order. |
| **Who said what** | Optional speaker diarization tells the other participants apart: *Speaker 1*, *Speaker 2*… |
| **100% local** | Whisper (whisper.cpp) and the diarization models run on your machine. No account, no telemetry, no cloud (unless you choose an AI provider for [meeting details](#meeting-details)). |
| **GPU accelerated** | Vulkan on any GPU out of the box, preferring the dedicated one; optional CUDA for NVIDIA (`earshot gpu install`), or CPU. |
| **Clean output** | Voice-activity detection skips silence; echo from speakers and common Whisper hallucinations are removed. |
| **Audio alongside, then cleaned up** | Each transcript gets the meeting's audio (`.mp3`, same name) to play back a doubtful passage; audio is kept for 30 days and then deleted automatically, transcripts are kept forever (both configurable). |
| **Crash safe** | Audio is written to disk while recording; interrupted sessions are transcribed on the next start. A meeting that cannot be transcribed keeps its audio and is flagged in the tray, ready for `earshot retry`. |
| **Updates when you ask** | The app says when there is a new version; one click (or `earshot update`) installs the newest version from GitHub Releases, SHA-256 verified. It can also update itself, only when no meeting is in progress: off by default. |
| **Lives in the tray** | Runs as an icon near the clock (red dot while recording, orange badge that fills up while transcribing); a dashboard window opens on demand, with a progress bar for each meeting waiting to be transcribed. |
| **Screenshots** | Press `Shift+Win+X` during a meeting to capture the window in front; the image lands in the transcript at that moment. |
| **Find any meeting** | Each meeting gets a subject, tags, the people and a short summary in the list and the search: written by your AI agent with its analysis, or by a language model (optional): on your computer, or Claude, GPT or Gemini with your own key. |
| **Ready for your AI agent** | A bundled skill turns transcripts into decisions, requirements, tasks and open questions inside your project, for Claude Code, Codex, Copilot, Gemini CLI, Cursor and Antigravity. |
| **A window or a terminal** | The Earshot app for everyday use (settings, search, voices, models), and the `earshot` command line for scripts and AI agents. Both drive the same recorder. |
| **Easy to install** | An installer without admin rights, or a single `earshot.exe` (about 80 MB) with .NET built in: nothing else to install. |

A transcript looks like this:

```markdown
---
app: ms-teams
start: 2026-12-02T14:00:00-03:00
end: 2026-12-02T14:42:10-03:00
duration: 00:42:10
language: en
model: large-v3-q5_0
audio: "E:\\Earshot\\recordings\\20261202-140000-ms-teams"
---

# Transcript 2026-12-02 14:00 (ms-teams)

**[00:00:05] Speaker 1:** Good morning. Can we start with the payments integration?

**[00:00:11] Me:** Sure. The API needs to be ready by the end of January.

**[00:00:19] Speaker 2:** We also need refunds and a daily settlement report.
```

## Installing in detail

1. Download **`earshot-setup.exe`** from the [latest release](https://github.com/altair-sossai/earshot/releases/latest)
   and run it. It installs Earshot for your user (no admin rights) in `%LOCALAPPDATA%\Programs\Earshot`, with
   Start menu and desktop shortcuts to the **Earshot app**, an entry in *Installed apps* and `earshot` on your
   PATH, and opens the app at the end. Prefer no installer? Download **`earshot-win-x64.exe`** (and, for the
   window, **`earshot-app-win-x64.exe`**), save them as `earshot.exe` and `earshot-app.exe` in the same folder
   and double-click either one. Releases are built from this repository by GitHub Actions: see the
   [code signing policy](#code-signing-policy).
2. Three quick steps ask for the languages (the app's and the meetings'), the AI assistant you use (Claude and
   Codex are connected to your meetings without a terminal) and what to keep, while the speech model is downloaded
   once (about 1 GB; the model is chosen for your computer, and an interrupted download continues where it
   stopped). The app shows them in a window; `earshot` asks in the terminal, with a few more questions.
3. Earshot now records in the background as an **icon near the clock**, and the window shows what it is doing.
   Close it anytime: recording keeps working. Join a meeting: the icon gets a red dot; after the call
   an orange badge fills up while it is transcribed, and then the transcript appears in your folder.

That's it. If you enabled *start with Windows*, Earshot starts in the background (just the icon) every
time you log on. Double-click the icon to open the window, or right-click it for **Open Earshot** (**Show status**
without the app), **Open last transcript**, **Open transcripts folder**,
**Don't record this meeting** (stops and deletes the meeting being recorded, after asking), **Pause recording
for 1 hour** / **Resume recording** (the icon shows a grey pause badge meanwhile, and the pause survives a
restart) and **Exit Earshot**.

> Windows SmartScreen may warn about an unknown publisher the first time (the installer and the executable are
> not code-signed). Click **More info → Run anyway**, or build it yourself from source.

To uninstall: *Settings → Apps → Installed apps → Earshot → Uninstall*. Settings, models, voices and
recordings are kept unless you tick the box to delete them (`uninstall.exe /S /DELETEDATA` does it silently);
transcripts are never deleted.

**Requirements:** Windows 10/11 x64; .NET is built into the executable. A GPU is recommended for the
large models; without one, choose `large-v3-turbo-q5_0`.

## The app and the command line

The app (`earshot-app.exe`) is a window over the recorder; the [user guide](docs/manual.md) walks through each
page. How it fits with the command line:

- **One recorder.** Recording is always done by `earshot.exe` in the background (`earshot run --background`,
  the tray icon). The app starts it when it is not running and never records by itself, so a meeting is never
  recorded twice. Closing the window does not stop recording.
- **One window at a time.** The app and the terminal dashboard (`earshot run`) share the "Earshot window" role:
  opening the app closes an open dashboard (the recorder keeps going), and opening either again brings the open
  window to the front instead of a second one.
- **Same settings, same startup.** Both edit the same `config.json` (the recorder reloads it live), and *Start
  with Windows* registers the same command (`earshot run --background`) from either one.
- **Updated together.** `earshot update` (or the app's *Check for updates*) replaces `earshot.exe` and, when it
  is installed next to it, `earshot-app.exe`, each SHA-256 verified; an open app window notices the newer recorder
  and reopens itself as the new version.
- **Language and look.** The app speaks English, Portuguese (Brazil) and Spanish, following the Windows display
  language (English for any other) unless one is picked in *Preferences*; `EARSHOT_LANG=en|pt|es` forces one.
  Light or dark and the accent color follow Windows too (and change with it) unless picked; accent colors are
  adjusted to keep text readable (WCAG AA). These choices live in `app.json` next to `config.json`. `EARSHOT_CLI` points a development build of the app at a specific `earshot.exe`.

## Daily workflow

Earshot stays out of your way during the day and hands everything over when you are ready to act on it.

1. **Once:** install Earshot (above) and the meeting skill for the coding agents you use:
   `earshot skill install` (see [From transcript to tasks](#from-transcript-to-tasks-ai-agents)).
2. **During the day:** leave Earshot running (*start with Windows*). Join meetings as usual (browser,
   Teams, Zoom...): each one is recorded and becomes its own transcript a few seconds after it ends, even
   when you go straight from one call to the next. When something worth keeping is on screen, press
   `Shift+Win+X`.
3. **After a meeting, or at the end of the day:** open the project in your coding agent and ask, in your
   own words:
   - *"Analyze today's meetings"*
   - *"What do I need to do after the 14:00 meeting?"*
   - *"Analyze E:\Earshot\2026-12-02\1400-ms-teams.md and write the minutes"*

   The agent reads the transcripts and screenshots (and goes back to the audio when a passage is
   unclear), looks at your code and returns a summary, the
   decisions, the requirements with timestamps, where each one lands in the code, the tasks in order,
   the deadlines and the questions to confirm with the client. It also leaves a readable summary of each
   meeting next to its transcript (`1400-ms-teams.summary.md`).
4. **Act on it:** ask the agent to save the report in the project (e.g. `docs/meetings/`), open issues,
   draft the follow-up e-mail with the open questions, or start on the first task.

Transcripts are grouped by day (`<TranscriptsDir>\2026-12-02\1400-ms-teams.md`), so "today's meetings" is a
single folder. No coding agent? Attach the transcript to any chat assistant; see
[Using any other assistant](#using-any-other-assistant).

## Commands

```powershell
earshot                       # start the background recorder (tray icon) and show its dashboard
earshot run --background      # only the tray icon (what "start with Windows" uses)
earshot run --foreground      # record inside this console window instead
earshot stop                  # stop the background recorder
earshot pause --minutes 30    # record no meetings for a while (also: earshot resume)
earshot skip                  # stop recording the current meeting and delete it
earshot record                # record right now, e.g. an in-person meeting (Enter stops)
earshot transcribe call.m4a   # transcribe an existing audio file (wav, mp3, m4a, ...)
earshot transcribe call.m4a --diarize --speakers 3
earshot transcribe others.wav --from 12:20 --to 13:10 --no-save   # only a stretch, printed with its timestamps
earshot status                # configuration, pending sessions, recent transcripts
earshot retry                 # transcribe again the meetings whose transcription failed (--discard deletes them)
earshot search deploy "nota fiscal" --since 7d   # what was said in past meetings (accents and case ignored)
earshot connect all           # let Claude and Codex search and read your meetings (--remove undoes it)
earshot mcp                   # the MCP server behind it, for any other tool
earshot voices add Ana --transcript 1400-ms-teams.md --speaker "Speaker 2"   # name a voice in future meetings
earshot config                # interactive setup
earshot config show           # every setting
earshot config set Transcription.Language en
earshot devices               # microphones and speakers
earshot models list           # available Whisper models
earshot models download large-v3-turbo-q5_0 --use
earshot models move E:\Earshot\models   # keep the (large) models on another drive
earshot recordings move E:\Earshot\recordings   # record on another drive (moves existing recordings too)
earshot recordings export     # save the audio of earlier meetings next to their transcripts
earshot vocabulary add Braskem "Nota do Milhão"   # names Whisper should spell exactly
earshot gpu                   # GPU and runtime in use; "earshot gpu install" adds CUDA (NVIDIA)
earshot details download      # local language model for meeting details (subject, tags, people, summary)
earshot details run --since 7d   # write the details of meetings that have none
earshot tasks replay <meeting>   # try task detection on a recorded meeting, as if it were happening now
earshot startup enable        # start minimized at logon (also: disable, status)
earshot cleanup --dry-run     # what the retention policy would delete
earshot update                # check for and install a new version
earshot skill install         # meeting skill for your AI coding agents (also: --agent all, --project .)
```

Closing the dashboard window never stops recording. `earshot stop` (or *Exit Earshot* in the tray menu)
stops safely: an ongoing recording is finalized and transcribed on the next start.

## How it works

```
 microphone ──► me.wav ─────┐
                            ├─► VAD ─► Whisper ─► echo filter ─► diarization ─► merge ─► transcript.md
 speakers ───► others.wav ──┘
```

1. **Detection.** Every few seconds Earshot asks Windows which processes hold an active capture session
   on any microphone (the same information the volume mixer shows). When a relevant app appears, a
   session starts, recording from the same microphone that app uses. Short drops (mute, device switch)
   do not split the meeting; the session ends after `GraceSeconds` without any app using the
   microphone. With `Trigger.CutAfterRelease` on (off by default), the meeting ends where the app let
   go of it: the grace period is cut off the recording, so the room (or the laptop microphone, once a
   headset is taken off) is not transcribed. When the app that started the session lets go of the
   microphone while another app holds it (you left a browser meeting and joined one in Teams), that
   meeting gets its own session after `GraceSeconds`. Dictation tools and the like are ignored (`Trigger.IgnoredApps`).
2. **Recording.** The microphone and a WASAPI loopback of the output are recorded as two
   16 kHz mono WAV files on a shared clock, so they stay aligned even while nobody talks. They are
   written straight to `Output.AudioDir` (one folder per meeting) and stay there; nothing is moved later.
   The microphone is the one the meeting app uses, read from its audio sessions, even when it is not the
   Windows default, and the output is the Windows default. With `Audio.FollowAppOutput` on (off by
   default), the output is also the one the meeting app plays on (a headset chosen only in Teams while the
   speakers stay the default). Switching devices mid-meeting is followed: when the meeting app moves to
   another microphone (from the desk microphone to the headset) the recording moves with it a few seconds
   later, and so does the output with `Audio.FollowAppOutput`. While the app's device is not known (and for
   the output, without that setting), the Windows default is recorded and followed when it changes (a
   Bluetooth headset connects). `Audio.MicDevice` / `Audio.SystemDevice` pin a device instead. If the
   computer sleeps or hibernates during a call, the meeting ends where the pause began (no hours of
   silence), and a new one starts on wake-up if the call is still going.
3. **Transcription.** Each track goes through Silero voice-activity detection and Whisper. *Me* lines
   that merely repeat what came out of the speakers are dropped (echo). A long meeting is transcribed
   while it is recorded, a couple of minutes behind (`Transcription.WhileRecording`): when it ends, only
   its last minutes are left, so the transcript is ready soon after. What was transcribed during the
   meeting is kept beside the audio (`*.chunks.json`) and reused only when it matches exactly, so the
   transcript is the same as one made after the meeting.
4. **Speakers.** With diarization on, the *Others* track is split by voice (pyannote segmentation +
   speaker embeddings + clustering) and each line gets the speaker that talked during it. The track is
   diarized in 10-minute windows (`Transcription.DiarizationWindowMinutes`), each one as soon as it is
   recorded (beside the live transcription, with a few CPU threads), and the windows' speakers are
   joined by their voice prints. When a meeting ends only its last window is left: after a 75-minute
   call the transcript was ready in under 2 minutes instead of about 12. The windows are kept beside
   the audio (`*.diarization.json`) and reused only with the same settings.
5. **Output.** Lines are ordered by time, consecutive lines of the same speaker are joined, and the
   transcript is written using `Output.FileNameTemplate`, with the meeting's audio next to it (`.mp3`).
   When the meeting app shows the meeting's name in its window (a Teams meeting window, a Google Meet or
   Teams tab), it goes into the file name and the transcript (`1400-ms-teams-sprint-review.md`,
   `title: "Sprint Review"`); chats, app pages and other browser tabs are never used.
6. **Housekeeping.** The audio is kept (the transcript's `audio:` line points to it) unless
   `Audio.KeepAudio` is off; every hour, audio older than `Retention.Days` (30) is deleted. Transcripts and
   their screenshots stay, unless `Retention.DeleteTranscripts` is on.

`Trigger.Mode = Continuous` records all the time in chunks (`ChunkMinutes`) instead; silent chunks
produce no file.

### Who is speaking?

- **You vs. everyone else** is always reliable: your microphone and the computer's sound are different
  tracks.
- **Telling the others apart** (`Transcription.Diarization = true`) labels each remote voice as
  *Speaker 1*, *Speaker 2*… (rename with `Output.SpeakerLabelTemplate`, e.g. `Participant {n}`).
  It works well with clear audio; overlapping speech and very similar voices can be mixed up. Set
  `Transcription.Speakers` when you know how many people will talk.
- **Real names** come from voices you teach Earshot. Once a person is known, meetings with diarization
  name them instead of *Speaker N* (the others keep their numbers). Teach a voice from a past meeting whose
  audio is kept, or from a recording of only that person:

  ```powershell
  earshot voices add Ana --transcript E:\Earshot\2026-12-04\1400-ms-teams.md --speaker "Speaker 2"
  earshot voices add Ana --audio ana.m4a     # 20 s or more of that person
  earshot voices                             # who is known (also: earshot voices remove Ana)
  ```

  Add a second sample from another meeting for a more reliable match. Only voice prints (numbers that
  describe a voice) are kept, in `%LOCALAPPDATA%\Earshot\voices.json`, never audio, and nothing leaves the
  computer. `Transcription.VoiceThreshold` sets how alike a voice must be (higher = fewer, safer names).
  Without known voices, an AI assistant can usually infer who is who when you tell it who attended.
- **In-person meetings** (everyone in the room, one microphone): enable
  `Transcription.DiarizeMicrophone`.

## Screenshots during a meeting

While a meeting is being recorded, press **`Shift+Win+X`** to capture the window in front of you (the
shared screen, a document, a board...). There is nothing to click: a short, quiet tick and a brief blue
outline around the window confirm it was saved. A lower tone and a red outline (plus a tray notification)
mean it was not saved, for example because no meeting is being recorded.

Each screenshot is saved right away in the transcripts folder (`Output.TranscriptsDir`), in a folder named
after the meeting's transcript, and is inserted into the transcript at the moment it was taken. A meeting with
screenshots is always kept, even if it is shorter than `Trigger.MinSessionSeconds`:

```text
2026-12-02/1400-ms-teams.md
2026-12-02/1400-ms-teams/00-12-34.png
```

```markdown
**[00:12:30] Speaker 1:** This is the reconciliation screen with today's refunds...

![Screenshot 00:12:34 - Reconciliation - Google Chrome](1400-ms-teams/00-12-34.png)

**[00:12:41] Me:** So the date filter goes up here?
```

Change the shortcut with `earshot config set Screenshots.Hotkey "Ctrl+Alt+S"` (modifiers `Ctrl`, `Alt`,
`Shift`, `Win`; keys `A`-`Z`, `0`-`9`, `F1`-`F24`, `PrintScreen`...) and restart Earshot. If the desktop
or the taskbar is in front, the whole monitor under the mouse is captured instead. For any other window or
a region, keep using your usual screenshot tool. Retention deletes the screenshots together with their
transcript. The tick plays on your speakers: if you share your screen *with computer sound*, the others may
hear it (turn it off with `Screenshots.Sound = false`).

## Going back to the audio

Speech recognition gets names, numbers and jargon wrong now and then, so each transcript gets the
meeting's audio right next to it, with the same name: `0902-ms-teams.md` and `0902-ms-teams.mp3`, both
sides mixed, about 21 MB per hour. The transcript links it at the top (`Audio: [0902-ms-teams.mp3]`), so
you can open the transcript and press play. `Output.TranscriptAudio` chooses what goes there: `Meeting`
(the default), `Me` (`0902-ms-teams.me.mp3`, your microphone) and `Others` (`0902-ms-teams.others.mp3`),
in any combination, or nothing; `Output.TranscriptAudioFormat` is `Mp3` or `Wav`. For meetings
transcribed before this existed, `earshot recordings export` saves their audio the same way.

The original recordings are kept for 30 days (`Retention.Days`), in `Output.AudioDir`. The
transcript's `audio:` line points to the meeting's folder: `me.wav` is your microphone, `others.wav`
everyone else, both on the transcript's clock (`[00:12:31]` is 12 min 31 s into either file). To check a
passage, play it, or transcribe just that stretch again, which prints it with the meeting's timestamps:

```powershell
earshot transcribe "E:\Earshot\recordings\20261202-140000-ms-teams\others.wav" --from 12:20 --to 13:10 --no-save
```

The [meeting skill](#from-transcript-to-tasks-ai-agents) does this by itself when a point that matters is
unclear. To record and keep the audio on another drive, for example next to the transcripts, run
`earshot recordings move E:\Earshot\recordings` with Earshot closed: it moves the existing recordings,
including any still waiting to be transcribed, and records there from then on. The recordings take about
230 MB per hour of meeting (two 16 kHz tracks); turn them off with `Audio.KeepAudio = false` (the audio
next to the transcript stays). Retention deletes the audio next to a transcript together with it, or
before it with `Retention.DeleteTranscriptAudio` (the transcript then loses its link to the audio).

## Accuracy and speed

**Vocabulary.** Whisper spells common words well but guesses at names: clients, systems, acronyms, people.
Give it the list and it gets them right (in testing, "C-Fim" and "Cefim" became "SEFIN", and "lote do
milhão" became "Nota do Milhão"):

```powershell
earshot vocabulary add Braskem SEFIN "Nota do Milhão" NFS-e
earshot vocabulary                 # list, and how much of Whisper's prompt it takes
earshot vocabulary remove Braskem
```

It applies from the next meeting, with no restart. Keep the list to words Whisper actually gets wrong,
spelled exactly as they should appear. Whisper reads only about 600 characters of prompt, and a long list
of unrelated words can leak into short, unclear passages. The [meeting skill](#from-transcript-to-tasks-ai-agents)
suggests new terms when it spots names that came out wrong.

**GPU.** Earshot picks the dedicated GPU even when Windows lists the integrated one first (common on
laptops); the log line `Loaded model ... on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU)` shows which
one. On NVIDIA GPUs, `earshot gpu install` adds the CUDA runtime, about twice as fast as Vulkan. It
downloads about 550 MB once into the models folder: whisper.cpp's CUDA build from NuGet, and NVIDIA's CUDA
runtime and cuBLAS from NVIDIA, under NVIDIA's license, checked against pinned SHA-256 hashes. No CUDA
Toolkit is needed, only an up-to-date NVIDIA driver. `earshot gpu` shows the GPU and runtime used last.

Measured on one 8-minute meeting (two tracks) with `large-v3-q5_0`:

| Setup | Time |
|---|---|
| Integrated GPU (Intel UHD, Vulkan) | ~9 min |
| RTX 3070 Laptop, Vulkan | 71 s |
| RTX 3070 Laptop, CUDA | 37 s |

**What did not help.** Beam search (`Transcription.BeamSize = 5`) was about 40% slower with no better text,
and now and then it dropped a phrase, so the default is `1` (greedy). The unquantized `large-v3` (3.1 GB)
wrote almost the same text as `large-v3-q5_0`, more slowly. Both remain available for your own tests:
`earshot transcribe <file> --model large-v3 --from 10:00 --to 12:00 --no-save`.

## Meeting details

To find a meeting weeks later without opening it, each one can have a **subject**, a few **tags** (projects,
clients, systems), the **people** who took part and a **short summary**. The app's Meetings page shows them on
every meeting (a click on a tag looks for the others with it), and the search, `earshot search` and the MCP
server look into them too. They come from your AI agent and, if you want, from a language model that writes
them after each meeting, all configurable on the app's **AI summaries** page (or under `Details` in the
configuration):

- **Your AI agent.** When an agent analyzes a meeting with the [bundled skill](#from-transcript-to-tasks-ai-agents),
  it writes them at the top of the meeting's summary (`1400-ms-teams.summary.md`) as YAML front matter. These
  are the best ones and win over the local ones (`Details.FromSummary`).
- **A language model on your computer** (optional, `Details.Generate`). After each transcript, a small model
  writes `1400-ms-teams.details.json` next to it: a few seconds with a graphics card (about 5 s per meeting with
  the default model on an RTX 3070 laptop), a few minutes on the processor only. Nothing leaves the computer. It
  runs on [llama.cpp](https://github.com/ggml-org/llama.cpp) (about 40 MB), started only for the job, listening
  only on `127.0.0.1` with a one-time key, offline, and stopped right after. The model and llama.cpp are
  downloaded once, pinned to a version and checked against their SHA-256:

  | Model | Size | |
  |---|---|---|
  | `qwen3.5-4b` (default) | 3.0 GB | [Qwen 3.5 4B](https://huggingface.co/Qwen/Qwen3.5-4B) (Apache 2.0). Good details in seconds; also works without a graphics card. |
  | `gemma-4-e4b` | 4.6 GB | [Gemma 4 E4B](https://huggingface.co/google/gemma-4-E4B-it) (Apache 2.0). Similar quality, a bit bigger. |
  | `qwen3.5-9b` | 5.7 GB | [Qwen 3.5 9B](https://huggingface.co/Qwen/Qwen3.5-9B) (Apache 2.0). Finer summaries, about three times slower; needs 8 GB of graphics memory. |

  ```powershell
  earshot details download                    # llama.cpp and the configured model (or: earshot details download qwen3.5-9b)
  earshot config set Details.Generate true    # every new meeting from now on
  earshot details run                         # meetings that have no details yet (--since 7d, --force, --cpu)
  ```

  A small model is good at subjects and tags, less so at who said what: speaker labels are anonymous, so its
  summary sometimes credits the wrong person. Names in the vocabulary help it spell, and Earshot keeps only the
  people whose names are actually said in the meeting.
- **Or an AI provider's API** (optional, `Details.Provider`): Anthropic (Claude), OpenAI (GPT) or Google
  (Gemini), with your own API key, instead of the model on your computer. The details are usually better,
  in a few seconds and without a graphics card, but **each meeting's transcript is sent to the provider**
  (the text only, with the vocabulary; no audio, screenshots or settings) and the provider charges your
  account. On the **AI summaries** page, pick the provider, click *Get a key*, paste the key and *Save* (Earshot
  tests it right away), then pick a model; the page shows what an hour of meeting costs with each one
  (December 2026 prices):

  | Provider | Models in the list (first: most capable) | About per hour of meeting |
  |---|---|---|
  | Anthropic (Claude) | `claude-opus-5-5` (default), `claude-sonnet-5-5`, `claude-haiku-5-5` | US$ 0.10 / 0.05 / 0.003 |
  | OpenAI (GPT) | `gpt-6.2-astra` (default), `gpt-6.2-sol`, `gpt-6.1-terra`, `gpt-6-luna` | US$ 0.20 / 0.05 / 0.03 / 0.003 |
  | Google (Gemini) | `gemini-4-carbon`, `gemini-4-hydrogen`, `gemini-3.8-flash` (default), `gemini-3.5-flash-lite` | US$ 0.10 / 0.04 / 0.04 / 0.01 |

  *Another model* takes any model ID, and *Load my models* lists every other text model your key can use. How
  the key is kept:

  - It is stored in the **Windows Credential Manager** (what Windows recommends for desktop apps): encrypted
    by Windows with your sign-in, on this computer only, as `Earshot/anthropic` (or `openai`, `google`).
    Never in Earshot's files, logs, status or MCP server, and never shown again in full (only `…x9F2`).
    Replace or remove it on the AI summaries page, with `earshot details key <provider> --remove`, or in
    Control Panel → Credential Manager.
  - It is typed only in the app (a password box), never on the command line, so it stays out of shell history.
  - It is sent only to the provider's own address (`api.anthropic.com`, `api.openai.com`,
    `generativelanguage.googleapis.com`), over HTTPS. Earshot refuses any other host, even if an environment
    variable such as `ANTHROPIC_BASE_URL` points elsewhere, and removes key-like text from error messages.
  - Like any secret a desktop program keeps, it is safe from other people and other computers, not from a
    malicious program already running as you. Set a **spending limit** on the provider's site.

  If the provider fails (no credit, key refused, offline), the meeting gets no details and a warning in the
  log; Earshot does not fall back to the model on your computer. With Claude Opus and Sonnet, a request a
  safety filter declines is answered by another Claude model in the same call (Anthropic's server-side
  fallback) instead of failing.

  ```powershell
  earshot details models                                   # local models, providers, prices, which keys are saved
  earshot details key --test                               # check the saved keys (a one-word request, no meeting)
  earshot details run --provider anthropic --model claude-haiku-5-5   # older meetings, this time with a given model
  ```

## From transcript to tasks (AI agents)

Earshot ships the [`analyze-meeting`](skills/analyze-meeting/SKILL.md) skill in the open
[Agent Skills](https://agentskills.io) format (`SKILL.md`), which most coding agents understand. Inside your
project it reads one transcript, or a whole day of them, and returns: summary, participants, decisions,
requirements (with timestamps), where each requirement lands in the code (exists / partial / missing),
suggested tasks, deadlines and the open questions to confirm with the client. It checks doubtful passages
against the audio, looks at the screenshots,
copes with speech-recognition mistakes and answers in your language. It also saves a plain-language summary
of each meeting next to its transcript (`1400-ms-teams.md` gets `1400-ms-teams.summary.md`), to read later
or pass on to someone who was not there.

```powershell
earshot skill install                        # for the agents found on this computer
earshot skill install --agent codex,claude   # specific agents, or --agent all
earshot skill install --project .            # versioned with one project
earshot skill remove                         # out of your profile (a file you changed stays)
```

| Agent | For every project | With `--project` |
|---|---|---|
| Claude Code | `~/.claude/skills` | `.claude/skills` |
| OpenAI Codex, GitHub Copilot (CLI and VS Code), Gemini CLI, Cursor | `~/.agents/skills` | `.agents/skills` |
| Google Antigravity | `~/.gemini/config/skills` | `.agents/skills` |

Without `--agent`, Earshot installs for the agents it finds in your profile (`.claude`, `.codex`,
`.copilot`, `.gemini`, `.cursor`...). Run the command again after updating Earshot to get the latest
version of the skill. Then ask in plain language, as in the [daily workflow](#daily-workflow), or invoke
it by name (e.g. `/analyze-meeting <file>` in Claude Code).

### Letting agents search your meetings (MCP)

`earshot mcp` is a [Model Context Protocol](https://modelcontextprotocol.io) server: an agent that has it can
answer "what did we decide about the invoice last week?" or "when did the client mention the deadline?" on its
own, by searching and reading your meetings. It only reads the transcripts folder (and their summaries), runs
on your computer and sends nothing anywhere; the agent sees what it asks for.

The app connects Claude and Codex with one click (in the setup, or on the AI summaries page); in a terminal:

```powershell
earshot connect claude            # or codex, or all; --remove undoes it
```

It adds Earshot to the agent's own settings (`claude_desktop_config.json` and Claude Code's user scope;
`~/.codex/config.toml`), keeps a copy of each file it changes (`.earshot-backup`) and installs the skill above.
Restart the agent if it was open. Uninstalling Earshot disconnects them and removes the skill, unless you changed it. Cursor, VS Code and others take the same
entry in their MCP JSON configuration (`earshot mcp` in a terminal prints it with your path):
`"earshot": { "command": "C:\\Users\\you\\AppData\\Local\\Programs\\Earshot\\earshot.exe", "args": ["mcp"] }`.

| Tool | What it does |
|---|---|
| `search_meetings` | Meetings that mention every term of a query (`"quoted phrases"` stay whole), newest first, with the best matching lines and their time. Filters: `since`, `until` (`2026-12-01`, `today`, `7d`, `3m`), `app` (app or meeting title). |
| `list_meetings` | Meetings in a period: start, app, title, duration, language, transcript and summary paths, and their [details](#meeting-details) (`subject`, `tags`, `people`, `about`). |
| `read_meeting` | A whole transcript, plus its summary when there is one. |
| `recording_status` | Whether Earshot is recording (which app, for how long), paused or transcribing. |
| `live_transcript` | With task detection on: what has been said so far in the meeting being recorded (`minutes` for only the last ones). |
| `list_tasks` | With task detection on: the tasks found in the meeting being recorded (`meeting: current`) or in recent ones. |
| `get_task` | With task detection on: one task by its `id` (the prompt sent to Codex or Claude names it), with the meeting lines around it. |

The same search works in the terminal: `earshot search deploy "nota fiscal" --since 7d --app teams`.

### Using any other assistant

Any chat assistant (ChatGPT, Claude, Gemini, Copilot...) can do the same with the transcript attached.
Attach the `.md` file (and the images in the folder with the same name) and ask something like:

> This is the transcript of a meeting about *&lt;project&gt;*, recorded and transcribed automatically, so
> expect speech-recognition mistakes. "Me" is me; "Others" and "Speaker N" are the other participants.
> Give me a short summary, the decisions, the requirements with their timestamps, the tasks I need to do,
> the deadlines, and the questions I should confirm with the client.

For the complete instructions, `earshot skill install --print` prints the skill: paste it as the
assistant's instructions (custom instructions, a project, a Gem...).

## Configuration

Settings live in `%APPDATA%\Earshot\config.json`. Edit them with `earshot config`,
`earshot config set <key> <value>` or by hand ([`config.example.json`](config.example.json) lists every
key). A running Earshot picks up a saved change within a few seconds and applies it from the next meeting or
transcription. A change to `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`,
`Screenshots` or `Updates` waits for a restart (`earshot config set` and the log say so). A file that does
not parse or validate is ignored, and the running settings stay as they were.

| Key | Default | Description |
|---|---|---|
| `Model.Name` | `large-v3-q5_0` | Whisper model (`earshot models list`). |
| `Model.Path` | | Use a custom ggml model file instead. |
| `Model.Directory` | `%LOCALAPPDATA%\Earshot\models` | Where models are stored (~1 GB). Change it with `earshot models move <folder>`, which also moves the files. |
| `Model.Runtimes` | `Cuda, Vulkan, Cpu` | Native runtimes to try, in order (`Cuda` needs `earshot gpu install`). |
| `Model.GpuDevice` | `-1` | GPU index; `-1` = automatic, preferring a dedicated GPU over an integrated one. |
| `Model.FlashAttention` | `true` | Faster GPU attention, same text. |
| `Model.UseVad` | `true` | Skip silence with the Silero VAD model. |
| `Transcription.Enabled` | `true` | `false` = record only: no Whisper and no model needed. The `Output.TranscriptAudio` files are saved in the session folder (`meeting.me.mp3`...) for another tool or machine to transcribe; with `Audio.KeepAudio = false` the WAVs are then deleted. |
| `Transcription.Language` | `auto` | `auto` or an ISO code such as `en`, `pt`, `es`. A fixed language is more accurate. With `auto`, the transcript's `language:` line gives the language detected. |
| `Transcription.InitialPrompt` | | Free-text hint for Whisper (context, style). |
| `Transcription.Vocabulary` | `[]` | Names and terms to spell exactly; manage with `earshot vocabulary`. |
| `Transcription.BeamSize` | `1` | Beam-search width; `1` = greedy (see [Accuracy and speed](#accuracy-and-speed)). |
| `Transcription.RemoveEcho` | `true` | Drop *Me* lines that are just the speakers' sound. |
| `Transcription.WhileRecording` | `true` | Transcribe long meetings while they are recorded, so the transcript is ready soon after the end. Turn it off if a PC without a GPU struggles during calls. |
| `Transcription.WhileRecordingOnBattery` | `true` | Also transcribe while recording when the laptop runs on its battery. Off: nothing is transcribed during the meeting on battery; once plugged in, the next pass catches up (or the meeting is transcribed after it ends, as usual). Task detection keeps its own pace. |
| `Transcription.Diarization` | `false` | Tell the other participants apart. |
| `Transcription.DiarizeMicrophone` | `false` | Also tell apart people sharing your microphone (in-person). |
| `Transcription.Speakers` | `0` | Expected number of other speakers (`0` = automatic). |
| `Transcription.DiarizationThreshold` | `0.5` | Automatic detection: higher = fewer speakers (within each window and when joining them). |
| `Transcription.DiarizationWindowMinutes` | `10` | Speakers are told apart in windows this long, while the meeting is recorded, so only the last one is left at the end. `0` = the whole track at once, after the meeting (slower; try it if voices get mixed up). |
| `Transcription.VoiceThreshold` | `0.95` | How alike (0-1) a voice must be to one taught with `earshot voices add` to get that name. Lower it (e.g. `0.9`) if known people stay *Speaker N*; raise it if someone gets a wrong name. |
| `Trigger.Mode` | `MicActivity` | `MicActivity` or `Continuous`. |
| `Trigger.StartSeconds` | `0` | Start a session only after an app has held the microphone this long, so mic tests and short voice messages don't start one. The first seconds are not recorded. |
| `Trigger.GraceSeconds` | `20` | Microphone silence before a session ends. |
| `Trigger.CutAfterRelease` | `false` | End the meeting where the app let go of the microphone: the `GraceSeconds` after it (when 10 or more) are cut off the recording. Leave it off if your meeting app releases the microphone on mute: what the others said meanwhile would be lost if you do not come back. |
| `Trigger.MinSessionSeconds` | `60` | Shorter sessions are discarded. |
| `Trigger.IgnoredApps` | dictation tools | Apps that never start a session. Each entry must start a word of the app name or path: `steam` matches `Steam\steamapps\...` and `steamwebhelper.exe` but not `MSTeams`. |
| `Trigger.OnlyApps` | | When set, only these apps start a session. |
| `Audio.MicDevice` | meeting app's | Pin a microphone (name or id). |
| `Audio.CaptureSystemAudio` | `true` | Record the other participants. |
| `Audio.SystemDevice` | Windows default | Pin the output whose sound is recorded as the other participants (name or id). |
| `Audio.FollowAppOutput` | `false` | Record the other participants from the output the meeting app plays on (a headset picked only in Teams) and follow it mid-call, instead of the Windows default output. Turn it on if the other participants come out silent. |
| `Audio.KeepAudio` | `true` | Keep the original recordings (`me.wav`, `others.wav`) after transcription (until `Retention.Days`), linked from the transcript. |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | Where transcripts go. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | Where the audio is recorded and kept. Change it with `earshot recordings move <folder>`, which also moves the existing recordings. |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | Tokens: `{date}`, `{time}`, `{app}`, `{title}` (the meeting's name, see below; left out with its dash when unknown). |
| `Output.Format` | `Markdown` | `Markdown` or `Text`. |
| `Output.MeLabel` / `OthersLabel` | `Me` / `Others` | Track labels. |
| `Output.SpeakerLabelTemplate` | `Speaker {n}` | Label of diarized speakers. |
| `Output.AppNames` | | Names of your own for apps, shown instead of the ones Earshot knows (also on the app's Apps page): `earshot config set Output.AppNames "ms-teams=Work calls, chrome=Browser"`. Files, search and the MCP server keep the short name. |
| `Output.Notifications` | `true` | Windows notifications from the tray icon (recording started, transcript ready). |
| `Output.TranscriptAudio` | `["Meeting"]` | Audio saved next to each transcript, same name: `Meeting` (both sides mixed, `.mp3`), `Me` (`.me.mp3`), `Others` (`.others.mp3`); `[]` = none. |
| `Output.TranscriptAudioFormat` | `Mp3` | `Mp3` (about 21 MB/hour) or `Wav` (about 115 MB/hour). |
| `Output.OnSessionComplete` | | Command run when a meeting is finished; see [Handing a meeting to another tool](#handing-a-meeting-to-another-tool). |
| `Retention.Days` | `30` | Delete what the next three say when it is older than this (`0` = keep forever). |
| `Retention.DeleteTranscripts` | `true`; a new installation writes `false` | Delete old transcripts, with their screenshots, summaries and audio. |
| `Retention.DeleteAudio` | `true` | Delete old original recordings (`Output.AudioDir`). |
| `Retention.DeleteTranscriptAudio` | `false`; a new installation writes `true` | Delete the audio next to old transcripts even when the transcripts are kept. |
| `Screenshots.Enabled` | `true` | Capture the foreground window with the shortcut during a meeting. |
| `Screenshots.Hotkey` | `Shift+Win+X` | Global shortcut, e.g. `Ctrl+Alt+S`. |
| `Screenshots.Sound` / `Flash` | `true` / `true` | Quiet sound / brief outline confirming each screenshot. |
| `Updates.AutoCheck` / `AutoInstall` | `true` / `false` | Look for new versions on GitHub Releases / install them without asking. |
| `Details.ShowInList` | `true` | Show each meeting's [details](#meeting-details) in the app's list. |
| `Details.FromSummary` | `true` | Use the details an AI agent writes at the top of a meeting's summary (they win over the local ones). |
| `Details.Generate` | `false` | Write the details after each meeting (with `Details.Provider`). |
| `Details.Provider` | `local` | Who writes them: `local` (the language model on this computer), `anthropic`, `openai` or `google` (their API, with a key saved in the app). |
| `Details.Model` | `qwen3.5-4b` | Local language model (`earshot details models`). |
| `Details.UseGpu` | `true` | Run the local language model on the graphics card. |
| `Details.AnthropicModel` / `OpenAIModel` / `GoogleModel` | `claude-opus-5-5` / `gpt-6.2-astra` / `gemini-3.8-flash` | Each provider's model (any model ID it offers). |
| `TaskDetection.Enabled` | `false` | Detect tasks during meetings (needs transcription). Off: nothing of it runs. |
| `TaskDetection.Provider` | `summaries` | Who reads the meeting: `summaries` (the `Details.Provider` and its key), `local`, `anthropic`, `openai` or `google`. |
| `TaskDetection.AnthropicModel` / `OpenAIModel` / `GoogleModel` | `claude-haiku-5-5` / `gpt-6-luna` / `gemini-3.5-flash-lite` | A fast model per provider: it is asked every few seconds. |
| `TaskDetection.Sensitivity` | `normal` | `strict` (only clear requests), `normal` or `broad` (suggestions someone agreed to as well). |
| `TaskDetection.Notify` | `each` | Tray notifications: `each` task, `quiet` (one when the meeting ends) or `off`. |
| `TaskDetection.ShowCodex` / `ShowClaude` | `true` / `true` | Show the "Codex" / "Claude" button on each task. |
| `TaskDetection.Tools` | empty | Buttons of your own: `{ "Name": "ChatGPT", "Link": "https://chatgpt.com/?q={prompt}" }` (`{prompt}`, `{folder}`, `{title}`; links only, never a file or a program). |
| `TaskDetection.Target` / `ClaudeApp` | `codex` / `code` | The main (first, highlighted) button: `codex`, `claude` or a tool's `Name`; Claude's Code tab (in the folder) or a `chat`. |
| `TaskDetection.DefaultFolder` / `Projects` | empty | Where the agent works; projects with a name, folder and keywords. |
| `TaskDetection.PromptTemplate` | empty (the default, in the meetings' language) | The prompt: `{title}`, `{description}`, `{quote}`, `{requestedBy}`, `{meeting}`, `{time}`, `{questions}`, `{folder}`, `{id}`. |
| `TaskDetection.Hotkey` | `Shift+Win+K` | "There is a task here" during a meeting (empty: none). Must differ from `Screenshots.Hotkey`. |
| `TaskDetection.KeepDays` | `30` | Delete a meeting's task list (`<name>.tasks.json`) after this many days, even if the transcript is kept; `0` = as long as the transcript. |
| `TaskDetection.IntervalSeconds` / `FastMargin` / `ContextMinutes` | `15` / `true` / `2` | How often the meeting is transcribed and read while detection is on, right after each pause, with how many minutes of context. |

Retention only deletes transcript files written by Earshot (it checks a marker inside the file), along with
their screenshots, audio, `.summary.md`, `.details.json` and `.tasks.json`, never
other files you keep in the same folder, and never recordings that were not transcribed yet, including the
ones whose transcription failed: those wait for `earshot retry` (or `earshot retry --discard`).

### Handing a meeting to another tool

`Output.OnSessionComplete` is a command Earshot runs, hidden and through `cmd.exe`, after each meeting is
finished: its transcript is written, or its audio is saved when `Transcription.Enabled` is `false`. Use it to
copy the meeting to a NAS or another computer, add it to a notes app or start another tool. The details come
as environment variables, so paths never need quoting:

| Variable | Value |
|---|---|
| `EARSHOT_SESSION_ID` | The recording's id. |
| `EARSHOT_SESSION_DIR` | The recording's folder in `Output.AudioDir` (already deleted when the meeting was transcribed with `Audio.KeepAudio = false`). |
| `EARSHOT_TRANSCRIPT` | The transcript's path; not set when there is none. |
| `EARSHOT_APP` | The app that used the microphone. |
| `EARSHOT_STARTED_AT` / `EARSHOT_ENDED_AT` | When the meeting started and ended (ISO 8601). |
| `EARSHOT_DURATION_SECONDS` | How long the meeting lasted, in whole seconds. |
| `EARSHOT_TITLE` | The meeting's name, when the meeting app showed it (see [How it works](#how-it-works)); not set otherwise. Whoever creates the meeting chooses it, so the characters `cmd.exe` acts on (quotes, `&`, `<`, `>`, `^`, `%`, `!`, parentheses and the pipe) become spaces. Read it inside your script (`$env:EARSHOT_TITLE`) and treat it as text, never as code. |
| `EARSHOT_AUDIO` / `EARSHOT_AUDIO_ME` / `EARSHOT_AUDIO_OTHERS` | The audio saved for the meeting (`Output.TranscriptAudio`): next to the transcript, or in the session folder when `Transcription.Enabled` is `false`. Each is set only when that file was saved. |

```powershell
earshot config set Output.OnSessionComplete "powershell -NoProfile -File C:\Tools\copy-meeting.ps1"
```

Earshot does not wait for the command to finish before the next meeting, and a failing command is only
logged (exit code, never its output). The command is yours and runs on your computer: Earshot itself still
sends nothing anywhere.

Environment variables: `EARSHOT_CONFIG` (configuration file path) and `EARSHOT_HOME` (keep all data in
one folder: portable mode). Logs and in-progress recordings live in `%LOCALAPPDATA%\Earshot`; models too,
unless `Model.Directory` points elsewhere.

Only one Earshot can watch and record at a time: a second `earshot` (or `earshot record`) started while
one is running just reports that it is already running. A copy started with its own `EARSHOT_HOME` is
separate (its own lock, `earshot stop` and dashboard), so a portable or test copy can run beside the
installed one.

## Code signing policy

*Status: release files are not signed yet, and Windows SmartScreen may warn about them. The SignPath Foundation, which
signs open-source projects for free, asks for more public visibility than Earshot has today; the application will be
sent again when the project has grown. The policy below applies from the first signed release.*

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- **What is signed:** the files of each [release](https://github.com/altair-sossai/earshot/releases):
  `earshot-win-x64.exe`, `earshot-app-win-x64.exe` and `earshot-setup.exe`. They are built from this
  repository by GitHub Actions ([release workflow](.github/workflows/release.yml)), never on a personal machine.
  Third-party components keep their own signatures (or none); models and the optional NVIDIA GPU runtime are
  downloaded later, at the user's request, and are not part of the signed files.
- **Build provenance:** from the release after `v0.1.46` on, GitHub records which workflow and commit built each
  executable (an [artifact attestation](https://docs.github.com/en/actions/concepts/security/artifact-attestations)),
  signed or not. To check a file you downloaded, with the [GitHub CLI](https://cli.github.com):

  ```powershell
  gh attestation verify earshot-setup.exe --repo altair-sossai/earshot --signer-workflow altair-sossai/earshot/.github/workflows/release.yml
  ```
- **Team roles:**
  - Committers and reviewers: [Altair Sossai](https://github.com/altair-sossai)
  - Approvers: [Altair Sossai](https://github.com/altair-sossai)

  Changes from anyone else (pull requests) are reviewed by a committer before they are merged, and every
  release is approved for signing by an approver.
- **Privacy:** this program will not transfer any information to other networked systems unless specifically
  requested by the user or the person installing or operating it. What it downloads, and from where, is listed
  under [Privacy and consent](#privacy-and-consent).

## Privacy and consent

Earshot records conversations. **Tell the other participants that the meeting is being recorded and
transcribed**, and follow the laws that apply to you (GDPR, LGPD, one/two-party consent rules…).

- Audio and transcripts stay on your computer.
- Earshot sends no information about you or your meetings anywhere: no telemetry, no account. Its only
  network access is downloading what it needs (and, only if you choose one, an AI provider for meeting
  details or task detection, below):
  - models, when you choose or download one (Hugging Face, GitHub);
  - updates: the check of GitHub Releases, which you can turn off with `Updates.AutoCheck = false` (or in the
    app's *Preferences*);
  - the optional NVIDIA GPU runtime, only when you run `earshot gpu install` (whisper.cpp's CUDA build from
    NuGet, NVIDIA's CUDA runtime from developer.download.nvidia.com);
  - the optional language model for [meeting details](#meeting-details), only when you download it (the model
    from Hugging Face, llama.cpp from GitHub). It runs offline and sends nothing.
- If you choose an AI provider for [meeting details](#meeting-details) (`Details.Provider`), each meeting's
  transcript text and your vocabulary are sent to that provider's API (Anthropic, OpenAI or Google) with
  your key, and the provider's own terms apply to them. Nothing is sent until you choose a provider and
  save its key.
- With [task detection](docs/manual.md#task-detection) on (`TaskDetection.Enabled`, off by default) and a provider
  (`TaskDetection.Provider`), the lines just transcribed are sent to that provider every few seconds **while the
  meeting is being recorded**, with your key. With `local`, the meeting is read on your computer and nothing is
  sent. A task is opened in Codex, Claude or a tool of yours only when you click it, with the prompt written and
  not sent: you read it and send it yourself.
- `Output.OnSessionComplete` runs a command you choose when a meeting ends. Whatever that command does
  with the meeting (copying it elsewhere, for example) is up to you.
- Logs (`%LOCALAPPDATA%\Earshot\logs`) contain operational metadata only, never what was said.
- Handing a transcript to an AI agent or chat assistant that runs in the cloud sends it off your computer.
  That is your decision, one transcript at a time: check what your company and your client allow.

## Troubleshooting

| Problem | What to do |
|---|---|
| "Transcription failed" notification | The meeting's audio is kept. Fix the cause shown in `earshot status` (often the GPU or disk space), then right-click the tray icon → *Retry failed transcriptions*, or run `earshot retry`. |
| A game or voice chat starts recordings | Turn it off on the app's Apps page, or add it to `Trigger.IgnoredApps` (e.g. `steam` covers every Steam game), or list your meeting apps in `Trigger.OnlyApps`. |
| Every line appears twice (*Me* and *Others*) | You are using speakers: keep `Transcription.RemoveEcho = true` or use headphones. |
| Wrong words for names and jargon | `earshot vocabulary add <terms>`; set `Transcription.Language` instead of `auto`. |
| Transcription is slow | Run `earshot gpu` to see the GPU used; on NVIDIA, `earshot gpu install`; without a GPU, use `large-v3-turbo-q5_0`. Set `EARSHOT_LOG_LEVEL=Debug` to log why a runtime was skipped. |
| Nothing is recorded | Run `earshot devices`; make sure the meeting app is not in `IgnoredApps`; check `%LOCALAPPDATA%\Earshot\logs`. |
| Too many / too few speakers | Set `Transcription.Speakers`, or tune `Transcription.DiarizationThreshold` (higher = fewer). If two people get the same label, try `Transcription.DiarizationWindowMinutes = 0` (the whole track at once, slower). |

## Building from source

Requires the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/altair-sossai/earshot.git
cd earshot
dotnet test
dotnet run --project src/Earshot.Cli -- status
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish   # single earshot.exe
dotnet publish src/Earshot.App -c Release -r win-x64 --self-contained -o publish-app   # earshot-app.exe
```

The published `earshot.exe` is self-contained (.NET included, nothing to install), a single compressed
file, bundles only the win-x64 native libraries and is trimmed: unused parts of .NET are removed
(`TrimMode=partial`; Earshot and its libraries are kept whole). It is also compiled ahead of time (ReadyToRun,
except the AI providers' SDKs), so a command starts in about 0.1 s instead of 0.4 s: about 80 MB in all. Add
`-p:EarshotTrim=false` for an untrimmed build, `-p:EarshotReadyToRun=false` to leave out the ahead-of-time code, and `-p:EarshotCuda=true` to bundle the CUDA runtime (requires the [CUDA Toolkit](https://developer.nvidia.com/cuda-downloads) on the target machine; usually unnecessary, since `earshot gpu install` downloads it).

The app is a single self-contained `earshot-app.exe` too (not trimmed: WPF does not support it); put it next to
`earshot.exe`, which it drives.

The installer is built with [NSIS](https://nsis.sourceforge.io) from the published executables:
`./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version 0.1.0 -Out publish/earshot-setup.exe` (add `-Test` to
also install, check and uninstall it, which touches your user's Start menu and PATH; CI always does).

```
src/Earshot.Core     detection, audio, transcription, diarization, pipeline, retention, updates (no UI)
src/Earshot.Cli      console app (Spectre.Console): commands, live dashboard and the background recorder
src/Earshot.App      Windows app (WPF, MahApps.Metro): a window over the same recorder
tests/Earshot.Tests  unit and integration tests (synthetic audio only)
tests/Earshot.App.Tests  app tests (texts in the three languages, themes and contrast, help on every option, settings, one window at a time, every page loads)
installer            NSIS installer (per user) and its build script
docs                 user guide (English, Portuguese and Spanish) and its screenshots
```

**Releases:** every push to `main` runs CI; when it passes, the next patch version is tagged and
`earshot-setup.exe`, `earshot-win-x64.exe` and `earshot-app-win-x64.exe` (plus their SHA-256) are published
automatically. `earshot update` uses `earshot-win-x64.exe`, and `earshot-app-win-x64.exe` when the app is installed. For a minor/major version push a
tag (`git tag v0.2.0 && git push origin v0.2.0`) or run the *Release* workflow manually.

Contributions are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md) and the [code of conduct](CODE_OF_CONDUCT.md). Security issues: [SECURITY.md](SECURITY.md).

## Credits

- [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and [Whisper.net](https://github.com/sandrohanea/whisper.net) (MIT); OpenAI Whisper models (MIT).
- [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0); [pyannote segmentation 3.0](https://huggingface.co/pyannote/segmentation-3.0) (MIT);
  [WeSpeaker](https://github.com/wenet-e2e/wespeaker) ResNet34 VoxCeleb speaker model (CC BY 4.0).
- [llama.cpp](https://github.com/ggml-org/llama.cpp) (MIT); Qwen 3.5 and Gemma 4 language models (Apache 2.0).
- The AI providers' official SDKs: [Anthropic](https://github.com/anthropics/anthropic-sdk-csharp) (Apache 2.0),
  [OpenAI](https://github.com/openai/openai-dotnet) (MIT), [Google Gen AI](https://github.com/googleapis/dotnet-genai)
  (Apache 2.0), behind [Microsoft.Extensions.AI](https://github.com/dotnet/extensions) (MIT).
- Silero VAD (MIT), [NAudio](https://github.com/naudio/NAudio) (MIT), [Spectre.Console](https://spectreconsole.net) (MIT).
- [MahApps.Metro](https://github.com/MahApps/MahApps.Metro) and its IconPacks (MIT), [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT).
- The app's layout was inspired by [Handy](https://github.com/cjpais/Handy) (only the arrangement of the window; no code in common).
- Application icon: [Escrever mensagem](https://www.flaticon.com/br/icone-gratis/escrever-mensagem_5911097) icon created by
  [Secret Studio](https://www.flaticon.com/br/autores/secret-studio) - [Flaticon](https://www.flaticon.com).

## License

Earshot is released under [MIT No Attribution (MIT-0)](LICENSE): do whatever you want with it (use, copy,
modify, sell, relicense), no attribution required.

Third-party components keep their own licenses: the libraries and models listed in [Credits](#credits)
(MIT, Apache 2.0, CC BY 4.0) and the application icon, which is used under the
[Flaticon license](https://www.flaticon.com/legal) (free with attribution). If you redistribute Earshot
and do not want that attribution, replace `src/Earshot.Cli/favicon.ico` and `assets/favicon.png`.
