namespace Earshot.Core.Configuration;

public static class ConfigValidator
{
    private static readonly string[] KnownRuntimes = ["Cuda", "Cuda12", "Vulkan", "Cpu", "CpuNoAvx"];

    /// <summary>What is wrong with <paramref name="options"/>, one message per problem, in the order of the settings.</summary>
    public static IReadOnlyList<string> Validate(EarshotOptions options)
    {
        var errors = new List<string>();
        ValidateModel(errors, options.Model);
        ValidateTranscription(errors, options.Transcription);
        ValidateTranscriptContent(errors, options.Output);
        CheckRange(errors, "Retention.Days", options.Retention.Days, 0, 3650, "keep forever");
        ValidateTrigger(errors, options.Trigger);
        ValidateFolders(errors, options.Output);
        if (options.Screenshots.Enabled && !Platform.Hotkey.TryParse(options.Screenshots.Hotkey, out _, out var hotkeyError))
        {
            errors.Add($"Screenshots.Hotkey is invalid: {hotkeyError}.");
        }

        ValidateDetails(errors, options.Details);
        ValidateTaskDetection(errors, options.TaskDetection, options.Screenshots);
        ValidateUpdates(errors, options.Updates);
        return errors;
    }

    /// <summary>"<paramref name="key"/> must be between <paramref name="min"/> (<paramref name="minNote"/>) and <paramref name="max"/>." when out of range.</summary>
    private static void CheckRange(List<string> errors, string key, int value, int min, int max, string? minNote = null)
    {
        if (value < min || value > max)
        {
            errors.Add($"{key} must be between {min}{(minNote is null ? "" : $" ({minNote})")} and {max}.");
        }
    }

    private static void ValidateModel(List<string> errors, ModelOptions model)
    {
        if (string.IsNullOrWhiteSpace(model.Name) && string.IsNullOrWhiteSpace(model.Path))
        {
            errors.Add("Model.Name or Model.Path must be set.");
        }

        if (model.Runtimes.Count == 0)
        {
            errors.Add("Model.Runtimes must contain at least one runtime.");
        }

        foreach (var runtime in model.Runtimes)
        {
            if (!KnownRuntimes.Contains(runtime, StringComparer.OrdinalIgnoreCase))
            {
                errors.Add($"Model.Runtimes: unknown runtime '{runtime}'. Valid: {string.Join(", ", KnownRuntimes)}.");
            }
        }

        if (model.Threads < 0)
        {
            errors.Add("Model.Threads must be 0 (auto) or positive.");
        }

        if (model.GpuDevice < -1)
        {
            errors.Add("Model.GpuDevice must be -1 (automatic) or a GPU index (0, 1...).");
        }
    }

    private static void ValidateTranscription(List<string> errors, TranscriptionOptions transcription)
    {
        CheckRange(errors, "Transcription.BeamSize", transcription.BeamSize, 1, 10, "greedy, default");

        var language = transcription.Language;
        if (string.IsNullOrWhiteSpace(language) ||
            (!language.Equals("auto", StringComparison.OrdinalIgnoreCase) && (language.Length is < 2 or > 3 || !language.All(char.IsAsciiLetter))))
        {
            errors.Add("Transcription.Language must be 'auto' or an ISO 639-1 code such as 'pt' or 'en'.");
        }

        CheckRange(errors, "Transcription.Speakers", transcription.Speakers, 0, 20, "automatic");
        if (transcription.DiarizationWindowMinutes is < 0 or (> 0 and < 2) or > 240)
        {
            errors.Add("Transcription.DiarizationWindowMinutes must be 0 (whole track) or between 2 and 240 (default 10).");
        }

        if (transcription.DiarizationThreshold is <= 0 or >= 2)
        {
            errors.Add("Transcription.DiarizationThreshold must be between 0 and 2 (default 0.5).");
        }
    }

    /// <summary>What a transcript holds: the speakers' labels and the audio saved beside it.</summary>
    private static void ValidateTranscriptContent(List<string> errors, OutputOptions output)
    {
        if (!output.SpeakerLabelTemplate.Contains("{n}", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Output.SpeakerLabelTemplate must contain {n}, e.g. \"Speaker {n}\".");
        }

        foreach (var kind in output.TranscriptAudio)
        {
            if (!TranscriptAudioKinds.IsKnown(kind))
            {
                errors.Add($"Output.TranscriptAudio: unknown audio '{kind}'. Valid: {string.Join(", ", TranscriptAudioKinds.All)} (or empty for none).");
            }
        }
    }

    private static void ValidateTrigger(List<string> errors, TriggerOptions trigger)
    {
        CheckRange(errors, "Trigger.PollSeconds", trigger.PollSeconds, 1, 60);
        CheckRange(errors, "Trigger.StartSeconds", trigger.StartSeconds, 0, 600);
        CheckRange(errors, "Trigger.GraceSeconds", trigger.GraceSeconds, 0, 600);
        if (trigger.MinSessionSeconds < 0)
        {
            errors.Add("Trigger.MinSessionSeconds must not be negative.");
        }

        CheckRange(errors, "Trigger.ChunkMinutes", trigger.ChunkMinutes, 1, 240);
    }

    /// <summary>Where transcripts and recordings go, and the transcripts' file names.</summary>
    private static void ValidateFolders(List<string> errors, OutputOptions output)
    {
        if (string.IsNullOrWhiteSpace(output.TranscriptsDir))
        {
            errors.Add("Output.TranscriptsDir must be set.");
        }

        if (string.IsNullOrWhiteSpace(output.AudioDir))
        {
            errors.Add("Output.AudioDir must be set.");
        }

        if (string.IsNullOrWhiteSpace(output.FileNameTemplate))
        {
            errors.Add("Output.FileNameTemplate must be set.");
            return;
        }

        try
        {
            _ = FileNameTemplate.Render(output.FileNameTemplate, DateTimeOffset.Now, "app");
        }
        catch (FormatException ex)
        {
            errors.Add($"Output.FileNameTemplate is invalid: {ex.Message}");
        }
    }

    private static void ValidateTaskDetection(List<string> errors, TaskDetectionOptions tasks, ScreenshotOptions screenshots)
    {
        if (!tasks.Provider.Equals(TaskDetectionOptions.SummariesProvider, StringComparison.OrdinalIgnoreCase) && !Details.ApiCatalog.IsProvider(tasks.Provider))
        {
            errors.Add($"TaskDetection.Provider: unknown provider '{tasks.Provider}'. Valid: {TaskDetectionOptions.SummariesProvider}, {Details.ApiCatalog.Local}, {string.Join(", ", Details.ApiCatalog.Providers.Select(p => p.Id))}.");
        }

        foreach (var (key, model) in new[] { ("AnthropicModel", tasks.AnthropicModel), ("OpenAIModel", tasks.OpenAIModel), ("GoogleModel", tasks.GoogleModel) })
        {
            if (!Details.ApiCatalog.IsModelId(model))
            {
                errors.Add($"TaskDetection.{key} must be a model ID (letters, digits and . _ - : /).");
            }
        }

        CheckChoice(errors, "TaskDetection.Sensitivity", tasks.Sensitivity, TaskDetectionOptions.Sensitivities);
        CheckChoice(errors, "TaskDetection.Notify", tasks.Notify, TaskDetectionOptions.NotifyModes);
        if (!TaskDetectionOptions.Targets.Contains(tasks.Target, StringComparer.OrdinalIgnoreCase) && tasks.FindTool(tasks.Target) is null)
        {
            errors.Add($"TaskDetection.Target: unknown value '{tasks.Target}'. Valid: {string.Join(", ", TaskDetectionOptions.Targets)} or the Name of one of TaskDetection.Tools.");
        }

        ValidateTaskTools(errors, tasks.Tools);
        CheckChoice(errors, "TaskDetection.ClaudeApp", tasks.ClaudeApp, TaskDetectionOptions.ClaudeApps);
        CheckRange(errors, "TaskDetection.ContextMinutes", tasks.ContextMinutes, 0, 10, "only the new lines");
        CheckRange(errors, "TaskDetection.KeepDays", tasks.KeepDays, 0, 3650, "keep them as long as the transcript");
        CheckRange(errors, "TaskDetection.IntervalSeconds", tasks.IntervalSeconds, 5, 120);
        if (!string.IsNullOrWhiteSpace(tasks.Hotkey) && !Platform.Hotkey.TryParse(tasks.Hotkey, out _, out var hotkeyError))
        {
            errors.Add($"TaskDetection.Hotkey is invalid: {hotkeyError}.");
        }
        else if (Platform.Hotkey.TryParse(tasks.Hotkey, out var taskKeys, out _) && screenshots.Enabled &&
            Platform.Hotkey.TryParse(screenshots.Hotkey, out var screenshotKeys, out _) &&
            taskKeys.Modifiers == screenshotKeys.Modifiers && taskKeys.VirtualKey == screenshotKeys.VirtualKey)
        {
            // Only one of them could be registered: the screenshot one, which starts first.
            errors.Add($"TaskDetection.Hotkey must differ from Screenshots.Hotkey ({screenshots.Hotkey}).");
        }

        if (tasks.PromptTemplate is { Length: > 4000 })
        {
            errors.Add("TaskDetection.PromptTemplate must be at most 4000 characters.");
        }

        if (tasks.Projects.Any(p => string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Path)))
        {
            errors.Add("TaskDetection.Projects: every project needs a Name and a Path.");
        }
    }

    private static void ValidateTaskTools(List<string> errors, List<TaskTool> tools)
    {
        if (tools.Count > TaskDetectionOptions.MaxTools)
        {
            errors.Add($"TaskDetection.Tools: at most {TaskDetectionOptions.MaxTools} tools.");
        }

        foreach (var tool in tools)
        {
            if (string.IsNullOrWhiteSpace(tool.Name) || tool.Name.Length > 40)
            {
                errors.Add("TaskDetection.Tools: every tool needs a Name of at most 40 characters.");
            }
            else if (TaskDetectionOptions.Targets.Contains(tool.Name, StringComparer.OrdinalIgnoreCase))
            {
                errors.Add($"TaskDetection.Tools: '{tool.Name}' is already a button of its own; choose another name.");
            }

            if (TaskDetection.AgentHandoff.LinkProblem(tool.Link) is { } problem)
            {
                errors.Add($"TaskDetection.Tools: the link of '{tool.Name}' {problem}.");
            }
        }

        if (tools.GroupBy(t => t.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            errors.Add("TaskDetection.Tools: two tools have the same Name.");
        }
    }

    private static void CheckChoice(List<string> errors, string key, string? value, string[] valid)
    {
        if (value is null || !valid.Contains(value, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"{key}: unknown value '{value}'. Valid: {string.Join(", ", valid)}.");
        }
    }

    private static void ValidateDetails(List<string> errors, DetailsOptions details)
    {
        if (Details.DetailsCatalog.Find(details.Model) is null)
        {
            errors.Add($"Details.Model: unknown language model '{details.Model}'. Valid: {string.Join(", ", Details.DetailsCatalog.Models.Select(m => m.Name))}.");
        }

        if (!Details.ApiCatalog.IsProvider(details.Provider))
        {
            errors.Add($"Details.Provider: unknown provider '{details.Provider}'. Valid: {Details.ApiCatalog.Local}, {string.Join(", ", Details.ApiCatalog.Providers.Select(p => p.Id))}.");
        }

        foreach (var (key, model) in new[] { (nameof(details.AnthropicModel), details.AnthropicModel), (nameof(details.OpenAIModel), details.OpenAIModel), (nameof(details.GoogleModel), details.GoogleModel) })
        {
            if (!Details.ApiCatalog.IsModelId(model))
            {
                errors.Add($"Details.{key} must be a model ID such as the ones in 'earshot details models' (letters, digits and . _ - : /).");
            }
        }
    }

    private static void ValidateUpdates(List<string> errors, UpdateOptions updates)
    {
        CheckRange(errors, "Updates.CheckIntervalHours", updates.CheckIntervalHours, 1, 24 * 30);
        if (updates.Repository.Split('/') is not [{ Length: > 0 }, { Length: > 0 }])
        {
            errors.Add("Updates.Repository must look like 'owner/name'.");
        }
    }
}
