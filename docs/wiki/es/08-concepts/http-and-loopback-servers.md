# HTTP y servidores loopback

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** HTTP es el protocolo de petición/respuesta que usan los programas para hablar sobre TCP, y un
> servidor *loopback* es uno que escucha solo en `127.0.0.1`, la dirección que nunca sale del equipo; eso lo hace
> accesible solo para los programas locales, pero todavía no *privado*: sigue haciendo falta un token secreto para
> dejar fuera a los demás programas locales.

## El problema que resuelve

Earshot habla HTTP en dos situaciones muy distintas:

1. **Con un programa del mismo equipo.** El modelo de lenguaje local se ejecuta en un proceso aparte,
   `llama-server.exe`, que solo habla HTTP. Earshot tiene que llegar a él, pero nadie más debería: ni otros equipos
   de la Wi-Fi, ni otros usuarios del PC, ni una página web abierta en el navegador.
2. **Con servidores de internet**: los proveedores de IA (con la clave de API del usuario), Hugging Face y GitHub
   (descargas), la API de GitHub (actualizaciones). Aquí los riesgos son distintos: el tráfico cruza redes, y la
   clave solo debe llegar siempre al servidor correcto.

## Analogía

> 💡 **Analogía.** HTTP es un formulario estándar que rellenas y deslizas por debajo de una puerta ("POST /tokenize,
> aquí está mi texto"), y un formulario estándar que recibes de vuelta ("200 OK, aquí están los tokens").
>
> Un servidor **loopback** es una puerta *dentro de tu propia casa*: nadie desde la calle puede llegar a ella. Pero
> todos los que están **dentro** de la casa (tus otros programas, una página web de visita ejecutándose en tu
> navegador) pueden seguir deslizando un formulario por debajo. Así que además pones en la puerta una **cerradura con
> un código de un solo uso**, y solo el programa que arrancó el servidor conoce el código.
>
> Dónde deja de funcionar: un programa que se ejecuta como tú podría, en principio, leer el código de la memoria o
> del entorno del proceso del servidor. La cerradura detiene el acceso casual y el remoto, no a un malware que ya
> está en la casa.

## Cómo funciona

### HTTP en cinco líneas

Una petición HTTP es texto (en HTTP/1.1) enviado por una conexión TCP:

```
POST /v1/chat/completions HTTP/1.1          ← método, ruta, versión
Host: 127.0.0.1:52114                       ← cabeceras
Authorization: Bearer 9f3c…e1               ← (la clave de un solo uso de Earshot; ilustrativa)
Content-Type: application/json

{"messages":[…],"temperature":0.2,…}        ← cuerpo
```

La respuesta tiene un **código de estado** (`200 OK`, `401 Unauthorized`, `404 Not Found`,
`429 Too Many Requests`, `503 Service Unavailable`…), cabeceras y un cuerpo. En .NET, `HttpClient` construye y envía
las peticiones; `HttpListener` (o ASP.NET Core) las recibe.

### Direcciones, interfaces y puertos

| Dirección | Significado |
|---|---|
| `127.0.0.1` (IPv4), `::1` (IPv6) | **Loopback**: el propio equipo. Los paquetes nunca tocan una tarjeta de red. |
| `localhost` | Un nombre que se resuelve a loopback. |
| `0.0.0.0` | "Todas las interfaces": accesible también desde la red (si el firewall lo permite). |
| `192.168.x.x` etc. | Una interfaz de red real. |

Un servidor se **vincula** (bind) a una dirección y a un **puerto** (0–65535). El `llama-server` de Earshot se
arranca con `--host 127.0.0.1`, así que está vinculado solo a loopback: una conexión desde otro equipo ni siquiera
puede llegar a él.

El **puerto 0** significa "cualquier puerto libre": el sistema operativo elige uno de su **rango efímero**. Earshot
usa ese truco para encontrar un puerto libre y luego se lo da a llama-server
([`LlamaServer.FreePort`](../../../../src/Earshot.Core/Details/LlamaServer.cs)):

```csharp
private static int FreePort()
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    return ((IPEndPoint)listener.LocalEndpoint).Port;
}
```

> ⚠️ **Cuidado.** Entre que se cierra este listener y llama-server se vincula al puerto, otro programa podría
> quedárselo (una pequeña condición de carrera). Entonces llama-server no consigue arrancar y Earshot informa de
> "llama.cpp stopped while loading the model" junto con su log. El helper de pruebas `FakeHttpServer` resuelve la
> misma carrera reintentando con un puerto nuevo hasta 10 veces.

### Por qué loopback no basta: ¿quién más es "local"?

| Quién | ¿Puede llegar a `127.0.0.1:port`? | Qué lo detiene |
|---|---|---|
| Otro equipo | No | Vinculado solo a loopback. |
| Otro usuario de Windows en el mismo PC | Sí (loopback lo comparten todas las sesiones) | La **clave de un solo uso**. |
| Otro programa del mismo usuario | Sí | La clave (salvo que la lea del proceso). |
| Una página web en tu navegador | Puede intentar enviar peticiones a `http://127.0.0.1:…` | La clave: la página no puede conocerla. |

Así que Earshot añade un **bearer token**: `LlamaServer` genera 24 bytes aleatorios por ejecución
(`RandomNumberGenerator.GetBytes(24)`, escritos como 48 caracteres hexadecimales), se los da a llama-server en la
variable de entorno `LLAMA_API_KEY` y envía `Authorization: Bearer <key>` en cada petición. Sin ella, llama-server
responde `401`. La clave es nueva en cada ejecución y nunca se guarda, así que incluso una filtrada no sirve de nada
después del lote.

Otras medidas en el mismo espíritu: `--offline` (el servidor nunca descarga nada), `--no-webui` (no se sirve ninguna
página de chat), `--no-slots` (sin endpoint de monitorización), y el servidor **solo existe durante el lote**: se
mata justo después, y también si Earshot muere, mediante un [job object](job-objects.md).

```mermaid
flowchart LR
    subgraph PC["Este equipo"]
        E["Earshot<br/>(conoce la clave)"] -->|"Bearer clave ✓"| L["llama-server<br/>127.0.0.1:52114"]
        O["Otro programa local<br/>o página web"] -.->|"sin clave → 401"| L
    end
    N["Otro equipo"] -.->|"no puede conectarse<br/>(solo loopback)"| L
```

### HTTPS para internet

En internet, Earshot solo usa **HTTPS**: HTTP dentro de **TLS**, que cifra el tráfico y demuestra la identidad del
servidor con un certificado para su nombre de host. Esa prueba solo vale tanto como el nombre de host que pides; por
eso, para las claves de API, Earshot además **restringe con qué nombres de host** hablará.

### Handlers: un pipeline bajo `HttpClient`

`HttpClient` envía cada petición a través de una cadena de `HttpMessageHandler`. Un `DelegatingHandler` se coloca en
la cadena, ve cada petición (y respuesta), y puede cambiarla, registrarla en el log o **rechazarla** antes de pasarla
a su `InnerHandler` (al final, un `SocketsHttpHandler` que abre la conexión).

El `ApiDetails.Guard` de Earshot es uno de esos handlers. A los SDK de los proveedores se les da el propio
`HttpClient` de Earshot, así que cada petición que hacen (sea cual sea la URL que calcularon) pasa por él
([`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs)):

```csharp
if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
{
    throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
}
```

```mermaid
flowchart LR
    SDK["SDK del proveedor<br/>(construye la petición con la clave)"] --> HC["HttpClient"]
    HC --> G{"Guard<br/>¿https? ¿host permitido?<br/>¿puerto 443?"}
    G -->|no| X["GuardException<br/>(la petición nunca se envía)"]
    G -->|sí| S["SocketsHttpHandler"] --> P["api.openai.com"]
```

Hosts permitidos: `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com`. Esto neutraliza, por
ejemplo, una variable de entorno `OPENAI_BASE_URL` que apunte a otro sitio
([Variables de entorno](environment-variables.md)).

### Timeouts y tiempo de vida de las conexiones

- `HttpClient.Timeout` limita una petición entera. Earshot usa 20 minutos para el servidor local (una petición en el
  procesador con un modelo grande puede ser lenta), 5 minutos para los proveedores e infinito para las descargas de
  varios GB (que en su lugar informan del progreso, y fallan cuando no llega nada durante un minuto).
- `SocketsHttpHandler.PooledConnectionLifetime = 5 min` (proveedores y actualizaciones) hace que las conexiones del
  pool de larga duración se cierren y se reabran de vez en cuando, para que se note un cambio de DNS.

### Probar código HTTP sin internet

Las pruebas de Earshot ejecutan los SDK **reales** de los proveedores contra un servidor falso en loopback:
[`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs) es un `HttpListener` en
`http://localhost:<free port>/` que registra cada petición (ruta, cabeceras, cuerpo JSON) y responde en el formato
del proveedor. El `Guard` comprueba primero el host **real** y solo después reescribe la petición hacia el falso, así
que una petición que llega al falso demuestra que iba dirigida a un host permitido
([Pruebas automatizadas](automated-tests.md)).

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`LlamaServer`](../03-modules/core-details.md#llamaserver) | Arranca un servidor HTTP loopback (llama-server) en un puerto libre con una bearer key de un solo uso; consulta `GET /health`; `POST /tokenize`; `POST /v1/chat/completions`. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) y su `Guard` | HTTPS solo hacia tres hosts permitidos; recuerda el último código de estado para explicar los fallos. |
| [`DetailsSetup`](../03-modules/core-details.md#detailssetup), [`HashedDownload`](../03-modules/core-shared.md), `ModelDownloader`, `CudaRuntime` | Hacen streaming de descargas HTTPS grandes. Todos menos los modelos Whisper, de diarización y el VAD comprueban su SHA-256 ([Hash criptográfico](cryptographic-hash.md)); `ModelDownloader` continúa una descarga interrumpida con la cabecera `Range` ("envía desde el byte N"), a la que el servidor responde con `206 Partial Content`. |
| [`UpdateService`](../03-modules/core-updates.md) | Pregunta a la API de GitHub (`https://api.github.com/repos/…/releases`) si hay versiones nuevas. |
| [`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs) | `HttpListener` loopback que hace de proveedores (y de GitHub) en las pruebas. |

No es HTTP: el servidor MCP habla JSON-RPC por **stdin/stdout** ([JSON-RPC y MCP](json-rpc-and-mcp.md)), y el
grabador y la app tampoco usan HTTP entre ellos ([Comunicación entre procesos](inter-process-communication.md)).

## 🧪 Pruébalo

> 🧪 **Un servidor loopback con una clave de un solo uso**, en un solo archivo. Guárdalo como `loopback.cs` y ejecuta
> `dotnet run loopback.cs`:
>
> ```csharp
> using System.Net;
> using System.Net.Http.Headers;
> using System.Net.Sockets;
> using System.Security.Cryptography;
>
> // 1. A free port, the way LlamaServer.FreePort finds one.
> int port;
> using (var probe = new TcpListener(IPAddress.Loopback, 0)) { probe.Start(); port = ((IPEndPoint)probe.LocalEndpoint).Port; }
> var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
> Console.WriteLine($"Port {port}, key {key[..6]}…");
>
> // 2. A tiny server on 127.0.0.1 that wants "Authorization: Bearer <key>".
> var listener = new HttpListener();
> listener.Prefixes.Add($"http://127.0.0.1:{port}/");
> listener.Start();
> _ = Task.Run(async () =>
> {
>     while (listener.IsListening)
>     {
>         var ctx = await listener.GetContextAsync();
>         var ok = ctx.Request.Headers["Authorization"] == $"Bearer {key}";
>         ctx.Response.StatusCode = ok ? 200 : 401;
>         await using (var w = new StreamWriter(ctx.Response.OutputStream)) await w.WriteAsync(ok ? "hello, owner" : "who are you?");
>     }
> });
>
> // 3. A client without and with the key.
> using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
> var anonymous = await http.GetAsync("health");
> Console.WriteLine($"Without key: {(int)anonymous.StatusCode} {await anonymous.Content.ReadAsStringAsync()}");
> http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
> var owner = await http.GetAsync("health");
> Console.WriteLine($"With key:    {(int)owner.StatusCode} {await owner.Content.ReadAsStringAsync()}");
> listener.Stop();
> ```
>
> Mientras se ejecuta, `Get-NetTCPConnection -State Listen | Where-Object LocalAddress -eq 127.0.0.1` lista los
> listeners loopback de tu PC (verás otros: muchos programas usan el mismo patrón).

> 🧪 **Observa la idea de la lista de hosts permitidos**: en un `DelegatingHandler`, rechaza todo lo que no sea HTTPS
> hacia un host concreto, después llama a
> `new HttpClient(new MyGuard { InnerHandler = new SocketsHttpHandler() }).GetAsync("http://example.com")` y mira
> cómo lanza una excepción antes de abrir ninguna conexión.

## Para profundizar

- 📚 [MDN: Generalidades del protocolo HTTP](https://developer.mozilla.org/docs/Web/HTTP/Overview) y
  [Códigos de estado de respuesta HTTP](https://developer.mozilla.org/docs/Web/HTTP/Status).
- 📚 [RFC 9110: HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110) y
  [RFC 6750: uso de bearer tokens](https://www.rfc-editor.org/rfc/rfc6750).
- 📚 [Microsoft Learn: controladores de mensajes de HttpClient](https://learn.microsoft.com/aspnet/web-api/overview/advanced/httpclient-message-handlers)
  y [Directrices para usar HttpClient](https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines).
- 📚 [README del servidor de llama.cpp](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md)
  (`--host`, `--port`, `--api-key` / `LLAMA_API_KEY`, endpoints).
- Relacionado: [Modelos de lenguaje grandes](large-language-models.md), [Proceso y thread](process-and-thread.md),
  [Job objects](job-objects.md), [Administrador de credenciales](credential-manager.md).

## Autoevaluación

1. llama-server escucha en `127.0.0.1`. ¿Por qué Earshot sigue necesitando una clave?
   <details><summary>Respuesta</summary>Loopback solo deja fuera a otros equipos. Otros usuarios del mismo PC, otros
   programas y páginas web del navegador pueden seguir enviando peticiones a `127.0.0.1`. La bearer key de un solo
   uso, que solo conoce Earshot, hace que el servidor solo le responda a Earshot.</details>

2. ¿Qué hace vincular un `TcpListener` al puerto 0, y cuál es el pequeño riesgo en cómo lo usa Earshot?
   <details><summary>Respuesta</summary>El sistema operativo elige un puerto efímero libre. Earshot lo lee y cierra
   el listener antes de que llama-server se vincule a él, así que otro programa podría quedarse el puerto entre
   medias; llama-server entonces no conseguiría arrancar.</details>

3. ¿Por qué Earshot pasa la clave en la variable de entorno `LLAMA_API_KEY` en lugar de con `--api-key` en la línea
   de comandos?
   <details><summary>Respuesta</summary>Las líneas de comandos son fáciles de leer para otros programas (el
   Administrador de tareas las muestra). El entorno está menos expuesto (aunque los procesos del mismo usuario con
   suficiente acceso siguen pudiendo leerlo).</details>

4. ¿Qué es un `DelegatingHandler`, y cómo usa Earshot uno para proteger las claves de API?
   <details><summary>Respuesta</summary>Un eslabón de la cadena de handlers de `HttpClient` que ve cada petición. El
   `Guard` de Earshot se entrega a cada SDK de proveedor a través del propio `HttpClient` de Earshot, y lanza una
   excepción antes de enviar cualquier petición que no sea HTTPS en el puerto 443 hacia uno de los hosts de los tres
   proveedores.</details>

5. ¿Cómo pueden las pruebas usar los SDK reales de los proveedores sin enviar nada a internet, y aun así demostrar
   que la comprobación de host funciona?
   <details><summary>Respuesta</summary>Un `FakeHttpServer` (`HttpListener` en localhost) hace de proveedor. El
   `Guard` comprueba primero el host real y después reescribe la URL hacia el falso; una petición que llega al falso,
   por tanto, iba dirigida a un host permitido.</details>
