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
    public void Named_speakers_leave_the_numbers_to_the_others()
    {
        TranscriptSegment Line(double start, string text) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(start + 1), "Others", text);
        var segments = new[] { Line(0, "a"), Line(10, "b"), Line(20, "c") };
        var turns = new[] { Turn(0, 2, 7), Turn(10, 12, 3), Turn(20, 22, 5) };

        var labelled = SpeakerAssigner.Assign(segments, turns, "Speaker {n}", new Dictionary<int, string> { [7] = "Ana" });

        Assert.Equal(["Ana", "Speaker 1", "Speaker 2"], labelled.Select(s => s.Speaker));
    }
}
