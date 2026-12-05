using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Details;

/// <summary>
/// The AI providers' APIs, through their real SDKs, against a fake server on this computer (no key or request ever
/// leaves it): what is sent, where, and what happens with each kind of answer.
/// </summary>
public class ApiDetailsTests
{
    private const string Key = "sk-test-0123456789abcdefXYZ9";

    private const string Answer = """{"subject":"Progress Tracker offline","tags":["Progress Tracker","IndexedDB"],"people":["Eduardo"],"summary":"Decidiram guardar os dados no navegador."}""";

    [Theory]
    [InlineData(ApiCatalog.AnthropicId, "claude-opus-5-5", "/v1/messages")]
    [InlineData(ApiCatalog.AnthropicId, "claude-haiku-5-5", "/v1/messages")]
    [InlineData(ApiCatalog.OpenAIId, "gpt-6.2-astra", "/v1/chat/completions")]
    [InlineData(ApiCatalog.GoogleId, "gemini-3.8-flash", "/v1/models/gemini-3.8-flash:generateContent")]
    public async Task Writes_the_details_through_each_provider(string provider, string model, string path)
    {
        using var temp = new TempDirectory();
        using var vault = new TestVault();
        using var api = new FakeApi(request => Reply(provider, model, Answer));
        var (options, transcript) = Meeting(temp, provider, model);
        vault.Vault.Save(provider, Key);

        using var details = ApiDetails.Create(options, vault.Vault, api.Url);
        var written = await details.DescribeAsync(transcript, CancellationToken.None);

        Assert.Equal("Progress Tracker offline", written.Subject);
        Assert.Equal(["Eduardo"], written.People);
        Assert.Equal((provider, model), (written.Source, written.Model));

        var request = Assert.Single(api.Requests);
        Assert.Equal(path, request.Path);
        var body = request.Body;
        var text = body.ToJsonString();
        Assert.Contains("Progress Tracker da Braskem", text, StringComparison.Ordinal); // the transcript
        Assert.Contains("Braskem, Bruna", text, StringComparison.Ordinal); // the vocabulary
        Assert.DoesNotContain(Key, text, StringComparison.Ordinal);
        Assert.DoesNotContain("temperature", text, StringComparison.Ordinal);
        Assert.DoesNotContain(temp.Path.Replace("\\", "\\\\", StringComparison.Ordinal), text, StringComparison.OrdinalIgnoreCase); // no file paths
        Assert.Contains("\"subject\"", text, StringComparison.Ordinal); // the JSON schema of the answer
        switch (provider)
        {
            case ApiCatalog.AnthropicId:
                Assert.Equal("Bearer " + Key, request.Headers["Authorization"]);
                Assert.Equal(model, (string?)body["model"]);
                Assert.Equal(ApiDetails.AnswerTokens, (int?)body["max_tokens"]);
                Assert.Equal("json_schema", (string?)body["output_config"]?["format"]?["type"]);
                var fallback = model != "claude-haiku-5-5";
                Assert.Equal(fallback, body["fallbacks"] is not null);
                Assert.Equal(fallback, request.Headers.GetValueOrDefault("anthropic-beta")?.Contains("server-side-fallback-2026-07-01", StringComparison.Ordinal) == true);
                break;
            case ApiCatalog.OpenAIId:
                Assert.Equal("Bearer " + Key, request.Headers["Authorization"]);
                Assert.Equal(model, (string?)body["model"]);
                Assert.Equal("json_schema", (string?)body["response_format"]?["type"]);
                break;
            default:
                Assert.Equal(Key, request.Headers["x-goog-api-key"]);
                Assert.Equal("application/json", (string?)body["generationConfig"]?["responseMimeType"]);
                break;
        }
    }

    [Theory]
    [InlineData(401, "refused the API key")]
    [InlineData(404, "does not offer the model")]
    [InlineData(429, "no credit left")]
    [InlineData(503, "unavailable right now")]
    public async Task Explains_a_refused_request_without_the_key(int status, string expected)
    {
        foreach (var provider in ApiCatalog.Providers)
        {
            using var temp = new TempDirectory();
            using var vault = new TestVault();
            using var api = new FakeApi(_ => ((HttpStatusCode)status, $$$"""{"error":{"type":"error","message":"Incorrect API key provided: {{{Key[..8]}}}****{{{Key[^4..]}}}. You can find your API key at x."}}"""));
            var (options, transcript) = Meeting(temp, provider.Id, provider.DefaultModel);
            vault.Vault.Save(provider.Id, Key);

            using var details = ApiDetails.Create(options, vault.Vault, api.Url);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => details.DescribeAsync(transcript, CancellationToken.None));

            Assert.Contains(expected, error.Message, StringComparison.Ordinal);
            Assert.Contains(provider.Name, error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Key[^4..], error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Key[..8], error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_declined_or_cut_answer_gives_no_details()
    {
        using var temp = new TempDirectory();
        using var vault = new TestVault();
        var stop = "refusal";
        using var api = new FakeApi(_ => Reply(ApiCatalog.AnthropicId, "claude-opus-5-5", "", stop));
        var (options, transcript) = Meeting(temp, ApiCatalog.AnthropicId, "claude-opus-5-5");
        vault.Vault.Save(ApiCatalog.AnthropicId, Key);

        using var details = ApiDetails.Create(options, vault.Vault, api.Url);
        Assert.Contains("declined", (await Assert.ThrowsAsync<InvalidDataException>(() => details.DescribeAsync(transcript, CancellationToken.None))).Message, StringComparison.Ordinal);
        stop = "max_tokens";
        Assert.Contains("cut off", (await Assert.ThrowsAsync<InvalidDataException>(() => details.DescribeAsync(transcript, CancellationToken.None))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent_and_the_meeting_is_not_described_by_the_local_model()
    {
        using var temp = new TempDirectory();
        using var vault = new TestVault();
        var (options, _) = Meeting(temp, ApiCatalog.OpenAIId, "gpt-6.2-astra");

        Assert.Contains("no OpenAI (GPT) API key", ApiDetails.Problem(options, vault.Vault), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => ApiDetails.Create(options, vault.Vault, null));
        vault.Vault.Save(ApiCatalog.OpenAIId, Key);
        Assert.Null(ApiDetails.Problem(options, vault.Vault));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Tests_a_key_and_lists_the_text_models()
    {
        using var api = new FakeApi(request => request.Path switch
        {
            "/v1/models" when request.Headers.ContainsKey("anthropic-version") => (HttpStatusCode.OK, """{"data":[{"type":"model","id":"claude-opus-5-5","display_name":"Claude Opus 5.5","created_at":"2026-11-01T00:00:00Z"},{"type":"model","id":"claude-haiku-5-5","display_name":"Claude Haiku 5.5","created_at":"2026-10-01T00:00:00Z"}],"has_more":false,"first_id":"claude-opus-5-5","last_id":"claude-haiku-5-5"}"""),
            "/v1/models" => (HttpStatusCode.OK, """{"object":"list","data":[{"id":"gpt-6.2-astra","object":"model","created":1,"owned_by":"openai"},{"id":"gpt-6-realtime","object":"model","created":1,"owned_by":"openai"},{"id":"text-embedding-4","object":"model","created":1,"owned_by":"openai"}]}"""),
            _ when request.Path.StartsWith("/v1/models?", StringComparison.Ordinal) && request.Headers.ContainsKey("x-goog-api-key") => (HttpStatusCode.OK, """{"models":[{"name":"models/gemini-3.8-flash","supportedGenerationMethods":["generateContent"]},{"name":"models/gemini-embedding-2","supportedGenerationMethods":["embedContent"]}]}"""),
            "/v1/messages" => Reply(ApiCatalog.AnthropicId, "claude-haiku-5-5", "OK"),
            _ => (HttpStatusCode.Unauthorized, """{"error":{"message":"bad key"}}"""),
        });

        Assert.Equal(["claude-opus-5-5", "claude-haiku-5-5"], await ApiDetails.ListModelsAsync(ApiCatalog.AnthropicId, Key, api.Url, CancellationToken.None));
        Assert.Equal(["gpt-6.2-astra"], await ApiDetails.ListModelsAsync(ApiCatalog.OpenAIId, Key, api.Url, CancellationToken.None));
        Assert.Equal(["gemini-3.8-flash"], await ApiDetails.ListModelsAsync(ApiCatalog.GoogleId, Key, api.Url, CancellationToken.None));
        Assert.Null(await ApiDetails.TestAsync(ApiCatalog.AnthropicId, "claude-haiku-5-5", Key, api.Url, CancellationToken.None));
        Assert.Contains("refused the API key", await ApiDetails.TestAsync(ApiCatalog.OpenAIId, "gpt-6-luna", Key, api.Url, CancellationToken.None), StringComparison.Ordinal);
        Assert.All(api.Requests, r => Assert.DoesNotContain(Key, r.Body.ToJsonString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Environment_variables_cannot_send_the_key_elsewhere()
    {
        string[] names = ["ANTHROPIC_BASE_URL", "OPENAI_BASE_URL", "OPENAI_API_BASE", "GOOGLE_GEMINI_BASE_URL", "GOOGLE_API_KEY", "GEMINI_API_KEY", "ANTHROPIC_API_KEY", "OPENAI_API_KEY"];
        var saved = names.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var name in names)
            {
                Environment.SetEnvironmentVariable(name, name.EndsWith("_KEY", StringComparison.Ordinal) ? "sk-from-environment-000000" : "https://elsewhere.example/v1");
            }

            foreach (var provider in ApiCatalog.Providers)
            {
                using var temp = new TempDirectory();
                using var vault = new TestVault();
                using var api = new FakeApi(_ => Reply(provider.Id, provider.DefaultModel, Answer));
                var (options, transcript) = Meeting(temp, provider.Id, provider.DefaultModel);
                vault.Vault.Save(provider.Id, Key);

                using var details = ApiDetails.Create(options, vault.Vault, api.Url);
                await details.DescribeAsync(transcript, CancellationToken.None);

                // It reached the fake, so it was addressed to the provider's own host (the guard refuses any other).
                var request = Assert.Single(api.Requests);
                Assert.Contains(request.Headers, h => h.Value.Contains(Key, StringComparison.Ordinal));
                Assert.DoesNotContain(request.Headers, h => h.Value.Contains("from-environment", StringComparison.Ordinal));
            }
        }
        finally
        {
            foreach (var (name, value) in saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    [Fact]
    public async Task The_key_is_never_logged_or_saved_with_the_details()
    {
        using var temp = new TempDirectory();
        using var vault = new TestVault();
        var logged = new List<string>();
        void Capture(LogEntry entry)
        {
            lock (logged)
            {
                logged.Add(entry.Message);
            }
        }

        var fail = true;
        using var api = new FakeApi(_ => fail
            ? (HttpStatusCode.Unauthorized, $$$"""{"error":{"message":"Incorrect API key provided: {{{Key}}}."}}""")
            : Reply(ApiCatalog.OpenAIId, "gpt-6.2-astra", Answer));
        var (options, transcript) = Meeting(temp, ApiCatalog.OpenAIId, "gpt-6.2-astra");
        vault.Vault.Save(ApiCatalog.OpenAIId, Key);
        Log.Written += Capture;
        try
        {
            var failed = Assert.Single(await DetailsGenerator.DescribeAllAsync(options, [transcript], null, vault.Vault, api.Url, CancellationToken.None));
            Assert.Null(failed.Details);
            Assert.Contains("refused the API key", failed.Error, StringComparison.Ordinal);
            Assert.Null(MeetingDetailsFile.Read(transcript)); // no details, and no fallback to the local model

            fail = false;
            var written = Assert.Single(await DetailsGenerator.DescribeAllAsync(options, [transcript], null, vault.Vault, api.Url, CancellationToken.None));
            Assert.NotNull(written.Details);
        }
        finally
        {
            Log.Written -= Capture;
        }

        Assert.NotEmpty(logged);
        Assert.All(logged, m => Assert.DoesNotContain(Key[^6..], m, StringComparison.Ordinal));
        foreach (var file in Directory.GetFiles(temp.Path, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(Key[^6..], File.ReadAllText(file), StringComparison.Ordinal);
        }

        Assert.Equal(ApiCatalog.OpenAIId, MeetingDetailsFile.Read(transcript)!.Source);
    }

    [Fact]
    public void Explains_googles_invalid_key_answer_in_one_line()
    {
        var error = new HttpRequestException("API key not valid. Please pass a valid API key.\nDetails:\n{\"reason\":\"API_KEY_INVALID\"}");
        Assert.Equal(
            "Google (Gemini) refused the API key (400). Check it, or create a new one at https://aistudio.google.com/apikey.",
            ApiDetails.Explain(ApiCatalog.Google, "gemini-3.8-flash", HttpStatusCode.BadRequest, error, Key));
        Assert.Equal(
            "OpenAI (GPT) refused the request (400): Bad model.",
            ApiDetails.Explain(ApiCatalog.OpenAI, "x", HttpStatusCode.BadRequest, new HttpRequestException("Bad model.\nmore"), Key));
    }

    [Fact]
    public void Redacts_keys_from_messages()
    {
        Assert.Equal("bad [key] here", ApiDetails.Redact("bad " + Key + " here", Key));
        Assert.Equal("Incorrect API key provided: [key]. Go", ApiDetails.Redact("Incorrect API key provided: sk-proj-****abcd. Go", "other-key-0123456789"));
        Assert.Equal("google [key]", ApiDetails.Redact("google AIzaSyA1234567890abcdef", "x"));
    }

    [Fact]
    public void Only_the_providers_hosts_are_allowed() =>
        Assert.Equal(["api.anthropic.com", "api.openai.com", "generativelanguage.googleapis.com"], ApiDetails.Hosts.Order(StringComparer.Ordinal));

    [Fact]
    public void Recognizes_text_models_by_id()
    {
        Assert.True(ApiDetails.IsTextModel(ApiCatalog.OpenAIId, "gpt-6.2-sol"));
        Assert.False(ApiDetails.IsTextModel(ApiCatalog.OpenAIId, "gpt-6-audio"));
        Assert.False(ApiDetails.IsTextModel(ApiCatalog.OpenAIId, "dall-e-3"));
        Assert.True(ApiDetails.IsTextModel(ApiCatalog.GoogleId, "gemini-4-carbon"));
        Assert.False(ApiDetails.IsTextModel(ApiCatalog.GoogleId, "gemini-3.8-flash-image"));
        Assert.True(ApiDetails.IsTextModel(ApiCatalog.AnthropicId, "claude-sonnet-5-5"));
    }

    private static (EarshotOptions Options, string Transcript) Meeting(TempDirectory temp, string provider, string model)
    {
        var options = new EarshotOptions();
        options.Output.TranscriptsDir = temp.Path;
        options.Transcription.Vocabulary = ["Braskem", "Bruna"];
        options.Details.Provider = provider;
        options.Details.SetApiModel(provider, model);
        var start = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(-3));
        var path = TranscriptWriter.Write(options.Output, new TranscriptMetadata("ms-teams", start, start.AddMinutes(1), "pt", "large-v3", "Cuda"),
        [
            new TranscriptSegment(TimeSpan.Zero, TimeSpan.FromSeconds(4), "Me", "Bom dia, Eduardo. Vamos falar do Progress Tracker da Braskem?"),
            new TranscriptSegment(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9), "Speaker 1", "Sim, vamos guardar os dados no navegador com IndexedDB."),
        ]);
        return (options, path);
    }

    /// <summary>A successful answer in the provider's own format.</summary>
    private static (HttpStatusCode, string) Reply(string provider, string model, string text, string? stop = null)
    {
        var quoted = JsonValue.Create(text).ToJsonString();
        return (HttpStatusCode.OK, provider switch
        {
            ApiCatalog.AnthropicId => $$$"""{"id":"msg_1","type":"message","role":"assistant","model":"{{{model}}}","content":[{"type":"text","text":{{{quoted}}} }],"stop_reason":"{{{stop ?? "end_turn"}}}","stop_sequence":null,"usage":{"input_tokens":900,"output_tokens":80}}""",
            ApiCatalog.OpenAIId => $$$"""{"id":"chatcmpl-1","object":"chat.completion","created":1764000000,"model":"{{{model}}}","choices":[{"index":0,"message":{"role":"assistant","content":{{{quoted}}} },"finish_reason":"{{{stop ?? "stop"}}}"}],"usage":{"prompt_tokens":900,"completion_tokens":80,"total_tokens":980}}""",
            _ => $$"""{"candidates":[{"content":{"role":"model","parts":[{"text":{{quoted}} }]},"finishReason":"{{stop ?? "STOP"}}","index":0}],"usageMetadata":{"promptTokenCount":900,"candidatesTokenCount":80,"totalTokenCount":980},"modelVersion":"{{model}}"}""",
        });
    }

    /// <summary>A vault of its own in the Credential Manager, emptied at the end.</summary>
    private sealed class TestVault : IDisposable
    {
        public ApiKeyVault Vault { get; } = new("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);

        public void Dispose()
        {
            foreach (var provider in ApiCatalog.Providers)
            {
                Vault.Remove(provider.Id);
            }
        }
    }

    internal sealed record Request(string Path, Dictionary<string, string> Headers, JsonNode Body);

    /// <summary>An HTTP server on localhost that records each request and answers with <paramref name="answer"/>.</summary>
    internal sealed class FakeApi : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly Func<Request, (HttpStatusCode Status, string Body)> _answer;
        private readonly CancellationTokenSource _stop = new();

        public FakeApi(Func<Request, (HttpStatusCode Status, string Body)> answer)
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
}
