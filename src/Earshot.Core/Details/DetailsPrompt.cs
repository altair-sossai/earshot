using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Earshot.Core.Configuration;
using Earshot.Core.Output;

namespace Earshot.Core.Details;

/// <summary>A transcript ready to be described: its meeting, its text in few tokens and the instructions in its language.</summary>
public sealed record PreparedTranscript(MeetingEntry Meeting, string Compact, string System);

/// <summary>What the language model is told and how its answer is read.</summary>
public static partial class DetailsPrompt
{
    /// <summary>The shape of the answer: the model can only write JSON like this.</summary>
    /// <param name="limits">
    /// Also cap the lists' length. The local model honors it; providers' APIs accept only part of JSON Schema, so they
    /// get the plain shape (the lists are capped when read anyway).
    /// </param>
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

    private static JsonObject List(int? max)
    {
        var list = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } };
        if (max is { } count)
        {
            list["maxItems"] = count;
        }

        return list;
    }

    public static string System(string? language) => $"""
        You read meeting transcripts made by speech recognition and write short details that help someone find the meeting later in a list of meetings.
        Answer with JSON only:
        - "subject": what the meeting was about, as a short specific title of at most 8 words. Name the project, client, system or feature discussed; never just "Meeting", "Reunião", "Call" or "Daily".
        - "tags": 3 to 6 short tags with the projects, clients, systems, modules and main topics discussed (not people). Write proper nouns as spelled in the list of names and terms when they match. No generic tags such as "meeting", "reunião", "discussion", "alinhamento".
        - "people": the names of the people who took part, as they are called in the conversation (a first name is enough). Only names actually said in the transcript (the list of names and terms is only for spelling: it does not say who took part). Never generic labels such as "Me", "Eu", "Others", "Speaker 1" or "Pessoa 2". An empty list when no names are said.
        - "summary": one or two sentences, at most 60 words, with why the meeting happened and what came out of it (decisions, next steps).
        Write "subject", "tags" and "summary" in {LanguageName(language)}.
        Speech recognition gets names and technical terms wrong: fix them with the list of names and terms when one clearly matches. Never invent facts, names or decisions.
        Speaker labels are anonymous and sometimes mix two people: in the summary, only say who did or said something when the transcript makes it clear; otherwise describe what the group discussed and decided.
        When the transcript has almost no content (silence, a test, a call that did not happen), say so in the summary and leave "tags" and "people" empty.
        """;

    /// <summary>
    /// Reads a transcript to be described: Earshot's (or an <see cref="InvalidDataException"/>), compacted, with
    /// "(no speech was detected)" when nothing was said, and the instructions in the meeting's language.
    /// </summary>
    public static async Task<PreparedTranscript> PrepareAsync(string transcriptPath, EarshotOptions options, CancellationToken cancellationToken)
    {
        var meeting = TranscriptLibrary.Describe(transcriptPath)
            ?? throw new InvalidDataException($"{Path.GetFileName(transcriptPath)} is not an Earshot transcript.");
        var compact = Compact(await File.ReadAllTextAsync(transcriptPath, cancellationToken));
        if (compact.Trim().Length == 0)
        {
            compact = "(no speech was detected)";
        }

        return new PreparedTranscript(meeting, compact, System(meeting.Language ?? options.Transcription.Language));
    }

    /// <summary>The meeting's context and its transcript (or a part of it).</summary>
    public static string User(MeetingEntry meeting, EarshotOptions options, string transcript, int part = 0, int parts = 1) =>
        User(meeting, options, parts > 1 ? $"Transcript, part {part + 1} of {parts} (describe only this part):" : "Transcript:", transcript);

    /// <summary>The meeting's context, then <paramref name="heading"/> and <paramref name="body"/>.</summary>
    private static string User(MeetingEntry meeting, EarshotOptions options, string heading, string body)
    {
        var builder = new StringBuilder();
        builder.Append(CultureInfo.InvariantCulture, $"Meeting recorded from {meeting.App} on {meeting.Start:yyyy-MM-dd HH:mm}");
        if (meeting.Duration is { } duration)
        {
            builder.Append(CultureInfo.InvariantCulture, $", {Math.Max(1, (int)Math.Round(duration.TotalMinutes))} min");
        }

        builder.AppendLine(".");
        if (meeting.Title is { Length: > 0 } title)
        {
            builder.AppendLine($"Title shown by the app: \"{title}\".");
        }

        builder.AppendLine($"\"{options.Output.MeLabel}\" is the person who recorded the meeting; \"{options.Output.OthersLabel}\" and \"{options.Output.SpeakerLabelTemplate.Replace("{n}", "N", StringComparison.OrdinalIgnoreCase)}\" are the other participants.");
        if (options.Transcription.Vocabulary.Count > 0)
        {
            builder.AppendLine("How to spell names and terms that may come up (only for spelling; not who took part): " + string.Join(", ", options.Transcription.Vocabulary) + ".");
        }

        builder.AppendLine();
        builder.AppendLine(heading);
        builder.Append(body);
        return builder.ToString();
    }

    /// <summary>For long meetings: the details of every part, to be joined into the details of the whole meeting.</summary>
    public static string Combine(MeetingEntry meeting, EarshotOptions options, IReadOnlyList<MeetingDetails> parts)
    {
        var notes = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            notes.AppendLine(CultureInfo.InvariantCulture, $"Part {i + 1}: subject: {p.Subject}; tags: {string.Join(", ", p.Tags)}; people: {string.Join(", ", p.People)}; summary: {p.Summary}");
        }

        // The heading is chosen here, never replaced afterwards: the title, the vocabulary or a part's summary may say "Transcript:" too.
        return User(meeting, options, "This meeting was long, so it was read in parts. Details of each part, in order (write the details of the whole meeting from them):", notes.ToString());
    }

    /// <summary>
    /// The transcript in few tokens: no header, "[mm:ss] Speaker: text" with consecutive lines of the same speaker joined,
    /// and screenshots as "(screenshot: window title)".
    /// </summary>
    public static string Compact(string transcript)
    {
        var builder = new StringBuilder();
        string? speaker = null;
        foreach (var raw in Body(transcript))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (!TranscriptFormat.TryParseLine(line, out var time, out var who, out var text))
            {
                if (TranscriptFormat.MarkdownScreenshot().Match(line) is { Success: true } shot)
                {
                    builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(shot.Groups[1].Value)}] (screenshot: {shot.Groups[2].Value.Trim()})");
                    speaker = null;
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (who == speaker)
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

        return builder.ToString();
    }

    /// <summary>Splits a compacted transcript into parts at line breaks, each about <paramref name="parts"/>-th of it.</summary>
    public static IReadOnlyList<string> Split(string compact, int parts)
    {
        if (parts <= 1)
        {
            return [compact];
        }

        var lines = compact.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        var size = compact.Length / parts + 1;
        var result = new List<string>();
        var current = new StringBuilder();
        foreach (var line in lines)
        {
            if (current.Length > 0 && current.Length + line.Length > size && result.Count < parts - 1)
            {
                result.Add(current.ToString());
                current.Clear();
            }

            current.AppendLine(line);
        }

        if (current.Length > 0)
        {
            result.Add(current.ToString());
        }

        return result;
    }

    /// <summary>
    /// The model's JSON answer as details. "people" keeps only names said in <paramref name="transcript"/> (accents and
    /// case ignored; the list of names and terms tempts small models to list everyone in it) and never generic speaker
    /// labels; "tags" leaves out generic words and the people.
    /// </summary>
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

        static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        static IEnumerable<string?> List(JsonNode? value) => value is JsonArray array ? array.Select(Text) : [];

        var generic = GenericLabels(options);
        var said = transcript is null ? null : " " + WordsOnly().Replace(TranscriptLibrary.Normalize(transcript), " ") + " ";
        var people = List(node["people"])
            .Where(p => p is not null && !generic(p) && (said is null || Said(p, said)))
            .ToList();
        var names = people.SelectMany(p => TranscriptLibrary.Normalize(p).Split(' ')).ToHashSet(StringComparer.Ordinal);
        var tags = List(node["tags"]).Where(t =>
        {
            var normalized = TranscriptLibrary.Normalize(t);
            return t is not null && !GenericTags.Contains(normalized) && !names.Contains(normalized);
        });
        return MeetingDetails.Clean(Text(node["subject"]), tags, people, Text(node["summary"]), source, model, DateTimeOffset.Now);
    }

    /// <summary>English name of a language code ("pt" is "Portuguese"); the transcript's language when unknown.</summary>
    public static string LanguageName(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return "the language of the transcript";
        }

        try
        {
            var culture = CultureInfo.GetCultureInfo(code);
            return culture.EnglishName.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase) ? "the language of the transcript" : culture.EnglishName;
        }
        catch (CultureNotFoundException)
        {
            return "the language of the transcript";
        }
    }

    /// <summary>Whether a word of the name (3+ letters) is a word of the transcript ("Carlos Rebolledo" when "Carlos" is said).</summary>
    private static bool Said(string name, string said) =>
        WordsOnly().Replace(TranscriptLibrary.Normalize(name), " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(word => word.Length >= 3 && said.Contains(" " + word + " ", StringComparison.Ordinal));

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex WordsOnly();

    private static readonly HashSet<string> GenericTags = new(StringComparer.Ordinal)
    {
        "meeting", "meetings", "reuniao", "reunioes", "reunion", "call", "chamada", "discussion", "discussao", "alinhamento", "conversa", "geral",
    };

    private static Func<string?, bool> GenericLabels(EarshotOptions options)
    {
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
    }

    private static IEnumerable<string> Body(string transcript)
    {
        var lines = transcript.Split('\n');
        var start = 0;
        if (lines.Length > 0 && lines[0].TrimStart('﻿').TrimEnd('\r') == "---")
        {
            var end = Array.FindIndex(lines, 1, l => l.TrimEnd('\r') == "---");
            start = end < 0 ? 0 : end + 1;
        }

        return lines.Skip(start);
    }

    /// <summary>"00:12:34" as "12:34"; "01:02:03" stays.</summary>
    private static string Short(string time) => time.StartsWith("00:", StringComparison.Ordinal) && time.Length == 8 ? time[3..] : time;

    [GeneratedRegex(@"\s*\d+$")]
    private static partial Regex SpeakerNumber();
}
