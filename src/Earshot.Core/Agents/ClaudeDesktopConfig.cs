using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Earshot.Core.Agents;

/// <summary>
/// Earshot's entry ("mcpServers" → "earshot") in a JSON settings file of Claude: the Claude app's
/// "claude_desktop_config.json" (read and changed), and Claude Code's "~/.claude.json" (only read).
/// </summary>
internal static class ClaudeDesktopConfig
{
    private const string Servers = "mcpServers";
    private const string Name = "earshot";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly JsonDocumentOptions Reading = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>The program of Earshot's entry; null when there is none. Throws <see cref="JsonException"/> when the file is not valid JSON.</summary>
    public static string? Command(string json) =>
        Root(json)[Servers] is JsonObject servers && servers[Name] is JsonObject entry && entry["command"] is JsonValue command && command.TryGetValue<string>(out var path) ? path : null;

    /// <summary><paramref name="json"/> with Earshot's entry running <paramref name="exe"/>; what else the entry and the file have stays.</summary>
    public static string With(string json, string exe)
    {
        var root = Root(json);
        if (root[Servers] is not JsonObject servers)
        {
            root[Servers] = servers = [];
        }

        if (servers[Name] is not JsonObject entry)
        {
            servers[Name] = entry = [];
        }

        entry["command"] = exe;
        entry["args"] = new JsonArray("mcp");
        return root.ToJsonString(Json);
    }

    public static string Without(string json)
    {
        var root = Root(json);
        if (root[Servers] is JsonObject servers && servers.Remove(Name) && servers.Count == 0)
        {
            root.Remove(Servers);
        }

        return root.ToJsonString(Json);
    }

    private static JsonObject Root(string json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonNode.Parse(json, documentOptions: Reading) as JsonObject ?? throw new JsonException("The file is not a JSON object.");
}
