using Earshot.Core.Configuration;

namespace Earshot.Core.Transcription;

public sealed record ModelInfo(string Name, string FileName, string Size, string Description)
{
    public Uri DownloadUri => new($"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{FileName}");
}

/// <summary>Official whisper.cpp ggml models published by the whisper.cpp project on Hugging Face.</summary>
public static class ModelCatalog
{
    public const string VadFileName = "ggml-silero-v6.2.0.bin";

    public static readonly IReadOnlyList<ModelInfo> Models =
    [
        new("large-v3-q5_0", "ggml-large-v3-q5_0.bin", "1.1 GB", "Best accuracy, quantized. Recommended with a GPU."),
        new("large-v3-turbo-q5_0", "ggml-large-v3-turbo-q5_0.bin", "574 MB", "Near large-v3 accuracy, much faster. Good for CPU-only machines."),
        new("large-v3-turbo", "ggml-large-v3-turbo.bin", "1.6 GB", "Turbo, not quantized."),
        new("large-v3", "ggml-large-v3.bin", "3.1 GB", "Best accuracy, not quantized (needs lots of memory)."),
        new("medium-q5_0", "ggml-medium-q5_0.bin", "539 MB", "Medium model, quantized."),
        new("medium", "ggml-medium.bin", "1.5 GB", "Medium model."),
        new("small-q5_1", "ggml-small-q5_1.bin", "190 MB", "Small and fast, lower accuracy."),
        new("small", "ggml-small.bin", "488 MB", "Small model."),
        new("base-q5_1", "ggml-base-q5_1.bin", "60 MB", "Very fast, for testing."),
        new("base", "ggml-base.bin", "148 MB", "Very fast, for testing."),
        new("tiny", "ggml-tiny.bin", "78 MB", "Fastest, lowest accuracy."),
    ];

    public static ModelInfo? Find(string name) =>
        Models.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                                   m.FileName.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Folder that holds the models: <see cref="ModelOptions.Directory"/> or the default under %LOCALAPPDATA%.</summary>
    public static string Directory(ModelOptions options) =>
        string.IsNullOrWhiteSpace(options.Directory)
            ? EarshotPaths.ModelsDir
            : Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.Directory));

    /// <summary>Path of the model file to load: explicit <see cref="ModelOptions.Path"/> or the catalog file in the models folder.</summary>
    public static string ResolvePath(ModelOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Path))
        {
            return Environment.ExpandEnvironmentVariables(options.Path);
        }

        var fileName = Find(options.Name)?.FileName ?? $"ggml-{options.Name}.bin";
        return Path.Combine(Directory(options), fileName);
    }

    public static string FilePath(ModelOptions options, ModelInfo model) => Path.Combine(Directory(options), model.FileName);

    public static string VadPath(ModelOptions options) => Path.Combine(Directory(options), VadFileName);

    // Speaker diarization (sherpa-onnx): pyannote segmentation 3.0 (MIT) and a WeSpeaker
    // ResNet34 speaker-embedding model trained on VoxCeleb (CC BY 4.0). Downloaded on demand.
    public const string SegmentationFileName = "pyannote-segmentation-3-0.onnx";
    public const string SpeakerEmbeddingFileName = "wespeaker_en_voxceleb_resnet34.onnx";

    public static readonly Uri SegmentationUri = new("https://huggingface.co/csukuangfj/sherpa-onnx-pyannote-segmentation-3-0/resolve/main/model.onnx");
    public static readonly Uri SpeakerEmbeddingUri = new("https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/wespeaker_en_voxceleb_resnet34.onnx");

    public static string SegmentationPath(ModelOptions options) => Path.Combine(Directory(options), SegmentationFileName);

    public static string SpeakerEmbeddingPath(ModelOptions options) => Path.Combine(Directory(options), SpeakerEmbeddingFileName);

    public static bool DiarizationModelsPresent(ModelOptions options) =>
        File.Exists(SegmentationPath(options)) && File.Exists(SpeakerEmbeddingPath(options));

    /// <summary>Every file Earshot downloads into the models folder (Whisper models, VAD, diarization, language models).</summary>
    public static bool IsModelFile(string fileName) =>
        Models.Any(m => m.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase)) ||
        fileName.Equals(VadFileName, StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals(SegmentationFileName, StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals(SpeakerEmbeddingFileName, StringComparison.OrdinalIgnoreCase) ||
        Details.DetailsCatalog.IsModelFile(fileName) ||
        (fileName.StartsWith("ggml-", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase));
}
