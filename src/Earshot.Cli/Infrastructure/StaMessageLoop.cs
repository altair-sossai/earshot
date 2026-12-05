using System.Windows.Forms;

namespace Earshot.Cli.Infrastructure;

/// <summary>
/// A thread of its own running a Windows Forms message loop, for the tray icon and the screenshot shortcut. The body
/// given sets up what it shows on that thread, then calls <see cref="Run"/>; <see cref="Dispose"/> ends the loop.
/// </summary>
internal sealed class StaMessageLoop : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private ApplicationContext? _context;

    public StaMessageLoop(string name, ThreadStart body)
    {
        _thread = new Thread(body) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    /// <summary>Runs code on the loop's thread (BeginInvoke); null until the body calls <see cref="CreateInvoker"/>.</summary>
    public Control? Invoker { get; private set; }

    /// <summary>Starts the thread and waits (10 s at most) until the loop runs, or the body gave up (<see cref="Release"/>).</summary>
    public void Start()
    {
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>On the loop's thread: creates the <see cref="Invoker"/>.</summary>
    public Control CreateInvoker()
    {
        Invoker = new Control();
        Invoker.CreateControl();
        return Invoker;
    }

    /// <summary>On the loop's thread: runs the message loop until <see cref="Dispose"/>; <see cref="Start"/> returns.</summary>
    public void Run()
    {
        _context = new ApplicationContext();
        _ready.Set();
        Application.Run(_context);
    }

    /// <summary>The body failed or ended without a loop: <see cref="Start"/> stops waiting.</summary>
    public void Release() => _ready.Set();

    /// <summary>Ends the message loop and waits (3 s at most) for the thread.</summary>
    public void Dispose()
    {
        try
        {
            if (Invoker is { IsHandleCreated: true } invoker && _context is { } context)
            {
                invoker.Invoke(context.ExitThread);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
        }

        _thread.Join(TimeSpan.FromSeconds(3));
        _ready.Dispose();
    }
}
