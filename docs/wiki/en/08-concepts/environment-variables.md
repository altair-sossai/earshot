# Environment variables

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** environment variables are named text values (`NAME=value`) that every process carries;
> a child process receives a copy of its parent's when it starts, which makes them a simple way to configure a
> program from outside and to hand small facts to a program you launch.

## The problem it solves

Some settings cannot live in the configuration file because they decide **which** configuration file to use,
or because they must apply before any file is read. Some facts must travel from one process to another at the
moment it starts, without a file, a pipe or a command-line argument the user might see. And some paths must be
written in a way that works for every user (`%USERPROFILE%\Documents`) instead of one machine's absolute path.

Environment variables solve all three:

1. **Out-of-band configuration.** `EARSHOT_HOME=D:\sandbox` moves all of Earshot's data, the configuration file
   included; `EARSHOT_LOG_LEVEL=Debug` makes the logger verbose before anything is logged.
2. **Parent-to-child messages.** The recorder tells its invisible copy "you are the background recorder"
   (`EARSHOT_BACKGROUND=1`); after a meeting it gives a user's script the transcript's path
   (`EARSHOT_TRANSCRIPT`).
3. **Portable paths.** `%LOCALAPPDATA%\Earshot\recordings` means the right folder for whoever runs it.

## Analogy

> 💡 **Analogy.** A backpack of labeled notes each process carries. When a process starts another, the child
> gets a photocopy of the parent's backpack, and the parent may add or remove notes in the copy before handing it
> over. The child can change its own notes, but that never changes the parent's backpack, nor the backpacks of
> children already started.
>
> Where it stops working: Windows also keeps "master" backpacks in the registry (for the user and for the
> machine), which new top-level programs (started by Explorer) get. Changing a variable in one terminal changes
> only that terminal's backpack, not the master copy.

## How it works

### Where a process's variables come from

```mermaid
flowchart TB
    M["Machine variables<br/>HKLM\\...\\Session Manager\\Environment"] --> X
    U["User variables<br/>HKCU\\Environment"] --> X
    X["Explorer's environment (at logon)"] --> T["Terminal (PowerShell)"]
    X --> R["Run key at logon:<br/>earshot.exe run --background"]
    T -->|"$env:EARSHOT_HOME = ...<br/>(this terminal only)"| C["earshot.exe started from the terminal"]
    R --> B["hidden recorder<br/>+ EARSHOT_BACKGROUND=1"]
    C --> B2["hidden recorder<br/>(inherits EARSHOT_HOME)"]
```

- Windows builds each user's environment from the machine and user variables stored in the registry.
- `Explorer.exe` gets that environment at logon, and everything it starts (Start menu, the Run key, desktop
  shortcuts) inherits it.
- A terminal can change its own copy: in PowerShell `$env:NAME = 'value'`, in `cmd.exe` `set NAME=value`.
  Programs started **from that terminal** inherit it; nothing else does.
- `setx NAME value` (or *Settings → System → About → Advanced system settings → Environment Variables*) writes
  the user's registry copy. Only programs started **afterwards** by Explorer see it; already-open terminals do
  not.

### Inheritance in .NET

`ProcessStartInfo.Environment` starts as a copy of the current process's variables. Adding or removing entries
changes only what the child gets:

```csharp
var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
info.Environment["EARSHOT_BACKGROUND"] = "1";   // the child gets it; we do not
Process.Start(info);
```

`Environment.SetEnvironmentVariable("NAME", "1")` changes **this** process's copy; children started afterwards
inherit it. Environment variable names on Windows are case-insensitive (`Path` and `PATH` are the same).

### `%NAME%` expansion

Windows text often contains `%NAME%` references. `Environment.ExpandEnvironmentVariables(text)` replaces each
one with its value; an unknown variable is left as is (`%NOPE%` stays `%NOPE%`). Earshot keeps the *unexpanded*
text in `config.json` and expands it only when it needs the real folder, so the same file works on any machine
and for any user.

| Variable | Typical value |
|---|---|
| `%USERPROFILE%` | `C:\Users\<name>` |
| `%APPDATA%` | `C:\Users\<name>\AppData\Roaming` (follows the user on roaming profiles) |
| `%LOCALAPPDATA%` | `C:\Users\<name>\AppData\Local` (this machine only) |
| `%TEMP%` | `C:\Users\<name>\AppData\Local\Temp` |

## Where it appears in Earshot

### Variables a user (or developer) sets

| Variable | Read by | Effect | Link |
|---|---|---|---|
| `EARSHOT_HOME` | `EarshotPaths` | All data in one folder: `config.json`, logs, models, recordings, `transcripts`; plus a per-folder suffix on kernel object names, the vault prefix and the startup entry, so the copy runs beside the installed one. `earshot connect` then writes to a pretend user folder, `<home>\profile`, never to the real settings of Claude and Codex. The installer's *Launch* step and the uninstaller's *delete data* option also read it. | [Configuration](../03-modules/core-configuration.md#earshotpaths), [Platform](../03-modules/core-platform.md) |
| `EARSHOT_CONFIG` | `EarshotPaths.ConfigFile` | Path of the configuration file only; the other folders do not move | [Configuration](../03-modules/core-configuration.md#earshotpaths) |
| `EARSHOT_LOG_LEVEL` | `Log.MinimumLevel` | `Debug`, `Info` (default), `Warning`, `Error`, any case | [Shared helpers](../03-modules/core-shared.md#log) |
| `EARSHOT_LANG` | the app's `Loc` | `en`, `pt` or `es`: forces the app's language (tests) | [App shell and services](../03-modules/app-shell-and-services.md) |
| `EARSHOT_CLI` | `Executables.FindCli` | Points the app at a specific `earshot.exe` (development builds, tests) | [Platform](../03-modules/core-platform.md#executables) |
| `EARSHOT_STARTUP_NAME` | `StartupRegistration` | Renames the HKCU Run value (tests) | [Platform](../03-modules/core-platform.md#startupregistration) |
| `EARSHOT_REPLAY` | `ReplayRecording.FromEnvironment` (from `RunCommand`) | A recorded meeting's folder (with its `session.json`) plays again as the meeting being recorded: a fake app, `meeting-replay`, holds the microphone from 3 s after start until the meeting has played, and the "recorder" writes its tracks little by little (every 500 ms). The real engine, live transcription, task detection, tray and app run on it. **Ignored unless `EARSHOT_HOME` is set too**, so it never touches the real install. A folder with no recorded meeting throws `InvalidOperationException` ("No recorded meeting in …"). | [Task detection](../03-modules/core-task-detection.md#trying-it) |
| `EARSHOT_REPLAY_SPEED` | same | How much faster than real time the replay plays: an invariant number above 0 and at most 20; anything else is 1 | same |
| `EARSHOT_REPLAY_MINUTES` | same | Play only the first N minutes (a whole number above 0); otherwise the whole meeting (the length of its first track) | same |
| `CODEX_HOME` (Codex's own) | `AgentConnector` | Where Codex keeps `config.toml`, when not in `~\.codex`; ignored with `EARSHOT_HOME` | [Agent skill](../03-modules/agent-skill.md#connecting-claude-and-codex-earshot-connect) |

A detail worth noticing in `EarshotPaths`:

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;
```

An **empty** variable counts as unset (`{ Length: > 0 }`), and `Home` is a property, read every time, so a
test that sets the variable sees the new paths at once. `Log.MinimumLevel` and the kernel object names in
`EngineControl`, by contrast, are read once (static initializers), so the variable must be set before the
process starts.

### Variables Earshot sets for its own children

| Variable | Set by | Read by | Meaning |
|---|---|---|---|
| `EARSHOT_BACKGROUND=1` | `BackgroundMode.CreateStartInfo` (CLI), `EngineClient.Start` (app), `Program.cs` after an update | `BackgroundMode.IsBackgroundProcess` | "You are the invisible recorder with the tray icon" |
| `EARSHOT_DASHBOARD_HANDOVER=1` | the terminal dashboard, in its own process before reopening as a new version | `RunCommand` | Wait up to 10 s for the window role (the old dashboard is closing) |
| `EARSHOT_APP_HANDOVER=1`, `EARSHOT_APP_PAGE` | `App.Reopen` | `App.ClaimWindow`, `App.ShowMain` | Same for the app window; which page to show first. Without it, `ShowMain` takes the page the tray asked for (`AppPageRequest.Take()`, a file, not a variable: see [Platform](../03-modules/core-platform.md#apppagerequest)) |
| `LLAMA_API_KEY` | `LlamaServer` | `llama-server.exe` | The one-time key of the local language model server: "not on the command line, where other programs could read it" |
| `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`, `EARSHOT_DURATION_SECONDS`, `EARSHOT_TITLE`, `EARSHOT_AUDIO`, `EARSHOT_AUDIO_ME`, `EARSHOT_AUDIO_OTHERS` | `SessionHook.CreateStartInfo` | the user's `Output.OnSessionComplete` command | The finished meeting's details, "so paths never need quoting" |

Two decisions in `SessionHook` show why environment variables suit this job:

```csharp
info.Environment[SessionIdVariable] = session.Id;
info.Environment[SessionDirVariable] = session.Directory;
info.Environment[AppVariable] = session.App;
info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
// ...
info.Environment.Remove(TranscriptVariable);   // when there is no transcript
```

- A path like `C:\Users\Ana Silva\Documents\Earshot\Transcripts\2026-12-02\1400-ms-teams.md` (*illustrative*)
  contains spaces. Pasted into a command line it would need careful quoting, and a quote inside a meeting title
  could break the command or inject another one. As a variable it is just a value: the script reads
  `$env:EARSHOT_TRANSCRIPT` and gets it intact.
- `Remove(TranscriptVariable)` when there is no transcript: the child inherits the parent's environment, so if
  Earshot itself had been started with an `EARSHOT_TRANSCRIPT` variable, the script would otherwise receive a
  stale value. "Not set" must really mean not set.

> ⚠️ **Watch out.** Environment variables are **not secret** from the same user: any process of that user can
> read another's environment block with the right API. `LLAMA_API_KEY` is still much better than a command-line
> argument (which shows up in Task Manager's "Command line" column and in process listings), and the key is
> random and valid only for one run of a server that listens on `127.0.0.1` only. Real long-term secrets (API
> keys of AI providers) go to the [Credential Manager](credential-manager.md), never to a variable or a file.

> ⚠️ **Watch out.** A start-with-Windows entry in the registry **cannot** carry environment variables. A copy of
> Earshot started at logon from the Run key gets only the user's and machine's variables. See
> [Platform → StartupRegistration](../03-modules/core-platform.md#startupregistration).

### `%VAR%` in the configuration

| Setting | Expanded by |
|---|---|
| `Output.TranscriptsDir` | `OutputOptions.ExpandedTranscriptsDir` |
| `Output.AudioDir` | `OutputOptions.ExpandedAudioDir` |
| `Model.Directory` | `ModelCatalog.Directory` (then `Path.GetFullPath`) |
| `Model.Path` | `ModelCatalog.ResolvePath` |

`config.example.json` uses this: `"TranscriptsDir": "%USERPROFILE%\\Documents\\Earshot\\Transcripts"`. The test
`OutputFoldersTests.The_folders_expand_environment_variables` sets a made-up `EARSHOT_TEST_ROOT` and checks the
expansion, and that the setting itself keeps `%EARSHOT_TEST_ROOT%`.

### In the tests and the build

| Variable | Where | Purpose |
|---|---|---|
| `EARSHOT_HOME`, `EARSHOT_STARTUP_NAME`, `EARSHOT_LANG`, `NO_COLOR`, `COLUMNS` | `CliRunner` (test helper) | Each test runs the real `earshot.exe` in a private folder, with its own Run value name, English, no colors and wide lines; it also *removes* `EARSHOT_CONFIG` from the child |
| `EARSHOT_HOME` | `installer/build.ps1` | The installer smoke test installs, runs and uninstalls Earshot without touching the developer's real data |
| `EARSHOT_TEST_ROOT`, `EARSHOT_TEST_LLM_DIR`, `EARSHOT_TEST_DRIVE`, `EARSHOT_TEST_DUMP` | individual tests | Test-only switches (a made-up root, an optional real model folder, a second drive, a dump of fake HTTP traffic) |

## 🧪 Try it

See inheritance: a variable set in this terminal reaches a child process, but not another terminal.

```powershell
$env:EARSHOT_DEMO = 'hello from the parent'
powershell -NoProfile -Command 'Write-Output "child sees: $env:EARSHOT_DEMO"'
Remove-Item Env:EARSHOT_DEMO
```

See `%VAR%` expansion the way Earshot does it:

```powershell
[Environment]::ExpandEnvironmentVariables('%LOCALAPPDATA%\Earshot\recordings')
[Environment]::ExpandEnvironmentVariables('%NOPE%\stays')   # unknown variables are left as is
```

Run a copy of Earshot that cannot touch your real data (it gets its own config, logs, lock and stop signal;
`earshot status` only reads):

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-try"
earshot config path      # prints ...\Temp\earshot-try\config.json
earshot status
Remove-Item Env:EARSHOT_HOME
```

Watch a variable that applies only to the process: start PowerShell with verbose logging for one command only.

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-try"; $env:EARSHOT_LOG_LEVEL = 'Debug'
earshot status
Get-ChildItem "$env:TEMP\earshot-try\logs"
Remove-Item Env:EARSHOT_HOME, Env:EARSHOT_LOG_LEVEL
```

## Going deeper

- 📚 [Environment Variables (Win32, Microsoft Learn)](https://learn.microsoft.com/windows/win32/procthread/environment-variables)
  — how Windows builds and inherits environment blocks.
- 📚 [`Environment.GetEnvironmentVariable`](https://learn.microsoft.com/dotnet/api/system.environment.getenvironmentvariable),
  [`ExpandEnvironmentVariables`](https://learn.microsoft.com/dotnet/api/system.environment.expandenvironmentvariables)
  and [`ProcessStartInfo.Environment`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.environment).
- 📚 [about_Environment_Variables (PowerShell)](https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_environment_variables).
- 📚 [`setx`](https://learn.microsoft.com/windows-server/administration/windows-commands/setx) — persistent user
  and machine variables.
- 📚 [NO_COLOR](https://no-color.org/) — the convention `CliRunner` uses to turn off colored output.

## Self-check

1. You run `$env:EARSHOT_HOME = 'D:\dev'` in one terminal and `earshot run` in another. Which data folder does the
   second one use?
   <details><summary>Answer</summary>The default one (<code>%APPDATA%\Earshot</code> and
   <code>%LOCALAPPDATA%\Earshot</code>). A variable set in one terminal is only in that terminal's processes and
   their children.</details>
2. Why does Earshot pass the transcript path to `OnSessionComplete` as a variable instead of as an argument?
   <details><summary>Answer</summary>A value in a variable needs no quoting: spaces or quotes in a path or a
   meeting title cannot break the command or inject another one. The script reads it as a plain value.</details>
3. Why does `SessionHook` *remove* `EARSHOT_TRANSCRIPT` when there is no transcript?
   <details><summary>Answer</summary>A child inherits the parent's variables. If Earshot itself had that variable,
   the script would receive a stale or wrong path; removing it makes "not set" mean "no transcript".</details>
4. Why does `config.json` keep `%USERPROFILE%\...` instead of the expanded path, and when is it expanded?
   <details><summary>Answer</summary>So the file works for any user and machine. It is expanded only when a real
   folder is needed, by <code>ExpandedTranscriptsDir</code>, <code>ExpandedAudioDir</code> and
   <code>ModelCatalog</code>.</details>
5. How does the background recorder know it is the background recorder?
   <details><summary>Answer</summary>Whoever starts it (the CLI's <code>BackgroundMode</code>, the app's
   <code>EngineClient</code>, or <code>Program.cs</code> after an update) adds <code>EARSHOT_BACKGROUND=1</code>
   to the child's environment; <code>BackgroundMode.IsBackgroundProcess</code> checks it.</details>
6. Why is `LLAMA_API_KEY` passed as a variable and not on `llama-server.exe`'s command line?
   <details><summary>Answer</summary>Command lines are visible to other programs (Task Manager, process
   listings). The environment is less exposed, and the key is random, per run, for a server listening on
   127.0.0.1 only.</details>
7. Why does `EARSHOT_REPLAY` do nothing when `EARSHOT_HOME` is not set?
   <details><summary>Answer</summary><code>ReplayRecording.FromEnvironment</code> checks both. A replay replaces
   the real microphone source, recorder and window titles; requiring a test copy (its own data folder, lock and
   signals) means a leftover variable can never make the installed Earshot "record" an old meeting.</details>
