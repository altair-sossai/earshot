using System.Net;
using System.Security.Cryptography;
using System.Text;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Updates;
using Earshot.Tests.Support;

namespace Earshot.Tests.Updates;

public class UpdateServiceTests
{
    private static GitHubRelease Release(string tag, bool prerelease = false, bool draft = false, bool withAsset = true) => new()
    {
        TagName = tag,
        HtmlUrl = $"https://github.com/o/r/releases/tag/{tag}",
        Prerelease = prerelease,
        Draft = draft,
        Assets = withAsset
            ?
            [
                new GitHubAsset { Name = UpdateService.AssetName, DownloadUrl = $"https://example.test/{tag}/{UpdateService.AssetName}" },
                new GitHubAsset { Name = UpdateService.ChecksumAssetName, DownloadUrl = $"https://example.test/{tag}/{UpdateService.ChecksumAssetName}" },
            ]
            : [],
    };

    [Fact]
    public void Picks_the_newest_eligible_release()
    {
        var update = UpdateService.SelectUpdate(
            [Release("v1.0.1"), Release("v1.2.0", prerelease: true), Release("v1.1.0"), Release("v9.0.0", draft: true), Release("v5.0.0", withAsset: false), Release("garbage")],
            new Version(1, 0, 0),
            includePrereleases: false);

        Assert.NotNull(update);
        Assert.Equal(new Version(1, 1, 0), update.Version);
        Assert.NotNull(update.ChecksumUrl);
    }

    [Fact]
    public void Prereleases_only_when_opted_in() =>
        Assert.Equal(new Version(1, 2, 0), UpdateService.SelectUpdate([Release("v1.2.0", prerelease: true)], new Version(1, 0), true)?.Version);

    [Fact]
    public void No_update_when_current_is_newest() =>
        Assert.Null(UpdateService.SelectUpdate([Release("v1.0.0")], new Version(1, 0, 0), false));

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3-beta.1", "1.2.3")]
    [InlineData("1.2.3+abcdef", "1.2.3")]
    public void Parses_versions(string text, string expected)
    {
        Assert.True(AppInfo.TryParseVersion(text, out var version));
        Assert.Equal(Version.Parse(expected), version);
    }

    [Fact]
    public void Parses_sha256sum_output()
    {
        var hash = new string('a', 64);
        Assert.Equal(hash, UpdateService.ParseChecksum($"{hash.ToUpperInvariant()}  earshot-win-x64.exe\n"));
        Assert.Null(UpdateService.ParseChecksum("not a hash"));
    }

    [Fact]
    public async Task Downloads_verifies_and_installs_with_rename()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "old version");
        var payload = Encoding.UTF8.GetBytes("new version");
        var hash = Convert.ToHexStringLower(SHA256.HashData(payload));
        using var http = new HttpClient(new StubHandler(payload, $"{hash}  {UpdateService.AssetName}"));
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([Release("v2.0.0")], new Version(1, 0), false)!;

        var downloaded = await service.DownloadAsync(update, null, CancellationToken.None);
        Assert.Equal(exe + ".new", downloaded);

        Assert.Equal(InstallResult.Installed, service.Install(downloaded));
        Assert.Equal("new version", File.ReadAllText(exe));
        Assert.Equal("old version", File.ReadAllText(exe + ".old"));

        service.CleanUpAfterUpdate(previousProcessId: null);
        Assert.False(File.Exists(exe + ".old"));
    }

    [Fact]
    public async Task Rejects_a_download_whose_checksum_does_not_match()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "old version");
        using var http = new HttpClient(new StubHandler("tampered"u8.ToArray(), new string('0', 64)));
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([Release("v2.0.0")], new Version(1, 0), false)!;

        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAsync(update, null, CancellationToken.None));
        Assert.False(File.Exists(exe + ".new"));
        Assert.Equal("old version", File.ReadAllText(exe));
    }

    [Theory]
    [InlineData("not a hash")]
    [InlineData("")]
    [InlineData("<html>Rate limit exceeded</html>")]
    public async Task Rejects_a_download_whose_published_checksum_cannot_be_read(string checksum)
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "old version");
        using var http = new HttpClient(new StubHandler("new version"u8.ToArray(), checksum));
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([Release("v2.0.0")], new Version(1, 0), false)!;

        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAsync(update, null, CancellationToken.None));
        Assert.False(File.Exists(exe + ".new"));
        Assert.Equal("old version", File.ReadAllText(exe));
    }

    [Fact]
    public async Task Rejects_a_release_without_a_checksum_before_downloading_it()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "old version");
        var handler = new RoutingHandler(new()
        {
            [UpdateService.AssetName] = "new version",
        });
        using var http = new HttpClient(handler);
        var service = new UpdateService(http, exe);
        var release = Release("v2.0.0");
        release.Assets.RemoveAll(a => a.Name == UpdateService.ChecksumAssetName);
        var update = UpdateService.SelectUpdate([release], new Version(1, 0), false)!;

        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAsync(update, null, CancellationToken.None));
        Assert.Empty(handler.Requested);
        Assert.False(File.Exists(exe + ".new"));
        Assert.Equal("old version", File.ReadAllText(exe));
    }

    [Fact]
    public async Task Rejects_a_checksum_that_is_not_fetched_over_https()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "old version");
        var payload = "new version"u8.ToArray();
        using var http = new HttpClient(new StubHandler(payload, Convert.ToHexStringLower(SHA256.HashData(payload))));
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([Release("v2.0.0")], new Version(1, 0), false)! with
        {
            ChecksumUrl = new Uri("http://example.test/v2.0.0/" + UpdateService.ChecksumAssetName),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DownloadAsync(update, null, CancellationToken.None));
        Assert.False(File.Exists(exe + ".new"));
    }

    [Fact]
    public void Startup_cleanup_removes_only_the_previous_version()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "current");
        File.WriteAllText(exe + ".old", "previous");
        File.WriteAllText(exe + ".new", "downloading");

        new UpdateService(new HttpClient(), exe).CleanUpOldVersion();

        Assert.False(File.Exists(exe + ".old"));
        Assert.True(File.Exists(exe + ".new"));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public void A_second_update_without_restart_works_while_the_previous_old_file_is_in_use()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "v2 (installed, not running)");
        File.WriteAllText(exe + ".old", "v1 (still running)");
        File.WriteAllText(exe + ".new", "v3");
        using var http = new HttpClient();
        var service = new UpdateService(http, exe);

        // Like the image of a running process: it cannot be deleted.
        using (new FileStream(exe + ".old", FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(InstallResult.Installed, service.Install(exe + ".new"));
            Assert.Equal("v3", File.ReadAllText(exe));
            Assert.Equal("v1 (still running)", File.ReadAllText(exe + ".old"));
            Assert.Equal("v2 (installed, not running)", File.ReadAllText(exe + ".old2"));

            service.CleanUpOldVersion();
            Assert.True(File.Exists(exe + ".old")); // still in use: left for the next start
            Assert.False(File.Exists(exe + ".old2"));
        }

        File.WriteAllText(exe + ".old3", "older");
        File.WriteAllText(exe + ".older", "not ours");
        service.CleanUpOldVersion();
        Assert.False(File.Exists(exe + ".old"));
        Assert.False(File.Exists(exe + ".old3"));
        Assert.True(File.Exists(exe + ".older"));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public async Task The_app_next_to_the_command_line_is_updated_with_it()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        var app = temp.Combine("earshot-app.exe");
        File.WriteAllText(exe, "old version");
        File.WriteAllText(app, "old app");
        using var http = new HttpClient(new RoutingHandler(new()
        {
            [UpdateService.AssetName] = "new version",
            [UpdateService.AppAssetName] = "new app",
        }));
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([WithApp(Release("v2.0.0"))], new Version(1, 0), false)!;
        Assert.NotNull(update.AppAssetUrl);
        Assert.NotNull(update.AppChecksumUrl);

        var downloaded = await service.DownloadAsync(update, null, CancellationToken.None);
        Assert.Equal("new app", File.ReadAllText(app + ".new"));

        Assert.Equal(InstallResult.Installed, service.Install(downloaded));
        Assert.Equal("new version", File.ReadAllText(exe));
        Assert.Equal("new app", File.ReadAllText(app));
        Assert.Equal("old app", File.ReadAllText(app + ".old"));

        service.CleanUpAfterUpdate(previousProcessId: null);
        Assert.False(File.Exists(app + ".old"));
    }

    [Fact]
    public async Task A_bad_app_download_never_blocks_the_command_line_update()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        var app = temp.Combine("earshot-app.exe");
        File.WriteAllText(exe, "old version");
        File.WriteAllText(app, "old app");
        using var http = new HttpClient(new RoutingHandler(new()
        {
            [UpdateService.AssetName] = "new version",
            [UpdateService.AppAssetName] = "new app",
        }, tamper: UpdateService.AppAssetName));
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([WithApp(Release("v2.0.0"))], new Version(1, 0), false)!;

        var downloaded = await service.DownloadAsync(update, null, CancellationToken.None);
        Assert.False(File.Exists(app + ".new"));
        Assert.Equal(InstallResult.Installed, service.Install(downloaded));
        Assert.Equal("new version", File.ReadAllText(exe));
        Assert.Equal("old app", File.ReadAllText(app));
    }

    [Fact]
    public async Task An_app_without_a_checksum_keeps_its_version_and_the_command_line_is_still_updated()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        var app = temp.Combine("earshot-app.exe");
        File.WriteAllText(exe, "old version");
        File.WriteAllText(app, "old app");
        var handler = new RoutingHandler(new()
        {
            [UpdateService.AssetName] = "new version",
            [UpdateService.AppAssetName] = "new app",
        });
        using var http = new HttpClient(handler);
        var service = new UpdateService(http, exe);
        var release = WithApp(Release("v2.0.0"));
        release.Assets.RemoveAll(a => a.Name == UpdateService.AppChecksumAssetName);
        var update = UpdateService.SelectUpdate([release], new Version(1, 0), false)!;

        var downloaded = await service.DownloadAsync(update, null, CancellationToken.None);
        Assert.DoesNotContain(UpdateService.AppAssetName, handler.Requested);
        Assert.False(File.Exists(app + ".new"));
        Assert.Equal(InstallResult.Installed, service.Install(downloaded));
        Assert.Equal("new version", File.ReadAllText(exe));
        Assert.Equal("old app", File.ReadAllText(app));
    }

    [Fact]
    public void An_app_that_cannot_be_put_in_place_comes_back_and_the_command_line_is_still_updated()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        var app = temp.Combine("earshot-app.exe");
        File.WriteAllText(exe, "old version");
        File.WriteAllText(exe + ".new", "new version");
        File.WriteAllText(app, "old app");
        File.WriteAllText(app + ".new", "new app");
        using var http = new HttpClient();
        var service = new UpdateService(http, exe);

        using (new FileStream(app + ".new", FileMode.Open, FileAccess.Read, FileShare.Read)) // e.g. an antivirus scan that never ends
        {
            Assert.Equal(InstallResult.Installed, service.Install(exe + ".new"));
        }

        Assert.Equal("new version", File.ReadAllText(exe));
        Assert.Equal("old version", File.ReadAllText(exe + ".old"));
        Assert.Equal("old app", File.ReadAllText(app));
        Assert.False(File.Exists(app + ".old"), "the app that was moved aside is back in its place");
    }

    [Fact]
    public async Task Without_the_app_installed_only_the_command_line_is_downloaded()
    {
        using var temp = new TempDirectory();
        var exe = temp.Combine("earshot.exe");
        File.WriteAllText(exe, "old version");
        var handler = new RoutingHandler(new()
        {
            [UpdateService.AssetName] = "new version",
            [UpdateService.AppAssetName] = "new app",
        });
        using var http = new HttpClient(handler);
        var service = new UpdateService(http, exe);
        var update = UpdateService.SelectUpdate([WithApp(Release("v2.0.0"))], new Version(1, 0), false)!;

        await service.DownloadAsync(update, null, CancellationToken.None);

        Assert.DoesNotContain(handler.Requested, name => name.StartsWith(UpdateService.AppAssetName, StringComparison.Ordinal));
        Assert.False(File.Exists(temp.Combine("earshot-app.exe.new")));
    }

    private static GitHubRelease WithApp(GitHubRelease release)
    {
        release.Assets.Add(new GitHubAsset { Name = UpdateService.AppAssetName, DownloadUrl = $"https://example.test/{release.TagName}/{UpdateService.AppAssetName}" });
        release.Assets.Add(new GitHubAsset { Name = UpdateService.AppChecksumAssetName, DownloadUrl = $"https://example.test/{release.TagName}/{UpdateService.AppChecksumAssetName}" });
        return release;
    }

    [Fact]
    public void Running_from_source_cannot_self_update()
    {
        var service = new UpdateService(new HttpClient(), executablePath: null);
        Assert.Equal(InstallResult.Unsupported, service.Install("anything"));
    }

    private sealed class StubHandler(byte[] payload, string checksum) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.RequestUri!.AbsolutePath.EndsWith(".sha256", StringComparison.Ordinal)
                ? new ByteArrayContent(Encoding.UTF8.GetBytes(checksum))
                : new ByteArrayContent(payload);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    /// <summary>Serves each asset and its checksum; <c>tamper</c> names an asset whose checksum is wrong.</summary>
    private sealed class RoutingHandler(Dictionary<string, string> assets, string? tamper = null) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var name = Path.GetFileName(request.RequestUri!.AbsolutePath);
            Requested.Add(name);
            byte[] body;
            if (name.EndsWith(".sha256", StringComparison.Ordinal))
            {
                var asset = name[..^".sha256".Length];
                var hash = asset == tamper ? new string('0', 64) : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(assets[asset])));
                body = Encoding.UTF8.GetBytes($"{hash}  {asset}");
            }
            else
            {
                body = Encoding.UTF8.GetBytes(assets[name]);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }
}

public class AfterUpdateTests
{
    [Fact]
    public void Strips_the_after_update_marker()
    {
        var args = AfterUpdate.Strip(["run", "--minimized", "--after-update", "1234"], out var pid);
        Assert.Equal(["run", "--minimized"], args);
        Assert.Equal(1234, pid);
    }

    [Fact]
    public void Leaves_other_arguments_untouched()
    {
        var args = AfterUpdate.Strip(["config", "set", "Output.MeLabel", "Eu"], out var pid);
        Assert.Equal(["config", "set", "Output.MeLabel", "Eu"], args);
        Assert.Null(pid);
    }
}
