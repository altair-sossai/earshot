using Earshot.App.ViewModels;
using Earshot.Core.Configuration;

namespace Earshot.App.Tests;

/// <summary>The first-run window writes the names used in transcripts in the meetings' language.</summary>
public sealed class SetupTests
{
    [Fact]
    public void PortugueseMeetingsGetPortugueseNames()
    {
        var options = new EarshotOptions();

        SetupViewModel.UseLabelsFor(options, portuguese: true);

        Assert.Equal("Eu", options.Output.MeLabel);
        Assert.Equal("Outros", options.Output.OthersLabel);
        Assert.Equal("Pessoa {n}", options.Output.SpeakerLabelTemplate);
    }

    [Fact]
    public void OtherLanguagesKeepTheDefaults()
    {
        var options = new EarshotOptions();

        SetupViewModel.UseLabelsFor(options, portuguese: false);

        Assert.Equal(new OutputOptions().MeLabel, options.Output.MeLabel);
        Assert.Equal(new OutputOptions().SpeakerLabelTemplate, options.Output.SpeakerLabelTemplate);
    }

    [Fact]
    public void NamesTheUserChoseAreKept()
    {
        var options = new EarshotOptions();
        options.Output.MeLabel = "Altair";

        SetupViewModel.UseLabelsFor(options, portuguese: true);

        Assert.Equal("Altair", options.Output.MeLabel);
        Assert.Equal(new OutputOptions().SpeakerLabelTemplate, options.Output.SpeakerLabelTemplate);
    }
}
