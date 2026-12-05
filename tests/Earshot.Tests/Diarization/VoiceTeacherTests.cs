using Earshot.Core.Configuration;
using Earshot.Core.Diarization;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Diarization;

/// <summary>Teaching a voice from a speaker of a past meeting ("earshot voices add --transcript", the app's People page).</summary>
public sealed class VoiceTeacherTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly EarshotOptions _options = new();
    private readonly string _transcript;
    private readonly string _wav;

    public VoiceTeacherTests()
    {
        _options.Model.Directory = _temp.Combine("models"); // no speaker models here
        var audio = Directory.CreateDirectory(_temp.Combine("recordings", "20261204-1000-meeting")).FullName;
        _wav = Path.Combine(audio, "others.wav");
        // Speaker 2 talks from 5 s to 14 s, in words with short pauses; Speaker 1's lines are silent.
        AudioFactory.WriteWordsWav(_wav, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(14));
        _transcript = _temp.Combine("meeting.md");
        File.WriteAllText(_transcript, $"""
            ---
            app: ms-teams
            audio: "{audio.Replace(@"\", @"\\", StringComparison.Ordinal)}"
            ---

            **[00:00:01] Speaker 1:** Good morning.

            **[00:00:05] Speaker 2:** Thanks, the budget review is ready.

            **[00:00:15] Speaker 1:** Bye.
            """);
    }

    public void Dispose() => _temp.Dispose();

    private VoiceLesson Teach(string speaker) =>
        VoiceTeacher.FromTranscript(_options, VoiceLibrary.Load(_temp.Combine("voices.json")), "Zira", _transcript, speaker);

    [Fact]
    public void Speech_with_pauses_between_words_is_found()
    {
        // Found: it gets as far as needing the speaker models to work the print out (none in this folder).
        Assert.Equal(VoiceProblem.NoSpeakerModels, Teach("Speaker 2").Problem);
    }

    [Fact]
    public void Silent_lines_and_missing_speakers_say_which_it_is()
    {
        var silent = Teach("Speaker 1");
        Assert.Equal(VoiceProblem.NoSpeech, silent.Problem);
        Assert.Contains("\"Speaker 1\"", silent.Error, StringComparison.Ordinal);

        var missing = Teach("Speaker 9");
        Assert.Equal(VoiceProblem.NoLines, missing.Problem);
        Assert.Contains("Speaker 1, Speaker 2", missing.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void The_print_saved_with_the_meeting_is_learned_as_it_is()
    {
        MeetingVoices.Save(_wav, new Dictionary<string, float[]> { ["Speaker 1"] = [1, 0, 0], ["Speaker 2"] = [0, 1, 0] });

        var lesson = Teach("speaker 1"); // silent in the audio, and no speaker models: the saved print is enough

        Assert.True(lesson.Succeeded, lesson.Error);
        Assert.True(lesson.FromMeetingPrints);
        Assert.Equal([1f, 0f, 0f], VoiceLibrary.Load(_temp.Combine("voices.json")).Find("Zira")!.Samples[0]);
    }

    [Fact]
    public void Pauses_between_words_keep_a_stretch_whole()
    {
        TimeRange R(double start, double end) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));

        var joined = VoiceTeacher.Bridge([R(0, 0.35), R(0.5, 0.85), R(1.0, 1.35), R(3, 3.4)], TimeSpan.FromSeconds(0.3));

        Assert.Equal([R(0, 1.35), R(3, 3.4)], joined);
    }
}
