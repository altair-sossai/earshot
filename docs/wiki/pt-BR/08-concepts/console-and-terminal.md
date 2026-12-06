# Console e terminal

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um programa de console do Windows conversa com um *console* (uma tela de texto com um buffer de
> entrada e modos, hospedada pelo conhost ou pelo Windows Terminal) por meio de três streams padrão, e pode ser
> avisado sobre um Ctrl+C, o fechamento da janela ou o desligamento do Windows por meio de *eventos de controle*.

## O problema que resolve

O `earshot.exe` é um programa de console, mas um programa de console incomum. Ele pode:

- mostrar um painel ao vivo que se redesenha a cada segundo num terminal;
- rodar por horas sem janela nenhuma (o gravador em segundo plano);
- ser fechado pelo usuário com o ✕ da janela durante uma gravação e, mesmo assim, salvar o áudio;
- ser iniciado por um agente de IA que conversa com ele por stdin/stdout (`earshot mcp`), em que uma única linha de
  texto perdida quebraria o protocolo;
- ser rodado pelos testes, que precisam de texto puro, sem cores.

Cada uma dessas situações depende de como o console do Windows funciona. Esta página apresenta o modelo por trás
delas.

## Analogia

> 💡 **Analogia.** O console é uma **máquina de escrever compartilhada com um painel de controle**. O programa
> datilografa no papel (stdout/stderr) e lê do teclado (stdin). O painel de controle tem chaves (os *modos* do
> console, como o QuickEdit) e um telefone vermelho (os eventos de controle) que toca quando alguém pressiona Ctrl+C
> ou quer jogar a máquina fora. O Windows Terminal é uma sala mais nova e mais bonita que abriga a mesma máquina de
> escrever.
> Onde a analogia falha: vários programas podem compartilhar um mesmo console ao mesmo tempo (um shell e o programa
> que ele iniciou), então as chaves e o papel são compartilhados, e mudar uma chave afeta todo mundo naquela máquina.

## Como funciona

### Programas de console e programas gráficos

Todo `.exe` do Windows é marcado com um de dois *subsistemas*:

| Subsistema | Configuração no .NET | Iniciado pelo Explorador de Arquivos | Iniciado por um terminal |
|---|---|---|---|
| Console | `<OutputType>Exe</OutputType>` | Ganha uma nova janela de console | Compartilha o console do terminal; o shell espera por ele |
| GUI (gráfico) | `<OutputType>WinExe</OutputType>` | Sem console | O shell não espera; nenhum console anexado |

O `earshot.exe` é um programa de console (`src/Earshot.Cli/Earshot.Cli.csproj` diz `<OutputType>Exe</OutputType>`),
mesmo mostrando também um ícone perto do relógio (área de notificação). O app de desktop (`Earshot.App`) é um
programa gráfico.

Para rodar um programa de console **sem** janela, o processo pai passa `CREATE_NO_WINDOW`. No .NET isso é
`ProcessStartInfo.CreateNoWindow = true` com `UseShellExecute = false`. O Earshot faz isso para o gravador em
segundo plano, e o marca com uma variável de ambiente para que ele saiba qual é o seu papel:

```csharp
var info = new ProcessStartInfo(exe)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
};
// ...
info.Environment[Variable] = "1";
```

(`BackgroundMode.CreateStartInfo`; `Variable` é `"EARSHOT_BACKGROUND"`.)

### conhost e Windows Terminal

O **console host** (`conhost.exe`) é a clássica janela preta. Ele é dono do buffer de tela, do buffer de entrada e
dos modos. O **Windows Terminal** é um app separado que hospeda consoles por meio de um *pseudo console* (ConPTY).
Por compatibilidade, todo console ainda tem um handle de janela de console (`GetConsoleWindow`). No Windows Terminal,
essa janela é um substituto oculto, cujo **dono** (owner) é a janela real do terminal. O `BringToFront` do Earshot
trata os dois casos:

```csharp
var owner = GetWindow(console, 4); // GW_OWNER
var window = owner != IntPtr.Zero ? owner : console;
if (IsIconic(window))
{
    ShowWindow(window, 9); // SW_RESTORE
}

SetForegroundWindow(window);
```

`SetForegroundWindow` só funciona se o Windows permitir (um processo não pode roubar o foco quando quiser). O
processo que pede o painel primeiro chama `AllowSetForegroundWindow(ASFW_ANY)`
(`FrontWindow.AllowAnyToTakeForeground`) para que a cópia em execução possa vir para a frente.

### Streams padrão e redirecionamento

Todo processo tem stdin, stdout e stderr. Eles apontam para o console, ou para um arquivo ou pipe se quem chamou os
**redirecionou**. O .NET informa isso: `Console.IsInputRedirected`, `Console.IsOutputRedirected`. O Earshot usa
isso para decidir se há uma pessoa ali:

```csharp
public static bool Interactive => AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected;
```

(de `Ui`). Sem uma pessoa, as perguntas interativas (prompts) são puladas e o painel ao vivo não é desenhado.
`earshot mcp` vai além: se o stdin **não** está redirecionado, ele foi iniciado à mão, então imprime como conectar
um agente; caso contrário, "stdout carries the protocol only: nothing else may be written to it" (o stdout leva só
o protocolo: nada mais pode ser escrito nele) (veja [JSON-RPC e MCP](json-rpc-and-mcp.md)).

### Codificação

O console tem a sua própria *code page* (página de código). O Earshot define UTF-8 no início para que nomes e os
símbolos "✗"/"✓" sobrevivam:

```csharp
Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
```

(as primeiras linhas de `Program.cs`). `false` significa "sem byte-order mark" (BOM), que de outro modo apareceria
como lixo no início da saída redirecionada.

### Sequências de escape ANSI

Cores, negrito e movimentos do cursor são enviados como **sequências de escape** dentro do texto: `ESC [ 1 m` para
negrito, `ESC [ 0 m` para restaurar, `ESC [ 2 J` para limpar. Os consoles modernos do Windows as entendem
(processamento de terminal virtual). O Spectre.Console as escreve para você (veja
[apps de console com Spectre](../02-fundamentals/09-console-apps-with-spectre.md)). Quando a saída é capturada, elas
são ruído. O executor de testes do Earshot desliga as cores e remove o que sobra:

```csharp
start.Environment["EARSHOT_LANG"] = "en";
start.Environment["NO_COLOR"] = "1";
start.Environment["COLUMNS"] = "240";
// ...
// Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
return new CliResult(process.ExitCode, System.Text.RegularExpressions.Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
```

(`tests/Earshot.Tests/Support/CliRunner.cs`). `COLUMNS=240` dá ao Spectre um console virtual largo, para que as
tabelas não quebrem linha no meio de uma palavra.

### Modos do console e QuickEdit

`GetConsoleMode`/`SetConsoleMode` leem e alteram flags do buffer de entrada. O **QuickEdit** (`0x0040`) permite ao
usuário selecionar texto com o mouse. Enquanto há uma seleção ativa, o console **interrompe** as escritas do
programa, então qualquer thread que escreve no console fica bloqueada. Para um painel ao vivo, isso é um
congelamento. O Earshot o desliga no início:

```csharp
public static void DisableQuickEdit()
{
    var handle = GetStdHandle(StdInputHandle);
    if (handle == IntPtr.Zero || !GetConsoleMode(handle, out var mode))
    {
        return;
    }

    SetConsoleMode(handle, (mode & ~EnableQuickEditMode) | EnableExtendedFlags);
}
```

`EnableExtendedFlags` (`0x0080`) precisa estar ligado para que o bit do QuickEdit seja levado em conta. O modo não é
restaurado na saída, e o console é compartilhado com o shell, então, numa janela clássica do conhost, o QuickEdit
continua desligado depois de um comando `earshot`. O Windows Terminal cuida da seleção com o mouse por conta
própria.

### Eventos de controle: Ctrl+C, fechar, logoff, desligamento

O console envia **eventos de controle** a todos os processos anexados a ele:

| Valor | Evento | Quando |
|---|---|---|
| 0 | `CTRL_C_EVENT` | O usuário pressiona Ctrl+C |
| 1 | `CTRL_BREAK_EVENT` | O usuário pressiona Ctrl+Break |
| 2 | `CTRL_CLOSE_EVENT` | A janela do console é fechada |
| 5 | `CTRL_LOGOFF_EVENT` | O usuário faz logoff (veja a ressalva abaixo) |
| 6 | `CTRL_SHUTDOWN_EVENT` | O Windows é desligado (veja a ressalva abaixo) |

O **Ctrl+C** no .NET é `Console.CancelKeyPress`. Definir `e.Cancel = true` mantém o processo vivo para que o
programa possa parar de forma limpa. O Earshot embrulha isso em `CtrlCCancellation`, um `CancellationTokenSource`
que é cancelado no Ctrl+C. Vários escopos podem estar abertos ao mesmo tempo: um toque cancela todos os escopos
abertos e mantém o processo vivo; quando não sobra nenhum, o toque seguinte encerra o processo como de costume (veja
[cli-background-and-tray.md](../03-modules/cli-background-and-tray.md#ctrlccancellation) e
[async/await e cancelamento](async-await-and-cancellation.md)).

**Fechar, logoff, desligamento** precisam do `SetConsoleCtrlHandler` do Win32. O Windows chama o handler **numa
thread nova** e, depois que ele devolve `TRUE` (ou depois de um timeout de alguns segundos), encerra o processo. O
handler do Earshot:

```csharp
_closeHandler = controlType =>
{
    // 2 = CTRL_CLOSE_EVENT, 5 = CTRL_LOGOFF_EVENT, 6 = CTRL_SHUTDOWN_EVENT
    if (controlType is 2 or 5 or 6)
    {
        onClose();
        return true;
    }

    return false;
};
SetConsoleCtrlHandler(_closeHandler, true);
```

O delegate fica guardado num campo estático "for the lifetime of the process (the OS calls it from another
thread)" (durante toda a vida do processo, já que o sistema operacional o chama de outra thread). Se só o código
nativo o segurasse, o garbage collector poderia liberá-lo, e o Windows chamaria memória já liberada.

O `run` registra a ação:

```csharp
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
```

```mermaid
sequenceDiagram
    participant U as Usuário
    participant C as Console
    participant H as Thread do handler (nova)
    participant M as Código principal do Earshot
    U->>C: clica no ✕
    C->>H: CTRL_CLOSE_EVENT (2)
    H->>M: cts.Cancel()
    M->>M: para a gravação, finaliza os arquivos WAV
    M-->>H: stopped.Set()
    H-->>C: return true (esperou no máximo 4 s)
    C->>C: encerra o processo
```

Uma ressalva da documentação da Microsoft: um processo que carrega a `user32.dll` (qualquer janela, ícone perto do
relógio ou WinForms) **não** recebe `CTRL_LOGOFF_EVENT` e `CTRL_SHUTDOWN_EVENT` por esse handler; em vez disso,
recebe mensagens de janela (`WM_QUERYENDSESSION`, `WM_ENDSESSION`). O gravador com ícone perto do relógio é um
processo assim. Por isso, no desligamento, o Earshot também conta com a sua recuperação de gravações inacabadas (veja
[Formato de arquivo WAV](wav-file-format.md)). *Não verificado por um teste neste repositório.*

## Onde aparece no Earshot

| Classe / arquivo | O que faz |
|---|---|
| `Program.cs` ([cli-program-and-commands.md](../03-modules/cli-program-and-commands.md)) | Saída em UTF-8, `DisableQuickEdit`, título do console. |
| [`ConsoleWindow`](../03-modules/cli-background-and-tray.md#consolewindow) | QuickEdit, handler de fechamento, traz a janela (ou o terminal dela) para a frente. |
| [`CtrlCCancellation`](../03-modules/cli-background-and-tray.md#ctrlccancellation) | O Ctrl+C cancela todos os escopos de cancelamento abertos; sem nenhum aberto, encerra o processo. |
| [`Ui`](../03-modules/cli-background-and-tray.md#ui) | `Interactive`: só há uma pessoa ali se o Spectre disser que sim e o stdin não estiver redirecionado. |
| [`BackgroundMode`](../03-modules/cli-background-and-tray.md#backgroundmode) | Inicia o gravador sem janela: `CreateNoWindow`, `EARSHOT_BACKGROUND=1`. |
| `RunCommand` ([cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#runcommand)) | Registra `OnClose`; define `Console.Title` a partir do estado. |
| `McpCommand` | Reserva o stdout para o protocolo; detecta um servidor iniciado à mão por meio de `IsInputRedirected`. |
| `CliRunner` (testes) | `NO_COLOR`, `COLUMNS`, `EARSHOT_LANG`, remove os códigos ANSI. |

## 🧪 Experimente

Veja o redirecionamento e os códigos de saída pelo PowerShell, com uma pasta separada do Earshot para que nada real
seja tocado:

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-console-test"
earshot --version                      # to the console
earshot --version | Out-String         # stdout redirected into a pipe
earshot status --nonsense; $LASTEXITCODE   # strict parsing: an error and a non-zero exit code
$env:NO_COLOR = "1"; earshot --help    # no colours
Remove-Item Env:NO_COLOR, Env:EARSHOT_HOME
```

E um programinha (`dotnet run app.cs`) para observar os eventos de controle:

```csharp
Console.CancelKeyPress += (_, e) => { e.Cancel = true; Console.WriteLine("Ctrl+C: cleaning up, not dying"); };
Console.WriteLine($"stdin redirected: {Console.IsInputRedirected}, stdout redirected: {Console.IsOutputRedirected}");
Console.WriteLine("Press Ctrl+C a few times, then close the window.");
while (true) Thread.Sleep(1000);
```

Experimente `echo hi | dotnet run app.cs` para ver `stdin redirected: True`. (Um exemplo genérico, não é código do
Earshot.)

## Para ir mais fundo

- 📚 [Consoles (Microsoft Learn)](https://learn.microsoft.com/windows/console/consoles)
- 📚 [`SetConsoleCtrlHandler`](https://learn.microsoft.com/windows/console/setconsolectrlhandler) e [`HandlerRoutine`](https://learn.microsoft.com/windows/console/handlerroutine) (leia as observações sobre a user32)
- 📚 [`SetConsoleMode`](https://learn.microsoft.com/windows/console/setconsolemode) (QuickEdit, flags estendidas, processamento de terminal virtual)
- 📚 [Sequências de terminal virtual do console](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences)
- 📚 [Pseudo console (ConPTY)](https://learn.microsoft.com/windows/console/creating-a-pseudoconsole-session)
- 📚 [`Console.CancelKeyPress`](https://learn.microsoft.com/dotnet/api/system.console.cancelkeypress)
- 📚 [NO_COLOR](https://no-color.org/)

## Autoavaliação

1. Por que o gravador em segundo plano não ganha janela, mesmo o `earshot.exe` sendo um programa de console?
   <details><summary>Resposta</summary>Ele é iniciado com <code>CreateNoWindow = true</code> (<code>CREATE_NO_WINDOW</code>) e <code>UseShellExecute = false</code>.</details>
2. O que congela quando o QuickEdit está ligado e o usuário clica dentro do console, e por quê?
   <details><summary>Resposta</summary>O console interrompe a saída enquanto há uma seleção ativa, então qualquer thread que escreve nele (o painel) fica bloqueada até a seleção terminar.</details>
3. Por que o delegate do handler de fechamento fica guardado num campo estático?
   <details><summary>Resposta</summary>Depois do <code>SetConsoleCtrlHandler</code>, só o código nativo o segura; sem uma referência gerenciada, o garbage collector poderia coletá-lo e o Windows chamaria memória já liberada.</details>
4. O que o Windows faz depois que o handler de fechamento devolve `true`?
   <details><summary>Resposta</summary>Encerra o processo. É por isso que o handler do Earshot primeiro espera (até 4 s) a gravação parar.</details>
5. Por que o `earshot mcp` se importa se o stdin está redirecionado?
   <details><summary>Resposta</summary>Stdin redirecionado significa que um agente o iniciou; então o stdout precisa levar só mensagens do protocolo. Não redirecionado significa que uma pessoa o iniciou, então ele imprime uma ajuda no lugar.</details>
6. No Windows Terminal, qual janela o `BringToFront` traz para a frente?
   <details><summary>Resposta</summary>O dono da janela de console oculta (<code>GetWindow(..., GW_OWNER)</code>), que é a própria janela do terminal.</details>
