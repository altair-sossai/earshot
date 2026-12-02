namespace Earshot.Core.Transcription;

/// <summary>
/// Fallback voice-activity detector based on short-term energy. Used when the Silero VAD model is
/// unavailable. Conservative: it prefers keeping a bit of silence over dropping speech.
/// </summary>
public static class EnergySpeechDetector
{
    private const int FrameMilliseconds = 30;

    public static IReadOnlyList<TimeRange> Detect(ReadOnlySpan<float> samples, int sampleRate, TimeSpan offset, float threshold = 0.01f)
    {
        var frameSize = sampleRate * FrameMilliseconds / 1000;
        var ranges = new List<TimeRange>();
        int? speechStartFrame = null;
        var frames = samples.Length / frameSize;

        for (var frame = 0; frame < frames; frame++)
        {
            var slice = samples.Slice(frame * frameSize, frameSize);
            var sum = 0d;
            foreach (var sample in slice)
            {
                sum += sample * sample;
            }

            var rms = Math.Sqrt(sum / frameSize);
            if (rms >= threshold)
            {
                speechStartFrame ??= frame;
            }
            else if (speechStartFrame is { } startFrame)
            {
                ranges.Add(ToRange(startFrame, frame, frameSize, sampleRate, offset));
                speechStartFrame = null;
            }
        }

        if (speechStartFrame is { } openStart)
        {
            ranges.Add(ToRange(openStart, frames, frameSize, sampleRate, offset));
        }

        return ranges;
    }

    private static TimeRange ToRange(int startFrame, int endFrame, int frameSize, int sampleRate, TimeSpan offset) =>
        new(offset + TimeSpan.FromSeconds((double)startFrame * frameSize / sampleRate),
            offset + TimeSpan.FromSeconds((double)endFrame * frameSize / sampleRate));
}
