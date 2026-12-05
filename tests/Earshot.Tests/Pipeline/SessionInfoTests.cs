using Earshot.Core.Audio;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

public class SessionInfoTests
{
    [Fact]
    public void A_track_is_in_the_session_folder()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Path);
        var session = store.Create("ms-teams", new DateTimeOffset(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3)));
        var track = new SessionTrack(TrackKind.Others, "others.wav");

        Assert.Equal(Path.Combine(session.Directory, "others.wav"), session.TrackPath(track));
    }

    [Fact]
    public void The_session_file_holds_only_what_it_held_before()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Path);
        var session = store.Create("ms-teams", new DateTimeOffset(2026, 12, 3, 9, 2, 0, TimeSpan.FromHours(-3)));
        session.Tracks.Add(new SessionTrack(TrackKind.Me, "me.wav"));
        store.Save(session);

        var json = File.ReadAllText(Path.Combine(session.Directory, SessionStore.FileName));

        Assert.DoesNotContain("TrackPath", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Directory", json, StringComparison.Ordinal);
        Assert.Contains("\"FileName\": \"me.wav\"", json, StringComparison.Ordinal);
    }
}
