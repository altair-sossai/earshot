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
        var page = new AiViewModel(settings, new Notifier(), new DetailsService());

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

    [Fact]
    public async Task AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly()
    {
        var settings = Settings();
        var notifier = new Notifier();
        var vault = new Earshot.Core.Platform.ApiKeyVault("EarshotAppTests." + Guid.NewGuid().ToString("N")[..12]);
        const string key = "sk-ant-app-test-0123456789Q7rT";
        try
        {
            var page = new AiViewModel(settings, notifier, new DetailsService(), vault);
            var tested = new List<(string Provider, string Model, string Key)>();
            page.TestKey = (provider, model, k, _) =>
            {
                tested.Add((provider, model, k));
                return Task.FromResult<string?>(null);
            };
            page.ListModels = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["claude-opus-5-5", "claude-opus-5-6-preview"]);

            Assert.True(page.UsesLocal);
            Assert.Null(page.PrivacyText);
            Assert.Equal(4, page.Providers.Count);
            Assert.Equal(AiState.Off, page.State);

            page.Provider = "anthropic";
            Assert.True(page.UsesApi);
            Assert.False(page.Ready);
            Assert.False(page.HasKey);
            Assert.True(page.ShowKeyBox);
            Assert.Contains("Anthropic (Claude)", page.PrivacyText, StringComparison.Ordinal);
            Assert.Contains("Anthropic (Claude)", page.ConnectTitle, StringComparison.Ordinal);
            // The best-known models, then "Another model".
            Assert.Equal(["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5", null], page.ApiModels.Select(m => m.Id));
            Assert.Equal("claude-opus-5-5", page.ApiModel);
            Assert.Equal("claude-opus-5-5", page.SelectedApiModel?.Id);
            Assert.Contains("0.10", page.CostText, StringComparison.Ordinal);
            page.Generate = true;
            Assert.Equal(AiState.NeedsSetup, page.State);

            await page.SaveKeyAsync("not a key");
            Assert.True(notifier.IsError);
            Assert.False(page.HasKey);

            await page.SaveKeyAsync(key);
            Assert.True(page.HasKey);
            Assert.True(page.Ready);
            Assert.False(page.ShowKeyBox); // the box closes: only the key's end is shown
            Assert.Contains("…Q7rT", page.KeyText, StringComparison.Ordinal);
            Assert.Equal([("anthropic", "claude-opus-5-5", key)], tested); // checked right away
            Assert.Equal(KeyCheck.Works, page.KeyCheck);
            Assert.Contains("Claude Opus 5.5", page.KeyCheckText, StringComparison.Ordinal);
            Assert.False(notifier.IsError);
            Assert.Equal(AiState.Ready, page.State);
            Assert.Contains("Claude Opus 5.5", page.StateText, StringComparison.Ordinal);

            page.EditKeyCommand.Execute(null);
            Assert.True(page.ShowKeyBox);
            page.CancelEditKeyCommand.Execute(null);
            Assert.False(page.ShowKeyBox);
            Assert.True(page.HasKey);

            page.SelectedApiModel = page.ApiModels[2];
            Assert.Equal("claude-haiku-5-5", page.ApiModel);
            Assert.Contains("0.003", page.CostText, StringComparison.Ordinal);
            Assert.Equal(KeyCheck.None, page.KeyCheck); // the test was for another model

            // "Another model": picked first, then an ID typed in it.
            page.SelectedApiModel = page.ApiModels[^1];
            Assert.True(page.IsCustomModel);
            Assert.Equal("claude-haiku-5-5", page.ApiModel);
            page.CustomModel = "claude-new-model";
            Assert.Equal("claude-new-model", page.ApiModel);
            Assert.True(page.IsCustomModel);
            Assert.NotNull(page.CostText);
            await page.RefreshModelsCommand.ExecuteAsync(null);
            Assert.Equal(["claude-opus-5-6-preview"], page.OtherModels); // the known ones are in the list already

            var config = File.ReadAllText(Path.Combine(_directory, "config.json"));
            Assert.Contains("\"Provider\": \"anthropic\"", config, StringComparison.Ordinal);
            Assert.Contains("claude-new-model", config, StringComparison.Ordinal);
            Assert.DoesNotContain("Q7rT", config, StringComparison.Ordinal);

            await page.RemoveKeyCommand.ExecuteAsync(null);
            Assert.False(page.HasKey);
            Assert.True(page.ShowKeyBox);
            Assert.Null(vault.Read("anthropic"));

            page.Provider = "local";
            Assert.True(page.UsesLocal);
            Assert.Empty(page.ApiModels);
        }
        finally
        {
            vault.Remove("anthropic");
        }
    }

    [Fact]
    public void AMeetingSaysWhichProviderWroteItsDetails()
    {
        var start = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.FromHours(-3));
        var details = MeetingDetails.Clean("Status da SEFIN", [], [], "Resumo.", "openai", "gpt-6.2-astra");
        var item = new MeetingItem(new MeetingEntry("a.md", "teams", "Daily", start, TimeSpan.FromMinutes(10), "pt", null, details), [], 0);
        Assert.Contains("OpenAI (GPT)", item.DetailsSource, StringComparison.Ordinal);
        Assert.Contains("gpt-6.2-astra", item.DetailsSource, StringComparison.Ordinal);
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
