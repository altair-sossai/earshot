# Build and publish

[← Tests](../04-tests/01-tests.md) · [Home](../README.md) · Next: [CI and release →](02-ci-and-release.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> 📖 **From scratch:** [.NET publishing](../02-fundamentals/06-dotnet-publishing.md) explains *why* the build
> files are written as they are (self-contained, single file, trimming, ReadyToRun). This page is the
> hands-on part: the commands, what each one produces, and how to run Earshot from source without disturbing an
> installed copy.

| Piece | Role |
|---|---|
| [`Earshot.slnx`](../../../../Earshot.slnx) | The solution every command targets |
| [`Directory.Build.props`](../../../../Directory.Build.props), [`Directory.Packages.props`](../../../../Directory.Packages.props) | Shared build settings and package versions |
| [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj), [`src/Earshot.App/Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | The two executables |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Builds `earshot-setup.exe` from the two published files ([Installer](03-installer.md)) |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md), README "Building from source" | The official short version of this page |
| [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Where data lives, and how `EARSHOT_HOME` moves all of it |

---

## What you need

- **Windows 10 or 11, x64.** The code uses WASAPI, the registry, Windows Forms and WPF; the target framework is
  `net11.0-windows` and the runtime identifier `win-x64`.
- **The .NET 11 SDK.** Nothing else: no Visual Studio workload is required (WPF and Windows Forms come with the
  Windows SDK packs that the .NET SDK downloads on restore).
- For the installer only: **NSIS 3** (`makensis`). `build.ps1` installs it with Chocolatey if it cannot find it.
- Not needed: a GPU, the CUDA Toolkit (unless you build with `-p:EarshotCuda=true`), a microphone (for tests).

There is no `global.json`: the newest installed SDK that can build `net11.0-windows` is used.

---

## Build and test

```powershell
git clone https://github.com/altair-sossai/earshot.git
cd earshot
dotnet build            # Debug build of the solution (the folder has one .slnx)
dotnet test             # both test projects (see Tests)
```

`dotnet build` in the repository root finds `Earshot.slnx` and builds the five projects. Because
`Directory.Build.props` sets `RuntimeIdentifier=win-x64`, outputs go to RID folders:

```
src/Earshot.Cli/bin/Debug/net11.0-windows/win-x64/
├── earshot.exe                 ← apphost: a small native launcher
├── earshot.dll                 ← the program (IL)
├── earshot.runtimeconfig.json  ← which .NET runtime to use (framework-dependent)
├── Earshot.Core.dll, Spectre.Console.dll, NAudio.*.dll, Whisper.net.dll, ...
├── onnxruntime.dll, sherpa-onnx-c-api.dll   ← diarization natives (normal RID-specific runtime assets, flattened)
└── runtimes/
    ├── win-x64/whisper.dll, ggml-*.dll          ← Whisper CPU backend
    ├── vulkan/win-x64/...                       ← Whisper Vulkan backend
    └── win-x86/..., win-arm64/..., vulkan/linux-x64/...   ← other platforms: a build keeps them, publish drops them
```

This is a **framework-dependent** layout: it runs on the .NET 11 runtime that came with your SDK. It is what
`dotnet run` uses.

Warnings are errors (`TreatWarningsAsErrors`): a new nullable warning or analyzer warning fails the build. Fix it
instead of suppressing it.

---

## Running from source without touching your installed Earshot

If Earshot is installed and recording on the same machine, a development copy started naively would share its
configuration, its recordings folder, its lock (`Local\Earshot.Run`) and its `earshot stop`. Give the
development copy **its own home**:

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
dotnet run --project src/Earshot.Cli -- status
dotnet run --project src/Earshot.Cli -- run --foreground
```

`--` separates `dotnet run`'s own options from Earshot's arguments.

What `EARSHOT_HOME` changes (from [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)):

| Item | Without `EARSHOT_HOME` | With `EARSHOT_HOME=X` |
|---|---|---|
| Configuration (`ConfigDir`) | `%APPDATA%\Earshot\config.json` | `X\config.json` |
| Models, logs, recordings, status, voices (`LocalDir`) | `%LOCALAPPDATA%\Earshot\...` | `X\...` |
| Default transcripts folder | `Documents\Earshot\Transcripts` | `X\transcripts` |
| Kernel objects (lock, stop, pause, retry, skip events) | `Local\Earshot.Run`, ... | `Local\Earshot.Run.<8 bytes of SHA-256 of X>` |
| API key vault entries | `Earshot/<provider>` | `Earshot.<hash>/<provider>` |
| Start-with-Windows registry value | `Earshot` | `Earshot.<hash>` (commit `ffd3ac5`) |

```csharp
internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

The folder is normalized (full path, no trailing separator, upper case) before hashing, so `C:\dev\home` and
`c:\DEV\home\` give the same names: the same development copy always finds its own lock.

> ⚠️ **Watch out.** `EARSHOT_HOME` must be set in the **same terminal** before every `dotnet run`. A new
> terminal without it talks to the installed Earshot. `EARSHOT_CONFIG` (a specific `config.json`) does **not**
> separate locks; use `EARSHOT_HOME` for isolation.

> 🧪 **Try it.** With the variable set, run `dotnet run --project src/Earshot.Cli -- status`. The panel shows
> `Config (defaults, not saved yet)` and `Transcripts ...\earshot-dev\transcripts`: proof that it is not reading
> your real configuration.

A source build **cannot self-update**: [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs)
only updates a process whose file is `earshot.exe` *without* an `earshot.dll` next to it (a single-file build).
`UpdateServiceTests.Running_from_source_cannot_self_update` checks it.

To try the app from source, run it **after** building the CLI, so that it finds `earshot.exe`:

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
dotnet run --project src/Earshot.App
```

The app looks for `earshot.exe` next to its own file
([`Executables.FindCli`](../../../../src/Earshot.Core/Platform/Executables.cs)). In a source build the two live in
different `bin` folders, so point the app at the CLI with the variable made for this, `EARSHOT_CLI`
("Overrides where the app looks for earshot.exe (development builds, tests)"):

```powershell
dotnet build
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
$env:EARSHOT_CLI  = "$PWD\src\Earshot.Cli\bin\Debug\net11.0-windows\win-x64\earshot.exe"
dotnet run --project src/Earshot.App
```

Or publish both into one folder (below) and run from there.

---

## Publishing the two executables

```powershell
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish       # single earshot.exe
dotnet publish src/Earshot.App -c Release -r win-x64 --self-contained -o publish-app   # earshot-app.exe
```

| Option | Meaning |
|---|---|
| `-c Release` | Optimized build; the trimming and ReadyToRun groups apply to publish |
| `-r win-x64` | Runtime identifier (already the default from `Directory.Build.props`; stated for clarity) |
| `--self-contained` | Include the .NET runtime. Required: trimming and single-file compression need it, and the self-update only works on a single-file build |
| `-o publish` | Output folder |
| `-p:Version=1.2.3` | Optional: the version written into the files (releases pass the tag) |

What you get:

| File | Contents | Size |
|---|---|---|
| `publish/earshot.exe` | Self-contained, single file, compressed, only win-x64 natives, partially trimmed, ReadyToRun (except the AI SDKs) | "about 80 MB in all" (README); the project comment says ~79 MB |
| `publish-app/earshot-app.exe` | Self-contained, single file, compressed, WPF; not trimmed, not ReadyToRun | Not recorded in the repository |

The size history of `earshot.exe`, from the project comments and commit messages:

```mermaid
flowchart LR
    A["103.6 MB<br/>all platforms' natives"] -->|"drop foreign natives<br/>(eefaf67)"| B["83.7 MB"]
    B -->|"partial trimming<br/>(5170d16)"| C["~56 MB"]
    C -->|"+ AI provider SDKs<br/>(2d3a5f9)"| D["~61 MB"]
    D -->|"+ ReadyToRun<br/>(8bab678)"| E["~79 MB"]
```

The build switches (details in [.NET publishing](../02-fundamentals/06-dotnet-publishing.md#12-the-three-build-switches)):

```powershell
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotTrim=false        # untrimmed
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotReadyToRun=false  # no AOT code
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotCuda=true         # bundle CUDA
```

### Put them side by side

The app drives the command line: it finds `earshot.exe` **in its own folder**. For a working pair:

```powershell
Copy-Item publish-app/earshot-app.exe publish/
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
./publish/earshot-app.exe
```

> ⚠️ **Watch out.** A published `earshot.exe` **can** self-update (it is single-file). If you run it with
> `Updates.AutoInstall` on (the default) and a newer release exists, it may replace itself with the official
> release. For experiments, run it with `EARSHOT_HOME` and set
> `./publish/earshot.exe config set Updates.AutoCheck false` first.

### Checking what you built

```powershell
./publish/earshot.exe --version                       # the version (0.1.0 unless you passed -p:Version)
(Get-Item publish/earshot-app.exe).VersionInfo.ProductVersion
./publish/earshot.exe models list                     # the CI smoke test: starts, reads config, prints a table
Measure-Command { ./publish/earshot.exe --version }   # startup time (ReadyToRun on vs off)
```

These are the same checks [CI](02-ci-and-release.md) runs on every push.

---

## Building the installer

```powershell
./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version 0.1.0 -Out publish/earshot-setup.exe
```

| Parameter | Required | Meaning |
|---|---|---|
| `-Exe` | yes | The published `earshot.exe` |
| `-AppExe` | no | The published `earshot-app.exe`. Without it, the installer installs only the CLI and the shortcuts open it |
| `-Version` | yes | The version shown by the installer and written to *Installed apps* |
| `-Out` | yes | Where to write `earshot-setup.exe` |
| `-Test` | no | After building, install silently into a temp folder, check it, uninstall. **Touches your user's PATH, Start menu and uninstall registry** (and restores them). CI always does it |

The script prints `Built <path> (<n> MB)`. Line-by-line explanation in [Installer](03-installer.md).

> ⚠️ **Watch out.** Do not use `-Test` on a machine where Earshot is installed with the installer: the script
> detects the `HKCU\...\Uninstall\Earshot` key and skips the test with a warning, but the safest is to test the
> installer on a clean user or a VM.

---

## What if...?

| Situation | Cause / fix |
|---|---|
| `error NETSDK...` about self-contained or single file | You forgot `--self-contained` |
| The published exe crashes but `dotnet run` works | Trimming or single-file. Try `-p:EarshotTrim=false`; if that works, root the missing assembly. Check the log in `%LOCALAPPDATA%\Earshot\logs` (or `EARSHOT_HOME\logs`) |
| `earshot --version` prints `0.1.0` | Expected for local builds; releases pass `-p:Version` |
| A development run stopped your installed Earshot | `EARSHOT_HOME` was not set in that terminal; `earshot stop` then targeted the real recorder |
| `dotnet build` fails on a warning | `TreatWarningsAsErrors`; fix the warning |
| The app says it cannot find the recorder | `earshot.exe` is not in the same folder as `earshot-app.exe`, and `EARSHOT_CLI` is not set |
| `build.ps1` cannot find `makensis` | It tries `PATH`, then `Program Files (x86)\NSIS` and `Program Files\NSIS`, then installs NSIS with `choco` (needs Chocolatey) |

---

## Self-check

1. Why is `--self-contained` required for Earshot's publish commands?
   <details><summary>Answer</summary>Users do not have .NET 11; trimming and single-file compression require a self-contained publish; and the self-update only works on the single-file build.</details>
2. Which three things does `EARSHOT_HOME` separate besides folders?
   <details><summary>Answer</summary>Kernel object names (lock and control events), the Credential Manager prefix for API keys, and the start-with-Windows registry value name.</details>
3. Why can a build run with `dotnet run` never replace itself with a release?
   <details><summary>Answer</summary><code>UpdateService</code> only self-updates when the process file is <code>earshot.exe</code> and there is no <code>earshot.dll</code> next to it; a source build has <code>earshot.dll</code>.</details>
4. How does the app find the recorder, and what does that mean for testing a published pair?
   <details><summary>Answer</summary>It looks for <code>earshot.exe</code> next to its own file, unless <code>EARSHOT_CLI</code> names one; put both executables in the same folder (or set the variable in development).</details>
5. Where did the size of `earshot.exe` go from 103.6 MB to about 79 MB?
   <details><summary>Answer</summary>Dropping foreign natives (to 83.7 MB), partial trimming (~56 MB), then adding the AI SDKs (~61 MB) and ReadyToRun code (~79 MB).</details>

📚 Going deeper:
[`dotnet publish`](https://learn.microsoft.com/dotnet/core/tools/dotnet-publish) ·
[`dotnet run`](https://learn.microsoft.com/dotnet/core/tools/dotnet-run) ·
[NSIS](https://nsis.sourceforge.io/Docs/)
