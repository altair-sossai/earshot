# Core: transcripts, the meeting library and the MCP server (`Output`)

[← Core: pipeline](core-pipeline.md) · [Modules](README.md) · [Home](../README.md) · Next: [Core: details →](core-details.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.Core/Output/`](../../../../src/Earshot.Core/Output/)

```
Output/
├── TranscriptWriter.cs     ← TranscriptMetadata, TranscriptImage; writes the .md/.txt transcript, its screenshots and audio links
├── TranscriptFormat.cs     ← the line formats and YAML quoting, shared by the writer and every reader
├── TranscriptFiles.cs      ← lists the .md/.txt files of a transcripts folder (recursive)
├── RecentTranscripts.cs    ← the newest transcripts by file time (tray "open last transcript", earshot status)
├── MeetingSummary.cs       ← "<name>.summary.md": the summary an AI agent writes next to a transcript
├── MeetingDetails.cs       ← DetailsSource, MeetingDetails, MeetingDetailsFile: subject/tags/people/summary of a meeting
├── TranscriptLibrary.cs    ← lists, searches (accent- and case-insensitive) and reads Earshot's transcripts
└── McpServer.cs            ← a Model Context Protocol server (JSON-RPC over stdio) with four read-only tools (seven with task detection on)
```

Pieces outside the folder that take part in the same feature:

| Piece | Role here |
|---|---|
| [`Core/Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Calls `TranscriptWriter.Write` after each meeting. See [Core: pipeline](core-pipeline.md). |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) | `SessionStore.AddScreenshot` reserves the transcript name with `ReserveBasePath`; `MoveAll` calls `RelinkAudio`. |
| [`Core/Configuration/FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs) | `Render`, `MakeUnique`, `SanitizeSegment`: the transcript's file name. See [Core: configuration](core-configuration.md). |
| [`Core/Audio/MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) | Writes `<name>.mp3` / `.me.mp3` / `.others.mp3` beside the transcript (`Export`) and finds them (`FilesOf`). See [Core: audio](core-audio.md). |
| [`Core/Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | Uses the markers, `TranscriptFiles`, `TranscriptLibrary.IsEarshotTranscript`, `MeetingSummary`, `MeetingDetailsFile`. See [Core: retention](core-retention.md). |
| [`Core/Details/`](../../../../src/Earshot.Core/Details/) | Writes `.details.json` through `MeetingDetailsFile.Write`; reads meetings through `TranscriptLibrary`. See [Core: details](core-details.md). |
| [`Cli/Commands/SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) | `earshot search` (highlighting) and `earshot mcp` (hosts `McpServer` on stdin/stdout; tells it whether `TaskDetection.Enabled`). |
| [`Core/TaskDetection/`](../../../../src/Earshot.Core/TaskDetection/) | `TaskStore` and `AgentHandoff.Describe` behind the task tools `list_tasks` and `get_task`; `live.md`, read by `live_transcript`. See [Task detection](core-task-detection.md). |
| [`Cli/Commands/RecordingsCommands.cs`](../../../../src/Earshot.Cli/Commands/RecordingsCommands.cs) | `earshot recordings export` (then `LinkAudioFiles`) and `recordings move`. |
| [`App/ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs), `HomeViewModel.cs`, `VoicesViewModel.cs` | The app's Meetings page and Home list/search through `TranscriptLibrary`. See [App: pages](app-pages.md). |
| [`skills/analyze-meeting/SKILL.md`](../../../../skills/analyze-meeting/SKILL.md) | The agent skill that writes `<name>.summary.md` with details front matter. See [Agent skill](agent-skill.md). |
| Tests | [`tests/Earshot.Tests/Output/`](../../../../tests/Earshot.Tests/Output/): `TranscriptWriterTests`, `TranscriptFormatTests`, `TranscriptLibraryTests` + `McpServerTests`, `TranscriptAudioTests`, `TranscriptFilesTests`; the task tools in [`tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs`](../../../../tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs). |

## What it is for

> 📖 **From scratch:** [Markdown and YAML front matter](../08-concepts/markdown-and-yaml-front-matter.md), [Text normalization and search](../08-concepts/text-normalization-and-search.md), [JSON-RPC and MCP](../08-concepts/json-rpc-and-mcp.md), [Atomic file writes](../08-concepts/atomic-file-writes.md).

Earshot's product is a **file**: one transcript per meeting, in a folder the user owns
(`Documents\Earshot\Transcripts` by default). That file has three audiences:

1. **People** open it in an editor or a Markdown viewer: it must read well, link its screenshots and its
   audio, and have a sensible name (`2026-12-05/1400-ms-teams-sprint-review.md`).
2. **AI agents** (the `analyze-meeting` skill, any assistant) read it: the header must be machine-readable
   (YAML front matter) and every spoken line must have a time and a speaker.
3. **Earshot itself** reads it back later: the meeting list in the app, `earshot search`, the MCP server,
   meeting details, and retention (which must know which files *Earshot* wrote, so it never deletes the
   user's own notes).

This module owns that file format from both sides: `TranscriptWriter` writes it, and `TranscriptFormat`
holds the patterns every reader uses, "so that what is written and what is read cannot drift apart"
(commit `715a315`). On top of the files, `TranscriptLibrary` is a tiny search engine (no index, it reads the
files each time), and `McpServer` exposes that library to AI agents.

```mermaid
flowchart LR
    ST["SessionTranscriber"] --> TW["TranscriptWriter.Write"]
    TW --> MD[("1400-ms-teams.md")]
    TW --> IMG[("1400-ms-teams/00-12-34.png")]
    TW --> MP3[("1400-ms-teams.mp3")]
    Agent["AI agent (skill)"] --> SUM[("1400-ms-teams.summary.md")]
    LLM["DetailsGenerator"] --> DJ[("1400-ms-teams.details.json")]
    MD --> Lib["TranscriptLibrary"]
    SUM --> Lib
    DJ --> Lib
    Lib --> Search["earshot search"]
    Lib --> App["App: Meetings, Home"]
    Lib --> MCP["McpServer (earshot mcp)"]
    MCP <-->|"JSON-RPC over stdio"| Client["Claude Code, Cursor..."]
```

## What a transcript looks like

A Markdown transcript, exactly as `RenderMarkdown` builds it (values *illustrative*):

```markdown
---
app: ms-teams
title: "Sprint Review"
start: 2026-12-05T14:00:00-03:00
end: 2026-12-05T14:42:10-03:00
duration: 00:42:10
language: pt
model: large-v3-q5_0
runtime: Cuda
audio: "C:\\Users\\you\\AppData\\Local\\Earshot\\recordings\\20261205-140000-ms-teams"
audio_files: ["1400-ms-teams-sprint-review.mp3"]
generator: Earshot 0.1.35
---

# Transcript 2026-12-05 14:00 (ms-teams): Sprint Review

Audio: [1400-ms-teams-sprint-review.mp3](1400-ms-teams-sprint-review.mp3)

**[00:00:05] Speaker 1:** Good morning. Can we start with the payments integration?

![Screenshot 00:00:09 - Sprint board | Microsoft Teams](1400-ms-teams-sprint-review/00-00-09.png)

**[00:00:11] Me:** Sure. The API needs to be ready by the end of January.
```

The same meeting as text (`Output.Format = Text`):

```
Transcript 2026-12-05 14:00 - 14:42 (ms-teams, pt, large-v3-q5_0): Sprint Review
Audio: C:\Users\you\AppData\Local\Earshot\recordings\20261205-140000-ms-teams
Audio files: 1400-ms-teams-sprint-review.mp3

[00:00:05] Speaker 1: Good morning. Can we start with the payments integration?
[00:00:09] Screenshot: 1400-ms-teams-sprint-review/00-00-09.png (Sprint board | Microsoft Teams)
[00:00:11] Me: Sure. The API needs to be ready by the end of January.

-- Generated by Earshot 0.1.35
```

Things to notice:

- The **marker** (`generator: Earshot <version>` inside the front matter, `-- Generated by Earshot <version>`
  as the last line of a text file) is how every reader recognizes an Earshot transcript.
- Times are **offsets from the start of the recording** (`[00:12:34]` = 12 min 34 s into `me.wav` and
  `others.wav`), not clock times. That is what lets the skill and `earshot transcribe --from` go back to the
  audio.
- Lines are written with `StringBuilder.AppendLine`, i.e. `Environment.NewLine` = **CRLF on Windows**. Every
  reader splits on `\n` and trims `\r`.
- Files are UTF-8 **without BOM** (`SafeFile.Utf8NoBom`): a BOM would put three invisible bytes before
  `---` and break front-matter detection in many tools.

## `TranscriptMetadata` and `TranscriptImage` (records)

[`TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs).

```csharp
public sealed record TranscriptMetadata(
    string App,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Language,
    string Model,
    string? Runtime,
    string? Audio = null,
    IReadOnlyList<string>? AudioFiles = null,
    string? Title = null);

public sealed record TranscriptImage(TimeSpan Offset, string Source, string? Window);
```

`TranscriptMetadata` is everything the header says. `Audio` is the session folder (only when
`Audio.KeepAudio`); `AudioFiles` the names of the files saved next to the transcript, filled in by `Write`
itself once it knows them. `TranscriptImage.Source` means two things depending on the stage: the image file
to copy (input of `Write`), then the relative link to render (input of `RenderMarkdown`). Records with
`with` make that change cheap: `image with { Source = ... }`.

## `TranscriptWriter` (static class)

Constants: `MarkdownMarker = "generator: Earshot"`, `TextMarker = "Generated by Earshot"`. Retention, the
library and the details read these.

### `Write`: from segments to a file

```csharp
public static string Write(
    OutputOptions output,
    TranscriptMetadata metadata,
    IReadOnlyList<TranscriptSegment> segments,
    IReadOnlyList<TranscriptImage>? images = null,
    string? basePath = null,
    Func<string, IReadOnlyList<string>>? writeAudio = null)
{
    var extension = output.Format == OutputFormat.Markdown ? ".md" : ".txt";
    var path = basePath is null
        ? UniqueBase(BasePath(output, metadata.App, metadata.Start, metadata.Title)) + extension
        : FileNameTemplate.MakeUnique(basePath, extension);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var links = CopyImages(path, images ?? []);
    if (writeAudio is not null)
    {
        var audio = writeAudio(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path)));
        if (audio.Count > 0)
        {
            metadata = metadata with { AudioFiles = audio.Select(f => Path.GetFileName(f)).ToList() };
        }
    }

    var content = output.Format == OutputFormat.Markdown ? RenderMarkdown(metadata, segments, links) : RenderText(metadata, segments, links);
    File.WriteAllText(path, content, SafeFile.Utf8NoBom);
    return path;
}
```

Line by line:

1. The extension follows `Output.Format`.
2. **The path.** Two cases:
   - No `basePath` (no screenshot was taken): render the file-name template, then `UniqueBase` adds `-2`,
     `-3`... until neither `name.md`, `name.txt` nor a folder `name` exists. The folder check matters: a
     folder with that name may be another meeting's screenshots.
   - A `basePath` reserved during recording (the first screenshot called `ReserveBasePath`, which created the
     folder `name/` for the images): only the file needs to be unique (`MakeUnique`), the folder is ours.
3. `CopyImages` puts the screenshots in the folder named after the transcript and returns the links.
4. `writeAudio` (from `SessionTranscriber`) exports the meeting's audio with the **final** name (so
   `1400-teams-2.md` gets `1400-teams-2.mp3`), and the file names go into the metadata.
5. Render and write. `Write` uses `File.WriteAllText` directly (not the temp-file-and-move used for
   `session.json`); the session is only marked `Done` after this returns, so a crash here re-transcribes the
   meeting on the next start.

### The file name: `BasePath` and `FileNameTemplate`

```csharp
private static string BasePath(OutputOptions output, string app, DateTimeOffset start, string? title) =>
    Path.Combine(
        output.ExpandedTranscriptsDir,
        FileNameTemplate.Render(output.FileNameTemplate, start, FileNameTemplate.SanitizeSegment(app), title));
```

`FileNameTemplate.Render` (in [Core: configuration](core-configuration.md)) turns
`{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` into `2026-12-05\1400-ms-teams-sprint-review`:

- `{title}` becomes `MeetingTitle.Slug(title)` (lowercase ASCII, accents dropped, other characters → `-`).
  When there is no title, the regex `[-_ .]?\{title\}` removes the token **and the separator before it**,
  so the name is `1400-ms-teams`, not `1400-ms-teams-` (commit `1a876cd`).
- `{date}` / `{time}` take any .NET format (`yyyy-MM-dd`, `HHmm` by default), with the invariant culture.
- The result is split on `/` and `\`; each segment goes through `SanitizeSegment` (invalid file-name
  characters and control characters → `_`, trailing dots trimmed, `.` and `..` → `_`), so **no template can
  escape the transcripts folder**.
- An unknown token throws `FormatException`; `ConfigValidator` renders the template once at validation, so a
  bad template is rejected before it is ever used.

`FileNameTemplate.MakeUnique(basePath, extension)` tries `base.ext`, `base-2.ext`, `base-3.ext`...: a
transcript is **never overwritten** (test `TranscriptWriterTests.Write_uses_template_and_never_overwrites`).

### `ReserveBasePath` and `ImagesDirectory`

```csharp
public static string ReserveBasePath(OutputOptions output, string app, DateTimeOffset start, string? title = null)
{
    var basePath = UniqueBase(BasePath(output, app, start, title));
    Directory.CreateDirectory(basePath);
    return basePath;
}
```

Called by `SessionStore.AddScreenshot` at the first screenshot of a meeting (commit `98a8412`: screenshots
are saved straight to the transcripts folder instead of being copied at the end). Creating the folder *is*
the reservation: the next `UniqueBase` sees it and picks another name. The title known at that moment is
used; if the meeting's name is learned later, the transcript keeps the reserved name.

`ImagesDirectory(transcriptPath)` is the transcript path without its extension: `1400-teams.md` →
`1400-teams/`.

### `CopyImages`

For each screenshot that still exists, ordered by time: if it already lives in the images folder (saved
there while recording), just link it; otherwise (sessions of 0.1.10) copy it there with a unique name. Links
are relative and use `/`: `1400-teams/00-12-34.png`, so the transcript folder can be moved or synced as a
whole.

### `RenderMarkdown`

Builds the front matter line by line with `CultureInfo.InvariantCulture` (so a Portuguese Windows never
writes `14,5` or localized month names):

| Line | Written when | Value |
|---|---|---|
| `app:` | always | `YamlQuote(App)` |
| `title:` | title known | `YamlQuote(Title)` |
| `start:`, `end:` | always | `yyyy-MM-ddTHH:mm:sszzz` (ISO 8601 with offset) |
| `duration:` | always | `FormatTime(End - Start)` |
| `language:`, `model:` | always | quoted when needed |
| `runtime:` | known | e.g. `Cuda` |
| `audio:` | `KeepAudio` | the session folder |
| `audio_files:` | audio saved | a YAML flow list `["a.mp3", "a.me.mp3"]` |
| `generator: Earshot <version>` | always | the marker |

Then the heading `# Transcript <start> (<app>)[: <title>]`, the audio link line, `_No speech detected._`
when there are no segments, and the body from `Interleave`: each speech line as
`**[hh:mm:ss] Speaker:** text`, each screenshot as `![Screenshot hh:mm:ss - Window](link)`, each followed by
an empty line (a Markdown paragraph break).

### `Interleave`: where screenshots go

```csharp
private static IEnumerable<(TranscriptSegment? Segment, TranscriptImage? Image)> Interleave(
    IReadOnlyList<TranscriptSegment> segments, IReadOnlyList<TranscriptImage>? images)
{
    var pending = new Queue<TranscriptImage>((images ?? []).OrderBy(i => i.Offset));
    for (var i = 0; i <= segments.Count; i++)
    {
        var before = i < segments.Count ? segments[i].Start : TimeSpan.MaxValue;
        while (pending.TryPeek(out var image) && image.Offset < before)
        {
            pending.Dequeue();
            yield return (null, image);
        }

        if (i < segments.Count)
        {
            yield return (segments[i], null);
        }
    }
}
```

A merge of two sorted lists: a screenshot comes **before the first segment that starts after it**; one taken
exactly when a segment starts comes after that segment (`<`, not `<=`); those after the last segment come at
the end (`i == segments.Count` uses `TimeSpan.MaxValue`). Commit `88c79ec` made both formats use this one
iterator. Test: `Screenshots_come_before_the_first_line_spoken_after_them_in_both_formats`.

### `RenderText`

First line `Transcript <start> - <end HH:mm> (<app>, <language>, <model>)[: <title>]`, optional `Audio:` and
`Audio files:` lines, a blank line, `(no speech detected)` when empty, one line per segment
(`[hh:mm:ss] Speaker: text`) or screenshot (`[hh:mm:ss] Screenshot: link (Window)`), a blank line and
`-- Generated by Earshot <version>`.

### Small helpers

| Method | What it does |
|---|---|
| `FormatTime(time)` | `hh:mm:ss` with hours past 24 (`25:01:01`), negative → `00:00:00`; `(int)TotalHours` + `\:mm\:ss`. |
| `TryParseTime(text, out time)` | `754`, `12:34` or `1:02:34`; only the last part may have decimals; minutes and seconds below 60. Used by `earshot transcribe --from/--to`. |
| `RelinkAudio(transcript, old, new)` | After `recordings move`: replaces `audio: <old>` / `Audio: <old>` with the new folder (exact string replace). |
| `LinkAudioFiles(transcript, files)` | After `recordings export`: inserts `audio_files:` before the marker and the `Audio:` link after the heading (Markdown), or `Audio files:` after the header (text). Returns false for a file that is not Earshot's or already has audio files. Keeps the file's line endings. |
| `UnlinkAudioFiles(transcript)` | Before the retention deletes the audio of a transcript that stays: removes those same lines, and nothing else. Keeps the line endings and the file's date. |
| `MarkdownAlt(image)` | `Screenshot hh:mm:ss - Window`, window on one line, `\`, `[`, `]` escaped (they would end the alt text). |
| `MarkdownLink(link)` | Plain link, or `<link>` (CommonMark angle brackets) when it has spaces or parentheses, with `<`/`>` percent-encoded. |
| `OneLine(text)` | Collapses all whitespace (including newlines in window titles) to single spaces. |

## `TranscriptFormat` (internal static partial class)

[`TranscriptFormat.cs`](../../../../src/Earshot.Core/Output/TranscriptFormat.cs). The patterns, in one
place:

```csharp
[GeneratedRegex(@"^\*\*\[(\d{2,}:\d{2}:\d{2})\] (.+?):\*\* (.*)$")]
internal static partial Regex MarkdownLine();

[GeneratedRegex(@"^\[(\d{2,}:\d{2}:\d{2})\] (?!Screenshot:)(.+?): (.*)$")]
internal static partial Regex TextLine();

[GeneratedRegex(@"^!\[Screenshot (\d{2,}:\d{2}:\d{2})(?: - (.*))?\]\(.*\)$")]
internal static partial Regex MarkdownScreenshot();

[GeneratedRegex(@"^Transcript (?<start>\d{4}-\d{2}-\d{2} \d{2}:\d{2}) - (?<end>\d{2}:\d{2}) \((?<app>.+?), (?<language>[^,]+), [^)]*\)(?:: (?<title>.+))?$")]
internal static partial Regex TextHeader();
```

- `[GeneratedRegex]` makes the compiler generate the matching code at build time (fast, trimming-safe:
  Earshot is published trimmed).
- `\d{2,}` for hours: a meeting may last 100 hours in theory.
- `(.+?):` is **lazy**, so the speaker ends at the first `:` followed by the rest of the pattern; a speaker
  label like `Me / Speaker 1` works, and a colon inside the *text* stays in the text.
- `(?!Screenshot:)` is a negative look-ahead: in a text transcript a screenshot line has the same shape as a
  speech line with speaker "Screenshot", so it is excluded explicitly.

`TryParseLine(line, out time, out speaker, out text)` tries Markdown then text. `YamlQuote` writes a value
plain when it is only letters, digits, `-`, `_`, `.`; otherwise in double quotes with `\` and `"` escaped.
`YamlUnquote` reverses exactly that. (They are not a general YAML implementation: see
[Markdown and YAML front matter](../08-concepts/markdown-and-yaml-front-matter.md) for what that means.)

## `TranscriptFiles` and `RecentTranscripts`

[`TranscriptFiles.cs`](../../../../src/Earshot.Core/Output/TranscriptFiles.cs) (internal) lists `.md` and
`.txt` files in every subfolder. Commit `62ef4aa` made it the single lister, "each caller keeping its own
error handling":

- `Enumerate(root, skipInaccessible: false)`: plain recursive enumeration; an unreadable folder throws (the
  library catches it and shows nothing rather than a partial list).
- `Enumerate(root, skipInaccessible: true)`: `EnumerationOptions { RecurseSubdirectories = true,
  IgnoreInaccessible = true }`; .NET's `EnumerationOptions` also skips hidden and system files by default.
  Retention uses this one (test `Only_the_retention_skips_hidden_files`).
- `Meetings(root)`: without the `.summary.md` files.

Files are enumerated **lazily**, so the exception (if any) comes while iterating, inside the caller's `try`.

[`RecentTranscripts.cs`](../../../../src/Earshot.Core/Output/RecentTranscripts.cs): `List(dir, count)` sorts by
`LastWriteTimeUtc`, newest first; `Latest(dir)` gives one path. It does not check the marker (it is for "open
the last transcript", a cheap operation).

## `MeetingSummary`

[`MeetingSummary.cs`](../../../../src/Earshot.Core/Output/MeetingSummary.cs). `1400-teams.md` →
`1400-teams.summary.md` (`PathOf`), and `IsSummary(path)`. Earshot never writes a summary; the
`analyze-meeting` skill does. Earshot treats it as part of the meeting: it is not listed as a transcript, it
is searched with it, read by `read_meeting`, and deleted with it by retention.

## `DetailsSource`, `MeetingDetails`, `MeetingDetailsFile`

[`MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs). Commit `9def4d5`: "Each meeting
can have details that make it easy to find weeks later".

`DetailsSource`: `"agent"` (front matter of the agent's summary), `"local"` (a model on this computer), or a
provider id (`anthropic`, `openai`, `google`); `IsApi(source)`.

`MeetingDetails(Subject, Tags, People, Summary, Source, Model, CreatedAt)`:

| Member | What it does |
|---|---|
| `IsEmpty` | No subject, tags, people or summary. |
| `Text` | All values joined by new lines, for the search haystack. |
| `Fill(other)` | Keeps this one's values and takes `other`'s for what is missing. |
| `Clean(...)` | Collapses whitespace, drops empty and repeated values (compared with `TranscriptLibrary.Normalize`, so `Ana` and `ána` are one), trims `#`, quotes, and caps lengths: subject 120, summary 600, 8 tags, 12 people, 40 characters each. A value that is too long is cut at the last space and gets `…` ("models can ramble"). |

`MeetingDetailsFile`:

- `PathOf(transcript)` → `<name>.details.json`; `IsDetails(path)`.
- `Load(transcript, summary, fromSummary, local)`: the agent's details filled by the local file's. **The
  agent wins** (it read the whole meeting with the user's context).
- `Read(transcript)`: deserializes the snake_case JSON and cleans it. The stored `source` is trusted only if
  it is 1–40 ASCII letters/digits and not `agent` (a hand-edited file cannot pretend to be the agent's);
  otherwise it is `local`.
- `Write(transcript, details)`: through `SafeFile.WriteAllTextAtomic`; `source` omitted for local details.
- `FromSummary(summaryPath)`: reads the first 60 lines and parses the front matter; `CreatedAt` = the
  summary's write time.
- `ParseFrontMatter(lines)`: a small line-based YAML reader. It accepts `key: value`, flow lists
  `[a, "b, c", 'd']` (commas inside quotes kept, by `SplitFlow`), block lists (`key:` then `- item` lines),
  double-quoted scalars with `\"`, `\\`, `\n` escapes, single-quoted with `''`, and plain scalars with a
  trailing ` # comment` removed. Synonyms: `subject`/`title`, `tags`/`keywords`, `people`/`participants`,
  `summary`/`abstract`. A front matter that never closes is not front matter (null).
- `Describe(details)`: `Subject · tag, tag` for the CLI.

Generation of these details (local model or API) is in [Core: details](core-details.md).

## `TranscriptLibrary` (static partial class)

[`TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs). "Lists, searches and reads
the transcripts Earshot wrote (files without Earshot's header are left out), for `earshot search` and the MCP
server. Matching ignores case and accents."

### Records

| Record | Fields |
|---|---|
| `MeetingEntry` | `Path, App, Title, Start, Duration, Language, SummaryPath, Details` |
| `MatchedLine` | `Time, Speaker, Text, FromSummary` (time and speaker null for summary lines) |
| `SearchHit` | `Meeting, Lines` (the best ones), `TotalMatches` (all matching lines) |
| `MeetingFilter` | `Since, Until, App, Limit = 20, AgentDetails = true, LocalDetails = true` |
| `TranscriptHeader` (private `readonly record struct`) | `App, Title, Start, Duration, Language` |

### Reading one file: `Entry`, `TryParseMarkdownHeader`, `TryParseTextHeader`

`Entry(file, filter)` reads **only the first 30 lines** (`File.ReadLines(...).Take(30)`, which stops reading
the file there), finds the summary next to it, then:

```csharp
var parsed = head.Length > 0 && head[0] == "---"
    ? TryParseMarkdownHeader(file, head, out var header)
    : TryParseTextHeader(file, head, out header);
```

`TryParseMarkdownHeader` finds the closing `---`, requires a line starting with `generator: Earshot`
**inside** the front matter, splits each line on the first `:`, unquotes values, and reads `start` (falling
back to the file's time), `duration` (else unknown), `app`, `title`, `language`. `GroupBy(...).First()` keeps
the first of duplicate keys instead of throwing.

`TryParseTextHeader` matches the first line with `TextHeader()` **and** requires `Generated by Earshot` in one
of the last 3 lines. The end time has only `HH:mm`; a meeting that crossed midnight (end earlier than start)
gets the next day.

`IsEarshotTranscript(file)` applies the same two rules. Commit `4b647a6` made retention use it, so a note
that merely *mentions* `generator: Earshot` in its text is never taken for a transcript (test
`RetentionTests.Notes_that_only_mention_the_marker_are_not_transcripts`).

### `Meetings`, `List`, `WithoutDetails`, `Describe`, `Read`

`Meetings(dir, filter)` enumerates `TranscriptFiles.Meetings`, builds entries, filters by `Since` / `Until`
(on the meeting's start) and by `App` (normalized substring of the app **or** the title), and orders newest
first. It is lazy: `List` takes `Math.Max(1, filter.Limit)`.

`WithoutDetails(dir, agentDetails, since, again)`: transcripts without details, **oldest first** (as recorded),
for `earshot details run` and the app's "older meetings" button.

`Describe(path)`: one meeting's entry without details (used by the details prompt).

`Read(dir, path)` is the security-relevant one, because the MCP server passes it a path chosen by an agent:

```csharp
public static (MeetingEntry Meeting, string Transcript, string? Summary)? Read(string transcriptsDir, string path)
{
    var root = System.IO.Path.GetFullPath(transcriptsDir);
    var full = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(path) ? path : System.IO.Path.Combine(root, path));
    var inside = full.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    if (!inside || MeetingSummary.IsSummary(full) || Entry(new FileInfo(full), new MeetingFilter()) is not { } meeting)
    {
        return null;
    }

    var text = ReadAll(full);
    return text is null ? null : (meeting, text, meeting.SummaryPath is null ? null : ReadAll(meeting.SummaryPath));
}
```

- `GetFullPath` resolves `..` and `.` **before** the check, so `transcripts\..\..\Windows\win.ini` becomes
  `C:\Windows\win.ini` and fails it.
- The root gets a trailing separator before `StartsWith`, so `C:\T\transcripts-old\x.md` is not "inside"
  `C:\T\transcripts`.
- Even inside the folder, the file must be an **Earshot transcript** (`Entry` returns null otherwise), so
  the user's private notes in the same folder are never served.
- Test: `TranscriptLibraryTests.Reads_only_transcripts_inside_the_folder` and
  `McpServerTests.Reports_errors_without_stopping` (asks for `C:\Windows\win.ini`).

### `Search`

```csharp
public static IReadOnlyList<SearchHit> Search(string transcriptsDir, string query, MeetingFilter filter, int linesPerMeeting = 5)
{
    var terms = Terms(query);
    if (terms.Count == 0)
    {
        return [];
    }

    var hits = new List<SearchHit>();
    foreach (var meeting in Meetings(transcriptsDir, filter))
    {
        var text = ReadAll(meeting.Path);
        var summary = meeting.SummaryPath is null ? null : ReadAll(meeting.SummaryPath);
        if (text is null)
        {
            continue;
        }

        var haystack = Normalize(string.Join('\n', meeting.App, meeting.Title, meeting.Details?.Text, text, summary));
        if (!terms.All(t => haystack.Contains(t, StringComparison.Ordinal)))
        {
            continue;
        }

        var lines = Lines(text, fromSummary: false).Concat(summary is null ? [] : Lines(WithoutFrontMatter(summary), fromSummary: true))
            .Select((line, order) => (line, order, score: terms.Count(t => Normalize(line.Text).Contains(t, StringComparison.Ordinal))))
            .Where(x => x.score > 0)
            .ToList();
        var best = lines
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.order)
            .Take(Math.Max(0, linesPerMeeting))
            .OrderBy(x => x.order)
            .Select(x => x.line)
            .ToList();
        hits.Add(new SearchHit(meeting, best, lines.Count));
        if (hits.Count >= Math.Max(1, filter.Limit))
        {
            break;
        }
    }

    return hits;
}
```

1. `Terms(query)`: the regex `"([^"]+)"|\S+` takes `"quoted phrases"` whole and other words one by one; each
   is normalized; empties and duplicates are dropped. `deploy "Nota Fiscal"` → `["deploy", "nota fiscal"]`.
2. For each meeting, newest first: read the transcript and its summary.
3. **Meeting match = AND**: the normalized haystack (app, title, details, transcript, summary) must contain
   every term. `Contains` with `StringComparison.Ordinal` is enough because both sides are already folded.
4. **Line ranking**: every speech line of the transcript and every non-empty line of the summary (front
   matter removed) gets a score = how many terms it contains. The best `linesPerMeeting` lines are taken by
   score (ties: earlier first), then put back in reading order.
5. `TotalMatches` counts every line with at least one term.
6. Stop after `Limit` meetings.

There is **no index**: each search reads the files. That is a few dozen files with transcripts
deleted after 30 days, and more each month on a new install, which keeps them forever; the early `break` keeps common
queries fast.

### `Normalize`: accent and case folding

```csharp
public static string Normalize(string? text)
{
    if (string.IsNullOrEmpty(text))
    {
        return "";
    }

    var builder = new StringBuilder(text.Length);
    var space = false;
    foreach (var c in text.Normalize(NormalizationForm.FormD))
    {
        if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
        {
            continue;
        }

        if (char.IsWhiteSpace(c))
        {
            space = true;
            continue;
        }

        if (space && builder.Length > 0)
        {
            builder.Append(' ');
        }

        space = false;
        builder.Append(char.ToLowerInvariant(c));
    }

    return builder.ToString().Normalize(NormalizationForm.FormC);
}
```

`FormD` decomposes `ã` into `a` + a combining tilde; combining marks (`NonSpacingMark`) are dropped; letters
are lowercased with the invariant culture; any run of whitespace (spaces, tabs, new lines) becomes one space,
leading and trailing whitespace disappears. `"Reunião  de\nAlinhamento"` → `"reuniao de alinhamento"`. Full
explanation and pitfalls: [Text normalization and search](../08-concepts/text-normalization-and-search.md).

### `ParseWhen`

Dates typed by a person or an agent: `today` / `hoje`, `yesterday` / `ontem`, `12h`, `7d`, `2w`, `3m`
(**months**), `1y`, `2026-12-01` (start of that day, or its last tick with `endOfDay`), `2026-12-01 14:00`,
or anything `DateTimeOffset.TryParse` understands with the invariant culture. Null when not understood.
`until` uses `endOfDay: true`, so `until: 2026-12-01` includes that whole day. Tests:
`Understands_dates_and_periods` (theory) and `Rejects_what_is_not_a_date` (`"last tuesday"`).

### `Lines`, `WithoutFrontMatter`, `ReadAll`

`Lines(text, fromSummary)` yields transcript lines parsed by `TranscriptFormat.TryParseLine`; in a summary,
every other non-empty line (except `---`) is a line too. `WithoutFrontMatter` drops the agent's details
header (so a search for a tag shows real summary lines, not the YAML). `ReadAll` returns null on I/O or
access errors.

## `McpServer`

[`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs). "A Model Context Protocol server
(JSON-RPC over stdio, one message per line) that lets AI agents list, search and read the user's meeting
transcripts and see whether Earshot is recording. Read-only, local, and limited to the transcripts folder. With
task detection on, also the live transcript of the meeting being recorded and the tasks found in meetings."
Added by commit `3b30f8a`. Read [JSON-RPC and MCP](../08-concepts/json-rpc-and-mcp.md) first.

### Who runs it

`earshot mcp` (`McpCommand` in [`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs)).
The agent (Claude Code, Cursor...) starts `earshot.exe mcp` as a child process and talks to it through its
standard input and output:

```csharp
// stdout carries the protocol only: nothing else may be written to it.
var store = new ConfigStore();
var server = new McpServer(
    () => store.Load().Output.ExpandedTranscriptsDir,
    () => StatusFile.Read(),
    tasksEnabled: () => store.Load().TaskDetection.Enabled);
using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
await server.RunAsync(input, output, cancellationToken);
```

- The transcripts folder is a **function**, called at each request, so a configuration change applies
  without restarting the agent's server.
- The status comes from `status.json` (written by the recorder, another process).
- UTF-8 without BOM in both directions; `NewLine = "\n"` because the protocol is one JSON message per line.
- When stdin is **not** redirected (a person typed `earshot mcp` in a terminal), it prints how to connect it:
  `earshot connect claude` or `codex`, and for other tools the MCP JSON entry with the real executable path. Then it exits.

The constructor takes `transcriptsDir`, an optional `status` function, an optional `now` function (tests
fix the time) and an optional `tasksEnabled` function (`null` = off). Like the folder, `TaskDetection.Enabled` is
read from the file at each request.

### `RunAsync`: the transport

```csharp
public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
{
    while (!cancellationToken.IsCancellationRequested && await input.ReadLineAsync(cancellationToken) is { } line)
    {
        if (line.Trim().Length == 0)
        {
            continue;
        }

        if (Handle(line) is { } response)
        {
            await output.WriteLineAsync(response.AsMemory(), cancellationToken);
            await output.FlushAsync(cancellationToken);
        }
    }
}
```

Read a line, answer it, **flush** (the client is waiting on the pipe; without a flush the answer would sit in
the buffer). The loop ends when stdin closes (`ReadLineAsync` returns null): the agent closed the server.
Requests are handled one at a time, in order.

### `Handle`: one JSON-RPC message

```csharp
public string? Handle(string message)
{
    JsonNode? request;
    try
    {
        request = JsonNode.Parse(message);
    }
    catch (JsonException)
    {
        return Error(null, -32700, "Parse error");
    }

    if (request is not JsonObject call)
    {
        return Error(null, -32600, "Invalid request");
    }

    if (call["method"] is not JsonValue methodValue || !methodValue.TryGetValue<string>(out var method))
    {
        return Error(call["id"], -32600, "Invalid request");
    }

    var id = call["id"];
    var parameters = call["params"] as JsonObject;
    if (id is null)
    {
        return null; // notifications/initialized, notifications/cancelled...
    }

    try
    {
        return method switch
        {
            "initialize" => Result(id, Initialize(parameters)),
            "ping" => Result(id, new JsonObject()),
            "tools/list" => Result(id, new JsonObject { ["tools"] = Tools(TasksEnabled) }),
            "tools/call" => Result(id, CallTool(parameters)),
            _ => Error(id, -32601, $"Method not found: {method}"),
        };
    }
    catch (ArgumentException ex)
    {
        return Error(id, -32602, ex.Message);
    }
}
```

| Step | JSON-RPC rule |
|---|---|
| Not JSON | `-32700 Parse error`, `id: null`. |
| Not an object (e.g. an array, a batch) | `-32600 Invalid request`. Batches are not supported (the 2025-06-18 MCP revision dropped them). |
| No string `method` | `-32600`, echoing the id. |
| No `id` | A **notification**: no answer at all (`notifications/initialized`, `notifications/cancelled`). |
| Known method | `Result(id, ...)` with the id copied (`DeepClone`: a `JsonNode` can have only one parent). |
| Unknown method | `-32601 Method not found`. |
| `ArgumentException` (missing or unknown tool name) | `-32602 Invalid params`. |

`JsonNode` (System.Text.Json's DOM) is used instead of typed classes because messages are small and their
shape varies by method.

### `Initialize`

Answers with the protocol version (the client's, if it is one of `2024-11-05`, `2025-03-26`, `2025-06-18`;
otherwise the latest), `capabilities.tools.listChanged = false` (the server never announces a change, although
the task tools come and go with `TaskDetection.Enabled`), `serverInfo`
(`earshot`, version) and **`instructions`**: a short text the client gives the model, explaining the three
tools, the labels (`Me`, `Others`, `Speaker N`, known names) and that "names and numbers can be misheard".

### `Tools`: the four tools, and three for task detection

| Tool | Arguments | Result (`structuredContent`) |
|---|---|---|
| `search_meetings` | `query` (required), `since`, `until`, `app`, `limit` (default 10), `lines` (default 5) | `{ query, results: [ meeting + total_matching_lines + lines: [{ time, speaker, text, source }] ] }` |
| `list_meetings` | `since`, `until`, `app`, `limit` (default 20) | `{ meetings: [ meeting ] }` |
| `read_meeting` | `path` (required) | Two text contents: the whole transcript, then `Summary (<file>):` + the summary. |
| `recording_status` | — | `{ running, state, recording_app, recording_minutes, paused_until, waiting_for_transcription, transcribing, failed_transcriptions, last_transcript }` |
| `live_transcript` | `minutes` (default: the whole meeting so far) | Text only: the time-stamped lines of `live.md`. |
| `list_tasks` | `meeting` (`current`, or a transcript path; default: the latest meetings), `limit` (default 5) | `{ meetings: [ { meeting, start, transcript, live, tasks: [ { id, title, time, requested_by, project, state } ] } ] }` |
| `get_task` | `id` (required) | Text only: the task (`AgentHandoff.Describe`) and the meeting lines around it. |

The last three are listed, and answered, **only while `tasksEnabled()` is true** (task detection on). Otherwise
`tools/list` gives the first four and a call to a task tool is an unknown tool (`-32602`; test
`Lists_the_task_tools_only_while_detection_is_on`). See [The task tools](#the-task-tools) below.

A "meeting" object (`Meeting(m)`) has `path`, `start`, `app`, `title`, `duration_minutes`, `language`,
`summary_path`, `subject`, `tags`, `people`, `about`. Each tool's `inputSchema` is a JSON Schema with
`additionalProperties: false` and integer `minimum: 1`; each has `annotations: { readOnlyHint: true,
openWorldHint: false }` so clients know it changes nothing and touches nothing outside.

### `CallTool` and the two kinds of errors

```csharp
private JsonObject CallTool(JsonObject? parameters)
{
    var name = parameters?["name"]?.GetValue<string>() ?? throw new ArgumentException("Missing tool name.");
    var args = parameters["arguments"] as JsonObject ?? [];
    try
    {
        return name switch
        {
            "search_meetings" => Content(Search(args)),
            "list_meetings" => Content(List(args)),
            "read_meeting" => ReadMeeting(args),
            "recording_status" => Content(Status()),
            "live_transcript" when TasksEnabled => LiveTranscript(args),
            "list_tasks" when TasksEnabled => Content(ListTasks(args)),
            "get_task" when TasksEnabled => GetTask(args),
            _ => throw new ArgumentException($"Unknown tool: {name}"),
        };
    }
    catch (ToolException ex)
    {
        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ex.Message }),
            ["isError"] = true,
        };
    }
}
```

MCP distinguishes **protocol errors** (the request itself is wrong: unknown tool → JSON-RPC error `-32602`)
from **tool errors** (the tool ran but failed: bad date, path not found → a normal result with
`isError: true` and a message the *model* can read and act on, e.g. "Use list_meetings or search_meetings
for paths"). The private `ToolException` marks the second kind.

`Content(data)` returns both a text block (the JSON as a string, for clients that only read text) and
`structuredContent` (the same object, for clients of the 2025-06-18 revision).

### Arguments and limits

| Helper | Rule |
|---|---|
| `String(args, name)` | A JSON string, trimmed; empty → null. |
| `Integer(args, name)` | An integer, or a whole-valued number (`5.0`); anything else → null (default used). |
| `Filter(args, default)` | `since` (start of day), `until` (end of day) through `ParseWhen` (an unknown format is a tool error), `app`, `limit` clamped to **1–200**. |
| `lines` | `?? 5`; negative values give no lines. |

### `Status`

Reads the snapshot; if there is none or it is stale (older than 5 s), `{ "running": false }`. Otherwise the
state, the app and minutes only while `Recording`, the pause end, queue length, whether something is being
transcribed, the number of failed meetings and the last transcript path. No transcript text, like the status
file itself.

### The task tools

They read what [task detection](core-task-detection.md) writes. `Running()` is the status snapshot when it is not
stale; the meeting being recorded is `Running()` with `State == Recording`, whose `Tasks` (a
`TaskDetectionStatus`) gives the paths of its `tasks.json` and `live.md`.

| Tool | How it answers |
|---|---|
| `live_transcript` | Reads `Tasks.LiveTranscript` (the `live.md` in the recording folder). With `minutes`, keeps the heading line and the lines at most that many minutes before the last one (times read by `TranscriptFormat.TryParseLine` and `TranscriptWriter.TryParseTime`). Nothing recorded, or no file: tool error "No meeting is being recorded and transcribed live right now." |
| `list_tasks` | No `meeting`: `TaskStore.All(transcriptsDir, current)`, the current meeting first, then the `*.tasks.json` newest first, `limit` clamped to **1–50**. `current`: the meeting being recorded, or a tool error. A path: `TaskStore.PathOf` of a transcript `TranscriptLibrary.Read` accepts (inside the folder, with the marker), or a tool error. `live` is `true` until the file's `State` is `Done`; `state` is `new`, `sent` or `dismissed`. |
| `get_task` | `TaskStore.FindTask` searches the same files, newest first; an unknown id is a tool error ("Use list_tasks for ids."). The text is `AgentHandoff.Describe` (title, meeting, time, who asked, project, folder, state, description, quote, open questions), then "The meeting around it:" and the lines from 2 minutes before the task to 1 minute after. Those lines come from the transcript when it is inside the transcripts folder; otherwise from `live.md`, and **only** for a task of the meeting still going on (`State` not `Done`), never for an older one. |

The task tools go one step past "limited to the transcripts folder": `live.md` and the current `tasks.json` are in
the recording folder. Their paths come from `status.json`, written by the recorder, never from the agent.

> 🧪 **Try it.** Talk to the server by hand, on an empty data folder (nothing of yours is read):
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-mcp-try"
> $exe = "$env:LOCALAPPDATA\Programs\Earshot\earshot.exe"   # adjust if installed elsewhere
> @(
>   '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}'
>   '{"jsonrpc":"2.0","method":"notifications/initialized"}'
>   '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
>   '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list_meetings","arguments":{}}}'
> ) | & $exe mcp
> Remove-Item Env:EARSHOT_HOME
> ```
> Three answers come back (the notification gets none). The list is empty: the folder has no transcripts.

## CLI: `earshot search` (`SearchCommand`)

[`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs). Builds the query (an argument
with a space is re-quoted, so `earshot search "nota fiscal"` stays a phrase), validates `--since` / `--until`
with `ParseWhen`, calls `TranscriptLibrary.Search` with `--limit` (10) and `--lines` (3), and prints each hit:
start, app, title, duration, number of matching lines, path, details, and the best lines.

- `Excerpt(text, terms, 160)`: for long lines, about 160 characters around the first match, with `…`.
- `Highlight(text, terms)`: marks the terms in yellow **in the original text**, accents and all. It folds the
  text character by character (`Normalize(c.ToString())` gives 0 or 1 character), so positions in the folded
  string are positions in the original, then escapes Spectre markup (`[` → `[[`) around the marked runs.

## What if...?

| Situation | What happens |
|---|---|
| Two meetings start in the same minute in the same app | The second transcript is `...-2.md`; nothing is overwritten. |
| The template has no `{title}` and the meeting has a name | The name is still in the front matter (`title:`) and the heading. |
| A window title contains a newline or brackets | `OneLine` and the alt-text escaping keep the Markdown valid. |
| A screenshot was deleted before the end of the meeting | It is skipped (`File.Exists`). |
| The transcripts folder holds the user's own `.md` notes | They are never listed, searched, served by MCP or deleted (no marker). |
| A note *mentions* `generator: Earshot` in its text | Still not a transcript: the marker must be inside a front matter that starts on line 1. |
| A transcript's `start:` was edited away | The file's last-write time is used. |
| A text transcript crosses midnight | Its end gets the next day, so the duration stays positive. |
| An agent asks `read_meeting` for `C:\Windows\win.ini` or `..\..\x` | Tool error ("No Earshot transcript at ..."), the server keeps running. |
| An agent sends a date like "last tuesday" | Tool error explaining the accepted formats. |
| An agent asks for `limit: 10000` | Clamped to 200. |
| An agent sends an unknown method | `-32601`; unknown tool `-32602`. |
| Earshot is not running when `recording_status` is called | `running: false` (no status file, or stale). |
| An agent calls `get_task` while task detection is off | `-32602 Unknown tool: get_task`; the tool is not in `tools/list` either. |
| An agent calls `live_transcript` between meetings | Tool error: no meeting is being recorded and transcribed live. |
| `TaskDetection.Enabled` is switched on while an agent is connected | The next `tools/list` has seven tools; the server sends no notification (`listChanged: false`). |
| The configuration file is edited while an agent is connected | The next request uses the new transcripts folder. |

## Settings that affect this module

| Key | Default | Validation | Effect |
|---|---|---|---|
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | not empty | Where transcripts are written and searched (environment variables expanded). |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | must render (`ConfigValidator`) | File name and subfolders. A configuration still holding the old default (without `{title}`) is upgraded when loaded. |
| `Output.Format` | `Markdown` | enum | `.md` with front matter, or `.txt`. |
| `Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate` | `Me`, `Others`, `Speaker {n}` | `{n}` required | The speaker names written on each line. |
| `Output.TranscriptAudio`, `TranscriptAudioFormat` | `["Meeting"]`, `Mp3` | known kinds | The audio files linked from the transcript. |
| `Audio.KeepAudio` | `true` | — | Whether the `audio:` line points to the session folder. |
| `Details.FromSummary` | `true` | — | `earshot search` reads the agent's details (`MeetingFilter.AgentDetails`). |
| `TaskDetection.Enabled` | `false` | — | `earshot mcp` offers `live_transcript`, `list_tasks` and `get_task`. |

All are read at each write or search, so they apply without a restart.

## Tests

| Test class | What it proves |
|---|---|
| `TranscriptWriterTests` | Front matter and speaker lines (hours past 1 h formatted `01:02:05`, quotes in text kept); screenshots interleaved identically in both formats, window titles on one line; empty transcripts say so; `FormatTime` edge cases; the template is used and files are never overwritten. |
| `TranscriptFormatTests` | Every Markdown and text speech line is read back; text screenshots are not speech; a Markdown screenshot gives time and window; the text header gives the meeting; YAML values quoted only when needed and read back (theory); other lines are not speech. |
| `TranscriptLibraryTests` | Partial headers still list and files without the marker are left out; newest first with header data; search needs every term, ignores accents and reads summaries; reads only transcripts inside the folder; dates and periods (theory); meetings without details come oldest first. |
| `McpServerTests` | `initialize` negotiates the version, the notification gets no answer, four read-only tools; search/list/read results; tool errors vs protocol errors (`-32601`, `-32602`, `-32700`); `recording_status` (12.6 minutes from 754 s); one answer per line, blank lines and notifications skipped. |
| `TaskMcpTests` | The task tools appear (and answer) only while detection is on, after the four others; `get_task` gives the task and only the lines around it; `list_tasks` lists its id; `live_transcript` with and without `minutes`; an unknown id is a tool error. |
| `TranscriptAudioTests` | Audio next to the transcript by default; kinds parsing; mixing; MP3 smaller than WAV; missing tracks skipped; the writer links the audio under the final name; `LinkAudioFiles` links once and keeps line endings; retention deletes audio only with old transcripts; `TryParseTime` (theories); text transcripts link audio too. |
| `TranscriptFilesTests` | Lists `.md`/`.txt` recursively, summaries left to the caller; only the retention variant skips hidden files. |

## Self-check

1. How does Earshot tell its own transcripts from the user's notes in the same folder?
   <details><summary>Answer</summary>Markdown: line 1 is <code>---</code> and a line starting with
   <code>generator: Earshot</code> is inside that front matter. Text: the first line matches the
   <code>TextHeader</code> pattern and one of the last three lines contains <code>Generated by Earshot</code>.</details>

2. Why does `UniqueBase` also check for a *folder* with the candidate name?
   <details><summary>Answer</summary>A folder named like the transcript holds its screenshots; it may belong to
   another meeting (or have been reserved by one being recorded). Reusing the name would mix two meetings'
   images.</details>

3. A screenshot is taken at exactly 00:00:20 and a line starts at 00:00:20. Which comes first?
   <details><summary>Answer</summary>The line. <code>Interleave</code> emits an image only when its offset is
   strictly less than the next segment's start.</details>

4. What is the difference between a JSON-RPC error and a result with `isError: true` in `McpServer`?
   <details><summary>Answer</summary>The JSON-RPC error means the request was wrong at the protocol level
   (parse error, unknown method, unknown tool). <code>isError: true</code> is a normal result saying the tool
   ran and failed (bad date, path not found), with a message meant for the model.</details>

5. Why does `Read` call `GetFullPath` before `StartsWith`, and why add a separator to the root?
   <details><summary>Answer</summary><code>GetFullPath</code> resolves <code>..</code> so a relative escape
   cannot pass the check; the separator prevents a sibling folder whose name starts with the same text
   (<code>transcripts-old</code>) from counting as inside.</details>

6. Why does `earshot search "reuniao"` find "Reunião"?
   <details><summary>Answer</summary>Both the query terms and the haystack go through <code>Normalize</code>:
   FormD decomposition, combining marks removed, lowercase invariant, whitespace collapsed.</details>

7. Why is the transcripts folder passed to `McpServer` as a `Func<string>` instead of a string?
   <details><summary>Answer</summary>It is read at each request (<code>store.Load()</code>), so a configuration
   change takes effect while the agent keeps the same server process running.</details>
