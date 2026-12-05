using Earshot.Core.Diarization;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Diarization;

public class VoiceTests
{
    private static SpeakerTurn Turn(double start, double end, int speaker) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), speaker);

    [Fact]
    public void Keeps_voices_by_name_across_loads()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("voices.json");
        var library = VoiceLibrary.Load(path);
        library.Add("Ana", [3, 4]);
        library.Add(" ana ", [4, 3]); // same person, second sample
        library.Add("Bruno", [0, 1]);
        library.Save();

        var loaded = VoiceLibrary.Load(path);
        Assert.Equal(["Ana", "Bruno"], loaded.Voices.Select(v => v.Name));
        var ana = loaded.Find("ANA")!;
        Assert.Equal(2, ana.Samples.Count);
        Assert.Equal([0.6f, 0.8f], ana.Samples[0]); // stored normalized
        Assert.True(loaded.Remove("bruno"));
        Assert.False(loaded.Remove("Carla"));
        Assert.Throws<ArgumentException>(() => loaded.Add("  ", [1]));
        Assert.Empty(VoiceLibrary.Load(temp.Combine("none.json")).Voices);
    }

    [Fact]
    public void Similarity_is_the_cosine_to_the_average_print()
    {
        var voice = new KnownVoice("Ana", [[1, 0], [0, 1]], DateTimeOffset.Now);
        Assert.Equal(1f, VoiceLibrary.Similarity(voice, [1, 1]), 3);
        Assert.Equal(0.707f, VoiceLibrary.Similarity(voice, [1, 0]), 3);
        Assert.Equal(0f, VoiceLibrary.Similarity(voice, [1, 0, 0]));
        Assert.Equal(-1f, VoiceLibrary.Cosine([1, 0], [-2, 0]), 3);
    }

    [Fact]
    public void Each_person_names_one_speaker_the_most_alike_first()
    {
        var voices = new List<KnownVoice>
        {
            new("Ana", [[1, 0, 0]], DateTimeOffset.Now),
            new("Bruno", [[0, 1, 0]], DateTimeOffset.Now),
        };
        var speakers = new Dictionary<int, float[]>
        {
            [1] = [0.9f, 0.1f, 0],   // Ana
            [2] = [0.99f, 0.01f, 0], // even more Ana: gets the name, speaker 1 does not
            [3] = [0.1f, 0.9f, 0.3f], // Bruno
            [4] = [0, 0, 1],          // nobody known
        };

        var matches = SpeakerRecognizer.Match(speakers, voices, 0.5f);

        Assert.Equal(["Ana", "Bruno"], new[] { matches[2].Name, matches[3].Name });
        Assert.False(matches.ContainsKey(1));
        Assert.False(matches.ContainsKey(4));
        Assert.Empty(SpeakerRecognizer.Match(speakers, voices, 0.99999f));
    }

    [Fact]
    public void Voice_prints_come_from_the_longest_turns()
    {
        var turns = new[] { Turn(0, 0.5, 1), Turn(1, 31, 1), Turn(40, 80, 1), Turn(90, 95, 1) };

        var sample = SpeakerRecognizer.Sample(turns, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(1));

        Assert.Equal([Turn(1, 21, 1), Turn(40, 80, 1)], sample); // 40 s + the first 20 s of the 30 s turn
    }

    [Fact]
    public void Each_speaker_gets_a_print_from_their_turns_of_a_second_or_more()
    {
        var turns = new[] { Turn(0, 5, 2), Turn(5, 5.5, 1), Turn(6, 6.9, 1), Turn(7, 12, 2), Turn(13, 15, 3) };
        var embedder = new RecordingEmbedder();

        var prints = SpeakerRecognizer.Prints("track.wav", turns, embedder);

        Assert.Equal([2, 3], prints.Keys); // speaker 1 only said a word or two
        Assert.Equal([[Turn(0, 5, 2), Turn(7, 12, 2)], [], [Turn(13, 15, 3)]], embedder.Asked);
        Assert.Equal(TimeSpan.FromSeconds(1), SpeakerRecognizer.MinTurn);
    }

    [Fact]
    public void Prints_follow_the_order_speakers_first_talk_and_leave_out_those_without_one()
    {
        var turns = new[] { Turn(0, 1, 5), Turn(1, 2, 1), Turn(2, 3, 5), Turn(3, 4, 9) };

        var prints = SpeakerRecognizer.Prints(turns, speaker => speaker.First().Speaker == 1 ? null : [speaker.Count()]);

        Assert.Equal([5, 9], prints.Keys);
        Assert.Equal([2f], prints[5]);
    }

    [Fact]
    public void The_speaker_models_use_fewer_threads_beside_a_meeting()
    {
        var cores = Environment.ProcessorCount;
        Assert.Equal(Math.Clamp(cores / 2, 1, 8), SherpaThreads.For(background: false));
        Assert.Equal(Math.Clamp(cores / 4, 1, 4), SherpaThreads.For(background: true));
    }

    private sealed class RecordingEmbedder : IVoiceEmbedder
    {
        public List<IReadOnlyList<SpeakerTurn>> Asked { get; } = [];

        public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns)
        {
            Asked.Add(turns);
            return turns.Count == 0 ? null : [turns.Count];
        }

        public void Dispose()
        {
        }
    }

    [Fact]
    public void Named_speakers_leave_the_numbers_to_the_others()
    {
        TranscriptSegment Line(double start, string text) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(start + 1), "Others", text);
        var segments = new[] { Line(0, "a"), Line(10, "b"), Line(20, "c") };
        var turns = new[] { Turn(0, 2, 7), Turn(10, 12, 3), Turn(20, 22, 5) };

        var labelled = SpeakerAssigner.Assign(segments, turns, "Speaker {n}", new Dictionary<int, string> { [7] = "Ana" });

        Assert.Equal(["Ana", "Speaker 1", "Speaker 2"], labelled.Select(s => s.Speaker));
    }
}
