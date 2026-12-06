# Captura de tela

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** capturar uma janela no Windows significa encontrar o retângulo dela em **pixels físicos** e
> copiar esses pixels do *device context* da tela para um bitmap, que você então salva como PNG.

## O problema que resolve

Durante uma reunião, alguém compartilha um slide ou um diagrama. A transcrição diz "como vocês podem ver aqui…", mas o
"aqui" se perde. O atalho de captura de tela do Earshot guarda a imagem: ele copia a janela que está na frente naquele
momento e a guarda ao lado da transcrição, no momento certo.

Parece trivial, mas há armadilhas:

- **Quais pixels?** As janelas do Windows 10/11 têm bordas de redimensionamento *invisíveis*, então o "retângulo da
  janela" é alguns pixels maior do que o que você vê.
- **Quais unidades?** Com a escala de exibição (125 %, 150 %…), um programa que não tem DPI awareness recebe
  coordenadas *escaladas* que não batem com os pixels reais.
- **Quais monitores?** Com vários monitores, a área de trabalho é um único grande espaço de coordenadas, e as
  coordenadas podem ser negativas.
- **Qual método?** Pedir a uma janela que se pinte (`PrintWindow`) dá uma imagem preta ou vazia para muitos apps
  renderizados pela GPU, como os baseados em Chromium.
- **Qual momento?** O Earshot desenha um contorno em volta das janelas capturadas; o contorno da captura anterior não
  pode aparecer na próxima imagem.

## Analogia

> 💡 **Analogia.** A tela é uma grande parede de fotos impressas. Capturar uma janela é colocar uma moldura de papelão
> na parede e fotocopiar o que está dentro dela. Você precisa medir a moldura nos centímetros reais da parede (pixels
> físicos), não num esboço encolhido da parede (coordenadas escaladas), e tirar da parede o seu próprio post-it (o
> contorno) antes de copiar.
> Onde a analogia falha: uma parede só mostra o que está por cima. Se outra janela cobrir parte da capturada, a cópia
> também mostra a que está cobrindo. O Earshot aceita isso, porque ele captura a janela **da frente**.

## Como funciona

### Device contexts e BitBlt

Um **device context** (DC) é um handle GDI para "algo em que dá para desenhar ou de onde dá para ler": uma janela, uma
impressora, um bitmap em memória ou a tela inteira (`GetDC(NULL)`). O `BitBlt` ("bit block transfer") copia um
retângulo de pixels de um DC para outro. O último parâmetro é uma *operação raster*:

| Valor | Nome | Significado |
|---|---|---|
| `0x00CC0020` | `SRCCOPY` | Copia os pixels de origem como estão. |
| `0x40000000` | `CAPTUREBLT` | Inclui também as janelas *em camadas* (menus, dicas de ferramenta, sobreposições translúcidas) como aparecem na tela. |

### DPI awareness

Um processo ou uma thread diz ao Windows como lida com a escala de exibição. Se não diz nada, o Windows mente para ele:
informa as coordenadas como se a tela estivesse a 100 % e estica as suas janelas. Uma thread que é **per-monitor DPI
aware (v2)** recebe pixels físicos reais em todos os monitores, mesmo quando os monitores usam escalas diferentes. A
thread de capturas do Earshot define isso logo de início:

```csharp
// Physical pixels for window bounds, screen copy and the outline, on every monitor.
SetThreadDpiAwarenessContext(PerMonitorAwareV2);
```

(`PerMonitorAwareV2` é `-4`, o valor de `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`.)

### A tela virtual

Todos os monitores juntos formam a **tela virtual**. O canto superior esquerdo do monitor principal é (0, 0); um
monitor à esquerda dele tem X negativo. O `GetSystemMetrics` dá a esquerda (76), o topo (77), a largura (78) e a altura
(79) da tela virtual.

### O quadro visível

O `GetWindowRect` inclui as bordas de redimensionamento invisíveis. O Desktop Window Manager (DWM, o compositor que
desenha todas as janelas) conhece o quadro visível: `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS = 9)`. O
Earshot pergunta primeiro ao DWM e recorre ao `GetWindowRect` se precisar.

### A captura do Earshot, passo a passo

```mermaid
flowchart TD
    A[GetForegroundWindow] --> B{"janela ok?<br/>não minimizada (IsIconic)<br/>não é a área de trabalho/barra de tarefas<br/>limites encontrados"}
    B -- sim --> C[bounds = limites estendidos do quadro DWM<br/>title = texto da janela]
    B -- não --> D[bounds = monitor sob o mouse<br/>GetCursorPos + MonitorFromPoint]
    C --> E[intersecção com a tela virtual]
    D --> E
    E --> F{vazio?}
    F -- sim --> X[InvalidOperationException:<br/>fora da tela]
    F -- não --> G[novo Bitmap de 24 bits<br/>BitBlt a partir de GetDC NULL<br/>SRCCOPY + CAPTUREBLT]
    G --> H[CapturedImage: bitmap, limites, título]
    H --> I[no thread pool: bytes PNG, salvos com a reunião]
```

O coração disso, do [`WindowCapture.cs`](../../../../src/Earshot.Cli/Screenshots/WindowCapture.cs):

```csharp
var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
try
{
    using (var graphics = Graphics.FromImage(bitmap))
    {
        var target = graphics.GetHdc();
        var screen = GetDC(IntPtr.Zero);
        try
        {
            // CAPTUREBLT includes layered windows (menus, tooltips, overlays) as they are shown.
            // (Graphics.CopyFromScreen rejects that flag combination.)
            if (!BitBlt(target, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SrcCopy | CaptureBlt))
            {
                throw new Win32Exception();
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
            graphics.ReleaseHdc(target);
        }
    }

    return new CapturedImage(bitmap, bounds, title);
}
catch
{
    bitmap.Dispose();
    throw;
}
```

Pontos a notar:

- Os dois DCs são liberados no `finally`. Um DC é um recurso GDI limitado; vazar um por captura de tela quebraria aos
  poucos o desenho no processo inteiro.
- `bounds.X` e `bounds.Y` são coordenadas de **origem** na tela virtual, então podem ser negativas.
- RGB de 24 bits: capturas de tela não precisam de transparência, e o PNG fica menor sem canal alfa.
- O bitmap recebe dispose se algo falhar; senão, a posse passa para o `CapturedImage`.

### Exemplo completo

*Números ilustrativos.* Dois monitores: um principal de 2560×1440 a 150 % e um secundário de 1920×1080 posicionado à
esquerda dele.

| Valor | |
|---|---|
| Tela virtual | X = -1920, Y = 0, largura = 4480, altura = 1440 |
| Janela do Teams no secundário, `GetWindowRect` | (-1607, 93) – (-293, 1007) |
| Limites estendidos do quadro DWM | (-1600, 100) – (-300, 1000) → 1300×900 |
| `BitBlt` | copia 1300×900 pixels a partir da posição de tela (-1600, 100) para o bitmap em (0, 0) |

Sem per-monitor awareness, a mesma janela poderia ser informada em unidades escaladas, e a cópia cortaria parte da
janela ou incluiria parte da vizinha.

### Por que copiar a tela e não pedir à janela?

O `PrintWindow` pede a uma janela que se pinte no seu DC. Muitos apps que desenham com a GPU (Chromium, Electron,
WebView2 — Teams, WhatsApp, navegadores) devolvem uma imagem preta ou em branco desse jeito. Copiar o que está **na
tela** funciona para qualquer app, porque o DWM já compôs os pixels finais. O comentário da classe diz isso: "Copying
the screen (instead of asking the window to paint itself) works with every kind of app, including GPU-rendered
Chromium/WebView2 windows such as Teams, WhatsApp and browsers."

A contrapartida: partes cobertas são copiadas como aparecem (cobertas), e a janela precisa estar na tela.

### Mantendo o contorno fora da imagem

Depois de uma captura, o Earshot desenha um breve contorno colorido em volta da área (azul `RGB(0,120,212)` = salva,
vermelho `RGB(214,40,40)` = falhou). É uma janela sempre no topo, que deixa os cliques passarem e não se ativa. Antes
da próxima captura, o `CaptureFeedback.Dismiss` a fecha e espera o DWM:

```csharp
_flash.Dispose();
_flash = null;
DwmFlush(); // wait until the screen no longer shows it
```

O `DwmFlush` retorna depois da próxima passada de composição do DWM, então a tela já não mostra o contorno quando o
`BitBlt` roda.

## Onde aparece no Earshot

| Classe | O que faz |
|---|---|
| [`WindowCapture`](../03-modules/cli-screenshots.md#windowcapture-e-capturedimage) | Escolhe a área, faz a intersecção com a tela virtual, faz o `BitBlt` para um bitmap. |
| [`CapturedImage`](../03-modules/cli-screenshots.md#windowcapture-e-capturedimage) | O bitmap, os seus limites e o título da janela; `ToPng()` codifica com `ImageFormat.Png`. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Define per-monitor DPI awareness na sua thread; captura nessa thread, codifica e salva no pool. |
| [`CaptureFeedback`](../03-modules/cli-screenshots.md#capturefeedback-e-flashform) | O contorno (`FlashForm`) e o som; `Dismiss` + `DwmFlush` antes de cada captura. |
| `SessionStore.AddScreenshot` ([core-pipeline.md](../03-modules/core-pipeline.md)) | Guarda o PNG com a reunião; ele é copiado para o lado da transcrição (por exemplo `1400-teams/00-12-34.png`, desde o commit `6799fa8`). |

## 🧪 Experimente

Este trecho de PowerShell captura a tela principal com o `CopyFromScreen` do .NET (mais simples que o `BitBlt` do
Earshot, sem `CAPTUREBLT`) para uma pasta temporária. Ele não mexe no Earshot.

```powershell
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
"Primary screen as this process sees it: $($b.Width) x $($b.Height)"
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
$out = Join-Path $env:TEMP "earshot-capture-test.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"Saved $out"
```

Se a sua escala de exibição estiver acima de 100 %, compare o tamanho informado com a sua resolução real: o PowerShell
pode não ser per-monitor DPI aware, então os números (e a imagem) podem sair escalados ou cortados. É exatamente por
isso que o Earshot chama `SetThreadDpiAwarenessContext` primeiro.

## Para ir mais fundo

- 📚 [`BitBlt` (Microsoft Learn)](https://learn.microsoft.com/windows/win32/api/wingdi/nf-wingdi-bitblt)
- 📚 [Device contexts](https://learn.microsoft.com/windows/win32/gdi/device-contexts)
- 📚 [High DPI desktop application development](https://learn.microsoft.com/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows)
- 📚 [The virtual screen](https://learn.microsoft.com/windows/win32/gdi/the-virtual-screen)
- 📚 [`DwmGetWindowAttribute` and `DWMWA_EXTENDED_FRAME_BOUNDS`](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)
- 📚 [`DwmFlush`](https://learn.microsoft.com/windows/win32/api/dwmapi/nf-dwmapi-dwmflush)
- 📚 [Windows Graphics Capture](https://learn.microsoft.com/windows/uwp/audio-video-camera/screen-capture), a API moderna que o Earshot não usa

## Autoavaliação

1. Por que o Earshot usa `DWMWA_EXTENDED_FRAME_BOUNDS` antes do `GetWindowRect`?
   <details><summary>Resposta</summary>O <code>GetWindowRect</code> inclui as bordas de redimensionamento invisíveis do Windows 10/11; os limites estendidos do quadro do DWM são o quadro visível, então a imagem não fica com uma faixa de fundo em volta.</details>
2. O que dá errado sem per-monitor DPI awareness com escala de 150 %?
   <details><summary>Resposta</summary>O Windows informa coordenadas escaladas, que não batem com os pixels físicos que o <code>BitBlt</code> copia, então a imagem sai cortada ou deslocada.</details>
3. Quando o Earshot captura um monitor inteiro em vez de uma janela?
   <details><summary>Resposta</summary>Quando não há janela em primeiro plano, quando ela está minimizada, quando é a área de trabalho ou a barra de tarefas (Progman, WorkerW, Shell_TrayWnd, Shell_SecondaryTrayWnd), ou quando os limites dela não podem ser lidos. Ele pega o monitor sob o mouse.</details>
4. Por que copiar a tela em vez de usar o `PrintWindow`?
   <details><summary>Resposta</summary>Apps renderizados pela GPU (Chromium, WebView2) muitas vezes não pintam nada via <code>PrintWindow</code>; a tela composta sempre tem os pixels deles.</details>
5. O que poderia aparecer na imagem sem o `DwmFlush` no `Dismiss`?
   <details><summary>Resposta</summary>Possivelmente o contorno colorido da captura anterior, porque a tela talvez ainda não tenha sido redesenhada quando o <code>BitBlt</code> roda.</details>
6. Por que `bounds.X` pode ser negativo?
   <details><summary>Resposta</summary>As coordenadas da tela virtual começam no canto superior esquerdo do monitor principal; um monitor posicionado à esquerda ou acima dele tem coordenadas negativas.</details>
