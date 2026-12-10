using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Earshot.Core.Pipeline;
using Earshot.Core.TaskDetection;

namespace Earshot.Core.Output;

/// <summary>
/// A Model Context Protocol server (JSON-RPC over stdio, one message per line) that lets AI agents list,
/// search and read the user's meeting transcripts and see whether Earshot is recording. Read-only, local, and
/// limited to the transcripts folder. With task detection on (<paramref name="tasksEnabled"/>), also the live transcript
/// of the meeting being recorded and the tasks found in meetings.
/// </summary>
public sealed class McpServer(Func<string> transcriptsDir, Func<StatusSnapshot?>? status = null, Func<DateTimeOffset>? now = null, Func<bool>? tasksEnabled = null)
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

    private bool TasksEnabled => tasksEnabled?.Invoke() ?? false;

    private static JsonArray Tools(bool tasks)
    {
        static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };
        static JsonObject Number(string description) => new() { ["type"] = "integer", ["description"] = description, ["minimum"] = 1 };
        var since = Text("Only meetings that started at or after this: a date (2026-12-01), 'today', 'yesterday' or a period back from now ('12h', '7d', '2w', '3m' = 3 months).");
        var until = Text("Only meetings that started at or before this (same formats as since).");
        var app = Text("Only meetings whose app (ms-teams, zoom, chrome...) or title contains this.");

        JsonArray list =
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
        if (tasks)
        {
            list.Add(new JsonObject
            {
                ["name"] = "live_transcript",
                ["title"] = "Live transcript",
                ["description"] = "What has been said so far in the meeting being recorded now (transcribed a few seconds behind), as time-stamped lines.",
                ["inputSchema"] = Schema(new JsonObject { ["minutes"] = Number("Only the last N minutes (default: the whole meeting so far).") }),
                ["annotations"] = ReadOnly(),
            });
            list.Add(new JsonObject
            {
                ["name"] = "list_tasks",
                ["title"] = "List tasks",
                ["description"] = "Tasks Earshot detected in meetings (someone asked for or took on something), newest meeting first: id, title, time, who asked, project, state (new, sent, dismissed).",
                ["inputSchema"] = Schema(new JsonObject
                {
                    ["meeting"] = Text("'current' for the meeting being recorded, or a transcript path; default: the latest meetings."),
                    ["limit"] = Number("Maximum meetings (default 5)."),
                }),
                ["annotations"] = ReadOnly(),
            });
            list.Add(new JsonObject
            {
                ["name"] = "get_task",
                ["title"] = "Get a task",
                ["description"] = "One detected task by its id: what to do, what was said, who asked, what is still unclear, and the meeting lines around it.",
                ["inputSchema"] = Schema(new JsonObject { ["id"] = Text("The task id (e.g. a3f9c2b1), as given in the prompt or by list_tasks.") }, "id"),
                ["annotations"] = ReadOnly(),
            });
        }

        return list;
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

    private StatusSnapshot? Running() => status?.Invoke() is { } snapshot && !snapshot.IsStale(_now()) ? snapshot : null;

    private JsonObject LiveTranscript(JsonObject args)
    {
        var path = Running() is { State: EngineState.Recording, Tasks.LiveTranscript: { } live } ? live : null;
        if (path is null || !File.Exists(path))
        {
            throw new ToolException("No meeting is being recorded and transcribed live right now.");
        }

        var lines = File.ReadAllLines(path);
        if (Integer(args, "minutes") is { } minutes)
        {
            var spoken = lines.Select(l => TranscriptFormat.TryParseLine(l, out var time, out _, out _) && TranscriptWriter.TryParseTime(time, out var at) ? at : (TimeSpan?)null).ToList();
            var last = spoken.Where(t => t is not null).Select(t => t!.Value).DefaultIfEmpty().Max();
            lines = [lines[0], .. lines.Where((_, i) => spoken[i] is { } at && at >= last - TimeSpan.FromMinutes(minutes))];
        }

        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = string.Join("\n", lines.Where(l => l.Length > 0)) }),
            ["isError"] = false,
        };
    }

    private string? CurrentTaskFile() => Running() is { State: EngineState.Recording, Tasks.File: { } file } ? file : null;

    private JsonObject ListTasks(JsonObject args)
    {
        var meeting = String(args, "meeting");
        IEnumerable<string> paths = meeting switch
        {
            null => TaskStore.All(transcriptsDir(), CurrentTaskFile()).Take(Math.Clamp(Integer(args, "limit") ?? 5, 1, 50)),
            "current" => CurrentTaskFile() is { } current ? [current] : throw new ToolException("No meeting is being recorded right now."),
            _ => [TaskStore.PathOf(TranscriptLibrary.Read(transcriptsDir(), meeting)?.Meeting.Path ?? throw new ToolException($"No Earshot transcript at '{meeting}'."))],
        };
        return new JsonObject
        {
            ["meetings"] = new JsonArray(paths.Select(TaskStore.Load).OfType<TaskFile>().Select(f => (JsonNode)new JsonObject
            {
                ["meeting"] = f.Title ?? f.App,
                ["start"] = f.StartedAt.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
                ["transcript"] = f.TranscriptPath,
                ["live"] = f.State != TaskFileState.Done,
                ["tasks"] = new JsonArray(f.Tasks.Select(t => (JsonNode)new JsonObject
                {
                    ["id"] = t.Id,
                    ["title"] = t.Title,
                    ["time"] = t.At,
                    ["requested_by"] = t.RequestedBy,
                    ["project"] = t.Project,
                    ["state"] = t.State.ToString().ToLowerInvariant(),
                }).ToArray()),
            }).ToArray()),
        };
    }

    private JsonObject GetTask(JsonObject args)
    {
        var id = String(args, "id") ?? throw new ToolException("'id' is required.");
        var (file, task) = TaskStore.FindTask(transcriptsDir(), id, CurrentTaskFile()) ?? throw new ToolException($"No task with id '{id}'. Use list_tasks for ids.");
        var text = AgentHandoff.Describe(task, file);
        var around = Around(file, task);
        if (around.Length > 0)
        {
            text += "\nThe meeting around it:\n" + around;
        }

        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = false,
        };
    }

    /// <summary>The lines of the meeting from 2 minutes before the task to 1 minute after it.</summary>
    private string Around(TaskFile file, DetectedTask task)
    {
        // The live transcript only for a task of the meeting still going on, never for an older one.
        var path = file.TranscriptPath is { } transcript && Inside(transcriptsDir(), transcript) ? transcript
            : file.State != TaskFileState.Done ? Running()?.Tasks?.LiveTranscript
            : null;
        if (path is null || !File.Exists(path))
        {
            return "";
        }

        var from = task.Offset - TimeSpan.FromMinutes(2);
        var to = task.Offset + TimeSpan.FromMinutes(1);
        return string.Join("\n", File.ReadLines(path).Where(l =>
            TranscriptFormat.TryParseLine(l, out var time, out _, out _) && TranscriptWriter.TryParseTime(time, out var at) && at >= from && at <= to));
    }

    private static bool Inside(string folder, string path)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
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
