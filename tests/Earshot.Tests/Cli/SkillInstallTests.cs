using Earshot.Cli.Commands;
using Earshot.Tests.Support;

namespace Earshot.Tests.Cli;

public class SkillInstallTests
{
    [Fact]
    public void Embedded_skill_has_valid_front_matter()
    {
        var skill = SkillInstallCommand.ReadSkill();
        Assert.StartsWith("---", skill, StringComparison.Ordinal);
        Assert.Contains("name: analyze-meeting", skill, StringComparison.Ordinal);
        Assert.Contains("description:", skill, StringComparison.Ordinal);
        Assert.Contains("reunião", skill, StringComparison.Ordinal); // triggers on Portuguese requests
    }

    [Fact]
    public void Skill_saves_the_summary_where_earshot_expects_it()
    {
        var skill = SkillInstallCommand.ReadSkill();
        Assert.Contains("1400-ms-teams" + Earshot.Core.Output.MeetingSummary.Suffix, skill, StringComparison.Ordinal);
        Assert.Contains("Save a summary of the meeting next to the transcript", skill, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_writes_skill_md_and_overwrites_older_versions()
    {
        using var temp = new TempDirectory();
        var target = SkillInstallCommand.Install("old", temp.Path);
        var again = SkillInstallCommand.Install(SkillInstallCommand.ReadSkill(), temp.Path);

        Assert.Equal(temp.Combine("analyze-meeting", "SKILL.md"), target);
        Assert.Equal(target, again);
        Assert.Contains("name: analyze-meeting", File.ReadAllText(target), StringComparison.Ordinal);
    }

    [Fact]
    public void Repository_copy_matches_the_embedded_skill()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Earshot.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var file = File.ReadAllText(Path.Combine(directory.FullName, "skills", "analyze-meeting", "SKILL.md"));
        Assert.Equal(file.ReplaceLineEndings(), SkillInstallCommand.ReadSkill().ReplaceLineEndings());
    }

    [Fact]
    public void Description_fits_every_agent()
    {
        var line = SkillInstallCommand.ReadSkill().ReplaceLineEndings("\n").Split('\n').Single(l => l.StartsWith("description: ", StringComparison.Ordinal));
        Assert.InRange(line["description: ".Length..].Length, 1, 500); // Codex caps it at 500 characters
    }

    [Theory]
    [InlineData("claude", "claude")]
    [InlineData("codex", "agents")]
    [InlineData("Copilot, gemini cursor", "agents")]
    [InlineData("antigravity,claude", "claude antigravity")]
    [InlineData("all", "claude agents antigravity")]
    public void Agents_map_to_skill_folders(string agents, string expected)
    {
        Assert.True(SkillTargets.TryParse(agents, out var targets, out _));
        Assert.Equal(expected, string.Join(' ', targets.Select(t => t.Id)));
    }

    [Fact]
    public void Unknown_agents_are_rejected()
    {
        Assert.False(SkillTargets.TryParse("claude,notepad", out _, out var error));
        Assert.Contains("notepad", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Detects_the_agents_installed_in_the_profile()
    {
        using var temp = new TempDirectory();
        Assert.Equal([SkillTargets.Claude, SkillTargets.Shared], SkillTargets.Detect(temp.Path)); // nothing found

        Directory.CreateDirectory(temp.Combine(".codex"));
        Assert.Equal([SkillTargets.Shared], SkillTargets.Detect(temp.Path));

        Directory.CreateDirectory(temp.Combine(".claude"));
        Directory.CreateDirectory(temp.Combine(".gemini", "antigravity"));
        Assert.Equal([SkillTargets.Claude, SkillTargets.Shared, SkillTargets.Antigravity], SkillTargets.Detect(temp.Path));
    }

    [Fact]
    public void Folders_are_written_once_per_path()
    {
        using var temp = new TempDirectory();
        var home = temp.Combine("home");
        var project = temp.Combine("project");

        var user = SkillTargets.Folders(SkillTargets.All, project: null, home);
        Assert.Equal(
            [Path.Combine(home, ".claude", "skills"), Path.Combine(home, ".agents", "skills"), Path.Combine(home, ".gemini", "config", "skills")],
            user.Select(f => f.Folder));

        var inProject = SkillTargets.Folders(SkillTargets.All, project, home);
        Assert.Equal([Path.Combine(project, ".claude", "skills"), Path.Combine(project, ".agents", "skills")], inProject.Select(f => f.Folder));
        Assert.Contains("Antigravity", inProject[1].Agents, StringComparison.Ordinal);
    }
}
