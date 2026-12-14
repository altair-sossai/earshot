# Localization and cultures

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> **In one sentence:** localization is making a program speak the user's language (its texts) and follow the
> user's conventions (how dates, times and numbers are written); in .NET the second part is a *culture*, and
> Earshot's window keeps the two separate on purpose.

## The problem it solves

Earshot's window is used by people who speak Portuguese, Spanish and English. Three different things must be
right for each of them:

1. **The words.** "Record the other people" / "Gravar as outras pessoas" / "Grabar a las otras personas".
2. **The formats.** The time a pause ends is `3:30 PM` in the United States and `15:30` in Brazil; a thousand
   and a half is `1,234.5` or `1.234,5`.
3. **Which language to pick.** Windows may be in German (a language the app does not have), the user may prefer
   Spanish although Windows is in English, and tests need a fixed language.

Getting (1) right but (2) wrong produces a Portuguese sentence with an American clock. Hard-coding (3) to
Windows' language would lock out a user whose Windows is not theirs (a company laptop, for example).

## Analogy

> 💡 **Analogy.** A hotel receptionist. Language is what they *say*: they ask which language you prefer, and if
> they do not speak yours they fall back to English. Culture is how they *write things down* for you: the date on
> your bill, the currency, the time of breakfast. A receptionist who speaks Portuguese may still write the time
> the way your home country does, if they know where you come from.

## How it works

### Two cultures in every .NET thread

| Property | Controls | Set from Windows' |
|---|---|---|
| `CultureInfo.CurrentUICulture` | Which **language** resources to load | *Windows display language* |
| `CultureInfo.CurrentCulture` | How **dates, numbers, sorting** are formatted | *Regional format* |

They can differ: a Portuguese user can have Windows in English with Brazilian regional format. A `CultureInfo`
has a name like `pt-BR` (language `pt`, region `BR`); `TwoLetterISOLanguageName` is the `pt` part.

### Choosing the language: four sources, in order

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

1. The environment variable **`EARSHOT_LANG`** (`en`, `pt` or `es`) wins over everything (see
   [Environment variables](environment-variables.md)).
2. The choice in *Preferences*, stored in `app.json`.
3. "Same as Windows": the **display language** (`CurrentUICulture`), if it is one of the three.
4. **English** for any other (Windows in German → English).

`App.OnStartup` sets `Loc.Language = Loc.Resolve(_preferences.Language)` once.

### Finding a text: one table, three columns

Every text is a key ("page.thing") with a tuple of three strings
([`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs), about 520 keys):

```csharp
["nav.home"] = ("Home", "Início", "Inicio"),
["state.paused.until"] = ("Recording resumes at {0}.", "A gravação volta às {0}.", "La grabación se reanuda a las {0}."),
```

Keys ending in `.info` are the help texts of the "?" buttons. `Loc.T(key)` picks the column; an empty cell falls
back to English, and an unknown key returns **the key itself** (visible on screen, and a test fails). `Loc.F` adds
placeholders:

```csharp
public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);
```

In XAML the same table is reached with a markup extension: `Text="{l:T home.title}"`, or `{l:T ..., Upper=True}` for
section headers (upper-cased with the app's culture).

> ⚠️ **Watch out.** `{l:T ...}` is evaluated **once**, when the XAML is loaded; it returns a string, not a binding.
> That is why changing the language in *Preferences* does not re-translate the open window: `PreferencesViewModel`
> raises `ReopenRequested` and the app starts a new copy of itself on the same page (commit `27e4f34`: "picking
> another reopens the window on the same page"). The first-run window, which has only one view, does it without a new
> process: on `LanguageChanged` it puts a newly made `SetupView` in place of the old one.

### Choosing the culture: Windows' own when it speaks the same language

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

A worked example with real Earshot code (`HomeViewModel.Describe` formats the end of a pause with
`until.ToString("t", Loc.Culture)` inside `Loc.F("state.paused.until", ...)`); the pause end is *illustrative*,
15:30:

| Windows display language | Windows regional format | App language | `Loc.Culture` | Home says |
|---|---|---|---|---|
| Portuguese (Brazil) | Portuguese (Brazil) | Portuguese | `pt-BR` (Windows') | "A gravação volta às 15:30." |
| Portuguese (Portugal) | Portuguese (Portugal) | Portuguese | `pt-PT` (Windows') | "A gravação volta às 15:30." |
| English | Portuguese (Brazil) | English | `en-US` (Windows' is not English) | "Recording resumes at 3:30 PM." |
| English | English (UK) | English | `en-GB` (Windows') | "Recording resumes at 15:30." |
| German | German | English (fallback) | `en-US` | "Recording resumes at 3:30 PM." |
| English, `EARSHOT_LANG=es` | English (US) | Spanish | `es-ES` | "La grabación se reanuda a las 15:30." |

The rule keeps a sentence and its numbers consistent: Portuguese words never come with an American clock, and a
Mexican user (`es-MX`) gets Mexican formats with the Spanish texts.

### Model descriptions: a translation is optional

Whisper and language-model descriptions come in English from the model catalogs in Core. The table can add a
translation under `model.<name>` or `details.model.<name>`; `Loc.Optional` returns it only when it exists:

```csharp
public override string Description => Loc.Optional("model." + Info.Name) ?? Info.Description;
```

That is why the `model.*` rows have an **empty** English cell: English comes from the catalog.

### Texts that leave the window: the task prompt

A detected task is sent to the Codex or Claude app as a prompt. Its default text is not in `Strings.Table` but in
Core, in three languages: `AgentHandoff.DefaultTemplate(language)` with `"en"`, `"pt"` or `"es"`
([`TaskDetection/AgentHandoff.cs`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs)). The two task pages
pass `AgentHandoff.PromptLanguage(Transcription.Language, Loc.Code(Loc.Language))`: the prompt is in the **meetings'**
language when it is `en`, `pt` or `es`, because the task inside it is written in that language; otherwise (`auto`,
another language) in the app's. So meetings in Portuguese give a Portuguese prompt even on an English Windows. A
template the user wrote (`TaskDetection.PromptTemplate`) is used as it is. The task itself (title, description,
questions) is written by the language model in the **meeting's** language: `TaskPrompt.System` names it
(`TaskPrompt.LanguageName`: "Portuguese (pt)"), or asks for "the language the meeting is spoken in" when it is `auto`.

### Tests keep the three languages in step

[`LocalizationTests`](../../../../tests/Earshot.App.Tests/LocalizationTests.cs):

| Test | Rule |
|---|---|
| `EveryKeyUsedByTheAppIsTranslated` | Scans every `.xaml` for `{l:T key` and every `.cs` for `Loc.T("key")` / `Loc.F("key"` and checks each key exists |
| `EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` | No empty Portuguese or Spanish cell; the `{0}`, `{1}` placeholders are the same in all three |
| `LanguageFollowsTheSwitch` | `T` and `F` follow `Loc.Language` ("Início", "Reuniones en cola: 2"); an unknown key comes back as itself |
| `AChosenLanguageWinsOverWindows`, `WindowsInAnotherLanguageMeansEnglish`, `LanguageCodes` | The resolution order above (`de-DE` → English, `es-MX` → Spanish) |
| `AFailedDownloadIsSaidInTheAppLanguageWithoutGaps`, `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` | Messages built from Core errors are translated whole, not half English |
| `ModelDescriptionsFallBackToTheCatalogInEnglish` | `Loc.Optional` fallback |

> ⚠️ **Watch out.** The key scan only finds **literal** keys. Keys built at run time (`"model." + name`,
> `"prefs.accent." + ...`, `"tasks.sensitivity." + ...`, `"tasks.notify." + ...`) are not checked by `EveryKeyUsedByTheAppIsTranslated`; a missing one would show the raw
> key on screen. Today they all exist.

> ⚠️ **Watch out.** Not everything shown in the window comes from the table. Validation errors from Core
> (`ConfigValidator`) are English sentences, shown after a translated prefix ("settings.invalid"); the CLI is
> English only.

## Where it appears in Earshot

| Class / file | What it does |
|---|---|
| [`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs) | `Resolve`, `T`, `F`, `Optional`, `Culture`, the `{l:T}` markup extension |
| [`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) | The table of every text in three languages |
| [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | Sets `Loc.Language` at start; reopens the app after a language change |
| [`Services/AppPreferences.cs`](../../../../src/Earshot.App/Services/AppPreferences.cs) | Stores the language choice in `app.json` |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | The language list, each language in its own name; `ReopenRequested` |
| [`ViewModels/SetupViewModel.cs`](../../../../src/Earshot.App/ViewModels/SetupViewModel.cs) | Asks the app's language first and shows the window in it at once; the meetings' language follows it until the user picks another, and the transcript labels (Eu/Yo) follow the meetings' |
| [`ViewModels/VoicesViewModel.cs`](../../../../src/Earshot.App/ViewModels/VoicesViewModel.cs) | Translates Core's `VoiceProblem` codes instead of showing the CLI's English text |
| [`ViewModels/TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs), [`TaskSettingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/TaskSettingsViewModel.cs) | Ask Core for the agent's prompt in the app's language (`Loc.Code(Loc.Language)`) |
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | The accessible name follows the (translated) label |

Module page: [App shell and services](../03-modules/app-shell-and-services.md). User view: the manual's table of
environment variables lists `EARSHOT_LANG` ([`docs/manual.md`](../../../manual.md)).

> Not the same as *transcription* language: `Transcription.Language` in `config.json` is the language Whisper
> listens for in meetings ([Speech recognition with Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).
> The setup window asks for both, and only *suggests* it from the app's language.

## 🧪 Try it

See your own two cultures and how the same time and number look in each. Read-only, nothing of Earshot's touched:

```powershell
"UI culture (language): $((Get-UICulture).Name)   Culture (formats): $((Get-Culture).Name)"
$time = [datetime]'2026-12-05 15:30'
foreach ($name in 'en-US', 'en-GB', 'pt-BR', 'pt-PT', 'es-ES', 'es-MX', 'de-DE') {
    $c = [Globalization.CultureInfo]::GetCultureInfo($name)
    '{0,-6} {1,-3} time={2,-9} number={3,-9} date={4}' -f $name, $c.TwoLetterISOLanguageName,
        $time.ToString('t', $c), (1234.5).ToString('N1', $c), $time.ToString('d', $c)
}
```

Then answer, with the `CultureFor` rule above: if your display language were Spanish and your regional format
`es-MX`, which culture would Earshot use? (`es-MX`: same language, so Windows' own.) And with format `pt-BR`?
(`es-ES`: a different language, so the default for Spanish.)

## Going deeper

- 📚 [Globalization and localization in .NET](https://learn.microsoft.com/dotnet/core/extensions/globalization-and-localization)
- 📚 [`CultureInfo.CurrentCulture` vs `CurrentUICulture`](https://learn.microsoft.com/dotnet/api/system.globalization.cultureinfo.currentuiculture)
- 📚 [Standard date and time format strings](https://learn.microsoft.com/dotnet/standard/base-types/standard-date-and-time-format-strings) — `"t"` and `"d"`.
- 📚 [WPF globalization and localization overview](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/wpf-globalization-and-localization-overview)
  — the resource-file approach Earshot chose not to use, in favour of one code table checked by tests.

## Self-check

1. What is the difference between `CurrentUICulture` and `CurrentCulture`, and which one decides Earshot's language?
   <details><summary>Answer</summary>`CurrentUICulture` is the display language (which texts); `CurrentCulture` is
   the regional format (dates, numbers). Earshot's language comes from `CurrentUICulture` (after `EARSHOT_LANG`
   and the Preferences choice); `CurrentCulture` only decides the formats when it is the same language.</details>
2. Windows is in German. Which language does the window use, and how can a user get Spanish?
   <details><summary>Answer</summary>English (German is not one of the app's languages). Pick Spanish in
   Preferences, or set `EARSHOT_LANG=es`.</details>
3. Why does changing the language restart the window instead of updating it?
   <details><summary>Answer</summary>Texts in XAML come from `{l:T}`, which is evaluated once at load and returns a
   plain string; there is nothing to update. A new process loads every view in the new language, on the same
   page.</details>
4. A translator adds `{1}` to the Spanish text of a key whose English has only `{0}`. What catches it?
   <details><summary>Answer</summary>`EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` compares the
   placeholder sets of the three columns and fails.</details>
5. A developer writes `Loc.T("home.pauze")` by mistake. What does the user see, and what catches it?
   <details><summary>Answer</summary>The raw key `home.pauze`. `EveryKeyUsedByTheAppIsTranslated` finds the literal
   key in the source and fails because the table has no such entry.</details>
6. Why do the `model.*` keys have an empty English column?
   <details><summary>Answer</summary>English descriptions come from the model catalog in Core;
   `Loc.Optional` returns the table's text only when the current language has one, and the callers fall back to the
   catalog.</details>
