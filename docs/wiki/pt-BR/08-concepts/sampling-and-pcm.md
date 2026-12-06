# Amostragem e PCM

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** áudio digital é uma lista de números, cada um a altura da onda sonora medida num instante regular
> (uma *amostra*); guardar esses números do jeito que são, um depois do outro, se chama PCM.

## O problema que resolve

O som é uma variação contínua da pressão do ar. Um computador só guarda números discretos. Para gravar, processar e
tocar som, precisamos de um jeito de transformar a onda contínua em números **sem perder o que importa**, e de volta.
A amostragem decide *quando* medimos; a quantização decide *com que precisão*; o PCM é a forma mais simples de
guardar o resultado.

## Analogia

> 💡 **Analogia.** Uma câmera de cinema não grava movimento: ela tira 24 fotos paradas por segundo, e o seu cérebro
> vê movimento. A amostragem faz o mesmo com o som: 16.000 "fotos" da altura da onda por segundo. Se algo se move
> rápido demais para a taxa de quadros (uma roda girando), o filme o mostra errado — a roda parece girar para trás.
> Isso é **aliasing**, e o áudio também tem. Onde a analogia falha: uma onda sonora amostrada rápido o bastante pode
> ser reconstruída **exatamente** (e não só "parece suave"), que é o ponto da regra de Nyquist abaixo.

## Como funciona

### Amostragem

Meça o sinal a cada 1/*f*ₛ segundos, onde *f*ₛ é a **taxa de amostragem**. A 16 kHz (as faixas do Earshot) isso dá
uma medida a cada 62,5 microssegundos.

**Nyquist–Shannon:** um sinal que só contém frequências abaixo de *f*ₛ/2 pode ser reconstruído exatamente a partir
das suas amostras. *f*ₛ/2 é a **frequência de Nyquist**: 8 kHz para as faixas do Earshot. Tudo o que estiver acima
dela precisa ser filtrado **antes** da amostragem (ou antes de reduzir a taxa), senão se dobra de volta como uma
falsa frequência mais baixa: um tom em *f* > *f*ₛ/2 aparece em |*f*ₛ − *f*| (para *f* entre *f*ₛ/2 e *f*ₛ).

### Quantização

Cada amostra é arredondada para um número com uma precisão fixa, a **profundidade de bits** (bit depth):

| Formato | Faixa | Degraus | Bytes |
|---|---|---|---|
| 8 bits sem sinal | 0 … 255 (128 = zero) | 256 | 1 |
| 16 bits com sinal | −32.768 … 32.767 | 65.536 | 2 |
| 24 bits com sinal | −8.388.608 … 8.388.607 | 16,7 milhões | 3 |
| 32 bits com sinal | −2³¹ … 2³¹−1 | 4,3 bilhões | 4 |
| float IEEE de 32 bits | −1.0 … 1.0 por convenção (pode passar) | ~24 bits de precisão | 4 |

Cada bit acrescenta cerca de 6 dB de faixa dinâmica: 16 bits ≈ 96 dB.

### PCM, quadros e intercalação

**PCM** (pulse-code modulation, modulação por código de pulso) é a lista crua de amostras quantizadas. Com vários
**canais**, as amostras de um instante formam um **quadro** (frame), e os quadros se seguem: `L R L R ...`
(intercalados). O **block align** é o tamanho de um quadro em bytes, e o **byte rate** é `taxa de amostragem × block
align`.

### Um exemplo completo com os formatos reais do Earshot

Um microfone em modo compartilhado no Windows costuma entregar 48 kHz, 2 canais, float de 32 bits (*ilustrativo*; o
Earshot registra no log o formato real a cada partida). A faixa do Earshot é 16 kHz, 1 canal, inteiro de 16 bits.

| | Dispositivo (ilustrativo) | Faixa do Earshot |
|---|---|---|
| Taxa de amostragem | 48.000 Hz | 16.000 Hz |
| Canais | 2 | 1 |
| Tipo de amostra | float32 | int16 |
| Block align | 8 bytes | 2 bytes |
| Byte rate | 384.000 B/s | 32.000 B/s |
| 100 ms | 4.800 quadros = 38.400 bytes | 1.600 amostras = 3.200 bytes |

Convertendo um quadro: esquerdo = 0,25, direito = 0,35 (floats). Downmix: (0,25 + 0,35) / 2 = 0,30. Depois da
reamostragem, suponha que uma amostra de 16 kHz seja 0,30. Para int16: 0,30 × 32.767 = 9.830,1 → 9.830 → bytes `66 26`
(little-endian: 9.830 = 0x2666). Lendo de volta: 9.830 / 32.768 = 0,29999.

```mermaid
flowchart LR
    A["bytes do WASAPI<br/>float32 L,R,L,R..."] -->|"SampleConverter.ToMono<br/>média dos canais"| B["float mono<br/>48 kHz"]
    B -->|"reamostrador WDL<br/>passa-baixa + interpolação"| C["float mono<br/>16 kHz"]
    C -->|"× 32767, limita,<br/>(short)"| D["int16 little-endian<br/>me.wav"]
    D -->|"PcmTrackReader<br/>÷ 32768"| E["float[] para o Whisper"]
```

### Formatos inteiros, decodificados

Do [`SampleConverter.ReadSample`](../../../../src/Earshot.Core/Audio/SampleConverter.cs):

```csharp
4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
1 => (bytes[0] - 128) / 128f,
```

- **Little-endian**: o byte menos significativo vem primeiro. O WAV e o áudio do Windows são sempre little-endian.
- **24 bits**: desloque os três bytes para o topo de um int de 32 bits, para que o bit de sinal caia no bit 31, e
  depois divida por 2³¹.
- **8 bits é sem sinal**: 128 é o meio, então subtraia 128 primeiro.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`SampleConverter`](../03-modules/core-audio.md#sampleconverter) | Decodifica qualquer buffer PCM inteiro/float e faz o downmix para floats mono; reconhece o float escondido em `WAVE_FORMAT_EXTENSIBLE`. |
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | Reamostra para 16 kHz e escreve PCM int16; `SampleRate = 16000` é a taxa de referência do Earshot. |
| [`PcmTrackReader`](../03-modules/core-audio.md#pcmtrackreader) | Lê o PCM int16 de volta como floats, por índice de amostra ou por tempo (arredondado para baixo até uma amostra inteira). |
| [`WavFile`](../03-modules/core-audio.md#wavfile) | Corta e recorta em quadros inteiros (`BlockAlign`); converte outros arquivos para 16 kHz mono. |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Soma faixas PCM alinhadas amostra a amostra; reamostra para 32 kHz para o MP3. |
| [`WhisperTranscriber`](../03-modules/core-transcription.md) | Entrega ao Whisper amostras float de 16 kHz lidas das faixas. |
| [`EnergySpeechDetector`](../03-modules/core-transcription.md) | Trabalha sobre as amostras float em quadros de 30 ms (480 amostras a 16 kHz). |

## 🧪 Experimente

Salve como `alias.cs` e rode `dotnet run alias.cs` (.NET 10 ou posterior). Ele amostra uma senoide de 10 kHz e uma de
6 kHz a 16 kHz e imprime as primeiras amostras lado a lado:

```csharp
const int rate = 16000;
for (var n = 0; n < 8; n++)
{
    var tenK = Math.Sin(2 * Math.PI * 10000 * n / rate);
    var sixK = Math.Sin(2 * Math.PI * 6000 * n / rate);
    Console.WriteLine($"n={n}  10 kHz: {tenK,7:F3}   6 kHz: {sixK,7:F3}");
}
```

As duas colunas têm os mesmos módulos com sinais opostos: a 16 kHz, um tom de 10 kHz **é** um tom de 6 kHz (com a
fase invertida). Nada depois da amostragem consegue distingui-los — e é por isso que o filtro precisa vir antes.

## Para ir mais fundo

- 📚 [Nyquist–Shannon sampling theorem](https://en.wikipedia.org/wiki/Nyquist%E2%80%93Shannon_sampling_theorem) (Wikipédia)
- 📚 [WAVEFORMATEX structure](https://learn.microsoft.com/windows/win32/api/mmeapi/ns-mmeapi-waveformatex) e [WAVEFORMATEXTENSIBLE](https://learn.microsoft.com/windows/win32/api/mmreg/ns-mmreg-waveformatextensible) (Microsoft Learn)
- 📚 [Pulse-code modulation](https://en.wikipedia.org/wiki/Pulse-code_modulation) (Wikipédia)
- 📚 [Áudio digital](../02-fundamentals/01-digital-audio.md) — a página de fundamentos desta wiki.

## Autoavaliação

1. Qual a frequência de Nyquist das faixas do Earshot, e o que isso significa para a fala?
   <details><summary>Resposta</summary>8 kHz (metade de 16 kHz). As frequências até 8 kHz são mantidas, o que cobre o
   que torna a fala inteligível; as mais altas são filtradas.</details>
2. Quantos bytes ocupa um segundo de um arquivo de 44,1 kHz, estéreo, 16 bits?
   <details><summary>Resposta</summary>44.100 × 2 × 2 = 176.400 bytes.</details>
3. Por que o `SampleConverter` divide o int16 por 32.768, mas o `TrackWriter` multiplica por 32.767?
   <details><summary>Resposta</summary>Na leitura: dividir por 32.768 leva −32.768 exatamente a −1,0. Na escrita:
   multiplicar por 32.767 leva +1,0 ao maior int16 positivo; valores além disso são limitados. A minúscula assimetria
   (0,003 %) é inaudível.</details>
4. Uma amostra de 24 bits está guardada como os bytes `00 00 80`. Qual é o valor dela?
   <details><summary>Resposta</summary>Deslocada para `0x80000000` = −2.147.483.648 → −1,0, o valor mais negativo
   (fundo de escala).</details>
5. Por que um corte num arquivo PCM precisa cair num múltiplo do block align?
   <details><summary>Resposta</summary>Senão o próximo quadro começa no meio de uma amostra ou de outro canal: as
   amostras são lidas errado (ruído) ou os canais se trocam.</details>
