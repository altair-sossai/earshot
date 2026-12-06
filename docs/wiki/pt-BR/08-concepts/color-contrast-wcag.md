# Contraste de cores (WCAG)

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** a WCAG dá uma fórmula que transforma duas cores numa *razão de contraste* entre 1:1 (a mesma
> cor) e 21:1 (preto no branco), e diz que texto normal precisa de pelo menos 4.5:1 para ser legível por pessoas
> com baixa visão moderada; o Earshot calcula essa razão para ajustar qualquer cor de destaque até o texto dela
> ficar legível.

## O problema que resolve

O Earshot deixa o usuário escolher uma cor de destaque, ou seguir a que foi escolhida no Windows. O Windows oferece
dezenas, de um amarelo-claro (`#FFD700`) a um azul-marinho escuro (`#001E50`). O destaque é usado de duas formas
bem diferentes:

- como **preenchimento** atrás de texto branco (a página selecionada na barra lateral, os botões principais);
- como **texto e ícones** sobre o fundo da janela (links, o horário numa fala encontrada, ícones).

Texto branco sobre amarelo-claro fica quase invisível; texto azul-marinho sobre o cartão cinza do tema escuro
também fica quase invisível. "Para mim parece bom" não é um teste: depende da tela, da luz do ambiente e dos olhos
de quem lê. Uma fórmula dá um número que pode ser conferido, por um teste e pelo código em tempo de execução.

## Analogia

> 💡 **Analogia.** Ler uma placa de trânsito ao anoitecer. Uma placa preta com letras brancas é legível de longe;
> uma placa cinza com letras de um cinza um pouco mais claro não é, mesmo que as duas "tenham cores diferentes". O
> que importa não é o matiz (vermelho, azul), mas o quanto o **brilho** das letras e do fundo é diferente. A
> fórmula da WCAG mede essa diferença de brilho, ponderada do jeito que os olhos humanos a percebem.

## Como funciona

### Passo 1: luminância relativa

**Luminância** é o quanto uma cor parece clara, de 0 (preto) a 1 (branco). Duas coisas a tornam mais do que "a
média de R, G e B":

1. **Telas não são lineares.** Um valor armazenado de 128 (metade de 255) não emite metade da luz; o sRGB aplica
   uma curva (gama). A fórmula primeiro desfaz essa curva, canal por canal.
2. **Os olhos são mais sensíveis ao verde**, e muito menos ao azul. Os canais lineares recebem os pesos 0.2126
   (R), 0.7152 (G), 0.0722 (B).

O código do Earshot é a definição da WCAG, linha por linha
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

**Exemplo prático: o azul do Earshot, `#1784B4`** (R=23, G=132, B=180):

| Canal | valor/255 | Linear (desfazendo o gama) | × peso |
|---|---|---|---|
| R | 0.0902 | ((0.0902 + 0.055) / 1.055)^2.4 = 0.0086 | × 0.2126 = 0.0018 |
| G | 0.5176 | 0.2307 | × 0.7152 = 0.1650 |
| B | 0.7059 | 0.4564 | × 0.0722 = 0.0330 |
| | | **Luminância** | **0.1998** |

Repare como o verde domina, embora o azul seja o maior valor armazenado.

### Passo 2: razão de contraste

```csharp
internal static double Contrast(Color a, Color b)
{
    var (la, lb) = (Luminance(a), Luminance(b));
    return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
}
```

O `+ 0.05` modela o reflexo de uma tela real (até o "preto" reflete um pouco de luz) e mantém a razão finita. O
branco tem luminância 1, então branco sobre o azul do Earshot dá (1 + 0.05) / (0.1998 + 0.05) = **4.20:1**. Preto
no branco dá 1.05 / 0.05 = 21:1, o máximo; o teste `ContrastMatchesWcag` confere exatamente isso.

### Passo 3: os limiares

| Nível | Texto normal | Texto grande (≥ 18 pt, ou 14 pt em negrito) | Ícones e bordas de controles |
|---|---|---|---|
| AA (o alvo usual) | 4.5:1 | 3:1 | 3:1 |
| AAA (reforçado) | 7:1 | 4.5:1 | — |

O Earshot mira **AA para texto normal (4.5:1)** em todo uso do destaque, o que também cobre as regras de texto
grande e de ícones. O azul dele, com 4.20:1, *reprovaria* como preenchimento atrás do texto branco de um botão.

### Passo 4: o Earshot ajusta o destaque até passar

`Readable` mistura a cor em direção ao preto (para escurecer) ou ao branco (para clarear) em passos de 5 % e para
na primeira mistura que atinge 4.5:1 contra o fundo informado:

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

Ela é chamada de três jeitos, um por pincel (brush) (a partir de `d964d9e`):

```csharp
var fill = Readable(accent, Colors.Black, Colors.White);   // behind white text: darken until white reads on it
var text = dark ? Readable(accent, Colors.White, DarkCard)  // text on the dark card #2B2B2E: lighten
                : Readable(accent, Colors.Black, LightWindow); // text on the light window #F4F5F7: darken
```

O cartão escuro e a janela clara são os *piores casos* de cada paleta (o fundo escuro mais claro, o fundo claro
mais escuro), então um texto que passa ali passa em todos os outros fundos daquele tema.

**Resultados** para alguns destaques reais (calculados com as fórmulas acima; o amarelo e o azul-marinho estão na
lista do teste):

| Destaque | Luminância | Preenchimento (texto branco sobre ele) | Texto, tema escuro | Texto, tema claro |
|---|---|---|---|---|
| Azul do Earshot `#1784B4` | 0.200 | `#167DAB` (5 % mais escuro, 4.61:1) | `#459DC3` (20 % mais claro, 4.61:1) | `#1577A2` (10 % mais escuro, 4.59:1) |
| Laranja predefinido `#C86A10` | 0.226 | `#B45F0E` (10 %, 4.58:1) | `#D08034` (15 %) | `#AA5A0E` (15 %, 4.61:1) |
| Amarelo-claro `#FFD700` | 0.699 | `#806C00` (50 %, 5.17:1) | sem mudança (10.06:1) | `#806C00` (50 %, 4.74:1) |
| Azul-marinho escuro `#001E50` | 0.015 | sem mudança (16.13:1) | `#8C9AB0` (55 %, 4.95:1) | sem mudança (14.79:1) |

O matiz continua reconhecível; só o brilho muda, e só o quanto for preciso.

O teste `AnyAccentStaysReadable` passa oito destaques (incluindo o branco puro `#FFFFFF`, o preto puro e o amarelo
e o azul-marinho acima) por `AccentBrushes` nos dois temas e afirma 4.5:1 para o texto dos botões e para o texto em
destaque.

> ⚠️ **Atenção.** `amount += 0.05` soma um valor de ponto flutuante binário; depois de vinte somas, `amount` fica um
> fio acima de 1.0, então o passo de 100 % nunca é tentado dentro do laço. O `return toward;` final cobre isso
> (preto ou branco puros sempre passam contra esses fundos), então o resultado é o mesmo.

> ⚠️ **Atenção.** As cores fixas da paleta não são ajustadas. Calculado com a mesma fórmula, o cinza dos cabeçalhos
> de seção do tema claro, `#6B7280`, sobre a janela dele, `#F4F5F7`, dá cerca de 4.43:1, um pouco abaixo de 4.5. Os
> cinzas do texto secundário passam (escuro `#A3A3AA` sobre o cartão 5.63:1, claro `#5C636E` sobre a janela
> 5.56:1).

## Onde aparece no Earshot

| Classe / arquivo | O que faz |
|---|---|
| [`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs) | `Luminance`, `Contrast`, `Readable`, `AccentBrushes`; grava `E.AccentFill`, `E.OnAccent`, `E.Accent` nos recursos do app ([ThemeService](../03-modules/app-shell-and-services.md#themeservice)) |
| [`Themes/Dark.xaml`, `Themes/Light.xaml`](../../../../src/Earshot.App/Themes/) | As paletas; as entradas de destaque delas são marcadores substituídos em tempo de execução |
| [`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml) | Os botões e a página selecionada usam `E.AccentFill` + `E.OnAccent`; links e ícones, `E.Accent` |
| [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs) | A lista de destaques mostra uma amostra de cada cor |
| [`tests/Earshot.App.Tests/ThemeTests.cs`](../../../../tests/Earshot.App.Tests/ThemeTests.cs) | `AnyAccentStaysReadable`, `ContrastMatchesWcag` |

Relacionados: [Acessibilidade e UI Automation](accessibility-and-ui-automation.md) (o contraste é a metade visual da
acessibilidade), [WPF e MVVM](../02-fundamentals/08-wpf-and-mvvm.md) (recursos e `DynamicResource`).

## 🧪 Experimente

As mesmas quatro funções em PowerShell; cole-as num console:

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

Experimente a cor de destaque do seu Windows: *Configurações → Personalização → Cores* mostra qual é; coloque o
código hexadecimal dela no lugar de `#1784B4`.

## Para ir mais fundo

- 📚 [WCAG 2.2, Understanding 1.4.3 Contrast (Minimum)](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html) (contraste mínimo)
- 📚 [Definição de luminância relativa na WCAG 2.2](https://www.w3.org/TR/WCAG22/#dfn-relative-luminance)
- 📚 [Understanding 1.4.11 Non-text Contrast](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html) (contraste de elementos que não são texto)
- 📚 [sRGB (Wikipédia)](https://en.wikipedia.org/wiki/SRGB) — a curva de gama que o primeiro passo desfaz.

## Autoavaliação

1. Por que a fórmula de luminância dá peso 0.7152 ao verde e só 0.0722 ao azul?
   <details><summary>Resposta</summary>Os olhos humanos são muito mais sensíveis à luz verde do que à azul, então uma
   mudança no verde altera muito mais o brilho percebido.</details>
2. Branco sobre `#1784B4` dá 4.20:1. Isso passa na WCAG AA para texto normal? O que o Earshot faz a respeito?
   <details><summary>Resposta</summary>Não (é preciso 4.5:1). `Readable` escurece o preenchimento 5 % em direção ao
   preto, chegando a `#167DAB` com 4.61:1, e usa essa cor como `E.AccentFill`.</details>
3. Por que o texto do tema escuro é conferido contra `#2B2B2E` (o cartão) e não contra `#232325` (a janela)?
   <details><summary>Resposta</summary>O cartão é o mais claro dos dois fundos escuros, então é o pior caso para
   texto claro; um texto que passa sobre ele também passa sobre a janela.</details>
4. Um destaque amarelo-claro fica sem mudança como texto no tema escuro, mas vira `#806C00` no tema claro. Por quê?
   <details><summary>Resposta</summary>O amarelo é muito claro (luminância ≈ 0.70), o que já dá um contraste de 10:1
   com um cartão escuro, mas quase não contrasta com uma janela clara; ele precisa ser escurecido pela metade para
   chegar a 4.5:1 ali.</details>
5. O que um teste precisaria conferir para garantir que todo destaque é legível, e qual teste faz isso?
   <details><summary>Resposta</summary>Para uma faixa de destaques (incluindo os extremos), calcular os pincéis dos
   dois temas e afirmar `Contrast(fill, white) ≥ 4.5` e `Contrast(text, background) ≥ 4.5`:
   `ThemeTests.AnyAccentStaysReadable`.</details>
