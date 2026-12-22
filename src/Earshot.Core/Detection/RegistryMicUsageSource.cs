using Earshot.Core.Diagnostics;
using Microsoft.Win32;

namespace Earshot.Core.Detection;

/// <summary>
/// Reads Windows' privacy "capability access" store, the same data behind the microphone-in-use
/// indicator in the taskbar. An app is using the microphone while its LastUsedTimeStop is 0.
/// </summary>
public sealed class RegistryMicUsageSource : IMicUsageSource
{
    private const string MicrophoneKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    public IReadOnlyList<MicUsage> GetActive() => Read(IsInUse);

    /// <summary>Every app Windows remembers for the microphone, used now or not.</summary>
    public static IReadOnlyList<MicUsage> GetRemembered() => Read(_ => true);

    private static List<MicUsage> Read(Func<RegistryKey, bool> include)
    {
        var result = new List<MicUsage>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(MicrophoneKey);
            if (root is null)
            {
                return result;
            }

            foreach (var name in root.GetSubKeyNames())
            {
                if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
                {
                    using var nonPackaged = root.OpenSubKey(name);
                    if (nonPackaged is null)
                    {
                        continue;
                    }

                    foreach (var appName in nonPackaged.GetSubKeyNames())
                    {
                        using var app = nonPackaged.OpenSubKey(appName);
                        if (app is not null && include(app))
                        {
                            result.Add(MicUsage.FromRegistryKey(appName, isPackaged: false));
                        }
                    }

                    continue;
                }

                using var packaged = root.OpenSubKey(name);
                if (packaged is not null && include(packaged))
                {
                    result.Add(MicUsage.FromRegistryKey(name, isPackaged: true));
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warning($"Could not read microphone usage from the registry: {ex.Message}");
        }

        return result;
    }

    internal static bool IsInUse(long? start, long? stop) => start is > 0 && stop is 0;

    private static bool IsInUse(RegistryKey key) =>
        IsInUse(ToLong(key.GetValue("LastUsedTimeStart")), ToLong(key.GetValue("LastUsedTimeStop")));

    private static long? ToLong(object? value) => value switch
    {
        long l => l,
        int i => i,
        _ => null,
    };
}
