using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;

namespace Earshot.App.Services;

/// <summary>Where a download is: its step (see <see cref="ModelSetup.Step"/>), 0 to 1, and the bytes when they are known.</summary>
public readonly record struct DownloadProgress(string Step, double Value, long Received = 0, long Total = 0);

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
    public static Task DownloadModelAsync(EarshotOptions options, ModelInfo model, IProgress<double>? progress, CancellationToken cancellationToken) =>
        DownloadModelAsync(options, model, (received, total) => progress?.Report((double)received / total), cancellationToken);

    private static async Task DownloadModelAsync(EarshotOptions options, ModelInfo model, Action<long, long> progress, CancellationToken cancellationToken)
    {
        var path = ModelCatalog.FilePath(options.Model, model);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await ModelDownloader.DownloadAsync(model, path, (received, total) =>
        {
            if (total is > 0)
            {
                progress(received, total.Value);
            }
        }, cancellationToken);
        Log.Info($"Downloaded model {model.Name} from the app.");
    }

    /// <summary>Downloads everything <see cref="Missing"/> lists; <paramref name="progress"/> gets the step and how far it is.</summary>
    public static async Task DownloadMissingAsync(EarshotOptions options, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        foreach (var required in Missing(options))
        {
            var item = Step(options, required);
            switch (required)
            {
                case RequiredModel.Vad:
                    progress?.Report(new(item, 0));
                    await ModelDownloader.DownloadVadAsync(ModelCatalog.VadPath(options.Model), cancellationToken);
                    break;
                case RequiredModel.Diarization:
                    progress?.Report(new(item, 0));
                    await ModelDownloader.DownloadDiarizationModelsAsync(options.Model, cancellationToken, (received, total) =>
                    {
                        if (total is > 0)
                        {
                            progress?.Report(new(item, (double)received / total.Value));
                        }
                    });
                    break;
                case RequiredModel.Details:
                    var details = new Progress<(LanguageModel File, double Value)>(p => progress?.Report(new(item, p.Value)));
                    await DetailsSetup.DownloadMissingAsync(options, details, cancellationToken);
                    break;
                default:
                    if (ModelCatalog.Find(options.Model.Name) is { } model)
                    {
                        await DownloadModelAsync(options, model, (received, total) => progress?.Report(new(item, (double)received / total, received, total)), cancellationToken);
                    }

                    break;
            }

            progress?.Report(new(item, 1));
        }
    }
}
