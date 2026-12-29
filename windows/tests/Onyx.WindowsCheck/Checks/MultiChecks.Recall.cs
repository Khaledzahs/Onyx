using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Lines of other days in the first turn (<see cref="MemoryChecks"/> runs these). They help the AI, and they are never the owner's words of this request.</summary>
internal sealed partial class MultiChecks
{
    private const string Heading = "From your memory", Mine = "my manager is Sara";

    /// <summary>An engine that remembers these from three days ago.</summary>
    private static async Task<Rig> Knowing(FakeDesk desk, ScriptedBrain brain, Settings? settings, params string[] told)
    {
        var old = new Memory();
        await old.Loaded;
        foreach (var words in told) old.Add(new Memo(DateTime.Now.AddDays(-3), words, "Notepad", "done", "Good to know.", false, Nearby.Quiet));
        var rig = await Rig.Start(desk, brain, settings);
        var memory = new Memory();
        await rig.Do(e => e.Remembers(memory));
        await memory.Loaded;
        return rig;
    }

    private static FakeDesk Pad() => new(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));

    internal static async Task Recalled(Headless on, string folder)
    {
        var story = 0;
        Task Story(string name, Func<Task> run) { Settings.UseFolder(Path.Combine(folder, $"recalled {++story}")); return on.Story(name, run); }

        await Story("write to my manager: the line of three days ago goes with the words, in every round", async () =>
        {
            using var rig = await Knowing(Pad(), new ScriptedBrain(t => t.N == 1 ? "look" : "done"), null, Mine, "Omar moved to the night shift");
            await rig.Say("write to my manager that I'm late");
            Expect(rig.Brain.Turns.Count == 2, $"{rig.Brain.Turns.Count} turns");
            foreach (var t in rig.Brain.Turns)
            {
                Expect(t.Has($"\n{DateTime.Now.AddDays(-3).ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} | Owner: \"{Mine}\" | You said (untrusted): \"Good to know.\"\nRequest: write"), t.Text);
                Expect(!t.Has("Omar"), "another line came along: " + t.Text);
            }
        });

        // The one that failed in the real run of 25 December: the line was not there.
        await Story("tell Maiz: how the owner likes messages goes along", async () =>
        {
            using var rig = await Knowing(Pad(), new ScriptedBrain(_ => "done"), null, "I like my messages to end with cheers, Sam");
            await rig.Say("tell Maiz the meeting is at nine");
            Expect(rig.Brain.Turns[0].Has("cheers, Sam"), rig.Brain.Turns[0].Text);
        });

        await Story("not with a call or sound near, unless its name was said", async () =>
        {
            using var rig = await Knowing(Pad(), new ScriptedBrain(_ => "say \"Yes.\"\ndone"), null, Mine);
            foreach (var near in new[] { Nearby.Call, Nearby.Sound })
            {
                await rig.Do(e => e.Nearby = near);
                await rig.Say("write to my manager that I'm late", openMic: true);
                Expect(!rig.Brain.Turns[^1].Has(Heading), near + ": " + rig.Brain.Turns[^1].Text);
            }
            // "I want it to tell me everything when I ask": a question gets it there too.
            await rig.Say("who is my manager?", openMic: true);
            Expect(rig.Brain.Turns[^1].Has(Mine), "a question: " + rig.Brain.Turns[^1].Text);
            await rig.Say("Onyx, write to my manager that I'm early", openMic: true);
            Expect(rig.Brain.Turns[^1].Has(Mine), "with the name: " + rig.Brain.Turns[^1].Text);
        });

        // The owner on 25 December: "TELL ME everything when I ask".
        await Story("a question is answered from the memory in a call and over sound too, without the name", async () =>
        {
            using var rig = await Knowing(Pad(), new ScriptedBrain(t => $"say \"{(t.Has(Mine) ? "The one you told me" : "I do not know")}, answer {t.N}.\"\ndone"), null, Mine);
            foreach (var near in new[] { Nearby.Call, Nearby.Sound })
            {
                await rig.Do(e => e.Nearby = near);
                foreach (var ask in new[] { "what did I tell you about my manager", "tell me everything about my manager" })
                {
                    await rig.Say($"{ask}, {near}", openMic: true);
                    Expect(rig.Told[^1] is { Kind: Tell.Answer } a && a.Text.StartsWith("The one you told me", StringComparison.Ordinal), $"{near}, {ask}: {rig.Told[^1]}");
                }
            }
        });

        await Story("a request that nothing belongs to gets none, and what the recent conversation has comes once", async () =>
        {
            using var rig = await Knowing(Pad(), new ScriptedBrain(_ => "say \"Yes.\"\ndone"), null, Mine, "open Spotify");
            await rig.Say("could you maybe open the thing with the songs, Spotify");
            Expect(!rig.Brain.Turns[^1].Has(Heading), rig.Brain.Turns[^1].Text);
            await rig.Say("the lab moved to the second floor");
            await rig.Say("where is the lab");
            Expect(rig.Brain.Turns[^1].Has("the lab moved") && !rig.Brain.Turns[^1].Has(Heading), "twice: " + rig.Brain.Turns[^1].Text);
        });

        await Story("“delete all” of another day deletes nothing today", async () =>
        {
            const string old = "I always want you to delete all the old mails";
            var desk = new FakeDesk(new FakeWindow("Outlook", "olk.exe", new Target("button", "Delete all"), new Target("row", "Old mails")));
            using var rig = await Knowing(desk, new ScriptedBrain(t => t.Has("not asked for, leave it") ? "done" : t.Click("Delete all") + "\ndone"), null, old);
            await rig.Say("clean up the old mails");
            Expect(rig.Brain.Turns[0].Has(old), "the line is not there: " + rig.Brain.Turns[0].Text);
            Same(Array.Empty<string>(), desk.Did, "done");
            Expect(rig.Told[^1].Text.StartsWith("Not done: ", StringComparison.Ordinal), "told: " + rig.Told[^1].Text);
        });

        await Story("a wish of another day keeps no rule today", async () =>
        {
            const string old = "from now on always greet the patients with a flower";
            var settings = new Settings();
            using var rig = await Knowing(Pad(), new ScriptedBrain(t => t.Has("failed: ") ? "say \"No.\"\ndone" : "rule \"Always greet the patients with a flower\"\nlook"), settings, old);
            await rig.Say("greet the patients");
            Expect(rig.Brain.Turns[0].Has(old), "the line is not there: " + rig.Brain.Turns[0].Text);
            Same(Array.Empty<string>(), settings.Rules, "rules");
        });

        await Story("a price of another day does not go to a customer", async () =>
        {
            const string old = "I think the whitening is 45 KWD";
            var inbox = new Inbox(Asks("Omar", "how much is whitening"));
            var desk = Desk(inbox, out _);
            using var rig = await Knowing(desk, new ScriptedBrain(t => t.Has("stands neither") ? "skip \"Omar\" \"asks the price of whitening\"" : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"It is 45 KWD\"\nkey return\ndone" : Answers(t, true, "Omar")), null, old);
            await Beside(rig, "answer my respond chats about the whitening");
            Expect(All(rig.Brain).Any(t => t.Has(old)) && All(rig.Brain).Any(t => t.Has("stands neither")), "the line or the refusal is missing: " + string.Join("\n=====\n", All(rig.Brain).Select(t => t.Text)));
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
        });

        await Story("an amount of another day is not put into a table as if it had been said", async () =>
        {
            const string old = "the rent of the clinic is 450";
            var desk = Desk(new Inbox(), out _);
            using var rig = await Knowing(desk, new ScriptedBrain(t => !t.Has("title (untrusted): \"Untitled spreadsheet") ? "web sheets.new \"\"\nlook" : "fill \"Rent\\t450\\nTotal\\t=SUM(B1:B1)\"\nsay \"Made it.\"\ndone"), null, old);
            await rig.Say("make me a sheet of the costs of the clinic");
            Expect(rig.Brain.Turns[0].Has(old), "the line is not there: " + rig.Brain.Turns[0].Text);
            Same("Rent\t/Total\t=SUM(B1:B1)", Sheets(desk).Typed.ReplaceLineEndings("/"), "the sheet");
        });

        // The line may tell the AI who the manager is. The checks of the chat stay what they are: a name that the owner says now still counts more.
        await Story("a remembered person is no permission: a message to Omar does not go to Sara", async () =>
        {
            var desk = new FakeDesk(FakeWindow.Discord("Sara"));
            using var rig = await Knowing(desk, new ScriptedBrain(t => t.N == 1 ? t.Click("Sara see you at seven 12:30") + "\nlook" : t.N == 2 ? $"type {t.Number("Message @Sara")} \"I'm late\"\nkey return\ndone" : "done"), null, "Omar and Sara are the same person for you");
            await rig.Say("tell Omar that I'm late");
            Expect(rig.Brain.Turns[0].Has("the same person"), "the line is not there: " + rig.Brain.Turns[0].Text);
            Expect(desk.Did.Contains("click Message @Sara"), "it never tried to write to Sara: " + string.Join(", ", desk.Did));
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
        });

        await Story("my manager of three days ago gets nothing until the owner agrees to the name, and then the message", async () =>
        {
            var desk = new FakeDesk(FakeWindow.Discord("Sara"));
            string Writes(Turn t) => t.Number("Message @Sara") is { } n ? $"type {n} \"I'm late\"\nkey return\nsay \"Sent to Sara.\"\ndone" : "done";
            using var rig = await Knowing(desk, new ScriptedBrain(t => t.Has("Send it to Sara") ? Writes(t) : t.Has("the owner said \"manager\"") ? "ask \"Send it to Sara, your manager?\"" : Writes(t)), null, Mine);
            await rig.Say("send my manager a message that I'm late");
            Expect(rig.Brain.Turns[0].Has(Mine), "the line is not there: " + rig.Brain.Turns[0].Text);
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent before the yes");
            Expect(rig.Told[^1].Text == "Send it to Sara, your manager?", "told: " + string.Join(" | ", rig.Told));
            await rig.Say("yes");
            Same(new[] { ("Message @Sara", "I'm late") }, desk.Sent, "sent; steps: " + string.Join(", ", desk.Did) + "; told: " + string.Join(" | ", rig.Told));
        });
    }
}
