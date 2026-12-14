# Modelo de ameaças

[← Suporte e solução de problemas](../05-operations/04-support-and-troubleshooting.md) · [Início](../README.md) · Próximo: [Pontos de atenção →](02-points-of-attention.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Do zero:** [Hash criptográfico](../08-concepts/cryptographic-hash.md),
> [Assinatura de código](../08-concepts/code-signing.md), [Gerenciador de Credenciais](../08-concepts/credential-manager.md),
> [HTTP e servidores de loopback](../08-concepts/http-and-loopback-servers.md) e
> [JSON-RPC e MCP](../08-concepts/json-rpc-and-mcp.md).

Um **modelo de ameaças** é uma resposta estruturada a quatro perguntas: *O que estamos protegendo? De quem? Por
onde podem chegar até isso? O que os impede, e o que não impede?* Esta página responde a elas para o Earshot, a
partir do código. Ela não julga nem corrige; os riscos encontrados ao escrever a wiki estão reunidos em
[Pontos de atenção](02-points-of-attention.md).

| Afirmações públicas que esta página confere | Onde |
|---|---|
| "Audio and transcripts stay on your computer." "Earshot sends no information about you or your meetings anywhere: no telemetry, no account." (O áudio e as transcrições ficam no seu computador. O Earshot não envia nenhuma informação sobre você ou suas reuniões para lugar nenhum: sem telemetria, sem conta.) | README, *Privacy and consent* |
| "Its only network access is downloading what it needs (and, only if you choose one, an AI provider...)" (O único acesso à rede dele é baixar o que precisa e, só se você escolher um, um provedor de IA...) | README, *Privacy and consent* |
| "Logs ... contain operational metadata only, never what was said." (Os logs ... contêm só metadados operacionais, nunca o que foi dito.) | README, comentário em `Log.cs` |
| Escopo de segurança: dados escritos em algum lugar inesperado ou legíveis por outros usuários; acesso à rede além de downloads e verificações de atualização; a autoatualização aceitando um SHA-256 que não bate; conteúdo de reunião em logs ou no arquivo de status | `SECURITY.md` |

---

## Para que serve

O Earshot grava **conversas**, muitas vezes com clientes, colegas e pessoas que não o instalaram. Todo o valor
dele está em isso acontecer **localmente**: nenhum serviço na nuvem ouve a reunião. Então o modelo de ameaças é,
principalmente, sobre duas coisas:

1. **Confidencialidade do conteúdo das reuniões**: nada deve sair da máquina nem chegar a outro usuário sem a
   escolha explícita do usuário.
2. **Integridade do código que roda**: o Earshot se atualiza sozinho e baixa bibliotecas nativas e modelos;
   quem controla esses arquivos controla um programa que tem o microfone.

> 💡 **Analogia.** Pense no Earshot como um estenógrafo de tribunal que trabalha em casa. O modelo de ameaças
> pergunta: quem poderia ler os cadernos em cima da mesa (arquivos locais), quem poderia escutar pela janela
> (rede) e quem poderia trocar o estenógrafo por um impostor (atualizações e downloads). A analogia para no
> último ponto: um impostor de verdade seria notado; um executável trocado não é, a não ser que algo o confira.

---

## Ativos

| Ativo | Onde fica | Por que importa |
|---|---|---|
| **Áudio das reuniões** (faixas WAV/MP3 por sessão) | `%LOCALAPPDATA%\Earshot\recordings\...` (ou `Output.AudioDir`), opcionalmente copiado ao lado da transcrição | A conversa crua |
| **Transcrições** (Markdown) e **resumos** | `Documents\Earshot\Transcripts` por padrão (ou `Output.TranscriptsDir`) | A conversa em texto pesquisável |
| **Capturas de tela** feitas durante as reuniões | Pasta da sessão, depois ao lado da transcrição | Podem mostrar telas compartilhadas, documentos, rostos |
| **Detalhes da reunião** (assunto, tags, pessoas, resumo) | Ao lado da transcrição | Derivados do conteúdo |
| **Listas de tarefas** (`tasks.json`, depois `<name>.tasks.json`) e a **transcrição ao vivo** (`live.md`) | A pasta da gravação enquanto a reunião acontece; depois a lista de tarefas fica ao lado da transcrição | Citações do que foi dito, quem pediu, pastas de projetos; o `live.md` é a reunião até ali |
| **Impressões de voz** (`voices.json`) | Pasta de dados local | Dados quase biométricos: embeddings que identificam a voz de uma pessoa |
| **Chaves de API dos provedores de IA** | Gerenciador de Credenciais do Windows, destino `Earshot/<provider>` | Dinheiro e acesso à conta de IA do usuário |
| **Configurações** (`config.json`) | `%APPDATA%\Earshot` | Contém `OnSessionComplete` (um comando que roda), `Updates.Repository` (de onde vem o código) e `TaskDetection.Tools` (links que o shell abre num clique) |
| **Os executáveis** | `%LOCALAPPDATA%\Programs\Earshot` | Rodam com os direitos do usuário, seguram o microfone |
| **Runtimes nativos e modelos** | Pasta de modelos; pastas do CUDA e do llama.cpp | Código nativo (DLLs, `llama-server.exe`) e arquivos interpretados por código nativo |
| **Logs e `status.json`** | Pasta de dados local | Precisam continuar sendo só metadados |

---

## Atores e fronteiras de confiança

```mermaid
flowchart LR
    subgraph PC["O PC do usuário (uma sessão de usuário do Windows)"]
        E["Processos do Earshot<br/>earshot.exe, earshot-app.exe"]
        F[("Arquivos: áudio, transcrições,<br/>vozes, configuração, logs")]
        CM[("Gerenciador de Credenciais")]
        L["llama-server.exe<br/>127.0.0.1, chave de uso único"]
        A["Agente de IA / cliente MCP<br/>(escolha do usuário)"]
        AG["App do Codex / Claude<br/>(escolha do usuário)"]
        O["Outros programas do mesmo usuário"]
        E --- F
        E --- CM
        E --> L
        A -->|"stdio: earshot mcp"| E
        E -->|"um clique: link codex:// claude://<br/>(prompt escrito, não enviado)"| AG
        O -.->|"mesmos direitos"| F
    end
    E -->|"HTTPS"| GH["GitHub<br/>API de releases + arquivos"]
    E -->|"HTTPS"| HF["Hugging Face<br/>modelos"]
    E -->|"HTTPS, só com earshot gpu install"| NV["NuGet + NVIDIA"]
    E -->|"HTTPS, só se um provedor for escolhido<br/>(detalhes; detecção de tarefas: a cada poucos segundos)"| AI["Anthropic / OpenAI / Google"]
    OU["Outros usuários do Windows"] -.->|"bloqueados pelas ACLs do perfil"| F
```

| Ator | Confiável? | O que pode fazer |
|---|---|---|
| O usuário | Sim | Tudo; o Earshot age em nome dele |
| **Outros programas rodando como o mesmo usuário** | Não confiáveis, mas **não há defesa contra eles** | Os mesmos direitos de arquivo e de registro que o Earshot; o Windows não dá nenhum isolamento entre eles |
| Outros usuários do Windows no PC (não administradores) | Não | Bloqueados pelas permissões padrão das pastas do perfil do usuário |
| Administradores / malware com direitos de administrador | — | Fora do escopo: podem ler qualquer coisa |
| A rede (Wi-Fi, proxies) | Não | Vê as conexões; o HTTPS protege o conteúdo e a identidade do servidor |
| GitHub, Hugging Face, NuGet, NVIDIA | Em parte: entregam código e modelos | Uma conta ou um arquivo comprometido lá é um ataque à cadeia de suprimentos |
| O provedor de IA que o usuário escolheu | Recebe a confiança do texto das transcrições por escolha do usuário | Recebe transcrições e o vocabulário; com a detecção de tarefas, as falas recém-ditas, enquanto a reunião acontece |
| O agente de IA conectado por MCP (`earshot connect`, *Conectar*, ou à mão) | Confiável por escolha do usuário | Pode pesquisar e ler todas as transcrições; com a detecção de tarefas ligada, também a transcrição ao vivo e as tarefas |
| O app do Codex ou do Claude, ou uma ferramenta do usuário (`TaskDetection.Tools`) | Confiável por escolha do usuário, um clique por vez | Recebe o prompt de uma tarefa (título, descrição, citação, quem pediu, pasta) no link que o abre; o usuário o lê e o envia lá |
| Outros participantes da reunião | — | As vozes deles são gravadas; o consentimento é responsabilidade do usuário (README) |

---

## Cada acesso à rede, e as suas proteções

Todo o código de rede foi encontrado procurando por `https://`, `HttpClient` e `GetAsync` em `src/`.

| # | Destino | Quando | O que é enviado | O que é recebido | Proteções | Lacunas |
|---|---|---|---|---|---|---|
| 1 | `api.github.com/repos/<Updates.Repository>/releases...` | Verificação de atualização: na inicialização/periodicamente quando `Updates.AutoCheck` (padrão **ligado**), e `earshot update` | Nada pessoal; user agent `Earshot/<version>` | Lista de releases (JSON) | HTTPS | O nome do repositório é configurável |
| 2 | Arquivos das releases do GitHub (`earshot-win-x64.exe`, `earshot-app-win-x64.exe`, `.sha256`) | Quando uma atualização é encontrada; instalada automaticamente quando `Updates.AutoInstall` (padrão **ligado**) | — | **Executáveis** | HTTPS obrigatório para o arquivo e o checksum; SHA-256 comparado quando um `.sha256` é publicado; checksum ilegível ou fora de HTTPS interrompe a atualização; ≤ 512 MB; arquivo `.new` com `CreateNew`; troca por renomeação com rollback | O checksum vem da **mesma release** (protege contra corrupção e adulteração em trânsito, não contra uma release comprometida); uma release **sem** `.sha256` é aceita; nenhuma verificação Authenticode do exe baixado; as releases ainda não são assinadas |
| 3 | `huggingface.co/ggerganov/whisper.cpp/resolve/main/<model>` | Download de modelo (primeira execução, `models download`) | — | Modelo Whisper (~1 GB) | HTTPS; contagem de bytes comparada com `Content-Length`; arquivo `.partial`, continuado com `Range` depois de uma interrupção, e depois renomeação | **Nenhum hash fixado** (o hash é calculado e descartado); `main` é um branch que se move |
| 4 | `huggingface.co/csukuangfj/...segmentation.../model.onnx` e `github.com/k2-fsa/sherpa-onnx/releases/...` | Quando a diarização é ligada | — | Modelos de diarização (~32 MB) | Igual à linha 3 | Sem hash |
| 5 | Modelo Silero VAD, pelo `WhisperGgmlDownloader` do Whisper.net | Primeira preparação da transcrição | — | Modelo VAD | Download HTTPS da biblioteca; `.partial` e depois renomeação | Nenhum hash no código do Earshot |
| 6 | `api.nuget.org` (pacote CUDA do whisper.net) e `developer.download.nvidia.com` (runtime CUDA, cuBLAS) | Só `earshot gpu install` | — | **DLLs nativas** (~600 MB) | HTTPS; **SHA-256 e tamanho fixados** por pacote ([`CudaRuntime`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs)) | — |
| 7 | `github.com/ggml-org/llama.cpp/releases/download/b13004/...` e modelos GGUF do Hugging Face | Só quando o usuário baixa o modelo de linguagem local para os detalhes das reuniões | — | `llama-server.exe` + DLLs, um modelo GGUF | HTTPS; **SHA-256 e tamanho fixados** ([`DetailsCatalog`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs), conferidos em [`DetailsSetup`](../../../../src/Earshot.Core/Details/DetailsSetup.cs)) | — |
| 8 | `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com` | Só quando o usuário escolheu um provedor e salvou uma chave | **Texto da transcrição, vocabulário**, a chave de API | Detalhes gerados | HTTPS + lista de hosts permitidos + porta padrão impostos pelo handler `Guard`; chave ocultada nas mensagens de erro | Os redirecionamentos são seguidos pelo handler interno, abaixo do Guard (veja Por dentro) |
| 9 | `127.0.0.1:<random port>` (llama-server) | Enquanto escreve detalhes com o modelo local, ou detecta tarefas com ele (`TaskModels`, parado quando a reunião termina) | Texto da transcrição | Detalhes gerados, tarefas | Só loopback, chave de uso único, `--offline` | Porta escolhida por "fazer bind na 0 e depois fechar" (veja Por dentro) |
| 10 | Os mesmos três hosts dos provedores, pelo mesmo cliente `ApiDetails` (`TaskModels.CreateAsync`) | Só com `TaskDetection.Enabled` e um provedor: a cada `TaskDetection.IntervalSeconds` (15 s) enquanto uma reunião é gravada, e uma vez na sua transcrição final | **As falas recém-transcritas** e os `ContextMinutes` (2) antes delas, o título da reunião, os títulos das tarefas já encontradas, os nomes e palavras-chave dos projetos do usuário, a chave de API | Tarefas (JSON seguindo `TaskPrompt.Schema()`) | O mesmo Guard, HTTPS e ocultação da chave da linha 8 | Com o padrão `TaskDetection.Provider = "summaries"`, o provedor é o escolhido para os resumos com IA: escolher um provedor ali também envia texto da reunião ao vivo assim que a detecção é ligada |

O que **não** existe no código: telemetria, relatório de falhas, analytics, contas, verificação de licença,
configuração remota. Nenhum caminho do código envia áudio para lugar nenhum.

> ⚠️ **Atenção.** O `CONTRIBUTING.md` ("nothing leaves the machine except model downloads and update checks",
> nada sai da máquina além de downloads de modelos e verificações de atualização) e a lista de escopo do
> `SECURITY.md` são mais estreitos que o README: não mencionam os provedores de IA opcionais, o download do
> CUDA nem o llama.cpp. A lista *Privacy and consent* do README é a completa.

### Por dentro: o caminho da atualização

O caminho da atualização é o mais poderoso: ele substitui o próprio programa, automaticamente, por padrão.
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

O que cada verificação derrota:

| Verificação | Derrota |
|---|---|
| Só HTTPS (arquivo e checksum) | Um atacante na rede trocando o arquivo em trânsito |
| SHA-256 vs `.sha256` publicado | Um download truncado ou corrompido; um arquivo trocado num espelho/CDN, mas não o checksum |
| Checksum ilegível = falha (commit `babb5a0`) | Um atacante que consegue quebrar o arquivo de checksum fazendo a verificação ser pulada em silêncio |
| `MaxDownloadBytes` = 512 MB | Encher o disco |
| `FileMode.CreateNew` num `.new` recém-apagado | Escrever num arquivo que outra pessoa criou antes |
| `Swap` recusa links, renomeia com rollback | Substituir o destino de um link simbólico; ficar sem nenhum exe funcionando |

O que ela **não** derrota: qualquer um capaz de **publicar uma release** no repositório (um token do GitHub
roubado, um passo de CI comprometido com `contents: write`) pode publicar um exe e um `.sha256` que batem. A
assinatura de código acrescentaria uma verificação independente só se o atualizador verificasse a assinatura, e
hoje ele não verifica (e a assinatura ainda não está ativa). O `Updates.Repository` no `config.json` também
decide de onde vêm as atualizações; mudá-lo exige escrever nas configurações do usuário, que é a fronteira do
mesmo usuário, abaixo.

### Por dentro: o guarda dos provedores de IA

[`ApiDetails`](../../../../src/Earshot.Core/Details/ApiDetails.cs) monta um único `HttpClient` para os SDKs dos
provedores, com um `DelegatingHandler` na frente:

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

- Uma **lista de permitidos** (só esses três hosts, HTTPS, porta 443) em vez de uma lista de bloqueados: o que
  quer que um SDK faça internamente (telemetria, uma URL base diferente vinda de uma variável de ambiente), ele
  não consegue mandar a chave nem a transcrição para nenhum outro lugar por este cliente.
- Os erros passam por `Redact`: a chave exata é trocada por `[key]`, depois tudo o que parece uma chave
  (`sk-...`, `AIza...`, `x-api-key...`), e então a mensagem é cortada em 400 caracteres.
- A própria chave é guardada com `CredWriteW` como uma credencial genérica com `CRED_PERSIST_LOCAL_MACHINE`
  ("never roams to other computers with the profile", nunca vai para outros computadores junto com o perfil),
  criptografada pelo Windows para o usuário
  ([`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)); só `…` mais os 4 últimos caracteres
  são mostrados.

Limites: o Guard vê só a **primeira** requisição. O `SocketsHttpHandler` interno segue redirecionamentos HTTP
sozinho (o padrão dele), então um redirecionamento de um host permitido para outro host não passaria de novo pelo
Guard. O .NET remove o cabeçalho `Authorization` num redirecionamento desses, mas os provedores que mandam a
chave num cabeçalho próprio não são cobertos por essa regra. Isso exige que um host permitido envie o
redirecionamento, então o risco prático é baixo; está anotado nas observações. Uma chave lida de volta para uma
`string` do .NET não pode ser apagada da memória.

### Por dentro: o servidor local do modelo de linguagem

[`LlamaServer`](../../../../src/Earshot.Core/Details/LlamaServer.cs) roda o `llama-server.exe`, um servidor
HTTP, na própria máquina do usuário. Um servidor HTTP é uma porta de entrada; o código a estreita:

| Medida | Código | Contra |
|---|---|---|
| `--host 127.0.0.1` | Argumentos | Outras máquinas na rede |
| Uma porta aleatória | `FreePort()`: um `TcpListener` na porta 0, lê a porta dele, fecha | Colisões de porta fixa e adivinhação |
| Uma chave de uso único (24 bytes aleatórios, em hexadecimal) | `RandomNumberGenerator.GetBytes(24)`; o cliente envia `Authorization: Bearer <key>` | Outros programas locais chamando o servidor |
| Chave no **ambiente** (`LLAMA_API_KEY`), não na linha de comando | "not on the command line, where other programs could read it" (não na linha de comando, onde outros programas poderiam lê-la) | Qualquer processo que liste linhas de comando |
| `--offline` | Argumentos | O llama.cpp baixando qualquer coisa |
| `--no-webui`, `--no-slots`, `--parallel 1` | Argumentos | Endpoints e estado extras |
| Job object (`ChildProcessJob`) | Morto junto com o Earshot | Um servidor órfão escutando depois que o Earshot sai |
| Iniciado a cada lote, parado logo depois | `DisposeAsync` mata a árvore | Tempo de exposição |

Limites: entre o fechamento do listener de sondagem e o bind da porta pelo llama-server, outro programa local
poderia pegar essa porta e se passar pelo servidor; o Earshot então mandaria a transcrição para ele (a chave
protege o servidor, não o cliente). Isso exige código malicioso já rodando como o usuário, o que está fora do
escopo, abaixo.

### Por dentro: entregando uma tarefa a um agente

Uma tarefa só sai do Earshot quando o usuário clica em *Enviar* no seu cartão ([`AgentHandoff`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs)).
O aplicativo copia o prompt e abre um link pelo shell (`Process.Start` com `UseShellExecute`):
`codex://new?prompt=…&path=…`, `claude://code/new?…` ou `claude://claude.ai/new?q=…`, cada valor codificado com
`Uri.EscapeDataString`. O app do agente abre com o prompt **escrito e não enviado**: o usuário o lê e o envia
lá. Uma ferramenta do próprio usuário é um nome e um link com `{prompt}`; antes de ser usado, e quando as
configurações são validadas, o link precisa passar por `LinkProblem`:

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

O esquema precisa ter duas letras ou mais (`^([A-Za-z][A-Za-z0-9+.-]+):`), então `C:\Windows\notepad.exe {prompt}` (uma
letra de unidade) e `notepad.exe {prompt}` (sem esquema) são recusados como `file:`: o shell os rodaria como
programas. O que ele não recusa: qualquer outro esquema que um programa registrou no computador. O link de uma
ferramenta é, portanto, como o `OnSessionComplete`: quem consegue escrever no `config.json` escolhe o que um clique abre.

### Por dentro: MCP, deixando um agente ler as reuniões

`earshot mcp` ([`McpServer`](../../../../src/Earshot.Core/Output/McpServer.cs)) fala JSON-RPC por
**stdin/stdout** com o agente que o iniciou: não há porta de rede. As suas ferramentas (`search_meetings`,
`list_meetings`, `read_meeting`, `recording_status`) são declaradas com:

```csharp
private static JsonObject ReadOnly() => new() { ["readOnlyHint"] = true, ["openWorldHint"] = false };
```

(dicas para o cliente de que as ferramentas não mudam nada e não tocam em nenhum mundo externo). Com a detecção
de tarefas ligada (`tasksEnabled`, lido do `config.json` a cada chamada) aparecem mais três ferramentas, também só
de leitura: `live_transcript` lê o `live.md` que o `status.json` indica (`Tasks.LiveTranscript`), só enquanto o
gravador está em dia e gravando; `list_tasks` e `get_task` leem os arquivos de tarefas. `get_task` cita as falas
em volta de uma tarefa a partir da transcrição dela só quando essa transcrição está dentro da pasta de
transcrições, e a partir da transcrição ao vivo só para uma tarefa da reunião ainda em andamento (commit
`94c0968`). O caminho ao vivo em si é tirado do `status.json` como está. `read_meeting`
passa por [`TranscriptLibrary.Read`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs):

```csharp
var root = System.IO.Path.GetFullPath(transcriptsDir);
var full = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(path) ? path : System.IO.Path.Combine(root, path));
var inside = full.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
if (!inside || MeetingSummary.IsSummary(full) || Entry(new FileInfo(full), new MeetingFilter()) is not { } meeting)
{
    return null;
}
```

Um agente que pede `..\..\Windows\win.ini` ou qualquer caminho absoluto não recebe nada: o caminho normalizado
precisa estar **dentro** da pasta de transcrições (o separador depois da raiz impede que `Transcripts-old` case
com `Transcripts`), não pode ser um resumo e precisa ser interpretável como uma transcrição do Earshot. A
fronteira real, porém, é a decisão do usuário: uma vez conectado, o agente pode ler **todas** as reuniões, e um
agente na nuvem envia o que lê para o seu provedor (README: "That is your decision, one transcript at a time",
essa decisão é sua, uma transcrição de cada vez).

---

## Riscos locais

| Risco | Situação no código |
|---|---|
| **Outros usuários do Windows lendo os dados** | Todos os dados ficam no perfil do usuário (`%APPDATA%`, `%LOCALAPPDATA%`, `Documents`), cujas permissões padrão excluem outros usuários não administradores. O Earshot **não define ACLs explícitas** (nenhum `SetAccessControl` em lugar nenhum): se o usuário apontar `Output.TranscriptsDir` ou `Output.AudioDir` para uma pasta compartilhada (`C:\Shared`, uma unidade de rede), os arquivos herdam as permissões dessa pasta |
| **Sincronização de Documentos com a nuvem** | A pasta padrão de transcrições é `Documents\Earshot\Transcripts`. Se o Windows faz backup de *Documentos* no OneDrive, as transcrições saem da máquina por essa sincronização. Nada no código nem na documentação menciona isso (registrado nas observações) |
| **Programas do mesmo usuário** | Podem ler todos os arquivos, ler a chave de API pela API do Gerenciador de Credenciais, editar o `config.json`, sinalizar os eventos nomeados do Earshot (`Local\Earshot.*`: stop, skip — que apaga a reunião atual —, retry, pause) ou pegar a trava dele. O Windows não oferece nenhuma fronteira aqui; fora do escopo |
| **`Output.OnSessionComplete`** | Roda `cmd.exe /d /s /c "<command>"` oculto, com os caminhos da reunião em variáveis de ambiente, por até 30 min ([`SessionHook`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs)). É um recurso, não uma falha, mas significa que o `config.json` é código: quem consegue escrever nele consegue rodar comandos ao fim de cada reunião |
| **`Updates.Repository`** | O mesmo: uma configuração que decide de onde vem o próximo executável |
| **Logs e `status.json`** | Guardam metadados por projeto. Eles contêm, sim, nomes de apps, nomes de arquivo (com os títulos das reuniões, por padrão), caminhos (com o nome do usuário), mensagens de exceção e, com os detalhes das reuniões ligados, o assunto e as tags gerados ([Suporte](../05-operations/04-support-and-troubleshooting.md)). A parte das tarefas no `status.json` (`TaskDetectionStatus`) tem só contagens e caminhos; o detector registra uma tarefa pelo seu id |
| **Listas de tarefas, `live.md`, balões, área de transferência** | Os arquivos de tarefas e o `live.md` são arquivos comuns, como as transcrições (o `live.md` é reescrito a cada passada ao vivo, na pasta da gravação). O balão *Task detected* mostra o título da tarefa. Cada *Enviar* ou *Copiar* põe o prompt (com a sua citação) na área de transferência, onde o histórico da área de transferência do Windows pode guardá-lo |
| **Extração do arquivo único** | O pacote autocontido extrai algumas DLLs nativas para uma pasta temporária por usuário na primeira execução ([Publicação .NET](../02-fundamentals/06-dotnet-publishing.md)); um programa do mesmo usuário poderia plantar DLLs ali. Escopo do mesmo usuário |
| **Arquivos temporários do instalador** | O `path.ps1` é extraído para a pasta privada de plugins do NSIS e executado com `-ExecutionPolicy Bypass`; escopo do mesmo usuário |
| **Apagar dados** | A retenção nunca apaga reuniões que falharam; o desinstalador nunca apaga transcrições; o `cleanup` tem `--dry-run` e para diante de uma opção digitada errado (commit `95406e0`) |
| **Configurações de outros programas** | O `earshot connect` acrescenta uma entrada, `earshot`, às configurações do Claude e do Codex, só por um comando ou clique do usuário (a primeira execução não presume nenhum assistente). O resto do arquivo fica, uma cópia é guardada ao lado, e um arquivo que o Earshot não consegue ler fica como está; remover ou desinstalar tira só a entrada desta instalação ([Skill para agentes](../03-modules/agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect)) |
| **Impressões de voz** | O `voices.json` guarda embeddings das pessoas que falam; ele fica local e é apagado com "Apagar também configurações, modelos, vozes e gravações" na desinstalação |

---

## Fora do escopo (por projeto)

- **Malware rodando como o usuário ou como administrador.** Ele mesmo pode ler o microfone e todos os arquivos;
  o Earshot não consegue se proteger dele, e nenhum aplicativo de desktop consegue.
- **Acesso físico** a um PC desbloqueado, ou um disco não criptografado roubado (o BitLocker é tarefa do
  usuário/do sistema operacional).
- **As plataformas de reunião** (Teams, Meet, Zoom) e as gravações delas.
- **O que o usuário faz com uma transcrição** depois que ela é escrita: compartilhá-la, colá-la num assistente de
  chat, o comando `OnSessionComplete` que ele escreveu, a política de dados do próprio provedor de IA.
- **O consentimento dos outros participantes.** O Earshot não tem como saber; o README diz ao usuário que os
  avise e siga o GDPR, a LGPD e as leis de consentimento para gravação.

---

## Resumo

| Área | Forte | Fraco ou em aberto |
|---|---|---|
| Rede | Sem telemetria; toda conexão em HTTPS; hosts de IA numa lista de permitidos; llama.cpp offline e em loopback | Downloads do Whisper, da diarização e do VAD sem hash fixado |
| Integridade do código | Hashes fixados para o CUDA e o llama.cpp; checksum da atualização obrigatório quando publicado | Instalação automática por padrão; checksum da mesma release; sem verificação de assinatura; assinatura não ativa |
| Dados locais | Tudo dentro do perfil do usuário; logs só com metadados por projeto; verificação estrita de caminho no MCP | Sem ACLs explícitas; Documentos podem sincronizar com a nuvem; os logs levam títulos e assuntos gerados; títulos de tarefas nos balões |
| Detecção de tarefas | Desligada por padrão; modelo local possível; nada é enviado a um agente sem um clique; links das ferramentas conferidos | Com um provedor, texto da reunião sai a cada poucos segundos; qualquer esquema registrado é aceito no link de uma ferramenta |
| Segredos | Chaves de API no Gerenciador de Credenciais, persistência local à máquina, erros com a chave ocultada | Chave mantida como string do .NET; comportamento de redirecionamento abaixo do Guard |

---

## Autoavaliação

1. Por que o caminho da atualização é o acesso à rede mais sensível?
   <details><summary>Resposta</summary>Ele baixa e instala executáveis automaticamente por padrão (<code>Updates.AutoInstall</code>), substituindo o programa que segura o microfone e todas as reuniões.</details>
2. Contra o que a verificação do `.sha256` protege, e contra o que não protege?
   <details><summary>Resposta</summary>Corrupção e adulteração entre o GitHub e o usuário (e um arquivo trocado sem um checksum correspondente). Não contra uma release comprometida, porque o checksum é publicado pela mesma release.</details>
3. Quais downloads têm hashes fixados no código, e quais não têm?
   <details><summary>Resposta</summary>Fixados: os pacotes CUDA e o servidor do llama.cpp e os modelos de linguagem. Não fixados: modelos Whisper e de diarização (só verificação de tamanho) e o modelo VAD.</details>
4. Em que o Guard difere de uma lista de bloqueados, e por que isso é melhor aqui?
   <details><summary>Resposta</summary>Ele permite só três hosts HTTPS na porta padrão e recusa todo o resto, então um comportamento desconhecido de um SDK ou uma configuração não consegue mandar a chave nem a transcrição para nenhum lugar novo.</details>
5. Por que a chave do llama-server é passada numa variável de ambiente?
   <details><summary>Resposta</summary>As linhas de comando dos processos podem ser lidas por outros programas; o bloco de ambiente de outro processo é muito mais difícil de ler, e o comentário do código diz exatamente isso.</details>
6. O que impede um cliente MCP de ler `C:\Windows\win.ini` por `read_meeting`?
   <details><summary>Resposta</summary><code>TranscriptLibrary.Read</code> normaliza o caminho e exige que ele comece com a pasta de transcrições mais um separador, não seja um resumo e seja interpretável como uma transcrição do Earshot.</details>
7. Por que os programas do mesmo usuário estão "fora do escopo", e quais configurações do Earshot fazem essa fronteira importar?
   <details><summary>Resposta</summary>O Windows dá a eles os mesmos direitos que ao Earshot, então nenhuma medida no nível do aplicativo os impede. <code>OnSessionComplete</code> e <code>Updates.Repository</code> transformam acesso de escrita ao <code>config.json</code> em código rodando (e <code>TaskDetection.Tools</code>, no que um clique abre).</details>
8. Por que `LinkProblem` recusa `C:\Windows\notepad.exe {prompt}`, embora seja um caminho válido?
   <details><summary>Resposta</summary>O link é aberto pelo shell, que rodaria um caminho ou um programa. Só são aceitos links com um esquema de duas letras ou mais (não uma letra de unidade), que não seja <code>file:</code>, e com <code>{prompt}</code>.</details>

📚 Para ir mais fundo:
[Modelagem de ameaças da OWASP](https://owasp.org/www-community/Threat_Modeling) ·
[Modelagem de ameaças da Microsoft](https://learn.microsoft.com/azure/security/develop/threat-modeling-tool) ·
[Redirecionamentos do `HttpClientHandler`](https://learn.microsoft.com/dotnet/api/system.net.http.httpclienthandler.allowautoredirect) ·
[`CredWriteW` do Gerenciador de Credenciais](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credwritew) ·
[Anotações de ferramentas do MCP](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)
