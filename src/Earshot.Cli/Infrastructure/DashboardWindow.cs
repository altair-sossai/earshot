using System.Diagnostics;
using Earshot.Core;
using Earshot.Core.Platform;

namespace Earshot.Cli.Infrastructure;

/// <summary>
/// Keeps a single Earshot window: opening Earshot again (from the tray icon, the Start menu or a terminal)
/// brings the open window (this dashboard or the Earshot app) to the front instead of stacking another, a
/// dashboard gives way when the Earshot app opens, and a dashboard left open across an update replaces itself
/// with the new version.
/// </summary>
internal static class DashboardWindow
{
    /// <summary>Kernel object names; tests use their own so a real window does not interfere.</summary>
    internal static string Name
    {
        get => FrontWindow.Name;
        set => FrontWindow.Name = value;
    }

    /// <summary>Raised (on another thread) when the Earshot app opens and asks this dashboard to close.</summary>
    public static event Action? CloseRequested;

    /// <summary>
    /// Claims the window role. When another window is open, asks it to come to the front and returns false:
    /// this process should then just exit. <paramref name="wait"/> covers a dashboard that is handing over to
    /// a newer version and is about to close.
    /// </summary>
    public static bool TryClaim(TimeSpan wait = default) =>
        FrontWindow.TryClaim(ConsoleWindow.BringToFront, () => CloseRequested?.Invoke(), wait);

    /// <summary>
    /// True when the recorder runs a newer version than this window, and the executable on disk (updated in
    /// place) is that version: the window should reopen itself to show what the new version shows.
    /// </summary>
    public static bool IsOutdated(string recorderVersion) =>
        AppInfo.TryParseVersion(recorderVersion, out var recorder) &&
        AppInfo.ParsedVersion is { } mine &&
        recorder > mine &&
        Environment.ProcessPath is { } exe &&
        AppInfo.TryParseVersion(FileVersionInfo.GetVersionInfo(exe).ProductVersion, out var onDisk) &&
        onDisk >= recorder;

    /// <summary>Opens a new dashboard window from the executable on disk and gives up this one.</summary>
    public static void ReopenWithNewVersion()
    {
        if (Environment.ProcessPath is not { } exe)
        {
            return;
        }

        Release();
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
    }

    public static void Release() => FrontWindow.Release();
}
