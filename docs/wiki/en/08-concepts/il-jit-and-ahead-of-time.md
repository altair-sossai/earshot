# IL, JIT and ahead-of-time compilation

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** C# is compiled to an intermediate language (IL) that the .NET runtime turns into machine
> code **while the program runs** (JIT), unless part of that work was done **before**, at publish time
> (ReadyToRun, or fully with Native AOT).

## The problem it solves

A CPU only runs its own machine code (x64 instructions on Earshot's PCs). Compiling C# straight to x64 would tie
each DLL to one CPU and one OS, and would lose the rich metadata .NET uses for reflection, generics and safety
checks. So .NET splits compilation in two:

1. **`csc` (the C# compiler)** turns source into **IL** (Intermediate Language, also called CIL or MSIL): a
   portable, stack-based bytecode, plus metadata (types, methods, attributes), stored in `.dll` files.
2. **The JIT (just-in-time compiler)**, inside the runtime, turns each method's IL into machine code **the first
   time that method is called**, on the user's machine.

The price is **startup time**: before the first line of `Main` does anything useful, hundreds of methods must be
JIT-compiled. For a command such as `earshot status`, which runs for a fraction of a second, that price is most of
the run. Ahead-of-time (AOT) compilation moves that work to publish time.

## Analogy

> 💡 **Analogy.** IL is a recipe written in a universal kitchen language. The JIT is a translator standing next
> to the cook, translating each recipe step the first time it is needed (then the cook remembers it).
> **ReadyToRun** is handing the cook a pre-translated copy of the most common recipes, while keeping the
> universal version in case something does not fit this kitchen. **Native AOT** translates the whole book in
> advance and throws away the universal version: fastest to start, but no new recipes can be improvised later
> (no runtime code generation). The analogy stops at quality: the translator can later produce a *better*
> translation of a recipe cooked often (tiered compilation), which a pre-translated copy cannot.

## How it works

### From source to running code

```mermaid
flowchart LR
    CS["C# source"] -->|"csc (build)"| IL["IL + metadata<br/>(Earshot.Core.dll)"]
    IL -->|"crossgen (publish, ReadyToRun)"| R2R["IL + metadata<br/>+ precompiled x64 code"]
    IL -->|"ILC (publish, Native AOT)"| NAT["one native exe<br/>no IL, no JIT"]
    IL -->|"JIT at first call (run time)"| MC["x64 code in memory"]
    R2R -->|"use precompiled code;<br/>JIT only what is missing"| MC
```

### Tiered compilation

The modern .NET JIT has **tiers**:

| Tier | When | Quality |
|---|---|---|
| ReadyToRun code (if present) | Used directly at first call | Good, but generic (no knowledge of this run) |
| Tier 0 | First call of a method with no R2R code | Compiled fast, little optimization |
| Tier 1 | After a method was called many times (about 30 calls) or has hot loops | Fully optimized, can use run-time knowledge (Dynamic PGO) |

So R2R code is not the end: hot methods are re-compiled at tier 1 in the background. ReadyToRun only has to be
*good enough to start fast*.

### ReadyToRun (R2R)

`<PublishReadyToRun>true</PublishReadyToRun>` runs **crossgen** at publish time. Each DLL keeps its IL and
metadata and gains a section of precompiled native code. At run time:

- the runtime uses that code when it is valid (same runtime version family, same CPU architecture);
- otherwise it ignores it and JITs the IL, so R2R can never break a program, only fail to speed it up;
- some code is never precompiled (certain generic instantiations across assemblies, dynamic code) and is JITted
  as usual.

Costs: larger files (native code + IL), and longer publish times.

### Native AOT

`<PublishAot>true</PublishAot>` compiles the whole program, and the parts of .NET it uses, into one native
executable. No JIT, no IL. Startup is the fastest, the file is often small. But **everything must be known at
publish time**: no loading assemblies at run time, limited reflection, no `System.Reflection.Emit`. Several
frameworks are not compatible, including **Windows Forms and WPF**.

### Earshot's choices, with real numbers

From [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) (commit `8bab678`,
"published with ReadyToRun (except the AI providers' SDKs), so a command starts about four times faster"):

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

What this teaches:

| Fact | Lesson |
|---|---|
| `earshot status`: 465 ms → 114 ms | For a short command, JIT time dominates; R2R removes most of it |
| "Trimming rewrites .NET's own assemblies and drops the code they ship precompiled" | Microsoft's own .NET DLLs ship already R2R-compiled. [Trimming](../02-fundamentals/06-dotnet-publishing.md) rewrites them and loses that, so a trimmed app without `PublishReadyToRun` starts slower than an untrimmed one; this setting puts it back |
| AI SDKs excluded: would add 46 MB | R2R is a size/speed trade-off; skip code that rarely runs |
| ~61 MB → ~79 MB | The cost in the single-file download |
| Native AOT impossible | WinForms (tray icon) and WPF (app) |
| `earshot-app.exe` has no R2R setting | The app is a long-running window; its startup is less critical *(reason inferred: the project file gives none)* |

## Where it appears in Earshot

| Place | What it does |
|---|---|
| [`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | `PublishReadyToRun`, exclusions, the `EarshotReadyToRun` switch |
| [`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | Single file, self-contained, **no** R2R |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `Deterministic`, `DebugType embedded`: the IL and its debug info, the same for every build |
| [`.NET publishing`](../02-fundamentals/06-dotnet-publishing.md) | Trimming, single file and R2R together |
| [Build and publish](../05-operations/01-build-and-publish.md) | How to turn R2R off when publishing (`-p:EarshotReadyToRun=false`) |

## 🧪 Try it

Measure the JIT's share of a short command with the **real installed** `earshot.exe`, on a throw-away data
folder (nothing of the real Earshot is read or written):

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-jit-demo"
$exe = (Get-Command earshot).Source

# Warm the disk cache once, then measure with ReadyToRun code (the default)
& $exe --version | Out-Null
(Measure-Command { & $exe --version }).TotalMilliseconds

# Same command, telling the runtime to ignore precompiled code: everything is JIT-compiled
$env:DOTNET_ReadyToRun = 0
(Measure-Command { & $exe --version }).TotalMilliseconds

Remove-Item Env:DOTNET_ReadyToRun, Env:EARSHOT_HOME
```

The second number should be clearly larger. Exact values depend on your PC *(the 465 → 114 ms in the project file
were measured with `earshot status`)*. `DOTNET_ReadyToRun=0` affects only processes started from that terminal.

Want to see the JIT at work in your own code? A file-based C# program (`dotnet run app.cs`, .NET 10+):

```csharp
// app.cs
using System.Diagnostics;
static long Work(int n) { long s = 0; for (var i = 0; i < n; i++) s += i % 7; return s; }
for (var round = 1; round <= 5; round++)
{
    var sw = Stopwatch.StartNew();
    Work(1_000_000);
    Console.WriteLine($"round {round}: {sw.Elapsed.TotalMilliseconds:0.000} ms");
}
```

The first round includes compiling `Work`; later rounds run already-compiled (and eventually tier-1) code.

## Going deeper

- 📚 [Managed execution process (IL, JIT)](https://learn.microsoft.com/dotnet/standard/managed-execution-process)
- 📚 [ReadyToRun compilation](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
- 📚 [Tiered compilation](https://learn.microsoft.com/dotnet/core/runtime-config/compilation)
- 📚 [Native AOT deployment and its limitations](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)
- 📚 [Trimming and its interaction with R2R](https://learn.microsoft.com/dotnet/core/deploying/trimming/trim-self-contained)
- In this wiki: [.NET publishing](../02-fundamentals/06-dotnet-publishing.md).

## Self-check

1. What does a `.dll` built by `dotnet build` contain: machine code or IL?
   <details><summary>Answer</summary>IL plus metadata. Machine code is produced by the JIT at run time (or added by ReadyToRun at publish time).</details>
2. Why can ReadyToRun never make a program fail, only fail to make it faster?
   <details><summary>Answer</summary>The IL is still in the file; when the precompiled code cannot be used, the runtime JIT-compiles the IL as usual.</details>
3. Why did trimming make a ReadyToRun setting more important for Earshot?
   <details><summary>Answer</summary>.NET's own assemblies ship precompiled; trimming rewrites them and drops that code, so without <code>PublishReadyToRun</code> the trimmed app would JIT even framework code at startup.</details>
4. Why are the AI SDK assemblies excluded from ReadyToRun?
   <details><summary>Answer</summary>They would add about 46 MB and only run when meeting details are written through an API, not at the startup of every command.</details>
5. Why can Earshot not use Native AOT?
   <details><summary>Answer</summary>The tray icon uses Windows Forms and the app uses WPF; neither supports Native AOT.</details>
6. If R2R code is used at first call, why is tiered compilation still useful?
   <details><summary>Answer</summary>R2R code is generic. Methods that run often are recompiled at tier 1 with full optimization and run-time profile data.</details>
