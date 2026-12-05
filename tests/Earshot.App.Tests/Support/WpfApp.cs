using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace Earshot.App.Tests.Support;

/// <summary>
/// The WPF application of the views tests, with the app's real styles, on a UI thread of its own: a process can have only
/// one, so every test of the class runs on it, one at a time.
/// </summary>
public sealed class WpfApp : IDisposable
{
    private static readonly string[] Dictionaries =
    [
        "pack://application:,,,/earshot-app;component/Themes/Dark.xaml",
        "pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml",
        "pack://application:,,,/MahApps.Metro;component/Styles/Fonts.xaml",
        "pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Blue.xaml",
        "pack://application:,,,/earshot-app;component/Themes/Styles.xaml",
    ];

    private readonly Thread _thread;
    private Dispatcher? _dispatcher;
    private Application? _application;
    private Exception? _startError;

    public WpfApp()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
                _application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var dictionary in Dictionaries)
                {
                    _application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(dictionary) });
                }
            }
            catch (Exception ex)
            {
                _startError = ex;
            }
            finally
            {
                ready.Set();
            }

            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "WPF views tests",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    /// <summary>Runs <paramref name="action"/> on the UI thread; a failure is reported with where in the XAML it happened.</summary>
    public void Run(Action<Application> action)
    {
        Exception? error = _startError;
        if (error is null)
        {
            _dispatcher!.Invoke(() =>
            {
                try
                {
                    action(_application!);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
        }

        if (error is not null)
        {
            throw new Xunit.Sdk.XunitException(Describe(error));
        }
    }

    public void Dispose()
    {
        _dispatcher?.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(10));
    }

    private static string Describe(Exception error)
    {
        var text = "";
        for (var e = error; e is not null; e = e.InnerException)
        {
            text += $"{e.GetType().Name}: {e.Message}" + (e is XamlParseException x ? $" (line {x.LineNumber}, {x.BaseUri})" : "") + "\n";
        }

        return text + error.StackTrace;
    }
}
