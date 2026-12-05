using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Earshot.Core.Diagnostics;

namespace Earshot.Core;

/// <summary>The settings a cached result depends on, as a short key: results made with other settings are not reused.</summary>
public static class CacheKey
{
    public static string For(params IEnumerable<string?> settings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", settings.Select(s => s ?? "")))))[..16];
}

/// <summary>What a cache file holds: its <see cref="Key"/> (the settings it was made with) and the cached results.</summary>
internal interface ICacheData
{
    string Key { get; set; }
}

/// <summary>
/// A cache saved as JSON beside a track (e.g. "me.wav.chunks.json"): loaded only when it was made with the same settings
/// (an unreadable one counts as empty), and written, through a temporary file, only when something changed. A failure
/// only costs time later, so it is logged, never thrown. Without a path it lives in memory only.
/// </summary>
internal sealed class JsonCacheFile<TData>
    where TData : class, ICacheData, new()
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string? _path;
    private readonly string _name;
    private bool _dirty;

    private JsonCacheFile(string? path, string name, TData data)
    {
        _path = path;
        _name = name;
        Data = data;
    }

    /// <summary>The cached results; call <see cref="Changed"/> after changing them.</summary>
    public TData Data { get; }

    /// <param name="name">What the cache holds, for the log ("transcription", "diarization").</param>
    public static JsonCacheFile<TData> Load(string path, string key, string name)
    {
        TData? data = null;
        try
        {
            if (File.Exists(path))
            {
                data = JsonSerializer.Deserialize<TData>(File.ReadAllText(path), Json);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning($"Ignoring the {name} cache '{Path.GetFileName(path)}': {ex.Message}");
        }

        return new JsonCacheFile<TData>(path, name, data is not null && data.Key == key ? data : new TData { Key = key });
    }

    public static JsonCacheFile<TData> InMemory(string key, string name) => new(null, name, new TData { Key = key });

    public void Changed() => _dirty = true;

    public void Save()
    {
        if (!_dirty || _path is null)
        {
            return;
        }

        try
        {
            SafeFile.WriteAllTextAtomic(_path, JsonSerializer.Serialize(Data, Json));
            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the {_name} cache '{Path.GetFileName(_path)}': {ex.Message}");
        }
    }
}
