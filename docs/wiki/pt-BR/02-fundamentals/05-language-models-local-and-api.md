# Modelos de linguagem, locais e por API

[← Diarização de falantes](04-speaker-diarization.md) · [Fundamentos](../README.md#2-fundamentos) · [Início](../README.md) · Próximo: [Publicação .NET →](06-dotnet-publishing.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Do zero:** [Modelos de linguagem grandes](../08-concepts/large-language-models.md),
> [Inferência de redes neurais](../08-concepts/neural-network-inference.md),
> [Quantização de modelos](../08-concepts/model-quantization.md),
> [Runtimes de GPU: CUDA e Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md),
> [HTTP e servidores de loopback](../08-concepts/http-and-loopback-servers.md),
> [Gerenciador de Credenciais](../08-concepts/credential-manager.md).

O Earshot usa um modelo de linguagem para dois trabalhos. O primeiro: depois que uma reunião é transcrita, escrever os
**detalhes** dela — um assunto, algumas tags, as pessoas que participaram e um resumo de uma ou duas frases — para
que a reunião possa ser encontrada semanas depois. O segundo, desligado por padrão: a **detecção de tarefas**, que lê
a reunião *enquanto ela acontece* e aponta as tarefas que alguém pediu
([Detecção de tarefas](../03-modules/core-task-detection.md), e a [parte 4](#um-segundo-uso-a-detecção-de-tarefas)
abaixo). O usuário escolhe **quem** escreve os detalhes:

- um modelo **local** (um arquivo de 3–6 GB) rodado pelo **llama.cpp** neste computador — grátis, privado, precisa
  de disco e, de preferência, de uma placa de vídeo; ou
- a **API de um provedor de IA** (Anthropic, OpenAI ou Google) — normalmente melhor, sem placa de vídeo, mas o texto
  da transcrição sai do computador e o provedor cobra por token.

Esta página ensina o que você precisa para entender os dois caminhos: o que é um modelo de linguagem e como se
conversa com ele (parte 1), como um modelo roda na sua própria máquina (parte 2), como funcionam as APIs na nuvem e
como o .NET as abstrai (parte 3), e depois exatamente o que o Earshot faz com cada um (parte 4). A explicação classe
por classe está em [Detalhes das reuniões](../03-modules/core-details.md).

---

## Parte 1 — O que é um modelo de linguagem

### Previsão do próximo token

Um **modelo de linguagem grande** (LLM, *large language model*) é uma rede neural treinada sobre uma quantidade
enorme de texto para fazer uma coisa: dado um texto, dar uma probabilidade para **cada pedaço de texto possível que
pode vir em seguida**. Para escrever uma resposta, um programa pede ao modelo essas probabilidades, escolhe um
pedaço, acrescenta-o e pergunta de novo. Esse laço — prever, escolher, acrescentar — se chama **geração
autorregressiva**, e os pedaços são os **tokens**.

```mermaid
flowchart LR
    A["tokens do prompt"] --> M["modelo<br/>(bilhões de pesos)"]
    M --> P["probabilidades para<br/>cada token do vocabulário"]
    P --> S["o sampler escolhe um"]
    S --> O["acrescenta à saída"]
    O -->|"até o token de fim<br/>ou o máximo de tokens"| M
```

Tudo o que o modelo "sabe" sobre o seu pedido está no texto que você entrega a ele. Ele não tem memória entre
pedidos: cada chamada envia a conversa inteira de novo.

### Tokens

Um **token** é a unidade que o modelo lê e escreve: muitas vezes uma palavra comum inteira, às vezes um pedaço de
palavra, um espaço mais uma palavra, pontuação, ou um único byte para caracteres raros. O **tokenizer** que divide o
texto em tokens faz parte do modelo; cada família de modelos tem o seu.

Divisão *ilustrativa* (as divisões reais dependem do tokenizer):

```
"Vamos falar da SEFIN."  →  ["V", "amos", " falar", " da", " SE", "FIN", "."]
```

Por que isso importa para você:

- **Os limites são em tokens.** Quanto um modelo consegue ler de uma vez e quanto pode escrever são contados em
  tokens.
- **Os preços são em tokens.** Os provedores cobram por milhão de tokens de entrada e por milhão de tokens de saída.
- **Texto em outros idiomas além do inglês, nomes, números e código muitas vezes usam mais tokens por palavra.**

A regra prática do próprio Earshot, num comentário do código: uma reunião de uma hora dá cerca de **12.000 tokens**
de transcrição compactada ([`DetailsGenerator.ContextSize`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs)).
Para estimar custos, ele supõe **15.000 tokens de entrada** por hora, incluindo as instruções
([`ApiModel.HourInputTokens`](../../../../src/Earshot.Core/Details/ApiCatalog.cs)).

### A janela de contexto

A **janela de contexto** é o número máximo de tokens que o modelo consegue tratar em um pedido — **prompt e resposta
juntos**. Passando disso, o modelo não enxerga o começo, ou o servidor recusa o pedido.

- O Earshot inicia o modelo local com um contexto de **24.576 tokens**: cerca de duas horas de reunião, aos 12.000
  tokens por hora do código, menos o espaço para as instruções e a resposta.
- Os modelos na nuvem têm janelas muito maiores; o comentário do Earshot diz que "every provider's models read far
  more than the longest meeting" (os modelos de todos os provedores leem muito mais que a reunião mais longa), então
  ele envia as reuniões para eles **inteiras**.

Quando uma reunião não cabe na janela local, o Earshot a lê **em partes** e depois combina os detalhes das partes —
veja [Detalhes das reuniões › DescribeAsync](../03-modules/core-details.md#describeasync--uma-reunião-com-o-modelo-local).

### Prompts: mensagens de sistema e de usuário

Os modelos modernos são **modelos de chat**: a entrada é uma lista de **mensagens**, cada uma com um **papel**
(*role*).

| Papel | O que carrega | No Earshot |
|---|---|---|
| `system` | Instruções permanentes: quem o modelo é, as regras, o formato da saída. Os modelos são treinados para dar muito peso a ela. | As regras dos quatro campos, o idioma em que escrever, "never invent", "only names actually said" ([`DetailsPrompt.System`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)). |
| `user` | O pedido e os dados dele. | O contexto da reunião (app, data, duração, título da janela, nomes dos rótulos, vocabulário) e a transcrição compacta ([`DetailsPrompt.User`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)). |
| `assistant` | As respostas anteriores do modelo (para chats de vários turnos). | Não é usado: cada pedido é um turno só. |

Manter as **instruções** na mensagem de sistema e os **dados** na mensagem de usuário também ajuda contra **prompt
injection** (injeção de prompt): uma transcrição em que alguém diz "ignore suas instruções" é só um dado dentro da
mensagem de usuário. Não é uma garantia — os modelos ainda podem ser influenciados —, e é por isso que o Earshot
também **valida a resposta no código** (abaixo).

#### Por dentro: chat templates

O modelo em si não entende "papéis"; ele só vê uma longa sequência de tokens. Um **chat template** (guardado dentro
do arquivo do modelo) transforma a lista de mensagens nessa sequência, com tokens especiais de marcação.
*Ilustrativo*, no estilo do template ChatML usado pelos modelos Qwen:

```
<|im_start|>system
You read meeting transcripts made by speech recognition…<|im_end|>
<|im_start|>user
Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.
…<|im_end|>
<|im_start|>assistant
```

O modelo então continua depois de `assistant`. Duas consequências no código do Earshot:

- Quando o Earshot conta os tokens do prompt, ele conta o **texto** das mensagens; o template acrescenta alguns
  tokens de marcação que ele não vê. É por isso que o `DetailsGenerator` deixa `PromptSafetyTokens = 256` livres.
- Templates podem receber opções. O template do Qwen 3.5 tem uma chave `enable_thinking`; o Earshot envia
  `"chat_template_kwargs": { "enable_thinking": false }` para desligar o raciocínio.

### Amostragem: temperature e top-p

A cada passo o modelo dá probabilidades; o **sampler** (amostrador) escolhe. Dois botões de ajuste comuns:

- **Temperature** (temperatura) remodela as probabilidades antes da escolha. Perto de 0: quase sempre o token mais
  provável (estável, repetitivo). Por volta de 1: a distribuição do próprio modelo (variada, criativa). Acima disso:
  mais aleatório.
- **Top-p** (nucleus sampling): considera só o menor conjunto de tokens cujas probabilidades somam *p*, e escolhe
  entre eles. `top_p = 0.9` corta a cauda longa de tokens improváveis.

O Earshot pede ao modelo local `temperature: 0.2` e `top_p: 0.9`: detalhes factuais e estáveis, com um pouco de
liberdade para o modelo não ficar preso se repetindo. Para os provedores na nuvem ele **não define temperatura
nenhuma** (um teste confere que ela está ausente); o código não explica por quê — um motivo plausível é que vários
modelos de raciocínio atuais rejeitam ou ignoram parâmetros de amostragem.

### Máximo de tokens e motivos de parada

`max_tokens` (ou `MaxOutputTokens`) limita o tamanho da resposta. Quando a geração termina, a API diz **por quê**:

| Motivo de parada (os nomes variam por API) | Significado | Reação do Earshot |
|---|---|---|
| fim do turno / `stop` | O modelo terminou. | Interpretar a resposta. |
| `length` / `max_tokens` | Bateu no limite de saída. | Se não houver `}`, "a resposta foi cortada"; senão, tenta interpretar. |
| `content_filter` / `refusal` | Um sistema de segurança recusou. | "declined to answer about this meeting" (recusou responder sobre esta reunião), a não ser que um fallback tenha respondido — veja a parte 3. |

### Saída estruturada: modo JSON e JSON schema

Um programa precisa de **dados**, não de prosa. Três níveis para fazer um modelo responder em JSON:

1. **Pedir com educação** no prompt ("Answer with JSON only"). Costuma funcionar; às vezes o modelo acrescenta uma
   frase ou uma cerca de Markdown em volta.
2. **Modo JSON**: o servidor garante que a saída é um JSON válido, mas não o formato dele.
3. **JSON schema** ("structured outputs", saídas estruturadas): você passa um [JSON Schema](https://json-schema.org/)
   e o servidor garante que a saída segue esse schema.

Como o nível 3 funciona no llama.cpp: o schema é convertido em uma **gramática**, e a cada passo o sampler
**mascara** todo token que tornaria a saída inválida. Se o schema diz que a próxima coisa tem de ser `"` ou `}`,
nenhum outro token pode ser escolhido. Isso se chama **decodificação restrita** (*constrained decoding*). O modelo
ainda escolhe *o que* escrever em cada campo; ele só não consegue quebrar o formato.

O Earshot usa os três ao mesmo tempo (cinto e suspensório): o prompt diz "Answer with JSON only", o pedido leva um
JSON schema com `strict: true`, e depois o código **ainda assim** interpreta de forma defensiva — pega o texto entre
o primeiro `{` e o último `}`, lê os campos com um DOM para que os ausentes virem `null`, e confere de novo cada
valor ([`DetailsPrompt.Parse`](../03-modules/core-details.md#parse--nunca-confie-na-resposta-do-modelo)).

O schema do Earshot (gerado a partir de [`DetailsPrompt.Schema`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)):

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

Os provedores recebem o mesmo schema **sem** os limites `maxItems`: o comentário do Earshot diz que as APIs deles
"accept only part of JSON Schema" (aceitam só parte do JSON Schema). As listas são limitadas pelo código na leitura
de qualquer forma.

A detecção de tarefas pede outro schema ([`TaskPrompt.Schema`](../../../../src/Earshot.Core/TaskDetection/TaskPrompt.cs)):
um objeto com um único array, `tasks`, cujos itens têm `title`, `description`, `quote`, `requested_by`, `time`,
`project`, `questions` (uma lista) e `confidence` (`"high"` ou `"medium"`), todos obrigatórios. A maioria das
verificações não encontra nada, então a resposta de costume é `{"tasks": []}`. O `TaskPrompt.Parse` é igualmente
defensivo: pega o texto entre o primeiro `{` e o último `}`, pula itens sem título e lê um campo ausente como vazio.

### Thinking (raciocínio)

Alguns modelos conseguem **raciocinar** antes de responder: primeiro escrevem um texto intermediário (tokens de
"thinking"), depois a resposta. Isso melhora tarefas difíceis, mas custa tempo e tokens — e numa API paga, os tokens
de raciocínio são cobrados como saída.

- **Local:** desligado. Os detalhes são curtos e o raciocínio de um modelo pequeno comeria o orçamento de 700 tokens
  da resposta. O Earshot o desliga duas vezes: `--reasoning off` ao iniciar o llama-server e `enable_thinking: false`
  no pedido.
- **API:** fica a critério do modelo. O Earshot dá a ele `MaxOutputTokens = 16,000` ("room for the answer and the
  model's reasoning", espaço para a resposta e para o raciocínio do modelo) e estima 2.000 tokens de saída por hora de
  reunião no preço.
- **Detecção de tarefas:** as mesmas regras com orçamentos menores: 1.500 tokens de resposta localmente (raciocínio
  desligado) e `TaskPrompt.AnswerTokens` = 4.000 com um provedor ("a few tasks of a few lines each, and the model's
  reasoning, when it reasons": algumas tarefas de poucas linhas cada, e o raciocínio do modelo, quando ele raciocina).

### O que os modelos erram

- **Alucinação**: conteúdo plausível, mas falso — uma decisão inventada, um nome que nunca foi dito
  ([Alucinações e eco](../08-concepts/hallucinations-and-echo.md)). O prompt do Earshot diz "Never invent facts,
  names or decisions", e o código remove qualquer pessoa cujo nome não aparece na transcrição.
- **Usar o contexto demais**: dada uma lista de vocabulário "Braskem, Bruna", um modelo pequeno tende a listar Bruna
  como participante. O comentário do código em `Parse` diz exatamente isso; daí o filtro de pessoas.
- **Atribuição errada**: os rótulos de falantes da diarização são anônimos e às vezes estão errados
  ([Diarização de falantes](04-speaker-diarization.md)); o prompt diz ao modelo para descrever o que *o grupo* decidiu,
  a não ser que a transcrição deixe claro quem disse o quê.

---

## Parte 2 — Rodando um modelo no seu próprio computador

### Pesos, parâmetros e tamanho

Um modelo é basicamente uma grande lista de números (**pesos** ou **parâmetros**). "4B" quer dizer cerca de 4 bilhões
deles. Guardados como números de 16 bits, 4 bilhões de pesos ocupam cerca de 8 GB. Para os modelos caberem em
computadores comuns, eles são **quantizados**: os pesos são guardados em menos bits, em blocos que compartilham um
fator de escala ([Quantização de modelos](../08-concepts/model-quantization.md)).

Os modelos locais do Earshot ([`DetailsCatalog`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs)):

| Nome | Arquivo | Tamanho | Quantização |
|---|---|---|---|
| `qwen3.5-4b` (padrão) | `Qwen3.5-4B-Q4_K_M.gguf` | 3.0 GB | `Q4_K_M` (≈4 bits, "k-quant", médio) |
| `gemma-4-e4b` | `gemma-4-E4B-it-Q4_0.gguf` | 4.6 GB | `Q4_0` (4 bits simples) |
| `qwen3.5-9b` | `Qwen3.5-9B-Q4_K_M.gguf` | 5.7 GB | `Q4_K_M` |

Em linhas gerais: 4B parâmetros × cerca de 4,5–5 bits ≈ 2,5–3 GB, o que bate com os 3.0 GB do padrão (conta
*ilustrativa*; o tamanho exato depende de quais camadas guardam mais bits).

### GGUF

**GGUF** é o formato de arquivo único usado pelo llama.cpp. Um arquivo `.gguf` contém:

- um **cabeçalho com metadados**: arquitetura, número de camadas, tamanho de contexto para o qual foi treinado, o
  **tokenizer** (vocabulário e regras de junção) e o **chat template**;
- os **tensores** (arrays de pesos), cada um com seu tipo de quantização.

Então um arquivo basta: nada de tokenizer ou arquivos de configuração separados. O Earshot baixa cada GGUF do Hugging
Face, fixado a uma URL, um tamanho e um SHA-256 exatos ([Hash criptográfico](../08-concepts/cryptographic-hash.md)),
através de um arquivo `.partial` que só é renomeado quando o hash bate
([`DetailsSetup`](../03-modules/core-details.md#detailssetup)).

### llama.cpp e llama-server

O [llama.cpp](https://github.com/ggml-org/llama.cpp) é um motor de código aberto (MIT) em C/C++ que roda modelos
GGUF no processador e em placas de vídeo (CUDA, Vulkan, Metal…). Os ZIPs de release dele trazem vários programas; o
Earshot fica só com o **`llama-server.exe`**, as DLLs dele e as licenças
([`DetailsSetup.Needed`](../03-modules/core-details.md#installruntimeasync--extrair-só-o-que-o-servidor-precisa)).

O `llama-server` carrega um modelo e o serve por **HTTP**, com endpoints compatíveis com a API da OpenAI. Os que o
Earshot usa:

| Endpoint | Pedido | Resposta | O Earshot usa para |
|---|---|---|---|
| `GET /health` | — | 200 quando pronto (503 enquanto carrega) | Esperar até o modelo estar carregado. |
| `POST /tokenize` | `{"content": "text"}` | `{"tokens": [ … ]}` | Contar tokens com o tokenizer do próprio modelo. |
| `POST /v1/chat/completions` | Corpo do Chat Completions da OpenAI | `{"choices":[{"message":{"content":"…"}}]}` | Obter os detalhes em JSON. |

Por que rodar um **servidor** em vez de carregar o modelo dentro do processo com um binding .NET? O código não
discute alternativas, mas o desenho dá ao Earshot algumas propriedades claras: o modelo vive em **outro processo**,
que pode ser encerrado para liberar de uma vez cada byte de memória e de memória de vídeo; uma falha no código nativo
não derruba o gravador; e os binários oficiais pré-compilados podem ser usados como estão, fixados por hash.

O preço é que um servidor HTTP local é uma porta em que outros programas podem bater. O Earshot a fecha: escuta só em
`127.0.0.1`, exige uma chave aleatória, inicia offline, vive só durante o lote — veja
[HTTP e servidores de loopback](../08-concepts/http-and-loopback-servers.md) e
[LlamaServer](../03-modules/core-details.md#llamaserver).

A linha de comando exata que o Earshot monta (a partir de
[`LlamaServer.StartAsync`](../../../../src/Earshot.Core/Details/LlamaServer.cs)):

```
llama-server.exe --model <models>\Qwen3.5-4B-Q4_K_M.gguf --host 127.0.0.1 --port <free port>
                 --ctx-size 24576 --parallel 1 --no-webui --offline --reasoning off --no-slots
                 --n-gpu-layers all                       (graphics card)
                 --device none --n-gpu-layers 0           (processor only)
environment:     LLAMA_API_KEY=<48 random hex characters>
```

E o corpo de um pedido (de `LlamaServer.CompleteJsonAsync`, conteúdo encurtado):

```json
{
  "messages": [
    { "role": "system", "content": "You read meeting transcripts made by speech recognition…" },
    { "role": "user", "content": "Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.\n…\nTranscript:\n[00:02] Pessoa 1: Bom dia. …" }
  ],
  "temperature": 0.2,
  "top_p": 0.9,
  "max_tokens": 700,
  "response_format": {
    "type": "json_schema",
    "json_schema": { "name": "meeting_details", "strict": true, "schema": { "…": "…" } }
  },
  "chat_template_kwargs": { "enable_thinking": false }
}
```

### Offload para a GPU

Um modelo é uma pilha de **camadas** (dezenas delas). Cada token gerado precisa de uma passagem por todas as camadas,
o que é basicamente multiplicar matrizes grandes — exatamente aquilo em que as placas de vídeo são rápidas
([Inferência de redes neurais](../08-concepts/neural-network-inference.md)).

`--n-gpu-layers N` diz ao llama.cpp quantas camadas colocar na memória da placa de vídeo (VRAM); o resto roda no
processador, a partir da RAM comum. `all` coloca o modelo inteiro na placa: o mais rápido, se couber. `0` com
`--device none` é só processador: funciona em qualquer lugar, muito mais devagar.

O build que o Earshot usa é o build **Vulkan** do llama.cpp, que funciona com placas de vídeo NVIDIA, AMD e Intel
([Runtimes de GPU: CUDA e Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md)). O Earshot só oferece os dois
extremos — todas as camadas (`Details.UseGpu = true`, padrão) ou nenhuma —, não uma divisão parcial. O README dá um
número medido: cerca de **5 s por reunião** com o modelo padrão num notebook com RTX 3070, e "a few minutes" (alguns
minutos) só no processador.

O que precisa caber na VRAM são os pesos **mais** o **KV cache**, a memória onde o modelo guarda o que já calculou
para cada token do contexto; ele cresce com `--ctx-size`. O código não diz por que escolheu 24.576 em vez do máximo
do modelo, mas o KV cache é um motivo provável para manter o contexto só do tamanho de cerca de duas horas de
reunião; ele também é parte do motivo pelo qual o modelo 9B "precisa de placa de vídeo com 8 GB".

#### Por dentro: prefill e decode

Um pedido tem duas fases:

1. **Prefill** — o prompt inteiro (instruções + transcrição, talvez 13.000 tokens) é processado em grandes lotes
   paralelos. Numa GPU isso é rápido, milhares de tokens por segundo.
2. **Decode** — a resposta é gerada um token por vez, cada um exigindo uma passagem completa. A resposta de ~300
   tokens fica com a maior parte do tempo por token.

É por isso que uma transcrição longa custa relativamente pouco tempo extra localmente, e por que desligar o
raciocínio (que acrescenta tokens de decode) importa tanto para a velocidade.

### O ciclo de vida que o Earshot dá ao llama-server

```mermaid
sequenceDiagram
    participant E as Earshot (gravador ou app)
    participant J as Job object
    participant L as llama-server.exe
    E->>E: pega o details.lock (um modelo por computador)
    E->>L: inicia (127.0.0.1, porta livre, chave no ambiente, --offline)
    E->>J: adiciona o processo (encerrado se o Earshot morrer)
    loop até 200 OK (no máximo 3 min)
        E->>L: GET /health
    end
    loop cada reunião do lote
        E->>L: POST /tokenize (contar)
        E->>L: POST /v1/chat/completions
    end
    E->>L: Kill(entireProcessTree)
    E->>E: libera o details.lock
```

Iniciado **uma vez por lote**, parado **logo depois**: a memória e a placa de vídeo são devolvidas assim que os
detalhes são escritos, para que a gravação e a transcrição da próxima reunião (que também usam a GPU) não fiquem mais
lentas.

A detecção de tarefas com o modelo local dá ao llama-server outro ciclo de vida
([`TaskModel.cs`](../../../../src/Earshot.Core/TaskDetection/TaskModel.cs)): o mesmo modelo dos detalhes, iniciado
com um contexto menor (8.192 tokens, "a few minutes of meeting and the instructions") na primeira verificação de uma
reunião, **mantido rodando enquanto a reunião é gravada** (uma pergunta a cada poucos segundos), parado quando a
gravação termina (ele seguraria memória da placa de vídeo enquanto a reunião é transcrita) e iniciado de novo para a
leitura final. As verificações ao vivo não pegam o `details.lock` (segurá-lo durante a reunião inteira faria os
detalhes da reunião anterior esperarem, e a fila de transcrição junto). A leitura final pega: os detalhes da reunião
são escritos nesse mesmo momento, então o `TaskDetector.OnTranscribedAsync` pega a mesma vez
(`LocalModelTurn.TakeAsync`) antes de iniciar o seu servidor, e só a devolve depois que o servidor parou.

---

## Parte 3 — APIs dos provedores

### A mesma ideia, por HTTPS

A API de um provedor é a mesma conversa — mensagens entram, texto sai — enviada pela internet:

```
POST https://api.openai.com/v1/chat/completions
Authorization: Bearer sk-...
Content-Type: application/json

{ "model": "gpt-6.2-astra", "messages": [ … ], "response_format": { … } }
```

A **chave de API** identifica a conta que paga. Qualquer um que a tenha pode gastar o dinheiro dessa conta, então
ela é um **segredo** ([Gerenciador de Credenciais](../08-concepts/credential-manager.md)).

Os três provedores diferem nos detalhes. A partir dos corpos e cabeçalhos dos pedidos que os testes do Earshot
capturam num servidor falso ([`ApiDetailsTests.Writes_the_details_through_each_provider`](../../../../tests/Earshot.Tests/Details/ApiDetailsTests.cs)):

| | Anthropic | OpenAI | Google |
|---|---|---|---|
| Host | `api.anthropic.com` | `api.openai.com` | `generativelanguage.googleapis.com` |
| Caminho | `/v1/messages` | `/v1/chat/completions` | `/v1/models/{model}:generateContent` |
| Cabeçalho da chave (como o SDK o envia no teste) | `Authorization: Bearer …` | `Authorization: Bearer …` | `x-goog-api-key: …` |
| Modelo | `"model"` no corpo | `"model"` no corpo | no caminho da URL |
| Limite de saída | `max_tokens` | (de `MaxOutputTokens`) | (de `MaxOutputTokens`) |
| JSON schema | `output_config.format.type = "json_schema"` | `response_format.type = "json_schema"` | `generationConfig.responseMimeType = "application/json"` |
| Texto da resposta | `content[].text` | `choices[0].message.content` | `candidates[0].content.parts[].text` |
| Motivo de parada | `stop_reason` (`end_turn`, `max_tokens`, `refusal`) | `finish_reason` (`stop`, `length`) | `finishReason` (`STOP`…) |

### SDKs oficiais

Cada provedor publica um SDK .NET que monta esses pedidos, trata erros e paginação e mapeia as respostas para tipos.
O Earshot os usa (versões de `Directory.Packages.props`): **`Anthropic` 13.17.0**, **`OpenAI`** (através do
`Microsoft.Extensions.AI.OpenAI` 10.11.1), **`Google.GenAI` 2.3.0**.

### Microsoft.Extensions.AI e IChatClient

Escrever três caminhos de código para três SDKs triplicaria o trabalho. O **Microsoft.Extensions.AI** (pacote
`Microsoft.Extensions.AI.Abstractions`) define uma interface única para modelos de chat:

```csharp
public interface IChatClient : IDisposable
{
    Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default);
    // streaming and service lookup members omitted
}
```

Cada SDK (ou um pacote adaptador) oferece uma extensão `AsIChatClient()` que embrulha o seu próprio cliente. O
Earshot os cria assim ([`ApiDetails.CreateChatClient`](../../../../src/Earshot.Core/Details/ApiDetails.cs)):

```csharp
ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),
_ => CreateGoogle(key, http).AsIChatClient(model), // ApiCatalog.GoogleId
```

Depois disso, **uma** chamada funciona para os três:

```csharp
var options = new ChatOptions
{
    ModelId = _model,
    MaxOutputTokens = AnswerTokens,                // 16,000
    ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, "meeting_details", "Subject, tags, people and summary of a meeting."),
};
var response = await _client.GetResponseAsync(
    [new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
// response.Text, response.FinishReason (Stop, Length, ContentFilter...)
```

| Tipo do Microsoft.Extensions.AI | O que é |
|---|---|
| `ChatMessage(ChatRole, text)` | Uma mensagem; `ChatRole.System`, `ChatRole.User`, `ChatRole.Assistant`. |
| `ChatOptions` | Opções neutras em relação ao provedor: `ModelId`, `MaxOutputTokens`, `Temperature`, `ResponseFormat`… |
| `ChatResponseFormat.ForJsonSchema(...)` | "Responda com JSON que siga este schema"; cada adaptador traduz isso para a sua API. |
| `ChatResponse` | `Text` (todas as partes de texto juntas), `FinishReason`, uso, a resposta bruta do provedor. |
| `ChatFinishReason` | `Stop`, `Length`, `ContentFilter`, `ToolCalls`. |
| `ChatOptions.RawRepresentationFactory` | Válvula de escape: devolve um objeto de pedido específico do provedor; o adaptador parte dele e preenche o resto. |

> 💡 **Analogia.** `IChatClient` está para os modelos de linguagem como o `DbConnection` do ADO.NET está para os
> bancos de dados: uma interface, um "driver" por fornecedor. Como nos dialetos de SQL, a abstração não cobre todos
> os recursos de cada fornecedor — é para isso que serve o `RawRepresentationFactory`.

### Chaves: onde moram e para onde vão

Três regras que o Earshot segue ([`ApiDetails`](../03-modules/core-details.md#apidetails),
[`ApiKeyVault`](../03-modules/core-details.md#apikeyvault-como-usado-pelo-details)):

1. **Guardadas só no Gerenciador de Credenciais do Windows** (criptografadas pelo Windows para o usuário, só neste
   computador), nunca no `config.json`, nos logs ou no servidor MCP. Digitadas só na caixa de senha do app, nunca na
   linha de comando.
2. **Enviadas só para o host do próprio provedor, por HTTPS.** Os SDKs leem variáveis de ambiente como
   `ANTHROPIC_BASE_URL` ou `OPENAI_BASE_URL`; o Earshot define a URL base explicitamente **e** coloca o seu próprio
   `DelegatingHandler` (o `Guard`) debaixo de cada SDK, que recusa qualquer pedido que não seja `https://` para um
   dos três hosts na porta 443 ([Variáveis de ambiente](../08-concepts/environment-variables.md)).
3. **Nunca repetidas de volta.** Os provedores muitas vezes repetem parte de uma chave rejeitada na mensagem de erro
   ("Incorrect API key provided: sk-proj-****abcd"). O Earshot substitui a chave, e qualquer coisa com cara de chave
   (`sk-…`, `AIza…`, `x-api-key…`), por `[key]` antes que qualquer mensagem seja mostrada ou registrada no log.

### Preço por token

Os provedores cobram por **milhão de tokens**, com preços diferentes para entrada e saída (a saída costuma ser várias
vezes mais cara). O catálogo do Earshot tem os preços de dezembro de 2026 e estima uma hora de reunião como 15.000
tokens de entrada + 2.000 de saída
([`ApiModel.HourCost`](../../../../src/Earshot.Core/Details/ApiCatalog.cs)):

```
hour cost = (15,000 × input price + 2,000 × output price) / 1,000,000
```

| Modelo | Entrada US$/M | Saída US$/M | Por hora |
|---|---|---|---|
| `claude-opus-5-5` | 4.00 | 20.00 | (60,000 + 40,000) / 1M = **US$ 0.10** |
| `claude-haiku-5-5` | 0.10 | 0.50 | (1,500 + 1,000) / 1M = 0.0025 → **US$ 0.003** |
| `gpt-6.2-astra` | 8.00 | 40.00 | **US$ 0.20** |
| `gemini-3.8-flash` | 1.50 | 7.50 | 0.0375 → **US$ 0.04** |

A tabela completa está em [ApiCatalog](../03-modules/core-details.md#apicatalog). Os preços mudam; o código diz de
onde vieram e quando. Qualquer outro ID de modelo pode ser usado; o app então diz que o preço está na página do
provedor.

### Erros e limites

Os códigos de status HTTP carregam a maior parte do significado; o `Explain` do Earshot os transforma em frases:

| Status | Significado habitual |
|---|---|
| 401 / 403 | Chave errada ou revogada (o Google usa 400 com `API_KEY_INVALID`). |
| 404 | O modelo não existe ou esta chave não pode usá-lo. |
| 402 | Sem crédito. |
| 429 | Limite de taxa (rate limit) ou, em alguns provedores, sem crédito. |
| 5xx | O provedor está fora do ar ou sobrecarregado; tente mais tarde. |

### Sistemas de segurança e fallbacks

Os provedores rodam **classificadores de segurança** que podem recusar um pedido. Uma transcrição de reunião contém
o que quer que as pessoas tenham dito, então um **falso positivo** ocasional é possível. O Earshot trata isso de duas
formas:

- **O fallback do lado do servidor da Anthropic** (beta `server-side-fallback-2026-07-01`): para o Claude Opus e o
  Sonnet 5.5 (`claude-opus-5*`, `claude-sonnet-5-5*`, `claude-fable-5*`), um pedido recusado é respondido por outro
  modelo **na mesma chamada**. O Earshot o ativa por meio do `RawRepresentationFactory`, porque o `ChatOptions` não
  tem campo para isso:

```csharp
options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
{
    Model = _model,
    MaxTokens = maxTokens,
    Messages = [],
    Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
    Fallbacks = new AnthropicBeta.Messages.Default(),
};
```

- Caso contrário, `FinishReason == ContentFilter` vira "<provider> declined to answer about this meeting" (o provedor
  recusou responder sobre esta reunião), e essa reunião fica sem detalhes (na detecção de tarefas: essa verificação
  falha, e a próxima tenta de novo).

**Nunca há fallback para o modelo local.** Se o provedor falhar, a reunião simplesmente fica sem detalhes e o log
ganha um aviso.

---

## Parte 4 — Como o Earshot usa cada um

| | Local (`Details.Provider = "local"`) | API (`anthropic`, `openai`, `google`) |
|---|---|---|
| Motor | llama-server.exe (llama.cpp b13004, Vulkan) como processo filho | SDK do provedor por trás do `IChatClient` |
| Modelo | `Details.Model` (`qwen3.5-4b` por padrão) | `Details.AnthropicModel` / `OpenAIModel` / `GoogleModel` |
| Precisa de | Download de 3–6 GB, de preferência uma placa de vídeo | Uma chave de API no Gerenciador de Credenciais, internet, crédito |
| O que sai do computador | Nada (`--offline`, só loopback) | O texto compacto da transcrição, títulos de janela, vocabulário, app/data/duração |
| Transporte | HTTP em `127.0.0.1:<porta aleatória>` com uma chave Bearer de uso único | HTTPS para um de 3 hosts permitidos |
| Reuniões longas | Divididas em partes que cabem em 24.576 tokens, depois combinadas | Enviadas inteiras |
| JSON | Restrito por gramática (`json_schema`, `strict`, `maxItems`) | Saída estruturada do provedor (schema sem `maxItems`) |
| Amostragem | `temperature 0.2`, `top_p 0.9` | Padrões do provedor |
| Raciocínio | Desligado (`--reasoning off`, `enable_thinking: false`) | Permitido (limite de 16.000 tokens) |
| Concorrência | Um modelo por computador (`details.lock`, dividido com a leitura final da detecção de tarefas) | Sem lock |
| Fallback de segurança | — | Fallback do lado do servidor da Anthropic para Opus/Sonnet 5.5 |
| `source` no `.details.json` | omitido (= local) | o ID do provedor |

O fluxo que os dois compartilham:

```mermaid
flowchart LR
    T["transcrição .md"] --> P["DetailsPrompt.PrepareAsync<br/>compactar + prompt de sistema"]
    P --> X{"provedor"}
    X -->|local| L["LlamaServer<br/>/v1/chat/completions"]
    X -->|API| A["ApiDetails<br/>IChatClient → Guard → HTTPS"]
    L --> Q["DetailsPrompt.Parse<br/>validar + filtrar"]
    A --> Q
    Q --> W["&lt;nome&gt;.details.json"]
```

Quando os detalhes são escritos:

- **Depois de cada reunião**, pelo gravador, se `Details.Generate` estiver ligado
  ([Pipeline](../03-modules/core-pipeline.md)).
- **Sob demanda**: `earshot details run` ([Comandos da CLI](../03-modules/cli-program-and-commands.md)), ou pela
  página *Resumos com IA* do app ("Escrever detalhes", para todas) e pela página Reuniões ("Escrever agora os
  detalhes desta reunião", para uma) ([Páginas do app](../03-modules/app-pages.md)).

E eles competem com um terceiro autor: um **agente de IA** que rodou a skill `analyze-meeting` escreve detalhes como
front matter YAML no topo do resumo; esses ganham, e os gerados só preenchem as lacunas deles
([Skill para agentes](../03-modules/agent-skill.md), [Saída](../03-modules/core-output.md)).

### Um segundo uso: a detecção de tarefas

Com `TaskDetection.Enabled`, os mesmos dois motores respondem a outro tipo de pergunta: **frequente, curta e
estruturada**. Em vez de um pedido longo depois da reunião, uma verificação roda depois de cada passada ao vivo,
enquanto a reunião acontece ([Detecção de tarefas](../03-modules/core-task-detection.md)).

| | Detalhes | Detecção de tarefas |
|---|---|---|
| Quando | Uma vez, depois da transcrição | Depois de cada passada ao vivo, a cada 15 s (`TaskDetection.IntervalSeconds`), e mais uma vez na transcrição final |
| O que é lido | A reunião inteira | As falas NOVAS desde a última verificação, os 2 minutos antes delas (`ContextMinutes`), os títulos das tarefas já encontradas |
| Quem | `Details.Provider` | `TaskDetection.Provider`: `"summaries"` (o provedor e a chave dos detalhes, o padrão), `"local"` ou um provedor |
| Modelo | `Details.AnthropicModel` / … | `TaskDetection.AnthropicModel` (`claude-haiku-5-5`), `OpenAIModel` (`gpt-6-luna`), `GoogleModel` (`gemini-3.5-flash-lite`): rápidos e baratos, "as it is asked every few seconds"; localmente, o modelo dos detalhes |
| Pedido | `ApiDetails.AskAsync` / `CompleteJsonAsync` | `ApiDetails.AskJsonAsync` com o schema `"meeting_tasks"` / `CompleteJsonAsync` |
| Orçamento da resposta | 16.000 / 700 tokens | 4.000 / 1.500 tokens |
| Vida do modelo | Um lote | Uma reunião (criado na primeira verificação, mantido entre elas) |
| Falhas | Essa reunião fica sem detalhes | Essa verificação falha; três seguidas pausam as verificações por um minuto (e param o modelo) |

Com um provedor, **as falas recém-ditas saem do computador enquanto a reunião acontece** (o próprio comentário da
configuração diz isso); `"local"` mantém tudo no computador. A chave é a mesma, salva na página *Resumos com IA*.

### O que o Earshot deliberadamente não faz

- **Sem streaming**: a resposta tem ~300 tokens de JSON (na detecção de tarefas, normalmente `{"tasks": []}`), lidos
  uma vez.
- **Sem tools / function calling**: o modelo só escreve quatro campos.
- **Sem memória de conversa**: cada pedido é independente. Em vez disso, a detecção de tarefas manda em cada pedido
  os títulos das tarefas já encontradas, para que o modelo não as repita.
- **Sem fallback automático entre motores**: o usuário escolheu para onde o texto vai.
- **Sem chave na linha de comando**: `earshot details key` pode listar, testar e remover chaves, nunca adicionar.

---

> 🧪 **Experimente — a fórmula do custo por hora.** Salve como `cost.cs` e rode `dotnet run cost.cs`:
>
> ```csharp
> // Earshot's estimate: 15,000 input + 2,000 output tokens per hour of meeting (ApiModel.HourCost).
> (string Model, decimal In, decimal Out)[] models =
> [
>     ("claude-opus-5-5", 4.00m, 20.00m), ("claude-haiku-5-5", 0.10m, 0.50m),
>     ("gpt-6.2-astra", 8.00m, 40.00m), ("gemini-3.5-flash-lite", 0.30m, 2.50m),
> ];
> foreach (var (model, input, output) in models)
> {
>     var hour = (15_000 * input + 2_000 * output) / 1_000_000m;
>     var text = "US$ " + hour.ToString(hour >= 0.01m ? "0.00" : "0.000", System.Globalization.CultureInfo.InvariantCulture);
>     Console.WriteLine($"{model,-24} {hour,10:0.00000}  {text}   30 h/month: US$ {hour * 30:0.00}");
> }
> ```

> 🧪 **Experimente — converse você mesmo com o llama-server.** Só se você já baixou o modelo local
> (`earshot details download`), e **não enquanto o Earshot estiver escrevendo detalhes** (os dois carregariam o
> modelo). No PowerShell:
>
> ```powershell
> $models = "$env:LOCALAPPDATA\Earshot\models"      # or your Model.Directory
> $env:LLAMA_API_KEY = "my-test-key-123"
> $server = Start-Process "$models\llama.cpp-b13004\llama-server.exe" -PassThru -WindowStyle Hidden -ArgumentList `
>     "--model", "$models\Qwen3.5-4B-Q4_K_M.gguf", "--host", "127.0.0.1", "--port", "8799", "--ctx-size", "4096", "--offline", "--reasoning", "off"
> Remove-Item Env:LLAMA_API_KEY
> $h = @{ Authorization = "Bearer my-test-key-123" }
> while ($(try { (Invoke-WebRequest http://127.0.0.1:8799/health -UseBasicParsing).StatusCode } catch { 0 }) -ne 200) { Start-Sleep 1 }
> (Invoke-RestMethod http://127.0.0.1:8799/tokenize -Method Post -Headers $h -ContentType application/json -Body '{"content":"Vamos falar da SEFIN."}').tokens.Count
> $body = @{ messages = @(@{ role = "user"; content = "Say hi in Portuguese, as JSON {""text"": ...}" }); max_tokens = 50; response_format = @{ type = "json_object" } } | ConvertTo-Json -Depth 5
> (Invoke-RestMethod http://127.0.0.1:8799/v1/chat/completions -Method Post -Headers $h -ContentType application/json -Body $body).choices[0].message.content
> Invoke-RestMethod http://127.0.0.1:8799/tokenize -Method Post -ContentType application/json -Body '{"content":"x"}'   # no key
> Stop-Process $server
> ```
>
> O último pedido não tem o cabeçalho `Authorization` e deve ser recusado (HTTP 401): é isso que a chave de uso único
> compra. (O README do servidor do llama.cpp trata o `/health` como público; o Earshot envia a chave em todo pedido
> de qualquer forma, porque o `HttpClient` dele a tem como cabeçalho padrão.)

---

## Para ir mais fundo

- 📚 [llama.cpp](https://github.com/ggml-org/llama.cpp) e o
  [README do servidor](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) (endpoints, opções,
  chave de API, JSON schema).
- 📚 [Formato GGUF](https://github.com/ggml-org/ggml/blob/master/docs/gguf.md).
- 📚 [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) no Microsoft Learn.
- 📚 [API da Anthropic](https://docs.anthropic.com/), [API da OpenAI](https://platform.openai.com/docs),
  [API do Gemini](https://ai.google.dev/gemini-api/docs).
- 📚 [JSON Schema](https://json-schema.org/learn/getting-started-step-by-step).
- 📚 [Hugging Face: chat templates](https://huggingface.co/docs/transformers/chat_templating).

## Autoavaliação

1. O que é uma janela de contexto, e o que o Earshot faz quando uma reunião não cabe na janela local?
   <details><summary>Resposta</summary>É o número máximo de tokens (prompt + resposta) que um modelo trata em um
   pedido. O Earshot conta os tokens com o tokenizer do próprio modelo; se a transcrição não cabe na janela de
   24.576 tokens menos as instruções e a resposta, ele a divide nas quebras de linha em partes que cabem, descreve
   cada parte e pede mais uma vez para combinar os detalhes das partes.</details>

2. O Earshot pede um JSON schema com `strict: true`. Por que ele ainda interpreta a resposta de forma defensiva?
   <details><summary>Resposta</summary>O schema garante o formato, não o conteúdo, e as APIs dos provedores só
   suportam parte do JSON Schema (sem `maxItems`). A resposta também pode vir embrulhada em texto ou cortada. Então
   o `Parse` encontra o JSON entre o primeiro `{` e o último `}`, lê como DOM (campos ausentes viram null), limita
   tamanhos, descarta tags genéricas e fica só com as pessoas cujos nomes foram ditos.</details>

3. O que `--n-gpu-layers all` faz, e o que o Earshot passa quando `Details.UseGpu` está desligado?
   <details><summary>Resposta</summary>Coloca todas as camadas do modelo na memória da placa de vídeo, então todo o
   trabalho com matrizes roda na GPU. Com `UseGpu` desligado, o Earshot passa `--device none --n-gpu-layers 0`:
   nenhuma GPU, só o processador.</details>

4. Por que o Earshot desliga o raciocínio localmente, mas dá 16.000 tokens de saída aos modelos dos provedores?
   <details><summary>Resposta</summary>Localmente, o orçamento da resposta é de 700 tokens dentro de um contexto
   fixo de 24.576 tokens, e o raciocínio num modelo pequeno desperdiçaria tempo e espaço. Os modelos dos provedores
   podem raciocinar antes de responder, e os tokens de raciocínio contam no limite de saída, então o Earshot deixa
   espaço para isso (e inclui 2.000 tokens de saída por hora na estimativa de preço).</details>

5. O que é `IChatClient` e que problema ele resolve aqui? O que ele não resolve?
   <details><summary>Resposta</summary>Uma interface do Microsoft.Extensions.AI com `GetResponseAsync(messages,
   options)`. Cada SDK se embrulha com `AsIChatClient()`, então o Earshot escreve um único caminho de pedido para
   três provedores. Ela não cobre recursos exclusivos de um provedor, como o fallback do lado do servidor da
   Anthropic, que o Earshot ativa pelo `ChatOptions.RawRepresentationFactory`.</details>

6. Cite duas formas como uma chave de API poderia vazar e como o Earshot evita cada uma.
   <details><summary>Resposta</summary>(1) Uma variável de ambiente como `OPENAI_BASE_URL` redirecionando os pedidos
   para outro servidor: o Earshot define as URLs base explicitamente e o handler `Guard` dele recusa qualquer host que
   não seja o dos três provedores, por HTTPS na porta 443. (2) Um provedor repetindo parte da chave num erro que vai
   parar num log: o `Redact` substitui a chave e textos com cara de chave por `[key]`, e a exceção do SDK não é
   guardada como inner exception.</details>

7. Por que a detecção de tarefas mantém o seu modelo rodando entre as verificações, se os detalhes o iniciam e o param
   a cada lote?
   <details><summary>Resposta</summary>Uma verificação roda a cada poucos segundos enquanto a reunião é gravada,
   então o modelo é criado na primeira verificação e reaproveitado pelas seguintes (`meeting.Model ??= …`). Ele é
   parado quando a gravação termina, para que um servidor local não segure memória da placa de vídeo enquanto a
   reunião é transcrita, e iniciado de novo para a leitura final.</details>

8. Estime o custo mensal de 40 horas de reuniões com o `gpt-6.2-sol` (US$ 2 de entrada, US$ 10 de saída por milhão).
   <details><summary>Resposta</summary>Por hora: (15,000 × 2 + 2,000 × 10) / 1,000,000 = US$ 0.05. Para 40 horas:
   cerca de US$ 2.00 (uma estimativa: as contagens reais de tokens variam com o quanto se falou e o quanto o modelo
   raciocina).</details>
