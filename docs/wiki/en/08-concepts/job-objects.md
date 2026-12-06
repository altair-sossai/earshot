# Job objects

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a job object is a Windows kernel object that groups processes so they can be managed as
> one unit; with the "kill on job close" limit, every process in the group is terminated as soon as the last
> handle to the job is closed, which happens automatically when the process that created it dies.

## The problem it solves

On Windows, a child process does **not** die with its parent. If program A starts program B and A crashes, B
keeps running, now an orphan nobody will stop.

Usually that is fine. It is not fine when B is expensive. Earshot can start `llama-server.exe`, the local
language model that writes meeting details: it holds several gigabytes of RAM and of graphics card memory while
it runs. Earshot stops it politely after each batch (`LlamaServer.DisposeAsync`). But "politely" needs Earshot to
still be alive to do it. If Earshot is killed from Task Manager, crashes, or Windows logs the user off, the
polite path never runs, and the language model would keep eating the GPU until the next reboot.

The fix must work **even when Earshot gets no chance to run any code**. Only the operating system can guarantee
that, and job objects are how you ask it to.

## Analogy

> 💡 **Analogy.** A group ticket at a museum, held by a guide. The children (child processes) are on the
> guide's ticket. When the guide leaves the museum, for whatever reason, even if they faint and are carried out,
> the museum escorts every child on that ticket out too. Nobody needs the guide to say "time to go".
>
> Where it stops working: in a museum, a child can walk away from the group. Here, a process put in a job cannot
> leave it (unless the job was created allowing "breakaway", which Earshot does not do), and processes it starts
> join the same job by default.

## How it works

A job object is created with `CreateJobObject`, configured with `SetInformationJobObject`, and processes are
put into it with `AssignProcessToJobObject`. Jobs can limit CPU time, memory, the number of processes, UI access,
and more. Earshot uses exactly one limit:

| Flag | Value | Meaning |
|---|---|---|
| `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` | `0x2000` | "Causes all processes associated with the job to terminate when the last handle to the job is closed." |

The trick is in "the last handle". Earshot creates the job and **never closes its handle**. When Earshot's
process ends, for any reason, Windows closes every handle the process had. The job's last handle disappears, so
Windows terminates every process in the job.

```mermaid
sequenceDiagram
    participant E as earshot.exe
    participant K as Windows kernel
    participant L as llama-server.exe
    E->>K: CreateJobObjectW(NULL, NULL) → handle J
    E->>K: SetInformationJobObject(J, ExtendedLimitInformation, KILL_ON_JOB_CLOSE)
    E->>L: Process.Start
    E->>K: AssignProcessToJobObject(J, llama)
    Note over E: ... earshot.exe is killed (Task Manager)
    K->>K: close all handles of earshot.exe → J has no handles left
    K->>L: terminate (job closed)
```

### Inside: the structure that carries the flag

The kill-on-close flag is part of `JOBOBJECT_BASIC_LIMIT_INFORMATION.LimitFlags`, but Windows only accepts it
through the **extended** structure, `JOBOBJECT_EXTENDED_LIMIT_INFORMATION` (information class `9`). So the
C# code declares the whole extended structure, sets one field and leaves everything else at zero:

```csharp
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
```

`Marshal.StructureToPtr` copies the managed struct into unmanaged memory with the exact C layout
(`LayoutKind.Sequential`), and the size passed must be the size of that layout (on x64, `SIZE_T` fields are 8
bytes, which is why they are declared as `nuint`). See [P/Invoke](p-invoke.md).

### Inside: nested jobs and the order of operations

Since Windows 8, a process can be in several nested jobs. So Earshot can put its helper in its own job even if
Earshot itself was started inside a job (by a terminal, an IDE or a test runner), which older Windows versions
refused.

A process can only be assigned *after* it exists. `Process.Start` creates and starts it, and only then can
`AssignProcessToJobObject` run. Between the two calls (microseconds) the child is not yet protected, and any
process it started in that instant would not be in the job either. Programs that need a perfect guarantee start
the child suspended (`CREATE_SUSPENDED`), assign it, then resume it; .NET's `Process` class does not offer that.
For a helper started a few times a day, Earshot accepts the tiny window.

## Where it appears in Earshot

| Class | What it does with a job object | Link |
|---|---|---|
| `ChildProcessJob` | Creates one unnamed job per Earshot process, lazily (`Lazy<nint>`), with `KILL_ON_JOB_CLOSE`; never closes it; `Add(process)` assigns a process and returns `false` (never throws) when Windows refuses | [Platform](../03-modules/core-platform.md#childprocessjob) |
| `LlamaServer.StartAsync` | Calls `ChildProcessJob.Add(process)` right after starting `llama-server.exe` | [Meeting details](../03-modules/core-details.md) |

Commit `db5b6a5` introduced both, describing llama.cpp as "started only for the job as a child process tied to
Earshot". The class comment: "so a helper process (the local language model) never outlives it holding memory
and the graphics card".

What Earshot does **not** put in a job: the background recorder started by the app or the CLI (it must outlive
the window that started it), the restarted executable after an update (it replaces the old one), and the
`OnSessionComplete` command (the user's own tool).

## 🧪 Try it

This program creates a kill-on-close job, starts Notepad inside it, and then exits without closing anything.
Notepad disappears with it. Save as `job.cs` and run `dotnet run job.cs` (.NET 10 or later):

```csharp
using System.Diagnostics;
using System.Runtime.InteropServices;

var job = CreateJobObjectW(0, null);
var info = new Extended { Basic = new Basic { LimitFlags = 0x2000 } }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
var size = Marshal.SizeOf<Extended>();
var buffer = Marshal.AllocHGlobal(size);
Marshal.StructureToPtr(info, buffer, false);
Console.WriteLine($"Set limit: {SetInformationJobObject(job, 9, buffer, (uint)size)}");

var notepad = Process.Start("notepad.exe");
Console.WriteLine($"Assigned: {AssignProcessToJobObject(job, notepad.Handle)}");
Console.WriteLine("Notepad is open. Press Enter: this program exits and Windows closes Notepad with it.");
Console.ReadLine();

[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint attributes, string? name);
[DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);
[DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);

struct Basic { public long A, B; public uint LimitFlags; public nuint MinWs, MaxWs; public uint ActiveProcessLimit; public nuint Affinity; public uint Priority, Scheduling; }
struct Io { public ulong R, W, O, RT, WT, OT; }
struct Extended { public Basic Basic; public Io Io; public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcess, PeakJob; }
```

(On Windows 11, Notepad is a packaged app and the process you start may hand over to another one; if Notepad
survives, try `cmd.exe /k echo inside the job` instead, which stays a plain child.)

Also look at jobs from PowerShell: Process Explorer (Sysinternals) shows a "Job" tab for processes that are in a
job, with its limits.

## Going deeper

- 📚 [Job Objects (Microsoft Learn)](https://learn.microsoft.com/windows/win32/procthread/job-objects) — the
  overview: limits, nesting, notifications.
- 📚 [`JOBOBJECT_BASIC_LIMIT_INFORMATION`](https://learn.microsoft.com/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)
  — every limit flag, including `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`.
- 📚 [`SetInformationJobObject`](https://learn.microsoft.com/windows/win32/api/jobapi2/nf-jobapi2-setinformationjobobject)
  and [`AssignProcessToJobObject`](https://learn.microsoft.com/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject).
- 📚 [Nested Jobs](https://learn.microsoft.com/windows/win32/procthread/nested-jobs).
- Related pages: [Process and thread](process-and-thread.md), [P/Invoke](p-invoke.md),
  [Named kernel objects](named-kernel-objects.md) (the job here has no name: nobody else needs to find it).

## Self-check

1. Why can `LlamaServer.DisposeAsync` alone not guarantee that `llama-server.exe` stops?
   <details><summary>Answer</summary>It is code in Earshot; it only runs if Earshot is alive and shuts down
   normally. A crash, a kill or a logoff skips it, and Windows does not kill children with their parent.</details>
2. Why does `ChildProcessJob` never close the job handle?
   <details><summary>Answer</summary>Closing the last handle is what triggers the kill. Keeping it open for the
   process's whole life means the kill happens exactly when Earshot's process ends, whatever the reason, because
   Windows then closes the handle itself.</details>
3. Why is the job created through `Lazy<nint>`?
   <details><summary>Answer</summary>So it is created once, thread-safely, and only if a helper is ever started;
   a recorder that never writes meeting details never creates a job.</details>
4. What does `ChildProcessJob.Add` return when Windows refuses, and does the helper still run?
   <details><summary>Answer</summary><code>false</code>; the helper still runs, only without the guarantee of
   dying with Earshot.</details>
5. Why is the extended structure declared in full when only one flag is set?
   <details><summary>Answer</summary>Windows accepts <code>KILL_ON_JOB_CLOSE</code> only through
   <code>JobObjectExtendedLimitInformation</code> (class 9), and the buffer passed must have that structure's
   exact size and layout.</details>
