namespace Earshot.Core.Detection;

/// <summary>
/// The names people know meeting apps by ("Microsoft Teams"), for what Earshot shows: notifications, the tray, the
/// dashboard and the app. The short name detection gives (<see cref="MicUsage.AppName"/>: "ms-teams", "chrome",
/// "MSTeams") stays everywhere else: file names, session ids, transcripts, search and the MCP server.
/// </summary>
public static class AppNames
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ms-teams"] = "Microsoft Teams",
        ["MSTeams"] = "Microsoft Teams",
        ["Teams"] = "Microsoft Teams",
        ["Zoom"] = "Zoom",
        ["CptHost"] = "Zoom",
        ["slack"] = "Slack",
        ["Discord"] = "Discord",
        ["WhatsApp"] = "WhatsApp",
        ["WhatsAppDesktop"] = "WhatsApp",
        ["WhatsApp.Root"] = "WhatsApp",
        ["Skype"] = "Skype",
        ["CiscoCollabHost"] = "Webex",
        ["webex"] = "Webex",
        ["webexmta"] = "Webex",
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["firefox"] = "Firefox",
        ["brave"] = "Brave",
        ["opera"] = "Opera",
        ["vivaldi"] = "Vivaldi",
        ["arc"] = "Arc",
    };

    /// <summary>Whether <paramref name="app"/> is one of the meeting apps Earshot has a name for.</summary>
    public static bool IsKnown(string app) => Known.ContainsKey(app);

    /// <summary>
    /// Whether both are names of the same known app: Windows reports the new Teams twice, by its process ("ms-teams")
    /// and by its package ("MSTeams").
    /// </summary>
    public static bool AreSameApp(string app, string other) =>
        Known.TryGetValue(app, out var name) && Known.TryGetValue(other, out var otherName) && name == otherName;

    /// <summary>
    /// The name the user gave <paramref name="app"/> (<paramref name="chosen"/>, see <see cref="Configuration.OutputOptions.AppNames"/>),
    /// else its friendly name.
    /// </summary>
    public static string Display(string? app, IReadOnlyDictionary<string, string>? chosen)
    {
        var name = chosen?.FirstOrDefault(n => n.Key.Equals(app?.Trim(), StringComparison.OrdinalIgnoreCase)).Value;
        return string.IsNullOrWhiteSpace(name) ? Display(app) : name;
    }

    /// <summary>The friendly name of <paramref name="app"/>, or <paramref name="app"/> itself when it is not a known one.</summary>
    public static string Display(string? app) =>
        string.IsNullOrWhiteSpace(app) ? app ?? "" : Known.TryGetValue(app.Trim(), out var name) ? name : app;
}
