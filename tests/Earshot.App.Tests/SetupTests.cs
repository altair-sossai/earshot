using Earshot.App.ViewModels;
using Earshot.Core.Configuration;

namespace Earshot.App.Tests;

/// <summary>The first-run window writes the names used in transcripts in the meetings' language (Portuguese, Spanish).</summary>
public sealed class SetupTests
{
    [Fact]
    public void PortugueseMeetingsGetPortugueseNames()
    {
        var options = new EarshotOptions();

        SetupViewModel.UseLabelsFor(options, "pt");

        Assert.Equal("Eu", options.Output.MeLabel);
        Assert.Equal("Outros", options.Output.OthersLabel);
        Assert.Equal("Pessoa {n}", options.Output.SpeakerLabelTemplate);
    }

    [Fact]
    public void SpanishMeetingsGetSpanishNames()
    {
        var options = new EarshotOptions();

        SetupViewModel.UseLabelsFor(options, "es");

        Assert.Equal("Yo", options.Output.MeLabel);
        Assert.Equal("Otros", options.Output.OthersLabel);
        Assert.Equal("Persona {n}", options.Output.SpeakerLabelTemplate);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("auto")]
    public void OtherLanguagesKeepTheDefaults(string language)
    {
        var options = new EarshotOptions();

        SetupViewModel.UseLabelsFor(options, language);

        Assert.Equal(new OutputOptions().MeLabel, options.Output.MeLabel);
        Assert.Equal(new OutputOptions().SpeakerLabelTemplate, options.Output.SpeakerLabelTemplate);
    }

    [Fact]
    public void NamesTheUserChoseAreKept()
    {
        var options = new EarshotOptions();
        options.Output.MeLabel = "Altair";

        SetupViewModel.UseLabelsFor(options, "pt");

        Assert.Equal("Altair", options.Output.MeLabel);
        Assert.Equal(new OutputOptions().SpeakerLabelTemplate, options.Output.SpeakerLabelTemplate);
    }
}
