# Localização e culturas

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **Em uma frase:** localização é fazer um programa falar o idioma do usuário (os seus textos) e seguir as
> convenções do usuário (como datas, horas e números são escritos); no .NET a segunda parte é uma *cultura*, e a
> janela do Earshot mantém as duas separadas de propósito.

## O problema que resolve

A janela do Earshot é usada por pessoas que falam português, espanhol e inglês. Três coisas diferentes precisam
estar certas para cada uma delas:

1. **As palavras.** "Record the other people" / "Gravar as outras pessoas" / "Grabar a las otras personas".
2. **Os formatos.** O horário em que uma pausa termina é `3:30 PM` nos Estados Unidos e `15:30` no Brasil; mil
   duzentos e trinta e quatro e meio é `1,234.5` ou `1.234,5`.
3. **Qual idioma escolher.** O Windows pode estar em alemão (um idioma que o app não tem), o usuário pode preferir
   espanhol embora o Windows esteja em inglês, e os testes precisam de um idioma fixo.

Acertar (1) mas errar (2) produz uma frase em português com um relógio americano. Amarrar (3) ao idioma do Windows
trancaria do lado de fora um usuário cujo Windows não é dele (um notebook da empresa, por exemplo).

## Analogia

> 💡 **Analogia.** Um recepcionista de hotel. O idioma é o que ele *fala*: ele pergunta qual idioma você prefere e,
> se não fala o seu, recorre ao inglês. A cultura é como ele *anota as coisas* para você: a data na sua conta, a
> moeda, o horário do café da manhã. Um recepcionista que fala português ainda pode escrever o horário do jeito do
> seu país, se souber de onde você vem.

## Como funciona

### Duas culturas em cada thread do .NET

| Propriedade | Controla | Vem, no Windows, de |
|---|---|---|
| `CultureInfo.CurrentUICulture` | Quais recursos de **idioma** carregar | *Idioma de exibição do Windows* |
| `CultureInfo.CurrentCulture` | Como **datas, números e ordenação** são formatados | *Formato regional* |

Elas podem ser diferentes: um usuário português pode ter o Windows em inglês com formato regional brasileiro. Uma
`CultureInfo` tem um nome como `pt-BR` (idioma `pt`, região `BR`); `TwoLetterISOLanguageName` é a parte `pt`.

### Escolhendo o idioma: quatro fontes, em ordem

[`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs):

```csharp
public static AppLanguage Resolve(LanguageChoice choice) =>
    FromCode(Environment.GetEnvironmentVariable(Variable)) ?? choice switch
    {
        LanguageChoice.English => AppLanguage.English,
        LanguageChoice.Portuguese => AppLanguage.Portuguese,
        LanguageChoice.Spanish => AppLanguage.Spanish,
        _ => FromCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? AppLanguage.English,
    };
```

1. A variável de ambiente **`EARSHOT_LANG`** (`en`, `pt` ou `es`) vence tudo (veja
   [Variáveis de ambiente](environment-variables.md)).
2. A escolha em *Preferências*, guardada no `app.json`.
3. "Igual ao Windows": o **idioma de exibição** (`CurrentUICulture`), se for um dos três.
4. **Inglês** para qualquer outro (Windows em alemão → inglês).

O `App.OnStartup` define `Loc.Language = Loc.Resolve(_preferences.Language)` uma única vez.

### Encontrando um texto: uma tabela, três colunas

Cada texto é uma chave ("página.coisa") com uma tupla de três strings
([`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs), cerca de 520 chaves):

```csharp
["nav.home"] = ("Home", "Início", "Inicio"),
["state.paused.until"] = ("Recording resumes at {0}.", "A gravação volta às {0}.", "La grabación se reanuda a las {0}."),
```

As chaves terminadas em `.info` são os textos de ajuda dos botões "?". `Loc.T(key)` escolhe a coluna; uma célula
vazia recorre ao inglês, e uma chave desconhecida devolve **a própria chave** (visível na tela, e um teste falha).
`Loc.F` acrescenta os placeholders:

```csharp
public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);
```

No XAML a mesma tabela é acessada com uma markup extension: `Text="{l:T home.title}"`, ou `{l:T ..., Upper=True}`
para cabeçalhos de seção (em maiúsculas segundo a cultura do app).

> ⚠️ **Atenção.** `{l:T ...}` é avaliado **uma vez**, quando o XAML é carregado; ele devolve uma string, não um
> binding. É por isso que mudar o idioma em *Preferências* não retraduz a janela aberta: o `PreferencesViewModel`
> dispara `ReopenRequested` e o app inicia uma nova cópia de si mesmo na mesma página (commit `27e4f34`: "picking
> another reopens the window on the same page"). A janela da primeira execução, que tem uma view só, faz isso sem um
> processo novo: no `LanguageChanged` ela coloca uma `SetupView` recém-criada no lugar da antiga.

### Escolhendo a cultura: a do próprio Windows quando ela fala o mesmo idioma

```csharp
private static CultureInfo CultureFor(AppLanguage language)
{
    var windows = CultureInfo.CurrentCulture;
    if (windows.TwoLetterISOLanguageName == Code(language))
    {
        return windows;
    }

    return CultureInfo.GetCultureInfo(language switch
    {
        AppLanguage.Portuguese => "pt-BR",
        AppLanguage.Spanish => "es-ES",
        _ => "en-US",
    });
}
```

Um exemplo completo com código real do Earshot (o `HomeViewModel.Describe` formata o fim de uma pausa com
`until.ToString("t", Loc.Culture)` dentro de `Loc.F("state.paused.until", ...)`); o fim da pausa é *ilustrativo*,
15:30:

| Idioma de exibição do Windows | Formato regional do Windows | Idioma do app | `Loc.Culture` | A página Início diz |
|---|---|---|---|---|
| Português (Brasil) | Português (Brasil) | Português | `pt-BR` (a do Windows) | "A gravação volta às 15:30." |
| Português (Portugal) | Português (Portugal) | Português | `pt-PT` (a do Windows) | "A gravação volta às 15:30." |
| Inglês | Português (Brasil) | Inglês | `en-US` (a do Windows não é inglês) | "Recording resumes at 3:30 PM." |
| Inglês | Inglês (Reino Unido) | Inglês | `en-GB` (a do Windows) | "Recording resumes at 15:30." |
| Alemão | Alemão | Inglês (fallback) | `en-US` | "Recording resumes at 3:30 PM." |
| Inglês, `EARSHOT_LANG=es` | Inglês (EUA) | Espanhol | `es-ES` | "La grabación se reanuda a las 15:30." |

A regra mantém uma frase e os seus números coerentes: palavras em português nunca vêm com um relógio americano, e um
usuário mexicano (`es-MX`) recebe formatos mexicanos com os textos em espanhol.

### Descrições de modelos: a tradução é opcional

As descrições dos modelos do Whisper e dos modelos de linguagem vêm em inglês dos catálogos de modelos no Core. A
tabela pode acrescentar uma tradução em `model.<name>` ou `details.model.<name>`; `Loc.Optional` só a devolve quando
ela existe:

```csharp
public override string Description => Loc.Optional("model." + Info.Name) ?? Info.Description;
```

É por isso que as linhas `model.*` têm a célula do inglês **vazia**: o inglês vem do catálogo.

### Textos que saem da janela: o prompt da tarefa

Uma tarefa detectada é enviada ao app do Codex ou do Claude como um prompt. O texto padrão dele não está na
`Strings.Table`, e sim no Core, em três idiomas: `AgentHandoff.DefaultTemplate(language)` com `"en"`, `"pt"` ou `"es"`
([`TaskDetection/AgentHandoff.cs`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs)). As duas páginas de
tarefas passam `AgentHandoff.PromptLanguage(Transcription.Language, Loc.Code(Loc.Language))`: o prompt sai no idioma
**das reuniões** quando ele é `en`, `pt` ou `es`, porque a tarefa dentro dele está escrita nesse idioma; senão
(`auto`, outro idioma), no do app. Assim, reuniões em português dão um prompt em português mesmo num Windows em inglês.
Um modelo de prompt escrito pelo usuário (`TaskDetection.PromptTemplate`) é usado como está. A tarefa em si (título,
descrição, perguntas) é escrita pelo modelo de linguagem no idioma **da reunião**: `TaskPrompt.System` diz o nome dele
(`TaskPrompt.LanguageName`: "Portuguese (pt)"), ou pede "the language the meeting is spoken in" quando ele é `auto`.

### Os testes mantêm os três idiomas em sincronia

[`LocalizationTests`](../../../../tests/Earshot.App.Tests/LocalizationTests.cs):

| Teste | Regra |
|---|---|
| `EveryKeyUsedByTheAppIsTranslated` | Varre todo `.xaml` atrás de `{l:T key` e todo `.cs` atrás de `Loc.T("key")` / `Loc.F("key"` e confere que cada chave existe |
| `EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` | Nenhuma célula vazia em português ou espanhol; os placeholders `{0}`, `{1}` são os mesmos nos três |
| `LanguageFollowsTheSwitch` | `T` e `F` seguem `Loc.Language` ("Início", "Reuniones en cola: 2"); uma chave desconhecida volta como ela mesma |
| `AChosenLanguageWinsOverWindows`, `WindowsInAnotherLanguageMeansEnglish`, `LanguageCodes` | A ordem de resolução acima (`de-DE` → inglês, `es-MX` → espanhol) |
| `AFailedDownloadIsSaidInTheAppLanguageWithoutGaps`, `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` | Mensagens montadas a partir de erros do Core são traduzidas inteiras, não meio em inglês |
| `ModelDescriptionsFallBackToTheCatalogInEnglish` | O fallback do `Loc.Optional` |

> ⚠️ **Atenção.** A varredura de chaves só encontra chaves **literais**. Chaves montadas em tempo de execução
> (`"model." + name`, `"prefs.accent." + ...`, `"tasks.sensitivity." + ...`, `"tasks.notify." + ...`) não são
> conferidas por `EveryKeyUsedByTheAppIsTranslated`; uma que faltasse mostraria a chave crua na tela. Hoje todas
> existem.

> ⚠️ **Atenção.** Nem tudo o que aparece na janela vem da tabela. Os erros de validação do Core
> (`ConfigValidator`) são frases em inglês, mostradas depois de um prefixo traduzido ("settings.invalid"); a CLI é
> só em inglês.

## Onde aparece no Earshot

| Classe / arquivo | O que faz |
|---|---|
| [`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs) | `Resolve`, `T`, `F`, `Optional`, `Culture`, a markup extension `{l:T}` |
| [`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) | A tabela com todos os textos em três idiomas |
| [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | Define `Loc.Language` na partida; reabre o app depois de uma troca de idioma |
| [`Services/AppPreferences.cs`](../../../../src/Earshot.App/Services/AppPreferences.cs) | Guarda a escolha de idioma no `app.json` |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | A lista de idiomas, cada um no próprio nome; `ReopenRequested` |
| [`ViewModels/SetupViewModel.cs`](../../../../src/Earshot.App/ViewModels/SetupViewModel.cs) | Pergunta primeiro o idioma do app e mostra a janela nele na hora; o idioma das reuniões acompanha até o usuário escolher outro, e os rótulos da transcrição (Eu/Yo) acompanham o das reuniões |
| [`ViewModels/VoicesViewModel.cs`](../../../../src/Earshot.App/ViewModels/VoicesViewModel.cs) | Traduz os códigos `VoiceProblem` do Core em vez de mostrar o texto em inglês da CLI |
| [`ViewModels/TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs), [`TaskSettingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/TaskSettingsViewModel.cs) | Pedem ao Core o prompt do agente no idioma do app (`Loc.Code(Loc.Language)`) |
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | O nome acessível segue o rótulo (traduzido) |

Página do módulo: [Shell e serviços do app](../03-modules/app-shell-and-services.md). Visão do usuário: a tabela de
variáveis de ambiente do manual lista `EARSHOT_LANG` ([`docs/manual.pt-BR.md`](../../../manual.pt-BR.md)).

> Não é a mesma coisa que o idioma da *transcrição*: `Transcription.Language` no `config.json` é o idioma que o
> Whisper escuta nas reuniões ([Reconhecimento de fala com o Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).
> A janela de configuração inicial pergunta os dois, e só o *sugere* a partir do idioma do app.

## 🧪 Experimente

Veja as suas duas culturas e como o mesmo horário e o mesmo número aparecem em cada uma. Somente leitura, nada do
Earshot é tocado:

```powershell
"UI culture (language): $((Get-UICulture).Name)   Culture (formats): $((Get-Culture).Name)"
$time = [datetime]'2026-12-05 15:30'
foreach ($name in 'en-US', 'en-GB', 'pt-BR', 'pt-PT', 'es-ES', 'es-MX', 'de-DE') {
    $c = [Globalization.CultureInfo]::GetCultureInfo($name)
    '{0,-6} {1,-3} time={2,-9} number={3,-9} date={4}' -f $name, $c.TwoLetterISOLanguageName,
        $time.ToString('t', $c), (1234.5).ToString('N1', $c), $time.ToString('d', $c)
}
```

Depois responda, com a regra do `CultureFor` acima: se o seu idioma de exibição fosse espanhol e o seu formato
regional `es-MX`, qual cultura o Earshot usaria? (`es-MX`: mesmo idioma, então a do próprio Windows.) E com o formato
`pt-BR`? (`es-ES`: um idioma diferente, então o padrão para o espanhol.)

## Para ir mais fundo

- 📚 [Globalization and localization in .NET](https://learn.microsoft.com/dotnet/core/extensions/globalization-and-localization)
- 📚 [`CultureInfo.CurrentCulture` vs `CurrentUICulture`](https://learn.microsoft.com/dotnet/api/system.globalization.cultureinfo.currentuiculture)
- 📚 [Standard date and time format strings](https://learn.microsoft.com/dotnet/standard/base-types/standard-date-and-time-format-strings) — `"t"` e `"d"`.
- 📚 [WPF globalization and localization overview](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/wpf-globalization-and-localization-overview)
  — a abordagem com arquivos de recursos que o Earshot escolheu não usar, em favor de uma única tabela em código
  conferida por testes.

## Autoavaliação

1. Qual a diferença entre `CurrentUICulture` e `CurrentCulture`, e qual delas decide o idioma do Earshot?
   <details><summary>Resposta</summary>`CurrentUICulture` é o idioma de exibição (quais textos); `CurrentCulture` é o
   formato regional (datas, números). O idioma do Earshot vem da `CurrentUICulture` (depois do `EARSHOT_LANG` e da
   escolha em Preferências); a `CurrentCulture` só decide os formatos quando é do mesmo idioma.</details>
2. O Windows está em alemão. Qual idioma a janela usa, e como um usuário pode ter espanhol?
   <details><summary>Resposta</summary>Inglês (o alemão não é um dos idiomas do app). Escolha espanhol em
   Preferências, ou defina `EARSHOT_LANG=es`.</details>
3. Por que trocar o idioma reinicia a janela em vez de atualizá-la?
   <details><summary>Resposta</summary>Os textos no XAML vêm do `{l:T}`, que é avaliado uma vez no carregamento e
   devolve uma string simples; não há nada para atualizar. Um processo novo carrega todas as views no novo idioma, na
   mesma página.</details>
4. Um tradutor acrescenta `{1}` ao texto em espanhol de uma chave cujo inglês só tem `{0}`. O que pega isso?
   <details><summary>Resposta</summary>`EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` compara os conjuntos
   de placeholders das três colunas e falha.</details>
5. Um desenvolvedor escreve `Loc.T("home.pauze")` por engano. O que o usuário vê, e o que pega isso?
   <details><summary>Resposta</summary>A chave crua `home.pauze`. `EveryKeyUsedByTheAppIsTranslated` encontra a chave
   literal no código-fonte e falha porque a tabela não tem essa entrada.</details>
6. Por que as chaves `model.*` têm a coluna do inglês vazia?
   <details><summary>Resposta</summary>As descrições em inglês vêm do catálogo de modelos no Core; `Loc.Optional` só
   devolve o texto da tabela quando o idioma atual tem um, e quem chama recorre ao catálogo.</details>
