using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Platform;
using MahApps.Metro.IconPacks;

namespace Earshot.App.ViewModels;

/// <summary>A language model for meeting details: downloaded or not, in use or not.</summary>
public sealed partial class LanguageModelItem(LanguageModel info, AiViewModel owner) : ObservableObject
{
    [ObservableProperty]
    private bool _isDownloaded;

    [ObservableProperty]
    private bool _isInUse;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private double _progress;

    public LanguageModel Info { get; } = info;

    public string Name => Info.Name;

    public string Description => Loc.Optional("details.model." + Info.Name) ?? Info.Description;

    public string Size => Info.SizeText;

    public bool CanDownload => !IsDownloaded && !IsDownloading;

    public bool CanUse => IsDownloaded && !IsInUse;

    partial void OnIsDownloadedChanged(bool value) => Changed();

    partial void OnIsInUseChanged(bool value) => Changed();

    partial void OnIsDownloadingChanged(bool value) => Changed();

    [RelayCommand]
    private Task Download() => owner.DownloadAsync(this);

    [RelayCommand]
    private void Use() => owner.Use(this);

    private void Changed()
    {
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(CanUse));
    }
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
/// </summary>
public sealed partial class AiViewModel : SettingsPage
{
    private readonly IDialogs? _dialogs;

    /// <summary>"Another model" was picked, even before an ID is typed in it.</summary>
    private bool _customPicked;

    /// <summary>The ID last typed in "Another model".</summary>
    private string _customModel = "";

    [ObservableProperty]
    private string? _keyHint;

    [ObservableProperty]
    private bool _isCheckingKey;

    /// <summary>The key box is open over a saved key ("Replace").</summary>
    [ObservableProperty]
    private bool _isEditingKey;

    [ObservableProperty]
    private KeyCheck _keyCheck;

    [ObservableProperty]
    private string? _keyCheckText;

    public AiViewModel(SettingsService settings, Notifier notifier, DetailsService details, ApiKeyVault? vault = null, IDialogs? dialogs = null)
        : base(settings, notifier)
    {
        _dialogs = dialogs;
        Vault = vault ?? new ApiKeyVault();
        Service = details;
        Models = new ObservableCollection<LanguageModelItem>(DetailsCatalog.Models.Select(m => new LanguageModelItem(m, this)));
        Providers =
        [
            new(ApiCatalog.Local, Loc.T("ai.provider.local"), Loc.T("ai.provider.local.note"), PackIconMaterialKind.Laptop),
            .. ApiCatalog.Providers.Select(p => new ProviderChoice(p.Id, p.Name, Loc.T("ai.provider.api.note"), PackIconMaterialKind.CloudOutline)),
        ];
        details.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DetailsService.IsRunning) or nameof(DetailsService.ProgressText))
            {
                OnPropertyChanged(nameof(CanDescribeAll));
                OnPropertyChanged(nameof(StatusText));
            }
        };
        settings.Reloaded += Refresh;
        Refresh();
    }

    public DetailsService Service { get; }

    /// <summary>Where the API keys are (the Windows Credential Manager).</summary>
    public ApiKeyVault Vault { get; }

    /// <summary>Checks a key (tests replace it so nothing is sent).</summary>
    internal Func<string, string, string, CancellationToken, Task<string?>> TestKey { get; set; } = ApiDetails.TestAsync;

    /// <summary>Lists the models a key can use (tests replace it so nothing is sent).</summary>
    internal Func<string, string, CancellationToken, Task<IReadOnlyList<string>>> ListModels { get; set; } = ApiDetails.ListModelsAsync;

    public ObservableCollection<LanguageModelItem> Models { get; }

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
            IsEditingKey = false;
            _customPicked = false;
            Refresh();
            if (UsesApi && Generate && !Ready)
            {
                Notifier.Info(Loc.F("details.generate.key", ApiProvider!.Name));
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

    public bool HasKey => KeyHint is not null;

    /// <summary>The box where a key is pasted: there is no key yet, or a new one replaces it.</summary>
    public bool ShowKeyBox => !HasKey || IsEditingKey;

    public bool ShowSavedKey => !ShowKeyBox;

    /// <summary>"Saved in Windows (…x9F2)" or where to get a key.</summary>
    public string KeyText => KeyHint is { } hint
        ? Loc.F("details.key.saved", hint)
        : ApiProvider is { } provider ? Loc.F("ai.key.none", provider.Name) : "";

    /// <summary>The provider's best-known models, then "Another model".</summary>
    public ObservableCollection<ApiModelChoice> ApiModels { get; } = [];

    /// <summary>The other models the provider offers to the key ("Load my models"), for "Another model".</summary>
    public ObservableCollection<string> OtherModels { get; } = [];

    /// <summary>The model ID used with the provider (one of the list, or any other the provider offers).</summary>
    public string ApiModel
    {
        get => ApiProvider is { } provider ? O.Details.ApiModel(provider.Id) : "";
        set
        {
            if (ApiProvider is not { } provider || string.IsNullOrWhiteSpace(value) || value.Trim() == ApiModel)
            {
                return;
            }

            Set(o => o.Details.SetApiModel(provider.Id, value.Trim()));
            ModelChanged();
        }
    }

    /// <summary>The line selected in the list of models: a known model, or "Another model".</summary>
    public ApiModelChoice? SelectedApiModel
    {
        get => ApiProvider is not { } provider
            ? null
            : !_customPicked && ApiModels.FirstOrDefault(m => m.Id is { } id && id.Equals(ApiModel, StringComparison.OrdinalIgnoreCase)) is { } known
                ? known
                : ApiModels.LastOrDefault();
        set
        {
            if (value is null || ApiProvider is null)
            {
                return;
            }

            _customPicked = value.IsCustom;
            if (value.Id is { } id)
            {
                ApiModel = id;
            }
            else if (_customModel.Length > 0)
            {
                ApiModel = _customModel;
            }

            ModelChanged();
        }
    }

    /// <summary>Whether "Another model" is the one in use (its box is shown).</summary>
    public bool IsCustomModel => SelectedApiModel?.IsCustom == true;

    /// <summary>The ID typed in "Another model"; used as soon as it is typed.</summary>
    public string CustomModel
    {
        get => ApiProvider is { } provider && provider.Find(ApiModel) is null ? ApiModel : _customModel;
        set
        {
            _customModel = value?.Trim() ?? "";
            if (_customModel.Length > 0)
            {
                _customPicked = true;
                ApiModel = _customModel;
            }

            OnPropertyChanged();
        }
    }

    /// <summary>"About US$ 0.10 per hour of meeting", or that the price is on the provider's page.</summary>
    public string? CostText => ApiProvider is not { } provider
        ? null
        : !IsCustomModel && provider.Find(ApiModel) is { } model
            ? Loc.F("details.api.cost", model.HourCostText(Loc.Culture))
            : Loc.T("details.api.cost.unknown");

    public bool ShowInList
    {
        get => O.Details.ShowInList;
        set => Set(o => o.Details.ShowInList = value);
    }

    public bool FromSummary
    {
        get => O.Details.FromSummary;
        set => Set(o => o.Details.FromSummary = value);
    }

    public bool Generate
    {
        get => O.Details.Generate;
        set
        {
            Set(o => o.Details.Generate = value);
            if (value && !Ready)
            {
                Notifier.Info(UsesApi ? Loc.F("details.generate.key", ApiProvider!.Name) : Loc.T("details.generate.download"));
            }

            OnStateChanged();
        }
    }

    public bool UseGpu
    {
        get => O.Details.UseGpu;
        set => Set(o => o.Details.UseGpu = value);
    }

    public bool Ready => DetailsService.Ready(O, Vault);

    public bool CanDescribeAll => Ready && !Service.IsRunning;

    /// <summary>Off, ready, or what is still missing: the line at the top of the page.</summary>
    public AiState State => !Generate ? AiState.Off : Ready ? AiState.Ready : AiState.NeedsSetup;

    /// <summary>"On: Claude Sonnet 5.5 (Anthropic) writes the details after each meeting." and the like.</summary>
    public string StateText => State switch
    {
        AiState.Off => Loc.T("ai.state.off"),
        AiState.Ready when ApiProvider is { } provider => Loc.F("ai.state.api", provider.Find(ApiModel)?.Name ?? ApiModel, provider.Name),
        AiState.Ready => Loc.F("ai.state.local", O.Details.Model),
        _ when ApiProvider is { } provider => Loc.F("details.notready.key", provider.Name),
        _ => Loc.T("details.notready"),
    };

    /// <summary>"3 of 18 meetings…" while writing; otherwise what the button does, or what is missing.</summary>
    public string StatusText => Service.ProgressText ?? (Ready
        ? Loc.T("details.all.info")
        : UsesApi ? Loc.F("details.notready.key", ApiProvider!.Name) : Loc.T("details.notready"));

    public void Refresh()
    {
        foreach (var model in Models)
        {
            model.IsDownloaded = File.Exists(DetailsCatalog.ModelPath(O.Model, model.Info));
            model.IsInUse = model.Name == O.Details.Model;
        }

        KeyHint = ReadHint();
        ApiModels.Clear();
        OtherModels.Clear();
        if (ApiProvider is { } provider)
        {
            foreach (var model in provider.Models)
            {
                ApiModels.Add(new ApiModelChoice(model.Id, model.Name, Loc.T("details.tier." + model.Tier.ToString().ToLowerInvariant()), Loc.F("details.api.model", model.HourCostText(Loc.Culture))));
            }

            ApiModels.Add(new ApiModelChoice(null, Loc.T("ai.model.other"), Loc.T("ai.model.other.note")));
        }
        else
        {
            KeyCheck = KeyCheck.None;
            KeyCheckText = null;
        }

        OnPropertyChanged(nameof(Provider));
        OnPropertyChanged(nameof(UsesApi));
        OnPropertyChanged(nameof(UsesLocal));
        OnPropertyChanged(nameof(ConnectTitle));
        OnPropertyChanged(nameof(PrivacyText));
        OnPropertyChanged(nameof(KeyText));
        OnPropertyChanged(nameof(ApiModel));
        ModelChanged();
    }

    partial void OnKeyHintChanged(string? value)
    {
        OnPropertyChanged(nameof(HasKey));
        OnPropertyChanged(nameof(KeyText));
        OnPropertyChanged(nameof(ShowKeyBox));
        OnPropertyChanged(nameof(ShowSavedKey));
        OnStateChanged();
    }

    partial void OnIsEditingKeyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowKeyBox));
        OnPropertyChanged(nameof(ShowSavedKey));
    }

    /// <summary>
    /// Saves the provider's key in the Windows Credential Manager and checks it with a tiny request (no meeting is sent).
    /// The key is never written anywhere else, and the box it was typed in is emptied by the page.
    /// </summary>
    public async Task SaveKeyAsync(string key)
    {
        if (ApiProvider is not { } provider)
        {
            return;
        }

        if (ApiKeyVault.Problem(key.Trim()) is { } problem)
        {
            Notifier.Error(Loc.F("details.key.invalid", problem));
            return;
        }

        try
        {
            Vault.Save(provider.Id, key);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Notifier.Error(Loc.F("details.key.error", ex.Message));
            return;
        }

        Earshot.Core.Diagnostics.Log.Info($"Saved the {provider.Name} API key in the Windows Credential Manager.");
        IsEditingKey = false;
        KeyHint = ReadHint();
        Notifier.Info(Loc.F("ai.key.saved", provider.Name));
        await CheckKey();
    }

    /// <summary>Opens the box to paste a new key over the saved one.</summary>
    [RelayCommand]
    private void EditKey() => IsEditingKey = true;

    /// <summary>Closes the box and keeps the saved key.</summary>
    [RelayCommand]
    private void CancelEditKey() => IsEditingKey = false;

    /// <summary>Checks the saved key and the chosen model with a tiny request; the answer shows under the key.</summary>
    [RelayCommand]
    private async Task CheckKey()
    {
        if (ApiProvider is not { } provider || IsCheckingKey)
        {
            return;
        }

        var key = ReadKey(provider);
        if (key is null)
        {
            return;
        }

        IsCheckingKey = true;
        KeyCheck = KeyCheck.Checking;
        KeyCheckText = Loc.T("ai.key.checking");
        try
        {
            var model = ApiModel;
            var problem = await TestKey(provider.Id, model, key, CancellationToken.None);
            (KeyCheck, KeyCheckText) = problem is null
                ? (KeyCheck.Works, Loc.F("ai.key.works", provider.Find(model)?.Name ?? model))
                : (KeyCheck.Failed, Loc.F("details.key.failed", problem));
        }
        finally
        {
            IsCheckingKey = false;
        }
    }

    /// <summary>Deletes the provider's key from the Windows Credential Manager, once the person confirms.</summary>
    [RelayCommand]
    private async Task RemoveKey()
    {
        if (ApiProvider is not { } provider)
        {
            return;
        }

        if (_dialogs is not null &&
            !await _dialogs.ConfirmAsync(Loc.T("ai.key.remove.title"), Loc.F("ai.key.remove.message", provider.Name), Loc.T("common.remove")))
        {
            return;
        }

        try
        {
            Vault.Remove(provider.Id);
            Earshot.Core.Diagnostics.Log.Info($"Removed the {provider.Name} API key from the Windows Credential Manager.");
            Notifier.Info(Loc.F("details.key.removed", provider.Name));
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Notifier.Error(Loc.F("details.key.error", ex.Message));
        }

        IsEditingKey = false;
        KeyCheck = KeyCheck.None;
        KeyCheckText = null;
        Refresh();
    }

    /// <summary>Lists every text model the provider offers to this key, for "Another model".</summary>
    [RelayCommand]
    private async Task RefreshModels()
    {
        if (ApiProvider is not { } provider || ReadKey(provider) is not { } key || IsCheckingKey)
        {
            return;
        }

        IsCheckingKey = true;
        try
        {
            var listed = await ListModels(provider.Id, key, CancellationToken.None);
            OtherModels.Clear();
            foreach (var id in listed.Where(id => provider.Find(id) is null))
            {
                OtherModels.Add(id);
            }

            Notifier.Info(Loc.F("details.api.models.listed", listed.Count, OtherModels.Count));
        }
        catch (InvalidOperationException ex)
        {
            Notifier.Error(Loc.F("details.key.failed", ex.Message));
        }
        finally
        {
            IsCheckingKey = false;
        }
    }

    /// <summary>Opens the provider's page where keys are created.</summary>
    [RelayCommand]
    private void OpenKeysPage()
    {
        if (ApiProvider is { } provider)
        {
            Shell.Open(provider.KeysPage);
        }
    }

    private void ModelChanged()
    {
        if (KeyCheck is KeyCheck.Works or KeyCheck.Failed)
        {
            // The last test was for another model.
            KeyCheck = KeyCheck.None;
            KeyCheckText = null;
        }

        OnPropertyChanged(nameof(ApiModel));
        OnPropertyChanged(nameof(SelectedApiModel));
        OnPropertyChanged(nameof(IsCustomModel));
        OnPropertyChanged(nameof(CustomModel));
        OnPropertyChanged(nameof(CostText));
        OnStateChanged();
    }

    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(Ready));
        OnPropertyChanged(nameof(CanDescribeAll));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(StatusText));
    }

    private string? ReadHint()
    {
        try
        {
            return ApiProvider is { } provider ? Vault.Hint(provider.Id) : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private string? ReadKey(ApiProvider provider)
    {
        try
        {
            return Vault.Read(provider.Id);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Notifier.Error(Loc.F("details.key.error", ex.Message));
            return null;
        }
    }

    /// <summary>Downloads a language model, and llama.cpp when it is missing.</summary>
    public async Task DownloadAsync(LanguageModelItem model)
    {
        model.IsDownloading = true;
        model.Progress = 0;
        try
        {
            if (!DetailsCatalog.RuntimeInstalled(O.Model))
            {
                await DetailsSetup.InstallRuntimeAsync(O.Model, null, CancellationToken.None);
            }

            await DetailsSetup.DownloadModelAsync(O.Model, model.Info, new Progress<double>(v => model.Progress = v), CancellationToken.None);
            Notifier.Info(Loc.F("models.downloaded", model.Name));
            if (!Models.Any(m => m.IsInUse && File.Exists(DetailsCatalog.ModelPath(O.Model, m.Info))))
            {
                Use(model);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Notifier.Error(Loc.F("models.download.failed", model.Name, ex.Message));
        }
        finally
        {
            model.IsDownloading = false;
            Refresh();
        }
    }

    public void Use(LanguageModelItem model)
    {
        Set(o => o.Details.Model = model.Name, nameof(Models));
        Refresh();
        Notifier.Info(Loc.F("details.using", model.Name));
    }

    /// <summary>Writes the details of every meeting that has none (agents' summaries count as having them).</summary>
    [RelayCommand]
    private async Task DescribeAll()
    {
        if (!CanDescribeAll)
        {
            return;
        }

        var dir = Environment.ExpandEnvironmentVariables(O.Output.TranscriptsDir);
        var missing = await Task.Run(() => TranscriptLibrary.List(dir, new MeetingFilter(Limit: 100_000, AgentDetails: O.Details.FromSummary))
            .Where(m => m.Details is null)
            .Select(m => m.Path)
            .Reverse()
            .ToList());
        if (missing.Count == 0)
        {
            Notifier.Info(Loc.T("details.all.none"));
            return;
        }

        var (written, failed, error) = await Service.RunAsync(O, missing);
        if (error is not null)
        {
            Notifier.Error(Loc.F("details.error", error));
        }
        else
        {
            Notifier.Info(Loc.F("details.all.done", written, failed));
        }
    }

    [RelayCommand]
    private void Cancel() => Service.Cancel();

    /// <summary>The command that lets Claude Code search the meetings (Earshot's MCP server).</summary>
    public string McpCommand => $"claude mcp add earshot --scope user -- \"{Executables.FindCli() ?? Executables.CliFileName}\" mcp";

    [RelayCommand]
    private void CopyMcp()
    {
        System.Windows.Clipboard.SetText(McpCommand);
        Notifier.Info(Loc.T("ai.mcp.copied"));
    }
}
