# Testes

[← Skill para agentes](../03-modules/agent-skill.md) · [Início](../README.md) · Próximo: [Build e publicação →](../05-operations/01-build-and-publish.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Do zero:** [Testes automatizados](../08-concepts/automated-tests.md) (unitários, de integração, fakes, facts e
> theories do xUnit) e, para a parte de WPF, [Laço de mensagens e STA](../08-concepts/message-loop-and-sta.md).

Pastas: [`tests/Earshot.Tests`](../../../../tests/Earshot.Tests) e
[`tests/Earshot.App.Tests`](../../../../tests/Earshot.App.Tests)

```
tests/
├── Earshot.Tests/                       ← Core e linha de comando: 475 [Fact]/[Theory] + 2 [LocalModelFact]
│   ├── Earshot.Tests.csproj             ← referencia Earshot.Core e Earshot.Cli (para o earshot.exe ser compilado junto dos testes)
│   ├── Support/
│   │   ├── AudioFactory.cs              ← áudio sintético: tons senoidais, "palavras", silêncio, como arquivos WAV de 16 kHz
│   │   ├── CliRunner.cs                 ← roda o earshot.exe real num EARSHOT_HOME privado e lê a saída como texto
│   │   ├── EngineHarness.cs             ← inicia um RecordingEngine para um teste, espera verificações e transcrições, para o motor
│   │   ├── FakeFileServer.cs            ← um arquivo em localhost, servido como o download de um modelo: partes, quedas, pausas
│   │   ├── FakeHttpServer.cs            ← um HttpListener em localhost que registra os pedidos (provedor de IA falso)
│   │   ├── Fakes.cs                     ← fonte de microfone, gravador, transcritores, diarizador, títulos de janela e relógio falsos
│   │   ├── TempDirectory.cs             ← uma pasta temporária única, apagada no fim (compartilhada com os testes do app)
│   │   ├── TestSessions.cs              ← TestOptions (configurações numa pasta temporária) e sessões gravadas em silêncio
│   │   ├── TestSetup.cs                 ← module initializer: os logs vão para %TEMP%\earshot-tests\logs
│   │   └── TestVault.cs                 ← um cofre do Gerenciador de Credenciais com prefixo aleatório, esvaziado no fim
│   ├── Audio/ Cli/ Configuration/ Details/ Detection/ Diagnostics/ Diarization/
│   ├── Output/ Pipeline/ Platform/ Retention/ Screenshots/ TaskDetection/ Transcription/ Updates/
│   └── DurationsTests.cs
└── Earshot.App.Tests/                   ← o app WPF: 92 [Fact]/[Theory]
    ├── Earshot.App.Tests.csproj         ← UseWPF, referencia Earshot.Core e Earshot.App, faz link do TempDirectory.cs
    ├── Support/
    │   ├── Fakes.cs                     ← StoppedEngine, StartingEngine, RecordingCli (nenhum gravador é iniciado de verdade), NoDialogs (todo diálogo responde "não")
    │   └── WpfApp.cs                    ← uma Application WPF numa thread STA própria, com os estilos reais do app
    ├── TestSetup.cs                     ← module initializer: os logs vão para %TEMP%\earshot-app-tests\logs
    └── *Tests.cs                        ← conexão dos agentes, detalhes, modelos, cliente do motor, executáveis, janela da frente, localização,
                                           configurações, configuração inicial, estado, tarefas, tema, views
```

| Fora das pastas de teste | Papel nos testes |
|---|---|
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | Pacotes de teste: `xunit` 2.9.3, `xunit.runner.visualstudio` 4.0.1, `Microsoft.NET.Test.Sdk` 18.12.0, `coverlet.collector` 10.1.1, `Spectre.Console.Testing` 0.57.2 |
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml) | Roda `dotnet test Earshot.slnx -c Release` a cada push e pull request ([CI e release](../05-operations/02-ci-and-release.md)) |
| [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Roda os testes de novo antes de publicar uma release |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md) | A regra: "Tests must not need a microphone, a GPU, the network or real meetings" (os testes não podem precisar de microfone, GPU, rede ou reuniões reais) |
| [`config.example.json`](../../../../config.example.json), [`skills/analyze-meeting/SKILL.md`](../../../../skills/analyze-meeting/SKILL.md) | Arquivos do repositório que os testes leem e conferem contra o código |

---

## Para que serve

O Earshot é um programa difícil de testar do jeito óbvio. As suas entradas reais são um **microfone**, um **app de
reunião segurando esse microfone**, a **placa de som**, uma **GPU** rodando o Whisper, a **internet** (modelos,
atualizações, provedores de IA) e as **reuniões de uma pessoa real**, que são privadas. Nada disso pode estar num teste
que roda num runner do GitHub em poucos minutos, ou no notebook de um colaborador enquanto o Earshot dele está
gravando.

Então a suíte de testes segue quatro regras:

1. **Nada de microfone, GPU, rede ou reuniões reais.** O áudio é sintético (tons senoidais em arquivos WAV), o Whisper
   é substituído por fakes roteirizados, o microfone por uma lista que o teste define, os provedores de IA por um
   servidor HTTP local, o GitHub por `HttpMessageHandler`s falsos.
2. **Nunca tocar no Earshot real do usuário.** Todo teste que alcança algo compartilhado na máquina usa o seu próprio
   nome para isso: uma pasta temporária como `EARSHOT_HOME`, os seus próprios nomes de objetos do kernel, o seu
   próprio prefixo no Gerenciador de Credenciais, o seu próprio nome de entrada de iniciar com o Windows, a sua própria
   pasta de logs.
3. **Testar a coisa real onde for barato.** Os testes da linha de comando rodam o `earshot.exe` real; os testes de API
   passam pelos SDKs reais dos provedores; os testes de WPF montam cada página real com os estilos reais.
4. **Esperar condições, nunca tempo.** Os testes do motor esperam até o motor ter *verificado* N vezes, ou até
   aparecer uma transcrição, nunca `Task.Delay(2000)`. Commit `7ab7612` (05/12/2026): "engine tests wait for polls
   instead of fixed delays".

```mermaid
flowchart LR
    subgraph Real["O que o Earshot usa em produção"]
        M[Microfone / WASAPI]
        R[Uso do microfone no registro]
        W[Whisper na GPU]
        S[Diarizador sherpa-onnx]
        H[api.anthropic.com ...]
        G[GitHub Releases]
        V[Gerenciador de Credenciais: Earshot/...]
        LM[Modelo de linguagem que encontra tarefas]
        SH[Shell: links codex:// claude://]
    end
    subgraph Test["O que os testes usam no lugar"]
        FR[FakeRecorder: grava 1 s de silêncio]
        FM[FakeMicSource: Active = a lista do teste]
        ST[ScriptedTranscriber / LiveFakeTranscriber]
        SD[StubDiarizer]
        FH[FakeHttpServer em localhost]
        RH[StubHandler / RoutingHandler]
        TV[TestVault: EarshotTests.random/...]
        FMOD[FakeModel: respostas JSON roteirizadas]
        OL[OpenLink / CopyText: listas]
    end
    M -.-> FR
    R -.-> FM
    W -.-> ST
    S -.-> SD
    H -.-> FH
    G -.-> RH
    V -.-> TV
    LM -.-> FMOD
    SH -.-> OL
```

Isso funciona porque o código de produção foi escrito com **pontos de costura** (*seams*): o `RecordingEngine` recebe
um `IMicUsageSource`, um `Func<IAudioRecorder>` e um `Func<ITranscriber>`; o `UpdateService` recebe um `HttpClient`; o
`ApiDetails` recebe um `ApiConnection` (um cofre e a URL de um servidor de teste); `FrontWindow.Name` e
`DashboardWindow.Name` podem ser alterados; o `RecordingEngine.Companion` aceita qualquer `IMeetingCompanion`; o
`TaskDetector` recebe a fábrica do modelo (`ITaskModel`), a verificação de "por que ele não pode rodar" e um
`TimeProvider`; o `TasksViewModel` do app recebe `OpenLink`, `CopyText` e `IsInstalled`, então nenhum teste abre
um app de verdade nem mexe na área de transferência. Veja a página de cada módulo para as interfaces.

---

## Os dois projetos de teste

### `Earshot.Tests`

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\..\src\Earshot.Core\Earshot.Core.csproj" />
  <ProjectReference Include="..\..\src\Earshot.Cli\Earshot.Cli.csproj" />
</ItemGroup>
<ItemGroup>
  <PackageReference Include="coverlet.collector" />
  <PackageReference Include="Microsoft.NET.Test.Sdk" />
  <PackageReference Include="Spectre.Console.Testing" />
  <PackageReference Include="xunit" />
  <PackageReference Include="xunit.runner.visualstudio" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
</ItemGroup>
```

- Ele referencia o **`Earshot.Cli`**, um projeto executável. Isso dá aos testes acesso às classes `internal` da CLI
  (`InternalsVisibleTo Earshot.Tests` no projeto da CLI) **e** copia o `earshot.exe` para a saída dos testes, que o
  `CliRunner` inicia como um processo de verdade.
- O `Spectre.Console.Testing` fornece o `TestConsole`, um terminal falso que registra a saída e aceita teclas
  roteirizadas (usado pelo `ConfigWizardTests`).
- O `coverlet.collector` permite que `dotnet test --collect:"XPlat Code Coverage"` produza um relatório de cobertura. A
  cobertura não é exigida na CI.
- `<Using Include="Xunit" />`: um using global, para os arquivos de teste não repetirem `using Xunit;`.
- Ele herda tudo do [`Directory.Build.props`](../../../../Directory.Build.props): `net11.0-windows`, `win-x64`,
  nullable, **warnings como erros** (um teste com warning faz o build falhar).

### `Earshot.App.Tests`

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
  <UseWPF>true</UseWPF>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\..\src\Earshot.Core\Earshot.Core.csproj" />
  <ProjectReference Include="..\..\src\Earshot.App\Earshot.App.csproj" />
</ItemGroup>
<!-- ... same test packages, minus Spectre.Console.Testing ... -->
<ItemGroup>
  <!-- The temporary folder class of the core tests, shared rather than copied. -->
  <Compile Include="..\Earshot.Tests\Support\TempDirectory.cs" Link="Support\TempDirectory.cs" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
  <Using Include="System.IO" />
</ItemGroup>
```

- `UseWPF` porque os testes criam janelas, brushes e automation peers do WPF.
- `System.IO` é acrescentado de volta como using global (o SDK do WPF o remove; veja
  [Publicação .NET](../02-fundamentals/06-dotnet-publishing.md#8-o-app-earshotappcsproj)).
- O `TempDirectory.cs` é **compilado a partir da pasta do outro projeto** (`Link`), então a classe existe uma vez só.

---

## O código de apoio

### `TempDirectory`

```csharp
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "earshot-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
```

Todo teste que grava arquivos faz `using var temp = new TempDirectory();`. Um GUID novo por teste quer dizer que os
testes podem rodar em paralelo sem compartilhar pastas. Os erros ao apagar são engolidos: um arquivo ainda preso por
uma thread em segundo plano não pode transformar um teste que passou numa falha (a pasta fica em
`%TEMP%\earshot-tests`).

### `TestSetup` (um por projeto): manter os logs fora da pasta do usuário

```csharp
internal static class TestSetup
{
    /// <summary>Keeps test runs out of the real user's log folder.</summary>
    [ModuleInitializer]
    internal static void Initialize() =>
        Log.Configure(Path.Combine(Path.GetTempPath(), "earshot-tests", "logs"));
}
```

`[ModuleInitializer]` faz o runtime chamar este método **uma vez, antes de qualquer outro código do assembly de teste
rodar**. Sem ele, cada `Log.Info` do código testado acrescentaria linhas em
`%LOCALAPPDATA%\Earshot\logs\earshot-<date>.log`, o log do usuário real. Os testes do app têm a sua própria cópia
(`earshot-app-tests\logs`), acrescentada pelo commit `e900061` porque os testes do cofre de chaves estavam escrevendo
"Saved the ... API key" no log real.

### `AudioFactory`: só áudio sintético

| Método | O que produz |
|---|---|
| `Sine(sampleRate, duration, amplitude = 0.5, frequency = 440)` | Uma onda senoidal como `float[]` |
| `ToFloatStereoBytes(mono)` | As mesmas amostras como bytes estéreo float de 32 bits intercalados (o que o WASAPI entrega), para testar a conversão |
| `WriteSpeechLikeWav(path, leadingSilence, tone, trailingSilence)` | Um WAV mono de 16 kHz e 16 bits: silêncio, um tom, silêncio (para os detectores de fala) |
| `WriteWordsWav(path, duration, from, to, amplitude = 0.1)` | Silêncio, exceto entre `from` e `to`: "palavras" de 0,35 s a 220 Hz a cada 0,5 s, como fala com pausas |
| `WriteSilentWav(path, duration)` | Silêncio puro |

O comentário da classe diz tudo: "Synthetic audio only: tests never use real recordings." (Só áudio sintético: os
testes nunca usam gravações reais.)

### `Fakes.cs`: as interfaces de produção, roteirizadas

| Fake | Substitui | Comportamento |
|---|---|---|
| `FakeMicSource : IMicUsageSource` | Detecção pelo registro / sessões de áudio | `Active` é a lista de apps "usando o microfone", definida pelo teste. Conta os `Polls` (cada chamada de `GetActive`), que o `EngineHarness.WaitForPolls` usa |
| `FakeRecorder : IAudioRecorder` | `DualTrackRecorder` (WASAPI) | `Start` devolve duas faixas, `me.wav` e `others.wav`; `Stop` grava um segundo de silêncio em cada. `fail: true` lança "no microphone"; `elapsed:` simula uma gravação já em andamento. Registra os dispositivos com que foi iniciado (`LastMicDeviceId`, `LastOutputDeviceId`) e as chamadas de `SwitchMicrophone` / `SwitchOutput` (`Switches`, `OutputSwitches`) |
| `ScriptedTranscriber : ITranscriber` | `WhisperTranscriber` | Responde a cada faixa a partir de um roteiro `(fileName, speaker) → segments`. Informa 50 % e depois 100 % de progresso; pode esperar numa task `Gate` para que um teste segure uma transcrição "em andamento". `Meeting()` dá a "Me" uma linha em 1 s e a "Others" uma em 2 s |
| `LiveFakeTranscriber : ITranscriber` | `WhisperTranscriber` durante a transcrição ao vivo | Escreve cada passada ao vivo, a passada final e o dispose numa lista de eventos compartilhada, marcados com um número de instância, para que um teste confira a ordem |
| `StubDiarizer : ISpeakerDiarizer` | Diarização do sherpa-onnx | Devolve os mesmos turnos para toda faixa (ou lança "model broken") e anota cada faixa que recebeu |
| `FakeTitles : IMeetingTitleSource` | Leitura de títulos de janela | Devolve `Titles`, definido pelo teste |
| `JumpingTime : TimeProvider` | O relógio do sistema | O relógio real mais `Offset`: simula um notebook que dormiu ou uma pausa que acabou |

O `TestApps` (em `EngineHarness.cs`) monta os valores de `MicUsage` que o detector produziria para Teams, Zoom e
Chrome a partir de chaves de registro realistas (`MSTeams_8wekyb3d8bbwe`, `C:#x#zoom.exe`...).

### `EngineHarness`: um motor de gravação por teste

Os testes do pipeline conduzem um [`RecordingEngine`](../03-modules/core-pipeline.md) real com fakes em volta. Antes
do commit `e459852`, cada um de 23 testes iniciava, esperava e parava o motor à mão; agora o harness faz isso:

```csharp
internal sealed class EngineHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));
    private readonly Channel<string> _transcripts = Channel.CreateUnbounded<string>();
    private readonly ConcurrentQueue<string> _written = new();
    private readonly Task _run;
    private bool _stopped;

    private EngineHarness(RecordingEngine engine, FakeMicSource mic)
    {
        Engine = engine;
        Mic = mic;
        engine.TranscriptWritten += path =>
        {
            _written.Enqueue(path);
            _transcripts.Writer.TryWrite(path);
        };
        _run = engine.RunAsync(_cts.Token);
    }
    // ...
}
```

Linha por linha:

- `new CancellationTokenSource(TimeSpan.FromSeconds(30))`: **todo teste do motor tem um orçamento de 30 segundos**. Se
  o motor travar, o token cancela, o `RunAsync` termina, e o `WaitUntil` transforma o cancelamento numa
  `TimeoutException` que nomeia a condição que nunca se cumpriu.
- O evento `TranscriptWritten` alimenta um `Channel<string>`, para que o `NextTranscriptAsync()` possa fazer `await`
  na próxima transcrição em vez de ficar consultando a pasta.
- O `RunAsync` começa no construtor: o motor roda sozinho enquanto o teste age.

Os auxiliares:

```csharp
public static async Task WaitUntil(
    Func<bool> condition, CancellationToken cancellationToken, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    try
    {
        while (!condition())
        {
            await Task.Delay(50, cancellationToken);
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw new TimeoutException($"Gave up waiting for: {expression}");
    }
}
```

`[CallerArgumentExpression]` faz o compilador passar o **texto-fonte** da lambda (por exemplo
`"Engine.Status.State == EngineState.Recording"`), para que a mensagem de timeout diga exatamente o que nunca virou
verdade.

```csharp
public Task WaitForPolls(int count)
{
    var target = Mic.Polls + count + 1;
    return WaitUntil(() => Mic.Polls >= target, $"{count} poll(s) of the engine");
}
```

Por que `+ 1`: o motor lê o microfone **no começo** de cada verificação e depois age sobre o que leu. Ver a
verificação N+1 começar prova que a verificação N terminou de agir. Esperar `count + 1` leituras, portanto, quer dizer
"o motor completou `count` verificações inteiras a partir de agora". É assim que um teste afirma que algo *não*
aconteceu ("nenhuma gravação começou") sem dormir.

| Auxiliar | Faz |
|---|---|
| `Options(temp, mode, minSession)` | Configurações na pasta temporária, verificação a cada 1 segundo, sem período de tolerância, pedaços de 1 minuto, nomes de arquivo `{app}-{time:HHmmss}` |
| `StartMeeting(app)` | Define `Mic.Active = [app]` e espera até o estado do motor ser `Recording` |
| `EndMeeting()` | Esvazia `Mic.Active` |
| `NextTranscriptAsync()` | Aguarda o próximo `TranscriptWritten` |
| `StopAsync()` | Cancela, aguarda o `RunAsync` e **relança** o que ele lançou |
| `DisposeAsync()` | Se o teste falhou antes de parar: para o motor e engole o erro dele, para que a falha reportada seja a do próprio teste |

### `CliRunner`: a linha de comando real numa sandbox

```csharp
public CliResult Run(params string[] args)
{
    var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "earshot.exe"))
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        RedirectStandardInput = true,
        StandardOutputEncoding = System.Text.Encoding.UTF8, // what the command line writes, not the console code page
        StandardErrorEncoding = System.Text.Encoding.UTF8,
        UseShellExecute = false,
        CreateNoWindow = true,
    };
    foreach (var arg in args)
    {
        start.ArgumentList.Add(arg);
    }

    start.Environment[EarshotPaths.HomeVariable] = Home;
    start.Environment.Remove(EarshotPaths.ConfigVariable);
    start.Environment["EARSHOT_STARTUP_NAME"] = StartupName;
    start.Environment["EARSHOT_LANG"] = "en";
    start.Environment["NO_COLOR"] = "1";
    start.Environment["COLUMNS"] = "240";

    using var process = Process.Start(start)!;
    process.StandardInput.Close();
    // ... read both streams, wait at most 2 minutes, kill the tree on timeout ...
    // Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
    return new CliResult(process.ExitCode, Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
}
```

O que cada variável de ambiente garante:

| Variável | Efeito |
|---|---|
| `EARSHOT_HOME = <temp>` | Configurações, gravações, transcrições, logs, arquivo de status **e** os nomes de objetos do kernel e o prefixo do cofre de chaves são todos derivados desta pasta ([`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)), então a cópia de teste nunca vê o Earshot instalado, o lock dele ou o `earshot stop` dele |
| `EARSHOT_CONFIG` removida | O `EARSHOT_CONFIG` próprio de um desenvolvedor não pode vazar para o teste |
| `EARSHOT_STARTUP_NAME = EarshotTests.<guid>` | O valor de registro de iniciar com o Windows ganha um nome único ([`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs)) |
| `EARSHOT_LANG = en` | Idioma fixo para os textos |
| `NO_COLOR = 1`, `COLUMNS = 240` | Sem cores, tabelas largas: uma saída em que os testes conseguem procurar |

Duas correções estão registradas no histórico: o commit `7a1f5b2` (ler a saída como UTF-8, ler uma célula de tabela
através de linhas quebradas) e o commit `f4e2434` (retirar os códigos ANSI, porque o Spectre escreve negrito como
códigos de escape quando detecta uma CI: "This is what broke the models list test on GitHub Actions; reproduced
locally with `GITHUB_ACTIONS=true`").

O `Configure(edit)` grava um `config.json` partindo dos padrões, com as pastas dentro da sandbox e
`Updates.AutoCheck = false` (sem rede).

### `FakeHttpServer`: um provedor de IA falso em localhost

Um `HttpListener` em `http://localhost:<porta livre>/` que registra cada pedido (caminho, cabeçalhos, corpo JSON) e
responde com o que a função do teste devolver. O construtor tenta até 10 vezes: encontra uma porta livre com um
`TcpListener` na porta 0, fecha-o e então inicia um `HttpListener` ali; se outro processo pegou a porta nesse meio
tempo, ele cria um listener **novo** e tenta de novo (commit `1cfdddf`: reaproveitar um listener que falhou lançava
`ObjectDisposedException` "and failed the release run", e fazia a execução da release falhar). Com `EARSHOT_TEST_DUMP`
definida, ele acrescenta cada pedido a esse arquivo, para inspecionar o que um SDK realmente envia.

Como um pedido chega até ele: o `ApiDetails` recebe um `ApiConnection(vault, testServer)`. O handler `Guard` dele
ainda confere se o SDK endereçou um host de provedor por HTTPS, e só então reescreve a URI para o servidor falso.
Então um teste prova ao mesmo tempo "o pedido foi para `api.anthropic.com`" e "isto é o que ele continha". Veja
[Detalhes das reuniões](../03-modules/core-details.md).

O `FakeFileServer` (num arquivo próprio, com o mesmo jeito de achar uma porta) serve um arquivo como o Hugging Face faz,
em partes (ranges). Ele pode derrubar a conexão no meio, segurar a resposta ou ignorar as partes, então o
`ModelDownloaderTests` cobre um download retomado, um compartilhado e um recomeçado sem usar a rede.

### `TestVault`

```csharp
internal sealed class TestVault : IDisposable
{
    public ApiKeyVault Vault { get; } = new("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);

    public void Dispose()
    {
        foreach (var provider in ApiCatalog.Providers)
        {
            Vault.Remove(provider.Id);
        }
    }
}
```

Estes testes usam o **Gerenciador de Credenciais real do Windows** (para provar que as chaves vão de fato para lá), sob
um prefixo aleatório (`EarshotTests.1a2b3c4d5e6f/anthropic`, *ilustrativo*), e removem as suas entradas no fim.

### `TestOptions` e `TestSessions`

`TestOptions.In(temp)` devolve as configurações padrão com `AudioDir = temp\audio` e `TranscriptsDir =
temp\transcripts`. `TestSessions.Create(store, app, startedAt, length, tracks...)` cria uma sessão salva com um segundo
de silêncio por faixa, para os testes de retenção, de nova tentativa e de status.

### Testes do app: `StoppedEngine` e `NoDialogs`

```csharp
/// <summary>An engine that is not running and never starts: nothing reaches a real Earshot.</summary>
internal sealed class StoppedEngine : EngineClient
{
    public override string? CliPath => null;
    public override bool IsRunning => false;
    public override bool Start() => false;
}

/// <summary>Dialogs a test never sees: every question is answered "no", every picker cancelled.</summary>
internal sealed class NoDialogs : IDialogs { /* ... */ }
```

Os view-models do app conversam com o gravador através do `EngineClient` e com o usuário através do `IDialogs`. Esses
dois tornam toda página segura para montar num teste: nenhum processo é iniciado, nenhuma janela modal trava a
execução. O `StartingEngine` (diz que iniciou) e o `RecordingCli` (anota os comandos que lhe pediram e responde o que o
teste mandar) servem à primeira execução e aos botões *Conectar*.

### `WpfApp`: WPF numa thread STA

O WPF tem duas exigências rígidas: os seus objetos precisam ser criados e usados numa **thread STA** (single-threaded
apartment, um modelo de threads do COM), e essa thread precisa rodar um **dispatcher** (o message loop do WPF). O xUnit
roda os testes em threads do thread pool, que são MTA e não têm dispatcher. E um processo pode ter **uma só**
`System.Windows.Application`. O `WpfApp` resolve as três coisas:

```csharp
public WpfApp()
{
    using var ready = new ManualResetEventSlim();
    _thread = new Thread(() =>
    {
        try
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
            _application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var dictionary in Dictionaries)
            {
                _application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(dictionary) });
            }
        }
        catch (Exception ex)
        {
            _startError = ex;
        }
        finally
        {
            ready.Set();
        }

        Dispatcher.Run();
    })
    {
        IsBackground = true,
        Name = "WPF views tests",
    };
    _thread.SetApartmentState(ApartmentState.STA);
    _thread.Start();
    ready.Wait();
}
```

1. Uma thread dedicada, configurada como **STA** antes de iniciar (`SetApartmentState` só funciona antes do `Start`).
2. Nessa thread: pegar o dispatcher dela, instalar um `DispatcherSynchronizationContext` (para que um `await` dentro de
   um teste continue na thread de UI), criar a única `Application` com `OnExplicitShutdown` (fechar uma janela de teste
   não pode encerrar a aplicação).
3. Mesclar os dicionários de recursos **reais** do app: o `Themes/Dark.xaml` do Earshot, os controles, as fontes e o
   tema `Dark.Blue` do MahApps, e o `Themes/Styles.xaml` do Earshot, por URIs `pack://`.
4. Ligar o `ready`, e então `Dispatcher.Run()`: a thread agora processa mensagens até o encerramento.
5. Qualquer erro de inicialização é guardado e relançado pelo primeiro `Run`.

```csharp
public void Run(Action<Application> action)
{
    Exception? error = _startError;
    if (error is null)
    {
        _dispatcher!.Invoke(() =>
        {
            try { action(_application!); }
            catch (Exception ex) { error = ex; }
        });
    }

    if (error is not null)
    {
        throw new Xunit.Sdk.XunitException(Describe(error));
    }
}
```

O `Dispatcher.Invoke` roda o corpo do teste **na thread de UI** e bloqueia a thread do xUnit até ele terminar. A
exceção é capturada ali e relançada na thread do xUnit, com o `Describe` acrescentando o número da linha e o arquivo
XAML de qualquer `XamlParseException` na cadeia. O `Dispose` chama `InvokeShutdown` e faz join da thread.

O `ViewsTests` o recebe como **class fixture** (`IClassFixture<WpfApp>`): o xUnit cria um `WpfApp` para a classe
inteira e o passa ao construtor (`ViewsTests(WpfApp app)`), então todos os testes de view compartilham a mesma
`Application`, um por vez.

> ⚠️ **Atenção.** Só o `ViewsTests` usa o `WpfApp`. Os outros testes do app (configurações, detalhes, tema...) testam
> view-models e serviços, que não precisam da thread de UI. Se você acrescentar um teste que cria uma `Window` ou um
> controle, coloque-o no `ViewsTests` ou dê a ele a fixture; criar objetos WPF numa thread do xUnit lança "The calling
> thread must be STA".

---

## Paralelismo e coleções

O xUnit 2 roda **as classes de teste em paralelo** (cada classe é a sua própria *collection*) e os testes dentro de uma
classe um depois do outro. Testes que compartilham estado global precisam ficar na mesma coleção, ou numa que rode
sozinha:

| Coleção | Classes | Por quê |
|---|---|---|
| `"Static console"` (`StaticConsoleCollection`, `DisableParallelization = true`) | `ConfigWizardTests` | Eles substituem o `AnsiConsole.Console`, no qual todo comando escreve; precisam rodar sozinhos, sem nada mais em paralelo |
| `"Language"` | `LocalizationTests`, `StateTests`, `SetupDownloadTests`, `AgentLinkTests`, `DetailsTests`, `DownloadableModelTests`, `ViewsTests` | Mudam ou dependem do idioma atual do app (`Loc`), um estático: não podem rodar ao mesmo tempo |
| `nameof(FrontWindowTests)` | `FrontWindowTests` | Muda o estático `FrontWindow.Name`; cada teste usa o seu próprio nome `Local\Earshot.Test.<guid>` |
| class fixture `WpfApp` | `ViewsTests` | Uma `Application` WPF por processo |

---

## Catálogo das classes de teste

As contagens são de atributos `[Fact]`/`[Theory]` por classe (uma `[Theory]` com várias linhas `[InlineData]` conta uma
vez aqui, mas roda uma vez por linha). Total: **567** (475 no `Earshot.Tests`, 92 no `Earshot.App.Tests`), mais 2
`[LocalModelFact]` que são pulados a não ser que estejam configurados.

### Áudio ([módulo](../03-modules/core-audio.md))

| Classe (arquivo) | Testes | O que ela prova |
|---|---|---|
| `SampleConverterTests` (`Audio/AudioTests.cs`) | 3 | Estéreo float é mixado para mono; PCM16 e PCM24 são convertidos; float em `WAVE_FORMAT_EXTENSIBLE` é reconhecido |
| `TrackWriterTests` (`Audio/AudioTests.cs`) | 3 | Estéreo a 48 kHz vira mono a 16 kHz; lacunas são preenchidas com silêncio para ficar alinhado com o relógio; um formato de entrada novo no meio da faixa é aceito |
| `WavFileTests` (`Audio/AudioTests.cs`) | 11 | Truncar mantém o começo; um cabeçalho deixado incompleto por uma falha é reparado (pulando outros chunks e o padding deles, contando só amostras inteiras); arquivos ilegíveis ficam intocados; ler por tempo limita e arredonda para baixo até amostras inteiras; faixas para o Whisper precisam ser de 16 kHz; qualquer WAV é convertido para mono a 16 kHz; um trecho de uma gravação é gravado |
| `RestartBudgetTests` (`Audio/RestartBudgetTests.cs`) | 3 | Uma captura que continua caindo logo em seguida é abandonada; uma reunião longa sobrevive a quedas espaçadas; um reinício que falhou conta como um seguido (commit `6809ce5`) |
| `AudioDevicesTests` (`Audio/AudioDevicesTests.cs`) | 1 (theory ×2) | Em dispositivos **reais**: um dispositivo encontrado continua utilizável depois da busca (o enumerador dele é liberado, commit `0ef35d3`). Retorna cedo onde não há dispositivos (CI) |

### Detecção ([módulo](../03-modules/core-detection.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `MicUsageTests` (`Detection/DetectionTests.cs`) | 3 | Nomes amigáveis a partir das chaves de registro (apps empacotados e caminhos `C:#...#exe`); em uso só quando iniciado e não parado |
| `MicUsageSourceTests` | 10 | A fonte composta mescla sem duplicatas; um processo em execução é descrito pelo seu executável; PIDs desconhecidos são pulados; busca do processo pai; hosts WebView genéricos reconhecidos; um processo filho leva de volta ao pai; resolução de caminho com acesso limitado; a enumeração de sessões de áudio não lança exceção (sistema real); saídas ligadas ao app que captura pelo executável (outro processo do mesmo app conta), e aquelas em que ele faz som |
| `MicActivityTrackerTests` | 24 | A sessão começa e termina depois do período de tolerância; quedas curtas não dividem; apps ignorados e o próprio Earshot nunca disparam; `OnlyApps`; segue o dispositivo e a saída do app que disparou (a saída é lembrada, mantida durante um toque de chamada em duas saídas e num momento sem tocar em lugar nenhum; tocando em duas saídas, escolhe-se a que tem som; um som curto em outra saída não a muda, `OutputSettle` de som só ali muda; sair da saída gravada muda na hora); atraso de início; `steam` não esconde `MSTeams`; os padrões casam no começo de uma palavra; trocar de reunião inicia uma sessão nova |
| `MeetingTitleTests` | 5 | Nomes de reunião lidos dos títulos de janela do Teams, do Meet (Chrome/Edge) e do Zoom (e janelas genéricas rejeitadas); slugs seguros; títulos longos cortados numa palavra; o nome mais visto ganha; as janelas pertencem ao app pelo executável |

### Configuração ([módulo](../03-modules/core-configuration.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `ConfigPathTests` (`Configuration/ConfigurationTests.cs`) | 4 | `config set` interpreta cada tipo, limpa strings opcionais, rejeita chaves desconhecidas e valores ruins; `config list` expõe todas as seções |
| `ConfigValidatorTests` | 7 | Os padrões são válidos; as atualizações são procuradas, mas não instaladas por padrão; os detalhes usam o modelo local por padrão e cada provedor começa com o seu melhor modelo; idiomas, runtimes, tokens de template e repositório ruins são rejeitados; problemas listados na ordem das configurações; todo intervalo numérico conferido nas duas pontas |
| `ConfigStoreTests` | 3 | Arquivo ausente → padrões; ida e volta com comentários; JSON inválido dá um erro legível |
| `FileNameTemplateTests` | 5 | Template padrão; tokens sem formato; caracteres inválidos e `..` sanitizados; token desconhecido lança exceção; `MakeUnique` acrescenta um contador |
| `KernelObjectNameTests` | 2 | A cópia instalada mantém `Local\Earshot.Run`; cada `EARSHOT_HOME` ganha os seus próprios nomes |
| `TitleTemplateTests` | 2 | `{title}` acrescenta o nome da reunião ou desaparece; o template padrão antigo segue o novo |
| `LiveConfigTests` (`Configuration/LiveConfigTests.cs`) | 5 | Quais configurações mudaram; quais precisam de reinício; as seções ao vivo são trocadas enquanto os valores que só valem após reiniciar mantêm o valor em uso |
| `ConfigReloaderTests` | 3 | Uma mudança válida é aplicada uma vez; um arquivo inválido mantém a configuração atual; uma mudança que precisa de reinício é informada uma vez |
| `OutputFoldersTests` | 2 | As pastas expandem `%VARIABLES%`; as pastas expandidas não são configurações |
| `ConfigExampleTests` | 2 | O `config.example.json` é válido, **lista todas as chaves**, e os valores dele são iguais aos padrões do código (a regra do CONTRIBUTING, aplicada) |

### Transcrição ([módulo](../03-modules/core-transcription.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `SpeechRegionsTests` (`Transcription/TranscriptionTests.cs`) | 5 | Intervalos próximos se juntam, distantes ficam separados; tamanho máximo respeitado e intervalos longos divididos; intervalos vazios ignorados; a margem fica limitada ao áudio |
| `EnergySpeechDetectorTests` | 2 | O silêncio não tem fala; uma região alta é encontrada no seu deslocamento |
| `HallucinationFilterTests` | 3 | Alucinações conhecidas do Whisper descartadas, fala real mantida, normalização de acentos/maiúsculas/pontuação |
| `TranscriptMergerTests` | 2 | Faixas intercaladas pelo tempo, segmentos consecutivos de um falante juntados; segmentos em branco descartados |
| `EchoFilterTests` | 3 | Um segmento de "Me" que repete "Others" ao mesmo tempo é descartado; texto parecido em outro momento ou fala diferente sobreposta é mantido |
| `ModelCatalogTests` | 3 | Modelos encontrados pelo nome ou pelo nome do arquivo; caminho explícito ganha; as URLs de download apontam para o repositório oficial |
| `ModelDownloaderTests` | 8 | Um download que caiu continua de onde parou, conferido inteiro quando o hash é conhecido; recomeça quando o servidor não continua ou quando o arquivo no disco é grande demais; um segundo download do mesmo arquivo espera o primeiro, e assume se ele desistir; um erro do servidor não é salvo como se fosse o modelo |
| `ModelRecommendationTests` | 1 | O modelo combina com a placa de vídeo |
| `TranscriptLanguageTests` | 3 | O idioma configurado ganha; `auto` informa o idioma majoritário; `auto` sem detecção continua `auto` |
| `AccuracyAndGpuTests` | 10 | Prompt = prompt inicial e depois o vocabulário; greedy e GPU automática são os padrões; validação de beam/dispositivo; GPUs lidas do log do whisper e uma GPU dedicada preferida; acrescentar/remover vocabulário; aviso de prompt longo demais; **o runtime CUDA bate com a versão do Whisper.net no `Directory.Packages.props`**, mora onde o Whisper.net procura, muda de lugar junto com os modelos |
| `ChunkCacheTests` | 5 | Janelas e pedaços mantidos para as mesmas configurações, descartados para outras ou quando ilegíveis; a chave depende de cada configuração e é estável entre versões; gravado só quando muda; uma faixa pode ser lida enquanto é gravada |
| `ModelRequirementsTests` | 6 | O que uma configuração ainda precisa baixar, na ordem de download, só o que está ligado |
| `ModelStorageTests` | 7 | Pasta de modelos padrão; pasta personalizada expande variáveis; arquivos de modelo reconhecidos; mover modelos (cópias idênticas reaproveitadas, CUDA e llama.cpp levados junto, mesma pasta = nada a fazer) |

### Diarização ([módulo](../03-modules/core-diarization.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `SpeakerAssignerTests` (`Diarization/DiarizationTests.cs`) | 4 | Segmentos rotulados pela maior sobreposição e numerados pela primeira aparição; o falante dominante ganha; turno próximo usado quando as bordas não se sobrepõem; sem turnos → sem mudança |
| `SessionDiarizationTests` | 6 | Os outros participantes ganham rótulos individuais; desligada por padrão; vozes conhecidas nomeadas, as outras numeradas; impressões mantidas; uma falha no reconhecimento ou na diarização mantém a transcrição |
| `VoiceTests` | 8 | Vozes guardadas pelo nome; similaridade = cosseno com a impressão média; cada pessoa dá nome a um falante; impressões a partir dos turnos mais longos (≥ 1 s); ordem de quem fala primeiro; menos threads ao lado de uma reunião |
| `VoiceTeacherTests` | 6 | Ensinar uma voz a partir de uma reunião passada: fala com pausas encontrada; linhas silenciosas e falantes ausentes explicados; impressão salva reaproveitada; o usuário reconhecido em transcrições mais antigas |
| `SpeakerLinkerTests` (`Diarization/WindowedDiarizationTests.cs`) | 5 | A mesma voz é juntada entre janelas, nunca dois falantes de uma mesma janela; limiar; um número conhecido de falantes; falantes sem impressão ficam sozinhos |
| `DiarizationWindowsTests` | 5 | Janelas de dez minutos (a última mais curta); `0` = faixa inteira; o limiar de ligação segue o limiar da clusterização; cache por limites exatos e configurações; o cache em memória não grava nada |
| `LiveDiarizationTests` | 3 | Diarizado depois de cada passada ao vivo; parar não espera uma janela em andamento; nada a diarizar → nada é feito |

### Pipeline ([módulo](../03-modules/core-pipeline.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `RecordingEngineLifecycleTests` | 9 | Grava enquanto o microfone está em uso e escreve uma transcrição mesclada; o áudio mantido fica ligado; trocar de app escreve duas transcrições; capturas de tela salvas e mantêm reuniões curtas; sessões curtas demais descartadas; parar no meio da gravação deixa a sessão pendente; modo contínuo; transcrição com o nome da janela da reunião; falhas do gravador informadas sem quebrar |
| `RecordingEngineMicrophoneTests` | 5 | Grava do microfone e (com `Audio.FollowAppOutput` ligado) da saída que o app de reunião usa; segue cada um para outro sem uma sessão nova; por padrão a saída continua a padrão do Windows |
| `RecordingEnginePauseTests` | 8 | A suspensão termina a reunião onde a pausa começou; o fim da reunião só é cortado onde o microfone foi solto com `CutAfterRelease`, antes da transcrição, e a próxima reunião é gravada enquanto isso; descartar apaga a reunião; pausar mantém o que foi gravado; uma pausa termina sozinha (com `JumpingTime`) |
| `RecordingEngineRetryTests` | 3 | Sessões interrompidas por uma falha são retomadas; uma reunião que continua quebrando é marcada como falha em vez de tentada para sempre; tentar de novo transcreve as reuniões que falharam outra vez |
| `RecordingEngineLiveTranscriptionTests` | 2 | Uma reunião longa é transcrita enquanto grava e o modelo é descarregado antes da passada final; nenhuma passada ao vivo quando desligada ou curta |
| `RecordingEngineHandOffTests` | 3 | O modo só gravação salva faixas comprimidas e roda o hook; o hook recebe a transcrição; detalhes escritos depois da transcrição quando pedido |
| `RecordingEngineCompanionTests` (`Pipeline/RecordingEngineCompanionTests.cs`) | 3 | Com o ritmo de um companheiro, as passadas ao vivo começam logo e a cada 15 s, mesmo com `WhileRecording` desligado, e o companheiro fica sabendo de cada passada, do fim e da transcrição; um ritmo `null` mantém o do próprio motor (nenhuma passada antes de 2 min); um companheiro que lança exceção nunca para a gravação nem a transcrição |
| `QueueProgressTests` | 10 | Parcelas do progresso por fase; a passada ao vivo vai até onde a sua faixa mais lenta foi; estimativa de tempo restante; fases em ordem; fila listada; a fila sobrevive ao arquivo de status e arquivos de status mais antigos ainda são lidos; barras do painel |
| `MeetingTitleSamplerTests` | 4 | Títulos de janela lidos no máximo a cada 10 s; nada sem app/fonte/janelas legíveis; o nome mais visto é mantido; uma reunião nova lê de novo na hora |
| `SessionStoreTests` | 7 | Criar/salvar/encontrar não terminadas; encontrar só as que falharam; capturas de tela persistidas (e o layout relativo da 0.1.10); nomes de pasta que colidem são numerados; metadados inválidos ignorados; mover gravações religa as transcrições |
| `SessionInfoTests` | 2 | Uma faixa fica na pasta da sessão; o arquivo da sessão guarda só o que guardava antes |
| `SessionHookTests` | 6 | Hand-off desligado por padrão; faixa do atraso de início; sem comando = nada; código de saída devolvido, nunca lança exceção; reunião passada como variáveis de ambiente; sem transcrição → variável não definida |
| `StatusFileTests` (`Pipeline/StatusFileTests.cs`) | 3 | Ida e volta da fotografia; ausente ou corrompido é lido como null; o delete tolera a ausência |
| `BackgroundModeTests` | 2 | O processo em segundo plano inicia oculto e marcado; o registro de inicialização usa o modo em segundo plano |

### Saída ([módulo](../03-modules/core-output.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `TranscriptWriterTests` | 5 | O Markdown tem front matter e linhas de falantes; capturas de tela colocadas antes da próxima linha falada nos dois formatos; transcrições vazias dizem isso; formato de hora; template usado e nada sobrescrito |
| `TranscriptFormatTests` | 6 | Cada linha falada é lida de volta (Markdown e texto); linhas de captura de tela não são fala; leitura do cabeçalho; valores YAML entre aspas só quando necessário |
| `TranscriptAudioTests` | 13 | O áudio da reunião é salvo ao lado da transcrição, mixado num só relógio, com a duração da faixa mais longa, MP3 bem menor que WAV; tipos interpretados e validados; posições interpretadas (`12:34`, `1:02:34`...) e as inválidas rejeitadas; links escritos uma vez; a retenção apaga só o áudio das transcrições antigas |
| `TranscriptFilesTests` | 2 | `.md`/`.txt` listados em todas as pastas; só a retenção pula arquivos ocultos |
| `TranscriptLibraryTests` (`Output/TranscriptLibraryTests.cs`) | 7 | Cabeçalhos com menos coisa, arquivos estranhos ignorados; mais novas primeiro; a busca exige cada termo, ignora acentos, lê os resumos; **lê só as transcrições dentro da pasta**; datas e períodos interpretados |
| `McpServerTests` | 5 | Inicializa e lista ferramentas **só de leitura**; buscar/listar/ler; erros informados sem parar; status do gravador; uma resposta por linha |

### Detecção de tarefas ([módulo](../03-modules/core-task-detection.md))

| Classe | Testes | O que prova |
|---|---|---|
| `TaskDetectorTests` (`TaskDetection/TaskDetectorTests.cs`) | 13 | Com um `FakeModel`: uma tarefa encontrada nas falas novas é escrita com a pasta do seu projeto; só as falas ainda não lidas são enviadas, e uma tarefa não é listada duas vezes; no fim as falas que as passadas ao vivo não alcançaram são lidas e o arquivo vai para o lado da transcrição; uma tarefa enviada enquanto a reunião é transcrita continua enviada e é encontrada depois que o seu arquivo foi movido; `12:34` são minutos e segundos; **o log nunca guarda o que foi dito**; desligado, não faz nada; sem um modelo utilizável, nenhum ritmo mais rápido; uma reunião pausada no seu arquivo não é mais lida; o atalho acrescenta um cartão e relê o minuto anterior; verificação "mesma tarefa?" (theory ×2); a resposta é lida mesmo com texto em volta; com o modelo local a leitura final espera a sua vez na placa de vídeo (um `localTurn` falso, devolvido depois dela), as verificações ao vivo nunca esperam, e com um provedor não há vez (theory ×2) |
| `AgentHandoffTests` | 9 | O prompt padrão tem a tarefa, as perguntas e o id dela; ele fica no idioma das reuniões quando há um, senão no do app (theory ×6); o modelo recebe o idioma das reuniões pelo nome; um template das configurações ganha; os links abrem o Codex na pasta e o Claude na aba Code ou num chat; as pastas em que o Codex confia são lidas; o que o modelo escreveu nunca é tomado por um placeholder; um prompt longo é encurtado sem partir um emoji; marcar uma tarefa como enviada guarda para onde ela foi |
| `TaskToolsTests` | 5 | O botão principal vem primeiro e os ocultos ficam de fora; o link de uma ferramenta recebe o prompt, a pasta e o título codificados; **só links com `{prompt}` e um esquema são aceitos** (theory ×7: um caminho, um programa, `file:` e um link vazio recusados); as configurações conferem as ferramentas; o atalho de tarefas não pode ser o de prints |
| `TaskMcpTests` | 2 | As ferramentas de tarefas são listadas (e podem ser chamadas) só enquanto a detecção está ligada; `get_task` devolve a tarefa com as falas da reunião em volta, `list_tasks` a lista, `live_transcript` lê o `live.md` (também só os seus últimos minutos) |

### Detalhes ([módulo](../03-modules/core-details.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `MeetingDetailsTests` (`Details/DetailsTests.cs`) | 6 | Front matter do agente lido; front matter ausente ou não fechado = nenhum; valores limpos e limitados; os detalhes do agente ganham; a biblioteca busca nos detalhes; a retenção os apaga |
| `DetailsPromptTests` | 7 | Transcrição compactada; as longas divididas nas quebras de linha; resposta limpa (sem rótulos genéricos, sem pessoas não mencionadas); o prompt cita o idioma e o vocabulário; uma transcrição é preparada uma vez para local e API |
| `DetailsSettingsTests` | 3 | Padrões; modelo desconhecido rejeitado, mudanças ao vivo; **todo download fixado (SHA-256, HTTPS, tamanho)** e só os arquivos do llama-server mantidos |
| `ApiDetailsTests` | 12 | Cada provedor pelo seu SDK real contra o `FakeHttpServer` (caminho, cabeçalhos, schema, nenhuma chave no corpo, nenhum caminho de arquivo); pedidos recusados explicados sem a chave; respostas recusadas não dão detalhes; sem chave → nada enviado; teste da chave e listagem de modelos (paginada, ≤ 500); **variáveis de ambiente não conseguem mandar a chave para outro lugar**; chave nunca registrada no log nem salva; ocultação (redaction); lista de hosts permitidos |
| `ApiSettingsTests` | 8 | Chaves no Gerenciador de Credenciais por provedor (com `TestVault`); chaves ruins recusadas; uma cópia com a sua própria pasta tem o seu próprio cofre; sanidade do catálogo; a configuração nunca guarda uma chave |
| `LlamaServerTests` | 1 | Um servidor que não consegue iniciar é limpo e informa o erro (commit `6660627`) |
| `LocalModelTests` | 2 `[LocalModelFact]` | Roda o modelo de linguagem **real**; pulado a não ser que `EARSHOT_TEST_LLM_DIR` aponte para uma pasta de modelos com o llama.cpp e o modelo padrão |

`LocalModelFactAttribute` é um atributo customizado: um `FactAttribute` cujo construtor define `Skip` quando a variável
está ausente, para que esses testes apareçam como *pulados* (e não passando em silêncio) em toda execução normal
(commit `7ab7612`: "the real-model tests show as skipped").

### Atualizações ([módulo](../03-modules/core-updates.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `HashedDownloadTests` (`Updates/HashedDownloadTests.cs`) | 4 | Salva o corpo e devolve o tamanho e o SHA-256, um megabyte por vez; para antes de escrever além do limite; um arquivo que precisa ser novo nunca é sobrescrito; um download que fica mudo falha em vez de travar |
| `UpdateServiceTests` | 18 | Escolhe a release elegível mais nova (prereleases só quando o usuário opta); versões e saída do `sha256sum` interpretadas; download → verificação → instalação por renomeação; **rejeita um checksum que não bate, um checksum ausente ou ilegível, um checksum não servido por HTTPS**; limpeza dos arquivos `.old`; segunda atualização enquanto o `.old` está em uso; o app ao lado da CLI também é atualizado, sem nunca bloquear a atualização da CLI; rodando a partir do código-fonte não dá para se autoatualizar |
| `AfterUpdateTests` | 2 | O marcador `--after-update <pid>` é retirado, os outros argumentos ficam intocados |

### Plataforma, retenção, capturas de tela, pequenos auxiliares

| Classe | Testes | O que ela prova |
|---|---|---|
| `SafeFileTests` (`Platform/SafeFileTests.cs`) | 7 | Deletes silenciosos (presente, ausente, em uso), delete de pasta, `Try`, escrita UTF-8 atômica sem BOM e sem sobras, tentada de novo enquanto alguém está lendo o arquivo ([escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md)) |
| `ShellTests` | 1 | Abrir algo que não existe é registrado no log, não lança exceção |
| `StartupRegistrationTests` | 1 | O Earshot instalado mantém a entrada `Earshot`; uma cópia com a sua própria pasta ganha `Earshot.<hash>`; o nome de substituição para testes (commit `ffd3ac5`) |
| `RetentionTests` (`Retention/RetentionTests.cs`) | 13 | Transcrições antigas apagadas, recentes mantidas; arquivos que o Earshot não escreveu nunca são tocados; gravações pendentes/com falha nunca apagadas; os acompanhantes vão junto com a sua transcrição; o dry run conta o mesmo; `0` dias mantém tudo; padrões de 30 dias, e uma instalação nova que mantém os textos e apaga só o áudio antigo; a configuração de uma versão anterior continua valendo o mesmo; as listas de tarefas vão embora depois dos seus próprios dias (`TaskDetection.KeepDays`) mesmo quando as transcrições ficam |
| `HotkeyTests` (`Screenshots/ScreenshotTests.cs`) | 3 | Leitura e rejeição de atalhos; validado só quando as capturas de tela estão ligadas |
| `ScreenshotTranscriptTests` | 5 | Capturas de tela posicionadas e com link (sinais de menor/maior para espaços), copiadas ao lado da transcrição, apagadas junto com as transcrições antigas |
| `ToneTests` | 1 | Os sons de retorno são arquivos WAV curtos e válidos |
| `LogMessageTests` (`Diagnostics/LogMessageTests.cs`) | 2 | As linhas de log que outras partes leem de volta (carregamento do modelo, mensagens do motor) são escritas e reconhecidas num só lugar |
| `DurationsTests` | 2 | Durações lidas como `mm:ss` / `h:mm:ss`, frações descartadas |

### Linha de comando ([módulo](../03-modules/cli-program-and-commands.md), [ícone perto do relógio](../03-modules/cli-background-and-tray.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `CommandTests` (`Cli/CommandTests.cs`) | 15 | Com o `CliRunner`: saída do `status`; validação do `recordings export`; o status de inicialização lê o seu próprio valor de registro; `models list`; entrada errada informada como os outros erros (commit `b66799f`); **uma opção digitada errado para o comando** (commit `95406e0`: `cleanup --dryrun` não apaga mais de verdade); comandos de controle sem gravador têm sucesso; `details key/models/run`; mover modelos e gravações |
| `ConfigWizardTests` | 3 | O assistente faz cada pergunta em ordem (teclas roteirizadas num `TestConsole`), marca os modelos baixados, só move os modelos quando as respostas são válidas |
| `ConnectTests` | 9 | `earshot connect` numa pasta de usuário de mentira: as configurações do Claude e do Codex recebem o Earshot e mantêm todo o resto; as que não podem ser lidas ou mudadas ficam como estão; remover desfaz; o Claude Code é conectado com o comando dele |
| `RetentionTextTests` | 1 | O que o `earshot status` diz que é apagado, em cada combinação das configurações |
| `CtrlCCancellationTests` | 3 | O Ctrl+C cancela o escopo atual, um segundo aperto termina o processo, tokens de fora também cancelam |
| `DashboardWindowTests` | 2 | Uma janela do painel por vez (nome de objeto do kernel de teste); um gravador mais antigo nunca a faz reabrir |
| `RunCommandTests` | 3 | O laço de status ao vivo redesenha depois de cada espera e uma vez no fim |
| `SkillInstallTests` | 11 | Front matter da skill embutida válido; **a cópia do repositório é igual à embutida**; a descrição cabe em todo agente; agentes mapeados para pastas; agentes instalados detectados; remover tira só o que o Earshot escreveu, e a skill desta versão está na lista que diz isso |
| `StaMessageLoopTests` | 4 | A thread do message loop é STA, de segundo plano, com nome, e termina no dispose; o ícone perto do relógio inicia e some; um atalho de captura de tela já ocupado é informado sem esperar |
| `TrayIconTests` | 12 | Selo, etapa e tooltip para cada estado (função pura `TrayIcon.Describe`); itens do menu; tooltip cortado no limite do Windows; balões anunciados em ordem, nada anunciado sobre o estado inicial |

### App ([casca e serviços](../03-modules/app-shell-and-services.md), [páginas](../03-modules/app-pages.md))

| Classe | Testes | O que ela prova |
|---|---|---|
| `ViewsTests` | 7 (5 theories ×2 visuais + 2 facts) | Cada página e janela (*Tarefas* e *Tarefas com IA* incluídas) é montada e diagramada com os estilos reais em escuro/roxo e claro/laranja; **qualquer erro de binding do WPF faz o teste falhar**; toda linha de configuração tem ajuda; todo botão e item de lista tem um nome para leitores de tela; a paleta segue o tema; os estilos compartilhados (anel de ocupado, rótulo com ícone, indicação visual de foco) funcionam; a primeira execução muda de idioma na hora |
| `LocalizationTests` | 10 | Toda chave usada no XAML ou no C# existe; toda string tem inglês, português e espanhol com os mesmos placeholders; códigos de idioma; o idioma escolhido ganha do Windows |
| `ThemeTests` | 7 | Segue o Windows até o usuário escolher; escolhas lembradas; arquivo danificado → padrões; qualquer cor de destaque continua legível; o contraste atende ao WCAG |
| `SettingsTests` | 10 | Mudanças válidas salvas, inválidas desfeitas; banner de reinício; recarga das mudanças feitas pela CLI; as escolhas de áudio são mapeadas para a configuração |
| `DetailsTests` | 6 | A lista de reuniões lê os detalhes conforme configurado; tags pesquisáveis; a chave do provedor fica só no cofre |
| `DownloadableModelTests` | 6 | Linhas de modelo: botões, o check, progresso, falhas explicadas por tipo de exceção, outros erros não engolidos |
| `EngineClientTests` | 3 | Rodar a CLI informa sucesso; sem ela nada roda; "install update" roda `earshot update` (com o `cmd.exe` fazendo o papel) |
| `ExecutablesTests` | 2 | Uma janela atualizada (`.old`, `.old2`) encontra o seu arquivo instalado; o app e a CLI se encontram |
| `FrontWindowTests` | 4 | Uma janela do Earshot por vez entre processos, com nomes de objetos do kernel de teste |
| `SetupTests` | 4 | A primeira execução escreve os nomes dos falantes no idioma das reuniões |
| `SetupDownloadTests` | 14 | A primeira execução, com um download falso: as configurações só são salvas depois dele; falhas são ditas e tentadas de novo; o que fica guardado, o assistente e os idiomas viram as configurações certas; os textos do progresso, de cada falha e do banner dos arquivos que faltam |
| `AgentLinkTests` | 4 | O botão *Conectar* / *Desconectar* do Claude e do Codex, e o Claude conectado em um lugar só |
| `StateTests` | 4 | Como o arquivo de status é mostrado; as páginas que mostram o que muda (*Tarefas* e *Tarefas com IA* entre elas) se atualizam quando abertas |
| `AppsTests` | 6 | A página Apps: quais apps aparecem, nomes salvos e apagados, a chave, itens mais amplos ("steam"), `OnlyApps` |
| `TasksTests` | 11 | Uma verificação que não muda nada do que é mostrado mantém os cartões; as tarefas das reuniões recentes mostradas como cartões; o prompt é escrito no idioma das reuniões, seja qual for o do app; enviar abre o app escolhido com o prompt, copia-o e marca a tarefa como enviada; o segundo botão envia para o outro app; os botões seguem as configurações, o principal primeiro; uma ferramenta do usuário vira um botão que abre o link dela com o prompt; sem o app só o prompt é copiado; descartar e restaurar é salvo; desligada ela diz isso, e ligá-la é salvo; um projeto é salvo assim que tem um nome e uma pasta |

---

## Por dentro: como um erro de binding vira uma falha de teste

Um `{Binding Path=Titel}` errado no XAML não lança exceção: o WPF escreve uma linha numa trace source e não mostra
nada. O `ViewsTests.InLook` transforma essas linhas em falhas:

```csharp
private void InLook(ThemeChoice theme, AccentChoice accent, Action<Application> test) => app.Run(application =>
{
    var bindingErrors = new BindingErrors();
    System.Diagnostics.PresentationTraceSources.Refresh();
    System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
    System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
    try
    {
        ThemeService.Apply(application, new AppPreferences { Theme = theme, Accent = accent });
        test(application);
    }
    finally
    {
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
    }

    Assert.Empty(bindingErrors.Lines);
});
```

O `BindingErrors` é um `TraceListener` que guarda cada linha. Cada página é mostrada numa janela sem borda em
`Left = -10000` (fora da tela, fora da barra de tarefas, não ativada), diagramada, e o dispatcher é esvaziado até
`ApplicationIdle` para que os bindings adiados rodem antes das asserções.

---

## Como rodar os testes

```powershell
dotnet test                                   # everything (both projects)
dotnet test tests/Earshot.Tests               # one project
dotnet test --filter "FullyQualifiedName~Earshot.Tests.Updates"          # a namespace (folder)
dotnet test --filter "FullyQualifiedName~UpdateServiceTests"             # a class
dotnet test --filter "FullyQualifiedName~Rejects_a_download_whose_checksum_does_not_match"   # one test
dotnet test --filter "FullyQualifiedName~ViewsTests|FullyQualifiedName~ThemeTests"          # two classes
dotnet test --collect:"XPlat Code Coverage"   # with a coverage file (coverlet)
```

`--filter` usa a sintaxe de filtro do VSTest: `~` quer dizer "contém", `|` quer dizer "ou", `&` quer dizer "e".

Para rodar os testes com o modelo real:

```powershell
$env:EARSHOT_TEST_LLM_DIR = "$env:LOCALAPPDATA\Earshot\models"   # a folder with llama.cpp and the default model
dotnet test tests/Earshot.Tests --filter "FullyQualifiedName~LocalModelTests"
```

> ⚠️ **Atenção.** Alguns testes tocam a máquina, sempre com os seus próprios nomes: o Gerenciador de Credenciais
> (`EarshotTests.<random>/...`, removido no fim), portas de localhost (`FakeHttpServer`), objetos do kernel
> (`Local\Earshot.Test.<guid>`), um ícone perto do relógio e um atalho global (`Ctrl+Alt+Shift+F24`) por um momento, e
> os seus dispositivos de áudio reais (só leitura, nada é capturado). Uma exceção à regra dos nomes próprios: os
> testes de arquivos de tarefas escrevem só em pastas temporárias, mas rodam sem `EARSHOT_HOME`, então o `TaskStore`
> pega o mutex `Local\Earshot.Tasks` do Earshot instalado; no pior caso um espera pelo outro. Eles foram escritos para que o seu Earshot
> instalado continue gravando enquanto você os roda.

---

## E se...?

| Situação | O que acontece / o que fazer |
|---|---|
| Um teste do motor trava | O token de 30 segundos do harness o cancela; a falha diz `Gave up waiting for: <condition>` |
| Um teste falha antes de parar o motor | O `DisposeAsync` o para e esconde o erro do motor, para você ver a asserção do próprio teste |
| Um teste de CLI falha só na CI | Confira primeiro os códigos ANSI e a quebra de linhas (commits `f4e2434`, `7a1f5b2`); reproduza com `$env:GITHUB_ACTIONS = "true"` |
| Uma porta está ocupada durante a inicialização do `FakeHttpServer` | Ele tenta de novo com um listener novo até 10 vezes |
| Você acrescenta uma configuração | O `ConfigExampleTests` falha até o `config.example.json` listá-la com o seu padrão |
| Você acrescenta um texto ao app | O `LocalizationTests` falha até ele existir nos três idiomas com os mesmos placeholders |
| Você acrescenta um binding XAML com erro de digitação | O `ViewsTests` falha com a linha do erro de binding |
| Você atualiza o Whisper.net | O `AccuracyAndGpuTests.Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with` falha até o `CudaRuntime.Packages` ser atualizado (URL, hash, tamanho) |
| Você registra no log algo sobre uma tarefa encontrada | O `TaskDetectorTests.The_log_never_holds_what_was_said` falha se palavras da reunião (um título, uma citação) chegarem ao log |
| Você edita o `skills/analyze-meeting/SKILL.md` | A cópia embutida é recompilada a partir dele; o `SkillInstallTests` confere se elas batem, se a descrição cabe em todo agente e se o hash novo está em `SkillRemoveCommand.Published` |

---

## Autoavaliação

1. Por que o `Earshot.Tests` referencia o projeto *executável* `Earshot.Cli`?
   <details><summary>Resposta</summary>Para alcançar as classes <code>internal</code> dele, e para que o <code>earshot.exe</code> seja compilado na saída dos testes, onde o <code>CliRunner</code> o inicia como um processo de verdade.</details>
2. O que exatamente o `EngineHarness.WaitForPolls(1)` espera, e por que o `+ 1`?
   <details><summary>Resposta</summary>Até o motor ter completado uma verificação inteira a partir de agora. Uma verificação lê o microfone primeiro e age depois, então ver a leitura seguinte começar prova que a verificação anterior terminou de agir.</details>
3. Quais três coisas tornam o `CliRunner` seguro para rodar enquanto o Earshot real está gravando?
   <details><summary>Resposta</summary><code>EARSHOT_HOME</code> apontando para uma pasta temporária (dados próprios, nomes de objetos do kernel próprios, prefixo de cofre próprio), <code>EARSHOT_CONFIG</code> removida e um <code>EARSHOT_STARTUP_NAME</code> único.</details>
4. Por que um teste de WPF não pode simplesmente criar uma `Window` dentro de um `[Fact]`?
   <details><summary>Resposta</summary>O xUnit roda em threads MTA do thread pool, sem dispatcher; o WPF precisa de uma thread STA rodando um dispatcher, e um processo só pode ter uma <code>Application</code>. O <code>WpfApp</code> fornece essa thread e essa aplicação.</details>
5. Como um erro de digitação num binding do WPF faz um teste falhar, já que o WPF nunca lança exceção por isso?
   <details><summary>Resposta</summary>O <code>InLook</code> conecta um <code>TraceListener</code> à <code>PresentationTraceSources.DataBindingSource</code> no nível Error e afirma que ele não coletou nenhuma linha.</details>
6. Por que `LocalizationTests`, `StateTests` e outros compartilham a coleção `"Language"`?
   <details><summary>Resposta</summary>Todos dependem do idioma atual do app, um estático; na mesma coleção, eles nunca rodam ao mesmo tempo.</details>
7. Como os `ApiDetailsTests` provam que a chave só vai para o host do provedor, se o pedido na verdade chega em localhost?
   <details><summary>Resposta</summary>O handler <code>Guard</code> confere a URI original do SDK (HTTPS, host permitido, porta padrão) e só então a reescreve para o servidor falso. Um pedido que chega ao servidor falso, portanto, foi endereçado a um host permitido.</details>

📚 Para ir mais fundo:
[xUnit: contexto compartilhado (fixtures, coleções)](https://xunit.net/docs/shared-context) ·
[xUnit: rodando testes em paralelo](https://xunit.net/docs/running-tests-in-parallel) ·
[Sintaxe de filtro do `dotnet test`](https://learn.microsoft.com/dotnet/core/testing/selective-unit-tests) ·
[Testes com o Spectre.Console](https://spectreconsole.net/cli/unit-testing) ·
[Modelo de threads do WPF](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/threading-model)
