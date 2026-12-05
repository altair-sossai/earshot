using Earshot.Core.Audio;
using Earshot.Core.Detection;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;

namespace Earshot.Tests.Support;

/// <summary>The apps using the microphone: whatever the test sets.</summary>
internal sealed class FakeMicSource : IMicUsageSource
{
    public volatile IReadOnlyList<MicUsage> Active = [];

    public IReadOnlyList<MicUsage> GetActive() => Active;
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

    public IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null)
    {
        if (fail)
        {
            throw new InvalidOperationException("no microphone");
        }

        LastMicDeviceId = micDeviceId;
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

/// <summary>"Me" says one line at 1 s and "Others" another at 2 s; counts its calls.</summary>
internal sealed class FakeTranscriber : ITranscriber
{
    public int Calls;

    public string? LoadedRuntime => "Fake";

    public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Calls);
        var text = Path.GetFileName(wavPath) == "me.wav" ? "I will handle the deployment." : "Please send the report tomorrow.";
        var start = TimeSpan.FromSeconds(speaker == "Me" ? 1 : 2);
        progress?.Report(1);
        return Task.FromResult<IReadOnlyList<TranscriptSegment>>([new TranscriptSegment(start, start + TimeSpan.FromSeconds(0.5), speaker, text)]);
    }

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
