# Per-user installers

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a per-user installer puts a program only in the current user's own folders and registry
> (`%LOCALAPPDATA%`, `HKCU`), so it needs no administrator rights and the program can later update itself
> without asking for them either.

## The problem it solves

The classic Windows install goes to `C:\Program Files` and writes to `HKEY_LOCAL_MACHINE` (`HKLM`). Both are
protected: writing there needs **elevation** (the UAC prompt, "Do you want to allow this app to make changes to
your device?"), and on company PCs most users cannot answer yes. Worse for an app like Earshot, **every update**
would need elevation again, because the files live in a protected folder.

A per-user install avoids both problems:

| | Per-machine | Per-user (Earshot) |
|---|---|---|
| Program files | `C:\Program Files\App` | `%LOCALAPPDATA%\Programs\App` |
| Registry | `HKLM\Software\...` | `HKCU\Software\...` |
| Needs admin to install | Yes | **No** |
| Needs admin to self-update | Yes (or a service) | **No** |
| Available to | All users of the PC | Only the user who installed it |
| Start menu | All users' Start menu | The user's Start menu |

Many modern apps (VS Code's user installer, Teams, Slack, Discord) install this way for the same reasons.
`%LOCALAPPDATA%\Programs` is the folder Windows itself suggests for per-user programs
(`FOLDERID_UserProgramFiles`).

## Analogy

> 💡 **Analogy.** A per-machine install is building a shop in the town's main street: you need the city hall's
> permit (admin), and every renovation needs another one. A per-user install is setting up a workshop in your
> own garage: no permit, renovate whenever you want, but only your household can use it. The analogy stops at
> security: the garage is not more dangerous for the town, but anything else living in your house (other
> programs running as you) can also walk into it.

## How it works

### The pieces of an installation, per user

A Windows "installation" is not one thing; it is a set of conventions that Windows and the user rely on. For a
per-user install each piece has an `HKCU` or user-folder version:

```mermaid
flowchart TB
    S["earshot-setup.exe<br/>RequestExecutionLevel user<br/>(no UAC prompt)"]
    S --> F["Files<br/>%LOCALAPPDATA%\Programs\Earshot\earshot.exe ..."]
    S --> U["Installed apps entry<br/>HKCU\...\Uninstall\Earshot"]
    S --> AP["Win+R / Start search<br/>HKCU\...\App Paths\earshot.exe"]
    S --> P["Terminals<br/>HKCU\Environment\Path += folder"]
    S --> SC["Shortcuts<br/>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Earshot<br/>Desktop"]
    E["earshot.exe itself"] --> R["Start with Windows<br/>HKCU\...\Run\Earshot"]
```

| Piece | Key / folder | What reads it |
|---|---|---|
| Program files | `%LOCALAPPDATA%\Programs\Earshot` | The user; the updater replaces files here |
| Uninstall entry | `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot` | *Settings → Apps → Installed apps* (it merges HKLM and HKCU entries) |
| App Paths | `HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe` | Win+R, `start earshot`, Start search |
| User PATH | `HKCU\Environment`, value `Path` | New processes: Windows builds their PATH as machine PATH + user PATH |
| Start menu | `%APPDATA%\Microsoft\Windows\Start Menu\Programs` | The Start menu (merged with the all-users folder) |
| Start with Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Explorer at logon |

### The manifest decides elevation

Whether Windows shows the UAC prompt is decided by the executable's **manifest** (`requestedExecutionLevel`).
NSIS writes it from `RequestExecutionLevel`:

```nsis
RequestExecutionLevel user
```

`user` = "run with the user's normal rights" (the alternative `admin` asks for elevation). Note that Windows
also *guesses* that programs named like `setup.exe` are installers and elevates them; an explicit manifest
turns that guess off.

### The environment and `WM_SETTINGCHANGE`

The user PATH lives in the registry, but a running process has its **own copy** of the environment, made when
it started. Editing the registry changes nothing for running programs. To make **new** programs see it,
Explorer (which starts most of them) must reload; the convention is to broadcast:

```nsis
SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
```

Terminals already open keep their old PATH; that is why the docs speak of "any **new** terminal". See
[Environment variables](environment-variables.md).

### Replacing a running program

A per-user program can update itself because it owns its folder. Windows does not allow deleting or overwriting
an `.exe` that is running, but **does** allow renaming it. So both Earshot's installer and its updater do:

```mermaid
sequenceDiagram
    participant I as Installer / updater
    participant FS as Program folder
    participant P as Running earshot.exe
    I->>FS: rename earshot.exe → earshot.exe.old (allowed while running)
    I->>FS: write the new earshot.exe
    Note over P: keeps running from earshot.exe.old
    P->>P: exits (or is restarted)
    P->>FS: next start deletes earshot.exe.old
```

### Uninstalling cleanly

An uninstaller must undo exactly what the installer did, and nothing more:

- delete only its own files, and remove the folder only if empty;
- remove its PATH entry **without** touching other entries (Earshot's `path.ps1` keeps the rest of the value
  byte-for-byte, including `%VARIABLES%` and the value type);
- remove start-with-Windows only if it points to this installation;
- undo what was written in other programs: Earshot's entry leaves Claude's and Codex's settings, again only if it points to
  this installation;
- keep user data unless asked, and **never** delete documents the user made (Earshot's never deletes transcripts).

### Limits of per-user installs

| Limit | Consequence |
|---|---|
| Only for one user | Another user of the PC must install it again |
| No `HKLM`, no services, no drivers | Earshot needs none: it runs as a normal user process with a tray icon |
| The folder is writable by the user's programs | Any program running as the user can modify the installed files (same trust boundary; see [threat model](../06-security-and-privacy/01-threat-model.md)) |
| Some company policies block running programs from `%LOCALAPPDATA%` | Out of the program's control |

## Where it appears in Earshot

| Place | What it does |
|---|---|
| [`installer/earshot.nsi`](../../../../installer/earshot.nsi) | `RequestExecutionLevel user`; `InstallDir "$LOCALAPPDATA\Programs\Earshot"`; all registry writes to `HKCU`; the rename trick; the uninstaller |
| [`installer/path.ps1`](../../../../installer/path.ps1) | Edits the user PATH safely |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Tests a silent per-user install and uninstall on CI |
| [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) | Writes `HKCU\...\Run` ("current user only, no admin rights needed") |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Replaces the exe in the user-owned folder (`.old` / `.new` swap) |
| [Installer](../05-operations/03-installer.md) | The installer, line by line |

## 🧪 Try it

Read-only: list the per-user programs registered on your account, and compare with the per-machine ones.

```powershell
$cols = 'DisplayName', 'DisplayVersion', 'InstallLocation'
"--- per user (HKCU) ---"
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
  Where-Object DisplayName | Select-Object $cols | Sort-Object DisplayName | Format-Table -AutoSize
"--- per machine (HKLM), first 10 ---"
Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
  Where-Object DisplayName | Select-Object $cols -First 10 | Format-Table -AutoSize

# Where per-user programs go, as Windows defines it
[Environment]::GetFolderPath('LocalApplicationData') + '\Programs'
```

If Earshot was installed with its installer, it appears in the first list with `InstallLocation` under
`AppData\Local\Programs`.

## Going deeper

- 📚 [Uninstall registry key](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key)
- 📚 [Application registration (App Paths)](https://learn.microsoft.com/windows/win32/shell/app-registration)
- 📚 [`KNOWNFOLDERID` (`FOLDERID_UserProgramFiles`)](https://learn.microsoft.com/windows/win32/shell/knownfolderid)
- 📚 [UAC and `requestedExecutionLevel`](https://learn.microsoft.com/windows/security/application-security/application-control/user-account-control/how-it-works)
- 📚 [`WM_SETTINGCHANGE`](https://learn.microsoft.com/windows/win32/winmsg/wm-settingchange)
- 📚 [NSIS `RequestExecutionLevel`](https://nsis.sourceforge.io/Reference/RequestExecutionLevel)
- In this wiki: [Windows registry](windows-registry.md), [Environment variables](environment-variables.md),
  [Installer](../05-operations/03-installer.md).

## Self-check

1. Why does a per-user install let Earshot update itself without a UAC prompt?
   <details><summary>Answer</summary>Its files live in a folder the user owns (<code>%LOCALAPPDATA%\Programs\Earshot</code>), so the running program, with the user's normal rights, can rename and write files there.</details>
2. Which registry hive holds all of Earshot's install-time entries?
   <details><summary>Answer</summary><code>HKCU</code> (HKEY_CURRENT_USER): the uninstall entry, App Paths, the user PATH and the Run value.</details>
3. Why do terminals that were already open not find `earshot` after the install?
   <details><summary>Answer</summary>Each process copies its environment when it starts. The broadcast of <code>WM_SETTINGCHANGE</code> makes Explorer reload, so only programs started afterwards see the new PATH.</details>
4. How can a file that is running be replaced?
   <details><summary>Answer</summary>Rename it (allowed while running), write the new file under the original name, and delete the old one at the next start.</details>
5. What decides whether Windows shows the UAC prompt for `earshot-setup.exe`?
   <details><summary>Answer</summary>The <code>requestedExecutionLevel</code> in its manifest, written by NSIS from <code>RequestExecutionLevel user</code>.</details>
6. Name one thing a per-user installer cannot do.
   <details><summary>Answer</summary>Install for all users, write to <code>HKLM</code> or <code>Program Files</code>, or install services and drivers.</details>
