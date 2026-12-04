# Earshot user guide

Earshot records your online meetings (Teams, Google Meet, Zoom, Slack, Discord...) and transcribes them
**on your own computer**. It sits near the Windows clock and works by itself: when a meeting starts, it
records; when it ends, the transcript appears in a folder, with the audio next to it. No bot joins the call
and nothing is sent to the internet.

[Leia em português](manual.pt-BR.md)

**In this guide:** [Install](#install) · [First run](#the-first-run) · [The icon](#the-icon-near-the-clock) ·
[Transcripts](#where-the-transcripts-are) · [Not recording](#when-you-dont-want-to-record) ·
[Screenshots](#screenshots-during-a-meeting) · [Who said what](#who-said-what) · [Search](#search-past-meetings) ·
[With AI](#using-it-with-an-ai-assistant) · [Settings](#changing-settings) · [Updates](#updates) ·
[Uninstall](#uninstall) · [Privacy](#privacy-and-consent) · [Problems](#common-problems)

## Install

1. Download **`earshot-setup.exe`** from the [latest release](https://github.com/altair-sossai/earshot/releases/latest).
2. Open it. If Windows says *"Windows protected your PC"*, click **More info → Run anyway**. The warning shows
   because the installer has no paid digital signature, not because something is wrong.
3. Go through the pages. No administrator password is needed: Earshot is installed for your user only.
4. At the end, leave **Open Earshot** ticked.

You need Windows 10 or 11 (64-bit) and about 2 GB of free space. A graphics card makes transcription much
faster, but is not required.

> Rather not use an installer? Download `earshot-win-x64.exe`, save it as `earshot.exe` in any folder and
> double-click it. It works the same.

## The first run

The first time, a black window asks a few questions. When in doubt, press **Enter**: the suggested answer
suits most people.

| The question | What it means |
|---|---|
| *Which language are your meetings in?* | The language of your meetings. Pick **en** for English. |
| *Which Whisper model?* | The "brain" that turns speech into text. With a graphics card, keep the suggested one. Without one (or on a basic laptop), pick **large-v3-turbo-q5_0**, which is lighter. |
| *Folder for models* | Where to keep that model (about 1 GB). |
| *When should Earshot record?* | Keep **MicActivity**: it records when a meeting app uses the microphone. |
| *Which microphone?* | Keep the Windows default, unless you use a specific microphone. |
| *Also record what the computer plays?* | **Yes**: this is how the other participants' voices are recorded. |
| *Tell the other participants apart?* | **Yes** to see *Speaker 1*, *Speaker 2*... instead of just "Others". |
| *Speaker label* | What to call each participant (`Speaker {n}` becomes *Speaker 1*, *Speaker 2*...). |
| *Folder for transcripts* | Where transcripts will appear. Pick a folder that is easy to find. |
| *Folder for recordings* | Where the audio is written during the meeting. |
| *Vocabulary hint* | Optional: names that come up often (clients, systems, acronyms). |
| *Audio to save next to each transcript* | Keep **Meeting**: the meeting's audio next to the transcript, to check a passage. |
| *Also keep the original recordings?* | **Yes** if you want to teach voices (see [Who said what](#who-said-what)) or re-transcribe a passage. It takes more space. |
| *Delete transcripts and recordings after how many days?* | How long to keep meetings (default: 30 days; 0 = forever). |
| *Install updates automatically?* | **Yes** to get fixes without doing anything. |
| *Start Earshot automatically when you log on?* | **Yes**: then you never forget to open it. |

Earshot then downloads the model once (a few minutes, depending on your connection) and is ready. You can
close the black window: it keeps running near the clock.

## The icon near the clock

Earshot lives in the notification area, next to the clock (if you don't see it, click the **^** arrow).

| The icon shows | It means |
|---|---|
| Just the icon | Waiting for a meeting. |
| A red dot | Recording a meeting. |
| An orange badge filling up | Transcribing a meeting that ended. |
| A grey pause badge | Recording is paused. |

**Right-click** the icon for:

- **Show status**: opens the panel with what is happening now.
- **Open last transcript**: opens the latest transcript.
- **Open transcripts folder**: opens the transcripts folder.
- **Don't record this meeting**: stops recording the current meeting and deletes what was recorded (asks first).
- **Pause recording for 1 hour** / **Resume recording**: pauses for an hour / records again.
- **Retry failed transcriptions**: shows up when a transcription failed; tries again.
- **Exit Earshot**: closes Earshot (meetings are not recorded until you open it again).

## Where the transcripts are

In the folder you chose, one folder per day and one file per meeting:

```text
2026-12-04\
  1400-ms-teams-contract-review.md     <- the transcript
  1400-ms-teams-contract-review.mp3    <- the meeting's audio
```

The transcript is ready a few seconds after the meeting ends (a few minutes with speaker separation on). The
`.md` file is plain text: it opens in Notepad, VS Code, Obsidian or any editor. Each line has the time and who
spoke:

```markdown
**[00:00:05] Speaker 1:** Good morning. Can we start with the payments integration?
**[00:00:11] Me:** Sure. The API has to be ready by the end of January.
```

**Me** is you (your microphone); the others are *Others* or *Speaker 1*, *Speaker 2*... Found an odd passage?
Play the `.mp3` at that time: speech recognition sometimes gets names and numbers wrong.

After 30 days (or the period you chose), Earshot deletes old meetings by itself. It only deletes what it
created, never your other files.

## When you don't want to record

- **One meeting:** right-click the icon → **Don't record this meeting**.
- **For a while:** right-click → **Pause recording for 1 hour**. To come back sooner, **Resume recording**.
- **An app that is not a meeting** (a game, a voice chat) started a recording: have it ignored. See the
  current list with `earshot config show` (the `Trigger.IgnoredApps` line) and save it again with the app at
  the end, for example:
  `earshot config set Trigger.IgnoredApps "earshot,handy,typeless,SpeechUXWiz,WindowsSoundRecorder,VoiceRecorder,steam"`.
  The command replaces the whole list, so repeat the names that were already there.
- **Mic tests and short voice messages** become recordings? Have Earshot start only after the microphone has
  been in use for a few seconds: `earshot config set Trigger.StartSeconds 15`. The first seconds of each
  meeting are then not recorded.

## Screenshots during a meeting

Something on screen worth keeping (a slide, a spreadsheet)? Press **`Shift + Win + X`**. A short low "tick"
and a blue outline around the window confirm it. The screenshot goes into the transcript at the minute it was
taken, in a folder with the meeting's name.

## Who said what

With speaker separation on (the *Tell the other participants apart?* question), the other participants appear
as *Speaker 1*, *Speaker 2*... It works well with clean audio; very similar voices or people talking at the
same time can be mixed up.

**To see real names**, teach Earshot the voice of people who are often in your meetings. Open the Windows
**Terminal** and run, with your own name, file and label:

```powershell
earshot voices add Ana --transcript "D:\Meetings\2026-12-04\1400-ms-teams.md" --speaker "Speaker 2"
```

This uses that meeting's original audio, so it must still be kept (**yes** to *Also keep the original
recordings?*, and within the retention period). You can also use a recording of only that person, 20 seconds
or more: `earshot voices add Ana --audio ana.m4a`.

From then on, when Ana's voice is recognized, the transcript shows **Ana** instead of *Speaker N*. Teach the
same person from another meeting for a more reliable match. `earshot voices` lists who is known, and
`earshot voices remove Ana` forgets a voice. Only a numeric "print" of the voice is kept, never audio.

## Search past meetings

To find the meeting where something was said, open the **Terminal** and run:

```powershell
earshot search "invoice"
earshot search deadline --since 7d     # only the last 7 days
```

The search ignores accents and capitals and shows the meeting, the time and the line.

## Using it with an AI assistant

Transcripts are great to hand to an assistant (ChatGPT, Claude, Gemini, Copilot...): attach the `.md` file and
ask, for example:

> This is the automatic transcript of a meeting (it may have speech recognition errors). "Me" is me. Give me
> a short summary, the decisions, the tasks I need to do, the deadlines and the questions to confirm.

If you use coding agents (Claude Code, Codex, Copilot, Cursor...), install the meeting skill with
`earshot skill install` and connect the search with `earshot mcp`. See the details in the
[README](../README.md#from-transcript-to-tasks-ai-agents).

Remember that sending a transcript to a cloud assistant takes its content off your computer: check what your
company and the participants allow.

## Changing settings

- **Answer the first-run questions again:** open the Terminal and run `earshot config`.
- **Change one thing**, for example the language: `earshot config set Transcription.Language en`.
- **See everything:** `earshot config show`.

Changes apply within a few seconds, without restarting (the few that need a restart say so). Other useful
settings:

| To | Run |
|---|---|
| Teach names that come out wrong | `earshot vocabulary add Contoso "Project Atlas"` |
| Keep meetings longer | `earshot config set Retention.Days 90` |
| Not start with Windows | `earshot startup disable` (and `earshot startup enable` to undo) |
| Faster transcription on an NVIDIA card | `earshot gpu install` |
| Only record, no transcription (a slow computer, or another machine transcribes) | `earshot config set Transcription.Enabled false` |
| Run your own command after each meeting (copy it somewhere, notify another tool) | `earshot config set Output.OnSessionComplete "<command>"` (see the [README](../README.md#handing-a-meeting-to-another-tool)) |

> **Where to type these commands:** open the Windows **Terminal** (Start menu → *Terminal*). `earshot ...`
> commands work in any Terminal opened **after** installing. If it says `earshot` is not recognized, close the
> Terminal and open it again; if you use `earshot.exe` without the installer, type its full path, for example
> `& "C:\Tools\earshot.exe" config`.

## Updates

If you answered **yes** to *Install updates automatically?*, Earshot updates itself, only when no meeting is
going on. To update right away: `earshot update`, or download and run the new installer over it (your
settings and meetings stay).

## Uninstall

**Windows Settings → Apps → Installed apps → Earshot → Uninstall.**

The uninstaller closes Earshot and removes the program. By default it **keeps** your settings, downloaded
models, voices and recordings, in case you install it again. To delete those too, tick **Also delete
settings, models, voices and recordings**. Your **transcripts are never deleted** by the uninstaller: delete
their folder yourself if you want.

## Privacy and consent

- **Tell the participants** that the meeting is being recorded and transcribed, and follow your company's
  rules and the law (GDPR, LGPD...).
- Audio and transcripts stay on your computer. Earshot only goes online to download the model and check for
  updates.
- Earshot's logs never contain what was said.

## Common problems

| Problem | What to do |
|---|---|
| The meeting was not recorded | Check that Earshot is open (icon near the clock) and not paused. Run `earshot devices` to check the microphone. |
| "Transcription failed" showed up | The audio was kept. Right-click the icon → **Retry failed transcriptions**. If it fails again, run `earshot status` to see why (usually disk space). |
| Every line shows up twice (Me and Others) | You are using speakers: use headphones, or keep `Transcription.RemoveEcho` on. |
| Names and terms come out wrong | `earshot vocabulary add <terms>` and set the language: `earshot config set Transcription.Language en`. |
| Transcription takes too long | Without a graphics card, use the lighter model: `earshot models download large-v3-turbo-q5_0 --use`. With NVIDIA: `earshot gpu install`. |
| Too many or too few people | If you know how many people speak: `earshot config set Transcription.Speakers 3`. |
| A game or another app starts recordings | Add it to the ignored apps (see [When you don't want to record](#when-you-dont-want-to-record)). |

Still stuck? Open a [GitHub issue](https://github.com/altair-sossai/earshot/issues) describing what happened
(without pasting meeting content). Logs are in `%LOCALAPPDATA%\Earshot\logs`.
