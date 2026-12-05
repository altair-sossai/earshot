using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;
using Earshot.Core.Updates;
using MahApps.Metro.IconPacks;

namespace Earshot.App.ViewModels;

/// <summary>An entry of the sidebar; <paramref name="Section"/> is a small title shown above it (where the settings start).</summary>
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    /// <summary>What screen readers say for the page in the list.</summary>
    public override string ToString() => Title;
}

/// <summary>The window: sidebar, current page, footer (recorder state, model, version) and banners.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly IDialogs _dialogs;
    private string? _seenRecorderVersion;

    [ObservableProperty]
    private NavItem _selected;

    [ObservableProperty]
    private string _footerState = "";

    [ObservableProperty]
    private EngineKind _kind;

    [ObservableProperty]
    private string _updateText = Loc.T("footer.update.check");

    [ObservableProperty]
    private bool _isUpdating;

    [ObservableProperty]
    private bool _modelsMissing;

    public MainViewModel(SettingsService settings, StatusMonitor monitor, Notifier notifier, IDialogs dialogs, AppPreferences preferences)
    {
        _settings = settings;
        _dialogs = dialogs;
        Monitor = monitor;
        Notifier = notifier;
        Home = new HomeViewModel(settings, notifier, monitor, dialogs);
        var details = new DetailsService();
        Meetings = new MeetingsViewModel(settings, details);
        Recording = new RecordingViewModel(settings, notifier, monitor.Engine);
        Transcription = new TranscriptionViewModel(settings, notifier);
        Models = new ModelsViewModel(settings, notifier);
        Ai = new AiViewModel(settings, notifier, details, dialogs: dialogs);
        People = new PeopleViewModel(settings, notifier, dialogs, Models);
        Files = new FilesViewModel(settings, notifier, dialogs);
        Preferences = new PreferencesViewModel(settings, notifier, preferences);
        Pages =
        [
            new("home", Loc.T("nav.home"), PackIconMaterialKind.HomeOutline, Home),
            new("meetings", Loc.T("nav.meetings"), PackIconMaterialKind.History, Meetings),
            new("recording", Loc.T("nav.recording"), PackIconMaterialKind.MicrophoneOutline, Recording, Loc.T("nav.section.settings").ToUpper(Loc.Culture)),
            new("transcription", Loc.T("nav.transcription"), PackIconMaterialKind.TextBoxEditOutline, Transcription),
            new("models", Loc.T("nav.models"), PackIconMaterialKind.Chip, Models),
            new("people", Loc.T("nav.people"), PackIconMaterialKind.AccountVoice, People),
            new("ai", Loc.T("nav.ai"), PackIconMaterialKind.CreationOutline, Ai),
            new("files", Loc.T("nav.files"), PackIconMaterialKind.FolderOutline, Files),
            new("preferences", Loc.T("nav.preferences"), PackIconMaterialKind.CogOutline, Preferences),
            new("about", Loc.T("nav.about"), PackIconMaterialKind.InformationOutline, new AboutViewModel()),
        ];
        _selected = Pages[0];

        Meetings.TeachVoiceRequested += meeting =>
        {
            Selected = Pages.First(p => p.Key == "people");
            People.Load(meeting.Path);
        };
        settings.Reloaded += () => Models.Refresh();
        _ = StartedFrom; // read the app file's stamp now, before any update can replace it
        monitor.Updated += Refresh;
        Refresh();
    }

    public StatusMonitor Monitor { get; }

    public Notifier Notifier { get; }

    public HomeViewModel Home { get; }

    public MeetingsViewModel Meetings { get; }

    public RecordingViewModel Recording { get; }

    public TranscriptionViewModel Transcription { get; }

    public PeopleViewModel People { get; }

    public ModelsViewModel Models { get; }

    /// <summary>"AI summaries": meeting details and AI agents.</summary>
    public AiViewModel Ai { get; }

    public FilesViewModel Files { get; }

    public PreferencesViewModel Preferences { get; }

    public IReadOnlyList<NavItem> Pages { get; }

    public string Version => "v" + AppInfo.Version;

    public string ModelText => _settings.Options.Transcription.Enabled ? _settings.Options.Model.Name : Loc.T("footer.recordonly");

    public bool IsStopped => Kind == EngineKind.Stopped;

    /// <summary>Raised when the app on disk is newer than this window (updated with the recorder): reopen it.</summary>
    public event Action? RestartAppRequested;

    partial void OnSelectedChanged(NavItem value)
    {
        _settings.ReloadIfChanged();
        switch (value.Page)
        {
            case MeetingsViewModel meetings:
                _ = meetings.LoadAsync();
                break;
            case HomeViewModel home:
                _ = home.LoadRecentAsync();
                break;
            case PeopleViewModel people:
                people.Load();
                break;
            case TranscriptionViewModel transcription:
                transcription.Refresh();
                break;
            case ModelsViewModel models:
                models.Refresh();
                break;
            case AiViewModel ai:
                ai.Refresh();
                break;
        }
    }

    /// <summary>Opens a page by its key ("home", "people"...); an unknown key does nothing.</summary>
    [RelayCommand]
    public void Navigate(string? key)
    {
        if (Pages.FirstOrDefault(p => p.Key == key) is { } page)
        {
            Selected = page;
        }
    }

    [RelayCommand]
    private async Task RestartEngine()
    {
        if (EngineClient.IsBusy(Monitor.Status) &&
            !await _dialogs.ConfirmAsync(Loc.T("restart.busy.title"), Loc.T("restart.busy.message"), Loc.T("restart.busy.yes")))
        {
            return;
        }

        Notifier.Info(Loc.T("restart.running"));
        var restarted = await Task.Run(Monitor.Engine.Restart);
        Notifier.RestartPending = !restarted;
        if (!restarted)
        {
            Notifier.Error(Loc.T("home.start.failed"));
        }

        Monitor.Refresh();
    }

    [RelayCommand]
    private Task DownloadMissing() => Models.DownloadMissingAsync();

    [RelayCommand]
    private async Task CheckUpdates()
    {
        if (IsUpdating || Monitor.Engine.CliPath is not { } cli)
        {
            return;
        }

        IsUpdating = true;
        UpdateText = Loc.T("footer.update.checking");
        try
        {
            var options = _settings.Options;
            var update = await new UpdateService(executablePath: cli).CheckAsync(
                options.Updates.Repository, options.Updates.IncludePrereleases, AppInfo.ParsedVersion ?? new Version(0, 0), CancellationToken.None);
            if (update is null)
            {
                Notifier.Info(Loc.T("footer.update.latest"));
                return;
            }

            if (!await _dialogs.ConfirmAsync(Loc.T("update.title"), Loc.F("update.message", update.Version), Loc.T("update.yes")))
            {
                return;
            }

            UpdateText = Loc.F("footer.update.installing", update.Version);
            if (!await Task.Run(() => RunCli(cli, "update")))
            {
                Notifier.Error(Loc.T("update.failed"));
                return;
            }

            // The recorder switches to the new version when it restarts; then this window reopens as the new app.
            if (Monitor.Running && !EngineClient.IsBusy(Monitor.Status))
            {
                await Task.Run(Monitor.Engine.Restart);
            }
            else if (Monitor.Running)
            {
                Notifier.Info(Loc.T("update.later"));
            }

            RestartAppRequested?.Invoke();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or System.Text.Json.JsonException)
        {
            Notifier.Error(Loc.F("update.check.failed", ex.Message));
        }
        finally
        {
            IsUpdating = false;
            UpdateText = Loc.T("footer.update.check");
        }
    }

    private void Refresh()
    {
        Kind = Monitor.Kind;
        FooterState = HomeViewModel.Describe(Kind, Monitor.Status).Title;
        ModelsMissing = ModelSetup.Missing(_settings.Options).Count > 0;
        OnPropertyChanged(nameof(ModelText));
        OnPropertyChanged(nameof(IsStopped));
        if (Monitor.Status is not { } status || status.Version == _seenRecorderVersion)
        {
            return;
        }

        _seenRecorderVersion = status.Version;
        if (status.Version == AppInfo.Version)
        {
            return;
        }

        var reopen = AppOnDiskIsNewer(status.Version);
        Log.Info($"The recorder runs Earshot {status.Version}, this window {AppInfo.Version}" +
                 (reopen ? ": the app was updated too, reopening it." : "."));
        if (reopen)
        {
            RestartAppRequested?.Invoke();
        }
    }

    /// <summary>
    /// True when the recorder runs a newer version than this window and the app on disk is that version
    /// (both were updated together): the window should reopen as the new version.
    /// </summary>
    internal static bool AppOnDiskIsNewer(string recorderVersion) =>
        AppInfo.TryParseVersion(recorderVersion, out var recorder) &&
        AppInfo.ParsedVersion is { } mine &&
        recorder > mine &&
        StartedFrom is { } started &&
        Stamp() is { } now &&
        now != started;

    /// <summary>The app file as it was when this window opened (its time and size).</summary>
    private static readonly (DateTime Written, long Length)? StartedFrom = Stamp();

    /// <summary>
    /// The installed app file's time and size. Its version cannot be read from here: Windows answers with the
    /// version of the image this window runs, even once an update replaced the file; a different file is enough.
    /// </summary>
    private static (DateTime Written, long Length)? Stamp()
    {
        try
        {
            var file = Environment.ProcessPath is { } running ? new FileInfo(Executables.InstalledPath(running)) : null;
            return file is { Exists: true } ? (file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static bool RunCli(string cli, params string[] arguments)
    {
        var info = new ProcessStartInfo(cli) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info);
        if (process is null)
        {
            return false;
        }

        process.WaitForExit(TimeSpan.FromMinutes(10));
        return process.HasExited && process.ExitCode == 0;
    }
}
