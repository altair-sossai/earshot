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
    private const string Name = "diarization";

    private readonly JsonCacheFile<CacheData> _file;

    private DiarizationCache(JsonCacheFile<CacheData> file) => _file = file;

    private CacheData Data => _file.Data;

    public static string PathFor(string wavPath) => wavPath + ".diarization.json";

    /// <summary>A cache kept in memory only (for files that are not Earshot's own recordings).</summary>
    public static DiarizationCache InMemory(string key) => new(JsonCacheFile<CacheData>.InMemory(key, Name));

    /// <summary>Loads the cache of <paramref name="wavPath"/> (<paramref name="key"/>: see <see cref="CacheKey"/>); empty when there is none or it was made with other settings.</summary>
    public static DiarizationCache Load(string wavPath, string key) => new(JsonCacheFile<CacheData>.Load(PathFor(wavPath), key, Name));

    public int Count => Data.Windows.Count;

    /// <summary>The window from <paramref name="start"/> to <paramref name="end"/>, when it was diarized already.</summary>
    public DiarizedWindow? Window(TimeSpan start, TimeSpan end) =>
        Data.Windows.FirstOrDefault(w => w.Start == start.Ticks && w.End == end.Ticks) is { } window
            ? new DiarizedWindow(
                start,
                end,
                window.Turns.Select(t => new SpeakerTurn(TimeSpan.FromTicks(t[0]), TimeSpan.FromTicks(t[1]), (int)t[2])).ToList(),
                window.Prints?.ToDictionary(p => p.Speaker, p => p.Print))
            : null;

    public void SetWindow(DiarizedWindow window)
    {
        Data.Windows.RemoveAll(w => w.Start == window.Start.Ticks && w.End == window.End.Ticks);
        Data.Windows.Add(new CachedWindow(
            window.Start.Ticks,
            window.End.Ticks,
            window.Turns.Select(t => new[] { t.Start.Ticks, t.End.Ticks, t.Speaker }).ToList(),
            window.Prints?.Select(p => new CachedPrint(p.Key, p.Value)).ToList()));
        _file.Changed();
    }

    /// <summary>Writes the cache when it changed. A failure only costs time later, so it is logged, not thrown.</summary>
    public void Save() => _file.Save();

    private sealed class CacheData : ICacheData
    {
        public string Key { get; set; } = "";

        public List<CachedWindow> Windows { get; set; } = [];
    }

    private sealed record CachedWindow(long Start, long End, List<long[]> Turns, List<CachedPrint>? Prints);

    private sealed record CachedPrint(int Speaker, float[] Print);
}
