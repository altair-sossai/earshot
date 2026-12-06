# Versionamento semântico

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o versionamento semântico (SemVer) escreve uma versão como `MAJOR.MINOR.PATCH`, opcionalmente
> seguida de `-prerelease` e `+build`, para que tanto pessoas quanto programas consigam dizer qual de duas versões é
> mais nova e, mais ou menos, o tamanho da mudança.

## O problema que resolve

Um programa que se atualiza sozinho precisa responder a uma pergunta muitas vezes por dia: "a versão no servidor é
mais nova que a minha?". Com nomes de versão livres ("Earshot Dezembro", "v2-final-corrigida") um programa não
consegue responder. Com números consegue, mas só se todos concordarem sobre o que os números significam e como
compará-los.

Compará-los também é menos óbvio do que parece. Como **texto**, `"0.1.10"` é *menor* que `"0.1.9"` (porque o
caractere `1` vem antes do `9` na ordenação). Como **versões**, `0.1.10` é mais nova. Um programa precisa comparar as
partes como números, uma a uma.

## Analogia

> 💡 **Analogia.** Edições de um livro. O número *major* é uma nova edição com capítulos reescritos (anotações antigas
> podem não bater mais com os números das páginas). O número *minor* é uma reimpressão com um capítulo a mais
> (anotações antigas continuam funcionando). O número *patch* é uma reimpressão que só corrige erros de digitação. Um
> "exemplar de divulgação" (prerelease) é impresso antes da edição de verdade e vem antes dela, mesmo tendo o mesmo
> número de edição.
>
> Onde a analogia falha: livros não se comparam sozinhos. Programas sim, e o SemVer tem regras precisas para os
> exemplares de divulgação (`1.0.0-alpha < 1.0.0-alpha.1 < 1.0.0-beta < 1.0.0`) que um programa simples pode não
> seguir; o Earshot é um deles (veja abaixo).

## Como funciona

A [especificação SemVer 2.0.0](https://semver.org/) diz:

```
MAJOR.MINOR.PATCH[-PRERELEASE][+BUILD]
  1  .  2  .  3   -beta.1      +sha.5114f85
```

| Parte | Incremente quando... |
|---|---|
| `MAJOR` | você faz mudanças incompatíveis |
| `MINOR` | você acrescenta funcionalidade de forma compatível com o que existia |
| `PATCH` | você faz correções de bugs compatíveis com o que existia |
| `-PRERELEASE` | (opcional) a versão ainda não é estável: `-alpha`, `-beta.2`, `-rc.1` |
| `+BUILD` | (opcional) metadados de build, como um id de commit; **ignorados** na comparação |

Regras de comparação:

1. Compare `MAJOR`, depois `MINOR`, depois `PATCH`, **como números**: `0.1.9 < 0.1.10 < 0.2.0 < 1.0.0`.
2. Se forem iguais, uma versão **com** prerelease é **menor** que a versão sem: `1.2.3-beta < 1.2.3`.
3. Duas prereleases são comparadas identificador por identificador: `1.2.3-beta.2 < 1.2.3-beta.10 < 1.2.3-rc.1`.
4. Os metadados de build nunca mudam a ordem: `1.2.3+abc` é igual a `1.2.3+def`.

Antes da `1.0.0`, o SemVer diz que "qualquer coisa pode mudar a qualquer momento". As versões `0.1.x` do Earshot estão
nessa fase: os números sobem a cada release, sem promessa de compatibilidade.

### Como o Earshot compara versões

O Earshot **não** implementa a comparação SemVer completa. Ele converte uma tag em `System.Version` (que tem até
quatro partes numéricas: major, minor, build, revision) depois de cortar qualquer sufixo:

```csharp
var text = value.Trim().TrimStart('v', 'V');
var end = text.IndexOfAny(['+', '-']);
if (end >= 0)
{
    text = text[..end];
}

if (!System.Version.TryParse(text, out var parsed))
{
    return false;
}
```

(do [`AppInfo.TryParseVersion`](../03-modules/core-shared.md#appinfo))

Um exemplo completo com a seleção de atualização (`UpdateService.SelectUpdate`, que fica com a release cuja versão é
estritamente maior que a nossa e que a de qualquer outra candidata):

| A nossa versão | Tag da release | Interpretada | Oferecida? | O SemVer completo diria |
|---|---|---|---|---|
| `0.1.35` | `v0.1.36` | `0.1.36` | sim | mais nova: sim |
| `0.1.9` | `v0.1.10` | `0.1.10` | sim (comparação numérica) | sim |
| `0.1.35` | `v0.1.35` | `0.1.35` | não (iguais) | não |
| `0.1.35` | `v0.2.0-beta.1` (prereleases ligadas) | `0.2.0` | sim | sim |
| `0.2.0-beta.1` | `v0.2.0` (prereleases ligadas) | `0.2.0` | **não** (iguais) | **sim**: `0.2.0` é mais nova que a sua beta |
| `0.2.0-beta.1` | `v0.2.0-beta.2` (prereleases ligadas) | `0.2.0` | **não** (iguais) | **sim** |

As duas últimas linhas mostram o preço da simplificação: um usuário que optou por prereleases e instalou uma beta não
é levado para a release final do mesmo número, nem para a próxima beta, até que um número *maior* seja publicado. Com
as configurações padrão (`Updates.IncludePrereleases = false`), o Earshot pede ao GitHub só o `releases/latest`, que
nunca devolve uma prerelease, então os usuários da versão estável nunca topam com esse caso.

> ⚠️ **Atenção.** O `System.Version` trata uma parte ausente como `-1`: `new Version("1.2") < new Version("1.2.0")`.
> O workflow de release do Earshot só aceita tags de três partes, então ele nunca compara uma versão de duas partes
> com uma de três.

### De onde vem o número da versão

```mermaid
flowchart LR
    T["git tag v0.1.35"] --> W["release.yml: confere ^v[0-9]+\.[0-9]+\.[0-9]+(-...)?$"]
    W --> B["dotnet publish -p:Version=0.1.35"]
    B --> A["[assembly: AssemblyInformationalVersion(0.1.35)]"]
    A --> I["AppInfo.Version = 0.1.35"]
    W --> R["release do GitHub v0.1.35<br/>(--prerelease se a tag tem '-')"]
    R --> U["UpdateService lê tag_name"]
```

- A tag é a única fonte da verdade. O `release.yml` a valida com `^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$`, tira
  o `v` e passa o resto como a `Version` do MSBuild.
- Uma tag com `-` cria uma *prerelease* no GitHub (`gh release create ... --prerelease`).
- O SDK escreve a versão no assembly; o `AppInfo.ReadVersion` a lê de volta e descarta qualquer `+build`.
- Um build local que não recebe versão informa `0.1.0` (`Directory.Build.props`).
- Depois que a CI passa na `main`, o `auto-release.yml` pega a maior tag `vX.Y.Z`, soma 1 ao número de patch
  (`v0.1.35` → `v0.1.36`; `v0.1.0` quando não há nenhuma), faz push da tag e chama o `release.yml` com ela; veja
  [CI e release](../05-operations/02-ci-and-release.md).

## Onde aparece no Earshot

| Classe / arquivo | O que faz com versões | Link |
|---|---|---|
| `AppInfo.Version` / `ParsedVersion` | Lê a versão informativa do assembly, sem `+build`; interpreta-a | [Auxiliares compartilhados](../03-modules/core-shared.md#appinfo) |
| `AppInfo.TryParseVersion` | `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abc` → `System.Version(1, 2, 3)` | [Auxiliares compartilhados](../03-modules/core-shared.md#appinfo) |
| `UpdateService.SelectUpdate` | Pula rascunhos, prereleases (a menos que o usuário tenha optado por elas) e tags que não se deixam interpretar; fica com a maior versão acima da nossa | [Atualizações](../03-modules/core-updates.md#selectupdate--escolhendo-a-release) |
| `UpdateService.CreateClient` | Envia `User-Agent: Earshot/<version>` | [Atualizações](../03-modules/core-updates.md) |
| `AppUpdater.AppOnDiskIsNewer`, `DashboardWindow.IsOutdated` | Reabrem uma janela quando o gravador informa uma versão maior | [Atualizações](../03-modules/core-updates.md#3-pelo-app) |
| `release.yml` | Valida o formato da tag, define a `Version`, marca as prereleases | [CI e release](../05-operations/02-ci-and-release.md) |
| `Directory.Build.props` | Padrão `0.1.0`; nenhum commit do git acrescentado à versão informativa | [Build e publicação](../05-operations/01-build-and-publish.md) |

## 🧪 Experimente

Veja por que a comparação de texto está errada e como o `System.Version` e o parser do Earshot se comportam. Salve
como `ver.cs` e rode `dotnet run ver.cs` (.NET 10 ou posterior):

```csharp
Console.WriteLine(string.Compare("0.1.10", "0.1.9", StringComparison.Ordinal) < 0); // True: as text, 10 < 9
Console.WriteLine(new Version("0.1.10") > new Version("0.1.9"));                    // True: as versions
Console.WriteLine(new Version("1.2") < new Version("1.2.0"));                         // True: missing part = -1

static Version? Parse(string tag)
{
    var text = tag.Trim().TrimStart('v', 'V');
    var end = text.IndexOfAny(['+', '-']);
    if (end >= 0) text = text[..end];
    return Version.TryParse(text, out var v) ? v : null;
}

foreach (var tag in new[] { "v0.1.35", "0.2.0-beta.1", "0.2.0+abc", "garbage" })
{
    Console.WriteLine($"{tag,-14} -> {Parse(tag)?.ToString() ?? "(not a version)"}");
}

Console.WriteLine(Parse("0.2.0-beta.1") == Parse("0.2.0")); // True in Earshot; full SemVer says beta < final
```

Confira qual versão um Earshot instalado informa (não começa a gravar):

```powershell
earshot --version
```

## Para ir mais fundo

- 📚 [Semantic Versioning 2.0.0](https://semver.org/) — a especificação, com as regras de precedência na seção 11.
- 📚 [`System.Version` (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.version) — quatro partes,
  comparação, `-1` para partes indefinidas.
- 📚 [Versioning in .NET (Microsoft Learn)](https://learn.microsoft.com/dotnet/core/versions/) e
  [MSBuild `Version`, `InformationalVersion`](https://learn.microsoft.com/dotnet/standard/assembly/versioning).
- 📚 [GitHub REST API: get the latest release](https://docs.github.com/rest/releases/releases#get-the-latest-release)
  — "the most recent non-prerelease, non-draft release".
- 📚 [NuGet package versioning](https://learn.microsoft.com/nuget/concepts/package-versioning) — uma implementação
  completa de SemVer no ecossistema .NET, para comparação.

## Autoavaliação

1. Por que `0.1.10` e `0.1.9` precisam ser comparadas como números, parte por parte?
   <details><summary>Resposta</summary>Como texto, caractere por caractere, <code>"1"</code> &lt; <code>"9"</code>,
   então <code>0.1.10</code> pareceria mais antiga que <code>0.1.9</code>.</details>
2. No SemVer completo, qual é mais nova: `1.4.0-rc.1` ou `1.4.0`? E no Earshot?
   <details><summary>Resposta</summary>SemVer: <code>1.4.0</code> (uma prerelease é menor que a sua release).
   Earshot: são iguais, porque o sufixo é cortado antes da comparação.</details>
3. Um usuário da versão estável roda a `0.1.35` com as configurações padrão, e a `v0.2.0-beta.1` é publicada. Ela é
   oferecida?
   <details><summary>Resposta</summary>Não. Com <code>IncludePrereleases = false</code> o Earshot pede ao GitHub o
   <code>releases/latest</code>, que nunca devolve uma prerelease, e o <code>SelectUpdate</code> também pula
   prereleases.</details>
4. O que acontece com os metadados `+build` no Earshot?
   <details><summary>Resposta</summary>O <code>Directory.Build.props</code> impede o SDK de acrescentar o commit, o
   <code>AppInfo.ReadVersion</code> corta no <code>+</code> de qualquer forma, e o <code>TryParseVersion</code> os
   ignora, de acordo com a regra do SemVer de que metadados de build não afetam a ordem.</details>
5. Onde é decidido o número da versão de uma release, e como ele chega ao `AppInfo.Version`?
   <details><summary>Resposta</summary>Na tag do git. O <code>release.yml</code> a valida, remove o <code>v</code> e
   faz o build com <code>-p:Version=...</code>; o SDK a escreve no <code>AssemblyInformationalVersion</code>, que o
   <code>AppInfo</code> lê em tempo de execução.</details>
