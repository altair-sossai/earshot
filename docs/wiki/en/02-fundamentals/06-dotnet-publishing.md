# .NET publishing: from a project to one `earshot.exe`

[← Language models, local and API](05-language-models-local-and-api.md) · [Home](../README.md) · Next: [Concurrency and processes →](07-concurrency-and-processes.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> 📖 **From scratch:** [IL, JIT and ahead-of-time compilation](../08-concepts/il-jit-and-ahead-of-time.md) explains
> what a .NET program really contains before it runs. Read it first if "IL" or "JIT" are new words.

Earshot is shipped as **two files**: `earshot.exe` (the command line, the tray icon and the recorder) and
`earshot-app.exe` (the window). A user downloads them and double-clicks. There is no ".NET runtime" to install,
no folder full of DLLs, no `runtimes\` directory. This page explains how a .NET solution with three projects,
twenty NuGet packages and hundreds of megabytes of native libraries becomes those two files, and why every line
of the build files is there.

The files this page explains, completely:

| File | Role |
|---|---|
| [`Directory.Build.props`](../../../../Directory.Build.props) | Settings shared by **every** project (target framework, warnings, determinism, version) |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | The version of every NuGet package, in one place (central package management) |
| [`Earshot.slnx`](../../../../Earshot.slnx) | The solution: which projects exist |
| [`src/Earshot.Core/Earshot.Core.csproj`](../../../../src/Earshot.Core/Earshot.Core.csproj) | The library: no UI, all the logic |
| [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | `earshot.exe`: single file, trimmed, ReadyToRun |
| [`src/Earshot.App/Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | `earshot-app.exe`: single file, WPF, not trimmed |
| [`tests/*/*.csproj`](../../../../tests) | The two test projects ([Tests](../04-tests/01-tests.md)) |

---

## 1. The problem: a .NET program needs a runtime

When you compile C#, you do not get machine code. You get **IL** (intermediate language) inside `.dll` files.
To run, IL needs the **.NET runtime** (the CLR, which includes the JIT compiler that turns IL into machine code)
and the **base class library** (`System.Private.CoreLib.dll`, `System.Net.Http.dll`, ...). That runtime is
about 70 MB of files *(illustrative)*.

So a .NET program can be shipped in two ways:

| | **Framework-dependent** | **Self-contained** |
|---|---|---|
| What you ship | Only your DLLs (+ a small `.exe` launcher) | Your DLLs **and** the whole .NET runtime |
| What the user needs | The right .NET version installed | Nothing |
| Size | Small (a few MB) | Large (tens of MB) |
| Who updates .NET | Windows Update / the user | You, by shipping a new build |

Earshot is for people who may never have heard of .NET, and it uses **.NET 11**, which most machines do not
have. So it is always published **self-contained**: every `dotnet publish` command in the repository passes
`--self-contained` (see [ci.yml](../../../../.github/workflows/ci.yml) and
[release.yml](../../../../.github/workflows/release.yml)):

```powershell
dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained -o publish
```

> 💡 **Analogy.** A framework-dependent app is a recipe that assumes your kitchen has an oven. A self-contained
> app arrives with its own oven in the box. Heavier, but it cooks anywhere. (Where the analogy stops: the "oven"
> is not shared; two self-contained apps each carry their own copy of .NET.)

### The runtime identifier (RID)

A self-contained app carries native code (the runtime itself is native), so it must be built **for one
operating system and processor**. That target is the **runtime identifier**: `win-x64` means "Windows on
64-bit Intel/AMD". Earshot only runs on Windows x64 (WASAPI audio and the Windows registry are Windows-only), so
[`Directory.Build.props`](../../../../Directory.Build.props) fixes it for every project:

```xml
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
```

The `Condition` means "only if nobody set it already": `-r win-x64` on the command line still wins. A side effect
you will notice: even a plain `dotnet build` puts its output in a RID folder, for example
`src/Earshot.Cli/bin/Debug/net11.0-windows/win-x64/`.

---

## 2. Single-file bundles

Even self-contained, a published .NET app is a folder with hundreds of files. **Single-file publishing**
(`PublishSingleFile=true`) packs them into one `.exe`.

### Inside a single-file bundle

```mermaid
flowchart LR
    subgraph exe["earshot.exe"]
        A["apphost<br/>(native launcher)"]
        M["manifest<br/>(file table)"]
        B["bundled files<br/>(managed DLLs, natives,<br/>content, json)"]
    end
    A -->|reads| M
    M -->|points into| B
```

The `.exe` is a small native program, the **apphost**, with a payload appended to its end: every file of the
app, plus a table of where each file starts and ends. When you run it:

1. The apphost finds the payload and the table.
2. It starts the .NET runtime **from inside the bundle**.
3. Managed assemblies (IL DLLs) are loaded **directly from the bundle in memory**: the runtime knows how to
   read them from the payload without writing them to disk.
4. **Native libraries** (`.dll` files with machine code, like `whisper.dll`) are a different story: Windows
   can only load a native DLL from a **file on disk** (`LoadLibrary` takes a path). So natives must be
   **extracted**.

### Self-extraction

Two properties decide what is extracted to disk at first start:

| Property | What it extracts |
|---|---|
| `IncludeNativeLibrariesForSelfExtract` | Native libraries only. Managed DLLs keep loading from memory. |
| `IncludeAllContentForSelfExtract` | **Everything**: managed DLLs, natives, content files. The app then runs from the extracted folder, like a normal (non-single-file) app. |

The extraction goes to a folder under the user's temporary directory (by default `%TEMP%\.net\<app>\<id>`,
per the .NET documentation; the variable `DOTNET_BUNDLE_EXTRACT_BASE_DIR` moves it). It happens once: the next
starts find the files already there.

### Why Earshot extracts everything

`earshot.exe` sets **`IncludeAllContentForSelfExtract`**, the broadest mode. The reason is in the project
file:

```xml
<!-- Single-file publishing ("dotnet publish -c Release" with self-contained enabled). Native whisper runtimes are
     content files under runtimes/, so they are bundled and extracted on first start. -->
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
  <!-- Whisper.net probes runtimes/<backend>/win-x64 on disk, so content must be extracted (legacy mode is intended). -->
  <NoWarn>$(NoWarn);NETSDK1244</NoWarn>
</PropertyGroup>
```

**Whisper.net** (the C# wrapper around whisper.cpp, see
[Speech recognition with Whisper](03-speech-recognition-with-whisper.md)) does not ship its native libraries the
usual NuGet way ("runtime assets" that the SDK picks per RID). Its runtime packages
(`Whisper.net.Runtime`, `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`) ship them as **content
files**: each package has a `build/*.targets` file that adds `None` items with `CopyToOutputDirectory` and a
`TargetPath` under `runtimes/`. In the 1.9.1 packages on this machine's NuGet cache the layout is:

```
runtimes/
├── win-x64/whisper.dll, ggml-whisper.dll, ggml-base-whisper.dll, ggml-cpu-whisper.dll   (Whisper.net.Runtime: CPU)
├── win-x86/..., win-arm64/..., macos-x64/..., linux-x64/...                             (other platforms)
├── vulkan/win-x64/whisper.dll, ..., ggml-vulkan-whisper.dll                             (Whisper.net.Runtime.Vulkan)
└── vulkan/linux-x64/libwhisper.so, ...                                                  (removed by Earshot, see section 7)
```

At run time, Whisper.net's loader **looks for those folders on disk**, next to the application: it tries the
backends in the order Earshot gives it (`Cuda`, `Vulkan`, `Cpu`, from `Model.Runtimes`) and loads the first one
that works. It is probing *paths*, so the files must exist as real files. "Extract only natives" is not enough:
the content files would stay inside the bundle. Hence "extract everything".

`NETSDK1244` is the warning the SDK raises about this extraction mode; the comment calls it "legacy mode" and
says it is intended, so the warning is silenced. That matters because warnings are errors in this repository
(see `TreatWarningsAsErrors` below).

The same probing explains where the optional CUDA runtime lives: `earshot gpu install` writes it to
`<models folder>\cuda\runtimes\cuda\win-x64\` and points Whisper.net's `RuntimeOptions.LibraryPath` at that
folder ([`CudaRuntime.cs`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs)):

```csharp
/// <summary>Where the libraries go: Whisper.net looks for "runtimes/cuda/win-x64" next to <see cref="LoaderPath"/>.</summary>
public static string LibraryDirectory(string directory) => Path.Combine(directory, "runtimes", "cuda", "win-x64");
```

### Why the app extracts everything too

`earshot-app.exe` has no Whisper natives (it never transcribes; it drives `earshot.exe`). It still sets
`IncludeAllContentForSelfExtract`, for a WPF reason:

```xml
<!-- Single-file publishing, like earshot.exe. WPF does not support trimming, so this one is not trimmed. -->
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <!-- WPF's DirectWriteForwarder is a mixed (C++/CLI) assembly that cannot load from inside the bundle. -->
  <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
</PropertyGroup>
```

`DirectWriteForwarder.dll` is part of WPF's text rendering. It is a **mixed-mode** assembly: IL and native code
in one file, compiled from C++/CLI. The runtime cannot load such a file from memory (the native half needs the
Windows loader, which needs a path), so it has to be on disk. `IncludeNativeLibrariesForSelfExtract` would not
catch it, because to the SDK it looks like a managed assembly. Extracting everything does.

### Compression

`EnableCompressionInSingleFile=true` compresses the bundled files inside the `.exe`. The download is smaller;
the price is decompression at first start. Since both executables extract everything to disk anyway, that price
is paid once per version (the extraction folder is reused while the bundle does not change).

> ⚠️ **Watch out.** Compression is only allowed for self-contained single-file apps. If you ever try a
> framework-dependent single-file build, remove it.

---

## 3. Trimming: removing code nobody calls

### The idea

A self-contained app carries **all** of .NET: XML parsers, cryptography, LINQ, `System.Data`... Earshot uses a
small part. **Trimming** (the *ILLink* tool, run during `dotnet publish` when `PublishTrimmed=true`) starts from
the program's entry point, follows every method call, type reference and field access it can see in the IL,
and deletes what it never reaches.

```mermaid
flowchart TD
    Main["Program.Main"] --> A["Spectre.Console.AnsiConsole"]
    Main --> B["RecordingEngine"]
    B --> C["System.Net.Http.HttpClient"]
    X["System.Xml.XmlDocument"]:::dead
    Y["System.Data.DataSet"]:::dead
    classDef dead fill:#eee,stroke:#999,color:#999,stroke-dasharray: 4 4
```

Grey nodes are never reached from `Main`: trimming removes them. For Earshot this took the file from ~84 MB
to ~56 MB (commit `5170d16`, 2026-12-02, "Trim the published executable by default (84 MB -> 56 MB)").

### The danger: reflection

Trimming only sees what is **written in the IL**. Code that finds types or members **by name at run time**
(reflection) is invisible to it:

- `System.Text.Json` serializing `EarshotOptions` reads its properties by reflection;
- Spectre.Console.Cli binds `--options` to `CommandSettings` properties by reflection;
- NAudio's WASAPI code uses COM interfaces declared with `[ComImport]`, created by the runtime's built-in COM
  support;
- the AI providers' SDKs serialize their requests by reflection.

If trimming deletes a property that JSON wanted, the program compiles, publishes, and then fails (or silently
loses a setting) on the user's machine.

### How Earshot trims safely: `TrimMode=partial`

```xml
<!-- Trimming: ~56 MB instead of ~84 MB (-p:EarshotTrim=false turns it off). Verified on a trimmed
     build: tray, screenshot shortcut, meeting detection, recording, transcription and diarization.
     Conservative: "partial" removes unused code only from .NET's own assemblies (annotated for it);
     Earshot, Spectre, NAudio, Whisper.net and sherpa-onnx are kept whole, so the reflection they use
     (JSON settings, command-line binding, COM audio interfaces) keeps working. Windows Forms is not
     annotated for trimming: its error is acknowledged here and it is rooted whole. -->
<PropertyGroup Condition="'$(EarshotTrim)' != 'false'">
  <PublishTrimmed>true</PublishTrimmed>
  <TrimMode>partial</TrimMode>
  <_SuppressWinFormsTrimError>true</_SuppressWinFormsTrimError>
  <BuiltInComInteropSupport>true</BuiltInComInteropSupport>
  <JsonSerializerIsReflectionEnabledByDefault>true</JsonSerializerIsReflectionEnabledByDefault>
  <SuppressTrimAnalysisWarnings>true</SuppressTrimAnalysisWarnings>
</PropertyGroup>
```

Line by line:

| Line | What it does | Why |
|---|---|---|
| `Condition="'$(EarshotTrim)' != 'false'"` | The whole group applies unless you pass `-p:EarshotTrim=false` | Trimming is the default; the switch gives you an untrimmed build to compare when something breaks |
| `PublishTrimmed=true` | Runs ILLink during publish | Smaller file |
| `TrimMode=partial` | Trims **only assemblies that declare themselves trimmable** (`IsTrimmable`). The .NET libraries do; Earshot, Spectre, NAudio, Whisper.net, sherpa-onnx do not, so they are kept whole | Almost all the size win is in .NET itself, and the risky reflection is in the libraries that stay whole. `full` would trim everything and need every reflection use annotated |
| `_SuppressWinFormsTrimError=true` | Turns off the SDK's error "Windows Forms is not supported with trimming" | The tray icon and the screenshot shortcut use Windows Forms. Earshot acknowledges the risk and roots Windows Forms whole (below), so nothing of it is removed |
| `BuiltInComInteropSupport=true` | Keeps the runtime's built-in COM interop, which trimmed apps turn off by default | NAudio talks to WASAPI through `[ComImport]` interfaces (see [COM interop](../08-concepts/com-interop.md)) |
| `JsonSerializerIsReflectionEnabledByDefault=true` | Keeps reflection-based `System.Text.Json`, which trimmed apps turn off by default | The configuration, the status file, the caches... are (de)serialized by reflection, without source generators |
| `SuppressTrimAnalysisWarnings=true` | Hides ILLink's "this reflection may break" warnings (IL2xxx) | They would be many (the libraries are not annotated) and, with warnings as errors, would fail the build. The conservative mode plus roots is the answer to them |

### Roots: "keep this whole, whatever you think"

A **root** is a starting point for the trimmer's walk. `TrimmerRootAssembly` makes a whole assembly a root:
nothing in it is removed, and everything it references is kept too.

```xml
<ItemGroup Condition="'$(EarshotTrim)' != 'false'">
  <TrimmerRootAssembly Include="System.Windows.Forms" />
  <TrimmerRootAssembly Include="System.Windows.Forms.Primitives" />
  <TrimmerRootAssembly Include="System.Private.Windows.Core" />
  <TrimmerRootAssembly Include="System.Drawing.Common" />
  <!-- The AI providers' SDKs (meeting details through an API) serialize their requests by reflection. -->
  <TrimmerRootAssembly Include="Anthropic" />
  <TrimmerRootAssembly Include="OpenAI" />
  <TrimmerRootAssembly Include="System.ClientModel" />
  <TrimmerRootAssembly Include="Google.GenAI" />
  <TrimmerRootAssembly Include="Microsoft.Extensions.AI.Abstractions" />
  <TrimmerRootAssembly Include="Microsoft.Extensions.AI.OpenAI" />
</ItemGroup>
```

- **Windows Forms** (`System.Windows.Forms`, its `Primitives`, `System.Private.Windows.Core`,
  `System.Drawing.Common`): these *are* .NET assemblies, so `partial` would trim them, but Windows Forms is not
  annotated for trimming (it uses reflection for designers, resources, data binding). Rooting them keeps them
  intact.
- **The AI SDKs** (`Anthropic`, `OpenAI`, `System.ClientModel`, `Google.GenAI`, `Microsoft.Extensions.AI.*`):
  added with the provider feature (commit `2d3a5f9`, 2026-12-05: "The SDKs are kept whole in the trimmed
  executable"). Some of them declare themselves trimmable, so `partial` would trim them; but they serialize
  their HTTP requests by reflection, and a trimmed request type would fail only when a user's meeting is sent.

> ⚠️ **Watch out.** Adding a NuGet package that uses reflection and **is marked trimmable** is the classic way to
> break a trimmed build: tests pass (tests are never trimmed), the published exe fails. After adding such a
> package, publish, run the feature from the published `earshot.exe`, and root the assembly if needed.

### Why the app is not trimmed

WPF does not support trimming at all (it relies on XAML, which loads types by name). The app project has no
trimming lines; the comment says it: "WPF does not support trimming, so this one is not trimmed."

---

## 4. ReadyToRun: precompiling to start faster

### The startup cost of the JIT

Normally, each method is compiled from IL to machine code **the first time it is called** (the JIT). A command
like `earshot status` touches thousands of methods (configuration, Spectre's tables, file listing) once each, so
most of its time is spent compiling, not running.

### What ReadyToRun does

**ReadyToRun (R2R)** compiles the IL to machine code **at publish time** and stores that code inside the same
DLL, next to the IL. At run time the runtime uses the precompiled code when it can and keeps the IL for the
rest (generic instantiations it could not predict, code that needs re-optimization: the
[tiered compiler](../08-concepts/il-jit-and-ahead-of-time.md) can still recompile hot methods). The file gets
bigger (IL + machine code), the start gets faster.

```xml
<!-- ReadyToRun (-p:EarshotReadyToRun=false turns it off): code compiled ahead of time, so a command starts in
     ~110 ms instead of ~400 ms (measured: "earshot status" 465 -> 114 ms). Trimming rewrites .NET's own
     assemblies and drops the code they ship precompiled; this puts it back, and adds Earshot's, Spectre's...
     The AI providers' SDKs are left out: they are large (+46 MB) and only run when a meeting's details are
     written through an API. The file grows from ~61 MB to ~79 MB. Native AOT is not possible: the tray icon is
     Windows Forms, and the app is WPF, neither of which supports it. -->
<PropertyGroup Condition="'$(EarshotReadyToRun)' != 'false'">
  <PublishReadyToRun>true</PublishReadyToRun>
</PropertyGroup>

<ItemGroup Condition="'$(EarshotReadyToRun)' != 'false'">
  <PublishReadyToRunExclude Include="Anthropic.dll;OpenAI.dll;Google.GenAI.dll;System.ClientModel.dll" />
  <PublishReadyToRunExclude Include="Microsoft.Extensions.AI.Abstractions.dll;Microsoft.Extensions.AI.OpenAI.dll" />
</ItemGroup>
```

Three facts in that comment are worth studying:

1. **Measured, not guessed:** `earshot status` went from 465 ms to 114 ms (commit `8bab678`, 2026-12-05,
   "so a command starts about four times faster").
2. **Trimming and R2R interact.** The .NET assemblies Microsoft ships are *already* ReadyToRun. Trimming
   rewrites them (it removes members), and a rewritten assembly loses its precompiled code. So the trimmed but
   not-R2R build was slower to start than you would expect; `PublishReadyToRun` recompiles them, and also
   compiles Earshot's own assemblies and Spectre's, which never had precompiled code.
3. **What is excluded, and why.** `PublishReadyToRunExclude` leaves the six AI SDK assemblies as IL only. They
   would add about 46 MB, and they run only when a meeting's details are sent to an API provider, a few seconds
   after a meeting, where a few hundred milliseconds of JIT do not matter.

The app (`earshot-app.exe`) is **not** ReadyToRun: its project has no such line.

### Inside: what a ReadyToRun DLL looks like

A ReadyToRun DLL is still a normal .NET assembly: same metadata, same IL. It adds a native code section and a
table "method X → native code at offset Y", plus *fixups* (places the runtime patches at load time, because the
precompiled code cannot know where other assemblies will be loaded). If anything does not match (a different
version of a dependency, a CPU feature missing), the runtime discards that method's precompiled code and JITs
the IL. This is why R2R is always safe: worst case, you are back to JIT speed. You can switch it off at run time
with the environment variable `DOTNET_ReadyToRun=0` to measure the difference (see the
[concept page](../08-concepts/il-jit-and-ahead-of-time.md)).

---

## 5. Why not Native AOT?

**Native AOT** goes all the way: no IL, no JIT, no runtime folder: the whole program (and the parts of .NET it
uses) compiled to one native executable. Startup in tens of milliseconds, smaller files. It would be ideal for a
command-line tool. It is not possible here, as the project comment says:

> Native AOT is not possible: the tray icon is Windows Forms, and the app is WPF, neither of which supports it.

Native AOT requires the whole program to be trimmable with **no** reflection the compiler cannot see, and both
Windows Forms and WPF fail that test. Earshot also depends on libraries that use reflection (Spectre.Console.Cli
binding, reflection-based JSON). R2R + partial trimming is the best available compromise.

| | JIT only | ReadyToRun | Native AOT |
|---|---|---|---|
| When IL becomes machine code | At run time | At publish time (most of it) + run time (the rest) | At publish time (all of it) |
| IL still in the file | Yes | Yes | No |
| Reflection, WinForms, WPF | Yes | Yes | No / no / no |
| Startup of `earshot status` | ~465 ms | ~114 ms | (not possible) |

---

## 6. Shared settings: `Directory.Build.props`

MSBuild automatically imports a file named `Directory.Build.props` found in the project's folder or any parent.
Earshot's is at the repository root, so **every** project (the three in `src/` and the two in `tests/`) gets
these settings before its own `.csproj` is read.

```xml
<Project>
  <PropertyGroup>
    <!-- v1 is Windows-only: WASAPI capture + registry-based microphone detection. -->
    <TargetFramework>net11.0-windows</TargetFramework>
    <RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <InvariantGlobalization>false</InvariantGlobalization>
    <Deterministic>true</Deterministic>
    <DebugType>embedded</DebugType>
    <Authors>Earshot contributors</Authors>
    <Product>Earshot</Product>
    <Copyright>Copyright (c) Earshot contributors</Copyright>
    <PackageLicenseExpression>MIT-0</PackageLicenseExpression>
    <Version>0.1.0</Version>
    <IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
    <!-- Normalizes source paths embedded in binaries (no local folder names in releases). -->
    <ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
    <PathMap Condition="'$(GITHUB_ACTIONS)' != 'true'">$(MSBuildThisFileDirectory)=/_/</PathMap>
  </PropertyGroup>
</Project>
```

| Property | Meaning | Why Earshot sets it |
|---|---|---|
| `TargetFramework=net11.0-windows` | Compile against .NET 11 with the Windows-only APIs (registry, Windows Forms, WPF) available | Earshot is Windows-only: WASAPI capture and registry-based microphone detection |
| `RuntimeIdentifier=win-x64` (unless given) | Build for Windows x64 | Single-file, self-contained and R2R all need a RID; also makes `dotnet build` copy the right native libraries |
| `LangVersion=latest` | Newest C# language version the SDK knows | The code uses recent features (primary constructors, collection expressions `[...]`, the `Lock` type) |
| `Nullable=enable` | Nullable reference types: the compiler warns when a possibly-null value is used | With the next line, a null warning is a build error |
| `ImplicitUsings=enable` | Adds global `using`s for common namespaces (`System`, `System.IO`, `System.Linq`, ...) | Less boilerplate. WPF and Windows Forms change that list; see the `.csproj` sections below |
| `TreatWarningsAsErrors=true` | Any compiler warning fails the build | Warnings are never left to pile up. [CONTRIBUTING.md](../../../../CONTRIBUTING.md): "Warnings are errors" |
| `InvariantGlobalization=false` | Keep real culture data (ICU/NLS) | Earshot compares text without accents, formats dates and numbers, and speaks three languages; invariant mode would break that. Stated explicitly so nobody turns it on for size |
| `Deterministic=true` | Same sources + same inputs → byte-identical output | Reproducible builds: you can check that a release was built from the code it claims (the default in modern SDKs; stated here on purpose) |
| `DebugType=embedded` | Put the PDB (debug symbols) **inside** each DLL | Stack traces in the log ([`Log.Exception`](../../../../src/Earshot.Core/Diagnostics/Log.cs)) get file names and line numbers, with no `.pdb` files to ship next to a single-file exe |
| `Authors`, `Product`, `Copyright` | Written into each file's version resource | What Windows shows in *Properties → Details* |
| `PackageLicenseExpression=MIT-0` | License metadata | The license (MIT No Attribution); commit `2c62b4c` relicensed the project |
| `Version=0.1.0` | Default version | A local build says `0.1.0`. Releases override it with `-p:Version=<tag>` (see [CI and release](../05-operations/02-ci-and-release.md)) |
| `IncludeSourceRevisionInInformationalVersion=false` | Do not append `+<git commit>` to the informational version | `earshot --version` must print exactly `0.1.36`, which the release workflow compares to the tag. [`AppInfo`](../../../../src/Earshot.Core/AppInfo.cs) also cuts anything after `+`, as a second guard |
| `ContinuousIntegrationBuild=true` on GitHub Actions | Tells the compiler this is an official build: source paths in PDBs are normalized | No `D:\a\earshot\...` paths from the build machine in the release |
| `PathMap=<repo>=/_/` elsewhere | Replaces the repository's folder with `/_/` in paths the compiler embeds | A local build does not leak `C:\Users\<your name>\...` into binaries or stack traces either. The comment: "no local folder names in releases" |

> 💡 **Analogy.** `Directory.Build.props` is the house rules posted at the entrance: every room (project) follows
> them, and a room may add its own rules on its door (the `.csproj`).

---

## 7. The command line: `Earshot.Cli.csproj`, every line

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <RootNamespace>Earshot.Cli</RootNamespace>
    <AssemblyName>earshot</AssemblyName>
    <ApplicationIcon>favicon.ico</ApplicationIcon>
    <!-- Tray icon (NotifyIcon). Global WinForms usings are removed to avoid clashes with Spectre types. -->
    <UseWindowsForms>true</UseWindowsForms>
    <!-- Build with -p:EarshotCuda=true to bundle the CUDA runtime (requires the CUDA Toolkit on the machine). -->
    <EarshotCuda Condition="'$(EarshotCuda)' == ''">false</EarshotCuda>
  </PropertyGroup>
```

- `OutputType=Exe`: a **console** program. It still shows no console window in background mode, because
  the background recorder is started hidden (see [CLI: background and tray](../03-modules/cli-background-and-tray.md)).
- `AssemblyName=earshot`: the file is `earshot.exe` (the project is `Earshot.Cli`). The self-update relies on
  that name: [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) only self-updates a
  process whose file name is `earshot`.
- `ApplicationIcon`: the icon in Explorer and the taskbar; the tray code also extracts it from the running exe.
- `UseWindowsForms=true`: references Windows Forms, for the tray icon (`NotifyIcon`) and the screenshot
  shortcut's message loop. It also adds global usings for `System.Windows.Forms` and `System.Drawing`, removed
  further down.
- `EarshotCuda`: a custom property, `false` unless you pass `-p:EarshotCuda=true`. It is used below to add the
  CUDA runtime package. Normal releases do **not** bundle CUDA: `earshot gpu install` downloads it on demand
  (the README: "usually unnecessary").

```xml
  <PropertyGroup>
    <PublishSingleFile>true</PublishSingleFile>
    <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
    <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
    <NoWarn>$(NoWarn);NETSDK1244</NoWarn>
  </PropertyGroup>
```

Explained in [section 2](#2-single-file-bundles). Note that `PublishSingleFile` only matters for `dotnet publish`;
`dotnet build` and `dotnet run` produce a normal folder with `earshot.exe` + `earshot.dll`.

The trimming and ReadyToRun blocks are explained in sections [3](#3-trimming-removing-code-nobody-calls) and
[4](#4-readytorun-precompiling-to-start-faster).

### The custom target that drops foreign natives

```xml
<!-- The Whisper.net runtime packages ship native libraries for every platform as content files
     (Vulkan for Linux alone is ~59 MB). Only win-x64 runs here: keep the others out of the release. -->
<Target Name="EarshotDropForeignNatives" AfterTargets="ComputeResolvedFilesToPublishList">
  <ItemGroup>
    <_EarshotForeignNative Include="@(ResolvedFileToPublish)"
                           Condition="$([System.String]::Copy('%(ResolvedFileToPublish.RelativePath)').Replace('\', '/').StartsWith('runtimes/')) And !$([System.String]::Copy('%(ResolvedFileToPublish.RelativePath)').Replace('\', '/').Contains('/win-x64/'))" />
    <ResolvedFileToPublish Remove="@(_EarshotForeignNative)" />
  </ItemGroup>
</Target>
```

Because Whisper.net's natives are *content*, the SDK's normal RID filtering does not apply to them: a win-x64
publish would include the Linux, macOS, x86 and ARM64 builds too. This target fixes that.

How it works, step by step:

1. **When.** `AfterTargets="ComputeResolvedFilesToPublishList"`: the SDK has just computed the item list
   `ResolvedFileToPublish`, one item per file that will be published (and, here, bundled). Each item has metadata
   `RelativePath`, its path inside the output (for example `runtimes/vulkan/linux-x64/libwhisper.so`, a real
   entry of the Vulkan package).
2. **Select.** `_EarshotForeignNative` takes every item whose `RelativePath`, with `\` turned into `/`:
   - starts with `runtimes/`, **and**
   - does **not** contain `/win-x64/`.

   `%(ResolvedFileToPublish.RelativePath)` is MSBuild **batching**: the condition is evaluated once per item.
   `$([System.String]::Copy(...))` is an MSBuild *property function* (a way to call .NET string methods inside
   a condition; `Copy` just makes the metadata value a string object so `.Replace`, `.StartsWith` and
   `.Contains` can be chained).
3. **Remove.** `ResolvedFileToPublish Remove=...` drops them from the list, so they are neither copied nor
   bundled.

Effect: commit `eefaf67` (2026-12-02) records 103.6 MB → 83.7 MB for the then-untrimmed executable ("Publishing
no longer bundles the Whisper natives for Linux, x86 and ARM64 (the Linux Vulkan library alone was 59 MB)").

> ⚠️ **Watch out.** The rule is generic: *any* package that puts files under `runtimes/<something-not-win-x64>/`
> loses them. That is what you want for this app, but if a future package needs, say, `runtimes/win/lib/...`
> (no `x64` in the path), the target would remove it too. If a publish suddenly misses a DLL, check this target
> first.

### The rest of the file

```xml
  <ItemGroup>
    <ProjectReference Include="..\Earshot.Core\Earshot.Core.csproj" />
  </ItemGroup>

  <ItemGroup>
    <!-- Agent skill (SKILL.md) that turns transcripts into project tasks; "earshot skill install" writes it out. -->
    <EmbeddedResource Include="..\..\skills\analyze-meeting\SKILL.md" LogicalName="Earshot.Skills.analyze-meeting.SKILL.md" />
  </ItemGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="Earshot.Tests" />
    <Using Remove="System.Windows.Forms" />
    <Using Remove="System.Drawing" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Spectre.Console" />
    <PackageReference Include="Spectre.Console.Cli" />
    <PackageReference Include="Whisper.net.Runtime" />
    <PackageReference Include="Whisper.net.Runtime.Vulkan" />
    <PackageReference Include="Whisper.net.Runtime.Cuda" Condition="'$(EarshotCuda)' == 'true'" />
  </ItemGroup>
```

- **`EmbeddedResource` with `LogicalName`:** the agent skill file from `skills/analyze-meeting/SKILL.md` is
  compiled *into* `earshot.dll` under a fixed resource name. `earshot skill install` reads it back with
  `GetManifestResourceStream("Earshot.Skills.analyze-meeting.SKILL.md")` and writes it to the agents' folders
  ([Agent skill](../03-modules/agent-skill.md)). A test checks the repository copy and the embedded copy are
  identical (`SkillInstallTests.Repository_copy_matches_the_embedded_skill`).
- **`InternalsVisibleTo Include="Earshot.Tests"`:** an MSBuild item that generates
  `[assembly: InternalsVisibleTo("Earshot.Tests")]`, so tests can call `internal` members.
- **`Using Remove`:** `UseWindowsForms` adds global usings for `System.Windows.Forms` and `System.Drawing`. Both
  have types whose names clash with Spectre.Console's (`Color`, `Table`, `Panel`...). Removing them means a
  file that needs Windows Forms says so with its own `using`.
- **Packages without versions:** versions come from `Directory.Packages.props` (next section).
- **The Whisper runtimes are referenced here, not in Core.** Core references only `Whisper.net` (managed). The
  native backends are an *application* choice: only `earshot.exe` transcribes, so only it carries
  `Whisper.net.Runtime` (CPU) and `Whisper.net.Runtime.Vulkan` (any GPU). The app, which never transcribes,
  stays free of them. CUDA is conditional on `EarshotCuda`.

---

## 8. The app: `Earshot.App.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <!-- The Earshot app: a window over the recorder that earshot.exe runs in the background, for people who
       prefer not to use a terminal. It never records by itself, so it can never record a meeting twice. -->
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <UseWPF>true</UseWPF>
    <RootNamespace>Earshot.App</RootNamespace>
    <AssemblyName>earshot-app</AssemblyName>
    <ApplicationIcon>..\Earshot.Cli\favicon.ico</ApplicationIcon>
    <ApplicationManifest>app.manifest</ApplicationManifest>
  </PropertyGroup>
  <!-- (single-file group, see section 2) -->
  <ItemGroup>
    <ProjectReference Include="..\Earshot.Core\Earshot.Core.csproj" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="MahApps.Metro" />
    <PackageReference Include="MahApps.Metro.IconPacks.Material" />
    <PackageReference Include="CommunityToolkit.Mvvm" />
  </ItemGroup>
  <ItemGroup>
    <Resource Include="..\..\assets\favicon.png" Link="Assets\logo.png" />
  </ItemGroup>
  <ItemGroup>
    <InternalsVisibleTo Include="Earshot.App.Tests" />
    <Using Include="System.IO" />
    <Using Include="System.Net.Http" />
  </ItemGroup>
</Project>
```

| Line | Meaning |
|---|---|
| `OutputType=WinExe` | A GUI program: Windows does not open a console window for it |
| `UseWPF=true` | References WPF and compiles XAML ([WPF and MVVM](08-wpf-and-mvvm.md)) |
| `AssemblyName=earshot-app` | The file is `earshot-app.exe`; [`Executables`](../../../../src/Earshot.Core/Platform/Executables.cs) finds it next to `earshot.exe` by this name |
| `ApplicationIcon` | Reuses the CLI's icon file |
| `ApplicationManifest=app.manifest` | A Windows manifest: `asInvoker` (never asks for administrator rights), Windows 10+ compatibility, and **per-monitor DPI awareness v2** (sharp text on high-DPI screens and when moved between monitors) |
| `Resource Include=... Link="Assets\logo.png"` | Embeds the PNG as a **WPF resource**, addressable as `pack://application:,,,/Assets/logo.png`. `Link` gives it a path inside the project without copying the file |
| `Using Include="System.IO"` / `System.Net.Http` | The WPF SDK **removes** these two from the implicit usings (their names clash with WPF types, e.g. `System.IO.Path` vs `System.Windows.Shapes.Path`); the app adds them back |

No trimming (WPF), no ReadyToRun, no foreign-natives target (the app has no Whisper runtime packages; the
natives it does carry, like sherpa-onnx's, come as normal RID-specific runtime assets).

---

## 9. The library and the tests

[`Earshot.Core.csproj`](../../../../src/Earshot.Core/Earshot.Core.csproj) is the shortest file: a default
`OutputType` (library), the packages it uses (`Whisper.net`, `NAudio.Core`, `NAudio.Wasapi`,
`org.k2fsa.sherpa.onnx`, the AI SDKs) and `InternalsVisibleTo Earshot.Tests`. It has no UI references, by rule:
"Keep `Earshot.Core` free of UI code" ([CONTRIBUTING.md](../../../../CONTRIBUTING.md)).

The test projects are explained in [Tests](../04-tests/01-tests.md). Two build details matter here:

- `Earshot.Tests` references `Earshot.Cli` (an `Exe` project). Building the tests therefore copies
  `earshot.exe` next to them, which is how `CliRunner` can run the **real** command line in tests.
- `Earshot.App.Tests` compiles `TempDirectory.cs` from the other test project with
  `<Compile Include="..\Earshot.Tests\Support\TempDirectory.cs" Link="Support\TempDirectory.cs" />`: one file
  shared by two projects without a third "test utilities" project.

---

## 10. Central package management: `Directory.Packages.props`

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Spectre.Console" Version="0.57.2" />
    <PackageVersion Include="Whisper.net" Version="1.9.1" />
    <!-- ... every package, with its version ... -->
  </ItemGroup>
</Project>
```

With **central package management (CPM)**, a project says *which* package it uses (`<PackageReference
Include="Whisper.net" />`, no version) and this one file says *which version*. Benefits:

- The three projects and two test projects can never use two different versions of the same package.
- Upgrading is a one-line change, reviewed in one place.
- Tests can read the versions: `AccuracyAndGpuTests.Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with`
  opens `Directory.Packages.props` with a regular expression and checks that the CUDA runtime that
  `earshot gpu install` downloads is the build for the **same** Whisper.net version (`1.9.1`). A mismatch would
  load a native library built for another wrapper version.

The packages, grouped as in the file:

| Group | Packages | Used by |
|---|---|---|
| Console | `Spectre.Console`, `Spectre.Console.Cli`, `Spectre.Console.Testing` | Cli; Testing in Earshot.Tests |
| Speech | `Whisper.net`, `Whisper.net.Runtime`, `.Vulkan`, `.Cuda` | Core (managed), Cli (natives) |
| Audio | `NAudio.Wasapi`, `NAudio.Core` | Core |
| Diarization | `org.k2fsa.sherpa.onnx` | Core |
| AI providers | `Microsoft.Extensions.AI.Abstractions`, `Anthropic`, `Microsoft.Extensions.AI.OpenAI`, `Google.GenAI` | Core |
| App | `MahApps.Metro`, `MahApps.Metro.IconPacks.Material`, `CommunityToolkit.Mvvm` | App |
| Tests | `coverlet.collector`, `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` | Both test projects |

---

## 11. The solution file: `Earshot.slnx`

`.slnx` is the XML solution format (the successor of the old `.sln` text format). It lists the projects in
solution folders `/src/` and `/tests/`, and a `/Solution Items/` folder with `Directory.Build.props`,
`Directory.Packages.props`, `.editorconfig` and `.gitignore` so they show up in Visual Studio. Every CI command
targets it: `dotnet restore Earshot.slnx`, `dotnet build Earshot.slnx`, `dotnet test Earshot.slnx`. Tests also
use it as a landmark: they walk up from their output folder until they find `Earshot.slnx`, to locate the
repository root (for `config.example.json`, `Directory.Packages.props`, the XAML files...).

---

## 12. The three build switches

| Switch | Default | Effect | When to use it |
|---|---|---|---|
| `-p:EarshotTrim=false` | trimming on | Publishes without trimming (~84 MB before R2R and the AI SDKs, per the project comment) | Something works in `dotnet run` but not in the published exe: if the untrimmed build works, trimming removed something |
| `-p:EarshotReadyToRun=false` | R2R on | No precompiled code: smaller (~61 MB per the comment), slower start | Comparing startup, or ruling R2R out when debugging |
| `-p:EarshotCuda=true` | off | Adds `Whisper.net.Runtime.Cuda` to the bundle | A machine without internet that must run on CUDA. Requires the CUDA Toolkit on the target machine; normally `earshot gpu install` is the better way |

All three are ordinary MSBuild properties. `-p:Name=value` on the command line sets a *global property*, which
wins over the project's own value; the conditions `!= 'false'` / `== 'true'` read it.

---

## Inside: what happens the first time `earshot.exe` starts

```mermaid
sequenceDiagram
    participant U as User
    participant H as apphost (earshot.exe)
    participant D as %TEMP%\.net\earshot\<id>
    participant R as .NET runtime
    participant W as Whisper.net loader
    U->>H: double-click / "earshot status"
    H->>D: extraction folder for this bundle exists?
    alt first start of this version
        H->>D: decompress and write every bundled file
    end
    H->>R: start runtime from the extracted files
    R->>R: load earshot.dll (ReadyToRun code, IL for the rest)
    Note over R: Program.Main runs
    R->>W: first transcription: load whisper.dll
    W->>D: probe runtimes/cuda/win-x64, runtimes/vulkan/win-x64, runtimes/win-x64
```

Consequences you can observe:

- The very first run of a new version is slower (extraction). Later runs are fast.
- An update replaces `earshot.exe`; the new bundle has a new identity, so it extracts to a new folder. Old
  extraction folders are not removed by Earshot.
- If the temporary folder is cleaned while Earshot is not running, the next start just extracts again.

---

## What if...?

| Situation | What happens |
|---|---|
| You publish without `--self-contained` | You are outside what the repository ever does (every documented and CI command passes it). Trimming and single-file compression are only supported for self-contained apps, so expect the SDK to refuse or to produce something the release never ships. Always pass it |
| A new package uses reflection and is trimmable | Tests pass, the published exe fails at run time. Root it with `TrimmerRootAssembly`, or test with `-p:EarshotTrim=false` to confirm |
| You add a package with natives under `runtimes/<os-arch>/` | Only the `win-x64` ones are published (by RID selection or by `EarshotDropForeignNatives`) |
| A runtime (CUDA, Vulkan) fails to load on a user's machine | Whisper.net tries the next one in `Model.Runtimes`; CPU is always appended last by `WhisperTranscriber.ConfigureRuntime`. `EARSHOT_LOG_LEVEL=Debug` logs why one was skipped |
| A compiler warning appears | The build fails (`TreatWarningsAsErrors`). Fix it; do not suppress it without a comment |
| You build locally and look at a stack trace | Paths show `/_/src/...` instead of your folder (`PathMap`) |

---

## Self-check

1. Why does `earshot.exe` need `IncludeAllContentForSelfExtract` and not just `IncludeNativeLibrariesForSelfExtract`?
   <details><summary>Answer</summary>Whisper.net's native libraries come as content files under <code>runtimes/</code>, and its loader probes those folders on disk. "Natives only" would leave content inside the bundle, so everything is extracted.</details>
2. What does `TrimMode=partial` trim, and what does it keep?
   <details><summary>Answer</summary>It trims only assemblies marked trimmable (essentially .NET's own). Earshot, Spectre, NAudio, Whisper.net and sherpa-onnx stay whole. Windows Forms and the AI SDKs are kept whole by <code>TrimmerRootAssembly</code>.</details>
3. Why are the AI SDKs both rooted for trimming *and* excluded from ReadyToRun?
   <details><summary>Answer</summary>Rooted because they serialize requests by reflection (trimming could break them). Excluded from R2R because precompiling them would add about 46 MB for code that runs only seconds after a meeting, where JIT time does not matter.</details>
4. Why did trimming make ReadyToRun more valuable?
   <details><summary>Answer</summary>Trimming rewrites .NET's own assemblies and the rewritten ones lose the precompiled code Microsoft ships; R2R puts it back (and adds Earshot's own).</details>
5. What would break if `IncludeSourceRevisionInInformationalVersion` were removed?
   <details><summary>Answer</summary>The informational version would become <code>0.1.36+&lt;commit&gt;</code>. <code>AppInfo</code> cuts at <code>+</code>, so <code>--version</code> would still print <code>0.1.36</code>; the property is the first guard, <code>AppInfo</code> the second. The release workflow compares <code>--version</code> to the tag.</details>
6. Why is Native AOT not an option?
   <details><summary>Answer</summary>It requires fully trimmable code without unseen reflection; the tray icon uses Windows Forms and the app uses WPF, neither of which supports it.</details>
7. What does `EarshotDropForeignNatives` remove, and when does it run?
   <details><summary>Answer</summary>Every file to publish whose relative path starts with <code>runtimes/</code> and does not contain <code>/win-x64/</code>. It runs right after <code>ComputeResolvedFilesToPublishList</code>.</details>

📚 Going deeper:
[Single-file deployment](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview) ·
[Trimming options](https://learn.microsoft.com/dotnet/core/deploying/trimming/trimming-options) ·
[ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run) ·
[Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) ·
[Central package management](https://learn.microsoft.com/nuget/consume-packages/central-package-management) ·
[Customize your build (Directory.Build.props)](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory) ·
[MSBuild property functions](https://learn.microsoft.com/visualstudio/msbuild/property-functions)
