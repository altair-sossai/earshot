using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Agents;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>A card of the AI page, with bindings of its own ("Key.KeyText", "Model.ApiModel"...).</summary>
public abstract class AiSection(AiViewModel page) : ObservableObject
{
    protected AiViewModel Page { get; } = page;

    protected EarshotOptions O => Page.O;

    protected Notifier Notifier => Page.Notifier;

    /// <summary>The settings were read again from disk: every binding of the card reads again.</summary>
    internal void Reload() => OnPropertyChanged(string.Empty);

    /// <summary>Saves a change; an invalid value is undone and explained.</summary>
    protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
    {
        Page.Save(edit);
        OnPropertyChanged(property);
    }
}

/// <summary>
/// The AI provider's key. It is typed only in the page's password box, kept only in the Windows Credential Manager and shown
/// only by its last characters ("…x9F2"); a tiny request tests it (no meeting is sent).
/// </summary>
public sealed partial class ApiKeySection(AiViewModel page, IDialogs? dialogs) : AiSection(page)
{
    [ObservableProperty]
    private string? _keyHint;

    /// <summary>The key box is open over a saved key ("Replace").</summary>
    [ObservableProperty]
    private bool _isEditingKey;

    [ObservableProperty]
    private KeyCheck _keyCheck;

    [ObservableProperty]
    private string? _keyCheckText;

    public bool HasKey => KeyHint is not null;

    /// <summary>The box where a key is pasted: there is no key yet, or a new one replaces it.</summary>
    public bool ShowKeyBox => !HasKey || IsEditingKey;

    public bool ShowSavedKey => !ShowKeyBox;

    /// <summary>"Saved in Windows (…x9F2)" or where to get a key.</summary>
    public string KeyText => KeyHint is { } hint
        ? Loc.F("details.key.saved", hint)
        : Page.ApiProvider is { } provider ? Loc.F("ai.key.none", provider.Name) : "";

    /// <summary>Another provider was chosen: its key is another one.</summary>
    internal void ProviderChanged() => OnPropertyChanged(nameof(KeyText));

    /// <summary>Forgets what the last test said (it was for another provider or another model).</summary>
    internal void ForgetCheck()
    {
        KeyCheck = KeyCheck.None;
        KeyCheckText = null;
    }

    partial void OnKeyHintChanged(string? value)
    {
        OnPropertyChanged(nameof(HasKey));
        OnPropertyChanged(nameof(KeyText));
        OnPropertyChanged(nameof(ShowKeyBox));
        OnPropertyChanged(nameof(ShowSavedKey));
        Page.OnStateChanged();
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
        if (Page.ApiProvider is not { } provider)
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
            Page.Vault.Save(provider.Id, key);
        }
        catch (Win32Exception ex)
        {
            Notifier.Error(Loc.F("details.key.error", ex.Message));
            return;
        }

        Log.Info($"Saved the {provider.Name} API key in the Windows Credential Manager.");
        IsEditingKey = false;
        KeyHint = Page.Vault.TryHint(provider.Id);
        Notifier.Info(Loc.F("ai.key.saved", provider.Name));
        await CheckKey();
    }

    /// <summary>The saved key, or null (and why) when the Credential Manager cannot be read.</summary>
    internal string? ReadKey(ApiProvider provider)
    {
        try
        {
            return Page.Vault.Read(provider.Id);
        }
        catch (Win32Exception ex)
        {
            Notifier.Error(Loc.F("details.key.error", ex.Message));
            return null;
        }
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
        if (Page.ApiProvider is not { } provider || Page.IsContactingProvider)
        {
            return;
        }

        var key = ReadKey(provider);
        if (key is null)
        {
            return;
        }

        Page.IsContactingProvider = true;
        KeyCheck = KeyCheck.Checking;
        KeyCheckText = Loc.T("ai.key.checking");
        try
        {
            var model = Page.Model.ApiModel;
            var problem = await Page.TestKey(provider.Id, model, key, CancellationToken.None);
            (KeyCheck, KeyCheckText) = problem is null
                ? (KeyCheck.Works, Loc.F("ai.key.works", provider.Find(model)?.Name ?? model))
                : (KeyCheck.Failed, Loc.F("details.key.failed", problem));
        }
        finally
        {
            Page.IsContactingProvider = false;
        }
    }

    /// <summary>Deletes the provider's key from the Windows Credential Manager, once the person confirms.</summary>
    [RelayCommand]
    private async Task RemoveKey()
    {
        if (Page.ApiProvider is not { } provider)
        {
            return;
        }

        if (dialogs is not null &&
            !await dialogs.ConfirmAsync(Loc.T("ai.key.remove.title"), Loc.F("ai.key.remove.message", provider.Name), Loc.T("common.remove")))
        {
            return;
        }

        try
        {
            Page.Vault.Remove(provider.Id);
            Log.Info($"Removed the {provider.Name} API key from the Windows Credential Manager.");
            Notifier.Info(Loc.F("details.key.removed", provider.Name));
        }
        catch (Win32Exception ex)
        {
            Notifier.Error(Loc.F("details.key.error", ex.Message));
        }

        IsEditingKey = false;
        ForgetCheck();
        Page.Refresh();
    }

    /// <summary>Opens the provider's page where keys are created.</summary>
    [RelayCommand]
    private void OpenKeysPage()
    {
        if (Page.ApiProvider is { } provider)
        {
            Shell.Open(provider.KeysPage);
        }
    }
}

/// <summary>The AI provider's model: one of its best-known ones, or "Another model" with any ID it offers.</summary>
public sealed partial class ApiModelPicker(AiViewModel page) : AiSection(page)
{
    /// <summary>"Another model" was picked, even before an ID is typed in it.</summary>
    private bool _customPicked;

    /// <summary>The ID last typed in "Another model".</summary>
    private string _customModel = "";

    /// <summary>The provider's best-known models, then "Another model".</summary>
    public ObservableCollection<ApiModelChoice> ApiModels { get; } = [];

    /// <summary>The other models the provider offers to the key ("Load my models"), for "Another model".</summary>
    public ObservableCollection<string> OtherModels { get; } = [];

    /// <summary>The model ID used with the provider (one of the list, or any other the provider offers).</summary>
    public string ApiModel
    {
        get => Page.ApiProvider is { } provider ? O.Details.ApiModel(provider.Id) : "";
        set
        {
            if (Page.ApiProvider is not { } provider || string.IsNullOrWhiteSpace(value) || value.Trim() == ApiModel)
            {
                return;
            }

            Set(o => o.Details.SetApiModel(provider.Id, value.Trim()));
            Changed();
        }
    }

    /// <summary>The line selected in the list of models: a known model, or "Another model".</summary>
    public ApiModelChoice? SelectedApiModel
    {
        get => Page.ApiProvider is null
            ? null
            : !_customPicked && ApiModels.FirstOrDefault(m => m.Id is { } id && id.Equals(ApiModel, StringComparison.OrdinalIgnoreCase)) is { } known
                ? known
                : ApiModels.LastOrDefault();
        set
        {
            if (value is null || Page.ApiProvider is null)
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

            Changed();
        }
    }

    /// <summary>Whether "Another model" is the one in use (its box is shown).</summary>
    public bool IsCustomModel => SelectedApiModel?.IsCustom == true;

    /// <summary>The ID typed in "Another model"; used as soon as it is typed.</summary>
    public string CustomModel
    {
        get => Page.ApiProvider is { } provider && provider.Find(ApiModel) is null ? ApiModel : _customModel;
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
    public string? CostText => Page.ApiProvider is not { } provider
        ? null
        : !IsCustomModel && provider.Find(ApiModel) is { } model
            ? Loc.F("details.api.cost", model.HourCostText(Loc.Culture))
            : Loc.T("details.api.cost.unknown");

    /// <summary>Another provider was chosen: "Another model" is no longer picked.</summary>
    internal void ForgetCustom() => _customPicked = false;

    /// <summary>Lists <paramref name="provider"/>'s best-known models, then "Another model" (nothing without a provider).</summary>
    internal void Fill(ApiProvider? provider)
    {
        ApiModels.Clear();
        OtherModels.Clear();
        if (provider is null)
        {
            return;
        }

        foreach (var model in provider.Models)
        {
            ApiModels.Add(ApiModelChoice.From(model));
        }

        ApiModels.Add(ApiModelChoice.Other());
    }

    /// <summary>The model changed: the last key test was for another one, and the cost and the page's state follow.</summary>
    internal void Changed()
    {
        if (Page.Key.KeyCheck is KeyCheck.Works or KeyCheck.Failed)
        {
            // The last test was for another model.
            Page.Key.ForgetCheck();
        }

        OnPropertyChanged(nameof(ApiModel));
        OnPropertyChanged(nameof(SelectedApiModel));
        OnPropertyChanged(nameof(IsCustomModel));
        OnPropertyChanged(nameof(CustomModel));
        OnPropertyChanged(nameof(CostText));
        Page.OnStateChanged();
    }

    /// <summary>Lists every text model the provider offers to this key, for "Another model".</summary>
    [RelayCommand]
    private async Task RefreshModels()
    {
        if (Page.ApiProvider is not { } provider || Page.Key.ReadKey(provider) is not { } key || Page.IsContactingProvider)
        {
            return;
        }

        Page.IsContactingProvider = true;
        try
        {
            var listed = await Page.ListModels(provider.Id, key, CancellationToken.None);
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
            Page.IsContactingProvider = false;
        }
    }
}

/// <summary>The language models that write the details on this computer, and whether they use the graphics card.</summary>
public sealed class LocalModels : AiSection
{
    public LocalModels(AiViewModel page)
        : base(page) =>
        Models = new ObservableCollection<LanguageModelItem>(DetailsCatalog.Models.Select(m => new LanguageModelItem(m, this)));

    public ObservableCollection<LanguageModelItem> Models { get; }

    public bool UseGpu
    {
        get => O.Details.UseGpu;
        set => Set(o => o.Details.UseGpu = value);
    }

    /// <summary>Which models are downloaded, and which one is used.</summary>
    internal void Refresh()
    {
        foreach (var model in Models)
        {
            model.IsDownloaded = File.Exists(DetailsCatalog.ModelPath(O.Model, model.Info));
            model.IsInUse = model.Name == O.Details.Model;
        }
    }

    /// <summary>Downloads a language model, and llama.cpp when it is missing.</summary>
    public Task DownloadAsync(LanguageModelItem model) =>
        DownloadableModel.RunDownloadAsync(
            model,
            async progress =>
            {
                if (!DetailsCatalog.RuntimeInstalled(O.Model))
                {
                    await DetailsSetup.InstallRuntimeAsync(O.Model, null, CancellationToken.None);
                }

                await DetailsSetup.DownloadModelAsync(O.Model, model.Info, progress, CancellationToken.None);
            },
            Notifier,
            Page.Refresh,
            downloaded: () =>
            {
                // The first model downloaded is the one used, unless one in use is already there.
                if (!Models.Any(m => m.IsInUse && File.Exists(DetailsCatalog.ModelPath(O.Model, m.Info))))
                {
                    Use(model);
                }
            });

    public void Use(LanguageModelItem model)
    {
        Set(o => o.Details.Model = model.Name, nameof(Models));
        Page.Refresh();
        Notifier.Info(Loc.F("details.using", model.Name));
    }
}

/// <summary>Writing the details of every meeting that has none, with its progress.</summary>
public sealed partial class DescribeAllSection : AiSection
{
    public DescribeAllSection(AiViewModel page, DetailsService service)
        : base(page)
    {
        Service = service;
        service.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DetailsService.IsRunning) or nameof(DetailsService.ProgressText))
            {
                StateChanged();
            }
        };
    }

    public DetailsService Service { get; }

    public bool CanDescribeAll => Page.Ready && !Service.IsRunning;

    /// <summary>"3 of 18 meetings…" while writing; otherwise what the button does, or what is missing.</summary>
    public string StatusText => Service.ProgressText ?? (Page.Ready ? Loc.T("details.all.info") : Page.NotReadyText);

    /// <summary>Whether the details can be written changed, or the run moved on.</summary>
    internal void StateChanged()
    {
        OnPropertyChanged(nameof(CanDescribeAll));
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>Writes the details of every meeting that has none (agents' summaries count as having them).</summary>
    [RelayCommand]
    private async Task DescribeAll()
    {
        if (!CanDescribeAll)
        {
            return;
        }

        var dir = O.Output.ExpandedTranscriptsDir;
        var missing = await Task.Run(() => TranscriptLibrary.WithoutDetails(dir, agentDetails: O.Details.FromSummary));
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
}

/// <summary>AI agents: whether their summaries count as details, and Claude, Codex and other tools searching the meetings.</summary>
public sealed partial class AgentsSection(AiViewModel page, EngineClient engine, AgentConnector connector) : AiSection(page)
{
    public AgentLink Claude { get; } = new(AgentConnector.Claude, "Claude", engine, page.Notifier, connector);

    public AgentLink Codex { get; } = new(AgentConnector.Codex, "Codex", engine, page.Notifier, connector);

    public bool FromSummary
    {
        get => O.Details.FromSummary;
        set => Set(o => o.Details.FromSummary = value);
    }

    /// <summary>Earshot's MCP server as other tools (Cursor, VS Code...) take it in their settings.</summary>
    public string McpEntry =>
        $"\"earshot\": {{ \"command\": {System.Text.Json.JsonSerializer.Serialize(engine.CliPath ?? Executables.CliFileName)}, \"args\": [\"mcp\"] }}";

    /// <summary>Looks again at whether the agents are connected.</summary>
    internal void Refresh()
    {
        Claude.Refresh();
        Codex.Refresh();
    }

    [RelayCommand]
    private void CopyMcp()
    {
        System.Windows.Clipboard.SetText(McpEntry);
        Notifier.Info(Loc.T("ai.mcp.copied"));
    }
}
