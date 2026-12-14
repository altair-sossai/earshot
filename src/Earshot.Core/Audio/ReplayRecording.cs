using System.Diagnostics;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using NAudio.Wave;

namespace Earshot.Core.Audio;

/// <summary>A recorded track written again into another folder, up to a moment, as if it were being recorded.</summary>
internal sealed class ReplayTrack : IDisposable
{
    private readonly WaveFileReader _reader;
    private readonly WaveFileWriter _writer;
    private readonly byte[] _buffer = new byte[64 * 1024];

    public ReplayTrack(string from, string to)
    {
        _reader = new WaveFileReader(from);
        _writer = new WaveFileWriter(to, _reader.WaveFormat);
    }

    public TimeSpan Length => _reader.TotalTime;

    /// <summary>Loudness (0 to 1) of the last part written, for the level meters.</summary>
    public float Level { get; private set; }

    public void WriteUpTo(TimeSpan at)
    {
        var format = _reader.WaveFormat;
        var target = Math.Min(_reader.Length, (long)(at.TotalSeconds * format.AverageBytesPerSecond) / format.BlockAlign * format.BlockAlign);
        var peak = 0;
        while (_reader.Position < target)
        {
            var read = _reader.Read(_buffer, 0, (int)Math.Min(_buffer.Length, target - _reader.Position));
            if (read <= 0)
            {
                break;
            }

            if (format.BitsPerSample == 16)
            {
                for (var i = 0; i + 1 < read; i += 2)
                {
                    peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(_buffer, i)));
                }
            }

            _writer.Write(_buffer, 0, read);
        }

        Level = peak / 32768f;
        _writer.Flush();
    }

    public void Dispose()
    {
        _writer.Dispose();
        _reader.Dispose();
    }
}

/// <summary>
/// For trying Earshot end to end without a real call: a recorded meeting plays again as the meeting being recorded.
/// A fake meeting app holds the microphone while it lasts, and the "recorder" writes its tracks little by little, so the
/// real engine, live transcription, task detection, tray and app all run on it. Only in a test copy of Earshot
/// (<c>EARSHOT_HOME</c> set) and only when <c>EARSHOT_REPLAY</c> names a recorded meeting's folder.
/// </summary>
public sealed class ReplayRecording : IMicUsageSource, IMeetingTitleSource
{
    public const string Variable = "EARSHOT_REPLAY";

    public const string SpeedVariable = "EARSHOT_REPLAY_SPEED";

    public const string MinutesVariable = "EARSHOT_REPLAY_MINUTES";

    /// <summary>The fake meeting app that "uses the microphone" during the replay.</summary>
    public static readonly MicUsage App = new("meeting-replay", "meeting-replay", IsPackaged: true);

    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(3);

    private readonly SessionInfo _source;
    private readonly double _speed;
    private readonly TimeSpan _length;
    private readonly long _created = Stopwatch.GetTimestamp();
    private Recorder? _recorder;

    private ReplayRecording(SessionInfo source, double speed, TimeSpan? limit)
    {
        _source = source;
        _speed = speed;
        using var probe = new WaveFileReader(source.TrackPath(source.Tracks[0]));
        _length = limit is { } max && max < probe.TotalTime ? max : probe.TotalTime;
    }

    public string Title => _source.Title ?? _source.Id;

    /// <summary>The replay asked for by the environment, or null (also when this is not a test copy).</summary>
    public static ReplayRecording? FromEnvironment()
    {
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } folder ||
            Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable) is not { Length: > 0 })
        {
            return null;
        }

        var session = new SessionStore(Path.GetDirectoryName(Path.GetFullPath(folder))!).Load(folder)
            ?? throw new InvalidOperationException($"No recorded meeting in {folder}.");
        var speed = double.TryParse(Environment.GetEnvironmentVariable(SpeedVariable), System.Globalization.CultureInfo.InvariantCulture, out var s) && s is > 0 and <= 20 ? s : 1;
        TimeSpan? limit = int.TryParse(Environment.GetEnvironmentVariable(MinutesVariable), out var m) && m > 0 ? TimeSpan.FromMinutes(m) : null;
        Log.Info($"Replaying the recorded meeting {session.Id} ({session.Title}) at {speed}x as if it were happening now.");
        return new ReplayRecording(session, speed, limit);
    }

    /// <summary>The fake app holds the microphone from a few seconds after start until the meeting has played.</summary>
    public IReadOnlyList<MicUsage> GetActive()
    {
        var started = Stopwatch.GetElapsedTime(_created) >= StartDelay;
        var done = _recorder is { } recorder && recorder.Elapsed >= _length;
        return started && !done ? [App] : [];
    }

    public IAudioRecorder CreateRecorder() => _recorder = new Recorder(this);

    /// <summary>The recorded meeting's title, as the window of its app.</summary>
    public IReadOnlyList<string> WindowTitles(MicUsage app) => [Title];

    private sealed class Recorder(ReplayRecording replay) : IAudioRecorder
    {
        private readonly List<ReplayTrack> _tracks = [];
        private long _started;
        private Timer? _timer;

        public bool IsRecording => _timer is not null;

        public TimeSpan Elapsed
        {
            get
            {
                var elapsed = _started == 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)(Stopwatch.GetElapsedTime(_started).Ticks * replay._speed));
                return elapsed < replay._length ? elapsed : replay._length;
            }
        }

        public float MicLevel => _tracks.Count > 0 ? _tracks[0].Level : 0;

        public float SystemLevel => _tracks.Count > 1 ? _tracks[1].Level : 0;

        public IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null)
        {
            var recorded = new List<RecordedTrack>();
            foreach (var track in replay._source.Tracks.Where(t => File.Exists(replay._source.TrackPath(t))))
            {
                _tracks.Add(new ReplayTrack(replay._source.TrackPath(track), Path.Combine(directory, track.FileName)));
                recorded.Add(new RecordedTrack(track.Kind, track.FileName));
            }

            _started = Stopwatch.GetTimestamp();
            _timer = new Timer(_ => Write(), null, TimeSpan.Zero, TimeSpan.FromMilliseconds(500));
            return recorded;
        }

        private void Write()
        {
            lock (_tracks)
            {
                if (_timer is null)
                {
                    return;
                }

                foreach (var track in _tracks)
                {
                    track.WriteUpTo(Elapsed);
                }
            }
        }

        public void Stop()
        {
            lock (_tracks)
            {
                _timer?.Dispose();
                _timer = null;
                foreach (var track in _tracks)
                {
                    track.WriteUpTo(Elapsed);
                    track.Dispose();
                }

                _tracks.Clear();
            }
        }

        public void Dispose() => Stop();
    }
}
