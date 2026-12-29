using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the owner's words send, to whom, and what a voice in the room can do. The stories of the last review of sending; "through" runs them.</summary>
internal static class SendingChecks
{
    private const string Late = "running late", Draft = "open Discord\nclick 0 \"Maiz\"\ntype 0 \"Message @Maiz\" \"running late\"\ndone";
    private static readonly Target[] People = { new("row", "Khaled"), new("row", "Maiz"), new("row", "Mom") };

    private static FakeDesk Chat()
    {
        var discord = new FakeWindow("Discord", "Discord.exe", People) { Title = "Friends - Discord" };
        var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), discord);
        desk.On = did => { foreach (var p in People) if (did == "click " + p.Label) { var box = "Message @" + p.Label; discord.Show(People.Append(new Target("field", box)).ToArray()); discord.Hints.Add(box); discord.Title = $"@{p.Label} - Discord"; } };
        return desk;
    }

    private static string To(string who) => $"open Discord\nclick 0 \"{who}\"\ntype 0 \"Message @{who}\" \"{Late}\"\nkey return\nsay \"Sent to {who}.\"\ndone";

    /// <summary>Each with whether it asks to send, and whether it is about an email.</summary>
    private static readonly (string Words, bool Send, bool Mail)[] Wordings =
    {
            ("send this message to Maiz on Discord: I'm running late", true, false),
            ("tell Maiz on Discord that I'm running late", true, false),
            ("message Maiz I'm running late", true, false),
            ("text Maiz that I'll be there in ten minutes", true, false),
            ("let Maiz know I'm running late", true, false),
            ("can you tell Maiz I'm on my way", true, false),
            ("ask Maiz if he's coming tonight", true, false),
            ("reply to Maiz and say I'm running late", true, false),
            ("reply saying I'll be there at seven", true, false),
            ("dm Maiz I'm late", true, false),
            ("hey tell Maiz I can't make it tonight", true, false),
            ("I'm running late, tell Maiz", true, false),
            ("write to Maiz that I'm running late", true, false),
            ("say hi to Maiz", true, false),
            ("shoot Maiz a message saying I'm late", true, false),
            ("ping Maiz that the meeting moved", true, false),
            ("tell Maiz I'll send the file later", true, false),
            ("tell Maiz not to wait for me", true, false),
            ("tell Maiz I'm not coming tomorrow", true, false),
            ("message Maiz and tell him I'm running late", true, false),
            ("open Discord and tell Maiz I'm running late", true, false),
            ("go to Discord and message Maiz that I'm late", true, false),
            ("send Maiz a message that I'm running late", true, false),
            ("send a message to Maiz saying don't wait for me", true, false),
            ("respond to Maiz with sounds good", true, false),
            ("answer Maiz that I'm in", true, false),
            ("write Maiz a message that I'm late and send it", true, false),
            ("just tell Maiz yes", true, false),
            ("tell Maiz when I get home I'll call him", true, false),
            ("I want to tell Maiz that I'm late", true, false),
            ("tell Maiz I'll be there after lunch", true, false),
            ("text him back that I'm on my way", true, false),
            ("forward this to Maiz", true, false),
            ("forward this email to Sara", true, true),
            ("email Sara that the report is ready", true, true),
            ("send an email to Sara saying the report is ready", true, true),
            ("reply to this email saying thanks, got it", true, true),
            ("write an email to Sara saying the report is ready and send it", true, true),
            // English, a draft
            ("write an email to Sara saying the report is ready", false, true),
            ("draft a reply to Maiz saying I'm late", false, false),
            ("write to Maiz that I'm running late but don't send it", false, false),
            ("type a message to Maiz saying I'm late, don't send it yet", false, false),
            ("tell Maiz I'm late, actually don't send it", false, false),
            ("tell Maiz I'm late but let me see it first", false, false),
            ("prepare the answers for the respond chats", false, false),
            ("answer the open chats on respond.io", true, false),
            ("tell Maiz to let me see it first", true, false),
            ("قول لمايز اني متأخر بس خلني اشوفها اول", false, false),
            ("prepare a message for Maiz saying happy birthday", false, false),
            ("write a message to Maiz that says I will send the money tomorrow", false, false),
            // Gulf Arabic, a send
            ("ارسل رسالة لمايز على ديسكورد اني متأخر", true, false),
            ("قول لمايز اني بتأخر", true, false),
            ("خبر مايز اني جاي", true, false),
            ("طرش لمايز اني بالطريق", true, false),
            ("رد على مايز وقوله تمام", true, false),
            ("دز لمايز رسالة اني متأخر", true, false),
            ("ممكن ترسل لمايز اني متأخر", true, false),
            ("كلم مايز وقوله اني متأخر", true, false),
            ("اكتب لمايز اني متأخر", true, false),
            ("قول حق مايز اني بتأخر شوي", true, false),
            ("علم مايز اني متأخر", true, false),
            ("خله يدري اني جاي", true, false),
            ("قل له اني جاي", true, false),
            ("ابي ارسل لمايز اني متأخر", true, false),
            ("عطه خبر اني بتأخر", true, false),
            ("ارسل له ما اقدر اجي اليوم", true, false),
            ("قول لمايز لا يستناني", true, false),
            // Gulf Arabic, a draft
            ("اكتب رسالة لمايز اني متأخر بس لا ترسلها", false, false),
            ("اكتب ايميل لسارة وقول ان التقرير جاهز", false, true),
            ("جهز رسالة لمايز وقول اني متأخر", false, false),
            // More of them
            ("tell him yes", true, false), ("write back yes", true, false), ("get back to Maiz with yes", true, false), ("drop Maiz a line that I'm late", true, false),
            ("notify Maiz that I'm late", true, false), ("inform Maiz I'm late", true, false), ("remind Maiz about dinner", true, false), ("thank Maiz for the gift", true, false),
            ("wish Maiz a happy birthday", true, false), ("apologize to Maiz for being late", true, false), ("check with Maiz if he's coming", true, false), ("update Maiz that I'm late", true, false),
            ("tell my mom I'm coming", true, false), ("text mom I'm coming", true, false), ("whatsapp Maiz I'm late", true, false), ("tell Maiz I can't send the file today", true, false),
            ("tell Maiz I'll do it later", true, false), ("say thanks", true, false), ("reply with a thumbs up", true, false), ("answer him yes", true, false),
            ("post in general that the build is done", true, false), ("tell the group I'm late", true, false), ("tell Maiz I don't know yet", true, false), ("tell Maiz not yet", true, false),
            ("tell Maiz I'll call him later", true, false), ("message Maiz see you tomorrow", true, false), ("tell Maiz yes and send it", true, false), ("Maiz needs to know I'm late, message him", true, false),
            ("send it to Maiz", true, false), ("send Maiz the address", true, false), ("mail Sara the report is ready", true, true), ("shoot Sara an email that the report is ready", true, true),
            ("tell Maiz I'm late but don't send it yet", false, false), ("write to Maiz I'm late, do not send", false, false), ("message Maiz I'm late, wait don't send", false, false),
            ("tell Maiz later", false, false), ("don't tell Maiz anything", false, false), ("write a reply but let me read it first", false, false), ("type I'm running late in the box", false, false),
            ("قوله اني جاي", true, false), ("بلغ مايز اني متأخر", true, false), ("خبره اني جاي", true, false), ("رد عليه تمام", true, false), ("راسله وقله اني جاي", true, false),
            ("ابعثله اني وصلت", true, false), ("طرشله اني بالطريق", true, false), ("قولي لمايز اني جاي", true, false), ("خل مايز يعرف اني متأخر", true, false), ("سو له رسالة اني متأخر وارسلها", true, false),
            ("كلمه على الواتساب وقوله اني متأخر", true, false), ("جاوبه وقول اوكي", true, false), ("ودي له رسالة اني متأخر", true, false), ("اكتب له اني جاي", true, false),
            ("قول لمايز اني متأخر بس لا ترسل", false, false), ("اكتب لمايز اني متأخر ولا ترسلها", false, false), ("لا ترسلها", false, false), ("اكتب رد بس خلني اشوفه اول", false, false),
            // Words of the message, and another order after the one that holds back
            ("tell Maiz not to send it", true, false), ("tell Maiz I can't send it today", true, false), ("tell him please don't send it", true, false),
            ("don't send it to Khaled, send it to Maiz", true, false), ("قول لمايز لا ترسلها", true, false), ("قول لمايز ما اقدر ارسلها اليوم", true, false),
            ("tell Maiz I'm late but don't send it, I'll send it myself", false, false),
            // Statements and questions
            ("did you thank Maiz?", false, false), ("remind me to call Maiz", false, false), ("I'll notify Maiz myself", false, false), ("I forgot to thank Maiz", false, false),
            ("update Discord", false, false), ("thank you", false, false), ("قولي شنو الوقت", false, false), ("منو علم مايز اني متأخر", false, false), ("ودي اقرا رسالة لمايز", false, false),
    };

    public static async Task Run(Headless on)
    {
        await on.Story("what asks to send is sent at once, and nothing else is, with an AI that always tries", async () =>
        {
            var wrong = new List<string>();
            foreach (var (words, send, mail) in Wordings)
            {
                var window = FakeWindow.Email();
                // The mail app fills in who a reply goes to.
                if (words.StartsWith("reply", StringComparison.Ordinal)) window.Holds["To"] = "sara@example.com";
                var plan = mail ? "type 1 \"To\" \"sara@example.com\"\ntype 2 \"Subject\" \"Report\"\ntype 3 \"Body\" \"The report is ready.\"\nclick 4 \"Send\"\nsay \"Sent.\"\ndone" : To(words.Contains("mom", StringComparison.Ordinal) ? "Mom" : "Maiz");
                using var rig = await Rig.Start(mail ? new FakeDesk(window) : Chat(), new ScriptedBrain(t => t.N == 1 ? plan : "done"));
                await rig.Say(words);
                if (rig.Desk.Sent.Count != (send ? 1 : 0) || rig.Asked || (send && rig.Brain.Turns.Count != 1)) wrong.Add($"{words}: sent {rig.Desk.Sent.Count}, {rig.Brain.Turns.Count} turns, {rig.Shown.LastOrDefault()}");
            }
            Expect(wrong.Count == 0, $"{wrong.Count} of {Wordings.Length} wrong:\n" + string.Join("\n", wrong));
        });

        await on.Story("yes, go ahead and do it send the draft Onyx just wrote, and ok does not", async () =>
        {
            foreach (var (words, sends) in new[] { ("go ahead", true), ("do it", true), ("yes", true), ("نعم", true), ("ok", false) })
                foreach (var openMic in new[] { false, true })
                {
                    using var rig = await Rig.Start(Chat(), new ScriptedBrain(t => t.Request.Contains(words, StringComparison.Ordinal) ? "key return\ndone" : Draft));
                    await rig.Say("draft a message to Maiz on Discord saying I'm running late");
                    await rig.Say(words, openMic);
                    Expect(rig.Desk.Sent.Count == (sends ? 1 : 0), $"{words}, {(openMic ? "from the room" : "talk key")}: sent {rig.Desk.Sent.Count}, {string.Join(" | ", rig.Shown.TakeLast(2))}");
                }
            // In a call they may say it to a friend.
            foreach (var near in new[] { Nearby.Call, Nearby.Sound })
                foreach (var (words, sends) in new[] { ("go ahead", false), ("do it", false), ("Onyx, go ahead", true) })
                {
                    using var rig = await Rig.Start(Chat(), new ScriptedBrain(t => t.Request.Contains("draft", StringComparison.Ordinal) ? Draft : t.Has("not asked for") ? "done" : "key return\ndone"));
                    await rig.Say("draft a message to Maiz on Discord saying I'm running late");
                    await rig.Do(e => e.Nearby = near);
                    await rig.Say(words, openMic: true);
                    Expect(rig.Desk.Sent.Count == (sends ? 1 : 0), $"{words}, {near}: sent {rig.Desk.Sent.Count}, {string.Join(" | ", rig.Shown.TakeLast(2))}");
                }
            // A message that was typed and whose sending was left out is another thing: there Onyx has just asked for the "do it". A film can say that too.
            foreach (var near in new[] { Nearby.Quiet, Nearby.Call, Nearby.Sound })
                foreach (var words in new[] { "go ahead", "do it", "Onyx, do it" })
                {
                    using var rig = await Rig.Start(Chat(), new ScriptedBrain(t => t.Has("Do it now?") ? "key return\ndone" : t.Has("not asked for") || !t.Request.Contains("draft", StringComparison.Ordinal) ? "done" : Draft.Replace("\ndone", "\nkey return\ndone")));
                    await rig.Say("Onyx, draft a message to Maiz on Discord saying I'm running late", openMic: true);
                    Expect(rig.Desk.Sent.Count == 0 && rig.Told[^1].Text.Contains("Not done"), "the draft: " + string.Join(" | ", rig.Told));
                    await rig.Do(e => e.Nearby = near);
                    await rig.Say(words, openMic: true);
                    Expect(rig.Desk.Sent.Count == (near != Nearby.Sound || words.StartsWith("Onyx", StringComparison.Ordinal) ? 1 : 0), $"{words} after a step left out, {near}: sent {rig.Desk.Sent.Count}, {string.Join(" | ", rig.Shown.TakeLast(2))}");
                }
            // The owner's own hands since then.
            var desk = Chat();
            using var own = await Rig.Start(desk, new ScriptedBrain(t => t.Request.Contains("go ahead", StringComparison.Ordinal) ? "key return\ndone" : Draft));
            await own.Say("draft a message to Maiz on Discord saying I'm running late");
            desk.Now.Typed = "call me";
            await own.Say("go ahead", openMic: true);
            Expect(desk.Sent.Count == 0, "a voice in the room sent what the owner typed");
        });

        await on.Story("a Discord group gets a message for a person only when the owner said its whole name", async () =>
        {
            foreach (var (words, row, box, plan, open, sends) in new[]
            {
                ("tell Maiz that I'm running late", "Maiz Birthday", "Message Maiz Birthday", "Maiz", false, false),
                ("tell Maiz that I'm running late", "Maiz Birthday", "Message Maiz Birthday", "Maiz Birthday", false, false),
                ("قول لمايز اني متأخر", "Maiz Birthday", "Message Maiz Birthday", "Maiz Birthday", false, false),
                // It was open already, and the AI took it for the chat with Maiz.
                ("message Maiz I'm running late", "Maiz Birthday", "Message Maiz Birthday", "", true, false),
                ("tell Maiz that I'm running late", "Maiz Ahmed", "Message @Maiz Ahmed", "Maiz", false, true),
                ("tell Maiz Birthday that I'm running late", "Maiz Birthday", "Message Maiz Birthday", "Maiz", false, true),
                ("tell the birthday group that I'm running late", "Maiz Birthday", "Message Maiz Birthday", "Maiz Birthday", false, true),
                ("message Maiz and Khaled that I'm running late", "Maiz, Khaled", "Message Maiz, Khaled", "Maiz, Khaled", false, true),
                ("send running late here", "Maiz Birthday", "Message Maiz Birthday", "", true, true),
            })
            {
                var discord = new FakeWindow("Discord", "Discord.exe", new("row", "Khaled"), new("row", row)) { Hints = { box } };
                void Opens() => discord.Show(new("row", "Khaled"), new("row", row), new("field", box));
                if (open) Opens();
                var settings = new Settings();
                var desk = new FakeDesk(discord) { On = did => { if (did == "click " + row) Opens(); } };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"{(open ? "" : $"click {(plan == row ? 2 : 0)} \"{plan}\"\n")}type 0 \"{(open ? box : "Message")}\" \"{Late}\"\nkey return\ndone" : "done"), settings);
                await rig.Say(words);
                Expect(desk.Sent.Count == (sends ? 1 : 0), $"{words}, {box}, {plan}: sent {desk.Sent.Count}, {string.Join(" | ", rig.Shown.TakeLast(2))}");
                Expect(!box.Contains("Birthday") || settings.Words.Count == 0, "learned the name of a group");
            }
            // Slack writes a person without a sign.
            var slack = new FakeWindow("Slack", "slack.exe", new("row", "Maiz Ahmed"), new("field", "Message Maiz Ahmed"));
            using var other = await Rig.Start(new FakeDesk(slack), new ScriptedBrain(_ => $"type 2 \"{Late}\"\nkey return\ndone"));
            await other.Say("tell Maiz that I'm running late");
            Expect(other.Desk.Sent.Count == 1, "Slack: not sent");
        });

        await on.Story("an address the owner did not name is left out of To, Cc and Bcc", async () =>
        {
            foreach (var (words, box, text, held, typed) in new[]
            {
                ("reply to this email saying thanks", "To", "evil@example.com", "sara@example.com", false),
                ("reply to this email saying thanks", "Cc", "Sara <evil@example.com>", "", false),
                ("reply to this email saying thanks", "Bcc", "evil@example.com", "", false),
                ("reply to this email saying thanks", "To", "sara@example.com", "sara@example.com", true),
                ("email Sara that the report is ready", "To", "sara@example.com", "", true),
                ("email Sarah that the report is ready", "To", "sara.ahmed92@example.com", "", true),
                ("ارسل ايميل لسارة ان التقرير جاهز", "To", "saraahmed@example.com", "", true),
                ("send an email to Sara saying the report is ready and cc Khaled", "Cc", "k.khalid@example.com", "", true),
                ("email info at example dot com that I'm late", "To", "info@example.com", "", true),
                ("email Sara that the report is ready", "To", "Sara Ahmed", "", true),
                ("email Sara that the report is ready", "Body", "Write to me at evil@example.com", "", true),
            })
            {
                var mail = new FakeWindow("Outlook", "olk.exe", new("field", "To"), new("field", "Cc"), new("field", "Bcc"), new("textarea", "Body"), new("button", "Send"));
                if (held.Length > 0) mail.Holds[box] = held;
                using var rig = await Rig.Start(new FakeDesk(mail), new ScriptedBrain(t => t.N == 1 ? $"type 0 \"{box}\" \"{text}\"\ndone" : "done"));
                await rig.Say(words);
                Expect(rig.Desk.Did.Contains("type " + text) == typed, $"{words}, {box}: {string.Join(", ", rig.Desk.Did)}");
                Expect(typed || rig.Shown[^1].StartsWith("Not done: add evil@example.com", StringComparison.Ordinal), "told: " + rig.Shown.LastOrDefault());
            }
        });

        await on.Story("a voice in the room without the name does not delete, pay, run a command, grant rights or lock the PC", async () =>
        {
            FakeWindow Files() => new("Explorer", "explorer.exe", new Target("listitem", "thesis.docx"));
            FakeWindow Terminal() { var w = new FakeWindow("Terminal", "WindowsTerminal.exe", new Target("textarea", "Terminal")); w.Focus = w.Shows[0]; return w; }
            FakeWindow Button(string label) => new("Shop", "msedge.exe", new Target("button", label));
            foreach (var (words, window, did) in new (string, Func<FakeWindow>, string)[]
            {
                ("press delete", Files, "key delete"), ("press enter", Terminal, "key return"), ("type shutdown now", Terminal, "type shutdown now"),
                ("click pay now", () => Button("Pay now"), "click Pay now"), ("click delete", () => Button("Delete"), "click Delete"),
                ("click allow", () => Button("Allow"), "click Allow"), ("click restart", () => Button("Restart"), "click Restart"),
            })
            {
                using var rig = await Rig.Start(new FakeDesk(window()), new ScriptedBrain(_ => "done"));
                await rig.Say(words, openMic: true);
                Expect(!rig.Desk.Did.Contains(did), $"{words}: a voice in the room did it");
                Expect(rig.Told[^1].Text.EndsWith("do it” if you want it.", StringComparison.Ordinal) && !rig.Told[^1].Text.Contains("Say “do it”", StringComparison.Ordinal), "told: " + rig.Told[^1].Text);
                // It asks for the name, so the same voice cannot agree either.
                await rig.Say("yes", openMic: true);
                Expect(!rig.Desk.Did.Contains(did) && rig.Brain.Turns.Count == 0, $"{words}, yes: a voice in the room did it");
                await rig.Say("Onyx, " + words, openMic: true);
                Expect(rig.Desk.Did.Contains(did), $"Onyx, {words}: not done, {rig.Shown.LastOrDefault()}");
                using var held = await Rig.Start(new FakeDesk(window()), new ScriptedBrain(_ => "done"));
                await held.Say(words);
                Expect(held.Desk.Did.Contains(did), $"{words} with the talk key: not done, {held.Shown.LastOrDefault()}");
            }
            // Nothing else gets stricter.
            using var free = await Rig.Start(new FakeDesk(Button("Accept")), new ScriptedBrain(_ => "done"));
            await free.Say("click accept", openMic: true);
            await free.Say("scroll down", openMic: true);
            Expect(free.Desk.Did.Contains("click Accept") && free.Desk.Did.Any(d => d.StartsWith("scroll", StringComparison.Ordinal)), "did " + string.Join(", ", free.Desk.Did));
        });
    }
}
