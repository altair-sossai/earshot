using System.Globalization;

namespace Earshot.Core.Details;

/// <summary>How a model compares with the others of its provider.</summary>
public enum ApiModelTier
{
    Best,
    Balanced,
    Cheapest,
}

/// <summary>A model of an AI provider that can write meeting details, with its price in US$ per million tokens.</summary>
public sealed record ApiModel(string Id, string Name, ApiModelTier Tier, decimal InputPrice, decimal OutputPrice)
{
    /// <summary>Tokens of a one-hour meeting (the transcript and the instructions) and of the answer (with the model's reasoning).</summary>
    public const int HourInputTokens = 15_000;

    public const int HourOutputTokens = 2_000;

    /// <summary>About what one hour of meeting costs, in US$.</summary>
    public decimal HourCost => (HourInputTokens * InputPrice + HourOutputTokens * OutputPrice) / 1_000_000m;

    /// <summary>"US$ 0.10", "US$ 0.004".</summary>
    public string HourCostText(CultureInfo culture) => "US$ " + HourCost.ToString(HourCost >= 0.01m ? "0.00" : "0.000", culture);
}

/// <summary>An AI provider whose API can write meeting details.</summary>
public sealed record ApiProvider(string Id, string Name, string KeysPage, string DefaultModel, IReadOnlyList<ApiModel> Models)
{
    public ApiModel? Find(string? model) => Models.FirstOrDefault(m => m.Id.Equals(model, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The AI providers and their best-known models (prices from the providers' pages, December 2026). Any other model the
/// provider offers can be used by its ID too; the list only makes the common choice easy.
/// </summary>
public static class ApiCatalog
{
    /// <summary>"Details.Provider" for the language model on this computer.</summary>
    public const string Local = "local";

    public const string AnthropicId = "anthropic";
    public const string OpenAIId = "openai";
    public const string GoogleId = "google";

    public static readonly ApiProvider Anthropic = new(
        AnthropicId,
        "Anthropic (Claude)",
        "https://console.anthropic.com/settings/keys",
        "claude-opus-5-5",
        [
            new("claude-opus-5-5", "Claude Opus 5.5", ApiModelTier.Best, 4.00m, 20.00m),
            new("claude-sonnet-5-5", "Claude Sonnet 5.5", ApiModelTier.Balanced, 2.00m, 10.00m),
            new("claude-haiku-5-5", "Claude Haiku 5.5", ApiModelTier.Cheapest, 0.10m, 0.50m),
        ]);

    public static readonly ApiProvider OpenAI = new(
        OpenAIId,
        "OpenAI (GPT)",
        "https://platform.openai.com/api-keys",
        "gpt-6.2-astra",
        [
            new("gpt-6.2-astra", "GPT-6.2 Astra", ApiModelTier.Best, 8.00m, 40.00m),
            new("gpt-6.2-sol", "GPT-6.2 Sol", ApiModelTier.Balanced, 2.00m, 10.00m),
            new("gpt-6.1-terra", "GPT-6.1 Terra", ApiModelTier.Balanced, 1.00m, 5.00m),
            new("gpt-6-luna", "GPT-6 Luna", ApiModelTier.Cheapest, 0.10m, 0.50m),
        ]);

    public static readonly ApiProvider Google = new(
        GoogleId,
        "Google (Gemini)",
        "https://aistudio.google.com/apikey",
        "gemini-3.8-flash",
        [
            new("gemini-4-carbon", "Gemini 4 Carbon", ApiModelTier.Best, 4.00m, 20.00m),
            new("gemini-4-hydrogen", "Gemini 4 Hydrogen", ApiModelTier.Balanced, 1.50m, 7.50m),
            new("gemini-3.8-flash", "Gemini 3.8 Flash", ApiModelTier.Balanced, 1.50m, 7.50m),
            new("gemini-3.5-flash-lite", "Gemini 3.5 Flash-Lite", ApiModelTier.Cheapest, 0.30m, 2.50m),
        ]);

    public static IReadOnlyList<ApiProvider> Providers { get; } = [Anthropic, OpenAI, Google];

    public static ApiProvider? Find(string? provider) => Providers.FirstOrDefault(p => p.Id.Equals(provider, StringComparison.OrdinalIgnoreCase));

    public static bool IsProvider(string? value) => value is not null && (value.Equals(Local, StringComparison.OrdinalIgnoreCase) || Find(value) is not null);

    /// <summary>Whether <paramref name="model"/> can be a model ID (any provider's: letters, digits and . _ - : /).</summary>
    public static bool IsModelId(string? model) =>
        model is { Length: > 0 and <= 100 } && model.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or ':' or '/');
}
