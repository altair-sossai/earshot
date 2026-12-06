# Reconhecimento de fala com o Whisper

[← Áudio do Windows e WASAPI](02-windows-audio-and-wasapi.md) · [Início](../README.md) · Próximo: [Diarização de falantes →](04-speaker-diarization.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Esta página ensina reconhecimento de fala do zero, usando o Whisper como exemplo, e depois mostra exatamente como
o Earshot o usa. O código é explicado classe por classe em [Transcrição](../03-modules/core-transcription.md).

> 📖 **Do zero:** [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) (o que é uma faixa de 16 kHz), depois
> [Espectrograma e escala mel](../08-concepts/spectrogram-and-mel.md) e
> [Inferência de redes neurais](../08-concepts/neural-network-inference.md).

## 1. O problema

A faixa de uma reunião é uma longa lista de números: 16 000 por segundo, cada um a pressão do ar no microfone
naquele instante ([Amostragem e PCM](../08-concepts/sampling-and-pcm.md)). Uma hora são 57,6 milhões de números.
Em algum lugar ali dentro, pessoas disseram palavras. O **reconhecimento automático de fala** (ASR, na sigla em
inglês) transforma esses números em texto.

É difícil porque:

- a mesma palavra nunca produz os mesmos números duas vezes (voz, velocidade, sotaque, microfone, sala);
- as palavras emendam umas nas outras, sem silêncio entre elas;
- há ruído, música, cliques de teclado, duas pessoas falando ao mesmo tempo;
- o sentido decide a grafia ("mas" / "mais", "concerto" / "conserto"), então o reconhecedor também precisa modelar
  a *língua*.

Sistemas mais antigos usavam peças separadas: um modelo acústico (sons → fonemas), um dicionário de pronúncia e um
modelo de língua. Sistemas modernos como o Whisper são **ponta a ponta** (*end-to-end*): uma única rede neural vai
do som ao texto.

## 2. O que é o Whisper

O **Whisper** é um modelo de reconhecimento de fala publicado pela OpenAI em 2022, com pesos abertos (licença MIT).
Foi treinado com cerca de 680 000 horas de áudio coletado da internet junto com as transcrições (o `large-v3`, mais
recente, usou mais). Como os dados são muito variados, ele lida razoavelmente bem com sotaques, ruído e ~100
línguas sem nenhum ajuste, e também consegue detectar a língua e produzir marcações de tempo (*timestamps*).

> 💡 **Analogia.** O Whisper é como um estenógrafo de tribunal que assistiu a uma quantidade enorme de TV com
> legendas. Ele anota muito bem o que ouve e conhece muitas línguas. Mas, quando a sala fica em silêncio, às vezes
> escreve o que costumava vir em seguida na TV ("Thanks for watching!", ou seja, "Obrigado por assistir!"). A
> analogia deixa de funcionar num ponto: o estenógrafo entende a reunião; o Whisper só prevê o texto provável.

### Por dentro: a arquitetura (transformer codificador–decodificador)

```mermaid
flowchart LR
    A["áudio<br/>16 kHz, 30 s"] --> B["espectrograma log-mel<br/>3000 quadros"]
    B --> C["codificador<br/>(transformer)"]
    C --> D["características do áudio<br/>1500 vetores"]
    D --> E["decodificador<br/>(transformer)"]
    P["prompt + tokens especiais<br/>&lt;|pt|&gt; &lt;|transcribe|&gt;"] --> E
    E --> F["próximo token<br/>(um de cada vez)"]
    F -- acrescentado --> E
    F --> G[texto + marcações de tempo]
```

1. **Entrada: 30 segundos de áudio a 16 kHz.** O Whisper sempre trabalha sobre uma janela de 30 segundos. Áudio
   mais curto é completado com silêncio; áudio mais longo é processado janela por janela.
2. **Espectrograma log-mel.** O áudio vira uma imagem de "quanta energia em cada altura, em cada momento": um
   quadro a cada 10 ms (cada um calculado sobre 25 ms de áudio), portanto 3000 quadros para 30 s, cada um com 80
   valores (128 no `large-v3`, a família padrão do Earshot). O eixo de frequência usa a **escala mel**, que espaça
   as alturas do jeito que a audição humana faz, e as energias ficam em escala logarítmica, do jeito que a
   intensidade é percebida. Veja [Espectrograma e escala mel](../08-concepts/spectrogram-and-mel.md).
3. **Codificador (encoder).** Duas camadas de convolução (a segunda reduz a resolução no tempo pela metade:
   3000 → 1500 posições) e depois uma pilha de blocos transformer. Um bloco **transformer** deixa cada posição
   "olhar" para todas as outras (autoatenção, *self-attention*) e misturar o que encontra. A saída são 1500
   vetores que descrevem o som.
4. **Decodificador (decoder).** Outra pilha de transformers, que escreve o texto **um token de cada vez**. A cada
   passo, olha para os tokens escritos até ali *e* para os 1500 vetores do codificador (atenção cruzada,
   *cross-attention*), e produz uma probabilidade para cada token seguinte possível. Um token é escolhido,
   acrescentado, e o decodificador roda de novo. Esse laço se chama decodificação **autorregressiva**.

### Por dentro: tokens e tokens especiais

O Whisper não escreve letras nem palavras inteiras; ele escreve **tokens**: pedaços de palavras de um vocabulário
de cerca de 51 000 entradas (*byte-pair encoding*: palavras frequentes são um token, palavras raras são vários).
"transcription" pode ser um token; "Braskem" será vários (`Br`, `ask`, `em`, *ilustrativo*). Em média, texto em
português ou inglês fica em torno de 3–4 caracteres por token, e é por isso que o Earshot estima o orçamento do
prompt em caracteres (veja [Por dentro: o prompt](#por-dentro-o-prompt)).

Além de texto, o vocabulário tem **tokens especiais** que guiam o decodificador. Uma transcrição começa assim
(sequência *ilustrativa*):

```
<|startofprev|> Braskem, SEFIN, Nota do Milhão.     ← the prompt (optional)
<|startoftranscript|> <|pt|> <|transcribe|>          ← start, language, task
<|0.00|> Bom dia a todos. <|2.40|>                   ← a segment with start and end timestamps
<|2.40|> Vamos começar pela integração. <|5.10|>
<|endoftext|>
```

(Nas anotações acima: o prompt, opcional; início, língua, tarefa; um segmento com marcações de tempo de início e
de fim.)

- **Token de língua** (`<|pt|>`, `<|en|>`...): quando a língua não é informada, o decodificador a prevê primeiro.
  Isso é a **detecção de língua**: vence o token de língua mais provável.
- **Token de tarefa**: `<|transcribe|>` (mesma língua) ou `<|translate|>` (para o inglês). O Earshot só
  transcreve.
- **Tokens de tempo** (`<|2.40|>`): o decodificador prevê tempos, em passos de 20 ms, entre os segmentos. Um
  **segmento** é o texto entre duas marcações de tempo: o que o Whisper.net devolve como um `SegmentData` com
  `Start`, `End` e `Text`.

### Por dentro: escolhendo o próximo token (greedy, beam search, temperatura)

A cada passo, o decodificador dá uma probabilidade para cada token. Como escolher?

| Estratégia | Como | Custo-benefício |
|---|---|---|
| **Greedy** (guloso) | Pega o token mais provável, sempre. | O mais rápido. Pode se encurralar sozinho. |
| **Beam search** (largura *k*) | Mantém as *k* melhores frases parciais a cada passo; estende cada uma; fica de novo com as *k* melhores; devolve a melhor completa. | Explora alternativas. Cerca de *k* vezes mais trabalho do decodificador. |
| **Amostragem com temperatura** | Sorteia de acordo com as probabilidades, achatadas por uma temperatura > 0. | Usada como *fallback* (plano B) quando a primeira tentativa parece ruim. |

**Fallback de temperatura.** A decodificação de referência do Whisper primeiro decodifica com temperatura 0
(determinística). Se o resultado parece quebrado (a mesma frase repetida sem parar, ou confiança muito baixa), ela
decodifica a janela de novo com uma temperatura maior (0,2, 0,4...), o que acrescenta aleatoriedade e pode
escapar do laço. O whisper.cpp implementa a mesma ideia com seus próprios limiares padrão; o Earshot mantém os
padrões do whisper.cpp e não os define.

**O que o Earshot escolheu:** greedy (`Transcription.BeamSize = 1`). O README relata: *"Beam search
(`Transcription.BeamSize = 5`) was about 40% slower with no better text, and now and then it dropped a phrase, so
the default is `1` (greedy)."* (o beam search ficou cerca de 40% mais lento sem texto melhor e, de vez em quando,
perdia uma frase, então o padrão é `1`, greedy; commit `aab6fad`, medido em reuniões reais).

### Por dentro: o prompt

O decodificador trata os tokens antes de `<|startoftranscript|>` como "texto que veio antes". A ideia é levar
adiante o texto da janela anterior, mas isso também funciona como uma **dica**: nomes que estão no prompt têm mais
chance de ser escritos daquele jeito. Esse é o **prompt inicial**.

Limites: o contexto de texto do decodificador é de 448 tokens, e o prompt pode usar no máximo a metade,
**224 tokens**. Um prompt mais longo é cortado **pelo começo** (o fim é mantido, por ser o mais próximo do áudio).
Portanto:

- coloque as palavras mais importantes no fim (o Earshot coloca o vocabulário depois do prompt inicial);
- mantenha-o curto: cerca de 600 caracteres (`VocabularyList.PromptBudgetCharacters`, estimado em ~3 caracteres
  por token).

O README também avisa: *"a long list of unrelated words can leak into short, unclear passages"* (uma lista longa
de palavras sem relação entre si pode vazar para trechos curtos e pouco claros). O prompt enviesa o decodificador;
com pouca evidência no áudio, ele pode escrever uma palavra do prompt que nunca foi dita.

### Tamanhos de modelo

O Whisper vem em vários tamanhos. Maior = mais preciso e mais lento. As contagens de parâmetros são do *model
card* da OpenAI:

| Tamanho | Parâmetros | Nomes no catálogo do Earshot | Tamanho do arquivo no catálogo do Earshot |
|---|---|---|---|
| tiny | 39 M | `tiny` | 78 MB |
| base | 74 M | `base`, `base-q5_1` | 148 MB / 60 MB |
| small | 244 M | `small`, `small-q5_1` | 488 MB / 190 MB |
| medium | 769 M | `medium`, `medium-q5_0` | 1,5 GB / 539 MB |
| large-v3 | 1 550 M | `large-v3`, `large-v3-q5_0` (**padrão**) | 3,1 GB / 1,1 GB |
| large-v3-turbo | 809 M | `large-v3-turbo`, `large-v3-turbo-q5_0` | 1,6 GB / 574 MB |

O **turbo** mantém o codificador grande, mas tem só 4 camadas no decodificador em vez de 32. Como a decodificação
roda uma vez por token e a codificação uma vez por janela, um decodificador menor deixa tudo muito mais rápido,
com uma pequena perda de precisão. O catálogo do Earshot o descreve como *"Near large-v3 accuracy, much faster.
Good for CPU-only machines."* (precisão próxima à do large-v3, muito mais rápido; bom para máquinas só com CPU).

As variantes `-q5_0` / `-q5_1` são **quantizadas**: cada peso é guardado em cerca de 5 bits em vez de 16. É por
isso que o `large-v3` (3,1 GB) vira o `large-v3-q5_0` (1,1 GB). Veja
[Quantização de modelos](../08-concepts/model-quantization.md). O README: *"The unquantized `large-v3` (3.1 GB)
wrote almost the same text as `large-v3-q5_0`, more slowly."* (o `large-v3` sem quantização escreveu quase o mesmo
texto que o `large-v3-q5_0`, só que mais devagar).

## 3. whisper.cpp e ggml

O código de referência da OpenAI é Python com PyTorch: grande para instalar e difícil de embarcar num `.exe` do
Windows. O **whisper.cpp** (de Georgi Gerganov) reimplementa a inferência do Whisper em C/C++ puro, sem Python. Ele
é construído sobre o **ggml**, uma pequena biblioteca de tensores do mesmo autor, que sabe rodar operações de redes
neurais (multiplicação de matrizes, atenção, convolução) em hardwares diferentes por meio de **backends**:

| Backend | Hardware | Observações |
|---|---|---|
| CPU | qualquer processador x64 | Usa instruções SIMD (AVX, AVX2) quando existem; há um build "sem AVX" para CPUs antigas |
| Vulkan | qualquer GPU moderna (NVIDIA, AMD, Intel) | Uma API gráfica/de computação de vários fabricantes; os drivers já vêm instalados com qualquer GPU |
| CUDA | só GPUs NVIDIA | A plataforma de computação da própria NVIDIA; a mais rápida na NVIDIA, precisa do runtime CUDA e das bibliotecas cuBLAS |

Veja [Runtimes de GPU: CUDA e Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md).

O whisper.cpp usa um formato próprio de arquivo de modelo: os **arquivos `.bin` do ggml**
(`ggml-large-v3-q5_0.bin`), que contêm os pesos (possivelmente quantizados), os filtros mel e o vocabulário do
tokenizador. O projeto whisper.cpp publica modelos convertidos no Hugging Face
(`huggingface.co/ggerganov/whisper.cpp`), e é para lá que `ModelInfo.DownloadUri` aponta.

O whisper.cpp também inclui uma etapa de **VAD** (detecção de atividade de voz) com o modelo **Silero VAD**
convertido para ggml (`ggml-silero-v6.2.0.bin`).

## 4. Whisper.net

O **Whisper.net** é um wrapper .NET em torno do whisper.cpp: classes C# que chamam a biblioteca nativa por meio de
[P/Invoke](../08-concepts/p-invoke.md). O Earshot usa a versão 1.9.1 (`Directory.Packages.props`). Suas peças:

| Tipo do Whisper.net | O que é | Onde o Earshot o usa |
|---|---|---|
| `WhisperFactory.FromPath(model, options)` | Carrega um arquivo de modelo uma vez; guarda os pesos (na GPU, se usada) | `WhisperTranscriber.EnsureLoaded` |
| `WhisperFactoryOptions` | `UseGpu`, `GpuDevice`, `UseFlashAttention` | `WhisperTranscriber.FactoryOptions` |
| `factory.CreateBuilder()` → `WhisperProcessorBuilder` | Configurações de decodificação: língua, prompt, beam search, threads | `BuildProcessor` |
| `WhisperProcessor.ProcessAsync(float[])` | Transcreve amostras; entrega `SegmentData` (início, fim, texto, língua) como um fluxo assíncrono | `TranscribeRegionsAsync` |
| `WhisperVadFactory` / `WhisperVadProcessor.DetectSpeech` | Silero VAD por meio do whisper.cpp | `CreateVadProcessor`, `DetectSpeech` |
| `RuntimeOptions.RuntimeLibraryOrder` | Quais builds nativos tentar, em ordem | `ConfigureRuntime` |
| `RuntimeOptions.LibraryPath` | Onde procurar `runtimes/<backend>/win-x64` | apontado para a pasta do CUDA quando ele está instalado |
| `RuntimeOptions.LoadedLibrary` | Qual build de fato carregou | `LoadedRuntime` |
| `Whisper.net.Logger.LogProvider` | As mensagens de log do whisper.cpp | lidas por `GpuDevices`, escritas no log do Earshot |
| `WhisperGgmlDownloader` | Baixa o modelo Silero | `ModelDownloader.DownloadVadAsync` |

### Por dentro: runtimes e como um deles é escolhido

O código nativo vem em pacotes NuGet separados, um por backend, cada um com um `whisper.dll` compilado para ele:
`Whisper.net.Runtime` (CPU), `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`. No disco, eles ficam como
`runtimes/<backend>/win-x64/whisper.dll`. Quando o primeiro modelo carrega, o Whisper.net percorre
`RuntimeLibraryOrder`; para cada backend, procura em algumas pastas (a pasta de `LibraryPath`, a pasta do
aplicativo...), confere se ele é suportado (no caso do CUDA, se o CUDA está disponível), tenta carregar a DLL e suas
dependências e **fica com a primeira que carregar**.

Uma DLL nativa, depois de carregada, permanece durante toda a vida do processo. Por isso o backend é escolhido
**uma vez por processo**.

```mermaid
flowchart TD
    S["Model.Runtimes<br/>Cuda, Vulkan, Cpu"] --> A{"CUDA instalado em models\cuda<br/>e as DLLs da NVIDIA carregam?"}
    A -- sim --> B["LibraryPath = models\cuda\whisper.dll"]
    A -- não --> C[só as pastas padrão]
    B --> D[tenta Cuda]
    C --> D
    D -- falha --> E[tenta Vulkan]
    E -- falha --> F["tenta Cpu (sempre acrescentado)"]
    D -- ok --> G[LoadedLibrary]
    E -- ok --> G
    F --> G
```

No Earshot:

- O `earshot.exe` já vem com os runtimes de **CPU e Vulkan**. O Vulkan funciona em qualquer GPU com driver
  atualizado.
- **O CUDA é opcional** (`earshot gpu install`): cerca de 550 MB baixados para a pasta de modelos, cada arquivo
  conferido contra um SHA-256 fixo. Ele é cerca de duas vezes mais rápido que o Vulkan na NVIDIA. README, uma
  reunião de 8 minutos com `large-v3-q5_0`:

  | Configuração | Tempo |
  |---|---|
  | GPU integrada (Intel UHD, Vulkan) | ~9 min |
  | RTX 3070 Laptop, Vulkan | 71 s |
  | RTX 3070 Laptop, CUDA | 37 s |

- **A CPU é sempre o último recurso** (`ConfigureRuntime` a acrescenta), então o Earshot nunca falha só porque
  nenhum runtime de GPU carregou.

### Por dentro: qual GPU

Um notebook muitas vezes tem duas GPUs: uma **integrada**, dentro do processador (Intel UHD, AMD Radeon Vega), que
divide a memória do sistema, e uma **dedicada** (NVIDIA GeForce), com memória própria e rápida. O Windows e o Vulkan
muitas vezes listam a integrada primeiro, como dispositivo 0, e o whisper.cpp usa o dispositivo 0 por padrão. A
tabela acima mostra o custo: ~9 min em vez de 71 s.

O Whisper.net não tem uma função para listar GPUs, mas o whisper.cpp as **imprime** ao carregar:

```
ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | bf16: 0 | warp size: 32
ggml_vulkan: 1 = NVIDIA GeForce RTX 3070 Laptop GPU (NVIDIA) | uma: 0 | fp16: 1 | bf16: 1 | matrix cores: NV_coopmat2
```

`uma: 1` (*unified memory architecture*, arquitetura de memória unificada) marca a GPU integrada. O Earshot lê
essas linhas (`GpuDevices`) e, se o dispositivo 0 for integrado e existir uma GPU dedicada, **carrega o modelo de
novo na dedicada**, uma vez por processo. `Model.GpuDevice` sobrepõe a escolha. Detalhes:
[Transcrição › ResolveGpuDevice](../03-modules/core-transcription.md#resolvegpudevice-gpu-dedicada-vs-integrada).

## 5. Silero VAD: pulando o silêncio

A faixa de uma reunião é quase toda silêncio: na faixa "Me" você fala talvez um terço do tempo (*ilustrativo*).
Mandar silêncio para o Whisper desperdiça tempo e convida a **alucinações**: o Whisper, treinado com vídeos
legendados, tende a escrever "Thanks for watching" ou "[Music]" no silêncio
([Alucinações e eco](../08-concepts/hallucinations-and-echo.md)).

Um **detector de atividade de voz** (VAD, na sigla em inglês) responde a uma pergunta mais simples que o ASR:
*alguém está falando neste quadro curto?* O **Silero VAD** é uma rede neural pequena (cerca de um megabyte, ordem de
grandeza *ilustrativa*) que produz uma probabilidade de fala para cada quadro curto de áudio a 16 kHz. Regras
transformam as probabilidades em intervalos. As configurações do Earshot (`WhisperTranscriber`):

| Configuração | Valor | Significado |
|---|---|---|
| limiar (threshold) | 0,5 | probabilidade ≥ 0,5 = fala |
| fala mínima (min speech) | 250 ms | trechos mais curtos são ignorados |
| silêncio mínimo (min silence) | 500 ms | uma pausa precisa durar isso para encerrar um intervalo |
| margem de fala (speech padding) | 200 ms | acrescentada em volta de cada intervalo |

Sem o arquivo do Silero (ou com `Model.UseVad = false`), o Earshot usa o `EnergySpeechDetector`: quadros de 30 ms
"altos o bastante" contam como fala. Veja [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md).

## 6. Como o Earshot usa o Whisper, passo a passo

```mermaid
sequenceDiagram
    participant P as SessionTranscriber
    participant T as WhisperTranscriber
    participant C as ChunkCache
    participant V as Silero VAD
    participant W as whisper.cpp
    P->>T: TranscribeTrackAsync(others.wav, "Others", useCache: true)
    T->>T: EnsureLoaded (runtime uma vez, escolha da GPU)
    T->>C: Load(others.wav.chunks.json, key)
    loop cada janela de 5 min
        T->>C: Window(i)?
        alt fora do cache
            T->>V: DetectSpeech(samples)
        end
    end
    T->>T: Pad 250 ms, Group (intervalo ≤ 1 s, ≤ 28 s)
    loop cada trecho
        T->>C: Chunk(start, end)?
        alt fora do cache
            T->>W: ProcessAsync(samples)
            W-->>T: segmentos
            T->>T: HallucinationFilter
            T->>C: SetChunk
        end
    end
    T-->>P: lista de TranscriptSegment
    P->>P: EchoFilter, diarização, TranscriptMerger
```

1. **Carregar o modelo**, uma vez por transcritor: ordem dos runtimes (uma vez por processo), GPU dedicada, flash
   attention. O log diz `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).`
2. **Encontrar a fala** em janelas de VAD de 5 minutos (janelas completas vão para o cache).
3. **Montar os trechos** (*chunks*): estender cada intervalo de fala em 250 ms, juntar intervalos a menos de 1 s um
   do outro, limitar a 28 s. Cada trecho cabe numa janela do Whisper (30 s). Trechos com menos de 1,2 s são
   completados com silêncio (*"whisper.cpp ignores inputs shorter than ~1 s"*: o whisper.cpp ignora entradas com
   menos de ~1 s).
4. **Transcrever cada trecho** com a língua (`Transcription.Language`, ou detecção com `auto`), o prompt (prompt
   inicial + vocabulário) e decodificação greedy. As marcações de tempo são deslocadas pelo início do trecho e
   limitadas ao fim dele.
5. **Descartar alucinações** (`HallucinationFilter`): segmentos inteiros que são frases prontas conhecidas.
6. **Guardar no cache** o resultado de cada trecho ao lado da faixa, com uma chave que inclui toda configuração
   que muda o texto.
7. No nível da reunião: **descartar o eco** (`EchoFilter`: linhas de "Me" que repetem "Others"), **diarizar**
   ([Diarização de falantes](04-speaker-diarization.md)) e **intercalar** as duas faixas pelo tempo.

### Transcrevendo enquanto grava

A cada 2 minutos de reunião (`RecordingEngine.LivePassInterval`), o `LiveTranscription` roda os mesmos passos sobre
o que já foi gravado, deixando de fora os últimos 30 segundos (`PcmTrackReader.LiveMargin`: a fala pode continuar
ali). Os resultados vão para o cache de trechos. Quando a reunião termina, a transcrição final encontra a maioria
dos trechos já pronta (início e fim batendo **exatamente**) e só roda o Whisper no resto. Commit `8679dc9`:
*"on a copy of a 22-minute meeting, 389 segments were identical, and the final pass took 6 s instead of 138 s."*
(numa cópia de uma reunião de 22 minutos, 389 segmentos ficaram idênticos e a passada final levou 6 s em vez de
138 s).

Só um modelo do Whisper fica na memória por vez: a passada ao vivo para antes da transcrição da própria reunião e
fica em pausa enquanto outra reunião está sendo transcrita. Mais em [Pipeline](../03-modules/core-pipeline.md).

### Por que essas escolhas

| Escolha | Motivo (fonte) |
|---|---|
| Modelo padrão `large-v3-q5_0` | Melhor precisão; texto quantizado ≈ não quantizado, mais rápido e 3× menor (README) |
| Decodificação greedy | Beam 5 foi ~40% mais lento, sem ser melhor, e às vezes perdia uma frase (README, commit `aab6fad`) |
| VAD antes do Whisper | Mais rápido (o silêncio é pulado) e menos alucinações |
| Trechos ≤ 28 s | Uma janela do Whisper por trecho |
| Preferir a GPU dedicada | ~9 min → 71 s em um notebook (commit `aab6fad`) |
| CUDA opcional | ~550 MB, grande demais para embarcar; ~2× mais rápido que o Vulkan na NVIDIA (README) |
| Vocabulário no prompt, por último | O Whisper mantém o fim de um prompt longo (comentário em `WhisperTranscriber.BuildPrompt`) |
| Cache com chave pelas configurações e pelos limites exatos do trecho | A transcrição feita durante a reunião é igual a uma feita depois dela (README) |

## 7. Limites para ter em mente

- **Alucinações** no silêncio ou no ruído: reduzidas pelo VAD e pelo filtro, não eliminadas.
- **Nomes e jargão**: o Whisper chuta; o vocabulário corrige os que você listar (README: "C-Fim" → "SEFIN").
- **Fala sobreposta**: o Whisper escreve um único fluxo de texto; duas pessoas ao mesmo tempo podem ser misturadas,
  ou uma delas pode sumir.
- **Troca de língua** (*code-switching*): com `auto`, cada trecho recebe uma língua; um trecho que mistura duas
  línguas pode ser escrito em uma só.
- **Marcações de tempo** são aproximadas (passos de 20 ms, e o modelo pode errar por mais que isso). É por isso que
  o `SpeakerAssigner` aceita uma tolerância de 1 segundo ao associar linhas a falantes.

## 🧪 Experimente

> 🧪 **Experimente.** Veja o catálogo de modelos e o estado da GPU do Earshot sem mexer nos seus dados reais.
> Aponte `EARSHOT_HOME` para uma pasta temporária (o Earshot passa então a usar uma configuração vazia lá):
>
> ```powershell
> $env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-study"
> earshot models list        # the catalog, sizes, which one is active
> earshot gpu                # NVIDIA driver found? CUDA installed? runtime order
> Remove-Item Env:EARSHOT_HOME
> ```
>
> Para ver uma transcrição de verdade, use um arquivo de áudio curto seu (não uma gravação de reunião) com o mesmo
> `EARSHOT_HOME` temporário: `earshot transcribe sample.m4a --model base-q5_1 --no-save --print`. Antes, ele baixa
> o modelo `base-q5_1`, de 60 MB, para a pasta temporária. Compare com `--model small-q5_1` para ver a diferença de
> precisão entre os tamanhos.

## Para ir mais fundo

- 📚 [Artigo do Whisper: "Robust Speech Recognition via Large-Scale Weak Supervision"](https://arxiv.org/abs/2212.04356)
- 📚 [Repositório e model card do OpenAI Whisper](https://github.com/openai/whisper)
- 📚 [whisper.cpp](https://github.com/ggml-org/whisper.cpp) e [ggml](https://github.com/ggml-org/ggml)
- 📚 [Modelos do whisper.cpp no Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- 📚 [Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Silero VAD](https://github.com/snakers4/silero-vad)
- 📚 [The Illustrated Transformer (Jay Alammar)](https://jalammar.github.io/illustrated-transformer/)

## Autoavaliação

1. Por que o Whisper sempre trabalha com janelas de 30 segundos, e como o Earshot se adapta a isso?
   <details><summary>Resposta</summary>O modelo foi treinado com entradas de 30 segundos: o codificador espera 3000 quadros de espectrograma. O Earshot corta a fala em trechos de no máximo 28 s, para que cada trecho caiba numa janela, e completa com silêncio os trechos com menos de 1,2 s.</details>
2. O que é um token, e por que o Earshot conta o prompt em caracteres?
   <details><summary>Resposta</summary>Um token é um pedaço de palavra do vocabulário do Whisper, de ~51 000 entradas. O prompt é limitado a 224 tokens; o Earshot não roda o tokenizador, então estima ~3 caracteres por token: cerca de 600 caracteres.</details>
3. Qual é a diferença entre decodificação greedy e beam search, e qual o Earshot usa?
   <details><summary>Resposta</summary>O greedy pega o token mais provável a cada passo; o beam search mantém várias frases candidatas e devolve a melhor completa. O Earshot usa greedy (BeamSize 1): o beam 5 foi cerca de 40% mais lento sem texto melhor.</details>
4. Como o Whisper detecta a língua?
   <details><summary>Resposta</summary>Depois do token de início, o decodificador prevê um token de língua (`<|pt|>`, `<|en|>`...); o mais provável é a língua detectada. Com `Language = "auto"`, o Earshot deixa cada trecho detectar a sua.</details>
5. Por que o Earshot roda um VAD antes do Whisper?
   <details><summary>Resposta</summary>Para pular o silêncio (mais rápido) e para evitar alucinações: o Whisper tende a escrever frases prontas como "Thanks for watching" quando recebe silêncio ou ruído.</details>
6. Qual é a diferença entre whisper.cpp, ggml e Whisper.net?
   <details><summary>Resposta</summary>O ggml é a biblioteca de tensores em C com backends de CPU/Vulkan/CUDA; o whisper.cpp implementa o Whisper sobre ela e define o formato de modelo `.bin`; o Whisper.net é o wrapper .NET que carrega a biblioteca nativa e expõe `WhisperFactory`, `WhisperProcessor` etc.</details>
7. Por que o Earshot não consegue trocar do Vulkan para o CUDA sem reiniciar?
   <details><summary>Resposta</summary>A biblioteca nativa do whisper é carregada uma vez por processo e continua carregada; o Whisper.net escolhe o backend nesse primeiro carregamento.</details>
8. O que o `large-v3-turbo` muda em relação ao `large-v3`?
   <details><summary>Resposta</summary>O decodificador tem 4 camadas em vez de 32 (809 M parâmetros em vez de 1 550 M). O decodificador roda uma vez por token, então o turbo é muito mais rápido, com precisão próxima à do large-v3.</details>
