using System.Text.Json.Nodes;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.TaskDetection;
using Earshot.Tests.Support;

namespace Earshot.Tests.TaskDetection;

/// <summary>The MCP tools of task detection: only while it is on, and what an agent reads with them.</summary>
public class TaskMcpTests
{
    private static JsonObject Call(McpServer server, string json) => JsonNode.Parse(server.Handle(json)!)!.AsObject();

    private static JsonObject Tool(McpServer server, string name, string arguments) =>
        Call(server, $$$"""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"{{{name}}}","arguments":{{{arguments}}}}}""")["result"]!.AsObject();

    private static string[] Tools(McpServer server) =>
        [.. Call(server, """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""")["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>())];

    [Fact]
    public void Lists_the_task_tools_only_while_detection_is_on()
    {
        using var temp = new TempDirectory();
        var enabled = false;
        var server = new McpServer(() => temp.Path, tasksEnabled: () => enabled);
        Assert.DoesNotContain("get_task", Tools(server));
        Assert.Equal(-32602, Call(server, """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_task","arguments":{"id":"x"}}}""")["error"]!["code"]!.GetValue<int>());

        enabled = true;
        Assert.Equal(["search_meetings", "list_meetings", "read_meeting", "recording_status", "live_transcript", "list_tasks", "get_task"], Tools(server));
    }

    [Fact]
    public void Gives_a_task_with_the_meeting_lines_around_it_and_the_live_transcript()
    {
        using var temp = new TempDirectory();
        var transcript = temp.Combine("0900-teams.md");
        File.WriteAllLines(transcript, ["# Daily", "", "**[00:00:05] Eu:** Bom dia.", "", "**[00:12:30] Ana:** Adiciona a coluna último vencimento.", "", "**[00:20:00] Eu:** Tchau."]);
        TaskStore.Update(TaskStore.PathOf(transcript), f =>
        {
            f.Title = "Daily";
            f.State = TaskFileState.Done;
            f.TranscriptPath = transcript;
            f.Tasks.Add(new DetectedTask { Id = "a3f9c2b1", Title = "Adicionar coluna", Description = "Na planilha.", At = "00:12:30", RequestedBy = "Ana" });
        }, () => new TaskFile());
        var live = temp.Combine("live.md");
        File.WriteAllLines(live, ["# Daily (live)", "", "**[00:00:05] Eu:** Começando.", "", "**[00:09:00] Ana:** Agora."]);
        var now = DateTimeOffset.Now;
        var snapshot = new StatusSnapshot("1", 1, now, EngineState.Recording, Earshot.Core.Configuration.TriggerMode.MicActivity, "ms-teams", 600, 0, 0, 0, null, 0, null, null, "m", "pt", temp.Path, [],
            Tasks: new TaskDetectionStatus("listening", 0, 0, 1, null, live, "fake", null, false));
        var server = new McpServer(() => temp.Path, () => snapshot, () => now, () => true);

        var text = Tool(server, "get_task", """{"id":"a3f9c2b1"}""")["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("Task a3f9c2b1: Adicionar coluna", text, StringComparison.Ordinal);
        Assert.Contains("[00:12:30] Ana:** Adiciona a coluna", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Tchau", text, StringComparison.Ordinal);

        var tasks = Tool(server, "list_tasks", "{}")["structuredContent"]!["meetings"]![0]!["tasks"]![0]!;
        Assert.Equal("a3f9c2b1", tasks["id"]!.GetValue<string>());

        Assert.Contains("Agora.", Tool(server, "live_transcript", "{}")["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("Começando", Tool(server, "live_transcript", """{"minutes":2}""")["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.True(Tool(server, "get_task", """{"id":"nope"}""")["isError"]!.GetValue<bool>());
    }
}
