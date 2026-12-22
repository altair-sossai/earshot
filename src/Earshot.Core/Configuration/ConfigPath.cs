using System.Collections;
using System.Globalization;
using System.Reflection;

namespace Earshot.Core.Configuration;

/// <summary>Reads and writes configuration values through dotted keys such as <c>Transcription.Language</c>.</summary>
public static class ConfigPath
{
    /// <summary>Lists every settable key with its current value.</summary>
    public static IReadOnlyList<(string Key, string Value)> List(EarshotOptions options)
    {
        var result = new List<(string, string)>();
        foreach (var section in typeof(EarshotOptions).GetProperties())
        {
            var sectionValue = section.GetValue(options)!;
            foreach (var property in section.PropertyType.GetProperties().Where(p => p.CanWrite))
            {
                result.Add(($"{section.Name}.{property.Name}", Format(property.GetValue(sectionValue))));
            }
        }

        return result;
    }

    public static string Get(EarshotOptions options, string key)
    {
        var (target, property) = Resolve(options, key);
        return Format(property.GetValue(target));
    }

    public static void Set(EarshotOptions options, string key, string value)
    {
        var (target, property) = Resolve(options, key);
        property.SetValue(target, Parse(property.PropertyType, value, key));
    }

    private static (object Target, PropertyInfo Property) Resolve(EarshotOptions options, string key)
    {
        var parts = key.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            throw new ArgumentException($"Unknown key '{key}'. Use the form Section.Property, e.g. Transcription.Language.");
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        var section = typeof(EarshotOptions).GetProperty(parts[0], flags)
            ?? throw new ArgumentException($"Unknown section '{parts[0]}'.");
        var target = section.GetValue(options)!;
        var property = section.PropertyType.GetProperty(parts[1], flags);
        if (property is null || !property.CanWrite)
        {
            throw new ArgumentException($"Unknown key '{key}'.");
        }

        return (target, property);
    }

    private static object? Parse(Type type, string value, string key)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
        {
            return string.IsNullOrWhiteSpace(value) ? null : Parse(underlying, value, key);
        }

        try
        {
            if (type == typeof(string))
            {
                return string.IsNullOrEmpty(value) ? null : value;
            }

            if (type == typeof(bool))
            {
                return value.Trim().ToLowerInvariant() switch
                {
                    "true" or "yes" or "1" or "on" => true,
                    "false" or "no" or "0" or "off" => false,
                    _ => throw new FormatException("expected true/false"),
                };
            }

            if (type == typeof(int))
            {
                return int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
            }

            if (type == typeof(float))
            {
                return float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            if (type.IsEnum)
            {
                return Enum.Parse(type, value, ignoreCase: true);
            }

            if (type == typeof(List<string>))
            {
                return value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
            }

            if (type == typeof(Dictionary<string, string>))
            {
                return value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(pair => pair.Split('=', 2, StringSplitOptions.TrimEntries))
                    .ToDictionary(
                        pair => pair[0],
                        pair => pair.Length == 2 ? pair[1] : throw new FormatException("expected name=value, name=value"),
                        StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            throw new ArgumentException($"Invalid value '{value}' for {key}: {ex.Message}", ex);
        }

        throw new ArgumentException($"{key} cannot be set from the command line.");
    }

    private static string Format(object? value) => value switch
    {
        null => "",
        string s => s,
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        Dictionary<string, string> d => string.Join(", ", d.Select(pair => $"{pair.Key}={pair.Value}")),
        IEnumerable e => string.Join(", ", e.Cast<object>()),
        _ => value.ToString() ?? "",
    };
}
