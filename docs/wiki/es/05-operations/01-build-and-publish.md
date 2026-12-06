# Compilar y publicar

[← Pruebas](../04-tests/01-tests.md) · [Inicio](../README.md) · Siguiente: [CI y release →](02-ci-and-release.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Desde cero:** [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md) explica *por qué* los archivos
> de build están escritos como están (self-contained, single-file, trimming, ReadyToRun). Esta página es la parte
> práctica: los comandos, qué produce cada uno y cómo ejecutar Earshot desde el código fuente sin molestar a una copia
> instalada.

| Pieza | Papel |
|---|---|
| [`Earshot.slnx`](../../../../Earshot.slnx) | La solución a la que apuntan todos los comandos |
| [`Directory.Build.props`](../../../../Directory.Build.props), [`Directory.Packages.props`](../../../../Directory.Packages.props) | Ajustes de build compartidos y versiones de los paquetes |
| [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj), [`src/Earshot.App/Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | Los dos ejecutables |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Genera `earshot-setup.exe` a partir de los dos archivos publicados ([Instalador](03-installer.md)) |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md), README "Building from source" | La versión corta oficial de esta página |
| [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Dónde viven los datos, y cómo `EARSHOT_HOME` los mueve todos |

---

## Lo que necesitas

- **Windows 10 u 11, x64.** El código usa WASAPI, el registro, Windows Forms y WPF; el target framework es
  `net11.0-windows` y el runtime identifier `win-x64`.
- **El SDK de .NET 11.** Nada más: no hace falta ninguna workload de Visual Studio (WPF y Windows Forms vienen con los
  packs del Windows SDK que el SDK de .NET descarga en el restore).
- Solo para el instalador: **NSIS 3** (`makensis`). `build.ps1` lo instala con Chocolatey si no lo encuentra.
- No hace falta: una GPU, el CUDA Toolkit (salvo que compiles con `-p:EarshotCuda=true`), un micrófono (para las
  pruebas).

No hay `global.json`: se usa el SDK instalado más reciente que pueda compilar `net11.0-windows`.

---

## Compilar y probar

```powershell
git clone https://github.com/altair-sossai/earshot.git
cd earshot
dotnet build            # Debug build of the solution (the folder has one .slnx)
dotnet test             # both test projects (see Tests)
```

`dotnet build` en la raíz del repositorio encuentra `Earshot.slnx` y compila los cinco proyectos. Como
`Directory.Build.props` define `RuntimeIdentifier=win-x64`, las salidas van a carpetas por RID:

```
src/Earshot.Cli/bin/Debug/net11.0-windows/win-x64/
├── earshot.exe                 ← apphost: un pequeño lanzador nativo
├── earshot.dll                 ← el programa (IL)
├── earshot.runtimeconfig.json  ← qué runtime de .NET usar (framework-dependent)
├── Earshot.Core.dll, Spectre.Console.dll, NAudio.*.dll, Whisper.net.dll, ...
├── onnxruntime.dll, sherpa-onnx-c-api.dll   ← nativos de la diarización (assets de runtime normales por RID, aplanados)
└── runtimes/
    ├── win-x64/whisper.dll, ggml-*.dll          ← backend de Whisper para CPU
    ├── vulkan/win-x64/...                       ← backend de Whisper con Vulkan
    └── win-x86/..., win-arm64/..., vulkan/linux-x64/...   ← otras plataformas: un build las conserva, publish las descarta
```

Esta es una estructura **framework-dependent**: se ejecuta sobre el runtime de .NET 11 que vino con tu SDK. Es lo que
usa `dotnet run`.

Las advertencias son errores (`TreatWarningsAsErrors`): una nueva advertencia de nullable o de un analizador hace
fallar el build. Corrígela en lugar de suprimirla.

---

## Ejecutar desde el código fuente sin tocar tu Earshot instalado

Si Earshot está instalado y grabando en la misma máquina, una copia de desarrollo iniciada sin cuidado compartiría su
configuración, su carpeta de grabaciones, su lock (`Local\Earshot.Run`) y su `earshot stop`. Dale a la copia de
desarrollo **su propio home**:

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
dotnet run --project src/Earshot.Cli -- status
dotnet run --project src/Earshot.Cli -- run --foreground
```

`--` separa las opciones propias de `dotnet run` de los argumentos de Earshot.

Lo que cambia `EARSHOT_HOME` (según [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)):

| Elemento | Sin `EARSHOT_HOME` | Con `EARSHOT_HOME=X` |
|---|---|---|
| Configuración (`ConfigDir`) | `%APPDATA%\Earshot\config.json` | `X\config.json` |
| Modelos, logs, grabaciones, estado, voces (`LocalDir`) | `%LOCALAPPDATA%\Earshot\...` | `X\...` |
| Carpeta de transcripciones por defecto | `Documents\Earshot\Transcripts` | `X\transcripts` |
| Objetos del kernel (lock y eventos de stop, pause, retry, skip) | `Local\Earshot.Run`, ... | `Local\Earshot.Run.<8 bytes del SHA-256 de X>` |
| Entradas de la bóveda de claves de API | `Earshot/<provider>` | `Earshot.<hash>/<provider>` |
| Valor del registro de inicio con Windows | `Earshot` | `Earshot.<hash>` (commit `ffd3ac5`) |

```csharp
internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

La carpeta se normaliza (ruta completa, sin separador final, en mayúsculas) antes de calcular el hash, así que
`C:\dev\home` y `c:\DEV\home\` dan los mismos nombres: la misma copia de desarrollo siempre encuentra su propio lock.

> ⚠️ **Cuidado.** `EARSHOT_HOME` debe definirse en la **misma terminal** antes de cada `dotnet run`. Una terminal
> nueva sin ella habla con el Earshot instalado. `EARSHOT_CONFIG` (un `config.json` específico) **no** separa los
> locks; usa `EARSHOT_HOME` para aislar.

> 🧪 **Pruébalo.** Con la variable definida, ejecuta `dotnet run --project src/Earshot.Cli -- status`. El panel
> muestra `Config (defaults, not saved yet)` y `Transcripts ...\earshot-dev\transcripts`: la prueba de que no está
> leyendo tu configuración real.

Un build desde el código fuente **no puede actualizarse solo**:
[`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) solo actualiza un proceso cuyo archivo es
`earshot.exe` *sin* un `earshot.dll` al lado (un build single-file).
`UpdateServiceTests.Running_from_source_cannot_self_update` lo comprueba.

Para probar la aplicación desde el código fuente, ejecútala **después** de compilar el CLI, para que encuentre
`earshot.exe`:

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
dotnet run --project src/Earshot.App
```

La aplicación busca `earshot.exe` junto a su propio archivo
([`Executables.FindCli`](../../../../src/Earshot.Core/Platform/Executables.cs)). En un build desde el código fuente
los dos viven en carpetas `bin` distintas, así que indica a la aplicación dónde está el CLI con la variable creada para
eso, `EARSHOT_CLI` ("Sobrescribe dónde busca la aplicación earshot.exe (builds de desarrollo, pruebas)"):

```powershell
dotnet build
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
$env:EARSHOT_CLI  = "$PWD\src\Earshot.Cli\bin\Debug\net11.0-windows\win-x64\earshot.exe"
dotnet run --project src/Earshot.App
```

O publica los dos en una misma carpeta (abajo) y ejecútalos desde ahí.

---

## Publicar los dos ejecutables

```powershell
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish       # single earshot.exe
dotnet publish src/Earshot.App -c Release -r win-x64 --self-contained -o publish-app   # earshot-app.exe
```

| Opción | Significado |
|---|---|
| `-c Release` | Build optimizado; los grupos de trimming y ReadyToRun se aplican al publish |
| `-r win-x64` | Runtime identifier (ya es el valor por defecto de `Directory.Build.props`; se indica por claridad) |
| `--self-contained` | Incluye el runtime de .NET. Obligatorio: el trimming y la compresión single-file lo necesitan, y la autoactualización solo funciona en un build single-file |
| `-o publish` | Carpeta de salida |
| `-p:Version=1.2.3` | Opcional: la versión que se escribe en los archivos (las releases pasan el tag) |

Lo que obtienes:

| Archivo | Contenido | Tamaño |
|---|---|---|
| `publish/earshot.exe` | Self-contained, single-file, comprimido, solo nativos win-x64, trimming parcial, ReadyToRun (excepto los SDKs de IA) | "about 80 MB in all" (README); el comentario del proyecto dice ~79 MB |
| `publish-app/earshot-app.exe` | Self-contained, single-file, comprimido, WPF; sin trimming, sin ReadyToRun | No está registrado en el repositorio |

La historia del tamaño de `earshot.exe`, según los comentarios del proyecto y los mensajes de commit:

```mermaid
flowchart LR
    A["103.6 MB<br/>nativos de todas las plataformas"] -->|"quitar nativos ajenos<br/>(eefaf67)"| B["83.7 MB"]
    B -->|"trimming parcial<br/>(5170d16)"| C["~56 MB"]
    C -->|"+ SDKs de proveedores de IA<br/>(2d3a5f9)"| D["~61 MB"]
    D -->|"+ ReadyToRun<br/>(8bab678)"| E["~79 MB"]
```

Los interruptores del build (detalles en [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md#12-los-tres-interruptores-de-build)):

```powershell
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotTrim=false        # untrimmed
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotReadyToRun=false  # no AOT code
dotnet publish src/Earshot.Cli -c Release -r win-x64 --self-contained -o publish -p:EarshotCuda=true         # bundle CUDA
```

### Ponlos uno al lado del otro

La aplicación maneja la línea de comandos: encuentra `earshot.exe` **en su propia carpeta**. Para un par que
funcione:

```powershell
Copy-Item publish-app/earshot-app.exe publish/
$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"
./publish/earshot-app.exe
```

> ⚠️ **Cuidado.** Un `earshot.exe` publicado **sí puede** actualizarse solo (es single-file). Si lo ejecutas con
> `Updates.AutoInstall` activado (el valor por defecto) y existe una release más nueva, puede reemplazarse a sí mismo
> por la release oficial. Para experimentos, ejecútalo con `EARSHOT_HOME` y ejecuta antes
> `./publish/earshot.exe config set Updates.AutoCheck false`.

### Comprobar lo que compilaste

```powershell
./publish/earshot.exe --version                       # the version (0.1.0 unless you passed -p:Version)
(Get-Item publish/earshot-app.exe).VersionInfo.ProductVersion
./publish/earshot.exe models list                     # the CI smoke test: starts, reads config, prints a table
Measure-Command { ./publish/earshot.exe --version }   # startup time (ReadyToRun on vs off)
```

Son las mismas comprobaciones que la [CI](02-ci-and-release.md) ejecuta en cada push.

---

## Generar el instalador

```powershell
./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version 0.1.0 -Out publish/earshot-setup.exe
```

| Parámetro | Obligatorio | Significado |
|---|---|---|
| `-Exe` | sí | El `earshot.exe` publicado |
| `-AppExe` | no | El `earshot-app.exe` publicado. Sin él, el instalador instala solo el CLI y los accesos directos lo abren |
| `-Version` | sí | La versión que muestra el instalador y que se escribe en *Aplicaciones instaladas* |
| `-Out` | sí | Dónde escribir `earshot-setup.exe` |
| `-Test` | no | Después de generarlo, instala en silencio en una carpeta temporal, lo comprueba y desinstala. **Toca el PATH de tu usuario, el menú Inicio y el registro de desinstalación** (y los restaura). La CI siempre lo hace |

El script imprime `Built <path> (<n> MB)`. Explicación línea por línea en [Instalador](03-installer.md).

> ⚠️ **Cuidado.** No uses `-Test` en una máquina donde Earshot está instalado con el instalador: el script detecta la
> clave `HKCU\...\Uninstall\Earshot` y se salta la prueba con una advertencia, pero lo más seguro es probar el
> instalador con un usuario limpio o en una VM.

---

## ¿Y si...?

| Situación | Causa / solución |
|---|---|
| `error NETSDK...` sobre self-contained o single-file | Olvidaste `--self-contained` |
| El exe publicado se cae pero `dotnet run` funciona | Trimming o single-file. Prueba `-p:EarshotTrim=false`; si así funciona, haz root del assembly que falta. Revisa el log en `%LOCALAPPDATA%\Earshot\logs` (o `EARSHOT_HOME\logs`) |
| `earshot --version` imprime `0.1.0` | Es lo esperado en builds locales; las releases pasan `-p:Version` |
| Una ejecución de desarrollo detuvo tu Earshot instalado | `EARSHOT_HOME` no estaba definida en esa terminal; entonces `earshot stop` apuntó al grabador real |
| `dotnet build` falla por una advertencia | `TreatWarningsAsErrors`; corrige la advertencia |
| La aplicación dice que no encuentra el grabador | `earshot.exe` no está en la misma carpeta que `earshot-app.exe`, y `EARSHOT_CLI` no está definida |
| `build.ps1` no encuentra `makensis` | Prueba en el `PATH`, luego en `Program Files (x86)\NSIS` y `Program Files\NSIS`, y luego instala NSIS con `choco` (necesita Chocolatey) |

---

## Autoevaluación

1. ¿Por qué `--self-contained` es obligatorio en los comandos de publish de Earshot?
   <details><summary>Respuesta</summary>Los usuarios no tienen .NET 11; el trimming y la compresión single-file requieren un publish self-contained; y la autoactualización solo funciona en el build single-file.</details>
2. ¿Qué tres cosas separa `EARSHOT_HOME` además de las carpetas?
   <details><summary>Respuesta</summary>Los nombres de los objetos del kernel (lock y eventos de control), el prefijo del Administrador de credenciales para las claves de API y el nombre del valor del registro de inicio con Windows.</details>
3. ¿Por qué un build ejecutado con `dotnet run` nunca puede reemplazarse a sí mismo por una release?
   <details><summary>Respuesta</summary><code>UpdateService</code> solo se autoactualiza cuando el archivo del proceso es <code>earshot.exe</code> y no hay un <code>earshot.dll</code> al lado; un build desde el código fuente tiene <code>earshot.dll</code>.</details>
4. ¿Cómo encuentra la aplicación al grabador, y qué significa eso para probar un par publicado?
   <details><summary>Respuesta</summary>Busca <code>earshot.exe</code> junto a su propio archivo, salvo que <code>EARSHOT_CLI</code> indique uno; pon los dos ejecutables en la misma carpeta (o define la variable en desarrollo).</details>
5. ¿Cómo pasó el tamaño de `earshot.exe` de 103.6 MB a unos 79 MB?
   <details><summary>Respuesta</summary>Quitando los nativos ajenos (hasta 83.7 MB), con trimming parcial (~56 MB), y luego sumando los SDKs de IA (~61 MB) y el código ReadyToRun (~79 MB).</details>

📚 Para profundizar:
[`dotnet publish`](https://learn.microsoft.com/dotnet/core/tools/dotnet-publish) ·
[`dotnet run`](https://learn.microsoft.com/dotnet/core/tools/dotnet-run) ·
[NSIS](https://nsis.sourceforge.io/Docs/)
