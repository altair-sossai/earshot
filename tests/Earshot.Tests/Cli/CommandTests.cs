using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Cli;

/// <summary>The real command line, run in a folder of its own (see <see cref="CliRunner"/>).</summary>
public class CommandTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Status_shows_the_settings_the_meetings_not_transcribed_and_the_latest_transcripts()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(o => o.Retention.Days = 9);
        var store = new SessionStore(options.Output.AudioDir);
        var session = store.Create("ms-teams", Start);
        session.EndedAt = Start.AddMinutes(2);
        session.Status = SessionStatus.Failed;
        session.Error = "the model crashed";
        store.Save(session);
        Directory.CreateDirectory(cli.Combine("transcripts", "2026-12-03"));
        File.WriteAllText(cli.Combine("transcripts", "2026-12-03", "0902-ms-teams.md"), "---\ngenerator: Earshot 0.1.0\n---\n");

        var result = cli.Run("status");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Earshot", result.Output, StringComparison.Ordinal);
        Assert.Contains("delete after 9 day(s)", result.Output, StringComparison.Ordinal);
        Assert.Contains("(missing)", result.Output, StringComparison.Ordinal);
        Assert.Contains("Sessions not transcribed yet", result.Output, StringComparison.Ordinal);
        Assert.Contains(session.Id, result.Output, StringComparison.Ordinal);
        Assert.Contains("the model crashed", result.Output, StringComparison.Ordinal);
        Assert.Contains("'earshot retry' transcribes them again", result.Output, StringComparison.Ordinal);
        Assert.Contains("Recent transcripts", result.Output, StringComparison.Ordinal);
        Assert.Contains("0902-ms-teams.md", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Me, nope")]
    [InlineData(" , ")]
    public void Exporting_recordings_needs_known_audio(string audio)
    {
        using var cli = new CliRunner();
        cli.Configure(_ => { });

        var result = cli.Run("recordings", "export", "--audio", audio);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Choose the audio to save: Meeting, Me, Others.", Flat(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Status_without_pending_meetings_or_transcripts_shows_only_the_settings()
    {
        using var cli = new CliRunner();

        var result = cli.Run("status");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("(defaults, not saved yet)", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Sessions not transcribed yet", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Recent transcripts", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Startup_status_reads_its_own_registry_value()
    {
        using var cli = new CliRunner();

        var result = cli.Run("startup", "status");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Start with Windows: disabled", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Models_list_marks_the_downloaded_and_the_configured_model()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(o => o.Model.Name = "base");
        var model = ModelCatalog.Find("base")!;
        Directory.CreateDirectory(ModelCatalog.Directory(options.Model));
        File.WriteAllText(ModelCatalog.FilePath(options.Model, model), "fake");

        var result = cli.Run("models", "list");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("downloaded (active)", Cell(result, "base", column: 2));
        Assert.Equal("-", Cell(result, "small", column: 2));
        Assert.Contains("Models folder:", result.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The text of one cell of a table the command printed, in the row named <paramref name="row"/>, with the lines it
    /// wraps onto joined: the console width (and so the wrapping) is not the same on every machine.
    /// </summary>
    private static string Cell(CliResult result, string row, int column)
    {
        var rows = result.Output.Split('\n').Select(l => l.Split('│')).Where(c => c.Length > column + 1).ToList();
        var start = rows.FindIndex(c => c[1].Trim() == row);
        Assert.True(start >= 0, $"no row {row}:\n{result.Output}");
        var parts = rows.Skip(start).TakeWhile((c, i) => i == 0 || c[1].Trim().Length == 0).Select(c => c[column + 1].Trim());
        return string.Join(' ', parts.Where(p => p.Length > 0));
    }

    [Fact]
    public void Wrong_input_is_reported_like_every_other_error()
    {
        using var cli = new CliRunner();
        cli.Configure(_ => { });

        var days = cli.Run("cleanup", "--dry-run", "--days", "0");
        var file = cli.Run("transcribe", cli.Combine("missing.wav"));

        Assert.Equal(1, days.ExitCode);
        Assert.StartsWith("✗ --days must be at least 1.", days.Output.TrimStart(), StringComparison.Ordinal);
        Assert.Equal(1, file.ExitCode);
        Assert.StartsWith("✗ File not found:", file.Output.TrimStart(), StringComparison.Ordinal);
        Assert.DoesNotContain("Error:", days.Output + file.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mistyped_option_stops_the_command_instead_of_being_ignored()
    {
        using var cli = new CliRunner();
        cli.Configure(o => o.Retention.Days = 7);
        var old = cli.Combine("transcripts", "2026-01-05", "0900-teams.md");
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllText(old, "---\napp: teams\nstart: 2026-01-05T09:00:00-03:00\ngenerator: Earshot 0.1.0\n---\n");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-60));

        var result = cli.Run("cleanup", "--dryrun"); // meant --dry-run

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("✗ Unknown option 'dryrun'", result.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(old), "nothing is deleted");
        Assert.Contains("No meeting mentions deploy budget.", Flat(cli.Run("search", "deploy", "budget")), StringComparison.Ordinal); // several words are still one query
    }

    [Fact]
    public void Control_commands_without_earshot_running_say_so_and_succeed()
    {
        using var cli = new CliRunner();
        cli.Configure(_ => { });

        foreach (var command in new[] { new[] { "skip", "--yes" }, ["stop"] })
        {
            var result = cli.Run(command);
            Assert.True(result.ExitCode == 0, result.ToString()); // nothing is recorded: what was asked holds
            Assert.Contains("Earshot is not running.", result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Details_key_lists_tests_and_removes_keys_one_mode_at_a_time()
    {
        using var cli = new CliRunner();
        cli.Configure(o => o.Details.Provider = ApiCatalog.AnthropicId);

        var list = cli.Run("details", "key");
        Assert.True(list.ExitCode == 0, list.ToString());
        Assert.Contains("Anthropic (Claude): no key", Flat(list), StringComparison.Ordinal);
        Assert.Contains("Google (Gemini): no key", Flat(list), StringComparison.Ordinal);
        Assert.Contains("Keys are never typed in the command line.", Flat(list), StringComparison.Ordinal);

        var test = cli.Run("details", "key", "openai", "--test"); // no key: nothing is sent
        Assert.True(test.ExitCode == 0, test.ToString());
        Assert.Contains("OpenAI (GPT): no key", Flat(test), StringComparison.Ordinal);
        Assert.DoesNotContain("Anthropic", Flat(test), StringComparison.Ordinal);

        var remove = cli.Run("details", "key", "openai", "--remove");
        Assert.True(remove.ExitCode == 0, remove.ToString());
        Assert.Contains("There was no OpenAI (GPT) key.", Flat(remove), StringComparison.Ordinal);
        Assert.DoesNotContain("Keys are never typed", Flat(remove), StringComparison.Ordinal);

        var removeAll = cli.Run("details", "key", "--remove");
        Assert.Equal(1, removeAll.ExitCode);
        Assert.Contains("Say which provider's key to remove", Flat(removeAll), StringComparison.Ordinal);

        var both = cli.Run("details", "key", "openai", "--test", "--remove"); // never one of them silently
        Assert.NotEqual(0, both.ExitCode);
        Assert.Contains("--test or --remove, not both", Flat(both), StringComparison.Ordinal);

        var unknown = cli.Run("details", "key", "nobody");
        Assert.Equal(1, unknown.ExitCode);
        Assert.Contains("Unknown provider 'nobody'. Valid: anthropic, openai, google.", Flat(unknown), StringComparison.Ordinal);
    }

    [Fact]
    public void Details_models_marks_the_model_in_use_and_the_ones_only_chosen()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(o => o.Details.Provider = ApiCatalog.AnthropicId);

        var result = cli.Run("details", "models");

        Assert.True(result.ExitCode == 0, result.ToString());
        var rows = result.Output.Split('\n');
        string Row(string model) => rows.First(l => l.Contains($" {model} ", StringComparison.Ordinal) && !l.Contains("written by", StringComparison.Ordinal));
        Assert.Contains("in use", Row(options.Details.ApiModel(ApiCatalog.AnthropicId)), StringComparison.Ordinal);
        Assert.Contains("chosen", Row(options.Details.ApiModel(ApiCatalog.OpenAIId)), StringComparison.Ordinal);
        Assert.Contains("Details are written by: Anthropic", Flat(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Details_run_says_what_is_wrong_before_writing_anything()
    {
        using var cli = new CliRunner();
        cli.Configure(_ => { });

        Assert.Contains("Unknown provider 'nobody'. Valid: local, anthropic, openai, google.", Flat(cli.Run("details", "run", "--provider", "nobody")), StringComparison.Ordinal);
        Assert.Contains("Unknown language model 'nope'. Valid: ", Flat(cli.Run("details", "run", "--model", "nope")), StringComparison.Ordinal);
        Assert.Contains("Unknown language model 'nope'. Valid: ", Flat(cli.Run("details", "download", "nope")), StringComparison.Ordinal);
        Assert.Contains("is not a model ID", Flat(cli.Run("details", "run", "--provider", "anthropic", "--model", "not an id!")), StringComparison.Ordinal);
        Assert.Contains("is not downloaded: run 'earshot details download'", Flat(cli.Run("details", "run")), StringComparison.Ordinal);
    }

    [Fact]
    public void Models_move_moves_the_files_and_saves_the_new_folder()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(o => o.Model.Name = "base");
        var model = ModelCatalog.Find("base")!;
        Directory.CreateDirectory(ModelCatalog.Directory(options.Model));
        File.WriteAllText(ModelCatalog.FilePath(options.Model, model), "fake model");
        var target = cli.Combine("elsewhere", "models");

        var result = cli.Run("models", "move", target);

        Assert.True(result.ExitCode == 0, result.ToString());
        Assert.Contains("Models folder is now", result.Output, StringComparison.Ordinal);
        Assert.Equal(target, cli.Options.Model.Directory);
        Assert.Equal("fake model", File.ReadAllText(Path.Combine(target, Path.GetFileName(ModelCatalog.FilePath(options.Model, model)))));
        Assert.False(File.Exists(ModelCatalog.FilePath(options.Model, model)));
    }

    [Fact]
    public void Moving_folders_waits_for_earshot_to_be_closed()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(_ => { });
        using var running = new Mutex(initiallyOwned: true, EarshotPaths.KernelObjectName("Run", cli.Home)); // another Earshot of this folder

        var models = cli.Run("models", "move", cli.Combine("elsewhere", "models"));
        var recordings = cli.Run("recordings", "move", cli.Combine("elsewhere", "recordings"));
        var cuda = cli.Run("gpu", "remove");

        Assert.Equal((1, 1, 1), (models.ExitCode, recordings.ExitCode, cuda.ExitCode));
        Assert.Contains("Close Earshot first (the models may be in use), then run this command again.", Flat(models), StringComparison.Ordinal);
        Assert.Contains("Close Earshot first (it may be recording), then run this command again.", Flat(recordings), StringComparison.Ordinal);
        Assert.Contains("Close Earshot first (it may have the CUDA runtime loaded), then run this command again.", Flat(cuda), StringComparison.Ordinal);
        Assert.Equal(options.Model.Directory, cli.Options.Model.Directory);
        Assert.Equal(options.Output.AudioDir, cli.Options.Output.AudioDir);
    }

    [Fact]
    public void Recordings_move_moves_the_meetings_and_saves_the_new_folder()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(_ => { });
        var store = new SessionStore(options.Output.AudioDir);
        var session = store.Create("ms-teams", Start);
        AudioFactory.WriteSilentWav(Path.Combine(session.Directory, "me.wav"), TimeSpan.FromSeconds(1));
        var target = cli.Combine("elsewhere", "recordings");

        var result = cli.Run("recordings", "move", target);

        Assert.True(result.ExitCode == 0, result.ToString());
        Assert.Contains("(1 recording(s) moved)", result.Output, StringComparison.Ordinal);
        Assert.Equal(target, cli.Options.Output.AudioDir);
        Assert.True(File.Exists(Path.Combine(target, session.Id, "me.wav")));
        Assert.False(Directory.Exists(session.Directory));
    }

    [Fact]
    public void Recordings_export_saves_the_audio_next_to_the_transcript_and_links_it()
    {
        using var cli = new CliRunner();
        var options = cli.Configure(_ => { });
        var store = new SessionStore(options.Output.AudioDir);
        var session = store.Create("ms-teams", Start);
        session.EndedAt = Start.AddSeconds(3);
        session.Tracks.Add(new SessionTrack(TrackKind.Me, "me.wav"));
        session.Tracks.Add(new SessionTrack(TrackKind.Others, "others.wav"));
        AudioFactory.WriteSpeechLikeWav(Path.Combine(session.Directory, "me.wav"), TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        AudioFactory.WriteSpeechLikeWav(Path.Combine(session.Directory, "others.wav"), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1), TimeSpan.Zero);
        var transcript = cli.Combine("transcripts", "2026-12-03", "0902-ms-teams.md");
        Directory.CreateDirectory(Path.GetDirectoryName(transcript)!);
        File.WriteAllText(transcript, "---\napp: ms-teams\ngenerator: Earshot 0.1.0\n---\n\n# Transcript ms-teams 2026-12-03 09:02\n\n**[00:00:01] Me:** Hello.\n");
        session.Status = SessionStatus.Done;
        session.TranscriptPath = transcript;
        store.Save(session);

        var unknown = cli.Run("recordings", "export", "--audio", "Everyone");
        Assert.Equal(1, unknown.ExitCode);
        Assert.Contains("Choose the audio to save: Meeting, Me, Others.", unknown.Output, StringComparison.Ordinal);

        var result = cli.Run("recordings", "export", "--audio", "Meeting, me", "--format", "Wav");

        Assert.True(result.ExitCode == 0, result.ToString());
        Assert.Contains("Saved the audio of 1 meeting(s)", result.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(cli.Combine("transcripts", "2026-12-03", "0902-ms-teams.wav")));
        Assert.True(File.Exists(cli.Combine("transcripts", "2026-12-03", "0902-ms-teams.me.wav")));
        Assert.Contains("0902-ms-teams.wav", File.ReadAllText(transcript), StringComparison.Ordinal);

        var again = cli.Run("recordings", "export");
        Assert.Contains("Every transcript with a recording already has its audio next to it.", again.Output, StringComparison.Ordinal);
    }

    /// <summary>The output with the console's line wrapping undone.</summary>
    private static string Flat(CliResult result) => System.Text.RegularExpressions.Regex.Replace(result.Output, @"[ \t]*\r?\n", " ");
}
