# Console and terminal

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a Windows console program talks to a *console* (a text screen with an input buffer and
> modes, hosted by conhost or Windows Terminal) through three standard streams, and it can be told about Ctrl+C,
> the window closing or Windows shutting down through *control events*.

## The problem it solves

`earshot.exe` is a console program, but an unusual one. It may:

- show a live dashboard that redraws every second in a terminal;
- run for hours without any window (the background recorder);
- be closed by the user with the window's ✕ while recording, and still save the audio;
- be started by an AI agent that talks to it through stdin/stdout (`earshot mcp`), where one stray line of text
  would break the protocol;
- be run by the tests, which need plain text without colours.

Each of these depends on how the Windows console works. This page gives the model behind them.

## Analogy

> 💡 **Analogy.** The console is a **shared typewriter with a control panel**. The program types on the paper
> (stdout/stderr) and reads from the keyboard (stdin). The control panel has switches (console *modes*, such as
> QuickEdit) and a red phone (control events) that rings when someone presses Ctrl+C or wants to throw the
> typewriter away. Windows Terminal is a newer, nicer room that holds the same typewriter.
> Where it stops working: several programs can share one console at once (a shell and the program it started), so
> the switches and the paper are shared, and changing a switch affects everyone at that typewriter.

## How it works

### Console programs and GUI programs

Every Windows `.exe` is marked as one of two *subsystems*:

| Subsystem | .NET setting | Started from Explorer | Started from a terminal |
|---|---|---|---|
| Console | `<OutputType>Exe</OutputType>` | Gets a new console window | Shares the terminal's console; the shell waits for it |
| GUI | `<OutputType>WinExe</OutputType>` | No console | The shell does not wait; no console attached |

`earshot.exe` is a console program (`src/Earshot.Cli/Earshot.Cli.csproj` says `<OutputType>Exe</OutputType>`), even
though it also shows a tray icon. The desktop app (`Earshot.App`) is a GUI program.

To run a console program **without** a window, its parent passes `CREATE_NO_WINDOW`. In .NET that is
`ProcessStartInfo.CreateNoWindow = true` with `UseShellExecute = false`. Earshot does this for the background
recorder, and marks it with an environment variable so it knows its role:

```csharp
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
};
// ...
info.Environment[Variable] = "1";
```

(`BackgroundMode.CreateStartInfo`; `Variable` is `"EARSHOT_BACKGROUND"`.)

### conhost and Windows Terminal

The **console host** (`conhost.exe`) is the classic black window. It owns the screen buffer, the input buffer and
the modes. **Windows Terminal** is a separate app that hosts consoles through a *pseudo console* (ConPTY). For
compatibility, every console still has a console window handle (`GetConsoleWindow`). In Windows Terminal that
window is a hidden stand-in, **owned** by the terminal's real window. Earshot's `BringToFront` handles both:

```csharp
var owner = GetWindow(console, 4); // GW_OWNER
var window = owner != IntPtr.Zero ? owner : console;
if (IsIconic(window))
{
    ShowWindow(window, 9); // SW_RESTORE
}

SetForegroundWindow(window);
```

`SetForegroundWindow` only works if Windows allows it (a process may not steal the focus at will). The process
that asks for the dashboard first calls `AllowSetForegroundWindow(ASFW_ANY)` (`FrontWindow.AllowAnyToTakeForeground`)
so the running copy may come to the front.

### Standard streams and redirection

Every process has stdin, stdout and stderr. They point at the console, or at a file or pipe if the caller
**redirected** them. .NET tells you: `Console.IsInputRedirected`, `Console.IsOutputRedirected`. Earshot uses this to
decide whether a person is there:

```csharp
public static bool Interactive => AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected;
```

(from `Ui`). With no person, prompts are skipped and the live dashboard is not drawn. `earshot mcp` goes further: if
stdin is **not** redirected, it was started by hand, so it prints how to connect an agent; otherwise "stdout carries
the protocol only: nothing else may be written to it" (see [JSON-RPC and MCP](json-rpc-and-mcp.md)).

### Encoding

The console has its own *code page*. Earshot sets UTF-8 at start so names and the "✗"/"✓" symbols survive:

```csharp
Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
```

(the first lines of `Program.cs`). `false` means "no byte-order mark", which would otherwise appear as junk at the
start of redirected output.

### ANSI escape sequences

Colours, bold and cursor moves are sent as **escape sequences** inside the text: `ESC [ 1 m` for bold, `ESC [ 0 m`
to reset, `ESC [ 2 J` to clear. Modern Windows consoles understand them (virtual terminal processing). Spectre.Console
writes them for you (see [console apps with Spectre](../02-fundamentals/09-console-apps-with-spectre.md)). When the
output is captured, they are noise. Earshot's test runner turns colours off and strips what remains:

```csharp
start.Environment["EARSHOT_LANG"] = "en";
start.Environment["NO_COLOR"] = "1";
start.Environment["COLUMNS"] = "240";
// ...
// Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
return new CliResult(process.ExitCode, System.Text.RegularExpressions.Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
```

(`tests/Earshot.Tests/Support/CliRunner.cs`). `COLUMNS=240` gives Spectre a wide virtual console so tables are not
wrapped in the middle of a word.

### Console modes and QuickEdit

`GetConsoleMode`/`SetConsoleMode` read and change flags of the input buffer. **QuickEdit** (`0x0040`) lets the user
select text with the mouse. While a selection is active, the console **stops** the program's writes, so any thread
that writes to the console blocks. For a live dashboard that is a freeze. Earshot turns it off at start:

```csharp
public static void DisableQuickEdit()
{
    var handle = GetStdHandle(StdInputHandle);
    if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
    {
        return;
    }

    SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
}
```

`EnableExtendedFlags` (`0x0080`) must be set for the QuickEdit bit to be taken into account. The mode is not
restored on exit, and the console is shared with the shell, so in a classic conhost window QuickEdit stays off
after an `earshot` command. Windows Terminal handles mouse selection itself.

### Control events: Ctrl+C, close, logoff, shutdown

The console sends **control events** to every process attached to it:

| Value | Event | When |
|---|---|---|
| 0 | `CTRL_C_EVENT` | User presses Ctrl+C |
| 1 | `CTRL_BREAK_EVENT` | User presses Ctrl+Break |
| 2 | `CTRL_CLOSE_EVENT` | The console window is closed |
| 5 | `CTRL_LOGOFF_EVENT` | The user logs off (see the caveat below) |
| 6 | `CTRL_SHUTDOWN_EVENT` | Windows shuts down (see the caveat below) |

**Ctrl+C** in .NET is `Console.CancelKeyPress`. Setting `e.Cancel = true` keeps the process alive so the program
can stop cleanly. Earshot wraps it in `CtrlCCancellation`, a `CancellationTokenSource` that cancels on Ctrl+C. Several
scopes can be open at once: a press cancels every open scope and keeps the process alive; once none is left, the
next press ends the process as usual (see
[cli-background-and-tray.md](../03-modules/cli-background-and-tray.md#ctrlccancellation) and
[async/await and cancellation](async-await-and-cancellation.md)).

**Close, logoff, shutdown** need the Win32 `SetConsoleCtrlHandler`. Windows calls the handler **on a new thread**,
and after it returns `TRUE` (or after a timeout of a few seconds) it ends the process. Earshot's handler:

```csharp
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
```

The delegate is stored in a static field "for the lifetime of the process (the OS calls it from another thread)".
If only native code held it, the garbage collector could free it, and Windows would call freed memory.

`run` registers the action:

```csharp
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
```

```mermaid
sequenceDiagram
    participant U as User
    participant C as Console
    participant H as Handler thread (new)
    participant M as Earshot main code
    U->>C: clicks ✕
    C->>H: CTRL_CLOSE_EVENT (2)
    H->>M: cts.Cancel()
    M->>M: stop recording, finalize the WAV files
    M-->>H: stopped.Set()
    H-->>C: return true (waited 4 s at most)
    C->>C: ends the process
```

A caveat from Microsoft's documentation: a process that loads `user32.dll` (any window, tray icon or WinForms) does
**not** receive `CTRL_LOGOFF_EVENT` and `CTRL_SHUTDOWN_EVENT` through this handler; it gets window messages
(`WM_QUERYENDSESSION`, `WM_ENDSESSION`) instead. The recorder with a tray icon is such a process. So at shutdown
Earshot also relies on its recovery of unfinished recordings (see [WAV file format](wav-file-format.md)).
*Not verified by a test in this repository.*

## Where it appears in Earshot

| Class / file | What it does |
|---|---|
| `Program.cs` ([cli-program-and-commands.md](../03-modules/cli-program-and-commands.md)) | UTF-8 output, `DisableQuickEdit`, console title. |
| [`ConsoleWindow`](../03-modules/cli-background-and-tray.md#consolewindow) | QuickEdit, close handler, bring the window (or its terminal) to the front. |
| [`CtrlCCancellation`](../03-modules/cli-background-and-tray.md#ctrlccancellation) | Ctrl+C cancels every open cancellation scope; with none open, it ends the process. |
| [`Ui`](../03-modules/cli-background-and-tray.md#ui) | `Interactive`: a person is there only if Spectre says so and stdin is not redirected. |
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md#backgroundmode) | Starts the windowless recorder: `CreateNoWindow`, `EARSHOT_BACKGROUND=1`. |
| `RunCommand` ([cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#runcommand)) | Registers `OnClose`; sets `Console.Title` from the state. |
| `McpCommand` | Keeps stdout for the protocol; detects a hand-started server through `IsInputRedirected`. |
| `CliRunner` (tests) | `NO_COLOR`, `COLUMNS`, `EARSHOT_LANG`, strips ANSI codes. |

## 🧪 Try it

See redirection and exit codes from PowerShell, with a separate Earshot folder so nothing real is touched:

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-console-test"
earshot --version                      # to the console
earshot --version | Out-String         # stdout redirected into a pipe
earshot status --nonsense; $LASTEXITCODE   # strict parsing: an error and a non-zero exit code
$env:NO_COLOR = "1"; earshot --help    # no colours
Remove-Item Env:NO_COLOR, Env:EARSHOT_HOME
```

And a tiny program (`dotnet run app.cs`) to watch control events:

```csharp
Console.CancelKeyPress += (_, e) => { e.Cancel = true; Console.WriteLine("Ctrl+C: cleaning up, not dying"); };
Console.WriteLine($"stdin redirected: {Console.IsInputRedirected}, stdout redirected: {Console.IsOutputRedirected}");
Console.WriteLine("Press Ctrl+C a few times, then close the window.");
while (true) Thread.Sleep(1000);
```

Try `echo hi | dotnet run app.cs` to see `stdin redirected: True`. (A generic example, not Earshot's code.)

## Going deeper

- 📚 [Consoles (Microsoft Learn)](https://learn.microsoft.com/windows/console/consoles)
- 📚 [`SetConsoleCtrlHandler`](https://learn.microsoft.com/windows/console/setconsolectrlhandler) and [`HandlerRoutine`](https://learn.microsoft.com/windows/console/handlerroutine) (read the remarks about user32)
- 📚 [`SetConsoleMode`](https://learn.microsoft.com/windows/console/setconsolemode) (QuickEdit, extended flags, virtual terminal processing)
- 📚 [Console virtual terminal sequences](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences)
- 📚 [Pseudo console (ConPTY)](https://learn.microsoft.com/windows/console/creating-a-pseudoconsole-session)
- 📚 [`Console.CancelKeyPress`](https://learn.microsoft.com/dotnet/api/system.console.cancelkeypress)
- 📚 [NO_COLOR](https://no-color.org/)

## Self-check

1. Why does the background recorder get no window, even though `earshot.exe` is a console program?
   <details><summary>Answer</summary>It is started with <code>CreateNoWindow = true</code> (<code>CREATE_NO_WINDOW</code>) and <code>UseShellExecute = false</code>.</details>
2. What freezes when QuickEdit is on and the user clicks inside the console, and why?
   <details><summary>Answer</summary>The console stops output while a selection is active, so any thread writing to it (the dashboard) blocks until the selection ends.</details>
3. Why is the close handler delegate kept in a static field?
   <details><summary>Answer</summary>Only native code holds it after <code>SetConsoleCtrlHandler</code>; without a managed reference the garbage collector could collect it and Windows would call freed memory.</details>
4. What does Windows do after the close handler returns `true`?
   <details><summary>Answer</summary>It ends the process. That is why Earshot's handler first waits (up to 4 s) for the recording to stop.</details>
5. Why does `earshot mcp` care whether stdin is redirected?
   <details><summary>Answer</summary>Redirected stdin means an agent started it; then stdout must carry only protocol messages. Not redirected means a person started it, so it prints help instead.</details>
6. In Windows Terminal, which window does `BringToFront` raise?
   <details><summary>Answer</summary>The owner of the hidden console window (<code>GetWindow(..., GW_OWNER)</code>), which is the terminal's own window.</details>
