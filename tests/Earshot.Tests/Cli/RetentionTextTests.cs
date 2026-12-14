using Earshot.Cli.Commands;
using Earshot.Core.Configuration;

namespace Earshot.Tests.Cli;

/// <summary>"earshot status" says what the clean-up really deletes.</summary>
public class RetentionTextTests
{
    [Theory]
    [InlineData(30, false, true, true, "delete audio after 30 day(s), keep transcripts")] // a new install
    [InlineData(30, true, true, false, "delete after 30 day(s)")]
    [InlineData(0, true, true, true, "keep forever")]
    [InlineData(30, false, false, false, "keep forever")]
    public void Says_what_is_deleted(int days, bool transcripts, bool recordings, bool mp3, string expected) =>
        Assert.Equal(expected, StatusCommand.DescribeRetention(new RetentionOptions
        {
            Days = days,
            DeleteTranscripts = transcripts,
            DeleteAudio = recordings,
            DeleteTranscriptAudio = mp3,
        }));
}
