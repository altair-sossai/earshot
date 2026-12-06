# Apps de console no Windows com Spectre.Console

[← WPF e MVVM](08-wpf-and-mvvm.md) · [Fundamentos](../README.md) · [Início](../README.md) · Próximo: [Módulos →](../03-modules/README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

O `earshot.exe` é um programa de console com cerca de 40 comandos, um painel ao vivo, barras de progresso, um
assistente de configuração interativo e um modo oculto em segundo plano. Esta página ensina as peças do zero (o que é
um programa de console no Windows, argumentos, códigos de saída, Ctrl+C), depois a biblioteca sobre a qual o Earshot
é construído, **Spectre.Console** (desenho) e **Spectre.Console.Cli** (comandos), e mostra onde cada ideia mora no
código.

> 📖 **Do zero:** [Console e terminal](../08-concepts/console-and-terminal.md), para o lado do Windows, e
> [Async/await e cancelamento](../08-concepts/async-await-and-cancellation.md), para os tokens usados em todo lugar.

## 1. Um programa de console no Windows

Um executável do Windows diz no seu cabeçalho a qual **subsistema** pertence: *console* ou *GUI*. Um projeto .NET com
`<OutputType>Exe</OutputType>` é um programa de console (`WinExe` seria GUI). O `earshot.exe` é `Exe`
([`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj)); o `earshot-app.exe` (WPF) é GUI.

O que "console" quer dizer na prática:

| Situação | O que o Windows faz |
|---|---|
| Iniciado a partir de um terminal | Ele compartilha o console do terminal: mesma janela, mesma entrada e saída. |
| Iniciado com dois cliques, pelo menu Iniciar, pela chave Run do registro | O Windows **cria um console novo** (uma janela) para ele. |
| Iniciado com `CREATE_NO_WINDOW` | Ele ganha um console sem janela: nada fica visível. |
| Saída redirecionada (`earshot status > out.txt`, um pipe, um teste) | O stdout é um arquivo ou pipe, não uma tela: sem cores, sem movimento de cursor, sem perguntas. |

Isso explica uma das escolhas de design do Earshot: no logon, `earshot run --background` abriria uma janela preta,
então ele inicia uma cópia oculta de si mesmo e sai
([BackgroundMode](../03-modules/cli-background-and-tray.md#backgroundmode)).

### Por dentro: conhost e Windows Terminal

O *console* é um objeto do Windows (buffer de entrada, buffer de tela, modos). Alguém precisa desenhá-lo:
historicamente o **conhost.exe** (a clássica janela preta); no Windows 11, muitas vezes o **Windows Terminal**, que
hospeda o console por meio de um "pseudo console". Alguns comportamentos mudam: a janela clássica tem o *QuickEdit*
(clicar para selecionar, o que pausa a saída) e `GetConsoleWindow()` é a janela visível; no Windows Terminal, a janela
do console é um substituto oculto pertencente à janela do terminal. O Earshot trata os dois casos em
[ConsoleWindow](../03-modules/cli-background-and-tray.md#consolewindow).

## 2. Argumentos, opções e códigos de saída

Um programa recebe os seus **argumentos** como um array de strings (`args`). O shell divide a linha de comando nos
espaços e remove as aspas: `earshot search deploy "nota fiscal"` dá `["search", "deploy", "nota fiscal"]`.

Convenções que a maioria das CLIs segue, e o Earshot também:

| Tipo | Exemplo | Significado |
|---|---|---|
| Comando (verbo) | `earshot models download` | O que fazer; pode ser aninhado (`models` é um *branch*, um ramo). |
| Argumento (posicional) | `transcribe meeting.m4a` | `<FILE>` obrigatório ou `[NAME]` opcional. |
| Opção com valor | `--minutes 30`, `-n 5` | Forma longa `--name`, forma curta `-x`. |
| Flag (opção sem valor) | `--dry-run`, `--yes` | Presente = true. |

Quando o programa termina, ele devolve um **código de saída**, um inteiro que quem chamou pode testar. Convenção: `0` =
sucesso, qualquer outra coisa = falha. No PowerShell ele é `$LASTEXITCODE`; no cmd, `%ERRORLEVEL%`; num script,
`earshot stop; if ($LASTEXITCODE -ne 0) { ... }`. O Earshot só usa 0 e 1, com a regra "0 quando o que foi pedido agora
vale" ([códigos de saída](../03-modules/cli-program-and-commands.md#códigos-de-saída-num-relance)).

> 🧪 **Experimente.** Com o Earshot instalado, no PowerShell, usando uma pasta de dados descartável:
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-try"; earshot cleanup --dryrun; $LASTEXITCODE   # 1: unknown option
> earshot cleanup --dry-run; $LASTEXITCODE                                                # 0
> Remove-Item Env:EARSHOT_HOME
> ```

## 3. Ctrl+C

Apertar Ctrl+C num console envia um *evento de controle* para todo processo ligado a ele. Por padrão, um programa .NET
então **termina na hora**. Isso é errado para um gravador: os cabeçalhos dos arquivos WAV nunca seriam finalizados. O
.NET permite que um programa o intercepte (um exemplo genérico, não o código do Earshot):

```csharp
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;   // keep the process alive
    cts.Cancel();      // ask the work to stop cleanly
};
```

O contrato habitual: primeiro aperto = parada educada, segundo aperto = parada à força. O Earshot o implementa com
escopos de cancelamento em [CtrlCCancellation](../03-modules/cli-background-and-tray.md#ctrlccancellation). Fechar a
janela, fazer logoff e desligar são eventos diferentes, capturados com `SetConsoleCtrlHandler`
([ConsoleWindow.OnClose](../03-modules/cli-background-and-tray.md#onclose)).

## 4. Spectre.Console: desenhando no console

O [Spectre.Console](https://spectreconsole.net) (versão `0.57.2` no
[`Directory.Packages.props`](../../../../Directory.Packages.props)) desenha uma saída rica: cores, tabelas, painéis,
árvores, barras de progresso, exibições ao vivo e perguntas (prompts). Ele detecta o que o terminal suporta (cores,
Unicode, interatividade) e se degrada quando a saída é redirecionada.

O ponto de entrada é o `AnsiConsole` estático (ou uma instância de `IAnsiConsole`, que os testes podem substituir).

### Markup e escape

O **markup** do Spectre é uma minilinguagem entre colchetes:

```csharp
AnsiConsole.MarkupLine("[red]✗[/] Could not start recording.");
AnsiConsole.MarkupLine("[bold green]large-v3[/] [grey](active)[/]");
AnsiConsole.MarkupLine("[link]C:\\Users\\me\\Documents\\Earshot\\Transcripts[/]");
```

`[estilo]` abre, `[/]` fecha. Estilos: cores (`red`, `grey`, `deepskyblue1`, `grey23`...), `bold`, `link`...

A armadilha: **qualquer texto com colchetes é interpretado como markup**. Uma reunião com o título `Sprint [beta]`, um
caminho, uma mensagem de exceção com `[0]`, ou lançariam exceção (`Could not find color or style 'beta'`) ou sairiam
estragados. O remédio é `Markup.Escape(text)`, que duplica os colchetes (`[` → `[[`, `]` → `]]`), para que sejam
impressos literalmente.

A regra no Earshot: **tudo o que vem de fora do código passa por escape** antes de entrar no markup: nomes de apps,
títulos de janela, caminhos de arquivo, mensagens de erro, descrições de modelos, resultados de busca. Exemplos:

| Onde | Código |
|---|---|
| Toda mensagem | `Ui.Error(m)` = `AnsiConsole.MarkupLine($"[red]✗[/] {Markup.Escape(m)}")` |
| Painel | `$"[red bold]● Recording[/] {Markup.Escape(status.CurrentApp ?? "")} ..."` |
| Confirmação do skip | `AnsiConsole.Confirm($"Stop recording this meeting ({Markup.Escape(meeting)}) ...")` |
| Lista de modelos do assistente | `Markup.Escape($"{m.Name,-20} ..." + " [downloaded]")`: o `[downloaded]` literal aparece como texto |
| Destaque da busca | escape de cada trecho, *depois* envolver os resultados em `[yellow]...[/]` (`SearchCommand.Highlight`) |

Quando o texto não pode ser interpretado de jeito nenhum, use `AnsiConsole.WriteLine(text)` (sem markup) ou o simples
`Console.Out.Write`: `earshot config path` e `skill install --print` fazem isso.

> ⚠️ **Atenção.** Faça o escape *antes* de inserir as suas próprias tags, nunca depois: fazer o escape de uma string que
> já contém `[yellow]` imprimiria a tag. E não faça escape de texto que já é markup.

### Renderables

Tudo o que o Spectre desenha é um `IRenderable`: `Markup`, `Text`, `Table`, `Grid`, `Panel`, `Rule`, `Rows`... Os
renderables se compõem:

```csharp
var grid = new Grid().AddColumn(new GridColumn().NoWrap().PadRight(2)).AddColumn();
grid.AddRow(new Markup("[grey]State[/]"), new Markup(state));
return new Panel(grid)
    .Header($"[bold]Earshot[/] [grey]{Markup.Escape(status.Version)} · {status.Mode}[/]")
    .Border(BoxBorder.Rounded)
    .Expand();
```

(de [`Dashboard.Overview`](../../../../src/Earshot.Cli/Infrastructure/Dashboard.cs)). `Table` tem cabeçalhos e bordas
(`TableBorder.Rounded`, `TableBorder.None`); `Grid` é uma tabela sem bordas, para listas de rótulo/valor; `Panel` põe
um renderable numa caixa; `Rows` empilha vários; `Rule` é uma linha horizontal com título (o "Earshot setup" do
assistente).

### Exibições ao vivo

`AnsiConsole.Live(renderable).StartAsync(async ctx => ...)` desenha um renderable e permite substituí-lo com
`ctx.UpdateTarget(...)`; o Spectre volta o cursor para cima e redesenha **no lugar**. Esse é o painel:

```csharp
console.Live(RenderSnapshot(read(), footer))
    .AutoClear(false)
    .Overflow(VerticalOverflow.Ellipsis)
    .StartAsync(async live =>
    {
        while (!done())
        {
            // ...
            live.UpdateTarget(RenderSnapshot(snapshot, footer));
            await wait();
        }
    });
```

(`RunCommand.ShowLiveAsync`). `AutoClear(false)` mantém o último quadro; `VerticalOverflow.Ellipsis` corta o que não
cabe, porque uma exibição ao vivo que rola não consegue voltar lá em cima para redesenhar.

### Por dentro: como funciona o "no lugar"

Os terminais entendem **sequências de escape ANSI**: bytes começando com `ESC [` (`\u001b[`) que movem o cursor
(`ESC[3A` = sobe 3 linhas), apagam (`ESC[2K` = apaga a linha) ou definem cores (`ESC[31m` = vermelho). Uma exibição ao
vivo lembra quantas linhas desenhou, sobe essa quantidade e escreve o novo quadro. Os consoles do Windows 10+ entendem
essas sequências quando o "virtual terminal processing" está ligado, o que o .NET e o Spectre ativam. Nos testes, o
`CliRunner` do Earshot as retira da saída capturada com a regex `\u001b\[[0-9;]*[A-Za-z]`, e o `RunCommandTests` cria
um console com `Ansi = AnsiSupport.Yes` e um `StringWriter`, para que os movimentos do cursor sejam escritos como
códigos em vez de mexer num console de verdade.

### Spinners de status e barras de progresso

| API | Uso no Earshot |
|---|---|
| `AnsiConsole.Status().Start("Moving models...", ctx => ...)` | Um spinner com um rótulo; `ctx.Status(...)` muda o rótulo (o `FolderMove` dá o nome de cada arquivo). |
| `AnsiConsole.Progress().Columns(...).StartAsync(async ctx => { var t = ctx.AddTask("...", maxValue: 1); t.Value = ...; })` | `Ui.TaskProgress()` (descrição, barra, %, tempo decorrido) para a transcrição; `Ui.DownloadProgress()` (acrescenta bytes baixados, velocidade, tempo restante) para os downloads. |

As tasks de progresso são atualizadas a partir de qualquer thread; o Earshot as alimenta com `InlineProgress<T>`, um
`IProgress<T>` que chama a lambda de forma síncrona (veja
[cli-program-and-commands.md](../03-modules/cli-program-and-commands.md#recordsettings-e-recordcommand)).

### Prompts

| API | Mostra | Usado em |
|---|---|---|
| `AnsiConsole.Confirm(question, default)` | `[y/n]`, Enter = padrão | `skip` (padrão **No**), perguntas de sim/não do assistente, "Download it now?" |
| `new SelectionPrompt<T>().Title(...).AddChoices(...).UseConverter(...)` | Uma lista percorrida com as setas | Assistente: idioma, modelo, modo de gatilho, microfone |
| `new TextPrompt<T>(...).DefaultValue(...).Validate(...).AllowEmpty()` | Entrada digitada, convertida para `T`, perguntada de novo até ser válida | Assistente: pastas, rótulo de falante, dias de retenção |

Os prompts precisam de um console **interativo**. O Earshot confere antes com `Ui.Interactive`
(`AnsiConsole.Profile.Capabilities.Interactive && !Console.IsInputRedirected`) e, se não for, recusa (assistente do
`config`, `skip` sem `--yes`) em vez de travar numa pergunta que ninguém pode responder.

Os testes conduzem os prompts com o `TestConsole().Interactive()` do `Spectre.Console.Testing` e teclas enfileiradas
(`PushKey(ConsoleKey.DownArrow)`, `PushTextWithEnter("7")`), atribuído a `AnsiConsole.Console`
([`ConfigWizardTests`](../../../../tests/Earshot.Tests/Cli/ConfigWizardTests.cs)).

## 5. Spectre.Console.Cli: comandos

O Spectre.Console.Cli transforma os `args` num objeto de **settings** tipado e roda uma classe de **comando**.

### Comandos e settings

```csharp
public sealed class CleanupSettings : CommandSettings
{
    [CommandOption("--dry-run")]
    [Description("Only list what would be deleted.")]
    public bool DryRun { get; init; }

    [CommandOption("--days <DAYS>")]
    [Description("Override Retention.Days for this run.")]
    public int? Days { get; init; }

    public override ValidationResult Validate() =>
        Days is < 1 ? ValidationResult.Error("--days must be at least 1.") : ValidationResult.Success();
}

public sealed class CleanupCommand : Command<CleanupSettings>
{
    public override int Execute(CommandContext context, CleanupSettings settings, CancellationToken cancellationToken)
    {
        // ...
        return 0;
    }
}
```

(de [`CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs)).

| Elemento | Significado |
|---|---|
| `[CommandOption("-m|--minutes <MINUTES>")]` | Nomes curto e longo; `<VALUE>` = valor obrigatório, `[VALUE]` = valor opcional, sem valor = flag. |
| `[CommandArgument(0, "<FILE>")]` | Argumento posicional número 0, obrigatório (`<>`) ou opcional (`[]`); uma propriedade `string[]` fica com todas as palavras restantes (`search <query>`). |
| `[Description(...)]` | Texto do `--help`. |
| Tipo da propriedade | O Spectre converte: `int`, `int?`, `bool`, enums (`--format Wav`), `string[]`, `FlagValue<string>` (`--project [FOLDER]`). Um valor errado é um erro de parse. |
| `Validate()` | Conferências entre campos depois do parse, antes do `Execute`. |
| `Command<T>` / `AsyncCommand<T>` | `Execute` devolve `int`, `ExecuteAsync` devolve `Task<int>`: o código de saída. |
| `EmptyCommandSettings` | Para comandos sem opções. |

### O app e a árvore

```csharp
var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    // ...
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    // ...
    config.AddCommand<StopCommand>("stop").WithDescription("Stop the background recorder.");
    // ...
    config.AddBranch("models", branch =>
    {
        branch.SetDescription("List or download Whisper models.");
        branch.SetDefaultCommand<ModelsListCommand>();
        // ...
    });
    // ...
});

int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
// ...
```

(encurtado de [`Program.cs`](../../../../src/Earshot.Cli/Program.cs)). O Spectre cria as classes de comando e de
settings por **reflection**; esse é um dos motivos pelos quais o build com trimming mantém o assembly do Spectre
inteiro (comentário do csproj: "the reflection they use (JSON settings, command-line binding...)"). Veja
[IL, JIT e compilação antecipada](../08-concepts/il-jit-and-ahead-of-time.md).

### Validação e erros

Três coisas podem dar errado, cada uma com o seu tipo de exceção:

```mermaid
flowchart LR
    A["args"] --> P["Parse"]
    P -- "opção desconhecida, valor ruim, argumento faltando" --> E1["CommandParseException"]
    P --> V["Settings.Validate()"]
    V -- "ValidationResult.Error" --> E2["CommandRuntimeException"]
    V --> X["Execute"]
    X -- "qualquer coisa lançada" --> E3["outra exceção"]
    E1 --> H["SetExceptionHandler"]
    E2 --> H
    E3 --> H
    H --> R["código de saída"]
```

O handler do Earshot imprime todas elas com `✗` e só registra no log o terceiro tipo
([a regra do "✗"](../03-modules/cli-program-and-commands.md#o-tratador-de-exceções-e-a-regra-do-)).

### Parse estrito

Por padrão, o Spectre não rejeita uma opção que não conhece: ele a junta em `context.Remaining` (para programas que
repassam argumentos extras). O perigo, encontrado no Earshot: `cleanup --dryrun` rodava uma limpeza de verdade.
`config.UseStrictParsing()` faz das opções desconhecidas uma `CommandParseException`
([a regra da opção desconhecida](../03-modules/cli-program-and-commands.md#a-regra-da-opção-desconhecida-usestrictparsing)).

### Tokens de cancelamento

Na versão que o Earshot usa (0.57.2), `Execute(CommandContext, TSettings, CancellationToken)` recebe um token: o que
foi passado para `app.RunAsync(args, token)`. O Spectre.Console.Cli **não** intercepta o Ctrl+C por conta própria (o
assembly dele não tem referência a `Console.CancelKeyPress`), e o Earshot chama `RunAsync(arguments)` sem token, então
os comandos recebem `CancellationToken.None` e montam o seu próprio escopo de Ctrl+C com
`Ui.CancelOnCtrlC(cancellationToken)`.

## 6. Como o Earshot estrutura a sua CLI

| Camada | Onde | Trabalho |
|---|---|---|
| Ponto de entrada | `Program.cs` | Preparação do console, limpeza pós-atualização, árvore de comandos, handler de exceções, reinício depois de atualização. |
| Comandos | `Commands/*.cs` | Interpretar as settings, chamar o Core, imprimir, devolver 0/1. Finos: sem áudio, sem Whisper, sem lógica de formato de arquivos. |
| Auxiliares de UI | `Infrastructure/Ui.cs`, `Dashboard.cs` | O vocabulário `✓ ✗ • !`, configuração válida, downloads de modelos, barras de progresso, o desenho do painel. |
| Encanamento de processos | `Infrastructure/*`, `Background/*` | Ctrl+C, eventos de fechamento, janela única, processo oculto, ícone perto do relógio. |
| Lógica | `Earshot.Core` | Todo o resto, compartilhado com o app WPF. |

Hábitos visíveis em todo comando:

1. **Carregar uma configuração válida ou parar**: `var options = Ui.LoadValidConfig(new ConfigStore()); if (options is null) return 1;`.
2. **Sobrescrever em memória, nunca no disco**, as opções por execução (`transcribe --language`, `details run --provider`).
3. **Falar com o gravador por sinal**, nunca diretamente: `EngineControl.RequestStop/RequestSkip/...`.
4. **Recusar em vez de travar**: nada de perguntas sem console; `Close Earshot first (...)` quando um gravador em
   execução atrapalharia.
5. **Um vocabulário de mensagens**: `Ui.Success/Info/Warning/Error`, sempre com escape.

## Autoavaliação

1. Qual é a diferença entre `<VALUE>` e `[VALUE]` num template de opção ou argumento do Spectre?
   <details><summary>Resposta</summary>Sinais de menor/maior: o valor é obrigatório. Colchetes: é opcional (numa opção, <code>FlagValue&lt;T&gt;</code> diz se a flag foi passada e com que valor).</details>
2. Por que é preciso aplicar `Markup.Escape` a um título de janela antes de imprimi-lo com `MarkupLine`?
   <details><summary>Resposta</summary>Um título pode conter colchetes, que o Spectre interpretaria como tags de estilo, lançando um erro ou escondendo texto. O escape os duplica para que sejam impressos literalmente.</details>
3. Que exceção um `Validate()` que falha produz, e como o Earshot a trata?
   <details><summary>Resposta</summary><code>CommandRuntimeException</code>; o handler imprime a mensagem dela com "✗", devolve 1 e não a registra no log como erro não tratado.</details>
4. O que `earshot cleanup --dryrun` faria sem o parse estrito?
   <details><summary>Resposta</summary>O Spectre poria <code>--dryrun</code> nos argumentos restantes e rodaria o <code>cleanup</code> sem dry-run, apagando arquivos de verdade.</details>
5. Como uma exibição ao vivo redesenha sem rolar?
   <details><summary>Resposta</summary>Ela escreve sequências de escape ANSI que sobem o cursor sobre as linhas que desenhou, e depois escreve o novo quadro por cima delas; o conteúdo mais alto que a janela é cortado (reticências) porque as linhas que rolaram não podem mais ser alcançadas.</details>
6. Por que o `earshot run --background` não vira simplesmente o gravador quando iniciado no logon?
   <details><summary>Resposta</summary>Um programa de console iniciado fora de um terminal ganha uma janela de console nova. Ele inicia uma cópia oculta (CREATE_NO_WINDOW, EARSHOT_BACKGROUND=1) e sai, para que nenhuma janela fique aberta.</details>

## Para ir mais fundo

- 📚 [Documentação do Spectre.Console](https://spectreconsole.net) (markup, live, prompts, Cli).
- 📚 [Consoles (Microsoft Learn)](https://learn.microsoft.com/windows/console/), incluindo
  [Sequências de terminal virtual do console](https://learn.microsoft.com/windows/console/console-virtual-terminal-sequences).
- 📚 [`Console.CancelKeyPress`](https://learn.microsoft.com/dotnet/api/system.console.cancelkeypress).
- 📚 [Códigos de saída / `Environment.ExitCode`](https://learn.microsoft.com/dotnet/api/system.environment.exitcode).
