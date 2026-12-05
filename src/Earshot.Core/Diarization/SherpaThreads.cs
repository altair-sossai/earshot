namespace Earshot.Core.Diarization;

/// <summary>How many CPU threads the sherpa-onnx models (diarization, voice prints) run on.</summary>
internal static class SherpaThreads
{
    /// <summary>
    /// Half the processors (8 at most), or, with <paramref name="background"/> (beside a meeting being recorded), a
    /// quarter (4 at most), so the call keeps its CPU.
    /// </summary>
    public static int For(bool background) => background
        ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
        : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
}
