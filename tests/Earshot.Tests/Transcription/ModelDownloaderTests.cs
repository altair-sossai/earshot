using System.Net;
using Earshot.Core;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Transcription;

/// <summary>An interrupted model download continues, and two Earshots that need the same model share one download.</summary>
public class ModelDownloaderTests
{
    private const int Megabyte = 1 << 20;

    private static readonly byte[] Model = Enumerable.Range(0, 5 * Megabyte).Select(i => (byte)(i * 31 % 251)).ToArray();

    private static Task DownloadAsync(FakeFileServer server, string file, Action<long, long?>? progress = null, CancellationToken cancellationToken = default) =>
        ModelDownloader.DownloadAsync(server.Url, file, progress, cancellationToken);

    [Fact]
    public async Task Saves_the_file_and_reports_progress()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model);
        var file = temp.Combine("models", "ggml.bin");
        var progress = new List<(long Received, long? Total)>();

        await DownloadAsync(server, file, (received, total) => progress.Add((received, total)));

        Assert.Equal(Model, File.ReadAllBytes(file));
        Assert.False(File.Exists(file + ".partial"));
        Assert.Equal((Model.Length, (long?)Model.Length), progress[^1]);
    }

    [Fact]
    public async Task A_dropped_download_continues_where_it_stopped()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model) { DropAfter = 4 * Megabyte };
        var file = temp.Combine("ggml.bin");

        await Assert.ThrowsAsync<DownloadInterruptedException>(() => DownloadAsync(server, file));
        Assert.False(File.Exists(file));
        var kept = new FileInfo(file + ".partial").Length;
        Assert.InRange(kept, 2 * Megabyte, 4 * Megabyte);

        var progress = new List<(long Received, long? Total)>();
        await DownloadAsync(server, file, (received, total) => progress.Add((received, total)));

        Assert.Equal(Model, File.ReadAllBytes(file));
        Assert.Equal([0, kept - ModelDownloader.ResumeOverlap], server.Starts);
        Assert.True(progress[0].Received > kept - ModelDownloader.ResumeOverlap, "the progress does not go back to zero");
        Assert.Equal((Model.Length, (long?)Model.Length), progress[^1]);
    }

    [Fact]
    public async Task A_file_with_a_known_hash_continues_and_is_checked_whole()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model) { DropAfter = 4 * Megabyte };
        var file = temp.Combine("llm.gguf");
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Model));

        await Assert.ThrowsAsync<DownloadInterruptedException>(() => ModelDownloader.DownloadAsync(server.Url, file, null, CancellationToken.None, hash));
        await ModelDownloader.DownloadAsync(server.Url, file, null, CancellationToken.None, hash);
        Assert.Equal(Model, File.ReadAllBytes(file));
        Assert.True(server.Starts[^1] > 0, "it continued");

        // What was on disk is the beginning of another file: refused, and the next try starts over.
        File.Delete(file);
        File.WriteAllBytes(file + ".partial", new byte[3 * Megabyte]);
        await Assert.ThrowsAsync<InvalidDataException>(() => ModelDownloader.DownloadAsync(server.Url, file, null, CancellationToken.None, hash));
        Assert.False(File.Exists(file));
        await ModelDownloader.DownloadAsync(server.Url, file, null, CancellationToken.None, hash);
        Assert.Equal(0, server.Starts[^1]);
        Assert.Equal(Model, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Starts_over_when_the_server_does_not_continue_downloads()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model) { NoRanges = true };
        var file = temp.Combine("ggml.bin");
        File.WriteAllBytes(file + ".partial", new byte[3 * Megabyte]);

        await DownloadAsync(server, file);

        Assert.Equal(Model, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Starts_over_when_what_is_on_disk_is_larger_than_the_file()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model);
        var file = temp.Combine("ggml.bin");
        File.WriteAllBytes(file + ".partial", new byte[9 * Megabyte]);

        await DownloadAsync(server, file);

        Assert.Equal(Model, File.ReadAllBytes(file));
        Assert.Equal([8 * Megabyte, 0], server.Starts);
    }

    [Fact]
    public async Task A_second_download_of_the_same_file_waits_for_the_first()
    {
        using var temp = new TempDirectory();
        var gate = new TaskCompletionSource();
        using var server = new FakeFileServer(Model) { Gate = gate.Task };
        var file = temp.Combine("ggml.bin");

        var first = DownloadAsync(server, file);
        while (!File.Exists(file + ".partial"))
        {
            await Task.Delay(10);
        }

        var progress = new List<(long Received, long? Total)>();
        var waiting = new TaskCompletionSource();
        var second = DownloadAsync(server, file, (received, total) =>
        {
            progress.Add((received, total));
            waiting.TrySetResult();
        });
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(second.IsCompleted);
        gate.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(Model, File.ReadAllBytes(file));
        Assert.Equal(Model.Length, progress[0].Total);
        Assert.False(File.Exists(file + ".partial"));
    }

    [Fact]
    public async Task The_one_that_waited_takes_over_when_the_first_gives_up()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model) { Gate = new TaskCompletionSource().Task };
        var file = temp.Combine("ggml.bin");
        using var closed = new CancellationTokenSource();

        var first = DownloadAsync(server, file, cancellationToken: closed.Token);
        while (!File.Exists(file + ".partial"))
        {
            await Task.Delay(10);
        }

        var second = DownloadAsync(server, file);
        await Task.Delay(200);
        server.Gate = Task.CompletedTask;
        await closed.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await second.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(Model, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task A_server_error_is_not_saved_as_the_model()
    {
        using var temp = new TempDirectory();
        using var server = new FakeFileServer(Model) { Fail = HttpStatusCode.ServiceUnavailable };
        var file = temp.Combine("ggml.bin");

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => DownloadAsync(server, file));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.False(File.Exists(file));
    }
}
