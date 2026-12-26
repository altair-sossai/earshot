# Core: the recording pipeline (`Pipeline`)

[← Core: diarization](core-diarization.md) · [Modules](README.md) · [Home](../README.md) · Next: [Core: output →](core-output.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Pipeline/`](../../../../src/Earshot.Core/Pipeline/)

```
Pipeline/
├── RecordingEngine.cs           ← the always-on loop: detects meetings, records them, ends them, follows the mic, handles sleep
├── RecordingEngine.Pause.cs     ← (same class) the user's pause: until when nothing is recorded, saved across restarts
├── RecordingEngine.Queue.cs     ← (same class) the transcription queue: one meeting at a time, retries, failed meetings, details
├── SessionInfo.cs               ← SessionStatus, SessionInfo ("session.json"), SessionTrack, SessionScreenshot, SessionStore
├── SessionTranscriber.cs        ← turns one finished session into a transcript (Whisper, echo filter, diarization, merge, write)
├── LiveTranscription.cs         ← transcribes and diarizes a meeting while it is still being recorded, a little behind
├── MeetingCompanion.cs          ← IMeetingCompanion, LivePace, LiveTranscript: what follows a meeting beside the engine (task detection)
├── TranscriptionProgress.cs     ← TranscriptionPhase, TranscriptionProgress, QueueEntry, FailedEntry, InlineProgress<T>
├── StatusFile.cs                ← StatusSnapshot / StatusEvent and "status.json", published every second for other processes
├── PauseState.cs                ← "pause.json": until when recording is paused (absent = not paused)
├── SessionHook.cs               ← runs Output.OnSessionComplete through cmd.exe with EARSHOT_* environment variables
├── MeetingTitleSampler.cs       ← reads the meeting's name from the meeting app's windows every 10 s, keeps the most seen
└── EngineEvents.cs              ← the two log messages the dashboard recognizes, written and recognized in one place
```

Pieces outside the folder that take part in the same feature:

| Piece | Role here |
|---|---|
| [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Creates the one `RecordingEngine` of the process (`RunEngineAsync`), publishes `status.json` every second (`PublishStatusAsync`), runs the retention and update loops, wires the IPC listeners (retry, pause reload, skip) and the tray. See [CLI: program and commands](cli-program-and-commands.md). |
| [`Cli/Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Calls `engine.Pause`, `Resume`, `DiscardCurrent`, `RetryFailed` from the tray menu; reads `status.json`. See [CLI: background and tray](cli-background-and-tray.md). |
| [`Cli/Commands/ControlCommands.cs`](../../../../src/Earshot.Cli/Commands/ControlCommands.cs), [`App/Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs) | Other processes: write `pause.json` with `PauseState` and signal the engine (`EngineControl.RequestPauseReload`, `RequestSkip`, `RequestRetry`). |
| [`Cli/Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry`: through the running engine, or in place with its own `SessionTranscriber`; `--discard` deletes failed sessions. |
| [`Cli/Commands/RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | `earshot record`: a manual recording that uses `SessionStore` and `SessionTranscriber` directly, without the engine. |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | Single-instance lock and named events between processes. See [Core: platform](core-platform.md). |
| [`Core/Detection/MicActivityTracker.cs`](../../../../src/Earshot.Core/Detection/MicActivityTracker.cs) | Turns "who holds the microphone" snapshots into `Started` / `Ended` / `Switched` events. See [Core: detection](core-detection.md). |
| [`Core/Audio/DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs), [`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | `IAudioRecorder` writes `me.wav` / `others.wav`; `WavFile.RepairHeader` and `WavFile.Truncate`. See [Core: audio](core-audio.md). |
| [`Core/Transcription/WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs), `EchoFilter`, `TranscriptMerger` | `ITranscriber.TranscribeTrackAsync` / `PretranscribeAsync`, echo removal, merge. See [Core: transcription](core-transcription.md). |
| [`Core/Diarization/SpeakerDiarizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerDiarizer.cs) and friends | `ISpeakerDiarizer.Diarize` / `Prediarize`, voice prints, known voices. See [Core: diarization](core-diarization.md). |
| [`Core/Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | Writes the transcript file. See [Core: output](core-output.md). |
| [`Core/Details/DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) | Writes a meeting's subject, tags, people and summary after its transcript. See [Core: details](core-details.md). |
| [`Core/TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs) | The `IMeetingCompanion` that `RunCommand` gives the engine (`Companion = tasks`): asks for fast live passes and finds the tasks asked for in the meeting. See [Core: task detection](core-task-detection.md). |
| [`Core/Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs) | In a test copy (`EARSHOT_HOME` and `EARSHOT_REPLAY` set), the microphone source, recorder and title source of a recorded meeting played again. See [Core: audio](core-audio.md). |
| [`Core/Configuration/LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs) | Swaps option sections while the engine runs (the engine notices a new `Trigger` section). See [Core: configuration](core-configuration.md). |
| [`Core/SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs) | `WriteAllTextAtomic` for `session.json`, `status.json`, `pause.json`. See [Core: shared](core-shared.md). |
| Tests | [`tests/Earshot.Tests/Pipeline/`](../../../../tests/Earshot.Tests/Pipeline/), helpers [`Support/EngineHarness.cs`](../../../../tests/Earshot.Tests/Support/EngineHarness.cs), [`Support/TestSessions.cs`](../../../../tests/Earshot.Tests/Support/TestSessions.cs), [`Support/Fakes.cs`](../../../../tests/Earshot.Tests/Support/Fakes.cs). |

## What it is for

> 📖 **From scratch:** [Producer-consumer queue](../08-concepts/producer-consumer-queue.md), [Atomic file writes](../08-concepts/atomic-file-writes.md), [async/await and cancellation](../08-concepts/async-await-and-cancellation.md), [Process and thread](../08-concepts/process-and-thread.md), [Environment variables](../08-concepts/environment-variables.md), and the fundamentals page [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md).

Every other module of Earshot does *one* thing: detect who uses the microphone, record two WAV tracks, run
Whisper, tell speakers apart, write a Markdown file. Something has to **run them in the right order, all day,
without a human**, and survive everything a real computer does: two meetings in a row, a meeting that moves
from a browser to Teams, the laptop lid closing in the middle of a call, the user saying "don't record this
one", a crash, an automatic update, a transcription that keeps failing.

That something is the `RecordingEngine`. It has two independent halves that talk through a queue:

1. **The recording half** (the *producer*). A loop wakes up every `Trigger.PollSeconds` (2 s by default),
   asks Windows which apps hold the microphone, and starts or ends a *session* (one recorded meeting, one
   folder in `Output.AudioDir`). When a session ends, it is put in the queue.
2. **The transcription half** (the *consumer*). A worker takes sessions from the queue **one at a time** and
   hands each one to `SessionTranscriber`, which writes the transcript. Then it runs the user's hook and,
   when asked, writes the meeting's details.

Why two halves? Because recording is real-time and cannot wait, while transcription is slow (seconds to
minutes per meeting) and uses the GPU. If the loop transcribed a meeting itself, the next meeting would not
be detected until it finished. With a queue, a second meeting is recorded while the first one is still
being transcribed.

Everything is **persisted**: each session has a `session.json` with its status (`Recording`, `Pending`,
`Transcribing`, `Done`, `Failed`). If Earshot dies at any point, the next start finds the unfinished
sessions on disk and puts them back in the queue. Nothing is held only in memory.

Two extras make the end of a meeting fast: while a long meeting is still being recorded,
`LiveTranscription` transcribes (and diarizes) what is already on disk, a couple of minutes behind, into
caches beside each track. When the meeting ends, the final transcription reuses those caches, so only the
last minutes go through Whisper.

A *companion* may follow the meeting beside the engine (`IMeetingCompanion`, today only
[task detection](core-task-detection.md)). It may ask for faster live passes, and it hears when a pass ends,
when the recording stops and when the transcript is written. The engine never waits for it, and whatever it
throws is only logged. Without one (or when it answers `null`), the engine works exactly as on its own.

Finally, the engine publishes what it is doing (state, levels, queue, failures, pause) as an immutable
`EngineStatus`; the host process writes it every second to `status.json`, which the dashboard window, the
tray and `earshot status` read from other processes.

## The big picture

```mermaid
flowchart LR
    subgraph Producer["Recording half (poll loop)"]
        Poll["Poll every PollSeconds"] --> Tracker["MicActivityTracker.Update"]
        Tracker -->|Started| Start["StartSession"]
        Tracker -->|Ended| End["EndSession"]
        Tracker -->|Switched| End2["EndSession + StartSession"]
        Poll --> Sleep["EndSessionAfterSleep"]
        Poll --> Live["TranscribeWhileRecording"]
        Poll --> Title["SampleTitle"]
    end
    Start --> Rec["IAudioRecorder writes me.wav / others.wav"]
    End --> Finish["Finish: discard if short, else RequeuePending"]
    End2 --> Finish
    Sleep --> Finish
    Finish --> Q[("Channel&lt;SessionInfo&gt;")]
    Recover["RecoverUnfinished at start"] --> Q
    Retry["RetryFailed / RetryLaterAsync"] --> Q
    subgraph Consumer["Transcription half (worker)"]
        Q --> Worker["WorkerLoopAsync"]
        Worker --> ST["SessionTranscriber.TranscribeAsync"]
        ST --> TW["TranscriptWriter.Write"]
        Worker --> Hook["SessionHook.RunAsync"]
        Worker --> Det["DescribeAsync (details)"]
    end
    Live -.->|"one model at a time"| ST
    Live -.->|"after each pass (not awaited)"| Comp["Companion (task detection)"]
```

### Engine states

`EngineState` is what the tray and the dashboard show. Only the engine changes it.

```mermaid
stateDiagram-v2
    [*] --> Starting
    Starting --> Listening: RunAsync begins
    Listening --> Recording: StartSession succeeded
    Recording --> Listening: DetachCurrent (meeting ended, discarded, sleep)
    Listening --> Paused: Pause / saved pause applied
    Recording --> Paused: Pause (meeting ended first)
    Paused --> Listening: Resume / pause due
    Listening --> Stopped: cancellation
    Recording --> Stopped: cancellation (meeting queued first)
    Paused --> Stopped: cancellation
    Stopped --> [*]
```

### Session states

`SessionStatus` is what `session.json` says. It survives restarts, so this diagram is also the recovery
logic.

```mermaid
stateDiagram-v2
    [*] --> Recording: SessionStore.Create
    Recording --> Pending: Finish / RecoverUnfinished
    Recording --> Deleted: too short, discarded by user, start failed
    Pending --> Transcribing: SessionTranscriber.TranscribeAsync
    Transcribing --> Done: transcript written (or audio saved)
    Transcribing --> Pending: error with attempts left / shutdown
    Transcribing --> Failed: error at attempt 3 / crashed 3 times
    Failed --> Pending: RetryFailed (attempts reset)
    Failed --> Deleted: earshot retry --discard
    Done --> Deleted: KeepAudio off, or retention
    Deleted --> [*]
```

## `EngineState` (enum)

[`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs), top of the file.

| Value | Meaning |
|---|---|
| `Starting` | The engine object exists but `RunAsync` has not reached its loop yet. |
| `Listening` | Watching the microphone; nothing is being recorded. |
| `Recording` | A session is open and the recorder writes its tracks. |
| `Paused` | The user paused recording until `EngineStatus.PausedUntil`. |
| `Stopped` | `RunAsync` left its loop (shutdown, update, `earshot stop`). |

## `EngineStatus` (record)

An **immutable snapshot** of the engine, built under the engine's lock by the `Status` property:

```csharp
public sealed record EngineStatus(
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    TimeSpan RecordingElapsed,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null);
```

Why a record and not "read the fields"? The engine's fields change on three threads (poll loop, worker,
tray/IPC callers). A caller that read `_state`, then `_current`, then `_waiting.Count` one by one could see
a mix of two moments. The snapshot is built in one `lock (_gate)` block, so it is consistent, and after that
it can be read anywhere (UI thread included) without locks. The last three parameters have defaults
because they were added later (commits `8bd7958`, `1faac82`, `f13cf13`) and older code that builds
statuses (tests) keeps compiling.

## `RecordingEngine` (sealed partial class)

[`RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs),
[`RecordingEngine.Pause.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Pause.cs),
[`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs).

One class in three files (`partial`): commit `75483ef` moved the pause and the queue into files of their own
so each concern reads on its own, without changing behaviour.

**Who creates it:** `RunCommand.RunEngineAsync`, once per process, after taking the single-instance lock:

```csharp
await using var tasks = new TaskDetector(options);
var replay = ReplayRecording.FromEnvironment();
var engine = new RecordingEngine(
    options,
    replay ?? (IMicUsageSource)new CompositeMicUsageSource(
        // The outputs are only read when the meeting app's output is followed (off by default).
        new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
        new RegistryMicUsageSource()),
    replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
    () => new WhisperTranscriber(options.Model, options.Transcription),
    stateDirectory: EarshotPaths.LocalDir,
    titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
    voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
{
    Companion = tasks,
};
```

`replay` is null except in a test copy that plays a recorded meeting again (`EARSHOT_REPLAY`, see
[Core: audio](core-audio.md)). `Companion` is the task detector, created even when detection is off: then it
answers `null` and does nothing (see [The companion](#the-companion-companion-meetingcompanioncs)).

Note the **factories** (`Func<IAudioRecorder>`, `Func<ITranscriber>`): the engine makes a new recorder per
meeting and a new transcriber per transcription, so each one is disposed (and its native resources freed)
when done. The tests pass fakes through the same parameters (`FakeRecorder`, `ScriptedTranscriber`), plus a
`TimeProvider` to fake the clock.

### Constants

| Name | Value | Why |
|---|---|---|
| `RetryDelay` | 30 s | Wait before trying again after a failed recorder start, and before re-queuing a failed transcription. |
| `SleepGapThreshold` | 60 s | A longer gap between two polls means the computer slept or hibernated (or Earshot was frozen). |
| `LivePassInterval` | 2 min | How often the meeting being recorded is transcribed further, and the minimum recorded length before the first live pass. |

### Fields (state)

| Field | What it holds | Who writes it |
|---|---|---|
| `_options` | The shared `EarshotOptions`. Its *sections* may be swapped by `LiveConfig.Apply` while running. | Constructor; `ConfigReloader` swaps sections. |
| `_micSource` | `IMicUsageSource`: who holds the microphone now. | Constructor. |
| `_recorderFactory`, `_transcriberFactory` | Factories described above. | Constructor. |
| `_store` | `SessionStore` on `Output.ExpandedAudioDir`, fixed at construction (that is why `Output.AudioDir` is a restart-only setting). | Constructor. |
| `_transcriber` | The `SessionTranscriber` used by the worker. | Constructor. |
| `_describe` | Writes the details of a transcript. Defaults to `DescribeAsync`; tests replace it. | Constructor. |
| `_live` | The `LiveTranscription` of the meeting being recorded, or null. | Poll loop (`TranscribeWhileRecording`), `StopLive`. |
| `_liveStopping` | Task that completes when the last live transcription unloaded its Whisper model. | `StopLive`. |
| `_liveReleased` | Task that completes when the last live transcription let go of every file, its diarization window included. | `StopLive`. |
| `_time` | `TimeProvider` (system clock in production). | Constructor. |
| `_queue` | `Channel<SessionInfo>`, unbounded: the hand-off between the two halves. | `Enqueue` writes, `WorkerLoopAsync` reads. |
| `_gate` | A `System.Threading.Lock` that protects every field below. | — |
| `_recorder`, `_current`, `_micDeviceId`, `_outputDeviceId` | The recorder, the session being recorded and the microphone and output it records from. | `StartSession`, `DetachCurrent`, `FollowDevices`. |
| `_titles` | The `MeetingTitleSampler`. | Poll loop. |
| `_skipCurrentMeeting` | True after "don't record this meeting" until the app lets go of the microphone. | `DiscardCurrent`, poll loop. |
| `_lastTick`, `_lastTickElapsed` | When the previous poll ran, and how much had been recorded then (for sleep detection). | `RememberTick`. |
| `_lastStartFailure` | When a recorder last failed to start (for the 30 s retry). | `StartSession`. |
| `_state`, `_lastError` | What the status shows. | Many places, always under `_gate`. |
| `_stateDirectory` | Where `pause.json` lives (null in most tests = pause not persisted). | Constructor. |
| `_pausedUntil` | Until when recording is paused, or null. | Pause partial. |
| `_transcribingSession`, `_phase`, `_phaseStartedAt` | The meeting the worker is on, its current progress, and when its current phase began. | Queue partial. |
| `_waiting` | Sessions in the channel not yet taken by the worker (a mirror kept for the status: a `Channel` cannot be enumerated). | `Enqueue`, worker. |
| `_failed` | Sessions that failed every attempt, for the status. | `RunAsync`, `RecordFailure`, `RetryFailed`. |
| `_lastTranscript` | Path of the last transcript written. | Worker. |

> 💡 **Analogy.** The engine is a restaurant. The poll loop is the waiter at the door: it notices guests
> (meetings) arrive and leave, and pins each finished order (session) on the rail (the channel). The worker
> is the single cook: one order at a time, in order. `_waiting` is the waiter's copy of the rail so the
> manager (status) can count orders without touching the rail. The analogy stops where the cook starts
> peeking at an order that is still being eaten (live transcription).

### `Status` and `IsBusy`

```csharp
public bool IsBusy
{
    get
    {
        lock (_gate)
        {
            return _current is { Continuous: false } || _transcribingSession is not null || _waiting.Count > 0;
        }
    }
}
```

`IsBusy` answers one question for `RunCommand.UpdateLoopAsync`: *may I restart now to install an update?*
It is true while a meeting is recorded or meetings wait for / undergo transcription. A **continuous chunk
does not count**: that mode never stops recording, so it would block updates forever; the interrupted chunk
stays on disk and is resumed after the restart. Note what it does *not* count: a session waiting out its
30 s retry delay (it is in neither `_waiting` nor `_transcribingSession`), and the details step (the worker
has already called `EndTranscribing`). Both are safe for the audio (a pending session is recovered on the
next start); a restart during the details step only costs that meeting's details.

`Status` builds the `EngineStatus` under `_gate`; the queue part comes from `QueueEntries()`:

```csharp
private List<QueueEntry> QueueEntries()
{
    var entries = new List<QueueEntry>();
    if (_transcribingSession is { } current)
    {
        var phase = _phase ?? new TranscriptionProgress(TranscriptionPhase.Transcribing, 0);
        entries.Add(Entry(current, phase.Phase, phase.Value, phase.Step, phase.Steps, _phaseStartedAt));
    }

    entries.AddRange(_waiting.Select(s => Entry(s, TranscriptionPhase.Waiting, 0, 0, 0, null)));
    return entries;
    // ...
}
```

The meeting being transcribed comes first with its phase; the others follow as `Waiting`. Before the first
progress report arrives, `_phase` is null and the entry says "Transcribing, 0".

### `SaveScreenshot`

Called by the screenshot hotkey (see [CLI: screenshots](cli-screenshots.md)) with a PNG and the window
title. Under `_gate`, if a meeting is being recorded, it asks `SessionStore.AddScreenshot` to write the image
**straight into the transcripts folder** at the current `_recorder.Elapsed` (the same clock as the
transcript's timestamps), and returns the `SessionScreenshot`; otherwise null (the hotkey then tells the user
nothing is being recorded).

### `RunAsync`: the whole life of the engine

```csharp
public async Task RunAsync(CancellationToken cancellationToken)
{
    Directory.CreateDirectory(_store.AudioDir);
    RecoverUnfinished();
    lock (_gate)
    {
        _failed.AddRange(_store.FindFailed());
    }

    // The worker must finish its current step even when stopping, so it gets its own token
    // that is cancelled only after recording is finalized.
    var worker = Task.Run(() => WorkerLoopAsync(cancellationToken), CancellationToken.None);

    SetState(EngineState.Listening);
    ApplySavedPause();
    Log.Info($"Engine started in {_options.Trigger.Mode} mode.");

    try
    {
        if (_options.Trigger.Mode == TriggerMode.Continuous)
        {
            await ContinuousLoopAsync(cancellationToken);
        }
        else
        {
            await MicActivityLoopAsync(cancellationToken);
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
    }
    finally
    {
        EndSession(discardIfShort: false);
        _queue.Writer.TryComplete();
        SetState(EngineState.Stopped);
    }

    try
    {
        await worker;
    }
    catch (OperationCanceledException)
    {
    }

    await StopLive();
    Log.Info("Engine stopped.");
}
```

Line by line:

1. `Directory.CreateDirectory(_store.AudioDir)` — the recordings folder must exist before anything is saved.
2. `RecoverUnfinished()` — sessions left `Recording`, `Pending` or `Transcribing` by an earlier run go back
   into the queue **before** the loop starts (see [the queue](#the-transcription-queue-recordingenginequeuecs)).
3. `_failed.AddRange(_store.FindFailed())` — failed sessions from earlier runs appear in the status at once,
   so the tray can offer "Retry failed transcriptions (N)".
4. `Task.Run(() => WorkerLoopAsync(cancellationToken), CancellationToken.None)` — the consumer starts on the
   thread pool. `CancellationToken.None` for `Task.Run` means "start it even if cancellation was already
   requested": the worker must always run, because it decides itself what to do with the token.
5. `SetState(Listening)` then `ApplySavedPause()` — a pause saved by an earlier run (or by `earshot pause`
   while Earshot was closed) is applied before the first poll, so Earshot never starts recording by surprise
   after an update.
6. The loop: `ContinuousLoopAsync` or `MicActivityLoopAsync`. `Trigger.Mode` is read once: changing it needs
   a restart (`LiveConfig.RestartOnly`).
7. `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` — the normal way
   out: `PeriodicTimer.WaitForNextTickAsync` throws when the token is cancelled. The `when` filter makes any
   *other* cancellation (a bug) still crash loudly.
8. `finally`: `EndSession(discardIfShort: false)` finalizes the meeting being recorded (never discarded at
   shutdown: it may be a real meeting that was cut by a reboot) and queues it. Then
   `_queue.Writer.TryComplete()` tells the worker no more items will come. **Order matters**: the session is
   queued before the channel is completed, so the write succeeds; the worker will see it, notice the
   cancellation and leave it `Pending` on disk for the next start.
9. `await worker` — wait for the worker to finish its current step (a cancelled transcription marks the
   session `Pending` again, see `SessionTranscriber`).
10. `await StopLive()` — unload the live Whisper model, if any.

The `ConsoleWindow.OnClose` handler in `RunCommand` gives this sequence 4 seconds when Windows closes the
console or logs off, which is enough to stop the recorder and save `session.json`.

### `MicActivityLoopAsync`: the poll loop

```csharp
private async Task MicActivityLoopAsync(CancellationToken cancellationToken)
{
    var tracker = new MicActivityTracker(
        _options.Trigger.IgnoredApps,
        _options.Trigger.OnlyApps,
        TimeSpan.FromSeconds(_options.Trigger.GraceSeconds),
        Environment.ProcessPath,
        TimeSpan.FromSeconds(_options.Trigger.StartSeconds));

    var trigger = _options.Trigger;
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
    do
    {
        if (!ReferenceEquals(trigger, _options.Trigger))
        {
            // The configuration was reloaded: apply the new app filters and grace period.
            trigger = _options.Trigger;
            tracker.Configure(trigger.IgnoredApps, trigger.OnlyApps, TimeSpan.FromSeconds(trigger.GraceSeconds), TimeSpan.FromSeconds(trigger.StartSeconds));
        }

        var now = _time.GetLocalNow();
        EndSessionAfterSleep(now);
        EndPauseWhenDue(now);
        var change = tracker.Update(now, _micSource.GetActive());
        if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
        {
            _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
        }

        switch (change)
        {
            case MicActivityEvent.Started:
                Log.Info(EngineEvents.SessionStarting(tracker.CurrentApp));
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.Ended:
                Log.Info("Microphone released. Ending session.");
                EndSession(discardIfShort: true);
                break;
            case MicActivityEvent.Switched:
                Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
                EndSession(discardIfShort: true);
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
                // A previous start failed (e.g. device busy): try again.
                StartMeetingSession(tracker);
                break;
            case MicActivityEvent.None:
                FollowDevices(tracker.CurrentDeviceId, AppOutput(tracker));
                break;
        }

        SampleTitle(now, tracker.CurrentUsage);
        TranscribeWhileRecording();

        RememberTick(now);
    }
    while (await timer.WaitForNextTickAsync(cancellationToken));
}
```

Line by line:

- **The tracker** is built from the trigger settings and `Environment.ProcessPath` (so Earshot never
  records itself). It is owned by this loop only, so it needs no lock.
- **`PeriodicTimer(..., _time)`**: a timer that ticks every `PollSeconds`. The `TimeProvider` overload lets
  tests control time. `do { } while (await timer.WaitForNextTickAsync(...))` runs the body once right away,
  then once per tick. `PeriodicTimer` never overlaps ticks: if a body takes longer than the period, the next
  tick fires once when it ends (ticks are not queued up).
- **Live reload**: `LiveConfig.Apply` replaces the *whole* `Trigger` object when a live trigger setting
  changes. `ReferenceEquals(trigger, _options.Trigger)` is a cheap way to notice "the section was swapped";
  the tracker is then reconfigured. `PollSeconds` itself is not re-read (the timer was already built), which
  is why it is restart-only.
- **`now`** is read once per tick and passed everywhere, so every decision in a tick uses the same instant.
- **`EndSessionAfterSleep(now)` comes first**: if the computer just woke up, the meeting must be cut at the
  sleep *before* anything else looks at it (see [sleep](#sleep-and-hibernation)).
- **`EndPauseWhenDue(now)`**: a timed pause that is over resumes here.
- **`tracker.Update(now, _micSource.GetActive())`** returns one `MicActivityEvent`. The tracker applies
  `IgnoredApps` / `OnlyApps`, `StartSeconds` and `GraceSeconds`; the engine only reacts.
- **`_skipCurrentMeeting = false`** on `Ended` or `Switched`: "don't record this meeting" lasts exactly as long
  as the meeting.
- **`Started`** → log (with the exact text the dashboard colours, see `EngineEvents`) and start a session.
- **`Ended`** → end the session; `discardIfShort: true` because a 10-second microphone use is not a meeting.
- **`Switched`** → the hand-off between meetings (next section).
- **`None` while the tracker is active and nothing is recorded, and the last failure was 30 s ago or more**
  → start (again). This one `case` covers three situations: a recorder that failed to start (device busy)
  is retried every 30 s; after a sleep cut, the call that is still going gets a new session; after a pause
  ends or "resume", the meeting still holding the microphone is recorded again. (`_lastStartFailure` starts
  at `DateTimeOffset.MinValue`, so the condition is true unless a start actually failed recently.)
- **Any other `None`** → `FollowDevices`: the meeting app may have moved to another microphone or (with
  `Audio.FollowAppOutput` on) output.
- After the switch: `SampleTitle` (meeting name), `TranscribeWhileRecording` (live pass), `RememberTick`
  (for the next sleep check).

### The hand-off between meetings (`Switched`)

Before commit `e4925b2`, when you left a browser meeting and joined a Teams one while the browser still
held the microphone for a few seconds, the second meeting was *appended* to the first transcript. Now the
tracker reports `Switched` when "the app that started the session let go of the mic while another one holds
it" for `GraceSeconds`, and the engine closes one session and opens another in the same tick:

```mermaid
sequenceDiagram
    participant Mic as IMicUsageSource
    participant Loop as Poll loop
    participant T as MicActivityTracker
    participant Rec as IAudioRecorder
    participant Q as Channel
    Mic->>Loop: [chrome, ms-teams]
    Loop->>T: Update
    T-->>Loop: None (chrome session goes on)
    Note over Mic: chrome lets go, Teams keeps the mic
    Mic->>Loop: [ms-teams] (for GraceSeconds)
    Loop->>T: Update
    T-->>Loop: Switched (CurrentApp = ms-teams)
    Loop->>Loop: _skipCurrentMeeting = false
    Loop->>Rec: Stop + Dispose (DetachCurrent)
    Loop->>Q: chrome session (unless shorter than MinSessionSeconds)
    Loop->>Rec: new recorder, Start(dir, Teams' mic)
    Note over Loop: State stays Recording, new session id
```

Test: `RecordingEngineLifecycleTests.Switching_from_one_meeting_app_to_another_writes_two_transcripts`.

### `ContinuousLoopAsync`

```csharp
private async Task ContinuousLoopAsync(CancellationToken cancellationToken)
{
    var chunk = TimeSpan.FromMinutes(_options.Trigger.ChunkMinutes);
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _time);
    do
    {
        var now = _time.GetLocalNow();
        EndSessionAfterSleep(now);
        EndPauseWhenDue(now);
        if (_current is null && now - _lastStartFailure >= RetryDelay)
        {
            StartSession("continuous", continuous: true);
        }
        else if (_current is not null && _recorder is { } recorder && recorder.Elapsed >= chunk)
        {
            EndSession(discardIfShort: false);
            StartSession("continuous", continuous: true);
        }

        TranscribeWhileRecording();
        RememberTick(now);
    }
    while (await timer.WaitForNextTickAsync(cancellationToken));
}
```

`Trigger.Mode = Continuous` ignores the microphone and records all the time, in chunks of `ChunkMinutes`
(15 by default), checking every second. A chunk is never discarded as short (`discardIfShort: false`), and
the app is called `"continuous"`. A chunk with no speech writes no file, because the worker passes
`writeWhenEmpty: !session.Continuous` (see `SessionTranscriber`). `_current` is read here without the lock:
only this loop sets it in this mode, and the tray can only clear it, so the worst case is one extra tick.

### `StartSession`

```csharp
private void StartSession(string app, bool continuous, string? micDeviceId = null, string? outputDeviceId = null)
{
    lock (_gate)
    {
        if (_current is not null || _pausedUntil is not null || _skipCurrentMeeting)
        {
            return;
        }

        SessionInfo? session = null;
        IAudioRecorder? recorder = null;
        try
        {
            session = _store.Create(app, _time.GetLocalNow(), continuous);
            recorder = _recorderFactory();
            var tracks = recorder.Start(session.Directory, micDeviceId, outputDeviceId);
            session.Tracks.AddRange(tracks.Select(t => new SessionTrack(t.Kind, t.FileName)));
            _store.Save(session);
            _current = session;
            _recorder = recorder;
            _micDeviceId = micDeviceId;
            _outputDeviceId = outputDeviceId;
            _titles.Reset();
            _state = EngineState.Recording;
            _lastError = null;
        }
        catch (Exception ex)
        {
            recorder?.Dispose();
            if (session is not null)
            {
                SessionStore.Delete(session);
            }

            _lastStartFailure = _time.GetLocalNow();
            _lastError = $"Could not start recording: {ex.Message}";
            Log.Error("Could not start recording.", ex);
        }
    }
}
```

- The **guard** is the one place that enforces "never record while paused, while one is already being
  recorded, or while the user said not to record this meeting". Every start path goes through it
  (`StartMeetingSession` is a one-line wrapper that passes the tracker's app, microphone and output ids; the
  output through `AppOutput`, below).
- `_store.Create` makes the folder (`20261205-140000-ms-teams`) and saves `session.json` with status
  `Recording` **before** the recorder starts, so a crash during the start leaves a recoverable session.
- `recorder.Start` returns the track files it will write (`me.wav`, and `others.wav` unless system audio is
  off or the loopback is missing); they are saved in the session.
- On any failure the half-made session is deleted, the recorder disposed, and `_lastStartFailure` arms the
  30 s retry. `_lastError` shows in the dashboard and tray. Test:
  `RecordingEngineLifecycleTests.Recorder_failures_are_reported_without_crashing`.

### `FollowDevices`

```csharp
private void FollowDevices(string? micDeviceId, string? outputDeviceId)
{
    lock (_gate)
    {
        if (_recorder is null)
        {
            return;
        }

        if (micDeviceId is not null && !string.Equals(_micDeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _micDeviceId = micDeviceId;
            try
            {
                _recorder.SwitchMicrophone(micDeviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new microphone.", ex);
            }
        }

        if (outputDeviceId is not null && !string.Equals(_outputDeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            _outputDeviceId = outputDeviceId;
            try
            {
                _recorder.SwitchOutput(outputDeviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new output.", ex);
            }
        }
    }
}
```

When the meeting app moves to another microphone (a headset plugged in) or plays on another output (the user
picks the headset in Teams), the tracker reports its new device id (`CurrentDeviceId`, `CurrentOutputDeviceId`).
The output reaches `FollowDevices` (and `StartSession`) only through `AppOutput`:

```csharp
private string? AppOutput(MicActivityTracker tracker) =>
    _options.Audio.FollowAppOutput ? tracker.CurrentOutputDeviceId : null;
```

It is read on every poll, so turning `Audio.FollowAppOutput` on or off applies from then on; null records the
Windows default output, as always (off by default).
Each one is handled on its own: if it is known and differs from `_micDeviceId` / `_outputDeviceId`
(case-insensitive), the engine calls `_recorder.SwitchMicrophone` / `_recorder.SwitchOutput` inside the same
session (microphone following: commit `0d850aa`). A failure is only logged: the meeting goes on with the old
device. Tests: `RecordingEngineMicrophoneTests` (`Follows_the_meeting_app_to_another_microphone_without_a_new_session`,
`Follows_the_meeting_app_to_another_output_without_a_new_session` with the option on,
`By_default_the_other_participants_come_from_the_Windows_default_output_as_always` with it off).

### `SampleTitle`

```csharp
private void SampleTitle(DateTimeOffset now, MicUsage? app)
{
    if (_titles.Read(now, app) is not { } titles)
    {
        return;
    }

    lock (_gate)
    {
        if (_current is not { } session || titles.Count == 0)
        {
            return;
        }

        var best = _titles.Add(titles);
        if (best != session.Title)
        {
            session.Title = best;
            _store.Save(session);
            Log.Info($"Meeting name from the {app!.AppName} window: {best}.");
        }
    }
}
```

`_titles.Read` runs **outside** the lock: reading window titles calls Win32 and may be slow; the lock is
held only to update the session. The best name is saved in `session.json` at once, so a crash keeps it.
How titles are recognized (Teams, Meet, browser tabs) is in [Core: detection](core-detection.md).

### `TranscribeWhileRecording`: the live pass

```csharp
private void TranscribeWhileRecording()
{
    lock (_gate)
    {
        if (!_options.Transcription.Enabled || _current is null || _transcribingSession is not null || _waiting.Count > 0)
        {
            return;
        }

        var session = _current;
        var pace = CompanionPace(session);
        var recorded = _recorder?.Elapsed ?? TimeSpan.Zero;
        if ((pace is null && !_options.Transcription.WhileRecording) || recorded < (pace?.FirstPass ?? LivePassInterval))
        {
            return;
        }

        var live = _live ??= new LiveTranscription(
            session,
            _transcriberFactory,
            _transcriber.CreateLiveDiarizer,
            () => _transcriber.DiarizationPaths(session),
            Companion is null ? null : kind => kind == Audio.TrackKind.Me ? _options.Output.MeLabel : _options.Output.OthersLabel,
            Companion is null ? null : OnLivePass);
        var interval = pace?.Interval ?? LivePassInterval;
        if (live.LastPass is not { } last || recorded - last >= interval)
        {
            // The speakers are told apart at the usual pace whatever the pace of the passes (it runs on the processor).
            var diarize = live.LastDiarization is not { } told || recorded - told >= LivePassInterval;
            live.TryStartPass(recorded, pace?.Margin, diarize);
        }
    }
}
```

Conditions to run a pass (commit `8679dc9`, refined by `e3d025d`):

- transcription is on (record-only mode must never load Whisper);
- a meeting is being recorded;
- **nothing else is being transcribed or waiting**: only one Whisper model is loaded at a time (VRAM is
  limited), and finished meetings have priority;
- `WhileRecording` is on, **or** the companion asked for a pace (task detection needs the live passes even
  when the user turned them off);
- at least `LivePassInterval` (2 min) was recorded, or the companion's `FirstPass`: a short meeting is cheaper
  to transcribe at the end.

`_live ??=` creates the `LiveTranscription` lazily, once per meeting (it is reset to null by `StopLive`).
The first pass runs at once (`LastPass` is null); the next ones every 2 minutes of *recorded* time, or every
`pace.Interval`. With a pace, each pass leaves out only `pace.Margin` at the end of the tracks instead of 30 s.
Diarization keeps its own 2-minute rhythm: a pass diarizes only when `LastDiarization` is 2 minutes old.
With a companion, the live transcription also gets the labels of the two tracks and `OnLivePass` (see below).
`TryStartPass` returns immediately: the pass runs on the thread pool, so the poll loop never waits for
Whisper.

### The companion (`Companion`, `MeetingCompanion.cs`)

`public IMeetingCompanion? Companion { get; init; }`, set once by `RunCommand` (the `TaskDetector`).
[`MeetingCompanion.cs`](../../../../src/Earshot.Core/Pipeline/MeetingCompanion.cs) holds three types:

| Type | What it is |
|---|---|
| `IMeetingCompanion` | `Pace(session)`, `OnLivePass(session, transcript)`, `OnRecordingEnded(session, discarded)`, `OnTranscribedAsync(session, transcriptPath, token)`. |
| `LivePace(Interval, FirstPass, Margin)` | How the companion wants the meeting transcribed while it goes on: a pass every `Interval`, the first once `FirstPass` is recorded, leaving out only `Margin`. Task detection answers `LivePace(15 s, 15 s, 3 s)` by default (`TaskDetection.IntervalSeconds`, `TaskDetection.FastMargin`). |
| `LiveTranscript(Covered, Segments)` | What a live pass transcribed so far: how far, and the lines of both tracks merged. `LiveTranscript.Empty` before the first pass. |

Each call is wrapped so that the companion can never stop the recording or the transcription:

| Engine moment | Call | On failure |
|---|---|---|
| Each poll, in `TranscribeWhileRecording` | `CompanionPace(session)` → `Companion?.Pace(session)` | Logged ("Live transcription pace unavailable"); `null`, so the engine's own pace. |
| A live pass ended (worker thread) | `LiveTranscription` calls `OnLivePass` → `Companion?.OnLivePass` | Logged by `LiveTranscription.Notify`. |
| Recording stopped: `Finish` (kept or too short) and `DiscardCurrentSession` | `TellRecordingEnded(session, discarded)` | Logged ("Could not tell that … ended"). |
| Transcript written, in `WorkerLoopAsync` | `_ = TellTranscribedAsync(companion, session, written, token)`, **not awaited** | Logged ("Could not finish following …"); cancellation ignored. |

The fast pace changes only *when* chunks are transcribed; the final transcript is the same. What the detector
does with these calls is in [Core: task detection](core-task-detection.md).

### `StopLive`, `ReleaseLive`, `WaitForLive`

```csharp
private Task StopLive()
{
    lock (_gate)
    {
        if (_live is { } live)
        {
            _live = null;
            _liveStopping = Task.Run(live.StopAsync);
            _liveReleased = _liveStopping.ContinueWith(_ => live.Diarizing, TaskScheduler.Default).Unwrap();
        }

        return _liveStopping;
    }
}
```

Two tasks, because a live transcription holds two kinds of resources (commit `5ca507b`):

- `_liveStopping` completes when the **Whisper pass is cancelled and the model unloaded**. The worker awaits
  it before the final transcription (one model at a time).
- `_liveReleased` completes when, in addition, the **diarization window** that may be running has finished.
  A window cannot be cancelled (sherpa-onnx has no cancellation point), so it is left to finish; the final
  diarization waits for it and reuses its cached result. `ContinueWith(...).Unwrap()` turns "a task that
  returns the `Diarizing` task" into one task that completes when `Diarizing` does.

`ReleaseLive()` returns both. `WaitForLive(task, timeout)` blocks (30 s by default) and swallows the
`AggregateException` a faulted task would throw: waiting is a courtesy, never a reason to fail.

| Caller | Waits for | Why |
|---|---|---|
| `EndSession(discardIfShort: true)` | `Stopped` (30 s) | The meeting may be deleted as too short: Whisper must let go of its files first. |
| `EndSessionAt` (sleep, `Trigger.CutAfterRelease`) | `Stopped` (30 s) | As above. The tracks are cut later, in the queue. |
| `DiscardCurrentSession` | `Stopped`, then deletes again after `Released` | The files are deleted now; a window still being diarized keeps the track open and then saves its cache, so the folder is deleted once more when it ends. |
| `TranscribeQueuedAsync` | `StopLive()` (await) | One Whisper model at a time. |
| `TranscribeQueuedAsync`, a session with `CutTo` | `Released` (3 min, await) | Cutting the tracks needs them to itself, so it also waits for a diarization window (`WaitForTracksAsync`). |

> ⚠️ **Watch out.** The first three waits are synchronous (`Task.Wait`) and happen on the poll loop's thread, so
> they are short. The long one (a diarization window, up to 3 minutes) is in the queue: the next meeting is
> noticed meanwhile (test `The_next_meeting_is_recorded_while_the_one_before_waits_to_be_cut`).

### Sleep and hibernation

When Windows sleeps, the process is frozen. The recorder's clock, though, is based on wall time, so on wake-up
it **pads the tracks with silence for the whole pause**, and the meeting would end at wake-up time (or the
next morning). Commit `d6fa32d` fixed that with three methods:

```csharp
private void RememberTick(DateTimeOffset now)
{
    lock (_gate)
    {
        _lastTick = now;
        _lastTickElapsed = _recorder?.Elapsed ?? TimeSpan.Zero;
    }
}

private void EndSessionAfterSleep(DateTimeOffset now)
{
    DateTimeOffset lastTick;
    TimeSpan recorded;
    lock (_gate)
    {
        if (_lastTick is not { } last || now - last < SleepGapThreshold || _current is null)
        {
            return;
        }

        lastTick = last;
        recorded = _lastTickElapsed;
    }

    Log.Info($"No check for {(now - lastTick).TotalMinutes:0.#} min (the computer slept or Earshot was paused): the meeting ends at {lastTick:HH:mm:ss}; if the microphone is still in use, a new one starts now.");
    EndSessionAt(lastTick, recorded);
}
```

- At the end of every tick, `RememberTick` saves the time and how much was recorded.
- At the start of the next tick, if more than 60 s passed (a normal gap is 2 s), the computer slept. The
  meeting **ends at the last tick**, and its tracks are **cut to the length recorded then**.

```csharp
private void EndSessionAt(DateTimeOffset endedAt, TimeSpan recorded)
{
    if (DetachCurrent() is not { } session)
    {
        return;
    }

    session.EndedAt = endedAt;
    session.CutTo = recorded;
    var (stopped, _) = ReleaseLive();

    // The meeting may be deleted: let the live transcription let go of its files first.
    WaitForLive(stopped);
    Finish(session, discardIfShort: true);
}
```

The same tick then calls `tracker.Update`: the meeting app still holds the microphone, the tracker says
`None`, `_current` is now null, and the "start again" case opens a new session. The README describes the
result ("a new one starts on wake-up if the call is still going").

```mermaid
sequenceDiagram
    participant Loop as Poll loop
    participant Rec as Recorder
    participant Disk as Session folder
    Loop->>Loop: tick at 14:20:00, RememberTick(recorded 20:00)
    Note over Loop,Rec: Lid closed 45 min: process frozen
    Loop->>Loop: tick at 15:05:02: gap > 60 s
    Loop->>Rec: DetachCurrent (Stop, Dispose)
    Loop->>Disk: EndedAt = 14:20:00, CutTo = 20:00 (the queue cuts the tracks)
    Loop->>Loop: Finish -> queue for transcription
    Loop->>Loop: tracker.Update: app still holds mic, None
    Loop->>Rec: StartSession: new meeting from 15:05:02
```

*(Times are illustrative.)* Test: `RecordingEnginePauseTests.Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it`
uses a `JumpingTime` clock whose `Offset` jumps 45 minutes.

### Ending a meeting: `EndSession`, `DetachCurrent`, `Finish`

```csharp
private void EndSession(bool discardIfShort)
{
    if (DetachCurrent() is not { } session)
    {
        return;
    }

    session.EndedAt = _time.GetLocalNow();
    var (stopped, _) = ReleaseLive();
    if (discardIfShort && !stopped.IsCompleted)
    {
        // The meeting may be deleted: let the live transcription let go of its files first.
        WaitForLive(stopped);
    }

    Finish(session, discardIfShort);
}
```

`DetachCurrent` is the **only** place that takes the session away from the engine, under `_gate`. It stops
the recorder (an error is logged, never thrown), always disposes it (`finally`), clears `_recorder`,
`_current`, `_micDeviceId`, `_outputDeviceId`, and moves the state from `Recording` back to `Listening` (but
leaves `Paused` alone). Because it is atomic, two callers racing (the poll loop ending a meeting while the tray discards it)
cannot both get the session: the second one gets null and does nothing.

`Finish` decides the session's fate:

```csharp
private void Finish(SessionInfo session, bool discardIfShort)
{
    if (discardIfShort && session.Screenshots.Count == 0 && session.Duration < TimeSpan.FromSeconds(_options.Trigger.MinSessionSeconds))
    {
        Log.Info($"Session {session.Id} lasted {session.Duration.TotalSeconds:0}s (< {_options.Trigger.MinSessionSeconds}s): discarded.");
        TellRecordingEnded(session, discarded: true);
        SessionStore.Delete(session);
        return;
    }

    TellRecordingEnded(session, discarded: false);
    RequeuePending(session);
}
```

A session shorter than `MinSessionSeconds` (60 s) is deleted, **unless it has screenshots**: the user asked
for them, so it is a meeting (commit `98a8412`). Everything else is marked `Pending`, saved and queued.
Either way the companion is told first (`TellRecordingEnded`, see [The companion](#the-companion-companion-meetingcompanioncs)).

```mermaid
sequenceDiagram
    participant Loop as Poll loop
    participant Eng as RecordingEngine
    participant Live as LiveTranscription
    participant Store as SessionStore
    participant W as Worker
    participant ST as SessionTranscriber
    Loop->>Eng: tracker says Ended
    Eng->>Eng: DetachCurrent (recorder stopped)
    Eng->>Live: StopLive (cancel pass, unload model)
    Eng->>Eng: Finish: long enough?
    Eng->>Store: Status = Pending, Save
    Eng->>W: Channel.TryWrite(session)
    W->>Eng: BeginTranscribing
    W->>Live: await StopLive (already stopped)
    W->>ST: TranscribeAsync(progress)
    ST->>Store: Transcribing, Attempts++
    ST-->>W: transcript path (Done)
    W->>W: TranscriptWritten event, SessionHook (not awaited)
    W->>W: details (if Details.Generate)
```

### Discarding: `DiscardCurrent` and `DiscardCurrentSession`

"Don't record this meeting" (tray, `earshot skip`, the app) calls `DiscardCurrent`:

```csharp
public bool DiscardCurrent()
{
    lock (_gate)
    {
        if (_current is null)
        {
            return false;
        }

        if (!_current.Continuous)
        {
            _skipCurrentMeeting = true;
        }
    }

    DiscardCurrentSession();
    return true;
}
```

- `_skipCurrentMeeting = true` blocks `StartSession` until the tracker says the meeting ended or switched;
  otherwise the "start again" case would restart the recording 2 seconds later, since the app still holds
  the microphone. In continuous mode there is no "meeting" to skip, so the next chunk starts at once.
- `DiscardCurrentSession` detaches, waits for Whisper to let go, tells the companion
  (`TellRecordingEnded(session, discarded: true)`: task detection forgets the meeting), deletes the screenshots (they already live
  in the transcripts folder) and the empty reserved folder (`DeleteScreenshots`), then the session folder,
  and schedules a second delete after a running diarization window (which would otherwise recreate its cache
  file in the folder).

The return value (`false` when nothing was recorded) lets `earshot skip` say "nothing to skip". Test:
`RecordingEnginePauseTests.Discarding_deletes_the_meeting_and_records_nothing_until_the_next_one`.

### The pause (`RecordingEngine.Pause.cs`)

Commit `f13cf13` added "Pause recording for 1 hour" to the tray and `earshot pause` / `resume`.

```csharp
public void Pause(TimeSpan duration) => PauseUntil(_time.GetLocalNow() + duration, save: true);

private void PauseUntil(DateTimeOffset until, bool save)
{
    lock (_gate)
    {
        _pausedUntil = until;
    }

    EndSession(discardIfShort: true);
    SetState(EngineState.Paused);
    if (save)
    {
        SavePause();
    }

    Log.Info($"Recording paused until {until:HH:mm}.");
}
```

1. `_pausedUntil` is set **first**, under the lock: from this moment `StartSession` refuses to start, so the
   poll loop cannot slip a new session in between the next two lines.
2. The meeting being recorded ends normally and **is transcribed** (unless shorter than `MinSessionSeconds`
   without screenshots, like any meeting that ends).
3. State `Paused`; `pause.json` saved (`SavePause` writes `_pausedUntil`, or deletes the file when null).

`Resume()` clears `_pausedUntil`, moves `Paused` to `Listening`, saves (deletes `pause.json`). The next poll
starts recording the meeting that still holds the microphone, through the "start again" case.
`EndPauseWhenDue(now)` calls `Resume()` when the time is up.

**Across processes and restarts**, the source of truth is `pause.json`:

```csharp
public void ApplySavedPause()
{
    if (_stateDirectory is null)
    {
        return;
    }

    var until = PauseState.Read(_stateDirectory);
    if (until is { } value && value > _time.GetLocalNow())
    {
        DateTimeOffset? current;
        lock (_gate)
        {
            current = _pausedUntil;
        }

        if (current != value)
        {
            PauseUntil(value, save: false);
        }
    }
    else
    {
        Resume();
        PauseState.Clear(_stateDirectory);
    }
}
```

It runs at start (`RunAsync`) and each time another process signals the "pause reload" named event
(`EngineControl.ListenForPauseReload(engine.ApplySavedPause)` in `RunCommand`). `earshot pause` and the
app's `EngineClient.Pause` write `pause.json` and then signal; `earshot resume` deletes it and signals. A
future date in the file means "be paused until then" (`save: false`: the file already says so); a missing or
past date means "resume" (and a stale file is removed). Test:
`RecordingEnginePauseTests.Pausing_keeps_what_was_recorded_and_records_nothing_until_resumed` restarts a
second engine on the same state folder and checks it stays paused.

### The transcription queue (`RecordingEngine.Queue.cs`)

> 📖 [Producer-consumer queue](../08-concepts/producer-consumer-queue.md) explains `Channel<T>` from zero.

#### `RecoverUnfinished` and `LastWrite`

```csharp
private void RecoverUnfinished()
{
    foreach (var session in _store.FindUnfinished())
    {
        if (session.Status == SessionStatus.Transcribing && session.Attempts >= SessionStore.MaxAttempts)
        {
            // Earshot died while transcribing it, every time: stop retrying at each start (a crash loop),
            // keep the audio, and let the user retry it.
            session.Status = SessionStatus.Failed;
            session.Error ??= "Earshot stopped while transcribing this meeting.";
            _store.Save(session);
            Log.Warning($"Session {session.Id} was interrupted during transcription {session.Attempts} times: marked as failed.");
            continue;
        }

        if (session.Status == SessionStatus.Recording)
        {
            // The process died mid-recording: the audio up to that point is on disk.
            session.EndedAt ??= LastWrite(session);
        }

        Log.Info($"Resuming unfinished session {session.Id}.");
        RequeuePending(session);
    }
}
```

- `FindUnfinished` returns sessions in `Recording`, `Pending` or `Transcribing`, oldest first.
- **The crash-loop guard** (commit `1faac82`): a session found in `Transcribing` means Earshot died *while
  transcribing it*. `Attempts` was incremented at the start of that attempt and never decremented, so a
  crash counts as an attempt. After 3 such deaths the session is marked `Failed` instead of being retried at
  every start (a corrupt track that crashes the native Whisper library would otherwise crash Earshot forever).
- A session still `Recording` means Earshot died mid-meeting: the WAVs are on disk (they are written
  crash-safe, see [Core: audio](core-audio.md)), and the end time is taken from the newest WAV's last-write
  time (`LastWrite`), or the start time if there is none.

#### `RequeuePending` and `Enqueue`

```csharp
private void RequeuePending(SessionInfo session)
{
    session.Status = SessionStatus.Pending;
    _store.Save(session);
    Enqueue(session);
}

private void Enqueue(SessionInfo session)
{
    lock (_gate)
    {
        _waiting.Add(session);
    }

    if (!_queue.Writer.TryWrite(session))
    {
        lock (_gate)
        {
            _waiting.Remove(session);
        }
    }
}
```

**Save first, queue second**: if Earshot dies right after, the session is `Pending` on disk and recovered.
`_waiting` is added *before* `TryWrite` so the worker (which removes from `_waiting` when it takes an item)
never removes something that was not added yet. `TryWrite` on an unbounded channel only fails when the
channel was completed (shutdown); then the mirror is undone and the session simply stays `Pending` on disk.

#### `WorkerLoopAsync`

```csharp
private async Task WorkerLoopAsync(CancellationToken cancellationToken)
{
    await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
    {
        lock (_gate)
        {
            _waiting.Remove(session);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            continue; // stays Pending on disk; resumed on next start
        }

        var written = await TranscribeQueuedAsync(session, cancellationToken);
        if (written is not null && Companion is { } companion)
        {
            _ = TellTranscribedAsync(companion, session, written, cancellationToken);
        }

        if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
        {
            await WriteDetailsAsync(written, cancellationToken);
        }
    }
}
```

- `TellTranscribedAsync` runs **beside** the queue (`_ =`, never awaited): task detection's final reading of
  the transcript may call a language model, and the next meeting must not wait for it. It logs a failure and
  ignores a cancellation.

- `ReadAllAsync(CancellationToken.None)` reads until the channel is **completed and empty**; it is not tied
  to the shutdown token, so the loop ends only after `RunAsync` called `TryComplete()`.
- After shutdown, the remaining items are drained without work (`continue`): they are `Pending` on disk.
- One meeting at a time: the next item is read only after `TranscribeQueuedAsync` and the details finished.
  Details run in the same queue "so meetings are handled one at a time" (the comment on `DescribeAsync`;
  commit `db5b6a5`). By construction, the details' language model therefore never runs at the same time as
  a queued Whisper transcription (a live pass of the meeting being recorded still can). Task detection's model
  is outside the queue and may run beside both.

#### `TranscribeQueuedAsync`

```csharp
private async Task<string?> TranscribeQueuedAsync(SessionInfo session, CancellationToken cancellationToken)
{
    string? written = null;
    BeginTranscribing(session);
    try
    {
        // One model at a time: stop transcribing the meeting being recorded (it resumes afterwards).
        await StopLive();
        if (session.CutTo is not null)
        {
            await WaitForTracksAsync(cancellationToken);
        }

        var path = await _transcriber.TranscribeAsync(
            session, writeWhenEmpty: !session.Continuous, new InlineProgress<TranscriptionProgress>(OnProgress), cancellationToken);
        if (path is not null)
        {
            written = path;
            lock (_gate)
            {
                _lastTranscript = path;
            }

            TranscriptWritten?.Invoke(path);
        }

        if (path is not null || !_options.Transcription.Enabled)
        {
            _ = SessionHook.RunAsync(_options.Output.OnSessionComplete, session, path, CancellationToken.None);
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex)
    {
        RecordFailure(session, ex, cancellationToken);
    }
    finally
    {
        EndTranscribing();
    }

    return written;
}
```

- `BeginTranscribing` sets `_transcribingSession` (so `IsBusy` is true and `TranscribeWhileRecording` stays
  off) and resets the phase.
- `await StopLive()`: if the meeting being recorded *now* has a live pass, it is stopped and its model
  unloaded before the queued meeting's model is loaded. The live pass is restarted by the poll loop when the
  queue is empty again; thanks to the caches nothing done is lost.
- `writeWhenEmpty: !session.Continuous`: a real meeting always gets a file ("_No speech detected._"), a silent
  continuous chunk gets none.
- `InlineProgress` (not `Progress<T>`) so phase reports arrive in order (see
  [`InlineProgress`](#inlineprogresst)).
- `TranscriptWritten` is a C# event raised after a file is written. Only the test harness subscribes to it.
- **The hook** runs when a transcript was written, or when transcription is off (record-only: the audio was
  saved). It is *not awaited* (`_ =`): a slow command must not hold the queue. It gets
  `CancellationToken.None` so it is not cut by Earshot's shutdown either.
- `OperationCanceledException` is swallowed: shutdown. The transcriber already set the session back to
  `Pending`.
- Any other exception goes to `RecordFailure`.

#### Failures: `RecordFailure`, `RetryLaterAsync`

`SessionTranscriber` has already decided the status before throwing: `Pending` if attempts are left,
`Failed` at the third attempt (`SessionStore.MaxAttempts = 3`). The engine only reacts:

```csharp
private void RecordFailure(SessionInfo session, Exception ex, CancellationToken cancellationToken)
{
    lock (_gate)
    {
        if (session.Status == SessionStatus.Failed)
        {
            _failed.RemoveAll(s => s.Id == session.Id);
            _failed.Add(session);
            _lastError = $"Could not transcribe the meeting of {session.StartedAt:dd/MM HH:mm} ({session.App}) after {session.Attempts} attempts: {ex.Message.TrimEnd('.')}. " +
                         "Its audio is kept: retry from the tray menu or with 'earshot retry'.";
        }
        else
        {
            _lastError = $"Transcription failed for {session.Id} (attempt {session.Attempts}, trying again shortly): {ex.Message}";
        }
    }

    if (session.Status == SessionStatus.Pending)
    {
        _ = RetryLaterAsync(session, cancellationToken);
    }
}

private async Task RetryLaterAsync(SessionInfo session, CancellationToken cancellationToken)
{
    try
    {
        await Task.Delay(RetryDelay, _time, cancellationToken);
        Enqueue(session);
    }
    catch (OperationCanceledException)
    {
    }
}
```

A failed attempt is re-queued after 30 s (in the background, so the queue goes on with the next meeting).
A third failure puts the meeting in `_failed`: the tray shows a notification and "Retry failed
transcriptions (N)"; retention never deletes its audio (see [Core: retention](core-retention.md)).

#### `RetryFailed`

```csharp
public int RetryFailed()
{
    var failed = _store.FindFailed();
    lock (_gate)
    {
        _failed.Clear();
        if (failed.Count > 0)
        {
            _lastError = null;
        }
    }

    foreach (var session in failed)
    {
        session.Attempts = 0;
        session.Error = null;
        Log.Info($"Retrying the transcription of {session.Id}.");
        RequeuePending(session);
    }

    return failed.Count;
}
```

Reads failed sessions **from disk** (so ones marked failed by an earlier run are included), gives each three
fresh attempts and queues it. Called by the tray, by the IPC listener (`earshot retry` while Earshot runs) and
by the app. Test: `RecordingEngineRetryTests.Retrying_transcribes_failed_meetings_again` (also checks that
a second call returns 0).

#### Progress: `BeginTranscribing`, `OnProgress`, `EndTranscribing`

`OnProgress` stores the latest `TranscriptionProgress` and, when the **phase changes**, the time it changed
(`_phaseStartedAt`, in UTC). The dashboard estimates "time left" from how long the current phase has run and
how far it is (`QueueEntry.Remaining`). `EndTranscribing` clears all three fields in `finally`.

#### Details: `WriteDetailsAsync` and `DescribeAsync`

After a transcript, when `Details.Generate` is on, `_describe(transcriptPath, token)` runs. The default,
`DescribeAsync`, first asks `DetailsGenerator.Problem(_options)` (model missing, no API key...) and only logs
a warning if something is missing; otherwise it calls `DetailsGenerator.DescribeAllAsync` for that one
transcript. `WriteDetailsAsync` logs any failure and lets the queue go on (test:
`RecordingEngineHandOffTests.Writes_the_meetings_details_after_its_transcript_when_asked`, whose fake throws
on the second meeting). How the details are made is in [Core: details](core-details.md).

### Threads and the lock (Inside the engine)

| Code | Runs on |
|---|---|
| `MicActivityLoopAsync` / `ContinuousLoopAsync` | A thread-pool thread, resumed after each `WaitForNextTickAsync`. Never two ticks at once. |
| `WorkerLoopAsync` | Another thread-pool flow (`Task.Run`). |
| `LiveTranscription` passes and diarization | Their own `Task.Run`s. |
| `Companion.OnLivePass`, `TellTranscribedAsync` | The live pass's thread (the companion starts its own task and returns); a flow beside the worker, never awaited. |
| `Companion.Pace`, `TellRecordingEnded` | The poll loop (`Pace` under `_gate`, so it must be quick), or whoever discards the meeting. |
| `Pause`, `DiscardCurrent`, `RetryFailed`, `SaveScreenshot` | Whatever thread calls them: the tray's `Task.Run`, an IPC listener thread, the hotkey thread. |
| `Status`, `IsBusy` | The status publisher (every second) and the update loop. |

All shared fields are read and written under `_gate` (a .NET 9+ `System.Threading.Lock`; `lock (_gate)`
on it compiles to its efficient `EnterScope`). Slow work (Win32 window reads, Whisper, file deletion of a
discarded meeting) is done **outside** the lock, so the status never freezes for long. The lock is never
held while awaiting (C# forbids `await` inside `lock`).

## `SessionStatus` (enum), `SessionInfo`, `SessionTrack`, `SessionScreenshot`

[`SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs).

`SessionStatus`: `Recording`, `Pending`, `Transcribing`, `Done`, `Failed` (diagram above). It is
serialized as a string (`[JsonConverter(typeof(JsonStringEnumConverter<SessionStatus>))]`) so the file
stays readable and reordering the enum never corrupts old files.

`SessionInfo` is one recording, saved as `session.json` in its folder. A file looks like this (shape from
the code, values *illustrative*; property names are PascalCase because `ConfigStore.JsonOptions` has no
naming policy):

```json
{
  "Id": "20261205-140000-ms-teams",
  "App": "ms-teams",
  "Title": "Sprint Review",
  "StartedAt": "2026-12-05T14:00:00-03:00",
  "EndedAt": "2026-12-05T14:42:10-03:00",
  "CutTo": null,
  "Status": "Done",
  "Attempts": 1,
  "Continuous": false,
  "Tracks": [
    { "Kind": "Me", "FileName": "me.wav" },
    { "Kind": "Others", "FileName": "others.wav" }
  ],
  "Screenshots": [],
  "OutputBase": null,
  "TranscriptPath": "C:\\Users\\you\\Documents\\Earshot\\Transcripts\\2026-12-05\\1400-ms-teams-sprint-review.md",
  "Error": null
}
```

| Member | Notes |
|---|---|
| `Id`, `App`, `StartedAt`, `Continuous` | `init`: fixed at creation. |
| `Title` | Meeting name from the window, or null. |
| `EndedAt` | Null while recording. |
| `CutTo` | How much of the tracks is the meeting, or null (all of it). Saved, so a meeting is cut even when Earshot restarts before transcribing it. |
| `Status`, `Attempts`, `Error` | Queue state. |
| `Tracks` | `SessionTrack(Kind, FileName)`: `TrackKind.Me` / `Others` and the WAV name. |
| `Screenshots` | `SessionScreenshot(Offset, FileName, Window)`. |
| `OutputBase` | The transcript path *without extension*, reserved by the first screenshot (see `SessionStore.AddScreenshot`). |
| `TranscriptPath` | Where the transcript was written. |
| `Directory` | `[JsonIgnore]`: set when loaded, so moving the folder (`recordings move`) needs no rewrite. |
| `Duration` | `[JsonIgnore]`: `(EndedAt ?? Now) - StartedAt` — grows while recording. Used for the "too short" check. |
| `RecordedLength` | `[JsonIgnore]`: `(EndedAt ?? StartedAt) - StartedAt` — zero while recording (commit `37bc899`), used for queue and failed entries. |
| `TrackPath(track)` | `Path.Combine(Directory, track.FileName)` (commit `ced072a`: "a session says where each of its tracks is"). |

`SessionScreenshot.FullPath(session)` handles history: since commit `98a8412` the `FileName` is a full path
in the transcripts folder; sessions recorded by 0.1.10 had a name relative to the session folder, and
`Path.IsPathRooted` tells them apart (test `SessionStoreTests.Screenshots_saved_by_0_1_10_are_relative_to_the_session`).

## `SessionStore`

The folder of all sessions (`Output.AudioDir`). Constants: `FileName = "session.json"`, `MaxAttempts = 3`.

| Method | What it does |
|---|---|
| `Create(app, startedAt, continuous)` | Id = `yyyyMMdd-HHmmss-<app>` (app through `FileNameTemplate.SanitizeSegment`), unique folder (`-2`, `-3`... on a clash), status `Recording`, saved at once. |
| `Save(session)` | `SafeFile.WriteAllTextAtomic(session.json, ...)`: a reader (or a crash) never sees half a file. See [Atomic file writes](../08-concepts/atomic-file-writes.md). |
| `AddScreenshot(...)` | First call reserves `OutputBase` with `TranscriptWriter.ReserveBasePath` (so the images go straight to `2026-12-02/1510-chrome/`), writes `00-12-34.png` (made unique), records it and saves. |
| `ScreenshotFileName(offset)` | `FormatTime(offset)` with `:` replaced by `-`: `00-12-34`. |
| `Load(directory)` | Reads `session.json`; null when missing or invalid JSON (a broken folder is ignored, not fatal). Sets `Directory`. |
| `FindUnfinished()` | `Recording`, `Pending`, `Transcribing`. |
| `FindFailed()` | `Failed`. |
| `All()` | Every loadable session, ordered by `StartedAt`. |
| `MoveAll(destination, progress)` | `earshot recordings move`: moves every folder (rename on the same drive; copy-then-delete across drives), relinks each transcript's `audio:` line (`TranscriptWriter.RelinkAudio`). |
| `Delete(session)` | Recursive delete; I/O and access errors ignored. |

## `SessionTranscriber`

[`SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs). Turns one finished
session into a transcript. Used by the engine's worker, by `earshot retry` in place, and by
`earshot record`. `SessionTranscriber.For(options, store)` builds the production one (Whisper + known voices).

Constructor parameters (a C# 12 primary constructor): options, store, the transcriber factory, and optional
diarizer, voices and embedder factories (null = the sherpa-onnx ones). Two diarizer factories exist: the
normal one and a *live* one (`background: true`, fewer CPU threads, so a call keeps its CPU).

Constants: `JoinGap = 2 s` (lines of the same speaker closer than this are merged), `TranscribeStep = 1`,
`DiarizeStep = 2`.

### `TranscribeAsync` line by line

```csharp
public async Task<string?> TranscribeAsync(SessionInfo session, bool writeWhenEmpty, IProgress<TranscriptionProgress>? progress, CancellationToken cancellationToken)
{
    session.Status = SessionStatus.Transcribing;
    session.Attempts++;
    session.Error = null;
    store.Save(session);
```

The attempt is **counted and saved before any work**. That is what makes the crash-loop guard possible.

```csharp
    try
    {
        var tracks = session.Tracks.Where(t => File.Exists(session.TrackPath(t))).ToList();
        if (session.CutTo is { } length)
        {
            CutTracks(session, tracks, length);
        }

        if (!options.Transcription.Enabled)
        {
            SaveRecordingOnly(session, tracks, progress);
            return null;
        }
```

With `CutTo` set, `CutTracks` first cuts each track to it (`WavFile.Truncate`); one that cannot be cut is logged
and transcribed whole.

Only tracks whose file exists (a missing loopback is tolerated). Record-only mode (commit `8873025`) skips
Whisper entirely: `SaveRecordingOnly` repairs the WAV headers, exports `Output.TranscriptAudio` into the
session folder as `meeting.mp3` / `meeting.me.mp3`..., deletes the WAVs when `KeepAudio` is off **and** the
export produced something, and marks the session `Done` with no transcript.

```csharp
        var steps = DiarizationTargets(tracks).Count > 0 ? DiarizeStep : TranscribeStep;
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Transcribing, 0, TranscribeStep, steps));
        var (segments, runtime) = await TranscribeTracksAsync(session, tracks, steps, progress, cancellationToken);
```

The job has 1 step, or 2 when some track will be diarized. `TranscribeTracksAsync` creates one transcriber
(`using`, so its model is freed at the end), and for each track: repairs the WAV header (a crash leaves the
size fields wrong), and calls `TranscribeTrackAsync(path, label, trackProgress, useCache: true, ...)`. The
label is the generic one: `Output.MeLabel` for the microphone, `Output.OthersLabel` for the loopback.
`useCache: true` is what reuses the live passes' chunks. Each track reports its share:
`(index + p) / tracks.Count`, so two tracks go 0 → 0.5 → 1. It returns all segments and
`transcriber.LoadedRuntime` (CUDA, Vulkan, CPU...) for the front matter.

```csharp
        IReadOnlyList<TranscriptSegment> cleaned = options.Transcription.RemoveEcho
            ? EchoFilter.Remove(segments, options.Output.MeLabel, options.Output.OthersLabel)
            : segments;
        cleaned = Diarize(session, tracks, cleaned, progress, cancellationToken);
```

Echo removal drops "Me" lines that are only the speakers' sound picked up by the microphone (see
[Hallucinations and echo](../08-concepts/hallucinations-and-echo.md)). It runs **before** diarization, while
the labels are still the generic "Me" / "Others" the filter looks for. `Diarize` replaces the generic label
of diarized tracks by "Speaker 1", "Speaker 2" or a known person's name; any failure there is logged and the
generic labels are kept: **diarization can never lose a transcript**.

```csharp
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Saving, 0, steps, steps));
        var merged = TranscriptMerger.Merge(cleaned, JoinGap);
        var images = session.Screenshots
            .Select(s => new TranscriptImage(s.Offset, s.FullPath(session), s.Window))
            .Where(i => File.Exists(i.Source))
            .ToList();
        var transcriptPath = merged.Count > 0 || images.Count > 0 || writeWhenEmpty
            ? WriteTranscript(session, merged, images, runtime)
            : null;
```

`TranscriptMerger.Merge` orders every segment by time and joins consecutive segments of the same speaker
less than 2 s apart into one paragraph. Screenshots still on disk become `TranscriptImage`s. A transcript is
written when there is speech, an image, or the caller wants one anyway.

`WriteTranscript` builds the `TranscriptMetadata` (app, start, end, language resolved from the segments when
`auto` — commit `1473a1c` —, model name or file name, runtime, the session folder as `audio:` when
`KeepAudio`, title) and calls `TranscriptWriter.Write` with the reserved `OutputBase` and a callback that
exports the meeting's audio next to the transcript under its final name (see [Core: output](core-output.md)).

```csharp
        session.Status = SessionStatus.Done;
        session.TranscriptPath = transcriptPath;
        store.Save(session);
        Log.Info(transcriptPath is null
            ? $"Session {session.Id}: no speech, nothing written."
            : EngineEvents.TranscriptWritten(session.Id, merged.Count, images.Count));

        if (!options.Audio.KeepAudio)
        {
            SessionStore.Delete(session);
        }

        return transcriptPath;
    }
```

`Done` is saved only **after** the transcript exists. With `KeepAudio` off, the session folder (WAVs,
caches, `session.json`) is deleted right away; the hook then gets a `EARSHOT_SESSION_DIR` that no longer
exists (the README says so, and `SessionHook` falls back to the user profile as working directory).

```csharp
    catch (OperationCanceledException)
    {
        // Interrupted (shutdown): leave it pending so it resumes next time.
        session.Status = SessionStatus.Pending;
        session.Attempts--;
        store.Save(session);
        throw;
    }
    catch (Exception ex)
    {
        session.Error = ex.Message;
        session.Status = session.Attempts >= SessionStore.MaxAttempts ? SessionStatus.Failed : SessionStatus.Pending;
        store.Save(session);
        Log.Error($"Session {session.Id}: transcription failed (attempt {session.Attempts}).", ex);
        throw;
    }
}
```

A shutdown **gives the attempt back** (`Attempts--`): stopping Earshot three times during a transcription
must not mark a meeting failed. A real error keeps the attempt and decides `Pending` or `Failed`. Both
rethrow, so the caller decides what to tell the user.

### Diarization helpers

| Method | What it does |
|---|---|
| `DiarizationTargets(tracks)` | `Others` tracks when `Transcription.Diarization`; `Me` tracks when `DiarizeMicrophone`. |
| `DiarizationPaths(session)` | Their file paths, asked by `LiveTranscription` at each pass (settings may change mid-meeting). |
| `CreateLiveDiarizer()` | The background diarizer for live windows. |
| `Diarize(...)` | Reports `Diarizing` progress per target track, calls `DiarizeTrack`; catches everything except cancellation. |
| `DiarizeTrack(...)` | Finds the segments with the track's generic label, gets speaker turns, voice prints and known names, then `SpeakerAssigner.Assign` relabels them. On the microphone of a meeting with several tracks the template becomes `"Me / Speaker {n}"`. Saves the voice prints beside the audio (`MeetingVoices.Save`) so `earshot voices add --transcript` can learn a voice later. |
| `VoicePrints(...)` | One embedding per speaker (only when a voice library is configured); a failure only costs the names. |
| `RecognizeVoices(...)` | Loads `VoiceLibrary`, matches prints above `Transcription.VoiceThreshold`, logs who was recognized. |

The algorithms are explained in [Core: diarization](core-diarization.md) and
[Embeddings and cosine similarity](../08-concepts/embeddings-and-cosine-similarity.md).

## `LiveTranscription`

[`LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs), `internal sealed`.
Transcribes the meeting being recorded, **a little behind**, into each track's cache, and diarizes the
tracks that need it, so that at the end only the last minutes are left. Commit `8679dc9` measured it on a
22-minute meeting: the final pass took 6 s instead of 138 s, with 389 identical segments. Commit `5ca507b`
added live diarization: after a 75-minute call the transcript was ready 99 s after the end instead of about
12 minutes.

Two optional constructor parameters exist for a companion: `labelOf` (the label of a track's speech, "Me" or
"Others") and `passed` (called after each pass with what is transcribed so far). The engine passes them only
when it has a `Companion`.

State: `_stop` (a `CancellationTokenSource` for the whole live transcription), `_transcriber`, `_diarizer`
(loaded on first use, kept until `StopAsync`), `_pass`, `_diarizing` (the running tasks), failure counters,
and the public `LastPass`, `LastDiarization`, `Covered`, `Passes`, `Diarized`, `Transcript` (a `LiveTranscript`,
empty before the first pass).

```csharp
public bool TryStartPass(TimeSpan recorded, TimeSpan? margin = null, bool diarize = true)
{
    if (!_pass.IsCompleted || _stop.IsCancellationRequested || _failures >= MaxFailures)
    {
        return false;
    }

    LastPass = recorded;
    if (diarize)
    {
        LastDiarization = recorded;
    }

    var live = margin ?? PcmTrackReader.LiveMargin;
    _pass = Task.Run(() => PassAsync(live, diarize));
    return true;
}
```

One pass at a time; never after `StopAsync`; never after 3 failures (`MaxFailures`): what is not transcribed
live is simply transcribed at the end.

`PassAsync` loads the transcriber once, calls `PretranscribeAsync(path, speaker, margin, token)` for each
existing track (which transcribes complete chunks up to `margin` before the end of what is recorded — by
default 30 s, `PcmTrackReader.LiveMargin` in [`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) —
because speech at the very end may go on). Each call returns a `LiveTrackPass(Covered, Segments)` (see
[Core: transcription](core-transcription.md)); the pass records `Covered = MinCovered(covered)`:

```csharp
internal static TimeSpan MinCovered(IReadOnlyCollection<TimeSpan> tracks)
{
    var least = tracks.Count == 0 ? TimeSpan.MaxValue : tracks.Min();
    return least == TimeSpan.MaxValue ? TimeSpan.Zero : least;
}
```

"The meeting is only done as far as its slowest track" (test `QueueProgressTests.A_live_pass_is_as_far_as_its_slowest_track`).
With `passed` set, it then builds `Transcript` with `Merge`: the echo of the meeting in the microphone is
removed (`EchoFilter.Remove`, when `labelOf` is known), and each speaker's lines less than 2 s apart are joined
in time order (`TranscriptMerger.Merge`, `JoinGap`). `Notify` hands it to `passed`; whatever that throws is
logged ("whoever follows the meeting must never stop its transcription").
Then, only when the pass was asked to `diarize`, `StartDiarizing()` launches `Prediarize` on the diarized tracks
in its own task, unless one is running or it failed 3 times. Diarization runs on the CPU beside Whisper on the GPU.

`StopAsync` cancels `_stop`, awaits the pass, disposes the transcriber (freeing VRAM), and schedules the
diarizer's disposal (and `_stop`'s) **after** the running window ends: a window cannot be interrupted. It logs
how far the live transcription got.

```mermaid
sequenceDiagram
    participant Loop as Poll loop
    participant Live as LiveTranscription
    participant W as Worker
    Loop->>Live: 2:00 recorded: TryStartPass (pass 1)
    Live->>Live: PretranscribeAsync(me.wav), (others.wav)
    Live->>Live: StartDiarizing (CPU, beside)
    Loop->>Live: 4:00 recorded: TryStartPass (pass 2)
    Note over W: another meeting is queued
    W->>Live: StopLive: cancel pass, unload model
    Note over Loop: no live pass while the queue is busy
    W->>W: transcribe queued meeting
    Loop->>Live: queue empty: new LiveTranscription, pass at once (caches reused)
```

Test: `RecordingEngineLiveTranscriptionTests.Transcribes_a_long_meeting_while_recording_and_unloads_before_the_final_pass`
checks the exact order: two live passes on both tracks, the live model disposed, then the final pass with a
new transcriber.

## `TranscriptionPhase`, `TranscriptionProgress`, `QueueEntry`, `FailedEntry`, `InlineProgress<T>`

[`TranscriptionProgress.cs`](../../../../src/Earshot.Core/Pipeline/TranscriptionProgress.cs).

`TranscriptionPhase`: `Waiting`, `Transcribing`, `Diarizing`, `Saving`.

`TranscriptionProgress(Phase, Value, Step = 1, Steps = 1)` is one report. `Overall` maps it to the whole job,
0 to 1:

```csharp
public double Overall
{
    get
    {
        var value = Math.Clamp(Value, 0, 1);
        return Phase switch
        {
            TranscriptionPhase.Waiting => 0,
            TranscriptionPhase.Transcribing => HasDiarization ? value * TranscribingShare : value * SavingStarts,
            TranscriptionPhase.Diarizing => TranscribingShare + (value * (SavingStarts - TranscribingShare)),
            _ => SavingStarts + (value * SavingShare),
        };
    }
}
```

With diarization, recognition counts for the first **third** (on a GPU it is the fast part; diarization runs
on the CPU and takes longer); diarization takes the bar to 98%; saving is the last 2%. Without diarization,
recognition goes to 98%. Worked example from the test `Overall_progress_gives_speech_recognition_a_third_when_speakers_are_identified`:
transcribing half-way without diarization → `0.5 × 0.98 = 0.49`; diarizing finished → `0.98`.

`Describe(phase)` gives the words the CLI shows ("Identifying speakers").

`QueueEntry` is one line of the dashboard's queue: id, app, start, audio length, phase, progress, step,
steps, phase start. `Remaining(now)` estimates the time left in the current phase by simple proportion,
`elapsed × (1 − p) / p`, only once 5% is done (before that the estimate is noise) and never for `Waiting`.
Example from `Time_left_is_estimated_from_the_current_phase_once_it_has_progressed`: 25% after 2 minutes →
`2 × 0.75 / 0.25 = 6` minutes left.

`FailedEntry` is a failed meeting for the status (id, app, start, recorded seconds, error).

### `InlineProgress<T>`

```csharp
public sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
```

.NET's `Progress<T>` posts each report to the captured `SynchronizationContext` — or, when there is none
(a background worker), to the **thread pool**, where two reports can run in any order. A late "transcribing
100%" could then overwrite "saving 0%" and the bar would jump back. `InlineProgress` calls the callback
synchronously on the reporting thread, so reports arrive in order. The callbacks it wraps (`OnProgress`) are
short and take the lock themselves.

## `StatusEvent`, `StatusSnapshot`, `StatusFile`

[`StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs).

`StatusSnapshot` is `EngineStatus` plus what another process needs: `Version`, `ProcessId`, `UpdatedAt`,
model name, language, transcripts folder, and the last log events (`StatusEvent(Time, Level, Message)`; the
host keeps the last 8, `RunCommand.EventLines`). Its doc comment states the privacy rule: **metadata only,
never transcript text**. `From(...)` copies an `EngineStatus`; `RecordingElapsed` is stored as seconds
(`RecordingSeconds`) to keep the JSON simple.

The user's app names (`Output.AppNames`) go along as `AppNames`, so the dashboard and the tray, which only read the
status, show them too.

`AvailableUpdate` is the version the recorder found on GitHub and does not install by itself (`Updates.AutoInstall` off);
null when there is none. The app shows it in a banner.

Its field `Tasks` (a `TaskDetectionStatus`, null when task detection is off), is passed to `From` by
`RunCommand` from `TaskDetector.Status()`: state (`setup`, `ready`, `listening`, `paused`, `error`,
`finishing`), counts (`Count`, `New`), `Revision`, the task file and `live.md` paths, the model's name, the
problem if any, and `Paused`. The same rule holds: counts and paths, never what was said. The app re-reads the task file
when `Revision` changes. See [Core: task detection](core-task-detection.md).

`IsStale(now)` is true when `UpdatedAt` is more than 5 s old (`StaleAfter`): the publisher writes every
second, so a file older than that means the recorder is gone (crashed, or killed without deleting the
file). Readers (tray, dashboard, `earshot status`, the MCP `recording_status` tool) treat a stale file as "not
running".

`StatusFile`:

| Method | What it does |
|---|---|
| `DefaultPath` | `%LOCALAPPDATA%\Earshot\status.json` (or under `EARSHOT_HOME`). |
| `Write(snapshot, path)` | Compact JSON with enums as strings, written atomically (`SafeFile.WriteAllTextAtomic`). |
| `Read(path)` | Opens with `FileShare.ReadWrite \| FileShare.Delete` and deserializes; null on any I/O, access or JSON error. |
| `Delete(path)` | Called by `RunCommand` when the engine stops; ignores errors. |

Why `FileShare.Delete` on the reader? The writer replaces the file with a *move* over it. On Windows, a file
open without the "delete" sharing right cannot be replaced, so a reader that happened to have it open would
make the writer's move fail. With `FileShare.Delete`, the move succeeds and the reader keeps reading the old
version. `PublishStatusAsync` also ignores an I/O error ("transient, try again next second"). See
[Atomic file writes](../08-concepts/atomic-file-writes.md) and
[Inter-process communication](../08-concepts/inter-process-communication.md).

## `PauseState`

[`PauseState.cs`](../../../../src/Earshot.Core/Pipeline/PauseState.cs). `pause.json` in the state folder
holds one JSON date (`"2026-12-05T15:00:00-03:00"`, *illustrative*). `Read` returns null when the file is
missing or unreadable (and logs a warning for unreadable); `Write` saves atomically; `Clear` deletes. All three
log and swallow I/O errors: a pause that cannot be saved must not stop the recorder.

## `SessionHook`

[`SessionHook.cs`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs). Runs `Output.OnSessionComplete`
after a meeting is finished (commit `8873025`), so another tool can pick it up.

```csharp
public static ProcessStartInfo CreateStartInfo(string command, SessionInfo session, string? transcriptPath)
{
    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
    {
        // With /s, cmd removes only the outer quotes and runs the rest exactly as written.
        Arguments = $"/d /s /c \"{command}\"",
        UseShellExecute = false,
        CreateNoWindow = true,
        WorkingDirectory = Directory.Exists(session.Directory) ? session.Directory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    };

    info.Environment[SessionIdVariable] = session.Id;
    info.Environment[SessionDirVariable] = session.Directory;
    info.Environment[AppVariable] = session.App;
    info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
    info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
    if (string.IsNullOrEmpty(transcriptPath))
    {
        info.Environment.Remove(TranscriptVariable);
    }
    else
    {
        info.Environment[TranscriptVariable] = transcriptPath;
    }

    return info;
}
```

- **`cmd.exe` by full path** (`Environment.SystemDirectory`), not "cmd", so a `cmd.exe` planted in the
  current folder or `PATH` is never picked.
- **`/d`** skips cmd's AutoRun registry commands; **`/s /c "..."`**: with `/s`, cmd strips exactly the
  outer pair of quotes and runs the rest as written, so the user's own quotes survive.
- **Hidden** (`CreateNoWindow`, `UseShellExecute = false`): no console flashes after each meeting.
- **Working directory**: the session folder, or the user profile when it was already deleted (`KeepAudio`
  off).
- **Environment variables** instead of command-line arguments: the command never has to quote paths that
  Earshot would insert. `info.Environment` starts as a copy of Earshot's own environment; `Remove` makes
  sure an inherited `EARSHOT_TRANSCRIPT` never leaks in when there is no transcript.

| Variable | Value |
|---|---|
| `EARSHOT_SESSION_ID` | `session.Id` |
| `EARSHOT_SESSION_DIR` | `session.Directory` (may no longer exist) |
| `EARSHOT_TRANSCRIPT` | The transcript path; **not set** when there is none (record-only) |
| `EARSHOT_APP` | `session.App` |
| `EARSHOT_STARTED_AT` / `EARSHOT_ENDED_AT` | ISO 8601 round-trip format (`"O"`), e.g. `2026-12-04T15:12:00.0000000-05:00` |
| `EARSHOT_DURATION_SECONDS` | `EndedAt - StartedAt` in whole seconds |
| `EARSHOT_TITLE` | `session.Title` through `MeetingTitle.ForCommandLine`: whoever creates the meeting chooses its title, so the characters `cmd.exe` acts on become spaces; **not set** when unknown |
| `EARSHOT_AUDIO` / `EARSHOT_AUDIO_ME` / `EARSHOT_AUDIO_OTHERS` | `MeetingAudioExporter.FileOf`: the `Output.TranscriptAudio` files next to the transcript, or `meeting.*` in the session folder when there is no transcript; each **not set** when that file was not saved |

`RunAsync(command, session, transcriptPath, token)` returns the exit code, or null when there is no command,
it could not start, or it is still running after `Timeout` (30 minutes: Earshot stops *watching*, the command
keeps running). It **never throws**: everything is caught and logged. Exit code 0 logs "finished", others a
warning with the code. The command's output is never read.

> ⚠️ **Watch out.** "Paths never need quoting" holds for a script that reads the variables itself
> (`$env:EARSHOT_TRANSCRIPT` in PowerShell). If you write `%EARSHOT_TRANSCRIPT%` directly in the cmd command
> line, cmd expands it *before* parsing, and a path with spaces (`C:\Users\John Smith\...`) must be quoted
> there: `copy "%EARSHOT_TRANSCRIPT%" \\nas\meetings`.

> 🧪 **Try it.** See what a hook receives, without running Earshot:
> ```powershell
> $env:EARSHOT_TRANSCRIPT = "C:\Temp\demo.md"; $env:EARSHOT_APP = "ms-teams"
> cmd.exe /d /s /c "set EARSHOT_"
> ```
> The tests do the same with `set EARSHOT_> "hook.txt"` as the command.

## `MeetingTitleSampler`

[`MeetingTitleSampler.cs`](../../../../src/Earshot.Core/Pipeline/MeetingTitleSampler.cs), `internal`.
Extracted from the engine in commit `75483ef`; the title rules themselves are in
[Core: detection](core-detection.md) (`MeetingTitle`, `WindowTitleSource`).

| Member | What it does |
|---|---|
| `Interval` | 10 s between two reads. |
| `Reset()` | Forgets the previous meeting's names; the next `Read` runs at once (`_last = MinValue`). |
| `Read(now, app)` | Null when there is no source, no app, it is too early, or reading windows threw a `Win32Exception`, `InvalidOperationException` or `ExternalException`. Otherwise the distinct meeting names found in the app's window titles. |
| `Add(titles)` | Adds them to the samples and returns `MeetingTitle.MostSeen(samples)`: the name seen most often (window titles change when a chat opens or a slide is shared). |

## `EngineEvents`

[`EngineEvents.cs`](../../../../src/Earshot.Core/Pipeline/EngineEvents.cs). Two log messages are *read back*
by the CLI dashboard to colour them (red for "Starting session", green for "transcript written"). Commit
`fcd216b` put the writer and the recognizer side by side, so a change to the text cannot silently break the
colouring:

```csharp
public static string SessionStarting(string? app) => $"Microphone in use by '{app}'. Starting session.";
public static bool IsSessionStarting(string message) => message.Contains("Starting session", StringComparison.Ordinal);
```

## What if...?

| Situation | What happens |
|---|---|
| Earshot crashes mid-meeting | `session.json` says `Recording`. Next start: `RecoverUnfinished` sets `EndedAt` from the WAVs' last write and queues it; `RepairHeader` fixes the WAV sizes before Whisper reads them. Test: `Resumes_sessions_interrupted_by_a_crash`. |
| Earshot is stopped (Ctrl+C, `earshot stop`, update) mid-meeting | `RunAsync`'s `finally` ends the session (never discarded) and queues it; the worker leaves it `Pending`; the next start transcribes it. Test: `Stopping_mid_recording_keeps_the_session_pending_for_next_start`. |
| Stopped mid-transcription | The transcriber's cancellation path gives the attempt back and saves `Pending`. |
| The native Whisper library crashes the process on one meeting | Each crash leaves `Transcribing` with one more attempt. At the 3rd start the session is marked `Failed` instead. Test: `A_meeting_that_keeps_crashing_the_transcription_is_marked_failed_instead_of_retried_forever`. |
| A transcription throws (corrupt file, out of memory) | Attempts 1 and 2: re-queued after 30 s. Attempt 3: `Failed`, audio kept, tray notification, `earshot retry`. |
| The microphone device is busy when a meeting starts | `StartSession` fails, `_lastError` is shown, retried every 30 s while the app holds the microphone. |
| Two meetings back to back, different apps | `Switched`: two sessions, two transcripts. |
| A meeting of 40 s | Deleted at the end (`MinSessionSeconds` = 60), unless a screenshot was taken. |
| The laptop sleeps during a call | The meeting ends where the sleep began, its tracks are cut, a new session starts on wake-up if the call goes on. |
| The user pauses for an hour during a call | The part before the pause is transcribed; nothing is recorded until resume or the hour ends; then the call (if still going) is recorded as a new session. The pause survives a restart. |
| "Don't record this meeting" | The session and its screenshots are deleted, never transcribed; nothing is recorded until the app lets go of the microphone. |
| A second meeting ends while the first is being transcribed | It waits in `_waiting` (shown as `Waiting`); the live pass of a third meeting being recorded pauses until the queue is empty. |
| The hook command hangs | After 30 minutes Earshot stops waiting (logs a warning); the queue was never blocked. |
| A config change while recording | Sections are swapped by `LiveConfig`; `Trigger` changes are noticed by reference at the next tick; most other settings apply at the next meeting or transcription. |
| An update is available during a meeting | `UpdateLoopAsync` waits until `IsBusy` is false (checked every 10 s). |
| `status.json` is locked by a reader | The move fails, the publisher ignores it and writes again a second later. |
| Transcription is off | No Whisper, no live passes; the audio is exported in the session folder; the hook still runs. |
| Task detection is on during a meeting (model usable, not paused) | The companion's pace: a live pass every 15 s from 15 s on, 3 s margin, even with `WhileRecording` off; diarization still every 2 minutes. The final transcript is the same. |
| The companion throws | Logged; the engine falls back to its own pace, and the recording and the transcript go on. Test: `A_failing_companion_never_stops_the_recording_or_the_transcript`. |

## Settings that affect this module

All in [`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs); validation in
[`ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs); live reload rules in
[`LiveConfig.cs`](../../../../src/Earshot.Core/Configuration/LiveConfig.cs).

| Key | Default | Validation | Reload | Effect here |
|---|---|---|---|---|
| `Trigger.Mode` | `MicActivity` | enum | restart | Which loop `RunAsync` runs. |
| `Trigger.PollSeconds` | `2` | 1–60 | restart | Period of the poll loop (and so the sleep check's resolution). |
| `Trigger.StartSeconds` | `0` | 0–600 | live (tracker reconfigured) | Delay before an app's microphone use starts a session. |
| `Trigger.GraceSeconds` | `20` | 0–600 | live | How long the microphone must be free before `Ended` / `Switched`. |
| `Trigger.CutAfterRelease` | `false` | — | live | `Ended` ends the meeting where the app let go of the microphone (`EndSessionAtRelease`) and its tracks are cut there; off, the grace period stays in the recording. |
| `Trigger.MinSessionSeconds` | `60` | ≥ 0 | live | `Finish` discards shorter sessions without screenshots. |
| `Trigger.IgnoredApps` / `OnlyApps` | dictation tools / empty | — | live | Tracker filters. |
| `Trigger.ChunkMinutes` | `15` | 1–240 | restart | Continuous chunk length. |
| `Transcription.Enabled` | `true` | — | live | Record-only mode: no Whisper, no live passes, audio exported, hook still runs. |
| `Transcription.WhileRecording` | `true` | — | live | Live passes on/off (a companion's pace runs them anyway). |
| `Transcription.WhileRecordingOnBattery` | `true` | — | live | Off: no live pass starts on battery (`HoldLiveOnBattery`, `RecordingEngine.Power`); the first one once plugged in catches up. A companion's pace wins over it. |
| `Transcription.RemoveEcho` | `true` | — | live | Echo filter in `SessionTranscriber`. |
| `Transcription.Diarization` / `DiarizeMicrophone` | `false` / `false` | — | live | Which tracks are diarized (and the number of progress steps). |
| `Transcription.VoiceThreshold` | `0.95` | — | live | Known-voice matching. |
| `Audio.KeepAudio` | `true` | — | live | Delete the session folder after a successful transcription; `audio:` line in the front matter. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | not empty | restart | `SessionStore` folder (built once). |
| `Output.OnSessionComplete` | empty | — | live | The hook command. |
| `Output.MeLabel` / `OthersLabel` / `SpeakerLabelTemplate` | `Me` / `Others` / `Speaker {n}` | template must contain `{n}` | live | Labels before and after diarization. |
| `Details.Generate` | `false` | — | live | Details after each transcript, in the queue. |
| `TaskDetection.Enabled` | `false` | — | live | The companion's pace and calls do something (see [Core: task detection](core-task-detection.md)). |
| `TaskDetection.IntervalSeconds` / `FastMargin` | `15` / `true` | 5–120 / — | live | The `LivePace` asked for: interval and first pass, and a 3 s margin instead of 30 s. |

## Tests

All in [`tests/Earshot.Tests/Pipeline/`](../../../../tests/Earshot.Tests/Pipeline/). The engine tests use
`EngineHarness`: it starts a real `RecordingEngine` with fakes (`FakeMicSource`, `FakeRecorder` writing one
second of silence, `ScriptedTranscriber`), a one-second poll, no grace period, and a 30-second time limit.
`WaitForPolls(n)` waits until the fake microphone was read `n + 1` more times, which proves `n` whole polls
ran. `JumpingTime` is a `TimeProvider` whose `Offset` can jump forward (sleep, pause expiry). See
[Tests](../04-tests/01-tests.md) and [Automated tests](../08-concepts/automated-tests.md).

| Test class | What it proves |
|---|---|
| `RecordingEngineLifecycleTests` | Records while the microphone is used and writes a merged transcript; kept audio is linked; switching apps gives two transcripts; screenshots go to the transcripts folder and keep short meetings; short sessions are discarded; stopping mid-recording leaves the session pending; continuous mode records without the trigger and does not block updates (`IsBusy` false); the transcript is named after the meeting window; recorder failures are reported without crashing. |
| `RecordingEngineRetryTests` | Crash recovery; the crash-loop guard (no Whisper call, `Failed` on disk, in `Status.Failed`, not busy); `RetryFailed` transcribes again with fresh attempts. |
| `RecordingEnginePauseTests` | Sleep cut and restart; the end of a meeting is cut at the microphone's release only with `CutAfterRelease`, before the transcription, and the next meeting is recorded meanwhile; discarding deletes and blocks until the next meeting; pause keeps the earlier part, persists across a restart, resume deletes `pause.json`; a timed pause ends by itself. |
| `RecordingEngineLiveTranscriptionTests` | Live passes start at 2 minutes, repeat every 2 minutes, the live model is disposed before the final pass; no live pass when turned off, too short, or in record-only mode. |
| `RecordingEngineCompanionTests` | With a companion's pace, live passes start at its `FirstPass` (not after 2 minutes) and repeat at its interval, even with `WhileRecording` off, and the companion hears each pass, the end of the recording and the transcript; a `null` pace keeps the engine's own; a companion that throws never stops the recording or the transcript. |
| `RecordingEngineMicrophoneTests` | Records from the meeting app's microphone and (with `Audio.FollowAppOutput` on) output; follows each to another one without a new session; with the option off, the output stays the Windows default. |
| `RecordingEngineHandOffTests` | Record-only exports MP3s into the session, deletes the WAVs with `KeepAudio` off and runs the hook without `EARSHOT_TRANSCRIPT`; the hook gets the transcript path; details are written after the transcript and a failing one never stops the queue. |
| `QueueProgressTests` | `Overall` shares; `MinCovered`; `RecordedLength` is zero while recording; time-left estimate; phases reported in order and never backwards; each track's share; the engine lists the transcribing meeting then the waiting ones; the queue survives the status file; dashboard rendering. |
| `SessionHookTests` | Hand-off settings off by default; `StartSeconds` range; no command runs nothing; exit codes returned, never throws; the exact `cmd.exe` arguments and variables; working directory exists even when the session folder is gone; no transcript → no variable. |
| `SessionInfoTests`, `SessionStoreTests` | Tracks live in the session folder; `session.json` holds only its fields; create/save/find unfinished and failed; screenshots go straight to the transcripts folder (and 0.1.10 relative ones still work); folder clashes get a number; invalid folders are ignored; moving keeps unfinished sessions and relinks transcripts. |
| `StatusFileTests` | Round trip through the file; missing or corrupt file reads as null; delete tolerates absence. |
| `MeetingTitleSamplerTests` | At most one read per 10 s; nothing without app/source/readable windows; most-seen name until the next meeting; a new meeting reads at once. |

## Self-check

1. Why does `RunAsync` start the worker with `Task.Run(..., CancellationToken.None)` and not with the
   shutdown token?
   <details><summary>Answer</summary>The worker must always run and decide by itself what to do with the
   token (finish its step, leave the rest pending). Passing the token to <code>Task.Run</code> would skip
   starting it at all if cancellation was already requested.</details>

2. A meeting is being transcribed when the user stops Earshot. What is its status on disk, and how many
   attempts does it have?
   <details><summary>Answer</summary><code>Pending</code>, with the same number of attempts as before that
   run: <code>SessionTranscriber</code> catches <code>OperationCanceledException</code>, decrements
   <code>Attempts</code> and saves <code>Pending</code>. The next start recovers it.</details>

3. How does the engine notice that the computer slept, and where does the meeting end?
   <details><summary>Answer</summary>At the start of a tick, if more than 60 s (<code>SleepGapThreshold</code>)
   passed since the last tick. The meeting ends at the last tick's time, and its tracks are cut to the length
   recorded then (<code>WavFile.Truncate</code>).</details>

4. Why are there two tasks, `_liveStopping` and `_liveReleased`?
   <details><summary>Answer</summary>The Whisper pass can be cancelled and its model unloaded quickly
   (<code>_liveStopping</code>), but a diarization window cannot be interrupted; it finishes in the background
   (<code>_liveReleased</code>). Callers wait for the one they need: the next transcription only needs the GPU
   free; cutting or deleting the track needs every file handle closed.</details>

5. After "Don't record this meeting", why doesn't the next poll simply start a new session, since the app
   still holds the microphone?
   <details><summary>Answer</summary><code>DiscardCurrent</code> sets <code>_skipCurrentMeeting</code>, which
   <code>StartSession</code> checks. It is cleared only when the tracker reports <code>Ended</code> or
   <code>Switched</code>.</details>

6. What stops a meeting that crashes Whisper from crashing Earshot at every start?
   <details><summary>Answer</summary>The attempt is counted and saved before the work starts. A session found
   in <code>Transcribing</code> at start with 3 attempts is marked <code>Failed</code> by
   <code>RecoverUnfinished</code> instead of being queued.</details>

7. Why does the engine use `InlineProgress<T>` instead of `Progress<T>`?
   <details><summary>Answer</summary><code>Progress&lt;T&gt;</code> without a synchronization context posts
   each report to the thread pool, where they can run out of order; a late "transcribing 100%" could land
   after "saving". <code>InlineProgress</code> reports synchronously, in order.</details>

8. Is the `OnSessionComplete` command awaited before the next meeting is transcribed?
   <details><summary>Answer</summary>No. It is started with <code>_ = SessionHook.RunAsync(...)</code>; the
   queue goes on. Earshot watches it for up to 30 minutes only to log its exit code.</details>
