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
        if (string.Equals(source.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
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
                // Copy to a temporary name first so an interrupted move never leaves a truncated model.
                var temp = destination + ".moving";
                File.Copy(file.FullName, temp, overwrite: true);
                File.Move(temp, destination, overwrite: true);
                file.Delete();
            }

            moved.Add(new MovedModel(file.Name, size));
        }

        // The optional CUDA runtime ("earshot gpu install") lives in the models folder too.
        var cudaSource = Path.Combine(source, CudaRuntime.FolderName);
        if (CudaRuntime.IsInstalled(cudaSource))
        {
            var library = CudaRuntime.LibraryDirectory(cudaSource);
            var libraryTarget = CudaRuntime.LibraryDirectory(Path.Combine(target, CudaRuntime.FolderName));
            Directory.CreateDirectory(libraryTarget);
            long size = 0;
            foreach (var name in CudaRuntime.Files)
            {
                onFile?.Invoke(name);
                var file = new FileInfo(Path.Combine(library, name));
                size += file.Length;
                var temp = Path.Combine(libraryTarget, name + ".moving");
                File.Copy(file.FullName, temp, overwrite: true);
                File.Move(temp, Path.Combine(libraryTarget, name), overwrite: true);
            }

            Directory.Delete(cudaSource, recursive: true);
            moved.Add(new MovedModel(CudaRuntime.FolderName, size));
        }

        // So does llama.cpp, which runs the language model of meeting details.
        var llamaSource = Path.Combine(source, Details.DetailsCatalog.RuntimeFolder);
        if (Directory.Exists(llamaSource))
        {
            onFile?.Invoke(Details.DetailsCatalog.RuntimeFolder);
            var llamaTarget = Path.Combine(target, Details.DetailsCatalog.RuntimeFolder);
            Directory.CreateDirectory(llamaTarget);
            long size = 0;
            foreach (var file in new DirectoryInfo(llamaSource).EnumerateFiles())
            {
                size += file.Length;
                var temp = Path.Combine(llamaTarget, file.Name + ".moving");
                File.Copy(file.FullName, temp, overwrite: true);
                File.Move(temp, Path.Combine(llamaTarget, file.Name), overwrite: true);
            }

            Directory.Delete(llamaSource, recursive: true);
            moved.Add(new MovedModel(Details.DetailsCatalog.RuntimeFolder, size));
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
}
