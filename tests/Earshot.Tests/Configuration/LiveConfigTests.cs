using Earshot.Core.Configuration;
using Earshot.Tests.Support;

namespace Earshot.Tests.Configuration;

public class LiveConfigTests
{
    [Fact]
    public void Changed_lists_each_setting_that_differs()
    {
        var a = new EarshotOptions();
        var b = new EarshotOptions();
        b.Transcription.Language = "pt";
        b.Trigger.IgnoredApps = ["discord"];
        b.Trigger.Mode = TriggerMode.Continuous;

        Assert.Equal(
            ["Transcription.Language", "Trigger.IgnoredApps", "Trigger.Mode"],
            LiveConfig.Changed(a, b).Order(StringComparer.Ordinal));
        Assert.Empty(LiveConfig.Changed(a, new EarshotOptions()));
    }

    [Theory]
    [InlineData("Trigger.Mode", true)]
    [InlineData("Trigger.PollSeconds", true)]
    [InlineData("Output.AudioDir", true)]
    [InlineData("Screenshots.Enabled", true)]
    [InlineData("Updates.Check", true)]
    [InlineData("Trigger.IgnoredApps", false)]
    [InlineData("Transcription.Language", false)]
    [InlineData("Output.TranscriptsDir", false)]
    public void Knows_which_settings_need_a_restart(string key, bool restart) =>
        Assert.Equal(restart, LiveConfig.IsRestartOnly(key));

    [Fact]
    public void Apply_swaps_live_sections_and_keeps_restart_only_values()
    {
        var current = new EarshotOptions();
        var trigger = current.Trigger;
        var fresh = new EarshotOptions();
        fresh.Transcription.Language = "pt";
        fresh.Trigger.IgnoredApps = ["discord"];
        fresh.Trigger.Mode = TriggerMode.Continuous;
        fresh.Output.AudioDir = @"C:\elsewhere";

        var result = LiveConfig.Apply(current, fresh);

        Assert.Contains("Transcription.Language", result.Applied);
        Assert.Contains("Trigger.IgnoredApps", result.Applied);
        Assert.Equal(["Output.AudioDir", "Trigger.Mode"], result.NeedRestart.Order(StringComparer.Ordinal));
        Assert.Equal("pt", current.Transcription.Language);
        Assert.Equal(["discord"], current.Trigger.IgnoredApps);
        Assert.NotSame(trigger, current.Trigger); // the mic loop notices a new Trigger and reconfigures
        Assert.Equal(TriggerMode.MicActivity, current.Trigger.Mode);
        Assert.NotEqual(@"C:\elsewhere", current.Output.AudioDir);
    }

    [Fact]
    public void Every_setting_that_needs_a_restart_keeps_its_running_value()
    {
        var current = new EarshotOptions();
        var screenshots = current.Screenshots;
        var updates = current.Updates;
        var fresh = new EarshotOptions();
        fresh.Transcription.Language = "pt";
        fresh.Trigger.Mode = TriggerMode.Continuous;
        fresh.Trigger.PollSeconds = current.Trigger.PollSeconds + 3;
        fresh.Trigger.ChunkMinutes = current.Trigger.ChunkMinutes + 5;
        fresh.Output.AudioDir = @"C:\elsewhere";
        fresh.Screenshots.Hotkey = "Ctrl+Alt+F9";
        fresh.Updates.AutoCheck = !current.Updates.AutoCheck;
        var running = (current.Trigger.Mode, current.Trigger.PollSeconds, current.Trigger.ChunkMinutes, current.Output.AudioDir);

        var result = LiveConfig.Apply(current, fresh);

        Assert.Equal(["Transcription.Language"], result.Applied);
        Assert.Equal(
            ["Output.AudioDir", "Screenshots.Hotkey", "Trigger.ChunkMinutes", "Trigger.Mode", "Trigger.PollSeconds", "Updates.AutoCheck"],
            result.NeedRestart.Order(StringComparer.Ordinal));
        Assert.Equal(running, (current.Trigger.Mode, current.Trigger.PollSeconds, current.Trigger.ChunkMinutes, current.Output.AudioDir));
        Assert.Same(fresh.Trigger, current.Trigger); // fresh took back the running values: its sections are the running ones now
        Assert.Same(screenshots, current.Screenshots);
        Assert.Same(updates, current.Updates);
        Assert.Equal(["Trigger.Mode", "Trigger.PollSeconds", "Trigger.ChunkMinutes", "Output.AudioDir", "Screenshots.*", "Updates.*"], LiveConfig.RestartOnly);
    }

    [Fact]
    public void Apply_with_only_restart_settings_changes_nothing()
    {
        var current = new EarshotOptions();
        var trigger = current.Trigger;
        var fresh = new EarshotOptions();
        fresh.Trigger.PollSeconds = 9;

        var result = LiveConfig.Apply(current, fresh);

        Assert.Empty(result.Applied);
        Assert.Equal(["Trigger.PollSeconds"], result.NeedRestart);
        Assert.Same(trigger, current.Trigger);
    }
}

public class ConfigReloaderTests
{
    [Fact]
    public void Applies_a_valid_change_once()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        store.Save(new EarshotOptions());
        var current = store.Load();
        var reloader = new ConfigReloader(store, current);
        LiveConfig.Result? raised = null;
        reloader.Applied += r => raised = r;

        Assert.Null(reloader.CheckNow());

        var edited = store.Load();
        edited.Transcription.Language = "en";
        Save(store, edited, 1);

        var result = reloader.CheckNow();
        Assert.NotNull(result);
        Assert.Same(result, raised);
        Assert.Equal(["Transcription.Language"], result.Applied);
        Assert.Equal("en", current.Transcription.Language);
        Assert.Null(reloader.CheckNow());
    }

    [Fact]
    public void Keeps_the_current_configuration_when_the_file_is_invalid()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        store.Save(new EarshotOptions());
        var current = store.Load();
        var reloader = new ConfigReloader(store, current);

        File.WriteAllText(store.Path, "{ not json");
        File.SetLastWriteTimeUtc(store.Path, DateTime.UtcNow.AddSeconds(1));
        Assert.Null(reloader.CheckNow());

        var invalid = new EarshotOptions();
        invalid.Transcription.Language = "pt";
        invalid.Trigger.GraceSeconds = -5;
        Save(store, invalid, 2);
        Assert.Null(reloader.CheckNow());
        Assert.NotEqual("pt", current.Transcription.Language);

        invalid.Trigger.GraceSeconds = 30;
        Save(store, invalid, 3);
        Assert.NotNull(reloader.CheckNow());
        Assert.Equal("pt", current.Transcription.Language);
    }

    [Fact]
    public void Reports_a_setting_that_needs_a_restart_once()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        store.Save(new EarshotOptions());
        var current = store.Load();
        var reloader = new ConfigReloader(store, current);

        var edited = store.Load();
        edited.Trigger.PollSeconds = 9;
        Save(store, edited, 1);
        Assert.Equal(["Trigger.PollSeconds"], reloader.CheckNow()!.NeedRestart);

        edited.Transcription.Language = "pt";
        Save(store, edited, 2);
        var second = reloader.CheckNow()!;
        Assert.Equal(["Transcription.Language"], second.Applied);

        edited.Output.Notifications = !edited.Output.Notifications;
        Save(store, edited, 3);
        Assert.NotNull(reloader.CheckNow());
        Assert.NotEqual(9, current.Trigger.PollSeconds);
    }

    private static void Save(ConfigStore store, EarshotOptions options, int seconds)
    {
        store.Save(options);
        File.SetLastWriteTimeUtc(store.Path, DateTime.UtcNow.AddSeconds(seconds));
    }
}
