using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;
using SherpaOnnx;

namespace Earshot.Core.Diarization;

/// <summary>A stretch of audio attributed to one (anonymous) speaker.</summary>
public readonly record struct SpeakerTurn(TimeSpan Start, TimeSpan End, int Speaker);

public interface ISpeakerDiarizer : IDisposable
{
    /// <summary>Finds who spoke when in a 16 kHz mono WAV track, reporting progress from 0 to 1.</summary>
    IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// Offline speaker diarization with sherpa-onnx: pyannote segmentation + speaker embeddings +
/// clustering. Runs on the CPU, fully local.
/// </summary>
public sealed class SherpaSpeakerDiarizer : ISpeakerDiarizer
{
    private readonly ModelOptions _model;
    private readonly TranscriptionOptions _options;
    private OfflineSpeakerDiarization? _diarization;

    public SherpaSpeakerDiarizer(ModelOptions model, TranscriptionOptions options)
    {
        _model = model;
        _options = options;
    }

    public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = new PcmTrackReader(wavPath);
        if (reader.SampleRate != TrackWriter.SampleRate)
        {
            throw new InvalidDataException($"Expected {TrackWriter.SampleRate} Hz audio.");
        }

        if (reader.SampleCount > int.MaxValue)
        {
            throw new InvalidDataException("Track too long for diarization.");
        }

        var samples = reader.Read(0, (int)reader.SampleCount);
        var diarization = _diarization ??= Create();
        // Called from the native side after each chunk; returning 0 lets it continue.
        OfflineSpeakerDiarizationProgressCallback callback = (processed, total, _) =>
        {
            if (total > 0)
            {
                progress?.Report(Math.Clamp((double)processed / total, 0, 1));
            }

            return 0;
        };
        var segments = diarization.ProcessWithCallback(samples, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        progress?.Report(1);
        cancellationToken.ThrowIfCancellationRequested();

        var turns = segments
            .Select(s => new SpeakerTurn(TimeSpan.FromSeconds(s.Start), TimeSpan.FromSeconds(s.End), s.Speaker))
            .ToList();
        Log.Info($"Diarization of '{Path.GetFileName(wavPath)}': {turns.Select(t => t.Speaker).Distinct().Count()} speaker(s), {turns.Count} turn(s).");
        return turns;
    }

    private OfflineSpeakerDiarization Create()
    {
        var segmentation = ModelCatalog.SegmentationPath(_model);
        var embedding = ModelCatalog.SpeakerEmbeddingPath(_model);
        foreach (var file in new[] { segmentation, embedding })
        {
            if (!File.Exists(file))
            {
                throw new FileNotFoundException($"Diarization model not found at '{file}'. Run 'earshot models download'.", file);
            }
        }

        var threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        var config = new OfflineSpeakerDiarizationConfig();
        config.Segmentation.Pyannote.Model = segmentation;
        config.Segmentation.NumThreads = threads;
        config.Segmentation.Provider = "cpu";
        config.Embedding.Model = embedding;
        config.Embedding.NumThreads = threads;
        config.Embedding.Provider = "cpu";
        config.Clustering.NumClusters = _options.Speakers > 0 ? _options.Speakers : -1;
        config.Clustering.Threshold = _options.DiarizationThreshold;
        config.MinDurationOn = 0.3f;
        config.MinDurationOff = 0.5f;
        return new OfflineSpeakerDiarization(config);
    }

    public void Dispose()
    {
        _diarization?.Dispose();
        _diarization = null;
    }
}
