# Onyx

Onyx is a voice assistant for Windows. Say what you want, and it opens apps, clicks, types, draws, and tells you when it is done.

## Install

1. Open [Releases](https://github.com/Khaledzahs/Onyx/releases/latest) and download `Onyx-0.6.3-win-x64.zip`.
2. Right-click the ZIP, choose **Extract All**, and keep the whole folder together.
3. Open the folder and double-click `Onyx.exe`. The app is not code-signed, so Windows may show a warning.

.NET is included in the ZIP.

## What you need

- 64-bit Windows 11, or Windows 10 version 2004 or later.
- A microphone that desktop apps are allowed to use.
- An AI to run it: [Claude Code](https://code.claude.com) signed in to your own account, a local model, or your own API key.
- Disk space for the speech model that Onyx offers to download.

## Before you turn it on

- Onyx controls your mouse and keyboard, and it can make mistakes. Press **Esc** to stop it.
- It does what you ask without asking again, including sending messages.
- In Open Mic, everything said near the microphone is turned into text on your PC and sent to the AI you chose. **Push to Talk** listens only while you hold the key.
- What you say to it is saved, encrypted, on your PC until you delete it on the Memory page.

[windows/README.md](windows/README.md) has the full guide, the privacy details, and the build steps.

## Credits

Onyx is built on MIT-licensed work by Shrey Vaughn and contributors. It is released under the [MIT License](LICENSE). See [NOTICES.md](NOTICES.md) for the other projects it builds on.
