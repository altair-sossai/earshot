# Variáveis de ambiente

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** variáveis de ambiente são valores de texto com nome (`NAME=value`) que todo processo carrega; um
> processo filho recebe uma cópia das do pai quando começa, o que as torna um jeito simples de configurar um
> programa de fora e de passar pequenas informações a um programa que você inicia.

## O problema que resolve

Algumas configurações não podem ficar no arquivo de configuração porque decidem **qual** arquivo de configuração
usar, ou porque precisam valer antes de qualquer arquivo ser lido. Algumas informações precisam viajar de um
processo para outro no momento em que ele começa, sem um arquivo, um pipe ou um argumento de linha de comando que o
usuário possa ver. E alguns caminhos precisam ser escritos de um jeito que funcione para qualquer usuário
(`%USERPROFILE%\Documents`), em vez do caminho absoluto de uma máquina específica.

As variáveis de ambiente resolvem as três coisas:

1. **Configuração por fora.** `EARSHOT_HOME=D:\sandbox` muda de lugar todos os dados do Earshot, inclusive o
   arquivo de configuração; `EARSHOT_LOG_LEVEL=Debug` deixa o logger detalhado antes de qualquer coisa ir para o
   log.
2. **Mensagens de pai para filho.** O gravador diz à sua cópia invisível "você é o gravador em segundo plano"
   (`EARSHOT_BACKGROUND=1`); depois de uma reunião, ele passa ao script de um usuário o caminho da transcrição
   (`EARSHOT_TRANSCRIPT`).
3. **Caminhos portáveis.** `%LOCALAPPDATA%\Earshot\recordings` significa a pasta certa para quem quer que o rode.

## Analogia

> 💡 **Analogia.** Uma mochila de bilhetes com etiqueta que cada processo carrega. Quando um processo inicia outro,
> o filho recebe uma fotocópia da mochila do pai, e o pai pode acrescentar ou tirar bilhetes da cópia antes de
> entregá-la. O filho pode mudar os próprios bilhetes, mas isso nunca muda a mochila do pai, nem as mochilas dos
> filhos já iniciados.
>
> Onde a analogia falha: o Windows também guarda mochilas "matrizes" no registro (para o usuário e para a máquina),
> que os novos programas de nível mais alto (iniciados pelo Explorador de Arquivos) recebem. Mudar uma variável num
> terminal muda só a mochila desse terminal, não a cópia matriz.

## Como funciona

### De onde vêm as variáveis de um processo

```mermaid
flowchart TB
    M["Variáveis da máquina<br/>HKLM\\...\\Session Manager\\Environment"] --> X
    U["Variáveis do usuário<br/>HKCU\\Environment"] --> X
    X["Ambiente do Explorer (no logon)"] --> T["Terminal (PowerShell)"]
    X --> R["Chave Run no logon:<br/>earshot.exe run --background"]
    T -->|"$env:EARSHOT_HOME = ...<br/>(só neste terminal)"| C["earshot.exe iniciado pelo terminal"]
    R --> B["gravador oculto<br/>+ EARSHOT_BACKGROUND=1"]
    C --> B2["gravador oculto<br/>(herda EARSHOT_HOME)"]
```

- O Windows monta o ambiente de cada usuário a partir das variáveis da máquina e do usuário guardadas no registro.
- O `Explorer.exe` recebe esse ambiente no logon, e tudo o que ele inicia (menu Iniciar, a chave Run, atalhos da
  área de trabalho) o herda.
- Um terminal pode mudar a sua própria cópia: no PowerShell, `$env:NAME = 'value'`; no `cmd.exe`,
  `set NAME=value`. Os programas iniciados **a partir desse terminal** a herdam; nada mais herda.
- `setx NAME value` (ou *Configurações → Sistema → Sobre → Configurações avançadas do sistema → Variáveis de
  Ambiente*) grava a cópia do usuário no registro. Só os programas iniciados **depois** pelo Explorador de Arquivos
  a veem; terminais já abertos, não.

### Herança no .NET

`ProcessStartInfo.Environment` começa como uma cópia das variáveis do processo atual. Acrescentar ou remover
entradas muda só o que o filho recebe:

```csharp
var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
info.Environment["EARSHOT_BACKGROUND"] = "1";   // the child gets it; we do not
Process.Start(info);
```

`Environment.SetEnvironmentVariable("NAME", "1")` muda a cópia **deste** processo; os filhos iniciados depois a
herdam. Os nomes de variáveis de ambiente no Windows não diferenciam maiúsculas de minúsculas (`Path` e `PATH` são a
mesma).

### Expansão de `%NAME%`

Textos do Windows muitas vezes contêm referências `%NAME%`. `Environment.ExpandEnvironmentVariables(text)` troca
cada uma pelo seu valor; uma variável desconhecida fica como está (`%NOPE%` continua `%NOPE%`). O Earshot guarda o
texto *não expandido* no `config.json` e só o expande quando precisa da pasta real, para que o mesmo arquivo funcione
em qualquer máquina e para qualquer usuário.

| Variável | Valor típico |
|---|---|
| `%USERPROFILE%` | `C:\Users\<name>` |
| `%APPDATA%` | `C:\Users\<name>\AppData\Roaming` (acompanha o usuário em perfis móveis) |
| `%LOCALAPPDATA%` | `C:\Users\<name>\AppData\Local` (só nesta máquina) |
| `%TEMP%` | `C:\Users\<name>\AppData\Local\Temp` |

## Onde aparece no Earshot

### Variáveis que um usuário (ou quem desenvolve) define

| Variável | Lida por | Efeito | Link |
|---|---|---|---|
| `EARSHOT_HOME` | `EarshotPaths` | Todos os dados numa pasta só: `config.json`, logs, modelos, gravações, `transcripts`; e mais um sufixo por pasta nos nomes de objetos do kernel, no prefixo do cofre e na entrada de inicialização, para que a cópia rode ao lado da instalada. O `earshot connect` então escreve numa pasta de usuário de mentira, `<home>\profile`, nunca nas configurações de verdade do Claude e do Codex. O passo *Launch* do instalador e a opção *apagar dados* do desinstalador também a leem. | [Configuração](../03-modules/core-configuration.md#earshotpaths), [Platform](../03-modules/core-platform.md) |
| `EARSHOT_CONFIG` | `EarshotPaths.ConfigFile` | Só o caminho do arquivo de configuração; as outras pastas não mudam de lugar | [Configuração](../03-modules/core-configuration.md#earshotpaths) |
| `EARSHOT_LOG_LEVEL` | `Log.MinimumLevel` | `Debug`, `Info` (padrão), `Warning`, `Error`, em maiúsculas ou minúsculas | [Auxiliares compartilhados](../03-modules/core-shared.md#log) |
| `EARSHOT_LANG` | o `Loc` do app | `en`, `pt` ou `es`: força o idioma do app (testes) | [Shell e serviços do app](../03-modules/app-shell-and-services.md) |
| `EARSHOT_CLI` | `Executables.FindCli` | Aponta o app para um `earshot.exe` específico (builds de desenvolvimento, testes) | [Platform](../03-modules/core-platform.md#executables) |
| `EARSHOT_STARTUP_NAME` | `StartupRegistration` | Renomeia o valor Run no HKCU (testes) | [Platform](../03-modules/core-platform.md#startupregistration) |
| `EARSHOT_REPLAY` | `ReplayRecording.FromEnvironment` (a partir do `RunCommand`) | A pasta de uma reunião gravada (com o seu `session.json`) toca de novo como se fosse a reunião sendo gravada: um app falso, `meeting-replay`, segura o microfone de 3 s depois do início até a reunião terminar de tocar, e o "gravador" escreve as faixas pouco a pouco (a cada 500 ms). O motor real, a transcrição ao vivo, a detecção de tarefas, a bandeja e o app rodam em cima disso. **Ignorada se `EARSHOT_HOME` também não estiver definida**, então nunca mexe na instalação real. Uma pasta sem reunião gravada lança `InvalidOperationException` ("No recorded meeting in …"). | [Detecção de tarefas](../03-modules/core-task-detection.md#experimentando) |
| `EARSHOT_REPLAY_SPEED` | idem | Quantas vezes mais rápido que o tempo real a reprodução toca: um número invariante acima de 0 e no máximo 20; qualquer outra coisa vale 1 | idem |
| `EARSHOT_REPLAY_MINUTES` | idem | Toca só os N primeiros minutos (um número inteiro acima de 0); senão, a reunião inteira (a duração da primeira faixa) | idem |
| `CODEX_HOME` (do próprio Codex) | `AgentConnector` | Onde o Codex guarda o `config.toml`, quando não é em `~\.codex`; ignorada com `EARSHOT_HOME` | [Skill para agentes](../03-modules/agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect) |

Um detalhe que vale notar em `EarshotPaths`:

```csharp
private static string? Home => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home ? home : null;
```

Uma variável **vazia** conta como não definida (`{ Length: > 0 }`), e `Home` é uma propriedade, lida toda vez, então
um teste que define a variável vê os novos caminhos na hora. Já `Log.MinimumLevel` e os nomes de objetos do kernel
em `EngineControl` são lidos uma única vez (inicializadores estáticos), então a variável precisa estar definida
antes de o processo começar.

### Variáveis que o Earshot define para os próprios filhos

| Variável | Definida por | Lida por | Significado |
|---|---|---|---|
| `EARSHOT_BACKGROUND=1` | `BackgroundMode.CreateStartInfo` (CLI), `EngineClient.Start` (app), `Program.cs` depois de uma atualização | `BackgroundMode.IsBackgroundProcess` | "Você é o gravador invisível com o ícone perto do relógio" |
| `EARSHOT_DASHBOARD_HANDOVER=1` | o painel do terminal, no próprio processo, antes de reabrir como uma versão nova | `RunCommand` | Esperar até 10 s pelo papel de janela (o painel antigo está fechando) |
| `EARSHOT_APP_HANDOVER=1`, `EARSHOT_APP_PAGE` | `App.Reopen` | `App.ClaimWindow`, `App.ShowMain` | O mesmo para a janela do app; qual página mostrar primeiro. Sem ela, o `ShowMain` pega a página que a bandeja pediu (`AppPageRequest.Take()`, um arquivo, não uma variável: veja [Platform](../03-modules/core-platform.md#apppagerequest)) |
| `LLAMA_API_KEY` | `LlamaServer` | `llama-server.exe` | A chave de uso único do servidor local de modelo de linguagem: "not on the command line, where other programs could read it" (não na linha de comando, onde outros programas poderiam lê-la) |
| `EARSHOT_SESSION_ID`, `EARSHOT_SESSION_DIR`, `EARSHOT_TRANSCRIPT`, `EARSHOT_APP`, `EARSHOT_STARTED_AT`, `EARSHOT_ENDED_AT`, `EARSHOT_DURATION_SECONDS`, `EARSHOT_TITLE`, `EARSHOT_AUDIO`, `EARSHOT_AUDIO_ME`, `EARSHOT_AUDIO_OTHERS` | `SessionHook.CreateStartInfo` | o comando `Output.OnSessionComplete` do usuário | Os dados da reunião terminada, "so paths never need quoting" (para que os caminhos nunca precisem de aspas) |

Duas decisões em `SessionHook` mostram por que as variáveis de ambiente servem para esse trabalho:

```csharp
info.Environment[SessionIdVariable] = session.Id;
info.Environment[SessionDirVariable] = session.Directory;
info.Environment[AppVariable] = session.App;
info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
// ...
info.Environment.Remove(TranscriptVariable);   // when there is no transcript
```

- Um caminho como `C:\Users\Ana Silva\Documents\Earshot\Transcripts\2026-12-02\1400-ms-teams.md` (*ilustrativo*)
  contém espaços. Colado numa linha de comando, ele precisaria de aspas cuidadosas, e uma aspa dentro do título de
  uma reunião poderia quebrar o comando ou injetar outro. Como variável, ele é só um valor: o script lê
  `$env:EARSHOT_TRANSCRIPT` e o recebe intacto.
- `Remove(TranscriptVariable)` quando não há transcrição: o filho herda o ambiente do pai, então, se o próprio
  Earshot tivesse sido iniciado com uma variável `EARSHOT_TRANSCRIPT`, o script receberia um valor velho. "Não
  definida" precisa significar de verdade não definida.

> ⚠️ **Atenção.** Variáveis de ambiente **não são secretas** para o mesmo usuário: qualquer processo desse usuário
> pode ler o bloco de ambiente de outro com a API certa. Ainda assim, `LLAMA_API_KEY` é muito melhor do que um
> argumento de linha de comando (que aparece na coluna "Linha de comando" do Gerenciador de Tarefas e nas listagens
> de processos), e a chave é aleatória e vale só para uma execução de um servidor que escuta apenas em `127.0.0.1`.
> Segredos de verdade e de longo prazo (chaves de API dos provedores de IA) vão para o
> [Gerenciador de Credenciais](credential-manager.md), nunca para uma variável ou um arquivo.

> ⚠️ **Atenção.** Uma entrada de iniciar com o Windows no registro **não consegue** levar variáveis de ambiente.
> Uma cópia do Earshot iniciada no logon pela chave Run recebe só as variáveis do usuário e da máquina. Veja
> [Plataforma → StartupRegistration](../03-modules/core-platform.md#startupregistration).

### `%VAR%` na configuração

| Configuração | Expandida por |
|---|---|
| `Output.TranscriptsDir` | `OutputOptions.ExpandedTranscriptsDir` |
| `Output.AudioDir` | `OutputOptions.ExpandedAudioDir` |
| `Model.Directory` | `ModelCatalog.Directory` (depois `Path.GetFullPath`) |
| `Model.Path` | `ModelCatalog.ResolvePath` |

O `config.example.json` usa isso: `"TranscriptsDir": "%USERPROFILE%\\Documents\\Earshot\\Transcripts"`. O teste
`OutputFoldersTests.The_folders_expand_environment_variables` define uma `EARSHOT_TEST_ROOT` inventada e confere a
expansão, e também que a própria configuração continua guardando `%EARSHOT_TEST_ROOT%`.

### Nos testes e no build

| Variável | Onde | Para quê |
|---|---|---|
| `EARSHOT_HOME`, `EARSHOT_STARTUP_NAME`, `EARSHOT_LANG`, `NO_COLOR`, `COLUMNS` | `CliRunner` (helper de teste) | Cada teste roda o `earshot.exe` real numa pasta privada, com nome próprio para o valor Run, em inglês, sem cores e com linhas largas; ele também *remove* `EARSHOT_CONFIG` do filho |
| `EARSHOT_HOME` | `installer/build.ps1` | O teste rápido (smoke test) do instalador instala, roda e desinstala o Earshot sem tocar nos dados reais de quem desenvolve |
| `EARSHOT_TEST_ROOT`, `EARSHOT_TEST_LLM_DIR`, `EARSHOT_TEST_DRIVE`, `EARSHOT_TEST_DUMP` | testes específicos | Chaves só para testes (uma raiz inventada, uma pasta opcional com um modelo real, um segundo drive, um dump do tráfego HTTP falso) |

## 🧪 Experimente

Veja a herança: uma variável definida neste terminal chega a um processo filho, mas não a outro terminal.

```powershell
$env:EARSHOT_DEMO = 'hello from the parent'
powershell -NoProfile -Command 'Write-Output "child sees: $env:EARSHOT_DEMO"'
Remove-Item Env:EARSHOT_DEMO
```

Veja a expansão de `%VAR%` do jeito que o Earshot faz:

```powershell
[Environment]::ExpandEnvironmentVariables('%LOCALAPPDATA%\Earshot\recordings')
[Environment]::ExpandEnvironmentVariables('%NOPE%\stays')   # unknown variables are left as is
```

Rode uma cópia do Earshot que não consegue tocar nos seus dados reais (ela ganha configuração, logs, lock e sinal de
parada próprios; `earshot status` só lê):

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-try"
earshot config path      # prints ...\Temp\earshot-try\config.json
earshot status
Remove-Item Env:EARSHOT_HOME
```

Observe uma variável que vale só para o processo: rode o PowerShell com log detalhado para um único comando.

```powershell
$env:EARSHOT_HOME = "$env:TEMP\earshot-try"; $env:EARSHOT_LOG_LEVEL = 'Debug'
earshot status
Get-ChildItem "$env:TEMP\earshot-try\logs"
Remove-Item Env:EARSHOT_HOME, Env:EARSHOT_LOG_LEVEL
```

## Para ir mais fundo

- 📚 [Environment Variables (Win32, Microsoft Learn)](https://learn.microsoft.com/windows/win32/procthread/environment-variables)
  — como o Windows monta e herda os blocos de ambiente.
- 📚 [`Environment.GetEnvironmentVariable`](https://learn.microsoft.com/dotnet/api/system.environment.getenvironmentvariable),
  [`ExpandEnvironmentVariables`](https://learn.microsoft.com/dotnet/api/system.environment.expandenvironmentvariables)
  e [`ProcessStartInfo.Environment`](https://learn.microsoft.com/dotnet/api/system.diagnostics.processstartinfo.environment).
- 📚 [about_Environment_Variables (PowerShell)](https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_environment_variables).
- 📚 [`setx`](https://learn.microsoft.com/windows-server/administration/windows-commands/setx) — variáveis
  persistentes de usuário e de máquina.
- 📚 [NO_COLOR](https://no-color.org/) — a convenção que o `CliRunner` usa para desligar a saída colorida.

## Autoavaliação

1. Você roda `$env:EARSHOT_HOME = 'D:\dev'` num terminal e `earshot run` em outro. Qual pasta de dados o segundo
   usa?
   <details><summary>Resposta</summary>A padrão (<code>%APPDATA%\Earshot</code> e
   <code>%LOCALAPPDATA%\Earshot</code>). Uma variável definida num terminal só existe nos processos desse terminal e
   nos filhos deles.</details>
2. Por que o Earshot passa o caminho da transcrição para o `OnSessionComplete` como variável e não como argumento?
   <details><summary>Resposta</summary>Um valor numa variável não precisa de aspas: espaços ou aspas num caminho ou
   no título de uma reunião não conseguem quebrar o comando nem injetar outro. O script o lê como um valor
   simples.</details>
3. Por que o `SessionHook` *remove* `EARSHOT_TRANSCRIPT` quando não há transcrição?
   <details><summary>Resposta</summary>Um filho herda as variáveis do pai. Se o próprio Earshot tivesse essa
   variável, o script receberia um caminho velho ou errado; removê-la faz "não definida" significar "sem
   transcrição".</details>
4. Por que o `config.json` guarda `%USERPROFILE%\...` em vez do caminho expandido, e quando ele é expandido?
   <details><summary>Resposta</summary>Para que o arquivo funcione para qualquer usuário e máquina. Ele só é
   expandido quando uma pasta real é necessária, por <code>ExpandedTranscriptsDir</code>,
   <code>ExpandedAudioDir</code> e <code>ModelCatalog</code>.</details>
5. Como o gravador em segundo plano sabe que é o gravador em segundo plano?
   <details><summary>Resposta</summary>Quem o inicia (o <code>BackgroundMode</code> da CLI, o
   <code>EngineClient</code> do app ou o <code>Program.cs</code> depois de uma atualização) acrescenta
   <code>EARSHOT_BACKGROUND=1</code> ao ambiente do filho; <code>BackgroundMode.IsBackgroundProcess</code> confere
   isso.</details>
6. Por que `LLAMA_API_KEY` é passada como variável e não na linha de comando do `llama-server.exe`?
   <details><summary>Resposta</summary>As linhas de comando ficam visíveis para outros programas (Gerenciador de
   Tarefas, listagens de processos). O ambiente fica menos exposto, e a chave é aleatória, por execução, para um
   servidor que escuta só em 127.0.0.1.</details>
7. Por que `EARSHOT_REPLAY` não faz nada quando `EARSHOT_HOME` não está definida?
   <details><summary>Resposta</summary>O <code>ReplayRecording.FromEnvironment</code> confere as duas. Uma
   reprodução substitui a fonte real do microfone, o gravador e os títulos de janela; exigir uma cópia de teste
   (com pasta de dados, trava e sinais próprios) garante que uma variável esquecida nunca faça o Earshot instalado
   "gravar" uma reunião antiga.</details>
