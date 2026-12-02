using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Earshot.Core.Configuration;

/// <summary>Renders <see cref="OutputOptions.FileNameTemplate"/> into a safe relative path.</summary>
public static partial class FileNameTemplate
{
    [GeneratedRegex(@"\{(?<name>[a-zA-Z]+)(:(?<format>[^}]*))?\}")]
    private static partial Regex TokenRegex();

    /// <summary>Returns a relative path (using the OS separator) without extension.</summary>
    public static string Render(string template, DateTimeOffset start, string app)
    {
        var rendered = TokenRegex().Replace(template, match =>
        {
            var name = match.Groups["name"].Value.ToLowerInvariant();
            var format = match.Groups["format"].Success ? match.Groups["format"].Value : null;
            return name switch
            {
                "date" => start.ToString(string.IsNullOrEmpty(format) ? "yyyy-MM-dd" : format, CultureInfo.InvariantCulture),
                "time" => start.ToString(string.IsNullOrEmpty(format) ? "HHmm" : format, CultureInfo.InvariantCulture),
                "app" => app,
                _ => throw new FormatException($"Unknown token '{{{name}}}'. Valid tokens: {{date}}, {{time}}, {{app}}."),
            };
        });

        var segments = rendered
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Select(SanitizeSegment)
            .Where(segment => segment.Length > 0)
            .ToArray();

        if (segments.Length == 0)
        {
            throw new FormatException("The template renders to an empty file name.");
        }

        return Path.Combine(segments);
    }

    /// <summary>Returns <paramref name="basePath"/> + extension, adding "-2", "-3"... if the file already exists.</summary>
    public static string MakeUnique(string basePath, string extension)
    {
        var candidate = basePath + extension;
        for (var i = 2; File.Exists(candidate); i++)
        {
            candidate = $"{basePath}-{i}{extension}";
        }

        return candidate;
    }

    public static string SanitizeSegment(string segment)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(segment.Length);
        foreach (var c in segment)
        {
            builder.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
        }

        // ".." or "." would escape or alias the directory.
        var result = builder.ToString().Trim().TrimEnd('.');
        return result is "." or ".." ? "_" : result;
    }
}
