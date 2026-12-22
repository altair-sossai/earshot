# Variables de entorno

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** las variables de entorno son valores de texto con nombre (`NAME=value`) que lleva todo
> proceso; un proceso hijo recibe una copia de las de su padre al arrancar, lo que las convierte en una forma
> sencilla de configurar un programa desde fuera y de pasarle pequeños datos a un programa que lanzas.

## El problema que resuelve

Algunos ajustes no pueden vivir en el archivo de configuración porque deciden **qué** archivo de configuración usar,
o porque tienen que aplicarse antes de leer ningún archivo. Algunos datos tienen que viajar de un proceso a otro en
el momento en que arranca, sin un archivo, una pipe ni un argumento de línea de comandos que el usuario pudiera ver.
Y algunas rutas tienen que escribirse de forma que funcionen para cualquier usuario (`%USERPROFILE%\Documents`) en
lugar de la ruta absoluta de un equipo concreto.

Las variables de entorno resuelven las tres cosas:

1. **Configuración por fuera.** `EARSHOT_HOME=D:\sandbox` mueve todos los datos de Earshot, incluido el archivo de
   configuración; `EARSHOT_LOG_LEVEL=Debug` hace que el logger sea detallado antes de registrar nada.
2. **Mensajes de padre a hijo.** El grabador le dice a su copia invisible "eres el grabador en segundo plano"
   (`EARSHOT_BACKGROUND=1`); después de una reunión le da al script de un usuario la ruta de la transcripción
   (`EARSHOT_TRANSCRIPT`).
3. **Rutas portables.** `%LOCALAPPDATA%\Earshot\recordings` significa la carpeta correcta para quien lo ejecute.

## Analogía

> 💡 **Analogía.** Una mochila de notas etiquetadas que lleva cada proceso. Cuando un proceso arranca otro, el hijo
> recibe una fotocopia de la mochila del padre, y el padre puede añadir o quitar notas en la copia antes de
> entregarla. El hijo puede cambiar sus propias notas, pero eso nunca cambia la mochila del padre, ni las mochilas de
> los hijos ya arrancados.
>
> Dónde deja de funcionar: Windows también guarda mochilas "maestras" en el registro (para el usuario y para el
> equipo), que reciben los programas nuevos de primer nivel (arrancados por el Explorador). Cambiar una variable en
> un terminal solo cambia la mochila de ese terminal, no la copia maestra.

## Cómo funciona

### De dónde vienen las variables de un proceso

```mermaid
flowchart TB
    M["Variables del equipo<br/>HKLM\\...\\Session Manager\\Environment"] --> X
    U["Variables del usuario<br/>HKCU\\Environment"] --> X
    X["Entorno del Explorador (al iniciar sesión)"] --> T["Terminal (PowerShell)"]
    X --> R["Clave Run al iniciar sesión:<br/>earshot.exe run --background"]
    T -->|"$env:EARSHOT_HOME = ...<br/>(solo este terminal)"| C["earshot.exe arrancado desde el terminal"]
    R --> B["grabador oculto<br/>+ EARSHOT_BACKGROUND=1"]
    C --> B2["grabador oculto<br/>(hereda EARSHOT_HOME)"]
```

- Windows construye el entorno de cada usuario a partir de las variables del equipo y del usuario guardadas en el
  registro.
- `Explorer.exe` recibe ese entorno al iniciar sesión, y todo lo que arranca (menú Inicio, la clave Run, accesos
  directos del escritorio) lo hereda.
- Un terminal puede cambiar su propia copia: en PowerShell `$env:NAME = 'value'`, en `cmd.exe` `set NAME=value`.
  Los programas arrancados **desde ese terminal** lo heredan; nada más.
- `setx NAME value` (o *Configuración → Sistema → Información → Configuración avanzada del sistema → Variables de
  entorno*) escribe la copia del usuario en el registro. Solo la ven los programas que el Explorador arranque
  **después**; los terminales ya abiertos no.

### Herencia en .NET

`ProcessStartInfo.Environment` empieza como una copia de las variables del proceso actual. Añadir o quitar entradas
solo cambia lo que recibe el hijo:

```csharp
var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
info.Environment["EARSHOT_BACKGROUND"] = "1";   // the child gets it; we do not
Process.Start(info);
```

`Environment.SetEnvironmentVariable("NAME", "1")` cambia la copia de **este** proceso; los hijos arrancados después
la heredan. En Windows, los nombres de las variables de entorno no distinguen mayúsculas de minúsculas (`Path` y
`PATH` son la misma).

### Expansión de `%NAME%`

El texto de Windows a menudo contiene referencias `%NAME%`. `Environment.ExpandEnvironmentVariables(text)` sustituye
cada una por su valor; una variable desconocida se deja tal cual (`%NOPE%` sigue siendo `%NOPE%`). Earshot guarda el
texto *sin expandir* en `config.json` y solo lo expande cuando necesita la carpeta real, para que el mismo archivo
funcione en cualquier equipo y para cualquier usuario.

| Variable | Valor típico |
|---|---|
| `%USERPROFILE%` | `C:\Users\<name>` |
| `%APPDATA%` | `C:\Users\<name>\AppData\Roaming` (sigue al usuario en los perfiles móviles) |
| `%LOCALAPPDATA%` | `C:\Users\<name>\AppData\Local` (solo este equipo) |
| `%TEMP%` | `C:\Users\<name>\AppData\Local\Temp` |

## Dónde aparece en Earshot

### Variables que define un usuario (o un desarrollador)

| Variable | La lee | Efecto | Enlace |
|---|---|---|---|
| `EARSHOT_HOME` | `EarshotPaths` | Todos los datos en una carpeta: `config.json`, logs, modelos, grabaciones, `transcripts`; además, un sufijo por carpeta en los nombres de objetos del kernel, el prefijo de la caja fuerte de claves y la entrada de inicio, para que la copia se ejecute junto a la instalada. `earshot connect` escribe entonces en una carpeta de usuario simulada, `<home>\profile`, nunca en la configuración real de Claude y de Codex. El paso *Launch* del instalador y la opción *delete data* del desinstalador también la leen. | [Configuración](../03-modules/core-configuration.md#earshotpaths), [Plataforma](../03-modules/core-platform.md) |
| `EARSHOT_CONFIG` | `EarshotPaths.ConfigFile` | Solo la ruta del archivo de configuración; las demás carpetas no se mueven | [Configuración](../03-modules/core-configuration.md#earshotpaths) |
| `EARSHOT_LOG_LEVEL` | `Log.MinimumLevel` | `Debug`, `Info` (por defecto), `Warning`, `Error`, en mayúsculas o minúsculas | [Helpers compartidos](../03-modules/core-shared.md#log) |
| `EARSHOT_LANG` | el `Loc` de la app | `en`, `pt` o `es`: fuerza el idioma de la app (pruebas) | [Shell y servicios de la app](../03-modules/app-shell-and-services.md) |
| `EARSHOT_CLI` | `Executables.FindCli` | Hace que la app use un `earshot.exe` concreto (builds de desarrollo, pruebas) | [Plataforma](../03-modules/core-platform.md#executables) |
| `EARSHOT_STARTUP_NAME` | `StartupRegistration` | Cambia el nombre del valor Run de HKCU (pruebas) | [Plataforma](../03-modules/core-platform.md#startupregistration) |
| `EARSHOT_REPLAY` | `ReplayRecording.FromEnvironment` (desde `RunCommand`) | La carpeta de una reunión grabada (con su `session.json`) se reproduce otra vez como la reunión que se está grabando: una app falsa, `meeting-replay`, ocupa el micrófono desde 3 s después del arranque hasta que la reunión termina de sonar, y el "grabador" escribe sus pistas poco a poco (cada 500 ms). El motor real, la transcripción en vivo, la detección de tareas, la bandeja y la app funcionan sobre ella. **Se ignora si no está definida también `EARSHOT_HOME`**, así que nunca toca la instalación real. Una carpeta sin reunión grabada lanza `InvalidOperationException` ("No recorded meeting in …"). | [Detección de tareas](../03-modules/core-task-detection.md#probarlo) |
| `EARSHOT_REPLAY_SPEED` | ídem | Cuántas veces más rápido que el tiempo real se reproduce: un número invariante mayor que 0 y como mucho 20; cualquier otra cosa vale 1 | ídem |
| `EARSHOT_REPLAY_MINUTES` | ídem | Reproduce solo los N primeros minutos (un número entero mayor que 0); si no, toda la reunión (la duración de su primera pista) | ídem |
| `CODEX_HOME` (del propio Codex) | `AgentConnector` | Dónde guarda Codex su `config.toml`, cuando no es en `~\.codex`; se ignora con `EARSHOT_HOME` | [Skill para agentes](../03-modules/agent-skill.md#conectar-claude-y-codex-earshot-connect) |

Un detalle de `EarshotPaths` que vale la pena notar:

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;
```

Una variable **vacía** cuenta como no definida (`{ Length: > 0 }`), y `Home` es una propiedad que se lee cada vez,
así que una prueba que define la variable ve las rutas nuevas en el acto. `Log.MinimumLevel` y los nombres de
objetos del kernel de `EngineControl`, en cambio, se leen una sola vez (inicializadores estáticos), así que la
variable tiene que estar definida antes de que arranque el proceso.

### Variables que Earshot define para sus propios hijos

| Variable | La define | La lee | Significado |
|---|---|---|---|
| `EARSHOT_BACKGROUND=1` | `BackgroundMode.CreateStartInfo` (CLI), `EngineClient.Start` (app), `Program.cs` después de una actualización | `BackgroundMode.IsBackgroundProcess` | "Eres el grabador invisible con el icono junto al reloj" |
| `EARSHOT_DASHBOARD_HANDOVER=1` | el panel del terminal, en su propio proceso antes de reabrirse como una versión nueva | `RunCommand` | Esperar hasta 10 s al papel de ventana (el panel antiguo se está cerrando) |
| `EARSHOT_APP_HANDOVER=1`, `EARSHOT_APP_PAGE` | `App.Reopen` | `App.ClaimWindow`, `App.ShowMain` | Lo mismo para la ventana de la app; qué página mostrar primero. Sin ella, `ShowMain` toma la página que pidió la bandeja (`AppPageRequest.Take()`, un archivo, no una variable: consulta [Plataforma](../03-modules/core-platform.md#apppagerequest)) |
| `LLAMA_API_KEY` | `LlamaServer` | `llama-server.exe` | La clave de un solo uso del servidor local del modelo de lenguaje: "no en la línea de comandos, donde otros programas podrían leerla" |
| `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`, `EARSHOT_DURATION_SECONDS`, `EARSHOT_TITLE`, `EARSHOT_AUDIO`, `EARSHOT_AUDIO_ME`, `EARSHOT_AUDIO_OTHERS` | `SessionHook.CreateStartInfo` | el comando `Output.OnSessionComplete` del usuario | Los datos de la reunión terminada, "para que las rutas nunca necesiten comillas" |

Dos decisiones de `SessionHook` muestran por qué las variables de entorno encajan en esta tarea:

```csharp
info.Environment[SessionIdVariable] = session.Id;
info.Environment[SessionDirVariable] = session.Directory;
info.Environment[AppVariable] = session.App;
info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
// ...
info.Environment.Remove(TranscriptVariable);   // when there is no transcript
```

- Una ruta como `C:\Users\Ana Silva\Documents\Earshot\Transcripts\2026-12-02\1400-ms-teams.md` (*ilustrativa*)
  contiene espacios. Pegada en una línea de comandos necesitaría comillas cuidadosas, y unas comillas dentro del
  título de una reunión podrían romper el comando o inyectar otro. Como variable es solo un valor: el script lee
  `$env:EARSHOT_TRANSCRIPT` y lo recibe intacto.
- `Remove(TranscriptVariable)` cuando no hay transcripción: el hijo hereda el entorno del padre, así que si el propio
  Earshot se hubiera arrancado con una variable `EARSHOT_TRANSCRIPT`, el script recibiría si no un valor obsoleto.
  "No definida" tiene que significar de verdad no definida.

> ⚠️ **Cuidado.** Las variables de entorno **no son secretas** para el mismo usuario: cualquier proceso de ese
> usuario puede leer el bloque de entorno de otro con la API adecuada. Aun así, `LLAMA_API_KEY` es mucho mejor que
> un argumento de línea de comandos (que aparece en la columna "Línea de comandos" del Administrador de tareas y en
> los listados de procesos), y la clave es aleatoria y solo vale para una ejecución de un servidor que escucha
> únicamente en `127.0.0.1`. Los secretos reales de larga duración (las claves de API de los proveedores de IA) van
> al [Administrador de credenciales](credential-manager.md), nunca a una variable ni a un archivo.

> ⚠️ **Cuidado.** Una entrada de inicio con Windows en el registro **no puede** llevar variables de entorno. Una
> copia de Earshot arrancada al iniciar sesión desde la clave Run recibe solo las variables del usuario y del
> equipo. Consulta [Plataforma → StartupRegistration](../03-modules/core-platform.md#startupregistration).

### `%VAR%` en la configuración

| Ajuste | Lo expande |
|---|---|
| `Output.TranscriptsDir` | `OutputOptions.ExpandedTranscriptsDir` |
| `Output.AudioDir` | `OutputOptions.ExpandedAudioDir` |
| `Model.Directory` | `ModelCatalog.Directory` (después `Path.GetFullPath`) |
| `Model.Path` | `ModelCatalog.ResolvePath` |

`config.example.json` lo usa: `"TranscriptsDir": "%USERPROFILE%\\Documents\\Earshot\\Transcripts"`. La prueba
`OutputFoldersTests.The_folders_expand_environment_variables` define un `EARSHOT_TEST_ROOT` inventado y comprueba la
expansión, y que el propio ajuste conserva `%EARSHOT_TEST_ROOT%`.

### En las pruebas y en el build

| Variable | Dónde | Propósito |
|---|---|---|
| `EARSHOT_HOME`, `EARSHOT_STARTUP_NAME`, `EARSHOT_LANG`, `NO_COLOR`, `COLUMNS` | `CliRunner` (helper de pruebas) | Cada prueba ejecuta el `earshot.exe` real en una carpeta privada, con su propio nombre de valor Run, en inglés, sin colores y con líneas anchas; además *quita* `EARSHOT_CONFIG` al hijo |
| `EARSHOT_HOME` | `installer/build.ps1` | La prueba de humo del instalador instala, ejecuta y desinstala Earshot sin tocar los datos reales del desarrollador |
| `EARSHOT_TEST_ROOT`, `EARSHOT_TEST_LLM_DIR`, `EARSHOT_TEST_DRIVE`, `EARSHOT_TEST_DUMP` | pruebas concretas | Interruptores solo para pruebas (una raíz inventada, una carpeta opcional con un modelo real, una segunda unidad, un volcado del tráfico HTTP falso) |

## 🧪 Pruébalo

Observa la herencia: una variable definida en este terminal llega a un proceso hijo, pero no a otro terminal.

```powershell
$env:EARSHOT_DEMO = 'hello from the parent'
powershell -NoProfile -Command 'Write-Output "child sees: $env:EARSHOT_DEMO"'
Remove-Item Env:EARSHOT_DEMO
```

Observa la expansión de `%VAR%` tal como la hace Earshot:

```powershell
[Environment]::ExpandEnvironmentVariables('%LOCALAPPDATA%\Earshot\recordings')
[Environment]::ExpandEnvironmentVariables('%NOPE%\stays')   # unknown variables are left as is
```

Ejecuta una copia de Earshot que no puede tocar tus datos reales (tiene su propia configuración, sus logs, su lock y
su señal de parada; `earshot status` solo lee):

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-try"
earshot config path      # prints ...\Temp\earshot-try\config.json
earshot status
Remove-Item Env:EARSHOT_HOME
```

Observa una variable que solo se aplica al proceso: arranca PowerShell con log detallado para un solo comando.

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-try"; $env:EARSHOT_LOG_LEVEL = 'Debug'
earshot status
Get-ChildItem "$env:TEMP\earshot-try\logs"
Remove-Item Env:EARSHOT_HOME, Env:EARSHOT_LOG_LEVEL
```

## Para profundizar

- 📚 [Variables de entorno (Win32, Microsoft Learn)](https://learn.microsoft.com/windows/win32/procthread/environment-variables):
  cómo construye y hereda Windows los bloques de entorno.
- 📚 [`Environment.GetEnvironmentVariable`](https://learn.microsoft.com/dotnet/api/system.environment.getenvironmentvariable),
  [`ExpandEnvironmentVariables`](https://learn.microsoft.com/dotnet/api/system.environment.expandenvironmentvariables)
  y [`ProcessStartInfo.Environment`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.environment).
- 📚 [about_Environment_Variables (PowerShell)](https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_environment_variables).
- 📚 [`setx`](https://learn.microsoft.com/windows-server/administration/windows-commands/setx): variables
  persistentes del usuario y del equipo.
- 📚 [NO_COLOR](https://no-color.org/): la convención que usa `CliRunner` para desactivar la salida con colores.

## Autoevaluación

1. Ejecutas `$env:EARSHOT_HOME = 'D:\dev'` en un terminal y `earshot run` en otro. ¿Qué carpeta de datos usa el
   segundo?
   <details><summary>Respuesta</summary>La predeterminada (<code>%APPDATA%\Earshot</code> y
   <code>%LOCALAPPDATA%\Earshot</code>). Una variable definida en un terminal solo está en los procesos de ese
   terminal y en sus hijos.</details>
2. ¿Por qué Earshot pasa la ruta de la transcripción a `OnSessionComplete` como variable en lugar de como argumento?
   <details><summary>Respuesta</summary>Un valor en una variable no necesita comillas: los espacios o las comillas de
   una ruta o del título de una reunión no pueden romper el comando ni inyectar otro. El script lo lee como un valor
   normal.</details>
3. ¿Por qué `SessionHook` *quita* `EARSHOT_TRANSCRIPT` cuando no hay transcripción?
   <details><summary>Respuesta</summary>Un hijo hereda las variables del padre. Si el propio Earshot tuviera esa
   variable, el script recibiría una ruta obsoleta o incorrecta; quitarla hace que "no definida" signifique "no hay
   transcripción".</details>
4. ¿Por qué `config.json` guarda `%USERPROFILE%\...` en lugar de la ruta expandida, y cuándo se expande?
   <details><summary>Respuesta</summary>Para que el archivo funcione para cualquier usuario y equipo. Solo se expande
   cuando hace falta una carpeta real, en <code>ExpandedTranscriptsDir</code>, <code>ExpandedAudioDir</code> y
   <code>ModelCatalog</code>.</details>
5. ¿Cómo sabe el grabador en segundo plano que es el grabador en segundo plano?
   <details><summary>Respuesta</summary>Quien lo arranca (el <code>BackgroundMode</code> de la CLI, el
   <code>EngineClient</code> de la app, o <code>Program.cs</code> después de una actualización) añade
   <code>EARSHOT_BACKGROUND=1</code> al entorno del hijo; <code>BackgroundMode.IsBackgroundProcess</code> lo
   comprueba.</details>
6. ¿Por qué `LLAMA_API_KEY` se pasa como variable y no en la línea de comandos de `llama-server.exe`?
   <details><summary>Respuesta</summary>Las líneas de comandos son visibles para otros programas (Administrador de
   tareas, listados de procesos). El entorno está menos expuesto, y la clave es aleatoria, por ejecución, para un
   servidor que solo escucha en 127.0.0.1.</details>
7. ¿Por qué `EARSHOT_REPLAY` no hace nada cuando `EARSHOT_HOME` no está definida?
   <details><summary>Respuesta</summary><code>ReplayRecording.FromEnvironment</code> comprueba las dos. Una
   reproducción sustituye la fuente real del micrófono, el grabador y los títulos de ventana; exigir una copia de
   prueba (con su propia carpeta de datos, cerrojo y señales) garantiza que una variable olvidada nunca haga que el
   Earshot instalado "grabe" una reunión antigua.</details>
