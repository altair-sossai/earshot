using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;
using SherpaOnnx;

namespace Earshot.Core.Diarization;

/// <summary>Turns stretches of speech into a voice print (speaker embedding).</summary>
public interface IVoiceEmbedder : IDisposable
{
    /// <summary>The voice print of the speech in <paramref name="turns"/> of a 16 kHz mono track; null when there is too little.</summary>
    float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns);
}

/// <summary>Voice prints with the same model the diarization clusters with (sherpa-onnx, CPU, local).</summary>
public sealed class SherpaVoiceEmbedder(ModelOptions model, int? threads = null) : IVoiceEmbedder
{
    /// <summary>Less speech than this gives an unreliable print.</summary>
    public static readonly TimeSpan MinSpeech = TimeSpan.FromSeconds(3);

    private SpeakerEmbeddingExtractor? _extractor;

    public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns) => Embed(wavPath, turns, MinSpeech);

    /// <summary>The voice print of the speech in <paramref name="turns"/>; null when it is shorter than <paramref name="minSpeech"/>.</summary>
    public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns, TimeSpan minSpeech)
    {
        if (turns.Count == 0 || turns.Sum(t => (t.End - t.Start).TotalSeconds) < minSpeech.TotalSeconds)
        {
            return null;
        }

        using var reader = new PcmTrackReader(wavPath);
        if (reader.SampleRate != TrackWriter.SampleRate)
        {
            throw new InvalidDataException($"Expected {TrackWriter.SampleRate} Hz audio.");
        }

        var extractor = _extractor ??= Create();
        using var stream = extractor.CreateStream();
        foreach (var turn in turns)
        {
            var start = (long)(turn.Start.TotalSeconds * reader.SampleRate);
            var count = (int)((turn.End - turn.Start).TotalSeconds * reader.SampleRate);
            var samples = reader.Read(start, count);
            if (samples.Length > 0)
            {
                stream.AcceptWaveform(reader.SampleRate, samples);
            }
        }

        stream.InputFinished();
        return extractor.IsReady(stream) ? extractor.Compute(stream) : null;
    }

    private SpeakerEmbeddingExtractor Create()
    {
        var path = ModelCatalog.SpeakerEmbeddingPath(model);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Speaker model not found at '{path}'. Run 'earshot models download'.", path);
        }

        var config = new SpeakerEmbeddingExtractorConfig
        {
            Model = path,
            NumThreads = threads ?? Math.Clamp(Environment.ProcessorCount / 2, 1, 8),
            Provider = "cpu",
        };
        return new SpeakerEmbeddingExtractor(config);
    }

    public void Dispose()
    {
        _extractor?.Dispose();
        _extractor = null;
    }
}
