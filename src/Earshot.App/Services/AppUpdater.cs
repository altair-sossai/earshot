using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Platform;
using Earshot.Core.Updates;

namespace Earshot.App.Services;

/// <summary>
/// Updates Earshot from the app: asks for a newer version, installs it with the command line ("earshot update", which
/// replaces the app too), and tells when this window runs an older app than the one now on disk.
/// </summary>
public static class AppUpdater
{
    /// <summary>The app file as it was when this window opened (its time and size): read it before any update can replace it.</summary>
    internal static readonly (DateTime Written, long Length)? StartedFrom = Stamp();

    /// <summary>A newer version than this one (as <paramref name="updates"/> allow), or null; it throws when it cannot ask.</summary>
    public static Task<UpdateInfo?> CheckAsync(string cli, UpdateOptions updates) =>
        new UpdateService(executablePath: cli).CheckAsync(
            updates.Repository, updates.IncludePrereleases, AppInfo.ParsedVersion ?? new Version(0, 0), CancellationToken.None);

    /// <summary>Installs the newer version ("earshot update"): true when the command line did.</summary>
    public static Task<bool> InstallAsync(EngineClient engine) => Task.Run(() => engine.RunCli("update"));

    /// <summary>
    /// True when the recorder runs a newer version than this window and the app on disk is that version
    /// (both were updated together): the window should reopen as the new version.
    /// </summary>
    internal static bool AppOnDiskIsNewer(string recorderVersion) =>
        AppInfo.TryParseVersion(recorderVersion, out var recorder) &&
        AppInfo.ParsedVersion is { } mine &&
        recorder > mine &&
        StartedFrom is { } started &&
        Stamp() is { } now &&
        now != started;

    /// <summary>
    /// The installed app file's time and size. Its version cannot be read from here: Windows answers with the
    /// version of the image this window runs, even once an update replaced the file; a different file is enough.
    /// </summary>
    private static (DateTime Written, long Length)? Stamp()
    {
        try
        {
            var file = Environment.ProcessPath is { } running ? new FileInfo(Executables.InstalledPath(running)) : null;
            return file is { Exists: true } ? (file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
