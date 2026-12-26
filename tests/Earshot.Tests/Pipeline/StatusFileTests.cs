using Earshot.Cli.Background;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.Tests.Pipeline;

public class StatusFileTests
{
    private static EngineStatus Recording() => new(
        EngineState.Recording, TriggerMode.MicActivity, "MSTeams", TimeSpan.FromSeconds(75), 0.4f, 0.2f, 1, null, 0, @"E:\t\a.md", null);

    [Fact]
    public void Snapshot_round_trips_through_the_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("status.json");
        var now = DateTimeOffset.Now;
        var events = new[] { new LogEntry(now, LogLevel.Warning, "something happened") };
        var snapshot = StatusSnapshot.From(Recording(), new EarshotOptions(), events, now);

        StatusFile.Write(snapshot, path);
        var read = StatusFile.Read(path);

        Assert.NotNull(read);
        Assert.Equal(EngineState.Recording, read.State);
        Assert.Equal("MSTeams", read.CurrentApp);
        Assert.Equal(TimeSpan.FromSeconds(75), read.RecordingElapsed);
        Assert.Equal(Environment.ProcessId, read.ProcessId);
        Assert.Equal("something happened", Assert.Single(read.Events).Message);
        Assert.Equal(LogLevel.Warning, read.Events[0].Level);
        Assert.False(read.IsStale(now.AddSeconds(2)));
        Assert.True(read.IsStale(now.AddSeconds(10)));
    }

    [Fact]
    public void A_version_waiting_for_the_user_goes_through_the_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("status.json");

        StatusFile.Write(StatusSnapshot.From(Recording(), new EarshotOptions(), [], DateTimeOffset.Now, availableUpdate: "1.2.3"), path);
        var waiting = StatusFile.Read(path);
        StatusFile.Write(StatusSnapshot.From(Recording(), new EarshotOptions(), [], DateTimeOffset.Now), path);
        var upToDate = StatusFile.Read(path);

        Assert.Equal("1.2.3", waiting?.AvailableUpdate);
        Assert.NotNull(upToDate);
        Assert.Null(upToDate.AvailableUpdate);
    }

    [Fact]
    public void Missing_or_corrupt_status_reads_as_null()
    {
        using var temp = new TempDirectory();
        Assert.Null(StatusFile.Read(temp.Combine("none.json")));
        File.WriteAllText(temp.Combine("bad.json"), "{ nope");
        Assert.Null(StatusFile.Read(temp.Combine("bad.json")));
    }

    [Fact]
    public void Delete_removes_the_file_and_tolerates_absence()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("status.json");
        StatusFile.Write(StatusSnapshot.From(Recording(), new EarshotOptions(), [], DateTimeOffset.Now), path);
        StatusFile.Delete(path);
        StatusFile.Delete(path);
        Assert.False(File.Exists(path));
    }
}

public class BackgroundModeTests
{
    [Fact]
    public void Background_process_starts_hidden_and_marked()
    {
        var info = BackgroundMode.CreateStartInfo(@"C:\Apps\earshot.exe", ["run", "--background"]);

        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.Equal(["run", "--background"], info.ArgumentList);
        Assert.Equal("1", info.Environment[BackgroundMode.Variable]);
        Assert.Equal(@"C:\Apps", info.WorkingDirectory);
    }

    [Fact]
    public void Startup_registration_uses_background_mode() =>
        Assert.Equal("\"C:\\Apps\\earshot.exe\" run --background", Earshot.Core.Platform.StartupRegistration.BuildCommand(@"C:\Apps\earshot.exe", "run --background"));
}
