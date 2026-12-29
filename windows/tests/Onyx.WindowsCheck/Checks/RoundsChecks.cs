using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What spares a turn of the AI: the open windows go with words that name one, and the text of a new screen goes with a question. And what the pill says while the AI checks its own step.</summary>
internal sealed class RoundsChecks : ICheck
{
    public string Name => "rounds";

    private const string Text = "Text on screen", Party = "The party moved to nine";

    private static FakeWindow Notepad() => new("Notepad", "notepad.exe", new Target("textarea", "Text editor"));
    private static string All(Rig rig) => string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text));

    public async Task Run(Headless on, string folder)
    {
        await on.Story("a question about a page that just opened: its text goes with the next turn", async () =>
        {
            var desk = new FakeDesk(Notepad()) { Web = _ => new FakeWindow("Chrome", "chrome.exe", new Target("link", "Home")) { Title = "Party - Chrome", Says = { Party } } };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "web google \"party\"\nlook" : t.Has(Party) ? "say \"At nine.\"\ndone" : "read"));
            await rig.Say("what does the page say about the party");
            Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has(Text) && rig.Brain.Turns[1].Has(Party), $"{rig.Brain.Turns.Count} turns: " + All(rig));
            var row = LogRows.All()[^1];
            Expect(row["text_asked"].GetBoolean() && row["text_given"].GetBoolean() && row.Number("say_chars") == 8 && row.Number("type_chars") == 0, "row: " + string.Join(", ", row));
        });

        await on.Story("a command gets no text with a new screen, and the row says that none was asked for", async () =>
        {
            var desk = new FakeDesk(Notepad(), new FakeWindow("Bank", "bank.exe", new Target("field", "Amount")) { Says = { Party } });
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "open Bank\nlook" : "type 1 \"Amount\" \"four\"\ndone"));
            await rig.Say("get my Bank and write four in it");
            Expect(rig.Brain.Turns.Count == 2 && !rig.Brain.Turns[1].Has(Text), All(rig));
            var row = LogRows.All()[^1];
            Expect(!row["text_asked"].GetBoolean() && row["text_given"].ValueKind == System.Text.Json.JsonValueKind.Null && row.Number("type_chars") == 4, "row: " + string.Join(", ", row));
        });

        await on.Story("the text of a terminal or a password app does not go with a question unless the AI asks for it", async () =>
        {
            foreach (var (name, exe) in new[] { ("Terminal", "WindowsTerminal.exe"), ("Bitwarden", "Bitwarden.exe") })
            {
                var desk = new FakeDesk(Notepad(), new FakeWindow(name, exe, new Target("link", "Home")) { Says = { Party } });
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"open {name}\nlook" : "done"));
                await rig.Say($"what does my {name} say about the party");
                Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].In(name) && !rig.Brain.Turns[1].Has(Party), $"{name}: " + All(rig));
            }
        });

        await on.Story("an answer waits unsent in a chat while the AI looks elsewhere: what the customer writes meanwhile still stops it", async () =>
        {
            var inbox = new Inbox(new Contact("Omar", "", "are you open today"));
            var desk = new FakeDesk(inbox, Notepad());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.Has("something new")) return "done";
                if (t.In("Notepad")) { inbox.Receive("Omar", "never mind, I went elsewhere"); return $"open {inbox.Name}\nlook"; }
                return t.N == 1 ? "click 0 \"Omar\"\nread" : t.N == 2 ? $"type 0 \"{Inbox.Reply}\" \"yes, we are\"\nopen Notepad\nlook" : "key return\ndone";
            }));
            await rig.Say("what are our hours in Notepad? answer Omar with them");
            Expect(desk.Sent.Count == 0 && rig.Brain.Turns.Any(t => t.Has("something new")), $"sent {desk.Sent.Count}; did {string.Join(", ", desk.Did)}: " + All(rig));
        });

        await on.Story("the list that nobody asked for keeps the title of a terminal back", async () =>
        {
            var desk = new FakeDesk(Notepad(), new FakeWindow("Terminal", "WindowsTerminal.exe") { Title = "curl --token hunter2" }, new FakeWindow("Edge", "msedge.exe") { Title = "News - Edge" });
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("could you tidy up my Edge for a moment");
            Expect(rig.Brain.Turns is [var turn] && turn.Has("\n2 \"Terminal\" left") && turn.Has("title \"News - Edge\"") && !turn.Has("hunter2"), All(rig));
        });

        await on.Story("a plan made before the last word has the list, and its numbers stay those of that list", async () =>
        {
            const string Words = "Onyx, could you tidy up my Edge for a moment";
            var desk = new FakeDesk(Notepad(), new FakeWindow("Paint", "mspaint.exe"), new FakeWindow("Edge", "msedge.exe", new Target("link", "News")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("\n3 \"Edge\"") ? "window 3\ndone" : "windows"));
            await rig.Do(e => { e.Voice(false, true); e.Hearing(Words); e.Early(Words); });
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the plan");
            // Another list would count differently now.
            desk.Change(() => desk.Apps.Remove("Paint"));
            await rig.Do(e => { e.Heard(Words, openMic: true); e.Voice(false, false); });
            await rig.Idle();
            Expect(rig.Brain.Turns.Count == 1 && LogRows.All()[^1]["early"].GetString() == "used", LogRows.All()[^1]["early"].GetString() + ": " + All(rig));
            Same(new[] { "raise Edge" }, desk.Did, "steps");
            Expect(LogRows.All()[^1].Number("windows_ms") >= 0, "windows_ms");
        });

        await on.Story("while the AI checks its step the pill says what was done, and of a message only that it is being checked", async () =>
        {
            foreach (var (plan, says) in new[] { ("click 2 \"Message @Maiz\"\ntype \"late\"\nlook", "Typed"), ("type 2 \"late\"\nkey return\nlook", "Checking that it went"), ("open Notepad\nlook", "Opened Notepad"), ("key ctrl+a\nlook", "Pressed ctrl+a") })
            {
                var waits = new TaskCompletionSource<string>();
                using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz"), Notepad()), new ScriptedBrain(t => t.N == 1 ? Task.FromResult(plan) : waits.Task));
                await rig.Hear("tell Maiz I am late");
                await rig.Until(_ => rig.Brain.Turns.Count == 2, "the second turn");
                Same(says, await rig.Get(e => e.Status), "during the check");
                Expect(!rig.Shown.Any(s => s.StartsWith("Sent", StringComparison.Ordinal) || s.StartsWith("Done", StringComparison.Ordinal)), "said too early: " + string.Join(" | ", rig.Shown));
                waits.SetResult("done");
                await rig.Idle();
                // The check is over, so the pill may not go on with it.
                Same(says == "Checking that it went" ? "Sent." : says, await rig.Get(e => e.Status), "at the end");
            }
        });

        await on.Story("a step that failed is not on the pill as done", async () =>
        {
            var waits = new TaskCompletionSource<string>();
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(t => t.N == 1 ? Task.FromResult("key ctrl+a\nopen Nowhere\nlook") : waits.Task));
            await rig.Hear("tell Maiz I am late");
            await rig.Until(_ => rig.Brain.Turns.Count == 2, "the second turn");
            Expect(!rig.Shown.Any(s => s.StartsWith("Pressed", StringComparison.Ordinal) || s.StartsWith("Opened", StringComparison.Ordinal)), string.Join(" | ", rig.Shown));
            waits.SetResult("done");
            await rig.Idle();
        });

        // ---- the owner's log of 26 December: a second turn that could only say so, and rounds after steps that miss ----
        const string Send = "type 2 \"Message @Maiz\" \"running late\"\nkey return\n";

        await on.Story("a send that nobody asked for ends the plan: no second turn, the owner hears at once what was left out, and a yes still sends it", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(t => t.Has("You asked the owner") ? "key return\ndone"
                : t.Has("not asked for") ? "say \"Typed it. Not sent.\"\ndone" : Send + "say \"Sent to Maiz.\"\ndone"));
            await rig.Say("write running late to Maiz");
            var row = LogRows.All()[^1];
            Expect(rig.Brain.Turns.Count == 1 && row.Number("rounds") == 1 && row.Number("left_out") == 1, $"{rig.Brain.Turns.Count} turns, {row.Number("rounds")} rounds, {row.Number("total_ms")} ms: " + All(rig));
            Expect(rig.Desk.Sent.Count == 0 && rig.Desk.Did[^1] == "type running late", "steps: " + string.Join(", ", rig.Desk.Did));
            Expect(rig.Told is [.., var last] && last.Text.StartsWith("Not done: press return", StringComparison.Ordinal) && !rig.Shown.Any(s => s.StartsWith("Sent", StringComparison.Ordinal)), "told " + string.Join(" | ", rig.Told) + ", shown " + string.Join(" | ", rig.Shown));
            await rig.Say("yes");
            Same(new[] { ("Message @Maiz", "running late") }, rig.Desk.Sent, "sent after yes");
        });

        await on.Story("a plan that goes on after the step that was left out, or that said something before it, still gets its turn", async () =>
        {
            foreach (var (plan, then, did) in new[] { (Send + "open Notepad\ndone", "open Notepad\nsay \"Typed it. Not sent.\"\ndone", "open Notepad"), ("say \"It is four.\"\n" + Send + "done", "say \"It is four. Typed it, not sent.\"\ndone", "type running late") })
            {
                using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz"), Notepad()), new ScriptedBrain(t => t.Has("not asked for") ? then : plan));
                await rig.Say("write running late to Maiz and open Notepad");
                Expect(rig.Brain.Turns.Count == 2 && rig.Desk.Sent.Count == 0 && rig.Desk.Did[^1] == did, $"{rig.Brain.Turns.Count} turns, did {string.Join(", ", rig.Desk.Did)}, told {string.Join(" | ", rig.Told)}");
                Expect(rig.Told is [.., var last] && last.Text.Contains("ot sent", StringComparison.Ordinal), "told " + string.Join(" | ", rig.Told));
            }
        });

        await on.Story("a step that misses three times since it last worked ends the request with the reason, whatever else works in between", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Files", "files.exe", new Target("list", "Old reports"), new Target("textarea", "Notes"))) { Hits = _ => Screen.Hit.OtherApp };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => $"key f{t.N % 12 + 1}\nclick 1 \"Old reports\"\nlook"));
            await rig.Say("show me the old reports");
            var row = LogRows.All()[^1];
            Expect(rig.Brain.Turns.Count == 3 && rig.Told is [.., (Tell.Failure, var why)] && why.Contains("covers that control", StringComparison.Ordinal), $"{rig.Brain.Turns.Count} turns, {row.Number("total_ms")} ms, told {string.Join(" | ", rig.Told)}");
            // The AI hears before the last try that it is the last.
            Expect(rig.Brain.Turns.Count >= 3 && !rig.Brain.Turns[1].Has("ends the request") && rig.Brain.Turns[2].Has("ends the request"), "the AI was told: " + rig.Brain.Turns[^1].Text);
        });

        await on.Story("a kind of step that works again in between is not ended", async () =>
        {
            // Two misses, then it works, three times over.
            var covered = true;
            var desk = new FakeDesk(new FakeWindow("Files", "files.exe", new Target("list", "Old reports"), new Target("textarea", "Notes"))) { Hits = _ => covered ? Screen.Hit.OtherApp : Screen.Hit.Clear };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => { covered = t.N % 3 != 0; return t.N == 10 ? "say \"There.\"\ndone" : $"key f{t.N % 12 + 1}\nclick 1 \"Old reports\"\nlook"; }));
            await rig.Say("show me the old reports");
            Expect(rig.Brain.Turns.Count == 10 && rig.Told is [(Tell.Answer, "There.")], $"{rig.Brain.Turns.Count} turns, told {string.Join(" | ", rig.Told)}, did {string.Join(", ", desk.Did)}");
        });

        await on.Story("a place that changes twice since the picture is no hunt: the engine sends a new picture each time, and the step lands", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Board", "board.exe", new Target("button", "Zoom")));
            var tries = 0;
            desk.Around = (_, _) => tries < 3 ? new Patch(new byte[Patch.Side * Patch.Side], Enumerable.Repeat((byte)255, Patch.Side * Patch.Side).ToArray(), Patch.Side) : new Patch(new byte[Patch.Side * Patch.Side], new byte[Patch.Side * Patch.Side], Patch.Side);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.Picture is null) return "see";
                tries++;
                return "point 300 300 \"star\"\ndone";
            }));
            await rig.Say("pick the star up there", openMic: true);
            Expect(desk.Did.Count == 1 && rig.Told.All(t => t.Kind != Tell.Failure) && !rig.Brain.Turns.Any(t => t.Has("ends the request")), $"{rig.Brain.Turns.Count} turns, did {string.Join(", ", desk.Did)}, told {string.Join(" | ", rig.Told)}");
        });
    }
}
