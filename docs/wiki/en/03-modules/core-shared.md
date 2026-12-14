# Shared helpers

[← Updates](core-updates.md) · [Modules](README.md) · [Home](../README.md) · Next: [Program and commands →](cli-program-and-commands.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/`](../../../../src/Earshot.Core/) (files at the root of the project) and
[`src/Earshot.Core/Diagnostics/`](../../../../src/Earshot.Core/Diagnostics/)

```
src/Earshot.Core/
├── AppInfo.cs           ← the product name and version, and the version parser used by updates
├── Durations.cs         ← "05:07" / "1:02:03": a meeting's length as people read it
├── DownloadInterruptedException.cs ← a download that stopped halfway: trying again is enough
├── HashedDownload.cs    ← download to a file 1 MB at a time while computing SHA-256 (documented in Updates)
├── JsonCacheFile.cs     ← CacheKey (settings → short key), ICacheData, JsonCacheFile<T> (a JSON cache beside a track)
├── SafeFile.cs          ← delete without failing; write through a temporary file (atomic replace); UTF-8 without BOM
└── Diagnostics/
    └── Log.cs           ← LogLevel, LogEntry, Log: the daily log file in %LOCALAPPDATA%\Earshot\logs
```

Pieces outside these files that take part:

| Piece | Where | Role |
|---|---|---|
| `Directory.Build.props` | [repo root](../../../../Directory.Build.props) | `<Version>0.1.0</Version>` for local builds, `IncludeSourceRevisionInInformationalVersion=false` |
| `release.yml` | [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Builds with `-p:Version=<tag without v>`, which becomes `AppInfo.Version` |
| `ChunkCache`, `DiarizationCache` | [Transcription](core-transcription.md), [Diarization](core-diarization.md) | The two users of `JsonCacheFile<T>` |
| `WhisperTranscriber.CacheKey`, `SpeakerDiarizer.CacheKey` | same | The two users of `CacheKey.For` |
| `RunCommand.OnLog` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Subscribes to `Log.Written` to show the last 8 events in the dashboard |
| `RetentionService` | [Retention](core-retention.md) | Calls `Log.Prune(Retention.Days)` |
| `TestSetup` (both test projects) | `tests/Earshot.Tests/Support/TestSetup.cs`, `tests/Earshot.App.Tests/TestSetup.cs` | `[ModuleInitializer]` that points `Log` at a temp folder |
| Tests | `tests/Earshot.Tests/` | `DurationsTests`, `SafeFileTests`, `LogMessageTests`, `HashedDownloadTests`, `ChunkCacheTests`, `UpdateServiceTests.Parses_versions` |

## What it is for

> 📖 **From scratch:** [Atomic file writes](../08-concepts/atomic-file-writes.md),
> [Cryptographic hash](../08-concepts/cryptographic-hash.md),
> [Semantic versioning](../08-concepts/semantic-versioning.md) and
> [Environment variables](../08-concepts/environment-variables.md).

These are the small pieces every module needs: "what version am I?", "write this file without ever leaving
half of it", "log this line", "remember this expensive result next to the audio, but only while the settings
are the same", "show 1 h 2 min 3 s as `1:02:03`". Most of them were extracted in the refactoring commits of
2026-12-05, each replacing several hand-written copies:

| Commit | Message |
|---|---|
| `faf58ca` | Core: one SafeFile helper deletes files quietly and writes them through a temporary file |
| `bfa24af` | Core: one download loop with SHA-256 for the models, CUDA, llama.cpp and updates |
| `0077452` | Core: the transcription and diarization caches share one cache file class and one key |
| `6424b78` | Core: one way to write a meeting's length, for the app and the command line |

`SafeFile`, `HashedDownload`, `ICacheData` and `JsonCacheFile<T>` are `internal`: only `Earshot.Core` (and its
test project, through `InternalsVisibleTo`) can use them.

```mermaid
flowchart LR
    subgraph Shared
        AI[AppInfo]
        DU[Durations]
        SF[SafeFile]
        JC[JsonCacheFile / CacheKey]
        HD[HashedDownload]
        LG[Log]
    end
    UPD[UpdateService] --> AI & HD & SF & LG
    CFG[ConfigStore] --> SF
    CC[ChunkCache / DiarizationCache] --> JC
    JC --> SF & LG
    UI["CLI dashboard, tray, app"] --> DU
    DL["Model, CUDA, llama.cpp downloads"] --> HD
    ALL["every module"] --> LG
```

## AppInfo

File: [`AppInfo.cs`](../../../../src/Earshot.Core/AppInfo.cs)

```csharp
public static class AppInfo
{
    public const string Name = "Earshot";

    public static string Version { get; } = ReadVersion();

    public static Version? ParsedVersion => TryParseVersion(Version, out var version) ? version : null;
    // ...
}
```

### Where the version comes from

```csharp
private static string ReadVersion()
{
    var informational = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    if (string.IsNullOrWhiteSpace(informational))
    {
        return "0.0.0";
    }

    var plus = informational.IndexOf('+');
    return plus >= 0 ? informational[..plus] : informational;
}
```

The .NET SDK writes an `[assembly: AssemblyInformationalVersion("...")]` attribute into every assembly, with the
value of the MSBuild `Version` property. The release workflow builds with `-p:Version=0.1.35` (the tag without
`v`), so a released `earshot.exe` says `0.1.35`; a local build says `0.1.0` (`Directory.Build.props`). The SDK
can append `+<git commit>` ("build metadata"); `Directory.Build.props` turns that off
(`IncludeSourceRevisionInInformationalVersion=false`), and `ReadVersion` would strip it anyway: "Semantic
version without build metadata, e.g. "1.2.3"". It is read once (`{ get; } = ...`), from the Core assembly, so
the CLI and the app (built with the same `Version`) report the same number.

Uses: `Console.Title` ("Earshot 0.1.35"), `earshot --version` (`config.SetApplicationVersion`), the
`User-Agent` of every HTTP request, the status file the app reads, and update comparison.

### `TryParseVersion`

```csharp
public static bool TryParseVersion(string? value, out Version version)
{
    version = new Version(0, 0);
    if (string.IsNullOrWhiteSpace(value))
    {
        return false;
    }

    var text = value.Trim().TrimStart('v', 'V');
    var end = text.IndexOfAny(['+', '-']);
    if (end >= 0)
    {
        text = text[..end];
    }

    if (!System.Version.TryParse(text, out var parsed))
    {
        return false;
    }

    version = parsed;
    return true;
}
```

| Input | Steps | Result |
|---|---|---|
| `"v1.2.3"` | trim `v` | `1.2.3` |
| `"1.2.3-beta.1"` | cut at `-` | `1.2.3` |
| `"1.2.3+abcdef"` | cut at `+` | `1.2.3` |
| `"garbage"` | `Version.TryParse` fails | `false` |
| `"1"` | `Version.TryParse` needs at least two parts | `false` |

`System.Version` compares part by part as numbers, so `0.1.10 > 0.1.9` (string comparison would say the
opposite). The prerelease suffix is **ignored**, which is simpler than full semantic versioning but makes
`1.2.3-beta.1` equal to `1.2.3`; see [Semantic versioning](../08-concepts/semantic-versioning.md) and
[Updates](core-updates.md#selectupdate--picking-the-release).

> ⚠️ **Watch out.** `new Version("1.2")` has `Build = -1`, and `-1 < 0`, so `1.2 < 1.2.0`. Earshot's tags always
> have three parts (`release.yml` refuses anything but `vMAJOR.MINOR.PATCH[-suffix]`), so this never shows up.

## Durations

File: [`Durations.cs`](../../../../src/Earshot.Core/Durations.cs)

```csharp
public static string Short(TimeSpan time)
{
    time = time.Duration();
    return time.TotalHours >= 1
        ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
        : string.Create(CultureInfo.InvariantCulture, $"{time.Minutes:00}:{time.Seconds:00}");
}
```

- `time.Duration()` is the absolute value: a negative length ("a clock that moved back") reads as its size.
- Under an hour: `mm:ss`. From an hour: `h:mm:ss`, where the hours are `(int)TotalHours`, not `Hours`, so 25 h
  1 min 1 s is `25:01:01` instead of wrapping to `1:01:01`. The commit `6424b78` says: "past a day the command
  line now keeps counting the hours instead of starting over".
- Fractions of a second are dropped (`1.999 s` → `00:01`), not rounded.
- `string.Create(CultureInfo.InvariantCulture, $"...")` formats an interpolated string with a given culture
  (no culture-specific digits or separators).

Callers: the dashboard and the console title (`● REC 12:34 - Earshot`), the tray tooltip and its "Don't record
this meeting" question, `earshot status`, `retry`, `record` and `search`, and the app's Home and Meetings pages.

## HashedDownload

File: [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs)

An `internal static` class with three methods: `ToFileAsync` (copy an HTTP response body to a file, 1 MB at a
time, computing SHA-256 as it goes, with an optional size limit checked *before* each write), `ToStreamAsync` (the
same into a file already open, which is how a model's download continues) and `CreateClient` (an `HttpClient` with no timeout and a `User-Agent: Earshot/<version>` header, for large downloads). It is
explained line by line, with its four callers and what each checks, in
[Updates → HashedDownload](core-updates.md#hasheddownload).

[`DownloadInterruptedException`](../../../../src/Earshot.Core/DownloadInterruptedException.cs) (public, an
`IOException`) is what it throws when the connection drops or nothing arrives for 60 seconds: the one download failure
for which trying again is enough, so the app can say exactly that.

## SafeFile

File: [`SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs)

> "File operations Earshot repeats everywhere: deleting what may already be gone or locked without failing,
> and writing a file through a temporary one so a reader never sees half of it."

```csharp
internal static class SafeFile
{
    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static bool TryDelete(string path) => Try(() => File.Delete(path));

    public static bool TryDeleteDirectory(string directory) => Try(() =>
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    public static bool Try(Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void WriteAllTextAtomic(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, Utf8NoBom);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 20 && File.Exists(temp) && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(10);
            }
        }
    }
}
```

| Member | What it does | Why |
|---|---|---|
| `Utf8NoBom` | UTF-8 **without** the byte-order mark (the `EF BB BF` prefix) | Every text file Earshot writes (config, transcripts, JSON) must be readable by tools that choke on a BOM: shells, YAML front-matter parsers, `jq`, some editors. |
| `TryDelete(path)` | `File.Delete`; `false` when the file system refused | A leftover `.new`, a locked `.old`: "try, and move on". `File.Delete` on a missing file does not throw, so "already gone" is `true`; a missing *folder* throws `DirectoryNotFoundException` (an `IOException`), so `false`. |
| `TryDeleteDirectory(dir)` | Recursive delete when it exists | Staging folders, sessions |
| `Try(action)` | Runs any file operation and turns `IOException`/`UnauthorizedAccessException` into `false` | Only file-system refusals are swallowed. A bug (`InvalidOperationException`, `NullReferenceException`...) still throws: "a bug is not hidden" (test `Try_reports_whether_the_file_system_allowed_the_operation`). |
| `WriteAllTextAtomic(path, text)` | Writes `path.tmp`, then `File.Move(tmp, path, overwrite: true)`, tried again for a moment when Windows refuses | A reader sees the old file or the new one, never half of it. |

### Inside the atomic write

`File.Move(source, dest, overwrite: true)` on Windows calls `MoveFileEx` with `MOVEFILE_REPLACE_EXISTING`. On
the same volume (and `.tmp` is always in the same folder), this is a rename in the file system's metadata: the
directory entry `config.json` switches from the old file's data to the new file's data in one step. There is no
moment when `config.json` exists with only part of the new content.

Windows refuses that rename while another program has the old file open (unless it was opened allowing deletion,
which `File.ReadAllText` does not do): "Access is denied" or "used by another process". Reading a small JSON file takes
an instant, so the move is tried again every 10 ms, at most 20 times (about 0.2 s). Before this, the save was simply lost, now and then, when the app
read the task list at the very moment the recorder wrote it. A file that stays in use is still an error the caller sees.

What it does **not** promise: durability after a power cut. The data of `.tmp` may still be in the operating
system's cache when the rename happens; a sudden power loss can, in rare cases, leave an empty or old file.
Full durability needs a flush (`FileStream.Flush(flushToDisk: true)`) before the rename. Earshot chose the
simpler form: the goal is "no torn reads by other processes" (the recorder polling `config.json`, the app
reading a cache). See [Atomic file writes](../08-concepts/atomic-file-writes.md).

Users of `WriteAllTextAtomic`: `ConfigStore.Save` (`config.json`), `JsonCacheFile.Save` (the caches),
`VoiceLibrary` (known voices), `MeetingDetails` (`.details.json`), `PauseState` (the pause file), the session
store (each recording's `session.json`), `StatusFile` (the status the app and the dashboard read), and task
detection: `TaskStore` (`tasks.json` and `<name>.tasks.json`, written by the recorder and the app, under a named
mutex) and `TaskDetector` (the `live.md` the MCP tool `live_transcript` reads); also `AgentConnector`, for the settings
of Claude and Codex ([Agent skill](agent-skill.md#connecting-claude-and-codex-earshot-connect)). See
[Task detection](core-task-detection.md).

## JsonCacheFile, ICacheData and CacheKey

File: [`JsonCacheFile.cs`](../../../../src/Earshot.Core/JsonCacheFile.cs) (three types)

Transcribing and diarizing are slow. Earshot works on a meeting *while* it is recorded and saves partial
results next to each track (`me.wav.chunks.json` for transcription, a diarization cache likewise), so that at
the end only the last part is left to compute, and a crash or restart does not redo the work. Two rules make
such a cache safe:

1. A result is reused **only if it was made with the same settings** (model, language, vocabulary...). Change
   the language and every cached chunk must be thrown away.
2. A cache is a **convenience**: if it cannot be read or written, the cost is time, never an error.

### `CacheKey`

```csharp
public static class CacheKey
{
    public static string For(params IEnumerable<string?> settings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", settings.Select(s => s ?? "")))))[..16];
}
```

Line by line, for `CacheKey.For("model", "pt", null)`:

1. `params IEnumerable<string?>`: a C# 13 `params` collection; callers write the settings as arguments.
2. `null` → `""` (so `null` and `""` give the same key: test
   `The_key_depends_on_every_setting_and_stays_the_same_across_versions`).
3. Join with `\u001f`, the ASCII **unit separator**, a control character that never appears in a setting. With a
   visible separator such as `,` or with no separator, `("ab", "c")` and `("a", "bc")` could produce the same text
   (`"abc"`); with `\u001f` they cannot (the test checks exactly this pair).
4. SHA-256 the UTF-8 bytes, hex-encode (uppercase), keep the first 16 characters (64 bits).

The test pins one value: `CacheKey.For("model", "pt", null) == "A58671AD14EE9862"`, with the comment "caches
written by earlier versions stay valid". If someone changed the separator or the hash, every user's existing
caches would be silently discarded; the test makes that a visible decision. See
[Cryptographic hash](../08-concepts/cryptographic-hash.md): here the hash is used as a **fingerprint**, not
for security, and 64 bits are plenty to tell a handful of settings combinations apart.

### `ICacheData` and `JsonCacheFile<TData>`

```csharp
internal interface ICacheData
{
    string Key { get; set; }
}

internal sealed class JsonCacheFile<TData>
    where TData : class, ICacheData, new()
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string? _path;
    private readonly string _name;
    private bool _dirty;

    private JsonCacheFile(string? path, string name, TData data)
    {
        _path = path;
        _name = name;
        Data = data;
    }

    public TData Data { get; }
    // ...
}
```

- `TData` is the cache's content (for `ChunkCache`, a class with `Key`, `Windows` and `Chunks`). The constraints
  say: a reference type (`class`), with a `Key` (`ICacheData`), that can be created empty (`new()`).
- `WriteIndented = false`: these files are for the program, not for people; compact is smaller and faster.
- `_name` is only for log messages ("transcription", "diarization").
- `_dirty` remembers whether something changed since the last save.

| Method | What it does |
|---|---|
| `Load(path, key, name)` | Reads and deserializes the file when it exists; uses it only if `data.Key == key`; otherwise starts empty with that key |
| `InMemory(key, name)` | A cache without a file (`_path = null`): used when results must not be saved |
| `Changed()` | Marks the data as changed |
| `Save()` | Writes (atomically) only when changed and when there is a path |

```csharp
public static JsonCacheFile<TData> Load(string path, string key, string name)
{
    TData? data = null;
    try
    {
        if (File.Exists(path))
        {
            data = JsonSerializer.Deserialize<TData>(File.ReadAllText(path), Json);
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        Log.Warning($"Ignoring the {name} cache '{Path.GetFileName(path)}': {ex.Message}");
    }

    return new JsonCacheFile<TData>(path, name, data is not null && data.Key == key ? data : new TData { Key = key });
}
```

An unreadable or corrupt file is logged and treated as empty. A file made with other settings (different
`Key`) is treated as empty too, and will be **overwritten** on the next save with the new key. Only the
file *name* goes to the log, not its path or content.

```csharp
public void Save()
{
    if (!_dirty || _path is null)
    {
        return;
    }

    try
    {
        SafeFile.WriteAllTextAtomic(_path, JsonSerializer.Serialize(Data, Json));
        _dirty = false;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Log.Warning($"Could not save the {_name} cache '{Path.GetFileName(_path)}': {ex.Message}");
    }
}
```

`_dirty` is cleared only after a successful write, so a failed save is retried at the next `Save()`. The class
is not thread-safe; each cache is used by the one task transcribing (or diarizing) its track.

## Log

File: [`Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs)

```csharp
public enum LogLevel { Debug, Info, Warning, Error }

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Message);
```

> "Minimal file logger. By design it only receives operational metadata: never write transcript text or audio
> content here."

That sentence is a privacy rule, not a technical one: logs are what users attach to bug reports. Messages
name sessions, files, runtimes and counts ("Session 20261205-140211-ms-teams: transcript written (42
paragraphs, 3 screenshot(s))."), never what was said. API keys are never logged either (see
[`ApiKeyVault`](core-platform.md#apikeyvault)).

### State and configuration

```csharp
private static readonly Lock Gate = new();
private static string? _directory;

public static event Action<LogEntry>? Written;

public static LogLevel MinimumLevel { get; set; } =
    Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;

public static string Directory => _directory ??= EarshotPaths.LogsDir;

public static void Configure(string directory) => _directory = directory;
```

- `Lock` is the .NET 9+ dedicated lock type; `lock (Gate)` on it compiles to its own fast enter/exit.
- `MinimumLevel` is read from the environment variable `EARSHOT_LOG_LEVEL` once, when the class is first used:
  `Debug`, `Info`, `Warning` or `Error`, any case; anything else (or unset) means `Info`. The README's
  troubleshooting table: "Set `EARSHOT_LOG_LEVEL=Debug` to log why a runtime was skipped." See
  [Environment variables](../08-concepts/environment-variables.md).
- `Directory` defaults to `EarshotPaths.LogsDir` (`%LOCALAPPDATA%\Earshot\logs`, or `EARSHOT_HOME\logs`) the
  first time it is read. `Configure` overrides it: both test projects call it from a `[ModuleInitializer]`
  ("Keeps test runs out of the real user's log folder"), which runs before any test.
- `Written` is an in-process event: `RunCommand` subscribes to show the last 8 entries in the live dashboard.

### Writing

```csharp
public static void Debug(string message) => Write(LogLevel.Debug, message);
public static void Info(string message) => Write(LogLevel.Info, message);
public static void Warning(string message) => Write(LogLevel.Warning, message);
public static void Error(string message, Exception? exception = null) =>
    Write(LogLevel.Error, exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");
public static void Exception(string message, Exception exception) =>
    Write(LogLevel.Debug, $"{message}{Environment.NewLine}{exception}", force: true);
public static void Write(LogLevel level, string message) => Write(level, message, force: false);
```

`Error` appends only the exception's **type and message** (one line, readable in the dashboard).
`Exception` writes the **full** exception with stack trace, at `Debug` level but `force: true`: it always reaches
the file whatever `MinimumLevel` is, and it is never raised through `Written` (a stack trace would flood the
dashboard). The CLI's global error handler calls both: `Log.Error("Unhandled error.", ex)` then
`Log.Exception("Unhandled error details:", ex)`.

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

    if (!force)
    {
        Written?.Invoke(entry);
    }
}
```

1. Filter by level (enum order: `Debug < Info < Warning < Error`).
2. One file per local day: `earshot-20261205.log`. A line looks like
   `2026-12-05 14:02:11.123 [INFO] Engine stopped.` (`[DEBUG]`, `[INFO]`, `[WARNING]`, `[ERROR]`).
3. `lock (Gate)`: threads of one process append one at a time, so lines never interleave inside the process.
   `File.AppendAllText` opens, appends and closes each time: simple, and the file is never held open (a user
   can open or delete it at any time).
4. Any I/O failure is swallowed: "Logging must never break recording."
5. Raise `Written` outside the lock, so a slow subscriber does not block other threads' logging.

> ⚠️ **Watch out.** The lock is per process. The recorder, the app and short CLI commands all append to the
> same daily file. `File.AppendAllText` opens the file without sharing write access, so if two processes append
> at the very same moment, one gets an `IOException` and its line is silently dropped. Rare, harmless for
> operation, but a log can miss a line. (In the findings.)

Some log lines are read back by code: `ModelLoadLog` writes "Loaded model 'ggml-...' on runtime Cuda (GPU)." and
parses it back (for the GPU status), and the dashboard recognizes `EngineEvents` messages to color them. The
tests in `LogMessageTests` keep writer and reader in sync.

### `Prune`

```csharp
public static void Prune(int keepDays = 14)
{
    try
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return;
        }

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "earshot-*.log"))
        {
            if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-keepDays))
            {
                File.Delete(file);
            }
        }
    }
    catch (IOException)
    {
    }
    catch (UnauthorizedAccessException)
    {
    }
}
```

Deletes `earshot-*.log` files not written for more than `keepDays` days. It is called in two places:

- at the start of **every** CLI run (`Log.Prune()` in `Program.cs`), with the default 14 days;
- by `RetentionService` (hourly in the recorder, and `earshot cleanup`), with `Retention.Days`, when retention
  is on.

> ⚠️ **Watch out.** Because the CLI prunes at 14 days on every start, logs never live longer than about 14 days,
> even with `Retention.Days = 30` (default) or `0` ("keep everything forever"). Only a *shorter* retention has
> an effect on logs. (In the findings.)

## What if...?

| Situation | What happens |
|---|---|
| A local build runs | `AppInfo.Version` is `0.1.0`; self-update is off anyway (not a single-file `earshot.exe`). |
| The logs folder is read-only or the disk is full | Log lines are dropped silently; recording continues. |
| `EARSHOT_LOG_LEVEL=verbose` | Not a `LogLevel` name: `Info` is used. |
| A cache file is corrupt | Logged as "Ignoring the transcription cache ...", treated as empty, overwritten at the next save. |
| The settings changed between two transcriptions of the same track | New `CacheKey`, so the old cache is ignored and replaced. |
| A crash happens during `WriteAllTextAtomic` | Either the old file is intact with a stray `.tmp` next to it, or the new file is in place. |
| Another program is reading the file at the moment of `WriteAllTextAtomic` | The move is tried again for about 0.2 s; if the file is still in use, the exception reaches the caller. |
| A meeting lasts 25 hours | `Durations.Short` shows `25:00:00`, not `1:00:00`. |

## Settings that affect this module

| Setting / variable | Effect |
|---|---|
| `EARSHOT_LOG_LEVEL` | Minimum level written to the log (`Debug`, `Info`, `Warning`, `Error`) |
| `EARSHOT_HOME` | Moves the logs folder (`EarshotPaths.LogsDir`) |
| `Retention.Days` | Passed to `Log.Prune` by the retention service |
| MSBuild `Version` (`-p:Version=`) | Becomes `AppInfo.Version` |

## Tests

| Test class (file) | Test | What it proves |
|---|---|---|
| `DurationsTests` ([DurationsTests.cs](../../../../tests/Earshot.Tests/DurationsTests.cs)) | `A_length_reads_in_minutes_and_hours` | 0 → `00:00`, 3599 → `59:59`, 3600 → `1:00:00`, 25 h → `25:01:01`, −65 s → `01:05` |
| | `Fractions_of_a_second_are_dropped` | 1999 ms → `00:01` |
| `SafeFileTests` ([SafeFileTests.cs](../../../../tests/Earshot.Tests/Platform/SafeFileTests.cs)) | `Deleting_a_file_that_is_there_or_already_gone_works` | existing → `true`; gone → `true`; missing folder → `false`, no exception |
| | `A_file_in_use_is_left_alone_without_an_error` | a file opened with `FileShare.None` is neither deleted nor its folder |
| | `Deleting_a_folder_removes_everything_in_it` | recursive delete; deleting again → `true` |
| | `Try_reports_whether_the_file_system_allowed_the_operation` | `IOException`/`UnauthorizedAccessException` → `false`; other exceptions are rethrown |
| | `An_atomic_write_replaces_the_file_in_utf8_without_a_bom_and_leaves_no_temporary_file` | no BOM, `Ação` round-trips, no `.tmp` left |
| | `Writes_a_file_that_somebody_is_reading_at_that_moment` | a reader that lets go a moment later does not lose the save |
| | `A_file_that_stays_in_use_is_said` | a file that stays open → the exception is thrown |
| `LogMessageTests` ([LogMessageTests.cs](../../../../tests/Earshot.Tests/Diagnostics/LogMessageTests.cs)) | `A_model_load_is_read_back_from_its_log_line` | `ModelLoadLog.Message` and `Parse` agree |
| | `The_dashboard_recognizes_the_engine_messages_it_colors` | `EngineEvents` messages are recognized by their own predicates |
| `ChunkCacheTests` ([ChunkCacheTests.cs](../../../../tests/Earshot.Tests/Transcription/ChunkCacheTests.cs)) | `The_key_depends_on_every_setting_and_stays_the_same_across_versions` | the pinned key value, `null == ""`, separator safety; other tests in the class cover `JsonCacheFile` through `ChunkCache` |
| `UpdateServiceTests` | `Parses_versions` | `AppInfo.TryParseVersion` on `v`-prefixed, prerelease and build-metadata tags |
| `HashedDownloadTests` | (see [Updates](core-updates.md#tests)) | the download loop |

> ⚠️ **Watch out.** `LogMessageTests` builds its sample line with `[INF]`, while `Log` writes `[INFO]`. The
> parsers only look at the message part, so the test still proves what it means to; it just does not show the
> real format.

## Self-check

1. Why does `CacheKey` join the settings with `\u001f` instead of simply concatenating them?
   <details><summary>Answer</summary>Concatenation is ambiguous: <code>("ab", "c")</code> and
   <code>("a", "bc")</code> both give <code>"abc"</code> and so the same hash. A separator that never appears in
   a setting keeps different setting lists apart.</details>
2. What does `SafeFile.Try` swallow, and what does it deliberately let through?
   <details><summary>Answer</summary>It turns <code>IOException</code> and
   <code>UnauthorizedAccessException</code> (the file system refused: in use, protected, gone) into
   <code>false</code>. Any other exception is a bug and is rethrown.</details>
3. A user sets `EARSHOT_LOG_LEVEL=Warning`. Does `Log.Exception(...)` still write to the file? Does it appear in
   the dashboard?
   <details><summary>Answer</summary>It is written to the file (<code>force: true</code> bypasses the level
   filter) but not raised through <code>Written</code>, so the dashboard does not show it.</details>
4. Why does `AppInfo.ReadVersion` cut the informational version at `+`?
   <details><summary>Answer</summary>The part after <code>+</code> is build metadata (such as a git commit) that
   the SDK can append; it is not part of the version to show or compare.</details>
5. `Durations.Short(TimeSpan.FromHours(26))` returns what, and why not `2:00:00`?
   <details><summary>Answer</summary><code>26:00:00</code>, because it uses <code>(int)TotalHours</code>, not
   <code>Hours</code> (which is the hours part within a day, 2).</details>
6. What is the difference between "atomic" and "durable" for `WriteAllTextAtomic`?
   <details><summary>Answer</summary>Atomic: other readers see the whole old file or the whole new file, never a
   mix (the rename is one step). Durable: the new content survives a power cut. The method gives the first; the
   second would need a flush to disk before the rename.</details>
