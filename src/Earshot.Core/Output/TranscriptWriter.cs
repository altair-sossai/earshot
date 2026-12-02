using System.Globalization;
using System.Text;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;

namespace Earshot.Core.Output;

public sealed record TranscriptMetadata(
    string App,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Language,
    string Model,
    string? Runtime);

public static class TranscriptWriter
{
    /// <summary>Writes the transcript under <see cref="OutputOptions.TranscriptsDir"/> and returns the file path.</summary>
    public static string Write(OutputOptions output, TranscriptMetadata metadata, IReadOnlyList<TranscriptSegment> segments)
    {
        var relative = FileNameTemplate.Render(output.FileNameTemplate, metadata.Start, FileNameTemplate.SanitizeSegment(metadata.App));
        var basePath = Path.Combine(Environment.ExpandEnvironmentVariables(output.TranscriptsDir), relative);
        Directory.CreateDirectory(Path.GetDirectoryName(basePath)!);

        var extension = output.Format == OutputFormat.Markdown ? ".md" : ".txt";
        var path = FileNameTemplate.MakeUnique(basePath, extension);
        var content = output.Format == OutputFormat.Markdown ? RenderMarkdown(metadata, segments) : RenderText(metadata, segments);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    public static string RenderMarkdown(TranscriptMetadata metadata, IReadOnlyList<TranscriptSegment> segments)
    {
        var builder = new StringBuilder();
        builder.AppendLine("---");
        builder.AppendLine(CultureInfo.InvariantCulture, $"app: {Yaml(metadata.App)}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"start: {metadata.Start:yyyy-MM-ddTHH:mm:sszzz}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"end: {metadata.End:yyyy-MM-ddTHH:mm:sszzz}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"duration: {FormatTime(metadata.End - metadata.Start)}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"language: {Yaml(metadata.Language)}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"model: {Yaml(metadata.Model)}");
        if (metadata.Runtime is not null)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"runtime: {Yaml(metadata.Runtime)}");
        }

        builder.AppendLine(CultureInfo.InvariantCulture, $"generator: Earshot {AppInfo.Version}");
        builder.AppendLine("---");
        builder.AppendLine();
        builder.AppendLine(CultureInfo.InvariantCulture, $"# Transcript {metadata.Start:yyyy-MM-dd HH:mm} ({metadata.App})");
        builder.AppendLine();

        if (segments.Count == 0)
        {
            builder.AppendLine("_No speech detected._");
            return builder.ToString();
        }

        foreach (var segment in segments)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"**[{FormatTime(segment.Start)}] {segment.Speaker}:** {segment.Text}");
            builder.AppendLine();
        }

        return builder.ToString();
    }

    public static string RenderText(TranscriptMetadata metadata, IReadOnlyList<TranscriptSegment> segments)
    {
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture, $"Transcript {metadata.Start:yyyy-MM-dd HH:mm} - {metadata.End:HH:mm} ({metadata.App}, {metadata.Language}, {metadata.Model})");
        builder.AppendLine();
        if (segments.Count == 0)
        {
            builder.AppendLine("(no speech detected)");
        }

        foreach (var segment in segments)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"[{FormatTime(segment.Start)}] {segment.Speaker}: {segment.Text}");
        }

        return builder.ToString();
    }

    public static string FormatTime(TimeSpan time) =>
        time < TimeSpan.Zero ? "00:00:00" : ((int)time.TotalHours).ToString("00", CultureInfo.InvariantCulture) + time.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture);

    private static string Yaml(string value) =>
        value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? value : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
