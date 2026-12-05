using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Earshot.Core.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Earshot.Core.Detection;

/// <summary>
/// Finds applications capturing from any active microphone by enumerating WASAPI audio sessions
/// (the same information the Windows volume mixer uses). Works on every Windows 10/11 build and
/// for every kind of app (Store, desktop, browsers), unlike the privacy registry, whose usage
/// timestamps are not maintained on some builds.
/// </summary>
public sealed class AudioSessionMicUsageSource : IMicUsageSource
{
    private readonly int _ownProcessId = Environment.ProcessId;
    private DateTimeOffset _lastErrorLog = DateTimeOffset.MinValue;

    public IReadOnlyList<MicUsage> GetActive()
    {
        var result = new Dictionary<int, MicUsage>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (device)
                {
                    CollectActiveSessions(device, result);
                }
            }
        }
        catch (COMException ex)
        {
            LogThrottled($"Could not enumerate microphone sessions: {ex.Message}");
        }

        return result.Values.ToList();
    }

    private void CollectActiveSessions(MMDevice device, Dictionary<int, MicUsage> result)
    {
        try
        {
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            var sessions = manager.Sessions;
            for (var i = 0; i < sessions.Count; i++)
            {
                using var session = sessions[i];
                if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession)
                {
                    continue;
                }

                var processId = (int)session.GetProcessID;
                if (processId == 0 || processId == _ownProcessId || result.ContainsKey(processId))
                {
                    continue;
                }

                if (Describe(processId) is { } usage)
                {
                    result[processId] = usage with { DeviceId = device.ID };
                }
            }
        }
        catch (COMException ex)
        {
            LogThrottled($"Could not read sessions of '{device.FriendlyName}': {ex.Message}");
        }
    }

    internal static MicUsage? Describe(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);

            // Process.MainModule needs full access and fails for protected processes (games with
            // anti-cheat, elevated apps); QueryFullProcessImageName only needs limited access.
            var path = GetExecutablePath(processId) ?? process.ProcessName + ".exe";

            // Apps built on WebView2 (new WhatsApp, new Teams, ...) capture audio from a shared
            // msedgewebview2.exe process: report the app that owns it instead.
            if (IsGenericHost(path) && FindOwnerApp(processId) is { } owner)
            {
                path = owner;
            }

            return MicUsage.FromExecutablePath(path);
        }
        catch (ArgumentException)
        {
            return null; // exited meanwhile
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static readonly string[] GenericHosts = ["msedgewebview2.exe"];

    /// <summary>How far up the parents of a generic host its app is looked for.</summary>
    private const int MaxParentDepth = 8;

    /// <summary>The longest path Windows gives (in characters, long paths included).</summary>
    private const int MaxPathLength = 32768;

    /// <summary>The access that reads a process's path and parent, even of a protected or elevated one.</summary>
    private const uint ProcessQueryLimitedInformation = 0x1000;

    internal static bool IsGenericHost(string path) =>
        GenericHosts.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Walks up the parent chain until a process that is not a generic host is found.</summary>
    internal static string? FindOwnerApp(int processId)
    {
        var current = processId;
        for (var depth = 0; depth < MaxParentDepth; depth++)
        {
            var parent = GetParentProcessId(current);
            if (parent is not { } parentId || parentId == 0 || parentId == current)
            {
                return null;
            }

            var path = GetExecutablePath(parentId);
            if (path is null)
            {
                return null;
            }

            if (!IsGenericHost(path))
            {
                return path;
            }

            current = parentId;
        }

        return null;
    }

    internal static int? GetParentProcessId(int processId)
    {
        using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle.IsInvalid)
        {
            return null;
        }

        var info = new ProcessBasicInformation();
        var status = NtQueryInformationProcess(handle, 0, ref info, Marshal.SizeOf<ProcessBasicInformation>(), out _);
        return status == 0 ? (int)info.InheritedFromUniqueProcessId : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, ref ProcessBasicInformation information, int length, out int returnLength);

    internal static string? GetExecutablePath(int processId)
    {
        using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[MaxPathLength];
        var size = (uint)buffer.Length;
        return QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);

    private void LogThrottled(string message)
    {
        var now = DateTimeOffset.Now;
        if (now - _lastErrorLog > TimeSpan.FromMinutes(10))
        {
            Log.Warning(message);
            _lastErrorLog = now;
        }
    }
}

/// <summary>Union of several sources (one app reported by both counts once).</summary>
public sealed class CompositeMicUsageSource(params IMicUsageSource[] sources) : IMicUsageSource
{
    public IReadOnlyList<MicUsage> GetActive() =>
        sources.SelectMany(source => source.GetActive())
            .GroupBy(usage => usage.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
}
