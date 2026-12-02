using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Earshot.Core.Platform;

/// <summary>Modifier flags with the values RegisterHotKey expects (MOD_ALT, MOD_CONTROL, MOD_SHIFT, MOD_WIN).</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>A global keyboard shortcut such as "Shift+Win+X", parsed into a Win32 virtual-key code.</summary>
public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
{
    private static readonly Dictionary<string, HotkeyModifiers> ModifierNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = HotkeyModifiers.Control,
        ["Control"] = HotkeyModifiers.Control,
        ["Alt"] = HotkeyModifiers.Alt,
        ["Shift"] = HotkeyModifiers.Shift,
        ["Win"] = HotkeyModifiers.Win,
        ["Windows"] = HotkeyModifiers.Win,
    };

    private static readonly Dictionary<string, (int Code, string Name)> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = (0x20, "Space"),
        ["PageUp"] = (0x21, "PageUp"),
        ["PageDown"] = (0x22, "PageDown"),
        ["End"] = (0x23, "End"),
        ["Home"] = (0x24, "Home"),
        ["Left"] = (0x25, "Left"),
        ["Up"] = (0x26, "Up"),
        ["Right"] = (0x27, "Right"),
        ["Down"] = (0x28, "Down"),
        ["PrintScreen"] = (0x2C, "PrintScreen"),
        ["PrtSc"] = (0x2C, "PrintScreen"),
        ["Insert"] = (0x2D, "Insert"),
        ["Delete"] = (0x2E, "Delete"),
        ["Pause"] = (0x13, "Pause"),
    };

    /// <summary>Keys that may be used without a modifier (they are not typed in normal use).</summary>
    private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24

    public static bool TryParse(string? text, [NotNullWhen(true)] out Hotkey? hotkey, [NotNullWhen(false)] out string? error)
    {
        hotkey = null;
        var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(p => p.Length == 0))
        {
            error = "expected a shortcut such as \"Shift+Win+X\"";
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (!ModifierNames.TryGetValue(part, out var modifier))
            {
                error = $"unknown modifier '{part}' (use Ctrl, Alt, Shift or Win)";
                return false;
            }

            if (modifiers.HasFlag(modifier))
            {
                error = $"modifier '{part}' is repeated";
                return false;
            }

            modifiers |= modifier;
        }

        if (!TryParseKey(parts[^1], out var code, out var name))
        {
            error = ModifierNames.ContainsKey(parts[^1])
                ? "the shortcut must end with a key, e.g. \"Shift+Win+X\""
                : $"unknown key '{parts[^1]}' (use A-Z, 0-9, F1-F24, PrintScreen, Space, arrows...)";
            return false;
        }

        var candidate = new Hotkey(modifiers, code, name);
        if (modifiers == HotkeyModifiers.None && !candidate.CanStandAlone)
        {
            error = "add at least one modifier (Ctrl, Alt, Shift or Win) so normal typing is not captured";
            return false;
        }

        hotkey = candidate;
        error = null;
        return true;
    }

    private static bool TryParseKey(string key, out int code, out string name)
    {
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
        {
            var c = char.ToUpperInvariant(key[0]);
            code = c;
            name = c.ToString();
            return true;
        }

        if (key.Length is 2 or 3 && key[0] is 'F' or 'f' &&
            int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 24)
        {
            code = 0x70 + number - 1;
            name = "F" + number.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        if (NamedKeys.TryGetValue(key, out var named))
        {
            (code, name) = named;
            return true;
        }

        code = 0;
        name = "";
        return false;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }

        parts.Add(KeyName);
        return string.Join('+', parts);
    }
}
