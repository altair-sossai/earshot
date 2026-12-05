using System.Text.RegularExpressions;

namespace Earshot.Core.Output;

/// <summary>
/// The lines of Earshot's transcripts, as <see cref="TranscriptWriter"/> writes them and as the meeting list, the search
/// and the meeting details read them back: one place, so that what is written and what is read cannot drift apart.
/// </summary>
internal static partial class TranscriptFormat
{
    /// <summary>
    /// A spoken line of a Markdown ("**[00:12:34] Ana:** text") or text ("[00:12:34] Ana: text") transcript:
    /// its time, its speaker and what was said. Screenshot lines of a text transcript are not spoken lines.
    /// </summary>
    internal static bool TryParseLine(string line, out string time, out string speaker, out string text)
    {
        var match = MarkdownLine().Match(line) is { Success: true } markdown ? markdown : TextLine().Match(line);
        (time, speaker, text) = match.Success
            ? (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value)
            : ("", "", "");
        return match.Success;
    }

    /// <summary>A front-matter value as YAML: plain when it is a simple word, otherwise quoted with \ and " escaped.</summary>
    internal static string YamlQuote(string value) =>
        value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? value : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>Reads back a front-matter value <see cref="YamlQuote"/> wrote.</summary>
    internal static string YamlUnquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"'
            ? value[1..^1].Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal)
            : value;

    /// <summary>"**[00:12:34] Ana:** text".</summary>
    [GeneratedRegex(@"^\*\*\[(\d{2,}:\d{2}:\d{2})\] (.+?):\*\* (.*)$")]
    internal static partial Regex MarkdownLine();

    /// <summary>"[00:12:34] Ana: text", but not "[00:12:34] Screenshot: 1400-teams/00-12-34.png".</summary>
    [GeneratedRegex(@"^\[(\d{2,}:\d{2}:\d{2})\] (?!Screenshot:)(.+?): (.*)$")]
    internal static partial Regex TextLine();

    /// <summary>"![Screenshot 00:12:34 - Window title](1400-teams/00-12-34.png)": the time and the window.</summary>
    [GeneratedRegex(@"^!\[Screenshot (\d{2,}:\d{2}:\d{2})(?: - (.*))?\]\(.*\)$")]
    internal static partial Regex MarkdownScreenshot();

    /// <summary>The first line of a text transcript: "Transcript 2026-12-04 09:02 - 09:14 (ms-teams, pt, model): Title".</summary>
    [GeneratedRegex(@"^Transcript (?<start>\d{4}-\d{2}-\d{2} \d{2}:\d{2}) - (?<end>\d{2}:\d{2}) \((?<app>.+?), (?<language>[^,]+), [^)]*\)(?:: (?<title>.+))?$")]
    internal static partial Regex TextHeader();
}
