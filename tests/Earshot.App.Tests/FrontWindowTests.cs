using Earshot.Core.Platform;

namespace Earshot.App.Tests;

/// <summary>
/// One Earshot window at a time, shared by the app and the command line's dashboard. Each test uses its own
/// kernel object names, so a real Earshot window on this machine is never touched.
/// </summary>
[Collection(nameof(FrontWindowTests))]
public sealed class FrontWindowTests : IDisposable
{
    private readonly string _name;

    public FrontWindowTests()
    {
        _name = FrontWindow.Name;
        FrontWindow.Name = @"Local\Earshot.Test." + Guid.NewGuid().ToString("N");
    }

    public void Dispose()
    {
        FrontWindow.Release();
        FrontWindow.Name = _name;
    }

    [Fact]
    public async Task OpeningAgainBringsTheOpenWindowForward()
    {
        using var shown = new ManualResetEventSlim();
        Assert.True(FrontWindow.TryClaim(shown.Set));

        // A second Earshot window (another process in real life) cannot claim it and asks the first to show.
        var second = Task.Run(() => FrontWindow.TryClaim(() => { }));

        Assert.False(await second);
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task TheAppCanAskTheDashboardToGiveWay()
    {
        using var closing = new ManualResetEventSlim();
        var dashboard = new Thread(() =>
        {
            // The dashboard: claims the window and, when asked, closes and releases it.
            Assert.True(FrontWindow.TryClaim(() => { }, closing.Set));
            closing.Wait(TimeSpan.FromSeconds(10));
            FrontWindow.Release();
        });
        dashboard.Start();
        Assert.True(SpinWait.SpinUntil(() => FrontWindow.AskToShow(), TimeSpan.FromSeconds(5)), "the dashboard never claimed the window");

        // The app: asks it to close and waits for the role.
        Assert.True(FrontWindow.RequestClose());
        var app = Task.Run(() => FrontWindow.TryClaim(() => { }, wait: TimeSpan.FromSeconds(5)));

        Assert.True(await app);
        Assert.True(dashboard.Join(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void WithoutAnOpenWindowNothingIsSignaled()
    {
        Assert.False(FrontWindow.AskToShow());
        Assert.False(FrontWindow.RequestClose());
    }

    [Fact]
    public void TheAppDoesNotCloseWhenAskedToGiveWay()
    {
        // The app claims without a close handler: a second app cannot make it close.
        Assert.True(FrontWindow.TryClaim(() => { }));
        Assert.False(FrontWindow.RequestClose());
    }
}
