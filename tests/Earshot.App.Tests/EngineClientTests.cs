using Earshot.App.Services;
using Earshot.App.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>Running the command line from the app (e.g. "earshot update" behind "Check for updates").</summary>
public class EngineClientTests
{
    [Fact]
    public void Running_the_command_line_says_whether_it_ended_well()
    {
        var engine = new CmdEngine();

        Assert.True(engine.RunCli("/c", "exit 0"));
        Assert.False(engine.RunCli("/c", "exit 3"));
    }

    [Fact]
    public void Without_the_command_line_nothing_runs()
    {
        Assert.False(new StoppedEngine().RunCli("update"));
    }

    [Fact]
    public async Task Installing_an_update_runs_earshot_update()
    {
        var engine = new CmdEngine();

        Assert.False(await AppUpdater.InstallAsync(engine)); // cmd.exe has no "update": it fails, and it is told
        Assert.Equal(["update"], engine.Ran);
    }

    /// <summary>cmd.exe in the place of earshot.exe: it runs and ends at once, as told.</summary>
    private sealed class CmdEngine : EngineClient
    {
        public List<string> Ran { get; } = [];

        public override string? CliPath => Path.Combine(Environment.SystemDirectory, "cmd.exe");

        public override bool RunCli(params string[] arguments)
        {
            Ran.AddRange(arguments);
            return base.RunCli(arguments.Length == 1 ? ["/c", "exit 1"] : arguments);
        }
    }
}
