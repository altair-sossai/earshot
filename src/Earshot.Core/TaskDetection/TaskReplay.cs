using System.Diagnostics;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using NAudio.Wave;

namespace Earshot.Core.TaskDetection;

/// <summary>One live pass of a replay: when it ran (meeting time), how far it transcribed and how long Whisper took.</summary>
public sealed record ReplayPass(TimeSpan At, TimeSpan Covered, double WhisperSeconds, int Lines);

/// <summary>What a replay found, and how fast.</summary>
public sealed record ReplayResult(TaskFile Tasks, string TasksPath, IReadOnlyList<ReplayPass> Passes, TimeSpan Length, double Speed);

/// <summary>
/// Plays a recorded meeting again as if it were happening now, to try task detection on it: its tracks are written
/// again little by little into <c>outDir</c>, transcribed live by Whisper at the pace task detection asks for, and read
/// by the language model, exactly as during a meeting; at the end its final transcript (a copy, in <c>outDir</c>) is read.
/// Nothing of the recorded meeting is changed. The clock runs <c>speed</c> times faster than real time, so delays are in
/// meeting time (processing counts <c>speed</c> times: with speed 1 they are exactly what a live meeting would see).
/// </summary>
public static class TaskReplay
{
    public static async Task<ReplayResult> RunAsync(
        EarshotOptions options,
        SessionInfo source,
        string outDir,
        double speed,
        TimeSpan? limit,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        Func<ITranscriber>? transcriber = null,
        Func<EarshotOptions, CancellationToken, Task<ITaskModel>>? model = null)
    {
        var clock = new ReplayClock(speed);
        var session = new SessionInfo
        {
            Id = "replay-" + source.Id,
            App = source.App,
            Title = source.Title,
            StartedAt = clock.Start,
            Directory = Path.Combine(outDir, "session"),
            Tracks = [.. source.Tracks],
        };
        Directory.CreateDirectory(session.Directory);
        var tracks = source.Tracks
            .Where(t => File.Exists(source.TrackPath(t)))
            .Select(t => new ReplayTrack(source.TrackPath(t), session.TrackPath(t)))
            .ToList();
        if (tracks.Count == 0)
        {
            throw new InvalidOperationException($"The meeting {source.Id} has no audio left.");
        }

        var length = tracks.Max(t => t.Length);
        if (limit is { } max && max < length)
        {
            length = max;
        }

        await using var detector = new TaskDetector(options, model, time: clock);
        var labels = new Func<Audio.TrackKind, string>(kind => kind == Audio.TrackKind.Me ? options.Output.MeLabel : options.Output.OthersLabel);
        var live = new LiveTranscription(session, transcriber ?? (() => new WhisperTranscriber(options.Model, options.Transcription)), labelOf: labels, passed: detector.OnLivePass);
        var passes = new List<ReplayPass>();
        try
        {
            var pace = detector.Pace(session) ?? throw new InvalidOperationException(
                "Task detection cannot run: " + (TaskModels.Problem(options) ?? "it is off (TaskDetection.Enabled) or transcription is off") + ".");
            for (var at = pace.Interval; ; at += pace.Interval)
            {
                var now = at < length ? at : length;
                await clock.WaitUntilAsync(now, cancellationToken);
                foreach (var track in tracks)
                {
                    track.WriteUpTo(now);
                }

                var watch = Stopwatch.StartNew();
                if (live.TryStartPass(now, pace.Margin, diarize: false))
                {
                    await live.CurrentPass;
                }

                passes.Add(new ReplayPass(now, live.Covered, watch.Elapsed.TotalSeconds, live.Transcript.Segments.Count));
                progress?.Report($"{TranscriptWriterTime(now)} of {TranscriptWriterTime(length)}: transcribed up to {TranscriptWriterTime(live.Covered)} in {watch.Elapsed.TotalSeconds:0.0}s, {TaskStore.Load(TaskStore.SessionPath(session.Directory))?.Tasks.Count ?? 0} task(s)");
                if (now >= length)
                {
                    break;
                }
            }
        }
        finally
        {
            await live.StopAsync();
            foreach (var track in tracks)
            {
                track.Dispose();
            }
        }

        detector.OnRecordingEnded(session, discarded: false);
        session.EndedAt = session.StartedAt + length;
        string tasksPath;
        if (limit is null && source.TranscriptPath is { } transcript && File.Exists(transcript))
        {
            // The final transcript is the one Earshot wrote for the meeting (a copy: the task file is written next to it).
            var copy = Path.Combine(outDir, Path.GetFileName(transcript));
            File.Copy(transcript, copy, overwrite: true);
            await detector.OnTranscribedAsync(session, copy, cancellationToken);
            tasksPath = TaskStore.PathOf(copy);
        }
        else
        {
            tasksPath = TaskStore.SessionPath(session.Directory);
        }

        var file = TaskStore.Load(tasksPath) ?? new TaskFile();
        return new ReplayResult(file, tasksPath, passes, length, speed);
    }

    private static string TranscriptWriterTime(TimeSpan time) => Output.TranscriptWriter.FormatTime(time);

    /// <summary>A clock that starts now and runs <paramref name="speed"/> times faster.</summary>
    private sealed class ReplayClock(double speed) : TimeProvider
    {
        private readonly long _started = Stopwatch.GetTimestamp();

        public DateTimeOffset Start { get; } = DateTimeOffset.Now;

        public TimeSpan Elapsed => TimeSpan.FromTicks((long)(Stopwatch.GetElapsedTime(_started).Ticks * speed));

        public override DateTimeOffset GetUtcNow() => Start.ToUniversalTime() + Elapsed;

        public async Task WaitUntilAsync(TimeSpan at, CancellationToken cancellationToken)
        {
            var wait = (at - Elapsed) / speed;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
            }
        }
    }

    /// <summary>A recorded track written again into the replay's folder, up to a moment.</summary>
    private sealed class ReplayTrack : IDisposable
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

        public void WriteUpTo(TimeSpan at)
        {
            var target = Math.Min(_reader.Length, (long)(at.TotalSeconds * _reader.WaveFormat.AverageBytesPerSecond) / _reader.WaveFormat.BlockAlign * _reader.WaveFormat.BlockAlign);
            while (_reader.Position < target)
            {
                var read = _reader.Read(_buffer, 0, (int)Math.Min(_buffer.Length, target - _reader.Position));
                if (read <= 0)
                {
                    break;
                }

                _writer.Write(_buffer, 0, read);
            }

            _writer.Flush();
        }

        public void Dispose()
        {
            _writer.Dispose();
            _reader.Dispose();
        }
    }
}
