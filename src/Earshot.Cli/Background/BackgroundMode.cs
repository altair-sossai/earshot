using System.Diagnostics;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Diagnostics;

namespace Earshot.Cli.Background;

/// <summary>
/// Earshot records in a background process without a console window (only a tray icon). It is
/// started with CREATE_NO_WINDOW and marked with an environment variable so it knows its role.
/// </summary>
internal static class BackgroundMode
{
    public const string Variable = "EARSHOT_BACKGROUND";
    private static readonly string StopEventName = Earshot.Core.Configuration.EarshotPaths.KernelObjectName("Stop");
    private static readonly string RetryEventName = Earshot.Core.Configuration.EarshotPaths.KernelObjectName("Retry");
    private static readonly string PauseEventName = Earshot.Core.Configuration.EarshotPaths.KernelObjectName("Pause");
    private static readonly string SkipEventName = Earshot.Core.Configuration.EarshotPaths.KernelObjectName("Skip");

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
    public static bool WaitUntilRunning(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (SingleInstance.IsRunningElsewhere())
            {
                return true;
            }

            Thread.Sleep(200);
        }

        return SingleInstance.IsRunningElsewhere();
    }

    /// <summary>Asks the running background process to stop. Returns false when none is running.</summary>
    public static bool RequestStop() => Signal(StopEventName);

    /// <summary>Invokes <paramref name="onStop"/> when another process calls <see cref="RequestStop"/>.</summary>
    public static IDisposable ListenForStop(Action onStop) => Listen(StopEventName, onStop, once: true);

    /// <summary>Asks the running recorder to transcribe its failed meetings again. Returns false when none is running.</summary>
    public static bool RequestRetry() => Signal(RetryEventName);

    /// <summary>Invokes <paramref name="onRetry"/> each time another process calls <see cref="RequestRetry"/>.</summary>
    public static IDisposable ListenForRetry(Action onRetry) => Listen(RetryEventName, onRetry, once: false);

    /// <summary>Asks the running recorder to reread the pause state ("earshot pause" / "earshot resume").</summary>
    public static bool RequestPauseReload() => Signal(PauseEventName);

    public static IDisposable ListenForPauseReload(Action onPause) => Listen(PauseEventName, onPause, once: false);

    /// <summary>Asks the running recorder to stop and delete the meeting being recorded ("earshot skip").</summary>
    public static bool RequestSkip() => Signal(SkipEventName);

    public static IDisposable ListenForSkip(Action onSkip) => Listen(SkipEventName, onSkip, once: false);

    private static bool Signal(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var handle))
        {
            return false;
        }

        using (handle)
        {
            handle.Set();
        }

        return true;
    }

    private static IDisposable Listen(string name, Action callback, bool once)
    {
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
        return new StopListener(handle, registration);
    }

    private sealed class StopListener(EventWaitHandle handle, RegisteredWaitHandle registration) : IDisposable
    {
        public void Dispose()
        {
            registration.Unregister(null);
            handle.Dispose();
        }
    }
}
