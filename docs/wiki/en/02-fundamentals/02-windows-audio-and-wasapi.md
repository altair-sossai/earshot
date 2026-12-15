# Windows audio and WASAPI

[← Digital audio](01-digital-audio.md) · [Home](../README.md) · Next: [Speech recognition with Whisper →](03-speech-recognition-with-whisper.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

Earshot depends on Windows for two things: **knowing** that a meeting app uses the microphone, and **recording**
the microphone and what the speakers play. Both go through Windows' *Core Audio* APIs. This page explains them from
zero — the audio stack, endpoints, roles, WASAPI shared mode, loopback, audio sessions, the privacy consent store,
device notifications — and NAudio, the .NET library Earshot uses to reach them. Each section ends with
**In Earshot**. The module pages [Detection](../03-modules/core-detection.md) and [Audio](../03-modules/core-audio.md)
have the code line by line.

> 📖 **From scratch:** [Digital audio](01-digital-audio.md) first (samples, rates, formats). Concept pages:
> [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md), [COM interop](../08-concepts/com-interop.md),
> [Windows registry](../08-concepts/windows-registry.md).

## 1. The Windows audio stack

Since Windows Vista, all audio of normal applications goes through one path:

```mermaid
flowchart TB
    subgraph Apps["Applications (user mode)"]
        T["Teams / Chrome / Zoom"]
        E["Earshot (NAudio)"]
    end
    subgraph APIs["Audio APIs"]
        H["Higher level: MME (waveIn/waveOut), DirectSound,<br/>Media Foundation, XAudio2..."]
        W["WASAPI + MMDevice API<br/>(Core Audio)"]
    end
    AE["Audio engine<br/>(audiodg.exe: mixes, converts formats, applies effects)"]
    D["Audio driver (kernel mode)"]
    HW["Hardware: sound card, USB / Bluetooth headset"]
    T --> H --> W
    T --> W
    E --> W
    W --> AE --> D --> HW
```

- **Core Audio** is the family of low-level COM APIs: the **MMDevice API** (find devices), **WASAPI** (Windows
  Audio Session API: open streams, read and write samples, manage sessions), plus endpoint volume and device
  topology.
- The older and higher-level APIs (MME, DirectSound, Media Foundation's audio, XAudio2) are built **on top of**
  WASAPI. Whatever API a meeting app uses, its stream ends up as a WASAPI stream — which is why Earshot can see
  every app the same way.
- The **audio engine** runs in a separate process (`audiodg.exe`, "Windows Audio Device Graph Isolation"). It mixes
  the streams of all applications for each output, converts formats, and applies effects (echo cancellation,
  "enhancements").
- The **Windows Audio** service (`Audiosrv`) manages it all. If it restarts, every open stream breaks.

All these APIs are **COM** interfaces (Component Object Model, Windows' binary object model). A .NET program reaches
them through COM interop — see [COM interop](../08-concepts/com-interop.md).

## 2. Endpoints: render and capture

An **audio endpoint** is a device as the user sees it: "Speakers (Realtek Audio)", "Headset Microphone (Jabra)".
One physical headset gives two endpoints: a **render** endpoint (it plays: headphones) and a **capture** endpoint (it
records: the microphone).

| Term | Meaning | NAudio |
|---|---|---|
| Data flow *render* | An output: speakers, headphones, HDMI | `DataFlow.Render` |
| Data flow *capture* | An input: microphone, line in | `DataFlow.Capture` |
| Endpoint id | A stable string identifying the endpoint, e.g. `{0.0.1.00000000}.{a GUID}` (render ids start `{0.0.0...`, capture ids `{0.0.1...`) | `MMDevice.ID` |
| Friendly name | What Settings shows: "Headset Microphone (Jabra Evolve2 65)" (*illustrative*) | `MMDevice.FriendlyName` |
| State | Active, disabled, not present, unplugged | `DeviceState` |

You find endpoints with the `IMMDeviceEnumerator` COM object: enumerate them by flow and state, get one by id, or ask
for the default.

**In Earshot:** [`AudioDevices`](../03-modules/core-audio.md#audiodevices) wraps this. `List()` enumerates the
active capture and render endpoints (for `earshot devices`, the setup wizard and the app's microphone list);
`Find(selector, input)` returns one by exact id, by part of its friendly name, or the default. The setting
`Audio.MicDevice` accepts an id or part of a name because of that.

## 3. Default devices and roles

Windows does not have one "default microphone"; it has one per **role**:

| Role | Meant for | Set in Sound settings by |
|---|---|---|
| `eConsole` | Games, system sounds, general use | "Set as Default Device" |
| `eMultimedia` | Music, movies | "Set as Default Device" (same as console) |
| `eCommunications` | Voice chat, calls | "Set as Default Communication Device" |

So you can have the speakers as default device and the headset as default **communication** device. Teams, Zoom and
the like use the communications device by default; a media player uses the multimedia one.

**In Earshot:** the recorder uses the microphone the meeting app itself uses, as Detection sees it in its sessions
(and, with `Audio.FollowAppOutput` on, the output it plays on). When those are unknown (or the option is off, for the
output) and nobody chose a device, the microphone is the default **communications** capture device (where a meeting
app most likely speaks) and the loopback is taken from the default **multimedia** render device (where the app's
sound most likely plays). `AudioDevices.List` marks "default" with those same roles, and
`DualTrackRecorder.OnDefaultDeviceChanged` reacts only to changes of those two roles:

```csharp
// The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
```

## 4. WASAPI: shared mode, exclusive mode, the mix format

To read or write samples, an app activates an `IAudioClient` on an endpoint and initializes it in one of two modes:

- **Shared mode**: the audio engine sits between the app and the device. Many apps can use the same microphone or
  speakers at once. The stream format is the engine's **mix format** for that endpoint — typically 32-bit float at
  48 kHz stereo (*illustrative*; it depends on the device and its settings).
- **Exclusive mode**: one app owns the device and talks to it in the device's native format. Lower latency, but
  nobody else can use the device meanwhile.

Then, for **capture**, the app gets an `IAudioCaptureClient` and reads packets from a buffer. Two ways to know when
there is data:

- **Event-driven**: Windows signals an event each time a period of data is ready; the app's thread waits on it.
- **Polling (timer-driven)**: the app wakes up on its own schedule and reads what is there.

**In Earshot:** every capture is **shared mode**, so Earshot records the microphone **at the same time as** the
meeting app without disturbing it (exclusive mode would take the microphone away from Teams). The microphone uses
NAudio's `WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100)`: event-driven, 100 ms of
buffer. The format received is the mix format, which is why Earshot must convert every buffer to 16 kHz mono
([`SampleConverter`](../03-modules/core-audio.md#sampleconverter), [`TrackWriter`](../03-modules/core-audio.md#trackwriter)).
The capture logs it: `Capturing Me from 'Headset Microphone (...)' (48000 Hz, 2 ch).` (*illustrative values*).

## 5. Loopback capture: recording what the speakers play

WASAPI has a special mode: open a **render** endpoint in shared mode with the flag
`AUDCLNT_STREAMFLAGS_LOOPBACK`, and you **capture** the audio engine's final mix for that output — exactly what the
speakers or headphones are playing, all apps together.

```mermaid
flowchart LR
    T[Teams: other voices] --> MIX
    S[Spotify] --> MIX
    N[Notification sounds] --> MIX
    MIX["Audio engine mix<br/>for 'Headphones'"] --> HP[Headphones]
    MIX -->|loopback copy| E[Earshot: others.wav]
```

Properties worth knowing:

- It is the **mix**: you get the meeting **plus** any other sound playing on that output. Windows 10 and 11 also
  offer a *process loopback* (capture only one process tree's audio); Earshot does not use it.
- It is **after** volume: muting the output or turning the volume down affects what is captured on most devices
  (*depends on the driver*).
- **When nothing plays, no data arrives.** No packets, no events: the stream is just quiet. A recorder that only
  writes what it receives produces a file shorter than the meeting.
- It follows **one** endpoint. If Windows switches the default output to a Bluetooth headset, a loopback opened on
  the speakers now records silence.

**In Earshot:** `others.wav` is a loopback of the default multimedia output (or of `Audio.SystemDevice`), or, with
`Audio.FollowAppOutput` on, of the output the meeting app plays on (the default while that is unknown). The two
problems above have explicit answers in `DualTrackRecorder` (commit `0d850aa` for the default output):

| Problem | Answer |
|---|---|
| No data while silent | A timer pads `others.wav` with zeros every 2 s; `TrackWriter.Write` fills any gap over 300 ms before appending ([Digital audio § 9](01-digital-audio.md#9-clocks-and-drift)). |
| The meeting app moves to another output mid-meeting (`Audio.FollowAppOutput` on) | Detection sees its session on the new output at the next poll; the engine calls `SwitchOutput` and the loopback moves there. |
| Default output changes mid-meeting (option off, or app's output unknown) | The recorder listens for default-device changes and moves the loopback to the new output. |
| No output device / loopback fails | The meeting is recorded with the microphone only ("tolerate missing loopback", commit `73aeb10`). |

> 💡 **Analogy.** Loopback is a recording cable plugged into the speaker jack *inside* the computer. You get what
> goes to the speakers, all of it, mixed. Where the analogy stops: a real cable carries silence as a flat signal;
> loopback carries *nothing at all* while silent, so the recorder must invent the silence itself.

## 6. Audio sessions: what the volume mixer shows

Every stream an app opens belongs to an **audio session**. Usually there is one session per process per endpoint.
Sessions are what the Windows **volume mixer** lists ("Teams", "Chrome", "System sounds"), each with its own volume
slider. Capture endpoints have sessions too: one per app capturing from that microphone.

Each session has:

| Property | Interface / method | Meaning |
|---|---|---|
| State | `IAudioSessionControl::GetState` | **Inactive** (stream exists but is not running), **Active** (at least one stream running), **Expired** |
| Process | `IAudioSessionControl2::GetProcessId` | The owning process id (0 for some cross-process sessions) |
| System sounds | `IAudioSessionControl2::IsSystemSoundsSession` | The special session for Windows sounds |
| Display name, icon | `GetDisplayName`, `GetIconPath` | What the mixer shows |

To list them: activate `IAudioSessionManager2` on an endpoint, call `GetSessionEnumerator`, and walk the
`IAudioSessionEnumerator`.

> 🔎 **Inside: why "Active" is the right signal.** A meeting app often opens the microphone stream when it starts
> (to show the input level in its settings) but runs it only during a call, or the other way round keeps it open
> but stopped between calls. *Active* means the stream is running **now**. A capture session in state Active on a
> microphone means "this process is recording from this microphone at this moment" — exactly "a meeting is going on
> in this app".

**In Earshot:** [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) does this
every `PollSeconds` (2 s by default): for **every active capture endpoint**, refresh the session list, keep sessions
in state *Active* that are not system sounds and not Earshot's own process, and turn each process id into an app name
and executable path. It also records **which endpoint** the session is on: that is how Earshot learns which
microphone the meeting app uses, and records that one (commit `73aeb10`). New Teams and WhatsApp capture from a
`msedgewebview2.exe` child process; Earshot walks up the parent processes to name the real app (commit `012a9de`).

## 7. The privacy consent store

Windows 10 and 11 show a microphone icon in the taskbar while an app uses the microphone, and Settings → Privacy →
Microphone lists "recently used" apps. The data behind that lives in the registry, under the current user's hive:

```
HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone
├── <PackageFamilyName>\          one subkey per Store (MSIX) app, e.g. MSTeams_8wekyb3d8bbwe
│     LastUsedTimeStart (QWORD)
│     LastUsedTimeStop  (QWORD)   0 while the app is using the microphone
└── NonPackaged\
      └── C:#Program Files#...#app.exe\   one subkey per desktop app: its path with '\' written as '#'
            LastUsedTimeStart, LastUsedTimeStop
```

The times are `FILETIME` values (100-nanosecond intervals since 1 January 1601 UTC). An app is using the microphone
while it has a start time and its stop time is 0. (Each subkey also has a `Value` of `Allow` or `Deny`, the consent
itself; Earshot does not read it.) Registry basics: [Windows registry](../08-concepts/windows-registry.md).

**In Earshot:** [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) reads these keys
and applies the rule `start > 0 && stop == 0`. It cannot tell which microphone. It runs together with the session
source in a `CompositeMicUsageSource`, because, as the code comment says, the registry's "usage timestamps are not
maintained on some builds". The registry key format (`C:#Program Files#...`) is also the identity format Earshot
uses for every app (`MicUsage.Key`), whichever source found it.

> 🧪 **Try it.** List the apps Windows currently considers to be using your microphone (read-only):
>
> ```powershell
> $root = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
> Get-ChildItem $root -Recurse | ForEach-Object {
>     $p = Get-ItemProperty $_.PSPath
>     if ($p.LastUsedTimeStart -gt 0 -and $p.LastUsedTimeStop -eq 0) { "IN USE: $($_.PSChildName)" }
> }
> ```
>
> Run it, then open Windows' Voice Recorder (or join a test call) and run it again.

## 8. Device change notifications

Devices change while a program runs: a USB headset is plugged in, Bluetooth connects, the user picks another
default. A program learns about it by registering an `IMMNotificationClient` with
`IMMDeviceEnumerator::RegisterEndpointNotificationCallback`. Windows then calls its methods:

| Callback | When |
|---|---|
| `OnDefaultDeviceChanged(flow, role, id)` | A default changed — **once per role** (so up to three calls for one change) |
| `OnDeviceAdded` / `OnDeviceRemoved` | An endpoint appeared / disappeared |
| `OnDeviceStateChanged` | An endpoint became active, disabled, unplugged... |
| `OnPropertyValueChanged` | A property (name, format...) changed |

The callbacks run on a Windows audio thread. Microsoft's documentation asks that they return quickly and not wait on
locks — blocking them can stall the audio system.

Separately, a running capture whose device disappears simply **stops**: NAudio raises `RecordingStopped` with the
error.

**In Earshot:** `DualTrackRecorder.WatchDefaultDevices` registers through NAudio (`CreateNotificationClient`) and
handles only `DefaultDeviceChanged`, only for the two roles it uses, and only for tracks that follow the default. The
handler reads its state under a lock and hands the actual switch to `Task.Run` — "never block it". A stopped capture is
restarted by `CaptureTrack.HandleStopped` after 1 s, within a budget of 20 restarts in a row
([`RestartBudget`](../03-modules/core-audio.md#restartbudget)). The **meeting app's** microphone and output changes
are not Windows events at all: Detection sees the app's session on another endpoint at the next poll, and the engine
calls `SwitchMicrophone` or (with `Audio.FollowAppOutput` on) `SwitchOutput`. The diagram below is the case of a
loopback that follows the default (the option off, the default, or the app's output unknown).

```mermaid
sequenceDiagram
    participant U as User
    participant Win as Windows
    participant R as DualTrackRecorder
    participant S as CaptureTrack (Others)
    U->>Win: connects a Bluetooth headset
    Win->>R: OnDefaultDeviceChanged(Render, Console, id)
    R-->>R: role is not Multimedia: ignored
    Win->>R: OnDefaultDeviceChanged(Render, Multimedia, id)
    R->>S: Task.Run(SwitchTo(null))
    S->>S: Find default → new device, already capturing it? no
    S->>S: dispose old loopback, start new one, same file and clock
    Win->>R: OnDefaultDeviceChanged(Render, Multimedia, id) again
    R->>S: Task.Run(SwitchTo(null))
    S->>S: already capturing it → return
```

## 9. NAudio

[NAudio](https://github.com/naudio/NAudio) is an open-source .NET audio library. Earshot uses version **3.3.0**, two
packages (see `Directory.Packages.props`):

- **NAudio.Core**: formats (`WaveFormat`, `WaveFormatExtensible`), WAV reading and writing (`WaveFileReader`,
  `WaveFileWriter`), the sample-provider pipeline (`ISampleProvider`, `WdlResamplingSampleProvider`, `ToWaveProvider16`).
- **NAudio.Wasapi**: the Core Audio wrappers (`NAudio.CoreAudioApi`) and Media Foundation (`NAudio.MediaFoundation`,
  `MediaFoundationReader`, `MediaFoundationEncoder`).

How the Windows concepts map to the NAudio classes Earshot uses:

| Windows concept | NAudio | Earshot code |
|---|---|---|
| `IMMDeviceEnumerator` | `MMDeviceEnumerator` | `AudioDevices`, `AudioSessionMicUsageSource`, `DualTrackRecorder` |
| `IMMDevice` (an endpoint) | `MMDevice` (`ID`, `FriendlyName`, `AudioSessionManager`) | everywhere above |
| Shared-mode capture (`IAudioClient` + `IAudioCaptureClient`) | `WasapiCapture` | `CaptureTrack.StartCapture` (microphone) |
| Loopback capture | `WasapiLoopbackCapture` | `CaptureTrack.StartCapture` (others) |
| `IAudioSessionManager2`, session enumerator | `AudioSessionManager` (`RefreshSessions`, `Sessions`) | `AudioSessionMicUsageSource` |
| `IAudioSessionControl2` | `AudioSessionControl` (`State`, `GetProcessID`, `IsSystemSoundsSession`) | same |
| `IMMNotificationClient` | `CreateNotificationClient`, `DefaultDeviceChanged` event | `DualTrackRecorder.WatchDefaultDevices` |
| `WAVEFORMATEX` / `WAVEFORMATEXTENSIBLE` | `WaveFormat`, `WaveFormatExtensible` | `SampleConverter` |
| Media Foundation decode / MP3 encode | `MediaFoundationReader`, `MediaFoundationEncoder.EncodeToMp3` | `WavFile.ConvertToWhisperFormat`, `MeetingAudioExporter` |

NAudio's capture classes run **their own thread**: `StartRecording` starts it, `DataAvailable` is raised on it with
each buffer, `RecordingStopped` when it ends. Disposing a capture waits for that thread — so code must never dispose a
capture from inside its own `RecordingStopped` handler (Earshot hops to `Task.Run`, see
[CaptureTrack](../03-modules/core-audio.md#capturetrack-nested-in-dualtrackrecorder)).

> ⚠️ **Watch out.** NAudio 3 marks `WasapiCapture`/`WasapiLoopbackCapture` obsolete in favour of a newer
> `WasapiRecorder`. Earshot keeps the old classes (warning `CS0618` suppressed) because "they remain supported and
> battle-tested. Migrating is tracked as a future improvement" (comment in `DualTrackRecorder.cs`).

> ⚠️ **Watch out.** Every `MMDevice`, session and enumerator holds COM references. Earshot disposes them with `using`
> as soon as it can; commit `0ef35d3` fixed a case where each device lookup left its enumerator to the finalizer.
> More in [COM interop](../08-concepts/com-interop.md).

## 10. Media Foundation

**Media Foundation** is Windows' media framework (the successor of DirectShow): it decodes and encodes audio and video
formats with codecs that ship with Windows. Earshot uses it for two things, both through NAudio:

- **Decoding** anything that is not WAV (mp3, m4a...) for `earshot transcribe <file>` and for teaching a voice from a
  file (`WavFile.ConvertToWhisperFormat` → `MediaFoundationReader`).
- **Encoding MP3** for the audio saved next to each transcript (`MeetingAudioExporter` →
  `MediaFoundationEncoder.EncodeToMp3`), so no MP3 library ships with Earshot.

Windows "N" editions (sold in Europe without media features) lack Media Foundation unless the *Media Feature Pack* is
installed. Earshot then falls back to WAV for the exported audio (comment in `MeetingAudioExporter.Write`).

## How Earshot uses all of this

```mermaid
sequenceDiagram
    participant Eng as RecordingEngine (every 2 s)
    participant Det as Detection sources
    participant Win as Windows Core Audio
    participant Rec as DualTrackRecorder
    Eng->>Det: GetActive()
    Det->>Win: enumerate capture endpoints → sessions (state, process id)
    Det->>Win: read ConsentStore\microphone (registry)
    Det-->>Eng: [ms-teams on {headset mic id}]
    Eng->>Rec: Start(folder, "{headset mic id}", null)
    Rec->>Win: WasapiCapture(headset mic), shared, event-driven
    Rec->>Win: WasapiLoopbackCapture(default multimedia output)
    Rec->>Win: register IMMNotificationClient
    Win-->>Rec: DataAvailable buffers (mix format)
    Win-->>Rec: DefaultDeviceChanged → move loopback
    Eng->>Det: GetActive() → ms-teams now on {laptop mic id}
    Eng->>Rec: SwitchMicrophone("{laptop mic id}")
    Eng->>Det: GetActive() → nobody for 20 s
    Eng->>Rec: Stop()
```

With `Audio.FollowAppOutput` on (and no `Audio.SystemDevice`), when someone captures Detection also enumerates the
render endpoints: who plays where, and who makes sound there right now (the session's peak meter). `Start` then gets
the app's output (`Start(folder, "{headset mic id}", "{headphones id}")`), the loopback opens on the headphones, and a
later move of the app becomes `SwitchOutput("{speakers id}")` instead of a `DefaultDeviceChanged`.

| Windows feature | Used for | Earshot class |
|---|---|---|
| MMDevice enumeration | Listing devices, finding by id/name/default | `AudioDevices` |
| Roles (communications, multimedia) | Choosing the defaults | `AudioDevices.Find`, `DualTrackRecorder.OnDefaultDeviceChanged` |
| WASAPI shared-mode capture | Recording the microphone alongside the meeting app | `CaptureTrack` (`WasapiCapture`) |
| WASAPI loopback | Recording the other participants | `CaptureTrack` (`WasapiLoopbackCapture`) |
| Audio sessions (`IAudioSessionManager2`) | Detecting which app captures, from which microphone, and (with `Audio.FollowAppOutput`) on which output it plays and makes sound | `AudioSessionMicUsageSource` |
| ConsentStore registry | Second detection source | `RegistryMicUsageSource` |
| `IMMNotificationClient` | Following a new default output (or microphone) while the track does not follow the meeting app's | `DualTrackRecorder.WatchDefaultDevices` |
| Process APIs (`QueryFullProcessImageName`, `NtQueryInformationProcess`) | Naming the app behind a session, even protected or WebView2-hosted | `AudioSessionMicUsageSource` |
| Window enumeration (`EnumWindows`, `GetWindowText`) | Reading the meeting's name | `WindowTitleSource` |
| Media Foundation | Decoding imported files, encoding MP3 | `WavFile`, `MeetingAudioExporter` |

> 🧪 **Try it.** See your endpoints the way Earshot does, with a throw-away home folder so nothing touches your real
> Earshot data:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-try"
> earshot devices
> Get-PnpDevice -Class AudioEndpoint | Format-Table Status, FriendlyName -AutoSize
> ```
>
> Then open *Settings → System → Sound → Volume mixer* while a call is running: each app listed there has a session.

## Going deeper

- 📚 [About the Windows Core Audio APIs](https://learn.microsoft.com/windows/win32/coreaudio/about-the-windows-core-audio-apis) (Microsoft Learn)
- 📚 [Audio endpoint devices](https://learn.microsoft.com/windows/win32/coreaudio/audio-endpoint-devices) and [Device roles](https://learn.microsoft.com/windows/win32/coreaudio/device-roles)
- 📚 [Loopback recording](https://learn.microsoft.com/windows/win32/coreaudio/loopback-recording)
- 📚 [Audio sessions](https://learn.microsoft.com/windows/win32/coreaudio/audio-sessions) and [IAudioSessionManager2](https://learn.microsoft.com/windows/win32/api/audiopolicy/nn-audiopolicy-iaudiosessionmanager2)
- 📚 [IMMNotificationClient](https://learn.microsoft.com/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immnotificationclient)
- 📚 [NAudio on GitHub](https://github.com/naudio/NAudio) (docs folder: WASAPI capture, loopback, Media Foundation)

## Self-check

1. Why does Earshot open the microphone in shared mode and not exclusive mode?
   <details><summary>Answer</summary>Exclusive mode would give the device to one app only: Earshot and the meeting
   app could not both use the microphone. Shared mode lets the audio engine serve both.</details>
2. You set the speakers as "Default Device" and a headset as "Default Communication Device". Which device does Earshot
   record from by default for *Me* and for *Others*?
   <details><summary>Answer</summary>Unless the meeting app's microphone is known (it usually is, from its session),
   *Me* comes from the headset microphone (default communications capture); *Others* is a loopback of the speakers
   (default multimedia render), unless `Audio.FollowAppOutput` is on and the app is seen playing on the
   headset.</details>
3. What does loopback deliver while nobody speaks and nothing plays, and what does Earshot do about it?
   <details><summary>Answer</summary>Nothing at all (no packets). Earshot pads `others.wav` with zeros up to the shared
   clock every 2 s and fills larger gaps before the next buffer.</details>
4. Why does `AudioSessionMicUsageSource` keep only sessions in state *Active*?
   <details><summary>Answer</summary>An app may hold an open but stopped stream (inactive) outside calls. Active means
   it is capturing now, which is the signal of a meeting in progress.</details>
5. What does the consent store know that sessions don't, and the other way round?
   <details><summary>Answer</summary>The consent store is what the taskbar's microphone icon uses, by app identity, and
   works even for apps whose sessions are hard to attribute. Sessions know the process id and the exact microphone,
   and are kept up to date on every build. Earshot combines them.</details>
6. Windows calls `OnDefaultDeviceChanged` three times for one change. How does Earshot avoid three device switches?
   <details><summary>Answer</summary>It ignores the roles it does not use (console, and communications for render /
   multimedia for capture), and `SwitchTo` returns at once when it already captures the target device.</details>
7. Why must a `RecordingStopped` handler not dispose the capture directly?
   <details><summary>Answer</summary>It runs on the capture's own thread, and disposing waits for that thread to end:
   a deadlock. Earshot handles it on a thread-pool task.</details>
