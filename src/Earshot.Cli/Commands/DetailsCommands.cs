using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

/// <summary>Lists the language models for meeting details (size, downloaded, in use) and the AI providers' models.</summary>
public sealed class DetailsModelsCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var table = new Table().Border(TableBorder.Rounded).AddColumns("Model", "Size", "", "Description");
        foreach (var model in DetailsCatalog.Models)
        {
            var downloaded = File.Exists(DetailsCatalog.ModelPath(options.Model, model));
            var state = (model.Name == options.Details.Model ? "[green]in use[/] " : "") + (downloaded ? "downloaded" : "[grey]not downloaded[/]");
            table.AddRow(Markup.Escape(model.Name), model.SizeText, state, Markup.Escape(model.Description));
        }

        AnsiConsole.Write(table);
        Ui.Info($"llama.cpp: {(DetailsCatalog.RuntimeInstalled(options.Model) ? "installed" : "not installed")} ({DetailsCatalog.RuntimeFolder}).");

        var vault = new ApiKeyVault();
        var inUse = ApiCatalog.Find(options.Details.Provider)?.Id;
        var providers = new Table().Border(TableBorder.Rounded).AddColumns("AI provider", "Model", "", "About per hour of meeting");
        foreach (var provider in ApiCatalog.Providers)
        {
            var chosen = options.Details.ApiModel(provider.Id);
            var key = vault.TryHint(provider.Id) is { } hint ? $"key {Markup.Escape(hint)}" : "[grey]no key[/]";
            foreach (var model in provider.Models)
            {
                var first = model == provider.Models[0];
                providers.AddRow(first ? $"{Markup.Escape(provider.Name)}\n{key}" : "", Markup.Escape(model.Id), ModelState(model, chosen, provider.Id == inUse), model.HourCostText(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (provider.Find(chosen) is null)
            {
                providers.AddRow("", Markup.Escape(chosen), "chosen", "see the provider's prices");
            }
        }

        AnsiConsole.Write(providers);
        var by = ApiCatalog.Find(options.Details.Provider) is { } api ? $"{api.Name}, {options.Details.ApiModel(api.Id)}" : $"this computer, {options.Details.Model}";
        Ui.Info($"Details are written by: {by} (Details.Provider). After each meeting: {(options.Details.Generate ? "on" : "off")} (Details.Generate).");
        Ui.Info("API keys are added in the app (AI summaries page) and kept in the Windows Credential Manager. An AI provider receives each meeting's transcript.");
        return 0;
    }

    /// <summary>"in use" (the chosen model of the provider that writes the details) or "chosen", and "most capable" or "cheapest".</summary>
    internal static string ModelState(ApiModel model, string chosen, bool providerInUse)
    {
        var state = (model.Id.Equals(chosen, StringComparison.OrdinalIgnoreCase) ? (providerInUse ? "[green]in use[/]" : "chosen") : "") +
                    (model.Tier == ApiModelTier.Best ? " most capable" : model.Tier == ApiModelTier.Cheapest ? " cheapest" : "");
        return state.Trim();
    }
}

public sealed class DetailsDownloadSettings : CommandSettings
{
    [CommandArgument(0, "[model]")]
    [Description("Language model to download (default: the configured one, Details.Model). It also becomes the one in use.")]
    public string? Model { get; init; }
}

/// <summary>Downloads llama.cpp and a language model, checking their SHA-256.</summary>
public sealed class DetailsDownloadCommand : AsyncCommand<DetailsDownloadSettings>
{
    /// <summary>"Unknown language model 'x'. Valid: ...", for "details download" and "details run --model".</summary>
    internal static string UnknownModel(string name) =>
        $"Unknown language model '{name}'. Valid: {string.Join(", ", DetailsCatalog.Models.Select(m => m.Name))}.";

    public override async Task<int> ExecuteAsync(CommandContext context, DetailsDownloadSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        if (settings.Model is { } name)
        {
            if (DetailsCatalog.Find(name) is not { } chosen)
            {
                Ui.Error(DetailsDownloadCommand.UnknownModel(name));
                return 1;
            }

            options.Details.Model = chosen.Name;
        }

        var missing = DetailsCatalog.Missing(options);
        if (missing.Count == 0)
        {
            Ui.Info($"Everything for {options.Details.Model} is already downloaded.");
        }
        else
        {
            Ui.Info("Downloading " + string.Join(" and ", missing.Select(m => $"{m.Name} ({m.SizeText}, {m.Uri.Host})")) + ".");
            using var cts = Ui.CancelOnCtrlC(cancellationToken);
            try
            {
                await AnsiConsole.Progress()
                    .AutoClear(false)
                    .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new RemainingTimeColumn())
                    .StartAsync(async progress =>
                    {
                        var tasks = missing.ToDictionary(m => m, m => progress.AddTask(Markup.Escape(m.Name), maxValue: 1));
                        await DetailsSetup.DownloadMissingAsync(options, new InlineProgress<(LanguageModel File, double Value)>(p => tasks[p.File].Value = p.Value), cts.Token);
                    });
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Ui.Error($"Could not download: {ex.Message}");
                return 1;
            }
        }

        if (settings.Model is not null)
        {
            var saved = store.Load();
            saved.Details.Model = options.Details.Model;
            store.Save(saved);
        }

        Ui.Info(options.Details.Generate
            ? "Earshot writes the details of each new meeting. For older ones: earshot details run"
            : "To write the details of each new meeting: earshot config set Details.Generate true. For older ones: earshot details run");
        return 0;
    }
}

public sealed class DetailsRunSettings : CommandSettings
{
    [CommandArgument(0, "[transcripts]")]
    [Description("Transcript files. Default: every meeting without details (see --since).")]
    public string[] Transcripts { get; init; } = [];

    [CommandOption("--since <WHEN>")]
    [Description("Only meetings since a date (2026-12-01) or period (7d, 2w, 1m).")]
    public string? Since { get; init; }

    [CommandOption("--force")]
    [Description("Write them again for meetings that already have them.")]
    public bool Force { get; init; }

    [CommandOption("--provider <ID>")]
    [Description("Who writes them this time: local, anthropic, openai or google (default: Details.Provider).")]
    public string? Provider { get; init; }

    [CommandOption("--model <NAME>")]
    [Description("Model to use this time: a local language model, or the provider's model ID (default: the configured one).")]
    public string? Model { get; init; }

    [CommandOption("--cpu")]
    [Description("Run on the processor only, even when Details.UseGpu is on.")]
    public bool Cpu { get; init; }
}

/// <summary>Writes the details of meetings with the local language model or an AI provider (older meetings, or again).</summary>
public sealed class DetailsRunCommand : AsyncCommand<DetailsRunSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, DetailsRunSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        if (!ApplyOverrides(options, settings))
        {
            return 1;
        }

        var api = ApiCatalog.Find(options.Details.Provider);
        if (api is null && DetailsCatalog.Missing(options) is { Count: > 0 } missing)
        {
            Ui.Error($"{string.Join(" and ", missing.Select(m => m.Name))} is not downloaded: run 'earshot details download{(settings.Model is null ? "" : " " + options.Details.Model)}'.");
            return 1;
        }

        if (api is not null && DetailsGenerator.Problem(options) is { } problem)
        {
            Ui.Error($"Cannot write details with {api.Name}: {problem}.");
            return 1;
        }

        var dir = options.Output.ExpandedTranscriptsDir;
        if (SelectTranscripts(settings, dir) is not { } transcripts)
        {
            return 1;
        }

        if (transcripts.Count == 0)
        {
            Ui.Info("Every meeting already has its details (use --force to write them again).");
            return 0;
        }

        Ui.Info(api is not null
            ? $"Writing the details of {transcripts.Count} meeting(s) with {api.Name}, {options.Details.ApiModel(api.Id)}: each transcript is sent to it."
            : $"Writing the details of {transcripts.Count} meeting(s) with {options.Details.Model} ({(options.Details.UseGpu ? "graphics card" : "processor")}).");
        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        var done = 0;
        var failed = 0;
        try
        {
            await DetailsGenerator.DescribeAllAsync(options, transcripts, result =>
            {
                done++;
                if (result.Details is null)
                {
                    failed++;
                }

                PrintResult(result, $"{done}/{transcripts.Count}", dir);
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            Ui.Info("Stopped.");
            return 1;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or HttpRequestException)
        {
            Ui.Error($"Could not write the details: {ex.Message}");
            return 1;
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>--provider, --model and --cpu, for this run only. False (the error said) when one is not valid.</summary>
    private static bool ApplyOverrides(EarshotOptions options, DetailsRunSettings settings)
    {
        if (settings.Provider is { } providerId)
        {
            if (!ApiCatalog.IsProvider(providerId))
            {
                Ui.Error($"Unknown provider '{providerId}'. Valid: {ApiCatalog.Local}, {string.Join(", ", ApiCatalog.Providers.Select(p => p.Id))}.");
                return false;
            }

            options.Details.Provider = providerId.ToLowerInvariant();
        }

        var api = ApiCatalog.Find(options.Details.Provider);
        if (settings.Model is { } name)
        {
            if (api is not null)
            {
                if (!ApiCatalog.IsModelId(name))
                {
                    Ui.Error($"'{name}' is not a model ID (see 'earshot details models').");
                    return false;
                }

                options.Details.SetApiModel(api.Id, name);
            }
            else if (DetailsCatalog.Find(name) is { } chosen)
            {
                options.Details.Model = chosen.Name;
            }
            else
            {
                Ui.Error(DetailsDownloadCommand.UnknownModel(name));
                return false;
            }
        }

        if (settings.Cpu)
        {
            options.Details.UseGpu = false;
        }

        return true;
    }

    /// <summary>
    /// The transcripts named (each must be Earshot's), or else the meetings without details (all of them with --force)
    /// since --since, oldest first. Null (the error said) when one is not a transcript or --since is not a date.
    /// </summary>
    private static List<string>? SelectTranscripts(DetailsRunSettings settings, string dir)
    {
        if (settings.Transcripts.Length > 0)
        {
            var transcripts = new List<string>();
            foreach (var path in settings.Transcripts.Select(Path.GetFullPath))
            {
                if (TranscriptLibrary.Describe(path) is null)
                {
                    Ui.Error($"{path} is not an Earshot transcript.");
                    return null;
                }

                transcripts.Add(path);
            }

            return transcripts;
        }

        var since = settings.Since is null ? null : TranscriptLibrary.ParseWhen(settings.Since, DateTimeOffset.Now);
        if (settings.Since is not null && since is null)
        {
            Ui.Error("--since must be a date (2026-12-01), 'today', 'yesterday' or a period such as '7d'.");
            return null;
        }

        return TranscriptLibrary.WithoutDetails(dir, agentDetails: false, since, again: settings.Force);
    }

    /// <summary>"3/12 2026-12-04/0902-ms-teams.md (41s)" and the details written, or what went wrong.</summary>
    private static void PrintResult(DescribedMeeting result, string count, string dir)
    {
        var name = Markup.Escape(Path.GetRelativePath(dir, result.TranscriptPath));
        if (result.Details is not { } details)
        {
            AnsiConsole.MarkupLine($"[grey]{count}[/] {name} [red]{Markup.Escape(result.Error ?? "failed")}[/]");
            return;
        }

        AnsiConsole.MarkupLine($"[grey]{count}[/] {name} [grey]({result.Elapsed.TotalSeconds:0}s)[/]");
        AnsiConsole.MarkupLine($"  [green]{Markup.Escape(MeetingDetailsFile.Describe(details))}[/]");
        if (details.People.Count > 0)
        {
            AnsiConsole.MarkupLine($"  [grey]People:[/] {Markup.Escape(string.Join(", ", details.People))}");
        }

        if (details.Summary is { } summary)
        {
            AnsiConsole.MarkupLine($"  {Markup.Escape(summary)}");
        }
    }
}

public sealed class DetailsKeySettings : CommandSettings
{
    [CommandArgument(0, "[provider]")]
    [Description("anthropic, openai or google (default: all).")]
    public string? Provider { get; init; }

    [CommandOption("--remove")]
    [Description("Delete the provider's key from the Windows Credential Manager.")]
    public bool Remove { get; init; }

    [CommandOption("--test")]
    [Description("Check each saved key with its configured model (a one-word request; no meeting is sent).")]
    public bool Test { get; init; }

    public override ValidationResult Validate() =>
        Test && Remove ? ValidationResult.Error("Use --test or --remove, not both.") : ValidationResult.Success();
}

/// <summary>
/// Which AI providers have an API key (only its last characters), or removes one. Keys are never typed here: the app
/// takes them, so they stay out of the shell's history and of other programs' sight.
/// </summary>
public sealed class DetailsKeyCommand : AsyncCommand<DetailsKeySettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, DetailsKeySettings settings, CancellationToken cancellationToken)
    {
        IReadOnlyList<ApiProvider> providers = ApiCatalog.Providers;
        if (settings.Provider is { } id)
        {
            if (ApiCatalog.Find(id) is not { } provider)
            {
                Ui.Error($"Unknown provider '{id}'. Valid: {string.Join(", ", ApiCatalog.Providers.Select(p => p.Id))}.");
                return 1;
            }

            providers = [provider];
        }
        else if (settings.Remove)
        {
            Ui.Error("Say which provider's key to remove, e.g. 'earshot details key openai --remove'.");
            return 1;
        }

        EarshotOptions? options = null;
        if (settings.Test && (options = Ui.LoadValidConfig(new ConfigStore())) is null)
        {
            return 1;
        }

        var vault = new ApiKeyVault();
        var failed = false;
        try
        {
            if (options is not null)
            {
                failed = !await TestKeysAsync(vault, providers, options, cancellationToken);
            }
            else if (settings.Remove)
            {
                RemoveKeys(vault, providers);
            }
            else
            {
                ListKeys(vault, providers);
            }
        }
        catch (Win32Exception ex)
        {
            Ui.Error($"Windows could not use the Credential Manager: {ex.Message}");
            return 1;
        }

        if (!settings.Remove)
        {
            Ui.Info("Add or change a key in the app, on the AI summaries page. Keys are never typed in the command line.");
        }

        return failed ? 1 : 0;
    }

    /// <summary>Tries each saved key with its configured model (a one-word request). False when one does not work.</summary>
    private static async Task<bool> TestKeysAsync(ApiKeyVault vault, IReadOnlyList<ApiProvider> providers, EarshotOptions options, CancellationToken cancellationToken)
    {
        var works = true;
        foreach (var provider in providers)
        {
            if (vault.Read(provider.Id) is not { } key)
            {
                AnsiConsole.MarkupLine($"{Markup.Escape(provider.Name)}: [grey]no key[/]");
                continue;
            }

            var model = options.Details.ApiModel(provider.Id);
            var problem = await ApiDetails.TestAsync(provider.Id, model, key, cancellationToken);
            works &= problem is null;
            AnsiConsole.MarkupLine($"{Markup.Escape(provider.Name)}, {Markup.Escape(model)}: {(problem is null ? "[green]works[/]" : $"[red]{Markup.Escape(problem)}[/]")}");
        }

        return works;
    }

    private static void RemoveKeys(ApiKeyVault vault, IReadOnlyList<ApiProvider> providers)
    {
        foreach (var provider in providers)
        {
            Ui.Info(vault.Remove(provider.Id) ? $"Removed the {provider.Name} key." : $"There was no {provider.Name} key.");
        }
    }

    /// <summary>Each provider's key as its last characters only ("…x9F2"), and where Windows keeps it.</summary>
    private static void ListKeys(ApiKeyVault vault, IReadOnlyList<ApiProvider> providers)
    {
        foreach (var provider in providers)
        {
            var hint = vault.Hint(provider.Id);
            AnsiConsole.MarkupLine($"{Markup.Escape(provider.Name)}: {(hint is null ? "[grey]no key[/]" : $"[green]key {Markup.Escape(hint)}[/]")} [grey]({Markup.Escape(vault.TargetOf(provider.Id))})[/]");
        }
    }
}
