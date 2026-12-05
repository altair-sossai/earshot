using System.ComponentModel;
using Earshot.Core.Detection;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

/// <summary>The meeting's name, read from the windows of the app that holds the microphone while it is recorded.</summary>
public class MeetingTitleSamplerTests
{
    private static readonly MicUsage Teams = MicUsage.FromRegistryKey("C:#x#ms-teams.exe", false);
    private static readonly DateTimeOffset Start = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Reads_the_windows_at_most_once_every_ten_seconds()
    {
        var sampler = new MeetingTitleSampler(new FakeTitles { Titles = ["Chat | Microsoft Teams", "Sprint Review | Microsoft Teams"] });

        Assert.Equal(["Sprint Review"], sampler.Read(Start, Teams));
        Assert.Null(sampler.Read(Start.AddSeconds(9), Teams));
        Assert.Equal(["Sprint Review"], sampler.Read(Start.AddSeconds(10), Teams));
    }

    [Fact]
    public void Reads_nothing_without_an_app_a_source_or_windows_it_can_read()
    {
        Assert.Null(new MeetingTitleSampler(null).Read(Start, Teams));
        Assert.Null(new MeetingTitleSampler(new FakeTitles()).Read(Start, null));
        Assert.Null(new MeetingTitleSampler(new Unreadable()).Read(Start, Teams));
        Assert.Empty(new MeetingTitleSampler(new FakeTitles { Titles = ["Chat | Microsoft Teams"] }).Read(Start, Teams)!);
    }

    [Fact]
    public void Keeps_the_name_seen_most_often_until_the_next_meeting()
    {
        var sampler = new MeetingTitleSampler(new FakeTitles());

        Assert.Equal("Sprint Review", sampler.Add(["Sprint Review"]));
        Assert.Equal("Sprint Review", sampler.Add(["Planning"]));
        Assert.Equal("Planning", sampler.Add(["Planning", "Planning"]));

        sampler.Reset();
        Assert.Equal("Retro", sampler.Add(["Retro"]));
    }

    [Fact]
    public void A_new_meeting_reads_the_windows_again_at_once()
    {
        var sampler = new MeetingTitleSampler(new FakeTitles { Titles = ["Sprint Review | Microsoft Teams"] });
        Assert.NotNull(sampler.Read(Start, Teams));

        sampler.Reset();

        Assert.NotNull(sampler.Read(Start.AddSeconds(1), Teams));
    }

    private sealed class Unreadable : IMeetingTitleSource
    {
        public IReadOnlyList<string> WindowTitles(MicUsage app) => throw new Win32Exception(5);
    }
}
