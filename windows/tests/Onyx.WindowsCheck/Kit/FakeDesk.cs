using System.Runtime.CompilerServices;
using System.Text;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>What a window shows: its controls, a mark for each of them and for the text in its boxes, and its words.</summary>
internal sealed record View(IReadOnlyList<Item> Items, IReadOnlyList<int> Nodes, List<(string Text, RectD At)> Words);

/// <summary>One window of the scripted PC: its controls, the one with the keyboard and what is written in its boxes. Apps that answer to clicks and Enter are in Pages.cs.</summary>
internal class FakeWindow
{
    private static int next = 0x7F000001;
    /// <summary>Odd and far above any real one, so no real process or window ever answers to it.</summary>
    public int Id { get; private set; } = Interlocked.Add(ref next, 2);
    /// <summary>A closed window is gone for good. Its app opens another one.</summary>
    public void Renew() => Id = Interlocked.Add(ref next, 2);
    public string Name { get; }
    public string Exe { get; }
    public string Title { get; set; }
    public List<Target> Shows { get; }
    public Target? Focus { get; set; }
    /// <summary>What is written in each box, by its label.</summary>
    public Dictionary<string, string> Holds { get; } = new();
    /// <summary>Boxes whose value reads as their own label while they are empty, as Discord's message box does.</summary>
    public HashSet<string> Hints { get; } = new();
    /// <summary>
    /// Editors of a web page that say neither what they are nor how they are called. Here they are known by their hint. Whoever reads the window
    /// gets the name that <see cref="Editors"/> gives them, as on the real PC.
    /// </summary>
    public HashSet<string> Nameless { get; } = new();
    /// <summary>Counts up when the page puts new boxes in the place of the old ones.</summary>
    protected int Page { get; set; }
    private readonly Editors editors = new();
    /// <summary>Boxes that do not tell what is in them.</summary>
    public HashSet<string> Silent { get; } = new();
    /// <summary>Boxes that stand in a part of the window that calls itself a terminal.</summary>
    public HashSet<string> Terminals { get; } = new();
    /// <summary>The text the owner selected here.</summary>
    public string? Selected { get; set; }
    /// <summary>Text beyond its controls, as "read" gives it.</summary>
    public List<string> Says { get; } = new();
    /// <summary>It is a menu, an open list or a pop-up of this window.</summary>
    public FakeWindow? Opener { get; init; }
    /// <summary>A sheet as it was before letters of the owner opened a cell. Escape brings that back.</summary>
    public string? Cells { get; set; }
    /// <summary>The PC it stands on, once it does.</summary>
    public FakeDesk? Desk { get; set; }
    /// <summary>What it showed when others covered it. A browser that nobody can see stops there. Null while a part of it shows.</summary>
    public View? Old { get; set; }
    /// <summary>What is written in the box with the keyboard.</summary>
    public string Typed
    {
        get => Focus is { } f ? Holds.GetValueOrDefault(f.Label, "") : "";
        set { if (Focus is { } f) Holds[f.Label] = value; }
    }
    /// <summary>Where the window is. Every window fills the same place unless a check says otherwise.</summary>
    public RectD Rect { get; set; } = new(0, 0, 1200, 900);
    /// <summary>The <see cref="Id"/> of another window whose program this one belongs to. Null: a program of its own.</summary>
    public int? Program { get; init; }
    public Front Front => new(Id, Program ?? Id, Program ?? Id, Exe, Name);

    public FakeWindow(string name, string exe, params Target[] shows) { Name = Title = name; Exe = exe; Shows = shows.ToList(); }

    /// <summary>An open chat. The row carries the last message in its label, and the box may hold an old draft.</summary>
    public static FakeWindow Discord(string who, string draft = "")
    {
        var box = "Message @" + who;
        return new("Discord", "Discord.exe", Row(who), new("field", box)) { Title = $"@{who} - Discord", Hints = { box }, Holds = { [box] = draft } };
    }
    /// <summary>A chat whose box does not name the person.</summary>
    public static FakeWindow WhatsApp(string who) => new("WhatsApp", "WhatsApp.exe", Row(who), new("field", "Type a message"));
    /// <summary>A new mail: Return in it does not send, the Send button and ctrl+return do.</summary>
    public static FakeWindow Email() => new("Outlook", "olk.exe", new("field", "To"), new("field", "Subject"), new("textarea", "Body"), new("button", "Send"));
    private static Target Row(string who) => new("row", who + " see you at seven 12:30");

    public void Show(params Target[] now) { Shows.Clear(); Shows.AddRange(now); Focus = null; Holds.Clear(); }

    /// <summary>What UI Automation would say is in the box.</summary>
    public string Reads(string box) => Holds.GetValueOrDefault(box, "") is { Length: > 0 } text ? text : Hints.Contains(box) ? box : "";

    /// <summary>Controls stand in one column, so a click at a place finds its control.</summary>
    public IReadOnlyList<Item> Items() => Shows.Select((t, i) =>
    {
        var here = t with { Rect = t.Rect == default ? new RectD(Rect.X + 100, Rect.Y + 100 + 40 * i, 200, 30) : t.Rect };
        homes.Add(here, new(this, here, Page));
        return new Item(here, null!);
    }).ToList();
    private sealed record Home(FakeWindow Window, Target Own, int Page);
    private static readonly ConditionalWeakTable<Target, Home> homes = new();
    /// <summary>The window this control was read from.</summary>
    public static FakeWindow? Of(Item item) => homes.TryGetValue(item.Target, out var home) ? home.Window : null;
    /// <summary>The control as its window knows it. Null: an editor that is gone from the page.</summary>
    public static Target? Own(Item item) => !homes.TryGetValue(item.Target, out var home) ? item.Target : home.Window.Nameless.Contains(home.Own.Label) && home.Page != home.Window.Page ? null : home.Own;

    /// <summary>All controls of the window as they are read.</summary>
    public List<Item> All(IReadOnlyList<Item> all)
    {
        var told = all.Select(i => Told(i)).ToList();
        return editors.Apart(all.Where(i => Nameless.Contains(i.Target.Label)).Select(i => ("", $"{Page} {i.Target.Label}"))) ? all.Select(i => Told(i)).ToList() : told;
    }

    /// <summary>The control as it is read.</summary>
    public Item Told(Item item)
    {
        if (!Nameless.Contains(item.Target.Label)) return item;
        var (label, hint) = editors.Name("", $"{Page} {item.Target.Label}", Holds.GetValueOrDefault(item.Target.Label, "").Length > 0 ? "" : item.Target.Label);
        var told = item.Target with { Label = label, Hint = hint };
        homes.Add(told, new(this, item.Target, Page));
        return new Item(told, null!);
    }

    public View View => new(Items(), Shows.Select(t => HashCode.Combine(t.Role, t.Label)).Append(string.Join("\n", Holds.Values).GetHashCode()).ToList(), Lines());

    /// <summary>The list of chats stands on the left, and what the chat says right above the box.</summary>
    private List<(string Text, RectD At)> Lines()
    {
        var items = Items().Select(i => i.Target).ToList();
        var box = items.Find(t => t.IsField)?.Rect ?? Rect;
        return items.Where(t => !Nameless.Contains(t.Label)).Select(t => (t.Label, SendCheck.IsRow(t.Role) ? t.Rect with { X = Rect.X - 1000 } : t.Rect)).Concat(Says.Select((s, i) => (s, new RectD(box.X, box.Y - 0.01 * (Says.Count - i), box.Width, 0.01)))).ToList();
    }

    /// <summary>What the app does when one of its controls was clicked or pressed.</summary>
    public virtual void Clicked(Target hit) { }
    /// <summary>Alt+F4: true when it asks first, as an editor with text in it does.</summary>
    public virtual bool Asks() => false;
    /// <summary>Shows again what the app has to show now.</summary>
    public virtual void Draw() { }
    /// <summary>The app changes by itself after so many milliseconds. 0: at once.</summary>
    protected async void Later(int ms, Action change)
    {
        if (ms > 0) await Task.Delay(ms).ConfigureAwait(false);
        if (Desk is { } desk) desk.Change(change); else change();
    }

    private static bool Chats(Target box) => box.Label.StartsWith("Message", StringComparison.Ordinal) || box.Label is "Type a message" or "Send a message";
    private bool Mail => Shows.Any(t => t.Label is "To" or "To recipients");
    /// <summary>Enter sends what is in the box with the keyboard. In a mail it is a new line.</summary>
    public virtual bool Sends => Focus is { } f && Chats(f) && !Mail;
    /// <summary>What the mail or the message box holds goes out, and is empty after that. Null: there was nothing to send.</summary>
    public virtual (string To, string Text)? Send()
    {
        string In(string box, string gmail) => Holds.GetValueOrDefault(box, Holds.GetValueOrDefault(gmail, ""));
        (string, string)? mail = Mail ? (In("To", "To recipients"), In("Body", "Message Body"))
            : Shows.FirstOrDefault(Chats) is { } box ? (box.Label, Holds.GetValueOrDefault(box.Label, "")) : null;
        if (mail is not null) Holds.Clear();
        return mail;
    }
}

/// <summary>One line of <see cref="FakeDesk.Did"/>: the window it was for, the number of the job (0: input without a pass) and when, on <see cref="Environment.TickCount64"/>.</summary>
internal sealed record Acted(string What, FakeWindow Window, int Job, long At);

/// <summary>
/// A PC in memory for the engine checks: no mouse, keyboard, screen or app of this PC is touched. <see cref="Did"/> lists every
/// action in order, such as "open Discord", "click Maiz", "type hi" and "key ctrl+k". <see cref="On"/> runs after each one and changes
/// what the windows show. Partial, so a check for a new ability adds its part of <see cref="IDesk"/> in its own file. The owner at
/// this PC is <see cref="Hands"/>.
/// </summary>
internal sealed partial class FakeDesk : IDesk
{
    private readonly object gate = new();
    private readonly List<Acted> acts = new();
    private readonly List<string> refused = new();
    private readonly List<(string To, string Text)> sent = new();
    public Dictionary<string, FakeWindow> Apps { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The window in front, <see cref="Nothing"/> when no app has one there. Setting it brings that one to the front.</summary>
    public FakeWindow Now
    {
        get => now;
        set => Change(() => { now = value; if (value == Nothing) return; closed.Remove(value); stack.Remove(value); stack.Insert(0, value); Small.Remove(value.Id); Came?.Invoke(value.Id); });
    }
    /// <summary>A window came to the front, whoever did it. Must not wait: the PC stands still meanwhile.</summary>
    public event Action<nint>? Came;
    private FakeWindow now;
    /// <summary>The windows that were in front, the last one first.</summary>
    private readonly List<FakeWindow> stack;
    public Owner Hands { get; }
    public Action<string>? On { get; set; }
    /// <summary>Right after a box was read, for what the owner does in that moment.</summary>
    public Action<Front>? Told { get; set; }
    /// <summary>Right before Onyx brings this window to the front.</summary>
    public Action<nint>? Raising { get; set; }
    /// <summary>So many times Windows does not bring the window to the front.</summary>
    public int Refuses { get; set; }
    /// <summary>How long <see cref="Layout"/> takes, in milliseconds.</summary>
    public int LayoutMs { get; set; }
    /// <summary>The same for <see cref="Focus"/> and for reading one control again.</summary>
    public int FocusMs { get; set; }
    /// <summary>The same for <see cref="Check"/>, the windows it read, and how many it ever read at once.</summary>
    public int CheckMs { get; set; }
    public IReadOnlyList<string> Checked { get { lock (gate) return checks.ToList(); } }
    public int AtOnce { get; private set; }
    private readonly List<string> checks = new();
    private int checking;

    public FakeDesk(params FakeWindow[] windows)
    {
        foreach (var w in windows) { Apps[w.Name] = w; w.Desk = this; }
        stack = windows.ToList();
        now = windows[0];
        Hands = new(this);
        Change(() => { });
    }

    public IReadOnlyList<string> Did => Read(() => acts.Select(a => a.What).ToList());
    /// <summary><see cref="Did"/> with the window of each line.</summary>
    public IReadOnlyList<Acted> Acts => Read(() => acts.ToList());
    /// <summary>What did not happen, and why: input whose pass was over or whose window was not in front, and what a covered window swallowed.</summary>
    public IReadOnlyList<string> Refused => Read(() => refused.ToList());
    /// <summary>What Onyx sent, and to which message box, or for a mail to whom. What the owner's own Enter sent is in <see cref="Owner.Sent"/>.</summary>
    public IReadOnlyList<(string To, string Text)> Sent { get { lock (gate) return sent.ToList(); } }

    /// <param name="window">The window it is for. Null: the one in front.</param>
    private void Do(string what, Action? change = null, Pass? pass = null, FakeWindow? window = null) => Change(() =>
    {
        acts.Add(new(what, window ?? Now, pass?.Number ?? 0, Environment.TickCount64));
        change?.Invoke(); On?.Invoke(what);
    });

    /// <summary>Input goes out only while its pass is live and its window in front, as on the real PC. The caller holds <see cref="gate"/>.</summary>
    private void Allow(string what, Pass? pass, bool anywhere = false)
    {
        if (pass is null || (pass.Live && (anywhere || pass.Window == Foreground))) return;
        refused.Add($"{what}: {(pass.Live ? Now.Name + " is in front" : "the pass is over")}");
        throw new TookOver();
    }

    /// <summary>Input for the window in front, once the owner holds no modifier key any more.</summary>
    private void Send(string what, Action? change = null, Pass? pass = null)
    {
        Hands.LetGo(pass);
        lock (gate) { Allow(what, pass); Do(what, change, pass); }
    }

    /// <summary>The windows change, by themselves or by the owner's hands. Nothing reads them meanwhile.</summary>
    public void Change(Action change)
    {
        lock (gate)
        {
            change();
            foreach (var w in Apps.Values) w.Old = InView(w) ? null : w.Old ?? w.View;
        }
    }

    /// <summary>Right before each look at the PC, for what the owner does in that very moment.</summary>
    public Action? Looking { get; set; }
    private T Read<T>(Func<T> read) { if (!Monitor.IsEntered(gate)) Looking?.Invoke(); lock (gate) return read(); }

    /// <summary>Every window there is now, front to back. Browser windows that opened meanwhile are among them.</summary>
    public IReadOnlyList<FakeWindow> All => Read(Order);
    private List<FakeWindow> Order() => stack.Concat(Apps.Values).Where(w => w != Nothing && !closed.Contains(w) && (w == Now || Apps.ContainsValue(w))).Distinct().ToList();

    /// <summary>One of nine points inside the window is not covered by another.</summary>
    private bool InView(FakeWindow w)
    {
        if (w == Now) return true;
        if (Small.Contains(w.Id) || Hidden.Contains(w.Id) || closed.Contains(w)) return false;
        var above = Order().TakeWhile(o => o != w).Where(o => !Small.Contains(o.Id) && !Hidden.Contains(o.Id)).ToList();
        return Enumerable.Range(0, 9).Select(n => new PointD(w.Rect.X + w.Rect.Width * (1 + 2 * (n % 3)) / 6, w.Rect.Y + w.Rect.Height * (1 + 2 * (n / 3)) / 6)).Any(p => !above.Any(o => o.Rect.Contains(p)));
    }

    /// <summary>What a read of this window gives: what it shows, or what it showed when it was covered.</summary>
    private View Seen(FakeWindow w) => InView(w) ? w.View : w.Old ??= w.View;

    public Front? Front => Read(() => Now == Nothing || Hidden.Contains(Now.Id) || Shells.Contains(Now.Id) ? null : Now.Front);
    /// <summary>Panels of Windows itself, such as the notifications. No app to work in, and nothing to go back to.</summary>
    public HashSet<int> Shells { get; } = new();
    public Front? FrontAny => Read(() => Shells.Contains(Now.Id) ? Now.Front : null) ?? Front;
    public Front? Of(nint window) => Read(() => Apps.Values.FirstOrDefault(w => w.Id == window) is { } w ? (w.Opener ?? w).Front : null);
    public nint Foreground => Read(() => Now == Nothing && !Own ? 0 : (nint)Now.Id);
    public void Raise(nint window, Pass? pass = null)
    {
        Raising?.Invoke(window);
        lock (gate)
        {
            var what = "raise " + Title(window);
            var to = Apps.Values.FirstOrDefault(w => w.Id == window) ?? Now;
            Allow(what, pass, anywhere: true);
            Do(what, () => { if (Refuses > 0) Refuses--; else Come(to); }, pass, to);
        }
    }
    /// <summary>Onyx brings a window to the front.</summary>
    private void Come(FakeWindow w) { Now = w; Hands.Saw(w); }
    public bool Exists(nint window) => Of(window) is not null;
    public string Title(nint window) => Read(() => Apps.Values.FirstOrDefault(w => w.Id == window)?.Title ?? "");
    public RectD Frame(nint window) => Read(() => Apps.Values.FirstOrDefault(w => w.Id == window)?.Rect ?? new(0, 0, 1200, 900));
    public bool Blocked(Front front) => Admin.Contains((int)front.Hwnd);
    public bool Fresh(int pid) => false;

    private FakeWindow? At(Front front) => Apps.Values.FirstOrDefault(w => w.Id == front.Hwnd);
    /// <summary>The window with the keyboard, when it is this one. A window behind has no focus, no field and no selection.</summary>
    private FakeWindow? InFront(Front front) => Now.Id == front.Hwnd ? Now : null;
    /// <summary>So many full reads get no answer from the app.</summary>
    public int Mute { get; set; }
    /// <summary>How long a full read takes, in milliseconds, and how many were made.</summary>
    public int ScanMs { get; set; }
    public int Scans => scans;
    private int scans;
    public Shot? Scan(Front front)
    {
        Interlocked.Increment(ref scans);
        if (ScanMs > 0) Thread.Sleep(ScanMs);
        if (Mute > 0) { Mute--; return null; }
        return Read(() => At(front) is { } w ? new Shot(front, w.Rect, w.All(Seen(w).Items), true, 1) : null);
    }
    public Glance? Check(Front front)
    {
        lock (gate) { checks.Add(front.Name); AtOnce = Math.Max(AtOnce, ++checking); }
        if (CheckMs > 0) Thread.Sleep(CheckMs);
        lock (gate)
        {
            checking--;
            return At(front) is { } w ? new Glance(Seen(w).Nodes, true) : null;
        }
    }
    /// <summary>Runs after each reading of what has the keyboard, so that it can move between two of them.</summary>
    public Action? Focused { get; set; }
    public Item? Focus(Front front)
    {
        if (FocusMs > 0) Thread.Sleep(FocusMs);
        var focus = Read(() => InFront(front) is { Focus: { } f } w ? w.Told(w.Items().FirstOrDefault(i => i.Target.Label == f.Label && i.Target.Role == f.Role) ?? new Item(f, null!)) : null);
        if (focus is not null && Read(() => Now.Terminals.Contains(focus.Target.Label))) focus = new Item(focus.Target with { Label = "" }, null!);
        Focused?.Invoke();
        return focus;
    }
    public Field? Field(Front front)
    {
        var field = Read(() => InFront(front) is { Focus: { } f } w ? new Field(w.Told(new(f, null!)).Target.Label, f.Role == "password" || w.Silent.Contains(f.Label) ? null : w.Reads(f.Label), f.Role == "password", "") : null);
        Told?.Invoke(front);
        return field;
    }
    public string? Selection(Front front) => Read(() => InFront(front)?.Selected);
    Target? IDesk.Now(Item item)
    {
        if (FocusMs > 0) Thread.Sleep(FocusMs);
        return Read(() => (FakeWindow.Of(item) ?? Now) is var w && FakeWindow.Own(item) is { } own && Seen(w).Items.FirstOrDefault(i => i.Target.Label == own.Label && i.Target.Role == own.Role) is { } now ? w.Told(now).Target : null);
    }
    public Target? Under(PointD at, Front front) => Read(() => At(front) is not { } w || Hit(w, at) is not { } hit ? null : w.Told(hit).Target);
    private Item? Hit(FakeWindow w, PointD at) => InView(w) ? w.Items().FirstOrDefault(i => i.Target.Rect.Contains(at)) : null;
    /// <summary>What the PC says is at a place. Null: the control itself, always.</summary>
    public Func<PointD, Screen.Hit>? Hits { get; set; }
    public Screen.Hit HitTest(Item item, PointD at, Front front) => Hits?.Invoke(at) ?? Screen.Hit.Clear;
    /// <summary>The control answers behind other windows too, as long as a part of its window shows. A covered one says yes and does nothing.</summary>
    public bool Press(Item item)
    {
        lock (gate)
        {
            var w = FakeWindow.Of(item) ?? Now;
            if (!InView(w)) { refused.Add($"click {item.Target.Label}: {w.Name} is covered"); return true; }
            if (FakeWindow.Own(item) is not { } own) return false;
            Do("click " + own.Label, () => { w.Clicked(own); if (own.Label == "Send") Send(w); }, window: w);
            return true;
        }
    }
    /// <summary>What stands below the cursor in the box, such as a signature.</summary>
    public string Below { get; set; } = "";
    /// <summary>An empty box takes a whole text at once.</summary>
    public bool Fills { get; set; }
    public bool SetEmpty(Item item, string text)
    {
        lock (gate)
        {
            var w = FakeWindow.Of(item) ?? Now;
            if (!Fills || w.Typed != "") return false;
            if (!InView(w)) { refused.Add($"type {text}: {w.Name} is covered"); return true; }
            Do("type " + text, () => w.Typed = text, window: w);
            return true;
        }
    }
    /// <summary>The box is a rich edit box, which takes text at the cursor without keys.</summary>
    public bool Rich { get; set; }
    public bool Insert(Item item, string text)
    {
        lock (gate)
        {
            var w = FakeWindow.Of(item) ?? Now;
            if (!Rich) return false;
            if (!InView(w)) { refused.Add($"type {text}: {w.Name} is covered"); return true; }
            Do("insert " + text, () => w.Typed += text, window: w);
            return true;
        }
    }
    public bool OldSearch(Front front) => false;
    public Glance? Layout(Front front, PointD? at = null) { Look().Wait(); if (LayoutMs > 0) Thread.Sleep(LayoutMs); return null; }
    /// <summary>The program answers too slowly to be read to its end.</summary>
    public bool Halfway { get; set; }
    public List<string> Words(Front front, RectD? box = null) => Read(() => At(front) is { } w ? Screen.Cut(Seen(w).Words, box, !Halfway) : new());

    public IReadOnlyList<Place> Windows() => Read(() => Order().Where(Apps.ContainsValue).Select(w => new Place($"{w.Name} {w.Exe}", w.Rect, w.Front.Pid, w.Id)).Prepend(Over).OfType<Place>().ToList());
    /// <summary>A picture shows whatever is in front, whoever it was meant for. Here it is the title of that window (<see cref="Turn.Picture"/>).</summary>
    public Glimpse Picture(Front front, bool whole, IReadOnlyList<Place> windows, RectD? part = null) => new(Encoding.UTF8.GetBytes(Now.Title), 1200, 900, part ?? new RectD(0, 0, 1200, 900), whole);

    public PointD Pointer { get; set; }
    public void Click(PointD at, int count = 1, bool right = false, Pass? pass = null)
    {
        Hands.LetGo(pass);
        lock (gate)
        {
            var hit = Hit(Now, at)?.Target;
            var what = "click " + (hit?.Label ?? Name(at));
            Allow(what, pass);
            // The right button only opens a menu.
            Do(what, () => { Pointer = at; if (hit is null || right) return; Hit(Now, hit); if (hit is { Role: "button", Label: "Send" }) Send(Now); }, pass);
        }
    }

    /// <summary>A click with the mouse, of Onyx or the owner: a box gets the keyboard, and the app does what it does.</summary>
    public static void Hit(FakeWindow w, Target hit)
    {
        if (hit is { IsField: true } or { Role: "password" }) w.Focus = hit;
        w.Clicked(hit);
    }

    /// <summary>The window whose box has all of its text selected. What is typed or pasted next replaces it.</summary>
    private FakeWindow? marked;
    private void Replace() { if (marked == Now) Now.Typed = ""; marked = null; }

    public void Keys(IReadOnlyList<string> keys, Pass? pass = null) => Send("key " + string.Join("+", keys), () =>
    {
        if (keys is ["ctrl", "v"] or ["delete"]) Replace();
        marked = keys is ["ctrl", "a"] ? Now : null;
        if (keys is ["ctrl", "v"]) Paste();
        if (keys is ["escape"] && Now.Cells is { } cells) (Now.Typed, Now.Cells) = (cells, null);
        if (keys is ["shift", "return"]) Now.Typed += "\n";
        else if (keys is ["return"] ? Now.Sends : keys is ["ctrl", "return"]) Send(Now);
        if (keys is ["alt", "f4"] && Now != Nothing && !Now.Asks()) Close(Now);
    }, pass);

    private void Send(FakeWindow w) { if (w.Send() is { } message) sent.Add(message); }

    /// <summary>How long a program needs for eight characters, in milliseconds.</summary>
    public int TypeMs { get; set; } = 10;
    /// <summary>
    /// Eight characters at a time, so a stop lands in the middle. A line break is an Enter of its own, which sends in a message box.
    /// <see cref="Did"/> gets one entry with what went out, for the window that got the first of it.
    /// </summary>
    public async Task<int> Type(string text, Func<Task> stillOk, Func<Task> afterKey, CancellationToken token, Pass? pass = null)
    {
        var n = 0;
        FakeWindow? into = null;
        try
        {
            while (n < text.Length)
            {
                if (n > 0) await Task.Delay(TypeMs, token);
                token.ThrowIfCancellationRequested();
                do { await Hands.LetGo(token, pass); await stillOk(); } while (Hands.Held && pass is not { Live: false });
                var part = text[n] == '\n' ? "\n" : text[n..Math.Min(n + 8, text.Length)].Split('\n')[0];
                lock (gate)
                {
                    Allow("type " + part, pass);
                    into ??= Now;
                    Replace();
                    if (part == "\n" && Now.Sends) Send(Now);
                    // Before a signature, as in a new mail.
                    else Now.Typed = Now.Typed.EndsWith(Below, StringComparison.Ordinal) ? Now.Typed[..^Below.Length] + part + Below : Now.Typed + part;
                }
                n += part.Length;
                if (part == "\n") await afterKey();
            }
            return n;
        }
        catch (TookOver) { throw new TookOver(n); }
        finally { if (n > 0) Do("type " + text[..n], null, pass, into); }
    }

    public Task Scroll(int lines, RectD window, CancellationToken token, Pass? pass = null) { Send($"scroll {lines}", () => { if (!window.Contains(Pointer)) Pulled++; }, pass); return Task.CompletedTask; }

    // ---- the owner, and windows behind theirs ----
    public long IdleMs => Hands.IdleMs;
    // The public one is the button that Onyx holds down.
    bool IDesk.Held => Hands.Held;
    public bool Deaf => Hands.Deaf;
    public (His What, string Letters) Since(long tick) => Hands.Since(tick);
    public (long Count, nint Window) Chosen => Hands.Chosen;
    public void Opened(nint window) => Hands.Opened(window);

    private sealed class Quiet(FakeDesk desk, nint window) : IDisposable
    {
        public nint Window => window;
        public void Dispose() { lock (desk.gate) desk.quiet.Remove(this); }
    }
    private readonly List<Quiet> quiet = new();
    public IDisposable NoEnter(nint window) { lock (gate) { var one = new Quiet(this, window); quiet.Add(one); return one; } }
    /// <summary>An Enter of the owner does nothing now.</summary>
    public bool Swallows => Read(() => quiet.Any(q => q.Window == Now.Id));

    public bool Readable(nint window) => Read(() => Apps.Values.FirstOrDefault(w => w.Id == window) is { } w && InView(w));

    /// <summary>What an address shows, in a browser window of its own that comes to the front once. Null: no window comes, and a story answers addresses itself in <see cref="On"/>.</summary>
    public Func<string, FakeWindow?>? Web { get; set; }
    /// <summary>How long the browser takes until that window is there, in milliseconds.</summary>
    public int OpenMs { get; set; }
    /// <summary>And until the page is in it. The window is empty before.</summary>
    public int LoadMs { get; set; }
    private async Task<nint?> Browse(string address)
    {
        if (OpenMs > 0) await Task.Delay(OpenMs);
        return Read<nint?>(() =>
        {
            if (Web?.Invoke(address) is not { } w) return null;
            w.Desk = this;
            Apps[$"{w.Name} {w.Id}"] = w;
            if (LoadMs > 0)
            {
                var (title, shows, focus) = (w.Title, w.Shows.ToList(), w.Focus);
                w.Show(); w.Title = address;
                _ = Task.Delay(LoadMs).ContinueWith(_ => Change(() => { w.Title = title; w.Shows.AddRange(shows); w.Focus = focus; w.Draw(); }), TaskScheduler.Default);
            }
            Hands.Fronted(w.Id); Come(w);
            return w.Id;
        });
    }
    /// <summary>Whoever stops waiting still gets the window, later.</summary>
    public async Task<nint?> NewWindow(string address, CancellationToken token)
    {
        Do("new window " + address);
        var came = await Browse(address).WaitAsync(token);
        if (came is { } window) Opened(window);
        return came;
    }

    public Task<IReadOnlyList<string>> LoadApps() => Task.FromResult<IReadOnlyList<string>>(Apps.Keys.Except(Unlisted).ToList());
    /// <summary>Names that open but are on no list of apps, as the drives.</summary>
    public HashSet<string> Unlisted { get; } = new();
    public (AppEntry Entry, bool Exact)? Find(string spoken) => Read(() => Apps.TryGetValue(spoken, out var w) ? (new AppEntry(w.Name, "exe", w.Exe, w.Exe), !Loose.Contains(spoken)) : ((AppEntry, bool)?)null);
    /// <summary>Names that find their app, but not exactly.</summary>
    public HashSet<string> Loose { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// How long an app takes to come up, in milliseconds. The step waits for it, as Apps.Arrive does, but only <see cref="ArriveMs"/>. The app
    /// brings itself to the front all the same.
    /// </summary>
    public int AppMs { get; set; }
    public int ArriveMs { get; set; } = 600;
    private Task? starting;
    public async Task Open(AppEntry app, CancellationToken token)
    {
        var window = Apps[app.Name];
        void Up() { Hidden.Remove(window.Id); Hands.Fronted(window.Id); Come(window); }
        if (AppMs == 0 || starting is { IsCompleted: true }) { Do("open " + app.Name, () => { Up(); Opened(window.Id); }, window: window); return; }
        Do("open " + app.Name, () => Hidden.Add(window.Id), window: window);
        starting ??= Task.Delay(AppMs, CancellationToken.None).ContinueWith(_ => Change(Up), TaskScheduler.Default);
        if (await Task.WhenAny(starting, Task.Delay(ArriveMs, token)) != starting) { token.ThrowIfCancellationRequested(); throw new Miss(app.Name + " is not in front yet. It may still be starting."); }
        Opened(window.Id);
    }
    /// <summary>How long Windows takes to answer when it is to open an address, in milliseconds.</summary>
    public int ShellMs { get; set; }
    /// <summary>And then it cannot open it.</summary>
    public bool ShellFails { get; set; }
    public void Shell(string address) { if (ShellMs > 0) Thread.Sleep(ShellMs); if (ShellFails) throw new System.ComponentModel.Win32Exception(1155); Do("shell " + address); _ = Browse(address); }
    public void Dispose() { }
}
