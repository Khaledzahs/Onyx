using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

internal static class Program
{
    private const string MutexName = "Local\\Onyx.Windows.SingleInstance";
    private const string ShowName = "Local\\Onyx.Windows.ShowSettings";
    private static Main? running;

    [STAThread]
    public static int Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Log("crash", ex);
            // The process ends now. Without this the tray keeps a dead icon until the mouse passes over it.
            running?.RemoveTray();
        };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log("task", e.Exception); e.SetObserved(); };

        using var mutex = new Mutex(true, MutexName, out var first);
        if (!first && Shown(mutex, ShowName, TimeSpan.FromSeconds(10))) return 0;
        AppLog.Info("start", $"Onyx {typeof(Program).Assembly.GetName().Version} on {Environment.OSVersion.VersionString}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        ClaudeSession.Diagnostics = text => AppLog.Info("claude", text);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Hardware.Allow();
        var main = running = new Main(app.Dispatcher);
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log("ui", e.Exception);
            e.Handled = true;
            main.Oops();
        };
        app.Startup += (_, _) => main.Start();
        // Without this line in the log, an Onyx that is gone was ended from outside.
        var leave = Listen(signal, () => app.Dispatcher.BeginInvoke(main.OpenDeck));
        app.Exit += (_, _) => { leave(); AppLog.Info("quit", "by the owner or Windows"); main.Dispose(); };
        return app.Run();
    }

    /// <summary>
    /// Onyx runs already. Started again, it opens the console of the running one (true). This process was just started by the owner, so it may hand the right
    /// to come to the front over to the running one. One that ends already no longer listens: this waits until it is gone, and starts (false).
    /// </summary>
    internal static bool Shown(Mutex mutex, string name, TimeSpan patience)
    {
        try
        {
            for (var waits = Stopwatch.StartNew(); waits.Elapsed < patience;)
            {
                if (EventWaitHandle.TryOpenExisting(name, out var show))
                {
                    using (show) { AllowSetForegroundWindow(ASFW_ANY); show.Set(); }
                    return true;
                }
                if (mutex.WaitOne(100)) return false;
            }
            AppLog.Info("second start", "the other one neither shows itself nor ends");
        }
        // It ended without giving it back, as every Onyx does.
        catch (AbandonedMutexException) { return false; }
        catch (Exception e) { Log("second start", e); }
        return true;
    }

    /// <summary>Waits for another start, on a thread of its own. What it returns ends that, and from then on another start finds nobody to show.</summary>
    internal static Action Listen(EventWaitHandle signal, Action shows)
    {
        var leaves = false;
        var waiter = new Thread(() =>
        {
            while (signal.WaitOne() && !Volatile.Read(ref leaves)) shows();
        }) { IsBackground = true, Name = "Onyx second start" };
        waiter.Start();
        // Windows forgets the name only when nobody waits on it any more.
        return () => { Volatile.Write(ref leaves, true); signal.Set(); waiter.Join(1000); signal.Dispose(); };
    }
}

/// <summary>
/// Wires the parts together on the UI thread. Hands-free, hearing and the voice each live in their own file and hook in through the
/// partial methods below; one that is not written yet costs nothing.
/// </summary>
internal sealed partial class Main(Dispatcher ui) : IDisposable
{
    private const int TypeHotkey = 1;
    private const int WTS_CONSOLE_CONNECT = 0x1, WTS_REMOTE_CONNECT = 0x3, WTS_SESSION_UNLOCK = 0x8, PBT_APMRESUMESUSPEND = 0x7, PBT_APMRESUMEAUTOMATIC = 0x12;
    public Settings Settings { get; } = Settings.Load();
    public Engine Engine { get; private set; } = null!;
    private Overlay? overlay;
    private Easel? easel;
    private AskBox? ask;
    private Tray? tray;
    private Hooks? hooks;
    private Speech speech = null!;
    private HwndSource? messages;
    private Desktop.Combo? typeCombo;
    private string? typeComboTaken;

    // The talk key: the microphone starts at once, the pill only after the key was held alone for a moment.
    private DispatcherTimer? talkTimer;
    private bool talkShown, micOn, warnedClaude;
    /// <summary>The key that is or was held last is the dictation key.</summary>
    private bool dictating;

    // Called once at the start, after the engine and before the keys work, and once at the end.
    partial void StartOpenMic();
    partial void StopOpenMic();
    /// <summary>Hands-free was switched on or off, or how it listens changed.</summary>
    partial void OpenMicChanged();
    partial void StartHearing();
    partial void StartVoice();
    partial void StopVoice();
    /// <summary>The settings were saved, so words, language or spoken replies may differ.</summary>
    partial void HearingChanged();
    partial void VoiceChanged();

    // What the parts tell each other, on the UI thread only.
    /// <summary>Onyx's own voice is playing, and the last thing it said. The microphones do not listen to it.</summary>
    public (bool Now, string Last) Speaking { get; set; } = (false, "");
    private string? openMicStatus;
    /// <summary>What hands-free does right now ("Listening", "Yes?", "No microphone"). Null: it is closed. The pill and the settings show it.</summary>
    public string? OpenMicStatus { get => openMicStatus; set { if (openMicStatus == value) return; openMicStatus = value; Redraw(); } }

    internal void Redraw()
    {
        // The small sphere comes when the large one of the start has gone to its place.
        overlay?.Show(Engine, hello is null ? OpenMicStatus : null);
        pages?.Refresh();
        deck?.Refresh();
    }

    /// <summary>Open Mic (true) or Push to Talk, from the console, the settings, the tray, a hand sign or "stop listening". It is remembered, and nothing else ever changes it.</summary>
    /// <param name="by">Who switched it, for the log.</param>
    public void SetOpenMic(bool on, string by = "the settings or the tray")
    {
        AppLog.Info("hands-free", $"{(on ? "on" : "off")}, by {by}");
        if (Trail.On) Trail.Note("mode", new { mode = Mode(on), by });
        var other = Settings.OpenMic != on;
        Settings.OpenMic = on;
        Save();
        if (other) Tells(Mode(on));
    }

    /// <summary>The active microphones for the page Audio.</summary>
    public List<MicDevice> MicDevices() => mic.Devices();

    /// <summary>The owner picked a microphone (null: follow the Windows default).</summary>
    public void SetMic(string? id)
    {
        Settings.MicDevice = id;
        mic.DeviceId = id;
        Settings.Save();
    }
    public string? HooksProblem => hooks?.Problem;

    /// <summary>The keys that open the typed box right now. Null: other apps have them all.</summary>
    public Desktop.Combo? TypeCombo => typeCombo;

    /// <summary>What settings say about them.</summary>
    public string TypeComboText => typeCombo is null
        ? "Other apps use all of these keys right now. Right-click the Onyx icon next to the clock and choose Type a request, or pick keys here to try them again."
        : (typeComboTaken is null ? "" : $"Another app uses {typeComboTaken}. ") + $"Press {typeCombo.Name} and write what you want instead of saying it.";

    public void Start()
    {
        // Speech comes first so the warm-up starts at once, with the saved choices.
        Try("speech", () =>
        {
            SpeechSetup.Preferred = Settings.Preferred;
            SpeechSetup.Language = Settings.SpeechLanguage;
            SpeechSetup.WhisperModel = Settings.Speech;
            speech = new Speech();
        });
        speech ??= new Speech();
        Screen.EnableAppAccessibility();
        // The tray comes first: whatever fails after it, the owner can still open settings, read the log or quit.
        Try("tray", () => tray = new Tray(this, () => ui.BeginInvoke(OpenAsk, DispatcherPriority.ApplicationIdle), OpenSettings, () => Application.Current.Shutdown()));
        Try("engine", () =>
        {
            Engine = new Engine(Settings);
            Engine.Changed += Redraw;
            Engine.Remembers(new Memory());
            Engine.Nobody = () => locked || asleep || !ready;
            Engine.Recalls();
            easel = new Easel(Settings);
            Engine.Paint = easel.Make;
            Engine.PaintSoon = easel.Ready;
            Engine.Draws = () => speaker?.Soon();
            Engine.Halted += DropHold;
        });
        if (Engine is null) { UpdateTray(); return; }
        Try("overlay", () =>
        {
            overlay = new Overlay { Elsewhere = () => deck is { InFront: true } };
        });
        Try("hearing", () => StartHearing());
        Try("voice", () => StartVoice());
        Try("open microphone", () => StartOpenMic());
        Try("old recordings", () => _ = Task.Run(OldTests));
        // Only here, where no check comes: they must never read what the owner really got.
        Try("camera", StartSight);
        Try("notifications", () => StartNotices(new WindowsNotices()));
        Try("typed box", () =>
        {
            ask = new AskBox();
            ask.Sent += async (text, app) =>
            {
                // Give the request back to its app before the box goes, so the request never lands on Onyx.
                if (app != 0) await RaiseAsync(app);
                ask.Hide();
                Engine.StepAside();
                Engine.Edited(text);
            };
            ask.Dropped += Engine.Unedited;
            if (overlay is not null) overlay.Change = () => { if (Engine.Edit() is { } words) ask.Open(Engine.LastApp, words); };
        });
        Try("hooks", () =>
        {
            hooks = new Hooks(ui, Settings.Hotkey, Settings.DictateKey);
            hooks.Talk += (down, alone) => { if (down) Press("key"); else LetGo("key", alone); };
            hooks.Dictate += (down, alone) => { if (down) Press("dictation key", true); else LetGo("dictation key", alone); };
            hooks.TalkJoined += TalkJoined;
            hooks.Touched += (escape, _) => Engine.Touched(escape);
            hooks.Front += hwnd => { Engine.LastApp = hwnd; Engine.Woke(hwnd); };
            hooks.Health += _ => { UpdateTray(); pages?.Refresh(); };
            if (Front.Current() is { } f) Engine.LastApp = f.Hwnd;
        });
        Try("messages", () =>
        {
            // A hidden top-level window gets the typed-box hotkey, the session lock and sleep. Message-only windows miss broadcasts.
            var p = new HwndSourceParameters("Onyx messages") { Width = 0, Height = 0, WindowStyle = 0, ExtendedWindowStyle = (int)WS_EX_TOOLWINDOW };
            messages = new HwndSource(p);
            messages.AddHook(OnMessage);
            RegisterTypeHotkey();
            if (!RegisterHotKey(messages.Handle, MissedHotkey, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 'M')) AppLog.Info("hotkey", "Ctrl+Alt+M is taken");
            if (!WTSRegisterSessionNotification(messages.Handle, NOTIFY_FOR_THIS_SESSION)) AppLog.Info("session", "lock notifications are off");
        });
        UpdateTray();
        _ = Engine.StartAsync();
        ui.BeginInvoke(() => { if (Settings.Welcomed) Open(); else OpenWelcome(); Ready(); }, DispatcherPriority.ApplicationIdle);
    }

    private static void Try(string part, Action a)
    {
        try { a(); }
        catch (Exception e) { Log("start " + part, e); }
    }

    /// <summary>An unexpected failure on the UI thread. It is logged; the owner sees a short line, and Onyx keeps running.</summary>
    public void Oops()
    {
        try { Engine?.Finish("Something went wrong. Try again.", failed: true); } catch (Exception e) { Log("oops", e); }
    }

    /// <summary>Tries the saved combo, then the others, so a combo another app holds never leaves the box without a key.</summary>
    private void RegisterTypeHotkey()
    {
        if (messages is null) return;
        UnregisterHotKey(messages.Handle, TypeHotkey);
        typeCombo = null; typeComboTaken = null;
        foreach (var c in Desktop.TypeComboOrder(Settings.TypeHotkey))
        {
            if (RegisterHotKey(messages.Handle, TypeHotkey, c.Mods | MOD_NOREPEAT, c.Vk)) { typeCombo = c; break; }
            AppLog.Info("hotkey", $"{c.Name} is taken (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
        }
        var wanted = Desktop.TypeCombo(Settings.TypeHotkey);
        if (typeCombo is not null && typeCombo != wanted) typeComboTaken = wanted.Name;
        UpdateTray();
    }

    private void UpdateTray() => tray?.SetText(typeCombo?.Name, hooks?.Problem);

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_HOTKEY when wParam == TypeHotkey: OpenAsk(); handled = true; break;
            case WM_HOTKEY when wParam == MissedHotkey: MarkMissed(); handled = true; break;
            // Locked, switched user or asleep: nobody watches the screen, so everything stops.
            case WM_WTSSESSION_CHANGE when (int)wParam is WTS_SESSION_LOCK or WTS_CONSOLE_DISCONNECT or WTS_REMOTE_DISCONNECT:
                locked = true; Engine?.Stop(); Attend();
                break;
            case WM_POWERBROADCAST when (int)wParam == PBT_APMSUSPEND:
                asleep = true; Engine?.Stop(); Attend();
                break;
            case WM_WTSSESSION_CHANGE when (int)wParam is WTS_SESSION_UNLOCK or WTS_CONSOLE_CONNECT or WTS_REMOTE_CONNECT:
                locked = false; Attend();
                break;
            case WM_POWERBROADCAST when (int)wParam is PBT_APMRESUMEAUTOMATIC or PBT_APMRESUMESUSPEND:
                asleep = false; Attend();
                break;
        }
        if (msg is WM_WTSSESSION_CHANGE or WM_POWERBROADCAST) Watch();
        return 0;
    }

    /// <summary>Opens the typed box for the app that was in front.</summary>
    public void OpenAsk()
    {
        if (ask is null || Engine is null) return;
        Engine.Rouse();
        if (ask.IsVisible) { ask.Open(Engine.LastApp); return; }
        var front = GetForegroundWindow();
        var app = front != 0 && Pid(front) != Environment.ProcessId && !Front.IsShell(front) ? front : Engine.LastApp;
        ask.Open(app);
    }

    public void OpenSettings() => OpenPage("Settings");

    /// <summary>Saves the settings and applies them: the talk key, the typed-box hotkey, the tray text.</summary>
    public void Save()
    {
        Settings.Save();
        hooks?.SetKey(Settings.Hotkey, Settings.DictateKey);
        if (typeCombo?.Id != Settings.TypeHotkey || typeComboTaken is not null) RegisterTypeHotkey();
        OpenMicChanged(); HearingChanged(); VoiceChanged();
        UpdateTray();
        pages?.Refresh();
        deck?.Refresh();
    }

    public void OpenLogs()
    {
        try
        {
            Directory.CreateDirectory(AppLog.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { AppLog.Folder }, UseShellExecute = false });
        }
        catch (Exception e) { Log("open logs", e); }
    }

    // ---- the talk key and the dictation key --------------------------------------------------------------------------

    /// <summary>Why nothing of this hold is taken, though it is no tap: the owner was told already. Null: it is taken.</summary>
    private string? unheard;

    /// <summary>Holds that are over and not read yet.</summary>
    private int taking;

    private void TalkDown(bool dictate)
    {
        unheard = null;
        if (taking > 0) Engine.HoldAgain();
        Hush("the talk key");
        CancelTalk();
        dictating = dictate;
        // Two would use the keyboard at once, so it counts as the owner typing. Before the recording, which a stop ends.
        // It may still be a shortcut: only once it is dictation does a request that is thinking stop too.
        if (dictate) Engine.Touched(false);
        // Recording starts now so no word is lost. Nothing shows yet: this may be right Ctrl+C.
        micOn = !Settings.Muted && SpeechSetup.Status.Ready && mic.Begin(hands?.Lead ?? Mic.PreRollMs / 1000.0);
        if (micOn) hands?.Hold(dictate);
        talkTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(Desktop.TalkShowMs), DispatcherPriority.Input, (_, _) => ShowTalk(), ui);
        talkTimer.Start();
    }

    /// <summary>The key was held alone long enough: this is talk.</summary>
    private void ShowTalk()
    {
        talkTimer?.Stop(); talkTimer = null;
        if (!SpeechSetup.Status.Ready)
        {
            unheard = "not ready";
            // The talk key never starts a download. Setup happens in the console.
            Engine.Finish(SpeechSetup.Status.Error ?? "Speech is not set up yet. Open Onyx to set up Parakeet.", true, failed: true);
            if (Settings.Welcomed) OpenSettings(); else OpenWelcome();
            return;
        }
        if (!micOn)
        {
            unheard = Settings.Muted ? "muted" : "no microphone";
            Engine.Finish(Settings.Muted ? "The microphone is muted. Unmute it first." : mic.Fault ?? "No microphone. Check Windows Settings, Privacy, Microphone, and let desktop apps use it.", true, failed: true);
            return;
        }
        if (dictating)
        {
            talkShown = true;
            Engine.BeginDictation();
            return;
        }
        // Once, say plainly that Claude Code is missing or signed out, instead of failing after the words.
        if (!warnedClaude && !Engine.ClaudeReady && !Engine.Claude.StartsWith("Checking", StringComparison.Ordinal))
        {
            warnedClaude = true; unheard = "not ready";
            CancelTalk();
            Engine.Finish(Engine.Claude, true, failed: true);
            return;
        }
        talkShown = true;
        Engine.BeginListening();
    }

    /// <summary>Another key joined the talk key: a shortcut. Before the pill shows, drop it without a trace.</summary>
    private void TalkJoined()
    {
        // Ctrl+V with the talk key: the owner's hand, which the hooks do not report as a touch.
        Engine.Touched(false);
        if (talkShown) return;
        CancelTalk();
    }

    /// <summary>A stop drops the hold and the words in it.</summary>
    private void DropHold() { CancelTalk(); mic.Abort(); }

    private void CancelTalk()
    {
        talkTimer?.Stop(); talkTimer = null;
        if (!talkShown && micOn) mic.Abort(only: true);
        micOn = false;
        hands?.Release();
    }

    private async Task TalkUp(bool alone)
    {
        talkTimer?.Stop(); talkTimer = null;
        var (dictate, hold) = (dictating, $"K{holds}");
        if (!talkShown)
        {
            // A tap or a shortcut: nothing showed, so nothing to undo.
            CancelTalk();
            if (alone && !dictate && !Settings.OpenMic && unheard is null) hands?.Hint("That was only a tap.", "Hold it while you speak.");
            if (Trail.On) Trail.Note("dropped", new { id = hold, reason = unheard ?? (alone ? "tap" : "shortcut") });
            return;
        }
        talkShown = false; micOn = false;
        // Said before it was read, and gone with it. It is told, or nobody could say what became of the hold.
        void Gone() { if (Trail.On) Trail.Note("dropped", new { id = hold, reason = "stopped" }); }
        // A stop already ended the listening and dropped the microphone.
        if (!mic.Taking) { Gone(); return; }
        // Right Ctrl with another key is a shortcut, not talk.
        if (!alone) { mic.Abort(); hands?.Release(); Engine.EndListening(null); if (Trail.On) Trail.Note("dropped", new { id = hold, reason = "shortcut" }); return; }
        // Read before any await: a Stop during the mic wait must also drop these words.
        var generation = Engine.Generation;
        var released = Stopwatch.StartNew();
        // They stopped talking before the key came up and all of it is read: nothing more can come, so nothing is waited for or read again.
        if (!dictate && hands?.Ready is { } ready)
        {
            var at = hands.Release();
            hands.Understood();
            if (Trail.On) Trail.Note("accepted", new { id = hold, words = ready.Text, by = "talk key" });
            Engine.Heard(ready.Text, released.Elapsed.TotalMilliseconds, 0, heard: ready.Other, times: at?.Invoke(ready.Text));
            mic.Abort();
            return;
        }
        // The key is down again: that is the next request, and what it shows and holds back is not touched for this one.
        bool Next() => mic.Taking;
        void End(string reason, string? say)
        {
            if (Trail.On) Trail.Note("dropped", new { id = hold, reason, why = say });
            if (!Next()) Engine.EndListening(say);
        }
        taking++;
        try
        {
            var take = await mic.End();
            // Only now: the end of the last word is not a request of its own for hands-free.
            var times = Next() ? null : hands?.Release();
            if (take is not { } got) { Gone(); if (!Next()) Engine.EndListening(null); return; }
            if (got.Held.TotalSeconds < 0.3) { End("tap", null); return; }
            if (Engine.Generation != generation) { Gone(); return; }
            if (!AudioMath.Speaks(got.Audio, AudioMath.SpeechRate, got.Loudest)) { End("silence", "I did not hear anything. Check the microphone in Windows Settings, Privacy, Microphone."); return; }
            if (!Next()) Engine.Transcribing();
            reads = true; Watchful();
            Task<Reading> Words(float[] sound, CancellationToken token) => speech.Read(sound, Settings.Speech, token, key: true);
            var read = await Own.Read(got.Audio, Words, CancellationToken.None);
            // Stop, the session lock and sleep all go through Engine.Stop: words heard before it must not run after it.
            if (Engine.Generation != generation) { Gone(); return; }
            if (read.Who == Whose.Other) { AppLog.Info("talk key", $"another voice: left alone ({read.NotOwner})"); End("another voice", "That did not sound like you, so I left it alone."); return; }
            if (dictate) { if (Trail.On) Trail.Note("dictated", new { id = hold, words = read.Text }); await Engine.Dictate(read.Text); return; }
            if (read.Text.Length == 0 || (read.Lost && !Engine.Expecting))
            {
                if (Next() || hands is null) End("no words", "I did not catch that. Try again."); else { if (Trail.On) Trail.Note("dropped", new { id = hold, reason = "no words" }); hands.Missed(true); }
                return;
            }
            hands?.Understood();
            if (Trail.On) Trail.Note("accepted", new { id = hold, words = read.Text, by = "talk key" });
            Engine.Heard(read.Text, released.Elapsed.TotalMilliseconds, got.TailMs, heard: read.Other, times: times?.Invoke(read.Text));
            // The next hold is on already, and its owner still talks.
            if (talkShown && Next()) Engine.BeginListening(again: true);
        }
        catch (Exception e)
        {
            Log("transcribe", e);
            if (Engine.Generation != generation) { Gone(); return; }
            End("recognition failed", "I could not turn that into text. Try again" + (typeCombo is null ? "." : $", or press {typeCombo.Name} and type it."));
        }
        finally { if (--taking == 0) { reads = false; Engine.HoldsRead(); } Watchful(); }
    }

    public void RemoveTray()
    {
        try { tray?.Dispose(); tray = null; } catch (Exception) { }
    }

    public void Dispose()
    {
        SpeechSetup.Cancel();
        Try("stop open microphone", () => StopOpenMic());
        Try("stop voice", () => StopVoice());
        Try("stop camera", () => { Sight?.Dispose(); Drop(); });
        Screen.RestoreAppAccessibility();
        Try("stop engine", () => Engine?.Shutdown());
        Try("stop painter", () => easel?.Dispose());
        hooks?.Dispose();
        speech?.Dispose();
        if (messages is not null)
        {
            UnregisterHotKey(messages.Handle, TypeHotkey);
            WTSUnRegisterSessionNotification(messages.Handle);
            messages.Dispose();
        }
        RemoveTray();
    }
}
