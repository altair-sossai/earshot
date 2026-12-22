using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.ViewModels;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

[Collection("Language")]
public sealed class DetailsTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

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

        var plain = new MeetingItem(new MeetingEntry("a.md", "teams", "Daily", start, TimeSpan.FromMinutes(10), "pt", null), [], 0, new Dictionary<string, string>());
        var described = new MeetingItem(new MeetingEntry("a.md", "teams", "Daily", start, TimeSpan.FromMinutes(10), "pt", null, details), [], 0, new Dictionary<string, string>());
        var untitled = new MeetingItem(new MeetingEntry("a.md", "teams", null, start, null, "pt", null, details), [], 0, new Dictionary<string, string>());

        Assert.Equal("Daily", plain.Title);
        Assert.False(plain.HasAbout || plain.HasTags || plain.HasPeople);
        Assert.Null(plain.DetailsSource);

        Assert.Equal("Status da SEFIN", described.Title);
        Assert.Contains("Microsoft Teams: Daily", described.Detail, StringComparison.Ordinal);
        Assert.Equal(("Resumo.", "Bruna"), (described.About, described.PeopleText));
        Assert.Contains("qwen3.5-4b", described.DetailsSource, StringComparison.Ordinal);
        Assert.Contains("Resumo.", described.ToString(), StringComparison.Ordinal);

        Assert.Equal("Status da SEFIN", untitled.Title);
        Assert.Contains("Microsoft Teams", untitled.Detail, StringComparison.Ordinal);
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
        page.Local.UseGpu = false;
        page.ShowInList = false;
        page.Agents.FromSummary = false;

        var saved = new ConfigStore(Path.Combine(_temp.Path, "config.json")).Load().Details;
        Assert.Equal((true, false, false, false), (saved.Generate, saved.UseGpu, saved.ShowInList, saved.FromSummary));
        Assert.False(page.Ready);
        Assert.False(page.All.CanDescribeAll);
        Assert.Contains(page.Local.Models, m => m.IsInUse && m.CanDownload);
        Assert.Contains(RequiredModel.Details, ModelSetup.Missing(settings.Options)); // the banner offers the download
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
            Assert.False(page.Key.HasKey);
            Assert.True(page.Key.ShowKeyBox);
            Assert.Contains("Anthropic (Claude)", page.PrivacyText, StringComparison.Ordinal);
            Assert.Contains("Anthropic (Claude)", page.ConnectTitle, StringComparison.Ordinal);
            // The best-known models, then "Another model".
            Assert.Equal(["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5", null], page.Model.ApiModels.Select(m => m.Id));
            Assert.Equal([Loc.T("details.tier.best"), Loc.T("details.tier.balanced"), Loc.T("details.tier.cheapest"), Loc.T("ai.model.other.note")], page.Model.ApiModels.Select(m => m.Note));
            Assert.All(page.Model.ApiModels.SkipLast(1), m => Assert.Contains("US$ ", m.Cost, StringComparison.Ordinal));
            Assert.Null(page.Model.ApiModels[^1].Cost);
            Assert.Equal(Loc.T("ai.model.other"), page.Model.ApiModels[^1].Name);
            Assert.Equal("claude-opus-5-5", page.Model.ApiModel);
            Assert.Equal("claude-opus-5-5", page.Model.SelectedApiModel?.Id);
            Assert.Contains("0.10", page.Model.CostText, StringComparison.Ordinal);
            page.Generate = true;
            Assert.Equal(AiState.NeedsSetup, page.State);

            await page.SaveKeyAsync("not a key");
            Assert.True(notifier.IsError);
            Assert.False(page.Key.HasKey);

            await page.SaveKeyAsync(key);
            Assert.True(page.Key.HasKey);
            Assert.True(page.Ready);
            Assert.False(page.Key.ShowKeyBox); // the box closes: only the key's end is shown
            Assert.Contains("…Q7rT", page.Key.KeyText, StringComparison.Ordinal);
            Assert.Equal([("anthropic", "claude-opus-5-5", key)], tested); // checked right away
            Assert.Equal(KeyCheck.Works, page.Key.KeyCheck);
            Assert.Contains("Claude Opus 5.5", page.Key.KeyCheckText, StringComparison.Ordinal);
            Assert.False(notifier.IsError);
            Assert.Equal(AiState.Ready, page.State);
            Assert.Contains("Claude Opus 5.5", page.StateText, StringComparison.Ordinal);

            page.Key.EditKeyCommand.Execute(null);
            Assert.True(page.Key.ShowKeyBox);
            page.Key.CancelEditKeyCommand.Execute(null);
            Assert.False(page.Key.ShowKeyBox);
            Assert.True(page.Key.HasKey);

            page.Model.SelectedApiModel = page.Model.ApiModels[2];
            Assert.Equal("claude-haiku-5-5", page.Model.ApiModel);
            Assert.Contains("0.003", page.Model.CostText, StringComparison.Ordinal);
            Assert.Equal(KeyCheck.None, page.Key.KeyCheck); // the test was for another model

            // "Another model": picked first, then an ID typed in it.
            page.Model.SelectedApiModel = page.Model.ApiModels[^1];
            Assert.True(page.Model.IsCustomModel);
            Assert.Equal("claude-haiku-5-5", page.Model.ApiModel);
            page.Model.CustomModel = "claude-new-model";
            Assert.Equal("claude-new-model", page.Model.ApiModel);
            Assert.True(page.Model.IsCustomModel);
            Assert.NotNull(page.Model.CostText);
            await page.Model.RefreshModelsCommand.ExecuteAsync(null);
            Assert.Equal(["claude-opus-5-6-preview"], page.Model.OtherModels); // the known ones are in the list already

            var config = File.ReadAllText(Path.Combine(_temp.Path, "config.json"));
            Assert.Contains("\"Provider\": \"anthropic\"", config, StringComparison.Ordinal);
            Assert.Contains("claude-new-model", config, StringComparison.Ordinal);
            Assert.DoesNotContain("Q7rT", config, StringComparison.Ordinal);

            await page.Key.RemoveKeyCommand.ExecuteAsync(null);
            Assert.False(page.Key.HasKey);
            Assert.True(page.Key.ShowKeyBox);
            Assert.Null(vault.Read("anthropic"));

            page.Provider = "local";
            Assert.True(page.UsesLocal);
            Assert.Empty(page.Model.ApiModels);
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
        var item = new MeetingItem(new MeetingEntry("a.md", "teams", "Daily", start, TimeSpan.FromMinutes(10), "pt", null, details), [], 0, new Dictionary<string, string>());
        Assert.Contains("OpenAI (GPT)", item.DetailsSource, StringComparison.Ordinal);
        Assert.Contains("gpt-6.2-astra", item.DetailsSource, StringComparison.Ordinal);
    }

    private SettingsService Settings()
    {
        var settings = new SettingsService(new ConfigStore(Path.Combine(_temp.Path, "config.json")));
        settings.Load();
        settings.Edit(o =>
        {
            o.Output.TranscriptsDir = Path.Combine(_temp.Path, "transcripts");
            o.Model.Directory = Path.Combine(_temp.Path, "models");
            o.Transcription.Enabled = false; // no Whisper model needed here
        });
        return settings;
    }
}
