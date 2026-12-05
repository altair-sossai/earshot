using Earshot.Core.Configuration;
using Microsoft.Win32;

namespace Earshot.Core.Platform;

/// <summary>Registers Earshot to start with Windows (current user only, no admin rights needed).</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string ValueName =>
        NameFor(Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable), Environment.GetEnvironmentVariable("EARSHOT_STARTUP_NAME"));

    /// <summary>
    /// The registry value: "Earshot", or for a copy with a home of its own (<c>EARSHOT_HOME</c>) a name of its own, like its
    /// locks, so it never replaces nor removes the installed Earshot's. EARSHOT_STARTUP_NAME renames it (tests).
    /// </summary>
    internal static string NameFor(string? home, string? overrideName) =>
        overrideName is { Length: > 0 } ? overrideName : EarshotPaths.InstanceName("Earshot", home is { Length: > 0 } ? home : null);

    public static string? GetCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    public static bool IsEnabled => GetCommand() is not null;

    public static string BuildCommand(string executablePath, string arguments) => $"\"{executablePath}\" {arguments}".TrimEnd();

    public static void Enable(string executablePath, string arguments = "run --background")
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        key.SetValue(ValueName, BuildCommand(executablePath, arguments), RegistryValueKind.String);
    }

    public static void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
