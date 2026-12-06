# Contraste de color (WCAG)

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** WCAG da una fórmula que convierte dos colores en una *relación de contraste* entre 1:1 (el
> mismo color) y 21:1 (negro sobre blanco), y dice que el texto normal necesita al menos 4.5:1 para que puedan
> leerlo personas con visión moderadamente reducida; Earshot calcula esa relación para ajustar cualquier color de
> énfasis hasta que su texto sea legible.

## El problema que resuelve

Earshot permite al usuario elegir un color de énfasis, o seguir el que se haya elegido en Windows. Windows ofrece
decenas, desde un amarillo pálido (`#FFD700`) hasta un azul marino profundo (`#001E50`). El color de énfasis se usa
de dos maneras muy distintas:

- como **relleno** detrás de texto blanco (la página seleccionada en la barra lateral, los botones principales);
- como **texto e iconos** sobre el fondo de la ventana (enlaces, la hora en una línea encontrada, iconos).

El texto blanco sobre amarillo pálido es casi invisible; el texto azul marino sobre la tarjeta gris del tema oscuro
también es casi invisible. "A mí me parece bien" no es una prueba: depende de la pantalla, de la luz de la
habitación y de los ojos de quien lee. Una fórmula da un número que se puede comprobar, con una prueba y con código
en tiempo de ejecución.

## Analogía

> 💡 **Analogía.** Leer una señal de tráfico al anochecer. Una señal negra con letras blancas se lee desde lejos;
> una señal gris con letras de un gris un poco más claro no, aunque las dos "tengan un color distinto". Lo que
> importa no es el tono (rojo, azul) sino cuánto se diferencia el **brillo** de las letras y el del fondo. La
> fórmula de WCAG mide esa diferencia de brillo, ponderada como la perciben los ojos humanos.

## Cómo funciona

### Paso 1: luminancia relativa

La **luminancia** es lo brillante que parece un color, de 0 (negro) a 1 (blanco). Dos cosas hacen que sea más que
"la media de R, G y B":

1. **Las pantallas no son lineales.** Un valor almacenado de 128 (la mitad de 255) no emite la mitad de la luz;
   sRGB aplica una curva (gamma). La fórmula primero la deshace, canal por canal.
2. **Los ojos son más sensibles al verde**, mucho menos al azul. Los canales lineales se ponderan con 0.2126 (R),
   0.7152 (G), 0.0722 (B).

El código de Earshot es la definición de WCAG, línea por línea
([`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs)):

```csharp
internal static double Luminance(Color color)
{
    static double Channel(byte value)
    {
        var c = value / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
}
```

**Ejemplo práctico: el azul de Earshot, `#1784B4`** (R=23, G=132, B=180):

| Canal | valor/255 | Lineal (deshacer la gamma) | × peso |
|---|---|---|---|
| R | 0.0902 | ((0.0902 + 0.055) / 1.055)^2.4 = 0.0086 | × 0.2126 = 0.0018 |
| G | 0.5176 | 0.2307 | × 0.7152 = 0.1650 |
| B | 0.7059 | 0.4564 | × 0.0722 = 0.0330 |
| | | **Luminancia** | **0.1998** |

Fíjate en cómo domina el verde aunque el azul sea el valor almacenado más alto.

### Paso 2: relación de contraste

```csharp
internal static double Contrast(Color a, Color b)
{
    var (la, lb) = (Luminance(a), Luminance(b));
    return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
}
```

El `+ 0.05` modela el reflejo de una pantalla real (incluso el "negro" refleja algo de luz) y mantiene la relación
finita. El blanco tiene luminancia 1, así que blanco sobre el azul de Earshot es (1 + 0.05) / (0.1998 + 0.05) =
**4.20:1**. Negro sobre blanco es 1.05 / 0.05 = 21:1, el máximo; la prueba `ContrastMatchesWcag` comprueba
exactamente eso.

### Paso 3: los umbrales

| Nivel | Texto normal | Texto grande (≥ 18 pt, o 14 pt en negrita) | Iconos y bordes de controles |
|---|---|---|---|
| AA (el objetivo habitual) | 4.5:1 | 3:1 | 3:1 |
| AAA (mejorado) | 7:1 | 4.5:1 | — |

Earshot apunta a **AA para texto normal (4.5:1)** en todos los usos del color de énfasis, lo que también cubre las
reglas de texto grande y de iconos. Su azul de 4.20:1 *no pasaría* como relleno detrás del texto blanco de un
botón.

### Paso 4: Earshot ajusta el color de énfasis hasta que pasa

`Readable` mezcla el color hacia el negro (para oscurecerlo) o hacia el blanco (para aclararlo) en pasos del 5 % y
se detiene en la primera mezcla que alcanza 4.5:1 contra el fondo dado:

```csharp
private static Color Readable(Color color, Color toward, Color against)
{
    for (var amount = 0.0; amount <= 1.0; amount += 0.05)
    {
        var candidate = Mix(color, toward, amount);
        if (Contrast(candidate, against) >= 4.5)
        {
            return candidate;
        }
    }

    return toward;
}
```

Se llama de tres maneras, una por pincel (brush) (desde `d964d9e`):

```csharp
var fill = Readable(accent, Colors.Black, Colors.White);   // behind white text: darken until white reads on it
var text = dark ? Readable(accent, Colors.White, DarkCard)  // text on the dark card #2B2B2E: lighten
                : Readable(accent, Colors.Black, LightWindow); // text on the light window #F4F5F7: darken
```

La tarjeta oscura y la ventana clara son los *peores casos* de cada paleta (el fondo oscuro más claro y el fondo
claro más oscuro), así que el texto que pasa ahí pasa en cualquier otro fondo de ese tema.

**Resultados** para algunos colores de énfasis reales (calculados con las fórmulas de arriba; el amarillo y el azul
marino están en la lista de la prueba):

| Color de énfasis | Luminancia | Relleno (texto blanco encima) | Texto, tema oscuro | Texto, tema claro |
|---|---|---|---|---|
| Azul de Earshot `#1784B4` | 0.200 | `#167DAB` (5 % más oscuro, 4.61:1) | `#459DC3` (20 % más claro, 4.61:1) | `#1577A2` (10 % más oscuro, 4.59:1) |
| Naranja predefinido `#C86A10` | 0.226 | `#B45F0E` (10 %, 4.58:1) | `#D08034` (15 %) | `#AA5A0E` (15 %, 4.61:1) |
| Amarillo pálido `#FFD700` | 0.699 | `#806C00` (50 %, 5.17:1) | sin cambios (10.06:1) | `#806C00` (50 %, 4.74:1) |
| Azul marino profundo `#001E50` | 0.015 | sin cambios (16.13:1) | `#8C9AB0` (55 %, 4.95:1) | sin cambios (14.79:1) |

El tono sigue siendo reconocible; solo se mueve el brillo, y solo lo necesario.

La prueba `AnyAccentStaysReadable` pasa ocho colores de énfasis (entre ellos el blanco puro `#FFFFFF`, el negro puro
y el amarillo y el azul marino de arriba) por `AccentBrushes` en los dos temas y comprueba 4.5:1 para el texto de
los botones y para el texto de énfasis.

> ⚠️ **Cuidado.** `amount += 0.05` suma un valor de coma flotante binario; tras veinte sumas, `amount` queda una
> pizca por encima de 1.0, así que el paso del 100 % nunca se prueba dentro del bucle. El `return toward;` final lo
> cubre (el negro o el blanco puros siempre pasan contra estos fondos), así que el resultado es el mismo.

> ⚠️ **Cuidado.** Los colores fijos de la paleta no se ajustan. Calculado con la misma fórmula, el gris de los
> encabezados de sección del tema claro `#6B7280` sobre su ventana `#F4F5F7` da unos 4.43:1, un poco por debajo de
> 4.5. Los grises del texto secundario sí pasan (oscuro `#A3A3AA` sobre la tarjeta 5.63:1, claro `#5C636E` sobre la
> ventana 5.56:1).

## Dónde aparece en Earshot

| Clase / archivo | Qué hace |
|---|---|
| [`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs) | `Luminance`, `Contrast`, `Readable`, `AccentBrushes`; escribe `E.AccentFill`, `E.OnAccent`, `E.Accent` en los recursos de la app ([ThemeService](../03-modules/app-shell-and-services.md#themeservice)) |
| [`Themes/Dark.xaml`, `Themes/Light.xaml`](../../../../src/Earshot.App/Themes/) | Las paletas; sus entradas de color de énfasis son marcadores que se sustituyen en tiempo de ejecución |
| [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) | Los botones y la página seleccionada usan `E.AccentFill` + `E.OnAccent`; los enlaces y los iconos, `E.Accent` |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | La lista de colores de énfasis muestra la muestra de cada color |
| [`tests/Earshot.App.Tests/ThemeTests.cs`](../../../../tests/Earshot.App.Tests/ThemeTests.cs) | `AnyAccentStaysReadable`, `ContrastMatchesWcag` |

Relacionado: [Accesibilidad y UI Automation](accessibility-and-ui-automation.md) (el contraste es la mitad visual de
la accesibilidad), [WPF y MVVM](../02-fundamentals/08-wpf-and-mvvm.md) (recursos y `DynamicResource`).

## 🧪 Pruébalo

Las mismas cuatro funciones en PowerShell; pégalas en una consola:

```powershell
function Get-Luminance([string]$hex) {
    $rgb = 1, 3, 5 | ForEach-Object { [Convert]::ToInt32($hex.Substring($_, 2), 16) / 255 }
    $lin = $rgb | ForEach-Object { if ($_ -le 0.03928) { $_ / 12.92 } else { [Math]::Pow(($_ + 0.055) / 1.055, 2.4) } }
    0.2126 * $lin[0] + 0.7152 * $lin[1] + 0.0722 * $lin[2]
}
function Get-Contrast([string]$a, [string]$b) {
    $la = Get-Luminance $a; $lb = Get-Luminance $b
    ([Math]::Max($la, $lb) + 0.05) / ([Math]::Min($la, $lb) + 0.05)
}
function Get-Mix([string]$hex, [string]$toward, [double]$amount) {
    $out = foreach ($i in 1, 3, 5) {
        $c = [Convert]::ToInt32($hex.Substring($i, 2), 16)
        $t = [Convert]::ToInt32($toward.Substring($i, 2), 16)
        [int][Math]::Round($c + ($t - $c) * $amount)
    }
    '#{0:X2}{1:X2}{2:X2}' -f $out[0], $out[1], $out[2]
}
function Get-Readable([string]$hex, [string]$toward, [string]$against) {
    for ($amount = 0.0; $amount -le 1.0; $amount += 0.05) {
        $candidate = Get-Mix $hex $toward $amount
        if ((Get-Contrast $candidate $against) -ge 4.5) { return $candidate }
    }
    $toward
}

Get-Contrast '#1784B4' '#FFFFFF'               # 4.2: white on Earshot blue fails AA
Get-Readable '#1784B4' '#000000' '#FFFFFF'     # #167DAB: the button fill Earshot uses
Get-Readable '#FFD700' '#000000' '#F4F5F7'     # #806C00: yellow as text on the light window
Get-Contrast '#6B7280' '#F4F5F7'               # 4.43: the light theme's section headers
```

Prueba con tu propio color de énfasis de Windows: *Configuración → Personalización → Colores* lo muestra; pon su
código hexadecimal en lugar de `#1784B4`.

## Para profundizar

- 📚 [WCAG 2.2, Understanding 1.4.3 Contrast (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)
- 📚 [Definición de luminancia relativa en WCAG 2.2](https://www.w3.org/TR/WCAG22/#dfn-relative-luminance)
- 📚 [Understanding 1.4.11 Non-text Contrast](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html)
- 📚 [sRGB (Wikipedia)](https://en.wikipedia.org/wiki/SRGB): la curva gamma que deshace el primer paso.

## Autoevaluación

1. ¿Por qué la fórmula de luminancia pondera el verde con 0.7152 y el azul solo con 0.0722?
   <details><summary>Respuesta</summary>Los ojos humanos son mucho más sensibles a la luz verde que a la azul, así
   que un cambio en el verde cambia mucho más el brillo percibido.</details>
2. Blanco sobre `#1784B4` da 4.20:1. ¿Pasa WCAG AA para texto normal? ¿Qué hace Earshot al respecto?
   <details><summary>Respuesta</summary>No (hace falta 4.5:1). `Readable` oscurece el relleno un 5 % hacia el negro,
   lo que da `#167DAB` con 4.61:1, y lo usa como `E.AccentFill`.</details>
3. ¿Por qué el texto del tema oscuro se comprueba contra `#2B2B2E` (la tarjeta) y no contra `#232325` (la ventana)?
   <details><summary>Respuesta</summary>La tarjeta es el más claro de los dos fondos oscuros, así que es el peor caso
   para el texto claro; el texto que pasa sobre ella también pasa sobre la ventana.</details>
4. Un color de énfasis amarillo pálido queda sin cambios como texto en el tema oscuro, pero se convierte en
   `#806C00` en el tema claro. ¿Por qué?
   <details><summary>Respuesta</summary>El amarillo es muy brillante (luminancia ≈ 0.70), lo que ya da un contraste
   de 10:1 con una tarjeta oscura, pero apenas contrasta con una ventana clara; ahí hay que oscurecerlo a la mitad
   para llegar a 4.5:1.</details>
5. ¿Qué tendría que comprobar una prueba para asegurar que todo color de énfasis es legible, y qué prueba lo hace?
   <details><summary>Respuesta</summary>Para una gama de colores de énfasis (incluidos los extremos), calcular los
   pinceles de los dos temas y comprobar `Contrast(fill, white) ≥ 4.5` y `Contrast(text, background) ≥ 4.5`:
   `ThemeTests.AnyAccentStaysReadable`.</details>
