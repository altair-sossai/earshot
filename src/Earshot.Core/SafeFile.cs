using System.Text;

namespace Earshot.Core;

/// <summary>
/// File operations Earshot repeats everywhere: deleting what may already be gone or locked without failing, and writing a
/// file through a temporary one so a reader never sees half of it.
/// </summary>
internal static class SafeFile
{
    /// <summary>UTF-8 without the byte-order mark: what every text file Earshot writes uses.</summary>
    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Deletes a file; one that is missing, locked or protected stays as it is. False when it could not be deleted.</summary>
    public static bool TryDelete(string path) => Try(() => File.Delete(path));

    /// <summary>Deletes a folder and everything in it, when it exists; false when it could not be deleted.</summary>
    public static bool TryDeleteDirectory(string directory) => Try(() =>
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    /// <summary>Runs a file operation; false when the file system refused it (in use, protected, gone).</summary>
    public static bool Try(Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> (UTF-8, no BOM) to "<paramref name="path"/>.tmp", then puts it in place of
    /// <paramref name="path"/> in one move: a reader sees the old file or the new one, never half of it. Windows refuses
    /// the move while somebody is reading the old file, which takes an instant: it is tried again for a moment.
    /// </summary>
    public static void WriteAllTextAtomic(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, Utf8NoBom);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 20 && File.Exists(temp) && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(10);
            }
        }
    }
}
