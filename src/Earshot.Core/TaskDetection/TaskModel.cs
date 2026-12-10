using System.Text.Json;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Platform;

namespace Earshot.Core.TaskDetection;

/// <summary>The language model that reads the meeting: an AI provider's API, or the one on this computer.</summary>
public interface ITaskModel : IAsyncDisposable
{
    /// <summary>"Claude Haiku 5.5 (anthropic)", for the logs and the report.</summary>
    string Name { get; }

    /// <summary>The answer (JSON of <see cref="TaskPrompt.Schema"/>) to the system and user prompts.</summary>
    Task<string> AskAsync(string system, string user, CancellationToken cancellationToken);
}

/// <summary>Creates the model chosen in the settings, and says why it cannot be used.</summary>
public static class TaskModels
{
    /// <summary>The provider that reads the meeting ("local", "anthropic"...): the settings' own, or the meeting details' one.</summary>
    public static string Provider(EarshotOptions options) => options.TaskDetection.ResolveProvider(options.Details);

    /// <summary>Whether the meeting is read by the language model on this computer (not an API).</summary>
    public static bool IsLocal(EarshotOptions options) => Provider(options).Equals(ApiCatalog.Local, StringComparison.OrdinalIgnoreCase);

    /// <summary>The model ID used with the provider (or the local model's name).</summary>
    public static string ModelId(EarshotOptions options)
    {
        var provider = Provider(options);
        return provider.Equals(ApiCatalog.Local, StringComparison.OrdinalIgnoreCase) ? options.Details.Model : options.TaskDetection.ApiModel(provider);
    }

    /// <summary>Why the model cannot be used now (no key, not downloaded), or null when it can.</summary>
    public static string? Problem(EarshotOptions options, ApiKeyVault? vault = null)
    {
        var provider = Provider(options);
        if (provider.Equals(ApiCatalog.Local, StringComparison.OrdinalIgnoreCase))
        {
            var missing = DetailsCatalog.Missing(options);
            return missing.Count == 0 ? null : $"the language model on this computer is not downloaded ({string.Join(", ", missing.Select(m => m.Name))}): see the AI summaries page";
        }

        return ApiDetails.Problem(provider, vault);
    }

    public static async Task<ITaskModel> CreateAsync(EarshotOptions options, CancellationToken cancellationToken, ApiKeyVault? vault = null)
    {
        var provider = Provider(options);
        if (provider.Equals(ApiCatalog.Local, StringComparison.OrdinalIgnoreCase))
        {
            var model = DetailsCatalog.Find(options.Details.Model) ?? throw new InvalidOperationException($"Unknown language model '{options.Details.Model}'.");
            var server = await LlamaServer.StartAsync(
                DetailsCatalog.ServerPath(options.Model),
                DetailsCatalog.ModelPath(options.Model, model),
                options.Details.UseGpu,
                LocalContextSize,
                cancellationToken);
            return new LocalTaskModel(server, model.Name);
        }

        var modelId = options.TaskDetection.ApiModel(provider);
        return new ApiTaskModel(ApiDetails.Create(options, provider, modelId, vault));
    }

    /// <summary>Tokens the local model reads at once: a few minutes of meeting and the instructions.</summary>
    private const int LocalContextSize = 8_192;

    private sealed class ApiTaskModel(ApiDetails api) : ITaskModel
    {
        private static readonly JsonElement Schema = JsonSerializer.SerializeToElement(TaskPrompt.Schema());

        public string Name => $"{ApiCatalog.Find(api.ProviderId)?.Find(api.Model)?.Name ?? api.Model} ({api.ProviderId})";

        public Task<string> AskAsync(string system, string user, CancellationToken cancellationToken) =>
            api.AskJsonAsync(system, user, Schema, "meeting_tasks", "Tasks that came up in the new lines of a meeting.", TaskPrompt.AnswerTokens, cancellationToken);

        public ValueTask DisposeAsync()
        {
            api.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class LocalTaskModel(LlamaServer server, string name) : ITaskModel
    {
        public string Name => $"{name} (local)";

        public Task<string> AskAsync(string system, string user, CancellationToken cancellationToken) =>
            server.CompleteJsonAsync(system, user, TaskPrompt.Schema(), 1_500, cancellationToken);

        public ValueTask DisposeAsync() => server.DisposeAsync();
    }
}
