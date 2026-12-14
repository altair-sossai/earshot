using System.ComponentModel;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Agents;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class SkillInstallSettings : CommandSettings
{
    [CommandOption("-a|--agent <AGENTS>")]
    [Description("Agents to install for, comma-separated: claude, codex, copilot, gemini, cursor, antigravity or all. Default: the agents found on this computer.")]
    public string? Agent { get; init; }

    [CommandOption("-p|--project [FOLDER]")]
    [Description("Install into a project (<folder>/.claude/skills, <folder>/.agents/skills) instead of your user profile. Default folder: the current one.")]
    public FlagValue<string>? Project { get; init; }

    [CommandOption("--print")]
    [Description("Only print the skill (SKILL.md) to the console.")]
    public bool Print { get; init; }

    public override ValidationResult Validate() =>
        Agent is not null && !SkillTargets.TryParse(Agent, out _, out var error)
            ? ValidationResult.Error(error)
            : ValidationResult.Success();
}

/// <summary>A skills folder and the coding agents that read it.</summary>
/// <param name="UserFolder">Relative to the user profile.</param>
/// <param name="ProjectFolder">Relative to the project root.</param>
public sealed record SkillTarget(string Id, string Agents, string UserFolder, string ProjectFolder);

/// <summary>
/// Where coding agents look for Agent Skills (SKILL.md, https://agentskills.io). Most of them read the
/// shared ".agents/skills" folder; Claude Code and the Antigravity app have their own.
/// </summary>
public static class SkillTargets
{
    public static readonly SkillTarget Claude = new("claude", "Claude Code", Path.Combine(".claude", "skills"), Path.Combine(".claude", "skills"));

    public static readonly SkillTarget Shared = new(
        "agents",
        "Codex, GitHub Copilot, Gemini CLI, Cursor and other Agent Skills tools",
        Path.Combine(".agents", "skills"),
        Path.Combine(".agents", "skills"));

    public static readonly SkillTarget Antigravity = new("antigravity", "Antigravity", Path.Combine(".gemini", "config", "skills"), Path.Combine(".agents", "skills"));

    public static IReadOnlyList<SkillTarget> All { get; } = [Claude, Shared, Antigravity];

    private static readonly Dictionary<string, SkillTarget[]> ByAgent = new(StringComparer.OrdinalIgnoreCase)
    {
        ["claude"] = [Claude],
        ["codex"] = [Shared],
        ["copilot"] = [Shared],
        ["gemini"] = [Shared],
        ["cursor"] = [Shared],
        ["agents"] = [Shared],
        ["antigravity"] = [Antigravity],
        ["all"] = [Claude, Shared, Antigravity],
    };

    public static bool TryParse(string text, out IReadOnlyList<SkillTarget> targets, out string error)
    {
        var result = new List<SkillTarget>();
        foreach (var name in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!ByAgent.TryGetValue(name, out var found))
            {
                targets = [];
                error = $"Unknown agent '{name}'. Use: {string.Join(", ", ByAgent.Keys)}.";
                return false;
            }

            result.AddRange(found.Where(t => !result.Contains(t)));
        }

        targets = result.Count > 0 ? All.Where(result.Contains).ToList() : [];
        error = result.Count > 0 ? "" : "No agent given.";
        return result.Count > 0;
    }

    /// <summary>The agents that have a folder in <paramref name="home"/>; Claude Code and the shared folder when none is found.</summary>
    public static IReadOnlyList<SkillTarget> Detect(string home)
    {
        bool Has(params string[] folders) => folders.Any(f => Directory.Exists(Path.Combine(home, f)));

        var targets = new List<SkillTarget>();
        if (Has(".claude"))
        {
            targets.Add(Claude);
        }

        if (Has(".agents", ".codex", ".copilot", ".gemini", ".cursor"))
        {
            targets.Add(Shared);
        }

        if (Has(Path.Combine(".gemini", "antigravity"), Path.Combine(".gemini", "config"), Path.Combine(".gemini", "antigravity-cli")))
        {
            targets.Add(Antigravity);
        }

        return targets.Count > 0 ? targets : [Claude, Shared];
    }

    /// <summary>Skills folders to write, one per distinct path.</summary>
    public static IReadOnlyList<(string Folder, string Agents)> Folders(IReadOnlyList<SkillTarget> targets, string? project, string home) =>
        targets
            .GroupBy(t => Path.GetFullPath(project is null ? Path.Combine(home, t.UserFolder) : Path.Combine(project, t.ProjectFolder)), StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, string.Join(", ", g.Select(t => t.Agents))))
            .ToList();
}

/// <summary>
/// Installs the "analyze-meeting" skill, which turns an Earshot transcript into the work to do in the
/// project open in a coding agent (Claude Code, Codex, Copilot, Gemini CLI, Cursor, Antigravity...).
/// </summary>
public sealed class SkillInstallCommand : Command<SkillInstallSettings>
{
    internal const string SkillName = "analyze-meeting";
    private const string ResourceName = "Earshot.Skills.analyze-meeting.SKILL.md";

    public override int Execute(CommandContext context, SkillInstallSettings settings, CancellationToken cancellationToken)
    {
        var content = ReadSkill();
        if (settings.Print)
        {
            Console.Out.Write(content);
            return 0;
        }

        var home = AgentConnector.UserHome;
        var project = settings.Project is { IsSet: true } p
            ? Path.GetFullPath(string.IsNullOrWhiteSpace(p.Value) ? Environment.CurrentDirectory : p.Value)
            : null;
        IReadOnlyList<SkillTarget> targets;
        if (settings.Agent is not null)
        {
            SkillTargets.TryParse(settings.Agent, out targets, out _);
        }
        else
        {
            targets = project is null ? SkillTargets.Detect(home) : [SkillTargets.Claude, SkillTargets.Shared];
        }

        foreach (var (folder, agents) in SkillTargets.Folders(targets, project, home))
        {
            var target = Install(content, folder);
            Ui.Success($"Skill '{SkillName}' installed for {agents}: {target}");
        }

        AnsiConsole.MarkupLine("[grey]Open your project in the agent and say e.g. \"Analise a reunião de hoje\" or " +
                               "\"Tive uma reunião com o cliente, analise este arquivo: <transcript.md>\".[/]");
        if (settings.Agent is null && project is null)
        {
            AnsiConsole.MarkupLine("[grey]Other agents: earshot skill install --agent claude,codex,copilot,gemini,cursor,antigravity (or all).[/]");
        }

        return 0;
    }

    internal static string Install(string content, string skillsRoot)
    {
        var directory = Path.Combine(skillsRoot, SkillName);
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, "SKILL.md");
        File.WriteAllText(target, content);
        return target;
    }

    internal static string ReadSkill()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The embedded skill is missing from this build.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

/// <summary>
/// "earshot skill remove": takes the skill out of the user's profile, for every agent (the uninstaller runs it). Only a file
/// Earshot wrote goes: one the user changed stays, and so do the copies installed in projects, which are the projects' own.
/// </summary>
public sealed class SkillRemoveCommand : Command
{
    /// <summary>SHA-256 (with LF line ends) of every SKILL.md Earshot has published; a change to the skill adds its own.</summary>
    internal static readonly IReadOnlySet<string> Published = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "648669f88c849fce69043f2c016d7885fddd7d1101640c41ee3cd22e1f827d52", // 0.1.9
        "b45f366ce895bfe205f2b0e2c7d6be76f37b0e838f4126253342603ac946d63c", // 0.1.10
        "d64b971b5b520a064fe0803254cd4ec7b42df1e4bdbfbb90e48ad9d7e0d37926", // 0.1.14
        "c6280635c1773a0be5f423e066fc7f539a148ec61bd77ac9738226804bc39062", // 0.1.16
        "a575df23c5c6b58a258bad2dfbce30d2b8226c710881580568c38c0f4061ecf9", // 0.1.18
        "06a9a5c2f2289037cc0c59148b9a35fd04fa6cdc6bc21213c42e8c924d73e13d", // 0.1.19
        "78b8da8f2b57a23137328a486243ee49207557576c1014e7c8cb07e5d2384f77", // 0.1.21
        "955c17404c7dbaaca8ebdbce5cdbc02a16e73c214819c384310bb1573f1875af", // 0.1.24
        "03b2bb2cf4540ab329ef80d3d28452f139cfe9e9c2878fa6f7a928e178a97666", // 0.1.30
    };

    public override int Execute(CommandContext context, CancellationToken cancellationToken)
    {
        var found = false;
        var failed = false;
        foreach (var (folder, agents) in SkillTargets.Folders(SkillTargets.All, project: null, AgentConnector.UserHome))
        {
            var directory = Path.Combine(folder, SkillInstallCommand.SkillName);
            var file = Path.Combine(directory, "SKILL.md");
            if (!File.Exists(file))
            {
                continue;
            }

            found = true;
            try
            {
                if (!Published.Contains(HashOf(File.ReadAllText(file))))
                {
                    Ui.Info($"The skill of {agents} was changed after Earshot installed it, so it stays: {file}");
                    continue;
                }

                File.Delete(file);
                if (!Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }

                Ui.Success($"Skill '{SkillInstallCommand.SkillName}' removed for {agents}: {file}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Ui.Error($"{file}: {ex.Message}");
                failed = true;
            }
        }

        if (!found)
        {
            Ui.Info($"The '{SkillInstallCommand.SkillName}' skill is not installed in your profile.");
        }

        return failed ? 1 : 0;
    }

    internal static string HashOf(string skill) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(skill.ReplaceLineEndings("\n"))));
}
