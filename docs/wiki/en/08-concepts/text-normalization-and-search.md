# Text normalization and search

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** text normalization rewrites strings into one canonical form (same case, no accents,
> single spaces) so that a simple substring search finds "Reunião" when the user types "reuniao".

## The problem it solves

Earshot's users speak Portuguese, Spanish, English... Meeting transcripts are full of accents (`ação`,
`reunião`, `está`), and people search the way they type in a hurry: `reuniao`, `ACAO`, `nota  fiscal`.
A plain `string.Contains` finds none of those. Worse, the *same* visible text can be stored in two different
ways in Unicode (see below), so even an exact copy-paste can fail to match.

The search behind `earshot search`, the app's Meetings page and the MCP server's `search_meetings` must
therefore compare text **after folding away** the differences that do not matter to a person: case, accents,
and spacing.

## Analogy

> 💡 **Analogy.** A library that files every book title in capitals without accents ("REUNIAO DE
> ALINHAMENTO"), and asks visitors to write their request the same way. Two books whose covers differ only by an
> accent or a capital land on the same shelf, and a request finds both.
>
> Where it stops: the library still shows you the real cover. Earshot likewise searches the folded text but
> shows (and highlights) the original line.

## How it works

### Unicode in two minutes

- A **code point** is a number for a character: `a` is U+0061, `ã` is U+00E3.
- Some characters can also be written as a **base letter plus combining marks**: `ã` = `a` (U+0061) +
  COMBINING TILDE (U+0303). The two forms look identical on screen.
- **Unicode normalization** defines canonical forms:

| Form | Rule | `ã` becomes |
|---|---|---|
| NFC (`FormC`) | Composed: use precomposed characters when they exist | U+00E3 |
| NFD (`FormD`) | Decomposed: base letters followed by combining marks | U+0061 U+0303 |
| NFKC / NFKD | Also replace "compatibility" characters (`ﬁ` → `fi`, `²` → `2`) | — |

- Each code point has a **general category**. Combining accents are `Mn`, "Mark, nonspacing"
  (`UnicodeCategory.NonSpacingMark` in .NET).
- .NET strings are **UTF-16**: each `char` is a 16-bit unit. Characters above U+FFFF (most emoji) take two
  `char`s, a *surrogate pair*.

### Earshot's fold, step by step

[`TranscriptLibrary.Normalize`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs):

```csharp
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
```

Worked example with `"  Reunião de\nAÇÃO "`:

| Step | Result |
|---|---|
| Input | `␣␣Reunião de⏎AÇÃO␣` |
| `Normalize(FormD)` | `␣␣Reunia◌̃o de⏎AC◌̧A◌̃O␣` (tilde U+0303 and cedilla U+0327 split off) |
| Drop `NonSpacingMark` | `␣␣Reuniao de⏎ACAO␣` |
| Whitespace runs → one space, none at the ends | `Reuniao de ACAO` |
| `ToLowerInvariant` | `reuniao de acao` |
| `Normalize(FormC)` | `reuniao de acao` (nothing left to compose; it matters for letters whose marks were not dropped) |

Choices worth noticing:

- **Invariant lowercase**, not the current culture's: on a Turkish system, `"I".ToLower()` is `ı` (dotless),
  which would break matching. The invariant culture gives the same result on every machine.
- **Folding both sides, then `Ordinal` compare.** The query terms and the meeting text go through the same
  function; after that, `haystack.Contains(term, StringComparison.Ordinal)` is a fast byte-by-byte comparison.
  The alternative, `CompareInfo.IndexOf(text, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)`,
  is culture-aware and does this per comparison; Earshot folds each text once and then checks every term.
- **Whitespace is part of the fold.** `"nota  fiscal"` with two spaces, or split across lines, matches the phrase
  `"nota fiscal"`.

### What the fold does *not* do

| Input | Folded | Why |
|---|---|---|
| `Straße` | `straße` | `ß` has no decomposition; lowercase keeps it. A search for `strasse` does not match. |
| `Søren`, `Łódź` | `søren`, `łodz` | `ø` and `ł` are letters of their own, not `o`/`l` plus a mark. |
| `ﬁle` (ligature) | `ﬁle` | Compatibility forms need NFKD, which Earshot does not use. |
| `deploys` vs `deploy` | — | Substring search: `deploy` matches inside `deploys`, but there is no stemming (`deployed` ↔ `deploying`). |
| `reunião` vs `reuniões` | `reuniao` vs `reunioes` | Different words after folding; no plural handling. |

These are acceptable for meeting search in Portuguese, Spanish and English, which is what the fold is tuned for.

### From fold to search

[`TranscriptLibrary.Search`](../03-modules/core-output.md#search) builds on it:

1. **Terms.** The regex `"([^"]+)"|\S+` splits the query into words and `"quoted phrases"`; each is folded;
   duplicates removed. `deploy "Nota  Fiscal"` → `deploy`, `nota fiscal`.
2. **Meeting filter (AND).** A meeting matches when its folded text (app, title, details, whole transcript,
   summary) contains **every** term.
3. **Line ranking.** Each line gets a score = number of distinct terms it contains. The best lines (5 for MCP, 3
   for the CLI) are taken by score, ties by position, then shown in reading order.
4. **No index.** Every search reads the files. With 30 days of retention that is a few dozen transcripts, and
   the search stops after `limit` meetings. A search engine with an *inverted index* (term → list of
   documents) would scale to millions, at the cost of keeping the index in sync with the files.

### Highlighting the original text

The CLI shows matches in yellow **in the original line**, accents included
([`SearchCommand.Highlight`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs)). Positions in the folded
string must map back to positions in the original, so it folds **one `char` at a time**:

```csharp
// Compare letter by letter without accents; the Normalize of a single character keeps the length at 0 or 1.
var plain = new StringBuilder(text.Length);
foreach (var c in text)
{
    var n = TranscriptLibrary.Normalize(c.ToString());
    plain.Append(n.Length == 1 ? n[0] : '\0');
}
```

`ã` alone folds to `a` (length 1), a space to nothing (replaced by `\0`, which no term contains), so index *i*
in `plain` is index *i* in `text`. Then each occurrence of each term marks a range, and the marked runs are
wrapped in Spectre's `[yellow]...[/]`.

> ⚠️ **Watch out.** Folding a single `char` assumes each `char` is a whole character. A surrogate half (one of
> the two `char`s of an emoji) is not valid Unicode on its own, and .NET's `string.Normalize` documents an
> `ArgumentException` for invalid characters. Code that walks strings `char` by `char` should iterate
> `Rune`s or text elements instead.

### Other places Earshot folds text

- `MeetingTitle.Slug` uses the same FormD-and-drop-marks trick to make file names: `"Reunião de
  Alinhamento: Q1"` → `reuniao-de-alinhamento-q1` (ASCII letters and digits only, the rest becomes `-`).
- `MeetingDetails.Clean` removes duplicate tags and people with `DistinctBy(TranscriptLibrary.Normalize)`, so
  `Ana` and `ána` count once.
- The details prompt ([Core: details](../03-modules/core-details.md)) folds names and the transcript to check
  that a person was actually mentioned.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`TranscriptLibrary.Normalize` / `Terms` / `Search`](../03-modules/core-output.md#transcriptlibrary-static-partial-class) | The fold, the query parser, the AND match and line ranking. |
| [`SearchCommand.Excerpt` / `Highlight`](../03-modules/core-output.md#cli-earshot-search-searchcommand) | Cuts long lines around the first match; highlights in the original text. |
| [`McpServer`](../03-modules/core-output.md#mcpserver) | `search_meetings` tool. |
| `MeetingsViewModel` (app) | The Meetings page search box (see [App: pages](../03-modules/app-pages.md)). |
| [`MeetingDetails.Clean`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | De-duplicates tags and people by folded value. |
| `MeetingTitle.Slug` | File-name slugs (see [Core: detection](../03-modules/core-detection.md)). |
| `DetailsPrompt` | Matches people's names against the transcript (see [Core: details](../03-modules/core-details.md)). |

## 🧪 Try it

See the decomposition and the fold in PowerShell (7 or Windows PowerShell):

```powershell
$s = "Reunião de AÇÃO"
$d = $s.Normalize([Text.NormalizationForm]::FormD)
$d.ToCharArray() | ForEach-Object {
  '{0}  U+{1:X4}  {2}' -f $_, [int]$_, [Globalization.CharUnicodeInfo]::GetUnicodeCategory($_)
}
$folded = -join ($d.ToCharArray() | Where-Object {
  [Globalization.CharUnicodeInfo]::GetUnicodeCategory($_) -ne 'NonSpacingMark' })
$folded.ToLowerInvariant()
"Straße".Normalize([Text.NormalizationForm]::FormD).ToLowerInvariant()   # ß survives
```

You will see `U+0303 NonSpacingMark` after the `a` of `Reunião`, and the final line `reuniao de acao`.

## Going deeper

- 📚 [Unicode Standard Annex #15: Normalization Forms](https://unicode.org/reports/tr15/)
- 📚 [String.Normalize (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.string.normalize)
- 📚 [Best practices for comparing strings in .NET](https://learn.microsoft.com/dotnet/standard/base-types/best-practices-strings)
- 📚 [Character encoding in .NET (chars, runes, surrogate pairs)](https://learn.microsoft.com/dotnet/standard/base-types/character-encoding-introduction)
- 📚 [CompareOptions enumeration](https://learn.microsoft.com/dotnet/api/system.globalization.compareoptions) (the culture-aware alternative)
- 📚 [Inverted index (Wikipedia)](https://en.wikipedia.org/wiki/Inverted_index)

## Self-check

1. Why does Earshot decompose (FormD) before removing accents?
   <details><summary>Answer</summary>In composed form, <code>ã</code> is one code point with no separate accent
   to drop. FormD splits it into <code>a</code> + a combining tilde (category NonSpacingMark), which can be
   skipped.</details>

2. Why `ToLowerInvariant` and not `ToLower`?
   <details><summary>Answer</summary><code>ToLower</code> uses the current culture; in Turkish,
   <code>I</code> lowercases to dotless <code>ı</code>. The invariant culture folds the same way on every
   machine.</details>

3. A meeting says "nota fiscal" on one line and "deploy" 20 minutes later. Does `deploy "nota fiscal"` find it?
   <details><summary>Answer</summary>Yes. The meeting matches when its whole folded text contains every term;
   the terms do not have to be on the same line. Each line is then scored separately.</details>

4. Does a search for `strasse` find `Straße`?
   <details><summary>Answer</summary>No. <code>ß</code> has no Unicode decomposition, so the fold leaves it as
   is.</details>

5. Why does `Highlight` fold one character at a time instead of the whole line?
   <details><summary>Answer</summary>So that positions in the folded string equal positions in the original;
   folding the whole line would remove characters (accents, extra spaces) and shift every index.</details>
