using System.Diagnostics;
using Earshot.Core;

namespace Earshot.Cli.Infrastructure;

/// <summary>
/// Keeps a single dashboard window: opening Earshot again (from the tray icon, the Start menu or a terminal)
/// brings the open dashboard to the front instead of stacking another window, and a dashboard left open
/// across an update replaces itself with the new version.
/// </summary>
internal static class DashboardWindow
{
    /// <summary>Kernel object names; tests use their own so a real dashboard does not interfere.</summary>
    internal static string Name { get; set; } = Earshot.Core.Configuration.EarshotPaths.KernelObjectName("Dashboard");

    private static string MutexName => Name;

    private static string ShowEventName => Name + ".Show";

    private static Thread? _holder;
    private static ManualResetEventSlim? _stop;

    /// <summary>
    /// Claims the dashboard role. When another dashboard is open, asks it to come to the front and returns
    /// false: this process should then just exit. <paramref name="wait"/> covers a dashboard that is handing
    /// over to a newer version and is about to close.
    /// </summary>
    public static bool TryClaim(TimeSpan wait = default)
    {
        // A mutex belongs to the thread that took it (and is freed if the process dies), while the dashboard's
        // async code hops threads: one dedicated thread takes it, answers "show" requests and releases it.
        var claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new ManualResetEventSlim();
        var holder = new Thread(() => Hold(wait, claimed, stop)) { IsBackground = true, Name = "Earshot dashboard" };
        holder.Start();
        if (claimed.Task.GetAwaiter().GetResult())
        {
            _holder = holder;
            _stop = stop;
            return true;
        }

        stop.Dispose();
        if (EventWaitHandle.TryOpenExisting(ShowEventName, out var show))
        {
            ConsoleWindow.AllowAnyToTakeForeground();
            show.Set();
            show.Dispose();
        }

        return false;
    }

    private static void Hold(TimeSpan wait, TaskCompletionSource<bool> claimed, ManualResetEventSlim stop)
    {
        using var mutex = new Mutex(initiallyOwned: false, MutexName);
        try
        {
            if (!mutex.WaitOne(wait))
            {
                claimed.SetResult(false);
                return;
            }
        }
        catch (AbandonedMutexException)
        {
            // The previous dashboard was closed abruptly (or handed over and exited): the role is ours.
        }

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        claimed.SetResult(true);
        var handles = new[] { show, stop.WaitHandle };
        while (WaitHandle.WaitAny(handles) == 0)
        {
            ConsoleWindow.BringToFront();
        }

        mutex.ReleaseMutex();
    }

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

    public static void Release()
    {
        _stop?.Set();
        _holder?.Join(TimeSpan.FromSeconds(2));
        _holder = null;
        _stop = null;
    }
}
