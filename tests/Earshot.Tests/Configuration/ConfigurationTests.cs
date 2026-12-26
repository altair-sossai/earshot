using Earshot.Core.Configuration;
using Earshot.Tests.Support;

namespace Earshot.Tests.Configuration;

public class ConfigPathTests
{
    [Fact]
    public void Set_parses_each_supported_type()
    {
        var options = new EarshotOptions();

        ConfigPath.Set(options, "Transcription.Language", "pt");
        ConfigPath.Set(options, "audio.keepaudio", "yes");
        ConfigPath.Set(options, "Trigger.GraceSeconds", "45");
        ConfigPath.Set(options, "Trigger.Mode", "continuous");
        ConfigPath.Set(options, "Trigger.IgnoredApps", "handy, discord ,  ");
        ConfigPath.Set(options, "Output.Format", "Text");

        Assert.Equal("pt", options.Transcription.Language);
        Assert.True(options.Audio.KeepAudio);
        Assert.Equal(45, options.Trigger.GraceSeconds);
        Assert.Equal(TriggerMode.Continuous, options.Trigger.Mode);
        Assert.Equal(["handy", "discord"], options.Trigger.IgnoredApps);
        Assert.Equal(OutputFormat.Text, options.Output.Format);
    }

    [Fact]
    public void Names_of_apps_are_set_and_shown_as_pairs()
    {
        var options = new EarshotOptions();

        ConfigPath.Set(options, "Output.AppNames", "ms-teams = Work calls, chrome=Browser");

        Assert.Equal("Work calls", options.Output.AppNames["ms-teams"]);
        Assert.Equal("ms-teams=Work calls, chrome=Browser", ConfigPath.Get(options, "Output.AppNames"));
        Assert.Throws<ArgumentException>(() => ConfigPath.Set(options, "Output.AppNames", "chrome"));
        ConfigPath.Set(options, "Output.AppNames", "");
        Assert.Empty(options.Output.AppNames);
    }

    [Fact]
    public void Empty_value_clears_optional_strings()
    {
        var options = new EarshotOptions();
        ConfigPath.Set(options, "Audio.MicDevice", "Headset");
        ConfigPath.Set(options, "Audio.MicDevice", "");
        Assert.Null(options.Audio.MicDevice);
    }

    [Theory]
    [InlineData("Nope.Language", "x")]
    [InlineData("Transcription.Nope", "x")]
    [InlineData("Language", "x")]
    [InlineData("Trigger.GraceSeconds", "abc")]
    [InlineData("Audio.KeepAudio", "maybe")]
    [InlineData("Trigger.Mode", "Sometimes")]
    public void Set_rejects_unknown_keys_and_bad_values(string key, string value) =>
        Assert.Throws<ArgumentException>(() => ConfigPath.Set(new EarshotOptions(), key, value));

    [Fact]
    public void List_exposes_every_section()
    {
        var keys = ConfigPath.List(new EarshotOptions()).Select(k => k.Key).ToList();
        Assert.Contains("Model.Name", keys);
        Assert.Contains("Transcription.Language", keys);
        Assert.Contains("Trigger.Mode", keys);
        Assert.Contains("Audio.CaptureSystemAudio", keys);
        Assert.Contains("Output.TranscriptsDir", keys);
        Assert.Contains("Updates.AutoInstall", keys);
    }
}

public class ConfigValidatorTests
{
    [Fact]
    public void Defaults_are_valid() => Assert.Empty(ConfigValidator.Validate(new EarshotOptions()));

    [Fact]
    public void Updates_are_looked_for_but_only_installed_when_the_user_asks()
    {
        var updates = EarshotOptions.ForNewInstall().Updates;

        Assert.True(updates.AutoCheck);
        Assert.False(updates.AutoInstall);
    }

    [Fact]
    public void The_details_are_written_on_this_computer_and_each_provider_starts_with_its_best_model()
    {
        var details = new DetailsOptions();

        Assert.Equal(
            ("local", "claude-opus-5-5", "gpt-6.2-astra", "gemini-3.8-flash"),
            (details.Provider, details.AnthropicModel, details.OpenAIModel, details.GoogleModel));
        Assert.False(details.UsesApi);
        Assert.Equal(
            ["claude-opus-5-5", "gpt-6.2-astra", "gemini-3.8-flash", "qwen3.5-4b", "qwen3.5-4b"],
            new[] { "anthropic", "openai", "google", "local", "nobody" }.Select(details.ApiModel));
    }

    [Theory]
    [InlineData("portuguese")]
    [InlineData("")]
    [InlineData("p1")]
    public void Rejects_bad_language(string language)
    {
        var options = new EarshotOptions();
        options.Transcription.Language = language;
        Assert.NotEmpty(ConfigValidator.Validate(options));
    }

    [Fact]
    public void Rejects_unknown_runtime_and_template_token_and_repository()
    {
        var options = new EarshotOptions();
        options.Model.Runtimes = ["Metal9000"];
        options.Output.FileNameTemplate = "{date}/{whatever}";
        options.Updates.Repository = "not-a-repo";

        var errors = ConfigValidator.Validate(options);

        Assert.Contains(errors, e => e.Contains("Metal9000", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("FileNameTemplate", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Repository", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_problem_is_listed_in_the_order_of_the_settings()
    {
        var options = new EarshotOptions();
        options.Model.Name = "";
        options.Model.Path = null;
        options.Model.Runtimes = [];
        options.Model.Threads = -1;
        options.Model.GpuDevice = -2;
        options.Transcription.BeamSize = 0;
        options.Transcription.Language = "portuguese";
        options.Transcription.Speakers = -1;
        options.Transcription.DiarizationWindowMinutes = 1;
        options.Transcription.DiarizationThreshold = 0;
        options.Output.SpeakerLabelTemplate = "Speaker";
        options.Output.TranscriptAudio = ["Everyone"];
        options.Retention.Days = -1;
        options.Trigger.PollSeconds = 0;
        options.Trigger.StartSeconds = -1;
        options.Trigger.GraceSeconds = -1;
        options.Trigger.MinSessionSeconds = -1;
        options.Trigger.ChunkMinutes = 0;
        options.Output.TranscriptsDir = "";
        options.Output.AudioDir = " ";
        options.Output.FileNameTemplate = "";
        options.Screenshots.Enabled = true;
        options.Screenshots.Hotkey = "Nope+Q";
        options.Details.Model = "nope";
        options.Details.Provider = "nobody";
        options.Details.OpenAIModel = "not an id!";
        options.Updates.CheckIntervalHours = 0;
        options.Updates.Repository = "earshot";
        Assert.False(Earshot.Core.Platform.Hotkey.TryParse(options.Screenshots.Hotkey, out _, out var hotkeyError));

        Assert.Equal(
            [
                "Model.Name or Model.Path must be set.",
                "Model.Runtimes must contain at least one runtime.",
                "Model.Threads must be 0 (auto) or positive.",
                "Model.GpuDevice must be -1 (automatic) or a GPU index (0, 1...).",
                "Transcription.BeamSize must be between 1 (greedy, default) and 10.",
                "Transcription.Language must be 'auto' or an ISO 639-1 code such as 'pt' or 'en'.",
                "Transcription.Speakers must be between 0 (automatic) and 20.",
                "Transcription.DiarizationWindowMinutes must be 0 (whole track) or between 2 and 240 (default 10).",
                "Transcription.DiarizationThreshold must be between 0 and 2 (default 0.5).",
                "Output.SpeakerLabelTemplate must contain {n}, e.g. \"Speaker {n}\".",
                "Output.TranscriptAudio: unknown audio 'Everyone'. Valid: Meeting, Me, Others (or empty for none).",
                "Retention.Days must be between 0 (keep forever) and 3650.",
                "Trigger.PollSeconds must be between 1 and 60.",
                "Trigger.StartSeconds must be between 0 and 600.",
                "Trigger.GraceSeconds must be between 0 and 600.",
                "Trigger.MinSessionSeconds must not be negative.",
                "Trigger.ChunkMinutes must be between 1 and 240.",
                "Output.TranscriptsDir must be set.",
                "Output.AudioDir must be set.",
                "Output.FileNameTemplate must be set.",
                $"Screenshots.Hotkey is invalid: {hotkeyError}.",
                "Details.Model: unknown language model 'nope'. Valid: qwen3.5-4b, gemma-4-e4b, qwen3.5-9b.",
                "Details.Provider: unknown provider 'nobody'. Valid: local, anthropic, openai, google.",
                "Details.OpenAIModel must be a model ID such as the ones in 'earshot details models' (letters, digits and . _ - : /).",
                "Updates.CheckIntervalHours must be between 1 and 720.",
                "Updates.Repository must look like 'owner/name'.",
            ],
            ConfigValidator.Validate(options));
    }

    [Theory]
    [InlineData("Transcription.BeamSize", 11, "Transcription.BeamSize must be between 1 (greedy, default) and 10.")]
    [InlineData("Transcription.Speakers", 21, "Transcription.Speakers must be between 0 (automatic) and 20.")]
    [InlineData("Transcription.DiarizationWindowMinutes", 241, "Transcription.DiarizationWindowMinutes must be 0 (whole track) or between 2 and 240 (default 10).")]
    [InlineData("Retention.Days", 3651, "Retention.Days must be between 0 (keep forever) and 3650.")]
    [InlineData("Trigger.PollSeconds", 61, "Trigger.PollSeconds must be between 1 and 60.")]
    [InlineData("Trigger.StartSeconds", 601, "Trigger.StartSeconds must be between 0 and 600.")]
    [InlineData("Trigger.GraceSeconds", 601, "Trigger.GraceSeconds must be between 0 and 600.")]
    [InlineData("Trigger.ChunkMinutes", 241, "Trigger.ChunkMinutes must be between 1 and 240.")]
    [InlineData("Updates.CheckIntervalHours", 721, "Updates.CheckIntervalHours must be between 1 and 720.")]
    public void Ranges_are_checked_at_both_ends(string key, int tooBig, string error)
    {
        var options = new EarshotOptions();
        ConfigPath.Set(options, key, (tooBig - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Empty(ConfigValidator.Validate(options));

        ConfigPath.Set(options, key, tooBig.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal([error], ConfigValidator.Validate(options));
    }
}

public class ConfigStoreTests
{
    [Fact]
    public void Missing_file_returns_defaults()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        Assert.False(store.Exists);
        Assert.Equal("large-v3-q5_0", store.Load().Model.Name);
    }

    [Fact]
    public void Round_trips_and_accepts_comments()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("nested", "config.json"));
        var options = new EarshotOptions();
        options.Transcription.Language = "pt";
        options.Trigger.Mode = TriggerMode.Continuous;
        store.Save(options);

        var json = File.ReadAllText(store.Path);
        Assert.Contains("\"Continuous\"", json, StringComparison.Ordinal);
        File.WriteAllText(store.Path, "// comment\n" + json);

        var loaded = store.Load();
        Assert.Equal("pt", loaded.Transcription.Language);
        Assert.Equal(TriggerMode.Continuous, loaded.Trigger.Mode);
    }

    [Fact]
    public void Invalid_json_raises_a_readable_error()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        File.WriteAllText(store.Path, "{ not json");
        var ex = Assert.Throws<InvalidOperationException>(store.Load);
        Assert.Contains(store.Path, ex.Message, StringComparison.Ordinal);
    }
}

public class FileNameTemplateTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 14, 5, 9, TimeSpan.FromHours(-3));

    [Fact]
    public void Renders_default_template()
    {
        var path = FileNameTemplate.Render("{date:yyyy-MM-dd}/{time:HHmm}-{app}", Start, "chrome");
        Assert.Equal(Path.Combine("2026-12-02", "1405-chrome"), path);
    }

    [Fact]
    public void Tokens_without_format_use_defaults() =>
        Assert.Equal("2026-12-02 1405 x", FileNameTemplate.Render("{date} {time} {app}", Start, "x"));

    [Fact]
    public void Sanitizes_invalid_characters_and_traversal()
    {
        var path = FileNameTemplate.Render("../{app}/..", Start, "a:b*c?");
        Assert.DoesNotContain("..", path, StringComparison.Ordinal);
        Assert.Contains("a_b_c_", path, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_token_throws() =>
        Assert.Throws<FormatException>(() => FileNameTemplate.Render("{nope}", Start, "x"));

    [Fact]
    public void MakeUnique_appends_a_counter()
    {
        using var temp = new TempDirectory();
        var basePath = temp.Combine("meeting");
        File.WriteAllText(basePath + ".md", "");
        File.WriteAllText(basePath + "-2.md", "");
        Assert.Equal(basePath + "-3.md", FileNameTemplate.MakeUnique(basePath, ".md"));
    }
}

public class KernelObjectNameTests
{
    [Fact]
    public void Installed_copy_keeps_the_historical_names()
    {
        Assert.Equal(@"Local\Earshot.Run", EarshotPaths.KernelObjectName("Run", home: null));
        Assert.Equal(@"Local\Earshot.Stop", EarshotPaths.KernelObjectName("Stop", home: null));
    }

    [Fact]
    public void Each_data_folder_gets_its_own_names()
    {
        var a = EarshotPaths.KernelObjectName("Run", @"C:\EarshotA");
        var b = EarshotPaths.KernelObjectName("Run", @"C:\EarshotB");

        Assert.StartsWith(@"Local\Earshot.Run.", a);
        Assert.NotEqual(a, b);
        Assert.NotEqual(@"Local\Earshot.Run", a);
        Assert.Equal(a, EarshotPaths.KernelObjectName("Run", @"c:\earshota\"));
    }
}

public class TitleTemplateTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 14, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Title_token_adds_the_meeting_name_or_disappears()
    {
        Assert.Equal(Path.Combine("2026-12-02", "1400-ms-teams-sprint-review"), FileNameTemplate.Render(FileNameTemplate.Default, Start, "ms-teams", "Sprint Review"));
        Assert.Equal(Path.Combine("2026-12-02", "1400-ms-teams"), FileNameTemplate.Render(FileNameTemplate.Default, Start, "ms-teams", null));
        Assert.Equal("sprint-review", FileNameTemplate.Render("{title}", Start, "x", "Sprint Review"));
    }

    [Fact]
    public void The_old_default_template_follows_the_new_one()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        var options = new EarshotOptions();
        options.Output.FileNameTemplate = FileNameTemplate.LegacyDefault;
        store.Save(options);
        Assert.Equal(FileNameTemplate.Default, store.Load().Output.FileNameTemplate);

        options.Output.FileNameTemplate = "{app}/{date}";
        store.Save(options);
        Assert.Equal("{app}/{date}", store.Load().Output.FileNameTemplate);
    }
}
