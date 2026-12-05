using System.Security.Cryptography;

namespace Earshot.Core;

/// <summary>
/// Saves a download to a file a megabyte at a time while taking its SHA-256: the one loop of the model, CUDA, llama.cpp
/// and update downloads. Each caller keeps its own rules (the hash it expects, a ".partial" file, a size limit).
/// </summary>
internal static class HashedDownload
{
    /// <summary>Bytes read and written at a time.</summary>
    private const int BufferSize = 1 << 20;

    /// <summary>
    /// Copies the body of <paramref name="response"/> into <paramref name="destination"/> (opened with
    /// <paramref name="mode"/>) and tells <paramref name="progress"/> the bytes received so far after each piece. When
    /// they pass <paramref name="maxBytes"/>, <paramref name="tooLarge"/> is thrown before that piece is written.
    /// Returns the bytes received and their SHA-256, in lowercase hex.
    /// </summary>
    public static async Task<(long Received, string Sha256)> ToFileAsync(
        HttpResponseMessage response,
        string destination,
        FileMode mode,
        Action<long>? progress,
        CancellationToken cancellationToken,
        long maxBytes = long.MaxValue,
        Func<Exception>? tooLarge = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received = 0;
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var target = new FileStream(destination, mode, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
        {
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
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

    /// <summary>A client for large downloads: no time limit, and Earshot's name and version as its user agent.</summary>
    public static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Earshot/{AppInfo.Version}");
        return client;
    }
}
