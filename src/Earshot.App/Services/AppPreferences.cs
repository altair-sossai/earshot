using System.Text.Json;
using System.Text.Json.Serialization;
using Earshot.App.Localization;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;

namespace Earshot.App.Services;

public enum ThemeChoice
{
    System,
    Light,
    Dark,
}

/// <summary>The accent color: Windows' own, or one of a few presets.</summary>
public enum AccentChoice
{
    System,
    Blue,
    Teal,
    Green,
    Purple,
    Pink,
    Red,
    Orange,
    Graphite,
}

/// <summary>
/// The app's own preferences (how it looks and speaks), kept apart from the recorder's configuration. Each one
/// follows Windows until the user picks something else.
/// </summary>
public sealed class AppPreferences
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    public AccentChoice Accent { get; set; } = AccentChoice.System;

    public LanguageChoice Language { get; set; } = LanguageChoice.System;

    public static string FilePath => Path.Combine(EarshotPaths.LocalDir, "app.json");

    public static AppPreferences Load(string? path = null)
    {
        path ??= FilePath;
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(path), Json) ?? new() : new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(string? path = null)
    {
        path ??= FilePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the app preferences: {ex.Message}");
        }
    }
}
