# Manual de Earshot

Earshot graba tus reuniones en línea (Teams, Google Meet, Zoom, Slack, Discord...) y las transcribe **en tu
propio equipo**. Funciona solo: cuando empieza una reunión, graba; cuando termina, la transcripción aparece en
una carpeta, con el audio al lado. Ningún bot entra en la llamada y nada se sube a internet.

Este manual es para quien **no es programador**: todo se hace en la ventana de Earshot, con clics. Si prefieres
la terminal, los comandos están al final, en [Para usuarios técnicos](#para-usuarios-técnicos).

[Read in English](manual.md) · [Leia em português](manual.pt-BR.md)

**En este manual:** [Instalar](#instalar) · [Primera vez](#la-primera-vez) · [El día a día](#el-día-a-día) ·
[Ayuda](#ayuda-en-cada-opción) · [Inicio](#inicio) · [Reuniones](#reuniones) · [Grabación](#grabación) ·
[Transcripción](#transcripción) · [Personas](#personas) · [Modelos](#modelos) · [Archivos](#archivos) ·
[Preferencias](#preferencias) · [Acerca de](#acerca-de) · [El icono](#el-icono-junto-al-reloj) ·
[Las transcripciones](#dónde-se-guardan-las-transcripciones) · [Con IA](#usarlo-con-un-asistente-de-ia) ·
[Actualizar](#actualizaciones) · [Desinstalar](#desinstalar) · [Privacidad](#privacidad-y-consentimiento) ·
[Problemas](#problemas-comunes) · [Técnico](#para-usuarios-técnicos)

> La ventana habla **español, inglés y portugués (Brasil)**. Sigue el idioma de Windows (inglés cuando Windows
> está en otro idioma) y se puede cambiar en [Preferencias](#preferencias). El tema claro u oscuro y el color de
> énfasis también siguen a Windows hasta que eliges los tuyos.

## Para qué sirve

- **No tienes que acordarte de grabar.** Earshot nota cuando una aplicación de reuniones empieza a usar el
  micrófono.
- **Graba los dos lados de la llamada:** tu voz (el micrófono) y la de los demás (el sonido del equipo).
- **Lo convierte en texto**, con la hora de cada frase y quién la dijo (*Yo*, *Persona 1*, *Persona 2*... o el
  nombre de alguien cuya voz le enseñaste a Earshot).
- **Todo se queda en tu equipo.** Internet solo se usa para descargar el modelo de voz y las actualizaciones.
- **Después**, puedes buscar lo que se dijo, volver a escuchar un fragmento o pasarle la transcripción a un
  asistente de IA para el acta, la lista de tareas y las dudas por confirmar.

## Instalar

1. Descarga **`earshot-setup.exe`** de la [última versión](https://github.com/altair-sossai/earshot/releases/latest).
2. Ábrelo. Si Windows dice *"Windows protegió tu PC"*, haz clic en **Más información → Ejecutar de todas
   formas**. El aviso aparece porque el instalador no tiene una firma digital de pago, no porque algo esté mal.
3. Avanza por las pantallas. No hace falta contraseña de administrador: Earshot se instala solo para tu usuario.
4. Al final, deja marcado **Abrir Earshot**.

Necesitas Windows 10 u 11 (64 bits) y unos 2 GB libres. Una tarjeta gráfica hace la transcripción mucho más
rápida, pero no es obligatoria.

Una vez instalado, Earshot aparece en el menú Inicio y en el escritorio como **Earshot**.

## La primera vez

La primera vez, Earshot hace unas pocas preguntas. Si dudas, déjalas como están y haz clic en **Descargar y
empezar**: las respuestas sugeridas sirven para la mayoría.

![La ventana de bienvenida de Earshot](images/es/app-setup.jpg)

| Opción | Qué significa |
|---|---|
| **Idioma de las reuniones** | El idioma que se habla en tus reuniones. Elegirlo da mejor resultado que *Detectar automáticamente*. |
| **Modelo** | El "cerebro" que convierte la voz en texto. Con tarjeta gráfica, quédate con el sugerido. Sin ella (o en un portátil sencillo), elige **large-v3-turbo-q5_0**, que es más ligero. |
| **Distinguir quién habló** | Activado, los demás participantes aparecen como *Persona 1*, *Persona 2*... en lugar de todos juntos como *Otros*. |
| **Carpeta de transcripciones** | Dónde aparecen las transcripciones. Elige una carpeta fácil de encontrar. |
| **Iniciar con Windows** | Activado, Earshot arranca solo cuando inicias sesión en Windows, así nunca te olvidas de abrirlo. |

Earshot descarga el modelo una sola vez (cerca de 1 GB; unos minutos, según tu conexión) y abre la ventana
principal. Listo: ya está esperando la próxima reunión.

## El día a día

No tienes que hacer nada. Entra en las reuniones como siempre: Earshot las graba y, unos segundos después de que
termina la llamada, la transcripción está lista.

- **Puedes cerrar la ventana.** Quien graba es Earshot en segundo plano (el
  [icono junto al reloj](#el-icono-junto-al-reloj)); la ventana es solo para mirar y configurar. Para abrirla de
  nuevo, usa el acceso directo **Earshot** del menú Inicio o haz doble clic en el icono junto al reloj.
- **Solo hay una ventana de Earshot abierta a la vez.** Si abres Earshot de nuevo, la ventana que ya estaba
  abierta pasa al frente.
- **Cada cambio se aplica al momento**, sin guardar ni reiniciar. Para las pocas opciones que necesitan
  reiniciar, una barra arriba ofrece reiniciar Earshot.

Las páginas de la izquierda siguen lo que sueles necesitar: **Inicio** y **Reuniones** para el día a día;
**Grabación**, **Transcripción** y **Personas** para lo que se graba y cómo se convierte en texto; **Modelos** y
**Archivos** para lo que queda en el disco; **Preferencias** para la propia ventana.

## Ayuda en cada opción

Cada opción tiene un **?** redondo junto a su nombre. Deja el ratón encima (o haz clic, o llega con **Tab** y
pulsa **Enter**) para leer qué hace la opción, cuándo cambiarla y el valor habitual. **Esc** la cierra. Los
lectores de pantalla leen el mismo texto.

![La ayuda junto a una opción](images/es/app-help.jpg)

## Inicio

La página que se abre primero. Arriba, el recuadro **Ahora** muestra lo que Earshot está haciendo.

![Inicio, esperando una reunión](images/es/app-home.jpg)

Durante una reunión muestra el nombre de la aplicación, cuánto tiempo lleva grabando y dos medidores: **Tú** (tu
micrófono) y **Otros** (el sonido del equipo). Si los medidores se mueven cuando alguien habla, todo va bien.

![Inicio, grabando una reunión](images/es/app-home-recording.jpg)

| Botón | Qué hace |
|---|---|
| **Descartar** | Deja de grabar esta reunión y borra lo grabado (pregunta antes). Earshot sigue esperando la próxima. |
| **Pausar 1 h** / **Reanudar** | No graba nada durante una hora / vuelve a grabar antes. |
| **Iniciar** | Aparece cuando Earshot está detenido: vuelve a activar la grabación automática. |
| **Abrir última transcripción** | Abre la transcripción más reciente. |
| **Abrir carpeta de transcripciones** | Abre la carpeta con todas. |

Después de una reunión, el recuadro muestra la transcripción en curso, con una barra de progreso. Si una
transcripción falla, aparece un aviso rojo con el botón **Reintentar** (el audio se guarda, no se pierde nada).

Más abajo, **Reuniones recientes** muestra las cinco últimas, con **Abrir**; **Ver todas** lleva a la página
Reuniones.

## Reuniones

Todas las reuniones transcritas, de la más nueva a la más antigua.

![Página Reuniones](images/es/app-meetings.jpg)

**Para encontrar la reunión en la que se dijo algo**, escribe en el cuadro de búsqueda. La búsqueda ignora
acentos y mayúsculas y muestra cada frase encontrada, con la hora y quién la dijo. Usa el filtro de al lado para
buscar solo hoy, en los últimos 7 días o en los últimos 30 días.

![Buscando en las reuniones](images/es/app-search.jpg)

Cada reunión también puede mostrar sus **detalles**: un asunto (en lugar del título de la ventana), un resumen
corto, las personas que participaron y algunas etiquetas. **Haz clic en una etiqueta** para ver las demás
reuniones que la tienen. Los detalles vienen del resumen de tu asistente de IA o de un modelo de lenguaje: en tu
equipo o de un proveedor de IA que elijas (mira [Modelos](#modelos)); la búsqueda también los revisa.

En cada reunión:

| Botón | Qué hace |
|---|---|
| **Abrir** | Abre la transcripción. |
| Icono de etiqueta | Escribe (de nuevo) los detalles de esta reunión con el modelo de lenguaje elegido (solo cuando está descargado, o la clave del proveedor está guardada). |
| Icono de documento | Abre el resumen, cuando lo hay (escrito por un asistente de IA, mira [Con IA](#usarlo-con-un-asistente-de-ia)). |
| Icono de persona | Va a la página Personas para enseñar la voz de alguien de esta reunión. |
| Icono de carpeta | Muestra el archivo en su carpeta. |

## Grabación

Cuándo graba Earshot y qué graba.

![Página Grabación](images/es/app-recording.jpg)

| Sección | Qué puedes hacer |
|---|---|
| **Cuándo grabar** | *Iniciar con Windows*. *Modo de grabación*: automático, cuando una reunión usa el micrófono, o siempre. *Empezar después de*: ignora pruebas de micrófono y clips cortos. *Esperar antes de terminar*: no corta una reunión en una pausa. *Reunión más corta*: descarta grabaciones muy cortas. *Aplicaciones ignoradas*: aplicaciones que nunca deben iniciar una grabación (un juego, un chat de voz). |
| **Qué grabar** | El *Micrófono* (el predeterminado de Windows o uno concreto) y *Grabar a las otras personas* (déjalo activado: así se graba la voz de los demás). |
| **Capturas de pantalla** | Activa o desactiva las capturas durante las reuniones, la *Combinación de teclas* (por defecto `Shift + Win + X`) y el *Sonido de cámara*. |

### Capturas de pantalla durante una reunión

¿Hay algo en pantalla que vale la pena guardar (una diapositiva, una hoja de cálculo)? Pulsa
**`Shift + Win + X`**. Un "clic" suave y un borde azul alrededor de la ventana lo confirman. La captura entra en
la transcripción en el minuto en que se tomó.

## Transcripción

Cómo la voz se convierte en texto.

![Página Transcripción](images/es/app-transcription.jpg)

- **Transcribir las reuniones** (desactivado, Earshot solo graba el audio); **Idioma de las reuniones**;
  **Transcribir durante la grabación** (la transcripción está lista justo después del final). **Modelo en uso**
  muestra el modelo; **Cambiar...** lleva a la página Modelos.
- En **Precisión**: el **Vocabulario**, nombres que salen mal (clientes, sistemas, siglas): escribe uno y haz
  clic en *Agregar*. **Contexto**: una frase sobre el tema de tus reuniones. **Omitir silencios**, **Quitar
  frases inventadas** y **Quitar eco**: déjalos activados.

## Personas

Quién dijo qué. Con **Distinguir quién habló** activado, los demás participantes aparecen como *Persona 1*,
*Persona 2*... Para ver **nombres reales**, enséñale a Earshot la voz de las personas que suelen estar en tus
reuniones.

![Página Personas](images/es/app-people.jpg)

| Sección | Qué puedes hacer |
|---|---|
| **Quién habló** | *Distinguir quién habló*; *Número de personas* (0 = Earshot lo averigua; si sabes cuántas personas hablan, indícalo); *Sensibilidad de la separación*; *Varias personas en mi micrófono* (una sala de reuniones con un solo micrófono). Los *Modelos de personas* (unos 32 MB) son necesarios para todo esto; **Descargar** los obtiene. |
| **Nombres en el texto** | *Tu nombre* (por defecto: *Yo*); *Los demás, juntos* (por defecto: *Otros*); *Personas desconocidas* (`Persona {n}` se convierte en *Persona 1*, *Persona 2*...); *Certeza del reconocimiento*. |
| **Voces que Earshot conoce** | Las voces ya enseñadas. El botón de papelera olvida una. |
| **Enseñar una voz** | Mira abajo. |

Para enseñar una voz:

1. En **Nombre**, escribe el nombre de la persona (por ejemplo, *Ana*).
2. En **De una reunión**, elige una reunión en la que habló bastante.
3. En **Quién es en el texto**, elige cómo aparece en esa transcripción (por ejemplo, *Persona 2*). Si dudas,
   abre la transcripción y compruébalo.
4. Haz clic en **Aprender**.

A partir de ahí, cuando se reconoce la voz de Ana, las nuevas transcripciones muestran **Ana** en lugar de
*Persona N*. Enseñar a la misma persona desde otra reunión hace el reconocimiento más fiable. También puedes usar
**un archivo de audio** solo con la voz de esa persona (20 segundos o más): **De un archivo de audio → Elegir
archivo...**.

Para aprender de una reunión, Earshot necesita su grabación original: deja **Guardar las grabaciones** activado
(página Archivos). Solo se guarda una "huella" numérica de la voz, nunca el audio.

## Modelos

El modelo es lo que convierte la voz en texto. Los modelos más grandes cometen menos errores pero son más lentos.

![Página Modelos](images/es/app-models.jpg)

- **Descargar** descarga un modelo; **Usar** pasa a usarlo a partir de la próxima reunión. El que está en uso
  tiene la etiqueta **En uso**.
- **Sin tarjeta gráfica**, **large-v3-turbo-q5_0** es la mejor opción: casi la misma precisión, mucho más rápido.
- En **Velocidad**, *Usar la tarjeta gráfica* instala el soporte que acelera la transcripción en tarjetas NVIDIA
  (las demás tarjetas se usan sin instalar nada). *Carpeta de modelos* muestra dónde se guardan.

### Detalles de las reuniones

Más abajo, **Detalles de las reuniones** decide qué muestra la página Reuniones de cada reunión:

- *Mostrar en la lista de reuniones*: el asunto, el resumen, las personas y las etiquetas de cada reunión.
- *Usar los detalles de los resúmenes de agentes de IA*: cuando tu asistente de IA analiza una reunión, los
  escribe al principio de su resumen. Son los mejores.
- *Escribirlos después de cada reunión*: un modelo de lenguaje los escribe unos segundos después de cada
  transcripción.
- *Quién los escribe*:
  - **Este equipo**: un pequeño **modelo de lenguaje**, sin enviar nada a internet. Descarga uno en **Modelo de
    lenguaje** antes (se recomienda **qwen3.5-4b**, de 3 GB; también funciona sin tarjeta gráfica, solo que más
    lento).
  - **Anthropic (Claude)**, **OpenAI (GPT)** o **Google (Gemini)**: su API, con tu propia clave. Suele dar
    mejores detalles, pero **la transcripción de cada reunión se envía a esa empresa**, que la cobra en tu
    cuenta (la página muestra cuánto cuesta, más o menos, cada hora de reunión). Crea una clave en el sitio de
    la empresa (*Obtener clave*), pégala en *Clave de API* y haz clic en **Guardar**: Earshot la guarda en el
    Administrador de credenciales de Windows, la prueba y muestra solo sus últimos caracteres. Después elige el
    *Modelo* (*Actualizar lista* muestra todos los que tu clave puede usar). Define un límite de gasto en el
    sitio de la empresa. Si la empresa falla, la reunión simplemente se queda sin detalles.
- *Reuniones anteriores* → **Escribir detalles** hace lo mismo con todas las reuniones que aún no los tienen.

Un modelo pequeño acierta con el asunto y las etiquetas, pero su resumen a veces atribuye una frase a la persona
equivocada, porque no sabe quién es cada "Persona".

## Archivos

Dónde se guarda todo, y durante cuánto tiempo.

![Página Archivos](images/es/app-files.jpg)

| Sección | Qué puedes hacer |
|---|---|
| **Transcripciones** | La *Carpeta de transcripciones* (**Cambiar...**) y qué *Audio junto al texto* (la reunión completa en un archivo, por defecto). |
| **Grabaciones** | *Guardar las grabaciones* (necesario para enseñar voces desde una reunión y para transcribirla de nuevo) y dónde están. |
| **Limpieza** | Después de cuántos días se borran las reuniones antiguas (por defecto: 30; 0 = nunca), y si se borran los audios y las transcripciones antiguos. Earshot solo borra lo que él mismo creó. |
| **Archivos de Earshot** | Abre el archivo de configuración (todas las opciones, incluso las que no aparecen en la ventana) y los registros, útiles para entender un problema. |

## Preferencias

Cómo se ve la ventana y cómo te habla.

![Página Preferencias](images/es/app-preferences.jpg)

| Sección | Qué puedes hacer |
|---|---|
| **Apariencia** | *Idioma* (Igual que Windows, Português (Brasil), English, Español: la ventana se vuelve a abrir en esta página en el nuevo idioma). *Tema*: claro, oscuro o igual que Windows. *Color de énfasis*: el color de los botones y de la página seleccionada, el de Windows o uno de la lista. El texto sobre él siempre se mantiene legible. |
| **Notificaciones** | *Avisos de Windows* cuando empieza una grabación y cuando una transcripción está lista. |
| **Actualizaciones** | *Buscar actualizaciones* e *Instalar actualizaciones automáticamente* (solo cuando no hay una reunión en curso). |
| **Integraciones** | *Usar con Claude Code (MCP)* copia el comando que conecta la búsqueda de reuniones con un asistente. *Comando después de cada reunión* ejecuta un comando tuyo con la transcripción (para copiarla a otro lugar automáticamente). |

Con *Igual que Windows*, un cambio en Windows (**Configuración → Personalización → Colores**) aparece en la
ventana al momento.

## Acerca de

La versión instalada, enlaces a este manual, la página del proyecto, informar de un problema y las novedades de
cada versión, y los créditos.

![Página Acerca de](images/es/app-about.jpg)

El pie de todas las páginas muestra el estado actual (a la izquierda), el modelo en uso y, a la derecha,
**Buscar actualizaciones** con la versión instalada.

## El icono junto al reloj

Incluso con la ventana cerrada, Earshot se queda en el área de notificaciones, junto al reloj (si no lo ves, haz
clic en la flecha **^**).

| El icono muestra | Significa |
|---|---|
| Solo el icono | Esperando una reunión. |
| Punto rojo | Grabando una reunión. |
| Distintivo naranja que se va llenando | Transcribiendo una reunión que terminó. |
| Distintivo gris de pausa | La grabación está en pausa. |

Haz doble clic en el icono para abrir la ventana de Earshot. Con el **botón derecho**, el menú (en inglés) tiene
**Open Earshot** (abre la ventana), accesos a la última transcripción y a la carpeta, descartar la reunión
actual, pausar una hora y **Exit Earshot** (cierra Earshot: las reuniones no se graban hasta que lo abras de
nuevo).

## Dónde se guardan las transcripciones

En la carpeta que elegiste, una carpeta por día y un archivo por reunión:

```text
2026-12-04\
  1400-ms-teams-revision-del-contrato.md     <- la transcripción
  1400-ms-teams-revision-del-contrato.mp3    <- el audio de la reunión
```

El archivo `.md` es texto plano: se abre en el Bloc de notas, VS Code, Obsidian o cualquier editor. Cada frase
lleva la hora y quién habló:

```markdown
**[00:00:05] Persona 1:** Buenos días. ¿Empezamos por la integración de pagos?
**[00:00:11] Yo:** Claro. La API tiene que estar lista a finales de enero.
```

¿Algo parece raro? Reproduce el `.mp3` en el mismo minuto: el reconocimiento de voz a veces se equivoca con
nombres y números (el [Vocabulario](#transcripción) ayuda).

## Usarlo con un asistente de IA

Las transcripciones funcionan muy bien con un asistente (ChatGPT, Claude, Gemini, Copilot...): adjunta el archivo
`.md` y pide, por ejemplo:

> Esta es la transcripción automática de una reunión (puede tener errores de reconocimiento de voz). "Yo" soy yo.
> Dame un resumen corto, las decisiones, las tareas que tengo que hacer, los plazos y las dudas por confirmar.

Recuerda que enviar una transcripción a un asistente en la nube saca su contenido de tu equipo: comprueba lo que
permiten tu empresa y los participantes.

## Actualizaciones

Con **Instalar actualizaciones automáticamente** activado (página Preferencias), Earshot se actualiza solo, sin
que hagas nada, y solo cuando no hay una reunión en curso. Para actualizar al momento, haz clic en **Buscar
actualizaciones** en el pie. La ventana se cierra y se vuelve a abrir en la nueva versión. También puedes
descargar y ejecutar el nuevo instalador encima del anterior: tu configuración y tus reuniones se mantienen.

## Desinstalar

**Configuración de Windows → Aplicaciones → Aplicaciones instaladas → Earshot → Desinstalar.**

El desinstalador cierra Earshot y elimina el programa. Por defecto **conserva** la configuración, los modelos
descargados, las voces y las grabaciones, por si lo vuelves a instalar. Para borrarlos también, marca la opción
de borrar también la configuración, los modelos, las voces y las grabaciones. Tus **transcripciones nunca las
borra** el desinstalador: borra su carpeta tú mismo si quieres.

## Privacidad y consentimiento

- **Avisa a los participantes** de que la reunión se está grabando y transcribiendo, y sigue las normas de tu
  empresa y la ley (RGPD, LGPD...).
- El audio y las transcripciones se quedan en tu equipo. Earshot solo se conecta a internet para descargar modelos
  y buscar actualizaciones.
- Los registros de Earshot nunca contienen lo que se dijo.

## Problemas comunes

| Problema | Qué hacer |
|---|---|
| La reunión no se grabó | En la página Inicio, comprueba que el recuadro **Ahora** no esté detenido ni en pausa. En la página Grabación, revisa el **Micrófono** y las *Aplicaciones ignoradas*. |
| Aparece "no se pudieron transcribir" | El audio se guardó. Haz clic en **Reintentar** en la página Inicio. Si vuelve a fallar, abre los **Registros** (página Archivos); normalmente el disco está lleno. |
| Cada frase aparece dos veces (Yo y Otros) | Estás usando altavoces: usa auriculares, o deja **Quitar eco** activado (página Transcripción). |
| Los nombres y términos salen mal | Agrégalos al **Vocabulario** y elige el **Idioma de las reuniones** correcto (página Transcripción). |
| La transcripción tarda demasiado | Sin tarjeta gráfica, usa el modelo **large-v3-turbo-q5_0** (página Modelos). Con NVIDIA, instala *Usar la tarjeta gráfica* (página Modelos). |
| Demasiadas o muy pocas personas | Indica el **Número de personas** (página Personas). |
| Un juego u otra aplicación inicia grabaciones | Agrega la aplicación a **Aplicaciones ignoradas** (página Grabación). |
| Las pruebas de micrófono se convierten en grabaciones | Sube **Empezar después de** (página Grabación), por ejemplo a 15 segundos. |

¿Sigues con problemas? Abre una [incidencia en GitHub](https://github.com/altair-sossai/earshot/issues) contando
lo que pasó (sin pegar el contenido de las reuniones). Los registros están en `%LOCALAPPDATA%\Earshot\logs`.

## Para usuarios técnicos

Earshot son dos programas instalados uno al lado del otro:

- **`earshot.exe`**, la línea de comandos. Es el que graba: se ejecuta en segundo plano
  (`earshot run --background`), con el icono junto al reloj.
- **`earshot-app.exe`**, la ventana que describe este manual. No graba nada: muestra y controla la grabadora de
  `earshot.exe` y edita el mismo archivo de configuración.

Por eso los dos nunca graban la misma reunión dos veces, y solo hay una ventana abierta a la vez: abrir la ventana
cierra el panel de la terminal (`earshot run`), y abrir cualquiera de los dos de nuevo trae al frente el que ya
estaba abierto. *Iniciar con Windows* registra el mismo comando en ambos. Todo lo que hace la ventana también se
puede hacer en una terminal:

| En la ventana | En una terminal |
|---|---|
| Primera configuración | `earshot config` |
| Cambiar una opción | `earshot config set Transcription.Language es` (`earshot config show` las muestra todas) |
| Idioma de la ventana | `EARSHOT_LANG=es`, `en` o `pt` (variable de entorno; tiene prioridad sobre Windows y Preferencias) |
| Buscar | `earshot search "factura" --since 7d` |
| Personas (voces) | `earshot voices add Ana --transcript <archivo.md> --speaker "Persona 2"` · `earshot voices` · `earshot voices remove Ana` |
| Modelos | `earshot models download large-v3-turbo-q5_0 --use` · `earshot gpu install` |
| Vocabulario | `earshot vocabulary add Kubernetes "Proyecto Fénix"` |
| Iniciar con Windows | `earshot startup enable` / `disable` |
| Actualizar | `earshot update` |
| Estado y problemas | `earshot status` · `earshot devices` · `earshot retry` |

El [README](../README.md) (en inglés) explica cada comando, la arquitectura, las integraciones con agentes de IA
(`earshot skill install`, `earshot mcp`) y cómo compilar el proyecto.

---

La disposición de la ventana de Earshot se inspiró en [Handy](https://github.com/cjpais/Handy) (solo la
organización de los elementos en pantalla; el código no tiene relación con el suyo).
