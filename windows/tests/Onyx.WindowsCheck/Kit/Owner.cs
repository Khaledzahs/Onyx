using System.Windows.Threading;
using Onyx.App;

namespace Onyx.WindowsCheck;

/// <summary>One key of the owner, and the window and box it landed in. Window null: <see cref="IDesk.NoEnter"/> swallowed it. At is on <see cref="Environment.TickCount64"/>.</summary>
internal sealed record Landed(string Key, FakeWindow? Window, string Box, long At);

/// <summary>
/// The owner at the scripted PC. Their keys go to whatever window is in front at that moment, also when Onyx put it there.
/// What they do reaches <see cref="IDesk.IdleMs"/> and <see cref="IDesk.Since"/> as the real hook reports it: a modifier alone is no
/// key, and moves of the mouse are nothing.
/// </summary>
internal sealed class Owner(FakeDesk desk)
{
    private readonly object gate = new();
    private readonly List<(long At, His What, string Letter)> hook = new();
    private readonly List<Landed> landed = new();
    private readonly List<(string To, string Text)> sent = new();
    private readonly Random dice = new(1);

    /// <summary>How long one second of the owner takes here, in milliseconds. A <see cref="Rig"/> sets it to its pause, which is one second on a real PC.</summary>
    public int Second { get; set; } = 1000;
    /// <summary>The window they chose last. Another one in front is a borrow.</summary>
    public FakeWindow Window { get; private set; } = desk.Now;
    /// <summary>Every key they pressed and where it went.</summary>
    public IReadOnlyList<Landed> Landed { get { lock (gate) return landed.ToList(); } }
    /// <summary>What their own Enter or click sent.</summary>
    public IReadOnlyList<(string To, string Text)> Sent { get { lock (gate) return sent.ToList(); } }
    /// <summary>The hook died: it reports nothing any more.</summary>
    public bool Deaf { get; set; }
    /// <summary>Windows did not wait for the hook, so an Enter that it held back arrives all the same.</summary>
    public bool Missed { get; set; }
    /// <summary>They hold a modifier key down.</summary>
    public bool Held { get; private set; }
    /// <summary>A key or a click, off the UI thread. True: Escape.</summary>
    public event Action<bool>? Touched;

    // ---- what the hook reports ----
    public long IdleMs { get { lock (gate) { Asked++; return hook.Count == 0 ? int.MaxValue : Environment.TickCount64 - hook[^1].At; } } }
    /// <summary>How often Onyx asked whether their hands rest.</summary>
    public int Asked { get; private set; }

    /// <summary>The window they went to last and how many times they chose one, as Hands.Chosen tells it.</summary>
    public (long Count, nint Window) Chosen { get { lock (gate) return chose; } }
    private (long Count, nint Window) chose, before;
    private bool guessed;
    /// <summary>A window came to the front by itself. Up to a second after a click the hook takes that for their choice, until <see cref="Opened"/>.</summary>
    public void Fronted(nint window)
    {
        lock (gate)
        {
            if (Deaf || hook.LastOrDefault(h => (h.What & His.Click) != 0) is not { At: > 0 } click || Environment.TickCount64 - click.At > Second) return;
            hook.Add((Environment.TickCount64, His.Switch, ""));
            (before, chose, guessed) = (chose, (chose.Count + 1, window), true);
        }
    }
    /// <summary>A step of Onyx brought it.</summary>
    public void Opened(nint window) { lock (gate) if (guessed && chose.Window == window) (chose, guessed) = (before, false); }
    public (His What, string Letters) Since(long tick)
    {
        lock (gate)
        {
            var now = hook.Where(h => h.At >= tick).ToList();
            return (now.Aggregate(His.None, (all, h) => all | h.What), string.Concat(now.Select(h => h.Letter)));
        }
    }

    /// <summary>The hook hears it, then the app gets it.</summary>
    private void Use(His what, string letter, Action land)
    {
        lock (gate) if (!Deaf) hook.Add((Environment.TickCount64, what, letter));
        land();
    }

    private void Tell(bool escape) { if (!Deaf) Touched?.Invoke(escape); }

    // ---- keys ----
    /// <param name="key">One letter, or a name such as "return" and "escape".</param>
    public void Press(string key)
    {
        var (letter, enter) = (key.Length == 1 ? key : "", key == "return");
        desk.Change(() => Use(enter ? His.Key | His.Enter : His.Key, enter ? "\n" : letter, () =>
        {
            var w = desk.Now;
            var swallowed = enter && desk.Swallows && !Missed;
            lock (gate) landed.Add(swallowed ? new(key, null, "", Environment.TickCount64) : new(key, w, w.Focus?.Label ?? "", Environment.TickCount64));
            if (swallowed) return;
            if (letter != "" && w.Title.Contains("Google Sheets", StringComparison.Ordinal)) w.Cells ??= w.Typed;
            if (enter && w.Sends) Send(w); else if (enter || letter != "") w.Typed += enter ? "\n" : letter;
        }));
        Tell(key == "escape");
    }

    private void Send(FakeWindow w) { if (w.Send() is { } m && m.Text.Trim().Length > 0) lock (gate) sent.Add(m); }

    /// <summary>Eight keys a second. A line break is Enter.</summary>
    public async Task Type(string text, CancellationToken token = default)
    {
        foreach (var c in text)
        {
            Press(c == '\n' ? "return" : c.ToString());
            await Task.Delay(Math.Max(1, Second / 8), token);
        }
    }

    /// <summary>As people chat: bursts of one to four seconds with pauses of one to two seconds.</summary>
    public async Task Write(string text, CancellationToken token = default)
    {
        for (var n = 0; n < text.Length;)
        {
            var until = Environment.TickCount64 + dice.Next(Second, 4 * Second);
            do await Type(text[n..++n], token); while (n < text.Length && Environment.TickCount64 < until);
            if (n < text.Length) await Task.Delay(dice.Next(Second, 2 * Second), token);
        }
    }

    /// <summary>Holds a modifier key, such as Shift. Onyx's input waits until it is up.</summary>
    public async Task Hold(int ms) { Held = true; try { await Task.Delay(ms); } finally { Held = false; } }

    // ---- mouse ----
    /// <summary>Clicks into a window, on one of its controls when that is named.</summary>
    public void Click(FakeWindow window, string? label = null) => Choose(window, His.Click, () =>
    {
        if (label is null) return;
        FakeDesk.Hit(window, window.Shows.First(t => t.Label == label));
        if (label == "Send") Send(window);
    });

    /// <summary>Alt+Tab.</summary>
    public void Switch(FakeWindow window) => Choose(window, His.Key, () => { });

    private void Choose(FakeWindow window, His what, Action then)
    {
        desk.Change(() => Use(desk.Now == window ? what : what | His.Switch, "", () =>
        {
            lock (gate) if (!Deaf) (chose, guessed) = ((chose.Count + 1, window.Id), false);
            desk.Now = Window = window; then();
        }));
        Tell(false);
    }

    public void Wheel() => Use(His.Wheel, "", () => { });

    /// <summary>A hand that rests on the mouse and moves it a little.</summary>
    public async Task Rest(int ms)
    {
        for (var until = Environment.TickCount64 + ms; Environment.TickCount64 < until; await Task.Delay(10)) desk.Pointer = new(dice.Next(1200), dice.Next(900));
    }

    // ---- in the middle of a borrow ----
    /// <summary>What they do 200 ms after Onyx puts another window in front of theirs. Runs once; it can set the next one.</summary>
    public Func<Task>? InBorrow { get; set; }
    /// <summary>The last <see cref="InBorrow"/>. Await it, or what it throws is lost.</summary>
    public Task Busy { get; private set; } = Task.CompletedTask;

    /// <summary>Onyx brought this window to the front.</summary>
    public void Saw(FakeWindow front)
    {
        if (front == Window || InBorrow is not { } act) return;
        InBorrow = null;
        Busy = Task.Run(async () => { await Task.Delay(Second / 5); await act(); });
    }

    // ---- Onyx's input waits for a held modifier, as Input.cs does ----
    /// <summary>Not while a job's pass is over: that input goes nowhere.</summary>
    private bool Waits(Pass? pass) => Held && pass is not { Live: false };
    private int Count { get { lock (gate) return hook.Count; } }

    public void LetGo(Pass? pass)
    {
        if (!Waits(pass)) return;
        var (since, ui) = (Count, Dispatcher.FromThread(Thread.CurrentThread));
        while (Waits(pass))
        {
            if (Count != since) throw new TookOver();
            if (ui is null) { Thread.Sleep(5); continue; }
            // The other jobs go on meanwhile.
            var frame = new DispatcherFrame();
            _ = Task.Delay(5).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
        }
        if (Count != since) throw new TookOver();
    }

    public async Task LetGo(CancellationToken token, Pass? pass = null)
    {
        if (!Waits(pass)) return;
        var since = Count;
        for (; Waits(pass); await Task.Delay(5, token)) if (Count != since) throw new TookOver();
        if (Count != since) throw new TookOver();
    }
}
