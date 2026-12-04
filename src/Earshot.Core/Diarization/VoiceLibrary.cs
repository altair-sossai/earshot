using System.Text.Json;
using Earshot.Core.Configuration;

namespace Earshot.Core.Diarization;

/// <summary>A person whose voice Earshot recognizes: one or more voice prints (speaker embeddings).</summary>
public sealed record KnownVoice(string Name, List<float[]> Samples, DateTimeOffset Added);

/// <summary>
/// The voices the user taught Earshot ("earshot voices add"), kept on this computer only
/// (<c>%LOCALAPPDATA%\Earshot\voices.json</c>): speaker embeddings, never audio.
/// </summary>
public sealed class VoiceLibrary
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly List<KnownVoice> _voices;

    private VoiceLibrary(string path, List<KnownVoice> voices)
    {
        Path = path;
        _voices = voices;
    }

    public static string DefaultPath => System.IO.Path.Combine(EarshotPaths.LocalDir, "voices.json");

    public string Path { get; }

    public IReadOnlyList<KnownVoice> Voices => _voices;

    public static VoiceLibrary Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
        {
            return new VoiceLibrary(path, []);
        }

        try
        {
            return new VoiceLibrary(path, JsonSerializer.Deserialize<List<KnownVoice>>(File.ReadAllText(path), Json) ?? []);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Invalid voices file '{path}': {ex.Message}", ex);
        }
    }

    /// <summary>Adds a voice print to <paramref name="name"/> (a new person, or one more sample of a known one).</summary>
    public KnownVoice Add(string name, float[] embedding)
    {
        name = name.Trim();
        if (name.Length == 0)
        {
            throw new ArgumentException("The name is empty.", nameof(name));
        }

        var voice = Find(name);
        if (voice is null)
        {
            voice = new KnownVoice(name, [], DateTimeOffset.Now);
            _voices.Add(voice);
        }

        voice.Samples.Add(Normalize(embedding));
        return voice;
    }

    public bool Remove(string name) => _voices.RemoveAll(v => v.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) > 0;

    public KnownVoice? Find(string name) => _voices.FirstOrDefault(v => v.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_voices, Json));
        File.Move(temp, Path, overwrite: true);
    }

    /// <summary>How alike <paramref name="embedding"/> is to <paramref name="voice"/>: cosine to the voice's average print.</summary>
    public static float Similarity(KnownVoice voice, float[] embedding)
    {
        if (voice.Samples.Count == 0)
        {
            return 0;
        }

        var mean = new float[voice.Samples[0].Length];
        foreach (var sample in voice.Samples.Where(s => s.Length == mean.Length))
        {
            for (var i = 0; i < mean.Length; i++)
            {
                mean[i] += sample[i];
            }
        }

        return Cosine(mean, embedding);
    }

    public static float Cosine(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0)
        {
            return 0;
        }

        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }

        return na == 0 || nb == 0 ? 0 : (float)(dot / Math.Sqrt(na * nb));
    }

    private static float[] Normalize(float[] v)
    {
        var norm = Math.Sqrt(v.Sum(x => (double)x * x));
        return norm == 0 ? v : v.Select(x => (float)(x / norm)).ToArray();
    }
}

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

    /// <summary>The voice print of each speaker of a diarized track (speakers with too little speech are left out).</summary>
    public static Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns, IVoiceEmbedder embedder)
    {
        var prints = new Dictionary<int, float[]>();
        foreach (var speaker in turns.GroupBy(t => t.Speaker))
        {
            if (embedder.Embed(wavPath, Sample(speaker, SampleLength, TimeSpan.FromSeconds(1))) is { } print)
            {
                prints[speaker.Key] = print;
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
