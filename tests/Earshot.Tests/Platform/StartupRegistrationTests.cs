using Earshot.Core.Platform;

namespace Earshot.Tests.Platform;

public class StartupRegistrationTests
{
    [Fact]
    public void The_installed_earshot_keeps_its_entry_and_a_copy_with_its_own_home_gets_another()
    {
        Assert.Equal("Earshot", StartupRegistration.NameFor(home: null, overrideName: null));

        var copy = StartupRegistration.NameFor(@"C:\sandbox\home", overrideName: null);
        Assert.StartsWith("Earshot.", copy, StringComparison.Ordinal);
        Assert.Equal(copy, StartupRegistration.NameFor(@"c:\SANDBOX\home\", overrideName: null)); // the same folder
        Assert.NotEqual(copy, StartupRegistration.NameFor(@"C:\other\home", overrideName: null));

        Assert.Equal("Earshot.Tests.1", StartupRegistration.NameFor(@"C:\sandbox\home", "Earshot.Tests.1"));
    }
}
