using Earshot.Core.Audio;
using Earshot.Core.Diarization;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Diarization;

public class SpeakerLinkerTests
{
    private static LocalSpeaker L(int window, params float[] print) => new(window, print.Length == 0 ? null : print);

    [Fact]
    public void Joins_the_same_voice_across_windows_and_keeps_different_voices_apart()
    {
        var ids = SpeakerLinker.Link(
            [L(0, 1, 0, 0), L(0, 0, 1, 0), L(1, 0.05f, 1, 0), L(1, 1, 0.1f, 0), L(2, 0, 0, 1)],
            minSimilarity: 0.7f);

        Assert.Equal([0, 1, 1, 0, 2], ids);
    }

    [Fact]
    public void Never_joins_two_speakers_of_the_same_window()
    {
        // Same voice twice in window 0: diarization told them apart there, so they stay apart.
        var ids = SpeakerLinker.Link([L(0, 1, 0), L(0, 1, 0.01f), L(1, 1, 0)], minSimilarity: 0.5f);

        Assert.NotEqual(ids[0], ids[1]);
        Assert.Contains(ids[2], new[] { ids[0], ids[1] });
    }

    [Fact]
    public void Voices_less_alike_than_the_threshold_stay_apart()
    {
        // cos = 0.6
        var ids = SpeakerLinker.Link([L(0, 1, 0), L(1, 0.6f, 0.8f)], minSimilarity: 0.7f);
        Assert.Equal([0, 1], ids);

        ids = SpeakerLinker.Link([L(0, 1, 0), L(1, 0.6f, 0.8f)], minSimilarity: 0.5f);
        Assert.Equal([0, 0], ids);
    }

    [Fact]
    public void A_known_number_of_speakers_joins_the_most_alike_until_it_is_reached()
    {
        var speakers = new[] { L(0, 1, 0, 0), L(1, 0.6f, 0.8f, 0), L(2, 0, 0, 1) };

        var ids = SpeakerLinker.Link(speakers, minSimilarity: 0.99f, count: 2);

        Assert.Equal([0, 0, 1], ids);
    }

    [Fact]
    public void A_speaker_without_a_print_stays_on_their_own()
    {
        var ids = SpeakerLinker.Link([L(0, 1, 0), L(1), L(2, 1, 0)], minSimilarity: 0.5f);

        Assert.Equal([0, 1, 0], ids);
    }
}

public class DiarizationWindowsTests
{
    [Fact]
    public void A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter()
    {
        var windows = SherpaSpeakerDiarizer.Windows(TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(10));

        Assert.Equal(
            [(TimeSpan.Zero, TimeSpan.FromMinutes(10)), (TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(20)), (TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(25))],
            windows);
        Assert.Single(SherpaSpeakerDiarizer.Windows(TimeSpan.FromMinutes(7), TimeSpan.FromMinutes(10)));
        Assert.Equal(2, SherpaSpeakerDiarizer.Windows(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(10)).Count);
        Assert.Empty(SherpaSpeakerDiarizer.Windows(TimeSpan.Zero, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Window_minutes_zero_diarizes_the_whole_track_at_once()
    {
        var options = new Earshot.Core.Configuration.EarshotOptions();
        Assert.Equal(TimeSpan.FromMinutes(10), SherpaSpeakerDiarizer.WindowOf(options.Transcription));

        options.Transcription.DiarizationWindowMinutes = 0;
        var window = SherpaSpeakerDiarizer.WindowOf(options.Transcription);
        Assert.Equal([(TimeSpan.Zero, TimeSpan.FromMinutes(75))], SherpaSpeakerDiarizer.Windows(TimeSpan.FromMinutes(75), window));
        Assert.Empty(Earshot.Core.Configuration.ConfigValidator.Validate(options));

        options.Transcription.DiarizationWindowMinutes = 1;
        Assert.Contains(Earshot.Core.Configuration.ConfigValidator.Validate(options), e => e.Contains("DiarizationWindowMinutes", StringComparison.Ordinal));
    }

    [Fact]
    public void The_link_threshold_follows_the_clustering_threshold()
    {
        var options = new Earshot.Core.Configuration.TranscriptionOptions();
        Assert.Equal(0.7f, SherpaSpeakerDiarizer.LinkSimilarity(options), 3);

        // Higher threshold = fewer speakers, in the windows and between them.
        options.DiarizationThreshold = 0.8f;
        Assert.True(SherpaSpeakerDiarizer.LinkSimilarity(options) < 0.7f);
    }

    [Fact]
    public void The_cache_keeps_windows_by_their_exact_bounds_and_settings()
    {
        using var temp = new TempDirectory();
        var wav = temp.Combine("others.wav");
        var turns = new List<SpeakerTurn> { new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), 0), new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9), 1) };
        var prints = new Dictionary<int, float[]> { [0] = [0.5f, -1], [1] = [2, 3] };

        var cache = DiarizationCache.Load(wav, "key-a");
        cache.SetWindow(new DiarizedWindow(TimeSpan.Zero, TimeSpan.FromMinutes(10), turns, prints));
        cache.Save();

        var again = DiarizationCache.Load(wav, "key-a");
        var window = again.Window(TimeSpan.Zero, TimeSpan.FromMinutes(10));
        Assert.NotNull(window);
        Assert.Equal(turns, window.Turns);
        Assert.Equal(prints[1], window.Prints![1]);
        Assert.Null(again.Window(TimeSpan.Zero, TimeSpan.FromMinutes(9)));

        Assert.Equal(0, DiarizationCache.Load(wav, "key-b").Count);
        File.WriteAllText(DiarizationCache.PathFor(wav), "{ broken");
        Assert.Equal(0, DiarizationCache.Load(wav, "key-a").Count);
    }

    [Fact]
    public void An_in_memory_cache_writes_nothing()
    {
        using var temp = new TempDirectory();
        var cache = DiarizationCache.InMemory("key");
        cache.SetWindow(new DiarizedWindow(TimeSpan.Zero, TimeSpan.FromMinutes(1), [], null));
        cache.Save();

        Assert.Empty(Directory.GetFiles(temp.Path));
    }
}

public class LiveDiarizationTests
{
    [Fact]
    public async Task Tracks_that_tell_speakers_apart_are_diarized_after_each_pass()
    {
        using var temp = new TempDirectory();
        var (session, others) = Session(temp);
        using var diarizer = new BlockingDiarizer();
        var live = new LiveTranscription(session, () => new NoTranscriber(), () => diarizer, () => [others]);

        Assert.True(live.TryStartPass(TimeSpan.FromMinutes(12)));
        Assert.True(SpinWait.SpinUntil(() => diarizer.Calls.Count == 1, TimeSpan.FromSeconds(10)));
        diarizer.Release.Set();
        await live.Diarizing;

        Assert.Equal(["others.wav"], diarizer.Calls);
        Assert.Equal(TimeSpan.FromMinutes(10), live.Diarized);
        await live.StopAsync();
    }

    [Fact]
    public async Task Stopping_does_not_wait_for_a_window_being_diarized()
    {
        using var temp = new TempDirectory();
        var (session, others) = Session(temp);
        var diarizer = new BlockingDiarizer();
        var live = new LiveTranscription(session, () => new NoTranscriber(), () => diarizer, () => [others]);
        live.TryStartPass(TimeSpan.FromMinutes(12));
        Assert.True(SpinWait.SpinUntil(() => diarizer.Calls.Count == 1, TimeSpan.FromSeconds(10)));

        // The meeting ends while a window is diarized: the final transcription starts right away.
        await live.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(diarizer.Disposed);

        diarizer.Release.Set();
        await live.Diarizing;
        Assert.True(SpinWait.SpinUntil(() => diarizer.Disposed, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Without_tracks_to_diarize_nothing_is_diarized()
    {
        using var temp = new TempDirectory();
        var (session, _) = Session(temp);
        using var diarizer = new BlockingDiarizer();
        var live = new LiveTranscription(session, () => new NoTranscriber(), () => diarizer, () => []);

        live.TryStartPass(TimeSpan.FromMinutes(12));
        Assert.True(SpinWait.SpinUntil(() => live.Passes == 1, TimeSpan.FromSeconds(10)));
        await live.Diarizing;

        Assert.Empty(diarizer.Calls);
        await live.StopAsync();
    }

    private static (SessionInfo Session, string Others) Session(TempDirectory temp)
    {
        var store = new SessionStore(temp.Combine("audio"));
        var session = store.Create("teams", DateTimeOffset.Now);
        session.Tracks.Add(new SessionTrack(TrackKind.Others, "others.wav"));
        var others = Path.Combine(session.Directory, "others.wav");
        AudioFactory.WriteSilentWav(others, TimeSpan.FromSeconds(1));
        return (session, others);
    }

    private sealed class NoTranscriber : ITranscriber
    {
        public string? LoadedRuntime => null;

        public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TranscriptSegment>>([]);

        public Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) => Task.FromResult(TimeSpan.FromMinutes(11));

        public void Dispose()
        {
        }
    }

    /// <summary>Diarizes one window, which takes until <see cref="Release"/> is set (sherpa cannot be interrupted).</summary>
    private sealed class BlockingDiarizer : ISpeakerDiarizer
    {
        public List<string> Calls { get; } = [];

        public ManualResetEventSlim Release { get; } = new();

        public bool Disposed { get; private set; }

        public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken) => [];

        public TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken)
        {
            lock (Calls)
            {
                Calls.Add(Path.GetFileName(wavPath));
            }

            Release.Wait(TimeSpan.FromSeconds(10));
            return TimeSpan.FromMinutes(10);
        }

        public void Dispose() => Disposed = true;
    }
}
