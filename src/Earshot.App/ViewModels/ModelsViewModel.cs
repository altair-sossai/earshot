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
public sealed class ModelItem(ModelInfo info, ModelsViewModel owner) : DownloadableModel
{
    public ModelInfo Info { get; } = info;

    public override string Name => Info.Name;

    public override string Description => Loc.Optional("model." + Info.Name) ?? Info.Description;

    public override string Size => Info.Size;

    protected override Task DownloadThisAsync() => owner.DownloadAsync(this);

    protected override void UseThis() => owner.Use(this);
}

/// <summary>"Models": which Whisper model transcribes and the graphics card; also the speaker models' state (shown on "People").</summary>
public sealed partial class ModelsViewModel : SettingsPage, IPageShown
{
    /// <summary>
    /// A download besides the Whisper models is running: the speaker models, or what the settings need and is missing
    /// (the "models missing" banner). One at a time; the busy rings on Models and People follow it.
    /// </summary>
    [ObservableProperty]
    private bool _isDownloadingExtras;

    /// <summary>What <see cref="DownloadMissingAsync"/> is downloading and how far it is; null when it is not.</summary>
    [ObservableProperty]
    private string? _downloadText;

    private readonly EngineClient _engine;

    public ModelsViewModel(SettingsService settings, Notifier notifier, EngineClient? engine = null)
        : base(settings, notifier)
    {
        _engine = engine ?? new EngineClient();
        Models = new ObservableCollection<ModelItem>(ModelCatalog.Models.Select(m => new ModelItem(m, this)));
        Refresh();
    }

    public ObservableCollection<ModelItem> Models { get; }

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

    void IPageShown.OnShown() => Refresh();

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
    }

    public Task DownloadAsync(ModelItem model) =>
        DownloadableModel.RunDownloadAsync(model, progress => ModelSetup.DownloadModelAsync(O, model.Info, progress, CancellationToken.None), Notifier, Refresh);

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

    /// <summary>A failed download of <paramref name="what"/> (null: of whatever was missing), in the app's language.</summary>
    internal static string DownloadFailed(string? what, string error) =>
        what is null ? Loc.F("models.download.failed.any", error) : Loc.F("models.download.failed", what, error);

    /// <summary>Downloads the speaker models (diarization and voices), about 32 MB.</summary>
    [RelayCommand]
    public async Task DownloadSpeakerModels()
    {
        if (SpeakerModelsPresent || IsDownloadingExtras)
        {
            return;
        }

        IsDownloadingExtras = true;
        try
        {
            await ModelDownloader.DownloadDiarizationModelsAsync(O.Model, CancellationToken.None);
            Notifier.Info(Loc.T("models.speakers.downloaded"));
        }
        catch (Exception ex) when (DownloadProblem.Is(ex))
        {
            Notifier.Error(DownloadFailed(Loc.T("models.speakers.name"), DownloadProblem.Describe(ex)));
        }
        finally
        {
            IsDownloadingExtras = false;
            Refresh();
        }
    }

    /// <summary>Downloads whatever the current settings need and is missing (banner "models missing").</summary>
    public async Task DownloadMissingAsync()
    {
        if (IsDownloadingExtras)
        {
            return;
        }

        IsDownloadingExtras = true;
        try
        {
            await ModelSetup.DownloadMissingAsync(O, new Progress<DownloadProgress>(p =>
            {
                var name = p.Step switch
                {
                    "vad" => Loc.T("setup.download.vad"),
                    "diarization" => Loc.T("setup.download.speakers"),
                    "details" => Loc.T("banner.summaries.name"),
                    _ => Loc.F("setup.download.model", p.Step),
                };
                if (IsDownloadingExtras)
                {
                    DownloadText = Loc.F("banner.downloading", name, p.Value.ToString("P0", Loc.Culture));
                }
            }), CancellationToken.None);
            Notifier.Info(Loc.T("models.all.ready"));
        }
        catch (Exception ex) when (DownloadProblem.Is(ex))
        {
            Notifier.Error(DownloadFailed(null, DownloadProblem.Describe(ex)));
        }
        finally
        {
            IsDownloadingExtras = false;
            DownloadText = null;
            Refresh();
        }
    }

    /// <summary>The CUDA download is long (~600 MB) and verbose: the command line shows it in its own window.</summary>
    [RelayCommand]
    private void InstallCuda()
    {
        if (_engine.CliPath is not { } cli)
        {
            return;
        }

        Process.Start(new ProcessStartInfo(cli) { UseShellExecute = true, ArgumentList = { "gpu", "install" } });
    }

    [RelayCommand]
    private void OpenFolder() => Shell.OpenFolder(ModelsFolder);
}
