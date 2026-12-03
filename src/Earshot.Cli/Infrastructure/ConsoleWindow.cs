using System.Runtime.InteropServices;

namespace Earshot.Cli.Infrastructure;

/// <summary>Win32 console helpers.</summary>
internal static partial class ConsoleWindow
{
    private const int StdInputHandle = -10;
    private const uint EnableQuickEditMode = 0x0040;
    private const uint EnableExtendedFlags = 0x0080;
    private const int SwMinimize = 6;

    // Kept alive for the lifetime of the process (the OS calls it from another thread).
    private static HandlerRoutine? _closeHandler;

    private delegate bool HandlerRoutine(int controlType);

    /// <summary>
    /// QuickEdit pauses the whole console (and our UI thread) when the user clicks inside it.
    /// Recording runs on other threads, but the dashboard would freeze, so disable it.
    /// </summary>
    public static void DisableQuickEdit()
    {
        var handle = GetStdHandle(StdInputHandle);
        if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
        {
            return;
        }

        SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
    }

    public static void Minimize()
    {
        var window = GetConsoleWindow();
        if (window != IntPtr.Zero)
        {
            ShowWindow(window, SwMinimize);
        }
    }

    /// <summary>
    /// Runs <paramref name="onClose"/> when the window is closed, the user logs off or Windows shuts
    /// down. Windows waits a few seconds for the handler, enough to finalize the audio files.
    /// </summary>
    public static void OnClose(Action onClose)
    {
        _closeHandler = controlType =>
        {
            // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
            if (controlType is 2 or 5 or 6)
            {
                onClose();
                return true;
            }

            return false;
        };
        SetConsoleCtrlHandler(_closeHandler, true);
    }

    /// <summary>
    /// Brings this console window to the front (restoring it if minimized). In Windows Terminal the console
    /// window is a hidden stand-in owned by the terminal window, so the owner is the one raised.
    /// </summary>
    public static void BringToFront()
    {
        var console = GetConsoleWindow();
        if (console == IntPtr.Zero)
        {
            return;
        }

        var owner = GetWindow(console, 4); // GW_OWNER
        var window = owner != IntPtr.Zero ? owner : console;
        if (IsIconic(window))
        {
            ShowWindow(window, 9); // SW_RESTORE
        }

        SetForegroundWindow(window);
    }

    /// <summary>Lets the process we are about to signal take the foreground (we got it from the user's click).</summary>
    public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetConsoleMode(IntPtr handle, out uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleMode(IntPtr handle, uint mode);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleCtrlHandler(HandlerRoutine handler, [MarshalAs(UnmanagedType.Bool)] bool add);
}
