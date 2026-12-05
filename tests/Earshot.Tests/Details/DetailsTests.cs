using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Retention;
using Earshot.Core.Transcription;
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
        var options = TestOptions.In(temp);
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

public class DetailsPromptTests
{
    private const string Markdown = """
        ---
        app: ms-teams
        start: 2026-12-03T09:02:52-03:00
        ---

        # Transcript 2026-12-03 09:02 (ms-teams)

        **[00:00:02] Pessoa 1:** Bom dia.

        **[00:00:05] Pessoa 1:** Vamos falar da SEFIN.

        ![Screenshot 00:00:09 - Nota do Milhão - Edge](0902-ms-teams/00-00-09.png)

        **[00:00:11] Eu:** Combinado, Túlio.

        **[01:02:03] Pessoa 2:** Até amanhã.
        """;

    [Fact]
    public void Compacts_the_transcript_joining_a_speakers_lines()
    {
        var compact = DetailsPrompt.Compact(Markdown).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Equal(
            "[00:02] Pessoa 1: Bom dia. Vamos falar da SEFIN.\n" +
            "[00:09] (screenshot: Nota do Milhão - Edge)\n" +
            "[00:11] Eu: Combinado, Túlio.\n" +
            "[01:02:03] Pessoa 2: Até amanhã.\n",
            compact);
        Assert.Equal("[00:12] Others: Hi.\n", DetailsPrompt.Compact("Transcript 2026-12-03 09:02 - 09:30 (zoom, en, m)\n\n[00:00:12] Others: Hi.\n").Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Splits_long_transcripts_at_line_breaks()
    {
        var lines = Enumerable.Range(0, 100).Select(i => $"[00:{i:00}] Eu: frase número {i}.").ToList();
        var compact = string.Join(Environment.NewLine, lines) + Environment.NewLine;

        var parts = DetailsPrompt.Split(compact, 3);

        Assert.Equal(3, parts.Count);
        Assert.Equal(compact, string.Concat(parts));
        Assert.All(parts, p => Assert.InRange(p.Length, compact.Length / 4, compact.Length / 2));
        Assert.Equal([compact], DetailsPrompt.Split(compact, 1));
    }

    [Fact]
    public void Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags()
    {
        var options = new EarshotOptions();
        options.Output.MeLabel = "Eu";
        options.Output.OthersLabel = "Outros";
        options.Output.SpeakerLabelTemplate = "Pessoa {n}";
        var transcript = DetailsPrompt.Compact(Markdown);
        const string answer = """
            Here it is: {"subject": "Status da SEFIN", "tags": ["SEFIN", "reunião", "Túlio", "Nota do Milhão"],
             "people": ["Tulio", "Eu", "Pessoa 2", "Speaker 3", "Bruna", "Outros"], "summary": "Falaram da SEFIN."}
            """;

        var details = DetailsPrompt.Parse(answer, options, "qwen3.5-4b", transcript);

        Assert.Equal("Status da SEFIN", details.Subject);
        Assert.Equal(["Tulio"], details.People); // said ("Túlio"); Bruna never was; labels are not people
        Assert.Equal(["SEFIN", "Nota do Milhão"], details.Tags);
        Assert.Equal(("qwen3.5-4b", DetailsSource.Local), (details.Model, details.Source));
        Assert.Throws<InvalidDataException>(() => DetailsPrompt.Parse("no json here", options, "m"));
        Assert.Throws<InvalidDataException>(() => DetailsPrompt.Parse("{ \"subject\": ", options, "m"));
    }

    [Fact]
    public void Prompts_name_the_language_vocabulary_and_part()
    {
        var options = new EarshotOptions();
        options.Transcription.Vocabulary = ["SEFIN", "Braskem"];
        var meeting = new MeetingEntry("x.md", "ms-teams", "Daily", new DateTimeOffset(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3)), TimeSpan.FromMinutes(10), "pt", null);

        Assert.Contains("in Portuguese", DetailsPrompt.System("pt"), StringComparison.Ordinal);
        Assert.Contains("the language of the transcript", DetailsPrompt.System("auto"), StringComparison.Ordinal);
        var user = DetailsPrompt.User(meeting, options, "[00:01] Eu: oi", 1, 3);
        Assert.Contains("SEFIN, Braskem", user, StringComparison.Ordinal);
        Assert.Contains("\"Daily\"", user, StringComparison.Ordinal);
        Assert.Contains("10 min", user, StringComparison.Ordinal);
        Assert.Contains("part 2 of 3", user, StringComparison.Ordinal);
    }

    [Fact]
    public void A_local_model_not_downloaded_points_to_the_ai_summaries_page()
    {
        using var temp = new TempDirectory();
        var options = TestOptions.In(temp);

        var problem = DetailsGenerator.Problem(options);

        Assert.Contains("is not downloaded (download it on the AI summaries page", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Combining_the_parts_keeps_a_title_or_summary_that_says_transcript()
    {
        var options = new EarshotOptions();
        options.Transcription.Vocabulary = ["Transcript:"];
        var meeting = new MeetingEntry("x.md", "ms-teams", "Review Transcript: v2", new DateTimeOffset(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3)), TimeSpan.FromMinutes(90), "en", null);
        MeetingDetails[] parts =
        [
            new("Exports", ["export"], ["Ana"], "Transcript: the export format was agreed.", DetailsSource.Local),
            new("Billing", ["billing"], ["Bruno"], "Invoices move to monthly.", DetailsSource.Local),
        ];

        var user = DetailsPrompt.Combine(meeting, options, parts);

        Assert.Contains("\"Review Transcript: v2\"", user, StringComparison.Ordinal);
        Assert.Contains("(only for spelling; not who took part): Transcript:.", user, StringComparison.Ordinal);
        Assert.Contains("summary: Transcript: the export format was agreed.", user, StringComparison.Ordinal);
        Assert.Single(user.Split('\n'), l => l.StartsWith("This meeting was long, so it was read in parts.", StringComparison.Ordinal));
        Assert.DoesNotContain("\nTranscript:", user, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_transcript_is_prepared_once_for_the_local_model_and_the_providers()
    {
        using var temp = new TempDirectory();
        var options = new EarshotOptions();
        options.Transcription.Language = "en";
        var path = temp.Combine("0902-ms-teams.md");
        File.WriteAllText(path, TranscriptWriter.RenderMarkdown(
            new TranscriptMetadata("ms-teams", new DateTimeOffset(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3)), new DateTimeOffset(2026, 12, 3, 9, 30, 0, TimeSpan.FromHours(-3)), "pt", "m", null),
            [new TranscriptSegment(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), "Eu", "Bom dia.")]));

        var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(path, options, CancellationToken.None);

        Assert.Equal(("ms-teams", "pt"), (meeting.App, meeting.Language));
        Assert.Equal(DetailsPrompt.Compact(File.ReadAllText(path)), compact);
        Assert.Equal(DetailsPrompt.System("pt"), system); // the meeting's language wins over the configured one

        File.WriteAllText(path, TranscriptWriter.RenderMarkdown(new TranscriptMetadata("zoom", meeting.Start, meeting.Start.AddMinutes(1), "auto", "m", null), []));
        Assert.Equal("(no speech was detected)", (await DetailsPrompt.PrepareAsync(path, options, CancellationToken.None)).Compact);

        File.WriteAllText(path, "# My notes");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => DetailsPrompt.PrepareAsync(path, options, CancellationToken.None));
        Assert.Equal("0902-ms-teams.md is not an Earshot transcript.", error.Message);
    }
}

public class DetailsSettingsTests
{
    [Fact]
    public void Defaults_show_details_read_agents_and_do_not_generate()
    {
        var details = new EarshotOptions().Details;
        Assert.True(details.ShowInList);
        Assert.True(details.FromSummary);
        Assert.False(details.Generate);
        Assert.True(details.UseGpu);
        Assert.NotNull(DetailsCatalog.Find(details.Model));
    }

    [Fact]
    public void Rejects_an_unknown_model_and_applies_changes_live()
    {
        var options = new EarshotOptions();
        options.Details.Model = "gpt-9";
        Assert.Contains(ConfigValidator.Validate(options), e => e.StartsWith("Details.Model", StringComparison.Ordinal));

        var running = new EarshotOptions();
        var fresh = new EarshotOptions();
        fresh.Details.Generate = true;
        var result = LiveConfig.Apply(running, fresh);
        Assert.Contains("Details.Generate", result.Applied);
        Assert.True(running.Details.Generate);
    }

    [Fact]
    public void Every_download_is_pinned_and_llama_cpp_keeps_only_the_server()
    {
        Assert.All(DetailsCatalog.Models.Append(DetailsCatalog.Runtime), m =>
        {
            Assert.Equal(64, m.Sha256.Length);
            Assert.Equal("https", m.Uri.Scheme);
            Assert.True(m.Size > 0);
        });
        Assert.Contains(DetailsCatalog.RuntimeFolder.Replace("llama.cpp-", "", StringComparison.Ordinal), DetailsCatalog.Runtime.Uri.ToString(), StringComparison.Ordinal);

        Assert.True(DetailsSetup.Needed("llama-server.exe"));
        Assert.True(DetailsSetup.Needed("llama-server-impl.dll"));
        Assert.True(DetailsSetup.Needed("ggml-vulkan.dll"));
        Assert.True(DetailsSetup.Needed("LICENSE-LLVM-OpenMP"));
        Assert.False(DetailsSetup.Needed("llama-cli.exe"));
        Assert.False(DetailsSetup.Needed("llama-bench-impl.dll"));
        Assert.False(DetailsSetup.Needed("sub/ggml.dll"));

        Assert.True(ModelCatalog.IsModelFile("Qwen3.5-4B-Q4_K_M.gguf"));
        Assert.False(ModelCatalog.IsModelFile("something.gguf"));
    }
}
