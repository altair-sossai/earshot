using System.Diagnostics;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Earshot.Core.Audio;

public interface IAudioRecorder : IDisposable
{
    bool IsRecording { get; }

    TimeSpan Elapsed { get; }

    float MicLevel { get; }

    float SystemLevel { get; }

    /// <summary>
    /// Starts recording into <paramref name="directory"/>; returns the track files that will be produced.
    /// <paramref name="micDeviceId"/> is the microphone the meeting app uses (ignored when the
    /// configuration pins a specific device); <paramref name="outputDeviceId"/> the output it plays the other
    /// participants on (likewise ignored when the configuration pins one).
    /// </summary>
    IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null);

    /// <summary>
    /// The meeting app moved to another microphone (<paramref name="micDeviceId"/>): record from it from now on.
    /// Ignored when the configuration pins a microphone.
    /// </summary>
    void SwitchMicrophone(string micDeviceId)
    {
    }

    /// <summary>
    /// The meeting app now plays on another output (<paramref name="outputDeviceId"/>): loop it back from now on.
    /// Ignored when the configuration pins an output or the other participants are not recorded.
    /// </summary>
    void SwitchOutput(string outputDeviceId)
    {
    }

    void Stop();
}

public enum TrackKind
{
    Me,
    Others,
}

public sealed record RecordedTrack(TrackKind Kind, string FileName);

/// <summary>
/// Records the microphone ("me.wav") and, optionally, everything the computer plays through
/// WASAPI loopback ("others.wav"). Both tracks share one clock so they can be merged later.
/// Both follow the meeting app when they are given: the microphone it captures from and, with
/// <see cref="AudioOptions.FollowAppOutput"/>, the output it plays on, also when it moves to another one
/// mid-meeting. Otherwise (and while the app's device is unknown) the Windows default is recorded and
/// followed when it changes (a Bluetooth headset connects). If a device disappears (headset
/// unplugged), capture restarts on the current default device.
/// </summary>
public sealed class DualTrackRecorder(AudioOptions options) : IAudioRecorder
{
    public const string MicFileName = "me.wav";
    public const string SystemFileName = "others.wav";

    private readonly Stopwatch _clock = new();
    private readonly Lock _gate = new();
    private CaptureTrack? _mic;
    private CaptureTrack? _system;
    private Timer? _padTimer;
    private MMDeviceEnumerator? _deviceEvents;
    private MMDeviceNotificationClient? _deviceNotifications;
    private bool _micFollowsDefault;
    private bool _systemFollowsDefault;

    public bool IsRecording { get; private set; }

    public TimeSpan Elapsed => _clock.Elapsed;

    public float MicLevel => _mic?.Level ?? 0;

    public float SystemLevel => _system?.Level ?? 0;

    public IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null)
    {
        lock (_gate)
        {
            if (IsRecording)
            {
                throw new InvalidOperationException("Already recording.");
            }

            Directory.CreateDirectory(directory);
            _clock.Restart();
            var tracks = new List<RecordedTrack>();

            var micSelector = string.IsNullOrWhiteSpace(options.MicDevice) ? micDeviceId : options.MicDevice;
            _mic = new CaptureTrack(TrackKind.Me, Path.Combine(directory, MicFileName), micSelector, loopback: false, () => _clock.Elapsed);
            try
            {
                _mic.Start();
            }
            catch
            {
                _mic.Dispose();
                _mic = null;
                throw;
            }

            tracks.Add(new RecordedTrack(TrackKind.Me, MicFileName));

            if (options.CaptureSystemAudio)
            {
                var systemSelector = string.IsNullOrWhiteSpace(options.SystemDevice) ? outputDeviceId : options.SystemDevice;
                var system = new CaptureTrack(TrackKind.Others, Path.Combine(directory, SystemFileName), systemSelector, loopback: true, () => _clock.Elapsed);
                try
                {
                    system.Start();
                    _system = system;
                    tracks.Add(new RecordedTrack(TrackKind.Others, SystemFileName));

                    // Loopback is silent (no callbacks) while nothing plays: keep its file growing.
                    _padTimer = new Timer(_ => _system?.PadToClock(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
                }
                catch (Exception ex)
                {
                    // No output device (or it is busy): still record the microphone.
                    system.Dispose();
                    SafeFile.TryDelete(Path.Combine(directory, SystemFileName));
                    Log.Warning($"System audio capture unavailable, recording the microphone only: {ex.Message}");
                }
            }

            _micFollowsDefault = string.IsNullOrWhiteSpace(options.MicDevice) && string.IsNullOrWhiteSpace(micDeviceId);
            _systemFollowsDefault = _system is not null && string.IsNullOrWhiteSpace(options.SystemDevice) && string.IsNullOrWhiteSpace(outputDeviceId);
            if (_micFollowsDefault || _systemFollowsDefault)
            {
                WatchDefaultDevices();
            }

            IsRecording = true;
            return tracks;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (!IsRecording)
            {
                return;
            }

            _padTimer?.Dispose();
            _padTimer = null;
            StopWatchingDefaultDevices();
            _mic?.Stop();
            _system?.Stop();
            _clock.Stop();
            _mic?.Dispose();
            _system?.Dispose();
            _mic = null;
            _system = null;
            IsRecording = false;
        }
    }

    public void SwitchMicrophone(string micDeviceId)
    {
        lock (_gate)
        {
            if (!IsRecording || _mic is not { } mic || !string.IsNullOrWhiteSpace(options.MicDevice) || string.IsNullOrWhiteSpace(micDeviceId))
            {
                return;
            }

            _micFollowsDefault = false;
            if (!string.Equals(mic.DeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
            {
                Log.Info("The meeting app moved to another microphone; recording from it.");
                _ = Task.Run(() => mic.SwitchTo(micDeviceId));
            }
        }
    }

    public void SwitchOutput(string outputDeviceId)
    {
        lock (_gate)
        {
            if (!IsRecording || _system is not { } system || !string.IsNullOrWhiteSpace(options.SystemDevice) || string.IsNullOrWhiteSpace(outputDeviceId))
            {
                return;
            }

            _systemFollowsDefault = false;
            if (!string.Equals(system.DeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
            {
                Log.Info("The meeting app moved to another output; recording the other participants from it.");
                _ = Task.Run(() => system.SwitchTo(outputDeviceId));
            }
        }
    }

    public void Dispose() => Stop();

    /// <summary>Listens for Windows changing the default devices (called on an audio worker thread: never block it).</summary>
    private void WatchDefaultDevices()
    {
        try
        {
            _deviceEvents = new MMDeviceEnumerator();
            _deviceNotifications = _deviceEvents.CreateNotificationClient(useSynchronizationContext: false);
            _deviceNotifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            Log.Warning($"Cannot follow default device changes: {ex.Message}");
            StopWatchingDefaultDevices();
        }
    }

    private void StopWatchingDefaultDevices()
    {
        if (_deviceNotifications is { } notifications)
        {
            notifications.DefaultDeviceChanged -= OnDefaultDeviceChanged;
            notifications.Dispose();
        }

        _deviceEvents?.Dispose();
        _deviceNotifications = null;
        _deviceEvents = null;
    }

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        CaptureTrack? track = null;
        lock (_gate)
        {
            if (!IsRecording)
            {
                return;
            }

            // The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
            if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
            {
                track = _system;
            }
            else if (e.Flow == DataFlow.Capture && e.Role == Role.Communications && _micFollowsDefault)
            {
                track = _mic;
            }
        }

        if (track is null || string.IsNullOrEmpty(e.DeviceId) || string.Equals(track.DeviceId, e.DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _ = Task.Run(() => track.SwitchTo(null));
    }

    private sealed class CaptureTrack(TrackKind kind, string path, string? deviceSelector, bool loopback, Func<TimeSpan> clock) : IDisposable
    {
        private const int MaxRestarts = 20;
        private static readonly TimeSpan StableCapture = TimeSpan.FromMinutes(1);
        private readonly Lock _sync = new();
#pragma warning disable CS0618 // see Start()
        private WasapiCapture? _capture;
#pragma warning restore CS0618
        private TrackWriter? _writer;
        private volatile bool _stopping;
        private readonly RestartBudget _restarts = new(MaxRestarts, StableCapture);

        public float Level => _writer?.Level ?? 0;

        /// <summary>Id of the device being captured (null while restarting).</summary>
        public string? DeviceId { get; private set; }

        public void Start()
        {
            lock (_sync)
            {
                if (_stopping)
                {
                    return;
                }

                StartCapture();
            }
        }

        private void StartCapture()
        {
            // Not disposed here: the capture keeps using the device's audio client.
            var device = AudioDevices.Find(deviceSelector, input: !loopback);
            if (device is null && !string.IsNullOrWhiteSpace(deviceSelector))
            {
                Log.Warning($"{(loopback ? "Output" : "Microphone")} '{deviceSelector}' not found (unplugged, disabled or renamed): using the Windows default.");
                device = AudioDevices.Find(null, input: !loopback);
            }

            if (device is null)
            {
                throw new InvalidOperationException(loopback ? "No audio output device found for loopback capture." : "No microphone found.");
            }

            // NAudio 3 marks the event-based capture classes obsolete in favour of WasapiRecorder;
            // they remain supported and battle-tested. Migrating is tracked as a future improvement.
#pragma warning disable CS0618
            _capture = loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100);
#pragma warning restore CS0618
            if (_writer is null)
            {
                _writer = new TrackWriter(path, _capture.WaveFormat, clock);
            }
            else
            {
                _writer.ChangeInputFormat(_capture.WaveFormat);
            }

            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += OnStopped;
            _capture.StartRecording();
            _restarts.Started(clock());
            DeviceId = device.ID;
            Log.Info($"Capturing {kind} from '{device.FriendlyName}' ({_capture.WaveFormat.SampleRate} Hz, {_capture.WaveFormat.Channels} ch).");
        }

        /// <summary>
        /// Moves the capture to another device (null = the current Windows default); the track keeps
        /// its clock, so the switch leaves at most a short silence.
        /// </summary>
        public void SwitchTo(string? selector)
        {
            lock (_sync)
            {
                if (_stopping)
                {
                    return;
                }

                // Windows raises the change more than once (one per role, sometimes twice): switch once.
                using (var target = AudioDevices.Find(selector, input: !loopback))
                {
                    if (_capture is not null && target is not null && string.Equals(target.ID, DeviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }

                deviceSelector = selector;
                DisposeCapture();
                try
                {
                    StartCapture();
                }
                catch (Exception ex)
                {
                    DisposeCapture();
                    Log.Error($"Could not move {kind} capture to the new device.", ex);
                    ScheduleRestart();
                }
            }
        }

        public void PadToClock() => _writer?.PadToClock();

        public void Stop()
        {
            lock (_sync)
            {
                _stopping = true;
                try
                {
                    _capture?.StopRecording();
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    Log.Warning($"Stopping {kind} capture failed: {ex.Message}");
                }

                _writer?.PadToClock();
            }
        }

        private void OnData(object? sender, WaveInEventArgs e)
        {
            // A capture being replaced may still deliver a buffer in its old format: drop it.
            if (ReferenceEquals(sender, _capture))
            {
                _writer?.Write(e.BufferSpan);
            }
        }

        // Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
        private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));

        private void HandleStopped(object? sender, StoppedEventArgs e)
        {
            lock (_sync)
            {
                if (_stopping || !ReferenceEquals(sender, _capture))
                {
                    return; // stopping, or a capture already replaced by a device switch
                }

                // Device lost (unplugged / default changed): restart on whatever is available now.
                Log.Warning($"{kind} capture stopped unexpectedly: {e.Exception?.Message ?? "no error"}. Restarting.");
                DisposeCapture();
                ScheduleRestart();
            }
        }

        private void ScheduleRestart()
        {
            if (!_restarts.TryTake(clock()))
            {
                Log.Error($"{kind} capture gave up after {MaxRestarts} restarts in a row.");
                return;
            }

            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
                try
                {
                    lock (_sync)
                    {
                        if (_stopping || _capture is not null)
                        {
                            return;
                        }

                        StartCapture();
                    }
                }
                catch (Exception ex)
                {
                    DisposeCapture();
                    Log.Error($"Could not restart {kind} capture.", ex);
                }
            });
        }

        private void DisposeCapture()
        {
            if (_capture is null)
            {
                return;
            }

            var capture = _capture;
            _capture = null;
            DeviceId = null;
            capture.DataAvailable -= OnData;
            capture.RecordingStopped -= OnStopped;
            capture.Dispose();
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _stopping = true;
                DisposeCapture();
                _writer?.Dispose();
            }
        }
    }
}
