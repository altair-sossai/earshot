using System.ComponentModel;
using System.Reflection;
using Earshot.Cli.Infrastructure;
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

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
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
