<p align="center"><img src="PASTER/Assets/icon512.png" width="96" alt="Paster logo"></p>

<h1 align="center">Paster</h1>
<p align="center">AI writing assistant for Windows: select text in any app, press a key, done.</p>

---

## Features

- **Works in every app.** Fix, rephrase, translate, summarize or reply to the selected text in
  Word, Outlook, Gmail, Slack, WhatsApp, VS Code… The result replaces your selection.
- **Voice dictation with GPT.** Press `Ctrl+Alt+D`, speak, press it again. The transcript is
  pasted at the cursor, and can be polished with AI first.
- **Your own actions** with their own shortcuts.
- **Use the AI you already have:** your ChatGPT Plus/Pro plan (no API key), OpenAI,
  OpenRouter, Anthropic (Claude), local Ollama, or any OpenAI-compatible API.
- **Private:** text is sent only to the provider you choose, only when you ask. Keys are
  encrypted with Windows DPAPI.
- **Automatic updates** from GitHub Releases.
- **6 languages** (English, Español, Português, Français, Deutsch, Italiano); follows Windows.

## Install

Download `PasterSetup-x.y.z.exe` from [Releases](../../releases) and run it.
It installs for your user in `%LOCALAPPDATA%\Programs\Paster` (no administrator rights).
If .NET 10 Desktop Runtime is missing, the installer downloads a private copy from Microsoft.

Uninstall from *Settings → Apps* or with `Uninstall.exe` in the install folder.

## Repository layout

| Path | What |
|---|---|
| `PASTER/` | The app (WinForms, .NET 10) |
| `PASTER/Lang/` | Translations (pt, fr, de, it), keyed by the English text |
| `installer/Paster.Setup/` | Animated installer / uninstaller (.NET Framework 4.8, built into Windows) |
| `build/build.ps1` | Builds everything into `artifacts/PasterSetup-<version>.exe` |
| `build/check-translations.ps1` | Reports texts missing from the translation files |
| `.github/workflows/` | CI build and tag-triggered releases |
| `docs/` | Releasing and antivirus notes |

## Build

Requirements: .NET 10 SDK, Windows 10/11.

```powershell
./build/build.ps1                                    # version from Directory.Build.props
./build/build.ps1 -UpdateRepository "owner/paster"   # enable update checks
```

Preview windows without installing (no tray icon, no hotkeys):

```powershell
Paster.exe --demo-settings 2        # settings page (0 AI, 1 Actions, 2 Dictation, 3 General, 4 About)
Paster.exe --demo-dictation         # dictation window
Paster.exe --demo-update            # update dialog
PasterSetup.exe /preview=done       # installer pages: working | done | error
```

## Releasing

See [docs/RELEASING.md](docs/RELEASING.md). In short: update `CHANGELOG.md`, bump
`<Version>` in `Directory.Build.props`, tag `vX.Y.Z` and push the tag.

## Credits

Icons by [Reicon](https://reicon.dev) (MIT). Provider logos from Simple Icons (CC0).
Audio capture with [NAudio](https://github.com/naudio/NAudio) (MIT).

Made with ♥ by David Rumbaut Torres.

---

### Español

Paster es un asistente de escritura con IA para Windows: seleccionas texto en cualquier
programa, pulsas un atajo y la IA lo corrige, reescribe o traduce. También permite dictar
por voz con GPT. Descarga el instalador en *Releases*; se instala sin permisos de
administrador y se actualiza solo.
