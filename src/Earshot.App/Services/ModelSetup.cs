using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;

namespace Earshot.App.Services;

/// <summary>Downloads what a configuration needs (Whisper model, silence detection, speaker models), like the command line does.</summary>
public static class ModelSetup
{
    /// <summary>What is still missing for <paramref name="options"/> (empty when everything is there).</summary>
    public static IReadOnlyList<string> Missing(EarshotOptions options)
    {
        var missing = new List<string>();
        if (options.Transcription.Enabled && !File.Exists(ModelCatalog.ResolvePath(options.Model)))
        {
            missing.Add(options.Model.Name);
        }

        if (options.Transcription.Enabled && options.Model.UseVad && !File.Exists(ModelCatalog.VadPath(options.Model)))
        {
            missing.Add("vad");
        }

        if ((options.Transcription.Diarization || options.Transcription.DiarizeMicrophone) && !ModelCatalog.DiarizationModelsPresent(options.Model))
        {
            missing.Add("diarization");
        }

        if (options.Details.Generate && !options.Details.UsesApi && Earshot.Core.Details.DetailsCatalog.Missing(options).Count > 0)
        {
            missing.Add("details");
        }

        return missing;
    }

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
        foreach (var item in Missing(options))
        {
            switch (item)
            {
                case "vad":
                    progress?.Report((item, 0));
                    await ModelDownloader.DownloadVadAsync(ModelCatalog.VadPath(options.Model), cancellationToken);
                    break;
                case "diarization":
                    progress?.Report((item, 0));
                    await ModelDownloader.DownloadDiarizationModelsAsync(options.Model, cancellationToken);
                    break;
                case "details":
                    await Earshot.Core.Details.DetailsSetup.DownloadMissingAsync(options, new Progress<(Earshot.Core.Details.LanguageModel File, double Value)>(p => progress?.Report((item, p.Value))), cancellationToken);
                    break;
                default:
                    if (ModelCatalog.Find(item) is { } model)
                    {
                        await DownloadModelAsync(options, model, new Progress<double>(v => progress?.Report((item, v))), cancellationToken);
                    }

                    break;
            }

            progress?.Report((item, 1));
        }
    }
}
