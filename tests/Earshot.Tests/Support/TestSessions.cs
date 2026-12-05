using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;

namespace Earshot.Tests.Support;

/// <summary>Settings whose folders are in a test's own temporary folder.</summary>
internal static class TestOptions
{
    /// <summary>The default settings, with the recordings in "audio" and the transcripts in "transcripts" under <paramref name="temp"/>.</summary>
    public static EarshotOptions In(TempDirectory temp)
    {
        var options = new EarshotOptions();
        options.Output.AudioDir = temp.Combine("audio");
        options.Output.TranscriptsDir = temp.Combine("transcripts");
        return options;
    }
}

/// <summary>Recorded meetings for tests: sessions with one second of silence per track.</summary>
internal static class TestSessions
{
    /// <summary>
    /// A saved session of <paramref name="app"/> that started at <paramref name="startedAt"/> and lasted <paramref name="length"/>
    /// (still recording when null), with a silent "me.wav" and/or "others.wav" for each of <paramref name="tracks"/>.
    /// </summary>
    public static SessionInfo Create(SessionStore store, string app, DateTimeOffset startedAt, TimeSpan? length, params TrackKind[] tracks)
    {
        var session = store.Create(app, startedAt);
        if (length is { } recorded)
        {
            session.EndedAt = session.StartedAt + recorded;
        }

        foreach (var kind in tracks)
        {
            var track = new SessionTrack(kind, kind == TrackKind.Me ? "me.wav" : "others.wav");
            session.Tracks.Add(track);
            AudioFactory.WriteSilentWav(session.TrackPath(track), TimeSpan.FromSeconds(1));
        }

        store.Save(session);
        return session;
    }
}
