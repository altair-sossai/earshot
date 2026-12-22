using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Earshot.Core.Audio;

/// <summary>
/// Saves a meeting's audio next to its transcript, named after it: "0902-teams.md" gets "0902-teams.mp3"
/// (both sides mixed), "0902-teams.me.mp3" and "0902-teams.others.mp3", as <see cref="OutputOptions.TranscriptAudio"/> asks.
/// </summary>
public static class MeetingAudioExporter
{
    /// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
    private const int Mp3SampleRate = 32000;

    /// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
    private const int Mp3BitRate = 48000;

    private static readonly string[] Extensions = [".mp3", ".wav"];

    /// <summary>
    /// Writes the requested audio files and returns their paths. A kind whose track is missing is skipped,
    /// and a failure is logged without throwing: the transcript must never be lost because of its audio.
    /// </summary>
    /// <param name="basePath">The transcript's path without its extension.</param>
    public static IReadOnlyList<string> Export(SessionInfo session, string basePath, IEnumerable<string> kinds, AudioFileFormat format)
    {
        var written = new List<string>();
        foreach (var kind in kinds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var tracks = Tracks(session, kind);
            if (tracks.Count == 0)
            {
                continue;
            }

            try
            {
                written.Add(Write(tracks, basePath + Suffix(kind), format));
            }
            catch (Exception ex)
            {
                Log.Error($"Session {session.Id}: could not save the {kind.ToLowerInvariant()} audio next to the transcript.", ex);
                Log.Exception("Saving the audio next to the transcript failed.", ex);
            }
        }

        return written;
    }

    /// <summary>Audio files that belong to a transcript (used by retention), whichever kinds and format were saved.</summary>
    public static IEnumerable<string> FilesOf(string transcriptPath)
    {
        var basePath = Path.Combine(Path.GetDirectoryName(transcriptPath)!, Path.GetFileNameWithoutExtension(transcriptPath));
        return TranscriptAudioKinds.All
            .SelectMany(kind => Extensions.Select(extension => basePath + Suffix(kind) + extension))
            .Where(File.Exists);
    }

    /// <summary>
    /// The audio file of one kind saved for <paramref name="basePath"/> (a transcript's path without its extension, or
    /// the record-only name in the session folder), in whichever format it was saved; null when there is none.
    /// </summary>
    public static string? FileOf(string basePath, string kind) =>
        Extensions.Select(extension => basePath + Suffix(kind) + extension).FirstOrDefault(File.Exists);

    private static string Suffix(string kind) =>
        kind.Equals(TranscriptAudioKinds.Me, StringComparison.OrdinalIgnoreCase) ? ".me"
        : kind.Equals(TranscriptAudioKinds.Others, StringComparison.OrdinalIgnoreCase) ? ".others"
        : "";

    private static List<string> Tracks(SessionInfo session, string kind)
    {
        IEnumerable<SessionTrack> tracks = session.Tracks;
        if (kind.Equals(TranscriptAudioKinds.Me, StringComparison.OrdinalIgnoreCase))
        {
            tracks = tracks.Where(t => t.Kind == TrackKind.Me);
        }
        else if (kind.Equals(TranscriptAudioKinds.Others, StringComparison.OrdinalIgnoreCase))
        {
            tracks = tracks.Where(t => t.Kind == TrackKind.Others);
        }
        else if (!kind.Equals(TranscriptAudioKinds.Meeting, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return tracks.Select(t => session.TrackPath(t)).Where(File.Exists).ToList();
    }

    private static string Write(IReadOnlyList<string> tracks, string pathWithoutExtension, AudioFileFormat format)
    {
        if (format == AudioFileFormat.Mp3)
        {
            var mp3 = pathWithoutExtension + ".mp3";
            try
            {
                EncodeMp3(tracks, mp3);
                return mp3;
            }
            catch (Exception ex)
            {
                // Windows "N" editions ship without Media Foundation: fall back to WAV.
                SafeFile.TryDelete(mp3);
                Log.Error($"MP3 encoding failed; saving {Path.GetFileName(pathWithoutExtension)} as WAV instead.", ex);
                Log.Exception("MP3 encoding failed.", ex);
            }
        }

        var wav = pathWithoutExtension + ".wav";
        try
        {
            using var mix = new Mix(tracks);
            WaveFileWriter.CreateWaveFile16(wav, mix.Provider);
            return wav;
        }
        catch
        {
            SafeFile.TryDelete(wav); // a header-only file would pass for the audio
            throw;
        }
    }

    private static void EncodeMp3(IReadOnlyList<string> tracks, string path)
    {
        MediaFoundationApi.Startup();
        using var mix = new Mix(tracks);
        var pcm = new WdlResamplingSampleProvider(mix.Provider, Mp3SampleRate).ToWaveProvider16();
        MediaFoundationEncoder.EncodeToMp3(pcm, path, Mp3BitRate);
    }

    /// <summary>The tracks played together: they share the session's clock, so mixing them is just adding them.</summary>
    private sealed class Mix : IDisposable
    {
        private readonly List<WaveFileReader> _readers = [];

        public Mix(IReadOnlyList<string> tracks)
        {
            try
            {
                foreach (var track in tracks)
                {
                    _readers.Add(new WaveFileReader(track));
                }

                var sources = _readers.Select(r => r.ToSampleProvider()).ToList();
                if (sources.Any(s => !s.WaveFormat.Equals(sources[0].WaveFormat)))
                {
                    throw new InvalidDataException("The tracks have different formats.");
                }

                Provider = sources.Count == 1 ? sources[0] : new Sum(sources);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public ISampleProvider Provider { get; } = null!;

        public void Dispose()
        {
            foreach (var reader in _readers)
            {
                reader.Dispose();
            }
        }
    }

    /// <summary>
    /// Adds the tracks sample by sample until the longest ends. NAudio's MixingSampleProvider would do,
    /// but it needs System.Numerics.Tensors, which the trimmed executable does not carry.
    /// </summary>
    private sealed class Sum(IReadOnlyList<ISampleProvider> sources) : ISampleProvider
    {
        private float[] _scratch = [];

        public WaveFormat WaveFormat => sources[0].WaveFormat;

        public int Read(Span<float> buffer)
        {
            if (_scratch.Length < buffer.Length)
            {
                _scratch = new float[buffer.Length];
            }

            buffer.Clear();
            var longest = 0;
            foreach (var source in sources)
            {
                var scratch = _scratch.AsSpan(0, buffer.Length);
                var read = 0;
                while (read < scratch.Length)
                {
                    var count = source.Read(scratch[read..]);
                    if (count == 0)
                    {
                        break;
                    }

                    read += count;
                }

                for (var i = 0; i < read; i++)
                {
                    buffer[i] += scratch[i];
                }

                longest = Math.Max(longest, read);
            }

            return longest;
        }
    }
}
