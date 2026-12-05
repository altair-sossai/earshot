using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Platform;
using Earshot.Tests.Support;

namespace Earshot.Tests.Details;

/// <summary>The AI providers' settings: the key vault, the catalog of models and the configuration.</summary>
public class ApiSettingsTests
{
    private const string Key = "sk-ant-test-0123456789abcdefWXYZ";

    [Fact]
    public void The_vault_keeps_keys_in_the_credential_manager_apart_per_provider()
    {
        var vault = new ApiKeyVault("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            Assert.Null(vault.Read(ApiCatalog.AnthropicId));
            Assert.Null(vault.Hint(ApiCatalog.AnthropicId));
            Assert.Null(vault.TryHint(ApiCatalog.AnthropicId));
            Assert.False(vault.Remove(ApiCatalog.AnthropicId));

            vault.Save(ApiCatalog.AnthropicId, "  " + Key + "\n");
            Assert.Equal(Key, vault.Read(ApiCatalog.AnthropicId));
            Assert.Equal("…WXYZ", vault.Hint(ApiCatalog.AnthropicId));
            Assert.Equal("…WXYZ", vault.TryHint(ApiCatalog.AnthropicId)); // only the end of the key, never the key
            Assert.False(vault.Has(ApiCatalog.OpenAIId));

            vault.Save(ApiCatalog.AnthropicId, Key + "2");
            Assert.Equal(Key + "2", vault.Read(ApiCatalog.AnthropicId));
            Assert.True(vault.Remove(ApiCatalog.AnthropicId));
            Assert.False(vault.Has(ApiCatalog.AnthropicId));
        }
        finally
        {
            vault.Remove(ApiCatalog.AnthropicId);
        }
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("short-key", "too short")]
    [InlineData("sk-ant 0123456789abcdef", "spaces")]
    [InlineData("sk-ant-0123456789abcdéf", "characters")]
    public void The_vault_refuses_what_is_not_a_key(string key, string problem)
    {
        var vault = new ApiKeyVault("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);
        var error = Assert.Throws<ArgumentException>(() => vault.Save(ApiCatalog.OpenAIId, key));
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
        Assert.Null(vault.Read(ApiCatalog.OpenAIId));
        Assert.Contains("too long", ApiKeyVault.Problem(new string('k', ApiKeyVault.MaxKeyLength + 1)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_with_its_own_home_has_its_own_vault()
    {
        Assert.Equal("Earshot", EarshotPaths.InstanceName("Earshot", null));
        var copy = EarshotPaths.InstanceName("Earshot", @"C:\Temp\earshot-copy");
        Assert.StartsWith("Earshot.", copy, StringComparison.Ordinal);
        Assert.Equal(copy, EarshotPaths.InstanceName("Earshot", @"C:\Temp\earshot-copy"));
        Assert.NotEqual(copy, EarshotPaths.InstanceName("Earshot", @"C:\Temp\other"));
        Assert.Equal(@"Local\Earshot.Recorder", EarshotPaths.KernelObjectName("Recorder", null));
        Assert.Equal("anthropic", new ApiKeyVault("Earshot").TargetOf("anthropic")[("Earshot/".Length)..]);
    }

    [Fact]
    public void Every_provider_has_a_default_model_in_its_list_and_sane_prices()
    {
        Assert.Equal(["anthropic", "openai", "google"], ApiCatalog.Providers.Select(p => p.Id));
        foreach (var provider in ApiCatalog.Providers)
        {
            Assert.NotNull(provider.Find(provider.DefaultModel));
            Assert.StartsWith("https://", provider.KeysPage, StringComparison.Ordinal);
            Assert.Contains(provider.Models, m => m.Tier == ApiModelTier.Best);
            Assert.Contains(provider.Models, m => m.Tier == ApiModelTier.Cheapest);
            Assert.All(provider.Models, m =>
            {
                Assert.True(ApiCatalog.IsModelId(m.Id));
                Assert.True(ApiDetails.IsTextModel(provider.Id, m.Id));
                Assert.InRange(m.HourCost, 0.001m, 1m);
            });
        }

        Assert.Equal("US$ 0.10", ApiCatalog.Anthropic.Find("claude-opus-5-5")!.HourCostText(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("US$ 0.003", ApiCatalog.Anthropic.Find("claude-haiku-5-5")!.HourCostText(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(ApiCatalog.IsProvider("Local") && ApiCatalog.IsProvider("OPENAI"));
        Assert.False(ApiCatalog.IsProvider("mistral"));
        Assert.False(ApiCatalog.IsModelId("gpt 6"));
        Assert.False(ApiCatalog.IsModelId(new string('a', 101)));
    }

    [Fact]
    public void The_options_keep_a_model_per_provider_and_validate_them()
    {
        var options = new EarshotOptions();
        Assert.Equal(ApiCatalog.Local, options.Details.Provider);
        Assert.False(options.Details.UsesApi);
        Assert.Equal("gemini-3.8-flash", options.Details.ApiModel(ApiCatalog.GoogleId));
        Assert.Empty(ConfigValidator.Validate(options));

        options.Details.Provider = "OpenAI";
        options.Details.SetApiModel(ApiCatalog.OpenAIId, "gpt-6-luna");
        Assert.True(options.Details.UsesApi);
        Assert.Equal("gpt-6-luna", options.Details.ApiModel("openai"));
        Assert.Equal("claude-opus-5-5", options.Details.ApiModel(ApiCatalog.AnthropicId));
        Assert.Empty(ConfigValidator.Validate(options));

        options.Details.Provider = "mistral";
        options.Details.GoogleModel = "gemini 4";
        var errors = ConfigValidator.Validate(options);
        Assert.Contains(errors, e => e.StartsWith("Details.Provider", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Details.GoogleModel", StringComparison.Ordinal));
    }

    [Fact]
    public void The_config_file_has_the_provider_and_models_but_never_a_key()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        var options = new EarshotOptions();
        options.Details.Provider = ApiCatalog.AnthropicId;
        options.Details.AnthropicModel = "claude-sonnet-5-5";
        store.Save(options);

        var text = File.ReadAllText(store.Path);
        Assert.Contains("\"Provider\": \"anthropic\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("UsesApi", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Key", text.Replace("ApiKeys", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal("claude-sonnet-5-5", store.Load().Details.AnthropicModel);
    }

    [Fact]
    public void Details_remember_which_provider_wrote_them()
    {
        using var temp = new TempDirectory();
        var transcript = temp.Combine("meeting.md");
        File.WriteAllText(transcript, "# Transcript\n");

        MeetingDetailsFile.Write(transcript, MeetingDetails.Clean("Subject", ["Tag"], ["Ana"], "Summary.", ApiCatalog.GoogleId, "gemini-3.8-flash"));
        var read = MeetingDetailsFile.Read(transcript)!;
        Assert.Equal((ApiCatalog.GoogleId, "gemini-3.8-flash"), (read.Source, read.Model));
        Assert.True(DetailsSource.IsApi(read.Source));

        MeetingDetailsFile.Write(transcript, MeetingDetails.Clean("Subject", [], [], null, DetailsSource.Local, "qwen3.5-4b"));
        Assert.DoesNotContain("source", File.ReadAllText(MeetingDetailsFile.PathOf(transcript)), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(DetailsSource.Local, MeetingDetailsFile.Read(transcript)!.Source);
        Assert.False(DetailsSource.IsApi(DetailsSource.Local) || DetailsSource.IsApi(DetailsSource.Agent));

        // A hand-edited file cannot claim to be the agent's, or carry anything odd as its source.
        foreach (var source in new[] { "agent", "../../x", new string('a', 60) })
        {
            File.WriteAllText(MeetingDetailsFile.PathOf(transcript), $$"""{"subject":"S","tags":[],"people":[],"source":"{{source}}"}""");
            Assert.Equal(DetailsSource.Local, MeetingDetailsFile.Read(transcript)!.Source);
        }
    }

    [Fact]
    public void Removing_a_missing_key_from_a_vault_is_not_an_error() =>
        Assert.False(new ApiKeyVault("EarshotTests.none").Remove("nobody"));
}
