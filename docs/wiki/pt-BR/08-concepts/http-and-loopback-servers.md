# HTTP e servidores de loopback

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** HTTP é o protocolo de requisição/resposta que os programas usam para conversar por TCP, e um
> servidor de *loopback* é aquele que escuta só em `127.0.0.1`, o endereço que nunca sai do computador — o que o
> torna acessível só a programas locais, mas ainda não *privado*: continua sendo preciso um token secreto para
> manter os outros programas locais de fora.

## O problema que resolve

O Earshot fala HTTP em duas situações bem diferentes:

1. **Com um programa no mesmo computador.** O modelo de linguagem local roda num processo separado, o
   `llama-server.exe`, que só fala HTTP. O Earshot precisa alcançá-lo, mas ninguém mais deveria: nem outros
   computadores do Wi-Fi, nem outros usuários do PC, nem uma página web aberta no navegador.
2. **Com servidores na internet**: os provedores de IA (com a chave de API do usuário), o Hugging Face e o GitHub
   (downloads), a API do GitHub (atualizações). Aqui os riscos são outros: o tráfego atravessa redes, e a chave
   só pode chegar ao servidor certo.

## Analogia

> 💡 **Analogia.** O HTTP é um formulário padrão que você preenche e passa por baixo de uma porta ("POST /tokenize,
> aqui está o meu texto"), e um formulário padrão que você recebe de volta ("200 OK, aqui estão os tokens").
>
> Um servidor de **loopback** é uma porta *dentro da sua própria casa*: ninguém da rua consegue chegar até ela. Mas
> todo mundo **dentro** da casa — os seus outros programas, uma página web visitante rodando no seu navegador —
> ainda consegue passar um formulário por baixo dela. Então você também coloca na porta uma **fechadura com um
> código de uso único**, e só o programa que iniciou o servidor conhece o código.
>
> Onde a analogia falha: um programa rodando como você poderia, em princípio, ler o código da memória ou do ambiente
> do processo do servidor. A fechadura impede o acesso casual e remoto, não um malware que já está dentro da casa.

## Como funciona

### HTTP em cinco linhas

Uma requisição HTTP é texto (no HTTP/1.1) enviado por uma conexão TCP:

```
POST /v1/chat/completions HTTP/1.1          ← method, path, version
Host: 127.0.0.1:52114                       ← headers
Authorization: Bearer 9f3c…e1               ← (Earshot's one-time key; illustrative)
Content-Type: application/json

{"messages":[…],"temperature":0.2,…}        ← body
```

(Na primeira linha vão o método, o caminho e a versão; depois vêm os cabeçalhos, entre eles a chave de uso único do
Earshot, *ilustrativa*; e, depois de uma linha em branco, o corpo.)

A resposta tem um **código de status** (`200 OK`, `401 Unauthorized`, `404 Not Found`, `429 Too Many Requests`,
`503 Service Unavailable`…), cabeçalhos e um corpo. No .NET, o `HttpClient` monta e envia requisições; o
`HttpListener` (ou o ASP.NET Core) as recebe.

### Endereços, interfaces e portas

| Endereço | Significado |
|---|---|
| `127.0.0.1` (IPv4), `::1` (IPv6) | **Loopback**: o próprio computador. Os pacotes nunca tocam numa placa de rede. |
| `localhost` | Um nome que resolve para o loopback. |
| `0.0.0.0` | "Todas as interfaces": acessível também pela rede (se o firewall permitir). |
| `192.168.x.x` etc. | Uma interface de rede real. |

Um servidor **se vincula** (bind) a um endereço e a uma **porta** (0–65535). O `llama-server` do Earshot é iniciado
com `--host 127.0.0.1`, então fica vinculado só ao loopback: uma conexão vinda de outro computador nem consegue
chegar até ele.

A **porta 0** significa "qualquer porta livre": o sistema operacional escolhe uma da sua **faixa efêmera**. O
Earshot usa esse truque para achar uma porta livre e depois a entrega ao llama-server
([`LlamaServer.FreePort`](../../../../src/Earshot.Core/Details/LlamaServer.cs)):

```csharp
private static int FreePort()
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    return ((IPEndPoint)listener.LocalEndpoint).Port;
}
```

> ⚠️ **Atenção.** Entre fechar esse listener e o llama-server se vincular à porta, outro programa poderia pegá-la
> (uma pequena condição de corrida). Aí o llama-server não consegue iniciar e o Earshot informa "llama.cpp stopped
> while loading the model" junto com o log dele. O helper de teste `FakeHttpServer` trata a mesma corrida tentando
> de novo com uma porta nova até 10 vezes.

### Por que o loopback não basta: quem mais é "local"?

| Quem | Consegue alcançar `127.0.0.1:porta`? | O que o impede |
|---|---|---|
| Outro computador | Não | Vinculado só ao loopback. |
| Outro usuário do Windows no mesmo PC | Sim (o loopback é compartilhado por todas as sessões) | A **chave de uso único**. |
| Outro programa do mesmo usuário | Sim | A chave (a menos que ele a leia do processo). |
| Uma página web no seu navegador | Pode tentar enviar requisições para `http://127.0.0.1:…` | A chave: a página não tem como conhecê-la. |

Por isso o Earshot acrescenta um **bearer token**: o `LlamaServer` gera 24 bytes aleatórios por execução
(`RandomNumberGenerator.GetBytes(24)`, escritos como 48 caracteres hex), os entrega ao llama-server na variável de
ambiente `LLAMA_API_KEY` e envia `Authorization: Bearer <key>` em toda requisição. Sem ela, o llama-server responde
`401`. A chave é nova a cada execução e nunca é guardada, então até uma que vaze não serve para nada depois do lote.

Outras medidas no mesmo espírito: `--offline` (o servidor nunca baixa nada), `--no-webui` (nenhuma página de chat é
servida), `--no-slots` (nenhum endpoint de monitoramento), e o servidor **só existe durante o lote** — ele é
encerrado logo depois, e também se o Earshot morrer, por um [job object](job-objects.md).

```mermaid
flowchart LR
    subgraph PC["Este computador"]
        E["Earshot<br/>(conhece a chave)"] -->|"chave Bearer ✓"| L["llama-server<br/>127.0.0.1:52114"]
        O["Outro programa local<br/>ou página web"] -.->|"sem chave → 401"| L
    end
    N["Outro computador"] -.->|"não consegue conectar<br/>(só loopback)"| L
```

### HTTPS para a internet

Na internet, o Earshot só usa **HTTPS**: HTTP dentro de **TLS**, que criptografa o tráfego e prova a identidade do
servidor com um certificado para o nome de host dele. Essa prova só vale tanto quanto o nome de host que você pede
— por isso, para as chaves de API, o Earshot também **restringe com quais nomes de host** ele conversa.

### Handlers: um pipeline por baixo do `HttpClient`

O `HttpClient` envia cada requisição por uma cadeia de `HttpMessageHandler`s. Um `DelegatingHandler` fica nessa
cadeia, vê cada requisição (e resposta) e pode alterá-la, registrá-la no log ou **recusá-la** antes de passá-la ao
seu `InnerHandler` (no fim, um `SocketsHttpHandler` que abre a conexão).

O `ApiDetails.Guard` do Earshot é um handler desses. Os SDKs dos provedores recebem o `HttpClient` do próprio
Earshot, então toda requisição que eles fazem — qualquer que seja a URL que calcularam — passa por ele
([`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs)):

```csharp
if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
{
    throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
}
```

```mermaid
flowchart LR
    SDK["SDK do provedor<br/>(monta a requisição com a chave)"] --> HC["HttpClient"]
    HC --> G{"Guard<br/>https? host permitido?<br/>porta 443?"}
    G -->|não| X["GuardException<br/>(requisição nunca enviada)"]
    G -->|sim| S["SocketsHttpHandler"] --> P["api.openai.com"]
```

Hosts permitidos: `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com`. Isso derrota, por
exemplo, uma variável de ambiente `OPENAI_BASE_URL` apontando para outro lugar
([Variáveis de ambiente](environment-variables.md)).

### Timeouts e tempo de vida das conexões

- `HttpClient.Timeout` limita uma requisição inteira. O Earshot usa 20 minutos para o servidor local (uma
  requisição no processador com um modelo grande pode ser lenta), 5 minutos para os provedores e infinito para os
  downloads de vários GB (que informam o progresso em vez disso, e falham quando nada chega por um minuto).
- `SocketsHttpHandler.PooledConnectionLifetime = 5 min` (provedores e atualizações) faz com que conexões longas do
  pool sejam fechadas e reabertas de tempos em tempos, para que uma mudança de DNS seja percebida.

### Testando código HTTP sem a internet

Os testes do Earshot rodam os SDKs **reais** dos provedores contra um servidor falso no loopback:
[`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs) é um `HttpListener` em
`http://localhost:<free port>/` que registra cada requisição (caminho, cabeçalhos, corpo JSON) e responde no
formato do provedor. O `Guard` confere primeiro o host **real** e só então reescreve a requisição para o servidor
falso, então uma requisição que chega ao servidor falso prova que foi endereçada a um host permitido
([Testes automatizados](automated-tests.md)).

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`LlamaServer`](../03-modules/core-details.md#llamaserver) | Inicia um servidor HTTP de loopback (o llama-server) numa porta livre com uma chave bearer de uso único; consulta `GET /health` periodicamente; `POST /tokenize`; `POST /v1/chat/completions`. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) e o seu `Guard` | HTTPS só para três hosts permitidos; lembra o último código de status para explicar as falhas. |
| [`DetailsSetup`](../03-modules/core-details.md#detailssetup), [`HashedDownload`](../03-modules/core-shared.md), `ModelDownloader`, `CudaRuntime` | Fazem streaming de downloads HTTPS grandes. Todos, menos os modelos do Whisper, de diarização e o VAD, conferem o SHA-256 ([Hash criptográfico](cryptographic-hash.md)); o `ModelDownloader` continua um download interrompido com o cabeçalho `Range` ("mande a partir do byte N"), que o servidor responde com `206 Partial Content`. |
| [`UpdateService`](../03-modules/core-updates.md) | Pergunta à API do GitHub (`https://api.github.com/repos/…/releases`) se há versões novas. |
| [`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs) | `HttpListener` de loopback que faz o papel dos provedores (e do GitHub) nos testes. |

Não é HTTP: o servidor MCP fala JSON-RPC por **stdin/stdout** ([JSON-RPC e MCP](json-rpc-and-mcp.md)), e o gravador
e o app também não usam HTTP entre si ([Comunicação entre processos](inter-process-communication.md)).

## 🧪 Experimente

> 🧪 **Um servidor de loopback com uma chave de uso único**, num arquivo só. Salve como `loopback.cs` e rode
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
> Enquanto ele roda, `Get-NetTCPConnection -State Listen | Where-Object LocalAddress -eq 127.0.0.1` lista os
> listeners de loopback do seu PC (você vai ver outros: muitos programas usam o mesmo padrão).

> 🧪 **Veja a ideia da lista de hosts permitidos**: num `DelegatingHandler`, recuse tudo o que não for HTTPS para um
> determinado host, depois chame
> `new HttpClient(new MyGuard { InnerHandler = new SocketsHttpHandler() }).GetAsync("http://example.com")` e veja a
> exceção ser lançada antes de qualquer conexão ser feita.

## Para ir mais fundo

- 📚 [MDN: Uma visão geral do HTTP](https://developer.mozilla.org/docs/Web/HTTP/Overview) e
  [Códigos de status de resposta HTTP](https://developer.mozilla.org/docs/Web/HTTP/Status).
- 📚 [RFC 9110: HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110) e
  [RFC 6750: Bearer token usage](https://www.rfc-editor.org/rfc/rfc6750).
- 📚 [Microsoft Learn: handlers de mensagem do HttpClient](https://learn.microsoft.com/aspnet/web-api/overview/advanced/httpclient-message-handlers)
  e [Diretrizes para usar o HttpClient](https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines).
- 📚 [README do servidor do llama.cpp](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md)
  (`--host`, `--port`, `--api-key` / `LLAMA_API_KEY`, endpoints).
- Relacionados: [Modelos de linguagem grandes](large-language-models.md), [Processo e thread](process-and-thread.md),
  [Job objects](job-objects.md), [Gerenciador de Credenciais](credential-manager.md).

## Autoavaliação

1. O llama-server escuta em `127.0.0.1`. Por que o Earshot ainda precisa de uma chave?
   <details><summary>Resposta</summary>O loopback só mantém outros computadores de fora. Outros usuários do mesmo
   PC, outros programas e páginas web no navegador ainda conseguem enviar requisições para `127.0.0.1`. A chave
   bearer de uso único, que só o Earshot conhece, faz o servidor responder só ao Earshot.</details>

2. O que faz vincular um `TcpListener` à porta 0, e qual é o pequeno risco na forma como o Earshot usa isso?
   <details><summary>Resposta</summary>O sistema operacional escolhe uma porta efêmera livre. O Earshot a lê e fecha
   o listener antes de o llama-server se vincular a ela, então outro programa poderia pegar a porta nesse meio
   tempo; o llama-server então não conseguiria iniciar.</details>

3. Por que o Earshot passa a chave na variável de ambiente `LLAMA_API_KEY` e não como `--api-key` na linha de
   comando?
   <details><summary>Resposta</summary>As linhas de comando são fáceis de ler por outros programas (o Gerenciador de
   Tarefas as mostra). O ambiente fica menos exposto (embora ainda possa ser lido por processos do mesmo usuário com
   acesso suficiente).</details>

4. O que é um `DelegatingHandler`, e como o Earshot usa um para proteger as chaves de API?
   <details><summary>Resposta</summary>Um elo na cadeia de handlers do `HttpClient` que vê toda requisição. O `Guard`
   do Earshot é entregue a todo SDK de provedor por meio do `HttpClient` do próprio Earshot, e lança uma exceção
   antes de enviar qualquer requisição que não seja HTTPS na porta 443 para um dos hosts dos três provedores.</details>

5. Como os testes conseguem usar os SDKs reais dos provedores sem enviar nada para a internet, e ainda assim provar
   que a verificação de host funciona?
   <details><summary>Resposta</summary>Um `FakeHttpServer` (`HttpListener` no localhost) faz o papel do provedor. O
   `Guard` primeiro confere o host real e depois reescreve a URL para o servidor falso; uma requisição que chega ao
   servidor falso, portanto, foi endereçada a um host permitido.</details>
