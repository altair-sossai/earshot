using Earshot.Core;
using Earshot.Tests.Support;

namespace Earshot.Tests.Platform;

public class SafeFileTests
{
    [Fact]
    public void Deleting_a_file_that_is_there_or_already_gone_works()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("a.txt");
        File.WriteAllText(file, "x");

        Assert.True(SafeFile.TryDelete(file));
        Assert.False(File.Exists(file));
        Assert.True(SafeFile.TryDelete(file)); // already gone
        Assert.False(SafeFile.TryDelete(temp.Combine("no such folder", "b.txt"))); // no error either
    }

    [Fact]
    public void A_file_in_use_is_left_alone_without_an_error()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("locked.txt");
        File.WriteAllText(file, "x");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(SafeFile.TryDelete(file));
            Assert.False(SafeFile.TryDeleteDirectory(temp.Path));
        }

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Deleting_a_folder_removes_everything_in_it()
    {
        using var temp = new TempDirectory();
        var folder = Directory.CreateDirectory(temp.Combine("staging", "inner")).Parent!.FullName;
        File.WriteAllText(Path.Combine(folder, "inner", "file.bin"), "x");

        Assert.True(SafeFile.TryDeleteDirectory(folder));
        Assert.False(Directory.Exists(folder));
        Assert.True(SafeFile.TryDeleteDirectory(folder)); // nothing left to delete
    }

    [Fact]
    public void Try_reports_whether_the_file_system_allowed_the_operation()
    {
        Assert.True(SafeFile.Try(() => { }));
        Assert.False(SafeFile.Try(() => throw new IOException("in use")));
        Assert.False(SafeFile.Try(() => throw new UnauthorizedAccessException("protected")));
        Assert.Throws<InvalidOperationException>(() => SafeFile.Try(() => throw new InvalidOperationException("a bug is not hidden")));
    }

    [Fact]
    public void An_atomic_write_replaces_the_file_in_utf8_without_a_bom_and_leaves_no_temporary_file()
    {
        using var temp = new TempDirectory();
        var file = temp.Combine("config.json");
        File.WriteAllText(file, "old content that is longer than the new one");

        SafeFile.WriteAllTextAtomic(file, "{\"name\":\"Ação\"}");

        var bytes = File.ReadAllBytes(file);
        Assert.NotEqual(0xEF, bytes[0]); // no byte-order mark
        Assert.Equal("{\"name\":\"Ação\"}", File.ReadAllText(file));
        Assert.False(File.Exists(file + ".tmp"));
        Assert.Single(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public void Writes_a_file_that_somebody_is_reading_at_that_moment()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("tasks.json");
        SafeFile.WriteAllTextAtomic(path, "old");
        var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // A thread of its own: a busy thread pool (the other tests, a small CI machine) could keep the file open for too long.
        var closing = new Thread(() =>
        {
            Thread.Sleep(40);
            reader.Dispose();
        });
        closing.Start();

        SafeFile.WriteAllTextAtomic(path, "new");

        closing.Join();
        Assert.Equal("new", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void A_file_that_stays_in_use_is_said()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("tasks.json");
        SafeFile.WriteAllTextAtomic(path, "old");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var problem = Record.Exception(() => SafeFile.WriteAllTextAtomic(path, "new"));
            Assert.True(problem is IOException or UnauthorizedAccessException);
        }

        Assert.Equal("old", File.ReadAllText(path));
    }
}
