# Paster y los antivirus (Windows Defender)

## Por qué Defender marcaba Paster

Paster hace cosas que, vistas por separado, también hace el malware:

| Comportamiento | Por qué lo necesita Paster |
|---|---|
| Atajos de teclado globales | Abrir Paster desde cualquier programa |
| Leer el teclado ("Ctrl dos veces") | Detectar el doble toque de Ctrl |
| Simular Ctrl+C / Ctrl+V | Copiar la selección y pegar el resultado |
| Leer y escribir el portapapeles | Lo mismo |
| Enviar texto a internet | Hablar con la IA |
| Servidor local en el puerto 1455 | Recibir el inicio de sesión de ChatGPT |

Un ejecutable **sin firmar**, **sin reputación** (pocas descargas) y **sin metadatos**
que hace todo eso encaja con el perfil de un *keylogger* para los modelos heurísticos de
Defender (detecciones genéricas como `Trojan:Win32/Wacatac`).

## Qué cambió en el código (versión 1.4)

1. **Sin gancho de teclado global.** El "Ctrl dos veces" usaba `SetWindowsHookEx(WH_KEYBOARD_LL)`,
   la API típica de los keyloggers. Ahora usa *Raw Input* (`RegisterRawInputDevices`), que solo
   recibe notificaciones y no intercepta las teclas. Además ignora la entrada simulada.
2. **Metadatos completos** en el `.exe` (producto, empresa, versión, copyright y descripción).
   Los binarios anónimos puntúan peor.
3. **Manifiesto explícito** `asInvoker`: nunca pide permisos de administrador.
4. **Sin empaquetar ni comprimir el ejecutable** (nada de single-file, UPX ni ofuscación). Se
   distribuye un `.exe` y `.dll` normales, que los motores analizan sin sospechas.
5. **Instalador por usuario** en `%LOCALAPPDATA%\Programs\Paster` (la ubicación estándar de las
   apps por usuario), con entrada en *Aplicaciones instaladas* y desinstalador. Un programa
   instalado de forma ordenada levanta menos sospechas que un `.exe` suelto en *Descargas*.
6. **Actualizaciones verificadas:** el actualizador solo descarga desde GitHub Releases por
   HTTPS y comprueba el SHA-256 antes de ejecutar nada.
7. Los accesos directos se crean con la API COM del Shell, no con `WScript.Shell` (que
   también se vigila).

## Lo que más ayuda y no se puede hacer desde el código: firmar

**La firma digital (Authenticode) es, con diferencia, lo que más reduce los falsos positivos**
y también elimina el aviso azul de SmartScreen ("Windows protegió su PC"). Opciones:

| Opción | Coste aprox. | Notas |
|---|---|---|
| **Azure Trusted Signing** (Artifact Signing) | ~10 USD/mes | La más sencilla hoy. Reputación inmediata en SmartScreen. Requiere verificación de identidad. |
| **SignPath Foundation** | Gratis | Para proyectos open source en GitHub. Firma desde el CI. |
| Certificado OV/EV de una CA (Sectigo, DigiCert, Certum…) | 70–400 USD/año | Hoy se entrega en token USB o HSM en la nube. |

El script ya está preparado: si existe un certificado, `build/build.ps1` firma `Paster.exe`,
`Paster.dll`, `Uninstall.exe` y el instalador:

```powershell
$env:PASTER_SIGN_CERT = "C:\ruta\certificado.pfx"
$env:PASTER_SIGN_PASSWORD = "..."
./build/build.ps1
```

En GitHub Actions, añade los secretos `SIGN_PFX_BASE64` y `SIGN_PFX_PASSWORD` (el workflow
`release.yml` los usa automáticamente).

## Si Defender lo vuelve a marcar

1. Envía el archivo como falso positivo en
   <https://www.microsoft.com/wdsi/filesubmission> (opción *Software developer*). Suelen
   responder en 1–3 días y la corrección llega a todos los usuarios.
2. Sube cada versión a <https://www.virustotal.com> antes de publicarla para ver qué
   motores la detectan y reportarlo a cada uno.
3. Publica siempre desde el mismo sitio (GitHub Releases) y con el mismo nombre de editor:
   la reputación se acumula con el tiempo y las descargas.
