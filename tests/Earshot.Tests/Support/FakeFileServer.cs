using System.Net;

namespace Earshot.Tests.Support;

/// <summary>
/// An HTTP server on localhost with one file, that answers ranges like Hugging Face does. It can drop the connection
/// halfway, hold the answer back, or ignore ranges.
/// </summary>
internal sealed class FakeFileServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly byte[] _file;

    public FakeFileServer(byte[] file)
    {
        _file = file;
        (_listener, Url) = LocalListener.Start();
        _ = Task.Run(ServeAsync);
    }

    public Uri Url { get; }

    /// <summary>The first byte each request asked for.</summary>
    public List<long> Starts { get; } = [];

    /// <summary>Cuts the connection after this many bytes of the next answer (once).</summary>
    public int? DropAfter { get; set; }

    /// <summary>Ignores "Range": always the whole file.</summary>
    public bool NoRanges { get; set; }

    public HttpStatusCode? Fail { get; set; }

    /// <summary>Each answer waits for this after its first half.</summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    public void Dispose() => _listener.Close();

    private async Task ServeAsync()
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _ = AnswerAsync(context);
        }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        var range = context.Request.Headers["Range"];
        var start = range is null ? 0 : long.Parse(range["bytes=".Length..].TrimEnd('-'));
        lock (Starts)
        {
            Starts.Add(start);
        }

        var response = context.Response;
        try
        {
            if (Fail is { } status)
            {
                response.StatusCode = (int)status;
                response.Close();
                return;
            }

            if (NoRanges)
            {
                start = 0;
            }
            else if (start >= _file.Length)
            {
                response.StatusCode = (int)HttpStatusCode.RequestedRangeNotSatisfiable;
                response.Close();
                return;
            }
            else if (range is not null)
            {
                response.StatusCode = (int)HttpStatusCode.PartialContent;
                response.Headers["Content-Range"] = $"bytes {start}-{_file.Length - 1}/{_file.Length}";
            }

            var body = _file.AsMemory((int)start);
            response.ContentLength64 = body.Length;
            if (DropAfter is { } bytes)
            {
                DropAfter = null;
                await response.OutputStream.WriteAsync(body[..bytes]);
                await response.OutputStream.FlushAsync();
                response.Abort();
                return;
            }

            await response.OutputStream.WriteAsync(body[..(body.Length / 2)]);
            await response.OutputStream.FlushAsync();
            await Gate;
            await response.OutputStream.WriteAsync(body[(body.Length / 2)..]);
            response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // The client went away.
        }
    }
}

/// <summary>An HTTP listener on a free port of this computer.</summary>
internal static class LocalListener
{
    public static (HttpListener Listener, Uri Url) Start()
    {
        for (var attempt = 0; ; attempt++)
        {
            // A port that is free now (another process may still take it: then try again with a new listener,
            // since a listener that failed to start is disposed).
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            var url = new Uri($"http://localhost:{port}/");
            var listener = new HttpListener();
            listener.Prefixes.Add(url.ToString());
            try
            {
                listener.Start();
                return (listener, url);
            }
            catch (HttpListenerException) when (attempt < 10)
            {
                listener.Close();
            }
        }
    }
}
