using Earshot.Core.Output;
using Earshot.Tests.Support;

namespace Earshot.Tests.Output;

/// <summary>The transcript files the library, the recent list and the retention look through.</summary>
public class TranscriptFilesTests
{
    [Fact]
    public void Lists_md_and_txt_files_in_every_folder_with_the_summaries_left_to_the_caller()
    {
        using var temp = new TempDirectory();
        var day = Directory.CreateDirectory(temp.Combine("2026-12-03")).FullName;
        var shots = Directory.CreateDirectory(Path.Combine(day, "1400-teams")).FullName;
        File.WriteAllText(Path.Combine(day, "1400-teams.md"), "");
        File.WriteAllText(Path.Combine(day, "1400-teams.summary.md"), "");
        File.WriteAllText(Path.Combine(day, "1400-teams.details.json"), "");
        File.WriteAllText(Path.Combine(day, "1500-zoom.txt"), "");
        File.WriteAllText(Path.Combine(shots, "00-12-34.png"), "");
        File.WriteAllText(temp.Combine("notes.MD"), ""); // the extension is matched as written

        Assert.Equal(
            ["1400-teams.md", "1400-teams.summary.md", "1500-zoom.txt"],
            TranscriptFiles.Enumerate(temp.Path).Select(f => f.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["1400-teams.md", "1500-zoom.txt"],
            TranscriptFiles.Meetings(temp.Path).Select(f => f.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Only_the_retention_skips_hidden_files()
    {
        using var temp = new TempDirectory();
        var hidden = temp.Combine("hidden.md");
        File.WriteAllText(hidden, "");
        File.SetAttributes(hidden, FileAttributes.Hidden);

        Assert.Equal(["hidden.md"], TranscriptFiles.Enumerate(temp.Path).Select(f => f.Name));
        Assert.Empty(TranscriptFiles.Enumerate(temp.Path, skipInaccessible: true));

        File.SetAttributes(hidden, FileAttributes.Normal);
    }
}
