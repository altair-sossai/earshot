using Earshot.Cli.Infrastructure;

namespace Earshot.Tests.Cli;

public class DashboardWindowTests
{
    [Fact]
    public void Only_one_dashboard_window_at_a_time()
    {
        DashboardWindow.Name = @"Local\Earshot.Tests.Dashboard." + Guid.NewGuid().ToString("N");
        try
        {
            Assert.True(DashboardWindow.TryClaim());
            Assert.False(DashboardWindow.TryClaim()); // a second window asks the first to come forward instead

            DashboardWindow.Release(); // closing (or handing over) frees the role
            Assert.True(DashboardWindow.TryClaim(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            DashboardWindow.Release();
        }
    }

    [Fact]
    public void An_older_recorder_never_makes_the_window_reopen()
    {
        Assert.False(DashboardWindow.IsOutdated("0.0.1"));
        Assert.False(DashboardWindow.IsOutdated("not a version"));
    }
}
