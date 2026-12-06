# RMS e decibéis

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o *pico* é a maior amostra num trecho de áudio, o *RMS* é a sua energia média, e os *decibéis*
> expressam qualquer um dos dois numa escala logarítmica, para que "duas vezes mais alto" e "cem vezes mais baixo"
> sejam números fáceis de manejar.

## O problema que resolve

Um programa muitas vezes precisa responder "qual o volume disto?": para desenhar um medidor de nível, para decidir se
um trecho é silêncio, para normalizar uma gravação. Mas um bloco de áudio são milhares de números subindo e descendo
em volta de zero; a média simples deles é cerca de zero, seja qual for o volume. Precisamos de um único número por
bloco que cresça com o volume. E como a audição humana cobre uma faixa enorme (de um sussurro a uma turbina de avião
há cerca de um trilhão de vezes mais potência), precisamos de uma escala que a comprima.

## Analogia

> 💡 **Analogia.** Ondas num lago. O **pico** é a altura da onda mais alta que você viu no último minuto — uma onda
> grande o deixa alto, mesmo que o lago tenha ficado calmo no resto do tempo. O **RMS** é como a "agitação" média da
> água: só cresce se as ondas continuarem vindo. Os **decibéis** são como a escala Richter dos terremotos: cada passo
> de 20 dB é dez vezes a amplitude. Onde a analogia falha: o volume como é *ouvido* também depende da frequência (o
> ouvido é mais sensível por volta de 2–5 kHz); o RMS ignora isso.

## Como funciona

### Pico

```
peak = max(|x₁|, |x₂|, ..., |xₙ|)
```

Barato (uma comparação por amostra) e ótimo para verificar **clipping** (saturação) e para medidores que precisam
reagir na hora. Mas um único estalo dá um pico alto.

### RMS (root mean square, raiz do valor quadrático médio)

```
RMS = sqrt( (x₁² + x₂² + ... + xₙ²) / n )
```

Eleve cada amostra ao quadrado (para que as negativas contem), tire a média, extraia a raiz quadrada. O RMS mede a
**energia** do bloco e acompanha o volume percebido melhor que o pico. Para uma senoide de amplitude *A*, RMS = *A* /
√2 ≈ 0,707 × *A*.

### Decibéis e dBFS

O decibel compara um valor com uma referência, numa escala logarítmica. Para amplitudes (pico, RMS):

```
dB = 20 × log10(value / reference)
```

No áudio digital a referência é o **fundo de escala** (1.0 para amostras float, 32.768 para int16), então os valores
ficam em **dBFS**, sempre ≤ 0 para um sinal que não está saturando.

| Linear (0..1) | dBFS | Significado |
|---|---|---|
| 1.0 | 0 | Fundo de escala, o máximo |
| 0.5 | −6.0 | Metade da amplitude |
| 0.354 | −9.0 | RMS de uma senoide de amplitude 0,5 |
| 0.1 | −20 | Um décimo |
| **0.01** | **−40** | **O limiar de energia do Earshot para fala** |
| 0.001 | −60 | Muito baixo |
| 1/32768 | −90.3 | Um degrau do áudio de 16 bits |

Regras práticas: **+6 dB dobram a amplitude**, +20 dB a multiplicam por dez. Para *potência* (energia), a fórmula é
10 × log10 em vez de 20 × log10. A potência cresce com o quadrado da amplitude, então as duas fórmulas dão o mesmo
número de dB para a mesma mudança: dobrar a amplitude quadruplica a potência, e isso dá +6 dB de qualquer jeito.

### Um exemplo completo com os números do Earshot

O `EnergySpeechDetector` corta o áudio de 16 kHz em quadros de 30 ms = 480 amostras e calcula o RMS de cada quadro:

| Conteúdo do quadro (*ilustrativo*) | RMS | dBFS | ≥ 0,01? |
|---|---|---|---|
| Silêncio digital (zeros) | 0 | −∞ | não |
| Ruído de uma sala silenciosa, amostras em torno de ±0,003 | ≈ 0.003 | ≈ −50 | não |
| Uma "palavra" dos testes: senoide de amplitude 0,1 (`AudioFactory.WriteWordsWav`) | 0.0707 | −23 | **sim** |
| Fala normal com pico em 0,5 | ≈ 0.1–0.2 | ≈ −20 a −14 | sim |

Quadros consecutivos acima do limiar formam um intervalo de fala.

### Medidores: lineares ou não

Um medidor que leva o pico linear (0..1) direto para uma barra mostra a fala normal (pico 0,1–0,3) como uma barra
pequena. Um truque comum é curvar a escala. O medidor do console do Earshot (`Ui.Meter`) preenche `sqrt(level) × 12`
blocos: um pico de 0,25 preenche metade da barra (6 de 12 blocos), um pico de 0,01 preenche um bloco. A página Início
do app liga o mesmo valor 0..1 a uma `ProgressBar` simples (`Minimum 0`, `Maximum 1`), então o mesmo som aparece ali
como uma barra mais curta.

```mermaid
flowchart LR
    S["amostras de um buffer"] --> P["pico = max |x|"]
    P --> L["TrackWriter.Level (0..1)"]
    L --> C["medidor da CLI: √level × 12 blocos"]
    L --> A["medidor do app: ProgressBar 0..1"]
    S2["amostras de 16 kHz"] --> F["quadros de 30 ms"]
    F --> R["RMS por quadro"]
    R --> T{"≥ 0.01<br/>(−40 dBFS)?"}
    T -->|sim| SP[fala]
    T -->|não| SI[silêncio]
```

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | `Level` = pico do último buffer de captura (0..1). Exposto como `MicLevel` / `SystemLevel` pelo gravador e pelo status do motor. |
| `Ui.Meter` ([`Cli/Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs)) | Desenha o nível como blocos `█`/`░` com escala de raiz quadrada, no dashboard e no `earshot record`. |
| `HomeView.xaml` / `HomeViewModel` ([App](../03-modules/app-pages.md)) | Mostra o mesmo nível numa `ProgressBar` de 0 a 1 (linear). |
| `EnergySpeechDetector` ([`Transcription/EnergySpeechDetector.cs`](../../../../src/Earshot.Core/Transcription/EnergySpeechDetector.cs)) | RMS sobre quadros de 30 ms, limiar 0,01: o plano B quando o modelo Silero VAD está ausente ("Conservative: it prefers keeping a bit of silence over dropping speech"). Veja [Detecção de atividade de voz](voice-activity-detection.md). |
| `VoiceTeacher` ([Diarização](../03-modules/core-diarization.md)) | Usa o `EnergySpeechDetector` para manter só as partes faladas das falas de uma pessoa antes de calcular uma impressão de voz ("silence makes everyone's prints alike"). |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Soma duas faixas sem abaixá-las: quando as duas têm pico perto de 0 dBFS ao mesmo tempo, a soma satura. |

## 🧪 Experimente

Salve como `levels.cs` e rode `dotnet run levels.cs` (.NET 10 ou posterior):

```csharp
const int rate = 16000;
foreach (var amplitude in new[] { 1.0, 0.5, 0.1, 0.01, 0.003 })
{
    var frame = Enumerable.Range(0, 480)                       // 30 ms at 16 kHz
        .Select(i => amplitude * Math.Sin(2 * Math.PI * 220 * i / rate)).ToArray();
    var peak = frame.Max(Math.Abs);
    var rms = Math.Sqrt(frame.Average(x => x * x));
    Console.WriteLine($"amp {amplitude,5}: peak {peak:F4} ({20 * Math.Log10(peak),6:F1} dBFS)  " +
                      $"RMS {rms:F4} ({20 * Math.Log10(rms),6:F1} dBFS)  speech? {rms >= 0.01}");
}
```

Repare que o RMS fica sempre cerca de 3 dB abaixo do pico para uma senoide, e que a senoide de 0,01 (pico −40 dBFS)
**não** conta como fala: o RMS dela é 0,007.

## Para ir mais fundo

- 📚 [Root mean square](https://en.wikipedia.org/wiki/Root_mean_square) e [dBFS](https://en.wikipedia.org/wiki/DBFS) (Wikipédia)
- 📚 [Decibel](https://en.wikipedia.org/wiki/Decibel) (Wikipédia: grandezas de potência vs de campo)
- 📚 [Áudio digital](../02-fundamentals/01-digital-audio.md#10-silêncio) — silêncio, nesta wiki.

## Autoavaliação

1. Por que não usar a média simples das amostras como medida de volume?
   <details><summary>Resposta</summary>O áudio oscila em torno de zero: amostras positivas e negativas se cancelam,
   então a média fica perto de 0 seja qual for o volume. O RMS as eleva ao quadrado primeiro.</details>
2. Quanto é −40 dBFS como valor linear, e onde o Earshot o usa?
   <details><summary>Resposta</summary>10^(−40/20) = 0,01. É o limiar padrão de RMS do `EnergySpeechDetector` para um
   quadro de 30 ms contar como fala.</details>
3. Um buffer tem um estalo em 0,9 e, no resto, quase silêncio. O que fica alto, o pico ou o RMS?
   <details><summary>Resposta</summary>O pico (0,9). O RMS fica baixo porque uma amostra entre centenas mal mexe na
   energia média.</details>
4. Por que o medidor do console usa uma raiz quadrada?
   <details><summary>Resposta</summary>Os picos da fala costumam ficar bem abaixo de 1,0; a raiz quadrada espalha os
   valores baixos para que a fala normal preencha uma parte visível da barra (0,25 → metade).</details>
5. Quantos dB mais alta é uma senoide de amplitude 0,5 em relação a uma de 0,25?
   <details><summary>Resposta</summary>20 × log10(2) ≈ 6 dB.</details>
