using Earshot.App.Services;
using Earshot.App.ViewModels;
using Earshot.Core.Configuration;
using Earshot.Core.Output;

namespace Earshot.App.Tests;

public sealed class DetailsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "earshot-app-tests", Guid.NewGuid().ToString("N"));

    public DetailsTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void TheListReadsDetailsAsTheSettingsSay()
    {
        var options = new EarshotOptions();
        Assert.Equal((true, true), Read(options));

        options.Details.FromSummary = false;
        Assert.Equal((false, true), Read(options));

        options.Details.FromSummary = true;
        options.Details.ShowInList = false;
        Assert.Equal((false, false), Read(options));

        static (bool, bool) Read(EarshotOptions o) =>
            MeetingsViewModel.WithDetails(new MeetingFilter(), o) is var f ? (f.AgentDetails, f.LocalDetails) : default;
    }

    [Fact]
    public void AMeetingShowsItsSubjectAndKeepsTheTitleTheAppShowed()
    {
        var start = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.FromHours(-3));
        var details = MeetingDetails.Clean("Status da SEFIN", ["SEFIN"], ["Bruna"], "Resumo.", DetailsSource.Local, "qwen3.5-4b");

        var plain = new MeetingItem(new MeetingEntry("a.md", "teams", "Daily", start, TimeSpan.FromMinutes(10), "pt", null), [], 0);
        var described = new MeetingItem(new MeetingEntry("a.md", "teams", "Daily", start, TimeSpan.FromMinutes(10), "pt", null, details), [], 0);
        var untitled = new MeetingItem(new MeetingEntry("a.md", "teams", null, start, null, "pt", null, details), [], 0);

        Assert.Equal("Daily", plain.Title);
        Assert.False(plain.HasAbout || plain.HasTags || plain.HasPeople);
        Assert.Null(plain.DetailsSource);

        Assert.Equal("Status da SEFIN", described.Title);
        Assert.Contains("teams: Daily", described.Detail, StringComparison.Ordinal);
        Assert.Equal(("Resumo.", "Bruna"), (described.About, described.PeopleText));
        Assert.Contains("qwen3.5-4b", described.DetailsSource, StringComparison.Ordinal);
        Assert.Contains("Resumo.", described.ToString(), StringComparison.Ordinal);

        Assert.Equal("Status da SEFIN", untitled.Title);
        Assert.Contains("teams", untitled.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ClickingATagSearchesForIt()
    {
        var settings = Settings();
        var meetings = new MeetingsViewModel(settings);

        meetings.SearchTagCommand.Execute("Progress Tracker");
        Assert.Equal("\"Progress Tracker\"", meetings.Query);
        meetings.SearchTagCommand.Execute("SEFIN");
        Assert.Equal("SEFIN", meetings.Query);
        Assert.False(meetings.CanDescribe); // no language model downloaded
    }

    [Fact]
    public void TheDetailsSwitchesAreSavedAndAModelMustBeDownloadedToWriteThem()
    {
        var settings = Settings();
        var page = new ModelsViewModel(settings, new Notifier()).Details;

        page.Generate = true;
        page.UseGpu = false;
        page.ShowInList = false;
        page.FromSummary = false;

        var saved = new ConfigStore(Path.Combine(_directory, "config.json")).Load().Details;
        Assert.Equal((true, false, false, false), (saved.Generate, saved.UseGpu, saved.ShowInList, saved.FromSummary));
        Assert.False(page.Ready);
        Assert.False(page.CanDescribeAll);
        Assert.Contains(page.Models, m => m.IsInUse && m.CanDownload);
        Assert.Contains("details", ModelSetup.Missing(settings.Options)); // the banner offers the download
    }

    private SettingsService Settings()
    {
        var settings = new SettingsService(new ConfigStore(Path.Combine(_directory, "config.json")));
        settings.Load();
        settings.Edit(o =>
        {
            o.Output.TranscriptsDir = Path.Combine(_directory, "transcripts");
            o.Model.Directory = Path.Combine(_directory, "models");
            o.Transcription.Enabled = false; // no Whisper model needed here
        });
        return settings;
    }
}
