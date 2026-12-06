# Formato de arquivo WAV

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um arquivo WAV é um pequeno cabeçalho que descreve o formato do áudio, seguido das amostras PCM
> cruas, tudo organizado em "chunks" RIFF (um id de 4 letras, um tamanho de 4 bytes e depois o conteúdo).

## O problema que resolve

Bytes PCM crus não significam nada sozinhos: é 16 kHz ou 48 kHz? Mono ou estéreo? Inteiros de 16 bits ou floats? Um
formato de arquivo precisa carregar essa descrição junto com os dados, de forma simples o bastante para que qualquer
programa consiga lê-la. O WAV, criado pela Microsoft e pela IBM em 1991, faz exatamente isso e nada mais, e é por isso
que ainda é o formato universal para áudio sem compressão — e o formato em que o Earshot grava.

## Analogia

> 💡 **Analogia.** Um contêiner de carga com uma etiqueta na porta: "conteúdo: 32.000 bytes de áudio de 16 kHz, mono,
> 16 bits". A etiqueta (cabeçalho) é pequena; a carga (amostras) é todo o resto. Onde a analogia falha: a etiqueta
> informa o **tamanho** da carga, e esse número só pode ser escrito quando o carregamento termina — se o caminhão sair
> antes (um travamento), a etiqueta fica errada. Todo o tratamento de travamentos do Earshot gira em torno de
> consertar essa etiqueta.

## Como funciona

### Chunks RIFF

Um arquivo WAV é um arquivo **RIFF** (Resource Interchange File Format). Tudo é um chunk:

```
offset size  content
0      4     "RIFF"
4      4     size of the rest of the file (file length − 8), little-endian uint32
8      4     "WAVE"
12     ...   chunks: each = id (4 ASCII chars) + size (uint32) + body (+ 1 pad byte if size is odd)
```

Os dois chunks de que todo WAV precisa:

- **`fmt `** (com um espaço): o formato. Para PCM, 16 bytes:

| Offset no corpo | Tamanho | Campo | Faixa do Earshot |
|---|---|---|---|
| 0 | 2 | format tag (1 = PCM, 3 = IEEE float, 0xFFFE = extensible) | 1 |
| 2 | 2 | canais | 1 |
| 4 | 4 | taxa de amostragem | 16.000 |
| 8 | 4 | byte rate (taxa × block align) | 32.000 |
| 12 | 2 | block align (canais × bytes por amostra) | 2 |
| 14 | 2 | bits por amostra | 16 |

- **`data`**: as amostras, PCM intercalado, little-endian.

Outros chunks podem aparecer (`LIST` com metadados, `fact` para formatos não PCM); um leitor precisa pular os chunks
que não conhece, usando o tamanho deles, e lembrar do byte de preenchimento depois de um corpo de tamanho ímpar.

### O cabeçalho canônico de 44 bytes — um dump real

Os bytes abaixo foram produzidos pelo `WaveFileWriter` do NAudio 3.3.0 (a classe e a versão que o Earshot usa) para
um arquivo de 16 kHz, mono, 16 bits, com 64 bytes de amostras, logo depois de um `Flush()`:

```
52 49 46 46  64 00 00 00  57 41 56 45  66 6D 74 20    "RIFF" 100 "WAVE" "fmt "
10 00 00 00  01 00 01 00  80 3E 00 00  00 7D 00 00    16 | PCM, 1 ch | 16000 Hz | 32000 B/s
02 00 10 00  64 61 74 61  40 00 00 00  ...samples...   align 2, 16 bit | "data" | 64 bytes
```

- `64 00 00 00` no offset 4 = 100 = 108 (comprimento do arquivo) − 8.
- `80 3E 00 00` = 0x3E80 = 16.000; `00 7D 00 00` = 0x7D00 = 32.000.
- `40 00 00 00` no **offset 40** = 64 bytes de dados. As amostras começam no offset 44.

### Os dois tamanhos e o problema do travamento

O tamanho RIFF (offset 4) e o tamanho dos dados (offset 40 no layout canônico) dependem de quanto áudio existe. Um
escritor que grava por uma hora só os conhece no final. Um escritor típico coloca zeros ali no começo e escreve os
valores reais quando o arquivo é fechado. Se o processo morrer antes, o cabeçalho diz "0 bytes de áudio" enquanto o
arquivo contém uma hora: muitos players então mostram um arquivo vazio.

Duas defesas, ambas usadas pelo Earshot:

1. **Atualizar o cabeçalho regularmente** durante a escrita. O `WaveFileWriter.Flush()` do NAudio reescreve os dois
   tamanhos com os valores atuais (visto no dump acima). O `TrackWriter` faz flush a cada 5 segundos.
2. **Consertar depois do fato**: o tamanho real dos dados é "tudo desde o início do corpo de `data` até o fim do
   arquivo", arredondado para baixo até amostras inteiras. O `WavFile.RepairHeader` escreve isso.

```mermaid
flowchart TB
    A["Gravação: TrackWriter escreve amostras"] --> B{"5 s desde o último flush?"}
    B -->|sim| C["WaveFileWriter.Flush():<br/>tamanhos nos offsets 4 e 40 atualizados"]
    B -->|não| A
    C --> A
    A -->|"processo morto"| D["Arquivo em disco: cabeçalho no máximo ~5 s defasado"]
    D --> E["Próxima partida: sessão retomada"]
    E --> F["SessionTranscriber: WavFile.RepairHeader<br/>tamanho dos dados = comprimento − 44, par"]
    F --> G["O Whisper lê a faixa inteira"]
```

### Limites

Os tamanhos são inteiros de 32 bits sem sinal: um WAV não consegue descrever mais de 4 GiB. Aos 32.000 bytes por
segundo do Earshot, uma faixa chega lá depois de cerca de 37 horas. (Formatos como RF64 ou W64 tiram esse limite; o
Earshot não precisa deles.) De qualquer forma, o `RepairHeader` limita o valor a `uint.MaxValue`.

### Lendo um arquivo enquanto ele é escrito

O tamanho dos dados no cabeçalho diz a um leitor quanto áudio ler. Outro processo (ou outra parte do mesmo programa)
pode abrir um WAV que ainda está sendo gravado e ler até o último tamanho gravado pelo flush, **se** o abrir com um
modo de compartilhamento que tolere um escritor (`FileShare.ReadWrite`). O `PcmTrackReader` do Earshot faz exatamente
isso para a transcrição ao vivo: ele enxerga a faixa até o último flush de 5 segundos.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`TrackWriter`](../03-modules/core-audio.md#trackwriter) | Escreve `me.wav` / `others.wav` por meio do `WaveFileWriter`; `FlushPeriodically` atualiza os tamanhos a cada 5 s. |
| [`WavFile.RepairHeader`](../03-modules/core-audio.md#wavfile) | Encontra o chunk `data` e reescreve os dois tamanhos a partir do comprimento do arquivo (amostras inteiras de 16 bits). Chamado antes de toda transcrição. |
| [`WavFile.Truncate`](../03-modules/core-audio.md#wavfile) | Lê `byteRate`/`blockAlign` do `fmt `, corta o arquivo num bloco inteiro e depois conserta (usado para remover o silêncio de uma suspensão do computador). |
| `WavFile.TryReadRiffHeader`, `ReadChunks`, `RiffChunk` | O parser RIFF mínimo: verificação de `RIFF....WAVE`, percurso dos chunks com bytes de preenchimento. |
| [`PcmTrackReader`](../03-modules/core-audio.md#pcmtrackreader) | Abre com `FileShare.ReadWrite \| FileShare.Delete` para ler faixas ao vivo; confere que é PCM de 16 bits mono. |
| [`MeetingAudioExporter`](../03-modules/core-audio.md#meetingaudioexporter) | Escreve um `.wav` ao lado da transcrição quando `TranscriptAudioFormat = Wav`, ou quando a codificação MP3 falha. |
| `WavFileTests` | [`tests/Earshot.Tests/Audio/AudioTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioTests.cs): conserto após travamento, chunks ímpares, arquivos AVI, arquivos curtos. |

## 🧪 Experimente

Escreva um WAV minúsculo e leia o cabeçalho dele de volta, só com o PowerShell. (Nenhum dado do Earshot é tocado.)

```powershell
$path = "$env:TEMP\header-demo.wav"
$data = [byte[]]::new(64)                                   # 32 samples of silence
$ms = [System.IO.MemoryStream]::new(); $w = [System.IO.BinaryWriter]::new($ms)
$w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36 + $data.Length)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
$w.Write([Text.Encoding]::ASCII.GetBytes('fmt ')); $w.Write([int]16); $w.Write([int16]1); $w.Write([int16]1)
$w.Write([int]16000); $w.Write([int]32000); $w.Write([int16]2); $w.Write([int16]16)
$w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$data.Length); $w.Write($data); $w.Flush()
[IO.File]::WriteAllBytes($path, $ms.ToArray())
$b = [IO.File]::ReadAllBytes($path)
($b[0..43] | ForEach-Object { $_.ToString('X2') }) -join ' '
"sample rate = " + [BitConverter]::ToInt32($b, 24) + ", data bytes = " + [BitConverter]::ToInt32($b, 40)
```

O cabeçalho que ele imprime é, byte a byte, o mesmo que o NAudio escreveu no dump acima. Depois simule um travamento
zerando o tamanho dos dados, `[Array]::Clear($b, 40, 4); [IO.File]::WriteAllBytes($path, $b)`, e abra o arquivo num
player: ele parece vazio, embora as amostras ainda estejam lá. Esse é o estado que o `RepairHeader` conserta.

## Para ir mais fundo

- 📚 [Resource Interchange File Format (RIFF)](https://learn.microsoft.com/windows/win32/xaudio2/resource-interchange-file-format--riff-) (Microsoft Learn)
- 📚 [WAVEFORMATEX](https://learn.microsoft.com/windows/win32/api/mmeapi/ns-mmeapi-waveformatex) (o corpo do `fmt `)
- 📚 [WAVE PCM soundfile format](http://soundfile.sapp.org/doc/WaveFormat/) (uma descrição clássica de uma página)
- 📚 `WaveFileWriter` e `WaveFileReader` do NAudio ([código-fonte no GitHub](https://github.com/naudio/NAudio))

## Autoavaliação

1. Em quais offsets ficam os dois tamanhos de um cabeçalho WAV canônico de 44 bytes, e o que eles contam?
   <details><summary>Resposta</summary>Offset 4: o tamanho RIFF, comprimento do arquivo − 8. Offset 40: o tamanho dos
   dados, os bytes de amostras depois do offset 44.</details>
2. Um WAV no formato do Earshot tem 1.600.045 bytes e o seu tamanho de dados diz 0. O que o `RepairHeader` escreve?
   <details><summary>Resposta</summary>Dados = 1.600.045 − 44 = 1.600.001 → arredondado para amostras inteiras,
   1.600.000. RIFF = 1.600.045 − 8 = 1.600.037.</details>
3. Por que um leitor de chunks precisa somar um byte depois de um chunk de tamanho ímpar?
   <details><summary>Resposta</summary>O RIFF alinha os chunks em limites de 2 bytes: um corpo ímpar é seguido de um
   byte de preenchimento que o tamanho não conta.</details>
4. Por que a transcrição ao vivo consegue ler o `me.wav` enquanto ele é gravado, e quanto dele ela vê?
   <details><summary>Resposta</summary>O `PcmTrackReader` o abre com `FileShare.ReadWrite`, então o handle do escritor
   não o bloqueia. Ele vê tanto quanto diz o tamanho de dados do cabeçalho, atualizado pelo flush de 5 segundos.</details>
5. Por que um arquivo que começa com `RIFF....AVI ` é recusado pelo `WavFile`, mesmo sendo um arquivo RIFF?
   <details><summary>Resposta</summary>O `TryReadRiffHeader` também confere se o tipo de forma no offset 8 é `WAVE`; um
   AVI é outro tipo de RIFF.</details>
