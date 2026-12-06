# Diarização (`Earshot.Core/Diarization`)

[← Transcrição](core-transcription.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Pipeline →](core-pipeline.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Pasta: [`src/Earshot.Core/Diarization`](../../../../src/Earshot.Core/Diarization)

```
Diarization/
├── SpeakerDiarizer.cs     ← SpeakerTurn, ISpeakerDiarizer, SherpaSpeakerDiarizer: janelas, sherpa-onnx, junção das janelas
├── SpeakerLinker.cs       ← LocalSpeaker + junta os falantes das janelas pela impressão de voz (nunca dois da mesma janela)
├── DiarizationCache.cs    ← DiarizedWindow + others.wav.diarization.json: janelas já diarizadas
├── SpeakerAssigner.cs     ← dá a cada linha da transcrição o falante que mais falou durante ela; rótulos "Speaker N"
├── VoiceEmbedder.cs       ← IVoiceEmbedder + SherpaVoiceEmbedder: trechos de fala → impressão de voz
├── SpeakerRecognizer.cs   ← de quais trechos sai uma impressão; associa falantes a vozes conhecidas
├── VoiceLibrary.cs        ← KnownVoice + voices.json: as pessoas que o Earshot reconhece (impressões, nunca áudio)
├── MeetingVoices.cs       ← others.wav.voices.json: a impressão de cada falante de uma reunião, por rótulo
├── VoiceTeacher.cs        ← VoiceProblem, VoiceLesson + aprende uma voz a partir de um falante de transcrição ou de um clipe
└── SherpaThreads.cs       ← quantas threads de CPU os modelos do sherpa-onnx usam (menos durante uma chamada)
```

**Peças fora da pasta que participam da diarização:**

| Peça | Onde | Papel |
|---|---|---|
| `SessionTranscriber.Diarize` / `DiarizeTrack` / `VoicePrints` / `RecognizeVoices` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Depois do Whisper: diariza as faixas escolhidas, tira impressões, nomeia vozes conhecidas, renomeia linhas, salva impressões ([Pipeline](core-pipeline.md)) |
| `LiveTranscription.StartDiarizing` | [`Pipeline/LiveTranscription.cs`](../../../../src/Earshot.Core/Pipeline/LiveTranscription.cs) | Chama `Prediarize` depois de cada passada de transcrição ao vivo |
| `ModelCatalog` / `ModelDownloader` | [`Transcription/`](../../../../src/Earshot.Core/Transcription) | Caminhos e download de `pyannote-segmentation-3-0.onnx` e `wespeaker_en_voxceleb_resnet34.onnx` ([Transcrição](core-transcription.md#modelinfo-e-modelcatalog)) |
| `EnergySpeechDetector`, `TimeRange` | [`Transcription/`](../../../../src/Earshot.Core/Transcription) | Usados pelo `VoiceTeacher` para encontrar a fala dentro de uma linha |
| `PcmTrackReader`, `WavFile.ConvertToWhisperFormat` | [`Audio/WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) | Lê faixas; converte um clipe para `voices add --audio` |
| `JsonCacheFile`, `CacheKey`, `SafeFile` | [`Earshot.Core/`](../../../../src/Earshot.Core) | Arquivo de cache, hash das configurações, gravações atômicas ([Auxiliares compartilhados](core-shared.md)) |
| `TranscriptionOptions` / `OutputOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `Diarization`, `DiarizeMicrophone`, `Speakers`, `DiarizationWindowMinutes`, `DiarizationThreshold`, `VoiceThreshold`, `SpeakerLabelTemplate`, `MeLabel` |
| CLI | [`TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs), [`VoicesCommands.cs`](../../../../src/Earshot.Cli/Commands/VoicesCommands.cs) | `earshot transcribe --diarize/--speakers`, `earshot voices [add/remove]` |
| App | `src/Earshot.App/ViewModels/VoicesViewModel.cs` | A página Pessoas ([Páginas do app](app-pages.md)) |
| Testes | [`tests/Earshot.Tests/Diarization`](../../../../tests/Earshot.Tests/Diarization) | Veja [Testes](#testes) |
| NuGet | `org.k2fsa.sherpa.onnx` 2.0.3 | O motor nativo de diarização e de embeddings |

## Para que serve

O Earshot sempre distingue **você** de **todos os outros**: o seu microfone e o som do computador são faixas
separadas. Mas a faixa "Others" mistura todos os participantes remotos. A *diarização de falantes* responde "quem
falou quando" dentro dessa faixa, sem saber quem são as pessoas: ela produz turnos anônimos (falante 0 de 3.0 s a
5.5 s, falante 1 de 5.5 s a 8.0 s...). Este módulo então:

1. **diariza** uma faixa com o sherpa-onnx (segmentação pyannote + embeddings WeSpeaker + clustering), localmente,
   na CPU, em **janelas** de 10 minutos que podem ser feitas enquanto a reunião ainda está sendo gravada;
2. **junta os falantes das janelas** nos falantes da reunião, comparando suas impressões de voz;
3. **atribui** cada linha da transcrição ao falante que mais falou durante ela, e os rotula "Speaker 1",
   "Speaker 2"... na ordem em que aparecem pela primeira vez;
4. **reconhece pessoas conhecidas** comparando a impressão de voz de cada falante com as vozes que o usuário
   ensinou, de modo que uma linha diga "Ana" em vez de "Speaker 2";
5. **ensina** novas vozes, a partir de um falante de uma reunião passada ou de uma gravação de uma pessoa.

Vem desligado por padrão (`Transcription.Diarization = false`).

> 📖 **Do zero:** [Diarização de falantes](../02-fundamentals/04-speaker-diarization.md), depois
> [Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md),
> [Clustering](../08-concepts/clustering.md) e [Inferência de redes neurais](../08-concepts/neural-network-inference.md).

## O fluxo

```mermaid
flowchart TD
    A[others.wav] --> B["Janelas de 10 min<br/>(a última mais curta)"]
    B --> C{"janela no<br/>DiarizationCache?"}
    C -- não --> D["sherpa-onnx<br/>segmentação + embeddings + clustering"]
    D --> E["turnos (falantes locais)<br/>+ impressão de voz por falante"]
    C -- sim --> E
    E --> F["SpeakerLinker<br/>junta janelas pela voz"]
    F --> G[lista de SpeakerTurn da faixa]
    G --> H["SpeakerRecognizer.Prints<br/>(≤ 60 s por falante)"]
    H --> I["SpeakerRecognizer.Match<br/>vs VoiceLibrary ≥ 0.95"]
    G --> J["SpeakerAssigner<br/>maior sobreposição por linha"]
    I --> J
    J --> K["linhas rotuladas<br/>Ana / Speaker 1 / Speaker 2"]
    H --> L[MeetingVoices.Save<br/>others.wav.voices.json]
```

E, ao longo do tempo, para uma reunião sendo gravada:

```mermaid
sequenceDiagram
    participant R as RecordingEngine
    participant L as LiveTranscription
    participant W as Whisper (GPU)
    participant D as SherpaSpeakerDiarizer (CPU, segundo plano)
    R->>L: a cada 2 min: TryStartPass
    L->>W: PretranscribeAsync(me.wav, others.wav)
    L->>D: Prediarize(others.wav) (se não estiver rodando)
    D->>D: diariza cada janela completa de 10 min ainda fora do cache
    D-->>L: Diarized = 10 min, 20 min...
    R->>L: reunião termina: StopAsync (não espera D)
    Note over D: uma janela em andamento termina sozinha
    R->>R: SessionTranscriber: Diarize(others.wav)
    Note over R: reaproveita janelas em cache, diariza só a última
```

---

## `SpeakerTurn` e `ISpeakerDiarizer`

Arquivo: [`SpeakerDiarizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerDiarizer.cs).

```csharp
/// <summary>A stretch of audio attributed to one (anonymous) speaker.</summary>
public readonly record struct SpeakerTurn(TimeSpan Start, TimeSpan End, int Speaker);

public interface ISpeakerDiarizer : IDisposable
{
    IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken);

    TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken) => TimeSpan.Zero;
}
```

- `Speaker` é só um número. Ele significa "a mesma voz que outros turnos com este número", nada mais.
- `Diarize` é **síncrono**: o sherpa-onnx é uma chamada nativa bloqueante. Quem chama o executa em uma thread de
  trabalho (`Task.Run` no `TranscribeCommand`; o `SessionTranscriber` já roda no worker de transcrição).
- `Prediarize` (padrão: não faz nada) diariza com antecedência o que já foi gravado de uma faixa que cresce.
- Os testes usam `StubDiarizer` (`Support/Fakes.cs`) e `BlockingDiarizer` (`WindowedDiarizationTests.cs`).

---

## `SherpaSpeakerDiarizer`

**O que é:** o diarizador real, construído sobre o `OfflineSpeakerDiarization` do sherpa-onnx. Tudo na CPU
(`Provider = "cpu"`), totalmente local.

**Quem o cria:**

| Quem cria | `useCache` | `background` | Por quê |
|---|---|---|---|
| `SessionTranscriber` (passada final) | `true` | `false` | Gravações do próprio Earshot: reaproveitar janelas; CPU toda depois da reunião |
| `SessionTranscriber.CreateLiveDiarizer` (usado pela `LiveTranscription`) | `true` | `true` | Roda ao lado da chamada: menos threads |
| `TranscribeCommand` (`earshot transcribe --diarize`) | `false` | `false` | Não é um arquivo do Earshot: nenhum cache ao lado dele |

### Constantes e campos

```csharp
/// <summary>A print for joining windows may come from this little speech (a print for recognizing a voice needs more).</summary>
private static readonly TimeSpan MinLinkSpeech = TimeSpan.FromSeconds(0.5);

/// <summary>The shortest turn a print for joining windows is taken from, when longer ones are too few.</summary>
private static readonly TimeSpan MinLinkTurn = TimeSpan.FromSeconds(0.2);

/// <summary>One diarization of a track at a time (the one while recording and the final one share its cache).</summary>
private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
```

| Campo | Significado |
|---|---|
| `_model`, `_options` | `ModelOptions` (caminhos dos modelos) e `TranscriptionOptions` (configurações de diarização). |
| `_useCache` | Salvar as janelas ao lado da faixa (`DiarizationCache.Load`) ou mantê-las em memória (`InMemory`). |
| `_threads` | `SherpaThreads.For(background)`. |
| `_window` | `WindowOf(options)`: 10 min por padrão; `TimeSpan.MaxValue` = faixa inteira. |
| `_diarization` | O motor do sherpa-onnx, criado no primeiro uso e reaproveitado para todas as janelas. |
| `_embedder` | Um `SherpaVoiceEmbedder` para as impressões das janelas, criado no primeiro uso. |
| `_numClusters` | O número de clusters com que `_diarization` está configurado (para saber quando reconfigurar). |

`Gates` é um **lock por arquivo**: o diarizador ao vivo (segundo plano) e o final podem mexer na mesma faixa e no
mesmo arquivo de cache. Um `SemaphoreSlim(1, 1)` por caminho completo faz com que eles se revezem.

### Funções auxiliares estáticas

```csharp
public static TimeSpan WindowOf(TranscriptionOptions options) =>
    options.DiarizationWindowMinutes > 0 ? TimeSpan.FromMinutes(options.DiarizationWindowMinutes) : TimeSpan.MaxValue;

public static float LinkSimilarity(TranscriptionOptions options) => Math.Clamp(1.2f - options.DiarizationThreshold, 0.1f, 0.95f);

public static IReadOnlyList<(TimeSpan Start, TimeSpan End)> Windows(TimeSpan duration, TimeSpan window)
{
    var windows = new List<(TimeSpan, TimeSpan)>();
    for (var start = TimeSpan.Zero; start < duration; start = window == TimeSpan.MaxValue ? duration : start + window)
    {
        windows.Add((start, window != TimeSpan.MaxValue && start + window < duration ? start + window : duration));
    }

    return windows;
}
```

- `Windows(25 min, 10 min)` → `0–10, 10–20, 20–25` (teste `A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter`).
  Uma faixa vazia → nenhuma janela. `TimeSpan.MaxValue` → uma janela, a faixa inteira (o código toma cuidado para não
  somar a `MaxValue`, o que estouraria).
- `LinkSimilarity`: o **limiar de clustering** (do sherpa-onnx, uma distância: maior = menos falantes) é convertido
  em um limiar de **similaridade** para juntar janelas (maior = mais falantes). `DiarizationThreshold` padrão 0.5 →
  `1.2 − 0.5 = 0.7`. Subir o limiar para 0.8 baixa a similaridade de ligação para 0.4: menos falantes *tanto*
  dentro de cada janela *quanto* entre janelas (teste `The_link_threshold_follows_the_clustering_threshold`). A
  constante 1.2 é uma escolha de calibração, não derivada de uma fórmula (veja as constatações).

### `Diarize` (o método principal)

```csharp
public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
    gate.Wait(cancellationToken);
    try
    {
        TimeSpan duration;
        using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
        {
            duration = reader.Duration;
        }

        var windows = Windows(duration, _window);
        var link = windows.Count > 1;
        var cache = _useCache ? DiarizationCache.Load(wavPath, CacheKey()) : DiarizationCache.InMemory(CacheKey());
        var done = new List<DiarizedWindow>();
        var reused = 0;
        for (var i = 0; i < windows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (start, end) = windows[i];
            var window = cache.Window(start, end);
            if (window is null)
            {
                var index = i;
                var windowProgress = progress is null ? null : new InlineProgress<double>(p => progress.Report((index + p) / windows.Count));
                window = DiarizeWindow(wavPath, start, end, link, windowProgress);
                cache.SetWindow(window);
            }
            else
            {
                reused++;
                if (link && window.Prints is null)
                {
                    window = window with { Prints = Prints(wavPath, window.Turns) };
                    cache.SetWindow(window);
                }
            }

            done.Add(window);
            progress?.Report((double)(i + 1) / windows.Count);
        }

        cache.Save();
        var turns = link ? Join(done) : done.SelectMany(w => w.Turns).ToList();
        progress?.Report(1);
        Log.Info(/* "Diarization of 'others.wav': 3 speaker(s), 142 turn(s); 7 of 8 windows were already diarized ..." */);
        return turns;
    }
    finally
    {
        gate.Release();
    }
}
```

Linha por linha:

1. Cancela cedo; pega o gate da faixa (espera se o diarizador ao vivo estiver no meio de uma janela desta faixa).
2. Lê só a duração (o leitor é fechado na hora; cada janela reabre o arquivo).
3. Corta em janelas. `link` = mais de uma janela: os falantes das janelas precisam ser juntados, então cada janela
   precisa de **impressões de voz**.
4. Cache: em disco para as gravações do Earshot, em memória nos outros casos.
5. Para cada janela: em cache → reaproveita (e acrescenta as impressões se faltarem e forem necessárias); fora do
   cache → diariza e guarda. `InlineProgress` converte o progresso 0–1 da janela no progresso 0–1 da faixa.
6. Salva o cache uma vez (gravado só se algo mudou).
7. Uma janela → seus turnos como estão. Várias → `Join`.
8. A linha de log diz quantas janelas foram reaproveitadas: a prova de que a diarização ao vivo funcionou.
9. `finally`: libera o gate.

### `Prediarize` (durante a gravação)

```csharp
public TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken)
{
    if (!_useCache || _window == TimeSpan.MaxValue)
    {
        return TimeSpan.Zero;
    }

    TimeSpan stable;
    using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
    {
        stable = reader.Duration - PcmTrackReader.LiveMargin;
    }

    var covered = TimeSpan.Zero;
    var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
    for (var start = TimeSpan.Zero; start + _window <= stable; start += _window)
    {
        cancellationToken.ThrowIfCancellationRequested();
        gate.Wait(cancellationToken);
        try
        {
            var cache = DiarizationCache.Load(wavPath, CacheKey());
            if (cache.Window(start, start + _window) is null)
            {
                cache.SetWindow(DiarizeWindow(wavPath, start, start + _window, withPrints: true, null));
                cache.Save();
            }
        }
        finally
        {
            gate.Release();
        }

        covered = start + _window;
    }

    return covered;
}
```

- Nada a fazer sem cache (não há onde guardar o resultado) ou com diarização da faixa inteira (`0` minutos).
- Só são diarizadas janelas **completas** que terminam antes de `stable` (duração − 30 s): uma janela de 10
  minutos é definitiva assim que esses 10 minutos estão gravados.
- O gate é pego **por janela**, e o cache é **recarregado** a cada vez: entre duas janelas, a diarização final pode
  ter rodado e gravado o arquivo.
- As janelas são sempre diarizadas com `withPrints: true`, já que uma faixa longa o bastante para ter uma janela
  completa mais 30 s terá mais de uma janela.
- O cancelamento só é verificado entre janelas. **Uma janela em andamento não pode ser interrompida**: a chamada
  nativa do sherpa-onnx não tem cancelamento. Por isso `LiveTranscription.StopAsync` não espera por ela; a
  diarização final espera no gate e depois reaproveita a janela (commit `5ca507b`).

Por que janelas? Commit `5ca507b`: *"Diarization was the slowest step left after a meeting: the whole Others
track was diarized at the end, about 8 minutes for a 75-minute call."* Com as janelas feitas durante a reunião,
*"after the 75-minute call the transcript was ready 99 s after it ended (12 minutes in the log of the real
meeting)"*. Qualidade: *"The speakers agree with diarizing the whole track for 100%, 84% and 87% of the speech
[10, 23, 75-minute calls], about as much as a small change of settings does."* E: *"Faster embedding models and
more threads were tried and dropped: they gained less than 1.5x and split people apart."*

### `DiarizeWindow`

```csharp
private DiarizedWindow DiarizeWindow(string wavPath, TimeSpan start, TimeSpan end, bool withPrints, IProgress<double>? progress)
{
    float[] samples;
    using (var reader = PcmTrackReader.OpenWhisperTrack(wavPath))
    {
        samples = reader.Read(start, end - start);
    }

    var turns = new List<SpeakerTurn>();
    if (samples.Length > 0)
    {
        // A known number of speakers holds for the whole meeting, not for each of its windows.
        var diarization = Diarization(withPrints ? -1 : _options.Speakers > 0 ? _options.Speakers : -1);
        // Called from the native side after each chunk; returning 0 lets it continue.
        OfflineSpeakerDiarizationProgressCallback callback = (processed, total, _) =>
        {
            if (total > 0)
            {
                progress?.Report(Math.Clamp((double)processed / total, 0, 1));
            }

            return 0;
        };
        var segments = diarization.ProcessWithCallback(samples, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        turns.AddRange(segments.Select(s => new SpeakerTurn(start + TimeSpan.FromSeconds(s.Start), start + TimeSpan.FromSeconds(s.End), s.Speaker)));
    }

    return new DiarizedWindow(start, end, turns, withPrints ? Prints(wavPath, turns) : null);
}
```

- Lê as amostras da janela (10 min × 16 000 = 9.6 milhões de floats, ~38 MB).
- **Número de clusters:** `-1` = "decidir pelo limiar". Quando as janelas são juntadas (`withPrints`), cada janela
  é agrupada automaticamente e `Transcription.Speakers` só é aplicado na junção: três pessoas na reunião podem ser
  só duas em uma janela. Com uma única janela, um `Speakers` conhecido é passado direto ao sherpa-onnx.
- **O callback.** O sherpa-onnx chama de volta o .NET depois de cada bloco que processa. O delegate é um objeto
  gerenciado passado para código nativo; `GC.KeepAlive(callback)` o mantém vivo até `ProcessWithCallback`
  retornar, para que o coletor de lixo não o libere enquanto o código nativo ainda guarda um ponteiro para ele
  (veja [P/Invoke](../08-concepts/p-invoke.md)). Devolver `0` significa "continue".
- O sherpa-onnx devolve segmentos em segundos relativos à janela; `start` os torna absolutos.
- Os números de falante são **locais à janela**: o falante 0 da janela 1 e o falante 0 da janela 2 podem ser
  pessoas diferentes.

### `Prints` (impressões de voz para a junção)

```csharp
private Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns)
{
    var embedder = _embedder ??= new SherpaVoiceEmbedder(_model, _threads);
    return SpeakerRecognizer.Prints(turns, speaker =>
        embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, SpeakerRecognizer.MinTurn))
        ?? embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, MinLinkTurn), MinLinkSpeech));
}
```

Para cada falante da janela, duas tentativas:

1. A impressão com **qualidade de reconhecimento**: até 60 s de turnos de ≥ 1 s, exigindo ≥ 3 s de fala no total.
2. Se isso der `null` (alguém que falou pouco nesta janela), uma impressão com **qualidade de junção**: turnos de
   ≥ 0.2 s, exigindo só ≥ 0.5 s. Uma impressão grosseira é melhor que nenhuma: sem impressão, um falante nunca
   pode ser juntado com ninguém (commit `2e9b8ff`, *"prints with a fallback"*).

### `Join` (os falantes das janelas viram os da reunião)

```csharp
private List<SpeakerTurn> Join(IReadOnlyList<DiarizedWindow> windows)
{
    var locals = new List<LocalSpeaker>();
    var index = new Dictionary<(int Window, int Speaker), int>();
    for (var w = 0; w < windows.Count; w++)
    {
        foreach (var speaker in windows[w].Turns.Select(t => t.Speaker).Distinct().Order())
        {
            index[(w, speaker)] = locals.Count;
            locals.Add(new LocalSpeaker(w, windows[w].Prints?.GetValueOrDefault(speaker)));
        }
    }

    var global = SpeakerLinker.Link(locals, LinkSimilarity(_options), _options.Speakers);
    return windows
        .SelectMany((window, w) => window.Turns.Select(t => t with { Speaker = global[index[(w, t.Speaker)]] }))
        .OrderBy(t => t.Start)
        .ToList();
}
```

1. Achata cada par (janela, falante local) em uma lista de `LocalSpeaker`, lembrando a posição de cada um.
2. `SpeakerLinker.Link` devolve, para cada falante local, um número válido para a reunião inteira.
3. Reescreve o número de falante de cada turno e ordena por tempo.

### `CacheKey`, `Diarization`, `Config`, `Dispose`

```csharp
private string CacheKey() => Earshot.Core.CacheKey.For(
    "diarization-1",
    _window.Ticks.ToString(CultureInfo.InvariantCulture),
    FileSize(ModelCatalog.SegmentationPath(_model)),
    FileSize(ModelCatalog.SpeakerEmbeddingPath(_model)),
    _options.DiarizationThreshold.ToString(CultureInfo.InvariantCulture),
    _options.Speakers.ToString(CultureInfo.InvariantCulture));
```

`"diarization-1"` é uma versão de formato: incrementá-la invalida todos os caches antigos. Os modelos são
identificados pelo tamanho do arquivo (um modelo diferente = um tamanho diferente, na prática).

```csharp
var config = new OfflineSpeakerDiarizationConfig();
config.Segmentation.Pyannote.Model = segmentation;
config.Segmentation.NumThreads = _threads;
config.Segmentation.Provider = "cpu";
config.Embedding.Model = embedding;
config.Embedding.NumThreads = _threads;
config.Embedding.Provider = "cpu";
config.Clustering.NumClusters = numClusters;
config.Clustering.Threshold = _options.DiarizationThreshold;
config.MinDurationOn = 0.3f;
config.MinDurationOff = 0.5f;
return config;
```

| Configuração | Valor | Significado no sherpa-onnx |
|---|---|---|
| `Segmentation.Pyannote.Model` | `pyannote-segmentation-3-0.onnx` | Encontra fala e trocas de falante em janelas de 10 segundos |
| `Embedding.Model` | `wespeaker_en_voxceleb_resnet34.onnx` | Transforma fala em uma impressão de voz |
| `Clustering.NumClusters` | `-1` ou `Speakers` | `> 0` corta a árvore de clusters em exatamente esse número de falantes |
| `Clustering.Threshold` | `DiarizationThreshold` (0.5) | Caso contrário, a árvore é cortada nesta distância de cosseno |
| `MinDurationOn` | 0.3 s | Segmentos de fala mais curtos são descartados |
| `MinDurationOff` | 0.5 s | Pausas mais curtas que isso entre dois segmentos do mesmo falante são unidas |
| `Provider` | `"cpu"` | Sem GPU para a diarização |

`Config` lança `FileNotFoundException` quando falta um arquivo de modelo. `Diarization(numClusters)` cria o motor
uma vez, e só chama `SetConfig` quando o número de clusters muda, para que os modelos ONNX não sejam recarregados a
cada janela. `Dispose` libera o motor e o embedder (memória nativa).

---

## `LocalSpeaker` e `SpeakerLinker`

Arquivo: [`SpeakerLinker.cs`](../../../../src/Earshot.Core/Diarization/SpeakerLinker.cs).

```csharp
/// <summary>A speaker found in one window of a track, with their voice print (null when they spoke too little for one).</summary>
public readonly record struct LocalSpeaker(int Window, float[]? Print);
```

`SpeakerLinker.Link` é um pequeno **clustering aglomerativo** com uma restrição
(veja [Clustering](../08-concepts/clustering.md)):

```csharp
public static int[] Link(IReadOnlyList<LocalSpeaker> speakers, float minSimilarity, int count = 0)
{
    var prints = speakers.Select(s => s.Print is null ? null : Normalize(s.Print)).ToList();
    var groups = Enumerable.Range(0, speakers.Count).Select(i => new List<int> { i }).ToList();
    while (count <= 0 || groups.Count > count)
    {
        var best = double.NegativeInfinity;
        (int A, int B)? pair = null;
        for (var a = 0; a < groups.Count; a++)
        {
            for (var b = a + 1; b < groups.Count; b++)
            {
                if (!CanJoin(groups[a], groups[b], speakers, prints))
                {
                    continue;
                }

                var similarity = groups[a].SelectMany(i => groups[b].Select(j => (double)Dot(prints[i]!, prints[j]!))).Average();
                if (similarity > best)
                {
                    best = similarity;
                    pair = (a, b);
                }
            }
        }

        if (pair is not { } join || (count <= 0 && best < minSimilarity))
        {
            break;
        }

        groups[join.A].AddRange(groups[join.B]);
        groups.RemoveAt(join.B);
    }

    // number the groups 0, 1, 2... in the order of their first member
}

private static bool CanJoin(List<int> a, List<int> b, IReadOnlyList<LocalSpeaker> speakers, List<float[]?> prints) =>
    a.All(i => prints[i] is not null) &&
    b.All(i => prints[i] is not null) &&
    !a.Any(i => b.Any(j => speakers[i].Window == speakers[j].Window));
```

Passo a passo:

1. **Normaliza** cada impressão para comprimento 1. Assim, o produto escalar de duas impressões *é* a sua
   similaridade de cosseno.
2. Começa com cada falante local no seu próprio grupo.
3. Repete: entre todos os pares de grupos que **podem** ser juntados, encontra o mais parecido. "Parecido" = a
   **média** dos cossenos de todos os pares de membros (average linkage, ligação pela média).
4. Para quando nenhum par pode ser juntado, ou (sem um número conhecido) quando o melhor par fica abaixo de
   `minSimilarity`. Com um `count` conhecido, continua juntando (qualquer que seja a similaridade) até haver `count`
   grupos.
5. Numera os grupos pelo menor índice de membro (portanto, pela ordem das janelas).

**Podem ser juntados** (`CanJoin`): todo membro tem impressão, e os dois grupos **não compartilham nenhuma janela**.
Dois falantes da mesma janela já foram separados pela diarização, que os viu falar; o linker confia nisso.

**Exemplo resolvido** (do teste `Joins_the_same_voice_across_windows_and_keeps_different_voices_apart`):

| Falante local | Janela | Impressão |
|---|---|---|
| 0 | 0 | [1, 0, 0] |
| 1 | 0 | [0, 1, 0] |
| 2 | 1 | [0.05, 1, 0] |
| 3 | 1 | [1, 0.1, 0] |
| 4 | 2 | [0, 0, 1] |

- cos(1, 2) ≈ 0.999 → junta {1, 2}. cos(0, 3) ≈ 0.995 → junta {0, 3}.
- {0, 3} e {1, 2} compartilham janelas → não podem se juntar. {4} contra os outros: cosseno ≈ 0 < 0.7 → para.
- Resultado `[0, 1, 1, 0, 2]`: três pessoas.

O custo é aproximadamente cúbico no número de falantes locais, que é pequeno (*ilustrativo*: 8 janelas × 4
falantes = 32).

---

## `DiarizedWindow` e `DiarizationCache`

Arquivo: [`DiarizationCache.cs`](../../../../src/Earshot.Core/Diarization/DiarizationCache.cs).

```csharp
public sealed record DiarizedWindow(TimeSpan Start, TimeSpan End, IReadOnlyList<SpeakerTurn> Turns, IReadOnlyDictionary<int, float[]>? Prints);
```

O cache das janelas já diarizadas, salvo como `others.wav.diarization.json` (ou `me.wav.diarization.json`). A mesma
engrenagem do `ChunkCache` da transcrição (commit `0077452`: *"the transcription and diarization caches share one
cache file class and one key"*):

| Regra | Como |
|---|---|
| Mesmas configurações ou nada | `JsonCacheFile.Load` compara a chave guardada com `CacheKey()` |
| Limites exatos da janela | `Window(start, end)` compara os ticks de início e fim exatamente |
| Arquivo corrompido = vazio | aviso, depois sobrescrito |
| Gravado só quando muda, de forma atômica | `Changed()` + `SafeFile.WriteAllTextAtomic` |
| Variante só em memória | `InMemory(key)` para `earshot transcribe` em arquivos que não são do Earshot |

Formato JSON: `{"Key":"...","Windows":[{"Start":ticks,"End":ticks,"Turns":[[start,end,speaker],...],"Prints":[{"Speaker":0,"Print":[...]}]}]}`.
Os turnos são guardados como arrays `long[3]` para manter o arquivo compacto.

| Membro | Propósito |
|---|---|
| `PathFor(wav)` | `wav + ".diarization.json"` |
| `Load(wav, key)` / `InMemory(key)` | Abrir |
| `Count` | Número de janelas (testes) |
| `Window(start, end)` / `SetWindow(window)` | Ler / substituir |
| `Save()` | Gravar se mudou; falhas registradas no log, não lançadas |

---

## `SpeakerAssigner`

Arquivo: [`SpeakerAssigner.cs`](../../../../src/Earshot.Core/Diarization/SpeakerAssigner.cs).

Os segmentos do Whisper e os turnos da diarização são feitos separadamente, com limites diferentes. O
`SpeakerAssigner` dá a cada segmento um falante.

```csharp
private static int? BestSpeaker(TranscriptSegment segment, IReadOnlyList<SpeakerTurn> turns)
{
    var overlapBySpeaker = new Dictionary<int, double>();
    foreach (var turn in turns)
    {
        var overlap = Overlap(segment.Start, segment.End, turn.Start, turn.End);
        if (overlap > 0)
        {
            overlapBySpeaker[turn.Speaker] = overlapBySpeaker.GetValueOrDefault(turn.Speaker) + overlap;
        }
    }

    if (overlapBySpeaker.Count > 0)
    {
        return overlapBySpeaker.MaxBy(pair => pair.Value).Key;
    }

    // No overlap (segment boundaries are approximate): use the closest turn if it is near.
    var closest = turns.MinBy(turn => Distance(segment, turn));
    return Distance(segment, closest) <= NearbyTolerance ? closest.Speaker : null;
}
```

1. Soma, por falante, os segundos em que os turnos dele se sobrepõem ao segmento. Vence o falante com mais (um
   segmento que atravessa dois turnos vai para o dominante).
2. Nenhuma sobreposição: pega o turno mais próximo, se estiver a até `NearbyTolerance` (1 s).
3. Caso contrário, `null`: o segmento mantém o rótulo genérico ("Others").

### `Labels` (numeração)

```csharp
var speakerOf = segments.Select(segment => BestSpeaker(segment, turns)).ToList();

// Number speakers in order of first appearance in the transcript.
var numbers = new Dictionary<int, int>();
foreach (var speaker in speakerOf.OfType<int>())
{
    if (names?.ContainsKey(speaker) != true && !numbers.ContainsKey(speaker))
    {
        numbers[speaker] = numbers.Count + 1;
    }
}

return speakerOf.OfType<int>().Distinct().ToDictionary(
    speaker => speaker,
    speaker => names is not null && names.TryGetValue(speaker, out var name) ? name : Label(labelTemplate, numbers[speaker]));
```

- Os números seguem a **primeira aparição na transcrição**, não os números internos do sherpa-onnx: a primeira
  pessoa remota a falar é sempre "Speaker 1".
- Falantes reconhecidos pela voz recebem o nome e **não consomem um número**: o teste
  `Named_speakers_leave_the_numbers_to_the_others` dá `["Ana", "Speaker 1", "Speaker 2"]`.
- Falantes que nunca vencem um segmento não recebem rótulo nenhum.

`Label(template, n)` substitui `{n}` (sem diferenciar maiúsculas) em `Output.SpeakerLabelTemplate` (padrão
`"Speaker {n}"`; a validação exige `{n}`); um template vazio volta para `"Speaker {n}"`.

`Assign` = `Labels` + substituir o falante de cada segmento. Sem turnos, devolve **a mesma instância de lista**
(o teste `Without_turns_nothing_changes` usa `Assert.Same`).

No `SessionTranscriber.DiarizeTrack`, o template da faixa do **microfone** de uma reunião com outras faixas é
`MeLabel + " / " + SpeakerLabelTemplate` → `"Me / Speaker 1"`: uma pessoa na sala com você, no seu microfone.

---

## `IVoiceEmbedder` e `SherpaVoiceEmbedder`

Arquivo: [`VoiceEmbedder.cs`](../../../../src/Earshot.Core/Diarization/VoiceEmbedder.cs).

```csharp
public interface IVoiceEmbedder : IDisposable
{
    float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns);
}
```

Uma **impressão de voz** (speaker embedding) é um vetor de números que descreve como uma voz soa, produzido por uma
rede neural de modo que a mesma voz dê vetores próximos e vozes diferentes deem vetores distantes
([Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md)).

```csharp
public sealed class SherpaVoiceEmbedder(ModelOptions model, int? threads = null) : IVoiceEmbedder
{
    public static readonly TimeSpan MinSpeech = TimeSpan.FromSeconds(3);

    public float[]? Embed(string wavPath, IReadOnlyList<SpeakerTurn> turns, TimeSpan minSpeech)
    {
        if (turns.Count == 0 || turns.Sum(t => (t.End - t.Start).TotalSeconds) < minSpeech.TotalSeconds)
        {
            return null;
        }

        using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);

        var extractor = _extractor ??= Create();
        using var stream = extractor.CreateStream();
        foreach (var turn in turns)
        {
            var samples = reader.Read(turn.Start, turn.End - turn.Start);
            if (samples.Length > 0)
            {
                stream.AcceptWaveform(reader.SampleRate, samples);
            }
        }

        stream.InputFinished();
        return extractor.IsReady(stream) ? extractor.Compute(stream) : null;
    }
}
```

- Menos de `minSpeech` (3 s por padrão) no total → `null`: *"Less speech than this gives an unreliable print."*
- O áudio dos turnos é alimentado, um após o outro, em um único stream: a impressão descreve tudo junto.
- `IsReady` é a verificação do sherpa-onnx de "áudio suficiente para calcular".
- É o mesmo modelo WeSpeaker com que a diarização faz o clustering: as impressões tiradas aqui e as de dentro do
  sherpa-onnx vivem no mesmo "espaço de vozes".
- Threads: as informadas (o diarizador passa as suas) ou `SherpaThreads.For(background: false)`.

---

## `SpeakerRecognizer`

Arquivo: [`SpeakerRecognizer.cs`](../../../../src/Earshot.Core/Diarization/SpeakerRecognizer.cs).

### `Sample` (de qual fala sai uma impressão)

```csharp
public static readonly TimeSpan SampleLength = TimeSpan.FromSeconds(60);
public static readonly TimeSpan MinTurn = TimeSpan.FromSeconds(1);

public static IReadOnlyList<SpeakerTurn> Sample(IEnumerable<SpeakerTurn> turns, TimeSpan total, TimeSpan minTurn)
{
    var picked = new List<SpeakerTurn>();
    var sum = TimeSpan.Zero;
    foreach (var turn in turns.Where(t => t.End - t.Start >= minTurn).OrderByDescending(t => t.End - t.Start))
    {
        if (sum >= total)
        {
            break;
        }

        var length = turn.End - turn.Start;
        var take = length < total - sum ? length : total - sum;
        picked.Add(turn with { End = turn.Start + take });
        sum += take;
    }

    return picked.OrderBy(t => t.Start).ToList();
}
```

Os turnos **mais longos** primeiro (turnos longos são fala limpa; os curtos muitas vezes são uma palavra, uma
risada ou sobreposição), pulando turnos abaixo de `minTurn` (*"shorter ones are mostly a word or a noise"*), até
atingir `total` (60 s); o último turno é cortado para caber. O resultado volta a ser ordenado por tempo. Teste
`Voice_prints_come_from_the_longest_turns`: turnos de 0.5, 30, 40 e 5 s → o turno de 40 s + os primeiros 20 s do
turno de 30 s.

### `Prints`

```csharp
public static Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns, IVoiceEmbedder embedder) =>
    Prints(turns, speaker => embedder.Embed(wavPath, Sample(speaker, SampleLength, MinTurn)));

public static Dictionary<int, float[]> Prints(IReadOnlyList<SpeakerTurn> turns, Func<IEnumerable<SpeakerTurn>, float[]?> print)
{
    var prints = new Dictionary<int, float[]>();
    foreach (var speaker in turns.GroupBy(t => t.Speaker))
    {
        if (print(speaker) is { } value)
        {
            prints[speaker.Key] = value;
        }
    }

    return prints;
}
```

Uma impressão por falante, na ordem da primeira aparição (o `GroupBy` a preserva); um falante para quem a função
devolve `null` fica de fora. A segunda sobrecarga recebe uma função para que o diarizador possa encaixar a sua
alternativa de reserva.

### `Match` (dando nome aos falantes)

```csharp
public static IReadOnlyDictionary<int, (string Name, float Score)> Match(
    IReadOnlyDictionary<int, float[]> speakers,
    IReadOnlyList<KnownVoice> voices,
    float threshold)
{
    var pairs = speakers
        .SelectMany(s => voices.Select(v => (Speaker: s.Key, Voice: v.Name, Score: VoiceLibrary.Similarity(v, s.Value))))
        .Where(p => p.Score >= threshold)
        .OrderByDescending(p => p.Score);
    var result = new Dictionary<int, (string, float)>();
    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var (speaker, voice, score) in pairs)
    {
        if (!result.ContainsKey(speaker) && used.Add(voice))
        {
            result[speaker] = (voice, score);
        }
    }

    return result;
}
```

Um **pareamento guloso um-para-um**: pontua cada par (falante, voz conhecida), mantém os ≥ `threshold` e vai do mais
parecido para baixo, dando a cada falante no máximo um nome e cada nome a no máximo um falante. Dois falantes que
soam como a Ana: só o mais próximo vira "Ana" (teste `Each_person_names_one_speaker_the_most_alike_first`). Uma
pessoa não pode aparecer duas vezes em uma faixa.

`Recognize(wav, turns, voices, embedder, threshold)` = `Prints` + `Match` (vazio quando não há vozes ou turnos). O
`TranscribeCommand` o usa; o `SessionTranscriber` chama `Prints` e `Match` separadamente porque também salva as
impressões.

**O limiar 0.95.** De `TranscriptionOptions.VoiceThreshold`: *"Calibrated on real calls: from 0.95 no one
got a wrong name; below it, different people started to."* (commit `99ef93c`: vozes aprendidas na primeira metade
de três chamadas reais, reconhecidas na segunda). Um nome errado é pior que "Speaker 2", então o padrão é rigoroso.

---

## `KnownVoice` e `VoiceLibrary`

Arquivo: [`VoiceLibrary.cs`](../../../../src/Earshot.Core/Diarization/VoiceLibrary.cs).

```csharp
public sealed record KnownVoice(string Name, List<float[]> Samples, DateTimeOffset Added);
```

As pessoas que o usuário ensinou, em `%LOCALAPPDATA%\Earshot\voices.json` (`EarshotPaths.LocalDir`, que segue
`EARSHOT_HOME`). **Só impressões, nunca áudio**, e só neste computador.

| Membro | O que faz |
|---|---|
| `Load(path?)` | Arquivo ausente → biblioteca vazia. JSON inválido → `InvalidOperationException("Invalid voices file ...")` (não é esvaziado em silêncio: isso perderia as vozes do usuário no próximo salvamento). |
| `Add(name, embedding)` | Apara o nome (vazio → `ArgumentException`); encontra a pessoa sem diferenciar maiúsculas ou a cria; acrescenta a impressão **normalizada** (comprimento 1). Devolve a voz. |
| `Remove(name)` / `Find(name)` | Sem diferenciar maiúsculas, com espaços aparados. |
| `Save()` | JSON indentado, gravado de forma atômica (`SafeFile.WriteAllTextAtomic`). |
| `Similarity(voice, embedding)` | Cosseno entre `embedding` e a **soma das amostras da voz** (mesma direção que a média delas). Amostras de outro comprimento são ignoradas. |
| `Cosine(a, b)` | Cosseno simples; 0 quando os comprimentos diferem ou um vetor é zero. |

```csharp
public static float Similarity(KnownVoice voice, float[] embedding)
{
    if (voice.Samples.Count == 0)
    {
        return 0;
    }

    var mean = new float[voice.Samples[0].Length];
    foreach (var sample in voice.Samples.Where(s => s.Length == mean.Length))
    {
        for (var i = 0; i < mean.Length; i++)
        {
            mean[i] += sample[i];
        }
    }

    return Cosine(mean, embedding);
}
```

A variável se chama `mean`, mas guarda a soma: dividir pela quantidade não mudaria o cosseno, que só depende da
direção. Como as amostras são normalizadas antes de serem guardadas, cada amostra pesa o mesmo nessa direção.
Teste `Similarity_is_the_cosine_to_the_average_print`: amostras `[1,0]` e `[0,1]` → `[1,1]` pontua 1, `[1,0]`
pontua 0.707.

---

## `MeetingVoices`

Arquivo: [`MeetingVoices.cs`](../../../../src/Earshot.Core/Diarization/MeetingVoices.cs).

Depois que uma faixa é diarizada, o `SessionTranscriber.DiarizeTrack` salva **a impressão de cada falante por
rótulo** ao lado do áudio: `others.wav.voices.json`, por exemplo `{"Speaker 1":[...],"Ana":[...]}`. Por quê:
*"'earshot voices add --transcript' takes a person's print from here: exactly what recognition compares, without
processing the audio again."*

| Método | O que faz |
|---|---|
| `PathFor(wav)` | `wav + ".voices.json"` |
| `Save(wav, prints)` | Grava o JSON; um erro de I/O é um aviso, não uma falha. |
| `Find(wav, label)` | A impressão de um rótulo (sem diferenciar maiúsculas, com espaços aparados); `null` se ausente ou ilegível. |

O arquivo fica na pasta de áudio da reunião, então é apagado junto com o áudio pela retenção.

---

## `VoiceProblem`, `VoiceLesson` e `VoiceTeacher`

Arquivo: [`VoiceTeacher.cs`](../../../../src/Earshot.Core/Diarization/VoiceTeacher.cs). Movido para o Core para que a
CLI e a página Pessoas do app o compartilhem (commit `7415205`).

```csharp
public enum VoiceProblem { None, NoName, NoSpeakerModels, TooLittleSpeech, FileNotFound, AudioNotLinked, AudioGone, NoLines, NoSpeech }

public sealed record VoiceLesson(
    KnownVoice? Voice,
    string? Error,
    bool FromMeetingPrints = false,
    double Seconds = 0,
    IReadOnlyList<(string Name, float Score)>? SimilarVoices = null,
    VoiceProblem Problem = VoiceProblem.None)
{
    public static VoiceLesson Failed(VoiceProblem problem, string error, double seconds = 0) => new(null, error, Seconds: seconds, Problem: problem);
    public bool Succeeded => Voice is not null;
    public bool LittleSpeech => Voice is not null && !FromMeetingPrints && Seconds < 20;
}
```

`VoiceProblem` permite que o app mostre o motivo **no idioma do usuário**; `Error` é o texto em inglês para a CLI.
`LittleSpeech` (< 20 s de fala, não vinda de uma impressão salva) faz a interface sugerir acrescentar outra amostra
depois.

### Lendo uma transcrição

```csharp
[GeneratedRegex(@"^(?:\*\*)?\[(\d{2,}:\d{2}:\d{2})\] (.+?):(?:\*\*)? ")]
private static partial Regex LineRegex();
```

Corresponde aos dois formatos que o `TranscriptWriter` escreve: Markdown `**[00:00:05] Speaker 2:** text` e texto
simples `[00:00:05] Speaker 2: text`. O grupo 1 é o horário, o grupo 2 o rótulo.

| Método | O que faz |
|---|---|
| `Speakers(transcript)` | Rótulos distintos, na ordem de aparição. A página Pessoas os lista. |
| `IsMe(options, label)` | O rótulo é o usuário: `Output.MeLabel` ou um dos padrões anteriores `Me`, `Eu`, `Yo` (commit `d785746`: depois que "Me" virou "Eu", transcrições antigas ainda dizem "Me"). |
| `OnMicrophone(options, label)` | O usuário, ou `"<me> / ..."` (uma pessoa separada da faixa do microfone). Decide entre `me.wav` e `others.wav`. |
| `AudioDirectory(transcript)` | A pasta de áudio da reunião, a partir das 30 primeiras linhas: front matter Markdown `audio: "E:\\...\\<id>"` (sem escapes) ou o cabeçalho de texto `Audio: ...` nas 3 primeiras linhas. `null` quando o áudio não foi mantido. |

### `FromTranscript` → `FindSpeech` → `Learn`

```csharp
private static VoiceLesson? FindSpeech(EarshotOptions options, string transcript, string speaker, out string wav, out IReadOnlyList<SpeakerTurn> turns, out float[]? saved)
{
    // ... file exists? audio linked? (FileNotFound, AudioNotLinked)
    var label = speaker.Trim();
    wav = Path.Combine(audioDir, OnMicrophone(options, label) ? "me.wav" : "others.wav");
    // ... wav exists? (AudioGone: "retention may have deleted it")

    var timed = File.ReadLines(transcript)
        .Select(l => LineRegex().Match(l))
        .Where(m => m.Success)
        .Select(m => (Start: TimeSpan.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Speaker: m.Groups[2].Value.Trim()))
        .ToList();
    var lines = new List<(TimeSpan Start, TimeSpan End)>();
    for (var i = 0; i < timed.Count; i++)
    {
        if (timed[i].Speaker.Equals(label, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + 1 < timed.Count ? timed[i + 1].Start : timed[i].Start + MaxLine;
            lines.Add((timed[i].Start, end - timed[i].Start > MaxLine ? timed[i].Start + MaxLine : end));
        }
    }

    // ... no lines → NoLines (lists the speakers that exist)

    var track = wav;
    var found = lines.SelectMany(l => Speech(track, l.Start, l.End)).ToList();
    saved = MeetingVoices.Find(wav, label);
    // ... nothing found and no saved print → NoSpeech

    // With the meeting's print, the lines only tell how much the person spoke.
    turns = found.Count > 0 ? found : lines.Select(l => new SpeakerTurn(l.Start, l.End, 0)).ToList();
    return null;
}
```

1. Verifica a transcrição, a pasta de áudio vinculada e a faixa certa (`me.wav` ou `others.wav`).
2. Lê cada linha com horário. Uma transcrição só guarda horários de **início**, então supõe-se que uma linha do
   falante escolhido dura até a próxima linha começar, **limitada a 20 s** (`MaxLine`: *"the next line may be
   someone else's"*).
3. Dentro do tempo de cada linha, encontra a fala real com `Speech` (abaixo): o tempo de uma linha inclui pausas, e
   *"silence makes everyone's prints alike"*.
4. Procura a impressão que a reunião salvou para aquele rótulo.
5. Só falha se não houver nem fala nem impressão salva.

```csharp
private static List<SpeakerTurn> Speech(string wav, TimeSpan start, TimeSpan end)
{
    using var reader = new PcmTrackReader(wav);
    var samples = reader.Read(start, end - start);
    return Bridge(EnergySpeechDetector.Detect(samples, reader.SampleRate, start), WordGap)
        .Where(r => r.Duration >= TimeSpan.FromSeconds(0.5))
        .Select(r => new SpeakerTurn(r.Start, r.End, 0))
        .ToList();
}

internal static List<TimeRange> Bridge(IReadOnlyList<TimeRange> ranges, TimeSpan gap)
{
    // joins ranges whose gap is shorter than `gap`
}
```

`Bridge` com `WordGap` = 0.3 s: o commit `b5d3d1f` descobriu que o detector de energia *"cut ordinary speech into
pieces too short to count"* (as pausas entre palavras); juntar pausas menores que 0.3 s mantém uma frase inteira, e
depois os trechos menores que 0.5 s são descartados. Teste `Pauses_between_words_keep_a_stretch_whole`:
`[0–0.35, 0.5–0.85, 1.0–1.35, 3–3.4]` → `[0–1.35, 3–3.4]`.

```csharp
private static VoiceLesson Learn(EarshotOptions options, VoiceLibrary library, string name, string wav, IReadOnlyList<SpeakerTurn> turns, float[]? saved)
{
    if (string.IsNullOrWhiteSpace(name)) return VoiceLesson.Failed(VoiceProblem.NoName, "Give the person's name.");

    var sample = SpeakerRecognizer.Sample(turns, SpeakerRecognizer.SampleLength, SpeakerRecognizer.MinTurn);
    var seconds = sample.Sum(t => (t.End - t.Start).TotalSeconds);
    var print = saved;
    if (print is null)
    {
        // Only working the print out of the audio needs the speaker models.
        if (!ModelCatalog.DiarizationModelsPresent(options.Model)) return VoiceLesson.Failed(VoiceProblem.NoSpeakerModels, "...");
        using var embedder = new SherpaVoiceEmbedder(options.Model);
        print = embedder.Embed(wav, sample);
    }

    if (print is null) return VoiceLesson.Failed(VoiceProblem.TooLittleSpeech, $"Too little speech to learn the voice ({seconds:0} s; at least 3 s).", seconds);

    var similar = library.Voices
        .Where(v => !v.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
        .Select(v => (v.Name, Score: VoiceLibrary.Similarity(v, print)))
        .Where(v => v.Score >= options.Transcription.VoiceThreshold)
        .OrderByDescending(v => v.Score)
        .ToList();
    var voice = library.Add(name, print);
    library.Save();
    return new VoiceLesson(voice, null, saved is not null, seconds, similar);
}
```

(Encurtado: o código real tem chaves e as mensagens completas.)

- A **impressão salva vence**: é exatamente o que o reconhecimento comparou durante aquela reunião, e não precisa
  de modelos (teste `The_print_saved_with_the_meeting_is_learned_as_it_is`).
- Caso contrário, a impressão é calculada a partir de até 60 s da fala encontrada.
- **Vozes parecidas:** se a nova impressão já está a ≥ `VoiceThreshold` de *outra* pessoa conhecida, a lição ainda
  dá certo, mas as relata, para que a CLI avise *"check it is the right person"*.

### `FromAudio`

Converte qualquer arquivo de áudio (wav, mp3, m4a...) em um WAV temporário de 16 kHz mono, trata o arquivo inteiro
como um turno e chama `Learn` (que usa os seus primeiros 60 s). O arquivo temporário é sempre apagado. Nenhuma
detecção de fala é feita aqui: espera-se que o clipe contenha só aquela pessoa falando (README: "20 s or more of
that person").

---

## `SherpaThreads`

Arquivo: [`SherpaThreads.cs`](../../../../src/Earshot.Core/Diarization/SherpaThreads.cs).

```csharp
public static int For(bool background) => background
    ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
    : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
```

| Máquina | Primeiro plano (depois da reunião) | Segundo plano (durante a chamada) |
|---|---|---|
| 4 processadores lógicos | 2 | 1 |
| 8 | 4 | 2 |
| 16 | 8 | 4 |
| 32 | 8 | 4 |

Durante uma chamada, a CPU é dividida com o app de reunião (vídeo, codificação de áudio); a diarização em segundo
plano não pode fazer a chamada engasgar. Enquanto isso, o Whisper roda na GPU, então os dois não competem muito.

---

## E se...?

| Situação | O que acontece |
|---|---|
| Faltam os modelos de diarização | `Config` lança exceção; `SessionTranscriber.Diarize` a captura, registra *"speaker diarization failed; keeping generic labels"* e mantém "Others". A transcrição nunca se perde (teste `A_diarization_failure_keeps_the_transcript`). |
| O embedder falha (impressões de voz) | `VoicePrints` registra o erro e não devolve nenhuma: os falantes continuam numerados, sem nomes, sem `voices.json` salvo (teste `A_voice_recognition_failure_keeps_numbered_speakers`). |
| `voices.json` está corrompido | `RecognizeVoices` registra um aviso e não nomeia ninguém. `earshot voices` falha com a mensagem "Invalid voices file". |
| Um falante quase não diz nada em uma janela | Nenhuma impressão com qualidade de reconhecimento; a alternativa com qualidade de junção (≥ 0.5 s) é tentada; se ainda assim não houver, esse falante local não pode ser juntado e vira um falante separado da reunião. |
| `Speakers = 3`, mas uma janela dividiu uma pessoa em duas | O linker nunca junta dois falantes da mesma janela, então a reunião pode terminar com mais de 3 falantes. |
| A reunião termina enquanto uma janela está sendo diarizada | Não é interrompível. `StopAsync` não espera; o `Diarize` final espera no gate da faixa e reaproveita a janela terminada. |
| As configurações de diarização mudam entre a passada ao vivo e a final | A chave do cache difere, então todas as janelas são diarizadas de novo no fim. |
| Uma faixa mais curta que uma janela | Uma janela, sem junção, sem impressões durante a diarização; `Speakers` passado direto ao sherpa-onnx. |
| `DiarizationWindowMinutes = 0` | A faixa inteira de uma vez depois da reunião, como antes de existirem as janelas. `Prediarize` não faz nada. |
| Duas pessoas com vozes muito parecidas | A diarização pode juntá-las; o reconhecimento com 0.95 pode não nomear nenhuma. README: "overlapping speech and very similar voices can be mixed up". |
| Ensinar a partir de uma reunião cujo áudio foi apagado | `AudioGone`: *"retention may have deleted it"*. |
| Ensinar "Speaker 1" cujas linhas são silenciosas, mas uma impressão foi salva | Funciona a partir da impressão salva. |

## Configurações que afetam este módulo

Todas ao vivo (trocadas pelo `LiveConfig`, lidas na próxima reunião ou transcrição).

| Chave | Padrão | Validação | Efeito |
|---|---|---|---|
| `Transcription.Diarization` | `false` | — | Diarizar a faixa "Others". |
| `Transcription.DiarizeMicrophone` | `false` | — | Diarizar também a faixa do microfone (reuniões presenciais). |
| `Transcription.Speakers` | `0` (automático) | 0–20 | Número conhecido de falantes. |
| `Transcription.DiarizationWindowMinutes` | `10` | 0, ou 2–240 | Duração da janela; 0 = faixa inteira depois da reunião. |
| `Transcription.DiarizationThreshold` | `0.5` | > 0 e < 2 | Distância de clustering do sherpa-onnx; também define a similaridade de junção (`1.2 − threshold`, limitada a 0.1–0.95). Maior = menos falantes. |
| `Transcription.VoiceThreshold` | `0.95` | — (sem verificação no `ConfigValidator`) | Cosseno necessário para nomear um falante; também o aviso de "voz parecida" ao ensinar. |
| `Output.SpeakerLabelTemplate` | `Speaker {n}` | precisa conter `{n}` | Rótulo dos falantes numerados. |
| `Output.MeLabel` | `Me` (conforme o idioma na instalação) | — | Decide em qual faixa um rótulo está ao ensinar. |
| `Model.Directory` | pasta de modelos | — | Onde ficam os dois modelos ONNX. |

Linha de comando: `earshot transcribe <file> --diarize` (ou `--speakers N`, que o implica); `earshot models download
--diarization`; `earshot voices`, `voices add <name> --transcript <file> --speaker "<label>"`, `voices add <name>
--audio <clip>`, `voices remove <name>`.

## Testes

Em [`tests/Earshot.Tests/Diarization`](../../../../tests/Earshot.Tests/Diarization):

| Classe (arquivo) | Teste | O que prova |
|---|---|---|
| `SpeakerAssignerTests` (`DiarizationTests.cs`) | `Labels_segments_by_largest_overlap_and_numbers_by_first_appearance` | Os falantes brutos 7 e 3 viram "Pessoa 1" e "Pessoa 2" pela primeira aparição. |
| | `Segment_spanning_two_turns_goes_to_the_dominant_speaker` | Vence a maior sobreposição total. |
| | `Uses_a_nearby_turn_when_boundaries_do_not_overlap_and_keeps_label_when_far` | Tolerância de 1 s; segmentos distantes mantêm "Others". |
| | `Without_turns_nothing_changes` | A mesma instância é devolvida. |
| `SessionDiarizationTests` | `Other_participants_get_individual_labels` | Só `others.wav` é diarizado; "Me" fica intocado. |
| | `Disabled_by_default` | Nenhuma chamada ao diarizador; linhas unidas sob "Others". |
| | `Known_voices_get_their_name_and_the_others_are_numbered` | "Ana" reconhecida; impressões salvas por rótulo em `others.wav.voices.json`. |
| | `Keeps_the_speakers_prints_even_without_known_voices` | Impressões salvas mesmo com a biblioteca vazia. |
| | `A_voice_recognition_failure_keeps_numbered_speakers` | Falha do embedder não é fatal. |
| | `A_diarization_failure_keeps_the_transcript` | Falha do diarizador mantém os rótulos genéricos; sessão `Done`. |
| `VoiceTests` | `Keeps_voices_by_name_across_loads` | Nomes sem diferenciar maiúsculas, amostras normalizadas, remoção, nome vazio rejeitado. |
| | `Similarity_is_the_cosine_to_the_average_print` | Cosseno com a impressão média; comprimentos diferentes → 0. |
| | `Each_person_names_one_speaker_the_most_alike_first` | Pareamento guloso um-para-um com limiar. |
| | `Voice_prints_come_from_the_longest_turns` | `Sample` escolhe os turnos mais longos até 60 s. |
| | `Each_speaker_gets_a_print_from_their_turns_of_a_second_or_more` | Turnos < 1 s ignorados; nenhuma impressão para esse falante. |
| | `Prints_follow_the_order_speakers_first_talk_and_leave_out_those_without_one` | Ordem e tratamento de `null`. |
| | `The_speaker_models_use_fewer_threads_beside_a_meeting` | Fórmula do `SherpaThreads`. |
| | `Named_speakers_leave_the_numbers_to_the_others` | Nomes não consomem números. |
| `VoiceTeacherTests` | `Speech_with_pauses_between_words_is_found` | Fala encontrada (chega até o ponto de precisar dos modelos). |
| | `Silent_lines_and_missing_speakers_say_which_it_is` | `NoSpeech` vs `NoLines` (com a lista de falantes). |
| | `The_print_saved_with_the_meeting_is_learned_as_it_is` | Impressão salva usada sem modelos. |
| | `The_user_is_known_by_the_label_of_older_transcripts_too` | `IsMe` com rótulos antigos; "Meire" não é "Me". |
| | `A_person_split_from_an_older_microphone_track_is_learned_from_it` | "Me / Speaker 1" → `me.wav`. |
| | `Pauses_between_words_keep_a_stretch_whole` | `Bridge`. |
| `SpeakerLinkerTests` (`WindowedDiarizationTests.cs`) | cinco testes | Junção entre janelas, nunca dentro de uma janela, limiar, número conhecido, falantes sem impressão. |
| `DiarizationWindowsTests` | `A_track_is_diarized_in_ten_minute_windows_the_last_one_shorter`, `Window_minutes_zero_diarizes_the_whole_track_at_once`, `The_link_threshold_follows_the_clustering_threshold`, `The_cache_keeps_windows_by_their_exact_bounds_and_settings`, `An_in_memory_cache_writes_nothing` | Janelas, validação das configurações, limiar de junção, regras do cache. |
| `LiveDiarizationTests` | `Tracks_that_tell_speakers_apart_are_diarized_after_each_pass` | Uma passada ao vivo dispara `Prediarize`; `Diarized` atualizado. |
| | `Stopping_does_not_wait_for_a_window_being_diarized` | `StopAsync` retorna enquanto uma janela roda; o diarizador é liberado depois que ela termina. |
| | `Without_tracks_to_diarize_nothing_is_diarized` | Sem caminhos → nenhuma chamada. |

Nenhum teste executa o próprio sherpa-onnx: os modelos reais não fazem parte da suíte de testes.

## Autoavaliação

1. Por que a faixa "Others" é diarizada em janelas de 10 minutos em vez de toda de uma vez?
   <details><summary>Resposta</summary>Para que cada janela possa ser diarizada enquanto a reunião ainda está sendo gravada. Quando a reunião termina, só sobra a última janela: depois de uma chamada de 75 minutos, a transcrição ficou pronta em 99 s em vez de cerca de 12 minutos, com os falantes concordando com a diarização da faixa inteira mais ou menos tanto quanto uma pequena mudança de configuração concorda.</details>
2. O falante 0 da janela 1 e o falante 0 da janela 2: são a mesma pessoa?
   <details><summary>Resposta</summary>Não necessariamente. Os números de falante são locais a cada janela. O `SpeakerLinker` decide, a partir das impressões de voz, quais falantes locais são a mesma pessoa.</details>
3. Por que o `SpeakerLinker` nunca junta dois falantes da mesma janela, mesmo com impressões quase idênticas?
   <details><summary>Resposta</summary>A diarização viu os dois naquela janela e os separou (por exemplo, pela alternância de turnos). O linker confia nessa decisão; juntá-los contradiria uma evidência que as impressões sozinhas não têm.</details>
4. Contra o que `GC.KeepAlive(callback)` protege em `DiarizeWindow`?
   <details><summary>Resposta</summary>O delegate de progresso é passado para código nativo. Sem uma referência gerenciada depois da chamada, o coletor de lixo poderia recolhê-lo enquanto o sherpa-onnx ainda o chama, causando um crash. `KeepAlive` o mantém alcançável até `ProcessWithCallback` retornar.</details>
5. Dois falantes pontuam 0.97 e 0.98 contra "Ana". O que a transcrição mostra?
   <details><summary>Resposta</summary>O falante de 0.98 vira "Ana"; o outro continua numerado ("Speaker 1"...). `Match` é um-para-um, do mais parecido para baixo.</details>
6. Por que `VoiceThreshold` é 0.95 por padrão, e o que acontece ao aumentá-lo?
   <details><summary>Resposta</summary>Ele foi calibrado em chamadas reais: a partir de 0.95, ninguém recebeu um nome errado. Aumentá-lo dá menos nomes, mais seguros (mais falantes continuam como "Speaker N").</details>
7. Ao ensinar a partir de uma transcrição, por que o Earshot prefere a impressão salva com a reunião?
   <details><summary>Resposta</summary>É exatamente a impressão que o reconhecimento comparou durante aquela reunião, não precisa dos modelos de falante e funciona mesmo quando a pessoa falou baixo (o detector de energia poderia não encontrar fala nenhuma).</details>
8. Quantas threads a diarização usa em um notebook de 8 processadores durante uma chamada, e depois dela?
   <details><summary>Resposta</summary>2 durante a chamada (`8 / 4`, no máximo 4) e 4 depois dela (`8 / 2`, no máximo 8).</details>
