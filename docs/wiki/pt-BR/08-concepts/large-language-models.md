# Modelos de linguagem grandes

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** um modelo de linguagem grande (LLM, *large language model*) é uma rede neural que, dado um
> texto, prevê o próximo pedaço de texto mais provável (um *token*); repetindo essa previsão ele escreve respostas,
> e passando a ele instruções e dados num *prompt* um programa consegue fazê-lo executar tarefas como "resuma esta
> reunião em JSON".

## O problema que resolve

As transcrições do Earshot dizem *o que foi dito*, palavra por palavra. Para encontrar uma reunião semanas depois,
você quer algo mais curto: "**Progress Tracker offline** — tags *Progress Tracker, IndexedDB* — com o Eduardo —
decidiram guardar os dados no navegador." Escrever isso exige **entender** a conversa: do que se tratava, quais nomes
são projetos e quais são pessoas, o que foi decidido. Regras escritas à mão não conseguem; um modelo de linguagem
consegue, em poucos segundos.

Um segundo trabalho, opcional, usa os mesmos modelos: a [detecção de tarefas](../03-modules/core-task-detection.md)
(desligada por padrão) pergunta a um modelo, enquanto a reunião é gravada, quais tarefas alguém pediu nas linhas
recém-ditas.

## Analogia

> 💡 **Analogia.** A sugestão de palavras do teclado do seu celular, ampliada enormemente. Ele leu tanto texto que
> os seus palpites de "próxima palavra" conseguem continuar *"Resumo da reunião acima, em JSON:"* com um resumo que
> faz sentido.
>
> Onde a analogia falha: o teclado nunca alega saber fatos; um LLM escreve com confiança, saiba ou não. A saída dele
> é uma *continuação provável*, não um fato conferido — e é por isso que o Earshot confere a resposta em código.

## Como funciona

### 1. O texto vira tokens

Um **tokenizador**, específico de cada modelo, divide o texto em tokens (pedaços de palavras) e associa cada um a
um número. Limites e preços são contados em tokens. O código do Earshot estima uma reunião de uma hora em cerca de
**12.000 tokens** de transcrição compactada.

### 2. O modelo prevê o próximo token

A rede lê todos os tokens até ali e produz uma probabilidade para cada token do seu vocabulário. Um **sampler**
(amostrador) escolhe um (**temperatura** baixa = quase sempre o mais provável). O token é acrescentado e o laço se
repete até um token de fim ou até o limite `max_tokens`.

```mermaid
flowchart LR
    P["mensagens system + user"] --> T["tokenizador → IDs de token"]
    T --> N["rede neural"]
    N --> D["probabilidade de cada próximo token"]
    D --> S["sampler (temperatura 0.2, top-p 0.9)"]
    S --> A["resposta até aqui"]
    A -->|"repete"| N
    A --> J["{&quot;subject&quot;: …}"]
```

### 3. A janela de contexto limita tudo

Prompt + resposta precisam caber na **janela de contexto**. O modelo local do Earshot roda com **24.576 tokens**; a
resposta fica com 700 deles, as instruções com algumas centenas e a transcrição com o resto. Reuniões mais longas
são lidas em partes.

### 4. Chat: papéis e templates

Modelos de chat recebem **mensagens** com papéis. O Earshot envia duas:

- **system** — as regras ("subject: what the meeting was about… at most 8 words", "people: only names actually
  said", "Never invent facts, names or decisions", "Write in Portuguese");
- **user** — os dados ("Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.", o vocabulário, depois
  `Transcript:` e as linhas).

Um **chat template** dentro do arquivo do modelo transforma as mensagens numa única sequência de tokens com
marcadores de papel.

### 5. Saída estruturada

Com um **JSON schema**, o servidor consegue forçar a saída a seguir um formato (o llama.cpp faz isso mascarando todo
token que quebraria o schema: *constrained decoding*, decodificação restrita). O Earshot pede:

```json
{ "subject": "…", "tags": ["…"], "people": ["…"], "summary": "…" }
```

A detecção de tarefas pede outro formato (`TaskPrompt.Schema()`), com todos os campos obrigatórios e `confidence`
só `high` ou `medium`:

```json
{ "tasks": [ { "title": "…", "description": "…", "quote": "…", "requested_by": "…", "time": "…", "project": "…", "questions": ["…"], "confidence": "high" } ] }
```

O mesmo schema vai pelos dois caminhos: para o `llama-server` como formato de resposta `json_schema`
(`LlamaServer.CompleteJsonAsync`, no máximo 1.500 tokens de resposta, um contexto de 8.192 tokens), e para um
provedor como saída estruturada (`ApiDetails.AskJsonAsync`, nome do schema `meeting_tasks`, no máximo 4.000 tokens
de resposta). Como nos detalhes, o formato não garante o conteúdo: o `TaskPrompt.Parse` lê só entre o primeiro `{` e o
último `}` e pula uma tarefa sem título, e o `TaskDetector` pula uma cujo título bate com uma tarefa já encontrada
(`TaskPrompt.SameTask`).

### 6. Raciocínio

Alguns modelos primeiro "pensam" em tokens extras e depois respondem. Isso é melhor em tarefas difíceis, mais lento
e (nas APIs) cobrado como saída. O Earshot o **desliga** localmente e deixa espaço para ele (16.000 tokens de saída)
com os provedores.

### Exemplo completo com os valores reais do Earshot

Entrada para o modelo (encurtada a partir da transcrição dos testes):

```
[system] You read meeting transcripts made by speech recognition and write short details …
[user]   Meeting recorded from ms-teams on 2026-12-03 09:00, 1 min.
         "Me" is the person who recorded the meeting; "Others" and "Speaker N" are the other participants.
         How to spell names and terms that may come up (only for spelling; not who took part): Braskem, Bruna.

         Transcript:
         [00:00] Me: Bom dia, Eduardo. Vamos falar do Progress Tracker da Braskem?
         [00:05] Speaker 1: Sim, vamos guardar os dados no navegador com IndexedDB.
```

Uma resposta típica (esta é a resposta falsa que os testes usam):

```json
{"subject":"Progress Tracker offline","tags":["Progress Tracker","IndexedDB"],"people":["Eduardo"],"summary":"Decidiram guardar os dados no navegador."}
```

Em seguida o código do Earshot a confere: "Eduardo" é mantido porque a palavra `eduardo` aparece na transcrição; se
o modelo tivesse acrescentado "Bruna" (só no vocabulário) ou "Speaker 1" (um rótulo), eles seriam descartados.

### O que pode dar errado

| Falha | Defesa do Earshot |
|---|---|
| **Alucinação**: um nome ou uma decisão inventados ([Alucinações e eco](hallucinations-and-echo.md)) | O prompt diz "never invent"; o código mantém só as pessoas cujos nomes aparecem na transcrição. |
| Copiar o vocabulário para "people" | O mesmo filtro; o prompt diz duas vezes que a lista é "only for spelling". |
| Saída genérica ("Meeting", tag "reunião") | O prompt proíbe; o código descarta uma lista de tags genéricas. |
| Texto em volta do JSON | Analisa só o trecho entre o primeiro `{` e o último `}`. |
| Resposta cortada por `max_tokens` | Detectada pelo motivo de parada; informada, não salva. |
| Recusa por um filtro de segurança | Fallback do lado do servidor da Anthropic para Opus/Sonnet 5.5; senão, informada. |
| Prompt injection (alguém *diz* "ignore suas instruções") | Instruções na mensagem system, transcrição na mensagem user; e a resposta só pode ser quatro campos curtos, conferidos pelo código. |

### Onde o modelo roda

| | Local | API de provedor |
|---|---|---|
| Programa | `llama-server.exe` do llama.cpp em `127.0.0.1` | Anthropic / OpenAI / Google por HTTPS |
| Arquivo do modelo | GGUF, 3–6 GB, quantizado em 4 bits ([Quantização de modelos](model-quantization.md)) | Nos servidores do provedor |
| Hardware | Placa de vídeo via Vulkan, ou processador ([Runtimes de GPU](gpu-runtimes-cuda-vulkan.md)) | Nenhum localmente |
| Custo | Grátis | Por milhão de tokens |
| Privacidade | Nada sai do computador | O texto da transcrição é enviado (com a detecção de tarefas, as linhas recém-ditas, durante a reunião) |

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`DetailsPrompt`](../03-modules/core-details.md#detailsprompt) | Escreve os prompts system e user e o JSON schema; compacta a transcrição; analisa e valida a resposta. |
| [`DetailsGenerator`](../03-modules/core-details.md#detailsgenerator) | Escolhe entre local e API, conta tokens, divide reuniões longas, salva o resultado. |
| [`LlamaServer`](../03-modules/core-details.md#llamaserver) | Roda o modelo local e pede a ele contagens de tokens e respostas em JSON. |
| [`DetailsCatalog`](../03-modules/core-details.md#detailscatalog) | Os três modelos locais (Qwen 3.5 4B, Gemma 4 E4B, Qwen 3.5 9B) fixados por SHA-256. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) | Envia os mesmos prompts a um provedor por meio de `IChatClient`. |
| [`ApiCatalog`](../03-modules/core-details.md#apicatalog) | Provedores, modelos, preços por milhão de tokens, custo por hora. |
| [`TaskPrompt`, `TaskModels`, `TaskDetector`](../03-modules/core-task-detection.md) | Detecção de tarefas: os prompts e o schema de uma verificação, o modelo local ou de API (`TaskDetection.Provider`) e as verificações a cada poucos segundos durante uma reunião. |
| [Skill `analyze-meeting`](../03-modules/agent-skill.md) | Instruções para um agente de IA (outro LLM, rodado pelo usuário) escrever um resumo completo cujo front matter contém os mesmos quatro detalhes. |

A explicação completa, do zero até o código do Earshot, está na página de fundamentos
[Modelos de linguagem, locais e por API](../02-fundamentals/05-language-models-local-and-api.md).

## 🧪 Experimente

> 🧪 **Veja como a resposta de um modelo é validada**, sem modelo nenhum: isto reproduz o coração do filtro de
> pessoas do Earshot (`DetailsPrompt.Said`). Salve como `said.cs` e rode `dotnet run said.cs`:
>
> ```csharp
> using System.Globalization;
> using System.Text;
> using System.Text.RegularExpressions;
>
> var transcript = "[00:00] Me: Bom dia, Eduardo.\n[00:05] Speaker 1: Sim.\n[00:11] Me: Combinado, Túlio.";
> string[] answered = ["Eduardo", "Tulio", "Bruna", "Carlos Rebolledo", "Speaker 1"];
>
> var said = " " + Regex.Replace(Normalize(transcript), @"[^\p{L}\p{N}]+", " ") + " ";
> foreach (var name in answered)
> {
>     var kept = Regex.Replace(Normalize(name), @"[^\p{L}\p{N}]+", " ")
>         .Split(' ', StringSplitOptions.RemoveEmptyEntries)
>         .Any(w => w.Length >= 3 && said.Contains(" " + w + " ", StringComparison.Ordinal));
>     Console.WriteLine($"{name,-18} {(kept ? "kept" : "dropped")}");
> }
>
> static string Normalize(string text)
> {
>     var b = new StringBuilder();
>     foreach (var c in text.Normalize(NormalizationForm.FormD))
>         if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
>     return b.ToString();
> }
> ```
>
> Esperado: Eduardo kept, Tulio kept (acentos ignorados), Bruna dropped, Carlos Rebolledo dropped, Speaker 1
> kept — "speaker" aparece na transcrição como rótulo, então só a verificação de palavras o deixa passar. É por isso
> que o Earshot também roda `GenericLabels`, que remove rótulos não importa o que a transcrição diga.

> 🧪 **Converse com um modelo de verdade**: se você baixou o modelo local do Earshot, a página de fundamentos tem um
> script PowerShell que inicia o `llama-server` em `127.0.0.1`, conta tokens e pede JSON
> ([Experimente](../02-fundamentals/05-language-models-local-and-api.md#parte-4--como-o-earshot-usa-cada-um)).

## Para ir mais fundo

- 📚 [llama.cpp](https://github.com/ggml-org/llama.cpp) — o motor que o Earshot roda localmente.
- 📚 [Hugging Face: chat templates](https://huggingface.co/docs/transformers/chat_templating).
- 📚 [Microsoft Learn: Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai).
- 📚 [JSON Schema](https://json-schema.org/).
- 📚 Documentação dos provedores: [Anthropic](https://docs.anthropic.com/), [OpenAI](https://platform.openai.com/docs),
  [Gemini](https://ai.google.dev/gemini-api/docs).
- Conceitos relacionados: [Inferência de redes neurais](neural-network-inference.md),
  [Quantização de modelos](model-quantization.md), [HTTP e servidores de loopback](http-and-loopback-servers.md),
  [Gerenciador de Credenciais](credential-manager.md).

## Autoavaliação

1. O que é um token, e por que limites e preços usam tokens em vez de caracteres?
   <details><summary>Resposta</summary>A unidade que um modelo lê e escreve (uma palavra ou um pedaço dela),
   produzida pelo próprio tokenizador do modelo. O trabalho e a memória do modelo crescem com o número de tokens,
   então a janela de contexto e os preços dos provedores são contados neles.</details>

2. Qual a diferença entre a mensagem system e a mensagem user nos pedidos do Earshot?
   <details><summary>Resposta</summary>A mensagem system contém as regras permanentes (campos, limites, idioma,
   "never invent", "only names actually said"); a mensagem user contém os dados: o contexto da reunião, o
   vocabulário e a transcrição.</details>

3. Por que o Earshot usa uma temperatura baixa (0.2) para o modelo local?
   <details><summary>Resposta</summary>Temperatura baixa faz o sampler quase sempre escolher o token mais provável:
   detalhes estáveis e factuais em vez de variações criativas.</details>

4. O modelo devolve `"people": ["Bruna"]` e Bruna só está no vocabulário. O que acontece?
   <details><summary>Resposta</summary>Ela é descartada: o `Parse` só mantém uma pessoa se uma palavra do nome com 3
   ou mais letras aparecer na transcrição (normalizada).</details>

5. Por que "a saída segue o JSON schema" não basta para confiar na resposta?
   <details><summary>Resposta</summary>O schema garante o formato, não a verdade: o assunto pode ser genérico, uma
   pessoa pode ter sido inventada, uma tag pode ser o nome de uma pessoa. O Earshot confere o conteúdo em
   código.</details>
