# Markdown and YAML front matter

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** Markdown is a plain-text format that reads well as it is and renders as formatted text,
> and YAML front matter is a small block of `key: value` lines at the very top of a Markdown file that gives
> programs structured data about it.

## The problem it solves

A meeting transcript must be, at the same time:

- **readable by a person** in Notepad, VS Code, Obsidian or GitHub, with bold speaker names and inline
  screenshots;
- **readable by a program**: when did the meeting start, which app, which language, where is the audio, and
  "was this file written by Earshot?";
- **plain text**, so it can be searched, diffed, synced, attached to a chat with an AI assistant, and kept for
  years without a special program.

Markdown gives the first and third; front matter adds the second without breaking the others: tools that do
not know about front matter just show it as a few lines at the top.

## Analogy

> 💡 **Analogy.** A letter in an envelope. The envelope (front matter) has fields a machine can sort by:
> recipient, date, stamp. The letter (Markdown body) is for a person. The post office never opens the letter;
> the reader rarely studies the envelope.
>
> Where it stops: a real envelope is separate from the letter. Front matter lives in the same file, so a program
> that writes the body carelessly (say, a body that starts with `---`) can confuse the two.

## How it works

### Markdown, the parts Earshot uses

| Markdown | Renders as | Earshot writes it for |
|---|---|---|
| `# Transcript 2026-12-05 14:00 (ms-teams)` | A level-1 heading | The title line. |
| `**[00:00:05] Me:** text` | **[00:00:05] Me:** text | Each spoken line: the bold part is time and speaker. |
| `![alt](folder/00-12-34.png)` | An inline image | Each screenshot, with `Screenshot 00:12:34 - Window` as alternative text. |
| `[name.mp3](name.mp3)` | A link | The audio saved next to the transcript. |
| `<folder with spaces/x.png>` | A link with spaces | CommonMark's angle-bracket form, used when a link has spaces or parentheses. |
| `_No speech detected._` | *No speech detected.* | An empty meeting. |
| An empty line | Paragraph break | After every line, so each spoken line is its own paragraph. |

Relative links (`1400-teams/00-12-34.png`) are resolved from the Markdown file's folder, so the transcript and
its images can move together.

### YAML front matter

YAML is a data format based on indentation and `key: value` pairs. **Front matter** is a convention (from static
site generators like Jekyll and Hugo, now used by Obsidian, many note apps and AI tools): if a Markdown file
**starts** with a line `---`, everything up to the next `---` line is YAML.

```markdown
---
app: ms-teams
title: "Revisão do \"contrato\""
start: 2026-12-01T09:00:00-03:00
duration: 00:30:00
language: pt
audio_files: ["0900-ms-teams-revisao.mp3"]
generator: Earshot 0.1.35
---

# Transcript 2026-12-01 09:00 (ms-teams): Revisão do "contrato"
```

The YAML pieces Earshot writes or reads:

| YAML | Meaning |
|---|---|
| `key: value` | A plain scalar (string, number, date, boolean depending on the text). |
| `key: "value"` | A double-quoted string: `\"` and `\\` are escapes. Always a string. |
| `key: 'value'` | A single-quoted string: `''` is a literal `'`. |
| `key: [a, "b, c"]` | A flow list. |
| `key:` then lines `- item` | A block list. |
| `# comment` | Ignored (after a space). |

### Earshot's writer: quote only when needed

[`TranscriptFormat.YamlQuote`](../../../../src/Earshot.Core/Output/TranscriptFormat.cs):

```csharp
internal static string YamlQuote(string value) =>
    value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? value : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
```

`ms-teams` is written plain; `Revisão do "contrato"` becomes `"Revisão do \"contrato\""`; a Windows path
becomes `"C:\\Users\\...\\recordings\\20261205-140000-ms-teams"` (each backslash doubled). Dates are written
by Earshot itself as ISO 8601 (`2026-12-05T14:00:00-03:00`), which YAML parsers read as timestamps.

> ⚠️ **Watch out.** "Plain when it is only letters, digits, `-`, `_` and `.`" is safe for Earshot's own reader,
> which treats every value as a string. A full YAML 1.1 parser, though, reads some plain words as other types:
> `no`, `yes`, `on`, `off` become booleans and `1.0` a number. This is the famous "Norway problem": the ISO
> language code of Norwegian, `no`, written as `language: no`, is read as `false` by such parsers. Writers that
> target every YAML reader quote such values.

### Earshot's readers: small, line-based, on purpose

Earshot does not use a YAML library. It has two small readers, each for a known shape:

1. **Transcript headers** ([`TranscriptLibrary.TryParseMarkdownHeader`](../03-modules/core-output.md#transcriptlibrary-static-partial-class)):
   reads at most the first 30 lines, requires line 1 to be `---`, finds the closing `---`, requires a line
   starting with `generator: Earshot` between them, then splits each line on the **first** `:` (so
   `start: 2026-12-05T14:00:00-03:00` keeps its colons) and unquotes with `YamlUnquote`, the exact inverse of
   `YamlQuote`.
2. **Details in an agent's summary** ([`MeetingDetailsFile.ParseFrontMatter`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile)):
   the summary is written by an AI agent, so it accepts more: flow lists with quoted commas, block lists,
   single and double quotes, comments, a byte-order mark before the first `---`, and synonyms (`title` for
   `subject`, `keywords` for `tags`...). A front matter that never closes is not front matter.

Why not a library? The shapes are fixed and tiny, the readers are a few dozen lines each, Earshot is published
trimmed as one file (fewer dependencies), and a forgiving hand-made reader never throws on an agent's odd
output: it just finds fewer values.

### The front matter as a signature

The `generator: Earshot <version>` line is not decoration: it is how Earshot recognizes its own files.
Retention deletes only files that carry it **inside a front matter that starts on line 1** (the same rule as
the meeting list, commit `4b647a6`). Three notes that are **not** transcripts, from
`RetentionTests.Notes_that_only_mention_the_marker_are_not_transcripts`:

```text
# How Earshot marks its files                    <- marker only in the body
Each transcript has a line `generator: Earshot 0.1.0`.

---                                              <- the user's own front matter...
title: My notes
---

generator: Earshot                               <- ...and the marker below it

Things to do                                     <- a .txt that ends like a transcript
- try Earshot                                       but does not start like one
-- Generated by Earshot
```

Text transcripts have no front matter, so they carry a **header line** and a **footer** instead:
`Transcript 2026-12-04 09:02 - 09:14 (ms-teams, pt, model): Title` ... `-- Generated by Earshot 0.1.35`.

### Encoding and line endings

- Files are UTF-8 **without** a byte-order mark (BOM). With a BOM, the first line would be `\uFEFF---`, and many
  front matter readers (including a naive `line == "---"`) would not see the front matter. Earshot's summary
  reader still strips a BOM, in case an agent wrote one.
- Earshot writes with `AppendLine`, i.e. CRLF on Windows. Its readers split on `\n` and trim `\r`, so files
  edited on another system (LF) read the same. `LinkAudioFiles` keeps whatever line ending the file already uses.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`TranscriptWriter.RenderMarkdown`](../03-modules/core-output.md#rendermarkdown) | Writes the front matter, heading, audio link, spoken lines and screenshots. |
| [`TranscriptFormat`](../03-modules/core-output.md#transcriptformat-internal-static-partial-class) | `YamlQuote` / `YamlUnquote` and the line patterns shared by writer and readers. |
| [`TranscriptLibrary`](../03-modules/core-output.md#transcriptlibrary-static-partial-class) | Reads transcript headers; strips the agent's front matter from summaries before searching them. |
| [`MeetingDetailsFile.ParseFrontMatter`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | Reads subject, tags, people and summary from an agent's summary. |
| [`TranscriptWriter.LinkAudioFiles` / `RelinkAudio`](../03-modules/core-output.md#small-helpers) | Edit the front matter of an existing transcript. |
| [`RetentionService`](../03-modules/core-retention.md) | Deletes only files whose front matter carries the marker. |
| [`skills/analyze-meeting/SKILL.md`](../03-modules/agent-skill.md) | Tells the agent to write the details front matter at the top of the summary. |

## 🧪 Try it

Write a transcript-like file in a temporary folder and read its front matter the way Earshot does (split on the
first `:`). It needs PowerShell 7 (for `utf8NoBOM`):

```powershell
$file = Join-Path $env:TEMP "front-matter-demo.md"
@'
---
app: ms-teams
title: "Revisão do \"contrato\""
start: 2026-12-01T09:00:00-03:00
language: no
generator: Earshot 0.1.35
---

# Transcript 2026-12-01 09:00 (ms-teams)
'@ | Set-Content $file -Encoding utf8NoBOM

$lines = Get-Content $file
$end = [array]::IndexOf($lines, '---', 1)
$lines[1..($end - 1)] | ForEach-Object { $k, $v = $_ -split ':', 2; '{0,-10} = [{1}]' -f $k.Trim(), $v.Trim() }
```

Note that `start` keeps its time (split on the first colon only), and that `language: no` is just the text `no`
here, while a YAML 1.1 parser would read it as `false`. The title still has its quotes: Earshot's
`YamlUnquote` would remove them and turn `\"` back into `"`.

## Going deeper

- 📚 [CommonMark specification](https://spec.commonmark.org/) (links with angle brackets, emphasis)
- 📚 [GitHub Flavored Markdown spec](https://github.github.com/gfm/)
- 📚 [YAML 1.2.2 specification](https://yaml.org/spec/1.2.2/)
- 📚 [Jekyll: front matter](https://jekyllrb.com/docs/front-matter/) (where the convention comes from)
- 📚 [Unicode byte order mark (BOM) FAQ](https://www.unicode.org/faq/utf_bom.html#BOM)

## Self-check

1. What makes a block of lines "front matter" for Earshot's readers?
   <details><summary>Answer</summary>The file's first line is exactly <code>---</code> and a later line is
   <code>---</code>; the lines between are the front matter. For a transcript, the marker
   <code>generator: Earshot</code> must also be inside it.</details>

2. Why does the header reader split each line on the first colon only?
   <details><summary>Answer</summary>Values such as <code>2026-12-05T14:00:00-03:00</code> and Windows paths
   contain colons.</details>

3. Why is `title: "Revisão do \"contrato\""` quoted but `app: ms-teams` not?
   <details><summary>Answer</summary><code>YamlQuote</code> writes plain only values made of letters, digits,
   <code>-</code>, <code>_</code> and <code>.</code>; the title has spaces and quotes.</details>

4. What goes wrong with a UTF-8 BOM at the start of a Markdown file?
   <details><summary>Answer</summary>The first line becomes the invisible U+FEFF character followed by
   <code>---</code>, so readers comparing the line to <code>---</code> do not find the front matter.</details>

5. Why can a Markdown file of the user's that mentions `generator: Earshot` never be deleted by retention?
   <details><summary>Answer</summary>Retention requires the marker inside a front matter starting on line 1 (the
   meeting list's rule). A mention in the body, or below the user's own front matter, does not count.</details>
