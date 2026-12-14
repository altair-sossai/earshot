# Atomic file writes

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** an atomic write replaces a file so that any reader, or a crash, sees either the whole
> old content or the whole new content, never a half-written mix.

## The problem it solves

Writing a file is not one step. `File.WriteAllText(path, text)` opens the file, **truncates it to zero
bytes**, then writes the new bytes in pieces, then closes it. Between those steps the file is temporarily
empty or incomplete. Two things can go wrong:

1. **A reader in another process reads it in the middle.** Earshot's recorder rewrites `status.json` every
   second; the tray, the dashboard window, `earshot status` and the MCP server read it all the time. A read that
   lands between "truncate" and "write" sees an empty or cut JSON and fails to parse it.
2. **The process dies in the middle** (crash, power cut, Windows killing it at logoff). The file stays
   half-written. For `session.json` that would mean a meeting whose status can no longer be read, so it could
   never be recovered.

## Analogy

> 💡 **Analogy.** Changing a shop's price board. If you erase the old prices and write the new ones on the same
> board, a customer arriving in the middle sees a half-empty board. Instead, you prepare a new board in the back
> room and, when it is complete, swap the boards in one move. Customers always see a complete board: the old one
> or the new one.
>
> Where it stops: swapping a physical board takes a moment, during which there is no board. On a file system the
> swap (a rename) is done by the file system as one operation; there is no moment without a file.

## How it works

### The pattern: write a temporary file, then rename it over the target

```mermaid
sequenceDiagram
    participant W as Writer
    participant FS as File system (same folder)
    participant R as Reader
    W->>FS: write status.json.tmp (all bytes)
    R->>FS: read status.json (old, complete)
    W->>FS: move status.json.tmp over status.json (replace)
    R->>FS: read status.json (new, complete)
```

Earshot's implementation, without its retry (see [the other half](#the-other-half-how-the-reader-opens-the-file)), is in [`SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs):

```csharp
public static void WriteAllTextAtomic(string path, string text)
{
    var temp = path + ".tmp";
    File.WriteAllText(temp, text, Utf8NoBom);
    File.Move(temp, path, overwrite: true);
}
```

1. The temporary file is **in the same folder** (`status.json.tmp` next to `status.json`). That matters: a
   move inside one volume is a **rename** of a directory entry (the data is not copied), which the file system
   does as one step. A move to another drive would be a copy plus a delete, which is not atomic.
2. `File.WriteAllText(temp, ...)` can take its time and even fail: nobody reads `.tmp`.
3. `File.Move(temp, path, overwrite: true)` replaces the target. On Windows .NET implements it with the Win32
   `MoveFileEx` function and its "replace existing" flag.

A crash at any point leaves either the old `status.json` (and maybe a stray `.tmp`, ignored), or the new one.

### Inside: what "atomic" does and does not promise

- **Atomic with respect to other processes**: yes. A reader opening `status.json` gets one version or the
  other.
- **Durable against power loss**: not guaranteed. `WriteAllText` returns when the bytes are in the operating
  system's cache, not necessarily on the disk. NTFS journals its *metadata* (the rename), but not file
  *contents* by default, so after a sudden power cut it is possible, though rare, to find the rename done and
  the new file's content not fully on disk. Programs that need that guarantee flush the file to disk before the
  rename (`FileStream.Flush(flushToDisk: true)`). Earshot does not: its files are small, rewritten often, and
  rebuilt or re-derived after a restart.
- **Concurrent writers**: the pattern protects readers, not writers. Two writers using the same `.tmp` name at
  the same time would clash. In Earshot most of these files have a single writer (the status publisher writes
  `status.json`, the engine writes `session.json` under its lock); files that a person changes, like
  `config.json` from the app or `earshot config set`, are written rarely enough that two writes at the same
  instant are not expected.

### The other half: how the reader opens the file

On Windows, a file that some process has open can only be deleted or replaced if that process allowed it, with
the `FILE_SHARE_DELETE` sharing flag. If the tray opened `status.json` without that flag at the very moment
the recorder renamed over it, the **writer's** move would fail. So Earshot's reader asks for it:

```csharp
using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
```

With `FileShare.Delete`, the rename succeeds and the reader keeps reading the old version it opened (the old
data stays alive until the reader closes it). Other readers, such as an antivirus or `File.ReadAllText` in another Earshot
process, do not ask for it, so `WriteAllTextAtomic` tries the move again for a moment (every 10 ms, up to 20 times)
before giving up. And the writer of the status is defensive anyway:

```csharp
try
{
    StatusFile.Write(snapshot());
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    // Transient (e.g. a reader has the file open); try again next second.
}
```

### The other "safe" operations in `SafeFile`

The same class holds the quiet deletes used everywhere (`Try`, `TryDelete`, `TryDeleteDirectory`): they return
`false` when the file system refuses (file in use, protected, already gone) instead of throwing. Retention
uses them so a locked MP3 is simply retried an hour later.

## Where it appears in Earshot

| Class | File written atomically | Why it matters |
|---|---|---|
| [`SessionStore.Save`](../03-modules/core-pipeline.md#sessionstore) | `session.json` in each recording folder | It is the durable queue: a cut file would make a meeting unrecoverable. |
| [`StatusFile.Write`](../03-modules/core-pipeline.md#statusevent-statussnapshot-statusfile) | `status.json`, every second | Read constantly by other processes. |
| [`PauseState.Write`](../03-modules/core-pipeline.md#pausestate) | `pause.json` | Read by the recorder when signalled by another process. |
| [`ConfigStore.Save`](../03-modules/core-configuration.md) | `config.json` | The running recorder reloads it when its timestamp changes. |
| [`VoiceLibrary`](../03-modules/core-diarization.md) | the known-voices file | Shared by the app, the CLI and the recorder. |
| [`JsonCacheFile<T>.Save`](../03-modules/core-shared.md) | `*.chunks.json`, `*.diarization.json` beside a track | A cut cache would be ignored (wasted work), never wrong. |
| [`MeetingDetailsFile.Write`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | `<name>.details.json` | The app's meeting list may read it at any time. |

Not written atomically: the transcript itself (`TranscriptWriter.Write` uses `File.WriteAllText` on a new,
unique file name, which no one reads before it is listed), and the in-place edits `RelinkAudio` /
`LinkAudioFiles`.

## 🧪 Try it

Save as `atomic.cs` in an empty folder and run `dotnet run atomic.cs`. A reader thread parses a JSON file
while a writer rewrites it as fast as it can, first in place, then atomically:

```csharp
using System.Text.Json;

var path = Path.Combine(Path.GetTempPath(), "atomic-demo.json");
File.WriteAllText(path, "{\"s\":\"\"}");

foreach (var atomic in new[] { false, true })
{
    var stop = false;
    var broken = 0;
    var reader = Task.Run(() =>
    {
        while (!Volatile.Read(ref stop))
        {
            try
            {
                using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                JsonDocument.Parse(s);
            }
            catch (JsonException) { broken++; }   // empty or cut file
            catch (IOException) { }               // the writer held it exclusively: not a torn read
        }
    });

    var text = "{\"s\":\"" + new string('x', 50_000) + "\"}";
    for (var i = 0; i < 2000; i++)
    {
        try
        {
            if (atomic) { File.WriteAllText(path + ".tmp", text); File.Move(path + ".tmp", path, overwrite: true); }
            else { File.WriteAllText(path, text); }
        }
        catch (IOException) { }                   // the reader held it at that instant
    }

    Volatile.Write(ref stop, true);
    await reader;
    Console.WriteLine($"{(atomic ? "atomic " : "in place")}: {broken} torn reads");
}
```

On most machines the in-place run reports many torn reads and the atomic run reports **0** (exact numbers vary:
they are timing-dependent).

## Going deeper

- 📚 [File.Move(String, String, Boolean)](https://learn.microsoft.com/dotnet/api/system.io.file.move#system-io-file-move(system-string-system-string-system-boolean))
- 📚 [MoveFileExW (Win32)](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-movefileexw)
- 📚 [FileShare enumeration](https://learn.microsoft.com/dotnet/api/system.io.fileshare)
- 📚 [File.Replace](https://learn.microsoft.com/dotnet/api/system.io.file.replace) (an alternative that can keep a backup)
- 📚 [FileStream.Flush(Boolean)](https://learn.microsoft.com/dotnet/api/system.io.filestream.flush#system-io-filestream-flush(system-boolean)) (forcing data to disk)

## Self-check

1. Why must the temporary file be in the same folder as the target?
   <details><summary>Answer</summary>So the final move is a rename on the same volume, done by the file system as
   one operation. Across drives a move is a copy followed by a delete, which is not atomic.</details>

2. What does `FileShare.Delete` on the reader's side buy?
   <details><summary>Answer</summary>It allows another process to delete or replace the file while it is open, so
   the writer's rename does not fail just because a reader happened to be reading.</details>

3. Does the pattern protect against two writers at once?
   <details><summary>Answer</summary>No. Both would use the same <code>.tmp</code> name. It protects readers (and
   crash consistency); Earshot keeps one writer per file.</details>

4. After a power cut, can `session.json` be empty even though Earshot uses this pattern?
   <details><summary>Answer</summary>It is unlikely but possible, because the content is not flushed to disk
   before the rename. The pattern guarantees atomicity between processes, not full durability.</details>
