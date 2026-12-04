using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;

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

        // The session folder is gone (KeepAudio = false): the command still gets a working directory.
        Assert.True(Directory.Exists(info.WorkingDirectory));
    }

    [Fact]
    public void Without_a_transcript_the_variable_is_not_set() =>
        Assert.False(SessionHook.CreateStartInfo("x", Session(), null).Environment.ContainsKey(SessionHook.TranscriptVariable));
}
