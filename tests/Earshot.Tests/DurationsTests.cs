using Earshot.Core;

namespace Earshot.Tests;

public class DurationsTests
{
    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(59, "00:59")]
    [InlineData(61, "01:01")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3723, "1:02:03")]
    [InlineData(25 * 3600 + 61, "25:01:01")] // the hours keep counting past a day
    [InlineData(-65, "01:05")] // a clock that moved back
    public void A_length_reads_in_minutes_and_hours(int seconds, string expected) =>
        Assert.Equal(expected, Durations.Short(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Fractions_of_a_second_are_dropped() =>
        Assert.Equal("00:01", Durations.Short(TimeSpan.FromMilliseconds(1999)));
}
