# Localización y culturas

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** la localización consiste en hacer que un programa hable el idioma del usuario (sus textos) y
> siga sus convenciones (cómo se escriben las fechas, las horas y los números); en .NET la segunda parte es una
> *cultura*, y la ventana de Earshot mantiene las dos separadas a propósito.

## El problema que resuelve

La ventana de Earshot la usan personas que hablan portugués, español e inglés. Para cada una deben estar bien tres
cosas distintas:

1. **Las palabras.** "Record the other people" / "Gravar as outras pessoas" / "Grabar a las otras personas".
2. **Los formatos.** La hora en que termina una pausa es `3:30 PM` en Estados Unidos y `15:30` en Brasil; mil
   doscientos treinta y cuatro y medio es `1,234.5` o `1.234,5`.
3. **Qué idioma elegir.** Windows puede estar en alemán (un idioma que la app no tiene), el usuario puede preferir
   español aunque Windows esté en inglés, y las pruebas necesitan un idioma fijo.

Acertar (1) pero fallar (2) produce una frase en portugués con un reloj estadounidense. Fijar (3) al idioma de
Windows dejaría fuera a un usuario cuyo Windows no es el suyo (un portátil de empresa, por ejemplo).

## Analogía

> 💡 **Analogía.** Un recepcionista de hotel. El idioma es lo que *dice*: te pregunta qué idioma prefieres, y si no
> habla el tuyo recurre al inglés. La cultura es cómo te *apunta las cosas*: la fecha de tu factura, la moneda, la
> hora del desayuno. Un recepcionista que habla portugués puede aun así escribir la hora como se hace en tu país, si
> sabe de dónde vienes.

## Cómo funciona

### Dos culturas en cada thread de .NET

| Propiedad | Controla | Se toma de Windows, de |
|---|---|---|
| `CultureInfo.CurrentUICulture` | Qué recursos de **idioma** cargar | *Idioma para mostrar de Windows* |
| `CultureInfo.CurrentCulture` | Cómo se formatean **fechas, números y ordenación** | *Formato regional* |

Pueden ser distintas: un usuario portugués puede tener Windows en inglés con formato regional brasileño. Un
`CultureInfo` tiene un nombre como `pt-BR` (idioma `pt`, región `BR`); `TwoLetterISOLanguageName` es la parte `pt`.

### Elegir el idioma: cuatro fuentes, en orden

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

1. La variable de entorno **`EARSHOT_LANG`** (`en`, `pt` o `es`) gana a todo lo demás (consulta
   [Variables de entorno](environment-variables.md)).
2. La elección en *Preferencias*, guardada en `app.json`.
3. "Igual que Windows": el **idioma para mostrar** (`CurrentUICulture`), si es uno de los tres.
4. **Inglés** para cualquier otro (Windows en alemán → inglés).

`App.OnStartup` asigna `Loc.Language = Loc.Resolve(_preferences.Language)` una sola vez.

### Encontrar un texto: una tabla, tres columnas

Cada texto es una clave ("página.cosa") con una tupla de tres cadenas
([`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs), unas 520 claves):

```csharp
["nav.home"] = ("Home", "Início", "Inicio"),
["state.paused.until"] = ("Recording resumes at {0}.", "A gravação volta às {0}.", "La grabación se reanuda a las {0}."),
```

Las claves que terminan en `.info` son los textos de ayuda de los botones "?". `Loc.T(key)` elige la columna; una
celda vacía recurre al inglés, y una clave desconocida devuelve **la propia clave** (visible en pantalla, y una
prueba falla). `Loc.F` añade marcadores de posición:

```csharp
public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);
```

En XAML se llega a la misma tabla con una markup extension: `Text="{l:T home.title}"`, o `{l:T ..., Upper=True}`
para los encabezados de sección (en mayúsculas según la cultura de la app).

> ⚠️ **Cuidado.** `{l:T ...}` se evalúa **una sola vez**, al cargar el XAML; devuelve una cadena, no un binding.
> Por eso cambiar el idioma en *Preferencias* no vuelve a traducir la ventana abierta: `PreferencesViewModel`
> lanza `ReopenRequested` y la app arranca una nueva copia de sí misma en la misma página (commit `27e4f34`:
> "picking another reopens the window on the same page", elegir otro vuelve a abrir la ventana en la misma página).
> La ventana de la primera ejecución, que tiene una sola vista, lo hace sin un proceso nuevo: con `LanguageChanged` pone
> una `SetupView` recién creada en lugar de la anterior.

### Elegir la cultura: la propia de Windows cuando habla el mismo idioma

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

Un ejemplo completo con código real de Earshot (`HomeViewModel.Describe` formatea el final de una pausa con
`until.ToString("t", Loc.Culture)` dentro de `Loc.F("state.paused.until", ...)`); el final de la pausa es
*ilustrativo*, 15:30:

| Idioma para mostrar de Windows | Formato regional de Windows | Idioma de la app | `Loc.Culture` | Inicio dice |
|---|---|---|---|---|
| Portugués (Brasil) | Portugués (Brasil) | Portugués | `pt-BR` (el de Windows) | "A gravação volta às 15:30." |
| Portugués (Portugal) | Portugués (Portugal) | Portugués | `pt-PT` (el de Windows) | "A gravação volta às 15:30." |
| Inglés | Portugués (Brasil) | Inglés | `en-US` (el de Windows no es inglés) | "Recording resumes at 3:30 PM." |
| Inglés | Inglés (Reino Unido) | Inglés | `en-GB` (el de Windows) | "Recording resumes at 15:30." |
| Alemán | Alemán | Inglés (alternativa) | `en-US` | "Recording resumes at 3:30 PM." |
| Inglés, `EARSHOT_LANG=es` | Inglés (EE. UU.) | Español | `es-ES` | "La grabación se reanuda a las 15:30." |

La regla mantiene coherentes una frase y sus números: las palabras en portugués nunca vienen con un reloj
estadounidense, y un usuario mexicano (`es-MX`) recibe formatos mexicanos con los textos en español.

### Descripciones de modelos: la traducción es opcional

Las descripciones de los modelos de Whisper y de lenguaje vienen en inglés de los catálogos de modelos de Core. La
tabla puede añadir una traducción bajo `model.<name>` o `details.model.<name>`; `Loc.Optional` la devuelve solo
cuando existe:

```csharp
public override string Description => Loc.Optional("model." + Info.Name) ?? Info.Description;
```

Por eso las filas `model.*` tienen la celda en inglés **vacía**: el inglés viene del catálogo.

### Textos que salen de la ventana: el prompt de la tarea

Una tarea detectada se envía a la app de Codex o de Claude como un prompt. Su texto predeterminado no está en
`Strings.Table` sino en Core, en tres idiomas: `AgentHandoff.DefaultTemplate(language)` con `"en"`, `"pt"` o `"es"`
([`TaskDetection/AgentHandoff.cs`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs)). Las dos páginas de
tareas pasan `AgentHandoff.PromptLanguage(Transcription.Language, Loc.Code(Loc.Language))`: el prompt sale en el
idioma **de las reuniones** cuando es `en`, `pt` o `es`, porque la tarea que contiene está escrita en ese idioma; si no
(`auto`, otro idioma), en el de la app. Así, reuniones en portugués dan un prompt en portugués aunque Windows esté en
inglés. Una plantilla escrita por el usuario (`TaskDetection.PromptTemplate`) se usa tal cual. La tarea en sí (título,
descripción, preguntas) la escribe el modelo de lenguaje en el idioma **de la reunión**: `TaskPrompt.System` dice su
nombre (`TaskPrompt.LanguageName`: "Portuguese (pt)"), o pide "the language the meeting is spoken in" cuando es `auto`.

### Las pruebas mantienen los tres idiomas al mismo paso

[`LocalizationTests`](../../../../tests/Earshot.App.Tests/LocalizationTests.cs):

| Prueba | Regla |
|---|---|
| `EveryKeyUsedByTheAppIsTranslated` | Recorre cada `.xaml` buscando `{l:T key` y cada `.cs` buscando `Loc.T("key")` / `Loc.F("key"`, y comprueba que cada clave existe |
| `EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` | Ninguna celda en portugués o en español vacía; los marcadores `{0}`, `{1}` son los mismos en los tres |
| `LanguageFollowsTheSwitch` | `T` y `F` siguen a `Loc.Language` ("Início", "Reuniones en cola: 2"); una clave desconocida vuelve tal cual |
| `AChosenLanguageWinsOverWindows`, `WindowsInAnotherLanguageMeansEnglish`, `LanguageCodes` | El orden de resolución de arriba (`de-DE` → inglés, `es-MX` → español) |
| `AFailedDownloadIsSaidInTheAppLanguageWithoutGaps`, `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` | Los mensajes construidos a partir de errores de Core se traducen enteros, no medio en inglés |
| `ModelDescriptionsFallBackToTheCatalogInEnglish` | La alternativa de `Loc.Optional` |

> ⚠️ **Cuidado.** La búsqueda de claves solo encuentra claves **literales**. Las claves construidas en tiempo de
> ejecución (`"model." + name`, `"prefs.accent." + ...`, `"tasks.sensitivity." + ...`, `"tasks.notify." + ...`) no
> las comprueba `EveryKeyUsedByTheAppIsTranslated`; si faltara una, se vería la clave cruda en pantalla. Hoy existen
> todas.

> ⚠️ **Cuidado.** No todo lo que se muestra en la ventana viene de la tabla. Los errores de validación de Core
> (`ConfigValidator`) son frases en inglés, mostradas tras un prefijo traducido ("settings.invalid"); la CLI está
> solo en inglés.

## Dónde aparece en Earshot

| Clase / archivo | Qué hace |
|---|---|
| [`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs) | `Resolve`, `T`, `F`, `Optional`, `Culture`, la markup extension `{l:T}` |
| [`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs) | La tabla con todos los textos en tres idiomas |
| [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs) | Asigna `Loc.Language` al arrancar; vuelve a abrir la app tras un cambio de idioma |
| [`Services/AppPreferences.cs`](../../../../src/Earshot.App/Services/AppPreferences.cs) | Guarda la elección de idioma en `app.json` |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | La lista de idiomas, cada uno con su propio nombre; `ReopenRequested` |
| [`ViewModels/SetupViewModel.cs`](../../../../src/Earshot.App/ViewModels/SetupViewModel.cs) | Pregunta primero el idioma de la app y muestra la ventana en él al momento; el idioma de las reuniones lo sigue hasta que el usuario elige otro, y las etiquetas de la transcripción (Eu/Yo) siguen al de las reuniones |
| [`ViewModels/VoicesViewModel.cs`](../../../../src/Earshot.App/ViewModels/VoicesViewModel.cs) | Traduce los códigos `VoiceProblem` de Core en lugar de mostrar el texto en inglés de la CLI |
| [`ViewModels/TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs), [`TaskSettingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/TaskSettingsViewModel.cs) | Piden a Core el prompt del agente en el idioma de la app (`Loc.Code(Loc.Language)`) |
| [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs) | El nombre accesible sigue a la etiqueta (traducida) |

Página del módulo: [Shell y servicios de la app](../03-modules/app-shell-and-services.md). Vista del usuario: la
tabla de variables de entorno del manual incluye `EARSHOT_LANG` ([`docs/manual.es.md`](../../../manual.es.md)).

> No es lo mismo que el idioma de *transcripción*: `Transcription.Language` en `config.json` es el idioma que
> Whisper espera oír en las reuniones ([Reconocimiento de voz con Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md)).
> La ventana de configuración inicial pregunta los dos, y solo lo *sugiere* a partir del idioma de la app.

## 🧪 Pruébalo

Mira tus propias dos culturas y cómo se ven la misma hora y el mismo número en cada una. Solo lectura, no se toca
nada de Earshot:

```powershell
"UI culture (language): $((Get-UICulture).Name)   Culture (formats): $((Get-Culture).Name)"
$time = [datetime]'2026-12-05 15:30'
foreach ($name in 'en-US', 'en-GB', 'pt-BR', 'pt-PT', 'es-ES', 'es-MX', 'de-DE') {
    $c = [Globalization.CultureInfo]::GetCultureInfo($name)
    '{0,-6} {1,-3} time={2,-9} number={3,-9} date={4}' -f $name, $c.TwoLetterISOLanguageName,
        $time.ToString('t', $c), (1234.5).ToString('N1', $c), $time.ToString('d', $c)
}
```

Luego responde, con la regla `CultureFor` de arriba: si tu idioma para mostrar fuera español y tu formato regional
`es-MX`, ¿qué cultura usaría Earshot? (`es-MX`: el mismo idioma, así que la propia de Windows). ¿Y con el formato
`pt-BR`? (`es-ES`: un idioma distinto, así que la predeterminada para español).

## Para profundizar

- 📚 [Globalization and localization in .NET](https://learn.microsoft.com/dotnet/core/extensions/globalization-and-localization)
- 📚 [`CultureInfo.CurrentCulture` vs `CurrentUICulture`](https://learn.microsoft.com/dotnet/api/system.globalization.cultureinfo.currentuiculture)
- 📚 [Standard date and time format strings](https://learn.microsoft.com/dotnet/standard/base-types/standard-date-and-time-format-strings): `"t"` y `"d"`.
- 📚 [WPF globalization and localization overview](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/wpf-globalization-and-localization-overview):
  el enfoque con archivos de recursos que Earshot decidió no usar, en favor de una única tabla en código
  comprobada por pruebas.

## Autoevaluación

1. ¿Cuál es la diferencia entre `CurrentUICulture` y `CurrentCulture`, y cuál decide el idioma de Earshot?
   <details><summary>Respuesta</summary>`CurrentUICulture` es el idioma para mostrar (qué textos);
   `CurrentCulture` es el formato regional (fechas, números). El idioma de Earshot viene de `CurrentUICulture`
   (después de `EARSHOT_LANG` y de la elección en Preferencias); `CurrentCulture` solo decide los formatos cuando
   es del mismo idioma.</details>
2. Windows está en alemán. ¿Qué idioma usa la ventana, y cómo puede un usuario tenerla en español?
   <details><summary>Respuesta</summary>Inglés (el alemán no es uno de los idiomas de la app). Eligiendo Español
   en Preferencias, o definiendo `EARSHOT_LANG=es`.</details>
3. ¿Por qué cambiar el idioma reinicia la ventana en lugar de actualizarla?
   <details><summary>Respuesta</summary>Los textos en XAML vienen de `{l:T}`, que se evalúa una vez al cargar y
   devuelve una cadena simple; no hay nada que actualizar. Un proceso nuevo carga todas las vistas en el nuevo
   idioma, en la misma página.</details>
4. Un traductor añade `{1}` al texto en español de una clave cuyo inglés solo tiene `{0}`. ¿Qué lo detecta?
   <details><summary>Respuesta</summary>`EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` compara los
   conjuntos de marcadores de las tres columnas y falla.</details>
5. Un desarrollador escribe `Loc.T("home.pauze")` por error. ¿Qué ve el usuario, y qué lo detecta?
   <details><summary>Respuesta</summary>La clave cruda `home.pauze`. `EveryKeyUsedByTheAppIsTranslated` encuentra
   la clave literal en el código fuente y falla porque la tabla no tiene esa entrada.</details>
6. ¿Por qué las claves `model.*` tienen la columna en inglés vacía?
   <details><summary>Respuesta</summary>Las descripciones en inglés vienen del catálogo de modelos de Core;
   `Loc.Optional` devuelve el texto de la tabla solo cuando el idioma actual tiene uno, y quienes lo llaman
   recurren al catálogo.</details>
