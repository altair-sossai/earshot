# Support and troubleshooting

[← Installer](03-installer.md) · [Home](../README.md) · Next: [Threat model →](../06-security-and-privacy/01-threat-model.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> 📖 **From scratch:** [Environment variables](../08-concepts/environment-variables.md),
> [Producer-consumer queue](../08-concepts/producer-consumer-queue.md) (the transcription queue) and
> [Atomic file writes](../08-concepts/atomic-file-writes.md) (how `status.json` is written).

This page is for the person who has to answer "it does not work" for Earshot: where the evidence is, what each
diagnostic command really reads, how failed transcriptions are retried, what each row of the README's
troubleshooting table means in the code, and how to collect information **without leaking a meeting**.

| Piece | Role |
|---|---|
| [`Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs) | The log file writer |
| [`Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `status.json`: what the background recorder is doing, every second |
| [`Commands/StatusCommand.cs`](../../../../src/Earshot.Cli/Commands/StatusCommand.cs) | `earshot status` |
| [`Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry [--discard]` |
| [`Commands/GpuCommands.cs`](../../../../src/Earshot.Cli/Commands/GpuCommands.cs), [`DevicesCommand.cs`](../../../../src/Earshot.Cli/Commands/DevicesCommand.cs) | `earshot gpu`, `earshot devices` |
| [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs), [`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | Attempts, failures, automatic retries |
| [`Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | "Transcription failed" balloon, *Retry failed transcriptions* menu |
| [`TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs), [`Commands/TasksCommands.cs`](../../../../src/Earshot.Cli/Commands/TasksCommands.cs) | Task detection's log lines and status; `earshot tasks replay` |
| `CONTRIBUTING.md`, `SECURITY.md`, `.github/ISSUE_TEMPLATE/bug_report.md` | What users are asked to send, and what never to send |

---

## What it is for

Earshot runs unattended, in the background, for weeks. When something goes wrong (a meeting not recorded, a
transcription failing, a slow GPU) nobody is watching. So the code leaves three kinds of evidence:

1. **A daily log file** with operational events (never what was said).
2. **A status file** rewritten every second while the recorder runs, read by the tray, the dashboard and the app.
3. **The session folders** of meetings not transcribed yet, each with a `session.json` holding its status,
   attempts and last error.

And it gives the user commands that read that evidence (`earshot status`, `earshot gpu`, `earshot devices`)
plus one that acts on it (`earshot retry`).

```mermaid
flowchart LR
    ENG["Background recorder<br/>(earshot run)"] -->|"Log.Info/Warning/Error"| LOG[("logs\earshot-yyyyMMdd.log")]
    ENG -->|"every second"| ST[("status.json")]
    ENG -->|"per meeting"| SJ[("recordings\...\session.json")]
    ST --> TRAY["tray icon / dashboard / app"]
    SJ --> STATUS["earshot status"]
    SJ --> RETRY["earshot retry"]
    LOG --> GPU["earshot gpu (Last used)"]
    LOG --> HUMAN["a person reading the log"]
```

---

## Where things are

From [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) (see
[Configuration](../03-modules/core-configuration.md)):

| What | Default | With `EARSHOT_HOME=X` |
|---|---|---|
| Settings `config.json` | `%APPDATA%\Earshot` | `X` |
| Logs | `%LOCALAPPDATA%\Earshot\logs` | `X\logs` |
| `status.json`, `voices.json`, `app.json`, locks | `%LOCALAPPDATA%\Earshot` | `X` |
| Recordings (session folders) | `%LOCALAPPDATA%\Earshot\recordings` (or `Output.AudioDir`) | `X\recordings` |
| Models | `%LOCALAPPDATA%\Earshot\models` (or `Model.Directory`) | `X\models` |
| Transcripts | `Documents\Earshot\Transcripts` (or `Output.TranscriptsDir`) | `X\transcripts` |
| Task detection, during a meeting | `tasks.json` and `live.md` in the meeting's recording folder | same, under `X\recordings` |
| Task detection, afterwards | `<transcript name>.tasks.json` next to the transcript | same, under `X\transcripts` |
| Page asked for by a task balloon | `open-page.txt` in `%LOCALAPPDATA%\Earshot` (read once, ignored after a minute) | `X` |

`earshot config path` prints the settings file; `earshot status` prints the transcripts folder.

---

## The log

```csharp
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>
/// Minimal file logger. By design it only receives operational metadata:
/// never write transcript text or audio content here.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static string? _directory;

    public static event Action<LogEntry>? Written;

    /// <summary>Info by default; set EARSHOT_LOG_LEVEL=Debug to troubleshoot (e.g. why a GPU runtime was skipped).</summary>
    public static LogLevel MinimumLevel { get; set; } =
        Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;
```

- Four levels, ordered. Anything below `MinimumLevel` is dropped.
- **`EARSHOT_LOG_LEVEL`** (`debug`, `Debug`... case-insensitive) is read **once**, when the class is first used.
  Changing it needs a restart of the process. An invalid value means `Info`.
- `Written` is an event raised for every entry that passed the level filter; the background recorder subscribes
  to it to show recent events (below).

```csharp
    public static void Error(string message, Exception? exception = null) =>
        Write(LogLevel.Error, exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");

    /// <summary>Writes the full exception (with stack trace) to the log file only, for troubleshooting.</summary>
    public static void Exception(string message, Exception exception) =>
        Write(LogLevel.Debug, $"{message}{Environment.NewLine}{exception}", force: true);
```

- `Error` with an exception appends only the **type and message** (one line).
- `Exception` writes the **full stack trace**, at Debug level but **forced**: it is written even when the level
  is Info, and it is **not** raised through `Written`, so stack traces never reach `status.json` or the UI. It is
  used for an unhandled CLI error ([`Program.cs`](../../../../src/Earshot.Cli/Program.cs): "Unhandled error
  details:") and for audio export failures (`MeetingAudioExporter`).

```csharp
    private static void Write(LogLevel level, string message, bool force)
    {
        if (level < MinimumLevel && !force)
        {
            return;
        }

        var entry = new LogEntry(DateTimeOffset.Now, level, message);
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
                File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
            }
        }
        catch (IOException)
        {
            // Logging must never break recording.
        }
        catch (UnauthorizedAccessException)
        {
        }
        // ...
    }
```

- **One file per day**, named by local date: `earshot-20261205.log`.
- **One line per entry** (except forced stack traces): local time with milliseconds, the level in capitals,
  the message. Example *(illustrative values, real format)*:

```text
2026-12-05 09:30:12.415 [INFO] Microphone in use by 'ms-teams'. Starting session.
2026-12-05 10:02:47.008 [INFO] Session 20261205-093012: transcript written (84 paragraphs, 2 screenshot(s)).
```

  (The two message texts come from [`EngineEvents`](../../../../src/Earshot.Core/Pipeline/EngineEvents.cs).)
- `InvariantCulture`: the same format on every Windows language.
- `lock (Gate)`: threads of one process do not interleave lines. Several Earshot processes (the recorder, a
  CLI command, the app) append to the same file; `File.AppendAllText` opens, appends and closes each time, so
  they take turns. If the file is briefly locked by another one, the `IOException` is swallowed and that line
  is lost: **"Logging must never break recording."**
- The folder is created on demand.

**Pruning.** `Log.Prune(keepDays = 14)` deletes `earshot-*.log` files not written for 14 days. It runs at every
start of `earshot.exe` ([`Program.cs`](../../../../src/Earshot.Cli/Program.cs) line 15), and the retention
service also calls it with `Retention.Days` when retention is on.

### What the log contains, and what it does not

The rule is in the class comment and the README ("Logs ... contain operational metadata only, never what was
said"). In practice a log line may contain:

- the **app** that used the microphone (`ms-teams`, `chrome`...), session ids (date and time), durations,
  counts, model names, runtimes and GPU names;
- **file names of transcripts**, which by default include the meeting's title when the app shows one (the
  default file name template is `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}`);
- **folder paths**, which include the Windows user name;
- **exception messages** (one line each);
- when [meeting details](../03-modules/core-details.md) are on, the line `Details of <file> written in <s>s:
  <subject> · <tags>`, where subject and tags are generated **from the transcript**;
- when [task detection](../03-modules/core-task-detection.md) is on, only ids, times, counts and the model: a task
  found is logged as `Task <id> found in <session> at 12:34 (40s after it was said, high confidence).`, never with
  its title (the code says why: "the title comes from what was said, and the log never holds that"). The task
  files themselves (`tasks.json`, `<name>.tasks.json`) and `live.md` **do** hold what was said.

The last two points are worth knowing before asking anyone to share a log; see
[Collecting information safely](#collecting-information-safely).

### Debug level: what it adds

The most useful Debug content is from whisper.cpp itself.
[`WhisperTranscriber`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs) forwards the native
library's own log:

```csharp
// whisper.cpp and the library loader explain here why a runtime (e.g. CUDA) was skipped.
Whisper.net.Logger.LogProvider.AddLogger((level, message) =>
{
    if (!string.IsNullOrWhiteSpace(message))
    {
        GpuDevices.Observe(message);
        var name = level.ToString();
        var important = name.Contains("Error", StringComparison.OrdinalIgnoreCase) || name.Contains("Warn", StringComparison.OrdinalIgnoreCase);
        Log.Write(important ? LogLevel.Warning : LogLevel.Debug, "whisper: " + message.Trim());
    }
});
```

Native errors and warnings always reach the log (as Warning); the rest (which DLL was tried, which GPU was
found, model loading details) only at Debug. That is why the README says: "Set `EARSHOT_LOG_LEVEL=Debug` to
log why a runtime was skipped."

> ⚠️ **Watch out.** The background recorder started at logon (Run key) or from the installer does **not** see a
> `$env:EARSHOT_LOG_LEVEL` set in a terminal. Either run it from that terminal
> (`earshot run --foreground`), or set the variable for the user (*System → Environment variables*, or
> `[Environment]::SetEnvironmentVariable('EARSHOT_LOG_LEVEL', 'Debug', 'User')`) and restart Earshot. Remove it
> afterwards: Debug logs grow quickly.

---

## The status file

[`StatusFile`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) is how separate processes (tray menu,
dashboard, app) see what the recorder is doing:

```csharp
/// <summary>
/// What the background process is doing, published every second so that separate processes
/// (the dashboard window, the tray menu) can show it. Contains metadata only, never transcript text.
/// </summary>
public sealed record StatusSnapshot(
    string Version,
    int ProcessId,
    DateTimeOffset UpdatedAt,
    EngineState State,
    TriggerMode Mode,
    string? CurrentApp,
    double RecordingSeconds,
    float MicLevel,
    float SystemLevel,
    int QueueLength,
    string? TranscribingSession,
    double TranscribingProgress,
    string? LastTranscript,
    string? LastError,
    string Model,
    string Language,
    string TranscriptsDir,
    IReadOnlyList<StatusEvent> Events,
    IReadOnlyList<QueueEntry>? Queue = null,
    IReadOnlyList<FailedEntry>? Failed = null,
    DateTimeOffset? PausedUntil = null,
    TaskDetection.TaskDetectionStatus? Tasks = null,
    IReadOnlyDictionary<string, string>? AppNames = null,
    string? AvailableUpdate = null)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);
    // ...
}
```

- Path: `status.json` in the local data folder. Written with `SafeFile.WriteAllTextAtomic` (temp file +
  rename), so a reader never sees half a file.
- **`StaleAfter` = 5 s.** A snapshot older than that means the recorder is gone (crashed or stopped without
  deleting the file): readers treat it as "not running".
- `Events`: the **last 8 log entries** of the recorder process (`RunCommand.EventLines = 8`, fed by
  `Log.Written`). Forced stack traces are excluded (see above).
- `LastError` and `Failed`: what the tray uses for its notifications.
- `AvailableUpdate`: the newer version found, when the user has to ask for it (`Updates.AutoInstall` off); otherwise null.
- `Tasks`: null while task detection is off. Otherwise `State` (`setup`, `ready`, `listening`, `paused`, `error`,
  `finishing`), `Count`, `New`, `Revision`, the task file and `live.md` paths, `Model`, `Problem` (why it cannot run,
  or the last check's error) and `Paused`. Counts and paths only, never what was said.
- `Read` returns `null` on any IO or JSON error: "Earshot is not running" is the safe interpretation.

> 🧪 **Try it.** While Earshot runs, `Get-Content "$env:LOCALAPPDATA\Earshot\status.json" | ConvertFrom-Json |
> Select-Object Version, State, CurrentApp, QueueLength, LastError` shows the live state (read-only). It changes
> every second.

---

## `earshot status`

```csharp
public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
{
    var configStore = new ConfigStore();
    var options = configStore.Load();
    ShowOverview(configStore, options);
    ShowPendingSessions(options);
    ShowRecentTranscripts(options);
    return 0;
}
```

Three parts, all from files (it does **not** ask the running recorder anything):

1. **Overview panel:** `Version`, `Config` (the path, or "(defaults, not saved yet)"), `Mode`, `Language`,
   `Model` (with "(downloaded)" or "(missing)", checked on disk), `Transcripts`, `Start with Windows` (the Run
   key), `Speakers` ("Me / Others", or "told apart" plus a warning when the diarization models are not
   downloaded), `Retention` ("keep forever", "delete audio after 30 day(s), keep transcripts" or "delete after 30
   day(s)").
2. **"Sessions not transcribed yet"**: every session folder whose `session.json` status is not `Done`
   (Recording, Pending, Transcribing or Failed), with its duration and last **error message**. When one is
   Failed: "Failed meetings keep their audio: 'earshot retry' transcribes them again ('--discard' deletes
   them)."
3. **"Recent transcripts"**: the 5 newest files in the transcripts folder.

The version line is why CONTRIBUTING and the bug template ask for "`earshot status`".

---

## Failed transcriptions and retries

A transcription can fail: the GPU runs out of memory, the disk is full, a model file is corrupt, the native
library crashes the process. Earshot never deletes the audio of a meeting that has no transcript.

```mermaid
stateDiagram-v2
    [*] --> Recording
    Recording --> Pending: meeting ended
    Pending --> Transcribing: queue picks it (Attempts++)
    Transcribing --> Done: transcript written
    Transcribing --> Pending: exception, Attempts < 3 (retry in 30 s)
    Transcribing --> Failed: exception, Attempts ≥ 3
    Transcribing --> Pending: shutdown (Attempts--)
    Transcribing --> Failed: found "Transcribing" at start with Attempts ≥ 3 (crash loop)
    Failed --> Pending: earshot retry / tray / app (Attempts = 0)
    Failed --> [*]: earshot retry --discard (folder deleted)
    Done --> [*]
```

**Counting attempts** ([`SessionTranscriber.TranscribeAsync`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs)):

```csharp
session.Status = SessionStatus.Transcribing;
session.Attempts++;
session.Error = null;
store.Save(session);
// ...
catch (OperationCanceledException)
{
    // Interrupted (shutdown): leave it pending so it resumes next time.
    session.Status = SessionStatus.Pending;
    session.Attempts--;
    store.Save(session);
    throw;
}
catch (Exception ex)
{
    session.Error = ex.Message;
    session.Status = session.Attempts >= SessionStore.MaxAttempts ? SessionStatus.Failed : SessionStatus.Pending;
    store.Save(session);
    Log.Error($"Session {session.Id}: transcription failed (attempt {session.Attempts}).", ex);
    throw;
}
```

- `Attempts` is incremented and **saved before** the work starts. If the process dies in the middle (a native
  crash cannot be caught), the file still says `Transcribing` with the attempt counted.
- A shutdown is not a failure: the attempt is given back.
- An exception: keep the message, and after `MaxAttempts` = **3** mark the session `Failed`.

**Retry later** ([`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs)):
`RecordFailure` sets the status text. With attempts left: "Transcription failed for ... (attempt N, trying
again shortly)" and the session is queued again after `RetryDelay` = **30 s**. Out of attempts: "Could not
transcribe the meeting of ... after 3 attempts: ... Its audio is kept: retry from the tray menu or with
'earshot retry'."

**Crash loop protection** (`RecoverUnfinished`, at every start of the recorder):

```csharp
if (session.Status == SessionStatus.Transcribing && session.Attempts >= SessionStore.MaxAttempts)
{
    // Earshot died while transcribing it, every time: stop retrying at each start (a crash loop),
    // keep the audio, and let the user retry it.
    session.Status = SessionStatus.Failed;
    session.Error ??= "Earshot stopped while transcribing this meeting.";
    _store.Save(session);
    Log.Warning($"Session {session.Id} was interrupted during transcription {session.Attempts} times: marked as failed.");
    continue;
}
```

Without this, a meeting that crashes whisper.cpp would crash Earshot at every logon forever.

**What the user sees:** the tray balloon "Transcription failed" ("... Its audio is kept: right-click this icon
and choose Retry."), the menu item *Retry failed transcriptions (N)*, the app's Home page Retry button, and
`earshot status`. **Retention never deletes a failed session** (its audio "is all there is"; see
[Retention](../03-modules/core-retention.md)).

**`earshot retry`** ([`RetryCommand`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs)):

```mermaid
flowchart TD
    A["earshot retry"] --> B{"failed sessions?"}
    B -->|none| OK["No failed transcriptions."]
    B -->|yes| L["list them (time, app, duration, error)"]
    L --> D{"--discard?"}
    D -->|yes| DEL["delete their folders"]
    D -->|no| R{"recorder running?"}
    R -->|yes| SIG["EngineControl.RequestRetry()<br/>recorder requeues them (Attempts = 0)"]
    R -->|no| LOCK{"TryAcquire the lock"}
    LOCK -->|no| W["Earshot is starting; try again"]
    LOCK -->|yes| T["ensure models, transcribe each one here<br/>with a progress bar"]
```

When the recorder runs, transcription must happen **there** (one model in memory at a time), so the command
only signals it (a named event; see [Named kernel objects](../08-concepts/named-kernel-objects.md)). Otherwise
it takes the same lock the recorder would take and does the work itself.

---

## The README troubleshooting table, from the code side

| README row | What is happening in the code | Where |
|---|---|---|
| **"Transcription failed" notification** → fix the cause in `earshot status`, then *Retry* or `earshot retry` | 3 attempts used; the session is `Failed` and its `Error` is the last exception message, shown by `status` and `retry` | Above |
| **A game or voice chat starts recordings** → `Trigger.IgnoredApps` (e.g. `steam`), or `Trigger.OnlyApps` | Recording starts when **any** app holds the microphone. Patterns are matched against the app name and its key (path) with **word-start** matching (`MicActivityTracker.Matches`): `steam` matches `Steam\steamapps\game.exe` and `steamwebhelper.exe` but not `MSTeams`. Default ignored: `earshot`, `handy`, `typeless`, `SpeechUXWiz`, `WindowsSoundRecorder`, `VoiceRecorder` (commit `e4925b2`: "Stop 'steam' from hiding Teams") | [Detection](../03-modules/core-detection.md) |
| **Every line appears twice (Me and Others)** → keep `Transcription.RemoveEcho = true` or use headphones | Without headphones the microphone hears the speakers. `EchoFilter.Remove` drops a *Me* segment that overlaps an *Others* segment (±1.5 s) and shares ≥ 60 % of its words | [Transcription](../03-modules/core-transcription.md) |
| **Wrong words for names and jargon** → `earshot vocabulary add`; set the language | `Transcription.Vocabulary` is added to Whisper's prompt ("Whisper reads about 220 tokens of it"); `Language = auto` makes Whisper guess the language on its own | [Transcription](../03-modules/core-transcription.md) |
| **Transcription is slow** → `earshot gpu`, `earshot gpu install`, a smaller model, `EARSHOT_LOG_LEVEL=Debug` | `Model.Runtimes` (default `Cuda`, `Vulkan`, `Cpu`) is tried in order; a missing CUDA runtime falls back to Vulkan or CPU. `earshot gpu` shows the NVIDIA driver, the CUDA runtime, the order, the GPU setting and **Last used**, read back from the newest log line `Loaded model '...' on runtime ...` (`ModelLoadLog`) | [Transcription](../03-modules/core-transcription.md), [GPU runtimes](../08-concepts/gpu-runtimes-cuda-vulkan.md) |
| **Nothing is recorded** → `earshot devices`; check `IgnoredApps`; check the logs | `earshot devices` lists microphones and speakers (type, name, default, id) and suggests `config set Audio.MicDevice <name>`. The log line "Microphone in use by '...'. Starting session." shows whether detection fired at all | [Audio](../03-modules/core-audio.md), [Detection](../03-modules/core-detection.md) |
| **Too many / too few speakers** → `Transcription.Speakers`, `DiarizationThreshold`, `DiarizationWindowMinutes = 0` | `Speakers` = 0 means automatic. `DiarizationThreshold` (0.5) is the clustering threshold: higher = fewer speakers. Diarization runs in 10-minute windows joined by voice; 0 = the whole track at once | [Diarization](../03-modules/core-diarization.md), [Clustering](../08-concepts/clustering.md) |

> ⚠️ **Watch out.** The XML comments on `IgnoredApps` and `OnlyApps` in `EarshotOptions` still say
> "substring match, case-insensitive". The real rule is word-start matching (case-insensitive). Recorded in the
> findings.

### Diagnostic commands at a glance

| Command | Reads | Changes nothing? |
|---|---|---|
| `earshot --version` | The informational version compiled in | Yes |
| `earshot status` | Config, session folders, transcripts folder, Run key | Yes |
| `earshot gpu` (`gpu status`) | NVIDIA driver presence, CUDA runtime folder, config, the logs | Yes |
| `earshot devices` | Windows audio endpoints | Yes |
| `earshot models list` | Model catalog and models folder | Yes |
| `earshot startup status` | The Run key | Yes |
| `earshot config show` / `config path` | The settings | Yes |
| `earshot retry` | Failed sessions | **No**: transcribes or deletes |
| `earshot cleanup --dry-run` | What retention would delete | Yes (without `--dry-run` it deletes; since `95406e0` a mistyped option stops the command) |
| `earshot tasks replay <meeting>` | A recorded meeting, the settings | Yes for the meeting and the settings: it writes only to a new folder (`%TEMP%\earshot-replay\...` or `--out`). With a provider, the meeting's text **is sent** to it, as during a real meeting |

### Task detection

Task detection is off by default (`TaskDetection.Enabled`); everything below assumes it was turned on in the app
(the *AI tasks* page). The first place to look is the line at the top of the app's Tasks page, built from the same
checks as `status.json` → `Tasks`. See [Task detection](../03-modules/core-task-detection.md) for how it works.

| Symptom | What is happening in the code | What to check |
|---|---|---|
| "On, but it cannot run: there is no ... API key" | `TaskModels.Problem` → `ApiDetails.Problem`: no key for the provider in the Credential Manager. `Pace` returns null, so live passes keep the 2-minute pace and nothing is checked; `Tasks.State` is `setup` | Save the key on the *AI summaries* page; `earshot details key --test` |
| "... the language model of this computer is not downloaded" | Provider `local` (or `summaries` resolving to it) and `DetailsCatalog.Missing` is not empty | `earshot details download`, or the *AI summaries* page |
| "... transcription is off" | Detection needs live transcription: `Transcription.Enabled` is false | The *Transcription* page |
| The shortcut does nothing | `GlobalHotkey` is registered only by the recorder (`earshot run`) and only while detection is on. Invalid keys: `The task shortcut is invalid (...)`. Taken: `The task shortcut <keys> is already used by another app...` and a "Shortcut unavailable" balloon. No meeting followed: "Task not marked" balloon | The log at start (`Task shortcut: Shift+Win+K.` when it worked); `TaskDetection.Hotkey` (the same keys as `Screenshots.Hotkey` are refused while screenshots are on: "TaskDetection.Hotkey must differ from Screenshots.Hotkey (...)") |
| No tasks found | Was the meeting followed at all? Then checks ran; a failing check is retried, and after 3 failures in a row checks pause for a minute. Turning off *Detect tasks in this meeting* on the Tasks page pauses it for that meeting. `Sensitivity = strict` keeps only explicit requests | The log lines below; `EARSHOT_LOG_LEVEL=Debug` for one line per check; `earshot tasks replay <meeting> --sensitivity broad` on the same recording, which prints every task with when it was found |
| No task balloons | `TaskDetection.Notify` is `quiet` (only the count at the end) or `off`, or `Output.Notifications` is false, or no tray (the recorder runs in a console) | The settings; the Tasks page still shows the cards |
| "Could not save the tasks of ..." | `TaskStore.Update` waited 30 s for the `Tasks` mutex, or the folder is not writable; the change is kept in memory | Another process holding the file; disk and permissions |

The log lines, in the order a meeting produces them:

| Line | Level | Meaning |
|---|---|---|
| `Task detection follows <session> (<model> via <provider>).` | Info | The first live pass of a followed meeting. Missing: detection was off, could not run, or the meeting was paused. |
| `Task check of <session> up to 12:34: N new line(s), N task(s), answered in 2.1s.` | Debug | One check of the model. |
| `Task <id> found in <session> at 12:34 (40s after it was said, high confidence).` | Info | A task kept (`in the final reading` instead of a delay when found after the meeting). |
| `Task marked by the user at 12:34.` | Info | The shortcut was pressed. |
| `Task check of <session> failed (N in a row): <message>` | Warning | The model's error (network, key refused, invalid answer...). Also written to the file's `Error`, shown by the app. |
| `Task detection of <session>: N task(s) in N check(s), saved next to the transcript.` | Info | The final reading is done and the file was moved. |
| `Could not finish following <session>: ...`, `Could not tell that <session> ended: ...` | Warning | The engine caught an exception from the detector; recording and transcription go on. |
| `Live transcription pace unavailable: ...` | Warning | `Pace` threw; the engine keeps its own pace. |

---

## Collecting information safely

The project's own rules, from three places:

- **CONTRIBUTING.md**: report the version (`earshot status`), Windows version, meeting app, headphones or not,
  what happened, and "the relevant lines" of the log. "**Never attach recordings or transcripts of real
  meetings**, and check that log excerpts and screenshots do not show names or other private information. The
  logs contain operational metadata only, never what was said, but file paths may include your user name."
- **Bug report template**: the same fields, plus "GPU / runtime (the `runtime:` line of a transcript)", which is
  written in each transcript's front matter by
  [`TranscriptWriter`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs), and an HTML comment at the top:
  "Never attach recordings or transcripts of real meetings."
- **SECURITY.md**: security problems go through a **private** GitHub advisory, not an issue.

A practical checklist for the helper:

1. Ask for **lines**, not files: the excerpt around the problem time.
2. Ask the user to replace their user name in paths, and **meeting titles** in transcript file names.
3. If meeting details are on, ask them to remove the `Details of ... written` lines (subject and tags come from
   the transcript).
4. For a transcript problem, ask for the `runtime:` line and the front matter fields, never the text.
5. To reproduce, use `earshot transcribe` on an audio file **you** recorded, or the tests' synthetic audio.
6. Never ask for `config.json` whole: it may contain `OnSessionComplete` commands or paths. API keys are not
   in it (they are in the Windows Credential Manager; see [Credential Manager](../08-concepts/credential-manager.md)).
7. Never ask for `tasks.json`, `<name>.tasks.json` or `live.md`: they hold quotes and the live transcript. For a
   task detection problem, the log lines above and `status.json` → `Tasks` are enough.

---

## 🧪 Try it (on a throw-away data folder)

These commands use a temporary `EARSHOT_HOME`, so they read and write nothing of the real Earshot (its lock and
names get a different suffix; see [Build and publish](01-build-and-publish.md)):

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-support-demo"
earshot status          # defaults, "(defaults, not saved yet)", no sessions
earshot gpu             # driver, runtimes order, "Last used: (no transcription yet)"
earshot devices         # your microphones and speakers (read-only)
Get-ChildItem "$env:EARSHOT_HOME\logs"   # the log of these commands, if any line was written
Remove-Item Env:EARSHOT_HOME
```

---

## What if...?

| Situation | What happens |
|---|---|
| The disk is full | Log lines are silently lost (IOException swallowed); recording errors appear in `LastError` and the session error |
| The log folder is not writable | Same: logging never throws |
| Earshot crashes while transcribing the same meeting 3 times | At the next start the meeting is marked Failed ("Earshot stopped while transcribing this meeting.") instead of crashing again |
| The user runs `earshot retry` while the recorder is starting | "Earshot is starting; run 'earshot retry' again in a moment." (exit 1) |
| The recorder is running but does not answer the retry event | "Earshot is running but did not answer. Restart it and try again." |
| `status.json` is from a crashed recorder | Older than 5 s → readers say not running |
| `EARSHOT_LOG_LEVEL=verbose` | Not a level name → Info |
| The download of a model stops halfway | What arrived stays in `<model>.partial`; the next try (the app, `earshot models download`, or the recorder's start) writes "Continuing the download of ... at N MB." and goes on from there |
| Two parts of Earshot need the same model at once (the setup and the recorder) | One downloads, the other waits: "... is already being downloaded: waiting for it." |
| Claude or Codex does not find the meetings | `earshot connect claude` (or `codex`, or *Connect* on the app's AI summaries page), then close and open the agent. The log says what changed ("Claude: changed claude_desktop_config.json.") or why not ("Could not connect ...") |
| A log is wanted from 3 weeks ago | Gone: logs older than 14 days are pruned at each start |
| A task list is wanted from 2 months ago | Deleted after `TaskDetection.KeepDays` (30) once the meeting ended, or with its transcript |

---

## Self-check

1. Why is `session.Attempts` saved before transcription starts, and what would happen without it?
   <details><summary>Answer</summary>A native crash kills the process with no chance to run a <code>catch</code>. Saving first means the crash still counts; after 3 such crashes <code>RecoverUnfinished</code> marks the meeting Failed. Without it, Earshot could crash at every start forever.</details>
2. Why does `Log.Exception` write at Debug level with `force: true` instead of at Error?
   <details><summary>Answer</summary>The stack trace is for troubleshooting and should always reach the file, but it must not appear in the UI. <code>force</code> bypasses the level filter and skips the <code>Written</code> event, so it never reaches <code>status.json</code>.</details>
3. A user set `EARSHOT_LOG_LEVEL=Debug` in a terminal but the log shows no `whisper:` lines. Why?
   <details><summary>Answer</summary>The background recorder was started elsewhere (logon or tray) and does not inherit that terminal's variable; the level is also read only once per process. Set it for the user and restart Earshot, or run it in the foreground from that terminal.</details>
4. What does `earshot gpu` read to say "Last used"?
   <details><summary>Answer</summary>The newest log files, looking for the last line containing "Loaded model" and parsing "Loaded model '...' on runtime X (GPU)."</details>
5. Why does `earshot retry` not transcribe by itself when the recorder is running?
   <details><summary>Answer</summary>Only one process should load the model and transcribe; the command signals the recorder (<code>RequestRetry</code>), which requeues the failed sessions with their attempts reset.</details>
6. Name two things in a log that can be private even though logs "never contain what was said".
   <details><summary>Answer</summary>Paths with the Windows user name; transcript file names with meeting titles; the subject and tags of meeting details; exception messages.</details>
7. Why does `steam` in `IgnoredApps` not stop Teams recordings?
   <details><summary>Answer</summary>Matching is by word start: "steam" inside "MSTeams" does not start a word, so it does not match.</details>

📚 Going deeper:
[GitHub private vulnerability reporting](https://docs.github.com/code-security/security-advisories/guidance-on-reporting-and-writing-information-about-vulnerabilities/privately-reporting-a-security-vulnerability) ·
[`File.AppendAllText`](https://learn.microsoft.com/dotnet/api/system.io.file.appendalltext) ·
[Environment variables for a user](https://learn.microsoft.com/dotnet/api/system.environment.setenvironmentvariable)
