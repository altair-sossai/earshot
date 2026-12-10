using System.ClientModel;
using System.ClientModel.Primitives;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Platform;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAIChatClient = OpenAI.Chat.ChatClient;
using OpenAI.Models;
using AnthropicBeta = Anthropic.Models.Beta;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;
using GoogleClient = Google.GenAI.Client;

namespace Earshot.Core.Details;

/// <summary>
/// Writes meetings' details through an AI provider's API (Anthropic, OpenAI or Google), with the provider's official SDK
/// behind Microsoft.Extensions.AI's <see cref="IChatClient"/>. The key comes from the Windows Credential Manager
/// (<see cref="ApiKeyVault"/>) and is sent only to the provider's own address, over HTTPS: every request goes through
/// <see cref="Guard"/>, which refuses any other host (even if an environment variable points an SDK elsewhere).
/// </summary>
public sealed partial class ApiDetails : IDisposable
{
    /// <summary>Room for the answer and the model's reasoning (the details themselves are about 300 tokens).</summary>
    public const int AnswerTokens = 16_000;

    private readonly EarshotOptions _options;
    private readonly ApiProvider _provider;
    private readonly string _model;
    private readonly string _key;
    private readonly Guard _guard;
    private readonly HttpClient _http;
    private readonly IChatClient _client;

    private ApiDetails(EarshotOptions options, ApiProvider provider, string model, string key, Uri? testServer)
    {
        _options = options;
        _provider = provider;
        _model = model;
        _key = key;
        (_http, _guard) = CreateHttp(testServer);
        _client = CreateChatClient(provider, model, key, _http);
    }

    public string ProviderId => _provider.Id;

    public string Model => _model;

    /// <summary>
    /// The writer for the provider in <see cref="DetailsOptions.Provider"/>. Throws <see cref="InvalidOperationException"/>
    /// when it has no key.
    /// </summary>
    public static ApiDetails Create(EarshotOptions options, ApiKeyVault? vault = null) => Create(options, new ApiConnection(vault));

    internal static ApiDetails Create(EarshotOptions options, ApiConnection connection) =>
        Create(options, options.Details.Provider, options.Details.ApiModel(options.Details.Provider), connection);

    /// <summary>A client of <paramref name="providerId"/>'s <paramref name="model"/>, with the key saved for it (task detection).</summary>
    public static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiKeyVault? vault = null) =>
        Create(options, providerId, model, new ApiConnection(vault));

    internal static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiConnection connection)
    {
        var provider = ApiCatalog.Find(providerId) ?? throw new InvalidOperationException($"Unknown provider '{providerId}'.");
        var key = (connection.Vault ?? new ApiKeyVault()).Read(provider.Id)
            ?? throw new InvalidOperationException($"There is no {provider.Name} API key: add it on the AI summaries page of the Earshot app.");
        return new ApiDetails(options, provider, model, key, connection.TestServer);
    }

    /// <summary>Why the details cannot be written through the API now (no key), or null when they can.</summary>
    public static string? Problem(EarshotOptions options, ApiKeyVault? vault = null) => Problem(options.Details.Provider, vault);

    /// <summary>Why <paramref name="providerId"/>'s API cannot be used now (unknown, no key), or null when it can.</summary>
    public static string? Problem(string providerId, ApiKeyVault? vault = null)
    {
        if (ApiCatalog.Find(providerId) is not { } provider)
        {
            return $"Unknown provider '{providerId}'.";
        }

        try
        {
            return (vault ?? new ApiKeyVault()).Has(provider.Id) ? null : $"there is no {provider.Name} API key (add it on the AI summaries page of the Earshot app)";
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The details of one meeting (not saved).</summary>
    public async Task<MeetingDetails> DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
    {
        var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);

        // The whole meeting at once: every provider's models read far more than the longest meeting.
        var answer = await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), cancellationToken);
        return DetailsPrompt.Parse(answer, _options, _model, compact, _provider.Id);
    }

    public void Dispose()
    {
        _client.Dispose();
        _http.Dispose();
    }

    /// <summary>
    /// Checks a key and model with a tiny request (no meeting is sent). Null when they work, otherwise why not. The key
    /// is not stored.
    /// </summary>
    public static Task<string?> TestAsync(string providerId, string model, string key, CancellationToken cancellationToken) =>
        TestAsync(providerId, model, key, ApiConnection.Default, cancellationToken);

    internal static async Task<string?> TestAsync(string providerId, string model, string key, ApiConnection connection, CancellationToken cancellationToken)
    {
        var provider = ApiCatalog.Find(providerId) ?? throw new ArgumentException($"Unknown provider '{providerId}'.", nameof(providerId));
        var (http, guard) = CreateHttp(connection.TestServer);
        using var _ = http;
        using var client = CreateChatClient(provider, model, key, http);
        try
        {
            await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Reply with the word OK.")], new ChatOptions { ModelId = model, MaxOutputTokens = 1024 }, cancellationToken);
            return null;
        }
        catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
        {
            return Explain(provider, model, guard.LastStatus, ex, key);
        }
    }

    /// <summary>The text models this key can use, as the provider lists them (newest first when the provider says).</summary>
    public static Task<IReadOnlyList<string>> ListModelsAsync(string providerId, string key, CancellationToken cancellationToken) =>
        ListModelsAsync(providerId, key, ApiConnection.Default, cancellationToken);

    internal static async Task<IReadOnlyList<string>> ListModelsAsync(string providerId, string key, ApiConnection connection, CancellationToken cancellationToken)
    {
        var provider = ApiCatalog.Find(providerId) ?? throw new ArgumentException($"Unknown provider '{providerId}'.", nameof(providerId));
        var (http, guard) = CreateHttp(connection.TestServer);
        using var _ = http;
        List<string> ids;
        try
        {
            ids = provider.Id switch
            {
                ApiCatalog.AnthropicId => await ListAnthropicAsync(key, http, cancellationToken),
                ApiCatalog.OpenAIId => await ListOpenAIAsync(key, http, cancellationToken),
                _ => await ListGoogleAsync(key, http, cancellationToken), // ApiCatalog.GoogleId
            };
        }
        catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
        {
            throw new InvalidOperationException(Explain(provider, null, guard.LastStatus, ex, key));
        }

        return ids.Where(id => IsTextModel(provider.Id, id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A listing stops once it has more models than this (page by page, so a little more may come).</summary>
    private const int MaxListedModels = 500;

    /// <summary>Every model Anthropic lists for the key, page by page.</summary>
    private static async Task<List<string>> ListAnthropicAsync(string key, HttpClient http, CancellationToken cancellationToken)
    {
        var ids = new List<string>();
        var client = new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http };
        var page = await client.Models.List(new Anthropic.Models.Models.ModelListParams(), cancellationToken);
        while (true)
        {
            ids.AddRange(page.Items.Select(m => m.ID));
            if (!page.HasNext() || ids.Count > MaxListedModels)
            {
                return ids;
            }

            page = await page.Next(cancellationToken);
        }
    }

    /// <summary>Every model OpenAI lists for the key (one answer).</summary>
    private static async Task<List<string>> ListOpenAIAsync(string key, HttpClient http, CancellationToken cancellationToken)
    {
        var client = new OpenAIModelClient(new ApiKeyCredential(key), OpenAIOptions(http));
        var models = await client.GetModelsAsync(cancellationToken);
        return [.. models.Value.Select(m => m.Id)];
    }

    /// <summary>The models Google lists for the key that write ("generateContent"), without their "models/" prefix.</summary>
    private static async Task<List<string>> ListGoogleAsync(string key, HttpClient http, CancellationToken cancellationToken)
    {
        var ids = new List<string>();
        var client = CreateGoogle(key, http);
        var pager = await client.Models.ListAsync(new Google.GenAI.Types.ListModelsConfig { PageSize = 100 }, cancellationToken);
        await foreach (var model in pager.WithCancellation(cancellationToken))
        {
            if (model.SupportedActions?.Contains("generateContent") != false && model.Name is { } name)
            {
                ids.Add(name.StartsWith("models/", StringComparison.Ordinal) ? name["models/".Length..] : name);
            }

            if (ids.Count > MaxListedModels)
            {
                break;
            }
        }

        return ids;
    }

    /// <summary>Models that write text (not images, audio, embeddings...), going by their IDs.</summary>
    internal static bool IsTextModel(string provider, string id) => ApiCatalog.IsModelId(id) && provider switch
    {
        ApiCatalog.AnthropicId => id.StartsWith("claude-", StringComparison.OrdinalIgnoreCase),
        ApiCatalog.OpenAIId => id.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
        _ => id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id), // ApiCatalog.GoogleId
    };

    [GeneratedRegex("audio|realtime|image|tts|transcribe|search|embed|omni|live|video|robotics|computer", RegexOptions.IgnoreCase)]
    private static partial Regex NotText();

    internal Task<string> AskAsync(string system, string user, CancellationToken cancellationToken) =>
        AskJsonAsync(
            system,
            user,
            JsonSerializer.SerializeToElement(DetailsPrompt.Schema(limits: false)),
            "meeting_details",
            "Subject, tags, people and summary of a meeting.",
            AnswerTokens,
            cancellationToken);

    /// <summary>
    /// Asks the model, and returns its answer: JSON that follows <paramref name="schema"/>. Throws
    /// <see cref="InvalidOperationException"/> when the request fails (with why, never the key) and
    /// <see cref="InvalidDataException"/> when the model declined or was cut off.
    /// </summary>
    public async Task<string> AskJsonAsync(string system, string user, JsonElement schema, string schemaName, string schemaDescription, int maxTokens, CancellationToken cancellationToken)
    {
        var options = new ChatOptions
        {
            ModelId = _model,
            MaxOutputTokens = maxTokens,
            ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, schemaName, schemaDescription),
        };
        if (_provider.Id == ApiCatalog.AnthropicId && FallsBack(_model))
        {
            // A request a safety classifier declines is answered by another model in the same call, instead of failing.
            options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
            {
                Model = _model,
                MaxTokens = maxTokens,
                Messages = [],
                Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
                Fallbacks = new AnthropicBeta.Messages.Default(),
            };
        }

        ChatResponse response;
        try
        {
            response = await _client.GetResponseAsync([new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
        }
        catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
        {
            // Not the SDK's exception as the inner one: its message may hold part of the key, and logs write inner exceptions.
            throw new InvalidOperationException(Explain(_provider, _model, _guard.LastStatus, ex, _key));
        }

        if (response.FinishReason == ChatFinishReason.ContentFilter)
        {
            throw new InvalidDataException($"{_provider.Name} declined to answer about this meeting.");
        }

        if (response.FinishReason == ChatFinishReason.Length && !response.Text.Contains('}', StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{_model}'s answer was cut off.");
        }

        return response.Text;
    }

    /// <summary>Anthropic models that take a server-side fallback for declined requests.</summary>
    private static bool FallsBack(string model) =>
        model.StartsWith("claude-opus-5", StringComparison.OrdinalIgnoreCase) ||
        model.StartsWith("claude-sonnet-5-5", StringComparison.OrdinalIgnoreCase) ||
        model.StartsWith("claude-fable-5", StringComparison.OrdinalIgnoreCase);

    private const string AnthropicUrl = "https://api.anthropic.com";
    private static readonly Uri OpenAIUrl = new("https://api.openai.com/v1");
    private const string GoogleUrl = "https://generativelanguage.googleapis.com";

    /// <summary>The only hosts a key is ever sent to.</summary>
    internal static readonly IReadOnlySet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "api.anthropic.com",
        "api.openai.com",
        "generativelanguage.googleapis.com",
    };

    private static (HttpClient Http, Guard Guard) CreateHttp(Uri? testServer)
    {
        var guard = new Guard(testServer) { InnerHandler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) } };
        return (new HttpClient(guard) { Timeout = TimeSpan.FromMinutes(5) }, guard);
    }

    private static IChatClient CreateChatClient(ApiProvider provider, string model, string key, HttpClient http) => provider.Id switch
    {
        ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
        ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),
        _ => CreateGoogle(key, http).AsIChatClient(model), // ApiCatalog.GoogleId
    };

    private static OpenAIClientOptions OpenAIOptions(HttpClient http) => new()
    {
        Endpoint = OpenAIUrl,
        Transport = new HttpClientPipelineTransport(http),
    };

    private static GoogleClient CreateGoogle(string key, HttpClient http) => new(
        enterprise: false,
        vertexAI: false,
        apiKey: key,
        httpOptions: new Google.GenAI.Types.HttpOptions { BaseUrl = GoogleUrl },
        clientOptions: new Google.GenAI.Types.ClientOptions { HttpClientFactory = () => http });

    private static bool IsRequestFailure(Exception ex, CancellationToken cancellationToken) =>
        !(ex is OperationCanceledException && cancellationToken.IsCancellationRequested) && ex is not OutOfMemoryException;

    /// <summary>What went wrong, in words, without the key (some providers echo part of it back).</summary>
    internal static string Explain(ApiProvider provider, string? model, HttpStatusCode? status, Exception ex, string key)
    {
        var detail = Redact(ex.Message, key);
        detail = detail.Split('\n', 2)[0].Trim(); // the first line: some providers add JSON details below
        var badKey = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ||
                     (status == HttpStatusCode.BadRequest && ex.Message.Contains("API_KEY_INVALID", StringComparison.Ordinal)); // Google
        return status switch
        {
            { } code when badKey => $"{provider.Name} refused the API key ({(int)code}). Check it, or create a new one at {provider.KeysPage}.",
            HttpStatusCode.NotFound => $"{provider.Name} does not offer the model '{model}' to this key (404).",
            HttpStatusCode.TooManyRequests => $"{provider.Name} limited the requests or the account has no credit left (429). {detail}",
            HttpStatusCode.PaymentRequired => $"The {provider.Name} account has no credit left (402).",
            { } code when (int)code >= 500 => $"{provider.Name} is unavailable right now ({(int)code}); try again later.",
            { } code => $"{provider.Name} refused the request ({(int)code}): {detail}",
            null when ex is GuardException => detail,
            null => $"Could not reach {provider.Name}: {detail}",
        };
    }

    /// <summary>Removes the key, and anything shaped like a key, from a message.</summary>
    internal static string Redact(string message, string key)
    {
        if (key.Length > 0)
        {
            message = message.Replace(key, "[key]", StringComparison.Ordinal);
        }

        message = KeyLike().Replace(message, "[key]");
        return message.Length > 400 ? message[..400] + "…" : message;
    }

    [GeneratedRegex(@"(sk-[A-Za-z0-9_\-\*]{6,}|AIza[0-9A-Za-z_\-]{10,}|x-api-key[^,;\n]*)")]
    private static partial Regex KeyLike();

    /// <summary>A request to a host other than the providers' was refused.</summary>
    internal sealed class GuardException(string message) : HttpRequestException(message);

    /// <summary>
    /// Every request of the SDKs goes through here: only HTTPS to the providers' hosts (tests: their local fake), and
    /// the status of the last answer, to explain failures.
    /// </summary>
    private sealed class Guard(Uri? testServer) : DelegatingHandler
    {
        public HttpStatusCode? LastStatus { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
            {
                throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
            }

            if (testServer is not null)
            {
                request.RequestUri = new UriBuilder(uri) { Scheme = testServer.Scheme, Host = testServer.Host, Port = testServer.Port }.Uri;
            }

            var response = await base.SendAsync(request, cancellationToken);
            LastStatus = response.IsSuccessStatusCode ? null : response.StatusCode;
            return response;
        }
    }
}
