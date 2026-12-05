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
        SafeFile.WriteAllTextAtomic(Path, JsonSerializer.Serialize(_voices, Json));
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
