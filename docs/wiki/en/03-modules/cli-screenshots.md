# CLI: screenshots during a meeting

[← CLI: background and tray](cli-background-and-tray.md) · [Modules](README.md) · [Home](../README.md) · Next: [App: shell and services →](app-shell-and-services.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Cli/Screenshots`](../../../../src/Earshot.Cli/Screenshots)

```
src/Earshot.Cli/Screenshots/
├── ScreenshotHotkey.cs   ← registers the global shortcut (RegisterHotKey) on its own STA thread; capture → save → feedback
│                           (+ ScreenshotSink delegate, private HotkeyWindow)
├── WindowCapture.cs      ← copies the foreground window (or the monitor under the mouse) from the screen with BitBlt
│                           (+ CapturedImage record)
├── CaptureFeedback.cs    ← a short tone and a click-through coloured outline that fades (blue saved, red failed)
│                           (+ private FlashForm)
└── Tones.cs              ← generates the two tones as in-memory 16-bit PCM WAV files
```

Pieces outside the folder that take part in the same feature:

| Piece | Role |
|---|---|
| [`Core/Platform/Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) | Parses `"Shift+Win+X"` into modifier flags and a virtual-key code; also used by `ConfigValidator` and by the task shortcut ([`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs)). |
| [`Core/Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) (`ScreenshotOptions`) | `Screenshots.Enabled`, `Hotkey`, `Sound`, `Flash`. |
| [`Core/Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) `SaveScreenshot` | The sink used by `run`: attaches the PNG to the meeting being recorded, or returns null. |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) `SessionStore.AddScreenshot`, `SessionScreenshot` | Writes the PNG into the transcripts folder, named after the recording time, and records it in `session.json`. |
| [`Core/Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | `ReserveBasePath` (the folder named like the future transcript), embedding the images in the transcript. See [core-output.md](core-output.md). |
| [`Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs), [`RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | Start the shortcut. |
| [`Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) `ShowWarning` | Failure balloons (when there is a tray). |
| [`Infrastructure/StaMessageLoop.cs`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs) | The thread and message loop the shortcut lives on. |
| Tests | [`tests/Earshot.Tests/Screenshots/ScreenshotTests.cs`](../../../../tests/Earshot.Tests/Screenshots/ScreenshotTests.cs), `StaMessageLoopTests.A_screenshot_shortcut_already_taken_is_reported_without_waiting`. |
| User docs | README "Screenshots during a meeting". |

## What it is for

During a call the most important thing is often **on screen**: the system being discussed, a spreadsheet, an error
message. The transcript says "this field here", which means nothing a week later. So while a meeting is being
recorded, pressing **`Shift+Win+X`** (configurable) captures the window in front, straight away, without dialogs,
and attaches it to the meeting at that second. The transcript then shows the image between the lines spoken around
it:

```markdown
**[00:12:30] Speaker 1:** This is the reconciliation screen with today's refunds...

![Screenshot 00:12:34 - Reconciliation - Google Chrome](1400-ms-teams/00-12-34.png)
```

The feedback must not disturb the meeting: no window takes the focus, nothing is clicked. A quiet tick and a
brief blue outline say "saved"; a lower tone and a red outline (and a tray balloon) say "not saved".

Commit `6799fa8` ("Capture the foreground window during a meeting with a global shortcut") added the feature,
with this list of goals: capture the window in front, or the monitor under the mouse when the desktop/taskbar is in
front; discreet feedback; images stored with the session at the recording time and embedded where they were
taken; works in `run` and `record`; retention deletes them with their transcript.

> 📖 **From scratch:** [Global hotkeys](../08-concepts/global-hotkeys.md), [Screen capture](../08-concepts/screen-capture.md),
> [Message loop and STA](../08-concepts/message-loop-and-sta.md), [P/Invoke](../08-concepts/p-invoke.md) and
> [WAV file format](../08-concepts/wav-file-format.md).

## The flow of one screenshot

```mermaid
sequenceDiagram
    participant K as Keyboard
    participant W as Windows (user32)
    participant H as HotkeyWindow (STA thread)
    participant C as WindowCapture
    participant P as Thread pool
    participant S as Sink (RecordingEngine.SaveScreenshot)
    participant F as CaptureFeedback
    K->>W: Shift+Win+X
    W->>H: WM_HOTKEY (id 0x4553)
    H->>F: Dismiss() (remove old outline, DwmFlush)
    H->>C: CaptureForeground()
    C-->>H: CapturedImage (bitmap, bounds, title)
    H->>P: Task.Run: ToPng(), sink(png, title)
    P->>S: SaveScreenshot(png, window)
    S-->>P: SessionScreenshot or null
    P->>H: BeginInvoke (back to STA thread)
    alt saved
        H->>F: Saved(bounds): tick + blue outline
    else null (no meeting) or error
        H->>F: Failed(bounds): low tone + red outline
        H->>W: tray balloon (notify)
    end
```

## ScreenshotSink

```csharp
/// <summary>Saves a screenshot (PNG) into the meeting being recorded; returns null when nothing is being recorded.</summary>
internal delegate SessionScreenshot? ScreenshotSink(byte[] png, string? window);
```

The shortcut does not know where screenshots go. It is given a function:

| Caller | Sink |
|---|---|
| `run` (`RunCommand.RunEngineAsync`) | `engine.SaveScreenshot` (method group): under the engine's lock, null when not recording, else `SessionStore.AddScreenshot(current, output, recorder.Elapsed, png, window)`. |
| `record` (`RecordCommand`) | A lambda that takes a local lock and returns null once the recording is stopping, else `store.AddScreenshot(session, ...)`. |

`SessionStore.AddScreenshot` (Core) reserves the transcript's future base path once per session
(`TranscriptWriter.ReserveBasePath(output, app, start, title)` → e.g. `<TranscriptsDir>\2026-12-02\1400-ms-teams`,
created as a folder), writes `00-12-34.png` there (`MakeUnique` adds a suffix for two shots in the same second),
appends a `SessionScreenshot(offset, fullPath, window title)` to the session and saves `session.json`. So the image
is on disk **in the transcripts folder at once**, even if Earshot crashes before the transcript is written; and
a meeting with screenshots is always kept, even if shorter than `Trigger.MinSessionSeconds` (README).

## ScreenshotHotkey

[`ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs).

### Constants and fields

| Member | Value | Meaning |
|---|---|---|
| `HotkeyId` | `0x4553` | An id of our choosing for `RegisterHotKey`; `0x45 0x53` are the ASCII codes of "ES" (Earshot). `WM_HOTKEY` carries it back in `wParam`. |
| `ModNoRepeat` | `0x4000` | `MOD_NOREPEAT`: holding the keys down does not fire repeated hotkeys. |
| `PerMonitorAwareV2` | `-4` | `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`, a pseudo-handle value. |
| `_hotkey` | `Hotkey` | The parsed shortcut. |
| `_options` | `ScreenshotOptions` | `Sound` and `Flash` are read here. |
| `_save` | `ScreenshotSink` | Where the PNG goes. |
| `_notify` | `Action<string,string>?` | `(title, message)` on failure: the tray's `ShowWarning`, or null. |
| `_loop` | `StaMessageLoop("Earshot screenshots", Run)` | The thread that owns the hotkey window. |
| `_feedback` | `CaptureFeedback?` | Created on the loop's thread. |
| `_busy` | `bool` | True while a PNG is being encoded and saved; only touched on the loop's thread. |

### Start

```csharp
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
    listener._loop.Start();
    return listener;
}
```

A static factory that may return `null`, which callers handle with `using var screenshots = ...` (a `using` on
null is allowed and does nothing). `Start` blocks until the loop runs or the body gave up (`StaMessageLoop.Start`
waits up to 10 s). The invalid-hotkey branch is a safety net: `ConfigValidator` already refuses an invalid
`Screenshots.Hotkey` when screenshots are enabled, so `run` and `record` would not get this far.

### Run: the thread body

```csharp
private void Run()
{
    HotkeyWindow? window = null;
    try
    {
        // Physical pixels for window bounds, screen copy and the outline, on every monitor.
        SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        _loop.CreateInvoker();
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
        _loop.Run();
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
        _loop.Invoker?.Dispose();
        _loop.Release();
    }
}
```

Line by line:

1. **`SetThreadDpiAwarenessContext(PerMonitorAwareV2)`.** On a 150 % display, a DPI-*unaware* thread sees a
   virtualized, scaled-down coordinate system: window rectangles would be wrong and the copy would be blurry or
   cropped. Making *this thread* per-monitor aware means every rectangle it reads (window bounds, monitor bounds)
   and every window it creates (the outline) is in **physical pixels**, on every monitor, even with different
   scales. It is set per thread, so the rest of Earshot is not affected. See [screen capture](../08-concepts/screen-capture.md).
2. `CreateInvoker()`: lets the thread-pool continuation come back to this thread later.
3. `CaptureFeedback` loads the two tones now, once.
4. `HotkeyWindow`: a *message-only* window (see below) that will receive `WM_HOTKEY`.
5. **`RegisterHotKey(hwnd, id, modifiers | MOD_NOREPEAT, vk)`**. Windows now sends `WM_HOTKEY` to that window
   whenever the combination is pressed, **whatever application has the focus**, and the key press is not passed
   to that application. It fails when another program registered the same combination; then the user is told
   (log, and a balloon when there is a tray), and the body returns **without** running a loop. See
   [global hotkeys](../08-concepts/global-hotkeys.md).
6. `_loop.Run()` pumps messages until disposed; then `UnregisterHotKey`.
7. `finally`: destroy the window, dispose the feedback (sound players), dispose the invoker, and `Release()` so
   `Start` returns even when the body ended early. The test
   `A_screenshot_shortcut_already_taken_is_reported_without_waiting` registers `Ctrl+Alt+Shift+F24` twice: the
   second start must report "Screenshot shortcut unavailable" and return in under 5 s.

> ⚠️ **Watch out.** A hotkey is registered for a **window**, and `WM_HOTKEY` is posted to the thread that owns that
> window. That is why the window, the registration and the message loop all live on the same dedicated thread.

### HotkeyWindow

```csharp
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
```

`NativeWindow` is the thinnest Windows Forms wrapper around a window handle: no form, no painting. A window whose
parent is `HWND_MESSAGE` (`-3`) is a **message-only window**: invisible, not enumerable, not in Alt+Tab, it exists
only to receive messages. `WndProc` is the window procedure: Windows Forms calls it for each message the loop
dispatches to this window. `WM_HOTKEY = 0x0312`; `wParam` is the id we registered.

### OnHotkey

```csharp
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
    }).ContinueWith(task => _loop.Invoker?.BeginInvoke(() =>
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
```

The design splits the work by what must be fast and where:

| Step | Thread | Why |
|---|---|---|
| `_busy` check | STA | A press while the previous shot is still being saved is ignored (no queue of shots). |
| `feedback.Dismiss()` | STA | The previous outline is removed **and the screen is updated** (`DwmFlush`) before copying, otherwise the blue frame of the last shot would appear in this one. |
| `CaptureForeground()` | STA | Copy the pixels **at once**, while the screen still shows what the user saw when pressing. It must also run on the DPI-aware thread. |
| `ToPng()` + `_save(...)` | thread pool (`Task.Run`) | PNG encoding of a 4K window and the disk write take tens of milliseconds (*illustrative*); doing them on the STA thread would block the message loop (the outline's fade timer, the next hotkey). |
| result → feedback | STA again (`BeginInvoke`) | `CaptureFeedback` creates and animates a Windows Forms window: it must run on the thread that owns it. |

Details:

- `using (captured)` disposes the bitmap as soon as the PNG bytes exist. `captured.Bounds` is a `Rectangle`
  (a value), still usable after the dispose.
- `ContinueWith(..., TaskScheduler.Default)`: the continuation itself runs on the pool; it only posts to the STA
  thread. Passing the scheduler explicitly avoids running on whatever scheduler happens to be current.
- The three outcomes: an exception (logged, red), `null` (no meeting being recorded: an `Info` log, red outline,
  a balloon "No meeting is being recorded, so the screenshot was not saved."), or a saved screenshot (tick and
  blue outline).
- The capture exceptions caught are those `WindowCapture` and GDI+ can throw: `InvalidOperationException`
  ("The foreground window is not on screen."), `ExternalException` (the base of `Win32Exception` from `BitBlt`,
  and of GDI+ errors), `ArgumentException` (GDI+ refuses a huge bitmap).

### Fail and Dispose

`Fail(area, message)` plays the failure feedback (outline only when an area is known) and calls `_notify("Screenshot
not saved", message)`. `Dispose()` is `_loop.Dispose()`: it ends the loop, and `Run`'s code after `_loop.Run()`
unregisters the hotkey and cleans up.

### The P/Invoke declarations

| Function | DLL | Use |
|---|---|---|
| `RegisterHotKey(HWND, int, uint, uint)` | user32 | Register the system-wide shortcut. `SetLastError = true` so `Marshal.GetLastWin32Error` could tell why (not used: any failure is reported the same way). |
| `UnregisterHotKey(HWND, int)` | user32 | Free it. |
| `SetThreadDpiAwarenessContext(IntPtr)` | user32 | Per-monitor DPI awareness for this thread (Windows 10 1607+). |

## Hotkey (Core)

[`Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs) lives in Core because `ConfigValidator` also needs
it (a wrong shortcut is a configuration error that `earshot config set` refuses at once). The same parser checks
`TaskDetection.Hotkey` (`Shift+Win+K` by default, when not empty) and is used by `GlobalHotkey`, the task shortcut,
which follows the same pattern as `ScreenshotHotkey` with its own id `0x4554` ("ET"). See
[global hotkeys](../08-concepts/global-hotkeys.md).

```csharp
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 0x1, Control = 0x2, Shift = 0x4, Win = 0x8 }

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
```

The enum values are exactly `MOD_ALT`, `MOD_CONTROL`, `MOD_SHIFT`, `MOD_WIN`, so `(uint)_hotkey.Modifiers` can be
passed to `RegisterHotKey` as is. `[Flags]` lets them be combined with `|`.

### TryParse

```csharp
var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
if (parts.Length == 0 || parts.Any(p => p.Length == 0))
{
    error = "expected a shortcut such as \"Shift+Win+X\"";
    return false;
}

var modifiers = HotkeyModifiers.None;
foreach (var part in parts[..^1])
{
    if (!ModifierNames.TryGetValue(part, out var modifier))
    {
        error = $"unknown modifier '{part}' (use Ctrl, Alt, Shift or Win)";
        return false;
    }

    if (modifiers.HasFlag(modifier))
    {
        error = $"modifier '{part}' is repeated";
        return false;
    }

    modifiers |= modifier;
}

if (!TryParseKey(parts[^1], out var code, out var name))
{
    error = ModifierNames.ContainsKey(parts[^1])
        ? "the shortcut must end with a key, e.g. \"Shift+Win+X\""
        : $"unknown key '{parts[^1]}' (use A-Z, 0-9, F1-F24, PrintScreen, Space, arrows...)";
    return false;
}

var candidate = new Hotkey(modifiers, code, name);
if (modifiers == HotkeyModifiers.None && !candidate.CanStandAlone)
{
    error = "add at least one modifier (Ctrl, Alt, Shift or Win) so normal typing is not captured";
    return false;
}
```

- Split on `+`, trimming spaces (`"win + shift + x"` works). An empty part (`"Shift+"`, `""`) is refused.
- Everything but the last part must be a modifier: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`, case-insensitive
  (`StringComparer.OrdinalIgnoreCase`). Repeats are refused.
- The last part is the key. The error message distinguishes "you ended with a modifier" from "unknown key".
- **A key alone is refused** unless it is never typed in normal use: `CanStandAlone` is `PrintScreen (0x2C)`,
  `Pause (0x13)` or `F13`–`F24 (0x7C–0x87)`. Registering plain `X` would steal every "x" the user types in every
  application.

### TryParseKey

| Input | Virtual-key code | Why that code |
|---|---|---|
| One ASCII letter or digit | The upper-case character itself (`'X'` = `0x58`, `'5'` = `0x35`) | Windows' virtual-key codes for A–Z and 0–9 equal their ASCII codes. |
| `F1`–`F24` | `0x70 + n - 1` (`F9` = `0x78`, `F13` = `0x7C`) | `VK_F1` is `0x70`, consecutive. |
| `Space`, `PageUp`, `PageDown`, `End`, `Home`, arrows, `PrintScreen`/`PrtSc`, `Insert`, `Delete`, `Pause` | from the `NamedKeys` table | Fixed `VK_` values. |

`ToString()` rebuilds a canonical form in a fixed order (`Ctrl+Alt+Shift+Win+Key`), so `"win + shift + x"` is shown
and logged as `Shift+Win+X`, and `PrtSc` as `PrintScreen`.

## WindowCapture and CapturedImage

[`WindowCapture.cs`](../../../../src/Earshot.Cli/Screenshots/WindowCapture.cs).

```csharp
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
```

`Bounds` is where the image was on screen in physical pixels (used to draw the outline at the same place);
`Window` is the window title (shown in the transcript), null for a whole monitor.

### Why copy the screen?

The class comment explains the main decision: **copying the screen** (instead of asking the window to paint itself,
as `PrintWindow` does) works with every kind of app, including GPU-rendered Chromium/WebView2 windows such as
Teams, WhatsApp and browsers. Those windows often paint black or empty when asked to draw themselves off-screen.
The cost: whatever covers the window (a notification, another window on top) is in the picture too. For a
"capture what I am looking at" button, that is the right trade.

### CaptureForeground

```csharp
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
```

1. **What to capture.** The foreground window (`GetForegroundWindow`), unless there is none, it is minimized
   (`IsIconic`), it is the desktop or the taskbar (`IsShell`), or its bounds cannot be read. In those cases: the
   whole **monitor under the mouse**. Pressing the shortcut with the desktop in front means "the screen I am
   looking at".
2. **Clip to the virtual screen.** The *virtual screen* is the rectangle that contains all monitors
   (`SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN` = 76–79). A maximized
   window extends a few pixels beyond its monitor; a window dragged half off-screen has parts that do not exist as
   pixels. `Intersect` keeps what can be copied. Coordinates can be negative (a monitor to the left of the main
   one).
3. **A 24-bit bitmap** (no alpha: the screen has none, and the PNG is smaller).
4. **`BitBlt` from the screen DC.** `GetDC(NULL)` is a device context for the whole screen. `graphics.GetHdc()`
   gives the bitmap's DC. `BitBlt` copies a rectangle from one to the other with the raster operation
   `SRCCOPY | CAPTUREBLT`. `CAPTUREBLT (0x40000000)` asks to include **layered windows** (open menus, tooltips,
   overlays), which are otherwise skipped. .NET's `Graphics.CopyFromScreen` would be simpler but rejects that flag
   combination (comment in the code).
5. **Release in `finally`.** Screen DCs are a limited system resource: `ReleaseDC` and `ReleaseHdc` always run.
6. **`catch { bitmap.Dispose(); throw; }`**: if anything fails after the bitmap was created, it is freed before
   the exception continues (the caller never received it, so nobody else would).

### TryGetBounds: the visible frame

```csharp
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
```

On Windows 10 and 11, `GetWindowRect` includes an **invisible resize border** of several pixels around each window
(the area where the mouse turns into a resize arrow). Capturing that rectangle would include a strip of whatever is
behind. `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS = 9)` asks the Desktop Window Manager for the visible
frame. It returns an `HRESULT` (0 = success); only if it fails does the code fall back to `GetWindowRect`.

### Helpers

| Helper | Behaviour |
|---|---|
| `MonitorUnderCursor()` | `GetCursorPos`, `MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST = 2)`, `GetMonitorInfo` → the monitor's full rectangle (`rcMonitor`, not the work area, so the taskbar is included). Falls back to the virtual screen. |
| `VirtualScreen()` | `GetSystemMetrics(76..79)`. |
| `IsShell(window)` | Class name (`GetClassName`) is `Progman` or `WorkerW` (desktop), `Shell_TrayWnd` or `Shell_SecondaryTrayWnd` (taskbars). |
| `GetTitle(window)` | `GetWindowTextLength` + `GetWindowText`; null when empty. |
| `Rect`, `NativePoint`, `MonitorInfo` | `[StructLayout(LayoutKind.Sequential)]` structs matching Win32's `RECT`, `POINT`, `MONITORINFO` field by field. `MonitorInfo.Size` must be set to `Marshal.SizeOf<MonitorInfo>()` before the call: Win32 uses it to know which version of the struct it received. |

## CaptureFeedback and FlashForm

[`CaptureFeedback.cs`](../../../../src/Earshot.Cli/Screenshots/CaptureFeedback.cs). The comment sets the rule:
"Discreet confirmation that never takes the focus". It must be used from the screenshot UI thread.

```csharp
internal sealed class CaptureFeedback(bool sound, bool flash) : IDisposable
{
    private static readonly Color SavedColor = Color.FromArgb(0, 120, 212);
    private static readonly Color FailedColor = Color.FromArgb(214, 40, 40);

    private readonly SoundPlayer? _saved = sound ? Load(Tones.Success()) : null;
    private readonly SoundPlayer? _failed = sound ? Load(Tones.Failure()) : null;
    private FlashForm? _flash;

    public void Saved(Rectangle area)
    {
        Play(_saved);
        Flash(area, SavedColor);
    }

    public void Failed(Rectangle? area)
    {
        Play(_failed);
        if (area is { } bounds)
        {
            Flash(bounds, FailedColor);
        }
    }

    // ...
}
```

`RGB(0, 120, 212)` is the blue of Windows' default accent colour (`#0078D4`).

It uses a C# 12 *primary constructor* (`(bool sound, bool flash)`): the parameters are available in the whole
class. With `Sound = false` no player is even created.

| Member | Behaviour |
|---|---|
| `Load(wav)` | `new SoundPlayer(new MemoryStream(wav))` and `Load()` now, so playing later is instant. |
| `Play(player)` | `player?.Play()` (asynchronous, returns at once). `InvalidOperationException` / `TimeoutException` (no audio device) are ignored: "the outline is still shown". |
| `Flash(area, color)` | If flashing is on: dismiss any previous outline, create a `FlashForm`, subscribe to its `Finished` (dispose it, and clear `_flash` if it is still the current one), start it. |
| `Dismiss()` | Disposes the current outline at once and calls `DwmFlush()`, which waits until the Desktop Window Manager has composed the next frame, i.e. until the outline is really gone from the screen. Called before each capture. |
| `Dispose()` | Disposes the outline and both players. |

### FlashForm

A `Form` that is **click-through, never activated, top-most, and fades out by itself**:

```csharp
private const int WsExTopmost = 0x8;
private const int WsExTransparent = 0x20;
private const int WsExToolWindow = 0x80;
private const int WsExNoActivate = 0x08000000;
private const int Thickness = 4;
private const int HoldMs = 250;
private const int FadeMs = 350;
private const double StartOpacity = 0.95;

// ...

public FlashForm(Rectangle area, Color color)
{
    _area = area;
    _color = color;
    FormBorderStyle = FormBorderStyle.None;
    ShowInTaskbar = false;
    StartPosition = FormStartPosition.Manual;
    AutoScaleMode = AutoScaleMode.None;
    BackColor = Color.Magenta;
    TransparencyKey = Color.Magenta; // the inside stays see-through
    Opacity = StartOpacity;
    Bounds = area;
    _timer.Tick += (_, _) => Tick();
}

protected override bool ShowWithoutActivation => true;

protected override CreateParams CreateParams
{
    get
    {
        var parameters = base.CreateParams;
        parameters.ExStyle |= WsExTopmost | WsExTransparent | WsExToolWindow | WsExNoActivate;
        return parameters;
    }
}
```

| Setting | Effect |
|---|---|
| `FormBorderStyle.None`, `ShowInTaskbar = false` | No title bar, no taskbar button. |
| `BackColor = TransparencyKey = Magenta` | Every magenta pixel is fully transparent: only the 4-pixel border painted in `OnPaint` is visible. |
| `Opacity = 0.95` | The window is *layered*; opacity can then be animated. |
| `WS_EX_TOPMOST` | Above normal windows. |
| `WS_EX_TRANSPARENT` | Mouse clicks go **through** it to the window below. |
| `WS_EX_TOOLWINDOW` | Not in Alt+Tab. |
| `WS_EX_NOACTIVATE` + `ShowWithoutActivation` | Showing it never steals the focus from the meeting app (typing in a chat is not interrupted). |
| `AutoScaleMode.None`, `WndProc` ignoring `WM_DPICHANGED (0x02E0)` | The bounds are already in physical pixels (the thread is per-monitor aware): Windows Forms must not rescale or move the form when it lands on a monitor with another DPI. |

`Start()` shows the form, sets the bounds **again** after `Show()` (physical pixels; showing can adjust them), and
starts a 15 ms timer. `OnPaint` fills four rectangles (top, bottom, left, right) of `Thickness = 4`. `Tick` holds
full opacity for 250 ms, then fades linearly over 350 ms:

```csharp
var opacity = StartOpacity * (1 - ((elapsed - HoldMs) / FadeMs));
```

and raises `Finished` when it reaches 0. The whole outline lasts 600 ms.

## Tones

[`Tones.cs`](../../../../src/Earshot.Cli/Screenshots/Tones.cs): "Short, quiet feedback sounds generated in memory
(no sound files to ship)".

```csharp
private const int SampleRate = 44100;

public static byte[] Success() => Wav([(1568, 0.04), (0, 0.025), (2093, 0.06)], volume: 0.12);
public static byte[] Failure() => Wav([(392, 0.09), (0, 0.035), (262, 0.16)], volume: 0.2);
```

| Tone | Notes | Character |
|---|---|---|
| Success | 1568 Hz (G6) for 40 ms, 25 ms silence, 2093 Hz (C7) for 60 ms; volume 12 % | Two soft, high, *rising* blips. |
| Failure | 392 Hz (G4) for 90 ms, 35 ms silence, 262 Hz (≈ C4) for 160 ms; volume 20 % | Two lower, *falling* notes. |

(The note names are the standard equal-temperament names of those frequencies.) Rising = good, falling = bad is a
common sound-design convention; the failure is louder and longer because it needs attention.

### Wav: synthesis

```csharp
foreach (var (hz, seconds) in notes)
{
    var count = (int)(seconds * SampleRate);
    var fade = Math.Min(count / 2, SampleRate / 200); // 5 ms
    for (var i = 0; i < count; i++)
    {
        if (hz <= 0)
        {
            samples.Add(0);
            continue;
        }

        var envelope = Math.Min(1, Math.Min(i, count - 1 - i) / (double)Math.Max(fade, 1));
        var decay = Math.Exp(-3.0 * i / count);
        samples.Add((short)(Math.Sin(2 * Math.PI * hz * i / SampleRate) * envelope * decay * volume * short.MaxValue));
    }
}
```

Each sample is a sine wave `sin(2π·f·t)` with `t = i / 44100`, multiplied by:

- an **envelope**: a linear ramp up over the first 5 ms (`SampleRate / 200` = 220 samples) and down over the last
  5 ms. Starting or stopping a sine abruptly produces an audible **click** (a sudden jump in the waveform);
- a **decay** `e^(-3·i/count)`: the note fades to about 5 % by its end (`e^-3 ≈ 0.05`), like a struck bell, which
  sounds softer than a flat beep;
- the **volume** and `short.MaxValue` (32767) to scale into 16-bit integers.

Worked example: the success tone has `0.04 × 44100 = 1764` + `0.025 × 44100 = 1102` + `0.06 × 44100 = 2646` =
**5512 samples** (125 ms), i.e. `5512 × 2 = 11024` data bytes, 11068 bytes with the header. The test checks every
tone is between 0.05 and 0.5 s.

### Wav: the file header

```csharp
var dataBytes = samples.Count * 2;
writer.Write("RIFF"u8);
writer.Write(36 + dataBytes);
writer.Write("WAVE"u8);
writer.Write("fmt "u8);
writer.Write(16);
writer.Write((short)1); // PCM
writer.Write((short)1); // mono
writer.Write(SampleRate);
writer.Write(SampleRate * 2);
writer.Write((short)2);
writer.Write((short)16);
writer.Write("data"u8);
writer.Write(dataBytes);
```

| Write | Field | Value here |
|---|---|---|
| `"RIFF"`, `36 + dataBytes` | RIFF chunk id and size of everything after this field | 44-byte header minus the first 8, plus the data |
| `"WAVE"` | Form type | |
| `"fmt "`, `16` | Format chunk id and its size | 16 bytes for PCM |
| `(short)1` | Audio format | 1 = PCM (integers, no compression) |
| `(short)1` | Channels | mono |
| `SampleRate` | Samples per second | 44100 |
| `SampleRate * 2` | Bytes per second | 88200 (rate × block align) |
| `(short)2` | Block align | channels × 2 bytes |
| `(short)16` | Bits per sample | 16 |
| `"data"`, `dataBytes` | Data chunk id and size | samples × 2 |

The canonical 44-byte header of a PCM WAV, written by hand. `"RIFF"u8` is a UTF-8 string literal (a
`ReadOnlySpan<byte>`), so the four ASCII bytes are written without an encoding step. `BinaryWriter` writes
little-endian integers, which is what WAV expects. See [WAV file format](../08-concepts/wav-file-format.md) and
[sampling and PCM](../08-concepts/sampling-and-pcm.md). The tones play at 44.1 kHz, unlike the recordings, which are
16 kHz (what Whisper wants); a feedback beep is for human ears.

## What if...?

| Situation | What happens |
|---|---|
| The shortcut is pressed with no meeting being recorded | Sink returns null: low tone, red outline, balloon "No meeting is being recorded, so the screenshot was not saved." (with a tray), Info log. |
| Another app owns `Shift+Win+X` | `RegisterHotKey` fails: warning log, balloon "Screenshot shortcut unavailable" with the `config set` hint; recording unaffected. |
| `Screenshots.Hotkey` is changed while Earshot runs | `Screenshots.*` is restart-only (`LiveConfig`): the new shortcut applies after a restart (README says so). |
| The shortcut is invalid in `config.json` | `ConfigValidator` refuses the whole configuration ("Screenshots.Hotkey is invalid: ..."), so Earshot does not start until it is fixed or `Screenshots.Enabled` is false. |
| The desktop or the taskbar is in front | The whole monitor under the mouse is captured, without a window title. |
| The foreground window is minimized | Same: the monitor under the mouse. |
| The window is partly off-screen | Only the visible part (clipped to the virtual screen) is captured; the outline is drawn there. |
| The window is entirely off-screen | `InvalidOperationException("The foreground window is not on screen.")` → "Could not capture the screen", no outline (no area). |
| Two presses in quick succession | The second is ignored while the first PNG is being saved (`_busy`). |
| Two shots in the same second | `FileNameTemplate.MakeUnique` gives the second file another name. |
| No audio output device | The tone fails silently; the outline is shown. |
| A screen with 150 % scaling, or two monitors with different scales | The thread is per-monitor DPI aware: bounds, copy and outline are in physical pixels. |
| Sharing the screen *with computer sound* | The tick plays on the speakers and may be heard by others (README); `Screenshots.Sound = false` turns it off. |
| Disk full while saving | The sink throws; `task.IsFaulted` → error log, red outline, "Could not save the screenshot: ...". |
| Protected content (DRM video) | Not handled specially: copying the screen gives whatever the compositor returns for it (often black). *Not verified in the code.* |

## Settings that affect this module

| Key | Default | Validation | Live? |
|---|---|---|---|
| `Screenshots.Enabled` | `true` | — | Restart (`Screenshots.*` is restart-only). |
| `Screenshots.Hotkey` | `"Shift+Win+X"` | `Hotkey.TryParse` when enabled | Restart. |
| `Screenshots.Sound` | `true` | — | Restart. |
| `Screenshots.Flash` | `true` | — | Restart. |
| `Output.Notifications` | `true` | — | Live (only affects the failure balloons, through the tray). |
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | — | Where images go (read per screenshot through the options). |

## Tests

| Test | What it proves |
|---|---|
| `HotkeyTests.Parses_shortcuts` (8 cases) | Case and spaces, `Control`/`Windows` aliases, F-keys, `PrtSc` → `PrintScreen`, `PrintScreen` and `F13` alone; canonical `ToString`. |
| `HotkeyTests.Rejects_invalid_shortcuts` (10 cases) | null, empty, trailing `+`, ends with a modifier, unknown modifier, repeated modifier, unknown key, `X` alone, `F5` alone, `F25`. |
| `HotkeyTests.Validator_checks_the_shortcut_only_when_screenshots_are_enabled` | `ConfigValidator` reports `Screenshots.Hotkey` only when enabled. |
| `ScreenshotTranscriptTests.Markdown_places_each_screenshot_before_the_next_paragraph` | Images sorted by time and placed between paragraphs; the title's `[beta]` escaped and newline flattened. |
| `ScreenshotTranscriptTests.Links_with_spaces_use_angle_brackets` | `![...](<14 00 (teams)/00-00-00.png>)`. |
| `ScreenshotTranscriptTests.Text_lists_screenshots_in_order` | The `.txt` format's `[00:12:34] Screenshot: ... (title)` line. |
| `ScreenshotTranscriptTests.Write_copies_screenshots_into_a_folder_named_after_the_transcript` | Folder named like the transcript; a missing image is skipped. |
| `ScreenshotTranscriptTests.Retention_deletes_the_screenshots_of_old_transcripts_but_not_other_files` | Retention removes Earshot's images (and counts their bytes) but keeps a user's file, and removes the folder once empty. |
| `ToneTests.Feedback_sounds_are_short_valid_wav_files` | `RIFF`/`WAVE`, correct sizes in the header, 0.05–0.5 s. |
| `StaMessageLoopTests.A_screenshot_shortcut_already_taken_is_reported_without_waiting` | A taken shortcut is reported through `notify` and `Start` returns at once. |

The capture itself (`WindowCapture`) and the outline are not unit-tested: they need a real desktop. The csproj
comment says the shortcut was verified by hand on a trimmed build.

## Self-check

1. Why do the hotkey window, `RegisterHotKey` and the message loop have to be on the same thread?
   <details><summary>Answer</summary>A hotkey is registered for a window, and Windows posts <code>WM_HOTKEY</code> to the message queue of the thread that owns that window. Only a message loop on that thread will retrieve and dispatch it to the window's <code>WndProc</code>.</details>
2. Why does the screenshot thread call `SetThreadDpiAwarenessContext(PER_MONITOR_AWARE_V2)`?
   <details><summary>Answer</summary>So that window bounds, monitor bounds and the outline window are all in physical pixels on every monitor. A DPI-unaware thread would get scaled, virtualized coordinates and capture the wrong area or a blurry image on scaled displays.</details>
3. Why is the image captured on the STA thread but encoded and saved on the thread pool?
   <details><summary>Answer</summary>The copy must happen at once, while the screen still shows what the user saw, and on the DPI-aware thread. PNG encoding and disk writing are slower and would block the message loop (outline animation, next hotkey), so they go to the pool; the result comes back with <code>BeginInvoke</code> because the feedback window belongs to the STA thread.</details>
4. What does `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)` give that `GetWindowRect` does not?
   <details><summary>Answer</summary>The visible frame of the window. On Windows 10/11 <code>GetWindowRect</code> includes invisible resize borders, which would add a strip of the background to the capture.</details>
5. What makes the outline click-through and unable to steal focus?
   <details><summary>Answer</summary><code>WS_EX_TRANSPARENT</code> (mouse goes through), <code>WS_EX_NOACTIVATE</code> and <code>ShowWithoutActivation</code> (never activated), plus <code>WS_EX_TOOLWINDOW</code> (not in Alt+Tab) and a magenta transparency key so only the 4-pixel border is visible.</details>
6. Why are the tones faded in and out over 5 ms?
   <details><summary>Answer</summary>Starting or stopping a sine wave abruptly makes a sudden jump in the waveform, heard as a click. A short linear ramp at both ends removes it.</details>
7. Why is `Shift+Win+X` allowed but `X` alone refused, while `F13` alone is allowed?
   <details><summary>Answer</summary>A global hotkey swallows the key everywhere. A key used in normal typing must have a modifier, or the user could not type it any more. PrintScreen, Pause and F13–F24 are not typed in normal use, so they may stand alone.</details>
