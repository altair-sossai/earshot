using System.Net;
using System.Net.Http;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.Core;
using Earshot.Core.Agents;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>
/// The first run: its three steps, the download that runs behind them, and what is saved at the end. A first run that is
/// closed or fails halfway comes back; failed downloads are explained in plain words.
/// </summary>
[Collection("Language")]
public sealed class SetupDownloadTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly AppLanguage _before = Loc.Language;
    private readonly SettingsService _settings;
    private readonly AgentConnector _agents;

    public SetupDownloadTests()
    {
        Loc.Language = AppLanguage.English;
        _settings = new SettingsService(new ConfigStore(_temp.Combine("config.json")));
        _settings.Load();
        _settings.Options.Model.Directory = _temp.Combine("models");
        _agents = new AgentConnector(_temp.Combine("profile"), isolated: true);
    }

    public void Dispose()
    {
        Loc.Language = _before;
        _temp.Dispose();
    }

    private SetupViewModel Setup(EngineClient engine, Func<EarshotOptions, IProgress<DownloadProgress>?, CancellationToken, Task>? download = null) =>
        new(_settings, engine, new NoDialogs())
        {
            Download = download ?? ((_, _, _) => Task.CompletedTask),
            Connector = _agents,
            IsAppInstalled = _ => false,
            SavePreferences = _ => { },
        };

    private static async Task ThroughAsync(SetupViewModel setup)
    {
        for (var i = 0; i < 3; i++)
        {
            await setup.NextCommand.ExecuteAsync(null);
        }
    }

    private EarshotOptions Saved() => new ConfigStore(_settings.Path).Load();

    [Fact]
    public async Task TheSettingsAreSavedOnlyAfterTheDownload()
    {
        var engine = new StartingEngine();
        var download = new TaskCompletionSource();
        var downloads = 0;
        var setup = Setup(engine, (_, _, _) =>
        {
            downloads++;
            return download.Task;
        });
        setup.Language = "pt";
        var completed = false;
        setup.Completed += () => completed = true;

        await setup.NextCommand.ExecuteAsync(null);
        Assert.True(setup.IsDownloading); // behind the next steps
        Assert.Equal(1, setup.Step);
        await setup.NextCommand.ExecuteAsync(null);
        var finishing = setup.NextCommand.ExecuteAsync(null);
        Assert.True(setup.IsWorking);
        Assert.False(setup.CanGoBack);
        Assert.False(_settings.Exists); // closing the window now brings the setup back the next time
        download.SetResult();
        await finishing;

        Assert.Equal(1, downloads);
        Assert.True(_settings.Exists);
        Assert.Equal("pt", Saved().Transcription.Language);
        Assert.Equal(1, engine.Starts);
        Assert.True(completed);
    }

    [Fact]
    public async Task AFailedDownloadKeepsTheSetupSaysWhatToDoAndIsTriedAgain()
    {
        var engine = new StartingEngine();
        var online = false;
        var setup = Setup(engine, (_, _, _) => online ? Task.CompletedTask : throw new HttpRequestException("No connection could be made because the target machine actively refused it."));

        await ThroughAsync(setup);

        Assert.False(_settings.Exists);
        Assert.Equal(0, engine.Starts);
        Assert.False(setup.IsWorking);
        Assert.False(setup.IsDownloading);
        Assert.Contains(Loc.T("download.problem.offline"), setup.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("actively refused", setup.Error, StringComparison.Ordinal);

        online = true;
        await setup.NextCommand.ExecuteAsync(null);

        Assert.Null(setup.Error);
        Assert.True(_settings.Exists);
        Assert.Equal(1, engine.Starts);
    }

    [Fact]
    public async Task AnotherModelStopsTheDownloadAndStartsItsOwn()
    {
        var asked = new List<(string Model, CancellationToken Stop)>();
        var setup = Setup(new StartingEngine(), async (options, _, stop) =>
        {
            asked.Add((options.Model.Name, stop));
            if (options.Model.Name != "tiny")
            {
                await Task.Delay(Timeout.Infinite, stop);
            }
        });

        await setup.NextCommand.ExecuteAsync(null);
        setup.BackCommand.Execute(null);
        Assert.Equal(0, setup.Step);
        setup.Model = "tiny";
        await ThroughAsync(setup);

        Assert.Equal("tiny", asked[^1].Model);
        Assert.Equal(2, asked.Count);
        Assert.True(asked[0].Stop.IsCancellationRequested);
        Assert.Null(setup.Error);
        Assert.Equal("tiny", Saved().Model.Name);
    }

    [Fact]
    public async Task ByDefaultTextsAreKeptOnlyOldAudioGoesAndNoAssistantIsConnected()
    {
        var engine = new RecordingCli(@"C:\Earshot\earshot.exe");
        var setup = Setup(engine);
        setup.StartWithWindows = false;

        await ThroughAsync(setup);

        var saved = Saved();
        Assert.Equal(30, saved.Retention.Days);
        Assert.False(saved.Retention.DeleteTranscripts);
        Assert.True(saved.Retention.DeleteAudio && saved.Retention.DeleteTranscriptAudio);
        Assert.False(saved.Details.Generate);
        Assert.False(saved.TaskDetection.Enabled);
        Assert.Equal(["start"], engine.Calls);
        Assert.Null(setup.Notice);
    }

    [Fact]
    public async Task WhatIsKeptIsChosenInWords()
    {
        var setup = Setup(new StartingEngine());
        setup.AudioDays = 90;
        setup.KeepTranscripts = false;
        Assert.True(setup.CanDeleteTranscripts);
        await ThroughAsync(setup);
        Assert.Equal((90, true), (Saved().Retention.Days, Saved().Retention.DeleteTranscripts));

        setup = Setup(new StartingEngine());
        setup.KeepTranscripts = false;
        setup.AudioDays = 0; // everything forever
        Assert.True(setup.KeepTranscripts);
        Assert.False(setup.CanDeleteTranscripts);
        await ThroughAsync(setup);
        Assert.Equal((0, false), (Saved().Retention.Days, Saved().Retention.DeleteTranscripts));
    }

    [Fact]
    public async Task AnAssistantIsConnectedAtTheEnd()
    {
        Directory.CreateDirectory(_temp.Combine("profile", ".codex"));
        var engine = new RecordingCli(@"C:\Earshot\earshot.exe");
        var setup = Setup(engine);
        setup.StartWithWindows = false;
        setup.Assistant = "codex";
        Assert.Equal(Loc.F("setup.assistant.connects", "Codex"), setup.AssistantText);

        await ThroughAsync(setup);

        Assert.Equal(["start", "connect codex"], engine.Calls);
        Assert.Null(setup.Notice);
        Assert.Equal("codex", Saved().TaskDetection.Target);
        Assert.False(Saved().TaskDetection.ShowClaude);
    }

    [Fact]
    public async Task AnAssistantThatIsNotHereDoesNotStopTheSetup()
    {
        var engine = new RecordingCli(@"C:\Earshot\earshot.exe");
        var setup = Setup(engine);
        setup.StartWithWindows = false;
        setup.Assistant = "claude";
        Assert.Equal(Loc.F("setup.assistant.missing", "Claude"), setup.AssistantText);
        var completed = false;
        setup.Completed += () => completed = true;

        await ThroughAsync(setup);

        Assert.True(completed);
        Assert.Equal(["start"], engine.Calls);
        Assert.Null(setup.Notice); // the step already said it
    }

    [Fact]
    public async Task AnAssistantThatCouldNotBeConnectedIsSaidAtTheEnd()
    {
        Directory.CreateDirectory(_temp.Combine("profile", ".codex"));
        var setup = Setup(new StartingEngine()); // no command line answers
        setup.StartWithWindows = false;
        setup.Assistant = "codex";
        var completed = false;
        setup.Completed += () => completed = true;

        await ThroughAsync(setup);

        Assert.True(completed);
        Assert.Equal(Loc.F("setup.assistant.later", "Codex"), setup.Notice);
    }

    [Fact]
    public void TheBarSaysWhenOnlyTheSummariesWait()
    {
        var preferences = new AppPreferences();
        MainViewModel Main() => new(_settings, new StatusMonitor(new StoppedEngine(), poll: false), new Notifier(), new NoDialogs(), preferences);
        var main = Main();
        Assert.True(main.ModelsMissing);
        Assert.Equal(Loc.T("banner.models"), main.ModelsText);

        foreach (var file in new[]
                 {
                     ModelCatalog.FilePath(_settings.Options.Model, ModelCatalog.Find(_settings.Options.Model.Name)!), ModelCatalog.VadPath(_settings.Options.Model),
                     ModelCatalog.SegmentationPath(_settings.Options.Model), ModelCatalog.SpeakerEmbeddingPath(_settings.Options.Model),
                 })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "model");
        }

        _settings.Options.Details.Generate = true;
        main = Main();
        Assert.True(main.ModelsMissing);
        Assert.Equal(Loc.T("banner.summaries"), main.ModelsText);
        main.Models.DownloadText = "Downloading 12%";
        Assert.Equal("Downloading 12%", main.ModelsText);
    }

    [Fact]
    public void TheAssistantIsTheMainButtonOfTheTasks()
    {
        static TaskDetectionOptions Use(string assistant, params string[] installed)
        {
            var tasks = new TaskDetectionOptions();
            SetupViewModel.UseAssistant(tasks, assistant, installed.Contains);
            SetupViewModel.UseAssistant(tasks, assistant, installed.Contains); // twice is the same as once
            return tasks;
        }

        Assert.Equal(["claude"], Use("claude").SendTargets());
        Assert.Equal(["claude", "codex"], Use("claude", "codex").SendTargets());
        Assert.Equal(["codex"], Use("codex").SendTargets());
        Assert.Equal(["ChatGPT"], Use(SetupViewModel.ChatGpt).SendTargets());
        Assert.Equal(["ChatGPT", "codex", "claude"], Use(SetupViewModel.ChatGpt, "claude", "codex").SendTargets());
        Assert.Empty(Use(SetupViewModel.Other, "claude").SendTargets()); // the prompt is copied
        Assert.Equal(new TaskDetectionOptions().SendTargets(), Use(SetupViewModel.None).SendTargets());

        var options = new EarshotOptions();
        SetupViewModel.UseAssistant(options.TaskDetection, SetupViewModel.ChatGpt, _ => false);
        Assert.Empty(ConfigValidator.Validate(options));
    }

    [Fact]
    public void TheMeetingsFollowTheLanguageOfTheAppUntilTheUserPicksOne()
    {
        var preferences = new AppPreferences();
        var setup = new SetupViewModel(_settings, new StoppedEngine(), new NoDialogs(), preferences) { Connector = _agents, SavePreferences = _ => { } };
        var again = 0;
        setup.LanguageChanged += () => again++;
        Assert.Equal("auto", setup.Language); // Windows in English says little about the meetings

        setup.UiLanguage = LanguageChoice.Portuguese;
        Assert.Equal(AppLanguage.Portuguese, Loc.Language);
        Assert.Equal(LanguageChoice.Portuguese, preferences.Language);
        Assert.Equal("pt", setup.Language);
        Assert.Equal("Continuar", setup.NextText);
        Assert.Equal(1, again);

        setup.Language = "en";
        setup.UiLanguage = LanguageChoice.Spanish;
        Assert.Equal("en", setup.Language); // the app in Spanish, the meetings in English
        Assert.Equal(2, again);

        setup.Language = null!; // a list going away with its window
        Assert.Equal("en", setup.Language);
    }

    [Fact]
    public void TheDownloadSaysHowMuchAndHowLong()
    {
        var estimate = new DownloadEstimate();
        var start = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        Assert.Null(estimate.Add(start, 0, 1_000_000_000));
        Assert.Null(estimate.Add(start.AddSeconds(1), 10_000_000, 1_000_000_000)); // too early to say
        var left = estimate.Add(start.AddSeconds(4), 40_000_000, 1_000_000_000);
        Assert.Equal(TimeSpan.FromSeconds(96), left);

        Loc.Language = AppLanguage.Portuguese;
        Assert.Equal("Baixando o reconhecimento de fala: 40 MB de 1,0 GB · faltam cerca de 2 min", SetupViewModel.DescribeDownload(new("large-v3-q5_0", 0.04, 40_000_000, 1_000_000_000), left));
        Assert.Equal("falta menos de um minuto", DownloadEstimate.Describe(TimeSpan.FromSeconds(20)));
        Assert.Equal(Loc.T("setup.download.rest"), SetupViewModel.DescribeDownload(new("vad", 0), null));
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
