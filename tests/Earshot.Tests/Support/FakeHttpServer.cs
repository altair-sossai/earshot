using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Earshot.Tests.Support;

/// <summary>An HTTP server on localhost that records each request and answers with <paramref name="answer"/>.</summary>
internal sealed class FakeHttpServer : IDisposable
{
    /// <summary>A request as the server got it: its path, headers and JSON body.</summary>
    public sealed record Request(string Path, Dictionary<string, string> Headers, JsonNode Body);

    private readonly HttpListener _listener;
    private readonly Func<Request, (HttpStatusCode Status, string Body)> _answer;
    private readonly CancellationTokenSource _stop = new();

    public FakeHttpServer(Func<Request, (HttpStatusCode Status, string Body)> answer)
    {
        _answer = answer;
        for (var attempt = 0; ; attempt++)
        {
            // A port that is free now (another process may still take it: then try again with a new listener,
            // since a listener that failed to start is disposed).
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = new Uri($"http://localhost:{port}/");
            var listener = new HttpListener();
            listener.Prefixes.Add(Url.ToString());
            try
            {
                listener.Start();
                _listener = listener;
                break;
            }
            catch (HttpListenerException) when (attempt < 10)
            {
                listener.Close();
            }
        }

        _ = Task.Run(ServeAsync);
    }

    public Uri Url { get; }

    public List<Request> Requests { get; } = [];

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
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

            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var text = await reader.ReadToEndAsync();
            var headers = context.Request.Headers.AllKeys.OfType<string>().ToDictionary(k => k, k => context.Request.Headers[k] ?? "", StringComparer.OrdinalIgnoreCase);
            var request = new Request(context.Request.RawUrl ?? "", headers, text.Length > 0 ? JsonNode.Parse(text)! : new JsonObject());
            lock (Requests)
            {
                Requests.Add(request);
            }

            if (Environment.GetEnvironmentVariable("EARSHOT_TEST_DUMP") is { Length: > 0 } dump)
            {
                await File.AppendAllTextAsync(dump, $"{request.Path}\n{string.Join("\n", headers.Select(h => $"  {h.Key}: {h.Value}"))}\n{text}\n\n");
            }

            var (status, body) = _answer(request);
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Response.StatusCode = (int)status;
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }
}
