using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

public class SessionHookTests
{
    private static SessionInfo Session() => new()
    {
        Id = "20261204-151200",
        App = "MSTeams",
        Directory = @"C:\does-not-exist\earshot\20261204-151200",
        StartedAt = new DateTimeOffset(2026, 12, 4, 15, 12, 0, TimeSpan.FromHours(-5)),
        EndedAt = new DateTimeOffset(2026, 12, 4, 16, 4, 41, TimeSpan.FromHours(-5)),
    };

    [Fact]
    public void Hand_off_settings_are_off_by_default()
    {
        var options = new EarshotOptions();
        Assert.True(options.Transcription.Enabled);
        Assert.Equal(0, options.Trigger.StartSeconds);
        Assert.Null(options.Output.OnSessionComplete);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(601)]
    public void Rejects_a_start_delay_out_of_range(int seconds)
    {
        var options = new EarshotOptions();
        options.Trigger.StartSeconds = seconds;
        Assert.Contains(ConfigValidator.Validate(options), e => e.Contains("Trigger.StartSeconds", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task No_command_runs_nothing(string? command) =>
        Assert.Null(await SessionHook.RunAsync(command, Session(), null, CancellationToken.None));

    [Fact]
    public async Task Returns_the_exit_code_and_never_throws()
    {
        Assert.Equal(0, await SessionHook.RunAsync("exit /b 0", Session(), null, CancellationToken.None));
        Assert.Equal(3, await SessionHook.RunAsync("exit /b 3", Session(), null, CancellationToken.None));
    }

    [Fact]
    public void Passes_the_meeting_as_environment_variables()
    {
        var info = SessionHook.CreateStartInfo("copy-it.cmd", Session(), @"C:\notes\2026-12-04\1512-MSTeams.md");

        Assert.EndsWith("cmd.exe", info.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/d /s /c \"copy-it.cmd\"", info.Arguments);
        Assert.True(info.CreateNoWindow);
        Assert.False(info.UseShellExecute);
        Assert.Equal("20261204-151200", info.Environment[SessionHook.SessionIdVariable]);
        Assert.Equal(@"C:\does-not-exist\earshot\20261204-151200", info.Environment[SessionHook.SessionDirVariable]);
        Assert.Equal(@"C:\notes\2026-12-04\1512-MSTeams.md", info.Environment[SessionHook.TranscriptVariable]);
        Assert.Equal("MSTeams", info.Environment[SessionHook.AppVariable]);
        Assert.Equal("2026-12-04T15:12:00.0000000-05:00", info.Environment[SessionHook.StartedAtVariable]);
        Assert.Equal("2026-12-04T16:04:41.0000000-05:00", info.Environment[SessionHook.EndedAtVariable]);
        Assert.Equal("3161", info.Environment[SessionHook.DurationVariable]);

        // No title and no audio saved: those variables are left out, not empty.
        Assert.False(info.Environment.ContainsKey(SessionHook.TitleVariable));
        Assert.False(info.Environment.ContainsKey(SessionHook.AudioVariable));
        Assert.False(info.Environment.ContainsKey(SessionHook.AudioMeVariable));
        Assert.False(info.Environment.ContainsKey(SessionHook.AudioOthersVariable));

        // The session folder is gone (KeepAudio = false): the command still gets a working directory.
        Assert.True(Directory.Exists(info.WorkingDirectory));
    }

    [Fact]
    public void Passes_the_title_and_the_audio_saved_next_to_the_transcript()
    {
        using var temp = new TempDirectory();
        var transcript = Path.Combine(temp.Path, "1512-MSTeams-sprint-review.md");
        File.WriteAllText(transcript, "");
        File.WriteAllText(Path.Combine(temp.Path, "1512-MSTeams-sprint-review.mp3"), "");
        File.WriteAllText(Path.Combine(temp.Path, "1512-MSTeams-sprint-review.me.wav"), "");
        var session = Session();
        session.Title = "Sprint Review";

        var info = SessionHook.CreateStartInfo("x", session, transcript);

        Assert.Equal("Sprint Review", info.Environment[SessionHook.TitleVariable]);
        Assert.Equal(Path.Combine(temp.Path, "1512-MSTeams-sprint-review.mp3"), info.Environment[SessionHook.AudioVariable]);
        Assert.Equal(Path.Combine(temp.Path, "1512-MSTeams-sprint-review.me.wav"), info.Environment[SessionHook.AudioMeVariable]);
        Assert.False(info.Environment.ContainsKey(SessionHook.AudioOthersVariable));
    }

    [Theory]
    [InlineData("Daily & exit /b 7")]
    [InlineData("Daily\" & exit /b 7 & rem \"")]
    public async Task A_title_with_a_command_in_it_runs_nothing(string title)
    {
        var session = Session();
        session.Title = title;

        Assert.Equal(0, await SessionHook.RunAsync("echo %EARSHOT_TITLE%", session, null, CancellationToken.None));
        Assert.Equal(0, await SessionHook.RunAsync("echo \"%EARSHOT_TITLE%\"", session, null, CancellationToken.None));
    }

    [Fact]
    public void Without_transcription_passes_the_audio_saved_in_the_session_folder()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, SessionTranscriber.RecordOnlyBaseName + ".me.mp3"), "");
        File.WriteAllText(Path.Combine(temp.Path, SessionTranscriber.RecordOnlyBaseName + ".others.mp3"), "");
        var session = Session();
        session.Directory = temp.Path;

        var info = SessionHook.CreateStartInfo("x", session, null);

        Assert.False(info.Environment.ContainsKey(SessionHook.AudioVariable));
        Assert.Equal(Path.Combine(temp.Path, "meeting.me.mp3"), info.Environment[SessionHook.AudioMeVariable]);
        Assert.Equal(Path.Combine(temp.Path, "meeting.others.mp3"), info.Environment[SessionHook.AudioOthersVariable]);
    }

    [Fact]
    public void Without_a_transcript_the_variable_is_not_set() =>
        Assert.False(SessionHook.CreateStartInfo("x", Session(), null).Environment.ContainsKey(SessionHook.TranscriptVariable));
}
