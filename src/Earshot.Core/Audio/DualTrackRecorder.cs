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

    /// <summary>Starts recording into <paramref name="directory"/>; returns the track files that will be produced.</summary>
    IReadOnlyList<RecordedTrack> Start(string directory);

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
/// If a device disappears (headset unplugged), capture restarts on the current default device.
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

    public bool IsRecording { get; private set; }

    public TimeSpan Elapsed => _clock.Elapsed;

    public float MicLevel => _mic?.Level ?? 0;

    public float SystemLevel => _system?.Level ?? 0;

    public IReadOnlyList<RecordedTrack> Start(string directory)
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

            _mic = new CaptureTrack(TrackKind.Me, Path.Combine(directory, MicFileName), options.MicDevice, loopback: false, () => _clock.Elapsed);
            _mic.Start();
            tracks.Add(new RecordedTrack(TrackKind.Me, MicFileName));

            if (options.CaptureSystemAudio)
            {
                _system = new CaptureTrack(TrackKind.Others, Path.Combine(directory, SystemFileName), options.SystemDevice, loopback: true, () => _clock.Elapsed);
                _system.Start();
                tracks.Add(new RecordedTrack(TrackKind.Others, SystemFileName));

                // Loopback is silent (no callbacks) while nothing plays: keep its file growing.
                _padTimer = new Timer(_ => _system?.PadToClock(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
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

    public void Dispose() => Stop();

    private sealed class CaptureTrack(TrackKind kind, string path, string? deviceSelector, bool loopback, Func<TimeSpan> clock) : IDisposable
    {
        private const int MaxRestarts = 20;
#pragma warning disable CS0618 // see Start()
        private WasapiCapture? _capture;
#pragma warning restore CS0618
        private TrackWriter? _writer;
        private volatile bool _stopping;
        private int _restarts;

        public float Level => _writer?.Level ?? 0;

        public void Start()
        {
            var device = AudioDevices.Find(deviceSelector, input: !loopback)
                ?? (deviceSelector is not null ? AudioDevices.Find(null, input: !loopback) : null)
                ?? throw new InvalidOperationException(loopback ? "No audio output device found for loopback capture." : "No microphone found.");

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
            Log.Info($"Capturing {kind} from '{device.FriendlyName}' ({_capture.WaveFormat.SampleRate} Hz, {_capture.WaveFormat.Channels} ch).");
        }

        public void PadToClock() => _writer?.PadToClock();

        public void Stop()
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

        private void OnData(object? sender, WaveInEventArgs e) => _writer?.Write(e.BufferSpan);

        private void OnStopped(object? sender, StoppedEventArgs e)
        {
            if (_stopping)
            {
                return;
            }

            // Device lost (unplugged / default changed): restart on whatever is available now.
            Log.Warning($"{kind} capture stopped unexpectedly: {e.Exception?.Message ?? "no error"}. Restarting.");
            DisposeCapture();
            if (_restarts++ >= MaxRestarts)
            {
                Log.Error($"{kind} capture gave up after {MaxRestarts} restarts.");
                return;
            }

            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
                if (_stopping)
                {
                    return;
                }

                try
                {
                    Start();
                }
                catch (Exception ex)
                {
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

            _capture.DataAvailable -= OnData;
            _capture.RecordingStopped -= OnStopped;
            _capture.Dispose();
            _capture = null;
        }

        public void Dispose()
        {
            _stopping = true;
            DisposeCapture();
            _writer?.Dispose();
        }
    }
}
