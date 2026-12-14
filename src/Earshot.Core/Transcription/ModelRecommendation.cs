using Microsoft.Win32;

namespace Earshot.Core.Transcription;

/// <summary>Which Whisper model suits this computer, so a first run does not have to ask.</summary>
public static class ModelRecommendation
{
    /// <summary>The most accurate model: needs a graphics card with memory of its own to be quick.</summary>
    public const string Accurate = "large-v3-q5_0";

    /// <summary>Almost as accurate and several times faster: for computers without such a card.</summary>
    public const string Fast = "large-v3-turbo-q5_0";

    /// <summary>A 4 GB card reports a little less than 4 GB.</summary>
    private const long EnoughMemory = 3_500_000_000;

    /// <summary>The display adapters in the registry: each one's driver writes its memory there.</summary>
    private const string Adapters = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static string ForThisComputer() => For(VideoMemory());

    internal static string For(long videoMemory) => videoMemory >= EnoughMemory ? Accurate : Fast;

    /// <summary>Whether this computer has a graphics card quick enough for the larger models.</summary>
    public static bool HasStrongGraphics() => VideoMemory() >= EnoughMemory;

    /// <summary>The dedicated memory of the largest graphics card, in bytes; 0 when unknown.</summary>
    private static long VideoMemory()
    {
        long largest = 0;
        try
        {
            using var adapters = Registry.LocalMachine.OpenSubKey(Adapters);
            foreach (var name in adapters?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
            {
                using var adapter = adapters!.OpenSubKey(name);
                if (adapter?.GetValue("HardwareInformation.qwMemorySize") is long bytes)
                {
                    largest = Math.Max(largest, bytes);
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Unknown: the faster model is the safe choice.
        }

        return largest;
    }
}
