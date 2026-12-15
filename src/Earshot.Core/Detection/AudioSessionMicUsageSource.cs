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
/// timestamps are not maintained on some builds. When <paramref name="readOutputs"/> says so, the same
/// sessions on the outputs tell where each of those apps plays the other participants
/// (<see cref="MicUsage.OutputDeviceIds"/>); otherwise the outputs are not read at all.
/// </summary>
/// <param name="readOutputs">Whether to read the outputs (asked on every poll; <see cref="Configuration.AudioOptions.FollowAppOutput"/>). Default: never.</param>
public sealed class AudioSessionMicUsageSource(Func<bool>? readOutputs = null) : IMicUsageSource
{
    /// <summary>A session peak above this is sound, not silence (the meter goes from 0 to 1).</summary>
    private const float SoundPeak = 0.001f;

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

            if (result.Count > 0 && readOutputs?.Invoke() == true)
            {
                var playing = new List<PlayingSession>();
                foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    using (device)
                    {
                        CollectPlayingSessions(device, playing);
                    }
                }

                return WithOutputs(result, playing, Describe);
            }
        }
        catch (COMException ex)
        {
            LogThrottled($"Could not enumerate microphone sessions: {ex.Message}");
        }

        return result.Values.ToList();
    }

    /// <summary>A process with a stream open on an output, and whether it is making sound there right now.</summary>
    internal readonly record struct PlayingSession(int ProcessId, string DeviceId, bool Sounding);

    /// <summary>
    /// Adds to each app capturing the microphone the outputs it plays on, and those it makes sound on right now. A
    /// playing process belongs to an app when it describes as the same executable or package: Teams captures and
    /// plays from different WebView2 processes, Chrome from its audio service.
    /// </summary>
    internal static IReadOnlyList<MicUsage> WithOutputs(
        IReadOnlyDictionary<int, MicUsage> capturing,
        IEnumerable<PlayingSession> playing,
        Func<int, MicUsage?> describe)
    {
        var known = capturing.ToDictionary(pair => pair.Key, pair => (MicUsage?)pair.Value);
        var outputs = new Dictionary<string, (List<string> All, List<string> Sounding)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (processId, deviceId, sounding) in playing)
        {
            if (!known.TryGetValue(processId, out var usage))
            {
                usage = describe(processId);
                known[processId] = usage;
            }

            if (usage is null || !capturing.Values.Any(app => string.Equals(app.Key, usage.Key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!outputs.TryGetValue(usage.Key, out var devices))
            {
                devices = ([], []);
                outputs[usage.Key] = devices;
            }

            AddOnce(devices.All, deviceId);
            if (sounding)
            {
                AddOnce(devices.Sounding, deviceId);
            }
        }

        return capturing.Values
            .Select(app => outputs.TryGetValue(app.Key, out var devices)
                ? app with { OutputDeviceIds = devices.All, SoundingOutputDeviceIds = devices.Sounding }
                : app)
            .ToList();

        static void AddOnce(List<string> devices, string deviceId)
        {
            if (!devices.Contains(deviceId, StringComparer.OrdinalIgnoreCase))
            {
                devices.Add(deviceId);
            }
        }
    }

    /// <summary>The processes playing on this output right now (a stream open, even while it is silent).</summary>
    private void CollectPlayingSessions(MMDevice device, List<PlayingSession> playing)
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
                if (processId != 0 && processId != _ownProcessId)
                {
                    playing.Add(new PlayingSession(processId, device.ID, IsSounding(session)));
                }
            }
        }
        catch (COMException ex)
        {
            LogThrottled($"Could not read sessions of '{device.FriendlyName}': {ex.Message}");
        }
    }

    /// <summary>Whether the session makes sound right now (its peak meter, the one the volume mixer shows).</summary>
    private static bool IsSounding(AudioSessionControl session)
    {
        try
        {
            return session.AudioMeterInformation.MasterPeakValue > SoundPeak;
        }
        catch (COMException)
        {
            return false;
        }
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
