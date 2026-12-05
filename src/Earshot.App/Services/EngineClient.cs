using System.Diagnostics;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;

namespace Earshot.App.Services;

/// <summary>
/// Talks to the recorder that earshot.exe runs in the background: reads what it publishes (status.json) and
/// sends it the same signals as the command line and the tray menu. The app never records by itself.
/// </summary>
public class EngineClient
{
    public const string BackgroundVariable = "EARSHOT_BACKGROUND";

    /// <summary>The command line next to the app; null when it is missing (a broken install).</summary>
    public virtual string? CliPath => Executables.FindCli();

    public virtual bool IsRunning => EngineControl.IsRunningElsewhere();

    /// <summary>What the recorder is doing; null when it is not running.</summary>
    public virtual StatusSnapshot? Status()
    {
        if (!IsRunning)
        {
            return null;
        }

        var status = StatusFile.Read();
        return status is null || status.IsStale(DateTimeOffset.Now) ? null : status;
    }

    /// <summary>Starts the recorder ("earshot run --background"), invisible, with its icon near the clock.</summary>
    public virtual bool Start()
    {
        if (IsRunning)
        {
            return true;
        }

        if (CliPath is not { } cli)
        {
            Log.Error("earshot.exe was not found next to the app: the recorder cannot start.");
            return false;
        }

        var info = new ProcessStartInfo(cli)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(cli) ?? Environment.CurrentDirectory,
        };
        info.ArgumentList.Add("run");
        info.ArgumentList.Add("--background");
        info.Environment[BackgroundVariable] = "1";
        try
        {
            using var process = Process.Start(info);
            return process is not null && EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20));
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("Could not start the recorder.", ex);
            return false;
        }
    }

    /// <summary>
    /// Runs the command line with <paramref name="arguments"/>, without a window, and waits for it (10 minutes at most):
    /// true when it ended well.
    /// </summary>
    public virtual bool RunCli(params string[] arguments)
    {
        if (CliPath is not { } cli)
        {
            return false;
        }

        var info = new ProcessStartInfo(cli) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info);
        if (process is null)
        {
            return false;
        }

        process.WaitForExit(TimeSpan.FromMinutes(10));
        return process.HasExited && process.ExitCode == 0;
    }

    /// <summary>Stops the recorder (a meeting being recorded is kept and transcribed at the next start).</summary>
    public virtual bool Stop() => !EngineControl.RequestStop() || EngineControl.WaitUntilStopped(TimeSpan.FromSeconds(30));

    /// <summary>Stops and starts the recorder, so settings that need a restart take effect.</summary>
    public virtual bool Restart() => Stop() && Start();

    public virtual void Pause(TimeSpan duration)
    {
        PauseState.Write(EarshotPaths.LocalDir, DateTimeOffset.Now + duration);
        EngineControl.RequestPauseReload();
    }

    public virtual void Resume()
    {
        PauseState.Clear(EarshotPaths.LocalDir);
        EngineControl.RequestPauseReload();
    }

    /// <summary>Stops and deletes the meeting being recorded ("Don't record this meeting").</summary>
    public virtual void Skip() => EngineControl.RequestSkip();

    public virtual void RetryFailed() => EngineControl.RequestRetry();

    /// <summary>True while a meeting is recorded or transcribed: restarting now would interrupt it.</summary>
    public static bool IsBusy(StatusSnapshot? status) =>
        status is not null && (status.State == EngineState.Recording || status.TranscribingSession is not null || status.QueueLength > 0);
}
