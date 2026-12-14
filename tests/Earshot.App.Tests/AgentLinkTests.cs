using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.Core.Agents;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>The "Connect" buttons of the AI page: Claude and Codex without a terminal.</summary>
[Collection("Language")]
public sealed class AgentLinkTests
{
    private const string Cli = @"C:\Earshot\earshot.exe";

    [Fact]
    public async Task ConnectsAndDisconnectsWithOneButton()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine(".codex"));
        var connector = new AgentConnector(temp.Path, isolated: true);
        var engine = new RecordingCli(Cli);
        engine.Answer = call => (call.EndsWith("--remove", StringComparison.Ordinal) ? connector.Disconnect("codex", Cli) : connector.Connect("codex", Cli)).All(s => s.Ok);
        var notifier = new Notifier();
        var link = new AgentLink(AgentConnector.Codex, "Codex", engine, notifier, connector);

        link.Refresh();
        Assert.Equal(Loc.T("ai.agent.notconnected"), link.StatusText);
        Assert.Equal(Loc.T("ai.agent.connect"), link.ButtonText);

        await link.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(Loc.T("ai.agent.connected"), link.StatusText);
        Assert.False(notifier.IsError);

        await link.ToggleCommand.ExecuteAsync(null);
        Assert.False(link.IsConnected);
        Assert.Equal(["connect codex", "connect codex --remove"], engine.Calls);
        Assert.True(link.CanChange);
    }

    [Fact]
    public async Task AFailureIsSaid()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine(".codex"));
        var notifier = new Notifier();
        var link = new AgentLink(AgentConnector.Codex, "Codex", new RecordingCli(Cli) { Answer = _ => false }, notifier, new AgentConnector(temp.Path, isolated: true));
        link.Refresh();

        await link.ToggleCommand.ExecuteAsync(null);

        Assert.True(notifier.IsError);
        Assert.Equal(Loc.F("ai.agent.failed", "Codex"), notifier.Message);
        Assert.False(link.IsConnected);
    }

    [Fact]
    public async Task ClaudeConnectedInOnePlaceOnlySaysWhereAndOffersBoth()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("AppData", "Roaming", "Claude"));
        Directory.CreateDirectory(temp.Combine(".local", "bin"));
        File.WriteAllText(temp.Combine(".local", "bin", "claude.cmd"), "@exit /b 1\r\n"); // Claude Code refuses
        var connector = new AgentConnector(temp.Path, isolated: true);
        var engine = new RecordingCli(Cli);
        engine.Answer = call => (call.EndsWith("--remove", StringComparison.Ordinal) ? connector.Disconnect("claude", Cli) : connector.Connect("claude", Cli)).All(s => s.Ok);
        var notifier = new Notifier();
        var link = new AgentLink(AgentConnector.Claude, "Claude", engine, notifier, connector);
        link.Refresh();
        Assert.Equal((false, Loc.T("ai.agent.notconnected")), (link.IsPartial, link.StatusText));

        await link.ToggleCommand.ExecuteAsync(null);
        Assert.Equal((false, true), (link.IsConnected, link.IsPartial));
        Assert.Equal(Loc.F("ai.agent.partial", Loc.T("ai.agent.claudeapp")), link.StatusText);
        Assert.Equal(Loc.T("ai.agent.connect"), link.ButtonText);
        Assert.Equal((true, Loc.F("ai.agent.failed.partial", "Claude", link.OnlyIn)), (notifier.IsError, notifier.Message));

        // What "claude mcp add" writes.
        File.WriteAllText(temp.Combine(".claude.json"), $$"""{ "mcpServers": { "earshot": { "command": "{{Cli.Replace(@"\", @"\\", StringComparison.Ordinal)}}" } } }""");
        link.Refresh();
        Assert.Equal((true, false, Loc.T("ai.agent.connected")), (link.IsConnected, link.IsPartial, link.StatusText));

        File.Delete(temp.Combine(".claude.json"));
        link.Refresh();
        await link.DisconnectCommand.ExecuteAsync(null);
        Assert.Equal((false, false, Loc.T("ai.agent.notconnected")), (link.IsConnected, link.IsPartial, link.StatusText));
        Assert.Equal(["connect claude", "connect claude --remove"], engine.Calls);
    }

    [Fact]
    public void AnAgentThatIsNotHereCannotBeConnected()
    {
        using var temp = new TempDirectory();
        var link = new AgentLink(AgentConnector.Claude, "Claude", new RecordingCli(Cli), new Notifier(), new AgentConnector(temp.Path, isolated: true));

        link.Refresh();

        Assert.False(link.CanChange);
        Assert.Equal(Loc.F("ai.agent.notfound", "Claude"), link.StatusText);
    }
}
