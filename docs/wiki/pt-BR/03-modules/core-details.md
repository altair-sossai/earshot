# Detalhes das reuniões (`Earshot.Core.Details`)

[← Output](core-output.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Platform →](core-platform.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Details/`](../../../../src/Earshot.Core/Details/)

```
src/Earshot.Core/Details/
├── DetailsGenerator.cs   ← ponto de entrada: descreve um lote de reuniões com o modelo local ou um provedor de IA, salva "<name>.details.json"
├── DetailsPrompt.cs      ← o que é dito ao modelo (prompts de sistema e de usuário, JSON schema) e como a resposta dele é lida e limpa
├── LlamaServer.cs        ← inicia o llama-server.exe em 127.0.0.1 com uma chave de uso único, pede a ele contagens de tokens e respostas em JSON, encerra-o
├── LocalModelTurn.cs     ← um modelo de linguagem local por vez neste computador ("details.lock"): os detalhes da reunião e a leitura final da detecção de tarefas esperam um pelo outro
├── DetailsCatalog.cs     ← os três modelos de linguagem locais (GGUF) e o build do llama.cpp, fixados por URL, tamanho e SHA-256
├── DetailsSetup.cs       ← baixa o modelo e o llama.cpp, confere o SHA-256 deles, mantém só os arquivos do servidor
├── ApiCatalog.cs         ← os provedores de IA (Anthropic, OpenAI, Google), seus modelos mais conhecidos e preços por milhão de tokens
├── ApiDetails.cs         ← descreve uma reunião pelo SDK de um provedor por trás de IChatClient (e faz qualquer pergunta em JSON: detecção de tarefas); lista de hosts permitidos; remoção da chave
└── ApiConnection.cs      ← só para testes: de qual cofre ler a chave e para qual servidor falso enviar as requisições
```

Peças fora da pasta que participam da mesma funcionalidade:

| Peça | Papel |
|---|---|
| [`Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs) | `MeetingDetails` (o record), `DetailsSource`, `MeetingDetailsFile` (lê/escreve `.details.json`, lê o front matter de um agente, junta os dois). Pertence ao [Output](core-output.md); as partes usadas pela geração são explicadas [abaixo](#meetingdetails-e-meetingdetailsfile-o-lado-da-geração). |
| [`Platform/ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) | Guarda as chaves de API dos provedores no Gerenciador de Credenciais do Windows. Pertence ao [Platform](core-platform.md); como o Details o usa está [abaixo](#apikeyvault-como-usado-pelo-details). |
| [`Platform/ChildProcessJob.cs`](../../../../src/Earshot.Core/Platform/ChildProcessJob.cs) | Job object do Windows que encerra o `llama-server.exe` se o Earshot morrer ([Job objects](../08-concepts/job-objects.md)). |
| [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) `DetailsOptions` | As configurações `Details.*`. Validadas em [`ConfigValidator.ValidateDetails`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs). |
| [`Pipeline/RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | O gravador: depois de cada transcrição, se `Details.Generate` estiver ligado, chama `DetailsGenerator.DescribeAllAsync` para aquela reunião ([Pipeline](core-pipeline.md)). |
| [`Transcription/ModelRequirements.cs`](../../../../src/Earshot.Core/Transcription/ModelRequirements.cs) | Lista `RequiredModel.Details` como faltando quando `Generate` está ligado, o provedor é local e o modelo não foi baixado (o aviso do app oferece o download). |
| [`Earshot.Cli/Commands/DetailsCommands.cs`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | `earshot details models | download | run | key` ([Comandos da CLI](cli-program-and-commands.md)). |
| [`Earshot.App/Services/DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs) | O executor de lotes do app (um por vez, com progresso e cancelamento). |
| [`Earshot.App/ViewModels/AiViewModel.cs`](../../../../src/Earshot.App/ViewModels/AiViewModel.cs), [`AiSections.cs`](../../../../src/Earshot.App/ViewModels/AiSections.cs) | A página *Resumos com IA*: provedor, chave, modelo, modelos locais, "descrever todas" ([Páginas do app](app-pages.md)). |
| [`TaskDetection/TaskModel.cs`](../../../../src/Earshot.Core/TaskDetection/TaskModel.cs) | O modelo da detecção de tarefas: com um provedor, um `ApiDetails` feito para o modelo da detecção de tarefas (`Create(options, providerId, model)`) e consultado por `AskJsonAsync`; localmente, um `LlamaServer` do modelo dos detalhes, cuja leitura final pega o mesmo `LocalModelTurn` que os detalhes. Veja [Detecção de tarefas](core-task-detection.md). |
| [`Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | Mantém inteiros (root) os SDKs dos provedores no trimming e os deixa fora do ReadyToRun ([Publicação .NET](../02-fundamentals/06-dotnet-publishing.md)). |
| Testes | [`tests/Earshot.Tests/Details/`](../../../../tests/Earshot.Tests/Details/) (`DetailsTests.cs`, `ApiDetailsTests.cs`, `ApiSettingsTests.cs`, `LlamaServerTests.cs`, `LocalModelTests.cs`) e [`tests/Earshot.App.Tests/DetailsTests.cs`](../../../../tests/Earshot.App.Tests/DetailsTests.cs). Veja [Testes](#testes). |

---

## Para que serve

> 📖 **Do zero:** [Modelos de linguagem grandes](../08-concepts/large-language-models.md),
> [HTTP e servidores de loopback](../08-concepts/http-and-loopback-servers.md),
> [Gerenciador de Credenciais](../08-concepts/credential-manager.md), [Job objects](../08-concepts/job-objects.md),
> [Hash criptográfico](../08-concepts/cryptographic-hash.md) e a página de fundamentos
> [Modelos de linguagem, locais e por API](../02-fundamentals/05-language-models-local-and-api.md).

Uma transcrição responde "o que foi dito", mas uma lista de cinquenta transcrições chamadas `0902-ms-teams.md`
não ajuda você a achar "a reunião em que decidimos guardar os dados offline". Este módulo escreve, para cada
reunião, quatro pequenos **detalhes**:

| Campo | Exemplo (dos testes) | Limite |
|---|---|---|
| `subject` | `Progress Tracker offline` | 120 caracteres (`MeetingDetails.MaxSubject`) |
| `tags` | `["Progress Tracker", "IndexedDB"]` | 8 tags de 40 caracteres |
| `people` | `["Eduardo"]` | 12 nomes de 40 caracteres |
| `summary` | `Decidiram guardar os dados no navegador.` | 600 caracteres |

Eles são salvos em `<name>.details.json` ao lado da transcrição. A página Reuniões do app os mostra (assunto
como título, tags em que você pode clicar, pessoas, resumo), e a pesquisa, `earshot search` e o servidor MCP
olham dentro deles ([Output](core-output.md)).

Há **três autores possíveis** de detalhes, e o módulo cuida de dois deles:

1. **Um agente de IA** que rodou a skill `analyze-meeting` os escreve como front matter YAML no topo de
   `<name>.summary.md` ([Skill de agente](agent-skill.md)). Não são escritos por este módulo; ele só os *lê*, e
   eles **vencem** os outros (`Details.FromSummary`).
2. **Um modelo de linguagem local** (padrão `Details.Provider = "local"`): um modelo GGUF de 3–6 GB rodado pelo
   llama.cpp neste computador. Nada sai do computador.
3. **A API de um provedor de IA** (`Details.Provider = "anthropic" | "openai" | "google"`): o texto compacto da
   transcrição e o vocabulário são enviados por HTTPS ao provedor com a chave de API do usuário; o provedor
   cobra da conta.

As partes difíceis, que a maior parte desta página explica, são:

- **Dizer a um modelo pequeno exatamente o que fazer**, e **não confiar na resposta dele**: ele precisa
  responder só JSON de um formato fixo, e mesmo assim o Earshot confere o JSON de novo, descarta pessoas cujos
  nomes nunca foram ditos, descarta tags genéricas e limita todos os tamanhos.
- **Fazer reuniões longas caberem** na janela de contexto do modelo local (24.576 tokens): contar os tokens com
  o próprio tokenizador do modelo, dividir nas quebras de linha, descrever cada parte e depois juntar as partes.
- **Rodar um servidor HTTP local com segurança**: escutar só em `127.0.0.1`, exigir uma chave aleatória feita
  para esta execução, proibir acesso à internet, encerrá-lo junto com o Earshot e pará-lo assim que o lote
  termina, para devolver a memória e a placa de vídeo.
- **Proteger a chave de API**: guardada só no Gerenciador de Credenciais do Windows, enviada só para três hosts
  HTTPS fixos no código (uma lista de permitidos que variáveis de ambiente não conseguem mudar) e apagada de
  toda mensagem de erro.

```mermaid
flowchart TD
    A["Chamador: gravador após uma transcrição,<br/>'earshot details run', app"] --> B["DetailsGenerator.DescribeAllAsync"]
    B -->|"Details.UsesApi"| C["ApiDetails.Create<br/>(chave do ApiKeyVault)"]
    B -->|"local"| D["LocalModelTurn.TakeAsync<br/>(details.lock)"]
    D --> E["DetailsGenerator.StartAsync<br/>→ LlamaServer.StartAsync"]
    C --> F["DescribeEachAsync<br/>(uma reunião por vez)"]
    E --> F
    F --> G["DetailsPrompt.PrepareAsync<br/>(texto compacto, prompt de sistema)"]
    G --> H{"API ou local?"}
    H -->|API| I["ApiDetails.AskAsync<br/>IChatClient → Guard → HTTPS"]
    H -->|local| J["contar tokens → cabe?<br/>senão dividir, descrever as partes, combinar"]
    J --> K["LlamaServer.CompleteJsonAsync<br/>POST /v1/chat/completions"]
    I --> L["DetailsPrompt.Parse<br/>(pessoas citadas, tags, limites)"]
    K --> L
    L --> M["MeetingDetailsFile.Write<br/>&lt;name&gt;.details.json"]
    F -->|"fim do lote"| N["Dispose: encerra o llama-server,<br/>libera o lock"]
```

E a mesma coisa no tempo, para uma reunião local:

```mermaid
sequenceDiagram
    participant R as RecordingEngine
    participant G as DetailsGenerator
    participant S as LlamaServer
    participant L as llama-server.exe
    R->>G: DescribeAllAsync(options, [path])
    G->>G: LocalModelTurn.TakeAsync (details.lock)
    G->>S: StartAsync(server, model, useGpu, 24576)
    S->>L: inicia o processo (127.0.0.1, porta livre, LLAMA_API_KEY, --offline)
    loop a cada 250 ms, até 3 min
        S->>L: GET /health
    end
    G->>S: CountTokensAsync(system + user sem a transcrição)
    S->>L: POST /tokenize
    G->>S: CountTokensAsync(transcrição compacta)
    G->>S: CompleteJsonAsync(system, user, schema, 700)
    S->>L: POST /v1/chat/completions (json_schema, temperature 0.2)
    L-->>S: {"choices":[{"message":{"content":"{...}"}}]}
    G->>G: DetailsPrompt.Parse → MeetingDetailsFile.Write
    G->>S: DisposeAsync → Kill(entireProcessTree)
    G->>G: libera o details.lock (DeleteOnClose)
```

---

## DescribedMeeting

```csharp
public sealed record DescribedMeeting(string TranscriptPath, MeetingDetails? Details, string? Error, TimeSpan Elapsed);
```

O resultado de uma reunião num lote. Exatamente um entre `Details` / `Error` é preenchido. `Elapsed` é medido
com um `Stopwatch` por reunião. Ele é entregue ao callback `onEach` do chamador assim que a reunião termina, que
é como `earshot details run` imprime `3/12 2026-12-04/0902-ms-teams.md (41s)` e como o app atualiza
"Escrevendo detalhes: 3 de 18 reunião(ões)…".

---

## DetailsGenerator

[`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) é o ponto de entrada do módulo.
Ele tem duas faces:

- **Métodos estáticos** que todo mundo chama: `Problem` (dá para escrever detalhes agora?) e `DescribeAllAsync`
  (descrever um lote com o provedor que estiver configurado).
- **Uma instância** que é dona de um `LlamaServer` em execução e descreve reuniões com ele (`StartAsync`,
  `DescribeAsync`, `DisposeAsync`). Só o caminho local cria uma.

### Constantes

```csharp
public const int ContextSize = 24_576;      // tokens the model reads at once; a one-hour meeting is about 12,000
private const int LocalAnswerTokens = 700;  // room for the local model's answer (details ≈ 300 tokens, no reasoning)
private const int PromptSafetyTokens = 256; // slack, because counting the prompt is not exact
private const int MaxParts = 40;            // past this many parts, give up making each part fit
```

`24_576` é 24 × 1024. Os números "reunião de uma hora ≈ 12.000 tokens" e "detalhes ≈ 300 tokens" vêm dos
próprios comentários do código. Por que a contagem do prompt "não é exata": o Earshot conta o texto das
mensagens de sistema e de usuário, mas o servidor as embrulha no **chat template** do modelo (marcadores de papel
e tokens especiais) antes de o modelo vê-las; é para esses tokens extras que serve a folga de 256 tokens. (Veja
[Por dentro: chat templates](../02-fundamentals/05-language-models-local-and-api.md#por-dentro-chat-templates).)

### Campos e construção

```csharp
private readonly EarshotOptions _options;
private readonly LanguageModel _model;
private readonly LlamaServer _server;

public string ModelName => _model.Name;
public string? Device => _server.Device;
```

O construtor é privado: a única maneira de obter uma instância é `StartAsync`, que inicia o servidor antes.
`ModelName` e `Device` são públicos, mas nada na solução os lê hoje (veja as constatações).

### `StartAsync` — iniciar o modelo local

```csharp
public static async Task<DetailsGenerator> StartAsync(EarshotOptions options, CancellationToken cancellationToken, int contextSize = ContextSize)
{
    var model = DetailsCatalog.Find(options.Details.Model) ?? throw new InvalidOperationException($"Unknown language model '{options.Details.Model}'.");
    var server = await LlamaServer.StartAsync(
        DetailsCatalog.ServerPath(options.Model),
        DetailsCatalog.ModelPath(options.Model, model),
        options.Details.UseGpu,
        contextSize,
        cancellationToken);
    return new DetailsGenerator(options, model, server);
}
```

1. Procura o modelo configurado (`qwen3.5-4b` por padrão) no catálogo. O validador já rejeita nomes
   desconhecidos, então o throw é uma rede de segurança.
2. Os dois caminhos vêm da **pasta dos modelos** (`Model.Directory`, padrão `%LOCALAPPDATA%\Earshot\models`), a
   mesma pasta dos modelos do Whisper: o llama.cpp fica em `models\llama.cpp-b13004\llama-server.exe`, e o
   arquivo GGUF diretamente em `models\`.
3. `contextSize` só é um parâmetro para que um teste possa forçar um contexto minúsculo (4.096) e exercitar o
   caminho de "ler em partes" com um modelo real
   (`LocalModelTests.Reads_a_meeting_too_long_for_the_context_in_parts`).

### `Problem` — dá para escrever detalhes agora?

```csharp
public static string? Problem(EarshotOptions options, ApiKeyVault? vault = null)
{
    if (options.Details.UsesApi)
    {
        return ApiDetails.Problem(options, vault);
    }

    return DetailsCatalog.Missing(options) is { Count: > 0 } missing
        ? $"{string.Join(" and ", missing.Select(m => m.Name))} is not downloaded (download it on the AI summaries page or with 'earshot details download')"
        : null;
}
```

Retorna `null` quando está tudo pronto, ou uma frase que se encaixa depois de "Meeting details are on, but …"
(é exatamente assim que o gravador registra no log). Com um provedor, o problema é "não há chave de API";
localmente, é "llama.cpp b13004 and qwen3.5-4b is not downloaded". `DetailsService.Ready` e `AiViewModel.Ready`
do app são só `Problem(...) is null`. O commit `3051cf6` mudou essas mensagens para apontar para a página
**Resumos com IA** do app, onde as configurações ficam agora (antes ficavam na página Modelos).

### `DescribeAllAsync` — descrever um lote

```csharp
public static Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
    EarshotOptions options, IReadOnlyList<string> transcripts, Action<DescribedMeeting>? onEach, CancellationToken cancellationToken) =>
    DescribeAllAsync(options, transcripts, onEach, ApiConnection.Default, cancellationToken);

internal static async Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
    EarshotOptions options, IReadOnlyList<string> transcripts, Action<DescribedMeeting>? onEach,
    ApiConnection connection, CancellationToken cancellationToken)
{
    var results = new List<DescribedMeeting>();
    if (transcripts.Count == 0)
    {
        return results;
    }

    if (options.Details.UsesApi)
    {
        using var api = ApiDetails.Create(options, connection);
        Log.Info($"Writing the details of {transcripts.Count} meeting(s) with {api.ProviderId} ({api.Model}).");
        return await DescribeEachAsync(transcripts, api.DescribeAsync, results, onEach, cancellationToken);
    }

    // One language model at a time on this computer (the recorder and the app may both want one).
    await using var turn = await LocalModelTurn.TakeAsync(cancellationToken);
    await using var generator = await StartAsync(options, cancellationToken);
    return await DescribeEachAsync(transcripts, generator.DescribeAsync, results, onEach, cancellationToken);
}
```

Linha por linha:

- A sobrecarga pública passa `ApiConnection.Default` (o cofre real, os hosts reais). Os testes chamam a
  sobrecarga internal com um cofre de teste e um servidor falso ([ApiConnection](#apiconnection)).
- Uma lista vazia retorna na hora: **nenhum servidor é iniciado** à toa.
- **Caminho da API:** um `ApiDetails` (um `HttpClient`, um cliente de SDK) para o lote inteiro, descartado no
  final pelo `using`. `ApiDetails.Create` lança `InvalidOperationException` se não houver chave.
- **Caminho local:** dois recursos `await using`, liberados em ordem inversa no final:
  1. `LocalModelTurn.TakeAsync` — um arquivo de lock para que **só um processo do Earshot rode um modelo de linguagem por
     vez** (o gravador e o app são processos separados e os dois podem querer um; duas cópias de um modelo de
     3–6 GB não caberiam na maioria das placas de vídeo). A leitura final da detecção de tarefas pega a mesma vez
     ([abaixo](#localmodelturn--um-modelo-por-computador)).
  2. `StartAsync` — o processo llama-server, **iniciado uma vez para o lote**, e não uma vez por reunião
     (carregar o modelo leva segundos), e encerrado quando o lote termina.
- Os dois caminhos compartilham `DescribeEachAsync`; eles só diferem na função `describe` passada
  (`api.DescribeAsync` ou `generator.DescribeAsync`). Este é o padrão strategy com um delegate.
- **Não há fallback** de um provedor para o modelo local. O comentário XML diz isso, o commit que adicionou os
  provedores (`2d3a5f9`) repete ("não há fallback para o modelo local"), e o teste
  `The_key_is_never_logged_or_saved_with_the_details` garante isso: uma reunião que a API não conseguiu
  descrever fica sem detalhes. O código não dá o motivo; uma leitura razoável é que o usuário escolheu um motor
  de propósito, e o local pode nem estar baixado (ele precisa de gigabytes e, idealmente, de uma placa de vídeo).

### `DescribeEachAsync` — uma reunião por vez, falhas isoladas

```csharp
foreach (var path in transcripts)
{
    var watch = Stopwatch.StartNew();
    DescribedMeeting result;
    try
    {
        var details = await describe(path, cancellationToken);
        MeetingDetailsFile.Write(path, details);
        result = new DescribedMeeting(path, details, null, watch.Elapsed);
        Log.Info($"Details of {Path.GetFileName(path)} written in {watch.Elapsed.TotalSeconds:0.0}s: {MeetingDetailsFile.Describe(details)}");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or HttpRequestException or TimeoutException)
    {
        result = new DescribedMeeting(path, null, ex.Message, watch.Elapsed);
        Log.Warning($"Could not write the details of {Path.GetFileName(path)}: {ex.Message}");
    }

    results.Add(result);
    onEach?.Invoke(result);
}
```

- **Sequencial**, não paralelo: o llama-server é iniciado com `--parallel 1`, e, para os provedores, isso mantém
  previsíveis o custo e os limites de taxa.
- O **filtro de exceção** lista as falhas que pertencem a *uma reunião* (arquivo ilegível, não é transcrição,
  JSON ruim, provedor recusou, erro de rede, timeout). Elas viram um `DescribedMeeting` com `Error`, e o lote
  **continua** com a próxima reunião. Qualquer outra coisa (principalmente `OperationCanceledException` quando o
  usuário cancela) não é capturada e encerra o lote inteiro.
- A linha de log diz o assunto e as tags (`MeetingDetailsFile.Describe`), **nunca a transcrição**. Os logs do
  Earshot nunca contêm o que foi dito.
- A escrita usa `MeetingDetailsFile.Write`, que passa por um arquivo temporário
  ([Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md)), então o app que lê a lista nunca vê
  metade de um arquivo JSON.

### `DescribeAsync` — uma reunião com o modelo local

```csharp
public async Task<MeetingDetails> DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
{
    var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);
    var overhead = await _server.CountTokensAsync(system + DetailsPrompt.User(meeting, _options, ""), cancellationToken);
    var budget = _server.ContextSize - LocalAnswerTokens - overhead - PromptSafetyTokens;
    var tokens = await _server.CountTokensAsync(compact, cancellationToken);
    if (tokens <= budget)
    {
        return await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), compact, cancellationToken);
    }

    // Too long for one read: describe each part, then join the parts' details.
    var parts = await SplitToFitAsync(compact, tokens, budget, cancellationToken);
    Log.Info($"{Path.GetFileName(transcriptPath)} has {tokens} tokens: reading it in {parts.Count} parts.");
    var described = new List<MeetingDetails>();
    for (var i = 0; i < parts.Count; i++)
    {
        described.Add(await AskAsync(system, DetailsPrompt.User(meeting, _options, parts[i], i, parts.Count), parts[i], cancellationToken));
    }

    return await AskAsync(system, DetailsPrompt.Combine(meeting, _options, described), compact, cancellationToken);
}
```

1. `PrepareAsync` lê e compacta a transcrição e monta o prompt de sistema no idioma da reunião (compartilhado
   com o caminho da API desde o commit `f82b85b`, "uma transcrição é preparada para os seus detalhes num só
   lugar").
2. **Overhead:** os tokens de tudo *exceto* a transcrição — o prompt de sistema mais o prompt de usuário com uma
   transcrição vazia (contexto da reunião, explicação dos rótulos, vocabulário). Ele é contado com o **próprio
   tokenizador do modelo** pelo `/tokenize` do llama-server, porque as contagens de tokens diferem entre
   modelos.
3. **Orçamento** = contexto − resposta − overhead − folga. *Ilustrativo:* 24.576 − 700 − 900 − 256 ≈ 22.700
   tokens para a transcrição.
4. **Cabe:** uma requisição. Repare no terceiro argumento de `AskAsync`, o texto usado para conferir quais
   pessoas foram realmente citadas (aqui, a transcrição compacta inteira).
5. **Não cabe:** divide em partes que caibam cada uma (`SplitToFitAsync`), descreve cada parte com um
   cabeçalho "Transcript, part 2 of 3 (describe only this part):", depois uma última requisição (`Combine`) que
   recebe só os detalhes das partes (assunto, tags, pessoas, resumo de cada parte) e escreve os detalhes da
   reunião inteira. Isto é um pequeno **map-reduce**: map = descrever cada parte, reduce = combinar os resumos.
6. Para cada parte, a conferência das pessoas usa o texto **daquela parte**; para a combinação final, a
   transcrição **inteira**. Assim, um nome que o modelo inventa ao combinar também é descartado.

### `SplitToFitAsync` — o menor número de partes que caibam

```csharp
var count = (int)Math.Ceiling(tokens / (double)budget);
while (true)
{
    var parts = DetailsPrompt.Split(compact, count);
    var largest = 0;
    foreach (var part in parts)
    {
        largest = Math.Max(largest, await _server.CountTokensAsync(part, cancellationToken));
    }

    if (largest <= budget || count > MaxParts)
    {
        return parts;
    }

    count++;
}
```

- Começa pelo mínimo teórico: *ilustrativo*, 50.000 tokens / 22.700 → 3 partes.
- `DetailsPrompt.Split` corta por **caracteres** e nunca no meio de uma linha, então as partes são desiguais e
  uma parte ainda pode passar do orçamento em **tokens** (alguns textos são mais densos em tokens que outros,
  por exemplo números ou nomes). Por isso ele conta cada parte de verdade e, se a maior não couber, tenta com uma
  parte a mais.
- `count > MaxParts` interrompe o loop: passado de cerca de 40 partes, ele devolve o que tem, mesmo que a maior
  ainda não caiba (o llama-server então vai recusar aquela parte e a reunião falha com um erro claro, em vez de
  ficar em loop para sempre).

### `LocalModelTurn` — um modelo por computador

Uma classe estática pública própria ([`LocalModelTurn.cs`](../../../../src/Earshot.Core/Details/LocalModelTurn.cs)),
porque dois recursos a usam: o `DescribeAllAsync` acima e a leitura final da detecção de tarefas com o modelo local.

```csharp
public static async Task<IAsyncDisposable> TakeAsync(CancellationToken cancellationToken)
{
    var path = Path.Combine(EarshotPaths.LocalDir, "details.lock");
    Directory.CreateDirectory(EarshotPaths.LocalDir);
    while (true)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // in use (or being deleted) by another process
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
```

- Ela devolve um `IAsyncDisposable` (o `FileStream`), não o stream: quem chama só pode devolver a vez
  (`await using`).
- Um **arquivo aberto com `FileShare.None`** é um lock entre processos: enquanto um processo o mantém aberto,
  qualquer outro `open` falha com uma violação de compartilhamento (`IOException`).
- Por que um arquivo e não um mutex nomeado (que o Earshot usa em outros lugares, veja
  [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md))? Um mutex pertence a uma *thread*, e um
  método `async` pode continuar numa thread diferente depois de um `await`, então liberá-lo a partir da thread
  certa é complicado. Um handle de arquivo pertence ao *processo*, funciona bem através de `await` e — como diz
  o comentário — **o Windows o fecha se o processo morrer**, então uma queda nunca deixa o lock preso.
- `DeleteOnClose` remove o arquivo quando ele é liberado. Enquanto ele está sendo apagado, outro processo que
  tenta abri-lo recebe `UnauthorizedAccessException` (um arquivo "com exclusão pendente"), por isso esse tipo
  também está no filtro.
- Ele espera consultando a cada 2 segundos, cancelável com o token.
- O caminho fica dentro de `EarshotPaths.LocalDir`, que segue `EARSHOT_HOME`
  ([Variáveis de ambiente](../08-concepts/environment-variables.md)): uma cópia portátil ou de teste tem o seu
  próprio lock.
- O caminho da API **não** pega este lock: nada pesado roda no computador.
- A **detecção de tarefas** ([`TaskDetector.OnTranscribedAsync`](core-task-detection.md)) o pega quando
  `TaskModels.IsLocal(options)`, só para a leitura final: o gravador escreve os detalhes da reunião nesse mesmo
  momento (os dois rodam lado a lado, e um handle com `FileShare.None` também barra uma segunda abertura no mesmo
  processo). Ela devolve a vez no `finally`, depois que o seu llama-server parou. As verificações ao vivo durante a
  reunião nunca o pegam: segurá-lo durante a reunião inteira faria os detalhes da reunião anterior esperarem, e a
  fila de transcrição atrás deles. O parâmetro opcional `localTurn` do construtor do `TaskDetector` deixa os testes
  passarem uma vez falsa.

### `AskAsync` — uma requisição, uma interpretação

```csharp
private async Task<MeetingDetails> AskAsync(string system, string user, string transcript, CancellationToken cancellationToken)
{
    var answer = await _server.CompleteJsonAsync(system, user, DetailsPrompt.Schema(), LocalAnswerTokens, cancellationToken);
    return DetailsPrompt.Parse(answer, _options, _model.Name, transcript);
}
```

`DetailsPrompt.Schema()` com o seu padrão `limits: true` também limita o tamanho das listas (`maxItems`), o que
o llama.cpp impõe. O nome do modelo (`qwen3.5-4b`) é guardado nos detalhes como `Model`; a fonte tem como padrão
`DetailsSource.Local`.

### `DisposeAsync`

`public ValueTask DisposeAsync() => _server.DisposeAsync();` — para o servidor. Como `DescribeAllAsync` usa
`await using`, isso acontece mesmo quando o lote lança exceção ou é cancelado.

---

## PreparedTranscript

```csharp
public sealed record PreparedTranscript(MeetingEntry Meeting, string Compact, string System);
```

O que `DetailsPrompt.PrepareAsync` devolve, desconstruído pelos dois caminhos com
`var (meeting, compact, system) = ...`:

- `Meeting` — o `MeetingEntry` lido do cabeçalho da transcrição por `TranscriptLibrary.Describe`: app, início,
  duração, idioma, título da janela ([Output](core-output.md)).
- `Compact` — a transcrição em poucos tokens (veja [`Compact`](#compact--a-transcrição-em-poucos-tokens)).
- `System` — o prompt de sistema no idioma da reunião.

---

## DetailsPrompt

[`DetailsPrompt.cs`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs) é uma `static partial class` (partial
por causa das expressões regulares geradas por source generator com `[GeneratedRegex]`). Ela guarda **tudo
sobre a conversa com o modelo**: o que perguntar, em que formato a resposta precisa vir e como lê-la e limpá-la.
Tanto o caminho local quanto o da API a usam, então os dois recebem as mesmas instruções e as mesmas
verificações de segurança.

### `Schema` — o formato da resposta

```csharp
public static JsonObject Schema(bool limits = true) => new()
{
    ["type"] = "object",
    ["properties"] = new JsonObject
    {
        ["subject"] = new JsonObject { ["type"] = "string" },
        ["tags"] = List(limits ? 6 : null),
        ["people"] = List(limits ? MeetingDetails.MaxPeople : null),
        ["summary"] = new JsonObject { ["type"] = "string" },
    },
    ["required"] = new JsonArray("subject", "tags", "people", "summary"),
    ["additionalProperties"] = false,
};
```

Isto é um [JSON Schema](https://json-schema.org/). Renderizado, fica assim:

```json
{
  "type": "object",
  "properties": {
    "subject": { "type": "string" },
    "tags":    { "type": "array", "items": { "type": "string" }, "maxItems": 6 },
    "people":  { "type": "array", "items": { "type": "string" }, "maxItems": 12 },
    "summary": { "type": "string" }
  },
  "required": ["subject", "tags", "people", "summary"],
  "additionalProperties": false
}
```

- O llama.cpp transforma um JSON schema numa **gramática** e, a cada passo, só deixa o modelo escolher tokens que
  mantenham a saída válida em relação a ela. Assim, o modelo local *só consegue* escrever JSON como este
  ([Saída estruturada](../02-fundamentals/05-language-models-local-and-api.md#saída-estruturada-modo-json-e-json-schema)).
- `limits: false` é para os **provedores**: o comentário XML diz que as APIs deles "aceitam só parte do JSON
  Schema", então eles recebem o formato simples, sem `maxItems`. As listas são limitadas de qualquer jeito na
  leitura (`MeetingDetails.Clean`).
- Repare na pequena divergência: o prompt e o schema pedem no máximo 6 tags, enquanto `MeetingDetails.MaxTags`
  é 8 (esse limite também vale para o front matter dos agentes).

### `System` — as instruções

O prompt de sistema é um raw string literal interpolado (`$"""…"""`). As regras dele, uma a uma, e por que cada
uma está ali (o texto do prompt, em inglês, é citado como está no código):

| Regra no prompt | Por quê |
|---|---|
| "You read meeting transcripts made by speech recognition and write short details that help someone find the meeting later" | Declara o objetivo: ser encontrável, não uma ata. |
| "Answer with JSON only" + os quatro campos | Mesmo com um schema, dizer isso ajuda o modelo a pôr o conteúdo certo em cada campo. |
| subject: "short specific title of at most 8 words. Name the project, client, system or feature… never just "Meeting", "Reunião", "Call" or "Daily"" | Assuntos genéricos são inúteis numa lista. Aparecem palavras em português porque as reuniões do dono do projeto são em português. |
| tags: "3 to 6… projects, clients, systems… (not people)… No generic tags such as "meeting", "reunião"…" | As tags servem para a pesquisa; as pessoas têm o seu próprio campo. |
| people: "Only names actually said in the transcript (the list of names and terms is only for spelling: it does not say who took part). Never generic labels such as "Me", "Eu", "Others", "Speaker 1" or "Pessoa 2"" | Modelos pequenos tendem a copiar todos os nomes do vocabulário para "people" (o comentário do código em `Parse` diz isso). O código também impõe isso. |
| summary: "one or two sentences, at most 60 words, with why… and what came out of it" | Curto o bastante para aparecer numa lista. |
| "Write "subject", "tags" and "summary" in {LanguageName(language)}" | Os detalhes seguem o idioma da reunião, não o inglês. |
| "Speech recognition gets names and technical terms wrong: fix them with the list of names and terms when one clearly matches. Never invent facts, names or decisions." | O Whisper pode escrever, por exemplo, "Brasquem" em vez de "Braskem" (*ilustrativo*); o vocabulário permite que o modelo corrija. |
| "Speaker labels are anonymous and sometimes mix two people: … only say who did or said something when the transcript makes it clear" | Os rótulos da diarização (`Speaker 1`) podem estar errados ([Diarização de falantes](../02-fundamentals/04-speaker-diarization.md)); o README admite que modelos pequenos às vezes atribuem algo à pessoa errada. |
| "When the transcript has almost no content… say so in the summary and leave "tags" and "people" empty" | Faz par com o `(no speech was detected)` de `PrepareAsync`. |

`LanguageName(code)` transforma `"pt"` em `"Portuguese"` com `CultureInfo.GetCultureInfo(code).EnglishName`, e
recorre a `"the language of the transcript"` para `null`, `"auto"`, códigos desconhecidos ou inválidos (uma
`CultureNotFoundException`, ou uma cultura cujo nome em inglês começa com "Unknown").

### `PrepareAsync` — ler a transcrição uma vez para os dois caminhos

```csharp
var meeting = TranscriptLibrary.Describe(transcriptPath)
    ?? throw new InvalidDataException($"{Path.GetFileName(transcriptPath)} is not an Earshot transcript.");
var compact = Compact(await File.ReadAllTextAsync(transcriptPath, cancellationToken));
if (compact.Trim().Length == 0)
{
    compact = "(no speech was detected)";
}

return new PreparedTranscript(meeting, compact, System(meeting.Language ?? options.Transcription.Language));
```

- Um arquivo que não é transcrição do Earshot lança `InvalidDataException` → o lote registra um erro para ele e
  continua.
- Uma reunião vazia ainda recebe uma requisição com um `(no speech was detected)` explícito, para que o modelo
  siga a regra de "quase nenhum conteúdo" em vez de inventar.
- **Idioma:** o idioma da reunião (do cabeçalho dela) vence o configurado
  (`A_transcript_is_prepared_once_for_the_local_model_and_the_providers` confere que uma reunião `pt` recebe as
  instruções em português mesmo com `Transcription.Language = "en"`).

### `User` — o contexto da reunião e a sua transcrição

```csharp
public static string User(MeetingEntry meeting, EarshotOptions options, string transcript, int part = 0, int parts = 1) =>
    User(meeting, options, parts > 1 ? $"Transcript, part {part + 1} of {parts} (describe only this part):" : "Transcript:", transcript);
```

A sobrecarga privada monta:

```
Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.
Title shown by the app: "Daily".
"Me" is the person who recorded the meeting; "Others" and "Speaker N" are the other participants.
How to spell names and terms that may come up (only for spelling; not who took part): SEFIN, Braskem.

Transcript:
[00:02] Speaker 1: Bom dia. Vamos falar da SEFIN.
...
```

- A duração é arredondada para minutos, no mínimo 1 (`Math.Max(1, …)`).
- A linha do título só aparece quando o app mostrou um título de janela.
- A frase dos rótulos usa os rótulos **configurados** pelo usuário (`Output.MeLabel`, `OthersLabel`,
  `SpeakerLabelTemplate` com `{n}` mostrado como `N`), então uma configuração em português diz `"Eu"`,
  `"Outros"`, `"Pessoa N"`.
- A linha do vocabulário só aparece se houver vocabulário, e diz duas vezes que ele serve só para a grafia.
- `CultureInfo.InvariantCulture` mantém o formato da data estável, seja qual for o idioma do Windows.

### `Combine` — juntando as partes de uma reunião longa

```csharp
for (var i = 0; i < parts.Count; i++)
{
    var p = parts[i];
    notes.AppendLine(CultureInfo.InvariantCulture, $"Part {i + 1}: subject: {p.Subject}; tags: {string.Join(", ", p.Tags)}; people: {string.Join(", ", p.People)}; summary: {p.Summary}");
}

// The heading is chosen here, never replaced afterwards: the title, the vocabulary or a part's summary may say "Transcript:" too.
return User(meeting, options, "This meeting was long, so it was read in parts. Details of each part, in order (write the details of the whole meeting from them):", notes.ToString());
```

O comentário registra a correção de um bug (commit `23efe30`): a primeira versão montava o prompt de usuário
normal e depois fazia `.Replace("Transcript:", "This meeting was long…")`, o que também reescrevia qualquer
`Transcript:` dentro do título da janela, do vocabulário ou do resumo de uma parte. Agora o cabeçalho é passado
como argumento, então nada é substituído. O teste
`Combining_the_parts_keeps_a_title_or_summary_that_says_transcript` garante isso.

### `Compact` — a transcrição em poucos tokens

Uma linha de transcrição em Markdown se parece com `**[00:00:05] Pessoa 1:** Vamos falar da SEFIN.` Os
marcadores de negrito, a hora `00:`, as linhas em branco entre as falas e o cabeçalho custam tokens e não dizem
nada ao modelo. `Compact`:

```csharp
foreach (var raw in Body(transcript))                     // skip the YAML front matter
{
    var line = raw.TrimEnd('\r').Trim();
    if (!TranscriptFormat.TryParseLine(line, out var time, out var who, out var text))
    {
        if (TranscriptFormat.MarkdownScreenshot().Match(line) is { Success: true } shot)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(shot.Groups[1].Value)}] (screenshot: {shot.Groups[2].Value.Trim()})");
            speaker = null;
        }

        continue;                                         // headings, blank lines, anything else
    }

    if (string.IsNullOrWhiteSpace(text)) continue;

    if (who == speaker)                                   // same speaker again: join to the previous line
    {
        builder.Length -= Environment.NewLine.Length;
        builder.Append(' ').Append(text.Trim()).AppendLine();
    }
    else
    {
        builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(time)}] {who}: {text.Trim()}");
        speaker = who;
    }
}
```

Entrada e saída reais de `DetailsPromptTests.Compacts_the_transcript_joining_a_speakers_lines`:

```markdown
---
app: ms-teams
start: 2026-12-03T09:02:52-03:00
---

# Transcript 2026-12-03 09:02 (ms-teams)

**[00:00:02] Pessoa 1:** Bom dia.

**[00:00:05] Pessoa 1:** Vamos falar da SEFIN.

![Screenshot 00:00:09 - Nota do Milhão - Edge](0902-ms-teams/00-00-09.png)

**[00:00:11] Eu:** Combinado, Túlio.

**[01:02:03] Pessoa 2:** Até amanhã.
```

vira

```
[00:02] Pessoa 1: Bom dia. Vamos falar da SEFIN.
[00:09] (screenshot: Nota do Milhão - Edge)
[00:11] Eu: Combinado, Túlio.
[01:02:03] Pessoa 2: Até amanhã.
```

- `Body` pula um bloco de front matter YAML (primeira linha `---`, até o próximo `---`), tolerando um BOM.
- `TranscriptFormat.TryParseLine` entende tanto o formato Markdown quanto o de texto puro, então transcrições
  `.txt` também são compactadas (a segunda asserção do teste).
- Linhas consecutivas da mesma pessoa são juntadas; uma captura de tela zera `speaker`, então a próxima linha
  repete o rótulo.
- `Short` transforma `00:12:34` em `12:34` e deixa `01:02:03` como está.
- Uma captura de tela vira `(screenshot: título da janela)`: a imagem nunca é enviada, mas o **título da janela
  faz** parte do texto — com um provedor, esse título vai para o provedor (veja as constatações e o modelo de
  ameaças).

### `Split` — cortar nas quebras de linha

```csharp
var lines = compact.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
var size = compact.Length / parts + 1;
foreach (var line in lines)
{
    if (current.Length > 0 && current.Length + line.Length > size && result.Count < parts - 1)
    {
        result.Add(current.ToString());
        current.Clear();
    }

    current.AppendLine(line);
}
```

Guloso: enche uma parte até que a próxima linha passe do tamanho-alvo, então começa uma nova; nunca mais de
`parts` partes (`result.Count < parts - 1`, o resto vai na última). Concatenar as partes devolve o texto
original (garantido por `Splits_long_transcripts_at_line_breaks`).

### `Parse` — nunca confie na resposta do modelo

```csharp
public static MeetingDetails Parse(string answer, EarshotOptions options, string model, string? transcript = null, string source = DetailsSource.Local)
{
    var json = answer.Trim();
    var start = json.IndexOf('{');
    var end = json.LastIndexOf('}');
    if (start < 0 || end <= start)
    {
        throw new InvalidDataException("The language model did not answer with JSON.");
    }

    JsonNode node;
    try
    {
        node = JsonNode.Parse(json[start..(end + 1)]) ?? throw new InvalidDataException("The language model answered empty JSON.");
    }
    catch (JsonException ex)
    {
        throw new InvalidDataException("The language model answered invalid JSON.", ex);
    }
    // ...
```

1. **Encontrar o JSON** entre o primeiro `{` e o último `}`. A decodificação restrita deveria dar JSON puro, mas
   um modelo de provedor ainda pode embrulhá-lo ("Here it is: {…}", ou um bloco de código Markdown). O teste
   alimenta exatamente `Here it is: {"subject": …}`.
2. **Interpretar** com `JsonNode` (um DOM, não um desserializador tipado): um campo ausente ou com o tipo errado
   vira `null`, nunca uma exceção. Um JSON truncado (`{ "subject": `) lança `InvalidDataException`, que o lote
   relata para aquela reunião.

```csharp
    static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static IEnumerable<string?> List(JsonNode? value) => value is JsonArray array ? array.Select(Text) : [];

    var generic = GenericLabels(options);
    var said = transcript is null ? null : " " + WordsOnly().Replace(TranscriptLibrary.Normalize(transcript), " ") + " ";
    var people = List(node["people"])
        .Where(p => p is not null && !generic(p) && (said is null || Said(p, said)))
        .ToList();
```

3. **Filtro de pessoas.** `said` é a transcrição normalizada por `TranscriptLibrary.Normalize` (minúsculas,
   acentos removidos, espaços em branco reduzidos — [Normalização de texto](../08-concepts/text-normalization-and-search.md)),
   com toda sequência de não letras/dígitos trocada por um espaço (`WordsOnly` = `[^\p{L}\p{N}]+`) e um espaço
   acrescentado nas duas pontas. Uma pessoa só é mantida se:
   - não for um rótulo genérico (`GenericLabels`, abaixo), e
   - `Said(name, said)`: **pelo menos uma palavra do nome com 3 ou mais letras** aparece como palavra inteira
     (`" " + word + " "`) na transcrição. Assim, `"Carlos Rebolledo"` é mantido quando só "Carlos" é dito;
     `"Tulio"` é mantido quando "Túlio" é dito (acentos ignorados); `"Bruna"`, que só está no vocabulário, é
     descartada.

```csharp
    var names = people.SelectMany(p => TranscriptLibrary.Normalize(p).Split(' ')).ToHashSet(StringComparer.Ordinal);
    var tags = List(node["tags"]).Where(t =>
    {
        var normalized = TranscriptLibrary.Normalize(t);
        return t is not null && !GenericTags.Contains(normalized) && !names.Contains(normalized);
    });
    return MeetingDetails.Clean(Text(node["subject"]), tags, people, Text(node["summary"]), source, model, DateTimeOffset.Now);
}
```

4. **Filtro de tags.** Descarta tags genéricas (`meeting`, `reuniao`, `call`, `chamada`, `discussion`,
   `alinhamento`, `conversa`, `geral`… já normalizadas, então `reunião` corresponde a `reuniao`) e qualquer tag
   que seja exatamente uma palavra do nome de uma pessoa mantida (o modelo gosta de usar "Túlio" como tag).
5. `MeetingDetails.Clean` remove espaços, tira repetições, limita tamanhos e quantidades, e carimba `Source`,
   `Model` e `CreatedAt`.

O teste `Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags` mostra tudo de uma vez:

| O modelo respondeu | Mantido | Por quê |
|---|---|---|
| people `Tulio` | ✅ | "Túlio" é dito |
| people `Eu`, `Outros` | ❌ | rótulos Me/Others configurados |
| people `Pessoa 2`, `Speaker 3` | ❌ | rótulo de falante + número |
| people `Bruna` | ❌ | nunca é dita |
| tags `SEFIN`, `Nota do Milhão` | ✅ | |
| tag `reunião` | ❌ | genérica |
| tag `Túlio` | ❌ | uma pessoa |

### `GenericLabels` — o que não é uma pessoa

```csharp
var labels = new HashSet<string>(StringComparer.Ordinal)
{
    "me", "eu", "yo", "others", "outros", "otros", "voce", "user", "usuario", "unknown", "desconhecido", "participante", "participant",
    TranscriptLibrary.Normalize(options.Output.MeLabel), TranscriptLibrary.Normalize(options.Output.OthersLabel),
};
var template = TranscriptLibrary.Normalize(options.Output.SpeakerLabelTemplate).Replace("{n}", "", StringComparison.Ordinal).Trim();
return name =>
{
    var normalized = TranscriptLibrary.Normalize(name);
    var withoutNumber = SpeakerNumber().Replace(normalized, "").Trim();
    return labels.Contains(normalized) || labels.Contains(withoutNumber) ||
           (withoutNumber != normalized && (withoutNumber is "speaker" or "pessoa" or "falante" or "orador" or "persona" || withoutNumber == template));
};
```

Ele devolve uma **closure** (um `Func<string?, bool>`) para que o conjunto seja montado uma vez por resposta.
Palavras em inglês, português e espanhol, mais o que o usuário tiver configurado. Um nome terminado em número
(`SpeakerNumber` = `\s*\d+$`) cuja palavra restante seja uma palavra de falante ou o template configurado
(`"Pessoa {n}"` → `pessoa`) é um rótulo. A verificação `withoutNumber != normalized` significa que um "Speaker"
sem número não é filtrado por esse ramo.

---

## LlamaServer

[`LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) embrulha um processo `llama-server.exe`.
O comentário XML resume as suas quatro promessas: ele **escuta em 127.0.0.1 numa porta livre**, **só responde
com uma chave aleatória feita para esta execução**, **nunca vai à internet** (`--offline`) e **é encerrado junto
com o Earshot** (`ChildProcessJob`). Ele é iniciado para um lote e parado logo em seguida.

> 📖 **Do zero:** [HTTP e servidores de loopback](../08-concepts/http-and-loopback-servers.md),
> [Processo e thread](../08-concepts/process-and-thread.md), [Job objects](../08-concepts/job-objects.md).

### Campos

| Campo / propriedade | O quê |
|---|---|
| `_process` | O `Process` que roda o llama-server. |
| `_http` | Um `HttpClient` com `BaseAddress = http://127.0.0.1:{port}/`, `Timeout = 20 min` e `Authorization: Bearer <key>` em toda requisição. |
| `_log` | Um `StringBuilder` com a saída recente do servidor (stdout + stderr), para as mensagens de erro. |
| `ContextSize` | O contexto com que o servidor foi iniciado. |
| `Device` | O nome da placa de vídeo extraído do log (`null` quando desconhecido ou no processador). |

O timeout de 20 minutos é generoso porque uma requisição **só no processador** com um modelo 9B e um contexto
cheio pode levar minutos.

### `StartAsync` — linha por linha

```csharp
if (!File.Exists(serverPath)) throw new FileNotFoundException("llama.cpp is not installed.", serverPath);
if (!File.Exists(modelPath))  throw new FileNotFoundException("The language model is not downloaded.", modelPath);

var port = FreePort();
var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
```

- Erros claros antes de tentar iniciar qualquer coisa.
- `FreePort()` pede ao Windows uma porta livre ligando um `TcpListener` a `127.0.0.1:0` (porta 0 = "qualquer
  porta livre"), lendo a porta que recebeu e fechando-o.
- A **chave de uso único**: 24 bytes aleatórios do gerador aleatório criptográfico, como 48 caracteres
  hexadecimais minúsculos. Uma nova a cada execução, nunca guardada.

```csharp
var start = new ProcessStartInfo(serverPath)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    WorkingDirectory = Path.GetDirectoryName(serverPath)!,
};
string[] arguments =
[
    "--model", modelPath,
    "--host", "127.0.0.1",
    "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
    "--ctx-size", contextSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    "--parallel", "1",
    "--no-webui",
    "--offline",
    "--reasoning", "off",
    "--no-slots",
];
```

| Opção | Significado | Por que o Earshot a passa |
|---|---|---|
| `UseShellExecute = false`, `CreateNoWindow = true` | Inicia o exe diretamente, sem janela de console | É um auxiliar em segundo plano. |
| `Redirect…` | Captura stdout/stderr | Para o `LogTail` nos erros e para detectar a GPU. |
| `WorkingDirectory` | A pasta do llama.cpp | Para que o exe encontre as suas DLLs (`llama.dll`, `ggml-vulkan.dll`…) ao lado dele. |
| `ArgumentList.Add` (não uma string única) | O .NET coloca cada argumento entre aspas | Um caminho de modelo com espaços (`C:\Users\Ana Maria\…`) continua sendo um argumento só. |
| `--host 127.0.0.1` | Liga só à interface de loopback | Outros computadores da rede não conseguem se conectar. |
| `--port` | A porta livre | Nenhuma porta fixa que possa conflitar. |
| `--ctx-size` | Janela de contexto, 24.576 | O bastante para cerca de duas horas de reunião (pelos 12.000 tokens/hora do código). |
| `--parallel 1` | Um slot de requisição | Uma reunião por vez; toda a memória para um contexto. |
| `--no-webui` | Não serve a página web de chat do llama.cpp | Nada a mostrar; menos superfície de ataque. |
| `--offline` | Nunca baixa nada (o llama-server consegue buscar modelos no Hugging Face) | Promessa: o caminho local nunca fica online. |
| `--reasoning off` | Desliga a saída de "pensamento" | Os detalhes são curtos; o pensamento desperdiçaria o orçamento de resposta de 700 tokens. |
| `--no-slots` | Desliga o endpoint de monitoramento `/slots` | Menos superfície de ataque. |

```csharp
if (useGpu)
{
    start.ArgumentList.Add("--n-gpu-layers");
    start.ArgumentList.Add("all");
}
else
{
    start.ArgumentList.Add("--device");
    start.ArgumentList.Add("none");
    start.ArgumentList.Add("--n-gpu-layers");
    start.ArgumentList.Add("0");
}

start.Environment["LLAMA_API_KEY"] = key; // not on the command line, where other programs could read it
```

- **GPU offload** ([Modelos de linguagem › GPU offload](../02-fundamentals/05-language-models-local-and-api.md#offload-para-a-gpu)):
  `all` coloca todas as camadas da rede na placa de vídeo (build Vulkan: NVIDIA, AMD, Intel). Com
  `Details.UseGpu = false` (ou `earshot details run --cpu`), `--device none` esconde as GPUs e 0 camadas são
  descarregadas: só o processador.
- A chave vai no **ambiente** do processo filho, que o llama-server lê como a sua chave de API. Outros programas
  do mesmo usuário conseguem listar as linhas de comando dos processos (o Gerenciador de Tarefas tem uma coluna
  "Linha de comando"), então um segredo na linha de comando é fácil de ver. (Veja as constatações para uma
  ressalva: o bloco de ambiente também pode ser lido por processos do mesmo usuário, só que de forma menos
  casual.)

```csharp
var process = new Process { StartInfo = start, EnableRaisingEvents = true };
var server = new LlamaServer(process, port, key, contextSize);
process.OutputDataReceived += (_, e) => server.Remember(e.Data);
process.ErrorDataReceived += (_, e) => server.Remember(e.Data);
Log.Info($"Starting llama.cpp with {Path.GetFileName(modelPath)} ({(useGpu ? "graphics card" : "processor")}, context {contextSize}).");
try
{
    process.Start();
    ChildProcessJob.Add(process);
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    await server.WaitReadyAsync(cancellationToken);
    return server;
}
catch
{
    await server.DisposeAsync();
    throw;
}
```

- O objeto `LlamaServer` é criado **antes** de o processo iniciar, para que os handlers de saída tenham onde
  escrever e o `catch` possa descartá-lo.
- `ChildProcessJob.Add(process)` coloca o filho num **job object** do Windows com "kill on job close": se o
  Earshot cair ou for encerrado, o Windows encerra o llama-server também, então ele nunca fica para trás
  segurando gigabytes de memória e a placa de vídeo ([Job objects](../08-concepts/job-objects.md)).
- `BeginOutputReadLine` / `BeginErrorReadLine` iniciam a leitura assíncrona. Sem leitura, um filho falante
  poderia encher o buffer do pipe e travar.
- Tudo o que pode falhar está dentro do `try`: o commit `6660627` moveu `process.Start()` para lá, para que um
  servidor que **não consegue iniciar** (por exemplo, um exe que o Windows se recusa a rodar) descarte o seu
  `HttpClient` e o seu `Process`, e o chamador receba **o próprio erro de inicialização** (uma
  `Win32Exception`), e não outro vindo da limpeza.
  `LlamaServerTests.A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error` escreve "not a program"
  num `llama-server.exe` falso e garante exatamente isso.

### `WaitReadyAsync` — consultar `/health`

```csharp
var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
while (true)
{
    cancellationToken.ThrowIfCancellationRequested();
    if (_process.HasExited)
    {
        throw new InvalidOperationException($"llama.cpp stopped while loading the model (exit code {_process.ExitCode}).\n{LogTail}");
    }

    try
    {
        using var response = await _http.GetAsync("health", cancellationToken);
        if (response.StatusCode == HttpStatusCode.OK) return;
    }
    catch (HttpRequestException)
    {
    }

    if (DateTime.UtcNow > deadline)
    {
        throw new TimeoutException($"llama.cpp did not load the model within 3 minutes.\n{LogTail}");
    }

    await Task.Delay(250, cancellationToken);
}
```

- O llama-server abre a sua porta rapidamente, mas responde a `/health` com "loading" (HTTP 503) até o modelo
  estar na memória; 200 significa pronto. Antes de a porta abrir, `GetAsync` lança `HttpRequestException`
  (conexão recusada) — ignorada, tenta de novo em 250 ms.
- Se o processo **sair** durante o carregamento (arquivo de modelo ruim, falta de memória, problema de driver),
  o erro inclui o código de saída e as **últimas 12 linhas do log dele**, que costumam dizer o porquê.
- Três minutos é o limite para carregar um arquivo de vários GB de um disco lento.

### `CountTokensAsync` — o próprio tokenizador do modelo

```csharp
using var response = await _http.PostAsync("tokenize", Json(new JsonObject { ["content"] = text }), cancellationToken);
var body = await Read(response, cancellationToken);
return body["tokens"]?.AsArray().Count ?? throw new InvalidDataException("llama.cpp did not return tokens.");
```

`POST /tokenize {"content": "..."}` devolve `{"tokens":[…]}`; o Earshot só precisa da contagem.

### `CompleteJsonAsync` — uma resposta restrita

```csharp
var request = new JsonObject
{
    ["messages"] = new JsonArray(
        new JsonObject { ["role"] = "system", ["content"] = system },
        new JsonObject { ["role"] = "user", ["content"] = user }),
    ["temperature"] = 0.2,
    ["top_p"] = 0.9,
    ["max_tokens"] = maxTokens,
    ["response_format"] = new JsonObject
    {
        ["type"] = "json_schema",
        ["json_schema"] = new JsonObject { ["name"] = "meeting_details", ["strict"] = true, ["schema"] = schema },
    },
    ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
};
using var response = await _http.PostAsync("v1/chat/completions", Json(request), cancellationToken);
var body = await Read(response, cancellationToken);
return body["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? throw new InvalidDataException("llama.cpp returned no answer.");
```

- Este é o formato **OpenAI Chat Completions**, que o llama-server implementa. Nenhum SDK é necessário: o
  Earshot monta o JSON à mão com `JsonObject`.
- `temperature 0.2` e `top_p 0.9`: pouca aleatoriedade, para que os detalhes sejam estáveis e factuais
  ([Amostragem](../02-fundamentals/05-language-models-local-and-api.md#amostragem-temperature-e-top-p)).
- `max_tokens 700`: o orçamento de resposta reservado em `DescribeAsync`.
- `response_format: json_schema` com `strict: true`: o JSON restrito por gramática visto acima.
- `chat_template_kwargs.enable_thinking = false`: uma segunda forma (além de `--reasoning off`) de impedir que
  modelos "que pensam", como o Qwen 3.5, raciocinem antes de responder; é passado para o chat template do
  modelo.
- A resposta é o conteúdo da mensagem da primeira escolha: uma string que é, ela mesma, JSON, lida por
  `DetailsPrompt.Parse`.

### `Read`, `Json`, `Truncate`

| Método | O quê |
|---|---|
| `Json(body)` | `StringContent` com UTF-8 e `application/json`. |
| `Read(response)` | Lê o corpo; um status fora de 2xx lança `InvalidOperationException("llama.cpp answered 400: …")`; algo que não é JSON lança `InvalidDataException`. |
| `Truncate(text)` | No máximo 400 caracteres mais `…`, para que um erro nunca despeje um corpo enorme no log. |

### `Remember` e `LogTail` — a saída do servidor

```csharp
lock (_log)
{
    if (_log.Length > 64_000)
    {
        _log.Remove(0, 32_000);
    }

    _log.AppendLine(line);
}

// e.g. "load_tensors: offloaded 37/37 layers to GPU" / "using device Vulkan0 (NVIDIA GeForce RTX 3070 Laptop GPU)"
if (line.Contains("using device", StringComparison.OrdinalIgnoreCase) && line.IndexOf('(') is > 0 and var open && line.LastIndexOf(')') is var close && close > open)
{
    Device = line[(open + 1)..close];
}
```

- Os handlers de saída rodam em threads do thread pool, dois deles (stdout e stderr), daí o `lock`.
- Um **buffer limitado**: passados 64.000 caracteres, os 32.000 mais antigos saem. A memória nunca cresce sem
  limite durante um lote longo.
- `Device` pega o que está entre os parênteses da linha "using device".
- `LogTail` devolve as últimas 12 linhas não vazias.

### `DisposeAsync` — parar e devolver a memória

```csharp
_http.Dispose();
try
{
    if (!_process.HasExited)
    {
        _process.Kill(entireProcessTree: true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _process.WaitForExitAsync(timeout.Token);
    }
}
catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
{
    // Never started, already gone, or still stopping after 10 s.
}

_process.Dispose();
```

- Nenhum pedido de encerramento elegante: o servidor não guarda nenhum dado que valha salvar, então **matar** o
  processo não tem problema.
- Espera até 10 s pela saída, para que, quando o lote termina, a memória de vídeo esteja realmente livre.
- `HasExited` num processo que nunca iniciou lança `InvalidOperationException` — é o caso "never started" do
  comentário. O commit `6660627` também passou a descartar o `CancellationTokenSource` do timeout (antes ele
  vazava um timer).

---

## LanguageModel

```csharp
public sealed record LanguageModel(string Name, string FileName, Uri Uri, long Size, string Sha256, string Description)
{
    public string SizeText => Size >= 1_000_000_000 ? $"{Size / 1e9:0.0} GB" : $"{Size / 1e6:0} MB";
}
```

Um arquivo para download, fixado: nome no catálogo, nome do arquivo no disco, URL exata, tamanho exato em bytes
e SHA-256. Usado tanto para os modelos quanto para o ZIP do llama.cpp (`DetailsCatalog.Runtime`). `SizeText` usa
unidades decimais (1 GB = 10⁹ bytes): `3.0 GB`, `39 MB`.

## DetailsCatalog

[`DetailsCatalog.cs`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs) lista o que o Earshot pode baixar
para o caminho local:

| Nome | Arquivo | Tamanho (bytes) | Descrição no código |
|---|---|---|---|
| `qwen3.5-4b` (padrão) | `Qwen3.5-4B-Q4_K_M.gguf` | 3,032,091,584 | Bons detalhes, rápido; funciona também sem placa de vídeo. |
| `gemma-4-e4b` | `gemma-4-E4B-it-Q4_0.gguf` | 4,590,807,392 | Qualidade parecida, um pouco maior. |
| `qwen3.5-9b` | `Qwen3.5-9B-Q4_K_M.gguf` | 5,680,522,464 | Os melhores detalhes; precisa de uma placa de vídeo com 8 GB. |
| Runtime `llama.cpp b13004` | `llama-b13004-bin-win-vulkan-x64.zip` | 38,612,855 | O build Vulkan oficial das releases do GitHub (MIT). |

`Q4_K_M` e `Q4_0` são **quantizações de 4 bits** ([Quantização de modelos](../08-concepts/model-quantization.md)):
os pesos são guardados em cerca de 4 bits em vez de 16, e é por isso que um modelo de 4 bilhões de parâmetros
tem 3 GB.

| Membro | O quê |
|---|---|
| `RuntimeFolder = "llama.cpp-b13004"` | Uma pasta **por versão** dentro da pasta dos modelos, "para que uma atualização nunca misture arquivos". |
| `Find(name)` | Pelo nome no catálogo **ou** pelo nome do arquivo, sem diferenciar maiúsculas/minúsculas. |
| `ModelPath`, `RuntimeDirectory`, `ServerPath` | Caminhos em `ModelCatalog.Directory(model)` (a pasta dos modelos). |
| `RuntimeInstalled` | Existem tanto `llama-server.exe` **quanto** `llama.dll` (uma pasta copiada pela metade não conta). |
| `IsModelFile(fileName)` | Usado por `ModelCatalog.IsModelFile` para que as ferramentas da pasta dos modelos (mover, limpar) saibam que esses arquivos são do Earshot. |
| `Missing(options)` | O que ainda precisa ser baixado: o runtime e/ou o modelo configurado. Alimenta `Problem`, `earshot details download` e o aviso do app. |

Fixar importa por dois motivos: **segurança** (um arquivo que não corresponde ao SHA-256 é rejeitado, então um
espelho adulterado não consegue enfiar um binário diferente — [Hash criptográfico](../08-concepts/cryptographic-hash.md))
e **reprodutibilidade** (o llama.cpp muda rápido; o código foi testado com as flags do b13004, como
`--reasoning off`).

## DetailsSetup

[`DetailsSetup.cs`](../../../../src/Earshot.Core/Details/DetailsSetup.cs) baixa os arquivos. O seu `HttpClient`
vem de `HashedDownload.CreateClient()` (timeout infinito, `User-Agent: Earshot/<version>`), compartilhado com os
outros downloads ([Shared](core-shared.md)); o commit `bfa24af` os unificou em "um único loop de download com
SHA-256 para os modelos, o CUDA, o llama.cpp e as atualizações".

### `DownloadMissingAsync`

Para cada arquivo em `DetailsCatalog.Missing(options)`: o runtime vai para `InstallRuntimeAsync`, um modelo para
`DownloadModelAsync`. O callback de progresso recebe `(file, 0..1)` para que a CLI possa desenhar uma barra por
arquivo.

### `DownloadModelAsync` — por meio de um arquivo `.partial`

```csharp
var report = Report(language, progress);
await ModelDownloader.DownloadAsync(language.Uri, DetailsCatalog.ModelPath(model, language), (received, _) => report(received), cancellationToken, language.Sha256);
```

É o download dos modelos do Whisper ([Transcrição](core-transcription.md)) com uma regra a mais, o hash: um
download interrompido fica no `.partial` e continua (esses arquivos têm 3 GB ou mais), um segundo Earshot espera o
primeiro, e o nome final só aparece **depois** de conferido o SHA-256 do arquivo inteiro, inclusive o que uma
tentativa anterior deixou. Se não bater, o `.partial` é esvaziado e a próxima tentativa começa do zero.

### `InstallRuntimeAsync` — extrair só o que o servidor precisa

1. Baixa o ZIP para uma pasta de preparação `llama.cpp-b13004.partial`.
2. Extrai só as entradas em que `Needed(entry)` é verdadeiro, **achatadas** (`entry.Name`, não o caminho
   completo).
3. Apaga o ZIP; confere que `llama-server.exe` está lá (senão, `InvalidDataException`).
4. Troca a pasta final pela pasta de preparação (`Directory.Move`).
5. Apaga as pastas `llama.cpp-*` **mais antigas** (não a atual, nem uma `.partial`).

```csharp
internal static bool Needed(string entryName)
{
    if (entryName.Contains('/') || entryName.Contains('\\')) return false;   // only top-level files

    return entryName.Equals("llama-server.exe", StringComparison.OrdinalIgnoreCase) ||
           (entryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
            (!entryName.EndsWith("-impl.dll", StringComparison.OrdinalIgnoreCase) || entryName.Equals("llama-server-impl.dll", StringComparison.OrdinalIgnoreCase))) ||
           entryName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase);
}
```

O ZIP oficial traz muitas ferramentas (`llama-cli.exe`, `llama-bench`…), cada uma com um `-impl.dll`. O Earshot
mantém o servidor, as bibliotecas compartilhadas (`ggml-vulkan.dll`, `llama.dll`…), o `llama-server-impl.dll`
do próprio servidor e as licenças. Rejeitar qualquer entrada com `/` ou `\` também fecha a porta do "zip slip"
(uma entrada chamada `..\..\evil.dll` não pode ser escrita fora da pasta), embora o motivo principal seja só
"apenas o nível de cima".

### `DownloadAsync` — tamanho e hash

```csharp
using var response = await Http.GetAsync(file.Uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
response.EnsureSuccessStatusCode();
var (received, actual) = await HashedDownload.ToFileAsync(response, destination, FileMode.Create, bytes => { /* progress every 0.5% */ }, cancellationToken);
if (received != file.Size)  throw new DownloadInterruptedException($"{file.Name}: download incomplete ({received} of {file.Size} bytes).");
if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException($"{file.Name}: the download does not match the expected SHA-256 (got {actual}).");
```

`ResponseHeadersRead` transmite o corpo em fluxo em vez de guardar 5 GB na memória; o hash é calculado enquanto
se escreve. O progresso só é informado quando andou pelo menos 0,5 % (`value - reported >= 0.005`), para não
inundar a interface.

### `RemoveModel`

Apaga um arquivo de modelo silenciosamente (`SafeFile.TryDelete`).

---

## ApiModelTier, ApiModel, ApiProvider

[`ApiCatalog.cs`](../../../../src/Earshot.Core/Details/ApiCatalog.cs):

```csharp
public enum ApiModelTier { Best, Balanced, Cheapest }

public sealed record ApiModel(string Id, string Name, ApiModelTier Tier, decimal InputPrice, decimal OutputPrice)
{
    public const int HourInputTokens = 15_000;
    public const int HourOutputTokens = 2_000;

    public decimal HourCost => (HourInputTokens * InputPrice + HourOutputTokens * OutputPrice) / 1_000_000m;

    public string HourCostText(CultureInfo culture) => "US$ " + HourCost.ToString(HourCost >= 0.01m ? "0.00" : "0.000", culture);
}

public sealed record ApiProvider(string Id, string Name, string KeysPage, string DefaultModel, IReadOnlyList<ApiModel> Models)
{
    public ApiModel? Find(string? model) => Models.FirstOrDefault(m => m.Id.Equals(model, StringComparison.OrdinalIgnoreCase));
}
```

- **Os preços estão em US$ por milhão de tokens**, separados para entrada (o que você envia) e saída (o que o
  modelo escreve, incluindo o raciocínio dele). `decimal`, não `double`: é dinheiro.
- `HourCost` estima uma hora de reunião como **15.000 tokens de entrada** (transcrição + instruções) e **2.000
  tokens de saída** (resposta + raciocínio). Exemplo com o Claude Opus 5.5 (4,00 / 20,00):
  (15.000 × 4 + 2.000 × 20) / 1.000.000 = (60.000 + 40.000) / 1.000.000 = **US$ 0,10**.
- `HourCostText` mostra 2 casas decimais, ou 3 quando é menos de um centavo (`US$ 0.003` para o Haiku). A CLI
  passa a cultura invariante; o app passa `Loc.Culture`, então em português aparece `US$ 0,10`.
- `Tier` define os rótulos "mais capaz" / "mais barato" em `earshot details models` e no app.

## ApiCatalog

| Provedor (`Id`) | Nome | Página das chaves | Padrão | Modelos: entrada / saída em US$ por M tokens → por hora |
|---|---|---|---|---|
| `anthropic` | Anthropic (Claude) | console.anthropic.com/settings/keys | `claude-opus-5-5` | Opus 5.5 4/20 → 0.10 · Sonnet 5.5 2/10 → 0.05 · Haiku 5.5 0.10/0.50 → 0.003 |
| `openai` | OpenAI (GPT) | platform.openai.com/api-keys | `gpt-6.2-astra` | Astra 8/40 → 0.20 · Sol 2/10 → 0.05 · Terra 1/5 → 0.03 · Luna 0.10/0.50 → 0.003 |
| `google` | Google (Gemini) | aistudio.google.com/apikey | `gemini-3.8-flash` | Carbon 4/20 → 0.10 · Hydrogen 1.5/7.5 → 0.04 · 3.8 Flash 1.5/7.5 → 0.04 · 3.5 Flash-Lite 0.30/2.50 → 0.0095 |

O comentário XML diz que os preços são "das páginas dos provedores, dezembro de 2026", e que a lista "só torna
fácil a escolha comum": **qualquer outro ID de modelo** que o provedor ofereça pode ser usado.

| Membro | O quê |
|---|---|
| `Local = "local"` | O valor de `Details.Provider` para o modelo local. |
| `AnthropicId`, `OpenAIId`, `GoogleId` | Constantes usadas em todo `switch` (o commit `d95ebdc` trocou os literais de string por elas e tornou o Google um caso explícito). |
| `Providers` | `[Anthropic, OpenAI, Google]`, nessa ordem. |
| `Find(id)` | Sem diferenciar maiúsculas/minúsculas; `null` para `local` ou desconhecido. |
| `IsProvider(value)` | `local` ou um provedor conhecido (usado pelo validador e por `--provider`). |
| `IsModelId(model)` | De 1 a 100 caracteres entre letras ASCII, dígitos e `. _ - : /`. Protege a caixa de texto livre "Outro modelo" e a configuração: nenhum espaço, aspas ou caractere de controle consegue chegar ao caminho de uma requisição HTTP (o Google põe o ID do modelo na URL). |

---

## ApiConnection

```csharp
internal sealed record ApiConnection(ApiKeyVault? Vault = null, Uri? TestServer = null)
{
    public static readonly ApiConnection Default = new();
}
```

Uma **costura para testes** (test seam; o commit `e30c572` agrupou o que antes eram dois parâmetros separados).
`Vault` permite que um teste use o seu próprio prefixo no Gerenciador de Credenciais; `TestServer` redireciona as
requisições — *depois* da verificação do host — para um servidor falso local. Ele é `internal`: o próprio código
do Earshot sempre usa `Default`, e só o assembly de testes (via `InternalsVisibleTo`) consegue passar outra
coisa.

---

## ApiDetails

[`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs) escreve os detalhes por meio de um
provedor, com o **SDK .NET oficial** do provedor por trás do `IChatClient` do **Microsoft.Extensions.AI**
([Modelos de linguagem › IChatClient](../02-fundamentals/05-language-models-local-and-api.md#microsoftextensionsai-e-ichatclient)).
Pacotes (de `Directory.Packages.props`): `Anthropic` 13.17.0, `Microsoft.Extensions.AI.OpenAI` 10.11.1
(que traz o `OpenAI`), `Google.GenAI` 2.3.0, `Microsoft.Extensions.AI.Abstractions` 10.11.1.

### Campos

```csharp
public const int AnswerTokens = 16_000;   // room for the answer and the model's reasoning

private readonly EarshotOptions _options;
private readonly ApiProvider _provider;
private readonly string _model;
private readonly string _key;     // kept only to remove it from error messages
private readonly Guard _guard;    // the HTTP handler that enforces the host allow-list
private readonly HttpClient _http;
private readonly IChatClient _client;
```

`AnswerTokens` é muito maior que os 700 do local porque os modelos dos provedores podem **raciocinar** antes de
responder, e os tokens de raciocínio contam para o limite de saída. (Eles também são cobrados como saída, e é
por isso que a estimativa de custo supõe 2.000 tokens de saída, e não 300.)

### `Create` e `Problem`

```csharp
internal static ApiDetails Create(EarshotOptions options, ApiConnection connection) =>
    Create(options, options.Details.Provider, options.Details.ApiModel(options.Details.Provider), connection);

/// <summary>A client of providerId's model, with the key saved for it (task detection).</summary>
public static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiKeyVault? vault = null) =>
    Create(options, providerId, model, new ApiConnection(vault));

internal static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiConnection connection)
{
    var provider = ApiCatalog.Find(providerId) ?? throw new InvalidOperationException($"Unknown provider '{providerId}'.");
    var key = (connection.Vault ?? new ApiKeyVault()).Read(provider.Id)
        ?? throw new InvalidOperationException($"There is no {provider.Name} API key: add it on the AI summaries page of the Earshot app.");
    return new ApiDetails(options, provider, model, key, connection.TestServer);
}
```

- A chave é lida do Gerenciador de Credenciais **uma vez por lote** (na detecção de tarefas, uma vez a cada vez que
  o seu modelo é criado para uma reunião), logo antes de as requisições serem enviadas, e só vive neste objeto.
- `options.Details.ApiModel(provider.Id)` escolhe a configuração certa: `AnthropicModel`, `OpenAIModel` ou
  `GoogleModel`. Cada provedor lembra o seu próprio modelo, então trocar de provedor e voltar mantém a sua
  escolha.
- A detecção de tarefas indica o seu próprio provedor e modelo (`TaskDetection.Provider`, `"summaries"` por padrão =
  o provedor dos detalhes; `TaskDetection.ApiModel(provider)`: `claude-haiku-5-5`, `gpt-6-luna` ou
  `gemini-3.5-flash-lite` por padrão, "a fast and cheap one, as it is asked every few seconds"). É por isso que
  existe a sobrecarga com `providerId` e `model`; a chave é a mesma, salva na página Resumos com IA.
- `Problem(options)` verifica o provedor dos detalhes; `Problem(providerId)`, qualquer provedor (o
  `TaskModels.Problem` da detecção de tarefas o chama). Os dois retornam `null` quando o provedor tem uma chave, uma
  frase quando não tem, e a mensagem do Windows quando o próprio Gerenciador de Credenciais falha
  (`Win32Exception`), então os chamadores nunca quebram só por verificar se está tudo pronto.

### `DescribeAsync`

```csharp
var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);

// The whole meeting at once: every provider's models read far more than the longest meeting.
var answer = await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), cancellationToken);
return DetailsPrompt.Parse(answer, _options, _model, compact, _provider.Id);
```

A mesma preparação e o mesmo `Parse` do caminho local (filtro de pessoas incluído), mas **sem divisão**, e a
fonte é o ID do provedor (`"openai"`), que o `MeetingDetailsFile` guarda para que o app possa dizer "Detalhes
escritos pela OpenAI (GPT) (gpt-6.2-astra)".

O que é enviado: o prompt de sistema, o prompt de usuário (app, data, duração, título da janela, nomes dos
rótulos, vocabulário, transcrição compacta com os títulos de janela das capturas de tela) e o JSON schema.
**Não** é enviado: áudio, capturas de tela (imagens), caminhos de arquivo, configurações. O teste
`Writes_the_details_through_each_provider` garante que o corpo contém a transcrição e o vocabulário, e **não**
contém a chave, o caminho da pasta temporária nem uma `temperature`.

### `AskAsync` — a requisição por meio do `IChatClient`

O `AskAsync` (detalhes) agora é uma chamada ao `AskJsonAsync` geral, que a detecção de tarefas também usa, com o seu
próprio schema (`"meeting_tasks"`) e `TaskPrompt.AnswerTokens` (4.000):

```csharp
internal Task<string> AskAsync(string system, string user, CancellationToken cancellationToken) =>
    AskJsonAsync(system, user, JsonSerializer.SerializeToElement(DetailsPrompt.Schema(limits: false)),
        "meeting_details", "Subject, tags, people and summary of a meeting.", AnswerTokens, cancellationToken);

public async Task<string> AskJsonAsync(string system, string user, JsonElement schema, string schemaName, string schemaDescription, int maxTokens, CancellationToken cancellationToken)
{
    var options = new ChatOptions
    {
        ModelId = _model,
        MaxOutputTokens = maxTokens,
        ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, schemaName, schemaDescription),
    };
    // ...
```

- `ChatOptions` é neutro em relação ao provedor. O adaptador de cada SDK o traduz para a sua própria requisição:
  para a Anthropic, `max_tokens` e `output_config.format` = `json_schema`; para a OpenAI, `response_format` =
  `json_schema`; para o Google, `generationConfig.responseMimeType` = `application/json` (tudo garantido pelos
  testes sobre o corpo da requisição que o servidor falso recebeu).
- **Nenhuma temperatura** é definida (o teste até garante a ausência dela). O código não diz por quê; um motivo
  plausível é que vários modelos de raciocínio atuais rejeitam ou ignoram parâmetros de amostragem, então
  deixá-la de fora é a escolha portável.

```csharp
if (_provider.Id == ApiCatalog.AnthropicId && FallsBack(_model))
{
    // A request a safety classifier declines is answered by another model in the same call, instead of failing.
    options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
    {
        Model = _model,
        MaxTokens = maxTokens,
        Messages = [],
        Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
        Fallbacks = new AnthropicBeta.Messages.Default(),
    };
}
```

- **Fallback no servidor** (beta da Anthropic `server-side-fallback-2026-07-01`): se um classificador de
  segurança recusar a requisição para o modelo escolhido, a Anthropic a responde com outro modelo na mesma
  chamada. Transcrições de reuniões podem conter qualquer coisa que as pessoas disseram, então um falso positivo
  ocasional, de outra forma, deixaria uma reunião sem detalhes.
- `FallsBack(model)` é verdadeiro para IDs que começam com `claude-opus-5`, `claude-sonnet-5-5` ou
  `claude-fable-5`; o Haiku não o usa (o teste confere que o campo `fallbacks` e o cabeçalho `anthropic-beta`
  estão presentes para o Opus e ausentes para o Haiku).
- `RawRepresentationFactory` é a válvula de escape do Microsoft.Extensions.AI: o adaptador parte **deste** objeto
  específico do provedor e preenche o que o `ChatOptions` diz (mensagens, schema…), então recursos que a
  abstração não modela (`Betas`, `Fallbacks`) ainda podem ser definidos. `Messages = []` é um marcador que o
  adaptador preenche.

```csharp
ChatResponse response;
try
{
    response = await _client.GetResponseAsync([new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
}
catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
{
    // Not the SDK's exception as the inner one: its message may hold part of the key, and logs write inner exceptions.
    throw new InvalidOperationException(Explain(_provider, _model, _guard.LastStatus, ex, _key));
}
```

- `IsRequestFailure` = qualquer coisa exceto um cancelamento **pedido pelo chamador** e `OutOfMemoryException`.
  Assim, um timeout do `HttpClient` (que aparece como `TaskCanceledException` sem que o nosso token tenha sido
  cancelado) conta como falha de requisição.
- A nova exceção **não tem inner exception de propósito**: o comentário explica que a mensagem do SDK pode
  conter parte da chave e o log do Earshot escreve as inner exceptions. Só a explicação já limpa sobrevive.

```csharp
if (response.FinishReason == ChatFinishReason.ContentFilter)
    throw new InvalidDataException($"{_provider.Name} declined to answer about this meeting.");

if (response.FinishReason == ChatFinishReason.Length && !response.Text.Contains('}', StringComparison.Ordinal))
    throw new InvalidDataException($"{_model}'s answer was cut off.");

return response.Text;
```

- `ContentFilter` (o `stop_reason: "refusal"` da Anthropic, mapeado pelo adaptador) → "declined".
- `Length` (`max_tokens`) sem chave de fechamento → "cut off". Se houver um `}`, o JSON ainda pode estar
  completo (o modelo esgotou o limite depois dele), então o `Parse` tem uma chance.
- O teste `A_declined_or_cut_answer_gives_no_details` exercita os dois com uma resposta falsa da Anthropic.

### `TestAsync` — "esta chave está OK?"

```csharp
var provider = ApiCatalog.Find(providerId) ?? throw new ArgumentException(...);
var (http, guard) = CreateHttp(connection.TestServer);
using var _ = http;
using var client = CreateChatClient(provider, model, key, http);
try
{
    await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Reply with the word OK.")], new ChatOptions { ModelId = model, MaxOutputTokens = 1024 }, cancellationToken);
    return null;
}
catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
{
    return Explain(provider, model, guard.LastStatus, ex, key);
}
```

Uma requisição minúscula (**nenhuma reunião é enviada**) que confere a chave *e* o modelo juntos: um 401
significa a chave, um 404 significa o modelo. Chamado pelo app logo depois de salvar uma chave e por
`earshot details key --test`. Ele recebe a chave como parâmetro e **não a guarda**. O limite de saída de 1.024
tokens é muito mais do que "OK" precisa; presumivelmente deixa espaço para modelos que raciocinam um pouco antes
de responder.

### `ListModelsAsync` — "Carregar meus modelos"

Um método por provedor (commit `2bea984`):

| Provedor | Como | Filtro |
|---|---|---|
| Anthropic | `client.Models.List(...)`, depois `page.Next()` enquanto `HasNext()` | — |
| OpenAI | `OpenAIModelClient.GetModelsAsync()` (uma resposta) | — |
| Google | `client.Models.ListAsync(PageSize = 100)`, `await foreach` | `SupportedActions` contém `generateContent` (ou é desconhecido); remove `models/` |

Todos param depois de `MaxListedModels = 500` (uma página por vez, então podem vir um pouco mais). Depois,
`IsTextModel` mantém só os modelos de texto, pelo ID:

```csharp
internal static bool IsTextModel(string provider, string id) => ApiCatalog.IsModelId(id) && provider switch
{
    ApiCatalog.AnthropicId => id.StartsWith("claude-", StringComparison.OrdinalIgnoreCase),
    ApiCatalog.OpenAIId => id.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
    _ => id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
};
// NotText = "audio|realtime|image|tts|transcribe|search|embed|omni|live|video|robotics|computer"
```

Assim, `gpt-6-realtime`, `text-embedding-4`, `gemini-3.8-flash-image` e `dall-e-3` são descartados.

### Lista de hosts permitidos: `Hosts`, `CreateHttp`, `Guard`

```csharp
private const string AnthropicUrl = "https://api.anthropic.com";
private static readonly Uri OpenAIUrl = new("https://api.openai.com/v1");
private const string GoogleUrl = "https://generativelanguage.googleapis.com";

internal static readonly IReadOnlySet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "api.anthropic.com",
    "api.openai.com",
    "generativelanguage.googleapis.com",
};

private static (HttpClient Http, Guard Guard) CreateHttp(Uri? testServer)
{
    var guard = new Guard(testServer) { InnerHandler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) } };
    return (new HttpClient(guard) { Timeout = TimeSpan.FromMinutes(5) }, guard);
}
```

Todo SDK é criado **com o próprio `HttpClient` do Earshot** e uma **URL base explícita**:

```csharp
ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),   // Endpoint = OpenAIUrl, Transport = HttpClientPipelineTransport(http)
_ => CreateGoogle(key, http).AsIChatClient(model),   // BaseUrl = GoogleUrl, HttpClientFactory = () => http, vertexAI: false
```

Duas camadas de proteção:

1. **URLs base e chaves explícitas.** Os SDKs normalmente leem variáveis de ambiente como `ANTHROPIC_BASE_URL`,
   `OPENAI_BASE_URL` ou `GEMINI_API_KEY`. Uma variável maliciosa ou esquecida poderia, de outra forma, mandar a
   chave e a transcrição para outro servidor. Definir `BaseUrl`/`Endpoint` e `ApiKey` explicitamente as
   sobrepõe.
2. **O handler `Guard`**, um `DelegatingHandler` que vê **toda** requisição que o SDK faz, seja lá o que o SDK
   tenha decidido:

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

        if (testServer is not null)
        {
            request.RequestUri = new UriBuilder(uri) { Scheme = testServer.Scheme, Host = testServer.Host, Port = testServer.Port }.Uri;
        }

        var response = await base.SendAsync(request, cancellationToken);
        LastStatus = response.IsSuccessStatusCode ? null : response.StatusCode;
        return response;
    }
}
```

- Recusado: sem URI, não HTTPS, um host fora dos três, ou uma porta que não é a padrão
  (`https://api.openai.com:8443`). O erro cita só o esquema/host/porta (`GetLeftPart(UriPartial.Authority)`),
  nunca uma query string que poderia conter uma chave.
- Testes: a verificação roda **primeiro**, sobre a URL real do provedor; só então a requisição é redirecionada
  para o servidor falso local. Assim, um teste que chega ao servidor falso prova que a requisição foi endereçada
  a um host permitido (`Environment_variables_cannot_send_the_key_elsewhere` define todas essas variáveis como
  `https://elsewhere.example/v1` e confere que as requisições ainda chegam, com a chave do cofre e não a do
  ambiente).
- `LastStatus` lembra o status HTTP da última resposta com falha, porque as exceções dos SDKs diferem de
  provedor para provedor, mas o código de status é universal; `Explain` o usa.
- `GuardException` deriva de `HttpRequestException`, então é tratada como qualquer falha de rede.
- `PooledConnectionLifetime = 5 min` faz conexões de longa duração resolverem o DNS de novo de tempos em tempos;
  o `Timeout` de 5 minutos do cliente limita cada requisição.

### `Explain` — erros em palavras

```csharp
internal static string Explain(ApiProvider provider, string? model, HttpStatusCode? status, Exception ex, string key)
{
    var detail = Redact(ex.Message, key);
    detail = detail.Split('\n', 2)[0].Trim(); // the first line: some providers add JSON details below
    var badKey = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ||
                 (status == HttpStatusCode.BadRequest && ex.Message.Contains("API_KEY_INVALID", StringComparison.Ordinal)); // Google
    return status switch
    {
        { } code when badKey => $"{provider.Name} refused the API key ({(int)code}). Check it, or create a new one at {provider.KeysPage}.",
        HttpStatusCode.NotFound => $"{provider.Name} does not offer the model '{model}' to this key (404).",
        HttpStatusCode.TooManyRequests => $"{provider.Name} limited the requests or the account has no credit left (429). {detail}",
        HttpStatusCode.PaymentRequired => $"The {provider.Name} account has no credit left (402).",
        { } code when (int)code >= 500 => $"{provider.Name} is unavailable right now ({(int)code}); try again later.",
        { } code => $"{provider.Name} refused the request ({(int)code}): {detail}",
        null when ex is GuardException => detail,
        null => $"Could not reach {provider.Name}: {detail}",
    };
}
```

| Status | Mensagem | Observação |
|---|---|---|
| 401 / 403, ou o 400 do Google com `API_KEY_INVALID` | "refused the API key… create a new one at <keys page>" | O Google responde a uma chave ruim com 400, não 401. |
| 404 | "does not offer the model 'x' to this key" | Um erro de digitação em "Outro modelo", ou um modelo que a conta não pode usar. |
| 429 | "limited the requests or the account has no credit left" + detalhe | Alguns provedores usam 429 para os dois casos. |
| 402 | "no credit left" | |
| 5xx | "unavailable right now; try again later" | |
| outro | "refused the request (400): <first line>" | |
| sem status, `GuardException` | a própria mensagem do guard | |
| sem status | "Could not reach X: …" | DNS, offline, TLS, timeout. |

### `Redact` — nenhuma chave em nenhuma mensagem

```csharp
internal static string Redact(string message, string key)
{
    if (key.Length > 0) message = message.Replace(key, "[key]", StringComparison.Ordinal);
    message = KeyLike().Replace(message, "[key]");
    return message.Length > 400 ? message[..400] + "…" : message;
}

[GeneratedRegex(@"(sk-[A-Za-z0-9_\-\*]{6,}|AIza[0-9A-Za-z_\-]{10,}|x-api-key[^,;\n]*)")]
private static partial Regex KeyLike();
```

1. Troca a chave exata.
2. Troca qualquer coisa **com cara** de chave, porque os provedores devolvem um fragmento *mascarado*
   (`Incorrect API key provided: sk-proj-****abcd`), que não é a chave exata mas ainda revela o final dela — o
   mesmo final que o Earshot mostra como dica. `sk-…` (estilo OpenAI e Anthropic, `*` incluído por causa das
   máscaras), `AIza…` (Google), e qualquer coisa depois de `x-api-key`.
3. Limita a 400 caracteres.

O teste `Explains_a_refused_request_without_the_key` faz o servidor falso devolver
`Incorrect API key provided: sk-test-****XYZ9` para cada provedor e status, e garante que nem os 8 primeiros nem
os 4 últimos caracteres da chave aparecem na mensagem. `The_key_is_never_logged_or_saved_with_the_details`
captura todas as linhas de log e lê todos os arquivos da pasta temporária para conferir que o final da chave não
aparece em lugar nenhum.

---

## MeetingDetails e MeetingDetailsFile (o lado da geração)

Definidos em [`Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs); documentados por
completo em [Output](core-output.md). O que importa para a geração:

**`DetailsSource`** — quem escreveu os detalhes: `"agent"`, `"local"` ou o ID de um provedor. `IsApi(source)` é
verdadeiro para tudo o que não é nem agente nem local.

**`MeetingDetails.Clean`** — todo caminho (local, API, front matter do agente, leitura do JSON de volta) monta
os detalhes por meio dele:

```csharp
public static MeetingDetails Clean(string? subject, IEnumerable<string?>? tags, IEnumerable<string?>? people, string? summary, string source, string? model = null, DateTimeOffset? createdAt = null) =>
    new(Trim(subject, MaxSubject), List(tags, MaxTags, MaxTag), List(people, MaxPeople, MaxTag), Trim(summary, MaxSummary), source, model, createdAt);
```

- `Trim` reduz todo espaço em branco a espaços simples; vazio → `null`; longo demais → cortado no último espaço
  antes do limite, com `, ;` finais removidos e `…` acrescentado.
- `List` tira os espaços de cada item, remove `#`, aspas e apóstrofos das pontas (os modelos escrevem `#NFS-e`),
  descarta os vazios, remove repetições **ignorando maiúsculas/minúsculas e acentos**
  (`DistinctBy(TranscriptLibrary.Normalize)`: `Ana` e `ána` são um só) e então mantém os primeiros `count`.

**`MeetingDetailsFile.Write`** — escreve `<name>.details.json` de forma atômica, em snake_case, indentado, com
`UnsafeRelaxedJsonEscaping` para que `Túlio` continue legível em vez de `\u00FA`. O campo `source` é **omitido
para detalhes locais** (arquivos mais antigos não o tinham) e escrito para os provedores. Exemplo (valores
*ilustrativos*):

```json
{
  "subject": "Progress Tracker offline",
  "tags": [
    "Progress Tracker",
    "IndexedDB"
  ],
  "people": [
    "Eduardo"
  ],
  "summary": "Decidiram guardar os dados no navegador.",
  "model": "gpt-6.2-astra",
  "created_at": "2026-12-05T10:15:00-03:00",
  "source": "openai"
}
```

**Lendo a fonte de volta** — `Source(stored)` só aceita de 1 a 40 letras/dígitos ASCII que não sejam
`"agent"`; qualquer outra coisa é tratada como local. Um arquivo editado à mão não consegue se passar pelo do
agente (o que o faria vencer o resumo real do agente), nem injetar `../../x` (testado por
`Details_remember_which_provider_wrote_them`).

**Precedência: `Load(transcriptPath, summaryPath, fromSummary, local)`**

```csharp
var agent = fromSummary && summaryPath is not null ? FromSummary(summaryPath) : null;
var own = local ? Read(transcriptPath) : null;
var details = agent?.Fill(own) ?? own;
return details is { IsEmpty: false } ? details : null;
```

Os detalhes **do agente** vencem campo a campo; os gerados só **preenchem as lacunas** (`Fill`: cada campo nulo
ou vazio do agente recebe o valor local). O resultado mantém `Source = "agent"`. `fromSummary` vem de
`Details.FromSummary`, `local` de `Details.ShowInList`. O teste
`The_agents_details_win_and_the_local_ones_fill_the_gaps` monta os dois arquivos e confere cada combinação.

Essa precedência também decide **quais reuniões precisam de detalhes**: `TranscriptLibrary.WithoutDetails(dir,
agentDetails, since, again)`. O "descrever todas" do app passa `agentDetails: Details.FromSummary` (uma reunião
que um agente já resumiu conta como tendo detalhes), enquanto `earshot details run` passa
`agentDetails: false`, então seleciona toda reunião sem um `.details.json` **local**, incluindo as que um agente
descreveu. O código não diz por que eles diferem; o efeito é que a CLI também preenche as lacunas dos resumos
dos agentes.

---

## ApiKeyVault como usado pelo Details

[`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) é documentado em [Platform](core-platform.md)
e explicado do zero em [Gerenciador de Credenciais](../08-concepts/credential-manager.md). Como este módulo o usa:

| Quem | Chamada | Quando |
|---|---|---|
| `ApiDetails.Create` | `Read(provider.Id)` | Início de um lote, ou modelo da detecção de tarefas criado para uma reunião; `null` → "There is no … API key". |
| `ApiDetails.Problem` | `Has(provider.Id)` | Verificações de prontidão (gravador, app, CLI, detecção de tarefas). `Win32Exception` → a mensagem dela. |
| App `ApiKeySection.SaveKeyAsync` | `Problem(key)`, depois `Save(provider, key)`, depois `TryHint` | O usuário colou uma chave na caixa de senha. |
| App `CheckKey`, `RefreshModels` | `Read` | Testar a chave / listar os modelos. |
| App `RemoveKey` | `Remove` | Depois de uma caixa de diálogo de confirmação. |
| CLI `details key` | `Hint`, `Remove`, `Read` (para `--test`) | Nunca `Save`: as chaves **nunca são digitadas na linha de comando**, para ficarem fora do histórico do shell. |
| CLI `details models` | `TryHint` | Mostra `key …x9F2` ou `no key`. |

Cada provedor tem uma **credencial genérica** chamada `Earshot/<provider>` — ou `Earshot.<16 hex>/<provider>`
para uma cópia com o seu próprio `EARSHOT_HOME` (`EarshotPaths.InstanceName`), para que uma cópia de teste nunca
veja nem sobrescreva as chaves reais. Salva com `CRED_PERSIST_LOCAL_MACHINE` ("só este computador: nunca é
levada para outros"). `Hint` devolve `…` mais os 4 últimos caracteres (o commit `c110417` fez a CLI e o app
compartilharem isso). `Problem(key)` recusa chave vazia, com mais de 512 caracteres, com espaços/caracteres de
controle/caracteres não ASCII, e com menos de 16 caracteres.

```mermaid
sequenceDiagram
    participant U as Usuário (app)
    participant V as ApiKeyVault
    participant W as Gerenciador de Credenciais do Windows
    participant A as ApiDetails
    participant G as Guard
    participant P as api.openai.com
    U->>V: Save("openai", key)
    V->>W: CredWriteW("Earshot/openai", LOCAL_MACHINE)
    Note over W: criptografada com DPAPI
    A->>V: Read("openai")
    V->>W: CredReadW
    W-->>V: blob → string (buffer zerado)
    A->>G: requisição do SDK (chave Bearer)
    G->>G: https? host na lista de permitidos? porta 443?
    G->>P: encaminha
    P-->>G: 401 "Incorrect API key provided: sk-...****abcd"
    G-->>A: LastStatus = 401
    A->>A: Explain + Redact → "OpenAI (GPT) refused the API key (401)…"
```

---

## Quem chama este módulo

| Chamador | Chamada | Observações |
|---|---|---|
| Gravador ([`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs)) | `WorkerLoopAsync` → `WriteDetailsAsync` → `DescribeAsync` → `Problem`, depois `DescribeAllAsync(options, [path], null, token)` | Só quando uma transcrição foi escrita e `Details.Generate` está ligado, na mesma fila da transcrição, então as reuniões são tratadas uma por vez. Uma falha vai para o log e a fila continua. |
| `earshot details run` | `ApplyOverrides` (`--provider`, `--model`, `--cpu`, só nesta execução), verificações, `SelectTranscripts`, `DescribeAllAsync` com um callback que imprime | Código de saída 1 se alguma reunião falhar. |
| `earshot details download [model]` | `DetailsCatalog.Missing`, `DetailsSetup.DownloadMissingAsync` com uma barra de progresso do Spectre por arquivo | Um nome de modelo também vira `Details.Model`. |
| `earshot details models` | Catálogos, `TryHint`, `HourCostText(InvariantCulture)` | Tabelas dos modelos locais e dos modelos dos provedores. |
| `earshot details key [provider] [--test|--remove]` | `Hint`, `Remove`, `ApiDetails.TestAsync` | `--test` e `--remove` juntos é um erro de validação. |
| App `DetailsService.RunAsync` | `DescribeAllAsync` com um callback que conta e dispara `Described` | Um lote por vez (`IsRunning`), cancelável. Usado pela página Reuniões (uma reunião) e pela página Resumos com IA ("descrever todas"). |
| App `AiViewModel` / `AiSections` | `DetailsService.Ready`, `ApiDetails.TestAsync`, `ListModelsAsync`, `DetailsSetup`, `ApiKeyVault` | `TestKey` e `ListModels` são delegates substituíveis, para que os testes do app não enviem nada. |

---

## E se...?

| Situação | O que acontece |
|---|---|
| `Details.Generate` está ligado mas nada foi baixado | O gravador registra no log "Meeting details are on, but llama.cpp b13004 and qwen3.5-4b is not downloaded (…)" e pula. O app mostra um aviso oferecendo o download (`ModelRequirements`). |
| Um provedor foi escolhido mas não há chave | `Problem` diz isso; o gravador registra no log e pula; `details run` sai com 1 antes de enviar qualquer coisa. **Nenhum fallback para o modelo local.** |
| O provedor recusa a chave / não tem crédito / está fora do ar | `Explain` transforma o status numa frase; aquela reunião fica sem detalhes, o lote continua; a mensagem nunca contém a chave. |
| Uma variável de ambiente aponta um SDK para outro lugar | As URLs base explícitas vencem; e o `Guard` recusa qualquer requisição que não seja para os três hosts via HTTPS:443. |
| Um filtro de segurança recusa uma reunião | Opus/Sonnet 5.5 (e `claude-fable-5*`): outro modelo responde via fallback no servidor. Caso contrário, `ContentFilter` → "declined to answer about this meeting". |
| A resposta é cortada no limite de saída | Sem `}`: "answer was cut off". Com um `}`: interpretada normalmente se o JSON estiver completo. |
| O modelo embrulha o JSON em texto | `Parse` pega o texto entre o primeiro `{` e o último `}`. |
| O modelo lista o vocabulário inteiro como pessoas | Só os nomes ditos na transcrição sobrevivem. |
| A reunião é muito longa (local) | Lida em partes (map-reduce), até cerca de 40 partes. Com um provedor, enviada inteira. |
| A transcrição está vazia | O modelo recebe `(no speech was detected)` e é instruído a dizer isso. |
| O arquivo não é uma transcrição do Earshot | `InvalidDataException` → erro para aquela reunião. |
| O gravador e o app querem o modelo local ao mesmo tempo | O segundo espera no `details.lock` (consultando a cada 2 s). |
| Os detalhes de uma reunião e a leitura final da detecção de tarefas dela, ambos locais, ao mesmo tempo | Um espera o outro no `details.lock`; a leitura final só devolve a vez depois que o seu servidor parou. |
| O Earshot cai enquanto o llama-server roda | O job object encerra o llama-server; o Windows fecha o handle do arquivo de lock (e o apaga). |
| O llama-server não consegue iniciar ou morre durante o carregamento | `Win32Exception` (não consegue iniciar) ou "stopped while loading (exit code N)" com as últimas 12 linhas do log; "did not load within 3 minutes" depois de 3 minutos. |
| O download está corrompido ou foi adulterado | SHA-256 não bate → exceção; o `.partial` é esvaziado (o do llama.cpp é apagado); nada é instalado. |
| Uma nova versão do llama.cpp é distribuída | Uma nova pasta `llama.cpp-bNNNNN`; as antigas são apagadas depois de uma instalação bem-sucedida. |
| O Gerenciador de Credenciais está indisponível | `Win32Exception` → `Problem` devolve a mensagem dela; o app mostra um aviso de erro. |
| O usuário cancela (`Ctrl+C`, Cancelar do app) | `OperationCanceledException` encerra o lote; o servidor é encerrado e o lock é liberado pelo `await using`. |

---

## Configurações que afetam este módulo

Todas ficam em `Details` na configuração ([`DetailsOptions`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)).
`LiveConfig` aplica a seção `Details` inteira **ao vivo** (`current.Details = fresh.Details`), então o gravador
pega as mudanças sem reiniciar (garantido por `Rejects_an_unknown_model_and_applies_changes_live`).

| Chave | Padrão | Efeito | Validação |
|---|---|---|---|
| `Details.Generate` | `false` | Escrever detalhes depois de cada nova transcrição (o gravador). | — |
| `Details.Provider` | `"local"` | `local`, `anthropic`, `openai` ou `google`. `UsesApi` (não serializado) = não é `local`. | Precisa ser `local` ou um provedor conhecido (sem diferenciar maiúsculas/minúsculas). |
| `Details.Model` | `"qwen3.5-4b"` | Modelo local (nome no catálogo). | Precisa estar no `DetailsCatalog`. |
| `Details.UseGpu` | `true` | `--n-gpu-layers all` vs. `--device none --n-gpu-layers 0`. | — |
| `Details.AnthropicModel` | `"claude-opus-5-5"` | Modelo quando o provedor é a Anthropic. | `ApiCatalog.IsModelId`. |
| `Details.OpenAIModel` | `"gpt-6.2-astra"` | … OpenAI. | idem |
| `Details.GoogleModel` | `"gemini-3.8-flash"` | … Google. | idem |
| `Details.FromSummary` | `true` | Ler o front matter de um agente; ele vence os detalhes gerados. | — |
| `Details.ShowInList` | `true` | Mostrar os detalhes na lista do app (também controla a leitura do arquivo local). | — |
| `Model.Directory` | pasta dos modelos | Onde ficam o llama.cpp e os arquivos GGUF. | (Módulo de configuração) |
| `Transcription.Vocabulary` | `[]` | Enviado no prompt "só para a grafia". | (Módulo de configuração) |
| `Transcription.Language` | | Idioma alternativo das instruções quando a transcrição não tem um. | |
| `Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate` | | Citados no prompt; filtrados de `people`. | |

**A chave de API não é uma configuração**: ela nunca aparece no `config.json` (`The_config_file_has_the_provider_and_models_but_never_a_key`).

---

## Testes

| Teste (classe › método) | O que ele prova |
|---|---|
| `MeetingDetailsTests › Reads_the_details_an_agent_wrote_at_the_top_of_a_summary` | Interpretação do front matter: aspas, escapes, listas flow e em bloco, comentários. |
| `MeetingDetailsTests › Cleans_values_drops_repeats_and_caps_lengths` | `Clean`: espaços em branco, `#`, repetições ignorando acentos, limite com `…`. |
| `MeetingDetailsTests › The_agents_details_win_and_the_local_ones_fill_the_gaps` | Precedência de `Load` em todas as combinações; JSON quebrado é lido como null. |
| `MeetingDetailsTests › The_library_lists_and_searches_meetings_by_their_details` | A pesquisa encontra uma reunião por uma tag que a transcrição nunca diz. |
| `MeetingDetailsTests › Retention_deletes_the_details_with_their_transcript` | A retenção remove o `.details.json` junto com a sua transcrição. |
| `DetailsPromptTests › Compacts_the_transcript_joining_a_speakers_lines` | `Compact` em transcrições Markdown e de texto. |
| `DetailsPromptTests › Splits_long_transcripts_at_line_breaks` | `Split`: 3 partes, nenhum texto perdido, tamanhos entre ¼ e ½. |
| `DetailsPromptTests › Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags` | Filtros do `Parse` (tabela acima) e erros de JSON inválido. |
| `DetailsPromptTests › Prompts_name_the_language_vocabulary_and_part` | Nome do idioma, vocabulário, título, duração, "part 2 of 3". |
| `DetailsPromptTests › A_local_model_not_downloaded_points_to_the_ai_summaries_page` | A redação de `Problem`. |
| `DetailsPromptTests › Combining_the_parts_keeps_a_title_or_summary_that_says_transcript` | Regressão do commit `23efe30`. |
| `DetailsPromptTests › A_transcript_is_prepared_once_for_the_local_model_and_the_providers` | O idioma da reunião vence; vazia → `(no speech was detected)`; não é transcrição → erro. |
| `DetailsSettingsTests › Defaults_…`, `Rejects_an_unknown_model_and_applies_changes_live` | Padrões, validação, aplicação ao vivo. |
| `DetailsSettingsTests › Every_download_is_pinned_and_llama_cpp_keeps_only_the_server` | Todo arquivo tem URL HTTPS, tamanho e SHA-256 de 64 hex; `Needed` mantém as entradas certas do ZIP. |
| `LlamaServerTests › A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error` | Um `llama-server.exe` não executável → `Win32Exception`, não um erro da limpeza. |
| `LocalModelTests › Describes_a_meeting_with_the_real_model`, `Reads_a_meeting_too_long_for_the_context_in_parts` | llama.cpp + modelo **reais**, só quando `EARSHOT_TEST_LLM_DIR` aponta para uma pasta de modelos (`[LocalModelFact]` pula caso contrário). Confere que nomes que só estão no vocabulário não viram pessoas, e o caminho das partes com um contexto de 4.096. |
| `ApiDetailsTests › Writes_the_details_through_each_provider` (4 casos) | SDKs reais contra um servidor falso local: caminho do endpoint, cabeçalho de autenticação, schema, beta de fallback só para o Opus, nenhuma chave/caminho/temperatura no corpo. |
| `ApiDetailsTests › Explains_a_refused_request_without_the_key` (401/404/429/503 × 3 provedores) | `Explain` + `Redact`. |
| `ApiDetailsTests › A_declined_or_cut_answer_gives_no_details` | Os motivos de parada `refusal` e `max_tokens`. |
| `ApiDetailsTests › Without_a_key_nothing_is_sent_and_the_meeting_is_not_described_by_the_local_model` | Sem chave → `Problem` e `Create` apontam para a página Resumos com IA. |
| `ApiDetailsTests › Tests_a_key_and_lists_the_text_models` | `TestAsync`, `ListModelsAsync` com o filtro `IsTextModel`. |
| `ApiDetailsTests › Listings_follow_the_pages_and_stop_past_500_models` | Paginação e o limite de 500. |
| `ApiDetailsTests › Environment_variables_cannot_send_the_key_elsewhere` | As variáveis de URL base e de chave são ignoradas. |
| `ApiDetailsTests › The_key_is_never_logged_or_saved_with_the_details` | Logs e arquivos nunca contêm a chave; API com falha → sem detalhes, sem fallback; sucesso guarda `source: openai`. |
| `ApiDetailsTests › Explains_googles_invalid_key_answer_in_one_line`, `Redacts_keys_from_messages`, `Only_the_providers_hosts_are_allowed`, `Recognizes_text_models_by_id` | Verificações unitárias dos auxiliares. |
| `ApiSettingsTests › The_vault_keeps_keys_…`, `The_vault_refuses_what_is_not_a_key`, `A_copy_with_its_own_home_has_its_own_vault`, `Removing_a_missing_key_…` | `ApiKeyVault` contra o Gerenciador de Credenciais **real** com um prefixo de teste único (`TestVault` remove as entradas no `Dispose`). |
| `ApiSettingsTests › Every_provider_has_a_default_model_…`, `The_options_keep_a_model_per_provider_…`, `The_config_file_has_the_provider_and_models_but_never_a_key`, `Details_remember_which_provider_wrote_them` | Sanidade do catálogo (custo por hora entre US$ 0,001 e 1), opções, nenhuma chave na configuração, ida e volta do `source` e tentativa de falsificação. |
| App `DetailsTests › AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly` | O fluxo inteiro da página Resumos com IA: provedor, validação da chave, salvar + teste automático, dica `…Q7rT`, lista de modelos, "Outro modelo", "Carregar meus modelos", remover; a chave nunca chega ao `config.json`. |
| App `DetailsTests › TheDetailsSwitchesAreSaved…`, `AMeetingSaysWhichProviderWroteItsDetails` e os testes da lista | Configurações salvas, prontidão, "Detalhes escritos pela OpenAI (GPT) (gpt-6.2-astra)". |

O provedor falso é o [`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs), um
`HttpListener` em `http://localhost:<free port>/` que registra o caminho, os cabeçalhos e o corpo JSON de cada
requisição e responde no formato de cada provedor. Veja [Testes](../04-tests/01-tests.md) e
[Testes automatizados](../08-concepts/automated-tests.md).

---

## Autoavaliação

1. Por que o caminho local conta os tokens com o `/tokenize` do llama-server em vez de estimar "4 caracteres
   por token"?
   <details><summary>Resposta</summary>A contagem de tokens depende do tokenizador do modelo (Qwen e Gemma
   diferem), e a janela de contexto é um limite rígido: estourá-la faz a requisição falhar. Contar com o próprio
   tokenizador do modelo dá o número exato para o texto; só os tokens extras do chat template continuam
   desconhecidos, e é isso que a folga de 256 tokens cobre.</details>

2. Um modelo local responde `"people": ["Bruna", "Eu", "Speaker 2", "Carlos Rebolledo"]` para uma reunião em que
   só "Carlos" é dito e o vocabulário contém "Bruna". O que é mantido, e por qual código?
   <details><summary>Resposta</summary>Só "Carlos Rebolledo". `GenericLabels` descarta "Eu" (rótulo Me) e
   "Speaker 2" (palavra de falante + número); `Said` descarta "Bruna" (nunca dita) e mantém "Carlos Rebolledo"
   porque uma das suas palavras com 3+ letras, "carlos", aparece como palavra inteira na transcrição
   normalizada.</details>

3. Liste quatro coisas que o `LlamaServer` faz para que o servidor HTTP local não possa ser usado por mais
   ninguém.
   <details><summary>Resposta</summary>Ele se liga só a `127.0.0.1` (nenhum outro computador consegue se
   conectar); exige uma chave aleatória de 24 bytes feita para esta execução (`LLAMA_API_KEY`, passada no
   ambiente, não na linha de comando); roda com `--offline`, `--no-webui` e `--no-slots`; e só vive durante o
   lote, ligado ao Earshot por um job object, de modo que morre junto com ele.</details>

4. Por que `ApiDetails.AskAsync` lança uma nova `InvalidOperationException` sem a exceção do SDK como
   `InnerException`?
   <details><summary>Resposta</summary>A mensagem do SDK pode conter parte da chave (os provedores devolvem chaves
   mascaradas), e o log do Earshot escreve as inner exceptions. Só a explicação de uma linha, já limpa, vinda de
   `Explain` é mantida.</details>

5. Alguém define `OPENAI_BASE_URL=https://evil.example/v1` no ambiente do usuário. Acompanhe o que acontece
   quando o Earshot envia uma reunião para a OpenAI.
   <details><summary>Resposta</summary>O Earshot cria o cliente da OpenAI com um `Endpoint = https://api.openai.com/v1`
   explícito e a sua própria chave, então a variável não é usada. Mesmo que um SDK ainda montasse outra URL, o
   handler `Guard` vê toda requisição e lança `GuardException` para qualquer host fora dos três permitidos,
   qualquer esquema que não seja HTTPS ou qualquer porta que não seja a padrão. O teste
   `Environment_variables_cannot_send_the_key_elsewhere` cobre isso.</details>

6. Um agente escreveu `subject` e `tags` no front matter do resumo; o modelo local escreveu os quatro campos.
   O que o app mostra, e qual é o `Source`?
   <details><summary>Resposta</summary>O assunto e as tags do agente, e as pessoas e o resumo locais (`Fill` só
   pega valores locais para os campos vazios do agente). `Source` continua `"agent"`. Se `Details.FromSummary`
   estiver desligado, só os detalhes locais são mostrados.</details>

7. O que o "US$ 0,10 por hora" do Claude Opus 5.5 supõe?
   <details><summary>Resposta</summary>15.000 tokens de entrada (transcrição e instruções de uma reunião de uma
   hora) a US$ 4 por milhão e 2.000 tokens de saída (resposta e raciocínio) a US$ 20 por milhão:
   (60.000 + 40.000) / 1.000.000 = 0,10.</details>

8. Por que o `details.lock` é um arquivo aberto com `FileShare.None` e `DeleteOnClose`, e não um mutex?
   <details><summary>Resposta</summary>O lock precisa ser mantido através de `await`s, que podem continuar em
   outras threads, enquanto um mutex pertence à thread que o pegou. Um handle de arquivo pertence ao processo, e
   o Windows o fecha se o processo morrer, então uma queda nunca deixa o lock preso; `DeleteOnClose` remove o
   arquivo quando ele é liberado.</details>

9. A detecção de tarefas com o modelo local pega o `details.lock` para a leitura final. Por que não para as
   verificações ao vivo também?
   <details><summary>Resposta</summary>A leitura final acontece justamente quando os detalhes da reunião são
   escritos, então os dois modelos dividiriam a placa de vídeo; ela segura a vez só até o seu servidor parar. As
   verificações ao vivo rodam durante a reunião inteira: segurar a vez por tanto tempo faria os detalhes da reunião
   anterior esperarem, e a fila de transcrição (que os aguarda) atrás deles.</details>
