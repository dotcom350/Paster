# Changelog

All notable changes to Paster. The section of each version is used as the
release notes that the in-app updater shows.

## [1.7.0] - 2026-12-17

### New
- **More voice commands** (with "Always listen for commands" on): say "dictation", "type" or "start dictation"
  ("dictado", "escribe", "empieza a dictar") to start writing by voice in the window you are using, and "turn on the
  camera" / "turn off the camera" ("enciende la cámara" / "apaga la cámara") for the hand cursor.
- **New hand gestures**: make a fist to pause the pointer (nothing is clicked until you open the hand), and two
  quick pinches make a double click on the same spot.
- **Gestures guide**: when the camera starts, a guide with a drawing of each gesture and what it does appears for a
  few seconds. Settings → Hand control shows the same drawings.

### Changed
- **The hand cursor is calmer**: the pointer moves slower for the same hand movement, small trembles are ignored,
  and scrolling only starts with a clear "V" held a moment, so it no longer scrolls by accident.

### Fixed
- Voice commands no longer react to sentences that only sound like they start with "open".

## [1.6.0] - 2026-12-17

### New
- **Always listen for voice commands** (Settings → Dictation → Voice commands, off by default): no shortcut needed,
  just say "open Spotify" or "abre la calculadora" and Paster opens it. The voice is recognized **offline on your
  PC** with the free Vosk recognizer, so nothing is sent and no tokens are spent. Works in Spanish, English,
  Portuguese, French, German and Italian: choose the language you speak. The first time it downloads about 90 MB
  once, each file checked against a fixed SHA-256. A short note on screen says what it opens; ordinary talk is
  ignored. It pauses while you dictate, and the tray menu turns it on and off. Optionally, a command with a name
  the offline model does not know can be sent to your dictation service (off by default).
- **Pointer glow** for the hand cursor: a ring follows the pointer, smaller and amber while clicking or dragging,
  with arrows while scrolling and a ripple on every click. It can be turned off in Settings → Hand control.

### Fixed
- The camera preview of the hand cursor can now be turned off (and on) while the camera is running.

## [1.5.0] - 2026-12-17

### New
- **Open apps by voice** (Settings → Dictation → Voice commands, off by default): while dictating, say "open" and
  the name of an app ("open Spotify", "abre la calculadora") and Paster opens it instead of writing the phrase.
  It finds every app of the Start menu, also when the name is heard a little differently; Windows' own apps work
  in any of Paster's languages ("bloc de notas" finds Notepad). Well-known websites and web addresses
  ("open YouTube", "open wikipedia.org") open in the browser. Phrases that name no app are written as usual.
- **Hand control** (new Settings page, off by default): move the mouse with your hand in front of the webcam.
  Pinch thumb and index finger to click or drag, thumb and middle finger for a right click, and raise two fingers
  (a "V") to scroll. **Ctrl+Alt+H** or the tray menu turns the camera on and off, and a small preview in the
  corner shows your hand. The images never leave your PC. The first time it downloads about 17 MB once
  (Microsoft's ONNX Runtime and Google's MediaPipe hand models), each file checked against a fixed SHA-256, so
  the installer stays small.

## [1.4.17] - 2026-12-15

### Changed
- **Dictation wave**: now a row of dots that really follows the sound. Each column is a frequency band of what
  the microphone hears right now (a small FFT of the latest audio), mirrored around the middle, so vowels,
  consonants and silence look different. Both ends fade out softly.

### Docs
- README: a screenshots gallery of the whole app (in English), and the new dictation steps.

## [1.4.16] - 2026-12-15

### Changed
- **Dictation**: a new live voice wave. Three layered waves (violet to cyan, like the sparkle) rise and fall with
  your voice in real time, smoothly at about 60 fps, and settle into an almost flat line when you pause.

## [1.4.15] - 2026-12-15

### New
- **Write while you speak**: dictation writes each phrase at the cursor as soon as you pause, without pressing Done.
  **Enter** or the shortcut finishes, and 12 seconds of silence finish by themselves. The pause length can be
  chosen (Settings → Dictation). On by default.
- **Word by word** (Settings → General → Behavior): the result appears word by word, like in an AI chat, in your
  app (starting while the AI is still writing) and in the Paster window. Off by default.

## [1.4.14] - 2026-12-15

### Fixed
- **One shortcut, one job**: giving dictation (or an action) a shortcut that another action already used, such as
  Ctrl+D for "Make it professional", left the other action winning and dictation doing nothing. Now the shortcut
  moves to where you just set it, and Settings tells you which action lost it. Shortcuts already repeated are
  repaired when Paster starts (dictation keeps its own).
- Recording a dictation shortcut turns dictation on, and Settings warns when dictation is off.

## [1.4.13] - 2026-12-15

### Fixed
- **Improve prompt for AI**: with a short text or one not written as a request ("this is a test of the shortcut"),
  the AI could rewrite its own instructions instead of your text. The prompt is now always about your topic, with
  capitalized labels (Goal:, Context:…). Installations that never edited the action get the new instruction.

## [1.4.12] - 2026-12-15

### Fixed
- **Dictation shortcut**: with "Insert automatically" on and "Clean up automatically" off, the text was
  transcribed but never inserted, and the window kept spinning. It now inserts the text as soon as it arrives,
  as fast as the microphone inside the Paster window.

## [1.4.11] - 2026-12-15

### Changed
- **Floating button**: one click opens the menu and a double click fixes the selected text instantly, without
  any window. Both can be changed in **General → Behavior** (open the menu, fix instantly or nothing).
- **Magic sparkle**: the selected text now glows from the moment you run a command and keeps glowing while
  the AI writes; then the glow moves onto the whole new text (read line by line from the app) and fades out.
  It also shines while the Paster window is writing a result for your selection.

## [1.4.10] - 2026-12-15

### Changed
- **Improve prompt for AI** now has its own shortcut, **Ctrl+Alt+P**, like the other main actions: select the
  text, press it and the improved prompt replaces it with the magic sparkle, without any window (when
  "Instant replace" is on). Existing installations get the shortcut too if it is free.

## [1.4.9] - 2026-12-15

### Fixed
- **Improve prompt for AI** (and the other built-in actions) no longer answer with their own instructions when
  nothing is selected. Select the text first, or write it in the Paster window and pick the action: it now works
  on what you wrote and inserts the result at the cursor. With nothing typed it tells you what it needs.

## [1.4.8] - 2026-12-15

### New
- **Improve prompt for AI** (new built-in action): turns a vague request into a clear, explicit
  prompt that ChatGPT, Claude or a coding assistant understands at once: goal, context, requirements
  and expected result, in your language. For code it also covers language, files, current vs expected
  behavior and errors. Missing details become [placeholders] instead of being invented. Existing
  installations get the action too.

### Docs
- README: pictures of the magic sparkle and of the new action.

## [1.4.7] - 2026-12-15

### Improved
- **The sparkle now starts before the change.** It fades in softly over the text you selected, the
  text is replaced underneath it, then the glow moves onto the new text with a light sweep and fades
  out slowly. About 2 seconds in total, with no abrupt start or end.

## [1.4.6] - 2026-12-15

### New
- **Magic sparkle when replacing.** When Paster replaces text in any app, a short violet glow with a
  light sweep and sparkles appears over the new text for about a second, so you see exactly what
  changed. It finds the text with Windows UI Automation (Word, Outlook, browsers, Notepad…), never
  takes focus and lets clicks through. Turn it off in General → Behavior.

## [1.4.5] - 2026-12-15

### Fixed
- **Shortcut boxes work again.** In 1.4.4 clicking a shortcut box (main shortcut, dictation, actions)
  did nothing, so no new shortcut could be recorded. The new dropdown selectors no longer affect them.

## [1.4.4] - 2026-12-15

### Improved
- **Real selectors:** the model, dictation model, spoken language and microphone boxes are now pure
  dropdowns. Click anywhere on them to pick from the list; no text cursor appears. "Other model…" at
  the end of the model list still lets you type any name.
- The spoken language list shows language names ("Español", "English"…) instead of codes.
- README: silent fix, how the AI is instructed, update interval and the About page.

## [1.4.3] - 2026-12-15

### New
- **Fix instantly, without showing anything:** turn it on in General → Main shortcut. The shortcut
  corrects the selected text and replaces it by itself. With nothing selected, the menu opens as usual.
- **Choose how often Paster looks for updates:** every hour (the default), 6 hours, 12 hours or once
  a day. The Updates section is now in About.
- Link to the source code on GitHub in About.

### Improved
- **Better AI prompts.** Every action now keeps names, numbers, links, emojis and formatting, doesn't
  add comments, never follows instructions hidden inside the selected text, and returns the text
  unchanged when it's already fine. The built-in actions have clearer instructions (yours are kept
  if you edited them).
- "Instant replace" for per-action shortcuts no longer flashes a window.
- Automatic updates show the installer's progress ring again and restart Paster by themselves.
- Shorter credit: "Made with ♥ by David RT".

## [1.4.2] - 2026-12-15

### Fixed
- **Updates no longer fail with "the file is being used by another process".** The installer now
  replaces files one by one instead of renaming the whole folder, so it completes even if Paster
  didn't close in time, its folder is open in Explorer, or an antivirus is scanning it.
- Uninstalling removes everything it can even if a file is still in use.

## [1.4.1] - 2026-12-15

### Fixed
- **The dictation window could freeze and not close.** Stopping the microphone no longer blocks the
  window, even with USB or Bluetooth headsets. The window always has a close button.
- **Clearer dictation errors.** Paster now tells apart a microphone blocked by Windows privacy settings
  (with a button that opens them), a microphone that sends no audio, and a recording that is too quiet.
  Quiet microphones are amplified instead of rejected. "Try again" is one click away.
- **Transcription never hangs:** if it takes too long, you get a message instead of an endless wait.
- **Shortcuts work while Settings is open,** so a new shortcut can be tried right away. They only pause
  while you are typing one into a shortcut box.
- **The main shortcut no longer stops working** when a dictation window is left open.
- **Faster response** after pressing a shortcut.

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
