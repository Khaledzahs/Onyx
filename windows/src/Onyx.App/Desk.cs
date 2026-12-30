using System.Diagnostics;
using System.IO;
using Onyx.Core;

namespace Onyx.App;

/// <summary>A box as it is now. Some read as their own label while they are empty.</summary>
/// <param name="Value">What is written in it. Null when it cannot be read, and always for a password.</param>
/// <param name="Framework">What UI Automation calls the toolkit, such as "Chrome", "WPF" or "AccessKit".</param>
internal sealed record Field(string Label, string? Value, bool Password, string Framework);

/// <summary>The right to use the keyboard, the mouse and the clipboard. One job has it at a time (Engine.Floor.cs).</summary>
/// <param name="number">The job's number.</param>
/// <param name="window">The window its input is for. It must be in front when the input goes out.</param>
/// <param name="stops">The job's own end: a key that still waits for the owner to let go of Ctrl must not go out after it.</param>
internal sealed class Pass(int number, nint window, CancellationToken stops = default)
{
    public int Number => number;
    public nint Window => window;
    private volatile bool live = true;
    /// <summary>False once the job had to let go or was stopped. Input with such a pass presses nothing.</summary>
    public bool Live { get => live && !stops.IsCancellationRequested; set => live = value; }
}

/// <summary>What the owner's own hands did.</summary>
[Flags]
internal enum His { None = 0, Key = 1, Enter = 2, Click = 4, Wheel = 8, Switch = 16 }

/// <summary>
/// Everything <see cref="Engine"/> reads from and does to the PC. <see cref="RealDesk"/> passes each call on to the class
/// that does it; the headless checks put a scripted PC here. Partial, so a new ability comes in its own file. Input takes the
/// <see cref="Pass"/> of the job it is for; without one it only does what it is told.
/// </summary>
internal partial interface IDesk : IDisposable
{
    // ---- windows ----
    /// <summary><see cref="App.Front.Current"/>: null for Onyx's own windows and shell surfaces.</summary>
    Front? Front { get; }
    /// <summary><see cref="App.Front.CurrentAny"/>: a shell surface counts.</summary>
    Front? FrontAny { get; }
    /// <summary>The app a window belongs to, shell surfaces included. For a menu, an open list or a pop-up it is the window that opened it.</summary>
    Front? Of(nint window);
    nint Foreground { get; }
    /// <summary>Onyx's own window, the taskbar, Start or search: never the thing to control.</summary>
    bool Aside(nint window);
    void Raise(nint window, Pass? pass = null);
    bool Exists(nint window);
    /// <summary>The window is minimised.</summary>
    bool Small(nint window);
    string Title(nint window);
    RectD Frame(nint window);
    /// <summary>The app runs as administrator, so Windows blocks input into it.</summary>
    bool Blocked(Front front);
    /// <summary>The program started a moment ago.</summary>
    bool Fresh(int pid);

    // ---- reading (worker threads) ----
    Shot? Scan(Front front);
    Glance? Check(Front front);
    Item? Focus(Front front);
    /// <summary>The box with the keyboard and what is written in it. Null when none has it.</summary>
    Field? Field(Front front);
    /// <summary>The text the owner selected. Null when there is none.</summary>
    string? Selection(Front front);
    /// <summary>The same control read again.</summary>
    Target? Now(Item item);
    Target? Under(PointD at, Front front);
    Screen.Hit HitTest(Item item, PointD at, Front front);
    bool Press(Item item);
    bool SetEmpty(Item item, string text);
    bool Insert(Item item, string text);
    bool OldSearch(Front front);
    /// <summary><see cref="Screen.Layout"/>.</summary>
    Glance? Layout(Front front, PointD? at = null);
    List<string> Words(Front front, RectD? box = null);

    // ---- pictures ----
    IReadOnlyList<Place> Windows();
    /// <param name="part">Only this piece of the desktop (<see cref="Glimpse.Piece"/>), at full detail.</param>
    Glimpse Picture(Front front, bool whole, IReadOnlyList<Place> windows, RectD? part = null);

    // ---- mouse and keyboard ----
    PointD Pointer { get; }
    void Click(PointD at, int count = 1, bool right = false, Pass? pass = null);
    void Keys(IReadOnlyList<string> keys, Pass? pass = null);
    /// <summary><see cref="Input.Type"/>.</summary>
    Task<int> Type(string text, Func<Task> stillOk, Func<Task> afterKey, CancellationToken token, Pass? pass = null);
    Task Scroll(int lines, RectD window, CancellationToken token, Pass? pass = null);

    // ---- the owner's own hands, and windows behind theirs ----
    /// <summary>Milliseconds since the owner's last key, click or turn of the wheel. Onyx's own input and moves of the mouse do not count.</summary>
    long IdleMs { get; }
    /// <summary>The owner holds a key or a mouse button down.</summary>
    bool Held { get; }
    /// <summary>The hook hears nothing any more, so the owner counts as busy.</summary>
    bool Deaf { get; }
    /// <summary>What the owner did since this <see cref="Environment.TickCount64"/>, and the letters they typed.</summary>
    (His What, string Letters) Since(long tick);
    /// <summary>
    /// The window the owner went to last with their own hands, by a click into it or a switch, and how many times they did that. One that
    /// Onyx raised or opened is not theirs until they click into it.
    /// </summary>
    (long Count, nint Window) Chosen { get; }
    /// <summary>A step of Onyx made this window come to the front, so no click of theirs just before did. <see cref="Open"/> and <see cref="NewWindow"/> tell it themselves.</summary>
    void Opened(nint window);
    /// <summary>Until it is disposed, the owner's Enter does nothing while this window is in front.</summary>
    IDisposable NoEnter(nint window);
    /// <summary>The window shows, at least in part, so what is read from it is what it shows now.</summary>
    bool Readable(nint window);
    /// <summary>Opens the address in a browser window of its own and returns that. Null when none came.</summary>
    Task<nint?> NewWindow(string address, CancellationToken token);

    // ---- apps ----
    /// <summary>Reads the installed apps and returns their names. <see cref="Find"/> works once this is done.</summary>
    Task<IReadOnlyList<string>> LoadApps();
    (AppEntry Entry, bool Exact)? Find(string spoken);
    Task Open(AppEntry app, CancellationToken token);
    /// <summary>Opens an address the way a double click would.</summary>
    void Shell(string address);
}

/// <summary>This PC.</summary>
internal sealed partial class RealDesk : IDesk
{
    // Made on a worker (MTA) thread: UI Automation calls must never wait on the UI thread, which may be the one they read.
    private readonly Screen screen = Task.Run(() => new Screen()).GetAwaiter().GetResult();
    private Apps? apps;

    public Front? Front => App.Front.Current();
    public Front? FrontAny => App.Front.CurrentAny();
    public Front? Of(nint window) => App.Front.Of(App.Front.Opener(window), shell: true);
    public nint Foreground => Native.GetForegroundWindow();
    public bool Aside(nint window) => Native.Pid(window) == Environment.ProcessId || App.Front.IsShell(window);
    public bool Exists(nint window) => Native.IsWindow(window);
    public bool Small(nint window) => Native.IsIconic(window);
    public string Title(nint window) => Native.Title(window);
    public RectD Frame(nint window) { var r = Native.Rect(window); return new RectD(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }
    public bool Blocked(Front f) => Native.Blocked(f.Pid) || (f.AppPid != f.Pid && Native.Blocked(f.AppPid));
    public bool Fresh(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return (DateTime.Now - p.StartTime).TotalSeconds < 15; }
        catch (Exception) { return false; }
    }

    public Shot? Scan(Front front) => screen.Scan(front);
    public Glance? Check(Front front) => screen.Check(front);
    public Item? Focus(Front front) => screen.Focus(front) is { } f ? new Item(f.Target, f.Element) : null;
    /// <summary>A longer text or selection is read up to here.</summary>
    public const int MostText = 5000;
    public Field? Field(Front front)
    {
        if (screen.Focus(front) is not { } f || !(f.Target.IsField || f.Target.Role == "password")) return null;
        var password = f.Target.Role == "password";
        string? value = null; var framework = "";
        try
        {
            framework = f.Element.Properties.FrameworkId.ValueOrDefault ?? "";
            if (!password) value = screen.Written(f.Element, MostText);
        }
        catch (Exception e) { Native.Log("field", e); }
        return new Field(f.Target.Label, value, password, framework);
    }
    public string? Selection(Front front)
    {
        if (screen.Focus(front) is not { } f || f.Target.Role == "password") return null;
        try
        {
            if (!f.Element.Patterns.Text.TryGetPattern(out var t)) return null;
            var chosen = string.Join("\n", t.GetSelection().Select(r => r.GetText(MostText)));
            return string.IsNullOrWhiteSpace(chosen) ? null : chosen;
        }
        catch (Exception e) { Native.Log("selection", e); return null; }
    }
    public Target? Now(Item item) => screen.Current(item.Element);
    public Target? Under(PointD at, Front front) => screen.Under(at, front);
    public Screen.Hit HitTest(Item item, PointD at, Front front) => screen.HitTest(item.Element, at, front);
    public bool Press(Item item) => screen.Press(item);
    public bool SetEmpty(Item item, string text) => screen.SetEmpty(item.Element, text);
    public bool Insert(Item item, string text) => screen.Insert(item.Element, text);
    public bool OldSearch(Front front) => screen.OldSearch(front);
    public Glance? Layout(Front front, PointD? at = null) => screen.Layout(front, at);
    public List<string> Words(Front front, RectD? box = null) => screen.Words(front, box);

    public IReadOnlyList<Place> Windows() => Capture.Windows();
    public Glimpse Picture(Front front, bool whole, IReadOnlyList<Place> windows, RectD? part = null) => Capture.Take(front, whole, windows, part);

    public PointD Pointer => Input.Pointer;

    public async Task<IReadOnlyList<string>> LoadApps() => (apps = await Apps.LoadAsync()).Names.ToArray();
    public (AppEntry Entry, bool Exact)? Find(string spoken) => apps?.Find(spoken);
    /// <summary>The app that had not come to the front yet when the last <see cref="Open"/> gave up.</summary>
    private AppEntry? late;
    public async Task Open(AppEntry app, CancellationToken token)
    {
        var was = Foreground;
        try { await apps!.Open(app, token); }
        catch (Miss) { late = app; throw; }
        // One that was in front already is the owner's own, unless it is the late one.
        if (Foreground is var now && (now != was || late == app)) Opened(now);
        late = null;
    }
    public void Shell(string address) => Apps.Shell(address);

    public void Dispose() => screen.Dispose();
}
