# Detecção de atividade de voz

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** a detecção de atividade de voz (VAD, *voice activity detection*) marca quais trechos de uma faixa
> de áudio têm alguém falando, para que as etapas caras (Whisper, impressões de voz) só rodem sobre fala.

## O problema que resolve

Uma faixa de reunião é, na maior parte, *não* fala. Na faixa do microfone você fica em silêncio enquanto os outros
falam; na faixa "Others" há pausas, digitação, ruído de fundo. Rodar o Whisper sobre silêncio é:

- **lento**: cada janela de 30 segundos custa o mesmo, com ou sem fala;
- **arriscado**: diante de silêncio ou ruído, o Whisper tende a "ouvir" frases feitas ("Thanks for watching",
  "[Music]"), veja [Alucinações e eco](hallucinations-and-echo.md).

Um VAD responde a uma pergunta bem mais fácil que o reconhecimento de fala: **fala ou não, neste quadro curto?** Ele
roda rápido, mesmo na CPU, e deixa o Whisper pular o resto.

## Analogia

> 💡 **Analogia.** Um VAD é como um escrivão de tribunal que só acorda o estenógrafo quando alguém na tribuna começa a
> falar. O escrivão não precisa entender as palavras, só perceber uma voz. Onde a analogia falha: um escrivão simples
> (o detector de energia) acorda o estenógrafo também por uma porta batendo; um treinado (o Silero) sabe distinguir
> uma porta de uma voz.

## Como funciona

### VAD baseado em energia (o simples)

Corte o áudio em quadros curtos, calcule o volume de cada quadro como o **RMS** (root mean square) das suas amostras
e chame um quadro de "fala" quando o RMS estiver acima de um limiar ([RMS e decibéis](rms-and-decibels.md)). Quadros
de fala consecutivos formam um intervalo.

O `EnergySpeechDetector` do Earshot: quadros de **30 ms** (480 amostras a 16 kHz), limiar **0,01** (as amostras ficam
em [−1, 1]; 0,01 ≈ −40 dBFS).

**Exemplo completo** (valores de RMS *ilustrativos*, um por quadro de 30 ms):

| Quadro | 0 | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| RMS | 0.002 | 0.004 | 0.05 | 0.08 | 0.03 | 0.006 | 0.003 |
| ≥ 0,01? | não | não | **sim** | **sim** | **sim** | não | não |

→ um intervalo, quadros 2–4: de 60 ms a 150 ms.

Fraquezas: qualquer ruído alto é "fala"; quem fala baixo pode ficar abaixo do limiar; as pausas entre as palavras
dividem uma frase em muitos pedaços curtos.

### VAD baseado em modelo (Silero)

O **Silero VAD** é uma pequena rede neural treinada com muitas horas de fala e de não fala (ruído, música, silêncio).
Para cada quadro curto de áudio de 16 kHz, ele produz uma **probabilidade de fala** entre 0 e 1. Regras então
transformam as probabilidades em intervalos. As configurações do Earshot (`WhisperTranscriber`):

| Regra | Valor | Efeito |
|---|---|---|
| Limiar | 0.5 | probabilidade ≥ 0,5 = fala |
| Fala mínima | 250 ms | rajadas mais curtas (um clique, uma tosse) são descartadas |
| Silêncio mínimo | 500 ms | um intervalo só termina depois de 500 ms abaixo do limiar, então as pausas entre palavras não o dividem |
| Margem de fala | 200 ms | acrescentada em volta de cada intervalo para que as bordas das palavras não sejam cortadas |

O Earshot roda o Silero pelo **VAD do próprio whisper.cpp** (`WhisperVadFactory` no Whisper.net), com o arquivo de
modelo `ggml-silero-v6.2.0.bin` na pasta de modelos.

### Dos intervalos aos pedaços do Whisper

```mermaid
flowchart LR
    A["faixa"] --> B["janelas de 5 min"]
    B --> C["Silero (ou energia)"]
    C --> D["intervalos"]
    D --> E["margem de 250 ms"]
    E --> F["junta lacunas ≤ 1 s<br/>teto de 28 s"]
    F --> G["pedaços para o Whisper"]
```

Exemplo *ilustrativo*: o Silero encontra 10,0–14,0 s e 14,6–20,0 s. Depois de 250 ms de margem, eles ficam 9,75–14,25
e 14,35–20,25; a lacuna é de 0,1 s, então eles se juntam num pedaço 9,75–20,25 s (10,5 s, abaixo de 28 s).

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`WhisperTranscriber.DetectSpeech`](../03-modules/core-transcription.md#detectspeech-encontrando-os-trechos) | Roda o Silero (ou o detector de energia) sobre janelas de 5 minutos de uma faixa; guarda em cache as janelas completas. |
| [`WhisperTranscriber.CreateVadProcessor`](../03-modules/core-transcription.md#createvadprocessor) | Carrega o Silero com os limiares acima; recorre à energia, uma vez, se ele estiver ausente ou quebrado. |
| [`EnergySpeechDetector`](../03-modules/core-transcription.md#energyspeechdetector) | O VAD de reserva: RMS por quadro de 30 ms ≥ 0,01. |
| [`SpeechRegions`](../03-modules/core-transcription.md#timerange-e-speechregions) | Acrescenta margem, junta e divide os intervalos do VAD em pedaços. |
| [`ChunkCache`](../03-modules/core-transcription.md#chunkcache) | Guarda os intervalos de cada janela completa de 5 minutos, para que uma faixa que cresce seja analisada uma vez só. |
| [`VoiceTeacher.Speech`](../03-modules/core-diarization.md#voiceproblem-voicelesson-e-voiceteacher) | Usa o detector de energia dentro de uma linha da transcrição e depois junta lacunas abaixo de 0,3 s, para encontrar a fala da qual uma impressão de voz é tirada. |
| [`ModelDownloader.DownloadVadAsync`](../03-modules/core-transcription.md#modeldownloader) | Baixa o modelo Silero. |
| Configuração `Model.UseVad` | `true` (padrão) = Silero; `false` = detector de energia. |

O modelo de segmentação pyannote da [diarização](../02-fundamentals/04-speaker-diarization.md) também detecta fala,
como parte do seu trabalho; ele não é usado como VAD para o Whisper.

## 🧪 Experimente

> 🧪 **Experimente.** Rode a lógica do detector de energia do Earshot sobre um sinal sintético: 1 s de quase silêncio,
> 1 s de um tom, 1 s de quase silêncio. Salve como `vad.cs` e rode `dotnet run vad.cs` (.NET 10 ou posterior):
>
> ```csharp
> const int rate = 16000, frame = rate * 30 / 1000;   // 30 ms = 480 samples, as in EnergySpeechDetector
> var rng = new Random(1);
> var samples = new float[rate * 3];
> for (var i = 0; i < samples.Length; i++)
> {
>     var noise = (float)(rng.NextDouble() - 0.5) * 0.004f;               // RMS ≈ 0.001
>     var tone = i >= rate && i < 2 * rate ? 0.1f * MathF.Sin(2 * MathF.PI * 220 * i / rate) : 0;
>     samples[i] = noise + tone;
> }
>
> int? start = null;
> for (var f = 0; f < samples.Length / frame; f++)
> {
>     double sum = 0;
>     for (var i = f * frame; i < (f + 1) * frame; i++) sum += samples[i] * samples[i];
>     var speech = Math.Sqrt(sum / frame) >= 0.01;
>     if (speech) start ??= f;
>     else if (start is { } s) { Console.WriteLine($"speech {s * 0.03:0.00}s – {f * 0.03:0.00}s"); start = null; }
> }
> if (start is { } open) Console.WriteLine($"speech {open * 0.03:0.00}s – end");   // a range still open at the end
> ```
>
> Ele imprime um intervalo, cerca de 0.99 s – 2.01 s (limites de quadro, 30 ms cada). Aumente o ruído para `0.05f` e
> veja a "fala" se espalhar pela faixa inteira: o motivo de um VAD treinado como o Silero ser o preferido.

## Para ir mais fundo

- 📚 [Silero VAD](https://github.com/snakers4/silero-vad)
- 📚 [whisper.cpp (README, seção sobre detecção de atividade de voz)](https://github.com/ggml-org/whisper.cpp)
- 📚 [Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Voice activity detection (Wikipédia)](https://en.wikipedia.org/wiki/Voice_activity_detection)

## Autoavaliação

1. Cite dois motivos pelos quais o Earshot roda um VAD antes do Whisper.
   <details><summary>Resposta</summary>Velocidade (o silêncio é pulado) e menos alucinações (o Whisper tende a inventar frases feitas no silêncio ou no ruído).</details>
2. O que a regra de "silêncio mínimo de 500 ms" do Silero evita?
   <details><summary>Resposta</summary>Que pausas curtas entre palavras dividam uma frase em muitos intervalos: um intervalo só termina depois de 500 ms abaixo do limiar.</details>
3. Quando o Earshot usa o detector de energia em vez do Silero?
   <details><summary>Resposta</summary>Quando `Model.UseVad` é false, quando o arquivo do modelo Silero está ausente, ou quando ele falha ao carregar (e aí pelo resto da vida daquele transcritor).</details>
4. Por que o Earshot acrescenta 250 ms de margem aos intervalos de fala antes de juntá-los?
   <details><summary>Resposta</summary>Para que as bordas das palavras cortadas pelo VAD ou pelo limite de uma janela de 5 minutos sejam mantidas, e para que intervalos divididos num limite de janela se sobreponham e voltem a se juntar num único pedaço.</details>
5. Qual limiar o detector de energia usa, em dBFS?
   <details><summary>Resposta</summary>Um RMS de 0,01, que é 20·log10(0,01) = −40 dBFS.</details>
