using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diarization;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Diarization;

public class SpeakerAssignerTests
{
    private static TranscriptSegment S(double start, double end, string text) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), "Others", text);

    private static SpeakerTurn T(double start, double end, int speaker) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), speaker);

    [Fact]
    public void Labels_segments_by_largest_overlap_and_numbers_by_first_appearance()
    {
        var result = SpeakerAssigner.Assign(
            [S(0, 4, "a"), S(4.5, 8, "b"), S(8.5, 12, "c")],
            [T(0, 4.2, 7), T(4.2, 8.2, 3), T(8.2, 12, 7)],
            "Pessoa {n}");

        Assert.Equal(["Pessoa 1", "Pessoa 2", "Pessoa 1"], result.Select(s => s.Speaker));
    }

    [Fact]
    public void Segment_spanning_two_turns_goes_to_the_dominant_speaker()
    {
        var result = SpeakerAssigner.Assign([S(0, 10, "x")], [T(0, 2, 0), T(2, 10, 1)], "Speaker {n}");
        Assert.Equal("Speaker 1", result[0].Speaker); // speaker 1 (raw) dominates and is first to appear in the transcript
    }

    [Fact]
    public void Uses_a_nearby_turn_when_boundaries_do_not_overlap_and_keeps_label_when_far()
    {
        var result = SpeakerAssigner.Assign([S(5, 6, "near"), S(30, 31, "far")], [T(6.5, 9, 0)], "Speaker {n}");
        Assert.Equal("Speaker 1", result[0].Speaker);
        Assert.Equal("Others", result[1].Speaker);
    }

    [Fact]
    public void Without_turns_nothing_changes()
    {
        IReadOnlyList<TranscriptSegment> segments = [S(0, 1, "x")];
        Assert.Same(segments, SpeakerAssigner.Assign(segments, [], "Speaker {n}"));
    }
}

public class SessionDiarizationTests
{
    private sealed class FakeTranscriber : ITranscriber
    {
        public string? LoadedRuntime => "Fake";

        public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            IReadOnlyList<TranscriptSegment> result = Path.GetFileName(wavPath) == "me.wav"
                ? [new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), speaker, "Eu falo primeiro.")]
                :
                [
                    new(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5), speaker, "Cliente A falando."),
                    new(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(8), speaker, "Cliente B respondendo."),
                ];
            return Task.FromResult(result);
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeDiarizer(bool fail = false) : ISpeakerDiarizer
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
            return [new(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5.5), 4), new(TimeSpan.FromSeconds(5.5), TimeSpan.FromSeconds(8), 9)];
        }

        public void Dispose()
        {
        }
    }

    private static (EarshotOptions Options, SessionStore Store, SessionInfo Session) Setup(TempDirectory temp, bool diarization)
    {
        var options = new EarshotOptions();
        options.Output.AudioDir = temp.Combine("audio");
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Output.SpeakerLabelTemplate = "Pessoa {n}";
        options.Transcription.Diarization = diarization;
        var store = new SessionStore(options.Output.AudioDir);
        var session = store.Create("teams", DateTimeOffset.Now);
        session.Tracks.Add(new SessionTrack(TrackKind.Me, "me.wav"));
        session.Tracks.Add(new SessionTrack(TrackKind.Others, "others.wav"));
        session.EndedAt = session.StartedAt.AddMinutes(1);
        AudioFactory.WriteSilentWav(Path.Combine(session.Directory, "me.wav"), TimeSpan.FromSeconds(1));
        AudioFactory.WriteSilentWav(Path.Combine(session.Directory, "others.wav"), TimeSpan.FromSeconds(1));
        return (options, store, session);
    }

    [Fact]
    public async Task Other_participants_get_individual_labels()
    {
        using var temp = new TempDirectory();
        var (options, store, session) = Setup(temp, diarization: true);
        var diarizer = new FakeDiarizer();

        var path = await new SessionTranscriber(options, store, () => new FakeTranscriber(), () => diarizer)
            .TranscribeAsync(session, writeWhenEmpty: true, null, CancellationToken.None);

        var text = await File.ReadAllTextAsync(path!);
        Assert.Equal(["others.wav"], diarizer.Calls);
        Assert.Contains("Me:** Eu falo primeiro.", text, StringComparison.Ordinal);
        Assert.Contains("Pessoa 1:** Cliente A falando.", text, StringComparison.Ordinal);
        Assert.Contains("Pessoa 2:** Cliente B respondendo.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disabled_by_default()
    {
        using var temp = new TempDirectory();
        var (options, store, session) = Setup(temp, diarization: false);
        var diarizer = new FakeDiarizer();

        var path = await new SessionTranscriber(options, store, () => new FakeTranscriber(), () => diarizer)
            .TranscribeAsync(session, writeWhenEmpty: true, null, CancellationToken.None);

        Assert.Empty(diarizer.Calls);
        Assert.Contains("Others:** Cliente A falando. Cliente B respondendo.", await File.ReadAllTextAsync(path!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Known_voices_get_their_name_and_the_others_are_numbered()
    {
        using var temp = new TempDirectory();
        var (options, store, session) = Setup(temp, diarization: true);
        var voices = VoiceLibrary.Load(temp.Combine("voices.json"));
        voices.Add("Ana", [0, 1, 0]);

        var path = await new SessionTranscriber(options, store, () => new FakeTranscriber(), () => new FakeDiarizer(), () => voices, () => new FakeEmbedder())
            .TranscribeAsync(session, writeWhenEmpty: true, null, CancellationToken.None);

        var text = await File.ReadAllTextAsync(path!);
        Assert.Contains("Pessoa 1:** Cliente A falando.", text, StringComparison.Ordinal);
        Assert.Contains("Ana:** Cliente B respondendo.", text, StringComparison.Ordinal);

        // Each speaker's print is kept with the meeting, by label, to teach voices from it later.
        var others = Path.Combine(session.Directory, "others.wav");
        Assert.Equal([1f, 0, 0], MeetingVoices.Find(others, "pessoa 1")!);
        Assert.Equal([0f, 1, 0], MeetingVoices.Find(others, "Ana")!);
        Assert.Null(MeetingVoices.Find(others, "Pessoa 2"));
        Assert.Null(MeetingVoices.Find(Path.Combine(session.Directory, "me.wav"), "Me"));
    }

    [Fact]
    public async Task Keeps_the_speakers_prints_even_without_known_voices()
    {
        using var temp = new TempDirectory();
        var (options, store, session) = Setup(temp, diarization: true);
        var voices = VoiceLibrary.Load(temp.Combine("voices.json"));

        var path = await new SessionTranscriber(options, store, () => new FakeTranscriber(), () => new FakeDiarizer(), () => voices, () => new FakeEmbedder())
            .TranscribeAsync(session, writeWhenEmpty: true, null, CancellationToken.None);

        Assert.Contains("Pessoa 2:** Cliente B respondendo.", await File.ReadAllTextAsync(path!), StringComparison.Ordinal);
        Assert.Equal([0f, 1, 0], MeetingVoices.Find(Path.Combine(session.Directory, "others.wav"), "Pessoa 2")!);
    }

    [Fact]
    public async Task A_voice_recognition_failure_keeps_numbered_speakers()
    {
        using var temp = new TempDirectory();
        var (options, store, session) = Setup(temp, diarization: true);
        var voices = VoiceLibrary.Load(temp.Combine("voices.json"));
        voices.Add("Ana", [0, 1, 0]);

        var path = await new SessionTranscriber(options, store, () => new FakeTranscriber(), () => new FakeDiarizer(), () => voices, () => new FakeEmbedder(fail: true))
            .TranscribeAsync(session, writeWhenEmpty: true, null, CancellationToken.None);

        Assert.Contains("Pessoa 2:** Cliente B respondendo.", await File.ReadAllTextAsync(path!), StringComparison.Ordinal);
    }

    /// <summary>Speaker 9 (from 5.5 s) sounds like [0, 1, 0]; everyone else like [1, 0, 0].</summary>
    private sealed class FakeEmbedder(bool fail = false) : IVoiceEmbedder
    {
        public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns) =>
            fail ? throw new InvalidOperationException("speaker model broken")
            : turns[0].Start >= TimeSpan.FromSeconds(5.5) ? [0, 1, 0] : [1, 0, 0];

        public void Dispose()
        {
        }
    }

    [Fact]
    public async Task A_diarization_failure_keeps_the_transcript()
    {
        using var temp = new TempDirectory();
        var (options, store, session) = Setup(temp, diarization: true);

        var path = await new SessionTranscriber(options, store, () => new FakeTranscriber(), () => new FakeDiarizer(fail: true))
            .TranscribeAsync(session, writeWhenEmpty: true, null, CancellationToken.None);

        Assert.Contains("Others:** Cliente A falando.", await File.ReadAllTextAsync(path!), StringComparison.Ordinal);
        Assert.Equal(SessionStatus.Done, session.Status);
    }
}
