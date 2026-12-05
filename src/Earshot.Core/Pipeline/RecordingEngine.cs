using System.Runtime.InteropServices;
using System.Threading.Channels;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Detection;
using Earshot.Core.Diarization;
using Earshot.Core.Diagnostics;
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
public sealed class RecordingEngine
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// A longer gap between two checks means the computer slept or hibernated (or Earshot was frozen):
    /// nothing was recorded meanwhile, so the meeting ends where the gap began.
    /// </summary>
    internal static readonly TimeSpan PauseThreshold = TimeSpan.FromSeconds(60);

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
    private static readonly TimeSpan TitleSampleInterval = TimeSpan.FromSeconds(10);

    private readonly string? _stateDirectory;
    private readonly IMeetingTitleSource? _titleSource;
    private readonly List<string> _titleSamples = [];
    private DateTimeOffset _lastTitleSample = DateTimeOffset.MinValue;
    private DateTimeOffset? _pausedUntil;
    private bool _skipCurrentMeeting;
    private DateTimeOffset? _lastTick;
    private TimeSpan _lastTickElapsed;
    private DateTimeOffset _lastStartFailure = DateTimeOffset.MinValue;
    private int _queued;
    private EngineState _state = EngineState.Starting;
    private string? _transcribing;
    private double _progress;
    private SessionInfo? _transcribingSession;
    private TranscriptionProgress? _phase;
    private DateTimeOffset? _phaseStartedAt;
    private readonly List<SessionInfo> _waiting = [];
    private readonly List<SessionInfo> _failed = [];
    private string? _lastTranscript;
    private string? _lastError;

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
        _titleSource = titleSource;
        _stateDirectory = stateDirectory;
        _options = options;
        _micSource = micSource;
        _recorderFactory = recorderFactory;
        _time = time ?? TimeProvider.System;
        _store = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir));
        _transcriber = new SessionTranscriber(options, _store, transcriberFactory, voices: voices);
        _transcriberFactory = transcriberFactory;
    }

    /// <summary>Raised after a transcript file is written.</summary>
    public event Action<string>? TranscriptWritten;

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
                return _current is { Continuous: false } || _transcribing is not null || Volatile.Read(ref _queued) > 0;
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
                    Volatile.Read(ref _queued),
                    _transcribing,
                    _progress,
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
            new(s.Id, s.App, s.StartedAt, ((s.EndedAt ?? s.StartedAt) - s.StartedAt).TotalSeconds, phase, value, step, steps, since);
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
            _failed.AddRange(_store.All().Where(s => s.Status == SessionStatus.Failed));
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
            StopSession(discardIfShort: false);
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
            EndSessionAfterPause(now);
            EndPauseWhenDue(now);
            var change = tracker.Update(now, _micSource.GetActive());
            if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
            {
                _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
            }

            switch (change)
            {
                case MicActivityEvent.Started:
                    Log.Info($"Microphone in use by '{tracker.CurrentApp}'. Starting session.");
                    StartSession(tracker.CurrentApp ?? "unknown", continuous: false, tracker.CurrentDeviceId);
                    break;
                case MicActivityEvent.Ended:
                    Log.Info("Microphone released. Ending session.");
                    StopSession(discardIfShort: true);
                    break;
                case MicActivityEvent.Switched:
                    Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
                    StopSession(discardIfShort: true);
                    StartSession(tracker.CurrentApp ?? "unknown", continuous: false, tracker.CurrentDeviceId);
                    break;
                case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
                    // A previous start failed (e.g. device busy): try again.
                    StartSession(tracker.CurrentApp ?? "unknown", continuous: false, tracker.CurrentDeviceId);
                    break;
                case MicActivityEvent.None when tracker.CurrentDeviceId is { } deviceId:
                    FollowMicrophone(deviceId);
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
            EndSessionAfterPause(now);
            EndPauseWhenDue(now);
            if (_current is null && now - _lastStartFailure >= RetryDelay)
            {
                StartSession("continuous", continuous: true);
            }
            else if (_current is not null && _recorder is { } recorder && recorder.Elapsed >= chunk)
            {
                StopSession(discardIfShort: false);
                StartSession("continuous", continuous: true);
            }

            TranscribeWhileRecording();
            RememberTick(now);
        }
        while (await timer.WaitForNextTickAsync(cancellationToken));
    }

    private void StartSession(string app, bool continuous, string? micDeviceId = null)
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
                var tracks = recorder.Start(session.Directory, micDeviceId);
                session.Tracks.AddRange(tracks.Select(t => new SessionTrack(t.Kind, t.FileName)));
                _store.Save(session);
                _current = session;
                _recorder = recorder;
                _micDeviceId = micDeviceId;
                _titleSamples.Clear();
                _lastTitleSample = DateTimeOffset.MinValue;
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

    /// <summary>The meeting app now captures from another microphone: move the recording there too.</summary>
    private void FollowMicrophone(string deviceId)
    {
        lock (_gate)
        {
            if (_recorder is null || string.Equals(_micDeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _micDeviceId = deviceId;
            try
            {
                _recorder.SwitchMicrophone(deviceId);
            }
            catch (Exception ex)
            {
                Log.Error("Could not follow the meeting app to its new microphone.", ex);
            }
        }
    }

    /// <summary>Every few seconds while recording, reads the meeting app's windows for the meeting's name.</summary>
    private void SampleTitle(DateTimeOffset now, MicUsage? app)
    {
        if (_titleSource is null || app is null || now - _lastTitleSample < TitleSampleInterval)
        {
            return;
        }

        _lastTitleSample = now;
        IReadOnlyList<string> windows;
        try
        {
            windows = _titleSource.WindowTitles(app);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ExternalException)
        {
            return;
        }

        var titles = windows.Select(w => MeetingTitle.FromWindowTitle(app.AppName, w)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        lock (_gate)
        {
            if (_current is not { } session || titles.Count == 0)
            {
                return;
            }

            _titleSamples.AddRange(titles);
            var best = MeetingTitle.MostSeen(_titleSamples);
            if (best != session.Title)
            {
                session.Title = best;
                _store.Save(session);
                Log.Info($"Meeting name from the {app.AppName} window: {best}.");
            }
        }
    }

    /// <summary>
    /// Every <see cref="LivePassInterval"/> of a meeting, transcribes what was recorded so far, while nothing else
    /// is being transcribed (one Whisper model at a time).
    /// </summary>
    private void TranscribeWhileRecording()
    {
        lock (_gate)
        {
            var recorded = _recorder?.Elapsed ?? TimeSpan.Zero;
            if (!_options.Transcription.Enabled || !_options.Transcription.WhileRecording || _current is null ||
                _transcribing is not null || Volatile.Read(ref _queued) > 0 || recorded < LivePassInterval)
            {
                return;
            }

            var session = _current;
            var live = _live ??= new LiveTranscription(
                session,
                _transcriberFactory,
                _transcriber.CreateLiveDiarizer,
                () => _transcriber.DiarizationPaths(session));
            if (live.LastPass is not { } last || recorded - last >= LivePassInterval)
            {
                live.TryStartPass(recorded);
            }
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
    private void EndSessionAfterPause(DateTimeOffset now)
    {
        DateTimeOffset lastTick;
        TimeSpan recorded;
        lock (_gate)
        {
            if (_lastTick is not { } last || now - last < PauseThreshold || _current is null)
            {
                return;
            }

            lastTick = last;
            recorded = _lastTickElapsed;
        }

        Log.Info($"No check for {(now - lastTick).TotalMinutes:0.#} min (the computer slept or Earshot was paused): the meeting ends at {lastTick:HH:mm:ss}; if the microphone is still in use, a new one starts now.");
        StopSession(discardIfShort: true, endedAt: lastTick, trimTo: recorded);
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

        StopSession(discardIfShort: false, delete: true);
        return true;
    }

    /// <summary>Stops recording now (what was recorded is transcribed) and records nothing until <paramref name="duration"/> passes or <see cref="Resume"/>.</summary>
    public void Pause(TimeSpan duration) => PauseUntil(_time.GetLocalNow() + duration, save: true);

    private void PauseUntil(DateTimeOffset until, bool save)
    {
        lock (_gate)
        {
            _pausedUntil = until;
        }

        StopSession(discardIfShort: true);
        SetState(EngineState.Paused);
        if (save)
        {
            SavePause();
        }

        Log.Info($"Recording paused until {until:HH:mm}.");
    }

    public void Resume()
    {
        lock (_gate)
        {
            if (_pausedUntil is null)
            {
                return;
            }

            _pausedUntil = null;
            if (_state == EngineState.Paused)
            {
                _state = EngineState.Listening;
            }
        }

        SavePause();
        Log.Info("Recording resumed.");
    }

    private void EndPauseWhenDue(DateTimeOffset now)
    {
        DateTimeOffset? until;
        lock (_gate)
        {
            until = _pausedUntil;
        }

        if (until is { } end && now >= end)
        {
            Resume();
        }
    }

    /// <summary>
    /// Applies the pause saved in the state folder (by an earlier run, or by "earshot pause" / "earshot resume"):
    /// a pause survives a restart (e.g. an automatic update), so Earshot does not start recording by surprise.
    /// </summary>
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

    private void SavePause()
    {
        if (_stateDirectory is null)
        {
            return;
        }

        DateTimeOffset? until;
        lock (_gate)
        {
            until = _pausedUntil;
        }

        if (until is { } value)
        {
            PauseState.Write(_stateDirectory, value);
        }
        else
        {
            PauseState.Clear(_stateDirectory);
        }
    }

    private void StopSession(bool discardIfShort, DateTimeOffset? endedAt = null, TimeSpan? trimTo = null, bool delete = false)
    {
        SessionInfo session;
        lock (_gate)
        {
            if (_current is null || _recorder is null)
            {
                return;
            }

            session = _current;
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
                if (_state == EngineState.Recording)
                {
                    _state = EngineState.Listening;
                }
            }
        }

        session.EndedAt = endedAt ?? _time.GetLocalNow();
        var liveStopped = StopLive();
        Task released;
        lock (_gate)
        {
            released = _liveReleased;
        }

        if (delete || trimTo is not null || (discardIfShort && !liveStopped.IsCompleted))
        {
            // Files are about to be deleted or cut: let the live transcription let go of them first. Cutting
            // needs the track to itself, so it also waits for a window being diarized (a minute or so at most).
            WaitForLive(trimTo is null ? liveStopped : released, trimTo is null ? null : TimeSpan.FromMinutes(3));
        }

        if (delete)
        {
            Log.Info($"Session {session.Id} discarded by the user ({session.Duration.TotalMinutes:0.#} min, {session.Screenshots.Count} screenshot(s)).");
            DeleteScreenshots(session);
            SessionStore.Delete(session);
            if (!released.IsCompleted)
            {
                // A window still being diarized keeps the track open and then saves its result: delete that too.
                _ = released.ContinueWith(_ => SessionStore.Delete(session), TaskScheduler.Default);
            }

            return;
        }

        if (trimTo is { } keep)
        {
            foreach (var track in session.Tracks)
            {
                var path = Path.Combine(session.Directory, track.FileName);
                try
                {
                    if (File.Exists(path) && WavFile.Truncate(path, keep))
                    {
                        Log.Info($"Cut {session.Id}/{track.FileName} to {keep:hh\\:mm\\:ss} (silence of the pause removed).");
                    }
                }
                catch (IOException ex)
                {
                    Log.Warning($"Could not cut the pause from {session.Id}/{track.FileName}: {ex.Message}");
                }
            }
        }

        // A meeting with screenshots is kept however short it was: the user asked for them.
        if (discardIfShort && session.Screenshots.Count == 0 && session.Duration < TimeSpan.FromSeconds(_options.Trigger.MinSessionSeconds))
        {
            Log.Info($"Session {session.Id} lasted {session.Duration.TotalSeconds:0}s (< {_options.Trigger.MinSessionSeconds}s): discarded.");
            SessionStore.Delete(session);
            return;
        }

        session.Status = SessionStatus.Pending;
        _store.Save(session);
        Enqueue(session);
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

            session.Status = SessionStatus.Pending;
            _store.Save(session);
            Log.Info($"Resuming unfinished session {session.Id}.");
            Enqueue(session);
        }
    }

    private static DateTimeOffset LastWrite(SessionInfo session)
    {
        var times = Directory.EnumerateFiles(session.Directory, "*.wav").Select(File.GetLastWriteTime).ToList();
        return times.Count > 0 ? times.Max() : session.StartedAt;
    }

    private void Enqueue(SessionInfo session)
    {
        lock (_gate)
        {
            _waiting.Add(session);
        }

        Interlocked.Increment(ref _queued);
        if (!_queue.Writer.TryWrite(session))
        {
            Interlocked.Decrement(ref _queued);
            lock (_gate)
            {
                _waiting.Remove(session);
            }
        }
    }

    private async Task WorkerLoopAsync(CancellationToken cancellationToken)
    {
        await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
        {
            string? written = null;
            Interlocked.Decrement(ref _queued);
            lock (_gate)
            {
                _waiting.Remove(session);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                continue; // stays Pending on disk; resumed on next start
            }

            lock (_gate)
            {
                _transcribing = session.Id;
                _transcribingSession = session;
                _progress = 0;
                _phase = null;
                _phaseStartedAt = _time.GetUtcNow();
            }

            try
            {
                // One model at a time: stop transcribing the meeting being recorded (it resumes afterwards).
                await StopLive();
                var progress = new InlineProgress<TranscriptionProgress>(p =>
                {
                    lock (_gate)
                    {
                        if (p.Phase != _phase?.Phase)
                        {
                            _phaseStartedAt = _time.GetUtcNow();
                        }

                        _phase = p;
                        _progress = p.Overall;
                    }
                });
                var path = await _transcriber.TranscribeAsync(session, writeWhenEmpty: !session.Continuous, progress, cancellationToken);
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
            finally
            {
                lock (_gate)
                {
                    _transcribing = null;
                    _transcribingSession = null;
                    _phase = null;
                    _phaseStartedAt = null;
                    _progress = 0;
                }
            }

            if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await _describe(written, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    Log.Warning($"Could not write the details of {Path.GetFileName(written)}: {ex.Message}");
                }
            }
        }
    }

    /// <summary>
    /// Writes the meeting's subject, tags, people and summary with the local language model ("Details.Generate"),
    /// after its transcript, in the same queue so meetings are handled one at a time.
    /// </summary>
    private async Task DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
    {
        if (DetailsCatalog.Missing(_options) is { Count: > 0 } missing)
        {
            Log.Warning($"Meeting details are on, but {string.Join(" and ", missing.Select(m => m.Name))} is not downloaded: download it on the Models page or with 'earshot details download'.");
            return;
        }

        await DetailsGenerator.DescribeAllAsync(_options, [transcriptPath], null, cancellationToken);
    }

    /// <summary>
    /// Queues every failed meeting for transcription again (fresh attempts). Returns how many were queued.
    /// Reads them from disk, so meetings marked as failed by an earlier run are included.
    /// </summary>
    public int RetryFailed()
    {
        var failed = _store.All().Where(s => s.Status == SessionStatus.Failed).ToList();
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
            session.Status = SessionStatus.Pending;
            session.Attempts = 0;
            session.Error = null;
            _store.Save(session);
            Log.Info($"Retrying the transcription of {session.Id}.");
            Enqueue(session);
        }

        return failed.Count;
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

    private void SetState(EngineState state)
    {
        lock (_gate)
        {
            _state = state;
        }
    }
}
