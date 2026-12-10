# Objetos nomeados do kernel

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** um objeto nomeado do kernel (um mutex, um evento...) é um objeto pequeno mantido pelo próprio
> Windows, que qualquer processo da mesma sessão de usuário consegue encontrar pelo nome, para que processos
> separados possam combinar coisas e sinalizar uns aos outros.

## O problema que resolve

O Earshot é vários programas: o gravador, a linha de comando (`earshot stop`, `earshot pause`...), o app, o
dashboard. Eles não compartilham memória (veja [Processo e thread](process-and-thread.md)). Mesmo assim, precisam:

- saber se já há um gravador rodando, para que dois nunca gravem a mesma reunião;
- dizer ao gravador "pare", "tente de novo", "releia a pausa", "pule esta reunião";
- manter uma única janela do Earshot aberta, e trazê-la para a frente quando o usuário abre o Earshot de novo;
- deixar o gravador e o app escreverem o mesmo arquivo de tarefas (`tasks.json`) um de cada vez, para que nenhum perca a alteração do outro.

Um `lock` ou um `SemaphoreSlim` vive na memória de um processo e não consegue fazer isso. Os objetos precisam viver
**fora** de todos os processos: no kernel do Windows.

## Analogia

> 💡 **Analogia.** Imagine a recepção de um hotel. Um hóspede pode deixar ali uma chave com nome ("Earshot.Run");
> qualquer um pode perguntar à recepção "existe uma chave chamada Earshot.Run?" (um mutex). Um hóspede também pode
> pedir à recepção que toque uma campainha com nome ("Earshot.Stop"), que acorda quem estiver esperando ao lado dela
> (um evento).
>
> Onde a analogia falha: a recepção joga a chave fora no instante em que o último que a segura faz o checkout — mesmo
> alguém que só pediu para dar uma olhada nela. E uma campainha toca para uma pessoa que espera e depois se rearma
> sozinha (auto-reset), diferente de uma campainha de verdade.

## Como funciona

### Objetos do kernel e handles

O Windows mantém muitos tipos de objeto no kernel: processos, threads, arquivos, **mutexes**, **eventos**,
**semáforos**, jobs. Um processo nunca mexe neles diretamente. Ele segura um **handle** (um número na sua tabela de
handles). Quando o último handle de um objeto é fechado, o Windows apaga o objeto. Quando um processo termina, o
Windows fecha todos os seus handles: é por isso que um Earshot que travou nunca deixa uma trava presa.

Um objeto pode ter um **nome**. Abrir um objeto pelo nome a partir de outro processo devolve um novo handle para o
*mesmo* objeto.

### Mutex

Um **mutex** ("mutual exclusion", exclusão mútua) é uma trava que só uma thread pode possuir por vez.

- `new Mutex(initiallyOwned, name, out createdNew)` o abre, criando-o se necessário. `createdNew` diz se fomos *nós*
  que o criamos.
- `WaitOne(timeout)` espera para possuí-lo. `ReleaseMutex()` abre mão dele; precisa ser chamado na **thread** que o
  possui, senão o .NET lança `ApplicationException`.
- Se a thread dona terminar sem liberá-lo (travamento, processo morto), o mutex fica **abandonado**. O próximo
  `WaitOne` tem sucesso, mas lança `AbandonedMutexException` para avisar que o dono anterior pode ter deixado dados
  compartilhados alterados pela metade.
- `Mutex.TryOpenExisting(name, out m)` só o abre se ele existir: um jeito de perguntar "alguém está segurando este
  nome?".

### Evento

Um **evento** é uma flag que está *sinalizada* ou *não sinalizada*. Threads esperam por ela; `Set()` a sinaliza.

| Tipo | Depois de `Set()` |
|---|---|
| Auto-reset (`EventResetMode.AutoReset`) | Acorda **uma** thread que espera e depois volta sozinho para não sinalizado. Se ninguém espera, fica sinalizado até a próxima espera, que o consome. |
| Manual-reset (`EventResetMode.ManualReset`) | Fica sinalizado, acordando todas as threads que esperam, até alguém chamar `Reset()`. |

Um evento não carrega dados: ele diz "algo aconteceu", e mais nada.

### Namespaces e sessões

O Windows tem **sessões**: a sessão 0 para os serviços, e depois uma sessão por usuário conectado (troca rápida de
usuário, Área de Trabalho Remota). Os nomes vivem num namespace:

| Prefixo | Escopo | Exemplo |
|---|---|---|
| `Local\` | Só a sessão atual. Dois usuários num mesmo PC ganham cada um o seu objeto. | `Local\Earshot.Run` |
| `Global\` | Todas as sessões. Usado por serviços para falar com programas da área de trabalho. | *(não usado pelo Earshot)* |
| nenhum | O mesmo que `Local\` para um programa da área de trabalho. | |

O Earshot é um programa por usuário, então usa `Local\` em todo lugar. Cada usuário conectado pode rodar o seu próprio
Earshot, com o seu próprio `Local\Earshot.Run`, sem conflito.

### Três formas de o Earshot usar um mutex

```mermaid
flowchart LR
    subgraph A["Token de presença (EngineControl)"]
        A1["Gravador: new Mutex(true, name, out createdNew)"] --> A2{"createdNew?"}
        A2 -- sim --> A3["Eu sou o gravador"]
        A2 -- não --> A4["sai com 1: já está rodando"]
        A5["Os outros: Mutex.TryOpenExisting(name)"] --> A6["existe = há um gravador rodando"]
    end
    subgraph B["Posse real (FrontWindow)"]
        B1["Thread dona: WaitOne(wait)"] --> B2["possui o mutex enquanto a janela vive"]
        B2 --> B3["mesma thread: ReleaseMutex()"]
        B1 -. "AbandonedMutexException" .-> B2
    end
    subgraph C["Uma trava em volta de uma escrita (TaskStore)"]
        C1["Gravador ou app: WaitOne(30 s)"] --> C2["lê, altera, escreve o tasks.json"]
        C2 --> C3["mesma thread: ReleaseMutex()"]
        C1 -. "sem posse em 30 s" .-> C4["IOException: não escreve nada"]
    end
```

**Token de presença.** O `EngineControl` só se importa se o nome *existe*. O gravador o cria e mantém o handle
aberto; todos os outros perguntam com `TryOpenExisting`. Como `ReleaseMutex` precisa rodar na thread dona, e o
`Release()` do gravador roda depois de muitos `await`s, ele captura a `ApplicationException` e simplesmente fecha o
handle:

```csharp
// EngineControl.cs
public static bool TryAcquire()
{
    _mutex = new Mutex(initiallyOwned: true, LockName, out var createdNew);
    if (!createdNew)
    {
        _mutex.Dispose();
        _mutex = null;
    }

    return createdNew;
}
```

**Posse real.** O `FrontWindow` precisa *esperar* que uma janela que está fechando passe a vez. Por isso uma thread
dedicada possui o mutex durante toda a vida da janela, e trata um mutex abandonado como "o papel é nosso":

```csharp
// FrontWindow.cs, Hold
using var mutex = new Mutex(initiallyOwned: false, Name);
try
{
    if (!mutex.WaitOne(wait))
    {
        claimed.SetResult(false);
        return;
    }
}
catch (AbandonedMutexException)
{
    // The previous window was closed abruptly (or handed over and exited): the role is ours.
}
```

**Uma trava em volta de uma escrita.** O `TaskStore` (detecção de tarefas) usa um mutex do jeito que um `lock` é
usado dentro de um processo, só que entre processos: obtém a posse, lê o arquivo, altera, escreve, libera, tudo numa
thread só e sem nenhum `await`. Ele nunca escreve sem o mutex: uma escrita que poderia desfazer a alteração do outro
processo é pior do que uma que falha.

```csharp
// TaskFile.cs, TaskStore.Locked
using var mutex = new Mutex(false, EarshotPaths.KernelObjectName("Tasks"));
bool owned;
try
{
    owned = mutex.WaitOne(TimeSpan.FromSeconds(30));
}
catch (AbandonedMutexException)
{
    owned = true; // the other process died while writing: the file is whole anyway (written aside first)
}

if (!owned)
{
    // Never write without the lock: the other writer's change would be lost. Callers handle IOException.
    throw new IOException("The task files are busy: another Earshot process did not let go of them.");
}
```

Aqui o mutex abandonado não faz mal, porque o próprio arquivo é escrito por um arquivo temporário
([Escritas atômicas de arquivo](atomic-file-writes.md)): um escritor que morreu deixou o arquivo antigo ou o novo,
nunca metade.

### Exemplo completo: os nomes que o Earshot usa

Todos os nomes são montados por `EarshotPaths.KernelObjectName`:

```csharp
// EarshotPaths.cs
internal static string KernelObjectName(string name, string? home) => InstanceName(@"Local\Earshot." + name, home);

internal static string InstanceName(string name, string? home)
{
    if (home is null)
    {
        return name;
    }

    var normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
    var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normalized));
    return name + "." + Convert.ToHexString(hash, 0, 8);
}
```

| Nome | Tipo | Criado por | Usado para |
|---|---|---|---|
| `Local\Earshot.Run` | Mutex | O gravador | "Há um gravador rodando." |
| `Local\Earshot.Stop` | Evento auto-reset | O gravador | `earshot stop`, o comando de parar do app. Escutado uma vez. |
| `Local\Earshot.Retry` | Evento auto-reset | O gravador | `earshot retry`, o app. |
| `Local\Earshot.Pause` | Evento auto-reset | O gravador | "Releia o `pause.json`" (pausar e retomar). |
| `Local\Earshot.Skip` | Evento auto-reset | O gravador | "Não grave esta reunião." |
| `Local\Earshot.Dashboard` | Mutex | A thread dona da janela aberta | Uma janela do Earshot por vez. |
| `Local\Earshot.Dashboard.Show` | Evento auto-reset | A janela aberta | "Venha para a frente." |
| `Local\Earshot.Dashboard.Close` | Evento auto-reset | O dashboard aberto | "Dê lugar ao app." |
| `Local\Earshot.Tasks` | Mutex | O processo que escrever um arquivo de tarefas primeiro (gravador ou app) | Um escritor de `tasks.json` / `<nome>.tasks.json` por vez. |

Com `EARSHOT_HOME=C:\earshot-test` (caminho *ilustrativo*), cada nome ganha um sufixo: `Local\Earshot.Run.` seguido de
16 dígitos hexadecimais (os 8 primeiros bytes do SHA-256 do caminho completo em maiúsculas). O commit `a8bd62d`
explica por quê: uma cópia portátil ou de desenvolvimento "no longer reports 'already running' (or stops the
installed one) while the installed Earshot is recording" (não diz mais "já está rodando", nem para a instalada,
enquanto o Earshot instalado está gravando). Sem `EARSHOT_HOME`, os nomes não mudam.

### Quem espera, e como

O gravador não dedica uma thread por evento. Ele pede ao thread pool que espere por ele:

```csharp
// EngineControl.cs
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

Já a thread dona do `FrontWindow` espera vários handles de uma vez com `WaitHandle.WaitAny([stop, show, close])`,
porque ela já existe para possuir o mutex.

## Onde aparece no Earshot

| Classe | O que faz com objetos nomeados |
|---|---|
| [`EarshotPaths`](../03-modules/core-configuration.md) | Monta todos os nomes (`KernelObjectName`, `InstanceName`). |
| [`EngineControl`](../03-modules/core-platform.md) | O mutex de presença `Run`; cria, escuta e sinaliza os eventos Stop/Retry/Pause/Skip. |
| [`FrontWindow`](../03-modules/core-platform.md) | O mutex `Dashboard` com posse real; eventos Show e Close; `AllowSetForegroundWindow` antes de sinalizar. |
| [`RunCommand`](../03-modules/cli-program-and-commands.md) | `TryAcquire` na partida; ouvintes para os quatro eventos; `Release` no `finally` do `Program.cs`. |
| [`StopCommand`, comandos de controle](../03-modules/cli-program-and-commands.md) | Sinalizam os eventos; fazem polling de `IsRunningElsewhere`. |
| [`EngineClient`](../03-modules/app-shell-and-services.md) | O lado do app: `IsRunning`, `Stop`, `Pause`, `Skip`, `RetryFailed` por meio do `EngineControl`. |
| [`ApiKeyVault`](../03-modules/core-platform.md) | Usa `InstanceName` para os nomes das credenciais (não é um objeto do kernel, mas a mesma ideia de sufixo). |
| [`StartupRegistration`](../03-modules/core-platform.md) | Usa `InstanceName` para o seu valor na chave Run (commit `ffd3ac5`). |
| [`TaskStore`](../03-modules/core-task-detection.md) | O mutex `Tasks` em volta de toda escrita de um arquivo de tarefas (`Update`, `UpdateMeeting`, `Move`); espera até 30 s. |

## 🧪 Experimente

Use os seus **próprios** nomes de demonstração (`Local\EarshotWikiDemo...`), nunca os do Earshot: sinalizar
`Local\Earshot.Stop` pararia o gravador de verdade.

**1. Um mutex de presença.** Abra duas janelas do PowerShell. Na primeira:

```powershell
$created = $false
$m = [System.Threading.Mutex]::new($true, 'Local\EarshotWikiDemo.Run', [ref]$created)
"created new: $created"   # True
```

Na segunda, rode as mesmas linhas: ela imprime `False`. Depois pergunte "ele existe?":

```powershell
$h = $null
[System.Threading.Mutex]::TryOpenExisting('Local\EarshotWikiDemo.Run', [ref]$h)   # True
$h.Dispose()
```

Feche a **primeira** janela e rode `TryOpenExisting` de novo na segunda... ainda imprime `True`, porque a segunda
janela também segura um handle vindo de `new Mutex(...)`. Rode `$m.Dispose()` lá, e agora imprime `False`. Essa é a
regra "o último handle o fecha".

**2. Um mutex abandonado.** Na janela A, possua um mutex e depois feche a janela pelo X:

```powershell
$m = [System.Threading.Mutex]::new($true, 'Local\EarshotWikiDemo.Window')
```

Na janela B (aberta antes de A fechar):

```powershell
$m = [System.Threading.Mutex]::new($false, 'Local\EarshotWikiDemo.Window')
try { $m.WaitOne(5000) } catch { $_.Exception.InnerException.GetType().Name }
```

Antes de A fechar, `WaitOne(5000)` devolve `False` depois de 5 s. Depois que A fecha, ele imprime
`AbandonedMutexException` — e B agora possui o mutex, exatamente como o `FrontWindow` espera.

**3. Um evento auto-reset entre processos.** A janela A espera:

```powershell
$e = [System.Threading.EventWaitHandle]::new($false, 'AutoReset', 'Local\EarshotWikiDemo.Stop')
"waiting..."; $e.WaitOne(60000)
```

A janela B sinaliza, como o `earshot stop` faz:

```powershell
$h = $null
if ([System.Threading.EventWaitHandle]::TryOpenExisting('Local\EarshotWikiDemo.Stop', [ref]$h)) { $h.Set(); $h.Dispose(); 'signaled' } else { 'nobody listens' }
```

A janela A imprime `True` na hora.

**4. Olhe os objetos reais (somente leitura).** O [WinObj](https://learn.microsoft.com/sysinternals/downloads/winobj)
da Sysinternals os mostra em `\Sessions\<sua sessão>\BaseNamedObjects`. Procure `Earshot.Run` enquanto o Earshot
roda. Apenas olhe.

## Para ir mais fundo

- 📚 [Mutex objects](https://learn.microsoft.com/windows/win32/sync/mutex-objects) e
  [Event objects](https://learn.microsoft.com/windows/win32/sync/event-objects) — Win32.
- 📚 [Kernel object namespaces](https://learn.microsoft.com/windows/win32/termserv/kernel-object-namespaces) — `Local\` e `Global\`.
- 📚 [`System.Threading.Mutex`](https://learn.microsoft.com/dotnet/api/system.threading.mutex) e
  [`EventWaitHandle`](https://learn.microsoft.com/dotnet/api/system.threading.eventwaithandle).
- 📚 [`ThreadPool.RegisterWaitForSingleObject`](https://learn.microsoft.com/dotnet/api/system.threading.threadpool.registerwaitforsingleobject).
- Nesta wiki: [Comunicação entre processos](inter-process-communication.md),
  [Concorrência e processos](../02-fundamentals/07-concurrency-and-processes.md),
  [Variáveis de ambiente](environment-variables.md) (para o `EARSHOT_HOME`).

## Autoavaliação

1. Por que o `lock (_gate)` do gravador não consegue impedir que um segundo gravador comece?
   <details><summary>Resposta</summary>Um `lock` vive na memória de um processo. Um segundo processo tem a sua própria
   memória e o seu próprio `_gate`. Só um objeto no kernel, encontrado pelo nome, é compartilhado.</details>

2. O `EngineControl.Release` ignora a `ApplicationException` do `ReleaseMutex`. Por que o gravador ainda é visto
   como parado?
   <details><summary>Resposta</summary>Os outros processos só conferem se o nome existe. O `Dispose` fecha o handle do
   gravador; quando o último handle é fechado, o objeto e o seu nome desaparecem.</details>

3. Qual a diferença entre um evento auto-reset e um manual-reset, e por que os sinais do Earshot são auto-reset?
   <details><summary>Resposta</summary>O auto-reset acorda uma thread que espera e se desliga sozinho; o manual-reset
   fica ligado até ser resetado. Cada `earshot retry` deve causar exatamente uma nova tentativa, e o evento precisa
   estar pronto para a próxima sem que ninguém o resete.</details>

4. Quando o `FrontWindow` recebe uma `AbandonedMutexException`, e o que ele faz?
   <details><summary>Resposta</summary>Quando a thread dona da janela anterior terminou sem liberar o mutex (o
   processo foi morto ou travou). O Windows entrega o mutex a quem está esperando, com essa exceção; o `FrontWindow`
   a trata como "o papel é nosso".</details>

5. Por que os nomes levam um sufixo quando o `EARSHOT_HOME` está definido?
   <details><summary>Resposta</summary>Para que uma cópia portátil ou de teste tenha a sua própria trava e os seus
   próprios sinais: ela não diz "já está rodando", nem para o gravador instalado, enquanto o Earshot instalado está
   gravando (commit `a8bd62d`).</details>

6. Por que `Local\` e não `Global\`?
   <details><summary>Resposta</summary>O Earshot é por usuário. `Local\` mantém separados os objetos de cada usuário
   conectado, então dois usuários num mesmo PC têm cada um o seu gravador.</details>

7. Por que o `TaskStore` trata uma `AbandonedMutexException` como "posse", e por que lança exceção em vez de
   escrever quando a espera esgota?
   <details><summary>Resposta</summary>O arquivo de tarefas é escrito à parte e depois movido para o lugar, então um
   escritor que morreu deixou um arquivo inteiro: assumir o mutex é seguro. Escrever sem ele poderia sobrescrever uma
   alteração que o outro processo (gravador ou app) está fazendo, então ele lança uma `IOException` e não escreve
   nada.</details>
