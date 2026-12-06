# P/Invoke

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** P/Invoke ("platform invoke") lets C# call a function exported by a native Windows DLL
> (`kernel32.dll`, `user32.dll`...) by declaring it with `[DllImport]`, while .NET converts the arguments between
> managed and native forms (*marshaling*).

## The problem it solves

.NET covers most of what a program needs, but not everything Windows can do. Earshot needs a few Windows features
that have no .NET API:

- tie a child process's life to its own (a **job object**);
- know when the console window is closed, so it can finalize the recording;
- register a **global hotkey** for screenshots;
- let another process take the foreground;
- store API keys in the **Credential Manager**;
- read window titles and find a process's parent.

These features exist as C functions in Windows DLLs. P/Invoke is the bridge to them.

## Analogy

> 💡 **Analogy.** Calling a native function is like phoning an office abroad through an interpreter. You say what
> you want in C#; the interpreter (the marshaler) translates names, numbers and text into the other office's
> format and translates the answer back. You must tell the interpreter the exact format the other side expects
> (struct layout, string encoding, the size of a "yes/no").
>
> Where it stops working: a real interpreter would ask if something sounds wrong. The marshaler does not: give it a
> wrong declaration and the program reads garbage or crashes, with no helpful error.

## How it works

### A declaration

```csharp
// ChildProcessJob.cs
[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AssignProcessToJobObject(nint job, nint process);
```

| Part | Meaning |
|---|---|
| `[DllImport("kernel32.dll")]` | The DLL that exports the function. .NET loads it on the first call. |
| `static extern` | No body in C#: the body is the native function. |
| Method name | Must match the export name, unless `EntryPoint = "..."` is given. |
| `nint` (or `IntPtr`) | A pointer-sized integer: the right type for handles (`HANDLE`, `HWND`). |
| `SetLastError = true` | Right after the call, .NET saves Windows' "last error" code, so `Marshal.GetLastWin32Error()` can read it. |
| `[return: MarshalAs(UnmanagedType.Bool)]` | The native function returns a 4-byte `BOOL` (0 or not 0); convert it to C# `bool`. |

### Calling it

```mermaid
sequenceDiagram
    participant CS as "C# code"
    participant M as "Marshaler (stub)"
    participant DLL as "kernel32.dll"
    CS->>M: AssignProcessToJobObject(job, process.Handle)
    M->>M: copy/convert arguments
    M->>DLL: native call
    DLL-->>M: BOOL (int)
    M->>M: save last error (SetLastError = true)
    M-->>CS: bool
```

### Strings

Windows functions often come in two versions: `...A` (ANSI) and `...W` (UTF-16, "wide"). Earshot always uses the
wide version, either by name or with `CharSet.Unicode`:

```csharp
// ChildProcessJob.cs
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
private static extern nint CreateJobObjectW(nint attributes, string? name);

// WindowTitleSource.cs
[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
```

A `string` goes in as a read-only native string. To get text **back**, pass a `StringBuilder` with enough capacity:
the native code writes into its buffer.

### Structs

When a native function takes a struct, the C# struct must have the **same fields, in the same order, with the same
sizes**. `[StructLayout(LayoutKind.Sequential)]` tells .NET to keep the order as written:

```csharp
// ChildProcessJob.cs
[StructLayout(LayoutKind.Sequential)]
private struct BasicLimitInformation
{
    public long PerProcessUserTimeLimit;
    public long PerJobUserTimeLimit;
    public uint LimitFlags;
    public nuint MinimumWorkingSetSize;
    public nuint MaximumWorkingSetSize;
    public uint ActiveProcessLimit;
    public nuint Affinity;
    public uint PriorityClass;
    public uint SchedulingClass;
}
```

This mirrors `JOBOBJECT_BASIC_LIMIT_INFORMATION` field by field: `LARGE_INTEGER` → `long`, `DWORD` → `uint`,
`SIZE_T` / `ULONG_PTR` → `nuint`. `ExtendedLimitInformation` then nests it, plus `IoCounters` and four `nuint`
memory fields, exactly like `JOBOBJECT_EXTENDED_LIMIT_INFORMATION`.

### Worked example: turning on "kill on job close"

`SetInformationJobObject` takes an untyped pointer and a length, so Earshot copies the struct to native memory
itself:

```csharp
// ChildProcessJob.cs, Create
var job = CreateJobObjectW(0, null);
if (job == 0)
{
    return 0;
}

var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose } };
var size = Marshal.SizeOf<ExtendedLimitInformation>();
var buffer = Marshal.AllocHGlobal(size);
try
{
    Marshal.StructureToPtr(info, buffer, false);
    if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)size))
    {
        CloseHandle(job);
        return 0;
    }
}
finally
{
    Marshal.FreeHGlobal(buffer);
}

return job; // never closed: Windows closes it when Earshot exits, which kills the children
```

Line by line:

1. `CreateJobObjectW(0, null)`: no security attributes, no name. Returns a handle, or 0 on failure.
2. Fill the struct: only `LimitFlags = KillOnJobClose` (`0x2000`, `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`).
3. `Marshal.SizeOf<T>()`: the **native** size of the struct, which Windows checks against the length argument.
4. `AllocHGlobal` + `StructureToPtr`: copy the struct to unmanaged memory the GC will not move.
5. `JobObjectExtendedLimitInformation = 9`: the "information class" number from the Windows headers.
6. `FreeHGlobal` in `finally`: unmanaged memory is never freed by the GC.
7. On failure, `CloseHandle(job)` to not leak it. On success, the handle is kept for the process's whole life.

### Pinning managed memory

The alternative to copying is **pinning**: telling the GC not to move an array while native code reads it.
`ApiKeyVault` pins the key's bytes while `CredWriteW` reads them, and wipes them right after:

```csharp
// ApiKeyVault.cs, Save (shortened)
var blob = Encoding.UTF8.GetBytes(key);
var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
try
{
    var credential = new Credential
    {
        // ...
        CredentialBlobSize = (uint)blob.Length,
        CredentialBlob = handle.AddrOfPinnedObject(),
        // ...
    };
    if (!CredWriteW(ref credential, 0))
    {
        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
    }
}
finally
{
    CryptographicOperations.ZeroMemory(blob);
    handle.Free();
}
```

`SetLastError = true` on `CredWriteW` is what makes `Marshal.GetLastWin32Error()` meaningful here: without it, a later
call made by the runtime could overwrite Windows' last error.

### Callbacks: native code calling C#

Some functions call **you** back. You pass a C# delegate; the marshaler gives native code a function pointer to a
stub that calls the delegate.

The crucial question is **how long** native code keeps that pointer:

| Function | Keeps the pointer | What Earshot does |
|---|---|---|
| `EnumWindows(callback, 0)` (`WindowTitleSource`) | Only during the call | Passes a lambda directly. It cannot be collected while `EnumWindows` runs. |
| `SetConsoleCtrlHandler(handler, true)` (`ConsoleWindow`) | Until removed, called later from another thread | Stores the delegate in a **static field** so it lives as long as the process. |

```csharp
// ConsoleWindow.cs
// Kept alive for the lifetime of the process (the OS calls it from another thread).
private static HandlerRoutine? _closeHandler;

private delegate bool HandlerRoutine(int controlType);

public static void OnClose(Action onClose)
{
    _closeHandler = controlType =>
    {
        // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
        if (controlType is 2 or 5 or 6)
        {
            onClose();
            return true;
        }

        return false;
    };
    SetConsoleCtrlHandler(_closeHandler, true);
}
```

Without the static field, nothing in .NET would reference the delegate after `OnClose` returns. The GC could collect
it, and when the user closes the window, Windows would call freed memory: a crash at the worst possible moment.

### Message-only windows: receiving Windows messages

`RegisterHotKey` does not take a callback; it posts a `WM_HOTKEY` message to a window. `ScreenshotHotkey` creates an
invisible **message-only window** (parent `HWND_MESSAGE` = `-3`) with Windows Forms' `NativeWindow`, and runs a
message loop on its STA thread:

```csharp
// ScreenshotHotkey.cs (shortened)
if (!RegisterHotKey(window.Handle, HotkeyId, (uint)_hotkey.Modifiers | ModNoRepeat, (uint)_hotkey.VirtualKey))
{
    var message = $"The screenshot shortcut {_hotkey} is already used by another app. ...";
    // ... log and notify, then return
}

// HotkeyWindow : NativeWindow
protected override void WndProc(ref Message m)
{
    if (m.Msg == WmHotkey && m.WParam == HotkeyId)
    {
        _pressed();
        return;
    }

    base.WndProc(ref m);
}
```

See [Global hotkeys](global-hotkeys.md) and [Message loop and STA](message-loop-and-sta.md).

### A one-liner with a big effect

```csharp
// FrontWindow.cs
public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY
```

Windows lets only the process the user just interacted with bring a window to the front. When you open Earshot again,
the new process (which got your click) calls this before signaling the open window's Show event, so that window is
allowed to come to the front instead of just flashing in the taskbar.

### Inside: the stub, and why trimming does not break it

At the first call, the runtime generates a small **marshaling stub** for each `DllImport`: code that converts
arguments, calls the native function, saves the last error, and converts the result. The CLI is published trimmed
and ReadyToRun (see [.NET publishing](../02-fundamentals/06-dotnet-publishing.md)); `DllImport` methods are kept by
the trimmer because they are referenced from code. Newer .NET also offers `[LibraryImport]`, which generates the
stub at compile time; Earshot does not use it (all 44 native declarations are `DllImport`).

## Where it appears in Earshot

| Class | DLL | Functions | Why |
|---|---|---|---|
| [`ChildProcessJob`](../03-modules/core-platform.md) | kernel32 | `CreateJobObjectW`, `SetInformationJobObject`, `AssignProcessToJobObject`, `CloseHandle` | `llama-server.exe` dies with Earshot. |
| [`ConsoleWindow`](../03-modules/cli-program-and-commands.md) | kernel32, user32 | `SetConsoleCtrlHandler`, `Get/SetConsoleMode`, `GetConsoleWindow`, `SetForegroundWindow`... | Close handler, no QuickEdit freeze, bring the dashboard to the front. |
| [`FrontWindow`](../03-modules/core-platform.md) | user32 | `AllowSetForegroundWindow` | Let the open window come to the front. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md) | user32 | `RegisterHotKey`, `UnregisterHotKey`, `SetThreadDpiAwarenessContext` | The global screenshot shortcut, in physical pixels. |
| [`WindowCapture`, `CaptureFeedback`](../03-modules/cli-screenshots.md) | user32, gdi32, dwmapi | Window bounds, screen copy, the capture outline | Screenshots. |
| [`ApiKeyVault`](../03-modules/core-platform.md) | advapi32 | `CredWriteW`, `CredReadW`, `CredDeleteW`, `CredFree` | API keys in the Credential Manager. |
| [`WindowTitleSource`](../03-modules/core-detection.md) | user32 | `EnumWindows`, `GetWindowTextW`, `GetWindowThreadProcessId`... | The meeting's title from window titles. |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md) | kernel32, ntdll | `OpenProcess`, `QueryFullProcessImageNameW`, `NtQueryInformationProcess` | Find a process's exe and its parent (e.g. the app that owns a WebView2 audio session). `OpenProcess` is declared to return a `SafeProcessHandle`, so `using var handle = OpenProcess(...)` closes it even on exceptions. |

Audio (WASAPI) is also native, but it is **COM**, reached through NAudio's interop, not through `DllImport`. See
[COM interop](com-interop.md).

## 🧪 Try it

Call two harmless Windows functions from C#. Save as `app.cs` and run `dotnet run app.cs`:

```csharp
using System.Runtime.InteropServices;
using System.Text;

// 1. A simple call with a string coming back.
var title = new StringBuilder(256);
var console = GetConsoleWindow();
GetWindowText(console, title, title.Capacity);
Console.WriteLine($"Console window handle: 0x{console:X}, title: '{title}'");

// 2. SetLastError: ask for a job object that does not exist, read the error code.
var job = OpenJobObjectW(0x1F001F, false, @"Local\EarshotWikiDemo.NoSuchJob");
Console.WriteLine($"OpenJobObject returned {job}, last error {Marshal.GetLastWin32Error()} (2 = not found)");

// 3. A callback used only during the call.
var count = 0;
EnumWindows((_, _) => { count++; return true; }, 0);
Console.WriteLine($"Top-level windows: {count}");

[DllImport("kernel32.dll")] static extern nint GetConsoleWindow();

[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
static extern int GetWindowText(nint window, StringBuilder text, int maxCount);

[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
static extern nint OpenJobObjectW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
static extern bool EnumWindows(EnumProc callback, nint parameter);

delegate bool EnumProc(nint window, nint parameter);
```

Now remove `SetLastError = true` from `OpenJobObjectW` and run again: the error code may no longer be reliable.

> ⚠️ **Watch out.** Do not experiment with `SetConsoleCtrlHandler` without keeping the delegate alive — and never
> try `AssignProcessToJobObject` on a process you care about: when your demo exits, the job kills it.

## Going deeper

- 📚 [Platform Invoke (P/Invoke)](https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke) — .NET.
- 📚 [Type marshaling](https://learn.microsoft.com/dotnet/standard/native-interop/type-marshalling) and
  [Native interop best practices](https://learn.microsoft.com/dotnet/standard/native-interop/best-practices).
- 📚 [Source-generated P/Invokes (`LibraryImport`)](https://learn.microsoft.com/dotnet/standard/native-interop/pinvoke-source-generation).
- 📚 [`JOBOBJECT_EXTENDED_LIMIT_INFORMATION`](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information),
  [`SetConsoleCtrlHandler`](https://learn.microsoft.com/windows/console/setconsolectrlhandler),
  [`RegisterHotKey`](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey).
- In this wiki: [Job objects](job-objects.md), [Credential Manager](credential-manager.md),
  [Global hotkeys](global-hotkeys.md), [Console and terminal](console-and-terminal.md), [COM interop](com-interop.md).

## Self-check

1. Why is `_closeHandler` a static field in `ConsoleWindow`, while `WindowTitleSource` passes a lambda straight to
   `EnumWindows`?
   <details><summary>Answer</summary>`SetConsoleCtrlHandler` keeps the function pointer and calls it later, from
   another thread; the delegate must stay alive, or the GC may collect it. `EnumWindows` only calls back during the
   call, while the lambda is still referenced.</details>

2. What does `SetLastError = true` do, and why does `ApiKeyVault` need it?
   <details><summary>Answer</summary>It makes .NET save Windows' last-error code right after the call, before other
   code can overwrite it. `ApiKeyVault` reads it with `Marshal.GetLastWin32Error()` to tell "not found" from real
   errors.</details>

3. Why does `ChildProcessJob` use `Marshal.AllocHGlobal` and `StructureToPtr` instead of passing the struct?
   <details><summary>Answer</summary>`SetInformationJobObject` takes an untyped pointer plus a length (one function
   for many information classes). Earshot copies the struct to unmanaged memory, passes its address and native size,
   and frees it in `finally`.</details>

4. What happens if a field is missing from `BasicLimitInformation`?
   <details><summary>Answer</summary>The native size and the offsets of later fields would be wrong. Windows would
   reject the length or read flags from the wrong place; no compiler or runtime check would catch it.</details>

5. Why does `ApiKeyVault` pin the key's bytes and then zero them?
   <details><summary>Answer</summary>Pinning stops the GC from moving the array while `CredWriteW` reads it through
   a raw pointer. Zeroing removes the secret from memory as soon as Windows has it.</details>

6. Why does `FrontWindow` call `AllowSetForegroundWindow(-1)` before signaling?
   <details><summary>Answer</summary>Windows allows only the process that received the user's input to set the
   foreground window. The new process got the click, so it passes that right to any process (`ASFW_ANY`), and the
   already-open window can come to the front.</details>
