# Testes automatizados

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um teste automatizado é um pequeno programa que roda um pedaço do seu código com entradas
> conhecidas e confere o resultado, para que uma máquina possa dizer, em segundos e depois de cada mudança, se o
> código ainda faz o que deveria.

## O problema que resolve

O Earshot tem centenas de regras: "uma reunião com menos de 60 s é descartada", "`steam` não pode esconder o
Teams", "uma transcrição que falhou é tentada de novo 3 vezes", "uma desinstalação devolve o PATH exatamente como
era". Cada mudança arrisca quebrar uma delas em silêncio. Conferi-las à mão levaria horas, exigiria uma reunião de
verdade, um microfone, uma GPU... e não seria feito antes de cada uma das muitas releases (versões publicadas) do
dia.

Os testes automatizados transformam cada regra em código que roda no CI a cada push. Como todo push verde para a
`main` é **publicado automaticamente** ([CI e release](../05-operations/02-ci-and-release.md)), a suíte de testes é a
única coisa entre um erro e o PC de todos os usuários.

## Analogia

> 💡 **Analogia.** Os testes são o checklist que um piloto passa antes de cada voo. Cada item é rápido e
> específico ("flaps: posicionados"), e o avião não decola até todos estarem verdes. Ninguém confia na memória do
> piloto no lugar disso. A analogia falha na cobertura: um checklist de pré-voo é fixo, enquanto uma suíte de testes
> cresce a cada bug encontrado — uma boa correção de bug chega junto com o teste que o teria pegado.

## Como funciona

### Anatomia: Arrange, Act, Assert

Todo teste faz três coisas: prepara (Arrange), age (Act) e confere (Assert). Um teste real do Earshot
([`DetectionTests`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs)):

```csharp
[Fact]
public void Steam_in_the_ignore_list_does_not_hide_teams()
{
    // Arrange: apps as Windows reports them, and a tracker that ignores "steam" and "whatsapp"
    var newTeams = MicUsage.FromRegistryKey(@"C:#Program Files#WindowsApps#MSTeams_26304.1210.5430.7982_x64__8wekyb3d8bbwe#ms-teams.exe", false);
    var game = MicUsage.FromRegistryKey(@"E:#Steam#steamapps#common#Left 4 Dead 2#left4dead2.exe", false);
    var steamHelper = MicUsage.FromRegistryKey(@"C:#Program Files (x86)#Steam#bin#cef#cef.win64#steamwebhelper.exe", false);
    var tracker = new MicActivityTracker(["steam", "whatsapp"], [], TimeSpan.FromSeconds(20), null);

    // Act + Assert
    Assert.True(tracker.IsRelevant(newTeams));
    Assert.True(tracker.IsRelevant(Teams));
    Assert.False(tracker.IsRelevant(game));
    Assert.False(tracker.IsRelevant(steamHelper));
    // ...
}
```

(Os comentários foram acrescentados aqui.) O nome é uma frase que descreve o comportamento; quando o teste falha,
o nome sozinho já diz o que quebrou. Este foi adicionado junto com a correção no commit `e4925b2` ("Stop 'steam'
from hiding Teams").

### xUnit: o framework que o Earshot usa

O **xUnit** (versão 2.9.3 aqui) encontra e roda os testes. O vocabulário:

| Conceito do xUnit | Significado | Exemplo no Earshot |
|---|---|---|
| `[Fact]` | Um teste sem parâmetros | O teste acima |
| `[Theory]` + `[InlineData(...)]` | O mesmo teste, uma vez por linha de dados | Abaixo |
| `Assert.Equal/True/Throws...` | Uma verificação; se falha, lança uma exceção e o teste falha | `Assert.Equal(expected, ...)` |
| Classe de teste | Uma classe comum; **uma nova instância por teste**, então os campos nunca vazam entre testes | `DurationsTests` |
| `IDisposable` na classe | Limpeza depois de cada teste | Classes que usam um `TempDirectory` |
| Class fixture (`IClassFixture<T>`) | Um objeto compartilhado por todos os testes de uma classe | O `WpfApp` do WPF |
| Coleção (`[Collection("Name")]`) | Testes da mesma coleção nunca rodam em paralelo | `[Collection("Language")]` para testes que mudam o idioma global da interface |
| Paralelismo | Por padrão, **classes diferentes rodam em paralelo**; os testes dentro de uma classe rodam um depois do outro | Por que estado compartilhado precisa de coleções |

Uma theory, de [`DurationsTests`](../../../../tests/Earshot.Tests/DurationsTests.cs):

```csharp
[Theory]
[InlineData(0, "00:00")]
[InlineData(59, "00:59")]
[InlineData(61, "01:01")]
[InlineData(3599, "59:59")]
[InlineData(3600, "1:00:00")]
[InlineData(3723, "1:02:03")]
[InlineData(25 * 3600 + 61, "25:01:01")] // the hours keep counting past a day
[InlineData(-65, "01:05")] // a clock that moved back
public void A_length_reads_in_minutes_and_hours(int seconds, string expected) =>
    Assert.Equal(expected, Durations.Short(TimeSpan.FromSeconds(seconds)));
```

Oito casos, um método. As duas últimas linhas documentam casos-limite que quem lê `Durations.Short` talvez não
adivinhasse.

### Tipos de teste

```mermaid
flowchart TB
    U["Testes de unidade<br/>uma classe, em memória, milissegundos<br/>ex.: Durations, EchoFilter, ContainsWord"]
    I["Testes de integração<br/>várias classes reais juntas, arquivos temporários, fakes nas bordas<br/>ex.: RecordingEngine com um FakeMicSource"]
    E["Testes de ponta a ponta<br/>o earshot.exe real como processo<br/>ex.: comandos do CliRunner; o teste do instalador no CI"]
    U --> I --> E
```

Quanto mais alto, mais realista e mais lento. Uma suíte saudável tem muitos testes de unidade e menos testes,
escolhidos com cuidado, nos níveis acima. O Earshot tem os três: funções puras testadas diretamente, o motor de
gravação rodando com entradas falsas e a linha de comando real iniciada como processo num ambiente isolado
(sandbox) ([Testes](../04-tests/01-tests.md)).

### Dublês de teste: fakes nas bordas

Código que conversa com hardware (microfone, GPU), com a rede ou com o relógio não pode ser testado de forma
confiável do jeito que está. A técnica: o código de produção depende de uma **interface**, e o teste passa um
**dublê** (test double) que se comporta conforme o roteiro.

| Dublê | O que é | Exemplo no Earshot |
|---|---|---|
| **Fake** | Uma implementação simplificada que funciona | `FakeMicSource`: "os apps que usam o microfone: o que o teste definir"; `FakeRecorder` escreve um segundo de silêncio por faixa |
| **Stub** | Devolve respostas prontas | `ScriptedTranscriber` devolve os segmentos que o teste roteirizou em vez de rodar o Whisper |
| **Servidor fake** | Um servidor HTTP de verdade no localhost | `FakeHttpServer` faz o papel de um provedor de IA |
| **Mock** | Um dublê que também registra e verifica as chamadas | Não é usado: o Earshot não tem biblioteca de mocks; os fakes contam as chamadas eles mesmos (`FakeMicSource.Polls`) |

```csharp
/// <summary>The apps using the microphone: whatever the test sets.</summary>
internal sealed class FakeMicSource : IMicUsageSource
{
    private int _polls;

    public volatile IReadOnlyList<MicUsage> Active = [];

    /// <summary>How many times the engine has looked at the microphone: once at the start of each of its polls.</summary>
    public int Polls => Volatile.Read(ref _polls);

    public IReadOnlyList<MicUsage> GetActive()
    {
        Interlocked.Increment(ref _polls);
        return Active;
    }
}
```

Um teste define `Active = [Teams]`, espera a próxima verificação periódica do motor e confere que uma sessão
começou. Sem microfone, sem Teams.

### Regras que tornam uma suíte confiável

| Regra | Como o Earshot a segue |
|---|---|
| **Determinística**: o mesmo resultado em toda execução | Só áudio sintético (`AudioFactory`), relógios e fontes falsos; espera por condições (`WaitUntil`, `WaitForPolls`) em vez de pausas fixas |
| **Isolada**: nenhum teste depende de outro nem da máquina | Um `TempDirectory` por teste; sandboxes de `EARSHOT_HOME` para a CLI; logs redirecionados por um `[ModuleInitializer]` |
| **Segura**: nunca mexe nos dados reais de quem desenvolve | CONTRIBUTING: "Tests must not need a microphone, a GPU, the network or real meetings." Nomes próprios de objetos do kernel, prefixo próprio no Gerenciador de Credenciais |
| **Rápida** | Centenas de testes num único `dotnet test`; os testes lentos com modelo real são opcionais (`[LocalModelFact]`) |
| **Falha de forma visível** | Erros de binding do WPF viram falhas de teste ([Testes](../04-tests/01-tests.md)) |

### Rodando os testes

`dotnet test` compila os projetos de teste, descobre os testes por meio do **adaptador de testes**
(`xunit.runner.visualstudio`) e do **host de testes** (`Microsoft.NET.Test.Sdk`), roda-os e gera o relatório.
Filtros selecionam um subconjunto:

```powershell
dotnet test --filter "FullyQualifiedName~DurationsTests"
dotnet test --filter "DisplayName~steam"
```

## Onde aparece no Earshot

| Lugar | Papel |
|---|---|
| [`tests/Earshot.Tests`](../../../../tests/Earshot.Tests) | Testes do Core e da CLI: unidade, integração do motor, CLI de ponta a ponta |
| [`tests/Earshot.App.Tests`](../../../../tests/Earshot.App.Tests) | Testes do app WPF: view-models, views numa thread STA, localização |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | xUnit 2.9.3, o SDK de testes, coverlet, Spectre.Console.Testing |
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml), [`release.yml`](../../../../.github/workflows/release.yml) | `dotnet test` em todo push, PR e release |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Um teste de ponta a ponta do instalador, fora do xUnit |
| `CONTRIBUTING.md`, template de PR | "Add or update tests for behavior changes"; "`dotnet test` passes" |
| [Testes](../04-tests/01-tests.md) | O catálogo completo dos testes do Earshot |

## 🧪 Experimente

Rode uma classe pequena e veja as linhas da theory como resultados separados (os testes usam pastas temporárias e
dados sintéticos, então não mexem no seu Earshot; a classe `DurationsTests` não mexe em nada):

```powershell
cd D:\path\to\earshot     # your clone
dotnet test tests/Earshot.Tests --filter "FullyQualifiedName~DurationsTests" --logger "console;verbosity=normal"
```

Depois quebre de propósito: troque `"00:59"` por `"00:58"` num `InlineData`, rode de novo, leia a mensagem de falha
(esperado vs. obtido e os valores da linha) e desfaça a mudança.

## Para ir mais fundo

- 📚 [Testes de unidade no .NET](https://learn.microsoft.com/dotnet/core/testing/)
- 📚 [Boas práticas de testes de unidade](https://learn.microsoft.com/dotnet/core/testing/unit-testing-best-practices)
- 📚 [Documentação do xUnit.net](https://xunit.net/) · [Rodando testes em paralelo](https://xunit.net/docs/running-tests-in-parallel) · [Contexto compartilhado (fixtures, coleções)](https://xunit.net/docs/shared-context)
- 📚 [`dotnet test` e filtros](https://learn.microsoft.com/dotnet/core/testing/selective-unit-tests)
- 📚 Martin Fowler, [Test doubles](https://martinfowler.com/bliki/TestDouble.html)
- Nesta wiki: [Testes](../04-tests/01-tests.md), [GitHub Actions](github-actions.md).

## Autoavaliação

1. Quais são as três partes de um teste, e onde elas estão em `Steam_in_the_ignore_list_does_not_hide_teams`?
   <details><summary>Resposta</summary>Arrange (montar os usos de apps e o tracker), Act (chamar <code>IsRelevant</code>) e Assert (<code>Assert.True/False</code>). Aqui, act e assert dividem as mesmas linhas.</details>
2. Quando você usaria uma `[Theory]` em vez de vários `[Fact]`s?
   <details><summary>Resposta</summary>Quando o mesmo comportamento é conferido com entradas e saídas esperadas diferentes, como as oito linhas de duração.</details>
3. Por que o xUnit cria uma nova instância da classe de teste para cada teste?
   <details><summary>Resposta</summary>Para que nenhum estado de campo vaze de um teste para o próximo; cada teste começa limpo.</details>
4. Duas classes de teste mudam o idioma global do app. O que pode dar errado, e qual é a solução?
   <details><summary>Resposta</summary>As classes rodam em paralelo, então uma poderia ver o idioma da outra no meio do teste. Colocar as duas na mesma <code>[Collection]</code> faz com que rodem uma de cada vez.</details>
5. Qual a diferença entre um fake e um mock?
   <details><summary>Resposta</summary>Um fake é uma implementação simplificada que funciona; um mock também registra as chamadas e verifica expectativas sobre elas. O Earshot usa fakes (e conta as chamadas neles quando precisa).</details>
6. Por que a suíte de testes é mais importante para o Earshot do que para um projeto com releases manuais?
   <details><summary>Resposta</summary>Todo push verde para a <code>main</code> é publicado e instalado automaticamente; os testes são a única barreira.</details>
