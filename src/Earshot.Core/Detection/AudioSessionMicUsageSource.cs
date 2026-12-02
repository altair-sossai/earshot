using System.Diagnostics;
using System.Runtime.InteropServices;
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
            string? path = null;
            try
            {
                path = process.MainModule?.FileName;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // Elevated or protected process: fall back to its name.
            }

            var key = (path ?? process.ProcessName + ".exe").Replace('\\', '#');
            return MicUsage.FromRegistryKey(key, isPackaged: false);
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
