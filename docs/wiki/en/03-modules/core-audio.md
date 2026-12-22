# Audio

[← Detection](core-detection.md) · [Modules](README.md) · [Home](../README.md) · Next: [Transcription →](core-transcription.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Audio/`](../../../../src/Earshot.Core/Audio/)

```
src/Earshot.Core/Audio/
├── AudioDevices.cs          ← lists microphones/speakers and finds one by id, by part of its name, or the Windows default
├── DualTrackRecorder.cs     ← records "me.wav" (microphone) and "others.wav" (loopback) on one clock; follows device changes; restarts lost captures
├── RestartBudget.cs         ← decides whether a capture that stopped may restart once more (20 drops in a row, reset after 1 min of stable capture)
├── SampleConverter.cs       ← turns raw interleaved capture bytes (int16/24/32, float32/64) into mono float samples
├── TrackWriter.cs           ← writes one 16 kHz mono 16-bit WAV as buffers arrive: downmix, resample, fill gaps with silence, flush the header every 5 s
├── WavFile.cs               ← repairs/truncates WAV headers, converts any audio to 16 kHz mono, cuts clips; PcmTrackReader reads a track by time
├── MeetingAudioExporter.cs  ← mixes the tracks and saves "<transcript>.mp3" (or .wav), ".me.mp3", ".others.mp3" next to the transcript
└── ReplayRecording.cs       ← test copies only: a recorded meeting played again as the meeting being recorded (ReplayTrack, ReplayRecording)
```

Pieces outside the folder that take part in the same feature:

| Piece | Where | Role |
|---|---|---|
| `RecordingEngine` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Creates a `DualTrackRecorder` per meeting (through a factory), starts it with the meeting app's microphone (and output, with `Audio.FollowAppOutput` on), calls `SwitchMicrophone` / `SwitchOutput`, `Stop`, and `WavFile.Truncate` after a sleep. See [Pipeline](core-pipeline.md). |
| `RunCommand` | [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Builds the engine with `() => new DualTrackRecorder(options.Audio)`, or, in a test copy with `EARSHOT_REPLAY` set, with `ReplayRecording` as microphone source, recorder and title source. |
| `TaskReplay` | [`TaskDetection/TaskReplay.cs`](../../../../src/Earshot.Core/TaskDetection/TaskReplay.cs) | `earshot tasks replay`: writes a recorded meeting's tracks again little by little with `ReplayTrack`. See [Task detection](core-task-detection.md). |
| `RecordCommand` | [`Cli/Commands/RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | `earshot record`: uses `DualTrackRecorder` directly, shows `MicLevel` / `SystemLevel` meters. |
| `DevicesCommand`, `ConfigCommands`, `RecordingViewModel` | CLI and App | `AudioDevices.List()` for `earshot devices`, the setup wizard and the app's microphone list. |
| `SessionTranscriber` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Calls `WavFile.RepairHeader` before transcribing, and `MeetingAudioExporter.Export` when writing the transcript (or in record-only mode). |
| `WhisperTranscriber`, `SpeakerDiarizer`, `VoiceEmbedder`, `VoiceTeacher` | Transcription and Diarization | Read tracks through `PcmTrackReader` (`OpenWhisperTrack`, `LiveMargin`). |
| `TranscribeCommand` | [`Cli/Commands/TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs) | `WavFile.IsWhisperFormat`, `ConvertToWhisperFormat`, `WriteClip` for `earshot transcribe <file> --from --to`. |
| `RecordingsCommands` | [`Cli/Commands/RecordingsCommands.cs`](../../../../src/Earshot.Cli/Commands/RecordingsCommands.cs) | `earshot recordings export`: repairs headers and exports the audio of older meetings. |
| `RetentionService` | [`Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | `MeetingAudioExporter.FilesOf` to delete the audio next to an expired transcript. |
| `AudioOptions`, `OutputOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `MicDevice`, `CaptureSystemAudio`, `SystemDevice`, `FollowAppOutput`, `KeepAudio`, `TranscriptAudio`, `TranscriptAudioFormat`. |
| Tests | [`tests/Earshot.Tests/Audio/`](../../../../tests/Earshot.Tests/Audio/), [`Output/TranscriptAudioTests.cs`](../../../../tests/Earshot.Tests/Output/TranscriptAudioTests.cs), [`Support/AudioFactory.cs`](../../../../tests/Earshot.Tests/Support/AudioFactory.cs) | See [Tests](#tests). |

## What it is for

> 📖 **From scratch:** [Sampling and PCM](../08-concepts/sampling-and-pcm.md), [WAV file format](../08-concepts/wav-file-format.md),
> [Audio endpoints and sessions](../08-concepts/audio-endpoints-and-sessions.md), [COM interop](../08-concepts/com-interop.md)
> and [MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md). The fundamentals pages
> [Digital audio](../02-fundamentals/01-digital-audio.md) and [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md)
> tell the whole story.

When [Detection](core-detection.md) says "a meeting started in Teams, on the headset microphone", someone must
turn sound into files. That is this module. The problem has more corners than it seems:

1. **Two sources, one timeline.** Your voice comes from the microphone. The other people come out of your
   speakers or headphones. Earshot records both, as two separate files (`me.wav` and `others.wav`), so the
   transcript can say who is "Me" and who is "Others" without guessing. But the two files must stay
   **aligned**: second 754 of one file must be second 754 of the other, and of the meeting.
2. **The speakers are silent most of the time, and then deliver nothing.** Windows' *loopback* capture (the
   copy of what the speakers play) sends no data at all while nothing is playing. A naive writer would make a
   file that is shorter than the meeting and drifts away from the microphone track.
3. **Devices come and go.** A Bluetooth headset connects, a USB headset is unplugged, the meeting app moves to
   another microphone or (followed only with `Audio.FollowAppOutput` on) plays on another output. The recording
   must follow and must not stop.
4. **The process may die.** A crash, a power cut, an update. Whatever was recorded must stay a valid audio file.
5. **Whisper wants one format.** 16 kHz, mono, 16-bit PCM. The devices give whatever they like (often 48 kHz
   stereo 32-bit float).
6. **People want to listen later.** A small MP3 next to each transcript, both sides mixed.

The answers, in one line each: one `Stopwatch` shared by both tracks and silence written into every gap
(`DualTrackRecorder`, `TrackWriter`); listening to Windows' default-device events and restarting lost captures
(`CaptureTrack`, `RestartBudget`); flushing the WAV header every 5 seconds and repairing it from the file length
after a crash (`TrackWriter`, `WavFile.RepairHeader`); converting every buffer as it arrives (`SampleConverter`,
WDL resampler); mixing and encoding with Media Foundation at the end (`MeetingAudioExporter`).

```mermaid
sequenceDiagram
    participant Eng as RecordingEngine
    participant Rec as DualTrackRecorder
    participant Mic as CaptureTrack (Me)
    participant Sys as CaptureTrack (Others)
    participant W as TrackWriter
    participant Win as WASAPI (Windows)
    Eng->>Rec: Start(dir, micDeviceId, outputDeviceId)
    Rec->>Rec: _clock.Restart()
    Rec->>Mic: Start() → AudioDevices.Find → WasapiCapture
    Rec->>Sys: Start() → WasapiLoopbackCapture
    Rec->>Rec: pad timer (2 s), watch default devices
    loop every ~100 ms of sound
        Win-->>Mic: DataAvailable(bytes)
        Mic->>W: Write(bytes)
        W->>W: ToMono → gap? silence → resample → int16 → file
    end
    loop every 2 s
        Rec->>Sys: PadToClock() (loopback may be silent)
    end
    Win-->>Rec: DefaultDeviceChanged
    Rec->>Sys: SwitchTo(null) on a worker thread
    Eng->>Rec: Stop()
    Rec->>Mic: Stop() + PadToClock
    Rec->>Sys: Stop() + PadToClock
    Rec->>W: Dispose() → final header
```

## The files on disk

Each meeting gets a folder under `Output.AudioDir` (default `%LOCALAPPDATA%\Earshot\recordings`), created by
`SessionStore.Create` in the [Pipeline](core-pipeline.md): `20261203-090200-ms-teams\`. Inside:

| File | Written by | Content |
|---|---|---|
| `me.wav` | `TrackWriter` (via `CaptureTrack` Me) | Microphone, 16 kHz mono 16-bit PCM |
| `others.wav` | `TrackWriter` (via `CaptureTrack` Others) | Loopback of the output device, same format; absent when `CaptureSystemAudio` is off or loopback failed |
| `session.json` | `SessionStore` | The session's state, including the list of tracks returned by `DualTrackRecorder.Start` |

At 16,000 samples per second × 2 bytes, each track grows by 32,000 bytes per second: 115.2 MB per hour, about
230 MB per hour for the two (the README gives the same figure). The MP3 next to the transcript (48 kbps) is
about 21.6 MB per hour.

---

## AudioDeviceInfo

```csharp
public sealed record AudioDeviceInfo(string Id, string Name, bool IsInput, bool IsDefault);
```

A plain description of one audio endpoint, for display: `earshot devices` prints a table of them, the setup
wizard (`ConfigCommands.AskMicrophone`) and the app's *Recording* page list the inputs. `Id` is the Windows
endpoint id (a string such as `{0.0.1.00000000}.{GUID}`), `Name` the friendly name ("Headset Microphone (Jabra
Evolve2 65)" — *illustrative*), `IsDefault` whether it is the default for the role Earshot uses (see below).

## AudioDevices

[`AudioDevices.cs`](../../../../src/Earshot.Core/Audio/AudioDevices.cs) — a static class with two methods. It
is the only place that turns "which device?" into an NAudio `MMDevice`.

### `List()`

```csharp
public static IReadOnlyList<AudioDeviceInfo> List()
{
    using var enumerator = new MMDeviceEnumerator();
    var result = new List<AudioDeviceInfo>();
    foreach (var (flow, role) in new[] { (DataFlow.Capture, Role.Communications), (DataFlow.Render, Role.Multimedia) })
    {
        string? defaultId = null;
        if (enumerator.HasDefaultAudioEndpoint(flow, role))
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(flow, role);
            defaultId = defaultDevice.ID;
        }

        foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (device)
            {
                result.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, flow == DataFlow.Capture, device.ID == defaultId));
            }
        }
    }

    return result;
}
```

Line by line:

- `new MMDeviceEnumerator()` creates the Windows COM object `IMMDeviceEnumerator` (see
  [COM interop](../08-concepts/com-interop.md)). `using` releases it at the end of the method.
- The loop runs twice: microphones (`DataFlow.Capture`) with the **communications** role, then outputs
  (`DataFlow.Render`) with the **multimedia** role. These are the same roles that `Find` uses for "the default",
  so "Default: yes" in `earshot devices` means exactly "the device Earshot would pick". (Roles are explained in
  [Windows audio and WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md#3-default-devices-and-roles).)
- `HasDefaultAudioEndpoint` first, because `GetDefaultAudioEndpoint` throws when there is none (a PC with no
  microphone).
- `EnumerateAudioEndPoints(flow, DeviceState.Active)` lists only devices that are present and enabled; unplugged
  or disabled ones are left out.
- Every `MMDevice` is disposed right after its id and name are copied: each one holds a COM reference.

### `Find(selector, input)`

```csharp
public static MMDevice? Find(string? selector, bool input)
{
    // Disposed here: a device it returns holds a COM reference of its own.
    using var enumerator = new MMDeviceEnumerator();
    var flow = input ? DataFlow.Capture : DataFlow.Render;

    if (string.IsNullOrWhiteSpace(selector))
    {
        var role = input ? Role.Communications : Role.Multimedia;
        return enumerator.HasDefaultAudioEndpoint(flow, role) ? enumerator.GetDefaultAudioEndpoint(flow, role) : null;
    }

    MMDevice? byName = null;
    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
    {
        if (device.ID.Equals(selector, StringComparison.OrdinalIgnoreCase))
        {
            byName?.Dispose();
            return device;
        }

        if (byName is null && device.FriendlyName.Contains(selector, StringComparison.OrdinalIgnoreCase))
        {
            byName = device;
            continue;
        }

        device.Dispose();
    }

    return byName;
}
```

What it does:

1. **Empty selector → the Windows default** for the role: communications microphone, multimedia output. Or
   `null` if there is no such device.
2. **Otherwise, an exact id wins.** The loop keeps the first device whose friendly name *contains* the selector
   (`byName`), but keeps looking: if a later device has exactly that id, it returns that one and disposes the
   name match. This is why `Audio.MicDevice` can hold either a full id or "part of a name" (`"Jabra"`).
3. Every device that is not returned is disposed (`device.Dispose()`), so no COM reference leaks.
4. `null` when nothing matched. The caller decides what to do (`CaptureTrack.StartCapture` falls back to the
   default and logs a warning).

> ⚠️ **Watch out.** The `using var enumerator` is disposed when `Find` returns, but the `MMDevice` it returned
> stays usable. That is not obvious with COM, and it was a change: commit `0ef35d3` (2026-12-05) made `Find`
> release its enumerator at once "instead of leaving it to the finalizer (every capture start and device switch
> made one)". The test `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` proves the device still
> works after the enumerator is gone and after a forced garbage collection.

## IAudioRecorder, TrackKind, RecordedTrack

```csharp
public interface IAudioRecorder : IDisposable
{
    bool IsRecording { get; }
    TimeSpan Elapsed { get; }
    float MicLevel { get; }
    float SystemLevel { get; }
    IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null);
    void SwitchMicrophone(string micDeviceId)
    {
    }

    void SwitchOutput(string outputDeviceId)
    {
    }

    void Stop();
}

public enum TrackKind { Me, Others }

public sealed record RecordedTrack(TrackKind Kind, string FileName);
```

`IAudioRecorder` exists for one reason: tests. `RecordingEngine` receives a `Func<IAudioRecorder>` factory, so
the engine tests use a `FakeRecorder` ([`tests/Earshot.Tests/Support/Fakes.cs`](../../../../tests/Earshot.Tests/Support/Fakes.cs))
that writes one second of silence per track instead of opening real devices.

- `Elapsed` is the recording clock. The engine uses it for screenshot offsets, the continuous-mode chunk length,
  the live-transcription passes and the sleep detection.
- `MicLevel` / `SystemLevel` are peak levels between 0 and 1, shown as meters by the dashboard, `earshot record`
  and the app.
- `Start` returns the list of track files it *will* produce: `[Me "me.wav"]`, plus `[Others "others.wav"]` when
  loopback started. The engine stores that list in `session.json`, so later code knows which files exist.
- `micDeviceId` / `outputDeviceId` are the microphone the meeting app captures from and the output it plays the
  other participants on, as Detection saw them (both ignored when the configuration pins a device). The engine
  passes `outputDeviceId` only with `Audio.FollowAppOutput` on; otherwise it is null (the default output).
- `SwitchMicrophone` and `SwitchOutput` have a **default implementation** (a C# 8 feature: an interface method
  with a body) that does nothing. A recorder that cannot switch does not need to implement them.

`TrackKind` decides the label of each track's lines before diarization ("Me" / "Others", from
`Output.MeLabel` / `OthersLabel`) and which file goes into the `.me.mp3` / `.others.mp3` exports.

## DualTrackRecorder

[`DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) — the real recorder. Created by
the engine for each meeting (`() => new DualTrackRecorder(options.Audio)` in `RunCommand`), and directly by
`earshot record`. It receives the `AudioOptions` object at construction; since the factory reads
`options.Audio` every time, a configuration change applies from the next meeting.

### State

| Field | Meaning |
|---|---|
| `_clock` (`Stopwatch`) | **The shared clock.** Both tracks ask it "what time is it?" (`() => _clock.Elapsed`). `Elapsed` exposes it. |
| `_gate` (`Lock`) | Protects the fields below: `Start`, `Stop`, `SwitchMicrophone`, `SwitchOutput` and the device-change handler take it. |
| `_mic`, `_system` (`CaptureTrack?`) | The two tracks. `_system` is null when loopback is off or failed. |
| `_padTimer` (`Timer?`) | Every 2 s, pads `others.wav` with silence up to the clock. |
| `_deviceEvents`, `_deviceNotifications` | An `MMDeviceEnumerator` and NAudio's notification client, to hear "the default device changed". |
| `_micFollowsDefault`, `_systemFollowsDefault` | Whether each track moves when Windows changes the default device. |
| `IsRecording` | True between a successful `Start` and `Stop`. |

Constants: `MicFileName = "me.wav"`, `SystemFileName = "others.wav"`.

### `Start(directory, micDeviceId, outputDeviceId)` line by line

```csharp
lock (_gate)
{
    if (IsRecording)
    {
        throw new InvalidOperationException("Already recording.");
    }

    Directory.CreateDirectory(directory);
    _clock.Restart();
    var tracks = new List<RecordedTrack>();
```

The clock starts **before** either capture. Time zero of both files is this instant, so both tracks share it.

```csharp
    var micSelector = string.IsNullOrWhiteSpace(options.MicDevice) ? micDeviceId : options.MicDevice;
    _mic = new CaptureTrack(TrackKind.Me, Path.Combine(directory, MicFileName), micSelector, loopback: false, () => _clock.Elapsed);
    try
    {
        _mic.Start();
    }
    catch
    {
        _mic.Dispose();
        _mic = null;
        throw;
    }

    tracks.Add(new RecordedTrack(TrackKind.Me, MicFileName));
```

Which microphone? **A pinned device wins** (`Audio.MicDevice`, an id or part of a name). Otherwise the device the
meeting app uses, which Detection learned from the app's audio session (`micDeviceId`, see
[Detection](core-detection.md#audiosessionmicusagesource)). Otherwise (`null`) the Windows default communications
microphone. This rule comes from commit `73aeb10` ("Record from the meeting app's microphone"): recording the
default microphone while the meeting app uses another one records the wrong person, or nobody.

The microphone is **mandatory**: if it cannot start, the exception goes up and the engine logs "Could not start
recording", deletes the session folder and tries again 30 s later (`RetryDelay`).

```csharp
    if (options.CaptureSystemAudio)
    {
        var systemSelector = string.IsNullOrWhiteSpace(options.SystemDevice) ? outputDeviceId : options.SystemDevice;
        var system = new CaptureTrack(TrackKind.Others, Path.Combine(directory, SystemFileName), systemSelector, loopback: true, () => _clock.Elapsed);
        try
        {
            system.Start();
            _system = system;
            tracks.Add(new RecordedTrack(TrackKind.Others, SystemFileName));

            // Loopback is silent (no callbacks) while nothing plays: keep its file growing.
            _padTimer = new Timer(_ => _system?.PadToClock(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            // No output device (or it is busy): still record the microphone.
            system.Dispose();
            SafeFile.TryDelete(Path.Combine(directory, SystemFileName));
            Log.Warning($"System audio capture unavailable, recording the microphone only: {ex.Message}");
        }
    }
```

Which output? **A pinned device wins** (`Audio.SystemDevice`); otherwise, with `Audio.FollowAppOutput` on, the
output the meeting app plays on, which Detection learned from the app's sessions on the outputs (`outputDeviceId`,
see [Detection](core-detection.md#audiosessionmicusagesource)); otherwise (`null`: the option off, the default, or
the app's output still unknown) the Windows default multimedia output, as always. Looping back the default while
the app plays on a headset that is not the default records silence: that is what the option is for.

The loopback is **optional**: if it fails (no output device at all, a driver error), the meeting is still
recorded, microphone only. The half-created `others.wav` (the `TrackWriter` creates the file with a header
before capture starts) is deleted so no empty track is left behind and `session.json` does not list it. This
tolerance is also from commit `73aeb10` ("tolerate missing loopback").

The **pad timer** is the answer to problem 2 of [What it is for](#what-it-is-for): WASAPI loopback raises no
`DataAvailable` events while the computer plays nothing. Without the timer, `others.wav` would stop growing
during silences; it would be fixed at the next sound (the gap filling in `TrackWriter.Write`) but a live reader
(the live transcription) would see a short file, and the header would not be flushed. Every 2 seconds the
timer writes zeros up to the clock.

```csharp
    _micFollowsDefault = string.IsNullOrWhiteSpace(options.MicDevice) && string.IsNullOrWhiteSpace(micDeviceId);
    _systemFollowsDefault = _system is not null && string.IsNullOrWhiteSpace(options.SystemDevice) && string.IsNullOrWhiteSpace(outputDeviceId);
    if (_micFollowsDefault || _systemFollowsDefault)
    {
        WatchDefaultDevices();
    }

    IsRecording = true;
    return tracks;
}
```

A track **follows the Windows default** only when nobody chose its device: no pinned device and no device known
from the meeting app (its microphone for *Me*, its output for *Others*, given only with `Audio.FollowAppOutput`
on). A pinned device is never moved ("Pinned devices are kept",
commit `0d850aa`).

### `Stop()` and `Dispose()`

```csharp
lock (_gate)
{
    if (!IsRecording) return;

    _padTimer?.Dispose();
    _padTimer = null;
    StopWatchingDefaultDevices();
    _mic?.Stop();
    _system?.Stop();
    _clock.Stop();
    _mic?.Dispose();
    _system?.Dispose();
    _mic = null;
    _system = null;
    IsRecording = false;
}
```

The order matters. The timer and the device events go first, so nothing restarts a capture while it is being
stopped. Each `CaptureTrack.Stop()` stops its capture and **pads its file to the clock** — so both files end at
the same time. Then the clock stops, and `Dispose` closes the writers, which writes the final WAV header.
`Dispose()` simply calls `Stop()`; calling `Stop` twice is harmless.

### `SwitchMicrophone(micDeviceId)`

```csharp
lock (_gate)
{
    if (!IsRecording || _mic is not { } mic || !string.IsNullOrWhiteSpace(options.MicDevice) || string.IsNullOrWhiteSpace(micDeviceId))
    {
        return;
    }

    _micFollowsDefault = false;
    if (!string.Equals(mic.DeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
    {
        Log.Info("The meeting app moved to another microphone; recording from it.");
        _ = Task.Run(() => mic.SwitchTo(micDeviceId));
    }
}
```

Called by the engine (`RecordingEngine.FollowDevices`) when Detection sees the meeting app's capture session
on another microphone. Ignored when a microphone is pinned. From now on the microphone follows the **app**, not
the Windows default (`_micFollowsDefault = false`). The switch itself runs on a thread-pool task: opening a
device takes time, and the engine's loop must not wait for it.

### `SwitchOutput(outputDeviceId)`

```csharp
lock (_gate)
{
    if (!IsRecording || _system is not { } system || !string.IsNullOrWhiteSpace(options.SystemDevice) || string.IsNullOrWhiteSpace(outputDeviceId))
    {
        return;
    }

    _systemFollowsDefault = false;
    if (!string.Equals(system.DeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
    {
        Log.Info("The meeting app moved to another output; recording the other participants from it.");
        _ = Task.Run(() => system.SwitchTo(outputDeviceId));
    }
}
```

The mirror of `SwitchMicrophone` for the *Others* track, called by the same `RecordingEngine.FollowDevices` when
Detection sees the meeting app playing on another output (the user picks the headset in Teams), only with
`Audio.FollowAppOutput` on (the engine's `AppOutput` gives null otherwise, and a null output is never followed). Ignored when
`Audio.SystemDevice` pins an output or there is no loopback track. From then on the loopback follows the **app**,
not the Windows default (`_systemFollowsDefault = false`).

### Following the default device

```csharp
private void WatchDefaultDevices()
{
    try
    {
        _deviceEvents = new MMDeviceEnumerator();
        _deviceNotifications = _deviceEvents.CreateNotificationClient(useSynchronizationContext: false);
        _deviceNotifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
    }
    catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
    {
        Log.Warning($"Cannot follow default device changes: {ex.Message}");
        StopWatchingDefaultDevices();
    }
}
```

NAudio registers an `IMMNotificationClient` with Windows. Windows then calls it (on one of **its own** audio
threads, hence `useSynchronizationContext: false`) whenever a default device changes. A failure here is not
fatal: recording goes on, it just won't follow changes.

```csharp
private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
{
    CaptureTrack? track = null;
    lock (_gate)
    {
        if (!IsRecording) return;

        // The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
        if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
        {
            track = _system;
        }
        else if (e.Flow == DataFlow.Capture && e.Role == Role.Communications && _micFollowsDefault)
        {
            track = _mic;
        }
    }

    if (track is null || string.IsNullOrEmpty(e.DeviceId) || string.Equals(track.DeviceId, e.DeviceId, StringComparison.OrdinalIgnoreCase))
    {
        return;
    }

    _ = Task.Run(() => track.SwitchTo(null));
}
```

- Windows raises one event **per role** (console, multimedia, communications). Only the role Earshot uses for
  that direction matters; the others are ignored, so one change moves the track once.
- The lock is held only to read the fields. The switch runs on a task: the XML comment of `WatchDefaultDevices`
  says this callback runs "on an audio worker thread: never block it".
- `SwitchTo(null)` means "switch to whatever the default is now" (re-reading it instead of trusting
  `e.DeviceId`).

Why this exists, from commit `0d850aa` (2026-12-04): *"The loopback stayed on the old output when Windows switched
the default (e.g. a Bluetooth headset connected while the speakers were still present), so the rest of the
meeting had no 'Others' audio."* The commit was tested for real by switching outputs mid-recording. This is still
how the loopback moves by default. With `Audio.FollowAppOutput` on, the loopback starts on the meeting app's output
when Detection knows it, and following the default matters only while the app's output is unknown (and no
`Audio.SystemDevice` is set).

## CaptureTrack (nested in DualTrackRecorder)

`private sealed class CaptureTrack(TrackKind kind, string path, string? deviceSelector, bool loopback, Func<TimeSpan> clock)`

One track: one device capture (`WasapiCapture` or `WasapiLoopbackCapture`) feeding one `TrackWriter`. The capture
object can be **replaced** many times during a meeting (device switch, restart after a drop); the writer and its
file stay the same for the whole meeting.

| Member | Meaning |
|---|---|
| `MaxRestarts = 20`, `StableCapture = 1 min` | The restart budget (see [RestartBudget](#restartbudget)). |
| `_sync` (`Lock`) | Protects `_capture`, `_writer`, `DeviceId`, `deviceSelector`. |
| `_capture` | The current NAudio capture, or null while restarting. |
| `_writer` | The `TrackWriter`, created at the first successful start. |
| `_stopping` (`volatile bool`) | Set by `Stop`/`Dispose`; every restart path checks it. |
| `Level` | The writer's peak level. |
| `DeviceId` | Id of the device being captured, null while restarting. |

### `StartCapture()`

```csharp
// Not disposed here: the capture keeps using the device's audio client.
var device = AudioDevices.Find(deviceSelector, input: !loopback);
if (device is null && !string.IsNullOrWhiteSpace(deviceSelector))
{
    Log.Warning($"{(loopback ? "Output" : "Microphone")} '{deviceSelector}' not found (unplugged, disabled or renamed): using the Windows default.");
    device = AudioDevices.Find(null, input: !loopback);
}

if (device is null)
{
    throw new InvalidOperationException(loopback ? "No audio output device found for loopback capture." : "No microphone found.");
}
```

A chosen device that is missing is **not an error**: the default is used and the log says so (commit `6894840`,
"Microphone: say so when the chosen one is missing"). Note that loopback is captured from a **render** device
(`input: !loopback` → `false`): you loop back an *output*.

```csharp
#pragma warning disable CS0618
_capture = loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100);
#pragma warning restore CS0618
```

- `WasapiCapture(device, useEventSync: true, 100)`: shared-mode capture, **event-driven** (Windows signals an
  event when data is ready, instead of NAudio polling), with a 100 ms buffer. Shared mode means the meeting app
  and Earshot read the same microphone at the same time without conflict.
- `WasapiLoopbackCapture(device)`: shared-mode capture of what the render device plays.
- The `#pragma` silences warning CS0618 (obsolete). The comment in the code: *"NAudio 3 marks the event-based
  capture classes obsolete in favour of WasapiRecorder; they remain supported and battle-tested. Migrating is
  tracked as a future improvement."*

```csharp
if (_writer is null)
{
    _writer = new TrackWriter(path, _capture.WaveFormat, clock);
}
else
{
    _writer.ChangeInputFormat(_capture.WaveFormat);
}
```

The first start creates the file. A later start (new device) keeps the file and only tells the writer that the
**input format** changed: the new device may run at 44.1 kHz mono where the old one ran at 48 kHz stereo.

```csharp
_capture.DataAvailable += OnData;
_capture.RecordingStopped += OnStopped;
_capture.StartRecording();
_restarts.Started(clock());
DeviceId = device.ID;
Log.Info($"Capturing {kind} from '{device.FriendlyName}' ({_capture.WaveFormat.SampleRate} Hz, {_capture.WaveFormat.Channels} ch).");
```

`StartRecording` makes NAudio start its capture thread. From then on, `OnData` is called on that thread with
each buffer. The log line shows the device's real format, useful in support.

### `OnData`, `OnStopped`, `HandleStopped`

```csharp
private void OnData(object? sender, WaveInEventArgs e)
{
    // A capture being replaced may still deliver a buffer in its old format: drop it.
    if (ReferenceEquals(sender, _capture))
    {
        _writer?.Write(e.BufferSpan);
    }
}

// Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));
```

Two subtle points:

- `ReferenceEquals(sender, _capture)`: during a switch, the old capture may deliver one last buffer **in the old
  format** after the writer was told about the new one. Interpreting 48 kHz stereo float bytes as 16 kHz mono
  int16 would write noise. So buffers from any capture that is no longer current are dropped.
- `OnStopped` does **not** handle the stop on the capture's thread. Handling it means disposing the capture, and
  disposing a capture waits for its thread to finish — the very thread we would be on. That is a deadlock. So it
  hops to a thread-pool task.

```csharp
private void HandleStopped(object? sender, StoppedEventArgs e)
{
    lock (_sync)
    {
        if (_stopping || !ReferenceEquals(sender, _capture))
        {
            return; // stopping, or a capture already replaced by a device switch
        }

        // Device lost (unplugged / default changed): restart on whatever is available now.
        Log.Warning($"{kind} capture stopped unexpectedly: {e.Exception?.Message ?? "no error"}. Restarting.");
        DisposeCapture();
        ScheduleRestart();
    }
}
```

A capture stops "unexpectedly" when its device disappears (headset unplugged) or is invalidated. A stop we asked
for (`_stopping`) or of a capture we already replaced is ignored.

### `ScheduleRestart()`

```csharp
if (!_restarts.TryTake(clock()))
{
    Log.Error($"{kind} capture gave up after {MaxRestarts} restarts in a row.");
    return;
}

_ = Task.Run(async () =>
{
    await Task.Delay(TimeSpan.FromSeconds(1));
    try
    {
        lock (_sync)
        {
            if (_stopping || _capture is not null) return;
            StartCapture();
        }
    }
    catch (Exception ex)
    {
        DisposeCapture();
        Log.Error($"Could not restart {kind} capture.", ex);
    }
});
```

- First, the budget: a device that drops again and again is given up after 20 restarts in a row.
- Then wait one second (Windows needs a moment to settle the new default after an unplug) and start again with
  the same `deviceSelector`: if that was an id that no longer exists, `StartCapture` falls back to the default.
- `_capture is not null` means someone else (a device switch) already started a capture meanwhile.
- While the track has no capture, the file simply does not grow; the next `Write` fills the hole with silence
  (see [TrackWriter](#trackwriter)), so the track stays aligned.

> ⚠️ **Watch out.** If `StartCapture` throws inside that task (no device available yet one second after the
> unplug), the error is logged and **no further restart is scheduled**. The track then stays without capture
> until something else calls `SwitchTo` (a default-device change, for a track that follows the default, or the
> meeting app moving to another device). See
> [What if...?](#what-if).

### `SwitchTo(selector)`

```csharp
lock (_sync)
{
    if (_stopping) return;

    // Windows raises the change more than once (one per role, sometimes twice): switch once.
    using (var target = AudioDevices.Find(selector, input: !loopback))
    {
        if (_capture is not null && target is not null && string.Equals(target.ID, DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
    }

    deviceSelector = selector;
    DisposeCapture();
    try
    {
        StartCapture();
    }
    catch (Exception ex)
    {
        DisposeCapture();
        Log.Error($"Could not move {kind} capture to the new device.", ex);
        ScheduleRestart();
    }
}
```

The first block makes the switch **idempotent**: if we already capture the target device, do nothing. Then the
selector is replaced (so future restarts use the new device), the old capture is disposed and a new one started.
The track's file and clock do not change, so a switch leaves "at most a short silence" (the XML comment).

### `Stop()`, `PadToClock()`, `DisposeCapture()`, `Dispose()`

| Method | What it does |
|---|---|
| `Stop()` | Sets `_stopping`, calls `_capture.StopRecording()` (catching `InvalidOperationException`/`COMException`, logged as a warning), then `_writer.PadToClock()` so the file reaches the clock's current time. |
| `PadToClock()` | Forwards to the writer (the 2-second timer calls it for the loopback track). |
| `DisposeCapture()` | Detaches `OnData`/`OnStopped`, sets `_capture` and `DeviceId` to null **before** disposing, then disposes the capture. Detaching first ensures no event from the dying capture reaches us. |
| `Dispose()` | Sets `_stopping`, disposes the capture and the writer (which finalizes the WAV header). |

### Threads and locks in one picture

```mermaid
flowchart LR
    E["Engine loop<br/>Start / Stop / SwitchMicrophone / SwitchOutput"] -->|"_gate"| R[DualTrackRecorder]
    N["Windows audio thread<br/>DefaultDeviceChanged"] -->|"_gate (read only)"| R
    R -->|"Task.Run"| S["CaptureTrack.SwitchTo<br/>(_sync)"]
    C["NAudio capture thread<br/>DataAvailable"] --> W["TrackWriter.Write<br/>(writer _gate)"]
    C -->|"RecordingStopped → Task.Run"| H["HandleStopped (_sync)"]
    T["Timer thread (2 s)"] --> P["TrackWriter.PadToClock<br/>(writer _gate)"]
    H --> SR["ScheduleRestart → Task.Run<br/>after 1 s (_sync)"]
```

Rules that keep this deadlock-free: Windows' callbacks never block (they hand over to `Task.Run`); the capture
thread's `OnData` never takes `_sync`, only the writer's own lock, so disposing a capture under `_sync` can wait
for that thread safely; the recorder's `_gate` is never held while a switch runs.

## RestartBudget

[`RestartBudget.cs`](../../../../src/Earshot.Core/Audio/RestartBudget.cs) — 27 lines, `internal`, created by each
`CaptureTrack` as `new RestartBudget(20, TimeSpan.FromMinutes(1))`.

```csharp
internal sealed class RestartBudget(int max, TimeSpan stableAfter)
{
    private int _used;
    private TimeSpan? _startedAt;

    public void Started(TimeSpan now) => _startedAt = now;

    public bool TryTake(TimeSpan now)
    {
        if (_startedAt is { } started && now - started >= stableAfter)
        {
            _used = 0;
        }

        _startedAt = null;
        return _used++ < max;
    }
}
```

- `Started(now)` is called after every successful `StartCapture`, with the recorder clock.
- `TryTake(now)` is called when the capture stopped and we want to restart. If the capture that just stopped had
  been running for at least `stableAfter` (1 minute), the count goes back to zero: that drop is "far apart"
  from the previous one.
- `_startedAt = null` means "no capture running". If a restart fails and `TryTake` is called again without a
  `Started` in between, that attempt counts as one more **in a row**.
- `_used++ < max`: the first 20 restarts in a row are allowed, the 21st is refused.

Why, from commit `6809ce5` (2026-12-05): *"the 20-restart limit counts drops in a row, so a long meeting with
many separate device drops keeps its capture. A capture that ran for a minute since its last start begins a new
count; one that keeps dropping right away is still given up."* Before, a flat limit of 20 per meeting could stop
the capture of a 3-hour meeting with a flaky Bluetooth headset.

## SampleConverter

[`SampleConverter.cs`](../../../../src/Earshot.Core/Audio/SampleConverter.cs) — static. Turns the raw bytes a
capture delivers into **mono float samples** between −1 and 1. See
[Sampling and PCM](../08-concepts/sampling-and-pcm.md) for the formats.

```csharp
private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

public static bool IsFloat(WaveFormat format) =>
    format.Encoding == WaveFormatEncoding.IeeeFloat ||
    (format is WaveFormatExtensible extensible && extensible.SubFormat == IeeeFloatSubFormat);
```

Windows usually describes a shared-mode format as `WAVE_FORMAT_EXTENSIBLE`: the "encoding" field says only
"extensible" and the real type is a GUID in `SubFormat`. `00000003-...` is the GUID of IEEE float (3 is the old
`WAVE_FORMAT_IEEE_FLOAT` code). Checking only `Encoding` would treat float data as integers.

```csharp
public static int ToMono(ReadOnlySpan<byte> data, WaveFormat format, Span<float> output)
{
    var channels = Math.Max(1, format.Channels);
    var bytesPerSample = format.BitsPerSample / 8;
    var frameSize = bytesPerSample * channels;
    if (bytesPerSample == 0 || frameSize == 0) return 0;

    var frames = Math.Min(data.Length / frameSize, output.Length);
    var isFloat = IsFloat(format);

    for (var frame = 0; frame < frames; frame++)
    {
        var sum = 0f;
        var offset = frame * frameSize;
        for (var channel = 0; channel < channels; channel++)
        {
            sum += ReadSample(data.Slice(offset + (channel * bytesPerSample), bytesPerSample), bytesPerSample, isFloat);
        }

        output[frame] = sum / channels;
    }

    return frames;
}
```

- A **frame** is one sample of every channel at the same instant (for stereo: left, right). Audio is
  **interleaved**: L R L R L R...
- The downmix is the **average** of the channels (`sum / channels`), not the sum: two full-scale channels would
  sum to 2.0, outside the −1..1 range.
- A trailing partial frame (fewer bytes than one frame) is ignored.

```csharp
private static float ReadSample(ReadOnlySpan<byte> bytes, int bytesPerSample, bool isFloat) => bytesPerSample switch
{
    4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
    8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
    2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
    3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
    4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
    1 => (bytes[0] - 128) / 128f,
    _ => 0f,
};
```

| Bytes | Format | Conversion |
|---|---|---|
| 4 + float | 32-bit IEEE float (the usual shared-mode format) | already −1..1 |
| 8 + float | 64-bit float | cast to float |
| 2 | 16-bit signed int (−32768..32767) | ÷ 32768 |
| 3 | 24-bit signed int | the three bytes are placed in the **top** three bytes of an `int` (`<< 8`, `<< 16`, `<< 24`), which keeps the sign bit in place, then ÷ 2³¹ |
| 4 | 32-bit signed int | ÷ 2³¹ |
| 1 | 8-bit **unsigned** (0..255, 128 = silence) | (b − 128) ÷ 128 |

> 💡 **Inside the 24-bit trick.** A 24-bit sample `0x400000` (half scale) arrives as bytes `00 00 40` (little-endian).
> Shifting them into an `int` as `0x40000000` gives 1,073,741,824; ÷ 2,147,483,648 = 0.5. A negative sample like
> `0xC00000` becomes `0xC0000000`, which as an `int` is negative: no sign extension code needed. The test
> `Converts_pcm16_and_pcm24` checks exactly this value.

`FrameCount(byteCount, format)` is the number of whole frames in a buffer, used by `TrackWriter` to size its
scratch array.

## TrackWriter

[`TrackWriter.cs`](../../../../src/Earshot.Core/Audio/TrackWriter.cs) — public, sealed. Writes **one** track as
16 kHz mono 16-bit PCM WAV while buffers arrive, and keeps it aligned to the shared clock. Created by
`CaptureTrack.StartCapture` (and by tests).

### Constants and state

```csharp
public const int SampleRate = 16000;

private static readonly WaveFormat OutputFormat = new(SampleRate, 16, 1);
private static readonly TimeSpan GapTolerance = TimeSpan.FromMilliseconds(300);
private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);
```

`TrackWriter.SampleRate` is **the** 16 kHz constant of Earshot: `WavFile`, `PcmTrackReader.OpenWhisperTrack` and
the converters refer to it.

| Field | Meaning |
|---|---|
| `_gate` | Lock: `Write` runs on the capture thread, `PadToClock` on the timer thread, `ChangeInputFormat` on a switch task. |
| `_clock` | The recorder's shared clock. |
| `_writer` (`WaveFileWriter`) | NAudio's WAV writer, opened on `path` with `OutputFormat`. |
| `_inputFormat`, `_queue`, `_resampled` | The conversion pipeline for the current input format (see below). |
| `_mono` | Scratch array of mono floats, grown when a bigger buffer arrives. |
| `_resampleBuffer` (16,000 floats), `_pcmBuffer` (32,000 bytes) | One second of output samples / bytes, reused. |
| `_lastFlush` | Clock time of the last header flush. |
| `SamplesWritten` | Output samples in the file so far; `Duration` = `SamplesWritten / 16000`. |
| `Level` | Peak (0..1) of the last buffer, for meters. |

### The pipeline

```csharp
private static (WaveFormat, SampleQueue, ISampleProvider) CreatePipeline(WaveFormat inputFormat)
{
    var queue = new SampleQueue(WaveFormat.CreateIeeeFloatWaveFormat(inputFormat.SampleRate, 1));
    ISampleProvider resampled = inputFormat.SampleRate == SampleRate ? queue : new WdlResamplingSampleProvider(queue, SampleRate);
    return (inputFormat, queue, resampled);
}
```

```mermaid
flowchart LR
    B["capture bytes<br/>(e.g. 48 kHz, 2 ch, float32)"] -->|SampleConverter.ToMono| M["mono floats<br/>48 kHz"]
    M -->|Enqueue| Q[SampleQueue]
    Q -->|Read| R["WdlResamplingSampleProvider<br/>→ 16 kHz"]
    R -->|WritePcm ×32767| F["me.wav / others.wav<br/>16 kHz mono int16"]
```

NAudio's resamplers are **pull** components (`ISampleProvider.Read`: "give me N samples"), but a capture
**pushes** buffers. `SampleQueue` bridges the two: the writer pushes mono samples into it, and the resampler
pulls from it. `WdlResamplingSampleProvider` is NAudio's port of the WDL resampler (from Cockos' WDL library), a
fully managed resampler with an anti-aliasing filter (see [Digital audio](../02-fundamentals/01-digital-audio.md#8-resampling)).
When the device already runs at 16 kHz, the resampler is skipped.

### `Write(data)` line by line

```csharp
lock (_gate)
{
    if (_disposed) return;

    var frames = SampleConverter.FrameCount(data.Length, _inputFormat);
    if (frames == 0) return;

    if (_mono.Length < frames)
    {
        _mono = new float[frames];
    }

    var count = SampleConverter.ToMono(data, _inputFormat, _mono);
```

Convert the buffer to mono floats at the **device's** rate.

```csharp
    var peak = 0f;
    for (var i = 0; i < count; i++)
    {
        peak = Math.Max(peak, Math.Abs(_mono[i]));
    }

    Level = peak;
```

The level meter is the **peak** (largest absolute sample) of the buffer — cheap, and good enough to show "the
microphone hears something". (Peak versus RMS: [RMS and decibels](../08-concepts/rms-and-decibels.md).)

```csharp
    // Fill a gap (e.g. loopback was silent) before appending the new audio.
    var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
    var expected = (long)(_clock().TotalSeconds * SampleRate);
    var gap = expected - (SamplesWritten + incoming);
    if (gap > GapTolerance.TotalSeconds * SampleRate)
    {
        WriteSilence(gap);
    }
```

**This is the alignment rule**, the heart of the module:

- `incoming`: how many 16 kHz samples this buffer will become (e.g. 4,800 samples at 48 kHz → 1,600).
- `expected`: how many samples the file *should* have now, according to the shared clock.
- `gap`: how far the file would still be **behind** the clock after appending this buffer.
- If the gap is more than 300 ms (4,800 samples), zeros are written **before** the buffer. The buffer arrived
  "now", so its audio belongs at the end of the timeline, not right after the previous buffer.

A worked example (*illustrative* numbers): the loopback delivered its last buffer at second 10.0, then nothing
for 5 seconds. At 15.1 s a buffer of 100 ms arrives. `expected` = 15.1 × 16,000 = 241,600; `SamplesWritten` =
160,000 (10 s); `incoming` = 1,600. Gap = 241,600 − 161,600 = 80,000 samples = 5 s → 5 s of silence are written,
then the buffer. The test `Fills_gaps_with_silence_to_stay_aligned_with_the_clock` checks this scenario.

Why 300 ms of tolerance and not zero? Capture buffers arrive in bursts (every ~10 ms for event-driven capture
with some jitter, *illustrative*), and the resampler keeps a few samples inside its filter. Correcting every tiny
difference would sprinkle short silences into continuous speech. 300 ms ignores the jitter but fixes real gaps.

```csharp
    _queue.Enqueue(_mono.AsSpan(0, count));
    Drain();
    FlushPeriodically();
}
```

Push the samples, pull everything the resampler can give and write it, and maybe flush the header.

### `Drain`, `WritePcm`, `WriteSilence`

```csharp
private void Drain()
{
    int read;
    while ((read = _resampled.Read(_resampleBuffer)) > 0)
    {
        WritePcm(_resampleBuffer.AsSpan(0, read));
    }
}

private void WritePcm(ReadOnlySpan<float> samples)
{
    var bytes = 0;
    foreach (var sample in samples)
    {
        var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
        _pcmBuffer[bytes++] = (byte)value;
        _pcmBuffer[bytes++] = (byte)(value >> 8);
    }

    _writer.Write(_pcmBuffer, 0, bytes);
    SamplesWritten += samples.Length;
}
```

Float → 16-bit: multiply by 32767, **clamp** (a resampled peak can overshoot 1.0 slightly; without the clamp the
cast would wrap around and produce a loud click), cast, and write the two bytes **little-endian** (low byte first,
as WAV requires).

`WriteSilence(samples)` clears `_pcmBuffer` and writes it in chunks of up to 16,000 samples (one second) until
the requested count is written. Negative or zero counts do nothing.

### `PadToClock()`

```csharp
lock (_gate)
{
    if (_disposed) return;

    Drain();
    var expected = (long)(_clock().TotalSeconds * SampleRate);
    WriteSilence(expected - SamplesWritten);
    FlushPeriodically();
}
```

Unlike `Write`, there is no tolerance: the file is brought exactly to the clock. Called every 2 s for the loopback
track and once at `Stop` for both, which is how both files end with the same length.

### `FlushPeriodically()` — crash safety

```csharp
var now = _clock();
if (now - _lastFlush >= FlushInterval)
{
    // Updates the RIFF header so the file stays valid if the process dies.
    _writer.Flush();
    _lastFlush = now;
}
```

A WAV header holds two sizes (the whole file, and the audio data) that are only known at the end. NAudio's
`WaveFileWriter` writes zeros there at first and fills them in at `Dispose`. **Its `Flush()` also rewrites them
with the current sizes.** (Checked with NAudio 3.3.0, the version Earshot uses: after `Flush()` on a writer with 64
bytes of data, bytes 4–7 held 100 and bytes 40–43 held 64.) Flushing every 5 seconds gives two guarantees:

1. If Earshot is killed, the file on disk says it holds at least all but the last ~5 s. And
   `WavFile.RepairHeader` recovers the rest from the file length (see below).
2. A reader opening the file **while it is being recorded** (the live transcription, through `PcmTrackReader`)
   sees a header that covers all but the last ~5 s.

See [WAV file format](../08-concepts/wav-file-format.md) for the header layout.

### `ChangeInputFormat(format)` and `Dispose()`

`ChangeInputFormat` drains the old pipeline (so samples already queued are written) and builds a new one for the
new format. `Dispose` drains, disposes the `WaveFileWriter` (final header) and sets `_disposed`, after which every
method returns at once.

### SampleQueue (nested)

```csharp
private sealed class SampleQueue(WaveFormat format) : ISampleProvider
{
    private float[] _buffer = new float[SampleRate * 4];
    private int _start;
    private int _count;
    // ...
    public void Enqueue(ReadOnlySpan<float> samples)
    {
        if (_start + _count + samples.Length > _buffer.Length)
        {
            // Compact, growing if needed.
            var size = Math.Max(_buffer.Length, (_count + samples.Length) * 2);
            var next = size == _buffer.Length ? _buffer : new float[size];
            Array.Copy(_buffer, _start, next, 0, _count);
            _buffer = next;
            _start = 0;
        }

        samples.CopyTo(_buffer.AsSpan(_start + _count));
        _count += samples.Length;
    }

    public int Read(Span<float> buffer)
    {
        var read = Math.Min(buffer.Length, _count);
        _buffer.AsSpan(_start, read).CopyTo(buffer);
        _start += read;
        _count -= read;
        if (_count == 0) _start = 0;
        return read;
    }
}
```

A minimal FIFO of floats: `_start` is where unread data begins, `_count` how much there is. When the end of the
array is reached, the unread data is moved to the front (compacted), and the array doubles only if it is truly
too small. `Read` returns fewer samples than asked (even zero) when the queue runs dry — for an
`ISampleProvider`, returning 0 means "nothing more now", which ends `Drain`'s loop. Initial capacity: 64,000
floats.

## WavFile

[`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) — static helpers that work on whole files. Format
background: [WAV file format](../08-concepts/wav-file-format.md).

| Method | Called by | Purpose |
|---|---|---|
| `RepairHeader(path)` | `SessionTranscriber` (before transcribing each track, and in record-only mode), `earshot recordings export` | Fix the sizes in the header from the real file length. Returns true when the data size changed. |
| `Truncate(path, duration)` | `SessionTranscriber.CutTracks` (`SessionInfo.CutTo`: after a sleep or, with `Trigger.CutAfterRelease`, the release of the microphone) | Cut the file to its first `duration`. |
| `ConvertToWhisperFormat(input, output)` | `earshot transcribe`, `VoiceTeacher` | Any audio file → 16 kHz mono 16-bit WAV. |
| `WriteClip(input, output, from, to)` | `earshot transcribe --from --to` | Copy a time range of a PCM WAV; returns the real start. |
| `IsWhisperFormat(path)` | `earshot transcribe` | Is the file already 16 kHz mono 16-bit PCM? |

### `RepairHeader(path)`

```csharp
using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
if (!TryReadRiffHeader(stream)) return false;

foreach (var chunk in ReadChunks(stream))
{
    if (chunk.Id == "data")
    {
        var actualData = stream.Length - chunk.Body;
        actualData -= actualData % 2; // whole 16-bit samples
        var actualRiff = stream.Length - 8;
        var changed = chunk.Size != actualData;

        Span<byte> value = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualData, uint.MaxValue));
        stream.Position = chunk.Start + 4;
        stream.Write(value);

        stream.Position = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualRiff, uint.MaxValue));
        stream.Write(value);
        return changed;
    }
}

return false;
```

- `FileShare.None`: nobody else may touch the file while its header is rewritten.
- The `data` chunk is assumed to be the **last** chunk (true for Earshot's tracks): everything from its body to the
  end of the file is audio.
- `actualData % 2`: a crash can leave half a sample at the end; the size is rounded down to whole 16-bit samples
  (test `Repair_counts_whole_samples_only`).
- Both sizes are written: the `data` size at `chunk.Start + 4`, the RIFF size (file length − 8) at offset 4.
- Sizes are clamped to `uint.MaxValue` (a WAV cannot describe more than 4 GiB; at 115 MB/hour a track would need
  about 37 hours to get there).

### `Truncate(path, duration)` and `NewLength`

```csharp
using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    if (!TryReadRiffHeader(stream) || NewLength(stream, duration) is not { } newLength)
    {
        return false;
    }

    stream.SetLength(newLength);
}

RepairHeader(path);
return true;
```

`NewLength` walks the chunks: it reads `byteRate` and `blockAlign` from the `fmt ` chunk, then at the `data`
chunk computes `keep = duration × byteRate`, rounded down to a whole block (`keep -= keep % blockAlign`). It
returns null — "do nothing" — when the file is already shorter, when the `fmt ` chunk did not come before `data`,
or when there is no `data` chunk. Then `SetLength` cuts the file and `RepairHeader` fixes both sizes.

Why it exists: commit `d6fa32d` (2026-12-04), *"End the meeting where a sleep or hibernation began instead of
padding it with silence"*. While the computer slept the `Stopwatch` kept running, so on wake-up the tracks were
padded with the whole pause in silence. The engine now notices the gap and cuts that silence off with `Truncate`
(see [Pipeline](core-pipeline.md)).

### `TryReadRiffHeader`, `ReadChunks`, `RiffChunk`

```csharp
private static bool TryReadRiffHeader(FileStream stream)
{
    if (stream.Length < 44) return false;

    Span<byte> header = stackalloc byte[12];
    stream.ReadExactly(header);
    return header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8);
}

private static IEnumerable<RiffChunk> ReadChunks(FileStream stream)
{
    var header = new byte[8];
    while (stream.Position + 8 <= stream.Length)
    {
        var start = stream.Position;
        stream.ReadExactly(header);
        var chunk = new RiffChunk(Encoding.ASCII.GetString(header, 0, 4), start, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
        yield return chunk;
        stream.Position = chunk.Start + 8 + chunk.Size + (chunk.Size % 2);
    }
}

private readonly record struct RiffChunk(string Id, long Start, uint Size)
{
    public long Body => Start + 8;
}
```

- A file shorter than the 44-byte canonical header, or that does not say `RIFF....WAVE`, is left alone (the test
  `Files_they_cannot_read_are_left_as_they_are` includes an AVI file, which is also RIFF).
- `ReadChunks` is an **iterator** (`yield return`): it hands each chunk to the caller with the stream positioned
  at the chunk's body, so the caller can read it (as `NewLength` reads the `fmt ` body). When the caller asks for
  the next chunk, it jumps over the body **and the pad byte** of an odd-sized chunk (RIFF aligns chunks to 2 bytes;
  test `Repair_and_truncate_skip_other_chunks_with_their_padding`).
- `"RIFF"u8` is a C# 11 UTF-8 string literal: a `ReadOnlySpan<byte>` with no allocation.

The three methods were unified by commit `c0fd801` ("one reading of the RIFF header and chunks for repairing and
cutting a WAV").

### `ConvertToWhisperFormat(input, output)`

```csharp
using WaveStream reader = Path.GetExtension(input).Equals(".wav", StringComparison.OrdinalIgnoreCase)
    ? new WaveFileReader(input)
    : new MediaFoundationReader(input);
ISampleProvider samples = new MonoMixProvider(reader.ToSampleProvider());
if (samples.WaveFormat.SampleRate != TrackWriter.SampleRate)
{
    samples = new WdlResamplingSampleProvider(samples, TrackWriter.SampleRate);
}

WaveFileWriter.CreateWaveFile16(output, samples);
```

WAV files are read directly; anything else (mp3, m4a, ...) goes through **Media Foundation**, Windows' media
framework, which has the decoders. Then: to float samples, to mono (`MonoMixProvider`, below), resample to 16 kHz
if needed, and write as 16-bit PCM.

`MonoMixProvider` (nested, private) is the pull-style version of `SampleConverter.ToMono`: it reads
`buffer.Length × channels` interleaved floats from its source and returns their per-frame average.

### `WriteClip(input, output, from, to)`

```csharp
using var reader = new WaveFileReader(input);
var format = reader.WaveFormat;
long Offset(TimeSpan time) =>
    Math.Clamp((long)(Math.Max(0, time.TotalSeconds) * format.AverageBytesPerSecond) / format.BlockAlign * format.BlockAlign, 0, reader.Length);

var start = Offset(from);
var end = Math.Max(start, to is { } t ? Offset(t) : reader.Length);
// ... copies [start, end) in 64 KB blocks into a new WaveFileWriter ...
return TimeSpan.FromSeconds((double)start / format.AverageBytesPerSecond);
```

Times become byte offsets aligned to a whole block (a frame), clamped to the file. It returns where the clip
**really** starts, so `earshot transcribe --from 12:20` can print timestamps on the meeting's clock.

### `IsWhisperFormat(path)`

True when the file opens as WAV and is PCM, 16,000 Hz, 1 channel, 16 bits. A `FormatException` (not a WAV)
gives false.

## PcmTrackReader

Also in `WavFile.cs`. Random access to a **16-bit mono PCM** WAV as float samples. Used by every component that
reads a track: Whisper chunks, diarization windows, voice prints.

```csharp
internal static readonly TimeSpan LiveMargin = TimeSpan.FromSeconds(30);

public PcmTrackReader(string path)
{
    _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    try
    {
        _reader = new WaveFileReader(_stream);
    }
    catch
    {
        _stream.Dispose();
        throw;
    }

    var format = _reader.WaveFormat;
    if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels != 1)
    {
        _reader.Dispose();
        _stream.Dispose();
        throw new InvalidDataException($"'{Path.GetFileName(path)}' must be 16-bit mono PCM.");
    }

    SampleRate = format.SampleRate;
    SampleCount = _reader.Length / 2;
}
```

- `FileShare.ReadWrite | FileShare.Delete`: the file may **still be written** by `TrackWriter` (live
  transcription), and may be deleted (a discarded meeting) while open. Without `ReadWrite`, opening a file another
  handle is writing fails with a sharing violation.
- `SampleCount` comes from the header's data size. For a live track, that is what the last flush covered (up to
  5 s behind).
- `LiveMargin` (30 s): while a meeting is recorded, the transcription and diarization leave the last 30 seconds
  alone — "it is still being written, and speech that goes on may lengthen what ends there" (the XML comment).
  The value was named once in commit `37bc899`.

| Member | What it does |
|---|---|
| `OpenWhisperTrack(path)` | Opens and checks the rate is `TrackWriter.SampleRate` (16 kHz), or throws `InvalidDataException("Expected 16000 Hz audio.")`. Unified by commit `2b6af4f`. |
| `Read(TimeSpan start, TimeSpan length)` | Converts both to sample counts (rounded **down**) and calls the other overload. |
| `Read(long startSample, int count)` | Clamps to the track, reads the bytes (looping until done or EOF), converts each int16 to float (÷ 32768). |
| `Duration`, `SampleRate`, `SampleCount` | As read from the header. |

## MeetingAudioExporter

[`MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) — static. Saves the
meeting's audio **next to its transcript**, with the same name: `0902-teams.md` gets `0902-teams.mp3` (both sides
mixed), `0902-teams.me.mp3` and `0902-teams.others.mp3`, as `Output.TranscriptAudio` asks. Introduced by commit
`18d918e` (2026-12-03). Format background: [MP3 and audio compression](../08-concepts/mp3-and-audio-compression.md).

```csharp
/// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
private const int Mp3SampleRate = 32000;

/// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
private const int Mp3BitRate = 48000;

private static readonly string[] Extensions = [".mp3", ".wav"];
```

### `Export(session, basePath, kinds, format)`

```csharp
var written = new List<string>();
foreach (var kind in kinds.Distinct(StringComparer.OrdinalIgnoreCase))
{
    var tracks = Tracks(session, kind);
    if (tracks.Count == 0) continue;

    try
    {
        written.Add(Write(tracks, basePath + Suffix(kind), format));
    }
    catch (Exception ex)
    {
        Log.Error($"Session {session.Id}: could not save the {kind.ToLowerInvariant()} audio next to the transcript.", ex);
        Log.Exception("Saving the audio next to the transcript failed.", ex);
    }
}

return written;
```

The rule in its XML comment: *"a failure is logged without throwing: the transcript must never be lost because
of its audio."* `basePath` is the transcript path without extension. Called by `TranscriptWriter.Write` (through a
callback from `SessionTranscriber.WriteTranscript`), by `SaveRecordingOnly` (record-only mode, base name
`meeting` in the session folder), and by `earshot recordings export`.

| Helper | What it does |
|---|---|
| `Suffix(kind)` | `"Me"` → `.me`, `"Others"` → `.others`, anything else (`"Meeting"`) → no suffix. Case-insensitive. |
| `Tracks(session, kind)` | `Me` → the Me tracks, `Others` → the Others tracks, `Meeting` → all tracks, unknown kind → none. Only files that exist (`others.wav` may be missing). |
| `FilesOf(transcriptPath)` | Every `<base>{"", .me, .others}{.mp3, .wav}` that exists. Used by retention to delete them with the transcript, and by `recordings export` to skip meetings that already have audio. |

### `Write` and `EncodeMp3`

```csharp
if (format == AudioFileFormat.Mp3)
{
    var mp3 = pathWithoutExtension + ".mp3";
    try
    {
        EncodeMp3(tracks, mp3);
        return mp3;
    }
    catch (Exception ex)
    {
        // Windows "N" editions ship without Media Foundation: fall back to WAV.
        SafeFile.TryDelete(mp3);
        Log.Error($"MP3 encoding failed; saving {Path.GetFileName(pathWithoutExtension)} as WAV instead.", ex);
        Log.Exception("MP3 encoding failed.", ex);
    }
}

var wav = pathWithoutExtension + ".wav";
try
{
    using var mix = new Mix(tracks);
    WaveFileWriter.CreateWaveFile16(wav, mix.Provider);
    return wav;
}
catch
{
    SafeFile.TryDelete(wav); // a header-only file would pass for the audio
    throw;
}
```

```csharp
private static void EncodeMp3(IReadOnlyList<string> tracks, string path)
{
    MediaFoundationApi.Startup();
    using var mix = new Mix(tracks);
    var pcm = new WdlResamplingSampleProvider(mix.Provider, Mp3SampleRate).ToWaveProvider16();
    MediaFoundationEncoder.EncodeToMp3(pcm, path, Mp3BitRate);
}
```

- MP3 encoding uses the **Windows MP3 encoder** through Media Foundation — no encoder library is shipped.
  Windows "N" editions lack Media Foundation unless the Media Feature Pack is installed, so a failure falls back
  to WAV, and a half-written MP3 is deleted.
- The 16 kHz mix is **upsampled to 32 kHz** first, because the MP3 standard's MPEG-1 Layer III rates (the ones the
  Windows encoder accepts, per the code comment) are 32, 44.1 and 48 kHz. Upsampling adds no information; it only
  satisfies the encoder.
- 48 kbps × 3,600 s ÷ 8 = 21.6 MB per hour. The test `Mp3_audio_is_much_smaller_than_wav` checks a 3-second file
  is between 1 KB and 40 KB (the comment says ~18 KB; WAV would be 96 KB).
- A failing WAV write deletes the file: a file with only a header "would pass for the audio".

### Mix and Sum (nested)

```csharp
private sealed class Mix : IDisposable
{
    private readonly List<WaveFileReader> _readers = [];

    public Mix(IReadOnlyList<string> tracks)
    {
        try
        {
            foreach (var track in tracks) _readers.Add(new WaveFileReader(track));

            var sources = _readers.Select(r => r.ToSampleProvider()).ToList();
            if (sources.Any(s => !s.WaveFormat.Equals(sources[0].WaveFormat)))
            {
                throw new InvalidDataException("The tracks have different formats.");
            }

            Provider = sources.Count == 1 ? sources[0] : new Sum(sources);
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    // ...
}
```

The XML comment states the key insight: *"The tracks played together: they share the session's clock, so mixing
them is just adding them."* No time alignment is needed **because** `DualTrackRecorder` already aligned the files
sample by sample. The constructor disposes the readers it already opened if anything fails (a classic pattern
for constructors that acquire several resources).

```csharp
private sealed class Sum(IReadOnlyList<ISampleProvider> sources) : ISampleProvider
{
    // ...
    public int Read(Span<float> buffer)
    {
        // ... grow _scratch ...
        buffer.Clear();
        var longest = 0;
        foreach (var source in sources)
        {
            var scratch = _scratch.AsSpan(0, buffer.Length);
            var read = 0;
            while (read < scratch.Length)
            {
                var count = source.Read(scratch[read..]);
                if (count == 0) break;
                read += count;
            }

            for (var i = 0; i < read; i++) buffer[i] += scratch[i];
            longest = Math.Max(longest, read);
        }

        return longest;
    }
}
```

Each source is read until the buffer is full or it ends, then added into the output. A track that ended early
contributes zeros, and the mix lasts as long as the **longest** track (test `The_mix_lasts_as_long_as_the_longest_track`).

Why not NAudio's `MixingSampleProvider`? The XML comment: *"it needs System.Numerics.Tensors, which the trimmed
executable does not carry."* `earshot.exe` is published **trimmed** (unused code removed, see
[.NET publishing](../02-fundamentals/06-dotnet-publishing.md)), and that dependency was not kept.

> ⚠️ **Watch out.** `Sum` adds without lowering the volume. If you and another person both speak at full volume at
> the same instant, the sum can go past 1.0 and the 16-bit conversion clips it. For normal speech levels this
> rarely happens.

---

## ReplayRecording and ReplayTrack

[`ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs). For trying Earshot end to end
without a real call: a recorded meeting plays again **as the meeting being recorded**, so the real engine, live
transcription, task detection, tray and app all run on it. Only in a test copy of Earshot.

`ReplayTrack` (internal) copies one recorded WAV into another folder up to a moment: `WriteUpTo(at)` reads from
the source with NAudio's `WaveFileReader` and appends whole blocks to a `WaveFileWriter`, then flushes it (so a
`PcmTrackReader` sees the new length). `Level` is the peak of what was just written (16-bit only), for the meters.
`TaskReplay` (`earshot tasks replay`) uses it too.

`ReplayRecording` is an `IMicUsageSource` and an `IMeetingTitleSource` (see [Detection](core-detection.md)), and
makes the recorder:

| Member | What it does |
|---|---|
| `FromEnvironment()` | Null unless `EARSHOT_HOME` **and** `EARSHOT_REPLAY` (a recorded meeting's folder) are set. Loads that folder's `session.json` (or throws); `EARSHOT_REPLAY_SPEED` (above 0, at most 20; default 1) and `EARSHOT_REPLAY_MINUTES` (plays only the first minutes). |
| `GetActive()` | The fake app `meeting-replay` holds the microphone from 3 s after start (`StartDelay`) until the meeting has played. |
| `WindowTitles(app)`, `Title` | The recorded meeting's title (or its id), as the window of its app. |
| `CreateRecorder()` | A nested `Recorder` (`IAudioRecorder`): `Start(directory)` opens one `ReplayTrack` per existing track and writes them every 500 ms up to `Elapsed` (wall time × speed, at most the meeting's length); `MicLevel` / `SystemLevel` are the tracks' `Level`; `Stop()` writes up to `Elapsed` once more and closes them. |

The engine then sees a normal meeting: it starts, grows, ends when the fake app lets go of the microphone, and is
transcribed. `RunCommand` uses it only in a test copy, never in the real install
([CLI: program and commands](cli-program-and-commands.md)).

## What if...?

| Situation | What happens | Where |
|---|---|---|
| The computer has no output device, or loopback fails to start | Warning "System audio capture unavailable, recording the microphone only"; `others.wav` deleted; the meeting has only the *Me* track. | `DualTrackRecorder.Start` |
| No microphone at all | `InvalidOperationException("No microphone found.")`; the engine logs "Could not start recording", deletes the session and retries every 30 s while the app holds the microphone. | `CaptureTrack.StartCapture`, `RecordingEngine.StartSession` |
| `Audio.MicDevice` names a device that is not connected | Warning "Microphone 'X' not found (unplugged, disabled or renamed): using the Windows default." Recording continues on the default. | `CaptureTrack.StartCapture` |
| A USB headset is unplugged mid-meeting | Its capture raises `RecordingStopped`; after 1 s the track restarts on the device that matches its selector, or the default. The time without capture becomes silence at the next buffer. | `HandleStopped`, `ScheduleRestart`, `TrackWriter.Write` |
| A Bluetooth headset connects and Windows makes it the default output | Unless `Audio.SystemDevice` is set: `DefaultDeviceChanged` (render, multimedia) → the loopback moves to it. With `Audio.FollowAppOutput` on, only while the meeting app's output is unknown; once it is known, the loopback follows the app instead. | `OnDefaultDeviceChanged` |
| The meeting app switches to another microphone | Detection sees the new device id → engine calls `SwitchMicrophone` → the *Me* track moves. | `RecordingEngine.FollowDevices`, `SwitchMicrophone` |
| The meeting app switches to another output (speakers → headset) | With `Audio.FollowAppOutput` on: Detection sees the app playing on the new output → engine calls `SwitchOutput` → the *Others* loopback moves; same session, same clock (unless `Audio.SystemDevice` pins one). Off (the default): the loopback stays on the Windows default output. | `RecordingEngine.FollowDevices`, `SwitchOutput` |
| A device keeps dropping right after each restart | After 20 restarts in a row: "Me capture gave up after 20 restarts in a row." The track stops growing until `Stop` pads it. | `RestartBudget`, `ScheduleRestart` |
| The restart one second after an unplug fails (no device yet) | Logged "Could not restart ... capture."; no further restart is scheduled. A track that follows the default comes back when Windows announces a new default; a pinned or app-chosen device does not. | `ScheduleRestart` (see the findings) |
| Windows raises the default-device change several times | `SwitchTo` checks whether it already captures the target and returns. | `SwitchTo` |
| An old capture delivers a buffer after being replaced | Dropped (`ReferenceEquals(sender, _capture)`). | `OnData` |
| Earshot is killed mid-meeting | The WAV header is at most ~5 s stale. On the next start the engine resumes the session (status `Recording` → pending), and `SessionTranscriber` calls `RepairHeader` before transcribing. | `FlushPeriodically`, `RecoverUnfinished`, `RepairHeader` |
| The computer sleeps during a meeting | The `Stopwatch` keeps counting, so on wake-up the tracks would be padded with the pause; the engine detects a gap of over 60 s between its checks, ends the meeting at the last check and calls `Truncate` to cut the padding. | `RecordingEngine.EndSessionAfterSleep`, `WavFile.Truncate` |
| Nobody plays any sound for an hour | Loopback delivers nothing; the 2 s timer keeps writing zeros, so `others.wav` grows and its header is flushed. | `_padTimer`, `PadToClock` |
| Windows "N" edition (no Media Foundation) | MP3 export fails → falls back to `.wav` next to the transcript; `earshot transcribe` of an `.mp3` input fails (needs Media Foundation to decode). | `MeetingAudioExporter.Write`, `WavFile.ConvertToWhisperFormat` |
| Saving the audio next to the transcript fails for any reason | Logged; the transcript is written anyway. | `MeetingAudioExporter.Export` |
| `others.wav` is missing when exporting | `Meeting` = the *Me* track alone; `Others` skipped. | `Tracks` |

## Settings that affect this module

| Key | Default | Effect | When it applies |
|---|---|---|---|
| `Audio.MicDevice` | empty | Pins the microphone (id or part of its name). Empty = the meeting app's microphone, else the default communications microphone. A pinned microphone is never moved. | Next meeting (the recorder factory reads `options.Audio` each time; `LiveConfig` swaps the `Audio` section live). |
| `Audio.CaptureSystemAudio` | `true` | Record `others.wav` by loopback. | Next meeting. |
| `Audio.SystemDevice` | empty | Pins the output device to loop back (id or part of its name). Empty = the default multimedia output, or the output the meeting app plays on with `Audio.FollowAppOutput`; either is followed when it changes. A pinned output is never moved. | Next meeting. |
| `Audio.FollowAppOutput` | `false` | Loop back the output the meeting app plays on (a headset picked only in Teams) and follow it mid-call, instead of the Windows default output. Ignored when `Audio.SystemDevice` is set. | Next poll of the engine (it reads the option each time). |
| `Audio.KeepAudio` | `true` | Keep `me.wav` / `others.wav` after transcription (until retention). With record-only and `false`, the WAVs are deleted once the exported audio was saved. | Next transcription. |
| `Output.TranscriptAudio` | `["Meeting"]` | Which files go next to the transcript: `Meeting`, `Me`, `Others`, any combination, or `[]`. Validated by `ConfigValidator` (unknown kinds rejected). | Next transcript. |
| `Output.TranscriptAudioFormat` | `Mp3` | `Mp3` or `Wav`. | Next transcript. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | Where session folders (and tracks) are created. | **Restart only** (`LiveConfig.RestartOnly`). |

Hard-coded values (not settings): 16 kHz mono 16-bit output, 300 ms gap tolerance, 5 s header flush, 2 s loopback
padding, 100 ms microphone buffer, 1 s restart delay, 20 restarts in a row / 1 minute stable, MP3 32 kHz 48 kbps.

## Tests

| Test class / method | File | What it proves |
|---|---|---|
| `SampleConverterTests.Downmixes_float_stereo` | [`Audio/AudioTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioTests.cs) | Stereo float frames (0.5, −0.5) and (1, 0) become 0 and 0.5: averaging. |
| `SampleConverterTests.Converts_pcm16_and_pcm24` | same | ±16384 → ±0.5; 24-bit `00 00 40` → 0.5. |
| `SampleConverterTests.Recognizes_extensible_float` | same | `WaveFormatExtensible(48000, 32, 2)` is float; plain 16-bit is not. |
| `TrackWriterTests.Resamples_48k_stereo_to_16k_mono` | same | 1 s of 48 kHz stereo float → a 16 kHz mono file of ~1 s; `Level` > 0.4 for a 0.5 sine. |
| `TrackWriterTests.Fills_gaps_with_silence_to_stay_aligned_with_the_clock` | same | A 5 s hole is filled before the next buffer; `PadToClock` brings the file to 8 s. |
| `TrackWriterTests.Accepts_a_new_input_format_mid_track` | same | 0.5 s of 16 kHz int16 then 0.5 s of 48 kHz stereo float → ~1 s file. |
| `WavFileTests.Truncate_keeps_only_the_start_of_the_track` | same | 10 s → 4 s; a longer duration and a non-WAV file are left alone. |
| `WavFileTests.Repairs_a_header_left_unfinished_by_a_crash` | same | Zeroed sizes (offsets 4 and 40) are repaired; a second repair reports no change; 32,000 samples read back. |
| `WavFileTests.Repair_and_truncate_skip_other_chunks_with_their_padding` | same | A `LIST` chunk with an odd size before `fmt ` is skipped with its pad byte; truncation rounds to a whole sample. |
| `WavFileTests.Repair_counts_whole_samples_only` | same | 32,001 data bytes → size 32,000. |
| `WavFileTests.Files_they_cannot_read_are_left_as_they_are` | same | `data` before `fmt `, no `data`, under 44 bytes, `AVI ` instead of `WAVE`: bytes unchanged. |
| `WavFileTests.Reader_returns_requested_slice_and_clamps` | same | `PcmTrackReader` slices and clamps at the end. |
| `WavFileTests.Reading_by_time_rounds_down_to_whole_samples_as_before` | same | `Read(TimeSpan, TimeSpan)` gives exactly what the callers computed before it existed. |
| `WavFileTests.A_track_for_whisper_must_be_16_khz` | same | An 8 kHz file is refused and the file handle is released. |
| `WavFileTests.Detects_whisper_format`, `Converts_any_wav_to_16k_mono`, `Writes_a_clip_of_a_recording` | same | `IsWhisperFormat`, `ConvertToWhisperFormat` (44.1 kHz stereo float → 16 kHz mono), `WriteClip` (start returned, open end clamped). |
| `RestartBudgetTests` (3 tests) | [`Audio/RestartBudgetTests.cs`](../../../../tests/Earshot.Tests/Audio/RestartBudgetTests.cs) | Quick drops are given up after `max`; drops 5 min apart never are; a failed restart (no `Started`) counts in a row. |
| `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` | [`Audio/AudioDevicesTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioDevicesTests.cs) | On a machine with devices: the found `MMDevice` works after its enumerator is disposed and a GC; finding by id returns the same device. Returns early on machines without audio devices. |
| `TranscriptAudioTests.Meeting_audio_mixes_both_sides_on_the_same_clock` | [`Output/TranscriptAudioTests.cs`](../../../../tests/Earshot.Tests/Output/TranscriptAudioTests.cs) | Me speaks in second 1, Others in second 3: the mix has both, silence between; `FilesOf` finds the three files. |
| `TranscriptAudioTests.The_mix_lasts_as_long_as_the_longest_track`, `Mp3_audio_is_much_smaller_than_wav`, `Missing_tracks_and_unknown_kinds_are_skipped` | same | Mix length; MP3 size and duration (decoded with `MediaFoundationReader`); a missing `others.wav` and the unknown kind `Video` are skipped. |
| `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` | same | Retention deletes `.mp3`/`.me.wav`/`.others.mp3` beside an expired transcript, not unrelated `my-own.mp3`. |
| `RecordingEngineMicrophoneTests` (5 tests) | [`Pipeline/RecordingEngineMicrophoneTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineMicrophoneTests.cs) | The engine starts the recorder with the app's microphone id, and calls `SwitchMicrophone` (not a new session) when it changes. With `Audio.FollowAppOutput` on, the same for the output and `SwitchOutput` (`Records_the_other_participants_from_the_output_the_meeting_app_uses`, `Follows_the_meeting_app_to_another_output_without_a_new_session`); off, the output id stays null and is never switched (`By_default_the_other_participants_come_from_the_Windows_default_output_as_always`). Uses `FakeRecorder`. |
| `RecordingEnginePauseTests.Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it` | [`Pipeline/RecordingEnginePauseTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEnginePauseTests.cs) | A 45-minute clock jump ends the first meeting at the sleep and starts a second. |

All audio in tests is synthetic ([`AudioFactory`](../../../../tests/Earshot.Tests/Support/AudioFactory.cs): sines,
"words" of 0.35 s, silence): its comment says *"tests never use real recordings."* `DualTrackRecorder` itself has
no unit test: it needs real devices. Its behaviour was tested by hand, as several commit messages say ("Tested for
real by switching the default output between two devices during a recording").

## Self-check

1. Why does `DualTrackRecorder` start its `Stopwatch` before either capture, and what would go wrong if each
   track had its own clock?
   <details><summary>Answer</summary>Both tracks measure "where should my next sample go?" against the same
   zero. Two clocks started a few milliseconds apart would make the files disagree by that offset forever, and
   mixing or echo detection (which compares the two tracks line by line) would be off.</details>
2. The loopback track delivers no data for 40 seconds. Describe exactly how `others.wav` keeps growing.
   <details><summary>Answer</summary>The 2-second `_padTimer` calls `PadToClock`, which writes zeros up to
   `clock × 16000` samples and flushes the header every 5 s. When sound returns, `Write` checks the gap (under
   300 ms by then) and appends normally.</details>
3. Why is `OnStopped` handled with `Task.Run` instead of directly?
   <details><summary>Answer</summary>It is raised on the capture's own thread. Handling it disposes the capture,
   and disposing waits for that thread to end — a deadlock if done from that thread.</details>
4. A 24-bit sample arrives as bytes `00 00 C0`. What float does `SampleConverter` produce?
   <details><summary>Answer</summary>The bytes go to the top of an int: `0xC0000000` = −1,073,741,824;
   ÷ 2,147,483,648 = −0.5.</details>
5. After a crash, `me.wav` says its data is 3,200,000 bytes, but the file is 3,360,045 bytes long. What does
   `RepairHeader` write?
   <details><summary>Answer</summary>Data size = 3,360,045 − 44 = 3,360,001, rounded down to an even number:
   3,360,000. RIFF size = 3,360,045 − 8 = 3,360,037. It returns true (the data size changed).</details>
6. Why can `MeetingAudioExporter` mix the two tracks by simply adding samples?
   <details><summary>Answer</summary>The recorder already aligned them on one clock and wrote them in the same
   format (16 kHz mono 16-bit), so sample *n* of each file is the same instant.</details>
7. When does a microphone **not** follow the Windows default device?
   <details><summary>Answer</summary>When `Audio.MicDevice` pins one, when the meeting app's device was known at
   the start (`micDeviceId`), or after the first `SwitchMicrophone` call. Only a microphone chosen by nobody
   follows the default.</details>
8. Why is the MP3 encoded at 32 kHz when the tracks are 16 kHz?
   <details><summary>Answer</summary>The Windows MP3 encoder (MPEG-1 Layer III) accepts only 32, 44.1 or 48 kHz;
   32 kHz is the smallest, and upsampling 16 kHz speech to it loses nothing.</details>
