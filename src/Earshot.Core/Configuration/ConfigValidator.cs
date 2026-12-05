namespace Earshot.Core.Configuration;

public static class ConfigValidator
{
    private static readonly string[] KnownRuntimes = ["Cuda", "Cuda12", "Vulkan", "Cpu", "CpuNoAvx"];

    public static IReadOnlyList<string> Validate(EarshotOptions options)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Model.Name) && string.IsNullOrWhiteSpace(options.Model.Path))
        {
            errors.Add("Model.Name or Model.Path must be set.");
        }

        if (options.Model.Runtimes.Count == 0)
        {
            errors.Add("Model.Runtimes must contain at least one runtime.");
        }

        foreach (var runtime in options.Model.Runtimes)
        {
            if (!KnownRuntimes.Contains(runtime, StringComparer.OrdinalIgnoreCase))
            {
                errors.Add($"Model.Runtimes: unknown runtime '{runtime}'. Valid: {string.Join(", ", KnownRuntimes)}.");
            }
        }

        if (options.Model.Threads < 0)
        {
            errors.Add("Model.Threads must be 0 (auto) or positive.");
        }

        if (options.Model.GpuDevice < -1)
        {
            errors.Add("Model.GpuDevice must be -1 (automatic) or a GPU index (0, 1...).");
        }

        if (options.Transcription.BeamSize is < 1 or > 10)
        {
            errors.Add("Transcription.BeamSize must be between 1 (greedy, default) and 10.");
        }

        var language = options.Transcription.Language;
        if (string.IsNullOrWhiteSpace(language) ||
            (!language.Equals("auto", StringComparison.OrdinalIgnoreCase) && (language.Length is < 2 or > 3 || !language.All(char.IsAsciiLetter))))
        {
            errors.Add("Transcription.Language must be 'auto' or an ISO 639-1 code such as 'pt' or 'en'.");
        }

        if (options.Transcription.Speakers is < 0 or > 20)
        {
            errors.Add("Transcription.Speakers must be between 0 (automatic) and 20.");
        }

        if (options.Transcription.DiarizationWindowMinutes is < 0 or (> 0 and < 2) or > 240)
        {
            errors.Add("Transcription.DiarizationWindowMinutes must be 0 (whole track) or between 2 and 240 (default 10).");
        }

        if (options.Transcription.DiarizationThreshold is <= 0 or >= 2)
        {
            errors.Add("Transcription.DiarizationThreshold must be between 0 and 2 (default 0.5).");
        }

        if (!options.Output.SpeakerLabelTemplate.Contains("{n}", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Output.SpeakerLabelTemplate must contain {n}, e.g. \"Speaker {n}\".");
        }

        foreach (var kind in options.Output.TranscriptAudio)
        {
            if (!TranscriptAudioKinds.All.Contains(kind, StringComparer.OrdinalIgnoreCase))
            {
                errors.Add($"Output.TranscriptAudio: unknown audio '{kind}'. Valid: {string.Join(", ", TranscriptAudioKinds.All)} (or empty for none).");
            }
        }

        if (options.Retention.Days is < 0 or > 3650)
        {
            errors.Add("Retention.Days must be between 0 (keep forever) and 3650.");
        }

        if (options.Trigger.PollSeconds is < 1 or > 60)
        {
            errors.Add("Trigger.PollSeconds must be between 1 and 60.");
        }

        if (options.Trigger.StartSeconds is < 0 or > 600)
        {
            errors.Add("Trigger.StartSeconds must be between 0 and 600.");
        }

        if (options.Trigger.GraceSeconds is < 0 or > 600)
        {
            errors.Add("Trigger.GraceSeconds must be between 0 and 600.");
        }

        if (options.Trigger.MinSessionSeconds < 0)
        {
            errors.Add("Trigger.MinSessionSeconds must not be negative.");
        }

        if (options.Trigger.ChunkMinutes is < 1 or > 240)
        {
            errors.Add("Trigger.ChunkMinutes must be between 1 and 240.");
        }

        if (string.IsNullOrWhiteSpace(options.Output.TranscriptsDir))
        {
            errors.Add("Output.TranscriptsDir must be set.");
        }

        if (string.IsNullOrWhiteSpace(options.Output.AudioDir))
        {
            errors.Add("Output.AudioDir must be set.");
        }

        if (string.IsNullOrWhiteSpace(options.Output.FileNameTemplate))
        {
            errors.Add("Output.FileNameTemplate must be set.");
        }
        else
        {
            try
            {
                _ = FileNameTemplate.Render(options.Output.FileNameTemplate, DateTimeOffset.Now, "app");
            }
            catch (FormatException ex)
            {
                errors.Add($"Output.FileNameTemplate is invalid: {ex.Message}");
            }
        }

        if (options.Screenshots.Enabled && !Platform.Hotkey.TryParse(options.Screenshots.Hotkey, out _, out var hotkeyError))
        {
            errors.Add($"Screenshots.Hotkey is invalid: {hotkeyError}.");
        }

        if (Details.DetailsCatalog.Find(options.Details.Model) is null)
        {
            errors.Add($"Details.Model: unknown language model '{options.Details.Model}'. Valid: {string.Join(", ", Details.DetailsCatalog.Models.Select(m => m.Name))}.");
        }

        if (!Details.ApiCatalog.IsProvider(options.Details.Provider))
        {
            errors.Add($"Details.Provider: unknown provider '{options.Details.Provider}'. Valid: {Details.ApiCatalog.Local}, {string.Join(", ", Details.ApiCatalog.Providers.Select(p => p.Id))}.");
        }

        foreach (var (key, model) in new[] { ("AnthropicModel", options.Details.AnthropicModel), ("OpenAIModel", options.Details.OpenAIModel), ("GoogleModel", options.Details.GoogleModel) })
        {
            if (!Details.ApiCatalog.IsModelId(model))
            {
                errors.Add($"Details.{key} must be a model ID such as the ones in 'earshot details models' (letters, digits and . _ - : /).");
            }
        }

        if (options.Updates.CheckIntervalHours is < 1 or > 24 * 30)
        {
            errors.Add("Updates.CheckIntervalHours must be between 1 and 720.");
        }

        if (options.Updates.Repository.Split('/') is not [{ Length: > 0 }, { Length: > 0 }])
        {
            errors.Add("Updates.Repository must look like 'owner/name'.");
        }

        return errors;
    }
}
