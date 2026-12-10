# Inter-process communication

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** inter-process communication (IPC) is any way for separate programs to exchange data or
> signals — files, named kernel objects, pipes, sockets, command-line arguments, environment variables, exit codes.

## The problem it solves

Earshot's one recorder is controlled from several other programs: the command line, the app, the tray (which lives
inside the recorder), the dashboard, AI agents through `earshot mcp`. Processes do not share memory (see
[Process and thread](process-and-thread.md)), so each conversation needs a *channel* both sides can reach.

The needs are different:

- **Signals** with no data: "stop", "retry", "skip".
- **State** many readers want, often: "what is the recorder doing now?".
- **Settings** written by one program, applied by another.
- **Requests with answers**: "search my meetings for 'deploy'", "summarize this transcript".
- **Start-up information** for a child: "you are the background recorder", "wait for PID 4120 to exit".

No single mechanism is best for all of them. Earshot picks the simplest one for each.

## Analogy

> 💡 **Analogy.** People in separate offices can cooperate by: ringing a bell (an event: it says "now!" and nothing
> else), pinning a note on a shared board (a file: anyone can read it any time), calling on the phone (a pipe or a
> socket: questions and answers), or handing a sealed envelope to a new hire on day one (arguments and environment
> variables), who leaves a one-word report when they quit (the exit code).
>
> Where it stops working: a note on a board can be read *while* someone is rewriting it. Real offices do not have
> that problem; files do, and Earshot must write them atomically.

## How it works

### The mechanisms, from simplest to richest

| Mechanism | Carries | Direction | Lifetime | Earshot uses it for |
|---|---|---|---|---|
| Exit code | One integer | Child → parent, at the end | Process end | `earshot stop` (0/1), the app's `RunCli`, the hook's code in the log. |
| Command-line arguments | Strings | Parent → child, at start | Start only | `run --background`, `--after-update <pid>`. |
| Environment variables | name=value strings | Parent → child, at start | Start only | `EARSHOT_BACKGROUND=1`, inherited `EARSHOT_HOME`, the hook's `EARSHOT_*` variables. |
| Named mutex | "exists / is owned" | Anyone ↔ anyone | While a handle is open | "A recorder is running", "a window is open", "I am writing a task file". |
| Named event | "something happened" | Anyone → the waiter | While a handle is open | Stop, Retry, Pause, Skip, Show, Close. |
| File | Any data | Anyone ↔ anyone | Until deleted | `status.json`, `pause.json`, `config.json`, `session.json`, `details.lock`, `tasks.json`, `live.md`, `open-page.txt`. |
| Standard input/output (pipe) | A byte stream | Two-way between parent and child | Process life | `earshot mcp`: JSON-RPC lines. |
| Loopback HTTP (TCP on `127.0.0.1`) | Requests and responses | Two-way | Server life | Talking to `llama-server.exe`. |

The kernel-object rows are covered in [Named kernel objects](named-kernel-objects.md). This page focuses on how they
are **combined**.

### Pattern 1: signal + file ("reread it")

An event carries no data. A file carries data but nobody is told it changed. Together they make a message:

```mermaid
sequenceDiagram
    participant A as "earshot-app (EngineClient)"
    participant F as "pause.json"
    participant E as "Local\Earshot.Pause"
    participant R as "Recorder"
    A->>F: PauseState.Write(until) (atomic)
    A->>E: Set()
    E-->>R: pool thread wakes up
    R->>F: ApplySavedPause() reads pause.json
    R->>R: pause until the time read
```

```csharp
// EngineClient.cs (app)
public virtual void Pause(TimeSpan duration)
{
    PauseState.Write(EarshotPaths.LocalDir, DateTimeOffset.Now + duration);
    EngineControl.RequestPauseReload();
}
```

The file also gives **persistence**: a pause survives a restart of the recorder, because at start the engine calls
`ApplySavedPause()` and reads the same file. The event alone would be lost if the recorder was not running.

### Pattern 2: a published snapshot (`status.json`)

The recorder writes its state every second; any number of readers poll it. The writer never waits for readers and
does not even know they exist.

```csharp
// StatusFile.cs
public static void Write(StatusSnapshot snapshot, string? path = null)
{
    path ??= DefaultPath;
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(snapshot, Json));
}

public static StatusSnapshot? Read(string? path = null)
{
    path ??= DefaultPath;
    try
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        return null;
    }
}
```

Three details make this safe:

1. **Atomic write** (`SafeFile.WriteAllTextAtomic`): the JSON goes to a temporary file, which is then moved over
   `status.json`. A reader sees the old file or the new one, never half of one. See
   [Atomic file writes](atomic-file-writes.md).
2. **Generous sharing** on read: `FileShare.ReadWrite | FileShare.Delete` lets the writer replace or delete the file
   while a reader has it open.
3. **Staleness**: the snapshot has `UpdatedAt`. Older than 5 s (`StatusSnapshot.StaleAfter`) means "the recorder is
   gone" — it crashed before it could delete the file.

Who reads it: the terminal dashboard (every 500 ms), the app's `StatusMonitor` (every 600 ms), the tray icon, the
MCP tools `recording_status`, `live_transcript`, `list_tasks` and `get_task`, and `earshot skip` (to check a meeting
is being recorded and name it before deleting it).

With task detection on, the snapshot also has `Tasks` (`TaskDetectionStatus`): a state, counts, the task file's
`Revision`, and the paths of `tasks.json` and `live.md`. **Never what was said**: the snapshot only points to the
files. The app's *Tasks* page reads the task file again when the path or the revision changed.

### Pattern 3: a watched settings file (`config.json`)

`earshot config set`, `earshot vocabulary add`, the app, or a text editor writes `config.json`. The recorder's
`ConfigReloader` compares the file's last-write time every 2 s, and when it changed, loads it and applies it with
`LiveConfig.Apply`. No signal is needed: the file is its own notification, at the cost of up to 2 s of delay.

### Pattern 4: a file as a cross-process lock (`details.lock`)

```csharp
// LocalModelTurn.cs, TakeAsync (inside its retry loop)
return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
```

`FileShare.None` means any other process that tries to open it fails with `IOException`; it waits 2 s and tries
again. Windows closes (and, with `DeleteOnClose`, deletes) the file if the holder dies. Why not a mutex? A mutex is
owned by a thread, and this code is `async`, so it resumes on any thread. A file handle belongs to the process.
Two features take it: the meeting details (`DetailsGenerator.DescribeAllAsync`) and, with the local model, task
detection's final reading (`TaskDetector.OnTranscribedAsync`). In the recorder those two run side by side, and the
sharing rule applies to every handle, so they wait for each other inside one process as well.

### Pattern 5: request/response over standard input/output (MCP)

An AI agent starts `earshot mcp` as a child and talks to it through its stdin and stdout. Each message is one line of
JSON ([JSON-RPC](json-rpc-and-mcp.md)):

```csharp
// McpServer.cs, RunAsync (shortened)
while (!cancellationToken.IsCancellationRequested && await input.ReadLineAsync(cancellationToken) is { } line)
{
    // ... handle the request, build the response
    await output.WriteLineAsync(response.AsMemory(), cancellationToken);
}
```

A pipe is private to the two processes, ordered, and ends when either side closes it.

### Pattern 6: loopback HTTP (`llama-server.exe`)

To use a local language model, Earshot starts `llama-server.exe` with `--host 127.0.0.1 --port <free port>` and a
random API key made for that run, then sends HTTP requests to `http://127.0.0.1:<port>/`. `127.0.0.1` is the
**loopback** address: traffic never leaves the computer. See [HTTP and loopback servers](http-and-loopback-servers.md).

### Pattern 7: start-up arguments, environment and exit codes

```csharp
// BackgroundMode.cs, CreateStartInfo (shortened)
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    // ...
};
// ... info.ArgumentList.Add(...) for each argument
info.Environment[Variable] = "1"; // EARSHOT_BACKGROUND
```

- `ArgumentList` passes each argument separately, so .NET quotes them correctly (no hand-built command line).
- The environment of a child starts as a copy of the parent's. A portable copy's `EARSHOT_HOME` therefore reaches its
  recorder automatically.
- After an update, the old process starts the new one with `--after-update <pid>`; the new one waits (15 s at most)
  for that PID to exit before cleaning up the old exe.
- The hook command receives the meeting through environment variables: `EARSHOT_SESSION_ID`,
  `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`.
- The app's `EngineClient.RunCli` runs `earshot.exe` with arguments (for example `update`) and reads only the exit
  code: `process.HasExited && process.ExitCode == 0`.

### Pattern 8: one file, two writers, a named mutex (`tasks.json`)

During a meeting, the recorder adds the tasks the model finds to `tasks.json` in the recording folder; at the same
time the user may mark one sent or dismissed in the app. Both processes write the same file. A snapshot file
(pattern 2) is not enough: if each one read, changed and wrote it freely, one change could undo the other. So every
write goes through `TaskStore`, which takes the named mutex `Local\Earshot.Tasks` around "read, change, write":

```mermaid
sequenceDiagram
    participant R as "Recorder (TaskDetector)"
    participant M as "mutex Local\Earshot.Tasks"
    participant F as "tasks.json"
    participant A as "App (TasksViewModel)"
    R->>M: WaitOne (up to 30 s)
    A->>M: WaitOne: waits
    R->>F: Load, add the task, write atomically (Revision + 1)
    R->>M: ReleaseMutex
    M-->>A: owned
    A->>F: Load (with the new task), mark one sent, write (Revision + 1)
    A->>M: ReleaseMutex
```

- The mutex is owned only for one write, on one thread, with no `await` inside: the constraint that rules out a
  mutex in pattern 4 does not apply.
- No mutex in 30 s → `IOException`, nothing written. Writing without it would lose the other side's change.
- When the meeting ends, the recorder moves the file next to the transcript (`TaskStore.Move`) under the same mutex,
  reading the file on disk, so a task the app marked sent a moment before stays sent. If the app's file has just
  moved, `TaskStore.UpdateMeeting` finds it by the meeting's `SessionId`.
- The readers are told through pattern 2: `status.json` carries the file's `Revision`.

See [Named kernel objects](named-kernel-objects.md) and [Task detection](../03-modules/core-task-detection.md).

### Pattern 9: a one-shot request file (`open-page.txt`)

A tray balloon of a task found during a meeting opens the app on its *Tasks* page. The app may be closed or already
open, so the recorder cannot pass it an argument. `AppPageRequest.Write("tasks")` writes the page key to
`open-page.txt` in the local data folder, then the tray opens the app. The app calls `AppPageRequest.Take()` when its
window is created and each time it is brought to the front: the file is read **once** (then deleted), and ignored
when it is older than a minute. It is pattern 1 with the event replaced by "the app comes to the front"
([`FrontWindow`](../03-modules/core-platform.md#frontwindow)). See [AppPageRequest](../03-modules/core-platform.md#apppagerequest).

### Choosing a mechanism: Earshot's rules of thumb

```mermaid
flowchart TD
    Q1{"Data, or just 'now'?"} -- "just now" --> EV["Named event"]
    Q1 -- data --> Q2{"Answer needed?"}
    Q2 -- no --> Q3{"Must survive a restart?"}
    Q3 -- yes --> FILE["File, then event to say 'reread'"]
    Q3 -- "no, many readers" --> SNAP["Atomic snapshot file, polled"]
    Q2 -- yes --> Q4{"Who starts whom?"}
    Q4 -- "client starts server" --> STDIO["stdin/stdout"]
    Q4 -- "server already a separate program" --> HTTP["Loopback HTTP"]
```

## Where it appears in Earshot

| Class | Mechanism | What it does |
|---|---|---|
| [`EngineControl`](../03-modules/core-platform.md) | Named mutex and events | Presence of the recorder; Stop, Retry, Pause, Skip. |
| [`FrontWindow`](../03-modules/core-platform.md) | Named mutex and events | One window; Show and Close requests. |
| [`StatusFile`, `StatusSnapshot`](../03-modules/core-pipeline.md) | Atomic snapshot file | The recorder's state, every second. |
| [`PauseState`](../03-modules/core-pipeline.md) | File + event | Until when recording is paused. |
| [`ConfigReloader`, `LiveConfig`](../03-modules/core-configuration.md) | Watched file | Applies settings changed by other programs. |
| [`SessionStore`](../03-modules/core-pipeline.md) | Files (`session.json`) | Session state read by `earshot status`, `retry`, retention. |
| [`DetailsGenerator`](../03-modules/core-details.md) | Lock file | One language model at a time on the machine. |
| [`TaskStore`](../03-modules/core-task-detection.md) | File + named mutex | `tasks.json` written by the recorder and the app, one at a time. |
| [`AppPageRequest`](../03-modules/core-platform.md#apppagerequest) | One-shot file | The tray asks the app to show a page. |
| [`LlamaServer`](../03-modules/core-details.md) | Loopback HTTP | Requests to the local language model. |
| [`McpServer`](../03-modules/core-output.md) | stdin/stdout JSON-RPC | Lets AI agents search and read meetings (and, with task detection on, the live transcript and the tasks). |
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md) | Arguments + environment | Starts the hidden recorder. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Environment + exit code | Hands a finished meeting to the user's command. |
| [`EngineClient`](../03-modules/app-shell-and-services.md) | All of the above | The app's single door to the recorder. |
| [`UpdateService`](../03-modules/core-updates.md) | Arguments (`--after-update <pid>`) | Hands over from the old version to the new one. |

## 🧪 Try it

**1. Read the status like the app does** (read-only, harmless while Earshot runs):

```powershell
$path = Join-Path $env:LOCALAPPDATA 'Earshot\status.json'
if (Test-Path $path) {
    $s = Get-Content $path -Raw | ConvertFrom-Json
    $age = (Get-Date) - [datetimeoffset]$s.UpdatedAt
    "State: $($s.State), updated $([int]$age.TotalSeconds) s ago (stale after 5 s)"
} else { 'No status.json: the recorder is not running.' }
```

Run it twice a second apart: `UpdatedAt` moves. (With a portable copy, `status.json` is directly in the
`EARSHOT_HOME` folder instead.)

**2. Build the "file + signal" pattern yourself**, with your own names and a temp folder. Save as `app.cs` and run
`dotnet run app.cs` in two windows: first with `listen`, then with `send`:

```csharp
var dir = Path.Combine(Path.GetTempPath(), "earshot-wiki-ipc");
Directory.CreateDirectory(dir);
var file = Path.Combine(dir, "pause.json");
const string name = @"Local\EarshotWikiDemo.Pause";

if (args is ["listen"])
{
    using var e = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    Console.WriteLine("Listening. Ctrl+C to quit.");
    while (e.WaitOne())
    {
        Console.WriteLine($"Signal! File says: {File.ReadAllText(file)}");
    }
}
else
{
    var tmp = file + ".tmp";
    File.WriteAllText(tmp, DateTimeOffset.Now.AddHours(1).ToString("O"));
    File.Move(tmp, file, overwrite: true); // atomic replace, like SafeFile.WriteAllTextAtomic
    Console.WriteLine(EventWaitHandle.TryOpenExisting(name, out var h) && h.Set() ? "Sent." : "Nobody listens.");
}
```

**3. See loopback-only listening**: while you write meeting details with the local model, `Get-NetTCPConnection
-State Listen | Where-Object LocalAddress -eq '127.0.0.1'` lists `llama-server`'s port. Only look.

## Going deeper

- 📚 [Interprocess communications (Win32)](https://learn.microsoft.com/windows/win32/ipc/interprocess-communications) — overview of every mechanism.
- 📚 [`FileShare` enumeration](https://learn.microsoft.com/dotnet/api/system.io.fileshare).
- 📚 [`ProcessStartInfo.ArgumentList`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.argumentlist) and
  [`ProcessStartInfo.Environment`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.environment).
- 📚 [Model Context Protocol: transports](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports) (stdio).
- In this wiki: [Named kernel objects](named-kernel-objects.md), [Atomic file writes](atomic-file-writes.md),
  [JSON-RPC and MCP](json-rpc-and-mcp.md), [HTTP and loopback servers](http-and-loopback-servers.md),
  [Environment variables](environment-variables.md).

## Self-check

1. Why does `earshot pause` write `pause.json` *and* set an event, instead of only one of them?
   <details><summary>Answer</summary>The event tells the running recorder "now", but carries no data and is lost if
   no recorder runs. The file carries the time and survives restarts; the recorder reads it at start and when the
   event fires.</details>

2. A reader opens `status.json` at the very moment the recorder replaces it. What does the reader get?
   <details><summary>Answer</summary>The complete old content or the complete new one. The write goes to a temp file
   and is moved over the old one; the reader's `FileShare.Delete` allows that replacement. A failed read returns
   null and the next poll tries again.</details>

3. How do readers tell a crashed recorder from a running one, if `status.json` is still on disk?
   <details><summary>Answer</summary>`UpdatedAt` older than 5 s means stale. Many readers also check the
   `Local\Earshot.Run` mutex first (`EngineClient.Status` returns null when `IsRunning` is false).</details>

4. Why is `details.lock` a file and not a named mutex?
   <details><summary>Answer</summary>The code that holds it is `async` and may resume on any thread, while a mutex is
   owned by one thread. A file handle belongs to the process, and Windows deletes the file (`DeleteOnClose`) if the
   process dies.</details>

5. How does the hook command learn which meeting just finished?
   <details><summary>Answer</summary>Through environment variables set on its `ProcessStartInfo`:
   `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`,
   `EARSHOT_ENDED_AT`.</details>

6. Why does `earshot mcp` use stdin/stdout rather than a port?
   <details><summary>Answer</summary>The agent starts it as a child, so a pipe already exists between them. It is
   private to the two processes, needs no port and no key, and ends when the agent closes it.</details>

7. The recorder and the app both write `tasks.json`. Why is a named mutex fine here, when `details.lock` had to be a
   file?
   <details><summary>Answer</summary><code>TaskStore</code> owns the mutex only for one synchronous "read, change,
   write" on one thread, so the same thread releases it. <code>LocalModelTurn</code>'s holder keeps its lock across
   <code>await</code>s, where the code may resume on another thread.</details>
