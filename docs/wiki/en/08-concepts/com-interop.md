# COM interop

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** COM is Windows' language-neutral way for programs to expose objects through interfaces
> (tables of function pointers, counted with `AddRef`/`Release`); *COM interop* is how .NET wraps those objects so
> C# can call them — and, for Earshot, how every Core Audio call reaches Windows.

## The problem it solves

Many Windows features are not plain C functions but **objects**: the audio device enumerator, an audio client, a
session manager, Media Foundation's encoders. They were written in C++ long before .NET, and must be usable from C,
C++, VB, scripting languages and .NET alike. COM (Component Object Model, 1993) defines a **binary** standard for
that: how an object's methods are laid out in memory, how it is created, how its lifetime is managed, how errors are
reported. .NET needs a bridge to treat such objects as .NET objects: that bridge is COM interop.

## Analogy

> 💡 **Analogy.** A library book with a sign-out card. Everyone who takes the book (a reference to the object) signs
> the card (`AddRef`); everyone who returns it crosses out their line (`Release`). When the card is empty, the library
> may throw the book away (the object frees itself). Where the analogy stops: nobody checks that you returned the
> book. Forget a `Release` and the object (and the device or memory it holds) lives until the process ends; call it
> twice and the object may be destroyed while someone else is still reading it.

## How it works

### The COM essentials

| Idea | What it is | Example in Core Audio |
|---|---|---|
| **Interface** | A table of function pointers (a *vtable*) with a fixed order; identified by a GUID, the **IID** | `IMMDeviceEnumerator` (IID `A95664D2-9614-4F35-A746-DE8DB63617E6`) |
| **IUnknown** | The base of every interface: `QueryInterface` (ask for another interface), `AddRef`, `Release` | — |
| **Class** | A creatable object, identified by a **CLSID** | `MMDeviceEnumerator` (CLSID `BCDE0395-E52F-467C-8E3D-C4579291692E`) |
| **Creation** | `CoCreateInstance(clsid, ..., iid)` returns an interface pointer; other objects are obtained from methods (`GetDefaultAudioEndpoint`, `Activate`) | — |
| **HRESULT** | Every method returns a 32-bit status: 0 = `S_OK`, negative = error (e.g. `0x88890004` *AUDCLNT_E_DEVICE_INVALIDATED*, as listed by Microsoft) | — |
| **Reference counting** | The object lives while its count is above zero | each `MMDevice`, session, enumerator |
| **Apartments** | Threading rules: an STA object must be called from the thread that created it; MTA objects from any thread | NAudio documents the STA/MTA pitfall (below) |
| **Callbacks** | You implement a COM interface and give it to Windows, which calls you (on its own threads) | `IMMNotificationClient` |

### How .NET wraps COM

Two generations exist:

1. **Built-in COM interop** (`[ComImport]` interfaces, `new SomeCoclass()`): the runtime creates a **Runtime
   Callable Wrapper** (RCW) per COM object. The RCW calls `Release` when it is garbage-collected — at a time you do
   not control — or when you call `Marshal.ReleaseComObject`. It relies on runtime code generation, which trimming and
   Native AOT do not like.
2. **Source-generated COM** (.NET 8+): interfaces marked `[GeneratedComInterface]` and a `StrategyBasedComWrappers`
   instance; the marshalling code is generated at compile time, so it works with trimming. Wrappers can be created as
   *unique instances* whose lifetime the caller controls (`Dispose`).

Earshot does not declare COM interfaces itself: it uses **NAudio 3.3.0**, which uses the second approach. Its
`ComActivation` class is documented as activating objects "via raw `CoCreateInstance`" and projecting them "onto
`GeneratedComInterfaceAttribute` wrappers using `StrategyBasedComWrappers`". Its remarks give the reasons:

> This is the modern replacement for the `new SomeComImportCoclass()` activation pattern. The legacy pattern produces
> a thread-affine RCW that fails with `InvalidComObjectException` when accessed across an apartment boundary [...]
> Returned objects own the underlying COM reference. Cast to `IDisposable` or use a `using` statement to release
> deterministically — the wrappers are produced with `CreateObjectFlags.UniqueInstance`, which means the caller is
> responsible for their lifetime.
> — NAudio.Wasapi 3.3.0, XML documentation of `ComActivation`

That is the rule Earshot follows everywhere: **dispose every NAudio Core Audio object as soon as you are done.**

### Errors

A failing HRESULT becomes a `COMException` (with `HResult` set) in .NET. Audio code meets them when a device
disappears mid-call, when the audio service restarts, or when a session vanishes while being read. Earshot catches
`COMException` at each boundary where "no answer this time" is acceptable.

### Callbacks and threads

When Windows calls a COM callback you registered (a device-change notification), it calls on **its** thread, not
yours. You must return quickly, must not block on locks that the audio system may need, and must not tear down the
object that is calling you. The pattern: copy the information, schedule the work elsewhere (`Task.Run`), return.

```mermaid
sequenceDiagram
    participant C as Earshot code
    participant N as NAudio wrapper
    participant W as Windows COM object
    C->>N: new MMDeviceEnumerator()
    N->>W: CoCreateInstance(CLSID, IID) → pointer (refcount 1)
    C->>N: GetDefaultAudioEndpoint(...)
    N->>W: vtable call → IMMDevice* (refcount 1)
    N-->>C: MMDevice (owns that reference)
    C->>N: enumerator.Dispose()
    N->>W: Release() on the enumerator
    Note over C,W: the MMDevice stays valid: it holds its own reference
    C->>N: device.Dispose()
    N->>W: Release() on the device → freed
```

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`AudioDevices`](../03-modules/core-audio.md#audiodevices) | Creates and disposes an `MMDeviceEnumerator` per call; disposes every `MMDevice` it does not return. Commit `0ef35d3`: "looking up a device releases its MMDeviceEnumerator at once instead of leaving it to the finalizer (every capture start and device switch made one)". The comment: "Disposed here: a device it returns holds a COM reference of its own." |
| `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` | Proves that point: after the enumerator is gone and a forced `GC.Collect()`, the device still works (`CreateAudioClient().MixFormat`). |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) | `using` on the enumerator, each device and each session (`using var session = sessions[i]`); catches `COMException` and logs it at most once per 10 minutes. |
| [`DualTrackRecorder`](../03-modules/core-audio.md#dualtrackrecorder) | Registers a notification client (a COM callback) with `useSynchronizationContext: false`; its handler only reads state and hands the switch to `Task.Run`. Catches `COMException` when registering and when stopping a capture. |
| [`CaptureTrack`](../03-modules/core-audio.md#capturetrack-nested-in-dualtrackrecorder) | Does **not** dispose the `MMDevice` it captures from: "the capture keeps using the device's audio client". |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | `MediaFoundationApi.Startup()` then `MediaFoundationEncoder.EncodeToMp3`: Media Foundation is COM too. |
| `RecordingViewModel` (App) | Catches `COMException` when listing microphones, so the settings page opens even if the audio service is down. |

Earshot also calls plain Win32 **functions** (not COM) — `OpenProcess`, `QueryFullProcessImageName`, `EnumWindows` —
through [P/Invoke](p-invoke.md), which is a different mechanism.

## 🧪 Try it

COM objects are easy to touch from PowerShell, which wraps them automatically. This uses the Windows Shell's COM
object (it has a ProgID, so `New-Object -ComObject` can create it) and releases it explicitly:

```powershell
$shell = New-Object -ComObject Shell.Application
[System.Runtime.InteropServices.Marshal]::IsComObject($shell)     # True: an RCW
$shell.Windows().Count                                            # open Explorer windows, via COM calls
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) # remaining reference count: 0
```

To see a `COMException` from Core Audio, use the endpoint program in
[Audio endpoints and sessions](audio-endpoints-and-sessions.md#-try-it) and ask for a device id that does not exist:
`enumerator.GetDevice("{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}")`. Expect an exception carrying
the failing HRESULT rather than a null result. (`AudioDevices.Find` never calls `GetDevice`: it enumerates the
active devices and compares ids and names, which also lets the user type only part of a name.)

## Going deeper

- 📚 [Component Object Model (COM)](https://learn.microsoft.com/windows/win32/com/component-object-model--com--portal) (Microsoft Learn)
- 📚 [COM interop in .NET](https://learn.microsoft.com/dotnet/standard/native-interop/cominterop) and [COM source generation](https://learn.microsoft.com/dotnet/standard/native-interop/comwrappers-source-generation)
- 📚 [Runtime Callable Wrapper](https://learn.microsoft.com/dotnet/standard/native-interop/runtime-callable-wrapper)
- 📚 [MMDevice API](https://learn.microsoft.com/windows/win32/coreaudio/mmdevice-api)

## Self-check

1. What happens if a COM reference is never released?
   <details><summary>Answer</summary>The object's count never reaches zero: it (and whatever it holds, such as a device
   handle or audio client) lives until the process ends, or until a finalizer gets to it.</details>
2. In `AudioDevices.Find`, the enumerator is disposed before the method returns a device. Why is the device still
   usable?
   <details><summary>Answer</summary>The device wrapper owns its own reference to the `IMMDevice`; releasing the
   enumerator only drops the enumerator's reference.</details>
3. Why does NAudio 3 use source-generated COM wrappers instead of classic RCWs?
   <details><summary>Answer</summary>Classic RCWs are thread-affine (they fail across apartments), are released by the
   GC at unpredictable times, and need runtime code generation. Generated wrappers work across threads, are released
   with `Dispose`, and survive trimming — which matters for Earshot's trimmed `earshot.exe`.</details>
4. Why does `DualTrackRecorder`'s device-change handler use `Task.Run` instead of switching the capture directly?
   <details><summary>Answer</summary>It is a COM callback on a Windows audio thread; switching opens and closes devices
   and takes locks. Blocking that thread can stall the audio system.</details>
5. How does a failing HRESULT show up in C#?
   <details><summary>Answer</summary>As a `System.Runtime.InteropServices.COMException` whose `HResult` holds the
   code.</details>
