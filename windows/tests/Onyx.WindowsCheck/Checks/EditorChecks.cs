using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Text;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// The message box of respond.io, an editor that says neither what it is nor how it is called, read through UI Automation by the app's own reader.
/// The page answers as Chrome 159 and the real page did on 23 December 2026.
/// </summary>
internal sealed class EditorChecks : ICheck
{
    public string Name => "editors";

    private const string Hint = Inbox.Reply, Team = Inbox.Comment;

    public async Task Run(Headless on, string folder)
    {
        await on.Story("an editor without a role is a box, its hint is its name and no text in it, one with a draft beside it is not called like it, and nothing else on the page is a box", async () =>
        {
            var page = new Part(ControlType.Document, "Inbox",
                Editor(Hint), Editor("", "I will ask"), Editor("", "", new Part(ControlType.Text, "@Noura") { Drawn = true }), Editor("Add a note", name: "Notes"),
                Editor("", "") , new Part(ControlType.Group, "", new Part(ControlType.Text, "a panel that takes the keyboard")) { Takes = true },
                new Part(ControlType.Group, "", new Part(ControlType.Text, "a part of an editor")) { Writes = true }, new Part(ControlType.Button, "Send") { Takes = true });
            await Reads(page, (screen, front) =>
            {
                var items = Scan(screen, front);
                Same(new[] { $"textarea {Hint} [{Hint}] ''", "textarea text box [] 'I will ask'", "textarea text box [] '@Noura'", "textarea Notes [none] ''", "textarea text box [] ''", "button Send [none]" },
                    items.Select(i => $"{i.Target.Role} {i.Target.Label} [{i.Target.Hint ?? "none"}]" + (i.Target.IsField ? $" '{screen.Written(i.Element, 5000)}'" : "")), "the page");
                Same(items.Select(i => i.Target), items.Select(i => screen.Current(i.Element)!), "each one read again by itself");
            });
        });

        await on.Story("the box keeps its name while text is written and taken out, and is another one when the page makes it the box for the team", async () =>
        {
            var box = Editor(Hint);
            await Reads(new Part(ControlType.Document, "Inbox", box), (screen, front) =>
            {
                string Now() => Scan(screen, front).Single() is var i ? $"{i.Target.Label} '{screen.Written(i.Element, 5000)}'" : "";
                var first = Scan(screen, front).Single();
                Same(new[] { $"{Hint} ''" }, new[] { Now() }, "empty");
                box.Become(Editor("", "yes, 15 KWD"));
                Same(new[] { $"{Hint} 'yes, 15 KWD'" }, new[] { Now() }, "written in");
                Expect(screen.Current(first.Element)?.Label == Hint, "the box from before is no longer found");
                box.Become(Editor(Hint));
                Same(new[] { $"{Hint} ''" }, new[] { Now() }, "empty again");
                box.Become(Editor(Team)); Now();
                box.Become(Editor("", "ask the doctor"));
                Same(new[] { $"{Team} 'ask the doctor'" }, new[] { Now() }, "for the team");
                Expect(Safety.Internal(Scan(screen, front).Single().Target, "Sara - Test Clinic - Inbox - respond.io"), "nobody knows that it is for the team");
            });
        });

        await on.Story("what stands in the message box is not said in the chat, and a page of notes is read", async () =>
        {
            Part Page(Part editor) => new(ControlType.Document, "Inbox", new Part(ControlType.Text, "are you open"), editor);
            foreach (var box in new[] { Editor(Hint), Editor("", "yes, until 8") })
                await Reads(Page(box), (screen, front) => Same(new[] { "Inbox", "are you open" }, screen.Words(front), "a message box"));
            await Reads(Page(Editor("", "milk and bread").Tall()), (screen, front) => Same(new[] { "Inbox", "are you open", "milk and bread" }, screen.Words(front), "a page of notes"));
        });

        // YouTube, December 2026: every title of a video is one, and none was on the list.
        await on.Story("a link in a heading is on the list, as a browser tells it, and other text is not looked into", () =>
            Reads(new Part(ControlType.Document, "Results", new Part(ControlType.Text, "Old bridges 19 minutes", new Part(ControlType.Hyperlink, "Old bridges 19 minutes")) { Aria = "heading" },
                new Part(ControlType.Text, "a comment", new Part(ControlType.Hyperlink, "in a text"))), (screen, front) =>
                Same(new[] { "link Old bridges 19 minutes" }, Scan(screen, front).Select(i => $"{i.Target.Role} {i.Target.Label}"), "the page")));

        await on.Story("T5 passes only when it saw a box with the keyboard, two chats, and what became of the letters", () =>
        {
            string Seen(params (int, int)[] looks) => Headed.Visits(looks) is var (missing, kept) ? $"{missing.Count} missing, {(kept is { } k ? k ? "kept" : "gone" : "not known")}" : "";
            Same("0 missing, kept", Seen((0, 0), (0, 5), (1, 5), (1, 0), (0, 0), (0, 5)), "there again");
            Same("0 missing, gone", Seen((0, 5), (1, 0), (0, -1), (0, 0)), "not there again");
            Same("1 missing, not known", Seen((0, 5), (1, 0), (0, -1)), "back, but not in the box");
            Same("1 missing, not known", Seen((0, 5), (1, 0)), "never back");
            Same("1 missing, not known", Seen((0, 0), (1, 0), (0, 0)), "nothing written");
            Same("2 missing, not known", Seen((0, 0), (0, 5), (0, 5)), "one chat");
            Same("3 missing, not known", Seen((0, -1), (0, -1)), "what it showed on the evening of 22 December");
            return Task.CompletedTask;
        });
    }

    private static IReadOnlyList<Item> Scan(Screen screen, Front front) => (screen.Scan(front, 5000) ?? throw new Unexpected("the window could not be read")).Items;

    /// <summary>The editor as a browser tells it: while it is empty its hint is drawn in it, and an empty line stands beside that.</summary>
    private static Part Editor(string hint, string text = "", Part? picked = null, string name = "") => new(ControlType.Group, name,
        picked is not null ? new[] { picked } : text.Length > 0 ? new[] { new Part(ControlType.Text, text) } : hint.Length > 0 ? new[] { new Part(ControlType.Text, hint) { Drawn = true }, new Part(ControlType.Text, "\n") } : Array.Empty<Part>())
        { Takes = true, Writes = true };

    /// <summary>One element of the page.</summary>
    private sealed class Part : IRawElementProviderFragmentRoot, ITextProvider, ITextRangeProvider
    {
        private static int count;
        private readonly int id = Interlocked.Increment(ref count);
        private readonly ControlType type;
        private readonly string name;
        private Part[] kids;
        private Part? around;
        private double height = 30;
        private Part root;
        /// <summary>It can have the keyboard.</summary>
        public bool Takes { get; init; }
        /// <summary>One can write in it.</summary>
        public bool Writes { get; init; }
        /// <summary>The browser draws it, or the page does not let anybody change it.</summary>
        public bool Drawn { get; init; }
        public string? Aria { get; init; }
        public nint Window { get; set; }

        public Part(ControlType type, string name, params Part[] kids) { (this.type, this.name, this.kids, root) = (type, name, kids, this); foreach (var k in kids) k.around = this; }

        public Part Tall() { height = 400; return this; }
        /// <summary>It is the same element, and other things stand in it.</summary>
        public void Become(Part other) { foreach (var k in other.kids) { k.around = this; k.In(root); } kids = other.kids; }
        public void In(Part page) { root = page; foreach (var k in kids) k.In(page); }

        public object? GetPropertyValue(int property) => property switch
        {
            30101 => Aria,
            30102 => $"readonly={(Drawn ? "true" : "false")};expanded=false",
            _ when property == AutomationElementIdentifiers.ControlTypeProperty.Id => type.Id,
            _ when property == AutomationElementIdentifiers.NameProperty.Id => name,
            _ when property == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id => Takes,
            _ when property == AutomationElementIdentifiers.FrameworkIdProperty.Id => "Chrome",
            _ when property == AutomationElementIdentifiers.IsEnabledProperty.Id || property == AutomationElementIdentifiers.IsControlElementProperty.Id => true,
            _ => null,
        };
        public object? GetPatternProvider(int pattern) => Writes && pattern == TextPatternIdentifiers.Pattern.Id ? this : null;
        public ProviderOptions ProviderOptions => ProviderOptions.ServerSideProvider;
        public IRawElementProviderSimple? HostRawElementProvider => root == this ? AutomationInteropProvider.HostProviderFromHandle(Window) : null;
        public int[]? GetRuntimeId() => root == this ? null : new[] { AutomationInteropProvider.AppendRuntimeId, id };
        public IRawElementProviderFragmentRoot FragmentRoot => root;
        public System.Windows.Rect BoundingRectangle => around is null ? new(0, 0, 600, 600) : new(10, 10 + 40 * Array.IndexOf(around.kids, this), 500, height);
        public IRawElementProviderFragment? Navigate(NavigateDirection to)
        {
            Part? Beside(int by) => around is not null && Array.IndexOf(around.kids, this) + by is var at && at >= 0 && at < around.kids.Length ? around.kids[at] : null;
            return to switch
            {
                NavigateDirection.Parent => around, NavigateDirection.FirstChild => kids.FirstOrDefault(), NavigateDirection.LastChild => kids.LastOrDefault(),
                NavigateDirection.NextSibling => Beside(1), NavigateDirection.PreviousSibling => Beside(-1), _ => null,
            };
        }
        public IRawElementProviderSimple[]? GetEmbeddedFragmentRoots() => null;
        public void SetFocus() => throw new NotSupportedException();
        public IRawElementProviderFragment? ElementProviderFromPoint(double x, double y) => null;
        public IRawElementProviderFragment? GetFocus() => null;

        // An empty editor without a hint reads as the mark for a thing that is no text.
        public string GetText(int most) => kids.Length == 0 ? "\uFFFC" : string.Concat(kids.Select(k => k.name));
        public ITextRangeProvider DocumentRange => this;
        public SupportedTextSelection SupportedTextSelection => SupportedTextSelection.Single;
        public ITextRangeProvider[] GetSelection() => throw new NotSupportedException();
        public ITextRangeProvider[] GetVisibleRanges() => throw new NotSupportedException();
        public ITextRangeProvider RangeFromChild(IRawElementProviderSimple child) => throw new NotSupportedException();
        public ITextRangeProvider RangeFromPoint(System.Windows.Point at) => throw new NotSupportedException();
        public ITextRangeProvider Clone() => this;
        public bool Compare(ITextRangeProvider range) => range == this;
        public int CompareEndpoints(TextPatternRangeEndpoint one, ITextRangeProvider range, TextPatternRangeEndpoint other) => throw new NotSupportedException();
        public void ExpandToEnclosingUnit(TextUnit unit) => throw new NotSupportedException();
        public ITextRangeProvider FindAttribute(int attribute, object value, bool backward) => throw new NotSupportedException();
        public ITextRangeProvider FindText(string text, bool backward, bool ignoreCase) => throw new NotSupportedException();
        public object GetAttributeValue(int attribute) => throw new NotSupportedException();
        public double[] GetBoundingRectangles() => throw new NotSupportedException();
        public IRawElementProviderSimple GetEnclosingElement() => this;
        public int Move(TextUnit unit, int count) => throw new NotSupportedException();
        public int MoveEndpointByUnit(TextPatternRangeEndpoint end, TextUnit unit, int count) => throw new NotSupportedException();
        public void MoveEndpointByRange(TextPatternRangeEndpoint end, ITextRangeProvider range, TextPatternRangeEndpoint other) => throw new NotSupportedException();
        public void Select() => throw new NotSupportedException();
        public void AddToSelection() => throw new NotSupportedException();
        public void RemoveFromSelection() => throw new NotSupportedException();
        public void ScrollIntoView(bool top) => throw new NotSupportedException();
        public IRawElementProviderSimple[] GetChildren() => Array.Empty<IRawElementProviderSimple>();
    }

    /// <summary>A window that never shows and answers UI Automation with the page.</summary>
    private sealed class Host : System.Windows.Forms.NativeWindow
    {
        private readonly Part page;
        public Host(Part page)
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

    private static async Task Reads(Part page, Action<Screen, Front> read)
    {
        var ready = new TaskCompletionSource<(nint Window, Dispatcher Ui)>();
        var thread = new Thread(() =>
        {
            var host = new Host(page);
            ready.SetResult((host.Handle, Dispatcher.CurrentDispatcher));
            Dispatcher.Run();
            host.DestroyHandle();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var (window, ui) = await ready.Task;
        try { await Task.Run(() => { using var screen = new Screen(); read(screen, new Front(window, Environment.ProcessId, Environment.ProcessId, "check.exe", "Check")); }); }
        finally { ui.InvokeShutdown(); }
    }
}
