using Earshot.Core.Configuration;

namespace Earshot.Core.Platform;

/// <summary>
/// The one recorder ("earshot run --background") and the signals other processes send it: the command line
/// ("earshot stop", "earshot pause"...), the tray menu and the Earshot app all control the same recorder,
/// so two of them can never record the same meeting.
/// </summary>
public static class EngineControl
{
    private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
    private static readonly string StopEventName = EarshotPaths.KernelObjectName("Stop");
    private static readonly string RetryEventName = EarshotPaths.KernelObjectName("Retry");
    private static readonly string PauseEventName = EarshotPaths.KernelObjectName("Pause");
    private static readonly string SkipEventName = EarshotPaths.KernelObjectName("Skip");
    private static Mutex? _mutex;

    /// <summary>True when another process runs the recorder (holds its lock).</summary>
    public static bool IsRunningElsewhere()
    {
        if (_mutex is not null)
        {
            return false;
        }

        if (!Mutex.TryOpenExisting(LockName, out var existing))
        {
            return false;
        }

        existing.Dispose();
        return true;
    }

    /// <summary>Takes the recorder's lock for this process; false when another process holds it.</summary>
    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, LockName, out var createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
        }

        return createdNew;
    }

    public static void Release()
    {
        if (_mutex is null)
        {
            return;
        }

        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        _mutex.Dispose();
        _mutex = null;
    }

    /// <summary>Asks the running recorder to stop. Returns false when none is running.</summary>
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

    /// <summary>Waits until the recorder holds its lock (after starting it).</summary>
    public static bool WaitUntilRunning(TimeSpan timeout) => WaitFor(IsRunningElsewhere, timeout);

    /// <summary>Waits until no recorder holds the lock (after asking it to stop).</summary>
    public static bool WaitUntilStopped(TimeSpan timeout) => WaitFor(() => !IsRunningElsewhere(), timeout);

    private static bool WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(200);
        }

        return condition();
    }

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
        return new Listener(handle, registration);
    }

    private sealed class Listener(EventWaitHandle handle, RegisteredWaitHandle registration) : IDisposable
    {
        public void Dispose()
        {
            registration.Unregister(null);
            handle.Dispose();
        }
    }
}
