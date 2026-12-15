# Changelog

All notable changes to Paster. The section of each version is used as the
release notes that the in-app updater shows.

## [1.4.0] - 2026-12-14

### New
- **Voice dictation with GPT.** Press Ctrl+Alt+D (configurable), speak, press it again: the
  text is transcribed and pasted where your cursor is. Review it first or insert it right away.
- **Improve dictated text with AI** with one click, using a clean-up instruction or any of your actions.
- Microphone button in the Paster window to dictate instructions.
- Animated microphone: rings that react to your voice and a live waveform.
- **Automatic updates.** Paster checks for new versions, shows what's new and installs them
  with one click, or by itself if you prefer.
- **New installer** with a modern animated design. Installs for the current user, without
  administrator rights, and adds Paster to Apps & Features so it can be uninstalled.
- **Languages:** the interface follows your Windows language. Added Portuguese, French,
  German and Italian (besides English and Spanish).

### Improved
- Double-tap Ctrl uses Raw Input instead of a global keyboard hook: lighter, never slows
  typing, and less likely to be flagged by antivirus software.
- Opening Paster again while it runs shows its settings instead of an error.
- Settings are written atomically (no corrupted config after a crash), and problems are
  logged to %APPDATA%\Paster\paster.log.
- "Start with Windows" follows the app when it is installed or moved.
- Version metadata and a Windows manifest are embedded in the executables.

## [1.3.0] - 2026-12-14

- First version: AI actions on selected text in any app, ChatGPT / OpenAI / OpenRouter /
  Claude / Ollama providers, floating widget, custom actions with shortcuts, light/dark theme.
