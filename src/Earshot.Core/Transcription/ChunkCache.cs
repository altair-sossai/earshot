namespace Earshot.Core.Transcription;

/// <summary>
/// What was already worked out for a track: the speech found in each complete detection window and the text of
/// each speech chunk. Saved beside the track (<c>me.wav.chunks.json</c>) so that a meeting can be transcribed
/// while it is recorded and, when it ends, only what is left needs Whisper. Chunks are matched by their exact
/// start and end, and everything is dropped when the transcription settings change, so a stale entry is never used.
/// </summary>
public sealed class ChunkCache
{
    private readonly JsonCacheFile<CacheData> _file;

    private ChunkCache(JsonCacheFile<CacheData> file) => _file = file;

    private CacheData Data => _file.Data;

    public static string PathFor(string wavPath) => wavPath + ".chunks.json";

    /// <summary>Loads the cache of <paramref name="wavPath"/> (<paramref name="key"/>: see <see cref="CacheKey"/>); empty when there is none or it was made with other settings.</summary>
    public static ChunkCache Load(string wavPath, string key) => new(JsonCacheFile<CacheData>.Load(PathFor(wavPath), key, "transcription"));

    public int ChunkCount => Data.Chunks.Count;

    /// <summary>Speech found in detection window <paramref name="index"/>, when it was saved (only complete windows are).</summary>
    public IReadOnlyList<TimeRange>? Window(int index) =>
        Data.Windows.FirstOrDefault(w => w.Index == index) is { } window
            ? window.Ranges.Select(r => new TimeRange(TimeSpan.FromTicks(r[0]), TimeSpan.FromTicks(r[1]))).ToList()
            : null;

    public void SetWindow(int index, IEnumerable<TimeRange> ranges)
    {
        Data.Windows.RemoveAll(w => w.Index == index);
        Data.Windows.Add(new CachedWindow(index, ranges.Select(r => new[] { r.Start.Ticks, r.End.Ticks }).ToList()));
        _file.Changed();
    }

    /// <summary>The segments of the chunk with exactly this start and end, labelled <paramref name="speaker"/>; null when not transcribed yet.</summary>
    public IReadOnlyList<TranscriptSegment>? Chunk(TimeRange range, string speaker) =>
        Data.Chunks.FirstOrDefault(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks) is { } chunk
            ? chunk.Segments.Select(s => new TranscriptSegment(TimeSpan.FromTicks(s.Start), TimeSpan.FromTicks(s.End), speaker, s.Text, s.Language)).ToList()
            : null;

    public void SetChunk(TimeRange range, IEnumerable<TranscriptSegment> segments)
    {
        Data.Chunks.RemoveAll(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks);
        Data.Chunks.Add(new CachedChunk(
            range.Start.Ticks,
            range.End.Ticks,
            segments.Select(s => new CachedSegment(s.Start.Ticks, s.End.Ticks, s.Text, s.Language)).ToList()));
        _file.Changed();
    }

    /// <summary>Writes the cache when it changed. A failure only costs time later, so it is logged, not thrown.</summary>
    public void Save() => _file.Save();

    private sealed class CacheData : ICacheData
    {
        public string Key { get; set; } = "";

        public List<CachedWindow> Windows { get; set; } = [];

        public List<CachedChunk> Chunks { get; set; } = [];
    }

    private sealed record CachedWindow(int Index, List<long[]> Ranges);

    private sealed record CachedChunk(long Start, long End, List<CachedSegment> Segments);

    private sealed record CachedSegment(long Start, long End, string Text, string? Language);
}
