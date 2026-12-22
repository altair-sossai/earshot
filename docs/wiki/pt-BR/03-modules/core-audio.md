# Áudio

[← Detecção](core-detection.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Transcrição →](core-transcription.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Audio/`](../../../../src/Earshot.Core/Audio/)

```
src/Earshot.Core/Audio/
├── AudioDevices.cs          ← lista microfones/alto-falantes e encontra um pelo id, por parte do nome ou o padrão do Windows
├── DualTrackRecorder.cs     ← grava "me.wav" (microfone) e "others.wav" (loopback) num único relógio; acompanha trocas de dispositivo; reinicia capturas perdidas
├── RestartBudget.cs         ← decide se uma captura que parou pode reiniciar mais uma vez (20 quedas seguidas, zerado após 1 min de captura estável)
├── SampleConverter.cs       ← transforma os bytes brutos e intercalados da captura (int16/24/32, float32/64) em amostras float mono
├── TrackWriter.cs           ← grava um WAV de 16 kHz mono 16 bits à medida que os buffers chegam: downmix, reamostragem, lacunas preenchidas com silêncio, cabeçalho atualizado a cada 5 s
├── WavFile.cs               ← repara/trunca cabeçalhos WAV, converte qualquer áudio para 16 kHz mono, recorta trechos; PcmTrackReader lê uma faixa por tempo
├── MeetingAudioExporter.cs  ← mixa as faixas e salva "<transcrição>.mp3" (ou .wav), ".me.mp3", ".others.mp3" ao lado da transcrição
└── ReplayRecording.cs       ← só em cópias de teste: uma reunião gravada tocada de novo como a reunião sendo gravada (ReplayTrack, ReplayRecording)
```

Peças fora da pasta que participam do mesmo recurso:

| Peça | Onde | Papel |
|---|---|---|
| `RecordingEngine` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | Cria um `DualTrackRecorder` por reunião (por meio de uma fábrica), o inicia com o microfone do app de reunião (e a saída, com `Audio.FollowAppOutput` ligado), chama `SwitchMicrophone` / `SwitchOutput`, `Stop` e `WavFile.Truncate` depois de uma suspensão. Veja [Pipeline](core-pipeline.md). |
| `RunCommand` | [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Constrói o engine com `() => new DualTrackRecorder(options.Audio)` ou, numa cópia de teste com `EARSHOT_REPLAY` definida, com o `ReplayRecording` como fonte de microfone, gravador e fonte de título. |
| `TaskReplay` | [`TaskDetection/TaskReplay.cs`](../../../../src/Earshot.Core/TaskDetection/TaskReplay.cs) | `earshot tasks replay`: escreve de novo, aos poucos, as faixas de uma reunião gravada com `ReplayTrack`. Veja [Detecção de tarefas](core-task-detection.md). |
| `RecordCommand` | [`Cli/Commands/RecordCommand.cs`](../../../../src/Earshot.Cli/Commands/RecordCommand.cs) | `earshot record`: usa o `DualTrackRecorder` diretamente, mostra os medidores `MicLevel` / `SystemLevel`. |
| `DevicesCommand`, `ConfigCommands`, `RecordingViewModel` | CLI e App | `AudioDevices.List()` para o `earshot devices`, o assistente de configuração e a lista de microfones do app. |
| `SessionTranscriber` | [`Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Chama `WavFile.RepairHeader` antes de transcrever, e `MeetingAudioExporter.Export` ao escrever a transcrição (ou no modo só gravação). |
| `WhisperTranscriber`, `SpeakerDiarizer`, `VoiceEmbedder`, `VoiceTeacher` | Transcrição e Diarização | Leem as faixas por meio do `PcmTrackReader` (`OpenWhisperTrack`, `LiveMargin`). |
| `TranscribeCommand` | [`Cli/Commands/TranscribeCommand.cs`](../../../../src/Earshot.Cli/Commands/TranscribeCommand.cs) | `WavFile.IsWhisperFormat`, `ConvertToWhisperFormat`, `WriteClip` para `earshot transcribe <file> --from --to`. |
| `RecordingsCommands` | [`Cli/Commands/RecordingsCommands.cs`](../../../../src/Earshot.Cli/Commands/RecordingsCommands.cs) | `earshot recordings export`: repara cabeçalhos e exporta o áudio de reuniões mais antigas. |
| `RetentionService` | [`Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | `MeetingAudioExporter.FilesOf` para apagar o áudio ao lado de uma transcrição vencida. |
| `AudioOptions`, `OutputOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `MicDevice`, `CaptureSystemAudio`, `SystemDevice`, `FollowAppOutput`, `KeepAudio`, `TranscriptAudio`, `TranscriptAudioFormat`. |
| Testes | [`tests/Earshot.Tests/Audio/`](../../../../tests/Earshot.Tests/Audio/), [`Output/TranscriptAudioTests.cs`](../../../../tests/Earshot.Tests/Output/TranscriptAudioTests.cs), [`Support/AudioFactory.cs`](../../../../tests/Earshot.Tests/Support/AudioFactory.cs) | Veja [Testes](#testes). |

## Para que serve

> 📖 **Do zero:** [Amostragem e PCM](../08-concepts/sampling-and-pcm.md), [Formato de arquivo WAV](../08-concepts/wav-file-format.md),
> [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md), [Interop COM](../08-concepts/com-interop.md)
> e [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md). As páginas de fundamentos
> [Áudio digital](../02-fundamentals/01-digital-audio.md) e [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md)
> contam a história inteira.

Quando a [Detecção](core-detection.md) diz "uma reunião começou no Teams, no microfone do headset", alguém precisa
transformar som em arquivos. Esse alguém é este módulo. O problema tem mais cantos do que parece:

1. **Duas fontes, uma linha do tempo.** A sua voz vem do microfone. As outras pessoas saem dos seus
   alto-falantes ou fones de ouvido. O Earshot grava as duas coisas, em dois arquivos separados (`me.wav` e `others.wav`), para que a
   transcrição possa dizer quem é "Me" e quem é "Others" sem adivinhar. Mas os dois arquivos precisam ficar
   **alinhados**: o segundo 754 de um arquivo precisa ser o segundo 754 do outro, e da reunião.
2. **Os alto-falantes ficam em silêncio a maior parte do tempo, e aí não entregam nada.** A captura *loopback* do Windows (a
   cópia do que os alto-falantes tocam) não envia dado nenhum enquanto nada está tocando. Um escritor ingênuo geraria um
   arquivo mais curto que a reunião e que vai se desalinhando da faixa do microfone.
3. **Dispositivos vêm e vão.** Um headset Bluetooth se conecta, um headset USB é desconectado, o app de reunião passa para
   outro microfone ou (acompanhado só com `Audio.FollowAppOutput` ligado) passa a tocar em outra saída. A gravação
   precisa acompanhar e não pode parar.
4. **O processo pode morrer.** Uma queda, uma falta de energia, uma atualização. O que foi gravado precisa continuar sendo um arquivo de áudio válido.
5. **O Whisper quer um formato só.** 16 kHz, mono, PCM de 16 bits. Os dispositivos entregam o que bem entendem (muitas vezes 48 kHz,
   estéreo, float de 32 bits).
6. **As pessoas querem ouvir depois.** Um MP3 pequeno ao lado de cada transcrição, com os dois lados mixados.

As respostas, uma linha para cada: um `Stopwatch` compartilhado pelas duas faixas e silêncio escrito em toda lacuna
(`DualTrackRecorder`, `TrackWriter`); ouvir os eventos de dispositivo padrão do Windows e reiniciar capturas perdidas
(`CaptureTrack`, `RestartBudget`); atualizar o cabeçalho do WAV a cada 5 segundos e repará-lo a partir do tamanho do arquivo
depois de uma queda (`TrackWriter`, `WavFile.RepairHeader`); converter cada buffer assim que ele chega (`SampleConverter`,
reamostrador WDL); mixar e codificar com o Media Foundation no fim (`MeetingAudioExporter`).

```mermaid
sequenceDiagram
    participant Eng as RecordingEngine
    participant Rec as DualTrackRecorder
    participant Mic as CaptureTrack (Me)
    participant Sys as CaptureTrack (Others)
    participant W as TrackWriter
    participant Win as WASAPI (Windows)
    Eng->>Rec: Start(dir, micDeviceId, outputDeviceId)
    Rec->>Rec: _clock.Restart()
    Rec->>Mic: Start() → AudioDevices.Find → WasapiCapture
    Rec->>Sys: Start() → WasapiLoopbackCapture
    Rec->>Rec: timer de preenchimento (2 s), vigia os dispositivos padrão
    loop a cada ~100 ms de som
        Win-->>Mic: DataAvailable(bytes)
        Mic->>W: Write(bytes)
        W->>W: ToMono → lacuna? silêncio → reamostra → int16 → arquivo
    end
    loop a cada 2 s
        Rec->>Sys: PadToClock() (o loopback pode estar em silêncio)
    end
    Win-->>Rec: DefaultDeviceChanged
    Rec->>Sys: SwitchTo(null) numa thread de trabalho
    Eng->>Rec: Stop()
    Rec->>Mic: Stop() + PadToClock
    Rec->>Sys: Stop() + PadToClock
    Rec->>W: Dispose() → cabeçalho final
```

## Os arquivos no disco

Cada reunião ganha uma pasta dentro de `Output.AudioDir` (padrão `%LOCALAPPDATA%\Earshot\recordings`), criada por
`SessionStore.Create` no [Pipeline](core-pipeline.md): `20261203-090200-ms-teams\`. Dentro dela:

| Arquivo | Escrito por | Conteúdo |
|---|---|---|
| `me.wav` | `TrackWriter` (via `CaptureTrack` Me) | Microfone, PCM de 16 kHz mono 16 bits |
| `others.wav` | `TrackWriter` (via `CaptureTrack` Others) | Loopback do dispositivo de saída, mesmo formato; não existe quando `CaptureSystemAudio` está desligado ou o loopback falhou |
| `session.json` | `SessionStore` | O estado da sessão, incluindo a lista de faixas retornada por `DualTrackRecorder.Start` |

A 16.000 amostras por segundo × 2 bytes, cada faixa cresce 32.000 bytes por segundo: 115,2 MB por hora, cerca de
230 MB por hora para as duas (o README dá o mesmo número). O MP3 ao lado da transcrição (48 kbps) tem
cerca de 21,6 MB por hora.

---

## AudioDeviceInfo

```csharp
public sealed record AudioDeviceInfo(string Id, string Name, bool IsInput, bool IsDefault);
```

Uma descrição simples de um endpoint de áudio, para exibição: o `earshot devices` imprime uma tabela deles, e o assistente
de configuração (`ConfigCommands.AskMicrophone`) e a página *Gravação* do app listam as entradas. `Id` é o id do endpoint
no Windows (uma string como `{0.0.1.00000000}.{GUID}`), `Name` é o nome amigável ("Headset Microphone (Jabra
Evolve2 65)" — *ilustrativo*), `IsDefault` diz se ele é o padrão para o papel (role) que o Earshot usa (veja abaixo).

## AudioDevices

[`AudioDevices.cs`](../../../../src/Earshot.Core/Audio/AudioDevices.cs) — uma classe estática com dois métodos. Ela
é o único lugar que transforma "qual dispositivo?" num `MMDevice` do NAudio.

### `List()`

```csharp
public static IReadOnlyList<AudioDeviceInfo> List()
{
    using var enumerator = new MMDeviceEnumerator();
    var result = new List<AudioDeviceInfo>();
    foreach (var (flow, role) in new[] { (DataFlow.Capture, Role.Communications), (DataFlow.Render, Role.Multimedia) })
    {
        string? defaultId = null;
        if (enumerator.HasDefaultAudioEndpoint(flow, role))
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(flow, role);
            defaultId = defaultDevice.ID;
        }

        foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (device)
            {
                result.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, flow == DataFlow.Capture, device.ID == defaultId));
            }
        }
    }

    return result;
}
```

Linha por linha:

- `new MMDeviceEnumerator()` cria o objeto COM `IMMDeviceEnumerator` do Windows (veja
  [Interop COM](../08-concepts/com-interop.md)). O `using` o libera no fim do método.
- O laço roda duas vezes: microfones (`DataFlow.Capture`) com o papel de **comunicações**, depois saídas
  (`DataFlow.Render`) com o papel **multimídia**. Esses são os mesmos papéis que o `Find` usa para "o padrão",
  então "Default: yes" no `earshot devices` significa exatamente "o dispositivo que o Earshot escolheria". (Os papéis são explicados em
  [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md#3-dispositivos-padrão-e-papéis).)
- `HasDefaultAudioEndpoint` primeiro, porque `GetDefaultAudioEndpoint` lança exceção quando não há nenhum (um PC sem
  microfone).
- `EnumerateAudioEndPoints(flow, DeviceState.Active)` lista só os dispositivos presentes e habilitados; os desconectados
  ou desabilitados ficam de fora.
- Todo `MMDevice` é descartado logo depois que o id e o nome dele são copiados: cada um guarda uma referência COM.

### `Find(selector, input)`

```csharp
public static MMDevice? Find(string? selector, bool input)
{
    // Disposed here: a device it returns holds a COM reference of its own.
    using var enumerator = new MMDeviceEnumerator();
    var flow = input ? DataFlow.Capture : DataFlow.Render;

    if (string.IsNullOrWhiteSpace(selector))
    {
        var role = input ? Role.Communications : Role.Multimedia;
        return enumerator.HasDefaultAudioEndpoint(flow, role) ? enumerator.GetDefaultAudioEndpoint(flow, role) : null;
    }

    MMDevice? byName = null;
    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
    {
        if (device.ID.Equals(selector, StringComparison.OrdinalIgnoreCase))
        {
            byName?.Dispose();
            return device;
        }

        if (byName is null && device.FriendlyName.Contains(selector, StringComparison.OrdinalIgnoreCase))
        {
            byName = device;
            continue;
        }

        device.Dispose();
    }

    return byName;
}
```

O que ele faz:

1. **Seletor vazio → o padrão do Windows** para o papel: microfone de comunicações, saída multimídia. Ou
   `null` se esse dispositivo não existir.
2. **Caso contrário, um id exato ganha.** O laço guarda o primeiro dispositivo cujo nome amigável *contém* o seletor
   (`byName`), mas continua procurando: se um dispositivo mais adiante tiver exatamente aquele id, ele retorna esse e descarta o
   que casou pelo nome. É por isso que `Audio.MicDevice` pode conter tanto um id completo quanto "parte de um nome" (`"Jabra"`).
3. Todo dispositivo que não é retornado é descartado (`device.Dispose()`), então nenhuma referência COM vaza.
4. `null` quando nada casou. Quem chama decide o que fazer (`CaptureTrack.StartCapture` cai para o
   padrão e registra um aviso).

> ⚠️ **Atenção.** O `using var enumerator` é descartado quando o `Find` retorna, mas o `MMDevice` que ele retornou
> continua utilizável. Isso não é óbvio com COM, e foi uma mudança: o commit `0ef35d3` (05/12/2026) fez o `Find`
> liberar o seu enumerador na hora, "instead of leaving it to the finalizer (every capture start and device switch
> made one)". O teste `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` prova que o dispositivo ainda
> funciona depois que o enumerador foi embora e depois de uma coleta de lixo forçada.

## IAudioRecorder, TrackKind, RecordedTrack

```csharp
public interface IAudioRecorder : IDisposable
{
    bool IsRecording { get; }
    TimeSpan Elapsed { get; }
    float MicLevel { get; }
    float SystemLevel { get; }
    IReadOnlyList<RecordedTrack> Start(string directory, string? micDeviceId = null, string? outputDeviceId = null);
    void SwitchMicrophone(string micDeviceId)
    {
    }

    void SwitchOutput(string outputDeviceId)
    {
    }

    void Stop();
}

public enum TrackKind { Me, Others }

public sealed record RecordedTrack(TrackKind Kind, string FileName);
```

O `IAudioRecorder` existe por um motivo: os testes. O `RecordingEngine` recebe uma fábrica `Func<IAudioRecorder>`, então
os testes do engine usam um `FakeRecorder` ([`tests/Earshot.Tests/Support/Fakes.cs`](../../../../tests/Earshot.Tests/Support/Fakes.cs))
que escreve um segundo de silêncio por faixa em vez de abrir dispositivos reais.

- `Elapsed` é o relógio da gravação. O engine o usa para os deslocamentos das capturas de tela, o tamanho dos trechos no modo contínuo,
  as passadas da transcrição ao vivo e a detecção de suspensão.
- `MicLevel` / `SystemLevel` são níveis de pico entre 0 e 1, mostrados como medidores pelo painel, pelo `earshot record`
  e pelo app.
- `Start` retorna a lista de arquivos de faixa que *vai* produzir: `[Me "me.wav"]`, mais `[Others "others.wav"]` quando
  o loopback começou. O engine guarda essa lista no `session.json`, para que o código posterior saiba quais arquivos existem.
- `micDeviceId` / `outputDeviceId` são o microfone de onde o app de reunião captura e a saída em que ele toca os
  outros participantes, como a Detecção os viu (os dois são ignorados quando a configuração fixa um dispositivo). O
  engine só passa `outputDeviceId` com `Audio.FollowAppOutput` ligado; senão ele é null (a saída padrão).
- `SwitchMicrophone` e `SwitchOutput` têm uma **implementação padrão** (um recurso do C# 8: um método de interface com
  corpo) que não faz nada. Um gravador que não consegue trocar de dispositivo não precisa implementá-los.

`TrackKind` decide o rótulo das linhas de cada faixa antes da diarização ("Me" / "Others", de
`Output.MeLabel` / `OthersLabel`) e qual arquivo vai para as exportações `.me.mp3` / `.others.mp3`.

## DualTrackRecorder

[`DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) — o gravador real. Criado pelo
engine para cada reunião (`() => new DualTrackRecorder(options.Audio)` no `RunCommand`), e diretamente pelo
`earshot record`. Ele recebe o objeto `AudioOptions` na construção; como a fábrica lê
`options.Audio` toda vez, uma mudança de configuração vale a partir da próxima reunião.

### Estado

| Campo | Significado |
|---|---|
| `_clock` (`Stopwatch`) | **O relógio compartilhado.** As duas faixas perguntam a ele "que horas são?" (`() => _clock.Elapsed`). `Elapsed` o expõe. |
| `_gate` (`Lock`) | Protege os campos abaixo: `Start`, `Stop`, `SwitchMicrophone`, `SwitchOutput` e o tratador de troca de dispositivo o adquirem. |
| `_mic`, `_system` (`CaptureTrack?`) | As duas faixas. `_system` é null quando o loopback está desligado ou falhou. |
| `_padTimer` (`Timer?`) | A cada 2 s, preenche o `others.wav` com silêncio até o relógio. |
| `_deviceEvents`, `_deviceNotifications` | Um `MMDeviceEnumerator` e o cliente de notificações do NAudio, para ouvir "o dispositivo padrão mudou". |
| `_micFollowsDefault`, `_systemFollowsDefault` | Se cada faixa muda de dispositivo quando o Windows troca o dispositivo padrão. |
| `IsRecording` | Verdadeiro entre um `Start` bem-sucedido e o `Stop`. |

Constantes: `MicFileName = "me.wav"`, `SystemFileName = "others.wav"`.

### `Start(directory, micDeviceId, outputDeviceId)` linha por linha

```csharp
lock (_gate)
{
    if (IsRecording)
    {
        throw new InvalidOperationException("Already recording.");
    }

    Directory.CreateDirectory(directory);
    _clock.Restart();
    var tracks = new List<RecordedTrack>();
```

O relógio começa **antes** de qualquer uma das capturas. O tempo zero dos dois arquivos é este instante, então as duas faixas o compartilham.

```csharp
    var micSelector = string.IsNullOrWhiteSpace(options.MicDevice) ? micDeviceId : options.MicDevice;
    _mic = new CaptureTrack(TrackKind.Me, Path.Combine(directory, MicFileName), micSelector, loopback: false, () => _clock.Elapsed);
    try
    {
        _mic.Start();
    }
    catch
    {
        _mic.Dispose();
        _mic = null;
        throw;
    }

    tracks.Add(new RecordedTrack(TrackKind.Me, MicFileName));
```

Qual microfone? **Um dispositivo fixado ganha** (`Audio.MicDevice`, um id ou parte de um nome). Senão, o dispositivo que o
app de reunião usa, que a Detecção descobriu pela sessão de áudio do app (`micDeviceId`, veja
[Detecção](core-detection.md#audiosessionmicusagesource)). Senão (`null`), o microfone de comunicações padrão do
Windows. Essa regra vem do commit `73aeb10` ("Record from the meeting app's microphone"): gravar o
microfone padrão enquanto o app de reunião usa outro grava a pessoa errada, ou ninguém.

O microfone é **obrigatório**: se ele não puder começar, a exceção sobe e o engine registra "Could not start
recording", apaga a pasta da sessão e tenta de novo 30 s depois (`RetryDelay`).

```csharp
    if (options.CaptureSystemAudio)
    {
        var systemSelector = string.IsNullOrWhiteSpace(options.SystemDevice) ? outputDeviceId : options.SystemDevice;
        var system = new CaptureTrack(TrackKind.Others, Path.Combine(directory, SystemFileName), systemSelector, loopback: true, () => _clock.Elapsed);
        try
        {
            system.Start();
            _system = system;
            tracks.Add(new RecordedTrack(TrackKind.Others, SystemFileName));

            // Loopback is silent (no callbacks) while nothing plays: keep its file growing.
            _padTimer = new Timer(_ => _system?.PadToClock(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            // No output device (or it is busy): still record the microphone.
            system.Dispose();
            SafeFile.TryDelete(Path.Combine(directory, SystemFileName));
            Log.Warning($"System audio capture unavailable, recording the microphone only: {ex.Message}");
        }
    }
```

Qual saída? **Um dispositivo fixado ganha** (`Audio.SystemDevice`); senão, com `Audio.FollowAppOutput` ligado, a saída
em que o app de reunião toca, que a Detecção descobriu pelas sessões do app nas saídas (`outputDeviceId`, veja
[Detecção](core-detection.md#audiosessionmicusagesource)); senão (`null`: a opção desligada, o padrão, ou a saída do
app ainda desconhecida), a saída multimídia padrão do Windows, como sempre. Capturar em loopback a saída padrão
enquanto o app toca num headset que não é o padrão grava silêncio: é para isso que serve a opção.

O loopback é **opcional**: se ele falhar (nenhum dispositivo de saída, um erro de driver), a reunião continua sendo
gravada, só com o microfone. O `others.wav` criado pela metade (o `TrackWriter` cria o arquivo com um cabeçalho
antes de a captura começar) é apagado, para que nenhuma faixa vazia fique para trás e o `session.json` não a liste. Essa
tolerância também é do commit `73aeb10` ("tolerate missing loopback").

O **timer de preenchimento** é a resposta ao problema 2 de [Para que serve](#para-que-serve): o loopback do WASAPI não dispara
eventos `DataAvailable` enquanto o computador não toca nada. Sem o timer, o `others.wav` pararia de crescer
durante os silêncios; isso seria corrigido no próximo som (o preenchimento de lacunas em `TrackWriter.Write`), mas um leitor ao vivo
(a transcrição ao vivo) veria um arquivo curto, e o cabeçalho não seria atualizado. A cada 2 segundos o
timer escreve zeros até o relógio.

```csharp
    _micFollowsDefault = string.IsNullOrWhiteSpace(options.MicDevice) && string.IsNullOrWhiteSpace(micDeviceId);
    _systemFollowsDefault = _system is not null && string.IsNullOrWhiteSpace(options.SystemDevice) && string.IsNullOrWhiteSpace(outputDeviceId);
    if (_micFollowsDefault || _systemFollowsDefault)
    {
        WatchDefaultDevices();
    }

    IsRecording = true;
    return tracks;
}
```

Uma faixa **segue o padrão do Windows** só quando ninguém escolheu o dispositivo dela: nenhum dispositivo fixado e nenhum
dispositivo conhecido a partir do app de reunião (o microfone dele para *Me*, a saída dele para *Others*, passada só com
`Audio.FollowAppOutput` ligado). Um dispositivo fixado nunca é trocado ("Pinned devices are kept", commit `0d850aa`).

### `Stop()` e `Dispose()`

```csharp
lock (_gate)
{
    if (!IsRecording) return;

    _padTimer?.Dispose();
    _padTimer = null;
    StopWatchingDefaultDevices();
    _mic?.Stop();
    _system?.Stop();
    _clock.Stop();
    _mic?.Dispose();
    _system?.Dispose();
    _mic = null;
    _system = null;
    IsRecording = false;
}
```

A ordem importa. O timer e os eventos de dispositivo vão primeiro, para que nada reinicie uma captura enquanto ela está sendo
parada. Cada `CaptureTrack.Stop()` para a sua captura e **preenche o seu arquivo até o relógio** — assim os dois arquivos terminam
no mesmo instante. Depois o relógio para, e o `Dispose` fecha os escritores, o que grava o cabeçalho WAV final.
`Dispose()` simplesmente chama `Stop()`; chamar `Stop` duas vezes é inofensivo.

### `SwitchMicrophone(micDeviceId)`

```csharp
lock (_gate)
{
    if (!IsRecording || _mic is not { } mic || !string.IsNullOrWhiteSpace(options.MicDevice) || string.IsNullOrWhiteSpace(micDeviceId))
    {
        return;
    }

    _micFollowsDefault = false;
    if (!string.Equals(mic.DeviceId, micDeviceId, StringComparison.OrdinalIgnoreCase))
    {
        Log.Info("The meeting app moved to another microphone; recording from it.");
        _ = Task.Run(() => mic.SwitchTo(micDeviceId));
    }
}
```

Chamado pelo engine (`RecordingEngine.FollowDevices`) quando a Detecção vê a sessão de captura do app de reunião
em outro microfone. Ignorado quando há um microfone fixado. Daí em diante, o microfone segue o **app**, e não
o padrão do Windows (`_micFollowsDefault = false`). A troca em si roda numa tarefa do thread pool: abrir um
dispositivo leva tempo, e o laço do engine não pode esperar por isso.

### `SwitchOutput(outputDeviceId)`

```csharp
lock (_gate)
{
    if (!IsRecording || _system is not { } system || !string.IsNullOrWhiteSpace(options.SystemDevice) || string.IsNullOrWhiteSpace(outputDeviceId))
    {
        return;
    }

    _systemFollowsDefault = false;
    if (!string.Equals(system.DeviceId, outputDeviceId, StringComparison.OrdinalIgnoreCase))
    {
        Log.Info("The meeting app moved to another output; recording the other participants from it.");
        _ = Task.Run(() => system.SwitchTo(outputDeviceId));
    }
}
```

O espelho de `SwitchMicrophone` para a faixa *Others*, chamado pelo mesmo `RecordingEngine.FollowDevices` quando a
Detecção vê o app de reunião tocando em outra saída (o usuário escolhe o headset no Teams), só com
`Audio.FollowAppOutput` ligado (senão o `AppOutput` do engine dá null, e uma saída null nunca é seguida). Ignorado quando
`Audio.SystemDevice` fixa uma saída ou quando não há faixa de loopback. Daí em diante, o loopback segue o **app**, e
não o padrão do Windows (`_systemFollowsDefault = false`).

### Seguindo o dispositivo padrão

```csharp
private void WatchDefaultDevices()
{
    try
    {
        _deviceEvents = new MMDeviceEnumerator();
        _deviceNotifications = _deviceEvents.CreateNotificationClient(useSynchronizationContext: false);
        _deviceNotifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
    }
    catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
    {
        Log.Warning($"Cannot follow default device changes: {ex.Message}");
        StopWatchingDefaultDevices();
    }
}
```

O NAudio registra um `IMMNotificationClient` no Windows. O Windows então o chama (numa das **suas próprias** threads
de áudio, daí o `useSynchronizationContext: false`) sempre que um dispositivo padrão muda. Uma falha aqui não é
fatal: a gravação continua, só não vai acompanhar as mudanças.

```csharp
private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
{
    CaptureTrack? track = null;
    lock (_gate)
    {
        if (!IsRecording) return;

        // The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
        if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
        {
            track = _system;
        }
        else if (e.Flow == DataFlow.Capture && e.Role == Role.Communications && _micFollowsDefault)
        {
            track = _mic;
        }
    }

    if (track is null || string.IsNullOrEmpty(e.DeviceId) || string.Equals(track.DeviceId, e.DeviceId, StringComparison.OrdinalIgnoreCase))
    {
        return;
    }

    _ = Task.Run(() => track.SwitchTo(null));
}
```

- O Windows dispara um evento **por papel** (console, multimídia, comunicações). Só importa o papel que o Earshot usa para
  aquela direção; os outros são ignorados, então uma mudança move a faixa uma vez só.
- O lock é mantido só para ler os campos. A troca roda numa tarefa: o comentário XML de `WatchDefaultDevices`
  diz que este callback roda "on an audio worker thread: never block it".
- `SwitchTo(null)` significa "troque para o que for o padrão agora" (relendo-o em vez de confiar em
  `e.DeviceId`).

Por que isso existe, segundo o commit `0d850aa` (04/12/2026): *"The loopback stayed on the old output when Windows switched
the default (e.g. a Bluetooth headset connected while the speakers were still present), so the rest of the
meeting had no 'Others' audio."* O commit foi testado de verdade trocando as saídas no meio da gravação. É ainda assim
que o loopback muda de dispositivo por padrão. Com `Audio.FollowAppOutput` ligado, o loopback começa na saída do app de
reunião quando a Detecção a conhece, e seguir o padrão só importa enquanto a saída do app é desconhecida (e não há
`Audio.SystemDevice` definido).

## CaptureTrack (aninhada no DualTrackRecorder)

`private sealed class CaptureTrack(TrackKind kind, string path, string? deviceSelector, bool loopback, Func<TimeSpan> clock)`

Uma faixa: uma captura de dispositivo (`WasapiCapture` ou `WasapiLoopbackCapture`) alimentando um `TrackWriter`. O objeto de
captura pode ser **substituído** muitas vezes durante uma reunião (troca de dispositivo, reinício depois de uma queda); o escritor e o
arquivo dele continuam os mesmos durante a reunião inteira.

| Membro | Significado |
|---|---|
| `MaxRestarts = 20`, `StableCapture = 1 min` | O orçamento de reinícios (veja [RestartBudget](#restartbudget)). |
| `_sync` (`Lock`) | Protege `_capture`, `_writer`, `DeviceId`, `deviceSelector`. |
| `_capture` | A captura atual do NAudio, ou null durante um reinício. |
| `_writer` | O `TrackWriter`, criado no primeiro início bem-sucedido. |
| `_stopping` (`volatile bool`) | Definido por `Stop`/`Dispose`; todo caminho de reinício o verifica. |
| `Level` | O nível de pico do escritor. |
| `DeviceId` | Id do dispositivo sendo capturado, null durante um reinício. |

### `StartCapture()`

```csharp
// Not disposed here: the capture keeps using the device's audio client.
var device = AudioDevices.Find(deviceSelector, input: !loopback);
if (device is null && !string.IsNullOrWhiteSpace(deviceSelector))
{
    Log.Warning($"{(loopback ? "Output" : "Microphone")} '{deviceSelector}' not found (unplugged, disabled or renamed): using the Windows default.");
    device = AudioDevices.Find(null, input: !loopback);
}

if (device is null)
{
    throw new InvalidOperationException(loopback ? "No audio output device found for loopback capture." : "No microphone found.");
}
```

Um dispositivo escolhido que não está presente **não é um erro**: o padrão é usado e o log diz isso (commit `6894840`,
"Microphone: say so when the chosen one is missing"). Repare que o loopback é capturado de um dispositivo de **renderização**
(`input: !loopback` → `false`): o que se captura em loopback é uma *saída*.

```csharp
#pragma warning disable CS0618
_capture = loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100);
#pragma warning restore CS0618
```

- `WasapiCapture(device, useEventSync: true, 100)`: captura em modo compartilhado, **orientada a eventos** (o Windows sinaliza um
  evento quando há dados prontos, em vez de o NAudio ficar consultando), com um buffer de 100 ms. Modo compartilhado significa que o app de reunião
  e o Earshot leem o mesmo microfone ao mesmo tempo, sem conflito.
- `WasapiLoopbackCapture(device)`: captura em modo compartilhado do que o dispositivo de renderização toca.
- O `#pragma` silencia o aviso CS0618 (obsoleto). O comentário no código: *"NAudio 3 marks the event-based
  capture classes obsolete in favour of WasapiRecorder; they remain supported and battle-tested. Migrating is
  tracked as a future improvement."*

```csharp
if (_writer is null)
{
    _writer = new TrackWriter(path, _capture.WaveFormat, clock);
}
else
{
    _writer.ChangeInputFormat(_capture.WaveFormat);
}
```

O primeiro início cria o arquivo. Um início posterior (dispositivo novo) mantém o arquivo e só avisa o escritor de que o
**formato de entrada** mudou: o dispositivo novo pode rodar a 44,1 kHz mono, enquanto o antigo rodava a 48 kHz estéreo.

```csharp
_capture.DataAvailable += OnData;
_capture.RecordingStopped += OnStopped;
_capture.StartRecording();
_restarts.Started(clock());
DeviceId = device.ID;
Log.Info($"Capturing {kind} from '{device.FriendlyName}' ({_capture.WaveFormat.SampleRate} Hz, {_capture.WaveFormat.Channels} ch).");
```

`StartRecording` faz o NAudio iniciar a sua thread de captura. Daí em diante, `OnData` é chamado nessa thread com
cada buffer. A linha de log mostra o formato real do dispositivo, útil no suporte.

### `OnData`, `OnStopped`, `HandleStopped`

```csharp
private void OnData(object? sender, WaveInEventArgs e)
{
    // A capture being replaced may still deliver a buffer in its old format: drop it.
    if (ReferenceEquals(sender, _capture))
    {
        _writer?.Write(e.BufferSpan);
    }
}

// Raised on the capture's own thread: handle it elsewhere, since disposing a capture waits for that thread.
private void OnStopped(object? sender, StoppedEventArgs e) => _ = Task.Run(() => HandleStopped(sender, e));
```

Dois pontos sutis:

- `ReferenceEquals(sender, _capture)`: durante uma troca, a captura antiga pode entregar um último buffer **no formato
  antigo** depois que o escritor já foi avisado do novo. Interpretar bytes float estéreo de 48 kHz como int16 mono de 16 kHz
  escreveria ruído. Por isso os buffers de qualquer captura que não seja mais a atual são descartados.
- `OnStopped` **não** trata a parada na thread da captura. Tratá-la significa descartar a captura, e
  descartar uma captura espera a thread dela terminar — justamente a thread em que estaríamos. Isso é um deadlock. Então ele
  pula para uma tarefa do thread pool.

```csharp
private void HandleStopped(object? sender, StoppedEventArgs e)
{
    lock (_sync)
    {
        if (_stopping || !ReferenceEquals(sender, _capture))
        {
            return; // stopping, or a capture already replaced by a device switch
        }

        // Device lost (unplugged / default changed): restart on whatever is available now.
        Log.Warning($"{kind} capture stopped unexpectedly: {e.Exception?.Message ?? "no error"}. Restarting.");
        DisposeCapture();
        ScheduleRestart();
    }
}
```

Uma captura para "inesperadamente" quando o dispositivo dela desaparece (headset desconectado) ou é invalidado. Uma parada que nós
pedimos (`_stopping`), ou de uma captura que já substituímos, é ignorada.

### `ScheduleRestart()`

```csharp
if (!_restarts.TryTake(clock()))
{
    Log.Error($"{kind} capture gave up after {MaxRestarts} restarts in a row.");
    return;
}

_ = Task.Run(async () =>
{
    await Task.Delay(TimeSpan.FromSeconds(1));
    try
    {
        lock (_sync)
        {
            if (_stopping || _capture is not null) return;
            StartCapture();
        }
    }
    catch (Exception ex)
    {
        DisposeCapture();
        Log.Error($"Could not restart {kind} capture.", ex);
    }
});
```

- Primeiro, o orçamento: um dispositivo que cai várias e várias vezes é abandonado depois de 20 reinícios seguidos.
- Depois, espera um segundo (o Windows precisa de um momento para assentar o novo padrão depois de uma desconexão) e começa de novo com
  o mesmo `deviceSelector`: se ele era um id que não existe mais, o `StartCapture` cai para o padrão.
- `_capture is not null` significa que outra pessoa (uma troca de dispositivo) já iniciou uma captura nesse meio-tempo.
- Enquanto a faixa não tem captura, o arquivo simplesmente não cresce; o próximo `Write` preenche o buraco com silêncio
  (veja [TrackWriter](#trackwriter)), então a faixa continua alinhada.

> ⚠️ **Atenção.** Se o `StartCapture` lançar exceção dentro dessa tarefa (nenhum dispositivo disponível ainda um segundo depois da
> desconexão), o erro é registrado e **nenhum outro reinício é agendado**. A faixa então fica sem captura
> até que alguma outra coisa chame `SwitchTo` (uma troca do dispositivo padrão, para uma faixa que segue o padrão, ou
> o app de reunião passando para outro dispositivo). Veja [E se...?](#e-se).

### `SwitchTo(selector)`

```csharp
lock (_sync)
{
    if (_stopping) return;

    // Windows raises the change more than once (one per role, sometimes twice): switch once.
    using (var target = AudioDevices.Find(selector, input: !loopback))
    {
        if (_capture is not null && target is not null && string.Equals(target.ID, DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
    }

    deviceSelector = selector;
    DisposeCapture();
    try
    {
        StartCapture();
    }
    catch (Exception ex)
    {
        DisposeCapture();
        Log.Error($"Could not move {kind} capture to the new device.", ex);
        ScheduleRestart();
    }
}
```

O primeiro bloco torna a troca **idempotente**: se já estamos capturando o dispositivo de destino, não faz nada. Depois o
seletor é substituído (para que os reinícios futuros usem o dispositivo novo), a captura antiga é descartada e uma nova é iniciada.
O arquivo e o relógio da faixa não mudam, então uma troca deixa "at most a short silence" (o comentário XML).

### `Stop()`, `PadToClock()`, `DisposeCapture()`, `Dispose()`

| Método | O que faz |
|---|---|
| `Stop()` | Define `_stopping`, chama `_capture.StopRecording()` (capturando `InvalidOperationException`/`COMException`, registradas como aviso) e depois `_writer.PadToClock()`, para que o arquivo chegue ao horário atual do relógio. |
| `PadToClock()` | Repassa ao escritor (o timer de 2 segundos o chama para a faixa de loopback). |
| `DisposeCapture()` | Desliga `OnData`/`OnStopped`, define `_capture` e `DeviceId` como null **antes** de descartar e depois descarta a captura. Desligar primeiro garante que nenhum evento da captura moribunda chegue até nós. |
| `Dispose()` | Define `_stopping`, descarta a captura e o escritor (que finaliza o cabeçalho WAV). |

### Threads e locks numa figura só

```mermaid
flowchart LR
    E["laço do engine<br/>Start / Stop / SwitchMicrophone / SwitchOutput"] -->|"_gate"| R[DualTrackRecorder]
    N["thread de áudio do Windows<br/>DefaultDeviceChanged"] -->|"_gate (só leitura)"| R
    R -->|"Task.Run"| S["CaptureTrack.SwitchTo<br/>(_sync)"]
    C["thread de captura do NAudio<br/>DataAvailable"] --> W["TrackWriter.Write<br/>(_gate do escritor)"]
    C -->|"RecordingStopped → Task.Run"| H["HandleStopped (_sync)"]
    T["thread do timer (2 s)"] --> P["TrackWriter.PadToClock<br/>(_gate do escritor)"]
    H --> SR["ScheduleRestart → Task.Run<br/>depois de 1 s (_sync)"]
```

As regras que mantêm isso livre de deadlock: os callbacks do Windows nunca bloqueiam (eles passam a vez para `Task.Run`); o
`OnData` da thread de captura nunca adquire `_sync`, só o lock próprio do escritor, então descartar uma captura sob `_sync` pode esperar
por essa thread com segurança; o `_gate` do gravador nunca fica retido enquanto uma troca roda.

## RestartBudget

[`RestartBudget.cs`](../../../../src/Earshot.Core/Audio/RestartBudget.cs) — 27 linhas, `internal`, criado por cada
`CaptureTrack` como `new RestartBudget(20, TimeSpan.FromMinutes(1))`.

```csharp
internal sealed class RestartBudget(int max, TimeSpan stableAfter)
{
    private int _used;
    private TimeSpan? _startedAt;

    public void Started(TimeSpan now) => _startedAt = now;

    public bool TryTake(TimeSpan now)
    {
        if (_startedAt is { } started && now - started >= stableAfter)
        {
            _used = 0;
        }

        _startedAt = null;
        return _used++ < max;
    }
}
```

- `Started(now)` é chamado depois de todo `StartCapture` bem-sucedido, com o relógio do gravador.
- `TryTake(now)` é chamado quando a captura parou e queremos reiniciar. Se a captura que acabou de parar
  estava rodando havia pelo menos `stableAfter` (1 minuto), a contagem volta a zero: essa queda está "bem distante"
  da anterior.
- `_startedAt = null` significa "nenhuma captura rodando". Se um reinício falhar e `TryTake` for chamado de novo sem um
  `Started` no meio, essa tentativa conta como mais uma **seguida**.
- `_used++ < max`: os 20 primeiros reinícios seguidos são permitidos, o 21º é recusado.

Por quê, segundo o commit `6809ce5` (05/12/2026): *"the 20-restart limit counts drops in a row, so a long meeting with
many separate device drops keeps its capture. A capture that ran for a minute since its last start begins a new
count; one that keeps dropping right away is still given up."* Antes, um limite fixo de 20 por reunião podia parar
a captura de uma reunião de 3 horas com um headset Bluetooth instável.

## SampleConverter

[`SampleConverter.cs`](../../../../src/Earshot.Core/Audio/SampleConverter.cs) — estática. Transforma os bytes brutos que uma
captura entrega em **amostras float mono** entre −1 e 1. Veja
[Amostragem e PCM](../08-concepts/sampling-and-pcm.md) para os formatos.

```csharp
private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

public static bool IsFloat(WaveFormat format) =>
    format.Encoding == WaveFormatEncoding.IeeeFloat ||
    (format is WaveFormatExtensible extensible && extensible.SubFormat == IeeeFloatSubFormat);
```

O Windows normalmente descreve um formato de modo compartilhado como `WAVE_FORMAT_EXTENSIBLE`: o campo de "codificação" diz só
"extensible" e o tipo real é um GUID em `SubFormat`. `00000003-...` é o GUID do float IEEE (3 é o antigo
código `WAVE_FORMAT_IEEE_FLOAT`). Olhar só o `Encoding` trataria dados float como inteiros.

```csharp
public static int ToMono(ReadOnlySpan<byte> data, WaveFormat format, Span<float> output)
{
    var channels = Math.Max(1, format.Channels);
    var bytesPerSample = format.BitsPerSample / 8;
    var frameSize = bytesPerSample * channels;
    if (bytesPerSample == 0 || frameSize == 0) return 0;

    var frames = Math.Min(data.Length / frameSize, output.Length);
    var isFloat = IsFloat(format);

    for (var frame = 0; frame < frames; frame++)
    {
        var sum = 0f;
        var offset = frame * frameSize;
        for (var channel = 0; channel < channels; channel++)
        {
            sum += ReadSample(data.Slice(offset + (channel * bytesPerSample), bytesPerSample), bytesPerSample, isFloat);
        }

        output[frame] = sum / channels;
    }

    return frames;
}
```

- Um **frame** é uma amostra de cada canal no mesmo instante (em estéreo: esquerdo, direito). O áudio é
  **intercalado**: E D E D E D...
- O downmix é a **média** dos canais (`sum / channels`), e não a soma: dois canais em escala cheia
  somariam 2.0, fora do intervalo −1..1.
- Um frame parcial no fim (menos bytes que um frame) é ignorado.

```csharp
private static float ReadSample(ReadOnlySpan<byte> bytes, int bytesPerSample, bool isFloat) => bytesPerSample switch
{
    4 when isFloat => BinaryPrimitives.ReadSingleLittleEndian(bytes),
    8 when isFloat => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
    2 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
    3 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
    4 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
    1 => (bytes[0] - 128) / 128f,
    _ => 0f,
};
```

| Bytes | Formato | Conversão |
|---|---|---|
| 4 + float | float IEEE de 32 bits (o formato usual do modo compartilhado) | já está em −1..1 |
| 8 + float | float de 64 bits | convertido para float |
| 2 | inteiro com sinal de 16 bits (−32768..32767) | ÷ 32768 |
| 3 | inteiro com sinal de 24 bits | os três bytes são colocados nos três bytes **mais altos** de um `int` (`<< 8`, `<< 16`, `<< 24`), o que mantém o bit de sinal no lugar, depois ÷ 2³¹ |
| 4 | inteiro com sinal de 32 bits | ÷ 2³¹ |
| 1 | 8 bits **sem sinal** (0..255, 128 = silêncio) | (b − 128) ÷ 128 |

> 💡 **Por dentro do truque dos 24 bits.** Uma amostra de 24 bits `0x400000` (meia escala) chega como os bytes `00 00 40` (little-endian).
> Deslocá-los para dentro de um `int` como `0x40000000` dá 1.073.741.824; ÷ 2.147.483.648 = 0,5. Uma amostra negativa como
> `0xC00000` vira `0xC0000000`, que como `int` é negativo: nenhum código de extensão de sinal é necessário. O teste
> `Converts_pcm16_and_pcm24` verifica exatamente esse valor.

`FrameCount(byteCount, format)` é o número de frames inteiros num buffer, usado pelo `TrackWriter` para dimensionar o seu
array de rascunho.

## TrackWriter

[`TrackWriter.cs`](../../../../src/Earshot.Core/Audio/TrackWriter.cs) — public, sealed. Grava **uma** faixa como
WAV PCM de 16 kHz mono 16 bits enquanto os buffers chegam, e a mantém alinhada ao relógio compartilhado. Criado por
`CaptureTrack.StartCapture` (e pelos testes).

### Constantes e estado

```csharp
public const int SampleRate = 16000;

private static readonly WaveFormat OutputFormat = new(SampleRate, 16, 1);
private static readonly TimeSpan GapTolerance = TimeSpan.FromMilliseconds(300);
private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);
```

`TrackWriter.SampleRate` é **a** constante de 16 kHz do Earshot: `WavFile`, `PcmTrackReader.OpenWhisperTrack` e
os conversores se referem a ela.

| Campo | Significado |
|---|---|
| `_gate` | Lock: `Write` roda na thread de captura, `PadToClock` na thread do timer, `ChangeInputFormat` numa tarefa de troca. |
| `_clock` | O relógio compartilhado do gravador. |
| `_writer` (`WaveFileWriter`) | O escritor de WAV do NAudio, aberto em `path` com `OutputFormat`. |
| `_inputFormat`, `_queue`, `_resampled` | O pipeline de conversão para o formato de entrada atual (veja abaixo). |
| `_mono` | Array de rascunho de floats mono, aumentado quando chega um buffer maior. |
| `_resampleBuffer` (16.000 floats), `_pcmBuffer` (32.000 bytes) | Um segundo de amostras / bytes de saída, reaproveitado. |
| `_lastFlush` | Horário do relógio da última atualização do cabeçalho. |
| `SamplesWritten` | Amostras de saída no arquivo até agora; `Duration` = `SamplesWritten / 16000`. |
| `Level` | Pico (0..1) do último buffer, para os medidores. |

### O pipeline

```csharp
private static (WaveFormat, SampleQueue, ISampleProvider) CreatePipeline(WaveFormat inputFormat)
{
    var queue = new SampleQueue(WaveFormat.CreateIeeeFloatWaveFormat(inputFormat.SampleRate, 1));
    ISampleProvider resampled = inputFormat.SampleRate == SampleRate ? queue : new WdlResamplingSampleProvider(queue, SampleRate);
    return (inputFormat, queue, resampled);
}
```

```mermaid
flowchart LR
    B["bytes da captura<br/>(ex.: 48 kHz, 2 canais, float32)"] -->|SampleConverter.ToMono| M["floats mono<br/>48 kHz"]
    M -->|Enqueue| Q[SampleQueue]
    Q -->|Read| R["WdlResamplingSampleProvider<br/>→ 16 kHz"]
    R -->|WritePcm ×32767| F["me.wav / others.wav<br/>16 kHz mono int16"]
```

Os reamostradores do NAudio são componentes de **puxar** (`ISampleProvider.Read`: "me dê N amostras"), mas uma captura
**empurra** buffers. O `SampleQueue` faz a ponte entre os dois: o escritor empurra amostras mono para dentro dele, e o reamostrador
puxa delas. `WdlResamplingSampleProvider` é o port do NAudio do reamostrador WDL (da biblioteca WDL da Cockos), um
reamostrador totalmente gerenciado com filtro anti-aliasing (veja [Áudio digital](../02-fundamentals/01-digital-audio.md#8-reamostragem)).
Quando o dispositivo já roda a 16 kHz, o reamostrador é pulado.

### `Write(data)` linha por linha

```csharp
lock (_gate)
{
    if (_disposed) return;

    var frames = SampleConverter.FrameCount(data.Length, _inputFormat);
    if (frames == 0) return;

    if (_mono.Length < frames)
    {
        _mono = new float[frames];
    }

    var count = SampleConverter.ToMono(data, _inputFormat, _mono);
```

Converte o buffer para floats mono na taxa **do dispositivo**.

```csharp
    var peak = 0f;
    for (var i = 0; i < count; i++)
    {
        peak = Math.Max(peak, Math.Abs(_mono[i]));
    }

    Level = peak;
```

O medidor de nível é o **pico** (a maior amostra em valor absoluto) do buffer — barato, e bom o bastante para mostrar "o
microfone está ouvindo alguma coisa". (Pico versus RMS: [RMS e decibéis](../08-concepts/rms-and-decibels.md).)

```csharp
    // Fill a gap (e.g. loopback was silent) before appending the new audio.
    var incoming = (long)Math.Round(count * (double)SampleRate / _inputFormat.SampleRate);
    var expected = (long)(_clock().TotalSeconds * SampleRate);
    var gap = expected - (SamplesWritten + incoming);
    if (gap > GapTolerance.TotalSeconds * SampleRate)
    {
        WriteSilence(gap);
    }
```

**Esta é a regra de alinhamento**, o coração do módulo:

- `incoming`: quantas amostras de 16 kHz este buffer vai virar (por exemplo, 4.800 amostras a 48 kHz → 1.600).
- `expected`: quantas amostras o arquivo *deveria* ter agora, segundo o relógio compartilhado.
- `gap`: quanto o arquivo ainda ficaria **atrás** do relógio depois de acrescentar este buffer.
- Se a lacuna for maior que 300 ms (4.800 amostras), zeros são escritos **antes** do buffer. O buffer chegou
  "agora", então o áudio dele pertence ao fim da linha do tempo, e não logo depois do buffer anterior.

Um exemplo resolvido (números *ilustrativos*): o loopback entregou o seu último buffer no segundo 10,0 e depois nada
por 5 segundos. Em 15,1 s chega um buffer de 100 ms. `expected` = 15,1 × 16.000 = 241.600; `SamplesWritten` =
160.000 (10 s); `incoming` = 1.600. Lacuna = 241.600 − 161.600 = 80.000 amostras = 5 s → 5 s de silêncio são escritos,
e depois o buffer. O teste `Fills_gaps_with_silence_to_stay_aligned_with_the_clock` verifica esse cenário.

Por que 300 ms de tolerância e não zero? Os buffers de captura chegam em rajadas (a cada ~10 ms na captura orientada a eventos,
com alguma variação, *ilustrativo*), e o reamostrador guarda algumas amostras dentro do seu filtro. Corrigir toda diferença
minúscula espalharia silêncios curtos no meio da fala contínua. 300 ms ignoram a variação, mas corrigem as lacunas reais.

```csharp
    _queue.Enqueue(_mono.AsSpan(0, count));
    Drain();
    FlushPeriodically();
}
```

Empurra as amostras, puxa tudo o que o reamostrador consegue dar e grava, e talvez atualize o cabeçalho.

### `Drain`, `WritePcm`, `WriteSilence`

```csharp
private void Drain()
{
    int read;
    while ((read = _resampled.Read(_resampleBuffer)) > 0)
    {
        WritePcm(_resampleBuffer.AsSpan(0, read));
    }
}

private void WritePcm(ReadOnlySpan<float> samples)
{
    var bytes = 0;
    foreach (var sample in samples)
    {
        var value = (short)Math.Clamp(sample * 32767f, short.MinValue, short.MaxValue);
        _pcmBuffer[bytes++] = (byte)value;
        _pcmBuffer[bytes++] = (byte)(value >> 8);
    }

    _writer.Write(_pcmBuffer, 0, bytes);
    SamplesWritten += samples.Length;
}
```

Float → 16 bits: multiplica por 32767, **limita** (clamp) (um pico reamostrado pode passar um pouco de 1.0; sem o clamp, a
conversão daria a volta e produziria um estalo alto), converte e grava os dois bytes em **little-endian** (byte baixo primeiro,
como o WAV exige).

`WriteSilence(samples)` zera o `_pcmBuffer` e o grava em blocos de até 16.000 amostras (um segundo) até
completar a quantidade pedida. Quantidades negativas ou zero não fazem nada.

### `PadToClock()`

```csharp
lock (_gate)
{
    if (_disposed) return;

    Drain();
    var expected = (long)(_clock().TotalSeconds * SampleRate);
    WriteSilence(expected - SamplesWritten);
    FlushPeriodically();
}
```

Diferente do `Write`, não há tolerância: o arquivo é levado exatamente até o relógio. Chamado a cada 2 s para a faixa de
loopback e uma vez no `Stop` para as duas, e é assim que os dois arquivos terminam com o mesmo tamanho.

### `FlushPeriodically()` — segurança contra quedas

```csharp
var now = _clock();
if (now - _lastFlush >= FlushInterval)
{
    // Updates the RIFF header so the file stays valid if the process dies.
    _writer.Flush();
    _lastFlush = now;
}
```

Um cabeçalho WAV guarda dois tamanhos (o do arquivo inteiro e o dos dados de áudio) que só são conhecidos no fim. O
`WaveFileWriter` do NAudio escreve zeros neles no começo e os preenche no `Dispose`. **O `Flush()` dele também os reescreve
com os tamanhos atuais.** (Verificado com o NAudio 3.3.0, a versão que o Earshot usa: depois de um `Flush()` num escritor com 64
bytes de dados, os bytes 4–7 continham 100 e os bytes 40–43 continham 64.) Atualizar a cada 5 segundos dá duas garantias:

1. Se o Earshot for morto, o arquivo no disco diz que contém pelo menos tudo menos os últimos ~5 s. E
   o `WavFile.RepairHeader` recupera o resto a partir do tamanho do arquivo (veja abaixo).
2. Um leitor que abre o arquivo **enquanto ele está sendo gravado** (a transcrição ao vivo, por meio do `PcmTrackReader`)
   vê um cabeçalho que cobre tudo menos os últimos ~5 s.

Veja [Formato de arquivo WAV](../08-concepts/wav-file-format.md) para o layout do cabeçalho.

### `ChangeInputFormat(format)` e `Dispose()`

`ChangeInputFormat` esvazia o pipeline antigo (para que as amostras já enfileiradas sejam gravadas) e constrói um novo para o
novo formato. `Dispose` esvazia, descarta o `WaveFileWriter` (cabeçalho final) e define `_disposed`, depois do que todo
método retorna na hora.

### SampleQueue (aninhada)

```csharp
private sealed class SampleQueue(WaveFormat format) : ISampleProvider
{
    private float[] _buffer = new float[SampleRate * 4];
    private int _start;
    private int _count;
    // ...
    public void Enqueue(ReadOnlySpan<float> samples)
    {
        if (_start + _count + samples.Length > _buffer.Length)
        {
            // Compact, growing if needed.
            var size = Math.Max(_buffer.Length, (_count + samples.Length) * 2);
            var next = size == _buffer.Length ? _buffer : new float[size];
            Array.Copy(_buffer, _start, next, 0, _count);
            _buffer = next;
            _start = 0;
        }

        samples.CopyTo(_buffer.AsSpan(_start + _count));
        _count += samples.Length;
    }

    public int Read(Span<float> buffer)
    {
        var read = Math.Min(buffer.Length, _count);
        _buffer.AsSpan(_start, read).CopyTo(buffer);
        _start += read;
        _count -= read;
        if (_count == 0) _start = 0;
        return read;
    }
}
```

Uma FIFO mínima de floats: `_start` é onde começam os dados não lidos, `_count` é quanto há. Quando o fim do
array é alcançado, os dados não lidos são movidos para o início (compactados), e o array só dobra de tamanho se for realmente
pequeno demais. `Read` retorna menos amostras do que o pedido (até zero) quando a fila se esgota — para um
`ISampleProvider`, retornar 0 significa "nada mais por agora", o que encerra o laço do `Drain`. Capacidade inicial: 64.000
floats.

## WavFile

[`WavFile.cs`](../../../../src/Earshot.Core/Audio/WavFile.cs) — auxiliares estáticos que trabalham com arquivos inteiros. Contexto
sobre o formato: [Formato de arquivo WAV](../08-concepts/wav-file-format.md).

| Método | Chamado por | Finalidade |
|---|---|---|
| `RepairHeader(path)` | `SessionTranscriber` (antes de transcrever cada faixa, e no modo só gravação), `earshot recordings export` | Corrige os tamanhos no cabeçalho a partir do tamanho real do arquivo. Retorna true quando o tamanho dos dados mudou. |
| `Truncate(path, duration)` | `SessionTranscriber.CutTracks` (`SessionInfo.CutTo`: depois de uma suspensão ou, com `Trigger.CutAfterRelease`, de o microfone ser solto) | Corta o arquivo para a sua primeira `duration`. |
| `ConvertToWhisperFormat(input, output)` | `earshot transcribe`, `VoiceTeacher` | Qualquer arquivo de áudio → WAV de 16 kHz mono 16 bits. |
| `WriteClip(input, output, from, to)` | `earshot transcribe --from --to` | Copia um intervalo de tempo de um WAV PCM; retorna o início real. |
| `IsWhisperFormat(path)` | `earshot transcribe` | O arquivo já é PCM de 16 kHz mono 16 bits? |

### `RepairHeader(path)`

```csharp
using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
if (!TryReadRiffHeader(stream)) return false;

foreach (var chunk in ReadChunks(stream))
{
    if (chunk.Id == "data")
    {
        var actualData = stream.Length - chunk.Body;
        actualData -= actualData % 2; // whole 16-bit samples
        var actualRiff = stream.Length - 8;
        var changed = chunk.Size != actualData;

        Span<byte> value = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualData, uint.MaxValue));
        stream.Position = chunk.Start + 4;
        stream.Write(value);

        stream.Position = 4;
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)Math.Min(actualRiff, uint.MaxValue));
        stream.Write(value);
        return changed;
    }
}

return false;
```

- `FileShare.None`: ninguém mais pode mexer no arquivo enquanto o cabeçalho dele é reescrito.
- Supõe-se que o chunk `data` seja o **último** chunk (verdade para as faixas do Earshot): tudo do corpo dele até o
  fim do arquivo é áudio.
- `actualData % 2`: uma queda pode deixar meia amostra no fim; o tamanho é arredondado para baixo até amostras inteiras de 16 bits
  (teste `Repair_counts_whole_samples_only`).
- Os dois tamanhos são gravados: o tamanho de `data` em `chunk.Start + 4`, o tamanho RIFF (tamanho do arquivo − 8) no deslocamento 4.
- Os tamanhos são limitados a `uint.MaxValue` (um WAV não consegue descrever mais que 4 GiB; a 115 MB/hora, uma faixa precisaria
  de cerca de 37 horas para chegar lá).

### `Truncate(path, duration)` e `NewLength`

```csharp
using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    if (!TryReadRiffHeader(stream) || NewLength(stream, duration) is not { } newLength)
    {
        return false;
    }

    stream.SetLength(newLength);
}

RepairHeader(path);
return true;
```

`NewLength` percorre os chunks: lê `byteRate` e `blockAlign` do chunk `fmt `, e então, no chunk `data`,
calcula `keep = duration × byteRate`, arredondado para baixo até um bloco inteiro (`keep -= keep % blockAlign`). Ele
retorna null — "não faça nada" — quando o arquivo já é mais curto, quando o chunk `fmt ` não veio antes de `data`,
ou quando não há chunk `data`. Então `SetLength` corta o arquivo e `RepairHeader` corrige os dois tamanhos.

Por que existe: commit `d6fa32d` (04/12/2026), *"End the meeting where a sleep or hibernation began instead of
padding it with silence"*. Enquanto o computador estava suspenso, o `Stopwatch` continuava correndo, então, ao acordar, as faixas eram
preenchidas com a pausa inteira em silêncio. Agora o engine percebe a lacuna e corta esse silêncio com `Truncate`
(veja [Pipeline](core-pipeline.md)).

### `TryReadRiffHeader`, `ReadChunks`, `RiffChunk`

```csharp
private static bool TryReadRiffHeader(FileStream stream)
{
    if (stream.Length < 44) return false;

    Span<byte> header = stackalloc byte[12];
    stream.ReadExactly(header);
    return header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8);
}

private static IEnumerable<RiffChunk> ReadChunks(FileStream stream)
{
    var header = new byte[8];
    while (stream.Position + 8 <= stream.Length)
    {
        var start = stream.Position;
        stream.ReadExactly(header);
        var chunk = new RiffChunk(Encoding.ASCII.GetString(header, 0, 4), start, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
        yield return chunk;
        stream.Position = chunk.Start + 8 + chunk.Size + (chunk.Size % 2);
    }
}

private readonly record struct RiffChunk(string Id, long Start, uint Size)
{
    public long Body => Start + 8;
}
```

- Um arquivo mais curto que o cabeçalho canônico de 44 bytes, ou que não diz `RIFF....WAVE`, é deixado como está (o teste
  `Files_they_cannot_read_are_left_as_they_are` inclui um arquivo AVI, que também é RIFF).
- `ReadChunks` é um **iterador** (`yield return`): entrega cada chunk a quem chamou com o stream posicionado
  no corpo do chunk, para que quem chamou possa lê-lo (como o `NewLength` lê o corpo de `fmt `). Quando quem chamou pede
  o próximo chunk, ele pula o corpo **e o byte de preenchimento** de um chunk de tamanho ímpar (o RIFF alinha os chunks a 2 bytes;
  teste `Repair_and_truncate_skip_other_chunks_with_their_padding`).
- `"RIFF"u8` é um literal de string UTF-8 do C# 11: um `ReadOnlySpan<byte>` sem alocação.

Os três métodos foram unificados pelo commit `c0fd801` ("one reading of the RIFF header and chunks for repairing and
cutting a WAV").

### `ConvertToWhisperFormat(input, output)`

```csharp
using WaveStream reader = Path.GetExtension(input).Equals(".wav", StringComparison.OrdinalIgnoreCase)
    ? new WaveFileReader(input)
    : new MediaFoundationReader(input);
ISampleProvider samples = new MonoMixProvider(reader.ToSampleProvider());
if (samples.WaveFormat.SampleRate != TrackWriter.SampleRate)
{
    samples = new WdlResamplingSampleProvider(samples, TrackWriter.SampleRate);
}

WaveFileWriter.CreateWaveFile16(output, samples);
```

Arquivos WAV são lidos diretamente; qualquer outra coisa (mp3, m4a, ...) passa pelo **Media Foundation**, o framework
de mídia do Windows, que tem os decodificadores. Depois: para amostras float, para mono (`MonoMixProvider`, abaixo), reamostragem para 16 kHz
se necessário, e gravação como PCM de 16 bits.

`MonoMixProvider` (aninhada, privada) é a versão "de puxar" do `SampleConverter.ToMono`: ela lê
`buffer.Length × channels` floats intercalados da sua fonte e retorna a média deles por frame.

### `WriteClip(input, output, from, to)`

```csharp
using var reader = new WaveFileReader(input);
var format = reader.WaveFormat;
long Offset(TimeSpan time) =>
    Math.Clamp((long)(Math.Max(0, time.TotalSeconds) * format.AverageBytesPerSecond) / format.BlockAlign * format.BlockAlign, 0, reader.Length);

var start = Offset(from);
var end = Math.Max(start, to is { } t ? Offset(t) : reader.Length);
// ... copies [start, end) in 64 KB blocks into a new WaveFileWriter ...
return TimeSpan.FromSeconds((double)start / format.AverageBytesPerSecond);
```

Os tempos viram deslocamentos em bytes alinhados a um bloco inteiro (um frame), limitados ao arquivo. Ele retorna onde o trecho
**realmente** começa, para que `earshot transcribe --from 12:20` possa imprimir timestamps no relógio da reunião.

### `IsWhisperFormat(path)`

Verdadeiro quando o arquivo abre como WAV e é PCM, 16.000 Hz, 1 canal, 16 bits. Uma `FormatException` (não é um WAV)
dá false.

## PcmTrackReader

Também no `WavFile.cs`. Acesso aleatório a um WAV **PCM mono de 16 bits** como amostras float. Usado por todo componente que
lê uma faixa: os trechos do Whisper, as janelas da diarização, as impressões de voz.

```csharp
internal static readonly TimeSpan LiveMargin = TimeSpan.FromSeconds(30);

public PcmTrackReader(string path)
{
    _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    try
    {
        _reader = new WaveFileReader(_stream);
    }
    catch
    {
        _stream.Dispose();
        throw;
    }

    var format = _reader.WaveFormat;
    if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels != 1)
    {
        _reader.Dispose();
        _stream.Dispose();
        throw new InvalidDataException($"'{Path.GetFileName(path)}' must be 16-bit mono PCM.");
    }

    SampleRate = format.SampleRate;
    SampleCount = _reader.Length / 2;
}
```

- `FileShare.ReadWrite | FileShare.Delete`: o arquivo pode **ainda estar sendo gravado** pelo `TrackWriter` (transcrição
  ao vivo), e pode ser apagado (uma reunião descartada) enquanto está aberto. Sem `ReadWrite`, abrir um arquivo em que outro
  handle está escrevendo falha com uma violação de compartilhamento.
- `SampleCount` vem do tamanho dos dados no cabeçalho. Para uma faixa ao vivo, é o que a última atualização cobriu (até
  5 s atrasado).
- `LiveMargin` (30 s): enquanto uma reunião é gravada, a transcrição e a diarização deixam os últimos 30 segundos
  em paz — "it is still being written, and speech that goes on may lengthen what ends there" (o comentário XML).
  O valor ganhou nome uma vez só no commit `37bc899`.

| Membro | O que faz |
|---|---|
| `OpenWhisperTrack(path)` | Abre e verifica se a taxa é `TrackWriter.SampleRate` (16 kHz), ou lança `InvalidDataException("Expected 16000 Hz audio.")`. Unificado pelo commit `2b6af4f`. |
| `Read(TimeSpan start, TimeSpan length)` | Converte os dois para contagens de amostras (arredondadas **para baixo**) e chama a outra sobrecarga. |
| `Read(long startSample, int count)` | Limita à faixa, lê os bytes (em laço até terminar ou chegar ao fim do arquivo), converte cada int16 para float (÷ 32768). |
| `Duration`, `SampleRate`, `SampleCount` | Como lidos do cabeçalho. |

## MeetingAudioExporter

[`MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) — estática. Salva o
áudio da reunião **ao lado da transcrição**, com o mesmo nome: `0902-teams.md` ganha `0902-teams.mp3` (os dois lados
mixados), `0902-teams.me.mp3` e `0902-teams.others.mp3`, conforme pede `Output.TranscriptAudio`. Introduzida pelo commit
`18d918e` (03/12/2026). Contexto sobre o formato: [MP3 e compressão de áudio](../08-concepts/mp3-and-audio-compression.md).

```csharp
/// <summary>The Windows MP3 encoder takes 32, 44.1 or 48 kHz; 32 kHz is plenty for 16 kHz speech.</summary>
private const int Mp3SampleRate = 32000;

/// <summary>48 kbps mono: clear speech at about 21 MB per hour.</summary>
private const int Mp3BitRate = 48000;

private static readonly string[] Extensions = [".mp3", ".wav"];
```

### `Export(session, basePath, kinds, format)`

```csharp
var written = new List<string>();
foreach (var kind in kinds.Distinct(StringComparer.OrdinalIgnoreCase))
{
    var tracks = Tracks(session, kind);
    if (tracks.Count == 0) continue;

    try
    {
        written.Add(Write(tracks, basePath + Suffix(kind), format));
    }
    catch (Exception ex)
    {
        Log.Error($"Session {session.Id}: could not save the {kind.ToLowerInvariant()} audio next to the transcript.", ex);
        Log.Exception("Saving the audio next to the transcript failed.", ex);
    }
}

return written;
```

A regra no comentário XML: *"a failure is logged without throwing: the transcript must never be lost because
of its audio."* `basePath` é o caminho da transcrição sem extensão. Chamado pelo `TranscriptWriter.Write` (por meio de um
callback de `SessionTranscriber.WriteTranscript`), pelo `SaveRecordingOnly` (modo só gravação, nome base
`meeting` na pasta da sessão) e pelo `earshot recordings export`.

| Auxiliar | O que faz |
|---|---|
| `Suffix(kind)` | `"Me"` → `.me`, `"Others"` → `.others`, qualquer outra coisa (`"Meeting"`) → sem sufixo. Sem diferenciar maiúsculas de minúsculas. |
| `Tracks(session, kind)` | `Me` → as faixas Me, `Others` → as faixas Others, `Meeting` → todas as faixas, tipo desconhecido → nenhuma. Só arquivos que existem (`others.wav` pode estar faltando). |
| `FilesOf(transcriptPath)` | Todo `<base>{"", .me, .others}{.mp3, .wav}` que existe. Usado pela retenção para apagá-los junto com a transcrição, e pelo `recordings export` para pular reuniões que já têm áudio. |

### `Write` e `EncodeMp3`

```csharp
if (format == AudioFileFormat.Mp3)
{
    var mp3 = pathWithoutExtension + ".mp3";
    try
    {
        EncodeMp3(tracks, mp3);
        return mp3;
    }
    catch (Exception ex)
    {
        // Windows "N" editions ship without Media Foundation: fall back to WAV.
        SafeFile.TryDelete(mp3);
        Log.Error($"MP3 encoding failed; saving {Path.GetFileName(pathWithoutExtension)} as WAV instead.", ex);
        Log.Exception("MP3 encoding failed.", ex);
    }
}

var wav = pathWithoutExtension + ".wav";
try
{
    using var mix = new Mix(tracks);
    WaveFileWriter.CreateWaveFile16(wav, mix.Provider);
    return wav;
}
catch
{
    SafeFile.TryDelete(wav); // a header-only file would pass for the audio
    throw;
}
```

```csharp
private static void EncodeMp3(IReadOnlyList<string> tracks, string path)
{
    MediaFoundationApi.Startup();
    using var mix = new Mix(tracks);
    var pcm = new WdlResamplingSampleProvider(mix.Provider, Mp3SampleRate).ToWaveProvider16();
    MediaFoundationEncoder.EncodeToMp3(pcm, path, Mp3BitRate);
}
```

- A codificação MP3 usa o **codificador MP3 do Windows** por meio do Media Foundation — nenhuma biblioteca de codificação é distribuída.
  As edições "N" do Windows não têm Media Foundation, a menos que o Media Feature Pack esteja instalado, então uma falha cai
  para WAV, e um MP3 escrito pela metade é apagado.
- A mixagem de 16 kHz é primeiro **reamostrada para cima, para 32 kHz**, porque as taxas do MPEG-1 Layer III do padrão MP3 (as que o
  codificador do Windows aceita, segundo o comentário do código) são 32, 44,1 e 48 kHz. Reamostrar para cima não acrescenta informação; só
  satisfaz o codificador.
- 48 kbps × 3.600 s ÷ 8 = 21,6 MB por hora. O teste `Mp3_audio_is_much_smaller_than_wav` verifica que um arquivo de 3 segundos
  fica entre 1 KB e 40 KB (o comentário diz ~18 KB; em WAV seriam 96 KB).
- Uma gravação de WAV que falha apaga o arquivo: um arquivo só com cabeçalho "would pass for the audio".

### Mix e Sum (aninhadas)

```csharp
private sealed class Mix : IDisposable
{
    private readonly List<WaveFileReader> _readers = [];

    public Mix(IReadOnlyList<string> tracks)
    {
        try
        {
            foreach (var track in tracks) _readers.Add(new WaveFileReader(track));

            var sources = _readers.Select(r => r.ToSampleProvider()).ToList();
            if (sources.Any(s => !s.WaveFormat.Equals(sources[0].WaveFormat)))
            {
                throw new InvalidDataException("The tracks have different formats.");
            }

            Provider = sources.Count == 1 ? sources[0] : new Sum(sources);
        }
        catch
        {
            Dispose();
            throw;
        }
    }
    // ...
}
```

O comentário XML diz a sacada principal: *"The tracks played together: they share the session's clock, so mixing
them is just adding them."* Nenhum alinhamento de tempo é necessário **porque** o `DualTrackRecorder` já alinhou os arquivos
amostra por amostra. O construtor descarta os leitores que já abriu se algo falhar (um padrão clássico
para construtores que adquirem vários recursos).

```csharp
private sealed class Sum(IReadOnlyList<ISampleProvider> sources) : ISampleProvider
{
    // ...
    public int Read(Span<float> buffer)
    {
        // ... grow _scratch ...
        buffer.Clear();
        var longest = 0;
        foreach (var source in sources)
        {
            var scratch = _scratch.AsSpan(0, buffer.Length);
            var read = 0;
            while (read < scratch.Length)
            {
                var count = source.Read(scratch[read..]);
                if (count == 0) break;
                read += count;
            }

            for (var i = 0; i < read; i++) buffer[i] += scratch[i];
            longest = Math.Max(longest, read);
        }

        return longest;
    }
}
```

Cada fonte é lida até o buffer encher ou até ela acabar, e então é somada à saída. Uma faixa que terminou antes
contribui com zeros, e a mixagem dura tanto quanto a faixa **mais longa** (teste `The_mix_lasts_as_long_as_the_longest_track`).

Por que não o `MixingSampleProvider` do NAudio? O comentário XML: *"it needs System.Numerics.Tensors, which the trimmed
executable does not carry."* O `earshot.exe` é publicado com **trimming** (o código não usado é removido, veja
[Publicação .NET](../02-fundamentals/06-dotnet-publishing.md)), e essa dependência não foi mantida.

> ⚠️ **Atenção.** `Sum` soma sem baixar o volume. Se você e outra pessoa falarem os dois em volume máximo
> no mesmo instante, a soma pode passar de 1.0 e a conversão para 16 bits a corta (clipping). Em níveis normais de fala, isso
> raramente acontece.

---

## ReplayRecording e ReplayTrack

[`ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs). Para experimentar o Earshot de ponta a
ponta sem uma chamada de verdade: uma reunião gravada toca de novo **como a reunião sendo gravada**, e assim o engine
real, a transcrição ao vivo, a detecção de tarefas, o ícone perto do relógio e o app rodam sobre ela. Só numa cópia de
teste do Earshot.

`ReplayTrack` (internal) copia um WAV gravado para outra pasta até um momento: `WriteUpTo(at)` lê da origem com o
`WaveFileReader` do NAudio e acrescenta blocos inteiros a um `WaveFileWriter`, depois faz o flush (para que um
`PcmTrackReader` veja o novo tamanho). `Level` é o pico do que acabou de ser escrito (só 16 bits), para os medidores.
O `TaskReplay` (`earshot tasks replay`) também o usa.

`ReplayRecording` é um `IMicUsageSource` e um `IMeetingTitleSource` (veja [Detecção](core-detection.md)), e cria o
gravador:

| Membro | O que faz |
|---|---|
| `FromEnvironment()` | Null, a menos que `EARSHOT_HOME` **e** `EARSHOT_REPLAY` (a pasta de uma reunião gravada) estejam definidas. Carrega o `session.json` dessa pasta (ou lança exceção); `EARSHOT_REPLAY_SPEED` (acima de 0, no máximo 20; padrão 1) e `EARSHOT_REPLAY_MINUTES` (toca só os primeiros minutos). |
| `GetActive()` | O app falso `meeting-replay` usa o microfone a partir de 3 s depois do início (`StartDelay`) até a reunião acabar de tocar. |
| `WindowTitles(app)`, `Title` | O título da reunião gravada (ou o seu id), como a janela do seu app. |
| `CreateRecorder()` | Um `Recorder` aninhado (`IAudioRecorder`): `Start(directory)` abre um `ReplayTrack` por faixa existente e as escreve a cada 500 ms até `Elapsed` (tempo de relógio × velocidade, no máximo a duração da reunião); `MicLevel` / `SystemLevel` são o `Level` das faixas; `Stop()` escreve até `Elapsed` mais uma vez e as fecha. |

O engine então vê uma reunião normal: ela começa, cresce, termina quando o app falso solta o microfone, e é
transcrita. O `RunCommand` só a usa numa cópia de teste, nunca na instalação real
([CLI: Program e comandos](cli-program-and-commands.md)).

## E se...?

| Situação | O que acontece | Onde |
|---|---|---|
| O computador não tem dispositivo de saída, ou o loopback não consegue começar | Aviso "System audio capture unavailable, recording the microphone only"; `others.wav` apagado; a reunião tem só a faixa *Me*. | `DualTrackRecorder.Start` |
| Não há microfone nenhum | `InvalidOperationException("No microphone found.")`; o engine registra "Could not start recording", apaga a sessão e tenta de novo a cada 30 s enquanto o app segura o microfone. | `CaptureTrack.StartCapture`, `RecordingEngine.StartSession` |
| `Audio.MicDevice` cita um dispositivo que não está conectado | Aviso "Microphone 'X' not found (unplugged, disabled or renamed): using the Windows default." A gravação continua no padrão. | `CaptureTrack.StartCapture` |
| Um headset USB é desconectado no meio da reunião | A captura dele dispara `RecordingStopped`; depois de 1 s a faixa reinicia no dispositivo que casa com o seu seletor, ou no padrão. O tempo sem captura vira silêncio no próximo buffer. | `HandleStopped`, `ScheduleRestart`, `TrackWriter.Write` |
| Um headset Bluetooth se conecta e o Windows o torna a saída padrão | A menos que `Audio.SystemDevice` esteja definido: `DefaultDeviceChanged` (render, multimídia) → o loopback passa para ele. Com `Audio.FollowAppOutput` ligado, só enquanto a saída do app de reunião é desconhecida; quando ela é conhecida, o loopback segue o app em vez disso. | `OnDefaultDeviceChanged` |
| O app de reunião troca para outro microfone | A Detecção vê o novo id de dispositivo → o engine chama `SwitchMicrophone` → a faixa *Me* muda de dispositivo. | `RecordingEngine.FollowDevices`, `SwitchMicrophone` |
| O app de reunião troca para outra saída (alto-falantes → headset) | Com `Audio.FollowAppOutput` ligado: a Detecção vê o app tocando na nova saída → o engine chama `SwitchOutput` → o loopback de *Others* muda de dispositivo; mesma sessão, mesmo relógio (a menos que `Audio.SystemDevice` fixe uma). Desligado (o padrão): o loopback fica na saída padrão do Windows. | `RecordingEngine.FollowDevices`, `SwitchOutput` |
| Um dispositivo continua caindo logo depois de cada reinício | Depois de 20 reinícios seguidos: "Me capture gave up after 20 restarts in a row." A faixa para de crescer até o `Stop` preenchê-la. | `RestartBudget`, `ScheduleRestart` |
| O reinício um segundo depois de uma desconexão falha (ainda não há dispositivo) | Registra "Could not restart ... capture."; nenhum outro reinício é agendado. Uma faixa que segue o padrão volta quando o Windows anuncia um novo padrão; um dispositivo fixado ou escolhido pelo app, não. | `ScheduleRestart` (veja os achados) |
| O Windows dispara a mudança de dispositivo padrão várias vezes | `SwitchTo` verifica se já captura o destino e retorna. | `SwitchTo` |
| Uma captura antiga entrega um buffer depois de ser substituída | Descartado (`ReferenceEquals(sender, _capture)`). | `OnData` |
| O Earshot é morto no meio da reunião | O cabeçalho WAV está no máximo ~5 s desatualizado. No próximo início, o engine retoma a sessão (status `Recording` → pendente), e o `SessionTranscriber` chama `RepairHeader` antes de transcrever. | `FlushPeriodically`, `RecoverUnfinished`, `RepairHeader` |
| O computador entra em suspensão durante uma reunião | O `Stopwatch` continua contando, então, ao acordar, as faixas seriam preenchidas com a pausa; o engine detecta uma lacuna de mais de 60 s entre as suas verificações, encerra a reunião na última verificação e chama `Truncate` para cortar o preenchimento. | `RecordingEngine.EndSessionAfterSleep`, `WavFile.Truncate` |
| Ninguém toca som nenhum por uma hora | O loopback não entrega nada; o timer de 2 s continua escrevendo zeros, então o `others.wav` cresce e o cabeçalho dele é atualizado. | `_padTimer`, `PadToClock` |
| Edição "N" do Windows (sem Media Foundation) | A exportação em MP3 falha → cai para `.wav` ao lado da transcrição; o `earshot transcribe` de uma entrada `.mp3` falha (precisa do Media Foundation para decodificar). | `MeetingAudioExporter.Write`, `WavFile.ConvertToWhisperFormat` |
| Salvar o áudio ao lado da transcrição falha por qualquer motivo | Registrado no log; a transcrição é escrita mesmo assim. | `MeetingAudioExporter.Export` |
| `others.wav` está faltando na exportação | `Meeting` = só a faixa *Me*; `Others` é pulado. | `Tracks` |

## Configurações que afetam este módulo

| Chave | Padrão | Efeito | Quando vale |
|---|---|---|---|
| `Audio.MicDevice` | vazio | Fixa o microfone (id ou parte do nome). Vazio = o microfone do app de reunião, senão o microfone de comunicações padrão. Um microfone fixado nunca é trocado. | Próxima reunião (a fábrica do gravador lê `options.Audio` toda vez; o `LiveConfig` troca a seção `Audio` ao vivo). |
| `Audio.CaptureSystemAudio` | `true` | Grava o `others.wav` por loopback. | Próxima reunião. |
| `Audio.SystemDevice` | vazio | Fixa o dispositivo de saída a capturar em loopback (id ou parte do nome). Vazio = a saída multimídia padrão, ou a saída em que o app de reunião toca com `Audio.FollowAppOutput`; as duas são acompanhadas quando mudam. Uma saída fixada nunca é trocada. | Próxima reunião. |
| `Audio.FollowAppOutput` | `false` | Capturar em loopback a saída em que o app de reunião toca (um headset escolhido só no Teams) e acompanhá-la durante a chamada, em vez da saída padrão do Windows. Ignorado quando `Audio.SystemDevice` está definido. | Próxima consulta do engine (ele lê a opção a cada vez). |
| `Audio.KeepAudio` | `true` | Mantém `me.wav` / `others.wav` depois da transcrição (até a retenção). Com só gravação e `false`, os WAVs são apagados assim que o áudio exportado é salvo. | Próxima transcrição. |
| `Output.TranscriptAudio` | `["Meeting"]` | Quais arquivos vão ao lado da transcrição: `Meeting`, `Me`, `Others`, qualquer combinação, ou `[]`. Validado pelo `ConfigValidator` (tipos desconhecidos são rejeitados). | Próxima transcrição. |
| `Output.TranscriptAudioFormat` | `Mp3` | `Mp3` ou `Wav`. | Próxima transcrição. |
| `Output.AudioDir` | `%LOCALAPPDATA%\Earshot\recordings` | Onde as pastas de sessão (e as faixas) são criadas. | **Só com reinício** (`LiveConfig.RestartOnly`). |

Valores fixos no código (não são configurações): saída de 16 kHz mono 16 bits, tolerância de lacuna de 300 ms, atualização do cabeçalho a cada 5 s, preenchimento
do loopback a cada 2 s, buffer de microfone de 100 ms, atraso de reinício de 1 s, 20 reinícios seguidos / 1 minuto estável, MP3 de 32 kHz e 48 kbps.

## Testes

| Classe / método de teste | Arquivo | O que prova |
|---|---|---|
| `SampleConverterTests.Downmixes_float_stereo` | [`Audio/AudioTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioTests.cs) | Os frames float estéreo (0.5, −0.5) e (1, 0) viram 0 e 0.5: média. |
| `SampleConverterTests.Converts_pcm16_and_pcm24` | idem | ±16384 → ±0.5; 24 bits `00 00 40` → 0.5. |
| `SampleConverterTests.Recognizes_extensible_float` | idem | `WaveFormatExtensible(48000, 32, 2)` é float; 16 bits simples não é. |
| `TrackWriterTests.Resamples_48k_stereo_to_16k_mono` | idem | 1 s de float estéreo a 48 kHz → um arquivo de 16 kHz mono de ~1 s; `Level` > 0.4 para uma senoide de 0.5. |
| `TrackWriterTests.Fills_gaps_with_silence_to_stay_aligned_with_the_clock` | idem | Um buraco de 5 s é preenchido antes do próximo buffer; `PadToClock` leva o arquivo a 8 s. |
| `TrackWriterTests.Accepts_a_new_input_format_mid_track` | idem | 0,5 s de int16 a 16 kHz e depois 0,5 s de float estéreo a 48 kHz → arquivo de ~1 s. |
| `WavFileTests.Truncate_keeps_only_the_start_of_the_track` | idem | 10 s → 4 s; uma duração maior e um arquivo que não é WAV ficam como estão. |
| `WavFileTests.Repairs_a_header_left_unfinished_by_a_crash` | idem | Tamanhos zerados (deslocamentos 4 e 40) são reparados; um segundo reparo não informa mudança; 32.000 amostras lidas de volta. |
| `WavFileTests.Repair_and_truncate_skip_other_chunks_with_their_padding` | idem | Um chunk `LIST` de tamanho ímpar antes de `fmt ` é pulado junto com o byte de preenchimento; o corte arredonda para uma amostra inteira. |
| `WavFileTests.Repair_counts_whole_samples_only` | idem | 32.001 bytes de dados → tamanho 32.000. |
| `WavFileTests.Files_they_cannot_read_are_left_as_they_are` | idem | `data` antes de `fmt `, sem `data`, menos de 44 bytes, `AVI ` em vez de `WAVE`: bytes inalterados. |
| `WavFileTests.Reader_returns_requested_slice_and_clamps` | idem | O `PcmTrackReader` recorta e limita no fim. |
| `WavFileTests.Reading_by_time_rounds_down_to_whole_samples_as_before` | idem | `Read(TimeSpan, TimeSpan)` dá exatamente o que quem chamava calculava antes de ele existir. |
| `WavFileTests.A_track_for_whisper_must_be_16_khz` | idem | Um arquivo de 8 kHz é recusado e o handle do arquivo é liberado. |
| `WavFileTests.Detects_whisper_format`, `Converts_any_wav_to_16k_mono`, `Writes_a_clip_of_a_recording` | idem | `IsWhisperFormat`, `ConvertToWhisperFormat` (float estéreo a 44,1 kHz → 16 kHz mono), `WriteClip` (início retornado, fim aberto limitado). |
| `RestartBudgetTests` (3 testes) | [`Audio/RestartBudgetTests.cs`](../../../../tests/Earshot.Tests/Audio/RestartBudgetTests.cs) | Quedas rápidas são abandonadas depois de `max`; quedas com 5 min de intervalo nunca são; um reinício que falhou (sem `Started`) conta como seguido. |
| `AudioDevicesTests.A_device_found_stays_usable_after_the_lookup` | [`Audio/AudioDevicesTests.cs`](../../../../tests/Earshot.Tests/Audio/AudioDevicesTests.cs) | Numa máquina com dispositivos: o `MMDevice` encontrado funciona depois que o enumerador dele é descartado e de uma GC; buscar pelo id retorna o mesmo dispositivo. Retorna cedo em máquinas sem dispositivos de áudio. |
| `TranscriptAudioTests.Meeting_audio_mixes_both_sides_on_the_same_clock` | [`Output/TranscriptAudioTests.cs`](../../../../tests/Earshot.Tests/Output/TranscriptAudioTests.cs) | Me fala no segundo 1, Others no segundo 3: a mixagem tem os dois, com silêncio no meio; `FilesOf` encontra os três arquivos. |
| `TranscriptAudioTests.The_mix_lasts_as_long_as_the_longest_track`, `Mp3_audio_is_much_smaller_than_wav`, `Missing_tracks_and_unknown_kinds_are_skipped` | idem | Duração da mixagem; tamanho e duração do MP3 (decodificado com `MediaFoundationReader`); um `others.wav` ausente e o tipo desconhecido `Video` são pulados. |
| `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` | idem | A retenção apaga `.mp3`/`.me.wav`/`.others.mp3` ao lado de uma transcrição vencida, e não um `my-own.mp3` sem relação. |
| `RecordingEngineMicrophoneTests` (5 testes) | [`Pipeline/RecordingEngineMicrophoneTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineMicrophoneTests.cs) | O engine inicia o gravador com o id do microfone do app e chama `SwitchMicrophone` (não uma nova sessão) quando ele muda. Com `Audio.FollowAppOutput` ligado, o mesmo para a saída e `SwitchOutput` (`Records_the_other_participants_from_the_output_the_meeting_app_uses`, `Follows_the_meeting_app_to_another_output_without_a_new_session`); desligado, o id da saída fica null e nunca é trocado (`By_default_the_other_participants_come_from_the_Windows_default_output_as_always`). Usa `FakeRecorder`. |
| `RecordingEnginePauseTests.Sleep_ends_the_meeting_where_the_pause_began_and_a_new_one_starts_after_it` | [`Pipeline/RecordingEnginePauseTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEnginePauseTests.cs) | Um salto de 45 minutos no relógio encerra a primeira reunião na suspensão e inicia uma segunda. |

Todo o áudio dos testes é sintético ([`AudioFactory`](../../../../tests/Earshot.Tests/Support/AudioFactory.cs): senoides,
"palavras" de 0,35 s, silêncio): o comentário dela diz *"tests never use real recordings."* O próprio `DualTrackRecorder` não tem
teste unitário: ele precisa de dispositivos reais. O comportamento dele foi testado à mão, como dizem várias mensagens de commit ("Tested for
real by switching the default output between two devices during a recording").

## Autoavaliação

1. Por que o `DualTrackRecorder` inicia o seu `Stopwatch` antes de qualquer uma das capturas, e o que daria errado se cada
   faixa tivesse o seu próprio relógio?
   <details><summary>Resposta</summary>As duas faixas medem "onde deve ir a minha próxima amostra?" em relação ao mesmo
   zero. Dois relógios iniciados com alguns milissegundos de diferença fariam os arquivos discordarem por esse deslocamento para sempre, e
   a mixagem ou a detecção de eco (que compara as duas faixas linha por linha) ficariam erradas.</details>
2. A faixa de loopback não entrega dados por 40 segundos. Descreva exatamente como o `others.wav` continua crescendo.
   <details><summary>Resposta</summary>O `_padTimer` de 2 segundos chama `PadToClock`, que escreve zeros até
   `clock × 16000` amostras e atualiza o cabeçalho a cada 5 s. Quando o som volta, o `Write` verifica a lacuna (abaixo de
   300 ms a essa altura) e acrescenta normalmente.</details>
3. Por que o `OnStopped` é tratado com `Task.Run` em vez de diretamente?
   <details><summary>Resposta</summary>Ele é disparado na própria thread da captura. Tratá-lo descarta a captura,
   e descartar espera essa thread terminar — um deadlock, se feito a partir dessa thread.</details>
4. Uma amostra de 24 bits chega como os bytes `00 00 C0`. Que float o `SampleConverter` produz?
   <details><summary>Resposta</summary>Os bytes vão para o topo de um int: `0xC0000000` = −1.073.741.824;
   ÷ 2.147.483.648 = −0,5.</details>
5. Depois de uma queda, o `me.wav` diz que os seus dados têm 3.200.000 bytes, mas o arquivo tem 3.360.045 bytes. O que o
   `RepairHeader` grava?
   <details><summary>Resposta</summary>Tamanho dos dados = 3.360.045 − 44 = 3.360.001, arredondado para baixo até um número par:
   3.360.000. Tamanho RIFF = 3.360.045 − 8 = 3.360.037. Ele retorna true (o tamanho dos dados mudou).</details>
6. Por que o `MeetingAudioExporter` consegue mixar as duas faixas simplesmente somando as amostras?
   <details><summary>Resposta</summary>O gravador já as alinhou num único relógio e as gravou no mesmo
   formato (16 kHz mono 16 bits), então a amostra *n* de cada arquivo é o mesmo instante.</details>
7. Quando um microfone **não** segue o dispositivo padrão do Windows?
   <details><summary>Resposta</summary>Quando `Audio.MicDevice` fixa um, quando o dispositivo do app de reunião era conhecido
   no início (`micDeviceId`), ou depois da primeira chamada a `SwitchMicrophone`. Só um microfone que ninguém escolheu
   segue o padrão.</details>
8. Por que o MP3 é codificado a 32 kHz se as faixas são de 16 kHz?
   <details><summary>Resposta</summary>O codificador MP3 do Windows (MPEG-1 Layer III) só aceita 32, 44,1 ou 48 kHz;
   32 kHz é a menor, e reamostrar a fala de 16 kHz para ela não perde nada.</details>
