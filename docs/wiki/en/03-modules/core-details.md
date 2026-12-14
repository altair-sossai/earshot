# Meeting details (`Earshot.Core.Details`)

[← Output](core-output.md) · [Modules](README.md) · [Home](../README.md) · Next: [Platform →](core-platform.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Details/`](../../../../src/Earshot.Core/Details/)

```
src/Earshot.Core/Details/
├── DetailsGenerator.cs   ← entry point: describes a batch of meetings with the local model or an AI provider, saves "<name>.details.json"
├── DetailsPrompt.cs      ← what the model is told (system + user prompts, JSON schema) and how its answer is read and cleaned
├── LlamaServer.cs        ← starts llama-server.exe on 127.0.0.1 with a one-time key, asks it for tokens counts and JSON answers, kills it
├── LocalModelTurn.cs     ← one local language model at a time on this computer ("details.lock"): meeting details and task detection's final reading wait for each other
├── DetailsCatalog.cs     ← the three local language models (GGUF) and the llama.cpp build, pinned by URL, size and SHA-256
├── DetailsSetup.cs       ← downloads the model and llama.cpp, checks their SHA-256, keeps only the server's files
├── ApiCatalog.cs         ← the AI providers (Anthropic, OpenAI, Google), their best-known models and prices per million tokens
├── ApiDetails.cs         ← describes a meeting through a provider's SDK behind IChatClient (and asks any JSON question: task detection); host allow-list; key redaction
└── ApiConnection.cs      ← tests only: which vault to read the key from and which fake server to send requests to
```

Pieces outside the folder that take part in the same feature:

| Piece | Role |
|---|---|
| [`Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs) | `MeetingDetails` (the record), `DetailsSource`, `MeetingDetailsFile` (reads/writes `.details.json`, reads an agent's front matter, merges both). Owned by [Output](core-output.md); the parts used by generation are explained [below](#meetingdetails-and-meetingdetailsfile-the-generation-side). |
| [`Platform/ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) | Keeps the providers' API keys in the Windows Credential Manager. Owned by [Platform](core-platform.md); how Details uses it is [below](#apikeyvault-as-used-by-details). |
| [`Platform/ChildProcessJob.cs`](../../../../src/Earshot.Core/Platform/ChildProcessJob.cs) | Windows job object that kills `llama-server.exe` if Earshot dies ([Job objects](../08-concepts/job-objects.md)). |
| [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) `DetailsOptions` | The `Details.*` settings. Validated in [`ConfigValidator.ValidateDetails`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs). |
| [`Pipeline/RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | The recorder: after each transcript, if `Details.Generate` is on, calls `DetailsGenerator.DescribeAllAsync` for that one meeting ([Pipeline](core-pipeline.md)). |
| [`Transcription/ModelRequirements.cs`](../../../../src/Earshot.Core/Transcription/ModelRequirements.cs) | Lists `RequiredModel.Details` as missing when `Generate` is on, the provider is local and the model is not downloaded (the app's banner offers the download). |
| [`Earshot.Cli/Commands/DetailsCommands.cs`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | `earshot details models | download | run | key` ([CLI commands](cli-program-and-commands.md)). |
| [`Earshot.App/Services/DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs) | The app's runner for a batch (one at a time, with progress and cancel). |
| [`Earshot.App/ViewModels/AiViewModel.cs`](../../../../src/Earshot.App/ViewModels/AiViewModel.cs), [`AiSections.cs`](../../../../src/Earshot.App/ViewModels/AiSections.cs) | The *AI summaries* page: provider, key, model, local models, "describe all" ([App pages](app-pages.md)). |
| [`TaskDetection/TaskModel.cs`](../../../../src/Earshot.Core/TaskDetection/TaskModel.cs) | Task detection's model: with a provider, an `ApiDetails` made for the task-detection model (`Create(options, providerId, model)`) asked through `AskJsonAsync`; locally, a `LlamaServer` of the details' model, whose final reading takes the same `LocalModelTurn` as the details. See [Task detection](core-task-detection.md). |
| [`Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | Roots the providers' SDKs whole when trimming and leaves them out of ReadyToRun ([.NET publishing](../02-fundamentals/06-dotnet-publishing.md)). |
| Tests | [`tests/Earshot.Tests/Details/`](../../../../tests/Earshot.Tests/Details/) (`DetailsTests.cs`, `ApiDetailsTests.cs`, `ApiSettingsTests.cs`, `LlamaServerTests.cs`, `LocalModelTests.cs`) and [`tests/Earshot.App.Tests/DetailsTests.cs`](../../../../tests/Earshot.App.Tests/DetailsTests.cs). See [Tests](#tests). |

---

## What it is for

> 📖 **From scratch:** [Large language models](../08-concepts/large-language-models.md),
> [HTTP and loopback servers](../08-concepts/http-and-loopback-servers.md),
> [Credential Manager](../08-concepts/credential-manager.md), [Job objects](../08-concepts/job-objects.md),
> [Cryptographic hash](../08-concepts/cryptographic-hash.md) and the fundamentals page
> [Language models, local and API](../02-fundamentals/05-language-models-local-and-api.md).

A transcript answers "what was said", but a list of fifty transcripts named `0902-ms-teams.md` does not help
you find "the meeting where we decided to store the data offline". This module writes, for each meeting, four
small **details**:

| Field | Example (from the tests) | Limit |
|---|---|---|
| `subject` | `Progress Tracker offline` | 120 characters (`MeetingDetails.MaxSubject`) |
| `tags` | `["Progress Tracker", "IndexedDB"]` | 8 tags of 40 characters |
| `people` | `["Eduardo"]` | 12 names of 40 characters |
| `summary` | `Decidiram guardar os dados no navegador.` | 600 characters |

They are saved in `<name>.details.json` next to the transcript. The app's Meetings page shows them (subject as
title, tags you can click, people, summary), and the search, `earshot search` and the MCP server look into
them ([Output](core-output.md)).

There are **three possible authors** of details, and the module handles two of them:

1. **An AI agent** that ran the `analyze-meeting` skill writes them as YAML front matter at the top of
   `<name>.summary.md` ([Agent skill](agent-skill.md)). Not written by this module; it only *reads* them, and
   they **win** over the others (`Details.FromSummary`).
2. **A local language model** (default `Details.Provider = "local"`): a 3–6 GB GGUF model run by llama.cpp on
   this computer. Nothing leaves the computer.
3. **An AI provider's API** (`Details.Provider = "anthropic" | "openai" | "google"`): the compact transcript
   text and the vocabulary are sent over HTTPS to the provider with the user's API key; the provider charges
   the account.

The hard parts, which most of this page explains, are:

- **Telling a small model exactly what to do**, and **not trusting its answer**: it must answer only JSON of a
  fixed shape, and Earshot still re-checks the JSON, drops people whose names were never said, drops generic
  tags, and caps every length.
- **Fitting long meetings** into the local model's context window (24,576 tokens): count tokens with the
  model's own tokenizer, split at line breaks, describe each part, then join the parts.
- **Running a local HTTP server safely**: listen only on `127.0.0.1`, require a random key made for this run,
  forbid internet access, kill it with Earshot, and stop it as soon as the batch is done to give back memory and
  the graphics card.
- **Protecting the API key**: kept only in the Windows Credential Manager, sent only to three hard-coded HTTPS
  hosts (an allow-list that environment variables cannot change), and scrubbed from every error message.

```mermaid
flowchart TD
    A["Caller: recorder after a transcript,<br/>'earshot details run', app"] --> B["DetailsGenerator.DescribeAllAsync"]
    B -->|"Details.UsesApi"| C["ApiDetails.Create<br/>(key from ApiKeyVault)"]
    B -->|"local"| D["LocalModelTurn.TakeAsync<br/>(details.lock)"]
    D --> E["DetailsGenerator.StartAsync<br/>→ LlamaServer.StartAsync"]
    C --> F["DescribeEachAsync<br/>(one meeting at a time)"]
    E --> F
    F --> G["DetailsPrompt.PrepareAsync<br/>(compact text, system prompt)"]
    G --> H{"API or local?"}
    H -->|API| I["ApiDetails.AskAsync<br/>IChatClient → Guard → HTTPS"]
    H -->|local| J["count tokens → fits?<br/>else split, describe parts, combine"]
    J --> K["LlamaServer.CompleteJsonAsync<br/>POST /v1/chat/completions"]
    I --> L["DetailsPrompt.Parse<br/>(people said, tags, caps)"]
    K --> L
    L --> M["MeetingDetailsFile.Write<br/>&lt;name&gt;.details.json"]
    F -->|"end of batch"| N["Dispose: kill llama-server,<br/>release lock"]
```

And the same thing in time, for one local meeting:

```mermaid
sequenceDiagram
    participant R as RecordingEngine
    participant G as DetailsGenerator
    participant S as LlamaServer
    participant L as llama-server.exe
    R->>G: DescribeAllAsync(options, [path])
    G->>G: LocalModelTurn.TakeAsync (details.lock)
    G->>S: StartAsync(server, model, useGpu, 24576)
    S->>L: start process (127.0.0.1, free port, LLAMA_API_KEY, --offline)
    loop every 250 ms, up to 3 min
        S->>L: GET /health
    end
    G->>S: CountTokensAsync(system + user without transcript)
    S->>L: POST /tokenize
    G->>S: CountTokensAsync(compact transcript)
    G->>S: CompleteJsonAsync(system, user, schema, 700)
    S->>L: POST /v1/chat/completions (json_schema, temperature 0.2)
    L-->>S: {"choices":[{"message":{"content":"{...}"}}]}
    G->>G: DetailsPrompt.Parse → MeetingDetailsFile.Write
    G->>S: DisposeAsync → Kill(entireProcessTree)
    G->>G: release details.lock (DeleteOnClose)
```

---

## DescribedMeeting

```csharp
public sealed record DescribedMeeting(string TranscriptPath, MeetingDetails? Details, string? Error, TimeSpan Elapsed);
```

The result of one meeting in a batch. Exactly one of `Details` / `Error` is set. `Elapsed` is measured with a
`Stopwatch` per meeting. It is handed to the caller's `onEach` callback as soon as the meeting is done, which is
how `earshot details run` prints `3/12 2026-12-04/0902-ms-teams.md (41s)` and how the app updates
"3 of 18 meetings…".

---

## DetailsGenerator

[`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) is the module's entry point.
It has two faces:

- **Static methods** that everybody calls: `Problem` (can details be written now?) and `DescribeAllAsync`
  (describe a batch with whatever provider is configured).
- **An instance** that owns one running `LlamaServer` and describes meetings with it (`StartAsync`,
  `DescribeAsync`, `DisposeAsync`). Only the local path creates one.

### Constants

```csharp
public const int ContextSize = 24_576;      // tokens the model reads at once; a one-hour meeting is about 12,000
private const int LocalAnswerTokens = 700;  // room for the local model's answer (details ≈ 300 tokens, no reasoning)
private const int PromptSafetyTokens = 256; // slack, because counting the prompt is not exact
private const int MaxParts = 40;            // past this many parts, give up making each part fit
```

`24_576` is 24 × 1024. The numbers "one-hour meeting ≈ 12,000 tokens" and "details ≈ 300 tokens" are the
code's own comments. Why the prompt count is "not exact": Earshot counts the text of the system and user
messages, but the server wraps them in the model's **chat template** (role markers and special tokens) before
the model sees them; those extra tokens are what the 256-token slack is for. (See
[Inside: chat templates](../02-fundamentals/05-language-models-local-and-api.md#inside-chat-templates).)

### Fields and construction

```csharp
private readonly EarshotOptions _options;
private readonly LanguageModel _model;
private readonly LlamaServer _server;

public string ModelName => _model.Name;
public string? Device => _server.Device;
```

The constructor is private: the only way to get an instance is `StartAsync`, which starts the server first.
`ModelName` and `Device` are public but nothing in the solution reads them today (see the findings).

### `StartAsync` — start the local model

```csharp
public static async Task<DetailsGenerator> StartAsync(EarshotOptions options, CancellationToken cancellationToken, int contextSize = ContextSize)
{
    var model = DetailsCatalog.Find(options.Details.Model) ?? throw new InvalidOperationException($"Unknown language model '{options.Details.Model}'.");
    var server = await LlamaServer.StartAsync(
        DetailsCatalog.ServerPath(options.Model),
        DetailsCatalog.ModelPath(options.Model, model),
        options.Details.UseGpu,
        contextSize,
        cancellationToken);
    return new DetailsGenerator(options, model, server);
}
```

1. Look up the configured model (`qwen3.5-4b` by default) in the catalog. The validator already rejects unknown
   names, so the throw is a safety net.
2. Both paths come from the **models folder** (`Model.Directory`, default `%LOCALAPPDATA%\Earshot\models`), the
   same folder as the Whisper models: llama.cpp lives in `models\llama.cpp-b13004\llama-server.exe`, the GGUF
   file directly in `models\`.
3. `contextSize` is a parameter only so a test can force a tiny context (4,096) and exercise the "read in parts"
   path with a real model (`LocalModelTests.Reads_a_meeting_too_long_for_the_context_in_parts`).

### `Problem` — can we write details now?

```csharp
public static string? Problem(EarshotOptions options, ApiKeyVault? vault = null)
{
    if (options.Details.UsesApi)
    {
        return ApiDetails.Problem(options, vault);
    }

    return DetailsCatalog.Missing(options) is { Count: > 0 } missing
        ? $"{string.Join(" and ", missing.Select(m => m.Name))} is not downloaded (download it on the AI summaries page or with 'earshot details download')"
        : null;
}
```

Returns `null` when ready, or a sentence that fits after "Meeting details are on, but …" (that is exactly how
the recorder logs it). With a provider, the problem is "no API key"; locally, it is "llama.cpp b13004 and
qwen3.5-4b is not downloaded". The app's `DetailsService.Ready` and `AiViewModel.Ready` are just
`Problem(...) is null`. Commit `3051cf6` changed these messages to point to the app's **AI summaries** page,
where the settings now live (they used to be on the Models page).

### `DescribeAllAsync` — describe a batch

```csharp
public static Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
    EarshotOptions options, IReadOnlyList<string> transcripts, Action<DescribedMeeting>? onEach, CancellationToken cancellationToken) =>
    DescribeAllAsync(options, transcripts, onEach, ApiConnection.Default, cancellationToken);

internal static async Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
    EarshotOptions options, IReadOnlyList<string> transcripts, Action<DescribedMeeting>? onEach,
    ApiConnection connection, CancellationToken cancellationToken)
{
    var results = new List<DescribedMeeting>();
    if (transcripts.Count == 0)
    {
        return results;
    }

    if (options.Details.UsesApi)
    {
        using var api = ApiDetails.Create(options, connection);
        Log.Info($"Writing the details of {transcripts.Count} meeting(s) with {api.ProviderId} ({api.Model}).");
        return await DescribeEachAsync(transcripts, api.DescribeAsync, results, onEach, cancellationToken);
    }

    // One language model at a time on this computer (the recorder and the app may both want one).
    await using var turn = await LocalModelTurn.TakeAsync(cancellationToken);
    await using var generator = await StartAsync(options, cancellationToken);
    return await DescribeEachAsync(transcripts, generator.DescribeAsync, results, onEach, cancellationToken);
}
```

Line by line:

- The public overload passes `ApiConnection.Default` (the real vault, the real hosts). Tests call the internal
  overload with a test vault and a fake server ([ApiConnection](#apiconnection)).
- An empty list returns immediately: **no server is started** for nothing.
- **API path:** one `ApiDetails` (one `HttpClient`, one SDK client) for the whole batch, disposed at the end
  by `using`. `ApiDetails.Create` throws `InvalidOperationException` if there is no key.
- **Local path:** two `await using` resources, released in reverse order at the end:
  1. `LocalModelTurn.TakeAsync` — a lock file so that **only one Earshot process runs a language model at a time** (the
     recorder and the app are separate processes and both may want one; two copies of a 3–6 GB model would
     not fit most graphics cards). Task detection's final reading takes the same turn ([below](#localmodelturn--one-model-per-computer)).
  2. `StartAsync` — the llama-server process, **started once for the batch**, not once per meeting (loading the
     model takes seconds), and killed when the batch ends.
- Both paths share `DescribeEachAsync`; they differ only in the `describe` function passed in
  (`api.DescribeAsync` or `generator.DescribeAsync`). This is the strategy pattern with a delegate.
- **There is no fallback** from a provider to the local model. The XML comment says it, the commit that added
  providers (`2d3a5f9`) repeats it ("there is no fallback to the local model"), and the test
  `The_key_is_never_logged_or_saved_with_the_details` asserts it: a meeting the API could not describe gets
  no details. The code does not give the reason; a reasonable reading is that the user chose one engine on
  purpose, and the local one may not even be downloaded (it needs gigabytes and, ideally, a graphics card).

### `DescribeEachAsync` — one meeting at a time, failures isolated

```csharp
foreach (var path in transcripts)
{
    var watch = Stopwatch.StartNew();
    DescribedMeeting result;
    try
    {
        var details = await describe(path, cancellationToken);
        MeetingDetailsFile.Write(path, details);
        result = new DescribedMeeting(path, details, null, watch.Elapsed);
        Log.Info($"Details of {Path.GetFileName(path)} written in {watch.Elapsed.TotalSeconds:0.0}s: {MeetingDetailsFile.Describe(details)}");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or HttpRequestException or TimeoutException)
    {
        result = new DescribedMeeting(path, null, ex.Message, watch.Elapsed);
        Log.Warning($"Could not write the details of {Path.GetFileName(path)}: {ex.Message}");
    }

    results.Add(result);
    onEach?.Invoke(result);
}
```

- **Sequential**, not parallel: llama-server is started with `--parallel 1`, and for providers it keeps cost and
  rate limits predictable.
- The **exception filter** lists the failures that belong to *one meeting* (file unreadable, not a transcript,
  bad JSON, provider refused, network error, timeout). Those become a `DescribedMeeting` with `Error`, and the
  batch **goes on** with the next meeting. Anything else (notably `OperationCanceledException` when the user
  cancels) is not caught and ends the whole batch.
- The log line says the subject and tags (`MeetingDetailsFile.Describe`), **never the transcript**. Earshot's
  logs never contain what was said.
- Writing uses `MeetingDetailsFile.Write`, which goes through a temporary file
  ([Atomic file writes](../08-concepts/atomic-file-writes.md)), so the app reading the list never sees half a
  JSON file.

### `DescribeAsync` — one meeting with the local model

```csharp
public async Task<MeetingDetails> DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
{
    var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);
    var overhead = await _server.CountTokensAsync(system + DetailsPrompt.User(meeting, _options, ""), cancellationToken);
    var budget = _server.ContextSize - LocalAnswerTokens - overhead - PromptSafetyTokens;
    var tokens = await _server.CountTokensAsync(compact, cancellationToken);
    if (tokens <= budget)
    {
        return await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), compact, cancellationToken);
    }

    // Too long for one read: describe each part, then join the parts' details.
    var parts = await SplitToFitAsync(compact, tokens, budget, cancellationToken);
    Log.Info($"{Path.GetFileName(transcriptPath)} has {tokens} tokens: reading it in {parts.Count} parts.");
    var described = new List<MeetingDetails>();
    for (var i = 0; i < parts.Count; i++)
    {
        described.Add(await AskAsync(system, DetailsPrompt.User(meeting, _options, parts[i], i, parts.Count), parts[i], cancellationToken));
    }

    return await AskAsync(system, DetailsPrompt.Combine(meeting, _options, described), compact, cancellationToken);
}
```

1. `PrepareAsync` reads and compacts the transcript and builds the system prompt in the meeting's language
   (shared with the API path since commit `f82b85b`, "a transcript is prepared for its details in one place").
2. **Overhead:** the tokens of everything *except* the transcript — the system prompt plus the user prompt with
   an empty transcript (meeting context, label explanation, vocabulary). It is counted with the **model's own
   tokenizer** through llama-server's `/tokenize`, because token counts differ between models.
3. **Budget** = context − answer − overhead − slack. *Illustrative:* 24,576 − 700 − 900 − 256 ≈ 22,700
   tokens for the transcript.
4. **Fits:** one request. Notice the third argument of `AskAsync`, the text used to check which people were
   really said (here, the whole compact transcript).
5. **Does not fit:** split it into parts that each fit (`SplitToFitAsync`), describe each part with a heading
   "Transcript, part 2 of 3 (describe only this part):", then one last request (`Combine`) that receives only
   the parts' details (subject, tags, people, summary of each part) and writes the details of the whole
   meeting. This is a small **map-reduce**: map = describe each part, reduce = combine the summaries.
6. For each part, the people check uses **that part's** text; for the final combine, the **whole**
   transcript. So a name the model invents while combining is still dropped.

### `SplitToFitAsync` — as few parts as fit

```csharp
var count = (int)Math.Ceiling(tokens / (double)budget);
while (true)
{
    var parts = DetailsPrompt.Split(compact, count);
    var largest = 0;
    foreach (var part in parts)
    {
        largest = Math.Max(largest, await _server.CountTokensAsync(part, cancellationToken));
    }

    if (largest <= budget || count > MaxParts)
    {
        return parts;
    }

    count++;
}
```

- Start with the theoretical minimum: *illustrative*, 50,000 tokens / 22,700 → 3 parts.
- `DetailsPrompt.Split` cuts by **characters** and never inside a line, so parts are uneven and a part can still
  be over budget in **tokens** (some text is denser in tokens than other text, for example numbers or names).
  So it counts each part for real and, if the largest does not fit, tries one more part.
- `count > MaxParts` stops the loop: past about 40 parts it returns what it has, even if the largest still does
  not fit (llama-server will then refuse that part and the meeting fails with a clear error, instead of looping
  forever).

### `LocalModelTurn` — one model per computer

Its own public static class ([`LocalModelTurn.cs`](../../../../src/Earshot.Core/Details/LocalModelTurn.cs)), because
two features take it: `DescribeAllAsync` above, and task detection's final reading with the local model.

```csharp
public static async Task<IAsyncDisposable> TakeAsync(CancellationToken cancellationToken)
{
    var path = Path.Combine(EarshotPaths.LocalDir, "details.lock");
    Directory.CreateDirectory(EarshotPaths.LocalDir);
    while (true)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // in use (or being deleted) by another process
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
```

- It returns an `IAsyncDisposable` (the `FileStream`), not the stream: the caller can only give the turn back
  (`await using`).
- A **file opened with `FileShare.None`** is an inter-process lock: while one process has it open, any other
  `open` fails with a sharing violation (`IOException`).
- Why a file and not a named mutex (which Earshot uses elsewhere, see
  [Named kernel objects](../08-concepts/named-kernel-objects.md))? A mutex is owned by a *thread*, and an
  `async` method can resume on a different thread after an `await`, so releasing it from the right thread is
  awkward. A file handle belongs to the *process*, works fine across `await`, and — as the comment says —
  **Windows closes it if the process dies**, so a crash never leaves the lock taken.
- `DeleteOnClose` removes the file when released. While it is being deleted, another process trying to open it
  gets `UnauthorizedAccessException` (a "delete pending" file), hence that type in the filter too.
- It waits by polling every 2 seconds, cancellable with the token.
- The path is under `EarshotPaths.LocalDir`, which follows `EARSHOT_HOME`
  ([Environment variables](../08-concepts/environment-variables.md)): a portable or test copy has its own lock.
- The API path does **not** take this lock: nothing heavy runs on the computer.
- **Task detection** ([`TaskDetector.OnTranscribedAsync`](core-task-detection.md)) takes it when
  `TaskModels.IsLocal(options)`, for the final reading only: the recorder writes the meeting's details at that same
  moment (the two run side by side, and a `FileShare.None` handle also shuts out a second open in the same process).
  It gives the turn back in `finally`, once its llama-server is stopped. The live checks during the meeting never
  take it: holding it for a whole meeting would make the previous meeting's details wait, and the transcription
  queue behind them. `TaskDetector`'s optional constructor parameter `localTurn` lets tests pass a fake turn.

### `AskAsync` — one request, one parse

```csharp
private async Task<MeetingDetails> AskAsync(string system, string user, string transcript, CancellationToken cancellationToken)
{
    var answer = await _server.CompleteJsonAsync(system, user, DetailsPrompt.Schema(), LocalAnswerTokens, cancellationToken);
    return DetailsPrompt.Parse(answer, _options, _model.Name, transcript);
}
```

`DetailsPrompt.Schema()` with its default `limits: true` also caps the lists' length (`maxItems`), which
llama.cpp enforces. The model name (`qwen3.5-4b`) is stored in the details as `Model`; the source defaults to
`DetailsSource.Local`.

### `DisposeAsync`

`public ValueTask DisposeAsync() => _server.DisposeAsync();` — stops the server. Because `DescribeAllAsync`
uses `await using`, this happens even when the batch throws or is cancelled.

---

## PreparedTranscript

```csharp
public sealed record PreparedTranscript(MeetingEntry Meeting, string Compact, string System);
```

What `DetailsPrompt.PrepareAsync` returns, deconstructed by both paths with
`var (meeting, compact, system) = ...`:

- `Meeting` — the `MeetingEntry` read from the transcript header by `TranscriptLibrary.Describe`: app, start,
  duration, language, window title ([Output](core-output.md)).
- `Compact` — the transcript in few tokens (see [`Compact`](#compact--the-transcript-in-few-tokens)).
- `System` — the system prompt in the meeting's language.

---

## DetailsPrompt

[`DetailsPrompt.cs`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs) is a `static partial class` (partial
because of the `[GeneratedRegex]` source-generated regular expressions). It holds **everything about the
conversation with the model**: what to ask, in what shape the answer must be, and how to read and clean it.
Both the local path and the API path use it, so both get the same instructions and the same safety checks.

### `Schema` — the shape of the answer

```csharp
public static JsonObject Schema(bool limits = true) => new()
{
    ["type"] = "object",
    ["properties"] = new JsonObject
    {
        ["subject"] = new JsonObject { ["type"] = "string" },
        ["tags"] = List(limits ? 6 : null),
        ["people"] = List(limits ? MeetingDetails.MaxPeople : null),
        ["summary"] = new JsonObject { ["type"] = "string" },
    },
    ["required"] = new JsonArray("subject", "tags", "people", "summary"),
    ["additionalProperties"] = false,
};
```

This is a [JSON Schema](https://json-schema.org/). Rendered, it reads:

```json
{
  "type": "object",
  "properties": {
    "subject": { "type": "string" },
    "tags":    { "type": "array", "items": { "type": "string" }, "maxItems": 6 },
    "people":  { "type": "array", "items": { "type": "string" }, "maxItems": 12 },
    "summary": { "type": "string" }
  },
  "required": ["subject", "tags", "people", "summary"],
  "additionalProperties": false
}
```

- llama.cpp turns a JSON schema into a **grammar** and, at each step, only lets the model pick tokens that keep
  the output valid against it. So the local model *can only* write JSON like this
  ([Structured output](../02-fundamentals/05-language-models-local-and-api.md#structured-output-json-mode-and-json-schema)).
- `limits: false` is for the **providers**: the XML comment says their APIs "accept only part of JSON Schema",
  so they get the plain shape without `maxItems`. The lists are capped anyway when read
  (`MeetingDetails.Clean`).
- Note the small mismatch: the prompt and the schema ask for at most 6 tags, while `MeetingDetails.MaxTags`
  is 8 (that cap also applies to agents' front matter).

### `System` — the instructions

The system prompt is an interpolated raw string literal (`$"""…"""`). Its rules, one by one, and why each one
is there:

| Rule in the prompt | Why |
|---|---|
| "You read meeting transcripts made by speech recognition and write short details that help someone find the meeting later" | States the goal: findability, not minutes. |
| "Answer with JSON only" + the four fields | Even with a schema, saying it helps the model put the right content in each field. |
| subject: "short specific title of at most 8 words. Name the project, client, system or feature… never just "Meeting", "Reunião", "Call" or "Daily"" | Generic subjects are useless in a list. Portuguese words appear because the owner's meetings are in Portuguese. |
| tags: "3 to 6… projects, clients, systems… (not people)… No generic tags such as "meeting", "reunião"…" | Tags are for search; people have their own field. |
| people: "Only names actually said in the transcript (the list of names and terms is only for spelling: it does not say who took part). Never generic labels such as "Me", "Eu", "Others", "Speaker 1" or "Pessoa 2"" | Small models tend to copy every name in the vocabulary into "people" (the code comment in `Parse` says so). The code enforces this too. |
| summary: "one or two sentences, at most 60 words, with why… and what came out of it" | Short enough to show in a list. |
| "Write "subject", "tags" and "summary" in {LanguageName(language)}" | The details follow the meeting's language, not English. |
| "Speech recognition gets names and technical terms wrong: fix them with the list of names and terms when one clearly matches. Never invent facts, names or decisions." | Whisper may write, say, "Brasquem" for "Braskem" (*illustrative*); the vocabulary lets the model fix it. |
| "Speaker labels are anonymous and sometimes mix two people: … only say who did or said something when the transcript makes it clear" | Diarization labels (`Speaker 1`) can be wrong ([Speaker diarization](../02-fundamentals/04-speaker-diarization.md)); the README admits small models sometimes credit the wrong person. |
| "When the transcript has almost no content… say so in the summary and leave "tags" and "people" empty" | Pairs with `PrepareAsync`'s `(no speech was detected)`. |

`LanguageName(code)` turns `"pt"` into `"Portuguese"` with `CultureInfo.GetCultureInfo(code).EnglishName`, and
falls back to `"the language of the transcript"` for `null`, `"auto"`, unknown or invalid codes (a
`CultureNotFoundException`, or a culture whose English name starts with "Unknown").

### `PrepareAsync` — read the transcript once for both paths

```csharp
var meeting = TranscriptLibrary.Describe(transcriptPath)
    ?? throw new InvalidDataException($"{Path.GetFileName(transcriptPath)} is not an Earshot transcript.");
var compact = Compact(await File.ReadAllTextAsync(transcriptPath, cancellationToken));
if (compact.Trim().Length == 0)
{
    compact = "(no speech was detected)";
}

return new PreparedTranscript(meeting, compact, System(meeting.Language ?? options.Transcription.Language));
```

- A file that is not Earshot's transcript throws `InvalidDataException` → the batch records an error for it
  and goes on.
- An empty meeting still gets a request with an explicit `(no speech was detected)`, so the model follows the
  "almost no content" rule instead of inventing.
- **Language:** the meeting's language (from its header) wins over the configured one
  (`A_transcript_is_prepared_once_for_the_local_model_and_the_providers` checks that a `pt` meeting gets the
  Portuguese instructions even with `Transcription.Language = "en"`).

### `User` — the meeting's context and its transcript

```csharp
public static string User(MeetingEntry meeting, EarshotOptions options, string transcript, int part = 0, int parts = 1) =>
    User(meeting, options, parts > 1 ? $"Transcript, part {part + 1} of {parts} (describe only this part):" : "Transcript:", transcript);
```

The private overload builds:

```
Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.
Title shown by the app: "Daily".
"Me" is the person who recorded the meeting; "Others" and "Speaker N" are the other participants.
How to spell names and terms that may come up (only for spelling; not who took part): SEFIN, Braskem.

Transcript:
[00:02] Speaker 1: Bom dia. Vamos falar da SEFIN.
...
```

- Duration is rounded to minutes, at least 1 (`Math.Max(1, …)`).
- The title line only appears when the app showed a window title.
- The labels sentence uses the user's **configured** labels (`Output.MeLabel`, `OthersLabel`,
  `SpeakerLabelTemplate` with `{n}` shown as `N`), so a Portuguese setup says `"Eu"`, `"Outros"`, `"Pessoa N"`.
- The vocabulary line appears only if there is vocabulary, and says twice that it is only for spelling.
- `CultureInfo.InvariantCulture` keeps the date format stable whatever the Windows language.

### `Combine` — joining a long meeting's parts

```csharp
for (var i = 0; i < parts.Count; i++)
{
    var p = parts[i];
    notes.AppendLine(CultureInfo.InvariantCulture, $"Part {i + 1}: subject: {p.Subject}; tags: {string.Join(", ", p.Tags)}; people: {string.Join(", ", p.People)}; summary: {p.Summary}");
}

// The heading is chosen here, never replaced afterwards: the title, the vocabulary or a part's summary may say "Transcript:" too.
return User(meeting, options, "This meeting was long, so it was read in parts. Details of each part, in order (write the details of the whole meeting from them):", notes.ToString());
```

The comment records a bug fix (commit `23efe30`): the first version built the normal user prompt and then did
`.Replace("Transcript:", "This meeting was long…")`, which also rewrote any `Transcript:` inside the window
title, the vocabulary or a part's summary. Now the heading is passed in, so nothing is replaced. The test
`Combining_the_parts_keeps_a_title_or_summary_that_says_transcript` pins it.

### `Compact` — the transcript in few tokens

A Markdown transcript line looks like `**[00:00:05] Pessoa 1:** Vamos falar da SEFIN.` The bold markers, the
`00:` hour, the blank lines between lines and the header cost tokens and tell the model nothing. `Compact`:

```csharp
foreach (var raw in Body(transcript))                     // skip the YAML front matter
{
    var line = raw.TrimEnd('\r').Trim();
    if (!TranscriptFormat.TryParseLine(line, out var time, out var who, out var text))
    {
        if (TranscriptFormat.MarkdownScreenshot().Match(line) is { Success: true } shot)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(shot.Groups[1].Value)}] (screenshot: {shot.Groups[2].Value.Trim()})");
            speaker = null;
        }

        continue;                                         // headings, blank lines, anything else
    }

    if (string.IsNullOrWhiteSpace(text)) continue;

    if (who == speaker)                                   // same speaker again: join to the previous line
    {
        builder.Length -= Environment.NewLine.Length;
        builder.Append(' ').Append(text.Trim()).AppendLine();
    }
    else
    {
        builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(time)}] {who}: {text.Trim()}");
        speaker = who;
    }
}
```

Real input and output from `DetailsPromptTests.Compacts_the_transcript_joining_a_speakers_lines`:

```markdown
---
app: ms-teams
start: 2026-12-03T09:02:52-03:00
---

# Transcript 2026-12-03 09:02 (ms-teams)

**[00:00:02] Pessoa 1:** Bom dia.

**[00:00:05] Pessoa 1:** Vamos falar da SEFIN.

![Screenshot 00:00:09 - Nota do Milhão - Edge](0902-ms-teams/00-00-09.png)

**[00:00:11] Eu:** Combinado, Túlio.

**[01:02:03] Pessoa 2:** Até amanhã.
```

becomes

```
[00:02] Pessoa 1: Bom dia. Vamos falar da SEFIN.
[00:09] (screenshot: Nota do Milhão - Edge)
[00:11] Eu: Combinado, Túlio.
[01:02:03] Pessoa 2: Até amanhã.
```

- `Body` skips a YAML front matter block (first line `---`, up to the next `---`), tolerating a BOM.
- `TranscriptFormat.TryParseLine` understands both the Markdown and the plain-text formats, so `.txt`
  transcripts compact too (the second assertion of the test).
- Consecutive lines of the same speaker are joined; a screenshot resets `speaker`, so the next line repeats
  the label.
- `Short` turns `00:12:34` into `12:34` and leaves `01:02:03` alone.
- A screenshot becomes `(screenshot: window title)`: the image is never sent, but the **window title is**
  part of the text — with a provider, that title goes to the provider (see the findings and the threat model).

### `Split` — cut at line breaks

```csharp
var lines = compact.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
var size = compact.Length / parts + 1;
foreach (var line in lines)
{
    if (current.Length > 0 && current.Length + line.Length > size && result.Count < parts - 1)
    {
        result.Add(current.ToString());
        current.Clear();
    }

    current.AppendLine(line);
}
```

Greedy: fill a part until the next line would pass the target size, then start a new one; never more than
`parts` parts (`result.Count < parts - 1`, the rest goes in the last one). Concatenating the parts gives back
the original text (asserted by `Splits_long_transcripts_at_line_breaks`).

### `Parse` — never trust the model's answer

```csharp
public static MeetingDetails Parse(string answer, EarshotOptions options, string model, string? transcript = null, string source = DetailsSource.Local)
{
    var json = answer.Trim();
    var start = json.IndexOf('{');
    var end = json.LastIndexOf('}');
    if (start < 0 || end <= start)
    {
        throw new InvalidDataException("The language model did not answer with JSON.");
    }

    JsonNode node;
    try
    {
        node = JsonNode.Parse(json[start..(end + 1)]) ?? throw new InvalidDataException("The language model answered empty JSON.");
    }
    catch (JsonException ex)
    {
        throw new InvalidDataException("The language model answered invalid JSON.", ex);
    }
    // ...
```

1. **Find the JSON** between the first `{` and the last `}`. Constrained decoding should give pure JSON, but
   a provider model may still wrap it ("Here it is: {…}", or a Markdown code fence). The test feeds exactly
   `Here it is: {"subject": …}`.
2. **Parse** with `JsonNode` (a DOM, not a typed deserializer): a missing or wrongly typed field becomes
   `null`, never an exception. Truncated JSON (`{ "subject": `) throws `InvalidDataException`, which the batch
   reports for that meeting.

```csharp
    static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static IEnumerable<string?> List(JsonNode? value) => value is JsonArray array ? array.Select(Text) : [];

    var generic = GenericLabels(options);
    var said = transcript is null ? null : " " + WordsOnly().Replace(TranscriptLibrary.Normalize(transcript), " ") + " ";
    var people = List(node["people"])
        .Where(p => p is not null && !generic(p) && (said is null || Said(p, said)))
        .ToList();
```

3. **People filter.** `said` is the transcript normalized by `TranscriptLibrary.Normalize` (lower case,
   accents removed, whitespace collapsed — [Text normalization](../08-concepts/text-normalization-and-search.md)),
   then every run of non-letters/digits replaced by one space (`WordsOnly` = `[^\p{L}\p{N}]+`), with a space
   added at both ends. A person is kept only if:
   - it is not a generic label (`GenericLabels`, below), and
   - `Said(name, said)`: **at least one word of the name with 3 or more letters** appears as a whole word
     (`" " + word + " "`) in the transcript. So `"Carlos Rebolledo"` is kept when only "Carlos" is said;
     `"Tulio"` is kept when "Túlio" is said (accents ignored); `"Bruna"`, only in the vocabulary, is dropped.

```csharp
    var names = people.SelectMany(p => TranscriptLibrary.Normalize(p).Split(' ')).ToHashSet(StringComparer.Ordinal);
    var tags = List(node["tags"]).Where(t =>
    {
        var normalized = TranscriptLibrary.Normalize(t);
        return t is not null && !GenericTags.Contains(normalized) && !names.Contains(normalized);
    });
    return MeetingDetails.Clean(Text(node["subject"]), tags, people, Text(node["summary"]), source, model, DateTimeOffset.Now);
}
```

4. **Tags filter.** Drop generic tags (`meeting`, `reuniao`, `call`, `chamada`, `discussion`, `alinhamento`,
   `conversa`, `geral`… already normalized, so `reunião` matches `reuniao`) and any tag that is exactly one word
   of a kept person's name (the model likes to tag "Túlio").
5. `MeetingDetails.Clean` trims, removes repeats, caps lengths and counts, and stamps `Source`, `Model` and
   `CreatedAt`.

The test `Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags` shows it all at once:

| Model answered | Kept | Why |
|---|---|---|
| people `Tulio` | ✅ | "Túlio" is said |
| people `Eu`, `Outros` | ❌ | configured Me/Others labels |
| people `Pessoa 2`, `Speaker 3` | ❌ | speaker label + number |
| people `Bruna` | ❌ | never said |
| tags `SEFIN`, `Nota do Milhão` | ✅ | |
| tag `reunião` | ❌ | generic |
| tag `Túlio` | ❌ | a person |

### `GenericLabels` — what is not a person

```csharp
var labels = new HashSet<string>(StringComparer.Ordinal)
{
    "me", "eu", "yo", "others", "outros", "otros", "voce", "user", "usuario", "unknown", "desconhecido", "participante", "participant",
    TranscriptLibrary.Normalize(options.Output.MeLabel), TranscriptLibrary.Normalize(options.Output.OthersLabel),
};
var template = TranscriptLibrary.Normalize(options.Output.SpeakerLabelTemplate).Replace("{n}", "", StringComparison.Ordinal).Trim();
return name =>
{
    var normalized = TranscriptLibrary.Normalize(name);
    var withoutNumber = SpeakerNumber().Replace(normalized, "").Trim();
    return labels.Contains(normalized) || labels.Contains(withoutNumber) ||
           (withoutNumber != normalized && (withoutNumber is "speaker" or "pessoa" or "falante" or "orador" or "persona" || withoutNumber == template));
};
```

It returns a **closure** (a `Func<string?, bool>`) so the set is built once per answer. English, Portuguese and
Spanish words, plus whatever the user configured. A name ending in a number (`SpeakerNumber` = `\s*\d+$`) whose
remaining word is a speaker word or the configured template (`"Pessoa {n}"` → `pessoa`) is a label. The check
`withoutNumber != normalized` means a plain "Speaker" without a number is not filtered by that branch.

---

## LlamaServer

[`LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) wraps one `llama-server.exe` process.
The XML comment sums up its four promises: it **listens on 127.0.0.1 at a free port**, **answers only with a
random key made for this run**, **never goes to the internet** (`--offline`), and **is killed with Earshot**
(`ChildProcessJob`). It is started for a batch and stopped right after.

> 📖 **From scratch:** [HTTP and loopback servers](../08-concepts/http-and-loopback-servers.md),
> [Process and thread](../08-concepts/process-and-thread.md), [Job objects](../08-concepts/job-objects.md).

### Fields

| Field / property | What |
|---|---|
| `_process` | The `Process` running llama-server. |
| `_http` | An `HttpClient` with `BaseAddress = http://127.0.0.1:{port}/`, `Timeout = 20 min`, and `Authorization: Bearer <key>` on every request. |
| `_log` | A `StringBuilder` with the server's recent output (stdout + stderr), for error messages. |
| `ContextSize` | The context the server was started with. |
| `Device` | The graphics card name parsed from the log (`null` when unknown or on the processor). |

The 20-minute timeout is generous because a request on the **processor only** with a 9B model and a full
context can take minutes.

### `StartAsync` — line by line

```csharp
if (!File.Exists(serverPath)) throw new FileNotFoundException("llama.cpp is not installed.", serverPath);
if (!File.Exists(modelPath))  throw new FileNotFoundException("The language model is not downloaded.", modelPath);

var port = FreePort();
var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
```

- Clear errors before trying to start anything.
- `FreePort()` asks Windows for a free port by binding a `TcpListener` to `127.0.0.1:0` (port 0 = "any free
  port"), reading the port it got, and closing it.
- The **one-time key**: 24 random bytes from the cryptographic random generator, as 48 lowercase hex
  characters. A new one every run, never stored.

```csharp
var start = new ProcessStartInfo(serverPath)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    WorkingDirectory = Path.GetDirectoryName(serverPath)!,
};
string[] arguments =
[
    "--model", modelPath,
    "--host", "127.0.0.1",
    "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
    "--ctx-size", contextSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    "--parallel", "1",
    "--no-webui",
    "--offline",
    "--reasoning", "off",
    "--no-slots",
];
```

| Option | Meaning | Why Earshot passes it |
|---|---|---|
| `UseShellExecute = false`, `CreateNoWindow = true` | Start the exe directly, no console window | It is a background helper. |
| `Redirect…` | Capture stdout/stderr | For `LogTail` in errors and to detect the GPU. |
| `WorkingDirectory` | The llama.cpp folder | So the exe finds its DLLs (`llama.dll`, `ggml-vulkan.dll`…) next to it. |
| `ArgumentList.Add` (not one string) | .NET quotes each argument | A model path with spaces (`C:\Users\Ana Maria\…`) stays one argument. |
| `--host 127.0.0.1` | Bind only to the loopback interface | Other computers on the network cannot connect. |
| `--port` | The free port | No fixed port that could clash. |
| `--ctx-size` | Context window, 24,576 | Enough for about two hours of meeting (per the code's 12,000 tokens/hour). |
| `--parallel 1` | One request slot | One meeting at a time; all memory for one context. |
| `--no-webui` | Do not serve llama.cpp's chat web page | Nothing to show; less surface. |
| `--offline` | Never download anything (llama-server can fetch models from Hugging Face) | Promise: the local path never goes online. |
| `--reasoning off` | Disable "thinking" output | The details are short; thinking would waste the 700-token answer budget. |
| `--no-slots` | Disable the `/slots` monitoring endpoint | Less surface. |

```csharp
if (useGpu)
{
    start.ArgumentList.Add("--n-gpu-layers");
    start.ArgumentList.Add("all");
}
else
{
    start.ArgumentList.Add("--device");
    start.ArgumentList.Add("none");
    start.ArgumentList.Add("--n-gpu-layers");
    start.ArgumentList.Add("0");
}

start.Environment["LLAMA_API_KEY"] = key; // not on the command line, where other programs could read it
```

- **GPU offload** ([Language models › GPU offload](../02-fundamentals/05-language-models-local-and-api.md#gpu-offload)):
  `all` puts every layer of the network on the graphics card (Vulkan build: NVIDIA, AMD, Intel). With
  `Details.UseGpu = false` (or `earshot details run --cpu`), `--device none` hides the GPUs and 0 layers are
  offloaded: processor only.
- The key goes in the **environment** of the child, which llama-server reads as its API key. Other programs of
  the same user can list processes' command lines (Task Manager has a "Command line" column), so a secret on
  the command line is easy to see. (See the findings for a nuance: the environment block is also readable by processes of the same user,
  only less casually.)

```csharp
var process = new Process { StartInfo = start, EnableRaisingEvents = true };
var server = new LlamaServer(process, port, key, contextSize);
process.OutputDataReceived += (_, e) => server.Remember(e.Data);
process.ErrorDataReceived += (_, e) => server.Remember(e.Data);
Log.Info($"Starting llama.cpp with {Path.GetFileName(modelPath)} ({(useGpu ? "graphics card" : "processor")}, context {contextSize}).");
try
{
    process.Start();
    ChildProcessJob.Add(process);
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    await server.WaitReadyAsync(cancellationToken);
    return server;
}
catch
{
    await server.DisposeAsync();
    throw;
}
```

- The `LlamaServer` object is built **before** the process starts, so the output handlers have somewhere to
  write and the `catch` can dispose it.
- `ChildProcessJob.Add(process)` puts the child in a Windows **job object** with "kill on job close": if
  Earshot crashes or is killed, Windows kills llama-server too, so it never stays behind holding gigabytes of
  memory and the graphics card ([Job objects](../08-concepts/job-objects.md)).
- `BeginOutputReadLine` / `BeginErrorReadLine` start asynchronous reading. Without reading, a chatty child
  could fill the pipe buffer and block.
- Everything that can fail is inside the `try`: commit `6660627` moved `process.Start()` there so that a
  server that **cannot start** (for example, an exe Windows refuses to run) disposes its `HttpClient` and
  `Process`, and the caller gets the **start error itself** (a `Win32Exception`), not a different one from
  cleaning up. `LlamaServerTests.A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error` writes
  "not a program" into a fake `llama-server.exe` and asserts exactly that.

### `WaitReadyAsync` — poll `/health`

```csharp
var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
while (true)
{
    cancellationToken.ThrowIfCancellationRequested();
    if (_process.HasExited)
    {
        throw new InvalidOperationException($"llama.cpp stopped while loading the model (exit code {_process.ExitCode}).\n{LogTail}");
    }

    try
    {
        using var response = await _http.GetAsync("health", cancellationToken);
        if (response.StatusCode == HttpStatusCode.OK) return;
    }
    catch (HttpRequestException)
    {
    }

    if (DateTime.UtcNow > deadline)
    {
        throw new TimeoutException($"llama.cpp did not load the model within 3 minutes.\n{LogTail}");
    }

    await Task.Delay(250, cancellationToken);
}
```

- llama-server opens its port quickly but answers `/health` with "loading" (HTTP 503) until the model is in
  memory; 200 means ready. Before the port is open, `GetAsync` throws `HttpRequestException` (connection
  refused) — ignored, try again in 250 ms.
- If the process **exits** while loading (bad model file, out of memory, driver problem), the error includes
  its exit code and the **last 12 lines of its log**, which usually say why.
- Three minutes is the limit for loading a multi-GB file from a slow disk.

### `CountTokensAsync` — the model's own tokenizer

```csharp
using var response = await _http.PostAsync("tokenize", Json(new JsonObject { ["content"] = text }), cancellationToken);
var body = await Read(response, cancellationToken);
return body["tokens"]?.AsArray().Count ?? throw new InvalidDataException("llama.cpp did not return tokens.");
```

`POST /tokenize {"content": "..."}` returns `{"tokens":[…]}`; Earshot only needs the count.

### `CompleteJsonAsync` — one constrained answer

```csharp
var request = new JsonObject
{
    ["messages"] = new JsonArray(
        new JsonObject { ["role"] = "system", ["content"] = system },
        new JsonObject { ["role"] = "user", ["content"] = user }),
    ["temperature"] = 0.2,
    ["top_p"] = 0.9,
    ["max_tokens"] = maxTokens,
    ["response_format"] = new JsonObject
    {
        ["type"] = "json_schema",
        ["json_schema"] = new JsonObject { ["name"] = "meeting_details", ["strict"] = true, ["schema"] = schema },
    },
    ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
};
using var response = await _http.PostAsync("v1/chat/completions", Json(request), cancellationToken);
var body = await Read(response, cancellationToken);
return body["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? throw new InvalidDataException("llama.cpp returned no answer.");
```

- This is the **OpenAI Chat Completions** format, which llama-server implements. No SDK is needed: Earshot
  builds the JSON by hand with `JsonObject`.
- `temperature 0.2` and `top_p 0.9`: low randomness, so the details are stable and factual
  ([Sampling](../02-fundamentals/05-language-models-local-and-api.md#sampling-temperature-and-top-p)).
- `max_tokens 700`: the answer budget reserved in `DescribeAsync`.
- `response_format: json_schema` with `strict: true`: the grammar-constrained JSON above.
- `chat_template_kwargs.enable_thinking = false`: a second way (besides `--reasoning off`) to keep "thinking"
  models such as Qwen 3.5 from reasoning before answering; it is passed to the model's chat template.
- The answer is the first choice's message content: a string that is itself JSON, read by
  `DetailsPrompt.Parse`.

### `Read`, `Json`, `Truncate`

| Method | What |
|---|---|
| `Json(body)` | `StringContent` with UTF-8 and `application/json`. |
| `Read(response)` | Reads the body; a non-2xx status throws `InvalidOperationException("llama.cpp answered 400: …")`; non-JSON throws `InvalidDataException`. |
| `Truncate(text)` | At most 400 characters plus `…`, so an error never dumps a huge body into the log. |

### `Remember` and `LogTail` — the server's output

```csharp
lock (_log)
{
    if (_log.Length > 64_000)
    {
        _log.Remove(0, 32_000);
    }

    _log.AppendLine(line);
}

// e.g. "load_tensors: offloaded 37/37 layers to GPU" / "using device Vulkan0 (NVIDIA GeForce RTX 3070 Laptop GPU)"
if (line.Contains("using device", StringComparison.OrdinalIgnoreCase) && line.IndexOf('(') is > 0 and var open && line.LastIndexOf(')') is var close && close > open)
{
    Device = line[(open + 1)..close];
}
```

- The output handlers run on thread-pool threads, two of them (stdout and stderr), hence the `lock`.
- A **bounded buffer**: past 64,000 characters the oldest 32,000 go. Memory never grows without limit during a
  long batch.
- `Device` takes what is between the parentheses of the "using device" line.
- `LogTail` returns the last 12 non-empty lines.

### `DisposeAsync` — stop and give back memory

```csharp
_http.Dispose();
try
{
    if (!_process.HasExited)
    {
        _process.Kill(entireProcessTree: true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _process.WaitForExitAsync(timeout.Token);
    }
}
catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
{
    // Never started, already gone, or still stopping after 10 s.
}

_process.Dispose();
```

- No graceful shutdown request: the server holds no data worth saving, so **kill** is fine.
- Waits up to 10 s for the exit, so when the batch ends the graphics memory is really free.
- `HasExited` on a process that never started throws `InvalidOperationException` — that is the "never started"
  case in the comment. Commit `6660627` also disposed the timeout's `CancellationTokenSource` (it used to leak
  a timer).

---

## LanguageModel

```csharp
public sealed record LanguageModel(string Name, string FileName, Uri Uri, long Size, string Sha256, string Description)
{
    public string SizeText => Size >= 1_000_000_000 ? $"{Size / 1e9:0.0} GB" : $"{Size / 1e6:0} MB";
}
```

One downloadable file, pinned: catalog name, file name on disk, exact URL, exact size in bytes and SHA-256.
Used both for the models and for the llama.cpp ZIP (`DetailsCatalog.Runtime`). `SizeText` uses decimal units
(1 GB = 10⁹ bytes): `3.0 GB`, `39 MB`.

## DetailsCatalog

[`DetailsCatalog.cs`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs) lists what Earshot can download
for the local path:

| Name | File | Size (bytes) | Description in code |
|---|---|---|---|
| `qwen3.5-4b` (default) | `Qwen3.5-4B-Q4_K_M.gguf` | 3,032,091,584 | Good details, fast; works without a graphics card too. |
| `gemma-4-e4b` | `gemma-4-E4B-it-Q4_0.gguf` | 4,590,807,392 | Similar quality, a bit bigger. |
| `qwen3.5-9b` | `Qwen3.5-9B-Q4_K_M.gguf` | 5,680,522,464 | Best details; needs a graphics card with 8 GB. |
| Runtime `llama.cpp b13004` | `llama-b13004-bin-win-vulkan-x64.zip` | 38,612,855 | The official Vulkan build from GitHub releases (MIT). |

`Q4_K_M` and `Q4_0` are **4-bit quantizations** ([Model quantization](../08-concepts/model-quantization.md)):
the weights are stored in about 4 bits instead of 16, which is why a 4-billion-parameter model is 3 GB.

| Member | What |
|---|---|
| `RuntimeFolder = "llama.cpp-b13004"` | One folder **per version** inside the models folder, "so an upgrade never mixes files". |
| `Find(name)` | By catalog name **or** file name, case-insensitive. |
| `ModelPath`, `RuntimeDirectory`, `ServerPath` | Paths in `ModelCatalog.Directory(model)` (the models folder). |
| `RuntimeInstalled` | Both `llama-server.exe` **and** `llama.dll` exist (a half-copied folder does not count). |
| `IsModelFile(fileName)` | Used by `ModelCatalog.IsModelFile` so the models folder's tools (move, clean) know these files are Earshot's. |
| `Missing(options)` | What still has to be downloaded: the runtime and/or the configured model. Drives `Problem`, `earshot details download` and the app's banner. |

Pinning matters for two reasons: **security** (a file that does not match the SHA-256 is rejected, so a
tampered mirror cannot slip in a different binary — [Cryptographic hash](../08-concepts/cryptographic-hash.md))
and **reproducibility** (llama.cpp changes fast; the code was tested with b13004's flags such as
`--reasoning off`).

## DetailsSetup

[`DetailsSetup.cs`](../../../../src/Earshot.Core/Details/DetailsSetup.cs) downloads the files. Its `HttpClient`
comes from `HashedDownload.CreateClient()` (infinite timeout, `User-Agent: Earshot/<version>`), shared with the
other downloads ([Shared](core-shared.md)); commit `bfa24af` unified them into "one download loop with SHA-256
for the models, CUDA, llama.cpp and updates".

### `DownloadMissingAsync`

For each file in `DetailsCatalog.Missing(options)`: the runtime goes to `InstallRuntimeAsync`, a model to
`DownloadModelAsync`. The progress callback receives `(file, 0..1)` so the CLI can draw one bar per file.

### `DownloadModelAsync` — through a `.partial` file

```csharp
var report = Report(language, progress);
await ModelDownloader.DownloadAsync(language.Uri, DetailsCatalog.ModelPath(model, language), (received, _) => report(received), cancellationToken, language.Sha256);
```

It is the Whisper models' download ([Core transcription](core-transcription.md)) with one more rule, the hash: an
interrupted download stays in the `.partial` and continues (these files have 3 GB or more), a second Earshot waits
for the first, and the final name only appears **after** the SHA-256 of the whole file is checked, what an earlier
try left included. When it does not match, the `.partial` is emptied and the next try starts over.

### `InstallRuntimeAsync` — extract only what the server needs

1. Download the ZIP into a `llama.cpp-b13004.partial` staging folder.
2. Extract only the entries where `Needed(entry)` is true, **flattened** (`entry.Name`, not the full path).
3. Delete the ZIP; check `llama-server.exe` is there (else `InvalidDataException`).
4. Replace the final folder with the staging folder (`Directory.Move`).
5. Delete **older** `llama.cpp-*` folders (not the current one, not a `.partial`).

```csharp
internal static bool Needed(string entryName)
{
    if (entryName.Contains('/') || entryName.Contains('\\')) return false;   // only top-level files

    return entryName.Equals("llama-server.exe", StringComparison.OrdinalIgnoreCase) ||
           (entryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
            (!entryName.EndsWith("-impl.dll", StringComparison.OrdinalIgnoreCase) || entryName.Equals("llama-server-impl.dll", StringComparison.OrdinalIgnoreCase))) ||
           entryName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase);
}
```

The official ZIP ships many tools (`llama-cli.exe`, `llama-bench`…), each with an `-impl.dll`. Earshot keeps
the server, the shared libraries (`ggml-vulkan.dll`, `llama.dll`…), the server's own `llama-server-impl.dll`
and the licenses. Rejecting any entry with a `/` or `\` also closes the "zip slip" door (an entry named
`..\..\evil.dll` cannot be written outside the folder), although the main reason is just "top level only".

### `DownloadAsync` — size and hash

```csharp
using var response = await Http.GetAsync(file.Uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
response.EnsureSuccessStatusCode();
var (received, actual) = await HashedDownload.ToFileAsync(response, destination, FileMode.Create, bytes => { /* progress every 0.5% */ }, cancellationToken);
if (received != file.Size)  throw new DownloadInterruptedException($"{file.Name}: download incomplete ({received} of {file.Size} bytes).");
if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException($"{file.Name}: the download does not match the expected SHA-256 (got {actual}).");
```

`ResponseHeadersRead` streams the body instead of buffering 5 GB in memory; the hash is computed while
writing. Progress is reported only when it moved at least 0.5 % (`value - reported >= 0.005`), so the UI is not
flooded.

### `RemoveModel`

Deletes a model file quietly (`SafeFile.TryDelete`).

---

## ApiModelTier, ApiModel, ApiProvider

[`ApiCatalog.cs`](../../../../src/Earshot.Core/Details/ApiCatalog.cs):

```csharp
public enum ApiModelTier { Best, Balanced, Cheapest }

public sealed record ApiModel(string Id, string Name, ApiModelTier Tier, decimal InputPrice, decimal OutputPrice)
{
    public const int HourInputTokens = 15_000;
    public const int HourOutputTokens = 2_000;

    public decimal HourCost => (HourInputTokens * InputPrice + HourOutputTokens * OutputPrice) / 1_000_000m;

    public string HourCostText(CultureInfo culture) => "US$ " + HourCost.ToString(HourCost >= 0.01m ? "0.00" : "0.000", culture);
}

public sealed record ApiProvider(string Id, string Name, string KeysPage, string DefaultModel, IReadOnlyList<ApiModel> Models)
{
    public ApiModel? Find(string? model) => Models.FirstOrDefault(m => m.Id.Equals(model, StringComparison.OrdinalIgnoreCase));
}
```

- **Prices are in US$ per million tokens**, separately for input (what you send) and output (what the model
  writes, including its reasoning). `decimal`, not `double`: money.
- `HourCost` estimates one hour of meeting as **15,000 input tokens** (transcript + instructions) and
  **2,000 output tokens** (answer + reasoning). Example with Claude Opus 5.5 (4.00 / 20.00):
  (15,000 × 4 + 2,000 × 20) / 1,000,000 = (60,000 + 40,000) / 1,000,000 = **US$ 0.10**.
- `HourCostText` shows 2 decimals, or 3 when under one cent (`US$ 0.003` for Haiku). The CLI passes the
  invariant culture; the app passes `Loc.Culture`, so Portuguese shows `US$ 0,10`.
- `Tier` drives the labels "most capable" / "cheapest" in `earshot details models` and the app.

## ApiCatalog

| Provider (`Id`) | Name | Keys page | Default | Models: in / out US$ per M tokens → per hour |
|---|---|---|---|---|
| `anthropic` | Anthropic (Claude) | console.anthropic.com/settings/keys | `claude-opus-5-5` | Opus 5.5 4/20 → 0.10 · Sonnet 5.5 2/10 → 0.05 · Haiku 5.5 0.10/0.50 → 0.003 |
| `openai` | OpenAI (GPT) | platform.openai.com/api-keys | `gpt-6.2-astra` | Astra 8/40 → 0.20 · Sol 2/10 → 0.05 · Terra 1/5 → 0.03 · Luna 0.10/0.50 → 0.003 |
| `google` | Google (Gemini) | aistudio.google.com/apikey | `gemini-3.8-flash` | Carbon 4/20 → 0.10 · Hydrogen 1.5/7.5 → 0.04 · 3.8 Flash 1.5/7.5 → 0.04 · 3.5 Flash-Lite 0.30/2.50 → 0.0095 |

The XML comment says the prices are "from the providers' pages, December 2026", and that the list "only makes
the common choice easy": **any other model ID** the provider offers can be used.

| Member | What |
|---|---|
| `Local = "local"` | The `Details.Provider` value for the local model. |
| `AnthropicId`, `OpenAIId`, `GoogleId` | Constants used in every `switch` (commit `d95ebdc` replaced string literals with them and made Google an explicit case). |
| `Providers` | `[Anthropic, OpenAI, Google]` in that order. |
| `Find(id)` | Case-insensitive; `null` for `local` or unknown. |
| `IsProvider(value)` | `local` or a known provider (used by the validator and `--provider`). |
| `IsModelId(model)` | 1–100 characters of ASCII letters, digits and `. _ - : /`. Guards the free-text "Another model" box and the config: no spaces, quotes or control characters can reach an HTTP request path (Google puts the model ID in the URL). |

---

## ApiConnection

```csharp
internal sealed record ApiConnection(ApiKeyVault? Vault = null, Uri? TestServer = null)
{
    public static readonly ApiConnection Default = new();
}
```

A **test seam** (commit `e30c572` grouped what used to be two separate parameters). `Vault` lets a test use
its own Credential Manager prefix; `TestServer` redirects requests — *after* the host check — to a local fake.
It is `internal`: Earshot's own code always uses `Default`, and only the test assembly (via
`InternalsVisibleTo`) can pass anything else.

---

## ApiDetails

[`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs) writes details through a provider, with
the provider's **official .NET SDK** behind **Microsoft.Extensions.AI**'s `IChatClient`
([Language models › IChatClient](../02-fundamentals/05-language-models-local-and-api.md#microsoftextensionsai-and-ichatclient)).
Packages (from `Directory.Packages.props`): `Anthropic` 13.17.0, `Microsoft.Extensions.AI.OpenAI` 10.11.1
(which brings `OpenAI`), `Google.GenAI` 2.3.0, `Microsoft.Extensions.AI.Abstractions` 10.11.1.

### Fields

```csharp
public const int AnswerTokens = 16_000;   // room for the answer and the model's reasoning

private readonly EarshotOptions _options;
private readonly ApiProvider _provider;
private readonly string _model;
private readonly string _key;     // kept only to remove it from error messages
private readonly Guard _guard;    // the HTTP handler that enforces the host allow-list
private readonly HttpClient _http;
private readonly IChatClient _client;
```

`AnswerTokens` is much bigger than the local 700 because provider models may **reason** before answering, and
reasoning tokens count against the output limit. (They are also billed as output, which is why the cost
estimate assumes 2,000 output tokens, not 300.)

### `Create` and `Problem`

```csharp
internal static ApiDetails Create(EarshotOptions options, ApiConnection connection) =>
    Create(options, options.Details.Provider, options.Details.ApiModel(options.Details.Provider), connection);

/// <summary>A client of providerId's model, with the key saved for it (task detection).</summary>
public static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiKeyVault? vault = null) =>
    Create(options, providerId, model, new ApiConnection(vault));

internal static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiConnection connection)
{
    var provider = ApiCatalog.Find(providerId) ?? throw new InvalidOperationException($"Unknown provider '{providerId}'.");
    var key = (connection.Vault ?? new ApiKeyVault()).Read(provider.Id)
        ?? throw new InvalidOperationException($"There is no {provider.Name} API key: add it on the AI summaries page of the Earshot app.");
    return new ApiDetails(options, provider, model, key, connection.TestServer);
}
```

- The key is read from the Credential Manager **once per batch** (for task detection, once each time its model
  is created for a meeting), right before requests are sent, and lives only in this object.
- `options.Details.ApiModel(provider.Id)` picks the right setting: `AnthropicModel`, `OpenAIModel` or
  `GoogleModel`. Each provider remembers its own model, so switching provider and back keeps your choice.
- Task detection names its own provider and model (`TaskDetection.Provider`, `"summaries"` by default = the
  details' provider; `TaskDetection.ApiModel(provider)`: `claude-haiku-5-5`, `gpt-6-luna` or
  `gemini-3.5-flash-lite` by default, "a fast and cheap one, as it is asked every few seconds"). That is why the
  overload with `providerId` and `model` exists; the key is the same one, saved on the AI summaries page.
- `Problem(options)` checks the details' provider; `Problem(providerId)` any provider (task detection's
  `TaskModels.Problem` calls it). Both return `null` when the provider has a key, a sentence when not, and the
  Windows message when the Credential Manager itself fails (`Win32Exception`), so callers never crash just
  checking readiness.

### `DescribeAsync`

```csharp
var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);

// The whole meeting at once: every provider's models read far more than the longest meeting.
var answer = await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), cancellationToken);
return DetailsPrompt.Parse(answer, _options, _model, compact, _provider.Id);
```

Same preparation and the same `Parse` as the local path (people filter included), but **no splitting**, and the
source is the provider's ID (`"openai"`), which `MeetingDetailsFile` stores so the app can say "written by
OpenAI (GPT), gpt-6.2-astra".

What is sent: the system prompt, the user prompt (app, date, duration, window title, label names, vocabulary,
compact transcript with screenshot window titles) and the JSON schema. **Not** sent: audio, screenshots
(images), file paths, settings. The test `Writes_the_details_through_each_provider` asserts the body contains
the transcript and the vocabulary, does **not** contain the key, the temp folder path, or a `temperature`.

### `AskAsync` — the request through `IChatClient`

`AskAsync` (details) is now a call to the general `AskJsonAsync`, which task detection also uses with its own
schema (`"meeting_tasks"`) and `TaskPrompt.AnswerTokens` (4,000):

```csharp
internal Task<string> AskAsync(string system, string user, CancellationToken cancellationToken) =>
    AskJsonAsync(system, user, JsonSerializer.SerializeToElement(DetailsPrompt.Schema(limits: false)),
        "meeting_details", "Subject, tags, people and summary of a meeting.", AnswerTokens, cancellationToken);

public async Task<string> AskJsonAsync(string system, string user, JsonElement schema, string schemaName, string schemaDescription, int maxTokens, CancellationToken cancellationToken)
{
    var options = new ChatOptions
    {
        ModelId = _model,
        MaxOutputTokens = maxTokens,
        ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, schemaName, schemaDescription),
    };
    // ...
```

- `ChatOptions` is provider-neutral. Each SDK's adapter translates it into its own request: for Anthropic
  `max_tokens` and `output_config.format` = `json_schema`; for OpenAI `response_format` = `json_schema`; for
  Google `generationConfig.responseMimeType` = `application/json` (all asserted by the tests on the request
  body the fake server received).
- **No temperature** is set (the test even asserts its absence). The code does not say why; a plausible reason
  is that several current reasoning models reject or ignore sampling parameters, so leaving it out is the
  portable choice.

```csharp
if (_provider.Id == ApiCatalog.AnthropicId && FallsBack(_model))
{
    // A request a safety classifier declines is answered by another model in the same call, instead of failing.
    options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
    {
        Model = _model,
        MaxTokens = maxTokens,
        Messages = [],
        Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
        Fallbacks = new AnthropicBeta.Messages.Default(),
    };
}
```

- **Server-side fallback** (Anthropic beta `server-side-fallback-2026-07-01`): if a safety classifier declines
  the request for the chosen model, Anthropic answers it with another model in the same call. Meeting
  transcripts can contain anything people said, so an occasional false positive would otherwise leave a
  meeting without details.
- `FallsBack(model)` is true for IDs starting with `claude-opus-5`, `claude-sonnet-5-5` or `claude-fable-5`;
  Haiku does not take it (the test checks the `fallbacks` field and the `anthropic-beta` header are present
  for Opus and absent for Haiku).
- `RawRepresentationFactory` is Microsoft.Extensions.AI's escape hatch: the adapter starts from **this**
  provider-specific object and fills in what `ChatOptions` says (messages, schema…), so features the
  abstraction does not model (`Betas`, `Fallbacks`) can still be set. `Messages = []` is a placeholder the
  adapter fills.

```csharp
ChatResponse response;
try
{
    response = await _client.GetResponseAsync([new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
}
catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
{
    // Not the SDK's exception as the inner one: its message may hold part of the key, and logs write inner exceptions.
    throw new InvalidOperationException(Explain(_provider, _model, _guard.LastStatus, ex, _key));
}
```

- `IsRequestFailure` = anything except a cancellation **the caller asked for** and `OutOfMemoryException`. So
  an `HttpClient` timeout (which surfaces as `TaskCanceledException` without our token being cancelled) counts
  as a request failure.
- The new exception has **no inner exception on purpose**: the comment explains that the SDK's message may
  contain part of the key and Earshot's log writes inner exceptions. Only the redacted explanation survives.

```csharp
if (response.FinishReason == ChatFinishReason.ContentFilter)
    throw new InvalidDataException($"{_provider.Name} declined to answer about this meeting.");

if (response.FinishReason == ChatFinishReason.Length && !response.Text.Contains('}', StringComparison.Ordinal))
    throw new InvalidDataException($"{_model}'s answer was cut off.");

return response.Text;
```

- `ContentFilter` (Anthropic's `stop_reason: "refusal"`, mapped by the adapter) → "declined".
- `Length` (`max_tokens`) with no closing brace → "cut off". If a `}` is there, the JSON might still be
  complete (the model ran out after it), so `Parse` gets a chance.
- The test `A_declined_or_cut_answer_gives_no_details` drives both with a fake Anthropic answer.

### `TestAsync` — "is this key OK?"

```csharp
var provider = ApiCatalog.Find(providerId) ?? throw new ArgumentException(...);
var (http, guard) = CreateHttp(connection.TestServer);
using var _ = http;
using var client = CreateChatClient(provider, model, key, http);
try
{
    await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Reply with the word OK.")], new ChatOptions { ModelId = model, MaxOutputTokens = 1024 }, cancellationToken);
    return null;
}
catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
{
    return Explain(provider, model, guard.LastStatus, ex, key);
}
```

A tiny request (**no meeting is sent**) that checks the key *and* the model together: a 401 means the key, a 404
means the model. Called by the app right after saving a key and by `earshot details key --test`. It takes the
key as a parameter and **does not store it**. The 1,024-token output limit is far more than "OK" needs;
presumably it leaves room for models that reason a little before answering.

### `ListModelsAsync` — "Load my models"

One method per provider (commit `2bea984`):

| Provider | How | Filter |
|---|---|---|
| Anthropic | `client.Models.List(...)`, then `page.Next()` while `HasNext()` | — |
| OpenAI | `OpenAIModelClient.GetModelsAsync()` (one answer) | — |
| Google | `client.Models.ListAsync(PageSize = 100)`, `await foreach` | `SupportedActions` contains `generateContent` (or is unknown); strip `models/` |

All stop past `MaxListedModels = 500` (a page at a time, so slightly more may come). Then `IsTextModel` keeps
only text models by ID:

```csharp
internal static bool IsTextModel(string provider, string id) => ApiCatalog.IsModelId(id) && provider switch
{
    ApiCatalog.AnthropicId => id.StartsWith("claude-", StringComparison.OrdinalIgnoreCase),
    ApiCatalog.OpenAIId => id.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
    _ => id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
};
// NotText = "audio|realtime|image|tts|transcribe|search|embed|omni|live|video|robotics|computer"
```

So `gpt-6-realtime`, `text-embedding-4`, `gemini-3.8-flash-image` and `dall-e-3` are dropped.

### Host allow-list: `Hosts`, `CreateHttp`, `Guard`

```csharp
private const string AnthropicUrl = "https://api.anthropic.com";
private static readonly Uri OpenAIUrl = new("https://api.openai.com/v1");
private const string GoogleUrl = "https://generativelanguage.googleapis.com";

internal static readonly IReadOnlySet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "api.anthropic.com",
    "api.openai.com",
    "generativelanguage.googleapis.com",
};

private static (HttpClient Http, Guard Guard) CreateHttp(Uri? testServer)
{
    var guard = new Guard(testServer) { InnerHandler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) } };
    return (new HttpClient(guard) { Timeout = TimeSpan.FromMinutes(5) }, guard);
}
```

Every SDK is created **with Earshot's own `HttpClient`** and an **explicit base URL**:

```csharp
ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),   // Endpoint = OpenAIUrl, Transport = HttpClientPipelineTransport(http)
_ => CreateGoogle(key, http).AsIChatClient(model),   // BaseUrl = GoogleUrl, HttpClientFactory = () => http, vertexAI: false
```

Two layers of protection:

1. **Explicit base URLs and keys.** SDKs normally read environment variables such as `ANTHROPIC_BASE_URL`,
   `OPENAI_BASE_URL` or `GEMINI_API_KEY`. A malicious or forgotten variable could otherwise send the key and the
   transcript to another server. Setting `BaseUrl`/`Endpoint` and `ApiKey` explicitly overrides them.
2. **The `Guard` handler**, a `DelegatingHandler` that sees **every** request the SDK makes, whatever the SDK
   decided:

```csharp
private sealed class Guard(Uri? testServer) : DelegatingHandler
{
    public HttpStatusCode? LastStatus { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
        {
            throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
        }

        if (testServer is not null)
        {
            request.RequestUri = new UriBuilder(uri) { Scheme = testServer.Scheme, Host = testServer.Host, Port = testServer.Port }.Uri;
        }

        var response = await base.SendAsync(request, cancellationToken);
        LastStatus = response.IsSuccessStatusCode ? null : response.StatusCode;
        return response;
    }
}
```

- Refused: no URI, not HTTPS, a host outside the three, or a non-default port (`https://api.openai.com:8443`).
  The error names only the scheme/host/port (`GetLeftPart(UriPartial.Authority)`), never a query string that
  could hold a key.
- Tests: the check runs **first**, on the real provider URL; only then is the request redirected to the local
  fake. So a test that reaches the fake proves the request was addressed to an allowed host
  (`Environment_variables_cannot_send_the_key_elsewhere` sets all those variables to
  `https://elsewhere.example/v1` and checks requests still arrive, with the vault's key and not the
  environment's).
- `LastStatus` remembers the HTTP status of the last failed answer, because SDK exceptions differ by provider
  but the status code is universal; `Explain` uses it.
- `GuardException` derives from `HttpRequestException`, so it is handled like any network failure.
- `PooledConnectionLifetime = 5 min` makes long-lived connections re-resolve DNS now and then; the client
  `Timeout` of 5 minutes bounds each request.

### `Explain` — errors in words

```csharp
internal static string Explain(ApiProvider provider, string? model, HttpStatusCode? status, Exception ex, string key)
{
    var detail = Redact(ex.Message, key);
    detail = detail.Split('\n', 2)[0].Trim(); // the first line: some providers add JSON details below
    var badKey = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ||
                 (status == HttpStatusCode.BadRequest && ex.Message.Contains("API_KEY_INVALID", StringComparison.Ordinal)); // Google
    return status switch
    {
        { } code when badKey => $"{provider.Name} refused the API key ({(int)code}). Check it, or create a new one at {provider.KeysPage}.",
        HttpStatusCode.NotFound => $"{provider.Name} does not offer the model '{model}' to this key (404).",
        HttpStatusCode.TooManyRequests => $"{provider.Name} limited the requests or the account has no credit left (429). {detail}",
        HttpStatusCode.PaymentRequired => $"The {provider.Name} account has no credit left (402).",
        { } code when (int)code >= 500 => $"{provider.Name} is unavailable right now ({(int)code}); try again later.",
        { } code => $"{provider.Name} refused the request ({(int)code}): {detail}",
        null when ex is GuardException => detail,
        null => $"Could not reach {provider.Name}: {detail}",
    };
}
```

| Status | Message | Note |
|---|---|---|
| 401 / 403, or Google's 400 with `API_KEY_INVALID` | "refused the API key… create a new one at <keys page>" | Google answers a bad key with 400, not 401. |
| 404 | "does not offer the model 'x' to this key" | A typo in "Another model", or a model the account cannot use. |
| 429 | "limited the requests or the account has no credit left" + detail | Some providers use 429 for both. |
| 402 | "no credit left" | |
| 5xx | "unavailable right now; try again later" | |
| other | "refused the request (400): <first line>" | |
| no status, `GuardException` | the guard's own message | |
| no status | "Could not reach X: …" | DNS, offline, TLS, timeout. |

### `Redact` — no key in any message

```csharp
internal static string Redact(string message, string key)
{
    if (key.Length > 0) message = message.Replace(key, "[key]", StringComparison.Ordinal);
    message = KeyLike().Replace(message, "[key]");
    return message.Length > 400 ? message[..400] + "…" : message;
}

[GeneratedRegex(@"(sk-[A-Za-z0-9_\-\*]{6,}|AIza[0-9A-Za-z_\-]{10,}|x-api-key[^,;\n]*)")]
private static partial Regex KeyLike();
```

1. Replace the exact key.
2. Replace anything **shaped like** a key, because providers echo a *masked* fragment (`Incorrect API key
   provided: sk-proj-****abcd`), which is not the exact key but still reveals its end — the same end Earshot
   shows as a hint. `sk-…` (OpenAI and Anthropic style, `*` included for masks), `AIza…` (Google), and anything
   after `x-api-key`.
3. Cap at 400 characters.

The test `Explains_a_refused_request_without_the_key` has the fake server return
`Incorrect API key provided: sk-test-****XYZ9` for each provider and status and asserts neither the first 8
nor the last 4 characters of the key appear in the message. `The_key_is_never_logged_or_saved_with_the_details`
captures every log line and reads every file under the temp folder to check the key's end appears nowhere.

---

## MeetingDetails and MeetingDetailsFile (the generation side)

Defined in [`Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs); fully documented in
[Output](core-output.md). What matters for generation:

**`DetailsSource`** — who wrote the details: `"agent"`, `"local"`, or a provider ID. `IsApi(source)` is true for
anything that is neither agent nor local.

**`MeetingDetails.Clean`** — every path (local, API, agent front matter, reading the JSON back) builds details
through it:

```csharp
public static MeetingDetails Clean(string? subject, IEnumerable<string?>? tags, IEnumerable<string?>? people, string? summary, string source, string? model = null, DateTimeOffset? createdAt = null) =>
    new(Trim(subject, MaxSubject), List(tags, MaxTags, MaxTag), List(people, MaxPeople, MaxTag), Trim(summary, MaxSummary), source, model, createdAt);
```

- `Trim` collapses all whitespace to single spaces; empty → `null`; too long → cut at the last space before the
  limit, trailing `, ;` removed, `…` added.
- `List` trims each item, strips `#`, quotes and apostrophes at the ends (models write `#NFS-e`), drops empty
  ones, removes repeats **ignoring case and accents** (`DistinctBy(TranscriptLibrary.Normalize)`: `Ana` and
  `ána` are one), then keeps the first `count`.

**`MeetingDetailsFile.Write`** — writes `<name>.details.json` atomically, snake_case, indented, with
`UnsafeRelaxedJsonEscaping` so `Túlio` stays readable instead of `\u00FA`. The `source` field is **omitted for
local** details (older files had none) and written for providers. Example (*illustrative* values):

```json
{
  "subject": "Progress Tracker offline",
  "tags": [
    "Progress Tracker",
    "IndexedDB"
  ],
  "people": [
    "Eduardo"
  ],
  "summary": "Decidiram guardar os dados no navegador.",
  "model": "gpt-6.2-astra",
  "created_at": "2026-12-05T10:15:00-03:00",
  "source": "openai"
}
```

**Reading the source back** — `Source(stored)` accepts only 1–40 ASCII letters/digits that are not `"agent"`;
anything else is treated as local. A hand-edited file cannot pretend to be the agent's (which would make it win
over the real agent summary), nor inject `../../x` (tested by `Details_remember_which_provider_wrote_them`).

**Precedence: `Load(transcriptPath, summaryPath, fromSummary, local)`**

```csharp
var agent = fromSummary && summaryPath is not null ? FromSummary(summaryPath) : null;
var own = local ? Read(transcriptPath) : null;
var details = agent?.Fill(own) ?? own;
return details is { IsEmpty: false } ? details : null;
```

The **agent's** details win field by field; the generated ones only **fill gaps** (`Fill`: each null or empty
field of the agent's takes the local value). The result keeps `Source = "agent"`. `fromSummary` comes from
`Details.FromSummary`, `local` from `Details.ShowInList`. The test
`The_agents_details_win_and_the_local_ones_fill_the_gaps` builds both files and checks each combination.

This precedence also decides **which meetings need details**: `TranscriptLibrary.WithoutDetails(dir,
agentDetails, since, again)`. The app's "describe all" passes `agentDetails: Details.FromSummary` (a meeting an
agent already summarized counts as having details), while `earshot details run` passes `agentDetails: false`,
so it selects every meeting without a **local** `.details.json`, including those an agent described. The code
does not say why they differ; the effect is that the CLI also fills the gaps of agents' summaries.

---

## ApiKeyVault as used by Details

[`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) is documented in [Platform](core-platform.md)
and explained from zero in [Credential Manager](../08-concepts/credential-manager.md). How this module uses it:

| Who | Call | When |
|---|---|---|
| `ApiDetails.Create` | `Read(provider.Id)` | Start of a batch, or task detection's model created for a meeting; `null` → "There is no … API key". |
| `ApiDetails.Problem` | `Has(provider.Id)` | Readiness checks (recorder, app, CLI, task detection). `Win32Exception` → its message. |
| App `ApiKeySection.SaveKeyAsync` | `Problem(key)`, then `Save(provider, key)`, then `TryHint` | The user pasted a key in the password box. |
| App `CheckKey`, `RefreshModels` | `Read` | Test the key / list models. |
| App `RemoveKey` | `Remove` | After a confirmation dialog. |
| CLI `details key` | `Hint`, `Remove`, `Read` (for `--test`) | Never `Save`: keys are **never typed on the command line**, so they stay out of shell history. |
| CLI `details models` | `TryHint` | Shows `key …x9F2` or `no key`. |

Each provider has one **generic credential** named `Earshot/<provider>` — or
`Earshot.<16 hex>/<provider>` for a copy with its own `EARSHOT_HOME` (`EarshotPaths.InstanceName`), so a test
copy never sees or overwrites the real keys. Saved with `CRED_PERSIST_LOCAL_MACHINE` ("this computer only:
never roams"). `Hint` returns `…` plus the last 4 characters (commit `c110417` made the CLI and the app share
it). `Problem(key)` refuses empty, over 512 characters, whitespace/control/non-ASCII characters, and under 16
characters.

```mermaid
sequenceDiagram
    participant U as User (app)
    participant V as ApiKeyVault
    participant W as Windows Credential Manager
    participant A as ApiDetails
    participant G as Guard
    participant P as api.openai.com
    U->>V: Save("openai", key)
    V->>W: CredWriteW("Earshot/openai", LOCAL_MACHINE)
    Note over W: encrypted with DPAPI
    A->>V: Read("openai")
    V->>W: CredReadW
    W-->>V: blob → string (buffer zeroed)
    A->>G: SDK request (Bearer key)
    G->>G: https? host in allow-list? port 443?
    G->>P: forward
    P-->>G: 401 "Incorrect API key provided: sk-...****abcd"
    G-->>A: LastStatus = 401
    A->>A: Explain + Redact → "OpenAI (GPT) refused the API key (401)…"
```

---

## Who calls this module

| Caller | Call | Notes |
|---|---|---|
| Recorder ([`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs)) | `WorkerLoopAsync` → `WriteDetailsAsync` → `DescribeAsync` → `Problem`, then `DescribeAllAsync(options, [path], null, token)` | Only when a transcript was written and `Details.Generate` is on, in the same queue as transcription, so meetings are handled one at a time. A failure is logged and the queue goes on. |
| `earshot details run` | `ApplyOverrides` (`--provider`, `--model`, `--cpu`, this run only), checks, `SelectTranscripts`, `DescribeAllAsync` with a printing callback | Exit code 1 if any meeting failed. |
| `earshot details download [model]` | `DetailsCatalog.Missing`, `DetailsSetup.DownloadMissingAsync` with a Spectre progress bar per file | A model name also becomes `Details.Model`. |
| `earshot details models` | Catalogs, `TryHint`, `HourCostText(InvariantCulture)` | Tables of local models and provider models. |
| `earshot details key [provider] [--test|--remove]` | `Hint`, `Remove`, `ApiDetails.TestAsync` | `--test` and `--remove` together is a validation error. |
| App `DetailsService.RunAsync` | `DescribeAllAsync` with a callback that counts and raises `Described` | One batch at a time (`IsRunning`), cancellable. Used by the Meetings page (one meeting) and the AI summaries page ("describe all"). |
| App `AiViewModel` / `AiSections` | `DetailsService.Ready`, `ApiDetails.TestAsync`, `ListModelsAsync`, `DetailsSetup`, `ApiKeyVault` | `TestKey` and `ListModels` are swappable delegates so app tests send nothing. |

---

## What if...?

| Situation | What happens |
|---|---|
| `Details.Generate` is on but nothing is downloaded | The recorder logs "Meeting details are on, but llama.cpp b13004 and qwen3.5-4b is not downloaded (…)" and skips. The app shows a banner offering the download (`ModelRequirements`). |
| A provider is chosen but there is no key | `Problem` says so; the recorder logs it and skips; `details run` exits 1 before sending anything. **No fallback to the local model.** |
| The provider refuses the key / has no credit / is down | `Explain` turns the status into a sentence; that meeting gets no details, the batch continues; the message never contains the key. |
| An environment variable points an SDK elsewhere | Explicit base URLs win; and the `Guard` refuses any request not to the three hosts over HTTPS:443. |
| A safety filter declines a meeting | Opus/Sonnet 5.5 (and `claude-fable-5*`): another model answers via server-side fallback. Otherwise `ContentFilter` → "declined to answer about this meeting". |
| The answer is cut off at the output limit | With no `}`: "answer was cut off". With a `}`: parsed normally if the JSON is complete. |
| The model wraps JSON in prose | `Parse` takes the text between the first `{` and the last `}`. |
| The model lists the whole vocabulary as people | Only names said in the transcript survive. |
| The meeting is very long (local) | Read in parts (map-reduce), up to about 40 parts. With a provider, sent whole. |
| The transcript is empty | The model gets `(no speech was detected)` and is told to say so. |
| The file is not an Earshot transcript | `InvalidDataException` → error for that meeting. |
| The recorder and the app both want the local model | The second waits on `details.lock` (polling every 2 s). |
| A meeting's details and its task detection's final reading, both local, at the same time | One waits on `details.lock` for the other; the final reading gives the turn back only once its server is stopped. |
| Earshot crashes while llama-server runs | The job object kills llama-server; Windows closes the lock file handle (and deletes it). |
| llama-server cannot start or dies while loading | `Win32Exception` (cannot start) or "stopped while loading (exit code N)" with the last 12 log lines; "did not load within 3 minutes" after 3 minutes. |
| The download is corrupted or tampered with | SHA-256 mismatch → exception; the `.partial` is emptied (the llama.cpp one is deleted); nothing is installed. |
| A new llama.cpp version is shipped | A new `llama.cpp-bNNNNN` folder; the old ones are deleted after a successful install. |
| The Credential Manager is unavailable | `Win32Exception` → `Problem` returns its message; the app shows an error notice. |
| The user cancels (`Ctrl+C`, app's Cancel) | `OperationCanceledException` ends the batch; the server is killed and the lock released by `await using`. |

---

## Settings that affect this module

All under `Details` in the configuration ([`DetailsOptions`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)).
`LiveConfig` applies the whole `Details` section **live** (`current.Details = fresh.Details`), so the recorder
picks up changes without a restart (asserted by `Rejects_an_unknown_model_and_applies_changes_live`).

| Key | Default | Effect | Validation |
|---|---|---|---|
| `Details.Generate` | `false` | Write details after each new transcript (the recorder). | — |
| `Details.Provider` | `"local"` | `local`, `anthropic`, `openai` or `google`. `UsesApi` (not serialized) = not `local`. | Must be `local` or a known provider (case-insensitive). |
| `Details.Model` | `"qwen3.5-4b"` | Local model (catalog name). | Must be in `DetailsCatalog`. |
| `Details.UseGpu` | `true` | `--n-gpu-layers all` vs `--device none --n-gpu-layers 0`. | — |
| `Details.AnthropicModel` | `"claude-opus-5-5"` | Model when the provider is Anthropic. | `ApiCatalog.IsModelId`. |
| `Details.OpenAIModel` | `"gpt-6.2-astra"` | … OpenAI. | idem |
| `Details.GoogleModel` | `"gemini-3.8-flash"` | … Google. | idem |
| `Details.FromSummary` | `true` | Read an agent's front matter; it wins over generated details. | — |
| `Details.ShowInList` | `true` | Show details in the app's list (also gates reading the local file). | — |
| `Model.Directory` | models folder | Where llama.cpp and the GGUF files live. | (Configuration module) |
| `Transcription.Vocabulary` | `[]` | Sent in the prompt "only for spelling". | (Configuration module) |
| `Transcription.Language` | | Fallback language of the instructions when the transcript has none. | |
| `Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate` | | Named in the prompt; filtered out of `people`. | |

**The API key is not a setting**: it never appears in `config.json` (`The_config_file_has_the_provider_and_models_but_never_a_key`).

---

## Tests

| Test (class › method) | What it proves |
|---|---|
| `MeetingDetailsTests › Reads_the_details_an_agent_wrote_at_the_top_of_a_summary` | Front matter parsing: quotes, escapes, flow and block lists, comments. |
| `MeetingDetailsTests › Cleans_values_drops_repeats_and_caps_lengths` | `Clean`: whitespace, `#`, accent-insensitive repeats, `…` cap. |
| `MeetingDetailsTests › The_agents_details_win_and_the_local_ones_fill_the_gaps` | `Load` precedence in every combination; broken JSON reads as null. |
| `MeetingDetailsTests › The_library_lists_and_searches_meetings_by_their_details` | Search finds a meeting by a tag the transcript never says. |
| `MeetingDetailsTests › Retention_deletes_the_details_with_their_transcript` | Retention removes `.details.json` with its transcript. |
| `DetailsPromptTests › Compacts_the_transcript_joining_a_speakers_lines` | `Compact` on Markdown and text transcripts. |
| `DetailsPromptTests › Splits_long_transcripts_at_line_breaks` | `Split`: 3 parts, no text lost, sizes within ¼–½. |
| `DetailsPromptTests › Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags` | `Parse` filters (table above) and invalid JSON errors. |
| `DetailsPromptTests › Prompts_name_the_language_vocabulary_and_part` | Language name, vocabulary, title, duration, "part 2 of 3". |
| `DetailsPromptTests › A_local_model_not_downloaded_points_to_the_ai_summaries_page` | `Problem` wording. |
| `DetailsPromptTests › Combining_the_parts_keeps_a_title_or_summary_that_says_transcript` | Regression for commit `23efe30`. |
| `DetailsPromptTests › A_transcript_is_prepared_once_for_the_local_model_and_the_providers` | Meeting language wins; empty → `(no speech was detected)`; not a transcript → error. |
| `DetailsSettingsTests › Defaults_…`, `Rejects_an_unknown_model_and_applies_changes_live` | Defaults, validation, live apply. |
| `DetailsSettingsTests › Every_download_is_pinned_and_llama_cpp_keeps_only_the_server` | Every file has HTTPS URL, size and 64-hex SHA-256; `Needed` keeps the right ZIP entries. |
| `LlamaServerTests › A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error` | A non-executable `llama-server.exe` → `Win32Exception`, not a cleanup error. |
| `LocalModelTests › Describes_a_meeting_with_the_real_model`, `Reads_a_meeting_too_long_for_the_context_in_parts` | **Real** llama.cpp + model, only when `EARSHOT_TEST_LLM_DIR` points to a models folder (`[LocalModelFact]` skips otherwise). Checks vocabulary-only names are not people, and the parts path with a 4,096 context. |
| `ApiDetailsTests › Writes_the_details_through_each_provider` (4 cases) | Real SDKs against a local fake: endpoint path, auth header, schema, fallback beta for Opus only, no key/paths/temperature in the body. |
| `ApiDetailsTests › Explains_a_refused_request_without_the_key` (401/404/429/503 × 3 providers) | `Explain` + `Redact`. |
| `ApiDetailsTests › A_declined_or_cut_answer_gives_no_details` | `refusal` and `max_tokens` stop reasons. |
| `ApiDetailsTests › Without_a_key_nothing_is_sent_and_the_meeting_is_not_described_by_the_local_model` | No key → `Problem` and `Create` point to the AI summaries page. |
| `ApiDetailsTests › Tests_a_key_and_lists_the_text_models` | `TestAsync`, `ListModelsAsync` with `IsTextModel` filtering. |
| `ApiDetailsTests › Listings_follow_the_pages_and_stop_past_500_models` | Paging and the 500 cap. |
| `ApiDetailsTests › Environment_variables_cannot_send_the_key_elsewhere` | Base-URL and key variables are ignored. |
| `ApiDetailsTests › The_key_is_never_logged_or_saved_with_the_details` | Logs and files never contain the key; failed API → no details, no fallback; success stores `source: openai`. |
| `ApiDetailsTests › Explains_googles_invalid_key_answer_in_one_line`, `Redacts_keys_from_messages`, `Only_the_providers_hosts_are_allowed`, `Recognizes_text_models_by_id` | Unit checks of the helpers. |
| `ApiSettingsTests › The_vault_keeps_keys_…`, `The_vault_refuses_what_is_not_a_key`, `A_copy_with_its_own_home_has_its_own_vault`, `Removing_a_missing_key_…` | `ApiKeyVault` against the **real** Credential Manager with a unique test prefix (`TestVault` removes the entries in `Dispose`). |
| `ApiSettingsTests › Every_provider_has_a_default_model_…`, `The_options_keep_a_model_per_provider_…`, `The_config_file_has_the_provider_and_models_but_never_a_key`, `Details_remember_which_provider_wrote_them` | Catalog sanity (hour cost between US$ 0.001 and 1), options, no key in config, `source` round trip and spoofing. |
| App `DetailsTests › AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly` | The whole AI summaries page flow: provider, key validation, save + auto-test, hint `…Q7rT`, model list, "Another model", "Load my models", remove; the key never reaches `config.json`. |
| App `DetailsTests › TheDetailsSwitchesAreSaved…`, `AMeetingSaysWhichProviderWroteItsDetails`, and the list tests | Settings saved, readiness, "written by OpenAI (GPT), gpt-6.2-astra". |

The fake provider is [`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs), an
`HttpListener` on `http://localhost:<free port>/` that records each request's path, headers and JSON body and
answers in each provider's own format. See [Tests](../04-tests/01-tests.md) and
[Automated tests](../08-concepts/automated-tests.md).

---

## Self-check

1. Why does the local path count tokens with llama-server's `/tokenize` instead of estimating "4 characters per
   token"?
   <details><summary>Answer</summary>Token counts depend on the model's tokenizer (Qwen and Gemma differ), and the
   context window is a hard limit: overflowing it makes the request fail. Counting with the model's own tokenizer
   gives the exact number for the text; only the chat template's extra tokens remain unknown, which is what the
   256-token slack covers.</details>

2. A local model answers `"people": ["Bruna", "Eu", "Speaker 2", "Carlos Rebolledo"]` for a meeting where only
   "Carlos" is said and the vocabulary contains "Bruna". What is kept, and by which code?
   <details><summary>Answer</summary>Only "Carlos Rebolledo". `GenericLabels` drops "Eu" (Me label) and
   "Speaker 2" (speaker word + number); `Said` drops "Bruna" (never said) and keeps "Carlos Rebolledo" because one
   of its words with 3+ letters, "carlos", appears as a whole word in the normalized transcript.</details>

3. List four things `LlamaServer` does so that the local HTTP server cannot be used by anyone else.
   <details><summary>Answer</summary>It binds only to `127.0.0.1` (no other computer can connect); it requires a
   random 24-byte key made for this run (`LLAMA_API_KEY`, passed in the environment, not the command line); it runs
   with `--offline`, `--no-webui` and `--no-slots`; and it lives only for the batch, tied to Earshot by a job object
   so it dies with it.</details>

4. Why does `ApiDetails.AskAsync` throw a new `InvalidOperationException` without the SDK's exception as
   `InnerException`?
   <details><summary>Answer</summary>The SDK's message may contain part of the key (providers echo masked keys),
   and Earshot's log writes inner exceptions. Only the redacted, one-line explanation from `Explain` is kept.</details>

5. Someone sets `OPENAI_BASE_URL=https://evil.example/v1` in the user's environment. Trace what happens when
   Earshot sends a meeting to OpenAI.
   <details><summary>Answer</summary>Earshot builds the OpenAI client with an explicit `Endpoint = https://api.openai.com/v1`
   and its own key, so the variable is not used. Even if an SDK still built another URL, the `Guard` handler sees
   every request and throws `GuardException` for any host outside the three allowed ones, any non-HTTPS scheme or
   any non-default port. The test `Environment_variables_cannot_send_the_key_elsewhere` covers it.</details>

6. An agent wrote `subject` and `tags` in the summary's front matter; the local model wrote all four fields.
   What does the app show, and what is the `Source`?
   <details><summary>Answer</summary>The agent's subject and tags, and the local people and summary (`Fill`
   takes local values only for the agent's empty fields). `Source` stays `"agent"`. If `Details.FromSummary` is
   off, only the local details are shown.</details>

7. What does "US$ 0.10 per hour" for Claude Opus 5.5 assume?
   <details><summary>Answer</summary>15,000 input tokens (transcript and instructions of a one-hour meeting) at
   US$ 4 per million and 2,000 output tokens (answer and reasoning) at US$ 20 per million:
   (60,000 + 40,000) / 1,000,000 = 0.10.</details>

8. Why is `details.lock` a file opened with `FileShare.None` and `DeleteOnClose`, and not a mutex?
   <details><summary>Answer</summary>The lock must be held across `await`s, which can resume on other threads,
   while a mutex is owned by the thread that took it. A file handle belongs to the process, and Windows closes it
   if the process dies, so a crash never leaves the lock taken; `DeleteOnClose` removes the file when it is
   released.</details>

9. Task detection with the local model takes `details.lock` for the final reading. Why not for the live checks too?
   <details><summary>Answer</summary>The final reading happens right when the meeting's details are written, so the
   two models would share the graphics card; it holds the turn only until its server is stopped. Live checks run for
   the whole meeting: holding the turn that long would make the previous meeting's details wait, and the
   transcription queue (which awaits them) behind them.</details>
