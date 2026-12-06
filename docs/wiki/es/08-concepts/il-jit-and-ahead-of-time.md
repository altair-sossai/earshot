# IL, JIT y compilación anticipada (ahead-of-time)

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** C# se compila a un lenguaje intermedio (IL) que el runtime de .NET convierte en código máquina
> **mientras el programa se ejecuta** (JIT), salvo que parte de ese trabajo se haya hecho **antes**, al publicar
> (ReadyToRun, o por completo con Native AOT).

## El problema que resuelve

Una CPU solo ejecuta su propio código máquina (instrucciones x64 en los PCs de Earshot). Compilar C# directamente a
x64 ataría cada DLL a una CPU y a un sistema operativo, y perdería los ricos metadatos que .NET usa para la
reflexión, los genéricos y las comprobaciones de seguridad. Así que .NET divide la compilación en dos:

1. **`csc` (el compilador de C#)** convierte el código fuente en **IL** (Intermediate Language, también llamado CIL
   o MSIL): un bytecode portable basado en pila, más metadatos (tipos, métodos, atributos), guardado en archivos
   `.dll`.
2. **El JIT (compilador just-in-time, "justo a tiempo")**, dentro del runtime, convierte el IL de cada método en
   código máquina **la primera vez que se llama a ese método**, en el equipo del usuario.

El precio es el **tiempo de arranque**: antes de que la primera línea de `Main` haga nada útil, hay que compilar con
el JIT cientos de métodos. Para un comando como `earshot status`, que se ejecuta durante una fracción de segundo, ese
precio es la mayor parte de la ejecución. La compilación anticipada (ahead-of-time, AOT) traslada ese trabajo al
momento de publicar.

## Analogía

> 💡 **Analogía.** El IL es una receta escrita en un lenguaje de cocina universal. El JIT es un traductor de pie
> junto al cocinero, que traduce cada paso de la receta la primera vez que hace falta (luego el cocinero lo
> recuerda). **ReadyToRun** es darle al cocinero una copia ya traducida de las recetas más habituales, conservando la
> versión universal por si algo no encaja en esta cocina. **Native AOT** traduce el libro entero de antemano y tira
> la versión universal: es lo más rápido para empezar, pero después no se puede improvisar ninguna receta nueva (no
> hay generación de código en tiempo de ejecución). La analogía se acaba en la calidad: el traductor puede producir
> más tarde una traducción *mejor* de una receta que se cocina a menudo (compilación por niveles), algo que una copia
> ya traducida no puede.

## Cómo funciona

### Del código fuente al código en ejecución

```mermaid
flowchart LR
    CS["Código fuente C#"] -->|"csc (build)"| IL["IL + metadatos<br/>(Earshot.Core.dll)"]
    IL -->|"crossgen (publicación, ReadyToRun)"| R2R["IL + metadatos<br/>+ código x64 precompilado"]
    IL -->|"ILC (publicación, Native AOT)"| NAT["un solo exe nativo<br/>sin IL, sin JIT"]
    IL -->|"JIT en la primera llamada (ejecución)"| MC["código x64 en memoria"]
    R2R -->|"usa el código precompilado,<br/>JIT solo de lo que falta"| MC
```

### Compilación por niveles (tiered compilation)

El JIT moderno de .NET tiene **niveles**:

| Nivel | Cuándo | Calidad |
|---|---|---|
| Código ReadyToRun (si existe) | Se usa directamente en la primera llamada | Bueno, pero genérico (no sabe nada de esta ejecución) |
| Tier 0 | Primera llamada de un método sin código R2R | Compilado rápido, poca optimización |
| Tier 1 | Después de que un método se haya llamado muchas veces (unas 30 llamadas) o tenga bucles calientes | Totalmente optimizado, puede usar información de la ejecución (Dynamic PGO) |

Así que el código R2R no es el final: los métodos calientes se recompilan en tier 1 en segundo plano. ReadyToRun
solo tiene que ser *lo bastante bueno para arrancar rápido*.

### ReadyToRun (R2R)

`<PublishReadyToRun>true</PublishReadyToRun>` ejecuta **crossgen** al publicar. Cada DLL conserva su IL y sus
metadatos y gana una sección de código nativo precompilado. En tiempo de ejecución:

- el runtime usa ese código cuando es válido (misma familia de versiones del runtime, misma arquitectura de CPU);
- si no, lo ignora y compila el IL con el JIT, así que R2R nunca puede romper un programa, como mucho no
  conseguir acelerarlo;
- parte del código nunca se precompila (ciertas instanciaciones de genéricos entre ensamblados, código dinámico) y
  se compila con el JIT como de costumbre.

Costes: archivos más grandes (código nativo + IL) y publicaciones más largas.

### Native AOT

`<PublishAot>true</PublishAot>` compila el programa entero, y las partes de .NET que usa, en un único ejecutable
nativo. Sin JIT, sin IL. El arranque es el más rápido, y el archivo a menudo es pequeño. Pero **todo tiene que
conocerse al publicar**: no se pueden cargar ensamblados en tiempo de ejecución, la reflexión está limitada, no hay
`System.Reflection.Emit`. Varios frameworks no son compatibles, entre ellos **Windows Forms y WPF**.

### Las decisiones de Earshot, con números reales

De [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) (commit `8bab678`,
"publicado con ReadyToRun (salvo los SDK de los proveedores de IA), para que un comando arranque unas cuatro veces
más rápido"):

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

Lo que enseña esto:

| Hecho | Lección |
|---|---|
| `earshot status`: 465 ms → 114 ms | En un comando corto domina el tiempo del JIT; R2R elimina la mayor parte |
| "El trimming reescribe los propios ensamblados de .NET y descarta el código que traen precompilado" | Las propias DLL de .NET de Microsoft vienen ya compiladas con R2R. El [trimming](../02-fundamentals/06-dotnet-publishing.md) las reescribe y lo pierde, así que una app recortada sin `PublishReadyToRun` arranca más despacio que una sin recortar; este ajuste lo devuelve |
| SDK de IA excluidos: añadirían 46 MB | R2R es un compromiso entre tamaño y velocidad; sáltate el código que rara vez se ejecuta |
| ~61 MB → ~79 MB | El coste en la descarga single-file |
| Native AOT imposible | WinForms (icono junto al reloj) y WPF (app) |
| `earshot-app.exe` no tiene ajuste de R2R | La app es una ventana de larga duración; su arranque es menos crítico *(motivo deducido: el archivo del proyecto no da ninguno)* |

## Dónde aparece en Earshot

| Lugar | Qué hace |
|---|---|
| [`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | `PublishReadyToRun`, exclusiones, el interruptor `EarshotReadyToRun` |
| [`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | Single-file, self-contained, **sin** R2R |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `Deterministic`, `DebugType embedded`: el IL y su información de depuración, iguales en cada build |
| [`.NET publishing`](../02-fundamentals/06-dotnet-publishing.md) | Trimming, single-file y R2R juntos |
| [Compilar y publicar](../05-operations/01-build-and-publish.md) | Cómo desactivar R2R al publicar (`-p:EarshotReadyToRun=false`) |

## 🧪 Pruébalo

Mide la parte del JIT en un comando corto con el `earshot.exe` **realmente instalado**, sobre una carpeta de datos
desechable (no se lee ni se escribe nada del Earshot real):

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

El segundo número debería ser claramente mayor. Los valores exactos dependen de tu PC *(los 465 → 114 ms del
archivo del proyecto se midieron con `earshot status`)*. `DOTNET_ReadyToRun=0` solo afecta a los procesos
arrancados desde ese terminal.

¿Quieres ver el JIT trabajando en tu propio código? Un programa C# basado en archivo (`dotnet run app.cs`, .NET 10+):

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

La primera vuelta incluye la compilación de `Work`; las siguientes ejecutan código ya compilado (y, con el tiempo,
de tier 1).

## Para profundizar

- 📚 [Proceso de ejecución administrada (IL, JIT)](https://learn.microsoft.com/dotnet/standard/managed-execution-process)
- 📚 [Compilación ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
- 📚 [Compilación por niveles](https://learn.microsoft.com/dotnet/core/runtime-config/compilation)
- 📚 [Implementación de Native AOT y sus limitaciones](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)
- 📚 [El trimming y su interacción con R2R](https://learn.microsoft.com/dotnet/core/deploying/trimming/trim-self-contained)
- En esta wiki: [Publicación de .NET](../02-fundamentals/06-dotnet-publishing.md).

## Autoevaluación

1. ¿Qué contiene una `.dll` compilada con `dotnet build`: código máquina o IL?
   <details><summary>Respuesta</summary>IL más metadatos. El código máquina lo produce el JIT en tiempo de ejecución (o lo añade ReadyToRun al publicar).</details>
2. ¿Por qué ReadyToRun nunca puede hacer fallar un programa, como mucho no conseguir que vaya más rápido?
   <details><summary>Respuesta</summary>El IL sigue en el archivo; cuando el código precompilado no se puede usar, el runtime compila el IL con el JIT como de costumbre.</details>
3. ¿Por qué el trimming hizo más importante un ajuste de ReadyToRun para Earshot?
   <details><summary>Respuesta</summary>Los propios ensamblados de .NET vienen precompilados; el trimming los reescribe y descarta ese código, así que sin <code>PublishReadyToRun</code> la app recortada compilaría con el JIT incluso el código del framework al arrancar.</details>
4. ¿Por qué los ensamblados de los SDK de IA se excluyen de ReadyToRun?
   <details><summary>Respuesta</summary>Añadirían unos 46 MB y solo se ejecutan cuando se escriben los detalles de una reunión a través de una API, no al arrancar cada comando.</details>
5. ¿Por qué Earshot no puede usar Native AOT?
   <details><summary>Respuesta</summary>El icono junto al reloj usa Windows Forms y la app usa WPF; ninguno de los dos admite Native AOT.</details>
6. Si el código R2R se usa en la primera llamada, ¿por qué sigue siendo útil la compilación por niveles?
   <details><summary>Respuesta</summary>El código R2R es genérico. Los métodos que se ejecutan a menudo se recompilan en tier 1 con optimización completa y datos de perfil de la ejecución.</details>
