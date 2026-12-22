# Detecção

[← Configuração](core-configuration.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Áudio →](core-audio.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Pasta: [`src/Earshot.Core/Detection/`](../../../../src/Earshot.Core/Detection/) (mais um arquivo em `Pipeline/`)

```
src/Earshot.Core/Detection/
├── MicUsage.cs                     ← record "o app X está segurando o microfone (no dispositivo Y, tocando nas saídas Z)" + a interface IMicUsageSource
├── AudioSessionMicUsageSource.cs   ← quem captura de um microfone, enumerando as sessões de áudio do WASAPI (+ CompositeMicUsageSource)
├── RegistryMicUsageSource.cs       ← quem usa o microfone, segundo o ConsentStore de privacidade no registro
├── MicActivityTracker.cs           ← máquina de estados pura: retratos → Started / Ended / Switched (atraso de início, tolerância, filtros)
├── WindowTitleSource.cs            ← títulos das janelas visíveis do executável do app de reunião (+ IMeetingTitleSource)
├── AppNames.cs                     ← os nomes pelos quais as pessoas conhecem os apps ("ms-teams" → "Microsoft Teams"), para o que o Earshot mostra; os arquivos, a busca e o servidor MCP mantêm o nome curto; `Display(app, chosen)` põe primeiro os nomes do usuário (`Output.AppNames`)
└── MeetingTitle.cs                 ← título da janela → nome da reunião ("Sprint Review | Microsoft Teams" → "Sprint Review"), slug para nomes de arquivo

src/Earshot.Core/Pipeline/
└── MeetingTitleSampler.cs          ← lê as janelas a cada 10 s durante a gravação e guarda o nome visto mais vezes
```

Peças fora da pasta que participam do mesmo recurso:

| Peça | Onde | Papel |
|---|---|---|
| `RecordingEngine.MicActivityLoopAsync` | [`Pipeline/RecordingEngine.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) | O laço que consulta as fontes a cada `PollSeconds`, alimenta o rastreador e reage aos eventos dele. Veja [Pipeline](core-pipeline.md). |
| `RunCommand` | [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Constrói as fontes reais: `new CompositeMicUsageSource(new AudioSessionMicUsageSource(readOutputs), new RegistryMicUsageSource())` e `new WindowTitleSource()`. `readOutputs` é `options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true }` com `SystemDevice` vazio, lido a cada consulta. |
| `TriggerOptions` | [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `Mode`, `PollSeconds`, `StartSeconds`, `GraceSeconds`, `CutAfterRelease`, `MinSessionSeconds`, `IgnoredApps`, `OnlyApps`. |
| `FileNameTemplate` | [`Configuration/FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs) | Transforma o título da reunião na parte `{title}` do nome do arquivo com `MeetingTitle.Slug`. |
| `TranscriptWriter` | [`Output/TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs) | Escreve `title:` no front matter da transcrição. |
| `DualTrackRecorder` | [`Audio/DualTrackRecorder.cs`](../../../../src/Earshot.Core/Audio/DualTrackRecorder.cs) | Grava a partir dos dispositivos que a Detecção encontrou (`MicUsage.DeviceId` para o microfone; com `Audio.FollowAppOutput` ligado, a saída que o rastreador escolhe entre `MicUsage.OutputDeviceIds` / `SoundingOutputDeviceIds` para o loopback). Veja [Áudio](core-audio.md). |
| Testes | [`tests/Earshot.Tests/Detection/DetectionTests.cs`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs), [`Pipeline/MeetingTitleSamplerTests.cs`](../../../../tests/Earshot.Tests/Pipeline/MeetingTitleSamplerTests.cs), testes do engine | Veja [Testes](#testes). |

## Para que serve

> 📖 **Do zero:** [Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md),
> [Registro do Windows](../08-concepts/windows-registry.md), [Interop COM](../08-concepts/com-interop.md) e
> [P/Invoke](../08-concepts/p-invoke.md). A página de fundamentos
> [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) explica o lado do Windows.

O Earshot grava reuniões **sem que ninguém mande**. Ele não tem plug-in no Teams, no Zoom ou no Meet, e não lê
a sua agenda. Ele usa um sinal que todo app de reunião produz: **um app de reunião abre o microfone**. Quando
você entra numa chamada, o Teams (ou o Chrome, no caso do Google Meet, ou o Zoom...) começa a capturar de um microfone; quando você sai,
ele para. O Windows sabe disso e expõe essa informação em dois lugares:

1. **Sessões de áudio**: cada app que abre um fluxo de áudio tem uma *sessão* naquele dispositivo (é o que o mixer de
   volume lista). Uma sessão de captura no estado *Active* num microfone significa "este processo está capturando agora".
2. **O repositório de consentimento de privacidade** no registro: os mesmos dados por trás do ícone de microfone na barra de tarefas
   ("O Teams está usando o seu microfone").

A Detecção transforma esse sinal em decisões:

- **Há uma reunião acontecendo, e em qual app?** Nem todo app que abre o microfone é uma reunião: uma
  ferramenta de ditado, o Gravador de Voz do Windows, o chat de voz de um jogo. Os filtros decidem (`IgnoredApps`, `OnlyApps`).
- **Quando ela começa e termina?** Os microfones caem por um segundo quando você silencia em alguns apps ou troca de headset.
  Um período de tolerância mantém uma reunião numa única transcrição. Um atraso de início opcional ignora um teste de microfone de 3 segundos.
- **Você passou de uma reunião para outra?** Sair de uma chamada do Meet e entrar numa do Teams deve gerar duas
  transcrições, e não uma.
- **Qual microfone a reunião usa, e em qual saída ela toca as outras pessoas?** Para que a gravação use os mesmos (a
  saída só com `Audio.FollowAppOutput` ligado; desligado por padrão, grava-se a saída padrão do Windows).
- **Como a reunião se chama?** A janela do Teams diz "Sprint Review | Microsoft Teams": a transcrição pode se
  chamar `1400-ms-teams-sprint-review.md`.

```mermaid
flowchart LR
    subgraph Windows
        S["sessões de áudio WASAPI<br/>(por microfone e por saída)"]
        R["ConsentStore do registro<br/>\\microphone"]
        W["janelas de nível superior<br/>(títulos)"]
    end
    S --> A[AudioSessionMicUsageSource]
    R --> G[RegistryMicUsageSource]
    A --> C[CompositeMicUsageSource]
    G --> C
    C -->|"lista de MicUsage<br/>a cada PollSeconds"| T[MicActivityTracker]
    T -->|"Started / Ended / Switched<br/>CurrentDeviceId, CurrentOutputDeviceId"| E[RecordingEngine]
    W --> WT[WindowTitleSource]
    T -->|CurrentUsage| MS[MeetingTitleSampler]
    WT --> MS
    MS -->|"MeetingTitle.FromWindowTitle<br/>MostSeen"| E
    E -->|"session.Title"| O["nome da transcrição<br/>e front matter"]
```

---

## MicUsage e IMicUsageSource

[`MicUsage.cs`](../../../../src/Earshot.Core/Detection/MicUsage.cs)

```csharp
public sealed record MicUsage(string Key, string AppName, bool IsPackaged)
{
    public string? DeviceId { get; init; }

    public IReadOnlyList<string> OutputDeviceIds { get; init; } = [];

    public IReadOnlyList<string> SoundingOutputDeviceIds { get; init; } = [];

    public static MicUsage FromExecutablePath(string path) => FromRegistryKey(path.Replace('\\', '#'), isPackaged: false);

    public static MicUsage FromRegistryKey(string key, bool isPackaged) { /* ... */ }

    public string? ExecutablePath => IsPackaged ? null : Key.Replace('#', '\\');
}

public interface IMicUsageSource
{
    IReadOnlyList<MicUsage> GetActive();
}
```

Um `MicUsage` diz "este app está segurando o microfone agora". Ele é um **record**, então duas instâncias com a mesma
`Key`, `AppName`, `IsPackaged` e `DeviceId` são iguais (`OutputDeviceIds` e `SoundingOutputDeviceIds` são listas,
comparadas por referência), e
`usage with { DeviceId = ... }` faz uma cópia com uma propriedade alterada.

| Propriedade | Significado | Exemplo |
|---|---|---|
| `Key` | A identidade no formato do repositório de consentimento do registro: um nome de família de pacote para apps da Store (MSIX), ou o caminho completo do executável com `\` trocado por `#` para apps desktop. | `MSTeams_8wekyb3d8bbwe`; `C:#Program Files#Google#Chrome#Application#chrome.exe` |
| `AppName` | Um nome curto e amigável, usado nos logs, no id da sessão e no nome da pasta (`20261203-090200-ms-teams`), e no `{app}` do nome do arquivo. | `MSTeams`, `chrome`, `ms-teams` |
| `IsPackaged` | Verdadeiro para apps da Store/MSIX. | |
| `DeviceId` | O microfone de que o app captura, **quando conhecido**. Só a fonte de sessões de áudio sabe disso. | `{0.0.1.00000000}.{GUID}` |
| `OutputDeviceIds` | As saídas (alto-falantes, headset) em que o app está tocando **agora** (um fluxo aberto, mesmo silencioso): onde os outros participantes são ouvidos. Vazia quando desconhecida ou quando ele não toca em lugar nenhum; só a fonte de sessões de áudio a preenche, e só com `Audio.FollowAppOutput` ligado. | `[{0.0.0.00000000}.{GUID}]` |
| `SoundingOutputDeviceIds` | As de `OutputDeviceIds` em que o app faz **som** agora (medidor de pico da sessão acima de 0,001): quando ele toca em duas ao mesmo tempo (um toque de chamada nos alto-falantes, a chamada no headset), aquela em que os outros participantes são ouvidos. Preenchida junto com `OutputDeviceIds`. | `[{0.0.0.00000000}.{GUID}]` |
| `ExecutablePath` | Para apps desktop, o caminho reconstruído a partir da chave. Nulo para apps empacotados. | `C:\Program Files\Google\Chrome\Application\chrome.exe` |

Por que as duas fontes usam o formato de chave do registro? Porque a fonte do registro veio primeiro (commit `3bd2d91`,
o primeiro commit), e um formato único permite que os filtros e a fonte composta tratem as duas fontes do mesmo jeito.
`FromExecutablePath` (commit `a1a5445`, "a desktop app known by its executable path") converte um caminho real para
esse formato.

### `FromRegistryKey`

```csharp
string name;
if (isPackaged)
{
    // e.g. "MSTeams_8wekyb3d8bbwe" -> "MSTeams", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" -> "WhatsAppDesktop"
    var withoutPublisher = key.Split('_')[0];
    name = withoutPublisher.Contains('.') ? withoutPublisher[(withoutPublisher.LastIndexOf('.') + 1)..] : withoutPublisher;
}
else
{
    // e.g. "C:#Program Files#Google#Chrome#Application#chrome.exe" -> "chrome"
    var file = key[(key.LastIndexOf('#') + 1)..];
    name = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
}

return new MicUsage(key, string.IsNullOrWhiteSpace(name) ? key : name, isPackaged);
```

- Um **nome de família de pacote** é `<Name>_<PublisherId>`; a parte do nome pode trazer um prefixo do fornecedor com pontos
  (`5319275A.WhatsAppDesktop`). O nome amigável é a última parte separada por ponto antes do `_`.
- O nome de um app desktop é o nome do arquivo executável sem o `.exe`.
- Se isso der uma string vazia, a chave inteira vira o nome (nunca fica vazio).

## RegistryMicUsageSource

[`RegistryMicUsageSource.cs`](../../../../src/Earshot.Core/Detection/RegistryMicUsageSource.cs). Contexto:
[Registro do Windows](../08-concepts/windows-registry.md).

```csharp
private const string MicrophoneKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
```

Em `HKEY_CURRENT_USER\...\ConsentStore\microphone`, o Windows mantém uma subchave por app que pediu o
microfone:

```
microphone\
├── MSTeams_8wekyb3d8bbwe\                         ← um app empacotado: subchave com o nome da família do pacote
│     LastUsedTimeStart = 0x01db...  (QWORD)
│     LastUsedTimeStop  = 0           (QWORD)     ← 0 = em uso agora
└── NonPackaged\
      └── C:#Program Files#Google#Chrome#Application#chrome.exe\
            LastUsedTimeStart = ...
            LastUsedTimeStop  = ...
```

(Valores *ilustrativos*; os horários são números `FILETIME` do Windows: intervalos de 100 ns desde 1601.)

```csharp
public IReadOnlyList<MicUsage> GetActive()
{
    var result = new List<MicUsage>();
    try
    {
        using var root = Registry.CurrentUser.OpenSubKey(MicrophoneKey);
        if (root is null) return result;

        foreach (var name in root.GetSubKeyNames())
        {
            if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
            {
                using var nonPackaged = root.OpenSubKey(name);
                if (nonPackaged is null) continue;

                foreach (var appName in nonPackaged.GetSubKeyNames())
                {
                    using var app = nonPackaged.OpenSubKey(appName);
                    if (app is not null && IsInUse(app))
                    {
                        result.Add(MicUsage.FromRegistryKey(appName, isPackaged: false));
                    }
                }

                continue;
            }

            using var packaged = root.OpenSubKey(name);
            if (packaged is not null && IsInUse(packaged))
            {
                result.Add(MicUsage.FromRegistryKey(name, isPackaged: true));
            }
        }
    }
    catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
    {
        Log.Warning($"Could not read microphone usage from the registry: {ex.Message}");
    }

    return result;
}

internal static bool IsInUse(long? start, long? stop) => start is > 0 && stop is 0;
```

- Toda subchave, exceto `NonPackaged`, é um app empacotado; `NonPackaged` contém uma subchave por executável desktop.
- **Em uso** = começou em algum momento (`LastUsedTimeStart > 0`) e não parou (`LastUsedTimeStop == 0`).
  Quando o app libera o microfone, o Windows grava o horário de parada.
- `ToLong` aceita valores `long` (QWORD) ou `int` (DWORD); qualquer outra coisa é "desconhecido" → não está em uso.
- Toda `RegistryKey` é descartada (`using`). Acesso somente leitura ao seu próprio hive de usuário não exige permissões, mas os erros
  são capturados e registrados mesmo assim.
- Esta fonte **nunca sabe o dispositivo**: `DeviceId` continua nulo e `OutputDeviceIds` / `SoundingOutputDeviceIds`, vazias.

Por que mantê-la, se as sessões são melhores? O comentário XML de `AudioSessionMicUsageSource` diz que os
"usage timestamps are not maintained on some builds" do registro; as duas fontes são combinadas para que cada uma cubra as lacunas da outra.

## AudioSessionMicUsageSource

[`AudioSessionMicUsageSource.cs`](../../../../src/Earshot.Core/Detection/AudioSessionMicUsageSource.cs). Contexto:
[Endpoints e sessões de áudio](../08-concepts/audio-endpoints-and-sessions.md).

> Finds applications capturing from any active microphone by enumerating WASAPI audio sessions (the same
> information the Windows volume mixer uses). Works on every Windows 10/11 build and for every kind of app (Store,
> desktop, browsers), unlike the privacy registry, whose usage timestamps are not maintained on some builds. When
> `readOutputs` says so, the same sessions on the outputs tell where each of those apps plays the other
> participants (`MicUsage.OutputDeviceIds`); otherwise the outputs are not read at all.
> — comentário XML da classe

A classe tem um construtor primário, `AudioSessionMicUsageSource(Func<bool>? readOutputs = null)`: "whether to read
the outputs (asked on every poll; `AudioOptions.FollowAppOutput`). Default: never." (se deve ler as saídas, perguntado
a cada consulta; padrão: nunca). O `RunCommand` passa um lambda que só é verdadeiro com `Audio.FollowAppOutput` e
`Audio.CaptureSystemAudio` ligados e sem `Audio.SystemDevice`.

### Estado

| Campo | Significado |
|---|---|
| `readOutputs` (parâmetro do construtor) | Perguntado a cada consulta se as saídas também devem ser lidas; null = nunca. |
| `SoundPeak` (constante, `0.001f`) | Um pico de sessão acima disso é som, não silêncio (o medidor vai de 0 a 1). |
| `_ownProcessId` | `Environment.ProcessId`: as próprias sessões de captura do Earshot (enquanto ele grava!) não podem contar. |
| `_lastErrorLog` | Para o `LogThrottled`: no máximo um aviso a cada 10 minutos, já que isto roda a cada 2 segundos. |

### `GetActive()` e `CollectActiveSessions`

```csharp
public IReadOnlyList<MicUsage> GetActive()
{
    var result = new Dictionary<int, MicUsage>();
    try
    {
        using var enumerator = new MMDeviceEnumerator();
        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            using (device)
            {
                CollectActiveSessions(device, result);
            }
        }

        if (result.Count > 0 && readOutputs?.Invoke() == true)
        {
            var playing = new List<PlayingSession>();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    CollectPlayingSessions(device, playing);
                }
            }

            return WithOutputs(result, playing, Describe);
        }
    }
    catch (COMException ex)
    {
        LogThrottled($"Could not enumerate microphone sessions: {ex.Message}");
    }

    return result.Values.ToList();
}
```

Todo **endpoint de captura ativo** (todo microfone conectado) é visitado, e não só o padrão: um app de reunião
pode usar o headset enquanto o padrão é o microfone do notebook. O resultado é indexado pelo **id do processo**, então um
processo com sessões em dois microfones é informado uma vez só (com o primeiro dispositivo visto).

Só quando algum app captura o microfone **e** `readOutputs` devolve verdadeiro (`Audio.FollowAppOutput` ligado) os
**endpoints de render** (as saídas) também são visitados: quem toca onde, e quem faz som ali
(veja [`WithOutputs`](#withoutputs-e-collectplayingsessions--onde-o-app-toca) abaixo). Sem ninguém no microfone não há
reunião, e com a opção desligada (o padrão) ninguém precisa das saídas: elas nem são lidas, e `OutputDeviceIds` fica
vazia.

```csharp
private void CollectActiveSessions(MMDevice device, Dictionary<int, MicUsage> result)
{
    try
    {
        var manager = device.AudioSessionManager;
        manager.RefreshSessions();
        var sessions = manager.Sessions;
        for (var i = 0; i < sessions.Count; i++)
        {
            using var session = sessions[i];
            if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession)
            {
                continue;
            }

            var processId = (int)session.GetProcessID;
            if (processId == 0 || processId == _ownProcessId || result.ContainsKey(processId))
            {
                continue;
            }

            if (Describe(processId) is { } usage)
            {
                result[processId] = usage with { DeviceId = device.ID };
            }
        }
    }
    catch (COMException ex)
    {
        LogThrottled($"Could not read sessions of '{device.FriendlyName}': {ex.Message}");
    }
}
```

Linha por linha:

- `device.AudioSessionManager` é o wrapper do NAudio em torno de `IAudioSessionManager2`, ativado naquele endpoint.
  `RefreshSessions()` pede ao Windows um `IAudioSessionEnumerator` novo.
- Uma sessão tem um estado: **Inactive** (o app abriu um fluxo, mas não está capturando), **Active** (capturando agora)
  ou **Expired**. Só *Active* conta. É isso que torna esta fonte precisa: um app que apenas tem o
  microfone configurado não está "usando" o microfone.
- `IsSystemSoundsSession`: a sessão especial dos sons do sistema do Windows, nunca uma reunião.
- `GetProcessID` (`IAudioSessionControl2::GetProcessId`): qual processo é dono da sessão. 0 significa uma sessão não
  ligada a um processo. O nosso próprio processo é pulado.
- `Describe(processId)` transforma um id de processo num `MicUsage`, e então `with { DeviceId = device.ID }` registra
  **qual microfone** — a informação que permite ao gravador gravar o microfone do app de reunião (commit
  `73aeb10`, "WASAPI detection now reports which microphone the app captures from").
- Cada objeto de sessão é descartado (`using var session`): cada um encapsula interfaces COM.

### `WithOutputs` e `CollectPlayingSessions` — onde o app toca

`CollectPlayingSessions(device, playing)` lê as sessões de uma saída exatamente como `CollectActiveSessions` lê as de um
microfone (ativas, não a sessão dos sons do sistema, não o processo 0, não o próprio Earshot), mas só junta um
`PlayingSession(ProcessId, DeviceId, Sounding)`: "este processo tem um fluxo aberto nesta saída agora, mesmo que
silencioso, e está (ou não) fazendo som ali". `Sounding` vem de `IsSounding(session)`: o medidor de pico da sessão
(`AudioMeterInformation.MasterPeakValue`, o que o mixer de volume mostra) acima de `SoundPeak` (0,001); uma
`COMException` ao lê-lo conta como silêncio. Depois uma função pura liga esses registros aos apps que capturam:

```csharp
internal readonly record struct PlayingSession(int ProcessId, string DeviceId, bool Sounding);

internal static IReadOnlyList<MicUsage> WithOutputs(
    IReadOnlyDictionary<int, MicUsage> capturing,
    IEnumerable<PlayingSession> playing,
    Func<int, MicUsage?> describe)
{
    var known = capturing.ToDictionary(pair => pair.Key, pair => (MicUsage?)pair.Value);
    var outputs = new Dictionary<string, (List<string> All, List<string> Sounding)>(StringComparer.OrdinalIgnoreCase);
    foreach (var (processId, deviceId, sounding) in playing)
    {
        if (!known.TryGetValue(processId, out var usage))
        {
            usage = describe(processId);
            known[processId] = usage;
        }

        if (usage is null || !capturing.Values.Any(app => string.Equals(app.Key, usage.Key, StringComparison.OrdinalIgnoreCase)))
        {
            continue;
        }

        if (!outputs.TryGetValue(usage.Key, out var devices))
        {
            devices = ([], []);
            outputs[usage.Key] = devices;
        }

        AddOnce(devices.All, deviceId);
        if (sounding)
        {
            AddOnce(devices.Sounding, deviceId);
        }
    }

    return capturing.Values
        .Select(app => outputs.TryGetValue(app.Key, out var devices)
            ? app with { OutputDeviceIds = devices.All, SoundingOutputDeviceIds = devices.Sounding }
            : app)
        .ToList();

    static void AddOnce(List<string> devices, string deviceId) { /* add unless already there, case ignored */ }
}
```

- O processo que toca muitas vezes **não** é o que captura: o novo Teams captura e toca a partir de processos
  WebView2 diferentes, o Chrome toca a partir do seu serviço de áudio. Por isso um processo que toca pertence a um app
  que captura quando `Describe` lhe dá a mesma `Key` (caminho do executável ou pacote), e não o mesmo id de processo.
- `known` guarda as descrições: um processo que captura nunca é descrito de novo, e qualquer outro, uma vez por
  consulta.
- Cada app recebe as suas saídas na ordem em que foram vistas, sem duplicatas (ids comparados sem diferenciar
  maiúsculas), e, à parte, aquelas em que ele faz som: uma saída conta como sonora quando qualquer processo do app faz
  som ali. Qual delas gravar é escolha do rastreador ([`PickOutput`](#update-now-active--a-máquina-de-estados)).
- `internal static` com `describe` passado de fora, para que o teste injete processos e dispositivos falsos
  (`Outputs_are_matched_to_the_capturing_app_by_executable`): outro processo do Teams tocando nos fones é ligado ao
  Teams, um player de música nos alto-falantes não é, um app que não toca em lugar nenhum fica com a lista vazia, e só
  os fones, onde um processo do Teams faz som, estão em `SoundingOutputDeviceIds`.

### `Describe(processId)` — id do processo → app

```csharp
using var process = Process.GetProcessById(processId);

// Process.MainModule needs full access and fails for protected processes (games with
// anti-cheat, elevated apps); QueryFullProcessImageName only needs limited access.
var path = GetExecutablePath(processId) ?? process.ProcessName + ".exe";

// Apps built on WebView2 (new WhatsApp, new Teams, ...) capture audio from a shared
// msedgewebview2.exe process: report the app that owns it instead.
if (IsGenericHost(path) && FindOwnerApp(processId) is { } owner)
{
    path = owner;
}

return MicUsage.FromExecutablePath(path);
```

Dois problemas resolvidos aqui, cada um com o seu commit:

1. **Ler o caminho de outro processo.** `Process.MainModule.FileName` exige `PROCESS_QUERY_INFORMATION` e
   `PROCESS_VM_READ`, que o Windows nega para processos protegidos e elevados. Aí um jogo iniciado pela Steam ficava
   sem caminho, e a regra de ignorar `steam` (que casa com a pasta de instalação `Steam\steamapps\...`) não tinha como se aplicar.
   O commit `ce7aa76` passou a usar `QueryFullProcessImageName`, que só exige `PROCESS_QUERY_LIMITED_INFORMATION`
   (`0x1000`). Se até isso falhar, usa-se `ProcessName + ".exe"` (só o nome do arquivo, sem pasta).
2. **Hosts do WebView2.** Apps construídos sobre o Microsoft Edge WebView2 (novo Teams, novo WhatsApp) rodam o conteúdo web em
   processos filhos chamados `msedgewebview2.exe`, e a sessão de áudio pertence a esse filho. As sessões eram rotuladas
   como "msedgewebview2" e a regra de ignorar `whatsapp` não conseguia casar. O commit `012a9de` sobe pela cadeia de pais até
   o app dono (`ms-teams.exe`, `WhatsApp.Root.exe`).

`ArgumentException` (o processo terminou nesse meio-tempo) e `InvalidOperationException` dão `null`: a sessão é
pulada desta vez.

### `FindOwnerApp`, `GetParentProcessId`, `GetExecutablePath` — as chamadas Win32

```csharp
internal static string? FindOwnerApp(int processId)
{
    var current = processId;
    for (var depth = 0; depth < MaxParentDepth; depth++)
    {
        var parent = GetParentProcessId(current);
        if (parent is not { } parentId || parentId == 0 || parentId == current) return null;

        var path = GetExecutablePath(parentId);
        if (path is null) return null;

        if (!IsGenericHost(path)) return path;

        current = parentId;
    }

    return null;
}
```

Até `MaxParentDepth = 8` pais. Processos do WebView2 podem ser aninhados (um renderizador sob um processo de navegador sob
o app), então a subida continua enquanto o pai ainda for `msedgewebview2.exe`.

```csharp
internal static int? GetParentProcessId(int processId)
{
    using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
    if (handle.IsInvalid) return null;

    var info = new ProcessBasicInformation();
    var status = NtQueryInformationProcess(handle, 0, ref info, Marshal.SizeOf<ProcessBasicInformation>(), out _);
    return status == 0 ? (int)info.InheritedFromUniqueProcessId : null;
}
```

- `OpenProcess(0x1000, ...)` retorna um `SafeProcessHandle` (commit `a1a5445`: "process handles are SafeHandles"),
  que se fecha sozinho no `Dispose`, mesmo que aconteça uma exceção.
- `NtQueryInformationProcess` com a classe `0` (`ProcessBasicInformation`) é a chamada do ntdll, documentada mas interna,
  que retorna uma estrutura `PROCESS_BASIC_INFORMATION`. A struct privada `ProcessBasicInformation` espelha
  o layout dela: seis campos do tamanho de um ponteiro; o sexto, `InheritedFromUniqueProcessId`, é o id do pai. O status `0`
  é `STATUS_SUCCESS`.
- O id do pai pode estar desatualizado: se o pai terminou, o Windows pode ter reaproveitado o id. As verificações `parentId == 0`
  e `parentId == current` interrompem os laços óbvios; o limite de profundidade interrompe o resto.

```csharp
internal static string? GetExecutablePath(int processId)
{
    using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
    if (handle.IsInvalid) return null;

    var buffer = new char[MaxPathLength];
    var size = (uint)buffer.Length;
    return QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
}
```

`MaxPathLength = 32768` caracteres: o caminho mais longo que o Windows pode dar (caminhos longos incluídos). Na entrada, `size` é
o tamanho do buffer; na saída, o número de caracteres escritos. O `WindowTitleSource` reaproveita este método.

As declarações de P/Invoke (veja [P/Invoke](../08-concepts/p-invoke.md)):

```csharp
[DllImport("ntdll.dll")]
private static extern int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, ref ProcessBasicInformation information, int length, out int returnLength);

[DllImport("kernel32.dll", SetLastError = true)]
private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);
```

| Membro pequeno | O que faz |
|---|---|
| `GenericHosts = ["msedgewebview2.exe"]` | Os executáveis que hospedam o áudio de outros apps. |
| `IsGenericHost(path)` | Compara o nome do arquivo, sem diferenciar maiúsculas de minúsculas. |
| `LogThrottled(message)` | Registra um aviso só se o último foi há mais de 10 minutos. |

## CompositeMicUsageSource

No fim de `AudioSessionMicUsageSource.cs`:

```csharp
public sealed class CompositeMicUsageSource(params IMicUsageSource[] sources) : IMicUsageSource
{
    public IReadOnlyList<MicUsage> GetActive() =>
        sources.SelectMany(source => source.GetActive())
            .GroupBy(usage => usage.AppName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
}
```

A união de várias fontes: um app informado pelas duas conta uma vez só (mesmo `AppName`, ignorando maiúsculas e minúsculas). **A ordem
importa**: o `RunCommand` passa a fonte de sessões primeiro, então, quando as duas informam `chrome`, a entrada mantida é a
**que tem `DeviceId`** (e as suas `OutputDeviceIds` / `SoundingOutputDeviceIds`). O `GroupBy` mantém a ordem da primeira aparição, então os apps da fonte de sessões também vêm primeiro
na lista — e o rastreador inicia uma sessão para o **primeiro** app relevante.

> ⚠️ **Atenção.** As duas fontes nem sempre dão o mesmo nome a um app. O novo Teams é `MSTeams` no
> registro (a família do pacote), mas `ms-teams` na fonte de sessões (o executável). As duas entradas então sobrevivem
> à união. Isso não causa dano no caso normal (elas aparecem e desaparecem juntas), e a entrada da fonte de sessões
> vem primeiro.

## MicActivityTracker

[`MicActivityTracker.cs`](../../../../src/Earshot.Core/Detection/MicActivityTracker.cs) — o cérebro da
detecção. O comentário XML resume bem: *"Turns periodic microphone-usage snapshots into session start/end
events, applying the ignore/only filters and a grace period so short mic drops (mute, device switch) do not split
a meeting in two, and an optional start delay so a mic test does not start one. Pure logic: no I/O, easy to
test."* Ele recebe o horário como parâmetro (`now`) e nunca lê um relógio: é por isso que os testes unitários dele conseguem encenar
cenários inteiros de minutos em microssegundos.

### MicActivityEvent

```csharp
public enum MicActivityEvent
{
    None,
    Started,
    Ended,

    /// <summary>The app that started the session let go of the mic while another one holds it: a new meeting.</summary>
    Switched,
}
```

### Estado

| Campo / propriedade | Significado |
|---|---|
| `_ignored`, `_only` | Padrões sem espaços nas pontas e não vazios de `IgnoredApps` / `OnlyApps`. |
| `_grace` | `GraceSeconds`: quanto tempo uma liberação precisa durar para encerrar a sessão. |
| `_start` | `StartSeconds`: quanto tempo um app precisa segurar o microfone antes de uma sessão começar. |
| `_ownExecutable` | O caminho do próprio executável do Earshot (`Environment.ProcessPath`), nunca relevante. |
| `_firstSeen` | Quando um app relevante foi visto pela primeira vez sem nenhuma sessão ativa (para o atraso de início). |
| `_lastSeen` | A última vez em que **qualquer** app relevante foi visto (para o fim). |
| `_currentLastSeen` | A última vez em que **o app da sessão** foi visto (para a troca). |
| `IsActive` | Há uma sessão acontecendo. |
| `CurrentApp` | O `AppName` do app que iniciou a sessão. |
| `CurrentUsage` | O último `MicUsage` desse app (o amostrador de títulos lê as janelas dele). |
| `CurrentDeviceId` | O microfone que esse app usa, sempre atualizado. |
| `CurrentOutputDeviceId` | A saída em que esse app toca os outros participantes, sempre atualizada (`PickOutput`); a última é mantida enquanto o app não toca em lugar nenhum. Sempre null com `Audio.FollowAppOutput` desligado, já que as saídas não são lidas. |
| `OutputSettle` (estático, 5 s) | Quanto tempo o app precisa fazer som só em outra das saídas em que toca antes de a gravação passar para ela: uma notificação nos alto-falantes num momento quieto da chamada não a move. |
| `_outputCandidate`, `_outputCandidateSince` | A outra saída em que o app faz som, e desde quando (para o `OutputSettle`). Zerados quando uma sessão começa, troca ou termina. |
| `ReleasedAt` | Quando o microfone foi usado pela última vez, definido só com `Ended` (null nos outros casos): o motor termina a reunião ali com `Trigger.CutAfterRelease` ligado. |

`Configure(...)` substitui os filtros, a tolerância e o atraso de início. O engine o chama quando o arquivo de configuração
mudou (`LiveConfig` troca a seção `Trigger`; o laço percebe com `ReferenceEquals(trigger, _options.Trigger)`).
O estado é mantido, então um novo atraso de início vale para a **próxima** sessão (teste
`A_start_delay_set_while_running_applies_to_the_next_session`).

### `IsRelevant(usage)` — os filtros

```csharp
public bool IsRelevant(MicUsage usage)
{
    if (_ownExecutable is not null && usage.ExecutablePath is { } path &&
        string.Equals(path, _ownExecutable, StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    if (_ignored.Any(ignored => Matches(usage, ignored)))
    {
        return false;
    }

    return _only.Count == 0 || _only.Any(only => Matches(usage, only));
}
```

Três regras, nesta ordem: nunca o próprio Earshot; nunca um app ignorado; e, se `OnlyApps` estiver definido, só esses.
(O Earshot é excluído três vezes: pelo id do processo na fonte de sessões, pelo executável aqui e pela entrada padrão
`"earshot"` de `IgnoredApps`.)

### `Matches` e a comparação por início de palavra

```csharp
public static bool Matches(MicUsage usage, string pattern) =>
    ContainsWord(usage.AppName, pattern) || ContainsWord(usage.Key, pattern) || AppNames.AreSameApp(usage.AppName, pattern);

internal static bool ContainsWord(string text, string pattern)
{
    for (var i = text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(pattern, i + 1, StringComparison.OrdinalIgnoreCase))
    {
        if (IsWordStart(text, i)) return true;
    }

    return false;
}

/// <summary>Start of the text, after a separator or digit/letter change, or a camel-case hump ("MS|Teams", "Whats|App").</summary>
private static bool IsWordStart(string text, int index)
{
    if (index == 0) return true;

    var previous = text[index - 1];
    var current = text[index];
    if (!char.IsLetterOrDigit(previous) || !char.IsLetterOrDigit(current) || char.IsDigit(previous) != char.IsDigit(current))
    {
        return true;
    }

    return char.IsUpper(current) &&
           (char.IsLower(previous) || (index + 1 < text.Length && char.IsLower(text[index + 1])));
}
```

Um padrão casa com o nome do app **ou com a chave** (o caminho completo, para apps desktop), mas só **no início de uma
palavra**. Todas as ocorrências são testadas, e não só a primeira. Uma posição é início de palavra quando:

1. é o início do texto; ou
2. o caractere anterior é um separador (`\`, `#`, `-`, `_`, `.`, espaço...); ou
3. a classe do caractere muda entre dígito e letra (`left4|dead2`); ou
4. é uma "corcova" de camel case: uma letra maiúscula depois de uma minúscula (`Whats|App`, `Sound|Recorder`), ou uma
   letra maiúscula que começa uma palavra capitalizada depois de outras maiúsculas (`MS|Teams`: o `T` é seguido pelo `e`
   minúsculo).

Qualquer nome de um app conhecido casa também com os outros nomes dele (`AppNames.AreSameApp`). O Windows informa o novo
Teams duas vezes, pelo processo (`ms-teams`) e pelo pacote (`MSTeams`): ignorar só um deles continuaria gravando o outro.

| Texto | Padrão | Casa? | Por quê |
|---|---|---|---|
| `MSTeams` | `teams` | sim | o `T` começa "Teams" (o próximo caractere, `e`, é minúsculo) |
| `MSTeams` | `steam` | **não** | `S` depois de `M`, os dois maiúsculos, o próximo `T` maiúsculo: não é início de palavra |
| `ms-teams` | `teams` | sim | depois do `-` |
| `steamwebhelper` | `steam` | sim | início do texto |
| `left4dead2` | `dead` | sim | dígito → letra |
| `Discord` | `cord` | não | `c` depois de `s`, os dois minúsculos |
| `zoom` | `ZOOM` | sim | sem diferenciar maiúsculas de minúsculas |

Por quê, segundo o commit `e4925b2` (02/12/2026): *"IgnoredApps/OnlyApps entries matched anywhere in the app name or
path, so the "steam" entry the README recommends also matched "WindowsApps\MSTeams_...\ms-teams.exe" and new Teams
was never recorded."* A tabela de solução de problemas do README ainda recomenda `steam` para ignorar jogos da Steam; agora ela
cobre `E:\Steam\steamapps\...\left4dead2.exe` e `steamwebhelper.exe`, mas não o Teams (teste
`Steam_in_the_ignore_list_does_not_hide_teams`).

### `Update(now, active)` — a máquina de estados

```csharp
public MicActivityEvent Update(DateTimeOffset now, IReadOnlyList<MicUsage> active)
{
    var relevant = active.Where(IsRelevant).ToList();

    if (relevant.Count > 0)
    {
        _lastSeen = now;
        if (!IsActive)
        {
            _firstSeen ??= now;
            if (now - _firstSeen < _start)
            {
                return MicActivityEvent.None;
            }

            _firstSeen = null;
            IsActive = true;
            Follow(relevant, now);
            return MicActivityEvent.Started;
        }
```

**Início.** Algum app relevante segura o microfone e não há sessão ativa: lembra quando isso começou (`_firstSeen ??=`
mantém a primeira vez). Até passarem `StartSeconds`, nada acontece. Então a sessão fica ativa e
segue o **primeiro** app relevante. Com `StartSeconds = 0` (padrão), o primeiro retrato já a inicia.

```csharp
        if (relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } current)
        {
            _currentLastSeen = now;
            CurrentUsage = current[0];

            // The app may move to another microphone mid-meeting (chosen in its settings, headset connected).
            if (current.Select(u => u.DeviceId).FirstOrDefault(id => id is not null) is { } deviceId)
            {
                CurrentDeviceId = deviceId;
            }

            // And to another output (speakers to headset).
            CurrentOutputDeviceId = PickOutput(current, CurrentOutputDeviceId, now);

            return MicActivityEvent.None;
        }
```

**Em andamento.** O app da sessão continua lá: atualiza a última vez em que foi visto e o `MicUsage` dele, e **atualiza o
microfone** se alguma fonte souber qual é. Uma fonte que não sabe (o registro) mantém o último dispositivo conhecido
(teste `Follows_the_triggering_app_to_another_microphone`). O mesmo vale para a **saída**, via `PickOutput` (abaixo;
teste `Follows_the_triggering_app_to_another_output`). O engine então compara `CurrentDeviceId` e
`CurrentOutputDeviceId` (via `AppOutput`, null a menos que `Audio.FollowAppOutput` esteja ligado) com os dispositivos
que estão sendo gravados e chama `FollowDevices` (acompanhar o microfone: commit `0d850aa`).

```csharp
        // Only other apps hold the mic. Within the grace period it may still be a mic drop of the
        // current app; after it, the user left that meeting and joined another one.
        if (_currentLastSeen is { } currentLastSeen && now - currentLastSeen >= _grace)
        {
            Follow(relevant, now);
            return MicActivityEvent.Switched;
        }

        return MicActivityEvent.None;
    }
```

**Troca.** Outros apps relevantes seguram o microfone, mas não o app da sessão. Se isso já durou
`GraceSeconds`, o usuário saiu da primeira reunião e está em outra: `Switched`. O engine encerra a primeira
sessão e inicia uma nova para o novo app (commit `e4925b2`: *"instead of appending the second meeting to the
first transcript"*).

```csharp
    _firstSeen = null; // released before the start delay: a mic test, not a meeting
    if (IsActive && _lastSeen is { } lastSeen && now - lastSeen >= _grace)
    {
        IsActive = false;
        CurrentApp = null;
        CurrentUsage = null;
        CurrentDeviceId = null;
        CurrentOutputDeviceId = null;
        _outputCandidate = null;
        _lastSeen = null;
        _currentLastSeen = null;
        return MicActivityEvent.Ended;
    }

    return MicActivityEvent.None;
}
```

**Fim.** Nenhum app relevante segura o microfone. Um atraso de início pendente é cancelado (um teste de microfone de 3 s com
`StartSeconds = 6` nunca inicia nada; teste `A_mic_test_shorter_than_the_start_delay_never_starts_a_session`).
Se uma sessão está ativa e o microfone está livre há `GraceSeconds`, a sessão termina e tudo é
zerado.

```csharp
private void Follow(IReadOnlyList<MicUsage> relevant, DateTimeOffset now)
{
    CurrentApp = relevant[0].AppName;
    CurrentUsage = relevant[0];
    CurrentDeviceId = relevant.Select(u => u.DeviceId).FirstOrDefault(id => id is not null);
    _outputCandidate = null;
    CurrentOutputDeviceId = PickOutput(relevant.Where(u => string.Equals(u.AppName, CurrentApp, StringComparison.OrdinalIgnoreCase)).ToList(), current: null, now);
    _currentLastSeen = now;
}
```

> ⚠️ **Atenção.** `Follow` pega o primeiro `DeviceId` conhecido entre **todos** os apps relevantes, e não só o de `relevant[0]`.
> Se o primeiro app vier do registro (sem dispositivo) e um segundo app relevante tiver dispositivo, a sessão
> gravaria o microfone do segundo app. Na prática, a fonte de sessões vem primeiro (veja
> [CompositeMicUsageSource](#compositemicusagesource)), então `relevant[0]` normalmente tem o seu próprio dispositivo.
> A saída, por outro lado, só é tirada das entradas do app da sessão (teste
> `Remembers_the_output_of_the_triggering_app`: a reunião fica com a saída do Chrome, não com a de uma ferramenta de
> ditado ignorada, e a perde quando termina).

```csharp
private string? PickOutput(IReadOnlyList<MicUsage> app, string? current, DateTimeOffset now)
{
    var outputs = Distinct(app.SelectMany(u => u.OutputDeviceIds));
    var sounding = Distinct(app.SelectMany(u => u.SoundingOutputDeviceIds));
    if (current is null || !outputs.Contains(current, StringComparer.OrdinalIgnoreCase))
    {
        // The first choice, or the app left the output being recorded (the user picked another one in it).
        _outputCandidate = null;
        return outputs.Count switch
        {
            0 => current,
            1 => outputs[0],
            _ => sounding.FirstOrDefault() ?? current,
        };
    }

    if (sounding.Count == 0 || sounding.Contains(current, StringComparer.OrdinalIgnoreCase))
    {
        _outputCandidate = null;
        return current;
    }

    // Plays on the current output too, but sounds only on another one: move only if that lasts.
    var candidate = sounding[0];
    if (!string.Equals(candidate, _outputCandidate, StringComparison.OrdinalIgnoreCase))
    {
        _outputCandidate = candidate;
        _outputCandidateSince = now;
        return current;
    }

    if (now - _outputCandidateSince < OutputSettle)
    {
        return current;
    }

    _outputCandidate = null;
    return candidate;

    static List<string> Distinct(IEnumerable<string> ids) => ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
```

Em qual saída a reunião toca? Um app pode ter fluxos abertos em duas saídas ao mesmo tempo (um toque de chamada ou
notificações nos alto-falantes, a chamada no headset), então ter um fluxo não basta; fazer som
(`SoundingOutputDeviceIds`) decide:

| Situação | Escolha |
|---|---|
| Ainda não há saída atual, ou o app **não toca mais** na atual (o usuário escolheu outra saída nele) | Uma saída: essa, na hora. Várias: a primeira em que ele faz som, senão a atual (no início null: a saída padrão do Windows é gravada enquanto isso, teste `Playing_on_two_outputs_the_one_with_sound_is_chosen`). Nenhuma: a atual. Teste `Leaving_the_recorded_output_moves_at_once`. |
| O app ainda toca na saída atual e faz som nela também, ou não faz som em lugar nenhum | A atual. |
| O app ainda toca na saída atual mas faz som **só em outra** | Mantida até a mesma outra saída ter feito som sozinha por `OutputSettle` (5 s) seguidos; então a gravação passa para ela. Um som curto (uma notificação num momento quieto da chamada) não a move (teste `A_short_sound_on_another_output_does_not_move_the_recording`). |
| O app não toca em lugar nenhum agora (ninguém está falando e ele fechou o fluxo) | A atual: o app provavelmente vai voltar para ela. |

No `Ended`, ela volta a ser null. Tudo isso só roda com `Audio.FollowAppOutput` ligado: senão a fonte não lê as saídas,
todas as listas ficam vazias e `CurrentOutputDeviceId` continua null.

### A máquina de estados como diagrama

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Waiting: app relevante visto (StartSeconds > 0)
    Idle --> Active: app relevante visto (StartSeconds = 0) / Started
    Waiting --> Idle: nenhum app relevante (teste de microfone)
    Waiting --> Active: segurou ≥ StartSeconds / Started
    Active --> Active: app da sessão visto (atualiza o microfone e a saída)
    Active --> OthersOnly: só outros apps relevantes
    OthersOnly --> Active: app da sessão volta antes da tolerância
    OthersOnly --> Active: app da sessão sumiu ≥ tolerância / Switched (app novo)
    Active --> Released: nenhum app relevante
    OthersOnly --> Released: nenhum app relevante
    Released --> Active: app da sessão volta antes da tolerância
    Released --> OthersOnly: outro app aparece antes da tolerância
    Released --> Idle: livre ≥ tolerância / Ended
```

`Waiting`, `OthersOnly` e `Released` não são guardados como nomes; são combinações dos campos acima
(`_firstSeen` definido; `_currentLastSeen` antigo; nenhum app relevante no retrato).

### Uma linha do tempo

Com os padrões (`PollSeconds = 2`, `StartSeconds = 0`, `GraceSeconds = 20`), tempos *ilustrativos*:

| t (s) | Retrato (relevantes) | Evento | Por quê |
|---|---|---|---|
| 0 | — | None | ocioso |
| 2 | chrome | **Started** (app chrome) | primeiro app relevante |
| 4–60 | chrome | None | em andamento |
| 62 | chrome, MSTeams | None | a pré-entrada do Teams abre o microfone; o app da sessão continua lá |
| 64 | MSTeams | None | o chrome sumiu, mas só há 2 s |
| 66–80 | MSTeams | None | o chrome foi visto pela última vez em 62, há menos de 20 s |
| 82 | MSTeams | **Switched** (app MSTeams) | o chrome sumiu há 82 − 62 = 20 s enquanto o Teams segura o microfone |
| 84–300 | MSTeams | None | |
| 302–318 | — | None | liberado, esperando a tolerância |
| 320 | — | **Ended** | livre há 320 − 300 = 20 s |

Este é o cenário do teste `Leaving_one_meeting_and_joining_another_starts_a_new_session`.

### Como o engine reage

O laço do engine ([`RecordingEngine.MicActivityLoopAsync`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.cs),
explicado em [Pipeline](core-pipeline.md)):

```csharp
var change = tracker.Update(now, _micSource.GetActive());
if (change is MicActivityEvent.Ended or MicActivityEvent.Switched)
{
    _skipCurrentMeeting = false; // a discarded meeting is over (or another one began)
}

switch (change)
{
    case MicActivityEvent.Started:
        Log.Info(EngineEvents.SessionStarting(tracker.CurrentApp));
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.Ended:
        Log.Info("Microphone released. Ending session.");
        EndSession(discardIfShort: true);
        break;
    case MicActivityEvent.Switched:
        Log.Info($"Microphone now in use by '{tracker.CurrentApp}' only. Ending the session and starting a new one.");
        EndSession(discardIfShort: true);
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.None when tracker.IsActive && _current is null && now - _lastStartFailure >= RetryDelay:
        // A previous start failed (e.g. device busy): try again.
        StartMeetingSession(tracker);
        break;
    case MicActivityEvent.None:
        FollowDevices(tracker.CurrentDeviceId, AppOutput(tracker));
        break;
}

SampleTitle(now, tracker.CurrentUsage);
```

Pontos que vale notar:

- O rastreador diz "há uma reunião ativa"; o **engine** decide se grava. Um início pode ser recusado (em pausa,
  o usuário descartou esta reunião, o dispositivo falhou). O caso `None when tracker.IsActive && _current is null`
  tenta de novo a cada 30 s. É esse mesmo caso que inicia uma nova sessão logo depois de uma suspensão: o engine encerrou a
  reunião na suspensão, mas o rastreador ainda vê o app segurando o microfone.
- Uma sessão que terminou com menos de `MinSessionSeconds` (60 s) e sem capturas de tela é apagada (`discardIfShort`).
- O microfone e a saída só são seguidos quando nada mais aconteceu naquela consulta (`FollowDevices` não faz nada
  sem um gravador, e ignora um dispositivo desconhecido ou que não mudou).
- `AppOutput(tracker)` é `tracker.CurrentOutputDeviceId` só com `Audio.FollowAppOutput` ligado (lido a cada
  consulta), senão null: aí a saída nunca é seguida e o gravador fica com a padrão do Windows.

---

## MeetingTitle

[`MeetingTitle.cs`](../../../../src/Earshot.Core/Detection/MeetingTitle.cs) — estática, `partial` (por causa das
expressões regulares geradas por source generator). Introduzida pelo commit `1a876cd` (04/12/2026), *"Name each transcript after its
meeting when the app shows the meeting's name"*.

### Constantes e listas

| Membro | Valor | Finalidade |
|---|---|---|
| `MaxLength` | 80 | Um nome mais longo que isso é cortado. |
| `MaxSlugLength` | 50 | O slug mais longo para nomes de arquivo. |
| `Browsers` | chrome, msedge, firefox, brave, opera, vivaldi, arc, iexplore | Nomes de app que são navegadores: as janelas deles mostram o título da **aba ativa**. |
| `Generic` | "Microsoft Teams", "Teams", "Chat", "Activity", "Atividade", "Calendar", "Calendário", ... "New tab", "Nova guia", "Untitled", "Sem título" | Nomes que são seções de app ou nomes de app, nunca uma reunião (em inglês e em português). |
| `MeetingViews` | "Meeting compact view", "Compact meeting view" e duas formas em português | Rótulos de uma visualização de reunião do Teams, seguidos do nome da reunião. |

As expressões regulares geradas por source generator (`[GeneratedRegex]` cria o código de comparação em tempo de compilação, o que é
mais rápido e funciona com trimming):

| Regex | Padrão | Remove / detecta |
|---|---|---|
| `AppSuffix` | `\s+[\|\-–—]\s+(Microsoft\s?Teams\|Teams\|Google Chrome\|Microsoft\s?Edge\|...\|Webex)\s*$` | Um "` | Microsoft Teams`", "` - Google Chrome`"... no fim |
| `MeetPrefix` | `^Meet\s*[-–—:]\s*` | O prefixo "`Meet - `" do Google Meet |
| `MeetCode` | `^[a-z]{3}-[a-z]{4}-[a-z]{3}$` | Um código do Meet como `abc-defg-hij` (não é um nome) |
| `UnreadCount` | `^\(\d+\)\s*` | Um contador de não lidas "`(2) `" |
| `BrowserTabCount` | `\s+and\s+\d+\s+other\s+(tabs?\|pages?)\s*$` e a forma em português | O "` and 2 other pages`" do Edge |

### `FromWindowTitle(app, windowTitle)` passo a passo

```csharp
if (string.IsNullOrWhiteSpace(windowTitle)) return null;

var title = Normalize(windowTitle);
var isBrowser = Browsers.Any(b => string.Equals(app, b, StringComparison.OrdinalIgnoreCase));
if (isBrowser)
{
    var isMeeting = MeetPrefix().IsMatch(title) ||
                    title.Contains("Microsoft Teams", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("Zoom", StringComparison.OrdinalIgnoreCase);
    if (!isMeeting)
    {
        return null; // any other tab (mail, docs...) says nothing about the meeting
    }
}
```

1. **Normalizar**: remove caracteres invisíveis (espaços de largura zero `U+200B`–`U+200F`, `U+2060`, o BOM `U+FEFF`) e
   transforma todo tipo de espaço em branco num espaço simples. O comentário explica: *"Edge writes "Microsoft​ Edge" with a
   zero-width space"*; sem isso, a regex do sufixo não casaria.
2. **Navegadores**: o título da janela de um navegador é o título da **aba ativa**. Enquanto você está numa chamada do Meet, pode
   estar olhando o seu e-mail. Só contam as abas que parecem uma reunião: Google Meet ("Meet - ..."), Teams na web
   ou Zoom na web. "Inbox (3) - Gmail - Google Chrome" não dá nada.

```csharp
// Strip "... | Microsoft Teams", "... - Google Chrome" and the like, possibly several.
for (var previous = ""; previous != title;)
{
    previous = title;
    title = AppSuffix().Replace(title, "").Trim();
    title = BrowserTabCount().Replace(title, "").Trim();
}

title = MeetPrefix().Replace(title, "").Trim();
title = UnreadCount().Replace(title, "").Trim();
```

3. **Remover sufixos até nada mais mudar**: "Kickoff do projeto | Microsoft Teams - Google Chrome" perde
   "- Google Chrome" na primeira rodada e "| Microsoft Teams" na segunda. Depois, o prefixo do Meet e um contador de
   não lidas.

```csharp
// Teams joins parts with " | ". A section first ("Chat | Ana Silva", "Calendar | Calendar") is the main
// window showing a chat or a page, not a meeting; a meeting view first is followed by the meeting's name.
var parts = title.Split(" | ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
if (parts.Count > 1 && MeetingViews.Contains(parts[0]))
{
    parts.RemoveAt(0);
}

var part = parts.FirstOrDefault();
if (part is null || Generic.Contains(part) || MeetingViews.Contains(part) || MeetCode().IsMatch(part) || part.Length < 3)
{
    return null;
}

return part.Length <= MaxLength ? part : part[..MaxLength].TrimEnd();
```

4. **Só a primeira parte conta.** A janela principal do Teams diz "Chat | Ana Silva | Microsoft Teams" quando mostra um chat.
   A primeira parte, "Chat", é genérica → null. **É por isso que os chats são rejeitados**: o nome da pessoa é a segunda
   parte, e a segunda parte nunca é olhada. Uma janela de reunião diz "Sprint Review | Microsoft Teams" (primeira parte
   = a reunião) ou "Meeting compact view | Sprint Review | Microsoft Teams" (o rótulo da visualização é pulado).
5. Rejeita nomes genéricos, rótulos de visualização, códigos do Meet e qualquer coisa com menos de 3 caracteres. Corta em 80 caracteres.

| Título da janela | App | Resultado |
|---|---|---|
| `Sprint Review \| Microsoft Teams` | ms-teams | `Sprint Review` |
| `(2) Daily do time \| Microsoft Teams` | ms-teams | `Daily do time` |
| `Chat \| Ana Silva \| Microsoft Teams` | ms-teams | null (um chat) |
| `Calendar \| Calendar \| Microsoft Teams` | ms-teams | null (uma página do app) |
| `Meeting compact view \| Sprint Review \| Microsoft Teams` | ms-teams | `Sprint Review` |
| `Meet - Planejamento Q1 - Google Chrome` | chrome | `Planejamento Q1` |
| `Meet – abc-defg-hij - Google Chrome` | chrome | null (um código) |
| `Inbox (3) - Gmail - Google Chrome` | chrome | null (não é uma aba de reunião) |
| `Meet - Revisão do contrato and 2 other pages - Microsoft​ Edge` | msedge | `Revisão do contrato` |
| `Zoom Meeting` | Zoom | null (genérico) |

(Tudo do teste `Reads_the_meeting_name_from_a_window_title`.)

### `MostSeen(titles)` e `Slug(title)`

```csharp
public static string? MostSeen(IEnumerable<string> titles) =>
    titles.Select((t, i) => (t, i))
        .GroupBy(x => x.t, StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(g => g.Count())
        .ThenBy(g => g.Min(x => x.i))
        .Select(g => g.First().t)
        .FirstOrDefault();
```

O nome visto mais vezes, ignorando maiúsculas e minúsculas; em caso de empate, o visto **primeiro** (`Min(x => x.i)` é o índice da
primeira aparição do grupo). A grafia retornada é a primeira vista naquele grupo.

`Slug` transforma um nome num pedaço seguro para nome de arquivo: "Reunião de Alinhamento: Q1" → `reuniao-de-alinhamento-q1`.

```csharp
foreach (var c in title.Normalize(NormalizationForm.FormD))
{
    if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;

    if (char.IsAsciiLetterOrDigit(c))
    {
        builder.Append(char.ToLowerInvariant(c));
    }
    else if (builder.Length > 0 && builder[^1] != '-')
    {
        builder.Append('-');
    }
}

var slug = builder.ToString().Trim('-');
if (slug.Length > MaxSlugLength)
{
    slug = slug[..MaxSlugLength];
    var cut = slug.LastIndexOf('-');
    slug = (cut > 20 ? slug[..cut] : slug).Trim('-');
}
```

- `Normalize(FormD)` separa "ã" em "a" + um til combinante (uma *non-spacing mark*), que então é descartado: os acentos
  desaparecem. (Mais em [Normalização de texto e busca](../08-concepts/text-normalization-and-search.md).)
- Só letras e dígitos ASCII são mantidos, em minúsculas; qualquer sequência de outros caracteres vira um único `-`.
- Mais longo que 50: corta em 50 e depois volta até o último `-`, se isso mantiver mais de 20 caracteres, para que uma palavra não seja cortada
  ao meio (teste `Long_titles_are_cut_at_a_word`).

`FileNameTemplate.Render` chama `Slug` para o token `{title}` e remove o token junto com o separador quando o
slug está vazio: `{time:HHmm}-{app}-{title}` dá `1400-ms-teams-sprint-review` ou só `1400-ms-teams`.

## IMeetingTitleSource e WindowTitleSource

[`WindowTitleSource.cs`](../../../../src/Earshot.Core/Detection/WindowTitleSource.cs)

```csharp
public interface IMeetingTitleSource
{
    IReadOnlyList<string> WindowTitles(MicUsage app);
}
```

A interface permite que os testes forneçam títulos falsos (`FakeTitles` em `MeetingTitleSamplerTests`).

```csharp
public IReadOnlyList<string> WindowTitles(MicUsage app)
{
    var titles = new List<string>();
    var paths = new Dictionary<uint, string?>();
    EnumWindows((window, _) =>
    {
        if (!IsWindowVisible(window)) return true;

        var length = GetWindowTextLength(window);
        if (length == 0) return true;

        GetWindowThreadProcessId(window, out var processId);
        if (!paths.TryGetValue(processId, out var path))
        {
            path = AudioSessionMicUsageSource.GetExecutablePath((int)processId);
            paths[processId] = path;
        }

        if (path is not null && Belongs(app, path))
        {
            var text = new StringBuilder(length + 1);
            if (GetWindowText(window, text, text.Capacity) > 0)
            {
                titles.Add(text.ToString());
            }
        }

        return true;
    }, IntPtr.Zero);
    return titles;
}
```

- `EnumWindows` chama um callback uma vez por **janela de nível superior** da área de trabalho. Retornar `true` significa "continue".
  O callback é uma lambda C# convertida num ponteiro de função nativo durante a chamada
  ([P/Invoke](../08-concepts/p-invoke.md)).
- Janelas invisíveis e janelas sem título são puladas.
- `GetWindowThreadProcessId` dá o processo da janela; o caminho do executável dele é buscado uma vez por processo
  (cache `paths`), com a mesma chamada de acesso limitado da fonte de sessões.
- `GetWindowText` com um buffer de `length + 1` (espaço para o nulo final).

```csharp
internal static bool Belongs(MicUsage app, string processPath) =>
    app.ExecutablePath is { } executable
        ? string.Equals(executable, processPath, StringComparison.OrdinalIgnoreCase)
        : string.Equals(Path.GetFileNameWithoutExtension(processPath), app.AppName, StringComparison.OrdinalIgnoreCase);
```

Um app desktop é dono de uma janela quando os caminhos são iguais. Um app empacotado (sem caminho) é dono dela quando o nome do executável
é igual ao nome do app (`MSTeams` ↔ `MSTeams.exe`).

> 💡 **Por que a subida pelo WebView2 também importa aqui.** Para o novo Teams, a fonte de sessões informa o **dono**
> `ms-teams.exe`, e não o filho `msedgewebview2.exe` que captura. As janelas da reunião pertencem ao `ms-teams.exe`, então
> o `Belongs` as encontra.

## MeetingTitleSampler

[`Pipeline/MeetingTitleSampler.cs`](../../../../src/Earshot.Core/Pipeline/MeetingTitleSampler.cs) — `internal`,
criado uma vez pelo engine com o seu `IMeetingTitleSource` (nulo quando o engine não tem um, como na maioria dos testes).
Extraído do engine pelo commit `75483ef` ("the meeting name read by a sampler").

```csharp
internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

private readonly List<string> _samples = [];
private DateTimeOffset _last = DateTimeOffset.MinValue;

public void Reset()
{
    _samples.Clear();
    _last = DateTimeOffset.MinValue;
}

public IReadOnlyList<string>? Read(DateTimeOffset now, MicUsage? app)
{
    if (source is null || app is null || now - _last < Interval) return null;

    _last = now;
    IReadOnlyList<string> windows;
    try
    {
        windows = source.WindowTitles(app);
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ExternalException)
    {
        return null;
    }

    return windows.Select(w => MeetingTitle.FromWindowTitle(app.AppName, w)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

public string? Add(IReadOnlyList<string> titles)
{
    _samples.AddRange(titles);
    return MeetingTitle.MostSeen(_samples);
}
```

- `Read` limita a uma vez a cada 10 segundos, lê as janelas do app, converte cada título, mantém os nomes não nulos,
  cada nome uma vez por leitura. Erros do Win32 dão null ("não foi possível ler").
- `Add` acumula todas as leituras da reunião e retorna o nome visto mais vezes.
- `Reset` (chamado por `StartSession` a cada nova reunião) esquece a reunião anterior e faz o próximo `Read`
  acontecer na hora (teste `A_new_meeting_reads_the_windows_again_at_once`).

Por que "visto mais vezes" e não "visto por último"? Os títulos de janela mudam durante uma reunião: um chat abre por cima, uma apresentação é
compartilhada, a janela é renomeada. O comentário da classe: *"keeps the name seen most often (window titles change: a chat
opens, a slide is shared)"*. O commit `1a876cd` foi "tested for real with a window titled 'Revisão do contrato |
Microsoft Teams' holding the microphone (renamed to a chat midway)": a transcrição manteve o nome da reunião.

O `SampleTitle` do engine guarda o melhor nome em `session.Title` (e salva o `session.json`) só quando ele muda.

---

## E se...?

| Situação | O que acontece | Onde |
|---|---|---|
| Você testa o seu microfone por 3 s nas configurações do Teams | Com `StartSeconds = 0`: uma sessão começa e dura < 60 s, então é apagada no fim (`MinSessionSeconds`). Com `StartSeconds = 6`: nada começa. | `Update`, `RecordingEngine.Finish` |
| Você silencia num app de reunião que libera o microfone quando está mudo | A sessão continua ativa por `GraceSeconds` (20 s). Tire o mudo dentro desse tempo e nada muda; fique mudo por mais tempo e a reunião termina (e uma nova começa quando você tira o mudo). | ramo de fim do `Update` |
| Uma ferramenta de ditado (Handy, Typeless) abre o microfone | Ignorada por padrão (`IgnoredApps` contém `handy`, `typeless`, `SpeechUXWiz`, `WindowsSoundRecorder`, `VoiceRecorder`, `earshot`). | `IsRelevant` |
| Um jogo da Steam com chat de voz | Gravado, a menos que você adicione `steam` a `IgnoredApps` (o README recomenda); a fonte de sessões lê o caminho com acesso limitado, então até jogos protegidos casam. | `Describe`, `Matches` |
| Dois apps seguram o microfone quando uma sessão começa | O primeiro da lista ganha (apps da fonte de sessões primeiro, depois os que só aparecem no registro). | `Follow` |
| Você sai de uma chamada do Meet no Chrome e entra no Teams | Depois de `GraceSeconds` só com o Teams: `Switched`, duas transcrições. | ramo de troca do `Update` |
| O app de reunião passa para outro microfone | `CurrentDeviceId` muda → o engine chama `SwitchMicrophone`. | `Update`, `FollowDevices` |
| O app de reunião troca para outra saída (alto-falantes → headset) | Só com `Audio.FollowAppOutput` ligado: a sessão dele aparece na nova saída → `CurrentOutputDeviceId` muda → o engine chama `SwitchOutput`. Tocar em duas saídas (um toque de chamada, notificações) mantém a atual, a menos que o app faça som só na outra por `OutputSettle` (5 s); não tocar em lugar nenhum mantém a última. Desligado (o padrão): as saídas não são lidas, e o gravador fica na saída padrão do Windows. | `WithOutputs`, `PickOutput`, `FollowDevices` |
| O processo termina entre a enumeração das sessões e o `Describe` | `ArgumentException` → aquela sessão é pulada nesta consulta. | `Describe` |
| O caminho de um processo não pode ser lido nem com acesso limitado | O nome cai para `ProcessName + ".exe"`, sem pasta: regras de ignorar baseadas no caminho (`steam` na pasta) não têm como casar. | `Describe` |
| O serviço de áudio está reiniciando (erros COM) | Registrado no máximo uma vez a cada 10 minutos; o retrato fica vazio naquela consulta (contado como "liberado"). | `LogThrottled` |
| A chave do registro não existe | Lista vazia. | `RegistryMicUsageSource.GetActive` |
| O próprio Earshot grava | As sessões dele são puladas (id do próprio processo, próprio executável, padrão `earshot`). | três lugares |
| A reunião está num navegador e você muda para a aba do e-mail | O título da janela agora é o da aba do e-mail: nenhum nome daquela amostra; o nome visto mais vezes sobrevive. | `FromWindowTitle`, `MostSeen` |
| Em pausa / reunião descartada | O rastreador continua rastreando; o engine se recusa a iniciar. Depois de `Ended` ou `Switched`, a marca de descarte é limpa. | laço do engine |
| `IgnoredApps` mudou no `config.json` com o gravador rodando | Aplicado na próxima consulta via `Configure`. `PollSeconds` e `Mode` precisam de reinício. | `MicActivityLoopAsync` |

## Configurações que afetam este módulo

| Chave | Padrão | Validação | Efeito | Ao vivo? |
|---|---|---|---|---|
| `Trigger.Mode` | `MicActivity` | enum | `Continuous` pula a detecção por completo (grava em trechos). | Só com reinício |
| `Trigger.PollSeconds` | 2 | 1–60 | Com que frequência as fontes são lidas (o período do `PeriodicTimer`). | Só com reinício |
| `Trigger.StartSeconds` | 0 | 0–600 | Atraso de início; os primeiros segundos de uma reunião não são gravados. | Próxima sessão |
| `Trigger.GraceSeconds` | 20 | 0–600 | Tempo de liberação antes de `Ended`; ausência do app da sessão antes de `Switched`. | Próxima consulta |
| `Trigger.CutAfterRelease` | false | — | `Ended` termina a reunião em `ReleasedAt` em vez de agora. | Próxima consulta |
| `Trigger.MinSessionSeconds` | 60 | ≥ 0 | Sessões mais curtas e sem capturas de tela são apagadas (engine). | Próximo fim de sessão |
| `Trigger.IgnoredApps` | `earshot, handy, typeless, SpeechUXWiz, WindowsSoundRecorder, VoiceRecorder` | — | Padrões de início de palavra no nome do app ou na chave. | Próxima consulta |
| `Trigger.OnlyApps` | vazio | — | Quando definido, só estes apps iniciam sessões. | Próxima consulta |
| `Audio.MicDevice` | vazio | — | Quando definido, o `DeviceId` detectado é ignorado pelo gravador. | Próxima reunião |
| `Audio.SystemDevice` | vazio | — | Quando definido, as saídas não são lidas (`readOutputs` é falso) e o gravador mantém a saída fixada. | Próxima reunião |
| `Audio.FollowAppOutput` | `false` | — | Ligado: a fonte lê as saídas (`OutputDeviceIds`, `SoundingOutputDeviceIds`), o rastreador escolhe uma e o engine a grava e acompanha (`AppOutput`). Desligado: nada disso; grava-se a saída padrão do Windows. Também precisa de `Audio.CaptureSystemAudio`. | Próxima consulta |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | tokens | Onde entra o nome da reunião. | Próxima transcrição |

> ⚠️ **Atenção.** Os comentários XML de `IgnoredApps` e `OnlyApps` no `EarshotOptions.cs` ainda dizem
> "substring match"; desde o commit `e4925b2`, a comparação é no **início de uma palavra**, como diz o README.

## Testes

| Classe / método de teste | Arquivo | O que prova |
|---|---|---|
| `MicUsageTests.Derives_friendly_names` | [`Detection/DetectionTests.cs`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs) | `MSTeams_8wekyb3d8bbwe` → MSTeams, `5319275A.WhatsAppDesktop_...` → WhatsAppDesktop, `...#chrome.exe` → chrome. |
| `MicUsageTests.Non_packaged_keys_map_to_executable_paths` | idem | `#` ↔ `\`; apps empacotados não têm caminho. |
| `MicUsageTests.In_use_only_when_started_and_not_stopped` | idem | A regra do registro `start > 0 && stop == 0`. |
| `MicUsageSourceTests.Composite_merges_sources_without_duplicates` | idem | `chrome` vindo de duas fontes (caminhos diferentes, maiúsculas/minúsculas) conta uma vez. |
| `MicUsageSourceTests.Describes_a_running_process_by_its_executable`, `Unknown_process_ids_are_skipped`, `Resolves_executable_path_with_limited_access` | idem | `Describe` / `GetExecutablePath` no próprio processo de teste e num id inexistente. |
| `MicUsageSourceTests.Finds_the_parent_process`, `A_child_process_leads_back_to_its_parent` | idem | `NtQueryInformationProcess` dá o pai real de um filho `cmd.exe`; `FindOwnerApp` retorna o caminho do executor de testes. |
| `MicUsageSourceTests.Recognizes_generic_webview_hosts`, `A_desktop_app_is_known_by_its_executable_path` | idem | `msedgewebview2.exe` é um host; `FromExecutablePath` é igual a `FromRegistryKey` com `#`. |
| `MicUsageSourceTests.Audio_session_enumeration_does_not_throw` | idem | A enumeração real do WASAPI funciona na máquina (lista vazia é aceita). |
| `MicUsageSourceTests.Outputs_are_matched_to_the_capturing_app_by_executable` | idem | `WithOutputs`: outro processo do Teams tocando nos fones (e num monitor) dá essas saídas ao Teams, sem duplicatas (ignorando maiúsculas), e só os fones, onde ele faz som, como `SoundingOutputDeviceIds`; a saída de um player de música não vai para ninguém; o Zoom, que não toca em lugar nenhum, fica com a lista vazia; cada processo é descrito no máximo uma vez. |
| `MicActivityTrackerTests` (20 testes) | idem | Início/fim com tolerância; quedas curtas; apps ignorados; o próprio processo; `OnlyApps`; dispositivo lembrado e seguido; saída lembrada e seguida (`Remembers_the_output_of_the_triggering_app`, `Follows_the_triggering_app_to_another_output`: a saída de outro app, um toque de chamada em duas saídas e um momento sem tocar em lugar nenhum não a mudam); tocando em duas saídas, escolhe-se a que tem som, null até lá (`Playing_on_two_outputs_the_one_with_sound_is_chosen`); um som curto em outra saída não a muda, `OutputSettle` de som só ali muda (`A_short_sound_on_another_output_does_not_move_the_recording`); sair da saída gravada muda na hora (`Leaving_the_recorded_output_moves_at_once`); tolerância zero; atraso de início (e alterado ao vivo, e teste de microfone mais curto que ele); `steam` vs Teams; tabela de início de palavra; troca entre reuniões; uma queda curta enquanto outro app segura o microfone não causa troca. |
| `MeetingTitleTests` | idem | A tabela de títulos de janela acima; slugs (acentos, espaços, `???`, null); títulos longos cortados numa palavra; visto mais vezes; `Belongs`. |
| `MeetingTitleSamplerTests` (4 testes) | [`Pipeline/MeetingTitleSamplerTests.cs`](../../../../tests/Earshot.Tests/Pipeline/MeetingTitleSamplerTests.cs) | Limite de 10 segundos; null sem fonte/app/janelas legíveis (um `Win32Exception(5)` = acesso negado); o visto mais vezes é mantido até o `Reset`; o `Reset` lê de novo na hora. |
| `RecordingEngineLifecycleTests.Switching_from_one_meeting_app_to_another_writes_two_transcripts` | [`Pipeline/RecordingEngineLifecycleTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineLifecycleTests.cs) | `Switched` de ponta a ponta pelo engine. |
| `RecordingEngineMicrophoneTests` | [`Pipeline/RecordingEngineMicrophoneTests.cs`](../../../../tests/Earshot.Tests/Pipeline/RecordingEngineMicrophoneTests.cs) | O microfone (e, com `Audio.FollowAppOutput` ligado, a saída) detectados chegam ao gravador, e uma troca de qualquer um deles vira `SwitchMicrophone` / `SwitchOutput` na mesma sessão. Com a opção desligada a saída fica null e nunca é trocada (`By_default_the_other_participants_come_from_the_Windows_default_output_as_always`). |

## Autoavaliação

1. Por que o Earshot prefere as sessões de áudio ao registro, e por que ele ainda lê o registro?
   <details><summary>Resposta</summary>As sessões funcionam em todo build do Windows 10/11 e para todo tipo de app, e
   dizem qual microfone o app usa. Os timestamps do registro não são mantidos em alguns builds, mas ele
   é uma segunda opinião: a fonte composta faz a união.</details>
2. O novo Teams captura a partir de um processo `msedgewebview2.exe`. Como o Earshot acaba com "ms-teams"?
   <details><summary>Resposta</summary>`Describe` vê um host genérico e chama `FindOwnerApp`, que sobe a
   cadeia de pais com `NtQueryInformationProcess` (até 8 níveis) até um executável que não seja
   `msedgewebview2.exe`.</details>
3. Com `IgnoredApps = ["steam"]`, `C:\Program Files\WindowsApps\MSTeams_...\ms-teams.exe` é ignorado? Por quê?
   <details><summary>Resposta</summary>Não. Em `MSTeams`, o `S` de "steam" vem depois de um `M` maiúsculo e é seguido por
   um `T` maiúsculo: não é início de palavra. Em `ms-teams.exe`, "steam" não aparece. Só inícios de palavra casam.</details>
4. `GraceSeconds = 20`. O Chrome iniciou a sessão e foi visto pela última vez em t = 100 s; daí em diante só o Teams segura
   o microfone. O que acontece nas consultas de t = 110 s e t = 120 s?
   <details><summary>Resposta</summary>Em 110 s: `None` (o Chrome sumiu há só 10 s, pode ser uma queda do microfone). Em 120 s:
   `Switched` — 120 − 100 = 20 s ≥ tolerância; o engine encerra a sessão do Chrome e inicia uma nova para o Teams.</details>
5. Por que o `MeetingTitle` olha só a primeira parte `" | "` de um título do Teams?
   <details><summary>Resposta</summary>O Teams põe a página primeiro: uma janela de chat é "Chat | Ana Silva | Microsoft
   Teams". Olhar a primeira parte rejeita o chat ("Chat" é genérico) sem nunca tomar o nome da pessoa
   como nome de reunião.</details>
6. Num navegador, quais abas podem dar nome a uma reunião?
   <details><summary>Resposta</summary>Só títulos com o prefixo "Meet - " do Google Meet, ou que contenham "Microsoft
   Teams" ou "Zoom". Qualquer outra aba (e-mail, documentos) dá null.</details>
7. Por que o `MicActivityTracker` recebe `now` em vez de ler `DateTimeOffset.Now`?
   <details><summary>Resposta</summary>Para ser lógica pura: os testes passam o horário que quiserem e encenam minutos de
   cenário instantaneamente, e o engine passa o horário do seu `TimeProvider` (que os testes também podem simular, por exemplo para
   simular uma suspensão).</details>
