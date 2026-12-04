namespace Earshot.Cli.Infrastructure;

/// <summary>Prevents two "run" instances from recording the same meeting twice.</summary>
internal static class SingleInstance
{
    private static readonly string Name = Earshot.Core.Configuration.EarshotPaths.KernelObjectName("Run");
    private static Mutex? _mutex;

    /// <summary>True when another Earshot process is recording/watching (holds the mutex).</summary>
    public static bool IsRunningElsewhere()
    {
        if (_mutex is not null)
        {
            return false;
        }

        if (!Mutex.TryOpenExisting(Name, out var existing))
        {
            return false;
        }

        existing.Dispose();
        return true;
    }

    public static bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, Name, out var createdNew);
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
}

/// <summary>Set by "run" when a downloaded update should be installed after shutdown.</summary>
internal sealed record RestartRequest(string? NewExecutable)
{
    public static RestartRequest? Pending { get; set; }
}
