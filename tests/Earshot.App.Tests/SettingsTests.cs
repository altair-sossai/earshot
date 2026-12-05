using Earshot.App.Services;
using Earshot.App.ViewModels;
using Earshot.Core.Configuration;
using Earshot.Core.Output;

namespace Earshot.App.Tests;

/// <summary>Settings changed in the window are checked and saved like "earshot config set".</summary>
public sealed class SettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "earshot-app-tests", Guid.NewGuid().ToString("N"));

    public SettingsTests() => Directory.CreateDirectory(_directory);

    private string ConfigPath => Path.Combine(_directory, "config.json");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void AValidChangeIsSaved()
    {
        var settings = Load();
        var result = settings.Edit(o => o.Transcription.Language = "en");

        Assert.True(result.Saved);
        Assert.False(result.NeedsRestart);
        Assert.Equal("en", new ConfigStore(ConfigPath).Load().Transcription.Language);
    }

    [Fact]
    public void AnInvalidChangeIsUndoneAndNotSaved()
    {
        var settings = Load();
        settings.Edit(o => o.Transcription.Speakers = 3);
        var before = File.ReadAllText(ConfigPath);

        var result = settings.Edit(o => o.Transcription.Speakers = 50);

        Assert.False(result.Saved);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(3, settings.Options.Transcription.Speakers);
        Assert.Equal(before, File.ReadAllText(ConfigPath));
    }

    [Fact]
    public void SomeChangesNeedARestart()
    {
        var settings = Load();
        Assert.True(settings.Edit(o => o.Trigger.Mode = TriggerMode.Continuous).NeedsRestart);
        Assert.False(settings.Edit(o => o.Transcription.WhileRecording = !o.Transcription.WhileRecording).NeedsRestart);
    }

    [Fact]
    public void ChangesMadeByTheCommandLineAreReloaded()
    {
        var settings = Load();
        settings.Edit(o => o.Transcription.Language = "pt");
        Assert.False(settings.ReloadIfChanged());

        var other = new ConfigStore(ConfigPath);
        var options = other.Load();
        options.Transcription.Language = "es";
        other.Save(options);

        var reloaded = 0;
        settings.Reloaded += () => reloaded++;
        Assert.True(settings.ReloadIfChanged());
        Assert.Equal("es", settings.Options.Transcription.Language);
        Assert.Equal(1, reloaded);
    }

    [Theory]
    [InlineData("meeting", new[] { TranscriptAudioKinds.Meeting })]
    [InlineData("tracks", new[] { TranscriptAudioKinds.Me, TranscriptAudioKinds.Others })]
    [InlineData("none", new string[0])]
    public void AudioNextToTheTextMapsToTheConfiguration(string choice, string[] expected)
    {
        var settings = Load();
        var page = new FilesViewModel(settings, new Notifier(), new NoDialogs());

        page.TranscriptAudio = choice;

        Assert.Equal(expected, new ConfigStore(ConfigPath).Load().Output.TranscriptAudio);
        Assert.Equal(choice, page.TranscriptAudio);
    }

    [Fact]
    public void AllThreeAudioFiles()
    {
        var settings = Load();
        var page = new FilesViewModel(settings, new Notifier(), new NoDialogs());

        page.TranscriptAudio = "all";

        Assert.Equal(TranscriptAudioKinds.All.Count, settings.Options.Output.TranscriptAudio.Count);
        Assert.Equal("all", page.TranscriptAudio);
    }

    [Fact]
    public void AnInvalidValueShowsAnErrorAndKeepsTheOldOne()
    {
        var settings = Load();
        var notifier = new Notifier();
        var page = new PeopleViewModel(settings, notifier, new NoDialogs(), new ModelsViewModel(settings, notifier));

        page.Speakers = 99;

        Assert.True(notifier.IsError);
        Assert.Equal(0, page.Speakers);
    }

    [Fact]
    public void ARestartOnlyChangeShowsTheRestartBanner()
    {
        var settings = Load();
        var notifier = new Notifier();
        var page = new RecordingViewModel(settings, notifier, new StoppedEngine());

        page.TriggerMode = TriggerMode.Continuous;

        Assert.True(notifier.RestartPending);
    }

    [Fact]
    public void AMicrophoneThatIsNotConnectedDoesNotLookLikeTheDefault()
    {
        var settings = Load();
        settings.Edit(o => o.Audio.MicDevice = "Earshot test mic 0d1e");

        var page = new RecordingViewModel(settings, new Notifier(), new StoppedEngine());

        Assert.Equal("Earshot test mic 0d1e", page.Microphone);
        Assert.Contains(page.Microphones, m => m.Value == "Earshot test mic 0d1e" && m.Label.Contains("Earshot test mic 0d1e", StringComparison.Ordinal) && m.Label != m.Value);
    }

    [Fact]
    public void AnOlderMeetingDoesNotOfferTheUserAsSomeoneToTeach()
    {
        var settings = Load();
        settings.Edit(o => o.Output.MeLabel = "Eu");
        var transcript = Path.Combine(_directory, "older.md");
        File.WriteAllText(transcript, """
            **[00:00:01] Me:** Good morning.

            **[00:00:05] Speaker 2:** Hi.

            **[00:00:09] Me / Speaker 1:** I booked the room.
            """);
        var page = new VoicesViewModel(settings, new Notifier(), new NoDialogs());

        page.Meeting = new Choice<string>(transcript, "older");

        Assert.Equal(["Speaker 2", "Me / Speaker 1"], page.Speakers);
    }

    private SettingsService Load()
    {
        var settings = new SettingsService(new ConfigStore(ConfigPath));
        settings.Load();
        settings.Save();
        return settings;
    }

    private sealed class StoppedEngine : EngineClient
    {
        public override string? CliPath => null;

        public override bool IsRunning => false;
    }

    private sealed class NoDialogs : IDialogs
    {
        public Task<bool> ConfirmAsync(string title, string message, string yes) => Task.FromResult(false);

        public Task AlertAsync(string title, string message) => Task.CompletedTask;

        public string? PickFolder(string? initial) => null;

        public string? PickFile(string filter) => null;
    }
}
