namespace Earshot.Core.Detection;

/// <summary>An application that currently holds the microphone open.</summary>
/// <param name="Key">Registry key name (package family name, or the executable path with '#' separators).</param>
/// <param name="AppName">Short friendly name, e.g. "chrome", "MSTeams", "Zoom".</param>
/// <param name="IsPackaged">True for Store/MSIX apps.</param>
public sealed record MicUsage(string Key, string AppName, bool IsPackaged)
{
    /// <summary>Id of the microphone the app captures from, when known (WASAPI detection).</summary>
    public string? DeviceId { get; init; }

    /// <summary>
    /// Ids of the outputs (speakers, headset) the app is playing on right now, when known (WASAPI detection):
    /// where the other participants are heard.
    /// </summary>
    public IReadOnlyList<string> OutputDeviceIds { get; init; } = [];

    /// <summary>
    /// Those of <see cref="OutputDeviceIds"/> the app makes sound on right now: when it plays on two at once (a
    /// ringtone on the speakers, the call on the headset), the one the other participants are heard on.
    /// </summary>
    public IReadOnlyList<string> SoundingOutputDeviceIds { get; init; } = [];

    /// <summary>A desktop app by the path of its executable (the key the privacy registry would give it).</summary>
    public static MicUsage FromExecutablePath(string path) => FromRegistryKey(path.Replace('\\', '#'), isPackaged: false);

    public static MicUsage FromRegistryKey(string key, bool isPackaged)
    {
        string name;
        if (isPackaged)
        {
            // e.g. "MSTeams_8wekyb3d8bbwe" -> "MSTeams", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" -> "WhatsAppDesktop"
            var withoutPublisher = key.Split('_')[0];
            name = withoutPublisher.Contains('.') ? withoutPublisher[(withoutPublisher.LastIndexOf('.') + 1)..] : withoutPublisher;
        }
        else
        {
            // e.g. "C:#Program Files#Google#Chrome#Application#chrome.exe" -> "chrome"
            var file = key[(key.LastIndexOf('#') + 1)..];
            name = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
        }

        return new MicUsage(key, string.IsNullOrWhiteSpace(name) ? key : name, isPackaged);
    }

    /// <summary>For non-packaged apps, the executable path the key represents.</summary>
    public string? ExecutablePath => IsPackaged ? null : Key.Replace('#', '\\');
}

/// <summary>Source of "who is using the microphone right now".</summary>
public interface IMicUsageSource
{
    IReadOnlyList<MicUsage> GetActive();
}
