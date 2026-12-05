using Earshot.Cli.Background;
using Earshot.Cli.Infrastructure;
using Earshot.Cli.Screenshots;
using Earshot.Core.Configuration;

namespace Earshot.Tests.Cli;

/// <summary>The message loop thread of the tray icon and the screenshot shortcut.</summary>
public class StaMessageLoopTests
{
    [Fact]
    public void Runs_the_body_on_a_thread_of_its_own_until_disposed()
    {
        Thread? thread = null;
        ApartmentState? apartment = null;
        StaMessageLoop? loop = null;
        loop = new StaMessageLoop("Earshot test loop", () =>
        {
            thread = Thread.CurrentThread;
            apartment = Thread.CurrentThread.GetApartmentState();
            loop!.CreateInvoker();
            loop.Run();
        });

        loop.Start();

        Assert.NotNull(thread);
        Assert.Equal("Earshot test loop", thread.Name);
        Assert.True(thread.IsBackground);
        Assert.Equal(ApartmentState.STA, apartment);
        Assert.True(thread.IsAlive, "the loop runs once Start returns");

        var ranOn = (Thread?)loop.Invoker!.Invoke(() => Thread.CurrentThread);
        Assert.Same(thread, ranOn);

        loop.Dispose();
        Assert.False(thread.IsAlive, "disposing ends the loop and its thread");
    }

    [Fact]
    public void A_body_that_gives_up_releases_start_at_once()
    {
        StaMessageLoop? loop = null;
        loop = new StaMessageLoop("Earshot test loop", () => loop!.Release());
        var started = System.Diagnostics.Stopwatch.StartNew();

        loop.Start();

        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5), $"Start waited {started.Elapsed}");
        Assert.Null(loop.Invoker);
        loop.Dispose();
    }

    [Fact]
    public void The_tray_icon_starts_and_goes_away()
    {
        var tray = new TrayIcon(() => null, () => false, new TrayActions(() => { }, () => { }, () => { }, _ => { }, () => { }));
        var started = System.Diagnostics.Stopwatch.StartNew();

        tray.Start();
        tray.Dispose();

        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5), $"the tray took {started.Elapsed} to start and stop");
    }

    [Fact]
    public void A_screenshot_shortcut_already_taken_is_reported_without_waiting()
    {
        var options = new ScreenshotOptions { Hotkey = "Ctrl+Alt+Shift+F24", Sound = false, Flash = false };
        var notices = new List<string>();
        using var first = ScreenshotHotkey.Start(options, (_, _) => null, (title, _) => notices.Add(title));
        Assert.NotNull(first);
        Assert.Empty(notices);

        var started = System.Diagnostics.Stopwatch.StartNew();
        using var second = ScreenshotHotkey.Start(options, (_, _) => null, (title, _) => notices.Add(title));

        Assert.True(started.Elapsed < TimeSpan.FromSeconds(5), $"Start waited {started.Elapsed}");
        Assert.Equal(["Screenshot shortcut unavailable"], notices);
    }
}
