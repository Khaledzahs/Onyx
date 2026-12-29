using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>The rest of the mouse of the scripted PC. A press shows in <see cref="Did"/> as "down 200,115" and "up 200,155", its moves only in <see cref="Path"/>.</summary>
internal sealed partial class FakeDesk
{
    private readonly List<PointD> path = new();
    /// <summary>Every place the pointer went while the button was down.</summary>
    public IReadOnlyList<PointD> Path { get { lock (gate) return path.ToList(); } }
    public bool Held { get; private set; }
    /// <summary>Runs before each move with the number of moves so far, off the engine's thread. It can throw as Windows does.</summary>
    public Action<int>? OnMove { get; set; }
    /// <summary>What is on the clipboard. Setting it is the owner copying something.</summary>
    public string Clipboard { get => clipboard; set => (clipboard, lent) = (value, null); }
    private string clipboard = "";
    private string? lent;
    private nint lentTo;
    private long? taken;
    /// <summary>How long an app takes to read the clipboard after ctrl+v, in milliseconds.</summary>
    public int PasteMs { get; set; }

    private static string Name(PointD at) => $"{at.X:0},{at.Y:0}";

    /// <summary>Runs once, during the next look that a step takes right before it acts: <see cref="Free"/>, <see cref="Layout"/> or <see cref="OpenWindows"/>.</summary>
    public Func<Task>? Meanwhile { get; set; }
    private Task Look() { var run = Meanwhile; Meanwhile = null; return run?.Invoke() ?? Task.CompletedTask; }

    public async Task Free(CancellationToken token) { await Look(); await Hands.LetGo(token); }
    public double Slop => 4;
    public (int Ms, double Far) Twice => (500, 4);

    public void Tap(PointD at, Tap with, Pass? pass = null) => Send($"{string.Join("", with.Keys.Select(k => k + "+"))}{with.Button} x{with.Count} {Read(() => Hit(Now, at))?.Target.Label ?? Name(at)}", () => Pointer = at, pass);

    public void Move(PointD at)
    {
        if (!Held) { Do("move " + Name(at), () => Pointer = at); return; }
        OnMove?.Invoke(path.Count);
        lock (gate) { Pointer = at; path.Add(at); }
    }

    public void Down(PointD at, int rest, CancellationToken token, Pass? pass = null)
    {
        lock (gate) { Allow("down " + Name(at), pass); Do("down " + Name(at), () => { Held = true; Pointer = at; path.Add(at); }, pass); }
    }

    public void Up(PointD? back = null)
    {
        if (!Held) return;
        var at = back ?? Pointer;
        Do("up " + Name(at), () => { Held = false; Pointer = at; });
    }

    public Task Sideways(int lines, RectD window, CancellationToken token, Pass? pass = null) { Send($"sideways {lines}", null, pass); return Task.CompletedTask; }

    /// <summary>How often a scroll took the pointer into its window.</summary>
    public int Pulled { get; private set; }
    public (PointD Home, PointD At)? Into(RectD window, Pass? pass = null)
    {
        lock (gate)
        {
            if (window.Contains(Pointer)) return null;
            Allow("into the window", pass);
            var home = Pointer;
            Pulled++; Pointer = new(window.X + window.Width / 2, window.Y + window.Height / 2);
            return (home, Pointer);
        }
    }
    public void Home(PointD home, PointD at) { if (Pointer == at) Pointer = home; }

    /// <summary>A window of Onyx itself lies over everything.</summary>
    public bool Pill { get; set; }
    /// <summary>A window of another app that lies over all others and never has the keyboard.</summary>
    public Place? Over { get; init; }
    /// <summary>It shows nothing, and clicks fall through it.</summary>
    public bool Glass { get; set; }
    public Front? Owner(PointD at) => Pill ? null : Place.Top(at, Windows().Where(w => !Glass || w != Over).ToList()) is { } top ? Of(top.Id) : null;

    /// <summary>What reading the owner's clipboard waits for.</summary>
    public Func<Task>? Keeping { get; set; }
    public async Task<Kept> Keep(CancellationToken token) { if (Keeping is { } wait) await wait().WaitAsync(token); return new(0, null); }
    void IDesk.Lend(string text, Front to, Kept own, Pass? pass) => Lend(text, to, pass);
    /// <summary>Only the window it is for can read it, as on the real PC: a paste anywhere else brings nothing.</summary>
    public void Lend(string text, Front to, Pass? pass = null) { lock (gate) { Allow("lend " + text, pass); (lent, clipboard, taken, lentTo) = (clipboard, text, null, to.Hwnd); } }
    public double? Taken => Read<double?>(() => taken is { } at ? Environment.TickCount64 - at : null);
    public void GiveBack() { lock (gate) if (lent is { } own) Clipboard = own; }

    private void Paste()
    {
        var into = Now;
        void Read() => Change(() =>
        {
            if (lent is not null && lentTo != into.Id) return;
            into.Typed += clipboard;
            if (lent is not null) taken = Environment.TickCount64;
        });
        if (PasteMs == 0) Read(); else _ = Task.Delay(PasteMs).ContinueWith(_ => Read());
    }
}
