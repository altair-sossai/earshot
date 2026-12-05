using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Earshot.Core.Pipeline;

namespace Earshot.Core.Output;

/// <summary>
/// A Model Context Protocol server (JSON-RPC over stdio, one message per line) that lets AI agents list,
/// search and read the user's meeting transcripts and see whether Earshot is recording. Read-only, local, and
/// limited to the transcripts folder.
/// </summary>
public sealed class McpServer(Func<string> transcriptsDir, Func<StatusSnapshot?>? status = null, Func<DateTimeOffset>? now = null)
{
    public const string LatestProtocol = "2025-06-18";

    private static readonly string[] Protocols = ["2024-11-05", "2025-03-26", LatestProtocol];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);

    /// <summary>Reads messages from <paramref name="input"/> until it ends, answering on <paramref name="output"/>.</summary>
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

    /// <summary>Answers one JSON-RPC message; null for notifications (no answer expected).</summary>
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
                "tools/list" => Result(id, new JsonObject { ["tools"] = Tools() }),
                "tools/call" => Result(id, CallTool(parameters)),
                _ => Error(id, -32601, $"Method not found: {method}"),
            };
        }
        catch (ArgumentException ex)
        {
            return Error(id, -32602, ex.Message);
        }
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var requested = parameters?["protocolVersion"]?.GetValue<string>();
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && Protocols.Contains(requested) ? requested : LatestProtocol,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "earshot", ["version"] = AppInfo.Version },
            ["instructions"] =
                "Earshot records and transcribes the user's meetings locally. Use search_meetings to find what was said " +
                "about a subject, list_meetings to see meetings in a period, and read_meeting for a whole transcript and " +
                "its summary. Lines are labelled 'Me' (the user), 'Others', 'Speaker N' or the name of a voice the user taught Earshot. Transcripts are automatic: " +
                "names and numbers can be misheard.",
        };
    }

    private static JsonArray Tools()
    {
        static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };
        static JsonObject Number(string description) => new() { ["type"] = "integer", ["description"] = description, ["minimum"] = 1 };
        var since = Text("Only meetings that started at or after this: a date (2026-12-01), 'today', 'yesterday' or a period back from now ('12h', '7d', '2w', '3m' = 3 months).");
        var until = Text("Only meetings that started at or before this (same formats as since).");
        var app = Text("Only meetings whose app (ms-teams, zoom, chrome...) or title contains this.");

        return
        [
            new JsonObject
            {
                ["name"] = "search_meetings",
                ["title"] = "Search meetings",
                ["description"] = "Finds the meetings whose transcript, summary or details (subject, tags, people) mention every term of the query (case and accents ignored; " +
                                  "\"quoted phrases\" stay whole), newest first, with the best matching lines and their time.",
                ["inputSchema"] = Schema(
                    new JsonObject
                    {
                        ["query"] = Text("Words or \"phrases\" to look for, e.g. deploy \"nota fiscal\"."),
                        ["since"] = since.DeepClone(),
                        ["until"] = until.DeepClone(),
                        ["app"] = app.DeepClone(),
                        ["limit"] = Number("Maximum meetings (default 10)."),
                        ["lines"] = Number("Matching lines per meeting (default 5)."),
                    },
                    "query"),
                ["annotations"] = ReadOnly(),
            },
            new JsonObject
            {
                ["name"] = "list_meetings",
                ["title"] = "List meetings",
                ["description"] = "Lists recorded meetings, newest first: start, app, title, duration, language, transcript and summary paths, and when known the subject, tags, people and a short summary (\"about\").",
                ["inputSchema"] = Schema(
                    new JsonObject
                    {
                        ["since"] = since.DeepClone(),
                        ["until"] = until.DeepClone(),
                        ["app"] = app.DeepClone(),
                        ["limit"] = Number("Maximum meetings (default 20)."),
                    }),
                ["annotations"] = ReadOnly(),
            },
            new JsonObject
            {
                ["name"] = "read_meeting",
                ["title"] = "Read a meeting",
                ["description"] = "Returns a whole transcript (Markdown with time-stamped lines) and, when there is one, its summary.",
                ["inputSchema"] = Schema(
                    new JsonObject { ["path"] = Text("The transcript path given by list_meetings or search_meetings.") },
                    "path"),
                ["annotations"] = ReadOnly(),
            },
            new JsonObject
            {
                ["name"] = "recording_status",
                ["title"] = "Recording status",
                ["description"] = "Whether Earshot is running, recording a meeting (which app, for how long), paused or transcribing.",
                ["inputSchema"] = Schema(new JsonObject()),
                ["annotations"] = ReadOnly(),
            },
        ];
    }

    private static JsonObject Schema(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray());
        }

        return schema;
    }

    private static JsonObject ReadOnly() => new() { ["readOnlyHint"] = true, ["openWorldHint"] = false };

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

    private JsonObject Search(JsonObject args)
    {
        var query = String(args, "query") ?? throw new ToolException("'query' is required.");
        var hits = TranscriptLibrary.Search(transcriptsDir(), query, Filter(args, 10), Integer(args, "lines") ?? 5);
        return new JsonObject
        {
            ["query"] = query,
            ["results"] = new JsonArray(hits.Select(h =>
            {
                var entry = Meeting(h.Meeting);
                entry["total_matching_lines"] = h.TotalMatches;
                entry["lines"] = new JsonArray(h.Lines.Select(l => (JsonNode)new JsonObject
                {
                    ["time"] = l.Time,
                    ["speaker"] = l.Speaker,
                    ["text"] = l.Text,
                    ["source"] = l.FromSummary ? "summary" : "transcript",
                }).ToArray());
                return (JsonNode)entry;
            }).ToArray()),
        };
    }

    private JsonObject List(JsonObject args) => new()
    {
        ["meetings"] = new JsonArray(TranscriptLibrary.List(transcriptsDir(), Filter(args, 20)).Select(m => (JsonNode)Meeting(m)).ToArray()),
    };

    private JsonObject ReadMeeting(JsonObject args)
    {
        var path = String(args, "path") ?? throw new ToolException("'path' is required.");
        var read = TranscriptLibrary.Read(transcriptsDir(), path)
                   ?? throw new ToolException($"No Earshot transcript at '{path}' in the transcripts folder. Use list_meetings or search_meetings for paths.");
        var content = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = read.Transcript });
        if (read.Summary is not null)
        {
            content.Add(new JsonObject { ["type"] = "text", ["text"] = "Summary (" + Path.GetFileName(read.Meeting.SummaryPath) + "):\n\n" + read.Summary });
        }

        return new JsonObject { ["content"] = content, ["isError"] = false };
    }

    private JsonObject Status()
    {
        var snapshot = status?.Invoke();
        var now = _now();
        if (snapshot is null || snapshot.IsStale(now))
        {
            return new JsonObject { ["running"] = false };
        }

        return new JsonObject
        {
            ["running"] = true,
            ["state"] = snapshot.State.ToString(),
            ["recording_app"] = snapshot.State == EngineState.Recording ? snapshot.CurrentApp : null,
            ["recording_minutes"] = snapshot.State == EngineState.Recording ? Math.Round(snapshot.RecordingElapsed.TotalMinutes, 1) : null,
            ["paused_until"] = snapshot.PausedUntil?.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
            ["waiting_for_transcription"] = snapshot.QueueLength,
            ["transcribing"] = snapshot.TranscribingSession is not null,
            ["failed_transcriptions"] = snapshot.Failed?.Count ?? 0,
            ["last_transcript"] = snapshot.LastTranscript,
        };
    }

    private MeetingFilter Filter(JsonObject args, int defaultLimit) => new(
        When(args, "since", endOfDay: false),
        When(args, "until", endOfDay: true),
        String(args, "app"),
        Math.Clamp(Integer(args, "limit") ?? defaultLimit, 1, 200));

    private DateTimeOffset? When(JsonObject args, string name, bool endOfDay) =>
        String(args, name) is { } text
            ? TranscriptLibrary.ParseWhen(text, _now(), endOfDay) ?? throw new ToolException($"'{name}' must be a date (2026-12-01), 'today', 'yesterday' or a period such as '7d'.")
            : null;

    private static JsonObject Meeting(MeetingEntry m) => new()
    {
        ["path"] = m.Path,
        ["start"] = m.Start.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
        ["app"] = m.App,
        ["title"] = m.Title,
        ["duration_minutes"] = m.Duration is { } d ? Math.Round(d.TotalMinutes, 1) : null,
        ["language"] = m.Language,
        ["summary_path"] = m.SummaryPath,
        ["subject"] = m.Details?.Subject,
        ["tags"] = m.Details is { Tags.Count: > 0 } d1 ? new JsonArray(d1.Tags.Select(t => (JsonNode?)t).ToArray()) : null,
        ["people"] = m.Details is { People.Count: > 0 } d2 ? new JsonArray(d2.People.Select(p => (JsonNode?)p).ToArray()) : null,
        ["about"] = m.Details?.Summary,
    };

    private static string? String(JsonObject args, string name) =>
        args[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.Trim().Length > 0 ? text.Trim() : null;

    private static int? Integer(JsonObject args, string name) =>
        args[name] is JsonValue value && (value.TryGetValue<int>(out var n) || (value.TryGetValue<double>(out var d) && (n = (int)d) == d)) ? n : null;

    private static JsonObject Content(JsonObject data) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = data.ToJsonString(Json) }),
        ["structuredContent"] = data,
        ["isError"] = false,
    };

    private static string Result(JsonNode id, JsonObject result) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result }.ToJsonString(Json);

    private static string Error(JsonNode? id, int code, string message) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString(Json);

    private sealed class ToolException(string message) : Exception(message);
}
