using System.ComponentModel;
using System.Text;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class SearchSettings : CommandSettings
{
    [CommandArgument(0, "<query>")]
    [Description("Words or \"quoted phrases\"; a meeting must mention all of them (case and accents ignored).")]
    public string[] Query { get; init; } = [];

    [CommandOption("--since <WHEN>")]
    [Description("Only meetings from then on: 2026-12-01, today, yesterday, 7d, 2w, 3m (months).")]
    public string? Since { get; init; }

    [CommandOption("--until <WHEN>")]
    [Description("Only meetings up to then (same formats).")]
    public string? Until { get; init; }

    [CommandOption("--app <APP>")]
    [Description("Only meetings whose app or title contains this (teams, zoom, a meeting name...).")]
    public string? App { get; init; }

    [CommandOption("-n|--limit <N>")]
    [Description("Maximum meetings (default: 10).")]
    public int Limit { get; init; } = 10;

    [CommandOption("--lines <N>")]
    [Description("Matching lines shown per meeting (default: 3).")]
    public int Lines { get; init; } = 3;

    public override ValidationResult Validate()
    {
        if (Limit < 1 || Lines < 0)
        {
            return ValidationResult.Error("--limit must be at least 1 and --lines at least 0.");
        }

        foreach (var (name, value) in new[] { ("--since", Since), ("--until", Until) })
        {
            if (value is not null && TranscriptLibrary.ParseWhen(value, DateTimeOffset.Now) is null)
            {
                return ValidationResult.Error($"{name}: use a date (2026-12-01), today, yesterday or a period such as 7d.");
            }
        }

        return ValidationResult.Success();
    }
}

/// <summary>"earshot search": finds what was said in past meetings.</summary>
public sealed class SearchCommand : Command<SearchSettings>
{
    public override int Execute(CommandContext context, SearchSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var query = string.Join(' ', settings.Query.Select(q => q.Contains(' ', StringComparison.Ordinal) ? $"\"{q}\"" : q));
        var now = DateTimeOffset.Now;
        var filter = new MeetingFilter(
            settings.Since is null ? null : TranscriptLibrary.ParseWhen(settings.Since, now),
            settings.Until is null ? null : TranscriptLibrary.ParseWhen(settings.Until, now, endOfDay: true),
            settings.App,
            settings.Limit,
            AgentDetails: options.Details.FromSummary);
        var hits = TranscriptLibrary.Search(options.Output.ExpandedTranscriptsDir, query, filter, settings.Lines);
        if (hits.Count == 0)
        {
            Ui.Info($"No meeting mentions {query}.");
            return 0;
        }

        var terms = TranscriptLibrary.Terms(query);
        foreach (var hit in hits)
        {
            var m = hit.Meeting;
            var title = m.Title is null ? "" : $" [bold]{Markup.Escape(m.Title)}[/]";
            var duration = m.Duration is { } d ? $" [grey]{Durations.Short(d)}[/]" : "";
            AnsiConsole.MarkupLine($"[cyan]{m.Start:yyyy-MM-dd HH:mm}[/] {Markup.Escape(m.App)}{title}{duration} [grey]({hit.TotalMatches} line(s))[/]");
            AnsiConsole.MarkupLine($"  [grey]{Markup.Escape(m.Path)}[/]");
            if (m.Details is { } details)
            {
                AnsiConsole.MarkupLine($"  [green]{Markup.Escape(MeetingDetailsFile.Describe(details))}[/]");
            }

            foreach (var line in hit.Lines)
            {
                var where = line.FromSummary ? "[grey]summary[/] " : $"[grey]{line.Time}[/] {Markup.Escape(line.Speaker ?? "")}: ";
                AnsiConsole.MarkupLine($"    {where}{Highlight(Excerpt(line.Text, terms), terms)}");
            }

            AnsiConsole.WriteLine();
        }

        return 0;
    }

    /// <summary>Up to ~160 characters around the first match.</summary>
    internal static string Excerpt(string text, IReadOnlyList<string> terms, int width = 160)
    {
        if (text.Length <= width)
        {
            return text;
        }

        var normalized = TranscriptLibrary.Normalize(text);
        var first = terms.Select(t => normalized.IndexOf(t, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Clamp(first - (width / 3), 0, text.Length - width);
        return (start > 0 ? "…" : "") + text.Substring(start, width).Trim() + (start + width < text.Length ? "…" : "");
    }

    /// <summary>Escapes <paramref name="text"/> for markup, with the terms (accents ignored) in yellow.</summary>
    internal static string Highlight(string text, IReadOnlyList<string> terms)
    {
        // Compare letter by letter without accents; the Normalize of a single character keeps the length at 0 or 1.
        var plain = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var n = TranscriptLibrary.Normalize(c.ToString());
            plain.Append(n.Length == 1 ? n[0] : '\0');
        }

        var marked = new bool[text.Length];
        var folded = plain.ToString();
        foreach (var term in terms)
        {
            for (var i = folded.IndexOf(term, StringComparison.Ordinal); i >= 0; i = folded.IndexOf(term, i + 1, StringComparison.Ordinal))
            {
                Array.Fill(marked, true, i, term.Length);
            }
        }

        var result = new StringBuilder();
        for (var i = 0; i < text.Length;)
        {
            var j = i;
            while (j < text.Length && marked[j] == marked[i])
            {
                j++;
            }

            var part = Markup.Escape(text[i..j]);
            result.Append(marked[i] ? $"[yellow]{part}[/]" : part);
            i = j;
        }

        return result.ToString();
    }
}

/// <summary>"earshot mcp": serves the transcripts to AI agents over the Model Context Protocol (stdio).</summary>
public sealed class McpCommand : AsyncCommand<EmptyCommandSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!Console.IsInputRedirected)
        {
            // Started by hand, not by an agent: say how to connect one.
            var exe = Environment.ProcessPath ?? "earshot.exe";
            var json = System.Text.Json.JsonSerializer.Serialize(exe);
            AnsiConsole.MarkupLine("Earshot's MCP server lets AI agents search and read your meetings (read-only, on this computer).");
            AnsiConsole.MarkupLine("Agents start it themselves. [bold]Claude[/] and [bold]Codex[/]:");
            AnsiConsole.WriteLine();
            AnsiConsole.WriteLine("  earshot connect claude");
            AnsiConsole.WriteLine("  earshot connect codex");
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine("Cursor, VS Code and others (their MCP JSON configuration):");
            AnsiConsole.WriteLine();
            AnsiConsole.WriteLine($"  \"earshot\": {{ \"command\": {json}, \"args\": [\"mcp\"] }}");
            AnsiConsole.WriteLine();
            return 0;
        }

        // stdout carries the protocol only: nothing else may be written to it.
        var store = new ConfigStore();
        var server = new McpServer(
            () => store.Load().Output.ExpandedTranscriptsDir,
            () => StatusFile.Read(),
            tasksEnabled: () => store.Load().TaskDetection.Enabled);
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
        await server.RunAsync(input, output, cancellationToken);
        return 0;
    }
}
