using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Earshot.Core.Output;

/// <summary>Where a meeting's details came from.</summary>
public static class DetailsSource
{
    /// <summary>The front matter of the summary an AI agent wrote (the "analyze-meeting" skill).</summary>
    public const string Agent = "agent";

    /// <summary>A language model running on this computer ("earshot details").</summary>
    public const string Local = "local";

    // Otherwise an AI provider's API wrote them: the provider's ID ("anthropic", "openai", "google").

    /// <summary>Whether an AI provider's API wrote the details.</summary>
    public static bool IsApi(string source) => source is not (Agent or Local);
}

/// <summary>
/// What a meeting was about, to find it in a list: a subject, a few tags (projects, clients, systems), the people who
/// took part and a summary of a sentence or two. Either an agent wrote it at the top of the meeting's summary, or a
/// local model wrote it to "&lt;name&gt;.details.json" next to the transcript.
/// </summary>
public sealed record MeetingDetails(
    string? Subject,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> People,
    string? Summary,
    string Source,
    string? Model = null,
    DateTimeOffset? CreatedAt = null)
{
    public bool IsEmpty => Subject is null && Tags.Count == 0 && People.Count == 0 && Summary is null;

    /// <summary>Everything in one line, for searching.</summary>
    public string Text => string.Join('\n', new[] { Subject, string.Join(' ', Tags), string.Join(' ', People), Summary }.Where(s => s is { Length: > 0 }));

    /// <summary>Fields of <paramref name="other"/> fill what this one lacks.</summary>
    public MeetingDetails Fill(MeetingDetails? other) => other is null
        ? this
        : this with
        {
            Subject = Subject ?? other.Subject,
            Tags = Tags.Count > 0 ? Tags : other.Tags,
            People = People.Count > 0 ? People : other.People,
            Summary = Summary ?? other.Summary,
        };

    /// <summary>Trims the values, drops empty and repeated ones, and caps their length (models can ramble).</summary>
    public static MeetingDetails Clean(string? subject, IEnumerable<string?>? tags, IEnumerable<string?>? people, string? summary, string source, string? model = null, DateTimeOffset? createdAt = null) =>
        new(Trim(subject, MaxSubject), List(tags, MaxTags, MaxTag), List(people, MaxPeople, MaxTag), Trim(summary, MaxSummary), source, model, createdAt);

    public const int MaxSubject = 120;
    public const int MaxSummary = 600;
    public const int MaxTags = 8;
    public const int MaxPeople = 12;
    public const int MaxTag = 40;

    private static string? Trim(string? value, int max)
    {
        var text = string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0)
        {
            return null;
        }

        return text.Length <= max ? text : text[..(text.LastIndexOf(' ', max - 1) is > 0 and var cut ? cut : max - 1)].TrimEnd(',', ';', ' ') + "…";
    }

    private static IReadOnlyList<string> List(IEnumerable<string?>? values, int count, int max) =>
        (values ?? [])
            .Select(v => Trim(v?.Trim().Trim('#', '"', '\''), max))
            .OfType<string>()
            .DistinctBy(TranscriptLibrary.Normalize)
            .Take(count)
            .ToList();
}

/// <summary>
/// Reads and writes meeting details: the "&lt;name&gt;.details.json" a local model writes next to the transcript, and the
/// YAML front matter an agent writes at the top of "&lt;name&gt;.summary.md". When both exist, the agent's wins and the
/// local file fills what it lacks.
/// </summary>
public static class MeetingDetailsFile
{
    public const string Suffix = ".details.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string PathOf(string transcriptPath) =>
        Path.Combine(Path.GetDirectoryName(transcriptPath) ?? "", Path.GetFileNameWithoutExtension(transcriptPath) + Suffix);

    public static bool IsDetails(string path) => path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The details of the meeting at <paramref name="transcriptPath"/>: the agent's (from <paramref name="summaryPath"/>,
    /// when <paramref name="fromSummary"/>) filled in by the local ones (when <paramref name="local"/>). Null when there are none.
    /// </summary>
    public static MeetingDetails? Load(string transcriptPath, string? summaryPath, bool fromSummary = true, bool local = true)
    {
        var agent = fromSummary && summaryPath is not null ? FromSummary(summaryPath) : null;
        var own = local ? Read(transcriptPath) : null;
        var details = agent?.Fill(own) ?? own;
        return details is { IsEmpty: false } ? details : null;
    }

    /// <summary>The local details written next to the transcript, or null (missing or unreadable).</summary>
    public static MeetingDetails? Read(string transcriptPath)
    {
        try
        {
            var path = PathOf(transcriptPath);
            if (!File.Exists(path))
            {
                return null;
            }

            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(path), Json);
            return stored is null
                ? null
                : MeetingDetails.Clean(stored.Subject, stored.Tags, stored.People, stored.Summary, Source(stored.Source), stored.Model, stored.CreatedAt);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the local details next to the transcript (through a temporary file, so a reader never sees half of it).</summary>
    public static string Write(string transcriptPath, MeetingDetails details)
    {
        var path = PathOf(transcriptPath);
        var stored = new Stored(details.Subject, details.Tags.ToList(), details.People.ToList(), details.Summary, details.Model, details.CreatedAt, details.Source == DetailsSource.Local ? null : details.Source);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(stored, Json) + "\n", new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
        return path;
    }

    /// <summary>
    /// The details in the YAML front matter of an agent's summary:
    /// <code>
    /// ---
    /// subject: "Daily do STOMP"
    /// tags: [STOMP, Braskem]
    /// people: [Altair, Eduardo]
    /// summary: "One or two sentences."
    /// ---
    /// </code>
    /// Lists may also be written one "- item" per line. Null when the summary has no such header.
    /// </summary>
    public static MeetingDetails? FromSummary(string summaryPath)
    {
        try
        {
            if (!File.Exists(summaryPath))
            {
                return null;
            }

            var head = File.ReadLines(summaryPath).Take(60).ToList();
            var details = ParseFrontMatter(head);
            return details is { IsEmpty: false } ? details with { CreatedAt = new DateTimeOffset(File.GetLastWriteTime(summaryPath)) } : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The details in front matter lines (the first must be "---"); null without front matter.</summary>
    public static MeetingDetails? ParseFrontMatter(IReadOnlyList<string> lines)
    {
        var first = lines.Count > 0 ? lines[0].TrimStart('﻿').Trim() : null;
        if (first != "---")
        {
            return null;
        }

        var values = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string>? open = null;
        for (var i = 1; i < lines.Count; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.Trim() == "---")
            {
                return MeetingDetails.Clean(
                    One(values, "subject", "title"),
                    Many(values, "tags", "keywords"),
                    Many(values, "people", "participants"),
                    One(values, "summary", "abstract"),
                    DetailsSource.Agent);
            }

            var trimmed = line.TrimStart();
            if (open is not null && trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                open.Add(Scalar(trimmed[2..]));
                continue;
            }

            open = null;
            var colon = line.IndexOf(':');
            if (colon <= 0 || char.IsWhiteSpace(line[0]))
            {
                continue;
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            var list = values[key] = [];
            if (value.Length == 0)
            {
                open = list; // block list ("- item" lines) follows
            }
            else if (value.StartsWith('[') && value.EndsWith(']'))
            {
                list.AddRange(SplitFlow(value[1..^1]).Select(Scalar));
            }
            else
            {
                list.Add(Scalar(value));
            }
        }

        return null; // never closed: not front matter
    }

    private static string? One(Dictionary<string, List<string>> values, params string[] keys) =>
        keys.Select(k => values.GetValueOrDefault(k)).FirstOrDefault(v => v is { Count: > 0 }) is { } list ? string.Join(' ', list) : null;

    private static List<string> Many(Dictionary<string, List<string>> values, params string[] keys) =>
        keys.Select(k => values.GetValueOrDefault(k)).FirstOrDefault(v => v is { Count: > 0 }) ?? [];

    /// <summary>The items of a YAML flow list ("a, "b, c", 'd'"), commas inside quotes kept.</summary>
    private static IEnumerable<string> SplitFlow(string text)
    {
        var item = new StringBuilder();
        char? quote = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is not null)
            {
                item.Append(c);
                if (c == '\\' && quote == '"' && i + 1 < text.Length)
                {
                    item.Append(text[++i]);
                }
                else if (c == quote)
                {
                    quote = null;
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
                item.Append(c);
            }
            else if (c == ',')
            {
                yield return item.ToString();
                item.Clear();
            }
            else
            {
                item.Append(c);
            }
        }

        if (item.ToString().Trim().Length > 0)
        {
            yield return item.ToString();
        }
    }

    /// <summary>A YAML scalar: "double quoted" (with \" \\ \n escapes), 'single quoted' ('' = ') or plain.</summary>
    private static string Scalar(string raw)
    {
        var value = raw.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            var builder = new StringBuilder();
            for (var i = 1; i < value.Length - 1; i++)
            {
                if (value[i] == '\\' && i + 1 < value.Length - 1)
                {
                    var next = value[++i];
                    builder.Append(next switch { 'n' => ' ', 't' => ' ', _ => next });
                }
                else
                {
                    builder.Append(value[i]);
                }
            }

            return builder.ToString();
        }

        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
        {
            return value[1..^1].Replace("''", "'", StringComparison.Ordinal);
        }

        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        return comment >= 0 ? value[..comment].TrimEnd() : value;
    }

    private sealed record Stored(
        string? Subject,
        List<string>? Tags,
        List<string>? People,
        string? Summary,
        string? Model,
        DateTimeOffset? CreatedAt,
        string? Source = null);

    /// <summary>Who wrote a ".details.json": the model on this computer (no "source"), or an AI provider's API.</summary>
    private static string Source(string? stored) =>
        stored is { Length: > 0 and <= 40 } && stored.All(char.IsAsciiLetterOrDigit) && stored != DetailsSource.Agent ? stored.ToLowerInvariant() : DetailsSource.Local;

    /// <summary>For "earshot search" and logs: "Subject · tag, tag".</summary>
    public static string Describe(MeetingDetails details) =>
        string.Join(" · ", new[] { details.Subject, details.Tags.Count > 0 ? string.Join(", ", details.Tags) : null }.Where(s => s is not null));
}
