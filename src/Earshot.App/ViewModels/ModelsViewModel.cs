using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;

namespace Earshot.App.ViewModels;

/// <summary>A Whisper model: downloaded or not, in use or not.</summary>
public sealed partial class ModelItem(ModelInfo info, ModelsViewModel owner) : ObservableObject
{
    [ObservableProperty]
    private bool _isDownloaded;

    [ObservableProperty]
    private bool _isInUse;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private double _progress;

    public ModelInfo Info { get; } = info;

    public string Name => Info.Name;

    public string Description => Loc.Optional("model." + Info.Name) ?? Info.Description;

    public string Size => Info.Size;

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

/// <summary>"Models": which Whisper model transcribes and the graphics card; also the speaker models' state (shown on "People").</summary>
public sealed partial class ModelsViewModel : SettingsPage
{
    [ObservableProperty]
    private bool _isDownloadingSpeakers;

    public ModelsViewModel(SettingsService settings, Notifier notifier, DetailsService? details = null, Earshot.Core.Platform.ApiKeyVault? vault = null)
        : base(settings, notifier)
    {
        Details = new DetailsSettingsViewModel(settings, notifier, details ?? new DetailsService(), vault);
        Models = new ObservableCollection<ModelItem>(ModelCatalog.Models.Select(m => new ModelItem(m, this)));
        Refresh();
    }

    public ObservableCollection<ModelItem> Models { get; }

    /// <summary>The "Meeting details" section.</summary>
    public DetailsSettingsViewModel Details { get; }

    public bool UseGpu
    {
        get => O.Model.UseGpu;
        set => Set(o => o.Model.UseGpu = value);
    }

    public bool CudaInstalled => CudaRuntime.IsInstalled(O.Model);

    public string CudaText => CudaInstalled ? Loc.T("models.cuda.installed") : Loc.F("models.cuda.missing", CudaRuntime.DownloadSize / 1024 / 1024);

    public bool SpeakerModelsPresent => ModelCatalog.DiarizationModelsPresent(O.Model);

    public string SpeakerModelsText => SpeakerModelsPresent ? Loc.T("people.speakermodels.ready") : Loc.T("people.speakermodels.missing");

    public string ModelsFolder => ModelCatalog.Directory(O.Model);

    public void Refresh()
    {
        foreach (var model in Models)
        {
            model.IsDownloaded = File.Exists(ModelCatalog.FilePath(O.Model, model.Info));
            model.IsInUse = string.IsNullOrWhiteSpace(O.Model.Path) && model.Name == O.Model.Name;
        }

        OnPropertyChanged(nameof(CudaInstalled));
        OnPropertyChanged(nameof(CudaText));
        OnPropertyChanged(nameof(SpeakerModelsPresent));
        OnPropertyChanged(nameof(SpeakerModelsText));
        OnPropertyChanged(nameof(ModelsFolder));
        Details.Refresh();
    }

    public async Task DownloadAsync(ModelItem model)
    {
        model.IsDownloading = true;
        model.Progress = 0;
        try
        {
            await ModelSetup.DownloadModelAsync(O, model.Info, new Progress<double>(v => model.Progress = v), CancellationToken.None);
            Notifier.Info(Loc.F("models.downloaded", model.Name));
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

    public void Use(ModelItem model)
    {
        Set(o =>
        {
            o.Model.Name = model.Name;
            o.Model.Path = null;
        }, nameof(Models));
        Refresh();
        Notifier.Info(Loc.F("models.using", model.Name));
    }

    /// <summary>Downloads the speaker models (diarization and voices), about 32 MB.</summary>
    [RelayCommand]
    public async Task DownloadSpeakerModels()
    {
        if (SpeakerModelsPresent || IsDownloadingSpeakers)
        {
            return;
        }

        IsDownloadingSpeakers = true;
        try
        {
            await ModelDownloader.DownloadDiarizationModelsAsync(O.Model, CancellationToken.None);
            Notifier.Info(Loc.T("models.speakers.downloaded"));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            Notifier.Error(Loc.F("models.download.failed", "speakers", ex.Message));
        }
        finally
        {
            IsDownloadingSpeakers = false;
            Refresh();
        }
    }

    /// <summary>Downloads whatever the current settings need and is missing (banner "models missing").</summary>
    public async Task DownloadMissingAsync()
    {
        if (IsDownloadingSpeakers)
        {
            return;
        }

        IsDownloadingSpeakers = true;
        try
        {
            await ModelSetup.DownloadMissingAsync(O, new Progress<(string Step, double Value)>(p =>
            {
                var name = p.Step switch
                {
                    "vad" => Loc.T("setup.download.vad"),
                    "diarization" => Loc.T("setup.download.speakers"),
                    "details" => Loc.T("details.section"),
                    _ => Loc.F("setup.download.model", p.Step),
                };
                Notifier.Info($"{name} {p.Value:P0}");
            }), CancellationToken.None);
            Notifier.Info(Loc.T("models.all.ready"));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Notifier.Error(Loc.F("models.download.failed", "", ex.Message));
        }
        finally
        {
            IsDownloadingSpeakers = false;
            Refresh();
        }
    }

    /// <summary>The CUDA download is long (~600 MB) and verbose: the command line shows it in its own window.</summary>
    [RelayCommand]
    private void InstallCuda()
    {
        if (Executables.FindCli() is not { } cli)
        {
            return;
        }

        Process.Start(new ProcessStartInfo(cli) { UseShellExecute = true, ArgumentList = { "gpu", "install" } });
    }

    [RelayCommand]
    private void OpenFolder() => Shell.OpenFolder(ModelsFolder);
}
