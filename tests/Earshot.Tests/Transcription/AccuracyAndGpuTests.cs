using System.Text.RegularExpressions;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.Transcription;

public class AccuracyAndGpuTests
{
    [Fact]
    public void Prompt_is_the_initial_prompt_then_the_vocabulary()
    {
        Assert.Null(WhisperTranscriber.BuildPrompt(new TranscriptionOptions()));

        var transcription = new TranscriptionOptions
        {
            InitialPrompt = "  Reunião sobre NFS-e.  ",
            Vocabulary = ["Braskem", " SEFIN ", "", "braskem", "Nota do Milhão"],
        };

        Assert.Equal("Reunião sobre NFS-e. Braskem, SEFIN, Nota do Milhão.", WhisperTranscriber.BuildPrompt(transcription));
        Assert.Equal("Braskem.", WhisperTranscriber.BuildPrompt(new TranscriptionOptions { Vocabulary = ["Braskem"] }));
    }

    [Fact]
    public void Greedy_decoding_and_automatic_gpu_are_the_defaults()
    {
        var options = new EarshotOptions();
        Assert.Equal(1, options.Transcription.BeamSize);
        Assert.Empty(options.Transcription.Vocabulary);
        Assert.Equal(-1, options.Model.GpuDevice);
        Assert.True(options.Model.FlashAttention);
    }

    [Theory]
    [InlineData(0, -1, false)]
    [InlineData(1, -1, true)]
    [InlineData(5, 0, true)]
    [InlineData(11, -1, false)]
    [InlineData(1, -2, false)]
    public void Validates_beam_size_and_gpu_device(int beam, int device, bool valid)
    {
        var options = new EarshotOptions();
        options.Transcription.BeamSize = beam;
        options.Model.GpuDevice = device;
        Assert.Equal(valid, ConfigValidator.Validate(options).Count == 0);
    }

    [Fact]
    public void Reads_gpus_from_the_whisper_log()
    {
        var intel = GpuDevices.Parse("ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | bf16: 0 | warp size: 32");
        var nvidia = GpuDevices.Parse("ggml_vulkan: 1 = NVIDIA GeForce RTX 3070 Laptop GPU (NVIDIA) | uma: 0 | fp16: 1 | bf16: 1 | matrix cores: NV_coopmat2");
        var cuda = GpuDevices.Parse("  Device 0: NVIDIA GeForce RTX 3070 Laptop GPU, compute capability 8.6, VMM: yes");

        Assert.Equal(new GpuDevice(0, "Intel(R) UHD Graphics", Integrated: true), intel);
        Assert.Equal(new GpuDevice(1, "NVIDIA GeForce RTX 3070 Laptop GPU", Integrated: false), nvidia);
        Assert.Equal(new GpuDevice(0, "NVIDIA GeForce RTX 3070 Laptop GPU", Integrated: false), cuda);
        Assert.Null(GpuDevices.Parse("ggml_vulkan: Found 2 Vulkan devices:"));
        Assert.Null(GpuDevices.Parse("whisper_init_with_params_no_state: gpu_device = 0"));
    }

    [Fact]
    public void Prefers_a_dedicated_gpu_when_an_integrated_one_is_listed_first()
    {
        var intel = new GpuDevice(0, "Intel UHD", Integrated: true);
        var nvidia = new GpuDevice(1, "RTX 3070", Integrated: false);
        var amdApu = new GpuDevice(1, "Radeon Vega", Integrated: true);

        Assert.Equal(1, GpuDevices.PreferredIndex([intel, nvidia]));
        Assert.Null(GpuDevices.PreferredIndex([nvidia with { Index = 0 }, intel with { Index = 1 }])); // already first
        Assert.Null(GpuDevices.PreferredIndex([intel, amdApu])); // no dedicated GPU
        Assert.Null(GpuDevices.PreferredIndex([]));
    }

    [Fact]
    public void Vocabulary_terms_are_added_once_and_removed_case_insensitively()
    {
        var transcription = new TranscriptionOptions();
        var terms = VocabularyList.Parse(["Braskem, SEFIN", "  Nota   do Milhão ", ",", "NFS-e"]);
        Assert.Equal(["Braskem", "SEFIN", "Nota do Milhão", "NFS-e"], terms);

        Assert.Equal(terms, VocabularyList.Add(transcription, terms));
        Assert.Equal(["braskem"], VocabularyList.Add(transcription, ["braskem"])); // respelled, not duplicated
        Assert.Equal("braskem", transcription.Vocabulary[0]); // the spelling given last wins
        Assert.Empty(VocabularyList.Add(transcription, ["SEFIN"]));

        Assert.Equal(["Nota do Milhão"], VocabularyList.Remove(transcription, ["nota do milhão", "missing"]));
        Assert.Equal(["braskem", "SEFIN", "NFS-e"], transcription.Vocabulary);
    }

    [Fact]
    public void Warns_when_the_prompt_is_longer_than_whisper_reads()
    {
        var transcription = new TranscriptionOptions { Vocabulary = ["Braskem", "SEFIN"] };
        Assert.False(VocabularyList.IsTooLong(transcription));

        transcription.Vocabulary = Enumerable.Range(0, 80).Select(i => $"Termo{i:00}").ToList();
        Assert.True(VocabularyList.IsTooLong(transcription));
    }

    [Fact]
    public void Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with()
    {
        var props = File.ReadAllText(RepoFile("Directory.Packages.props"));
        var version = Regex.Match(props, "Include=\"Whisper.net\" Version=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(version);

        var whisper = CudaRuntime.Packages[0];
        Assert.Contains($"/{version}/", whisper.Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains($"(Whisper.net {version})", whisper.Name, StringComparison.Ordinal);
        Assert.All(CudaRuntime.Packages, p => Assert.Matches("^[0-9a-f]{64}$", p.Sha256));
        Assert.All(CudaRuntime.Packages, p => Assert.Equal("https", p.Uri.Scheme));
        Assert.Equal(
            ["whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll", "ggml-cuda-whisper.dll", "cudart64_13.dll", "cublas64_13.dll", "cublasLt64_13.dll"],
            CudaRuntime.Files);
    }

    [Fact]
    public void Cuda_runtime_lives_in_the_models_folder_where_whisper_net_looks()
    {
        using var temp = new TempDirectory();
        var model = new ModelOptions { Directory = temp.Path };
        var root = CudaRuntime.Directory(model);

        Assert.Equal(Path.Combine(temp.Path, "cuda"), root);
        Assert.Equal(Path.Combine(root, "whisper.dll"), CudaRuntime.LoaderPath(model));
        Assert.False(CudaRuntime.IsInstalled(model));

        var library = CudaRuntime.LibraryDirectory(root);
        Assert.Equal(Path.Combine(root, "runtimes", "cuda", "win-x64"), library);
        Directory.CreateDirectory(library);
        foreach (var file in CudaRuntime.Files.Skip(1))
        {
            File.WriteAllText(Path.Combine(library, file), "x");
        }

        Assert.False(CudaRuntime.IsInstalled(model)); // whisper.dll still missing
        File.WriteAllText(Path.Combine(library, "whisper.dll"), "x");
        Assert.True(CudaRuntime.IsInstalled(model));
        Assert.False(CudaRuntime.Prepare(new ModelOptions { Directory = temp.Combine("elsewhere") }));
    }

    [Fact]
    public void Moving_the_models_takes_the_cuda_runtime_along()
    {
        using var temp = new TempDirectory();
        var from = temp.Combine("C");
        var to = temp.Combine("E", "models");
        var library = CudaRuntime.LibraryDirectory(Path.Combine(from, CudaRuntime.FolderName));
        Directory.CreateDirectory(library);
        foreach (var file in CudaRuntime.Files)
        {
            File.WriteAllText(Path.Combine(library, file), file);
        }

        File.WriteAllText(Path.Combine(from, "ggml-large-v3-q5_0.bin"), "model");

        var moved = ModelMover.Move(from, to);

        Assert.Contains(moved, m => m.FileName == CudaRuntime.FolderName);
        Assert.True(CudaRuntime.IsInstalled(Path.Combine(to, CudaRuntime.FolderName)));
        Assert.False(Directory.Exists(from));
    }

    private static string RepoFile(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Earshot.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, name);
    }
}
