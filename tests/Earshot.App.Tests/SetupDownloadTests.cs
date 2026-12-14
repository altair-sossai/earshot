using System.Net;
using System.Net.Http;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>A first run that is closed or fails halfway comes back; failed downloads are explained in plain words.</summary>
[Collection("Language")]
public sealed class SetupDownloadTests
{
    private static SettingsService NewSettings(TempDirectory temp)
    {
        var settings = new SettingsService(new ConfigStore(temp.Combine("config.json")));
        settings.Load();
        return settings;
    }

    [Fact]
    public async Task TheSettingsAreSavedOnlyAfterTheDownload()
    {
        using var temp = new TempDirectory();
        var settings = NewSettings(temp);
        var engine = new StartingEngine();
        var download = new TaskCompletionSource();
        var setup = new SetupViewModel(settings, engine, new NoDialogs(), (_, _, _) => download.Task) { Language = "pt" };
        var completed = false;
        setup.Completed += () => completed = true;

        var finishing = setup.FinishCommand.ExecuteAsync(null);
        Assert.False(settings.Exists); // closing the window now brings the setup back the next time
        download.SetResult();
        await finishing;

        Assert.True(settings.Exists);
        Assert.Equal("pt", new ConfigStore(settings.Path).Load().Transcription.Language);
        Assert.Equal(1, engine.Starts);
        Assert.True(completed);
    }

    [Fact]
    public async Task AFailedDownloadKeepsTheSetupAndSaysWhatToDo()
    {
        using var temp = new TempDirectory();
        var settings = NewSettings(temp);
        var engine = new StartingEngine();
        var setup = new SetupViewModel(settings, engine, new NoDialogs(), (_, _, _) =>
            throw new HttpRequestException("No connection could be made because the target machine actively refused it."));

        await setup.FinishCommand.ExecuteAsync(null);

        Assert.False(settings.Exists);
        Assert.Equal(0, engine.Starts);
        Assert.False(setup.IsWorking);
        Assert.Contains(Loc.T("download.problem.offline"), setup.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("actively refused", setup.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void EachProblemHasItsOwnWords()
    {
        Assert.Equal(Loc.T("download.problem.offline"), DownloadProblem.Describe(new HttpRequestException("no such host")));
        Assert.Equal(Loc.T("download.problem.offline"), DownloadProblem.Describe(new DownloadInterruptedException("dropped")));
        Assert.Equal(Loc.F("download.problem.server", 503), DownloadProblem.Describe(new HttpRequestException("503", null, HttpStatusCode.ServiceUnavailable)));
        Assert.Equal(Loc.T("download.problem.disk"), DownloadProblem.Describe(new IOException("full", unchecked((int)0x80070070))));
        Assert.Equal(Loc.T("download.problem.busy"), DownloadProblem.Describe(new IOException("in use", unchecked((int)0x80070020))));
        Assert.Equal(Loc.T("download.problem.damaged"), DownloadProblem.Describe(new InvalidDataException("hash")));
        Assert.Equal(Loc.T("download.problem.save"), DownloadProblem.Describe(new UnauthorizedAccessException("denied")));
    }

    [Fact]
    public void HomeSaysTheRecorderIsDownloading()
    {
        Assert.Equal(Loc.T("state.starting.download"), HomeViewModel.Describe(EngineKind.Starting, null, downloading: true).Detail);
        Assert.Equal("", HomeViewModel.Describe(EngineKind.Starting, null).Detail);
    }
}
