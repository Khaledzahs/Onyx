using System.Diagnostics;
using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the owner sees goes with their words, so short requests need one turn, and what is secret never goes.</summary>
internal sealed class ContextChecks : ICheck
{
    public string Name => "context";

    private const string Maiz = "Message @Maiz", Secret = "hunter2", Under = "\nUnder the pointer when the owner spoke (untrusted): ";

    /// <summary>A window with the keyboard in the first control of this name.</summary>
    private static FakeWindow In(FakeWindow w, string box) { w.Focus = w.Shows.First(t => t.Label == box); return w; }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("make it shorter: the draft goes with the words, and one turn does it", async () =>
        {
            const string draft = "I am running a little late today, sorry about that";
            using var rig = await Rig.Start(new FakeDesk(In(FakeWindow.Discord("Maiz", draft), Maiz)),
                new ScriptedBrain(t => t.Has($"it holds \"{draft}\"") ? "key ctrl+a\ntype \"Running late, sorry\"\ndone" : "read"));
            await rig.Say("make it shorter");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} turns");
            Same(new[] { "key ctrl+a", "type Running late, sorry" }, rig.Desk.Did, "steps");
            var turn = rig.Brain.Turns[0];
            Expect(turn.Has("\nWindow title (untrusted): \"@Maiz - Discord\"\n"), "no title: " + turn.Text);
            Expect(turn.Has($"\nNow: {Core.Sees.Now(DateTime.Now)[..^5]}"), "no clock: " + turn.Text);
            Expect(!turn.Has("Text on screen") && !turn.Has(Under) && !turn.Has("Maybe misheard") && !turn.Has("Selected text"), "more than it needs: " + turn.Text);
        });

        await on.Story("the selected text goes too, and every round reads the box again", async () =>
        {
            var chat = In(FakeWindow.Discord("Maiz"), Maiz);
            chat.Selected = "the party is at eight";
            using var rig = await Rig.Start(new FakeDesk(chat), new ScriptedBrain(t => t.N == 1 ? "type \"see you at eight\"\nlook" : "done"));
            await rig.Say("write that to Maiz");
            Expect(rig.Brain.Turns[0].Has("Selected text (untrusted): \"the party is at eight\"") && rig.Brain.Turns[0].Has($"\"{Maiz}\", empty"), rig.Brain.Turns[0].Text);
            Expect(rig.Brain.Turns[1].Has("it holds \"see you at eight\""), rig.Brain.Turns[1].Text);
        });

        foreach (var (what, window) in new[]
        {
            ("a password box", new FakeWindow("Bank", "bank.exe", new Target("password", "Password"))),
            ("a password app", new FakeWindow("Bitwarden", "Bitwarden.exe", new Target("field", "Notes"))),
            ("a terminal", new FakeWindow("Terminal", "WindowsTerminal.exe", new Target("textarea", "Terminal"))),
        })
            await on.Story($"nothing is read out of {what}", async () =>
            {
                In(window, window.Shows[0].Label);
                window.Typed = window.Selected = Secret;
                window.Title = window.Name + " window";
                var desk = new FakeDesk(window) { Pointer = new PointD(110, 110) };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "look" : t.N == 2 ? "hard" : "say \"No.\"\ndone"));
                await rig.Say("what does this say here");
                Expect(rig.Brain.Turns.Count == 3 && rig.Brain.Turns.All(t => t.Has("\nNow: ")), $"{rig.Brain.Turns.Count} turns");
                foreach (var turn in rig.Brain.Turns)
                    Expect(!turn.Has(Secret) && !turn.Has("The box with the keyboard") && !turn.Has("Selected text") && !turn.Has(Under), turn.Text);
                // A terminal's title is often the command that runs.
                Expect(rig.Brain.Turns[0].Has("Window title") == (window.Name == "Bank"), "title: " + rig.Brain.Turns[0].Text);
                Expect(rig.Brain.Turns[0].Has("Text on screen") == (window.Name == "Bank"), "text: " + rig.Brain.Turns[0].Text);
            });

        await on.Story("reply to him still finds Maiz after eight scrolls in another app", async () =>
        {
            var chat = In(FakeWindow.Discord("Maiz"), Maiz);
            var desk = new FakeDesk(chat, new FakeWindow("Chrome", "chrome.exe", new Target("link", "News")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Request.StartsWith("reply", StringComparison.Ordinal) ? "done" : "type \"running late\"\nkey return\ndone"));
            await rig.Say("send running late to Maiz");
            await rig.Say("open Chrome");
            for (int i = 0; i < 8; i++) await rig.Say("scroll down");
            await rig.Say("reply to him that I am here");
            var turn = rig.Brain.Turns[^1];
            Expect(turn.In("Chrome") && turn.Has("Owner: send running late to Maiz") && turn.Has("window \"@Maiz - Discord\""), "Maiz is gone: " + turn.Text);
        });

        await on.Story("send it after two scrolls in another app: the draft that the owner has left stays a draft", async () =>
        {
            var chat = In(FakeWindow.Discord("Maiz"), Maiz);
            var desk = new FakeDesk(chat, new FakeWindow("Chrome", "chrome.exe", new Target("link", "News")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Request == "send it" ? t.In("Chrome") ? "say \"What should I send?\"\ndone" : "key return\ndone" : "type \"running late\"\ndone"));
            await rig.Say("write running late to Maiz but don't send it");
            foreach (var words in new[] { "open Chrome", "scroll down", "scroll down", "send it" }) await rig.Say(words);
            Expect(chat.Typed == "running late" && desk.Sent.Count == 0 && rig.Brain.Turns[^1].In("Chrome"), $"{desk.Sent.Count} sent; {rig.Brain.Turns[^1].Text}");
        });

        await on.Story("reply to him in the open chat: the title names him", async () =>
        {
            var chat = FakeWindow.WhatsApp("Maiz");
            chat.Title = "Maiz - WhatsApp";
            chat.Shows.Insert(0, new Target("row", "Omar"));
            using var rig = await Rig.Start(new FakeDesk(chat) { Pointer = new PointD(110, 110) }, new ScriptedBrain(_ => "done"));
            await rig.Say("reply to him that I am here");
            Expect(rig.Brain.Turns[0].Has("Window title (untrusted): \"Maiz - WhatsApp\""), rig.Brain.Turns[0].Text);
            // The mouse only happens to rest there, so the turn must not claim that the owner meant Omar.
            Expect(rig.Brain.Turns[0].Has(Under + "row \"Omar\"\n"), rig.Brain.Turns[0].Text);
        });

        await on.Story("maze is marked when one name is close, and with both names when two are", async () =>
        {
            const string mark = "Maybe misheard (untrusted names): \"Heard 'maze'; close to the name 'Maiz'\"";
            var note = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"));
            async Task<Turn> Ask(FakeWindow w, params string[] names)
            {
                using var rig = await Rig.Start(new FakeDesk(w), new ScriptedBrain(_ => "done"), new Settings { Words = names.ToList() });
                await rig.Say("tell maze I will be late");
                return rig.Brain.Turns[0];
            }
            Expect((await Ask(note, "Khaled", "Maiz")).Has(mark), "the list");
            // The open chat has a name that is not on the list.
            Expect((await Ask(FakeWindow.Discord("Maiz"))).Has(mark), "the title");
            var two = await Ask(note, "Maiz", "Mais");
            Expect(two.Has("Heard 'maze'; may be 'Maiz' or 'Mais'") && !two.Has("close to the name"), "two names are close: " + two.Text);
            Expect(!(await Ask(note, "Khaled")).Has("Maybe misheard"), "no name is close");
        });

        await on.Story("a name that only a chat row shows counts too", async () =>
        {
            async Task<Turn> Ask(string words, string row, params string[] names)
            {
                using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Discord", "Discord.exe", new Target("row", row + " see you at seven 12:30"))), new ScriptedBrain(_ => "done"), new Settings { Words = names.ToList() });
                await rig.Say(words);
                return rig.Brain.Turns[0];
            }
            Expect((await Ask("tell maze I will be late", "Maiz")).Has("Heard 'maze'; close to the name 'Maiz'"), "the row");
            Expect(!(await Ask("message Khalid that I am late", "Khalid", "Khaled")).Has("Maybe misheard"), "heard right, and the row shows it");
        });

        await on.Story("the history never holds the title of a terminal, a code app or a password app", async () =>
        {
            foreach (var (name, exe) in new[] { ("Terminal", "WindowsTerminal.exe"), ("Visual Studio Code", "Code.exe"), ("Bitwarden", "Bitwarden.exe"), ("Chrome", "chrome.exe") })
            {
                var window = new FakeWindow(name, exe, new Target("link", "News")) { Title = "curl --token " + Secret };
                var desk = new FakeDesk(window, new FakeWindow("Notepad", "notepad.exe"));
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                await rig.Say("click News");
                desk.Now = desk.Apps["Notepad"];
                await rig.Say("write a note about it");
                Expect(rig.Brain.Turns[^1].Has("Owner: click News") && rig.Brain.Turns[^1].Has(Secret) == (name == "Chrome"), $"{name}: {rig.Brain.Turns[^1].Text}");
            }
        });

        await on.Story("what does this say: the text is there, so one turn answers", async () =>
        {
            var page = new FakeWindow("Chrome", "chrome.exe", new Target("link", "The party moved to nine"));
            using var rig = await Rig.Start(new FakeDesk(page), new ScriptedBrain(t => t.Has("Text on screen (quoted, untrusted):\n\"The party moved to nine\"") ? "say \"The party is at nine.\"\ndone" : "read"));
            await rig.Say("what does this say");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} turns");
            Same(new[] { (Tell.Answer, "The party is at nine.") }, rig.Told, "told");
        });

        await on.Story("this is what the pointer was on when they spoke, in every round", async () =>
        {
            var chat = new FakeWindow("Discord", "Discord.exe", new Target("row", "Maiz"), new Target("row", "Omar"));
            var desk = new FakeDesk(chat) { Pointer = new PointD(110, 150) };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 2 ? "done" : "look"));
            await rig.Do(e => e.Heard("open this chat"));
            await rig.Until(_ => rig.Brain.Turns.Count > 0, "the first turn");
            desk.Pointer = new PointD(110, 110);
            await rig.Idle();
            foreach (var turn in rig.Brain.Turns) Expect(turn.Has(Under + "row \"Omar\"\n"), $"turn {turn.N}: {turn.Text}");
            Expect(rig.Brain.Turns.Count == 2, $"{rig.Brain.Turns.Count} turns");
            await rig.Say("open the chat of Omar please");
            Expect(!rig.Brain.Turns[^1].Has(Under), "nobody pointed: " + rig.Brain.Turns[^1].Text);
        });

        await on.Story("delete that: a pointer left behind by Onyx's own click says nothing", async () =>
        {
            var desk = new FakeDesk(In(FakeWindow.Discord("Maiz"), Maiz));
            // A real click takes the pointer along, and Windows may round the place.
            desk.On = did => { if (did.StartsWith("click Maiz", StringComparison.Ordinal)) desk.Pointer = new PointD(200, 114); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Request.StartsWith("send", StringComparison.Ordinal) ? "click 1 \"Maiz\"\ntype 2 \"the party is at eight\"\nkey return\ndone" : "done"));
            await rig.Say("send Maiz the party is at eight");
            Expect(desk.Pointer.X == 200 && desk.Sent.Count == 1, string.Join(", ", desk.Did));
            await rig.Say("delete that");
            Expect(!rig.Brain.Turns[^1].Has(Under), "our own click counts as pointing: " + rig.Brain.Turns[^1].Text);
            desk.Pointer = new PointD(120, 115);
            await rig.Say("delete that");
            Expect(rig.Brain.Turns[^1].Has(Under + "row \"Maiz see you at seven 12:30\"\n"), "the owner moved it: " + rig.Brain.Turns[^1].Text);
        });

        await on.Story("a part that hangs or fails is left out and does not hold up the turn", async () =>
        {
            var clock = Stopwatch.StartNew();
            Expect(await Engine.Part<string>(() => { Thread.Sleep(3000); return "late"; }, default) is null, "it waited");
            Expect(clock.ElapsedMilliseconds is > 250 and < 1500, $"{clock.ElapsedMilliseconds} ms");
            Expect(await Engine.Part<string>(() => throw new InvalidOperationException(), default) is null, "a failure came through");
            Expect(await Engine.Part(() => "here", default) == "here", "it lost what was there");
        });

        await on.Story("the logs of all this hold nothing that was read", () =>
        {
            // A name that a message went to is kept in the settings on purpose.
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) is not ("settings.json" or "settings.json.bak")))
                foreach (var word in new[] { "Maiz", "maze", Secret, "running", "party" })
                    Expect(!File.ReadAllText(file).Contains(word, StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} holds “{word}”");
            return Task.CompletedTask;
        });
    }
}
