using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Retention;
using Earshot.Tests.Output;
using Earshot.Tests.Support;

namespace Earshot.Tests.Details;

public class MeetingDetailsTests
{
    [Fact]
    public void Reads_the_details_an_agent_wrote_at_the_top_of_a_summary()
    {
        var details = MeetingDetailsFile.ParseFrontMatter(
        [
            "---",
            "subject: \"Daily do STOMP: status e \\\"Progress Tracker\\\"\"",
            "tags: [STOMP, Braskem, \"Progress Tracker\", 'UAT, homologação']",
            "people:",
            "  - Altair",
            "  - \"Eduardo (Edu)\"",
            "summary: Reunião diária rápida. # comentário",
            "language: pt",
            "---",
            "# Daily do STOMP",
        ]);

        Assert.NotNull(details);
        Assert.Equal("Daily do STOMP: status e \"Progress Tracker\"", details.Subject);
        Assert.Equal(["STOMP", "Braskem", "Progress Tracker", "UAT, homologação"], details.Tags);
        Assert.Equal(["Altair", "Eduardo (Edu)"], details.People);
        Assert.Equal("Reunião diária rápida.", details.Summary);
        Assert.Equal(DetailsSource.Agent, details.Source);
    }

    [Fact]
    public void A_summary_without_front_matter_or_never_closed_has_no_details()
    {
        Assert.Null(MeetingDetailsFile.ParseFrontMatter(["# Resumo", "subject: x"]));
        Assert.Null(MeetingDetailsFile.ParseFrontMatter(["---", "subject: x", "# Resumo"]));
        Assert.Null(MeetingDetailsFile.ParseFrontMatter([]));
        var empty = MeetingDetailsFile.ParseFrontMatter(["---", "generator: Earshot 0.1.20", "---"]);
        Assert.True(empty is null || empty.IsEmpty);
    }

    [Fact]
    public void Cleans_values_drops_repeats_and_caps_lengths()
    {
        var long_ = string.Join(' ', Enumerable.Repeat("palavra", 200));
        var details = MeetingDetails.Clean("  Assunto \n com  espaços ", ["#NFS-e", "nfs-e", " ", null, "SEFIN"], ["Ana", "ána"], long_, DetailsSource.Local);

        Assert.Equal("Assunto com espaços", details.Subject);
        Assert.Equal(["NFS-e", "SEFIN"], details.Tags);
        Assert.Equal(["Ana"], details.People);
        Assert.True(details.Summary!.Length <= MeetingDetails.MaxSummary);
        Assert.EndsWith("…", details.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void The_agents_details_win_and_the_local_ones_fill_the_gaps()
    {
        using var temp = new TempDirectory();
        var transcript = temp.Combine("0900-teams.md");
        File.WriteAllText(transcript, "x");
        var summary = MeetingSummary.PathOf(transcript);
        File.WriteAllText(summary, "---\nsubject: Do agente\ntags: [A]\n---\n# Resumo\n");
        MeetingDetailsFile.Write(transcript, MeetingDetails.Clean("Local", ["B"], ["Ana"], "Resumo local.", DetailsSource.Local, "qwen3.5-4b"));

        var both = MeetingDetailsFile.Load(transcript, summary);
        Assert.NotNull(both);
        Assert.Equal(("Do agente", "A", "Ana", "Resumo local."), (both.Subject, both.Tags.Single(), both.People.Single(), both.Summary));
        Assert.Equal(DetailsSource.Agent, both.Source);

        Assert.Equal("Local", MeetingDetailsFile.Load(transcript, summary, fromSummary: false)!.Subject);
        Assert.Equal(["A"], MeetingDetailsFile.Load(transcript, summary, local: false)!.Tags);
        Assert.Null(MeetingDetailsFile.Load(transcript, summary, fromSummary: false, local: false));

        var stored = MeetingDetailsFile.Read(transcript)!;
        Assert.Equal(("qwen3.5-4b", DetailsSource.Local), (stored.Model, stored.Source));
        Assert.Equal(Path.Combine(temp.Path, "0900-teams.details.json"), MeetingDetailsFile.PathOf(transcript));

        File.WriteAllText(MeetingDetailsFile.PathOf(transcript), "{ broken");
        Assert.Null(MeetingDetailsFile.Read(transcript));
    }

    [Fact]
    public void The_library_lists_and_searches_meetings_by_their_details()
    {
        using var library = new SampleLibrary();
        File.WriteAllText(MeetingSummary.PathOf(library.Teams), "---\nsubject: Contrato da Braskem\ntags: [Braskem, contrato]\npeople: [Ana]\nsummary: Deploy adiado.\n---\n# Resumo\n\nDecisão: adiar.\n");
        MeetingDetailsFile.Write(library.Zoom, MeetingDetails.Clean("Weekly sync", ["Kubernetes"], ["Bob"], "Shipping on Friday.", DetailsSource.Local));

        var all = TranscriptLibrary.List(library.Dir, new MeetingFilter());
        Assert.Equal("Weekly sync", all[0].Details!.Subject);
        Assert.Equal("Contrato da Braskem", all[1].Details!.Subject);
        Assert.All(TranscriptLibrary.List(library.Dir, new MeetingFilter(AgentDetails: false, LocalDetails: false)), m => Assert.Null(m.Details));

        // A tag or a person finds the meeting even when the transcript never says it.
        Assert.Equal([library.Zoom], TranscriptLibrary.Search(library.Dir, "kubernetes", new MeetingFilter()).Select(h => h.Meeting.Path));
        Assert.Equal([library.Teams], TranscriptLibrary.Search(library.Dir, "braskem ana", new MeetingFilter()).Select(h => h.Meeting.Path));
        Assert.Empty(TranscriptLibrary.Search(library.Dir, "kubernetes", new MeetingFilter(LocalDetails: false)));

        // The summary's front matter is not shown as a matching line.
        var hit = Assert.Single(TranscriptLibrary.Search(library.Dir, "braskem", new MeetingFilter()));
        Assert.DoesNotContain(hit.Lines, l => l.Text.StartsWith("subject:", StringComparison.Ordinal) || l.Text.StartsWith("tags:", StringComparison.Ordinal));

        Assert.Null(TranscriptLibrary.Describe(MeetingSummary.PathOf(library.Teams)));
        Assert.Null(TranscriptLibrary.Describe(library.Zoom)!.Details);
    }

    [Fact]
    public void Retention_deletes_the_details_with_their_transcript()
    {
        using var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Output.AudioDir = temp.Combine("audio");
        options.Retention.Days = 7;
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var start = now.AddDays(-10);
        var old = TranscriptWriter.Write(options.Output, new TranscriptMetadata("teams", start, start.AddMinutes(30), "pt", "m", null), []);
        File.SetLastWriteTimeUtc(old, start.UtcDateTime);
        var details = MeetingDetailsFile.Write(old, MeetingDetails.Clean("Assunto", [], [], null, DetailsSource.Local));

        Assert.False(RetentionService.IsEarshotTranscript(details));
        RetentionService.Run(options, now);

        Assert.False(File.Exists(old));
        Assert.False(File.Exists(details));
    }
}
