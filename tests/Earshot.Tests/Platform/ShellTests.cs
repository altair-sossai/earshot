using Earshot.Core.Platform;

namespace Earshot.Tests.Platform;

public class ShellTests
{
    [Fact]
    public void Opening_what_is_not_there_is_logged_not_thrown()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"earshot-missing-{Guid.NewGuid():N}", "meeting.md");

        var thrown = Record.Exception(() => Shell.Open(missing));

        Assert.Null(thrown);
        Assert.False(File.Exists(missing));
    }
}
