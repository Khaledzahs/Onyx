using System.Runtime.InteropServices;
using System.Windows.Threading;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>
/// What the owner's own hands did lately. The hook thread writes it down and the jobs ask, so a job never works while they do. It holds what
/// they typed, so it stays in memory for a minute and no log ever gets it. Times are <see cref="Environment.TickCount64"/>.
/// </summary>
/// <param name="isDown">What Windows says about a key or button now: a release that the hook missed must not count as held for ever.</param>
internal sealed class Hands(Func<uint, bool> isDown)
{
    /// <summary>The hands on this PC. One for all: the hooks belong to the app, the desk that asks to the engine.</summary>
    public static readonly Hands Owner = new(vk => (GetAsyncKeyState((int)vk) & 0x8000) != 0);

    private const uint Back = 0x08, Tab = 0x09, Enter = 0x0D, Alt = 0x12, Escape = 0x1B, LeftWin = 0x5B, RightWin = 0x5C, LeftAlt = 0xA4, RightAlt = 0xA5;
    private const int KeepMs = 60_000;
    /// <summary>How long after their click or Alt+Tab a new window in front is the owner's choice. From the taskbar, Start or a Windows key an app may still have to start.</summary>
    private const int ChoiceMs = 1000, StartMs = 5000, RaisedMs = 2000;

    private readonly object gate = new();
    private readonly Dictionary<His, long> last = new();
    private readonly List<(long At, char Letter)> letters = new();
    private readonly HashSet<uint> held = new();
    private long stirred, choice;
    private bool switching, swallowed;
    /// <summary>fronted: the window that came to the front last. / clicked: the one a click fell into, until any window comes.</summary>
    private nint quiet, fronted, clicked;
    /// <summary>Where the owner went last, and where they were before that.</summary>
    private (long Count, nint Window) chose, before;
    /// <summary><see cref="chose"/> only came soon after a click somewhere else or a start.</summary>
    private bool guessed;
    private (nint Window, long At) raised;

    // ---- the hook tells ----

    /// <summary>A key of the owner. The talk key and the dictation key do not come here: talking is no reason to wait.</summary>
    /// <param name="front">The window in front. 0: Onyx's own, so the key is for no app.</param>
    /// <param name="shell">The taskbar, Start or search is in front. Only read for Enter.</param>
    /// <param name="letter">What the key types, or nothing.</param>
    /// <returns>True: the app must not get it.</returns>
    public bool Key(long now, uint vk, bool down, nint front, bool shell = false, string letter = "")
    {
        lock (gate)
        {
            stirred = now;
            // A release that went to the lock screen or to an administrator's window was never heard here.
            if (down) held.RemoveWhere(k => k != vk && !IsDown(k));
            var alt = held.Contains(LeftAlt) || held.Contains(RightAlt) || held.Contains(Alt);
            if (!down)
            {
                held.Remove(vk);
                if (switching && vk is LeftAlt or RightAlt or Alt) { switching = false; Chose(now + ChoiceMs); }
                // Only when its press was kept from the app too. Else the app would think that Enter is still down.
                if (vk != Enter || !swallowed) return false;
                swallowed = false;
                return true;
            }
            if (!alt) switching = false;
            var first = held.Add(vk);
            if (vk is LeftWin or RightWin || held.Contains(LeftWin) || held.Contains(RightWin) || (vk == Enter && shell)) Chose(now + StartMs);
            else if (alt && vk is Tab or Escape) { switching = true; Chose(now + ChoiceMs); }
            if (front == 0) return false;
            Note(now, His.Key);
            while (letters.Count > 0 && now - letters[0].At > KeepMs) letters.RemoveAt(0);
            if (vk == Back) { if (letters.Count > 0 && letters[^1].Letter != '\n') letters.RemoveAt(letters.Count - 1); }
            else if (vk == Enter) { Note(now, His.Enter); letters.Add((now, '\n')); }
            else foreach (var c in letter) letters.Add((now, c));
            if (vk != Enter || quiet == 0 || !App.Front.Belongs(front, quiet)) return false;
            if (first) swallowed = true;
            return true;
        }
    }

    /// <summary>The talk key, which apps see too: input waits while it is down, so no turn should begin.</summary>
    public void Talking(uint vk, bool down) { lock (gate) { if (down) held.Add(vk); else held.Remove(vk); } }

    /// <param name="button">Its virtual key.</param>
    /// <param name="app">It went into an app, not on Onyx's own windows or the taskbar.</param>
    /// <param name="shell">It went on the taskbar, the tray or Start.</param>
    /// <param name="window">The window of the app that it fell into.</param>
    public void Button(long now, uint button, bool down, bool app = false, bool shell = false, nint window = 0)
    {
        lock (gate)
        {
            stirred = now;
            if (!down) { held.Remove(button); return; }
            held.Add(button);
            if (app) { Note(now, His.Click); Chose(now + ChoiceMs); chose = (chose.Count + 1, clicked = window); guessed = false; }
            if (shell) Chose(now + StartMs);
        }
    }

    public void Wheel(long now) { lock (gate) { stirred = now; Note(now, His.Wheel); } }

    /// <summary>Onyx brings this window to the front, so that is no choice of the owner.</summary>
    public void Raised(long now, nint window) { lock (gate) raised = (window, now); }

    /// <summary>A window came to the front. One that pushes itself there is not the owner's choice either.</summary>
    public void Fronted(long now, nint window)
    {
        lock (gate)
        {
            // Told twice, or the click that brought it has counted already.
            var counted = window == fronted || window == clicked;
            (fronted, clicked) = (window, 0);
            if (now > choice || (raised.Window == window && now - raised.At < RaisedMs)) return;
            Note(now, His.Switch);
            if (!counted) (before, chose, guessed) = (chose, (chose.Count + 1, window), true);
        }
    }

    /// <summary>Onyx's own start of a program or a page brought this window. It comes to the front before anybody can tell that, so it may count as their choice by now.</summary>
    public void Opened(long now, nint window)
    {
        lock (gate)
        {
            raised = (window, now);
            if (guessed && chose.Window == window) (chose, guessed) = (before, false);
        }
    }

    private void Note(long now, His what) => last[what] = now;
    private void Chose(long until) => choice = Math.Max(choice, until);

    // ---- the jobs ask ----

    public long IdleMs(long now) { lock (gate) return now - stirred; }

    /// <summary><see cref="IDesk.Chosen"/>.</summary>
    /// <param name="front">The window in front now, because Windows tells <see cref="Fronted"/> a moment later. 0: none that counts.</param>
    public (long Count, nint Window) Chosen(long now, nint front) { lock (gate) { if (front != 0 && front != fronted) Fronted(now, front); return chose; } }

    public bool Held
    {
        get
        {
            lock (gate) return held.Any(IsDown);
        }
    }

    /// <summary>Who swapped the mouse buttons gets the one from the hook and the other one from Windows.</summary>
    private bool IsDown(uint vk) => vk is 1 or 2 ? isDown(1) || isDown(2) : isDown(vk);

    /// <summary>What they did from then on, and what they typed into apps, as far back as a minute. An Enter is a line break in it, and Backspace takes a letter away.</summary>
    public (His What, string Letters) Since(long tick)
    {
        lock (gate)
            return (last.Where(l => l.Value >= tick).Aggregate(His.None, (all, l) => all | l.Key), string.Concat(letters.Where(l => l.At >= tick).Select(l => l.Letter)));
    }

    /// <summary>Until it is disposed, their Enter does not reach this window or a dialog of it.</summary>
    // shortcut: one window at a time, which is enough while one job at a time has the floor; keep a list if two ever hold it.
    public IDisposable NoEnter(nint window)
    {
        lock (gate) quiet = window;
        return new Until(() => { lock (gate) if (quiet == window) quiet = 0; });
    }

    private sealed class Until(Action end) : IDisposable { public void Dispose() => end(); }

    // ---- a hook that died ----

    private volatile uint heard = (uint)Environment.TickCount;
    private volatile bool working;

    /// <summary>The hook was called, or has just been put in place. In <see cref="Environment.TickCount"/>, as Windows tells the time of the last input.</summary>
    public uint Heard { get => heard; set { heard = value; trust = DeafMs; } }
    /// <summary>The hooks were put back because they had missed something. Until they hear, any input they miss says that they still hear nothing.</summary>
    public void Doubt() => trust = 0;
    private volatile int trust = DeafMs;
    /// <summary>Both hooks are in place.</summary>
    public bool Working { set => working = value; }

    /// <summary>How long the PC was used without the hook hearing of it, in milliseconds.</summary>
    public static int Missed(uint input, uint heard) => unchecked((int)(input - heard));

    /// <summary>Windows skips a slow hook and in the end removes it, without a word. Then nobody knows what the owner does, so they count as busy.</summary>
    public bool Deaf
    {
        get
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            return !working || (GetLastInputInfo(ref info) && Missed(info.dwTime, heard) > trust);
        }
    }
    internal const int DeafMs = 2000;

    /// <summary>
    /// Asked on every tick. What the hook did not hear counts as a key, because nobody can tell what it was. True: that is over for a second, so the hooks
    /// go back in place, and a job that waits need not wait for the owner's next key.
    /// </summary>
    /// <param name="missed"><see cref="Missed"/>.</param>
    /// <param name="idle">How long ago Windows heard the last input.</param>
    public bool Unheard(long now, int missed, long idle)
    {
        if (missed <= trust) return false;
        lock (gate) { stirred = Math.Max(stirred, now - idle); Note(stirred, His.Key); }
        return idle >= 1000;
    }
}

/// <summary>
/// Low-level keyboard and mouse hooks on their own high-priority thread with its own message loop, so a busy UI thread
/// never delays the owner's typing (Windows drops hooks that answer slowly). Events go to the UI thread through the dispatcher.
/// Hold the talk key to speak, or the dictation key to write. Any other key or click by the owner means they took over.
/// A 100 ms timer on the same thread ends a talk whose key-up was lost, and puts the hooks back if Windows dropped them.
/// </summary>
internal sealed class Hooks : IDisposable
{
    private readonly Dispatcher ui;
    private readonly Thread thread;
    private volatile uint threadId;
    private nint keyboard, mouse, foreground;
    private nuint timer;
    // Kept in fields: the garbage collector must not free a callback Windows still calls.
    private HookProc? keyProc, mouseProc;
    private WinEventProc? frontProc;
    private volatile Desktop.TalkKey talk = Desktop.Talk(null);
    private volatile Desktop.TalkKey? dictate;

    // Hook-thread state. Only the hook thread reads or writes these.
    private bool holding, alone;
    /// <summary>Windows showed the held key as down (<see cref="Desktop.LostKeyUp"/>).</summary>
    private bool seen;
    /// <summary>The key that is or was held last, and whether it is the dictation key. One at a time: the other one then counts as any key.</summary>
    private Desktop.TalkKey held = Desktop.Talk(null);
    private bool dictating;
    private long downAt, lastDown;
    private long lastReinstall;

    /// <summary>The talk key went down (true) or up (false). False with alone=false means another key joined it.</summary>
    public event Action<bool, bool>? Talk;
    /// <summary>The same for the dictation key.</summary>
    public event Action<bool, bool>? Dictate;
    /// <summary>Another key went down while one of the two was held: a shortcut such as right Ctrl+C, not talk.</summary>
    public event Action? TalkJoined;
    /// <summary>A key or click by the owner, and when it was (<see cref="Environment.TickCount64"/>): the UI may hear of it later. True for Escape, which its app gets all the same.</summary>
    public event Action<bool, long>? Touched;
    /// <summary>A window of another app came to the front. Shell surfaces such as the taskbar never count.</summary>
    public event Action<nint>? Front;
    /// <summary>The hooks failed to start, or came back. Null means they work.</summary>
    public event Action<string?>? Health;

    /// <summary>Null when both hooks work, else what to tell the owner.</summary>
    public string? Problem { get; private set; }

    public const uint RightAlt = 0xA5;

    /// <summary>Input sent from inside a hook callback re-enters the hooks, so it goes out a moment later from a worker thread.</summary>
    private static void Later(Action send) => ThreadPool.UnsafeQueueUserWorkItem(_ =>
    {
        try { send(); } catch (Exception e) { Native.Log("hook input", e); }
    }, null);

    public Hooks(Dispatcher ui, string hotkey, string dictateKey)
    {
        this.ui = ui;
        SetKey(hotkey, dictateKey);
        thread = new Thread(Loop) { IsBackground = true, Name = "Onyx hooks", Priority = ThreadPriority.Highest };
        thread.Start();
    }

    /// <summary>New keys. A talk in progress is dropped, so the old key's release cannot be missed forever.</summary>
    /// <param name="dictateKey">Empty: none.</param>
    public void SetKey(string hotkey, string dictateKey)
    {
        talk = Desktop.Talk(hotkey);
        dictate = Desktop.TalkKeys.FirstOrDefault(k => k.Id == dictateKey && k.Id != hotkey);
        var id = threadId;
        // The hook thread owns 'holding'. Ask it to reset; before it runs, nothing is held anyway.
        if (id != 0) PostThreadMessageW(id, WM_RESET, 0, 0);
    }

    private const uint WM_RESET = 0x8000 + 3;

    private void Loop()
    {
        // Makes sure this thread has a message queue before anyone posts to it.
        PeekMessageW(out _, 0, 0, 0, PM_NOREMOVE);
        threadId = GetCurrentThreadId();
        keyProc = OnKey; mouseProc = OnMouse; frontProc = OnFront;
        // The first call compiles it, which takes longer than Windows may wait for a hook.
        _ = Letter(0x41, 0x1E, 0);
        Install();
        foreground = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, frontProc, 0, 0, WINEVENT_OUTOFCONTEXT);
        timer = SetTimer(0, 0, 100, 0);
        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            if (msg.hwnd == 0)
            {
                switch (msg.message)
                {
                    case WM_TIMER when (nuint)msg.wParam == timer: Tick(); continue;
                    case WM_RESET:
                        if (holding) { holding = false; Tell(false, false); }
                        continue;
                }
            }
            TranslateMessage(ref msg); DispatchMessageW(ref msg);
        }
        if (timer != 0) KillTimer(0, timer);
        Uninstall();
        if (foreground != 0) UnhookWinEvent(foreground);
    }

    private void Install()
    {
        var module = GetModuleHandleW(null);
        keyboard = SetWindowsHookExW(WH_KEYBOARD_LL, keyProc!, module, 0);
        var keyError = keyboard == 0 ? Marshal.GetLastWin32Error() : 0;
        mouse = SetWindowsHookExW(WH_MOUSE_LL, mouseProc!, module, 0);
        var mouseError = mouse == 0 ? Marshal.GetLastWin32Error() : 0;
        string? problem = null;
        if (keyboard == 0) problem = $"The talk key does not work: Windows refused the keyboard hook (error {keyError}). Quit Onyx and open it again.";
        else if (mouse == 0) problem = $"Clicks do not stop requests: Windows refused the mouse hook (error {mouseError}). Quit Onyx and open it again.";
        if (problem is not null) AppLog.Info("hooks", problem);
        Hands.Owner.Heard = (uint)Environment.TickCount;
        Hands.Owner.Working = problem is null;
        if (problem != Problem)
        {
            Problem = problem;
            Post(() => Health?.Invoke(problem));
        }
    }

    private void Uninstall()
    {
        if (keyboard != 0) { UnhookWindowsHookEx(keyboard); keyboard = 0; }
        if (mouse != 0) { UnhookWindowsHookEx(mouse); mouse = 0; }
    }

    private void Post(Action a) => ui.BeginInvoke(a, DispatcherPriority.Input);

    private void Tell(bool down, bool only)
    {
        var words = dictating;
        Post(() => (words ? Dictate : Talk)?.Invoke(down, only));
    }

    private static bool IsModifier(uint vk) => vk is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C or 0x14;

    private static bool Down(uint vk) => (GetAsyncKeyState((int)vk) & 0x8000) != 0;

    /// <summary>Every 100 ms on the hook thread.</summary>
    private void Tick()
    {
        var now = Environment.TickCount64;
        var key = held;
        void Ended(string how) { holding = false; AppLog.Info("hooks", how); Tell(false, alone); }
        // A lost key-up would leave the microphone on. A key that the hook keeps from Windows shows as down only when Windows skipped the hook.
        var isDown = holding && Down(key.Vk);
        seen |= isDown;
        if (holding && Desktop.LostKeyUp(seen, isDown, now - downAt, now - lastDown, key.Swallow)) Ended("the talk key was up without a key-up event");
        // Windows silently removes a low-level hook that answered too slowly. Input that the hooks never saw gives that away.
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return;
        var missed = Hands.Missed(info.dwTime, Hands.Owner.Heard);
        var rests = Hands.Owner.Unheard(now, missed, Hands.Missed((uint)Environment.TickCount, info.dwTime));
        // Not under a held talk key: its key-up could fall in between.
        if ((rests && !holding) || ((missed > 5000 || keyboard == 0 || mouse == 0) && now - lastReinstall > 30_000))
        {
            // Over an administrator's window the hooks hear nothing, so this can come after every pause there.
            if (now - lastReinstall > 30_000) AppLog.Info("hooks", $"reinstalling the hooks (input {missed} ms after the last hook call)");
            lastReinstall = now;
            Uninstall();
            Install();
            Hands.Owner.Doubt();
            // Its key-up may have come while no hook heard it, and Windows cannot tell. A key that is still held repeats and begins a new talk.
            if (holding && key.Swallow) Ended("the talk key was held while the hooks were gone");
        }
    }

    /// <summary>What the key types with the layout of the window in front. Nothing for a shortcut.</summary>
    // shortcut: a letter that takes two keys (a dead key, an input method) comes as its parts or not at all; ask the box when that matters.
    private static string Letter(uint vk, uint scan, nint front)
    {
        var state = new byte[256];
        foreach (var held in new uint[] { 0x10, 0x11, 0x12 }) if (Down(held)) state[held] = 0x80;
        // Ctrl and Alt together are AltGr, which types.
        if (state[0x11] != state[0x12] || Down(0x5B) || Down(0x5C)) return "";
        if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
        var text = new System.Text.StringBuilder(8);
        // 4: the layout forgets nothing, so a dead key of the owner still works.
        var n = ToUnicodeEx(vk, scan, state, text, text.Capacity, 4, GetKeyboardLayout(GetWindowThreadProcessId(front, out _)));
        return n > 0 && !text.ToString(0, n).Any(char.IsControl) ? text.ToString(0, n) : "";
    }

    private nint OnKey(int code, nint wParam, nint lParam)
    {
        Hands.Owner.Heard = (uint)Environment.TickCount;
        if (code < 0) return CallNextHookEx(keyboard, code, wParam, lParam);
        var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        var msg = (int)wParam;
        var down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        var up = msg is WM_KEYUP or WM_SYSKEYUP;
        // Onyx's own typing is not the owner. Keys other programs inject (PowerToys, AutoHotkey remaps) are.
        if (k.dwExtraInfo == Input.Tag) return CallNextHookEx(keyboard, code, wParam, lParam);
        var key = holding ? held : dictate is { } d && k.vkCode == d.Vk ? d : talk;
        if (k.vkCode == key.Vk)
        {
            if (down)
            {
                var now = Environment.TickCount64;
                if (!holding || Desktop.FreshPress(holding, lastDown, now))
                {
                    // A down long after the last one while "held" means the key-up was lost: end that talk first.
                    if (holding) Tell(false, false);
                    held = key; dictating = key.Id == dictate?.Id;
                    holding = true; alone = true; downAt = now; seen = false;
                    // The Copilot key holds Win and Shift. A blank key now keeps their release from opening Start.
                    if (key.Id == "copilot") Later(Input.Blank);
                    Tell(true, true);
                }
                lastDown = now;
            }
            else if (up && holding)
            {
                holding = false;
                Tell(false, alone);
                // Releasing right Alt alone opens the menu bar in many apps. Keep this release from apps and send it again
                // after a blank key, from the hook thread's loop, never inside this callback.
                if (key.Vk == RightAlt) { Later(Input.ReleaseRightAlt); return 1; }
            }
            // Caps Lock, F13 to F24 and the Copilot key never reach apps.
            if (key.Swallow) return 1;
            Hands.Owner.Talking(k.vkCode, down);
            return CallNextHookEx(keyboard, code, wParam, lParam);
        }
        var front = GetForegroundWindow();
        // Typing in Onyx's own box or settings is not a takeover.
        var own = Pid(front) == Environment.ProcessId;
        var at = Environment.TickCount64;
        var enter = k.vkCode == 0x0D;
        var keep = (down || up) && Hands.Owner.Key(at, k.vkCode, down, own ? 0 : front, enter && down && App.Front.IsShell(front), own || !down || enter ? "" : Letter(k.vkCode, k.scanCode, front));
        if (down)
        {
            if (holding)
            {
                // Ctrl+C while holding right Ctrl is a shortcut, not talk.
                if (alone) { alone = false; Post(() => TalkJoined?.Invoke()); }
                Input.OwnerTouched();
            }
            else if (!IsModifier(k.vkCode) && !own)
            {
                Input.OwnerTouched();
                var escape = k.vkCode == 0x1B;
                Post(() => Touched?.Invoke(escape, at));
            }
        }
        // The Enter that would send Onyx's half-checked text.
        if (keep) return 1;
        return CallNextHookEx(keyboard, code, wParam, lParam);
    }

    private nint OnMouse(int code, nint wParam, nint lParam)
    {
        Hands.Owner.Heard = (uint)Environment.TickCount;
        // Moves come here by the hundred and mean nothing: a hand may rest on the mouse.
        if (code >= 0 && (int)wParam != WM_MOUSEMOVE)
        {
            var m = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var at = Environment.TickCount64;
            if (m.dwExtraInfo == Input.Tag) { }
            else if ((int)wParam is WM_MOUSEWHEEL or WM_MOUSEHWHEEL) Hands.Owner.Wheel(at);
            // Each up is one more than its down.
            else if (Virtual((int)wParam - 1) is { } released) Hands.Owner.Button(at, released, false);
            else if (Virtual((int)wParam) is { } button)
            {
                // A click on Onyx's own windows (the settings, the typed box, the Yes button) is not a takeover,
                // and neither is one on the taskbar or the tray.
                var hit = GetAncestor(WindowFromPoint(m.pt), GA_ROOT);
                bool own = Pid(hit) == Environment.ProcessId, shell = !own && App.Front.IsShell(hit);
                var app = !own && !shell;
                Hands.Owner.Button(at, button, true, app, shell, app ? App.Front.Opener(hit) : 0);
                if (!own && !shell)
                {
                    Input.OwnerTouched();
                    Post(() => Touched?.Invoke(false, at));
                }
            }
        }
        return CallNextHookEx(mouse, code, wParam, lParam);
    }

    /// <summary>The virtual key of the button that this message presses. Null for any other message.</summary>
    private static uint? Virtual(int message) => message switch { WM_LBUTTONDOWN => 1, WM_RBUTTONDOWN => 2, WM_MBUTTONDOWN => 4, WM_XBUTTONDOWN => 5, _ => null };

    private void OnFront(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == 0 || Pid(hwnd) == Environment.ProcessId || App.Front.IsShell(hwnd)) return;
        Hands.Owner.Fronted(Environment.TickCount64, hwnd);
        Post(() => Front?.Invoke(hwnd));
    }

    public void Dispose()
    {
        var id = threadId;
        if (id != 0) PostThreadMessageW(id, WM_QUIT, 0, 0);
    }
}
