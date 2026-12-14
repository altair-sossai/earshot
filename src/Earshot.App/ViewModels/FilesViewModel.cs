using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>"Files": where transcripts and recordings go, what is kept and for how long, and Earshot's own files.</summary>
public sealed partial class FilesViewModel : SettingsPage
{
    private readonly IDialogs _dialogs;

    public FilesViewModel(SettingsService settings, Notifier notifier, IDialogs dialogs)
        : base(settings, notifier)
    {
        _dialogs = dialogs;
    }

    public IReadOnlyList<Choice<string>> AudioChoices { get; } =
    [
        new("meeting", Loc.T("files.audio.meeting")),
        new("tracks", Loc.T("files.audio.tracks")),
        new("all", Loc.T("files.audio.all")),
        new("none", Loc.T("files.audio.none")),
    ];

    public string TranscriptsDir
    {
        get => O.Output.TranscriptsDir;
        set => Set(o => o.Output.TranscriptsDir = value);
    }

    public string TranscriptAudio
    {
        get => O.Output.TranscriptAudio.Count switch
        {
            0 => "none",
            3 => "all",
            1 when O.Output.TranscriptAudio[0] == TranscriptAudioKinds.Meeting => "meeting",
            _ => "tracks",
        };
        set => Set(o => o.Output.TranscriptAudio = value switch
        {
            "none" => [],
            "all" => [.. TranscriptAudioKinds.All],
            "tracks" => [TranscriptAudioKinds.Me, TranscriptAudioKinds.Others],
            _ => [TranscriptAudioKinds.Meeting],
        });
    }

    public bool KeepAudio
    {
        get => O.Audio.KeepAudio;
        set => Set(o => o.Audio.KeepAudio = value);
    }

    public string RecordingsDir => O.Output.ExpandedAudioDir;

    public double RetentionDays
    {
        get => O.Retention.Days;
        set => Set(o => o.Retention.Days = (int)value);
    }

    public bool DeleteAudio
    {
        get => O.Retention.DeleteAudio;
        set => Set(o => o.Retention.DeleteAudio = value);
    }

    public bool DeleteTranscripts
    {
        get => O.Retention.DeleteTranscripts;
        set
        {
            Set(o => o.Retention.DeleteTranscripts = value);
            OnPropertyChanged(nameof(DeleteMp3));
            OnPropertyChanged(nameof(KeepsTranscripts));
        }
    }

    /// <summary>The MP3s always go with a deleted transcript; when the texts are kept, this says if they still go.</summary>
    public bool DeleteMp3
    {
        get => O.Retention.DeleteTranscripts || O.Retention.DeleteTranscriptAudio;
        set => Set(o => o.Retention.DeleteTranscriptAudio = value);
    }

    public bool KeepsTranscripts => !O.Retention.DeleteTranscripts;

    public string ConfigPath => Settings.Path;

    public string LogsDir => EarshotPaths.LogsDir;

    [RelayCommand]
    private void ChooseTranscriptsDir()
    {
        if (_dialogs.PickFolder(O.Output.ExpandedTranscriptsDir) is { } folder)
        {
            TranscriptsDir = folder;
        }
    }

    [RelayCommand]
    private void OpenTranscripts() => Shell.OpenFolder(O.Output.ExpandedTranscriptsDir);

    [RelayCommand]
    private void OpenRecordings() => Shell.OpenFolder(RecordingsDir);

    [RelayCommand]
    private void OpenConfig() => Shell.Open(Settings.Path);

    [RelayCommand]
    private void OpenLogs() => Shell.OpenFolder(EarshotPaths.LogsDir);
}
