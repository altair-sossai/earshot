# Task detection (`Earshot.Core.TaskDetection`)

[← Meeting details](core-details.md) · [Modules](README.md) · [Home](../README.md)

> Written with the feature, on 2026-12-10.

Folder: [`src/Earshot.Core/TaskDetection/`](../../../../src/Earshot.Core/TaskDetection/)

```
src/Earshot.Core/TaskDetection/
├── TaskDetector.cs   ← the companion beside the engine: asks for fast live passes, sends the new lines to the model, keeps the meeting's tasks
├── TaskPrompt.cs     ← what the model is told (system + user prompts, JSON schema) and how its answer is read; "same task?" check
├── TaskModel.cs      ← ITaskModel: an AI provider (through ApiDetails) or the local llama.cpp model; why it cannot run (no key...)
├── TaskFile.cs       ← DetectedTask, TaskFile ("tasks.json") and TaskStore (one writer at a time across processes, atomic writes)
├── AgentHandoff.cs   ← the prompt for the Codex / Claude app and the link that opens it pre-filled (codex://, claude://)
└── TaskReplay.cs     ← "earshot tasks replay": a recorded meeting played again as if live, to try detection
```

## The question it answers

*While a meeting is recorded, which tasks did someone ask for, and how does the user hand one to an AI agent
without a terminal?* It is **off by default** (`TaskDetection.Enabled`), and when it is off nothing of it runs:
the engine asks the companion for its pace, gets `null`, and keeps its own (a live pass every 2 minutes, 30 s
margin).

## How it fits in the engine

`RecordingEngine.Companion` is an `IMeetingCompanion` ([`Pipeline/MeetingCompanion.cs`](../../../../src/Earshot.Core/Pipeline/MeetingCompanion.cs)).
The engine never waits for it and catches whatever it throws:

| Engine moment | Call | What the detector does |
|---|---|---|
| Each poll while recording | `Pace(session)` | With detection on and the model usable: `LivePace(15 s, first pass at 15 s, margin 3 s)`; else `null`. |
| A live pass ended | `OnLivePass(session, transcript)` | Writes `live.md` (for the MCP tool `live_transcript`) and starts a check, or marks one pending. |
| Recording stopped | `OnRecordingEnded(session, discarded)` | Marks the file *Finishing*, or forgets a discarded meeting; stops the model (a local server would hold graphics memory while the meeting is transcribed), which the final reading starts again. |
| Transcript written | `OnTranscribedAsync(session, path)` | Reads the lines the live passes had not reached, then moves the file next to the transcript (`<name>.tasks.json`) with `TaskStore.Move`: under the lock and from the file on disk, so a task the app marked sent meanwhile stays sent. With the local model it first takes the computer's turn (`LocalModelTurn.TakeAsync`, the details' `details.lock`: the meeting's details are written now too) and gives it back only once the model is stopped; live checks never take it. |

The fast pace changes only **when** chunks are transcribed. `ChunkCache` keys chunks by their exact range, so a
chunk cut differently live is simply transcribed again at the end: **the final transcript is the same**.
Diarization keeps its 2-minute pace and 30-second margin (`LiveTranscription.TryStartPass(..., diarize)`).

## One check

`TaskDetector.CheckAsync` sends the model the lines after `ReadUpTo` ("NEW lines"), the `ContextMinutes` before
them, the titles of the tasks already found, and the user's projects. The answer follows `TaskPrompt.Schema()`
(structured output with a provider, a JSON grammar with llama.cpp). Each task found becomes a `DetectedTask` with
its project folder (named by the model, or matched by keywords), its time (`TranscriptWriter.TryParseTime`: "12:34" is minutes and seconds), how long after it was said it was found
(`DelaySeconds`), and the questions the agent must ask first. A task whose title matches one already found
(`TaskPrompt.SameTask`) is skipped. Three failures in a row pause the checks for a minute.

The shortcut (`TaskDetection.Hotkey`, `Shift+Win+K`, registered by `GlobalHotkey` in the CLI only while detection
is on) calls `MarkHere()`: a placeholder card at once, and the next check reads the last 90 seconds again with a
note that the user marked a task there.

## Files and processes

- `tasks.json` in the recording folder while the meeting goes on; `<transcript name>.tasks.json` afterwards.
  Retention deletes it with the transcript, or on its own after `TaskDetection.KeepDays` (30 by default) once the
  meeting has ended (`RetentionService.DeleteOldTaskLists`). No database: the file is all there is.
- The recorder writes it; the app writes it too (sent, dismissed, paused for this meeting). Both go through
  `TaskStore.Update`: a named mutex (`EarshotPaths.KernelObjectName("Tasks")`), read, change, `SafeFile.WriteAllTextAtomic`.
  It waits up to 30 s for the mutex and never writes without it (an `IOException` instead). The app changes a card with
  `TaskStore.UpdateMeeting`: when the meeting just ended and its file moved, it finds it by `SessionId`.
- `TaskStore.All` skips folders it cannot read (`IgnoreInaccessible`), so `System Volume Information` at a drive's root
  stops neither the page nor retention; a failure going through the task lists never stops the rest of the cleanup.
- `status.json` carries `Tasks` (`TaskDetectionStatus`): state, counts, revision, the file and `live.md` paths.
  **Never what was said**; the app re-reads the file when the revision changes, and makes the cards again only when what
  they show changed (each check bumps the revision; rebuilding every 15 s would close tooltips and lose the focus).

## Handing a task over

`AgentHandoff.Prompt` fills the template (`TaskDetection.PromptTemplate`, or the default in the meetings' language,
`AgentHandoff.PromptLanguage`, else the app's) in one pass, so a `{quote}` the model wrote in a title is left as it is.
`AgentHandoff.Link` builds `codex://new?prompt=…&path=…` or `claude://code/new?q=…&prompt=…&folder=…`
(`claude://claude.ai/new?q=…` for a chat), shortened past 8,000 characters (never between the two halves of an emoji). The app opens it with the shell, copies
the prompt too, and marks the task sent. Nothing is sent by itself: the user reads the prompt in the agent's app and
sends it there. A tool of the user's own (`TaskDetection.Tools`) is a name and a link with `{prompt}`: `AgentHandoff.LinkFor` fills it in (encoded) and `AgentHandoff.LinkProblem` refuses anything that is not a link (a path, a program, `file:`), as the shell would run it. `TaskDetectionOptions.SendTargets()` gives the buttons of each card, the main one first. `AgentHandoff.CodexTrusts` reads `~/.codex/config.toml` to warn that Codex will ask to trust the folder.

## Trying it

- `earshot tasks replay <meeting>` (`TaskReplay`): writes a recorded meeting's tracks again little by little into
  another folder, runs real live passes and checks at the detection pace, then reads the final transcript (a copy).
  `--speed` makes the clock faster; delays are then in meeting time.
- A test copy (`EARSHOT_HOME`) with `EARSHOT_REPLAY=<recording folder>` runs the real recorder on a recorded meeting
  ([`Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs)): the tray, `status.json` and
  the app work as in a real call. Ignored without `EARSHOT_HOME`.

Tests: `tests/Earshot.Tests/TaskDetection/` (detector with a fake model, prompts and links, MCP tools),
`tests/Earshot.Tests/Pipeline/RecordingEngineCompanionTests.cs`, `tests/Earshot.App.Tests/TasksTests.cs`.
