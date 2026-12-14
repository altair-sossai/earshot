using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;

namespace Earshot.App.ViewModels;

/// <summary>
/// A model in a list of models to download (the "E.ModelRow" template): downloaded or not, in use or not, and its
/// "Download" and "Use" buttons, which the page that owns the list carries out.
/// </summary>
public abstract partial class DownloadableModel : ObservableObject
{
    [ObservableProperty]
    private bool _isDownloaded;

    [ObservableProperty]
    private bool _isInUse;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private double _progress;

    public abstract string Name { get; }

    public abstract string Description { get; }

    public abstract string Size { get; }

    public bool CanDownload => !IsDownloaded && !IsDownloading;

    public bool CanUse => IsDownloaded && !IsInUse;

    /// <summary>In use and on this computer (the check): the chosen model can still be waiting for its download.</summary>
    public bool IsReady => IsDownloaded && IsInUse;

    partial void OnIsDownloadedChanged(bool value) => Changed();

    partial void OnIsInUseChanged(bool value) => Changed();

    partial void OnIsDownloadingChanged(bool value) => Changed();

    [RelayCommand]
    private Task Download() => DownloadThisAsync();

    [RelayCommand]
    private void Use() => UseThis();

    /// <summary>What "Download" does (the owning page's download).</summary>
    protected abstract Task DownloadThisAsync();

    /// <summary>What "Use" does (the owning page's choice).</summary>
    protected abstract void UseThis();

    private void Changed()
    {
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(CanUse));
        OnPropertyChanged(nameof(IsReady));
    }

    /// <summary>
    /// Downloads <paramref name="model"/> with <paramref name="download"/>, showing its progress, then says it is there (or why
    /// it is not); <paramref name="downloaded"/> runs after a download that worked, and <paramref name="refresh"/> in any case.
    /// </summary>
    internal static async Task RunDownloadAsync(DownloadableModel model, Func<IProgress<double>, Task> download, Notifier notifier, Action refresh, Action? downloaded = null)
    {
        model.IsDownloading = true;
        model.Progress = 0;
        try
        {
            await download(new Progress<double>(v => model.Progress = v));
            notifier.Info(Loc.F("models.downloaded", model.Name));
            downloaded?.Invoke();
        }
        catch (Exception ex) when (DownloadProblem.Is(ex))
        {
            notifier.Error(Loc.F("models.download.failed", model.Name, DownloadProblem.Describe(ex)));
        }
        finally
        {
            model.IsDownloading = false;
            refresh();
        }
    }
}
