# Detection

[← Configuration](core-configuration.md) · [Modules](README.md) · [Home](../README.md) · Next: [Audio →](core-audio.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

Folder: [`src/Earshot.Core/Detection/`](../../../../src/Earshot.Core/Detection/) (plus one file in `Pipeline/`)

```
src/Earshot.Core/Detection/
├── MicUsage.cs                     ← record "app X holds the microphone (on device Y, plays on outputs Z)" + the IMicUsageSource interface
├── AudioSessionMicUsageSource.cs   ← who captures from a microphone, by enumerating WASAPI audio sessions (+ CompositeMicUsageSource)
├── RegistryMicUsageSource.cs       ← who uses the microphone, from the privacy ConsentStore in the registry
├── MicActivityTracker.cs           ← pure state machine: snapshots → Started / Ended / Switched (start delay, grace, filters)
├── WindowTitleSource.cs            ← titles of the visible windows of the meeting app's executable (+ IMeetingTitleSource)
├── AppNames.cs                     ← the names people know the apps by ("ms-teams" → "Microsoft Teams"), for what Earshot shows; files, search and the MCP server keep the short name; `Display(app, chosen)` puts the user's names (`Output.AppNames`) first
└── MeetingTitle.cs                 ← window title → meeting name ("Sprint Review | Microsoft Teams" → "Sprint Review"), slug for file names

src/Earshot.Core/Pipeline/
└── MeetingTitleSampler.cs          ← reads the windows every 10 s while recording and keeps the name seen most often
```

Pieces outside the folder that take part in the same feature:

| Piece | Where | Role |
|---|---|---|
| `RecordingEngine.MicActivityLoopAsync` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | The loop that polls the sources every `PollSeconds`, feeds the tracker and reacts to its events. See [Pipeline](core-pipeline.md). |
| `RunCommand` | [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Builds the real sources: `new CompositeMicUsageSource(new AudioSessionMicUsageSource(readOutputs), new RegistryMicUsageSource())` and `new WindowTitleSource()`. `readOutputs` is `options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true }` with an empty `SystemDevice`, read on every poll. |
| `TriggerOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `Mode`, `PollSeconds`, `StartSeconds`, `GraceSeconds`, `CutAfterRelease`, `MinSessionSeconds`, `IgnoredApps`, `OnlyApps`. |
| `FileNameTemplate` | [`Configuration/FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs) | Turns the meeting title into the `{title}` part of the file name with `MeetingTitle.Slug`. |
| `TranscriptWriter` | [`Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | Writes `title:` in the transcript's front matter. |
| `DualTrackRecorder` | [`Audio/DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) | Records from the devices Detection found (`MicUsage.DeviceId` for the microphone; with `Audio.FollowAppOutput` on, the output the tracker picks from `MicUsage.OutputDeviceIds` / `SoundingOutputDeviceIds` for the loopback). See [Audio](core-audio.md). |
| Tests | [`tests/Earshot.Tests/Detection/DetectionTests.cs`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs), [`Pipeline/MeetingTitleSamplerTests.cs`](../../../../tests/Earshot.Tests/Pipeline/MeetingTitleSamplerTests.cs), engine tests | See [Tests](#tests). |

## What it is for

> 📖 **From scratch:** [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md),
> [Windows registry](../08-concepts/windows-registry.md), [COM interop](../08-concepts/com-interop.md) and
> [P/Invoke](../08-concepts/p-invoke.md). The fundamentals page
> [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) explains the Windows side.

Earshot records meetings **without being told**. It has no plug-in in Teams, Zoom or Meet, and it does not read
your calendar. It uses one signal that every meeting app produces: **a meeting app opens the microphone**. When
you join a call, Teams (or Chrome for Google Meet, or Zoom...) starts capturing from a microphone; when you leave,
it stops. Windows knows this, and exposes it in two places:

1. **Audio sessions**: each app that opens an audio stream has a *session* on that device (it is what the volume
   mixer lists). A capture session in state *Active* on a microphone means "this process is capturing now".
2. **The privacy consent store** in the registry: the same data behind the microphone icon in the taskbar
   ("Teams is using your microphone").

Detection turns this signal into decisions:

- **Is a meeting going on, and in which app?** Not every app that opens the microphone is a meeting: a
  dictation tool, Windows' Voice Recorder, a game's voice chat. Filters decide (`IgnoredApps`, `OnlyApps`).
- **When does it start and end?** Microphones drop for a second when you mute in some apps or switch headsets.
  A grace period keeps one meeting in one transcript. An optional start delay skips a 3-second mic test.
- **Did you go from one meeting to another?** Leaving a Meet call and joining a Teams call should give two
  transcripts, not one.
- **Which microphone does the meeting use, and on which output does it play the other people?** So the recording
  uses the same ones (the output only with `Audio.FollowAppOutput` on; off by default, the Windows default output
  is recorded).
- **What is the meeting called?** The Teams window says "Sprint Review | Microsoft Teams": the transcript can be
  named `1400-ms-teams-sprint-review.md`.

```mermaid
flowchart LR
    subgraph Windows
        S["WASAPI audio sessions<br/>(per microphone and output)"]
        R["Registry ConsentStore<br/>\\microphone"]
        W["Top-level windows<br/>(titles)"]
    end
    S --> A[AudioSessionMicUsageSource]
    R --> G[RegistryMicUsageSource]
    A --> C[CompositeMicUsageSource]
    G --> C
    C -->|"MicUsage list<br/>every PollSeconds"| T[MicActivityTracker]
    T -->|"Started / Ended / Switched<br/>CurrentDeviceId, CurrentOutputDeviceId"| E[RecordingEngine]
    W --> WT[WindowTitleSource]
    T -->|CurrentUsage| MS[MeetingTitleSampler]
    WT --> MS
    MS -->|"MeetingTitle.FromWindowTitle<br/>MostSeen"| E
    E -->|"session.Title"| O["transcript name<br/>and front matter"]
```

---

## MicUsage and IMicUsageSource

[`MicUsage.cs`](../../../../src/Earshot.Core/Detection/MicUsage.cs)

```csharp
public sealed record MicUsage(string Key, string AppName, bool IsPackaged)
{
    public string? DeviceId { get; init; }

    public IReadOnlyList<string> OutputDeviceIds { get; init; } = [];

    public IReadOnlyList<string> SoundingOutputDeviceIds { get; init; } = [];

    public static MicUsage FromExecutablePath(string path) => FromRegistryKey(path.Replace('\\', '#'), isPackaged: false);

    public static MicUsage FromRegistryKey(string key, bool isPackaged) { /* ... */ }

    public string? ExecutablePath => IsPackaged ? null : Key.Replace('#', '\\');
}

public interface IMicUsageSource
{
    IReadOnlyList<MicUsage> GetActive();
}
```

One `MicUsage` says "this app holds the microphone right now". It is a **record**, so two instances with the same
`Key`, `AppName`, `IsPackaged` and `DeviceId` are equal (`OutputDeviceIds` and `SoundingOutputDeviceIds` are lists,
compared by reference), and
`usage with { DeviceId = ... }` makes a copy with one property changed.

| Property | Meaning | Example |
|---|---|---|
| `Key` | The identity in the format of the registry's consent store: a package family name for Store (MSIX) apps, or the executable's full path with `\` replaced by `#` for desktop apps. | `MSTeams_8wekyb3d8bbwe`; `C:#Program Files#Google#Chrome#Application#chrome.exe` |
| `AppName` | A short friendly name, used in logs, in the session id and folder name (`20261203-090200-ms-teams`), and in `{app}` of the file name. | `MSTeams`, `chrome`, `ms-teams` |
| `IsPackaged` | True for Store/MSIX apps. | |
| `DeviceId` | The microphone the app captures from, **when known**. Only the audio-session source knows it. | `{0.0.1.00000000}.{GUID}` |
| `OutputDeviceIds` | The outputs (speakers, headset) the app is playing on **right now** (a stream open, even a silent one): where the other participants are heard. Empty when unknown or when it plays nowhere; only the audio-session source fills it, and only with `Audio.FollowAppOutput` on. | `[{0.0.0.00000000}.{GUID}]` |
| `SoundingOutputDeviceIds` | Those of `OutputDeviceIds` the app makes **sound** on right now (session peak meter above 0.001): when it plays on two at once (a ringtone on the speakers, the call on the headset), the one the other participants are heard on. Filled with `OutputDeviceIds`. | `[{0.0.0.00000000}.{GUID}]` |
| `ExecutablePath` | For desktop apps, the path back from the key. Null for packaged apps. | `C:\Program Files\Google\Chrome\Application\chrome.exe` |

Why do both sources use the registry's key format? Because the registry source came first (commit `3bd2d91`,
the first commit), and one format lets the filters and the composite source treat both sources alike.
`FromExecutablePath` (commit `a1a5445`, "a desktop app known by its executable path") converts a real path into
that format.

### `FromRegistryKey`

```csharp
string name;
if (isPackaged)
{
    // e.g. "MSTeams_8wekyb3d8bbwe" -> "MSTeams", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" -> "WhatsAppDesktop"
    var withoutPublisher = key.Split('_')[0];
    name = withoutPublisher.Contains('.') ? withoutPublisher[(withoutPublisher.LastIndexOf('.') + 1)..] : withoutPublisher;
}
else
{
    // e.g. "C:#Program Files#Google#Chrome#Application#chrome.exe" -> "chrome"
    var file = key[(key.LastIndexOf('#') + 1)..];
    name = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
}

return new MicUsage(key, string.IsNullOrWhiteSpace(name) ? key : name, isPackaged);
```

- A **package family name** is `<Name>_<PublisherId>`; the name part may carry a vendor prefix with dots
  (`5319275A.WhatsAppDesktop`). The friendly name is the last dotted part before the `_`.
- A desktop app's name is its executable's file name without `.exe`.
- If that gives an empty string, the whole key is the name (never empty).

## RegistryMicUsageSource

[`RegistryMicUsageSource.cs`](../../../../src/Earshot.Core/Detection/RegistryMicUsageSource.cs). Background:
[Windows registry](../08-concepts/windows-registry.md).

```csharp
private const string MicrophoneKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
```

Under `HKEY_CURRENT_USER\...\ConsentStore\microphone`, Windows keeps one subkey per app that asked for the
microphone:

```
microphone\
├── MSTeams_8wekyb3d8bbwe\                         ← a packaged app: subkey named after its package family
│     LastUsedTimeStart = 0x01db...  (QWORD)
│     LastUsedTimeStop  = 0           (QWORD)     ← 0 = in use right now
└── NonPackaged\
      └── C:#Program Files#Google#Chrome#Application#chrome.exe\
            LastUsedTimeStart = ...
            LastUsedTimeStop  = ...
```

(Values *illustrative*; the times are Windows `FILETIME` numbers: 100-ns intervals since 1601.)

```csharp
public IReadOnlyList<MicUsage> GetActive()
{
    var result = new List<MicUsage>();
    try
    {
        using var root = Registry.CurrentUser.OpenSubKey(MicrophoneKey);
        if (root is null) return result;

        foreach (var name in root.GetSubKeyNames())
        {
            if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
            {
                using var nonPackaged = root.OpenSubKey(name);
                if (nonPackaged is null) continue;

                foreach (var appName in nonPackaged.GetSubKeyNames())
                {
                    using var app = nonPackaged.OpenSubKey(appName);
                    if (app is not null && IsInUse(app))
                    {
                        result.Add(MicUsage.FromRegistryKey(appName, isPackaged: false));
                    }
                }

                continue;
            }

            using var packaged = root.OpenSubKey(name);
            if (packaged is not null && IsInUse(packaged))
            {
                result.Add(MicUsage.FromRegistryKey(name, isPackaged: true));
            }
        }
    }
    catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
    {
        Log.Warning($"Could not read microphone usage from the registry: {ex.Message}");
    }

    return result;
}

internal static bool IsInUse(long? start, long? stop) => start is > 0 && stop is 0;
```

- Every subkey except `NonPackaged` is a packaged app; `NonPackaged` holds one subkey per desktop executable.
- **In use** = it started at some point (`LastUsedTimeStart > 0`) and has not stopped (`LastUsedTimeStop == 0`).
  When the app releases the microphone, Windows writes the stop time.
- `ToLong` accepts `long` (QWORD) or `int` (DWORD) values, anything else is "unknown" → not in use.
- Every `RegistryKey` is disposed (`using`). Read-only access to your own user hive needs no rights, but errors
  are caught and logged anyway.
- This source **never knows the device**: `DeviceId` stays null and `OutputDeviceIds` / `SoundingOutputDeviceIds` empty.

Why keep it, when sessions are better? The XML comment of `AudioSessionMicUsageSource` says the registry's
"usage timestamps are not maintained on some builds"; the two sources are combined so each covers the other's gaps.

## AudioSessionMicUsageSource

[`AudioSessionMicUsageSource.cs`](../../../../src/Earshot.Core/Detection/AudioSessionMicUsageSource.cs). Background:
[Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md).

> Finds applications capturing from any active microphone by enumerating WASAPI audio sessions (the same
> information the Windows volume mixer uses). Works on every Windows 10/11 build and for every kind of app (Store,
> desktop, browsers), unlike the privacy registry, whose usage timestamps are not maintained on some builds. When
> `readOutputs` says so, the same sessions on the outputs tell where each of those apps plays the other
> participants (`MicUsage.OutputDeviceIds`); otherwise the outputs are not read at all.
> — XML comment of the class

The class has a primary constructor, `AudioSessionMicUsageSource(Func<bool>? readOutputs = null)`: "whether to read
the outputs (asked on every poll; `AudioOptions.FollowAppOutput`). Default: never." `RunCommand` passes a lambda
that is true only with `Audio.FollowAppOutput` and `Audio.CaptureSystemAudio` on and no `Audio.SystemDevice`.

### State

| Field | Meaning |
|---|---|
| `readOutputs` (constructor parameter) | Asked on every poll whether to read the outputs too; null = never. |
| `SoundPeak` (constant, `0.001f`) | A session peak above this is sound, not silence (the meter goes from 0 to 1). |
| `_ownProcessId` | `Environment.ProcessId`: Earshot's own capture sessions (while it records!) must not count. |
| `_lastErrorLog` | For `LogThrottled`: one warning per 10 minutes at most, since this runs every 2 seconds. |

### `GetActive()` and `CollectActiveSessions`

```csharp
public IReadOnlyList<MicUsage> GetActive()
{
    var result = new Dictionary<int, MicUsage>();
    try
    {
        using var enumerator = new MMDeviceEnumerator();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            using (device)
            {
                CollectActiveSessions(device, result);
            }
        }

        if (result.Count > 0 && readOutputs?.Invoke() == true)
        {
            var playing = new List<PlayingSession>();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    CollectPlayingSessions(device, playing);
                }
            }

            return WithOutputs(result, playing, Describe);
        }
    }
    catch (COMException ex)
    {
        LogThrottled($"Could not enumerate microphone sessions: {ex.Message}");
    }

    return result.Values.ToList();
}
```

Every **active capture endpoint** (every connected microphone) is visited, not only the default one: a meeting
app may use the headset while the default is the laptop microphone. The result is keyed by **process id**, so a
process with sessions on two microphones is reported once (with the first device seen).

Only when some app captures the microphone **and** `readOutputs` returns true (`Audio.FollowAppOutput` on) are the
**render endpoints** (outputs) visited too: who plays where, and who makes sound there
(see [`WithOutputs`](#withoutputs-and-collectplayingsessions--where-the-app-plays) below). With nobody on the
microphone there is no meeting, and with the option off (the default) nobody needs the outputs: they are not read
at all, and `OutputDeviceIds` stays empty.

```csharp
private void CollectActiveSessions(MMDevice device, Dictionary<int, MicUsage> result)
{
    try
    {
        var manager = device.AudioSessionManager;
        manager.RefreshSessions();
        var sessions = manager.Sessions;
        for (var i = 0; i < sessions.Count; i++)
        {
            using var session = sessions[i];
            if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession)
            {
                continue;
            }

            var processId = (int)session.GetProcessID;
            if (processId == 0 || processId == _ownProcessId || result.ContainsKey(processId))
            {
                continue;
            }

            if (Describe(processId) is { } usage)
            {
                result[processId] = usage with { DeviceId = device.ID };
            }
        }
    }
    catch (COMException ex)
    {
        LogThrottled($"Could not read sessions of '{device.FriendlyName}': {ex.Message}");
    }
}
```

Line by line:

- `device.AudioSessionManager` is NAudio's wrapper around `IAudioSessionManager2`, activated on that endpoint.
  `RefreshSessions()` asks Windows for a fresh `IAudioSessionEnumerator`.
- A session has a state: **Inactive** (the app opened a stream but is not capturing), **Active** (capturing now)
  or **Expired**. Only *Active* counts. That is what makes this source precise: an app that merely has the
  microphone configured is not "using" it.
- `IsSystemSoundsSession`: the special session of Windows' system sounds, never a meeting.
- `GetProcessID` (`IAudioSessionControl2::GetProcessId`): which process owns the session. 0 means a session not
  tied to one process. Our own process is skipped.
- `Describe(processId)` turns a process id into a `MicUsage`, then `with { DeviceId = device.ID }` records
  **which microphone** — the information that lets the recorder record the meeting app's microphone (commit
  `73aeb10`, "WASAPI detection now reports which microphone the app captures from").
- Each session object is disposed (`using var session`): each wraps COM interfaces.

### `WithOutputs` and `CollectPlayingSessions` — where the app plays

`CollectPlayingSessions(device, playing)` reads the sessions of one output exactly as `CollectActiveSessions`
reads a microphone's (active, not the system-sounds session, not process 0, not Earshot itself), but only
collects a `PlayingSession(ProcessId, DeviceId, Sounding)`: "this process has a stream open on this output right
now, even a silent one, and is (or is not) making sound there". `Sounding` comes from `IsSounding(session)`: the
session's peak meter (`AudioMeterInformation.MasterPeakValue`, the one the volume mixer shows) above `SoundPeak`
(0.001); a `COMException` reading it counts as silence. Then a pure function attaches them to the capturing apps:

```csharp
internal readonly record struct PlayingSession(int ProcessId, string DeviceId, bool Sounding);

internal static IReadOnlyList<MicUsage> WithOutputs(
    IReadOnlyDictionary<int, MicUsage> capturing,
    IEnumerable<PlayingSession> playing,
    Func<int, MicUsage?> describe)
{
    var known = capturing.ToDictionary(pair => pair.Key, pair => (MicUsage?)pair.Value);
    var outputs = new Dictionary<string, (List<string> All, List<string> Sounding)>(StringComparer.OrdinalIgnoreCase);
    foreach (var (processId, deviceId, sounding) in playing)
    {
        if (!known.TryGetValue(processId, out var usage))
        {
            usage = describe(processId);
            known[processId] = usage;
        }

        if (usage is null || !capturing.Values.Any(app => string.Equals(app.Key, usage.Key, StringComparison.OrdinalIgnoreCase)))
        {
            continue;
        }

        if (!outputs.TryGetValue(usage.Key, out var devices))
        {
            devices = ([], []);
            outputs[usage.Key] = devices;
        }

        AddOnce(devices.All, deviceId);
        if (sounding)
        {
            AddOnce(devices.Sounding, deviceId);
        }
    }

    return capturing.Values
        .Select(app => outputs.TryGetValue(app.Key, out var devices)
            ? app with { OutputDeviceIds = devices.All, SoundingOutputDeviceIds = devices.Sounding }
            : app)
        .ToList();

    static void AddOnce(List<string> devices, string deviceId) { /* add unless already there, case ignored */ }
}
```

- The process that plays is often **not** the one that captures: new Teams captures and plays from different
  WebView2 processes, Chrome plays from its audio service. So a playing process belongs to a capturing app when
  `Describe` gives it the same `Key` (executable path or package), not the same process id.
- `known` caches the descriptions: a capturing process is never described again, any other process once per poll.
- Each app gets its outputs in the order seen, without duplicates (ids compared case-insensitively), and, apart,
  those it makes sound on: an output counts as sounding when any of the app's processes sounds there. Which one
  to record is the tracker's choice ([`PickOutput`](#update-now-active--the-state-machine)).
- `internal static` with `describe` passed in, so the test feeds fake processes and devices
  (`Outputs_are_matched_to_the_capturing_app_by_executable`): another Teams process playing on the headphones is
  matched to Teams, a music player on the speakers is not, an app that plays nowhere keeps an empty list, and only
  the headphones, where a Teams process sounds, are in `SoundingOutputDeviceIds`.

### `Describe(processId)` — process id → app

```csharp
using var process = Process.GetProcessById(processId);

// Process.MainModule needs full access and fails for protected processes (games with
// anti-cheat, elevated apps); QueryFullProcessImageName only needs limited access.
var path = GetExecutablePath(processId) ?? process.ProcessName + ".exe";

// Apps built on WebView2 (new WhatsApp, new Teams, ...) capture audio from a shared
// msedgewebview2.exe process: report the app that owns it instead.
if (IsGenericHost(path) && FindOwnerApp(processId) is { } owner)
{
    path = owner;
}

return MicUsage.FromExecutablePath(path);
```

Two problems solved here, each with its own commit:

1. **Reading another process's path.** `Process.MainModule.FileName` needs `PROCESS_QUERY_INFORMATION` and
   `PROCESS_VM_READ`, which Windows refuses for protected and elevated processes. Then a game started by Steam had
   no path, and the ignore rule `steam` (which matches the install folder `Steam\steamapps\...`) could not apply.
   Commit `ce7aa76` switched to `QueryFullProcessImageName`, which only needs `PROCESS_QUERY_LIMITED_INFORMATION`
   (`0x1000`). If even that fails, `ProcessName + ".exe"` is used (a bare file name, no folder).
2. **WebView2 hosts.** Apps built on Microsoft Edge WebView2 (new Teams, new WhatsApp) run their web content in
   child processes named `msedgewebview2.exe`, and the audio session belongs to that child. Sessions were labelled
   "msedgewebview2" and the ignore rule `whatsapp` could not match. Commit `012a9de` walks up the parent chain to
   the owning app (`ms-teams.exe`, `WhatsApp.Root.exe`).

`ArgumentException` (the process exited meanwhile) and `InvalidOperationException` give `null`: the session is
skipped this time.

### `FindOwnerApp`, `GetParentProcessId`, `GetExecutablePath` — the Win32 calls

```csharp
internal static string? FindOwnerApp(int processId)
{
    var current = processId;
    for (var depth = 0; depth < MaxParentDepth; depth++)
    {
        var parent = GetParentProcessId(current);
        if (parent is not { } parentId || parentId == 0 || parentId == current) return null;

        var path = GetExecutablePath(parentId);
        if (path is null) return null;

        if (!IsGenericHost(path)) return path;

        current = parentId;
    }

    return null;
}
```

Up to `MaxParentDepth = 8` parents. WebView2 processes can be nested (a renderer under a browser process under
the app), so the walk continues while the parent is still `msedgewebview2.exe`.

```csharp
internal static int? GetParentProcessId(int processId)
{
    using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
    if (handle.IsInvalid) return null;

    var info = new ProcessBasicInformation();
    var status = NtQueryInformationProcess(handle, 0, ref info, Marshal.SizeOf<ProcessBasicInformation>(), out _);
    return status == 0 ? (int)info.InheritedFromUniqueProcessId : null;
}
```

- `OpenProcess(0x1000, ...)` returns a `SafeProcessHandle` (commit `a1a5445`: "process handles are SafeHandles"),
  which closes itself on `Dispose`, even if an exception happens.
- `NtQueryInformationProcess` with class `0` (`ProcessBasicInformation`) is the documented-but-internal ntdll
  call that returns a `PROCESS_BASIC_INFORMATION` structure. The private struct `ProcessBasicInformation` mirrors
  its layout: six pointer-sized fields; the sixth, `InheritedFromUniqueProcessId`, is the parent's id. Status `0`
  is `STATUS_SUCCESS`.
- The parent id can be stale: if the parent exited, Windows may have reused the id. The checks `parentId == 0`
  and `parentId == current` stop obvious loops; the depth limit stops the rest.

```csharp
internal static string? GetExecutablePath(int processId)
{
    using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
    if (handle.IsInvalid) return null;

    var buffer = new char[MaxPathLength];
    var size = (uint)buffer.Length;
    return QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
}
```

`MaxPathLength = 32768` characters: the longest path Windows can give (long paths included). On input `size` is
the buffer length; on output, the number of characters written. `WindowTitleSource` reuses this method.

The P/Invoke declarations (see [P/Invoke](../08-concepts/p-invoke.md)):

```csharp
[DllImport("ntdll.dll")]
private static extern int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, ref ProcessBasicInformation information, int length, out int returnLength);

[DllImport("kernel32.dll", SetLastError = true)]
private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);
```

| Small member | What it does |
|---|---|
| `GenericHosts = ["msedgewebview2.exe"]` | The executables that host other apps' audio. |
| `IsGenericHost(path)` | Compares the file name, case-insensitively. |
| `LogThrottled(message)` | Logs a warning only if the last one was more than 10 minutes ago. |

## CompositeMicUsageSource

At the bottom of `AudioSessionMicUsageSource.cs`:

```csharp
public sealed class CompositeMicUsageSource(params IMicUsageSource[] sources) : IMicUsageSource
{
    public IReadOnlyList<MicUsage> GetActive() =>
        sources.SelectMany(source => source.GetActive())
            .GroupBy(usage => usage.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
}
```

The union of several sources: one app reported by both counts once (same `AppName`, ignoring case). **Order
matters**: `RunCommand` passes the session source first, so when both report `chrome`, the entry kept is the one
**with a `DeviceId`** (and its `OutputDeviceIds` / `SoundingOutputDeviceIds`). `GroupBy` keeps the order of first appearance, so
session-source apps also come first in the list — and the tracker starts a session for the **first** relevant app.

> ⚠️ **Watch out.** The two sources do not always name an app the same way. New Teams is `MSTeams` in the
> registry (its package family) but `ms-teams` in the session source (its executable). Both entries then survive
> the union. It does no harm in the normal case (they appear and disappear together), and the session-source entry
> comes first.

## MicActivityTracker

[`MicActivityTracker.cs`](../../../../src/Earshot.Core/Detection/MicActivityTracker.cs) — the brain of
detection. The XML comment says it well: *"Turns periodic microphone-usage snapshots into session start/end
events, applying the ignore/only filters and a grace period so short mic drops (mute, device switch) do not split
a meeting in two, and an optional start delay so a mic test does not start one. Pure logic: no I/O, easy to
test."* It receives the time as a parameter (`now`), never reads a clock: that is why its unit tests can play
whole scenarios of minutes in microseconds.

### MicActivityEvent

```csharp
public enum MicActivityEvent
{
    None,
    Started,
    Ended,

    /// <summary>The app that started the session let go of the mic while another one holds it: a new meeting.</summary>
    Switched,
}
```

### State

| Field / property | Meaning |
|---|---|
| `_ignored`, `_only` | Trimmed, non-empty patterns from `IgnoredApps` / `OnlyApps`. |
| `_grace` | `GraceSeconds`: how long a release must last to end the session. |
| `_start` | `StartSeconds`: how long an app must hold the mic before a session starts. |
| `_ownExecutable` | Earshot's own executable path (`Environment.ProcessPath`), never relevant. |
| `_firstSeen` | When a relevant app was first seen while no session is active (for the start delay). |
| `_lastSeen` | Last time **any** relevant app was seen (for the end). |
| `_currentLastSeen` | Last time **the session's app** was seen (for the switch). |
| `IsActive` | A session is going on. |
| `CurrentApp` | The `AppName` of the app that started the session. |
| `CurrentUsage` | That app's last `MicUsage` (the title sampler reads its windows). |
| `CurrentDeviceId` | The microphone that app uses, kept up to date. |
| `CurrentOutputDeviceId` | The output that app plays the other participants on, kept up to date (`PickOutput`); the last one is kept while the app plays nowhere. Always null with `Audio.FollowAppOutput` off, since the outputs are not read. |
| `OutputSettle` (static, 5 s) | How long the app must make sound only on another of the outputs it plays on before the recording moves there: a notification on the speakers during a quiet moment of the call does not move it. |
| `_outputCandidate`, `_outputCandidateSince` | The other output the app sounds on, and since when (for `OutputSettle`). Reset when a session starts, switches or ends. |
| `ReleasedAt` | When the microphone was last held, set only with `Ended` (null otherwise): the engine ends the meeting there with `Trigger.CutAfterRelease` on. |

`Configure(...)` replaces the filters, grace and start delay. The engine calls it when the configuration file
changed (`LiveConfig` swaps the `Trigger` section; the loop notices with `ReferenceEquals(trigger, _options.Trigger)`).
State is kept, so a new start delay applies to the **next** session (test
`A_start_delay_set_while_running_applies_to_the_next_session`).

### `IsRelevant(usage)` — the filters

```csharp
public bool IsRelevant(MicUsage usage)
{
    if (_ownExecutable is not null && usage.ExecutablePath is { } path &&
        string.Equals(path, _ownExecutable, StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    if (_ignored.Any(ignored => Matches(usage, ignored)))
    {
        return false;
    }

    return _only.Count == 0 || _only.Any(only => Matches(usage, only));
}
```

Three rules, in order: never Earshot itself; never an ignored app; and if `OnlyApps` is set, only those.
(Earshot is excluded three times over: by process id in the session source, by executable here, and by the default
`"earshot"` entry of `IgnoredApps`.)

### `Matches` and word-boundary matching

```csharp
public static bool Matches(MicUsage usage, string pattern) =>
    ContainsWord(usage.AppName, pattern) || ContainsWord(usage.Key, pattern) || AppNames.AreSameApp(usage.AppName, pattern);

internal static bool ContainsWord(string text, string pattern)
{
    for (var i = text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(pattern, i + 1, StringComparison.OrdinalIgnoreCase))
    {
        if (IsWordStart(text, i)) return true;
    }

    return false;
}

/// <summary>Start of the text, after a separator or digit/letter change, or a camel-case hump ("MS|Teams", "Whats|App").</summary>
private static bool IsWordStart(string text, int index)
{
    if (index == 0) return true;

    var previous = text[index - 1];
    var current = text[index];
    if (!char.IsLetterOrDigit(previous) || !char.IsLetterOrDigit(current) || char.IsDigit(previous) != char.IsDigit(current))
    {
        return true;
    }

    return char.IsUpper(current) &&
           (char.IsLower(previous) || (index + 1 < text.Length && char.IsLower(text[index + 1])));
}
```

A pattern matches the app name **or the key** (the full path for desktop apps), but only **at the start of a
word**. Every occurrence is tried, not only the first. A position is a word start when:

1. it is the start of the text; or
2. the previous character is a separator (`\`, `#`, `-`, `_`, `.`, space...); or
3. the character class changes between digit and letter (`left4|dead2`); or
4. it is a camel-case hump: an uppercase letter after a lowercase one (`Whats|App`, `Sound|Recorder`), or an
   uppercase letter that begins a capitalized word after other capitals (`MS|Teams`: `T` is followed by lowercase
   `e`).

Any name of a known app also matches its others (`AppNames.AreSameApp`). Windows reports the new Teams twice, by its
process (`ms-teams`) and by its package (`MSTeams`): ignoring only one of them would still record the other.

| Text | Pattern | Match? | Why |
|---|---|---|---|
| `MSTeams` | `teams` | yes | `T` begins "Teams" (next char `e` is lowercase) |
| `MSTeams` | `steam` | **no** | `S` after `M`, both uppercase, next `T` uppercase: not a word start |
| `ms-teams` | `teams` | yes | after `-` |
| `steamwebhelper` | `steam` | yes | start of text |
| `left4dead2` | `dead` | yes | digit → letter |
| `Discord` | `cord` | no | `c` after `s`, both lowercase |
| `zoom` | `ZOOM` | yes | case-insensitive |

Why, from commit `e4925b2` (2026-12-02): *"IgnoredApps/OnlyApps entries matched anywhere in the app name or
path, so the "steam" entry the README recommends also matched "WindowsApps\MSTeams_...\ms-teams.exe" and new Teams
was never recorded."* The README's troubleshooting table still recommends `steam` to ignore Steam games; it now
covers `E:\Steam\steamapps\...\left4dead2.exe` and `steamwebhelper.exe` but not Teams (test
`Steam_in_the_ignore_list_does_not_hide_teams`).

### `Update(now, active)` — the state machine

```csharp
public MicActivityEvent Update(DateTimeOffset now, IReadOnlyList<MicUsage> active)
{
    var relevant = active.Where(IsRelevant).ToList();

    if (relevant.Count > 0)
    {
        _lastSeen = now;
        if (!IsActive)
        {
            _firstSeen ??= now;
            if (now - _firstSeen < _start)
            {
                return MicActivityEvent.None;
            }

            _firstSeen = null;
            IsActive = true;
            Follow(relevant, now);
            return MicActivityEvent.Started;
        }
```

**Starting.** Some relevant app holds the mic and no session is active: remember when this began (`_firstSeen ??=`
keeps the first time). Until `StartSeconds` have passed, nothing happens. Then the session becomes active and
follows the **first** relevant app. With `StartSeconds = 0` (default), the first snapshot starts it.

```csharp
        if (relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } current)
        {
            _currentLastSeen = now;
            CurrentUsage = current[0];

            // The app may move to another microphone mid-meeting (chosen in its settings, headset connected).
            if (current.Select(u => u.DeviceId).FirstOrDefault(id => id is not null) is { } deviceId)
            {
                CurrentDeviceId = deviceId;
            }

            // And to another output (speakers to headset).
            CurrentOutputDeviceId = PickOutput(current, CurrentOutputDeviceId, now);

            return MicActivityEvent.None;
        }
```

**Going on.** The session's app is still there: refresh its last-seen time and its `MicUsage`, and **update its
microphone** if a source knows it. A source that does not know it (the registry) leaves the last known device
(test `Follows_the_triggering_app_to_another_microphone`). The same for its **output**, through `PickOutput`
(below; test `Follows_the_triggering_app_to_another_output`). The engine then compares `CurrentDeviceId` and
`CurrentOutputDeviceId` (through `AppOutput`, null unless `Audio.FollowAppOutput` is on) with the devices being
recorded and calls `FollowDevices` (microphone following: commit `0d850aa`).

```csharp
        // Only other apps hold the mic. Within the grace period it may still be a mic drop of the
        // current app; after it, the user left that meeting and joined another one.
        if (_currentLastSeen is { } currentLastSeen && now - currentLastSeen >= _grace)
        {
            Follow(relevant, now);
            return MicActivityEvent.Switched;
        }

        return MicActivityEvent.None;
    }
```

**Switching.** Other relevant apps hold the microphone, but not the session's app. If that has lasted
`GraceSeconds`, the user has left the first meeting and is in another one: `Switched`. The engine ends the first
session and starts a new one for the new app (commit `e4925b2`: *"instead of appending the second meeting to the
first transcript"*).

```csharp
    _firstSeen = null; // released before the start delay: a mic test, not a meeting
    if (IsActive && _lastSeen is { } lastSeen && now - lastSeen >= _grace)
    {
        IsActive = false;
        CurrentApp = null;
        CurrentUsage = null;
        CurrentDeviceId = null;
        CurrentOutputDeviceId = null;
        _outputCandidate = null;
        _lastSeen = null;
        _currentLastSeen = null;
        return MicActivityEvent.Ended;
    }

    return MicActivityEvent.None;
}
```

**Ending.** No relevant app holds the microphone. A pending start delay is cancelled (a mic test of 3 s with
`StartSeconds = 6` never starts anything; test `A_mic_test_shorter_than_the_start_delay_never_starts_a_session`).
If a session is active and the microphone has been free for `GraceSeconds`, the session ends and everything is
reset.

```csharp
private void Follow(IReadOnlyList<MicUsage> relevant, DateTimeOffset now)
{
    CurrentApp = relevant[0].AppName;
    CurrentUsage = relevant[0];
    CurrentDeviceId = relevant.Select(u => u.DeviceId).FirstOrDefault(id => id is not null);
    _outputCandidate = null;
    CurrentOutputDeviceId = PickOutput(relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList(), current: null, now);
    _currentLastSeen = now;
}
```

> ⚠️ **Watch out.** `Follow` takes the first known `DeviceId` among **all** relevant apps, not only `relevant[0]`'s.
> If the first app comes from the registry (no device) and a second relevant app has a device, the session would
> record the second app's microphone. In practice the session source comes first (see
> [CompositeMicUsageSource](#compositemicusagesource)), so `relevant[0]` usually has its own device. The output,
> on the other hand, is taken only from the entries of the session's app (test
> `Remembers_the_output_of_the_triggering_app`: the meeting gets Chrome's output, not that of an ignored dictation
> tool, and loses it when it ends).

```csharp
private string? PickOutput(IReadOnlyList<MicUsage> app, string? current, DateTimeOffset now)
{
    var outputs = Distinct(app.SelectMany(u => u.OutputDeviceIds));
    var sounding = Distinct(app.SelectMany(u => u.SoundingOutputDeviceIds));
    if (current is null || !outputs.Contains(current, StringComparer.OrdinalIgnoreCase))
    {
        // The first choice, or the app left the output being recorded (the user picked another one in it).
        _outputCandidate = null;
        return outputs.Count switch
        {
            0 => current,
            1 => outputs[0],
            _ => sounding.FirstOrDefault() ?? current,
        };
    }

    if (sounding.Count == 0 || sounding.Contains(current, StringComparer.OrdinalIgnoreCase))
    {
        _outputCandidate = null;
        return current;
    }

    // Plays on the current output too, but sounds only on another one: move only if that lasts.
    var candidate = sounding[0];
    if (!string.Equals(candidate, _outputCandidate, StringComparison.OrdinalIgnoreCase))
    {
        _outputCandidate = candidate;
        _outputCandidateSince = now;
        return current;
    }

    if (now - _outputCandidateSince < OutputSettle)
    {
        return current;
    }

    _outputCandidate = null;
    return candidate;

    static List<string> Distinct(IEnumerable<string> ids) => ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
```

Which output does the meeting play on? An app may have streams open on two outputs at once (a ringtone or
notifications on the speakers, the call on the headset), so having a stream is not enough; making sound
(`SoundingOutputDeviceIds`) settles it:

| Situation | Choice |
|---|---|
| No current output yet, or the app **no longer plays** on the current one (the user picked another output in it) | One output: that one, at once. Several: the first one it makes sound on, else the current one (at the start null: the Windows default is recorded meanwhile, test `Playing_on_two_outputs_the_one_with_sound_is_chosen`). None: the current one. Test `Leaving_the_recorded_output_moves_at_once`. |
| The app still plays on the current output and sounds there too, or sounds nowhere | The current one. |
| The app still plays on the current output but sounds **only on another** | Kept until the same other output has sounded alone for `OutputSettle` (5 s) in a row; then the recording moves there. A short sound (a notification in a quiet moment of the call) does not move it (test `A_short_sound_on_another_output_does_not_move_the_recording`). |
| The app plays nowhere right now (nobody talks and it closed its stream) | The current one: the app will most likely come back to it. |

On `Ended` it is reset to null. All of this runs only with `Audio.FollowAppOutput` on: otherwise the source does not
read the outputs, every list is empty and `CurrentOutputDeviceId` stays null.

### The state machine as a diagram

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Waiting: relevant app seen (StartSeconds > 0)
    Idle --> Active: relevant app seen (StartSeconds = 0) / Started
    Waiting --> Idle: no relevant app (mic test)
    Waiting --> Active: held ≥ StartSeconds / Started
    Active --> Active: session app seen (update microphone and output)
    Active --> OthersOnly: only other relevant apps
    OthersOnly --> Active: session app back before grace
    OthersOnly --> Active: session app gone ≥ grace / Switched (new app)
    Active --> Released: no relevant app
    OthersOnly --> Released: no relevant app
    Released --> Active: session app back before grace
    Released --> OthersOnly: other app appears before grace
    Released --> Idle: free ≥ grace / Ended
```

`Waiting`, `OthersOnly` and `Released` are not stored as names; they are combinations of the fields above
(`_firstSeen` set; `_currentLastSeen` old; no relevant app in the snapshot).

### A timeline

With the defaults (`PollSeconds = 2`, `StartSeconds = 0`, `GraceSeconds = 20`), times *illustrative*:

| t (s) | Snapshot (relevant) | Event | Why |
|---|---|---|---|
| 0 | — | None | idle |
| 2 | chrome | **Started** (app chrome) | first relevant app |
| 4–60 | chrome | None | going on |
| 62 | chrome, MSTeams | None | Teams pre-join opens the mic; session app still there |
| 64 | MSTeams | None | chrome gone, but only 2 s ago |
| 66–80 | MSTeams | None | chrome last seen at 62, less than 20 s ago |
| 82 | MSTeams | **Switched** (app MSTeams) | chrome gone for 82 − 62 = 20 s while Teams holds the mic |
| 84–300 | MSTeams | None | |
| 302–318 | — | None | released, waiting for grace |
| 320 | — | **Ended** | free for 320 − 300 = 20 s |

This is the scenario of the test `Leaving_one_meeting_and_joining_another_starts_a_new_session`.

### How the engine reacts

The engine's loop ([`RecordingEngine.MicActivityLoopAsync`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs),
explained in [Pipeline](core-pipeline.md)):

```csharp
var change = tracker.Update(now, _micSource.GetActive());
if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
{
    _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
}

switch (change)
{
    case MicActivityEvent.Started:
        Log.Info(EngineEvents.SessionStarting(tracker.CurrentApp));
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.Ended:
        Log.Info("Microphone released. Ending session.");
        EndSession(discardIfShort: true);
        break;
    case MicActivityEvent.Switched:
        Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
        EndSession(discardIfShort: true);
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
        // A previous start failed (e.g. device busy): try again.
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.None:
        FollowDevices(tracker.CurrentDeviceId, AppOutput(tracker));
        break;
}

SampleTitle(now, tracker.CurrentUsage);
```

Points worth noticing:

- The tracker says "a meeting is active"; the **engine** decides whether to record. A start can be refused (paused,
  the user discarded this meeting, the device failed). The case `None when tracker.IsActive && _current is null`
  retries every 30 s. The same case is what starts a new session right after a sleep: the engine ended the
  meeting at the sleep, but the tracker still sees the app holding the microphone.
- A session that ended shorter than `MinSessionSeconds` (60 s) without screenshots is deleted (`discardIfShort`).
- The microphone and the output are followed only while nothing else happened in that poll (`FollowDevices` does
  nothing without a recorder, and ignores a device that is unknown or unchanged).
- `AppOutput(tracker)` is `tracker.CurrentOutputDeviceId` only with `Audio.FollowAppOutput` on (read on every
  poll), else null: the output is then never followed and the recorder keeps the Windows default.

---

## MeetingTitle

[`MeetingTitle.cs`](../../../../src/Earshot.Core/Detection/MeetingTitle.cs) — static, `partial` (for the
source-generated regular expressions). Introduced by commit `1a876cd` (2026-12-04), *"Name each transcript after its
meeting when the app shows the meeting's name"*.

### Constants and lists

| Member | Value | Purpose |
|---|---|---|
| `MaxLength` | 80 | A name longer than this is cut. |
| `MaxSlugLength` | 50 | Longest slug for file names. |
| `Browsers` | chrome, msedge, firefox, brave, opera, vivaldi, arc, iexplore | App names that are browsers: their windows show the **active tab's** title. |
| `Generic` | "Microsoft Teams", "Teams", "Chat", "Activity", "Atividade", "Calendar", "Calendário", ... "New tab", "Nova guia", "Untitled", "Sem título" | Names that are app sections or app names, never a meeting (in English and Portuguese). |
| `MeetingViews` | "Meeting compact view", "Compact meeting view" and two Portuguese forms | Labels of a Teams meeting view, followed by the meeting's name. |

The source-generated regular expressions (`[GeneratedRegex]` creates the matching code at compile time, which is
faster and works when trimmed):

| Regex | Pattern | Removes / detects |
|---|---|---|
| `AppSuffix` | `\s+[\|\-–—]\s+(Microsoft\s?Teams\|Teams\|Google Chrome\|Microsoft\s?Edge\|...\|Webex)\s*$` | A trailing "` | Microsoft Teams`", "` - Google Chrome`"... |
| `MeetPrefix` | `^Meet\s*[-–—:]\s*` | Google Meet's "`Meet - `" prefix |
| `MeetCode` | `^[a-z]{3}-[a-z]{4}-[a-z]{3}$` | A Meet code like `abc-defg-hij` (not a name) |
| `UnreadCount` | `^\(\d+\)\s*` | An unread counter "`(2) `" |
| `BrowserTabCount` | `\s+and\s+\d+\s+other\s+(tabs?\|pages?)\s*$` and the Portuguese form | Edge's "` and 2 other pages`" |

### `FromWindowTitle(app, windowTitle)` step by step

```csharp
if (string.IsNullOrWhiteSpace(windowTitle)) return null;

var title = Normalize(windowTitle);
var isBrowser = Browsers.Any(b => string.Equals(app, b, StringComparison.OrdinalIgnoreCase));
if (isBrowser)
{
    var isMeeting = MeetPrefix().IsMatch(title) ||
                    title.Contains("Microsoft Teams", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("Zoom", StringComparison.OrdinalIgnoreCase);
    if (!isMeeting)
    {
        return null; // any other tab (mail, docs...) says nothing about the meeting
    }
}
```

1. **Normalize**: drop invisible characters (zero-width spaces `U+200B`–`U+200F`, `U+2060`, the BOM `U+FEFF`) and
   turn every kind of whitespace into a plain space. The comment explains: *"Edge writes "Microsoft​ Edge" with a
   zero-width space"*; without this, the suffix regex would not match.
2. **Browsers**: a browser window's title is the title of its **active tab**. While you are in a Meet call you may
   be looking at your mail. Only tabs that look like a meeting count: Google Meet ("Meet - ..."), Teams on the web,
   or Zoom on the web. "Inbox (3) - Gmail - Google Chrome" gives nothing.

```csharp
// Strip "... | Microsoft Teams", "... - Google Chrome" and the like, possibly several.
for (var previous = ""; previous != title;)
{
    previous = title;
    title = AppSuffix().Replace(title, "").Trim();
    title = BrowserTabCount().Replace(title, "").Trim();
}

title = MeetPrefix().Replace(title, "").Trim();
title = UnreadCount().Replace(title, "").Trim();
```

3. **Strip suffixes until nothing changes**: "Kickoff do projeto | Microsoft Teams - Google Chrome" loses
   "- Google Chrome" in the first round and "| Microsoft Teams" in the second. Then the Meet prefix and an unread
   counter.

```csharp
// Teams joins parts with " | ". A section first ("Chat | Ana Silva", "Calendar | Calendar") is the main
// window showing a chat or a page, not a meeting; a meeting view first is followed by the meeting's name.
var parts = title.Split(" | ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
if (parts.Count > 1 && MeetingViews.Contains(parts[0]))
{
    parts.RemoveAt(0);
}

var part = parts.FirstOrDefault();
if (part is null || Generic.Contains(part) || MeetingViews.Contains(part) || MeetCode().IsMatch(part) || part.Length < 3)
{
    return null;
}

return part.Length <= MaxLength ? part : part[..MaxLength].TrimEnd();
```

4. **Only the first part counts.** Teams' main window says "Chat | Ana Silva | Microsoft Teams" when it shows a chat.
   The first part, "Chat", is generic → null. **That is why chats are rejected**: the person's name is the second
   part, and the second part is never looked at. A meeting window says "Sprint Review | Microsoft Teams" (first part
   = the meeting) or "Meeting compact view | Sprint Review | Microsoft Teams" (the view label is skipped).
5. Reject generic names, view labels, Meet codes and anything shorter than 3 characters. Cut at 80 characters.

| Window title | App | Result |
|---|---|---|
| `Sprint Review \| Microsoft Teams` | ms-teams | `Sprint Review` |
| `(2) Daily do time \| Microsoft Teams` | ms-teams | `Daily do time` |
| `Chat \| Ana Silva \| Microsoft Teams` | ms-teams | null (a chat) |
| `Calendar \| Calendar \| Microsoft Teams` | ms-teams | null (an app page) |
| `Meeting compact view \| Sprint Review \| Microsoft Teams` | ms-teams | `Sprint Review` |
| `Meet - Planejamento Q1 - Google Chrome` | chrome | `Planejamento Q1` |
| `Meet – abc-defg-hij - Google Chrome` | chrome | null (a code) |
| `Inbox (3) - Gmail - Google Chrome` | chrome | null (not a meeting tab) |
| `Meet - Revisão do contrato and 2 other pages - Microsoft​ Edge` | msedge | `Revisão do contrato` |
| `Zoom Meeting` | Zoom | null (generic) |

(All from the test `Reads_the_meeting_name_from_a_window_title`.)

### `MostSeen(titles)` and `Slug(title)`

```csharp
public static string? MostSeen(IEnumerable<string> titles) =>
    titles.Select((t, i) => (t, i))
        .GroupBy(x => x.t, StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(g => g.Count())
        .ThenBy(g => g.Min(x => x.i))
        .Select(g => g.First().t)
        .FirstOrDefault();
```

The name seen most often, ignoring case; on a tie, the one seen **first** (`Min(x => x.i)` is the index of the
group's first appearance). The spelling returned is the first one seen in that group.

`Slug` turns a name into a file-name-safe piece: "Reunião de Alinhamento: Q1" → `reuniao-de-alinhamento-q1`.

```csharp
foreach (var c in title.Normalize(NormalizationForm.FormD))
{
    if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;

    if (char.IsAsciiLetterOrDigit(c))
    {
        builder.Append(char.ToLowerInvariant(c));
    }
    else if (builder.Length > 0 && builder[^1] != '-')
    {
        builder.Append('-');
    }
}

var slug = builder.ToString().Trim('-');
if (slug.Length > MaxSlugLength)
{
    slug = slug[..MaxSlugLength];
    var cut = slug.LastIndexOf('-');
    slug = (cut > 20 ? slug[..cut] : slug).Trim('-');
}
```

- `Normalize(FormD)` splits "ã" into "a" + a combining tilde (a *non-spacing mark*), which is then dropped: accents
  disappear. (More in [Text normalization and search](../08-concepts/text-normalization-and-search.md).)
- Only ASCII letters and digits are kept, lowercased; any run of other characters becomes one `-`.
- Longer than 50: cut at 50, then back to the last `-` if that keeps more than 20 characters, so a word is not cut
  in half (test `Long_titles_are_cut_at_a_word`).

`FileNameTemplate.Render` calls `Slug` for the `{title}` token, and drops the token with its separator when the
slug is empty: `{time:HHmm}-{app}-{title}` gives `1400-ms-teams-sprint-review` or just `1400-ms-teams`.

## IMeetingTitleSource and WindowTitleSource

[`WindowTitleSource.cs`](../../../../src/Earshot.Core/Detection/WindowTitleSource.cs)

```csharp
public interface IMeetingTitleSource
{
    IReadOnlyList<string> WindowTitles(MicUsage app);
}
```

The interface lets tests supply fake titles (`FakeTitles` in `MeetingTitleSamplerTests`).

```csharp
public IReadOnlyList<string> WindowTitles(MicUsage app)
{
    var titles = new List<string>();
    var paths = new Dictionary<uint, string?>();
    EnumWindows((window, _) =>
    {
        if (!IsWindowVisible(window)) return true;

        var length = GetWindowTextLength(window);
        if (length == 0) return true;

        GetWindowThreadProcessId(window, out var processId);
        if (!paths.TryGetValue(processId, out var path))
        {
            path = AudioSessionMicUsageSource.GetExecutablePath((int)processId);
            paths[processId] = path;
        }

        if (path is not null && Belongs(app, path))
        {
            var text = new StringBuilder(length + 1);
            if (GetWindowText(window, text, text.Capacity) > 0)
            {
                titles.Add(text.ToString());
            }
        }

        return true;
    }, IntPtr.Zero);
    return titles;
}
```

- `EnumWindows` calls a callback once per **top-level window** of the desktop. Returning `true` means "continue".
  The callback is a C# lambda converted to a native function pointer for the duration of the call
  ([P/Invoke](../08-concepts/p-invoke.md)).
- Invisible windows and windows without a title are skipped.
- `GetWindowThreadProcessId` gives the window's process; its executable path is looked up once per process
  (`paths` cache), with the same limited-access call as the session source.
- `GetWindowText` with a buffer of `length + 1` (room for the terminating null).

```csharp
internal static bool Belongs(MicUsage app, string processPath) =>
    app.ExecutablePath is { } executable
        ? string.Equals(executable, processPath, StringComparison.OrdinalIgnoreCase)
        : string.Equals(Path.GetFileNameWithoutExtension(processPath), app.AppName, StringComparison.OrdinalIgnoreCase);
```

A desktop app owns a window when the paths are equal. A packaged app (no path) owns it when the executable's name
equals the app name (`MSTeams` ↔ `MSTeams.exe`).

> 💡 **Why the WebView2 walk matters here too.** For new Teams, the session source reports the **owner**
> `ms-teams.exe`, not the `msedgewebview2.exe` child that captures. The meeting windows belong to `ms-teams.exe`, so
> `Belongs` finds them.

## MeetingTitleSampler

[`Pipeline/MeetingTitleSampler.cs`](../../../../src/Earshot.Core/Pipeline/MeetingTitleSampler.cs) — `internal`,
created once by the engine with its `IMeetingTitleSource` (null when the engine has none, as in most tests).
Extracted from the engine by commit `75483ef` ("the meeting name read by a sampler").

```csharp
internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

private readonly List<string> _samples = [];
private DateTimeOffset _last = DateTimeOffset.MinValue;

public void Reset()
{
    _samples.Clear();
    _last = DateTimeOffset.MinValue;
}

public IReadOnlyList<string>? Read(DateTimeOffset now, MicUsage? app)
{
    if (source is null || app is null || now - _last < Interval) return null;

    _last = now;
    IReadOnlyList<string> windows;
    try
    {
        windows = source.WindowTitles(app);
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ExternalException)
    {
        return null;
    }

    return windows.Select(w => MeetingTitle.FromWindowTitle(app.AppName, w)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

public string? Add(IReadOnlyList<string> titles)
{
    _samples.AddRange(titles);
    return MeetingTitle.MostSeen(_samples);
}
```

- `Read` throttles to once every 10 seconds, reads the app's windows, converts each title, keeps the non-null
  names, each name once per reading. Errors from Win32 give null ("could not read").
- `Add` accumulates every reading of the meeting and returns the most-seen name.
- `Reset` (called by `StartSession` for every new meeting) forgets the previous meeting and makes the next `Read`
  happen at once (test `A_new_meeting_reads_the_windows_again_at_once`).

Why "most seen" and not "last seen"? Window titles change during a meeting: a chat opens on top, a slide deck is
shared, the window is renamed. The class comment: *"keeps the name seen most often (window titles change: a chat
opens, a slide is shared)"*. The commit `1a876cd` was "tested for real with a window titled 'Revisão do contrato |
Microsoft Teams' holding the microphone (renamed to a chat midway)": the transcript kept the meeting's name.

The engine's `SampleTitle` stores the best name in `session.Title` (and saves `session.json`) only when it changes.

---

## What if...?

| Situation | What happens | Where |
|---|---|---|
| You test your microphone for 3 s in Teams' settings | With `StartSeconds = 0`: a session starts and lasts < 60 s, so it is deleted at the end (`MinSessionSeconds`). With `StartSeconds = 6`: nothing starts. | `Update`, `RecordingEngine.Finish` |
| You mute in a meeting app that releases the microphone when muted | The session stays active for `GraceSeconds` (20 s). Unmute within that time and nothing changes; stay muted longer and the meeting ends (and a new one starts when you unmute). | `Update` ending branch |
| A dictation tool (Handy, Typeless) opens the microphone | Ignored by default (`IgnoredApps` contains `handy`, `typeless`, `SpeechUXWiz`, `WindowsSoundRecorder`, `VoiceRecorder`, `earshot`). | `IsRelevant` |
| A Steam game with voice chat | Recorded, unless you add `steam` to `IgnoredApps` (the README recommends it); the session source reads the path with limited access, so even protected games are matched. | `Describe`, `Matches` |
| Two apps hold the microphone when a session starts | The first in the list wins (session-source apps first, then registry-only ones). | `Follow` |
| You leave a Meet call in Chrome and join Teams | After `GraceSeconds` with only Teams: `Switched`, two transcripts. | `Update` switch branch |
| The meeting app moves to another microphone | `CurrentDeviceId` changes → the engine calls `SwitchMicrophone`. | `Update`, `FollowDevices` |
| The meeting app switches to another output (speakers → headset) | Only with `Audio.FollowAppOutput` on: its session appears on the new output → `CurrentOutputDeviceId` changes → the engine calls `SwitchOutput`. Playing on two outputs (a ringtone, notifications) keeps the current one unless the app sounds only on the other for `OutputSettle` (5 s); playing nowhere keeps the last one. Off (the default): the outputs are not read, and the recorder stays on the Windows default output. | `WithOutputs`, `PickOutput`, `FollowDevices` |
| The process exits between session enumeration and `Describe` | `ArgumentException` → that session is skipped this poll. | `Describe` |
| A process's path cannot be read even with limited access | Name falls back to `ProcessName + ".exe"`, without folder: path-based ignore rules (`steam` in the folder) cannot match. | `Describe` |
| The audio service is restarting (COM errors) | Logged at most once per 10 minutes; the snapshot is empty for that poll (counted as "released"). | `LogThrottled` |
| The registry key does not exist | Empty list. | `RegistryMicUsageSource.GetActive` |
| Earshot itself records | Its sessions are skipped (own process id, own executable, `earshot` pattern). | three places |
| The meeting is in a browser and you switch to your mail tab | The window title is now the mail tab's: no name from that sample; the most-seen name survives. | `FromWindowTitle`, `MostSeen` |
| Paused / meeting discarded | The tracker keeps tracking; the engine refuses to start. After `Ended` or `Switched`, the discard flag is cleared. | engine loop |
| `IgnoredApps` changed in `config.json` while running | Applied at the next poll via `Configure`. `PollSeconds` and `Mode` need a restart. | `MicActivityLoopAsync` |

## Settings that affect this module

| Key | Default | Validation | Effect | Live? |
|---|---|---|---|---|
| `Trigger.Mode` | `MicActivity` | enum | `Continuous` skips detection entirely (records in chunks). | Restart only |
| `Trigger.PollSeconds` | 2 | 1–60 | How often the sources are read (the `PeriodicTimer` period). | Restart only |
| `Trigger.StartSeconds` | 0 | 0–600 | Start delay; the first seconds of a meeting are not recorded. | Next session |
| `Trigger.GraceSeconds` | 20 | 0–600 | Release time before `Ended`; absence of the session app before `Switched`. | Next poll |
| `Trigger.CutAfterRelease` | false | — | `Ended` ends the meeting at `ReleasedAt` instead of now. | Next poll |
| `Trigger.MinSessionSeconds` | 60 | ≥ 0 | Shorter sessions without screenshots are deleted (engine). | Next session end |
| `Trigger.IgnoredApps` | `earshot, handy, typeless, SpeechUXWiz, WindowsSoundRecorder, VoiceRecorder` | — | Word-start patterns on app name or key. | Next poll |
| `Trigger.OnlyApps` | empty | — | When set, only these apps start sessions. | Next poll |
| `Audio.MicDevice` | empty | — | When set, the detected `DeviceId` is ignored by the recorder. | Next meeting |
| `Audio.SystemDevice` | empty | — | When set, the outputs are not read (`readOutputs` is false) and the recorder keeps the pinned output. | Next meeting |
| `Audio.FollowAppOutput` | `false` | — | On: the source reads the outputs (`OutputDeviceIds`, `SoundingOutputDeviceIds`), the tracker picks one and the engine records and follows it (`AppOutput`). Off: none of it; the Windows default output is recorded. Also needs `Audio.CaptureSystemAudio`. | Next poll |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | tokens | Where the meeting name goes. | Next transcript |

> ⚠️ **Watch out.** The XML comments of `IgnoredApps` and `OnlyApps` in `EarshotOptions.cs` still say
> "substring match"; since commit `e4925b2` the match is at the **start of a word**, as the README says.

## Tests

| Test class / method | File | What it proves |
|---|---|---|
| `MicUsageTests.Derives_friendly_names` | [`Detection/DetectionTests.cs`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs) | `MSTeams_8wekyb3d8bbwe` → MSTeams, `5319275A.WhatsAppDesktop_...` → WhatsAppDesktop, `...#chrome.exe` → chrome. |
| `MicUsageTests.Non_packaged_keys_map_to_executable_paths` | same | `#` ↔ `\`; packaged apps have no path. |
| `MicUsageTests.In_use_only_when_started_and_not_stopped` | same | The registry rule `start > 0 && stop == 0`. |
| `MicUsageSourceTests.Composite_merges_sources_without_duplicates` | same | `chrome` from two sources (different paths, case) counts once. |
| `MicUsageSourceTests.Describes_a_running_process_by_its_executable`, `Unknown_process_ids_are_skipped`, `Resolves_executable_path_with_limited_access` | same | `Describe` / `GetExecutablePath` on the test process itself and on a non-existent id. |
| `MicUsageSourceTests.Finds_the_parent_process`, `A_child_process_leads_back_to_its_parent` | same | `NtQueryInformationProcess` gives the real parent of a `cmd.exe` child; `FindOwnerApp` returns the test runner's path. |
| `MicUsageSourceTests.Recognizes_generic_webview_hosts`, `A_desktop_app_is_known_by_its_executable_path` | same | `msedgewebview2.exe` is a host; `FromExecutablePath` equals `FromRegistryKey` with `#`. |
| `MicUsageSourceTests.Audio_session_enumeration_does_not_throw` | same | The real WASAPI enumeration works on the machine (empty list allowed). |
| `MicUsageSourceTests.Outputs_are_matched_to_the_capturing_app_by_executable` | same | `WithOutputs`: another Teams process playing on the headphones (and a monitor) gives Teams those outputs, without duplicates (case ignored), and only the headphones, where it makes sound, as `SoundingOutputDeviceIds`; a music player's output goes to nobody; Zoom, which plays nowhere, keeps an empty list; each process is described at most once. |
| `MicActivityTrackerTests` (20 tests) | same | Start/end with grace; short drops; ignored apps; own process; `OnlyApps`; device remembered and followed; output remembered and followed (`Remembers_the_output_of_the_triggering_app`, `Follows_the_triggering_app_to_another_output`: another app's output, a ringtone on two outputs and a moment playing nowhere do not move it); playing on two outputs, the one with sound is chosen, null until then (`Playing_on_two_outputs_the_one_with_sound_is_chosen`); a short sound on another output does not move it, `OutputSettle` of sound only there does (`A_short_sound_on_another_output_does_not_move_the_recording`); leaving the recorded output moves at once (`Leaving_the_recorded_output_moves_at_once`); zero grace; start delay (and changed live, and mic test shorter than it); `steam` vs Teams; word-start table; switching between meetings; a short drop while another app holds the mic does not switch. |
| `MeetingTitleTests` | same | The window-title table above; slugs (accents, spaces, `???`, null); long titles cut at a word; most-seen; `Belongs`. |
| `MeetingTitleSamplerTests` (4 tests) | [`Pipeline/MeetingTitleSamplerTests.cs`](../../../../tests/Earshot.Tests/Pipeline/MeetingTitleSamplerTests.cs) | 10-second throttle; null without source/app/readable windows (a `Win32Exception(5)` = access denied); most-seen kept until `Reset`; `Reset` reads again at once. |
| `RecordingEngineLifecycleTests.Switching_from_one_meeting_app_to_another_writes_two_transcripts` | [`Pipeline/RecordingEngineLifecycleTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineLifecycleTests.cs) | `Switched` end to end through the engine. |
| `RecordingEngineMicrophoneTests` | [`Pipeline/RecordingEngineMicrophoneTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineMicrophoneTests.cs) | The detected microphone (and, with `Audio.FollowAppOutput` on, output) reach the recorder, and a change of either becomes `SwitchMicrophone` / `SwitchOutput` in the same session. With the option off the output stays null and is never switched (`By_default_the_other_participants_come_from_the_Windows_default_output_as_always`). |

## Self-check

1. Why does Earshot prefer audio sessions over the registry, and why does it still read the registry?
   <details><summary>Answer</summary>Sessions work on every Windows 10/11 build and for every kind of app, and
   they tell which microphone the app uses. The registry's timestamps are not maintained on some builds, but it
   is a second opinion: the composite source takes the union.</details>
2. New Teams captures from an `msedgewebview2.exe` process. How does Earshot end up with "ms-teams"?
   <details><summary>Answer</summary>`Describe` sees a generic host and calls `FindOwnerApp`, which walks the
   parent chain with `NtQueryInformationProcess` (up to 8 levels) until an executable that is not
   `msedgewebview2.exe`.</details>
3. With `IgnoredApps = ["steam"]`, is `C:\Program Files\WindowsApps\MSTeams_...\ms-teams.exe` ignored? Why?
   <details><summary>Answer</summary>No. In `MSTeams` the `S` of "steam" follows an uppercase `M` and is followed by
   an uppercase `T`: not a word start. In `ms-teams.exe`, "steam" does not occur. Only word starts match.</details>
4. `GraceSeconds = 20`. Chrome started the session and is last seen at t = 100 s; from then on only Teams holds
   the mic. What happens at the polls of t = 110 s and t = 120 s?
   <details><summary>Answer</summary>At 110 s: `None` (Chrome gone only 10 s, it may be a mic drop). At 120 s:
   `Switched` — 120 − 100 = 20 s ≥ grace; the engine ends Chrome's session and starts a new one for Teams.</details>
5. Why does `MeetingTitle` look only at the first `" | "` part of a Teams title?
   <details><summary>Answer</summary>Teams puts the page first: a chat window is "Chat | Ana Silva | Microsoft
   Teams". Looking at the first part rejects the chat ("Chat" is generic) without ever taking the person's name
   as a meeting name.</details>
6. In a browser, which tabs can name a meeting?
   <details><summary>Answer</summary>Only titles with Google Meet's "Meet - " prefix, or containing "Microsoft
   Teams" or "Zoom". Any other tab (mail, documents) gives null.</details>
7. Why is `MicActivityTracker` given `now` instead of reading `DateTimeOffset.Now`?
   <details><summary>Answer</summary>So it is pure logic: tests pass any time they want and play minutes of
   scenario instantly, and the engine passes its `TimeProvider`'s time (which tests can also fake, e.g. to
   simulate a sleep).</details>
