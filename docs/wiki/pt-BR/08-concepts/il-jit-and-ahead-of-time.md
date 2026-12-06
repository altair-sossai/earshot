# IL, JIT e compilação ahead-of-time

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o C# é compilado para uma linguagem intermediária (IL) que o runtime do .NET transforma em
> código de máquina **enquanto o programa roda** (JIT), a menos que parte desse trabalho tenha sido feita **antes**,
> na hora de publicar (ReadyToRun, ou por completo com o Native AOT).

## O problema que resolve

Uma CPU só roda o seu próprio código de máquina (instruções x64 nos PCs do Earshot). Compilar o C# direto para x64
amarraria cada DLL a uma CPU e a um sistema operacional, e perderia os metadados ricos que o .NET usa para reflexão,
generics e verificações de segurança. Por isso o .NET divide a compilação em duas:

1. **O `csc` (o compilador de C#)** transforma o código-fonte em **IL** (Intermediate Language, também chamada de
   CIL ou MSIL): um bytecode portátil, baseado em pilha, mais metadados (tipos, métodos, atributos), guardados em
   arquivos `.dll`.
2. **O JIT (compilador just-in-time)**, dentro do runtime, transforma a IL de cada método em código de máquina **na
   primeira vez em que aquele método é chamado**, na máquina do usuário.

O preço é o **tempo de inicialização**: antes de a primeira linha do `Main` fazer algo útil, centenas de métodos
precisam ser compilados pelo JIT. Para um comando como `earshot status`, que roda por uma fração de segundo, esse
preço é a maior parte da execução. A compilação ahead-of-time (AOT, antecipada) leva esse trabalho para a hora de
publicar.

## Analogia

> 💡 **Analogia.** A IL é uma receita escrita numa língua universal de cozinha. O JIT é um tradutor ao lado do
> cozinheiro, que traduz cada passo da receita na primeira vez que ele é necessário (depois o cozinheiro se lembra).
> O **ReadyToRun** é entregar ao cozinheiro uma cópia já traduzida das receitas mais comuns, mantendo a versão
> universal para o caso de algo não servir nesta cozinha. O **Native AOT** traduz o livro inteiro antes e joga fora a
> versão universal: é o mais rápido para começar, mas nenhuma receita nova pode ser improvisada depois (sem geração
> de código em tempo de execução). A analogia falha na qualidade: o tradutor pode depois produzir uma tradução
> *melhor* de uma receita feita muitas vezes (compilação em camadas), o que uma cópia já traduzida não consegue.

## Como funciona

### Do código-fonte ao código em execução

```mermaid
flowchart LR
    CS["Código-fonte C#"] -->|"csc (build)"| IL["IL + metadados<br/>(Earshot.Core.dll)"]
    IL -->|"crossgen (publish, ReadyToRun)"| R2R["IL + metadados<br/>+ código x64 pré-compilado"]
    IL -->|"ILC (publish, Native AOT)"| NAT["um único exe nativo<br/>sem IL, sem JIT"]
    IL -->|"JIT na primeira chamada (em execução)"| MC["código x64 na memória"]
    R2R -->|"usa o código pré-compilado;<br/>JIT só no que falta"| MC
```

### Compilação em camadas (tiered compilation)

O JIT moderno do .NET tem **camadas** (tiers):

| Camada | Quando | Qualidade |
|---|---|---|
| Código ReadyToRun (se houver) | Usado diretamente na primeira chamada | Bom, mas genérico (não sabe nada desta execução) |
| Tier 0 | Primeira chamada de um método sem código R2R | Compilado rápido, pouca otimização |
| Tier 1 | Depois que um método foi chamado muitas vezes (cerca de 30 chamadas) ou tem laços muito executados | Totalmente otimizado, pode usar informações da execução (Dynamic PGO) |

Então o código R2R não é o fim: os métodos mais usados são recompilados no tier 1 em segundo plano. O ReadyToRun só
precisa ser *bom o bastante para começar rápido*.

### ReadyToRun (R2R)

`<PublishReadyToRun>true</PublishReadyToRun>` roda o **crossgen** na hora de publicar. Cada DLL mantém a sua IL e os
seus metadados e ganha uma seção de código nativo pré-compilado. Em tempo de execução:

- o runtime usa esse código quando ele é válido (mesma família de versão do runtime, mesma arquitetura de CPU);
- caso contrário, ele o ignora e compila a IL pelo JIT, então o R2R nunca pode quebrar um programa, só deixar de
  acelerá-lo;
- parte do código nunca é pré-compilada (certas instanciações de generics entre assemblies, código dinâmico) e
  passa pelo JIT como de costume.

Custos: arquivos maiores (código nativo + IL) e publicações mais demoradas.

### Native AOT

`<PublishAot>true</PublishAot>` compila o programa inteiro, e as partes do .NET que ele usa, num único executável
nativo. Sem JIT, sem IL. A inicialização é a mais rápida, e o arquivo muitas vezes é pequeno. Mas **tudo precisa ser
conhecido na hora de publicar**: nada de carregar assemblies em tempo de execução, reflexão limitada, nada de
`System.Reflection.Emit`. Vários frameworks não são compatíveis, incluindo o **Windows Forms e o WPF**.

### As escolhas do Earshot, com números reais

De [`src/Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) (commit `8bab678`,
"published with ReadyToRun (except the AI providers' SDKs), so a command starts about four times faster", publicado
com ReadyToRun, exceto os SDKs dos provedores de IA, para que um comando inicie cerca de quatro vezes mais rápido):

```xml
<!-- ReadyToRun (-p:EarshotReadyToRun=false turns it off): code compiled ahead of time, so a command starts in
     ~110 ms instead of ~400 ms (measured: "earshot status" 465 -> 114 ms). Trimming rewrites .NET's own
     assemblies and drops the code they ship precompiled; this puts it back, and adds Earshot's, Spectre's...
     The AI providers' SDKs are left out: they are large (+46 MB) and only run when a meeting's details are
     written through an API. The file grows from ~61 MB to ~79 MB. Native AOT is not possible: the tray icon is
     Windows Forms, and the app is WPF, neither of which supports it. -->
<PropertyGroup Condition="'$(EarshotReadyToRun)' != 'false'">
  <PublishReadyToRun>true</PublishReadyToRun>
</PropertyGroup>

<ItemGroup Condition="'$(EarshotReadyToRun)' != 'false'">
  <PublishReadyToRunExclude Include="Anthropic.dll;OpenAI.dll;Google.GenAI.dll;System.ClientModel.dll" />
  <PublishReadyToRunExclude Include="Microsoft.Extensions.AI.Abstractions.dll;Microsoft.Extensions.AI.OpenAI.dll" />
</ItemGroup>
```

O que isso ensina:

| Fato | Lição |
|---|---|
| `earshot status`: 465 ms → 114 ms | Num comando curto, o tempo de JIT domina; o R2R remove a maior parte dele |
| "Trimming rewrites .NET's own assemblies and drops the code they ship precompiled" (o trimming reescreve os assemblies do próprio .NET e descarta o código que eles trazem pré-compilado) | As DLLs do próprio .NET da Microsoft já vêm compiladas com R2R. O [trimming](../02-fundamentals/06-dotnet-publishing.md) as reescreve e perde isso, então um app com trimming e sem `PublishReadyToRun` inicia mais devagar do que um sem trimming; esta configuração devolve o que foi perdido |
| SDKs de IA excluídos: acrescentariam 46 MB | O R2R é uma troca entre tamanho e velocidade; pule o código que raramente roda |
| ~61 MB → ~79 MB | O custo no download single-file (arquivo único) |
| Native AOT impossível | WinForms (ícone perto do relógio) e WPF (app) |
| `earshot-app.exe` não tem configuração de R2R | O app é uma janela que fica aberta por muito tempo; a inicialização dele é menos crítica *(motivo deduzido: o arquivo de projeto não dá nenhum)* |

## Onde aparece no Earshot

| Lugar | O que faz |
|---|---|
| [`Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | `PublishReadyToRun`, exclusões, a chave `EarshotReadyToRun` |
| [`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj) | Arquivo único, self-contained (autocontido), **sem** R2R |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `Deterministic`, `DebugType embedded`: a IL e as informações de depuração dela, iguais em todo build |
| [`.NET publishing`](../02-fundamentals/06-dotnet-publishing.md) | Trimming, arquivo único e R2R juntos |
| [Build e publicação](../05-operations/01-build-and-publish.md) | Como desligar o R2R ao publicar (`-p:EarshotReadyToRun=false`) |

## 🧪 Experimente

Meça a parte do JIT num comando curto com o `earshot.exe` **real instalado**, numa pasta de dados descartável (nada
do Earshot real é lido ou escrito):

```powershell
$env:EARSHOT_HOME = Join-Path $env:TEMP "earshot-jit-demo"
$exe = (Get-Command earshot).Source

# Warm the disk cache once, then measure with ReadyToRun code (the default)
& $exe --version | Out-Null
(Measure-Command { & $exe --version }).TotalMilliseconds

# Same command, telling the runtime to ignore precompiled code: everything is JIT-compiled
$env:DOTNET_ReadyToRun = 0
(Measure-Command { & $exe --version }).TotalMilliseconds

Remove-Item Env:DOTNET_ReadyToRun, Env:EARSHOT_HOME
```

O segundo número deve ser claramente maior. Os valores exatos dependem do seu PC *(os 465 → 114 ms do arquivo de
projeto foram medidos com `earshot status`)*. `DOTNET_ReadyToRun=0` afeta só os processos iniciados a partir daquele
terminal.

Quer ver o JIT trabalhando no seu próprio código? Um programa C# baseado em arquivo (`dotnet run app.cs`, .NET 10+):

```csharp
// app.cs
using System.Diagnostics;
static long Work(int n) { long s = 0; for (var i = 0; i < n; i++) s += i % 7; return s; }
for (var round = 1; round <= 5; round++)
{
    var sw = Stopwatch.StartNew();
    Work(1_000_000);
    Console.WriteLine($"round {round}: {sw.Elapsed.TotalMilliseconds:0.000} ms");
}
```

A primeira rodada inclui a compilação de `Work`; as rodadas seguintes rodam código já compilado (e, em algum
momento, de tier 1).

## Para ir mais fundo

- 📚 [Processo de execução gerenciada (IL, JIT)](https://learn.microsoft.com/dotnet/standard/managed-execution-process)
- 📚 [Compilação ReadyToRun](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
- 📚 [Compilação em camadas](https://learn.microsoft.com/dotnet/core/runtime-config/compilation)
- 📚 [Implantação com Native AOT e as suas limitações](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)
- 📚 [Trimming e a sua interação com o R2R](https://learn.microsoft.com/dotnet/core/deploying/trimming/trim-self-contained)
- Nesta wiki: [Publicação no .NET](../02-fundamentals/06-dotnet-publishing.md).

## Autoavaliação

1. O que uma `.dll` gerada por `dotnet build` contém: código de máquina ou IL?
   <details><summary>Resposta</summary>IL mais metadados. O código de máquina é produzido pelo JIT em tempo de execução (ou acrescentado pelo ReadyToRun na hora de publicar).</details>
2. Por que o ReadyToRun nunca pode fazer um programa falhar, só deixar de torná-lo mais rápido?
   <details><summary>Resposta</summary>A IL continua no arquivo; quando o código pré-compilado não pode ser usado, o runtime compila a IL pelo JIT como de costume.</details>
3. Por que o trimming tornou uma configuração de ReadyToRun mais importante para o Earshot?
   <details><summary>Resposta</summary>Os assemblies do próprio .NET vêm pré-compilados; o trimming os reescreve e descarta esse código, então, sem <code>PublishReadyToRun</code>, o app com trimming compilaria pelo JIT até o código do framework na inicialização.</details>
4. Por que os assemblies dos SDKs de IA são excluídos do ReadyToRun?
   <details><summary>Resposta</summary>Eles acrescentariam cerca de 46 MB e só rodam quando os detalhes de uma reunião são escritos por meio de uma API, não na inicialização de todo comando.</details>
5. Por que o Earshot não pode usar Native AOT?
   <details><summary>Resposta</summary>O ícone perto do relógio usa Windows Forms e o app usa WPF; nenhum dos dois suporta Native AOT.</details>
6. Se o código R2R é usado na primeira chamada, por que a compilação em camadas ainda é útil?
   <details><summary>Resposta</summary>O código R2R é genérico. Os métodos que rodam com frequência são recompilados no tier 1 com otimização completa e dados de perfil da execução.</details>
