using Earshot.Core.Audio;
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
        Assert.Contains("downloaded (active)", result.Output, StringComparison.Ordinal);
        Assert.Contains("Models folder:", result.Output, StringComparison.Ordinal);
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
}
