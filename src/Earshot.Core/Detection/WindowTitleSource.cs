using System.Runtime.InteropServices;
using System.Text;

namespace Earshot.Core.Detection;

/// <summary>Window titles of the app holding the microphone, to name the meeting.</summary>
public interface IMeetingTitleSource
{
    IReadOnlyList<string> WindowTitles(MicUsage app);
}

/// <summary>Reads the titles of the visible top-level windows whose process runs the app's executable.</summary>
public sealed class WindowTitleSource : IMeetingTitleSource
{
    public IReadOnlyList<string> WindowTitles(MicUsage app)
    {
        var titles = new List<string>();
        var paths = new Dictionary<uint, string?>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window))
            {
                return true;
            }

            var length = GetWindowTextLength(window);
            if (length == 0)
            {
                return true;
            }

            GetWindowThreadProcessId(window, out var processId);
            if (!paths.TryGetValue(processId, out var path))
            {
                path = AudioSessionMicUsageSource.GetExecutablePath((int)processId);
                paths[processId] = path;
            }

            if (path is not null && Belongs(app, path))
            {
                var text = new StringBuilder(length + 1);
                if (GetWindowText(window, text, text.Capacity) > 0)
                {
                    titles.Add(text.ToString());
                }
            }

            return true;
        }, IntPtr.Zero);
        return titles;
    }

    internal static bool Belongs(MicUsage app, string processPath) =>
        app.ExecutablePath is { } executable
            ? string.Equals(executable, processPath, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Path.GetFileNameWithoutExtension(processPath), app.AppName, StringComparison.OrdinalIgnoreCase);

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextLengthW")]
    private static extern int GetWindowTextLength(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
