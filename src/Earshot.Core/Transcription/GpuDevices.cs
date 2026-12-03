using System.Globalization;
using System.Text.RegularExpressions;

namespace Earshot.Core.Transcription;

/// <summary>A GPU as whisper.cpp lists it; <paramref name="Integrated"/> = shares the system memory (Intel/AMD iGPU).</summary>
public sealed record GpuDevice(int Index, string Name, bool Integrated);

/// <summary>
/// The GPUs whisper.cpp found, read from its log while the model loads (Whisper.net has no API for them):
/// "ggml_vulkan: 1 = NVIDIA GeForce RTX 3070 (NVIDIA) | uma: 0 | ..." or "  Device 0: NVIDIA GeForce RTX 3070, compute capability 8.6".
/// </summary>
public static partial class GpuDevices
{
    private static readonly Lock Gate = new();
    private static readonly SortedDictionary<int, GpuDevice> Devices = [];

    public static void Observe(string message)
    {
        foreach (var line in message.Split('\n'))
        {
            var device = Parse(line);
            if (device is not null)
            {
                lock (Gate)
                {
                    Devices[device.Index] = device;
                }
            }
        }
    }

    public static GpuDevice? Parse(string line)
    {
        var vulkan = VulkanLine().Match(line);
        if (vulkan.Success)
        {
            return new GpuDevice(int.Parse(vulkan.Groups[1].Value, CultureInfo.InvariantCulture), vulkan.Groups[2].Value.Trim(), vulkan.Groups[3].Value == "1");
        }

        var cuda = CudaLine().Match(line);
        return cuda.Success
            ? new GpuDevice(int.Parse(cuda.Groups[1].Value, CultureInfo.InvariantCulture), cuda.Groups[2].Value.Trim(), Integrated: false)
            : null;
    }

    public static IReadOnlyList<GpuDevice> Snapshot()
    {
        lock (Gate)
        {
            return Devices.Values.ToList();
        }
    }

    public static string? Name(int index)
    {
        lock (Gate)
        {
            return Devices.TryGetValue(index, out var device) ? device.Name : null;
        }
    }

    /// <summary>The first dedicated GPU when the first one listed is integrated; null to keep the first one.</summary>
    public static int? PreferredIndex(IReadOnlyList<GpuDevice> devices)
    {
        if (devices.Count == 0 || !devices[0].Integrated)
        {
            return null;
        }

        return devices.FirstOrDefault(d => !d.Integrated)?.Index;
    }

    /// <summary>Vulkan backend: the device name ends at its vendor in parentheses, before "| uma:".</summary>
    [GeneratedRegex(@"ggml_vulkan:\s*(\d+)\s*=\s*(.+?)\s*(?:\([^()]*\))?\s*\|\s*uma:\s*(\d)")]
    private static partial Regex VulkanLine();

    [GeneratedRegex(@"^\s*Device\s+(\d+):\s*([^,]+),\s*compute capability")]
    private static partial Regex CudaLine();
}
