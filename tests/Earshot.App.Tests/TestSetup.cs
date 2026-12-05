using System.Runtime.CompilerServices;
using Earshot.Core.Diagnostics;

namespace Earshot.App.Tests;

internal static class TestSetup
{
    /// <summary>Keeps test runs out of the real user's log folder.</summary>
    [ModuleInitializer]
    internal static void Initialize() =>
        Log.Configure(Path.Combine(Path.GetTempPath(), "earshot-app-tests", "logs"));
}
