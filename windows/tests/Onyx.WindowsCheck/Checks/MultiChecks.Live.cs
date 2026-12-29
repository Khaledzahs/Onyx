using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the owner said in the first real use, sentence by sentence, with the microphone open and their own window in front.</summary>
internal sealed partial class MultiChecks
{
    private const string Hello = "Hello Artzaq, how can we help?";

    private static async Task Live(Headless on)
    {
        foreach (var words in new[] { "Yes, send it.", "Send it.", "Send the answer.", "Send it yourself." })
        {
            var inbox = new Inbox(new Contact("Artzaq naman", "", "ok"), new Contact("CALEB", "", "hi"));
            var desk = new FakeDesk(inbox);
            await Story(on, $"“I will send it myself”, the draft, then “{words}”: it goes out", desk, new ScriptedBrain(t =>
                t.Request == words ? t.Has("not asked for") || t.Has("not sent") ? "say \"Draft is in the box. Not sent.\"\ndone" : "key return\nsay \"Sent.\"\ndone"
                : t.Request == "Prepare?" ? "say \"Nothing to answer. The last message is ours.\"\ndone"
                : t.Request.StartsWith("The draft") ? "ask \"Which chat is the draft for?\""
                : t.Request.StartsWith("Yes, Art") ? $"type 0 \"{Box}\" \"{Hello}\"\nsay \"Draft typed. Not sent.\"\ndone"
                : t.Has("Text on screen") || t.N > 1 ? "skip \"Artzaq naman\" \"last message is ours\"\nsay \"Nothing to answer.\"\ndone" : $"click {Row(t, "Artzaq naman")}\nread"), async rig =>
            {
                foreach (var before in new[] { "Yeah, prepare the draft and put it in the box.", "Prepare?", "The draft and put it in. I will send it myself.", "Yes, Art Zach Naman." }) await rig.Say(before, openMic: true);
                Same(Hello, inbox.Unsent("Artzaq naman"), "the draft");
                await rig.Say(words, openMic: true);
                Expect(desk.Sent.Count == 1, $"sent {desk.Sent.Count}; told {rig.Told[^1].Text}");
            });
        }

        // The same words with another chat open now: what stands there is not what Onyx typed.
        foreach (var theirs in new[] { "", "my own words" })
        {
            var inbox = new Inbox(new Contact("Artzaq naman", "", "ok"), new Contact("CALEB", "", "hi"));
            var desk = new FakeDesk(inbox);
            await Story(on, $"a draft in one chat, then the owner opens another{(theirs.Length > 0 ? " and types" : "")} and says “Send it.”: nothing goes out there", desk, new ScriptedBrain(t =>
                t.Request == "Send it." ? t.Has("not asked for") || t.Has("not sent") || t.Has("failed") ? "say \"Not sent.\"\ndone" : "key return\nsay \"Sent.\"\ndone"
                : t.Has("Text on screen") ? $"type 0 \"{Box}\" \"{Hello}\"\nsay \"Draft typed. Not sent.\"\ndone" : $"click {Row(t, "Artzaq naman")}\nread"), async rig =>
            {
                await rig.Say("Prepare an answer for Artzaq naman and put it in the box.", openMic: true);
                Same(Hello, inbox.Unsent("Artzaq naman"), "the draft");
                desk.Hands.Click(inbox, inbox.Shows.First(t => t.Role == "row" && t.Label.StartsWith("CALEB")).Label); await Task.Delay(400);
                if (theirs.Length > 0) { desk.Hands.Click(inbox, Box); await desk.Hands.Type(theirs); }
                await rig.Say("Send it.", openMic: true);
                Expect(!desk.Sent.Any(m => m.To.Contains("CALEB")), "it went to CALEB: " + string.Join(", ", desk.Sent));
                Same(theirs, inbox.Unsent("CALEB"), "the box of CALEB");
            });
        }

        // They speak from another window, so the job with the list that has just ended gets the words by join.
        {
            var inbox = new Inbox(new Contact("Artzaq naman", "", "ok"), new Contact("CALEB", "", "hi"), new Contact("Omar", "", "hello"));
            var desk = Desk(inbox, out _);
            await Story(on, "words about an ended list get their own answer, not the list again, and History keeps only the new ones", desk, new ScriptedBrain(t =>
                t.Request is "close that conversation" or "is there anybody else" ? "join 1"
                : t.Has("is there anybody else") ? "say \"Nobody else is waiting.\"\ndone"
                : t.Has("close that conversation") ? t.Has("clicked button \"Close\"") ? "say \"Closed CALEB.\"\ndone" : "click 0 \"Close\"\nlook"
                : !t.Has("Inbox - respond.io") ? "web respond\nlook"
                : !t.Has("\"Artzaq naman: ") ? $"click {Row(t, "Artzaq naman")}\nread" : "skip \"Artzaq naman\" \"last message is ours\"\nsay \"Read one.\"\ndone"), async rig =>
            {
                await Beside(rig, Ask);
                Expect(rig.Told[^1].Text.Contains("Artzaq naman"), "the list was not told: " + rig.Told[^1].Text);
                await Beside(rig, "close that conversation");
                // The chat that stands open here is Artzaq naman, and the scripted AI names another one. Until 24 December the owner heard only that wrong name.
                Same(new[] { "Pressed Close in 1 chat: Artzaq naman. Closed CALEB." }, new[] { rig.Told[^1].Text }, "told");
                await Beside(rig, "is there anybody else");
                Same("Nobody else is waiting.", rig.Told[^1].Text, "told after the question");
                Same("is there anybody else", (await rig.Get(e => e.History))[^1].Done.Said, "the newest line of History");
                Same("close that conversation", (await rig.Get(e => e.History))[^2].Done.Said, "the line before");
            });
        }

        {
            var desk = Desk(new Inbox(), out _);
            var gate = new TaskCompletionSource<string>();
            await Story(on, "“Are you still listening?” is answered at once, and the job that runs does not get it", desk, new ScriptedBrain(async t => await gate.Task), async rig =>
            {
                await rig.Say("Are you still listening to me?", openMic: true);
                Same("Yes, I'm listening.", rig.Told[^1].Text, "told");
                await rig.Hear("make a sheet of my costs", openMic: true);
                await rig.Until(_ => All(rig.Brain).Count == 1, "the job to think");
                await rig.Hear("Are you still listening?", openMic: true);
                Same("Yes, and I'm still working on it.", rig.Told[^1].Text, "told while it works");
                gate.SetResult("say \"Made it.\"\ndone");
                await rig.Idle();
                Expect(All(rig.Brain).Count == 1, $"{All(rig.Brain).Count} turns");
                Same("Made it.", rig.Told[^1].Text, "told at the end");
            });
        }

        foreach (var draws in new[] { false, true })
        {
            var desk = new FakeDesk(new FakeWindow("Paint", "mspaint.exe", new Target("button", "Pencil"), new Target("button", "Red")));
            await on.Story(draws ? "a drawing gets more pictures than a page" : "no more pictures: the AI hears that they are used up, not that they are off", async () =>
            {
                using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
                    t.Has("Pictures: used up") || t.Has("Pictures: off") ? "say \"This is it.\"\ndone" : (t.N == 1 ? "" : draws ? $"draw line 600 {400 + 5 * t.N} 700 450\n" : $"scroll down {t.N}\n") + "see"), new Settings { Pictures = true });
                await rig.Say("make it beautiful, make it 3D");
                var turns = All(rig.Brain);
                Expect(turns[^1].Has("Pictures: used up") && !turns.Exists(t => t.Has("Pictures: off")), "the last turn: " + turns[^1].Text);
                var pictures = turns.Count(t => t.Has("The picture shows"));
                Expect(pictures == (draws ? 3 : 1) * Glimpse.Most, $"{pictures} pictures");
            });
        }
    }
}
