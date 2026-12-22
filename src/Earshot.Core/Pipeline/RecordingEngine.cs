using System.Threading.Channels;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Diarization;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;

namespace Earshot.Core.Pipeline;

public enum EngineState
{
    Starting,
    Listening,
    Recording,

    /// <summary>The user paused recording (tray menu): meetings are not recorded until <see cref="EngineStatus.PausedUntil"/>.</summary>
    Paused,
    Stopped,
}

/// <summary>Immutable snapshot of the engine, safe to read from the UI thread.</summary>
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

/// <summary>
/// The always-on loop: watches the microphone (or records continuously), records sessions to disk
/// and transcribes them in the background. Sessions are persisted, so anything interrupted by a
/// crash, reboot or update is picked up again on the next start.
/// </summary>
public sealed partial class RecordingEngine
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// A longer gap between two checks means the computer slept or hibernated (or Earshot was frozen):
    /// nothing was recorded meanwhile, so the meeting ends where the gap began.
    /// </summary>
    internal static readonly TimeSpan SleepGapThreshold = TimeSpan.FromSeconds(60);

    /// <summary>
    /// When the meeting app let go of the microphone at least this long before the grace period ran out, the tracks are
    /// cut back to that moment (see <see cref="EndSessionAtRelease"/>).
    /// </summary>
    internal static readonly TimeSpan MinCutAfterRelease = TimeSpan.FromSeconds(10);

    /// <summary>How often the meeting being recorded is transcribed further (see <see cref="TranscriptionOptions.WhileRecording"/>).</summary>
    internal static readonly TimeSpan LivePassInterval = TimeSpan.FromMinutes(2);

    private readonly EarshotOptions _options;
    private readonly IMicUsageSource _micSource;
    private readonly Func<IAudioRecorder> _recorderFactory;
    private readonly SessionStore _store;
    private readonly SessionTranscriber _transcriber;
    private readonly Func<ITranscriber> _transcriberFactory;
    private readonly Func<string, CancellationToken, Task> _describe;
    private LiveTranscription? _live;
    private Task _liveStopping = Task.CompletedTask;

    /// <summary>Completes when the last live transcription let go of every file, its diarization included.</summary>
    private Task _liveReleased = Task.CompletedTask;
    private readonly TimeProvider _time;
    private readonly Channel<SessionInfo> _queue = Channel.CreateUnbounded<SessionInfo>();
    private readonly Lock _gate = new();

    private IAudioRecorder? _recorder;
    private SessionInfo? _current;
    private string? _micDeviceId;
    private string? _outputDeviceId;

    private readonly MeetingTitleSampler _titles;
    private bool _skipCurrentMeeting;
    private DateTimeOffset? _lastTick;
    private TimeSpan _lastTickElapsed;
    private DateTimeOffset _lastStartFailure = DateTimeOffset.MinValue;
    private EngineState _state = EngineState.Starting;
    private string? _lastError;

    /// <summary>Whether live passes are held back because the laptop is on battery (to log each change once).</summary>
    private bool _liveHeldOnBattery;

    // Pause (RecordingEngine.Pause.cs).
    private readonly string? _stateDirectory;
    private DateTimeOffset? _pausedUntil;

    // Transcription queue (RecordingEngine.Queue.cs): the meeting being transcribed, those waiting, those that failed.
    private SessionInfo? _transcribingSession;
    private TranscriptionProgress? _phase;
    private DateTimeOffset? _phaseStartedAt;
    private readonly List<SessionInfo> _waiting = [];
    private readonly List<SessionInfo> _failed = [];
    private string? _lastTranscript;

    public RecordingEngine(
        EarshotOptions options,
        IMicUsageSource micSource,
        Func<IAudioRecorder> recorderFactory,
        Func<ITranscriber> transcriberFactory,
        TimeProvider? time = null,
        string? stateDirectory = null,
        IMeetingTitleSource? titleSource = null,
        Func<VoiceLibrary>? voices = null,
        Func<string, CancellationToken, Task>? describe = null)
    {
        _describe = describe ?? DescribeAsync;
        _titles = new MeetingTitleSampler(titleSource);
        _stateDirectory = stateDirectory;
        _options = options;
        _micSource = micSource;
        _recorderFactory = recorderFactory;
        _time = time ?? TimeProvider.System;
        _store = new SessionStore(options.Output.ExpandedAudioDir);
        _transcriber = new SessionTranscriber(options, _store, transcriberFactory, voices: voices);
        _transcriberFactory = transcriberFactory;
    }

    /// <summary>Raised after a transcript file is written.</summary>
    public event Action<string>? TranscriptWritten;

    /// <summary>
    /// Follows the meetings beside the engine (task detection): sets the pace of the live passes and hears what happens.
    /// Null (or answering null) leaves the engine exactly as on its own.
    /// </summary>
    public IMeetingCompanion? Companion { get; init; }

    /// <summary>
    /// Whether the laptop runs on its battery, read before each live pass when
    /// <see cref="TranscriptionOptions.WhileRecordingOnBattery"/> is off.
    /// </summary>
    public IPowerSource Power { get; init; } = new WindowsPowerSource();

    /// <summary>
    /// True while a meeting is being recorded or sessions wait for / undergo transcription.
    /// Continuous chunks do not count as busy (the mode never stops recording), so updates can
    /// still be applied between transcriptions; the interrupted chunk is resumed after restart.
    /// </summary>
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

    public EngineStatus Status
    {
        get
        {
            lock (_gate)
            {
                return new EngineStatus(
                    _state,
                    _options.Trigger.Mode,
                    _current?.App,
                    _recorder?.Elapsed ?? TimeSpan.Zero,
                    _recorder?.MicLevel ?? 0,
                    _recorder?.SystemLevel ?? 0,
                    _waiting.Count,
                    _transcribingSession?.Id,
                    _phase?.Overall ?? 0,
                    _lastTranscript,
                    _lastError,
                    QueueEntries(),
                    _failed.Select(FailedEntry.From).ToList(),
                    _pausedUntil);
            }
        }
    }

    /// <summary>The meeting being transcribed (with its phase), then the ones waiting, oldest first.</summary>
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

        static QueueEntry Entry(SessionInfo s, TranscriptionPhase phase, double value, int step, int steps, DateTimeOffset? since) =>
            new(s.Id, s.App, s.StartedAt, s.RecordedLength.TotalSeconds, phase, value, step, steps, since);
    }

    /// <summary>
    /// Attaches a screenshot (PNG) to the meeting being recorded, at the current recording time.
    /// Returns null when nothing is being recorded.
    /// </summary>
    public SessionScreenshot? SaveScreenshot(byte[] png, string? window)
    {
        lock (_gate)
        {
            if (_current is null || _recorder is null)
            {
                return null;
            }

            var screenshot = _store.AddScreenshot(_current, _options.Output, _recorder.Elapsed, png, window);
            Log.Info($"Screenshot saved at {Output.TranscriptWriter.FormatTime(screenshot.Offset)}.");
            return screenshot;
        }
    }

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
                    EndSessionAtRelease(tracker.ReleasedAt, now);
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

    /// <summary>
    /// Starts recording the meeting of the app that holds the microphone, from the microphone it uses (and the output
    /// it plays on, when <see cref="AudioOptions.FollowAppOutput"/> is on).
    /// </summary>
    private void StartMeetingSession(MicActivityTracker tracker) =>
        StartSession(tracker.CurrentApp ?? "unknown", continuous: false, tracker.CurrentDeviceId, AppOutput(tracker));

    /// <summary>
    /// The output the meeting app plays on, only when <see cref="AudioOptions.FollowAppOutput"/> is on (read on every
    /// poll, so turning it on or off applies from then on); null records the Windows default output, as always.
    /// </summary>
    private string? AppOutput(MicActivityTracker tracker) =>
        _options.Audio.FollowAppOutput ? tracker.CurrentOutputDeviceId : null;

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

    /// <summary>
    /// The meeting app now captures from another microphone, or plays on another output (speakers to headset):
    /// move the recording there too.
    /// </summary>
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

    /// <summary>Every few seconds while recording, reads the meeting app's windows for the meeting's name.</summary>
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

    /// <summary>
    /// Every <see cref="LivePassInterval"/> of a meeting, transcribes what was recorded so far, while nothing else
    /// is being transcribed (one Whisper model at a time). A <see cref="Companion"/> may ask for another pace.
    /// </summary>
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

            // Task detection needs the live text, so its pace wins over the battery setting.
            if (pace is null && HoldLiveOnBattery())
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

    /// <summary>
    /// True while the laptop is on battery and <see cref="TranscriptionOptions.WhileRecordingOnBattery"/> is off: no live
    /// pass starts. Nothing is lost: the first pass once plugged in (or the transcription after the meeting) covers
    /// everything recorded since the last one.
    /// </summary>
    private bool HoldLiveOnBattery()
    {
        var hold = !_options.Transcription.WhileRecordingOnBattery && Power.OnBattery;
        if (hold != _liveHeldOnBattery)
        {
            _liveHeldOnBattery = hold;
            Log.Info(hold
                ? "On battery: live transcription paused until the computer is plugged in (Transcription.WhileRecordingOnBattery is off)."
                : "Plugged in: live transcription resumes and catches up.");
        }

        return hold;
    }

    /// <summary>The pace the companion asks for; null without one, or when it fails.</summary>
    private LivePace? CompanionPace(SessionInfo session)
    {
        try
        {
            return Companion?.Pace(session);
        }
        catch (Exception ex)
        {
            Log.Warning($"Live transcription pace unavailable: {ex.Message}");
            return null;
        }
    }

    private void OnLivePass(SessionInfo session, LiveTranscript transcript) => Companion?.OnLivePass(session, transcript);

    /// <summary>Tells the companion a meeting is no longer recorded; a failure in it is only logged.</summary>
    private void TellRecordingEnded(SessionInfo session, bool discarded)
    {
        try
        {
            Companion?.OnRecordingEnded(session, discarded);
        }
        catch (Exception ex)
        {
            Log.Warning($"Could not tell that {session.Id} ended: {ex.Message}");
        }
    }

    /// <summary>
    /// Stops the live transcription (if any); the task completes when its model is unloaded. A window still being
    /// diarized goes on (see <see cref="_liveReleased"/>): the transcription that follows waits for it only when
    /// it needs it.
    /// </summary>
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

    private static void WaitForLive(Task stopping, TimeSpan? timeout = null)
    {
        try
        {
            stopping.Wait(timeout ?? TimeSpan.FromSeconds(30));
        }
        catch (AggregateException)
        {
        }
    }

    private void RememberTick(DateTimeOffset now)
    {
        lock (_gate)
        {
            _lastTick = now;
            _lastTickElapsed = _recorder?.Elapsed ?? TimeSpan.Zero;
        }
    }

    /// <summary>
    /// After sleep/hibernation the recording clock jumped ahead and the tracks were padded with the whole
    /// pause in silence. End the meeting where the pause began and cut that silence off; if the meeting app
    /// still holds the microphone, the next check starts a new session.
    /// </summary>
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
        EndSessionAt(lastTick, recorded, "silence of the pause removed");
    }

    /// <summary>
    /// The meeting app let go of the microphone and did not take it back within the grace period: the meeting ended
    /// when it let go. Cut the grace period off the tracks, so what the microphone and speakers picked up after the
    /// call (the room, or the laptop's own microphone once a headset is taken off) is not transcribed.
    /// </summary>
    /// <remarks>
    /// A tail shorter than <see cref="MinCutAfterRelease"/> (a grace period of a few seconds, or none) is kept: it is
    /// about one poll, and cutting it would only make the meeting wait for the live transcription to let go.
    /// </remarks>
    private void EndSessionAtRelease(DateTimeOffset? releasedAt, DateTimeOffset now)
    {
        TimeSpan? recorded = null;
        lock (_gate)
        {
            if (releasedAt is { } at && now - at >= MinCutAfterRelease && _recorder is { } recorder && recorder.Elapsed - (now - at) is var kept && kept > TimeSpan.Zero)
            {
                recorded = kept;
            }
        }

        if (releasedAt is { } endedAt && recorded is { } length)
        {
            Log.Info($"The meeting ended at {endedAt:HH:mm:ss}, when the microphone was released; cutting the {(now - endedAt).TotalSeconds:0} s after it.");
            EndSessionAt(endedAt, length, "grace period after the meeting removed");
        }
        else
        {
            EndSession(discardIfShort: true);
        }
    }

    /// <summary>
    /// Stops recording the current meeting and deletes it (audio and screenshots): it is never transcribed.
    /// The meeting app keeps the microphone, so nothing more is recorded until it lets go (or another meeting starts).
    /// Returns false when nothing was being recorded.
    /// </summary>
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

    /// <summary>
    /// Ends the meeting being recorded: it is transcribed, unless <paramref name="discardIfShort"/> and it lasted less
    /// than <see cref="TriggerOptions.MinSessionSeconds"/> without screenshots.
    /// </summary>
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

    /// <summary>
    /// Ends the meeting being recorded at <paramref name="endedAt"/> (when the computer went to sleep, or when the meeting
    /// app let go of the microphone), cutting its tracks to the <paramref name="recorded"/> time.
    /// </summary>
    private void EndSessionAt(DateTimeOffset endedAt, TimeSpan recorded, string removed)
    {
        if (DetachCurrent() is not { } session)
        {
            return;
        }

        session.EndedAt = endedAt;
        var (_, released) = ReleaseLive();

        // Cutting needs the track to itself, so it also waits for a window being diarized (a minute or so at most).
        WaitForLive(released, TimeSpan.FromMinutes(3));
        foreach (var track in session.Tracks)
        {
            var path = session.TrackPath(track);
            try
            {
                if (File.Exists(path) && WavFile.Truncate(path, recorded))
                {
                    Log.Info($"Cut {session.Id}/{track.FileName} to {recorded:hh\\:mm\\:ss} ({removed}).");
                }
            }
            catch (IOException ex)
            {
                Log.Warning($"Could not cut {session.Id}/{track.FileName} to {recorded:hh\\:mm\\:ss}: {ex.Message}");
            }
        }

        Finish(session, discardIfShort: true);
    }

    /// <summary>Stops recording the meeting and deletes it, audio and screenshots (see <see cref="DiscardCurrent"/>).</summary>
    private void DiscardCurrentSession()
    {
        if (DetachCurrent() is not { } session)
        {
            return;
        }

        session.EndedAt = _time.GetLocalNow();
        var (stopped, released) = ReleaseLive();
        WaitForLive(stopped); // the files are about to be deleted: let the live transcription let go of them first
        Log.Info($"Session {session.Id} discarded by the user ({session.Duration.TotalMinutes:0.#} min, {session.Screenshots.Count} screenshot(s)).");
        TellRecordingEnded(session, discarded: true);
        DeleteScreenshots(session);
        SessionStore.Delete(session);
        if (!released.IsCompleted)
        {
            // A window still being diarized keeps the track open and then saves its result: delete that too.
            _ = released.ContinueWith(_ => SessionStore.Delete(session), TaskScheduler.Default);
        }
    }

    /// <summary>Stops and releases the recorder and takes the meeting it recorded (null when none was being recorded).</summary>
    private SessionInfo? DetachCurrent()
    {
        lock (_gate)
        {
            if (_current is null || _recorder is null)
            {
                return null;
            }

            var session = _current;
            try
            {
                _recorder.Stop();
            }
            catch (Exception ex)
            {
                Log.Error("Error while stopping the recorder.", ex);
            }
            finally
            {
                _recorder.Dispose();
                _recorder = null;
                _current = null;
                _micDeviceId = null;
                _outputDeviceId = null;
                if (_state == EngineState.Recording)
                {
                    _state = EngineState.Listening;
                }
            }

            return session;
        }
    }

    /// <summary>
    /// Stops the live transcription of the meeting that ended: <c>Stopped</c> when its model is unloaded,
    /// <c>Released</c> when a window still being diarized lets go of the track too.
    /// </summary>
    private (Task Stopped, Task Released) ReleaseLive()
    {
        var stopped = StopLive();
        lock (_gate)
        {
            return (stopped, _liveReleased);
        }
    }

    /// <summary>
    /// Queues a meeting that ended for transcription, or, with <paramref name="discardIfShort"/>, deletes it when it
    /// was too short to be one. A meeting with screenshots is kept however short it was: the user asked for them.
    /// </summary>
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

    private static void DeleteScreenshots(SessionInfo session)
    {
        foreach (var screenshot in session.Screenshots)
        {
            try
            {
                File.Delete(screenshot.FullPath(session));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Could not delete a screenshot of {session.Id}: {ex.Message}");
            }
        }

        try
        {
            if (session.OutputBase is { } folder && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void SetState(EngineState state)
    {
        lock (_gate)
        {
            _state = state;
        }
    }
}
