using CommunityToolkit.Mvvm.ComponentModel;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Agents;
using Earshot.Core.Details;
using Earshot.Core.Platform;
using MahApps.Metro.IconPacks;

namespace Earshot.App.ViewModels;

/// <summary>A language model for meeting details: downloaded or not, in use or not.</summary>
public sealed class LanguageModelItem(LanguageModel info, LocalModels owner) : DownloadableModel
{
    public LanguageModel Info { get; } = info;

    public override string Name => Info.Name;

    public override string Description => Loc.Optional("details.model." + Info.Name) ?? Info.Description;

    public override string Size => Info.SizeText;

    protected override Task DownloadThisAsync() => owner.DownloadAsync(this);

    protected override void UseThis() => owner.Use(this);
}

/// <summary>Who can write the details, as a card: this computer or an AI provider.</summary>
public sealed record ProviderChoice(string Value, string Label, string Note, PackIconMaterialKind Icon)
{
    public override string ToString() => Label; // what a screen reader says for the card
}

/// <summary>
/// A model of the AI provider in the list: one of the best-known ones (with what it is and what an hour of meeting costs),
/// or the last line, "Another model", where any ID the provider offers can be typed.
/// </summary>
public sealed record ApiModelChoice(string? Id, string Name, string Note, string? Cost = null)
{
    /// <summary>One of the provider's best-known models: its tier, and what an hour of meeting costs with it.</summary>
    public static ApiModelChoice From(ApiModel model) =>
        new(model.Id, model.Name, Loc.T("details.tier." + model.Tier.ToString().ToLowerInvariant()), Loc.F("details.api.model", model.HourCostText(Loc.Culture)));

    /// <summary>The last line, where any other model ID can be typed.</summary>
    public static ApiModelChoice Other() => new(null, Loc.T("ai.model.other"), Loc.T("ai.model.other.note"));

    public bool IsCustom => Id is null;

    public override string ToString() => Name;
}

/// <summary>Whether the details are written after each meeting, as the line at the top of the page says it.</summary>
public enum AiState
{
    Off,
    NeedsSetup,
    Ready,
}

/// <summary>What the last test of the API key said.</summary>
public enum KeyCheck
{
    None,
    Checking,
    Works,
    Failed,
}

/// <summary>
/// "AI summaries": each meeting's details (subject, tags, people, summary), written after it by the local language model
/// or an AI provider's API (its key and model), and for older meetings too; and the AI agents (their summaries, Claude Code).
/// The page keeps who writes the details and whether that is ready; each card has a part of its own (<see cref="Key"/>,
/// <see cref="Model"/>, <see cref="Local"/>, <see cref="All"/> and <see cref="Agents"/>).
/// </summary>
public sealed partial class AiViewModel : SettingsPage, IPageShown
{
    /// <summary>A request to the provider is under way: a key test or "Load my models".</summary>
    [ObservableProperty]
    private bool _isContactingProvider;

    public AiViewModel(SettingsService settings, Notifier notifier, DetailsService details, ApiKeyVault? vault = null, IDialogs? dialogs = null, EngineClient? engine = null, AgentConnector? connector = null)
        : base(settings, notifier)
    {
        Vault = vault ?? new ApiKeyVault();
        Providers =
        [
            new(ApiCatalog.Local, Loc.T("ai.provider.local"), Loc.T("ai.provider.local.note"), PackIconMaterialKind.Laptop),
            .. ApiCatalog.Providers.Select(p => new ProviderChoice(p.Id, p.Name, Loc.T("ai.provider.api.note"), PackIconMaterialKind.CloudOutline)),
        ];
        Key = new ApiKeySection(this, dialogs);
        Model = new ApiModelPicker(this);
        Local = new LocalModels(this);
        All = new DescribeAllSection(this, details);
        Agents = new AgentsSection(this, engine ?? new EngineClient(), connector ?? AgentConnector.ForThisUser());
        settings.Reloaded += () =>
        {
            foreach (var section in new AiSection[] { Key, Model, Local, All, Agents })
            {
                section.Reload();
            }
        };
        settings.Reloaded += Refresh;
        Refresh();
    }

    /// <summary>The provider's key: saved, tested, replaced or removed.</summary>
    public ApiKeySection Key { get; }

    /// <summary>The provider's model: a known one or any other ID.</summary>
    public ApiModelPicker Model { get; }

    /// <summary>The language models that run on this computer.</summary>
    public LocalModels Local { get; }

    /// <summary>Writing the details of every meeting that has none.</summary>
    public DescribeAllSection All { get; }

    /// <summary>AI agents: their summaries, and Claude and Codex searching the meetings.</summary>
    public AgentsSection Agents { get; }

    /// <summary>Where the API keys are (the Windows Credential Manager).</summary>
    public ApiKeyVault Vault { get; }

    /// <summary>Checks a key (tests replace it so nothing is sent).</summary>
    internal Func<string, string, string, CancellationToken, Task<string?>> TestKey { get; set; } = ApiDetails.TestAsync;

    /// <summary>Lists the models a key can use (tests replace it so nothing is sent).</summary>
    internal Func<string, string, CancellationToken, Task<IReadOnlyList<string>>> ListModels { get; set; } = ApiDetails.ListModelsAsync;

    /// <summary>Who writes the details: this computer or one of the AI providers.</summary>
    public IReadOnlyList<ProviderChoice> Providers { get; }

    public string Provider
    {
        get => ApiCatalog.Find(O.Details.Provider)?.Id ?? ApiCatalog.Local;
        set
        {
            if (value is null || value == Provider)
            {
                return;
            }

            Set(o => o.Details.Provider = value);
            Key.IsEditingKey = false;
            Model.ForgetCustom();
            Refresh();
            if (UsesApi && Generate && !Ready)
            {
                Notifier.Info(NotReadyNotice);
            }
        }
    }

    public ApiProvider? ApiProvider => ApiCatalog.Find(O.Details.Provider);

    public bool UsesApi => ApiProvider is not null;

    public bool UsesLocal => !UsesApi;

    /// <summary>"Connect Anthropic (Claude)", above the key and the model.</summary>
    public string? ConnectTitle => ApiProvider is { } provider ? Loc.F("ai.connect", provider.Name) : null;

    /// <summary>What is sent to the provider, and that it may cost money.</summary>
    public string? PrivacyText => ApiProvider is { } provider ? Loc.F("details.api.privacy", provider.Name) : null;

    public bool ShowInList
    {
        get => O.Details.ShowInList;
        set => Set(o => o.Details.ShowInList = value);
    }

    public bool Generate
    {
        get => O.Details.Generate;
        set
        {
            Set(o => o.Details.Generate = value);
            if (value && !Ready)
            {
                Notifier.Info(NotReadyNotice);
            }

            OnStateChanged();
        }
    }

    public bool Ready => DetailsService.Ready(O, Vault);

    /// <summary>Off, ready, or what is still missing: the line at the top of the page.</summary>
    public AiState State => !Generate ? AiState.Off : Ready ? AiState.Ready : AiState.NeedsSetup;

    /// <summary>"On: Claude Sonnet 5.5 (Anthropic) writes the details after each meeting." and the like.</summary>
    public string StateText => State switch
    {
        AiState.Off => Loc.T("ai.state.off"),
        AiState.Ready when ApiProvider is { } provider => Loc.F("ai.state.api", provider.Find(Model.ApiModel)?.Name ?? Model.ApiModel, provider.Name),
        AiState.Ready => Loc.F("ai.state.local", O.Details.Model),
        _ => NotReadyText,
    };

    /// <summary>What is still missing: the provider's key, or the local language model.</summary>
    internal string NotReadyText => ApiProvider is { } provider ? Loc.F("details.notready.key", provider.Name) : Loc.T("details.notready");

    /// <summary>What to do so that the details get written: save the provider's key, or download a language model.</summary>
    private string NotReadyNotice => UsesApi ? Loc.F("details.generate.key", ApiProvider!.Name) : Loc.T("details.generate.download");

    /// <summary>Hands a typed key to <see cref="Key"/>, which saves it in the Windows Credential Manager and tests it.</summary>
    public Task SaveKeyAsync(string key) => Key.SaveKeyAsync(key);

    void IPageShown.OnShown()
    {
        Refresh();
        Agents.Refresh();
    }

    public void Refresh()
    {
        Local.Refresh();
        Key.KeyHint = ApiProvider is { } current ? Vault.TryHint(current.Id) : null;
        Model.Fill(ApiProvider);
        if (ApiProvider is null)
        {
            Key.ForgetCheck();
        }

        OnPropertyChanged(nameof(Provider));
        OnPropertyChanged(nameof(UsesApi));
        OnPropertyChanged(nameof(UsesLocal));
        OnPropertyChanged(nameof(ConnectTitle));
        OnPropertyChanged(nameof(PrivacyText));
        Key.ProviderChanged();
        Model.Changed();
    }

    /// <summary>The key, the model or the setting changed: whether the details can be written may have too.</summary>
    internal void OnStateChanged()
    {
        OnPropertyChanged(nameof(Ready));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateText));
        All.StateChanged();
    }
}
