# Platform

[← Detalhes das reuniões](core-details.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Retenção →](core-retention.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Platform/`](../../../../src/Earshot.Core/Platform/)

```
Platform/
├── EngineControl.cs        ← o gravador único: um mutex nomeado (o lock) e 4 eventos nomeados (stop, retry, pause, skip)
├── FrontWindow.cs          ← a janela única do Earshot (app ou dashboard): um mutex mantido por uma thread dedicada + eventos de mostrar/fechar
├── StartupRegistration.cs  ← "iniciar com o Windows": um valor em HKCU\...\CurrentVersion\Run
├── ApiKeyVault.cs          ← as chaves de API dos provedores de IA no Gerenciador de Credenciais do Windows (funções Cred* do advapi32)
├── ChildProcessJob.cs      ← um job object do Windows que encerra os processos auxiliares quando o Earshot sai
├── Hotkey.cs               ← enum HotkeyModifiers + record Hotkey: interpreta "Shift+Win+X" num código de tecla virtual
├── AppPageRequest.cs       ← pede ao app que mostre uma página ("tasks"): open-page.txt, lido uma vez, ignorado depois de um minuto
├── Executables.cs          ← nomes do earshot.exe / earshot-app.exe; encontra um ao lado do outro; nomes ".old"
├── PowerSource.cs          ← se o notebook está na bateria (`IPowerSource`; `WindowsPowerSource` consulta `GetSystemPowerStatus`)
└── Shell.cs                ← abre arquivos, pastas e links do jeito que o Explorer faz
```

Peças fora da pasta que participam das mesmas funcionalidades:

| Peça | Onde | Papel |
|---|---|---|
| `EarshotPaths.KernelObjectName`, `InstanceName` | [`Configuration/EarshotPaths.cs`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Nomes por cópia para todo objeto do kernel, o cofre e a entrada de inicialização |
| `RunCommand`, `StopCommand`, `RecordCommand`, `RetryCommand`, `ControlCommands` | [`src/Earshot.Cli/Commands/`](../../../../src/Earshot.Cli/Commands/) | Pegam o lock do gravador, escutam sinais, enviam sinais |
| `EngineClient` | [`src/Earshot.App/Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs) | A forma de o app iniciar, parar e sinalizar o gravador |
| `DashboardWindow` | [`src/Earshot.Cli/Infrastructure/DashboardWindow.cs`](../../../../src/Earshot.Cli/Infrastructure/DashboardWindow.cs) | O uso de `FrontWindow` pelo dashboard do terminal |
| `App.ClaimWindow` | [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | O uso de `FrontWindow` pelo app |
| `StartupCommands` | [`src/Earshot.Cli/Commands/StartupCommands.cs`](../../../../src/Earshot.Cli/Commands/StartupCommands.cs) | `earshot startup enable / disable / status` |
| `ScreenshotHotkey` | [`src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs) | Registra o `Hotkey` interpretado com `RegisterHotKey` |
| `GlobalHotkey` | [`src/Earshot.Cli/Infrastructure/GlobalHotkey.cs`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | Registra `TaskDetection.Hotkey` ("tem uma tarefa aqui") do mesmo jeito, só enquanto a detecção de tarefas está ligada |
| `TaskStore` | [`src/Earshot.Core/TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs) | O mutex nomeado `KernelObjectName("Tasks")`: um escritor de arquivos de tarefas por vez (veja [abaixo](#o-mutex-tasks)) |
| `TrayIcon.ShowForPage`, `App.BringToFront` | [`src/Earshot.Cli/Background/TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs), [`src/Earshot.App/App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | Escrevem e consomem um `AppPageRequest` |
| `LlamaServer` | [`src/Earshot.Core/Details/LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) | Coloca o `llama-server.exe` no `ChildProcessJob` |
| `ApiDetails`, `AiViewModel`, `DetailsKeyCommand` | Core / App / CLI | Leem, salvam e removem chaves de API por meio do `ApiKeyVault` |
| Testes | `tests/Earshot.Tests/Platform/`, `tests/Earshot.App.Tests/` | `StartupRegistrationTests`, `ShellTests`, `FrontWindowTests`, `ExecutablesTests`, `ApiSettingsTests`, `HotkeyTests` |

## Para que serve

> 📖 **Do zero:** [P/Invoke](../08-concepts/p-invoke.md),
> [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md),
> [Comunicação entre processos](../08-concepts/inter-process-communication.md),
> [Registro do Windows](../08-concepts/windows-registry.md),
> [Gerenciador de Credenciais](../08-concepts/credential-manager.md) e [Job objects](../08-concepts/job-objects.md).

O Earshot não é um processo só. Num dia normal, há vários:

- o **gravador**, `earshot.exe run --background`, invisível, com um ícone perto do relógio (área de notificação);
- o **app**, `earshot-app.exe`, uma janela por cima do gravador;
- **comandos** de vida curta: `earshot stop`, `earshot pause`, `earshot config set`...;
- talvez um **dashboard no terminal** (`earshot run` num console);
- talvez um **auxiliar**: `llama-server.exe`, o modelo de linguagem local que escreve os detalhes das reuniões.

Eles precisam concordar sobre algumas coisas sem um servidor entre eles: só existe um gravador (dois gravariam a
mesma reunião duas vezes); um comando pode pedir ao gravador que pare, pause, tente de novo ou pule; só existe uma
janela do Earshot; um processo auxiliar precisa morrer junto com o Earshot. Eles também precisam de algumas coisas
que só o Windows oferece: iniciar no logon, um lugar seguro para segredos, um atalho global, "abrir este arquivo
com o programa de sempre".

Este módulo é a camada fina que conversa com o Windows para tudo isso. Cada classe é pequena e tem uma só função.
A maioria trabalha por meio de **objetos nomeados do kernel**: objetos do Windows (mutexes, eventos) que qualquer
processo da mesma sessão do usuário consegue abrir pelo nome. É assim que dois processos sem relação entre si se
encontram.

```mermaid
flowchart LR
    subgraph Session["Sessão do Windows (namespace Local\\)"]
        M["mutex Local\\Earshot.Run"]
        S["evento ...Stop"]
        R["evento ...Retry"]
        P["evento ...Pause"]
        K["evento ...Skip"]
        D["mutex Local\\Earshot.Dashboard"]
        DS["evento ...Dashboard.Show"]
        DC["evento ...Dashboard.Close"]
    end
    REC["earshot run --background<br/>(gravador)"] -->|cria, mantém| M
    REC -->|espera em| S
    REC -->|espera em| R
    REC -->|espera em| P
    REC -->|espera em| K
    CMD["earshot stop / pause / skip / retry<br/>botões do app"] -->|"existe?"| M
    CMD -->|"Set()"| S
    CMD -->|"Set()"| R
    CMD -->|"Set()"| P
    CMD -->|"Set()"| K
    WIN["janela do app ou dashboard"] -->|pertence a uma thread| D
    WIN -->|espera em| DS
    WIN -->|espera em| DC
    NEW["segundo app / dashboard"] -->|"Set()"| DS
    APPNEW["app abrindo"] -->|"Set()"| DC
```

## EngineControl

Arquivo: [`EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs)

> "O gravador único ("earshot run --background") e os sinais que outros processos enviam a ele: a linha de
> comando ("earshot stop", "earshot pause"...), o menu do ícone perto do relógio e o app do Earshot controlam
> todos o mesmo gravador, então dois deles nunca podem gravar a mesma reunião." (comentário da classe)

Ela passou da CLI para o Core no commit `7415205` ("Mover o controle do gravador, o lock de janela única e o
ensino de vozes para o Core") para que o app também pudesse usá-la.

### Os nomes

```csharp
private static readonly string LockName = EarshotPaths.KernelObjectName("Run");
private static readonly string StopEventName = EarshotPaths.KernelObjectName("Stop");
private static readonly string RetryEventName = EarshotPaths.KernelObjectName("Retry");
private static readonly string PauseEventName = EarshotPaths.KernelObjectName("Pause");
private static readonly string SkipEventName = EarshotPaths.KernelObjectName("Skip");
private static Mutex? _mutex;
```

| Objeto | Nome (cópia instalada) | Tipo | Criado por | Aberto por |
|---|---|---|---|---|
| O lock | `Local\Earshot.Run` | mutex | o gravador (`TryAcquire`); também `earshot record` e `earshot retry` quando nenhum gravador está rodando | todos (`IsRunningElsewhere`) |
| Stop | `Local\Earshot.Stop` | evento auto-reset | o gravador (`ListenForStop`) | `earshot stop`, os botões Parar/Reiniciar do app |
| Retry | `Local\Earshot.Retry` | evento auto-reset | o gravador | `earshot retry`, o app |
| Pause | `Local\Earshot.Pause` | evento auto-reset | o gravador | `earshot pause/resume`, o app |
| Skip | `Local\Earshot.Skip` | evento auto-reset | o gravador | `earshot skip`, o app |

Com `EARSHOT_HOME` definido, cada nome ganha um sufixo (`Local\Earshot.Run.` + 16 dígitos hexadecimais), veja
[`EarshotPaths`](core-configuration.md#earshot_home-e-os-nomes-por-cópia). `Local\` significa "esta sessão de
logon": dois usuários conectados no mesmo PC têm cada um o seu próprio gravador. Os nomes são calculados uma vez
(`static readonly`), quando a classe é usada pela primeira vez, então `EARSHOT_HOME` precisa estar definido antes
disso.

### O lock: "rodando" significa "o mutex existe"

```csharp
public static bool IsRunningElsewhere()
{
    if (_mutex is not null)
    {
        return false;
    }

    if (!Mutex.TryOpenExisting(LockName, out var existing))
    {
        return false;
    }

    existing.Dispose();
    return true;
}
```

- Se *este* processo tem o lock, ninguém mais roda o gravador: `false`.
- Caso contrário, tenta **abrir** o mutex pelo nome. Se ele não existe, nenhum gravador está rodando. Se existe,
  algum processo o criou e ainda tem um handle para ele: um gravador está rodando. Fecha o handle na hora.

Repare que o teste é "o objeto nomeado existe?", e não "ele tem dono?". Um objeto do kernel vive enquanto pelo
menos um processo tiver um handle para ele, e o Windows fecha todos os handles de um processo que sai, mesmo um
encerrado pelo Gerenciador de Tarefas. Assim, um gravador que caiu nunca deixa um lock velho para trás (ao
contrário de um *arquivo* de lock).

```csharp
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

`new Mutex(initiallyOwned: true, name, out createdNew)` chama `CreateMutexW`. Se nenhum objeto com esse nome
existe, o Windows o cria e `createdNew` é `true`: este processo é o gravador. Se já existe um, o Windows devolve
um handle para o existente, `createdNew` é `false` e (segundo a documentação do .NET) o chamador *não* recebe a
posse; o handle é fechado e o chamador fica sabendo que outro é o gravador. O criar-ou-abrir é uma única operação
atômica do kernel, então dois gravadores iniciados no mesmo instante não podem os dois vencer.

```csharp
public static void Release()
{
    if (_mutex is null)
    {
        return;
    }

    try
    {
        _mutex.ReleaseMutex();
    }
    catch (ApplicationException)
    {
    }

    _mutex.Dispose();
    _mutex = null;
}
```

`Release` é chamado do `Program.cs` num `finally` depois de `await app.RunAsync(...)`. Um mutex pertence à
**thread** que o adquiriu, e o código depois de um `await` num app de console pode continuar em outra thread do
thread pool. `ReleaseMutex` a partir de uma thread que não é dona do mutex lança `ApplicationException`; o `catch`
vazio aceita isso. O que importa de verdade é o `Dispose`: ele fecha o handle, o objeto desaparece e
`IsRunningElsewhere` passa a ser `false` em todos os outros processos. É também por isso que o `Program.cs` libera
o lock *antes* de iniciar o executável atualizado: o novo processo precisa conseguir criar o mutex. (Esta
explicação do `catch` é uma interpretação do código; o código não tem comentário sobre isso.)

### Os sinais

```csharp
public static bool RequestStop() => Signal(StopEventName);
public static IDisposable ListenForStop(Action onStop) => Listen(StopEventName, onStop, once: true);
public static bool RequestRetry() => Signal(RetryEventName);
public static IDisposable ListenForRetry(Action onRetry) => Listen(RetryEventName, onRetry, once: false);
public static bool RequestPauseReload() => Signal(PauseEventName);
public static IDisposable ListenForPauseReload(Action onPause) => Listen(PauseEventName, onPause, once: false);
public static bool RequestSkip() => Signal(SkipEventName);
public static IDisposable ListenForSkip(Action onSkip) => Listen(SkipEventName, onSkip, once: false);
```

Quatro pares, um só formato. O lado que escuta:

```csharp
private static IDisposable Listen(string name, Action callback, bool once)
{
    var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
    var registration = ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: once);
    return new Listener(handle, registration);
}
```

1. Cria (ou abre) um **evento auto-reset** nomeado, inicialmente não sinalizado. Auto-reset significa: quando um
   que está esperando é liberado, o evento volta sozinho para "não sinalizado", então um `Set()` roda o callback
   uma vez.
2. `ThreadPool.RegisterWaitForSingleObject` pede ao thread pool que espere no handle (nenhuma thread nossa fica
   bloqueada) e chame `callback` numa thread do pool quando ele for sinalizado. `Timeout.Infinite` = sem
   timeout. `executeOnlyOnce: true` para o Stop (parar duas vezes não faz sentido); `false` para os outros, que
   podem acontecer muitas vezes.
3. Devolve um `Listener` que, ao ser descartado, cancela o registro da espera e fecha o handle. O `RunCommand` os
   mantém em `using var` para que desapareçam junto com o gravador.

O sinal de pausa não carrega dados. O comando primeiro escreve o estado da pausa num arquivo
(`PauseState.Write`), e o evento só diz "leia de novo" (daí o nome `RequestPauseReload`).

O lado que envia:

```csharp
private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        handle.Set();
    }

    return true;
}
```

Quem envia **abre** o evento; nunca o cria. Se ele não existe, nenhum gravador está escutando, e o chamador recebe
`false` e pode dizer "Earshot is not running" (`StopCommand`), ou fazer o trabalho ele mesmo (`RetryCommand`
pega o lock e transcreve as reuniões que falharam no seu próprio processo).

### Auxiliares de espera

```csharp
public static bool WaitUntilRunning(TimeSpan timeout) => WaitFor(IsRunningElsewhere, timeout);
public static bool WaitUntilStopped(TimeSpan timeout) => WaitFor(() => !IsRunningElsewhere(), timeout);
```

`WaitFor` consulta a condição a cada 200 ms até um prazo, e então confere mais uma vez. Usado depois de iniciar o
gravador em segundo plano (`RunCommand`, `EngineClient.Start`: 20 s) e depois de pedir que ele pare
(`EngineClient.Stop`: 30 s; `StopCommand` tem o seu próprio loop de 15 segundos).

> 💡 **Analogia.** O mutex é a chave de uma sala de reunião pendurada num gancho: quem está com ela está "na
> sala". Qualquer um pode olhar o gancho para ver se a chave foi pega. Os eventos são campainhas da sala:
> apertar uma não faz nada se não houver ninguém lá dentro para ouvir, e quem aperta sabe disso (`Signal` devolve
> `false`). Onde a analogia deixa de funcionar: uma chave de verdade esquecida num bolso continua perdida; um
> mutex desaparece quando o processo que o detém morre.

## FrontWindow

Arquivo: [`FrontWindow.cs`](../../../../src/Earshot.Core/Platform/FrontWindow.cs)

> "Mantém uma única janela do Earshot aberta: o app do Earshot ou o dashboard ao vivo da linha de comando
> ("earshot run"). Abrir o Earshot de novo traz a janela aberta para a frente em vez de empilhar outra. O app
> também pode pedir a um dashboard aberto que feche e ceda o lugar a ele."

Os mesmos blocos de construção do `EngineControl`, com duas diferenças: o mutex **tem dono**, uma thread
dedicada, e o pedido de "trazer para a frente" precisa ter permissão para roubar o primeiro plano.

### Estado

```csharp
public static string Name { get; set; } = EarshotPaths.KernelObjectName("Dashboard");
private static string ShowEventName => Name + ".Show";
private static string CloseEventName => Name + ".Close";
private static Thread? _holder;
private static ManualResetEventSlim? _stop;
```

`Name` tem um setter para que os testes possam usar um nome único (`FrontWindowTests` define
`Local\Earshot.Test.<guid>`) e nunca mexer numa janela real do Earshot na máquina do desenvolvedor.

| Objeto | Nome (cópia instalada) | Tipo |
|---|---|---|
| O papel | `Local\Earshot.Dashboard` | mutex |
| "Venha para a frente" | `Local\Earshot.Dashboard.Show` | evento auto-reset |
| "Ceda o lugar" | `Local\Earshot.Dashboard.Close` | evento auto-reset (só quando quem detém o papel aceita) |

### `TryClaim`

```csharp
public static bool TryClaim(Action bringToFront, Action? onCloseRequested = null, TimeSpan wait = default)
{
    // A mutex belongs to the thread that took it (and is freed if the process dies), while UI code hops
    // threads: one dedicated thread takes it, answers "show" and "close" requests and releases it.
    var claimed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var stop = new ManualResetEventSlim();
    var holder = new Thread(() => Hold(wait, claimed, stop, bringToFront, onCloseRequested)) { IsBackground = true, Name = "Earshot window" };
    holder.Start();
    if (claimed.Task.GetAwaiter().GetResult())
    {
        _holder = holder;
        _stop = stop;
        return true;
    }

    stop.Dispose();
    AskToShow();
    return false;
}
```

O comentário descreve o problema. Diferente do `EngineControl`, aqui se usa a *posse* (`WaitOne` só tem sucesso
para uma thread), então a thread que libera precisa ser a mesma que adquiriu. O WPF e o código assíncrono de
console pulam entre threads; uma thread dedicada não.

1. Um `TaskCompletionSource<bool>` é o "espaço da resposta": a thread que detém o papel vai colocar nele `true`
   (conseguiu) ou `false` (outro já tem). `RunContinuationsAsynchronously` impede que a thread detentora rode a
   continuação do chamador ali mesmo.
2. Inicia uma thread **em segundo plano** (`IsBackground = true`, para que ela nunca mantenha o processo vivo)
   chamada `"Earshot window"`, que roda `Hold`.
3. Bloqueia até a resposta chegar (`GetAwaiter().GetResult()`). Isso acontece na inicialização, antes de existir
   qualquer interface, então bloquear não tem problema.
4. Conseguiu: guarda a thread e o seu sinal de parada. Não conseguiu: pede à janela que detém o papel que se
   mostre e devolve `false` para que o chamador saia.

### `Hold` — a thread detentora

```csharp
private static void Hold(TimeSpan wait, TaskCompletionSource<bool> claimed, ManualResetEventSlim stop, Action bringToFront, Action? onCloseRequested)
{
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

    using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
    using var close = onCloseRequested is null ? null : new EventWaitHandle(false, EventResetMode.AutoReset, CloseEventName);
    claimed.SetResult(true);
    WaitHandle[] handles = close is null ? [stop.WaitHandle, show] : [stop.WaitHandle, show, close];
    int signaled;
    while ((signaled = WaitHandle.WaitAny(handles)) != 0)
    {
        if (signaled == 1)
        {
            bringToFront();
        }
        else
        {
            onCloseRequested!();
        }
    }

    mutex.ReleaseMutex();
}
```

1. Abre ou cria o mutex **sem** ser dono dele, e então `WaitOne(wait)`: tenta tomar posse, esperando no máximo
   `wait`. `wait` é normalmente `TimeSpan.Zero` ("está livre agora?"), 5 segundos quando o app acabou de pedir a
   um dashboard que feche, e 10 segundos quando uma janela passa o lugar para a sua versão mais nova
   (`App.ClaimWindow`, `RunCommand`).
2. `AbandonedMutexException` significa que a thread dona anterior terminou sem liberar (o processo dela caiu ou
   saiu). O Windows ainda passa a posse para quem está esperando, marcada como "abandonada". Para um lock de
   "janela única" isso não tem problema: o papel é nosso.
3. Cria o evento "show", e o evento "close" **só se** este detentor aceitar ser fechado. O app passa
   `onCloseRequested: null`, então um segundo app não consegue fechar o primeiro; o dashboard passa um handler,
   então o app consegue fazê-lo ceder o lugar (testes `TheAppDoesNotCloseWhenAskedToGiveWay`,
   `TheAppCanAskTheDashboardToGiveWay`).
4. Informa o sucesso e então fica em loop em `WaitHandle.WaitAny`. O índice 0 é o evento privado `stop`
   (`Release()`), o índice 1 é "show", o índice 2 é "close". Os callbacks rodam nesta thread detentora, então os
   chamadores levam a chamada para a sua própria thread de interface (`Dispatcher.BeginInvoke(BringToFront)` no
   app).
5. Ao parar: libera o mutex a partir da mesma thread que é dona dele.

### Sinais e o primeiro plano

```csharp
public static bool AskToShow() => Signal(ShowEventName);
public static bool RequestClose() => Signal(CloseEventName);
public static void AllowAnyToTakeForeground() => AllowSetForegroundWindow(-1); // ASFW_ANY

private static bool Signal(string name)
{
    if (!EventWaitHandle.TryOpenExisting(name, out var handle))
    {
        return false;
    }

    using (handle)
    {
        AllowAnyToTakeForeground();
        handle.Set();
    }

    return true;
}

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AllowSetForegroundWindow(int processId);
```

O Windows não deixa um processo em segundo plano empurrar a sua janela para a frente do que o usuário está
fazendo (roubo de foco). Ele permite isso quando o processo em *primeiro plano* dá a permissão. O processo que o
usuário acabou de iniciar (clicando na entrada do menu Iniciar) é o que está em primeiro plano, então, antes de
sinalizar o evento "show", ele chama `AllowSetForegroundWindow(ASFW_ANY)` (`-1`, qualquer processo). Assim o
`Activate()` da janela aberta funciona, em vez de só piscar na barra de tarefas.

`Release()` sinaliza `_stop`, espera a thread detentora terminar (join) por até 2 segundos e limpa os campos.

## StartupRegistration

Arquivo: [`StartupRegistration.cs`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs)

"Registra o Earshot para iniciar com o Windows (só o usuário atual, sem precisar de direitos de administrador)."
Ela escreve um valor de string na chave **Run** do usuário; o Explorer roda todo comando listado ali no logon.

```csharp
private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
private static string ValueName =>
    NameFor(Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable), Environment.GetEnvironmentVariable("EARSHOT_STARTUP_NAME"));

internal static string NameFor(string? home, string? overrideName) =>
    overrideName is { Length: > 0 } ? overrideName : EarshotPaths.InstanceName("Earshot", home is { Length: > 0 } ? home : null);
```

O caminho completo é `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`. `HKCU` pertence ao usuário,
então não é preciso ter direitos de administrador (o instalador também é por usuário, veja
[Instaladores por usuário](../08-concepts/per-user-installers.md)).

O nome do valor tem uma história em três commits:

1. `3bd2d91` (primeira versão): sempre `"Earshot"`.
2. `f858972` (04/12/2026), "Startup: permitir outro nome de valor Run para os testes": "EARSHOT_STARTUP_NAME
   renomeia o valor Run do HKCU, para que os testes de uma cópia nunca mexam na entrada do Earshot instalado." O
   `CliRunner` (o auxiliar de testes que roda o `earshot.exe` real) define `EARSHOT_STARTUP_NAME=EarshotTests.<guid>`.
3. `ffd3ac5` (05/12/2026, o último commit antes deste retrato), "uma cópia com o seu próprio EARSHOT_HOME tem uma
   entrada de iniciar com o Windows só dela, então nunca lê, substitui nem remove a do Earshot instalado". O nome
   passa a ser `InstanceName("Earshot", home)`: `"Earshot"` para a cópia instalada, `"Earshot."` + 16 dígitos
   hexadecimais para uma cópia com a sua própria pasta, exatamente como os locks dela.

| Situação | Nome do valor |
|---|---|
| Earshot instalado | `Earshot` |
| `EARSHOT_HOME=C:\sandbox\home` | `Earshot.` + os 8 primeiros bytes do SHA-256 de `C:\SANDBOX\HOME`, em hexadecimal |
| `EARSHOT_STARTUP_NAME=Earshot.Tests.1` | `Earshot.Tests.1` (vence tudo) |

O resto é o `Microsoft.Win32.Registry` puro:

```csharp
public static string? GetCommand()
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey);
    return key?.GetValue(ValueName) as string;
}

public static bool IsEnabled => GetCommand() is not null;

public static string BuildCommand(string executablePath, string arguments) => $"\"{executablePath}\" {arguments}".TrimEnd();

public static void Enable(string executablePath, string arguments = "run --background")
{
    using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
    key.SetValue(ValueName, BuildCommand(executablePath, arguments), RegistryValueKind.String);
}

public static void Disable()
{
    using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
    key?.DeleteValue(ValueName, throwOnMissingValue: false);
}
```

- O valor é `"C:\Users\...\Programs\Earshot\earshot.exe" run --background` (caminho *ilustrativo*). O caminho do
  exe fica entre aspas porque pode conter espaços; `TrimEnd` remove o espaço final quando não há argumentos.
- `Enable` usa `CreateSubKey`, que abre a chave ou a cria.
- `Disable` usa `throwOnMissingValue: false`: desativar duas vezes não tem problema.
- Tanto a CLI (`earshot startup enable`, o `OfferStartup` do assistente) quanto o app (`RecordingViewModel`,
  `SetupViewModel`) registram a **linha de comando** com `run --background`, nunca o app (README: "Mesmas
  configurações, mesma inicialização").

No logon, `earshot.exe run --background` inicia *sem* a variável `EARSHOT_BACKGROUND=1`, então o `RunCommand`
inicia uma cópia invisível de si mesmo (`BackgroundMode.Start`, `CREATE_NO_WINDOW`) e sai. Veja
[Segundo plano e ícone perto do relógio](cli-background-and-tray.md).

> ⚠️ **Atenção.** Uma entrada Run do registro não consegue levar variáveis de ambiente. A entrada que uma cópia
> com o seu próprio `EARSHOT_HOME` escreve (`Earshot.<hash>`) inicia aquele executável no logon **sem** o
> `EARSHOT_HOME` (a menos que o usuário tenha definido a variável para a conta inteira, e nesse caso o Earshot
> instalado também a vê). Essa cópia então usa as pastas de dados padrão e o lock padrão. O nome separado protege
> a entrada instalada de ser substituída ou removida, que é o que o commit promete; ele não torna "portátil" a
> inicialização da própria cópia no logon. (Está nas constatações.)

> ⚠️ **Atenção.** `IsEnabled` só confere que o valor existe. Ele não confere se o caminho ainda aponta para um
> `earshot.exe` existente, nem se o usuário desligou a entrada em *Configurações → Aplicativos → Inicialização*
> (o Windows registra isso numa chave `StartupApproved` separada, que o Earshot não lê).

## ApiKeyVault

Arquivo: [`ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)

Quando `Details.Provider` é `anthropic`, `openai` ou `google`, o Earshot precisa da chave de API daquele provedor.
Ela não pode estar no `config.json` (um arquivo simples que os usuários copiam, compartilham e incluem em
backups). O comentário da classe:

> As chaves de API dos provedores de IA, guardadas no Gerenciador de Credenciais do Windows (o que o Windows
> recomenda para apps de desktop): criptografadas pelo Windows com o logon do usuário (DPAPI), só neste
> computador, e nunca nos arquivos do Earshot. Cada provedor tem uma entrada, "Earshot/&lt;provider&gt;" (com um
> sufixo para uma cópia rodando com o seu próprio EARSHOT_HOME, para que uma cópia de teste nunca veja as chaves
> reais). O usuário pode vê-las ou apagá-las em Painel de Controle → Gerenciador de Credenciais.

e o seu limite, dito com honestidade:

> Como qualquer armazenamento de segredos de desktop, ele não protege uma chave contra um programa malicioso que
> já esteja rodando como o mesmo usuário.

O conceito é explicado em [Gerenciador de Credenciais](../08-concepts/credential-manager.md). O commit `2d3a5f9`
("Details: escrever os detalhes das reuniões pela API de um provedor de IA") o adicionou; `c110417` adicionou
`Hint`/`TryHint`.

### Constantes e construção

```csharp
public const int MaxKeyLength = 512;

private const uint CredTypeGeneric = 1;
private const uint CredPersistLocalMachine = 2; // this computer only: never roams to other computers with the profile
private const int ErrorNotFound = 1168;

private readonly string _prefix;

public ApiKeyVault()
    : this(EarshotPaths.InstanceName("Earshot"))
{
}

public ApiKeyVault(string prefix) => _prefix = prefix;

public string TargetOf(string provider) => $"{_prefix}/{provider}";
```

| Constante | Nome no Win32 | Significado |
|---|---|---|
| `1` | `CRED_TYPE_GENERIC` | Um segredo genérico de um aplicativo (não uma senha de logon do Windows) |
| `2` | `CRED_PERSIST_LOCAL_MACHINE` | Mantido entre logons, só nesta máquina (não `CRED_PERSIST_ENTERPRISE`, que acompanha o perfil móvel) |
| `1168` | `ERROR_NOT_FOUND` | "Elemento não encontrado": essa credencial não existe |

O nome de destino (target) é `Earshot/anthropic` para a cópia instalada. Os testes usam
`new ApiKeyVault("EarshotTests." + guid)` por meio de `TestVault`, que remove as suas entradas no final.

### As declarações P/Invoke

```csharp
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
private struct Credential
{
    public uint Flags;
    public uint Type;
    public string TargetName;
    public string? Comment;
    public long LastWritten;
    public uint CredentialBlobSize;
    public nint CredentialBlob;
    public uint Persist;
    public uint AttributeCount;
    public nint Attributes;
    public string? TargetAlias;
    public string? UserName;
}

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredWriteW(ref Credential credential, uint flags);

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, uint type, uint flags, out nint credential);

[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool CredDeleteW(string target, uint type, uint flags);

[DllImport("advapi32.dll")]
private static extern void CredFree(nint buffer);
```

`Credential` espelha a estrutura Win32 `CREDENTIALW` campo a campo, na mesma ordem (`LayoutKind.Sequential`).
`LastWritten` é um `FILETIME` (duas metades de 32 bits), declarado como um `long` de 64 bits do mesmo tamanho.
`CharSet.Unicode` faz os campos `string` serem convertidos (marshal) como `LPWSTR` UTF-16, que é o que as funções
`W` esperam. `SetLastError = true` permite que `Marshal.GetLastWin32Error()` leia o código de erro depois de uma
falha. Veja [P/Invoke](../08-concepts/p-invoke.md).

### `Save`

```csharp
public void Save(string provider, string key)
{
    key = key.Trim();
    if (Problem(key) is { } problem)
    {
        throw new ArgumentException(problem, nameof(key));
    }

    var blob = Encoding.UTF8.GetBytes(key);
    var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
    try
    {
        var credential = new Credential
        {
            Type = CredTypeGeneric,
            TargetName = TargetOf(provider),
            Comment = "Earshot: API key used to write meeting details",
            CredentialBlobSize = (uint)blob.Length,
            CredentialBlob = handle.AddrOfPinnedObject(),
            Persist = CredPersistLocalMachine,
            UserName = provider,
        };
        if (!CredWriteW(ref credential, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
        }
    }
    finally
    {
        CryptographicOperations.ZeroMemory(blob);
        handle.Free();
    }
}
```

1. Remove os espaços das pontas (uma chave colada muitas vezes vem com uma quebra de linha) e confere o formato
   com `Problem`.
2. Codifica a chave como bytes UTF-8: o "credential blob" é feito de bytes crus.
3. **Fixa** o array na memória (`GCHandle.Alloc(..., Pinned)`): o Windows recebe o endereço do array, e o garbage
   collector não pode movê-lo enquanto `CredWriteW` o lê.
4. Preenche a estrutura e chama `CredWriteW`; ela cria ou substitui a entrada (salvar duas vezes substitui, teste
   `The_vault_keeps_keys_in_the_credential_manager_apart_per_provider`).
5. No `finally`: sobrescreve o array de bytes com zeros (`CryptographicOperations.ZeroMemory`, que o JIT não
   elimina na otimização) e libera a fixação. Os bytes da chave não ficam perdidos na memória gerenciada depois
   da chamada. (A `string` em si é imutável e não pode ser apagada; é uma limitação das strings do .NET em geral.)

### `Read`, `Has`, `Hint`, `TryHint`, `Remove`

```csharp
public string? Read(string provider)
{
    if (!CredReadW(TargetOf(provider), CredTypeGeneric, 0, out var pointer))
    {
        var error = Marshal.GetLastWin32Error();
        return error == ErrorNotFound ? null : throw new Win32Exception(error, "Windows could not read the key from the Credential Manager.");
    }

    try
    {
        var credential = Marshal.PtrToStructure<Credential>(pointer);
        if (credential.CredentialBlobSize == 0 || credential.CredentialBlob == 0)
        {
            return null;
        }

        var blob = new byte[credential.CredentialBlobSize];
        Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
        try
        {
            return Encoding.UTF8.GetString(blob);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }
    }
    finally
    {
        CredFree(pointer);
    }
}
```

`CredReadW` aloca um `CREDENTIALW` em memória não gerenciada e devolve o endereço dele. O código copia a
estrutura para um `Credential` gerenciado (`PtrToStructure`), copia os bytes do blob para um array gerenciado, os
decodifica, apaga o array e, em todos os casos, devolve a memória com `CredFree`. "Não encontrado" é uma resposta
normal (`null`); qualquer outro erro é uma exceção.

| Método | Comportamento |
|---|---|
| `Has(provider)` | `Read(provider) is not null` |
| `Hint(provider)` | `"…"` + os 4 últimos caracteres, ou `null` (chaves com 4 caracteres ou menos dão `null`) |
| `TryHint(provider)` | como `Hint`, mas também `null` quando o Gerenciador de Credenciais não pode ser lido (`Win32Exception`): para telas que só mostram um estado |
| `Remove(provider)` | `CredDeleteW`; `true` quando apagou, `false` quando não havia nenhuma, exceção nos outros erros |

`Hint` existe para que o app e `earshot details key` possam mostrar *qual* chave está salva ("…WXYZ") sem nunca
exibi-la.

### `Problem` — isto parece uma chave?

```csharp
public static string? Problem(string key) => key switch
{
    { Length: 0 } => "The key is empty.",
    { Length: > MaxKeyLength } => "The key is too long.",
    _ when key.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > '~') => "The key has spaces or characters that keys do not have.",
    { Length: < 16 } => "The key is too short.",
    _ => null,
};
```

As chaves dos provedores são ASCII imprimível sem espaços (`c > '~'` rejeita qualquer coisa acima do ASCII 126,
como `é`) e têm de 40 a 200 caracteres, mais ou menos. As verificações rodam em ordem, então uma chave vazia diz
"empty", e não "too short". O objetivo é pegar uma colagem errada (uma frase, uma chave com espaço) antes de ela
ser guardada.

## ChildProcessJob

Arquivo: [`ChildProcessJob.cs`](../../../../src/Earshot.Core/Platform/ChildProcessJob.cs)

> "Um job do Windows que encerra os processos adicionados a ele quando o Earshot sai, mesmo quando ele cai ou é
> encerrado à força, para que um processo auxiliar (o modelo de linguagem local) nunca sobreviva a ele segurando
> memória e a placa de vídeo."

Adicionado junto com o modelo de linguagem local (commit `db5b6a5`, "iniciado só para a tarefa, como um processo
filho ligado ao Earshot"). O único chamador é `LlamaServer.StartAsync`, logo depois de `process.Start()`. O
conceito é explicado em [Job objects](../08-concepts/job-objects.md).

Por que ele é necessário: o `llama-server.exe` pode ocupar gigabytes de RAM e de memória da GPU. O Earshot o para
no `DisposeAsync` depois de cada lote, mas uma queda, um encerramento pelo Gerenciador de Tarefas ou um logoff
pulam o `Dispose`. O Windows **não** encerra os processos filhos quando o pai morre. Um job object com "kill on
close" encerra.

```csharp
private const int JobObjectExtendedLimitInformation = 9;
private const uint KillOnJobClose = 0x2000;

private static readonly Lazy<nint> Job = new(Create);

public static bool Add(Process process)
{
    try
    {
        return Job.Value != 0 && AssignProcessToJobObject(Job.Value, process.Handle);
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
    {
        return false;
    }
}
```

- `Lazy<nint>`: o job é criado na primeira vez em que um auxiliar é adicionado, uma vez por processo do Earshot,
  de forma thread-safe. Um gravador que nunca escreve detalhes nunca cria um.
- `0` significa "a criação falhou": `Add` devolve `false` e o auxiliar roda mesmo assim, só que sem a garantia.
- `process.Handle` lança `InvalidOperationException` se o processo já saiu; isso também vira um `false`
  silencioso.

```csharp
private static nint Create()
{
    var job = CreateJobObjectW(0, null);
    if (job == 0)
    {
        return 0;
    }

    var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose } };
    var size = Marshal.SizeOf<ExtendedLimitInformation>();
    var buffer = Marshal.AllocHGlobal(size);
    try
    {
        Marshal.StructureToPtr(info, buffer, false);
        if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)size))
        {
            CloseHandle(job);
            return 0;
        }
    }
    finally
    {
        Marshal.FreeHGlobal(buffer);
    }

    return job; // never closed: Windows closes it when Earshot exits, which kills the children
}
```

1. `CreateJobObjectW(NULL, NULL)`: segurança padrão, **sem nome** (ninguém mais precisa encontrá-lo).
2. Monta um `JOBOBJECT_EXTENDED_LIMIT_INFORMATION` cuja única configuração é
   `LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` (`0x2000`).
3. Copia-o para a memória não gerenciada e o passa com a classe de informação `9`
   (`JobObjectExtendedLimitInformation`). A flag kill-on-close só é aceita pela estrutura *estendida*, e é por isso
   que a estrutura inteira (com os contadores de E/S e os limites de memória deixados em zero) é declarada.
4. Nunca fecha o handle. Quando o processo do Earshot termina (normalmente ou não), o Windows fecha todos os
   handles dele; o último handle do job desaparece, e o limite kill-on-close encerra todo processo que ainda está
   no job.

As assinaturas P/Invoke:

```csharp
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
private static extern nint CreateJobObjectW(nint attributes, string? name);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool SetInformationJobObject(nint job, int infoClass, nint info, uint length);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool AssignProcessToJobObject(nint job, nint process);

[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
private static extern bool CloseHandle(nint handle);
```

As três estruturas (`BasicLimitInformation`, `IoCounters`, `ExtendedLimitInformation`) copiam os layouts do Win32.
Campos que são `SIZE_T`/`ULONG_PTR` em C são `nuint` aqui, para que o tamanho deles acompanhe o processo (8 bytes
no x64).

> ⚠️ **Atenção.** O auxiliar é adicionado *depois* de `process.Start()`. Se o Earshot morresse nos microssegundos
> entre as duas chamadas, o auxiliar não estaria no job. Iniciar um processo diretamente dentro de um job exige
> `CreateProcess` com `CREATE_SUSPENDED` (ou um `PROC_THREAD_ATTRIBUTE_JOB_LIST`), o que o `Process.Start` não
> expõe. Para um auxiliar iniciado algumas vezes por dia, essa janela é desprezível.

## Hotkey e HotkeyModifiers

Arquivo: [`Hotkey.cs`](../../../../src/Earshot.Core/Platform/Hotkey.cs)

`Screenshots.Hotkey` é texto (`"Shift+Win+X"`). O `RegisterHotKey` do Windows quer dois números: uma máscara de
modificadores e um código de tecla virtual. `Hotkey.TryParse` converte um no outro e dá um erro legível para
entradas ruins. O registro em si (`RegisterHotKey`, o loop de mensagens) fica na CLI: veja
[Capturas de tela](cli-screenshots.md) e [Teclas de atalho globais](../08-concepts/global-hotkeys.md). Adicionado no commit
`6799fa8` ("Capturar a janela em primeiro plano durante uma reunião com um atalho global"). `TaskDetection.Hotkey`
(`"Shift+Win+K"`) passa pelo mesmo interpretador; quem o registra é o `GlobalHotkey` da CLI.

```csharp
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string KeyName)
```

Os valores do enum são exatamente os `MOD_ALT`, `MOD_CONTROL`, `MOD_SHIFT`, `MOD_WIN` do Win32, então o
`ScreenshotHotkey` passa `(uint)_hotkey.Modifiers | ModNoRepeat` direto para o `RegisterHotKey`.

### `TryParse`

```csharp
public static bool TryParse(string? text, [NotNullWhen(true)] out Hotkey? hotkey, [NotNullWhen(false)] out string? error)
{
    hotkey = null;
    var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
    if (parts.Length == 0 || parts.Any(p => p.Length == 0))
    {
        error = "expected a shortcut such as \"Shift+Win+X\"";
        return false;
    }
```

Divide em `+` e remove os espaços (`"win + shift + x"` funciona). Qualquer parte vazia (`""`, `"Shift+"`) é um
erro. Uma consequência: a própria tecla `+` não pode ser usada.

```csharp
    var modifiers = HotkeyModifiers.None;
    foreach (var part in parts[..^1])
    {
        if (!ModifierNames.TryGetValue(part, out var modifier))
        {
            error = $"unknown modifier '{part}' (use Ctrl, Alt, Shift or Win)";
            return false;
        }

        if (modifiers.HasFlag(modifier))
        {
            error = $"modifier '{part}' is repeated";
            return false;
        }

        modifiers |= modifier;
    }
```

Toda parte exceto a última precisa ser um modificador: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`
(maiúsculas ou minúsculas). Um modificador repetido (`Shift+Shift+X`, ou `Ctrl+Control+X`) é recusado.

```csharp
    if (!TryParseKey(parts[^1], out var code, out var name))
    {
        error = ModifierNames.ContainsKey(parts[^1])
            ? "the shortcut must end with a key, e.g. \"Shift+Win+X\""
            : $"unknown key '{parts[^1]}' (use A-Z, 0-9, F1-F24, PrintScreen, Space, arrows...)";
        return false;
    }

    var candidate = new Hotkey(modifiers, code, name);
    if (modifiers == HotkeyModifiers.None && !candidate.CanStandAlone)
    {
        error = "add at least one modifier (Ctrl, Alt, Shift or Win) so normal typing is not captured";
        return false;
    }

    hotkey = candidate;
    error = null;
    return true;
}
```

A última parte precisa ser uma tecla. Se for um modificador (`Shift+Win`), a mensagem diz isso especificamente.
Uma tecla sem modificador é recusada, a menos que "possa ficar sozinha":

```csharp
private bool CanStandAlone => VirtualKey is 0x2C or 0x13 or (>= 0x7C and <= 0x87); // PrintScreen, Pause, F13-F24
```

Um atalho global **engole** a tecla para todos os outros programas. Registrar um `X` puro tornaria impossível
digitar um x em qualquer lugar. PrintScreen, Pause e F13–F24 (que a maioria dos teclados nem tem) são seguras
sozinhas. `F5` sozinha é recusada (é "atualizar" em todo lugar).

`TryParseKey` mapeia o nome da tecla para um código de tecla virtual:

| Entrada | Código | Nome normalizado |
|---|---|---|
| uma letra ou dígito ASCII | o código do caractere em maiúscula (`'X'` = `0x58`, `'5'` = `0x35`) | o caractere em maiúscula |
| `F1`–`F24` | `0x70 + n - 1` (`F9` = `0x78`, `F13` = `0x7C`) | `F<n>` |
| `Space`, `PageUp`, `PageDown`, `End`, `Home`, `Left`, `Up`, `Right`, `Down`, `PrintScreen`/`PrtSc`, `Insert`, `Delete`, `Pause` | da tabela `NamedKeys` | o nome da tabela (`PrtSc` → `PrintScreen`) |

O truque para letras e dígitos: o Win32 escolheu os códigos de tecla virtual `0x30`–`0x39` e `0x41`–`0x5A` iguais
aos códigos ASCII de `0`–`9` e `A`–`Z`, então `code = c` funciona.

`ToString()` remonta um texto canônico numa ordem fixa (`Ctrl`, `Alt`, `Shift`, `Win`, tecla): `"win + shift +
x"` → `"Shift+Win+X"`, `"Alt+PrtSc"` → `"Alt+PrintScreen"`. O app mostra essa forma.

## O mutex `Tasks`

Mais um objeto nomeado do kernel fica fora desta pasta: o `TaskStore` (em
[`TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs)) abre o mutex
`EarshotPaths.KernelObjectName("Tasks")` em volta de toda escrita de um arquivo de tarefas (`Update`,
`UpdateMeeting`, `Move`). O gravador e o app escrevem o `tasks.json`, então cada um lê, altera e escreve o arquivo
enquanto é dono do mutex. Ele espera até 30 segundos; se não consegue o mutex, lança uma `IOException` ("The task
files are busy") e não escreve nada. Uma `AbandonedMutexException` (o outro processo morreu no meio da escrita)
conta como posse: o arquivo está inteiro de qualquer jeito, porque é escrito à parte antes. Ao contrário da trava do
`EngineControl`, este mutex só fica com um dono durante uma escrita, na thread que chamou. Veja
[Detecção de tarefas](core-task-detection.md#arquivos-e-processos).

## AppPageRequest

Arquivo: [`AppPageRequest.cs`](../../../../src/Earshot.Core/Platform/AppPageRequest.cs)

> "Asks the Earshot app to show one of its pages (e.g. "tasks", from a tray balloon): the page is written to a
> small file the app reads when it opens or is brought to the front. A request older than a minute is ignored."
> (comentário da classe)

O balão da bandeja de uma tarefa encontrada durante uma reunião abre o app na página *Tarefas*. O gravador e o app
são dois processos, e o app pode já estar aberto, então o gravador não pode passar um argumento. Em vez disso, ele
escreve a chave da página num arquivo:

| Membro | O que faz |
|---|---|
| `FilePath` | `EarshotPaths.LocalDir\open-page.txt` (assim uma cópia com `EARSHOT_HOME` tem o seu) |
| `Write(page)` | Cria a pasta e escreve a chave. Uma `IOException` ou `UnauthorizedAccessException` é ignorada: o app abre mesmo assim, na última página. |
| `Take()` | A página pedida, uma vez só: lê o arquivo apenas se ele foi escrito há menos de um minuto (`MaxAge`), apaga-o de qualquer jeito e devolve o texto aparado ou `null`. Erros de E/S dão `null`. |

`TrayIcon.OpenApp(page)` chama `Write` e depois abre o app (`Shell.Open`), que ou o inicia ou, pelo
[`FrontWindow`](#frontwindow), traz a janela aberta para a frente. O app chama `Take()` em dois lugares: `ShowMain`
(quando não há `EARSHOT_APP_PAGE`) e `BringToFront`, e depois `Navigate(page)`. O limite de um minuto impede que um
pedido antigo leve o usuário para outra página muito depois.

## Executables

Arquivo: [`Executables.cs`](../../../../src/Earshot.Core/Platform/Executables.cs)

> "O Earshot distribui dois programas lado a lado: a linha de comando (earshot.exe), que também roda o gravador em
> segundo plano, e o app (earshot-app.exe), uma janela por cima desse mesmo gravador para quem prefere não usar
> um terminal."

| Membro | O que é / faz |
|---|---|
| `CliFileName` | `"earshot.exe"` |
| `AppFileName` | `"earshot-app.exe"` |
| `CliVariable` | `"EARSHOT_CLI"`: muda onde o app procura o `earshot.exe` (builds de desenvolvimento, testes) |
| `FindApp(cliPath = null)` | `earshot-app.exe` na mesma pasta da CLI (ou deste processo), se existir |
| `FindCli(appPath = null)` | `EARSHOT_CLI` se ela apontar para um arquivo existente (tornado absoluto); senão, `earshot.exe` ao lado do app |
| `InstalledPath(processPath)` | o nome instalado de um programa que pode estar rodando a partir de um arquivo `.old` |

`InstalledPath` existe por causa de como as atualizações funcionam (veja [Atualizações](core-updates.md#swap)): o
arquivo em execução é renomeado para `earshot-app.exe.old` (ou `.old2`, `.old3`...), e o Windows então informa esse
nome como o caminho do processo.

```csharp
public static string InstalledPath(string processPath)
{
    var name = Path.GetFileName(processPath);
    var old = name.LastIndexOf(".exe.old", StringComparison.OrdinalIgnoreCase);
    return old > 0 && name[(old + ".exe.old".Length)..].All(char.IsAsciiDigit)
        ? Path.Combine(Path.GetDirectoryName(processPath) ?? "", name[..(old + ".exe".Length)])
        : processPath;
}
```

Encontra `.exe.old`; se tudo depois disso for dígito (possivelmente nenhum), corta o nome depois de `.exe`. Assim,
`earshot-app.exe.old2` → `earshot-app.exe`, mas `earshot-app.exe.older` fica como está (teste
`AnUpdatedWindowFindsItsInstalledFile`). O app o usa para ler o carimbo do arquivo *instalado*
(`AppUpdater.Stamp`) e para se reiniciar a partir do caminho instalado, e não do `.old` de onde ainda está rodando.

## Shell

Arquivo: [`Shell.cs`](../../../../src/Earshot.Core/Platform/Shell.cs)

"Abre arquivos, pastas e links com o que o Windows usa para eles (para o app e para o ícone perto do relógio)."
O commit `295ebd1` ("o app e o ícone perto do relógio abrem arquivos e pastas por meio de um único Shell") juntou
duas cópias deste código.

```csharp
public static void Open(string target)
{
    try
    {
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
    {
        Log.Warning($"Could not open '{target}': {ex.Message}");
    }
}
```

`UseShellExecute = true` significa "faça o que um clique duplo no Explorer faz" (`ShellExecuteEx`): um arquivo
`.md` abre no editor de Markdown do usuário, uma pasta no Explorer, uma URL `https://` no navegador. No .NET Core e
posteriores o padrão é `false`, então é preciso definir. Um arquivo ausente ou uma extensão sem associação vai para
o log, sem lançar exceção: um clique em "Open transcript" nunca pode derrubar o ícone perto do relógio (teste
`Opening_what_is_not_there_is_logged_not_thrown`).

| Método | O que faz |
|---|---|
| `Reveal(file)` | Inicia `explorer.exe /select, "<file>"`: abre a pasta com o arquivo selecionado. `ArgumentList` cuida das aspas. |
| `OpenFolder(folder)` | Cria a pasta se for preciso (para que "Abrir pasta das transcrições" funcione antes da primeira reunião) e então a abre com `Open` |

> ⚠️ **Atenção.** `Open` passa `target` para o shell como está. Todo chamador passa um caminho que o Earshot
> montou ou uma URL fixa (as páginas de chaves dos provedores, os links da página Sobre). Passar texto vindo de
> uma transcrição permitiria iniciar qualquer programa; nenhum chamador faz isso. A detecção de tarefas abre os seus
> links com `AgentHandoff.Open`, não com o `Shell`: o prompt vai sempre codificado dentro de um link `codex://`,
> `claude://` ou do usuário que o `AgentHandoff.LinkProblem` aceitou (veja
> [Detecção de tarefas](core-task-detection.md#entregando-uma-tarefa)).

## E se...?

| Situação | O que acontece |
|---|---|
| O gravador cai ou é encerrado à força | O Windows fecha os handles dele; o mutex `Local\Earshot.Run` desaparece; `IsRunningElsewhere()` é `false` na hora e um novo gravador pode iniciar. |
| Dois `earshot run --background` iniciam no mesmo instante | `CreateMutexW` é atômico: exatamente um recebe `createdNew = true`; o outro sai com código 1. |
| `earshot stop` quando nenhum gravador está rodando | `IsRunningElsewhere()` é false → "Earshot is not running.", código de saída 0. |
| O gravador está rodando mas o seu evento de stop ainda não existe (bem no início da inicialização) | `RequestStop()` devolve `false`; `StopCommand` diz "not running". O lock é pego antes de os listeners serem registrados, então a janela é curta. |
| Uma cópia de desenvolvimento com `EARSHOT_HOME` roda ao lado da instalada | Todos os nomes levam o sufixo da cópia: lock, sinais, papel de janela, entradas do cofre e valor de inicialização separados. |
| Uma segunda janela do app é aberta | `TryClaim` falha (o mutex tem dono), ela sinaliza `...Dashboard.Show` e sai; a primeira janela vem para a frente. |
| O app abre enquanto um dashboard do terminal está aberto | `RequestClose()` faz o dashboard ceder o lugar; o app espera até 5 s pelo papel. |
| A janela anterior caiu | `WaitOne` lança `AbandonedMutexException`; ela é capturada e a nova janela assume o papel. |
| O Gerenciador de Credenciais está indisponível (política, problema de perfil móvel) | `Read`/`Save`/`Remove` lançam `Win32Exception` com uma mensagem; `TryHint` mostra "no key". |
| O `llama-server.exe` está rodando e o Earshot é encerrado à força | O último handle do job fecha; o Windows encerra o `llama-server.exe`. |
| O gravador e o app escrevem o `tasks.json` no mesmo instante | Um espera pelo mutex `Tasks` (até 30 s); a alteração do outro nunca se perde. |
| O usuário clica no balão de uma tarefa na bandeja | `AppPageRequest.Write("tasks")`; depois o app abre (ou vem para a frente) e `Take()` o leva à página *Tarefas*. |
| `Screenshots.Hotkey` é `"F5"` | `TryParse` falha ("add at least one modifier"); o `ConfigValidator` relata isso quando `Screenshots.Enabled`. |
| O usuário move a pasta de instalação | O valor Run ainda aponta para o caminho antigo; `IsEnabled` ainda diz `true`; nada inicia no logon até que seja ativado de novo. |

## Configurações que afetam este módulo

| Configuração / variável | Usada por | Efeito |
|---|---|---|
| `Screenshots.Hotkey` | `Hotkey.TryParse` (via validador e `ScreenshotHotkey`) | O atalho; só vale depois de reiniciar |
| `TaskDetection.Hotkey` | `Hotkey.TryParse` (via validador e `GlobalHotkey`) | O atalho "tem uma tarefa aqui"; vale ao vivo, registrado só enquanto `TaskDetection.Enabled` |
| `Details.Provider` | chamadores do `ApiKeyVault` | De qual provedor a chave é lida |
| `EARSHOT_HOME` | `EarshotPaths` → `EngineControl`, `FrontWindow`, `ApiKeyVault`, `StartupRegistration`, `TaskStore`, `AppPageRequest` | Nomes por cópia (e a pasta do `open-page.txt`) |
| `EARSHOT_STARTUP_NAME` | `StartupRegistration` | Substitui o nome do valor Run (testes) |
| `EARSHOT_CLI` | `Executables.FindCli` | Onde o app encontra o `earshot.exe` |

Nenhuma chave de `EarshotOptions` muda `EngineControl`, `FrontWindow`, `ChildProcessJob`, `Executables` ou `Shell`.

## Testes

| Classe de teste (arquivo) | Teste | O que ele prova |
|---|---|---|
| `StartupRegistrationTests` ([StartupRegistrationTests.cs](../../../../tests/Earshot.Tests/Platform/StartupRegistrationTests.cs)) | `The_installed_earshot_keeps_its_entry_and_a_copy_with_its_own_home_gets_another` | `"Earshot"` sem pasta própria; `Earshot.<hash>` com uma, o mesmo para a mesma pasta com qualquer combinação de maiúsculas/minúsculas; `EARSHOT_STARTUP_NAME` vence. Ele testa só o `NameFor`: nunca escreve no registro. |
| `ShellTests` ([ShellTests.cs](../../../../tests/Earshot.Tests/Platform/ShellTests.cs)) | `Opening_what_is_not_there_is_logged_not_thrown` | um arquivo ausente não lança exceção |
| `FrontWindowTests` ([FrontWindowTests.cs](../../../../tests/Earshot.App.Tests/FrontWindowTests.cs)) | `OpeningAgainBringsTheOpenWindowForward` | uma segunda tentativa de pegar o papel falha e o `bringToFront` do primeiro detentor roda |
| | `TheAppCanAskTheDashboardToGiveWay` | `RequestClose` + uma tentativa com espera de 5 s tem sucesso assim que o dashboard libera |
| | `WithoutAnOpenWindowNothingIsSignaled` | `AskToShow`/`RequestClose` devolvem `false` quando ninguém está escutando |
| | `TheAppDoesNotCloseWhenAskedToGiveWay` | um detentor sem handler de fechamento não tem evento de close |
| `ExecutablesTests` ([ExecutablesTests.cs](../../../../tests/Earshot.App.Tests/ExecutablesTests.cs)) | `AnUpdatedWindowFindsItsInstalledFile` | `.old`, `.old2` → nome instalado; `.older` intocado |
| | `FindsTheOtherProgramNextToIt` | `FindApp`/`FindCli` só encontram o irmão quando ele existe |
| `ApiSettingsTests` ([ApiSettingsTests.cs](../../../../tests/Earshot.Tests/Details/ApiSettingsTests.cs)) | `The_vault_keeps_keys_in_the_credential_manager_apart_per_provider` | salvar (sem espaços nas pontas), ler, dica `…WXYZ`, substituir, remover — contra o Gerenciador de Credenciais real com um prefixo de teste |
| | `The_vault_refuses_what_is_not_a_key` | vazia, curta, com espaços, não ASCII, longa demais |
| | `A_copy_with_its_own_home_has_its_own_vault` | `InstanceName` com e sem pasta própria; formato do `TargetOf` |
| | `Removing_a_missing_key_from_a_vault_is_not_an_error` | `Remove` devolve `false` |
| `HotkeyTests` ([ScreenshotTests.cs](../../../../tests/Earshot.Tests/Screenshots/ScreenshotTests.cs)) | `Parses_shortcuts` | 8 formas válidas e o `ToString` canônico delas |
| | `Rejects_invalid_shortcuts` | `null`, `""`, `Shift+`, `Shift+Win`, `Hyper+X`, `Shift+Shift+X`, `Ctrl+Comma`, `X`, `F5`, `Ctrl+F25` |
| | `Validator_checks_the_shortcut_only_when_screenshots_are_enabled` | a regra é pulada quando estão desativadas |

`EngineControl` e `ChildProcessJob` não têm testes unitários próprios. O `EngineControl` é exercitado por
`CommandTests` ([`tests/Earshot.Tests/Cli/CommandTests.cs`](../../../../tests/Earshot.Tests/Cli/CommandTests.cs)),
que roda o `earshot.exe` real num `EARSHOT_HOME` privado por meio do `CliRunner`:

| Teste | O que ele prova aqui |
|---|---|
| `Control_commands_without_earshot_running_say_so_and_succeed` | `earshot skip --yes` e `earshot stop` sem gravador imprimem "Earshot is not running." e saem com 0 |
| `Moving_folders_waits_for_earshot_to_be_closed` | o próprio teste cria `new Mutex(true, EarshotPaths.KernelObjectName("Run", cli.Home))`, ou seja, "outro Earshot desta pasta"; `models move`, `recordings move` e `gpu remove` então recusam com código de saída 1. Isso também mostra que o nome por pasta é o que a CLI usa de verdade. |
| `Startup_status_reads_its_own_registry_value` | `earshot startup status` numa cópia com pasta própria e `EARSHOT_STARTUP_NAME` lê o seu próprio valor (ausente): "disabled" |

Veja [Testes](../04-tests/01-tests.md) para saber como o `CliRunner` funciona.

## Autoavaliação

1. Por que o `EngineControl` considera o gravador "rodando" quando o mutex *existe*, e não quando ele *tem
   dono*?
   <details><summary>Resposta</summary>A existência é fácil de testar a partir de qualquer processo
   (<code>TryOpenExisting</code>) e desaparece automaticamente quando o processo detentor morre, porque o Windows
   fecha os handles dele. A posse é por thread, e o código assíncrono do gravador pode liberar a partir de outra
   thread; usar a existência evita depender disso.</details>
2. Por que o `FrontWindow` cria uma thread dedicada só para manter um mutex?
   <details><summary>Resposta</summary>Um mutex pertence à thread que o adquiriu e precisa ser liberado por essa
   mesma thread. O código de interface e o assíncrono mudam de thread, então uma thread de vida longa adquire o
   mutex, responde aos eventos de show/close e o libera.</details>
3. O que daria errado se o `Signal` do `EngineControl` criasse o evento (`new EventWaitHandle(..., name)`) em vez
   de abri-lo?
   <details><summary>Resposta</summary>Ele sempre teria "sucesso", mesmo sem gravador, então o <code>earshot
   stop</code> não conseguiria dizer ao usuário que nada está rodando, e o <code>earshot retry</code> nunca
   recorreria a fazer o trabalho ele mesmo.</details>
4. Em que o `ChildProcessJob` se apoia para encerrar o `llama-server.exe` quando o Earshot é encerrado pelo
   Gerenciador de Tarefas?
   <details><summary>Resposta</summary>O job é criado com <code>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</code> e o
   handle dele nunca é fechado pelo Earshot. Quando o processo morre, o Windows fecha todos os handles dele; o
   último handle do job desaparece e o Windows encerra todo processo que está no job.</details>
5. Por que `F5` é recusada como atalho de captura de tela, mas `PrintScreen` é aceita?
   <details><summary>Resposta</summary>Um atalho global registrado engole a tecla em todo lugar. Uma tecla sem
   modificador só é permitida se não for usada na digitação normal: PrintScreen, Pause e F13–F24. A F5 é usada por
   navegadores e editores.</details>
6. Que nome de valor Run uma cópia iniciada com `EARSHOT_HOME=D:\dev` escreve, e por quê?
   <details><summary>Resposta</summary><code>Earshot.</code> seguido de 16 dígitos hexadecimais do SHA-256 de
   <code>D:\DEV</code> (<code>EarshotPaths.InstanceName</code>). Assim, ativar ou desativar a inicialização numa
   cópia de teste ou de desenvolvimento nunca substitui nem remove o valor <code>Earshot</code> do Earshot
   instalado (commit <code>ffd3ac5</code>).</details>
7. Depois de `ApiKeyVault.Save`, que cópias da chave continuam na memória do Earshot?
   <details><summary>Resposta</summary>O array de bytes UTF-8 é zerado e liberado da fixação no
   <code>finally</code>. A <code>string</code> original (e a sua cópia sem espaços nas pontas) continuam até que
   o garbage collector reutilize aquela memória: as strings do .NET são imutáveis e não podem ser apagadas.</details>
