using Earshot.Core.Configuration;
using Earshot.Core.Details;

namespace Earshot.Core.Transcription;

/// <summary>The downloads a configuration can need, in the order they are fetched.</summary>
public enum RequiredModel
{
    /// <summary>The Whisper model that transcribes.</summary>
    Whisper,

    /// <summary>The small voice-activity model that skips silence.</summary>
    Vad,

    /// <summary>The two models that tell speakers apart.</summary>
    Diarization,

    /// <summary>The local language model that writes a meeting's details.</summary>
    Details,
}

/// <summary>Which models a configuration needs and which of them are not on disk yet: the one rule the app and the command line share.</summary>
public static class ModelRequirements
{
    /// <summary>Speakers are told apart on a track (the others', or the microphone too), so the diarization models are needed.</summary>
    public static bool UsesDiarization(EarshotOptions options) =>
        options.Transcription.Diarization || options.Transcription.DiarizeMicrophone;

    /// <summary>Whether <paramref name="model"/> is not on disk for <paramref name="options"/>, needed or not.</summary>
    public static bool IsMissing(EarshotOptions options, RequiredModel model) => model switch
    {
        RequiredModel.Whisper => !File.Exists(ModelCatalog.ResolvePath(options.Model)),
        RequiredModel.Vad => !File.Exists(ModelCatalog.VadPath(options.Model)),
        RequiredModel.Diarization => !ModelCatalog.DiarizationModelsPresent(options.Model),
        RequiredModel.Details => DetailsCatalog.Missing(options).Count > 0,
        _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
    };

    /// <summary>
    /// What <paramref name="options"/> needs and is not downloaded yet (empty when everything is there): Whisper and
    /// silence detection when meetings are transcribed, the speaker models when speakers are told apart, and the local
    /// language model when this computer writes the details.
    /// </summary>
    public static IReadOnlyList<RequiredModel> Missing(EarshotOptions options)
    {
        var missing = new List<RequiredModel>();
        if (options.Transcription.Enabled && IsMissing(options, RequiredModel.Whisper))
        {
            missing.Add(RequiredModel.Whisper);
        }

        if (options.Transcription.Enabled && options.Model.UseVad && IsMissing(options, RequiredModel.Vad))
        {
            missing.Add(RequiredModel.Vad);
        }

        if (UsesDiarization(options) && IsMissing(options, RequiredModel.Diarization))
        {
            missing.Add(RequiredModel.Diarization);
        }

        if (options.Details.Generate && !options.Details.UsesApi && IsMissing(options, RequiredModel.Details))
        {
            missing.Add(RequiredModel.Details);
        }

        return missing;
    }
}
