using Earshot.Core.Audio;
using Earshot.Core.Detection;
using Earshot.Core.Diarization;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;

namespace Earshot.Tests.Support;

/// <summary>The apps using the microphone: whatever the test sets.</summary>
internal sealed class FakeMicSource : IMicUsageSource
{
    private int _polls;

    public volatile IReadOnlyList<MicUsage> Active = [];

    /// <summary>How many times the engine has looked at the microphone: once at the start of each of its polls.</summary>
    public int Polls => Volatile.Read(ref _polls);

    public IReadOnlyList<MicUsage> GetActive()
    {
        Interlocked.Increment(ref _polls);
        return Active;
    }
}

/// <summary>A recorder that writes one second of silence per track when it stops (or fails to start).</summary>
internal sealed class FakeRecorder(bool fail = false, Func<TimeSpan>? elapsed = null) : IAudioRecorder
{
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private string? _directory;

    public bool IsRecording { get; private set; }

    public TimeSpan Elapsed => elapsed?.Invoke() ?? _clock.Elapsed;

    public float MicLevel => 0.5f;

    public float SystemLevel => 0.1f;

    public string? LastMicDeviceId { get; private set; }

    public List<string> Switches { get; } = [];

    public void SwitchMicrophone(string micDeviceId) => Switches.Add(micDeviceId);

    public string? LastOutputDeviceId { get; private set; }

    public List<string> OutputSwitches { get; } = [];

    public void SwitchOutput(string outputDeviceId) => OutputSwitches.Add(outputDeviceId);

    public IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null)
    {
        if (fail)
        {
            throw new InvalidOperationException("no microphone");
        }

        LastMicDeviceId = micDeviceId;
        LastOutputDeviceId = outputDeviceId;
        _directory = directory;
        if (elapsed is not null)
        {
            // A recording that has been going on for a while: its tracks already exist.
            AudioFactory.WriteSilentWav(Path.Combine(directory, "me.wav"), TimeSpan.FromSeconds(1));
            AudioFactory.WriteSilentWav(Path.Combine(directory, "others.wav"), TimeSpan.FromSeconds(1));
        }

        _clock.Start();
        IsRecording = true;
        return [new RecordedTrack(TrackKind.Me, "me.wav"), new RecordedTrack(TrackKind.Others, "others.wav")];
    }

    public void Stop()
    {
        if (_directory is null || !IsRecording)
        {
            return;
        }

        AudioFactory.WriteSilentWav(Path.Combine(_directory, "me.wav"), TimeSpan.FromSeconds(1));
        AudioFactory.WriteSilentWav(Path.Combine(_directory, "others.wav"), TimeSpan.FromSeconds(1));
        IsRecording = false;
    }

    public void Dispose() => Stop();
}

/// <summary>
/// A transcriber that answers each track from a script (given the track's file name and speaker), counting its calls. It reports
/// half of a track done, waits for <see cref="Gate"/> when there is one, then reports the track done.
/// </summary>
internal sealed class ScriptedTranscriber(Func<string, string, IReadOnlyList<TranscriptSegment>> script) : ITranscriber
{
    public int Calls;

    public string? LoadedRuntime { get; init; } = "Fake";

    /// <summary>Each track waits for this task before it is done.</summary>
    public Task? Gate { get; init; }

    /// <summary>How far a live pass says the track is transcribed.</summary>
    public TimeSpan Pretranscribed { get; init; }

    /// <summary>"Me" says one line at 1 s and "Others" another at 2 s.</summary>
    public static ScriptedTranscriber Meeting() => new((file, speaker) =>
    {
        var text = file == "me.wav" ? "I will handle the deployment." : "Please send the report tomorrow.";
        var start = TimeSpan.FromSeconds(speaker == "Me" ? 1 : 2);
        return [new TranscriptSegment(start, start + TimeSpan.FromSeconds(0.5), speaker, text)];
    });

    public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Calls);
        progress?.Report(0.5);
        if (Gate is not null)
        {
            await Gate.WaitAsync(cancellationToken);
        }

        progress?.Report(1);
        return script(Path.GetFileName(wavPath), speaker);
    }

    public Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) => Task.FromResult(Pretranscribed);

    public void Dispose()
    {
    }
}

/// <summary>A diarizer that finds the same turns in every track (or fails), noting each track it was given.</summary>
internal sealed class StubDiarizer(IReadOnlyList<SpeakerTurn> turns, bool fail = false) : ISpeakerDiarizer
{
    public List<string> Calls { get; } = [];

    public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Calls.Add(Path.GetFileName(wavPath));
        if (fail)
        {
            throw new InvalidOperationException("model broken");
        }

        progress?.Report(0.5);
        return turns;
    }

    public void Dispose()
    {
    }
}

/// <summary>A window being diarized while recording, which goes on until <see cref="Finish"/> (it cannot be cancelled).</summary>
internal sealed class SlowLiveDiarizer : ISpeakerDiarizer
{
    private readonly ManualResetEventSlim _finished = new();
    private volatile bool _diarizing;

    public bool Diarizing => _diarizing;

    public void Finish() => _finished.Set();

    public TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken)
    {
        _diarizing = true;
        _finished.Wait(TimeSpan.FromSeconds(60), CancellationToken.None);
        _diarizing = false;
        return TimeSpan.Zero;
    }

    public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken) => [];

    public void Dispose()
    {
    }
}

/// <summary>Writes down every live pass, final pass and dispose, tagged with the instance's number.</summary>
internal sealed class LiveFakeTranscriber(List<string> events, int id) : ITranscriber
{
    public string? LoadedRuntime => "Fake";

    public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Add($"final#{id} {Path.GetFileName(wavPath)}");
        return Task.FromResult<IReadOnlyList<TranscriptSegment>>([new TranscriptSegment(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), speaker, "Hello.")]);
    }

    public Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken)
    {
        Add($"live#{id} {Path.GetFileName(wavPath)}");
        return Task.FromResult(TimeSpan.FromMinutes(1));
    }

    public void Dispose() => Add($"dispose#{id}");

    private void Add(string entry)
    {
        lock (events)
        {
            events.Add(entry);
        }
    }
}

/// <summary>The meeting app's window titles: whatever the test sets.</summary>
internal sealed class FakeTitles : IMeetingTitleSource
{
    public IReadOnlyList<string> Titles { get; set; } = [];

    public IReadOnlyList<string> WindowTitles(MicUsage app) => Titles;
}

/// <summary>The real clock, moved forward by <see cref="Offset"/> (a laptop that slept, a pause that ran out).</summary>
internal sealed class JumpingTime : TimeProvider
{
    public TimeSpan Offset { get; set; }

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
}
