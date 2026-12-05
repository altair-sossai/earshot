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

    /// <summary>Whether two paths name the same folder (Windows paths: case and a trailing separator do not matter).</summary>
    public static bool SameFolder(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    public static string LogsDir => Path.Combine(LocalDir, "logs");

    public static string UpdatesDir => Path.Combine(LocalDir, "updates");

    public static string DefaultAudioDir => Path.Combine(LocalDir, "recordings");

    /// <summary>
    /// Name of a kernel object (mutex, event) shared by the Earshot processes of one data folder:
    /// <c>Local\Earshot.Run</c> normally, with a suffix derived from <c>EARSHOT_HOME</c> when it is set,
    /// so a portable or test copy runs side by side with the installed one without taking its lock.
    /// </summary>
    public static string KernelObjectName(string name) => KernelObjectName(name, Home);

    internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

    /// <summary>
    /// <paramref name="name"/> for this Earshot: as is normally, with a suffix derived from <c>EARSHOT_HOME</c> when it is
    /// set, so a portable or test copy has its own (locks, stored API keys).
    /// </summary>
    public static string InstanceName(string name) => InstanceName(name, Home);

    internal static string InstanceName(string name, string? home)
    {
        if (home is null)
        {
            return name;
        }

        var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
        return name + "." + Convert.ToHexString(hash, 0, 8);
    }

    public static string DefaultTranscriptsDir =>
        Home is not null
            ? Path.Combine(Home, "transcripts")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Earshot", "Transcripts");
}
