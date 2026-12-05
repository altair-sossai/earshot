using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Platform;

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

/// <summary>A model of an AI provider in the list: its ID, and what it is and costs.</summary>
public sealed record ApiModelChoice(string Id, string Label)
{
    public override string ToString() => Id;
}

/// <summary>
/// "AI summaries": each meeting's details (subject, tags, people, summary), written after it by the local language model
/// or an AI provider's API (its key and model), and for older meetings too; and the AI agents (their summaries, Claude Code).
/// </summary>
public sealed partial class AiViewModel : SettingsPage
{
    [ObservableProperty]
    private string? _keyHint;

    [ObservableProperty]
    private bool _isCheckingKey;

    public AiViewModel(Services.SettingsService settings, Notifier notifier, DetailsService details, ApiKeyVault? vault = null)
        : base(settings, notifier)
    {
        Vault = vault ?? new ApiKeyVault();
        Service = details;
        Models = new ObservableCollection<LanguageModelItem>(DetailsCatalog.Models.Select(m => new LanguageModelItem(m, this)));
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
    public IReadOnlyList<Choice<string>> Providers { get; } =
    [
        new(ApiCatalog.Local, Loc.T("details.provider.local")),
        .. ApiCatalog.Providers.Select(p => new Choice<string>(p.Id, p.Name)),
    ];

    public string Provider
    {
        get => ApiCatalog.Find(O.Details.Provider)?.Id ?? ApiCatalog.Local;
        set
        {
            if (value == Provider)
            {
                return;
            }

            Set(o => o.Details.Provider = value);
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

    /// <summary>What is sent to the provider, and that it may cost money.</summary>
    public string? PrivacyText => ApiProvider is { } provider ? Loc.F("details.api.privacy", provider.Name) : null;

    public bool HasKey => KeyHint is not null;

    /// <summary>"Saved in Windows (…x9F2)" or "No key saved".</summary>
    public string KeyText => KeyHint is { } hint ? Loc.F("details.key.saved", hint) : Loc.T("details.key.none");

    /// <summary>The provider's models: the best-known ones, then the others its API listed.</summary>
    public ObservableCollection<ApiModelChoice> ApiModels { get; } = [];

    /// <summary>The model ID used with the provider (one of the list, or any other the provider offers).</summary>
    public string ApiModel
    {
        get => ApiProvider is { } provider ? O.Details.ApiModel(provider.Id) : "";
        set
        {
            if (ApiProvider is not { } provider || value is null || value.Trim() == ApiModel)
            {
                return;
            }

            Set(o => o.Details.SetApiModel(provider.Id, value.Trim()));
            OnPropertyChanged(nameof(CostText));
        }
    }

    /// <summary>"About US$ 0.10 per hour of meeting", or that the price is on the provider's page.</summary>
    public string? CostText => ApiProvider is not { } provider
        ? null
        : provider.Find(ApiModel) is { } model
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
        }
    }

    public bool UseGpu
    {
        get => O.Details.UseGpu;
        set => Set(o => o.Details.UseGpu = value);
    }

    public bool Ready => DetailsService.Ready(O, Vault);

    public bool CanDescribeAll => Ready && !Service.IsRunning;

    /// <summary>"3 of 18 meetings…" while writing; otherwise how many meetings have no details yet.</summary>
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
        if (ApiProvider is { } provider)
        {
            foreach (var model in provider.Models)
            {
                ApiModels.Add(new ApiModelChoice(model.Id, Loc.F("details.api.model", model.Name, Loc.T("details.tier." + model.Tier.ToString().ToLowerInvariant()), model.HourCostText(Loc.Culture))));
            }
        }

        OnPropertyChanged(nameof(Provider));
        OnPropertyChanged(nameof(UsesApi));
        OnPropertyChanged(nameof(UsesLocal));
        OnPropertyChanged(nameof(PrivacyText));
        OnPropertyChanged(nameof(ApiModel));
        OnPropertyChanged(nameof(CostText));
        OnPropertyChanged(nameof(Ready));
        OnPropertyChanged(nameof(CanDescribeAll));
        OnPropertyChanged(nameof(StatusText));
    }

    partial void OnKeyHintChanged(string? value)
    {
        OnPropertyChanged(nameof(HasKey));
        OnPropertyChanged(nameof(KeyText));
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
        Refresh();
        await CheckKey();
    }

    /// <summary>Checks the saved key and the chosen model with a tiny request.</summary>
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
        try
        {
            var model = ApiModel;
            var problem = await TestKey(provider.Id, model, key, CancellationToken.None);
            if (problem is null)
            {
                Notifier.Info(Loc.F("details.key.works", provider.Name, model));
            }
            else
            {
                Notifier.Error(Loc.F("details.key.failed", problem));
            }
        }
        finally
        {
            IsCheckingKey = false;
        }
    }

    /// <summary>Deletes the provider's key from the Windows Credential Manager.</summary>
    [RelayCommand]
    private void RemoveKey()
    {
        if (ApiProvider is not { } provider)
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

        Refresh();
    }

    /// <summary>Adds to the list every text model the provider offers to this key.</summary>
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
            var added = 0;
            foreach (var id in listed.Where(id => !ApiModels.Any(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))))
            {
                ApiModels.Add(new ApiModelChoice(id, id));
                added++;
            }

            Notifier.Info(Loc.F("details.api.models.listed", listed.Count, added));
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
