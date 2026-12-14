# Installer

[← CI and release](02-ci-and-release.md) · [Home](../README.md) · Next: [Support and troubleshooting →](04-support-and-troubleshooting.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> 📖 **From scratch:** [Per-user installers](../08-concepts/per-user-installers.md),
> [Windows registry](../08-concepts/windows-registry.md) and [Environment variables](../08-concepts/environment-variables.md).

Folder: [`installer/`](../../../../installer)

```
installer/
├── earshot.nsi   ← the NSIS script: what earshot-setup.exe and uninstall.exe do (301 lines)
├── build.ps1     ← finds/installs NSIS, compiles earshot.nsi, and on CI installs + checks + uninstalls the result
└── path.ps1      ← adds or removes the install folder in the user's PATH without disturbing anything else
```

| Outside the folder | Role |
|---|---|
| `.github/workflows/ci.yml`, `release.yml` | Run `build.ps1` after publishing ([CI and release](02-ci-and-release.md)) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Replaces `earshot.exe` (and `earshot-app.exe`) **inside the installed folder** later; the installer only puts the first copy there ([Updates](../03-modules/core-updates.md)) |
| [`StopCommand`](../../../../src/Earshot.Cli/Commands/StopCommand.cs) | `earshot stop`, used by the installer to close a running Earshot |
| [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) | Writes the start-with-Windows value the uninstaller removes |
| [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | The data folders the uninstaller may delete |
| [`src/Earshot.Cli/favicon.ico`](../../../../src/Earshot.Cli/favicon.ico) | The installer's icon |
| README "Get started", "Installing in detail", "Building from source" | The user's side of the same story |

---

## What it is for

Earshot is two self-contained executables ([Build and publish](01-build-and-publish.md)). A user could just
download `earshot-win-x64.exe` and run it, and the README still offers that. But most people expect a setup
program that:

- puts the program in a sensible folder **without asking for an administrator password**;
- adds **Start menu and desktop shortcuts**, an entry in *Settings → Apps → Installed apps*, and makes
  `earshot` work in any new terminal (PATH) and in Win+R;
- **updates** a running Earshot without losing the meeting being recorded;
- **uninstalls** cleanly, keeping the user's data unless asked, and never deleting transcripts.

The installer was added in commit `c718388` (2026-12-04). Its key choice is the folder:
`%LOCALAPPDATA%\Programs\Earshot`, "the folder existing users already have and that 'earshot update' keeps
updating". Because the folder belongs to the user, both the installer and the self-updater can write there
without elevation (see [Per-user installers](../08-concepts/per-user-installers.md)).

> 💡 **Analogy.** The installer is the moving company: it brings the furniture in once, labels the rooms
> (shortcuts, PATH) and registers the address (Installed apps). After that, `earshot update` is the person who
> swaps a chair for a new one without calling the movers again. The analogy stops working at uninstall: the
> movers also come back to take everything out, and they leave your diaries (transcripts) behind on purpose.

```mermaid
flowchart LR
    subgraph Build["build time (CI)"]
        PUB["publish/earshot.exe<br/>publish-app/earshot-app.exe"] --> BPS["build.ps1"]
        BPS -->|"makensis -DVERSION -DEXE -DAPPEXE -DOUTFILE"| NSI["earshot.nsi + path.ps1"]
        NSI --> SETUP["earshot-setup.exe"]
        SETUP -->|"CI only"| TEST["silent install → checks → silent uninstall → checks"]
    end
    subgraph User["user's machine"]
        SETUP2["earshot-setup.exe"] --> DIR["%LOCALAPPDATA%\Programs\Earshot<br/>earshot.exe, earshot-app.exe, uninstall.exe"]
        SETUP2 --> REG["HKCU: Uninstall\Earshot, App Paths\earshot.exe, Environment\Path"]
        SETUP2 --> LNK["Start menu + desktop shortcuts"]
        DIR -.->|"later: earshot update"| DIR
    end
```

---

## NSIS in five minutes

[NSIS](https://nsis.sourceforge.io) (Nullsoft Scriptable Install System) is a free tool that compiles a script
(`.nsi`) into a small Windows setup program. The compiler is `makensis.exe`. What you need to read
`earshot.nsi`:

| NSIS idea | Meaning | Example in `earshot.nsi` |
|---|---|---|
| `!define`, `!ifdef`, `!ifndef`, `!include`, `!insertmacro` | **Compile-time** commands (they start with `!`), like C's preprocessor. They decide what goes *into* the setup; they do not run on the user's machine | `!ifdef APPEXE` includes the app only when the build passes it |
| `${NAME}` | A compile-time constant, replaced while compiling | `${VERSION}` |
| `$INSTDIR`, `$LOCALAPPDATA`, `$SMPROGRAMS`, `$DESKTOP`, `$APPDATA`, `$SYSDIR`, `$PLUGINSDIR` | **Run-time** variables, evaluated on the user's machine | `$INSTDIR\earshot.exe` |
| `$0`...`$9`, `Var X` | Run-time registers / declared variables (all strings) | `Var WasRunning` |
| `Section` | A block of install steps. A name starting with `-` is hidden (not a user choice); `un.` makes it part of the **uninstaller**; `/o` means "unticked by default" | `Section "-Install"`, `Section /o "un.$(DataSection)" SecData` |
| `Function` | A callable routine; `un.onInit` is a callback the uninstaller runs at start | `Function Launch` |
| `!macro` | A block of code pasted in at compile time (with parameters) | `!macro StopEarshot UN` |
| `File` | Embeds a file in the setup at compile time and extracts it at run time | `File "/oname=earshot.exe" "${EXE}"` |
| Plugins (`nsExec::...`) | DLLs called from the script; `nsExec` runs a program without a console window | `nsExec::ExecToStack` |
| The stack (`Push`/`Pop`) | Plugins return values on a stack | `Pop $1` |
| `LogicLib` (`${If}`...`${EndIf}`) | Readable conditions instead of jumps | `${If} ${Silent}` |
| `LangString` / `$(Name)` | A string per language; the setup picks one at run time | `$(WelcomeText)` |
| MUI2 | "Modern User Interface 2": standard wizard pages | `MUI_PAGE_WELCOME` |

📚 [NSIS documentation](https://nsis.sourceforge.io/Docs/) ·
[Modern UI 2](https://nsis.sourceforge.io/Docs/Modern%20UI%202/Readme.html) ·
[LogicLib](https://nsis.sourceforge.io/LogicLib)

---

## `earshot.nsi`, line by line

### Header and global settings (lines 1–16)

```nsis
; Build:  makensis /INPUTCHARSET UTF8 /DVERSION=1.2.3 /DEXE=path\to\earshot.exe [/DAPPEXE=path\to\earshot-app.exe] /DOUTFILE=path\to\earshot-setup.exe installer\earshot.nsi
; ...
; Silent:  earshot-setup.exe /S [/D=C:\other\folder]     (the folder must be the last argument)
;          uninstall.exe /S                              (keeps settings, models and recordings)
;          uninstall.exe /S /DELETEDATA                  (deletes them too; transcripts are always kept)

Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID lzma
```

- The header documents the build command and the **silent switches**. `/S` (silent) and `/D=` (install folder)
  are built into every NSIS setup; `/D=` must be last because it may contain spaces and is not quoted.
  `/DELETEDATA` is Earshot's own (see `un.onInit` below).
- `Unicode true`: a Unicode setup, so Portuguese and Spanish accents and any folder name work. The script itself must also be
  read as UTF-8: that is `/INPUTCHARSET UTF8` in the build command.
- `ManifestDPIAware true`: the setup tells Windows it handles high DPI, so its text is not blurry.
- **`RequestExecutionLevel user`**: the setup's manifest asks for **no** elevation. Windows never shows the UAC
  (administrator) prompt. This is what makes it a per-user installer; it also means the script *cannot* write to
  `Program Files` or `HKLM`, and it does not try.
- `SetCompressor /SOLID lzma`: compress all embedded files as one LZMA stream (best ratio; files are similar
  .NET bundles).

### Compile-time defines (lines 18–45)

```nsis
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!ifndef EXE
  !define EXE "..\publish\earshot.exe"
!endif
!ifndef OUTFILE
  !define OUTFILE "earshot-setup.exe"
!endif
; What the shortcuts open: the app when it is part of the installer, else the command line.
!ifdef APPEXE
  !define SHORTCUT_EXE "earshot-app.exe"
!else
  !define SHORTCUT_EXE "earshot.exe"
!endif

!define APP "Earshot"
!define REPO "https://github.com/altair-sossai/earshot"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot"
; Lets Win+R and the Start menu search run "earshot" (the PATH entry below covers terminals).
!define APP_PATHS_KEY "Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe"
; Overridable so a test build never touches the real start-with-Windows entry or PATH.
!ifndef RUN_KEY
  !define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!endif
!ifndef ENV_KEY
  !define ENV_KEY "Environment"
!endif
```

- `/DNAME=value` on the `makensis` command line defines a constant **before** the script runs; `!ifndef` gives
  defaults for a hand build.
- `SHORTCUT_EXE`: since commit `7de571b` ("Ship the app") the shortcuts open the WPF app when the build includes
  it, and the command line otherwise. Every real build includes it.
- The four registry paths are all under `HKCU` (used with `WriteRegStr HKCU ...` later):

| Key under `HKCU\` | Purpose |
|---|---|
| `Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot` | The entry in *Installed apps* |
| `...\App Paths\earshot.exe` | Lets Win+R and Start search run `earshot` |
| `...\Run` | Start with Windows (written by Earshot itself, removed by the uninstaller) |
| `Environment` | The user's environment variables, including `Path` |

- `RUN_KEY` and `ENV_KEY` can be overridden "so a test build never touches the real start-with-Windows entry or
  PATH". Note that `build.ps1` does **not** pass them: its test does touch the real user PATH (and restores it).
  Only someone compiling by hand with `/DENV_KEY=...` uses this.

### Includes, names and version resource (lines 47–70)

```nsis
!include "MUI2.nsh"
!include "WinMessages.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "StrFunc.nsh"
!include "Sections.nsh"
${StrStr}
${UnStrStr}

Name "${APP}"
Caption "${APP} ${VERSION}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\Earshot"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
BrandingText "${APP} ${VERSION}"
```

| Include | Gives |
|---|---|
| `MUI2.nsh` | The wizard pages |
| `WinMessages.nsh` | `WM_SETTINGCHANGE`, `HWND_BROADCAST` constants |
| `LogicLib.nsh` | `${If}`, `${AndIf}`, `${IfNot}` |
| `FileFunc.nsh` | `${GetSize}`, `${GetParameters}`, `${GetOptions}` |
| `StrFunc.nsh` | `${StrStr}` (find a substring). StrFunc functions must be **declared** once before use: `${StrStr}` for the installer, `${UnStrStr}` for the uninstaller (NSIS keeps installer and uninstaller functions separate) |
| `Sections.nsh` | `SelectSection` (tick a section from code) |

- `InstallDir`: the default folder. `$LOCALAPPDATA` is `C:\Users\<you>\AppData\Local`.
- `InstallDirRegKey`: if Earshot was installed before, read its folder from the uninstall entry, so a re-install
  over a custom `/D=` folder goes to the same place.
- `Caption`/`BrandingText` put the version in the title bar (commit `7671a95`).

```nsis
!searchparse /noerrors "${VERSION}-" "" NUMVERSION "-" ; "1.2.3-rc.1" -> "1.2.3" (file versions are numeric)
VIProductVersion "${NUMVERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "${APP}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileDescription" "${APP} setup"
VIAddVersionKey /LANG=0 "CompanyName" "Earshot contributors"
VIAddVersionKey /LANG=0 "LegalCopyright" "MIT No Attribution (MIT-0)"
```

The **version resource** is what Explorer shows in *Properties → Details*. Its binary part
(`VIProductVersion`) must be four numbers (`a.b.c.d`). `!searchparse` cuts `${VERSION}` at the first `-`; a
`-` is appended first so a plain `0.1.36` (with no `-`) still matches. So `0.1.36` → `0.1.36.0`, and
`0.2.0-rc.1` → `0.2.0.0`. The text fields keep the full version. `ProductName` = `Earshot` is what SignPath's
`product-name` restriction checks when the installer is signed ([CI and release](02-ci-and-release.md)).

### Pages and languages (lines 72–127)

```nsis
; No folder page: %LOCALAPPDATA%\Programs\Earshot suits everyone (and /D= still picks another folder).
!define MUI_WELCOMEPAGE_TEXT "$(WelcomeText)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TEXT "$(FinishText)"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "$(LaunchText)"
!define MUI_FINISHPAGE_RUN_FUNCTION Launch
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(ManualText)"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION OpenManual
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "PortugueseBR"
!insertmacro MUI_LANGUAGE "Spanish"
```

- **Install:** Welcome → progress (InstFiles) → Finish. No license page, no folder page, no components (commit
  `7671a95`: "no folder or license page (Next, Next, Finish; /D= still picks another folder)").
- The Finish page has two check boxes: **Open Earshot** (`MUI_FINISHPAGE_RUN`, ticked by default, calls
  `Launch`) and **Read the user guide** (`SHOWREADME`, unticked, calls `OpenManual`). `MUI_*` defines placed
  before a page macro configure that page.
- **Uninstall:** Confirm → **Components** (the one optional box, "Also delete settings, models, voices and
  recordings") → progress → Finish.
- Three languages: English, Brazilian Portuguese and Spanish. Each `LangString` line gives one text per language;
  `$(WelcomeText)` picks the right one at run time. The welcome text promises that "a meeting being recorded is kept and
  transcribed afterwards"; the finish text says that "three quick steps prepare it and the speech recognition is
  downloaded (about 1 GB, only once)". It is short on purpose: the page cuts what does not fit above its two boxes. The
  manual link points to the manual in that language.

### The `StopEarshot` macro (lines 129–143)

```nsis
Var WasRunning

; Stops the Earshot of this installation (it finishes the current recording first). $0 = 1 when it was running.
!macro StopEarshot UN
  StrCpy $0 0
  ${If} ${FileExists} "$INSTDIR\earshot.exe"
    nsExec::ExecToStack '"$INSTDIR\earshot.exe" stop'
    Pop $1
    Pop $2
    ${${UN}StrStr} $3 $2 "stopped"
    ${If} $3 != ""
      StrCpy $0 1
    ${EndIf}
  ${EndIf}
!macroend
```

Line by line:

1. `$0 = 0` (assume "was not running").
2. Only if an Earshot is already installed in this folder.
3. Run **`earshot.exe stop`** of the *installed* copy, hidden. `ExecToStack` pushes the exit code, then the
   captured output. `Pop $1` = exit code, `Pop $2` = output text.
4. `${${UN}StrStr}`: the macro parameter `UN` is `""` for the installer and `"Un"` for the uninstaller, so this
   expands to `${StrStr}` or `${UnStrStr}`. It searches the output for `stopped`.
5. If found, `$0 = 1`.

Why ask Earshot to stop instead of killing it? `earshot stop`
([StopCommand](../../../../src/Earshot.Cli/Commands/StopCommand.cs)) signals the background recorder, which
**finishes the current recording** (it is transcribed at the next start) and exits:

```csharp
if (!EngineControl.IsRunningElsewhere() || !EngineControl.RequestStop())
{
    Ui.Info("Earshot is not running.");
    return 0;
}

var deadline = DateTime.UtcNow.AddSeconds(15);
while (EngineControl.IsRunningElsewhere() && DateTime.UtcNow < deadline)
{
    Thread.Sleep(250);
}

if (EngineControl.IsRunningElsewhere())
{
    Ui.Warning("Earshot is still finishing; it will stop in a moment.");
    return 1;
}

Ui.Success("Earshot stopped.");
return 0;
```

So the macro returns `1` only for "Earshot stopped.". "Earshot is not running." and "still finishing" give `0`.
The check depends on the English text of the CLI (the CLI's messages are not translated, so this holds today).

### The `UserPath` macro (lines 145–153)

```nsis
; Adds or removes the install folder in the user's PATH, so "earshot ..." works in any new terminal. Done by
; path.ps1: NSIS strings are cut at 1024 characters, which would truncate a long PATH.
!macro UserPath ACTION
  InitPluginsDir
  File "/oname=$PLUGINSDIR\path.ps1" "path.ps1"
  nsExec::Exec '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\path.ps1" ${ACTION} "$INSTDIR" "${ENV_KEY}"'
  Pop $0
  SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
!macroend
```

- **Why PowerShell and not NSIS?** The default NSIS build limits strings to 1024 characters. A user PATH is
  often longer; reading it into an NSIS variable and writing it back would **cut it**, destroying other
  programs' entries (commit `3000d3a`).
- `InitPluginsDir` creates `$PLUGINSDIR`, a temporary folder NSIS deletes on exit; `File` extracts the
  embedded `path.ps1` there.
- `powershell.exe` by full path (`$SYSDIR\WindowsPowerShell\v1.0\`): Windows PowerShell 5.1, present on every
  Windows 10/11. `-NoProfile` (do not run the user's profile scripts), `-NonInteractive`, `-ExecutionPolicy
  Bypass` (run this one script even if the policy forbids scripts; it applies to this process only).
- `Pop $0` discards the exit code: a PATH failure does not fail the installation.
- **`WM_SETTINGCHANGE` with `"Environment"`** is broadcast to all top-level windows. Explorer listens to it and
  reloads the environment, so terminals opened **afterwards** from Explorer or the Start menu see the new PATH.
  `/TIMEOUT=5000`: do not wait more than 5 s for a hung window. Terminals already open keep their old PATH.

### Section `-Install` (lines 155–205)

```nsis
Section "-Install"
  SetOutPath "$INSTDIR"
  !insertmacro StopEarshot ""
  StrCpy $WasRunning $0

  ; A Windows executable can be renamed while it runs: if Earshot is still finishing, it takes the new
  ; version at its next start (and deletes the old one, as after "earshot update").
  Delete "$INSTDIR\earshot.exe.old"
  Rename "$INSTDIR\earshot.exe" "$INSTDIR\earshot.exe.old"
  File "/oname=earshot.exe" "${EXE}"
!ifdef APPEXE
  ; An open app window keeps running the old version and reopens itself as the new one.
  Delete "$INSTDIR\earshot-app.exe.old"
  Rename "$INSTDIR\earshot-app.exe" "$INSTDIR\earshot-app.exe.old"
  File "/oname=earshot-app.exe" "${APPEXE}"
!endif
  WriteUninstaller "$INSTDIR\uninstall.exe"
  !insertmacro UserPath add
```

1. `SetOutPath` creates `$INSTDIR` (if needed) and makes it the target of `File`.
2. Stop the installed Earshot and remember whether it was running.
3. **The rename trick.** Windows does not let you overwrite or delete a running `.exe`, but it **does** let you
   rename it. So: delete a leftover `.old`, rename the current exe to `.old`, write the new one. If Earshot was
   still finishing (or the app window is open), the old process keeps running from `.old`; the new version runs
   at the next start, and Earshot deletes `.old` files at startup like after `earshot update` (commit
   `884aa44` added that cleanup). It is the same trick `UpdateService.Swap` uses.
4. `WriteUninstaller` generates `uninstall.exe` (the `un.` sections of this same script).
5. Add the folder to PATH.

```nsis
  CreateDirectory "$SMPROGRAMS\${APP}"
  ; Their names are in the language of the installer, which an update can bring in another one.
  Delete "$SMPROGRAMS\${APP}\*.lnk"
  Delete "$SMPROGRAMS\${APP}\*.url"
  CreateShortcut "$SMPROGRAMS\${APP}\${APP}.lnk" "$INSTDIR\${SHORTCUT_EXE}" "" "$INSTDIR\${SHORTCUT_EXE}" 0
  WriteINIStr "$SMPROGRAMS\${APP}\$(ManualName).url" "InternetShortcut" "URL" "$(ManualUrl)"
  CreateShortcut "$SMPROGRAMS\${APP}\$(UninstallName).lnk" "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${SHORTCUT_EXE}" "" "$INSTDIR\${SHORTCUT_EXE}" 0

  WriteRegStr HKCU "${APP_PATHS_KEY}" "" "$INSTDIR\earshot.exe"
  WriteRegStr HKCU "${APP_PATHS_KEY}" "Path" "$INSTDIR"
```

- `$SMPROGRAMS` is the **user's** Start menu programs folder (`%APPDATA%\Microsoft\Windows\Start Menu\Programs`)
  because the setup is not elevated. Three entries: *Earshot* (the app), the user guide, and *Uninstall
  Earshot*. `CreateShortcut <lnk> <target> <args> <icon file> <icon index>`.
  The old entries are deleted first: their names are in the installer's language, so an update in another one would
  leave both.
- The user guide is an **Internet shortcut**: a `.url` file is an INI file with an `[InternetShortcut]` section
  and a `URL=` key, which `WriteINIStr` writes directly.
- A desktop shortcut to the app.
- **App Paths:** the default value is the full exe path, `Path` is the folder. Win+R `earshot` and the Start
  search find it this way, even without PATH. It points to `earshot.exe` (the CLI): Win+R starts the first-run
  setup or the dashboard.

```nsis
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Earshot contributors"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\earshot.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "${REPO}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" "$0"
```

The **uninstall entry** is a registry key whose values *Installed apps* reads:

| Value | Shown as / used for |
|---|---|
| `DisplayName`, `DisplayVersion`, `Publisher`, `DisplayIcon` | The row in the list |
| `InstallLocation` | Where it is (also read back by `InstallDirRegKey`) |
| `URLInfoAbout` | "Support link" |
| `UninstallString` | What *Uninstall* runs. Quoted, because the path may contain spaces |
| `QuietUninstallString` | What tools run for a silent uninstall |
| `NoModify`, `NoRepair` = 1 | Hide the "Modify"/"Repair" buttons (there is nothing to modify) |
| `EstimatedSize` | Size in **KB** as a DWORD. `${GetSize}` with `/S=0K` returns the folder size in KB in `$0`; `IntFmt` turns it into a hex string that `WriteRegDWORD` accepts |

The installer's `build.ps1` test later reads `DisplayVersion` back to check it.

```nsis
  ; A silent update puts back the Earshot it closed (the finish page offers it otherwise).
  ${If} ${Silent}
  ${AndIf} $WasRunning == 1
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${EndIf}
SectionEnd
```

In a **silent** install (no Finish page) that closed a running Earshot, start it again in the background (tray
icon). In an interactive install, the Finish page's "Open Earshot" box does it.

### `Launch` and `OpenManual` (lines 207–227)

```nsis
Function Launch
!ifdef APPEXE
  Exec '"$INSTDIR\earshot-app.exe"'
  Return
!endif
  ReadEnvStr $0 "EARSHOT_HOME"
  ${If} $0 == ""
    StrCpy $0 "$APPDATA\Earshot"
  ${EndIf}
  ${If} ${FileExists} "$0\config.json"
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${Else}
    Exec '"$INSTDIR\earshot.exe"'
  ${EndIf}
FunctionEnd

Function OpenManual
  ExecShell "open" "$(ManualUrl)"
FunctionEnd
```

- With the app (every real build): open the app; it runs its own first-run welcome or shows its window.
- Without the app: find where the config would be (`EARSHOT_HOME` or `%APPDATA%\Earshot`, the same rule as
  [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)). Configured before →
  `run --background`; never configured → plain `earshot.exe`, which starts the first-run setup in a console.
- `!ifdef APPEXE ... Return !endif`: when the app is included, the code after `Return` is still compiled but
  never reached.
- `ExecShell "open" <url>` opens the default browser.

### Section `-un.Program` (lines 229–266)

```nsis
Section "-un.Program"
  !insertmacro StopEarshot "Un"
  ; While the folder still exists, so a short (8.3) or long spelling of it is recognized.
  !insertmacro UserPath remove

  ; Start with Windows: only the entry of this installation.
  ReadRegStr $0 HKCU "${RUN_KEY}" "${APP}"
  ${UnStrStr} $1 $0 "$INSTDIR\earshot.exe"
  ${If} $1 != ""
    DeleteRegValue HKCU "${RUN_KEY}" "${APP}"
  ${EndIf}
```

1. Stop Earshot (uninstaller version of the macro).
2. Remove the PATH entry **first**, while the folder still exists: `path.ps1` converts paths to their long form
   with `GetLongPathName`, which only works for existing paths (commit `50b685d`: CI's uninstall test failed
   because the runner's temp path was written `C:\Users\RUNNER~1\...`).
3. **Start with Windows:** read the `Earshot` value of the Run key and delete it **only if it contains this
   installation's exe path**. A portable copy elsewhere that registered itself under the same name is left alone.
   ([`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) writes
   `"<exe>" run --background` under the value `Earshot`, or `Earshot.<hash>` for a copy with its own
   `EARSHOT_HOME`.)

```nsis
  ; The app window of this installation, if open (closing it never stops a recording).
  nsExec::Exec `"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "Get-Process earshot-app -ErrorAction SilentlyContinue | Where-Object { $$_.Path -like '$INSTDIR\earshot-app.exe*' } | Stop-Process -Force"`
  Pop $0
```

Close the app window of **this** installation: list `earshot-app` processes, keep those whose exe path starts
with this folder, and kill them. `$$_` is NSIS's escape for a literal `$_` (PowerShell's "current item").
Back-quotes delimit the NSIS string because it contains both `"` and `'`. Killing the window is safe: the
recorder is a separate process (`earshot.exe`), already stopped above.

```nsis
  ; Claude and Codex no longer look for the meetings here (only the entries that point to this installation).
  nsExec::Exec '"$INSTDIR\earshot.exe" connect all --remove'
  Pop $0
  ; Nor do the agents keep Earshot's skill (one the user changed stays).
  nsExec::Exec '"$INSTDIR\earshot.exe" skill remove'
  Pop $0
```

Undo [`earshot connect`](../03-modules/agent-skill.md#connecting-claude-and-codex-earshot-connect), while `earshot.exe`
still exists: Earshot's entry leaves the settings of Claude and Codex, and everything else in them stays. Then
[`earshot skill remove`](../03-modules/agent-skill.md#removing-the-skill-earshot-skill-remove) takes the `analyze-meeting`
skill out of their folders, unless the user changed it. Both results are ignored: a failure here does not stop the
uninstall.

```nsis
  Delete "$INSTDIR\earshot.exe"
  Delete "$INSTDIR\earshot.exe.old*"
  Delete "$INSTDIR\earshot-app.exe"
  Delete "$INSTDIR\earshot-app.exe.old*"
  Delete "$INSTDIR\earshot-app.exe.new"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"

  Delete "$SMPROGRAMS\${APP}\*.lnk"
  Delete "$SMPROGRAMS\${APP}\*.url"
  RMDir "$SMPROGRAMS\${APP}"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegKey HKCU "${APP_PATHS_KEY}"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
```

- Delete every file Earshot may have left: the exes, `.old`, `.old2`... (the updater's `Swap` uses `.oldN` when
  `.old` is locked; commit `46248a5`), the app's half-downloaded `.new`, and the uninstaller.
- `RMDir` **without** `/r`: remove the folder only if it is now empty. If a user put their own files there,
  they stay. (Deleting a folder recursively from an uninstaller is a classic way to wipe a user's data when the
  install folder was badly chosen.)
- Shortcuts, App Paths and the uninstall entry go last.

### Section `SecData`: optional data deletion (lines 268–287)

```nsis
; Unticked by default (and in a silent uninstall). Transcripts are never deleted: they may be anywhere.
Section /o "un.$(DataSection)" SecData
  ReadEnvStr $0 "EARSHOT_HOME"
  ${If} $0 != ""
    RMDir /r "$0\models"
    RMDir /r "$0\recordings"
    RMDir /r "$0\logs"
    RMDir /r "$0\updates"
    Delete "$0\*.json"
  ${Else}
    RMDir /r "$LOCALAPPDATA\Earshot\models"
    RMDir /r "$LOCALAPPDATA\Earshot\recordings"
    RMDir /r "$LOCALAPPDATA\Earshot\logs"
    RMDir /r "$LOCALAPPDATA\Earshot\updates"
    Delete "$LOCALAPPDATA\Earshot\*.json"
    RMDir "$LOCALAPPDATA\Earshot"
    Delete "$APPDATA\Earshot\*.json"
    RMDir "$APPDATA\Earshot"
  ${EndIf}
SectionEnd
```

- `/o` = unticked by default. Its label is the `DataSection` string ("Also delete settings, models, voices and
  recordings"); `SecData` is the section's id, used below.
- It mirrors Earshot's folder layout ([Configuration](../03-modules/core-configuration.md)):
  - with `EARSHOT_HOME` set, everything lives under that one folder;
  - otherwise **local** data (`models`, `recordings`, `logs`, `updates`, and JSON files such as `status.json`,
    `voices.json`, `app.json`) is in `%LOCALAPPDATA%\Earshot`, and **roaming** settings (`config.json`) in
    `%APPDATA%\Earshot`.
- `RMDir /r` only on Earshot's own named subfolders; `*.json` only at the top level; the parent folders only
  if empty.
- **Transcripts are never deleted** ("they may be anywhere": the user chose the folder; by default
  `Documents\Earshot\Transcripts`). Models or recordings moved to a custom folder by settings are not deleted
  either (README: "logs and recordings kept in the default place").

### `un.onInit` and the description (lines 289–301)

```nsis
Function un.onInit
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/DELETEDATA" $1
  ${IfNot} ${Errors}
    !insertmacro SelectSection ${SecData}
  ${EndIf}
FunctionEnd
```

When the uninstaller starts, read its command line; if `/DELETEDATA` is present (`GetOptions` sets the error
flag when it is not), tick `SecData`. This is how a **silent** uninstall can also delete data, since it has no
Components page. The last three lines attach the `DataDescription` text to the box (shown when hovering it).

```mermaid
sequenceDiagram
    participant U as uninstall.exe
    participant E as earshot.exe (installed)
    participant P as path.ps1
    participant R as HKCU registry
    U->>U: un.onInit: /DELETEDATA? tick SecData
    U->>E: earshot stop (finish recording)
    U->>P: remove "$INSTDIR" from Environment\Path
    U->>R: delete Run\Earshot only if it points here
    U->>U: kill earshot-app.exe from this folder
    U->>U: delete exes, .old*, .new, uninstall.exe, RMDir (if empty)
    U->>R: delete App Paths and Uninstall keys
    opt SecData ticked
        U->>U: delete models, recordings, logs, updates, *.json (never transcripts)
    end
```

---

## `path.ps1`, line by line

```powershell
param(
    [Parameter(Mandatory)] [ValidateSet('add', 'remove')] [string] $Action,
    [Parameter(Mandatory)] [string] $Dir,
    [string] $Key = 'Environment'
)

$ErrorActionPreference = 'Stop'
```

Three arguments: what to do, which folder, and the key under `HKCU` (normally `Environment`; the NSIS `ENV_KEY`
define is passed through). `Stop` makes any error fail the script.

```powershell
Add-Type -Namespace Earshot -Name Native -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
public static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);
'@
```

`Add-Type` compiles a tiny C# class on the fly, with a [P/Invoke](../08-concepts/p-invoke.md) declaration of the
Win32 `GetLongPathName`, which turns `C:\Users\RUNNER~1` (an 8.3 "short name") into `C:\Users\runneradmin`.

```powershell
# The same folder can be written several ways (C:\Users\RUNNER~1\..., %LOCALAPPDATA%\..., a trailing \):
# compare the full, long, expanded form.
function Get-Canonical([string] $path) {
    $expanded = [Environment]::ExpandEnvironmentVariables($path).Trim().TrimEnd('\')
    if ($expanded -eq '') { return '' }
    try { $expanded = [IO.Path]::GetFullPath($expanded) } catch { return $expanded }
    $long = New-Object System.Text.StringBuilder 32768
    if ([Earshot.Native]::GetLongPathName($expanded, $long, 32768) -gt 0) { $expanded = $long.ToString() }
    return $expanded.TrimEnd('\')
}
```

**Canonical form**, used only to *compare*: expand `%VARIABLES%`, trim spaces and a trailing `\`, make it
absolute (`GetFullPath`; invalid text is compared as is), convert short names to long ones (32768 is the
maximum Windows path length), trim `\` again. Two spellings of the same folder give the same text.

```powershell
$target = Get-Canonical $Dir
$env = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key, $true)
try {
    $current = [string]$env.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $kind = if ($env.GetValueNames() -contains 'Path') { $env.GetValueKind('Path') } else { [Microsoft.Win32.RegistryValueKind]::ExpandString }
```

- Open (or create) `HKCU\Environment` for writing. (The variable is named `$env`, which is legal but easy to
  confuse with PowerShell's `$env:` drive; it is a plain variable here.)
- **`DoNotExpandEnvironmentNames`**: read the raw text, with `%USERPROFILE%` etc. still unexpanded. A normal read
  would expand them, and writing that back would freeze today's values into PATH.
- **Keep the value kind.** A user `Path` is normally `REG_EXPAND_SZ` (a string whose `%VARS%` Windows expands
  when building the environment). Writing it back as `REG_SZ` would stop that expansion. When no `Path` exists
  yet, create it as `ExpandString`.

```powershell
    # Only our own entry changes: the rest of the text (empty entries, a trailing ';') stays as it was, so an
    # uninstall gives back exactly the PATH from before the install.
    $entries = @($current -split ';')
    $isTarget = { param($entry) $entry -ne '' -and (Get-Canonical $entry) -ieq $target }

    if ($Action -eq 'add') {
        if (@($entries | Where-Object { & $isTarget $_ }).Count -gt 0) { return }
        $folder = $Dir.TrimEnd('\')
        $new = if ($current -eq '') { $folder } elseif ($current.EndsWith(';')) { "$current$folder;" } else { "$current;$folder" }
    } else {
        $kept = @($entries | Where-Object { -not (& $isTarget $_) })
        if ($kept.Count -eq $entries.Count) { return }
        $new = $kept -join ';'
    }
```

- `$isTarget` is a script block (a small lambda): "this non-empty entry is our folder", compared
  case-insensitively (`-ieq`) in canonical form.
- **add:** if the folder is already there in any spelling, do nothing (re-installing does not add duplicates).
  Otherwise append it, respecting the existing style:

| PATH before | After `add C:\E` |
|---|---|
| *(empty)* | `C:\E` |
| `C:\A;C:\B` | `C:\A;C:\B;C:\E` |
| `C:\A;C:\B;` | `C:\A;C:\B;C:\E;` |

  *(Folder names illustrative.)*
- **remove:** keep every entry that is not ours (including empty ones, so `;;` and a trailing `;` survive). If
  nothing was removed, do nothing. Applying `remove` to each row's "after" gives back the "before" exactly; this
  is what commit `4a76c80` fixed ("path.ps1 dropped empty entries and a trailing ';'... CI's check failed on
  that").

```powershell
    if ($new -eq '') {
        $env.DeleteValue('Path', $false)
    } else {
        $env.SetValue('Path', $new, $kind)
    }
} finally {
    $env.Dispose()
}
```

An empty result deletes the value (an empty `Path` value is pointless). Otherwise write it with the original
kind. The registry key is always closed.

---

## `build.ps1`, line by line

```powershell
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string] $AppExe,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Out,
    [switch] $Test
)

$ErrorActionPreference = 'Stop'

$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) {
    $makensis = @("${env:ProgramFiles(x86)}\NSIS\makensis.exe", "$env:ProgramFiles\NSIS\makensis.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $makensis) {
    choco install nsis -y --no-progress | Out-Null
    $makensis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
}
```

**Find NSIS:** on PATH, else in the default install folders, else install it with **Chocolatey** (`choco`, a
Windows package manager present on GitHub's Windows runners). `${env:ProgramFiles(x86)}` needs braces because
of the parentheses in the variable name.

```powershell
$exePath = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null
$outPath = Join-Path (Resolve-Path (Split-Path -Parent $Out)).Path (Split-Path -Leaf $Out)
# The script is UTF-8 without a BOM: without saying so, makensis reads it as ANSI and the accents come out broken.
$defines = @('-INPUTCHARSET', 'UTF8', "-DVERSION=$Version", "-DEXE=$exePath", "-DOUTFILE=$outPath")
if ($AppExe) { $defines += "-DAPPEXE=$((Resolve-Path $AppExe).Path)" }
& $makensis -V2 @defines (Join-Path $PSScriptRoot 'earshot.nsi')
if ($LASTEXITCODE -ne 0) { throw "makensis failed ($LASTEXITCODE)" }
Write-Host "Built $outPath ($([math]::Round((Get-Item $outPath).Length / 1MB)) MB)"
```

- **Absolute paths.** `makensis` resolves relative paths against the `.nsi` file's folder (`installer\`), not
  the caller's current folder, so every path is made absolute first. The output folder is created if needed.
- **`-INPUTCHARSET UTF8`.** `earshot.nsi` has no BOM; without this, `makensis` reads it as ANSI and the Portuguese and
  Spanish texts come out with broken accents (commit `e4b361f`).
- `@defines` is **splatting**: each array element becomes one argument.
- `-V2`: verbosity 2 (warnings and errors only).
- A non-zero exit code from `makensis` throws; native programs do not trigger `$ErrorActionPreference`.

### The `-Test` mode used by CI

```powershell
# The install test writes the uninstall entry, Start menu shortcuts and a PATH entry of the current user (and
# removes them): only on CI runners, or when asked, and never where Earshot is installed with this installer.
if (-not ($Test -or $env:CI -eq 'true')) { return }
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot'
if (Test-Path $key) {
    Write-Warning 'Earshot is installed with this installer on this machine: skipping the install test.'
    return
}
```

- Run the test only with `-Test` or on CI (GitHub runners set `CI=true`).
- **Safety guard:** if Earshot is already installed with the installer on this machine, skip. The test install
  would overwrite the real uninstall entry and Start-menu shortcut, and the test uninstall would delete them.

```powershell
function Get-UserPath { [string][Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') }
$pathBefore = Get-UserPath
$dir = Join-Path ([IO.Path]::GetTempPath()) "earshot-setup-test-$([guid]::NewGuid().ToString('N'))"
$env:EARSHOT_HOME = "$dir-home"
$install = Start-Process $outPath -ArgumentList '/S', "/D=$dir" -Wait -PassThru
if ($install.ExitCode -ne 0) { throw "Silent install failed ($($install.ExitCode))" }
```

1. Save the raw user PATH.
2. A unique temp folder as install folder.
3. **`EARSHOT_HOME` for this process and its children.** The setup's `earshot stop` and the test's
   `earshot --version` then address a separate Earshot "instance": its lock and event names get a suffix
   derived from that folder ([`EarshotPaths.InstanceName`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)),
   so a real Earshot running on the same machine is never stopped. (The silent install never calls `Launch`.)
4. `Start-Process ... -Wait -PassThru`: run the setup silently into `$dir`, wait, get its exit code.

```powershell
$reported = (& "$dir\earshot.exe" --version).Trim()
if ($reported -ne $Version) { throw "Installed executable reports '$reported', expected '$Version'" }
if ((Get-ItemProperty $key).DisplayVersion -ne $Version) { throw 'Uninstall entry missing or wrong' }
if (-not ((Get-UserPath) -split ';' -contains $dir)) { throw 'The install folder was not added to PATH' }
if ($AppExe) {
    if (-not (Test-Path "$dir\earshot-app.exe")) { throw 'The app was not installed' }
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$([Environment]::GetFolderPath('Programs'))\Earshot\Earshot.lnk")
    if ($shortcut.TargetPath -ne "$dir\earshot-app.exe") { throw "The Start menu shortcut opens '$($shortcut.TargetPath)', not the app" }
}
```

Checks after install: the installed exe runs and reports the version; the uninstall entry has the same
`DisplayVersion`; PATH contains the folder; the app was installed and the Start-menu shortcut opens it.
`WScript.Shell.CreateShortcut` on an existing `.lnk` **reads** it (it is a [COM](../08-concepts/com-interop.md)
object; nothing is saved without `.Save()`).

```powershell
# _?= runs the uninstaller in place and lets -Wait wait for it (normally it copies itself to %TEMP% and returns
# at once); it then cannot delete itself, so uninstall.exe stays behind here.
$uninstall = Start-Process "$dir\uninstall.exe" -ArgumentList '/S', "_?=$dir" -Wait -PassThru
if ($uninstall.ExitCode -ne 0) { throw "Silent uninstall failed ($($uninstall.ExitCode))" }
if ((Test-Path "$dir\earshot.exe") -or (Test-Path "$dir\earshot-app.exe") -or (Test-Path $key)) { throw 'Uninstall left files or its registry entry behind' }
$pathAfter = Get-UserPath
if ($pathAfter -cne $pathBefore) {
    Write-Host "PATH before uninstall test: [$pathBefore]"
    Write-Host "PATH after uninstall:       [$pathAfter]"
    throw 'Uninstall did not restore PATH'
}
Remove-Item -Recurse -Force $dir, $env:EARSHOT_HOME -ErrorAction SilentlyContinue
Write-Host 'Install, version, uninstall entry, PATH and uninstall checked.'
```

- **Why `_?=`.** An NSIS uninstaller normally copies itself to `%TEMP%`, starts the copy and exits at once (a
  running exe cannot delete itself). `-Wait` would then wait for nothing. `_?=<folder>` tells it to run in place
  with `$INSTDIR` = that folder, so `-Wait` waits for the real work (commit `50b685d`: "to wait until it has
  finished instead of polling for the files").
- After uninstall: no exes, no uninstall key, and **PATH byte-for-byte equal** to before (`-cne` is
  case-sensitive). On mismatch both values are printed (commit `4a76c80`).
- Clean up both temp folders.

---

## 🧪 Try it (without installing anything)

Look at what an installed Earshot wrote, read-only:

```powershell
# The uninstall entry (nothing printed if Earshot was not installed with the installer)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot' -ErrorAction SilentlyContinue |
  Select-Object DisplayName, DisplayVersion, InstallLocation, EstimatedSize, QuietUninstallString

# App Paths and the raw user PATH (unexpanded)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe' -ErrorAction SilentlyContinue
[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') -split ';'
```

> ⚠️ **Watch out.** Do not run `build.ps1 -Test` on a machine where Earshot is installed and in use: the script
> skips the test when it sees the uninstall entry, but a portable copy is not detected, and the test changes your
> real PATH and Start menu for a moment.

---

## What if...?

| Situation | What happens |
|---|---|
| Earshot is recording when the setup runs | `earshot stop` finishes the recording (transcribed at next start); the setup continues |
| Earshot takes more than 15 s to stop | `stop` says "still finishing" (exit 1): `WasRunning` stays 0. The exe is renamed to `.old` anyway; the old process finishes; a **silent** update then does not restart Earshot |
| The app window is open during an install | Its exe is renamed to `.old`; per the script comment the window "keeps running the old version and reopens itself as the new one" |
| Installed with `/D=D:\Tools\Earshot` | Next installs go there too (`InstallDirRegKey`); `earshot update` updates that folder |
| The user's PATH is 3000 characters long | Fine: `path.ps1` handles any length (NSIS would cut at 1024) |
| PATH contains `%USERPROFILE%\bin` | Kept unexpanded, and the value stays `REG_EXPAND_SZ` |
| The install folder path contains a `'` (for example a user name with an apostrophe) | The uninstaller's PowerShell `-like '...'` string breaks, so an open app window is not closed (and its exe cannot be deleted). Recorded in the findings |
| The user ticks "Also delete..." with `EARSHOT_HOME` set in their environment | Data under that folder is deleted instead of the default folders |
| Claude or Codex is connected to another copy of Earshot | Its entry stays: the uninstaller only removes the one that points to this installation |
| Start with Windows was enabled by a copy with its own `EARSHOT_HOME` | That copy's value is named `Earshot.<hash>`; the uninstaller only looks at `Earshot` |
| SmartScreen warns "Windows protected your PC" | The setup is not code-signed yet ([Code signing](../08-concepts/code-signing.md)); README tells users to click *More info → Run anyway* |

---

## Self-check

1. Why does the installer never show a UAC prompt, and what does that forbid it to do?
   <details><summary>Answer</summary><code>RequestExecutionLevel user</code> asks for no elevation. Without it, the setup can write only to the user's own folders and <code>HKCU</code>, so it installs under <code>%LOCALAPPDATA%\Programs</code> and registers everything per user.</details>
2. Why is PATH edited by a PowerShell script instead of NSIS commands?
   <details><summary>Answer</summary>NSIS strings are limited to 1024 characters, which would cut a long PATH. <code>path.ps1</code> also keeps <code>%VARIABLES%</code> unexpanded and the registry value kind.</details>
3. How can the installer replace `earshot.exe` while it is running?
   <details><summary>Answer</summary>Windows allows renaming a running exe. The setup renames it to <code>.old</code> and writes the new file; the old process keeps running, and Earshot deletes <code>.old</code> at its next start.</details>
4. Why is the PATH entry removed before the files, and why compare "canonical" paths?
   <details><summary>Answer</summary><code>GetLongPathName</code> works only for existing paths, and the same folder can be written in short (8.3), long, <code>%VAR%</code> or trailing-backslash forms. CI failed when the runner's temp path was in short form.</details>
5. What does `_?=` do in `build.ps1`, and what is the side effect?
   <details><summary>Answer</summary>It runs the uninstaller in place instead of from a copy in <code>%TEMP%</code>, so <code>Start-Process -Wait</code> waits for the real uninstall. It cannot delete itself, so <code>uninstall.exe</code> stays in the test folder.</details>
6. Why does `build.ps1` set `EARSHOT_HOME` before installing?
   <details><summary>Answer</summary>The setup and the test run <code>earshot stop</code> and <code>earshot --version</code>. With a different home, the kernel object names get a suffix, so the test never stops or talks to a real Earshot on the same machine.</details>
7. Which user data does the uninstaller never delete, even with `/DELETEDATA`?
   <details><summary>Answer</summary>Transcripts (wherever they are), and models or recordings moved outside Earshot's default folders.</details>
8. When does the uninstaller remove the start-with-Windows entry?
   <details><summary>Answer</summary>Only when the <code>Earshot</code> value of the Run key contains this installation's <code>earshot.exe</code> path.</details>

📚 Going deeper:
[NSIS Users Manual](https://nsis.sourceforge.io/Docs/) ·
[Silent installs and `/D=`, `_?=`](https://nsis.sourceforge.io/Docs/Chapter3.html#installerusage) ·
[Uninstall registry key](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key) ·
[App Paths](https://learn.microsoft.com/windows/win32/shell/app-registration) ·
[`WM_SETTINGCHANGE`](https://learn.microsoft.com/windows/win32/winmsg/wm-settingchange) ·
[`GetLongPathNameW`](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-getlongpathnamew)
