# MP3 e compressão de áudio

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** codecs com perda, como o MP3, deixam arquivos de áudio dez ou mais vezes menores jogando fora o
> que um ouvinte dificilmente escutaria, o que é perfeito para ouvir uma reunião de novo e errado para qualquer coisa
> que precise processar as amostras originais.

## O problema que resolve

Áudio sem compressão é grande: as duas faixas do Earshot ocupam cerca de 230 MB por hora de reunião. Guardadas por 30
dias, uma agenda cheia lota um disco. As pessoas ainda querem **ouvir** uma reunião ao lado da transcrição ("ela disse
quinze ou cinquenta?"). A compressão dá um arquivo pequeno o bastante para guardar ao lado de cada transcrição.

## Analogia

> 💡 **Analogia.** Resumir um e-mail longo. Um resumo **sem perda** é um arquivo ZIP: menor, mas todas as palavras
> voltam. Um resumo **com perda** mantém o sentido e descarta o enchimento: muito mais curto, e não dá para
> reconstruir o original exato. O MP3 é do tipo com perda, guiado pelo que o ouvido humano percebe. Onde a analogia
> falha: um MP3 é decodificado de volta numa forma de onda de duração completa; ele soa quase igual, mas cada amostra
> é ligeiramente diferente.

## Como funciona

### Sem perda versus com perda

| | Sem perda (FLAC, ZIP de um WAV) | Com perda (MP3, AAC, Opus) |
|---|---|---|
| As amostras originais voltam? | Exatamente | Não, uma aproximação |
| Taxa típica para fala | ~2:1 (*ilustrativo*) | 10:1 e mais |
| Bom para | Arquivamento, processamento posterior | Ouvir, streaming |

### Como um encoder com perda decide o que descartar (psicoacústica)

1. **Cortar em quadros.** O MP3 (MPEG-1 Layer III) processa quadros de 1.152 amostras.
2. **Ir para o domínio da frequência.** Um banco de filtros e uma transformada (MDCT) transformam cada quadro na
   intensidade de muitas bandas de frequência.
3. **Modelar o ouvido.** Um *modelo psicoacústico* estima, por banda, quanto ruído passaria despercebido:
   - **mascaramento**: um som alto esconde sons mais baixos em frequências próximas (e logo antes e logo depois dele
     no tempo);
   - **limiar de audição**: sons muito baixos, e frequências muito altas ou muito graves, mal são ouvidos.
4. **Quantizar grosseiramente onde ninguém vai ouvir.** Os bits vão para as bandas que importam; as outras recebem
   poucos ou nenhum.
5. **Empacotar** o resultado na **taxa de bits** (bitrate, bits por segundo) escolhida, com codificação de Huffman.

O decoder desfaz os passos 5 → 2 e obtém uma forma de onda que soa como a original.

### Bitrate, taxa de amostragem, tamanho

- O **bitrate** define o tamanho: `bytes por segundo = bitrate / 8`. 48 kbps → 6.000 bytes/s → **21,6 MB por hora**.
- **CBR** mantém o bitrate constante; **VBR** o varia conforme o conteúdo (o Earshot pede ao encoder um bitrate-alvo
  e não configura VBR).
- **Taxas de amostragem**: o MPEG-1 Layer III define 32, 44,1 e 48 kHz (MPEG-2 e 2.5 acrescentam 8–24 kHz).
- **Atraso do encoder**: arquivos MP3 costumam começar com alguns milissegundos de silêncio extra acrescentados pelo
  encoder, então um MP3 pode ficar levemente deslocado em relação à sua fonte (comportamento geral do MP3, *não
  medido para o Earshot*). Para ouvir uma reunião, é imperceptível.

### Os números do Earshot

| | `me.wav` / `others.wav` | `<transcript>.mp3` |
|---|---|---|
| Conteúdo | Um lado cada | Os dois lados mixados (ou um lado só para `.me` / `.others`) |
| Formato | PCM, 16 kHz, mono, 16 bits | MP3, 32 kHz, mono, 48 kbps |
| Tamanho por hora | 115,2 MB cada | cerca de 21,6 MB |
| Usado para | Whisper, diarização, impressões de voz, trechos, retranscrição | Ouvir |
| Guardado | Até a retenção (`Audio.KeepAudio`) | Junto com a transcrição, apagados juntos pela retenção |

```mermaid
flowchart LR
    A["me.wav 16 kHz"] --> M["Mixagem: soma as amostras<br/>(mesmo relógio)"]
    B["others.wav 16 kHz"] --> M
    M --> R["Reamostrador WDL → 32 kHz"]
    R --> P["ToWaveProvider16 (PCM de 16 bits)"]
    P --> E["MediaFoundationEncoder.EncodeToMp3<br/>48 kbps (encoder MP3 do Windows)"]
    E --> F["0902-ms-teams.mp3"]
    E -.->|"falha (edição N do Windows)"| W["0902-ms-teams.wav no lugar"]
```

Por que essas escolhas (do [`MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) e
do commit `18d918e`):

```csharp
/// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
private const int Mp3SampleRate = 32000;

/// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
private const int Mp3BitRate = 48000;
```

- É usado o encoder MP3 **do Windows** (acessado pelo Media Foundation), então o Earshot não distribui nenhuma
  biblioteca de MP3.
- 32 kHz é a menor taxa que esse encoder aceita; fazer upsampling da mixagem de 16 kHz não acrescenta nada nem perde
  nada.
- Se o Media Foundation estiver ausente (edições "N" do Windows), a exportação recorre ao WAV.
- As faixas WAV continuam **sem perda** porque tudo o que analisa áudio (Whisper, VAD, embeddings de quem fala)
  funciona melhor com as amostras originais, e um trecho pode ser transcrito de novo a partir delas.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Mixa as faixas e codifica o MP3 (32 kHz, 48 kbps), recorre ao WAV; nomes `<base>.mp3`, `.me.mp3`, `.others.mp3`; `FilesOf` os encontra para a retenção. |
| [`WavFile.ConvertToWhisperFormat`](../03-modules/core-audio.md#wavfile) | Decodifica MP3/M4A/... com `MediaFoundationReader` para `earshot transcribe <file>` e para ensinar uma voz a partir de um arquivo. |
| `SessionTranscriber` ([Pipeline](../03-modules/core-pipeline.md)) | Chama o exportador quando a transcrição é escrita, ou no modo só gravação (nome base `meeting` na pasta da sessão, e depois apaga os WAVs se `Audio.KeepAudio = false`). |
| `RetentionService` ([Retenção](../03-modules/core-retention.md)) | Apaga o áudio exportado junto com a transcrição. |
| `TranscriptAudioTests.Mp3_audio_is_much_smaller_than_wav` | 3 s de reunião: MP3 entre 1 KB e 40 KB (comentário: ~18 KB), WAV 96 KB; o MP3 decodifica para 2,9–3,2 s. |

Configurações: `Output.TranscriptAudio` (`["Meeting"]` por padrão; `Me`, `Others`, qualquer combinação, `[]` =
nenhum) e `Output.TranscriptAudioFormat` (`Mp3` ou `Wav`).

## 🧪 Experimente

Codifique um tom de 10 segundos do jeito que o Earshot faz e compare os tamanhos. Salve como `mp3.cs` e rode
`dotnet run mp3.cs` (.NET 10 ou posterior, Windows com Media Foundation):

```csharp
#:package NAudio.Wasapi@3.3.0
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

var tone = new SignalGenerator(16000, 1) { Frequency = 440, Gain = 0.3 }.Take(TimeSpan.FromSeconds(10));
WaveFileWriter.CreateWaveFile16("tone.wav", tone);

MediaFoundationApi.Startup();
using (var reader = new WaveFileReader("tone.wav"))
{
    var pcm = new WdlResamplingSampleProvider(reader.ToSampleProvider(), 32000).ToWaveProvider16();
    MediaFoundationEncoder.EncodeToMp3(pcm, "tone.mp3", 48000);
}

Console.WriteLine($"WAV {new FileInfo("tone.wav").Length:N0} bytes, MP3 {new FileInfo("tone.mp3").Length:N0} bytes");
```

Espere cerca de 320 KB para o WAV (10 s × 32.000 bytes) e cerca de 60 KB para o MP3 (10 s × 6.000 bytes).

## Para ir mais fundo

- 📚 [MP3](https://en.wikipedia.org/wiki/MP3) e [Psychoacoustics](https://en.wikipedia.org/wiki/Psychoacoustics) (Wikipédia)
- 📚 [MP3 encoder (Media Foundation)](https://learn.microsoft.com/windows/win32/medfound/mp3-audio-encoder) (Microsoft Learn: formatos suportados)
- 📚 [Media Foundation programming guide](https://learn.microsoft.com/windows/win32/medfound/media-foundation-programming-guide) (Microsoft Learn)
- 📚 [Áudio digital § 12](../02-fundamentals/01-digital-audio.md#12-compressão-e-mp3-em-resumo)

## Autoavaliação

1. Por que o Earshot mantém as faixas WAV mesmo salvando um MP3?
   <details><summary>Resposta</summary>O MP3 é com perda: as amostras dele diferem das originais. O Whisper, o VAD e
   os modelos de quem fala trabalham sobre o PCM original de 16 kHz, e um trecho pode ser transcrito de novo a partir
   dele.</details>
2. Qual o tamanho do MP3 de uma reunião de 90 minutos a 48 kbps?
   <details><summary>Resposta</summary>48.000 / 8 = 6.000 bytes/s × 5.400 s = 32,4 MB.</details>
3. Por que a mixagem é reamostrada para 32 kHz antes da codificação?
   <details><summary>Resposta</summary>O encoder MP3 do Windows só aceita 32, 44,1 ou 48 kHz; 32 kHz é a menor.</details>
4. O que acontece numa edição N do Windows sem o Media Feature Pack?
   <details><summary>Resposta</summary>A codificação MP3 lança uma exceção; o MP3 escrito pela metade é apagado e o
   áudio é salvo como WAV ao lado da transcrição.</details>
5. O que o modelo psicoacústico decide?
   <details><summary>Resposta</summary>Para cada banda de frequência de cada quadro, quanto ruído de quantização pode
   ser escondido (por mascaramento ou abaixo do limiar de audição), para que os bits vão só para onde o ouvido
   notaria.</details>
