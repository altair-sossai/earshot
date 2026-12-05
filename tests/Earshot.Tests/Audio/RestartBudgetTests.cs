using Earshot.Core.Audio;

namespace Earshot.Tests.Audio;

public class RestartBudgetTests
{
    private static readonly TimeSpan Stable = TimeSpan.FromMinutes(1);

    [Fact]
    public void A_capture_that_keeps_dropping_right_away_is_given_up()
    {
        var budget = new RestartBudget(3, Stable);
        var now = TimeSpan.Zero;
        budget.Started(now);

        var granted = new List<bool>();
        for (var i = 0; i < 5; i++)
        {
            now += TimeSpan.FromSeconds(2);
            granted.Add(budget.TryTake(now));
            budget.Started(now + TimeSpan.FromSeconds(1));
        }

        Assert.Equal([true, true, true, false, false], granted);
    }

    [Fact]
    public void A_long_meeting_survives_drops_that_are_far_apart()
    {
        var budget = new RestartBudget(3, Stable);
        var now = TimeSpan.Zero;
        budget.Started(now);

        for (var drop = 0; drop < 10; drop++)
        {
            now += TimeSpan.FromMinutes(5);
            Assert.True(budget.TryTake(now), $"drop {drop + 1}");
            budget.Started(now + TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public void A_restart_that_fails_counts_as_one_in_a_row()
    {
        var budget = new RestartBudget(2, Stable);
        budget.Started(TimeSpan.Zero);

        Assert.True(budget.TryTake(TimeSpan.FromMinutes(10)));
        // No Started: the restart failed, and the next try comes long after without a capture having run.
        Assert.True(budget.TryTake(TimeSpan.FromMinutes(20)));
        Assert.False(budget.TryTake(TimeSpan.FromMinutes(30)));
    }
}
