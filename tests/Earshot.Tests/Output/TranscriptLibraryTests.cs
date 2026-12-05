using System.Text.Json.Nodes;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Output;

/// <summary>A transcripts folder with two meetings (Markdown with a summary, and text) and a note that is not Earshot's.</summary>
internal sealed class SampleLibrary : IDisposable
{
    public static readonly TimeSpan Zone = TimeSpan.FromHours(-3);

    private readonly TempDirectory _temp = new();

    public SampleLibrary()
    {
        Directory.CreateDirectory(_temp.Combine("2026-12-01"));
        Directory.CreateDirectory(_temp.Combine("2026-12-03"));

        var teamsStart = new DateTimeOffset(2026, 12, 1, 9, 0, 0, Zone);
        File.WriteAllText(Teams, TranscriptWriter.RenderMarkdown(
            new TranscriptMetadata("ms-teams", teamsStart, teamsStart.AddMinutes(30), "pt", "large-v3", "Cuda", Title: "Revisão do \"contrato\""),
            [
                Segment(60, "Me", "Vamos fazer o deploy amanhã."),
                Segment(90, "Speaker 1", "A nota fiscal está atrasada."),
                Segment(120, "Me", "Combinado."),
            ]));
        File.WriteAllText(MeetingSummary.PathOf(Teams), "# Resumo\n\n- Decisão: adiar o deploy para sexta.\n");

        var zoomStart = new DateTimeOffset(2026, 12, 3, 14, 0, 0, Zone);
        File.WriteAllText(Zoom, TranscriptWriter.RenderText(
            new TranscriptMetadata("zoom", zoomStart, zoomStart.AddMinutes(45), "en", "large-v3", "Cuda"),
            [Segment(5, "Others", "We ship the deploy on Friday."), Segment(9, "Me", "Sounds good.")]));

        File.WriteAllText(_temp.Combine("notes.md"), "# My notes\n\ndeploy checklist\n");
    }

    public string Dir => _temp.Path;

    public string Teams => _temp.Combine("2026-12-01", "0900-ms-teams-revisao.md");

    public string Zoom => _temp.Combine("2026-12-03", "1400-zoom.txt");

    public static DateTimeOffset Now => new(2026, 12, 4, 10, 0, 0, Zone);

    public void Dispose() => _temp.Dispose();

    private static TranscriptSegment Segment(int seconds, string speaker, string text) =>
        new(TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(seconds + 3), speaker, text);
}

public class TranscriptLibraryTests
{
    [Fact]
    public void Lists_earshot_transcripts_newest_first_with_their_header()
    {
        using var library = new SampleLibrary();

        var all = TranscriptLibrary.List(library.Dir, new MeetingFilter());

        Assert.Equal([library.Zoom, library.Teams], all.Select(m => m.Path));
        var teams = all[1];
        Assert.Equal("ms-teams", teams.App);
        Assert.Equal("Revisão do \"contrato\"", teams.Title);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 9, 0, 0, SampleLibrary.Zone), teams.Start);
        Assert.Equal(TimeSpan.FromMinutes(30), teams.Duration);
        Assert.Equal("pt", teams.Language);
        Assert.Equal(MeetingSummary.PathOf(library.Teams), teams.SummaryPath);
        var zoom = all[0];
        Assert.Equal(("zoom", "en", TimeSpan.FromMinutes(45)), (zoom.App, zoom.Language, zoom.Duration!.Value));
        Assert.Null(zoom.SummaryPath);

        Assert.Equal([library.Teams], TranscriptLibrary.List(library.Dir, new MeetingFilter(App: "contrato")).Select(m => m.Path));
        Assert.Equal([library.Zoom], TranscriptLibrary.List(library.Dir, new MeetingFilter(Since: new DateTimeOffset(2026, 12, 2, 0, 0, 0, SampleLibrary.Zone))).Select(m => m.Path));
        Assert.Single(TranscriptLibrary.List(library.Dir, new MeetingFilter(Limit: 1)));
    }

    [Fact]
    public void Search_needs_every_term_ignores_accents_and_reads_summaries()
    {
        using var library = new SampleLibrary();

        var deploy = TranscriptLibrary.Search(library.Dir, "deploy", new MeetingFilter());
        Assert.Equal([library.Zoom, library.Teams], deploy.Select(h => h.Meeting.Path)); // notes.md is not a transcript

        var teams = deploy[1];
        Assert.Equal(2, teams.TotalMatches);
        Assert.Equal(("00:01:00", "Me", false), (teams.Lines[0].Time, teams.Lines[0].Speaker, teams.Lines[0].FromSummary));
        Assert.True(teams.Lines[1].FromSummary);
        Assert.Contains("adiar o deploy", teams.Lines[1].Text, StringComparison.Ordinal);

        Assert.Equal("Speaker 1", Assert.Single(Assert.Single(TranscriptLibrary.Search(library.Dir, "ATRASADA \"nota fiscal\"", new MeetingFilter())).Lines).Speaker);
        Assert.Single(TranscriptLibrary.Search(library.Dir, "decisao amanha", new MeetingFilter())); // summary + transcript, accents ignored
        Assert.Empty(TranscriptLibrary.Search(library.Dir, "\"fiscal nota\"", new MeetingFilter()));
        Assert.Empty(TranscriptLibrary.Search(library.Dir, "deploy kubernetes", new MeetingFilter()));
        Assert.Single(TranscriptLibrary.Search(library.Dir, "deploy", new MeetingFilter(App: "zoom")));
    }

    [Fact]
    public void Reads_only_transcripts_inside_the_folder()
    {
        using var library = new SampleLibrary();

        var read = TranscriptLibrary.Read(library.Dir, Path.Combine("2026-12-01", "0900-ms-teams-revisao.md"));
        Assert.NotNull(read);
        Assert.Contains("A nota fiscal está atrasada.", read.Value.Transcript, StringComparison.Ordinal);
        Assert.Contains("adiar o deploy", read.Value.Summary, StringComparison.Ordinal);

        Assert.Null(TranscriptLibrary.Read(library.Dir, MeetingSummary.PathOf(library.Teams)));
        Assert.Null(TranscriptLibrary.Read(library.Dir, Path.Combine(library.Dir, "notes.md")));
        Assert.Null(TranscriptLibrary.Read(library.Dir, Path.Combine("..", "elsewhere.md")));
        Assert.Null(TranscriptLibrary.Read(library.Dir, @"C:\Windows\win.ini"));
    }

    [Theory]
    [InlineData("2026-12-01", false, "2026-12-01T00:00:00-03:00")]
    [InlineData("2026-12-01", true, "2026-12-01T23:59:59.9999999-03:00")]
    [InlineData("2026-12-01 14:30", false, "2026-12-01T14:30:00-03:00")]
    [InlineData("today", false, "2026-12-04T00:00:00-03:00")]
    [InlineData("ontem", true, "2026-12-03T23:59:59.9999999-03:00")]
    [InlineData("7d", false, "2026-11-27T10:00:00-03:00")]
    [InlineData("2w", false, "2026-11-20T10:00:00-03:00")]
    [InlineData("3m", false, "2026-09-04T10:00:00-03:00")]
    [InlineData("12h", false, "2026-12-03T22:00:00-03:00")]
    public void Understands_dates_and_periods(string text, bool endOfDay, string expected) =>
        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), TranscriptLibrary.ParseWhen(text, SampleLibrary.Now, endOfDay));

    [Fact]
    public void Rejects_what_is_not_a_date() => Assert.Null(TranscriptLibrary.ParseWhen("last tuesday", SampleLibrary.Now));

    [Fact]
    public void Meetings_without_details_come_oldest_first()
    {
        using var library = new SampleLibrary();

        // The Teams meeting gets an agent's summary with details: they count only when asked to.
        File.WriteAllText(MeetingSummary.PathOf(library.Teams), "---\nsubject: Contrato\ntags: [deploy]\n---\n# Resumo\n");
        Assert.Equal([library.Teams, library.Zoom], TranscriptLibrary.WithoutDetails(library.Dir, agentDetails: false));
        Assert.Equal([library.Zoom], TranscriptLibrary.WithoutDetails(library.Dir, agentDetails: true));
        Assert.Equal([library.Zoom], TranscriptLibrary.WithoutDetails(library.Dir, agentDetails: false, since: new DateTimeOffset(2026, 12, 2, 0, 0, 0, SampleLibrary.Zone)));

        MeetingDetailsFile.Write(library.Teams, MeetingDetails.Clean("Contrato", [], [], null, DetailsSource.Local, "qwen3.5-4b"));

        Assert.Equal([library.Zoom], TranscriptLibrary.WithoutDetails(library.Dir, agentDetails: false));
        Assert.Equal([library.Teams, library.Zoom], TranscriptLibrary.WithoutDetails(library.Dir, agentDetails: false, again: true)); // --force
    }
}

public class McpServerTests
{
    private static JsonObject Call(McpServer server, string json) => JsonNode.Parse(server.Handle(json)!)!.AsObject();

    private static JsonObject Tool(McpServer server, string name, string arguments) =>
        Call(server, $$$"""{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"{{{name}}}","arguments":{{{arguments}}}}}""")["result"]!.AsObject();

    [Fact]
    public void Initializes_and_lists_its_read_only_tools()
    {
        using var library = new SampleLibrary();
        var server = new McpServer(() => library.Dir);

        var init = Call(server, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        Assert.Equal(1, init["id"]!.GetValue<int>());
        Assert.Equal("2025-03-26", init["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("earshot", init["result"]!["serverInfo"]!["name"]!.GetValue<string>());

        Assert.Null(server.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));

        var tools = Call(server, """{"jsonrpc":"2.0","id":"a","method":"tools/list"}""")["result"]!["tools"]!.AsArray();
        Assert.Equal(["search_meetings", "list_meetings", "read_meeting", "recording_status"], tools.Select(t => t!["name"]!.GetValue<string>()));
        Assert.All(tools, t => Assert.True(t!["annotations"]!["readOnlyHint"]!.GetValue<bool>()));
    }

    [Fact]
    public void Searches_lists_and_reads_meetings()
    {
        using var library = new SampleLibrary();
        var server = new McpServer(() => library.Dir, now: () => SampleLibrary.Now);

        var search = Tool(server, "search_meetings", """{"query":"deploy","since":"2026-12-02"}""");
        Assert.False(search["isError"]!.GetValue<bool>());
        var result = Assert.Single(search["structuredContent"]!["results"]!.AsArray())!;
        Assert.Equal(library.Zoom, result["path"]!.GetValue<string>());
        Assert.Equal("Others", result["lines"]![0]!["speaker"]!.GetValue<string>());
        Assert.Contains("We ship the deploy", search["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);

        var list = Tool(server, "list_meetings", """{"limit":5}""")["structuredContent"]!["meetings"]!.AsArray();
        Assert.Equal(2, list.Count);
        Assert.Equal("Revisão do \"contrato\"", list[1]!["title"]!.GetValue<string>());
        Assert.Equal(30, list[1]!["duration_minutes"]!.GetValue<double>());

        var read = Tool(server, "read_meeting", $$"""{"path":{{JsonValue.Create(library.Teams).ToJsonString()}}}""");
        var content = read["content"]!.AsArray();
        Assert.Equal(2, content.Count); // transcript, then summary
        Assert.Contains("Combinado.", content[0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.StartsWith("Summary (0900-ms-teams-revisao.summary.md)", content[1]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_errors_without_stopping()
    {
        using var library = new SampleLibrary();
        var server = new McpServer(() => library.Dir, status: () => null);

        Assert.True(Tool(server, "read_meeting", """{"path":"C:\\Windows\\win.ini"}""")["isError"]!.GetValue<bool>());
        Assert.True(Tool(server, "search_meetings", """{"query":"x","since":"someday"}""")["isError"]!.GetValue<bool>());
        Assert.False(Tool(server, "recording_status", "{}")["structuredContent"]!["running"]!.GetValue<bool>());
        Assert.Equal(-32601, Call(server, """{"jsonrpc":"2.0","id":2,"method":"resources/list"}""")["error"]!["code"]!.GetValue<int>());
        Assert.Equal(-32602, Call(server, """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"delete_everything"}}""")["error"]!["code"]!.GetValue<int>());
        Assert.Equal(-32700, Call(server, "{not json")["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public void Reports_what_the_recorder_is_doing()
    {
        using var library = new SampleLibrary();
        var snapshot = new StatusSnapshot(
            "0.1.24", 1, SampleLibrary.Now, EngineState.Recording, Earshot.Core.Configuration.TriggerMode.MicActivity, "ms-teams", 754, 0, 0, 1, null, 0,
            library.Teams, null, "large-v3", "pt", library.Dir, []);
        var server = new McpServer(() => library.Dir, () => snapshot, () => SampleLibrary.Now.AddSeconds(2));

        var status = Tool(server, "recording_status", "{}")["structuredContent"]!;
        Assert.True(status["running"]!.GetValue<bool>());
        Assert.Equal("ms-teams", status["recording_app"]!.GetValue<string>());
        Assert.Equal(12.6, status["recording_minutes"]!.GetValue<double>());
        Assert.Equal(1, status["waiting_for_transcription"]!.GetValue<int>());
    }

    [Fact]
    public async Task Answers_each_request_on_its_own_line()
    {
        using var library = new SampleLibrary();
        var server = new McpServer(() => library.Dir);
        var input = new StringReader("""
            {"jsonrpc":"2.0","id":1,"method":"ping"}

            {"jsonrpc":"2.0","method":"notifications/initialized"}
            {"jsonrpc":"2.0","id":2,"method":"tools/list"}
            """);
        var output = new StringWriter();

        await server.RunAsync(input, output, CancellationToken.None);

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal("""{"jsonrpc":"2.0","id":1,"result":{}}""", lines[0]);
    }
}
