# Transcrição (`Earshot.Core/Transcription`)

[← Áudio](core-audio.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Diarização →](core-diarization.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Transcription`](../../../../src/Earshot.Core/Transcription)

```
Transcription/
├── WhisperTranscriber.cs     ← ITranscriber + LiveTrackPass + WhisperTranscriber: VAD → trechos → Whisper → segmentos; escolha de runtime e GPU
├── SpeechRegions.cs          ← TimeRange + funções puras que ampliam, juntam e dividem intervalos de fala em trechos
├── EnergySpeechDetector.cs   ← detector de atividade de voz reserva (RMS por quadro de 30 ms) quando o Silero falta
├── ChunkCache.cs             ← me.wav.chunks.json: janelas de fala e textos de trechos já calculados
├── TranscriptSegment.cs      ← record TranscriptSegment + TranscriptLanguage (auto → "pt") + TranscriptMerger
├── HallucinationFilter.cs    ← descarta frases prontas que o Whisper "ouve" no silêncio ("Thanks for watching")
├── EchoFilter.cs             ← descarta linhas "Me" que repetem o que saiu dos alto-falantes
├── VocabularyList.cs         ← edita Transcription.Vocabulary; o orçamento de ~600 caracteres do prompt
├── ModelCatalog.cs           ← ModelInfo + a lista de modelos Whisper, nomes de arquivo, pastas, URLs de download
├── ModelDownloader.cs        ← baixa o Whisper, o Silero VAD e os dois modelos de diarização; continua um download interrompido
├── ModelRecommendation.cs    ← que modelo Whisper combina com este computador (a primeira execução não pergunta)
├── ModelRequirements.cs      ← RequiredModel + quais modelos uma configuração ainda precisa
├── ModelMover.cs             ← MovedModel + move a pasta de modelos (e CUDA, llama.cpp) para outro disco
├── GpuDevices.cs             ← GpuDevice + lê as GPUs do log do whisper.cpp; prefere uma GPU dedicada
├── CudaRuntime.cs            ← runtime CUDA opcional: baixar, verificar, instalar, preparar para carregar
└── ModelLoadLog.cs           ← a linha de log "Loaded model ... on runtime ...", escrita e interpretada
```

**Peças fora da pasta que participam da transcrição:**

| Peça | Onde | Papel |
|---|---|---|
| `SessionTranscriber` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Cria um `WhisperTranscriber` por reunião terminada, transcreve cada faixa com `useCache: true` e depois roda `EchoFilter`, diarização e `TranscriptMerger` ([Pipeline](core-pipeline.md)) |
| `LiveTranscription` | [`Pipeline/LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs) | Chama `PretranscribeAsync` em cada faixa que ainda está crescendo a cada 2 minutos de reunião (a cada 15 s com a detecção de tarefas ligada) |
| `RecordingEngine.TranscribeWhileRecording` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Decide quando uma passada ao vivo começa (`LivePassInterval` = 2 min, ou o ritmo que um companheiro pedir: [Detecção de tarefas](core-task-detection.md)) |
| `PcmTrackReader` | [`Audio/WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | Lê um WAV de 16 kHz, mono, 16 bits como amostras `float` por tempo; `LiveMargin` = 30 s ([Áudio](core-audio.md)) |
| `JsonCacheFile`, `CacheKey` | [`JsonCacheFile.cs`](../../../../src/Earshot.Core/JsonCacheFile.cs) | O arquivo de cache JSON por trás do `ChunkCache` e o hash das configurações ([Auxiliares compartilhados](core-shared.md)) |
| `HashedDownload` | [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs) | Grava um download em disco enquanto calcula seu SHA-256 |
| `ModelOptions`, `TranscriptionOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | As configurações `Model.*` e `Transcription.*` ([Configuração](core-configuration.md)) |
| `ConfigValidator` | [`Configuration/ConfigValidator.cs`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs) | Valida runtimes, threads, índice de GPU, beam size, idioma |
| Comandos da CLI | [`TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs), [`GpuCommands.cs`](../../../../src/Earshot.Cli/Commands/GpuCommands.cs), [`ModelsCommands.cs`](../../../../src/Earshot.Cli/Commands/ModelsCommands.cs), [`VocabularyCommands.cs`](../../../../src/Earshot.Cli/Commands/VocabularyCommands.cs) | `earshot transcribe`, `earshot gpu`, `earshot models`, `earshot vocabulary` ([CLI](cli-program-and-commands.md)) |
| `Ui.EnsureModelsAsync` | [`Earshot.Cli/Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs) | Oferece baixar o que `ModelRequirements` diz que falta |
| Testes | [`tests/Earshot.Tests/Transcription`](../../../../tests/Earshot.Tests/Transcription) | Veja [Testes](#testes) |

## Para que serve

Uma reunião deixa dois arquivos WAV: `me.wav` (o seu microfone) e `others.wav` (o que o computador tocou). Os dois
são de 16 kHz, mono, 16 bits. Este módulo transforma **uma dessas faixas em uma lista de frases com horário**:
`[00:03:12 → 00:03:15] Others: "Can we ship on Friday?"`.

Ele faz isso com o **Whisper**, uma rede neural de reconhecimento de fala, executada localmente pelo **whisper.cpp**
por meio do wrapper .NET **Whisper.net**. Sozinho, o Whisper seria lento e inventaria texto no silêncio, então o
módulo o envolve em várias camadas:

1. **Pular o silêncio.** Um detector de atividade de voz (Silero VAD, ou um detector simples de energia como
   reserva) encontra onde as pessoas falam. Só esses trechos vão para o Whisper.
2. **Cortar a fala em trechos (chunks)** de no máximo 28 segundos, porque o Whisper trabalha com janelas de 30
   segundos.
3. **Transcrever cada trecho** no melhor hardware disponível (CUDA, Vulkan ou CPU), na GPU dedicada quando um
   notebook também tem uma integrada.
4. **Limpar o texto:** descartar alucinações conhecidas ("Thanks for watching") e, no nível da reunião, descartar
   linhas "Me" que são só eco dos alto-falantes.
5. **Lembrar o que já foi feito** (`*.chunks.json`), de modo que uma reunião transcrita enquanto era gravada só
   precise transcrever os últimos minutos quando termina.

Em volta disso, o módulo também cuida dos **arquivos de modelo**: quais existem, onde ficam, como baixá-los,
como movê-los, e o runtime CUDA opcional.

> 📖 **Do zero:** [Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md),
> depois [Espectrograma e escala mel](../08-concepts/spectrogram-and-mel.md),
> [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md),
> [Inferência de redes neurais](../08-concepts/neural-network-inference.md),
> [Quantização de modelos](../08-concepts/model-quantization.md),
> [Runtimes de GPU: CUDA e Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md) e
> [Alucinações e eco](../08-concepts/hallucinations-and-echo.md). Para o áudio em si:
> [Amostragem e PCM](../08-concepts/sampling-and-pcm.md) e [RMS e decibéis](../08-concepts/rms-and-decibels.md).

## O fluxo de uma faixa

```mermaid
flowchart TD
    A["me.wav / others.wav<br/>16 kHz mono"] --> B[PcmTrackReader]
    B --> C{"janela de VAD de 5 min<br/>completa e em cache?"}
    C -- sim --> D[intervalos em cache]
    C -- não --> E{"Silero VAD<br/>disponível?"}
    E -- sim --> F[WhisperVadProcessor]
    E -- não --> G[EnergySpeechDetector]
    F --> H[intervalos de fala brutos]
    G --> H
    D --> H
    H --> I["SpeechRegions.Pad 250 ms"]
    I --> J["SpeechRegions.Group<br/>pausa ≤ 1 s, trecho ≤ 28 s"]
    J --> K{"trecho no<br/>ChunkCache?"}
    K -- sim --> L[segmentos em cache]
    K -- não --> M["WhisperProcessor<br/>(CUDA / Vulkan / CPU)"]
    M --> N[HallucinationFilter]
    N --> O[segmentos do trecho]
    O --> P[ChunkCache.SetChunk]
    L --> Q[lista de TranscriptSegment]
    O --> Q
```

Depois, no nível da reunião ([Pipeline](core-pipeline.md)): os segmentos das duas faixas → `EchoFilter` → diarização
([Diarização](core-diarization.md)) → `TranscriptMerger` → `TranscriptWriter` ([Saída](core-output.md)).

---

## `ITranscriber`

Arquivo: [`WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs), linhas 9–37.

A abstração da qual o pipeline depende. Os testes a substituem por fakes (`ScriptedTranscriber` em
`tests/Earshot.Tests/Support/Fakes.cs`), para que o pipeline possa ser testado sem um modelo.

```csharp
public interface ITranscriber : IDisposable
{
    string? LoadedRuntime { get; }

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken);

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken) =>
        TranscribeTrackAsync(wavPath, speaker, progress, cancellationToken);

    Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) => Task.FromResult(TimeSpan.Zero);

    async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken) =>
        new(await PretranscribeAsync(wavPath, cancellationToken), []);
}

public sealed record LiveTrackPass(TimeSpan Covered, IReadOnlyList<TranscriptSegment> Segments);
```

| Membro | Significado |
|---|---|
| `LoadedRuntime` | Nome do runtime nativo com que o whisper.cpp foi carregado (`"Cuda"`, `"Vulkan"`, `"Cpu"`...), gravado no cabeçalho da transcrição. |
| `TranscribeTrackAsync(..., cancellationToken)` | Transcreve uma faixa inteira, rotulando cada segmento com `speaker` ("Me", "Others"). |
| `TranscribeTrackAsync(..., useCache, ...)` | O mesmo, reaproveitando e preenchendo o `ChunkCache` da faixa. O **método padrão de interface** simplesmente ignora `useCache`, então fakes simples só precisam implementar a primeira sobrecarga. |
| `PretranscribeAsync(wavPath, ct)` | Transcreve para o cache o que já foi gravado de uma faixa que ainda cresce; devolve até onde chegou. Padrão: não faz nada (devolve zero). |
| `PretranscribeAsync(wavPath, speaker, margin, ct)` | O mesmo, deixando de fora só a última `margin` da faixa, e devolvendo também a fala até ali rotulada `speaker`: um `LiveTrackPass(Covered, Segments)`. É esta que a `LiveTranscription` chama; a detecção de tarefas lê os segmentos. Padrão: a primeira sobrecarga, sem segmentos, para que os fakes continuem funcionando. |

> 💡 **Analogia.** Métodos padrão de interface são como um formulário com alguns campos já preenchidos: uma nova
> implementação só preenche os campos que lhe interessam. A analogia deixa de funcionar quando o padrão está
> *errado* para uma implementação; aqui os padrões são seguros (sem cache, sem trabalho antecipado).

---

## `WhisperTranscriber`

Arquivo: [`WhisperTranscriber.cs`](../../../../src/Earshot.Core/Transcription/WhisperTranscriber.cs).

**O que é:** o único `ITranscriber` real. Ele mantém um modelo Whisper carregado (`WhisperFactory`) e um modelo
Silero VAD carregado (`WhisperVadFactory`) enquanto existir.

**Quem o cria:**

- `SessionTranscriber.For(...)`: `() => new WhisperTranscriber(options.Model, options.Transcription)`, uma
  *factory*, então cada reunião terminada ganha uma instância nova (e lê as configurações daquele momento).
- `LiveTranscription`: a mesma factory, com uma instância mantida durante toda a reunião sendo gravada.
- `TranscribeCommand` (`earshot transcribe <file>`): uma instância para um arquivo.

Como o modelo é grande (cerca de 1 GB no padrão), o pipeline garante que só **um** modelo Whisper esteja
carregado por vez: a passada ao vivo para antes da transcrição final da mesma reunião (commit `8679dc9`:
*"Only one Whisper model is loaded at a time: the live pass pauses whenever another meeting is being
transcribed, and stops before the meeting's own transcription."*).

### Constantes

```csharp
private static readonly TimeSpan VadWindow = TimeSpan.FromMinutes(5);
private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(1);
private static readonly TimeSpan MaxChunk = TimeSpan.FromSeconds(28);
private static readonly TimeSpan Padding = TimeSpan.FromMilliseconds(250);
private static readonly TimeSpan MinChunk = TimeSpan.FromSeconds(1.2);

// How Silero VAD tells speech from silence.
private const float VadThreshold = 0.5f;
private static readonly TimeSpan VadMinSpeech = TimeSpan.FromMilliseconds(250);
private static readonly TimeSpan VadMinSilence = TimeSpan.FromMilliseconds(500);
private static readonly TimeSpan VadSpeechPadding = TimeSpan.FromMilliseconds(200);
```

| Constante | Valor | Por quê |
|---|---|---|
| `VadWindow` | 5 min | A faixa é analisada pelo VAD em fatias de 5 minutos. Uma fatia completa sempre dá o mesmo resultado, então ela vai para o cache e uma faixa que cresce nunca é analisada duas vezes. Também limita a memória: 5 min × 16 000 amostras/s × 4 bytes = ~19 MB de `float` por fatia. |
| `MaxGap` | 1 s | Dois intervalos de fala mais próximos que isso são juntados em um trecho só (uma pausa curta dentro de uma frase). |
| `MaxChunk` | 28 s | Nenhum trecho é mais longo. O Whisper olha para **janelas de 30 segundos**; 28 s mantém cada trecho dentro de uma janela, com folga (veja [Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)). |
| `Padding` | 250 ms | Somado antes e depois de cada intervalo de fala, para que uma palavra cortada pelo VAD ou por um limite de janela seja mantida. |
| `MinChunk` | 1.2 s | Um trecho mais curto é completado com silêncio: *"whisper.cpp ignores inputs shorter than ~1 s"* (comentário no código). |
| `VadThreshold` | 0.5 | O Silero dá uma probabilidade de fala por quadro; ≥ 0.5 conta como fala. |
| `VadMinSpeech` | 250 ms | Rajadas mais curtas não são fala (um clique, uma tosse). |
| `VadMinSilence` | 500 ms | Um silêncio precisa durar isso para encerrar um intervalo de fala. |
| `VadSpeechPadding` | 200 ms | A margem do próprio Silero em volta de cada intervalo. |

### Estado estático (um por processo)

```csharp
// Once per process: the native library loads once, the GPU is picked once, the CUDA hint is given once.
private static readonly Lock RuntimeGate = new();
private static bool _runtimeConfigured;
private static int? _autoGpuDevice;
private static bool _cudaHintShown;
```

O `whisper.dll` nativo só pode ser carregado **uma vez por processo**: depois disso, a escolha de runtime (CUDA,
Vulkan, CPU) fica fixa até o Earshot reiniciar. Por isso a configuração do runtime, a GPU escolhida
automaticamente e a dica "você poderia instalar o CUDA" ficam em campos `static` protegidos por um único `Lock`
(o tipo `System.Threading.Lock` do .NET 9+, usado com a instrução `lock`).

### Campos de instância

| Campo | Significado |
|---|---|
| `_model` (`ModelOptions`) | Configurações `Model.*`: nome/caminho, runtimes, GPU, threads, VAD ligado/desligado. |
| `_transcription` (`TranscriptionOptions`) | Configurações `Transcription.*`: idioma, prompt, vocabulário, beam size, filtro de alucinações. |
| `_factory` (`WhisperFactory?`) | O modelo Whisper carregado. `null` até `EnsureLoaded`. |
| `_vadFactory` (`WhisperVadFactory?`) | O modelo Silero carregado, criado na primeira vez que é preciso. |
| `_vadUnavailable` | Marcado quando o Silero falta ou falhou ao carregar, para que o aviso seja registrado só uma vez e o detector de energia seja usado dali em diante. |
| `LoadedRuntime` | Definido por `EnsureLoaded` a partir de `RuntimeOptions.LoadedLibrary`. |
| `ModelPath` | `ModelCatalog.ResolvePath(_model)`. |

### `TranscribeTrackAsync` (o ponto de entrada)

```csharp
public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken)
{
    EnsureLoaded();
    using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
    var cache = useCache ? ChunkCache.Load(wavPath, CacheKey()) : null;
    try
    {
        var regions = DetectSpeech(reader, cache);
        var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress, cancellationToken);
        Log.Info($"Track '{Path.GetFileName(wavPath)}': {reader.Duration:hh\\:mm\\:ss} audio, {regions.Count} speech chunk(s)" +
                 (reused > 0 ? $", {reused} already transcribed while recording." : "."));
        return segments;
    }
    finally
    {
        cache?.Save();
    }
}
```

Linha por linha:

1. `EnsureLoaded()` carrega o modelo (uma vez por instância). Lança `FileNotFoundException` quando o arquivo do
   modelo falta, com o comando que resolve.
2. `PcmTrackReader.OpenWhisperTrack` abre o WAV e **lança exceção se ele não for de 16 kHz**, 16 bits, mono. O
   Whisper só aceita 16 kHz; `earshot transcribe` converte outros arquivos antes (`WavFile.ConvertToWhisperFormat`).
3. O cache só é carregado quando pedido (`SessionTranscriber` sempre pede; `earshot transcribe` nunca pede).
   `CacheKey()` é um hash de todas as configurações que mudam o texto: um cache feito com outras configurações
   volta vazio.
4. `DetectSpeech` → a lista de trechos (`TimeRange`s).
5. `TranscribeRegionsAsync` → os segmentos, e quantos trechos vieram do cache.
6. A linha de log diz quantos trechos foram reaproveitados: a prova visível de que a transcrição ao vivo
   funcionou.
7. `finally { cache?.Save(); }`: mesmo com cancelamento ou erro, os trechos feitos até ali são gravados. Uma
   reunião interrompida no desligamento retoma sem refazê-los.

A sobrecarga sem `useCache` chama esta com `useCache: false`.

### `PretranscribeAsync` (durante a gravação)

```csharp
public async Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) =>
    (await PretranscribeAsync(wavPath, "", PcmTrackReader.LiveMargin, cancellationToken)).Covered;

public async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken)
{
    EnsureLoaded();
    using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
    var cache = ChunkCache.Load(wavPath, CacheKey());
    try
    {
        var stable = reader.Duration - margin;
        var regions = DetectSpeech(reader, cache).Where(r => r.End <= stable).ToList();
        var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress: null, cancellationToken);
        // ... Log.Debug of new chunks
        return new LiveTrackPass(stable > TimeSpan.Zero ? stable : TimeSpan.Zero, segments);
    }
    finally
    {
        cache.Save();
    }
}
```

- A faixa **ainda está sendo escrita** pelo gravador. O `PcmTrackReader` a abre com
  `FileShare.ReadWrite | FileShare.Delete` e lê só até onde a última atualização do cabeçalho WAV cobre.
- `stable = Duration − margin`, por padrão `LiveMargin` (30 s). Trechos que terminam nos últimos 30 segundos ficam
  de fora: a pessoa pode ainda estar falando, e mais áudio poderia fazer o trecho terminar em outro ponto. O
  comentário em `LiveMargin` diz que ela é *"longer than the gap, padding and chunk length that decide where a
  transcription chunk ends"* (1 s + 0.25 s + 28 s < 30 s).
- Com a detecção de tarefas ligada (`TaskDetection.FastMargin`), a margem é de 3 s, então a fala é transcrita assim
  que termina com uma pausa curta. Um trecho cortado de outro jeito ali não corresponde no fim (veja
  [`ChunkCache`](#chunkcache)) e é transcrito de novo: a transcrição final é a mesma.
- O cache guarda texto sem rótulos de quem fala. A sobrecarga de dois argumentos passa `""`; a `LiveTranscription`
  passa "Me" / "Others" quando um companheiro lê as falas. A passada final os rotula de qualquer forma.
- O resultado: `Covered` (até onde a faixa está pronta) alimenta `LiveTranscription.Covered`; `Segments` (todos os
  segmentos transcritos até ali, reaproveitados do cache ou novos) alimentam a transcrição ao vivo da detecção de
  tarefas.

Medido no commit `8679dc9`: *"on a copy of a 22-minute meeting, 389 segments were identical, and the final
pass took 6 s instead of 138 s."*

### `CacheKey` (o que torna válido um trecho em cache)

```csharp
private string CacheKey() => Earshot.Core.CacheKey.For(
    Path.GetFileName(ModelPath),
    new FileInfo(ModelPath).Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
    _transcription.Language.ToLowerInvariant(),
    BuildPrompt(_transcription),
    _transcription.BeamSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    _transcription.FilterHallucinations ? "filter" : "raw",
    _model.UseVad && File.Exists(ModelCatalog.VadPath(_model)) ? "silero" : "energy");
```

`CacheKey.For` junta as strings com o separador de unidade `\u001f`, calcula o SHA-256 e guarda 16 caracteres
hexadecimais. Tudo o que pode mudar o texto está ali: o modelo (nome **e tamanho**, então um arquivo baixado de
novo ou substituído conta como diferente), o idioma, o prompt completo (prompt inicial + vocabulário), o beam size,
o filtro de alucinações e o tipo de VAD. **Não** estão ali: o runtime e a GPU. Espera-se que o texto seja o mesmo
em CUDA, Vulkan ou CPU; pequenas diferenças numéricas entre eles são aceitas.

> ⚠️ **Atenção.** Acrescentar uma nova configuração que muda a saída do Whisper (digamos, uma temperatura) sem
> incluí-la em `CacheKey()` faria o Earshot reaproveitar trechos feitos com o valor antigo.

### `TranscribeRegionsAsync` (trecho por trecho)

```csharp
var segments = new List<TranscriptSegment>();
var reused = 0;
WhisperProcessor? processor = null;
try
{
    for (var i = 0; i < regions.Count; i++)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var region = regions[i];
        if (cache?.Chunk(region, speaker) is { } cached)
        {
            segments.AddRange(cached);
            reused++;
            progress?.Report((i + 1d) / regions.Count);
            continue;
        }

        processor ??= BuildProcessor();
        var samples = reader.Read(region.Start, region.Duration);

        var minSamples = (int)(MinChunk.TotalSeconds * reader.SampleRate);
        if (samples.Length < minSamples)
        {
            Array.Resize(ref samples, minSamples); // whisper.cpp ignores inputs shorter than ~1 s
        }

        var chunk = new List<TranscriptSegment>();
        await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
        {
            var text = segment.Text.Trim();
            if (_transcription.FilterHallucinations && HallucinationFilter.IsHallucination(text))
            {
                continue;
            }

            var segmentEnd = region.Start + segment.End;
            chunk.Add(new TranscriptSegment(region.Start + segment.Start, segmentEnd > region.End ? region.End : segmentEnd, speaker, text, segment.Language));
        }

        segments.AddRange(chunk);
        cache?.SetChunk(region, chunk);
        progress?.Report((i + 1d) / regions.Count);
    }
}
finally
{
    if (processor is not null)
    {
        await processor.DisposeAsync();
    }
}
```

Linha por linha:

- `ThrowIfCancellationRequested()` a cada trecho: cancelar (desligamento, reunião descartada) para entre um
  trecho e outro. Dentro de um trecho, o token também é passado para `ProcessAsync`.
- **Acerto no cache:** `cache.Chunk(region, speaker)` só devolve segmentos se foi salvo um trecho com
  **exatamente** o mesmo início e fim (em ticks). Os segmentos voltam rotulados com o `speaker` atual.
- `processor ??= BuildProcessor()`: o `WhisperProcessor` (as configurações de decodificação + o estado do
  whisper.cpp) é construído sob demanda. Quando todos os trechos vêm do cache, o Whisper nem chega a rodar.
- `reader.Read(region.Start, region.Duration)`: acesso aleatório por tempo.
- **Trechos curtos:** `Array.Resize` estende o array com zeros (silêncio) até 1.2 s.
- `ProcessAsync` é um `IAsyncEnumerable<SegmentData>`: o Whisper.net entrega cada segmento assim que o
  whisper.cpp o termina. `segment.Start`/`End` são **relativos ao trecho**, por isso `region.Start` é somado.
- O fim é **limitado** ao fim do trecho: os timestamps do Whisper podem passar do áudio real (por exemplo, entrar
  no preenchimento com zeros).
- `segment.Language` é o idioma que o whisper.cpp usou neste trecho (útil com `Language = "auto"`).
- As alucinações são descartadas **antes** de irem para o cache, então o cache guarda o texto já filtrado (é por
  isso que `FilterHallucinations` está na chave do cache).
- `cache?.SetChunk(region, chunk)` é chamado **mesmo quando `chunk` está vazio**: "transcrito, nada dito" também
  é lembrado, para que um trecho silencioso não seja tentado de novo.
- `finally`: o processor segura memória nativa e precisa ser liberado (`DisposeAsync`).
- Depois do laço, `if (regions.Count == 0) progress?.Report(1);`: uma faixa silenciosa ainda reporta 100%.

### `BuildProcessor` (configurações de decodificação)

```csharp
var builder = _factory!.CreateBuilder();
builder = string.Equals(_transcription.Language, "auto", StringComparison.OrdinalIgnoreCase)
    ? builder.WithLanguageDetection()
    : builder.WithLanguage(_transcription.Language.ToLowerInvariant());
var prompt = BuildPrompt(_transcription);
if (prompt is not null)
{
    builder = builder.WithPrompt(prompt);
}

if (_transcription.BeamSize > 1)
{
    builder = builder.WithBeamSearchSamplingStrategy(beam => beam.WithBeamSize(_transcription.BeamSize));
}

if (_model.Threads > 0)
{
    builder = builder.WithThreads(_model.Threads);
}

return builder.Build();
```

- **Idioma:** `"auto"` → o Whisper detecta o idioma (de cada trecho, já que cada trecho é uma chamada separada);
  caso contrário, o código ISO o força. Forçar é mais confiável quando você sabe o idioma; o automático lida com
  reuniões que trocam de idioma.
- **Prompt:** o prompt inicial + o vocabulário (veja `BuildPrompt`).
- **Beam size:** só é definido quando > 1. Com 1, o Whisper.net mantém sua estratégia padrão **gulosa** (greedy).
  Por que greedy é o padrão: *"Beam search (`Transcription.BeamSize = 5`) was about 40% slower with no better
  text, and now and then it dropped a phrase"* (README, "Accuracy and speed"; commit `aab6fad`).
- **Threads:** só quando definido; 0 deixa o padrão do Whisper.net.
- Todo o resto (fallback de temperatura, limiar de ausência de fala...) fica nos padrões do whisper.cpp.

### `DetectSpeech` (encontrando os trechos)

```csharp
var raw = new List<TimeRange>();
var windowSamples = (int)(VadWindow.TotalSeconds * reader.SampleRate);
WhisperVadProcessor? processor = null;
var vadTried = false;

try
{
    var index = 0;
    for (long start = 0; start < reader.SampleCount; start += windowSamples, index++)
    {
        // A complete window always gives the same speech: keep it, so a growing track is analysed once.
        var complete = start + windowSamples <= reader.SampleCount;
        if (complete && cache?.Window(index) is { } known)
        {
            raw.AddRange(known);
            continue;
        }

        if (!vadTried)
        {
            processor = CreateVadProcessor();
            vadTried = true;
        }

        var samples = reader.Read(start, windowSamples);
        var offset = TimeSpan.FromSeconds((double)start / reader.SampleRate);
        var found = new List<TimeRange>();
        if (processor is not null)
        {
            foreach (var vad in processor.DetectSpeech(samples))
            {
                found.Add(new TimeRange(offset + vad.Start, offset + vad.End));
            }
        }
        else
        {
            found.AddRange(EnergySpeechDetector.Detect(samples, reader.SampleRate, offset));
        }

        if (complete)
        {
            cache?.SetWindow(index, found);
        }

        raw.AddRange(found);
    }
}
finally
{
    processor?.Dispose();
}

// Pad before grouping so words cut at a window/VAD boundary are kept.
return SpeechRegions.Group(SpeechRegions.Pad(raw, Padding, reader.Duration), MaxGap, MaxChunk);
```

Linha por linha:

- O laço percorre a faixa em **janelas de 5 minutos** (`windowSamples` = 4 800 000 amostras a 16 kHz).
- `complete`: a janela está totalmente gravada. Só janelas completas vão para o cache. A última janela, parcial,
  de uma faixa que cresce é analisada de novo a cada passada (ela tem mais áudio a cada vez).
- `vadTried`: o processor do VAD é criado no máximo uma vez por chamada, e só se alguma janela não estiver no
  cache.
- `processor.DetectSpeech(samples)`: o Silero devolve intervalos relativos à janela; `offset` os torna absolutos.
- Sem Silero → `EnergySpeechDetector.Detect`.
- No fim: **ampliar e depois agrupar**. A margem (250 ms) faz com que intervalos que encostam em um limite de
  janela se sobreponham, e `Group` os junta de novo em um trecho só. Sem ampliar antes, uma palavra dividida
  exatamente em 5:00.000 poderia virar dois trechos de meia palavra.

**Exemplo resolvido** (tempos *ilustrativos*). O Silero encontra `[10.0–14.0]`, `[14.6–20.0]`, `[45.0–46.0]`:

| Etapa | Intervalos |
|---|---|
| brutos | 10.0–14.0, 14.6–20.0, 45.0–46.0 |
| `Pad` 0.25 s | 9.75–14.25, 14.35–20.25, 44.75–46.25 |
| `Group` pausa ≤ 1 s, duração ≤ 28 s | **9.75–20.25** (pausa de 0.1 s, duração de 10.5 s), **44.75–46.25** (pausa de 24.5 s) |
| `TranscribeRegionsAsync` | o trecho 2 tem 1.5 s ≥ 1.2 s, não é completado com zeros |

### `CreateVadProcessor`

```csharp
if (!_model.UseVad || _vadUnavailable)
{
    return null;
}

try
{
    if (_vadFactory is null)
    {
        var vadPath = ModelCatalog.VadPath(_model);
        if (!File.Exists(vadPath))
        {
            Log.Warning("Silero VAD model not found; using the energy-based detector. Run 'earshot models download' to fetch it.");
            _vadUnavailable = true;
            return null;
        }

        _vadFactory = WhisperVadFactory.FromPath(vadPath);
    }

    return _vadFactory.CreateBuilder()
        .WithThreshold(VadThreshold)
        .WithMinSpeechDuration(VadMinSpeech)
        .WithMinSilenceDuration(VadMinSilence)
        .WithSpeechPadding(VadSpeechPadding)
        .Build();
}
catch (Exception ex)
{
    Log.Error("Could not load the VAD model; using the energy-based detector.", ex);
    _vadUnavailable = true;
    return null;
}
```

- `Model.UseVad = false` → detector de energia sempre.
- Arquivo ausente ou erro ao carregar → aviso/erro **uma vez** (`_vadUnavailable`), detector de energia dali em
  diante. A transcrição nunca falha por causa do VAD.
- O Silero roda pelo suporte a VAD do próprio whisper.cpp (`WhisperVadFactory`, arquivo de modelo
  `ggml-silero-v6.2.0.bin`), não pelo ONNX.

### `BuildPrompt` (prompt inicial + vocabulário)

```csharp
public static string? BuildPrompt(TranscriptionOptions transcription)
{
    var words = transcription.Vocabulary.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    var parts = new List<string>();
    if (!string.IsNullOrWhiteSpace(transcription.InitialPrompt))
    {
        parts.Add(transcription.InitialPrompt.Trim());
    }

    if (words.Count > 0)
    {
        parts.Add(string.Join(", ", words) + ".");
    }

    return parts.Count == 0 ? null : string.Join(" ", parts);
}
```

O prompt é um texto que o Whisper "já ouviu" antes do áudio. Ele puxa a grafia na direção das palavras que contém.
O comentário XML explica a ordem: *"Whisper keeps only the end of a long prompt, so the vocabulary goes
last."* Exemplo do teste `Prompt_is_the_initial_prompt_then_the_vocabulary`:

- `InitialPrompt = "  Reunião sobre NFS-e.  "`, `Vocabulary = ["Braskem", " SEFIN ", "", "braskem", "Nota do Milhão"]`
- → `"Reunião sobre NFS-e. Braskem, SEFIN, Nota do Milhão."` (espaços aparados, vazios descartados, `braskem`
  removido como duplicata sem diferenciar maiúsculas, a primeira grafia mantida).

Ele é `public static` porque `VocabularyList.IsTooLong` e `earshot vocabulary` medem o seu tamanho.

### `EnsureLoaded` (carregando o modelo)

```csharp
if (_factory is not null)
{
    return;
}

var path = ModelPath;
if (!File.Exists(path))
{
    throw new FileNotFoundException($"Whisper model not found at '{path}'. Run 'earshot models download {_model.Name}'.", path);
}

ConfigureRuntime(_model);
int? chosen;
lock (RuntimeGate)
{
    chosen = _autoGpuDevice;
}

var device = _model.GpuDevice >= 0 ? _model.GpuDevice : chosen ?? 0;
_factory = WhisperFactory.FromPath(path, FactoryOptions(device));
LoadedRuntime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
device = ResolveGpuDevice(path, device);

var gpu = _model.UseGpu ? GpuDevices.Name(device) : null;
Log.Info(ModelLoadLog.Message(Path.GetFileName(path), LoadedRuntime, gpu));
SuggestCudaOnce();
```

1. Já carregado → nada a fazer.
2. Arquivo do modelo ausente → um erro claro com a solução.
3. `ConfigureRuntime` (uma vez por processo): ordem dos runtimes, preparação do CUDA, gancho de log.
4. Em qual GPU começar: o `Model.GpuDevice` do usuário, se definido (≥ 0); senão o dispositivo escolhido antes
   neste processo (`_autoGpuDevice`); senão 0.
5. `WhisperFactory.FromPath` carrega o modelo. **É aqui que o whisper.cpp carrega o `whisper.dll` pela primeira
   vez** e escreve no log a sua lista de GPUs, que `GpuDevices.Observe` lê (veja `ConfigureRuntime`).
6. `RuntimeOptions.LoadedLibrary` diz qual runtime realmente carregou.
7. `ResolveGpuDevice` pode recarregar o modelo em uma GPU melhor (abaixo).
8. A linha de log `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).`
   é escrita por `ModelLoadLog.Message`; `earshot gpu` a lê de volta depois.
9. `SuggestCudaOnce` pode registrar no log a dica do CUDA.

### `ResolveGpuDevice` (GPU dedicada vs integrada)

```csharp
private int ResolveGpuDevice(string path, int device)
{
    if (!_model.UseGpu || _model.GpuDevice >= 0)
    {
        return device;
    }

    int preferred;
    lock (RuntimeGate)
    {
        _autoGpuDevice ??= GpuDevices.PreferredIndex(GpuDevices.Snapshot()) ?? 0;
        preferred = _autoGpuDevice.Value;
    }

    if (preferred != device)
    {
        _factory!.Dispose();
        device = preferred;
        _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
    }

    return device;
}
```

**O problema.** Notebooks costumam listar a GPU integrada (Intel UHD, parte da CPU, que divide a memória do
sistema) como dispositivo 0 e a GPU dedicada (NVIDIA) como dispositivo 1. O whisper.cpp usa o dispositivo 0 por
padrão. Medido no commit `aab6fad`: *"an 8-minute meeting went from ~9 min on an Intel UHD to 71 s on the RTX 3070
with Vulkan."*

**A solução.** O Whisper.net não tem API para listar GPUs. Mas o whisper.cpp as **registra no log** enquanto
carrega o modelo. Então:

1. O primeiro carregamento acontece no dispositivo 0 (ainda não conhecemos a lista).
2. Durante esse carregamento, `GpuDevices` coleta os dispositivos do log.
3. `PreferredIndex`: se o dispositivo 0 é integrado e existe um dedicado, escolhe o dedicado.
4. Se ele for diferente do dispositivo recém-carregado, **libera e carrega de novo** no certo. Isso custa um
   carregamento extra, uma vez por processo: as instâncias seguintes já começam em `_autoGpuDevice`.

O usuário pode contornar tudo isso com `Model.GpuDevice` ≥ 0, ou desligar a GPU com `Model.UseGpu = false`.

Por que a leitura e a escrita de `_autoGpuDevice` acontecem sob `RuntimeGate`: commit `dd1a897` — *"Before, a
second model loading alongside the first could stay on device 0 (often the integrated GPU)."* Com `??=` sob o
lock, a primeira instância a chegar ali decide, e qualquer outra instância que tenha carregado em outro
dispositivo se muda.

### `SuggestCudaOnce`

```csharp
if (!_model.UseGpu || LoadedRuntime == "Cuda" || !_model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase))
{
    return;
}

lock (RuntimeGate)
{
    if (_cudaHintShown || CudaRuntime.IsInstalled(_model) || !CudaRuntime.HasNvidiaDriver())
    {
        return;
    }

    _cudaHintShown = true;
}

Log.Info("NVIDIA GPU found: 'earshot gpu install' adds the CUDA runtime, about twice as fast as Vulkan.");
```

Mostra a dica só quando: a GPU está ligada, o CUDA não é o runtime carregado, o usuário não removeu `Cuda` de
`Model.Runtimes`, o CUDA não está instalado e existe um driver NVIDIA (`nvcuda.dll` carrega). Uma vez por processo.

### `FactoryOptions`

```csharp
private WhisperFactoryOptions FactoryOptions(int device) => new()
{
    UseGpu = _model.UseGpu,
    GpuDevice = device,
    UseFlashAttention = _model.UseGpu && _model.FlashAttention,
};
```

Flash attention é uma forma mais rápida de calcular as camadas de atenção na GPU, com o mesmo resultado ("faster,
same text", segundo o comentário de documentação da configuração). Só se aplica na GPU.

### `ConfigureRuntime` (ordem dos runtimes, uma vez por processo)

```csharp
lock (RuntimeGate)
{
    // The native library can only be loaded once per process.
    if (_runtimeConfigured)
    {
        return;
    }

    if (model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase) && CudaRuntime.Prepare(model))
    {
        RuntimeOptions.LibraryPath = CudaRuntime.LoaderPath(model);
    }

    var order = model.Runtimes
        .Select(r => Enum.TryParse<RuntimeLibrary>(r, ignoreCase: true, out var lib) ? lib : (RuntimeLibrary?)null)
        .OfType<RuntimeLibrary>()
        .Distinct()
        .ToList();
    if (!order.Contains(RuntimeLibrary.Cpu))
    {
        order.Add(RuntimeLibrary.Cpu);
    }

    RuntimeOptions.RuntimeLibraryOrder = order;

    // whisper.cpp and the library loader explain here why a runtime (e.g. CUDA) was skipped.
    Whisper.net.Logger.LogProvider.AddLogger((level, message) =>
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            GpuDevices.Observe(message);
            var name = level.ToString();
            var important = name.Contains("Error", StringComparison.OrdinalIgnoreCase) || name.Contains("Warn", StringComparison.OrdinalIgnoreCase);
            Log.Write(important ? LogLevel.Warning : LogLevel.Debug, "whisper: " + message.Trim());
        }
    });
    _runtimeConfigured = true;
}
```

1. **Preparação do CUDA.** Se `Cuda` está na lista e o `earshot gpu install` colocou o runtime na pasta de
   modelos, `CudaRuntime.Prepare` carrega as DLLs da NVIDIA e `RuntimeOptions.LibraryPath` aponta o Whisper.net
   para essa pasta. O Whisper.net então encontra ali `runtimes/cuda/win-x64/whisper.dll`.
2. **A ordem.** `Model.Runtimes` (padrão `["Cuda", "Vulkan", "Cpu"]`) vira o `RuntimeLibraryOrder` do
   Whisper.net. Nomes desconhecidos são pulados (o validador já os rejeita). **A CPU é sempre acrescentada por
   último**, então uma máquina sem nenhum runtime de GPU ainda transcreve.
3. **O gancho de log.** Toda mensagem de log nativa vai para `GpuDevices.Observe` (para conhecer as GPUs) e para
   o log do Earshot: erros e avisos como avisos, o resto em nível Debug. `EARSHOT_LOG_LEVEL=Debug` mostra por que
   um runtime foi pulado (commit `aab6fad`).

O Whisper.net então tenta cada runtime na ordem e fica com o primeiro que carregar. O `earshot.exe` da release
traz os runtimes de CPU e Vulkan (pacotes `Whisper.net.Runtime` e `Whisper.net.Runtime.Vulkan` em
[`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj)); o pacote CUDA só é incluído em builds
feitos com `-p:EarshotCuda=true`, porque o CUDA é grande demais para distribuir (veja `CudaRuntime`).

```mermaid
sequenceDiagram
    participant T as WhisperTranscriber
    participant C as CudaRuntime
    participant W as Carregador do Whisper.net
    participant G as GpuDevices
    T->>C: Prepare(model)
    C-->>T: true se instalado e as DLLs da NVIDIA carregam
    T->>W: RuntimeLibraryOrder = Cuda, Vulkan, Cpu
    T->>W: WhisperFactory.FromPath(model, device 0)
    W->>W: tenta Cuda → falha? tenta Vulkan → ok
    W-->>G: linhas de log "ggml_vulkan: 0 = Intel... uma: 1"
    W-->>T: LoadedLibrary = Vulkan
    T->>G: PreferredIndex(Snapshot())
    G-->>T: 1 (dedicada)
    T->>W: dispose, FromPath(model, device 1)
    T->>T: Log "Loaded model ... on runtime Vulkan (NVIDIA ...)"
```

### `Dispose`

Libera `_factory` e `_vadFactory` (os dois seguram memória nativa: os pesos do modelo, na GPU quando há uma em
uso). O `SessionTranscriber` usa `using var transcriber = transcriberFactory();`, então o modelo é liberado quando
a transcrição da reunião termina.

---

## `TimeRange` e `SpeechRegions`

Arquivo: [`SpeechRegions.cs`](../../../../src/Earshot.Core/Transcription/SpeechRegions.cs).

```csharp
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Duration => End - Start;
}
```

Um `readonly record struct`: um tipo de valor pequeno com igualdade por valor, de modo que
`[Range(1, 4), Range(10, 12.5)]` possa ser comparado com `Assert.Equal` nos testes. Usado pelo VAD, pelo cache de
trechos e pelo `VoiceTeacher`.

`SpeechRegions` é estática e pura (sem I/O), o que a torna fácil de testar.

### `Group(ranges, maxGap, maxLength)`

```csharp
foreach (var range in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
{
    if (current is { } c && range.Start - c.End <= maxGap && range.End - c.Start <= maxLength)
    {
        current = new TimeRange(c.Start, range.End > c.End ? range.End : c.End);
        continue;
    }

    if (current is { } done)
    {
        result.Add(done);
    }

    current = range;
}
// ... add the last one
// A single VAD range can itself be longer than maxLength: split it.
return result.SelectMany(range => Split(range, maxLength)).ToList();
```

- Intervalos vazios ou invertidos são descartados; o resto é ordenado pelo início.
- Um intervalo entra no trecho atual quando a pausa é ≤ `maxGap` **e** o trecho resultante continua ≤ `maxLength`.
  Intervalos sobrepostos dão uma pausa negativa, então sempre se juntam (se forem curtos o bastante).
- `range.End > c.End ? range.End : c.End` trata um intervalo contido no atual.
- Um único intervalo mais longo que `maxLength` (alguém falando por um minuto sem uma pausa de 500 ms) é cortado em
  pedaços por `Split`: o teste `Splits_ranges_longer_than_max_length` transforma 0–70 s em 0–30, 30–60, 60–70 com
  `maxLength` de 30 s.

### `Pad(ranges, padding, duration)`

Soma `padding` dos dois lados, limitado a `[0, duration]`, e descarta intervalos que ficaram vazios.

| Método | Puro? | Propósito |
|---|---|---|
| `Group` | sim | juntar intervalos próximos, limitar a duração |
| `Pad` | sim | ampliar intervalos, limitar à faixa |
| `Split` (privado) | sim | cortar um intervalo longo em pedaços de `maxLength`, o último mais curto |

> ⚠️ **Atenção.** `Split` corta em tempos fixos, possivelmente no meio de uma palavra. O Whisper pode então
> embaralhar a palavra no corte. É raro (exige 28 s sem uma pausa de 500 ms) e aceito.

---

## `EnergySpeechDetector`

Arquivo: [`EnergySpeechDetector.cs`](../../../../src/Earshot.Core/Transcription/EnergySpeechDetector.cs).

O VAD reserva: sem modelo, só volume. Usado quando o Silero falta ou está desligado, e pelo `VoiceTeacher` para
encontrar a fala dentro de uma linha da transcrição ([Diarização](core-diarization.md#voiceproblem-voicelesson-e-voiceteacher)).

```csharp
public static IReadOnlyList<TimeRange> Detect(ReadOnlySpan<float> samples, int sampleRate, TimeSpan offset, float threshold = 0.01f)
{
    var frameSize = sampleRate * FrameMilliseconds / 1000;   // 30 ms → 480 samples at 16 kHz
    // ...
    for (var frame = 0; frame < frames; frame++)
    {
        var slice = samples.Slice(frame * frameSize, frameSize);
        var sum = 0d;
        foreach (var sample in slice)
        {
            sum += sample * sample;
        }

        var rms = Math.Sqrt(sum / frameSize);
        if (rms >= threshold)
        {
            speechStartFrame ??= frame;
        }
        else if (speechStartFrame is { } startFrame)
        {
            ranges.Add(ToRange(startFrame, frame, frameSize, sampleRate, offset));
            speechStartFrame = null;
        }
    }
    // a range still open at the end is closed at the last frame
}
```

- Divide as amostras em quadros de 30 ms (480 amostras a 16 kHz).
- Calcula o **RMS** (raiz da média dos quadrados) de cada quadro: o "volume médio". As amostras são floats em
  [−1, 1]; `0.01` equivale a cerca de −40 dBFS (20·log10(0.01)). Veja [RMS e decibéis](../08-concepts/rms-and-decibels.md).
- Uma sequência de quadros altos é um intervalo. Amostras finais que não completam um quadro inteiro são ignoradas.
- *"Conservative: it prefers keeping a bit of silence over dropping speech"* (comentário de documentação).
  Qualquer ruído acima de −40 dBFS conta como fala, então o Whisper recebe mais áudio do que com o Silero, e mais
  chances de alucinar. Esse é um dos motivos de o `HallucinationFilter` existir.

O teste `Detects_a_loud_region_with_offset` verifica que um segundo alto em 301–302 s (com offset de 300 s) é
encontrado com precisão de um quadro.

---

## `ChunkCache`

Arquivo: [`ChunkCache.cs`](../../../../src/Earshot.Core/Transcription/ChunkCache.cs).

**O que é:** a memória do que já foi calculado para uma faixa, salva ao lado dela como
`me.wav.chunks.json` / `others.wav.chunks.json`. Dois tipos de entrada:

| Entrada | Chave | Valor | Gravada quando |
|---|---|---|---|
| Janela | índice de uma janela de VAD de 5 minutos **completa** | os intervalos de fala brutos encontrados nela | `DetectSpeech` analisou uma janela completa |
| Trecho | `Start` e `End` exatos (ticks) | os segmentos (início, fim, texto, idioma), sem speaker | um trecho foi transcrito (mesmo sem texto) |

```csharp
public static ChunkCache Load(string wavPath, string key) => new(JsonCacheFile<CacheData>.Load(PathFor(wavPath), key, "transcription"));

public IReadOnlyList<TranscriptSegment>? Chunk(TimeRange range, string speaker) =>
    Data.Chunks.FirstOrDefault(c => c.Start == range.Start.Ticks && c.End == range.End.Ticks) is { } chunk
        ? chunk.Segments.Select(s => new TranscriptSegment(TimeSpan.FromTicks(s.Start), TimeSpan.FromTicks(s.End), speaker, s.Text, s.Language)).ToList()
        : null;
```

### As regras de reaproveitamento

1. **Mesmas configurações ou nada.** `JsonCacheFile.Load` compara a `Key` guardada com a `CacheKey()` atual.
   Diferente → o cache inteiro é tratado como vazio (e sobrescrito no próximo salvamento). Um arquivo ilegível
   (JSON corrompido) também conta como vazio, com um aviso.
2. **Correspondência exata do trecho.** Um trecho só é reaproveitado se existir um trecho com o *mesmo* início e
   fim em ticks (1 tick = 100 ns). Teste: `Range(0.75, 4.3)` não corresponde a um `Range(0.75, 4.25)` salvo.
3. **Só janelas completas.** Uma janela de VAD parcial nunca é salva.
4. **Resultados vazios contam.** `Chunk` devolve uma lista vazia (não `null`) para um trecho transcrito sem texto.
5. **Gravado só quando muda.** `Save()` grava (de forma atômica, por meio de um arquivo temporário) só quando
   `SetWindow` ou `SetChunk` foi chamado desde o último salvamento. Uma falha ao gravar só custa tempo depois: ela
   é registrada no log, nunca lançada.

Por que a correspondência exata é segura: se a passada ao vivo e a passada final encontram a mesma fala, elas
produzem os mesmos trechos e o texto é idêntico. Se algo difere (mais áudio mudou onde um trecho termina), o
trecho simplesmente não corresponde e o Whisper roda de novo. O README declara o objetivo: *"reused only when it
matches exactly, so the transcript is the same as one made after the meeting."*

O formato do arquivo é fixado por um teste (`The_file_keeps_its_format_and_is_written_only_when_something_changed`):

```json
{"Key":"k","Windows":[{"Index":0,"Ranges":[[10000000,40000000]]}],"Chunks":[{"Start":10000000,"End":40000000,"Segments":[{"Start":10000000,"End":20000000,"Text":"Oi.","Language":"pt"}]}]}
```

| Membro | Propósito |
|---|---|
| `PathFor(wav)` | `wav + ".chunks.json"` |
| `ChunkCount` | número de trechos guardados (testes) |
| `Window(index)` / `SetWindow(index, ranges)` | ler / substituir os intervalos de uma janela |
| `Chunk(range, speaker)` / `SetChunk(range, segments)` | ler / substituir os segmentos de um trecho |
| `Save()` | gravar se mudou |
| `CacheData`, `CachedWindow`, `CachedChunk`, `CachedSegment` | formatos JSON privados (ticks como `long`) |

---

## `TranscriptSegment`, `TranscriptLanguage`, `TranscriptMerger`

Arquivo: [`TranscriptSegment.cs`](../../../../src/Earshot.Core/Transcription/TranscriptSegment.cs).

### `TranscriptSegment`

```csharp
public sealed record TranscriptSegment(TimeSpan Start, TimeSpan End, string Speaker, string Text, string? Language = null);
```

Uma linha de transcrição antes da formatação. Imutável: o pipeline troca quem fala com `segment with { Speaker = ... }`.
`Language` é o código ISO que o Whisper usou para aquele segmento.

### `TranscriptLanguage.Resolve`

Com `Language = "auto"`, o cabeçalho da transcrição diria `language: auto`, o que não informa nada. Desde o commit
`1473a1c` ele diz o idioma em que **a maior parte do texto** foi escrita:

```csharp
return segments
    .Where(s => !string.IsNullOrWhiteSpace(s.Language))
    .GroupBy(s => s.Language!.Trim().ToLowerInvariant())
    .OrderByDescending(g => g.Sum(s => s.Text.Length))
    .Select(g => g.Key)
    .FirstOrDefault() ?? configured;
```

Ponderado por caracteres, não por número de segmentos, então muitos "Ok." em inglês não vencem frases longas em
português (teste `Auto_reports_the_language_most_of_the_text_is_in`). Um idioma configurado sempre vence.

### `TranscriptMerger.Merge(segments, joinGap)`

```csharp
foreach (var segment in segments.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.Start).ThenBy(s => s.Speaker, StringComparer.Ordinal))
{
    var text = segment.Text.Trim();
    if (result.Count > 0 && result[^1] is var last && last.Speaker == segment.Speaker && segment.Start - last.End <= joinGap)
    {
        result[^1] = last with { End = segment.End > last.End ? segment.End : last.End, Text = $"{last.Text} {text}" };
        continue;
    }

    result.Add(segment with { Text = text });
}
```

Intercala as duas faixas pelo horário de início (empates desfeitos pelo nome de quem fala, para que a ordem seja
determinística) e junta segmentos consecutivos da mesma pessoa a menos de `joinGap` de distância (2 s no
`SessionTranscriber` e no `TranscribeCommand`) em um parágrafo só. Segmentos em branco são descartados.

---

## `HallucinationFilter`

Arquivo: [`HallucinationFilter.cs`](../../../../src/Earshot.Core/Transcription/HallucinationFilter.cs).

O Whisper foi treinado com vídeos da internet que tinham legendas. No silêncio ou no ruído, às vezes ele "ouve" as
frases prontas desses dados: encerramentos de YouTube, créditos de legenda. Veja
[Alucinações e eco](../08-concepts/hallucinations-and-echo.md).

```csharp
// Only unambiguous signatures: short real utterances ("obrigado", "thank you", "tchau") are
// common at the end of meetings and must be kept.
private static readonly HashSet<string> KnownPhrases = new(StringComparer.Ordinal)
{
    // English
    "thank you for watching", "thanks for watching", "please subscribe", "subscribe to the channel",
    "like and subscribe", "music", "silence", "applause",
    // Portuguese
    "obrigado por assistir", "obrigada por assistir", "legendas pela comunidade amara org",
    "inscreva se no canal", "se inscreva no canal", "musica", "silencio", "aplausos",
    // Spanish
    "gracias por ver", "subtitulos realizados por la comunidad de amara org", "suscribete al canal",
};

private static readonly string[] KnownFragments = ["amara org", "legendas pela comunidade", "subtitulos realizados por"];

public static bool IsHallucination(string text)
{
    var normalized = Normalize(text);
    return normalized.Length == 0 ||
           KnownPhrases.Contains(normalized) ||
           KnownFragments.Any(fragment => normalized.Contains(fragment, StringComparison.Ordinal));
}
```

Três regras: um segmento é descartado quando (1) não tem nenhuma letra ou dígito (`"..."`, `"  "`), (2) todo o seu
texto normalizado é uma frase conhecida, ou (3) contém, em qualquer ponto, um fragmento de crédito de legenda. Uma
frase conhecida *dentro* de uma frase real mais longa é mantida: só segmentos inteiros são comparados.

### `Normalize`

```csharp
// Lowercase, strip accents and punctuation, collapse whitespace.
var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
// ... skip NonSpacingMark characters (the accents), keep letters and digits, turn every run of anything else into one space
```

`NormalizationForm.FormD` separa `"ç"` em `"c"` + uma cedilha combinante; descartar os caracteres
`NonSpacingMark` remove os acentos. Teste: `"  Música, E... AÇÃO! "` → `"musica e acao"`. `"[Música]"` →
`"musica"`, uma frase conhecida. `"Amara.org"` → `"amara org"`, um fragmento. O `EchoFilter` reaproveita
`Normalize` (ele é `internal`).

---

## `EchoFilter`

Arquivo: [`EchoFilter.cs`](../../../../src/Earshot.Core/Transcription/EchoFilter.cs).

Sem fones de ouvido, o microfone capta os outros participantes vindos dos alto-falantes. Aí a mesma frase está nas
duas faixas, e a transcrição a mostraria duas vezes: uma como "Others", outra como "Me".

```csharp
private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1.5);
private const double SimilarityThreshold = 0.6;

public static IReadOnlyList<TranscriptSegment> Remove(IReadOnlyList<TranscriptSegment> segments, string meLabel, string othersLabel)
{
    var others = segments.Where(s => s.Speaker == othersLabel).Select(s => (Segment: s, Words: Words(s.Text))).ToList();
    if (others.Count == 0)
    {
        return segments;
    }

    return segments.Where(segment =>
    {
        if (segment.Speaker != meLabel)
        {
            return true;
        }

        var words = Words(segment.Text);
        return !others.Any(other =>
            segment.Start <= other.Segment.End + Tolerance &&
            other.Segment.Start <= segment.End + Tolerance &&
            Similarity(words, other.Words) >= SimilarityThreshold);
    }).ToList();
}

internal static double Similarity(IReadOnlyCollection<string> me, IReadOnlyCollection<string> others)
{
    if (me.Count == 0)
    {
        return 0;
    }

    var set = others.ToHashSet(StringComparer.Ordinal);
    return (double)me.Count(set.Contains) / me.Count;
}
```

Um segmento "Me" é descartado quando algum segmento "Others":

1. **se sobrepõe a ele no tempo**, com 1.5 s de tolerância de cada lado (`a.Start ≤ b.End + 1.5 s` e
   `b.Start ≤ a.End + 1.5 s`), e
2. **diz (quase) as mesmas palavras**: pelo menos 60% das palavras de "Me" (normalizadas) aparecem no segmento
   "Others".

Só segmentos "Me" são descartados: a faixa de loopback ("Others") é o original limpo.

**Exemplo resolvido** (do teste `Drops_me_segments_that_repeat_what_others_said_at_the_same_time`):

- Others (2–8 s): "O cliente precisa de uma integração com a API de pagamentos **a fim** de janeiro."
- Me (2–8 s): "O cliente precisa de uma integração com a API de pagamentos **no final** de janeiro."
- Me tem 15 palavras; 13 delas (todas menos `no`, `final`) estão no conjunto de Others → 13/15 ≈ 0.87 ≥ 0.6 →
  descartado.
- Me (10–12 s): "Perfeito, eu cuido disso." → nenhum segmento Others sobreposto → mantido.

A medida é assimétrica de propósito: ela pergunta "a *minha* linha está contida na deles?", então um eco que só
pegou parte de uma frase longa ainda é removido.

O `SessionTranscriber` só o executa quando `Transcription.RemoveEcho` está ligado (padrão), sobre os rótulos
genéricos (antes de a diarização renomear "Others").

> ⚠️ **Atenção.** Uma resposta curta e real de "Me" que repete a outra pessoa no mesmo momento ("Sim." enquanto ela
> diz "Sim.") corresponde 100% e também é descartada. É uma troca aceita para remover o eco.

---

## `VocabularyList`

Arquivo: [`VocabularyList.cs`](../../../../src/Earshot.Core/Transcription/VocabularyList.cs).

Edita `Transcription.Vocabulary`: palavras que o Whisper deve escrever exatamente como estão (nomes de clientes,
sistemas, siglas). A CLI (`earshot vocabulary add/remove`) e o app a usam.

```csharp
/// Whisper reads at most 224 prompt tokens and keeps the end of a longer prompt. Portuguese and English text
/// averages roughly 3 characters per token, so past this many characters the first words start to be ignored.
public const int PromptBudgetCharacters = 600;
```

**O orçamento.** O decodificador de texto do Whisper tem um contexto de 448 tokens e aceita no máximo metade dele
(224) como prompt. Um token é um pedaço de palavra. O Earshot não roda um tokenizador para contar tokens; ele
estima ~3 caracteres por token, daí os 600 caracteres. `IsTooLong` compara o prompt completo (`BuildPrompt`, então
o prompt inicial também conta) com esse orçamento.

| Método | O que faz |
|---|---|
| `Parse(arguments)` | Cada argumento é um termo; vírgulas separam vários em um argumento; espaços internos colapsados; vazios descartados. `["Braskem, SEFIN", "  Nota   do Milhão ", ",", "NFS-e"]` → `["Braskem", "SEFIN", "Nota do Milhão", "NFS-e"]`. |
| `Add(transcription, terms)` | Acrescenta termos novos (verificação sem diferenciar maiúsculas). Um termo existente escrito de outro jeito é **reescrito** com a nova grafia. Devolve o que mudou. |
| `Remove(transcription, terms)` | Remove sem diferenciar maiúsculas; devolve as grafias guardadas que foram removidas. |
| `IsTooLong(transcription)` | `BuildPrompt(...).Length > 600`. |

O vocabulário passa a valer "from the next meeting, with no restart" (README): cada `WhisperTranscriber` lê
`options.Transcription` quando é criado, e o `LiveConfig` troca a seção `Transcription` quando o arquivo de
configuração muda ([Configuração](core-configuration.md)).

---

## `ModelInfo` e `ModelCatalog`

Arquivo: [`ModelCatalog.cs`](../../../../src/Earshot.Core/Transcription/ModelCatalog.cs).

```csharp
public sealed record ModelInfo(string Name, string FileName, string Size, string Description)
{
    public Uri DownloadUri => new($"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{FileName}");
}
```

O catálogo lista os modelos ggml oficiais do whisper.cpp no Hugging Face:

| Nome | Arquivo | Tamanho | Descrição (do código) |
|---|---|---|---|
| `large-v3-q5_0` (**padrão**) | `ggml-large-v3-q5_0.bin` | 1.1 GB | Best accuracy, quantized. Recommended with a GPU. |
| `large-v3-turbo-q5_0` | `ggml-large-v3-turbo-q5_0.bin` | 574 MB | Near large-v3 accuracy, much faster. Good for CPU-only machines. |
| `large-v3-turbo` | `ggml-large-v3-turbo.bin` | 1.6 GB | Turbo, not quantized. |
| `large-v3` | `ggml-large-v3.bin` | 3.1 GB | Best accuracy, not quantized (needs lots of memory). |
| `medium-q5_0` | `ggml-medium-q5_0.bin` | 539 MB | Medium model, quantized. |
| `medium` | `ggml-medium.bin` | 1.5 GB | Medium model. |
| `small-q5_1` | `ggml-small-q5_1.bin` | 190 MB | Small and fast, lower accuracy. |
| `small` | `ggml-small.bin` | 488 MB | Small model. |
| `base-q5_1` | `ggml-base-q5_1.bin` | 60 MB | Very fast, for testing. |
| `base` | `ggml-base.bin` | 148 MB | Very fast, for testing. |
| `tiny` | `ggml-tiny.bin` | 78 MB | Fastest, lowest accuracy. |

"q5_0" / "q5_1" significam **quantizado** para cerca de 5 bits por peso: veja
[Quantização de modelos](../08-concepts/model-quantization.md). O README relata que o `large-v3` não quantizado
*"wrote almost the same text as `large-v3-q5_0`, more slowly."*

Ele também nomeia os outros arquivos de modelo:

| Constante | Arquivo | Origem |
|---|---|---|
| `VadFileName` | `ggml-silero-v6.2.0.bin` | baixado pelo `WhisperGgmlDownloader` do Whisper.net |
| `SegmentationFileName` | `pyannote-segmentation-3-0.onnx` | `huggingface.co/csukuangfj/sherpa-onnx-pyannote-segmentation-3-0` (MIT) |
| `SpeakerEmbeddingFileName` | `wespeaker_en_voxceleb_resnet34.onnx` | release do sherpa-onnx no GitHub (CC BY 4.0) |

| Método | O que devolve |
|---|---|
| `Find(name)` | O modelo pelo nome no catálogo **ou** pelo nome do arquivo, sem diferenciar maiúsculas. |
| `Directory(options)` | `Model.Directory` (variáveis de ambiente expandidas, tornado absoluto) ou `%LOCALAPPDATA%\Earshot\models` (`EarshotPaths.ModelsDir`, que segue `EARSHOT_HOME`). |
| `ResolvePath(options)` | `Model.Path`, se definido (um modelo personalizado em qualquer lugar), senão o arquivo do catálogo na pasta. Um nome desconhecido vira `ggml-<name>.bin`, então um modelo com fine-tuning colocado na pasta funciona. |
| `FilePath`, `VadPath`, `SegmentationPath`, `SpeakerEmbeddingPath` | Arquivos na pasta de modelos. |
| `DiarizationModelsPresent(options)` | Os dois arquivos ONNX existem. |
| `IsModelFile(fileName)` | Todo arquivo que o Earshot baixa para a pasta (incluindo os modelos de detalhes via `DetailsCatalog`, e qualquer `ggml-*.bin`). Usado pelo `ModelMover`. Arquivos `*.partial` **não** são arquivos de modelo. |

---

## `ModelDownloader`

Arquivo: [`ModelDownloader.cs`](../../../../src/Earshot.Core/Transcription/ModelDownloader.cs).

| Método | Origem | Segurança |
|---|---|---|
| `DownloadAsync(model, destination, progress, ct)` | `ModelInfo.DownloadUri` | Grava em `destination.partial` via `HashedDownload.ToStreamAsync`, continuando o que já está lá; confere o número de bytes com o `Content-Length`; depois `File.Move` para o lugar final. |
| `DownloadDiarizationModelsAsync(model, ct, progress)` | `SegmentationUri`, `SpeakerEmbeddingUri` | Pula arquivos já presentes; cada um como acima. |
| `DownloadVadAsync(destination, ct)` | `WhisperGgmlDownloader.Default.GetGgmlSileroVadModelAsync(SileroVadType.V6_2_0)` | `.partial` e depois move, sempre do começo. |

**Um download interrompido continua.** O arquivo `.partial` fica no disco. A tentativa seguinte o abre, volta 1 MB
(`ResumeOverlap`: uma queda de energia pode deixar o fim sem gravar) e pede o resto com `Range: bytes=<start>-`.
Se o servidor responde com o arquivo inteiro (sem `206 Partial Content`, ou a partir de outro ponto), ele recomeça, e
também com `416`, que significa que o arquivo no disco é maior que o verdadeiro. Uma conexão que cai, ou que fica muda
por 60 segundos, ou um arquivo que acaba antes da hora é uma `DownloadInterruptedException`: "trying again is enough"
(basta tentar de novo).

**Dois Earshots dividem um download.** O app e o gravador podem precisar do mesmo modelo ao mesmo tempo. Quem abre o
`.partial` (só para si: `FileShare.Read | FileShare.Delete`) baixa; o outro recebe uma violação de compartilhamento,
registra "... is already being downloaded: waiting for it" e olha de novo a cada 500 ms, mostrando o progresso do
primeiro pelo tamanho do arquivo. Quando o modelo aparece, ele retorna; quando o primeiro desistiu, ele assume e
continua. O arquivo pronto é renomeado ainda aberto, então ninguém consegue pegá-lo no meio do caminho.

O padrão `.partial` garante que um download cancelado ou que falhou nunca deixe um arquivo truncado com o nome real
(que então "existiria" e falharia ao carregar). `ModelCatalog.IsModelFile` ignora arquivos `.partial`, e o teste
`Move_transfers_models_and_leaves_everything_else` verifica que `ggml-tiny.bin.partial` fica intocado em uma
mudança de pasta.

> ⚠️ **Atenção.** Ao contrário do `CudaRuntime`, esses downloads **não** são conferidos contra hashes SHA-256
> fixados: `DownloadAsync` calcula o hash (o `HashedDownload` sempre calcula), mas o ignora, e o download do VAD
> nem confere o tamanho. Eles confiam no HTTPS e na origem. Veja as constatações em
> [Pontos de atenção](../06-security-and-privacy/02-points-of-attention.md).

---

## `ModelRecommendation`

Arquivo: [`ModelRecommendation.cs`](../../../../src/Earshot.Core/Transcription/ModelRecommendation.cs).

A primeira execução do app não pergunta que modelo usar: `ForThisComputer()` responde. Com uma placa de vídeo de pelo
menos 3,5 GB de memória própria ("a 4 GB card reports a little less than 4 GB") é o `large-v3-q5_0`, o mais preciso;
senão, o `large-v3-turbo-q5_0`, quase tão preciso e várias vezes mais rápido. A memória é lida do registro, onde o
driver de cada placa a escreve (`HardwareInformation.qwMemorySize`; vale a maior placa); quando não dá para ler, o
modelo mais rápido é a escolha segura. `HasStrongGraphics()` é a mesma pergunta para o modelo dos resumos.

---

## `RequiredModel` e `ModelRequirements`

Arquivo: [`ModelRequirements.cs`](../../../../src/Earshot.Core/Transcription/ModelRequirements.cs). Commit `a224991`:
*"one rule for which models a configuration still needs"*, compartilhada pelo banner do app e pela linha de comando.

```csharp
public enum RequiredModel { Whisper, Vad, Diarization, Details }   // in download order
```

```csharp
public static IReadOnlyList<RequiredModel> Missing(EarshotOptions options)
{
    var missing = new List<RequiredModel>();
    if (options.Transcription.Enabled && IsMissing(options, RequiredModel.Whisper)) missing.Add(RequiredModel.Whisper);
    if (options.Transcription.Enabled && options.Model.UseVad && IsMissing(options, RequiredModel.Vad)) missing.Add(RequiredModel.Vad);
    if (UsesDiarization(options) && IsMissing(options, RequiredModel.Diarization)) missing.Add(RequiredModel.Diarization);
    if (options.Details.Generate && !options.Details.UsesApi && IsMissing(options, RequiredModel.Details)) missing.Add(RequiredModel.Details);
    return missing;
}
```

(Encurtado para uma linha por `if`; o código real usa chaves.)

| Regra | Por quê |
|---|---|
| Whisper e VAD só quando `Transcription.Enabled` | O modo "só gravar" não precisa de modelo. |
| VAD só quando `Model.UseVad` | Desligado significa o detector de energia. `IsMissing(..., Vad)` ainda diz a verdade, e `earshot models download` o baixa mesmo assim (comentário em `ModelsDownloadCommand`). |
| Diarização quando `Diarization` **ou** `DiarizeMicrophone` | `UsesDiarization`: pessoas separadas em qualquer faixa, mesmo com a transcrição desligada. |
| Modelo de detalhes só quando gerado localmente | A API de um provedor de IA não precisa de download. |

---

## `MovedModel` e `ModelMover`

Arquivo: [`ModelMover.cs`](../../../../src/Earshot.Core/Transcription/ModelMover.cs). Usado por
`earshot models move <folder>` e pelo app, para mover ~1–3 GB de modelos para um disco maior.

```csharp
public static IReadOnlyList<MovedModel> Move(string from, string to, Action<string>? onFile = null)
```

1. Mesma pasta (comparada por `EarshotPaths.SameFolder`, que ignora maiúsculas e separadores no fim) → nada.
2. Cria o destino; sem origem → nada.
3. Para cada **arquivo de modelo** (`ModelCatalog.IsModelFile`): se o destino já tem um arquivo do mesmo tamanho,
   só apaga a origem; senão `CopySafely` e depois apaga. Arquivos não relacionados e downloads `.partial` ficam.
4. A pasta do runtime CUDA (`cuda/runtimes/cuda/win-x64/*`) vai junto quando instalada.
5. A pasta do runtime llama.cpp (detalhes das reuniões) vai junto quando presente.
6. A pasta de origem é apagada se terminou vazia.

```csharp
/// <summary>Copies to a temporary name first, so an interrupted move never leaves a truncated file.</summary>
private static void CopySafely(string file, string destination)
{
    var temp = destination + ".moving";
    File.Copy(file, temp, overwrite: true);
    File.Move(temp, destination, overwrite: true);
}
```

Copiar e depois apagar (e não `File.Move`) porque as pastas costumam ficar em discos diferentes, onde mover *é* uma
cópia de qualquer forma, e uma cópia interrompida no meio não pode deixar um modelo quebrado com o nome real.

`MovedModel(string FileName, long Bytes)` é a linha de relatório que a CLI imprime.

---

## `GpuDevice` e `GpuDevices`

Arquivo: [`GpuDevices.cs`](../../../../src/Earshot.Core/Transcription/GpuDevices.cs).

```csharp
public sealed record GpuDevice(int Index, string Name, bool Integrated);
```

`GpuDevices` é um registro estático e thread-safe das GPUs que o whisper.cpp encontrou, **lidas do seu log**
(*"Whisper.net has no API for them"*). Ele entende dois formatos de log:

```csharp
/// <summary>Vulkan backend: the device name ends at its vendor in parentheses, before "| uma:".</summary>
[GeneratedRegex(@"ggml_vulkan:\s*(\d+)\s*=\s*(.+?)\s*(?:\([^()]*\))?\s*\|\s*uma:\s*(\d)")]
private static partial Regex VulkanLine();

[GeneratedRegex(@"^\s*Device\s+(\d+):\s*([^,]+),\s*compute capability")]
private static partial Regex CudaLine();
```

- Vulkan: `ggml_vulkan: 0 = Intel(R) UHD Graphics (Intel Corporation) | uma: 1 | fp16: 1 | ...` → índice 0, nome
  `Intel(R) UHD Graphics`, integrada. **`uma`** = *unified memory architecture* (arquitetura de memória
  unificada): a GPU divide a RAM do sistema, que é o que as GPUs integradas fazem. `uma: 0` = GPU dedicada, com
  memória própria.
- CUDA: `  Device 0: NVIDIA GeForce RTX 3070 Laptop GPU, compute capability 8.6, VMM: yes` → dedicada (o CUDA só
  lista GPUs NVIDIA).
- `[GeneratedRegex]` faz o compilador gerar o código da regex em tempo de build (mais rápido, e compatível com
  trimming).

| Método | O que faz |
|---|---|
| `Observe(message)` | Interpreta cada linha de uma mensagem de log; guarda cada dispositivo pelo índice (sob `Gate`). |
| `Parse(line)` | Uma linha → `GpuDevice` ou `null`. Público para os testes. |
| `Snapshot()` | Uma cópia dos dispositivos, ordenada por índice (`SortedDictionary`). |
| `Name(index)` | O nome do dispositivo, para a linha de log "Loaded model". |
| `PreferredIndex(devices)` | `null` quando não há dispositivo ou o dispositivo 0 já é dedicado; senão o índice do primeiro dedicado, ou `null` se todos forem integrados. |

---

## `CudaRuntime` e `Package`

Arquivo: [`CudaRuntime.cs`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs).

**O problema.** O whisper.cpp compilado para CUDA é cerca de duas vezes mais rápido que o Vulkan em GPUs NVIDIA
(README: uma reunião de 8 minutos levou 71 s no Vulkan, 37 s no CUDA, RTX 3070 Laptop). Mas o CUDA precisa das
bibliotecas de runtime CUDA e cuBLAS da NVIDIA, centenas de MB, grande demais para embutir no `earshot.exe` para
todo mundo.

**A solução.** `earshot gpu install` baixa sob demanda três pacotes para a pasta de modelos, cada um fixado por
SHA-256:

```csharp
public sealed record Package(string Name, Uri Uri, string Sha256, long Size, IReadOnlyList<string> Entries);
```

| Pacote | Tamanho (bytes) | Arquivos extraídos |
|---|---|---|
| runtime CUDA do whisper.cpp (Whisper.net 1.9.1), NuGet `whisper.net.runtime.cuda.windows` | 142 586 522 | `whisper.dll`, `ggml-whisper.dll`, `ggml-base-whisper.dll`, `ggml-cpu-whisper.dll`, `ggml-cuda-whisper.dll` |
| runtime CUDA 13.0 da NVIDIA (`cuda_cudart ... 13.0.96`) | 2 873 447 | `cudart64_13.dll` |
| cuBLAS 13.1 da NVIDIA (`libcublas ... 13.1.0.3`) | 403 672 823 | `cublas64_13.dll`, `cublasLt64_13.dll` |

Total de 549 132 792 bytes ≈ 550 MB (`DownloadSize`), o que bate com o "about 550 MB" do README.

O build CUDA do Whisper.net **precisa corresponder** à versão do Whisper.net com que o Earshot é compilado; um teste
(`Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with`) lê o `Directory.Packages.props` e falha se
elas se distanciarem.

### Estrutura

```
<models>\cuda\
└── runtimes\cuda\win-x64\
    ├── whisper.dll, ggml-*.dll        ← whisper.cpp compilado com CUDA
    └── cudart64_13.dll, cublas64_13.dll, cublasLt64_13.dll   ← NVIDIA
```

| Membro | Valor |
|---|---|
| `Directory(model)` | `<models>\cuda` |
| `LibraryDirectory(dir)` | `<dir>\runtimes\cuda\win-x64`: onde o Whisper.net procura o build CUDA |
| `LoaderPath(model)` | `<models>\cuda\whisper.dll` (um arquivo que não existe: *"only its folder matters, as the root of 'runtimes'"*) |
| `Files` | os 8 nomes de arquivo |
| `IsInstalled` | os 8 arquivos existem |

### `HasNvidiaDriver`

Tenta `NativeLibrary.TryLoad("nvcuda.dll")`: a biblioteca do driver CUDA, instalada com todo driver de vídeo da
NVIDIA. Não é preciso ter o CUDA Toolkit.

### `Prepare`

```csharp
foreach (var library in NvidiaLibraries)      // ["cudart64_13.dll", "cublasLt64_13.dll", "cublas64_13.dll"]
{
    if (!NativeLibrary.TryLoad(Path.Combine(LibraryDirectory(directory), library), out _))
    {
        Log.Warning($"CUDA: could not load {library} (is the NVIDIA driver up to date?). Using the next runtime.");
        return false;
    }
}

return true;
```

Carrega as bibliotecas da NVIDIA **pelo caminho completo, na ordem das dependências**. Depois que uma DLL está
carregada em um processo, o Windows a encontra de novo pelo nome; então, quando o build CUDA do whisper.cpp mais
tarde pede `cudart64_13.dll` pelo nome, recebe esta, mesmo que a pasta não esteja no `PATH`. Se uma biblioteca
falha (driver antigo), ele devolve `false` e o Whisper.net tenta o próximo runtime (Vulkan). Veja
[P/Invoke](../08-concepts/p-invoke.md).

### `InstallAsync`

1. Pasta temporária nova `<models>\cuda.partial`.
2. Para cada pacote: baixa para `download.zip` (`DownloadAsync` confere o SHA-256 e lança
   `InvalidDataException` se não bater), extrai só as entradas listadas, apaga o zip.
3. Move os 8 arquivos para `runtimes\cuda\win-x64`.
4. `finally`: apaga a pasta temporária.

### `Remove`

Apaga `<models>\cuda`. *"Fails while a running Earshot has the runtime loaded"* (o Windows bloqueia DLLs
carregadas), por isso `earshot gpu remove` exige antes que o Earshot esteja fechado.

---

## `ModelLoadLog`

Arquivo: [`ModelLoadLog.cs`](../../../../src/Earshot.Core/Transcription/ModelLoadLog.cs). Commit `fcd216b`: *"the log
messages the dashboard and 'gpu status' read are written and recognized in one place"*.

| Membro | O que faz |
|---|---|
| `Message(modelFile, runtime, gpu)` | `Loaded model 'ggml-large-v3-q5_0.bin' on runtime Vulkan (NVIDIA GeForce RTX 3070 Laptop GPU).` |
| `IsLoadLine(line)` | contém `"Loaded model"` |
| `Parse(line)` | regex `Loaded model '([^']+)' on runtime (.+)\.$` → (modelo, runtime com GPU) |

`earshot gpu` (`GpuStatusCommand.LastLoaded`) varre os arquivos de log mais recentes atrás da última linha de
carregamento: a única forma de saber, a partir de outro processo, onde o gravador em segundo plano rodou o Whisper.

---

## E se...?

| Situação | O que acontece |
|---|---|
| O arquivo do modelo Whisper falta | `EnsureLoaded` lança `FileNotFoundException` com `earshot models download <name>`. O `SessionTranscriber` marca a sessão como falha ou pendente para nova tentativa. `ModelRequirements.Missing` permite que o app e a CLI ofereçam o download antes. |
| O download de um modelo é cortado (rede, janela fechada, computador desligado) | O `.partial` fica; a tentativa seguinte continua 1 MB antes do fim dele. |
| O app e o gravador baixam o mesmo modelo ao mesmo tempo | Um baixa, o outro espera e mostra o mesmo progresso; se o primeiro desiste, o segundo assume. |
| O modelo Silero falta ou está quebrado | Aviso uma vez, detector de energia usado. Mais áudio chega ao Whisper; o filtro de alucinações faz a limpeza. |
| CUDA instalado, mas o driver NVIDIA é antigo demais | `Prepare` registra `CUDA: could not load ...` e devolve false; o Vulkan é usado. |
| Nenhuma GPU | CUDA e Vulkan falham ao carregar; `Cpu` (sempre acrescentado) carrega. Lento, mas funciona. |
| Um notebook lista a GPU Intel primeiro | Primeiro carregamento no dispositivo 0, depois recarregamento na GPU dedicada, uma vez por processo. |
| `Model.Runtimes` mudou com o Earshot rodando | O runtime fica fixo para o processo (`_runtimeConfigured`). A nova ordem vale depois de reiniciar (o `earshot gpu install` avisa isso). |
| Uma faixa não é de 16 kHz | `OpenWhisperTrack` lança `InvalidDataException("Expected 16000 Hz audio.")`. |
| Um trecho tem menos de 1.2 s | Completado com silêncio. |
| O Whisper escreve um timestamp além do fim do trecho | Limitado ao fim do trecho. |
| O arquivo de cache está corrompido | Tratado como vazio, com um aviso; regravado no próximo salvamento. |
| Configurações mudaram durante uma reunião (vocabulário acrescentado) | A chave de cache da passada ao vivo não corresponde mais; a passada final refaz esses trechos com o novo prompt. |
| A detecção de tarefas está ligada (uma passada ao vivo a cada 15 s, margem de 3 s) | Mais passadas ao vivo, cada uma barata (o cache é reaproveitado). Um trecho cortado perto do fim do que foi gravado pode diferir do final; ele não corresponde e é transcrito de novo, então a transcrição é a mesma. |
| Desligamento durante a transcrição | Cancelamento entre trechos; o `finally` salva o cache; a sessão volta a pendente e é retomada. |
| Dois modelos carregando ao mesmo tempo | `RuntimeGate` serializa a configuração do runtime e a escolha da GPU; os dois acabam na GPU preferida (commit `dd1a897`). |
| Uma reunião em dois idiomas com `Language = "auto"` | Cada trecho detecta seu próprio idioma; o cabeçalho mostra o idioma com mais caracteres. |
| O vocabulário passa de ~600 caracteres | `earshot vocabulary` avisa; o Whisper só guarda o fim do prompt, então os primeiros termos são ignorados. |

## Configurações que afetam este módulo

Todas em `config.json`, classes `ModelOptions` e `TranscriptionOptions`
([`EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)). O `LiveConfig` troca as seções
`Model` e `Transcription` ao vivo; cada novo `WhisperTranscriber` as lê, então elas valem a partir da próxima
transcrição. As exceções estão indicadas abaixo.

| Chave | Padrão | Validação | Efeito |
|---|---|---|---|
| `Model.Name` | `large-v3-q5_0` | `Name` ou `Path` precisa estar definido | Modelo do catálogo a carregar. |
| `Model.Path` | vazio | — | Arquivo de modelo explícito; vence `Name`. |
| `Model.Directory` | vazio (= `%LOCALAPPDATA%\Earshot\models`) | — | Pasta de modelos (`earshot models move`). |
| `Model.Runtimes` | `["Cuda", "Vulkan", "Cpu"]` | pelo menos um; cada um entre `Cuda, Cuda12, Vulkan, Cpu, CpuNoAvx` | Ordem dos runtimes. **Fixa por processo**: na prática, exige reiniciar. |
| `Model.UseGpu` | `true` | — | GPU ligada/desligada (por carregamento de modelo). |
| `Model.GpuDevice` | `-1` (automático) | ≥ −1 | Força um índice de GPU. O automático prefere uma GPU dedicada, escolhida uma vez por processo. |
| `Model.FlashAttention` | `true` | — | Flash attention na GPU. |
| `Model.Threads` | `0` (automático) | ≥ 0 | Threads de CPU para o Whisper. |
| `Model.UseVad` | `true` | — | Silero VAD vs detector de energia. |
| `Transcription.Enabled` | `true` | — | Desligado = só gravar, nenhum modelo necessário. |
| `Transcription.Language` | `auto` | `auto` ou 2–3 letras ASCII | Idioma forçado ou detecção. |
| `Transcription.InitialPrompt` | vazio | — | Texto colocado antes do vocabulário no prompt. |
| `Transcription.Vocabulary` | `[]` | — | Termos acrescentados ao prompt. |
| `Transcription.BeamSize` | `1` | 1–10 | 1 = greedy; > 1 = beam search. |
| `Transcription.FilterHallucinations` | `true` | — | `HallucinationFilter` ligado/desligado. |
| `Transcription.WhileRecording` | `true` | — | Transcrição ao vivo no `ChunkCache` a cada 2 minutos ([Pipeline](core-pipeline.md)). |
| `Transcription.RemoveEcho` | `true` | — | `EchoFilter` ligado/desligado. |

Ambiente: `EARSHOT_LOG_LEVEL=Debug` mostra as mensagens do próprio whisper.cpp (por que um runtime foi pulado);
`EARSHOT_HOME` muda o lugar da pasta de modelos junto com todos os outros dados.

## Testes

Em [`tests/Earshot.Tests/Transcription`](../../../../tests/Earshot.Tests/Transcription):

| Classe de teste (arquivo) | Teste | O que prova |
|---|---|---|
| `AccuracyAndGpuTests` | `Prompt_is_the_initial_prompt_then_the_vocabulary` | Ordem do prompt, aparagem, remoção de duplicatas; `null` quando vazio. |
| | `Greedy_decoding_and_automatic_gpu_are_the_defaults` | `BeamSize` 1, vocabulário vazio, `GpuDevice` −1, flash attention ligado. |
| | `Validates_beam_size_and_gpu_device` | Beam 1–10 e dispositivo ≥ −1 são aceitos, os outros rejeitados. |
| | `Reads_gpus_from_the_whisper_log` | Linhas de log de Vulkan e CUDA são interpretadas; outras linhas dão `null`. |
| | `Prefers_a_dedicated_gpu_when_an_integrated_one_is_listed_first` | `PreferredIndex` em quatro casos (iGPU primeiro, dGPU primeiro, duas iGPUs, nenhuma). |
| | `Vocabulary_terms_are_added_once_and_removed_case_insensitively` | `Parse`, `Add` (nova grafia), `Remove`. |
| | `Warns_when_the_prompt_is_longer_than_whisper_reads` | 80 termos passam do orçamento; 2 não. |
| | `Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with` | A versão do pacote NuGet CUDA é igual à do `Directory.Packages.props`; os hashes têm 64 caracteres hex; só HTTPS; os 8 nomes de arquivo. |
| | `Cuda_runtime_lives_in_the_models_folder_where_whisper_net_looks` | Estrutura de pastas; `IsInstalled` exige todos os arquivos; `Prepare` é false quando não instalado. |
| | `Moving_the_models_takes_the_cuda_runtime_along` | `ModelMover` move a pasta do CUDA. |
| `ChunkCacheTests` | `Keeps_windows_and_chunks_for_the_same_settings` | Ida e volta; correspondência por limites exatos; trecho vazio ≠ trecho ausente. |
| | `Drops_everything_made_with_other_settings_or_unreadable` | Outra chave ou arquivo corrompido → vazio. |
| | `The_key_depends_on_every_setting_and_stays_the_same_across_versions` | `CacheKey.For` é estável (`A58671AD14EE9862`), `null` = `""`, o separador impede que `"ab","c"` = `"a","bc"`. |
| | `The_file_keeps_its_format_and_is_written_only_when_something_changed` | JSON exato; nenhuma gravação sem mudança. |
| | `A_track_can_be_read_while_it_is_being_recorded` | O `PcmTrackReader` enxerga um WAV que cresce. |
| `ModelDownloaderTests` | oito testes, com um servidor de arquivos de verdade em localhost (`FakeFileServer`) | Salvo com progresso; um download que caiu continua onde parou; recomeça quando o servidor não continua downloads ou o arquivo no disco é maior; um segundo download do mesmo arquivo espera, e assume quando o primeiro desiste; um erro do servidor não é salvo como modelo. |
| `ModelRecommendationTests` | `The_model_suits_the_graphics_card` (quatro quantidades de memória) | A partir de 3,5 GB o modelo preciso; abaixo disso, ou sem saber, o rápido. |
| `ModelRequirementsTests` | seis testes | Modelos faltando em instalação nova, instalação completa, só gravar, VAD desligado, todos presentes, caminho personalizado. |
| `ModelStorageTests` | `Default_directory_is_under_local_app_data`, `Custom_directory_applies_to_every_model_and_expands_variables`, `Recognizes_model_files`, `Move_*`, `Moving_to_the_same_folder_does_nothing` | Pastas, reconhecimento de arquivos, mudanças seguras (nenhum `.moving` sobrando, `.partial` intocado, mesma pasta ignorada). |
| `TranscriptionTests.cs` → `SpeechRegionsTests` | junção, duração máxima, divisão, intervalos vazios, limite da margem | `Group` e `Pad`. |
| → `EnergySpeechDetectorTests` | silêncio, região alta com offset | VAD reserva. |
| → `HallucinationFilterTests` | frases conhecidas descartadas, fala curta real mantida, normalização | `IsHallucination`, `Normalize`. |
| → `TranscriptMergerTests` | intercalação e junção; brancos descartados | `Merge`. |
| → `EchoFilterTests` | eco descartado; mesmo texto em outro momento mantido; fala diferente sobreposta mantida | `Remove`. |
| → `ModelCatalogTests` | busca por nome/arquivo; caminho explícito vence; URLs no repositório oficial | `ModelCatalog`. |
| → `TranscriptLanguageTests` | configurado vence; auto por caracteres; auto sem detecção continua auto | `Resolve`. |

Além disso: `tests/Earshot.Tests/Pipeline/RecordingEngineLiveTranscriptionTests.cs` cobre quando as passadas ao vivo
rodam, e `RecordingEngineCompanionTests.cs` o ritmo mais rápido que a detecção de tarefas pede
([Pipeline](core-pipeline.md)). Nenhum teste carrega um modelo Whisper real: os testes do pipeline usam fakes,
então a suíte roda sem GPU nem downloads.

## Autoavaliação

1. Por que o `WhisperTranscriber` corta a fala em trechos de no máximo 28 segundos?
   <details><summary>Resposta</summary>O Whisper processa o áudio em janelas de 30 segundos. Um trecho de ≤ 28 s cabe em uma janela com folga, então cada trecho é uma chamada do Whisper, sem avançar dentro dela.</details>
2. Um trecho salvo durante a reunião vai de 00:12:03.250 a 00:12:20.750. No fim, `DetectSpeech` produz 00:12:03.250–00:12:21.000. O que acontece?
   <details><summary>Resposta</summary>Não há correspondência exata, então o trecho é transcrito de novo pelo Whisper. Só trechos com exatamente o mesmo início e fim (em ticks) são reaproveitados, o que garante o mesmo texto de uma transcrição feita depois da reunião.</details>
3. Por que o runtime (CUDA/Vulkan/CPU) não pode mudar enquanto o Earshot está rodando?
   <details><summary>Resposta</summary>A biblioteca nativa do whisper só pode ser carregada uma vez por processo. `ConfigureRuntime` roda uma vez (`_runtimeConfigured`) e define `RuntimeLibraryOrder` antes do primeiro carregamento.</details>
4. Como o Earshot sabe qual GPU é integrada, já que o Whisper.net não tem API para isso?
   <details><summary>Resposta</summary>Ele lê o log do whisper.cpp enquanto o modelo carrega (`GpuDevices.Observe`). As linhas do Vulkan contêm `uma: 1` para GPUs integradas (memória unificada). Se o dispositivo 0 é integrado e existe uma GPU dedicada, o modelo é recarregado nela.</details>
5. Por que `FilterHallucinations` faz parte da chave do cache de trechos?
   <details><summary>Resposta</summary>O filtro roda antes de o trecho ser salvo, então o cache guarda texto filtrado. Um cache feito com o filtro desligado conteria as frases; reaproveitá-lo com o filtro ligado (ou o contrário) daria uma transcrição diferente.</details>
6. No filtro de eco, por que a similaridade é "fração das *minhas* palavras encontradas nas deles" e não simétrica?
   <details><summary>Resposta</summary>O microfone muitas vezes capta só parte do que saiu dos alto-falantes. Perguntar se a linha "Me" está contida na linha "Others" remove esses ecos parciais; uma medida simétrica seria rebaixada pelas palavras que o microfone perdeu.</details>
7. Por que o `VocabularyList` coloca o vocabulário no fim do prompt, e por que 600 caracteres?
   <details><summary>Resposta</summary>O Whisper guarda no máximo 224 tokens de prompt e descarta o começo de um prompt mais longo, então a parte mais importante (o vocabulário) vai por último. A cerca de 3 caracteres por token, 224 tokens dão uns 600 caracteres.</details>
8. Qual é o tamanho do download do runtime CUDA, e onde o Whisper.net encontra o build CUDA?
   <details><summary>Resposta</summary>Cerca de 550 MB (549 132 792 bytes em três pacotes). Ele vai para `<models>\cuda\runtimes\cuda\win-x64`; `RuntimeOptions.LibraryPath` é definido como `<models>\cuda\whisper.dll`, cuja pasta é a raiz em que o Whisper.net procura `runtimes\cuda\win-x64`.</details>
