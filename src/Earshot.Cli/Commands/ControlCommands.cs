using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class PauseSettings : CommandSettings
{
    [CommandOption("-m|--minutes <MINUTES>")]
    [Description("How long to pause (default: 60).")]
    public int Minutes { get; init; } = 60;

    public override ValidationResult Validate() =>
        Minutes is < 1 or > 7 * 24 * 60 ? ValidationResult.Error("--minutes must be between 1 and 10080 (a week).") : ValidationResult.Success();
}

/// <summary>"earshot pause": the tray's "Pause recording", for scripts and shortcuts. Survives restarts.</summary>
public sealed class PauseCommand : Command<PauseSettings>
{
    public override int Execute(CommandContext context, PauseSettings settings, CancellationToken cancellationToken)
    {
        var until = DateTimeOffset.Now.AddMinutes(settings.Minutes);
        PauseState.Write(EarshotPaths.LocalDir, until);
        if (EngineControl.IsRunningElsewhere() && EngineControl.RequestPauseReload())
        {
            Ui.Success($"Recording paused until {until:HH:mm}. The current meeting (if any) stops here and is transcribed. 'earshot resume' ends the pause.");
        }
        else
        {
            Ui.Success($"Recording will stay paused until {until:HH:mm} when Earshot starts. 'earshot resume' ends the pause.");
        }

        return 0;
    }
}

/// <summary>"earshot resume": ends a pause.</summary>
public sealed class ResumeCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var wasPaused = PauseState.Read(EarshotPaths.LocalDir) is { } until && until > DateTimeOffset.Now;
        PauseState.Clear(EarshotPaths.LocalDir);
        if (EngineControl.IsRunningElsewhere())
        {
            EngineControl.RequestPauseReload();
        }

        if (wasPaused)
        {
            Ui.Success("Recording resumed.");
        }
        else
        {
            Ui.Info("Recording was not paused.");
        }

        return 0;
    }
}

public sealed class SkipSettings : CommandSettings
{
    [CommandOption("-y|--yes")]
    [Description("Do not ask for confirmation.")]
    public bool Yes { get; init; }
}

/// <summary>"earshot skip": the tray's "Don't record this meeting".</summary>
public sealed class SkipCommand : Command<SkipSettings>
{
    public override int Execute(CommandContext context, SkipSettings settings, CancellationToken cancellationToken)
    {
        var status = StatusFile.Read();
        if (!EngineControl.IsRunningElsewhere() || status is null || status.IsStale(DateTimeOffset.Now))
        {
            Ui.Info("Earshot is not running.");
            return 0; // nothing is being recorded, as with "stop" when nothing runs
        }

        if (status.State != EngineState.Recording)
        {
            Ui.Info("No meeting is being recorded.");
            return 0;
        }

        var meeting = $"{AppNames.Display(status.CurrentApp, status.AppNames)}, {Durations.Short(status.RecordingElapsed)}";
        if (!settings.Yes)
        {
            if (!Ui.Interactive)
            {
                Ui.Error("Add --yes to confirm deleting the meeting being recorded.");
                return 1;
            }

            if (!AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) and delete what was recorded?", defaultValue: false))
            {
                return 0;
            }
        }

        EngineControl.RequestSkip();
        Ui.Success($"The meeting ({meeting}) was not kept. Earshot records again when the next meeting starts.");
        return 0;
    }
}
