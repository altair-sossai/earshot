using Earshot.Core.Configuration;
using Earshot.Core.Transcription;

namespace Earshot.Core.Details;

/// <summary>A language model (GGUF) that can write a meeting's details, pinned to a file and its SHA-256.</summary>
public sealed record LanguageModel(string Name, string FileName, Uri Uri, long Size, string Sha256, string Description)
{
    public string SizeText => Size >= 1_000_000_000 ? $"{Size / 1e9:0.0} GB" : $"{Size / 1e6:0} MB";
}

/// <summary>
/// The language models Earshot offers for meeting details, and the llama.cpp build that runs them. Every file is
/// pinned to an exact version and checked against its SHA-256 after download.
/// </summary>
public static class DetailsCatalog
{
    /// <summary>The official llama.cpp build (Vulkan: NVIDIA, AMD and Intel graphics cards; falls back to the processor).</summary>
    public static readonly LanguageModel Runtime = new(
        "llama.cpp b13004",
        "llama-b13004-bin-win-vulkan-x64.zip",
        new Uri("https://github.com/ggml-org/llama.cpp/releases/download/b13004/llama-b13004-bin-win-vulkan-x64.zip"),
        38_612_855,
        "40fff689402b2479a6588b7509898f241dbbafc4ddf82550a79fcfbcddf551eb",
        "Runs the language model (MIT license).");

    /// <summary>Folder of the llama.cpp build inside the models folder (one per version, so an upgrade never mixes files).</summary>
    public const string RuntimeFolder = "llama.cpp-b13004";

    public static readonly IReadOnlyList<LanguageModel> Models =
    [
        new("qwen3.5-4b",
            "Qwen3.5-4B-Q4_K_M.gguf",
            new Uri("https://huggingface.co/ggml-org/Qwen3.5-4B-GGUF/resolve/main/Qwen3.5-4B-Q4_K_M.gguf"),
            3_032_091_584,
            "217002fa8008ef4fc6d548353a3aebef055a96e6ff8e0e2c0953ef8254a89c14",
            "Qwen 3.5 4B (Apache 2.0). Good details, fast; works without a graphics card too."),
        new("gemma-4-e4b",
            "gemma-4-E4B-it-Q4_0.gguf",
            new Uri("https://huggingface.co/ggml-org/gemma-4-E4B-it-GGUF/resolve/main/gemma-4-E4B-it-Q4_0.gguf"),
            4_590_807_392,
            "a555b900214b477d8880e7832e0b8925e139b0159640036b09fe472b6f2097f2",
            "Gemma 4 E4B (Apache 2.0). Similar quality, a bit bigger."),
        new("qwen3.5-9b",
            "Qwen3.5-9B-Q4_K_M.gguf",
            new Uri("https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/main/Qwen3.5-9B-Q4_K_M.gguf"),
            5_680_522_464,
            "03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8",
            "Qwen 3.5 9B (Apache 2.0). Best details; needs a graphics card with 8 GB."),
    ];

    public static LanguageModel? Find(string? name) =>
        Models.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || m.FileName.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static string ModelPath(ModelOptions model, LanguageModel language) => Path.Combine(ModelCatalog.Directory(model), language.FileName);

    public static string RuntimeDirectory(ModelOptions model) => Path.Combine(ModelCatalog.Directory(model), RuntimeFolder);

    public static string ServerPath(ModelOptions model) => Path.Combine(RuntimeDirectory(model), "llama-server.exe");

    public static bool RuntimeInstalled(ModelOptions model) =>
        File.Exists(ServerPath(model)) && File.Exists(Path.Combine(RuntimeDirectory(model), "llama.dll"));

    public static bool IsModelFile(string fileName) => Models.Any(m => m.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>What is missing to write details with <paramref name="options"/>: the runtime and/or the model.</summary>
    public static IReadOnlyList<LanguageModel> Missing(EarshotOptions options)
    {
        var missing = new List<LanguageModel>();
        if (!RuntimeInstalled(options.Model))
        {
            missing.Add(Runtime);
        }

        if (Find(options.Details.Model) is { } model && !File.Exists(ModelPath(options.Model, model)))
        {
            missing.Add(model);
        }

        return missing;
    }
}
