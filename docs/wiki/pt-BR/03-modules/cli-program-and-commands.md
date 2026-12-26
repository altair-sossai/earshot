# CLI: Program e comandos

[← Core: helpers compartilhados](core-shared.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [CLI: segundo plano e ícone perto do relógio →](cli-background-and-tray.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Cli`](../../../../src/Earshot.Cli) (o ponto de entrada) e [`src/Earshot.Cli/Commands`](../../../../src/Earshot.Cli/Commands)

```
src/Earshot.Cli/
├── Program.cs                 ← ponto de entrada: configuração do console, limpeza pós-atualização, a árvore de comandos, código de saída, reinício após atualização
├── Earshot.Cli.csproj         ← earshot.exe: single-file, trimming, ReadyToRun, o SKILL.md embutido
└── Commands/
    ├── RunCommand.cs          ← "earshot" / "run": dashboard, --background (gravador no ícone perto do relógio), --foreground
    ├── StopCommand.cs         ← "stop": sinaliza o gravador e espera até 15 s
    ├── ControlCommands.cs     ← "pause", "resume", "skip": as ações do menu do ícone para scripts
    ├── RecordCommand.cs       ← "record": grava agora (Enter / --seconds), depois transcreve
    ├── TranscribeCommand.cs   ← "transcribe": um arquivo de áudio existente, trecho e diarização opcionais
    ├── RetryCommand.cs        ← "retry": reuniões que falharam de novo, pelo gravador ou aqui
    ├── StatusCommand.cs       ← "status": configurações, sessões pendentes, transcrições recentes
    ├── ConfigCommands.cs      ← "config" (assistente), "config show", "config set", "config path"
    ├── FolderMove.cs          ← fluxo compartilhado de "models move" e "recordings move"
    ├── ModelsCommands.cs      ← "models list", "models download", "models move"
    ├── RecordingsCommands.cs  ← "recordings move", "recordings export"
    ├── DevicesCommand.cs      ← "devices": microfones e alto-falantes
    ├── StartupCommands.cs     ← "startup enable | disable | status" (chave Run do HKCU)
    ├── UpdateCommand.cs       ← "update [--check]": GitHub Releases, autossubstituição
    ├── ConnectCommand.cs      ← "connect claude | codex | all [--remove]": agentes pesquisam as reuniões via MCP
    ├── CleanupCommand.cs      ← "cleanup [--dry-run] [--days N]": a política de retenção à mão
    ├── SearchCommands.cs      ← "search" (com destaque) e "mcp" (servidor MCP via stdio)
    ├── VoicesCommands.cs      ← "voices list | add | remove": pessoas reconhecidas pela voz
    ├── VocabularyCommands.cs  ← "vocabulary list | add | remove": termos que o Whisper precisa escrever exatamente
    ├── GpuCommands.cs         ← "gpu status | install | remove": o runtime CUDA opcional
    ├── DetailsCommands.cs     ← "details models | download | run | key": detalhes da reunião (LLM local ou API)
    ├── TasksCommands.cs       ← "tasks replay": a detecção de tarefas testada numa reunião gravada, como se fosse ao vivo
    └── SkillCommand.cs        ← "skill install": grava a skill analyze-meeting embutida para agentes de código; "skill remove": tira-a
```

Peças fora da pasta que participam da mesma funcionalidade:

| Peça | Papel aqui |
|---|---|
| [`Infrastructure/Ui.cs`](../../../../src/Earshot.Cli/Infrastructure/Ui.cs) | O único lugar que imprime `✓ ✗ • !`, carrega uma configuração válida, baixa modelos que faltam, monta barras de progresso e escopos de Ctrl+C. Veja [cli-background-and-tray.md](cli-background-and-tray.md#ui). |
| [`Infrastructure/CtrlCCancellation.cs`](../../../../src/Earshot.Cli/Infrastructure/CtrlCCancellation.cs) | Transforma Ctrl+C em um `CancellationToken` para comandos longos. |
| [`Infrastructure/AfterUpdate.cs`](../../../../src/Earshot.Cli/Infrastructure/AfterUpdate.cs), [`RestartRequest.cs`](../../../../src/Earshot.Cli/Infrastructure/RestartRequest.cs) | Lidos pelo `Program.cs` em torno de uma autoatualização. |
| [`Background/BackgroundMode.cs`](../../../../src/Earshot.Cli/Background/BackgroundMode.cs), [`TrayIcon.cs`](../../../../src/Earshot.Cli/Background/TrayIcon.cs) | Usados pelo `RunCommand`. |
| [`Screenshots/ScreenshotHotkey.cs`](../../../../src/Earshot.Cli/Screenshots/ScreenshotHotkey.cs) | Iniciado por `run` e `record`. Veja [cli-screenshots.md](cli-screenshots.md). |
| [`Infrastructure/GlobalHotkey.cs`](../../../../src/Earshot.Cli/Infrastructure/GlobalHotkey.cs) | O atalho de tarefa (`TaskDetection.Hotkey`), iniciado pelo `run` só enquanto a detecção de tarefas está ligada. Veja [atalhos globais](../08-concepts/global-hotkeys.md). |
| [`Core/TaskDetection/TaskDetector.cs`](../../../../src/Earshot.Core/TaskDetection/TaskDetector.cs), [`TaskReplay.cs`](../../../../src/Earshot.Core/TaskDetection/TaskReplay.cs) | O companheiro do engine criado pelo `run`, e a reprodução por trás de `tasks replay`. Veja [core-task-detection.md](core-task-detection.md). |
| [`Core/Audio/ReplayRecording.cs`](../../../../src/Earshot.Core/Audio/ReplayRecording.cs) | Uma reunião gravada tocada como a reunião sendo gravada, só numa cópia de teste (`EARSHOT_REPLAY`). |
| [`Core/Platform/EngineControl.cs`](../../../../src/Earshot.Core/Platform/EngineControl.cs) | A trava de gravador único e os sinais de stop/retry/pause/skip. Veja [core-platform.md](core-platform.md). |
| [`Core/Pipeline/StatusFile.cs`](../../../../src/Earshot.Core/Pipeline/StatusFile.cs) | `status.json`, como outros processos enxergam o gravador. |
| [`Core/Configuration/ConfigStore.cs`](../../../../src/Earshot.Core/Configuration/ConfigStore.cs), `ConfigValidator`, `ConfigPath`, `LiveConfig` | Configurações lidas e gravadas por quase todos os comandos. Veja [core-configuration.md](core-configuration.md). |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | Spectre.Console e Spectre.Console.Cli `0.57.2`. |
| [`tests/Earshot.Tests/Cli/*`](../../../../tests/Earshot.Tests/Cli), [`Support/CliRunner.cs`](../../../../tests/Earshot.Tests/Support/CliRunner.cs) | Testes, alguns dos quais rodam o `earshot.exe` real em uma pasta só dele. |

## Para que serve

O `earshot.exe` é o programa que realmente faz o trabalho: ele grava, transcreve e também responde a uns 40
comandos pequenos (`earshot status`, `earshot config set ...`, `earshot skip`...). O app do Earshot
(`earshot-app.exe`) é só uma janela sobre o mesmo gravador.

Então este módulo tem duas funções:

1. **Interpretar a linha de comando** como "qual comando, com quais opções", validar a entrada, rodar o comando e
   transformar o resultado em um *código de saída* (0 = deu certo, 1 = não deu) que scripts podem testar.
2. **Ser o hospedeiro do gravador.** O comando padrão, `run`, inicia o gravador de longa duração (detecção,
   gravação, transcrição, atualizações, retenção), em uma de três formas: invisível com um ícone perto do relógio,
   dentro do console, ou como um dashboard que só *mostra* um gravador rodando em outro processo.

Todos os outros comandos são curtos: leem o `config.json`, chamam uma classe do `Earshot.Core`, imprimem algumas
linhas e saem. Comandos que mexem no gravador em execução nunca o chamam diretamente: eles enviam um *sinal* por
meio de um evento nomeado do kernel (`EngineControl`), porque o gravador é outro processo.

> 📖 **Do zero:** [Apps de console com Spectre](../02-fundamentals/09-console-apps-with-spectre.md),
> [Console e terminal](../08-concepts/console-and-terminal.md), [Objetos nomeados do kernel](../08-concepts/named-kernel-objects.md),
> [Comunicação entre processos](../08-concepts/inter-process-communication.md) e
> [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md).

## O fluxo de um comando

```mermaid
flowchart TD
    A["argumentos do earshot.exe"] --> B["Program.cs: UTF-8, QuickEdit desligado, título, Log.Prune"]
    B --> C{"--after-update pid?"}
    C -- sim --> D["CleanUpAfterUpdate(pid)"]
    C -- não --> E["CleanUpOldVersion()"]
    D --> F["CommandApp.RunAsync(args)"]
    E --> F
    F --> G{"interpretação (estrita)"}
    G -- "opção desconhecida" --> X["CommandParseException → mensagem ✗, saída 1"]
    G --> H["Settings.Validate()"]
    H -- "Error(...)" --> Y["CommandRuntimeException → mensagem ✗, saída 1"]
    H --> I["Command.Execute / ExecuteAsync"]
    I -- "retorna 0 / 1" --> J["finally: EngineControl.Release()"]
    I -- "outra exceção" --> Z["Log.Error + mensagem ✗, saída 1"]
    J --> K{"RestartRequest.Pending?"}
    K -- sim --> L["Instala a atualização, reinicia com os mesmos argumentos"]
    K -- não --> M["retorna o código de saída"]
    L --> M
```

E as três formas do `run`:

```mermaid
flowchart TD
    R["earshot run ..."] --> Q{"--background / --minimized?"}
    Q -- sim --> Q1{"EARSHOT_BACKGROUND=1?"}
    Q1 -- sim --> T["RunEngineAsync(Tray): gravador + ícone perto do relógio"]
    Q1 -- não --> Q2{"gravador rodando em outro lugar?"}
    Q2 -- sim --> OK["saída 0"]
    Q2 -- não --> BG["BackgroundMode.Start(): cópia oculta, sai"]
    Q -- não --> F{"--foreground ou não interativo?"}
    F -- sim --> LC["RunEngineAsync(LiveConsole ou Console)"]
    F -- não --> D1["assistente se não houver config, modelos, inicia o gravador em segundo plano"]
    D1 --> D2{"DashboardWindow.TryClaim?"}
    D2 -- não --> D3["a outra janela vem para a frente, saída 0"]
    D2 -- sim --> D4["DashboardAsync: desenha o status.json duas vezes por segundo"]
```

## Program

[`Program.cs`](../../../../src/Earshot.Cli/Program.cs) usa as *top-level statements* (instruções de nível
superior) do C#: não há um método `Main` escrito, o compilador cria um. Ele roda para **todo** comando, então tudo
aqui precisa ser barato.

### Configuração do console (linhas 12–15)

```csharp
Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
Log.Prune();
```

| Linha | O quê e por quê |
|---|---|
| `OutputEncoding = UTF8 (no BOM)` | A saída contém `✓ ✗ • ● ━ █` e texto em português. Sem UTF-8, a antiga página de código do console (muitas vezes 850 ou 437) imprimiria `?`. `false` significa "sem byte-order mark", para que a saída redirecionada (`earshot status > file.txt`) não comece com três bytes invisíveis. |
| `DisableQuickEdit()` | No console clássico, clicar na janela entra no modo de seleção "QuickEdit", que **congela toda escrita** no console até você apertar uma tecla. O dashboard pararia de atualizar. Veja [ConsoleWindow](cli-background-and-tray.md#consolewindow). |
| `Console.Title` | O título da janela mostra a versão; depois o dashboard o troca para `● REC 12:34 - Earshot` durante a gravação. |
| `Log.Prune()` | Apaga arquivos de log com mais de 14 dias (`keepDays = 14` em `Log.Prune`). Feito a cada início, então até uma máquina que só roda `earshot status` mantém a pasta de logs pequena. |

### Limpeza depois de uma autoatualização (linhas 17–27)

```csharp
var arguments = AfterUpdate.Strip(args, out var previousProcessId);
if (previousProcessId is not null)
{
    new UpdateService().CleanUpAfterUpdate(previousProcessId);
    Log.Info($"Updated to {AppInfo.Version}.");
}
else
{
    new UpdateService().CleanUpOldVersion();
}
```

Quando o gravador instala uma atualização, ele inicia o executável **novo** com os mesmos argumentos mais
`--after-update <pid>` (veja `UpdateService.Restart` em [core-updates.md](core-updates.md)). `AfterUpdate.Strip`
remove esses dois tokens para que o Spectre nunca os veja (a interpretação estrita rejeitaria uma opção
desconhecida) e devolve o id do processo antigo. O processo novo então espera o antigo terminar e apaga o arquivo
`earshot.exe.old` que a troca deixou para trás. Num início normal ele ainda tenta apagar sobras
(`CleanUpOldVersion`), porque uma limpeza anterior pode ter falhado enquanto o arquivo antigo estava em uso.

### A árvore de comandos (linhas 29–192)

```csharp
var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    config.SetApplicationVersion(AppInfo.Version);
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    config.SetExceptionHandler((ex, _) =>
    {
        // ... (shown below)
    });

    config.AddCommand<RunCommand>("run")
        .WithDescription("Record + transcribe meetings automatically in the background (tray icon) and show the dashboard (default).")
        .WithExample("run")
        // ...
    config.AddBranch("config", branch =>
    {
        branch.SetDescription("Show or change the configuration.");
        branch.SetDefaultCommand<ConfigWizardCommand>();
        branch.AddCommand<ConfigWizardCommand>("wizard").WithDescription("Interactive setup (default).");
        // ...
    });
    // ...
});
```

- `SetDefaultCommand<RunCommand>()`: `earshot` sem argumentos roda `run`. É isso que o atalho do menu Iniciar e um
  clique duplo fazem.
- `AddCommand<T>("name")` registra um comando folha; `AddBranch("name", ...)`, um grupo (`config`, `voices`,
  `models`, `recordings`, `startup`, `skill`, `vocabulary`, `gpu`, `details`, `tasks`). A maioria dos ramos tem seu
  próprio comando padrão, então `earshot config` é o assistente, `earshot voices` lista as vozes, `earshot gpu`
  mostra o status da GPU e `earshot skill` instala a skill (`recordings` e `tasks` não têm).
- `WithDescription` e `WithExample` só alimentam a ajuda gerada (`earshot --help`, `earshot models --help`).
- `SetApplicationVersion` faz `earshot --version` imprimir `AppInfo.Version`.

A lista completa de comandos, ramos e seus padrões:

| Comando | Classe | Padrão de |
|---|---|---|
| `run` | `RunCommand` | o app (`earshot`) |
| `stop` | `StopCommand` | |
| `record` | `RecordCommand` | |
| `transcribe` | `TranscribeCommand` | |
| `config wizard / show / set / path` | `ConfigWizardCommand`, `ConfigShowCommand`, `ConfigSetCommand`, `ConfigPathCommand` | `config` → wizard |
| `search` | `SearchCommand` | |
| `mcp` | `McpCommand` | |
| `voices list / add / remove` | `VoicesListCommand`, `VoicesAddCommand`, `VoicesRemoveCommand` | `voices` → list |
| `devices` | `DevicesCommand` | |
| `models list / download / move` | `ModelsListCommand`, `ModelsDownloadCommand`, `ModelsMoveCommand` | `models` → list |
| `recordings move / export` | `RecordingsMoveCommand`, `RecordingsExportCommand` | (sem padrão) |
| `startup enable / disable / status` | `StartupEnableCommand`, `StartupDisableCommand`, `StartupStatusCommand` | `startup` → status |
| `update` | `UpdateCommand` | |
| `connect` | `ConnectCommand` | |
| `skill install` | `SkillInstallCommand` | `skill` → install |
| `skill remove` | `SkillRemoveCommand` | `skill` → remove |
| `vocabulary list / add / remove` | `VocabularyListCommand`, `VocabularyAddCommand`, `VocabularyRemoveCommand` | `vocabulary` → list |
| `gpu status / install / remove` | `GpuStatusCommand`, `GpuInstallCommand`, `GpuRemoveCommand` | `gpu` → status |
| `details models / download / run / key` | `DetailsModelsCommand`, `DetailsDownloadCommand`, `DetailsRunCommand`, `DetailsKeyCommand` | `details` → models |
| `tasks replay` | `TasksReplayCommand` | (sem padrão) |
| `cleanup` | `CleanupCommand` | |
| `status` | `StatusCommand` | |
| `pause`, `resume`, `skip` | `PauseCommand`, `ResumeCommand`, `SkipCommand` | |
| `retry` | `RetryCommand` | |

### A regra da opção desconhecida (`UseStrictParsing`)

Por padrão, o Spectre.Console.Cli não falha numa opção que não conhece: ele a deixa de lado em
`CommandContext.Remaining` e roda o comando mesmo assim. Para a maioria dos comandos isso é inofensivo. Para o
`cleanup` não era: `earshot cleanup --dryrun` (um erro de digitação de `--dry-run`) rodava uma limpeza **de
verdade** e apagava arquivos. O commit `95406e0` ("CLI: an unknown option stops the command instead of being
ignored, so 'cleanup --dryrun' no longer deletes for real") ligou `config.UseStrictParsing()`. Agora o parser
lança uma `CommandParseException` (`Unknown option 'dryrun'`), o tratador de exceções a imprime e o código de saída
é 1. O teste `A_mistyped_option_stops_the_command_instead_of_being_ignored` cria uma transcrição antiga, roda
`cleanup --dryrun` e confere que o arquivo ainda existe.

> ⚠️ **Atenção.** A interpretação estrita só diz respeito a *opções*. Comandos com um argumento variádico
> (`search <query>`, `vocabulary add <TERMS>`, `details run [transcripts]`) continuam aceitando várias palavras: o
> mesmo teste confere que `earshot search deploy budget` é uma consulta de duas palavras.

### O tratador de exceções e a regra do "✗"

```csharp
config.SetExceptionHandler((ex, _) =>
{
    // Wrong input (an unknown option, a value a command refuses) is the user's to fix, not an error of Earshot's.
    if (ex is not CommandParseException and not CommandRuntimeException)
    {
        Log.Error("Unhandled error.", ex);
        Log.Exception("Unhandled error details:", ex);
    }

    Ui.Error(ex.Message);
    return 1;
});
```

O Spectre chama isto para qualquer exceção lançada durante a interpretação, a validação ou a execução. Três tipos
chegam aqui:

| Exceção | Vem de | Vai para o log? |
|---|---|---|
| `CommandParseException` | O parser: opção desconhecida, argumento obrigatório ausente, um valor que não é `int`... | Não |
| `CommandRuntimeException` | Um `Validate()` que devolveu `ValidationResult.Error(...)`, por exemplo `--days must be at least 1.` | Não |
| qualquer outra | Uma falha real dentro de um comando (erro de I/O, um bug) | Sim, com o stack trace |

Antes do commit `b66799f` ("CLI: wrong input is reported with the same "✗" as every other error, and is no longer
logged as an unhandled error"), toda exceção era impressa como `Error: ...` e registrada no log como "Unhandled
error", então um erro de digitação enchia o log de stack traces. Agora todo erro que o usuário vê começa com o
mesmo `✗` que `Ui.Error` imprime em todos os outros lugares, e só falhas reais vão para o log. O teste
`Wrong_input_is_reported_like_every_other_error` confere os dois casos (`cleanup --days 0` e `transcribe` de um
arquivo inexistente) e que o antigo prefixo `Error:` sumiu.

### Rodar, liberar e reiniciar (linhas 194–217)

```csharp
int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}

if (RestartRequest.Pending is { } restart)
{
    var updater = new UpdateService();
    if (restart.NewExecutable is not null)
    {
        Log.Info($"Update install result: {updater.Install(restart.NewExecutable)}.");
    }

    updater.Restart(arguments, BackgroundMode.IsBackgroundProcess
        ? new Dictionary<string, string> { [BackgroundMode.Variable] = "1" }
        : null);
}

return exitCode;
```

1. `app.RunAsync(arguments)` interpreta e roda um comando e devolve seu `int`. **Nenhum `CancellationToken` é
   passado**, então o token que todo comando recebe é `CancellationToken.None`. O próprio Spectre.Console.Cli nunca
   escuta o Ctrl+C (o assembly dele não tem nenhuma referência a `Console.CancelKeyPress`); o Earshot faz isso com
   [`CtrlCCancellation`](cli-background-and-tray.md#ctrlccancellation).
2. `EngineControl.Release()` no `finally`: os comandos que pegaram a trava do gravador (`run`, `record`, `retry`)
   a liberam aqui, mesmo depois de uma exceção. Se o processo morrer, o Windows libera o mutex de qualquer forma
   (veja [objetos nomeados do kernel](../08-concepts/named-kernel-objects.md)).
3. `RestartRequest.Pending` só é definido por `RunCommand.UpdateLoopAsync` quando uma atualização foi baixada e o
   gravador está ocioso. A troca dos executáveis acontece **depois** que o comando retornou, então nenhum arquivo
   de áudio está mais aberto. O processo novo recebe os mesmos argumentos; um gravador em segundo plano
   (`EARSHOT_BACKGROUND=1`) é reiniciado oculto, com essa variável definida de novo.
4. `return exitCode;` vira o código de saída do processo (`$LASTEXITCODE` no PowerShell, `%ERRORLEVEL%` no cmd).

## Códigos de saída num relance

O Earshot usa só **0** e **1**. A regra, tornada explícita pelo commit `99cdf06` ("Skip: with Earshot not running
it exits 0 like stop does, since nothing is being recorded"): **0 quando o que foi pedido agora é verdade**, mesmo
que nada precisasse ser feito; **1 quando não é**, ou a entrada estava errada.

| Situação | Saída |
|---|---|
| `stop` / `skip` com o Earshot parado ("nada está sendo gravado" é verdade) | 0 |
| `resume` sem pausa ativa, `retry` sem reunião com falha, `cleanup` com `Retention.Days` e `TaskDetection.KeepDays` ambos 0 | 0 |
| `run --background` quando um gravador já roda | 0 |
| Um segundo `earshot` quando uma janela já está aberta (ela vem para a frente) | 0 |
| Opção desconhecida, `Validate()` que falhou, exceção não tratada | 1 |
| Configuração inválida (`Ui.LoadValidConfig` devolveu null) | 1 |
| `stop` quando o gravador ainda está finalizando depois de 15 s | 1 |
| `skip` sem `--yes` e sem console interativo | 1 |
| `record` / `run --foreground` quando outro gravador tem a trava | 1 |
| Ctrl+C durante a transcrição do `record`, `retry` ou `details run` | 1 |
| `connect claude` quando o Claude não está neste computador, ou qualquer lugar que não pôde ser alterado (`connect all` só pula quem não está ali) | 1 |
| `voices remove` de um nome desconhecido | 1 |

## RunSettings

```csharp
public sealed class RunSettings : CommandSettings
{
    [CommandOption("-b|--background")]
    [Description("Run without a window, as an icon in the notification area (used when starting with Windows).")]
    public bool Background { get; init; }

    [CommandOption("-m|--minimized")]
    [Description("Same as --background (kept for compatibility).")]
    public bool Minimized { get; init; }

    [CommandOption("--foreground")]
    [Description("Record inside this console window instead (closing it stops recording).")]
    public bool Foreground { get; init; }
}
```

Três flags (uma opção `bool` sem `<VALUE>` é uma *flag*). `--minimized` é um nome antigo de `--background`,
mantido para que entradas de inicialização gravadas por versões antigas continuem funcionando.

## EngineHostMode

```csharp
internal enum EngineHostMode { Tray, Console, LiveConsole }
```

| Valor | Quando | O que é mostrado |
|---|---|---|
| `Tray` | `run --background` dentro do processo oculto | Nada num console; um ícone perto do relógio. |
| `Console` | `run` com a saída redirecionada (não interativo) | Uma linha (`Earshot x running (MicActivity). Press Ctrl+C to stop.`), depois só o log. |
| `LiveConsole` | `run --foreground` num console de verdade | O dashboard ao vivo, redesenhado duas vezes por segundo, com "Ctrl+C to stop". |

## RunCommand

[`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) é o maior comando. Ele deriva de
`AsyncCommand<RunSettings>`. Estado: duas constantes, um `TimeSpan` e uma fila com as últimas linhas de log:

| Membro | Valor | Propósito |
|---|---|---|
| `EventLines` | 8 | Quantas linhas recentes de log o status (e o painel Events do dashboard) carrega. |
| `DashboardHandoverVariable` | `"EARSHOT_DASHBOARD_HANDOVER"` | Definida quando um dashboard se reabre como uma versão mais nova, para que o novo espere o antigo soltar. |
| `FirstUpdateCheckDelay` | 1 minuto | A primeira verificação de atualização espera, para não atrasar a inicialização (no logon). |
| `_events` | `ConcurrentQueue<LogEntry>` | Preenchida a partir de `Log.Written`, que pode disparar em qualquer thread; daí uma fila concorrente. |

### ExecuteAsync: escolhendo a forma

```csharp
if (settings.Background || settings.Minimized)
{
    if (BackgroundMode.IsBackgroundProcess)
    {
        return await RunEngineAsync(EngineHostMode.Tray, cancellationToken);
    }

    if (EngineControl.IsRunningElsewhere())
    {
        return 0;
    }

    EnsureConfigExists(interactive: false);
    return BackgroundMode.Start() ? 0 : 1;
}
```

O `earshot.exe` é um programa de **console** (`<OutputType>Exe</OutputType>`), então o Windows lhe dá uma janela de
console sempre que ele não é iniciado a partir de um. No logon, a entrada `"earshot.exe" run --background` de
`HKCU\...\Run` abriria uma janela preta. Por isso `--background` tem dois passos:

1. O primeiro processo (com janela de console) confere que nenhum gravador está rodando, grava um `config.json`
   padrão se não houver um (nunca faz perguntas: ninguém está olhando no logon) e inicia uma **cópia de si mesmo**
   com `CREATE_NO_WINDOW` e `EARSHOT_BACKGROUND=1` ([`BackgroundMode.Start`](cli-background-and-tray.md#backgroundmode)).
   Depois sai, e a janela dele some.
2. A cópia vê `EARSHOT_BACKGROUND=1` e vira o gravador com um ícone perto do relógio (`EngineHostMode.Tray`).

```csharp
if (settings.Foreground || !Ui.Interactive)
{
    return await RunEngineAsync(Ui.Interactive ? EngineHostMode.LiveConsole : EngineHostMode.Console, cancellationToken);
}
```

`--foreground`, ou qualquer execução em que a saída não é um console interativo de verdade (um pipe, um wrapper de
serviço, os testes), grava **neste processo**, "como uma CLI clássica".

Tudo o que vem depois disso é o **padrão interativo**: o dashboard.

```csharp
EnsureConfigExists(interactive: true);
var options = Ui.LoadValidConfig(new ConfigStore());
if (options is null)
{
    return 1;
}

using var cts = Ui.CancelOnCtrlC(cancellationToken);
if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
{
    Ui.Error("A Whisper model is required. Run 'earshot models download'.");
    return 1;
}
```

Na primeiríssima execução não existe `config.json`: o usuário recebe boas-vindas e passa pelo
[assistente](#configwizardcommand). Em seguida a configuração é validada e o modelo do Whisper (cerca de 1 GB) é
baixado *aqui*, na janela, com uma barra de progresso e a pergunta "Download it now?". Fazer isso antes de iniciar
o gravador oculto importa: um processo oculto não consegue perguntar nada, e um gravador sem modelo falharia na
primeira reunião.

```csharp
if (!EngineControl.IsRunningElsewhere())
{
    Ui.Info("Starting Earshot in the background...");
    if (!BackgroundMode.Start() || !EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20)))
    {
        Ui.Error("Earshot could not start in the background. Try 'earshot run --foreground' and check the logs.");
        return 1;
    }
}
```

O gravador sempre roda no seu próprio processo oculto, nunca no do dashboard. `WaitUntilRunning` consulta a cada
200 ms (por até 20 s) até que o processo novo segure o mutex `Local\Earshot.Run`.

```csharp
var handover = Environment.GetEnvironmentVariable(DashboardHandoverVariable) == "1";
if (!DashboardWindow.TryClaim(handover ? TimeSpan.FromSeconds(10) : TimeSpan.Zero))
{
    Ui.Info("Earshot is already open in another window (the Earshot app or a dashboard): it was brought to the front.");
    return 0;
}
```

**Uma janela por vez.** `DashboardWindow.TryClaim` pega um mutex nomeado compartilhado com o app WPF. Se outra
janela do Earshot (um dashboard, ou o app) o segura, essa janela é chamada para a frente e este processo sai com 0.
Um dashboard que se reabre depois de uma atualização espera até 10 s, porque o antigo ainda está fechando. Veja
[DashboardWindow](cli-background-and-tray.md#dashboardwindow).

```csharp
var gaveWay = false;
void GiveWay()
{
    gaveWay = true;
    cts.Cancel();
}

DashboardWindow.CloseRequested += GiveWay;
await DashboardAsync(cts.Token);
DashboardWindow.CloseRequested -= GiveWay;
DashboardWindow.Release();
if (gaveWay)
{
    Ui.Info("Earshot is open in its app window. Recording goes on in the background.");
}

return 0;
```

Quando o usuário abre o app do Earshot, o app sinaliza `Close` para o dashboard; `GiveWay` (chamado na própria
thread da trava da janela) cancela o token, o loop ao vivo termina, o papel é liberado e o console imprime por que
parou. O gravador não é afetado: ele vive em outro processo.

### EnsureConfigExists

```csharp
private static void EnsureConfigExists(bool interactive)
{
    var store = new ConfigStore();
    if (store.Exists)
    {
        return;
    }

    if (interactive)
    {
        AnsiConsole.MarkupLine("[bold]Welcome to Earshot![/] Let's configure it first.");
        ConfigWizardCommand.RunWizard(store);
    }

    if (!store.Exists)
    {
        store.Save(EarshotOptions.ForNewInstall());
        Log.Info($"Created default configuration at {store.Path}.");
    }
}
```

O segundo `if` cobre tanto "não interativo" quanto "o assistente não salvou" (as respostas eram inválidas): nos
dois casos é gravado o ponto de partida de uma instalação nova (textos para sempre, áudio antigo apagado), então o gravador sempre tem um arquivo para ler e para observar mudanças.

### DashboardAsync

```csharp
var footer = "[grey]Earshot keeps running as an icon near the clock: close or minimize this window anytime.\n" +
             "To stop recording: right-click the icon → Exit Earshot, or run 'earshot stop'.[/]";
await ShowLiveAsync(
    AnsiConsole.Console,
    footer,
    () => StatusFile.Read(),
    done: () => cancellationToken.IsCancellationRequested,
    wait: async () =>
    {
        try
        {
            await Task.Delay(500, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
    },
    leave: snapshot =>
    {
        if (snapshot is null || snapshot.IsStale(DateTimeOffset.Now) || !DashboardWindow.IsOutdated(snapshot.Version))
        {
            return false;
        }

        // Earshot was updated and restarted while this window stayed open: reopen as the new version.
        Environment.SetEnvironmentVariable(DashboardHandoverVariable, "1");
        DashboardWindow.ReopenWithNewVersion();
        return true;
    });
```

O dashboard **lê um arquivo**: `%LOCALAPPDATA%\Earshot\status.json`, gravado uma vez por segundo pelo gravador
(`PublishStatusAsync`, abaixo). Essa é toda a interface entre os dois processos no que diz respeito à exibição.
Duas vezes por segundo (`Task.Delay(500)`) o arquivo é lido e desenhado. A função `leave` examina cada snapshot:
quando o gravador informa uma versão mais nova que a desta janela e o `earshot.exe` no disco é dessa versão, a
janela define a variável de passagem (herdada pelo processo filho), inicia um novo `earshot` e sai.

### ShowLiveAsync

```csharp
internal static Task ShowLiveAsync(
    IAnsiConsole console, string footer, Func<StatusSnapshot?> read, Func<bool> done, Func<Task> wait,
    Func<StatusSnapshot?, bool>? leave = null, bool showLast = false, Action<StatusSnapshot?>? shown = null) =>
    console.Live(RenderSnapshot(read(), footer))
        .AutoClear(false)
        .Overflow(VerticalOverflow.Ellipsis)
        .StartAsync(async live =>
        {
            while (!done())
            {
                var snapshot = read();
                if (leave?.Invoke(snapshot) == true)
                {
                    return;
                }

                live.UpdateTarget(RenderSnapshot(snapshot, footer));
                (shown ?? UpdateTitle)(snapshot);
                await wait();
            }

            if (showLast)
            {
                live.UpdateTarget(RenderSnapshot(read(), footer));
            }
        });
```

Um único loop serve tanto ao dashboard (lê o `status.json`) quanto ao `run --foreground` (lê o engine em memória).
Tudo o que difere é passado como função, e é isso que o torna testável (`RunCommandTests` passa um `read` falso e
conta as chamadas).

| Peça | Significado |
|---|---|
| `console.Live(initial)` | O display ao vivo do Spectre: desenha um renderable e consegue redesenhá-lo *no lugar* movendo o cursor para cima. O primeiro quadro é desenhado a partir de um primeiro `read()`. |
| `.AutoClear(false)` | Quando o loop termina, o último quadro fica na tela (com `true` ele seria apagado). |
| `.Overflow(VerticalOverflow.Ellipsis)` | Se o dashboard for mais alto que a janela, a parte de baixo é cortada com `...` em vez de rolar (um display ao vivo que rola não consegue redesenhar no lugar). |
| `leave` | Permite ao chamador parar num snapshot **sem desenhá-lo** (o caso da reabertura). |
| `shown ?? UpdateTitle` | Por padrão cada status mostrado atualiza o título do console: `● REC 12:34 - Earshot` durante a gravação. Os testes passam seu próprio `shown`. |
| `showLast` | O `run --foreground` desenha o status final mais uma vez depois que o engine terminou, para que a última linha na tela seja "Stopped", e não um "Recording" desatualizado. |

### RunEngineAsync: o próprio gravador

Este método é o coração do runtime do Earshot: ele liga o engine do Core aos seus loops, aos seus sinais e à sua
interface.

```csharp
var liveUi = mode == EngineHostMode.LiveConsole;
if (!EngineControl.TryAcquire())
{
    if (liveUi)
    {
        Ui.Warning("Earshot is already running.");
    }

    return 1;
}
```

**Gravador único.** `TryAcquire` cria o mutex nomeado `Local\Earshot.Run` já como dono. Se ele já existia, outro
gravador está rodando e este sai (em silêncio quando não há console com quem falar). É isso que garante que uma
reunião nunca seja gravada duas vezes, não importa o que inicie o Earshot (logon, o app, o dashboard, um script).

```csharp
EnsureConfigExists(interactive: liveUi);
var options = Ui.LoadValidConfig(new ConfigStore());
if (options is null)
{
    return 1;
}

using var cts = Ui.CancelOnCtrlC(cancellationToken);
var stopped = new ManualResetEventSlim();
ConsoleWindow.OnClose(() =>
{
    // Window closed / logoff / shutdown: finalize the recording before Windows kills us.
    cts.Cancel();
    stopped.Wait(TimeSpan.FromSeconds(4));
});
using var stopListener = EngineControl.ListenForStop(() =>
{
    Log.Info("Stop requested.");
    cts.Cancel();
});
```

Há **quatro maneiras de parar** o gravador, e todas terminam no mesmo `cts.Cancel()`:

| Gatilho | Mecanismo |
|---|---|
| Ctrl+C no console | `CtrlCCancellation` (primeiro toque). |
| Fechar a janela do console, logoff, desligamento | `ConsoleWindow.OnClose`: o Windows chama o handler em outra thread; ele cancela e então **bloqueia por até 4 s** em `stopped`, para que os arquivos WAV sejam finalizados antes de o Windows matar o processo. |
| `earshot stop` (outro processo), o Sair do app | `EngineControl.ListenForStop`: um evento nomeado de auto-reset, `Local\Earshot.Stop`, aguardado pelo thread pool. |
| Menu do ícone "Exit Earshot" | `TrayActions.Exit` → `cts.Cancel()`. |

```csharp
if (options.Transcription.Enabled && !await Ui.EnsureModelsAsync(options, askFirst: liveUi, cts.Token))
{
    Log.Error("A Whisper model is required but missing.");
    return 1;
}

Log.Written += OnLog;

// Task detection: does nothing unless turned on (TaskDetection.Enabled), and can be turned on and off live.
await using var tasks = new TaskDetector(options);
// A test copy may play a recorded meeting again as the meeting being recorded (EARSHOT_REPLAY): never the real install.
var replay = ReplayRecording.FromEnvironment();
var engine = new RecordingEngine(
    options,
    replay ?? (IMicUsageSource)new CompositeMicUsageSource(
        // The outputs are only read when the meeting app's output is followed (off by default).
        new AudioSessionMicUsageSource(() => options.Audio is { FollowAppOutput: true, CaptureSystemAudio: true } audio && string.IsNullOrWhiteSpace(audio.SystemDevice)),
        new RegistryMicUsageSource()),
    replay is null ? () => new DualTrackRecorder(options.Audio) : replay.CreateRecorder,
    () => new WhisperTranscriber(options.Model, options.Transcription),
    stateDirectory: EarshotPaths.LocalDir,
    titleSource: replay ?? (IMeetingTitleSource)new WindowTitleSource(),
    voices: () => Earshot.Core.Diarization.VoiceLibrary.Load())
{
    Companion = tasks,
};
```

Esta é a composition root (raiz de composição): o único lugar em que as classes concretas de detecção, gravação,
transcrição e vozes são escolhidas e entregues ao `RecordingEngine` (veja [core-pipeline.md](core-pipeline.md),
[core-detection.md](core-detection.md), [core-audio.md](core-audio.md), [core-transcription.md](core-transcription.md)).
O gravador e o transcritor são passados como **fábricas** (`() => new ...`), para que o engine crie um novo a cada
reunião e o harness de testes possa passar falsos.

- **O detector de tarefas é sempre criado**, mesmo com a detecção de tarefas desligada: ele lê
  `options.TaskDetection` a cada chamada, então ligá-la no app vale sem reiniciar. Ele vira o `Companion` do
  engine; o engine nunca espera por ele e registra no log o que ele lançar. O `await using` para o modelo dele quando
  o gravador termina. Veja [core-task-detection.md](core-task-detection.md).
- **`ReplayRecording.FromEnvironment()`** devolve null a menos que `EARSHOT_HOME` e `EARSHOT_REPLAY` estejam ambas
  definidas. Aí o mesmo objeto substitui a detecção do microfone, o gravador e o título da janela, para que uma
  reunião gravada toque como uma ao vivo (`EARSHOT_REPLAY_SPEED`, `EARSHOT_REPLAY_MINUTES`). A instalação real nunca
  passa por esse caminho.

```csharp
StatusSnapshot Snapshot() => StatusSnapshot.From(engine.Status, options, _events.ToArray(), DateTimeOffset.Now, TasksStatus(tasks), availableUpdate);

var reloader = new ConfigReloader(new ConfigStore(), options);
var reloadTask = reloader.RunAsync(TimeSpan.FromSeconds(2), cts.Token);
var engineTask = engine.RunAsync(cts.Token);
var updateTask = UpdateLoopAsync(options, engine, version => availableUpdate = version, cts);
var retentionTask = RetentionLoopAsync(options, cts.Token);
var statusTask = PublishStatusAsync(Snapshot, engineTask);
using var retryListener = EngineControl.ListenForRetry(() => engine.RetryFailed());
using var pauseListener = EngineControl.ListenForPauseReload(engine.ApplySavedPause);
using var skipListener = EngineControl.ListenForSkip(() => engine.DiscardCurrent());
```

Cinco loops concorrentes, todos encerrados pelo mesmo token:

| Task | Período | Função |
|---|---|---|
| `reloadTask` | 2 s | `ConfigReloader` confere o timestamp do `config.json` e aplica ao vivo uma mudança válida (`vocabulary add`, `config set`, o app). |
| `engineTask` | — | Detecção → gravação → fila → transcrição. Termina quando cancelada e a gravação atual foi finalizada. |
| `updateTask` | 1 min, depois `Updates.CheckIntervalHours` | Procura uma release nova. Com `AutoInstall` ligado, baixa, espera ficar ocioso e pede um reinício; desligado, publica a versão no `status.json` para o banner do app. |
| `retentionTask` | no início, depois a cada 1 h | Apaga dados mais antigos que `Retention.Days`, e listas de tarefas mais antigas que `TaskDetection.KeepDays`. |
| `statusTask` | 1 s | Grava o `status.json` até a task do engine terminar. |

E mais três sinais vindos de outros processos: `Retry` (`earshot retry`, o app), `Pause` (`earshot pause/resume`
mudou o arquivo de pausa: relê-lo) e `Skip` (`earshot skip`: descartar a reunião sendo gravada).

```csharp
using var trayIcon = mode == EngineHostMode.Tray ? new TrayIcon(() => StatusFile.Read(), () => options.Output.Notifications, new TrayActions(
        () => cts.Cancel(),
        () => engine.RetryFailed(),
        () => engine.DiscardCurrent(),
        engine.Pause,
        engine.Resume)) : null;
trayIcon?.Start();
using var screenshots = ScreenshotHotkey.Start(options.Screenshots, engine.SaveScreenshot, trayIcon is null ? null : trayIcon.ShowWarning);
```

- O ícone perto do relógio só existe no modo `Tray`. Ele lê o mesmo `status.json` que o dashboard lê (uma única
  fonte de verdade para "o que o gravador está fazendo") e lê `Output.Notifications` **por meio de uma lambda**,
  então desligar as notificações no `config.json` vale na hora.
- O atalho de captura de tela funciona em todos os modos; os avisos de falha dele vão para o balão do ícone quando
  há ícone, e para lugar nenhum nos outros casos (o contorno piscando e o som ainda avisam). Veja
  [cli-screenshots.md](cli-screenshots.md).
- `using var` descarta os dois quando o método termina, o que encerra os loops de mensagens deles.

Depois vêm o atalho de tarefa e os balões de tarefa:

```csharp
GlobalHotkey? taskHotkey = null;
string? taskKeys = null;
void UpdateTaskHotkey()
{
    var keys = options.TaskDetection.Enabled ? options.TaskDetection.Hotkey : null;
    if (keys == taskKeys)
    {
        return;
    }

    taskHotkey?.Dispose();
    taskKeys = keys;
    taskHotkey = GlobalHotkey.Start(keys, "task", () => MarkTask(tasks, trayIcon), trayIcon is null ? null : trayIcon.ShowWarning);
}

UpdateTaskHotkey();
reloader.Applied += _ => UpdateTaskHotkey();
tasks.Found += (_, task) =>
{
    if (options.TaskDetection.Notify == "each")
    {
        trayIcon?.ShowForPage("Task detected" + (task.At.Length > 0 ? $" ({task.At})" : ""), task.Title, "tasks");
    }
};
tasks.Finished += (file, _) =>
{
    var open = file.Tasks.Count(t => t.State == TaskState.New);
    if (options.TaskDetection.Notify != "off" && open > 0)
    {
        trayIcon?.ShowForPage("Tasks from the meeting", $"{open} task(s) detected in {file.Title ?? file.App}, waiting for you.", "tasks");
    }
};
```

- **O atalho de tarefa acompanha as configurações ao vivo.** Ao contrário de `Screenshots.*` (só após reiniciar),
  `UpdateTaskHotkey` roda no início e depois de cada recarga aplicada (`ConfigReloader.Applied`). Ele registra
  `TaskDetection.Hotkey` (`Shift+Win+K` por padrão) só enquanto `TaskDetection.Enabled` é true; quando as teclas
  mudam, descarta o `GlobalHotkey` antigo e inicia um novo; um valor vazio ou inválido não registra nada. O bloco
  `finally` descarta o último.
- **`MarkTask`** chama `TaskDetector.MarkHere()`. Com uma reunião acompanhada, mostra "Task marked" ("Earshot will
  read what was said just before 12:34."); sem nenhuma, o balão de aviso "Task not marked" ("No meeting is being
  followed by task detection right now.").
- **Balões conforme `TaskDetection.Notify`**: `each` (padrão) mostra "Task detected (12:34)" com o título da tarefa a
  cada uma encontrada, e a contagem no fim da reunião; `quiet` mostra só "Tasks from the meeting" quando a lista de
  tarefas é salva ao lado da transcrição, e só se alguma ainda estiver *New*; `off` não mostra nenhum. Todo balão de
  tarefa é `ShowForPage(..., "tasks")`: um clique abre o app na página Tarefas (veja
  [cli-background-and-tray.md](cli-background-and-tray.md#notify-showwarning-showforpage-e-openballoontarget)).
  Sem ícone perto do relógio (`trayIcon` null) nada é mostrado.
- **`TasksStatus(tasks)`** põe `TaskDetector.Status()` em cada snapshot (`status.json` → `Tasks`: só contagens e
  caminhos). Se ele lançar, o snapshot é gravado sem isso e uma linha de Debug diz por quê.

```csharp
try
{
    if (liveUi)
    {
        const string footer = "[grey]Ctrl+C to stop. Closing the window also stops safely.[/]";
        await ShowLiveAsync(AnsiConsole.Console, footer, Snapshot,
            done: () => engineTask.IsCompleted,
            wait: () => Task.WhenAny(engineTask, Task.Delay(500, CancellationToken.None)),
            showLast: true);
    }
    else if (mode == EngineHostMode.Console)
    {
        AnsiConsole.MarkupLine($"Earshot {AppInfo.Version} running ({options.Trigger.Mode}). Press Ctrl+C to stop.");
    }

    await engineTask;
    await updateTask;
    await retentionTask;
    await statusTask;
    await reloadTask;
}
finally
{
    taskHotkey?.Dispose();
    Log.Written -= OnLog;
    StatusFile.Delete();
    stopped.Set();
}

return 0;
```

- No modo `LiveConsole` o loop lê o engine **em memória** (`Snapshot`), não o arquivo, e o `wait` dele acorda
  mais cedo quando a task do engine termina (`Task.WhenAny`).
- As tasks são aguardadas uma a uma; cada uma termina rápido depois que o token é cancelado.
- `finally`: apagar o `status.json` é como os outros processos ficam sabendo que o gravador se foi (o dashboard
  então mostra "Earshot is not running."). `stopped.Set()` libera o handler de fechamento que está segurando o
  desligamento do Windows.

### PublishStatusAsync

```csharp
while (!engineTask.IsCompleted)
{
    try
    {
        StatusFile.Write(snapshot());
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        // Transient (e.g. a reader has the file open); try again next second.
    }

    await Task.WhenAny(engineTask, Task.Delay(1000));
}
```

`StatusFile.Write` grava de forma atômica (arquivo temporário + rename, veja [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md)).
Um leitor que esteja com o arquivo aberto nesse instante pode fazer o rename falhar; o segundo seguinte resolve.
Os leitores tratam um snapshot com mais de 5 s (`StatusSnapshot.StaleAfter`) como "não está rodando", o que cobre
um gravador que foi morto antes de conseguir apagar o arquivo.

### OnLog, UpdateTitle, RenderSnapshot

| Método | O que faz |
|---|---|
| `OnLog(LogEntry)` | Adiciona a entrada a `_events` e descarta as mais antigas até sobrarem 8. O snapshot as copia, então o dashboard e o app mostram as últimas 8 linhas de log. |
| `UpdateTitle(StatusSnapshot?)` | Título do console: `● REC 12:34 - Earshot` durante a gravação, `Earshot <version>` fora dela. |
| `RenderSnapshot(status, footer)` | `Dashboard.Render(status, footer, DateTimeOffset.Now)` (veja [Dashboard](cli-background-and-tray.md#dashboard)). |

### RetentionLoopAsync

Roda `RetentionService.Run(options, now)` numa thread do thread pool (`Task.Run`: ele mexe no disco) quando
`Retention.Days > 0` ou `TaskDetection.KeepDays > 0`, depois espera uma hora. Ele lê as duas configurações a cada
volta, então uma mudança ao vivo vale na volta seguinte. Erros de I/O são registrados como avisos e não param o loop. Veja
[core-retention.md](core-retention.md).

### UpdateLoopAsync

```csharp
var updater = new UpdateService();
if (!options.Updates.AutoCheck || !updater.CanSelfUpdate || AppInfo.ParsedVersion is not { } current)
{
    return;
}

await Task.Delay(FirstUpdateCheckDelay, cts.Token);
while (!cts.IsCancellationRequested)
{
    try
    {
        var update = await updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cts.Token);
        publish(options.Updates.AutoInstall ? null : update?.Version.ToString());
        if (update is not null)
        {
            Log.Info($"Version {update.Version} is available.");
            if (options.Updates.AutoInstall)
            {
                var file = await updater.DownloadAsync(update, null, cts.Token);
                while (engine.IsBusy)
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), cts.Token);
                }

                Log.Info($"Restarting to install {update.Version}.");
                RestartRequest.Pending = new RestartRequest(file);
                await cts.CancelAsync();
                return;
            }
        }
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
    {
        Log.Warning($"Update check failed: {ex.Message}");
    }

    await Task.Delay(TimeSpan.FromHours(options.Updates.CheckIntervalHours), cts.Token);
}
```

- Nenhuma verificação quando as atualizações estão desligadas, quando roda a partir do código-fonte
  (`CanSelfUpdate` é false sob `dotnet run`) ou quando a versão não pode ser interpretada.
- Com `AutoInstall` desligado, a versão só vai para o `status.json` (`publish`), e o app a oferece num banner.
- O download acontece durante a gravação; a **instalação** espera até `engine.IsBusy` ser false (nada sendo
  gravado, nada sendo transcrito), conferido a cada 10 s.
- Ele não troca o executável aqui. Registra o desejo (`RestartRequest.Pending`) e cancela o gravador inteiro
  **como se o usuário o tivesse parado**, para que o desligamento normal finalize tudo. O `Program.cs` então
  instala e reinicia (veja [acima](#rodar-liberar-e-reiniciar-linhas-194217)).
- Erros de rede e de interpretação são registrados e tentados de novo no intervalo seguinte. `Updates.*` é uma
  seção que só vale após reiniciar (veja [core-configuration.md](core-configuration.md)).

## StopCommand

```csharp
public sealed class StopCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!EngineControl.IsRunningElsewhere() || !EngineControl.RequestStop())
        {
            Ui.Info("Earshot is not running.");
            return 0;
        }

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (EngineControl.IsRunningElsewhere() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(250);
        }

        if (EngineControl.IsRunningElsewhere())
        {
            Ui.Warning("Earshot is still finishing; it will stop in a moment.");
            return 1;
        }

        Ui.Success("Earshot stopped.");
        return 0;
    }
}
```

`EmptyCommandSettings` é a classe de settings do Spectre para um comando sem argumentos. `RequestStop` abre o
evento nomeado `Local\Earshot.Stop` e o sinaliza; devolve false quando o evento não existe (nenhum gravador
escutando). Depois o comando consulta o mutex do gravador a cada 250 ms por até 15 s. Parar leva um instante porque
a gravação atual é finalizada (a reunião é transcrita no próximo início, veja o comentário da classe). Saída 1 só
quer dizer "ainda não parou".

## PauseSettings e PauseCommand

```csharp
[CommandOption("-m|--minutes <MINUTES>")]
public int Minutes { get; init; } = 60;

public override ValidationResult Validate() =>
    Minutes is < 1 or > 7 * 24 * 60 ? ValidationResult.Error("--minutes must be between 1 and 10080 (a week).") : ValidationResult.Success();
```

```csharp
var until = DateTimeOffset.Now.AddMinutes(settings.Minutes);
PauseState.Write(EarshotPaths.LocalDir, until);
if (EngineControl.IsRunningElsewhere() && EngineControl.RequestPauseReload())
{
    Ui.Success($"Recording paused until {until:HH:mm}. The current meeting (if any) stops here and is transcribed. 'earshot resume' ends the pause.");
}
else
{
    Ui.Success($"Recording will stay paused until {until:HH:mm} when Earshot starts. 'earshot resume' ends the pause.");
}
return 0;
```

A pausa é **primeiro um arquivo** (`PauseState`, em `%LOCALAPPDATA%\Earshot`), depois um sinal. Gravar o arquivo
primeiro faz a pausa sobreviver a reinícios e funcionar mesmo quando o Earshot não está rodando; o evento `Pause`
só avisa um gravador em execução para reler o arquivo (`engine.ApplySavedPause`). Saída sempre 0.

## ResumeCommand

Lê o arquivo de pausa para saber se havia uma pausa ativa (`until > now`), limpa-o, sinaliza um gravador em
execução e diz "Recording resumed." ou "Recording was not paused." (ambos com saída 0).

## SkipSettings e SkipCommand

```csharp
var status = StatusFile.Read();
if (!EngineControl.IsRunningElsewhere() || status is null || status.IsStale(DateTimeOffset.Now))
{
    Ui.Info("Earshot is not running.");
    return 0; // nothing is being recorded, as with "stop" when nothing runs
}

if (status.State != EngineState.Recording)
{
    Ui.Info("No meeting is being recorded.");
    return 0;
}

var meeting = $"{status.CurrentApp}, {Durations.Short(status.RecordingElapsed)}";
if (!settings.Yes)
{
    if (!Ui.Interactive)
    {
        Ui.Error("Add --yes to confirm deleting the meeting being recorded.");
        return 1;
    }

    if (!AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) and delete what was recorded?", defaultValue: false))
    {
        return 0;
    }
}

EngineControl.RequestSkip();
Ui.Success($"The meeting ({meeting}) was not kept. Earshot records again when the next meeting starts.");
return 0;
```

- Ele lê o `status.json` para saber *o que* está sendo gravado (`ms-teams, 12:34`), para que a pergunta seja
  concreta.
- **Destrutivo, então confirma.** `AnsiConsole.Confirm(..., defaultValue: false)` mostra `[y/N]`: apertar Enter
  responde *não*. Um script precisa passar `--yes`; sem ele e sem console, o comando se recusa com saída 1 em vez de
  travar numa pergunta que ninguém pode responder.
- `Markup.Escape(meeting)`: o nome do app vem de fora (um nome de processo); um `[` nele seria lido como markup do
  Spectre (veja [escape de markup](../02-fundamentals/09-console-apps-with-spectre.md#markup-e-escape)).
- O commit `99cdf06` mudou o caso "não está rodando" de saída 1 para saída 0, para combinar com o `stop`.

## RecordSettings e RecordCommand

| Opção | Tipo | Padrão | Validação |
|---|---|---|---|
| `-l, --label <LABEL>` | string | `"manual"` | — (usado no nome do arquivo) |
| `-s, --seconds <SECONDS>` | int? | nenhum | `Seconds is <= 0` → "--seconds must be positive." |
| `--no-transcribe` | flag | false | — |

`record` é o gravador manual (uma reunião presencial, um teste). Ele roda em primeiro plano neste console.

```csharp
// Same single-instance lock as "run": two recorders would capture the same meeting twice.
if (!EngineControl.TryAcquire())
{
    Ui.Warning("Earshot is already running and records meetings automatically. Close it to record manually.");
    return 1;
}
```

Depois: carrega a config (1 se inválida), abre um escopo de Ctrl+C, garante os modelos (a menos que haja
`--no-transcribe` ou a transcrição esteja desligada), cria uma pasta de sessão (`SessionStore.Create(label, now)`)
e inicia um `DualTrackRecorder` nela. Se o gravador não conseguir iniciar (sem microfone...), a sessão vazia é
apagada e o comando sai com 1.

```csharp
var gate = new Lock();
var recording = true;
using var screenshots = ScreenshotHotkey.Start(options.Screenshots, (png, window) =>
{
    lock (gate)
    {
        return recording ? store.AddScreenshot(session, options.Output, recorder.Elapsed, png, window) : null;
    }
}, notify: null);
```

O atalho de captura de tela funciona aqui também. O destino roda numa thread do thread pool; `gate` e `recording`
garantem que uma captura que chegue *enquanto* a gravação para seja recusada (devolve null → contorno vermelho) em
vez de ser gravada numa sessão que está sendo fechada.

```csharp
var stopOnEnter = Ui.Interactive
    ? Task.Run(() => Console.ReadLine(), CancellationToken.None)
    : Task.Delay(Timeout.Infinite, cts.Token);
var limit = settings.Seconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

bool KeepRecording() => !cts.IsCancellationRequested && !stopOnEnter.IsCompleted && (limit is null || recorder.Elapsed < limit);
```

Três maneiras de parar, combinadas numa função local: Ctrl+C, Enter (um `ReadLine` bloqueante numa thread do pool,
para que o loop da interface continue rodando) ou o limite de `--seconds`. Sem console, o "Enter" é substituído por
uma task que nunca termina.

O ramo interativo desenha um display ao vivo de uma linha a cada 200 ms: `● REC 00:42  Me ████░░░░  Others ██░░░░░░`
com "Press Enter to stop." (`Ui.Meter` desenha as barras de nível). O ramo não interativo imprime uma linha e
fica consultando.

```csharp
    lock (gate)
    {
        recording = false;
    }

    recorder.Stop();
}

// The recording's Ctrl+C is spent (or was never pressed): the next press stops the transcription below.
cts.Dispose();
```

**Por que descartar o `cts` aqui, explicitamente, antes que o `using` o faça?** Vários escopos de Ctrl+C podem estar
abertos ao mesmo tempo ([CtrlCCancellation](cli-background-and-tray.md#ctrlccancellation)), e um escopo descartado
"devolve a tecla". O escopo da gravação já foi gasto quando a gravação para; descartá-lo de imediato deixa a tecla
para o escopo ainda em uso, o da transcrição. O commit `5ad55f3` ("Record: Ctrl+C during the transcription stops it
and keeps the audio, instead of being swallowed by the recording's spent handler") introduziu isso: "A Ctrl+C scope
now gives the key back when it is disposed, so the first press goes to the scope still in use."

```csharp
session.EndedAt = DateTimeOffset.Now;
session.Status = SessionStatus.Pending;
store.Save(session);
Ui.Success($"Recorded {Durations.Short(session.Duration)}.");

if (settings.NoTranscribe)
{
    Ui.Info($"Audio kept in {session.Directory}. 'earshot run' will transcribe it.");
    return 0;
}
```

A sessão é salva como `Pending` **antes** de transcrever: se algo der errado daqui em diante, o próximo
`earshot run` a encontra e a transcreve (segurança contra travamentos por projeto).

```csharp
var transcriber = SessionTranscriber.For(options, store);
string? path = null;
using var transcribing = Ui.CancelOnCtrlC(cancellationToken);
try
{
    await Ui.TaskProgress()
        .StartAsync(async progressContext =>
        {
            var task = progressContext.AddTask("Transcribing", maxValue: 1);
            var report = new InlineProgress<TranscriptionProgress>(p =>
            {
                task.Description = TranscriptionProgress.Describe(p.Phase);
                task.Value = p.Overall;
            });
            path = await transcriber.TranscribeAsync(session, writeWhenEmpty: true, report, transcribing.Token);
            task.Value = 1;
        });
}
catch (OperationCanceledException) when (transcribing.IsCancellationRequested)
{
    Ui.Warning($"Transcription stopped. Audio kept in {session.Directory}; 'earshot run' will transcribe it.");
    return 1;
}
```

- Um escopo novo de Ctrl+C para a transcrição.
- `InlineProgress<T>` (Core) chama a lambda **de forma síncrona** na thread que reporta, ao contrário do
  `Progress<T>` do .NET, que posta para um contexto capturado; a task de progresso do Spectre é thread-safe, então
  isso não tem problema e mantém a barra em dia.
- `writeWhenEmpty: true`: uma gravação manual sempre ganha um arquivo de transcrição, mesmo "No speech detected" (o
  usuário pediu explicitamente).
- `catch ... when (transcribing.IsCancellationRequested)`: um filtro de exceção. Só um cancelamento causado pelo
  *nosso* Ctrl+C vira uma mensagem amigável; qualquer outra `OperationCanceledException` vai para o tratador
  global.

## TranscribeSettings e TranscribeCommand

| Opção | Significado | Validação |
|---|---|---|
| `<FILE>` (argumento 0) | Arquivo de áudio (wav, mp3, m4a...) | Precisa existir: `File not found: ...` |
| `--language <CODE>` | Sobrescreve `Transcription.Language` nesta execução | — |
| `--speaker <LABEL>` | Rótulo de todas as linhas (padrão: `Output.OthersLabel`) | — |
| `--model <NAME>` | Sobrescreve o modelo do catálogo (e limpa `Model.Path`) | — |
| `--print` | Também imprime a transcrição | — |
| `--diarize` | Distingue as pessoas que falam | — |
| `--speakers <COUNT>` | Quantidade esperada; implica `--diarize` | 1–20 |
| `--from <TIME>`, `--to <TIME>` | Só um trecho: `754`, `12:34` ou `1:02:34` | `TranscriptWriter.TryParseTime`; `--to` depois de `--from` |
| `--no-save` | Só imprime, não grava arquivo | — |

`Validate()` roda **antes** do `ExecuteAsync`, então um arquivo inexistente ou um tempo inválido é recusado com
saída 1 antes de qualquer modelo ser carregado. As sobrescritas mudam só as `options` em memória; o `config.json`
nunca é gravado.

A execução, passo a passo:

1. **Converte se necessário.** `WavFile.IsWhisperFormat(input)` confere se é PCM mono de 16 kHz. Qualquer outra
   coisa é convertida para `%TEMP%\earshot-<guid>.wav` sob um spinner (`AnsiConsole.Status()`). Veja
   [core-audio.md](core-audio.md) e [formato de arquivo WAV](../08-concepts/wav-file-format.md).
2. **Corta um trecho** quando `--from`/`--to` são dados: `WavFile.WriteClip(wav, clip, from, to)` grava outro
   arquivo temporário e devolve o **deslocamento** do recorte, somado de volta a cada timestamp depois
   (`s with { Start = s.Start + offset, ... }`). É assim que `--from 12:20` imprime `[00:12:31]`, o tempo na
   gravação *inteira*, algo em que a skill de agente se apoia.
3. **Transcreve** com um `WhisperTranscriber` e uma barra de progresso. A descrição da task é
   `Markup.Escape(Path.GetFileName(input))`, porque um nome de arquivo como `call [final].m4a` quebraria o markup.
4. **Diariza** (opcional): o `SherpaSpeakerDiarizer` dá os turnos de fala; se vozes foram ensinadas, um
   `SherpaVoiceEmbedder` e o `SpeakerRecognizer` trocam "Speaker 2" por um nome; o `SpeakerAssigner` rotula os
   segmentos. Veja [core-diarization.md](core-diarization.md).
5. **Junta e descreve**: `TranscriptMerger.Merge(segments, 2 s)` junta em parágrafos linhas próximas da mesma
   pessoa; `TranscriptMetadata` usa o nome do arquivo (higienizado), a data da última gravação dele como início, a
   duração do áudio, o idioma resolvido e o runtime usado (CPU, Vulkan, CUDA...).
6. **Saída**: `RenderText` no console com `--print` ou `--no-save`; `TranscriptWriter.Write` na pasta de
   transcrições, a menos que haja `--no-save`.
7. `finally`: os arquivos temporários são apagados aconteça o que acontecer.

O `TranscribeCommand` **não** pega a trava do gravador: ele não grava, então pode rodar ao lado de um Earshot em
execução (os dois usariam a GPU).

## RetrySettings e RetryCommand

`--discard` apaga o áudio das reuniões que falharam em vez de transcrevê-las de novo.

Reuniões que falharam mantêm seu áudio (a retenção não mexe nelas; veja [core-retention.md](core-retention.md)). O
comando:

1. Lista-as (`store.FindFailed()`), cada uma com data, app, duração e o erro em vermelho.
2. `--discard`: `SessionStore.Delete` em cada uma, saída 0.
3. Se um gravador está rodando: `EngineControl.RequestRetry()` → o gravador as recoloca na fila; o progresso
   aparece no ícone perto do relógio e no dashboard. Saída 1 só se o sinal não pôde ser enviado.
4. Caso contrário, ele **vira** um gravador de vida curta: `TryAcquire` (saída 1 com "Earshot is starting" se
   perdeu uma corrida), garante os modelos e então, para cada sessão, zera `Attempts = 0`, `Status = Pending`,
   salva e transcreve com uma barra de progresso. `writeWhenEmpty: !session.Continuous` (um trecho silencioso do
   modo contínuo não merece um arquivo). Ctrl+C para com "The rest stays pending"; um erro numa reunião é
   impresso e contado, e o loop continua. Saída 1 quando alguma falhou.

## StatusCommand

Três blocos, cada um num método privado:

| Método | Mostra |
|---|---|
| `ShowOverview` | Um `Panel` com um `Grid`: versão, caminho da config (ou "(defaults, not saved yet)"), modo, idioma, modelo `(downloaded)`/`(missing)`, pasta de transcrições, iniciar com o Windows, pessoas que falam ("told apart" / "Me / Others"), retenção em palavras (`DescribeRetention`: "keep forever", "delete audio after 30 day(s), keep transcripts" ou "delete after 30 day(s)"). |
| `ShowPendingSessions` | Uma `Table` com toda sessão que não está `Done` (id, status, duração, erro), e uma dica sobre `earshot retry` quando alguma falhou. Nada quando não há nenhuma. |
| `ShowRecentTranscripts` | As 5 transcrições mais novas (`RecentTranscripts.List(dir, 5)`). |

Ele só lê arquivos: funciona com ou sem um gravador em execução. Note que ele chama `configStore.Load()`
diretamente (não `Ui.LoadValidConfig`): mostra até uma configuração inválida, mas um arquivo com JSON quebrado faz
o `Load` lançar uma exceção, que o tratador global informa.

## ConfigWizardCommand

A configuração interativa, `earshot config` (e o primeiro `earshot`). O `ExecuteAsync` recusa um console não
interativo (saída 1) e, fora isso, roda `RunWizard` e depois `EnsureModelsAsync` para baixar o que as respostas
exigem.

`RunWizard(ConfigStore store)` é `public static` porque o `RunCommand` também o chama. Ele faz treze perguntas,
cada uma em seu próprio método pequeno, sempre **partindo do valor atual**, para que apertar Enter o mantenha:

| # | Método | Prompt do Spectre | Configuração |
|---|---|---|---|
| 1 | `AskLanguage` | `SelectionPrompt<(Code, Name)>`, o idioma atual primeiro | `Transcription.Language` |
| 2 | `AskModel` | `SelectionPrompt<ModelInfo>`, tamanho de página 12, os baixados marcados com `[downloaded]` | `Model.Name` (e `Model.Path = null`) |
| 3 | `AskModelsFolder` | `TextPrompt<string>` com um padrão e validação "Required" | `Model.Directory` |
| 4 | `AskTrigger` | `SelectionPrompt<TriggerMode>` | `Trigger.Mode` |
| 5 | `AskMicrophone` | `SelectionPrompt<MicChoice>`: "Same as the meeting app (the Windows default when it is unknown)" + todo dispositivo de entrada | `Audio.MicDevice` |
| 6 | `AskSystemAudio` | `Confirm` | `Audio.CaptureSystemAudio` |
| 7 | `AskDiarization` | `Confirm`, depois um `TextPrompt` que precisa conter `{n}` | `Transcription.Diarization`, `Output.SpeakerLabelTemplate` |
| 8 | `AskFolders` | dois `TextPrompt`s | `Output.TranscriptsDir`, `Output.AudioDir` |
| 9 | `AskVocabularyHint` | `TextPrompt`, `.AllowEmpty().HideDefaultValue()` | `Transcription.InitialPrompt` |
| 10 | `AskTranscriptAudio` | `TextPrompt` validado por `TranscriptAudioKinds.TryParse` | `Output.TranscriptAudio` |
| 11 | `AskKeepAudio` | `Confirm` | `Audio.KeepAudio` |
| 12 | `AskRetention` | `TextPrompt<int>`, `days >= 0` ("Delete the audio of meetings after how many days?"), depois, se for maior que 0, `Confirm` "Delete the transcripts (the text) then too?" | `Retention.Days`, `Retention.DeleteTranscripts`; responder não também liga `Retention.DeleteTranscriptAudio` |
| 13 | `AskUpdates` | `Confirm` | `Updates.AutoInstall` (e `AutoCheck` ligado se a instalação estiver ligada) |

Alguns detalhes que valem o estudo:

- **Pôr o valor atual em primeiro.** `AddChoices(Languages.OrderByDescending(l => l.Code == options.Transcription.Language))`
  ordena `true` antes de `false`, então a escolha atual é o primeiro item destacado e Enter a mantém. O teste
  aperta ↓ uma vez para escolher "o que vem depois do atual".
- **Conversores e escape.** `UseConverter` transforma um item no seu texto de exibição. A lista de modelos escapa a
  linha inteira (`Markup.Escape($"{m.Name,-20} {m.Size,8}  {m.Description}" + " [downloaded]")`), e é por isso que o
  texto literal `[downloaded]` é mostrado em vez de ser lido como um estilo (inexistente). Um teste confere que ele
  aparece.
- **Loops de validação.** `TextPrompt.Validate(...)` pergunta de novo diante de um erro: o teste digita `Me, Both`,
  vê `Use Meeting, Me and/or Others` e digita de novo.
- **A pasta de modelos só é movida depois que as respostas são válidas.** `AskModelsFolder` devolve a pasta
  *antiga* quando os modelos precisam ser movidos (há arquivos de modelo, a pasta mudou e o Earshot não está
  rodando; se estiver, um aviso manda usar `earshot models move` depois). A movimentação acontece depois que
  `ConfigValidator.Validate` deu certo:

  ```csharp
  // Only now that the answers can be saved: moved earlier, the models would sit where no settings point.
  if (moveModelsFrom is not null)
  {
      var moved = AnsiConsole.Status().Start("Moving existing models...", _ =>
          ModelMover.Move(moveModelsFrom, Environment.ExpandEnvironmentVariables(options.Model.Directory!)));
      Ui.Success($"Moved {moved.Count} model file(s).");
  }
  ```

  O teste `Models_move_to_the_new_folder_only_once_the_answers_are_valid` faz a validação falhar (um
  `Updates.Repository` inválido, uma configuração que o assistente não pergunta) e confere que os modelos ficaram
  onde as configurações salvas apontam.
- **Respostas inválidas.** Cada erro é impresso com `✗` e `RunWizard` devolve null; nada é salvo.
- **OfferStartup.** Depois de salvar, quando o build consegue se atualizar sozinho (é o single-file instalado) e a
  inicialização com o Windows ainda não está ligada, ele pergunta "Start Earshot automatically when you log on to
  Windows?".
- `MicChoice(AudioDeviceInfo? Device)` é um record privado minúsculo para que a lista de seleção possa conter
  "nenhum dispositivo" (o microfone do app de reunião, senão o padrão do Windows) ao lado dos dispositivos reais.

## ConfigShowCommand, ConfigSetSettings, ConfigSetCommand, ConfigPathCommand

| Classe | Comportamento |
|---|---|
| `ConfigShowCommand` | `store.Load()` (saída 1 com JSON quebrado), depois uma tabela de duas colunas com cada par de `ConfigPath.List(options)`, chaves e valores escapados; depois o caminho do arquivo, ou "(defaults; no configuration file yet)". |
| `ConfigSetSettings` | `<KEY>` (por exemplo `Transcription.Language`) e um `[VALUE]` opcional ("Omit to clear"; listas são separadas por vírgula). Colchetes em `[VALUE]` tornam o argumento opcional; sinais de menor/maior o tornam obrigatório. |
| `ConfigSetCommand` | Carrega duas vezes (`before` e `options`), `ConfigPath.Set(options, key, value)`, valida, salva, imprime `Key = value`. Depois `LiveConfig.Changed(before, options)` diz se a chave **só vale após reiniciar** (`Trigger.Mode`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`...) e diz "Restart Earshot..." ou "A running Earshot applies it within a few seconds". `ArgumentException` (chave desconhecida, valor inválido) e `InvalidOperationException` (arquivo quebrado) viram `✗` + saída 1. |
| `ConfigPathCommand` | Imprime `new ConfigStore().Path` com `AnsiConsole.WriteLine` (texto puro, sem markup), para que scripts possam capturá-lo. |

## FolderMove

[`FolderMove.cs`](../../../../src/Earshot.Cli/Commands/FolderMove.cs) é um pequeno template compartilhado por
`models move` e `recordings move`. Os dois fazem os mesmos cinco passos; só o "o quê" muda, então ele é passado como
funções:

```csharp
public static int Run<T>(
    string folder, string what, string closeReason,
    Func<EarshotOptions, string, Action<string>, IReadOnlyList<T>> move,
    Func<Exception, string, string> failure,
    Action<EarshotOptions, string> point,
    Action<IReadOnlyList<T>, string> done)
{
    if (!Ui.RequireEarshotClosed(closeReason))
    {
        return 1;
    }

    var store = new ConfigStore();
    var options = Ui.LoadValidConfig(store);
    if (options is null)
    {
        return 1;
    }

    var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder));
    IReadOnlyList<T> moved = [];
    try
    {
        AnsiConsole.Status().Start($"Moving {what}...", status =>
        {
            moved = move(options, to, item => status.Status($"Moving {Markup.Escape(item)}..."));
        });
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Ui.Error(failure(ex, to));
        return 1;
    }

    point(options, folder);
    store.Save(options);
    done(moved, to);
    return 0;
}
```

1. **O Earshot precisa estar fechado** (`Ui.RequireEarshotClosed`): um gravador em execução pode estar com um modelo
   carregado ou um WAV aberto. A mensagem é `Close Earshot first (<reason>), then run this command again.`
2. Carrega uma configuração válida.
3. Expande as `%VARIÁVEIS%` e torna o caminho absoluto **para a movimentação**.
4. Move sob um spinner cujo texto acompanha cada item (`status.Status(...)` muda o rótulo do spinner).
5. Aponta a configuração para a pasta **como foi digitada** (`point(options, folder)`, não `to`), para que um valor
   como `%USERPROFILE%\models` continue portável. Salva só depois de uma movimentação bem-sucedida.

| Chamador | `move` | `failure` | `point` |
|---|---|---|---|
| `ModelsMoveCommand` | `ModelMover.Move(current models dir, to, moving)` | "Could not move the models: ..." | `Model.Directory = folder` |
| `RecordingsMoveCommand` | `new SessionStore(audioDir).MoveAll(to, moving)` | "...Those already moved are in {to}; run the command again to move the rest." | `Output.AudioDir = folder` |

## ModelsListCommand, ModelsDownloadSettings, ModelsDownloadCommand, ModelsMoveSettings, ModelsMoveCommand

| Classe | Comportamento |
|---|---|
| `ModelsListCommand` | Tabela de `ModelCatalog.Models`: nome (verde em negrito quando ativo), tamanho, `downloaded` / `-` e `(active)`, descrição; depois a pasta de modelos. "Ativo" quer dizer que `Model.Path` está vazio e o nome bate. |
| `ModelsDownloadSettings` | `[NAME]` (padrão: o modelo configurado), `--use` (também torná-lo o modelo configurado), `--diarization` (também os modelos de diarização). |
| `ModelsDownloadCommand` | Nome desconhecido → saída 1. Baixa com `Ui.DownloadModelAsync`, a menos que o arquivo exista; `--use` salva a escolha. **Sempre** busca o pequeno modelo de VAD quando falta, mesmo com `Model.UseVad` desligado (comentário no código: ao contrário dos outros comandos). Busca os modelos de diarização com `--diarization` ou quando a diarização está configurada. Escopo de Ctrl+C em volta. |
| `ModelsMoveSettings` | `<FOLDER>`; variáveis de ambiente permitidas. |
| `ModelsMoveCommand` | `FolderMove.Run(...)`, depois imprime cada arquivo movido com seu tamanho em MB e um total em GB. |

## RecordingsMoveSettings, RecordingsMoveCommand, RecordingsExportSettings, RecordingsExportCommand

`recordings move` é o `FolderMove` sobre `SessionStore.MoveAll` (ele move também as gravações pendentes).

`recordings export` salva o áudio de reuniões transcritas **antes** de `Output.TranscriptAudio` existir (ou estar
ligado) ao lado das transcrições delas, e cria links para ele a partir delas:

```csharp
var kinds = settings.Audio is null ? options.Output.TranscriptAudio : TranscriptAudioKinds.Split(settings.Audio);
if (!kinds.All(TranscriptAudioKinds.IsKnown) || kinds.Count == 0)
{
    Ui.Error($"Choose the audio to save: {string.Join(", ", TranscriptAudioKinds.All)}.");
    return 1;
}
```

Depois ele seleciona as sessões que estão `Done`, cuja transcrição ainda existe e ainda não tem arquivo de áudio
(`MeetingAudioExporter.FilesOf(...)` está vazio), conserta o cabeçalho WAV de cada faixa (`WavFile.RepairHeader`:
quando o processo morreu durante a gravação, os tamanhos do cabeçalho nunca foram finalizados), exporta (`Meeting` =
os dois lados mixados, `Me`, `Others`; MP3 ou WAV) e chama `TranscriptWriter.LinkAudioFiles` para acrescentar os
links à transcrição. Rodá-lo duas vezes não faz nada na segunda ("Every transcript with a recording already has its
audio next to it."). Veja [core-audio.md](core-audio.md) e [core-output.md](core-output.md).

`--format <FORMAT>` tem o tipo `AudioFileFormat?` (um enum): o próprio Spectre converte `Wav` ou `Mp3` e recusa
qualquer outra coisa com um erro de interpretação.

## DevicesCommand

Uma tabela de `AudioDevices.List()`: tipo (Microphone / Speakers), nome, padrão e o id do endpoint em cinza, mais
uma dica de que parte de um nome basta para `Audio.MicDevice`. Veja [endpoints de áudio](../08-concepts/audio-endpoints-and-sessions.md).

## StartupEnableCommand, StartupDisableCommand, StartupStatusCommand

| Classe | Comportamento |
|---|---|
| `StartupEnableCommand` | Recusa a menos que o arquivo em execução seja o `earshot.exe` (sob `dotnet run` o processo é o `dotnet.exe` ou um hospedeiro de dll; registrar isso iniciaria a coisa errada). Chama `StartupRegistration.Enable(exe)`, que grava `"<exe>" run --background` em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. |
| `StartupDisableCommand` | Apaga o valor (sem erro se não existir). |
| `StartupStatusCommand` | Mostra o comando registrado ou "disabled". |

O nome do valor é `Earshot`, ou um nome derivado de `EARSHOT_HOME` para uma cópia portátil (commit `ffd3ac5`), ou
`EARSHOT_STARTUP_NAME` (testes), para que um teste ou uma cópia portátil nunca substitua a entrada da cópia
instalada. Veja [registro do Windows](../08-concepts/windows-registry.md) e [core-platform.md](core-platform.md).

## UpdateSettings e UpdateCommand

`--check` só verifica. O comando imprime a versão atual, consulta o GitHub Releases sob um spinner
(`HttpRequestException` → saída 1) e então:

- sem atualização → "You have the latest version.", saída 0;
- `--check` → mostra a versão nova e a página da release, saída 0;
- `!updater.CanSelfUpdate` (rodando a partir do código-fonte) → aviso, saída 0;
- caso contrário, baixa com uma barra de progresso (descrição, barra, porcentagem, bytes), `updater.Install(file)`
  (o download é conferido contra o arquivo `.sha256` da release, e recusado sem ele; depois o arquivo em execução é
  renomeado para `.old` e o novo é movido para o lugar; veja [core-updates.md](core-updates.md)), e avisa que um
  `earshot run` em execução troca de versão no próximo reinício. Saída 1 quando a instalação falhou.

Ao contrário do loop de atualização do gravador, o comando instala **na hora**: o processo em execução é um comando
curto, e o Windows permite renomear um executável em execução.

## CleanupSettings e CleanupCommand

| Opção | Significado | Validação |
|---|---|---|
| `--dry-run` | Só lista o que seria apagado | — |
| `--days <DAYS>` | Sobrescreve `Retention.Days` nesta execução | `Days is < 1` → "--days must be at least 1." |

`RetentionService.Run(options, now, dryRun)` devolve as transcrições, os áudios de transcrições mantidas, as sessões e as listas de tarefas apagadas (ou que
seriam) e o tamanho delas; cada caminho é impresso como `would delete` / `deleted`, depois um resumo. O resumo cita
só o que está ligado: "N transcript(s) and N recording(s) older than D day(s)" quando `Retention.Days > 0` (com ", N audio file(s)" no meio
quando houve algum), "the
tasks of N meeting(s) older than K day(s)" quando `TaskDetection.KeepDays > 0`, depois os MB. `--days` muda só
`Retention.Days`. Com `Retention.Days = 0` (e sem `--days`) e `TaskDetection.KeepDays = 0`, nada é apagado
("Retention is disabled ..."). Este é o comando que motivou a interpretação estrita.

## TasksReplaySettings e TasksReplayCommand

`earshot tasks replay <meeting>` testa a detecção de tarefas numa reunião gravada, como se ela estivesse acontecendo
agora. A reunião, a transcrição dela e o `config.json` não mudam: `TaskDetection.Enabled` vira true **só nesta
execução**, e as tarefas vão para outra pasta. Quem faz o trabalho é `TaskReplay.RunAsync`
([core-task-detection.md](core-task-detection.md#experimentando)).

| Opção | Padrão | Significado |
|---|---|---|
| `<meeting>` | — | Uma reunião gravada: a pasta dela, ou o ID dela na pasta de gravações (`20261209-090057-ms-teams`). |
| `--speed <N>` | 1 | Quantas vezes mais rápido que o tempo real; precisa ser maior que 0 e no máximo 20. |
| `--minutes <N>` | tudo | Só os primeiros N minutos (aí a transcrição final não é lida). |
| `--out <FOLDER>` | `%TEMP%\earshot-replay\<id>-HHmmss` | Onde a reprodução é gravada. |
| `--provider <ID>` | `TaskDetection.Provider` | `summaries`, `local`, `anthropic`, `openai` ou `google`, nesta execução. |
| `--model <ID>` | o configurado | Vai para `TaskDetection.AnthropicModel`, `OpenAIModel` ou `GoogleModel` daquele provedor, senão para `Details.Model` (o modelo local). |
| `--sensitivity <LEVEL>` | `TaskDetection.Sensitivity` | `strict`, `normal` ou `broad`. |

Depois das sobrescritas, as opções passam por `ConfigValidator.Validate`; qualquer erro, uma reunião desconhecida
("No recorded meeting at ...") ou uma `InvalidOperationException`/`IOException` da reprodução imprime `✗` e sai com
1. No fim, imprime uma tabela (dita em, achada depois de, tarefa, pedida por, projeto, perguntas), uma linha de
resumo (tarefas, consultas ao modelo e o tempo médio delas, passadas ao vivo e o tempo médio do Whisper, quanto
tempo depois de ditas as tarefas foram achadas) e grava `replay.json` (configurações usadas, passadas, tarefas) na
pasta de saída.

## SearchSettings e SearchCommand

| Opção | Padrão | Significado |
|---|---|---|
| `<query>` (string[]) | — | Palavras ou frases entre aspas; todas precisam aparecer (maiúsculas e acentos ignorados). |
| `--since <WHEN>`, `--until <WHEN>` | — | `2026-12-01`, `today`, `yesterday`, `7d`, `2w`, `3m`. |
| `--app <APP>` | — | O app ou o título da reunião contém isto. |
| `-n, --limit <N>` | 10 | Máximo de reuniões. |
| `--lines <N>` | 3 | Linhas encontradas por reunião. |

**Reconstruindo a consulta.** O shell já removeu as aspas, então `"nota fiscal"` chega como um elemento com um
espaço. O comando põe as aspas de volta em torno desses elementos antes de entregar uma única string a
`TranscriptLibrary.Search`, para que a frase continue sendo uma frase:

```csharp
var query = string.Join(' ', settings.Query.Select(q => q.Contains(' ', StringComparison.Ordinal) ? $"\"{q}\"" : q));
```

Cada resultado imprime data, app, título, duração, o número de linhas encontradas, o caminho, os detalhes da reunião
(assunto, tags...) quando existem, e as linhas com seu tempo e pessoa que fala (ou `summary`). Veja
[normalização de texto e busca](../08-concepts/text-normalization-and-search.md) e [core-output.md](core-output.md).

### Excerpt e Highlight

`Excerpt(text, terms, width = 160)` mantém uns 160 caracteres em volta da primeira ocorrência: encontra a primeira
ocorrência de qualquer termo no texto **normalizado** (minúsculas, sem acentos), começa um terço da largura antes
dela e acrescenta `…` nas pontas cortadas.

`Highlight(text, terms)` é o interessante: ele precisa **escapar** o texto para o markup *e* colorir as ocorrências,
e a comparação ignora acentos enquanto a exibição os mantém.

```csharp
var plain = new StringBuilder(text.Length);
foreach (var c in text)
{
    var n = TranscriptLibrary.Normalize(c.ToString());
    plain.Append(n.Length == 1 ? n[0] : '\0');
}
```

1. Normaliza **letra por letra**, para que a string dobrada tenha exatamente o mesmo comprimento que a original e um
   índice numa seja um índice na outra (`é` → `e`; um caractere que se normaliza em nada vira `\0`).
2. Marca toda posição coberta por um termo (`bool[] marked`).
3. Percorre o texto em sequências de caracteres igualmente marcados, escapa cada sequência com `Markup.Escape` e
   envolve as sequências marcadas em `[yellow]...[/]`.

Escapar por sequência, e não a linha inteira, importa: escapar primeiro e depois inserir `[yellow]` deslocaria os
índices (`[` vira `[[`).

## McpCommand

`earshot mcp` é um servidor [Model Context Protocol](../08-concepts/json-rpc-and-mcp.md) para agentes de IA. Ele tem
dois comportamentos, escolhidos por `Console.IsInputRedirected`:

- **Iniciado por uma pessoa** (o stdin é o teclado): imprime como conectar um agente: `earshot connect claude` e
  `earshot connect codex`, e para Cursor, VS Code e outros o trecho JSON com o caminho real do executável, escapado
  para JSON por `JsonSerializer.Serialize(exe)`, que duplica as barras invertidas.
- **Iniciado por um agente** (o stdin é um pipe): roda `McpServer.RunAsync(input, output, token)` sobre
  stdin/stdout com UTF-8 sem BOM e `NewLine = "\n"`. O comentário diz: *stdout carries the protocol only: nothing
  else may be written to it.* A pasta de transcrições é lida por meio de uma lambda (`() => store.Load()...`), então
  uma configuração alterada vale sem reiniciar o servidor. O mesmo vale para
  `tasksEnabled: () => store.Load().TaskDetection.Enabled`: as ferramentas de tarefas (`live_transcript`,
  `list_tasks`, `get_task`) só são oferecidas enquanto a detecção de tarefas está ligada. Veja
  [core-output.md](core-output.md) e [core-task-detection.md](core-task-detection.md).

## VoicesListCommand, VoicesAddSettings, VoicesAddCommand, VoicesRemoveSettings, VoicesRemoveCommand

| Classe | Comportamento |
|---|---|
| `VoicesListCommand` | Cada voz conhecida com seu número de amostras e a data em que foi adicionada; onde a biblioteca fica guardada ("on this computer only"). |
| `VoicesAddSettings` | `<name>`, depois **ou** `--transcript <FILE> --speaker <LABEL>` **ou** `--audio <FILE>`. `Validate()` usa um padrão de tupla: `({ }, { }, null) or (null, null, { })` é válido; qualquer outra combinação recebe "Use --transcript with --speaker, or --audio." |
| `VoicesAddCommand` | Precisa dos modelos de diarização; chama `VoiceTeacher.FromAudio` ou `FromTranscript`; imprime quanta fala foi usada, avisa quando há pouca fala e quando há vozes próximas de outra já conhecida (`SimilarVoices`, com a pontuação de cosseno). Veja [core-diarization.md](core-diarization.md) e [embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md). |
| `VoicesRemoveSettings` / `VoicesRemoveCommand` | Remove pelo nome e salva; um nome desconhecido é uma linha `Info`, mas com saída 1. |

## VocabularyTermsSettings, VocabularyListCommand, VocabularyAddCommand, VocabularyRemoveCommand, VocabularyReport

`<TERMS>` é um `string[]`: ponha entre aspas os termos com espaços; vírgulas também separam. Adicionar e remover
passam por `VocabularyList.Parse/Add/Remove` (Core) e salvam o `config.json`; o gravador em execução pega a mudança
ao vivo por meio do `ConfigReloader` ("Applies from the next meeting").

`VocabularyReport.Print` mede o prompt que o Whisper realmente vai receber (`WhisperTranscriber.BuildPrompt`) contra
`VocabularyList.PromptBudgetCharacters` e avisa quando ele está longo demais: o Whisper lê só o **final** do prompt,
então os primeiros termos seriam ignorados. Veja [core-transcription.md](core-transcription.md).

## GpuStatusCommand, GpuInstallSettings, GpuInstallCommand, GpuRemoveCommand

| Classe | Comportamento |
|---|---|
| `GpuStatusCommand` | Tabela: driver NVIDIA encontrado, runtime CUDA instalado (e onde) ou o tamanho do download, a ordem de `Model.Runtimes`, a escolha de GPU (`Model.UseGpu`, `Model.GpuDevice`) e **o que foi usado por último**, lido da linha de log mais nova que `ModelLoadLog.IsLoadLine` reconhece. Sugere `gpu install` quando há uma GPU NVIDIA sem CUDA. |
| `GpuInstallSettings` | `--force`: baixar de novo. |
| `GpuInstallCommand` | Sem driver NVIDIA → saída 1. Baixa os pacotes CUDA com uma barra de progresso por pacote (um `ProgressTask` por pacote, máximo = o tamanho dele), depois move `Cuda` para a frente de `Model.Runtimes` e salva. Manda reiniciar um Earshot em execução. |
| `GpuRemoveCommand` | Precisa do Earshot fechado (as DLLs podem estar carregadas), apaga a pasta do runtime. |

Veja [runtimes de GPU](../08-concepts/gpu-runtimes-cuda-vulkan.md) e [core-transcription.md](core-transcription.md).

## DetailsModelsCommand, DetailsDownloadSettings, DetailsDownloadCommand, DetailsRunSettings, DetailsRunCommand, DetailsKeySettings, DetailsKeyCommand

Os "detalhes" são o assunto, as tags, as pessoas e o resumo de uma reunião, escritos por um modelo de linguagem
local (llama.cpp) ou pela API de um provedor de IA. Estes comandos são o lado de terminal de
[core-details.md](core-details.md).

| Classe | Comportamento |
|---|---|
| `DetailsModelsCommand` | Duas tabelas: os modelos locais (tamanho, em uso, baixado) e os modelos dos provedores (dica da chave como `key …x9F2` ou `no key`, `in use` / `chosen`, `most capable` / `cheapest`, custo por hora de reunião). `ModelState` é `internal static` e monta essa terceira coluna. Um ID de modelo escolhido que não está no catálogo ganha uma linha própria ("see the provider's prices"). |
| `DetailsDownloadSettings` | `[model]`: o nome de um modelo local (padrão: `Details.Model`). |
| `DetailsDownloadCommand` | Valida o nome (`UnknownModel` monta "Unknown language model 'x'. Valid: ..."), baixa o que falta (llama.cpp e/ou o modelo, com SHA-256 conferido) com uma barra por arquivo, e salva o modelo escolhido **recarregando** o arquivo antes (`store.Load()` de novo), para que só mude `Details.Model`. |
| `DetailsRunSettings` | `[transcripts]`, `--since`, `--force`, `--provider`, `--model`, `--cpu`. |
| `DetailsRunCommand` | `ApplyOverrides` (só nesta execução), confere que o modelo local está baixado ou que o provedor pode ser usado (`DetailsGenerator.Problem`), seleciona as transcrições (`SelectTranscripts`: as nomeadas, cada uma precisa ser uma transcrição do Earshot; senão, as que não têm detalhes desde `--since`), diz se cada transcrição será **enviada a um provedor**, depois `DetailsGenerator.DescribeAllAsync` com um callback que imprime `3/12 <file> (41s)` e os detalhes. Saída 1 se alguma falhou ou com Ctrl+C. |
| `DetailsKeySettings` | `[provider]`, `--remove`, `--test`; `Validate` recusa as duas flags juntas. |
| `DetailsKeyCommand` | Lista, testa ou remove chaves de API no Gerenciador de Credenciais do Windows. **As chaves nunca são digitadas aqui**: elas são adicionadas no app, para ficarem fora do histórico do shell (comentário da classe). `--test` envia uma requisição de uma palavra por chave salva; sem chave, nada é enviado. `Win32Exception` do Gerenciador de Credenciais → saída 1. Veja [gerenciador de credenciais](../08-concepts/credential-manager.md). |

## ConnectSettings e ConnectCommand

`earshot connect <AGENT> [--remove]` deixa o Claude e o Codex pesquisarem e lerem as reuniões quando o usuário pede, sem
colar nada num terminal. `AGENT` é `claude`, `codex` ou `all`; o `Validate()` recusa qualquer outra coisa. O comando
passa o caminho do `earshot.exe` instalado para o `AgentConnector`, imprime uma linha por lugar alterado e instala
também a skill para aquele agente. A configuração inicial do app e os botões *Conectar* dele o executam, e o
desinstalador roda `connect all --remove` e `skill remove`. Veja [agent-skill.md](agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect).

## SkillInstallSettings, SkillTarget, SkillTargets, SkillInstallCommand

Tratado em profundidade em [agent-skill.md](agent-skill.md#como-ela-é-instalada). Em resumo: `--agent` (validado por
`SkillTargets.TryParse`), `--project [FOLDER]` (um `FlagValue<string>`: a flag pode vir com ou sem valor) e
`--print`; o comando lê o SKILL.md embutido no `earshot.exe` e o grava em cada pasta de destino.

## E se...?

| Situação | O que acontece |
|---|---|
| Um erro de digitação numa opção (`--dryrun`) | `CommandParseException` → `✗ Unknown option 'dryrun'...`, saída 1, nada roda. |
| O `config.json` tem JSON quebrado | `ConfigStore.Load` lança `InvalidOperationException("Invalid configuration file ...")`. Os comandos que usam `Ui.LoadValidConfig` a imprimem e saem com 1; alguns que chamam `Load()` diretamente (`status`, `models list/download`, `update`) deixam o tratador global imprimi-la (e registrá-la no log como não tratada). |
| O `config.json` é JSON válido, mas um valor está errado | `ConfigValidator` lista todos os problemas; o comando os imprime sob "Invalid configuration (path):" e sai com 1. O gravador não inicia. |
| `earshot` enquanto o gravador roda e um dashboard está aberto | O processo novo pede à janela aberta que venha para a frente e sai com 0. |
| `earshot` enquanto o app do Earshot está aberto | O mesmo: o app vem para a frente. |
| O app do Earshot abre enquanto um dashboard está aberto | O dashboard cede o lugar ("Earshot is open in its app window...") e sai com 0. |
| `earshot run --foreground` enquanto o gravador do ícone perto do relógio roda | `TryAcquire` falha: "Earshot is already running.", saída 1. |
| A janela de console do `run --foreground` é fechada | `ConsoleWindow.OnClose` cancela e bloqueia por até 4 s enquanto a gravação é finalizada. |
| Ctrl+C duas vezes no `record` | O primeiro: para a gravação e segue para a transcrição. O segundo (durante a transcrição): para a transcrição, áudio mantido. Um terceiro toque, sem nenhum escopo sobrando: o processo termina. |
| Ctrl+C durante `recordings export` ou `update` | Não há escopo de Ctrl+C ali; vale o padrão do .NET e o processo termina na hora. |
| O gravador é morto | O `status.json` fica, mas fica desatualizado depois de 5 s; o dashboard mostra "not running"; o Windows libera o mutex; as gravações são recuperadas no próximo início (`RecoverUnfinished`, [core-pipeline.md](core-pipeline.md)). |
| Uma atualização é encontrada durante a gravação | Baixada na hora, instalada só quando o engine está ocioso, por meio de uma parada normal e um reinício. |
| A detecção de tarefas é ligada no app enquanto o gravador roda | `ConfigReloader` aplica; `UpdateTaskHotkey` registra o atalho de tarefa; o detector acompanha a próxima passada ao vivo. Sem reiniciar. |
| Outro app já é dono do atalho de tarefa | `GlobalHotkey` registra um aviso no log e mostra "Shortcut unavailable" (com ícone perto do relógio); a detecção continua, só falta o atalho. |
| O atalho de tarefa é pressionado sem reunião acompanhada | Balão de aviso "Task not marked"; nada é gravado. |

## Configurações que afetam este módulo

| Chave | Padrão | Usada por |
|---|---|---|
| `Transcription.Enabled` | true | `run`, `record` (pulam as verificações de modelo quando desligada). |
| `Updates.AutoCheck`, `Updates.AutoInstall`, `Updates.CheckIntervalHours`, `Updates.Repository`, `Updates.IncludePrereleases` | veja [core-configuration.md](core-configuration.md) | `UpdateLoopAsync`, `update`. Só valem após reiniciar. |
| `Retention.*` | 30 dias; uma instalação nova mantém as transcrições e apaga só o áudio | `RetentionLoopAsync` (lida a cada hora), `cleanup`, `status`. |
| `TaskDetection.KeepDays` | 30 | `RetentionLoopAsync`, `cleanup`: listas de tarefas mais antigas que isso, depois que a reunião terminou. |
| `TaskDetection.Enabled`, `TaskDetection.Hotkey` | false, `Shift+Win+K` | O atalho de tarefa do `run`, registrado ou trocado ao vivo. `tasks replay` liga a detecção só na própria execução. |
| `TaskDetection.Notify` | `each` | Balões de tarefa: `each`, `quiet` (só a contagem quando a reunião termina) ou `off`. Lida ao vivo. |
| `TaskDetection.Provider`, `Sensitivity`, os IDs de modelo | veja [core-configuration.md](core-configuration.md) | Sobrescritos numa execução por `tasks replay --provider/--sensitivity/--model`. |
| `Output.Notifications` | veja core-configuration | Balões do ícone perto do relógio, lida ao vivo por meio de uma lambda. |
| `Screenshots.*` | ligado, `Shift+Win+X` | `run`, `record`. Só valem após reiniciar. |
| `Output.TranscriptsDir`, `Output.AudioDir` | veja core-configuration | Quase todos os comandos; `Output.AudioDir` só vale após reiniciar para um gravador em execução. |
| `EARSHOT_HOME` (ambiente) | não definida | Move todos os dados e acrescenta um sufixo aos nomes dos objetos do kernel, para que um teste ou uma cópia portátil rode ao lado da instalada. Veja [variáveis de ambiente](../08-concepts/environment-variables.md). |
| `EARSHOT_CONFIG` (ambiente) | não definida | Aponta para um `config.json` específico. |
| `EARSHOT_REPLAY`, `EARSHOT_REPLAY_SPEED`, `EARSHOT_REPLAY_MINUTES` (ambiente) | não definidas | Só com `EARSHOT_HOME`: o `run` grava uma reunião gravada tocada de novo em vez de uma chamada real. |
| `EARSHOT_BACKGROUND`, `EARSHOT_DASHBOARD_HANDOVER` (ambiente) | definidas pelo próprio Earshot | Papéis dos processos, veja acima. |

## Testes

| Teste (classe.método) | O que prova |
|---|---|
| `CommandTests.Status_shows_the_settings_the_meetings_not_transcribed_and_the_latest_transcripts` | `status` mostra a retenção, um modelo que falta, uma sessão que falhou com seu erro e a dica de retry, e as transcrições recentes. |
| `CommandTests.Status_without_pending_meetings_or_transcripts_shows_only_the_settings` | Blocos vazios não são impressos; "(defaults, not saved yet)". |
| `CommandTests.Exporting_recordings_needs_known_audio` (theory) | `recordings export --audio "Me, nope"` e `" , "` → saída 1 com a lista de tipos. |
| `CommandTests.Startup_status_reads_its_own_registry_value` | `startup status` lê o valor nomeado por `EARSHOT_STARTUP_NAME`, não o real. |
| `CommandTests.Models_list_marks_the_downloaded_and_the_configured_model` | A tabela marca `downloaded (active)` e `-`. |
| `CommandTests.Wrong_input_is_reported_like_every_other_error` | Erros de validação e de arquivo inexistente começam com `✗`, saída 1, sem `Error:`. |
| `CommandTests.A_mistyped_option_stops_the_command_instead_of_being_ignored` | `cleanup --dryrun` não apaga nada; `search` com várias palavras continua funcionando. |
| `CommandTests.Control_commands_without_earshot_running_say_so_and_succeed` | `skip --yes` e `stop` sem gravador: "Earshot is not running.", saída 0. |
| `CommandTests.Details_key_lists_tests_and_removes_keys_one_mode_at_a_time` | Listagem de `details key`, `--test` sem chave não envia nada, `--remove` precisa de um provedor, `--test --remove` recusado, provedor desconhecido. |
| `CommandTests.Details_models_marks_the_model_in_use_and_the_ones_only_chosen` | `in use` vs `chosen`. |
| `CommandTests.Details_run_says_what_is_wrong_before_writing_anything` | Provedor/modelo desconhecido, ID de modelo inválido, modelo local não baixado. |
| `CommandTests.Models_move_moves_the_files_and_saves_the_new_folder` | Arquivos movidos, configuração salva como digitada. |
| `CommandTests.Moving_folders_waits_for_earshot_to_be_closed` | Com o mutex `Run` em posse de alguém, `models move`, `recordings move` e `gpu remove` recusam, cada um com seu motivo; configurações inalteradas. |
| `CommandTests.Recordings_move_moves_the_meetings_and_saves_the_new_folder` | Uma pasta de sessão é movida e a configuração salva. |
| `CommandTests.Recordings_export_saves_the_audio_next_to_the_transcript_and_links_it` | Tipo desconhecido recusado; `Meeting, me` como WAV grava `.wav` e `.me.wav` e cria os links; uma segunda execução não faz nada. |
| `ConfigWizardTests.Asks_each_question_in_order_and_saves_the_answers` | As 13 perguntas em ordem (teclas empurradas num `TestConsole`), uma resposta recusada perguntada de novo, toda resposta salva. |
| `ConfigWizardTests.The_models_already_downloaded_are_marked_in_the_list` | `[downloaded]` mostrado literalmente. |
| `ConfigWizardTests.Models_move_to_the_new_folder_only_once_the_answers_are_valid` | Respostas inválidas não movem nada; válidas movem os modelos. |
| `RunCommandTests.The_status_is_redrawn_after_each_wait_until_done_and_once_more_at_the_end` | `ShowLiveAsync`: primeiro quadro antes do loop, uma leitura por volta, último quadro com `showLast`. |
| `RunCommandTests.Leaving_on_a_status_does_not_show_it_nor_read_another` | `leave` para sem desenhar aquele snapshot. |
| `RunCommandTests.Nothing_but_the_first_frame_when_already_done` | Só uma leitura. |
| `RetentionTextTests` | O que o `status` diz sobre a retenção em quatro configurações. |
| `ConnectTests.*` | Veja [agent-skill.md](agent-skill.md#testes). |
| `SkillInstallTests.*` | Veja [agent-skill.md](agent-skill.md#testes). |

O [`CliRunner`](../../../../tests/Earshot.Tests/Support/CliRunner.cs) roda o `earshot.exe` **real** compilado ao lado
dos testes, com `EARSHOT_HOME` = uma pasta temporária (configurações, dados **e nomes de objetos do kernel**
próprios, para que o Earshot em execução do usuário nunca seja tocado), `EARSHOT_STARTUP_NAME` = um nome aleatório,
`EARSHOT_LANG=en`, `NO_COLOR=1` e `COLUMNS=240`; o stdin é redirecionado e fechado (então `Ui.Interactive` é false),
e os códigos de escape ANSI são removidos da saída capturada. Já os testes do assistente trocam o
`AnsiConsole.Console` por um `TestConsole`, e é por isso que pertencem à coleção não paralela "Static console".

## Autoavaliação

1. Por que `earshot run --background` inicia um segundo processo em vez de virar o gravador diretamente?
   <details><summary>Resposta</summary>O <code>earshot.exe</code> é um programa de console, então, quando a chave Run o inicia no logon, o Windows abre uma janela de console. O primeiro processo inicia uma cópia com <code>CREATE_NO_WINDOW</code> e <code>EARSHOT_BACKGROUND=1</code> e então sai, para que a janela dele suma; a cópia vira o gravador do ícone perto do relógio.</details>
2. O que `config.UseStrictParsing()` corrigiu, e por que era perigoso antes?
   <details><summary>Resposta</summary>Sem ele, o Spectre põe as opções desconhecidas em <code>Remaining</code> e roda o comando mesmo assim. <code>earshot cleanup --dryrun</code> (erro de digitação) rodava uma limpeza de verdade e apagava arquivos. Agora falha com "Unknown option" e saída 1.</details>
3. Quais exceções *não* são gravadas no log pelo tratador de exceções, e por quê?
   <details><summary>Resposta</summary><code>CommandParseException</code> e <code>CommandRuntimeException</code> (erros de interpretação e de <code>Validate()</code>): são entradas erradas que cabe ao usuário corrigir, não falhas do Earshot. Elas ainda são mostradas com "✗".</details>
4. Por que o `RecordCommand` chama `cts.Dispose()` explicitamente depois da gravação?
   <details><summary>Resposta</summary>O Ctrl+C vai para todo escopo aberto e ainda não cancelado. Descartar o escopo da gravação o remove, para que o próximo Ctrl+C chegue ao escopo da transcrição e pare a transcrição (mantendo o áudio) em vez de ser engolido.</details>
5. Como o dashboard sabe o que o gravador está fazendo, e como ele sabe que o gravador morreu?
   <details><summary>Resposta</summary>Ele lê o <code>status.json</code>, gravado de forma atômica a cada segundo pelo gravador. Numa parada normal o gravador o apaga; se o gravador morreu, o <code>UpdatedAt</code> do snapshot fica mais velho que 5 s (<code>IsStale</code>) e o dashboard mostra "Earshot is not running."</details>
6. Onde uma atualização é de fato instalada quando o gravador encontra uma, e por que ali?
   <details><summary>Resposta</summary>No <code>Program.cs</code>, depois que <code>app.RunAsync</code> retornou. O loop de atualização só define <code>RestartRequest.Pending</code> e cancela o gravador quando ele está ocioso, para que o desligamento normal finalize a gravação; a troca acontece sem nenhum arquivo aberto, e então o mesmo comando é reiniciado (oculto, no caso do gravador em segundo plano).</details>
7. Qual é a regra de código de saída para comandos de controle como `stop` e `skip`?
   <details><summary>Resposta</summary>0 quando o que foi pedido agora é verdade, mesmo que nada precisasse ser feito (nada está sendo gravado quando o Earshot não está rodando); 1 quando não é verdade (ainda finalizando) ou a entrada estava errada (por exemplo <code>skip</code> sem <code>--yes</code> e sem console).</details>
8. Por que `SearchCommand.Highlight` normaliza o texto caractere por caractere?
   <details><summary>Resposta</summary>Para manter o texto dobrado com o mesmo comprimento que o original, de modo que as posições das ocorrências encontradas no texto sem acentos sejam posições válidas no texto exibido; depois cada sequência é escapada separadamente, para que as tags de markup nunca desloquem os índices.</details>
