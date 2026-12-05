# Earshot user guide

Earshot records your online meetings (Teams, Google Meet, Zoom, Slack, Discord...) and transcribes them
**on your own computer**. It works by itself: when a meeting starts, it records; when it ends, the
transcript appears in a folder, with the audio next to it. No bot joins the call and nothing is uploaded.

This guide is for people who **are not programmers**: everything is done in the Earshot window, with clicks.
If you prefer the terminal, the commands are at the end, in [For technical users](#for-technical-users).

[Leia em português](manual.pt-BR.md)

**In this guide:** [Install](#install) · [First run](#the-first-run) · [Day to day](#day-to-day) ·
[General](#general-page) · [Meetings](#meetings-page) · [Voices](#voices-page) · [Models](#models-page) ·
[Advanced](#advanced-page) · [About](#about-page) · [The icon](#the-icon-near-the-clock) ·
[Transcripts](#where-transcripts-are-saved) · [With AI](#using-it-with-an-ai-assistant) ·
[Updates](#updates) · [Uninstall](#uninstall) · [Privacy](#privacy-and-consent) ·
[Troubleshooting](#troubleshooting) · [Technical](#for-technical-users)

> The screenshots show the window in Portuguese; in English the layout is the same and the labels are the ones
> written in this guide. Earshot follows the language of Windows.

## What it is for

- **You never have to remember to record.** Earshot notices when a meeting app starts using the microphone.
- **It records both sides of the call:** your voice (the microphone) and everyone else's (the computer's sound).
- **It turns them into text**, with the time of each line and who said it (*Me*, *Speaker 1*, *Speaker 2*...,
  or the name of someone you taught Earshot to recognize).
- **Everything stays on your computer.** The internet is used only to download the speech model and updates.
- **Afterwards**, you can search what was said, play back a passage, or hand the transcript to an AI assistant
  for the minutes, the to-do list and the questions to confirm.

## Install

1. Download **`earshot-setup.exe`** from the [latest release](https://github.com/altair-sossai/earshot/releases/latest).
2. Open it. If Windows says *"Windows protected your PC"*, click **More info → Run anyway**. The warning shows up
   because the installer has no paid digital signature, not because something is wrong.
3. Go through the pages. No administrator password is needed: Earshot is installed for your user only.
4. At the end, leave **Open Earshot** ticked.

You need Windows 10 or 11 (64-bit) and about 2 GB of free space. A graphics card makes transcription much
faster, but is not required.

Once installed, Earshot is in the Start menu and on the desktop as **Earshot**.

## The first run

The first time, Earshot asks a few questions. When in doubt, leave them as they are and click **Download and
start**: the suggested answers suit most people.

![The Earshot welcome window](images/app-setup.jpg)

| Option | What it means |
|---|---|
| **Language** | The language of your meetings. |
| **Model** | The "brain" that turns speech into text. With a graphics card, keep the suggested one. Without one (or on a basic laptop), choose **large-v3-turbo-q5_0**, which is lighter. |
| **Tell speakers apart** | On, the other participants show up as *Speaker 1*, *Speaker 2*... instead of all together as *Others*. |
| **Transcripts folder** | Where transcripts appear. Pick a folder that is easy to find. |
| **Start with Windows** | On, Earshot starts by itself when you sign in to Windows, so you never forget to open it. |

Earshot downloads the model once (about 1 GB; a few minutes, depending on your connection) and opens the main
window. That's it: it is already waiting for the next meeting.

> Hover the **ⓘ** next to any option, on any page, for an explanation.

## Day to day

You don't need to do anything. Join meetings as usual: Earshot records them, and a few seconds after the call
ends the transcript is ready.

- **You can close the window.** Recording is done by Earshot in the background (the
  [icon near the clock](#the-icon-near-the-clock)); the window is only for looking and changing settings. To open
  it again, use the **Earshot** shortcut in the Start menu or double-click the icon near the clock.
- **Only one Earshot window is open at a time.** If you open Earshot again, the window that was already open
  comes to the front.

## General page

The page that opens first. At the top, the **Now** box shows what Earshot is doing.

![General page, waiting for a meeting](images/app-general.jpg)

During a meeting it shows the app's name, how long it has been recording and two meters: **You** (your
microphone) and **Others** (the computer's sound). If the meters move when someone speaks, all is well.

![General page, recording a meeting](images/app-recording.jpg)

| Button | What it does |
|---|---|
| **Discard** | Stops recording this meeting and deletes what was recorded (asks first). Earshot keeps waiting for the next one. |
| **Pause 1 h** / **Resume** | Records nothing for an hour / starts recording again sooner. |
| **Start** | Shown when Earshot is stopped: turns automatic recording back on. |
| **Open last transcript** | Opens the most recent transcript. |
| **Open transcripts folder** | Opens the folder with all of them. |

After a meeting, the box shows the transcription in progress, with a progress bar. If a transcription fails, a
red notice appears with a **Try again** button (the audio is kept, nothing is lost).

Below the box are the main settings:

- **Recording:** *Start with Windows*; *When to record* (automatically, when a meeting uses the microphone, or
  always); *Microphone*; *Record the other people* (leave it on: this is how the others' voices are recorded).
- **Transcription:** *Transcribe meetings* (off, Earshot only records the audio); *Language*; *Transcribe while
  recording* (the transcript is ready right after the end); *Tell speakers apart*; *Number of speakers* (0 =
  Earshot works it out; if you know how many people speak, say so).
- **Files:** the *Transcripts folder*, whether to *Keep the recordings*, which *audio* goes next to the text (the
  whole meeting in one file, by default) and *notifications*.

Every change applies right away, without restarting. For the few options that need a restart, a bar at the top
offers to restart Earshot.

## Meetings page

Every transcribed meeting, newest first.

![Meetings page](images/app-meetings.jpg)

**To find the meeting where something was said**, type in the search box. The search ignores accents and
upper/lower case and shows each matching line, with its time and who said it. Use the filter next to it to
search only today, the last 7 days or the last 30 days.

![Searching the meetings](images/app-search.jpg)

On each meeting:

| Button | What it does |
|---|---|
| **Open** | Opens the transcript. |
| Document icon | Opens the summary, when there is one (written by an AI assistant, see [With AI](#using-it-with-an-ai-assistant)). |
| Person icon | Goes to the Voices page to teach the voice of someone in this meeting. |
| Folder icon | Shows the file in its folder. |

## Voices page

With **Tell speakers apart** on, the other participants show up as *Speaker 1*, *Speaker 2*... To see **real
names**, teach Earshot the voices of the people who are often in your meetings.

![Voices page](images/app-voices.jpg)

1. In **Name**, type the person's name (for example, *Ana*).
2. In **From a meeting**, pick a meeting where she spoke a fair amount.
3. In **Who is it in the text**, pick how she shows up in that transcript (for example, *Speaker 2*). If unsure,
   open the transcript and check.
4. Click **Learn**.

From then on, when Ana's voice is recognized, new transcripts show **Ana** instead of *Speaker N*. Teaching the
same person from another meeting makes recognition more reliable.

You can also use **an audio file** with only that person's voice (20 seconds or more): click **Choose file...**.

To learn from a meeting, Earshot needs its original recording: leave **Keep the recordings** on in the General
page (recordings are deleted with the meeting, after the clean-up period). Only a numeric "fingerprint" of the
voice is stored, never the audio. To forget a voice, use the bin button next to the name.

## Models page

The model is what turns speech into text. Bigger models make fewer mistakes but are slower.

![Models page](images/app-models.jpg)

- **Download** downloads a model; **Use** switches to it from the next meeting on. The one in use has the
  **In use** tag.
- **Without a graphics card**, **large-v3-turbo-q5_0** is the best choice: almost the same accuracy, much faster.
- Under **Speed**: *Use the graphics card (NVIDIA)* installs the support that speeds up transcription on NVIDIA
  cards (other cards are used without installing anything); *Skip silence* makes transcription faster and cleaner.
- Under **Speakers**, the *Speaker models* (about 32 MB) are needed to tell speakers apart and recognize voices.
  Earshot offers to download them when needed.

## Advanced page

Fine tuning. For most people, the values it comes with are fine.

![Advanced page](images/app-advanced.jpg)

| Section | What you can do |
|---|---|
| **Appearance** | Light theme, dark theme or the same as Windows. |
| **Transcription** | **Vocabulary**: names that come out wrong (clients, systems, acronyms). Type one and click *Add*. *Context*: a sentence about what your meetings are about. *Remove made-up phrases* and *Remove echo* (leave them on). |
| **Speakers** | *Your name in the text* (default: *Me*); what to call *Other speakers* (`Speaker {n}` becomes *Speaker 1*, *Speaker 2*...); *Several people at my microphone* (a meeting room with a single microphone); how sensitive *Speaker separation* and *Voice recognition* are. |
| **Meeting detection** | *Start after*: ignores microphone tests and short clips. *Wait before ending*: does not cut a meeting at a pause. *Shortest meeting*: drops very short recordings. *Ignored apps*: apps that must never start a recording (a game, a voice chat). |
| **Clean-up** | After how many days old meetings are deleted (default: 30; 0 = never), and whether recordings and transcripts are deleted. Earshot only deletes what it created itself. |
| **Screenshots** | Turns screenshots during meetings on or off, the key combination (default `Shift + Win + X`) and the camera sound. |
| **Updates** | Check for updates and install them by themselves (only when no meeting is in progress). |
| **Integrations** | *Command after each meeting* (to copy the transcript somewhere else automatically) and *Use with Claude (MCP)*, which copies the command that connects the meeting search to an assistant. |
| **Files** | Opens the settings file (every option, including those not shown in the window) and the logs, useful to understand a problem. |

### Screenshots during a meeting

Something on screen worth keeping (a slide, a spreadsheet)? Press **`Shift + Win + X`**. A soft "click" and a
blue outline around the window confirm it. The screenshot goes into the transcript at the minute it was taken.

## About page

The installed version, links to this guide, the project page, reporting a problem and what is new in each
version, and the credits.

![About page](images/app-about.jpg)

The footer of every page shows the current state (left), the model in use and, on the right, **Check for
updates** with the installed version.

## The icon near the clock

Even with the window closed, Earshot stays in the notification area, next to the clock (if you don't see it,
click the **^** arrow).

| The icon shows | Meaning |
|---|---|
| Just the icon | Waiting for a meeting. |
| Red dot | Recording a meeting. |
| Orange badge filling up | Transcribing a meeting that ended. |
| Grey pause badge | Recording is paused. |

Double-click the icon to open the Earshot window. **Right-click** it for **Open Earshot**, shortcuts to the last
transcript and the folder, discarding the current meeting, pausing for an hour and **Exit Earshot** (closes
Earshot: meetings are not recorded until you open it again).

## Where transcripts are saved

In the folder you chose, one folder per day and one file per meeting:

```text
2026-12-04\
  1400-ms-teams-contract-review.md     <- the transcript
  1400-ms-teams-contract-review.mp3    <- the meeting's audio
```

The `.md` file is plain text: it opens in Notepad, VS Code, Obsidian or any editor. Each line has the time and
who spoke:

```markdown
**[00:00:05] Speaker 1:** Good morning. Can we start with the payments integration?
**[00:00:11] Me:** Sure. The API needs to be ready by the end of January.
```

Something looks odd? Play the `.mp3` at the same time: speech recognition sometimes gets names and numbers
wrong (the [Vocabulary](#advanced-page) helps).

## Using it with an AI assistant

Transcripts work great with an assistant (ChatGPT, Claude, Gemini, Copilot...): attach the `.md` file and ask,
for example:

> This is an automatic transcript of a meeting (it may have speech recognition errors). "Me" is me. Give me a
> short summary, the decisions, the tasks I need to do, the deadlines and the questions to confirm.

Remember that sending a transcript to a cloud assistant takes its content off your computer: check what your
company and the participants allow.

## Updates

With **Install updates by themselves** on (Advanced page), Earshot updates itself without you doing anything,
only when no meeting is in progress. To update right away, click **Check for updates** in the footer. The window
closes and opens again in the new version. You can also download and run the new installer over the old one:
your settings and meetings stay.

## Uninstall

**Windows Settings → Apps → Installed apps → Earshot → Uninstall.**

The uninstaller closes Earshot and removes the program. By default it **keeps** the settings, downloaded models,
voices and recordings, in case you install it again. To delete those too, tick **Also delete settings, models,
voices and recordings**. Your **transcripts are never deleted** by the uninstaller: delete their folder yourself
if you want.

## Privacy and consent

- **Tell the participants** that the meeting is being recorded and transcribed, and follow your company's rules
  and the law (GDPR, LGPD...).
- Audio and transcripts stay on your computer. Earshot only goes online to download models and check for updates.
- Earshot's logs never contain what was said.

## Troubleshooting

| Problem | What to do |
|---|---|
| The meeting was not recorded | On the General page, check that the **Now** box is not stopped or paused, and that the right **Microphone** is selected. Also check *Ignored apps* on the Advanced page. |
| "could not be transcribed" shows up | The audio was kept. Click **Try again** on the General page. If it fails again, open the **Logs** (Advanced page); usually the disk is full. |
| Every line shows up twice (Me and Others) | You are using speakers: use headphones, or leave **Remove echo** on (Advanced page). |
| Names and terms come out wrong | Add them to the **Vocabulary** (Advanced page) and pick the right **Language** (General page). |
| Transcription takes too long | Without a graphics card, use the **large-v3-turbo-q5_0** model (Models page). With NVIDIA, turn on *Use the graphics card*. |
| Too many or too few speakers | Set the **Number of speakers** (General page). |
| A game or another app starts recordings | Add the app to **Ignored apps** (Advanced page). |
| Microphone tests become recordings | Raise **Start after** (Advanced page), for example to 15 seconds. |

Still stuck? Open a [GitHub issue](https://github.com/altair-sossai/earshot/issues) describing what happened
(without pasting meeting content). Logs are in `%LOCALAPPDATA%\Earshot\logs`.

## For technical users

Earshot is two programs installed side by side:

- **`earshot.exe`**, the command line. It is the one that records: it runs in the background
  (`earshot run --background`), with the icon near the clock.
- **`earshot-app.exe`**, the window described in this guide. It records nothing: it shows and controls the
  `earshot.exe` recorder and edits the same settings file.

That is why the two never record the same meeting twice, and only one window is open at a time: opening the
window closes the terminal dashboard (`earshot run`), and opening either again brings the open one to the front.
*Start with Windows* registers the same command in both. Everything the window does can also be done in a
terminal:

| In the window | In a terminal |
|---|---|
| First run | `earshot config` |
| Change an option | `earshot config set Transcription.Language en` (`earshot config show` lists them all) |
| Search | `earshot search "invoice" --since 7d` |
| Voices | `earshot voices add Ana --transcript <file.md> --speaker "Speaker 2"` · `earshot voices` · `earshot voices remove Ana` |
| Models | `earshot models download large-v3-turbo-q5_0 --use` · `earshot gpu install` |
| Vocabulary | `earshot vocabulary add Kubernetes "Project Phoenix"` |
| Start with Windows | `earshot startup enable` / `disable` |
| Update | `earshot update` |
| State and problems | `earshot status` · `earshot devices` · `earshot retry` |

The [README](../README.md) covers every command, the architecture, the AI agent integrations
(`earshot skill install`, `earshot mcp`) and building from source.

---

The layout of the Earshot window was inspired by [Handy](https://github.com/cjpais/Handy) (only the
arrangement of elements on screen; the code is unrelated to theirs).
