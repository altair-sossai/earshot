using System.Globalization;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Earshot.Cli.Infrastructure;

/// <summary>
/// The live dashboard of the background recorder: its state, the transcription queue (one progress bar per
/// meeting) and the latest events. Rendered from the status file, so any Earshot window can show it.
/// </summary>
internal static class Dashboard
{
    private const int BarWidth = 24;

    public static IRenderable Render(StatusSnapshot? status, string footer, DateTimeOffset now)
    {
        if (status is null || status.IsStale(now))
        {
            return new Rows(
                new Panel(new Markup("[yellow]Earshot is not running.[/]\n[grey]Start it with 'earshot' or 'earshot run --background'.[/]"))
                    .Header("[bold]Earshot[/]")
                    .Border(BoxBorder.Rounded)
                    .Expand(),
                new Markup(footer));
        }

        var queue = QueueOf(status);
        var parts = new List<IRenderable> { Overview(status, queue.Count) };
        if (queue.Count > 0 || status.State == EngineState.Recording)
        {
            parts.Add(QueuePanel(status, queue, now));
        }

        parts.Add(EventsPanel(status));
        parts.Add(new Markup(footer));
        return new Rows(parts);
    }

    private static Panel Overview(StatusSnapshot status, int queued)
    {
        var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadRight(2)).AddColumn();
        var state = status.State switch
        {
            EngineState.Recording => $"[red bold]● Recording[/] {Markup.Escape(AppNames.Display(status.CurrentApp, status.AppNames))} [bold]{Durations.Short(status.RecordingElapsed)}[/]",
            EngineState.Listening => status.Mode == TriggerMode.MicActivity
                ? "[green]● Listening[/] [grey](waiting for an app to use the microphone)[/]"
                : "[green]● Listening[/]",
            EngineState.Paused => status.PausedUntil is { } until
                ? $"[yellow]❚❚ Paused[/] [grey]until {until:HH:mm}: meetings are not recorded (tray icon → Resume recording)[/]"
                : "[yellow]❚❚ Paused[/]",
            EngineState.Stopped => "[grey]■ Stopped[/]",
            _ => "[grey]… Starting[/]",
        };
        grid.AddRow(new Markup("[grey]State[/]"), new Markup(state));

        if (status.State == EngineState.Recording)
        {
            grid.AddRow(new Markup("[grey]Levels[/]"), new Markup($"Me {Ui.Meter(status.MicLevel)}   Others {Ui.Meter(status.SystemLevel)}"));
        }

        if (queued == 0)
        {
            grid.AddRow(new Markup("[grey]Transcription[/]"), new Markup("[grey]idle, nothing waiting[/]"));
        }

        grid.AddRow(new Markup("[grey]Model[/]"), new Markup(Markup.Escape($"{status.Model} · language {status.Language}")));
        grid.AddRow(new Markup("[grey]Transcripts[/]"), new Markup($"[link]{Markup.Escape(status.TranscriptsDir)}[/]"));

        if (status.LastTranscript is not null)
        {
            grid.AddRow(new Markup("[grey]Last[/]"), new Markup($"[green]{Markup.Escape(Relative(status.LastTranscript, status.TranscriptsDir))}[/]"));
        }

        if (status.LastError is not null)
        {
            grid.AddRow(new Markup("[grey]Error[/]"), new Markup($"[red]{Markup.Escape(status.LastError)}[/]"));
        }

        if (status.Failed is { Count: > 0 } failed)
        {
            var meetings = string.Join(", ", failed.Select(f => $"{f.StartedAt:dd/MM HH:mm} {AppNames.Display(f.App, status.AppNames)}"));
            grid.AddRow(
                new Markup("[grey]Failed[/]"),
                new Markup($"[red]{failed.Count} meeting(s) not transcribed[/] [grey]({Markup.Escape(meetings)}); audio kept, run 'earshot retry'[/]"));
        }

        return new Panel(grid)
            .Header($"[bold]Earshot[/] [grey]{Markup.Escape(status.Version)} · {status.Mode}[/]")
            .Border(BoxBorder.Rounded)
            .Expand();
    }

    private static Panel QueuePanel(StatusSnapshot status, IReadOnlyList<QueueEntry> queue, DateTimeOffset now)
    {
        var table = new Table()
            .Border(TableBorder.None)
            .HideHeaders()
            .AddColumn(new TableColumn("").NoWrap().PadRight(1))
            .AddColumn(new TableColumn("Meeting").NoWrap().PadRight(2))
            .AddColumn(new TableColumn("Audio").RightAligned().NoWrap().PadRight(2))
            .AddColumn(new TableColumn("Status").NoWrap().PadRight(2))
            .AddColumn(new TableColumn("Progress").NoWrap().PadRight(1))
            .AddColumn(new TableColumn("%").RightAligned().NoWrap().PadRight(2))
            .AddColumn(new TableColumn("").NoWrap());

        foreach (var entry in queue)
        {
            var meeting = Markup.Escape($"{When(entry.StartedAt, now)}  {AppNames.Display(entry.App, status.AppNames)}");
            var audio = entry.AudioSeconds > 0 ? Durations.Short(entry.Audio) : "";
            if (entry.Phase == TranscriptionPhase.Waiting)
            {
                table.AddRow("[grey]·[/]", $"[grey]{meeting}[/]", $"[grey]{audio}[/]", "[grey]Waiting[/]", Bar(0, "grey"), "", "");
                continue;
            }

            var color = PhaseColor(entry.Phase);
            var step = entry.Steps > 1 ? $" [grey]{entry.Step}/{entry.Steps}[/]" : "";
            var remaining = entry.Remaining(now) is { } left ? $"[grey]{Left(left)}[/]" : "";
            table.AddRow(
                $"[{color}]▶[/]",
                $"[bold]{meeting}[/]",
                audio,
                $"[{color}]{TranscriptionProgress.Describe(entry.Phase)}[/]{step}",
                Bar(entry.Progress, color),
                Percent(entry.Progress),
                remaining);
        }

        if (status.State == EngineState.Recording)
        {
            var started = now - status.RecordingElapsed;
            table.AddRow(
                "[red]●[/]",
                Markup.Escape($"{When(started, now)}  {AppNames.Display(status.CurrentApp, status.AppNames)}"),
                Durations.Short(status.RecordingElapsed),
                "[red]Recording[/]",
                "[grey]queued when the call ends[/]",
                "",
                "");
        }

        var waiting = queue.Count(e => e.Phase == TranscriptionPhase.Waiting);
        var header = queue.Count == 0
            ? "[grey]Meetings[/]"
            : $"[grey]Transcription queue · {queue.Count} meeting{(queue.Count == 1 ? "" : "s")}{(waiting > 0 ? $", {waiting} waiting" : "")}[/]";
        return new Panel(table).Header(header).Border(BoxBorder.Rounded).Expand();
    }

    private static Panel EventsPanel(StatusSnapshot status)
    {
        var events = new Rows(status.Events
            .Select(e => new Markup($"[grey]{e.Time:HH:mm:ss}[/]  {EventColor(e)}{Markup.Escape(e.Message)}[/]"))
            .DefaultIfEmpty(new Markup("[grey]No events yet.[/]")));
        return new Panel(events).Header("[grey]Events[/]").Border(BoxBorder.Rounded).Expand();
    }

    /// <summary>
    /// The queue as published by the recorder; for an older recorder (no queue in its status), rebuilt from the
    /// session being transcribed and the number waiting.
    /// </summary>
    internal static IReadOnlyList<QueueEntry> QueueOf(StatusSnapshot status)
    {
        if (status.Queue is { } queue)
        {
            return queue;
        }

        var entries = new List<QueueEntry>();
        if (status.TranscribingSession is { } id)
        {
            entries.Add(new QueueEntry(id, id, status.UpdatedAt, 0, TranscriptionPhase.Transcribing, status.TranscribingProgress, 1, 1, null));
        }

        for (var i = 0; i < status.QueueLength; i++)
        {
            entries.Add(new QueueEntry($"waiting-{i}", "(waiting)", status.UpdatedAt, 0, TranscriptionPhase.Waiting, 0, 0, 0, null));
        }

        return entries;
    }

    internal static string Bar(double value, string color, int width = BarWidth)
    {
        var filled = (int)Math.Round(Math.Clamp(value, 0, 1) * width);
        return $"[{color}]{new string('━', filled)}[/][grey23]{new string('━', width - filled)}[/]";
    }

    private static string PhaseColor(TranscriptionPhase phase) => phase switch
    {
        TranscriptionPhase.Transcribing => "deepskyblue1",
        TranscriptionPhase.Diarizing => "mediumpurple1",
        TranscriptionPhase.Saving => "green",
        _ => "grey",
    };

    private static string Percent(double value) =>
        Math.Clamp(value, 0, 1).ToString("P0", CultureInfo.InvariantCulture).Replace(" ", "", StringComparison.Ordinal);

    internal static string Left(TimeSpan left) => left.TotalSeconds < 60
        ? "<1 min left"
        : left.TotalMinutes < 90 ? $"~{Math.Ceiling(left.TotalMinutes):0} min left" : $"~{left.TotalHours:0.#} h left";

    private static string When(DateTimeOffset time, DateTimeOffset now)
    {
        var local = time.ToLocalTime();
        return local.Date == now.ToLocalTime().Date
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
    }

    private static string Relative(string path, string root)
    {
        try
        {
            var relative = Path.GetRelativePath(root, path);
            return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative;
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    private static string EventColor(StatusEvent e) => e.Level switch
    {
        LogLevel.Error => "[red]",
        LogLevel.Warning => "[yellow]",
        _ when EngineEvents.IsTranscriptWritten(e.Message) => "[green]",
        _ when EngineEvents.IsSessionStarting(e.Message) => "[red]",
        _ => "[white]",
    };
}
