using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Transcription;

/// <summary>
/// What was already worked out for a track: the speech found in each complete detection window and the text of
/// each speech chunk. Saved beside the track (<c>me.wav.chunks.json</c>) so that a meeting can be transcribed
/// while it is recorded and, when it ends, only what is left needs Whisper. Chunks are matched by their exact
/// start and end, and everything is dropped when the transcription settings change, so a stale entry is never used.
/// </summary>
public sealed class ChunkCache
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string _path;
    private readonly CacheData _data;
    private bool _dirty;

    private ChunkCache(string path, CacheData data)
    {
        _path = path;
        _data = data;
    }

    public static string PathFor(string wavPath) => wavPath + ".chunks.json";

    /// <summary>Settings that change the result of a chunk: chunks made with different ones are not reused.</summary>
    public static string KeyFor(params IEnumerable<string?> settings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", settings.Select(s => s ?? "")))))[..16];

    /// <summary>Loads the cache of <paramref name="wavPath"/>; empty when there is none or it was made with other settings.</summary>
    public static ChunkCache Load(string wavPath, string key)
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
            Log.Warning($"Ignoring the transcription cache '{Path.GetFileName(path)}': {ex.Message}");
        }

        return data is not null && data.Key == key
            ? new ChunkCache(path, data)
            : new ChunkCache(path, new CacheData { Key = key });
    }

    public int ChunkCount => _data.Chunks.Count;

    /// <summary>Speech found in detection window <paramref name="index"/>, when it was saved (only complete windows are).</summary>
    public IReadOnlyList<TimeRange>? Window(int index) =>
        _data.Windows.FirstOrDefault(w => w.Index == index) is { } window
            ? window.Ranges.Select(r => new TimeRange(TimeSpan.FromTicks(r[0]), TimeSpan.FromTicks(r[1]))).ToList()
            : null;

    public void SetWindow(int index, IEnumerable<TimeRange> ranges)
    {
        _data.Windows.RemoveAll(w => w.Index == index);
        _data.Windows.Add(new CachedWindow(index, ranges.Select(r => new[] { r.Start.Ticks, r.End.Ticks }).ToList()));
        _dirty = true;
    }

    /// <summary>The segments of the chunk with exactly this start and end, labelled <paramref name="speaker"/>; null when not transcribed yet.</summary>
    public IReadOnlyList<TranscriptSegment>? Chunk(TimeRange range, string speaker) =>
        _data.Chunks.FirstOrDefault(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks) is { } chunk
            ? chunk.Segments.Select(s => new TranscriptSegment(TimeSpan.FromTicks(s.Start), TimeSpan.FromTicks(s.End), speaker, s.Text, s.Language)).ToList()
            : null;

    public void SetChunk(TimeRange range, IEnumerable<TranscriptSegment> segments)
    {
        _data.Chunks.RemoveAll(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks);
        _data.Chunks.Add(new CachedChunk(
            range.Start.Ticks,
            range.End.Ticks,
            segments.Select(s => new CachedSegment(s.Start.Ticks, s.End.Ticks, s.Text, s.Language)).ToList()));
        _dirty = true;
    }

    /// <summary>Writes the cache when it changed. A failure only costs time later, so it is logged, not thrown.</summary>
    public void Save()
    {
        if (!_dirty)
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
            Log.Warning($"Could not save the transcription cache '{Path.GetFileName(_path)}': {ex.Message}");
        }
    }

    private sealed class CacheData
    {
        public string Key { get; set; } = "";

        public List<CachedWindow> Windows { get; set; } = [];

        public List<CachedChunk> Chunks { get; set; } = [];
    }

    private sealed record CachedWindow(int Index, List<long[]> Ranges);

    private sealed record CachedChunk(long Start, long End, List<CachedSegment> Segments);

    private sealed record CachedSegment(long Start, long End, string Text, string? Language);
}
