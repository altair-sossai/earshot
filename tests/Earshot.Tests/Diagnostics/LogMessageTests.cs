using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;

namespace Earshot.Tests.Diagnostics;

/// <summary>Log messages another part of Earshot reads back: what is written is what is recognized.</summary>
public class LogMessageTests
{
    [Fact]
    public void A_model_load_is_read_back_from_its_log_line()
    {
        var line = "2026-12-05 14:02:11.123 [INF] " + ModelLoadLog.Message("ggml-large-v3-q5_0.bin", "Cuda", "NVIDIA GeForce RTX 3070 Laptop GPU");

        Assert.True(ModelLoadLog.IsLoadLine(line));
        Assert.Equal(("ggml-large-v3-q5_0.bin", "Cuda (NVIDIA GeForce RTX 3070 Laptop GPU)"), ModelLoadLog.Parse(line));
        Assert.Equal(("ggml-tiny.bin", "Cpu"), ModelLoadLog.Parse(ModelLoadLog.Message("ggml-tiny.bin", "Cpu", null)));
        Assert.Equal("Loaded model 'ggml-tiny.bin' on runtime Vulkan.", ModelLoadLog.Message("ggml-tiny.bin", "Vulkan", null));
        Assert.Null(ModelLoadLog.Parse("Loaded model 'x.bin' and something else"));
        Assert.False(ModelLoadLog.IsLoadLine("Session 1: transcript written"));
    }

    [Fact]
    public void The_dashboard_recognizes_the_engine_messages_it_colors()
    {
        var starting = EngineEvents.SessionStarting("ms-teams");
        var written = EngineEvents.TranscriptWritten("20261205-140211-ms-teams", 42, 3);

        Assert.Equal("Microphone in use by 'ms-teams'. Starting session.", starting);
        Assert.Equal("Session 20261205-140211-ms-teams: transcript written (42 paragraphs, 3 screenshot(s)).", written);
        Assert.True(EngineEvents.IsSessionStarting(starting));
        Assert.True(EngineEvents.IsTranscriptWritten(written));
        Assert.False(EngineEvents.IsSessionStarting(written));
        Assert.False(EngineEvents.IsTranscriptWritten(starting));
    }
}
