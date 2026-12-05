namespace Earshot.Core.Diarization;

/// <summary>Puts names on diarized speakers whose voice matches a known one.</summary>
public static class SpeakerRecognizer
{
    /// <summary>
    /// Pairs speakers (by their voice print) with known voices: the most alike pair first, each person and each
    /// speaker used once, and only pairs at least <paramref name="threshold"/> alike.
    /// </summary>
    public static IReadOnlyDictionary<int, (string Name, float Score)> Match(
        IReadOnlyDictionary<int, float[]> speakers,
        IReadOnlyList<KnownVoice> voices,
        float threshold)
    {
        var pairs = speakers
            .SelectMany(s => voices.Select(v => (Speaker: s.Key, Voice: v.Name, Score: VoiceLibrary.Similarity(v, s.Value))))
            .Where(p => p.Score >= threshold)
            .OrderByDescending(p => p.Score);
        var result = new Dictionary<int, (string, float)>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (speaker, voice, score) in pairs)
        {
            if (!result.ContainsKey(speaker) && used.Add(voice))
            {
                result[speaker] = (voice, score);
            }
        }

        return result;
    }

    /// <summary>How much of each speaker's speech their voice print is taken from.</summary>
    public static readonly TimeSpan SampleLength = TimeSpan.FromSeconds(60);

    /// <summary>The shortest turn a voice print is taken from: shorter ones are mostly a word or a noise.</summary>
    public static readonly TimeSpan MinTurn = TimeSpan.FromSeconds(1);

    /// <summary>The voice print of each speaker of a diarized track (speakers with too little speech are left out).</summary>
    public static Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns, IVoiceEmbedder embedder) =>
        Prints(turns, speaker => embedder.Embed(wavPath, Sample(speaker, SampleLength, MinTurn)));

    /// <summary>
    /// The voice print <paramref name="print"/> makes of each speaker's turns, in the order they first speak (a speaker
    /// it gives null for is left out): e.g. one that tries shorter turns when the longer ones are too few.
    /// </summary>
    public static Dictionary<int, float[]> Prints(IReadOnlyList<SpeakerTurn> turns, Func<IEnumerable<SpeakerTurn>, float[]?> print)
    {
        var prints = new Dictionary<int, float[]>();
        foreach (var speaker in turns.GroupBy(t => t.Speaker))
        {
            if (print(speaker) is { } value)
            {
                prints[speaker.Key] = value;
            }
        }

        return prints;
    }

    /// <summary>Names the speakers of a diarized track whose voice matches a known one (speaker → name and similarity).</summary>
    public static IReadOnlyDictionary<int, (string Name, float Score)> Recognize(
        string wavPath,
        IReadOnlyList<SpeakerTurn> turns,
        IReadOnlyList<KnownVoice> voices,
        IVoiceEmbedder embedder,
        float threshold) =>
        voices.Count == 0 || turns.Count == 0
            ? new Dictionary<int, (string, float)>()
            : Match(Prints(wavPath, turns, embedder), voices, threshold);

    /// <summary>
    /// The stretches to take a speaker's voice print from: their longest turns (at least
    /// <paramref name="minTurn"/> each), up to <paramref name="total"/> in all.
    /// </summary>
    public static IReadOnlyList<SpeakerTurn> Sample(IEnumerable<SpeakerTurn> turns, TimeSpan total, TimeSpan minTurn)
    {
        var picked = new List<SpeakerTurn>();
        var sum = TimeSpan.Zero;
        foreach (var turn in turns.Where(t => t.End - t.Start >= minTurn).OrderByDescending(t => t.End - t.Start))
        {
            if (sum >= total)
            {
                break;
            }

            var length = turn.End - turn.Start;
            var take = length < total - sum ? length : total - sum;
            picked.Add(turn with { End = turn.Start + take });
            sum += take;
        }

        return picked.OrderBy(t => t.Start).ToList();
    }
}
