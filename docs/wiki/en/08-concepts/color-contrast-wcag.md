# Color contrast (WCAG)

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** WCAG gives a formula that turns two colors into a *contrast ratio* between 1:1 (the same
> color) and 21:1 (black on white), and says normal text needs at least 4.5:1 to be readable by people with
> moderately low vision; Earshot computes that ratio to adjust any accent color until its text is readable.

## The problem it solves

Earshot lets the user pick an accent color, or follow the one chosen in Windows. Windows offers dozens, from a
pale yellow (`#FFD700`) to a deep navy (`#001E50`). The accent is used in two very different ways:

- as a **fill** behind white text (the selected page in the sidebar, the main buttons);
- as **text and icons** on the window's background (links, the time in a found line, icons).

White text on pale yellow is almost invisible; navy text on the dark theme's grey card is almost invisible too.
"Looks fine to me" is not a test: it depends on the screen, the light in the room and the reader's eyes. A
formula gives a number that can be checked, by a test and by code at run time.

## Analogy

> 💡 **Analogy.** Reading a road sign at dusk. A black sign with white letters is readable from far away; a grey
> sign with slightly lighter grey letters is not, even if both "have a different color". What matters is not the
> hue (red, blue) but how different the **brightness** of letters and background is. WCAG's formula measures that
> brightness difference, weighted the way human eyes perceive it.

## How it works

### Step 1: relative luminance

**Luminance** is how bright a color looks, from 0 (black) to 1 (white). Two things make it more than "the
average of R, G and B":

1. **Screens are not linear.** A stored value of 128 (half of 255) does not emit half the light; sRGB applies a
   curve (gamma). The formula first undoes it, channel by channel.
2. **Eyes are most sensitive to green**, much less to blue. The linear channels are weighted 0.2126 (R), 0.7152
   (G), 0.0722 (B).

Earshot's code is the WCAG definition, line for line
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

**Worked example: Earshot's blue, `#1784B4`** (R=23, G=132, B=180):

| Channel | value/255 | Linear (undo gamma) | × weight |
|---|---|---|---|
| R | 0.0902 | ((0.0902 + 0.055) / 1.055)^2.4 = 0.0086 | × 0.2126 = 0.0018 |
| G | 0.5176 | 0.2307 | × 0.7152 = 0.1650 |
| B | 0.7059 | 0.4564 | × 0.0722 = 0.0330 |
| | | **Luminance** | **0.1998** |

Notice how green dominates although blue is the largest stored value.

### Step 2: contrast ratio

```csharp
internal static double Contrast(Color a, Color b)
{
    var (la, lb) = (Luminance(a), Luminance(b));
    return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
}
```

The `+ 0.05` models the glare of a real screen (even "black" reflects some light) and keeps the ratio finite.
White has luminance 1, so white on Earshot blue is (1 + 0.05) / (0.1998 + 0.05) = **4.20:1**. Black on white is
1.05 / 0.05 = 21:1, the maximum; test `ContrastMatchesWcag` checks exactly that.

### Step 3: the thresholds

| Level | Normal text | Large text (≥ 18 pt, or 14 pt bold) | Icons and control borders |
|---|---|---|---|
| AA (the usual target) | 4.5:1 | 3:1 | 3:1 |
| AAA (enhanced) | 7:1 | 4.5:1 | — |

Earshot aims at **AA for normal text (4.5:1)** for every accent use, which also covers the large-text and icon
rules. Its 4.20:1 blue would *fail* as a fill behind white button text.

### Step 4: Earshot adjusts the accent until it passes

`Readable` mixes the color toward black (to darken) or white (to lighten) in 5 % steps and stops at the first mix
that reaches 4.5:1 against the given background:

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

It is called three ways, one per brush (from `d964d9e`):

```csharp
var fill = Readable(accent, Colors.Black, Colors.White);   // behind white text: darken until white reads on it
var text = dark ? Readable(accent, Colors.White, DarkCard)  // text on the dark card #2B2B2E: lighten
                : Readable(accent, Colors.Black, LightWindow); // text on the light window #F4F5F7: darken
```

The dark card and light window are the *worst cases* of each palette (the lightest dark background, the darkest
light one), so text that passes there passes on every other background of that theme.

**Results** for some real accents (computed with the formulas above; the yellow and navy are in the test's list):

| Accent | Luminance | Fill (white text on it) | Text, dark theme | Text, light theme |
|---|---|---|---|---|
| Earshot blue `#1784B4` | 0.200 | `#167DAB` (5 % darker, 4.61:1) | `#459DC3` (20 % lighter, 4.61:1) | `#1577A2` (10 % darker, 4.59:1) |
| Orange preset `#C86A10` | 0.226 | `#B45F0E` (10 %, 4.58:1) | `#D08034` (15 %) | `#AA5A0E` (15 %, 4.61:1) |
| Pale yellow `#FFD700` | 0.699 | `#806C00` (50 %, 5.17:1) | unchanged (10.06:1) | `#806C00` (50 %, 4.74:1) |
| Deep navy `#001E50` | 0.015 | unchanged (16.13:1) | `#8C9AB0` (55 %, 4.95:1) | unchanged (14.79:1) |

The hue stays recognisable; only the brightness moves, and only as much as needed.

Test `AnyAccentStaysReadable` runs eight accents (including pure white `#FFFFFF`, pure black, and the yellow and
navy above) through `AccentBrushes` in both themes and asserts 4.5:1 for the button text and the accent text.

> ⚠️ **Watch out.** `amount += 0.05` adds a binary floating-point value; after twenty additions `amount` is a hair
> above 1.0, so the 100 % step is never tried inside the loop. The final `return toward;` covers it (pure black or
> white always passes against these backgrounds), so the result is the same.

> ⚠️ **Watch out.** The fixed palette colors are not adjusted. Computed with the same formula, the light theme's
> section-header grey `#6B7280` on its window `#F4F5F7` is about 4.43:1, a little under 4.5. The secondary text
> greys pass (dark `#A3A3AA` on the card 5.63:1, light `#5C636E` on the window 5.56:1).

## Where it appears in Earshot

| Class / file | What it does |
|---|---|
| [`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs) | `Luminance`, `Contrast`, `Readable`, `AccentBrushes`; writes `E.AccentFill`, `E.OnAccent`, `E.Accent` into the app's resources ([ThemeService](../03-modules/app-shell-and-services.md#themeservice)) |
| [`Themes/Dark.xaml`, `Themes/Light.xaml`](../../../../src/Earshot.App/Themes/) | The palettes; their accent entries are placeholders replaced at run time |
| [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) | Buttons and the selected page use `E.AccentFill` + `E.OnAccent`; links and icons `E.Accent` |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | The accent list shows each color's swatch |
| [`tests/Earshot.App.Tests/ThemeTests.cs`](../../../../tests/Earshot.App.Tests/ThemeTests.cs) | `AnyAccentStaysReadable`, `ContrastMatchesWcag` |

Related: [Accessibility and UI Automation](accessibility-and-ui-automation.md) (contrast is the visual half of
accessibility), [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md) (resources and `DynamicResource`).

## 🧪 Try it

The same four functions in PowerShell; paste them into a console:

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

Try your own Windows accent: *Settings → Personalization → Colors* shows it; put its hex code in place of
`#1784B4`.

## Going deeper

- 📚 [WCAG 2.2, Understanding 1.4.3 Contrast (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)
- 📚 [WCAG 2.2 definition of relative luminance](https://www.w3.org/TR/WCAG22/#dfn-relative-luminance)
- 📚 [Understanding 1.4.11 Non-text Contrast](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html)
- 📚 [sRGB (Wikipedia)](https://en.wikipedia.org/wiki/SRGB) — the gamma curve the first step undoes.

## Self-check

1. Why does the luminance formula weigh green at 0.7152 and blue at only 0.0722?
   <details><summary>Answer</summary>Human eyes are far more sensitive to green light than to blue, so a change in
   green changes perceived brightness much more.</details>
2. White on `#1784B4` is 4.20:1. Does it pass WCAG AA for normal text? What does Earshot do about it?
   <details><summary>Answer</summary>No (4.5:1 is needed). `Readable` darkens the fill 5 % toward black, giving
   `#167DAB` at 4.61:1, and uses that as `E.AccentFill`.</details>
3. Why is the dark-theme text checked against `#2B2B2E` (the card) and not `#232325` (the window)?
   <details><summary>Answer</summary>The card is the lighter of the two dark backgrounds, so it is the worst case
   for light text; text that passes on it passes on the window too.</details>
4. A pale yellow accent stays unchanged as text in the dark theme but becomes `#806C00` in the light theme. Why?
   <details><summary>Answer</summary>Yellow is very bright (luminance ≈ 0.70), which already contrasts 10:1 with a
   dark card, but barely contrasts with a light window; it must be darkened by half to reach 4.5:1 there.</details>
5. What would a test need to check that every accent is readable, and which test does it?
   <details><summary>Answer</summary>For a range of accents (including extremes), compute the brushes for both
   themes and assert `Contrast(fill, white) ≥ 4.5` and `Contrast(text, background) ≥ 4.5`:
   `ThemeTests.AnyAccentStaysReadable`.</details>
