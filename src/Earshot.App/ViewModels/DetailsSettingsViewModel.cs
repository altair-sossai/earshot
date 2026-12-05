using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Details;
using Earshot.Core.Output;

namespace Earshot.App.ViewModels;

/// <summary>A language model for meeting details: downloaded or not, in use or not.</summary>
public sealed partial class LanguageModelItem(LanguageModel info, DetailsSettingsViewModel owner) : ObservableObject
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

/// <summary>
/// "Meeting details" on the Models page: show them in the list, read the agent's, write them with a local language
/// model after each meeting, which model, and writing them for older meetings.
/// </summary>
public sealed partial class DetailsSettingsViewModel : SettingsPage
{
    public DetailsSettingsViewModel(Services.SettingsService settings, Notifier notifier, DetailsService details)
        : base(settings, notifier)
    {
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
        Refresh();
    }

    public DetailsService Service { get; }

    public ObservableCollection<LanguageModelItem> Models { get; }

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
            if (value && !DetailsService.Ready(O))
            {
                Notifier.Info(Loc.T("details.generate.download"));
            }
        }
    }

    public bool UseGpu
    {
        get => O.Details.UseGpu;
        set => Set(o => o.Details.UseGpu = value);
    }

    public bool Ready => DetailsService.Ready(O);

    public bool CanDescribeAll => Ready && !Service.IsRunning;

    /// <summary>"3 of 18 meetings…" while writing; otherwise how many meetings have no details yet.</summary>
    public string StatusText => Service.ProgressText ?? (Ready ? Loc.T("details.all.info") : Loc.T("details.notready"));

    public void Refresh()
    {
        foreach (var model in Models)
        {
            model.IsDownloaded = File.Exists(DetailsCatalog.ModelPath(O.Model, model.Info));
            model.IsInUse = model.Name == O.Details.Model;
        }

        OnPropertyChanged(nameof(Ready));
        OnPropertyChanged(nameof(CanDescribeAll));
        OnPropertyChanged(nameof(StatusText));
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
}
