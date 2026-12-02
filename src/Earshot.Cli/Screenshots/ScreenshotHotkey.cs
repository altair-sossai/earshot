using System.Runtime.InteropServices;
using System.Windows.Forms;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;

namespace Earshot.Cli.Screenshots;

/// <summary>Saves a screenshot (PNG) into the meeting being recorded; returns null when nothing is being recorded.</summary>
internal delegate SessionScreenshot? ScreenshotSink(byte[] png, string? window);

/// <summary>
/// The global screenshot shortcut (<see cref="ScreenshotOptions.Hotkey"/>): captures the foreground
/// window straight away, attaches it to the meeting being recorded and confirms it discreetly.
/// Runs on its own UI thread, so it works with or without the tray icon.
/// </summary>
internal sealed class ScreenshotHotkey : IDisposable
{
    private const int HotkeyId = 0x4553; // "ES"
    private const uint ModNoRepeat = 0x4000;
    private static readonly IntPtr PerMonitorAwareV2 = -4;

    private readonly Hotkey _hotkey;
    private readonly ScreenshotOptions _options;
    private readonly ScreenshotSink _save;
    private readonly Action<string, string>? _notify;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private ApplicationContext? _context;
    private Control? _invoker;
    private CaptureFeedback? _feedback;
    private bool _busy;

    private ScreenshotHotkey(Hotkey hotkey, ScreenshotOptions options, ScreenshotSink save, Action<string, string>? notify)
    {
        _hotkey = hotkey;
        _options = options;
        _save = save;
        _notify = notify;
        _thread = new Thread(Run) { IsBackground = true, Name = "Earshot screenshots" };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    /// <summary>Registers the shortcut; null when screenshots are disabled or the shortcut is invalid.</summary>
    /// <param name="notify">Shows a (title, message) notification, e.g. a tray balloon, when something goes wrong.</param>
    public static ScreenshotHotkey? Start(ScreenshotOptions options, ScreenshotSink save, Action<string, string>? notify)
    {
        if (!options.Enabled)
        {
            return null;
        }

        if (!Hotkey.TryParse(options.Hotkey, out var hotkey, out var error))
        {
            Log.Warning($"Screenshots disabled: Screenshots.Hotkey is invalid ({error}).");
            return null;
        }

        var listener = new ScreenshotHotkey(hotkey, options, save, notify);
        listener._thread.Start();
        listener._ready.Wait(TimeSpan.FromSeconds(10));
        return listener;
    }

    private void Run()
    {
        HotkeyWindow? window = null;
        try
        {
            // Physical pixels for window bounds, screen copy and the outline, on every monitor.
            SetThreadDpiAwarenessContext(PerMonitorAwareV2);
            _invoker = new Control();
            _invoker.CreateControl();
            _feedback = new CaptureFeedback(_options.Sound, _options.Flash);

            window = new HotkeyWindow(OnHotkey);
            if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
            {
                var message = $"The screenshot shortcut {_hotkey} is already used by another app. Choose another one with 'earshot config set Screenshots.Hotkey <keys>'.";
                Log.Warning(message);
                _notify?.Invoke("Screenshot shortcut unavailable", message);
                return;
            }

            Log.Info($"Screenshot shortcut: {_hotkey}.");
            _context = new ApplicationContext();
            _ready.Set();
            Application.Run(_context);
            UnregisterHotKey(window.Handle, HotkeyId);
        }
        catch (Exception ex)
        {
            // Screenshots are a convenience: recording keeps working without them.
            Log.Error("Screenshot shortcut unavailable.", ex);
        }
        finally
        {
            window?.DestroyHandle();
            _feedback?.Dispose();
            _invoker?.Dispose();
            _ready.Set();
        }
    }

    private void OnHotkey()
    {
        if (_busy || _feedback is not { } feedback)
        {
            return; // the previous screenshot is still being saved
        }

        CapturedImage captured;
        try
        {
            feedback.Dismiss();
            captured = WindowCapture.CaptureForeground();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ExternalException or ArgumentException)
        {
            Fail(null, $"Could not capture the screen: {ex.Message}");
            return;
        }

        // Encoding and writing the PNG takes a moment: keep the shortcut responsive meanwhile.
        _busy = true;
        Task.Run(() =>
        {
            using (captured)
            {
                return _save(captured.ToPng(), captured.Window);
            }
        }).ContinueWith(task => _invoker?.BeginInvoke(() =>
        {
            _busy = false;
            if (task.IsFaulted)
            {
                var error = task.Exception?.GetBaseException();
                Log.Error("Could not save the screenshot.", error);
                Fail(captured.Bounds, $"Could not save the screenshot: {error?.Message}");
            }
            else if (task.Result is null)
            {
                Log.Info("Screenshot not saved: no meeting is being recorded.");
                Fail(captured.Bounds, "No meeting is being recorded, so the screenshot was not saved.");
            }
            else
            {
                feedback.Saved(captured.Bounds);
            }
        }), TaskScheduler.Default);
    }

    private void Fail(System.Drawing.Rectangle? area, string message)
    {
        _feedback?.Failed(area);
        _notify?.Invoke("Screenshot not saved", message);
    }

    public void Dispose()
    {
        try
        {
            if (_invoker is { IsHandleCreated: true } invoker && _context is { } context)
            {
                invoker.Invoke(context.ExitThread);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }

        _thread.Join(TimeSpan.FromSeconds(3));
        _ready.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    /// <summary>Invisible message-only window that receives WM_HOTKEY.</summary>
    private sealed class HotkeyWindow : NativeWindow
    {
        private const int WmHotkey = 0x0312;
        private static readonly IntPtr MessageOnly = -3; // HWND_MESSAGE
        private readonly Action _pressed;

        public HotkeyWindow(Action pressed)
        {
            _pressed = pressed;
            CreateHandle(new CreateParams { Parent = MessageOnly });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey && m.WParam == HotkeyId)
            {
                _pressed();
                return;
            }

            base.WndProc(ref m);
        }
    }
}
