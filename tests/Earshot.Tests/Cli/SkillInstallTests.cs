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
}
