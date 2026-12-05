using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Transcription;

/// <summary>Which models a configuration still has to download: the rule the app's banner and the command line share.</summary>
public class ModelRequirementsTests
{
    private static EarshotOptions Options(TempDirectory temp)
    {
        var options = TestOptions.In(temp);
        options.Model.Directory = temp.Combine("models");
        return options;
    }

    private static void Put(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "model");
    }

    [Fact]
    public void A_new_setup_needs_whisper_and_silence_detection()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);

        Assert.Equal([RequiredModel.Whisper, RequiredModel.Vad], ModelRequirements.Missing(options));
    }

    [Fact]
    public void Everything_needed_is_listed_in_download_order()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.Diarization = true;
        options.Details.Generate = true;
        options.Details.Provider = "local";

        Assert.Equal([RequiredModel.Whisper, RequiredModel.Vad, RequiredModel.Diarization, RequiredModel.Details], ModelRequirements.Missing(options));
    }

    [Fact]
    public void Only_what_is_switched_on_is_needed()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.Enabled = false; // record only: no Whisper, no silence detection
        options.Transcription.DiarizeMicrophone = true; // speakers on the microphone still need the speaker models
        options.Details.Generate = true;
        options.Details.Provider = ApiCatalog.AnthropicId; // an AI provider writes the details: nothing to download

        Assert.Equal([RequiredModel.Diarization], ModelRequirements.Missing(options));
        Assert.True(ModelRequirements.UsesDiarization(options));
    }

    [Fact]
    public void Silence_detection_switched_off_is_not_needed_but_still_missing()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Model.UseVad = false;

        Assert.Equal([RequiredModel.Whisper], ModelRequirements.Missing(options));
        Assert.True(ModelRequirements.IsMissing(options, RequiredModel.Vad)); // "earshot models download" fetches it anyway
    }

    [Fact]
    public void Nothing_is_missing_once_the_files_are_there()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Transcription.Diarization = true;
        Put(ModelCatalog.ResolvePath(options.Model));
        Put(ModelCatalog.VadPath(options.Model));
        Put(ModelCatalog.SegmentationPath(options.Model));
        Put(ModelCatalog.SpeakerEmbeddingPath(options.Model));

        Assert.Empty(ModelRequirements.Missing(options));
        Assert.False(ModelRequirements.IsMissing(options, RequiredModel.Whisper));
        Assert.False(ModelRequirements.IsMissing(options, RequiredModel.Diarization));
    }

    [Fact]
    public void A_model_file_of_its_own_is_looked_for_where_it_is()
    {
        using var temp = new TempDirectory();
        var options = Options(temp);
        options.Model.Path = temp.Combine("elsewhere", "my-model.bin");
        Assert.True(ModelRequirements.IsMissing(options, RequiredModel.Whisper));

        Put(options.Model.Path);
        Assert.False(ModelRequirements.IsMissing(options, RequiredModel.Whisper));
    }
}
