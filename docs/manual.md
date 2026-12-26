# Earshot user guide

Earshot records your online meetings (Teams, Google Meet, Zoom, Slack, Discord...) and transcribes them
**on your own computer**. It works by itself: when a meeting starts, it records; when it ends, the
transcript appears in a folder, with the audio next to it. No bot joins the call and nothing is uploaded.

This guide is for people who **are not programmers**: everything is done in the Earshot window, with clicks.
If you prefer the terminal, the commands are at the end, in [For technical users](#for-technical-users).

[Leia em português](manual.pt-BR.md) · [Leer en español](manual.es.md)

**In this guide:** [Install](#install) · [First run](#the-first-run) · [Day to day](#day-to-day) ·
[Help](#help-on-every-option) · [Home](#home) · [Meetings](#meetings) · [Recording](#recording) ·
[Transcription](#transcription) · [Models](#models) · [People](#people) · [AI summaries](#ai-summaries) · [Task detection](#task-detection) ·
[Files](#files) ·
[Preferences](#preferences) · [About](#about) · [The icon](#the-icon-near-the-clock) ·
[Transcripts](#where-transcripts-are-saved) · [With AI](#using-it-with-an-ai-assistant) ·
[Updates](#updates) · [Uninstall](#uninstall) · [Privacy](#privacy-and-consent) ·
[Troubleshooting](#troubleshooting) · [Technical](#for-technical-users)

> The window speaks **English, Portuguese (Brazil) and Spanish**. It follows the language of Windows (English
> when Windows is in another language), and it can be changed in [Preferences](#preferences). Light or dark
> and the accent color also follow Windows until you pick your own.

## What it is for

- **You never have to remember to record.** Earshot notices when a meeting app starts using the microphone.
- **It records both sides of the call:** your voice (the microphone) and everyone else's (the computer's sound).
- **It turns them into text**, with the time of each line and who said it (*Me*, *Speaker 1*, *Speaker 2*...,
  or the name of someone you taught Earshot to recognize).
- **Everything stays on your computer.** The internet is used only to download the speech recognition and updates.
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

Three quick steps. When in doubt, leave everything as it is and keep clicking **Continue**: the suggested answers
suit most people, and all of it can be changed later. The speech recognition (about 1 GB, only once) is downloaded
behind the steps; the bottom of the window shows how much is left.

![The first step of the setup: the languages](images/en/app-setup.jpg)

| Step | What it asks |
|---|---|
| **1. Languages** | *Language of the app*: changes the window right away. *Language spoken in your meetings*: may be another one; picking it gives a better text than *Detect automatically*. Under **Advanced**, the speech recognition (already chosen for your computer) and *Tell speakers apart*. |
| **2. AI assistant** | Whether you use **Claude**, **Codex**, **ChatGPT** or another. Claude and Codex are connected for you: they can search and read your meetings when you ask. With **None for now**, nothing is missing: recording and transcribing never need one. *Summary of each meeting* writes a subject and a summary on your own computer, free (3 GB more, downloaded while you already use Earshot). |
| **3. Your meetings** | The *Transcripts folder*, how long the audio (30 days) and the transcripts (forever) are kept, and *Start with Windows*. |

![The second step: the AI assistant](images/en/app-setup-assistant.jpg)

Click **Start using it**, and that's it: Earshot is already waiting for the next meeting.

Closed the window or lost the connection halfway? Open Earshot again: the setup comes back and the download
continues where it stopped.

## Day to day

You don't need to do anything. Join meetings as usual: Earshot records them, and a few seconds after the call
ends the transcript is ready.

- **You can close the window.** Recording is done by Earshot in the background (the
  [icon near the clock](#the-icon-near-the-clock)); the window is only for looking and changing settings. To open
  it again, use the **Earshot** shortcut in the Start menu or double-click the icon near the clock.
- **Only one Earshot window is open at a time.** If you open Earshot again, the window that was already open
  comes to the front.
- **Every change applies right away**, without saving or restarting. For the few options that need a restart, a
  bar at the top offers to restart Earshot.

The pages on the left follow what you usually need: **Home** and **Meetings** for every day. Below them, under
**Settings**: **Recording**, **Transcription**, **Models** and **People** for what is recorded and how it becomes
text; **AI summaries** for the subject, tags and summary of each meeting; **Files** for where everything is
kept; **Preferences** for the window itself; and **About**. Every settings page opens with its name and one
sentence on what it is for.

## Help on every option

Every option has a round **?** next to its name. Rest the mouse on it (or click it, or reach it with **Tab** and
press **Enter**) to read what the option does, when to change it and the usual value. **Esc** closes it. Screen
readers read the same text.

![The help next to an option](images/en/app-help.jpg)

## Home

The page that opens first. At the top, the **Now** box shows what Earshot is doing.

![Home, waiting for a meeting](images/en/app-home.jpg)

During a meeting it shows the app's name, how long it has been recording and two meters: **You** (your
microphone) and **Others** (the computer's sound). If the meters move when someone speaks, all is well.

![Home, recording a meeting](images/en/app-home-recording.jpg)

| Button | What it does |
|---|---|
| **Discard** | Stops recording this meeting and deletes what was recorded (asks first). Earshot keeps waiting for the next one. |
| **Pause 1 h** / **Resume** | Records nothing for an hour / starts recording again sooner. |
| **Start** | Shown when Earshot is stopped: turns automatic recording back on. |
| **Open last transcript** | Opens the most recent transcript. |
| **Open transcripts folder** | Opens the folder with all of them. |

After a meeting, the box shows the transcription in progress, with a progress bar. If a transcription fails, a
red notice appears with a **Try again** button (the audio is kept, nothing is lost).

Below, **Recent meetings** lists the last five, with **Open**; **See all** goes to the Meetings page.

## Meetings

Every transcribed meeting, newest first.

![Meetings page](images/en/app-meetings.jpg)

**To find the meeting where something was said**, type in the search box. The search ignores accents and
upper/lower case and shows each matching line, with its time and who said it. Use the filter next to it to
search only today, the last 7 days or the last 30 days.

![Searching the meetings](images/en/app-search.jpg)

Each meeting can also show its **details**: a subject (in place of the window title), a short summary, the
people who took part and a few tags. **Click a tag** to see the other meetings with it. The details come from
your AI assistant's summary or from a language model, on your computer or at an AI provider you choose (see
[AI summaries](#ai-summaries)); the search looks into them too.

On each meeting:

| Button | What it does |
|---|---|
| **Open** | Opens the transcript. |
| Tag icon | Writes (again) this meeting's details, with whoever you chose on the AI summaries page (once it is ready there). |
| Document icon | Opens the summary, when there is one (written by an AI assistant, see [With AI](#using-it-with-an-ai-assistant)). |
| Person icon | Goes to the People page to teach the voice of someone in this meeting. |
| Folder icon | Shows the file in its folder. |

## Recording

When Earshot records and what it records.

![Recording page](images/en/app-recording.jpg)

| Section | What you can do |
|---|---|
| **When to record** | *Start with Windows*. *Recording mode*: automatic, when a meeting uses the microphone, or always. *Start after*: ignores microphone tests and short clips. *Wait before ending*: does not cut a meeting at a pause. *Leave this wait out of the recording*: ends the meeting when the app lets go of the microphone, so the room after the call is not transcribed (off by default). *Shortest meeting*: drops very short recordings. |
| **What to record** | The *Microphone* (*Same as the meeting app*, or a specific one) and *Record the other people* (leave it on: this is how the others' voices are recorded). Earshot records the microphone the meeting app is using, even when it is not the Windows default, and follows it if you switch during the call (from the desk microphone to the headset). *Use the meeting app's speakers or headphones* (off by default) does the same for the other people: it records the speakers or headphones the meeting app plays the call on instead of the Windows default output; turn it on if the other people come out silent (a headset picked only in Teams). |
| **Screenshots** | Turns screenshots during meetings on or off, the *Key combination* (default `Shift + Win + X`) and the *Camera sound*. |

### Screenshots during a meeting

Something on screen worth keeping (a slide, a spreadsheet)? Press **`Shift + Win + X`**. A soft "click" and a
blue outline around the window confirm it. The screenshot goes into the transcript at the minute it was taken.

## Apps

The apps you had meetings in, one per line.

![Apps page](images/en/app-apps.jpg)

- **Name shown**: how Earshot calls the app in its lists and notifications. Type yours ("Work calls") or leave it
  empty to go back to Earshot's. The files keep the short name.
- **Record**: turn it off for an app that must never start a recording (a game, a voice chat).
- **Ignore another app**: for a program that is not in the list yet. Part of the name is enough: `steam` covers
  every Steam game. An app covered this way says which entry it is ignored by; turn that entry on to record it again.

## Transcription

How speech becomes text.

![Transcription page](images/en/app-transcription.jpg)

- **Transcribe meetings** (off, Earshot only records the audio); **Meeting language**; **Transcribe while
  recording** (the transcript is ready right after the end); **Keep transcribing on battery** (off, a laptop on its battery
  waits until it is plugged in, then catches up). **Model in use** shows the model; **Change...**
  goes to the Models page.
- Under **Accuracy**: the **Vocabulary**, names that come out wrong (clients, systems, acronyms): type one and
  click *Add*. **Context**: a sentence about what your meetings are about. **Skip silence**, **Remove made-up
  phrases** and **Remove echo**: leave them on.

## Models

The model is what turns speech into text. Bigger models make fewer mistakes but are slower. They run on your
computer: nothing goes to the internet.

![Models page](images/en/app-models.jpg)

- **Download** downloads a model; **Use** switches to it from the next meeting on. The one in use has the
  **In use** tag.
- **Without a graphics card**, **large-v3-turbo-q5_0** is the best choice: almost the same accuracy, much faster.
- Under **Speed**, *Use the graphics card* transcribes many times faster. Any card works; on NVIDIA cards,
  **Install...** (a one-time download) makes it faster still. *Models folder* shows where they are kept.

The language models that write the meeting summaries are on the [AI summaries](#ai-summaries) page.

## People

Who said what. With **Tell speakers apart** on, the other participants show up as *Speaker 1*, *Speaker 2*...
To see **real names**, teach Earshot the voices of the people who are often in your meetings.

![People page](images/en/app-people.jpg)

| Section | What you can do |
|---|---|
| **Who spoke** | *Tell speakers apart*; *Number of people* (0 = Earshot works it out; if you know how many people speak, say so); *Separation sensitivity*; *Several people at my microphone* (a meeting room with a single microphone). *Speaker models* (about 32 MB) are needed for all of this; **Download** fetches them. |
| **Names in the text** | *Your name* (default: *Me*); *The others, together* (default: *Others*); *Unknown people* (`Speaker {n}` becomes *Speaker 1*, *Speaker 2*...); *Recognition certainty*. |
| **Voices Earshot knows** | The voices already taught. The bin button forgets one. |
| **Teach a voice** | See below. |

To teach a voice:

1. In **Name**, type the person's name (for example, *Ana*).
2. In **From a meeting**, pick a meeting where she spoke a fair amount.
3. In **Who is it in the text**, pick how she shows up in that transcript (for example, *Speaker 2*). If unsure,
   open the transcript and check.
4. Click **Learn**.

From then on, when Ana's voice is recognized, new transcripts show **Ana** instead of *Speaker N*. Teaching the
same person from another meeting makes recognition more reliable. You can also use **an audio file** with only
that person's voice (20 seconds or more): **From an audio file → Choose file...**.

To learn from a meeting, Earshot needs its original recording: leave **Keep the recordings** on (Files page).
Only a numeric "fingerprint" of the voice is stored, never the audio.

## AI summaries

Earshot can give each meeting a **subject**, a few **tags**, the **people** who took part and a **short
summary**. They show up under each meeting on the Meetings page, and the search finds them.

![AI summaries page](images/en/app-ai.jpg)

The line at the top tells you, in one sentence, whether summaries are on and who writes them. If something is
missing (a model to download, a key to save), it says what.

**Meeting details**

- *Write after each meeting*: a few seconds after each transcript is ready, its details are written.
- *Show in the Meetings list*: turn it off for a shorter list (nothing is deleted).
- *Older meetings* → **Write details** does the same for every meeting that has none yet. **Stop** stops it.

**Who writes them**: click one of the four cards.

- **This computer**: free and private, nothing leaves the computer. Download a language model in the list that
  appears (**qwen3.5-4b**, 3 GB, is recommended; it also works without a graphics card, only slower) and click
  **Use**. *Use the graphics card* makes it take seconds instead of minutes.
- **Anthropic (Claude)**, **OpenAI (GPT)** or **Google (Gemini)**: usually better summaries, but **the text of
  each transcript is sent to that company**, and it charges your account. The yellow notice says exactly what is
  sent. Then, two steps:
  1. **API key**: click **Get a key** (it opens the company's site), create a key there, paste it in the box
     and click **Save** (or press **Enter**). Earshot keeps it encrypted in the Windows Credential Manager, only
     on this computer, and from then on shows only its last characters (for example *…x9F2*). It is never
     written in Earshot's files or logs. **Test** checks that it works, **Replace** pastes a new one, and the
     bin removes it from this computer.
  2. **Model**: pick one of the list. Each one shows about how much an hour of meeting costs; even the cheapest
     ones do well here. **Another model** takes any model name the company offers, and **Load my models** lists
     the ones your key can use.

  Set a spending limit on the company's site. If the company fails, the meeting simply gets no summary.

A small model on this computer is good at subjects and tags, but its summary sometimes credits the wrong person,
because it does not know who each "Speaker" is.

**AI agents**

- *Use the agents' summaries*: when an AI agent (Claude Code, Codex...) analyzes a meeting with Earshot's skill,
  it saves a summary next to the transcript. Those details are usually the best, so they are shown instead.
- *Search from Claude* and *Search from Codex*: **Connect**, and it can search and read your meetings when you ask
  ("what did we decide on Monday?"). If it is open, close and open it again. **Disconnect** undoes it. It cannot
  change or delete anything, and nothing is sent until you ask. *Connected only in: Claude app* (or Claude Code)
  means the other one still cannot search: **Connect** again does what is missing.
- *Search from another tool*: **Copy** copies what Cursor, VS Code and others need in their MCP settings.

## Task detection

**Off by default**: turn it on in the **AI tasks** page (under Settings). With it off, Earshot works exactly as
described in the rest of this guide.

While a meeting is being recorded, Earshot can point out the **tasks** people ask for or take on ("grab the
billing spreadsheet and add a *last due date* column"). A few seconds after it is said, the task shows up as a
card on the **Tasks** page (and in a notification by the clock, which opens the page when clicked).
**Nothing is done by itself**: each card has buttons that **send the task to the Codex app or the Claude app**,
already written in their message box and **not sent**. You read it, add what is missing, and send it there; the
conversation goes on in that app. No terminal opens.

![Tasks page](images/en/app-tasks.jpg)

On each card: what to do, when it was said and by whom, the words that asked for it, and what the agent will ask
you first (which file? which environment?). Its buttons:

| Button | What it does |
|---|---|
| **Codex** / **Claude** / your tools | Opens that app (or your tool) with the prompt written, in the task's folder. The first one, highlighted, is the *Main button*. The prompt is also copied. |
| **Copy** | Copies the prompt, to paste anywhere. |
| **Dismiss** | Sets the task aside (**Restore** brings it back). |

Next to the meeting being recorded, a switch turns detection off **for that meeting only**. During a meeting, the
shortcut **Shift+Win+K** says "there is a task here": a card appears at once and the minute and a half before is read again
to fill it in.

**Settings** (page **AI tasks**)

![AI tasks page](images/en/app-tasksettings.jpg)

- *Language model*: **Same as AI summaries** (the provider and key of the [AI summaries](#ai-summaries) page, with
  a fast model: Claude Haiku 5.5 costs about US$ 0.10 per hour of meeting) or **This computer** (nothing leaves
  the computer, slower). With a provider, **the lines just transcribed are sent to it every few seconds** while
  the meeting goes on; the audio never is.
- *Sensitivity*: strict (only clear requests), normal, or broad (suggestions someone agreed to as well).
- *Notifications*: one per task, one when the meeting ends, or none.
- *Keep tasks for (days)*: after these days the task list of a meeting is deleted, even if its transcript is kept
  (30 by default; 0 keeps it as long as the transcript).
- *Codex button* and *Claude button*: show or hide each one. *Claude opens*: its Code tab in the folder, or a chat.
- **Other tools**: a button of your own on each task, with a name and a link that opens your tool with the prompt.
  Put `{prompt}` where the prompt goes (also `{folder}` and `{title}`), for example
  `https://chatgpt.com/?q={prompt}`. Only links are accepted, never a file or a program. With a web link the prompt
  goes in the address: that site receives it, and it stays in the browser's history.
- *Main button*: the first, highlighted button (only one that is shown). *Default folder* and **Projects**
  (name, folder and words such as a client or system): the model suggests the project of each task, and the
  agent opens in its folder.
- *Prompt sent to the agent*: the text the agent receives; **Restore the default** puts back the original.
- *Read every (seconds)*: with detection on, the meeting is transcribed every 15 seconds instead of every 2
  minutes, right after each pause, so a task usually shows up **15 to 30 seconds** after it is said. The final
  transcript is the same.

The first time Codex opens in a folder it does not trust yet, it asks: answer **yes**, or it drops the prompt (it
is still copied). The tasks of each meeting are a file next to its transcript (`<name>.tasks.json`; while the
meeting goes on, `tasks.json` in its recording folder); there is no database. The file is deleted after *Keep
tasks for*, or with the transcript by the [Files](#files) clean-up, whichever comes first.

## Files

Where everything is kept, and for how long.

![Files page](images/en/app-files.jpg)

| Section | What you can do |
|---|---|
| **Transcripts** | The *Transcripts folder* (**Change...**) and which *Audio next to the text* (the whole meeting in one file, by default). |
| **Recordings** | *Keep the recordings* (needed to teach voices from a meeting and to transcribe it again) and where they are. |
| **Clean-up** | After how many days what is old is deleted (default: 30; 0 = never), and what: the recordings, the MP3s, the transcripts. A new Earshot deletes old audio and keeps the transcripts forever (without the link to the MP3 that is gone). Only what Earshot created is deleted. |
| **Earshot's files** | Opens the settings file (every option, including those not shown in the window) and the logs, useful to understand a problem. |

## Preferences

How the window looks and talks to you.

![Preferences page](images/en/app-preferences.jpg)

| Section | What you can do |
|---|---|
| **Appearance** | *Language* (Same as Windows, Português (Brasil), English, Español: the window reopens on this page in the new language). *Theme*: light, dark or the same as Windows. *Accent color*: the color of buttons and the selected page, Windows' own or one of the list. Text on it is always kept readable. |
| **Notifications** | *Windows notifications* when a recording starts and when a transcript is ready. |
| **Updates** | *Check for updates* and *Install updates automatically* (off by default; only when no meeting is in progress). |
| **Advanced** | *Command after each meeting* runs a program or script of yours whenever a transcript is ready (to copy it somewhere else automatically). Leave it empty if unsure. |

Connecting Claude or Codex to your meetings is on the [AI summaries](#ai-summaries) page, under **AI agents**.

With *Same as Windows*, a change in Windows (**Settings → Personalization → Colors**) shows up in the window right
away.

## About

The installed version, links to this guide, the project page, reporting a problem and what is new in each
version, and the credits.

![About page](images/en/app-about.jpg)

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
wrong (the [Vocabulary](#transcription) helps).

## Using it with an AI assistant

Transcripts work great with an assistant (ChatGPT, Claude, Gemini, Copilot...): attach the `.md` file and ask,
for example:

> This is an automatic transcript of a meeting (it may have speech recognition errors). "Me" is me. Give me a
> short summary, the decisions, the tasks I need to do, the deadlines and the questions to confirm.

Remember that sending a transcript to a cloud assistant takes its content off your computer: check what your
company and the participants allow.

## Updates

When there is a new version, a notice appears at the top of the window: click **Update**. You can also look for one
at any time with **Check for updates** in the footer. Earshot always asks before installing it. The window closes and opens again in the new version. If you prefer not to think about it, turn on **Install
updates automatically** (Preferences page, off by default): Earshot then updates itself, only when no meeting is in
progress. You can also download and run the new installer over the old one:
your settings and meetings stay.

## Uninstall

**Windows Settings → Apps → Installed apps → Earshot → Uninstall.**

The uninstaller closes Earshot, disconnects Claude and Codex from your meetings, takes the meeting skill out of them (unless you changed it) and removes the program. By default it **keeps** the settings, downloaded models,
voices and recordings, in case you install it again. To delete those too, tick **Also delete settings, models,
voices and recordings**. Your **transcripts are never deleted** by the uninstaller: delete their folder yourself
if you want.

## Privacy and consent

- **Tell the participants** that the meeting is being recorded and transcribed, and follow your company's rules
  and the law (GDPR, LGPD...).
- Audio and transcripts stay on your computer. Earshot only goes online to download models and check for updates,
  unless you choose an AI provider on the [AI summaries](#ai-summaries) page: then the text of each transcript
  is sent to that provider. With [task detection](#task-detection) on and a provider chosen, the lines just
  transcribed are sent to it during the meeting. Claude or Codex, if [connected](#ai-summaries), read your
  meetings only when you ask, and what they read goes to the company that makes them.
- Earshot's logs never contain what was said.

## Troubleshooting

| Problem | What to do |
|---|---|
| The setup or a model says there is no connection | Check the internet and try again: the download continues where it stopped. On a company network, ask whether `huggingface.co` is blocked. |
| The meeting was not recorded | On the Home page, check that the **Now** box is not stopped or paused. On the Recording page, check the **Microphone**; on the Apps page, check that the app is not turned off. |
| "could not be transcribed" shows up | The audio was kept. Click **Try again** on the Home page. If it fails again, open the **Logs** (Files page); usually the disk is full. |
| Every line shows up twice (Me and Others) | You are using speakers: use headphones, or leave **Remove echo** on (Transcription page). |
| Names and terms come out wrong | Add them to the **Vocabulary** and pick the right **Meeting language** (Transcription page). |
| Transcription takes too long | Without a graphics card, use the **large-v3-turbo-q5_0** model (Models page). With NVIDIA, install *Use the graphics card* (Models page). |
| Too many or too few speakers | Set the **Number of people** (People page). |
| A game or another app starts recordings | Turn off **Record** for the app on the Apps page. |
| Microphone tests become recordings | Raise **Start after** (Recording page), for example to 15 seconds. |
| Meetings get no subject or summary | Look at the line at the top of the **AI summaries** page: it says what is missing (a model to download, a key to save). With a provider, click **Test** next to the key. |
| The summaries credit the wrong person | Teach the voices (People page), or choose an AI provider (AI summaries page). |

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
| Window language | `EARSHOT_LANG=en`, `pt` or `es` (environment variable; wins over Windows and Preferences) |
| Search | `earshot search "invoice" --since 7d` |
| People (voices) | `earshot voices add Ana --transcript <file.md> --speaker "Speaker 2"` · `earshot voices` · `earshot voices remove Ana` |
| Models | `earshot models download large-v3-turbo-q5_0 --use` · `earshot gpu install` |
| Vocabulary | `earshot vocabulary add Kubernetes "Project Phoenix"` |
| Start with Windows | `earshot startup enable` / `disable` |
| Update | `earshot update` |
| State and problems | `earshot status` · `earshot devices` · `earshot retry` |
| Task detection on a recorded meeting | `earshot tasks replay <meeting folder or ID> [--speed 4]` (writes elsewhere; changes nothing) |

The [README](../README.md) covers every command, the architecture, the AI agent integrations
(`earshot connect`, `earshot skill install`, `earshot mcp`) and building from source.

---

The layout of the Earshot window was inspired by [Handy](https://github.com/cjpais/Handy) (only the
arrangement of elements on screen; the code is unrelated to theirs).
