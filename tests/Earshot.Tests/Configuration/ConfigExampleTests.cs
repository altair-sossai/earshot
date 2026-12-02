using Earshot.Core.Configuration;

namespace Earshot.Tests.Configuration;

public class ConfigExampleTests
{
    private static string RepoFile(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Earshot.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, name);
    }

    [Fact]
    public void Example_configuration_is_valid_and_lists_every_key()
    {
        var options = new ConfigStore(RepoFile("config.example.json")).Load();
        Assert.Empty(ConfigValidator.Validate(options));

        var text = File.ReadAllText(RepoFile("config.example.json"));
        foreach (var (key, _) in ConfigPath.List(new EarshotOptions()))
        {
            Assert.Contains($"\"{key.Split('.')[1]}\"", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Example_defaults_match_code_defaults()
    {
        var example = new ConfigStore(RepoFile("config.example.json")).Load();
        var defaults = new EarshotOptions();
        foreach (var (key, value) in ConfigPath.List(defaults).Where(k => !k.Key.EndsWith("Dir", StringComparison.Ordinal)))
        {
            Assert.Equal(value, ConfigPath.Get(example, key));
        }
    }
}
