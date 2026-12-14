using System.Net;
using System.Security.Cryptography;
using Earshot.Core;
using Earshot.Tests.Support;

namespace Earshot.Tests.Updates;

/// <summary>The download loop shared by the models, CUDA, llama.cpp and the updates.</summary>
public class HashedDownloadTests
{
    private static readonly byte[] Payload = Enumerable.Range(0, (5 << 20) / 2).Select(i => (byte)(i * 31 % 251)).ToArray(); // 2.5 MB

    private static HttpResponseMessage Response() => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload) };

    [Fact]
    public async Task Saves_the_body_and_returns_its_size_and_sha256()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("model.bin.partial");
        var progress = new List<long>();

        var (received, sha256) = await HashedDownload.ToFileAsync(Response(), file, FileMode.Create, progress.Add, CancellationToken.None);

        Assert.Equal(Payload.Length, received);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Payload)), sha256);
        Assert.Equal(Payload, File.ReadAllBytes(file));
        Assert.Equal(Payload.Length, progress[^1]);
        Assert.Equal(progress.Order(), progress);
        Assert.True(progress.Count >= 3, "a megabyte at a time");
        Assert.All(progress.Zip(progress.Skip(1)), p => Assert.InRange(p.Second - p.First, 1, 1 << 20));
    }

    [Fact]
    public async Task Stops_before_writing_past_the_limit()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("earshot.exe.new");
        var progress = new List<long>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => HashedDownload.ToFileAsync(
            Response(), file, FileMode.CreateNew, progress.Add, CancellationToken.None, maxBytes: 1 << 20, () => new InvalidOperationException("too large")));

        Assert.Equal("too large", error.Message);
        Assert.InRange(new FileInfo(file).Length, 0, 1 << 20);
        Assert.All(progress, p => Assert.InRange(p, 1, 1 << 20));
    }

    [Fact]
    public async Task A_download_that_goes_silent_fails_instead_of_hanging()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new SilentStream()) };

        await Assert.ThrowsAsync<DownloadInterruptedException>(() => HashedDownload.ToStreamAsync(
            response, new MemoryStream(), null, CancellationToken.None, stallTimeout: TimeSpan.FromMilliseconds(50)).WaitAsync(TimeSpan.FromSeconds(30)));
    }

    /// <summary>A connection that stays open and never sends anything.</summary>
    private sealed class SilentStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    [Fact]
    public async Task A_file_that_must_be_new_is_never_overwritten()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("earshot.exe.new");
        File.WriteAllText(file, "already here");

        await Assert.ThrowsAsync<IOException>(() => HashedDownload.ToFileAsync(Response(), file, FileMode.CreateNew, null, CancellationToken.None));

        Assert.Equal("already here", File.ReadAllText(file));
    }
}
