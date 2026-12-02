using System.Reflection;

namespace Earshot.Core;

public static class AppInfo
{
    public const string Name = "Earshot";

    /// <summary>Semantic version without build metadata, e.g. "1.2.3".</summary>
    public static string Version { get; } = ReadVersion();

    public static Version? ParsedVersion => TryParseVersion(Version, out var version) ? version : null;

    /// <summary>Parses "v1.2.3", "1.2.3-beta+abc" etc. into <see cref="System.Version"/>, ignoring suffixes.</summary>
    public static bool TryParseVersion(string? value, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim().TrimStart('v', 'V');
        var end = text.IndexOfAny(['+', '-']);
        if (end >= 0)
        {
            text = text[..end];
        }

        if (!System.Version.TryParse(text, out var parsed))
        {
            return false;
        }

        version = parsed;
        return true;
    }

    private static string ReadVersion()
    {
        var informational = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(informational))
        {
            return "0.0.0";
        }

        var plus = informational.IndexOf('+');
        return plus >= 0 ? informational[..plus] : informational;
    }
}
