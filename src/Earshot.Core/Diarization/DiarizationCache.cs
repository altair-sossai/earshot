using System.Text.Json;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Diarization;

/// <summary>
/// One window of a track, diarized on its own: who spoke when (speakers numbered within the window) and, when
/// taken, each speaker's voice print, used to join the windows' speakers (<see cref="SpeakerLinker"/>).
/// </summary>
public sealed record DiarizedWindow(TimeSpan Start, TimeSpan End, IReadOnlyList<SpeakerTurn> Turns, IReadOnlyDictionary<int, float[]>? Prints);

/// <summary>
/// The windows of a track already diarized, saved beside it (<c>others.wav.diarization.json</c>) so that a
/// meeting can be diarized while it is recorded and, when it ends, only its last minutes are left. Windows are
/// matched by their exact start and end, and everything is dropped when the settings change.
/// </summary>
public sealed class DiarizationCache
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string? _path;
    private readonly CacheData _data;
    private bool _dirty;

    private DiarizationCache(string? path, CacheData data)
    {
        _path = path;
        _data = data;
    }

    public static string PathFor(string wavPath) => wavPath + ".diarization.json";

    /// <summary>A cache kept in memory only (for files that are not Earshot's own recordings).</summary>
    public static DiarizationCache InMemory(string key) => new(null, new CacheData { Key = key });

    /// <summary>Loads the cache of <paramref name="wavPath"/>; empty when there is none or it was made with other settings.</summary>
    public static DiarizationCache Load(string wavPath, string key)
    {
        var path = PathFor(wavPath);
        CacheData? data = null;
        try
        {
            if (File.Exists(path))
            {
                data = JsonSerializer.Deserialize<CacheData>(File.ReadAllText(path), Json);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning($"Ignoring the diarization cache '{Path.GetFileName(path)}': {ex.Message}");
        }

        return data is not null && data.Key == key
            ? new DiarizationCache(path, data)
            : new DiarizationCache(path, new CacheData { Key = key });
    }

    public int Count => _data.Windows.Count;

    /// <summary>The window from <paramref name="start"/> to <paramref name="end"/>, when it was diarized already.</summary>
    public DiarizedWindow? Window(TimeSpan start, TimeSpan end) =>
        _data.Windows.FirstOrDefault(w => w.Start == start.Ticks && w.End == end.Ticks) is { } window
            ? new DiarizedWindow(
                start,
                end,
                window.Turns.Select(t => new SpeakerTurn(TimeSpan.FromTicks(t[0]), TimeSpan.FromTicks(t[1]), (int)t[2])).ToList(),
                window.Prints?.ToDictionary(p => p.Speaker, p => p.Print))
            : null;

    public void SetWindow(DiarizedWindow window)
    {
        _data.Windows.RemoveAll(w => w.Start == window.Start.Ticks && w.End == window.End.Ticks);
        _data.Windows.Add(new CachedWindow(
            window.Start.Ticks,
            window.End.Ticks,
            window.Turns.Select(t => new[] { t.Start.Ticks, t.End.Ticks, t.Speaker }).ToList(),
            window.Prints?.Select(p => new CachedPrint(p.Key, p.Value)).ToList()));
        _dirty = true;
    }

    /// <summary>Writes the cache when it changed. A failure only costs time later, so it is logged, not thrown.</summary>
    public void Save()
    {
        if (!_dirty || _path is null)
        {
            return;
        }

        try
        {
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_data, Json));
            File.Move(temp, _path, overwrite: true);
            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the diarization cache '{Path.GetFileName(_path)}': {ex.Message}");
        }
    }

    private sealed class CacheData
    {
        public string Key { get; set; } = "";

        public List<CachedWindow> Windows { get; set; } = [];
    }

    private sealed record CachedWindow(long Start, long End, List<long[]> Turns, List<CachedPrint>? Prints);

    private sealed record CachedPrint(int Speaker, float[] Print);
}
