using Earshot.App.Services;

namespace Earshot.App.ViewModels;

/// <summary>
/// "People": everything about who said what, in one place: telling speakers apart, how people are named in
/// the text, the voices Earshot knows, and teaching a new one.
/// </summary>
public sealed class PeopleViewModel : SettingsPage, IPageShown
{
    public PeopleViewModel(SettingsService settings, Notifier notifier, IDialogs dialogs, ModelsViewModel models)
        : base(settings, notifier)
    {
        Models = models;
        Voices = new VoicesViewModel(settings, notifier, dialogs);
        Voices.ModelsNeeded += () => _ = Models.DownloadSpeakerModels();
        models.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ModelsViewModel.SpeakerModelsPresent))
            {
                Voices.Refresh();
            }
        };
    }

    /// <summary>Teaching and forgetting voices.</summary>
    public VoicesViewModel Voices { get; }

    /// <summary>The speaker models' state and download.</summary>
    public ModelsViewModel Models { get; }

    public bool Diarization
    {
        get => O.Transcription.Diarization;
        set
        {
            Set(o => o.Transcription.Diarization = value);
            Voices.Refresh();
            if (value)
            {
                _ = Models.DownloadSpeakerModels();
            }
        }
    }

    public double Speakers
    {
        get => O.Transcription.Speakers;
        set => Set(o => o.Transcription.Speakers = (int)Math.Round(value));
    }

    public double DiarizationThreshold
    {
        get => O.Transcription.DiarizationThreshold;
        set => Set(o => o.Transcription.DiarizationThreshold = (float)Math.Round(value, 2));
    }

    public bool DiarizeMicrophone
    {
        get => O.Transcription.DiarizeMicrophone;
        set => Set(o => o.Transcription.DiarizeMicrophone = value);
    }

    public string MeLabel
    {
        get => O.Output.MeLabel;
        set => Set(o => o.Output.MeLabel = value.Trim());
    }

    public string OthersLabel
    {
        get => O.Output.OthersLabel;
        set => Set(o => o.Output.OthersLabel = value.Trim());
    }

    public string SpeakerLabel
    {
        get => O.Output.SpeakerLabelTemplate;
        set => Set(o => o.Output.SpeakerLabelTemplate = value.Trim());
    }

    public double VoiceThreshold
    {
        get => O.Transcription.VoiceThreshold;
        set => Set(o => o.Transcription.VoiceThreshold = (float)Math.Round(value, 2));
    }

    /// <summary>Reads the voices and recent meetings again (when the page is opened).</summary>
    public void Load(string? meetingPath = null) => Voices.Load(meetingPath);

    void IPageShown.OnShown() => Load();
}
