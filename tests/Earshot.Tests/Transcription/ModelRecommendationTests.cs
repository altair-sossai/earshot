using Earshot.Core.Transcription;

namespace Earshot.Tests.Transcription;

public class ModelRecommendationTests
{
    [Theory]
    [InlineData(0, ModelRecommendation.Fast)] // unknown, or no card
    [InlineData(2_147_479_552, ModelRecommendation.Fast)] // shared or small
    [InlineData(4_293_918_720, ModelRecommendation.Accurate)] // what a 4 GB card reports
    [InlineData(8_589_934_592, ModelRecommendation.Accurate)]
    public void The_model_suits_the_graphics_card(long memory, string expected)
    {
        Assert.Equal(expected, ModelRecommendation.For(memory));
        Assert.NotNull(ModelCatalog.Find(expected));
    }
}
