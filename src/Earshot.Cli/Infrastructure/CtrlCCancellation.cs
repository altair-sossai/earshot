namespace Earshot.Cli.Infrastructure;

/// <summary>
/// A cancellation that the first Ctrl+C cancels while it is open, with the process kept running so the command stops
/// cleanly. Once it is disposed it no longer takes the key: a press then goes to the scopes still open, or, with none
/// left to cancel, ends the process as usual.
/// </summary>
public sealed class CtrlCCancellation : CancellationTokenSource
{
    private static readonly Lock Gate = new();
    private static readonly List<CtrlCCancellation> Open = [];
    private static bool _hooked;

    private readonly CancellationTokenRegistration _link;

    public CtrlCCancellation(CancellationToken token)
    {
        lock (Gate)
        {
            if (!_hooked)
            {
                Console.CancelKeyPress += (_, e) => e.Cancel |= Press();
                _hooked = true;
            }

            Open.Add(this);
        }

        _link = token.Register(static state => ((CtrlCCancellation)state!).CancelQuietly(), this);
    }

    /// <summary>What a Ctrl+C does: cancels every open scope not cancelled yet; true when it cancelled one.</summary>
    internal static bool Press()
    {
        CtrlCCancellation[] open;
        lock (Gate)
        {
            open = [.. Open.Where(c => !c.IsCancellationRequested)];
        }

        foreach (var scope in open)
        {
            scope.CancelQuietly();
        }

        return open.Length > 0;
    }

    private void CancelQuietly()
    {
        try
        {
            Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the lookup and the cancel: it no longer has anyone to stop.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (Gate)
            {
                Open.Remove(this);
            }

            _link.Dispose();
        }

        base.Dispose(disposing);
    }
}
