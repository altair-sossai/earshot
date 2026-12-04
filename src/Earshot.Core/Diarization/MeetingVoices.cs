using System.Text.Json;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Diarization;

/// <summary>
/// The voice print of each speaker of a meeting, by their label in the transcript ("Speaker 2"), saved beside
/// the track (<c>others.wav.voices.json</c>) when it is diarized. "earshot voices add --transcript" takes a
/// person's print from here: exactly what recognition compares, without processing the audio again. Deleted
/// with the meeting's audio.
/// </summary>
public static class MeetingVoices
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static string PathFor(string wavPath) => wavPath + ".voices.json";

    public static void Save(string wavPath, IReadOnlyDictionary<string, float[]> prints)
    {
        try
        {
            File.WriteAllText(PathFor(wavPath), JsonSerializer.Serialize(prints, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the voice prints of '{Path.GetFileName(wavPath)}': {ex.Message}");
        }
    }

    /// <summary>The print of <paramref name="label"/> in the meeting of <paramref name="wavPath"/>, when it was saved.</summary>
    public static float[]? Find(string wavPath, string label)
    {
        var path = PathFor(wavPath);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var prints = JsonSerializer.Deserialize<Dictionary<string, float[]>>(File.ReadAllText(path), Json);
            return prints?.FirstOrDefault(p => p.Key.Equals(label.Trim(), StringComparison.OrdinalIgnoreCase)).Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
