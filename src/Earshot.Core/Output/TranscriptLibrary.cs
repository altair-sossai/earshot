using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Earshot.Core.Output;

/// <summary>A meeting in the transcripts folder, from its transcript's header (front matter).</summary>
public sealed record MeetingEntry(
    string Path,
    string App,
    string? Title,
    DateTimeOffset Start,
    TimeSpan? Duration,
    string? Language,
    string? SummaryPath,
    MeetingDetails? Details = null);

/// <summary>One line of a transcript (or of its summary) that matched a search.</summary>
public sealed record MatchedLine(string? Time, string? Speaker, string Text, bool FromSummary);

public sealed record SearchHit(MeetingEntry Meeting, IReadOnlyList<MatchedLine> Lines, int TotalMatches);

/// <summary>Which meetings to look at: a time range, an app or title, and how many (newest first).</summary>
/// <remarks>
/// <paramref name="AgentDetails"/> and <paramref name="LocalDetails"/>: read the details an agent wrote in the summary's front
/// matter, and those a local model wrote next to the transcript (see <see cref="MeetingDetailsFile"/>).
/// </remarks>
public sealed record MeetingFilter(DateTimeOffset? Since = null, DateTimeOffset? Until = null, string? App = null, int Limit = 20, bool AgentDetails = true, bool LocalDetails = true);

/// <summary>
/// Lists, searches and reads the transcripts Earshot wrote (files without Earshot's header are left out), for
/// "earshot search" and the MCP server. Matching ignores case and accents ("reuniao" finds "reunião").
/// </summary>
public static partial class TranscriptLibrary
{
    /// <summary>Meetings matching <paramref name="filter"/>, newest first.</summary>
    public static IReadOnlyList<MeetingEntry> List(string transcriptsDir, MeetingFilter filter) =>
        Meetings(transcriptsDir, filter).Take(Math.Max(1, filter.Limit)).ToList();

    /// <summary>
    /// The transcripts whose details are still to be written (or every one, with <paramref name="again"/>), oldest
    /// first, as they were recorded. With <paramref name="agentDetails"/>, an AI agent's summary counts as details.
    /// </summary>
    public static List<string> WithoutDetails(string transcriptsDir, bool agentDetails, DateTimeOffset? since = null, bool again = false) =>
        List(transcriptsDir, new MeetingFilter(since, Limit: 100_000, AgentDetails: agentDetails))
            .Where(m => again || m.Details is null)
            .Select(m => m.Path)
            .Reverse()
            .ToList();

    /// <summary>
    /// Meetings whose transcript, summary, title or details contain every term of <paramref name="query"/> (words, or
    /// "quoted phrases"), newest first, with up to <paramref name="linesPerMeeting"/> of the best matching lines.
    /// </summary>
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

    /// <summary>
    /// The transcript at <paramref name="path"/> (absolute, or relative to the transcripts folder) with its
    /// summary, when it is an Earshot transcript inside the transcripts folder; null otherwise.
    /// </summary>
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

    /// <summary>The meeting of one transcript (without its details), or null when it is not an Earshot transcript.</summary>
    public static MeetingEntry? Describe(string transcriptPath) =>
        MeetingSummary.IsSummary(transcriptPath) ? null : Entry(new FileInfo(transcriptPath), new MeetingFilter(AgentDetails: false, LocalDetails: false));

    /// <summary>
    /// A point in time typed by a person or an agent: "2026-12-01" (start of that day, or its end with
    /// <paramref name="endOfDay"/>), "2026-12-01 14:00", "today", "yesterday", or a period back from now:
    /// "12h", "7d", "2w", "3m" (months), "1y". Null when not understood.
    /// </summary>
    public static DateTimeOffset? ParseWhen(string text, DateTimeOffset now, bool endOfDay = false)
    {
        var value = text.Trim().ToLowerInvariant();
        var today = new DateTimeOffset(now.Date, now.Offset);
        DateTimeOffset Day(DateTimeOffset day) => endOfDay ? day.AddDays(1).AddTicks(-1) : day;
        switch (value)
        {
            case "today" or "hoje":
                return Day(today);
            case "yesterday" or "ontem":
                return Day(today.AddDays(-1));
        }

        if (PeriodRegex().Match(value) is { Success: true } period)
        {
            var n = int.Parse(period.Groups[1].Value, CultureInfo.InvariantCulture);
            return period.Groups[2].Value switch
            {
                "h" => now.AddHours(-n),
                "d" => now.AddDays(-n),
                "w" => now.AddDays(-7 * n),
                "m" => now.AddMonths(-n),
                _ => now.AddYears(-n),
            };
        }

        if (DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return Day(new DateTimeOffset(date, now.Offset));
        }

        string[] withTime = ["yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss"];
        return DateTime.TryParseExact(value, withTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment)
            ? new DateTimeOffset(moment, now.Offset)
            : DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var full) ? full : null;
    }

    /// <summary>Lowercase, without accents, single spaces.</summary>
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

    /// <summary>The search terms: words, and "quoted phrases" kept whole.</summary>
    public static IReadOnlyList<string> Terms(string query) =>
        TermRegex().Matches(query)
            .Select(m => Normalize(m.Groups[1].Success ? m.Groups[1].Value : m.Value))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static IEnumerable<MeetingEntry> Meetings(string transcriptsDir, MeetingFilter filter)
    {
        if (!Directory.Exists(transcriptsDir))
        {
            return [];
        }

        IEnumerable<FileInfo> files;
        try
        {
            files = TranscriptFiles.Meetings(transcriptsDir).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var app = filter.App is { Length: > 0 } a ? Normalize(a) : null;
        return files
            .Select(f => Entry(f, filter))
            .OfType<MeetingEntry>()
            .Where(m => (filter.Since is null || m.Start >= filter.Since) && (filter.Until is null || m.Start <= filter.Until))
            .Where(m => app is null || Normalize(m.App).Contains(app, StringComparison.Ordinal) || Normalize(m.Title).Contains(app, StringComparison.Ordinal))
            .OrderByDescending(m => m.Start);
    }

    private static MeetingEntry? Entry(FileInfo file, MeetingFilter filter)
    {
        if (!file.Exists)
        {
            return null;
        }

        string[] head;
        try
        {
            head = File.ReadLines(file.FullName).Take(30).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var summary = MeetingSummary.PathOf(file.FullName);
        var summaryPath = File.Exists(summary) ? summary : null;
        var parsed = head.Length > 0 && head[0] == "---"
            ? TryParseMarkdownHeader(file, head, out var header)
            : TryParseTextHeader(file, head, out header);
        if (!parsed)
        {
            return null;
        }

        var details = filter.AgentDetails || filter.LocalDetails
            ? MeetingDetailsFile.Load(file.FullName, summaryPath, filter.AgentDetails, filter.LocalDetails)
            : null;
        return new MeetingEntry(file.FullName, header.App, header.Title, header.Start, header.Duration, header.Language, summaryPath, details);
    }

    /// <summary>
    /// Whether Earshot wrote <paramref name="file"/>, by the rule the meeting list follows: the marker inside a Markdown
    /// transcript's front matter, or a text transcript's header line and closing marker. Reading errors are the caller's.
    /// </summary>
    public static bool IsEarshotTranscript(FileInfo file)
    {
        var head = File.ReadLines(file.FullName).Take(30).ToArray();
        return head.Length > 0 && head[0] == "---" ? TryParseMarkdownHeader(file, head, out _) : TryParseTextHeader(file, head, out _);
    }

    /// <summary>What the header of a transcript says about its meeting.</summary>
    private readonly record struct TranscriptHeader(string App, string? Title, DateTimeOffset Start, TimeSpan? Duration, string? Language);

    /// <summary>
    /// The front matter of a Markdown transcript, when Earshot wrote it (its marker is there). A start it lacks is
    /// the file's time; a duration it lacks stays unknown.
    /// </summary>
    private static bool TryParseMarkdownHeader(FileInfo file, string[] head, out TranscriptHeader header)
    {
        header = default;
        var end = Array.IndexOf(head, "---", 1);
        if (end < 0 || !head.Take(end).Any(l => l.StartsWith(TranscriptWriter.MarkdownMarker, StringComparison.Ordinal)))
        {
            return false;
        }

        var values = head.Skip(1).Take(end - 1)
            .Select(l => l.Split(':', 2))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => TranscriptFormat.YamlUnquote(g.First()[1].Trim()), StringComparer.Ordinal);
        var start = values.TryGetValue("start", out var s) && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : new DateTimeOffset(file.LastWriteTime);
        TimeSpan? duration = values.TryGetValue("duration", out var d) && TimeSpan.TryParse(d, CultureInfo.InvariantCulture, out var span) ? span : null;
        header = new TranscriptHeader(values.GetValueOrDefault("app") ?? "", values.GetValueOrDefault("title"), start, duration, values.GetValueOrDefault("language"));
        return true;
    }

    /// <summary>
    /// The first line of a text transcript, when Earshot wrote it (its marker is in the last lines):
    /// "Transcript 2026-12-04 09:02 - 09:14 (ms-teams, pt, model): Title" ... "-- Generated by Earshot".
    /// </summary>
    private static bool TryParseTextHeader(FileInfo file, string[] head, out TranscriptHeader header)
    {
        header = default;
        if (head.Length == 0 || TranscriptFormat.TextHeader().Match(head[0]) is not { Success: true } match ||
            !File.ReadLines(file.FullName).Reverse().Take(3).Any(l => l.Contains(TranscriptWriter.TextMarker, StringComparison.Ordinal)))
        {
            return false;
        }

        var textStart = DateTime.ParseExact(match.Groups["start"].Value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var textEnd = TimeSpan.ParseExact(match.Groups["end"].Value, @"hh\:mm", CultureInfo.InvariantCulture);
        var startTime = new DateTimeOffset(textStart);
        var endTime = startTime.Date + textEnd < startTime.DateTime ? startTime.Date.AddDays(1) + textEnd : startTime.Date + textEnd;
        header = new TranscriptHeader(
            match.Groups["app"].Value,
            match.Groups["title"].Success ? match.Groups["title"].Value : null,
            startTime,
            endTime - startTime.DateTime,
            match.Groups["language"].Value);
        return true;
    }

    private static IEnumerable<MatchedLine> Lines(string text, bool fromSummary)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (TranscriptFormat.TryParseLine(line, out var time, out var speaker, out var said))
            {
                yield return new MatchedLine(time, speaker, said, fromSummary);
            }
            else if (fromSummary && line.Trim().Length > 0 && line.Trim() != "---")
            {
                yield return new MatchedLine(null, null, line.Trim(), fromSummary);
            }
        }
    }

    /// <summary>The text after the YAML front matter (an agent's summary starts with the meeting's details).</summary>
    private static string WithoutFrontMatter(string text)
    {
        if (!text.TrimStart('﻿').StartsWith("---", StringComparison.Ordinal))
        {
            return text;
        }

        var lines = text.Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].TrimEnd('\r').Trim() == "---")
            {
                return string.Join('\n', lines.Skip(i + 1));
            }
        }

        return text;
    }

    private static string? ReadAll(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^(\d+)\s*([hdwmy])$")]
    private static partial Regex PeriodRegex();

    [GeneratedRegex("\"([^\"]+)\"|\\S+")]
    private static partial Regex TermRegex();
}
