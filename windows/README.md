# Onyx

Onyx is a voice assistant for one Windows PC. Say what you want; it opens, clicks, types, draws and tells you when it is done. This is a private build: it never updates itself and sends no usage data.

It is built on work by Shrey Vaughn and contributors (MIT). Thank you.

## Talking to it

- **Open Mic:** just talk: "open Discord", "افتح ديسكورد". It needs no name, also while you are in a call or the PC plays sound. Everything that is said near the microphone then goes to the AI as text, and the AI leaves alone what is not for it. That uses your plan, so switch it off when others talk for long.
- **Its name takes away every doubt:** "Onyx, delete the file." In a call or while the PC plays sound, these need it: to delete, pay, install, allow something or switch the PC off, and "stop listening". Or say "Onyx", wait for "Yes?", and go on.
- **Push to Talk:** it hears you only while you hold the talk key (right Ctrl, or another one that you choose in settings) or the button on the dashboard. Its name does nothing then.
- **A second key** only types what you say.
- **The choice between the two** is on the dashboard, in the tray menu and in Settings, Status. It stays as you left it: tapping the talk key never changes it. **Mute** closes the microphone in both. **Interrupt** or Esc stops what Onyx says and does.
- **The dashboard says what the microphone does:** Ready to hold, Listening, Hearing speech, Processing, Speaking, Muted, Paused, Reconnecting or Mic unavailable, and why.
- **Ctrl+Alt+Space** or the tray icon opens a box to type in.
- **"Onyx, stop listening"** goes back to Push to Talk.
- **"Ignore whatever I say"** (or "don't listen to me, I'm going to talk to my friend") lasts until you say "Onyx", type or hold the talk key. Until then nothing you say goes to the AI.
- **F11** makes the dashboard fill the screen, and F11 again makes it a window. It opens as a small window and remembers its place on each screen.
- **The opening** plays when Onyx starts: the mark builds itself up, the lines below say what is ready, and the dashboard comes in behind it. Any key, click or request ends it at once. "Greeting at start" in Settings, Voice switches it off, and it does not play over a full screen, in a contrast theme or where Windows shows no animations.
- **Drop a file** on the dashboard, or click the dashed box. "Summarise this file" or "translate it" are about that file then. The first 20,000 characters of a text or Word file go to the AI, and only with a request that may be about it. A PDF or a picture is opened and read from the screen. The cross takes it away again; the file itself stays where it is.
- **Hand signs do not move the mouse** unless you tick "HAND MOVES THE MOUSE" under "Hand signs" on the dashboard. It starts switched off.
- **Long lists from an inbox** are said in short, and the whole list is on the screen. "Read me all of them" reads everything.
- **Controls** (the sliders at the top) has the morning brief, the wake word (in Open Mic only what begins with "Onyx" counts), Wake now, Push to Talk, Talk over it (off: Onyx finishes its sentence, and "stop" still ends it) and the look of the middle, sphere or reactor core.
- **Screen agent** shows the goal, each step and how it ended, and its cross stops what runs. **Communications** has what you said, what Onyx answered, and in the lines SYS what was switched.
- **Esc** stops all it is doing. So does locking the PC.

With loudspeakers the microphone is deaf while Onyx speaks, so that it never answers itself. "Stop" over its voice works with a headset; with loudspeakers use Esc or the talk key.

New notifications of Windows are told aloud, who and which app and never what they say ("Sara, on WhatsApp."), in a call too. A title that is not surely a name is left out ("A notification from Outlook."). Onyx looks every two seconds and only reads: it cannot open, answer or remove one. It is silent with spoken replies off, with Do not disturb, while the PC is locked and after "don't answer me when I talk to my friends". The switch is in the settings, under Voice; Windows' own is in Windows Settings, Privacy & security, Notifications.

## Recording a test session

**Record test session** on the dashboard is for finding out why a command was missed. It is off until you press it, asks first, and never starts by itself. While it runs, the dashboard, the title of the window, the tray icon and a small "REC" badge say so, also when the dashboard is minimised.

- It keeps all that the microphone hears, before Onyx decides what is for it, and what Onyx and Mega say, each on its own track, with the words, the decisions and the reasons on one clock. Without "Also record between holds" it keeps only the holds in Push to Talk, and then up to 0.3 seconds before the key, which Onyx does read, are missing in the recording.
- Mute, a locked PC and sleep halt it, and only "Resume recording" goes on. A gap says why it is there.
- It ends by itself after an hour, and recordings stay until you delete them. Settings, Recordings changes both.
- The files lie in `%LOCALAPPDATA%\Onyx\test-recordings`. Only your Windows account can open them, and nothing of them is sent. Settings, Recordings plays, exports a part as a ZIP and deletes.

## When it missed something

Press **Ctrl+Alt+M** in any app within half a minute, or **Mark missed command** in Settings, Recordings. No recording is needed. Onyx says at which step the words were lost: no sound, too quiet, not known as your voice, no words in it, left alone, the AI, or the spoken reply. While Onyx runs it takes this shortcut from other apps.

The times and numbers of it go to `missed.jsonl` beside the log, and one line for each attempt to `attempts.jsonl`. Neither holds a word or a sound.

A speech engine that fails is loaded again and reads the same words again. If it fails once more, the next engine takes over, and the first is tried again later by itself.

## What it does with your words

- Speech becomes text on this PC: Parakeet, Whisper, or Cohere on the graphics card. The sound never leaves it.
- The words, and the names and text of the controls on the screen, go to the AI you chose: your Claude plan, a model on this PC, or a service with an API key. With "Look at pictures" on, it may also get one picture of a window or the screen at a time. Password managers are painted black.
- A password, code or key that something announces ("my password is …") or that looks like a known key is taken out before anything goes to the AI, also out of your rules and of what it remembers. If it is in the request itself, nothing is sent and Onyx says so. It cannot see a secret that nothing announces, or one in a picture. Settings shows rules with one masked, and deletes them.
- What you ask for, it does, without asking for permission. A step that cannot be taken back (send, delete, pay, install, sign out) and that you did not ask for is left out, and it says so; "Onyx, do it" does it. Password fields and dangerous commands are always refused.
- What you said to it is kept on this PC, for good, until you remove it on the page Memory. Up to three lines of it that fit a request go to the AI with it, but not beside a call or sound. Its short answers are kept too, but none that was given in a browser or a chat, or from a page, a picture or the Taiba files. Talk that was not for it is not kept, nor is a request with a password or a code in it, or one in a password manager, or a card number. Resetting your Windows password from outside, or a new Windows, makes the file unreadable, and there is no copy.
- It asks only when it cannot tell who or what you mean.
- Onyx can also answer from a folder of hospital reference files (`taiba` in `settings.json`). Those files are private and not part of this repository. Without them this part does nothing.
- Several requests can run at once. When you use the mouse or keyboard, it waits.
- It cannot use apps that run as administrator: Windows does not allow it.

## Where things are

| | |
|---|---|
| Settings, encrypted API keys, and a copy of the last good settings (`settings.json.bak`) | `%APPDATA%\Onyx` |
| Speech models | `%LOCALAPPDATA%\Onyx\models` |
| What you said to it, encrypted for your Windows account on this PC | `%LOCALAPPDATA%\Onyx\memory` |
| Logs: failures, timings and missed commands, never your words | `%LOCALAPPDATA%\Onyx\logs` |
| The painter, the human voice and their models, optional | `%USERPROFILE%\OnyxTools` |
| The sample of the British butler, made with the free Kokoro voices; copy it to `OnyxTools\voices` | `voices\butler.wav` in this folder |
| Pictures it made | `Pictures\Onyx` |

## Needs

- Windows 10 version 2004 or later, or Windows 11, and the .NET 10 Desktop Runtime.
- Claude Code for Windows, signed in, unless another AI is chosen.
- A microphone that desktop apps may use (Windows Settings, Privacy, Microphone).
- For Cohere speech and painted pictures: a graphics card. For pictures: Microsoft Edge.

## Build and check

With the .NET 10 SDK of `global.json`:

```
cd windows
dotnet build -c Release
dotnet test -c Release
dotnet publish src/Onyx.App -c Release -r win-x64 --self-contained false -o out/win-x64
```

- `src/Onyx.Core`: the rules, without Windows. `src/Onyx.App`: the program (WPF).
- `tests/Onyx.Core.Tests`: unit tests.
- `tests/Onyx.WindowsCheck`: everything else. Without a mode it lists its modes.
  - `--headless all`, or one group such as `openmic`: the real engine and the real Open Mic against a scripted PC, AI and microphone. Safe while the PC is in use.
  - `--bench --wake`: how well the name is heard, and that talk without it does nothing, with the real speech engine.
  - `--model <case>`: made-up screens for the real AI. It costs turns of your plan.
  - `--desktop` and `--headed` **take over the keyboard and mouse**.
