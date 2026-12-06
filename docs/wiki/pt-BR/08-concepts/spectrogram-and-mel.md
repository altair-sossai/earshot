# Espectrograma e escala mel

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um espectrograma é uma imagem do som (o tempo na horizontal, a altura na vertical, o volume como
> brilho), e a escala mel curva o eixo das alturas para que ele corresponda a como as pessoas ouvem; juntos, como um
> *espectrograma log-mel*, eles são o que o Whisper de fato "vê".

## O problema que resolve

Uma faixa WAV é uma lista de valores de pressão do ar ao longo do tempo ([Amostragem e PCM](sampling-and-pcm.md)).
Essa lista esconde o que importa para a fala. A vogal "a" dita duas vezes dá números completamente diferentes, mas a
mesma **mistura de alturas** (frequências). A fala é reconhecida por quais frequências estão fortes e por como isso
muda ao longo do tempo. Por isso, antes que qualquer rede neural olhe para a fala, o áudio é transformado numa
descrição das **frequências ao longo do tempo**.

## Analogia

> 💡 **Analogia.** Um espectrograma é como a partitura de uma peça de piano em vez de uma gravação dela: na horizontal
> da página está o tempo, na vertical está a altura, e o quanto cada nota é escura diz o quão alta ela soa. A escala
> mel é como o teclado de um piano: as teclas são igualmente espaçadas para o ouvido, mas as frequências físicas não
> (cada oitava dobra a frequência). Onde a analogia falha: a fala não é feita de notas limpas; cada quadro contém
> energia em muitas frequências ao mesmo tempo, como um acorde com centenas de notas.

## Como funciona

### 1. Cortar o áudio em quadros curtos

Pegue uma janela curta de áudio, curta o bastante para que o som quase não mude dentro dela. O Whisper usa janelas de
**25 ms** (400 amostras a 16 kHz), avançadas **10 ms** (160 amostras) de cada vez. As janelas se sobrepõem.

30 segundos de áudio ÷ 10 ms = **3000 quadros**.

### 2. Medir as frequências em cada quadro (transformada de Fourier)

A **transformada de Fourier** (calculada de forma rápida com o algoritmo FFT) responde: "quanto de cada frequência há
neste quadro?". O resultado para um quadro é um **espectro**: energia por faixa (bin) de frequência, de 0 Hz até
metade da taxa de amostragem. A 16 kHz, a frequência mais alta é 8 kHz (a **frequência de Nyquist**). A fala humana
vive principalmente abaixo de 8 kHz, e é por isso que 16 kHz bastam para o reconhecimento de fala, e por isso que o
Earshot grava a 16 kHz (`TrackWriter.SampleRate = 16000`).

Empilhe os espectros de todos os quadros lado a lado: isso é um **espectrograma**.

```
pitch ↑
8 kHz │ ░░░░          ░░░
      │ ▒▒▒░    ░░    ▒▒░░
      │ ▓▓▒▒░  ░▒▒░   ▓▒▒░
0 Hz  │ ████▓░ ▒▓▓▒░  ██▓▒
      └──────────────────────→ time
        "bom"   "dia"  "a todos"      (illustrative)
```

### 3. Curvar o eixo das alturas: a escala mel

O ouvido não escuta a frequência de forma linear. De 100 Hz para 200 Hz soa como um salto grande (uma oitava); de
7 000 Hz para 7 100 Hz mal se percebe. A **escala mel** converte hertz numa unidade de "altura percebida". Uma
fórmula comum:

```
mel(f) = 2595 · log10(1 + f / 700)
```

Valores calculados:

| Frequência | Mel |
|---|---|
| 100 Hz | 150 |
| 1 000 Hz | 1 000 |
| 4 000 Hz | 2 146 |
| 8 000 Hz | 2 840 |

De 0 a 1 000 Hz se usam 1 000 mel; de 1 000 a 8 000 Hz (sete vezes mais largo) se usam só 1 840. Um **banco de
filtros mel** é um conjunto de filtros triangulares sobrepostos, igualmente espaçados em mel: estreitos nas
frequências baixas, largos nas altas. Cada filtro soma a energia sob ele num único número. O Whisper usa **80**
filtros (**128** no `large-v3` e no `large-v3-turbo`, a família do modelo padrão do Earshot, `large-v3-q5_0`).

### 4. Tirar o logaritmo

O volume também é percebido de forma logarítmica ([RMS e decibéis](rms-and-decibels.md)). Tirar o log da energia de
cada filtro comprime a faixa enorme entre um sussurro e um grito. O resultado é o **espectrograma log-mel**: para 30 s
de áudio, uma grade de 3000 × 80 (ou 3000 × 128) números. O Whisper a normaliza e a entrega ao seu encoder.

```mermaid
flowchart LR
    A["amostras de 16 kHz<br/>480 000 para 30 s"] --> B["quadros de 25 ms<br/>a cada 10 ms"]
    B --> C["FFT por quadro<br/>(espectro 0–8 kHz)"]
    C --> D["banco de filtros mel<br/>80 ou 128 filtros"]
    D --> E["log"]
    E --> F["espectrograma log-mel<br/>3000 × 128"]
    F --> G[encoder do Whisper]
```

### Por que 30 segundos é fixo

O encoder do Whisper foi treinado com exatamente 3000 quadros. Um áudio mais curto é completado com silêncio, um mais
longo é cortado em janelas. É por isso que o Earshot corta a fala em pedaços de no máximo **28 segundos**
(`WhisperTranscriber.MaxChunk`), cada um cabendo numa janela.

## Onde aparece no Earshot

O Earshot nunca calcula um espectrograma por conta própria: quem faz isso é o whisper.cpp, dentro da biblioteca
nativa. O conceito explica várias escolhas do Earshot.

| Classe | O que faz com isso |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md) | Reamostra toda faixa para 16 kHz mono: a taxa que o espectrograma do Whisper espera. |
| [`PcmTrackReader.OpenWhisperTrack`](../03-modules/core-audio.md) | Recusa faixas que não sejam de 16 kHz. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md#whispertranscriber) | Pedaços ≤ 28 s (uma janela de espectrograma de 30 s); completa com silêncio os pedaços < 1,2 s. |
| [`ModelCatalog`](../03-modules/core-transcription.md#modelinfo-e-modelcatalog) | Os arquivos de modelo ggml contêm os filtros mel junto com os pesos. |
| Modelos do sherpa-onnx ([Diarização](../03-modules/core-diarization.md)) | Os modelos de segmentação e de embedding calculam as suas próprias características espectrais a partir do mesmo áudio de 16 kHz. |

## 🧪 Experimente

> 🧪 **Experimente.** Calcule o valor mel de algumas frequências e a energia de um tom puro em algumas faixas de
> frequência, com uma transformada de Fourier ingênua. Salve como `mel.cs` e rode `dotnet run mel.cs` (.NET 10 ou
> posterior):
>
> ```csharp
> const int rate = 16000;
> foreach (var f in new[] { 100, 440, 1000, 4000, 8000 })
>     Console.WriteLine($"{f,5} Hz = {2595 * Math.Log10(1 + f / 700.0),6:0} mel");
>
> // 25 ms frame (400 samples) of a 440 Hz tone.
> var frame = new double[400];
> for (var n = 0; n < frame.Length; n++) frame[n] = Math.Sin(2 * Math.PI * 440 * n / rate);
>
> // Energy at a few frequencies (a real FFT computes all 201 bins at once).
> foreach (var f in new[] { 200, 400, 440, 480, 1000, 3000 })
> {
>     double re = 0, im = 0;
>     for (var n = 0; n < frame.Length; n++)
>     {
>         re += frame[n] * Math.Cos(2 * Math.PI * f * n / rate);
>         im -= frame[n] * Math.Sin(2 * Math.PI * f * n / rate);
>     }
>     Console.WriteLine($"{f,5} Hz energy: {Math.Log10(1e-9 + re * re + im * im),6:0.0} (log10)");
> }
> ```
>
> A energia tem o seu pico perto de 440 Hz. Com só 400 amostras, frequências vizinhas (400, 480 Hz) também mostram
> energia: um quadro de 25 ms não consegue separar frequências mais próximas que cerca de 40 Hz. Essa é a troca entre
> tempo e frequência que todo espectrograma faz.

## Para ir mais fundo

- 📚 [Artigo do Whisper (seção 2.2, modelo)](https://arxiv.org/abs/2212.04356)
- 📚 [whisper.cpp: `whisper_pcm_to_mel` e os filtros mel](https://github.com/ggml-org/whisper.cpp)
- 📚 [MDN: Visualizations with Web Audio API (frequency data)](https://developer.mozilla.org/en-US/docs/Web/API/Web_Audio_API/Visualizations_with_Web_Audio_API)
- 📚 [Mel scale (Wikipédia)](https://en.wikipedia.org/wiki/Mel_scale)

## Autoavaliação

1. Quantos quadros de espectrograma o Whisper vê para 30 segundos de áudio, e por quê?
   <details><summary>Resposta</summary>3000: um quadro a cada 10 ms (salto de 160 amostras a 16 kHz), cada um calculado sobre 25 ms.</details>
2. Por que 16 kHz bastam para o reconhecimento de fala?
   <details><summary>Resposta</summary>Um sinal de 16 kHz contém frequências até 8 kHz (Nyquist), e a informação da fala fica principalmente abaixo disso.</details>
3. O que a escala mel muda, e por quê?
   <details><summary>Resposta</summary>Ela espaça as bandas de frequência do jeito que a audição percebe a altura: bandas estreitas nas frequências baixas, largas nas altas. Mais detalhe onde as diferenças da fala são audíveis.</details>
4. Por que o Earshot limita os pedaços de transcrição a 28 segundos?
   <details><summary>Resposta</summary>O encoder do Whisper recebe um espectrograma fixo de 30 segundos (3000 quadros). Um pedaço de ≤ 28 s cabe numa janela com folga.</details>
5. Quantos filtros mel o modelo padrão do Earshot usa?
   <details><summary>Resposta</summary>128: o padrão `large-v3-q5_0` pertence à família large-v3, que usa 128 bins mel em vez de 80.</details>
