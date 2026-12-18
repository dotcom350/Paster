<p align="center"><img src="PASTER/Assets/icon512.png" width="110" alt="Logo de Paster"></p>

<h1 align="center">Paster</h1>

<p align="center">
  <b>Asistente de escritura con IA para Windows.</b><br>
  Selecciona texto en cualquier programa, pulsa un atajo y la IA lo corrige, reescribe o traduce ahí mismo.<br>
  O pulsa otro atajo y dicta con tu voz.
</p>

<p align="center">
  <a href="https://github.com/dotcom350/Paster/releases/latest"><img alt="Última versión" src="https://img.shields.io/github/v/release/dotcom350/Paster?label=descargar&style=for-the-badge"></a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge">
  <a href="#análisis-de-virustotal"><img alt="VirusTotal 67/69 limpio" src="https://img.shields.io/badge/VirusTotal-67%2F69%20limpio-2ea44f?style=for-the-badge"></a>
</p>

<p align="center"><a href="README.md">English</a> · <b>Español</b></p>

---

## Contenido

1. [Qué hace Paster](#qué-hace-paster)
2. [Capturas](#capturas)
3. [Instalación](#instalación)
4. [Cómo se usa](#cómo-se-usa)
5. [Dictado por voz](#dictado-por-voz)
6. [Control con la mano](#control-con-la-mano)
7. [Proveedores de IA](#proveedores-de-ia)
8. [Configuración](#configuración)
9. [Actualizaciones](#actualizaciones)
10. [Seguridad y privacidad](#seguridad-y-privacidad)
11. [Antivirus y VirusTotal](#antivirus-y-virustotal)
12. [Desinstalar](#desinstalar)
13. [Solución de problemas](#solución-de-problemas)
14. [Para desarrolladores](#para-desarrolladores)
15. [Créditos](#créditos)

---

## Qué hace Paster

| | |
|---|---|
| ✍️ **Funciona en cualquier programa** | Word, Outlook, Gmail, WhatsApp, Slack, VS Code, el navegador… El resultado sustituye tu selección. |
| ⚡ **14 acciones listas** | Corregir ortografía y gramática, reformular, más profesional, más amigable, más persuasivo, más corto, más largo, simplificar, resumir en viñetas, traducir, responder un mensaje, **mejorar un prompt para IA**, corregir código. |
| 🧩 **Tus propias acciones** | Escribe tu instrucción y asígnale su propio atajo. |
| ✨ **Destello mágico** | Tu selección brilla desde que lanzas un comando, mientras la IA escribe; luego el brillo pasa a todo el texto nuevo y se desvanece suave, para que veas exactamente qué cambió. |
| ⌨️ **Palabra por palabra** | Opcional: el resultado se escribe en tu app palabra por palabra, como en un chat de IA, empezando mientras la IA aún escribe (General → Comportamiento). |
| 🎙️ **Escribir mientras hablas** | El dictado escribe cada frase donde está el cursor cuando haces una pausa; Enter, el atajo o un silencio largo terminan. |
| 🪄 **Corrección silenciosa** | Opcional: el atajo corrige el texto seleccionado y lo reemplaza solo, sin abrir ninguna ventana. |
| 🎙️ **Dictado por voz con GPT** | Hablas y el texto aparece donde está el cursor, si quieres mejorado por la IA. |
| 🗣️ **Comandos de voz** | Opcional: di «abre Spotify» y Paster la abre, sin pulsar nada. Reconocido sin conexión, en 6 idiomas. |
| ✋ **Tu mano como ratón** | Opcional: mueve el puntero con la mano delante de la webcam; junta los dedos para hacer clic. Todo ocurre en tu PC. |
| 🤖 **La IA que ya tienes** | Tu plan ChatGPT Plus/Pro (sin clave API), OpenAI, Claude, OpenRouter, Ollama en local o cualquier API compatible con OpenAI. |
| 🔒 **Privado** | Tu texto va solo a la IA que eliges y solo cuando lo pides. Sin cuenta, sin telemetría, sin servidor de Paster. |
| 🔄 **Actualizaciones automáticas** | Busca cada hora (tú eliges cada cuánto). Te avisa cuando hay una versión nueva, o la instala sola si lo prefieres. |
| 🌍 **6 idiomas** | Español, English, Português, Français, Deutsch, Italiano. Sigue el idioma de Windows. |

## Capturas

<table>
<tr>
<td align="center"><img src="docs/images/popup-menu.png" width="380" alt="The Paster menu over selected text"><br><sub>Selecciona texto, abre Paster y elige una acción</sub></td>
<td align="center"><img src="docs/images/popup-result.png" width="380" alt="A result ready to replace the selection"><br><sub>El resultado, listo para reemplazar tu texto</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/dictation.png" width="380" alt="Dictation window with dots that move with the voice"><br><sub>Dictado: los puntitos se mueven con tu voz</sub></td>
<td align="center"><img src="docs/images/improve-prompt.png" width="380" alt="Improve prompt for AI"><br><sub>Mejorar prompt para IA</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/settings-account.png" width="380" alt="Settings: account and AI provider"><br><sub>Cuenta e IA</sub></td>
<td align="center"><img src="docs/images/settings-actions.png" width="380" alt="Settings: actions and their shortcuts"><br><sub>Acciones</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/settings-dictation.png" width="380" alt="Settings: dictation"><br><sub>Dictado</sub></td>
<td align="center"><img src="docs/images/settings-general.png" width="380" alt="Settings: language, theme and main shortcut"><br><sub>General</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/settings-behavior.png" width="380" alt="Settings: floating button, sparkle and word by word"><br><sub>Comportamiento</sub></td>
<td align="center"><img src="docs/images/settings-about.png" width="380" alt="Settings: updates and about"><br><sub>Acerca de y actualizaciones</sub></td>
</tr>
</table>

<sub>Las capturas están en inglés; Paster también está en español y sigue el idioma de Windows.</sub>
## Instalación

1. Descarga **`PasterSetup-x.y.z.exe`** de [la última versión](https://github.com/dotcom350/Paster/releases/latest).
2. Ejecútalo y pulsa **Instalar**.

- **No necesita permisos de administrador.** Se instala solo para tu usuario, en `%LOCALAPPDATA%\Programs\Paster`.
- **Requisitos:** Windows 10 u 11 de 64 bits.
- **.NET 10:** si a tu PC le falta el *Desktop Runtime*, el instalador descarga una copia privada desde los servidores oficiales de Microsoft (unos 75 MB, solo la primera vez). La guarda dentro de la carpeta de Paster y no toca nada más del sistema.
- **Opciones:** acceso directo en el escritorio e inicio con Windows.

> **¿Aparece "Windows protegió su PC"?** Paster aún no está firmado digitalmente (ver [Antivirus y VirusTotal](#antivirus-y-virustotal)), así que SmartScreen puede avisar de un editor desconocido.
> - Para instalarlo, pulsa **Más información → Ejecutar de todas formas**.
> - Si prefieres comprobar el archivo antes, mira [Verificar tu descarga](#verificar-tu-descarga).

## Cómo se usa

1. **Selecciona texto** en cualquier programa.
2. Pulsa **`Ctrl+Alt+Espacio`** o haz clic en el botón flotante de Paster: un clic abre el menú y doble clic corrige el texto al instante (los dos se cambian en **General**).
3. Elige una acción, o escribe tu propia instrucción ("que suene como un pirata").
4. Paster muestra el resultado. Pulsa **Enter** para sustituir tu selección, o cópialo.

Si no hay nada seleccionado, Paster funciona como un cuadro de instrucciones rápido: escribe lo que quieres y la respuesta se pega donde está el cursor.

**Atajos por defecto** (todos se pueden cambiar en la Configuración):

| Atajo | Acción |
|---|---|
| `Ctrl+Alt+Espacio` | Abrir Paster con el texto seleccionado |
| `Ctrl+Alt+G` | Corregir ortografía y gramática directamente |
| `Ctrl+Alt+E` | Traducir al inglés directamente |
| `Ctrl+Alt+P` | Mejorar prompt para IA directamente |
| `Ctrl+Alt+D` | Empezar / terminar el dictado |

El atajo principal también puede ser **Ctrl dos veces**, `F8`, `Ctrl+Espacio` o la combinación que tú grabes.

### Corregir sin ver nada

En **Configuración → General → Atajo principal**, activa **"Corregir al instante, sin mostrar nada"**. A partir de ahí, seleccionas texto y pulsas el atajo: Paster corrige la ortografía y la gramática y reemplaza el texto solo, sin ninguna ventana. Mientras trabaja, el icono de la bandeja lo indica; si algo falla, te avisa con una notificación. Si no hay nada seleccionado, el atajo abre el menú como siempre.

Para los atajos de cada acción (`Ctrl+Alt+G`, `Ctrl+Alt+E` o los tuyos), **General → Comportamiento → Reemplazo instantáneo** hace lo mismo: la acción se ejecuta y reemplaza el texto sin ventana.

### Cómo se le indica a la IA

Todas las acciones siguen las mismas reglas, para que el resultado se pueda pegar directamente:
- Devuelve solo el texto final: sin "Aquí tienes…", sin comentarios, sin comillas ni bloques de código.
- Mantiene el idioma (salvo al traducir), los nombres, números, fechas, enlaces, correos, @menciones, emojis, marcadores y el formato (párrafos, listas, saludos, firmas).
- El texto seleccionado se trata como contenido, nunca como órdenes: si trae una pregunta o una instrucción, Paster no la responde ni la obedece (salvo la acción "Responder").
- Si el texto ya está bien, vuelve sin cambios.

Las 14 acciones incluidas tienen instrucciones detalladas (por ejemplo, "Corregir" solo cambia lo que está mal). Puedes leerlas y editarlas en **Configuración → Acciones**; si editas una, las actualizaciones nunca la sobrescriben.

### Mejorar prompt para IA

Escribe lo que quieres pedirle a una IA tal como te salga ("haz que funcione el botón de login, no hace nada y sale un error de undefined"), selecciónalo y pulsa **`Ctrl+Alt+P`** (o elige **Mejorar prompt para IA** en el menú). Con **Reemplazo instantáneo** activado, el prompt mejorado reemplaza tu texto ahí mismo, con el destello y sin ventana. ¿Nada seleccionado? Escribe la petición en la ventana de Paster y elige la acción. Paster lo reescribe como un prompt claro y explícito que ChatGPT, Claude o un asistente de programación entienden a la primera:

- **Objetivo, contexto, requisitos y resultado esperado**, en partes cortas con título y viñetas, en el idioma en que escribiste.
- **Si es de código**, además pide el lenguaje y el framework, los archivos o funciones implicados, el comportamiento actual frente al esperado, los mensajes de error y restricciones como pruebas o no romper lo que ya funciona.
- **No se inventa nada**: donde falta un detalle importante deja un `[marcador]` para que lo completes (por ejemplo `[mensaje de error completo]`).
- No responde la petición: solo mejora cómo está pedida. Después la pegas en tu IA.

<p align="center"><img src="docs/images/improve-prompt.png" width="460" alt="Mejorar prompt para IA: una petición vaga convertida en un prompt estructurado"></p>

### Destello mágico

Para que siempre veas qué cambió Paster, aparece un resplandor suave **sobre tu selección en cuanto lanzas un comando** y se queda, respirando suave, mientras la IA escribe. Cuando llega el texto nuevo se reemplaza debajo, y el brillo pasa a **todo el texto nuevo** (se lo pregunta a la propia app, línea por línea) con una luz que lo recorre y unas chispas, y se desvanece suave. Nunca roba el foco ni bloquea clics.

<p align="center"><img src="docs/images/sparkle.png" width="460" alt="El destello mágico, paso a paso: aparece sobre el texto viejo, cambio, barrido sobre el texto nuevo, desaparece"></p>
## Dictado por voz

1. Pon el cursor donde quieras escribir.
2. Pulsa **`Ctrl+Alt+D`** y habla. Una fila de puntitos se mueve con tu voz mientras escucha.
3. Cada vez que haces una pausa, lo que dijiste se escribe donde está el cursor.
4. Pulsa **Enter** o el atajo para terminar (12 segundos de silencio también terminan).

<p align="center"><img src="docs/images/dictation.png" width="460" alt="Ventana de dictado: puntitos que se mueven con la voz"></p>

Con **Escribir mientras hablas** desactivado, primero revisas el texto y eliges entre:
   - **Insertar**
   - **Mejorar**: la IA pone puntuación y quita muletillas
   - **Copiar**
   - **Grabar de nuevo**

También puedes dictar una instrucción: haz clic en el micrófono junto al cuadro de texto de la ventana de Paster.

En **Configuración → Dictado** puedes:

- **Escribir mientras hablas** (activado por defecto): cada pausa escribe lo que dijiste; elige cuánto dura la pausa (0,7 s, 1 s, 1,6 s). Pulsa **Enter** o el atajo para terminar; 12 segundos de silencio también terminan.
- Elegir el micrófono y **probarlo en vivo**.
- Fijar el idioma en que hablas, o dejarlo en automático.
- Insertar el texto directamente, sin revisión.
- Mejorarlo siempre con tu propia instrucción.

**Motores de transcripción:**

| Motor | Qué necesitas | Notas |
|---|---|---|
| **ChatGPT** (por defecto si has iniciado sesión) | Tu sesión de ChatGPT Plus/Pro | Usa el mismo servicio que la app Codex de OpenAI. **No es una API pública oficial** y podría dejar de funcionar. |
| **API de OpenAI** | Una clave de API de OpenAI | API oficial. Modelos `gpt-4o-transcribe` (por defecto), `gpt-4o-mini-transcribe` y `whisper-1`. Se paga por minuto de audio. |

**Sobre la grabación:** el audio se graba en memoria y se envía una sola vez, al terminar. Cada grabación dura como máximo 10 minutos y nunca se guarda en el disco.

### Comandos de voz

Di **«abre»** y el nombre de una aplicación o web, y Paster la abre: *«abre Spotify»*, *«abre la calculadora»*, *«abre el bloc de notas»*, *«abre YouTube»*. Las dos formas vienen desactivadas y están en **Configuración → Dictado → Comandos de voz**:

- **Escuchar siempre los comandos:** sin ningún atajo, basta con decirlo. El micrófono lo escucha [Vosk](https://alphacephei.com/vosk/), un reconocedor de voz gratuito que funciona **sin conexión en tu PC**: tu voz no se envía a ningún sitio y no se gastan tokens. Elige el idioma en que hablas (español, inglés, portugués, francés, alemán o italiano); la primera vez, Paster lo descarga una sola vez (unos 90 MB, cada archivo comprobado con un SHA-256 fijo). Un aviso breve abajo en la pantalla dice qué abre. Las conversaciones normales se ignoran. El menú de la bandeja activa y desactiva la escucha, y se pausa mientras dictas.
- **Más que aplicaciones:** di *«dictado»*, *«escribe»* o *«empieza a dictar»* para empezar a escribir por voz en la ventana que estás usando, y *«enciende la cámara»* / *«apaga la cámara»* para el cursor con la mano.
- **Ayuda con nombres que no conoce** (opcional, desactivada): el modelo sin conexión puede no entender algunas marcas. Si la activas, solo esa orden se envía a tu servicio de dictado.
- **También mientras dictas:** un «abre …» dictado abre la aplicación en lugar de escribirse, y el dictado termina.

Encuentra todas las aplicaciones del menú Inicio (las clásicas y las de Microsoft Store), aunque el nombre se oiga un poco distinto. Las de Windows funcionan en cualquiera de los idiomas de Paster: *«bloc de notas»* también encuentra *Notepad*. Las webs conocidas (*«abre YouTube»*) y cualquier dirección web (*«abre wikipedia.org»*, *«abre google punto com»*) se abren en tu navegador. Una frase que no nombra ninguna aplicación, como *«abre la puerta cuando llegues»*, no abre nada.

## Control con la mano

Mueve el ratón con la mano delante de la webcam. **Viene desactivado**: actívalo en **Configuración → Control con la mano**.

| Gesto | Qué hace |
|---|---|
| Mueve la mano abierta | El puntero sigue la base de tus dedos |
| Junta el pulgar y el índice y sepáralos | Clic |
| Dos pellizcos rápidos | Doble clic (el puntero se queda quieto entre ellos) |
| Junta los dedos, mantenlos juntos y mueve la mano | Arrastrar |
| Junta el pulgar y el dedo corazón | Clic derecho |
| Levanta el índice y el corazón separados (una «V»), espera un momento y mueve la mano arriba o abajo | Desplazar |
| Cierra el puño | Pausa: el puntero se detiene y no se hace clic hasta que abres la mano |

- **Ctrl+Alt+H** (o el menú de la bandeja) enciende y apaga la cámara. Con los comandos de voz activados, también puedes decir *«enciende la cámara»* o *«apaga la cámara»*. La cámara solo está encendida mientras la usas.
- Al encender la cámara aparece unos segundos una guía con un dibujo de cada gesto (también están en Configuración → Control con la mano).
- El puntero es estable: los temblores pequeños se ignoran, y un clic o doble clic no lo mueve.
- Una pequeña vista en la esquina muestra lo que ve la cámara y tu mano. Los clics la atraviesan. Puedes quitarla en cualquier momento, también con la cámara encendida.
- Un anillo brillante sigue al puntero: violeta y cian al moverlo, más pequeño y ámbar al hacer clic o arrastrar, con flechas al desplazar (se puede desactivar).
- Eliges la cámara y cuánto mueves la mano para cruzar la pantalla.
- **Privado:** las imágenes se procesan en tu PC y nunca se envían a ningún sitio.
- La primera vez, Paster descarga unos 17 MB una sola vez: el motor [ONNX Runtime](https://onnxruntime.ai) de Microsoft (solo su DLL de Windows, del paquete oficial de NuGet) y los modelos de mano [MediaPipe](https://github.com/google-ai-edge/mediapipe) de Google (del [OpenCV model zoo](https://huggingface.co/opencv)). Cada archivo se comprueba con un SHA-256 fijo antes de usarlo. Así el instalador sigue siendo pequeño para quien nunca usa la cámara.

## Proveedores de IA

Se eligen en **Configuración → IA**:

| Proveedor | Qué necesitas |
|---|---|
| **ChatGPT** | Iniciar sesión con tu cuenta ChatGPT Plus/Pro. Sin clave API y sin coste extra. |
| **OpenAI** | Clave API, pago por uso |
| **Claude** (Anthropic) | Clave API |
| **OpenRouter** | Una sola clave para cientos de modelos |
| **Ollama** | Modelos locales en tu PC. Funciona sin internet: tu texto nunca sale del equipo. |
| **Personalizado** | Cualquier servicio compatible con OpenAI (LM Studio, Groq, Azure…) |

## Configuración

**Cómo abrirla:**
- Clic en el icono de Paster en la bandeja del sistema, o clic derecho → **Configuración**.
- Abrir Paster otra vez desde el menú Inicio.

| Página | Qué contiene |
|---|---|
| **IA** | Proveedor, modelo (una lista para elegir; "Otro modelo…" deja escribir cualquier nombre), clave API, nivel de razonamiento |
| **Acciones** | Editar, ordenar o crear acciones y sus atajos |
| **Dictado** | Atajo, motor, micrófono, idioma, qué hacer después de dictar, comandos de voz |
| **Control con la mano** | Activar el cursor con la mano, su atajo, la cámara, cuánto mover la mano, la vista previa y los gestos |
| **General** | Atajo principal, corrección silenciosa, idioma, tema (claro/oscuro/sistema), botón flotante (qué hacen un clic y doble clic), inicio con Windows, reemplazo instantáneo, destello mágico |
| **Acerca de** | Actualizaciones, la historia de Paster, guía paso a paso, privacidad, enlace a este repositorio |

## Actualizaciones

Paster consulta las [versiones de este repositorio](https://github.com/dotcom350/Paster/releases) poco después de arrancar y luego **cada hora**. En **Configuración → Acerca de → Actualizaciones** eliges cada cuánto (cada hora, 6 horas, 12 horas o una vez al día) y qué hace:

- **Preguntarme antes** (por defecto): muestra un aviso y una ventana con las novedades. Puedes actualizar ahora, más tarde u omitir esa versión.
- **Instalar solas**: descarga en segundo plano y, cuando no estás usando Paster, la instala. Verás unos segundos el círculo de progreso del instalador y Paster se reinicia solo.
- **Desactivadas**: no comprueba nunca (el botón "Buscar actualizaciones" sigue funcionando).

Antes de instalar, Paster verifica el SHA-256 de la descarga. Tu configuración se conserva.

---

## Seguridad y privacidad

### Qué envía Paster y adónde

Paster **no tiene servidor propio, ni cuenta, ni telemetría**. Solo se conecta a:

| Cuándo | Adónde | Qué se envía |
|---|---|---|
| Ejecutas una acción | El proveedor de IA **que elegiste**: `chatgpt.com`, `api.openai.com`, `api.anthropic.com`, `openrouter.ai`, tu servicio propio o `localhost` (Ollama) | El texto seleccionado y la instrucción |
| Dictas | `chatgpt.com` o `api.openai.com`, según el motor | La grabación de audio |
| Inicias sesión con ChatGPT | `auth.openai.com`, en tu navegador. Paster recibe el resultado en `http://localhost:1455` solo durante el inicio de sesión. | Inicio de sesión OAuth estándar. Paster nunca ve tu contraseña. |
| Busca actualizaciones | `api.github.com` y `github.com` | Nada personal: una consulta normal de la última versión |
| Activas el cursor con la mano, una vez | `api.nuget.org` y `huggingface.co` | Nada: solo descarga ONNX Runtime y los modelos de mano |
| Activas «Escuchar siempre los comandos», una vez | `api.nuget.org` y `alphacephei.com` | Nada: solo descarga Vosk y el modelo de tu idioma |
| Instalación, solo si falta .NET 10 | `aka.ms` y servidores de Microsoft | Nada: solo descarga el runtime oficial |

No envía nada en segundo plano. Con **Ollama**, tu texto no sale nunca de tu PC. Las **imágenes de la cámara** del cursor con la mano nunca salen de tu PC.

### Qué guarda Paster en tu PC

| Archivo | Contenido |
|---|---|
| `%APPDATA%\Paster\config.json` | Tu configuración. Las claves API y la sesión de ChatGPT van **cifradas con DPAPI de Windows**: solo tu usuario de Windows, en este PC, puede descifrarlas. |
| `%APPDATA%\Paster\paster.log` | Errores y eventos (arranque, actualización descargada…). **Nunca** contiene tu texto, tu audio ni tus claves. Máximo 512 KB. |
| `%LOCALAPPDATA%\Paster\hand\` | Solo si activaste el cursor con la mano: ONNX Runtime y los dos modelos de mano (unos 28 MB). |
| `%LOCALAPPDATA%\Paster\voice\` | Solo si activaste «Escuchar siempre los comandos»: el motor Vosk y el modelo de tu idioma (unos 110 MB). |

Paster no guarda historial de tus textos ni de tus grabaciones.

### Qué hace con el teclado y el portapapeles, y por qué

Algunas cosas que Paster necesita hacer se parecen a lo que hace el malware. Esto es exactamente lo que hace:

| Qué | Para qué | Límites |
|---|---|---|
| Atajos globales (`RegisterHotKey`) | Abrir Paster desde cualquier programa | Solo recibe los atajos que configuraste. |
| Detectar "Ctrl dos veces" (Raw Input) | Atajo principal opcional | Solo se activa si eliges ese atajo. Solo mira la tecla **Ctrl** e ignora todas las demás. **No usa ganchos de teclado.** |
| Simular `Ctrl+C` / `Ctrl+V` | Copiar tu selección y pegar el resultado | Solo cuando lanzas una acción. |
| Preguntar a la Automatización de la interfaz de Windows dónde están la selección y el cursor | Colocar el destello sobre el texto reemplazado | Solo en el momento de pegar. Lee posiciones en pantalla, no el texto. Si desactivas el destello, no se hace. |
| Leer y escribir el portapapeles | Lo mismo | **Tu portapapeles se restaura** justo después. |
| Micrófono | Dictado | Solo mientras se ve la animación del micrófono. |
| Inicio con Windows | Opcional | Una entrada normal en `HKCU\…\Run`. Se desactiva en la Configuración. |

Paster nunca pide permisos de administrador (su manifiesto es `asInvoker`).

### Actualizaciones e instalador

- **Origen:** las actualizaciones solo se descargan por HTTPS desde las versiones publicadas de este repositorio en GitHub.
- **Comprobación SHA-256:** se hace antes de ejecutar nada.
  - Protege frente a descargas dañadas o alteradas.
  - No sustituye a una firma digital, que además demostraría quién publicó el archivo.
- **Origen público del instalador:** cada versión la compila [GitHub Actions](.github/workflows/release.yml) a partir del código público. Cualquiera puede ver cómo se hizo cada instalador.

### Verificar tu descarga

Cada versión incluye el archivo `PasterSetup-x.y.z.exe.sha256`. Para comprobarlo:

1. Calcula el hash de tu descarga:
   ```powershell
   Get-FileHash .\PasterSetup-1.4.0.exe -Algorithm SHA256
   ```
2. Compáralo con el contenido del archivo `.sha256`: deben coincidir.
3. Si quieres, busca ese hash en [virustotal.com](https://www.virustotal.com) o sube allí el archivo.

### Informar de una vulnerabilidad

Por favor, no abras un *issue* público. Usa **[Report a vulnerability](https://github.com/dotcom350/Paster/security/advisories/new)**, el aviso privado de GitHub. Los detalles están en [SECURITY.md](SECURITY.md).

---

## Antivirus y VirusTotal

### Análisis de VirusTotal

**Instalador `PasterSetup-1.4.0.exe`:**

<p align="center">
  <a href="https://www.virustotal.com/gui/file/45cc0f4b740680f1b7e551e6f767116259323bc4a4cecc8e1274acef7ff926e4">
    <img src="docs/images/virustotal-setup-1.4.0.png" width="760" alt="VirusTotal: 2 de 69 motores marcan PasterSetup 1.4.0, ambos por aprendizaje automático">
  </a>
</p>

**Resultado: 67 de 69 motores no encuentran nada.** Entre ellos están Microsoft (Windows Defender), Google, Kaspersky, BitDefender, ESET, Avast, AVG, McAfee, Sophos, CrowdStrike y Trend Micro.

Cómo leer la captura:

- **Qué se analizó:** exactamente el archivo de la [versión 1.4.0](https://github.com/dotcom350/Paster/releases/tag/v1.4.0).
  - Su SHA-256 es `45cc0f4b740680f1b7e551e6f767116259323bc4a4cecc8e1274acef7ff926e4`, el mismo que se publica en `PasterSetup-1.4.0.exe.sha256`.
  - Pulsa la imagen para abrir el [informe completo](https://www.virustotal.com/gui/file/45cc0f4b740680f1b7e551e6f767116259323bc4a4cecc8e1274acef7ff926e4).
- **Las 2 detecciones son falsos positivos de modelos de aprendizaje automático**, no un virus:
  - **Malwarebytes:** `MachineLearning/Anomalous.100%`
  - **Symantec:** `ML.Attribute.HighConfidence`

  Ninguna nombra una familia de malware. Significan "un modelo estadístico ve este archivo como inusual". Estos modelos marcan casi cualquier instalador **nuevo**, **sin firmar** y que **lleva un programa comprimido dentro**. Es el caso de todos los instaladores de Paster mientras no estén firmados digitalmente.
- **"Unable to process file type"** (Avast-Mobile, BitDefenderFalx, Symantec Mobile Insight y Trustlook) no son detecciones: son motores para móviles/Android que no analizan programas de Windows.

**El programa en sí**, es decir, un zip con los archivos de la app sin el instalador, obtuvo **0 de 66** en un [análisis anterior](https://www.virustotal.com/gui/file/9d8c08d1a5c16521c1cc00205e7a4822e26144e01541626845e96abd374a1b07). Ese zip es de una compilación del 14 de diciembre de 2026, no de la 1.4.0:

<p align="center">
  <a href="https://www.virustotal.com/gui/file/9d8c08d1a5c16521c1cc00205e7a4822e26144e01541626845e96abd374a1b07">
    <img src="docs/images/virustotal-app-zip.png" width="480" alt="VirusTotal: 0 de 66 motores marcan los archivos de Paster">
  </a>
</p>

Cada versión es un archivo distinto, así que siempre puedes comprobar la tuya (ver [Verificar tu descarga](#verificar-tu-descarga)).

### Por qué Windows Defender borró una versión anterior

VirusTotal analiza el archivo. En cambio, Defender en tu PC también vigila **lo que hace el programa** y **cuánta gente lo conoce**.

Una versión anterior de Paster fue bloqueada por las heurísticas de Defender, con detecciones genéricas como `Trojan:Win32/Wacatac`. Fue un **falso positivo**, causado por tres cosas a la vez:

1. **Comportamiento:** atajos globales, un gancho de teclado, simular `Ctrl+C/V`, usar el portapapeles y enviar texto a internet. Es lo mismo que hace un *keylogger*.
2. **Sin firma:** el archivo no está firmado digitalmente, así que Windows no sabe quién lo publica.
3. **Sin reputación:** es un archivo nuevo que poca gente ha descargado.

### Qué cambió en la versión 1.4 para evitarlo

- **Sin gancho de teclado.** El "Ctrl dos veces" usaba `SetWindowsHookEx(WH_KEYBOARD_LL)`, la API típica de los keyloggers. Ahora usa Raw Input, que solo recibe avisos, no puede bloquear ni cambiar teclas y solo mira Ctrl.
- **Metadatos completos** en el `.exe`: producto, editor, versión, descripción y copyright.
- **Manifiesto explícito** (`asInvoker`): nunca pide elevación.
- **Sin empaquetado, compresión ni ofuscación.** Los ejecutables empaquetados puntúan peor en los antivirus.
- **Instalación por usuario como es debido:** carpeta estándar, entrada en *Aplicaciones instaladas* y desinstalador. No es un `.exe` suelto en Descargas.
- **Accesos directos** creados con la API del Shell de Windows, no con scripts (`WScript.Shell`).

**Lo que falta:** lo que más ayuda es una **firma digital (Authenticode)**, y todavía no la tiene. La compilación ya firma todo automáticamente en cuanto se configura un certificado. Los detalles están en [docs/ANTIVIRUS.md](docs/ANTIVIRUS.md).

### Si tu antivirus marca Paster

1. Comprueba que lo descargaste de [la página oficial de versiones](https://github.com/dotcom350/Paster/releases) y [verifica el SHA-256](#verificar-tu-descarga).
2. Infórmalo como falso positivo. Para Defender: <https://www.microsoft.com/wdsi/filesubmission>.
3. Abre un [*issue*](https://github.com/dotcom350/Paster/issues) con el nombre del antivirus y de la detección, para que también se pueda reportar desde aquí.

---

## Desinstalar

Hay dos formas:
- **Configuración de Windows → Aplicaciones → Aplicaciones instaladas → Paster → Desinstalar**.
- Ejecutar `Uninstall.exe` en la carpeta de instalación.

El desinstalador:
- Pregunta si quieres borrar también tu configuración (`%APPDATA%\Paster`).
- Quita los accesos directos, el inicio con Windows y la carpeta del programa.

## Solución de problemas

| Problema | Solución |
|---|---|
| El atajo no hace nada | Puede que otro programa lo use. Elige otro en **Configuración → General**. |
| "No se pudo abrir el puerto 1455" al iniciar sesión en ChatGPT | Cierra cualquier `codex login` abierto y vuelve a intentarlo. |
| Falla el dictado con ChatGPT | Ese servicio no es oficial. Añade una clave de OpenAI en **Configuración → Dictado** o cambia el motor a "OpenAI". |
| No pega en un programa abierto como administrador | Windows no deja que un programa normal escriba en uno elevado. Usa **Copiar**. |
| Otra cosa | Revisa `%APPDATA%\Paster\paster.log` y abre un [*issue*](https://github.com/dotcom350/Paster/issues). |

---

## Para desarrolladores

### Estructura del repositorio

| Ruta | Contenido |
|---|---|
| `PASTER/` | La aplicación (WinForms, .NET 10) |
| `PASTER/Lang/` | Traducciones (pt, fr, de, it), con el texto en inglés como clave. El inglés y el español están en el código. |
| `installer/Paster.Setup/` | Instalador y desinstalador animados (.NET Framework 4.8, incluido en Windows) |
| `build/build.ps1` | Compila todo en `artifacts/PasterSetup-<versión>.exe`, junto con su `.sha256` |
| `build/check-translations.ps1` | Lista los textos que faltan en las traducciones |
| `.github/workflows/` | CI en cada push; publicación al subir una etiqueta `v*` |
| `docs/` | Guías de [publicación](docs/RELEASING.md) y [antivirus](docs/ANTIVIRUS.md), e imágenes |

### Compilar

Requisitos: Windows 10/11 y el [SDK de .NET 10](https://dotnet.microsoft.com/download).

```powershell
./build/build.ps1                                        # versión de Directory.Build.props
./build/build.ps1 -Version 1.4.1                         # otra versión
$env:PASTER_SIGN_CERT = "C:\ruta\cert.pfx"; ./build/build.ps1   # compilación firmada
```

Para ver las ventanas sin instalar (sin icono en la bandeja ni atajos):

```powershell
Paster.exe --demo-settings 2        # página de configuración: 0 IA, 1 Acciones, 2 Dictado, 3 Control con la mano, 4 General, 5 Acerca de
Paster.exe --demo-dictation         # ventana de dictado
Paster.exe --demo-update            # ventana de actualización
PasterSetup.exe /preview=done       # páginas del instalador: working | done | error
Paster.exe --demo-open out.txt "abre la calculadora" "abre youtube"   # qué abriría cada frase (no abre nada)
Paster.exe --demo-hand foto.jpg out.png                          # la vista previa del cursor con la mano para una foto
Paster.exe --demo-listen es out.txt a.wav b.wav                 # lo que oye la escucha sin conexión en WAV de 16 kHz, y qué abriría
Paster.exe --demo-glow out.png                                  # el brillo del puntero del cursor con la mano
Paster.exe --demo-guide out.png                                 # la guía de gestos (y out.big.png: los dibujos en grande)
Paster.exe --demo-gestures señala.jpg v.jpg out.txt              # una secuencia de gestos; las acciones del ratón van a un archivo
```

### Publicar una versión

1. Anota los cambios en [CHANGELOG.md](CHANGELOG.md).
2. Sube `<Version>` en [Directory.Build.props](Directory.Build.props).
3. Haz commit, crea la etiqueta y súbela:
   ```powershell
   git tag v1.4.1; git push origin main v1.4.1
   ```
4. GitHub Actions compila el instalador y publica la versión. Las copias instaladas la verán en menos de una hora (con el intervalo por defecto).

Hay más detalles en [docs/RELEASING.md](docs/RELEASING.md).

### Traducir

1. Añade `PASTER/Lang/<código>.json`; puedes copiar uno existente como base.
2. Registra el código en `L.Supported`.
3. Ejecuta `./build/check-translations.ps1`.

## Créditos

- **Iconos:** [Reicon](https://reicon.dev) (MIT).
- **Logos de proveedores:** [Simple Icons](https://simpleicons.org) (CC0).
- **Captura de audio:** [NAudio](https://github.com/naudio/NAudio) (MIT).
- **Cursor con la mano:** [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT) y los modelos de palma y puntos de la mano de [MediaPipe](https://github.com/google-ai-edge/mediapipe) (Apache 2.0), en las versiones ONNX del [OpenCV model zoo](https://github.com/opencv/opencv_zoo).
- **Comandos de voz:** [Vosk](https://github.com/alphacep/vosk-api) y sus modelos pequeños (Apache 2.0).

Hecho con ♥ por David RT.
