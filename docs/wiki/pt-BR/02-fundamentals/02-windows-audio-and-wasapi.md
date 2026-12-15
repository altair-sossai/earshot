# Áudio do Windows e WASAPI

[← Áudio digital](01-digital-audio.md) · [Início](../README.md) · Próximo: [Reconhecimento de fala com o Whisper →](03-speech-recognition-with-whisper.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

O Earshot depende do Windows para duas coisas: **saber** que um app de reunião usa o microfone, e **gravar** o
microfone e o que os alto-falantes tocam. As duas passam pelas APIs *Core Audio* do Windows. Esta página as explica
do zero — a pilha de áudio, os endpoints, os papéis, o modo compartilhado do WASAPI, o loopback, as sessões de
áudio, o repositório de consentimento de privacidade, as notificações de dispositivo — e o NAudio, a biblioteca
.NET que o Earshot usa para chegar a elas. Cada seção termina com **No Earshot**. As páginas de módulo
[Detecção](../03-modules/core-detection.md) e [Áudio](../03-modules/core-audio.md) têm o código linha por linha.

> 📖 **Do zero:** [Áudio digital](01-digital-audio.md) primeiro (amostras, taxas, formatos). Páginas de conceito:
> [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md), [Interop COM](../08-concepts/com-interop.md),
> [Registro do Windows](../08-concepts/windows-registry.md).

## 1. A pilha de áudio do Windows

Desde o Windows Vista, todo o áudio dos aplicativos normais passa por um único caminho:

```mermaid
flowchart TB
    subgraph Apps["Aplicativos (modo usuário)"]
        T["Teams / Chrome / Zoom"]
        E["Earshot (NAudio)"]
    end
    subgraph APIs["APIs de áudio"]
        H["Nível mais alto: MME (waveIn/waveOut), DirectSound,<br/>Media Foundation, XAudio2..."]
        W["WASAPI + MMDevice API<br/>(Core Audio)"]
    end
    AE["Motor de áudio<br/>(audiodg.exe: mistura, converte formatos, aplica efeitos)"]
    D["Driver de áudio (modo kernel)"]
    HW["Hardware: placa de som, headset USB / Bluetooth"]
    T --> H --> W
    T --> W
    E --> W
    W --> AE --> D --> HW
```

- **Core Audio** é a família de APIs COM de baixo nível: a **MMDevice API** (encontrar dispositivos), o **WASAPI**
  (Windows Audio Session API: abrir fluxos, ler e escrever amostras, gerenciar sessões), além do volume do endpoint
  e da topologia dos dispositivos.
- As APIs mais antigas e de nível mais alto (MME, DirectSound, o áudio do Media Foundation, XAudio2) são
  construídas **por cima** do WASAPI. Qualquer que seja a API que um app de reunião use, o fluxo dele termina como
  um fluxo WASAPI — e é por isso que o Earshot consegue ver todos os apps do mesmo jeito.
- O **motor de áudio** roda num processo separado (`audiodg.exe`, "Windows Audio Device Graph Isolation"). Ele
  mistura os fluxos de todos os aplicativos para cada saída, converte formatos e aplica efeitos (cancelamento de
  eco, "aprimoramentos").
- O serviço **Windows Audio** (`Audiosrv`) gerencia tudo isso. Se ele reiniciar, todos os fluxos abertos quebram.

Todas essas APIs são interfaces **COM** (Component Object Model, o modelo de objetos binário do Windows). Um
programa .NET chega até elas por interop COM — veja [Interop COM](../08-concepts/com-interop.md).

## 2. Endpoints: render e captura

Um **endpoint de áudio** é um dispositivo como o usuário o vê: "Speakers (Realtek Audio)", "Headset Microphone
(Jabra)". Um headset físico dá dois endpoints: um endpoint de **render** (ele toca: os fones) e um endpoint de
**captura** (ele grava: o microfone).

| Termo | Significado | NAudio |
|---|---|---|
| Fluxo de dados *render* | Uma saída: alto-falantes, fones, HDMI | `DataFlow.Render` |
| Fluxo de dados *capture* | Uma entrada: microfone, entrada de linha | `DataFlow.Capture` |
| Id do endpoint | Uma string estável que identifica o endpoint, por exemplo `{0.0.1.00000000}.{a GUID}` (ids de render começam com `{0.0.0...`, ids de captura com `{0.0.1...`) | `MMDevice.ID` |
| Nome amigável | O que as Configurações mostram: "Headset Microphone (Jabra Evolve2 65)" (*ilustrativo*) | `MMDevice.FriendlyName` |
| Estado | Ativo, desabilitado, ausente, desconectado | `DeviceState` |

Você encontra os endpoints com o objeto COM `IMMDeviceEnumerator`: enumera-os por fluxo e estado, pega um pelo id,
ou pede o padrão.

**No Earshot:** [`AudioDevices`](../03-modules/core-audio.md#audiodevices) encapsula isso. `List()` enumera os
endpoints ativos de captura e de render (para `earshot devices`, o assistente de configuração e a lista de
microfones do aplicativo); `Find(selector, input)` devolve um pelo id exato, por parte do nome amigável, ou o
padrão. É por isso que a configuração `Audio.MicDevice` aceita um id ou parte de um nome.

## 3. Dispositivos padrão e papéis

O Windows não tem um "microfone padrão"; tem um por **papel**:

| Papel | Feito para | Definido nas configurações de Som por |
|---|---|---|
| `eConsole` | Jogos, sons do sistema, uso geral | "Definir como Dispositivo Padrão" |
| `eMultimedia` | Música, filmes | "Definir como Dispositivo Padrão" (o mesmo que console) |
| `eCommunications` | Chat de voz, chamadas | "Definir como Dispositivo de Comunicação Padrão" |

Então você pode ter os alto-falantes como dispositivo padrão e o headset como dispositivo de **comunicação**
padrão. Teams, Zoom e similares usam o dispositivo de comunicação por padrão; um player de mídia usa o de
multimídia.

**No Earshot:** o gravador usa o microfone que o próprio app de reunião usa, como a Detecção o vê nas sessões dele
(e, com `Audio.FollowAppOutput` ligado, a saída em que ele toca). Quando eles são desconhecidos (ou a opção está
desligada, para a saída) e ninguém escolheu um dispositivo, o microfone é o dispositivo de captura de
**comunicação** padrão (onde um app de reunião mais provavelmente fala) e o loopback é tirado do dispositivo de
render **multimídia** padrão (onde o som do app mais provavelmente toca). `AudioDevices.List` marca "padrão" com
esses mesmos papéis, e `DualTrackRecorder.OnDefaultDeviceChanged` só reage a mudanças desses dois papéis:

```csharp
// The roles AudioDevices.Find uses for the defaults: multimedia output, communications microphone.
if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia && _systemFollowsDefault)
```

## 4. WASAPI: modo compartilhado, modo exclusivo, o formato de mixagem

Para ler ou escrever amostras, um app ativa um `IAudioClient` num endpoint e o inicializa num de dois modos:

- **Modo compartilhado**: o motor de áudio fica entre o app e o dispositivo. Muitos apps podem usar o mesmo
  microfone ou os mesmos alto-falantes ao mesmo tempo. O formato do fluxo é o **formato de mixagem** do motor para
  aquele endpoint — tipicamente float de 32 bits a 48 kHz estéreo (*ilustrativo*; depende do dispositivo e das
  configurações dele).
- **Modo exclusivo**: um app é dono do dispositivo e fala com ele no formato nativo do dispositivo. Latência menor,
  mas ninguém mais pode usar o dispositivo enquanto isso.

Então, para a **captura**, o app pega um `IAudioCaptureClient` e lê pacotes de um buffer. Há dois jeitos de saber
quando há dados:

- **Orientado a eventos**: o Windows sinaliza um evento cada vez que um período de dados fica pronto; a thread do
  app espera nele.
- **Por consulta (orientado a timer)**: o app acorda no seu próprio ritmo e lê o que houver.

**No Earshot:** toda captura é em **modo compartilhado**, então o Earshot grava o microfone **ao mesmo tempo que**
o app de reunião, sem atrapalhá-lo (o modo exclusivo tiraria o microfone do Teams). O microfone usa o
`WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 100)` do NAudio: orientado a eventos, 100
ms de buffer. O formato recebido é o formato de mixagem, e é por isso que o Earshot precisa converter cada buffer
para 16 kHz mono ([`SampleConverter`](../03-modules/core-audio.md#sampleconverter), [`TrackWriter`](../03-modules/core-audio.md#trackwriter)).
A captura registra isso no log: `Capturing Me from 'Headset Microphone (...)' (48000 Hz, 2 ch).` (*valores
ilustrativos*).

## 5. Captura de loopback: gravar o que os alto-falantes tocam

O WASAPI tem um modo especial: abra um endpoint de **render** em modo compartilhado com o flag
`AUDCLNT_STREAMFLAGS_LOOPBACK`, e você **captura** a mixagem final do motor de áudio para aquela saída — exatamente
o que os alto-falantes ou os fones estão tocando, todos os apps juntos.

```mermaid
flowchart LR
    T[Teams: as outras vozes] --> MIX
    S[Spotify] --> MIX
    N[Sons de notificação] --> MIX
    MIX["Mixagem do motor de áudio<br/>para 'Headphones'"] --> HP[Fones de ouvido]
    MIX -->|cópia de loopback| E[Earshot: others.wav]
```

Propriedades que vale conhecer:

- É a **mixagem**: você recebe a reunião **mais** qualquer outro som tocando naquela saída. O Windows 10 e o 11
  também oferecem um *loopback de processo* (capturar só o áudio de uma árvore de processos); o Earshot não o usa.
- É **depois** do volume: silenciar a saída ou abaixar o volume afeta o que é capturado na maioria dos
  dispositivos (*depende do driver*).
- **Quando nada toca, nenhum dado chega.** Nenhum pacote, nenhum evento: o fluxo simplesmente fica quieto. Um
  gravador que só escreve o que recebe produz um arquivo mais curto que a reunião.
- Ele segue **um** endpoint. Se o Windows trocar a saída padrão para um headset Bluetooth, um loopback aberto nos
  alto-falantes passa a gravar silêncio.

**No Earshot:** o `others.wav` é um loopback da saída multimídia padrão (ou de `Audio.SystemDevice`), ou, com
`Audio.FollowAppOutput` ligado, da saída em que o app de reunião toca (a padrão enquanto ela é desconhecida). Os dois
problemas acima têm respostas explícitas no `DualTrackRecorder` (commit `0d850aa` para a saída padrão):

| Problema | Resposta |
|---|---|
| Nenhum dado durante o silêncio | Um timer preenche o `others.wav` com zeros a cada 2 s; `TrackWriter.Write` preenche qualquer lacuna acima de 300 ms antes de acrescentar ([Áudio digital § 9](01-digital-audio.md#9-relógios-e-deriva)). |
| O app de reunião passa para outra saída no meio da reunião (`Audio.FollowAppOutput` ligado) | A Detecção vê a sessão dele na nova saída na próxima consulta; o motor chama `SwitchOutput` e o loopback passa para lá. |
| A saída padrão muda no meio da reunião (opção desligada, ou saída do app desconhecida) | O gravador escuta as mudanças de dispositivo padrão e move o loopback para a nova saída. |
| Nenhum dispositivo de saída / o loopback falha | A reunião é gravada só com o microfone ("tolerate missing loopback", tolerar a falta de loopback, commit `73aeb10`). |

> 💡 **Analogia.** O loopback é um cabo de gravação ligado na saída dos alto-falantes *dentro* do computador. Você
> recebe o que vai para os alto-falantes, tudo, misturado. Onde a analogia para: um cabo de verdade leva o silêncio
> como um sinal plano; o loopback não leva *nada* durante o silêncio, então o gravador precisa inventar o silêncio
> sozinho.

## 6. Sessões de áudio: o que o mixer de volume mostra

Todo fluxo que um app abre pertence a uma **sessão de áudio**. Normalmente há uma sessão por processo por
endpoint. As sessões são o que o **mixer de volume** do Windows lista ("Teams", "Chrome", "Sons do sistema"), cada
uma com o seu próprio controle deslizante de volume. Os endpoints de captura também têm sessões: uma por app que
captura daquele microfone.

Cada sessão tem:

| Propriedade | Interface / método | Significado |
|---|---|---|
| Estado | `IAudioSessionControl::GetState` | **Inactive** (o fluxo existe, mas não está rodando), **Active** (pelo menos um fluxo rodando), **Expired** |
| Processo | `IAudioSessionControl2::GetProcessId` | O id do processo dono (0 para algumas sessões entre processos) |
| Sons do sistema | `IAudioSessionControl2::IsSystemSoundsSession` | A sessão especial dos sons do Windows |
| Nome de exibição, ícone | `GetDisplayName`, `GetIconPath` | O que o mixer mostra |

Para listá-las: ative o `IAudioSessionManager2` num endpoint, chame `GetSessionEnumerator` e percorra o
`IAudioSessionEnumerator`.

> 🔎 **Por dentro: por que "Active" é o sinal certo.** Um app de reunião muitas vezes abre o fluxo do microfone
> quando inicia (para mostrar o nível de entrada nas configurações dele), mas só o põe para rodar durante uma
> chamada, ou, ao contrário, o mantém aberto mas parado entre chamadas. *Active* quer dizer que o fluxo está
> rodando **agora**. Uma sessão de captura no estado Active num microfone quer dizer "este processo está gravando
> deste microfone neste momento" — exatamente "há uma reunião acontecendo neste app".

**No Earshot:** [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) faz isso
a cada `PollSeconds` (2 s por padrão): para **cada endpoint de captura ativo**, atualiza a lista de sessões, mantém
as sessões no estado *Active* que não sejam sons do sistema nem o próprio processo do Earshot, e transforma cada id
de processo num nome de app e num caminho de executável. Ele também registra **em qual endpoint** a sessão está: é
assim que o Earshot descobre qual microfone o app de reunião usa, e grava esse (commit `73aeb10`). O novo Teams e o
WhatsApp capturam a partir de um processo filho `msedgewebview2.exe`; o Earshot sobe pelos processos pais para dar
o nome do app real (commit `012a9de`).

## 7. O repositório de consentimento de privacidade

O Windows 10 e o 11 mostram um ícone de microfone na barra de tarefas enquanto um app usa o microfone, e
Configurações → Privacidade → Microfone lista os apps "usados recentemente". Os dados por trás disso ficam no
registro, no hive do usuário atual:

```
HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone
├── <PackageFamilyName>\          one subkey per Store (MSIX) app, e.g. MSTeams_8wekyb3d8bbwe
│     LastUsedTimeStart (QWORD)
│     LastUsedTimeStop  (QWORD)   0 while the app is using the microphone
└── NonPackaged\
      └── C:#Program Files#...#app.exe\   one subkey per desktop app: its path with '\' written as '#'
            LastUsedTimeStart, LastUsedTimeStop
```

Os horários são valores `FILETIME` (intervalos de 100 nanossegundos desde 1º de janeiro de 1601 UTC). Um app está
usando o microfone enquanto tem um horário de início e o seu horário de fim é 0. (Cada subchave também tem um
`Value` igual a `Allow` ou `Deny`, o consentimento em si; o Earshot não o lê.) Noções básicas de registro:
[Registro do Windows](../08-concepts/windows-registry.md).

**No Earshot:** [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) lê essas chaves e
aplica a regra `start > 0 && stop == 0`. Ele não consegue dizer qual microfone. Ele roda junto com a fonte de
sessões num `CompositeMicUsageSource` porque, como diz o comentário do código, os "usage timestamps are not
maintained on some builds" (as marcações de uso não são mantidas em algumas versões do Windows). O formato de chave
do registro (`C:#Program Files#...`) também é o formato de identidade que o Earshot usa para todo app
(`MicUsage.Key`), qualquer que seja a fonte que o encontrou.

> 🧪 **Experimente.** Liste os apps que o Windows considera, neste momento, estarem usando o seu microfone (só
> leitura):
>
> ```powershell
> $root = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
> Get-ChildItem $root -Recurse | ForEach-Object {
>     $p = Get-ItemProperty $_.PSPath
>     if ($p.LastUsedTimeStart -gt 0 -and $p.LastUsedTimeStop -eq 0) { "IN USE: $($_.PSChildName)" }
> }
> ```
>
> Rode, depois abra o Gravador de Voz do Windows (ou entre numa chamada de teste) e rode de novo.

## 8. Notificações de mudança de dispositivo

Os dispositivos mudam enquanto um programa roda: um headset USB é conectado, o Bluetooth se conecta, o usuário
escolhe outro padrão. Um programa fica sabendo disso registrando um `IMMNotificationClient` com
`IMMDeviceEnumerator::RegisterEndpointNotificationCallback`. O Windows então chama os métodos dele:

| Callback | Quando |
|---|---|
| `OnDefaultDeviceChanged(flow, role, id)` | Um padrão mudou — **uma vez por papel** (então até três chamadas para uma mudança) |
| `OnDeviceAdded` / `OnDeviceRemoved` | Um endpoint apareceu / desapareceu |
| `OnDeviceStateChanged` | Um endpoint ficou ativo, desabilitado, desconectado... |
| `OnPropertyValueChanged` | Uma propriedade (nome, formato...) mudou |

Os callbacks rodam numa thread de áudio do Windows. A documentação da Microsoft pede que eles retornem rápido e não
esperem em locks — bloqueá-los pode travar o sistema de áudio.

À parte disso, uma captura em andamento cujo dispositivo desaparece simplesmente **para**: o NAudio dispara
`RecordingStopped` com o erro.

**No Earshot:** `DualTrackRecorder.WatchDefaultDevices` se registra pelo NAudio (`CreateNotificationClient`) e só
trata `DefaultDeviceChanged`, só para os dois papéis que usa, e só para as faixas que seguem o padrão. O handler lê
o seu estado sob um lock e entrega a troca de fato ao `Task.Run` — "never block it" (nunca o bloqueie). Uma captura
parada é reiniciada por `CaptureTrack.HandleStopped` depois de 1 s, dentro de um orçamento de 20 reinícios seguidos
([`RestartBudget`](../03-modules/core-audio.md#restartbudget)). As mudanças de microfone e de saída **do app de
reunião** não são eventos do Windows: a Detecção vê a sessão do app em outro endpoint na próxima consulta, e o motor
chama `SwitchMicrophone` ou (com `Audio.FollowAppOutput` ligado) `SwitchOutput`. O diagrama abaixo é o caso de um
loopback que segue o padrão (a opção desligada, o padrão, ou a saída do app desconhecida).

```mermaid
sequenceDiagram
    participant U as Usuário
    participant Win as Windows
    participant R as DualTrackRecorder
    participant S as CaptureTrack (Others)
    U->>Win: conecta um headset Bluetooth
    Win->>R: OnDefaultDeviceChanged(Render, Console, id)
    R-->>R: o papel não é Multimedia: ignorado
    Win->>R: OnDefaultDeviceChanged(Render, Multimedia, id)
    R->>S: Task.Run(SwitchTo(null))
    S->>S: Find default → novo dispositivo, já o está capturando? não
    S->>S: descarta o loopback antigo, inicia o novo, mesmo arquivo e relógio
    Win->>R: OnDefaultDeviceChanged(Render, Multimedia, id) de novo
    R->>S: Task.Run(SwitchTo(null))
    S->>S: já o está capturando → retorna
```

## 9. NAudio

O [NAudio](https://github.com/naudio/NAudio) é uma biblioteca de áudio .NET de código aberto. O Earshot usa a
versão **3.3.0**, em dois pacotes (veja `Directory.Packages.props`):

- **NAudio.Core**: formatos (`WaveFormat`, `WaveFormatExtensible`), leitura e escrita de WAV (`WaveFileReader`,
  `WaveFileWriter`), o pipeline de provedores de amostras (`ISampleProvider`, `WdlResamplingSampleProvider`,
  `ToWaveProvider16`).
- **NAudio.Wasapi**: os wrappers do Core Audio (`NAudio.CoreAudioApi`) e o Media Foundation
  (`NAudio.MediaFoundation`, `MediaFoundationReader`, `MediaFoundationEncoder`).

Como os conceitos do Windows correspondem às classes do NAudio que o Earshot usa:

| Conceito do Windows | NAudio | Código do Earshot |
|---|---|---|
| `IMMDeviceEnumerator` | `MMDeviceEnumerator` | `AudioDevices`, `AudioSessionMicUsageSource`, `DualTrackRecorder` |
| `IMMDevice` (um endpoint) | `MMDevice` (`ID`, `FriendlyName`, `AudioSessionManager`) | em todos os lugares acima |
| Captura em modo compartilhado (`IAudioClient` + `IAudioCaptureClient`) | `WasapiCapture` | `CaptureTrack.StartCapture` (microfone) |
| Captura de loopback | `WasapiLoopbackCapture` | `CaptureTrack.StartCapture` (others) |
| `IAudioSessionManager2`, enumerador de sessões | `AudioSessionManager` (`RefreshSessions`, `Sessions`) | `AudioSessionMicUsageSource` |
| `IAudioSessionControl2` | `AudioSessionControl` (`State`, `GetProcessID`, `IsSystemSoundsSession`) | o mesmo |
| `IMMNotificationClient` | `CreateNotificationClient`, evento `DefaultDeviceChanged` | `DualTrackRecorder.WatchDefaultDevices` |
| `WAVEFORMATEX` / `WAVEFORMATEXTENSIBLE` | `WaveFormat`, `WaveFormatExtensible` | `SampleConverter` |
| Decodificação do Media Foundation / codificação MP3 | `MediaFoundationReader`, `MediaFoundationEncoder.EncodeToMp3` | `WavFile.ConvertToWhisperFormat`, `MeetingAudioExporter` |

As classes de captura do NAudio rodam **a sua própria thread**: `StartRecording` a inicia, `DataAvailable` é
disparado nela a cada buffer, `RecordingStopped` quando ela termina. Descartar uma captura espera por essa thread —
então o código nunca pode descartar uma captura de dentro do seu próprio handler de `RecordingStopped` (o Earshot
pula para um `Task.Run`, veja [CaptureTrack](../03-modules/core-audio.md#capturetrack-aninhada-no-dualtrackrecorder)).

> ⚠️ **Atenção.** O NAudio 3 marca `WasapiCapture`/`WasapiLoopbackCapture` como obsoletos em favor de um
> `WasapiRecorder` mais novo. O Earshot mantém as classes antigas (aviso `CS0618` suprimido) porque "they remain
> supported and battle-tested. Migrating is tracked as a future improvement" (elas continuam suportadas e testadas
> em batalha; a migração está registrada como melhoria futura; comentário em `DualTrackRecorder.cs`).

> ⚠️ **Atenção.** Todo `MMDevice`, sessão e enumerador segura referências COM. O Earshot os descarta com `using`
> assim que pode; o commit `0ef35d3` corrigiu um caso em que cada busca de dispositivo deixava o seu enumerador
> para o finalizador. Mais em [Interop COM](../08-concepts/com-interop.md).

## 10. Media Foundation

O **Media Foundation** é o framework de mídia do Windows (o sucessor do DirectShow): ele decodifica e codifica
formatos de áudio e vídeo com codecs que vêm com o Windows. O Earshot o usa para duas coisas, as duas pelo NAudio:

- **Decodificar** qualquer coisa que não seja WAV (mp3, m4a...) para `earshot transcribe <file>` e para ensinar uma
  voz a partir de um arquivo (`WavFile.ConvertToWhisperFormat` → `MediaFoundationReader`).
- **Codificar MP3** para o áudio salvo ao lado de cada transcrição (`MeetingAudioExporter` →
  `MediaFoundationEncoder.EncodeToMp3`), para que nenhuma biblioteca de MP3 precise vir com o Earshot.

As edições "N" do Windows (vendidas na Europa sem os recursos de mídia) não têm o Media Foundation, a não ser que o
*Media Feature Pack* esteja instalado. O Earshot então recorre ao WAV para o áudio exportado (comentário em
`MeetingAudioExporter.Write`).

## Como o Earshot usa tudo isso

```mermaid
sequenceDiagram
    participant Eng as RecordingEngine (a cada 2 s)
    participant Det as Fontes da detecção
    participant Win as Core Audio do Windows
    participant Rec as DualTrackRecorder
    Eng->>Det: GetActive()
    Det->>Win: enumera os endpoints de captura → sessões (estado, id do processo)
    Det->>Win: lê ConsentStore\microphone (registro)
    Det-->>Eng: [ms-teams em {headset mic id}]
    Eng->>Rec: Start(folder, "{headset mic id}", null)
    Rec->>Win: WasapiCapture(microfone do headset), compartilhado, orientado a eventos
    Rec->>Win: WasapiLoopbackCapture(saída multimídia padrão)
    Rec->>Win: registra IMMNotificationClient
    Win-->>Rec: buffers DataAvailable (formato de mixagem)
    Win-->>Rec: DefaultDeviceChanged → move o loopback
    Eng->>Det: GetActive() → ms-teams agora em {laptop mic id}
    Eng->>Rec: SwitchMicrophone("{laptop mic id}")
    Eng->>Det: GetActive() → ninguém por 20 s
    Eng->>Rec: Stop()
```

Com `Audio.FollowAppOutput` ligado (e sem `Audio.SystemDevice`), quando alguém captura a Detecção também enumera os
endpoints de render: quem toca onde, e quem faz som ali agora (o medidor de pico da sessão). O `Start` então recebe a
saída do app (`Start(folder, "{headset mic id}", "{headphones id}")`), o loopback abre nos fones, e uma troca
posterior do app vira `SwitchOutput("{speakers id}")` em vez de um `DefaultDeviceChanged`.

| Recurso do Windows | Usado para | Classe do Earshot |
|---|---|---|
| Enumeração MMDevice | Listar dispositivos, encontrar por id/nome/padrão | `AudioDevices` |
| Papéis (comunicação, multimídia) | Escolher os padrões | `AudioDevices.Find`, `DualTrackRecorder.OnDefaultDeviceChanged` |
| Captura WASAPI em modo compartilhado | Gravar o microfone ao lado do app de reunião | `CaptureTrack` (`WasapiCapture`) |
| Loopback WASAPI | Gravar os outros participantes | `CaptureTrack` (`WasapiLoopbackCapture`) |
| Sessões de áudio (`IAudioSessionManager2`) | Detectar qual app captura, de qual microfone, e (com `Audio.FollowAppOutput`) em qual saída ele toca e faz som | `AudioSessionMicUsageSource` |
| Registro ConsentStore | Segunda fonte da detecção | `RegistryMicUsageSource` |
| `IMMNotificationClient` | Seguir uma nova saída padrão (ou um novo microfone padrão) enquanto a faixa não segue a do app de reunião | `DualTrackRecorder.WatchDefaultDevices` |
| APIs de processo (`QueryFullProcessImageName`, `NtQueryInformationProcess`) | Dar nome ao app por trás de uma sessão, mesmo protegido ou hospedado em WebView2 | `AudioSessionMicUsageSource` |
| Enumeração de janelas (`EnumWindows`, `GetWindowText`) | Ler o nome da reunião | `WindowTitleSource` |
| Media Foundation | Decodificar arquivos importados, codificar MP3 | `WavFile`, `MeetingAudioExporter` |

> 🧪 **Experimente.** Veja os seus endpoints como o Earshot os vê, com uma pasta de dados descartável para que nada
> mexa nos dados reais do seu Earshot:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-try"
> earshot devices
> Get-PnpDevice -Class AudioEndpoint | Format-Table Status, FriendlyName -AutoSize
> ```
>
> Depois abra *Configurações → Sistema → Som → Mixer de volume* durante uma chamada: cada app listado ali tem uma
> sessão.

## Para ir mais fundo

- 📚 [Sobre as APIs Core Audio do Windows](https://learn.microsoft.com/windows/win32/coreaudio/about-the-windows-core-audio-apis) (Microsoft Learn)
- 📚 [Dispositivos de endpoint de áudio](https://learn.microsoft.com/windows/win32/coreaudio/audio-endpoint-devices) e [Papéis de dispositivo](https://learn.microsoft.com/windows/win32/coreaudio/device-roles)
- 📚 [Gravação de loopback](https://learn.microsoft.com/windows/win32/coreaudio/loopback-recording)
- 📚 [Sessões de áudio](https://learn.microsoft.com/windows/win32/coreaudio/audio-sessions) e [IAudioSessionManager2](https://learn.microsoft.com/windows/win32/api/audiopolicy/nn-audiopolicy-iaudiosessionmanager2)
- 📚 [IMMNotificationClient](https://learn.microsoft.com/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immnotificationclient)
- 📚 [NAudio no GitHub](https://github.com/naudio/NAudio) (pasta docs: captura WASAPI, loopback, Media Foundation)

## Autoavaliação

1. Por que o Earshot abre o microfone em modo compartilhado e não em modo exclusivo?
   <details><summary>Resposta</summary>O modo exclusivo daria o dispositivo a um app só: o Earshot e o app de
   reunião não poderiam usar o microfone ao mesmo tempo. O modo compartilhado deixa o motor de áudio servir os
   dois.</details>
2. Você definiu os alto-falantes como "Dispositivo Padrão" e um headset como "Dispositivo de Comunicação Padrão".
   De qual dispositivo o Earshot grava por padrão para *Me* e para *Others*?
   <details><summary>Resposta</summary>A não ser que o microfone do app de reunião seja conhecido (normalmente é,
   pela sessão dele), *Me* vem do microfone do headset (captura de comunicação padrão); *Others* é um loopback dos
   alto-falantes (render multimídia padrão), a não ser que `Audio.FollowAppOutput` esteja ligado e o app seja visto
   tocando no headset.</details>
3. O que o loopback entrega enquanto ninguém fala e nada toca, e o que o Earshot faz a respeito?
   <details><summary>Resposta</summary>Absolutamente nada (nenhum pacote). O Earshot preenche o `others.wav` com
   zeros até o relógio compartilhado a cada 2 s e preenche lacunas maiores antes do próximo buffer.</details>
4. Por que o `AudioSessionMicUsageSource` só mantém as sessões no estado *Active*?
   <details><summary>Resposta</summary>Um app pode manter um fluxo aberto mas parado (inativo) fora das chamadas.
   Active quer dizer que ele está capturando agora, que é o sinal de uma reunião em andamento.</details>
5. O que o repositório de consentimento sabe que as sessões não sabem, e vice-versa?
   <details><summary>Resposta</summary>O repositório de consentimento é o que o ícone de microfone da barra de
   tarefas usa, pela identidade do app, e funciona até para apps cujas sessões são difíceis de atribuir. As sessões
   sabem o id do processo e o microfone exato, e são mantidas atualizadas em todas as versões do Windows. O Earshot
   combina os dois.</details>
6. O Windows chama `OnDefaultDeviceChanged` três vezes para uma mudança. Como o Earshot evita três trocas de dispositivo?
   <details><summary>Resposta</summary>Ele ignora os papéis que não usa (console, e comunicação para render /
   multimídia para captura), e `SwitchTo` retorna na hora quando já captura o dispositivo-alvo.</details>
7. Por que um handler de `RecordingStopped` não pode descartar a captura diretamente?
   <details><summary>Resposta</summary>Ele roda na própria thread da captura, e descartar espera essa thread
   terminar: um deadlock. O Earshot trata isso numa task do pool de threads.</details>
