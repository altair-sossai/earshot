namespace Earshot.Core.Configuration;

/// <summary>
/// Well-known locations. Everything is derived from the current user's profile so no personal
/// path is ever hard-coded. Set <c>EARSHOT_HOME</c> to relocate all data (portable mode / tests)
/// and <c>EARSHOT_CONFIG</c> to point to a specific configuration file.
/// </summary>
public static class EarshotPaths
{
    public const string HomeVariable = "EARSHOT_HOME";
    public const string ConfigVariable = "EARSHOT_CONFIG";

    private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;

    /// <summary>Roaming data (configuration).</summary>
    public static string ConfigDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Earshot");

    /// <summary>Machine-local data (models, logs, recordings, updates).</summary>
    public static string LocalDir => Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Earshot");

    public static string ConfigFile =>
        Environment.GetEnvironmentVariable(ConfigVariable) is { Length: > 0 } file ? file : Path.Combine(ConfigDir, "config.json");

    public static string ModelsDir => Path.Combine(LocalDir, "models");

    public static string LogsDir => Path.Combine(LocalDir, "logs");

    public static string UpdatesDir => Path.Combine(LocalDir, "updates");

    public static string DefaultAudioDir => Path.Combine(LocalDir, "recordings");

    public static string DefaultTranscriptsDir =>
        Home is not null
            ? Path.Combine(Home, "transcripts")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Earshot", "Transcripts");
}
