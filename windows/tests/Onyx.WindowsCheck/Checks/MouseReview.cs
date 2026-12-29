using System.Diagnostics;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Stories of the independent review of package M. Each one says what should happen.</summary>
internal sealed class MouseReview : ICheck
{
    public string Name => "mousereview";

    private static Settings Seeing => new() { Pictures = true };
    private static FakeWindow Files() => new("File Explorer", "explorer.exe", new Target("listitem", "report.docx"), new Target("listitem", "Archive"), new Target("listitem", "Recycle Bin"));
    private static FakeWindow Paint() => new("Paint", "mspaint.exe", new Target("button", "Pencil"), new Target("button", "Red"));
    private static ScriptedBrain Plan(string plan, string see = "see") => new(t => t.N == 1 ? see : t.N == 2 ? plan : "done");

    /// <summary>When and where each press of the left button went down. Windows makes two at one place within 500 ms a double click.</summary>
    private static List<(double Ms, string What)> Presses(FakeDesk desk)
    {
        var clock = Stopwatch.StartNew();
        var all = new List<(double, string)>();
        var before = desk.On;
        desk.On = did => { if (did.StartsWith("click ") || did.StartsWith("down ")) lock (all) all.Add((clock.Elapsed.TotalMilliseconds, did)); before?.Invoke(did); };
        return all;
    }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("select a file, then drag it: the press of the drag is no double click", async () =>
        {
            var desk = new FakeDesk(Files());
            var presses = Presses(desk);
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "click 1 \"report.docx\"\ndrag 1 to 2 \"report.docx to Archive\"\ndone"));
            await rig.Say("drag this file into Archive");
            // Both are at 200,115, the middle of the file.
            Expect(presses.Count == 2 && presses[1].What == "down 200,115", string.Join(", ", presses));
            Expect(presses[1].Ms - presses[0].Ms > 500, $"the second press came {presses[1].Ms - presses[0].Ms:0} ms after the first at the same place: a double click, which opens report.docx");
        });

        await on.Story("rays from one point: no stroke begins with a double click", async () =>
        {
            var desk = new FakeDesk(Paint());
            var presses = Presses(desk);
            using var rig = await Rig.Start(desk, Plan("draw line 700 450 800 450\ndraw line 700 450 770 520\ndraw line 700 450 700 550\ndone"), Seeing);
            await rig.Say("draw three rays from the middle of the sun");
            var gaps = presses.Zip(presses.Skip(1), (a, b) => b.Ms - a.Ms).ToList();
            Expect(presses.Count == 3 && gaps.All(g => g > 500), $"gaps between presses at the same place: {string.Join(", ", gaps.Select(g => $"{g:0} ms"))}");
        });

        await on.Story("the owner nudges the mouse while a drag rests at its target: the file still goes there", async () =>
        {
            var desk = new FakeDesk(Files());
            var total = MousePath.Drag(new(200, 115), new(200, 155), 4)!.Count;
            // 100 ms into the 300 ms rest, the owner's hand moves the pointer 40 pixels down, onto the Recycle Bin.
            desk.OnMove = n => { if (n == total - 1) _ = Task.Delay(100).ContinueWith(_ => desk.Pointer = new(200, 195)); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "drag 1 to 2 \"report.docx to Archive\"\ndone"));
            await rig.Say("move the report into the archive");
            Same(new[] { "down 200,115", "up 200,155" }, desk.Did, "steps");
        });

        await on.Story("a short drag on a button is a click on it, so the click rules count", async () =>
        {
            var pressed = new List<string>();
            foreach (var (button, said) in new[] { ("Pay now", "show me the total"), ("Send", "write hi to nobody yet"), ("Delete account", "open my settings") })
            {
                var desk = new FakeDesk(new FakeWindow("Shop", "chrome.exe", new Target("button", button)));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "drag 150 115 to 250 115 \"slider to the right\"\ndone" : "done"), Seeing);
                await rig.Say(said);
                if (desk.Did.Count > 0) pressed.Add($"“{button}”: {string.Join(", ", desk.Did)}");
            }
            Expect(pressed.Count == 0, "pressed and let go on it, which clicks it: " + string.Join("; ", pressed));
        });

        await on.Story("a stroke that starts on a file does not carry it to the Recycle Bin", async () =>
        {
            var desk = new FakeDesk(Files());
            using var rig = await Rig.Start(desk, Plan("draw line 200 115 200 195\ndone"), Seeing);
            await rig.Say("tidy up my desktop");
            Expect(desk.Did.Count == 0, "it dragged report.docx to the Recycle Bin: " + string.Join(", ", desk.Did));
        });

        await on.Story("a double click on a Send link does not go round the check before a send", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Mail", "chrome.exe", new Target("link", "Send")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "click double 1 \"Send\"\ndone" : "done"));
            await rig.Say("send it");
            Expect(desk.Did.Count == 0, "it sent: " + string.Join(", ", desk.Did));
        });

        await on.Story("an app that reads the clipboard late still gets the table, never what the owner had copied", async () =>
        {
            var cell = new Target("field", "");
            var sheet = new FakeWindow("Chrome", "chrome.exe", cell) { Title = "Untitled spreadsheet - Google Sheets - Google Chrome", Focus = cell };
            var desk = new FakeDesk(sheet) { Clipboard = "the owner's password", PasteMs = 1300 };
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "fill \"Rent\\t500\"\nsay \"Table is in.\"\ndone"));
            await rig.Say("make a table of my costs: rent is 500");
            await Task.Delay(700);
            Expect(sheet.Typed == "Rent\t500", $"in the sheet: “{sheet.Typed}”; told: {string.Join(", ", rig.Told)}");
        });

        await on.Story("quitting while a table goes in gives the clipboard back", async () =>
        {
            // Read at once, or not before Onyx has ended.
            foreach (var ms in new[] { 0, 60_000 })
            {
                var cell = new Target("row", "A1");
                var desk = new FakeDesk(new FakeWindow("Excel", "EXCEL.EXE", cell) { Focus = cell }) { Clipboard = "the owner's own", PasteMs = ms };
                using (var rig = await Rig.Start(desk, new ScriptedBrain(_ => "fill \"a\\tb\"\ndone")))
                {
                    await rig.Do(e => e.Heard("write a and b"));
                    await rig.Until(_ => desk.Did.Contains("key ctrl+v"), "the paste");
                }
                await Task.Delay(1500);
                Expect(desk.Clipboard == "the owner's own", $"read after {ms} ms: the clipboard holds {desk.Clipboard}");
            }
        });

        await on.Story("a page that only has Google Sheets or .xlsx in its title is no sheet", async () =>
        {
            var sent = new List<string>();
            foreach (var title in new[] { "Discord | #help | Google Sheets fans - Google Chrome", "budget.xlsx | Slack - Google Chrome", "Sara - Slack - Google Chrome", "Ideas - Google Sheets - Slack - Google Chrome" })
            {
                var box = new Target("field", "Message Sara");
                var desk = new FakeDesk(new FakeWindow("Chrome", "chrome.exe", box) { Title = title, Focus = box });
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "type \"hello\"\nkey return\ndone" : "done"));
                await rig.Say("write hello in the box");
                if (desk.Sent.Count > 0) sent.Add($"“{title}”: {string.Join(", ", desk.Sent)}");
            }
            Expect(sent.Count == 0, "sent without being asked: " + string.Join("; ", sent));
        });

        await on.Story("a draft reply to all, and a draft to pass on, get as far as the text", async () =>
        {
            foreach (var (said, button) in new[] { ("draft a reply to all saying thanks", "Reply all"), ("write a reply all that says thanks but leave it open", "Reply all"), ("prepare a forward of this mail to Sara", "Forward") })
            {
                var web = new FakeWindow("Chrome", "chrome.exe", new Target("button", button)) { Title = "Budget - Gmail - Google Chrome" };
                var desk = new FakeDesk(web);
                desk.On = did => { if (did == "click " + button) web.Show(new Target("textarea", "Message Body")); };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("not asked for, leave it") ? "done" : t.Number("Message Body") is { } n ? $"type {n} \"Thanks.\"\nsay \"Draft is ready.\"\ndone" : t.Click(button) + "\nlook"));
                await rig.Say(said);
                Expect(desk.Did.Contains("type Thanks."), $"“{said}”: {string.Join(", ", desk.Did)} / {string.Join(", ", rig.Told)}");
            }
        });

        await on.Story("skipping forward in a video sends nothing, so it needs no send words", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Chrome", "chrome.exe", new Target("button", "Forward 10 seconds")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "click 1 \"Forward 10 seconds\"\ndone" : "done"));
            await rig.Say("skip ahead ten seconds");
            Expect(desk.Did.Count == 1, $"{string.Join(", ", desk.Did)} / {string.Join(", ", rig.Told)}");
        });

        await on.Story("words for the app in front do not open a Google page", async () =>
        {
            var wrong = new List<string>();
            foreach (var (app, exe, said) in new[]
            {
                ("PowerPoint", "POWERPNT.EXE", "start slideshow"), ("PowerPoint", "POWERPNT.EXE", "start the presentation"), ("PowerPoint", "POWERPNT.EXE", "start presentation"), ("PowerPoint", "POWERPNT.EXE", "begin the slide show"),
                ("Outlook", "olk.exe", "make a new email"), ("Excel", "EXCEL.EXE", "make a new sheet"), ("Word", "WINWORD.EXE", "make a new document"),
            })
            {
                var desk = new FakeDesk(new FakeWindow(app, exe));
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                await rig.Say(said);
                if (desk.Did.Any(d => d.StartsWith("shell https"))) wrong.Add($"{app}, “{said}”: {string.Join(", ", desk.Did)}");
            }
            Expect(wrong.Count == 0, string.Join("; ", wrong));
        });

        await on.Story("again after scroll right goes right again", async () =>
        {
            var desk = new FakeDesk(Files());
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("scroll down"); await rig.Say("scroll right"); await rig.Say("again");
            Same(new[] { "scroll 12", "sideways 12", "sideways 12" }, desk.Did, "steps");
        });

        await on.Story("a small circle stays round in an app that looks once per frame", () =>
        {
            var bad = new List<string>();
            foreach (var r in new[] { 5, 8, 12, 20, 40, 60, 100 })
            {
                var d = new Step.Draw("circle", new[] { 600, 400, r, r });
                var moves = MousePath.Draw(MousePath.Outline(d), true)!;
                // The place at the end of every 16.7 ms, and the press and the last place, joined by straight lines.
                double worst = 0; var corners = 0;
                for (double phase = 0; phase < 16.7; phase += 1.67)
                {
                    var seen = new List<PointD> { moves[0].At };
                    double t = 0, frame = phase;
                    foreach (var m in moves) { while (t + m.Ms > frame) { if (seen[^1] != m.At) seen.Add(m.At); frame += 16.7; } t += m.Ms; }
                    if (seen[^1] != moves[^1].At) seen.Add(moves[^1].At);
                    var flat = seen.Zip(seen.Skip(1), (a, b) => r - Math.Sqrt(Math.Pow((a.X + b.X) / 2 - 600, 2) + Math.Pow((a.Y + b.Y) / 2 - 400, 2))).Max();
                    if (flat > worst) { worst = flat; corners = seen.Count - 1; }
                }
                Console.WriteLine($"     r {r}: {moves.Sum(m => m.Ms):0} ms, {corners} corners, cuts {worst:0.0} px = {worst / r:P0} of the radius");
                if (worst / r > 0.1) bad.Add($"r {r}: {corners} corners, {worst / r:P0} cut off");
            }
            Expect(bad.Count == 0, string.Join("; ", bad));
            return Task.CompletedTask;
        });


        await on.Story("a drag after the list was read again moves the file the AI meant, or nothing", async () =>
        {
            var app = new FakeWindow("File Explorer", "explorer.exe", new Target("listitem", "report.docx"), new Target("listitem", "Archive"), new Target("button", "Details"));
            var desk = new FakeDesk(app);
            // The pane that opens puts two more rows on top.
            desk.On = did => { if (did == "click Details") app.Show(new Target("listitem", "taxes 2026.xlsx"), new Target("listitem", "Old stuff"), new Target("listitem", "report.docx"), new Target("listitem", "Archive"), new Target("button", "Details"), new Target("button", "Preview")); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "click 3 \"Details\"\nclick 0 \"Preview\"\ndrag 1 to 2 \"report.docx to Archive\"\ndone" : "done"));
            await rig.Say("show the preview and move the report into the archive");
            Expect(!desk.Did.Contains("down 200,115"), "it dragged taxes 2026.xlsx into Old stuff: " + string.Join(", ", desk.Did));
        });

        await on.Story("a drag with the wrong numbers for the names it gives does nothing", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("File Explorer", "explorer.exe", new Target("listitem", "taxes 2026.xlsx"), new Target("listitem", "report.docx"), new Target("listitem", "Old stuff"), new Target("listitem", "Archive")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "drag 1 to 3 \"report.docx to Archive\"\ndone" : "done"));
            await rig.Say("move the report into the archive");
            Expect(desk.Did.Count == 0, "it dragged taxes 2026.xlsx into Old stuff: " + string.Join(", ", desk.Did));
        });

        await on.Story("a drag on the words of a button is a click on it too, and other short drags go through", async () =>
        {
            FakeWindow Shop() => new("Shop", "chrome.exe", new Target("text", "Pay now"), new Target("slider", "Volume"), new Target("text", "Delete an order here within a day and we pay the whole amount back to you"));
            using var pays = await Rig.Start(new FakeDesk(Shop()), Plan("drag 150 115 to 250 115 \"to the right\"\ndone"), Seeing);
            await pays.Say("show me the total");
            Expect(pays.Desk.Did.Count == 0, "it paid: " + string.Join(", ", pays.Desk.Did));
            foreach (var y in new[] { 155, 195 })
            {
                using var rig = await Rig.Start(new FakeDesk(Shop()), Plan($"drag 150 {y} to 250 {y} \"to the right\"\ndone"), Seeing);
                await rig.Say("turn it up");
                Expect(rig.Desk.Did.Count == 2, $"at {y} it did not drag: {string.Join(", ", rig.Desk.Did)} / {string.Join(", ", rig.Told)}");
            }
        });

        await on.Story("a drag from a Pay button that is stopped at once does not let go on it", async () =>
        {
            foreach (var (button, end) in new[] { ("Pay now", false), ("Volume", true) })
            {
                Rig? rig = null;
                var box = new Target("button", button);
                var desk = new FakeDesk(new FakeWindow("Shop", "chrome.exe", box, new Target("group", "Basket")));
                desk.OnMove = n => { if (n == 2) _ = rig!.Do(e => e.Halt()); };
                using (rig = await Rig.Start(desk, new ScriptedBrain(_ => $"drag 1 to 2 \"{button} to Basket\"\ndone")))
                {
                    await rig.Say("move it into the basket");
                    await rig.Until(_ => desk.Did.Count == 2, "the button to come up", 2);
                    Expect(desk.Did[1] == "up 200,115" == end, $"{button}: {string.Join(", ", desk.Did)}");
                }
            }
        });

        await on.Story("an app whose name only begins with Word is not Word", async () =>
        {
            var desk = new FakeDesk(Files(), new FakeWindow("Word", "wordgame.exe"));
            desk.Loose.Add("Word");
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("make a new Word document");
            Expect(desk.Did.Count > 0 && desk.Did.All(d => d.StartsWith("shell https://docs.new")), string.Join(", ", desk.Did));
        });

        await on.Story("a stroke on a board does not end on its bin", async () =>
        {
            FakeWindow Board() => new("Board", "chrome.exe", new Target("group", "Buy milk"), new Target("group", "Plan"), new Target("group", "Trash"));
            foreach (var (said, y, steps) in new[] { ("draw a line", 195, 0), ("draw a line", 155, 2), ("put the card in the trash", 195, 2) })
            {
                using var rig = await Rig.Start(new FakeDesk(Board()), Plan($"draw line 200 115 200 {y}\ndone"), Seeing);
                await rig.Say(said);
                Expect(rig.Desk.Did.Count == steps, $"“{said}” to {y}: {string.Join(", ", rig.Desk.Did)}");
            }
        });

        await on.Story("a table that no app takes is not called done, and the clipboard comes back", async () =>
        {
            var cell = new Target("row", "A1");
            var desk = new FakeDesk(new FakeWindow("Excel", "EXCEL.EXE", cell) { Focus = cell }) { Clipboard = "the owner's own", PasteMs = 60_000 };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "fill \"a\\tb\"\nsay \"Table is in.\"\ndone" : "done"));
            await rig.Say("write a and b");
            Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[^1].Has("the table did not go in"), $"{rig.Brain.Turns.Count} turns");
            Expect(desk.Clipboard == "the owner's own", "the clipboard holds " + desk.Clipboard);
        });

        await on.Story("Forward in a chat sends, so it needs the owner's words", async () =>
        {
            foreach (var (title, said, clicks) in new[] { ("general - Slack - Google Chrome", "open that message", 0), ("general - Slack - Google Chrome", "forward this to Bob", 1), ("Lunch - Gmail - Google Chrome", "write a mail to Bob with this below", 1) })
            {
                using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Chrome", "chrome.exe", new Target("button", "Forward")) { Title = title }), new ScriptedBrain(t => t.N == 1 ? "click 1 \"Forward\"\ndone" : "done"));
                await rig.Say(said);
                Expect(rig.Desk.Did.Count == clicks && !rig.Asked, $"{title}, “{said}”: {string.Join(", ", rig.Desk.Did)} / {string.Join(", ", rig.Told)}");
            }
        });
    }
}
