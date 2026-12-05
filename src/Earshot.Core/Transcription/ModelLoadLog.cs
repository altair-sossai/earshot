using System.Text.RegularExpressions;

namespace Earshot.Core.Transcription;

/// <summary>
/// The log line of a Whisper model load ("Loaded model 'ggml-large-v3.bin' on runtime Cuda (NVIDIA ...)."): written when
/// a model loads, read back by "earshot gpu status" to say where the last one ran.
/// </summary>
public static partial class ModelLoadLog
{
    public static string Message(string modelFile, string runtime, string? gpu) =>
        $"Loaded model '{modelFile}' on runtime {runtime}{(gpu is null ? "" : $" ({gpu})")}.";

    /// <summary>Whether a line of the log is a model load (it may not parse: see <see cref="Parse"/>).</summary>
    public static bool IsLoadLine(string line) => line.Contains("Loaded model", StringComparison.Ordinal);

    /// <summary>The model file and the runtime (with its GPU) of a model load line, or null when it is not one.</summary>
    public static (string Model, string Runtime)? Parse(string line) =>
        LoadedLine().Match(line) is { Success: true } match ? (match.Groups[1].Value, match.Groups[2].Value) : null;

    [GeneratedRegex(@"Loaded model '([^']+)' on runtime (.+)\.$")]
    private static partial Regex LoadedLine();
}
