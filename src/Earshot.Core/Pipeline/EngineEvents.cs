namespace Earshot.Core.Pipeline;

/// <summary>
/// The log messages of the engine that are told apart later (the dashboard colors them): each is written and recognized
/// here, so a change to its text cannot break the one that reads it.
/// </summary>
public static class EngineEvents
{
    /// <summary>A meeting starts being recorded: the app that took the microphone.</summary>
    public static string SessionStarting(string? app) => $"Microphone in use by '{app}'. Starting session.";

    public static bool IsSessionStarting(string message) => message.Contains("Starting session", StringComparison.Ordinal);

    /// <summary>A meeting's transcript was written.</summary>
    public static string TranscriptWritten(string sessionId, int paragraphs, int screenshots) =>
        $"Session {sessionId}: transcript written ({paragraphs} paragraphs, {screenshots} screenshot(s)).";

    public static bool IsTranscriptWritten(string message) => message.Contains("transcript written", StringComparison.OrdinalIgnoreCase);
}
