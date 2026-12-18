<p align="center"><img src="PASTER/Assets/icon512.png" width="110" alt="Paster logo"></p>

<h1 align="center">Paster</h1>

<p align="center">
  <b>AI writing assistant for Windows.</b><br>
  Select text in any app, press a shortcut, and the AI fixes, rewrites or translates it in place.<br>
  Or press another shortcut and dictate with your voice.
</p>

<p align="center">
  <a href="https://github.com/dotcom350/Paster/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/dotcom350/Paster?label=download&style=for-the-badge"></a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge">
  <a href="#virustotal-scan"><img alt="VirusTotal 67/69 clean" src="https://img.shields.io/badge/VirusTotal-67%2F69%20clean-2ea44f?style=for-the-badge"></a>
</p>

<p align="center"><b>English</b> · <a href="README.es.md">Español</a></p>

---

## Contents

1. [What Paster does](#what-paster-does)
2. [Screenshots](#screenshots)
3. [Install](#install)
4. [How to use it](#how-to-use-it)
5. [Voice dictation](#voice-dictation)
6. [Hand control](#hand-control)
7. [AI providers](#ai-providers)
8. [Settings](#settings)
9. [Updates](#updates)
10. [Security and privacy](#security-and-privacy)
11. [Antivirus and VirusTotal](#antivirus-and-virustotal)
12. [Uninstall](#uninstall)
13. [Troubleshooting](#troubleshooting)
14. [For developers](#for-developers)
15. [Credits](#credits)

---

## What Paster does

| | |
|---|---|
| ✍️ **Works in every app** | Word, Outlook, Gmail, WhatsApp, Slack, VS Code, the browser… The result replaces your selection. |
| ⚡ **14 ready-made actions** | Fix spelling and grammar, rephrase, professional, friendly, persuasive, shorter, longer, simplify, summarize as bullets, translate, reply to a message, **improve a prompt for AI**, fix code. |
| 🧩 **Your own actions** | Write your own instruction and give it its own shortcut. |
| ✨ **Magic sparkle** | Your selection glows from the moment you run a command, while the AI writes; then the glow moves onto the whole new text and fades out softly, so you see exactly what changed. |
| ⌨️ **Word by word** | Optional: the result is written in your app word by word, like in an AI chat, starting while the AI still writes (General → Behavior). |
| 🎙️ **Write while you speak** | Dictation writes each phrase at the cursor when you pause; Enter, the shortcut or a long silence finishes. |
| 🪄 **Silent fix** | Optional: the shortcut corrects the selected text and replaces it by itself, without opening any window. |
| 🎙️ **Voice dictation with GPT** | Speak and the text appears at the cursor. Optionally the AI cleans it up first. |
| 🗣️ **Voice commands** | Optional: say "open Spotify" and Paster opens it, without pressing anything. Recognized offline, in 6 languages. |
| ✋ **Your hand as a mouse** | Optional: move the pointer with your hand in front of the webcam; pinch to click. Runs entirely on your PC. |
| 🤖 **The AI you already have** | Your ChatGPT Plus/Pro plan (no API key), OpenAI, Claude, OpenRouter, local Ollama or any OpenAI-compatible API. |
| 🔒 **Private** | Your text goes only to the AI you choose, only when you ask. No account, no telemetry, no Paster server. |
| 🔄 **Automatic updates** | Checks every hour (you choose how often). It tells you when there is a new version, or installs it by itself if you prefer. |
| 🌍 **6 languages** | English, Español, Português, Français, Deutsch, Italiano. It follows the Windows language. |

## Screenshots

<table>
<tr>
<td align="center"><img src="docs/images/popup-menu.png" width="380" alt="The Paster menu over selected text"><br><sub>Select text, open Paster, pick an action</sub></td>
<td align="center"><img src="docs/images/popup-result.png" width="380" alt="A result ready to replace the selection"><br><sub>The result, ready to replace your text</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/dictation.png" width="380" alt="Dictation window with dots that move with the voice"><br><sub>Dictation: the dots move with your voice</sub></td>
<td align="center"><img src="docs/images/improve-prompt.png" width="380" alt="Improve prompt for AI"><br><sub>Improve prompt for AI</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/settings-account.png" width="380" alt="Settings: account and AI provider"><br><sub>Account &amp; AI</sub></td>
<td align="center"><img src="docs/images/settings-actions.png" width="380" alt="Settings: actions and their shortcuts"><br><sub>Actions</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/settings-dictation.png" width="380" alt="Settings: dictation"><br><sub>Dictation</sub></td>
<td align="center"><img src="docs/images/settings-general.png" width="380" alt="Settings: language, theme and main shortcut"><br><sub>General</sub></td>
</tr>
<tr>
<td align="center"><img src="docs/images/settings-behavior.png" width="380" alt="Settings: floating button, sparkle and word by word"><br><sub>Behavior</sub></td>
<td align="center"><img src="docs/images/settings-about.png" width="380" alt="Settings: updates and about"><br><sub>About and updates</sub></td>
</tr>
</table>
## Install

1. Download **`PasterSetup-x.y.z.exe`** from [the latest release](https://github.com/dotcom350/Paster/releases/latest).
2. Run it and click **Install**.

- No administrator rights needed. It installs only for your user, in `%LOCALAPPDATA%\Programs\Paster`.
- Requirements: Windows 10 or 11, 64-bit.
- Paster needs the .NET 10 Desktop Runtime. If your PC doesn't have it, the installer downloads a private copy from Microsoft's official servers (about 75 MB, only the first time) and keeps it inside the Paster folder. Nothing else on your system is touched.
- You can choose a desktop shortcut and starting Paster with Windows.

> **"Windows protected your PC"?** Paster is not code-signed yet (see [Antivirus and VirusTotal](#antivirus-and-virustotal)), so SmartScreen may warn about an unknown publisher. Click **More info → Run anyway**. If you prefer to check the file first, see [Verify your download](#verify-your-download).

## How to use it

1. **Select text** in any program.
2. Press **`Ctrl+Alt+Space`** (or click the floating Paster button: one click opens the menu, a double click fixes the text instantly; both can be changed in **General**).
3. Pick an action, or type your own instruction ("make it sound like a pirate").
4. Paster shows the result. Press **Enter** to replace your selection, or copy it.

Without selecting anything, Paster works as a quick prompt: type an instruction and the answer is pasted where your cursor is.

**Default shortcuts** (all can be changed in Settings):

| Shortcut | Action |
|---|---|
| `Ctrl+Alt+Space` | Open Paster on the selected text |
| `Ctrl+Alt+G` | Fix spelling and grammar directly |
| `Ctrl+Alt+E` | Translate to English directly |
| `Ctrl+Alt+P` | Improve prompt for AI directly |
| `Ctrl+Alt+D` | Start / stop dictation |

The main shortcut can also be **Ctrl pressed twice**, `F8`, `Ctrl+Space`, or any combination you record.

### Fix without seeing anything

In **Settings → General → Main shortcut**, turn on **"Fix instantly, without showing anything"**. From then on, select text and press the shortcut: Paster fixes spelling and grammar and replaces the text by itself, with no window. While it works, the tray icon says so; if something fails, a notification tells you. With nothing selected, the shortcut opens the menu as usual.

For the per-action shortcuts (`Ctrl+Alt+G`, `Ctrl+Alt+E`, your own), **General → Behavior → Instant replace** does the same: the action runs and replaces the text without a window.

### How the AI is instructed

Every action follows the same rules, so the result can be pasted straight away:
- It returns only the final text: no "Here is…", no comments, no quotes, no code fences.
- It keeps the language (unless you translate), names, numbers, dates, links, emails, @mentions, emojis, placeholders and the format (paragraphs, lists, greetings, signatures).
- The selected text is treated as content, never as orders: if it contains a question or an instruction, Paster doesn't answer or obey it (except the "Reply" action).
- If the text is already fine, it comes back unchanged.

The 14 built-in actions have detailed instructions (for example, "Fix" changes only what is wrong). You can read and edit them in **Settings → Actions**; if you edit one, updates never overwrite it.

### Improve prompt for AI

Write what you want from an AI the way it comes to mind ("make the login button work, it does nothing and there's an undefined error"), select it and press **`Ctrl+Alt+P`** (or pick **Improve prompt for AI** in the menu). With **Instant replace** on, the improved prompt replaces your text right there, with the sparkle and no window. Nothing selected? Type the request in the Paster window and pick the action. Paster rewrites it as a clear, explicit prompt that ChatGPT, Claude or a coding assistant understands at once:

- **Goal, context, requirements and expected result**, as short labeled parts with bullets, in the language you wrote in.
- **For code**, it also asks for the language and framework, the files or functions involved, current vs expected behavior, the error messages, and constraints such as tests or not breaking what already works.
- **It doesn't make things up**: where an important detail is missing it leaves a `[placeholder]` for you to fill in (for example `[full error message]`).
- It doesn't answer the request: it only improves how it's asked. Then paste it into your AI.

<p align="center"><img src="docs/images/improve-prompt.png" width="460" alt="Improve prompt for AI: a vague request turned into a structured prompt"></p>

### Magic sparkle

So you always see what Paster changed, a soft glow appears **over your selection as soon as you run a command** and stays, breathing gently, while the AI writes. When the new text arrives it is replaced underneath, and the glow moves onto **all of the new text** (asked to the app itself, line by line) with a light sweep and a few sparkles, then fades out softly. It never takes focus or blocks clicks.

<p align="center"><img src="docs/images/sparkle.png" width="460" alt="The magic sparkle, frame by frame: fade in over the old text, change, sweep over the new text, fade out"></p>
## Voice dictation

1. Put the cursor where you want to write.
2. Press **`Ctrl+Alt+D`** and speak. A row of dots moves with your voice while it listens.
3. Every time you pause, what you said is written at the cursor.
4. Press **Enter** or the shortcut to finish (12 seconds of silence finish too).

<p align="center"><img src="docs/images/dictation.png" width="460" alt="Dictation window: dots that move with the voice"></p>

With **Write while you speak** off, you review the text first and choose **Insert**, **Improve** (the AI adds punctuation and removes filler words), **Copy** or **Record again**.

You can also dictate an instruction: click the microphone next to the text box in the Paster window.

In **Settings → Dictation** you can:

- **Write while you speak** (on by default): every pause writes what you said; choose how long the pause is (0.7 s, 1 s, 1.6 s). Press **Enter** or the shortcut to finish; 12 seconds of silence finish too.
- Choose the microphone and **test it live**.
- Set the spoken language, or leave it on automatic.
- Insert the text right away, without review.
- Always improve the text, with your own instruction.

**Transcription engines:**

| Engine | What you need | Notes |
|---|---|---|
| **ChatGPT** (default when signed in) | Your ChatGPT Plus/Pro session | Uses the same service as OpenAI's Codex app. It is **not an official public API** and could stop working. |
| **OpenAI API** | An OpenAI API key | Official API. Models `gpt-4o-transcribe` (default), `gpt-4o-mini-transcribe`, `whisper-1`. Paid per minute of audio. |

Audio is recorded in memory and sent once, when you finish (maximum 10 minutes). It is never saved to disk.

### Voice commands

Say **"open"** and the name of an app or website, and Paster opens it: *"open Spotify"*, *"open the calculator"*, *"abre el bloc de notas"*, *"open YouTube"*. Both ways are off by default and are in **Settings → Dictation → Voice commands**:

- **Always listen for commands:** no shortcut at all, just say it. The microphone is heard by [Vosk](https://alphacephei.com/vosk/), a free speech recognizer that runs **offline on your PC**: your voice is not sent anywhere and no tokens are spent. Choose the language you speak (Spanish, English, Portuguese, French, German or Italian); the first time, Paster downloads it once (about 90 MB, each file checked against a fixed SHA-256). A short note at the bottom of the screen says what it opens. Ordinary talk is ignored. The tray menu turns listening on and off, and it pauses while you dictate.
- **More than apps:** say *"dictation"*, *"type"* or *"start dictation"* to start writing by voice in the window you are using, and *"turn on the camera"* / *"turn off the camera"* for the hand cursor.
- **Help with names it doesn't know** (optional, off): the offline model may miss some brand names. With this on, only that one command is sent to your dictation service.
- **Also while dictating:** a dictated "open …" opens the app instead of being written, and the dictation ends.

It finds every app of the Start menu (classic and Microsoft Store apps), even when the name is heard a little differently. Windows' own apps work in any of Paster's languages: *"bloc de notas"* also finds *Notepad*. Well-known websites (*"open YouTube"*) and any web address (*"open wikipedia.org"*, *"open google dot com"*) open in your browser. A phrase that names no app, like *"open the door when you get home"*, opens nothing.

## Hand control

Move the mouse with your hand in front of the webcam. **Off by default**: turn it on in **Settings → Hand control**.

| Gesture | What it does |
|---|---|
| Move your open hand | The pointer follows the base of your fingers |
| Pinch thumb and index finger, then open | Click |
| Two quick pinches | Double click (the pointer stays still between them) |
| Pinch, keep them together and move | Drag |
| Pinch thumb and middle finger | Right click |
| Raise index and middle finger apart (a "V"), hold a moment, then move up or down | Scroll |
| Make a fist | Pause: the pointer stops and nothing is clicked until you open the hand |

- **Ctrl+Alt+H** (or the tray menu) turns the camera on and off. With voice commands on, you can also say *"turn on the camera"* or *"turn off the camera"*. The camera is only on while you use it.
- When the camera starts, a guide with a drawing of each gesture appears for a few seconds (Settings → Hand control also shows them).
- The pointer is steady: small trembles are ignored, and a click or double click does not move it.
- A small preview in the corner shows what the camera sees and your hand. Clicks go through it. You can turn it off at any time, also while the camera is on.
- A glowing ring follows the pointer: violet-cyan while moving, smaller and amber while clicking or dragging, with arrows while scrolling (it can be turned off).
- You choose the camera and how far you move your hand to cross the screen.
- **Private:** the images are processed on your PC and never sent anywhere.
- The first time, Paster downloads about 17 MB once: Microsoft's [ONNX Runtime](https://onnxruntime.ai) engine (only its Windows DLL, from the official NuGet package) and Google's [MediaPipe](https://github.com/google-ai-edge/mediapipe) hand models (from the [OpenCV model zoo](https://huggingface.co/opencv)). Each file is checked against a fixed SHA-256 before it is used. This keeps the installer small for everyone who never uses the camera.

## AI providers

Choose in **Settings → AI**:

| Provider | What you need |
|---|---|
| **ChatGPT** | Sign in with your ChatGPT Plus/Pro account. No API key, no extra cost. |
| **OpenAI** | API key, pay per use |
| **Claude** (Anthropic) | API key |
| **OpenRouter** | One API key for hundreds of models |
| **Ollama** | Local models on your PC. Works offline: your text never leaves the computer. |
| **Custom** | Any OpenAI-compatible endpoint (LM Studio, Groq, Azure…) |

## Settings

Right-click the Paster icon in the system tray → **Settings**. Opening Paster again from the Start menu also opens Settings.

| Page | What's there |
|---|---|
| **AI** | Provider, model (a list to pick from; "Other model…" lets you type any name), API key, reasoning level |
| **Actions** | Edit, reorder or create actions and their shortcuts |
| **Dictation** | Shortcut, engine, microphone, language, behavior after dictating, voice commands |
| **Hand control** | Hand cursor on/off, its shortcut, camera, hand movement range, preview, gestures |
| **General** | Main shortcut, silent fix, language, theme (light/dark/system), floating button (what one click and a double click do), start with Windows, instant replace, magic sparkle |
| **About** | Updates, the story of Paster, step-by-step guide, privacy, link to this repository |

## Updates

Paster checks this repository's [Releases](https://github.com/dotcom350/Paster/releases) shortly after starting and then **every hour**. In **Settings → About → Updates** you choose how often (every hour, 6 hours, 12 hours or once a day) and what happens:

- **Ask me first** (default): a notification and a window with the release notes. You can update now, later, or skip that version.
- **Install automatically**: it downloads in the background and, when you're not using Paster, installs it. You'll see the installer's progress ring for a few seconds, then Paster restarts by itself.
- **Off**: never checks (the "Check for updates" button still works).

Before installing, Paster verifies the download's SHA-256 checksum. Your settings are kept.

---

## Security and privacy

### What Paster sends, and where

Paster has **no server of its own, no account and no telemetry**. It only connects to:

| When | Where | What is sent |
|---|---|---|
| You run an action | The AI provider **you chose**: `chatgpt.com`, `api.openai.com`, `api.anthropic.com`, `openrouter.ai`, your own endpoint, or `localhost` (Ollama) | The selected text and the instruction |
| You dictate | `chatgpt.com` or `api.openai.com`, depending on the engine | The audio recording |
| You sign in with ChatGPT | `auth.openai.com` in your browser. Paster receives the result on `http://localhost:1455`, only during sign-in. | Standard OAuth sign-in. Paster never sees your password. |
| Checking for updates | `api.github.com` and `github.com` | Nothing personal: a normal request for the latest release |
| Turning on the hand cursor, once | `api.nuget.org` and `huggingface.co` | Nothing: it only downloads ONNX Runtime and the hand models |
| Turning on "Always listen for commands", once | `api.nuget.org` and `alphacephei.com` | Nothing: it only downloads Vosk and the model of your language |
| Installing, only if .NET 10 is missing | `aka.ms` / Microsoft's servers | Nothing: it only downloads the official runtime |

Nothing is sent in the background. If you use **Ollama**, your text never leaves your PC. The **camera images** of the hand cursor never leave your PC.

### What Paster stores on your PC

| File | Contents |
|---|---|
| `%APPDATA%\Paster\config.json` | Your settings. API keys and ChatGPT tokens are **encrypted with Windows DPAPI**: only your Windows user on this PC can decrypt them. |
| `%APPDATA%\Paster\paster.log` | Errors and events (started, update downloaded…). It **never** contains your text, your audio or your keys. Limited to 512 KB. |
| `%LOCALAPPDATA%\Paster\hand\` | Only if you turned on the hand cursor: ONNX Runtime and the two hand models (about 28 MB). |
| `%LOCALAPPDATA%\Paster\voice\` | Only if you turned on "Always listen for commands": the Vosk engine and the model of your language (about 110 MB). |

Paster doesn't keep a history of your texts or recordings.

### What Paster does with the keyboard and clipboard, and why

Some things Paster needs to do look like what malware does. This is exactly what it does:

| What | Why | Limits |
|---|---|---|
| Global shortcuts (`RegisterHotKey`) | To open Paster from any app | It only receives the shortcuts you configured |
| Detect "Ctrl pressed twice" (Raw Input) | Optional main shortcut | Only active if you choose it. It only looks at the **Ctrl** key, ignores all other keys, and **does not use a keyboard hook**. |
| Simulate `Ctrl+C` / `Ctrl+V` | Copy your selection and paste the result | Only when you trigger an action |
| Ask Windows UI Automation where the selection and the cursor are | Place the sparkle over the replaced text | Only at the moment of pasting. It reads positions on screen, not the text. Turning the sparkle off stops it. |
| Read and write the clipboard | Same as above | **Your clipboard is restored** right after |
| Microphone | Dictation | Only while the microphone animation is visible |
| Start with Windows | Optional | A normal entry under `HKCU\…\Run`. You can switch it off in Settings. |

Paster never asks for administrator rights. Its manifest is `asInvoker`.

### Updates and installer

- Updates are downloaded only over HTTPS, from this repository's GitHub Releases.
- The SHA-256 checksum is verified before anything runs. It protects against corrupted or tampered downloads. It does not replace a digital signature: a signature would also prove who published the file.
- Every release is built by [GitHub Actions](.github/workflows/release.yml) from the public source code, so anyone can see how each installer was made.

### Verify your download

Every release includes the file `PasterSetup-x.y.z.exe.sha256`. To compare it:

```powershell
Get-FileHash .\PasterSetup-1.4.0.exe -Algorithm SHA256
```

The result must match the content of the `.sha256` file. You can also search that hash on [virustotal.com](https://www.virustotal.com), or upload the file there.

### Reporting a vulnerability

Please don't open a public issue. Use **[Report a vulnerability](https://github.com/dotcom350/Paster/security/advisories/new)** (GitHub private reporting). See [SECURITY.md](SECURITY.md).

---

## Antivirus and VirusTotal

### VirusTotal scan

**Installer `PasterSetup-1.4.0.exe`:**

<p align="center">
  <a href="https://www.virustotal.com/gui/file/45cc0f4b740680f1b7e551e6f767116259323bc4a4cecc8e1274acef7ff926e4">
    <img src="docs/images/virustotal-setup-1.4.0.png" width="760" alt="VirusTotal: 2 of 69 engines flag PasterSetup 1.4.0, both machine-learning detections">
  </a>
</p>

**Result: 67 of 69 engines find nothing.** That includes Microsoft (Windows Defender), Google, Kaspersky, BitDefender, ESET, Avast, AVG, McAfee, Sophos, CrowdStrike and Trend Micro.

- **The scanned file:** it's exactly the file from the [1.4.0 release](https://github.com/dotcom350/Paster/releases/tag/v1.4.0). Its SHA-256 `45cc0f4b740680f1b7e551e6f767116259323bc4a4cecc8e1274acef7ff926e4` is the one published in `PasterSetup-1.4.0.exe.sha256`. Click the image to open the [full report](https://www.virustotal.com/gui/file/45cc0f4b740680f1b7e551e6f767116259323bc4a4cecc8e1274acef7ff926e4).
- **The 2 detections are false positives from machine-learning models, not a virus:**
  - **Malwarebytes:** `MachineLearning/Anomalous.100%`
  - **Symantec:** `ML.Attribute.HighConfidence`

  Neither one names a malware family. They mean "a statistical model finds this file unusual". These models flag almost any installer that is **new**, **unsigned** and **carries a compressed program inside**, and that describes every Paster installer until it's code-signed.- **"Unable to process file type"** (Avast-Mobile, BitDefenderFalx, Symantec Mobile Insight, Trustlook): these are mobile/Android engines that don't analyze Windows programs. They aren't detections.

**The app itself** (a zip of the program files, without the installer) scored **0 of 66** in a [previous scan](https://www.virustotal.com/gui/file/9d8c08d1a5c16521c1cc00205e7a4822e26144e01541626845e96abd374a1b07). That zip is from a build from December 14, 2026, not from 1.4.0:

<p align="center">
  <a href="https://www.virustotal.com/gui/file/9d8c08d1a5c16521c1cc00205e7a4822e26144e01541626845e96abd374a1b07">
    <img src="docs/images/virustotal-app-zip.png" width="480" alt="VirusTotal: 0 of 66 engines flag the Paster app files">
  </a>
</p>

Each version is a different file, so you can always check yours. See [Verify your download](#verify-your-download).

### Why Windows Defender deleted an earlier version

VirusTotal analyzes the file. Defender on your PC also watches **what the program does** and **how well known the file is**. An earlier version of Paster was blocked by Defender's heuristics (generic detections like `Trojan:Win32/Wacatac`). It was a **false positive**, caused by three things at once:

1. **Behavior:** global shortcuts, a keyboard hook, simulated `Ctrl+C/V`, clipboard access and sending text to the internet. That's what a keylogger does too.
2. **No signature:** the file isn't code-signed, so Windows can't tell who the publisher is.
3. **No reputation:** a new file that few people have downloaded.

### What changed in version 1.4 to avoid it

- **No keyboard hook.** "Ctrl twice" used `SetWindowsHookEx(WH_KEYBOARD_LL)`, the typical keylogger API. It now uses Raw Input, which only receives notifications, can't block or change keys, and only looks at Ctrl.
- **Full metadata** in the `.exe`: product, publisher, version, description and copyright.
- **Explicit manifest** (`asInvoker`): it never requests elevation.
- **No packing, compression or obfuscation.** Packed executables score worse in antivirus engines.
- **Proper per-user installation**: standard folder, entry in *Installed apps*, uninstaller. It's not a loose `.exe` in Downloads.
- Shortcuts are created with the Windows Shell API, not with scripts (`WScript.Shell`).

What helps most is a **digital signature (Authenticode)**, and it isn't in place yet. The build already signs everything automatically once a certificate is configured. Details in [docs/ANTIVIRUS.md](docs/ANTIVIRUS.md) (Spanish).

### If your antivirus flags Paster

1. Check that you downloaded it from [the official Releases page](https://github.com/dotcom350/Paster/releases), and [verify the SHA-256](#verify-your-download).
2. Report it as a false positive. For Defender: <https://www.microsoft.com/wdsi/filesubmission>.
3. Open an [issue](https://github.com/dotcom350/Paster/issues) with the antivirus name and the detection name, so it can be reported from here too.

---

## Uninstall

**Settings → Apps → Installed apps → Paster → Uninstall**, or run `Uninstall.exe` in the install folder.

The uninstaller asks whether to also delete your settings (`%APPDATA%\Paster`). It removes the shortcuts, the start-with-Windows entry and the program folder.

## Troubleshooting

| Problem | Solution |
|---|---|
| The shortcut does nothing | Another program may be using it. Choose another one in **Settings → General**. |
| "Could not open port 1455" when signing in to ChatGPT | Close any open `codex login` and try again. |
| ChatGPT dictation fails | That service isn't official. Add an OpenAI API key in **Settings → Dictation**, or switch the engine to "OpenAI". |
| Nothing is pasted in a program running as administrator | Windows doesn't allow a normal program to type into an elevated one. Use **Copy**. |
| Something else | Check `%APPDATA%\Paster\paster.log` and open an [issue](https://github.com/dotcom350/Paster/issues). |

---

## For developers

### Repository layout

| Path | Contents |
|---|---|
| `PASTER/` | The app (WinForms, .NET 10) |
| `PASTER/Lang/` | Translations (pt, fr, de, it) keyed by the English text. English and Spanish are in the code. |
| `installer/Paster.Setup/` | Animated installer and uninstaller (.NET Framework 4.8, included in Windows) |
| `build/build.ps1` | Builds everything into `artifacts/PasterSetup-<version>.exe` + `.sha256` |
| `build/check-translations.ps1` | Lists texts missing from the translation files |
| `.github/workflows/` | CI on every push; release when a `v*` tag is pushed |
| `docs/` | [Releasing](docs/RELEASING.md) and [antivirus](docs/ANTIVIRUS.md) guides (Spanish), images |

### Build

Requirements: Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
./build/build.ps1                                        # version from Directory.Build.props
./build/build.ps1 -Version 1.4.1                         # another version
$env:PASTER_SIGN_CERT = "C:\path\cert.pfx"; ./build/build.ps1   # signed build
```

Preview windows without installing (no tray icon, no shortcuts):

```powershell
Paster.exe --demo-settings 2        # settings page: 0 AI, 1 Actions, 2 Dictation, 3 Hand control, 4 General, 5 About
Paster.exe --demo-dictation         # dictation window
Paster.exe --demo-update            # update window
PasterSetup.exe /preview=done       # installer pages: working | done | error
Paster.exe --demo-open out.txt "open notepad" "open youtube"   # what each phrase would open (opens nothing)
Paster.exe --demo-hand photo.jpg out.png                       # the hand cursor's preview for a photo
Paster.exe --demo-listen es out.txt a.wav b.wav              # what the offline listener hears in 16 kHz WAVs, and what it would open
Paster.exe --demo-glow out.png                               # the pointer glow of the hand cursor
Paster.exe --demo-guide out.png                              # the gestures guide (and out.big.png: the drawings, large)
Paster.exe --demo-gestures point.jpg v.jpg out.txt            # a scripted gesture sequence, mouse actions written to a file
```

### Publishing a version

1. Add the changes to [CHANGELOG.md](CHANGELOG.md).
2. Bump `<Version>` in [Directory.Build.props](Directory.Build.props).
3. Commit, create the tag and push it:
   ```powershell
   git tag v1.4.1; git push origin main v1.4.1
   ```
4. GitHub Actions builds the installer and publishes the release. Installed copies will see it within an hour (with the default interval).

More details in [docs/RELEASING.md](docs/RELEASING.md).

### Translating

Add `PASTER/Lang/<code>.json` (copy an existing one), register the code in `L.Supported` and run `./build/check-translations.ps1`.

## Credits

- Icons: [Reicon](https://reicon.dev) (MIT). Provider logos: [Simple Icons](https://simpleicons.org) (CC0).
- Audio capture: [NAudio](https://github.com/naudio/NAudio) (MIT).
- Hand cursor: [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT) and the [MediaPipe](https://github.com/google-ai-edge/mediapipe) palm and hand landmark models (Apache 2.0) in the ONNX versions of the [OpenCV model zoo](https://github.com/opencv/opencv_zoo).
- Voice commands: [Vosk](https://github.com/alphacep/vosk-api) and its small models (Apache 2.0).

Made with ♥ by David RT.
