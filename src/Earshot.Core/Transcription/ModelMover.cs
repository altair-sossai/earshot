using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Transcription;

public sealed record MovedModel(string FileName, long Bytes);

/// <summary>Moves downloaded models to another folder (e.g. a bigger drive).</summary>
public static class ModelMover
{
    /// <summary>
    /// Moves every Earshot model file from <paramref name="from"/> to <paramref name="to"/>.
    /// Unrelated files and unfinished downloads (*.partial) are left alone. When the destination
    /// already has an identical-size copy, the source copy is just removed.
    /// </summary>
    public static IReadOnlyList<MovedModel> Move(string from, string to, Action<string>? onFile = null)
    {
        var source = Path.GetFullPath(from);
        var target = Path.GetFullPath(to);
        if (EarshotPaths.SameFolder(source, target))
        {
            return [];
        }

        Directory.CreateDirectory(target);
        if (!Directory.Exists(source))
        {
            return [];
        }

        var moved = new List<MovedModel>();
        foreach (var file in new DirectoryInfo(source).EnumerateFiles().Where(f => ModelCatalog.IsModelFile(f.Name)))
        {
            onFile?.Invoke(file.Name);
            var destination = Path.Combine(target, file.Name);
            var size = file.Length;
            if (File.Exists(destination) && new FileInfo(destination).Length == size)
            {
                file.Delete();
            }
            else
            {
                CopySafely(file.FullName, destination);
                file.Delete();
            }

            moved.Add(new MovedModel(file.Name, size));
        }

        // The optional CUDA runtime ("earshot gpu install") lives in the models folder too.
        var cudaSource = Path.Combine(source, CudaRuntime.FolderName);
        if (CudaRuntime.IsInstalled(cudaSource))
        {
            var library = CudaRuntime.LibraryDirectory(cudaSource);
            var files = CudaRuntime.Files.Select(name => new FileInfo(Path.Combine(library, name)));
            var size = MoveFolder(cudaSource, files, CudaRuntime.LibraryDirectory(Path.Combine(target, CudaRuntime.FolderName)), onFile);
            moved.Add(new MovedModel(CudaRuntime.FolderName, size));
        }

        // So does llama.cpp, which runs the language model of meeting details.
        var llamaSource = Path.Combine(source, DetailsCatalog.RuntimeFolder);
        if (Directory.Exists(llamaSource))
        {
            onFile?.Invoke(DetailsCatalog.RuntimeFolder);
            var size = MoveFolder(llamaSource, new DirectoryInfo(llamaSource).EnumerateFiles(), Path.Combine(target, DetailsCatalog.RuntimeFolder), onFile: null);
            moved.Add(new MovedModel(DetailsCatalog.RuntimeFolder, size));
        }

        if (!Directory.EnumerateFileSystemEntries(source).Any())
        {
            try
            {
                Directory.Delete(source);
            }
            catch (IOException)
            {
            }
        }

        Log.Info($"Moved {moved.Count} model file(s) to the new models folder.");
        return moved;
    }

    /// <summary>
    /// Copies <paramref name="files"/> into <paramref name="targetDirectory"/>, then deletes <paramref name="folder"/>
    /// (where they came from) with everything in it. Returns how many bytes were copied.
    /// </summary>
    private static long MoveFolder(string folder, IEnumerable<FileInfo> files, string targetDirectory, Action<string>? onFile)
    {
        Directory.CreateDirectory(targetDirectory);
        long size = 0;
        foreach (var file in files)
        {
            onFile?.Invoke(file.Name);
            size += file.Length;
            CopySafely(file.FullName, Path.Combine(targetDirectory, file.Name));
        }

        Directory.Delete(folder, recursive: true);
        return size;
    }

    /// <summary>Copies to a temporary name first, so an interrupted move never leaves a truncated file.</summary>
    private static void CopySafely(string file, string destination)
    {
        var temp = destination + ".moving";
        File.Copy(file, temp, overwrite: true);
        File.Move(temp, destination, overwrite: true);
    }
}
