using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Transcription;

namespace Earshot.Core.TaskDetection;

/// <summary>A task as the model gives it, before it becomes a <see cref="DetectedTask"/>.</summary>
public sealed record FoundTask(string Title, string Description, string Quote, string RequestedBy, string At, string Project, IReadOnlyList<string> Questions, string Confidence);

/// <summary>
/// What the model is asked while a meeting goes on: the lines just said (with a few minutes before them, to understand
/// them), the tasks already found, and the user's projects; and how its answer is read.
/// </summary>
public static class TaskPrompt
{
    /// <summary>Room for the answer: a few tasks of a few lines each (and the model's reasoning, when it reasons).</summary>
    public const int AnswerTokens = 4_000;

    public static JsonObject Schema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["tasks"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["title"] = Text(),
                        ["description"] = Text(),
                        ["quote"] = Text(),
                        ["requested_by"] = Text(),
                        ["time"] = Text(),
                        ["project"] = Text(),
                        ["questions"] = new JsonObject { ["type"] = "array", ["items"] = Text() },
                        ["confidence"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("high", "medium") },
                    },
                    ["required"] = new JsonArray("title", "description", "quote", "requested_by", "time", "project", "questions", "confidence"),
                    ["additionalProperties"] = false,
                },
            },
        },
        ["required"] = new JsonArray("tasks"),
        ["additionalProperties"] = false,
    };

    private static JsonObject Text() => new() { ["type"] = "string" };

    public static string System(TaskDetectionOptions options, OutputOptions output, string? language)
    {
        var sensitivity = options.Sensitivity.ToLowerInvariant() switch
        {
            "strict" => "Only clear, explicit requests or commitments (\"can you add…\", \"I will change…\", \"we need to fix… today\"). When in doubt, leave it out.",
            "broad" => "Also softer commitments and suggestions someone agreed to (\"it would be good to…\", \"let's look at…\"), as long as there is something concrete to do.",
            _ => "Requests and commitments that someone clearly expects to be done, even when said casually. Leave out vague ideas nobody took on.",
        };
        var projects = options.Projects.Count == 0
            ? "The user has not listed projects: \"project\" is always an empty string."
            : "The user's projects (\"project\" is one of these names when the task clearly belongs to it, otherwise an empty string):\n" +
              string.Join("\n", options.Projects.Select(p => $"- {p.Name}" + (p.Keywords.Count > 0 ? $" (keywords: {string.Join(", ", p.Keywords)})" : "")));
        var writeIn = string.IsNullOrWhiteSpace(language) || language == "auto"
            ? "the language the meeting is spoken in"
            : $"the meeting's language: {LanguageName(language)}";
        return $"""
            You follow a work meeting while it happens, from a live speech-recognition transcript, and point out the tasks that come up in it, so that the user can hand each one to an AI agent (Codex or Claude) that works on their computer: code, spreadsheets, documents, files, queries, e-mails.
            The user is the person running the recorder: their lines are labelled "{output.MeLabel}". Other people are "{output.OthersLabel}" or "{output.SpeakerLabelTemplate.Replace("{n}", "N", StringComparison.Ordinal)}", or their names.
            These labels are not names: in "title", "description" and "questions" write "the user" (in the output language) for "{output.MeLabel}" and "another participant" for the others, unless their name was said.

            A task is something concrete that someone asked to be done or committed to do: change, add, fix, create, check, send, find or prepare something. What counts here: {sensitivity}
            Not tasks: opinions, status reports of work already done, things being done right now on the call, questions answered in the meeting itself, scheduling small talk, and tasks already in the list of tasks found.
            Prefer tasks the user (or an AI agent on their behalf) could do; a task for someone else counts only when the user is asked to follow it up.

            You get the lines said before (only to understand what is said now) and the NEW lines. Only report tasks that appear in the NEW lines. When a NEW line only adds detail to a task already found, do not report it again.
            Speech recognition makes mistakes: read past wrong words, but never invent details that were not said.

            For each task, in {writeIn}:
            - "title": imperative, at most 10 words ("Adicionar coluna 'último vencimento' na planilha de faturamento").
            - "description": what to do, with every detail that was said (names, values, files, systems), in 1 to 4 sentences, so that the agent can start without having heard the meeting.
            - "quote": the words that asked for it, copied from the transcript (at most 2 lines).
            - "requested_by": the label or name of who asked, as written in the transcript.
            - "time": the time of the line that asked for it, as written in the transcript ("00:12:34").
            - "project": see below.
            - "questions": what the agent must ask the user before doing it because it was not said (which file, which environment, which value); an empty list when nothing is missing.
            - "confidence": "high" when it is clearly a task, "medium" when it is likely.
            {projects}

            Answer with JSON only, {"tasks": []} when there is no new task. Most checks find none.
            """;
    }

    /// <summary>"Portuguese (pt)" for "pt": a model follows a language's name more surely than its code.</summary>
    internal static string LanguageName(string code)
    {
        // Only a language .NET really knows ("xx" would get a made-up name).
        var known = CultureInfo.GetCultures(CultureTypes.NeutralCultures).FirstOrDefault(c => c.Name.Equals(code, StringComparison.OrdinalIgnoreCase));
        return known is null ? code : $"{known.EnglishName} ({code})";
    }

    /// <summary>
    /// The lines to read: <paramref name="context"/> before, then <paramref name="fresh"/>, the tasks already found, and
    /// (<paramref name="marked"/>) the moment the user pressed the shortcut that says a task was just discussed.
    /// </summary>
    public static string User(string? title, IReadOnlyList<TranscriptSegment> context, IReadOnlyList<TranscriptSegment> fresh, IEnumerable<DetectedTask> found, TimeSpan? marked)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Meeting: {(string.IsNullOrWhiteSpace(title) ? "(no title)" : title)}");
        text.AppendLine();
        text.AppendLine("Tasks already found (do not repeat them):");
        var any = false;
        foreach (var task in found.Where(t => !t.Marked || !string.IsNullOrEmpty(t.Quote)))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- [{task.At}] {task.Title}");
            any = true;
        }

        if (!any)
        {
            text.AppendLine("(none)");
        }

        text.AppendLine();
        text.AppendLine("Lines said before:");
        AppendLines(text, context);
        text.AppendLine();
        text.AppendLine("NEW lines:");
        AppendLines(text, fresh);
        if (marked is { } at)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"The user pressed the shortcut that says \"there is a task here\" at {TranscriptWriter.FormatTime(at)}: report the task discussed in the minute before it, even if it is only likely.");
        }

        return text.ToString();
    }

    private static void AppendLines(StringBuilder text, IReadOnlyList<TranscriptSegment> lines)
    {
        if (lines.Count == 0)
        {
            text.AppendLine("(none)");
            return;
        }

        foreach (var line in lines)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"[{TranscriptWriter.FormatTime(line.Start)}] {line.Speaker}: {line.Text}");
        }
    }

    /// <summary>The tasks in the model's answer; tolerant of text around the JSON. Throws <see cref="InvalidDataException"/> when there is no JSON.</summary>
    public static IReadOnlyList<FoundTask> Parse(string answer)
    {
        var start = answer.IndexOf('{', StringComparison.Ordinal);
        var end = answer.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            throw new InvalidDataException("The answer has no JSON.");
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(answer[start..(end + 1)]);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"The answer is not valid JSON: {ex.Message}", ex);
        }

        if (root?["tasks"] is not JsonArray tasks)
        {
            return [];
        }

        var result = new List<FoundTask>();
        foreach (var item in tasks.OfType<JsonObject>())
        {
            var title = Str(item, "title");
            if (title.Length == 0)
            {
                continue;
            }

            var questions = item["questions"] is JsonArray list
                ? list.Select(q => q?.GetValueKind() == JsonValueKind.String ? q.GetValue<string>().Trim() : "").Where(q => q.Length > 0).ToList()
                : [];
            result.Add(new FoundTask(title, Str(item, "description"), Str(item, "quote"), Str(item, "requested_by"), Str(item, "time"), Str(item, "project"), questions, Str(item, "confidence") is "medium" ? "medium" : "high"));
        }

        return result;
    }

    private static string Str(JsonObject item, string name) =>
        item[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>().Trim() : "";

    /// <summary>Whether two titles name the same task (same words, give or take a few), so a task is not listed twice.</summary>
    public static bool SameTask(string a, string b)
    {
        var left = Words(a);
        var right = Words(b);
        if (left.Count == 0 || right.Count == 0)
        {
            return false;
        }

        var shared = left.Intersect(right).Count();
        return shared >= 0.7 * Math.Min(left.Count, right.Count);
    }

    private static HashSet<string> Words(string text) =>
        [.. text.ToLowerInvariant().Split([' ', ',', '.', ':', ';', '"', '\'', '(', ')', '-', '/'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2)];
}
