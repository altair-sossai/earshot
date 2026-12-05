using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Updates;

/// <summary>A newer release: the command line's executable and, when published, the app's (earshot-app.exe).</summary>
public sealed record UpdateInfo(Version Version, string Tag, Uri AssetUrl, Uri? ChecksumUrl, Uri ReleasePage, Uri? AppAssetUrl = null, Uri? AppChecksumUrl = null);

public enum InstallResult
{
    Installed,
    Unsupported,
    HashMismatch,
    Failed,
}

/// <summary>
/// Self-update from GitHub Releases. The release must contain <see cref="AssetName"/> (the
/// single-file executable) and optionally <see cref="ChecksumAssetName"/> ("&lt;sha256&gt;  file").
/// Installation renames the running executable to ".old" (allowed by Windows; ".old2"... when an
/// earlier ".old" still runs), moves the new one
/// into place and rolls back on any failure. When the Earshot app (earshot-app.exe) is installed next to the
/// command line, it is updated the same way from <see cref="AppAssetName"/> (best effort: a failure there
/// never undoes the command line's update; the app keeps working against the new recorder).
/// </summary>
public sealed class UpdateService
{
    public const string AssetName = "earshot-win-x64.exe";
    public const string ChecksumAssetName = AssetName + ".sha256";
    public const string AppAssetName = "earshot-app-win-x64.exe";
    public const string AppChecksumAssetName = AppAssetName + ".sha256";
    public const string AfterUpdateArgument = "--after-update";
    private const long MaxDownloadBytes = 512L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly string? _executablePath;

    public UpdateService(HttpClient? http = null, string? executablePath = null)
    {
        _http = http ?? CreateClient();
        _executablePath = executablePath ?? DetectSelfUpdatableExecutable();
    }

    /// <summary>Path of the running single-file executable, or null when running from source/dotnet.</summary>
    public string? ExecutablePath => _executablePath;

    public bool CanSelfUpdate => _executablePath is not null;

    /// <summary>The Earshot app installed next to the command line, updated with it; null when there is none.</summary>
    public string? AppPath => _executablePath is null ? null : Platform.Executables.FindApp(_executablePath);

    public async Task<UpdateInfo?> CheckAsync(string repository, bool includePrereleases, Version current, CancellationToken cancellationToken)
    {
        var url = includePrereleases
            ? $"https://api.github.com/repos/{repository}/releases?per_page=15"
            : $"https://api.github.com/repos/{repository}/releases/latest";

        using var response = await _http.GetAsync(url, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null; // no release published yet
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        List<GitHubRelease> releases;
        if (includePrereleases)
        {
            releases = await JsonSerializer.DeserializeAsync<List<GitHubRelease>>(stream, cancellationToken: cancellationToken) ?? [];
        }
        else
        {
            var latest = await JsonSerializer.DeserializeAsync<GitHubRelease>(stream, cancellationToken: cancellationToken);
            releases = latest is null ? [] : [latest];
        }

        return SelectUpdate(releases, current, includePrereleases);
    }

    internal static UpdateInfo? SelectUpdate(IEnumerable<GitHubRelease> releases, Version current, bool includePrereleases)
    {
        UpdateInfo? best = null;
        foreach (var release in releases)
        {
            if (release.Draft || (release.Prerelease && !includePrereleases) || !AppInfo.TryParseVersion(release.TagName, out var version))
            {
                continue;
            }

            var asset = release.Assets.FirstOrDefault(a => a.Name.Equals(AssetName, StringComparison.OrdinalIgnoreCase));
            if (asset is null || version <= current || (best is not null && version <= best.Version))
            {
                continue;
            }

            var checksum = Find(release, ChecksumAssetName);
            best = new UpdateInfo(version, release.TagName, new Uri(asset.DownloadUrl), checksum, new Uri(release.HtmlUrl),
                Find(release, AppAssetName), Find(release, AppChecksumAssetName));
        }

        return best;
    }

    private static Uri? Find(GitHubRelease release, string name) =>
        release.Assets.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } asset ? new Uri(asset.DownloadUrl) : null;

    /// <summary>
    /// Downloads the update next to the executable as "&lt;exe&gt;.new" and verifies its checksum; the app's
    /// new version too ("earshot-app.exe.new") when the app is installed and the release has it.
    /// </summary>
    public async Task<string> DownloadAsync(UpdateInfo update, Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        if (_executablePath is null)
        {
            throw new InvalidOperationException("Self-update is only supported for the published single-file executable.");
        }

        var target = await DownloadFileAsync(update.AssetUrl, update.ChecksumUrl, _executablePath + ".new", progress, cancellationToken);
        Log.Info($"Update {update.Tag} downloaded ({(update.ChecksumUrl is null ? "no checksum published" : "checksum verified")}).");

        if (AppPath is { } app)
        {
            if (update.AppAssetUrl is null)
            {
                Log.Warning($"Release {update.Tag} has no {AppAssetName}: the Earshot app keeps its current version.");
            }
            else
            {
                try
                {
                    await DownloadFileAsync(update.AppAssetUrl, update.AppChecksumUrl, app + ".new", null, cancellationToken);
                    Log.Info($"The Earshot app {update.Tag} downloaded.");
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
                {
                    Log.Error("Could not download the new version of the Earshot app; it keeps its current version.", ex);
                    DeleteQuietly(app + ".new");
                }
            }
        }

        return target;
    }

    private async Task<string> DownloadFileAsync(Uri asset, Uri? checksum, string target, Action<long, long?>? progress, CancellationToken cancellationToken)
    {
        if (asset.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Updates must be downloaded over HTTPS.");
        }

        DeleteQuietly(target);

        string? expectedHash = null;
        if (checksum is not null)
        {
            var checksumText = await _http.GetStringAsync(checksum, cancellationToken);
            expectedHash = ParseChecksum(checksumText);
        }

        using var response = await _http.GetAsync(asset, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        if (total > MaxDownloadBytes)
        {
            throw new InvalidOperationException("Update package is unexpectedly large.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
        {
            var buffer = new byte[1 << 20];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                received += read;
                if (received > MaxDownloadBytes)
                {
                    throw new InvalidOperationException("Update package is unexpectedly large.");
                }

                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                progress?.Invoke(received, total);
            }
        }

        var actualHash = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (expectedHash is not null && !actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            DeleteQuietly(target);
            throw new InvalidDataException("Downloaded update does not match its published SHA-256 checksum.");
        }

        return target;
    }

    /// <summary>Swaps the running executable with <paramref name="newExecutable"/>.</summary>
    public InstallResult Install(string newExecutable)
    {
        if (_executablePath is null)
        {
            return InstallResult.Unsupported;
        }

        var exe = _executablePath;
        try
        {
            if (new FileInfo(exe).LinkTarget is not null || new FileInfo(newExecutable).LinkTarget is not null)
            {
                return InstallResult.Failed;
            }

            WaitUntilReadable(newExecutable); // antivirus scanners may hold the fresh file briefly
            var old = FreeOldPath(exe);
            File.Move(exe, old);
            try
            {
                File.Move(newExecutable, exe);
            }
            catch
            {
                File.Move(old, exe);
                throw;
            }

            Log.Info("Update installed; restart required.");
            InstallApp();
            return InstallResult.Installed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not install the update.", ex);
            DeleteQuietly(newExecutable);
            return InstallResult.Failed;
        }
    }

    /// <summary>
    /// Puts the downloaded app ("earshot-app.exe.new") in place. An open app window keeps running the old
    /// version and reopens itself as the new one when it sees the newer recorder.
    /// </summary>
    private void InstallApp()
    {
        if (AppPath is not { } app || !File.Exists(app + ".new"))
        {
            return;
        }

        var fresh = app + ".new";
        try
        {
            if (new FileInfo(app).LinkTarget is not null || new FileInfo(fresh).LinkTarget is not null)
            {
                DeleteQuietly(fresh);
                return;
            }

            WaitUntilReadable(fresh);
            var old = FreeOldPath(app);
            File.Move(app, old);
            try
            {
                File.Move(fresh, app);
            }
            catch
            {
                File.Move(old, app);
                throw;
            }

            Log.Info("The Earshot app was updated.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not update the Earshot app; it keeps its current version.", ex);
            DeleteQuietly(fresh);
        }
    }

    /// <summary>
    /// Starts the (new) executable with the same arguments and tells it to clean up after this process.
    /// With <paramref name="hiddenEnvironment"/> the new process starts without a window (background mode)
    /// and receives those environment variables.
    /// </summary>
    public void Restart(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? hiddenEnvironment = null)
    {
        if (_executablePath is null)
        {
            return;
        }

        var info = new ProcessStartInfo(_executablePath)
        {
            UseShellExecute = hiddenEnvironment is null,
            CreateNoWindow = hiddenEnvironment is not null,
            WorkingDirectory = Path.GetDirectoryName(_executablePath),
        };
        foreach (var (key, value) in hiddenEnvironment ?? new Dictionary<string, string>())
        {
            info.Environment[key] = value;
        }

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.ArgumentList.Add(AfterUpdateArgument);
        info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Process.Start(info);
    }

    /// <summary>Called by the new process: waits for the old one to exit and removes leftovers.</summary>
    public void CleanUpAfterUpdate(int? previousProcessId)
    {
        if (previousProcessId is { } pid && pid > 0 && pid != Environment.ProcessId)
        {
            try
            {
                using var previous = Process.GetProcessById(pid);
                previous.WaitForExit(TimeSpan.FromSeconds(15));
            }
            catch (ArgumentException)
            {
                // already gone
            }
            catch (InvalidOperationException)
            {
            }
        }

        if (_executablePath is not null)
        {
            DeleteOldVersions(_executablePath);
            DeleteQuietly(_executablePath + ".new");
        }

        if (AppPath is { } app)
        {
            DeleteOldVersions(app); // the one an open window still runs stays until it reopens
            DeleteQuietly(app + ".new");
        }
    }

    /// <summary>Removes the previous executable left by an update (safe to call on every start).</summary>
    public void CleanUpOldVersion()
    {
        if (_executablePath is not null)
        {
            DeleteOldVersions(_executablePath);
        }
    }

    internal static string? ParseChecksum(string text)
    {
        var token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token is { Length: 64 } && token.All(Uri.IsHexDigit) ? token.ToLowerInvariant() : null;
    }

    private static string? DetectSelfUpdatableExecutable()
    {
        var path = Environment.ProcessPath;
        if (path is null || !Path.GetFileNameWithoutExtension(path).Equals("earshot", StringComparison.OrdinalIgnoreCase))
        {
            return null; // e.g. dotnet.exe when running from source
        }

        // A framework-dependent build has earshot.dll next to the exe; only single-file builds self-update.
        return File.Exists(Path.ChangeExtension(path, ".dll")) ? null : path;
    }

    /// <summary>
    /// A free name for the executable being replaced: ".old", or ".old2", ".old3"... when an earlier
    /// ".old" is still the image of a running process (updated twice without a restart), which
    /// Windows lets nobody delete.
    /// </summary>
    private static string FreeOldPath(string exe)
    {
        for (var i = 1; ; i++)
        {
            var candidate = exe + ".old" + (i == 1 ? "" : i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            DeleteQuietly(candidate);
            if (!File.Exists(candidate) || i >= 50)
            {
                return candidate;
            }
        }
    }

    /// <summary>Deletes ".old", ".old2"... (those still in use by a running process stay for the next start).</summary>
    private static void DeleteOldVersions(string exe)
    {
        var directory = Path.GetDirectoryName(exe)!;
        var prefix = Path.GetFileName(exe) + ".old";
        foreach (var path in Directory.EnumerateFiles(directory, prefix + "*"))
        {
            var suffix = Path.GetFileName(path)[prefix.Length..];
            if (suffix.Length == 0 || suffix.All(char.IsAsciiDigit))
            {
                DeleteQuietly(path);
            }
        }
    }

    private static void WaitUntilReadable(string path)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(1000);
            }
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromMinutes(10),
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Earshot", AppInfo.Version));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}

internal sealed class GitHubRelease
{
    [JsonPropertyName("tag_name")]
    public string TagName { get; set; } = "";

    [JsonPropertyName("html_url")]
    public string HtmlUrl { get; set; } = "";

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("assets")]
    public List<GitHubAsset> Assets { get; set; } = [];
}

internal sealed class GitHubAsset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("browser_download_url")]
    public string DownloadUrl { get; set; } = "";
}
