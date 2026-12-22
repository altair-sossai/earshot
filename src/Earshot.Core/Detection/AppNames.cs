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

    /// <summary>The friendly name of <paramref name="app"/>, or <paramref name="app"/> itself when it is not a known one.</summary>
    public static string Display(string? app) =>
        string.IsNullOrWhiteSpace(app) ? app ?? "" : Known.TryGetValue(app.Trim(), out var name) ? name : app;
}
