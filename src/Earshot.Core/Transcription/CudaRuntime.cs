using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Transcription;

/// <summary>
/// Optional NVIDIA CUDA runtime for Whisper (several times faster than Vulkan on NVIDIA GPUs). It is too big to
/// ship inside earshot.exe (~690 MB), so "earshot gpu install" downloads it into the models folder: whisper.cpp's
/// CUDA build from NuGet (Whisper.net.Runtime.Cuda.Windows) plus NVIDIA's CUDA runtime and cuBLAS
/// redistributables, all checked against pinned SHA-256 hashes. Needs an NVIDIA driver with CUDA 13 support.
/// </summary>
public static class CudaRuntime
{
    public const string FolderName = "cuda";

    /// <summary>A download and the files taken out of it (zip entry -> file name in the CUDA folder).</summary>
    public sealed record Package(string Name, Uri Uri, string Sha256, long Size, IReadOnlyList<string> Entries);

    /// <summary>
    /// What gets downloaded. The Whisper.net runtime must match the Whisper.net package the app is built with
    /// (a test checks it against Directory.Packages.props); the NVIDIA libraries must be CUDA 13, which it is built for.
    /// </summary>
    public static readonly IReadOnlyList<Package> Packages =
    [
        new(
            "whisper.cpp CUDA runtime (Whisper.net 1.9.1)",
            new Uri("https://api.nuget.org/v3-flatcontainer/whisper.net.runtime.cuda.windows/1.9.1/whisper.net.runtime.cuda.windows.1.9.1.nupkg"),
            "3b765c9690c114825af1e9fd48e8f2e6f8b798c314d29e27e09640da479dfceb",
            142_586_522,
            ["build/win-x64/whisper.dll", "build/win-x64/ggml-whisper.dll", "build/win-x64/ggml-base-whisper.dll", "build/win-x64/ggml-cpu-whisper.dll", "build/win-x64/ggml-cuda-whisper.dll"]),
        new(
            "NVIDIA CUDA runtime 13.0",
            new Uri("https://developer.download.nvidia.com/compute/cuda/redist/cuda_cudart/windows-x86_64/cuda_cudart-windows-x86_64-13.0.96-archive.zip"),
            "a2ed875f9997aa24904fb70cc9db3acd9308433cde99bc8e63ec1271c9da31b4",
            2_873_447,
            ["cuda_cudart-windows-x86_64-13.0.96-archive/bin/x64/cudart64_13.dll"]),
        new(
            "NVIDIA cuBLAS 13.1",
            new Uri("https://developer.download.nvidia.com/compute/cuda/redist/libcublas/windows-x86_64/libcublas-windows-x86_64-13.1.0.3-archive.zip"),
            "4ac4847bbe4f7709b244956fcfc32197a2954ee70b155cb67eebd9ee26f7e339",
            403_672_823,
            ["libcublas-windows-x86_64-13.1.0.3-archive/bin/x64/cublas64_13.dll", "libcublas-windows-x86_64-13.1.0.3-archive/bin/x64/cublasLt64_13.dll"]),
    ];

    /// <summary>NVIDIA libraries, in dependency order. Loaded by full path first so whisper.cpp finds them by name.</summary>
    private static readonly string[] NvidiaLibraries = ["cudart64_13.dll", "cublasLt64_13.dll", "cublas64_13.dll"];

    private static readonly HttpClient Http = CreateClient();

    public static IEnumerable<string> Files => Packages.SelectMany(p => p.Entries).Select(e => e[(e.LastIndexOf('/') + 1)..]);

    public static long DownloadSize => Packages.Sum(p => p.Size);

    /// <summary>The CUDA folder: "cuda" inside the models folder (the libraries go in its runtimes/cuda/win-x64).</summary>
    public static string Directory(ModelOptions model) => Path.Combine(ModelCatalog.Directory(model), FolderName);

    public static bool IsInstalled(ModelOptions model) => IsInstalled(Directory(model));

    /// <summary>Where the libraries go: Whisper.net looks for "runtimes/cuda/win-x64" next to <see cref="LoaderPath"/>.</summary>
    public static string LibraryDirectory(string directory) => Path.Combine(directory, "runtimes", "cuda", "win-x64");

    /// <summary>Value for Whisper.net's RuntimeOptions.LibraryPath: only its folder matters, as the root of "runtimes".</summary>
    public static string LoaderPath(ModelOptions model) => Path.Combine(Directory(model), "whisper.dll");

    public static bool IsInstalled(string directory) => Files.All(f => File.Exists(Path.Combine(LibraryDirectory(directory), f)));

    /// <summary>True when an NVIDIA driver (with CUDA) is installed.</summary>
    public static bool HasNvidiaDriver()
    {
        if (!NativeLibrary.TryLoad("nvcuda.dll", out var handle))
        {
            return false;
        }

        NativeLibrary.Free(handle);
        return true;
    }

    /// <summary>
    /// Makes the installed runtime visible to Whisper.net: loads the NVIDIA libraries by full path (Whisper.net looks
    /// for cudart64_13 by name) and points the loader at the CUDA build of whisper.dll. Returns false when not installed.
    /// </summary>
    public static bool Prepare(ModelOptions model)
    {
        var directory = Directory(model);
        if (!IsInstalled(directory))
        {
            return false;
        }

        foreach (var library in NvidiaLibraries)
        {
            if (!NativeLibrary.TryLoad(Path.Combine(LibraryDirectory(directory), library), out _))
            {
                Log.Warning($"CUDA: could not load {library} (is the NVIDIA driver up to date?). Using the next runtime.");
                return false;
            }
        }

        return true;
    }

    /// <summary>Downloads and verifies every package, then swaps the files into place.</summary>
    /// <param name="progress">Package being downloaded, bytes received and expected.</param>
    public static async Task InstallAsync(ModelOptions model, Action<Package, long, long>? progress, CancellationToken cancellationToken)
    {
        var directory = Directory(model);
        var staging = directory + ".partial";
        if (System.IO.Directory.Exists(staging))
        {
            System.IO.Directory.Delete(staging, recursive: true);
        }

        System.IO.Directory.CreateDirectory(staging);
        try
        {
            foreach (var package in Packages)
            {
                var archive = Path.Combine(staging, "download.zip");
                await DownloadAsync(package, archive, progress, cancellationToken);
                using (var zip = ZipFile.OpenRead(archive))
                {
                    foreach (var entryName in package.Entries)
                    {
                        var entry = zip.GetEntry(entryName) ?? throw new InvalidDataException($"{package.Name}: {entryName} is missing from the download.");
                        entry.ExtractToFile(Path.Combine(staging, entry.Name), overwrite: true);
                    }
                }

                File.Delete(archive);
            }

            System.IO.Directory.CreateDirectory(LibraryDirectory(directory));
            foreach (var file in Files)
            {
                File.Move(Path.Combine(staging, file), Path.Combine(LibraryDirectory(directory), file), overwrite: true);
            }

            Log.Info($"CUDA runtime installed in {directory}.");
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    /// <summary>Deletes the CUDA folder. Fails while a running Earshot has the runtime loaded.</summary>
    public static void Remove(ModelOptions model)
    {
        var directory = Directory(model);
        if (System.IO.Directory.Exists(directory))
        {
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task DownloadAsync(Package package, string destination, Action<Package, long, long>? progress, CancellationToken cancellationToken)
    {
        Log.Info($"Downloading {package.Name} from {package.Uri}.");
        using var response = await Http.GetAsync(package.Uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
        {
            var buffer = new byte[1 << 20];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                progress?.Invoke(package, received, package.Size);
            }
        }

        var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (!string.Equals(actual, package.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{package.Name}: the download does not match the expected SHA-256 (got {actual}).");
        }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (System.IO.Directory.Exists(directory))
            {
                System.IO.Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Earshot/{AppInfo.Version}");
        return client;
    }
}
