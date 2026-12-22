# The life of a meeting

[← Architecture](02-architecture.md) · [Overview](01-what-earshot-does.md) · [Home](../README.md) · Next: [Glossary →](04-glossary.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

This page follows **one meeting** through the code, from the moment you log on to the moment its audio is
deleted 30 days later. Each step says which class does the work, shows the important lines, and links to the
module page that explains it in depth. The second half covers what happens when things do not go to plan:
crashes, pause, skip, stop, sleep, device changes and meetings back to back.

> 📖 **From scratch:** [Process and thread](../08-concepts/process-and-thread.md),
> [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md),
> [Producer-consumer queue](../08-concepts/producer-consumer-queue.md) and
> [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md).

---

## The cast

| Class | Project / folder | Role in this story |
|---|---|---|
| `Program` (top-level statements) | Cli | Boots `earshot.exe`, picks the command, releases the lock, restarts after an update. |
| `RunCommand` | Cli/Commands | Hosts the recorder: builds the engine and its side tasks (status, config reload, updates, retention). |
| `BackgroundMode` | Cli/Background | Starts the invisible recorder process. |
| `TrayIcon` | Cli/Background | The icon near the clock and its balloons. |
| `EngineControl` | Core/Platform | The single-recorder lock and the control signals. |
| `RecordingEngine` | Core/Pipeline | The always-on loop: detection, sessions, queue. |
| `MicActivityTracker` | Core/Detection | Turns "who uses the microphone now" into Started / Ended / Switched. |
| `DualTrackRecorder`, `TrackWriter` | Core/Audio | Record `me.wav` and `others.wav` on one clock. |
| `SessionInfo`, `SessionStore` | Core/Pipeline | A meeting on disk (`session.json`) and its folder. |
| `LiveTranscription` | Core/Pipeline | Transcribes and diarizes a meeting while it is still being recorded. |
| `SessionTranscriber` | Core/Pipeline | Turns a finished session into a transcript. |
| `WhisperTranscriber` | Core/Transcription | Speech recognition, track by track. |
| `SherpaSpeakerDiarizer` | Core/Diarization | Who spoke when. |
| `TranscriptWriter`, `MeetingAudioExporter` | Core/Output, Core/Audio | The `.md` file and its `.mp3`. |
| `SessionHook` | Core/Pipeline | Runs `Output.OnSessionComplete`. |
| `DetailsGenerator` | Core/Details | Subject, tags, people, summary. |
| `TaskDetector` | Core/TaskDetection | Optional (off by default): follows the meeting beside the engine, asks for faster live passes, finds the tasks someone asked for. |
| `RetentionService` | Core/Retention | Deletes old data. |

The whole journey at a glance:

```mermaid
flowchart LR
    A[Logon] --> B["earshot run --background"]
    B --> C["Listening<br/>poll every 2 s"]
    C -->|"app opens the mic"| D["Recording<br/>me.wav + others.wav"]
    D -->|"every 2 min<br/>(15 s with task detection)"| L["Live pass<br/>(chunks + diarization)"]
    L --> D
    L -.->|"task detection on"| TK["Task check<br/>tasks.json"]
    D -->|"mic free for 20 s"| E["Session ends"]
    E -->|"&lt; 60 s, no screenshots"| X[Deleted]
    E --> Q["Queue<br/>(Pending)"]
    Q --> T["Transcribe<br/>VAD + Whisper"]
    T --> R["Echo filter<br/>Diarize<br/>Merge"]
    R --> W["Write .md + .mp3"]
    W --> H["OnSessionComplete"]
    W --> I["Details (optional)"]
    W --> N["Tray: Transcript ready"]
    W --> Z["Retention: audio deleted<br/>after 30 days"]
    W -.-> TM["tasks.json moved<br/>next to the .md"]
```

---

## 1. Logon: the recorder starts

If *Start with Windows* is on, `StartupRegistration.Enable` wrote this value under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`:

```text
"C:\Users\<you>\AppData\Local\Programs\Earshot\earshot.exe" run --background
```

At logon Windows runs it. `earshot.exe` is a console program, so Windows gives it a console window. That first
process is only a **launcher**:

```mermaid
sequenceDiagram
    participant W as Windows (Run key)
    participant L as earshot.exe (launcher)
    participant R as earshot.exe (recorder)
    W->>L: run --background
    L->>L: Program.cs: UTF-8 console, Log.Prune, clean old update files
    L->>L: RunCommand: --background, EARSHOT_BACKGROUND not set
    L->>L: EngineControl.IsRunningElsewhere()? → no
    L->>L: EnsureConfigExists(interactive: false)
    L->>R: BackgroundMode.Start(): same exe, "run --background",<br/>CreateNoWindow, EARSHOT_BACKGROUND=1
    L-->>W: exit 0 (its console window closes)
    R->>R: RunCommand: --background and EARSHOT_BACKGROUND=1<br/>→ RunEngineAsync(EngineHostMode.Tray)
```

The same recorder is started by the dashboard (`earshot`), by the app (`EngineClient.Start`) when it is not
running, and by an update restart. Details: [CLI: background and tray](../03-modules/cli-background-and-tray.md).

### What `RunEngineAsync` sets up

In order (all in [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs)):

1. `EngineControl.TryAcquire()`: take `Local\Earshot.Run`. If another process has it, exit with code 1 (the
   tray mode says nothing; it is invisible).
2. Load and validate `config.json` (`Ui.LoadValidConfig`). Invalid → exit 1.
3. `Ui.CancelOnCtrlC(...)` creates the `CancellationTokenSource` that will stop everything (`cts`).
4. `ConsoleWindow.OnClose(...)`: if the console window closes, cancel and wait up to 4 s for the recorder to
   finish.
5. `EngineControl.ListenForStop(...)`: `earshot stop`, the app's *Stop* and an update all end here.
6. `Ui.EnsureModelsAsync`: download the Whisper model, the VAD model and (if diarization is on) the
   diarization models when missing.
7. Subscribe to `Log.Written` to keep the last 8 log lines for the status.
8. Create the `TaskDetector` (it does nothing while `TaskDetection.Enabled` is off) and build the
   `RecordingEngine` with it as `Companion` (see [Architecture › Static helpers vs. instances](02-architecture.md#static-helpers-vs-instances)).
   In a test copy, `EARSHOT_REPLAY` replaces the microphone source and the recorder with `ReplayRecording`.
9. Start five concurrent tasks: `ConfigReloader.RunAsync` (every 2 s), `engine.RunAsync`, `UpdateLoopAsync`,
   `RetentionLoopAsync`, `PublishStatusAsync` (every 1 s).
10. Listen for the Retry, Pause and Skip events.
11. Create the `TrayIcon` (its own STA thread) and the `ScreenshotHotkey` (another STA thread). With task
    detection on, the task shortcut too (`GlobalHotkey`, a third STA thread, registered again when the settings
    change), and the tray balloons for the tasks found (`TaskDetector.Found` and `Finished`).
12. `await` the five tasks. When they end, the `finally` deletes `status.json`.

### What `RecordingEngine.RunAsync` does first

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
    // ...
```

- `RecoverUnfinished()` re-queues meetings left over by a crash (see [Crash recovery](#crash-recovery)).
- The **worker** is the consumer of the transcription queue; it runs for the engine's whole life on the thread
  pool.
- `ApplySavedPause()` reads `pause.json`: if you paused before a reboot, Earshot stays paused.

> ⚠️ **Watch out.** The comment above says the worker "gets its own token", but the code passes the **same**
> `cancellationToken`. In practice a transcription in progress at shutdown is cancelled and goes back to
> `Pending`, and is resumed at the next start. The behavior is safe; the comment is outdated.

---

## 2. Listening: detection polling

With `Trigger.Mode = MicActivity` (the default), the engine runs `MicActivityLoopAsync`, a
`PeriodicTimer` that ticks every `Trigger.PollSeconds` (2 s):

```csharp
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.Trigger.PollSeconds), _time);
do
{
    // ... reload filters if the Trigger section was swapped ...
    var now = _time.GetLocalNow();
    EndSessionAfterSleep(now);
    EndPauseWhenDue(now);
    var change = tracker.Update(now, _micSource.GetActive());
    // ...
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
            // ...
            EndSession(discardIfShort: true);
            StartMeetingSession(tracker);
            break;
        // ... retry a failed start, follow the meeting app's microphone (and output, if FollowAppOutput) ...
    }

    SampleTitle(now, tracker.CurrentUsage);
    TranscribeWhileRecording();
    RememberTick(now);
}
while (await timer.WaitForNextTickAsync(cancellationToken));
```

Every tick asks **who is using the microphone**. `_micSource` is a `CompositeMicUsageSource` that merges:

- `AudioSessionMicUsageSource`: enumerates every active capture device (`MMDeviceEnumerator`) and its
  **audio sessions**; a session in the `Active` state belongs to a process that is capturing now. This also
  gives the **device id** the app uses. With `Audio.FollowAppOutput` on (off by default), when some app captures,
  the sessions on the outputs also say where it plays the other participants (`OutputDeviceIds`) and where it
  makes sound right now (`SoundingOutputDeviceIds`). See [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md).
- `RegistryMicUsageSource`: the privacy store under
  `HKCU\...\CapabilityAccessManager\ConsentStore\microphone`, where an app with `LastUsedTimeStop = 0` is using
  the microphone now (the data behind the taskbar's microphone icon).

`MicActivityTracker.Update` then applies the rules. It is "pure logic: no I/O, easy to test":

| Rule | Setting | Effect |
|---|---|---|
| Ignore Earshot itself and some apps | own exe path, `Trigger.IgnoredApps` (dictation tools by default) | They never start a session. Matching is by **word start** (`steam` matches `steamwebhelper` but not `MSTeams`, commit `e4925b2`). |
| Only some apps | `Trigger.OnlyApps` | When not empty, only these start one. |
| Start delay | `Trigger.StartSeconds` (0) | The app must hold the microphone this long first. |
| Grace | `Trigger.GraceSeconds` (20) | The session ends only after the microphone has been free this long. |
| Switch | `GraceSeconds` | The starting app let go, but **another** relevant app holds the mic for `GraceSeconds`: a new meeting. |

Details: [Detection](../03-modules/core-detection.md).

---

## 3. The session starts

`StartSession` runs under the engine's lock (`_gate`):

```csharp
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
```

1. Nothing starts while a meeting is already recorded, while paused, or after *Don't record this meeting*.
2. `SessionStore.Create` makes the folder `recordings\20261205-140002-ms-teams` (start time + sanitized app
   name; `-2`, `-3`... if it exists) and writes `session.json` with `Status = Recording` **before** any audio.
3. A fresh `DualTrackRecorder` starts on the microphone the meeting app uses (`micDeviceId`) and loops back the
   Windows default output, or, with `Audio.FollowAppOutput` on, the output the app plays on (`outputDeviceId`,
   which `StartMeetingSession` takes from `AppOutput(tracker)`: null while the option is off).
4. The track list is saved, so a crash from now on still knows which files belong to the meeting.
5. If anything fails (device busy, no microphone), the half-made session is deleted, the error goes to the
   status, and the loop **tries again 30 s later** (`RetryDelay`) while the app still holds the microphone.

The tray notices `State` turning `Recording` on its next refresh and shows the balloon *Recording started*
(see [step 10](#the-user-is-told)).

---

## 4. Recording two tracks

[`DualTrackRecorder`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) records:

| Track | Source | File |
|---|---|---|
| **Me** | the microphone, with `WasapiCapture` (event-driven, 100 ms buffers) | `me.wav` |
| **Others** | a loopback of the default output, or of the output the meeting app plays on with `Audio.FollowAppOutput` on (the default while that is unknown), with `WasapiLoopbackCapture` (`Audio.CaptureSystemAudio`) | `others.wav` |

Both share **one clock**, a `Stopwatch` started in `Start`. Each `TrackWriter` converts what it receives
(any rate, any channels, float or int) to **16 kHz mono 16-bit PCM**, the format Whisper expects, and keeps the
file aligned with the clock: loopback delivers **nothing** while the computer is silent, so a 2-s timer pads
`others.wav` with silence (`PadToClock`). That is why `[00:12:31]` is the same instant in both files and in the
transcript. Each writer flushes to disk every 5 s.

```mermaid
sequenceDiagram
    participant MIC as WASAPI mic thread
    participant LB as WASAPI loopback thread
    participant T as pad timer (2 s)
    participant W1 as TrackWriter me.wav
    participant W2 as TrackWriter others.wav
    participant CLK as Stopwatch
    MIC->>W1: DataAvailable(buffer)
    W1->>CLK: Elapsed? pad gap > 300 ms
    W1->>W1: mono → 16 kHz → PCM16, write
    LB->>W2: DataAvailable(buffer) (only when something plays)
    T->>W2: PadToClock(): silence up to clock
```

The recorder also exposes `MicLevel` and `SystemLevel` (the two meters of the dashboard and the app) and
`Elapsed`. Details: [Audio](../03-modules/core-audio.md), [Sampling and PCM](../08-concepts/sampling-and-pcm.md),
[WAV file format](../08-concepts/wav-file-format.md).

---

## 5. While the meeting goes on

Each detection tick does more than watch the microphone.

### The meeting's name

`SampleTitle` asks `MeetingTitleSampler` at most every 10 s for the titles of the meeting app's windows
(`WindowTitleSource`), keeps the meeting names among them (`MeetingTitle.FromWindowTitle`: "Sprint Review |
Microsoft Teams" → "Sprint Review"; chats and app pages are not names) and stores the one **seen most often** in
`session.Title`. It ends up in the file name (`1400-ms-teams-sprint-review.md`) and the transcript header.

### Following the microphone and the output

If the tracker reports that the meeting app now captures from **another device** (`tracker.CurrentDeviceId`
changed) or, with `Audio.FollowAppOutput` on, plays on **another output** (`tracker.CurrentOutputDeviceId`
changed, passed through `AppOutput`), `FollowDevices` calls `recorder.SwitchMicrophone(micDeviceId)` or
`recorder.SwitchOutput(outputDeviceId)`, which moves that capture on a pool thread. When the loopback is not the
app's (the option off, or the app's output still unknown), if Windows changes the **default output** (a Bluetooth
headset connects), the recorder's `OnDefaultDeviceChanged` moves the loopback. If a device disappears, `RecordingStopped` triggers a restart on
the current default, at most 20 times in a row (`RestartBudget`). See [Device switch](#device-switch).

### Screenshots

`Shift+Win+X` (the `ScreenshotHotkey` thread) captures the window in front and calls
`engine.SaveScreenshot(png, window)`. Under the lock, the engine reserves the transcript's future path
(`TranscriptWriter.ReserveBasePath`) and saves `00-12-34.png` straight into the transcripts folder. A meeting
with a screenshot is never discarded as too short. See [CLI: screenshots](../03-modules/cli-screenshots.md).

### Live transcription

Every tick also calls `TranscribeWhileRecording()`:

```csharp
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

var live = _live ??= new LiveTranscription(/* the session, the transcriber and diarizer factories,
                                              and, with a companion, the track labels and OnLivePass */);
var interval = pace?.Interval ?? LivePassInterval;
if (live.LastPass is not { } last || recorded - last >= interval)
{
    // The speakers are told apart at the usual pace whatever the pace of the passes (it runs on the processor).
    var diarize = live.LastDiarization is not { } told || recorded - told >= LivePassInterval;
    live.TryStartPass(recorded, pace?.Margin, diarize);
}
```

Every `LivePassInterval` (2 min) of recording, and only while **no other meeting is being transcribed** (one
Whisper model at a time), a pass starts on a pool thread. The companion (task detection, [below](#task-detection-optional))
may ask for another pace; without one, or when it answers `null`, nothing changes:

1. `PretranscribeAsync` on each track: voice activity detection, then Whisper on every speech chunk that
   **ends at least 30 s before the end** of the file (`PcmTrackReader.LiveMargin`, the part where a sentence may
   still be going on; the companion's margin instead, when it set one). The text of each chunk is saved in
   `me.wav.chunks.json` / `others.wav.chunks.json` (`ChunkCache`), keyed by its exact start and end and by the
   settings.
2. Then, beside it and on a few CPU threads (`SherpaThreads.For(background: true)`), `Prediarize` diarizes the
   complete 10-minute windows of the tracks that tell speakers apart, into `others.wav.diarization.json`.

When the meeting ends, the final transcription reuses every chunk that matches exactly, so only the last
minutes need Whisper. The commit that introduced it (`8679dc9`) measured "the final pass took 6 s instead of
138 s" on a 22-minute meeting, with identical text; windowed diarization (`5ca507b`) brought a 75-minute call
from about 12 minutes to "99 s after it ended". A pass that fails 3 times stops trying: "Nothing is lost: what
is not transcribed now is transcribed when the meeting ends."

### Task detection (optional)

With `TaskDetection.Enabled` on (and a model that can run: a key saved, or the local model downloaded),
`TaskDetector.Pace` answers `LivePace(15 s, first pass at 15 s, margin 3 s)` (`IntervalSeconds`,
`TaskDetector.FastMargin`). The engine then passes every 15 s from the first 15 s of the meeting, even with
`Transcription.WhileRecording` off; diarization keeps its 2-minute pace. Each pass:

1. transcribes the new chunks as above and returns their lines (`PretranscribeAsync(wavPath, speaker, margin, ct)`
   → `LiveTrackPass`);
2. builds a `LiveTranscript`: both tracks, echo removed (`EchoFilter.Remove`), lines of one speaker joined
   (`TranscriptMerger.Merge`, 2 s), in time order;
3. hands it to `TaskDetector.OnLivePass`, which writes `live.md` in the recording folder and starts a check, or
   marks one pending if a check is still running.

A check sends the language model the lines not read yet and the `ContextMinutes` (2) before them; each task found
is added to `tasks.json` in the recording folder (the app's *Tasks* page shows it as a card) and raises `Found`,
which shows the balloon *Task detected*. `Shift+Win+K` (`MarkHere`) adds a placeholder card at once, and the next check
reads the last 90 s again. The fast pace only changes **when** chunks are transcribed: the final transcript is the
same. See [Task detection](../03-modules/core-task-detection.md).

---

## 6. The session ends

You hang up. The meeting app releases the microphone. For 20 s (`GraceSeconds`) the tracker returns `None`:
it could be a mute or a headset change. Then `Ended`, and the engine calls `EndSession(discardIfShort: true)`:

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

- `DetachCurrent()` (under the lock) stops and disposes the recorder, which finalizes both WAV files, and sets
  `_current = null` and the state back to `Listening`. Only one caller can win it: a pause, a skip and the loop
  may race, and the others get `null`.
- `EndedAt` is "now". Note that it includes the 20 s of grace (the tracks do too: the recorder was still
  running). With `Trigger.CutAfterRelease` on (off by default), `EndSessionAtRelease` runs instead: `EndedAt` is
  when the microphone was released, and `CutTo` tells the queue to cut the tracks there.
- `ReleaseLive()` stops the live pass (its Whisper model is unloaded); a diarization window already running is
  left to finish in the background.
- `Finish` either **deletes** the session (shorter than `MinSessionSeconds` = 60 s and no screenshots: a
  microphone test, a voice message) or calls `RequeuePending`, which saves `Status = Pending` and puts the
  session in the queue.
- Either way the companion is told first (`OnRecordingEnded(session, discarded)`): with task detection, the task
  file becomes *Finishing* and the model is stopped (a local server would hold graphics memory while the meeting
  is transcribed); a discarded meeting is forgotten.

---

## 7. The queue

The queue is a `System.Threading.Channels.Channel<SessionInfo>` (unbounded), plus a `_waiting` list kept only
so the status can show it. One producer side (`Enqueue`, called by the loop, retries and recovery) and **one**
consumer, the worker:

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

One consumer means **meetings are transcribed one at a time**, oldest first, and the meeting's details are
written in the same line, before the next meeting. The companion is told **beside** the queue
(`TellTranscribedAsync`, not awaited; a failure is only logged), so task detection never delays the next meeting.
`ReadAllAsync(CancellationToken.None)` keeps reading until
the writer is **completed** (at shutdown), not until a token fires, so the loop drains instead of stopping
mid-item. See [Producer-consumer queue](../08-concepts/producer-consumer-queue.md).

---

## 8. Transcription

`TranscribeQueuedAsync` marks the session as "being transcribed" for the status, **stops any live pass**
(`await StopLive()`: one model at a time; the live pass of a meeting being recorded resumes later), and calls
`SessionTranscriber.TranscribeAsync`:

```mermaid
sequenceDiagram
    participant WK as Worker
    participant ST as SessionTranscriber
    participant DISK as session.json
    participant WT as WhisperTranscriber
    participant DZ as SherpaSpeakerDiarizer
    participant TW as TranscriptWriter
    WK->>ST: TranscribeAsync(session)
    ST->>DISK: Status=Transcribing, Attempts++ (saved)
    loop each track (me, others)
        ST->>ST: WavFile.RepairHeader
        ST->>WT: TranscribeTrackAsync(label "Me"/"Others", useCache)
        WT-->>ST: segments (chunks reused from ChunkCache)
    end
    ST->>ST: EchoFilter.Remove (Me lines that repeat Others)
    ST->>DZ: Diarize(others.wav) (waits for a live window, reuses cache)
    DZ-->>ST: speaker turns
    ST->>ST: voice prints → known names, SpeakerAssigner
    ST->>ST: TranscriptMerger.Merge(join gap 2 s)
    ST->>TW: Write(.md) + MeetingAudioExporter (.mp3)
    ST->>DISK: Status=Done, TranscriptPath (saved)
    ST-->>WK: transcript path
```

Step by step:

1. **Persist first.** `Status = Transcribing`, `Attempts++`, saved. If Earshot dies now, the attempt is
   counted (the crash-loop guard of [Crash recovery](#crash-recovery)).
2. **Repair.** `WavFile.RepairHeader` fixes the RIFF and data sizes from the real file length (needed after a
   crash).
3. **Recognize.** One `WhisperTranscriber` (one model load) for all tracks. For each track,
   `TranscribeTrackAsync`: find speech with the Silero VAD (in 5-minute windows; an energy detector if the VAD
   model is missing), merge close regions, cut chunks of at most 28 s, and send each chunk to Whisper unless
   `ChunkCache` already has it. Each segment gets the track's label, `Output.MeLabel` ("Me") or
   `Output.OthersLabel` ("Others"). See [Transcription](../03-modules/core-transcription.md) and
   [Voice activity detection](../08-concepts/voice-activity-detection.md).
4. **Echo.** With speakers instead of headphones, the microphone hears the others too. `EchoFilter.Remove` drops
   a *Me* segment that overlaps an *Others* segment in time and says almost the same words
   (`Transcription.RemoveEcho`). See [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md).

The progress reported along the way (`TranscriptionProgress`: Transcribing, Diarizing, Saving, with a step out
of 1 or 2) is what the dashboard's bar, the tray's orange badge and the app show. It goes through
`InlineProgress<T>`, which reports on the calling thread, in order: "unlike `Progress<T>`, which posts each
report to the thread pool, so a late 'transcribing 100%' could land after 'saving'".

---

## 9. Diarization, merge, write, export

### Diarization (optional)

If `Transcription.Diarization` is on (and `DiarizeMicrophone` for in-person meetings), `Diarize` runs on the
target tracks:

1. `SherpaSpeakerDiarizer.Diarize` takes a per-file `SemaphoreSlim`, so if a live window is still being
   diarized it **waits for it** and then reuses its result from `others.wav.diarization.json`. Only the
   windows not yet done are computed.
2. Windows are joined into the meeting's speakers by their voice prints (`SpeakerLinker`).
3. Each speaker's voice print is compared with `voices.json` (`SpeakerRecognizer.Match`,
   `Transcription.VoiceThreshold`): a known voice gets its **name**.
4. `SpeakerAssigner.Assign` relabels each *Others* segment with the speaker that overlaps it most ("Speaker 1",
   or the name). On the microphone of a meeting with two tracks the label is "Me / Speaker 1".
5. The prints are saved as `others.wav.voices.json`, so `earshot voices add --transcript` can learn a voice from
   this meeting later.

Any exception here (except cancellation) is logged and the **generic labels are kept**. See
[Diarization](../03-modules/core-diarization.md) and [Speaker diarization](../02-fundamentals/04-speaker-diarization.md).

### Merge

`TranscriptMerger.Merge(segments, JoinGap = 2 s)` interleaves all tracks by start time and joins consecutive
segments of the same speaker less than 2 s apart into one paragraph.

### Write

`TranscriptWriter.Write` picks the path from `Output.FileNameTemplate`
(`{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}`), or the one reserved by the first screenshot; copies or links
the screenshots; calls `MeetingAudioExporter.Export` to save the meeting's audio next to it; then writes the
Markdown with its YAML header (app, start, end, duration, detected language, model, runtime, `audio:` folder,
title) and the marker `generator: Earshot`. Details: [Output](../03-modules/core-output.md),
[Markdown and YAML front matter](../08-concepts/markdown-and-yaml-front-matter.md).

A meeting with **no speech** still gets a transcript (`writeWhenEmpty: !session.Continuous`), so you can see
that it was recorded; a silent *continuous* chunk writes nothing.

### Audio export

`MeetingAudioExporter` mixes the tracks (they share the clock, "so mixing them is just adding them"),
resamples to 32 kHz (what the Windows MP3 encoder accepts) and encodes 48 kbps mono MP3 through Media
Foundation: "about 21 MB per hour". `Output.TranscriptAudio` chooses `Meeting`, `Me`, `Others`;
`Output.TranscriptAudioFormat` `Mp3` or `Wav`. A failure here is logged and never loses the transcript. See
[MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md).

### Done

`Status = Done`, `TranscriptPath` saved. With `Audio.KeepAudio = false` the session folder (WAVs, caches) is
deleted now; otherwise it stays until retention, linked from the transcript's `audio:` line.

---

## 10. After the transcript

Back in `TranscribeQueuedAsync`:

```csharp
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
```

### The `OnSessionComplete` hook

If you configured a command, `SessionHook` starts `cmd.exe /d /s /c "<command>"`, hidden, with the meeting in
environment variables (`EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`,
`EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`), "so paths never need quoting". It is **fire and forget** (`_ =`):
the queue does not wait for it. Earshot watches it for up to 30 minutes, logs its exit code, and never lets it
affect the meeting. See [Environment variables](../08-concepts/environment-variables.md).

> ⚠️ **Watch out.** The hook starts **before** the meeting's details are written (step below), so a hook that
> copies the meeting elsewhere will not find `<name>.details.json` yet.

### Meeting details (optional)

If `Details.Generate` is on, the worker then calls `WriteDetailsAsync` → `DescribeAsync` →
`DetailsGenerator.DescribeAllAsync`. With the local model it takes the machine-wide turn (`details.lock`),
starts `llama-server.exe` (child process in a job object, `127.0.0.1`, random key, `--offline`), asks for the
JSON details, writes `<name>.details.json` and kills the server. With an AI provider it sends the transcript
text to its API. A failure is a warning in the log; the queue goes on. See
[Meeting details](../03-modules/core-details.md) and [Language models](../02-fundamentals/05-language-models-local-and-api.md).

### Tasks (optional)

With task detection on, `TaskDetector.OnTranscribedAsync` waits for the last live check, reads the lines of the
transcript the live passes had not reached (one more check, with the model started again; with the local model it
first waits for the same machine-wide turn as the details, `details.lock`, and gives it back once its server is
stopped, so two models never share the graphics card), and moves the file
next to the transcript as `<name>.tasks.json` with `TaskStore.Move`: under the task files' lock and from the file on
disk, so a task the app marked sent meanwhile stays sent. Then `Finished` shows the balloon *Tasks from the
meeting* when some are still new (unless `TaskDetection.Notify = off`).

### The user is told

Nothing in the engine "notifies". It only changes its state; the **status publisher** writes `status.json`
every second; the **tray** (and the dashboard, and the app) reads it and compares it with what it saw last
time (`TrayIcon.Notices`):

| Change seen | Balloon |
|---|---|
| `State` became `Recording` | *Recording started* — "{app} is using the microphone." |
| `LastTranscript` changed | *Transcript ready* — click opens the file |
| `Failed` count grew | *Transcription failed* — "Its audio is kept: right-click this icon and choose Retry." |
| `LastError` changed | *Earshot problem* |

The icon gets a red dot while recording, a grey pause badge while paused, and an orange badge that fills up
with the queue's progress while transcribing (`TrayIcon.Describe`). Balloons respect `Output.Notifications`.

Task detection is the exception: it runs in the recorder's own process, so its balloons (*Task detected*, *Tasks
from the meeting*, *Task marked*) come straight from `TaskDetector` (its `Found` and `Finished` events, and the
shortcut's `MarkHere`) through `TrayIcon.ShowForPage`, and a click opens the app on its *Tasks* page
(`AppPageRequest`).

---

## 11. Thirty days later: retention

`RunCommand.RetentionLoopAsync` runs `RetentionService.Run` at start-up and then every hour (on a pool thread,
`Task.Run`). With `Retention.Days = 30` and the rest as in a new install, it deletes:

- the MP3s of transcripts older than 30 days (`DeleteTranscriptAudio`). The transcript itself stays, without the link to the MP3
  and with its screenshots, `.summary.md` and `.details.json`; with `DeleteTranscripts` on, it is deleted with all of them (only the
  ones written by Earshot: it checks the `generator: Earshot` marker inside the file);
- session folders older than 30 days that are **done**. Sessions not yet transcribed, including `Failed` ones,
  are never deleted ("their audio is all there is", commit `1faac82`);
- with `TaskDetection.KeepDays = 30`, the task lists (`<name>.tasks.json`) of ended meetings that started more than
  30 days ago, even when their transcript stays (`DeleteOldTaskLists`); a transcript deleted takes its task list
  along.

See [Retention](../03-modules/core-retention.md).

---

## Timeline of one meeting

An *illustrative* 45-minute Teams call, with default settings, on a computer with a GPU:

| Time | What happens | Who |
|---|---|---|
| 13:59:58 | Teams opens the microphone | — |
| 14:00:00 | Tick: tracker → `Started`; folder `20261205-140000-ms-teams`, `session.json` (Recording) | `RecordingEngine`, `SessionStore` |
| 14:00:01 | Tray balloon *Recording started* | `TrayIcon` |
| 14:00:10 | Window title read: "Sprint Review" | `MeetingTitleSampler` |
| 14:00:15, 14:00:30... | (only with task detection on) A live pass every 15 s, up to 3 s behind; the new lines go to the model; a task found becomes a card and a balloon | `LiveTranscription`, `TaskDetector` |
| 14:02:00 | First live pass: chunks up to 14:01:30 | `LiveTranscription` |
| 14:04:00, 14:06:00... | Further passes; at 14:10:00+ the first 10-minute window is diarized | `LiveTranscription` |
| 14:45:00 | You hang up; Teams releases the microphone | — |
| 14:45:20 | Grace over: `Ended`; recorder stopped; live pass stopped; `Pending`, queued | `RecordingEngine` |
| 14:45:20 | Worker: `Transcribing`; only the last minutes go to Whisper | `SessionTranscriber` |
| 14:46:30 | Diarization of the last window; names; merge; write `.md` + `.mp3`; `Done` | `SessionTranscriber`, `TranscriptWriter` |
| 14:46:31 | Hook started; tray balloon *Transcript ready* | `SessionHook`, `TrayIcon` |
| 14:46:31 | (task detection on) Last check on the final transcript; `tasks.json` moved next to it | `TaskDetector` |
| 14:46:40 | `.details.json` written (if on) | `DetailsGenerator` |
| +30 days | Retention deletes the audio (the transcript too, if so configured) | `RetentionService` |

---

## When things do not go to plan

### Crash recovery

```mermaid
sequenceDiagram
    participant OLD as Recorder (dies)
    participant DISK as recordings\...\session.json
    participant NEW as Recorder (next start)
    OLD->>DISK: Status = Recording (tracks being written)
    Note over OLD: crash / power loss / killed
    NEW->>DISK: FindUnfinished(): Recording, Pending, Transcribing
    alt Transcribing and Attempts ≥ 3
        NEW->>DISK: Status = Failed ("Earshot stopped while transcribing")
    else Recording
        NEW->>DISK: EndedAt = last write time of the WAVs
        NEW->>NEW: RequeuePending → queue
    else Pending / Transcribing (< 3 attempts)
        NEW->>NEW: RequeuePending → queue
    end
```

`RecoverUnfinished` handles every interrupted state. The guard against a **crash loop** (a meeting whose
transcription kills Earshot would be retried at every start, forever) is the `Attempts` counter, saved
*before* each attempt. After `SessionStore.MaxAttempts` (3) the meeting is `Failed`, kept, and shown in the
tray, waiting for `earshot retry`. Commit `1faac82` describes testing it "with a corrupt track (three Whisper
failures, then a successful retry through the running recorder)".

A failure that is **not** a crash (an exception) follows `RecordFailure`: with attempts left the session goes
back to `Pending` and is re-queued after 30 s (`RetryLaterAsync`); out of attempts it joins the failed list and
`LastError` explains how to retry.

A meeting followed by task detection leaves `tasks.json` in its folder. If Earshot restarted in between, the new
`TaskDetector` does not know the meeting; when its transcript is written, `OnTranscribedAsync` goes on from that
file (how far it was read, `ReadSeconds`) unless the user had paused detection for it.

### Pause

*Pause recording for 1 hour* (tray), `earshot pause --minutes 30`, or the app:

1. The tray calls `engine.Pause` directly (same process); the CLI and the app write `pause.json` and set the
   Pause event, and the engine calls `ApplySavedPause`.
2. `PauseUntil` sets `_pausedUntil`, **ends the current meeting** with `EndSession(discardIfShort: true)` (what
   was recorded is kept and transcribed), and sets the state to `Paused`.
3. `StartSession` refuses to start while paused. `EndPauseWhenDue` at each tick resumes when the time comes.
4. The pause is in `pause.json`, so a restart in the middle (an update) stays paused.

### Skip ("Don't record this meeting")

`earshot skip` / the tray item / the app → `engine.DiscardCurrent()`:

- `_skipCurrentMeeting = true`, so the loop will **not** start a new session for the same meeting while the app
  still holds the microphone;
- `DiscardCurrentSession` stops the recorder, waits for the live pass to let go of the files, tells the
  companion (task detection forgets the meeting; its `tasks.json` goes with the folder), deletes the
  screenshots and the session folder. A diarization window still running deletes the folder again when it
  ends, so nothing is left behind.

The flag is cleared when the tracker reports `Ended` or `Switched` ("a discarded meeting is over (or another one
began)").

### Stop and shutdown

`earshot stop`, *Exit Earshot* in the tray, the app's restart, `Ctrl+C` in `--foreground`, closing its console,
or an update all end in `cts.Cancel()`:

```mermaid
sequenceDiagram
    participant C as earshot stop
    participant EV as Stop event
    participant RC as RunEngineAsync
    participant EN as RecordingEngine
    participant WK as Worker
    C->>EV: Set()
    EV->>RC: callback: cts.Cancel()
    RC->>EN: PeriodicTimer throws OperationCanceledException
    EN->>EN: finally: EndSession(discardIfShort: false)<br/>→ session Pending (saved), queued
    EN->>EN: _queue.Writer.TryComplete(), state Stopped
    WK->>WK: drains: token cancelled → skip (stays Pending)
    WK-->>EN: worker ends (a running transcription is<br/>cancelled → back to Pending)
    EN->>EN: StopLive()
    RC->>RC: await all tasks, finally: StatusFile.Delete()
    RC-->>C: process exits, mutex handle closed
    C->>C: polls IsRunningElsewhere() every 250 ms (15 s max)
```

The meeting being recorded is **never lost and never cut short to nothing**: it is finalized and becomes
`Pending`, and the next start transcribes it ("an ongoing recording is finalized and transcribed on the next
start", README). Even a very short one is kept here (`discardIfShort: false`).

### Sleep and hibernation

While the computer sleeps, nothing runs, but the recording `Stopwatch` keeps counting; on wake-up the
`TrackWriter`s would pad both tracks with the whole pause in silence, and the meeting would "end" the next
morning. Commit `d6fa32d` fixed it without any power-event API, by noticing the **gap between ticks**:

```csharp
internal static readonly TimeSpan SleepGapThreshold = TimeSpan.FromSeconds(60);

private void EndSessionAfterSleep(DateTimeOffset now)
{
    // ...
    if (_lastTick is not { } last || now - last < SleepGapThreshold || _current is null)
    {
        return;
    }
    // ...
    EndSessionAt(lastTick, recorded);
}
```

`EndSessionAt` ends the meeting **at the last tick before the gap** and writes in `CutTo` the length recorded at
that tick; the queue cuts each track back to it before the transcription (`WavFile.Truncate`). If the meeting app
still holds the microphone after wake-up, the next tick starts a new
session. The commit reports the real test: "freezing a recording Earshot for 90 s: the first meeting ended at
the freeze with 22 s of audio, and a second one recorded the rest".

### Device switch

| Event | Who notices | What happens |
|---|---|---|
| The meeting app moves to another microphone | `MicActivityTracker` (`CurrentDeviceId`) | `FollowDevices` → `SwitchMicrophone` → the mic capture restarts on that device; the track keeps its clock. |
| The meeting app switches to another output (speakers → headset), with `Audio.FollowAppOutput` on | `MicActivityTracker` (`CurrentOutputDeviceId`) | `FollowDevices` → `SwitchOutput` → the loopback restarts on that output; the track keeps its clock. |
| Windows changes the default output (headset connects), while the loopback is not the app's (`Audio.FollowAppOutput` off, the default, or the app's output unknown) and `Audio.SystemDevice` is not set | `DualTrackRecorder.OnDefaultDeviceChanged` (an `IMMNotificationClient`) | The loopback moves to the new output (commit `0d850aa`: before, "the rest of the meeting had no 'Others' audio"). |
| A device disappears (unplugged) | NAudio `RecordingStopped` | `HandleStopped` → restart on the default after 1 s; at most 20 restarts in a row (`RestartBudget`), the count resets after a minute of stable capture. |
| A pinned device (`Audio.MicDevice`, `Audio.SystemDevice`) | — | Pins are respected: no following. |

The callbacks of Windows come on audio worker threads, which must not block, so every switch is pushed to the
thread pool with `Task.Run`. See [Concurrency and processes](../02-fundamentals/07-concurrency-and-processes.md).

### Meetings back to back

- **Different apps** (you leave a Meet tab and join Teams): when the app that started the session has been gone
  for `GraceSeconds` while another relevant app holds the microphone, the tracker returns `Switched`; the engine
  ends the first session and starts a new one (commit `e4925b2`). Two transcripts.
- **The same app, with a pause of more than 20 s in between**: `Ended`, then `Started`. Two transcripts.
- **The same app, straight into the next call** (the microphone never free for 20 s): the tracker cannot tell
  the meetings apart; they become **one** session and one transcript.

### Transcription is off

With `Transcription.Enabled = false` ("record only"), `SessionTranscriber` saves the configured audio files in
the session folder (`meeting.mp3`, `meeting.me.mp3`...), deletes the WAVs if `Audio.KeepAudio` is off, marks
the session `Done`, and the hook runs with no `EARSHOT_TRANSCRIPT` (commit `8873025`). Live transcription does
not run either, and neither does task detection (it needs transcription: its status says "transcription is off").

### Continuous mode

With `Trigger.Mode = Continuous`, `ContinuousLoopAsync` ticks every second and records "continuous" sessions of
`Trigger.ChunkMinutes` (15) back to back, with no detection. Chunks do not count as "busy" for updates
(`IsBusy`), and silent chunks produce no file.

### An update arrives during a meeting

`UpdateLoopAsync` downloads the new version but waits (`while (engine.IsBusy) await Task.Delay(10 s)`) until no
meeting is being recorded or transcribed. Then it sets `RestartRequest.Pending`, cancels `cts`, and the normal
shutdown runs. After `EngineControl.Release()`, `Program.cs` installs the new executable and starts it with the
same arguments, `EARSHOT_BACKGROUND=1` and `--after-update <old pid>`. The new process waits for the old one to
exit, removes the `.old` file, and starts recording. See [Updates](../03-modules/core-updates.md).

---

## Self-check

1. A meeting lasted 45 s and you took one screenshot. Is it transcribed?
   <details><summary>Answer</summary>Yes. `Finish` discards a session shorter than `MinSessionSeconds` only when it has no screenshots: "A meeting with screenshots is kept however short it was: the user asked for them."</details>
2. Why does the transcript of a meeting appear only a minute or two after it ends, even when it lasted an hour?
   <details><summary>Answer</summary>Live transcription transcribed it every 2 minutes into `ChunkCache` and diarized complete windows into `DiarizationCache`; the final pass reuses all of that, so only the last minutes (plus the 30-s margin) are processed.</details>
3. Earshot is stopped in the middle of a meeting with `earshot stop`. What is the session's status on disk, and when is it transcribed?
   <details><summary>Answer</summary>`EndSession(discardIfShort: false)` finalizes it and `RequeuePending` saves `Pending`; the worker sees the cancelled token and skips it. The next start's `RecoverUnfinished` queues it.</details>
4. How does Earshot notice that the computer slept, and what does it do?
   <details><summary>Answer</summary>Two ticks more than 60 s apart (`SleepGapThreshold`). It ends the meeting at the last tick before the gap, truncates the tracks to what was recorded then, and starts a new session on the next tick if the app still holds the microphone.</details>
5. What stops a meeting whose transcription crashes Earshot from being retried forever?
   <details><summary>Answer</summary>`Attempts` is incremented and saved before each attempt. `RecoverUnfinished` marks a `Transcribing` session with `Attempts ≥ 3` as `Failed` instead of queuing it.</details>
6. Who shows the "Transcript ready" balloon, and how does it know?
   <details><summary>Answer</summary>`TrayIcon`, on its 1-s refresh: it reads `status.json`, and `Notices` sees that `LastTranscript` differs from the previous snapshot.</details>
7. Why does the engine stop the live pass before transcribing a queued meeting?
   <details><summary>Answer</summary>Only one Whisper model is loaded at a time (memory and GPU). The live pass resumes on a later tick, once nothing is being transcribed or waiting.</details>
8. You leave a Google Meet call and, 5 seconds later, join a Teams call. How many transcripts?
   <details><summary>Answer</summary>Two. Chrome stopped being seen while Teams holds the mic; after `GraceSeconds` (20 s) the tracker returns `Switched`. (If it were the same app straight into another call, it would be one.)</details>
9. With task detection on, live passes run every 15 s with a 3-s margin. Is the final transcript different?
   <details><summary>Answer</summary>No. `ChunkCache` keys each chunk by its exact start and end: a chunk cut differently while the meeting went on is simply transcribed again at the end. Only **when** chunks are transcribed changes; diarization keeps its 2-minute pace.</details>
