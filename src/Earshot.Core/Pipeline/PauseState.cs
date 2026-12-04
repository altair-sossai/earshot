using System.Text.Json;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Pipeline;

/// <summary>"pause.json" in the state folder: until when recording is paused (absent = not paused).</summary>
public static class PauseState
{
    public const string FileName = "pause.json";

    public static DateTimeOffset? Read(string directory)
    {
        var path = Path.Combine(directory, FileName);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<DateTimeOffset>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning($"Could not read the pause state: {ex.Message}");
            return null;
        }
    }

    public static void Write(string directory, DateTimeOffset until)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, FileName);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(until));
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the pause state: {ex.Message}");
        }
    }

    public static void Clear(string directory)
    {
        try
        {
            File.Delete(Path.Combine(directory, FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not clear the pause state: {ex.Message}");
        }
    }
}
