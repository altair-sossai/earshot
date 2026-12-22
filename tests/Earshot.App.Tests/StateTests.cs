using Earshot.App.Localization;
using Earshot.App.ViewModels;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;

namespace Earshot.App.Tests;

/// <summary>How the recorder's status file is shown in the window.</summary>
[Collection("Language")]
public sealed class StateTests
{
    [Fact]
    public void KindFollowsTheRecorder()
    {
        Assert.Equal(EngineKind.Stopped, StatusMonitor.Describe(false, Status(EngineState.Recording)));
        Assert.Equal(EngineKind.Starting, StatusMonitor.Describe(true, null));
        Assert.Equal(EngineKind.Listening, StatusMonitor.Describe(true, Status(EngineState.Listening)));
        Assert.Equal(EngineKind.Recording, StatusMonitor.Describe(true, Status(EngineState.Recording, queue: 2)));
        Assert.Equal(EngineKind.Working, StatusMonitor.Describe(true, Status(EngineState.Listening, queue: 1)));
        Assert.Equal(EngineKind.Paused, StatusMonitor.Describe(true, Status(EngineState.Listening) with { PausedUntil = DateTimeOffset.Now.AddHours(1) }));
    }

    [Fact]
    public void RecordingShowsTheAppAndTheTime()
    {
        var before = Loc.Language;
        try
        {
            Loc.Language = AppLanguage.English;
            var (title, detail) = HomeViewModel.Describe(EngineKind.Recording, Status(EngineState.Recording) with { CurrentApp = "ms-teams", RecordingSeconds = 3725 });
            Assert.Equal("Recording · Microsoft Teams", title);
            Assert.Equal("1:02:05", detail);
            Assert.Equal("Meetings in line: 3", HomeViewModel.Describe(EngineKind.Working, Status(EngineState.Listening, queue: 3)).Detail);
            Assert.Equal("Recording all the time (continuous mode).",
                HomeViewModel.Describe(EngineKind.Listening, Status(EngineState.Listening) with { Mode = TriggerMode.Continuous }).Detail);
        }
        finally
        {
            Loc.Language = before;
        }
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(59, "00:59")]
    [InlineData(61, "01:01")]
    [InlineData(3600, "1:00:00")]
    public void TimesAreShort(int seconds, string expected) => Assert.Equal(expected, Durations.Short(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void ThePagesThatShowWhatChangesAreBroughtUpToDateWhenOpened()
    {
        Type[] refreshed = [typeof(HomeViewModel), typeof(MeetingsViewModel), typeof(PeopleViewModel), typeof(AppsViewModel), typeof(TranscriptionViewModel), typeof(ModelsViewModel), typeof(AiViewModel), typeof(TasksViewModel), typeof(TaskSettingsViewModel)];
        Type[] still = [typeof(RecordingViewModel), typeof(FilesViewModel), typeof(PreferencesViewModel), typeof(AboutViewModel)];

        Assert.All(refreshed, t => Assert.True(t.IsAssignableTo(typeof(IPageShown)), t.Name));
        Assert.All(still, t => Assert.False(t.IsAssignableTo(typeof(IPageShown)), t.Name));
    }

    private static StatusSnapshot Status(EngineState state, int queue = 0) => new(
        "1.0.0", 1, DateTimeOffset.Now, state, TriggerMode.MicActivity, null, 0, 0, 0, queue, null, 0, null, null,
        "base", "pt", "C:\\t", []);
}
