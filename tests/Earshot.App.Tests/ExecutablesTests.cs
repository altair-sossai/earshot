using Earshot.Core.Platform;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>The app and the command line find each other side by side in the install folder.</summary>
public sealed class ExecutablesTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData(@"C:\E\earshot-app.exe", @"C:\E\earshot-app.exe")]
    [InlineData(@"C:\E\earshot-app.exe.old", @"C:\E\earshot-app.exe")]
    [InlineData(@"C:\E\earshot-app.exe.old2", @"C:\E\earshot-app.exe")]
    [InlineData(@"C:\E\earshot-app.exe.older", @"C:\E\earshot-app.exe.older")]
    public void AnUpdatedWindowFindsItsInstalledFile(string running, string installed) =>
        Assert.Equal(installed, Executables.InstalledPath(running));

    [Fact]
    public void FindsTheOtherProgramNextToIt()
    {
        var cli = Path.Combine(_temp.Path, Executables.CliFileName);
        var app = Path.Combine(_temp.Path, Executables.AppFileName);
        File.WriteAllText(cli, "");

        Assert.Null(Executables.FindApp(cli));

        File.WriteAllText(app, "");
        Assert.Equal(app, Executables.FindApp(cli));
        if (Environment.GetEnvironmentVariable(Executables.CliVariable) is null)
        {
            Assert.Equal(cli, Executables.FindCli(app));
        }
    }
}
