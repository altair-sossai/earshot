using System.ComponentModel;
using System.Reflection;
using Earshot.Cli.Infrastructure;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class SkillInstallSettings : CommandSettings
{
    [CommandOption("-p|--project [FOLDER]")]
    [Description("Install into a project (<folder>/.claude/skills) instead of your user profile. Default folder: the current one.")]
    public FlagValue<string>? Project { get; init; }

    [CommandOption("--print")]
    [Description("Only print the skill (SKILL.md) to the console.")]
    public bool Print { get; init; }
}

/// <summary>
/// Installs the "analyze-meeting" Claude skill, which turns an Earshot transcript into the work to do
/// in the project open in Claude Code.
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

        var root = settings.Project is { IsSet: true } project
            ? Path.Combine(Path.GetFullPath(string.IsNullOrWhiteSpace(project.Value) ? Environment.CurrentDirectory : project.Value), ".claude", "skills")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "skills");
        var target = Install(content, root);

        Ui.Success($"Skill '{SkillName}' installed: {target}");
        AnsiConsole.MarkupLine("[grey]In Claude Code, open your project and say e.g. \"Tive uma reunião com o cliente, analise este arquivo: <transcript.md>\"" +
                               " or run /analyze-meeting <transcript.md>.[/]");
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
