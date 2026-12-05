using NAudio.CoreAudioApi;

namespace Earshot.Core.Audio;

public sealed record AudioDeviceInfo(string Id, string Name, bool IsInput, bool IsDefault);

public static class AudioDevices
{
    public static IReadOnlyList<AudioDeviceInfo> List()
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<AudioDeviceInfo>();
        foreach (var (flow, role) in new[] { (DataFlow.Capture, Role.Communications), (DataFlow.Render, Role.Multimedia) })
        {
            string? defaultId = null;
            if (enumerator.HasDefaultAudioEndpoint(flow, role))
            {
                using var defaultDevice = enumerator.GetDefaultAudioEndpoint(flow, role);
                defaultId = defaultDevice.ID;
            }

            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                using (device)
                {
                    result.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, flow == DataFlow.Capture, device.ID == defaultId));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Resolves a device by id or (part of) its name. Empty selector = the Windows default
    /// (communications role for microphones, multimedia role for speakers).
    /// </summary>
    public static MMDevice? Find(string? selector, bool input)
    {
        // Disposed here: a device it returns holds a COM reference of its own.
        using var enumerator = new MMDeviceEnumerator();
        var flow = input ? DataFlow.Capture : DataFlow.Render;

        if (string.IsNullOrWhiteSpace(selector))
        {
            var role = input ? Role.Communications : Role.Multimedia;
            return enumerator.HasDefaultAudioEndpoint(flow, role) ? enumerator.GetDefaultAudioEndpoint(flow, role) : null;
        }

        MMDevice? byName = null;
        foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            if (device.ID.Equals(selector, StringComparison.OrdinalIgnoreCase))
            {
                byName?.Dispose();
                return device;
            }

            if (byName is null && device.FriendlyName.Contains(selector, StringComparison.OrdinalIgnoreCase))
            {
                byName = device;
                continue;
            }

            device.Dispose();
        }

        return byName;
    }
}
