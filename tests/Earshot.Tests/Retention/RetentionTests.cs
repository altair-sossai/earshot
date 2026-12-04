using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Retention;
using Earshot.Tests.Support;

namespace Earshot.Tests.Retention;

public class RetentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static EarshotOptions Options(TempDirectory temp, int days = 7)
    {
        var options = new EarshotOptions();
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        options.Output.AudioDir = temp.Combine("audio");
        options.Retention.Days = days;
        return options;
    }

    private static string WriteTranscript(EarshotOptions options, DateTimeOffset start, OutputFormat format = OutputFormat.Markdown)
    {
        options.Output.Format = format;
        var path = TranscriptWriter.Write(options.Output, new TranscriptMetadata("teams", start, start.AddMinutes(30), "pt", "m", null), []);
        File.SetLastWriteTimeUtc(path, start.UtcDateTime);
        return path;
    }

    private static SessionInfo Session(SessionStore store, DateTimeOffset start, SessionStatus status)
    {
        var session = store.Create("zoom", start);
        session.EndedAt = start.AddMinutes(30);
        session.Status = status;
        store.Save(session);
        File.WriteAllBytes(Path.Combine(session.Directory, "me.wav"), new byte[1000]);
        return session;
    }

    [Fact]
    public void Deletes_old_transcripts_and_keeps_recent_ones()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var old = WriteTranscript(options, Now.AddDays(-10));
        var oldText = WriteTranscript(options, Now.AddDays(-9), OutputFormat.Text);
        var recent = WriteTranscript(options, Now.AddDays(-2));

        var result = RetentionService.Run(options, Now);

        Assert.Equal(2, result.Transcripts.Count);
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(oldText));
        Assert.True(File.Exists(recent));
        Assert.False(Directory.Exists(Path.GetDirectoryName(old)), "empty date folder should be removed");
    }

    [Fact]
    public void Never_touches_files_that_earshot_did_not_write()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        Directory.CreateDirectory(options.Output.TranscriptsDir);
        var mine = Path.Combine(options.Output.TranscriptsDir, "my-notes.md");
        File.WriteAllText(mine, "# Notes I wrote myself");
        File.SetLastWriteTimeUtc(mine, Now.AddYears(-1).UtcDateTime);

        RetentionService.Run(options, Now);

        Assert.True(File.Exists(mine));
    }

    [Fact]
    public void Deletes_old_finished_recordings_but_never_pending_or_failed_ones()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var store = new SessionStore(options.Output.AudioDir);
        var done = Session(store, Now.AddDays(-8), SessionStatus.Done);
        var failed = Session(store, Now.AddDays(-30), SessionStatus.Failed);
        var pending = Session(store, Now.AddDays(-30), SessionStatus.Pending);
        var recent = Session(store, Now.AddDays(-1), SessionStatus.Done);

        var result = RetentionService.Run(options, Now);

        Assert.Single(result.Sessions);
        Assert.False(Directory.Exists(done.Directory));
        Assert.True(Directory.Exists(failed.Directory)); // no transcript yet: kept for "earshot retry"
        Assert.True(Directory.Exists(pending.Directory));
        Assert.True(Directory.Exists(recent.Directory));
        Assert.True(result.Bytes > 0);
    }

    [Fact]
    public void Dry_run_reports_without_deleting()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var old = WriteTranscript(options, Now.AddDays(-10));

        var result = RetentionService.Run(options, Now, dryRun: true);

        Assert.Single(result.Transcripts);
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void Zero_days_keeps_everything_and_switches_can_disable_each_kind()
    {
        using var temp = new TempDirectory();
        var options = Options(temp, days: 0);
        var old = WriteTranscript(options, Now.AddDays(-100));
        Assert.Equal(0, RetentionService.Run(options, Now).Count);
        Assert.True(File.Exists(old));

        options.Retention.Days = 7;
        options.Retention.DeleteTranscripts = false;
        Assert.Equal(0, RetentionService.Run(options, Now).Count);
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        var old = WriteTranscript(options, Now.AddDays(-10));
        var oldSummary = MeetingSummary.PathOf(old);
        Assert.Equal(Path.ChangeExtension(old, null) + ".summary.md", oldSummary);
        File.WriteAllText(oldSummary, "---\ngenerator: Earshot 0.1.20\n---\n# Resumo"); // copied front matter
        File.SetLastWriteTimeUtc(oldSummary, Now.AddDays(-10).UtcDateTime);

        var recent = WriteTranscript(options, Now.AddDays(-2));
        var recentSummary = MeetingSummary.PathOf(recent);
        File.WriteAllText(recentSummary, "# Resumo");
        Assert.False(RetentionService.IsEarshotTranscript(oldSummary));

        var result = RetentionService.Run(options, Now);

        Assert.Equal([old], result.Transcripts);
        Assert.False(File.Exists(oldSummary));
        Assert.True(File.Exists(recentSummary));
    }

    [Fact]
    public void Default_retention_is_thirty_days() => Assert.Equal(30, new EarshotOptions().Retention.Days);
}
