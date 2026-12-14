# Modelo de amenazas

[← Soporte y resolución de problemas](../05-operations/04-support-and-troubleshooting.md) · [Inicio](../README.md) · Siguiente: [Puntos de atención →](02-points-of-attention.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Desde cero:** [Hash criptográfico](../08-concepts/cryptographic-hash.md),
> [Firma de código](../08-concepts/code-signing.md), [Administrador de credenciales](../08-concepts/credential-manager.md),
> [HTTP y servidores loopback](../08-concepts/http-and-loopback-servers.md) y
> [JSON-RPC y MCP](../08-concepts/json-rpc-and-mcp.md).

Un **modelo de amenazas** es una respuesta estructurada a cuatro preguntas: *¿Qué protegemos? ¿De quién? ¿Por
dónde pueden alcanzarlo? ¿Qué los detiene y qué no?* Esta página las responde para Earshot, a partir del código.
No juzga ni corrige; los riesgos encontrados al escribir la wiki están reunidos en
[Puntos de atención](02-points-of-attention.md).

| Afirmaciones públicas que esta página comprueba | Dónde |
|---|---|
| "El audio y las transcripciones se quedan en tu equipo." "Earshot no envía ninguna información sobre ti ni sobre tus reuniones a ningún sitio: sin telemetría, sin cuenta." | README, *Privacy and consent* |
| "Su único acceso a la red es descargar lo que necesita (y, solo si eliges uno, un proveedor de IA...)" | README, *Privacy and consent* |
| "Los logs ... contienen solo metadatos operativos, nunca lo que se dijo." | README, comentario de `Log.cs` |
| Alcance de seguridad: datos escritos en un lugar inesperado o legibles por otros usuarios; acceso a la red más allá de las descargas y de la búsqueda de actualizaciones; que la autoactualización acepte un SHA-256 que no coincide; contenido de reuniones en los logs o en el archivo de estado | `SECURITY.md` |

---

## Para qué sirve

Earshot graba **conversaciones**, a menudo con clientes, colegas y personas que no lo instalaron. Todo su valor
está en que esto ocurre **localmente**: ningún servicio en la nube escucha la reunión. Por eso el modelo de
amenazas trata sobre todo de dos cosas:

1. **Confidencialidad del contenido de las reuniones**: nada debe salir de la máquina ni llegar a otro usuario
   sin una decisión explícita del usuario.
2. **Integridad del código que se ejecuta**: Earshot se actualiza solo y descarga bibliotecas nativas y
   modelos; quien controle esos archivos controla un programa que tiene el micrófono.

> 💡 **Analogía.** Piensa en Earshot como un taquígrafo judicial que trabaja desde casa. El modelo de amenazas
> pregunta: quién podría leer los cuadernos sobre el escritorio (archivos locales), quién podría escuchar por la
> ventana (red) y quién podría sustituir al taquígrafo por un impostor (actualizaciones y descargas). La analogía
> se rompe en el último punto: a un impostor real se le notaría; a un ejecutable sustituido no, a menos que algo
> lo compruebe.

---

## Activos

| Activo | Dónde vive | Por qué importa |
|---|---|---|
| **Audio de las reuniones** (pistas WAV/MP3 por sesión) | `%LOCALAPPDATA%\Earshot\recordings\...` (u `Output.AudioDir`), opcionalmente copiado junto a la transcripción | La conversación en bruto |
| **Transcripciones** (Markdown) y **resúmenes** | `Documents\Earshot\Transcripts` por defecto (u `Output.TranscriptsDir`) | La conversación en texto que se puede buscar |
| **Capturas de pantalla** tomadas durante las reuniones | Carpeta de la sesión, luego junto a la transcripción | Pueden mostrar pantallas compartidas, documentos, caras |
| **Detalles de la reunión** (asunto, etiquetas, personas, resumen) | Junto a la transcripción | Derivados del contenido |
| **Listas de tareas** (`tasks.json`, luego `<name>.tasks.json`) y la **transcripción en vivo** (`live.md`) | La carpeta de la grabación mientras la reunión sigue; después, la lista de tareas junto a la transcripción | Citas de lo que se dijo, quién lo pidió, carpetas de proyectos; `live.md` es la reunión hasta ese momento |
| **Huellas de voz** (`voices.json`) | Carpeta local de datos | Datos casi biométricos: embeddings que identifican la voz de una persona |
| **Claves de API de los proveedores de IA** | Administrador de credenciales de Windows, destino `Earshot/<provider>` | Dinero y acceso a la cuenta de IA del usuario |
| **Ajustes** (`config.json`) | `%APPDATA%\Earshot` | Contiene `OnSessionComplete` (un comando que se ejecuta), `Updates.Repository` (de dónde viene el código) y `TaskDetection.Tools` (enlaces que el shell abre con un clic) |
| **Los ejecutables** | `%LOCALAPPDATA%\Programs\Earshot` | Se ejecutan con los permisos del usuario y tienen el micrófono |
| **Runtimes nativos y modelos** | Carpeta de modelos; carpetas de CUDA y de llama.cpp | Código nativo (DLLs, `llama-server.exe`) y archivos que interpreta código nativo |
| **Logs y `status.json`** | Carpeta local de datos | Deben contener solo metadatos |

---

## Actores y fronteras de confianza

```mermaid
flowchart LR
    subgraph PC["El PC del usuario (una sesión de usuario de Windows)"]
        E["Procesos de Earshot<br/>earshot.exe, earshot-app.exe"]
        F[("Archivos: audio, transcripciones,<br/>voces, config, logs")]
        CM[("Administrador de credenciales")]
        L["llama-server.exe<br/>127.0.0.1, clave de un solo uso"]
        A["Agente de IA / cliente MCP<br/>(elección del usuario)"]
        AG["App de Codex / Claude<br/>(elección del usuario)"]
        O["Otros programas del mismo usuario"]
        E --- F
        E --- CM
        E --> L
        A -->|"stdio: earshot mcp"| E
        E -->|"un clic: enlace codex:// claude://<br/>(prompt escrito, sin enviar)"| AG
        O -.->|"mismos permisos"| F
    end
    E -->|"HTTPS"| GH["GitHub<br/>API de releases + archivos"]
    E -->|"HTTPS"| HF["Hugging Face<br/>modelos"]
    E -->|"HTTPS, solo con earshot gpu install"| NV["NuGet + NVIDIA"]
    E -->|"HTTPS, solo si se elige un proveedor<br/>(detalles; detección de tareas: cada pocos segundos)"| AI["Anthropic / OpenAI / Google"]
    OU["Otros usuarios de Windows"] -.->|"bloqueados por las ACL del perfil"| F
```

| Actor | ¿De confianza? | Qué puede hacer |
|---|---|---|
| El usuario | Sí | Todo; Earshot actúa en su nombre |
| **Otros programas que se ejecutan como el mismo usuario** | No son de confianza, pero **no hay defensa contra ellos** | Los mismos permisos sobre archivos y registro que Earshot; Windows no da ningún aislamiento entre ellos |
| Otros usuarios de Windows en el PC (no administradores) | No | Bloqueados por los permisos predeterminados de las carpetas del perfil de usuario |
| Administradores / malware con permisos de administrador | — | Fuera de alcance: pueden leerlo todo |
| La red (Wi-Fi, proxies) | No | Ve las conexiones; HTTPS protege el contenido y la identidad del servidor |
| GitHub, Hugging Face, NuGet, NVIDIA | En parte: entregan código y modelos | Una cuenta o un archivo comprometido allí es un ataque a la cadena de suministro |
| El proveedor de IA que eligió el usuario | Se le confía el texto de las transcripciones por decisión del usuario | Recibe las transcripciones y el vocabulario; con la detección de tareas, las líneas recién dichas, mientras la reunión sigue |
| El agente de IA conectado por MCP (`earshot connect`, *Conectar*, o a mano) | De confianza por decisión del usuario | Puede buscar y leer todas las transcripciones; con la detección de tareas activada, también la transcripción en vivo y las tareas |
| La app de Codex o de Claude, o una herramienta del usuario (`TaskDetection.Tools`) | De confianza por decisión del usuario, un clic cada vez | Recibe el prompt de una tarea (título, descripción, cita, quién lo pidió, carpeta) en el enlace que la abre; el usuario lo lee y lo envía allí |
| Los demás participantes de la reunión | — | Sus voces se graban; el consentimiento es responsabilidad del usuario (README) |

---

## Cada acceso a la red y sus protecciones

Todo el código de red se encontró buscando `https://`, `HttpClient` y `GetAsync` en `src/`.

| # | Destino | Cuándo | Qué se envía | Qué se recibe | Protecciones | Huecos |
|---|---|---|---|---|---|---|
| 1 | `api.github.com/repos/<Updates.Repository>/releases...` | Búsqueda de actualizaciones: al arrancar/periódicamente cuando `Updates.AutoCheck` (por defecto **activado**), y `earshot update` | Nada personal; user agent `Earshot/<version>` | Lista de releases (JSON) | HTTPS | El nombre del repositorio es configurable |
| 2 | Archivos de la release en GitHub (`earshot-win-x64.exe`, `earshot-app-win-x64.exe`, `.sha256`) | Cuando se encuentra una actualización; se instala automáticamente cuando `Updates.AutoInstall` (por defecto **activado**) | — | **Ejecutables** | HTTPS obligatorio para el archivo y el checksum; SHA-256 comparado cuando se publica un `.sha256`; un checksum ilegible o no HTTPS detiene la actualización; ≤ 512 MB; archivo `.new` con `CreateNew`; intercambio por renombrado con rollback | El checksum viene de la **misma release** (protege contra corrupción y manipulación en tránsito, no contra una release comprometida); se acepta una release **sin** `.sha256`; no hay comprobación Authenticode del exe descargado; las releases aún no están firmadas |
| 3 | `huggingface.co/ggerganov/whisper.cpp/resolve/main/<model>` | Descarga del modelo (primera ejecución, `models download`) | — | Modelo Whisper (~1 GB) | HTTPS; número de bytes comparado con `Content-Length`; archivo `.partial`, que continúa con `Range` tras una interrupción, y luego renombrado | **Ningún hash fijado** (el hash se calcula y se descarta); `main` es una rama que cambia |
| 4 | `huggingface.co/csukuangfj/...segmentation.../model.onnx` y `github.com/k2-fsa/sherpa-onnx/releases/...` | Cuando se activa la diarización | — | Modelos de diarización (~32 MB) | Igual que la fila 3 | Sin hash |
| 5 | Modelo Silero VAD, a través de `WhisperGgmlDownloader` de Whisper.net | Primera preparación de la transcripción | — | Modelo VAD | La descarga HTTPS de la biblioteca; `.partial` y luego renombrado | Ningún hash en el código de Earshot |
| 6 | `api.nuget.org` (paquete CUDA de whisper.net) y `developer.download.nvidia.com` (runtime de CUDA, cuBLAS) | Solo `earshot gpu install` | — | **DLLs nativas** (~600 MB) | HTTPS; **SHA-256 y tamaño fijados** por paquete ([`CudaRuntime`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs)) | — |
| 7 | `github.com/ggml-org/llama.cpp/releases/download/b13004/...` y modelos GGUF de Hugging Face | Solo cuando el usuario descarga el modelo de lenguaje local para los detalles de la reunión | — | `llama-server.exe` + DLLs, un modelo GGUF | HTTPS; **SHA-256 y tamaño fijados** ([`DetailsCatalog`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs), comprobados en [`DetailsSetup`](../../../../src/Earshot.Core/Details/DetailsSetup.cs)) | — |
| 8 | `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com` | Solo cuando el usuario eligió un proveedor y guardó una clave | **Texto de la transcripción, vocabulario**, la clave de API | Detalles generados | HTTPS + lista de hosts permitidos + puerto predeterminado impuestos por el handler `Guard`; clave ocultada en los mensajes de error | Las redirecciones las sigue el handler interno, por debajo del Guard (ver Por dentro) |
| 9 | `127.0.0.1:<random port>` (llama-server) | Mientras se escriben los detalles con el modelo local, o se detectan tareas con él (`TaskModels`, detenido cuando termina la reunión) | Texto de la transcripción | Detalles generados, tareas | Solo loopback, clave de un solo uso, `--offline` | Puerto elegido con "enlazar al 0 y luego cerrar" (ver Por dentro) |
| 10 | Los mismos tres hosts de proveedores, a través del mismo cliente `ApiDetails` (`TaskModels.CreateAsync`) | Solo con `TaskDetection.Enabled` y un proveedor: cada `TaskDetection.IntervalSeconds` (15 s) mientras se graba una reunión, y una vez sobre su transcripción final | **Las líneas recién transcritas** y los `ContextMinutes` (2) anteriores, el título de la reunión, los títulos de las tareas ya encontradas, los nombres y palabras clave de los proyectos del usuario, la clave de API | Tareas (JSON según `TaskPrompt.Schema()`) | El mismo Guard, HTTPS y ocultación de la clave que en la fila 8 | Con el valor por defecto `TaskDetection.Provider = "summaries"`, el proveedor es el elegido para los resúmenes con IA: elegir allí un proveedor también envía texto de la reunión en vivo en cuanto se activa la detección |

Lo que **no** existe en el código: telemetría, informes de fallos, analítica, cuentas, comprobación de licencias,
configuración remota. Ningún camino del código envía audio a ningún sitio.

> ⚠️ **Cuidado.** `CONTRIBUTING.md` ("nada sale de la máquina salvo las descargas de modelos y la búsqueda de
> actualizaciones") y la lista de alcance de `SECURITY.md` son más estrechos que el README: no mencionan los
> proveedores de IA opcionales, la descarga de CUDA ni llama.cpp. La lista de *Privacy and consent* del README es
> la completa.

### Por dentro: el camino de la actualización

El camino de la actualización es el más poderoso: sustituye el propio programa, automáticamente, por defecto.
[`UpdateService.DownloadFileAsync`](../../../../src/Earshot.Core/Updates/UpdateService.cs):

```csharp
if (asset.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("Updates must be downloaded over HTTPS.");
}

SafeFile.TryDelete(target);

string? expectedHash = null;
if (checksum is not null)
{
    if (checksum.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Update checksums must be downloaded over HTTPS.");
    }

    // A published checksum that cannot be read is a failed check, never a skipped one.
    var checksumText = await _http.GetStringAsync(checksum, cancellationToken);
    expectedHash = ParseChecksum(checksumText)
        ?? throw new InvalidDataException("The update's published SHA-256 checksum could not be read.");
}
// ... download to target with FileMode.CreateNew, at most MaxDownloadBytes, hashing while writing ...
if (expectedHash is not null && !actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
{
    SafeFile.TryDelete(target);
    throw new InvalidDataException("Downloaded update does not match its published SHA-256 checksum.");
}
```

Qué frustra cada comprobación:

| Comprobación | Frustra |
|---|---|
| Solo HTTPS (archivo y checksum) | Que un atacante en la red sustituya el archivo en tránsito |
| SHA-256 frente al `.sha256` publicado | Una descarga truncada o corrupta; un archivo sustituido en un mirror/CDN sin sustituir el checksum |
| Checksum ilegible = fallo (commit `babb5a0`) | Que un atacante capaz de estropear el archivo de checksum haga que la comprobación se omita en silencio |
| `MaxDownloadBytes` = 512 MB | Llenar el disco |
| `FileMode.CreateNew` sobre un `.new` recién borrado | Escribir en un archivo que otro creó de antemano |
| `Swap` rechaza enlaces, renombra con rollback | Sustituir el destino de un enlace simbólico; quedarse sin un exe que funcione |

Lo que **no** frustra: cualquiera capaz de **publicar una release** en el repositorio (un token de GitHub robado,
un paso de CI comprometido con `contents: write`) puede publicar un exe y un `.sha256` que coincidan. La firma de
código añadiría una comprobación independiente solo si el actualizador verificara la firma, y hoy no lo hace (y la
firma aún no está activa). `Updates.Repository` en `config.json` también decide de dónde vienen las
actualizaciones; cambiarlo exige escribir los ajustes del usuario, que es la frontera del mismo usuario descrita
más abajo.

### Por dentro: el guardián de los proveedores de IA

[`ApiDetails`](../../../../src/Earshot.Core/Details/ApiDetails.cs) construye un único `HttpClient` para los SDKs
de los proveedores, con un `DelegatingHandler` delante:

```csharp
private sealed class Guard(Uri? testServer) : DelegatingHandler
{
    public HttpStatusCode? LastStatus { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
        {
            throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
        }
        // ... (tests: rewrite to the local fake server) ...
        var response = await base.SendAsync(request, cancellationToken);
        LastStatus = response.IsSuccessStatusCode ? null : response.StatusCode;
        return response;
    }
}
```

- Una **lista de permitidos** (solo estos tres hosts, HTTPS, puerto 443) en lugar de una lista de bloqueados: haga
  lo que haga un SDK internamente (telemetría, otra URL base sacada de una variable de entorno), no puede enviar la
  clave ni la transcripción a ningún otro sitio a través de este cliente.
- Los errores pasan por `Redact`: la clave exacta se sustituye por `[key]`, luego cualquier cosa que parezca una
  clave (`sk-...`, `AIza...`, `x-api-key...`), y después el mensaje se corta a 400 caracteres.
- La propia clave se guarda con `CredWriteW` como credencial genérica con `CRED_PERSIST_LOCAL_MACHINE` ("nunca
  viaja a otros equipos con el perfil"), cifrada por Windows para el usuario
  ([`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)); solo se muestran `…` y los 4 últimos
  caracteres.

Límites: el Guard solo ve la **primera** petición. El `SocketsHttpHandler` interno sigue las redirecciones HTTP
por su cuenta (su comportamiento predeterminado), así que una redirección de un host permitido a otro host no
volvería a pasar por el Guard. .NET quita la cabecera `Authorization` en una redirección así, pero los proveedores
que envían la clave en una cabecera propia no están cubiertos por esa regla. Hace falta que un host permitido
envíe la redirección, así que el riesgo práctico es bajo; está anotado en los hallazgos. Una clave leída de vuelta
en un `string` de .NET no se puede borrar de la memoria.

### Por dentro: el servidor local del modelo de lenguaje

[`LlamaServer`](../../../../src/Earshot.Core/Details/LlamaServer.cs) ejecuta `llama-server.exe`, un servidor
HTTP, en la propia máquina del usuario. Un servidor HTTP es una puerta; el código la estrecha:

| Medida | Código | Contra |
|---|---|---|
| `--host 127.0.0.1` | Argumentos | Otras máquinas de la red |
| Un puerto aleatorio | `FreePort()`: un `TcpListener` en el puerto 0, leer su puerto, cerrarlo | Colisiones de puerto fijo y que lo adivinen |
| Una clave de un solo uso (24 bytes aleatorios, en hex) | `RandomNumberGenerator.GetBytes(24)`; el cliente envía `Authorization: Bearer <key>` | Otros programas locales que llamen al servidor |
| La clave en el **entorno** (`LLAMA_API_KEY`), no en la línea de comandos | "not on the command line, where other programs could read it" | Cualquier proceso que liste líneas de comandos |
| `--offline` | Argumentos | Que llama.cpp descargue cualquier cosa |
| `--no-webui`, `--no-slots`, `--parallel 1` | Argumentos | Endpoints y estado de más |
| Job object (`ChildProcessJob`) | Muere con Earshot | Un servidor huérfano escuchando después de que Earshot termine |
| Se inicia por lote y se detiene justo después | `DisposeAsync` mata el árbol de procesos | Tiempo de exposición |

Límites: entre el cierre del listener de sondeo y el momento en que llama-server enlaza el puerto, otro programa
local podría tomar ese puerto y hacerse pasar por el servidor; Earshot le enviaría entonces la transcripción (la
clave protege al servidor, no al cliente). Esto requiere código malicioso que ya se esté ejecutando como el
usuario, lo cual está fuera de alcance (ver más abajo).

### Por dentro: entregar una tarea a un agente

Una tarea sale de Earshot solo cuando el usuario hace clic en *Enviar* en su tarjeta ([`AgentHandoff`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs)).
La app copia el prompt y abre un enlace con el shell (`Process.Start` con `UseShellExecute`):
`codex://new?prompt=…&path=…`, `claude://code/new?…` o `claude://claude.ai/new?q=…`, cada valor codificado con
`Uri.EscapeDataString`. La app del agente se abre con el prompt **escrito y sin enviar**: el usuario lo lee y lo
envía allí. Una herramienta propia del usuario es un nombre y un enlace con `{prompt}`; antes de usarse, y cuando se
validan los ajustes, el enlace debe pasar `LinkProblem`:

```csharp
public static string? LinkProblem(string? link)
{
    if (string.IsNullOrWhiteSpace(link))
    {
        return "is empty";
    }

    if (link.Length > 2000)
    {
        return "is longer than 2000 characters";
    }

    if (!link.Contains("{prompt}", StringComparison.Ordinal))
    {
        return "must contain {prompt}";
    }

    if (Scheme(link) is not { } scheme)
    {
        return "must start with a scheme such as https: or myapp:";
    }

    return scheme is "file" ? "cannot open a file" : null;
}
```

El esquema debe tener dos letras o más (`^([A-Za-z][A-Za-z0-9+.-]+):`), así que `C:\Windows\notepad.exe {prompt}` (una
letra de unidad) y `notepad.exe {prompt}` (sin esquema) se rechazan igual que `file:`: el shell los ejecutaría como
programas. Lo que no rechaza: cualquier otro esquema que un programa haya registrado en el equipo. Por eso, el enlace
de una herramienta es como `OnSessionComplete`: quien puede escribir `config.json` elige lo que abre un clic.

### Por dentro: MCP, dejar que un agente lea las reuniones

`earshot mcp` ([`McpServer`](../../../../src/Earshot.Core/Output/McpServer.cs)) habla JSON-RPC por
**stdin/stdout** con el agente que lo inició: no hay ningún puerto de red. Sus herramientas (`search_meetings`,
`list_meetings`, `read_meeting`, `recording_status`) se declaran con:

```csharp
private static JsonObject ReadOnly() => new() { ["readOnlyHint"] = true, ["openWorldHint"] = false };
```

(indicaciones al cliente de que las herramientas no cambian nada y no tocan el mundo exterior). Con la detección de
tareas activada (`tasksEnabled`, leído de `config.json` en cada llamada) aparecen tres herramientas más, también de
solo lectura: `live_transcript` lee el `live.md` que indica `status.json` (`Tasks.LiveTranscript`), solo mientras el
grabador está al día y grabando; `list_tasks` y `get_task` leen los archivos de tareas. `get_task` cita las líneas
alrededor de una tarea a partir de su transcripción solo cuando esa transcripción está dentro de la carpeta de
transcripciones, y a partir de la transcripción en vivo solo para una tarea de la reunión que sigue en curso (commit
`94c0968`). La ruta en vivo en sí se toma de `status.json` tal cual.
`read_meeting` pasa por [`TranscriptLibrary.Read`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs):

```csharp
var root = System.IO.Path.GetFullPath(transcriptsDir);
var full = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(path) ? path : System.IO.Path.Combine(root, path));
var inside = full.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
if (!inside || MeetingSummary.IsSummary(full) || Entry(new FileInfo(full), new MeetingFilter()) is not { } meeting)
{
    return null;
}
```

Un agente que pida `..\..\Windows\win.ini` o cualquier ruta absoluta no recibe nada: la ruta normalizada debe estar
**dentro** de la carpeta de transcripciones (el separador después de la raíz impide que `Transcripts-old`
coincida con `Transcripts`), no debe ser un resumen y debe poder interpretarse como una transcripción de Earshot.
La frontera real, sin embargo, es la decisión del usuario: una vez conectado, el agente puede leer **todas** las
reuniones, y un agente en la nube envía lo que lee a su proveedor (README: "That is your decision, one transcript
at a time").

---

## Riesgos locales

| Riesgo | Situación en el código |
|---|---|
| **Otros usuarios de Windows leyendo los datos** | Todos los datos están bajo el perfil del usuario (`%APPDATA%`, `%LOCALAPPDATA%`, `Documents`), cuyos permisos predeterminados excluyen a los demás usuarios no administradores. Earshot no establece **ninguna ACL explícita** (no hay `SetAccessControl` en ningún sitio): si el usuario apunta `Output.TranscriptsDir` u `Output.AudioDir` a una carpeta compartida (`C:\Shared`, una unidad de red), los archivos heredan los permisos de esa carpeta |
| **Sincronización de Documentos con la nube** | La carpeta de transcripciones predeterminada es `Documents\Earshot\Transcripts`. Si Windows hace copia de seguridad de *Documentos* en OneDrive, las transcripciones salen de la máquina a través de esa sincronización. Nada en el código ni en la documentación lo menciona (anotado en los hallazgos) |
| **Programas del mismo usuario** | Pueden leer cualquier archivo, leer la clave de API a través de la API del Administrador de credenciales, editar `config.json`, señalizar los eventos con nombre de Earshot (`Local\Earshot.*`: detener, saltar —que borra la reunión actual—, reintentar, pausar) o quedarse con su lock. Windows no ofrece ninguna frontera aquí; fuera de alcance |
| **`Output.OnSessionComplete`** | Ejecuta `cmd.exe /d /s /c "<command>"` oculto, con las rutas de la reunión en variables de entorno, durante hasta 30 min ([`SessionHook`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs)). Es una función, no un fallo, pero significa que `config.json` es código: quien pueda escribirlo puede ejecutar comandos al final de cada reunión |
| **`Updates.Repository`** | Lo mismo: un ajuste que decide de dónde viene el próximo ejecutable |
| **Logs y `status.json`** | Contienen metadatos por diseño. Sí contienen nombres de aplicaciones, nombres de archivo (con los títulos de las reuniones por defecto), rutas (con el nombre del usuario), mensajes de excepción y, con los detalles de la reunión activados, el asunto y las etiquetas generados ([Soporte](../05-operations/04-support-and-troubleshooting.md)). La parte de tareas de `status.json` (`TaskDetectionStatus`) son solo conteos y rutas; el detector registra una tarea por su id |
| **Listas de tareas, `live.md`, globos, portapapeles** | Los archivos de tareas y `live.md` son archivos normales, como las transcripciones (`live.md` se reescribe en cada pasada en vivo, en la carpeta de la grabación). El globo *Task detected* muestra el título de la tarea. Cada *Enviar* o *Copiar* pone el prompt (con su cita) en el portapapeles, donde el historial del portapapeles de Windows puede conservarlo |
| **Extracción del single-file** | El paquete autocontenido extrae algunas DLLs nativas a una carpeta temporal por usuario en el primer arranque ([Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md)); un programa del mismo usuario podría plantar DLLs allí. Alcance del mismo usuario |
| **Archivos temporales del instalador** | `path.ps1` se extrae a la carpeta privada de plugins de NSIS y se ejecuta con `-ExecutionPolicy Bypass`; alcance del mismo usuario |
| **Borrado de datos** | La retención nunca borra reuniones fallidas; el desinstalador nunca borra transcripciones; `cleanup` tiene un `--dry-run` y se detiene ante una opción mal escrita (commit `95406e0`) |
| **Configuración de otros programas** | `earshot connect` añade una entrada, `earshot`, a la configuración de Claude y de Codex, solo por un comando o un clic del usuario (la primera ejecución no da por supuesto ningún asistente). El resto del archivo se queda, se guarda una copia al lado, y un archivo que Earshot no puede leer se deja como está; quitarlo o desinstalar saca solo la entrada de esta instalación ([Skill para agentes](../03-modules/agent-skill.md#conectar-claude-y-codex-earshot-connect)) |
| **Huellas de voz** | `voices.json` guarda embeddings de las personas que hablan; se queda en local y se borra con "Also delete settings, models, voices and recordings" al desinstalar |

---

## Fuera de alcance (por diseño)

- **Malware que se ejecuta como el usuario o como administrador.** Puede leer el micrófono y cualquier archivo por
  sí mismo; Earshot no puede protegerse de él, y ninguna aplicación de escritorio puede.
- **Acceso físico** a un PC desbloqueado, o un disco sin cifrar robado (BitLocker es tarea del usuario/del
  sistema operativo).
- **Las plataformas de reuniones** (Teams, Meet, Zoom) y sus propias grabaciones.
- **Lo que el usuario hace con una transcripción** después de escrita: compartirla, pegarla en un asistente de
  chat, el comando `OnSessionComplete` que escribió, la política de datos del propio proveedor de IA.
- **El consentimiento de los demás participantes.** Earshot no puede saberlo; el README le dice al usuario que los
  informe y que cumpla el RGPD, la LGPD y las leyes de consentimiento de grabación.

---

## Resumen

| Área | Fuerte | Débil o abierto |
|---|---|---|
| Red | Sin telemetría; todas las conexiones por HTTPS; hosts de IA en lista de permitidos; llama.cpp offline y en loopback | Descargas de Whisper, diarización y VAD sin hash fijado |
| Integridad del código | Hashes fijados para CUDA y llama.cpp; checksum de la actualización obligatorio cuando se publica | Instalación automática por defecto; checksum de la misma release; sin verificación de firma; firma no activa |
| Datos locales | Todo bajo el perfil del usuario; logs con metadatos por diseño; comprobación estricta de rutas en MCP | Sin ACL explícitas; Documentos puede sincronizarse con la nube; los logs llevan títulos y asuntos generados; títulos de tareas en los globos |
| Detección de tareas | Apagada por defecto; posible con el modelo local; nada se envía a un agente sin un clic; enlaces de herramientas comprobados | Con un proveedor, el texto de la reunión sale cada pocos segundos; se acepta cualquier esquema registrado en el enlace de una herramienta |
| Secretos | Claves de API en el Administrador de credenciales, persistencia local a la máquina, errores ocultando la clave | Clave guardada como string de .NET; comportamiento de las redirecciones por debajo del Guard |

---

## Autoevaluación

1. ¿Por qué el camino de la actualización es el acceso a la red más sensible?
   <details><summary>Respuesta</summary>Descarga e instala ejecutables automáticamente por defecto (<code>Updates.AutoInstall</code>), sustituyendo el programa que tiene el micrófono y todas las reuniones.</details>
2. ¿Contra qué protege la comprobación del `.sha256`, y contra qué no?
   <details><summary>Respuesta</summary>Contra la corrupción y la manipulación entre GitHub y el usuario (y un archivo sustituido sin un checksum que coincida). No contra una release comprometida, porque el checksum lo publica la misma release.</details>
3. ¿Qué descargas tienen hashes fijados en el código y cuáles no?
   <details><summary>Respuesta</summary>Fijados: los paquetes de CUDA y el servidor y los modelos de lenguaje de llama.cpp. Sin fijar: los modelos Whisper y de diarización (solo comprobación de tamaño) y el modelo VAD.</details>
4. ¿En qué se diferencia el Guard de una lista de bloqueados, y por qué es mejor aquí?
   <details><summary>Respuesta</summary>Solo permite tres hosts HTTPS en el puerto predeterminado y rechaza todo lo demás, así que un comportamiento o una configuración desconocidos de un SDK no pueden enviar la clave ni la transcripción a ningún sitio nuevo.</details>
5. ¿Por qué la clave de llama-server se pasa en una variable de entorno?
   <details><summary>Respuesta</summary>Las líneas de comandos de los procesos las pueden leer otros programas; el bloque de entorno de otro proceso es mucho más difícil de leer, y el comentario del código dice exactamente eso.</details>
6. ¿Qué impide que un cliente MCP lea `C:\Windows\win.ini` a través de `read_meeting`?
   <details><summary>Respuesta</summary><code>TranscriptLibrary.Read</code> normaliza la ruta y exige que empiece por la carpeta de transcripciones más un separador, que no sea un resumen y que se pueda interpretar como una transcripción de Earshot.</details>
7. ¿Por qué los programas del mismo usuario están "fuera de alcance", y qué ajustes de Earshot hacen que esa frontera importe?
   <details><summary>Respuesta</summary>Windows les da los mismos permisos que a Earshot, así que ninguna medida a nivel de aplicación los detiene. <code>OnSessionComplete</code> y <code>Updates.Repository</code> convierten el acceso de escritura a <code>config.json</code> en ejecución de código (y <code>TaskDetection.Tools</code>, en lo que abre un clic).</details>
8. ¿Por qué `LinkProblem` rechaza `C:\Windows\notepad.exe {prompt}` aunque sea una ruta válida?
   <details><summary>Respuesta</summary>El enlace se abre con el shell, que ejecutaría una ruta o un programa. Solo se aceptan enlaces con un esquema de dos letras o más (no una letra de unidad), distinto de <code>file:</code>, y con <code>{prompt}</code>.</details>

📚 Para profundizar:
[Modelado de amenazas de OWASP](https://owasp.org/www-community/Threat_Modeling) ·
[Modelado de amenazas de Microsoft](https://learn.microsoft.com/azure/security/develop/threat-modeling-tool) ·
[Redirecciones de `HttpClientHandler`](https://learn.microsoft.com/dotnet/api/system.net.http.httpclienthandler.allowautoredirect) ·
[`CredWriteW` del Administrador de credenciales](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credwritew) ·
[Anotaciones de herramientas de MCP](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)
