using System.Runtime.InteropServices;
using Earshot.Core.Configuration;

namespace Earshot.Core.Platform;

/// <summary>
/// Keeps a single Earshot window open: the Earshot app or the command line's live dashboard ("earshot run").
/// Opening Earshot again brings the open window to the front instead of stacking another one. The app may
/// also ask an open dashboard to close and take its place (<see cref="RequestClose"/>).
/// </summary>
public static class FrontWindow
{
    /// <summary>Kernel object names; tests use their own so a real window does not interfere.</summary>
    public static string Name { get; set; } = EarshotPaths.KernelObjectName("Dashboard");

    private static string ShowEventName => Name + ".Show";

    private static string CloseEventName => Name + ".Close";

    private static Thread? _holder;
    private static ManualResetEventSlim? _stop;

    /// <summary>
    /// Claims the window role. <paramref name="bringToFront"/> runs when someone opens Earshot again, and
    /// <paramref name="onCloseRequested"/> (when given) when the app asks this window to give way. When another
    /// window holds the role, asks it to come to the front and returns false: this process should then exit.
    /// <paramref name="wait"/> covers a window that is closing (handing over, or asked to close).
    /// </summary>
    public static bool TryClaim(Action bringToFront, Action? onCloseRequested = null, TimeSpan wait = default)
    {
        // A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
        // threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
        var claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new ManualResetEventSlim();
        var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
        holder.Start();
        if (claimed.Task.GetAwaiter().GetResult())
        {
            _holder = holder;
            _stop = stop;
            return true;
        }

        stop.Dispose();
        AskToShow();
        return false;
    }

    /// <summary>Asks the open window (if any) to come to the front. False when no window is open.</summary>
    public static bool AskToShow() => Signal(ShowEventName);

    /// <summary>Asks the open window to close, so the caller can take its place. False when no window listens.</summary>
    public static bool RequestClose() => Signal(CloseEventName);

    /// <summary>Lets the process we are about to signal take the foreground (we got it from the user's click).</summary>
    public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY

    public static void Release()
    {
        _stop?.Set();
        _holder?.Join(TimeSpan.FromSeconds(2));
        _holder = null;
        _stop = null;
    }

    private static void Hold(TimeSpan wait, TaskCompletionSource<bool> claimed, ManualResetEventSlim stop, Action bringToFront, Action? onCloseRequested)
    {
        using var mutex = new Mutex(initiallyOwned: false, Name);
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
            // The previous window was closed abruptly (or handed over and exited): the role is ours.
        }

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var close = onCloseRequested is null ? null : new EventWaitHandle(false, EventResetMode.AutoReset, CloseEventName);
        claimed.SetResult(true);
        WaitHandle[] handles = close is null ? [stop.WaitHandle, show] : [stop.WaitHandle, show, close];
        int signaled;
        while ((signaled = WaitHandle.WaitAny(handles)) != 0)
        {
            if (signaled == 1)
            {
                bringToFront();
            }
            else
            {
                onCloseRequested!();
            }
        }

        mutex.ReleaseMutex();
    }

    private static bool Signal(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var handle))
        {
            return false;
        }

        using (handle)
        {
            AllowAnyToTakeForeground();
            handle.Set();
        }

        return true;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
