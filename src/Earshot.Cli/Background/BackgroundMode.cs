using System.Diagnostics;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;

namespace Earshot.Cli.Background;

/// <summary>
/// Earshot records in a background process without a console window (only a tray icon). It is
/// started with CREATE_NO_WINDOW and marked with an environment variable so it knows its role.
/// </summary>
internal static class BackgroundMode
{
    public const string Variable = "EARSHOT_BACKGROUND";

    public static bool IsBackgroundProcess => Environment.GetEnvironmentVariable(Variable) == "1";

    /// <summary>Starts "earshot run --background" detached and invisible.</summary>
    public static bool Start()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            return false;
        }

        var info = CreateStartInfo(exe, ["run", "--background"]);
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("Could not start Earshot in the background.", ex);
            return false;
        }
    }

    internal static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment[Variable] = "1";
        return info;
    }

    /// <summary>Waits until the background process holds the single-instance lock.</summary>
    public static bool WaitUntilRunning(TimeSpan timeout) => EngineControl.WaitUntilRunning(timeout);

    /// <summary>Asks the running background process to stop. Returns false when none is running.</summary>
    public static bool RequestStop() => EngineControl.RequestStop();

    /// <summary>Invokes <paramref name="onStop"/> when another process calls <see cref="RequestStop"/>.</summary>
    public static IDisposable ListenForStop(Action onStop) => EngineControl.ListenForStop(onStop);

    /// <summary>Asks the running recorder to transcribe its failed meetings again. Returns false when none is running.</summary>
    public static bool RequestRetry() => EngineControl.RequestRetry();

    public static IDisposable ListenForRetry(Action onRetry) => EngineControl.ListenForRetry(onRetry);

    /// <summary>Asks the running recorder to reread the pause state ("earshot pause" / "earshot resume").</summary>
    public static bool RequestPauseReload() => EngineControl.RequestPauseReload();

    public static IDisposable ListenForPauseReload(Action onPause) => EngineControl.ListenForPauseReload(onPause);

    /// <summary>Asks the running recorder to stop and delete the meeting being recorded ("earshot skip").</summary>
    public static bool RequestSkip() => EngineControl.RequestSkip();

    public static IDisposable ListenForSkip(Action onSkip) => EngineControl.ListenForSkip(onSkip);
}
