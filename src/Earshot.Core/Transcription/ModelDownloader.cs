using Earshot.Core.Diagnostics;
using Whisper.net.Ggml;

namespace Earshot.Core.Transcription;

public static class ModelDownloader
{
    private static readonly HttpClient Http = CreateClient();

    /// <summary>Downloads a catalog model to <paramref name="destination"/> (via a ".partial" file).</summary>
    public static async Task DownloadAsync(ModelInfo model, string destination, Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var partial = destination + ".partial";

        Log.Info($"Downloading model {model.Name} from {model.DownloadUri}.");
        using var response = await Http.GetAsync(model.DownloadUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
        {
            var buffer = new byte[1 << 20];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                progress?.Invoke(received, total);
            }

            if (total is { } expected && received != expected)
            {
                throw new IOException($"Download incomplete: {received} of {expected} bytes.");
            }
        }

        File.Move(partial, destination, overwrite: true);
        Log.Info($"Model {model.Name} saved.");
    }

    /// <summary>Downloads the speaker-diarization models (segmentation + speaker embedding, ~32 MB).</summary>
    public static async Task DownloadDiarizationModelsAsync(Earshot.Core.Configuration.ModelOptions model, CancellationToken cancellationToken)
    {
        foreach (var (uri, path) in new[]
                 {
                     (ModelCatalog.SegmentationUri, ModelCatalog.SegmentationPath(model)),
                     (ModelCatalog.SpeakerEmbeddingUri, ModelCatalog.SpeakerEmbeddingPath(model)),
                 })
        {
            if (File.Exists(path))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var partial = path + ".partial";
            Log.Info($"Downloading diarization model {Path.GetFileName(path)}.");
            using (var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var target = File.Create(partial);
                await source.CopyToAsync(target, cancellationToken);
            }

            File.Move(partial, path, overwrite: true);
        }
    }

    /// <summary>Downloads the small Silero voice-activity-detection model used to skip silence.</summary>
    public static async Task DownloadVadAsync(string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var partial = destination + ".partial";
        await using (var source = await WhisperGgmlDownloader.Default.GetGgmlSileroVadModelAsync(SileroVadType.V6_2_0, cancellationToken))
        await using (var target = File.Create(partial))
        {
            await source.CopyToAsync(target, cancellationToken);
        }

        File.Move(partial, destination, overwrite: true);
        Log.Info("Silero VAD model saved.");
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Earshot/{AppInfo.Version}");
        return client;
    }
}
