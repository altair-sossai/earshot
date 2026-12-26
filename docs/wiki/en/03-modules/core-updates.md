# Updates

[← Retention](core-retention.md) · [Modules](README.md) · [Home](../README.md) · Next: [Shared helpers →](core-shared.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

Folder: [`src/Earshot.Core/Updates/`](../../../../src/Earshot.Core/Updates/)

```
Updates/
└── UpdateService.cs   ← UpdateInfo, InstallResult, UpdateService, GitHubRelease, GitHubAsset:
                         ask GitHub, pick a newer release, download + SHA-256, swap the exe, restart, clean up

src/Earshot.Core/
└── HashedDownload.cs  ← the shared download loop: 1 MB at a time, SHA-256 on the fly, size limit
```

Pieces outside the folder that take part in the same feature:

| Piece | Where | Role |
|---|---|---|
| `UpdateCommand` | [`src/Earshot.Cli/Commands/UpdateCommand.cs`](../../../../src/Earshot.Cli/Commands/UpdateCommand.cs) | `earshot update [--check]`: check, download with a progress bar, install now |
| `RunCommand.UpdateLoopAsync` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Automatic updates in the recorder: check every N hours, install only when idle |
| `RestartRequest` | [`src/Earshot.Cli/Infrastructure/RestartRequest.cs`](../../../../src/Earshot.Cli/Infrastructure/RestartRequest.cs) | "Install this file and restart after shutdown", set by the loop, read by `Program.cs` |
| `AfterUpdate` | [`src/Earshot.Cli/Infrastructure/AfterUpdate.cs`](../../../../src/Earshot.Cli/Infrastructure/AfterUpdate.cs) | Strips `--after-update <pid>` from the new process's arguments |
| `Program.cs` (top and bottom) | [`src/Earshot.Cli/Program.cs`](../../../../src/Earshot.Cli/Program.cs) | Cleans up at start; installs and restarts at the end |
| `AppUpdater` | [`src/Earshot.App/Services/AppUpdater.cs`](../../../../src/Earshot.App/Services/AppUpdater.cs) | The app's *Check for updates*; notices that it is older than the file on disk |
| `MainViewModel.CheckUpdates`, `Refresh` | [`src/Earshot.App/ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs) | The button, the confirmation, restarting the recorder, reopening the window |
| `Executables.InstalledPath`, `FindApp` | [`src/Earshot.Core/Platform/Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs) | Names of the two programs, and of a program running from its `.old` file |
| `release.yml` | [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Publishes the assets and their `.sha256` files that this module downloads |
| Tests | [`tests/Earshot.Tests/Updates/`](../../../../tests/Earshot.Tests/Updates/) | `UpdateServiceTests`, `AfterUpdateTests`, `HashedDownloadTests` |

## What it is for

> 📖 **From scratch:** [Semantic versioning](../08-concepts/semantic-versioning.md),
> [Cryptographic hash](../08-concepts/cryptographic-hash.md),
> [HTTP and loopback servers](../08-concepts/http-and-loopback-servers.md) and
> [Process and thread](../08-concepts/process-and-thread.md).

Earshot is two single-file executables copied into a folder (`%LOCALAPPDATA%\Programs\Earshot` with the
installer). It updates itself from **GitHub Releases**, without an installer and without administrator
rights. That raises four problems:

1. **Is there a newer version?** Ask the GitHub REST API for the latest release, read its tag (`v0.1.35`) as a
   version number, compare with ours.
2. **Is the download the real file?** Download over HTTPS only, and compare its SHA-256 with the `.sha256` file
   published next to it. A different hash = refuse.
3. **How do you replace a running `.exe`?** Windows will not let you delete or overwrite a file that is the
   image of a running process, but it *will* let you rename it. So: rename `earshot.exe` to `earshot.exe.old`,
   move the new file to `earshot.exe`, start it, and let it delete the `.old` file when the old process is gone.
4. **When is it safe?** Never in the middle of a meeting. The automatic update downloads early but waits until
   nothing is being recorded or transcribed before it restarts.

And one more since the app exists: `earshot-app.exe` next to `earshot.exe` must be updated *with* it, and an
open app window must notice and reopen itself as the new version.

```mermaid
sequenceDiagram
    participant L as UpdateLoopAsync (recorder v1)
    participant G as api.github.com
    participant S as UpdateService
    participant P as Program.cs (v1, after shutdown)
    participant N as earshot.exe v2
    L->>L: wait 1 minute after start
    L->>S: CheckAsync(repo, prereleases, 1.x)
    S->>G: GET /repos/owner/name/releases/latest
    G-->>S: tag, assets
    S-->>L: UpdateInfo(v2, asset + .sha256 URLs)
    L->>S: DownloadAsync → earshot.exe.new (+ earshot-app.exe.new)
    S->>S: hash while downloading, compare with .sha256
    loop while engine.IsBusy
        L->>L: wait 10 s
    end
    L->>L: RestartRequest.Pending = file, then cancel everything
    P->>P: EngineControl.Release() (lock freed)
    P->>S: Install(earshot.exe.new)
    S->>S: earshot.exe → .old, .new → earshot.exe (same for the app)
    P->>N: Restart: same arguments + --after-update <pid v1>
    N->>N: AfterUpdate.Strip, CleanUpAfterUpdate(pid)
    N->>N: wait for v1 to exit, delete .old files
```

## The release side (what this module expects)

`release.yml` publishes, for every tag `vMAJOR.MINOR.PATCH` (optionally with a `-suffix`, which makes it a
prerelease):

| Asset | Content |
|---|---|
| `earshot-win-x64.exe` | the command line (`UpdateService.AssetName`) |
| `earshot-win-x64.exe.sha256` | `<64 lowercase hex>  earshot-win-x64.exe` (`ChecksumAssetName`) |
| `earshot-app-win-x64.exe` | the app (`AppAssetName`) |
| `earshot-app-win-x64.exe.sha256` | its checksum (`AppChecksumAssetName`) |
| `earshot-setup.exe` (+ `.sha256`) | the installer; not used by self-update |

The checksum line is written by PowerShell in the release job:
`"$hash  earshot-win-x64.exe" | Set-Content -NoNewline -Encoding ascii ...`, the same layout as the Unix
`sha256sum` tool (hash, two spaces, file name). See [CI and release](../05-operations/02-ci-and-release.md).

## UpdateInfo and InstallResult

```csharp
public sealed record UpdateInfo(Version Version, string Tag, Uri AssetUrl, Uri? ChecksumUrl, Uri ReleasePage, Uri? AppAssetUrl = null, Uri? AppChecksumUrl = null);

public enum InstallResult
{
    Installed,
    Unsupported,
    HashMismatch,
    Failed,
}
```

`UpdateInfo` is "a newer release": its parsed version, the tag text, where to download the CLI and (optional)
its checksum, the release's web page, and (optional) the app and its checksum.

`InstallResult` is what `Install` returns. `HashMismatch` is declared but **never returned**: a bad hash is
detected earlier, in `DownloadAsync`, which throws `InvalidDataException`. (In the findings: dead value.)

## UpdateService

File: [`UpdateService.cs`](../../../../src/Earshot.Core/Updates/UpdateService.cs)

### Construction

```csharp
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

public string? ExecutablePath => _executablePath;
public bool CanSelfUpdate => _executablePath is not null;
public string? AppPath => _executablePath is null ? null : Platform.Executables.FindApp(_executablePath);
```

Both parameters exist for tests: a fake `HttpMessageHandler` and a temporary `earshot.exe`. In production,
`DetectSelfUpdatableExecutable` decides whether this process can update itself:

```csharp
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
```

- Under `dotnet run`, the process is `dotnet.exe`: no self-update.
- A normal `dotnet build` output has `earshot.exe` **and** `earshot.dll` (the exe is a small launcher for the
  dll). Replacing only the exe would break it, so: no self-update. Only the published single-file
  `earshot.exe` (everything inside one file; see [.NET publishing](../02-fundamentals/06-dotnet-publishing.md))
  qualifies.
- The file must be called `earshot.exe`. The README tells people who download the raw asset to "save them as
  `earshot.exe` and `earshot-app.exe`"; a file left as `earshot-win-x64.exe` cannot update itself.

`AppPath` is `earshot-app.exe` in the same folder, when it exists: "the Earshot app installed next to the
command line, updated with it".

The default `HttpClient`:

```csharp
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
```

- `AllowAutoRedirect`: GitHub's `browser_download_url` answers with a redirect to its storage host.
- `PooledConnectionLifetime = 5 min`: a long-lived client re-resolves DNS now and then (a classic `HttpClient`
  pitfall for clients kept for hours, like the recorder's loop).
- `Timeout = 10 min`: covers a slow download of a ~100 MB file.
- `User-Agent: Earshot/<version>`: the GitHub API **rejects requests without a User-Agent**.
- `Accept: application/vnd.github+json`: the media type GitHub's REST API documents.

### `CheckAsync` — asking GitHub

```csharp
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
```

| Setting | Endpoint | What GitHub returns |
|---|---|---|
| `Updates.IncludePrereleases = false` (default) | `GET /repos/{owner}/{repo}/releases/latest` | One release: the most recent one that is neither a draft nor a prerelease |
| `true` | `GET /repos/{owner}/{repo}/releases?per_page=15` | The 15 most recent releases, prereleases included |

`404 Not Found` means "no (eligible) release yet" and is not an error. Any other failure
(`403` rate limit, `5xx`, no network) throws `HttpRequestException` from `EnsureSuccessStatusCode`; callers log
it or show it. Unauthenticated calls to the GitHub API are limited per IP address; one call every 6 hours is far
below any limit.

Only five JSON fields are read, through two small `internal` classes:

```csharp
internal sealed class GitHubRelease
{
    [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
    [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = "";
    [JsonPropertyName("draft")] public bool Draft { get; set; }
    [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
    [JsonPropertyName("assets")] public List<GitHubAsset> Assets { get; set; } = [];
}

internal sealed class GitHubAsset
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("browser_download_url")] public string DownloadUrl { get; set; } = "";
}
```

(Shown here with attributes on one line; in the file each attribute is on its own line.)

### `SelectUpdate` — picking the release

```csharp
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
```

A release is a candidate only if:

1. it is not a draft;
2. it is not a prerelease, unless prereleases were asked for;
3. its tag parses as a version (`AppInfo.TryParseVersion`: `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abc`; `garbage`
   does not);
4. it has the `earshot-win-x64.exe` asset (a release still being uploaded, or a broken one, is skipped);
5. its version is **strictly greater** than ours, and greater than the best found so far.

The newest candidate wins, whatever order GitHub lists them in. The app asset is optional and so are
the checksums at this point (`Find` returns `null` when absent): the download refuses a file without one. Test `Picks_the_newest_eligible_release` feeds six releases: a normal one,
a prerelease, a newer normal one, a draft, one without the asset and one with a garbage tag, and expects the
newer normal one (`1.1.0`).

The comparison is `System.Version` comparison, and `TryParseVersion` **drops** the prerelease suffix:
`1.2.3-beta.1` and `1.2.3` both become `1.2.3`. See [Semantic versioning](../08-concepts/semantic-versioning.md)
for what that means (in short: a user on `1.2.3-beta.1` with prereleases on would not be offered `1.2.3`, which
is "equal"). With the default (prereleases off) a stable user never sees a prerelease at all.

### `DownloadAsync` — the CLI and, best effort, the app

```csharp
public async Task<string> DownloadAsync(UpdateInfo update, Action<long, long?>? progress, CancellationToken cancellationToken)
{
    if (_executablePath is null)
    {
        throw new InvalidOperationException("Self-update is only supported for the published single-file executable.");
    }

    var target = await DownloadFileAsync(update.AssetUrl, update.ChecksumUrl, _executablePath + ".new", progress, cancellationToken);
    Log.Info($"Update {update.Tag} downloaded (checksum verified).");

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
                SafeFile.TryDelete(app + ".new");
            }
        }
    }

    return target;
}
```

1. The new CLI is saved **next to the running one** as `earshot.exe.new`. Same folder means same volume, so the
   later rename is an instant, atomic `File.Move`, not a copy.
2. A failure here throws: no update.
3. The app is downloaded only if it is installed next to the CLI (test
   `Without_the_app_installed_only_the_command_line_is_downloaded` checks that no app request is even sent).
4. An app failure is **logged and swallowed**: the CLI update goes ahead and the app keeps its version. Commit
   `5e3d116`: "A failed app download never blocks the command line's update." The app works with a newer
   recorder (test `A_bad_app_download_never_blocks_the_command_line_update`).

`DownloadFileAsync` does the careful part:

```csharp
private async Task<string> DownloadFileAsync(Uri asset, Uri? checksum, string target, Action<long, long?>? progress, CancellationToken cancellationToken)
{
    if (asset.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Updates must be downloaded over HTTPS.");
    }

    SafeFile.TryDelete(target);

    // A checksum that is missing or cannot be read is a failed check, never a skipped one.
    if (checksum is null)
    {
        throw new InvalidDataException("The release does not publish the update's SHA-256 checksum.");
    }

    if (checksum.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Update checksums must be downloaded over HTTPS.");
    }

    var checksumText = await _http.GetStringAsync(checksum, cancellationToken);
    var expectedHash = ParseChecksum(checksumText)
        ?? throw new InvalidDataException("The update's published SHA-256 checksum could not be read.");

    using var response = await _http.GetAsync(asset, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    response.EnsureSuccessStatusCode();
    var total = response.Content.Headers.ContentLength;
    if (total > MaxDownloadBytes)
    {
        throw new InvalidOperationException("Update package is unexpectedly large.");
    }

    var (_, actualHash) = await HashedDownload.ToFileAsync(
        response,
        target,
        FileMode.CreateNew,
        progress is null ? null : bytes => progress(bytes, total),
        cancellationToken,
        MaxDownloadBytes,
        () => new InvalidOperationException("Update package is unexpectedly large."));
    if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
    {
        SafeFile.TryDelete(target);
        throw new InvalidDataException("Downloaded update does not match its published SHA-256 checksum.");
    }

    return target;
}
```

Line by line:

1. **HTTPS only**, for the asset and for the checksum. A checksum fetched over plain HTTP could be replaced by
   anyone on the network path together with the file, which would make the check worthless (test
   `Rejects_a_checksum_that_is_not_fetched_over_https`).
2. Delete a leftover `.new` from an interrupted attempt.
3. **Checksum first.** Fetch the small `.sha256` file and parse it *before* downloading 100 MB. Commit
   `babb5a0` ("a published checksum that cannot be read, or is not served over HTTPS, stops the update instead
   of skipping the check") made an unreadable checksum fatal: before it, a rate-limit HTML page served in
   place of the checksum would have quietly disabled verification. Test
   `Rejects_a_download_whose_published_checksum_cannot_be_read` covers `not a hash`, an empty file and
   `<html>Rate limit exceeded</html>`.
4. `HttpCompletionOption.ResponseHeadersRead`: return as soon as the headers arrive, so the body can be
   streamed instead of buffered in memory.
5. **Size limit, twice.** If the server announces more than 512 MB (`Content-Length`), stop now. If it does not
   announce a size, or lies, `HashedDownload` stops at 512 MB while reading.
6. Download with `FileMode.CreateNew`: fail if the file exists (it was just deleted; if it is back, something
   else is writing it). Test `A_file_that_must_be_new_is_never_overwritten`.
7. Compare hashes ignoring case; on mismatch, delete the file and throw. Nothing was replaced yet: the running
   program is untouched (test `Rejects_a_download_whose_checksum_does_not_match`).

> ⚠️ **Watch out.** When a release has **no** `.sha256` asset, `checksum` is `null` and nothing is downloaded:
> the update is refused, like one with an unreadable checksum (test
> `Rejects_a_release_without_a_checksum_before_downloading_it`). Until `v0.1.46` it was installed without
> verification. Every release built by `release.yml` publishes the checksums, so this only matters for a
> hand-made release: publish the `.sha256` files with it.

`ParseChecksum` accepts `sha256sum` output:

```csharp
internal static string? ParseChecksum(string text)
{
    var token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    return token is { Length: 64 } && token.All(Uri.IsHexDigit) ? token.ToLowerInvariant() : null;
}
```

Split on any whitespace (`null` separators), take the first word, accept it only if it is exactly 64 hex
digits (256 bits), and lowercase it.

> 💡 **Analogy.** The `.sha256` file is the weight printed on a sealed package. If the package you receive
> weighs differently, something was added or removed on the way. Where it stops working: the printed label
> comes from the same shop as the package. If someone took over the shop (the GitHub release itself), they
> print a matching label. The hash protects against corruption and tampering *in transit*; it does not prove
> *who* built the file. That is the job of [code signing](../08-concepts/code-signing.md).

### `Install` and `Swap` — replacing a running executable

<a id="swap"></a>

```csharp
public InstallResult Install(string newExecutable)
{
    if (_executablePath is null)
    {
        return InstallResult.Unsupported;
    }

    var exe = _executablePath;
    try
    {
        if (!Swap(exe, newExecutable))
        {
            return InstallResult.Failed;
        }

        Log.Info("Update installed; restart required.");
        InstallApp();
        return InstallResult.Installed;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Log.Error("Could not install the update.", ex);
        SafeFile.TryDelete(newExecutable);
        return InstallResult.Failed;
    }
}
```

The CLI first; if that worked, the app (`InstallApp`). The CLI's result is what is returned: the app is best
effort. Commit `640452d` ("the command line and the app are put in place by one swap that rolls back") gave
both the same `Swap`:

```csharp
private static bool Swap(string current, string fresh)
{
    if (new FileInfo(current).LinkTarget is not null || new FileInfo(fresh).LinkTarget is not null)
    {
        return false;
    }

    WaitUntilReadable(fresh); // antivirus scanners may hold the fresh file briefly
    var old = FreeOldPath(current);
    File.Move(current, old);
    try
    {
        File.Move(fresh, current);
    }
    catch
    {
        File.Move(old, current);
        throw;
    }

    return true;
}
```

1. **Refuse links.** If either file is a symbolic link (or junction), do nothing. Renaming a link moves the
   link, not its target; and following a planted link could make the updater overwrite a file elsewhere.
2. **Wait for the antivirus.** A freshly downloaded `.exe` is often opened exclusively by a real-time scanner
   for a moment. `WaitUntilReadable` tries to open it with `FileShare.None` up to 5 times, 1 second apart, and
   then proceeds anyway (the move will fail if it is still locked, and the rollback handles it).
3. **Pick a free `.old` name** (below).
4. **Rename the running exe away.** Windows forbids deleting or overwriting the image of a running process
   (the file is mapped into memory), but renaming within the same volume is allowed: the process keeps running
   from the same file under its new name.
5. **Move the new file into place.** If that fails, **roll back**: rename `.old` back, and rethrow. The
   installed program is never left missing (test
   `An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated`, where an "antivirus
   scan that never ends" holds the app's `.new` file).

```csharp
private static string FreeOldPath(string exe)
{
    for (var i = 1; ; i++)
    {
        var candidate = exe + ".old" + (i == 1 ? "" : i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        SafeFile.TryDelete(candidate);
        if (!File.Exists(candidate) || i >= 50)
        {
            return candidate;
        }
    }
}
```

Commit `46248a5`, "Let a second update install while the previous ".old" is still running", tells why this
loop exists:

> Installing renames earshot.exe to earshot.exe.old. If the app had already been updated once without a
> restart, that ".old" is the image of the running process, Windows refuses to delete it, and the next install
> failed with "Cannot create a file when that file already exists" [...]. The replaced executable now goes to
> ".old2", ".old3"... when ".old" is locked, and start-up cleanup removes every ".old<n>" it can.

Try `.old`: delete it if possible; if it is gone, use it. If it is locked (a running image), try `.old2`, and
so on. After 50 tries it returns `.old50` even if it exists, and the `File.Move` will fail and be reported:
a safety stop instead of an endless loop. Test
`A_second_update_without_restart_works_while_the_previous_old_file_is_in_use` simulates the running image with
an open `FileStream`.

`InstallApp` repeats the swap for `earshot-app.exe` when `earshot-app.exe.new` exists, logging and deleting the
`.new` file on any failure. An open app window keeps running from `earshot-app.exe.old`; the class comment
says it "reopens itself as the new one when it sees the newer recorder" (see [The app](#3-from-the-app)).

### `Restart` and the `--after-update` handshake

```csharp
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
```

- `_executablePath` is `...\earshot.exe`, which **now is the new version**.
- Two modes. The background recorder passes `hiddenEnvironment = { EARSHOT_BACKGROUND = "1" }`: no shell, no
  window, and the variable that tells `RunCommand` "you are the invisible recorder". A console recorder passes
  `null`: started through the shell, so it gets a console window of its own.
- The same arguments as before (e.g. `run --background`), plus `--after-update <our pid>`.

On the other side, the very first lines of `Program.cs`:

```csharp
// "--after-update <pid>" is appended by the previous version after a self-update.
var arguments = AfterUpdate.Strip(args, out var previousProcessId);
if (previousProcessId is not null)
{
    new UpdateService().CleanUpAfterUpdate(previousProcessId);
    Log.Info($"Updated to {AppInfo.Version}.");
}
else
{
    new UpdateService().CleanUpOldVersion();
}
```

`AfterUpdate.Strip` removes the marker so Spectre.Console never sees an option it does not know (it parses
strictly since commit `95406e0`):

```csharp
public static string[] Strip(string[] args, out int? previousProcessId)
{
    previousProcessId = null;
    var result = new List<string>(args.Length);
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] != UpdateService.AfterUpdateArgument)
        {
            result.Add(args[i]);
            continue;
        }

        previousProcessId = 0;
        if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
        {
            previousProcessId = pid;
            i++;
        }
    }

    return [.. result];
}
```

`null` = no marker; `0` = marker without a valid pid; otherwise the pid. Then:

```csharp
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
        SafeFile.TryDelete(_executablePath + ".new");
    }

    if (AppPath is { } app)
    {
        DeleteOldVersions(app); // the one an open window still runs stays until it reopens
        SafeFile.TryDelete(app + ".new");
    }
}
```

1. Wait up to 15 s for the old process to exit: while it runs, its image (`earshot.exe.old`) cannot be deleted.
   `GetProcessById` throws `ArgumentException` when the process is already gone.
2. Delete every `.old`/`.oldN` that can be deleted, and any leftover `.new`.
3. Same for the app, except that an `.old` still used by an open app window stays (it is locked) until the
   next clean-up.

`CleanUpOldVersion` (every normal start, of both the CLI and the app) only runs `DeleteOldVersions` for the
running executable. It deliberately leaves `.new` alone: a download may be in progress in the recorder (test
`Startup_cleanup_removes_only_the_previous_version`).

```csharp
private static void DeleteOldVersions(string exe)
{
    var directory = Path.GetDirectoryName(exe)!;
    var prefix = Path.GetFileName(exe) + ".old";
    foreach (var path in Directory.EnumerateFiles(directory, prefix + "*"))
    {
        var suffix = Path.GetFileName(path)[prefix.Length..];
        if (suffix.Length == 0 || suffix.All(char.IsAsciiDigit))
        {
            SafeFile.TryDelete(path);
        }
    }
}
```

`earshot.exe.old`, `.old2`, `.old3` are deleted; `earshot.exe.older` (not ours) is not. Locked ones are skipped
silently by `SafeFile.TryDelete` and retried on the next start.

## The three ways an update happens

### 1. Automatically, in the recorder

`RunCommand.UpdateLoopAsync` runs next to the engine in the recorder process:

```csharp
private static async Task UpdateLoopAsync(EarshotOptions options, RecordingEngine engine, Action<string?> publish, CancellationTokenSource cts)
{
    var updater = new UpdateService();
    if (!options.Updates.AutoCheck || !updater.CanSelfUpdate || AppInfo.ParsedVersion is not { } current)
    {
        return;
    }

    try
    {
        await Task.Delay(FirstUpdateCheckDelay, cts.Token);
        while (!cts.IsCancellationRequested)
        {
            try
            {
                var update = await updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cts.Token);
                publish(options.Updates.AutoInstall ? null : update?.Version.ToString());
                if (update is not null)
                {
                    Log.Info($"Version {update.Version} is available.");
                    if (options.Updates.AutoInstall)
                    {
                        var file = await updater.DownloadAsync(update, null, cts.Token);
                        while (engine.IsBusy)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(10), cts.Token);
                        }

                        Log.Info($"Restarting to install {update.Version}.");
                        RestartRequest.Pending = new RestartRequest(file);
                        await cts.CancelAsync();
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
            {
                Log.Warning($"Update check failed: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromHours(options.Updates.CheckIntervalHours), cts.Token);
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

- Nothing at all if `AutoCheck` is off, if the build cannot self-update, or if our own version cannot be parsed.
- **First check 1 minute after start** (`FirstUpdateCheckDelay`), not at once: start-up (logon) is busy enough.
- **Automatic install off: only tell.** `publish` hands the version to `StatusSnapshot.AvailableUpdate`, and the app shows
  a banner with an *Update* button (the same as *Check for updates*). With automatic install on, `publish` gets null.
- **Download first, wait second.** The download happens as soon as an update is found, even during a meeting
  (it only uses the network and disk). The *restart* waits until `engine.IsBusy` is false, checked every 10 s.
- `RecordingEngine.IsBusy` is true "while a meeting is being recorded or sessions wait for / undergo
  transcription" (in `Continuous` mode, recording chunks do not count, otherwise that mode would never update;
  the interrupted chunk is resumed after the restart).
- Then: set the static `RestartRequest.Pending` and cancel the whole recorder. Everything shuts down normally
  (recordings finalized, tray icon removed). `UpdateLoopAsync` cannot restart the process itself: the lock and
  the tray icon must be released first.
- Any failure is a warning; the loop sleeps `CheckIntervalHours` and tries again.

Because the loop reads `options.Updates` and that section is never swapped by live reload, every `Updates.*`
setting is restart-only (see [Configuration](core-configuration.md#liveconfig)).

```csharp
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
```

After `app.RunAsync` returns and `EngineControl.Release()` has freed the lock, `Program.cs` acts on it:

```csharp
if (RestartRequest.Pending is { } restart)
{
    var updater = new UpdateService();
    if (restart.NewExecutable is not null)
    {
        Log.Info($"Update install result: {updater.Install(restart.NewExecutable)}.");
    }

    updater.Restart(arguments, BackgroundMode.IsBackgroundProcess
        ? new Dictionary<string, string> { [BackgroundMode.Variable] = "1" }
        : null);
}
```

The install happens **after** the recorder stopped and **before** the new process starts. Note that the restart
happens even when `Install` failed: then the *old* version starts again (it is still `earshot.exe`), which keeps
Earshot recording; the failure is in the log.

### 2. `earshot update`

`UpdateCommand` does the same steps interactively: print the current version, check (with a spinner), print the
new version and its release page, stop there with `--check`, refuse politely if `CanSelfUpdate` is false
("running from source"), download with a progress bar (`task.MaxValue = total` once the size is known), and
`Install`. It does **not** wait for idle and does **not** restart anything: it only swaps the files, which is
safe even while the recorder runs (the recorder keeps running from `earshot.exe.old`). It ends with "A running
'earshot run' switches to it on its next restart."

### 3. From the app

`AppUpdater` is a static class in the app:

```csharp
internal static readonly (DateTime Written, long Length)? StartedFrom = Stamp();

public static Task<UpdateInfo?> CheckAsync(string cli, UpdateOptions updates) =>
    new UpdateService(executablePath: cli).CheckAsync(
        updates.Repository, updates.IncludePrereleases, AppInfo.ParsedVersion ?? new Version(0, 0), CancellationToken.None);

public static Task<bool> InstallAsync(EngineClient engine) => Task.Run(() => engine.RunCli("update"));
```

- **Check** in-process, using Core's `UpdateService` (the app's version is compared; app and CLI share a version
  number since they are released together).
- **Install** by running `earshot update` hidden and waiting (at most 10 minutes, in `EngineClient.RunCli`). The
  app never replaces files itself: the CLI knows how to replace both programs. Commit `e6dd80a`: "updating from
  the window goes through AppUpdater, the command line runs through EngineClient".

`MainViewModel.CheckUpdates` then decides about the recorder: if it runs and is **not busy**
(`EngineClient.IsBusy`: recording, transcribing, or a queue), restart it now (`Engine.Restart` = stop + start);
if it is busy, show "update later": it will pick up the new version at its next restart. Finally it raises
`RestartAppRequested`, and the window reopens from the installed path.

The window also detects updates made by *someone else* (the recorder's own auto-update):

```csharp
internal static bool AppOnDiskIsNewer(string recorderVersion) =>
    AppInfo.TryParseVersion(recorderVersion, out var recorder) &&
    AppInfo.ParsedVersion is { } mine &&
    recorder > mine &&
    StartedFrom is { } started &&
    Stamp() is { } now &&
    now != started;

private static (DateTime Written, long Length)? Stamp()
{
    try
    {
        var file = Environment.ProcessPath is { } running ? new FileInfo(Executables.InstalledPath(running)) : null;
        return file is { Exists: true } ? (file.LastWriteTimeUtc, file.Length) : null;
    }
    catch (IOException)
    {
        return null;
    }
}
```

The recorder publishes its version in its status file. When it is newer than this window, the window reopens
only if the app file on disk **changed** since the window started (other write time or size). The comment
explains why a stamp and not a version: "Its version cannot be read from here: Windows answers with the version
of the image this window runs, even once an update replaced the file; a different file is enough."
`MainViewModel` reads `AppUpdater.StartedFrom` in its constructor ("read the app file's stamp now, before any
update can replace it"). If the recorder was updated but the app was not (no app asset, failed download), the
stamp is unchanged and the window does not reopen in a loop.

## HashedDownload

File: [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs) — the class is documented in full
here; [Shared helpers](core-shared.md#hasheddownload) has a short entry.

> "Saves a download to a file a megabyte at a time while taking its SHA-256: the one loop of the model, CUDA,
> llama.cpp and update downloads. Each caller keeps its own rules (the hash it expects, a ".partial" file, a
> size limit)."

Commit `bfa24af` ("one download loop with SHA-256 for the models, CUDA, llama.cpp and updates") replaced four
copies of this loop.

```csharp
private const int BufferSize = 1 << 20;

private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

public static async Task<(long Received, string Sha256)> ToFileAsync(
    HttpResponseMessage response,
    string destination,
    FileMode mode,
    Action<long>? progress,
    CancellationToken cancellationToken,
    long maxBytes = long.MaxValue,
    Func<Exception>? tooLarge = null)
{
    await using var target = new FileStream(destination, mode, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
    return await ToStreamAsync(response, target, progress, cancellationToken, maxBytes, tooLarge);
}

public static async Task<(long Received, string Sha256)> ToStreamAsync(
    HttpResponseMessage response,
    Stream target,
    Action<long>? progress,
    CancellationToken cancellationToken,
    long maxBytes = long.MaxValue,
    Func<Exception>? tooLarge = null,
    TimeSpan? stallTimeout = null)
{
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    long received = 0;
    await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
    {
        var buffer = new byte[BufferSize];
        int read;
        while ((read = await ReadAsync(source, buffer, stallTimeout ?? StallTimeout, cancellationToken)) > 0)
        {
            received += read;
            if (received > maxBytes)
            {
                throw tooLarge?.Invoke() ?? new IOException($"The download is larger than {maxBytes} bytes.");
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            progress?.Invoke(received);
        }
    }

    return (received, Convert.ToHexStringLower(hash.GetHashAndReset()));
}
```

1. `IncrementalHash` computes SHA-256 **while** the bytes pass through: no second read of a 1 GB file. Feeding
   pieces with `AppendData` gives exactly the same hash as hashing the whole file at once.
2. `ToFileAsync` opens the file with the caller's `FileMode` (`CreateNew` for updates, `Create` for CUDA and details),
   `FileShare.None` (nobody reads a half-written file), a 1 MB buffer and `useAsync: true` (overlapped I/O, so
   no thread is blocked on the disk). `ToStreamAsync` writes into a file already open, from where it is: that is how
   `ModelDownloader` continues an interrupted download.
3. Read up to 1 MB at a time. `ReadAsync` may return fewer bytes; `received` counts what really arrived. The private
   `ReadAsync` gives each read 60 seconds (`StallTimeout`, a linked token with `CancelAfter`): when nothing arrives, or
   the connection drops, it throws `DownloadInterruptedException`. Without it, a connection that died silently would
   hang forever.
4. **The limit is checked before writing** the piece that crosses it, so the file never exceeds `maxBytes` (test
   `Stops_before_writing_past_the_limit`). The caller chooses the exception (`tooLarge`).
5. Hash, write, report progress (bytes so far).
6. Return the byte count and the hash as **lowercase hex** (`Convert.ToHexStringLower`).

What each caller does with the result:

| Caller | Mode | Checks |
|---|---|---|
| `UpdateService.DownloadFileAsync` | `CreateNew` | 512 MB limit; hash = published `.sha256` |
| `CudaRuntime` | `Create` | hash = pinned `package.Sha256` |
| `DetailsSetup` (llama.cpp) | `Create` | size = expected; hash = pinned `file.Sha256` |
| `ModelDownloader` (Whisper, diarization and language models) | `ToStreamAsync`, into an open `.partial` | size = `Content-Length`; the hash of the piece is **discarded** (`var (received, _)`): a language model is hashed whole at the end (`CheckAsync`) |

```csharp
public static HttpClient CreateClient()
{
    var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    client.DefaultRequestHeaders.UserAgent.ParseAdd($"Earshot/{AppInfo.Version}");
    return client;
}
```

The client for large downloads (models, CUDA, llama.cpp) has **no timeout**: a 3 GB model on a slow line can
take longer than any fixed limit. What is limited is the silence (60 seconds without a byte, above); cancellation is
through the `CancellationToken`. The updater uses its own
client (10-minute timeout, GitHub headers) instead.

## What if...?

| Situation | What happens |
|---|---|
| No network, or GitHub is down | `HttpRequestException`; the loop logs "Update check failed" and retries after `CheckIntervalHours`; `earshot update` prints the error, exit 1; the app shows "update.check.failed". |
| GitHub rate-limits the request (403) | Same as above: `EnsureSuccessStatusCode` throws. |
| The repository has no release yet | `404` → `null` → "You have the latest version." |
| The newest release has no `earshot-win-x64.exe` | It is skipped; an older eligible release may still be offered. |
| The download is corrupted or tampered with | Hash mismatch → `.new` deleted, `InvalidDataException`; the installed program is untouched. |
| The `.sha256` file is an HTML error page | `ParseChecksum` → `null` → `InvalidDataException`: the update stops (since `babb5a0`). |
| The release has no `.sha256` file | `InvalidDataException` before anything is downloaded: the update is refused. Without the app's `.sha256`, only the app keeps its version. |
| An antivirus holds the new file | `WaitUntilReadable` waits up to 5 s; if the move still fails, the rename is rolled back and the result is `Failed`. |
| `earshot.exe.old` is still running (second update without restart) | The old file goes to `.old2` (`FreeOldPath`). |
| A meeting is being recorded when an update is found | Downloaded now; restart waits until `IsBusy` is false (10 s polls). |
| A meeting starts between the last `IsBusy` check and the cancellation | The window is the time to set a static and cancel a token; a session that just started is ended by the normal shutdown path like any stop. (Reading of the code; not tested.) |
| The install fails after the recorder stopped | The old version is restarted (the restart is unconditional); the failure is logged. |
| The app download fails | Logged; CLI updated; app stays on its version and keeps working with the new recorder. |
| The app updated with `earshot update` while the recorder is busy | Files are swapped; the app says the recorder will switch later; the recorder runs the old version until its next restart. |
| `earshot.exe` is a symbolic link | `Swap` refuses (`Failed`). |
| Running under `dotnet run` | `CanSelfUpdate` is false; `earshot update` says "This build cannot update itself"; the loop does nothing. |
| The old process does not exit within 15 s | `CleanUpAfterUpdate` goes on; its `.old` file stays locked and is deleted at a later start. |

## Settings that affect this module

| Key | Default | Validation | Live? | Effect |
|---|---|---|---|---|
| `Updates.AutoCheck` | `true` | — | restart | Run the update loop at all |
| `Updates.AutoInstall` | `false` | — | restart | Download and install (otherwise log "Version X is available" and offer it in the app's banner) |
| `Updates.CheckIntervalHours` | `6` | 1–720 | restart | Sleep between checks |
| `Updates.IncludePrereleases` | `false` | — | restart | `releases?per_page=15` instead of `releases/latest`; prereleases eligible |
| `Updates.Repository` | `altair-sossai/earshot` | `owner/name` | restart | Where to look |

The wizard asks only "Install updates automatically?" and turns `AutoCheck` on whenever `AutoInstall` is on.

## Tests

| Test class (file) | Test | What it proves |
|---|---|---|
| `UpdateServiceTests` ([UpdateServiceTests.cs](../../../../tests/Earshot.Tests/Updates/UpdateServiceTests.cs)) | `Picks_the_newest_eligible_release` | drafts, prereleases (off), missing asset and bad tags are skipped; the newest wins |
| | `Prereleases_only_when_opted_in` | a prerelease is chosen when allowed |
| | `No_update_when_current_is_newest` | equal version → `null` |
| | `Parses_versions` | `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abcdef` → `1.2.3` |
| | `Parses_sha256sum_output` | uppercase hash + file name → lowercase hash; junk → `null` |
| | `Downloads_verifies_and_installs_with_rename` | `.new` → swap → `.old` holds the old content → clean-up deletes it |
| | `Rejects_a_download_whose_checksum_does_not_match` | `InvalidDataException`, no `.new`, old exe intact |
| | `Rejects_a_download_whose_published_checksum_cannot_be_read` | not a hash / empty / HTML page → refused |
| | `Rejects_a_release_without_a_checksum_before_downloading_it` | no `.sha256` asset → refused, nothing requested |
| | `Rejects_a_checksum_that_is_not_fetched_over_https` | `http://` checksum → `InvalidOperationException` |
| | `Startup_cleanup_removes_only_the_previous_version` | `.old` deleted, `.new` kept |
| | `A_second_update_without_restart_works_while_the_previous_old_file_is_in_use` | `.old2` used; locked `.old` survives clean-up; `.older` never touched |
| | `The_app_next_to_the_command_line_is_updated_with_it` | both files downloaded, verified and swapped |
| | `A_bad_app_download_never_blocks_the_command_line_update` | tampered app checksum → CLI still installed |
| | `An_app_without_a_checksum_keeps_its_version_and_the_command_line_is_still_updated` | no app checksum → app not downloaded, CLI still installed |
| | `An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated` | rollback of the app's swap |
| | `Without_the_app_installed_only_the_command_line_is_downloaded` | no request for the app asset |
| | `Running_from_source_cannot_self_update` | `Install` → `Unsupported` |
| `AfterUpdateTests` (same file) | `Strips_the_after_update_marker`, `Leaves_other_arguments_untouched` | marker and pid removed; other arguments intact |
| `HashedDownloadTests` ([HashedDownloadTests.cs](../../../../tests/Earshot.Tests/Updates/HashedDownloadTests.cs)) | `Saves_the_body_and_returns_its_size_and_sha256` | 2.5 MB payload: right bytes, right hash, at least 3 progress reports of at most 1 MB each |
| | `Stops_before_writing_past_the_limit` | 1 MB limit: the caller's exception, file never above the limit |
| | `A_file_that_must_be_new_is_never_overwritten` | `CreateNew` on an existing file → `IOException`, content intact |
| | `A_download_that_goes_silent_fails_instead_of_hanging` | nothing arrives for the limit → `DownloadInterruptedException` |
| `EngineClientTests` ([EngineClientTests.cs](../../../../tests/Earshot.App.Tests/EngineClientTests.cs)) | (with `CmdEngine`) | `AppUpdater.InstallAsync` runs `earshot update` and reports its failure |

The service tests never touch the network: a `StubHandler` or `RoutingHandler` (custom `HttpMessageHandler`)
answers every request from memory, computing real SHA-256 values for the checksum files.

## Self-check

1. Why does `Swap` rename the running `earshot.exe` instead of overwriting it?
   <details><summary>Answer</summary>Windows does not allow deleting or writing a file that is the image of a
   running process, but it allows renaming it on the same volume. The process keeps running from the renamed
   file, and the new file can take the original name.</details>
2. What problem did commit `46248a5` fix, and how?
   <details><summary>Answer</summary>A second update without a restart failed because <code>earshot.exe.old</code>
   was still the image of the running process and could not be deleted. <code>FreeOldPath</code> now uses
   <code>.old2</code>, <code>.old3</code>... and start-up clean-up deletes every <code>.old&lt;n&gt;</code> it
   can.</details>
3. Why is the `.sha256` file fetched *before* the executable, and why must both be HTTPS?
   <details><summary>Answer</summary>Fetching it first means a bad or unreadable checksum stops the update before
   a large download. Both must be HTTPS because an attacker who can change one plain-HTTP download on the path
   can change both, making the comparison meaningless.</details>
4. The recorder finds an update during a meeting. What happens, step by step, until the new version runs?
   <details><summary>Answer</summary>It downloads <code>earshot.exe.new</code> (and the app's) at once, then
   polls <code>engine.IsBusy</code> every 10 s. When idle, it sets <code>RestartRequest.Pending</code> and
   cancels. <code>Program.cs</code> releases the lock, calls <code>Install</code> (swap with rollback), then
   <code>Restart</code> with the same arguments, <code>EARSHOT_BACKGROUND=1</code> and
   <code>--after-update &lt;pid&gt;</code>. The new process strips the marker, waits for the old one and
   deletes the <code>.old</code> files.</details>
5. How does an open app window know it should reopen as the new version, and why does it not read the file's
   version?
   <details><summary>Answer</summary>The recorder's status reports a newer version, and the installed app file's
   write time or size differs from when the window started (<code>AppUpdater.AppOnDiskIsNewer</code>). Windows
   reports the version of the image the window runs, not of the replaced file, so a changed stamp is used
   instead.</details>
6. Which downloads use `HashedDownload` but do not compare the hash?
   <details><summary>Answer</summary>The Whisper model download (<code>ModelDownloader</code>) discards the hash
   and only checks the size. CUDA, llama.cpp and the language models compare with pinned hashes; updates with
   the published <code>.sha256</code>.</details>
7. Why does `DetectSelfUpdatableExecutable` refuse when `earshot.dll` sits next to `earshot.exe`?
   <details><summary>Answer</summary>That is a framework-dependent build, where the exe is a launcher for the
   dll. Replacing only the exe with a single-file build would leave a mismatched pair; only the published
   single-file exe can be swapped alone.</details>
