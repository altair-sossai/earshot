# Audio endpoints and sessions

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** in Windows, an *endpoint* is one audio device as the user sees it (a microphone, a pair of
> headphones), and a *session* is one application's use of that endpoint — the rows of the volume mixer — which is
> how Earshot knows that a meeting app is using a microphone right now.

## The problem it solves

Earshot needs to answer two questions without any help from the meeting apps:

1. **Which devices exist, and which ones are the defaults?** To record the right microphone and the right speakers.
2. **Which application is capturing from a microphone at this moment?** That is the trigger for a meeting.

Windows' Core Audio model answers both. Endpoints describe the hardware; sessions describe which processes use it.

## Analogy

> 💡 **Analogy.** A shared office printer room. Each printer is an **endpoint** (it has a name, an id, and a
> "default printer" setting per user role). Each person who sent a job to a printer has a **session** at that
> printer: you can see who it is, and whether their job is printing now (*active*) or waiting (*inactive*). Where the
> analogy stops: audio sessions also have their own volume, and one person (process) may have sessions on several
> devices at once.

## How it works

### Endpoints

```mermaid
flowchart TB
    H["USB headset (one physical device)"] --> R["Render endpoint<br/>'Headphones (Jabra)'<br/>id {0.0.0.00000000}.{...}"]
    H --> C["Capture endpoint<br/>'Headset Microphone (Jabra)'<br/>id {0.0.1.00000000}.{...}"]
    L["Laptop audio chip"] --> R2["Render: 'Speakers'"]
    L --> C2["Capture: 'Microphone Array'"]
```

(Names *illustrative*.) Each endpoint has:

- a **data flow**: *render* (plays) or *capture* (records);
- an **id**: a string that stays the same across reboots — render ids start with `{0.0.0.`, capture ids with `{0.0.1.`;
- a **friendly name**;
- a **state**: active, disabled, not present, unplugged.

### Default endpoints per role

Windows keeps a default endpoint per flow **and per role**: *console*, *multimedia*, *communications*. "Default
Device" in Sound settings sets console + multimedia; "Default Communication Device" sets communications. Calls apps
usually use the communications device.

### Sessions

When an app opens a stream on an endpoint (in shared mode), the stream joins an **audio session** — usually one per
process per endpoint. A session has:

| Property | Values |
|---|---|
| State | **Inactive**: the stream exists but is not running · **Active**: at least one stream is running · **Expired**: gone |
| Process id | The owner (`IAudioSessionControl2::GetProcessId`); 0 when it spans processes |
| System sounds | True for the special Windows sounds session |
| Display name, icon, volume | What the volume mixer shows |

Sessions are listed through `IAudioSessionManager2` (activated on an endpoint) → `IAudioSessionEnumerator` →
`IAudioSessionControl` / `IAudioSessionControl2`.

### A worked example: a Teams call on a headset

(*illustrative* snapshot of what Earshot's poll sees)

| Capture endpoint | Session process | State | Earshot's verdict |
|---|---|---|---|
| Headset Microphone (Jabra) | `ms-teams.exe` (pid 12345) | Active | **meeting app on this mic** |
| Headset Microphone (Jabra) | `earshot.exe` (own pid) | Active | skipped (own process) |
| Microphone Array (laptop) | `chrome.exe` | Inactive | skipped (not capturing) |
| Microphone Array (laptop) | system sounds | — | skipped |

Result: `MicUsage(Key = "C:#Program Files#WindowsApps#MSTeams_...#ms-teams.exe", AppName = "ms-teams", DeviceId =
"{0.0.1.00000000}.{jabra}")`. The engine starts a session recording **the Jabra microphone**, and by default loops
back the Windows default output.

With `Audio.FollowAppOutput` on, because an app captures, the render endpoints are read too, with each session's
peak meter (is it making sound right now?):

| Render endpoint | Session process | State | Peak | Earshot's verdict |
|---|---|---|---|---|
| Headphones (Jabra) | `msedgewebview2.exe` of Teams (pid 12400) | Active | 0.21 | **Teams plays and sounds here** (described as `ms-teams.exe`, the same app as the capturing process) |
| Speakers (laptop) | `spotify.exe` | Active | 0.35 | skipped (not an app that captures) |

The `MicUsage` then also has `OutputDeviceIds = ["{0.0.0.00000000}.{jabra}"]` and `SoundingOutputDeviceIds =
["{0.0.0.00000000}.{jabra}"]`, and the loopback is **the Jabra headphones**, not the laptop speakers that may be
the Windows default.

### The other view: the consent store

The privacy settings keep a parallel record in the registry (`HKCU\...\CapabilityAccessManager\ConsentStore\microphone`):
per app, `LastUsedTimeStart` and `LastUsedTimeStop`; `Stop = 0` means "using it now". It powers the taskbar's
microphone icon. It identifies the app but not the endpoint. See [Windows registry](windows-registry.md) and
[Windows audio and WASAPI § 7](../02-fundamentals/02-windows-audio-and-wasapi.md#7-the-privacy-consent-store).

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`AudioDevices`](../03-modules/core-audio.md#audiodevices) | Lists active endpoints; finds one by id, by part of its friendly name, or the default (communications for microphones, multimedia for outputs). |
| [`DualTrackRecorder`](../03-modules/core-audio.md#dualtrackrecorder) | Captures a capture endpoint (`me.wav`) and loops back a render endpoint (`others.wav`): the meeting app's microphone (and, with `Audio.FollowAppOutput` on, its output), followed when it moves; otherwise (or while unknown) the default for those roles, followed when it changes. |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) | Enumerates the sessions of every active capture endpoint, keeps *Active* ones that are not system sounds nor Earshot, and reports app + endpoint id; with `Audio.FollowAppOutput` on, then the sessions of every active render endpoint, to report where each of those apps plays (`OutputDeviceIds`) and makes sound (`SoundingOutputDeviceIds`, from the session's peak meter). |
| [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) | Reads the consent store as a second opinion. |
| [`MicActivityTracker`](../03-modules/core-detection.md#micactivitytracker) | Turns the session snapshots into meeting start / end / switch, and tracks the app's endpoints (`CurrentDeviceId`, `CurrentOutputDeviceId`). |
| `DevicesCommand`, setup wizard, app Recording page | Show endpoints to the user (`earshot devices`). |

## 🧪 Try it

List every active endpoint and its sessions, like Earshot's detection does. Save as `sessions.cs` and run
`dotnet run sessions.cs` (.NET 10 or later; it downloads NAudio 3.3.0, the version Earshot uses):

```csharp
#:package NAudio.Wasapi@3.3.0
using System.Diagnostics;
using NAudio.CoreAudioApi;

using var enumerator = new MMDeviceEnumerator();
foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
{
    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
    {
        using (device)
        {
            Console.WriteLine($"{flow} | {device.FriendlyName} | {device.ID}");
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            for (var i = 0; i < manager.Sessions.Count; i++)
            {
                using var session = manager.Sessions[i];
                var pid = (int)session.GetProcessID;
                string name;
                try { name = pid == 0 ? "-" : Process.GetProcessById(pid).ProcessName; } catch (ArgumentException) { name = "(exited)"; }
                Console.WriteLine($"    {session.State,-30} pid {pid,6} {name}{(session.IsSystemSoundsSession ? " [system sounds]" : "")}");
            }
        }
    }
}
```

Run it once idle, then during a test call: the meeting app's session on a capture endpoint turns
`AudioSessionStateActive`.

## Going deeper

- 📚 [Audio endpoint devices](https://learn.microsoft.com/windows/win32/coreaudio/audio-endpoint-devices) (Microsoft Learn)
- 📚 [Device roles](https://learn.microsoft.com/windows/win32/coreaudio/device-roles)
- 📚 [Audio sessions](https://learn.microsoft.com/windows/win32/coreaudio/audio-sessions)
- 📚 [IAudioSessionControl2::GetProcessId](https://learn.microsoft.com/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessioncontrol2-getprocessid)
- 📚 [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) — the fundamentals page of this wiki.

## Self-check

1. How many endpoints does a USB headset with a microphone usually create, and of which flows?
   <details><summary>Answer</summary>Two: a render endpoint (the headphones) and a capture endpoint (the microphone).</details>
2. Why does Earshot look at sessions on **every** active microphone and not only the default one?
   <details><summary>Answer</summary>The meeting app may capture from a non-default microphone (chosen in its own
   settings); Earshot must notice the meeting and record that microphone.</details>
3. What is the difference between an *inactive* and an *active* session?
   <details><summary>Answer</summary>Inactive: the app has a stream on the endpoint but is not running it. Active: a
   stream is running, the app is capturing now.</details>
4. Which role does Earshot use for the default microphone, and why?
   <details><summary>Answer</summary>Communications: it is the device calls apps use by default, so it is the most
   likely meeting microphone when the app's own device is unknown.</details>
5. What does the consent store give that sessions don't, and what does it lack?
   <details><summary>Answer</summary>It gives the same signal the taskbar's microphone icon uses, by app identity, on
   builds where it is maintained; it lacks the endpoint (which microphone) and the process id.</details>
