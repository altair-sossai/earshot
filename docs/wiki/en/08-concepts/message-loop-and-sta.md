# Message loop and STA

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a Windows GUI thread spends its life in a *message loop*, taking messages (clicks, timers,
> hotkeys, "please run this") from its queue one at a time and handing each to the right window, and such a thread
> must live in a *single-threaded apartment* (STA).

## The problem it solves

Windows does not call your code directly when the mouse moves or a key is pressed. It cannot: your program may be
busy, and many threads may want to react. Instead, every event becomes a **message** (a small record: target
window, message number, two parameters) placed in the **message queue** of the thread that owns the target window.
That thread decides when to read it.

This gives a simple, safe model: all code that touches a window runs on **one** thread, one message at a time, so
windows need no locks. The price: someone must keep reading the queue (the loop), and code on other threads must
**ask** that thread to do UI work instead of doing it themselves.

Earshot meets this twice in the command line: the **tray icon** and the **screenshot shortcut** are Windows
Forms objects inside a console program whose main thread is busy with async code. Each gets a thread of its own
running a loop: [`StaMessageLoop`](../../../../src/Earshot.Cli/Infrastructure/StaMessageLoop.cs).

## Analogy

> 💡 **Analogy.** A restaurant kitchen with one chef and an order rail. Waiters (Windows, other threads) never cook:
> they clip tickets on the rail (`PostMessage`). The chef takes the next ticket, cooks it, takes the next. Nobody
> else touches the stove, so there are no collisions. If the chef stops taking tickets (a long task inside one
> message), orders pile up and the restaurant "is not responding".
> Where it stops working: a real chef can cook two dishes at once; a message loop strictly does one message at a
> time, and a message handler that blocks freezes everything on that thread.

## How it works

### The loop

At its core every GUI thread runs this (Win32, simplified):

```c
MSG msg;
while (GetMessage(&msg, NULL, 0, 0) > 0)   // wait for the next message; 0 means WM_QUIT
{
    TranslateMessage(&msg);                 // turn key presses into characters
    DispatchMessage(&msg);                  // call the target window's procedure (WndProc)
}
```

Windows Forms wraps it: `Application.Run(context)` runs the loop until `context.ExitThread()`, and each window's
`WndProc(ref Message m)` is called for its messages.

```mermaid
sequenceDiagram
    participant OS as Windows
    participant Q as Screenshot thread's queue
    participant L as Message loop (Application.Run)
    participant W as Windows on that thread
    OS->>Q: WM_HOTKEY (Shift+Win+X)
    L->>Q: GetMessage
    Q-->>L: WM_HOTKEY
    L->>W: HotkeyWindow.WndProc → OnHotkey copies the screen, saving goes to the pool
    Note over Q: when the PNG is saved, the pool posts "show the outline" (BeginInvoke)
    L->>Q: GetMessage
    Q-->>L: the posted delegate
    L->>W: runs it: FlashForm appears
    OS->>Q: WM_TIMER (FlashForm's timer, every 15 ms)
    L->>W: FlashForm fades a step
```

The tray has the same picture on **its own** thread, with `WM_TIMER` every 1000 ms calling `Refresh`. The two
loops are separate threads ("Earshot tray" and "Earshot screenshots") that share the `StaMessageLoop` class. The
title of commit `6bd4874` says they "share one message loop thread"; read it as "share one message loop class".

### Thread affinity

A window belongs to the thread that **created** it. Its messages go to that thread's queue, and Windows Forms
throws `InvalidOperationException` ("Cross-thread operation not valid") if another thread touches a control.
So in Earshot the tray's `NotifyIcon`, menu and timer are all created inside `TrayIcon.Run`, on the tray thread.

### Marshalling: Invoke and BeginInvoke

To run code on the loop's thread from elsewhere, post a message to one of its windows: `Control.BeginInvoke(action)`
(returns at once) or `Control.Invoke(action)` (waits for the result). `StaMessageLoop.CreateInvoker()` creates a
hidden `Control` for exactly that purpose. Two real uses:

| Code | From | To |
|---|---|---|
| `TrayIcon.ShowWarning` → `invoker.BeginInvoke(() => Notify(...))` | Screenshot or pool thread | Tray thread |
| `ScreenshotHotkey.OnHotkey` → `_loop.Invoker?.BeginInvoke(...)` | Thread-pool continuation | Screenshot thread |
| `StaMessageLoop.Dispose` → `invoker.Invoke(context.ExitThread)` | Main thread | The loop thread (only it may end its loop) |

### Apartments and STA

*Apartments* are a COM concept (see [COM interop](com-interop.md)): rules about which threads may call a COM
object. A **single-threaded apartment** (STA) thread promises that the objects it creates are only called on it,
and it runs a message loop so calls from other apartments can be delivered as messages. The shell's notification
icon, drag and drop, the clipboard, many dialogs and Windows Forms itself require STA. In .NET a thread's apartment
must be set **before** it starts:

```csharp
_thread = new Thread(body) { IsBackground = true, Name = name };
_thread.SetApartmentState(ApartmentState.STA);
```

(from `StaMessageLoop`). A WPF or WinForms `Main` gets it from `[STAThread]`; a console app's main thread is
MTA (multi-threaded apartment) by default, hence the dedicated thread.

### Timers that are messages

`System.Windows.Forms.Timer` does not use another thread: it asks Windows for `WM_TIMER` messages, so its `Tick`
runs **on the loop thread**, where touching the icon is allowed. That is why `TrayIcon` uses it (1000 ms) and
`FlashForm` uses it for the fade (15 ms). A `System.Threading.Timer` would fire on the thread pool.

### Message-only windows

A window does not have to be visible. One whose parent is `HWND_MESSAGE` exists only to receive messages:
Earshot's `HotkeyWindow` is one, the target of `WM_HOTKEY` (see [global hotkeys](global-hotkeys.md)).

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md#stamessageloop) | Creates the STA background thread, runs `Application.Run(ApplicationContext)`, offers an `Invoker`, ends the loop from its own thread. |
| [`TrayIcon`](../03-modules/cli-background-and-tray.md#trayicon) | Creates icon, menu and a WinForms timer on the loop thread; actions go to the pool with `Task.Run` so the loop never blocks. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Message-only window + `RegisterHotKey` on its loop thread; heavy work on the pool; result marshalled back. |
| [`CaptureFeedback.FlashForm`](../03-modules/cli-screenshots.md#capturefeedback-and-flashform) | A window animated by a WinForms timer on the screenshot thread. |
| WPF app ([app-shell-and-services.md](../03-modules/app-shell-and-services.md)) | WPF's `Dispatcher` is the same idea: `Dispatcher.BeginInvoke(BringToFront)` from the window-lock thread. |

## 🧪 Try it

A tiny program (`dotnet run app.cs` with the .NET 10+ SDK) that shows thread affinity and marshalling:

```csharp
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
using System.Windows.Forms;

var ready = new ManualResetEventSlim();
Control? invoker = null;
var ui = new Thread(() =>
{
    invoker = new Control();
    invoker.CreateControl();
    ready.Set();
    Application.Run();                       // the message loop
});
ui.SetApartmentState(ApartmentState.STA);
ui.IsBackground = true;
ui.Start();
ready.Wait();

Console.WriteLine($"main thread: {Environment.CurrentManagedThreadId}");
invoker!.Invoke(() => Console.WriteLine($"ran on UI thread: {Environment.CurrentManagedThreadId}, {Thread.CurrentThread.GetApartmentState()}"));
invoker.Invoke(Application.ExitThread);       // end the loop from its own thread
ui.Join();
```

You should see two different thread ids and `STA`. Remove the `SetApartmentState` line and try to show a
`MessageBox` from the UI thread to see what MTA breaks (behaviour varies by control).

## Going deeper

- 📚 [About messages and message queues (Microsoft Learn)](https://learn.microsoft.com/windows/win32/winmsg/about-messages-and-message-queues)
- 📚 [`Application.Run(ApplicationContext)`](https://learn.microsoft.com/dotnet/api/system.windows.forms.application.run)
- 📚 [`Control.Invoke` / `BeginInvoke`](https://learn.microsoft.com/dotnet/api/system.windows.forms.control.begininvoke)
- 📚 [Processes, threads and apartments (COM)](https://learn.microsoft.com/windows/win32/com/processes--threads--and-apartments)
- 📚 [Message-only windows](https://learn.microsoft.com/windows/win32/winmsg/window-features#message-only-windows)

## Self-check

1. Why can't the tray's `Refresh` run on a `System.Threading.Timer`?
   <details><summary>Answer</summary>That timer fires on thread-pool threads, but the <code>NotifyIcon</code> belongs to the tray thread. A <code>System.Windows.Forms.Timer</code> delivers <code>WM_TIMER</code> to the loop, so <code>Tick</code> runs on the right thread.</details>
2. What happens to the tray if a menu click handler blocks for 10 seconds?
   <details><summary>Answer</summary>The loop cannot read other messages: the icon stops updating and the menu stops responding. That is why Earshot runs the actions with <code>Task.Run</code>.</details>
3. When must `SetApartmentState(ApartmentState.STA)` be called?
   <details><summary>Answer</summary>Before the thread starts; the apartment cannot be changed afterwards.</details>
4. Why does `StaMessageLoop.Dispose` use `Invoke(context.ExitThread)` instead of calling `ExitThread` directly?
   <details><summary>Answer</summary>Ending a message loop must happen on the thread running it; <code>Invoke</code> posts the call to that thread.</details>
5. What is the hidden `Control` created by `CreateInvoker` for?
   <details><summary>Answer</summary>It has a window handle on the loop thread, so other threads can post delegates to that thread with <code>Invoke</code>/<code>BeginInvoke</code>.</details>
