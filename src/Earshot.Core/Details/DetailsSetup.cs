using System.IO.Compression;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;

namespace Earshot.Core.Details;

/// <summary>Downloads llama.cpp and the language model for meeting details, checking each file's SHA-256.</summary>
public static class DetailsSetup
{
    private static readonly HttpClient Http = HashedDownload.CreateClient();

    /// <summary>Downloads whatever <see cref="DetailsCatalog.Missing"/> lists. <paramref name="progress"/> gets the file and 0 to 1.</summary>
    public static async Task DownloadMissingAsync(EarshotOptions options, IProgress<(LanguageModel File, double Value)>? progress, CancellationToken cancellationToken)
    {
        foreach (var file in DetailsCatalog.Missing(options))
        {
            var report = new Progress<double>(v => progress?.Report((file, v)));
            if (file == DetailsCatalog.Runtime)
            {
                await InstallRuntimeAsync(options.Model, report, cancellationToken);
            }
            else
            {
                await DownloadModelAsync(options.Model, file, report, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Downloads a language model to the models folder, through a ".partial" file: an interrupted download continues where
    /// it stopped, and the file is kept only when its SHA-256 matches.
    /// </summary>
    public static async Task DownloadModelAsync(ModelOptions model, LanguageModel language, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Log.Info($"Downloading {language.Name} from {language.Uri}.");
        var report = Report(language, progress);
        await ModelDownloader.DownloadAsync(language.Uri, DetailsCatalog.ModelPath(model, language), (received, _) => report(received), cancellationToken, language.Sha256);
        progress?.Report(1);
        Log.Info($"Language model {language.Name} saved.");
    }

    /// <summary>
    /// Downloads the llama.cpp build and keeps only what runs the server (llama-server.exe, its libraries and licenses)
    /// in its own folder of the models folder. Older builds are removed.
    /// </summary>
    public static async Task InstallRuntimeAsync(ModelOptions model, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var directory = DetailsCatalog.RuntimeDirectory(model);
        var staging = directory + ".partial";
        SafeFile.TryDeleteDirectory(staging);
        Directory.CreateDirectory(staging);
        try
        {
            var archive = Path.Combine(staging, "download.zip");
            await DownloadAsync(DetailsCatalog.Runtime, archive, progress, cancellationToken);
            using (var zip = ZipFile.OpenRead(archive))
            {
                foreach (var entry in zip.Entries.Where(e => Needed(e.FullName)))
                {
                    entry.ExtractToFile(Path.Combine(staging, entry.Name), overwrite: true);
                }
            }

            File.Delete(archive);
            if (!File.Exists(Path.Combine(staging, "llama-server.exe")))
            {
                throw new InvalidDataException("llama-server.exe is missing from the llama.cpp download.");
            }

            SafeFile.TryDeleteDirectory(directory);
            Directory.Move(staging, directory);
            Log.Info($"llama.cpp installed in {directory}.");
        }
        finally
        {
            SafeFile.TryDeleteDirectory(staging);
        }

        foreach (var old in Directory.EnumerateDirectories(Path.GetDirectoryName(directory)!, "llama.cpp-*"))
        {
            if (!Path.GetFileName(old).Equals(DetailsCatalog.RuntimeFolder, StringComparison.OrdinalIgnoreCase) && !old.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
            {
                SafeFile.TryDeleteDirectory(old);
            }
        }
    }

    /// <summary>Deletes a language model that is no longer wanted.</summary>
    public static void RemoveModel(ModelOptions model, LanguageModel language) => SafeFile.TryDelete(DetailsCatalog.ModelPath(model, language));

    /// <summary>Files of the llama.cpp archive the server needs: the server, its libraries (not those of the other tools), the licenses.</summary>
    internal static bool Needed(string entryName)
    {
        if (entryName.Contains('/') || entryName.Contains('\\'))
        {
            return false;
        }

        return entryName.Equals("llama-server.exe", StringComparison.OrdinalIgnoreCase) ||
               (entryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                (!entryName.EndsWith("-impl.dll", StringComparison.OrdinalIgnoreCase) || entryName.Equals("llama-server-impl.dll", StringComparison.OrdinalIgnoreCase))) ||
               entryName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task DownloadAsync(LanguageModel file, string destination, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        Log.Info($"Downloading {file.Name} from {file.Uri}.");
        using var response = await Http.GetAsync(file.Uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var (received, actual) = await HashedDownload.ToFileAsync(response, destination, FileMode.Create, Report(file, progress), cancellationToken);
        if (received != file.Size)
        {
            throw new DownloadInterruptedException($"{file.Name}: download incomplete ({received} of {file.Size} bytes).");
        }

        if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{file.Name}: the download does not match the expected SHA-256 (got {actual}).");
        }

        progress?.Report(1);
    }

    /// <summary>Bytes received to 0 to 1, in steps of half a percent.</summary>
    private static Action<long> Report(LanguageModel file, IProgress<double>? progress)
    {
        var reported = -1.0;
        return bytes =>
        {
            var value = Math.Min(1, (double)bytes / file.Size);
            if (value - reported >= 0.005)
            {
                reported = value;
                progress?.Report(value);
            }
        };
    }
}
