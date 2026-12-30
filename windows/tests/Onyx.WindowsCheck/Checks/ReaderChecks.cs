using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// The app's own reader against a window of another program that is slow, fails or holds a lot. The other program is this one again (--page): only
/// across programs does Windows give up on a call. Its window never shows.
/// </summary>
internal sealed class ReaderChecks : ICheck
{
    public string Name => "screen";

    public async Task Run(Headless on, string folder)
    {
        await on.Story("a control that takes long to answer is pressed once and counts as pressed, and one that refuses does not", async () =>
        {
            foreach (var (page, want) in new[] { ("slow button", true), ("slow checkbox", true), ("slow tab", true), ("slow menuitem", true), ("quick button", true), ("refusing button", false) })
                await Reads(page, (screen, front, told) =>
                {
                    var it = Scan(screen, front).Items.Single();
                    var pressed = screen.Press(it);
                    Expect(pressed == want, $"{page}: {(pressed ? "pressed" : "not pressed")}");
                    Thread.Sleep(1000);
                    Same(new[] { "used" }, told, page);
                });
        });

        await on.Story("a page that stands still is the same in every reading, also one too large for one look, and one that moved is not", async () =>
        {
            foreach (var page in new[] { "flat", "deep", "bars" })
                await Reads(page, (screen, front, told) =>
                {
                    var middle = new PointD(300, 300);
                    var before = screen.Layout(front, middle);
                    for (int i = 0; i < 6; i++) Expect(Settling.Steady(before, screen.Layout(front, middle)), $"{page}: reading {i + 2} is another one");
                    told.Move();
                    for (int i = 0; i < 3; i++) Expect(!Settling.Steady(before, screen.Layout(front, middle)), $"{page}: it moved and nobody saw it");
                });
        });

        await on.Story("in a long list that is scrolled down the rows that show are read, and a list cut short does not pass for a whole one", async () =>
        {
            await Reads("long list", (screen, front, told) =>
            {
                var shot = Scan(screen, front);
                Same(Enumerable.Range(580, 20).Select(i => "row " + i), shot.Targets.Select(t => t.Label), "the rows");
                Expect(shot.Complete, "all that shows was read, and it does not say so");
                Expect(screen.Check(front) is { Whole: false }, "the quick check saw only the start of the list and calls itself whole");
            });
            await Reads("wide list", (screen, front, told) => Expect(!Scan(screen, front).Complete, "450 parts show, 400 were looked at, and it calls itself complete"));
        });

        await on.Story("a part that fails is asked once more, and when it fails again the reading is not complete", async () =>
        {
            await Reads("fails once", (screen, front, told) => Expect(Scan(screen, front) is { Complete: true, Items.Count: 2 }, "one failure, and the second button is gone"));
            await Reads("fails once", (screen, front, told) => Expect(screen.Check(front) is { Whole: true }, "one failure, and the quick check is not whole"));
            await Reads("fails", (screen, front, told) =>
            {
                Expect(Scan(screen, front) is { Complete: false, Items.Count: 1 }, "a part was not read, and it calls itself complete");
                Expect(screen.Check(front) is { Whole: false }, "a part was not read, and the quick check calls itself whole");
            });
        });

        await on.Story("a chat that was read stays in the reading when the parts beside it are slow", async () =>
        {
            var (box, said) = (new RectD(100, 400, 400, 40), Enumerable.Range(0, 6).Select(i => "message " + i).Prepend("Page"));
            await Reads("chat", (screen, front, told) => Same(said, screen.Words(front, box), "slow parts beside the chat"));
            await Reads("slow chat", (screen, front, told) => Same(said.Append(Screen.More), screen.Words(front, box), "slow parts in the chat"));
        });

        await on.Story("a window that was empty at the first look does not end the use of the cache", async () =>
            await Reads("new", (screen, front, told) => { Scan(screen, front); Expect(screen.CachedKidsWork, "every read asks the app for each part from now on"); }));
    }

    private static Shot Scan(Screen screen, Front front) => screen.Scan(front, 5000) ?? throw new Unexpected("the window could not be read");

    // ---- the other program ----

    private static Part Text(string name) => new(ControlType.Text, name);
    private static Part Group(params Part[] kids) => new(ControlType.Group, "", kids);
    private static Part[] Times(int n, Func<int, Part> part) => Enumerable.Range(0, n).Select(part).ToArray();

    private static Part Page(string kind)
    {
        // As on a PC that has much to do.
        if (kind is "flat" or "deep" or "bars") Part.LagUs = 100;
        Part Doc(params Part[] kids) => new(ControlType.Document, "Page", kids) { At = new(0, 0, 600, 600) };
        Part Control(ControlType type) => new(type, "Send") { WorkMs = 700 };
        Part Reply(int fails = 0) => new(ControlType.Button, "Reply") { Fails = fails };
        Part Side() => new(ControlType.Group, "", new Part(ControlType.Group, "", Text("another chat")) { SlowMs = 450, At = new(0, 0, 90, 90) }) { At = new(0, 0, 90, 90) };
        Part[] Said() => Times(6, i => Text("message " + i));
        Part Chat(params Part[] kids) => new(ControlType.Group, "", kids) { At = new(100, 0, 400, 400) };
        return kind switch
        {
            "slow button" => Doc(Control(ControlType.Button)),
            "slow checkbox" => Doc(Control(ControlType.CheckBox)),
            "slow tab" => Doc(Control(ControlType.TabItem)),
            "slow menuitem" => Doc(Control(ControlType.MenuItem)),
            "quick button" => Doc(new Part(ControlType.Button, "Send")),
            "refusing button" => Doc(new Part(ControlType.Button, "Send") { Refuses = true }),
            // A page as a browser tells it: many small texts, each in a part of its own.
            "flat" => Doc(Times(12, _ => new(ControlType.Group, "", Times(50, i => Text("t" + i))) { At = new(0, 0, 600, 600) })),
            "deep" => Doc(Times(200, i => Group(Group(Group(Text("t" + i)))))),
            "bars" => Doc(new Part(ControlType.Group, "", Times(60, _ => Group(Times(9, _ => new(ControlType.Text, "menu") { At = new(10, 10, 60, 18) })))) { At = new(0, 0, 600, 60) },
                new Part(ControlType.Group, "", Group(Group(Times(5, i => Text("line " + i))))) { At = new(0, 60, 600, 540) }),
            "long list" => Doc(new Part(ControlType.List, "log", Times(600, i => new(ControlType.ListItem, "row " + i) { At = new(100, (i - 580) * 20, 400, 18) })) { At = new(100, 0, 400, 600) }),
            "wide list" => Doc(new Part(ControlType.List, "log", Times(450, i => Text("cell " + i)))),
            // Windows asks twice in one call.
            "fails" or "fails once" => Doc(Group(Reply()), Group(Reply(kind == "fails" ? int.MaxValue : 2))),
            "chat" => Doc(Chat(Said()), Side(), Side()),
            "slow chat" => Doc(Chat([.. Said(), .. Times(4, i => Group(new Part(ControlType.Group, "", Text("a picture")) { SlowMs = 900 }))])),
            "new" => new(ControlType.Window, "Window", Text("one"), Text("two")) { Empty = 1 },
            _ => throw new ArgumentException(kind),
        };
    }

    /// <summary>Runs as the other program until this one lets it go. It says when a control was used, and a line from here moves the page.</summary>
    public static int Host(string kind)
    {
        // A window of its own thread, as other programs have one, so what a control does keeps the window busy.
        var thread = new Thread(() => { var host = new Window(Page(kind)); Console.WriteLine(host.Handle); Dispatcher.Run(); }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        while (Console.ReadLine() is not null) { Part.Down -= 40; Console.WriteLine("moved"); }
        return 0;
    }

    /// <summary>What the other program told.</summary>
    private sealed class Told(Process program) : List<string>
    {
        public void Move()
        {
            program.StandardInput.WriteLine("move");
            if (!SpinWait.SpinUntil(() => { lock (this) return Remove("moved"); }, 5000)) throw new Unexpected("the page did not move");
        }
    }

    private static async Task Reads(string page, Action<Screen, Front, Told> read)
    {
        using var program = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, new[] { "--page", page }) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            var window = nint.Parse(await program.StandardOutput.ReadLineAsync() ?? throw new Unexpected("no window"));
            var told = new Told(program);
            _ = Task.Run(async () => { while (await program.StandardOutput.ReadLineAsync() is { } line) lock (told) told.Add(line); });
            await Task.Run(() => { using var screen = new Screen(); read(screen, new Front(window, program.Id, program.Id, "check.exe", "Check"), told); });
        }
        finally { program.StandardInput.Close(); if (!program.WaitForExit(3000)) program.Kill(); }
    }

    /// <summary>One element of the page.</summary>
    private sealed class Part : IRawElementProviderFragmentRoot, IInvokeProvider, IToggleProvider, ISelectionItemProvider, IExpandCollapseProvider
    {
        private static int count;
        private readonly int id = Interlocked.Increment(ref count);
        private readonly ControlType type;
        private readonly string name;
        private readonly Part[] kids;
        private Part? around;
        private Part root;
        private int place, asked, calls;
        /// <summary>Where it shows. Null: a line below the one before it, which moves with the page.</summary>
        public System.Windows.Rect? At { get; init; }
        /// <summary>How long it takes to tell what is in it, and what its work takes when it is used.</summary>
        public int SlowMs { get; init; }
        public int WorkMs { get; init; }
        /// <summary>How often it fails to say where it belongs, which ends the whole call for it, and how often it says that nothing is in it.</summary>
        public int Fails { get; init; }
        public int Empty { get; init; }
        public bool Refuses { get; init; }
        /// <summary>How long each question for what is in a part takes, in millionths of a second.</summary>
        public static int LagUs { get; set; }
        /// <summary>How far the page was moved.</summary>
        public static volatile int Down;

        public Part(ControlType type, string name, params Part[] kids)
        {
            (this.type, this.name, this.kids, root) = (type, name, kids, this);
            for (int i = 0; i < kids.Length; i++) (kids[i].around, kids[i].place) = (this, i);
        }

        public void In(Part page) { root = page; foreach (var k in kids) k.In(page); }
        public nint Window { get; set; }

        private void Use()
        {
            Console.WriteLine("used");
            if (Refuses) throw new InvalidOperationException("not now");
            Thread.Sleep(WorkMs);
        }
        public void Invoke() => Use();
        public void Toggle() => Use();
        public ToggleState ToggleState => ToggleState.Off;
        public void Select() => Use();
        public void AddToSelection() => throw new NotSupportedException();
        public void RemoveFromSelection() => throw new NotSupportedException();
        public bool IsSelected => false;
        public IRawElementProviderSimple? SelectionContainer => null;
        public void Expand() => Use();
        public void Collapse() => Use();
        public ExpandCollapseState ExpandCollapseState => ExpandCollapseState.Collapsed;

        public object? GetPropertyValue(int property) =>
            property == AutomationElementIdentifiers.ControlTypeProperty.Id ? type.Id
            : property == AutomationElementIdentifiers.NameProperty.Id ? name
            : property == AutomationElementIdentifiers.FrameworkIdProperty.Id ? "Chrome"
            : property == AutomationElementIdentifiers.IsEnabledProperty.Id || property == AutomationElementIdentifiers.IsControlElementProperty.Id ? true : null;
        public object? GetPatternProvider(int pattern) =>
            (type == ControlType.Button && pattern == InvokePatternIdentifiers.Pattern.Id) || (type == ControlType.CheckBox && pattern == TogglePatternIdentifiers.Pattern.Id)
            || (type == ControlType.TabItem && pattern == SelectionItemPatternIdentifiers.Pattern.Id) || (type == ControlType.MenuItem && pattern == ExpandCollapsePatternIdentifiers.Pattern.Id) ? this : null;
        // The calls come to the thread of the window, as in other programs.
        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider | ProviderOptions.UseComThreading;
        public IRawElementProviderSimple? HostRawElementProvider => root == this ? AutomationInteropProvider.HostProviderFromHandle(Window) : null;
        public int[]? GetRuntimeId() => root == this ? null : new[] { AutomationInteropProvider.AppendRuntimeId, id };
        public IRawElementProviderFragmentRoot FragmentRoot => ++calls > Fails ? root : throw new COMException("Catastrophic failure", unchecked((int)0x8000FFFF));
        public System.Windows.Rect BoundingRectangle => At ?? (around is null ? new(0, 0, 600, 600) : new(110, 10 + place + Down, 380, 18));
        public IRawElementProviderFragment? Navigate(NavigateDirection to)
        {
            if (to == NavigateDirection.FirstChild)
            {
                Thread.Sleep(SlowMs);
                for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalMicroseconds < LagUs; ) { }
                if (++asked <= Empty) return null;
            }
            Part? Beside(int at) => around is not null && at >= 0 && at < around.kids.Length ? around.kids[at] : null;
            return to switch
            {
                NavigateDirection.Parent => around, NavigateDirection.FirstChild => kids.FirstOrDefault(), NavigateDirection.LastChild => kids.LastOrDefault(),
                NavigateDirection.NextSibling => Beside(place + 1), NavigateDirection.PreviousSibling => Beside(place - 1), _ => null,
            };
        }
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public void SetFocus() => throw new NotSupportedException();
        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y) => null;
        public IRawElementProviderFragment? GetFocus() => null;
    }

    /// <summary>A window that never shows and answers UI Automation with the page.</summary>
    private sealed class Window : System.Windows.Forms.NativeWindow
    {
        private readonly Part page;
        public Window(Part page)
        {
            this.page = page;
            CreateHandle(new() { Caption = "Check", Width = 600, Height = 600, Style = unchecked((int)0x80000000) });
            page.Window = Handle; page.In(page);
        }
        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            const int WM_GETOBJECT = 0x003D;
            if (m.Msg == WM_GETOBJECT && (int)m.LParam == AutomationInteropProvider.RootObjectId) m.Result = AutomationInteropProvider.ReturnRawElementProvider(m.HWnd, m.WParam, m.LParam, page);
            else base.WndProc(ref m);
        }
    }
}
