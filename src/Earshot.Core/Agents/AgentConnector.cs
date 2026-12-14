using System.Diagnostics;
using System.Text.Json;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.TaskDetection;

namespace Earshot.Core.Agents;

/// <summary>One place an agent was connected in: what it is for the user, whether it worked and where (or why not).</summary>
public sealed record AgentStep(string Name, bool Ok, string Detail);

/// <summary>One place on this computer where an agent is used (the Claude app, Claude Code, Codex), and whether it is connected there.</summary>
public sealed record AgentPlace(string Name, bool Connected);

/// <summary>
/// Connects Claude and Codex to Earshot's MCP server ("earshot mcp"), so they can search and read the meetings when the
/// user asks, without the user touching a terminal: the Claude app and Codex through their settings files (a copy of the
/// file is kept next to it before the first change), Claude Code through its own "claude mcp add".
/// Nothing is sent to anyone by connecting: the agents start the server themselves, when they need it.
/// </summary>
public sealed class AgentConnector
{
    public const string Claude = TaskDetectionOptions.ClaudeTarget;
    public const string Codex = TaskDetectionOptions.CodexTarget;

    /// <summary>The agents Earshot can connect.</summary>
    public static readonly IReadOnlyList<string> Agents = [Claude, Codex];

    /// <summary>The names of Claude's places (<see cref="Places"/>).</summary>
    public const string ClaudeApp = "Claude app";
    public const string ClaudeCode = "Claude Code";

    private const string BackupSuffix = ".earshot-backup";

    private readonly string _home;
    private readonly bool _isolated;

    /// <param name="home">The user's profile folder.</param>
    /// <param name="isolated">Only what is inside <paramref name="home"/> counts: a test copy never reaches the real agents.</param>
    public AgentConnector(string home, bool isolated)
    {
        _home = home;
        _isolated = isolated;
    }

    /// <summary>The user's profile folder, where agents keep their settings and skills; a folder of its own for a test copy (EARSHOT_HOME).</summary>
    public static string UserHome =>
        Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable) is { Length: > 0 } home
            ? Path.Combine(home, "profile")
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static AgentConnector ForThisUser() =>
        new(UserHome, Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable) is { Length: > 0 });

    /// <summary>Whether <paramref name="agent"/> is on this computer: its app, its settings or its command.</summary>
    public bool IsFound(string agent) =>
        agent.Equals(Claude, StringComparison.OrdinalIgnoreCase)
            ? ClaudeAppConfigs().Count > 0 || ClaudeCommand() is not null || HasApp(Claude)
            : Directory.Exists(CodexFolder) || HasApp(Codex);

    /// <summary>
    /// Where <paramref name="agent"/> is used on this computer, and whether it runs the Earshot at <paramref name="exe"/> to
    /// search meetings there: Claude has an app and Claude Code, each with its own settings.
    /// </summary>
    public IReadOnlyList<AgentPlace> Places(string agent, string exe)
    {
        var places = new List<AgentPlace>();
        if (agent.Equals(Codex, StringComparison.OrdinalIgnoreCase))
        {
            var connected = Same(Read(CodexFile, CodexConfig.Command), exe);
            if (connected || IsFound(Codex))
            {
                places.Add(new AgentPlace("Codex", connected));
            }

            return places;
        }

        // The app can have two settings files (the usual one and the Windows package's); which one it reads is its business.
        var app = ClaudeAppConfigs();
        if (app.Count > 0)
        {
            places.Add(new AgentPlace(ClaudeApp, app.All(f => Same(Read(f, ClaudeDesktopConfig.Command), exe))));
        }

        var code = Same(Read(ClaudeCodeFile, ClaudeDesktopConfig.Command), exe);
        if (code || ClaudeCommand() is not null)
        {
            places.Add(new AgentPlace(ClaudeCode, code));
        }

        return places;
    }

    /// <summary>Whether <paramref name="agent"/> already runs the Earshot at <paramref name="exe"/> to search meetings, everywhere it is used here.</summary>
    public bool IsConnected(string agent, string exe) => Places(agent, exe) is { Count: > 0 } places && places.All(p => p.Connected);

    /// <summary>Connects <paramref name="agent"/> to the Earshot at <paramref name="exe"/>: one step per place, empty when the agent is not on this computer.</summary>
    public IReadOnlyList<AgentStep> Connect(string agent, string exe)
    {
        if (!IsFound(agent))
        {
            return [];
        }

        if (agent.Equals(Codex, StringComparison.OrdinalIgnoreCase))
        {
            return [Change("Codex", CodexFile, toml => CodexConfig.With(toml, exe))];
        }

        var steps = ClaudeAppConfigs().Select(file => Change("Claude", file, json => ClaudeDesktopConfig.With(json, exe))).ToList();
        if (ClaudeCommand() is { } claude)
        {
            steps.Add(ConnectClaudeCode(claude, exe));
        }

        return steps;
    }

    /// <summary>Undoes <see cref="Connect"/>, only where the agent runs the Earshot at <paramref name="exe"/> (never another install's entry).</summary>
    public IReadOnlyList<AgentStep> Disconnect(string agent, string exe)
    {
        var steps = new List<AgentStep>();
        if (agent.Equals(Codex, StringComparison.OrdinalIgnoreCase))
        {
            if (Same(Read(CodexFile, CodexConfig.Command), exe))
            {
                steps.Add(Change("Codex", CodexFile, CodexConfig.Without));
            }

            return steps;
        }

        steps.AddRange(ClaudeAppConfigs()
            .Where(f => Same(Read(f, ClaudeDesktopConfig.Command), exe))
            .Select(f => Change("Claude", f, ClaudeDesktopConfig.Without)));
        if (Same(Read(ClaudeCodeFile, ClaudeDesktopConfig.Command), exe) && ClaudeCommand() is { } claude)
        {
            steps.Add(Run(claude, "mcp", "remove", "earshot", "--scope", "user"));
        }

        return steps;
    }

    private string CodexFolder =>
        !_isolated && Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } custom ? custom : Path.Combine(_home, ".codex");

    private string CodexFile => Path.Combine(CodexFolder, "config.toml");

    private string ClaudeCodeFile => Path.Combine(_home, ".claude.json");

    /// <summary>The settings files of the Claude app: the usual one, and the one of the app installed as a Windows package (which has its own AppData).</summary>
    private List<string> ClaudeAppConfigs()
    {
        var roaming = _isolated ? Path.Combine(_home, "AppData", "Roaming") : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = _isolated ? Path.Combine(_home, "AppData", "Local") : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folders = new List<string>();
        if (Directory.Exists(Path.Combine(roaming, "Claude")))
        {
            folders.Add(Path.Combine(roaming, "Claude"));
        }

        var packages = Path.Combine(local, "Packages");
        if (Directory.Exists(packages))
        {
            SafeFile.Try(() => folders.AddRange(Directory.EnumerateDirectories(packages, "Claude_*").Select(p => Path.Combine(p, "LocalCache", "Roaming", "Claude"))));
        }

        if (folders.Count == 0 && HasApp(Claude))
        {
            folders.Add(Path.Combine(roaming, "Claude")); // installed and not opened yet
        }

        return folders.Select(f => Path.Combine(f, "claude_desktop_config.json")).ToList();
    }

    /// <summary>The "claude" command (Claude Code): on the PATH or where its installer puts it.</summary>
    private string? ClaudeCommand()
    {
        var folders = new List<string> { Path.Combine(_home, ".local", "bin") };
        if (!_isolated)
        {
            folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        return folders
            .SelectMany(f => new[] { "claude.exe", "claude.cmd" }.Select(name => Path.Combine(f.Trim('"'), name)))
            .FirstOrDefault(File.Exists);
    }

    private bool HasApp(string agent) => !_isolated && AgentHandoff.IsInstalled(agent);

    private AgentStep ConnectClaudeCode(string claude, string exe)
    {
        var current = Read(ClaudeCodeFile, ClaudeDesktopConfig.Command);
        if (Same(current, exe))
        {
            return new AgentStep("Claude Code", true, ClaudeCodeFile);
        }

        if (current is not null)
        {
            Run(claude, "mcp", "remove", "earshot", "--scope", "user"); // another install's: "add" refuses a name already there
        }

        return Run(claude, "mcp", "add", "earshot", "--scope", "user", "--", exe, "mcp");
    }

    private static AgentStep Run(string claude, params string[] arguments)
    {
        var info = new ProcessStartInfo(claude) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
            {
                process.Kill(entireProcessTree: true);
                return Failed("Claude Code", "the claude command did not answer");
            }

            return process.ExitCode == 0 ? new AgentStep("Claude Code", true, claude) : Failed("Claude Code", (error.Result + output.Result).Trim());
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return Failed("Claude Code", ex.Message);
        }
    }

    /// <summary>Changes a settings file of an agent, keeping a copy of how it was; a file that cannot be understood is left alone.</summary>
    private static AgentStep Change(string name, string file, Func<string, string?> change)
    {
        try
        {
            var before = File.Exists(file) ? File.ReadAllText(file) : "";
            if (change(before) is not { } after)
            {
                return Failed(name, $"{file} lists its MCP servers in a way Earshot does not change");
            }

            if (after == before)
            {
                return new AgentStep(name, true, file);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (before.Length > 0 && !File.Exists(file + BackupSuffix)) // the copy is of the file as it was before Earshot
            {
                File.Copy(file, file + BackupSuffix);
            }

            SafeFile.WriteAllTextAtomic(file, after);
            Log.Info($"{name}: changed {Path.GetFileName(file)}.");
            return new AgentStep(name, true, file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Failed(name, $"{file}: {ex.Message}");
        }
    }

    private static AgentStep Failed(string name, string why)
    {
        Log.Warning($"Could not connect {name}: {why}");
        return new AgentStep(name, false, why);
    }

    private static string? Read(string file, Func<string, string?> command)
    {
        try
        {
            return File.Exists(file) ? command(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static bool Same(string? command, string exe) => command is not null && command.Equals(exe, StringComparison.OrdinalIgnoreCase);
}
