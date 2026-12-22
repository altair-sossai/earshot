using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Detection;
using Earshot.Core.Diarization;
using Earshot.Core.Output;
using Earshot.Core.Transcription;

namespace Earshot.App.ViewModels;

/// <summary>A person Earshot recognizes by voice.</summary>
public sealed record VoiceItem(string Name, string Detail);

/// <summary>Known voices (on "People"): people named in transcripts instead of "Speaker 2", taught from a past meeting or a recording.</summary>
public sealed partial class VoicesViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly Notifier _notifier;
    private readonly IDialogs _dialogs;

    [ObservableProperty]
    private Choice<string>? _meeting;

    [ObservableProperty]
    private string? _speaker;

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _result;

    public VoicesViewModel(SettingsService settings, Notifier notifier, IDialogs dialogs)
    {
        _settings = settings;
        _notifier = notifier;
        _dialogs = dialogs;
    }

    public ObservableCollection<VoiceItem> Voices { get; } = [];

    /// <summary>Recent meetings whose audio is still kept (a voice is learned from it).</summary>
    public ObservableCollection<Choice<string>> Meetings { get; } = [];

    public ObservableCollection<string> Speakers { get; } = [];

    public bool HasVoices => Voices.Count > 0;

    public bool ModelsMissing => !ModelCatalog.DiarizationModelsPresent(_settings.Options.Model);

    public bool DiarizationOff => !_settings.Options.Transcription.Diarization;

    /// <summary>Raised when the speaker models must be downloaded first.</summary>
    public event Action? ModelsNeeded;

    /// <summary>The speaker models or the diarization setting changed.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(ModelsMissing));
        OnPropertyChanged(nameof(DiarizationOff));
    }

    public void Load(string? meetingPath = null)
    {
        Voices.Clear();
        foreach (var voice in VoiceLibrary.Load().Voices.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Voices.Add(new VoiceItem(voice.Name, Loc.F("people.detail", voice.Samples.Count, voice.Added.ToString("d", Loc.Culture))));
        }

        Meetings.Clear();
        var dir = _settings.Options.Output.ExpandedTranscriptsDir;
        foreach (var meeting in TranscriptLibrary.List(dir, new MeetingFilter(Limit: 60)))
        {
            if (VoiceTeacher.AudioDirectory(meeting.Path) is { } audio && Directory.Exists(audio))
            {
                var title = meeting.Title is { Length: > 0 } t ? t : AppNames.Display(meeting.App, _settings.Options.Output.AppNames);
                Meetings.Add(new Choice<string>(meeting.Path, $"{meeting.Start.ToString("g", Loc.Culture)} · {title}"));
            }
        }

        Meeting = meetingPath is null ? Meetings.FirstOrDefault() : Meetings.FirstOrDefault(m => m.Value.Equals(meetingPath, StringComparison.OrdinalIgnoreCase));
        if (meetingPath is not null && Meeting is null)
        {
            Result = Loc.T("people.noaudio");
        }

        OnPropertyChanged(nameof(HasVoices));
        OnPropertyChanged(nameof(ModelsMissing));
        OnPropertyChanged(nameof(DiarizationOff));
    }

    partial void OnMeetingChanged(Choice<string>? value)
    {
        // The same meeting again (after learning, the list is reloaded): keep the speaker that was chosen.
        var previous = Speaker;
        Speakers.Clear();
        if (value is not null)
        {
            // Not the user: "Eu" now, or "Me" in a meeting recorded before the label changed.
            foreach (var label in VoiceTeacher.Speakers(value.Value).Where(s => !VoiceTeacher.IsMe(_settings.Options, s)))
            {
                Speakers.Add(label);
            }
        }

        Speaker = Speakers.FirstOrDefault(s => s.Equals(previous, StringComparison.OrdinalIgnoreCase)) ?? Speakers.FirstOrDefault();
    }

    [RelayCommand]
    private async Task LearnFromMeeting()
    {
        if (Meeting is not { } meeting || Speaker is not { } speaker)
        {
            return;
        }

        await LearnAsync(library => VoiceTeacher.FromTranscript(_settings.Options, library, Name, meeting.Value, speaker));
    }

    [RelayCommand]
    private async Task LearnFromAudio()
    {
        if (_dialogs.PickFile(Loc.T("people.audio.filter") + "|*.wav;*.mp3;*.m4a;*.aac;*.wma;*.mp4|*.*|*.*") is not { } file)
        {
            return;
        }

        await LearnAsync(library => VoiceTeacher.FromAudio(_settings.Options, library, Name, file));
    }

    [RelayCommand]
    private async Task Remove(VoiceItem? voice)
    {
        if (voice is null || !await _dialogs.ConfirmAsync(Loc.T("people.remove.title"), Loc.F("people.remove.message", voice.Name), Loc.T("people.remove.yes")))
        {
            return;
        }

        var library = VoiceLibrary.Load();
        if (library.Remove(voice.Name))
        {
            library.Save();
        }

        Load(Meeting?.Value);
    }

    [RelayCommand]
    private void DownloadModels() => ModelsNeeded?.Invoke();

    private async Task LearnAsync(Func<VoiceLibrary, VoiceLesson> teach)
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            Result = Loc.T("people.name.missing");
            return;
        }

        if (ModelsMissing)
        {
            Result = Loc.T("people.models.missing");
            return;
        }

        IsBusy = true;
        Result = Loc.T("people.learning");
        try
        {
            var lesson = await Task.Run(() => teach(VoiceLibrary.Load()));
            Result = Describe(lesson);
            if (lesson.Succeeded)
            {
                _notifier.Info(Loc.F("people.learned", lesson.Voice!.Name));
                Name = "";
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            Result = ex.Message;
        }
        finally
        {
            IsBusy = false;
            var keep = Meeting?.Value;
            Load(keep);
        }
    }

    internal static string Describe(VoiceLesson lesson)
    {
        if (lesson.Voice is not { } voice)
        {
            return Problem(lesson) ?? lesson.Error ?? "";
        }

        var text = lesson.FromMeetingPrints
            ? Loc.F("people.result.prints", voice.Name, voice.Samples.Count)
            : Loc.F("people.result.speech", voice.Name, lesson.Seconds.ToString("0", Loc.Culture), voice.Samples.Count);
        if (lesson.LittleSpeech)
        {
            text += " " + Loc.T("people.result.little");
        }

        foreach (var (name, score) in lesson.SimilarVoices ?? [])
        {
            text += " " + Loc.F("people.result.similar", name, score.ToString("0.00", Loc.Culture));
        }

        return text;
    }

    /// <summary>Why the voice was not learned, in the window's language (the command line's English otherwise).</summary>
    internal static string? Problem(VoiceLesson lesson) => lesson.Problem switch
    {
        VoiceProblem.NoName => Loc.T("people.name.missing"),
        VoiceProblem.NoSpeakerModels => Loc.T("people.models.missing"),
        VoiceProblem.TooLittleSpeech => Loc.F("people.problem.toolittle", lesson.Seconds.ToString("0", Loc.Culture), SherpaVoiceEmbedder.MinSpeech.TotalSeconds.ToString("0", Loc.Culture)),
        VoiceProblem.FileNotFound => Loc.T("people.problem.notfound"),
        VoiceProblem.AudioNotLinked => Loc.T("people.noaudio"),
        VoiceProblem.AudioGone => Loc.T("people.problem.audiogone"),
        VoiceProblem.NoLines => Loc.F("people.problem.nolines", Quoted(lesson.Error)),
        VoiceProblem.NoSpeech => Loc.F("people.problem.nospeech", Quoted(lesson.Error)),
        _ => null,
    };

    /// <summary>The speaker named between quotes in the command line's message.</summary>
    private static string Quoted(string? error) =>
        error is not null && error.IndexOf('"') is var a and >= 0 && error.IndexOf('"', a + 1) is var b and > 0 ? error[(a + 1)..b] : "";
}
