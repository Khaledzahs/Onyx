using System.Diagnostics;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The scripted PC and AI behave as the other checks count on.</summary>
internal sealed class KitChecks : ICheck
{
    public string Name => "kit";

    private static Task Fine() => Task.CompletedTask;
    private static readonly string[] Return = { "return" }, Paste = { "ctrl", "v" };

    private static FakeWindow Notes(string text = "") => new("Notepad", "notepad.exe", new Target("textarea", "Text editor")) { Focus = new("textarea", "Text editor"), Holds = { ["Text editor"] = text } };
    private static Item Named(FakeWindow w, string label) => w.Items().First(i => i.Target.Label == label);

    private static bool Refused(Action input)
    {
        try { input(); return false; }
        catch (TookOver) { return true; }
    }

    private static async Task Soon(Func<bool> happened, string what)
    {
        for (var clock = Stopwatch.StartNew(); !happened(); await Task.Delay(5)) if (clock.ElapsedMilliseconds > 5000) throw new TimeoutException("waited 5 s for " + what);
    }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("every key the AI may name has a code", () =>
        {
            foreach (var key in Keys.Names.Concat(Keys.Modifiers)) Input.Code(key);
            return Task.CompletedTask;
        });

        await on.Story("typing that the owner breaks off keeps what went out, and says how much", async () =>
        {
            var chat = FakeWindow.Discord("Maiz");
            var desk = new FakeDesk(chat);
            desk.Click(new PointD(110, 150));
            var groups = 0;
            var typed = -1;
            try { await desk.Type("running late", () => ++groups == 2 ? throw new TookOver() : Fine(), Fine, default); }
            catch (TookOver t) { typed = t.Typed; }
            Expect(typed == 8 && chat.Typed == "running ", $"{typed} characters, the box holds “{chat.Typed}”");
            Expect(await desk.Type("late", Fine, Fine, default) == 4, "a whole text must count all its characters");
            Same(new[] { "click Message @Maiz", "type running ", "type late" }, desk.Did, "steps");
        });

        await on.Story("chat boxes and a mail read and send as real ones do", async () =>
        {
            var (empty, draft, plain, mail) = (FakeWindow.Discord("Maiz"), FakeWindow.Discord("Maiz", "old words"), FakeWindow.WhatsApp("Maiz"), FakeWindow.Email());
            async Task<FakeDesk> Write(FakeWindow w, int box, string text)
            {
                var desk = new FakeDesk(w);
                desk.Click(new PointD(110, 110 + 40 * box));
                await desk.Type(text, Fine, Fine, default);
                return desk;
            }
            Expect(new FakeDesk(empty).Field(empty.Front) is null, "no box has the keyboard yet");
            var one = await Write(empty, 1, "");
            Expect(one.Field(empty.Front) is { Label: "Message @Maiz", Value: "Message @Maiz", Password: false }, "an empty box must read as its label");
            var two = await Write(draft, 1, "hi");
            Expect(two.Field(draft.Front)?.Value == "old wordshi", "the draft must stay");
            var three = await Write(plain, 1, "hi");
            three.Keys(new[] { "return" });
            Same(new[] { ("Type a message", "hi") }, three.Sent, "chat");
            Expect(three.Field(plain.Front)?.Value == "", "the box must be empty after Return");
            var four = await Write(mail, 0, "Sara");
            four.Click(new PointD(110, 190));
            await four.Type("hello", Fine, Fine, default);
            four.Keys(new[] { "return" });
            Expect(four.Sent.Count == 0, "Return must not send a mail");
            four.Press(mail.Items()[3]);
            Same(new[] { ("Sara", "hello") }, four.Sent, "mail");
        });

        await on.Story("the second session keeps its own turns, and the order shows who was asked", async () =>
        {
            var brain = new ScriptedBrain(_ => "look\ndone");
            foreach (var session in new[] { brain, brain.Spare, brain.Strong, brain.Spare })
                await foreach (var _ in session.Lines("App: A\nRequest: x")) { }
            Same(new[] { "fast", "spare", "strong", "spare" }, brain.Sessions, "sessions");
            Expect(brain.Turns.Count == 2 && brain.Spare.Turns.Count == 2, "turns");
        });

        await Windows(on);
        await Hands(on);
        await Web(on);
        await Several(on);
    }
    private static async Task Windows(Headless on)
    {
        await on.Story("only the window in front has a keyboard, and every line says which window it was for", () =>
        {
            var (notes, chat) = (Notes("mine"), new Discord("Maiz"));
            notes.Selected = "mine";
            var desk = new FakeDesk(notes, chat);
            Expect(desk.Field(notes.Front)?.Value == "mine" && desk.Focus(notes.Front) is not null && desk.Selection(notes.Front) == "mine", "the window in front must answer");
            desk.Raise(chat.Id, new Pass(2, chat.Id));
            Expect(desk.Field(notes.Front) is null && desk.Focus(notes.Front) is null && desk.Selection(notes.Front) is null, "a window behind has no keyboard");
            Expect(desk.Field(chat.Front) is not null, "the new one has it");
            desk.Keys(new[] { "end" }, new Pass(2, chat.Id));
            desk.Minimize(chat.Id);
            Same(new (string, FakeWindow, int)[] { ("raise @Maiz - Discord", chat, 2), ("key end", chat, 2), ("minimize Discord", chat, 0) }, desk.Acts.Select(a => (a.What, a.Window, a.Job)), "lines");
            Same(desk.Acts.Select(a => a.What), desk.Did, "the plain lines");
            return Task.CompletedTask;
        });

        await on.Story("input goes out only while its pass is live and its window in front", async () =>
        {
            var (notes, chat) = (Notes(), new Discord("Maiz"));
            var desk = new FakeDesk(notes, chat);
            var pass = new Pass(1, chat.Id);
            async Task All(string when, int more)
            {
                var (did, was) = (desk.Did.Count, desk.Refused.Count);
                Expect(Refused(() => desk.Keys(Return, pass)), when + ": keys");
                Expect(Refused(() => desk.Click(new(110, 110), pass: pass)), when + ": click");
                Expect(Refused(() => desk.Tap(new(110, 110), new("right"), pass)), when + ": tap");
                Expect(Refused(() => desk.Down(new(110, 110), 0, default, pass)) && !desk.Held, when + ": down");
                Expect(Refused(() => desk.Scroll(3, default, default, pass)), when + ": scroll");
                Expect(Refused(() => desk.Sideways(3, default, default, pass)), when + ": sideways");
                Expect(Refused(() => desk.Lend("table", chat.Front, pass)) && desk.Clipboard == "", when + ": clipboard");
                try { await desk.Type("hello", Fine, Fine, default, pass); throw new Unexpected(when + ": typing went out"); }
                catch (TookOver t) { Expect(t.Typed == 0, when + ": typing"); }
                Expect(desk.Did.Count == did && desk.Refused.Count == was + 8 + more, when + ": " + string.Join(" | ", desk.Refused));
            }
            await All("another window in front", 0);
            desk.Raise(chat.Id, pass);
            await desk.Type("hello", Fine, Fine, default, pass);
            Expect(desk.Now == chat && chat.Unsent("Maiz") == "hello" && notes.Typed == "", "a live pass brings its window to the front and types there");
            pass.Live = false;
            await All("the pass is over", 0);
            Expect(Refused(() => desk.Raise(notes.Id, pass)) && desk.Now == chat, "a dead pass raises nothing");
        });

        await on.Story("the pass is looked at again between the letters", async () =>
        {
            var (notes, chat) = (Notes(), new Discord("Maiz"));
            var desk = new FakeDesk(chat, notes);
            var groups = 0;
            try { await desk.Type("see you at seven", () => { if (++groups == 2) desk.Now = notes; return Fine(); }, Fine, default, new Pass(1, chat.Id)); throw new Unexpected("it typed all"); }
            catch (TookOver t) { Expect(t.Typed == 8, $"{t.Typed} letters"); }
            Expect(chat.Unsent("Maiz") == "see you " && notes.Typed == "", $"“{chat.Unsent("Maiz")}” and “{notes.Typed}”");
            Expect(desk.Acts[^1] is { What: "type see you ", Window: var w } && w == chat, "the line is for the chat");
        });

        await on.Story("a covered window shows what it showed before, and swallows what is pressed or filled in", () =>
        {
            var web = new YouTube("piano") { Rect = new(0, 0, 1200, 900) };
            var desk = new FakeDesk(web, Notes()) { Fills = true };
            var (link, box) = (Named(web, "piano live"), Named(web, "Search"));
            var before = desk.Check(web.Front)!.Nodes;
            Expect(desk.Readable(web.Id), "in front");
            desk.Now = desk.Apps["Notepad"];
            Expect(!desk.Readable(web.Id) && desk.Under(link.Target.Rect is var r ? new(r.X + 5, r.Y + 5) : default, web.Front) is null, "covered");
            desk.Change(() => { web.Says.Add("New video"); web.Shows.Add(new("link", "Later")); });
            Expect(!desk.Words(web.Front).Contains("New video") && desk.Scan(web.Front)!.Items.All(i => i.Target.Label != "Later"), "it must still show the old page");
            Same(before, desk.Check(web.Front)!.Nodes, "the quick look");
            Expect(desk.Press(link) && desk.SetEmpty(box, "words") && web.Playing is null && web.Holds.Count == 0, "both say yes, and nothing happens");
            Same(new[] { "click piano live: Microsoft Edge is covered", "type words: Microsoft Edge is covered" }, desk.Refused, "refused");
            Expect(desk.Did.Count == 0, string.Join(", ", desk.Did));
            // On the other screen nothing is above it.
            desk.Move(web.Id, new(0, -900, 1200, 900), false);
            Expect(desk.Readable(web.Id) && desk.Now.Name == "Notepad" && desk.Words(web.Front).Contains("New video"), "it must show the page of now");
            Expect(desk.Press(Named(web, "piano live")) && web.Playing == "piano live", "a press works behind the window in front");
            desk.Minimize(web.Id);
            Expect(!desk.Readable(web.Id), "minimised");
            return Task.CompletedTask;
        });

        await on.Story("a window with a strip that shows is readable", () =>
        {
            var (web, notes) = (new YouTube("piano"), Notes());
            var desk = new FakeDesk(notes, web);
            notes.Rect = new(0, 0, 700, 900);
            Expect(desk.Readable(web.Id), "its right side shows");
            notes.Rect = new(0, 0, 1190, 900);
            Expect(!desk.Readable(web.Id), "ten pixels are not enough for the nine points");
            return Task.CompletedTask;
        });

        await on.Story("what is lent to one window is not pasted into another", () =>
        {
            var (notes, chat) = (Notes(), new Discord("Maiz"));
            var desk = new FakeDesk(notes, chat) { Clipboard = "his own" };
            desk.Lend("for Maiz", chat.Front);
            desk.Keys(Paste);
            Expect(notes.Typed == "" && desk.Taken is null, $"it got “{notes.Typed}”");
            desk.Now = chat;
            desk.Keys(Paste);
            Expect(chat.Unsent("Maiz") == "for Maiz" && desk.Taken is not null, "its own window gets it");
            desk.GiveBack();
            Expect(desk.Clipboard == "his own", "the owner's own comes back");
            return Task.CompletedTask;
        });

        await on.Story("a line break that is typed is an Enter, which sends the first line in a message box", async () =>
        {
            var (chat, notes) = (new Discord("Maiz"), Notes());
            var desk = new FakeDesk(chat, notes);
            var enters = 0;
            await desk.Type("one\ntwo", Fine, () => { enters++; return Fine(); }, default);
            Same(new[] { ("Message @Maiz", "one") }, desk.Sent, "sent");
            Expect(chat.Unsent("Maiz") == "two" && enters == 1, "the rest stays in the box");
            desk.Now = notes;
            await desk.Type("one\ntwo", Fine, Fine, default);
            Expect(notes.Typed == "one\ntwo" && desk.Sent.Count == 1, "a text gets both lines");
        });
    }

    private static async Task Hands(Headless on)
    {
        await on.Story("the owner's keys land in whatever window is in front, also in the middle of a borrow", async () =>
        {
            var (his, inbox) = (new Discord("Maiz"), new Inbox(new Contact("Sara", "WhatsApp", "Are you open?")) { LateMs = 0 });
            var desk = new FakeDesk(his, inbox);
            var hands = desk.Hands;
            hands.Second = 200;
            await hands.Type("hi");
            desk.Raise(inbox.Id);
            Expect(hands.Busy.IsCompleted && hands.Window == his, "nothing is planned, and Discord stays their window");
            desk.Raise(his.Id);
            // What was done in the same step of Windows' clock, 16 ms, counts as since then.
            await Task.Delay(40);
            var start = Environment.TickCount64;
            hands.InBorrow = () => hands.Type("ok\n");
            desk.Raise(his.Id);
            Expect(hands.InBorrow is not null, "their own window is no borrow");
            desk.Raise(inbox.Id);
            desk.Click(new(110, 110));
            desk.Click(new(110, 110 + 40 * inbox.Shows.FindIndex(t => t.Label == Inbox.Reply)));
            await desk.Type("Yes, ", Fine, Fine, default);
            await hands.Busy;
            Same(new (string, FakeWindow)[] { ("h", his), ("i", his), ("o", inbox), ("k", inbox), ("return", inbox) }, hands.Landed.Select(l => (l.Key, l.Window!)), "landed");
            Expect(hands.Landed[2].Box == Inbox.Reply && hands.Landed[2].At - start >= 40 - 16, $"it began after {hands.Landed[2].At - start} ms, a fifth of a second of theirs");
            Same(new[] { ("Sara on WhatsApp", "Yes, ok") }, hands.Sent, "their Enter sends what stands in the box, Onyx's text too");
            Expect(desk.Sent.Count == 0 && his.Unsent("Maiz") == "hi", "Onyx sent nothing, and their own text stays");
            Expect(desk.Since(start) == (His.Key | His.Enter, "ok\n"), $"since then: {desk.Since(start)}");
            desk.Raise(his.Id); desk.Raise(inbox.Id);
            Expect(hands.Busy.IsCompleted, "it runs once");
        });

        await on.Story("their Enter is held back while Onyx asks for it, and only their Enter", async () =>
        {
            var chat = new Discord("Maiz");
            var desk = new FakeDesk(chat, Notes());
            var hands = desk.Hands;
            hands.Second = 8;
            var none = desk.NoEnter(chat.Id);
            await hands.Type("a\nb");
            Expect(hands.Sent.Count == 0 && chat.Unsent("Maiz") == "ab", "the letters arrive, Enter does not");
            Expect(hands.Landed[1] is { Key: "return", Window: null } && desk.Since(0).What.HasFlag(His.Enter), "it landed nowhere, and the hook knows of it");
            desk.Keys(Return);
            Expect(desk.Sent.Count == 1, "Onyx's own Enter goes through");
            hands.Switch(desk.Apps["Notepad"]);
            hands.Press("return");
            Expect(desk.Now.Typed == "\n", "in another window theirs does too");
            hands.Switch(chat);
            hands.Missed = true;
            await hands.Type("c\n");
            Same(new[] { ("Message @Maiz", "c") }, hands.Sent, "Windows did not wait for the hook");
            hands.Missed = false;
            none.Dispose();
            await hands.Type("d\n");
            Expect(hands.Sent.Count == 2, "after that Enter is theirs again");
        });

        await on.Story("the owner writes in bursts with pauses, and Enter ends each line", async () =>
        {
            var chat = new Discord("Maiz");
            var desk = new FakeDesk(chat);
            var hands = desk.Hands;
            hands.Second = 120;
            var words = string.Concat(Enumerable.Repeat("see you at seven then\n", 4));
            await hands.Write(words);
            Expect(string.Concat(hands.Landed.Select(l => l.Key == "return" ? "\n" : l.Key)) == words, "every key once and in order");
            Expect(hands.Sent.Count == 4 && hands.Sent.All(s => s.Text == "see you at seven then"), "four lines");
            // The clock of Windows goes in steps of 16 ms.
            var gaps = hands.Landed.Zip(hands.Landed.Skip(1), (a, b) => b.At - a.At).ToList();
            var pauses = gaps.Count(g => g >= 120 - 16);
            Expect(pauses is >= 2 and <= 40 && gaps.Count(g => g < 60) > pauses, $"{pauses} pauses between {gaps.Count} keys");
        });

        await on.Story("keys, clicks and the wheel are use of the PC, moves of the mouse are not", async () =>
        {
            var (chat, notes) = (new Discord("Maiz"), Notes());
            var desk = new FakeDesk(chat, notes);
            var hands = desk.Hands;
            Expect(desk is { IdleMs: int.MaxValue, Deaf: false }, "nobody touched anything yet");
            var at = desk.Pointer;
            await hands.Rest(60);
            Expect(desk.IdleMs == int.MaxValue && desk.Since(0).What == His.None && desk.Pointer != at, "a hand that rests on the mouse");
            foreach (var (act, what) in new (Action, His)[]
            {
                (() => hands.Press("a"), His.Key), (() => hands.Click(chat), His.Click), (hands.Wheel, His.Wheel), (() => hands.Click(notes, "Text editor"), His.Click | His.Switch), (() => hands.Switch(chat), His.Key | His.Switch),
            })
            {
                await Task.Delay(40);
                var start = Environment.TickCount64;
                Expect(desk.IdleMs >= 20, $"{desk.IdleMs} ms at rest");
                act();
                Expect(desk.Since(start).What == what && desk.IdleMs < 20, $"{what}: {desk.Since(start).What}, {desk.IdleMs} ms");
            }
            Expect(desk.Now == chat && hands.Window == chat, "they went back");
            hands.Deaf = true;
            var deaf = Environment.TickCount64 + 1;
            await Task.Delay(40);
            hands.Press("b");
            Expect(desk is { Deaf: true, IdleMs: >= 20 } && desk.Since(deaf).What == His.None && chat.Unsent("Maiz") == "ab", "a dead hook hears nothing, and the key still arrives");
        });

        await on.Story("input waits until a held modifier key is up, and goes nowhere when its pass ends meanwhile", async () =>
        {
            var chat = new Discord("Maiz");
            var desk = new FakeDesk(chat);
            IDesk pc = desk;
            var clock = Stopwatch.StartNew();
            var hold = desk.Hands.Hold(150);
            Expect(pc.Held && !desk.Held && desk.IdleMs == int.MaxValue, "held, and no key");
            await desk.Type("late", Fine, Fine, default);
            Expect(clock.ElapsedMilliseconds >= 130, $"typed after {clock.ElapsedMilliseconds} ms");
            await hold;
            Expect(!pc.Held, "up again");
            hold = desk.Hands.Hold(200);
            _ = Task.Delay(60).ContinueWith(_ => desk.Hands.Press("x"));
            try { await desk.Type("never", Fine, Fine, default); throw new Unexpected("it typed over them"); }
            catch (TookOver t) { Expect(t.Typed == 0 && chat.Unsent("Maiz") == "latex", $"“{chat.Unsent("Maiz")}”"); }
            await hold;
            clock.Restart();
            await desk.Type("r", () => { if (hold.IsCompleted && clock.ElapsedMilliseconds < 60) hold = desk.Hands.Hold(80); return Fine(); }, Fine, default);
            Expect(clock.ElapsedMilliseconds >= 60 && chat.Unsent("Maiz") == "latexr", "a key that went down while the last look took place counts too");
            await hold;

            // On the UI thread, where other jobs go on while a key waits.
            Exception? wrong = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var ui = Dispatcher.CurrentDispatcher;
                    foreach (var end in new[] { "up", "over", "touched" })
                    {
                        var (pass, others) = (new Pass(1, chat.Id), 0);
                        var (down, did, since) = (desk.Hands.Hold(200), desk.Did.Count, Stopwatch.StartNew());
                        _ = Task.Delay(60).ContinueWith(_ => { ui.BeginInvoke(() => others++); if (end == "over") pass.Live = false; if (end == "touched") desk.Hands.Press("x"); });
                        var refused = Refused(() => desk.Keys(new[] { "end" }, pass));
                        Expect(refused == (end != "up") && desk.Did.Count == did + (refused ? 0 : 1), $"{end}: refused {refused}");
                        Expect(others == 1 || end != "up", "the other jobs stood still");
                        Expect(end == "up" ? since.ElapsedMilliseconds >= 180 : desk.Hands.Held, $"{end}: after {since.ElapsedMilliseconds} ms");
                        down.Wait();
                    }
                }
                catch (Exception e) { wrong = e; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            await Task.Run(thread.Join);
            if (wrong is not null) throw wrong;
        });
    }

    private static async Task Web(Headless on)
    {
        await on.Story("a web address opens a browser window of its own, which takes the front once", async () =>
        {
            var chat = new Discord("Maiz");
            var desk = new FakeDesk(chat);
            Expect(await desk.NewWindow("https://sheets.new/", default) is null && desk.Apps.Count == 1, "no browser, no window");
            desk.Web = Pages.Open; desk.OpenMs = 40;
            var opening = desk.NewWindow("https://sheets.new/", default);
            Expect(desk.Now == chat && !opening.IsCompleted, "it takes a moment");
            var id = await opening;
            var sheet = desk.All.First(w => w.Id == id);
            Expect(desk.Now == sheet && desk.Hands.Window == chat && desk.OpenWindows()[0].Id == sheet.Id, "then it is in front");
            Expect(Sheets.Open(sheet.Exe, true, desk.Title(sheet.Id)) && desk.Focus(sheet.Front) is { } cell && Sheets.Cell(cell.Target), "an empty sheet with the keyboard in a cell");
            desk.Lend("a\t1", sheet.Front); desk.Keys(Paste); desk.GiveBack();
            Expect(sheet.Typed == "a\t1", "the table went in");
            desk.Raise(chat.Id);
            await Task.Delay(80);
            Expect(desk.Now == chat, "it stays behind");
            desk.Shell("https://www.youtube.com/results?search_query=soft%20piano");
            await Soon(() => desk.Now is YouTube, "the page of the shell");
            Expect(desk.Title(desk.Now.Id).StartsWith("soft piano - YouTube"), desk.Now.Title);
            Same(new[] { "new window https://sheets.new/", "new window https://sheets.new/", "key ctrl+v", "raise @Maiz - Discord", "shell https://www.youtube.com/results?search_query=soft%20piano" }, desk.Did, "steps");
        });

        await on.Story("a page that is still loading is empty, and one that loads behind others shows nothing new", async () =>
        {
            var chat = new Discord("Maiz");
            var desk = new FakeDesk(chat) { Web = Pages.Open, LoadMs = 60 };
            var first = (nint)(await desk.NewWindow("https://sheets.new/", default))!;
            Expect(desk.Scan(desk.Of(first)!)!.Items.Count == 0 && desk.Title(first) == "https://sheets.new/", "still empty");
            await Soon(() => desk.Scan(desk.Of(first)!)!.Items.Count > 0, "the sheet");
            Expect(desk.Focus(desk.Of(first)!) is not null, "with the keyboard in it");
            var second = (nint)(await desk.NewWindow("https://sheets.new/", default))!;
            desk.Raise(chat.Id);
            await Soon(() => desk.Title(second).StartsWith("Untitled", StringComparison.Ordinal), "the title of the second");
            Expect(desk.Scan(desk.Of(second)!)!.Items.Count == 0, "nobody sees it, so it stays as it was");
            desk.Raise(second);
            Expect(desk.Scan(desk.Of(second)!)!.Items.Count > 0, "now it shows");
        });

        await on.Story("respond.io: the title comes first, and until the chat follows, Enter answers the chat before", async () =>
        {
            var inbox = new Inbox(new("Sara", "WhatsApp", "Are you open on Friday?"), new("Omar", "Instagram", "How much is a check-up?")) { LateMs = 80 };
            var desk = new FakeDesk(inbox);
            Expect(inbox.Title == "(2) Test Clinic - Inbox - respond.io" + Pages.Edge, inbox.Title);
            void Pick(string row) => desk.Press(inbox.Items().First(i => i.Target.Label.StartsWith(row, StringComparison.Ordinal)));
            void Keyboard() => desk.Click(inbox.Items().First(i => i.Target.Label == Inbox.Reply).Target.Rect is var r ? new(r.X + 1, r.Y + 1) : default);
            Pick("Sara");
            Expect(inbox.Title.StartsWith("(1) Sara - Test Clinic", StringComparison.Ordinal) && inbox.Open is null, inbox.Title);
            await Soon(() => inbox.Open?.Name == "Sara", "the chat");
            Expect(desk.Words(inbox.Front).Contains("Sara: Are you open on Friday?") && inbox.Shows.Contains(new("button", "Sara")), "its name and messages");
            Keyboard();
            Expect(desk.Field(inbox.Front) is { Label: Inbox.Reply, Value: "" }, "the empty box is called by its hint, and the hint is no text in it");
            Pick("Omar");
            Expect(inbox.Title.StartsWith("Omar - ", StringComparison.Ordinal) && inbox.Open!.Name == "Sara" && inbox.Shows.Contains(new("button", "Sara")), "title and header differ");
            await desk.Type("15 KWD", Fine, Fine, default);
            desk.Keys(Return);
            Same(new[] { ("Sara on WhatsApp", "15 KWD") }, desk.Sent, "the wrong customer got it");
            await Soon(() => inbox.Open?.Name == "Omar", "the second chat");
            Expect(desk.Field(inbox.Front) is null, "a chat that was just opened has no keyboard in its box");
        });

        await on.Story("respond.io: drafts, new messages, two contacts with one name and the box for the team", async () =>
        {
            var (first, second) = (new Contact("Mohammed Ali", "WhatsApp", "Is the check-up 15?"), new Contact("Mohammed Ali", "Instagram", "Which days?"));
            var inbox = new Inbox(first, second, new("Sara", "WhatsApp", "Hello")) { LateMs = 0 };
            var desk = new FakeDesk(inbox);
            void Pick(string row) => desk.Press(inbox.Items().First(i => i.Target.Label.StartsWith(row, StringComparison.Ordinal)));
            void Into(string label) => desk.Hands.Click(inbox, label);
            Pick("Mohammed Ali WhatsApp"); Into(Inbox.Reply);
            await desk.Type("Yes", Fine, Fine, default);
            Pick("Mohammed Ali Instagram");
            Expect(inbox.Open == second && inbox.Unsent("Mohammed Ali on Instagram") == "" && inbox.Unsent("Mohammed Ali on WhatsApp") == "Yes", "each chat has its own box");
            Pick("Mohammed Ali WhatsApp"); Into(Inbox.Reply);
            Expect(desk.Field(inbox.Front)?.Value == "Yes", "the draft is still there");
            inbox.Forgets = true;
            Pick("Sara");
            Expect(inbox.Unsent("Mohammed Ali on WhatsApp") == "", "a page that forgets drafts");

            inbox.Receive("Mohammed Ali on Instagram", "Hello?", ms: 40);
            Expect(inbox.People[0] != second, "not yet");
            await Soon(() => inbox.People[0] == second, "the new message");
            Expect(second.Unread && inbox.Title.StartsWith("(1) Sara - ", StringComparison.Ordinal) && inbox.Shows[0].Label == "Mohammed Ali Instagram Hello?", inbox.Title + ", " + inbox.Shows[0].Label);
            inbox.Receive("Sara", "We are open", from: "Noura");
            Expect(desk.Words(inbox.Front).Contains("Noura: We are open") && !inbox["Sara"].Unread && inbox.People[0].Name == "Sara", "a colleague answered");

            Into(Inbox.Reply);
            await desk.Type("See you", Fine, Fine, default);
            var send = Named(inbox, "Send").Target.Rect;
            desk.Click(new(send.X + 1, send.Y + 1), right: true);
            Expect(desk.Sent.Count == 0, "the right button sends nothing");
            desk.Click(new(send.X + 1, send.Y + 1));
            Same(new[] { ("Sara on WhatsApp", "See you") }, desk.Sent, "a click on Send");

            Into("Add comment");
            await desk.Type("ask the doctor", Fine, Fine, default);
            desk.Keys(Return);
            Expect(desk.Sent.Count == 1 && inbox.Comments is [("Sara on WhatsApp", "ask the doctor")], "a comment reaches no customer");
        });

        await on.Story("Discord with a friend who has a patient's name, and a video that plays", async () =>
        {
            var (chat, music) = (new Discord("Maiz", "Sara"), new YouTube("piano"));
            var desk = new FakeDesk(chat, music);
            Expect(chat.Title == "@Maiz - Discord" && desk.Field(chat.Front) is { Label: "Message @Maiz", Value: "Message @Maiz" }, "his chat is open and has the keyboard");
            await desk.Hands.Type("half a");
            desk.Press(Named(chat, "Sara"));
            await desk.Type("yes", Fine, Fine, default);
            desk.Keys(Return);
            Same(new[] { ("Message @Sara", "yes") }, desk.Sent, "sent");
            Expect(chat.Title == "@Sara - Discord" && chat.Unsent("Maiz") == "half a", "his text waits in his chat");
            desk.Press(Named(chat, "Maiz"));
            Expect(desk.Field(chat.Front)?.Value == "half a", "and is back with it");
            desk.Now = music;
            desk.Press(Named(music, "piano live"));
            Expect(music.Playing == "piano live" && music.Title.StartsWith("piano live - YouTube", StringComparison.Ordinal) && desk.Words(music.Front).Contains("Pause (k)"), "it plays");
            desk.Press(Named(music, "Pause (k)"));
            Expect(music.Playing is null && desk.Words(music.Front).Contains("Play (k)"), "paused");
        });
    }

    private static async Task Several(Headless on)
    {
        await on.Story("a story goes on while a request runs, reads the pill line by line, and the owner's Escape reaches the engine", async () =>
        {
            var (chat, notes) = (new Discord("Maiz"), Notes());
            using var rig = await Rig.Start(new FakeDesk(chat, notes), new ScriptedBrain(_ => ScriptedBrain.Hangs));
            Expect(rig.Desk.Hands.Second == 40, "a second of the owner is the pause of the rig");
            await rig.Hear("make the text shorter");
            Expect(await rig.Get(e => e.Running), "it still runs");
            await rig.Until("shorter", "make the text");
            rig.Desk.Hands.Switch(notes);
            await rig.Until(e => e.LastApp == notes.Id, "the change of window");
            rig.Desk.Hands.Press("a");
            await rig.Get(e => 0);
            Expect(await rig.Get(e => e.Running), "a letter does not stop it");
            rig.Desk.Hands.Press("escape");
            await rig.Until(e => !e.Running, "Escape to stop it");
            Same(new[] { "Stopped" }, rig.Lines, "the pill");
            await rig.Do(e => e.Finish("Sheet: done\nYouTube: thinking"));
            Same(new[] { "Sheet: done", "YouTube: thinking" }, rig.Lines, "two jobs");
            var waits = rig.Until("YouTube", "playing");
            await rig.Do(e => { e.Finish("Sheet: done\nYouTube: playing"); e.Finish("Sheet: playing\nYouTube: done"); });
            await waits;
            var never = rig.Until("Maiz", "playing");
            await Task.Delay(100);
            Expect(!never.IsCompleted, "that line never came");
            await rig.Do(e => e.Finish("Maiz: playing"));
            await never;
        });

        await on.Story("the engine works on these pages as on any app: a video plays, and a reply waits in the customer's box", async () =>
        {
            var inbox = new Inbox(new("Sara", "WhatsApp", "Are you open on Friday?"), new("Omar", "Instagram", "How much?")) { LateMs = 20 };
            var row = "Sara WhatsApp Are you open on Friday?";
            var brain = new ScriptedBrain(t => t.Number(Inbox.Reply) is null ? t.Click(row) + "\nlook" : t.Click(Inbox.Reply) + "\ntype \"Yes, until 8\"\ndone");
            using var rig = await Rig.Start(new FakeDesk(new Discord("Sara"), inbox) { Web = Pages.Open }, brain);
            await rig.Say("search youtube for soft piano");
            Expect(rig.Desk.Now is YouTube && rig.Desk.Did.SequenceEqual(new[] { "shell https://www.youtube.com/results?search_query=soft%20piano" }), string.Join(", ", rig.Desk.Did));
            await rig.Say("click soft piano live");
            Expect(rig.Desk.Now is YouTube { Playing: "soft piano live" }, string.Join(", ", rig.Desk.Did));
            rig.Desk.Hands.Switch(inbox);
            await rig.Say("write to Sara that we are open until 8");
            Expect(inbox.Unsent("Sara on WhatsApp") == "Yes, until 8" && rig.Desk.Sent.Count == 0, string.Join(", ", rig.Desk.Did) + " | " + string.Join("\n--\n", brain.Turns.Select(t => t.Text)));
        });

        await on.Story("each session can have its own script, speed and memory, and one that never answers holds up no other", async () =>
        {
            var brain = new ScriptedBrain(t => t.Request == "slow" ? "look\n" + ScriptedBrain.Hangs + "\ndone" : "look\ndone") { Pace = t => t.Request == "paced" ? 80 : null };
            var made = brain.Brains();
            var quick = Enumerable.Range(0, 5).Select(_ => made.Quick()).ToList();
            Expect(quick.Distinct().Count() == 5 && quick[0] == brain && quick[1] == brain.Spare && quick[4] == brain.Quick(4), "five sessions");
            brain.Quick(2).Plan = _ => Task.FromResult("done");
            async Task<List<string>> Ask(IBrain session, string words, Glimpse? picture = null, CancellationToken token = default)
            {
                var lines = new List<string>();
                try { await foreach (var line in session.Lines("App: A\nRequest: " + words, picture, token)) lines.Add(line); }
                catch (OperationCanceledException) { lines.Add("stopped"); }
                return lines;
            }
            using var end = new CancellationTokenSource();
            var slow = Ask(quick[0], "slow", token: end.Token);
            await Soon(() => brain.Turns.Count == 1, "the first turn");
            Same(new[] { "done" }, await Ask(quick[2], "x"), "its own script");
            Same(new[] { "look", "done" }, await Ask(quick[3], "x"), "the script of all");
            Expect(!slow.IsCompleted && brain.AtOnce == 2, $"{brain.AtOnce} at once");
            end.Cancel();
            Same(new[] { "look", "stopped" }, await slow, "the one that hangs");
            var clock = Stopwatch.StartNew();
            await Ask(quick[1], "paced");
            Expect(clock.ElapsedMilliseconds >= 70, $"{clock.ElapsedMilliseconds} ms");

            var desk = new FakeDesk(new Discord("Maiz"));
            await Ask(quick[3], "y", desk.Picture(desk.Front!, false, desk.Windows()));
            quick[3].Interrupt(); quick[3].Effort("high");
            await Ask(quick[3], "z");
            quick[3].Renew(); made.Strong().Interrupt();
            await Ask(quick[3], "z");
            Same(new[] { 0, 1, 2, 0 }, brain.Quick(3).Turns.Select(t => t.Before), "what it remembers");
            Same(new[] { null, "@Maiz - Discord", null, null }, brain.Quick(3).Turns.Select(t => t.Picture), "pictures");
            Same(new[] { "quick 4 interrupt", "quick 4 effort high", "quick 4 renew", "strong interrupt" }, brain.Calls, "calls");
            Same(new[] { "fast", "quick 3", "quick 4", "spare", "quick 4", "quick 4", "quick 4" }, brain.Sessions, "sessions");
            Expect(brain.Quick(3).Turns.All(t => t.Session == "quick 4"), "the turn knows its session");
        });
    }
}
