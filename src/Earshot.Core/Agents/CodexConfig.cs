using System.Text.RegularExpressions;

namespace Earshot.Core.Agents;

/// <summary>
/// Earshot's entry in Codex's settings ("~/.codex/config.toml"): the table [mcp_servers.earshot]. Only that table is
/// touched; every other line, comments included, stays byte for byte.
/// </summary>
internal static partial class CodexConfig
{
    /// <summary>The program of Earshot's entry; null when there is none.</summary>
    public static string? Command(string toml)
    {
        var inTable = false;
        foreach (var line in toml.Split('\n'))
        {
            if (AnyHeader().IsMatch(line))
            {
                inTable = OwnHeader().IsMatch(line);
            }
            else if (inTable && CommandLine().Match(line) is { Success: true } match)
            {
                return match.Groups["literal"].Success
                    ? match.Groups["literal"].Value
                    : match.Groups["basic"].Value.Replace(@"\""", "\"", StringComparison.Ordinal).Replace(@"\\", @"\", StringComparison.Ordinal);
            }
        }

        return null;
    }

    /// <summary>
    /// <paramref name="toml"/> with Earshot's entry running <paramref name="exe"/>. Null when the file defines its servers
    /// in a way a table cannot be added to (an inline "mcp_servers = { … }"): it is left for the user to change.
    /// </summary>
    public static string? With(string toml, string exe)
    {
        if (InlineServers().IsMatch(toml))
        {
            return null;
        }

        var lines = toml.Split('\n').ToList();
        var header = lines.FindIndex(l => OwnHeader().IsMatch(l));
        if (header < 0)
        {
            var newLine = toml.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var start = toml.Length == 0 ? "" : toml.TrimEnd('\r', '\n') + newLine + newLine;
            return start + string.Join(newLine, "# Earshot: lets Codex search and read your meetings when you ask.", "[mcp_servers.earshot]", $"command = {Quote(exe)}", "args = [\"mcp\"]", "");
        }

        var ending = lines[header].EndsWith('\r') ? "\r" : "";
        var command = $"command = {Quote(exe)}{ending}";
        var end = lines.FindIndex(header + 1, l => AnyHeader().IsMatch(l));
        var current = lines.FindIndex(header + 1, (end < 0 ? lines.Count : end) - header - 1, l => CommandKey().IsMatch(l));
        if (current >= 0)
        {
            lines[current] = command;
        }
        else
        {
            lines.Insert(header + 1, command);
        }

        return string.Join('\n', lines);
    }

    /// <summary><paramref name="toml"/> without Earshot's entry (its table, the tables inside it and its comment).</summary>
    public static string Without(string toml)
    {
        var kept = new List<string>();
        var skipping = false;
        foreach (var line in toml.Split('\n'))
        {
            if (AnyHeader().IsMatch(line))
            {
                skipping = OwnHeader().IsMatch(line) || OwnSubtable().IsMatch(line);
                if (skipping && kept.Count > 0 && kept[^1].StartsWith("# Earshot: ", StringComparison.Ordinal))
                {
                    kept.RemoveAt(kept.Count - 1);
                }
            }

            if (!skipping)
            {
                kept.Add(line);
            }
        }

        var text = string.Join('\n', kept);
        return text.Length == 0 || text.EndsWith('\n') ? text : text.TrimEnd('\r') + (toml.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
    }

    /// <summary>A path as TOML: 'C:\…' as is, or "C:\\…" when it has a quote.</summary>
    private static string Quote(string path) =>
        path.Contains('\'') ? $"\"{path.Replace(@"\", @"\\", StringComparison.Ordinal)}\"" : $"'{path}'";

    [GeneratedRegex(@"^\s*\[")]
    private static partial Regex AnyHeader();

    [GeneratedRegex("""^\s*\[\s*mcp_servers\s*\.\s*(?:earshot|"earshot"|'earshot')\s*\]""")]
    private static partial Regex OwnHeader();

    [GeneratedRegex("""^\s*\[\s*mcp_servers\s*\.\s*(?:earshot|"earshot"|'earshot')\s*\.""")]
    private static partial Regex OwnSubtable();

    [GeneratedRegex(@"^\s*command\s*=")]
    private static partial Regex CommandKey();

    [GeneratedRegex("""^\s*command\s*=\s*(?:'(?<literal>[^']*)'|"(?<basic>(?:[^"\\]|\\.)*)")""")]
    private static partial Regex CommandLine();

    /// <summary>"mcp_servers = …" or "mcp_servers.earshot = …": not tables, so one cannot be added.</summary>
    [GeneratedRegex("""^\s*mcp_servers\s*(?:=|\.\s*["']?earshot["']?\s*[.=])""", RegexOptions.Multiline)]
    private static partial Regex InlineServers();
}
