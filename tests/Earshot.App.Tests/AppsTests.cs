using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>The "Apps" page: the name each app is shown by, and whether it is recorded.</summary>
[Collection("Language")]
public sealed class AppsTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    private string ConfigFile => Path.Combine(_temp.Path, "config.json");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task ListsTheAppsOfTheMeetingsAndTheIgnoredOnesAfterThem()
    {
        AddMeeting("0900", "ms-teams");
        AddMeeting("1000", "ms-teams");
        AddMeeting("1100", "newapp");
        AddMeeting("1200", "interview-with-ana"); // audio transcribed by hand: its file's name, not an app
        var page = Page(Settings(o => o.Trigger.IgnoredApps = ["handy"]), "newapp");

        await page.LoadAsync();

        Assert.Equal([("ms-teams", "Microsoft Teams", true), ("newapp", "newapp", true), ("handy", "handy", false)], page.Apps.Select(a => (a.App, a.Name, a.IsRecorded)));
    }

    [Fact]
    public async Task ANameIsSavedAndAnEmptyOneGoesBackToEarshots()
    {
        AddMeeting("0900", "ms-teams");
        var page = Page(Settings(o => o.Trigger.IgnoredApps = []));
        await page.LoadAsync();
        var teams = Assert.Single(page.Apps);

        teams.Name = " Work calls ";
        Assert.Equal("Work calls", teams.Name);
        Assert.Equal("Work calls", Saved().Output.AppNames["ms-teams"]);

        teams.Name = "";
        Assert.Equal("Microsoft Teams", teams.Name);
        Assert.Empty(Saved().Output.AppNames);

        teams.Name = "Microsoft Teams"; // Earshot's own name is not kept as a choice
        Assert.Empty(Saved().Output.AppNames);
    }

    [Fact]
    public async Task TheSwitchIgnoresAndRecordsAnApp()
    {
        AddMeeting("0900", "chrome");
        var page = Page(Settings(o => o.Trigger.IgnoredApps = ["handy"]));
        await page.LoadAsync();
        var chrome = page.Apps.Single(a => a.App == "chrome");

        chrome.IsRecorded = false;
        Assert.False(chrome.IsRecorded);
        Assert.Equal(["handy", "chrome"], Saved().Trigger.IgnoredApps);

        chrome.IsRecorded = true;
        Assert.True(chrome.IsRecorded);
        Assert.Equal(["handy"], Saved().Trigger.IgnoredApps);
    }

    [Fact]
    public async Task AnAppCoveredByAWiderEntrySaysWhichAndFollowsIt()
    {
        var before = Loc.Language;
        try
        {
            Loc.Language = AppLanguage.English;
            AddMeeting("0900", "steamwebhelper");
            var page = Page(Settings(o => o.Trigger.IgnoredApps = ["steam"]), "steamwebhelper");
            await page.LoadAsync();
            var helper = page.Apps.Single(a => a.App == "steamwebhelper");
            var changed = new List<string?>();
            helper.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            Assert.False(helper.IsRecorded);
            Assert.False(helper.CanSwitch);
            Assert.Equal("Ignored because of \"steam\".", helper.DecidedBy);

            page.Apps.Single(a => a.App == "steam").IsRecorded = true;

            Assert.NotEmpty(changed);
            Assert.True(helper.IsRecorded);
            Assert.True(helper.CanSwitch);
        }
        finally
        {
            Loc.Language = before;
        }
    }

    [Fact]
    public async Task WithOnlyAppsTheOthersAreNotRecorded()
    {
        AddMeeting("0900", "ms-teams");
        AddMeeting("1000", "chrome");
        var page = Page(Settings(o =>
        {
            o.Trigger.IgnoredApps = [];
            o.Trigger.OnlyApps = ["teams"];
        }));

        await page.LoadAsync();

        Assert.Equal([("ms-teams", true, true), ("chrome", false, false)], page.Apps.Select(a => (a.App, a.IsRecorded, a.CanSwitch)));
    }

    [Fact]
    public void AnAppThatIsNotInTheListCanBeIgnored()
    {
        var page = Page(Settings(o => o.Trigger.IgnoredApps = []));
        Assert.False(page.HasApps);

        page.NewApp = "  ";
        page.IgnoreAppCommand.Execute(null);
        Assert.False(page.HasApps);

        page.NewApp = " steam ";
        page.IgnoreAppCommand.Execute(null);

        Assert.Equal("", page.NewApp);
        Assert.False(Assert.Single(page.Apps).IsRecorded);
        Assert.Equal(["steam"], Saved().Trigger.IgnoredApps);
    }

    private static AppsViewModel Page(SettingsService settings, params string[] remembered) =>
        new(settings, new Notifier(), new StatusMonitor(new StoppedEngine(), poll: false))
        {
            Remembered = () => remembered.Select(app => MicUsage.FromRegistryKey($"C:#Apps#{app}.exe", isPackaged: false)).ToList(),
        };

    private SettingsService Settings(Action<EarshotOptions> edit)
    {
        var settings = new SettingsService(new ConfigStore(ConfigFile));
        settings.Load();
        settings.Edit(o => o.Output.TranscriptsDir = _temp.Path);
        settings.Edit(edit);
        return settings;
    }

    private EarshotOptions Saved() => new ConfigStore(ConfigFile).Load();

    private void AddMeeting(string time, string app)
    {
        var day = Directory.CreateDirectory(Path.Combine(_temp.Path, "2026-12-04")).FullName;
        File.WriteAllText(
            Path.Combine(day, $"{time}-{app}.md"),
            $"---\napp: {app}\nstart: 2026-12-04T{time[..2]}:{time[2..]}:00-03:00\ngenerator: Earshot 0.1.44\n---\n\n# Transcript\n\n**[00:00:01] Me:** Hello.\n");
    }
}
