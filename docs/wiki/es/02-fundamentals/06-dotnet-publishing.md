# Publicación en .NET: de un proyecto a un solo `earshot.exe`

[← Modelos de lenguaje, locales y por API](05-language-models-local-and-api.md) · [Inicio](../README.md) · Siguiente: [Concurrencia y procesos →](07-concurrency-and-processes.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Desde cero:** [IL, JIT y compilación anticipada (ahead-of-time)](../08-concepts/il-jit-and-ahead-of-time.md) explica qué
> contiene realmente un programa .NET antes de ejecutarse. Léela primero si "IL" o "JIT" son palabras nuevas.

Earshot se distribuye como **dos archivos**: `earshot.exe` (la línea de comandos, el icono junto al reloj y el
grabador) y `earshot-app.exe` (la ventana). Un usuario los descarga y hace doble clic. No hay ningún "runtime de
.NET" que instalar, ninguna carpeta llena de DLL, ningún directorio `runtimes\`. Esta página explica cómo una
solución .NET con tres proyectos, veinte paquetes NuGet y cientos de megabytes de bibliotecas nativas se convierte
en esos dos archivos, y por qué está ahí cada línea de los archivos de build.

Los archivos que explica esta página, por completo:

| Archivo | Papel |
|---|---|
| [`Directory.Build.props`](../../../../Directory.Build.props) | Ajustes compartidos por **todos** los proyectos (framework de destino, advertencias, determinismo, versión) |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | La versión de cada paquete NuGet, en un solo lugar (gestión central de paquetes) |
| [`Earshot.slnx`](../../../../Earshot.slnx) | La solución: qué proyectos existen |
| [`src/Earshot.Core/Earshot.Core.csproj`](../../../../src/Earshot.Core/Earshot.Core.csproj) | La biblioteca: sin interfaz, toda la lógica |
| [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | `earshot.exe`: single-file, con trimming, ReadyToRun |
| [`src/Earshot.App/Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | `earshot-app.exe`: single-file, WPF, sin trimming |
| [`tests/*/*.csproj`](../../../../tests) | Los dos proyectos de pruebas ([Pruebas](../04-tests/01-tests.md)) |

---

## 1. El problema: un programa .NET necesita un runtime

Cuando compilas C#, no obtienes código máquina. Obtienes **IL** (lenguaje intermedio) dentro de archivos `.dll`.
Para ejecutarse, el IL necesita el **runtime de .NET** (el CLR, que incluye el compilador JIT que convierte el IL
en código máquina) y la **biblioteca de clases base** (`System.Private.CoreLib.dll`, `System.Net.Http.dll`, ...).
Ese runtime son unos 70 MB de archivos *(ilustrativo)*.

Así que un programa .NET se puede distribuir de dos formas:

| | **Dependiente del framework** | **Autocontenido** |
|---|---|---|
| Qué distribuyes | Solo tus DLL (+ un pequeño lanzador `.exe`) | Tus DLL **y** todo el runtime de .NET |
| Qué necesita el usuario | La versión correcta de .NET instalada | Nada |
| Tamaño | Pequeño (unos pocos MB) | Grande (decenas de MB) |
| Quién actualiza .NET | Windows Update / el usuario | Tú, distribuyendo un nuevo build |

Earshot es para personas que quizá nunca hayan oído hablar de .NET, y usa **.NET 11**, que la mayoría de las
máquinas no tienen. Así que siempre se publica **autocontenido** (self-contained): cada comando `dotnet publish`
del repositorio pasa `--self-contained` (consulta [ci.yml](../../../../.github/workflows/ci.yml) y
[release.yml](../../../../.github/workflows/release.yml)):

```powershell
dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained -o publish
```

> 💡 **Analogía.** Una app dependiente del framework es una receta que da por hecho que tu cocina tiene horno.
> Una app autocontenida llega con su propio horno en la caja. Más pesada, pero cocina en cualquier sitio. (Donde
> la analogía se rompe: el "horno" no se comparte; dos apps autocontenidas llevan cada una su propia copia de
> .NET.)

### El identificador de runtime (RID)

Una app autocontenida lleva código nativo (el propio runtime es nativo), así que tiene que compilarse **para un
sistema operativo y un procesador concretos**. Ese destino es el **identificador de runtime** (runtime
identifier): `win-x64` significa "Windows en Intel/AMD de 64 bits". Earshot solo se ejecuta en Windows x64 (el
audio WASAPI y el registro de Windows son exclusivos de Windows), así que
[`Directory.Build.props`](../../../../Directory.Build.props) lo fija para todos los proyectos:

```xml
<RuntimeIdentifier Condition="'$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
```

La `Condition` significa "solo si nadie lo definió ya": `-r win-x64` en la línea de comandos sigue ganando. Un
efecto secundario que notarás: incluso un simple `dotnet build` deja su salida en una carpeta de RID, por ejemplo
`src/Earshot.Cli/bin/Debug/net11.0-windows/win-x64/`.

---

## 2. Paquetes single-file

Incluso autocontenida, una app .NET publicada es una carpeta con cientos de archivos. La **publicación
single-file** (`PublishSingleFile=true`) los empaqueta en un solo `.exe`.

### Por dentro de un paquete single-file

```mermaid
flowchart LR
    subgraph exe["earshot.exe"]
        A["apphost<br/>(lanzador nativo)"]
        M["manifiesto<br/>(tabla de archivos)"]
        B["archivos empaquetados<br/>(DLL administradas, nativas,<br/>contenido, json)"]
    end
    A -->|lee| M
    M -->|apunta dentro de| B
```

El `.exe` es un pequeño programa nativo, el **apphost**, con una carga útil añadida al final: todos los archivos
de la app, más una tabla de dónde empieza y termina cada archivo. Cuando lo ejecutas:

1. El apphost encuentra la carga útil y la tabla.
2. Arranca el runtime de .NET **desde dentro del paquete**.
3. Los ensamblados administrados (DLL de IL) se cargan **directamente desde el paquete en memoria**: el runtime
   sabe leerlos de la carga útil sin escribirlos en disco.
4. Las **bibliotecas nativas** (archivos `.dll` con código máquina, como `whisper.dll`) son otra historia:
   Windows solo puede cargar una DLL nativa desde un **archivo en disco** (`LoadLibrary` recibe una ruta). Así que
   las nativas tienen que **extraerse**.

### Autoextracción

Dos propiedades deciden qué se extrae a disco en el primer arranque:

| Propiedad | Qué extrae |
|---|---|
| `IncludeNativeLibrariesForSelfExtract` | Solo las bibliotecas nativas. Las DLL administradas siguen cargándose desde memoria. |
| `IncludeAllContentForSelfExtract` | **Todo**: DLL administradas, nativas, archivos de contenido. La app se ejecuta entonces desde la carpeta extraída, como una app normal (no single-file). |

La extracción va a una carpeta dentro del directorio temporal del usuario (por defecto `%TEMP%\.net\<app>\<id>`,
según la documentación de .NET; la variable `DOTNET_BUNDLE_EXTRACT_BASE_DIR` la mueve). Ocurre una sola vez: los
arranques siguientes encuentran los archivos ya allí.

### Por qué Earshot lo extrae todo

`earshot.exe` define **`IncludeAllContentForSelfExtract`**, el modo más amplio. La razón está en el archivo del
proyecto:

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

**Whisper.net** (el envoltorio en C# de whisper.cpp, consulta
[Reconocimiento de voz con Whisper](03-speech-recognition-with-whisper.md)) no distribuye sus bibliotecas nativas
de la forma habitual en NuGet ("runtime assets" que el SDK elige por RID). Sus paquetes de runtime
(`Whisper.net.Runtime`, `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`) las distribuyen como
**archivos de contenido**: cada paquete tiene un archivo `build/*.targets` que añade elementos `None` con
`CopyToOutputDirectory` y un `TargetPath` bajo `runtimes/`. En los paquetes 1.9.1 de la caché de NuGet de esta
máquina, la estructura es:

```
runtimes/
├── win-x64/whisper.dll, ggml-whisper.dll, ggml-base-whisper.dll, ggml-cpu-whisper.dll   (Whisper.net.Runtime: CPU)
├── win-x86/..., win-arm64/..., macos-x64/..., linux-x64/...                             (other platforms)
├── vulkan/win-x64/whisper.dll, ..., ggml-vulkan-whisper.dll                             (Whisper.net.Runtime.Vulkan)
└── vulkan/linux-x64/libwhisper.so, ...                                                  (removed by Earshot, see section 7)
```

En tiempo de ejecución, el cargador de Whisper.net **busca esas carpetas en disco**, junto a la aplicación:
prueba los backends en el orden que le da Earshot (`Cuda`, `Vulkan`, `Cpu`, de `Model.Runtimes`) y carga el
primero que funciona. Está sondeando *rutas*, así que los archivos tienen que existir como archivos reales.
"Extraer solo las nativas" no basta: los archivos de contenido se quedarían dentro del paquete. De ahí "extraer
todo".

`NETSDK1244` es la advertencia que el SDK lanza sobre este modo de extracción; el comentario lo llama "modo
heredado" (legacy mode) y dice que es intencionado, así que la advertencia se silencia. Eso importa porque en este
repositorio las advertencias son errores (consulta `TreatWarningsAsErrors` más abajo).

El mismo sondeo explica dónde vive el runtime opcional de CUDA: `earshot gpu install` lo escribe en
`<models folder>\cuda\runtimes\cuda\win-x64\` y apunta el `RuntimeOptions.LibraryPath` de Whisper.net a esa
carpeta ([`CudaRuntime.cs`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs)):

```csharp
/// <summary>Where the libraries go: Whisper.net looks for "runtimes/cuda/win-x64" next to <see cref="LoaderPath"/>.</summary>
public static string LibraryDirectory(string directory) => Path.Combine(directory, "runtimes", "cuda", "win-x64");
```

### Por qué la app también lo extrae todo

`earshot-app.exe` no tiene nativas de Whisper (nunca transcribe; maneja a `earshot.exe`). Aun así define
`IncludeAllContentForSelfExtract`, por un motivo de WPF:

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

`DirectWriteForwarder.dll` forma parte del renderizado de texto de WPF. Es un ensamblado **de modo mixto**: IL y
código nativo en un mismo archivo, compilado desde C++/CLI. El runtime no puede cargar un archivo así desde
memoria (la mitad nativa necesita el cargador de Windows, que necesita una ruta), así que tiene que estar en
disco. `IncludeNativeLibrariesForSelfExtract` no lo atraparía, porque para el SDK parece un ensamblado
administrado. Extraerlo todo sí.

### Compresión

`EnableCompressionInSingleFile=true` comprime los archivos empaquetados dentro del `.exe`. La descarga es más
pequeña; el precio es descomprimir en el primer arranque. Como los dos ejecutables lo extraen todo a disco de
todos modos, ese precio se paga una vez por versión (la carpeta de extracción se reutiliza mientras el paquete no
cambie).

> ⚠️ **Cuidado.** La compresión solo se permite en apps single-file autocontenidas. Si alguna vez pruebas un build
> single-file dependiente del framework, quítala.

---

## 3. Trimming: eliminar el código que nadie llama

### La idea

Una app autocontenida lleva **todo** .NET: analizadores de XML, criptografía, LINQ, `System.Data`... Earshot usa
una pequeña parte. El **trimming** (recorte; la herramienta *ILLink*, que se ejecuta durante `dotnet publish`
cuando `PublishTrimmed=true`) parte del punto de entrada del programa, sigue cada llamada a método, referencia a
tipo y acceso a campo que puede ver en el IL, y borra lo que nunca alcanza.

```mermaid
flowchart TD
    Main["Program.Main"] --> A["Spectre.Console.AnsiConsole"]
    Main --> B["RecordingEngine"]
    B --> C["System.Net.Http.HttpClient"]
    X["System.Xml.XmlDocument"]:::dead
    Y["System.Data.DataSet"]:::dead
    classDef dead fill:#eee,stroke:#999,color:#999,stroke-dasharray: 4 4
```

Los nodos grises nunca se alcanzan desde `Main`: el trimming los elimina. En Earshot esto llevó el archivo de
~84 MB a ~56 MB (commit `5170d16`, 02/12/2026, "Trim the published executable by default (84 MB -> 56 MB)").

### El peligro: la reflexión

El trimming solo ve lo que está **escrito en el IL**. El código que encuentra tipos o miembros **por nombre en
tiempo de ejecución** (reflexión) le resulta invisible:

- `System.Text.Json` serializando `EarshotOptions` lee sus propiedades por reflexión;
- Spectre.Console.Cli vincula las `--options` a las propiedades de `CommandSettings` por reflexión;
- el código WASAPI de NAudio usa interfaces COM declaradas con `[ComImport]`, creadas por el soporte COM
  integrado del runtime;
- los SDKs de los proveedores de IA serializan sus peticiones por reflexión.

Si el trimming borra una propiedad que JSON necesitaba, el programa compila, se publica y luego falla (o pierde un
ajuste en silencio) en la máquina del usuario.

### Cómo recorta Earshot con seguridad: `TrimMode=partial`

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

Línea a línea:

| Línea | Qué hace | Por qué |
|---|---|---|
| `Condition="'$(EarshotTrim)' != 'false'"` | Todo el grupo se aplica salvo que pases `-p:EarshotTrim=false` | El trimming es el comportamiento por defecto; el interruptor te da un build sin recortar para comparar cuando algo se rompe |
| `PublishTrimmed=true` | Ejecuta ILLink durante la publicación | Archivo más pequeño |
| `TrimMode=partial` | Recorta **solo los ensamblados que se declaran recortables** (`IsTrimmable`). Las bibliotecas de .NET lo hacen; Earshot, Spectre, NAudio, Whisper.net y sherpa-onnx no, así que se conservan enteros | Casi toda la ganancia de tamaño está en el propio .NET, y la reflexión arriesgada está en las bibliotecas que se quedan enteras. `full` lo recortaría todo y necesitaría anotar cada uso de reflexión |
| `_SuppressWinFormsTrimError=true` | Desactiva el error del SDK "Windows Forms is not supported with trimming" | El icono junto al reloj y el atajo de captura de pantalla usan Windows Forms. Earshot asume el riesgo y conserva Windows Forms entero como raíz (más abajo), así que no se elimina nada de él |
| `BuiltInComInteropSupport=true` | Mantiene la interoperabilidad COM integrada del runtime, que las apps recortadas desactivan por defecto | NAudio habla con WASAPI mediante interfaces `[ComImport]` (consulta [COM interop](../08-concepts/com-interop.md)) |
| `JsonSerializerIsReflectionEnabledByDefault=true` | Mantiene `System.Text.Json` basado en reflexión, que las apps recortadas desactivan por defecto | La configuración, el archivo de estado, las cachés... se (de)serializan por reflexión, sin generadores de código fuente |
| `SuppressTrimAnalysisWarnings=true` | Oculta las advertencias de ILLink "esta reflexión puede romperse" (IL2xxx) | Serían muchas (las bibliotecas no están anotadas) y, con las advertencias como errores, harían fallar el build. El modo conservador más las raíces es la respuesta a ellas |

### Raíces: "conserva esto entero, pienses lo que pienses"

Una **raíz** (root) es un punto de partida del recorrido del trimmer. `TrimmerRootAssembly` convierte un
ensamblado entero en raíz: no se elimina nada de él, y todo lo que referencia se conserva también.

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

- **Windows Forms** (`System.Windows.Forms`, sus `Primitives`, `System.Private.Windows.Core`,
  `System.Drawing.Common`): estos *sí* son ensamblados de .NET, así que `partial` los recortaría, pero Windows
  Forms no está anotado para trimming (usa reflexión para diseñadores, recursos, data binding). Convertirlos en
  raíz los mantiene intactos.
- **Los SDKs de IA** (`Anthropic`, `OpenAI`, `System.ClientModel`, `Google.GenAI`, `Microsoft.Extensions.AI.*`):
  añadidos con la función de proveedores (commit `2d3a5f9`, 05/12/2026: "The SDKs are kept whole in the trimmed
  executable"). Algunos se declaran recortables, así que `partial` los recortaría; pero serializan sus peticiones
  HTTP por reflexión, y un tipo de petición recortado solo fallaría cuando se enviara la reunión de un usuario.

> ⚠️ **Cuidado.** Añadir un paquete NuGet que usa reflexión y **está marcado como recortable** es la forma clásica
> de romper un build recortado: las pruebas pasan (las pruebas nunca se recortan) y el exe publicado falla.
> Después de añadir un paquete así, publica, ejecuta la función desde el `earshot.exe` publicado y convierte el
> ensamblado en raíz si hace falta.

### Por qué la app no se recorta

WPF no admite trimming en absoluto (depende de XAML, que carga tipos por nombre). El proyecto de la app no tiene
líneas de trimming; el comentario lo dice: "WPF does not support trimming, so this one is not trimmed."

---

## 4. ReadyToRun: precompilar para arrancar más rápido

### El coste de arranque del JIT

Normalmente, cada método se compila de IL a código máquina **la primera vez que se llama** (el JIT). Un comando
como `earshot status` toca miles de métodos (configuración, tablas de Spectre, listado de archivos) una vez cada
uno, así que la mayor parte de su tiempo se va en compilar, no en ejecutar.

### Qué hace ReadyToRun

**ReadyToRun (R2R)** compila el IL a código máquina **en el momento de publicar** y guarda ese código dentro de la
misma DLL, junto al IL. En tiempo de ejecución, el runtime usa el código precompilado cuando puede y conserva el
IL para el resto (instanciaciones genéricas que no pudo prever, código que necesita reoptimización: el
[compilador por niveles](../08-concepts/il-jit-and-ahead-of-time.md) todavía puede recompilar los métodos
calientes). El archivo crece (IL + código máquina) y el arranque se acelera.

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

Vale la pena estudiar tres hechos de ese comentario:

1. **Medido, no supuesto:** `earshot status` pasó de 465 ms a 114 ms (commit `8bab678`, 05/12/2026, "so a command
   starts about four times faster").
2. **El trimming y R2R interactúan.** Los ensamblados de .NET que distribuye Microsoft *ya* son ReadyToRun. El
   trimming los reescribe (elimina miembros), y un ensamblado reescrito pierde su código precompilado. Así que el
   build recortado pero sin R2R arrancaba más lento de lo que cabría esperar; `PublishReadyToRun` los recompila, y
   además compila los ensamblados propios de Earshot y los de Spectre, que nunca tuvieron código precompilado.
3. **Qué se excluye y por qué.** `PublishReadyToRunExclude` deja los seis ensamblados de los SDKs de IA solo como
   IL. Añadirían unos 46 MB, y solo se ejecutan cuando los detalles de una reunión se envían a un proveedor por
   API, unos segundos después de una reunión, cuando unos cientos de milisegundos de JIT no importan.

La app (`earshot-app.exe`) **no** es ReadyToRun: su proyecto no tiene esa línea.

### Por dentro: cómo es una DLL ReadyToRun

Una DLL ReadyToRun sigue siendo un ensamblado .NET normal: mismos metadatos, mismo IL. Añade una sección de código
nativo y una tabla "método X → código nativo en el desplazamiento Y", además de *fixups* (lugares que el runtime
parchea al cargar, porque el código precompilado no puede saber dónde se cargarán otros ensamblados). Si algo no
coincide (otra versión de una dependencia, una característica de CPU que falta), el runtime descarta el código
precompilado de ese método y compila el IL con el JIT. Por eso R2R siempre es seguro: en el peor caso, vuelves a
la velocidad del JIT. Puedes desactivarlo en tiempo de ejecución con la variable de entorno `DOTNET_ReadyToRun=0`
para medir la diferencia (consulta la [página de concepto](../08-concepts/il-jit-and-ahead-of-time.md)).

---

## 5. ¿Por qué no Native AOT?

**Native AOT** va hasta el final: sin IL, sin JIT, sin carpeta de runtime: todo el programa (y las partes de .NET
que usa) compilado a un único ejecutable nativo. Arranque en decenas de milisegundos, archivos más pequeños. Sería
ideal para una herramienta de línea de comandos. Aquí no es posible, como dice el comentario del proyecto:

> Native AOT is not possible: the tray icon is Windows Forms, and the app is WPF, neither of which supports it.

Native AOT exige que todo el programa sea recortable **sin** reflexión que el compilador no pueda ver, y tanto
Windows Forms como WPF suspenden esa prueba. Earshot además depende de bibliotecas que usan reflexión (el binding
de Spectre.Console.Cli, JSON basado en reflexión). R2R + trimming parcial es el mejor compromiso disponible.

| | Solo JIT | ReadyToRun | Native AOT |
|---|---|---|---|
| Cuándo el IL se convierte en código máquina | En tiempo de ejecución | Al publicar (la mayor parte) + en tiempo de ejecución (el resto) | Al publicar (todo) |
| El IL sigue en el archivo | Sí | Sí | No |
| Reflexión, WinForms, WPF | Sí | Sí | No / no / no |
| Arranque de `earshot status` | ~465 ms | ~114 ms | (no es posible) |

---

## 6. Ajustes compartidos: `Directory.Build.props`

MSBuild importa automáticamente un archivo llamado `Directory.Build.props` que encuentre en la carpeta del
proyecto o en cualquier carpeta superior. El de Earshot está en la raíz del repositorio, así que **todos** los
proyectos (los tres de `src/` y los dos de `tests/`) reciben estos ajustes antes de leer su propio `.csproj`.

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

| Propiedad | Significado | Por qué la define Earshot |
|---|---|---|
| `TargetFramework=net11.0-windows` | Compilar contra .NET 11 con las APIs exclusivas de Windows (registro, Windows Forms, WPF) disponibles | Earshot es solo para Windows: captura WASAPI y detección del micrófono basada en el registro |
| `RuntimeIdentifier=win-x64` (salvo que se indique otro) | Compilar para Windows x64 | Single-file, autocontenido y R2R necesitan un RID; además hace que `dotnet build` copie las bibliotecas nativas correctas |
| `LangVersion=latest` | La versión más reciente del lenguaje C# que conoce el SDK | El código usa funciones recientes (constructores primarios, expresiones de colección `[...]`, el tipo `Lock`) |
| `Nullable=enable` | Tipos de referencia anulables: el compilador avisa cuando se usa un valor que puede ser null | Con la línea siguiente, una advertencia de null es un error de build |
| `ImplicitUsings=enable` | Añade `using` globales para los espacios de nombres habituales (`System`, `System.IO`, `System.Linq`, ...) | Menos código repetitivo. WPF y Windows Forms cambian esa lista; consulta las secciones de `.csproj` más abajo |
| `TreatWarningsAsErrors=true` | Cualquier advertencia del compilador hace fallar el build | Las advertencias nunca se dejan acumular. [CONTRIBUTING.md](../../../../CONTRIBUTING.md): "Warnings are errors" |
| `InvariantGlobalization=false` | Conservar los datos culturales reales (ICU/NLS) | Earshot compara texto sin tildes, da formato a fechas y números y habla tres idiomas; el modo invariante lo rompería. Se declara explícitamente para que nadie lo active por tamaño |
| `Deterministic=true` | Mismas fuentes + mismas entradas → salida idéntica byte a byte | Builds reproducibles: puedes comprobar que una release se compiló a partir del código que dice (es el valor por defecto en los SDKs modernos; aquí se declara a propósito) |
| `DebugType=embedded` | Pone el PDB (símbolos de depuración) **dentro** de cada DLL | Los stack traces del log ([`Log.Exception`](../../../../src/Earshot.Core/Diagnostics/Log.cs)) tienen nombres de archivo y números de línea, sin archivos `.pdb` que distribuir junto a un exe single-file |
| `Authors`, `Product`, `Copyright` | Se escriben en el recurso de versión de cada archivo | Lo que Windows muestra en *Propiedades → Detalles* |
| `PackageLicenseExpression=MIT-0` | Metadatos de licencia | La licencia (MIT No Attribution); el commit `2c62b4c` cambió la licencia del proyecto |
| `Version=0.1.0` | Versión por defecto | Un build local dice `0.1.0`. Las releases la sobrescriben con `-p:Version=<tag>` (consulta [CI y release](../05-operations/02-ci-and-release.md)) |
| `IncludeSourceRevisionInInformationalVersion=false` | No añadir `+<git commit>` a la versión informativa | `earshot --version` debe imprimir exactamente `0.1.36`, que el workflow de release compara con la tag. [`AppInfo`](../../../../src/Earshot.Core/AppInfo.cs) también corta todo lo que vaya después de `+`, como segunda protección |
| `ContinuousIntegrationBuild=true` en GitHub Actions | Le dice al compilador que es un build oficial: las rutas de código fuente de los PDB se normalizan | Ninguna ruta `D:\a\earshot\...` de la máquina de build en la release |
| `PathMap=<repo>=/_/` en los demás casos | Reemplaza la carpeta del repositorio por `/_/` en las rutas que el compilador incrusta | Un build local tampoco filtra `C:\Users\<your name>\...` a los binarios ni a los stack traces. El comentario: "no local folder names in releases" |

> 💡 **Analogía.** `Directory.Build.props` son las normas de la casa colgadas en la entrada: todas las
> habitaciones (proyectos) las siguen, y una habitación puede añadir sus propias normas en su puerta (el
> `.csproj`).

---

## 7. La línea de comandos: `Earshot.Cli.csproj`, línea a línea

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

- `OutputType=Exe`: un programa de **consola**. Aun así no muestra ninguna ventana de consola en modo de segundo
  plano, porque el grabador en segundo plano se inicia oculto (consulta
  [CLI: segundo plano e icono junto al reloj](../03-modules/cli-background-and-tray.md)).
- `AssemblyName=earshot`: el archivo es `earshot.exe` (el proyecto es `Earshot.Cli`). La autoactualización
  depende de ese nombre: [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) solo actualiza
  un proceso cuyo nombre de archivo es `earshot`.
- `ApplicationIcon`: el icono del Explorador y de la barra de tareas; el código del icono junto al reloj también
  lo extrae del exe en ejecución.
- `UseWindowsForms=true`: referencia Windows Forms, para el icono junto al reloj (`NotifyIcon`) y el bucle de
  mensajes del atajo de captura de pantalla. También añade `using` globales para `System.Windows.Forms` y
  `System.Drawing`, que se quitan más abajo.
- `EarshotCuda`: una propiedad personalizada, `false` salvo que pases `-p:EarshotCuda=true`. Se usa más abajo para
  añadir el paquete del runtime de CUDA. Las releases normales **no** incluyen CUDA: `earshot gpu install` lo
  descarga bajo demanda (el README: "usually unnecessary").

```xml
  <PropertyGroup>
    <PublishSingleFile>true</PublishSingleFile>
    <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
    <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
    <NoWarn>$(NoWarn);NETSDK1244</NoWarn>
  </PropertyGroup>
```

Se explica en la [sección 2](#2-paquetes-single-file). Fíjate en que `PublishSingleFile` solo importa para
`dotnet publish`; `dotnet build` y `dotnet run` producen una carpeta normal con `earshot.exe` + `earshot.dll`.

Los bloques de trimming y ReadyToRun se explican en las secciones [3](#3-trimming-eliminar-el-código-que-nadie-llama) y
[4](#4-readytorun-precompilar-para-arrancar-más-rápido).

### El target personalizado que descarta las nativas ajenas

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

Como las nativas de Whisper.net son *contenido*, el filtrado normal del SDK por RID no se les aplica: una
publicación win-x64 incluiría también los builds de Linux, macOS, x86 y ARM64. Este target lo arregla.

Cómo funciona, paso a paso:

1. **Cuándo.** `AfterTargets="ComputeResolvedFilesToPublishList"`: el SDK acaba de calcular la lista de elementos
   `ResolvedFileToPublish`, un elemento por cada archivo que se publicará (y, aquí, se empaquetará). Cada elemento
   tiene el metadato `RelativePath`, su ruta dentro de la salida (por ejemplo
   `runtimes/vulkan/linux-x64/libwhisper.so`, una entrada real del paquete Vulkan).
2. **Seleccionar.** `_EarshotForeignNative` toma cada elemento cuyo `RelativePath`, con `\` convertido en `/`:
   - empieza por `runtimes/`, **y**
   - **no** contiene `/win-x64/`.

   `%(ResolvedFileToPublish.RelativePath)` es **batching** de MSBuild: la condición se evalúa una vez por elemento.
   `$([System.String]::Copy(...))` es una *función de propiedad* de MSBuild (una forma de llamar a métodos de
   cadenas de .NET dentro de una condición; `Copy` solo convierte el valor del metadato en un objeto string para
   poder encadenar `.Replace`, `.StartsWith` y `.Contains`).
3. **Quitar.** `ResolvedFileToPublish Remove=...` los saca de la lista, así que ni se copian ni se empaquetan.

Efecto: el commit `eefaf67` (02/12/2026) registra 103.6 MB → 83.7 MB para el ejecutable, entonces sin recortar
("Publishing no longer bundles the Whisper natives for Linux, x86 and ARM64 (the Linux Vulkan library alone was
59 MB)").

> ⚠️ **Cuidado.** La regla es genérica: *cualquier* paquete que ponga archivos bajo
> `runtimes/<something-not-win-x64>/` los pierde. Es lo que quieres para esta app, pero si un paquete futuro
> necesita, por ejemplo, `runtimes/win/lib/...` (sin `x64` en la ruta), el target también lo quitaría. Si de
> repente a una publicación le falta una DLL, revisa primero este target.

### El resto del archivo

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

- **`EmbeddedResource` con `LogicalName`:** el archivo de la skill del agente de `skills/analyze-meeting/SKILL.md`
  se compila *dentro* de `earshot.dll` con un nombre de recurso fijo. `earshot skill install` lo vuelve a leer con
  `GetManifestResourceStream("Earshot.Skills.analyze-meeting.SKILL.md")` y lo escribe en las carpetas de los
  agentes ([Skill del agente](../03-modules/agent-skill.md)). Una prueba comprueba que la copia del repositorio y
  la copia incrustada son idénticas (`SkillInstallTests.Repository_copy_matches_the_embedded_skill`).
- **`InternalsVisibleTo Include="Earshot.Tests"`:** un elemento de MSBuild que genera
  `[assembly: InternalsVisibleTo("Earshot.Tests")]`, para que las pruebas puedan llamar a miembros `internal`.
- **`Using Remove`:** `UseWindowsForms` añade `using` globales para `System.Windows.Forms` y `System.Drawing`.
  Ambos tienen tipos cuyos nombres chocan con los de Spectre.Console (`Color`, `Table`, `Panel`...). Quitarlos
  significa que un archivo que necesite Windows Forms lo dice con su propio `using`.
- **Paquetes sin versión:** las versiones vienen de `Directory.Packages.props` (siguiente sección).
- **Los runtimes de Whisper se referencian aquí, no en Core.** Core solo referencia `Whisper.net` (administrado).
  Los backends nativos son una decisión de la *aplicación*: solo `earshot.exe` transcribe, así que solo él lleva
  `Whisper.net.Runtime` (CPU) y `Whisper.net.Runtime.Vulkan` (cualquier GPU). La app, que nunca transcribe, queda
  libre de ellos. CUDA depende de `EarshotCuda`.

---

## 8. La app: `Earshot.App.csproj`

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

| Línea | Significado |
|---|---|
| `OutputType=WinExe` | Un programa con interfaz gráfica: Windows no le abre una ventana de consola |
| `UseWPF=true` | Referencia WPF y compila XAML ([WPF y MVVM](08-wpf-and-mvvm.md)) |
| `AssemblyName=earshot-app` | El archivo es `earshot-app.exe`; [`Executables`](../../../../src/Earshot.Core/Platform/Executables.cs) lo encuentra junto a `earshot.exe` por este nombre |
| `ApplicationIcon` | Reutiliza el archivo de icono de la CLI |
| `ApplicationManifest=app.manifest` | Un manifiesto de Windows: `asInvoker` (nunca pide derechos de administrador), compatibilidad con Windows 10+ y **conciencia de DPI por monitor v2** (texto nítido en pantallas de alto DPI y al moverse entre monitores) |
| `Resource Include=... Link="Assets\logo.png"` | Incrusta el PNG como **recurso de WPF**, accesible como `pack://application:,,,/Assets/logo.png`. `Link` le da una ruta dentro del proyecto sin copiar el archivo |
| `Using Include="System.IO"` / `System.Net.Http` | El SDK de WPF **quita** estos dos de los `using` implícitos (sus nombres chocan con tipos de WPF, p. ej. `System.IO.Path` frente a `System.Windows.Shapes.Path`); la app los vuelve a añadir |

Sin trimming (WPF), sin ReadyToRun, sin target de nativas ajenas (la app no tiene paquetes de runtime de Whisper;
las nativas que sí lleva, como las de sherpa-onnx, llegan como runtime assets normales específicos del RID).

---

## 9. La biblioteca y las pruebas

[`Earshot.Core.csproj`](../../../../src/Earshot.Core/Earshot.Core.csproj) es el archivo más corto: un
`OutputType` por defecto (biblioteca), los paquetes que usa (`Whisper.net`, `NAudio.Core`, `NAudio.Wasapi`,
`org.k2fsa.sherpa.onnx`, los SDKs de IA) e `InternalsVisibleTo Earshot.Tests`. No tiene referencias de interfaz,
por norma: "Keep `Earshot.Core` free of UI code" ([CONTRIBUTING.md](../../../../CONTRIBUTING.md)).

Los proyectos de pruebas se explican en [Pruebas](../04-tests/01-tests.md). Aquí importan dos detalles de build:

- `Earshot.Tests` referencia `Earshot.Cli` (un proyecto `Exe`). Por eso, compilar las pruebas copia `earshot.exe`
  junto a ellas, y así es como `CliRunner` puede ejecutar la línea de comandos **real** en las pruebas.
- `Earshot.App.Tests` compila `TempDirectory.cs` del otro proyecto de pruebas con
  `<Compile Include="..\Earshot.Tests\Support\TempDirectory.cs" Link="Support\TempDirectory.cs" />`: un archivo
  compartido por dos proyectos sin un tercer proyecto de "utilidades de pruebas".

---

## 10. Gestión central de paquetes: `Directory.Packages.props`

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

Con la **gestión central de paquetes (CPM)**, un proyecto dice *qué* paquete usa (`<PackageReference
Include="Whisper.net" />`, sin versión) y este único archivo dice *qué versión*. Ventajas:

- Los tres proyectos y los dos proyectos de pruebas nunca pueden usar dos versiones distintas del mismo paquete.
- Actualizar es un cambio de una línea, revisado en un solo lugar.
- Las pruebas pueden leer las versiones: `AccuracyAndGpuTests.Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with`
  abre `Directory.Packages.props` con una expresión regular y comprueba que el runtime de CUDA que descarga
  `earshot gpu install` es el build de la **misma** versión de Whisper.net (`1.9.1`). Un desajuste cargaría una
  biblioteca nativa compilada para otra versión del envoltorio.

Los paquetes, agrupados como en el archivo:

| Grupo | Paquetes | Usados por |
|---|---|---|
| Consola | `Spectre.Console`, `Spectre.Console.Cli`, `Spectre.Console.Testing` | Cli; Testing en Earshot.Tests |
| Voz | `Whisper.net`, `Whisper.net.Runtime`, `.Vulkan`, `.Cuda` | Core (administrado), Cli (nativas) |
| Audio | `NAudio.Wasapi`, `NAudio.Core` | Core |
| Diarización | `org.k2fsa.sherpa.onnx` | Core |
| Proveedores de IA | `Microsoft.Extensions.AI.Abstractions`, `Anthropic`, `Microsoft.Extensions.AI.OpenAI`, `Google.GenAI` | Core |
| App | `MahApps.Metro`, `MahApps.Metro.IconPacks.Material`, `CommunityToolkit.Mvvm` | App |
| Pruebas | `coverlet.collector`, `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` | Ambos proyectos de pruebas |

---

## 11. El archivo de solución: `Earshot.slnx`

`.slnx` es el formato XML de solución (el sucesor del antiguo formato de texto `.sln`). Lista los proyectos en las
carpetas de solución `/src/` y `/tests/`, y una carpeta `/Solution Items/` con `Directory.Build.props`,
`Directory.Packages.props`, `.editorconfig` y `.gitignore` para que aparezcan en Visual Studio. Todos los comandos
de CI lo usan como destino: `dotnet restore Earshot.slnx`, `dotnet build Earshot.slnx`, `dotnet test Earshot.slnx`.
Las pruebas también lo usan como punto de referencia: suben desde su carpeta de salida hasta encontrar
`Earshot.slnx`, para localizar la raíz del repositorio (para `config.example.json`, `Directory.Packages.props`, los
archivos XAML...).

---

## 12. Los tres interruptores de build

| Interruptor | Por defecto | Efecto | Cuándo usarlo |
|---|---|---|---|
| `-p:EarshotTrim=false` | trimming activado | Publica sin trimming (~84 MB antes de R2R y de los SDKs de IA, según el comentario del proyecto) | Algo funciona en `dotnet run` pero no en el exe publicado: si el build sin recortar funciona, el trimming eliminó algo |
| `-p:EarshotReadyToRun=false` | R2R activado | Sin código precompilado: más pequeño (~61 MB según el comentario), arranque más lento | Comparar el arranque, o descartar R2R al depurar |
| `-p:EarshotCuda=true` | desactivado | Añade `Whisper.net.Runtime.Cuda` al paquete | Una máquina sin internet que tenga que funcionar con CUDA. Requiere el CUDA Toolkit en la máquina de destino; normalmente `earshot gpu install` es la mejor opción |

Los tres son propiedades normales de MSBuild. `-p:Name=value` en la línea de comandos define una *propiedad
global*, que gana sobre el valor del propio proyecto; las condiciones `!= 'false'` / `== 'true'` la leen.

---

## Por dentro: qué ocurre la primera vez que arranca `earshot.exe`

```mermaid
sequenceDiagram
    participant U as Usuario
    participant H as apphost (earshot.exe)
    participant D as %TEMP%\.net\earshot\<id>
    participant R as Runtime de .NET
    participant W as Cargador de Whisper.net
    U->>H: doble clic / "earshot status"
    H->>D: ¿existe la carpeta de extracción de este paquete?
    alt primer arranque de esta versión
        H->>D: descomprimir y escribir cada archivo empaquetado
    end
    H->>R: arrancar el runtime desde los archivos extraídos
    R->>R: cargar earshot.dll (código ReadyToRun, IL para el resto)
    Note over R: se ejecuta Program.Main
    R->>W: primera transcripción: cargar whisper.dll
    W->>D: sondear runtimes/cuda/win-x64, runtimes/vulkan/win-x64, runtimes/win-x64
```

Consecuencias que puedes observar:

- La primerísima ejecución de una nueva versión es más lenta (extracción). Las siguientes son rápidas.
- Una actualización reemplaza `earshot.exe`; el nuevo paquete tiene una identidad nueva, así que se extrae en una
  carpeta nueva. Earshot no elimina las carpetas de extracción antiguas.
- Si la carpeta temporal se limpia mientras Earshot no se está ejecutando, el siguiente arranque simplemente
  vuelve a extraer.

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Publicas sin `--self-contained` | Estás fuera de lo que el repositorio hace siempre (todos los comandos documentados y de CI lo pasan). El trimming y la compresión single-file solo se admiten en apps autocontenidas, así que espera que el SDK se niegue o que produzca algo que la release nunca distribuye. Pásalo siempre |
| Un paquete nuevo usa reflexión y es recortable | Las pruebas pasan y el exe publicado falla en tiempo de ejecución. Conviértelo en raíz con `TrimmerRootAssembly`, o prueba con `-p:EarshotTrim=false` para confirmarlo |
| Añades un paquete con nativas bajo `runtimes/<os-arch>/` | Solo se publican las de `win-x64` (por la selección de RID o por `EarshotDropForeignNatives`) |
| Un runtime (CUDA, Vulkan) no se carga en la máquina de un usuario | Whisper.net prueba el siguiente de `Model.Runtimes`; `WhisperTranscriber.ConfigureRuntime` siempre añade la CPU al final. `EARSHOT_LOG_LEVEL=Debug` registra por qué se saltó uno |
| Aparece una advertencia del compilador | El build falla (`TreatWarningsAsErrors`). Corrígela; no la suprimas sin un comentario |
| Compilas en local y miras un stack trace | Las rutas muestran `/_/src/...` en lugar de tu carpeta (`PathMap`) |

---

## Autoevaluación

1. ¿Por qué `earshot.exe` necesita `IncludeAllContentForSelfExtract` y no solo `IncludeNativeLibrariesForSelfExtract`?
   <details><summary>Respuesta</summary>Las bibliotecas nativas de Whisper.net llegan como archivos de contenido bajo <code>runtimes/</code>, y su cargador sondea esas carpetas en disco. "Solo nativas" dejaría el contenido dentro del paquete, así que se extrae todo.</details>
2. ¿Qué recorta `TrimMode=partial` y qué conserva?
   <details><summary>Respuesta</summary>Recorta solo los ensamblados marcados como recortables (esencialmente los del propio .NET). Earshot, Spectre, NAudio, Whisper.net y sherpa-onnx se quedan enteros. Windows Forms y los SDKs de IA se conservan enteros gracias a <code>TrimmerRootAssembly</code>.</details>
3. ¿Por qué los SDKs de IA son a la vez raíces para el trimming *y* excluidos de ReadyToRun?
   <details><summary>Respuesta</summary>Son raíces porque serializan las peticiones por reflexión (el trimming podría romperlos). Se excluyen de R2R porque precompilarlos añadiría unos 46 MB por un código que solo se ejecuta segundos después de una reunión, cuando el tiempo de JIT no importa.</details>
4. ¿Por qué el trimming hizo más valioso a ReadyToRun?
   <details><summary>Respuesta</summary>El trimming reescribe los ensamblados del propio .NET y los reescritos pierden el código precompilado que distribuye Microsoft; R2R lo vuelve a poner (y añade el de Earshot).</details>
5. ¿Qué se rompería si se quitara `IncludeSourceRevisionInInformationalVersion`?
   <details><summary>Respuesta</summary>La versión informativa pasaría a ser <code>0.1.36+&lt;commit&gt;</code>. <code>AppInfo</code> corta en <code>+</code>, así que <code>--version</code> seguiría imprimiendo <code>0.1.36</code>; la propiedad es la primera protección y <code>AppInfo</code> la segunda. El workflow de release compara <code>--version</code> con la tag.</details>
6. ¿Por qué Native AOT no es una opción?
   <details><summary>Respuesta</summary>Exige código totalmente recortable sin reflexión invisible; el icono junto al reloj usa Windows Forms y la app usa WPF, y ninguno de los dos lo admite.</details>
7. ¿Qué elimina `EarshotDropForeignNatives` y cuándo se ejecuta?
   <details><summary>Respuesta</summary>Todo archivo a publicar cuya ruta relativa empiece por <code>runtimes/</code> y no contenga <code>/win-x64/</code>. Se ejecuta justo después de <code>ComputeResolvedFilesToPublishList</code>.</details>

📚 Para profundizar:
[Implementación single-file](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview) ·
[Opciones de trimming](https://learn.microsoft.com/dotnet/core/deploying/trimming/trimming-options) ·
[ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run) ·
[Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) ·
[Gestión central de paquetes](https://learn.microsoft.com/nuget/consume-packages/central-package-management) ·
[Personalizar el build (Directory.Build.props)](https://learn.microsoft.com/visualstudio/msbuild/customize-by-directory) ·
[Funciones de propiedad de MSBuild](https://learn.microsoft.com/visualstudio/msbuild/property-functions)
