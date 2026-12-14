using Earshot.App.Services;
using Earshot.App.ViewModels;

namespace Earshot.App.Tests;

/// <summary>The rows of the Models and AI summaries pages: their buttons and the download they run.</summary>
[Collection("Language")]
public sealed class DownloadableModelTests
{
    [Fact]
    public void DownloadAndUseShowWhenTheyMeanSomething()
    {
        var model = new FakeModel();
        Assert.True(model.CanDownload);
        Assert.False(model.CanUse);

        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        model.IsDownloading = true;
        Assert.False(model.CanDownload);
        Assert.Contains(nameof(DownloadableModel.CanDownload), changed);

        model.IsDownloading = false;
        model.IsDownloaded = true;
        Assert.False(model.CanDownload);
        Assert.True(model.CanUse);

        model.IsInUse = true;
        Assert.False(model.CanUse);
        Assert.True(model.IsReady);
    }

    [Fact]
    public void AChosenModelThatWasNotDownloadedHasNoCheck()
    {
        var model = new FakeModel { IsInUse = true };
        Assert.Equal((true, false), (model.CanDownload, model.IsReady));

        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        model.IsDownloaded = true;

        Assert.True(model.IsReady);
        Assert.Contains(nameof(DownloadableModel.IsReady), changed);
    }

    [Fact]
    public async Task TheButtonsRunWhatTheOwningPageDoes()
    {
        var model = new FakeModel();
        await model.DownloadCommand.ExecuteAsync(null);
        model.UseCommand.Execute(null);
        Assert.Equal(1, model.Downloads);
        Assert.Equal(1, model.Uses);
    }

    [Fact]
    public async Task ADownloadThatWorksReportsProgressAndSaysSo()
    {
        var model = new FakeModel();
        var notifier = new Notifier();
        var refreshed = 0;
        var downloaded = 0;
        var states = new List<bool>();
        await DownloadableModel.RunDownloadAsync(
            model,
            progress =>
            {
                states.Add(model.IsDownloading);
                Assert.Equal(0, model.Progress);
                return Task.CompletedTask;
            },
            notifier,
            () => refreshed++,
            () => downloaded++);

        Assert.Equal([true], states);
        Assert.False(model.IsDownloading);
        Assert.Equal(1, refreshed);
        Assert.Equal(1, downloaded);
        Assert.False(notifier.IsError);
        Assert.Contains("fake-model", notifier.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(System.Net.Http.HttpRequestException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(InvalidDataException))]
    public async Task AFailedDownloadIsExplainedAndTheRowIsFreedAgain(Type error)
    {
        var model = new FakeModel();
        var notifier = new Notifier();
        var refreshed = 0;
        var downloaded = 0;
        await DownloadableModel.RunDownloadAsync(
            model,
            _ => throw (Exception)Activator.CreateInstance(error, "no network")!,
            notifier,
            () => refreshed++,
            () => downloaded++);

        Assert.False(model.IsDownloading);
        Assert.True(model.CanDownload);
        Assert.Equal(1, refreshed);
        Assert.Equal(0, downloaded);
        Assert.True(notifier.IsError);
        Assert.Contains(DownloadProblem.Describe((Exception)Activator.CreateInstance(error, "no network")!), notifier.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherErrorsAreNotSwallowed()
    {
        var model = new FakeModel();
        var refreshed = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DownloadableModel.RunDownloadAsync(model, _ => throw new InvalidOperationException("bug"), new Notifier(), () => refreshed++));
        Assert.False(model.IsDownloading);
        Assert.Equal(1, refreshed);
    }

    private sealed class FakeModel : DownloadableModel
    {
        public int Downloads { get; private set; }

        public int Uses { get; private set; }

        public override string Name => "fake-model";

        public override string Description => "A model for tests.";

        public override string Size => "1 MB";

        protected override Task DownloadThisAsync()
        {
            Downloads++;
            return Task.CompletedTask;
        }

        protected override void UseThis() => Uses++;
    }
}
