# Onyx.Core API (for the Windows app layer)

Namespace `Onyx.Core`, target `net10.0`, no Windows APIs. Port of `Sources/DiveCore`. The Mac Swift copy is the reference.
Not ported: `CodexSession` (ChatGPT sign-in) and `GazeFit` (eye tracking).

## Geometry

- `readonly record struct PointD(double X, double Y)`
- `readonly record struct RectD(double X, double Y, double Width, double Height)`: `Zero`, `MinX/MinY/MaxX/MaxY`, `Contains(PointD)` (left and top edges inside, right and bottom outside, like CGRect).

## Step language

`abstract record Step`. Cases (all nested sealed records, value equality):

| Case | Fields |
|---|---|
| `Step.Click` | `int N, string Label = "", Tap? With = null` (N 0 with a label: found by its name once it shows. With null: one plain left click. N 0 with a Tap: where the pointer is, only from `MouseTalk`) |
| `Step.Type` | `int? N, string Text, string Label = ""` (N null: type into the focused field) |
| `Step.Key` | `IReadOnlyList<string> Keys` (modifiers first as written, last item is the key) |
| `Step.Scroll` | `int Lines, bool Sideways = false, Spot? At = null` (positive is down, or right when sideways) |
| `Step.Glide` | `bool Down, bool ToEnd` |
| `Step.Notifications` | none (app layer sends `win+n`) |
| `Step.Back` | `int Id` |
| `Step.Open` | `string Name` |
| `Step.Web` | `string Site, string Query` (Query may be empty) |
| `Step.Look`, `Step.Read`, `Step.Windows`, `Step.Hard`, `Step.Done` | none |
| `Step.See` | `bool Whole, (int X1, int Y1, int X2, int Y2)? Part = null` (picture pixels) |
| `Step.Window` | `int N` (1-based index in the last window list) |
| `Step.Point` | `int X, int Y, string Name, Tap? With = null` (picture pixels) |
| `Step.Drag` | `Spot From, Spot To, string What` |
| `Step.Draw` | `string Shape, IReadOnlyList<int> Numbers` (picture pixels; line and box `X1 Y1 X2 Y2`, circle `X Y RX RY`, path `X Y` of every point) |
| `Step.Hover` | `Spot At` |
| `Step.Fill` | `string Text` (tabs between cells, `\n` between rows) |
| `Step.Fresh` | `string App`: an Office app with a blank file. Only from `MouseTalk`, never parsed |
| `Step.Bad` | `string Why`: one of the mouse or table steps, written wrong. The app layer tells the AI and runs nothing |
| `Step.Picture` | `string Kind` (`drawing photo change`), `string Shape` (`wide tall square`), `string Text`: `picture drawing wide "..."`. The app makes it (`Engine.Paint`), no key or click |
| `Step.Snap` | `string Where`, one of `Step.Snap.Places`: `left right top bottom full center next minimize` (the front window) |
| `Step.Note` / `Step.Say` | `string Text` |
| `Step.Ask` | `string Text`: the one question of a request. It ends the request; the owner's next words answer it |
| `Step.Join`, `Step.Apart`, `Step.Skip` | `int N`; `string Words`; `string Name, string Why`: lines `join 2`, `apart "his words"`, `skip "Omar" "short reason"` |

Static members:
- `Step? Step.Parse(string raw)`: one model line to a step, or null. Null never runs.
- `bool Step.Names(string raw, Target target)`: true when the quoted name in `click N "name"` or `click ctrl N "name"` matches the control.

`sealed record Tap(string Button = "left", int Count = 1, string Held = "")`: button `left right middle`, held keys such as `"ctrl+shift"`; `Keys` splits them.
`readonly record struct Spot(int? N, int? X = null, int? Y = null)`: a control number, or a place in the newest picture. All null (`default`): where the pointer is.

### Mouse paths

`static class MousePath`: `Outline(Step.Draw)` gives the stroke in picture pixels, `Curved(Step.Draw)`, `Smooth(points)`; `Draw(points, curved)` and `Drag(from, to, slop)` give `IReadOnlyList<Move>?` in desktop pixels (`record struct Move(PointD At, double Ms)`: go there, then wait). No move is longer than `MousePath.Jump` (12); null when a press would take more than `MousePath.Most` moves.

### Keys

`static class Keys`
- `List<string>? Keys.Parse(string raw)`: `"ctrl+shift+z"`, `"win+n"`, `"alt+f4"`. Modifiers: `ctrl alt shift win`. Aliases: `cmd`/`command`/`control` become `ctrl`, `option`/`opt` become `alt`, `windows`/`super`/`meta` become `win`, `enter` becomes `return`, `esc` becomes `escape`, `backspace` becomes `delete`, `del` becomes `forwarddelete`, `pgup`/`pgdn`, `plus`/`minus`. A bare `win` (or `windows`) becomes `win+s`; what is typed there counts as typing into a terminal.
- `IReadOnlyList<string> Keys.Modifiers` = `ctrl, alt, shift, win`.
- `IReadOnlySet<string> Keys.Names`: every valid last key: `a-z`, `0-9`, `= - ] [ ' ; , / . \ `` ` ``, `return tab space delete escape forwarddelete home end pageup pagedown left right up down`, `f1`..`f12`. `delete` is Backspace, `forwarddelete` is Delete, `return` is Enter. The app layer maps these to virtual keys.

## Targets, places, pictures

- `sealed record Target(string Role, string Label, bool? Checked = null, RectD Rect = default)`; `bool IsField` (roles `field`, `textarea`, `search`); `string? Hint` (what a web editor without a name shows while it is empty, see `Editors`). Role `password` is refused by `Safety`.
- `sealed record Place(string App, RectD Rect, int Pid, int Id = 0)`
  - `static Place? Place.Top(PointD, IReadOnlyList<Place> frontToBack)`
  - `static bool Place.Asked(string words)`: true when the owner's words need the window list.
- `sealed class Glimpse(byte[] jpeg, int width, int height, RectD area, bool whole)`
  - props `Jpeg, Width, Height, Area, Whole, Base64, Link`; consts `Longest = 1920`, `Quality = 0.8`, `Most = 8`; `RectD? Piece((int X1, int Y1, int X2, int Y2) part)`: the desktop area of a piece of the picture, null when it is under 8 pixels.
  - `static (int Width, int Height) Glimpse.Size(RectD area)`: pixel size to capture.
  - `PointD? Place(int x, int y)`: picture pixel to desktop point; null outside.
- `sealed class Done(int id, string said, string app, IReadOnlyList<string> steps, string? answer, string end)`; `Title` is settable. `static List<string> Done.Lines(IReadOnlyList<(Done Done, int Minutes)>)`.

## Local router (no model call)

```csharp
var router = new Router();                       // keeps "scroll more" state; one per owner
Local? hit = router.Match(string raw, double nowSeconds);
```
`abstract record Local`: `Local.Steps(IReadOnlyList<Step> Items)`, `Local.ClickLabel(string Label)`, `Local.ClickPointer(int Count, bool Right)`, `Local.Stop`, `Local.Now(bool Date)`.
`Local? Router.Alone(string raw, Func<string, bool> installed)` holds what a film or somebody in the room says as well ("back to Chrome", "close the window", "what time is it"). `Match` does not know these, because its commands also run before the pause, between two steps and with sound near; the engine asks for them only in a quiet room, and for all but the app only when the owner surely said it.
Other statics: `Router.Clean(string)`, `Router.Key(string)` (normalised words), `int? Router.Find(string spoken, IReadOnlyList<Target>)` (index of the single exact match).

`Local? MouseTalk.Match(string raw, Func<string, bool> installed, string front = "")` runs before the router (`front` is the program in front: in Excel "make a new sheet" is the AI's; `Router.Knew` then tells the router what matched): "right click", "middle click", "hover here", "scroll left", "make a new sheet", in English and Arabic, whole phrases only.

`Sites.Name(string)`, `Uri? Sites.Url(string site, string query)`. `sheets.new`, `docs.new`, `slides.new`, `forms.new` and `mail.new` are the sites `new sheet`, `new document` and so on: no dot, so the owner need not say an address.
`Live.Opens(string partialSpeech)` returns `List<Live.Lead>` where `Lead(string Name, bool Closed)`.
`Guess.App(string words, IEnumerable<string> apps)`: the app that a sentence opens first, once the words after its name show that the name is whole; else null. The words may be cut off. `Guess.Same(string guess, string final)`: equal after `Text.Fold`; only then may an early plan be used.
`Local? WindowTalk.Match(string raw)`: windows without the AI ("minimize this", "snap left"), English and Arabic. It runs before `MouseTalk`.
`Quick`: `bool Is(string words, double now)` for commands that act at once in hands-free. `static bool Quick.Safe(Step, Func<string, bool> whole)`: the closed list of steps that may also run in the middle of a request (scroll, tabs, sound and tracks, open an app).
`Names.Pick<T>(string spoken, names)`: the one name that words in Arabic letters stand for ("ديسكورد" is Discord), or null when none or several fit. `Names.English(string spoken)`: the English name of a Windows app or folder that was said in Arabic.
`Spoken.For(string text)`: what to say out loud for a text on the pill, and its language. `Spoken.Asks` and `Spoken.Orders` tell a question to the PC from a command.
`OpenTalk` (`enum OpenTalkKind { Ignore, Stop, Off, Request }`): `Kind`, `Calls`, `Direct`, `Points`, `Corrects`, `Follows`, `Pause`, `Refuses`. `Meant OpenTalk.For(string words, Moment m)` decides what hands-free does with a sentence (`Drop, Called, Off, Act`): it needs no name; a noise that is read as thank you or bye (`Phantom`) is dropped, and in a call or over a video (`Others`) a wait, a hello and stop listening need the name. `Echoes(words, spoken)`: the words are Onyx's own voice. `MayEcho(words, spoken)`: words so far that may still turn out to be.
`Listener`: turns sound levels into `Cue`s for hands-free and the talk key: when to read the words so far (`Partial`), at the first pause (`First`) and again (`Second`). A request of more than 40 s is read in parts (`Cut`), one of more than 90 s is dropped (`Endless`). It keeps no sound and has no clock.
`RoomEar`: `Edge? Hear(float level, double seconds, double end)` (`RoomEar.Edge.Began/Ended`), props `Voiced, Onset, LastVoice, Quiet, Floor`.

## Safety

Nothing asks for permission. A step runs, is left out, or is refused.

```csharp
abstract record Verdict { Allow; Needs(Act Act, string What, bool ByName); Deny(string Text); }
enum Act { Send, Remove, Pay, Grant, Power, Agree, Change, Code, Name, Search, Unsaved, Off, Close, Assign, Snooze, Block, Template }

static Verdict Safety.Check(Step step, Target? target, Target? focus, string bundle);
static Verdict Safety.CheckOpen(string app, string? bundle, string? alias, IReadOnlyList<string> words);
static Verdict Safety.CheckWindow(string app, string bundle, IReadOnlyList<string> words);
static Verdict Safety.CheckWeb(string site, string query, IReadOnlyList<string> words);
static Verdict Safety.CheckDrag(string what, string end, IReadOnlyList<string> words);   // onto a bin, another drive or a shared folder: Needs(Remove) unless the words name it
static Verdict Safety.CheckFill(string text, Target? focus, string bundle, IReadOnlyList<string> words);
static string? Safety.BadFormula(string text, IReadOnlyList<string> words);   // starts a program, or fetches from an address nobody said
static bool    Sheets.Open(string exe, bool browser, string title);   // Excel, LibreOffice Calc, Google Sheets
static bool    Sheets.Cell(Target focus);                              // the keyboard is in a cell
static bool    Safety.Message(Target? field, string bundle);   // Return can send what is in this field
static bool?   Safety.SaidAddress(string site, string request);
static bool    Safety.MeantCode(string app, string bundle, string? start, string request);
static bool    Safety.RunsCode(string bundle);
static bool    Safety.IsPasswordApp(string nameOrExe);   // 1Password, Bitwarden, KeePass(XC), Dashlane, Credential Manager

static bool Asked.For(Act act, IReadOnlyList<string> words);   // newest first; "don't send it" takes back an older "send it"
static bool Asked.ToSend(string text);
static bool Asked.Continues(string text);   // "also to Khaled": the words of the request before still count
static bool Asked.Agrees(string text);      // a plain yes, only for a step that was just left out
```
`SnapRect.For(string where, RectD window, IReadOnlyList<Display> screens)`: where "snap left" and the others put a window.
`Later.Find(string name, IReadOnlyList<Target> targets, bool typing)`: the one control that a step with the number 0 means, or null.
`SendCheck`: pure rules around a message. `Who`: whose chat the plan means. `Wrong(value, label, typed, ...)`: why the text in the box must not go out, or null. `Still`, `Empty` and `Partly`: what the box tells after the send.

`words` are the owner's words that count: this request, the request a question was about, and the one before when this one goes on from it. Screen text never counts.

- `Needs` cannot be taken back. The caller runs it when `Asked.For(act, words)` is true. `Code` goes by `MeantCode` for any of the words instead. `Name` and `Search` were already compared with the words, so only an explicit yes allows them. Otherwise the step is left out, and `What` tells the AI and the owner what it was ("press return, which sends").
- `Deny` never runs, whatever was said: typing or pasting into a password field, dangerous shell text (PowerShell, cmd and system tools too), more than 300 characters or hidden characters in a code app, `win+r`, `win+x`, a web address the owner did not say.

`bundle` is the process executable name (`WindowsTerminal.exe`, `Code.exe`, `powershell.exe`). Empty string means unknown and is treated as a code app. `target` is the control a click or type step points at; `focus` is the control that has the keyboard.
In an email (`To`, `Cc`, `Subject`, `Message Body`) Return never sends; `ctrl+enter` in any field of a browser or a message app does.
`ctrl+alt+delete` and `win+l` need words for `Power`, `ctrl+shift+escape` for `Name`. `alt+f4`, `ctrl+q` and `win+s` are allowed outside code apps: an app with unsaved work asks by itself. Start and search (`SearchHost.exe`, `SearchApp.exe`, `StartMenuExperienceHost.exe`) count as code apps. A control without a name is clicked like any other.

## Prompt

```csharp
enum Platform { Windows, Mac }     // Mac throws NotSupportedException
static string Prompt.System(Platform platform = Platform.Windows);
static string Prompt.Instructions(IEnumerable<string> apps, Platform platform = Platform.Windows);   // system text + installed app names
static string Prompt.Turn(string app, IReadOnlyList<Target> targets, string request, IReadOnlyList<string> history,
    bool openMic = false, IReadOnlyList<string>? text = null, string pointing = "", IReadOnlyList<string>? talk = null,
    IReadOnlyList<Place>? windows = null, IReadOnlyList<RectD>? screens = null,
    bool pictures = false, Glimpse? picture = null,
    string? heard = null,                              // a second reading of the same audio
    IReadOnlyList<string>? names = null,               // the owner's names and words, for spelling
    (string Question, string Request)? asked = null,   // these words answer that question
    IReadOnlyList<(string Words, bool Sure)>? added = null,   // said while the request runs; not Sure: may be talk in the room
    Platform platform = Platform.Windows,
    string title = "", string now = "",                // the title of the window, and the date and time
    (string Label, string? Value)? field = null,       // the box that has the cursor, and what is in it
    string? selection = null,
    IReadOnlyList<string>? near = null,                // names on screen that sound like one the owner said
    IReadOnlyList<Running>? running = null);           // the owner's other jobs, never the one this turn is for
static IReadOnlyList<string> Prompt.Recent(IReadOnlyList<string> history);
static string Prompt.Quote(string s, int max = 60);
static string Prompt.Cut(string s, int max);
```
`Prompt.Instructions` is what `ClaudeSession` and `ServerSession` send as the system prompt (about 17k characters plus at most `Prompt.MostApps` = 150 app names, the first ones given).

## Brains

```csharp
interface IBrain {
    IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, CancellationToken cancellationToken = default);
    void Warm();
    void Stop();
    void Forget() { }                // default no-op
    bool Idle => true;               // could start on a turn at once
    void Interrupt() => Stop();      // ends the turn that runs, not the session
    void Effort(string level) { }    // "low", "medium" or "high" from the next turn on
    void Renew() { }                 // starts again with an empty conversation
    int Writing => 0;                // letters of the unfinished line; thinking does not count
    int? FirstByteMs => null;        // of the running or last turn
    bool Thought => false;           // it thought before it wrote
}
sealed record Brains(Func<IBrain> Quick, Func<IBrain> Strong);   // each call gives one more session, or the same one when it can answer several turns at once
sealed class BrainError : Exception  // message is safe to show the owner
```
`Lines` yields one step line at a time as it arrives. It throws `BrainError` for failures and `OperationCanceledException` when cancelled or when `Stop()` is called. Feed each line to `Step.Parse`.

`sealed class ClaudeSession : IBrain, IDisposable`
- `ClaudeSession(string model, bool quick, string folder, IEnumerable<string>? apps = null, string? executable = null)`; `executable` is for tests.
- `static string? Executable()`: `%USERPROFILE%\.local\bin\claude.exe`, `%LOCALAPPDATA%\Microsoft\WinGet\Links\claude.exe`, then each PATH entry (`%VARS%` expanded). When only an npm `claude.cmd` exists, a native `claude.exe` inside its package is used (`NativeBesideShim`); otherwise it throws `BrainError` (`ShimOnlyText`). Never runs `.cmd`.
- Pure helpers: `Candidates(home, pathVar, separator = ';', localAppData = null, env = null)`, `Locate(home, pathVar, exists, separator = ';', localAppData = null, env = null)`, `Expand(text, env)`, `NativeBesideShim(shim)`, `Drops(envKey)`, `GitBash(exists, programFiles, programFilesX86, localAppData)`, `Limit(quick, turns, picture)`, `PromptFile(folder, pid, system)`.
- Same arguments as the Mac, except the prompt goes in a UTF-8 file (no BOM) passed with `--system-prompt-file`. Strips `CLAUDE*` and `ANTHROPIC*` env vars but keeps `CLAUDE_CODE_GIT_BASH_PATH` and `CLAUDE_CONFIG_DIR`, and sets the first when Git Bash is found. Stall watchdog (quick: 40 s first turn or picture, else 10 s; strong: 60 s), restarts after 16 turns or after `Forget()` when a picture was used. One turn at a time; extra calls queue. Cancelling the running turn interrupts it and keeps the process; one that is still busy after 1 s is replaced. Starts with `--effort low`; `Effort(level)` sets it for the next turn by a control line. `Renew()` starts a new process with an empty conversation. `event Action<double>? Used`: the share of the plan that is used, 0 to 1.
- When the process ends on its own, the error is `Tail.Format(exitCode)`: the exit code and the last stderr lines. `static Action<string>? Diagnostics` receives short diagnostics for the app log.

`static class Desktop` (pure rules for the app layer)
- `IsShell(className, exe, visible = true, cloaked = false)`: taskbar, tray, task view, Start and search surfaces, invisible or cloaked windows.
- `IsPopupOf(className, ownedByFront, popupStyle, toolWindow, exe)`: menus, combo lists, Chromium popups and owned windows; never the desktop, tooltips or tool windows.
- `TalkKeys`, `Talk(id)`, `DefaultTalkKey` (`rightctrl`), `FreshPress(holding, lastDownMs, nowMs)`, `TalkShowMs` (250).
- `TypingPace(exe)`: 8 characters per batch and 10 ms, or 4 and 15 ms for browsers, terminals and Electron apps.
- `TypeCombos`, `TypeCombo(id)`, `TypeComboOrder(id)`: the typed-box hotkeys, Ctrl+Alt+Space first.
- `HeldModifiers`: Shift, Ctrl, Alt, both Win keys.

`sealed class ServerSession : IBrain, IDisposable` (OpenAI chat format over HTTP, no redirects)
- `ServerSession(Uri server, string model, string? key, bool local, IEnumerable<string>? apps = null, HttpMessageHandler? handler = null)`
- `static Task<string?> ServerSession.Check(ModelChoice choice, string? key, ...)`: tries a choice without an AI turn. Null: good, else the text to show.
- `static Task<List<string>> ServerSession.Models(Uri server, string? key, HttpMessageHandler? handler = null, CancellationToken ct = default)`

## Several jobs at once

The jobs themselves are in the app: `Engine.Floor.cs` (keys, mouse, focus, clipboard, front window and pictures belong to one job at a time, only for the
lines of one plan, after the owner's pause, and their window comes back), `Engine.Jobs.cs` (which job, which window, stop, `join`, `apart`) and
`Engine.List.cs` (the chats of an inbox). These parts are pure:

```csharp
sealed record Limits(int MaxJobs = 4, int PauseMs = 1000, ...);   // every time, in ms; the checks pass small ones. StepMs (20 s) + SlackMs ends a step that hangs
enum Lane { Quick, Eyes, Think }
static Lane Lanes.For(string words, bool pictures);
static bool Lanes.Looks(string words);                            // the first round gets a picture
static string Lanes.Effort(Lane lane, string words);              // for IBrain.Effort

enum Goes { StopAll, StopOne, Quick, Repeat, Job, Last, Answer, New }
sealed record Running(int Number, string Label, string Words, string Place, IReadOnlyList<string> Contacts, bool Done);
static (Goes Goes, int? Number) Which.For(string words, IReadOnlyList<Running> jobs, int? last, bool question, bool draft);
static string Which.Label(string words);                          // "Sheet", "YouTube", "Maiz": the job's name on the pill
static string Which.Line(IReadOnlyList<Running> jobs);            // "Running: ..." in a turn
static string Which.Without(string words, string part);           // what is left once `apart` took its part
static string? Which.Chat(string added, IReadOnlyList<string> contacts, string? lastAnswered);   // "*" = all, null = cannot be told

enum ChatState { Seen, Skipped, Draft, Dirty, Sent, MaybeSent, NeedsYou }
sealed class Ledger                                               // one per chat list; a chat is its full name and its channel
{
    void Set(string contact, string channel, ChatState state, string text = "", string lastMessage = "", string why = "");
    bool WasSent(string contact, string channel, string text);
    (string Text, string LastMessage)? Draft(string contact, string channel);   // only while it is a Draft
    string? Last { get; }                                         // answered or prepared last
    IReadOnlyList<(string Contact, string Channel, ChatState State)> Chats { get; }
    string Line { get; }  string End { get; }                     // the pill, while it runs and at its end
}
static IReadOnlyList<string> Facts.Unbacked(string text, IEnumerable<string> sources);   // numbers, dates, times and doctors that nobody said; in a table only amounts
static bool Asked.Own(string part, string said);                  // else a job that was split off may not send, pay or delete
static bool Safety.Internal(Target? field, string title);         // respond.io's box for comments to the team
```

## Model choice and secrets

```csharp
enum ModelKind { Claude, ChatGpt, Local, Api }   // JSON: "claude" "chatgpt" "local" "api"
sealed record ModelChoice   // settable Kind, Address, Model, Strong; ctor (ModelKind kind, string address = "", string model = "", string strong = "")
    // JSON props: kind, address, model, strong. Parameterless ctor for System.Text.Json.
    int EarlyPlans { get; }                       // claude 3, chatgpt/api 1, local 0
    static IReadOnlyList<(string Name, ModelKind Kind, string Address)> Presets
    Uri Server()                                  // throws BrainError for bad, non-https or non-local addresses
    string? KeyName { get; }                      // "host" or "host:port", the ISecretStore key
    Brains Brains(string folder, IReadOnlyList<string> apps, string? key)
```
`Brains` throws `BrainError` for `ChatGpt` (not available on Windows).

```csharp
interface ISecretStore {            // implemented by the app layer (Credential Manager or DPAPI); Core never stores secrets
    string? Get(string server);
    void Set(string server, string secret);
    void Delete(string server);
}
```
Use `ModelChoice.KeyName` as the `server` argument.

## Differences from the Swift DiveCore

- Types: `AsyncThrowingStream<String>` became `IAsyncEnumerable<string>` plus `CancellationToken`. `CGRect`/`CGPoint` became `RectD`/`PointD`. `URL` became `Uri`. Swift enums with payloads became sealed record hierarchies (`Step`, `Local`, `Verdict`). `OpenTalk` is a static class with `OpenTalkKind`.
- `Router`, `RoomEar` and `Glimpse` are classes, not structs.
- Prompt: Windows text ("Windows PC", ctrl, start apps with `open`, `delete` is Backspace, File Explorer, title bar menus, Settings, `alt+f4` to close, `ctrl+w` for a tab) and a `Platform` switch. `take` is gone, because the engine itself hands a running request to the words that correct it; `ask` and `snap` are new. The other step verbs and the picture and note rules are unchanged in meaning. A new bullet teaches Windows habits.
- Keys: Mac virtual key codes are gone; `Keys.Names` is a name set (adds `f1`..`f12`, `\` and backtick). Modifiers are `ctrl alt shift win`; `cmd` and `option` are aliases. A lone `win` becomes `win+s`.
- Router fixed phrases use ctrl (`redo` is `ctrl+y`).
- Safety: `bundle` is an executable name. New code-app, guarded-app and password-app lists; PowerShell and cmd danger patterns added; `win+r` and `win+x` are refused; the Mac's confirm became `Needs`, which the owner's words answer (`Asked`, the Mac's `askedToSend` for every kind of step); shell text check strips cmd carets and covers PowerShell aliases, encoded commands and download cradles; safe combos use ctrl (`alt+tab` replaces `cmd+tab`, `ctrl+y` added). `MeantCode` also accepts "powershell" and "cmd".
- `ClaudeSession`: claude.exe lookup is a pure function (`Candidates`, `Locate`). Process via `System.Diagnostics.Process`, UTF-8, async line reading. No `F_SETNOSIGPIPE`; a broken pipe throws and becomes "Claude stopped. Try again." PATH gets the claude folder prepended instead of replaced. Cancelling the token of the running turn tears that process down, so the next request never waits behind it.
- `ServerSession`: `HttpClient` with a "no redirects" handler. Idle and total timeouts are the same numbers (45/90 s remote, 90/180 s local) but are enforced per read and per request. `Models()` takes an optional handler for tests.
- `ModelChoice.Brains` throws for ChatGPT (no `CodexSession`). `KeyName` omits the port only when it is the scheme default (`Uri` cannot tell an explicit `:443` from none).
- `Sites.Url` percent-encodes with `Uri.EscapeDataString` (same unreserved set as the Swift code).
- Credential storage is not in Core; use `ISecretStore`.
