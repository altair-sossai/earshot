using System.Runtime.InteropServices;

namespace Earshot.Core.Platform;

/// <summary>Whether the computer is running on its battery right now.</summary>
public interface IPowerSource
{
    /// <summary>True on battery; false when plugged in, on a desktop without a battery, or when Windows cannot tell.</summary>
    bool OnBattery { get; }
}

/// <summary>The power source Windows reports (<c>GetSystemPowerStatus</c>).</summary>
public sealed class WindowsPowerSource : IPowerSource
{
    public bool OnBattery => GetSystemPowerStatus(out var status) && status.ACLineStatus == AcOffline;

    private const byte AcOffline = 0;

#pragma warning disable CS0649 // filled in by Windows
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }
#pragma warning restore CS0649

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}
