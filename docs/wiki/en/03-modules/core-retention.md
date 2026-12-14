# Core: retention (`Retention`)

[← Core: platform](core-platform.md) · [Modules](README.md) · [Home](../README.md) · Next: [Core: updates →](core-updates.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Retention/`](../../../../src/Earshot.Core/Retention/)

```
Retention/
└── RetentionService.cs   ← RetentionResult; deletes Earshot's old transcripts (and what belongs to them), old finished recordings and old task lists
```

Pieces outside the folder that take part in the same feature:

| Piece | Role here |
|---|---|
| [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) (`RetentionLoopAsync`) | Runs retention at start-up and then every hour while the recorder runs. |
| [`Cli/Commands/CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs) | `earshot cleanup [--dry-run] [--days N]`: runs it once, by hand. |
| [`Cli/Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry --discard`: the only way failed recordings are deleted. |
| [`Core/Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `RetentionOptions`: `Days`, `DeleteTranscripts`, `DeleteTranscriptAudio`, `DeleteAudio`. |
| [`Core/Output/TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs), `TranscriptFiles.cs`, `TranscriptWriter.cs`, `MeetingSummary.cs`, `MeetingDetails.cs` | The marker rule, the file listing, the screenshots folder, the companion files. See [Core: output](core-output.md). |
| [`Core/TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs) | `TaskStore.All` (every `*.tasks.json` under the transcripts folder), `TaskStore.Load`, `TaskStore.PathOf`; `TaskDetectionOptions.KeepDays`. See [Task detection](core-task-detection.md). |
| [`Core/Audio/MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) | `FilesOf(transcript)`: the audio saved next to a transcript. |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) | `SessionStore.All()` and `SessionStatus`. See [Core: pipeline](core-pipeline.md). |
| [`Core/SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs) | `SafeFile.Try`: a delete that fails (locked, protected, gone) returns false instead of throwing. |
| [`Core/Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs) | `Log.Prune(days)`: old log files go with the same period. |
| Tests | [`tests/Earshot.Tests/Retention/RetentionTests.cs`](../../../../tests/Earshot.Tests/Retention/RetentionTests.cs), plus `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` and `TranscriptFilesTests.Only_the_retention_skips_hidden_files`. |

## What it is for

> 📖 **From scratch:** [Markdown and YAML front matter](../08-concepts/markdown-and-yaml-front-matter.md) (how the marker is found) and [Atomic file writes](../08-concepts/atomic-file-writes.md) (why a delete may fail and must not crash).

Earshot records every meeting, every day. Without cleanup, a year of meetings is about 230 MB of WAV per
hour of meeting (README, "Going back to the audio"), plus MP3s, screenshots and transcripts. Meetings are
also sensitive: keeping them forever is a privacy risk. So Earshot deletes what is older than **30 days**. In a new
install that is the audio only (recordings and the MP3s next to the transcripts): the texts are small, are what
people come back to, and are kept until the user says otherwise. A configuration saved before
`DeleteTranscriptAudio` existed keeps meaning what it meant: the transcripts go too.

Deleting files automatically in a folder the user also uses is dangerous. The whole design of this module is
about **what it must never delete**:

- a file in the transcripts folder that Earshot did not write (the user's notes, a summary they edited);
- a recording that has not been transcribed yet (`Pending`, `Recording`, `Transcribing`);
- a recording whose transcription **failed** (its audio is all there is: commit `1faac82` changed this after
  a failed meeting's audio was deleted 30 days later with no transcript);
- a screenshot folder that also holds a file of the user's;
- the task list of a meeting that has not ended (its `State` is not `Done`).

```mermaid
flowchart TD
    Run["RetentionService.Run(options, now, dryRun)"] --> K{"TaskDetection.KeepDays > 0?"}
    K -- yes --> TL["DeleteOldTaskLists: *.tasks.json, State == Done, started < now - KeepDays"]
    TL --> D{"Days > 0?"}
    K -- no --> D
    D -- no --> Nothing["return (task lists only)"]
    D -- yes --> Cut["cutoff = now - Days"]
    Cut --> T{"DeleteTranscripts?"}
    T -- yes --> OT["OldTranscripts: .md/.txt, last write < cutoff, IsEarshotTranscript"]
    OT --> Each["delete transcript + screenshots + audio + summary + details + tasks"]
    Each --> Empty["RemoveEmptyDirectories (not in dry run)"]
    T -- no --> TA{"DeleteTranscriptAudio?"}
    TA -- yes --> AF["DeleteOldTranscriptAudio: the audio next to old transcripts, and the links to it"]
    AF --> Log
    Cut --> A{"DeleteAudio?"}
    A -- yes --> OS["SessionStore.All(): Status == Done and ended < cutoff"]
    OS --> Dir["delete session folder"]
    Empty --> Log["Log.Prune(Days) + summary log line (not in dry run)"]
    Dir --> Log
```

## `RetentionResult` (record)

```csharp
public sealed record RetentionResult(IReadOnlyList<string> Transcripts, IReadOnlyList<string> Sessions, long Bytes, IReadOnlyList<string>? Tasks = null, IReadOnlyList<string>? Audio = null)
{
    public IReadOnlyList<string> TaskLists => Tasks ?? [];

    public IReadOnlyList<string> AudioFiles => Audio ?? [];

    public int Count => Transcripts.Count + Sessions.Count + TaskLists.Count + AudioFiles.Count;
}
```

The transcripts and session folders deleted (or that *would* be, in a dry run), and the bytes freed. `Bytes`
includes the companions (screenshots, audio, summary, details, tasks) of each transcript. `TaskLists` holds the
task lists deleted **on their own** (older than `TaskDetection.KeepDays`); the task list of a deleted transcript
goes with it and is not listed there. `AudioFiles` is the same for the audio deleted next to transcripts that were
**kept** (`DeleteTranscriptAudio`). `Tasks` and `Audio` are optional so the older forms still compile.

## `RetentionService` (static partial class)

[`RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs). Its history: added with
diarization in commit `2f8c862` ("deletes old transcripts written by Earshot and old finished recordings,
hourly while running; never deletes other files or untranscribed sessions"), taught to delete screenshots
(`6799fa8`), audio files (`18d918e`), summaries (`37f142e`) and details (`9def4d5`) with their transcript,
to keep failed meetings (`1faac82`), restructured around one `Deleter` (`d3a1c32`), and made to share the
meeting list's marker rule (`4b647a6`).

### `Run`: line by line

```csharp
public static RetentionResult Run(EarshotOptions options, DateTimeOffset now, bool dryRun = false)
{
    var retention = options.Retention;
    var deleter = new Deleter(dryRun);
    var tasks = new List<string>();
    long bytes = 0;
    if (options.TaskDetection.KeepDays > 0)
    {
        try
        {
            bytes += DeleteOldTaskLists(options.Output.ExpandedTranscriptsDir, now - TimeSpan.FromDays(options.TaskDetection.KeepDays), deleter, tasks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The task lists are a side matter: the transcripts and recordings below are still cleaned up.
            Log.Warning($"Retention: could not go through the task lists: {ex.Message}");
        }
        if (!dryRun && tasks.Count > 0)
        {
            Log.Info($"Retention: deleted the tasks of {tasks.Count} meeting(s) older than {options.TaskDetection.KeepDays} day(s).");
        }
    }

    if (retention.Days <= 0)
    {
        return new RetentionResult([], [], bytes, tasks);
    }

    var cutoff = now - TimeSpan.FromDays(retention.Days);
    var transcripts = new List<string>();
    var sessions = new List<string>();
    var audio = new List<string>();
    if (retention.DeleteTranscripts)
    {
        bytes += DeleteOldTranscripts(options.Output.ExpandedTranscriptsDir, cutoff, deleter, transcripts);
    }
    else if (retention.DeleteTranscriptAudio)
    {
        bytes += DeleteOldTranscriptAudio(options.Output.ExpandedTranscriptsDir, cutoff, deleter, audio);
    }

    if (retention.DeleteAudio)
    {
        bytes += DeleteOldRecordings(options.Output.ExpandedAudioDir, cutoff, deleter, sessions);
    }

    if (!dryRun)
    {
        Log.Prune(retention.Days);
        if (transcripts.Count + sessions.Count + audio.Count > 0)
        {
            Log.Info($"Retention: deleted {transcripts.Count} transcript(s), {audio.Count} audio file(s) of kept transcripts and {sessions.Count} recording(s) older than {retention.Days} day(s).");
        }
    }

    return new RetentionResult(transcripts, sessions, bytes, tasks, audio);
}
```

0. **Task lists first**, with their own period (`TaskDetection.KeepDays`, 0 = off) and their own cutoff. The
   `try`/`catch` makes them a side matter: an `IOException` or `UnauthorizedAccessException` while going through
   them is a warning, and the transcripts and recordings are still cleaned up. Their log line is separate.
1. `var retention = options.Retention` — the section is read **once**: if the configuration is reloaded
   during the run (`LiveConfig` swaps sections), the run stays consistent.
2. `Days <= 0` means "keep forever" (validation allows 0–3650): only the task lists (if any) are returned.
3. `cutoff = now - Days`. `now` is a parameter, not `DateTimeOffset.Now` inside, so tests pass a fixed date
   (`2026-12-20 12:00 UTC` in `RetentionTests`).
4. One `Deleter` for the whole run: it is the only thing that knows whether this is a dry run.
5. Transcripts, then recordings, each behind its own switch. When the transcripts are kept, `DeleteTranscriptAudio`
   still deletes the audio next to the old ones; when they are deleted, their audio goes with them anyway.
6. Only a real run prunes the logs (`Log.Prune(Days)` deletes `earshot-*.log` files older than the same
   period) and writes a log line, and only when something was deleted (so the hourly run does not fill the
   log with "deleted 0").

### `DeleteOldTranscripts`

```csharp
private static long DeleteOldTranscripts(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var file in OldTranscripts(root, cutoff))
    {
        var size = file.Length;
        if (deleter.Delete(file))
        {
            deleted.Add(file.FullName);
            bytes += size + DeleteScreenshots(file.FullName, deleter) + DeleteAudioFiles(file.FullName, deleter) + deleter.DeleteIfExists(MeetingSummary.PathOf(file.FullName)) + deleter.DeleteIfExists(MeetingDetailsFile.PathOf(file.FullName)) + deleter.DeleteIfExists(TaskDetection.TaskStore.PathOf(file.FullName));
        }
    }

    if (!deleter.DryRun)
    {
        RemoveEmptyDirectories(root);
    }

    return bytes;
}
```

- The size is read **before** the delete (after it, `FileInfo.Length` would throw).
- The companions are deleted **only if the transcript itself was deleted**: a transcript that is locked (open
  in an editor) keeps its screenshots, audio, summary, details and tasks, and is tried again next hour.
- What belongs to `2026-12-05\1400-teams.md`:

| Companion | Path | Rule |
|---|---|---|
| Screenshots | `1400-teams\*.png` | Only PNGs named like a timestamp (`DeleteScreenshots`). |
| Audio | `1400-teams.mp3`, `.me.mp3`, `.others.mp3` (or `.wav`) | `MeetingAudioExporter.FilesOf`. |
| Summary | `1400-teams.summary.md` | `MeetingSummary.PathOf`. |
| Details | `1400-teams.details.json` | `MeetingDetailsFile.PathOf`. |
| Tasks | `1400-teams.tasks.json` | `TaskStore.PathOf` ([task detection](core-task-detection.md)). |

- After the loop, `RemoveEmptyDirectories` removes the date folders (and any other folders) left empty,
  deepest first (`OrderByDescending(d => d.Length)`: a longer path is never a parent of a shorter one, so
  children are visited before their parents).

### `OldTranscripts` and the marker check

```csharp
private static IEnumerable<FileInfo> OldTranscripts(string root, DateTimeOffset cutoff)
{
    if (!Directory.Exists(root))
    {
        return [];
    }

    return TranscriptFiles.Enumerate(root, skipInaccessible: true)
        .Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime && IsEarshotTranscript(f.FullName))
        .ToList();
}

public static bool IsEarshotTranscript(string path)
{
    if (MeetingSummary.IsSummary(path))
    {
        return false; // an agent may copy the transcript's front matter into it
    }

    try
    {
        return TranscriptLibrary.IsEarshotTranscript(new FileInfo(path));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
    {
        return false;
    }
}
```

- `skipInaccessible: true`: a folder that cannot be read is skipped, and so are **hidden and system files**
  (the default of .NET's `EnumerationOptions`), which a user would not expect to see deleted.
- The **age** of a transcript is its file's **last write time**, not the meeting date in its header. Reading
  the date of a file is cheap; the marker check reads the file, so it comes second in the `&&`.
- `.ToList()` materializes the list **before** anything is deleted: deleting while enumerating a directory
  can make the enumeration skip or repeat entries.
- `IsEarshotTranscript` is the safety rule:
  1. A `.summary.md` is never a transcript (an agent may copy the transcript's front matter, marker
     included, into its summary: test `The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself`).
  2. Otherwise **the same rule as the meeting list** (`TranscriptLibrary.IsEarshotTranscript`, commit
     `4b647a6`): Markdown with `generator: Earshot` inside a front matter that starts on line 1, or a text file
     whose first line is Earshot's header and whose last lines carry `Generated by Earshot`. So "notes that only
     mention the marker are not transcripts" (test of that name, with three tricky notes).
  3. Any read or parse error → "not ours" → kept. **When in doubt, keep.**

### `DeleteOldTranscriptAudio`

```csharp
long bytes = 0;
foreach (var transcript in TranscriptFiles.Enumerate(root, skipInaccessible: true).Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime).ToList())
{
    // The audio first: every transcript ever kept is looked at each time, and few of them still have any.
    var files = MeetingAudioExporter.FilesOf(transcript.FullName).Select(f => new FileInfo(f)).ToList();
    if (files.Count == 0 || !IsEarshotTranscript(transcript.FullName))
    {
        continue;
    }

    // The links first: a transcript that cannot be changed now (open in another program) keeps its audio until next time.
    if (!deleter.DryRun && !SafeFile.Try(() => TranscriptWriter.UnlinkAudioFiles(transcript.FullName)))
    {
        Log.Warning($"Retention: {transcript.Name} could not be changed; its audio stays for now.");
        continue;
    }

    foreach (var file in files) { /* deleter.Delete(file), add to deleted, sum the bytes */ }
}
```

Runs only when the transcripts are kept. The age and the marker rule are those of `OldTranscripts`; what changes is
what goes: the `.mp3`/`.wav` files, not the transcript, its screenshots, summary or details. As transcripts now pile
up forever, the cheap question ("does it have audio?") comes before reading the file for the marker. The links to the
audio at the top of the transcript go first (`UnlinkAudioFiles`, which keeps the file's date, so the transcript does not
look recent). When the transcript cannot be changed, because another program has it open, its audio waits for the next run.

### `DeleteOldTaskLists`

```csharp
private static long DeleteOldTaskLists(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var path in TaskDetection.TaskStore.All(root))
    {
        var file = new FileInfo(path);
        if (!file.Exists || TaskDetection.TaskStore.Load(path) is not { } list || list.State != TaskDetection.TaskFileState.Done)
        {
            continue;
        }

        var started = list.StartedAt != default ? list.StartedAt : new DateTimeOffset(file.LastWriteTimeUtc);
        if (started >= cutoff)
        {
            continue;
        }

        var size = file.Length;
        if (deleter.Delete(file))
        {
            deleted.Add(path);
            bytes += size;
        }
    }

    return bytes;
}
```

- `TaskStore.All(root)` lists every `*.tasks.json` under the transcripts folder, newest first. It enumerates with
  `IgnoreInaccessible = true`, so a folder it cannot read (`System Volume Information` when the transcripts folder
  is a drive's root) is skipped instead of throwing. A missing folder gives an empty list.
- Only a file `TaskStore.Load` can read as a task list is touched; anything else with that suffix is left alone.
- Only a meeting that has **ended** (`State == Done`, the file moved next to its transcript): a meeting still
  recorded or transcribed keeps its list.
- The age is the meeting's **start** (`StartedAt`), or the file's last write time when it has none.
- Only the task list goes: the transcript stays (test
  `Task_lists_go_after_their_own_days_even_when_the_transcripts_stay`).

### `DeleteScreenshots`

```csharp
private static long DeleteScreenshots(string transcriptPath, Deleter deleter)
{
    var directory = TranscriptWriter.ImagesDirectory(transcriptPath);
    if (!Directory.Exists(directory))
    {
        return 0;
    }

    var bytes = deleter.DeleteAll(new DirectoryInfo(directory).EnumerateFiles("*.png").Where(f => ScreenshotName().IsMatch(f.Name)).ToList());
    if (!deleter.DryRun && !Directory.EnumerateFileSystemEntries(directory).Any())
    {
        SafeFile.Try(() => Directory.Delete(directory));
    }

    return bytes;
}

[GeneratedRegex(@"^\d{2,}-\d{2}-\d{2}(-\d+)?\.png$", RegexOptions.IgnoreCase)]
private static partial Regex ScreenshotName();
```

Only files named like Earshot's screenshots are deleted: `00-12-34.png`, or `00-12-34-2.png` when two were
taken in the same second (`FileNameTemplate.MakeUnique`). A `diagram.png` the user dropped in the folder is
kept, and then the folder is kept too (it is not empty). Test:
`What_belongs_to_an_old_transcript_goes_with_it_and_a_dry_run_counts_the_same`.

### `DeleteOldRecordings`

```csharp
private static long DeleteOldRecordings(string audioDir, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var session in new SessionStore(audioDir).All())
    {
        // Failed meetings have no transcript yet: their audio is all there is, so it waits for a retry
        // ("earshot retry") or an explicit discard ("earshot retry --discard").
        if (session.Status != SessionStatus.Done || (session.EndedAt ?? session.StartedAt) >= cutoff)
        {
            continue;
        }

        var size = DirectorySize(session.Directory);
        if (deleter.DeleteDirectory(session.Directory))
        {
            deleted.Add(session.Directory);
            bytes += size;
        }
    }

    return bytes;
}
```

- **Only `Done`** sessions are deleted. `Recording`, `Pending`, `Transcribing` and `Failed` are always kept,
  whatever their age (test `Deletes_old_finished_recordings_but_never_pending_or_failed_ones`).
- The age of a recording is its **end** (`EndedAt`), or its start when the end is unknown.
- `SessionStore.All()` only returns folders with a valid `session.json`: a folder Earshot does not recognize
  in the recordings folder is never touched.
- The whole session folder goes: `me.wav`, `others.wav`, `session.json`, the caches (`*.chunks.json`,
  `*.diarization.json`) and the voice prints.

### The `Deleter` (private nested class): one place for the dry run

```csharp
private sealed class Deleter(bool dryRun)
{
    public bool DryRun { get; } = dryRun;

    public bool Delete(FileInfo file) => DryRun || SafeFile.Try(file.Delete);

    public bool DeleteDirectory(string directory) => DryRun || SafeFile.Try(() => Directory.Delete(directory, recursive: true));

    public long DeleteAll(IEnumerable<FileInfo> files) { /* sums the sizes of the files it deleted */ }

    public long DeleteIfExists(string path) { /* "1400-teams.summary.md", "1400-teams.details.json" */ }
}
```

`DryRun || ...` short-circuits: in a dry run nothing is called and every delete "succeeds". So **the same
code path** counts files and bytes in both modes, and the test checks that a dry run reports exactly what the
real run then deletes (`Assert.Equal(... dry ..., ... real ...)`). Before commit `d3a1c32`, every helper
(`DeleteScreenshots`, `DeleteAudioFiles`, `DeleteSummary`, `DeleteDetails`...) took a `bool dryRun` and
repeated its own `dryRun || SafeFile.Try(...)`; the `Deleter` keeps that decision in one place, so a new kind
of companion file cannot forget it.

`SafeFile.Try` turns `IOException` and `UnauthorizedAccessException` into `false`: a file in use (an MP3
playing, a transcript open in an editor that locks it) is skipped this hour and retried the next.

### `RemoveEmptyDirectories` and `DirectorySize`

`RemoveEmptyDirectories(root)` walks every subfolder of the transcripts folder, deepest first, and deletes
those with no entries. `DirectorySize` sums every file of a session folder.

## When it runs (schedule)

```csharp
private static async Task RetentionLoopAsync(EarshotOptions options, CancellationToken cancellationToken)
{
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (options.Retention.Days > 0 || options.TaskDetection.KeepDays > 0)
                {
                    await Task.Run(() => RetentionService.Run(options, DateTimeOffset.Now), cancellationToken);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Retention cleanup failed: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromHours(1), cancellationToken);
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

In [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs): **at start-up, then every hour**,
on a thread-pool thread (`Task.Run`, so a large folder never delays the recorder's other loops). `options` is
the live, reloadable object, so a new `Retention.Days` or `TaskDetection.KeepDays` applies from the next hourly
run. An I/O failure is a
warning, and the loop goes on. The app and `earshot cleanup` do not need the recorder to be running.

`earshot cleanup` ([`CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs)):

| Option | Effect |
|---|---|
| `--dry-run` | Lists "would delete" lines and the total, deletes nothing. |
| `--days N` | Overrides `Retention.Days` for this run only (must be at least 1; the file is not changed). `TaskDetection.KeepDays` is not overridden. |

It prints each path (transcripts, audio of kept transcripts, recordings, then task lists) and a summary in MB (`Bytes / (1024 × 1024)`); the
summary names only the kinds that are on. With `Days = 0` (and no `--days`) **and** `TaskDetection.KeepDays = 0`
it says retention is disabled and exits.

> 🧪 **Try it.** See what retention would delete, without deleting anything:
> ```powershell
> earshot cleanup --dry-run
> earshot cleanup --dry-run --days 7
> ```
> Both are read-only. (Without `--dry-run` it really deletes, so keep the flag.)

## What is never deleted (summary)

| Kept | Why |
|---|---|
| Files in the transcripts folder without Earshot's marker | Not Earshot's. |
| `.summary.md` files on their own (their transcript is recent, or was deleted by hand) | Never a transcript; deleted only with one. |
| Hidden and system files, unreadable folders | Skipped by the enumeration. |
| PNGs not named like a timestamp, and their folder | The user's own files. |
| Recordings `Recording`, `Pending`, `Transcribing` | Not transcribed yet. |
| Recordings `Failed` | Their audio is all there is: retry or `earshot retry --discard`. |
| Anything locked or protected | `SafeFile.Try`: retried next hour. |
| The task list of a meeting not ended yet (`State` not `Done`) | Still written by the recorder and the app. |
| Transcripts, when `DeleteTranscripts = false` (a new install) | Only their audio goes, with `DeleteTranscriptAudio`, and the links to it. |
| Everything, when `Days = 0` and `TaskDetection.KeepDays = 0` | "Keep forever". |

## What if...?

| Situation | What happens |
|---|---|
| The user edits an old transcript | Its last-write time is now recent: it is kept for another `Days` days (the recording, aged by its end time, may still go). |
| A transcript is open and locked | It is skipped, with all its companions, and retried next hour. |
| `recordings export` adds audio links to an old transcript | Same as an edit: the transcript's age restarts. |
| `Audio.KeepAudio = false` | Session folders are deleted right after transcription; retention has little left to do there. |
| A meeting failed 40 days ago | Its recording is still there; the tray keeps offering a retry. |
| The configuration changes `Days` to 0 while running | The next hourly run deletes only old task lists, or nothing when `TaskDetection.KeepDays` is 0 too (the loop checks both each time). |
| `DeleteTranscripts = false` and `DeleteTranscriptAudio = false` | Transcripts and the MP3s next to them stay; only old recordings go. |
| `Days = 0` and `TaskDetection.KeepDays = 30` | Transcripts are kept forever; their `.tasks.json` go after 30 days. |
| The transcripts folder is a drive's root (`System Volume Information` cannot be read) | `TaskStore.All` skips the folder (`IgnoreInaccessible`); any other `IOException` or `UnauthorizedAccessException` while going through the task lists is a warning, and the rest of the cleanup still runs. |
| The transcripts folder does not exist | Nothing to do (`Directory.Exists` check). |
| A dry run | Same lists and byte count as the real run; no folders removed, logs not pruned. |

## Settings that affect this module

| Key | Default | Validation | Reload |
|---|---|---|---|
| `Retention.Days` | `30` | 0 (keep forever) to 3650 | Live (next hourly run). |
| `Retention.DeleteTranscripts` | `true` | — | Live. |
| `Retention.DeleteTranscriptAudio` | `false` | — | Live. Only matters while `DeleteTranscripts` is off. |
| `Retention.DeleteAudio` | `true` | — | Live. |
| `TaskDetection.KeepDays` | `30` | 0 (as long as the transcript) to 3650 | Live (next hourly run). |
| `Output.TranscriptsDir`, `Output.AudioDir` | see [Core: configuration](core-configuration.md) | — | Folders searched (`AudioDir` changes need a restart of the recorder anyway). |

These are the defaults of a file that does not have the keys. A new install is saved with
`DeleteTranscripts = false` and `DeleteTranscriptAudio = true`
([`EarshotOptions.ForNewInstall`](core-configuration.md#earshotoptions-and-the-option-classes)).

Default 30 days since commit `8c72795` (it was 7): "the transcripts, screenshots and recordings stay 30
days". Test: `Audio_and_transcripts_are_kept_for_30_days_by_default`.

## Tests

[`RetentionTests.cs`](../../../../tests/Earshot.Tests/Retention/RetentionTests.cs) (fixed `Now`, temp folders,
`File.SetLastWriteTimeUtc` to age files):

| Test | What it proves |
|---|---|
| `Deletes_old_transcripts_and_keeps_recent_ones` | Old Markdown and text transcripts go, a recent one stays, the empty date folder is removed. |
| `Never_touches_files_that_earshot_did_not_write` | A year-old `my-notes.md` stays. |
| `Notes_that_only_mention_the_marker_are_not_transcripts` | The marker in body text, below a user's own front matter, or at the end of a text file that does not start like a transcript: all kept. |
| `Deletes_old_finished_recordings_but_never_pending_or_failed_ones` | Only the old `Done` session goes; `Failed` and `Pending` (30 days old) and a recent `Done` stay. |
| `What_belongs_to_an_old_transcript_goes_with_it_and_a_dry_run_counts_the_same` | Screenshots (incl. `-2`), MP3, `.me.wav`, summary, details and the session go; `diagram.png` and its folder stay; dry run equals real run, bytes included. |
| `Dry_run_reports_without_deleting` | The file is listed and still there. |
| `Zero_days_keeps_everything_and_switches_can_disable_each_kind` | `Days = 0`, and `DeleteTranscripts = false`. |
| `The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself` | A summary with a copied marker is not a transcript; it goes with its old transcript; a recent one stays. |
| `Task_lists_go_after_their_own_days_even_when_the_transcripts_stay` | With `Days = 0` and `KeepDays = 30`: the 40-day-old list goes (dry run lists the same), its transcript stays; a recent list and a 60-day-old `Live` one stay; `KeepDays = 0` deletes nothing; the default is 30. |
| `A_new_install_keeps_the_texts_and_deletes_only_old_audio` | With `ForNewInstall()`: the old MP3 goes, its transcript stays, so does a recent MP3 and an MP3 next to a note that is not Earshot's; dry run equals real run. |
| `A_kept_transcript_no_longer_links_the_audio_that_was_deleted` | In Markdown and in text: once the MP3 is gone, the transcript is exactly that of a meeting that never had one, with the date it had; one that is open in another program keeps its MP3. |
| `A_configuration_of_an_older_version_keeps_meaning_what_it_meant` | A file without `DeleteTranscriptAudio`: when it keeps the transcripts, their MP3s are not deleted; when it is empty (`{}`), transcripts are still deleted. |
| `Audio_and_transcripts_are_kept_for_30_days_by_default` | The defaults of the option class. |

Also: `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` and
`TranscriptFilesTests.Only_the_retention_skips_hidden_files`.

## Self-check

1. A 60-day-old `Failed` session sits in the recordings folder with `Retention.Days = 30`. Is it deleted?
   <details><summary>Answer</summary>No. Only <code>Done</code> sessions are deleted. A failed one waits for
   <code>earshot retry</code> or <code>earshot retry --discard</code>.</details>

2. Why does retention not simply look for the text `generator: Earshot` anywhere in a `.md` file?
   <details><summary>Answer</summary>A user's note can mention it (documentation, a copied header). Retention
   uses the meeting list's rule: the marker must be inside a front matter that begins on line 1 (or the text
   transcript's header and footer), and summaries are excluded.</details>

3. How does the dry run guarantee it reports exactly what a real run would delete?
   <details><summary>Answer</summary>Both run the same code; only the <code>Deleter</code> differs:
   <code>DryRun || SafeFile.Try(...)</code> returns true without deleting. Sizes are read the same way in
   both.</details>

4. A transcript is locked by an editor. What happens to its MP3 and summary?
   <details><summary>Answer</summary>They are kept: companions are deleted only when the transcript itself was
   deleted. Everything is tried again an hour later.</details>

5. Which date decides a transcript's age, and which a recording's?
   <details><summary>Answer</summary>A transcript: its file's last-write time. A recording: the session's
   <code>EndedAt</code> (or <code>StartedAt</code>).</details>

6. When does the recorder run retention?
   <details><summary>Answer</summary>At start-up and then every hour, on a thread-pool thread, while
   <code>Retention.Days &gt; 0</code> or <code>TaskDetection.KeepDays &gt; 0</code>.</details>
