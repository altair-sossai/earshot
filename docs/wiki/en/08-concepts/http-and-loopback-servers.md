# HTTP and loopback servers

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** HTTP is the request/response protocol programs use to talk over TCP, and a *loopback*
> server is one that listens only on `127.0.0.1`, the address that never leaves the computer — which makes it
> reachable by local programs only, but not yet *private*: a secret token is still needed to keep other local
> programs out.

## The problem it solves

Earshot talks HTTP in two very different situations:

1. **To a program on the same computer.** The local language model runs in a separate process,
   `llama-server.exe`, which only speaks HTTP. Earshot must reach it, but nobody else should: not other
   computers on the Wi-Fi, not other users of the PC, not a web page open in the browser.
2. **To servers on the internet**: the AI providers (with the user's API key), Hugging Face and GitHub
   (downloads), the GitHub API (updates). Here the risks are different: the traffic crosses networks, and the
   key must only ever reach the right server.

## Analogy

> 💡 **Analogy.** HTTP is a standard form you fill in and slide under a door ("POST /tokenize, here is my
> text"), and a standard form you get back ("200 OK, here are the tokens").
>
> A **loopback** server is a door *inside your own house*: nobody from the street can reach it. But everyone
> **inside** the house — your other programs, a visiting web page running in your browser — can still slide a
> form under it. So you also put a **lock with a one-time code** on the door, and only the program that started
> the server knows the code.
>
> Where it stops working: a program running as you could, in principle, read the code from the server
> process's memory or environment. The lock stops casual and remote access, not malware already in the house.

## How it works

### HTTP in five lines

An HTTP request is text (for HTTP/1.1) sent over a TCP connection:

```
POST /v1/chat/completions HTTP/1.1          ← method, path, version
Host: 127.0.0.1:52114                       ← headers
Authorization: Bearer 9f3c…e1               ← (Earshot's one-time key; illustrative)
Content-Type: application/json

{"messages":[…],"temperature":0.2,…}        ← body
```

The response has a **status code** (`200 OK`, `401 Unauthorized`, `404 Not Found`, `429 Too Many Requests`,
`503 Service Unavailable`…), headers and a body. In .NET, `HttpClient` builds and sends requests;
`HttpListener` (or ASP.NET Core) receives them.

### Addresses, interfaces and ports

| Address | Meaning |
|---|---|
| `127.0.0.1` (IPv4), `::1` (IPv6) | **Loopback**: the computer itself. Packets never touch a network card. |
| `localhost` | A name that resolves to loopback. |
| `0.0.0.0` | "All interfaces": reachable from the network too (if the firewall allows). |
| `192.168.x.x` etc. | A real network interface. |

A server **binds** to an address and a **port** (0–65535). Earshot's `llama-server` is started with
`--host 127.0.0.1`, so it is bound only to loopback: a connection from another computer cannot even reach it.

**Port 0** means "any free port": the operating system picks one from its **ephemeral range**. Earshot uses
that trick to find a free port, then gives it to llama-server
([`LlamaServer.FreePort`](../../../../src/Earshot.Core/Details/LlamaServer.cs)):

```csharp
private static int FreePort()
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    return ((IPEndPoint)listener.LocalEndpoint).Port;
}
```

> ⚠️ **Watch out.** Between closing this listener and llama-server binding the port, another program could take
> it (a small race). Then llama-server fails to start and Earshot reports "llama.cpp stopped while loading the
> model" with its log. The test helper `FakeHttpServer` handles the same race by retrying with a new port up to
> 10 times.

### Why loopback is not enough: who else is "local"?

| Who | Can reach `127.0.0.1:port`? | What stops them |
|---|---|---|
| Another computer | No | Bound to loopback only. |
| Another Windows user on the same PC | Yes (loopback is shared by all sessions) | The **one-time key**. |
| Another program of the same user | Yes | The key (unless it reads it from the process). |
| A web page in your browser | It can try to send requests to `http://127.0.0.1:…` | The key: the page cannot know it. |

So Earshot adds a **bearer token**: `LlamaServer` generates 24 random bytes per run
(`RandomNumberGenerator.GetBytes(24)`, written as 48 hex characters), gives them to llama-server in the
`LLAMA_API_KEY` environment variable, and sends `Authorization: Bearer <key>` on every request. Without it,
llama-server answers `401`. The key is new every run and never stored, so even a leaked one is useless after
the batch.

Other measures in the same spirit: `--offline` (the server never downloads anything), `--no-webui` (no chat
page served), `--no-slots` (no monitoring endpoint), and the server **only exists during the batch** — it is
killed right after, and also if Earshot dies, by a [job object](job-objects.md).

```mermaid
flowchart LR
    subgraph PC["This computer"]
        E["Earshot<br/>(knows the key)"] -->|"Bearer key ✓"| L["llama-server<br/>127.0.0.1:52114"]
        O["Other local program<br/>or web page"] -.->|"no key → 401"| L
    end
    N["Another computer"] -.->|"cannot connect<br/>(loopback only)"| L
```

### HTTPS for the internet

On the internet, Earshot only uses **HTTPS**: HTTP inside **TLS**, which encrypts the traffic and proves the
server's identity with a certificate for its host name. That proof is only as good as the host name you ask
for — so for API keys Earshot also **restricts which host names** it will talk to.

### Handlers: a pipeline under `HttpClient`

`HttpClient` sends each request through a chain of `HttpMessageHandler`s. A `DelegatingHandler` sits in the
chain, sees every request (and response), and can change, log or **refuse** it before passing it on to its
`InnerHandler` (in the end, a `SocketsHttpHandler` that opens the connection).

Earshot's `ApiDetails.Guard` is such a handler. The providers' SDKs are given Earshot's own `HttpClient`, so
every request they make — whatever URL they computed — passes through it
([`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs)):

```csharp
if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
{
    throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
}
```

```mermaid
flowchart LR
    SDK["Provider SDK<br/>(builds request with key)"] --> HC["HttpClient"]
    HC --> G{"Guard<br/>https? allowed host?<br/>port 443?"}
    G -->|no| X["GuardException<br/>(request never sent)"]
    G -->|yes| S["SocketsHttpHandler"] --> P["api.openai.com"]
```

Allowed hosts: `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com`. This defeats, for
example, an `OPENAI_BASE_URL` environment variable pointing somewhere else
([Environment variables](environment-variables.md)).

### Timeouts and connection lifetime

- `HttpClient.Timeout` bounds a whole request. Earshot uses 20 minutes for the local server (a request on the
  processor with a big model can be slow), 5 minutes for the providers, and infinite for multi-GB downloads
  (which report progress instead, and fail when nothing arrives for a minute).
- `SocketsHttpHandler.PooledConnectionLifetime = 5 min` (providers and updates) makes long-lived pooled
  connections close and reopen now and then, so a DNS change is noticed.

### Testing HTTP code without the internet

Earshot's tests run the **real** provider SDKs against a fake server on loopback:
[`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs) is an `HttpListener` on
`http://localhost:<free port>/` that records each request (path, headers, JSON body) and replies in the
provider's format. The `Guard` checks the **real** host first and only then rewrites the request to the fake,
so a request reaching the fake proves it was addressed to an allowed host
([Automated tests](automated-tests.md)).

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`LlamaServer`](../03-modules/core-details.md#llamaserver) | Starts a loopback HTTP server (llama-server) on a free port with a one-time bearer key; polls `GET /health`; `POST /tokenize`; `POST /v1/chat/completions`. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) and its `Guard` | HTTPS to three allowed hosts only; remembers the last status code to explain failures. |
| [`DetailsSetup`](../03-modules/core-details.md#detailssetup), [`HashedDownload`](../03-modules/core-shared.md), `ModelDownloader`, `CudaRuntime` | Stream large HTTPS downloads. All but the Whisper, diarization and VAD models check their SHA-256 ([Cryptographic hash](cryptographic-hash.md)); `ModelDownloader` continues an interrupted one with the `Range` header ("send me from byte N on"), which the server answers with `206 Partial Content`. |
| [`UpdateService`](../03-modules/core-updates.md) | Asks the GitHub API (`https://api.github.com/repos/…/releases`) for new versions. |
| [`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs) | Loopback `HttpListener` that plays the providers (and GitHub) in tests. |

Not HTTP: the MCP server talks JSON-RPC over **stdin/stdout** ([JSON-RPC and MCP](json-rpc-and-mcp.md)), and the
recorder and the app do not use HTTP between them either ([Inter-process communication](inter-process-communication.md)).

## 🧪 Try it

> 🧪 **A loopback server with a one-time key**, in one file. Save as `loopback.cs`, run `dotnet run loopback.cs`:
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
> While it runs, `Get-NetTCPConnection -State Listen | Where-Object LocalAddress -eq 127.0.0.1` lists the
> loopback listeners on your PC (you will see others: many programs use the same pattern).

> 🧪 **See the host allow-list idea**: in a `DelegatingHandler`, refuse anything that is not HTTPS to a given
> host, then call `new HttpClient(new MyGuard { InnerHandler = new SocketsHttpHandler() }).GetAsync("http://example.com")`
> and watch it throw before any connection is made.

## Going deeper

- 📚 [MDN: An overview of HTTP](https://developer.mozilla.org/docs/Web/HTTP/Overview) and
  [HTTP response status codes](https://developer.mozilla.org/docs/Web/HTTP/Status).
- 📚 [RFC 9110: HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110) and
  [RFC 6750: Bearer token usage](https://www.rfc-editor.org/rfc/rfc6750).
- 📚 [Microsoft Learn: HttpClient message handlers](https://learn.microsoft.com/aspnet/web-api/overview/advanced/httpclient-message-handlers)
  and [Guidelines for using HttpClient](https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines).
- 📚 [llama.cpp server README](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md)
  (`--host`, `--port`, `--api-key` / `LLAMA_API_KEY`, endpoints).
- Related: [Large language models](large-language-models.md), [Process and thread](process-and-thread.md),
  [Job objects](job-objects.md), [Credential Manager](credential-manager.md).

## Self-check

1. llama-server listens on `127.0.0.1`. Why does Earshot still need a key?
   <details><summary>Answer</summary>Loopback only keeps out other computers. Other users of the same PC, other
   programs and web pages in the browser can still send requests to `127.0.0.1`. The one-time bearer key, known
   only to Earshot, makes the server answer only Earshot.</details>

2. What does binding a `TcpListener` to port 0 do, and what is the small risk in how Earshot uses it?
   <details><summary>Answer</summary>The OS picks a free ephemeral port. Earshot reads it and closes the
   listener before llama-server binds it, so another program could take the port in between; llama-server would
   then fail to start.</details>

3. Why does Earshot pass the key in the `LLAMA_API_KEY` environment variable rather than as `--api-key` on the
   command line?
   <details><summary>Answer</summary>Command lines are easy for other programs to read (Task Manager shows
   them). The environment is less exposed (though still readable by processes of the same user with enough
   access).</details>

4. What is a `DelegatingHandler`, and how does Earshot use one to protect API keys?
   <details><summary>Answer</summary>A link in `HttpClient`'s handler chain that sees every request. Earshot's
   `Guard` is given to every provider SDK through Earshot's own `HttpClient`, and throws before sending any request
   that is not HTTPS on port 443 to one of the three providers' hosts.</details>

5. How can tests use the real provider SDKs without sending anything to the internet, and still prove the host
   check works?
   <details><summary>Answer</summary>A `FakeHttpServer` (`HttpListener` on localhost) plays the provider. The
   `Guard` first checks the real host, then rewrites the URL to the fake; a request that reaches the fake was
   therefore addressed to an allowed host.</details>
