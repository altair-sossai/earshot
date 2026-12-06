# Console apps on Windows with Spectre.Console

[← WPF and MVVM](08-wpf-and-mvvm.md) · [Fundamentals](../README.md) · [Home](../README.md) · Next: [Modules →](../03-modules/README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

`earshot.exe` is a console program with about 40 commands, a live dashboard, progress bars, an interactive setup
wizard and a hidden background mode. This page teaches the pieces from zero (what a console program is on
Windows, arguments, exit codes, Ctrl+C) and then the library Earshot builds on, **Spectre.Console** (drawing) and
**Spectre.Console.Cli** (commands), and shows where each idea lives in the code.

> 📖 **From scratch:** [Console and terminal](../08-concepts/console-and-terminal.md) for the Windows side, and
> [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md) for the tokens used everywhere.

## 1. A console program on Windows

A Windows executable says in its header which **subsystem** it belongs to: *console* or *GUI*. A .NET project with
`<OutputType>Exe</OutputType>` is a console program (`WinExe` would be GUI). `earshot.exe` is `Exe`
([`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj)); `earshot-app.exe` (WPF) is GUI.

What "console" means in practice:

| Situation | What Windows does |
|---|---|
| Started from a terminal | It shares the terminal's console: same window, same input and output. |
| Started by double-click, the Start menu, the Run registry key | Windows **creates a new console** (a window) for it. |
| Started with `CREATE_NO_WINDOW` | It gets a console with no window: nothing is visible. |
| Output redirected (`earshot status > out.txt`, a pipe, a test) | stdout is a file or pipe, not a screen: no colours, no cursor movement, no questions. |

This explains one of Earshot's design choices: at logon, `earshot run --background` would open a black window,
so it starts a hidden copy of itself and exits
([BackgroundMode](../03-modules/cli-background-and-tray.md#backgroundmode)).

### Inside: conhost and Windows Terminal

The *console* is a Windows object (input buffer, screen buffer, modes). Something must draw it: historically
**conhost.exe** (the classic black window); on Windows 11 often **Windows Terminal**, which hosts the console
through a "pseudo console". Some behaviours differ: the classic window has *QuickEdit* (click to select, which
pauses output) and `GetConsoleWindow()` is the visible window; in Windows Terminal the console window is a hidden
stand-in owned by the terminal window. Earshot handles both in
[ConsoleWindow](../03-modules/cli-background-and-tray.md#consolewindow).

## 2. Arguments, options and exit codes

A program receives its **arguments** as an array of strings (`args`). The shell splits the command line on spaces
and removes quotes: `earshot search deploy "nota fiscal"` gives `["search", "deploy", "nota fiscal"]`.

Conventions most CLIs follow, and Earshot too:

| Kind | Example | Meaning |
|---|---|---|
| Command (verb) | `earshot models download` | What to do; can be nested (`models` is a *branch*). |
| Argument (positional) | `transcribe meeting.m4a` | Required `<FILE>` or optional `[NAME]`. |
| Option with value | `--minutes 30`, `-n 5` | Long form `--name`, short form `-x`. |
| Flag (option without value) | `--dry-run`, `--yes` | Present = true. |

When the program ends it returns an **exit code**, an integer the caller can test. Convention: `0` = success,
anything else = failure. In PowerShell it is `$LASTEXITCODE`; in cmd `%ERRORLEVEL%`; in a script
`earshot stop; if ($LASTEXITCODE -ne 0) { ... }`. Earshot uses only 0 and 1, with the rule "0 when what was asked
now holds" ([exit codes](../03-modules/cli-program-and-commands.md#exit-codes-at-a-glance)).

> 🧪 **Try it.** With Earshot installed, in PowerShell, using a throw-away data folder:
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-try"; earshot cleanup --dryrun; $LASTEXITCODE   # 1: unknown option
> earshot cleanup --dry-run; $LASTEXITCODE                                                # 0
> Remove-Item Env:EARSHOT_HOME
> ```

## 3. Ctrl+C

Pressing Ctrl+C in a console sends a *control event* to every process attached to it. By default a .NET program
then **ends immediately**. That is wrong for a recorder: the WAV file headers would never be finalized. .NET lets a
program intercept it (a generic example, not Earshot's code):

```csharp
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;   // keep the process alive
    cts.Cancel();      // ask the work to stop cleanly
};
```

The usual contract: first press = polite stop, second press = hard stop. Earshot implements it with cancellation scopes
in [CtrlCCancellation](../03-modules/cli-background-and-tray.md#ctrlccancellation). Closing the window, logging off
and shutting down are different events, caught with `SetConsoleCtrlHandler`
([ConsoleWindow.OnClose](../03-modules/cli-background-and-tray.md#onclose)).

## 4. Spectre.Console: drawing in the console

[Spectre.Console](https://spectreconsole.net) (version `0.57.2` in
[`Directory.Packages.props`](../../../../Directory.Packages.props)) draws rich output: colours, tables, panels,
trees, progress bars, live displays and prompts. It detects what the terminal supports (colours, Unicode,
interactivity) and degrades when output is redirected.

The entry point is the static `AnsiConsole` (or an `IAnsiConsole` instance, which tests can replace).

### Markup and escaping

Spectre's **markup** is a mini-language in square brackets:

```csharp
AnsiConsole.MarkupLine("[red]✗[/] Could not start recording.");
AnsiConsole.MarkupLine("[bold green]large-v3[/] [grey](active)[/]");
AnsiConsole.MarkupLine("[link]C:\\Users\\me\\Documents\\Earshot\\Transcripts[/]");
```

`[style]` opens, `[/]` closes. Styles: colours (`red`, `grey`, `deepskyblue1`, `grey23`...), `bold`, `link`...

The trap: **any text with brackets is parsed as markup**. A meeting titled `Sprint [beta]`, a path, an exception
message with `[0]`, would either throw (`Could not find color or style 'beta'`) or be mangled. The cure is
`Markup.Escape(text)`, which doubles the brackets (`[` → `[[`, `]` → `]]`), so they are printed literally.

The rule in Earshot: **anything that comes from outside the code is escaped** before it goes into markup: app
names, window titles, file paths, error messages, model descriptions, search results. Examples:

| Where | Code |
|---|---|
| Every message | `Ui.Error(m)` = `AnsiConsole.MarkupLine($"[red]✗[/] {Markup.Escape(m)}")` |
| Dashboard | `$"[red bold]● Recording[/] {Markup.Escape(status.CurrentApp ?? "")} ..."` |
| Skip confirmation | `AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) ...")` |
| Wizard model list | `Markup.Escape($"{m.Name,-20} ..." + " [downloaded]")`: the literal `[downloaded]` is shown as text |
| Search highlight | escape each run, *then* wrap matches in `[yellow]...[/]` (`SearchCommand.Highlight`) |

When text must not be interpreted at all, use `AnsiConsole.WriteLine(text)` (no markup) or plain
`Console.Out.Write`: `earshot config path` and `skill install --print` do that.

> ⚠️ **Watch out.** Escape *before* inserting your own tags, never after: escaping a string that already contains
> `[yellow]` would print the tag. And do not escape text that is already markup.

### Renderables

Everything Spectre draws is an `IRenderable`: `Markup`, `Text`, `Table`, `Grid`, `Panel`, `Rule`, `Rows`...
Renderables compose:

```csharp
var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadRight(2)).AddColumn();
grid.AddRow(new Markup("[grey]State[/]"), new Markup(state));
return new Panel(grid)
    .Header($"[bold]Earshot[/] [grey]{Markup.Escape(status.Version)} · {status.Mode}[/]")
    .Border(BoxBorder.Rounded)
    .Expand();
```

(from [`Dashboard.Overview`](../../../../src/Earshot.Cli/Infrastructure/Dashboard.cs)). `Table` has headers and
borders (`TableBorder.Rounded`, `TableBorder.None`); `Grid` is a table without borders, for label/value lists;
`Panel` boxes a renderable; `Rows` stacks several; `Rule` is a horizontal line with a title (the wizard's
"Earshot setup").

### Live displays

`AnsiConsole.Live(renderable).StartAsync(async ctx => ...)` draws a renderable and lets you replace it with
`ctx.UpdateTarget(...)`; Spectre moves the cursor back up and redraws **in place**. That is the dashboard:

```csharp
console.Live(RenderSnapshot(read(), footer))
    .AutoClear(false)
    .Overflow(VerticalOverflow.Ellipsis)
    .StartAsync(async live =>
    {
        while (!done())
        {
            // ...
            live.UpdateTarget(RenderSnapshot(snapshot, footer));
            await wait();
        }
    });
```

(`RunCommand.ShowLiveAsync`). `AutoClear(false)` keeps the last frame; `VerticalOverflow.Ellipsis` cuts what does
not fit, because a live display that scrolls cannot go back up to redraw.

### Inside: how "in place" works

Terminals understand **ANSI escape sequences**: bytes starting with `ESC [` (`\u001b[`) that move the cursor
(`ESC[3A` = up 3 lines), erase (`ESC[2K` = erase line) or set colours (`ESC[31m` = red). A live display remembers
how many lines it drew, moves up that many and writes the new frame. Windows 10+ consoles understand these when
"virtual terminal processing" is on, which .NET and Spectre enable. In tests, Earshot's `CliRunner` strips them
from captured output with the regex `\u001b\[[0-9;]*[A-Za-z]`, and `RunCommandTests` creates a console with
`Ansi = AnsiSupport.Yes` and a `StringWriter`, so cursor moves are written as codes instead of touching a real
console.

### Status spinners and progress bars

| API | Earshot use |
|---|---|
| `AnsiConsole.Status().Start("Moving models...", ctx => ...)` | A spinner with a label; `ctx.Status(...)` changes the label (`FolderMove` names each file). |
| `AnsiConsole.Progress().Columns(...).StartAsync(async ctx => { var t = ctx.AddTask("...", maxValue: 1); t.Value = ...; })` | `Ui.TaskProgress()` (description, bar, %, elapsed) for transcription; `Ui.DownloadProgress()` (adds downloaded bytes, speed, time left) for downloads. |

Progress tasks are updated from any thread; Earshot feeds them with `InlineProgress<T>`, an `IProgress<T>` that
calls the lambda synchronously (see [cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#recordsettings-and-recordcommand)).

### Prompts

| API | Shows | Used in |
|---|---|---|
| `AnsiConsole.Confirm(question, default)` | `[y/n]`, Enter = default | `skip` (default **No**), wizard yes/no questions, "Download it now?" |
| `new SelectionPrompt<T>().Title(...).AddChoices(...).UseConverter(...)` | A list moved with arrows | Wizard: language, model, trigger mode, microphone |
| `new TextPrompt<T>(...).DefaultValue(...).Validate(...).AllowEmpty()` | Typed input, converted to `T`, re-asked until valid | Wizard: folders, speaker label, retention days |

Prompts need an **interactive** console. Earshot checks first with `Ui.Interactive`
(`AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected`) and otherwise refuses
(`config` wizard, `skip` without `--yes`) instead of hanging on a question nobody can answer.

Tests drive prompts with `Spectre.Console.Testing`'s `TestConsole().Interactive()` and queued keys
(`PushKey(ConsoleKey.DownArrow)`, `PushTextWithEnter("7")`), assigned to `AnsiConsole.Console`
([`ConfigWizardTests`](../../../../tests/Earshot.Tests/Cli/ConfigWizardTests.cs)).

## 5. Spectre.Console.Cli: commands

Spectre.Console.Cli turns `args` into a typed **settings** object and runs a **command** class.

### Commands and settings

```csharp
public sealed class CleanupSettings : CommandSettings
{
    [CommandOption("--dry-run")]
    [Description("Only list what would be deleted.")]
    public bool DryRun { get; init; }

    [CommandOption("--days <DAYS>")]
    [Description("Override Retention.Days for this run.")]
    public int? Days { get; init; }

    public override ValidationResult Validate() =>
        Days is < 1 ? ValidationResult.Error("--days must be at least 1.") : ValidationResult.Success();
}

public sealed class CleanupCommand : Command<CleanupSettings>
{
    public override int Execute(CommandContext context, CleanupSettings settings, CancellationToken cancellationToken)
    {
        // ...
        return 0;
    }
}
```

(from [`CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs)).

| Element | Meaning |
|---|---|
| `[CommandOption("-m|--minutes <MINUTES>")]` | Short and long names; `<VALUE>` = required value, `[VALUE]` = optional value, no value = flag. |
| `[CommandArgument(0, "<FILE>")]` | Positional argument number 0, required (`<>`) or optional (`[]`); a `string[]` property takes all remaining words (`search <query>`). |
| `[Description(...)]` | Text of `--help`. |
| Property type | Spectre converts: `int`, `int?`, `bool`, enums (`--format Wav`), `string[]`, `FlagValue<string>` (`--project [FOLDER]`). A wrong value is a parse error. |
| `Validate()` | Cross-field checks after parsing, before `Execute`. |
| `Command<T>` / `AsyncCommand<T>` | `Execute` returns `int`, `ExecuteAsync` returns `Task<int>`: the exit code. |
| `EmptyCommandSettings` | For commands without options. |

### The app and the tree

```csharp
var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    // ...
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    // ...
    config.AddCommand<StopCommand>("stop").WithDescription("Stop the background recorder.");
    // ...
    config.AddBranch("models", branch =>
    {
        branch.SetDescription("List or download Whisper models.");
        branch.SetDefaultCommand<ModelsListCommand>();
        // ...
    });
    // ...
});

int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
// ...
```

(shortened from [`Program.cs`](../../../../src/Earshot.Cli/Program.cs)). Spectre creates the command and settings
classes by **reflection**; that is one reason the trimmed build keeps Spectre's assembly whole (csproj comment:
"the reflection they use (JSON settings, command-line binding...)"). See
[IL, JIT and ahead of time](../08-concepts/il-jit-and-ahead-of-time.md).

### Validation and errors

Three things can go wrong, each with its exception type:

```mermaid
flowchart LR
    A["args"] --> P["Parse"]
    P -- "unknown option, bad value, missing argument" --> E1["CommandParseException"]
    P --> V["Settings.Validate()"]
    V -- "ValidationResult.Error" --> E2["CommandRuntimeException"]
    V --> X["Execute"]
    X -- "anything thrown" --> E3["other exception"]
    E1 --> H["SetExceptionHandler"]
    E2 --> H
    E3 --> H
    H --> R["exit code"]
```

Earshot's handler prints every one with `✗` and logs only the third kind
([the "✗" rule](../03-modules/cli-program-and-commands.md#the-exception-handler-and-the--rule)).

### Strict parsing

By default Spectre does not reject an option it does not know: it collects it in `context.Remaining` (for
programs that forward extra arguments). The danger, found in Earshot: `cleanup --dryrun` ran a real clean-up.
`config.UseStrictParsing()` makes unknown options a `CommandParseException`
([the unknown-option rule](../03-modules/cli-program-and-commands.md#the-unknown-option-rule-usestrictparsing)).

### Cancellation tokens

In the version Earshot uses (0.57.2), `Execute(CommandContext, TSettings, CancellationToken)` receives a token:
the one passed to `app.RunAsync(args, token)`. Spectre.Console.Cli does **not** hook Ctrl+C itself (its assembly has no reference to
`Console.CancelKeyPress`), and Earshot calls `RunAsync(arguments)` without a token, so commands receive
`CancellationToken.None` and build their own Ctrl+C scope with `Ui.CancelOnCtrlC(cancellationToken)`.

## 6. How Earshot structures its CLI

| Layer | Where | Job |
|---|---|---|
| Entry point | `Program.cs` | Console setup, update clean-up, command tree, exception handler, restart after update. |
| Commands | `Commands/*.cs` | Parse settings, call Core, print, return 0/1. Thin: no audio, no Whisper, no files format logic. |
| UI helpers | `Infrastructure/Ui.cs`, `Dashboard.cs` | The `✓ ✗ • !` vocabulary, valid config, model downloads, progress bars, the dashboard drawing. |
| Process plumbing | `Infrastructure/*`, `Background/*` | Ctrl+C, close events, single window, hidden process, tray. |
| Logic | `Earshot.Core` | Everything else, shared with the WPF app. |

Habits visible in every command:

1. **Load a valid config or stop**: `var options = Ui.LoadValidConfig(new ConfigStore()); if (options is null) return 1;`.
2. **Override in memory, never on disk** for per-run options (`transcribe --language`, `details run --provider`).
3. **Talk to the recorder by signal**, never directly: `EngineControl.RequestStop/RequestSkip/...`.
4. **Refuse rather than block**: no questions without a console; `Close Earshot first (...)` when a running
   recorder would be in the way.
5. **One message vocabulary**: `Ui.Success/Info/Warning/Error`, always escaped.

## Self-check

1. What is the difference between `<VALUE>` and `[VALUE]` in a Spectre option or argument template?
   <details><summary>Answer</summary>Angle brackets: the value is required. Square brackets: it is optional (for an option, <code>FlagValue&lt;T&gt;</code> tells whether the flag was given and with what value).</details>
2. Why must `Markup.Escape` be applied to a window title before printing it with `MarkupLine`?
   <details><summary>Answer</summary>A title can contain square brackets, which Spectre would parse as style tags, throwing an error or hiding text. Escaping doubles them so they are printed literally.</details>
3. Which exception does a failed `Validate()` produce, and how does Earshot treat it?
   <details><summary>Answer</summary><code>CommandRuntimeException</code>; the handler prints its message with "✗", returns 1, and does not log it as an unhandled error.</details>
4. What would `earshot cleanup --dryrun` do without strict parsing?
   <details><summary>Answer</summary>Spectre would put <code>--dryrun</code> in the remaining arguments and run <code>cleanup</code> without dry-run, deleting files for real.</details>
5. How does a live display redraw without scrolling?
   <details><summary>Answer</summary>It writes ANSI escape sequences that move the cursor up over the lines it drew, then writes the new frame over them; content taller than the window is cut (ellipsis) because scrolled lines cannot be reached again.</details>
6. Why does `earshot run --background` not simply become the recorder when started at logon?
   <details><summary>Answer</summary>A console program started outside a terminal gets a new console window. It starts a hidden copy (CREATE_NO_WINDOW, EARSHOT_BACKGROUND=1) and exits, so no window stays open.</details>

## Going deeper

- 📚 [Spectre.Console documentation](https://spectreconsole.net) (markup, live, prompts, Cli).
- 📚 [Consoles (Microsoft Learn)](https://learn.microsoft.com/windows/console/), including
  [Console virtual terminal sequences](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences).
- 📚 [`Console.CancelKeyPress`](https://learn.microsoft.com/dotnet/api/system.console.cancelkeypress).
- 📚 [Exit codes / `Environment.ExitCode`](https://learn.microsoft.com/dotnet/api/system.environment.exitcode).
