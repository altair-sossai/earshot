using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

public class SessionStoreTests
{
    [Fact]
    public void Creates_saves_and_finds_unfinished_sessions()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Path);
        var start = new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);

        var a = store.Create("chrome", start);
        var b = store.Create("chrome", start); // same second: unique directory
        b.Status = SessionStatus.Done;
        store.Save(b);

        Assert.NotEqual(a.Directory, b.Directory);
        var unfinished = Assert.Single(store.FindUnfinished());
        Assert.Equal(a.Id, unfinished.Id);
        Assert.Equal(SessionStatus.Recording, unfinished.Status);

        SessionStore.Delete(a);
        Assert.Empty(store.FindUnfinished());
    }

    [Fact]
    public void Finds_the_failed_sessions_only()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Path);
        var start = new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);
        foreach (var status in Enum.GetValues<SessionStatus>())
        {
            var session = store.Create(status.ToString(), start);
            session.Status = status;
            store.Save(session);
        }

        var failed = Assert.Single(store.FindFailed());

        Assert.Equal(nameof(SessionStatus.Failed), failed.App);
        Assert.Equal(SessionStatus.Failed, failed.Status);
    }

    [Fact]
    public void Screenshots_go_straight_to_the_transcripts_folder_and_are_persisted()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Combine("audio"));
        var output = new OutputOptions { TranscriptsDir = temp.Combine("transcripts") };
        var session = store.Create("teams", new DateTimeOffset(2026, 12, 2, 15, 10, 0, TimeSpan.Zero));

        // A transcript of an earlier meeting with the same name already exists: the folder gets "-2".
        Directory.CreateDirectory(temp.Combine("transcripts", "2026-12-02"));
        File.WriteAllText(temp.Combine("transcripts", "2026-12-02", "1510-teams.md"), "earlier");

        var first = store.AddScreenshot(session, output, TimeSpan.FromSeconds(754.6), [1], "  Sprint board  ");
        var second = store.AddScreenshot(session, output, TimeSpan.FromSeconds(754.9), [2], "");

        var folder = temp.Combine("transcripts", "2026-12-02", "1510-teams-2");
        Assert.Equal(folder, session.OutputBase);
        Assert.Equal(Path.Combine(folder, "00-12-34.png"), first.FullPath(session));
        Assert.Equal(Path.Combine(folder, "00-12-34-2.png"), second.FullPath(session));
        Assert.Equal("Sprint board", first.Window);
        Assert.Null(second.Window);
        Assert.Equal([2], File.ReadAllBytes(second.FullPath(session)));

        var loaded = store.Load(session.Directory)!;
        Assert.Equal([first, second], loaded.Screenshots);
        Assert.Equal(folder, loaded.OutputBase);
    }

    [Fact]
    public void Screenshots_saved_by_0_1_10_are_relative_to_the_session()
    {
        var session = new SessionInfo { Id = "x", App = "teams", Directory = @"C:\rec\x" };
        Assert.Equal(@"C:\rec\x\screenshots\00-00-11.png", new SessionScreenshot(TimeSpan.Zero, "screenshots/00-00-11.png", null).FullPath(session).Replace('/', '\\'));
    }

    [Fact]
    public void Folder_names_that_clash_get_a_number_when_created_and_when_moved()
    {
        using var temp = new TempDirectory();
        var store = new SessionStore(temp.Combine("C", "recordings"));
        var start = new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);

        var names = Enumerable.Range(0, 3).Select(_ => Path.GetFileName(store.Create("chrome", start).Directory)).ToList();

        Assert.Equal(["20261202-093000-chrome", "20261202-093000-chrome-2", "20261202-093000-chrome-3"], names);

        var target = temp.Combine("E", "recordings");
        Directory.CreateDirectory(Path.Combine(target, "20261202-093000-chrome"));
        Directory.CreateDirectory(Path.Combine(target, "20261202-093000-chrome-2"));
        var moved = store.MoveAll(target + "\\");

        Assert.Equal(
            ["20261202-093000-chrome-2-2", "20261202-093000-chrome-3", "20261202-093000-chrome-3-2"],
            moved.Select(s => Path.GetFileName(s.Directory)).Order(StringComparer.Ordinal).ToList());
        Assert.Empty(new SessionStore(temp.Combine("C", "recordings")).MoveAll(temp.Combine("C", "recordings") + "\\"));
    }

    [Fact]
    public void Ignores_folders_without_valid_metadata()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.Combine("random"));
        Directory.CreateDirectory(temp.Combine("broken"));
        File.WriteAllText(temp.Combine("broken", SessionStore.FileName), "{");
        Assert.Empty(new SessionStore(temp.Path).All());
    }

    [Fact]
    public void Moving_recordings_keeps_unfinished_sessions_and_relinks_transcripts()
    {
        using var temp = new TempDirectory();
        var oldDir = temp.Combine("C", "recordings");
        var newDir = temp.Combine("E", "Earshot", "recordings");
        var store = new SessionStore(oldDir);
        var start = new DateTimeOffset(2026, 12, 2, 14, 0, 0, TimeSpan.FromHours(-3));

        var done = store.Create("ms-teams", start);
        AudioFactory.WriteSilentWav(Path.Combine(done.Directory, "others.wav"), TimeSpan.FromSeconds(1));
        var output = new OutputOptions { TranscriptsDir = temp.Combine("E", "Earshot") };
        var metadata = new TranscriptMetadata("ms-teams", start, start.AddMinutes(30), "pt", "m", null, done.Directory);
        done.TranscriptPath = TranscriptWriter.Write(output, metadata, []);
        done.Status = SessionStatus.Done;
        store.Save(done);

        var pending = store.Create("chrome", start.AddHours(1));
        pending.Status = SessionStatus.Pending;
        store.Save(pending);

        var moved = store.MoveAll(newDir);

        Assert.Equal(2, moved.Count);
        Assert.Empty(Directory.GetDirectories(oldDir));
        var after = new SessionStore(newDir);
        Assert.Single(after.FindUnfinished());
        var newDone = Path.Combine(newDir, Path.GetFileName(done.Directory));
        Assert.True(File.Exists(Path.Combine(newDone, "others.wav")));
        var text = File.ReadAllText(done.TranscriptPath);
        Assert.Contains(newDone.Replace(@"\", @"\\"), text, StringComparison.Ordinal);
        Assert.DoesNotContain(done.Directory.Replace(@"\", @"\\"), text, StringComparison.Ordinal);

        Assert.Empty(after.MoveAll(newDir)); // already there
    }
}
