using System.IO;
using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The floor beside an owner who goes on: whose window is in front, whose chat a text goes into, and what is new in a chat. The letters are those of the findings.</summary>
internal sealed partial class MultiChecks
{
    private static readonly (string, string)[] None = Array.Empty<(string, string)>();
    private const string Lift = "the lift works", Nine = "the scan room opens at nine";

    private static async Task Floors(Headless on)
    {
        await Waits(on);
        await Tables(on);
        await Fronts(on);
        await Elsewhere(on);
        await News(on);
        await Prepared(on);
    }

    /// <summary>The same story in several ways, each on a PC of its own and all at the same time. It tells every way that went wrong.</summary>
    private static Task Each<T>(Headless on, string name, IEnumerable<T> ways, Func<T, (FakeDesk Desk, ScriptedBrain Brain, Func<Rig, Task> Tale)> story, Limits? limits = null) =>
        Environment.GetEnvironmentVariable("MULTI_ONLY") is { } only && !only.Split('|').Any(name.Contains) ? Task.CompletedTask : on.Story(name, async () =>
    {
        var wrong = (await Task.WhenAll(ways.Select(async way =>
        {
            var (desk, brain, tale) = story(way);
            using var rig = await Rig.Start(desk, brain, limits: limits ?? Slow);
            try { await tale(rig); return ""; }
            catch (Exception e)
            {
                return $"{way}: {(e is Unexpected or TimeoutException ? e.Message : e.ToString())}; did: {string.Join(" | ", desk.Acts.TakeLast(40).Select(a => $"{a.What.ReplaceLineEndings("/")} [{a.Window.Name}]"))}; told: {string.Join(" | ", rig.Told)}; last turn: "
                    + (All(brain).LastOrDefault() is { } t ? Steps(t).ReplaceLineEndings("/") : "none");
            }
        }))).Where(w => w.Length > 0).ToList();
        Expect(wrong.Count == 0, $"{wrong.Count} went wrong\n   " + string.Join("\n   ", wrong));
    });

    /// <summary>What the AI hears that it did for this request.</summary>
    private static string Steps(Turn t) => t.Text.IndexOf("\nSteps already done", StringComparison.Ordinal) is >= 0 and var at ? t.Text[at..(t.Text.IndexOf("\nNow:", at, StringComparison.Ordinal) is > 0 and var end ? end : t.Text.Length)] : "";
    /// <summary>One short line of their own, sent.</summary>
    private static void Line(Rig rig) { rig.Desk.Hands.Press("m"); rig.Desk.Hands.Press("return"); }
    private static Target RowOf(ChatWindow w, string who) => w.Shows.First(t => t.Role == "row" && t.Label.StartsWith(who, StringComparison.Ordinal));

    /// <summary>An AI that writes one message in WhatsApp, and does the same again whatever it hears, until the message went out.</summary>
    private static string Wa(Turn t, string who, string text) => !t.In("WhatsApp") ? "open WhatsApp\nlook" : Steps(t).Contains("pressed return") ? $"say \"Told {who}.\"\ndone"
        : t.Has($"it holds \"{text}\"") ? $"key return\nsay \"Told {who}.\"\ndone" : $"click {Row(t, who)}\ntype 0 \"{WhatsApp.Write}\" \"{text}\"\nkey return\nsay \"Told {who}.\"\ndone";
    private static FakeDesk Pc(FakeWindow front, params FakeWindow[] more) => new(new[] { front }.Concat(more).ToArray()) { Web = Pages.Open };
    private static FakeWindow Excel()
    {
        var excel = new FakeWindow("Excel", "EXCEL.EXE", new Target("button", "Bold"), new Target("field", "Cell")) { Title = "wards.xlsx - Excel" };
        excel.Focus = excel.Shows[1];
        return excel;
    }

    // ---- waiting for their pause -------------------------------------------------------------------------------

    private static async Task Waits(Headless on)
    {
        // B1. Counted, not timed: what makes the engine's thread late is how often it asks.
        var wa = new WhatsApp("Hala", "Fahad"); var pc = Pc(new Discord("Tariq"), wa);
        await Story(on, "B1: a job that waits for the owner's pause asks for it once in 20 ms, however long they type", pc, new ScriptedBrain(t => Wa(t, "Fahad", Lift)), async rig =>
        {
            await rig.Hear("tell Fahad on WhatsApp the lift works"); Line(rig);
            // They type on until it waits. After one line alone a slow start of the job would find their pause over.
            await rig.Until(_ => { pc.Hands.Press("m"); return rig.Lines.Contains("Waiting for a pause"); }, "the job to wait");
            var (from, asked) = (Environment.TickCount64, pc.Hands.Asked);
            for (var n = 0; n < 40; n++) { pc.Hands.Press("m"); await Task.Delay(50); }
            var (took, times) = (Environment.TickCount64 - from, pc.Hands.Asked - asked);
            // Every turn asks at most three times, and the letters are 20 ms apart at least.
            Expect(times <= 3 * (took / 20 + 1), $"asked {times} times in {took} ms");
            pc.Hands.Press("return"); await rig.Idle();
            Same(new[] { ("Fahad", Lift) }, pc.Sent, "sent");
        });

        // J3: a letter of theirs lands in the draft, the AI writes no more, and Windows refuses input while the letter is taken out.
        var desk = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out _);
        var (silent, refused) = (false, false);
        await Story(on, "J3: the next request gets the PC although Windows refused a key while a failed job was tidied up", desk, new ScriptedBrain(t =>
            t.Request.Contains("Maiz") ? Friend(t, "Maiz", "I'm late") : Answers(t, false, "Omar").Replace("say \"Answered 1\"\ndone", ScriptedBrain.Hangs)), async rig =>
        {
            desk.On = did =>
            {
                if (did.StartsWith("type ok Omar") && !silent) { silent = true; desk.Hands.Press("h"); }
                if (did == "key ctrl+a" && silent && !refused) { refused = true; throw new OnyxError("Windows refused the input event."); }
            };
            await rig.Hear(Ask); desk.Hands.Press("x"); desk.Hands.Press("return");
            await rig.Until(e => !e.Running, "the job to end", 40);
            desk.On = null;
            Expect(refused, "the refusal never came, so the story proves nothing");
            await rig.Hear("tell Maiz I'm late");
            await rig.Until(_ => desk.Sent.Count == 1, "Maiz to be told");
        }, Slow with { NoAnswerMs = 1500 });

        await Each(on, "in front of an administrator's window Windows lets nothing, so the job says so and asks seldom, and goes on once they leave", new[] { "" }, _ =>
        {
            FakeWindow admin = new("Registry Editor", "regedit.exe"), note = new("Notepad", "notepad.exe"); var wa = new WhatsApp("Hala", "Fahad");
            var pc = Pc(admin, wa, note); pc.Admin.Add(admin.Id);
            var tries = new List<long>();
            return (pc, new ScriptedBrain(t => Wa(t, "Fahad", Lift)), async rig =>
            {
                pc.On = did =>
                {
                    if (did.StartsWith("raise", StringComparison.Ordinal)) pc.Refuses = 1;
                    if (did == "raise " + wa.Title) tries.Add(Environment.TickCount64);
                };
                await rig.Hear("tell Fahad on WhatsApp the lift works"); Line(rig);
                await rig.Until(_ => tries.Count > 0, "the first try");
                await Task.Delay(4000);
                Expect(tries.Count == 1, $"it tried {tries.Count} times in four seconds");
                Expect(rig.Lines.Contains("Waiting: Windows keeps Registry Editor in front"), "the pill says " + string.Join(", ", rig.Lines));
                (pc.On, pc.Refuses) = (null, 0);
                pc.Hands.Click(note);
                var left = Environment.TickCount64;
                await rig.Until(_ => pc.Now == wa, "its turn");
                Console.WriteLine($"     its turn came {Environment.TickCount64 - left} ms after they left, with a pause of {Slow.PauseMs}");
                await rig.Idle();
                Same(new[] { ("Fahad", Lift) }, pc.Sent, "sent");
                Expect(pc.Now == note, pc.Now.Name + " is in front");
            });
        });

        // Rule 8.
        await Each(on, "with a dead hook nobody knows what the owner does, so nothing happens until it is back", new[] { "it died after their last key", "it died before they spoke" }, way =>
        {
            var pc = Pc(new Discord("Tariq"), new WhatsApp("Hala", "Fahad"));
            return (pc, new ScriptedBrain(t => Wa(t, "Fahad", Lift)), async rig =>
            {
                if (way.Contains("before")) pc.Hands.Deaf = true;
                await rig.Hear("tell Fahad on WhatsApp the lift works"); Line(rig); pc.Hands.Deaf = true;
                await Task.Delay(8 * Slow.PauseMs);
                Expect(pc.Did.Count == 0, "blindly: " + string.Join(", ", pc.Did));
                pc.Hands.Deaf = false; await rig.Idle();
                Same(new[] { ("Fahad", Lift) }, pc.Sent, "sent");
            });
        });
    }

    /// <summary>What a table that is on its way needs: their own copied text back, and time.</summary>
    private static async Task Tables(Headless on)
    {
        const string copied = "invoice 7741";
        var stuck = Pc(new Discord("Tariq")); (stuck.Clipboard, stuck.PasteMs) = (copied, 60_000);
        await Story(on, "what they copied is back when a job ends whose table no app took", stuck, new ScriptedBrain(Sheet), async rig =>
        {
            await rig.Hear("make a sheet of the nurses' shifts"); Line(rig);
            await rig.Until(_ => stuck.Did.Contains("key ctrl+v"), "the paste");
            Expect(stuck.Clipboard != copied, "the table was never on the clipboard, so the story proves nothing");
            await rig.Hear("stop");
            // A paste that nobody takes gives it back by itself after ten seconds.
            await rig.Until(_ => stuck.Clipboard == copied, "their own text to be back", 6);
        });

        var cell = new Target("cell", "A1");
        var calc = new FakeWindow("Calc", "soffice.bin", cell) { Title = "Untitled 1 - LibreOffice Calc", Focus = cell };
        var slow = Pc(new Discord("Tariq"), calc); slow.TypeMs = 100;
        var table = string.Join("\\n", Enumerable.Repeat("night nurse\\tsurgery ward", 12));
        await Story(on, "a table that is typed into a slow program has time by its length", slow, new ScriptedBrain(t => t.In("Calc") ? $"fill \"{table}\"\nsay \"Made it.\"\ndone" : "open Calc\nlook"), async rig =>
        {
            await Beside(rig, "make a table of the nurses' shifts");
            Same(Regex.Unescape(table), calc.Typed, $"told “{rig.Told.LastOrDefault().Text}”, the table");
        }, Slow with { StepMs = 1500 });
    }

    // ---- whose window is in front ------------------------------------------------------------------------------

    private static async Task Fronts(Headless on)
    {
        // H2, B7: an app or a page comes up right after something of theirs in their own window.
        await Each(on, "H2, B7: what they do in their own window while the job's is on its way does not leave them in the job's",
            new[] { "app, click", "app, key", "app, click, hands still before", "page, click", "page, key", "page, click, hands still before", "page, key, hands still before" }, way =>
        {
            var (app, click) = (way.StartsWith("app"), way.Contains("click"));
            var excel = Excel(); var inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var pc = Pc(excel, new WhatsApp("Hala", "Fahad"));
            pc.Web = _ => inbox; pc.AppMs = pc.OpenMs = 120;
            var did = false;
            pc.On = what =>
            {
                if (did || !(what.StartsWith("open ") || what.StartsWith("new window") || what.StartsWith("shell "))) return;
                did = true;
                _ = Task.Delay(60).ContinueWith(_ => { if (click) pc.Hands.Click(excel, "Cell"); else pc.Hands.Press("1"); });
            };
            return (pc, new ScriptedBrain(async t => { await Task.Delay(260); return app ? Wa(t, "Fahad", Lift) : Answers(t, true, "Omar"); }), async rig =>
            {
                await rig.Hear(app ? "tell Fahad on WhatsApp the lift works" : Ask);
                if (!way.Contains("still")) pc.Hands.Press("7");
                await rig.Until(_ => did, "the window to be opened"); await Task.Delay(300);
                await pc.Hands.Type("450\n"); await rig.Idle();
                // The app is up for a moment before anybody can give their window back. A key can fall into it then, but no Enter.
                Same(None, pc.Hands.Sent, "their Enter sent");
                Expect(pc.Hands.Landed.Count(l => l.Window is not null && l.Window != excel) <= 1, "their keys: " + string.Join(", ", pc.Hands.Landed.Select(l => l.Key + " in " + (l.Window?.Name ?? "none"))));
                Expect(pc.Now == excel, pc.Now.Title + " is in front");
                Same(new[] { app ? ("Fahad", Lift) : ("Omar on WhatsApp", Reply("Omar")) }, pc.Sent, "sent");
            });
        });

        // The same with an app that is up only after its step gave up, or after stop.
        await Each(on, "B7: an app that comes up when its step has ended already does not stay in front of theirs",
            new[] { "click", "key", "click, then stop", "hands still, then stop", "they go there", "it ran before, and they go there", "they asked to see it", "hands still" }, way =>
        {
            var excel = Excel(); var wa = new WhatsApp("Hala", "Fahad"); var pc = Pc(excel, wa); pc.AppMs = 900;
            var (ran, asked) = (way.StartsWith("it ran"), way == "they asked to see it");
            if (ran) pc.On = did => { if (did == "open WhatsApp") { pc.On = null; pc.Hidden.Clear(); pc.AppMs = 0; throw new Miss("WhatsApp is not in front yet. It may still be starting."); } };
            var gate = new TaskCompletionSource<string>();
            return (pc, new ScriptedBrain(t => t.In("WhatsApp") || !Steps(t).Contains("not in front yet") ? Task.FromResult(asked ? "open WhatsApp\ndone" : Wa(t, "Fahad", Lift)) : gate.Task), async rig =>
            {
                await rig.Hear(asked ? "open WhatsApp and let me see it" : "tell Fahad on WhatsApp the lift works");
                await rig.Until(_ => pc.Did.Contains("open WhatsApp"), "the app to be started");
                if (way is "key" or "they go there" || ran) pc.Hands.Press("1"); else if (asked) pc.Hands.Wheel();
                if (way.EndsWith("stop")) await rig.Hear("stop");
                await Task.Delay(780);
                if (way.StartsWith("click")) pc.Hands.Click(excel, "Cell");
                await rig.Until(_ => pc.OpenWindows().Any(w => w.Id == wa.Id), "the app"); await Task.Delay(150);
                if (asked || way == "hands still") { Expect(pc.Now == wa, pc.Now.Title + " is in front"); gate.SetResult("done"); return; }
                Expect(pc.Now == excel, pc.Now.Title + " is in front");
                if (way.EndsWith("they go there"))
                {
                    // By the taskbar, so the hook can only guess, when the window was there before.
                    if (ran) { pc.Hands.Click(excel, "Cell"); pc.Change(() => { pc.Hands.Fronted(wa.Id); pc.Now = wa; }); } else pc.Hands.Click(wa, WhatsApp.Write);
                    await Task.Delay(200);
                    Expect(pc.Now == wa, "they went there, and " + pc.Now.Title + " is in front");
                    pc.Hands.Click(excel, "Cell");
                }
                await pc.Hands.Type("450\n");
                gate.SetResult("open WhatsApp\nlook"); await rig.Idle();
                Same(None, pc.Hands.Sent, "their Enter sent");
                Expect(pc.Now == excel, pc.Now.Title + " is in front at the end");
                Same(way.EndsWith("stop") ? None : new[] { ("Fahad", Lift) }, pc.Sent, "sent");
            });
        });

        // DESK: Windows can refuse to change the front window, and an app can keep a step for ever.
        await Each(on, "their window comes back also when Windows refuses it at first, or when the app keeps the job's step", new[] { "refused", "kept" }, way =>
        {
            var pc = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out var discord);
            long until = 0;
            bool Hangs() => until > Environment.TickCount64;
            pc.On = did =>
            {
                // The app answers no read of its box for so long.
                if (did == "type " + Reply("Omar") && way == "kept") { pc.On = null; until = Environment.TickCount64 + 5000; pc.Told = _ => { while (Hangs()) Thread.Sleep(20); }; }
                if (did == "key return" && way == "refused") { pc.On = null; pc.Refuses = 1; }
            };
            return (pc, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                await rig.Hear(Ask); Line(rig);
                if (way == "kept")
                {
                    await rig.Until(_ => Hangs(), "the step that is kept");
                    await rig.Until(_ => pc.Now == discord || !Hangs(), "their window");
                    Expect(Hangs(), "only when the step had ended");
                }
                await rig.Idle();
                Expect(pc.Refuses == 0, "nothing was refused, so the story proves nothing");
                Expect(pc.Now == discord, pc.Now.Title + " is in front");
                Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, pc.Sent, "sent");
            });
        }, Slow with { StepMs = 300 });

        // J6
        await Each(on, "J6: a window that comes after stop does not stay in front of the owner's", new[] { "they do nothing", "they go to Notepad" }, way =>
        {
            var note = new FakeWindow("Notepad", "notepad.exe");
            var pc = Desk(new Inbox(None.Select(n => new Contact(n.Item1)).ToArray()), out var discord, note);
            pc.OpenMs = 600;
            return (pc, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                await rig.Hear(Ask); Line(rig);
                await rig.Until(_ => pc.Did.Any(d => d.StartsWith("new window")), "the browser to be opened");
                await rig.Hear("stop");
                if (way.Contains("Notepad")) pc.Hands.Click(note);
                await Task.Delay(1200);
                FakeWindow want = way.Contains("Notepad") ? note : discord;
                Expect(pc.All.Any(w => w is Inbox), "the window never came, so the story proves nothing");
                Expect(pc.Now == want, pc.Now.Title + " is in front");
            });
        });

        // O4. A key is the one thing that says they work on there.
        await Each(on, "O4: what they asked to see stays in front", new[] { "nothing", "wheel", "click", "another job", "key", "they left", "a question", "a message" }, way =>
        {
            FakeWindow note = new("Notepad", "notepad.exe", new Target("field", "Text")), paint = new("Paint", "mspaint.exe"), calendar = new("Outlook", "olk.exe", new Target("button", "New event")) { Title = "Calendar - Outlook" };
            var pc = Pc(note, paint, calendar, new WhatsApp("Hala", "Fahad"));
            var gate = new TaskCompletionSource<string>();
            return (pc, new ScriptedBrain(t => t.Request.Contains("poem") ? Task.FromResult(ScriptedBrain.Hangs) : t.Request.Contains("Fahad") ? Task.FromResult(Wa(t, "Fahad", Lift)) : t.Has("opened Outlook") ? Task.FromResult("say \"Here is your calendar.\"\ndone") : gate.Task), async rig =>
            {
                if (way == "a message")
                {
                    await rig.Hear("open WhatsApp and tell Fahad the lift works"); pc.Hands.Click(note); await rig.Idle();
                    Expect(pc.Now == note && pc.Sent.Count == 1, $"{pc.Now.Title} is in front, sent {pc.Sent.Count}");
                    return;
                }
                if (way == "another job") await rig.Hear("write a poem about the sea");
                await rig.Hear(way == "a question" ? "say whether the office is open on Tuesday" : "show me what I have on Tuesday");
                await rig.Until(_ => All(rig.Brain).Any(t => t.Request.Contains("Tuesday")), "the first turn");
                if (way == "wheel") pc.Hands.Wheel(); else if (way is "click" or "a question") pc.Hands.Click(note); else if (way == "key") pc.Hands.Press("m"); else if (way == "they left") pc.Hands.Click(paint);
                await Task.Delay(2 * Slow.PauseMs);
                gate.SetResult("open Outlook\nlook");
                await rig.Until(_ => rig.Shown.Any(s => s.Contains("Here is your calendar")), "the calendar");
                await Task.Delay(3 * Slow.PauseMs);
                var want = way switch { "key" or "a question" => note, "they left" => paint, _ => calendar };
                Expect(pc.Now == want, $"{pc.Now.Title} is in front");
                await rig.Hear("stop");
            });
        });

        // H4
        await Each(on, "H4: after a turn in another window the mouse pointer is where the owner left it", new[] { "they leave it", "they move it meanwhile" }, way =>
        {
            var pc = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out var chat);
            PointD theirs = new(111, 222), moved = new(333, 444);
            return (pc, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                pc.Pointer = theirs;
                pc.On = did => { if (way != "they leave it" && did.StartsWith("click Use")) pc.Pointer = moved; };
                await Beside(rig, Ask);
                Expect(pc.Did.Any(d => d.StartsWith("click Omar")) && pc.Now == chat, string.Join(", ", pc.Did));
                Expect(pc.Pointer == (way == "they leave it" ? theirs : moved), "the pointer is at " + pc.Pointer);
            });
        });
    }

    // ---- whose chat is open ------------------------------------------------------------------------------------

    private static async Task Elsewhere(Headless on)
    {
        // B3
        await Each(on, "B3: a click of theirs on another chat does not send the message to the wrong person",
            new[] { "after the text", "before the text", "into the box", "into the box, with a letter", "on the name of the same chat", "after the text, hands still before", "after the text, then straight back", "their words stand there" }, way =>
        {
            var chat = new Discord("Tariq"); var wa = new WhatsApp("Hala", "Fahad", "Mama"); var pc = Pc(chat, wa);
            if (way.StartsWith("their")) wa["Mama"].Draft = "I will";
            var at = way.StartsWith("before") ? "click Fahad see you 12:30" : "type " + Lift;
            pc.On = did =>
            {
                if (did != at) return;
                pc.On = null;
                pc.Hands.Click(wa, way.StartsWith("into") ? WhatsApp.Write : RowOf(wa, way.StartsWith("on") ? "Fahad" : "Mama").Label);
                if (way.EndsWith("letter")) pc.Hands.Press("k");
                if (way.EndsWith("back")) pc.Hands.Click(chat);
            };
            return (pc, new ScriptedBrain(t => Wa(t, "Fahad", Lift)), async rig =>
            {
                await rig.Hear("tell Fahad on WhatsApp the lift works"); if (!way.EndsWith("before")) Line(rig);
                // Their own unsent words keep it out of the window.
                if (way.StartsWith("their")) { await Task.Delay(10 * Slow.PauseMs); await rig.Hear("stop"); } else await rig.Idle();
                Expect(pc.On is null, "they never clicked, so the story proves nothing");
                Same(way.StartsWith("their") ? None : new[] { ("Fahad", Lift) }, pc.Sent, "sent");
                Same(None, pc.Hands.Sent.Where(s => s.To != "Message @Tariq"), "their Enter sent");
                Same(way.StartsWith("their") ? "I will" : "", wa.Unsent("Mama"), "the box of Mama");
            });
        });

        // The text for Fahad was refused after their click, and the AI goes to Mama first. A letter of theirs falls into her box.
        const string Dinner = "dinner is ready";
        var tariq = new Discord("Tariq"); var three = new WhatsApp("Hala", "Fahad", "Mama"); var both = Pc(tariq, three); var fell = false;
        both.On = did =>
        {
            if (did == "type " + Lift && !fell) { both.Hands.Click(three, RowOf(three, "Hala").Label); both.Hands.Click(tariq); }
            if (did.StartsWith("click Mama") && !fell) { fell = true; both.Hands.Press("k"); }
        };
        string To(Turn t, string who, string text) => $"click {Row(t, who)}\ntype 0 \"{WhatsApp.Write}\" \"{text}\"\nkey return\n";
        await Story(on, "B3: a text that was refused in one chat is not typed into the next one", both, new ScriptedBrain(t =>
            !t.In("WhatsApp") ? "open WhatsApp\nlook" : both.Sent.Count == 2 ? "done" : both.Sent.Count == 1 || !Steps(t).Contains("the owner clicked in this window") ? To(t, "Fahad", Lift) + "done" : To(t, "Mama", Dinner) + "look"), async rig =>
        {
            await Beside(rig, "tell Fahad on WhatsApp the lift works, and Mama that dinner is ready");
            Expect(fell, "no letter fell, so the story proves nothing");
            Same(new[] { ("Mama", Dinner), ("Fahad", Lift) }, both.Sent, "sent");
        });

        // Without a name the open chat is meant. The AI hears of the click once, and then it knows.
        var open = new WhatsApp("Hala", "Fahad"); var own = Pc(open);
        await Story(on, "B3: a click of theirs into the box does not keep a message from the chat that is open and meant", own, new ScriptedBrain(t =>
        {
            if (t.N == 1) own.Hands.Click(open, WhatsApp.Write);
            return Steps(t).Contains("pressed return") ? "done" : $"type 0 \"{WhatsApp.Write}\" \"{Lift}\"\nkey return\ndone";
        }), async rig =>
        {
            await rig.Hear("reply here that the lift works"); await rig.Idle();
            Same(new[] { ("Hala", Lift) }, own.Sent, $"told “{rig.Told.LastOrDefault().Text}”, sent");
        });

        // B6
        Contact[] Three() => new Contact[] { new("Omar", "WhatsApp", "are you open"), new("Lina", "WhatsApp", "is it free"), new("Noura", "WhatsApp", "can I come") };
        var people = Three().Select(c => c.Name).ToArray();
        await Each(on, "B6: a list goes on to its end in the inbox that is the owner's own window, with the first chat open", new[] { "nothing touched", "they scroll", "another job runs" }, way =>
        {
            var inbox = new Inbox(Three()); var pc = Pc(inbox);
            pc.Web = _ => inbox;
            return (pc, new ScriptedBrain(t => t.Request.Contains("poem") ? ScriptedBrain.Hangs : Answers(t, true, people)) { LineMs = 20 }, async rig =>
            {
                pc.Hands.Click(inbox, RowOf(inbox, "Omar").Label); await Task.Delay(2 * Slow.PauseMs);
                await rig.Hear(Ask);
                if (way.StartsWith("they")) pc.Hands.Wheel();
                if (way.StartsWith("another")) { await Task.Delay(60); await rig.Hear("write a poem about the rain"); }
                await rig.Until(_ => rig.Told.Any(t => t.Text.Contains("nswered") || t.Text.Contains("left")), "the end of the list");
                Same("Answered 3.", rig.Told[0].Text, "told");

                Same(people.Select(p => (p + " on WhatsApp", Reply(p))), pc.Sent, "sent");
                await rig.Hear("stop");
            });
        });
    }

    // ---- what is new in a chat ---------------------------------------------------------------------------------

    private static readonly string[] Nothing = Array.Empty<string>();
    private sealed record Page(string Way, bool Bare, string First, string Again, string[] Was, string[] Then, string Other = "are you open") { public override string ToString() => Way; }

    private static async Task News(Headless on)
    {
        string[] stamps = { "10:42", "1 min ago", "3 hours ago", "10:42 AM", "قبل ٣ دقائق" }, later = { "10:43", "1 min ago", "2 min ago", "4 hours ago", "10:43 AM", "قبل ٤ دقائق" };
        // S3 = N2 = B4. Each answers after the first message was read, and the second one comes while the answer waits.
        await Each(on, "S3: a customer's new line is noticed when only a number in it is new, or nothing, and what goes on by itself is no news", new Page[]
        {
            new("another hour", false, "can I come at 5", "can I come at 6", Nothing, Nothing), new("another hour, no names", true, "can I come at 5", "can I come at 6", Nothing, Nothing),
            new("a file number, no names", true, "my file is 4471", "my file is 4417", Nothing, Nothing), new("a clock time", false, "can I come at 10:30", "can I come at 11:30", Nothing, Nothing),
            new("Arabic digits, no names", true, "أقدر أجي الساعة ٥", "أقدر أجي الساعة ٦", Nothing, Nothing), new("a price beside a running clock", true, "is it 15 KWD", "is it 20 KWD", stamps, later),
            new("only a number", true, "at the same hour, or is seven better", "7", Nothing, Nothing), new("only a time", true, "when can I come", $"{DateTime.Now.AddHours(3):h:mm}", Nothing, Nothing),
            new("only a day", true, "when did it start", "3 days ago", Nothing, Nothing), new("only now", true, "when can you come", "now", stamps, later),
            new("the same words again", false, "ok", "ok", Nothing, Nothing), new("the same words again, no names", true, "ok", "ok", Nothing, Nothing),
            new("words that also stand in the row of another chat", true, "shall I come", "no", Nothing, Nothing, "I know nothing yet"), new("about typing", true, "shall I come", "I am typing this at work", Nothing, Nothing),
            new("nothing", false, "can I come at 5", "", Nothing, Nothing), new("nothing, no names", true, "can I come at 5", "", Nothing, Nothing), new("nothing but the clock", true, "can I come at 5", "", stamps, later),
            new("nothing but counters", true, "can I come at 5", "", new[] { "Unassigned 12", "All 40", "7" }, new[] { "Unassigned 13", "All 41", "8" }), new("nothing but a hint that they type", true, "can I come at 5", "", Nothing, new[] { "Omar is typing…" }),
        }, page =>
        {
            var shows = page.Was;
            var inbox = new Inbox(new Contact("Omar", "WhatsApp", page.First), new Contact("Noura", "WhatsApp", page.Other)) { Bare = page.Bare, Besides = () => shows };
            inbox.Draw(); var pc = Desk(inbox, out _); var typed = 0;
            return (pc, new ScriptedBrain(t =>
            {
                if (!t.Has("Inbox - respond.io")) return "web respond\nlook";
                if (!Steps(t).Contains("clicked row \"Omar")) return $"click {Row(t, "Omar")}\nread";
                if (typed++ > 0) return $"type 0 \"{Box}\" \"noted, the new one\"\nkey return\ndone";
                pc.Change(() => { shows = page.Then; inbox.Draw(); });
                if (page.Again.Length > 0) inbox.Receive("Omar", page.Again);
                return $"type 0 \"{Box}\" \"yes, that is right\"\nkey return\ndone";
            }), async rig =>
            {
                await Beside(rig, "answer Omar on respond.io");
                Same(new[] { ("Omar on WhatsApp", page.Again.Length > 0 ? "noted, the new one" : "yes, that is right") }, pc.Sent, "sent");
            });
        });

        // The line below their own message shows when it went out.
        await Each(on, "S3: two messages in one turn go out on a page that shows a time below each one", new[] { false, true }, bare =>
        {
            Inbox? inbox = null;
            inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open")) { Bare = bare, Besides = () => inbox!["Omar"].Talk.Select(t => t.From.Length == 0 ? "10:42 AM" : DateTime.Now.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture)) };
            var pc = Desk(inbox, out _);
            return (pc, new ScriptedBrain(t => !t.Has("Inbox - respond.io") ? "web respond\nlook" : !Steps(t).Contains("clicked row \"Omar") ? $"click {Row(t, "Omar")}\nread"
                : t.Has("something new") ? "done" : t.Text.Split('\n').First(l => l.Contains(" " + Box, StringComparison.Ordinal)).Split(' ')[0] is var n ? $"type {n} \"we are\"\nkey return\ntype {n} \"and parking is behind the house\"\nkey return\ndone" : ""), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", "we are"), ("Omar on WhatsApp", "and parking is behind the house") }, pc.Sent, "sent");
            });
        });
    }

    // ---- prepared answers --------------------------------------------------------------------------------------

    private static async Task Prepared(Headless on)
    {
        // S2, S3: what "send them" does by what became of the box and the chat meanwhile. Lina's answer goes out in every case.
        await Each(on, "S2: send them types an answer again that the page has lost, and never one that the owner took out or that is out of date",
            new[] { "the page keeps no text", "the page was loaded again", "they emptied the box", "they sent it", "they looked at the chat", "another hour", "the same words again", "words from before" }, way =>
        {
            Inbox inbox = new(new Contact("Omar", "WhatsApp", way == "another hour" ? new[] { "can I come at 5" } : way == "words from before" ? new[] { "ok", "how much is it" } : new[] { "ok" }), new Contact("Lina", "WhatsApp", "is it free")) { Forgets = way == "the page keeps no text" };
            var pc = Desk(inbox, out var discord);
            return (pc, new ScriptedBrain(t => t.Has("not asked for") || t.Has("wrote again") || t.Has("something new") ? "done" : Answers(t, false, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                Same("Prepared 2. Nothing sent.", rig.Told.LastOrDefault().Text, "told after prepare");
                if (way == "the page was loaded again") pc.Change(() => { inbox.Holds.Clear(); inbox["Omar"].Draft = inbox["Lina"].Draft = ""; });
                if (way.StartsWith("they"))
                {
                    pc.Hands.Click(inbox, RowOf(inbox, "Omar").Label); await Task.Delay(2 * Slow.PauseMs);
                    pc.Hands.Click(inbox, Box);
                    if (way == "they sent it") pc.Hands.Press("return"); else if (way == "they emptied the box") pc.Change(() => inbox.Holds.Remove(Box));
                    await Task.Delay(Slow.PauseMs); pc.Hands.Click(discord);
                }
                if (way is "another hour" or "the same words again" or "words from before") inbox.Receive("Omar", way == "another hour" ? "can I come at 7" : "ok");
                await Task.Delay(2 * Slow.PauseMs);
                await rig.Hear("send them"); await rig.Idle();
                Same((way.StartsWith("the page") || way == "they looked at the chat" ? new[] { "Omar", "Lina" } : new[] { "Lina" }).Select(p => (p + " on WhatsApp", Reply(p))), pc.Sent, $"sent, told “{rig.Told[^1].Text}”");
                if (way == "they emptied the box") Expect(rig.Told[^1].Text.Contains("1 needs you: Omar (") && rig.Told[^1].Text.Contains("its box is empty now"), rig.Told[^1].Text);
            });
        });

        // The same when they name the chat, so the AI sends it.
        var lost = new Inbox(new Contact("Omar", "WhatsApp", "are you open"), new Contact("Lina", "WhatsApp", "is it free")) { Forgets = true }; var named = Desk(lost, out _);
        await Story(on, "S2: an answer that the page has lost is typed again and sent when they ask for one chat by its name", named, new ScriptedBrain(t => !t.Has("send the answer to Omar") ? Answers(t, false, "Omar", "Lina")
            : Steps(t).Contains("its box is empty now") ? $"type 0 \"{Box}\" \"{Reply("Omar")}\"\nkey return\ndone" : Steps(t).Contains("pressed return") ? "done" : $"click {Row(t, "Omar")}\nclick 0 \"{Box}\"\nkey return\ndone"), async rig =>
        {
            await Beside(rig, "prepare replies on respond.io"); await Task.Delay(2 * Slow.PauseMs);
            await rig.Hear("send the answer to Omar"); await rig.Idle();
            Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, named.Sent, $"told “{rig.Told[^1].Text}”, sent");
        });

        // J4
        await Each(on, "J4: a prepared answer is still in its box after stray letters were taken out", new[] { "one letter", "one more while it is taken out" }, way =>
        {
            var inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"), new Contact("Lina", "Instagram", "is it free")); var pc = Desk(inbox, out _);
            var (left, stained, wiped) = (false, false, false);
            pc.On = did =>
            {
                if (did.StartsWith("click Lina") && !left) { left = true; pc.Hands.Press("h"); stained = inbox.Unsent("Omar") != Reply("Omar"); }
                else if (did == "key delete" && left && !wiped) { wiped = true; if (way != "one letter") pc.Hands.Press("h"); }
            };
            return (pc, new ScriptedBrain(t => Answers(t, false, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                Expect(stained && wiped, $"nothing was taken out, so the story proves nothing: letter in the box {stained}");
                Same(Reply("Omar"), inbox.Unsent("Omar"), $"told “{rig.Told[^1].Text}”, the box of Omar");
            });
        });
    }
}
