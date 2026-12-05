using System.Text.Json;
using Earshot.Core.Configuration;

namespace Earshot.App.Services;

public enum ThemeChoice
{
    System,
    Light,
    Dark,
}

/// <summary>The app's own preferences (only how it looks), kept apart from the recorder's configuration.</summary>
public sealed class AppPreferences
{
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    public static string FilePath => Path.Combine(EarshotPaths.LocalDir, "app.json");

    public static AppPreferences Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Earshot.Core.Diagnostics.Log.Warning($"Could not save the app preferences: {ex.Message}");
        }
    }
}
