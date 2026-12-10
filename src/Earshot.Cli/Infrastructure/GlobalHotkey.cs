using System.Runtime.InteropServices;
using System.Windows.Forms;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;

namespace Earshot.Cli.Infrastructure;

/// <summary>A global keyboard shortcut that runs an action when pressed, on a message loop of its own.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0x4554; // "ET"
    private const uint ModNoRepeat = 0x4000;

    private readonly Hotkey _hotkey;
    private readonly string _name;
    private readonly Action _pressed;
    private readonly Action<string, string>? _notify;
    private readonly StaMessageLoop _loop;

    private GlobalHotkey(Hotkey hotkey, string name, Action pressed, Action<string, string>? notify)
    {
        _hotkey = hotkey;
        _name = name;
        _pressed = pressed;
        _notify = notify;
        _loop = new StaMessageLoop("Earshot " + name, Run);
    }

    /// <summary>Registers <paramref name="keys"/> ("Shift+Win+K"); null when empty or invalid (logged).</summary>
    public static GlobalHotkey? Start(string? keys, string name, Action pressed, Action<string, string>? notify)
    {
        if (string.IsNullOrWhiteSpace(keys))
        {
            return null;
        }

        if (!Hotkey.TryParse(keys, out var hotkey, out var error))
        {
            Log.Warning($"The {name} shortcut is invalid ({error}).");
            return null;
        }

        var listener = new GlobalHotkey(hotkey, name, pressed, notify);
        listener._loop.Start();
        return listener;
    }

    private void Run()
    {
        HotkeyWindow? window = null;
        try
        {
            _loop.CreateInvoker();
            window = new HotkeyWindow(() =>
            {
                try
                {
                    _pressed();
                }
                catch (Exception ex)
                {
                    Log.Error($"The {_name} shortcut failed.", ex);
                }
            });
            if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
            {
                var message = $"The {_name} shortcut {_hotkey} is already used by another app. Choose another one in the Earshot app.";
                Log.Warning(message);
                _notify?.Invoke($"Shortcut unavailable", message);
                return;
            }

            Log.Info($"{char.ToUpperInvariant(_name[0])}{_name[1..]} shortcut: {_hotkey}.");
            _loop.Run();
            UnregisterHotKey(window.Handle, HotkeyId);
        }
        catch (Exception ex)
        {
            Log.Error($"The {_name} shortcut is unavailable.", ex);
        }
        finally
        {
            window?.DestroyHandle();
            _loop.Invoker?.Dispose();
            _loop.Release();
        }
    }

    public void Dispose() => _loop.Dispose();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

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
