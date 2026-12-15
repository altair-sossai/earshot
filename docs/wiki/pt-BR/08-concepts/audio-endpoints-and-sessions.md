# Endpoints e sessões de áudio

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** no Windows, um *endpoint* é um dispositivo de áudio do jeito que o usuário o vê (um microfone,
> um par de fones de ouvido), e uma *sessão* é o uso que um aplicativo faz desse endpoint — as linhas do mixer de
> volume —, e é assim que o Earshot sabe que um app de reunião está usando um microfone neste momento.

## O problema que resolve

O Earshot precisa responder a duas perguntas sem nenhuma ajuda dos apps de reunião:

1. **Quais dispositivos existem, e quais são os padrões?** Para gravar o microfone certo e os alto-falantes certos.
2. **Qual aplicativo está capturando de um microfone neste momento?** É isso que dispara uma reunião.

O modelo Core Audio do Windows responde às duas. Os endpoints descrevem o hardware; as sessões descrevem quais
processos o usam.

## Analogia

> 💡 **Analogia.** Uma sala de impressoras compartilhada num escritório. Cada impressora é um **endpoint** (tem um
> nome, um id e uma configuração de "impressora padrão" por função de usuário). Cada pessoa que mandou um trabalho
> para uma impressora tem uma **sessão** naquela impressora: dá para ver quem é, e se o trabalho dela está
> imprimindo agora (*ativo*) ou esperando (*inativo*). Onde a analogia falha: sessões de áudio também têm um volume
> próprio, e uma pessoa (processo) pode ter sessões em vários dispositivos ao mesmo tempo.

## Como funciona

### Endpoints

```mermaid
flowchart TB
    H["Headset USB (um dispositivo físico)"] --> R["Endpoint de render<br/>'Headphones (Jabra)'<br/>id {0.0.0.00000000}.{...}"]
    H --> C["Endpoint de captura<br/>'Headset Microphone (Jabra)'<br/>id {0.0.1.00000000}.{...}"]
    L["Chip de áudio do notebook"] --> R2["Render: 'Speakers'"]
    L --> C2["Captura: 'Microphone Array'"]
```

(Nomes *ilustrativos*.) Cada endpoint tem:

- um **fluxo de dados** (data flow): *render* (reproduz) ou *capture* (grava);
- um **id**: uma string que continua a mesma entre reinicializações — ids de render começam com `{0.0.0.`, ids de
  captura com `{0.0.1.`;
- um **nome amigável** (friendly name);
- um **estado**: ativo, desabilitado, ausente, desconectado.

### Endpoints padrão por função

O Windows mantém um endpoint padrão por fluxo **e por função** (role): *console*, *multimedia*, *communications*.
"Dispositivo Padrão" (Default Device) nas configurações de Som define console + multimedia; "Dispositivo de
Comunicação Padrão" (Default Communication Device) define communications. Apps de chamada costumam usar o
dispositivo de comunicação.

### Sessões

Quando um app abre um stream num endpoint (em modo compartilhado), o stream entra numa **sessão de áudio** —
normalmente uma por processo por endpoint. Uma sessão tem:

| Propriedade | Valores |
|---|---|
| Estado | **Inactive** (inativa): o stream existe, mas não está rodando · **Active** (ativa): pelo menos um stream está rodando · **Expired** (expirada): não existe mais |
| Id do processo | O dono (`IAudioSessionControl2::GetProcessId`); 0 quando ela abrange vários processos |
| Sons do sistema | Verdadeiro para a sessão especial de sons do Windows |
| Nome de exibição, ícone, volume | O que o mixer de volume mostra |

As sessões são listadas por meio de `IAudioSessionManager2` (ativado num endpoint) → `IAudioSessionEnumerator` →
`IAudioSessionControl` / `IAudioSessionControl2`.

### Um exemplo prático: uma chamada no Teams com um headset

(retrato *ilustrativo* do que a verificação periódica do Earshot vê)

| Endpoint de captura | Processo da sessão | Estado | Veredito do Earshot |
|---|---|---|---|
| Headset Microphone (Jabra) | `ms-teams.exe` (pid 12345) | Active | **app de reunião neste microfone** |
| Headset Microphone (Jabra) | `earshot.exe` (o próprio pid) | Active | ignorado (o próprio processo) |
| Microphone Array (notebook) | `chrome.exe` | Inactive | ignorado (não está capturando) |
| Microphone Array (notebook) | sons do sistema | — | ignorado |

Resultado: `MicUsage(Key = "C:#Program Files#WindowsApps#MSTeams_...#ms-teams.exe", AppName = "ms-teams", DeviceId =
"{0.0.1.00000000}.{jabra}")`. O motor inicia uma sessão gravando **o microfone do Jabra** e, por padrão, fazendo
loopback da saída padrão do Windows.

Com `Audio.FollowAppOutput` ligado, como um app captura, os endpoints de render também são lidos, com o medidor de
pico de cada sessão (ela está fazendo som agora?):

| Endpoint de render | Processo da sessão | Estado | Pico | Veredito do Earshot |
|---|---|---|---|---|
| Headphones (Jabra) | `msedgewebview2.exe` do Teams (pid 12400) | Active | 0.21 | **o Teams toca e faz som aqui** (descrito como `ms-teams.exe`, o mesmo app do processo que captura) |
| Speakers (notebook) | `spotify.exe` | Active | 0.35 | ignorado (não é um app que captura) |

O `MicUsage` então também tem `OutputDeviceIds = ["{0.0.0.00000000}.{jabra}"]` e `SoundingOutputDeviceIds =
["{0.0.0.00000000}.{jabra}"]`, e o loopback é feito **dos fones do Jabra**, e não dos alto-falantes do notebook, que
podem ser o padrão do Windows.

### A outra visão: o consent store

As configurações de privacidade guardam um registro paralelo no registro do Windows
(`HKCU\...\CapabilityAccessManager\ConsentStore\microphone`): por app, `LastUsedTimeStart` e `LastUsedTimeStop`;
`Stop = 0` significa "usando agora". É ele que alimenta o ícone de microfone da barra de tarefas. Ele identifica o
app, mas não o endpoint. Veja [Registro do Windows](windows-registry.md) e
[Áudio do Windows e WASAPI § 7](../02-fundamentals/02-windows-audio-and-wasapi.md#7-o-repositório-de-consentimento-de-privacidade).

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`AudioDevices`](../03-modules/core-audio.md#audiodevices) | Lista os endpoints ativos; encontra um pelo id, por parte do nome amigável, ou o padrão (communications para microfones, multimedia para saídas). |
| [`DualTrackRecorder`](../03-modules/core-audio.md#dualtrackrecorder) | Captura um endpoint de captura (`me.wav`) e faz loopback de um endpoint de render (`others.wav`): o microfone do app de reunião (e, com `Audio.FollowAppOutput` ligado, a saída dele), acompanhados quando ele muda; senão (ou enquanto desconhecidos), o padrão nessas funções, acompanhado quando muda. |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) | Enumera as sessões de todos os endpoints de captura ativos, fica com as *Active* que não são sons do sistema nem o Earshot, e informa app + id do endpoint; com `Audio.FollowAppOutput` ligado, depois as sessões de todos os endpoints de render ativos, para informar onde cada um desses apps toca (`OutputDeviceIds`) e faz som (`SoundingOutputDeviceIds`, pelo medidor de pico da sessão). |
| [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) | Lê o consent store como uma segunda opinião. |
| [`MicActivityTracker`](../03-modules/core-detection.md#micactivitytracker) | Transforma os retratos das sessões em início / fim / troca de reunião, e acompanha os endpoints do app (`CurrentDeviceId`, `CurrentOutputDeviceId`). |
| `DevicesCommand`, assistente de configuração inicial, página Gravação do app | Mostram os endpoints ao usuário (`earshot devices`). |

## 🧪 Experimente

Liste todos os endpoints ativos e as sessões deles, como faz a detecção do Earshot. Salve como `sessions.cs` e rode
`dotnet run sessions.cs` (.NET 10 ou posterior; ele baixa o NAudio 3.3.0, a versão que o Earshot usa):

```csharp
#:package NAudio.Wasapi@3.3.0
using System.Diagnostics;
using NAudio.CoreAudioApi;

using var enumerator = new MMDeviceEnumerator();
foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
{
    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
    {
        using (device)
        {
            Console.WriteLine($"{flow} | {device.FriendlyName} | {device.ID}");
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            for (var i = 0; i < manager.Sessions.Count; i++)
            {
                using var session = manager.Sessions[i];
                var pid = (int)session.GetProcessID;
                string name;
                try { name = pid == 0 ? "-" : Process.GetProcessById(pid).ProcessName; } catch (ArgumentException) { name = "(exited)"; }
                Console.WriteLine($"    {session.State,-30} pid {pid,6} {name}{(session.IsSystemSoundsSession ? " [system sounds]" : "")}");
            }
        }
    }
}
```

Rode uma vez com tudo parado e depois durante uma chamada de teste: a sessão do app de reunião num endpoint de
captura passa para `AudioSessionStateActive`.

## Para ir mais fundo

- 📚 [Dispositivos de endpoint de áudio](https://learn.microsoft.com/windows/win32/coreaudio/audio-endpoint-devices) (Microsoft Learn)
- 📚 [Funções de dispositivo](https://learn.microsoft.com/windows/win32/coreaudio/device-roles)
- 📚 [Sessões de áudio](https://learn.microsoft.com/windows/win32/coreaudio/audio-sessions)
- 📚 [IAudioSessionControl2::GetProcessId](https://learn.microsoft.com/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessioncontrol2-getprocessid)
- 📚 [Áudio do Windows e WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md) — a página de fundamentos desta wiki.

## Autoavaliação

1. Quantos endpoints um headset USB com microfone costuma criar, e de quais fluxos?
   <details><summary>Resposta</summary>Dois: um endpoint de render (os fones) e um endpoint de captura (o microfone).</details>
2. Por que o Earshot olha as sessões de **todos** os microfones ativos, e não só do padrão?
   <details><summary>Resposta</summary>O app de reunião pode capturar de um microfone que não é o padrão (escolhido
   nas configurações do próprio app); o Earshot precisa perceber a reunião e gravar esse microfone.</details>
3. Qual a diferença entre uma sessão *inativa* e uma *ativa*?
   <details><summary>Resposta</summary>Inativa: o app tem um stream no endpoint, mas não está rodando esse stream.
   Ativa: um stream está rodando, o app está capturando agora.</details>
4. Que função o Earshot usa para o microfone padrão, e por quê?
   <details><summary>Resposta</summary>Communications: é o dispositivo que os apps de chamada usam por padrão, então é
   o microfone de reunião mais provável quando o dispositivo do próprio app é desconhecido.</details>
5. O que o consent store oferece que as sessões não oferecem, e o que falta nele?
   <details><summary>Resposta</summary>Ele dá o mesmo sinal que o ícone de microfone da barra de tarefas usa, pela
   identidade do app, nas versões do Windows em que ele é mantido; falta nele o endpoint (qual microfone) e o id do
   processo.</details>
