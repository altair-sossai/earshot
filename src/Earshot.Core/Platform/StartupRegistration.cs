using Microsoft.Win32;

namespace Earshot.Core.Platform;

/// <summary>Registers Earshot to start with Windows (current user only, no admin rights needed).</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    /// <summary>EARSHOT_STARTUP_NAME renames the registry value, so tests never touch the real one.</summary>
    private static string ValueName =>
        Environment.GetEnvironmentVariable("EARSHOT_STARTUP_NAME") is { Length: > 0 } name ? name : "Earshot";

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
