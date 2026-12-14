using System.Text.Json.Nodes;
using Earshot.Core.Agents;
using Earshot.Tests.Support;

namespace Earshot.Tests.Cli;

/// <summary>"earshot connect" adds Earshot to the settings of Claude and Codex and keeps everything else in them.</summary>
public class ConnectTests
{
    private const string Exe = @"C:\Users\Ana Lima\AppData\Local\Programs\Earshot\earshot.exe";

    private const string Toml = "# mine\nmodel = \"gpt-5.5-codex\"\n\n[projects.'D:\\Work']\ntrust_level = \"trusted\"\n\n[mcp_servers.other]\ncommand = \"npx\"\n";

    [Fact]
    public void Codex_gets_a_table_and_everything_else_stays()
    {
        var connected = CodexConfig.With(Toml, Exe)!;

        Assert.StartsWith(Toml, connected, StringComparison.Ordinal);
        Assert.Contains("\n[mcp_servers.earshot]\ncommand = '" + Exe + "'\nargs = [\"mcp\"]\n", connected, StringComparison.Ordinal);
        Assert.Equal(Exe, CodexConfig.Command(connected));
        Assert.Null(CodexConfig.Command(Toml));
        Assert.Equal(connected, CodexConfig.With(connected, Exe)); // twice is the same as once
        Assert.Equal(Toml, CodexConfig.Without(connected).TrimEnd('\n') + "\n");
    }

    [Fact]
    public void A_moved_earshot_changes_only_its_path_in_codex()
    {
        const string mine = "[mcp_servers.\"earshot\"]\r\nstartup_timeout_sec = 20\r\ncommand = \"C:\\\\Old\\\\earshot.exe\"\r\nargs = [\"mcp\"]\r\n\r\n[mcp_servers.earshot.env]\r\nX = \"1\"\r\n\r\n[tools]\r\nweb = true\r\n";
        Assert.Equal(@"C:\Old\earshot.exe", CodexConfig.Command(mine));

        var moved = CodexConfig.With(mine, Exe)!;

        Assert.Equal(mine.Replace("\"C:\\\\Old\\\\earshot.exe\"", $"'{Exe}'", StringComparison.Ordinal), moved);
        Assert.Equal("[tools]\r\nweb = true\r\n", CodexConfig.Without(moved));
    }

    [Theory]
    [InlineData("mcp_servers = { other = { command = \"npx\" } }\n")]
    [InlineData("mcp_servers.earshot = { command = \"x\" }\n")]
    public void Codex_settings_that_cannot_take_a_table_are_left_alone(string toml) => Assert.Null(CodexConfig.With(toml, Exe));

    [Fact]
    public void A_path_with_a_quote_is_still_valid_toml()
    {
        const string exe = @"C:\Users\O'Neil\earshot.exe";
        Assert.Equal(exe, CodexConfig.Command(CodexConfig.With("", exe)!));
    }

    [Fact]
    public void Claude_gets_a_server_and_everything_else_stays()
    {
        const string mine = """{ "preferences": { "nome": "José", "n": 1 }, "mcpServers": { "other": { "command": "npx" } } }""";

        var connected = ClaudeDesktopConfig.With(mine, Exe);

        var root = JsonNode.Parse(connected)!;
        Assert.Equal(Exe, (string)root["mcpServers"]!["earshot"]!["command"]!);
        Assert.Equal("mcp", (string)root["mcpServers"]!["earshot"]!["args"]![0]!);
        Assert.Equal("npx", (string)root["mcpServers"]!["other"]!["command"]!);
        Assert.Contains("\"José\"", connected, StringComparison.Ordinal); // not written as \u00e9
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(mine), JsonNode.Parse(ClaudeDesktopConfig.Without(connected))));
        Assert.Equal(Exe, ClaudeDesktopConfig.Command(ClaudeDesktopConfig.With("", Exe))); // no file yet
    }

    [Fact]
    public void Connects_the_agents_of_this_computer_and_undoes_it()
    {
        using var cli = new CliRunner();
        var codex = cli.Combine("profile", ".codex", "config.toml");
        var claude = cli.Combine("profile", "AppData", "Roaming", "Claude", "claude_desktop_config.json");
        var packaged = cli.Combine("profile", "AppData", "Local", "Packages", "Claude_abc", "LocalCache", "Roaming", "Claude", "claude_desktop_config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(codex)!);
        Directory.CreateDirectory(Path.GetDirectoryName(claude)!);
        Directory.CreateDirectory(cli.Combine("profile", "AppData", "Local", "Packages", "Claude_abc"));
        File.WriteAllText(codex, Toml);
        File.WriteAllText(claude, "{ \"preferences\": {} }");

        var result = cli.Run("connect", "all");

        Assert.True(result.ExitCode == 0, result.ToString());
        var exe = CodexConfig.Command(File.ReadAllText(codex));
        Assert.NotNull(exe);
        Assert.Equal("earshot.exe", Path.GetFileName(exe));
        Assert.Equal(exe, ClaudeDesktopConfig.Command(File.ReadAllText(claude)));
        Assert.Equal(exe, ClaudeDesktopConfig.Command(File.ReadAllText(packaged)));
        Assert.Equal(Toml, File.ReadAllText(codex + ".earshot-backup"));
        cli.Run("connect", "codex", "--remove");
        cli.Run("connect", "codex");
        Assert.Equal(Toml, File.ReadAllText(codex + ".earshot-backup")); // still the file as it was before Earshot
        Assert.True(File.Exists(cli.Combine("profile", ".claude", "skills", "analyze-meeting", "SKILL.md")));
        Assert.True(File.Exists(cli.Combine("profile", ".agents", "skills", "analyze-meeting", "SKILL.md")));

        var connector = new AgentConnector(cli.Combine("profile"), isolated: true);
        Assert.True(connector.IsConnected("codex", exe) && connector.IsConnected("claude", exe));
        Assert.Empty(connector.Disconnect("codex", @"C:\Another\earshot.exe")); // another install's entry is not this one's to remove

        var removed = cli.Run("connect", "all", "--remove");

        Assert.True(removed.ExitCode == 0, removed.ToString());
        Assert.Null(CodexConfig.Command(File.ReadAllText(codex)));
        Assert.Contains("[mcp_servers.other]", File.ReadAllText(codex), StringComparison.Ordinal);
        Assert.False(connector.IsConnected("claude", exe));
    }

    [Fact]
    public void An_agent_that_is_not_here_is_said_and_nothing_is_created()
    {
        using var cli = new CliRunner();

        var one = cli.Run("connect", "codex");
        var all = cli.Run("connect", "all");
        var unknown = cli.Run("connect", "copilot");

        Assert.Equal(1, one.ExitCode);
        Assert.Contains("Codex was not found on this computer.", one.Output, StringComparison.Ordinal);
        Assert.Equal(0, all.ExitCode);
        Assert.Equal(1, unknown.ExitCode);
        Assert.False(Directory.Exists(cli.Combine("profile")));
    }

    [Fact]
    public void Settings_that_cannot_be_read_are_left_as_they_are()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("AppData", "Roaming", "Claude", "claude_desktop_config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{ broken");

        var step = Assert.Single(new AgentConnector(temp.Path, isolated: true).Connect("claude", Exe));

        Assert.False(step.Ok);
        Assert.Equal("{ broken", File.ReadAllText(file));
    }

    [Fact]
    public void Claude_code_is_connected_with_its_own_command()
    {
        using var temp = new TempDirectory();
        var bin = temp.Combine(".local", "bin");
        Directory.CreateDirectory(bin);
        var calls = temp.Combine("calls.txt");
        File.WriteAllText(Path.Combine(bin, "claude.cmd"), $"@echo %*>>\"{calls}\"\r\n");
        File.WriteAllText(temp.Combine(".claude.json"), """{ "mcpServers": { "earshot": { "command": "C:\\Old\\earshot.exe" } } }""");
        var connector = new AgentConnector(temp.Path, isolated: true);

        var step = Assert.Single(connector.Connect("claude", Exe));

        Assert.True(step.Ok, step.Detail);
        Assert.Equal(["mcp remove earshot --scope user", $"mcp add earshot --scope user -- \"{Exe}\" mcp"], File.ReadAllLines(calls).Select(l => l.Trim()));
    }
}
