using Earshot.Cli.Commands;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Spectre.Console;

namespace Earshot.Tests.Cli;

/// <summary>The live status "earshot run" shows, as the dashboard of the background recorder or while recording in the console.</summary>
public class RunCommandTests
{
    [Fact]
    public async Task The_status_is_redrawn_after_each_wait_until_done_and_once_more_at_the_end()
    {
        var (console, output) = Console();
        var reads = 0;
        var shown = new List<string?>();

        await RunCommand.ShowLiveAsync(
            console,
            "[grey]the footer[/]",
            () => Status($"0.0.{++reads}"),
            done: () => shown.Count == 3,
            wait: () => Task.CompletedTask,
            showLast: true,
            shown: s => shown.Add(s?.Version));

        Assert.Equal(["0.0.2", "0.0.3", "0.0.4"], shown); // 0.0.1 is the first frame, drawn before the loop
        Assert.Equal(5, reads); // and 0.0.5 the last one
        Assert.Contains("the footer", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaving_on_a_status_does_not_show_it_nor_read_another()
    {
        var (console, _) = Console();
        var reads = 0;
        var shown = new List<string?>();
        var waits = 0;

        await RunCommand.ShowLiveAsync(
            console,
            "footer",
            () => Status($"0.0.{++reads}"),
            done: () => false,
            wait: () =>
            {
                waits++;
                return Task.CompletedTask;
            },
            leave: s => s?.Version == "0.0.3", // e.g. the recorder was updated: the dashboard reopens as the new version
            showLast: true,
            shown: s => shown.Add(s?.Version));

        Assert.Equal(["0.0.2"], shown);
        Assert.Equal(3, reads);
        Assert.Equal(1, waits);
    }

    [Fact]
    public async Task Nothing_but_the_first_frame_when_already_done()
    {
        var (console, _) = Console();
        var reads = 0;
        var shown = new List<string?>();

        await RunCommand.ShowLiveAsync(console, "footer", () => { reads++; return null; }, done: () => true, wait: () => Task.CompletedTask, shown: s => shown.Add(s?.Version));

        Assert.Empty(shown);
        Assert.Equal(1, reads);
    }

    private static (IAnsiConsole Console, StringWriter Output) Console()
    {
        var output = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes, // the cursor moves by escape codes, not through a real console
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(output),
        });
        console.Profile.Width = 140;
        return (console, output);
    }

    private static StatusSnapshot Status(string version) => new(
        version, 1, DateTimeOffset.UnixEpoch, EngineState.Listening, TriggerMode.MicActivity, null, 0, 0, 0,
        0, null, 0, null, null, "large-v3-q5_0", "pt", "Transcripts", []);
}
