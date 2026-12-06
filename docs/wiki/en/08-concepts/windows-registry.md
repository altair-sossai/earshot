# Windows registry

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** the registry is Windows' hierarchical database of settings — keys (like folders) holding
> named, typed values — split into hives per machine and per user; Earshot reads it to see which apps use the
> microphone and to follow the Windows theme, and writes it only to start with Windows (and, through the installer,
> to register itself).

## The problem it solves

Every program and Windows itself need to store settings: which apps start at logon, the theme, the installed
programs, what each app is allowed to do. Instead of thousands of scattered files, Windows keeps them in one
database with a fixed structure, fast access, per-user separation, access control and change notifications. Other
programs can read the same data — which is how Earshot learns what Windows' privacy settings know about microphone
use.

## Analogy

> 💡 **Analogy.** A filing cabinet with one drawer for the whole building (`HKEY_LOCAL_MACHINE`) and one drawer per
> employee (`HKEY_CURRENT_USER` is "my drawer"). Inside each drawer, folders and sub-folders (**keys**), and in each
> folder labelled index cards (**values**), each card with a type: text, number, list. Where the analogy stops: some
> "drawers" are views of others (`HKEY_CLASSES_ROOT` merges two), and a 32-bit program may be shown a different
> folder than a 64-bit one for the same path.

## How it works

### Hives and keys

| Root key | Short | Contents |
|---|---|---|
| `HKEY_LOCAL_MACHINE` | HKLM | Machine-wide: drivers, services, software installed for all users. Writing usually needs admin rights. |
| `HKEY_CURRENT_USER` | HKCU | The logged-on user's settings (stored in their `NTUSER.DAT`). Writable by the user. |
| `HKEY_USERS` | HKU | All loaded user hives; HKCU is one of them. |
| `HKEY_CLASSES_ROOT` | HKCR | File associations and COM registrations (a merged view of HKLM and HKCU). |

A **key** path looks like a file path: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

### Values and types

| Type | Meaning | Example |
|---|---|---|
| `REG_SZ` | String | `Run\Earshot = "C:\...\earshot.exe" run --background` |
| `REG_DWORD` | 32-bit number | `AppsUseLightTheme = 0` |
| `REG_QWORD` | 64-bit number | `LastUsedTimeStop = 0` |
| `REG_EXPAND_SZ` | String with `%VARIABLES%` | |
| `REG_MULTI_SZ` | List of strings | |
| `REG_BINARY` | Raw bytes | |

In .NET, `Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)` returns a `RegistryKey` (or `null` if it does not
exist); `GetValue(name)` returns an `object` whose runtime type follows the value type (`string`, `int` for DWORD,
`long` for QWORD); `GetSubKeyNames()` lists children; `CreateSubKey(path, writable: true)` and `SetValue` write.
`RegistryKey` wraps an OS handle: dispose it (`using`).

### The microphone consent store

The key Earshot reads for detection:

```
HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone
    <PackageFamilyName>\          LastUsedTimeStart (QWORD), LastUsedTimeStop (QWORD), Value ("Allow"/"Deny")
    NonPackaged\
        C:#Program Files#Google#Chrome#Application#chrome.exe\    same values
```

Desktop apps are keyed by their executable path, with `\` replaced by `#` (a backslash cannot appear in a key name).
The times are `FILETIME` (100-ns ticks since 1601-01-01 UTC). `LastUsedTimeStop = 0` with a non-zero start means
"using the microphone now". Other capabilities (`webcam`, `location`...) have sibling keys with the same layout.

```mermaid
flowchart LR
    A["App opens the microphone"] --> W["Windows writes<br/>LastUsedTimeStart = now<br/>LastUsedTimeStop = 0"]
    W --> I["Taskbar shows the mic icon"]
    W --> E["Earshot's RegistryMicUsageSource:<br/>start > 0 && stop == 0 → in use"]
    B["App releases it"] --> S["LastUsedTimeStop = now"]
```

### Watch-outs

- **HKCU is per user.** Earshot runs as the user, reads and writes only HKCU: no admin rights, and nothing affects
  other users.
- **Not a stable API.** Keys such as the consent store are implementation details of Windows; Earshot treats the
  registry as a second opinion and catches `SecurityException`, `UnauthorizedAccessException` and `IOException`.
- **Registry views.** 32-bit programs on 64-bit Windows are redirected for parts of HKLM\Software. Earshot is a 64-bit
  process (win-x64) and reads HKCU, so this does not affect it.

## Where it appears in Earshot

| Class / file | Key | Read / write | Why |
|---|---|---|---|
| [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) | `HKCU\...\CapabilityAccessManager\ConsentStore\microphone` | Read | Which apps use the microphone (second detection source). |
| [`MicUsage`](../03-modules/core-detection.md#micusage-and-imicusagesource) | (format only) | — | Uses the consent store's key format (`C:#...#app.exe`, package family names) as the identity of every app. |
| `StartupRegistration` ([Platform](../03-modules/core-platform.md)) | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Read / write | Start with Windows: value `Earshot` = `"<path>\earshot.exe" run --background` (another name for a copy with its own `EARSHOT_HOME`). |
| `ThemeService` ([App](../03-modules/app-shell-and-services.md)) | `HKCU\...\Themes\Personalize` (`AppsUseLightTheme`), `HKCU\Software\Microsoft\Windows\DWM` (`AccentColor`, `ColorizationColor`) | Read | Follow Windows' dark mode and accent color. |
| NSIS installer ([Installer](../05-operations/03-installer.md)) | `HKCU\...\Uninstall\Earshot`, `HKCU\...\App Paths\earshot.exe` | Write | Appear in "Installed apps"; let `earshot` be found by the Run dialog. |

## 🧪 Try it

Read-only commands; they change nothing.

```powershell
# What starts with Windows for you (Earshot's entry is "Earshot" if you enabled it)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

# Apps that have used the microphone, with the last stop time as a date
$root = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
Get-ChildItem $root -Recurse | ForEach-Object {
    $p = Get-ItemProperty $_.PSPath
    if ($null -ne $p.LastUsedTimeStop) {
        $stop = if ($p.LastUsedTimeStop -eq 0) { 'IN USE NOW' } else { [DateTime]::FromFileTime($p.LastUsedTimeStop) }
        '{0,-60} {1}' -f $_.PSChildName, $stop
    }
}

# Is Windows in dark mode for apps? (0 = dark)
(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize').AppsUseLightTheme
```

## Going deeper

- 📚 [Registry](https://learn.microsoft.com/windows/win32/sysinfo/registry) and [Registry value types](https://learn.microsoft.com/windows/win32/sysinfo/registry-value-types) (Microsoft Learn)
- 📚 [`Microsoft.Win32.Registry` class](https://learn.microsoft.com/dotnet/api/microsoft.win32.registry)
- 📚 [Registry redirector (WOW64)](https://learn.microsoft.com/windows/win32/winprog64/registry-redirector)
- 📚 [Windows audio and WASAPI § 7](../02-fundamentals/02-windows-audio-and-wasapi.md#7-the-privacy-consent-store)

## Self-check

1. Why does Earshot write its start-with-Windows entry under HKCU and not HKLM?
   <details><summary>Answer</summary>HKCU is per user and writable without admin rights; Earshot is installed per user
   and should start only for that user.</details>
2. What .NET type does `GetValue("LastUsedTimeStop")` return for a QWORD, and how does Earshot cope with other types?
   <details><summary>Answer</summary>A `long`. `RegistryMicUsageSource.ToLong` accepts `long` or `int` and treats
   anything else as unknown (not in use).</details>
3. Why does the consent store write `C:#Program Files#...` instead of `C:\Program Files\...`?
   <details><summary>Answer</summary>A key name cannot contain a backslash (it separates keys), so the path's backslashes
   are replaced by `#`.</details>
4. What happens in Earshot if the consent store key does not exist on a machine?
   <details><summary>Answer</summary>`OpenSubKey` returns null and the source returns an empty list; detection still
   works through audio sessions.</details>
