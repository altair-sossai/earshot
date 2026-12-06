# Pruebas automatizadas

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** una prueba automatizada es un pequeño programa que ejecuta una parte de tu código con entradas
> conocidas y comprueba el resultado, para que una máquina pueda decirte, en segundos y después de cada cambio, si
> el código sigue haciendo lo que debe.

## El problema que resuelve

Earshot tiene cientos de reglas: "una reunión de menos de 60 s se descarta", "`steam` no debe ocultar Teams", "una
transcripción fallida se reintenta 3 veces", "una desinstalación devuelve el PATH exactamente como estaba". Cada
cambio corre el riesgo de romper una de ellas en silencio. Comprobarlas a mano llevaría horas, exigiría una reunión
real, un micrófono, una GPU... y no se haría antes de cada una de las muchas releases diarias.

Las pruebas automatizadas convierten cada regla en código que se ejecuta en CI en cada push. Como cada push en verde
a `main` se **publica automáticamente** ([CI y release](../05-operations/02-ci-and-release.md)), el conjunto de
pruebas es lo único que se interpone entre un error y el PC de cada usuario.

## Analogía

> 💡 **Analogía.** Las pruebas son la lista de comprobación que repasa un piloto antes de cada vuelo. Cada punto es
> rápido y concreto ("flaps: en posición"), y el avión no despega hasta que todos están en verde. Nadie se fía de
> la memoria del piloto en su lugar. La analogía se acaba en la cobertura: una lista previa al vuelo es fija,
> mientras que un conjunto de pruebas crece cada vez que se encuentra un bug: una buena corrección de bug llega con
> la prueba que lo habría detectado.

## Cómo funciona

### Anatomía: Arrange, Act, Assert

Toda prueba hace tres cosas (preparar, actuar, comprobar). Una real de Earshot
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

(Los comentarios se han añadido aquí.) El nombre es una frase que describe el comportamiento; cuando falla, el
nombre por sí solo dice qué se ha roto. Esta se añadió con la corrección del commit `e4925b2` ("Stop 'steam' from
hiding Teams").

### xUnit: el framework que usa Earshot

**xUnit** (aquí, la versión 2.9.3) encuentra y ejecuta las pruebas. El vocabulario:

| Concepto de xUnit | Significado | Ejemplo en Earshot |
|---|---|---|
| `[Fact]` | Una prueba sin parámetros | La prueba de arriba |
| `[Theory]` + `[InlineData(...)]` | La misma prueba, una vez por fila de datos | Más abajo |
| `Assert.Equal/True/Throws...` | Una comprobación; si falla, lanza una excepción y la prueba falla | `Assert.Equal(expected, ...)` |
| Clase de prueba | Una clase normal; **una instancia nueva por prueba**, así que los campos nunca se filtran entre pruebas | `DurationsTests` |
| `IDisposable` en la clase | Limpieza después de cada prueba | Clases que usan un `TempDirectory` |
| Class fixture (`IClassFixture<T>`) | Un objeto compartido por todas las pruebas de una clase | El `WpfApp` de WPF |
| Colección (`[Collection("Name")]`) | Las pruebas de la misma colección nunca se ejecutan en paralelo | `[Collection("Language")]` para las pruebas que cambian el idioma global de la UI |
| Paralelismo | Por defecto, **las distintas clases se ejecutan en paralelo**; las pruebas dentro de una clase se ejecutan una tras otra | Por qué el estado compartido necesita colecciones |

Una theory, de [`DurationsTests`](../../../../tests/Earshot.Tests/DurationsTests.cs):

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

Ocho casos, un método. Las dos últimas filas documentan casos límite que quien lea `Durations.Short` quizá no
adivinaría.

### Tipos de pruebas

```mermaid
flowchart TB
    U["Pruebas unitarias<br/>una clase, en memoria, milisegundos<br/>p. ej. Durations, EchoFilter, ContainsWord"]
    I["Pruebas de integración<br/>varias clases reales juntas, archivos temporales, fakes en los bordes<br/>p. ej. RecordingEngine con un FakeMicSource"]
    E["Pruebas de extremo a extremo<br/>el earshot.exe real como proceso<br/>p. ej. comandos de CliRunner, la prueba del instalador en CI"]
    U --> I --> E
```

Cuanto más arriba, más realistas y más lentas. Un conjunto sano tiene muchas pruebas unitarias y menos pruebas, bien
elegidas, en los niveles superiores. Earshot tiene las tres: funciones puras probadas directamente, el motor de
grabación ejecutado con entradas falsas y la línea de comandos real arrancada como proceso en un sandbox
([Pruebas](../04-tests/01-tests.md)).

### Dobles de prueba: fakes en los bordes

El código que habla con el hardware (micrófono, GPU), la red o el reloj no se puede probar de forma fiable tal cual.
La técnica: el código de producción depende de una **interfaz**, y la prueba le pasa un **doble** que se comporta
según un guion.

| Doble | Qué es | Ejemplo en Earshot |
|---|---|---|
| **Fake** | Una implementación que funciona, simplificada | `FakeMicSource`: "las apps que usan el micrófono: lo que defina la prueba"; `FakeRecorder` escribe un segundo de silencio por pista |
| **Stub** | Devuelve respuestas predefinidas | `ScriptedTranscriber` devuelve los segmentos que la prueba preparó en lugar de ejecutar Whisper |
| **Servidor falso** | Un servidor HTTP real en localhost | `FakeHttpServer` hace de proveedor de IA |
| **Mock** | Un doble que además registra y verifica las llamadas | No se usa: Earshot no tiene biblioteca de mocking; los fakes cuentan las llamadas ellos mismos (`FakeMicSource.Polls`) |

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

Una prueba define `Active = [Teams]`, espera al siguiente sondeo del motor y comprueba que se ha iniciado una
sesión. Sin micrófono, sin Teams.

### Reglas que hacen fiable un conjunto de pruebas

| Regla | Cómo la sigue Earshot |
|---|---|
| **Determinista**: mismo resultado en cada ejecución | Solo audio sintético (`AudioFactory`), relojes y fuentes falsos; espera a condiciones (`WaitUntil`, `WaitForPolls`) en lugar de pausas fijas |
| **Aislada**: ninguna prueba depende de otra ni del equipo | Un `TempDirectory` por prueba; sandboxes con `EARSHOT_HOME` para la CLI; logs redirigidos por un `[ModuleInitializer]` |
| **Segura**: nunca toca los datos reales del desarrollador | CONTRIBUTING: "Tests must not need a microphone, a GPU, the network or real meetings." Nombres propios de objetos del kernel, prefijo propio en el Administrador de credenciales |
| **Rápida** | Cientos de pruebas en un solo `dotnet test`; las pruebas lentas con modelos reales son opcionales (`[LocalModelFact]`) |
| **Falla de forma ruidosa** | Los errores de binding de WPF se convierten en fallos de prueba ([Pruebas](../04-tests/01-tests.md)) |

### Ejecutarlas

`dotnet test` compila los proyectos de prueba, descubre las pruebas a través del **test adapter** (adaptador de
pruebas, `xunit.runner.visualstudio`) y el **test host** (`Microsoft.NET.Test.Sdk`), las ejecuta e informa del
resultado. Los filtros seleccionan un subconjunto:

```powershell
dotnet test --filter "FullyQualifiedName~DurationsTests"
dotnet test --filter "DisplayName~steam"
```

## Dónde aparece en Earshot

| Lugar | Papel |
|---|---|
| [`tests/Earshot.Tests`](../../../../tests/Earshot.Tests) | Pruebas del núcleo y de la CLI: unitarias, integración del motor, extremo a extremo de la CLI |
| [`tests/Earshot.App.Tests`](../../../../tests/Earshot.App.Tests) | Pruebas de la app WPF: view-models, vistas en un thread STA, localización |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | xUnit 2.9.3, el SDK de pruebas, coverlet, Spectre.Console.Testing |
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml), [`release.yml`](../../../../.github/workflows/release.yml) | `dotnet test` en cada push, PR y release |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Una prueba de extremo a extremo del instalador, fuera de xUnit |
| `CONTRIBUTING.md`, plantilla de PR | "Add or update tests for behavior changes"; "`dotnet test` passes" |
| [Pruebas](../04-tests/01-tests.md) | El catálogo completo de las pruebas de Earshot |

## 🧪 Pruébalo

Ejecuta una clase pequeña y mira las filas de la theory como resultados separados (las pruebas usan carpetas
temporales y datos sintéticos, así que no tocan tu Earshot; la clase `DurationsTests` no toca absolutamente nada):

```powershell
cd D:\path\to\earshot     # your clone
dotnet test tests/Earshot.Tests --filter "FullyQualifiedName~DurationsTests" --logger "console;verbosity=normal"
```

Después rómpela a propósito: cambia `"00:59"` por `"00:58"` en un `InlineData`, vuelve a ejecutar, lee el mensaje
de fallo (esperado frente a real y los valores de la fila) y deshaz el cambio.

## Para profundizar

- 📚 [Pruebas unitarias en .NET](https://learn.microsoft.com/dotnet/core/testing/)
- 📚 [Procedimientos recomendados para pruebas unitarias](https://learn.microsoft.com/dotnet/core/testing/unit-testing-best-practices)
- 📚 [Documentación de xUnit.net](https://xunit.net/) · [Ejecutar pruebas en paralelo](https://xunit.net/docs/running-tests-in-parallel) · [Contexto compartido (fixtures, colecciones)](https://xunit.net/docs/shared-context)
- 📚 [`dotnet test` y filtros](https://learn.microsoft.com/dotnet/core/testing/selective-unit-tests)
- 📚 Martin Fowler, [Test doubles](https://martinfowler.com/bliki/TestDouble.html)
- En esta wiki: [Pruebas](../04-tests/01-tests.md), [GitHub Actions](github-actions.md).

## Autoevaluación

1. ¿Cuáles son las tres partes de una prueba, y dónde están en `Steam_in_the_ignore_list_does_not_hide_teams`?
   <details><summary>Respuesta</summary>Arrange (construir los usos de las apps y el tracker), Act (llamar a <code>IsRelevant</code>) y Assert (<code>Assert.True/False</code>). Aquí act y assert comparten líneas.</details>
2. ¿Cuándo usarías una `[Theory]` en lugar de varios `[Fact]`?
   <details><summary>Respuesta</summary>Cuando el mismo comportamiento se comprueba con distintas entradas y salidas esperadas, como las ocho filas de duraciones.</details>
3. ¿Por qué xUnit crea una instancia nueva de la clase de prueba para cada prueba?
   <details><summary>Respuesta</summary>Para que ningún estado de los campos se filtre de una prueba a la siguiente; cada prueba empieza limpia.</details>
4. Dos clases de prueba cambian el idioma global de la app. ¿Qué puede salir mal, y cuál es la solución?
   <details><summary>Respuesta</summary>Las clases se ejecutan en paralelo, así que una podría ver el idioma de la otra a mitad de prueba. Ponerlas a las dos en la misma <code>[Collection]</code> hace que se ejecuten de una en una.</details>
5. ¿Cuál es la diferencia entre un fake y un mock?
   <details><summary>Respuesta</summary>Un fake es una implementación simplificada que funciona; un mock además registra las llamadas y verifica expectativas sobre ellas. Earshot usa fakes (y cuenta las llamadas en ellos cuando hace falta).</details>
6. ¿Por qué el conjunto de pruebas es más importante para Earshot que para un proyecto con releases manuales?
   <details><summary>Respuesta</summary>Cada push en verde a <code>main</code> se publica y se instala automáticamente; las pruebas son la única barrera.</details>
