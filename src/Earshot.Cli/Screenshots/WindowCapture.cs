using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Earshot.Cli.Screenshots;

/// <summary>What was captured: the image, where it was on screen (physical pixels) and the window title.</summary>
internal sealed record CapturedImage(Bitmap Image, Rectangle Bounds, string? Window) : IDisposable
{
    public byte[] ToPng()
    {
        using var stream = new MemoryStream();
        Image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public void Dispose() => Image.Dispose();
}

/// <summary>
/// Captures the foreground window as it is on screen. Copying the screen (instead of asking the
/// window to paint itself) works with every kind of app, including GPU-rendered Chromium/WebView2
/// windows such as Teams, WhatsApp and browsers. The calling thread must be per-monitor DPI aware
/// so that coordinates are physical pixels.
/// </summary>
internal static partial class WindowCapture
{
    private const int DwmwaExtendedFrameBounds = 9;
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;

    private static readonly string[] ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>The foreground window; the whole monitor under the mouse when the desktop or taskbar is in front.</summary>
    public static CapturedImage CaptureForeground()
    {
        var window = GetForegroundWindow();
        string? title = null;
        Rectangle bounds;
        if (window != IntPtr.Zero && !IsIconic(window) && !IsShell(window) && TryGetBounds(window, out bounds))
        {
            title = GetTitle(window);
        }
        else
        {
            bounds = MonitorUnderCursor();
        }

        bounds.Intersect(VirtualScreen());
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new InvalidOperationException("The foreground window is not on screen.");
        }

        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using (var graphics = Graphics.FromImage(bitmap))
            {
                var target = graphics.GetHdc();
                var screen = GetDC(IntPtr.Zero);
                try
                {
                    // CAPTUREBLT includes layered windows (menus, tooltips, overlays) as they are shown.
                    // (Graphics.CopyFromScreen rejects that flag combination.)
                    if (!BitBlt(target, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SrcCopy | CaptureBlt))
                    {
                        throw new Win32Exception();
                    }
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, screen);
                    graphics.ReleaseHdc(target);
                }
            }

            return new CapturedImage(bitmap, bounds, title);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    /// <summary>The visible frame of the window, without the invisible resize borders of Windows 10/11.</summary>
    private static bool TryGetBounds(IntPtr window, out Rectangle bounds)
    {
        if (DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out var rect, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(window, out rect))
        {
            bounds = Rectangle.Empty;
            return false;
        }

        bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return bounds.Width > 0 && bounds.Height > 0;
    }

    private static Rectangle MonitorUnderCursor()
    {
        GetCursorPos(out var point);
        var monitor = MonitorFromPoint(point, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(monitor, ref info)
            ? Rectangle.FromLTRB(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom)
            : VirtualScreen();
    }

    private static Rectangle VirtualScreen() =>
        new(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)); // SM_X/Y/CX/CYVIRTUALSCREEN

    private static bool IsShell(IntPtr window)
    {
        var name = new StringBuilder(64);
        return GetClassName(window, name, name.Capacity) > 0 && ShellClasses.Contains(name.ToString(), StringComparer.Ordinal);
    }

    private static string? GetTitle(IntPtr window)
    {
        var length = GetWindowTextLength(window);
        if (length <= 0)
        {
            return null;
        }

        var title = new StringBuilder(length + 1);
        GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
}
