using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;

namespace Earshot.App.Services;

/// <summary>Downloads what a configuration needs (Whisper model, silence detection, speaker models), like the command line does.</summary>
public static class ModelSetup
{
    /// <summary>What is still missing for <paramref name="options"/> (empty when everything is there).</summary>
    public static IReadOnlyList<RequiredModel> Missing(EarshotOptions options) => ModelRequirements.Missing(options);

    /// <summary>The step a download reports: the Whisper model's name, or "vad", "diarization" or "details".</summary>
    public static string Step(EarshotOptions options, RequiredModel model) => model switch
    {
        RequiredModel.Whisper => options.Model.Name,
        RequiredModel.Vad => "vad",
        RequiredModel.Diarization => "diarization",
        _ => "details",
    };

    /// <summary>Downloads a Whisper model; <paramref name="progress"/> gets 0 to 1.</summary>
    public static async Task DownloadModelAsync(EarshotOptions options, ModelInfo model, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var path = ModelCatalog.FilePath(options.Model, model);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await ModelDownloader.DownloadAsync(model, path, (received, total) =>
        {
            if (total is > 0)
            {
                progress?.Report((double)received / total.Value);
            }
        }, cancellationToken);
        Log.Info($"Downloaded model {model.Name} from the app.");
    }

    /// <summary>Downloads everything <see cref="Missing"/> lists; <paramref name="progress"/> gets a step name and 0 to 1.</summary>
    public static async Task DownloadMissingAsync(EarshotOptions options, IProgress<(string Step, double Value)>? progress, CancellationToken cancellationToken)
    {
        foreach (var required in Missing(options))
        {
            var item = Step(options, required);
            switch (required)
            {
                case RequiredModel.Vad:
                    progress?.Report((item, 0));
                    await ModelDownloader.DownloadVadAsync(ModelCatalog.VadPath(options.Model), cancellationToken);
                    break;
                case RequiredModel.Diarization:
                    progress?.Report((item, 0));
                    await ModelDownloader.DownloadDiarizationModelsAsync(options.Model, cancellationToken);
                    break;
                case RequiredModel.Details:
                    var details = new Progress<(LanguageModel File, double Value)>(p => progress?.Report((item, p.Value)));
                    await DetailsSetup.DownloadMissingAsync(options, details, cancellationToken);
                    break;
                default:
                    if (ModelCatalog.Find(options.Model.Name) is { } model)
                    {
                        await DownloadModelAsync(options, model, new Progress<double>(v => progress?.Report((item, v))), cancellationToken);
                    }

                    break;
            }

            progress?.Report((item, 1));
        }
    }
}
