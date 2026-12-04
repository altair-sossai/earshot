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
    public static bool RequestStop()
    {
        if (!EventWaitHandle.TryOpenExisting(StopEventName, out var handle))
        {
            return false;
        }

        using (handle)
        {
            handle.Set();
        }

        return true;
    }

    /// <summary>Invokes <paramref name="onStop"/> when another process calls <see cref="RequestStop"/>.</summary>
    public static IDisposable ListenForStop(Action onStop)
    {
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, StopEventName);
        var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => onStop(), null, Timeout.Infinite, executeOnlyOnce: true);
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
