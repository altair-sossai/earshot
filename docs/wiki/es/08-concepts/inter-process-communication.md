# Comunicación entre procesos

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** la comunicación entre procesos (IPC, *inter-process communication*) es cualquier forma de que
> programas separados intercambien datos o señales: archivos, objetos del kernel con nombre, pipes, sockets,
> argumentos de línea de comandos, variables de entorno, códigos de salida.

## El problema que resuelve

El único grabador de Earshot se controla desde varios otros programas: la línea de comandos, la app, el icono junto
al reloj (que vive dentro del grabador), el panel de la terminal, los agentes de IA a través de `earshot mcp`. Los
procesos no comparten memoria (consulta [Proceso y thread](process-and-thread.md)), así que cada conversación
necesita un *canal* al que ambos lados puedan llegar.

Las necesidades son distintas:

- **Señales** sin datos: "detente", "reintenta", "salta".
- **Estado** que muchos lectores quieren, a menudo: "¿qué está haciendo el grabador ahora?".
- **Ajustes** escritos por un programa y aplicados por otro.
- **Peticiones con respuesta**: "busca 'deploy' en mis reuniones", "resume esta transcripción".
- **Información de arranque** para un hijo: "eres el grabador en segundo plano", "espera a que el PID 4120 termine".

Ningún mecanismo es el mejor para todas. Earshot elige el más simple para cada una.

## Analogía

> 💡 **Analogía.** Personas en oficinas separadas pueden cooperar así: tocando una campana (un evento: dice "¡ahora!"
> y nada más), clavando una nota en un tablón compartido (un archivo: cualquiera puede leerlo en cualquier momento),
> llamando por teléfono (un pipe o un socket: preguntas y respuestas), o entregando un sobre cerrado a un empleado
> nuevo el primer día (argumentos y variables de entorno), que deja un informe de una palabra cuando se va (el código
> de salida).
>
> Dónde deja de funcionar: una nota en un tablón puede leerse *mientras* alguien la está reescribiendo. Las oficinas
> reales no tienen ese problema; los archivos sí, y Earshot debe escribirlos de forma atómica.

## Cómo funciona

### Los mecanismos, del más simple al más rico

| Mecanismo | Lleva | Dirección | Duración | Earshot lo usa para |
|---|---|---|---|---|
| Código de salida | Un entero | Hijo → padre, al final | Fin del proceso | `earshot stop` (0/1), el `RunCli` de la app, el código del hook en el log. |
| Argumentos de línea de comandos | Cadenas | Padre → hijo, al inicio | Solo al inicio | `run --background`, `--after-update <pid>`. |
| Variables de entorno | Cadenas nombre=valor | Padre → hijo, al inicio | Solo al inicio | `EARSHOT_BACKGROUND=1`, `EARSHOT_HOME` heredada, las variables `EARSHOT_*` del hook. |
| Mutex con nombre | "existe / tiene dueño" | Cualquiera ↔ cualquiera | Mientras haya un handle abierto | "Hay un grabador en marcha", "hay una ventana abierta", "estoy escribiendo un archivo de tareas". |
| Evento con nombre | "algo pasó" | Cualquiera → quien espera | Mientras haya un handle abierto | Stop, Retry, Pause, Skip, Show, Close. |
| Archivo | Cualquier dato | Cualquiera ↔ cualquiera | Hasta que se borre | `status.json`, `pause.json`, `config.json`, `session.json`, `details.lock`, `tasks.json`, `live.md`, `open-page.txt`. |
| Entrada/salida estándar (pipe) | Un flujo de bytes | Bidireccional entre padre e hijo | Vida del proceso | `earshot mcp`: líneas JSON-RPC. |
| HTTP loopback (TCP en `127.0.0.1`) | Peticiones y respuestas | Bidireccional | Vida del servidor | Hablar con `llama-server.exe`. |

Las filas de objetos del kernel se tratan en [Objetos del kernel con nombre](named-kernel-objects.md). Esta página
se centra en cómo se **combinan**.

### Patrón 1: señal + archivo ("vuelve a leerlo")

Un evento no lleva datos. Un archivo lleva datos, pero nadie se entera de que cambió. Juntos forman un mensaje:

```mermaid
sequenceDiagram
    participant A as "earshot-app (EngineClient)"
    participant F as "pause.json"
    participant E as "Local\Earshot.Pause"
    participant R as "Grabador"
    A->>F: PauseState.Write(until) (atómico)
    A->>E: Set()
    E-->>R: un thread del pool despierta
    R->>F: ApplySavedPause() lee pause.json
    R->>R: pausa hasta la hora leída
```

```csharp
// EngineClient.cs (app)
public virtual void Pause(TimeSpan duration)
{
    PauseState.Write(EarshotPaths.LocalDir, DateTimeOffset.Now + duration);
    EngineControl.RequestPauseReload();
}
```

El archivo también da **persistencia**: una pausa sobrevive a un reinicio del grabador, porque al arrancar el motor
llama a `ApplySavedPause()` y lee el mismo archivo. El evento por sí solo se perdería si el grabador no estuviera en
marcha.

### Patrón 2: una instantánea publicada (`status.json`)

El grabador escribe su estado cada segundo; cualquier número de lectores lo consulta periódicamente. El escritor
nunca espera a los lectores y ni siquiera sabe que existen.

```csharp
// StatusFile.cs
public static void Write(StatusSnapshot snapshot, string? path = null)
{
    path ??= DefaultPath;
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(snapshot, Json));
}

public static StatusSnapshot? Read(string? path = null)
{
    path ??= DefaultPath;
    try
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        return null;
    }
}
```

Tres detalles lo hacen seguro:

1. **Escritura atómica** (`SafeFile.WriteAllTextAtomic`): el JSON va a un archivo temporal, que luego se mueve sobre
   `status.json`. Un lector ve el archivo viejo o el nuevo, nunca la mitad de uno. Consulta
   [Escrituras atómicas de archivos](atomic-file-writes.md).
2. **Compartición generosa** al leer: `FileShare.ReadWrite | FileShare.Delete` permite que el escritor reemplace o
   borre el archivo mientras un lector lo tiene abierto.
3. **Antigüedad**: la instantánea tiene `UpdatedAt`. Más vieja que 5 s (`StatusSnapshot.StaleAfter`) significa "el
   grabador ya no está": se cayó antes de poder borrar el archivo.

Quién la lee: el panel de la terminal (cada 500 ms), el `StatusMonitor` de la app (cada 600 ms), el icono junto al
reloj, las herramientas MCP `recording_status`, `live_transcript`, `list_tasks` y `get_task`, y `earshot skip`
(para comprobar que se está grabando una reunión y nombrarla antes de borrarla).

Con la detección de tareas activada, la instantánea también trae `Tasks` (`TaskDetectionStatus`): un estado,
recuentos, la `Revision` del archivo de tareas y las rutas de `tasks.json` y `live.md`. **Nunca lo que se dijo**: la
instantánea solo apunta a los archivos. La página *Tareas* de la app vuelve a leer el archivo de tareas cuando cambia
la ruta o la revisión.

### Patrón 3: un archivo de ajustes vigilado (`config.json`)

`earshot config set`, `earshot vocabulary add`, la app o un editor de texto escriben `config.json`. El
`ConfigReloader` del grabador compara la fecha de última escritura del archivo cada 2 s y, cuando cambió, lo carga y
lo aplica con `LiveConfig.Apply`. No hace falta ninguna señal: el archivo es su propio aviso, a cambio de hasta 2 s
de retraso.

### Patrón 4: un archivo como lock entre procesos (`details.lock`)

```csharp
// LocalModelTurn.cs, TakeAsync (inside its retry loop)
return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
```

`FileShare.None` significa que cualquier otro proceso que intente abrirlo falla con `IOException`; espera 2 s y lo
vuelve a intentar. Windows cierra (y, con `DeleteOnClose`, borra) el archivo si quien lo tiene muere. ¿Por qué no un
mutex? Un mutex pertenece a un thread, y este código es `async`, así que se reanuda en cualquier thread. Un handle de
archivo pertenece al proceso. Dos funciones lo toman: los detalles de la reunión (`DetailsGenerator.DescribeAllAsync`)
y, con el modelo local, la lectura final de la detección de tareas (`TaskDetector.OnTranscribedAsync`). En el grabador
las dos corren en paralelo, y la regla de compartir vale para todo handle, así que también se esperan dentro de un
mismo proceso.

### Patrón 5: petición/respuesta por la entrada/salida estándar (MCP)

Un agente de IA arranca `earshot mcp` como hijo y habla con él a través de su stdin y su stdout. Cada mensaje es una
línea de JSON ([JSON-RPC](json-rpc-and-mcp.md)):

```csharp
// McpServer.cs, RunAsync (shortened)
while (!cancellationToken.IsCancellationRequested && await input.ReadLineAsync(cancellationToken) is { } line)
{
    // ... handle the request, build the response
    await output.WriteLineAsync(response.AsMemory(), cancellationToken);
}
```

Un pipe es privado de los dos procesos, ordenado, y termina cuando cualquiera de los lados lo cierra.

### Patrón 6: HTTP loopback (`llama-server.exe`)

Para usar un modelo de lenguaje local, Earshot arranca `llama-server.exe` con `--host 127.0.0.1 --port <puerto
libre>` y una clave de API aleatoria creada para esa ejecución, y luego envía peticiones HTTP a
`http://127.0.0.1:<port>/`. `127.0.0.1` es la dirección de **loopback**: el tráfico nunca sale del equipo. Consulta
[HTTP y servidores loopback](http-and-loopback-servers.md).

### Patrón 7: argumentos de arranque, entorno y códigos de salida

```csharp
// BackgroundMode.cs, CreateStartInfo (shortened)
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    // ...
};
// ... info.ArgumentList.Add(...) for each argument
info.Environment[Variable] = "1"; // EARSHOT_BACKGROUND
```

- `ArgumentList` pasa cada argumento por separado, así que .NET los entrecomilla correctamente (sin línea de
  comandos armada a mano).
- El entorno de un hijo empieza como una copia del del padre. Por eso el `EARSHOT_HOME` de una copia portátil llega
  a su grabador automáticamente.
- Después de una actualización, el proceso viejo arranca el nuevo con `--after-update <pid>`; el nuevo espera (15 s
  como máximo) a que ese PID termine antes de limpiar el exe viejo.
- El comando del hook recibe la reunión a través de variables de entorno: `EARSHOT_SESSION_ID`,
  `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`.
- El `EngineClient.RunCli` de la app ejecuta `earshot.exe` con argumentos (por ejemplo `update`) y solo lee el
  código de salida: `process.HasExited && process.ExitCode == 0`.

### Patrón 8: un archivo, dos escritores, un mutex con nombre (`tasks.json`)

Durante una reunión, el grabador añade al `tasks.json` de la carpeta de la grabación las tareas que encuentra el
modelo; al mismo tiempo, el usuario puede marcar una como enviada o descartada en la app. Los dos procesos escriben el
mismo archivo. Un archivo de instantánea (patrón 2) no basta: si cada uno lo leyera, cambiara y escribiera libremente,
un cambio podría deshacer el otro. Por eso cada escritura pasa por `TaskStore`, que toma el mutex con nombre
`Local\Earshot.Tasks` alrededor de "leer, cambiar, escribir":

```mermaid
sequenceDiagram
    participant R as "Grabador (TaskDetector)"
    participant M as "mutex Local\Earshot.Tasks"
    participant F as "tasks.json"
    participant A as "App (TasksViewModel)"
    R->>M: WaitOne (hasta 30 s)
    A->>M: WaitOne: espera
    R->>F: Load, añade la tarea, escribe de forma atómica (Revision + 1)
    R->>M: ReleaseMutex
    M-->>A: posesión
    A->>F: Load (con la tarea nueva), marca una como enviada, escribe (Revision + 1)
    A->>M: ReleaseMutex
```

- El mutex solo tiene dueño durante una escritura, en un thread, sin ningún `await` dentro: la restricción que
  descarta un mutex en el patrón 4 no se aplica.
- Sin el mutex en 30 s → `IOException`, no se escribe nada. Escribir sin él perdería el cambio del otro lado.
- Cuando termina la reunión, el grabador mueve el archivo junto a la transcripción (`TaskStore.Move`) bajo el mismo
  mutex, leyendo el archivo del disco, así que una tarea que la app marcó como enviada un instante antes sigue
  enviada. Si el archivo de la app se acaba de mover, `TaskStore.UpdateMeeting` lo encuentra por el `SessionId` de
  la reunión.
- Los lectores se enteran por el patrón 2: `status.json` trae la `Revision` del archivo.

Consulta [Objetos del kernel con nombre](named-kernel-objects.md) y [Detección de tareas](../03-modules/core-task-detection.md).

### Patrón 9: un archivo de petición de un solo uso (`open-page.txt`)

Un globo de la bandeja de una tarea encontrada durante una reunión abre la app en su página *Tareas*. La app puede
estar cerrada o ya abierta, así que el grabador no puede pasarle un argumento. `AppPageRequest.Write("tasks")`
escribe la clave de la página en `open-page.txt` de la carpeta local de datos, y luego la bandeja abre la app. La app
llama a `AppPageRequest.Take()` cuando se crea su ventana y cada vez que pasa al frente: el archivo se lee **una vez**
(y luego se borra), y se ignora si tiene más de un minuto. Es el patrón 1 con el evento sustituido por "la app pasa al
frente" ([`FrontWindow`](../03-modules/core-platform.md#frontwindow)). Consulta
[AppPageRequest](../03-modules/core-platform.md#apppagerequest).

### Elegir un mecanismo: las reglas prácticas de Earshot

```mermaid
flowchart TD
    Q1{"¿Datos, o solo 'ahora'?"} -- "solo ahora" --> EV["Evento con nombre"]
    Q1 -- datos --> Q2{"¿Hace falta respuesta?"}
    Q2 -- no --> Q3{"¿Debe sobrevivir a un reinicio?"}
    Q3 -- sí --> FILE["Archivo, luego evento para decir 'vuelve a leer'"]
    Q3 -- "no, muchos lectores" --> SNAP["Archivo de instantánea atómico, consultado periódicamente"]
    Q2 -- sí --> Q4{"¿Quién arranca a quién?"}
    Q4 -- "el cliente arranca el servidor" --> STDIO["stdin/stdout"]
    Q4 -- "el servidor ya es un programa aparte" --> HTTP["HTTP loopback"]
```

## Dónde aparece en Earshot

| Clase | Mecanismo | Qué hace |
|---|---|---|
| [`EngineControl`](../03-modules/core-platform.md) | Mutex y eventos con nombre | Presencia del grabador; Stop, Retry, Pause, Skip. |
| [`FrontWindow`](../03-modules/core-platform.md) | Mutex y eventos con nombre | Una sola ventana; peticiones Show y Close. |
| [`StatusFile`, `StatusSnapshot`](../03-modules/core-pipeline.md) | Archivo de instantánea atómico | El estado del grabador, cada segundo. |
| [`PauseState`](../03-modules/core-pipeline.md) | Archivo + evento | Hasta cuándo está en pausa la grabación. |
| [`ConfigReloader`, `LiveConfig`](../03-modules/core-configuration.md) | Archivo vigilado | Aplica ajustes cambiados por otros programas. |
| [`SessionStore`](../03-modules/core-pipeline.md) | Archivos (`session.json`) | Estado de la sesión que leen `earshot status`, `retry` y la retención. |
| [`DetailsGenerator`](../03-modules/core-details.md) | Archivo de lock | Un solo modelo de lenguaje a la vez en la máquina. |
| [`TaskStore`](../03-modules/core-task-detection.md) | Archivo + mutex con nombre | `tasks.json` escrito por el grabador y la app, uno a la vez. |
| [`AppPageRequest`](../03-modules/core-platform.md#apppagerequest) | Archivo de un solo uso | La bandeja pide a la app que muestre una página. |
| [`LlamaServer`](../03-modules/core-details.md) | HTTP loopback | Peticiones al modelo de lenguaje local. |
| [`McpServer`](../03-modules/core-output.md) | JSON-RPC por stdin/stdout | Permite a los agentes de IA buscar y leer reuniones (y, con la detección de tareas activada, la transcripción en vivo y las tareas). |
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md) | Argumentos + entorno | Arranca el grabador oculto. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Entorno + código de salida | Entrega una reunión terminada al comando del usuario. |
| [`EngineClient`](../03-modules/app-shell-and-services.md) | Todo lo anterior | La única puerta de la app hacia el grabador. |
| [`UpdateService`](../03-modules/core-updates.md) | Argumentos (`--after-update <pid>`) | Pasa el relevo de la versión vieja a la nueva. |

## 🧪 Pruébalo

**1. Lee el estado como lo hace la app** (solo lectura, inofensivo mientras Earshot está en marcha):

```powershell
$path = Join-Path $env:LOCALAPPDATA 'Earshot\status.json'
if (Test-Path $path) {
    $s = Get-Content $path -Raw | ConvertFrom-Json
    $age = (Get-Date) - [datetimeoffset]$s.UpdatedAt
    "State: $($s.State), updated $([int]$age.TotalSeconds) s ago (stale after 5 s)"
} else { 'No status.json: the recorder is not running.' }
```

Ejecútalo dos veces con un segundo de diferencia: `UpdatedAt` avanza. (Con una copia portátil, `status.json` está
directamente en la carpeta de `EARSHOT_HOME`).

**2. Construye tú mismo el patrón "archivo + señal"**, con tus propios nombres y una carpeta temporal. Guárdalo como
`app.cs` y ejecuta `dotnet run app.cs` en dos ventanas: primero con `listen`, luego con `send`:

```csharp
var dir = Path.Combine(Path.GetTempPath(), "earshot-wiki-ipc");
Directory.CreateDirectory(dir);
var file = Path.Combine(dir, "pause.json");
const string name = @"Local\EarshotWikiDemo.Pause";

if (args is ["listen"])
{
    using var e = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    Console.WriteLine("Listening. Ctrl+C to quit.");
    while (e.WaitOne())
    {
        Console.WriteLine($"Signal! File says: {File.ReadAllText(file)}");
    }
}
else
{
    var tmp = file + ".tmp";
    File.WriteAllText(tmp, DateTimeOffset.Now.AddHours(1).ToString("O"));
    File.Move(tmp, file, overwrite: true); // atomic replace, like SafeFile.WriteAllTextAtomic
    Console.WriteLine(EventWaitHandle.TryOpenExisting(name, out var h) && h.Set() ? "Sent." : "Nobody listens.");
}
```

**3. Observa la escucha solo en loopback**: mientras se escriben los detalles de una reunión con el modelo local,
`Get-NetTCPConnection -State Listen | Where-Object LocalAddress -eq '127.0.0.1'` muestra el puerto de
`llama-server`. Solo mira.

## Para profundizar

- 📚 [Interprocess communications (Win32)](https://learn.microsoft.com/windows/win32/ipc/interprocess-communications): panorama de todos los mecanismos.
- 📚 [Enumeración `FileShare`](https://learn.microsoft.com/dotnet/api/system.io.fileshare).
- 📚 [`ProcessStartInfo.ArgumentList`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.argumentlist) y
  [`ProcessStartInfo.Environment`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.environment).
- 📚 [Model Context Protocol: transports](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports) (stdio).
- En esta wiki: [Objetos del kernel con nombre](named-kernel-objects.md), [Escrituras atómicas de archivos](atomic-file-writes.md),
  [JSON-RPC y MCP](json-rpc-and-mcp.md), [HTTP y servidores loopback](http-and-loopback-servers.md),
  [Variables de entorno](environment-variables.md).

## Autoevaluación

1. ¿Por qué `earshot pause` escribe `pause.json` *y* activa un evento, en lugar de solo una de las dos cosas?
   <details><summary>Respuesta</summary>El evento le dice "ahora" al grabador en marcha, pero no lleva datos y se
   pierde si no hay ningún grabador en marcha. El archivo lleva la hora y sobrevive a los reinicios; el grabador lo
   lee al arrancar y cuando se dispara el evento.</details>

2. Un lector abre `status.json` justo en el momento en que el grabador lo reemplaza. ¿Qué obtiene el lector?
   <details><summary>Respuesta</summary>El contenido viejo completo o el nuevo completo. La escritura va a un archivo
   temporal que se mueve sobre el viejo; el `FileShare.Delete` del lector permite ese reemplazo. Una lectura fallida
   devuelve null y la siguiente consulta lo vuelve a intentar.</details>

3. ¿Cómo distinguen los lectores un grabador caído de uno en marcha, si `status.json` sigue en el disco?
   <details><summary>Respuesta</summary>Un `UpdatedAt` más viejo que 5 s significa que está obsoleto. Muchos lectores
   también comprueban primero el mutex `Local\Earshot.Run` (`EngineClient.Status` devuelve null cuando `IsRunning`
   es false).</details>

4. ¿Por qué `details.lock` es un archivo y no un mutex con nombre?
   <details><summary>Respuesta</summary>El código que lo retiene es `async` y puede reanudarse en cualquier thread,
   mientras que un mutex pertenece a un solo thread. Un handle de archivo pertenece al proceso, y Windows borra el
   archivo (`DeleteOnClose`) si el proceso muere.</details>

5. ¿Cómo sabe el comando del hook qué reunión acaba de terminar?
   <details><summary>Respuesta</summary>Por variables de entorno definidas en su `ProcessStartInfo`:
   `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`,
   `EARSHOT_ENDED_AT`.</details>

6. ¿Por qué `earshot mcp` usa stdin/stdout en lugar de un puerto?
   <details><summary>Respuesta</summary>El agente lo arranca como hijo, así que ya existe un pipe entre ellos. Es
   privado de los dos procesos, no necesita puerto ni clave, y termina cuando el agente lo cierra.</details>

7. El grabador y la app escriben `tasks.json`. ¿Por qué aquí sirve un mutex con nombre, si `details.lock` tuvo que
   ser un archivo?
   <details><summary>Respuesta</summary><code>TaskStore</code> solo posee el mutex durante un "leer, cambiar,
   escribir" síncrono en un thread, así que lo libera el mismo thread. Quien toma <code>LocalModelTurn</code> mantiene
   el lock a través de <code>await</code>s, donde el código puede continuar en otro thread.</details>
