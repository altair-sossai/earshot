using Earshot.Core.Configuration;

namespace Earshot.Tests.Configuration;

public class OutputFoldersTests
{
    [Fact]
    public void The_folders_expand_environment_variables()
    {
        var output = new OutputOptions { TranscriptsDir = @"%EARSHOT_TEST_ROOT%\Transcripts", AudioDir = @"%EARSHOT_TEST_ROOT%\recordings" };
        Environment.SetEnvironmentVariable("EARSHOT_TEST_ROOT", @"D:\Meetings");
        try
        {
            Assert.Equal(@"D:\Meetings\Transcripts", output.ExpandedTranscriptsDir);
            Assert.Equal(@"D:\Meetings\recordings", output.ExpandedAudioDir);
            Assert.Equal(@"%EARSHOT_TEST_ROOT%\Transcripts", output.TranscriptsDir); // the setting keeps the variable
        }
        finally
        {
            Environment.SetEnvironmentVariable("EARSHOT_TEST_ROOT", null);
        }
    }

    [Fact]
    public void The_expanded_folders_are_not_settings()
    {
        var options = new EarshotOptions();

        Assert.DoesNotContain("Expanded", ConfigStore.Serialize(options), StringComparison.Ordinal);
        Assert.DoesNotContain(ConfigPath.List(options), entry => entry.Key.Contains("Expanded", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => ConfigPath.Set(options, "Output.ExpandedTranscriptsDir", @"C:\x"));
    }
}
