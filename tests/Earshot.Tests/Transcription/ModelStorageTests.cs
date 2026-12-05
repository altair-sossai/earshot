using Earshot.Core.Configuration;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Transcription;

public class ModelStorageTests
{
    [Fact]
    public void Default_directory_is_under_local_app_data()
    {
        var options = new ModelOptions();
        Assert.Equal(EarshotPaths.ModelsDir, ModelCatalog.Directory(options));
        Assert.Equal(Path.Combine(EarshotPaths.ModelsDir, "ggml-large-v3-q5_0.bin"), ModelCatalog.ResolvePath(options));
    }

    [Fact]
    public void Custom_directory_applies_to_every_model_and_expands_variables()
    {
        Environment.SetEnvironmentVariable("EARSHOT_TEST_DRIVE", @"E:\Data");
        var options = new ModelOptions { Directory = @"%EARSHOT_TEST_DRIVE%\models" };

        Assert.Equal(@"E:\Data\models", ModelCatalog.Directory(options));
        Assert.Equal(@"E:\Data\models\ggml-large-v3-q5_0.bin", ModelCatalog.ResolvePath(options));
        Assert.Equal(@"E:\Data\models\" + ModelCatalog.VadFileName, ModelCatalog.VadPath(options));
        Assert.Equal(@"E:\Data\models\" + ModelCatalog.SegmentationFileName, ModelCatalog.SegmentationPath(options));
        Assert.Equal(@"E:\Data\models\" + ModelCatalog.SpeakerEmbeddingFileName, ModelCatalog.SpeakerEmbeddingPath(options));
    }

    [Theory]
    [InlineData("ggml-large-v3-q5_0.bin", true)]
    [InlineData("ggml-custom-finetune.bin", true)]
    [InlineData(ModelCatalog.VadFileName, true)]
    [InlineData(ModelCatalog.SpeakerEmbeddingFileName, true)]
    [InlineData("ggml-large-v3-q5_0.bin.partial", false)]
    [InlineData("notes.txt", false)]
    public void Recognizes_model_files(string name, bool expected) => Assert.Equal(expected, ModelCatalog.IsModelFile(name));

    [Fact]
    public void Move_transfers_models_and_leaves_everything_else()
    {
        using var temp = new TempDirectory();
        var from = temp.Combine("old");
        var to = temp.Combine("new", "models");
        Directory.CreateDirectory(from);
        File.WriteAllBytes(Path.Combine(from, "ggml-large-v3-q5_0.bin"), new byte[2048]);
        File.WriteAllBytes(Path.Combine(from, ModelCatalog.VadFileName), new byte[16]);
        File.WriteAllBytes(Path.Combine(from, "ggml-tiny.bin.partial"), new byte[8]);
        File.WriteAllText(Path.Combine(from, "readme.txt"), "keep me");

        var moved = ModelMover.Move(from, to);

        Assert.Equal(2, moved.Count);
        Assert.Equal(2048, new FileInfo(Path.Combine(to, "ggml-large-v3-q5_0.bin")).Length);
        Assert.True(File.Exists(Path.Combine(to, ModelCatalog.VadFileName)));
        Assert.False(File.Exists(Path.Combine(from, "ggml-large-v3-q5_0.bin")));
        Assert.True(File.Exists(Path.Combine(from, "ggml-tiny.bin.partial")));
        Assert.True(File.Exists(Path.Combine(from, "readme.txt")));
        Assert.Empty(Directory.GetFiles(to, "*.moving"));
    }

    [Fact]
    public void Move_reuses_an_existing_identical_copy_and_removes_the_empty_source()
    {
        using var temp = new TempDirectory();
        var from = temp.Combine("old");
        var to = temp.Combine("new");
        Directory.CreateDirectory(from);
        Directory.CreateDirectory(to);
        File.WriteAllBytes(Path.Combine(from, "ggml-base.bin"), new byte[100]);
        File.WriteAllBytes(Path.Combine(to, "ggml-base.bin"), new byte[100]);

        var moved = ModelMover.Move(from, to);

        Assert.Single(moved);
        Assert.False(Directory.Exists(from));
    }

    [Fact]
    public void Move_takes_the_cuda_runtime_and_llama_along_and_says_what_it_moves()
    {
        using var temp = new TempDirectory();
        var from = temp.Combine("old");
        var to = temp.Combine("new");
        var library = CudaRuntime.LibraryDirectory(Path.Combine(from, CudaRuntime.FolderName));
        Directory.CreateDirectory(library);
        foreach (var file in CudaRuntime.Files)
        {
            File.WriteAllBytes(Path.Combine(library, file), new byte[10]);
        }

        var llama = Path.Combine(from, Earshot.Core.Details.DetailsCatalog.RuntimeFolder);
        Directory.CreateDirectory(llama);
        File.WriteAllBytes(Path.Combine(llama, "llama-server.exe"), new byte[300]);
        File.WriteAllBytes(Path.Combine(llama, "llama.dll"), new byte[45]);
        File.WriteAllBytes(Path.Combine(from, "ggml-base.bin"), new byte[100]);
        var told = new List<string>();

        var moved = ModelMover.Move(from, to, told.Add);

        Assert.Equal(["ggml-base.bin", .. CudaRuntime.Files, Earshot.Core.Details.DetailsCatalog.RuntimeFolder], told);
        Assert.Equal(
            [new MovedModel("ggml-base.bin", 100), new MovedModel(CudaRuntime.FolderName, 10L * CudaRuntime.Files.Count()), new MovedModel(Earshot.Core.Details.DetailsCatalog.RuntimeFolder, 345)],
            moved);
        var llamaMoved = Path.Combine(to, Earshot.Core.Details.DetailsCatalog.RuntimeFolder);
        Assert.Equal(300, new FileInfo(Path.Combine(llamaMoved, "llama-server.exe")).Length);
        Assert.Equal(45, new FileInfo(Path.Combine(llamaMoved, "llama.dll")).Length);
        Assert.True(CudaRuntime.IsInstalled(Path.Combine(to, CudaRuntime.FolderName)));
        Assert.Empty(Directory.GetFiles(to, "*.moving", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(from));
    }

    [Fact]
    public void Moving_to_the_same_folder_does_nothing()
    {
        using var temp = new TempDirectory();
        File.WriteAllBytes(temp.Combine("ggml-base.bin"), new byte[10]);
        Assert.Empty(ModelMover.Move(temp.Path, temp.Path + "\\"));
        Assert.Empty(ModelMover.Move(temp.Path, temp.Path.ToUpperInvariant()));
        Assert.True(File.Exists(temp.Combine("ggml-base.bin")));
    }
}
