# Processo e thread

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um *processo* é um programa em execução com a sua própria memória, e uma *thread* é um caminho de
> execução dentro dele; um processo tem uma ou mais threads, que compartilham a memória dele.

## O problema que resolve

Um computador roda muitos programas ao mesmo tempo, e um programa muitas vezes precisa fazer várias coisas ao mesmo
tempo. O Earshot precisa capturar áudio continuamente, conferir o microfone a cada 2 segundos, transcrever uma reunião
terminada e responder a um clique no seu ícone perto do relógio — tudo sem que uma dessas coisas congele as outras.

Daí vêm duas necessidades:

- **Isolamento entre programas.** Um travamento ou um bug num programa não pode corromper outro. Isso é o *processo*.
- **Trabalho paralelo dentro de um programa.** Várias atividades precisam avançar ao mesmo tempo e compartilhar dados.
  Isso é a *thread*.

## Analogia

> 💡 **Analogia.** Um processo é uma oficina com as suas próprias ferramentas, materiais e uma porta trancada. As
> threads são os trabalhadores dentro dela: todos usam as mesmas ferramentas e materiais. Duas oficinas não podem
> mexer nos materiais uma da outra; para cooperar, elas precisam mandar mensagens pela porta (veja
> [Comunicação entre processos](inter-process-communication.md)).
>
> Onde a analogia falha: trabalhadores de verdade veem o que os outros fazem. Threads não: duas threads podem alterar o
> mesmo objeto no mesmo instante sem "se verem", a menos que o código as faça entrar em acordo (um lock).

## Como funciona

### Um processo

Quando o Windows inicia um programa, ele cria um **processo**. O processo ganha:

- um **espaço de endereçamento virtual** privado (a sua memória; outro processo não consegue lê-la diretamente);
- uma tabela de **handles**: números que se referem a objetos do kernel que ele abriu (arquivos, eventos, mutexes,
  outros processos);
- um **access token** (como quem ele roda);
- um id (**PID**), uma linha de comando, variáveis de ambiente e um diretório atual;
- pelo menos uma **thread**, que começa a rodar no ponto de entrada do programa.

Quando o processo termina — normalmente, por um travamento ou morto — o Windows libera a sua memória e **fecha todos
os seus handles**. O Earshot depende muito desse último ponto (mutexes nomeados desaparecem, arquivos de trava são
apagados, um job mata os filhos).

Um processo pode iniciar outro: o novo é um **processo filho**. No Windows, um filho não é morto quando o pai termina,
a menos que os dois tenham combinado isso (um [job object](job-objects.md)).

### Uma thread

Uma **thread** tem a sua própria pilha (variáveis locais, endereços de retorno) e os seus próprios valores de
registradores, mas compartilha o heap do processo (todos os objetos). O **escalonador** do Windows escolhe quais
threads rodam em quais núcleos da CPU, por alguns milissegundos de cada vez, e pode interromper uma thread entre
quaisquer duas instruções de máquina.

```mermaid
flowchart TB
    subgraph P["Processo: earshot.exe (PID 4120, ilustrativo)"]
        H["Heap: RecordingEngine, opções, sessões..."]
        T1["Thread: principal"] --- H
        T2["Thread: worker do pool"] --- H
        T3["Thread: 'Earshot tray' (STA)"] --- H
        T4["Thread: captura WASAPI"] --- H
    end
    subgraph Q["Processo: earshot-app.exe"]
        H2["Heap: view models..."]
        U1["Thread: interface WPF"] --- H2
    end
    P -. "só por objetos do kernel e arquivos" .- Q
```

### Tipos de thread no .NET

| Tipo | Criada por | Observações |
|---|---|---|
| Thread principal | O Windows, na partida do processo | Roda o `Main` (ou as instruções de nível superior do `Program.cs`). |
| Thread dedicada | `new Thread(...)` | Você controla o nome, o apartment (STA/MTA) e se ela é uma thread de *segundo plano*. |
| Thread do thread pool | `Task.Run`, timers, continuações de `await`, `RegisterWaitForSingleObject` | Reaproveitadas; não as bloqueie por muito tempo. |
| Threads nativas | Bibliotecas nativas (whisper.cpp, sherpa-onnx, a pilha de áudio) | Não são gerenciadas pelo .NET; podem chamar de volta código .NET. |

Uma thread de **segundo plano** (`IsBackground = true`) não mantém o processo vivo: quando a última thread de primeiro
plano termina, o processo sai e as threads de segundo plano são paradas. As threads do pool são de segundo plano.

### Exemplo completo: o gravador do Earshot durante uma reunião

A lista real de threads no `earshot.exe run --background` enquanto uma reunião é gravada e a anterior está sendo
transcrita (tirada do código; a quantidade de threads do pool e nativas varia):

| Thread | Origem no código | Por que existe |
|---|---|---|
| Principal | `Program.cs` → `RunCommand.RunEngineAsync` | Inicia tudo e depois aguarda o motor. |
| Laço do motor (pool) | `RecordingEngine.MicActivityLoopAsync` | Um tick de `PeriodicTimer` a cada 2 s. |
| Worker (pool) | `RecordingEngine.WorkerLoopAsync` via `Task.Run` | Transcreve a fila, uma reunião por vez. |
| "Earshot tray" | `StaMessageLoop` no `TrayIcon` | O Windows Forms precisa de uma thread STA com um laço de mensagens. |
| "Earshot screenshots" | `StaMessageLoop` no `ScreenshotHotkey` | Recebe a mensagem `WM_HOTKEY`. |
| Threads de captura | `WasapiCapture`, `WasapiLoopbackCapture` do NAudio | Entregam buffers de áudio a cada 100 ms. |
| Threads de inferência | whisper.cpp, sherpa-onnx | `SherpaThreads.For(background)`: um quarto dos núcleos (≤ 4) ao lado de uma chamada ao vivo, metade (≤ 8) nos outros casos. |

E os **processos** envolvidos ao longo de um dia:

| Processo | Papel |
|---|---|
| `earshot.exe run --background` (vida curta) | O *lançador* iniciado no logon: inicia o gravador e sai. |
| `earshot.exe` (gravador) | Segura o `Local\Earshot.Run`; grava e transcreve. |
| `earshot.exe` (qualquer comando) | `earshot`, `earshot stop`, `earshot mcp`...: conversam com o gravador. |
| `earshot-app.exe` | A janela WPF; lê o `status.json`, envia sinais. |
| `llama-server.exe` | Filho de quem estiver escrevendo os detalhes da reunião; num job, morre junto com o pai. |
| `cmd.exe` | Roda o comando `OnSessionComplete` do usuário. |

## Onde aparece no Earshot

| Classe | O que faz com processos ou threads |
|---|---|
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md) | Inicia o gravador como um filho sem janela (`CreateNoWindow`, `EARSHOT_BACKGROUND=1`). |
| [`RecordingEngine`](../03-modules/core-pipeline.md) | Roda o seu laço e o seu worker como tasks no pool; protege campos compartilhados com `_gate`. |
| [`LiveTranscription`](../03-modules/core-pipeline.md) | Roda cada passada ao vivo com `Task.Run`, uma por vez. |
| [`DualTrackRecorder`](../03-modules/core-audio.md) | Reage aos eventos de captura tirando o trabalho da thread de captura do NAudio. |
| [`StaMessageLoop`](../03-modules/cli-background-and-tray.md) | Cria uma thread STA de segundo plano, com nome e um laço de mensagens. |
| [`FrontWindow`](../03-modules/core-platform.md) | Uma thread dedicada "Earshot window" possui o mutex da janela. |
| [`ChildProcessJob`](../03-modules/core-platform.md) | Amarra o `llama-server.exe` ao tempo de vida do Earshot. |
| [`SessionHook`](../03-modules/core-pipeline.md) | Inicia `cmd.exe /d /s /c <command>` e espera no máximo 30 min. |
| [`UpdateService`](../03-modules/core-updates.md) | Inicia a nova versão com `--after-update <pid>`; a nova espera o PID antigo terminar. |
| [`SherpaThreads`](../03-modules/core-diarization.md) | Escolhe quantas threads nativas a diarização pode usar. |

## 🧪 Experimente

**No PowerShell**, olhe o processo e as threads do seu próprio shell (somente leitura):

```powershell
$p = Get-Process -Id $PID
"{0} (PID {1}) has {2} threads and {3} handles" -f $p.ProcessName, $p.Id, $p.Threads.Count, $p.HandleCount
$p.Threads | Select-Object -First 5 Id, ThreadState, WaitReason
```

Você pode fazer o mesmo com `Get-Process earshot -ErrorAction SilentlyContinue` para *olhar* um Earshot em execução:
isso só lê contadores e não muda nada. Não o pare.

**Em C#**, veja a thread principal, uma thread dedicada e threads do pool. Salve como `app.cs` numa pasta vazia e rode
`dotnet run app.cs`:

```csharp
using System.Threading;

Console.WriteLine($"Main: id {Environment.CurrentManagedThreadId}, pool? {Thread.CurrentThread.IsThreadPoolThread}");

var dedicated = new Thread(() =>
    Console.WriteLine($"Dedicated: id {Environment.CurrentManagedThreadId}, apartment {Thread.CurrentThread.GetApartmentState()}"))
{ IsBackground = true, Name = "demo" };
dedicated.SetApartmentState(ApartmentState.STA); // like Earshot's tray thread
dedicated.Start();
dedicated.Join();

await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
    Console.WriteLine($"Task {i}: id {Environment.CurrentManagedThreadId}, pool? {Thread.CurrentThread.IsThreadPoolThread}"))));

await Task.Delay(100);
Console.WriteLine($"After await: id {Environment.CurrentManagedThreadId} (often not the main thread any more)");
```

Repare na última linha: depois de um `await`, um programa de console normalmente continua numa thread do pool. É por
isso que o `EngineControl.Release` do Earshot precisa tolerar rodar numa thread diferente daquela que pegou o mutex.

## Para ir mais fundo

- 📚 [Processes and threads (Win32)](https://learn.microsoft.com/windows/win32/procthread/processes-and-threads) — Microsoft Learn.
- 📚 [Managed threading basics](https://learn.microsoft.com/dotnet/standard/threading/managed-threading-basics) — .NET.
- 📚 [The managed thread pool](https://learn.microsoft.com/dotnet/standard/threading/the-managed-thread-pool).
- 📚 [Foreground and background threads](https://learn.microsoft.com/dotnet/standard/threading/foreground-and-background-threads).
- Nesta wiki: [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md),
  [Laço de mensagens e STA](message-loop-and-sta.md), [Job objects](job-objects.md).

## Autoavaliação

1. O app consegue ler diretamente o objeto `RecordingEngine` do gravador? Por quê?
   <details><summary>Resposta</summary>Não. São processos diferentes, com memórias separadas. Em vez disso, o app lê o
   `status.json` e envia eventos nomeados.</details>

2. Por que as threads do ícone perto do relógio e de capturas de tela são criadas com `IsBackground = true`?
   <details><summary>Resposta</summary>Para que não mantenham o processo vivo. Quando a thread principal termina o
   desligamento, o processo sai mesmo que um laço de mensagens ainda esteja rodando.</details>

3. O que o Windows faz com os handles de um processo quando o processo trava, e quais recursos do Earshot dependem
   disso?
   <details><summary>Resposta</summary>Fecha todos. O mutex nomeado `Local\Earshot.Run` desaparece (para que um novo
   gravador possa começar), o `details.lock` é apagado (`DeleteOnClose`) e o job object fecha, matando o
   `llama-server.exe`.</details>

4. O `llama-server.exe` é morto quando o pai dele sai, por padrão?
   <details><summary>Resposta</summary>Não: o Windows não mata os filhos junto com o pai. O Earshot o coloca num job
   object com "matar ao fechar o job" para obter esse comportamento.</details>

5. Por que a diarização ao vivo usa menos threads que a final?
   <details><summary>Resposta</summary>Ela roda ao lado de uma reunião sendo gravada; `SherpaThreads.For(background: true)`
   deixa CPU para a chamada (um quarto dos núcleos, no máximo 4).</details>
