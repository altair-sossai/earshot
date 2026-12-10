# Points of attention

[← Threat model](01-threat-model.md) · [Home](../README.md) · Next: [Study plan →](../07-study-plan.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

While this wiki was written, every class was read line by line. This page collects what the reading turned up:
risks, possible bugs, comments and documentation that disagree with the code, and things that confuse a
newcomer. **Nothing here was changed in the code.** Each item is a starting point for an issue, not a
verdict.

How to read each item:

- **Severity**: *medium* = can lose data, weaken a security promise or break a feature in a realistic case;
  *low* = an edge case, a cosmetic problem or a maintenance trap.
- **Confidence**: *sure* = the code path was read and is unambiguous; *likely* = reasoned from the code and
  the documentation of a library or of Windows, not reproduced; *unsure* = plausible, needs a test.
- Line numbers refer to commit `f83b4a4`, except in the items about task detection (1.12 to 1.17), which refer
  to commit `94c0968`.

The items marked ✅ below were checked a second time against the code while this page was compiled.

---

## 1. Security and integrity

### 1.1 Whisper, diarization and VAD models are not checked against a known hash ✅
- **Where:** [`ModelDownloader.cs`](../../../../src/Earshot.Core/Transcription/ModelDownloader.cs) lines 20–26
  and 33–58.
- **What:** the Whisper download computes a SHA-256 and throws it away (`var (received, _) = ...`); only the
  size is compared with `Content-Length`. The two diarization ONNX models and the Silero VAD model are copied
  with no hash and no size check. By contrast, the CUDA runtime, llama.cpp and the language models are pinned
  to SHA-256 values in the source ([Updates](../03-modules/core-updates.md),
  [Meeting details](../03-modules/core-details.md)).
- **Why it matters:** these files are parsed by native code (ggml, ONNX Runtime). HTTPS protects the transfer,
  not the content at the source (a replaced file on the hosting side, or a `resolve/main` URL whose target
  changes over time).
- **Severity:** medium. **Confidence:** sure.

### 1.2 An update without a published `.sha256` is installed without verification ✅
- **Where:** [`UpdateService.cs`](../../../../src/Earshot.Core/Updates/UpdateService.cs) lines 99, 122,
  148–190.
- **What:** the checksum asset is optional. When the release has none, the new executable is installed and
  the only trace is the log line `no checksum published`. (Since commit `babb5a0`, a checksum that *exists*
  but cannot be read does stop the update.) Even when present, a checksum stored in the same release gives
  integrity, not authenticity; code signing is still pending (README, *Code signing policy*).
- **Severity:** medium. **Confidence:** sure.

### 1.3 The AI-summaries privacy text says less is sent than really is ✅
- **Where:** [`Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) line 295
  (`details.api.privacy`), README *Meeting details*;
  [`DetailsPrompt.cs`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs) lines 85–95 and 136–138.
- **What:** the text says "only the text of each transcript ... never audio, screenshots or settings". With a
  provider, the request also carries the app name, the date and time, the meeting's window title and each
  screenshot's **window title** (`(screenshot: <title>)`), plus the *Me*/*Others* labels.
- **Why it matters:** window titles can name clients, documents or projects. The promise is a privacy
  statement shown to the user.
- **Severity:** medium (communication). **Confidence:** sure.

### 1.4 A malformed MCP message, or a broken `config.json`, ends `earshot mcp` ✅
- **Where:** [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs) lines 82, 90, 184.
- **What:** `GetValue<string>()` on a `protocolVersion` or tool `name` that is not a string throws
  `InvalidOperationException`, but `Handle` only catches `ArgumentException`, so the server process exits. The
  same happens when `config.json` fails to load while the transcripts folder is resolved, and for the
  `FormatException` of item 2.6.
- **Why it matters:** the agent silently loses its connection to the meetings.
- **Severity:** medium. **Confidence:** likely.

### 1.5 `OnSessionComplete` runs any command written in `config.json`
- **Where:** [`SessionHook.cs`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs).
- **What:** by design, but it means that a program able to write the user's `config.json` gets a command run
  after every meeting, with the transcript's path. See the [Threat model](01-threat-model.md).
- **Severity:** low (same-user attacker, documented feature). **Confidence:** sure.

### 1.6 API keys are decrypted more often than the comments say
- **Where:** [`ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) lines 16 and 111;
  callers in `DetailsService`, `MeetingsViewModel`, `AiViewModel`.
- **What:** the remark says a key is read only when a request is about to be sent, but `Has` is
  `Read(...) is not null`, and readiness checks call it on every property change. Each call decrypts the
  whole key into an immutable string (the byte buffers are zeroed, the string cannot be).
- **Severity:** low. **Confidence:** sure.

### 1.7 Status file and logs carry meeting titles and paths
- **Where:** [`StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) lines 11–12.
- **What:** `status.json` events include log lines with meeting titles and file paths. Logs never contain
  what was said, but titles are personal data too. Worth keeping in mind when asking users for logs.
- **Severity:** low. **Confidence:** sure.

### 1.8 The log does contain part of what the meeting was about ✅
- **Where:** [`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) line 130,
  `MeetingDetailsFile.Describe` in [`MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs)
  line 331.
- **What:** after writing a meeting's details, the Info log line includes the generated **subject and tags**.
  Through `Log.Written` the same line also reaches the events of `status.json`. Meeting titles also reach the
  log through file names (the default template has `{title}`).
- **Why it matters:** the README, CONTRIBUTING and SECURITY promise that logs contain "operational metadata
  only, never what was said". A subject is a summary of what was said, and users are asked to paste log lines
  into issues.
- **Severity:** medium. **Confidence:** sure.

### 1.9 Transcripts may leave the computer through OneDrive
- **What:** the default transcripts folder is `Documents\Earshot\Transcripts`, and Windows often backs up
  *Documents* to OneDrive. Nothing in the code or the docs mentions it, while the README says transcripts stay
  on the computer.
- **Severity:** medium (communication). **Confidence:** likely.

### 1.10 Redirects are followed below the provider host guard
- **Where:** [`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs) line 280.
- **What:** the `Guard` handler checks each request's host, but the inner `SocketsHttpHandler` follows
  redirects by itself, so a redirect target is not checked again by the guard.
- **Severity:** low. **Confidence:** unsure (depends on what the providers' SDKs and .NET do with
  authorization headers on redirects).

### 1.11 Updates are installed automatically, and the release gate is the test suite
- **Where:** `Updates.AutoInstall` defaults to `true`; every green push to `main` is released
  ([CI and release](../05-operations/02-ci-and-release.md)).
- **What:** together with 1.2 (checksum from the same release, no signature yet), a bad or compromised release
  reaches every user without any human step.
- **Severity:** medium (design). **Confidence:** sure.

### 1.12 Choosing a provider for AI summaries also makes task detection send live meeting text
- **Where:** [`TaskDetectionOptions.cs`](../../../../src/Earshot.Core/Configuration/TaskDetectionOptions.cs)
  line 45 (`Provider = SummariesProvider`), `ResolveProvider`.
- **What:** by default task detection uses "the same provider as the AI summaries". With detection on, picking
  an AI provider on the *AI summaries* page (for the details written after each meeting) also sends the lines just
  said, every 15 s, while every meeting is recorded. The *AI tasks* page shows it in its privacy note, the
  *AI summaries* page does not.
- **Severity:** low–medium (communication). **Confidence:** sure.

### 1.13 The task privacy note says less is sent than really is
- **Where:** [`Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) line 496 (`tasks.privacy.api`);
  [`TaskPrompt.cs`](../../../../src/Earshot.Core/TaskDetection/TaskPrompt.cs) (`System`, `User`).
- **What:** the note says "the lines just transcribed (and the 2 minutes before them)". The request also carries
  the meeting's title, the titles of the tasks already found and the names and keywords of the user's projects;
  and "2 minutes" is fixed text while `TaskDetection.ContextMinutes` can be set from 0 to 10 on the same page.
- **Severity:** low–medium (communication, as 1.3). **Confidence:** sure.

### 1.14 The *Task detected* balloon shows words of the meeting
- **Where:** [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) line 338.
- **What:** the balloon's text is the task's title, which the language model wrote from what was said. Balloons
  are otherwise metadata only, and Windows may keep them in the notification center. `TaskDetection.Notify`
  (`quiet`, `off`) is the user's way out.
- **Severity:** low. **Confidence:** sure.

### 1.15 The MCP tool `live_transcript` reads whatever file `status.json` names
- **Where:** [`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs) lines 314–335.
- **What:** the path comes from `Tasks.LiveTranscript` in `status.json`, with no check that it is in a recording
  folder (unlike `read_meeting`, which must stay inside the transcripts folder). A program that can write
  `status.json` can make an agent read another text file. Same-user scope: such a program could read the file
  itself.
- **Severity:** low. **Confidence:** sure.

### 1.16 A tool's link may use any registered scheme
- **Where:** [`AgentHandoff.cs`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs) lines 147–170 and 224.
- **What:** `LinkProblem` refuses paths, programs and `file:`, but accepts any other scheme, and the link is
  opened with the shell. Whoever can write `config.json` chooses which registered program a click on *Send*
  starts, with the prompt in its arguments. It needs a click, unlike `OnSessionComplete` (1.5).
- **Severity:** low (same-user attacker). **Confidence:** sure.

### 1.17 Each sent or copied task goes through the clipboard
- **Where:** [`TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs) line 337
  (`TryCopy(prompt)` before opening the link).
- **What:** the prompt, with the quote of what was said, is copied on every *Send*, even when the app opens.
  With Windows' clipboard history (or its sync across devices) turned on, it is kept there.
- **Severity:** low. **Confidence:** sure about the copy; likely about the history.

## 2. Possible bugs

### 2.0 CI and release

| Where | What | Severity | Confidence |
|---|---|---|---|
| `ci.yml` 6 + `auto-release.yml` 34–35 ✅ | A documentation-only commit pushed while CI runs for a code commit runs no CI itself; when the code commit's CI ends, `main` points to the docs commit, so the tag job exits ("A newer commit is on main") and **the code commit is not released** until the next code push | low–medium | sure about the logic |
| `release.yml` 98, 154 ✅ | The signing steps wait up to 24 h (`86400` s) for approval, but a GitHub-hosted job stops after 6 h: a slow approval fails the release after the tag was pushed | medium once signing is on | likely |
| `release.yml` 22 | The comment says one approval per release; there are two signing requests (executables, then installer) | low | sure |
| `release.yml` 30–32 | The checkout has no `ref:`; on the `workflow_call` path it uses the event's commit, which matches the tag in practice | low | unsure |
| `ci.yml` 46–48 | `$LASTEXITCODE` is checked only after `models list`, not after `--version` | low | sure |
| `ci.yml` | The `.trx` test results are written but never uploaded | info | sure |
| `release.yml` | A manual run from another branch creates and releases a tag on that branch | info | sure |

### 2.0b Installer

| Where | What | Severity | Confidence |
|---|---|---|---|
| `earshot.nsi` 39–45 | `RUN_KEY`/`ENV_KEY` are "overridable so a test build never touches" the real entries, but `build.ps1` never overrides them: the `-Test` mode touches the real PATH and Start menu (and restores them) | low | sure |
| `earshot.nsi` 121–132 | Looks for the English word "stopped" in the output of `earshot stop`; if stopping takes more than 15 s, a silent update does not restart Earshot | low | sure |
| `earshot.nsi` 228 | `-like '$INSTDIR\...'`: an install path with `'` breaks the command, and `[`/`]` act as wildcards | low | sure |
| `earshot.nsi` 221–225 | Only the Run value named `Earshot` is removed; a user-wide `EARSHOT_HOME` leaves `Earshot.<hash>` behind | low | sure |
| `earshot.nsi` 262 | Non-recursive `RMDir`: leftover files keep `%LOCALAPPDATA%\Earshot` | low | likely |
| `earshot.nsi` 96–116 | The installer speaks English and Portuguese only; the app also speaks Spanish | low | sure |
| `HashedDownload.cs` 56 | Downloads have an infinite timeout: a stalled download hangs until cancelled | low | sure |

### 2.1 A copy's start-with-Windows entry does not carry its `EARSHOT_HOME` ✅
- **Where:** [`StartupRegistration.cs`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs).
- **What:** a copy with its own `EARSHOT_HOME` gets a Run entry with a name of its own (commit `ffd3ac5`), but
  the command is only `"<exe>" run --background`: at logon the process starts without `EARSHOT_HOME`, so it
  runs against the default data folder (and finds the installed Earshot's lock).
- **Severity:** medium (for portable copies). **Confidence:** sure.

### 2.2 `PollSeconds = 60` makes every tick look like a sleep ✅
- **Where:** [`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) lines 52, 506;
  [`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs) line 109.
- **What:** a gap of 60 s or more between ticks is taken as sleep/hibernation and ends the meeting. The
  validator allows `Trigger.PollSeconds` up to 60, where the normal gap is already 60 s.
- **Severity:** medium (only with that setting). **Confidence:** sure about the arithmetic, not run.

### 2.3 One failed capture restart silences a track for the rest of the meeting
- **Where:** [`DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) lines 397–417
  (`ScheduleRestart`).
- **What:** if the delayed restart throws (no device yet one second after an unplug), it is logged and no
  further restart is scheduled; the restart budget of 20 is never used. A pinned microphone or the meeting
  app's microphone does not come back. The test `A_restart_that_fails_counts_as_one_in_a_row` describes a
  retry this path never produces. The `catch` also calls `DisposeCapture()` outside the `_sync` lock.
- **Severity:** medium. **Confidence:** sure about the code path, not tested on hardware.

### 2.4 The local model's 20-minute timeout ends the whole batch, silently in the recorder
- **Where:** [`LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) line 30,
  [`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) line 132,
  `RecordingEngine.Queue.cs` lines 201–203, `DetailsService.cs` line 61, `DetailsCommands.cs` line 232.
- **What:** `HttpClient`'s timeout throws `TaskCanceledException` (an `OperationCanceledException`) although
  nobody cancelled. It is not caught per meeting, so the batch ends; the CLI prints "Stopped.", the recorder
  swallows it with no log line, and the app behaves as if the user cancelled.
- **Severity:** medium. **Confidence:** sure about the paths; reaching 20 minutes was not measured.

### 2.5 `llama-server` that cannot start escapes the CLI and the app as an unhandled error
- **Where:** `DetailsCommands.cs` line 237, `DetailsService.cs` line 65.
- **What:** `LlamaServer.StartAsync` throws `Win32Exception` (a test asserts it); the recorder catches it, the
  CLI and the app do not list it.
- **Severity:** low–medium. **Confidence:** sure about the catch lists.

### 2.6 One odd `.txt` file can break the meeting list and search
- **Where:** [`TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs) lines
  313–319, 233.
- **What:** `ParseExact` in `TryParseTextHeader` throws `FormatException` on a look-alike text header with
  impossible values, and `Entry` does not catch it: List and Search fail for every caller (app, CLI, MCP).
- **Severity:** low. **Confidence:** sure.

### 2.7 `earshot search` can crash on an emoji
- **Where:** [`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) lines 245–249.
- **What:** `Highlight` normalizes one UTF-16 `char` at a time; on half of a surrogate pair `Normalize` throws
  `ArgumentException`.
- **Severity:** medium (any emoji in an agent's summary). **Confidence:** likely.

### 2.8 A probe can make a new recorder think one is already running
- **Where:** [`EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) lines 20–47.
- **What:** "is it running?" briefly opens a handle to `Local\Earshot.Run` (the app every 600 ms, `stop`
  every 250 ms). A recorder starting at that instant sees `createdNew = false` and exits: nobody records.
  Most likely right after an update restart or `EngineClient.Restart()`.
- **Severity:** low. **Confidence:** likely (not reproduced).

### 2.9 Logoff or shutdown during a meeting probably skips the clean finish
- **Where:** [`ConsoleWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/ConsoleWindow.cs) lines 36–50,
  [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) lines 259–264.
- **What:** Microsoft documents that a process that loads `user32` does not receive `CTRL_LOGOFF_EVENT` /
  `CTRL_SHUTDOWN_EVENT` through `SetConsoleCtrlHandler`; the recorder loads Windows Forms. There is no
  `WM_ENDSESSION` handling either. The recording is then rescued by crash recovery and WAV header repair, not
  by the 4-second finish the comment promises.
- **Severity:** low–medium. **Confidence:** likely (documentation only).

### 2.10 Synchronous waits on the poll thread
- **Where:** `RecordingEngine.cs` lines 475–484, 555–560, 569–580.
- **What:** `EndSessionAt` waits up to 3 min and `EndSession` up to 30 s for the live pass, on the poll-loop
  thread. Nothing is polled meanwhile: a call still going on after a wake-up starts recording late, and the
  next tick may even see a "sleep gap".
- **Severity:** low–medium. **Confidence:** sure about the waits.

### 2.11 Configuration edge cases that throw `NullReferenceException`
- **Where:** [`ConfigPath.cs`](../../../../src/Earshot.Core/Configuration/ConfigPath.cs),
  `ConfigValidator.cs`, `ConfigReloader` (in `LiveConfig.cs`).
- **What:** `config set` with an empty value stores `null` even for non-nullable strings
  (`SpeakerLabelTemplate`, `Repository`), and the validator then throws. A whole section set to `null` in the
  JSON does the same, and since `ConfigReloader.CheckNow` validates outside its `try`, live reloading stops
  silently.
- **Severity:** low–medium. **Confidence:** sure / likely.

### 2.12 The app may stay alive, invisible, if settings cannot be read at startup
- **Where:** [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) lines 84, 198–202.
- **What:** `TryLoadSettings` only catches `InvalidOperationException`. An `IOException` goes to the global
  handler, which marks it handled; with `OnExplicitShutdown` and no window yet, the process may keep running
  and holding the one-window role.
- **Severity:** medium if it happens. **Confidence:** unsure.

### 2.13 Smaller ones

| Where | What | Confidence |
|---|---|---|
| `RecordingEngine.Queue.cs` 113–116 vs 81–83 | The `OnSessionComplete` hook starts before the meeting's details are written, so `.details.json` may not exist yet | sure |
| `RecordingEngine.cs` 128–136 | `IsBusy` ignores the 30 s retry delay and the details step: an update restart can interrupt details, which nothing catches up later | sure |
| `RecordingEngine.cs` 597 | A sleep cut always discards a short session, also in Continuous mode (unlike a normal chunk end) | sure (may be intended) |
| `RecordCommand.cs`, `RetryCommand.cs` 83–113 | `record` and in-place `retry` never run the hook nor write details | sure |
| `TrackWriter.cs` 99–106 | Only a track that falls *behind* the clock is corrected; a faster device clock drifts ahead with no limit | sure |
| `MeetingAudioExporter.cs` 172–211 | The two tracks are summed without headroom: the MP3 mix can clip | sure |
| `CompositeMicUsageSource` | The same Store app is `MSTeams` in the registry and `ms-teams` in audio sessions: both survive the union; a registry-only entry gets no title | likely |
| `MeetingTitle.cs` 240–242 | In a browser, any tab whose title contains "Zoom" or "Microsoft Teams" counts as a meeting tab | sure |
| `WavFile.cs` 22–40 | `RepairHeader` assumes `data` is the last chunk | sure |
| `RetentionService.cs` 170–184 | Deletes any empty folder under the transcripts folder (also ones the user made); one unreadable subfolder aborts the whole hourly run | sure |
| `RetentionService.cs` 138 vs 93 | A transcript's age is its last write time, a recording's is its end: editing a transcript can make its audio expire first | sure |
| `TranscriptWriter.cs` 67, 252, 294 | The transcript is written, and later relinked, with `File.WriteAllText`, not atomically | sure |
| `McpServer.cs` 272–276 | The MCP filter ignores `Details.FromSummary`, which the CLI honours | sure |
| `TranscriptFormat.cs` 88–89 | YAML values like `no`, `yes`, `on`, `null` are not quoted (the "Norway problem" for `language: no`) | sure |
| `TranscriptLibrary.cs` 131–155 | `ParseWhen` uses today's UTC offset for past dates: one hour off across a DST change | sure |
| `WhisperTranscriber.cs` 119, 301–306 | The chunk-cache key says "silero" even when Silero failed and the energy detector ran | sure |
| `VoicesCommands.cs` 77–81 | `voices add --transcript` demands the speaker models even when the meeting saved the print | sure |
| `VoiceTeacher.cs` 265 | In **text** transcripts, a screenshot line is read as a speaker named "Screenshot" | likely |
| `VoiceTeacher.cs` 109–132 | Learning from an audio clip keeps its silences in the voice print | sure |
| `EchoFilter.cs` 29–32 | A real short reply identical to what the other side says at the same time ("Sim.") is dropped as echo | sure |
| `DetailsGenerator.cs` 200–215 | An unwritable data folder is treated as "model in use" and retried every 2 s forever, with no log | sure |
| `DetailsGenerator.cs` 101–106 | The API path takes no lock: the recorder and the app can describe the same meeting twice (double cost) | likely |
| `DetailsPrompt.cs` 258–261 | Names shorter than 3 letters ("Bo", "Li") are never kept in `people` | sure |
| `LlamaServer.cs` 257–262 | `FreePort` closes the port before llama-server binds it, with no retry | sure |
| `FrontWindow.cs` 66–84 | If the holder thread fails to create its mutex or event, `TryClaim` waits forever | sure (reachability unknown) |
| `ScreenshotHotkey.cs` 126 | `BeginInvoke` on a disposed invoker during shutdown becomes an unobserved task exception | likely |
| `RecordingsCommands.cs` 79 | Ctrl+C during `recordings export` kills the process; a partial file may make later exports skip that meeting | unsure |
| `ControlCommands.cs` 79–107 | `skip` reads the status, then signals: if the meeting changed in between, the new one is discarded | unsure |
| `UpdateCommand.cs` 45, 62 | Release page and tag go into Spectre markup unescaped | sure |
| `StatusCommand.cs` 19 and others | `store.Load()` called directly: a broken `config.json` is logged as "Unhandled error" instead of "✗" | sure |
| `VoicesCommands.cs` 121–125 | `voices remove <unknown>` prints an info line but exits 1 | sure |
| `ConfigCommands.cs` 29–36 | The wizard exits 0 even when nothing was saved | sure |
| `ConsoleWindow.cs` 21–30 | QuickEdit is turned off for every command and never restored in the user's shell | likely |
| `TrayIcon.cs` 398–412 | Icons made with `GetHicon` are never destroyed (bounded leak, ~11 icons) | sure |
| `SpeakerDiarizer.cs` 43 | The static per-track `SemaphoreSlim` dictionary never shrinks in a process that runs for weeks | sure |
| `Log.cs` 60–74 | Two processes appending to the same daily log can lose a line (the lock is per process) | likely |
| `Program.cs` 15 ✅ | `Log.Prune()` keeps 14 days of logs whatever `Retention.Days` says | sure |
| `UpdateService` | A prerelease suffix is ignored when comparing versions (`0.2.0-beta.1` is never offered `0.2.0`) | sure |
| `InstallResult.HashMismatch` | Never produced (dead value) | sure |
| `ModelMover.cs` 38–41 | The source model is deleted when a same-size file exists at the destination, without comparing contents (documented) | sure |
| `HomeViewModel.cs` 162, `MainViewModel.cs` 216 | Disk scans on the UI thread on every 600 ms poll; may stutter on network folders | likely |
| `ModelsViewModel.cs` 116 | `DownloadSpeakerModels` does not catch `InvalidDataException` like the other downloads | sure |
| `AiSections.cs` 150–177 | `CheckKey` has no `catch`: an unexpected error leaves the state "Checking" | likely |
| `Themes/Light.xaml` 11 | Header text `#6B7280` on `#F4F5F7` is about 4.43:1, under WCAG AA 4.5:1 | sure (computed) |
| `Common.cs` 148 | Validation errors (English) appear after a translated prefix in the pt/es app | sure |

## 3. Comments and documentation that disagree with the code

| Where | Says | The code does |
|---|---|---|
| `EarshotOptions.cs` 241, 244 | `IgnoredApps`/`OnlyApps`: "substring match" | Word-start match since commit `e4925b2` |
| `EarshotOptions.cs` 20–36 | Details come from "a language model that runs on this computer"; "Nothing leaves the computer" | Predates `Details.Provider`: a provider's API may be used |
| `EarshotOptions.cs` 109 | `DeleteAudio` deletes audio of "transcribed or failed" sessions | Failed sessions are kept (commit `1faac82`); the README agrees with the code |
| `EarshotOptions.cs` 314 | MP3 is "about 20 MB per hour" | About 21 MB (README); 21.6 MB measured |
| README, *The app and the command line* | `app.json` lives "next to `config.json`" | `%LOCALAPPDATA%\Earshot` (`EarshotPaths.LocalDir`); `config.json` is in `%APPDATA%\Earshot` |
| README, configuration table | — | `Audio.SystemDevice` exists but is not listed |
| README, `Trigger.GraceSeconds` | "Microphone silence before a session ends" | The time the microphone stays **released** by every relevant app, not audio silence |
| README, *What it does for you* | "Back-to-back meetings become separate transcripts" | True for different apps; with the same app and the microphone never free for 20 s, it is one session |
| README, sample transcript | — | Lacks the `generator:` and `runtime:` lines the code always writes |
| README, *Handing a meeting to another tool* | "paths never need quoting" | True when the script reads the variables; `%EARSHOT_TRANSCRIPT%` on the cmd line still needs quotes |
| `CudaRuntime.cs` 9–10, `Program.cs` 144, README | ~690 MB / ~600 MB / ~550 MB; "several times" / "twice" faster | 549,132,792 bytes; README is right |
| `RecordingEngine.cs` 209–211 | The worker "gets its own token" | It gets the same token (since `3bd2d91`) |
| `EarshotPaths.cs` 18, 32 | `UpdatesDir`; `LocalDir` lists "updates" | Unused: updates are downloaded next to the exe as `.new` |
| `LiveConfig.cs` 18–26 | `Model.Runtimes` is not in the restart-only list | The runtime is chosen once per process: a change only applies after a restart |
| `ApiKeyVault.cs` 16 | Keys read only when a request is sent | See item 1.6 |
| `LlamaServer.cs` 92 | The environment hides the key from other programs | Same-user processes can read another process's environment |
| `TranscriptSegment.cs` 32 vs 40 | "less than joinGap" | `<=` |
| `TaskDetector.cs` 200 (commit `94c0968`) | `MarkHere`: "the minute before it is read again" | `MarkedWindow` is 90 s |
| `DetailsPrompt.cs` 28 vs `MeetingDetails.cs` 59 | Up to 6 tags | `MaxTags` is 8 |
| `ApiCatalog.cs` 25 vs README | `gemini-3.5-flash-lite` US$ 0.01/hour | Formatted as `US$ 0.010` |
| `Common.cs` 28 | Status polled "twice a second" | Every 600 ms |
| `ThemeService.cs` 145–150 | Reacts to General/Color | Also to `VisualStyle` |
| `Themes/Dark.xaml`, `Light.xaml` | `E.Accent`, `E.AccentFill`, `E.OnAccent` values | Always overridden by `ThemeService.Apply`: editing them has no effect |
| `LogMessageTests` | Level tag `[INF]` | The real tag is `[INFO]` |
| Commit `6bd4874` | Tray and screenshots "share one message loop thread" | They share the `StaMessageLoop` class but run on two threads |

## 4. Validation gaps

- `Transcription.VoiceThreshold` is not range-checked: above 1 no voice is ever named, at 0 or below almost
  everyone is.
- `Output.MeLabel` and `OthersLabel` can be empty.
- Unknown keys in `config.json` (a misspelled setting) are ignored without a warning.
- `ConfigExampleTests` checks that every setting is in `config.example.json`, but not its type or default.
- The file-name template does not guard Windows reserved names (`CON`, `NUL`...) when `{title}` stands alone,
  and `{title:x}` with an empty title can leave a dangling separator.
- `LocalizationTests` only finds literal keys; keys built at run time (`prefs.accent.*`, `details.tier.*`,
  `model.*`) are not checked (all exist today).

## 5. Design notes for whoever changes the code

- **Namespace cycles inside Core.** `Audio`, `Diarization` and `Output` refer to `Pipeline`; `Configuration`
  refers to `Details`, `Platform` and `Detection`; `Transcription` and `Details` refer to each other;
  `TaskDetection` refers to `Pipeline` and `Output`, which refer back to it (`StatusSnapshot.Tasks`,
  `McpServer`), and `Configuration` and `Retention` refer to it too. Harmless
  in one assembly, but they would block splitting a folder into its own project
  ([Module index](../03-modules/README.md#dependencies-between-modules)).
- **Two copies of "how to start the recorder".** `EngineClient.Start` (app) and `BackgroundMode` (CLI) both
  build `run --background` with `CreateNoWindow` and `EARSHOT_BACKGROUND=1`; they must be kept in step by
  hand.
- **The job object handle is never closed on purpose** (`ChildProcessJob.cs` line 55): any child added to it
  in the future also dies when Earshot exits.
- **Hard-coded prices** for the AI providers exist in `ApiCatalog.cs` and again in the README; they will drift.
- **Search reads every transcript on each query.** Fine for 30 days of meetings; slow with
  `Retention.Days = 0` and years of transcripts (no index).
- **`DualTrackRecorder` has no unit test.** Its behavior was checked by hand, as the commit messages say. It
  is the class with the most hardware-dependent logic.
- **The tests use the developer's real Credential Manager** (with unique prefixes, cleaned up afterwards):
  a killed test run can leave entries behind. The task-file tests also share the installed Earshot's mutex
  `Local\Earshot.Tasks` (they run without `EARSHOT_HOME`); they write only in temp folders, so at worst one
  side waits.
- **Names in examples.** Tests, the `Vocabulary` doc comment and the CLI help use names such as *Braskem*,
  *Eduardo* or *Bruna*. If any of them came from real meetings, fictional ones would be safer.
- **Documentation lists of network access are incomplete.** `SECURITY.md` and `CONTRIBUTING.md` leave out the
  AI providers, the CUDA runtime download and llama.cpp; `CONTRIBUTING.md`'s folder table lacks
  `src/Earshot.App` and `tests/Earshot.App.Tests`.
- **`NETSDK1244`** is suppressed in the CLI project but not in the app project, though both use
  `IncludeAllContentForSelfExtract`.
- **Same-session reach of the named events.** Any process in the user's session can signal Stop, Skip (which
  deletes the current meeting), Retry or Pause, or hold the lock name first. That is inherent to named kernel
  objects in `Local\` ([Named kernel objects](../08-concepts/named-kernel-objects.md)).
- **Dead code:** `DetailsGenerator.ModelName`/`Device`, `LlamaServer.Device` and its log parsing,
  `InstallResult.HashMismatch`, the "invalid hotkey" branch of
  `ScreenshotHotkey` (the validator already refuses it).
