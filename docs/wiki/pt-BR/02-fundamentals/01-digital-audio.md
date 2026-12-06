# Áudio digital

[← Glossário](../01-overview/04-glossary.md) · [Início](../README.md) · Próximo: [Áudio do Windows e WASAPI →](02-windows-audio-and-wasapi.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Esta página ensina, do zero, como o som vira números num computador, e depois mostra exatamente como o Earshot
usa cada ideia. Se você sabe C#, mas nunca trabalhou com áudio, leia-a antes do módulo
[Áudio](../03-modules/core-audio.md). Cada seção termina com **No Earshot**, apontando para o código. As páginas de
conceito [Amostragem e PCM](../08-concepts/sampling-and-pcm.md), [Formato de arquivo WAV](../08-concepts/wav-file-format.md),
[RMS e decibéis](../08-concepts/rms-and-decibels.md) e [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md)
vão mais fundo em temas específicos.

## 1. O som é uma onda de pressão

Quando você fala, as suas cordas vocais empurram o ar para a frente e para trás. A pressão do ar no ouvido de quem
escuta sobe e desce levemente em torno da pressão atmosférica normal, centenas ou milhares de vezes por segundo.
Essa variação **é** o som. Um microfone a transforma numa tensão elétrica que sobe e desce do mesmo jeito.

Dois números descrevem uma onda simples:

- **Frequência**: quantos ciclos completos por segundo, em hertz (Hz). Uma voz masculina grave tem a sua
  fundamental em torno de 100 Hz; as consoantes "s" e "f" têm energia até 8 kHz e além. A audição humana cobre
  mais ou menos de 20 Hz a 20 kHz (menos com a idade).
- **Amplitude**: o quanto a pressão se afasta do meio. Amplitude maior = som mais alto.

O som real (fala, música) é uma soma de muitas frequências ao mesmo tempo, mudando o tempo todo. Num gráfico de
pressão contra o tempo, é uma linha ondulada, a **forma de onda**.

```
pressure
  ^      _          _          _
  |    /   \      /   \      /   \       one cycle = 1/frequency seconds
  |---/-----\----/-----\----/-----\----> time
  |          \_/        \_/        \_/
```

## 2. Amostragem: medir a onda em instantes regulares

Um computador não consegue guardar uma linha contínua. Ele a **amostra**: mede a tensão em instantes regulares e
guarda a lista de medidas. Cada medida é uma **amostra**. O número de amostras por segundo é a **taxa de
amostragem**.

```
voltage                 •
  ^          •       •     •
  |       •             ·      •           • = a sample, taken every 1/16000 s at 16 kHz
  |----•-------------------------•-------> time
  |  •                              •
```

### A regra de Nyquist

Uma taxa de amostragem de *f*ₛ só consegue representar frequências **abaixo de *f*ₛ / 2** (a *frequência de
Nyquist*). Intuitivamente, você precisa de pelo menos duas amostras por ciclo (uma em cima, uma embaixo) para
sequer enxergar uma onda.

| Taxa de amostragem | Maior frequência que ela comporta | Uso típico |
|---|---|---|
| 8.000 Hz | 4 kHz | Telefone clássico |
| **16.000 Hz** | **8 kHz** | **Reconhecimento de fala (Whisper), VoIP de banda larga — as faixas do Earshot** |
| 32.000 Hz | 16 kHz | A exportação MP3 do Earshot (exigência do codificador, veja a seção 12) |
| 44.100 Hz | 22,05 kHz | CD de áudio |
| 48.000 Hz | 24 kHz | Vídeo, a maioria das placas de som de PC, a taxa usual do Windows no modo compartilhado |

### Aliasing

O que acontece com uma frequência **acima** de Nyquist? Ela não desaparece: aparece disfarçada de uma frequência
mais baixa. Um tom de 10 kHz amostrado a 16 kHz produz as amostras de um tom de 6 kHz (16 − 10 = 6; numa senoide
elas saem invertidas, o que o ouvido não percebe). Isso é **aliasing** (falseamento), e uma vez dentro das
amostras, não pode mais ser removido. É por isso que todo conversor filtra as frequências acima de Nyquist **antes**
de amostrar (um *filtro anti-aliasing*), e por isso reamostrar para uma taxa menor também exige um filtro (seção 8).

**No Earshot:** as faixas são de 16 kHz (`TrackWriter.SampleRate = 16000`), então comportam tudo até 8 kHz. Isso
cobre as frequências que tornam a fala inteligível; a seção 11 explica a escolha.

## 3. Quantização e profundidade de bits

Cada amostra é um número. Com que precisão? Essa é a **profundidade de bits**.

- **Inteiro de 16 bits**: valores de −32.768 a +32.767. 65.536 degraus.
- **Inteiro de 24 bits**: cerca de 16,7 milhões de degraus. Usado por interfaces de estúdio.
- **Float de 32 bits**: um número de ponto flutuante, por convenção entre −1,0 e +1,0 para a escala cheia. Valores
  acima de 1,0 podem ser guardados temporariamente (útil durante a mixagem), mas precisam ser trazidos de volta
  antes de converter para inteiros.

Arredondar o valor verdadeiro para o degrau mais próximo acrescenta um pequeno erro, o **ruído de quantização**.
Cada bit a mais o corta pela metade, o que dá cerca de 6 dB a menos de ruído por bit (decibéis:
[RMS e decibéis](../08-concepts/rms-and-decibels.md)). Então 16 bits dão uma faixa dinâmica de cerca de 96 dB entre
o som mais alto possível e o piso de ruído — muito mais do que uma reunião precisa.

**Clipping** (saturação) é o que acontece quando um valor passa da escala cheia: ele é cortado no máximo. A forma
de onda ganha um topo achatado, que soa como um chiado áspero. Converter um float acima de 1,0 para `short` sem
limitar é pior: o cast **dá a volta** para um número negativo grande, um estalo alto.

**No Earshot:** as faixas são de 16 bits. `TrackWriter.WritePcm` limita o valor antes do cast:

```csharp
var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
```

## 4. Canais, frames e intercalação

Um **canal** é um sinal independente: mono tem um, estéreo dois (esquerdo, direito), surround mais. Um **frame** é
uma amostra de cada canal no mesmo instante. As APIs de áudio entregam os canais **intercalados**: os bytes vão
E D E D E D...

```
stereo, 16-bit:  | L0 lo | L0 hi | R0 lo | R0 hi | L1 lo | L1 hi | R1 lo | R1 hi | ...
                 |<-------- frame 0 -------->|<-------- frame 1 -------->|
```

O **block align** é o tamanho de um frame em bytes: `canais × bytes por amostra` (estéreo float32: 2 × 4 = 8
bytes). É a unidade na qual você sempre precisa cortar o áudio: cortar no meio de um frame troca esquerdo e
direito, ou lê meia amostra.

**No Earshot:** `SampleConverter.ToMono` lê frame por frame (`frameSize = bytesPerSample * channels`), e
`WavFile.Truncate` e `WriteClip` arredondam todo corte para baixo, para um `BlockAlign` inteiro.

## 5. PCM: inteiro e float

**PCM** (pulse-code modulation, modulação por código de pulso) quer dizer simplesmente "as próprias amostras, uma
depois da outra, sem compressão". Um arquivo WAV quase sempre contém PCM. Os dois sabores que você encontra no
Windows:

| | PCM inteiro | PCM float IEEE |
|---|---|---|
| Tamanho típico | 16 bits (2 bytes) | 32 bits (4 bytes) |
| Escala cheia | −32.768 … 32.767 | −1,0 … 1,0 |
| Onde | Arquivos WAV, a entrada do Whisper | O motor de áudio do Windows, a maioria dos dispositivos de captura no modo compartilhado |
| Converter para o outro | int16 ÷ 32.768 → float | float × 32.767 → int16 (limitar antes) |

Floats são mais fáceis para calcular (somar duas faixas é só `a + b`; sem overflow), inteiros são compactos e
universais. Os programas costumam **calcular em float e guardar em inteiros**. O Earshot faz exatamente isso.

> 🔎 **Por dentro: como o formato é anunciado.** Um formato de áudio do Windows é uma estrutura `WAVEFORMATEX`:
> tag de formato, canais, taxa de amostragem, média de bytes por segundo, block align, bits por amostra. Para mais
> de dois canais ou mais de 16 bits, o Windows usa `WAVEFORMATEXTENSIBLE`, cuja tag só diz "extensible" e cujo tipo
> real é um GUID num campo `SubFormat` (`00000003-0000-0010-8000-00aa00389b71` para float, `00000001-...` para PCM
> inteiro). O NAudio os expõe como `WaveFormat` e `WaveFormatExtensible`. Esquecer o caso extensível é um bug
> clássico: você leria bytes de float como inteiros e teria um ruído alto. `SampleConverter.IsFloat` confere os
> dois.

**No Earshot:** [`SampleConverter`](../03-modules/core-audio.md#sampleconverter) lê int8, int16, int24, int32,
float32 e float64 e produz floats; `TrackWriter` escreve int16; `PcmTrackReader.Read` lê int16 de volta como floats
(÷ 32.768) para o Whisper e os modelos de quem fala.

## 6. Taxa de dados: qual o tamanho do áudio?

O tamanho sem compressão é aritmética simples: **taxa de amostragem × canais × bytes por amostra**.

| Formato | Bytes por segundo | Por hora |
|---|---|---|
| 16 kHz, mono, 16 bits (a faixa do Earshot) | 16.000 × 1 × 2 = 32.000 | 115,2 MB |
| Duas faixas dessas (`me.wav` + `others.wav`) | 64.000 | 230,4 MB |
| 48 kHz, estéreo, float32 (um formato de captura típico, *ilustrativo*) | 48.000 × 2 × 4 = 384.000 | 1,38 GB |
| MP3 a 48 kbps (a exportação do Earshot) | 6.000 | 21,6 MB |

O README dá "about 230 MB per hour of meeting (two 16 kHz tracks)" (cerca de 230 MB por hora de reunião, duas
faixas de 16 kHz) e "about 21 MB per hour" (cerca de 21 MB por hora) para o MP3: os mesmos números.

## 7. Downmix: do estéreo para o mono

Para fazer mono a partir de vários canais, tire a média: `mono = (L + R) / 2`. Não a soma: dois canais altos
somados passariam da escala cheia. A média tem uma fraqueza conhecida: se os dois canais forem opostos
(`L = −R`, incomum em gravações reais), eles se cancelam e viram silêncio.

Por que mono, afinal? O reconhecimento de fala não precisa de direção, e o loopback de um app de reunião é a
mesma voz nos dois canais de qualquer jeito. Mono corta pela metade o tamanho e o processamento.

**No Earshot:** `SampleConverter.ToMono` tira a média dos canais de cada buffer de captura assim que ele chega.
`WavFile.MonoMixProvider` faz o mesmo ao converter um arquivo existente (`earshot transcribe some.mp3`).

## 8. Reamostragem

**Reamostrar** converte o áudio de uma taxa de amostragem para outra: de 48.000 para 16.000 amostras por segundo.

Por que não simplesmente ficar com uma amostra a cada três? Por causa do aliasing (seção 2): o sinal de 48 kHz
pode conter energia entre 8 e 24 kHz (pratos, o chiado de um "s", ruído eletrônico). Descartar amostras dobraria
tudo isso para dentro da faixa de 0–8 kHz, como ruído audível. Um reamostrador correto primeiro aplica um **filtro
passa-baixa** que tira tudo acima do novo Nyquist (8 kHz), e só depois calcula as novas amostras. Quando a razão não
é um número inteiro (44,1 → 16 kHz), ele também precisa **interpolar** valores entre as amostras originais.

> 💡 **Analogia.** Reduzir uma foto a um terço do tamanho. Pegar um pixel a cada três faz listras finas virarem
> padrões de moiré feios (isso é aliasing em imagens). Um bom redimensionamento borra levemente antes e depois
> escolhe os pixels. Onde a analogia para: no áudio, o "borrão" é um filtro preciso, projetado para manter intacto
> tudo abaixo de 8 kHz.

Um filtro de reamostragem precisa de algumas amostras do futuro para calcular a do presente, então um
reamostrador segura uma pequena quantidade de áudio dentro dele (a sua *latência*) e a devolve depois.

**No Earshot:** o `WdlResamplingSampleProvider` do NAudio (um porte gerenciado do reamostrador WDL) converte cada
captura para 16 kHz em `TrackWriter`, cada arquivo importado em `WavFile.ConvertToWhisperFormat`, e a mixagem de
16 kHz para 32 kHz para o MP3 em `MeetingAudioExporter`. Ele é um componente *pull* (puxado, `ISampleProvider.Read`);
como a captura *empurra* buffers, o `TrackWriter` o alimenta por uma pequena fila
([`SampleQueue`](../03-modules/core-audio.md#samplequeue-aninhada)). Quando o dispositivo já roda a 16 kHz, o
reamostrador é pulado.

## 9. Relógios e deriva

Eis um fato que surpreende a maioria dos programadores: **cada dispositivo de áudio tem o seu próprio relógio**.
Os "48 kHz" de uma placa de som vêm de um cristal de quartzo nessa placa. O seu headset USB tem outro cristal.
Eles nunca são exatamente iguais: um cristal típico erra por dezenas de partes por milhão (*ilustrativo*: 50 ppm).
O próprio timer do computador (`Stopwatch`, baseado em `QueryPerformanceCounter`) é um terceiro relógio.

Numa gravação longa, isso se acumula. A 50 ppm (*ilustrativo*), uma hora dá 3.600 s × 0,00005 = 0,18 s de
diferença. Duas faixas gravadas de dois dispositivos e simplesmente escritas amostra após amostra vão **derivar**
uma da outra, um pouco mais a cada minuto.

Há um segundo problema, muito maior, específico da captura de **loopback** (gravar o que os alto-falantes tocam):
o Windows **não manda dado nenhum** enquanto nada está tocando. Se você escrever só o que recebe, uma reunião de 1
hora em que os outros falaram por 20 minutos dá um arquivo de 20 minutos. Toda marcação de tempo depois do primeiro
silêncio fica errada.

A solução: **um relógio de referência**, e cada faixa medida contra ele.

```mermaid
flowchart LR
    SW["Stopwatch<br/>(relógio compartilhado)"] --> M["escritor do me.wav:<br/>esperado = relógio × 16000"]
    SW --> O["escritor do others.wav:<br/>esperado = relógio × 16000"]
    MIC[buffers do microfone] --> M
    LB["buffers do loopback<br/>(nenhum durante o silêncio)"] --> O
    T["timer, a cada 2 s"] -->|"preenche com zeros<br/>até o relógio"| O
```

**No Earshot:** `DualTrackRecorder` inicia um `Stopwatch` antes das duas capturas e dá aos dois `TrackWriter` a
função `() => _clock.Elapsed`. Quando um buffer chega, o escritor calcula quantas amostras o arquivo *deveria* ter
agora (`relógio × 16000`) e, se ainda fosse ficar mais de **300 ms** para trás depois desse buffer, escreve zeros
antes:

```csharp
var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
var expected = (long)(_clock().TotalSeconds * SampleRate);
var gap = expected - (SamplesWritten + incoming);
if (gap > GapTolerance.TotalSeconds * SampleRate)
{
    WriteSilence(gap);
}
```

E um timer preenche o `others.wav` a cada 2 segundos enquanto o loopback está em silêncio. No `Stop`, os dois
arquivos são preenchidos até o mesmo instante final do relógio. O resultado: a amostra *n* de `me.wav` e a amostra
*n* de `others.wav` são o mesmo instante, e a marcação `[00:12:31]` na transcrição está a 12 min 31 s de qualquer um
dos dois arquivos. É isso que torna a mixagem "só uma soma" e possibilita o filtro de eco (que compara as duas
faixas).

> ⚠️ **Atenção.** Esse esquema corrige uma faixa que fica **para trás** do relógio (inserindo silêncio), não uma
> que corre **à frente** dele. O relógio de um dispositivo um pouco mais rápido que o `Stopwatch` deixa a faixa
> dele um pouco mais longa que o relógio, e nada a apara. Com cristais comuns, isso é uma fração de segundo por
> hora.

> 🔎 **Por dentro: suspensão e hibernação.** O `Stopwatch` continuava contando enquanto o computador dormia (o
> commit `d6fa32d` encontrou isso: ao acordar, as faixas eram preenchidas com a pausa inteira em silêncio). O motor
> agora percebe um intervalo de mais de 60 s entre as suas verificações, encerra a reunião na última verificação e
> corta o preenchimento com `WavFile.Truncate`. Veja [Pipeline](../03-modules/core-pipeline.md).

## 10. Silêncio

"Silêncio" quer dizer coisas diferentes:

- **Silêncio digital**: amostras exatamente iguais a zero. O Earshot as escreve de propósito para preencher
  lacunas (`TrackWriter.WriteSilence` escreve um buffer de bytes zerado).
- **Silêncio ambiente**: um microfone numa sala silenciosa nunca dá zeros. Há sempre algum ruído (ventoinha,
  eletrônica), talvez em 1% da escala cheia (*ilustrativo*).
- **"Sem fala"**: o que interessa a um transcritor. Música, digitação ou uma tosse não são silêncio, mas também não
  são fala.

Para medir o volume, você pode usar o **pico** (a maior amostra em valor absoluto num bloco — barato, bom para
medidores) ou o **RMS** (root mean square, a raiz quadrada da média dos quadrados — mais próximo de como o volume
é percebido). Os dois costumam ser expressos em decibéis relativos à escala cheia (dBFS). Veja
[RMS e decibéis](../08-concepts/rms-and-decibels.md).

**No Earshot:**

| Uso | Medida | Onde |
|---|---|---|
| Medidores de nível (painel, `earshot record`, a página Início do aplicativo) | Pico do último buffer, 0..1 | `TrackWriter.Level` |
| Detecção de fala, normalmente | Silero VAD, uma rede neural | [Transcrição](../03-modules/core-transcription.md), [Detecção de atividade de voz](../08-concepts/voice-activity-detection.md) |
| Detecção de fala quando o modelo VAD está faltando | RMS em frames de 30 ms, limiar 0,01 (−40 dBFS) | `EnergySpeechDetector` |
| Preenchimento de lacunas | Zeros exatos | `TrackWriter.WriteSilence`, `PadToClock` |

## 11. Por que 16 kHz, mono, 16 bits para fala

O Earshot guarda cada faixa como **WAV PCM de 16 bits, mono, 16 kHz**. Quatro motivos:

1. **É o que o Whisper recebe.** Os modelos do Whisper são treinados com áudio de 16 kHz e o transformam num
   espectrograma log-mel ([Espectrograma e escala mel](../08-concepts/spectrogram-and-mel.md)). Qualquer outra
   taxa teria de ser convertida de qualquer jeito. Os modelos de quem fala (sherpa-onnx) e o Silero VAD também
   trabalham a 16 kHz.
2. **A fala cabe em 8 kHz.** A maior parte da informação que torna as palavras inteligíveis fica abaixo de 8 kHz;
   o telefone se virava com menos de 4 kHz. Ir mais alto só guarda mais ruído.
3. **Tamanho.** 115 MB por hora por faixa, contra mais de um gigabyte no formato nativo do dispositivo.
4. **Um formato em todo lugar.** Transcrição ao vivo, diarização, impressões de voz, trechos e exportações leem
   todos os mesmos arquivos com um único leitor (`PcmTrackReader.OpenWhisperTrack`, que recusa qualquer outra
   taxa).

A conversão acontece **durante a gravação**, buffer por buffer, então nada precisa ser convertido depois da
reunião e a transcrição ao vivo consegue ler o arquivo enquanto ele cresce.

## 12. Compressão e MP3, em resumo

Um WAV de PCM é **sem compressão**. A compressão vem em dois tipos:

- **Sem perdas** (FLAC, ZIP): as amostras originais voltam bit a bit. Tipicamente metade do tamanho para fala
  (*ilustrativo*).
- **Com perdas** (MP3, AAC, Opus): joga fora o que um ouvinte dificilmente vai notar, usando um modelo da audição
  humana (*psicoacústica*: um som alto esconde sons mais baixos em frequências próximas; detalhes muito agudos e
  muito baixos quase não são ouvidos). Muito menor, mas as amostras originais se vão para sempre.

Um codificador MP3 corta o áudio em frames, analisa as frequências, decide quantos bits cada banda de frequência
merece e guarda o resultado numa **taxa de bits** escolhida (bits por segundo). O MP3 (MPEG-1 Layer III) suporta um
conjunto fixo de taxas de amostragem: 32, 44,1 e 48 kHz (as extensões MPEG-2 acrescentam taxas menores).

**No Earshot:** as faixas WAV continuam sem perdas (elas alimentam o Whisper e podem ser transcritas de novo); a
cópia ao lado de cada transcrição é um MP3 para ouvir, feito pelo `MeetingAudioExporter` com o codificador MP3 **do
Windows** via Media Foundation: a mixagem de 16 kHz é reamostrada para **32 kHz** (a menor taxa que esse codificador
aceita, segundo o comentário do código) e codificada a **48 kbps** mono, cerca de 21,6 MB por hora. Detalhes em
[MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md).

## Como o Earshot aplica tudo isso — o caminho de um buffer

```mermaid
flowchart TB
    A["Motor de áudio do Windows<br/>modo compartilhado, ex.: 48 kHz estéreo float32"] -->|"~a cada 10 ms (ilustrativo)"| B["CaptureTrack.OnData<br/>(thread de captura do NAudio)"]
    B --> C["TrackWriter.Write"]
    C --> D["SampleConverter.ToMono<br/>bytes → floats mono, média dos canais"]
    D --> E["Level = pico"]
    D --> F{"distância até o relógio compartilhado<br/>&gt; 300 ms?"}
    F -->|sim| G["WriteSilence(gap)"]
    F -->|não| H
    G --> H["SampleQueue.Enqueue"]
    H --> I["WdlResamplingSampleProvider<br/>→ 16 kHz"]
    I --> J["WritePcm: ×32767, limita, int16 little-endian"]
    J --> K["WaveFileWriter → me.wav / others.wav"]
    K --> L["a cada 5 s: Flush (tamanhos do cabeçalho atualizados)"]
```

| Ideia | A escolha do Earshot | Código |
|---|---|---|
| Taxa de amostragem | 16 kHz para as faixas; 32 kHz para o MP3 | `TrackWriter.SampleRate`, `MeetingAudioExporter.Mp3SampleRate` |
| Profundidade de bits | Inteiro de 16 bits no disco, float32 na memória | `TrackWriter.OutputFormat`, `SampleConverter` |
| Canais | Mono (média dos canais do dispositivo) | `SampleConverter.ToMono` |
| Reamostragem | Reamostrador WDL, pulado quando já é 16 kHz | `TrackWriter.CreatePipeline` |
| Relógio | Um `Stopwatch` para as duas faixas; silêncio preenche lacunas acima de 300 ms; loopback preenchido a cada 2 s | `DualTrackRecorder`, `TrackWriter.Write`, `PadToClock` |
| Segurança contra crashes | Tamanhos do cabeçalho descarregados a cada 5 s; consertados depois a partir do tamanho do arquivo | `TrackWriter.FlushPeriodically`, `WavFile.RepairHeader` |
| Volume | Pico para os medidores; RMS para o detector de fala reserva | `TrackWriter.Level`, `EnergySpeechDetector` |
| Compressão | WAV sem perdas para processar, MP3 de 48 kbps para ouvir | `MeetingAudioExporter` |

> 🧪 **Experimente.** Gere um tom de 440 Hz de um segundo como WAV de 16 bits, mono, 16 kHz só com .NET, e depois
> toque-o. Salve como `tone.cs` numa pasta vazia e rode `dotnet run tone.cs` (.NET 10 ou mais novo):
>
> ```csharp
> using var w = new BinaryWriter(File.Create("tone.wav"));
> const int rate = 16000; var n = rate;                       // one second
> w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
> w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
> w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
> w.Write("data"u8); w.Write(n * 2);
> for (var i = 0; i < n; i++) w.Write((short)(0.5 * 32767 * Math.Sin(2 * Math.PI * 440 * i / rate)));
> w.Flush();
> Console.WriteLine($"tone.wav: {new FileInfo("tone.wav").Length} bytes");   // 32,044 = 44 + 32,000
> ```
>
> Troque `440` por `10000` e toque de novo: você ouve um tom de **6 kHz**, não de 10 kHz — aliasing (16 − 10 = 6).

## Autoavaliação

1. Um dispositivo entrega 48 kHz estéreo float32. Quantos bytes são 100 ms disso, e quantas amostras isso vira na
   faixa do Earshot?
   <details><summary>Resposta</summary>48.000 × 0,1 = 4.800 frames × 8 bytes = 38.400 bytes. Na faixa: 1.600
   amostras (16 kHz × 0,1 s), 3.200 bytes.</details>
2. Por que as faixas de 16 kHz não conseguem conter corretamente um assobio de 9 kHz?
   <details><summary>Resposta</summary>Nyquist: 16 kHz comporta só frequências abaixo de 8 kHz. O filtro do
   reamostrador remove o assobio de 9 kHz antes de reduzir a taxa (senão ele sofreria aliasing para 7 kHz).</details>
3. Por que o Earshot tira a média dos canais em vez de somá-los?
   <details><summary>Resposta</summary>Somar dois canais em escala cheia dá 2,0, além da escala cheia, o que satura
   ao converter para 16 bits. A média fica dentro de −1..1.</details>
4. O loopback não entregou nada do segundo 30 ao segundo 50. O que o `others.wav` contém ali, e por quê?
   <details><summary>Resposta</summary>Zeros. O timer de preenchimento de 2 segundos escreveu silêncio até o relógio
   compartilhado, então o arquivo mantém a mesma linha do tempo que o `me.wav` e a reunião.</details>
5. Qual é a diferença entre pico e RMS, e qual cada recurso do Earshot usa?
   <details><summary>Resposta</summary>O pico é a maior amostra em valor absoluto; o RMS é a raiz quadrada da média
   dos quadrados (energia média). Os medidores usam o pico (`TrackWriter.Level`); o detector de fala reserva usa o
   RMS em frames de 30 ms.</details>
6. Por que uma amostra float de 1,2 precisa ser limitada antes do `(short)` em C#?
   <details><summary>Resposta</summary>1,2 × 32.767 = 39.320, fora da faixa de `short`. O cast sem verificação daria
   a volta para um valor negativo (um estalo alto). O limite o segura em 32.767 (uma saturação leve).</details>
7. Por que as faixas são convertidas durante a gravação e não depois da reunião?
   <details><summary>Resposta</summary>Para que a transcrição e a diarização ao vivo consigam ler os arquivos em
   crescimento no formato do Whisper, para que os arquivos tenham 1/12 do tamanho nativo (*para 48 kHz estéreo
   float*), e para que nada precise ser convertido quando a reunião termina.</details>
