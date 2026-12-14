using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Earshot.Core.Diagnostics;
using Whisper.net.Ggml;

namespace Earshot.Core.Transcription;

/// <summary>
/// Downloads the models. The app and the recorder can need the same file at the same time, so whoever opens its
/// ".partial" file first downloads it and the other waits for it; an interrupted download continues where it stopped.
/// </summary>
public static class ModelDownloader
{
    /// <summary>The end of an interrupted download is fetched again: a power cut can leave it unwritten.</summary>
    internal const int ResumeOverlap = 1 << 20;

    private static readonly HttpClient Http = HashedDownload.CreateClient();

    /// <summary>Downloads a catalog model to <paramref name="destination"/> (via a ".partial" file).</summary>
    public static async Task DownloadAsync(ModelInfo model, string destination, Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        Log.Info($"Downloading model {model.Name} from {model.DownloadUri}.");
        await DownloadAsync(model.DownloadUri, destination, progress, cancellationToken);
        Log.Info($"Model {model.Name} saved.");
    }

    /// <summary>Downloads the speaker-diarization models (segmentation + speaker embedding, ~32 MB); <paramref name="progress"/> gets each file's bytes.</summary>
    public static async Task DownloadDiarizationModelsAsync(
        Earshot.Core.Configuration.ModelOptions model, CancellationToken cancellationToken, Action<long, long?>? progress = null)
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

            Log.Info($"Downloading diarization model {Path.GetFileName(path)}.");
            await DownloadAsync(uri, path, progress, cancellationToken);
        }
    }

    /// <summary>Downloads the small Silero voice-activity-detection model used to skip silence.</summary>
    public static async Task DownloadVadAsync(string destination, CancellationToken cancellationToken)
    {
        await using var target = await OpenPartialAsync(destination, null, cancellationToken);
        if (target is null)
        {
            return; // the other Earshot downloaded it meanwhile
        }

        target.SetLength(0);
        await using (var source = await WhisperGgmlDownloader.Default.GetGgmlSileroVadModelAsync(SileroVadType.V6_2_0, cancellationToken))
        {
            await source.CopyToAsync(target, cancellationToken);
        }

        await FinishAsync(target, destination, cancellationToken);
        Log.Info("Silero VAD model saved.");
    }

    /// <summary>
    /// Downloads <paramref name="uri"/> to <paramref name="destination"/>; <paramref name="progress"/> gets the bytes so far and
    /// the total. With a <paramref name="sha256"/>, a file that does not match it is thrown away.
    /// </summary>
    internal static async Task DownloadAsync(Uri uri, string destination, Action<long, long?>? progress, CancellationToken cancellationToken, string? sha256 = null)
    {
        await using var target = await OpenPartialAsync(destination, progress is null ? null : new WaitProgress(uri, progress), cancellationToken);
        if (target is null)
        {
            return; // the other Earshot downloaded it meanwhile
        }

        var start = Math.Max(0, target.Length - ResumeOverlap);
        var response = await RequestAsync(uri, start, cancellationToken);
        if (start > 0 && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            // What is on disk is not the beginning of this file: start over.
            response.Dispose();
            start = 0;
            response = await RequestAsync(uri, start, cancellationToken);
        }

        using (response)
        {
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.PartialContent || response.Content.Headers.ContentRange?.From != start)
            {
                start = 0; // the server sends the whole file
            }

            long? total = response.Content.Headers.ContentLength is { } length ? start + length : null;
            if (start > 0)
            {
                Log.Info($"Continuing the download of {Path.GetFileName(destination)} at {start / 1024 / 1024} MB.");
            }

            target.SetLength(start);
            target.Position = start;
            var (received, _) = await HashedDownload.ToStreamAsync(
                response, target, progress is null ? null : bytes => progress(start + bytes, total), cancellationToken);
            if (total is { } expected && start + received != expected)
            {
                throw new DownloadInterruptedException($"Download incomplete: {start + received} of {expected} bytes.");
            }
        }

        if (sha256 is not null)
        {
            await CheckAsync(target, sha256, cancellationToken);
        }

        await FinishAsync(target, destination, cancellationToken);
    }

    private static async Task<HttpResponseMessage> RequestAsync(Uri uri, long start, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (start > 0)
        {
            request.Headers.Range = new RangeHeaderValue(start, null);
        }

        return await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    /// <summary>
    /// Opens the ".partial" file of <paramref name="destination"/> for this process only, keeping what it holds. While
    /// another Earshot has it, waits; null when that one finished the file.
    /// </summary>
    private static async Task<FileStream?> OpenPartialAsync(string destination, WaitProgress? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var partial = destination + ".partial";
        for (var waited = false; ; waited = true)
        {
            try
            {
                // Deletion is shared so the finished file is renamed while still open: nobody can take it in between.
                var file = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20, useAsync: true);
                if (!waited || !File.Exists(destination))
                {
                    return file;
                }

                await file.DisposeAsync();
                SafeFile.Try(() => File.Delete(partial));
                return null;
            }
            catch (IOException ex) when (IsInUse(ex))
            {
                if (!waited)
                {
                    Log.Info($"{Path.GetFileName(destination)} is already being downloaded: waiting for it.");
                }
            }

            if (progress is not null)
            {
                await progress.ReportAsync(partial, cancellationToken);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    /// <summary>The whole file, what an earlier try left included.</summary>
    private static async Task CheckAsync(FileStream partial, string sha256, CancellationToken cancellationToken)
    {
        await partial.FlushAsync(cancellationToken);
        string actual;
        await using (var written = new FileStream(partial.Name, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, useAsync: true))
        {
            actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(written, cancellationToken));
        }

        if (!string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
        {
            partial.SetLength(0); // the next try starts over
            throw new InvalidDataException($"{Path.GetFileNameWithoutExtension(partial.Name)}: the download does not match the expected SHA-256 (got {actual}).");
        }
    }

    private static async Task FinishAsync(FileStream partial, string destination, CancellationToken cancellationToken)
    {
        await partial.FlushAsync(cancellationToken);
        File.Move(partial.Name, destination, overwrite: true);
    }

    /// <summary>Another process has the file open (ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION).</summary>
    private static bool IsInUse(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33;

    /// <summary>The progress of a file that another process is downloading: how big its ".partial" file already is.</summary>
    private sealed class WaitProgress(Uri uri, Action<long, long?> progress)
    {
        private bool _asked;
        private long? _total;

        public async Task ReportAsync(string partial, CancellationToken cancellationToken)
        {
            if (!_asked)
            {
                _asked = true;
                try
                {
                    using var response = await RequestAsync(uri, 0, cancellationToken);
                    _total = response.IsSuccessStatusCode ? response.Content.Headers.ContentLength : null;
                }
                catch (HttpRequestException)
                {
                    // Only the percentage is missing: the other process says if the download fails.
                }
            }

            // The folder listing can lag behind a file still open; opening it tells its real length.
            SafeFile.Try(() =>
            {
                using var file = new FileStream(partial, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                progress(file.Length, _total);
            });
        }
    }
}
