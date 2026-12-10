# Global hotkeys

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** a *global hotkey* is a key combination that a program asks Windows to reserve for it, so the
> program is told when the user presses it, even while another app has the focus.

## The problem it solves

Normally key presses go to the window that has the **keyboard focus**. During a meeting that is Teams, a browser or
a slide deck, never Earshot (which may not even have a visible window). Yet the user wants one key combination,
pressed anywhere, to take a screenshot and attach it to the meeting, and, with task detection on, another one to say
"there is a task here".

There are two ways to see keys pressed in other apps:

| Way | How | Cost |
|---|---|---|
| **Low-level keyboard hook** (`SetWindowsHookEx(WH_KEYBOARD_LL)`) | Windows calls you for **every** key press in every app. | You see everything the user types (a privacy and security smell), you slow typing down if you are slow, and antivirus tools distrust it. |
| **Registered hotkey** (`RegisterHotKey`) | You name **one** combination; Windows sends you a message only when it is pressed. | Only one app may own a combination; you must pick keys nobody else uses. |

Earshot uses the second one: it learns about exactly the combinations it registered and nothing else.

## Analogy

> 💡 **Analogy.** A building's reception desk. A low-level hook is like asking reception to read you every letter
> that arrives for anyone. A registered hotkey is like reserving one mailbox: "anything addressed to *Shift+Win+X*
> comes to me". Only one tenant can hold a given mailbox; if it is taken, reception says no.
> Where it stops working: a real mailbox keeps letters until you collect them, while a hotkey press is a message in
> your thread's queue: if your thread runs no message loop, you never hear about it.

## How it works

### 1. Register

```c
BOOL RegisterHotKey(HWND hWnd, int id, UINT fsModifiers, UINT vk);
```

- `hWnd` — the window that will receive the message. It may be invisible.
- `id` — your own number for this hotkey, so one window can own several.
- `fsModifiers` — a bit mask: `MOD_ALT` 0x1, `MOD_CONTROL` 0x2, `MOD_SHIFT` 0x4, `MOD_WIN` 0x8, plus
  `MOD_NOREPEAT` 0x4000 (do not send it again while the key is held down).
- `vk` — the **virtual-key code** of the main key.

It returns `FALSE` if another program (or Windows itself) already registered that combination.

### 2. Receive

When the user presses the combination, Windows posts `WM_HOTKEY` (0x0312) to the thread that owns `hWnd`, with
`wParam` = the `id`. The thread's [message loop](message-loop-and-sta.md) dispatches it to the window procedure.

### 3. Unregister

`UnregisterHotKey(hWnd, id)` frees the combination. Windows also frees it when the window is destroyed or the
process ends, but releasing it explicitly is good manners.

### Virtual-key codes

A virtual-key code names a **physical key's meaning**, not a character. Some values Earshot uses:

| Key | Code | Rule |
|---|---|---|
| `A`–`Z`, `0`–`9` | The ASCII code of the upper-case letter or digit (`X` = 0x58) | `code = c` |
| `F1`–`F24` | 0x70–0x87 | `0x70 + number - 1` |
| `Space` | 0x20 | named table |
| `PrintScreen` | 0x2C | named table |
| `Pause` | 0x13 | named table |

### Worked example: `Shift+Win+X`

Earshot's default hotkey is `Shift+Win+X`.

```
modifiers = Shift (0x4) | Win (0x8)          = 0x000C
flags     = 0x000C | MOD_NOREPEAT (0x4000)   = 0x400C
vk        = 'X'                              = 0x58
RegisterHotKey(hwnd, 0x4553, 0x400C, 0x58)
```

`0x4553` is Earshot's id: the ASCII bytes of "ES".

The task shortcut, `Shift+Win+K` by default (`TaskDetection.Hotkey`), works the same way on a thread and window of
its own, with another id:

```
modifiers = Shift (0x4) | Win (0x8)          = 0x000C
flags     = 0x000C | MOD_NOREPEAT (0x4000)   = 0x400C
vk        = 'K'                              = 0x4B
RegisterHotKey(hwnd, 0x4554, 0x400C, 0x4B)   // 0x4554 = "ET"
```

```mermaid
sequenceDiagram
    participant U as User (in Teams)
    participant W as Windows
    participant Q as "Earshot screenshots" thread
    participant H as HotkeyWindow (message-only)
    Note over Q,H: at start: RegisterHotKey(H, 0x4553, 0x400C, 0x58)
    U->>W: presses Shift+Win+X
    W->>Q: post WM_HOTKEY (wParam = 0x4553)
    Q->>H: DispatchMessage
    H->>H: WndProc: Msg == 0x0312 and WParam == 0x4553 → OnHotkey()
    Note over U: Teams never sees the key press
```

### Where the message goes: a message-only window

`RegisterHotKey` needs a window, but Earshot shows none. The answer is a **message-only window**: a window whose
parent is `HWND_MESSAGE` (-3). It is never drawn and is not listed among top-level windows; it only receives
messages. In Earshot it is a tiny `NativeWindow`:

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

(from [`ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs)). Passing `0` (no
window) to `RegisterHotKey` is also allowed; then `WM_HOTKEY` goes to the thread's queue with no window, and a
WinForms loop would not dispatch it to any `WndProc`. A window is simpler.

### The registration and its failure

```csharp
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
```

Note the order: register, run the loop (which blocks until shutdown), unregister. All three happen on the same
thread, because the hotkey belongs to the thread that owns the window. A failure does not stop recording:
screenshots are a convenience.

[`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) is the same code made general: a
name (`"task"`) and an `Action` instead of the screenshot logic. `GlobalHotkey.Start(keys, name, pressed, notify)`
returns null for empty keys, and for keys `Hotkey.TryParse` refuses (warning "The task shortcut is invalid (...)").
When `RegisterHotKey` fails it logs and shows "Shortcut unavailable" with "The task shortcut Shift+Win+K is already
used by another app. Choose another one in the Earshot app."; when it works the log says "Task shortcut:
Shift+Win+K.". An exception thrown by the action is caught and logged ("The task shortcut failed."), so the loop
keeps running. The action is `TaskDetector.MarkHere()`: a placeholder card at once, and the next check reads the
last 90 seconds again (see [core-task-detection.md](../03-modules/core-task-detection.md)).

### Choosing safe combinations

A global hotkey steals the keys from every other app. So Earshot's parser refuses a plain letter:

```csharp
/// <summary>Keys that may be used without a modifier (they are not typed in normal use).</summary>
private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24
```

Only `PrintScreen`, `Pause` and `F13`–`F24` may stand alone. Everything else needs at least one modifier, "so normal
typing is not captured". Windows itself owns many `Win+…` combinations; picking `Shift+Win+…` lowers the chance of a
clash, but any app can still take one first.

## Where it appears in Earshot

| Class | What it does |
|---|---|
| [`Hotkey`](../03-modules/cli-screenshots.md#hotkey-core) (Core) | Parses text such as `Shift+Win+X` into modifiers (with the `MOD_*` values) and a virtual-key code; prints it back in a fixed order. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Owns the thread, the message-only window, `RegisterHotKey`/`UnregisterHotKey`, and `OnHotkey`. |
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md#stamessageloop) | The message loop that delivers `WM_HOTKEY`. |
| [`GlobalHotkey`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | The task shortcut: the same thread, window and registration, running any `Action`. Started by `RunCommand` only while `TaskDetection.Enabled`. |
| `ConfigValidator` ([core-configuration.md](../03-modules/core-configuration.md)) | Refuses an invalid `Screenshots.Hotkey` when screenshots are enabled, an invalid `TaskDetection.Hotkey` when it is not empty, and a `TaskDetection.Hotkey` with the same keys as `Screenshots.Hotkey` while screenshots are enabled. |
| `TrayIcon` ([cli-background-and-tray.md](../03-modules/cli-background-and-tray.md#trayicon)) | Shows the "Screenshot shortcut unavailable" and "Shortcut unavailable" balloons through the `notify` callback. |

`Screenshots.*` settings are read at start, so a new screenshot hotkey needs a restart of the recorder. The task
shortcut follows its settings live: `RunCommand.UpdateTaskHotkey` runs after every applied configuration reload and
registers `TaskDetection.Hotkey` again when the keys or `TaskDetection.Enabled` changed (see
[cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#runengineasync-the-recorder-itself)).
The two shortcuts must differ: only one of them could be registered (the screenshot one, which starts first), so
while `Screenshots.Enabled` is on `ConfigValidator` refuses a `TaskDetection.Hotkey` with the same keys, however they
are written ("TaskDetection.Hotkey must differ from Screenshots.Hotkey (Shift+Win+X).").

## 🧪 Try it

A tiny program (`dotnet run app.cs`, .NET 10+ SDK) that registers `Ctrl+Alt+Shift+F24` (very unlikely to be taken; the
same combination Earshot's tests use) and prints when it fires. Most keyboards have no F24 key, so it also shows what
happens when the combination is free but unused. Change `0x87` to `0x4B` (`K`) to try a key you can press.

```csharp
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
using System.Runtime.InteropServices;
using System.Windows.Forms;

var window = new HotWindow();
bool ok = RegisterHotKey(window.Handle, 1, 0x2 | 0x1 | 0x4 | 0x4000, 0x87);
Console.WriteLine(ok ? "Registered. Press it, close with Ctrl+C." : $"Taken (error {Marshal.GetLastWin32Error()}).");
if (ok) Application.Run();

[DllImport("user32.dll", SetLastError = true)]
static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);

class HotWindow : NativeWindow
{
    public HotWindow() => CreateHandle(new CreateParams { Parent = -3 });
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) Console.WriteLine($"WM_HOTKEY id={m.WParam} at {DateTime.Now:T}");
        base.WndProc(ref m);
    }
}
```

Run it twice at the same time: the second copy prints "Taken". That is exactly the case Earshot reports as
"Screenshot shortcut unavailable". (Program generic; it does not touch Earshot.)

## Going deeper

- 📚 [`RegisterHotKey` (Microsoft Learn)](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey)
- 📚 [`WM_HOTKEY`](https://learn.microsoft.com/windows/win32/inputdev/wm-hotkey)
- 📚 [Virtual-key codes](https://learn.microsoft.com/windows/win32/inputdev/virtual-key-codes)
- 📚 [Message-only windows](https://learn.microsoft.com/windows/win32/winmsg/window-features#message-only-windows)
- 📚 [Low-level keyboard hooks (`LowLevelKeyboardProc`)](https://learn.microsoft.com/windows/win32/winmsg/lowlevelkeyboardproc), the approach Earshot avoids

## Self-check

1. Why does Earshot use `RegisterHotKey` instead of a keyboard hook?
   <details><summary>Answer</summary>It only learns about one combination, never what the user types elsewhere, and it does not sit in the path of every key press.</details>
2. What is the `fsModifiers` value for `Ctrl+Shift+S` with `MOD_NOREPEAT`, and the `vk`?
   <details><summary>Answer</summary>0x2 | 0x4 | 0x4000 = 0x4006; vk = 'S' = 0x53.</details>
3. Why does `RegisterHotKey` fail, and what does the user see?
   <details><summary>Answer</summary>The combination is already registered by another app (or Windows). Earshot logs a warning and shows the "Screenshot shortcut unavailable" notice; recording continues.</details>
4. Why may `F13` be used alone but `F5` may not?
   <details><summary>Answer</summary>F13–F24 are not typed in normal use (most keyboards lack them), so taking them alone steals nothing. F5 is used by browsers and many apps.</details>
5. What would happen if the thread that called `RegisterHotKey` ran no message loop?
   <details><summary>Answer</summary><code>WM_HOTKEY</code> would sit in its queue unread, so nothing would happen when the user pressed the keys.</details>
6. Why does a new `TaskDetection.Hotkey` apply without a restart while a new `Screenshots.Hotkey` does not?
   <details><summary>Answer</summary><code>RunCommand</code> listens to <code>ConfigReloader.Applied</code> and, when the task keys changed, disposes the old <code>GlobalHotkey</code> (which unregisters it on its own thread) and starts a new one. <code>Screenshots.*</code> is restart-only, so <code>ScreenshotHotkey</code> is started once.</details>
