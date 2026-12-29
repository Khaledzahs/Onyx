using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class FakeDesk
{
    /// <summary>The screen changes by itself a moment from now, as a slow app does.</summary>
    public void After(int ms, Action change) => _ = Task.Delay(ms).ContinueWith(_ => { lock (gate) change(); }, TaskScheduler.Default);
}

/// <summary>A send in one round: controls by name, the right chat, the right text, once, and "Sent" only when it was.</summary>
internal sealed class ThroughChecks : ICheck
{
    public string Name => "through";

    private const string Maiz = "Message @Maiz", Khaled = "Message @Khaled", Late = "running late", Sent = "say \"Sent to Maiz.\"\ndone";
    private static readonly Target[] People = { new("row", "Khaled"), new("row", "Maiz") };

    /// <summary>The chat with this person is open now.</summary>
    private static void Open(FakeWindow w, string who)
    {
        w.Show(People.Append(new Target("field", "Message @" + who)).ToArray());
        w.Hints.Add("Message @" + who);
        w.Title = $"@{who} - Discord";
    }

    /// <summary>Notepad in front, and a Discord where a click on a person opens the chat with them.</summary>
    private static (FakeDesk Desk, FakeWindow Discord) Chat(string? open = null)
    {
        var discord = new FakeWindow("Discord", "Discord.exe", People) { Title = "Friends - Discord" };
        if (open is not null) Open(discord, open);
        var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), discord);
        desk.On = did => { foreach (var p in People) if (did == "click " + p.Label) Open(discord, p.Label); };
        return (desk, discord);
    }

    /// <summary>A chat app whose box names nobody.</summary>
    private static FakeWindow Plain(string box = "Type a message") => new("Chat", "Chat.exe", People.Append(new Target("field", box)).ToArray());

    /// <summary>A click on Maiz opens that chat, with the name above it.</summary>
    private static FakeDesk Named(FakeWindow chat)
    {
        var desk = new FakeDesk(chat);
        desk.On = did => { if (did.StartsWith("click Maiz", StringComparison.Ordinal)) chat.Shows.Add(new("button", "Maiz")); };
        return desk;
    }

    private static int Returns(Rig rig) => rig.Desk.Did.Count(d => d == "key return");

    private static void Failed(Rig rig, string why)
    {
        Same(new[] { (Tell.Failure, why) }, rig.Told, "told");
        Expect(!rig.Shown.Contains("Sent to Maiz."), "it claimed a send: " + string.Join(" | ", rig.Shown));
    }

    public async Task Run(Headless on, string folder)
    {
        await SendingChecks.Run(on);

        await on.Story("tell Maiz on Discord: one round, and Maiz joins the names", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(Chat().Desk, new ScriptedBrain(_ => $"open Discord\nclick 0 \"Maiz\"\ntype 0 \"{Maiz}\" \"{Late}\"\nkey return\n{Sent}"), settings);
            await rig.Say("tell Maiz on Discord that I'm running late");
            Same(new[] { "open Discord", "click Maiz", "click " + Maiz, "type " + Late, "key return" }, rig.Desk.Did, "steps");
            Same(new[] { (Maiz, Late) }, rig.Desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent to Maiz.") }, rig.Told, "told");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds");
            Same(new[] { "Maiz" }, settings.Words, "names");
        });

        await on.Story("the chat with the person clicked was open already: still one round", async () =>
        {
            using var rig = await Rig.Start(Chat("Maiz").Desk, new ScriptedBrain(_ => $"open Discord\nclick 0 \"Maiz\"\ntype 0 \"{Maiz}\" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz on Discord that I'm running late");
            Same(new[] { (Maiz, Late) }, rig.Desk.Sent, "sent");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds");
        });

        await on.Story("the list changes before the chat does: the text waits for the new box", async () =>
        {
            var (desk, discord) = Chat("Khaled");
            desk.Now = discord;
            desk.On = did =>
            {
                if (did != "click Maiz") return;
                discord.Shows.Insert(0, new Target("button", "Mark as read"));
                desk.After(300, () => Open(discord, "Maiz"));
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => $"{t.Click("Maiz")}\ntype 0 \"Message\" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { (Maiz, Late) }, rig.Desk.Sent, "sent");
            Expect(rig.Brain.Turns.Count == 1 && desk.Did.Contains("click " + Maiz), $"{rig.Brain.Turns.Count} rounds: " + string.Join(", ", desk.Did));
        });

        await on.Story("the title changes before the chat does: the box of the person before gets nothing", async () =>
        {
            var (desk, discord) = Chat("Khaled");
            desk.On = did =>
            {
                if (did != "click Maiz") return;
                desk.After(50, () => discord.Title = "@Maiz - Discord");
                desk.After(400, () => Open(discord, "Maiz"));
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"open Discord\nclick 0 \"Maiz\"\ntype 0 \"Message\" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz on Discord that I'm running late");
            Same(new[] { "open Discord", "click Maiz", "click " + Maiz, "type " + Late, "key return" }, desk.Did, "steps");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds");
        });

        await on.Story("a new title or a new label shows the new chat too", async () =>
        {
            foreach (var titled in new[] { true, false })
            {
                // The box names nobody in the first app and a group in the second one.
                var (chat, box) = (Plain(titled ? "Type a message" : "Message @Khaled"), titled ? "Type a message" : "Message your group");
                chat.Title = "Khaled";
                var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), chat);
                desk.On = did =>
                {
                    if (did != "click Maiz") return;
                    if (titled) chat.Title = "Maiz"; else { chat.Shows.RemoveAt(2); chat.Shows.Add(new Target("field", box)); }
                };
                var settings = new Settings();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"open Chat\nclick 0 \"Maiz\"\ntype 0 \"{(titled ? box : "Message")}\" \"{Late}\"\nkey return\n{Sent}"), settings);
                await rig.Say("tell Maiz that I'm running late");
                Same(new[] { (box, Late) }, desk.Sent, "sent");
                Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds");
                // The plan named the person, and the click on that name went through.
                Same(new[] { "Maiz" }, settings.Words, "names");
            }
        });

        await on.Story("the name above the chat shows it too: one round, also when the chat was open already", async () =>
        {
            foreach (var open in new[] { false, true })
            {
                var chat = Plain();
                var desk = Named(chat);
                if (open) { chat.Shows.Add(new("button", "Maiz")); desk.On = null; }
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"click 2 \"Maiz\"\ntype 0 \"Type a message\" \"{Late}\"\nkey return\n{Sent}"));
                await rig.Say("tell Maiz that I'm running late");
                Same(new[] { ("Type a message", Late) }, desk.Sent, "sent");
                Expect(rig.Brain.Turns.Count == 1, $"open {open}: {rig.Brain.Turns.Count} rounds");
            }
        });

        await on.Story("a box that may still be the old one gets nothing", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(Plain()), new ScriptedBrain(t => t.Has("no single control with that name yet") ? "say \"The chat did not open.\"\ndone"
                : $"{t.Click("Maiz")}\ntype 0 \"Type a message\" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { "click Maiz" }, rig.Desk.Did, "steps");
            Expect(rig.Brain.Turns.Count == 2, $"{rig.Brain.Turns.Count} rounds");
        });

        await on.Story("two people with that name: nothing is clicked", async () =>
        {
            var chat = new FakeWindow("Chat", "Chat.exe", People[1], People[1]);
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), chat),
                new ScriptedBrain(t => t.Has("no single control with that name yet") ? "say \"There are two.\"\ndone" : "open Chat\nclick 0 \"Maiz\"\ndone"));
            await rig.Say("open the chat with Maiz");
            Same(new[] { "open Chat" }, rig.Desk.Did, "steps");
        });

        await on.Story("a control that shows for a moment, or in another app that jumps in front, is not clicked", async () =>
        {
            foreach (var jumps in new[] { false, true })
            {
                var (menu, save) = (new Target("button", "Menu"), new Target("button", "Export"));
                var (app, other) = (new FakeWindow("Editor", "editor.exe", menu), new FakeWindow("Other", "other.exe", save));
                var desk = new FakeDesk(app, other);
                desk.On = did =>
                {
                    if (did != "click Menu") return;
                    if (jumps) { desk.After(100, () => desk.Now = other); return; }
                    app.Shows.Add(save);
                    desk.After(20, () => app.Shows.Remove(save));
                };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"{t.Click("Menu")}\nclick 0 \"Export\"\ndone" : "say \"It did not show.\"\ndone"));
                await rig.Say("export this from the menu");
                Same(new[] { "click Menu" }, desk.Did, jumps ? "steps in front of the other app" : "steps");
            }
        });

        await on.Story("a screen that stays the same: a key of a keypad again, but never its Send", async () =>
        {
            var pad = new FakeWindow("Dialer", "dialer.exe", new("button", "7"), new("button", "Send"));
            using var rig = await Rig.Start(new FakeDesk(pad), new ScriptedBrain(t => t.N == 1 ? $"{t.Click("7")}\nclick 0 \"7\"\nclick 0 \"Send\"\ndone" : "say \"Typed 77.\"\ndone"));
            await rig.Say("press 7 twice and send it");
            Same(new[] { "click 7", "click 7" }, rig.Desk.Did, "steps");
        });

        await on.Story("a search result that comes late wins over a longer name", async () =>
        {
            var chat = new FakeWindow("Chat", "Chat.exe", new Target("search", "Search"));
            var desk = new FakeDesk(chat);
            desk.On = did =>
            {
                if (did != "type Omar") return;
                chat.Shows.Add(new Target("row", "Omar Group"));
                desk.After(300, () => chat.Shows.Add(new Target("row", "Omar")));
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => $"type {t.Number("Search")} \"Omar\"\nclick 0 \"Omar\"\ndone"));
            await rig.Say("open the chat with Omar");
            Same(new[] { "click Search", "type Omar", "click Omar" }, rig.Desk.Did, "steps");
        });

        await on.Story("the chat of another person is open: nothing goes out, whatever the AI tries", async () =>
        {
            foreach (var titled in new[] { false, true })
            {
                // The app is stuck, so the click on Maiz changes nothing.
                var chat = titled ? Plain() : new FakeWindow("Discord", "Discord.exe");
                if (titled) chat.Title = "(2) @Khaled - Chat"; else Open(chat, "Khaled");
                using var rig = await Rig.Start(new FakeDesk(chat), new ScriptedBrain(t => $"{t.Click("Maiz")}\ntype {t.Number(titled ? "Type a message" : Khaled)} \"{Late}\"\nkey return\n{Sent}"));
                await rig.Say("tell Maiz that I'm running late");
                Expect(Returns(rig) == 0 && rig.Desk.Sent.Count == 0, "it was sent: " + string.Join(", ", rig.Desk.Did));
                Failed(rig, "Typed it. Not sent: this chat is with \"Khaled\", not \"Maiz\"");
                Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has("not sent: this chat is with"), "the AI got no turn to put it right");
            }
        });

        await on.Story("a channel or a group whose name only begins with the person's gets nothing", async () =>
        {
            foreach (var (row, box, name) in new[]
            {
                ("maiz-fans", "Message #maiz-fans", Maiz), ("maiz-fans", "Message #maiz-fans", "Message"), ("Maiz Birthday", "Message Maiz Birthday", Maiz),
                // The click on Maiz does nothing, and a group with Maiz in it is open.
                ("Maiz", "Message Maiz, Khaled", "Message"),
            })
            {
                var discord = new FakeWindow("Discord", "Discord.exe", new("row", "Khaled"), new("row", row));
                var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), discord);
                desk.On = did => { if (did == "click " + row) { discord.Show(new("row", "Khaled"), new("row", row), new("field", box)); discord.Hints.Add(box); } };
                var settings = new Settings();
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"open Discord\nclick 0 \"Maiz\"\ntype 0 \"{name}\" \"{Late}\"\nkey return\n{Sent}" : "say \"Maiz is not there.\"\ndone"), settings);
                await rig.Say("tell Maiz on Discord that I'm running late");
                Expect(desk.Sent.Count == 0 && settings.Words.Count == 0, $"{box}: sent {string.Join(", ", desk.Sent)}, learned {string.Join(", ", settings.Words)}");
                Expect(!rig.Shown.Contains("Sent to Maiz."), "it claimed a send: " + string.Join(" | ", rig.Shown));
            }
        });

        await on.Story("a file, a reply to a message and a mention are no other chat", async () =>
        {
            const string General = "Message #general";
            var file = new FakeWindow("Discord", "Discord.exe", new("row", "Maiz"), new("button", "Upload"), new("listitem", "report.pdf"), new("field", Maiz)) { Hints = { Maiz } };
            var reply = new FakeWindow("Discord", "Discord.exe", new("listitem", "Maiz are you coming tonight"), new("button", "Reply"), new("field", General)) { Hints = { General } };
            var mention = new FakeWindow("Discord", "Discord.exe", new("listitem", "Maiz"), new("field", General)) { Hints = { General } };
            foreach (var (chat, words, plan, to, text) in new[]
            {
                (file, "send report.pdf to Maiz and say here it is", "click 1 \"Maiz\"\nclick 2 \"Upload\"\nclick 3 \"report.pdf\"\ntype 4 \"here it is\"", Maiz, "here it is"),
                (file, "send report.pdf here and say here it is", "click 2 \"Upload\"\nclick 3 \"report.pdf\"\ntype 4 \"here it is\"", Maiz, "here it is"),
                (reply, "reply yes to Maiz's message", "click 1 \"Maiz are you\"\nclick 2 \"Reply\"\ntype 3 \"yes\"", General, "yes"),
                (mention, "tag Maiz here and send hello", "type 2 \"@Ma\"\nclick 1 \"Maiz\"\ntype \"hello\"", General, "@Maiz hello"),
            })
            {
                var desk = new FakeDesk(chat);
                if (chat == mention) desk.On = did => { if (did == "click Maiz") { chat.Focus = chat.Shows[1]; chat.Typed = "@Maiz "; } };
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => plan + "\nkey return\nsay \"Sent.\"\ndone"));
                await rig.Say(words);
                Same(new[] { (to, text) }, desk.Sent, words);
                Expect(rig.Brain.Turns.Count == 1, $"{words}: {rig.Brain.Turns.Count} rounds");
            }
        });

        await on.Story("the chat changes between the text and Return: nothing goes out there", async () =>
        {
            var (desk, discord) = Chat("Maiz");
            desk.Now = discord;
            // The text is slow to show, and by then another chat has the keyboard.
            desk.On = did =>
            {
                if (did != "type " + Late) return;
                discord.Typed = "";
                desk.After(100, () => { Open(discord, "Khaled"); discord.Focus = discord.Shows[^1]; });
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"type 3 \"{Late}\"\nkey return\n{Sent}" : "say \"The chat changed.\"\ndone"));
            await rig.Say("tell Maiz that I'm running late");
            Expect(Returns(rig) == 0 && rig.Brain.Turns[^1].Has("another chat opened meanwhile"), "it was sent: " + string.Join(", ", desk.Did));
        });

        await on.Story("a message to a channel is sent, and the channel is no name to learn", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Discord", "Discord.exe", new Target("field", "Message #general"))), new ScriptedBrain(_ => "type 1 \"hello all\"\nkey return\nsay \"Sent.\"\ndone"), settings);
            await rig.Say("send hello all in this channel");
            Same(new[] { ("Message #general", "hello all") }, rig.Desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent.") }, rig.Told, "told");
            Expect(settings.Words.Count == 0, "learned " + string.Join(", ", settings.Words));
        });

        await on.Story("a mail by name: every box, the signature stays, one Send, one round", async () =>
        {
            var mail = new FakeWindow("Outlook", "olk.exe", new Target("button", "New mail"), new Target("listitem", "Invoice"));
            var desk = new FakeDesk(mail);
            desk.On = did =>
            {
                if (did == "click New mail") { mail.Show(FakeWindow.Email().Shows.ToArray()); mail.Holds["Body"] = "\n\nBest regards\n"; }
                if (did != "click Send") return;
                // It closes a moment after Send, and its text shows until then.
                mail.Holds["Body"] = "\n\nBest regards\nIt is ready";
                desk.After(200, () => mail.Show(new Target("button", "New mail"), new Target("listitem", "Invoice")));
            };
            var settings = new Settings();
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => $"{t.Click("New mail")}\ntype 0 \"To\" \"Sara\"\ntype 0 \"Subject\" \"Report\"\ntype 0 \"Body\" \"It is ready\"\nclick 0 \"Send\"\nsay \"Sent to Sara.\"\ndone"), settings);
            await rig.Say("email Sara that the report is ready");
            Same(new[] { ("Sara", "\n\nBest regards\nIt is ready") }, desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent to Sara.") }, rig.Told, "told");
            Expect(rig.Brain.Turns.Count == 1 && desk.Did.Count(d => d == "click Send") == 1, $"{rig.Brain.Turns.Count} rounds: " + string.Join(", ", desk.Did));
            Expect(settings.Words.Count == 0, "no name was sure: " + string.Join(", ", settings.Words));
        });

        await on.Story("a box that names nobody sends to the row that was clicked", async () =>
        {
            using var rig = await Rig.Start(Named(FakeWindow.WhatsApp("Maiz")), new ScriptedBrain(_ => $"click 1 \"Maiz\"\ntype 2 \"Type a message\" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { ("Type a message", Late) }, rig.Desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent to Maiz.") }, rig.Told, "told");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds");
        });

        await on.Story("an empty box that reads as its label is empty: one Return, no second round", async () =>
        {
            // "hi" stands in "Hisham".
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Hisham")), new ScriptedBrain(_ => "type 2 \"hi\"\nkey return\nsay \"Sent to Hisham.\"\ndone"));
            await rig.Say("say hi to Hisham");
            Same(new[] { ("Message @Hisham", "hi") }, rig.Desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent to Hisham.") }, rig.Told, "told");
            Expect(Returns(rig) == 1 && rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds, {Returns(rig)} Returns");
        });

        await on.Story("an old draft never goes out with the message", async () =>
        {
            var chat = FakeWindow.Discord("Maiz", "old words");
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "key ctrl+a") chat.Typed = ""; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => (t.Has("the box already holds other text: 'old words") || t.Has("the box already holds other text: \"old words") ? "key ctrl+a\ntype" : "type 2") + $" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { (Maiz, Late) }, desk.Sent, "sent");
            Expect(rig.Brain.Turns.Count == 1 && chat.Typed == "old words", $"{rig.Brain.Turns.Count} rounds, the box holds “{chat.Typed}”");
        });

        await on.Story("an old draft is seen before anything is typed onto it", async () =>
        {
            var chat = FakeWindow.Discord("Maiz", "old words");
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "key ctrl+a") chat.Typed = ""; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => (t.Has("the box already holds other text: \"old words\"") ? "key ctrl+a\ntype" : "type 2") + $" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { "click " + Maiz, "key ctrl+a", "key delete", "type " + Late, "key return", "type old words" }, desk.Did, "steps");
        });

        await on.Story("a message that leaves late is not typed and sent again", async () =>
        {
            // The box is empty: it left. Emptied by the AI: nobody knows. Emptied before the send: that says nothing.
            foreach (var clears in new[] { false, true })
            {
                var chat = FakeWindow.Discord("Maiz");
                var desk = new FakeDesk(chat);
                desk.On = did => { if (did == "key return") chat.Typed = Late; };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
                {
                    if (t.Has("out after all, so do not send it again")) return Sent;
                    if (t.N > 1) chat.Typed = "";
                    return $"click 2 \"{Maiz}\"\n{(clears == t.N > 1 ? "key delete\n" : "")}type 2 \"{Late}\"\nkey return\n{Sent}";
                }));
                await rig.Say("tell Maiz that I'm running late");
                Same(new[] { (Maiz, Late) }, desk.Sent, "sent");
                Same(new[] { (Tell.Answer, clears ? "Typed it. Could not confirm it sent." : "Sent to Maiz.") }, rig.Told, "told");
            }
        });

        await on.Story("after a message that left late the next one goes out", async () =>
        {
            var chat = FakeWindow.Discord("Maiz");
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "key return" && desk.Sent.Count == 1) chat.Typed = "hi"; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.N == 1) return "type 2 \"hi\"\nkey return\ntype 2 \"bye\"\nkey return\ndone";
                chat.Typed = "";
                return $"type 2 \"bye\"\nkey return\n{Sent}";
            }));
            await rig.Say("send hi to Maiz and then send bye");
            Same(new[] { (Maiz, "hi"), (Maiz, "bye") }, desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent to Maiz.") }, rig.Told, "told");
        });

        await on.Story("a new title shows the new chat, also for a click by number", async () =>
        {
            var chat = Plain(); chat.Title = "Khaled";
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "click Maiz") chat.Title = "Maiz"; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => $"{t.Click("Maiz")}\ntype 0 \"Type a message\" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { ("Type a message", Late) }, desk.Sent, "sent");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds");
        });

        await on.Story("an old draft that the AI leaves in the box ends the request", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz", "old words")), new ScriptedBrain(t => (t.N == 1 ? $"type 2 \"{Late}\"\n" : "") + "key return\n" + Sent));
            await rig.Say("change what I wrote to running late and send it to Maiz");
            Expect(Returns(rig) == 0, "it was sent: " + string.Join(", ", rig.Desk.Did));
            Expect(!rig.Shown.Contains("Sent to Maiz."), "it claimed a send: " + string.Join(" | ", rig.Shown));
        });

        await on.Story("letters that got lost are put right before Return", async () =>
        {
            var chat = FakeWindow.Discord("Maiz");
            var desk = new FakeDesk(chat);
            desk.On = did =>
            {
                if (did == "key ctrl+a") chat.Typed = "";
                else if (did == "type " + Late && !desk.Did.Contains("key ctrl+a")) chat.Typed = "runing lte";
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => (t.Has("the box holds \"runing lte\", not what was typed") ? "key ctrl+a\ntype" : "type 2") + $" \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { (Maiz, Late) }, desk.Sent, "sent");
        });

        await on.Story("a box that ignores Return: one Return, and never \"Sent\"", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(Named(Plain("Write a message")), new ScriptedBrain(t => (t.N == 1 ? $"{t.Click("Maiz")}\ntype 3 \"{Late}\"\n" : "") + "key return\n" + Sent), settings);
            await rig.Say("tell Maiz that I'm running late");
            Expect(Returns(rig) == 1, $"{Returns(rig)} Returns");
            Failed(rig, "Typed it. Not sent: the message is still in the box");
            Expect(settings.Words.Count == 0, "a name was learned from a failed send");
        });

        await on.Story("the Send button works where Return does not, and the next message goes out too", async () =>
        {
            var chat = Plain("Write a message");
            chat.Shows.Add(new("button", "Send"));
            var went = new List<string>();
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "click Send") { went.Add(chat.Typed); chat.Typed = ""; } };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"type 3 \"hi\"\nkey return\n{Sent}" : $"click 4 \"Send\"\ntype 3 \"bye\"\nclick 4 \"Send\"\n{Sent}"));
            await rig.Say("send hi and then bye in this chat");
            Same(new[] { "hi", "bye" }, went, "went");
            Same(new[] { (Tell.Answer, "Sent to Maiz.") }, rig.Told, "told");
        });

        await on.Story("a message that leaves late is never sent twice", async () =>
        {
            var chat = FakeWindow.Discord("Maiz");
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "key return") chat.Typed = Late; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.Has("the message is still in the box")) chat.Typed = "";
                return $"type 2 \"{Late}\"\nkey return\n{Sent}";
            }));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { (Maiz, Late) }, desk.Sent, "sent");
        });

        await on.Story("a box that names nobody: nothing is typed before the chat that was clicked shows", async () =>
        {
            // The app opens the chat after 600 ms, with the name above it, with a new title, or with nothing that shows it. The last one was open already.
            foreach (var shows in new[] { "name", "title", "", "open" })
            {
                var chat = Plain(); chat.Title = "Khaled";
                var (open, went) = ("Khaled", new List<string>());
                var desk = new FakeDesk(chat);
                if (shows != "title") chat.Title = "Chat";
                if (shows == "open") { open = "Maiz"; chat.Shows.Add(new("button", "Maiz")); }
                desk.On = did =>
                {
                    if (did == "click Maiz") desk.After(600, () =>
                    {
                        open = "Maiz";
                        if (shows == "name") chat.Shows.Add(new("button", "Maiz"));
                        if (shows == "title") chat.Title = "Maiz";
                    });
                    if (did == "key return") went.Add(open);
                };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => (t.Has("nothing shows yet that the chat with \"Maiz\" is open") ? "" : "click 2 \"Maiz\"\n") + $"type 3 \"{Late}\"\nkey return\n{Sent}"));
                await rig.Say("tell Maiz that I'm running late");
                Same(new[] { "Maiz" }, went, "chat that was open at Return, " + shows);
                Same(new[] { ("Type a message", Late) }, desk.Sent, "sent");
                Expect(rig.Brain.Turns.Count == (shows == "" ? 2 : 1), $"{shows}: {rig.Brain.Turns.Count} rounds");
            }
        });

        await on.Story("the owner's touch cuts the typing: the rest is typed and sent, and the first part is no old draft", async () =>
        {
            var text = string.Concat(Enumerable.Range(0, 80).Select(n => $"w{n} "));
            var chat = FakeWindow.Discord("Maiz");
            var brain = new ScriptedBrain(t => t.N == 1 ? $"type {t.Number(Maiz)} \"{text}\"\nkey return\n{Sent}" : $"type \"{text[chat.Typed.Length..]}\"\nkey return\n{Sent}");
            using var rig = await Rig.Start(new FakeDesk(chat), brain);
            await rig.Do(e => e.Heard("send all the words to Maiz"));
            await rig.Until(_ => chat.Typed.Length > 0, "the typing");
            await rig.Do(e => e.Touched(false));
            await rig.Idle();
            Same(new[] { (Maiz, text) }, rig.Desk.Sent, "sent");
            Expect(brain.Turns.Count == 2, $"{brain.Turns.Count} rounds: {brain.Turns[^1].Text}");
        });

        await on.Story("a message that leaves late went out, whatever the AI does next", async () =>
        {
            foreach (var next in new[] { "done", $"click 3 \"Send\"\n{Sent}", $"key return\n{Sent}", $"type 2 \"{Late}\"\nkey return\n{Sent}", $"point 600 450 \"Send\"\n{Sent}" })
            {
                var chat = FakeWindow.Discord("Maiz");
                var desk = new FakeDesk(chat);
                chat.Shows.Add(new("button", "Send"));
                desk.On = did => { if (did == "key return") chat.Typed = Late; };
                var settings = new Settings();
                using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
                {
                    if (t.N == 1) return $"type 2 \"{Late}\"\nkey return\n{Sent}";
                    if (t.N == 2 && next.StartsWith("point", StringComparison.Ordinal)) return "see";
                    chat.Typed = "";
                    return t.Has("so do not send it again") ? Sent : next;
                }), settings);
                await rig.Say("tell Maiz that I'm running late");
                Same(new[] { (Maiz, Late) }, desk.Sent, "sent");
                Expect(!desk.Did.Any(d => d == "click Send" || d.StartsWith("click 6", StringComparison.Ordinal)), $"{next}: {string.Join(", ", desk.Did)}");
                Expect(!rig.Told.Any(t => t.Item1 == Tell.Failure) && settings.Words.Contains("Maiz"), $"{next}: told {string.Join(" | ", rig.Told)}, learned {string.Join(", ", settings.Words)}");
            }
        });

        await on.Story("a box that the AI emptied does not show that the message went out", async () =>
        {
            var chat = FakeWindow.Discord("Maiz");
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "key return") chat.Typed = Late; if (did == "key delete") chat.Typed = ""; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"type 2 \"{Late}\"\nkey return\n{Sent}" : t.Has("so do not send it again") ? Sent : $"key delete\ntype 2 \"{Late}\"\nkey return\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { (Maiz, Late) }, desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Typed it. Could not confirm it sent.") }, rig.Told, "told");
        });

        await on.Story("the old box clicked by its name does not make its person the one who was meant", async () =>
        {
            // The app is stuck, so the click on Maiz changes nothing. The second AI looks before it goes on.
            foreach (var looks in new[] { false, true })
            {
                var (desk, discord) = Chat("Khaled");
                desk.Now = discord; desk.On = null;
                var rest = $"click 3 \"{Khaled}\"\ntype \"{Late}\"\nkey return\n{Sent}";
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "click 2 \"Maiz\"\n" + (looks ? "look" : rest) : t.Has("not sent") ? "say \"The chat did not open.\"\ndone" : rest));
                await rig.Say("tell Maiz that I'm running late");
                Expect(desk.Sent.Count == 0 && rig.Brain.Turns[^1].Has("not sent: this chat is with \"Khaled\", not \"Maiz\""), "sent " + string.Join(", ", desk.Sent));
                Expect(!rig.Shown.Contains("Sent to Maiz."), "it claimed a send: " + string.Join(" | ", rig.Shown));
            }
        });

        await on.Story("a server that opens one of its channels: the box clicked by its name says where it goes", async () =>
        {
            // The server before it had a channel with the same name open. Only the title tells the two apart.
            foreach (var same in new[] { false, true })
            {
                const string General = "Message #general";
                var discord = new FakeWindow("Discord", "Discord.exe", new("treeitem", "Work"), new("treeitem", "Friends")) { Title = "#general | Work - Discord", Hints = { General } };
                if (same) discord.Shows.Add(new("field", General));
                var desk = new FakeDesk(discord);
                desk.On = did => { if (did == "click Friends") { discord.Title = "#general | Friends - Discord"; if (!same) discord.Shows.Add(new("field", General)); } };
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"click 2 \"Friends\"\nclick 0 \"{General}\"\ntype \"hello\"\nkey return\nsay \"Sent.\"\ndone"));
                await rig.Say("send hello in the Friends server");
                Same(new[] { (General, "hello") }, desk.Sent, "sent");
                Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} rounds: {rig.Brain.Turns[^1].Text}");
            }
        });

        await on.Story("the empty box of the next chat does not show that the message left the last one", async () =>
        {
            var chat = Plain();
            var desk = Named(chat);
            desk.On += did =>
            {
                if (did == "key return") chat.Typed = Late;
                if (did == "click Khaled") { chat.Shows[^1] = new("button", "Khaled"); chat.Typed = ""; }
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"click 2 \"Maiz\"\ntype 3 \"{Late}\"\nkey return\n{Sent}" : $"click 1 \"Khaled\"\n{Sent}"));
            await rig.Say("tell Maiz that I'm running late");
            Expect(rig.Brain.Turns.Count == 2 && !rig.Shown.Contains("Sent to Maiz."), "it claimed a send: " + string.Join(" | ", rig.Shown));
        });

        await on.Story("the owner goes to another chat while it types: half a message does not go out there", async () =>
        {
            var text = string.Concat(Enumerable.Range(0, 80).Select(n => $"w{n} "));
            var chat = Plain();
            var got = 0;
            var desk = new FakeDesk(chat);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"type 3 \"{text}\"\nkey return\n{Sent}" : (t.N == 2 ? $"type 3 \"{text[got..]}\"\n" : "") + $"key return\n{Sent}"));
            await rig.Do(e => e.Heard("send all the words here"));
            await rig.Until(_ => chat.Typed.Length > 0, "the typing");
            desk.On = did => { if (got == 0 && did.StartsWith("type ", StringComparison.Ordinal)) { got = chat.Typed.Length; chat.Typed = ""; } };
            await rig.Do(e => e.Touched(false));
            await rig.Idle();
            Expect(got > 0 && got < text.Length, $"cut at {got}");
            Expect(desk.Sent.Count == 0 && rig.Brain.Turns[^1].Has("not what was typed"), "sent " + string.Join(", ", desk.Sent));
        });

        await on.Story("one message that nothing confirms and one that leaves late: that is not \"Sent\"", async () =>
        {
            var chat = Plain();
            var desk = new FakeDesk(chat);
            desk.On = did =>
            {
                if (did != "key return") return;
                if (desk.Sent.Count == 1) chat.Focus = null; else chat.Typed = "bye";
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.N == 1) return $"type 3 \"hi\"\nkey return\ntype 3 \"bye\"\nkey return\n{Sent}";
                chat.Typed = "";
                return Sent;
            }));
            await rig.Say("send hi and then bye here");
            Same(new[] { "hi", "bye" }, desk.Sent.Select(s => s.Text), "sent");
            Same(new[] { (Tell.Answer, "Typed it. Could not confirm it sent.") }, rig.Told, "told");
        });

        await on.Story("a mail that closes late was sent too", async () =>
        {
            const string Done = "say \"Sent to Sara.\"\ndone";
            var mail = FakeWindow.Email();
            var desk = new FakeDesk(mail);
            desk.On = did =>
            {
                if (did != "click Send") return;
                mail.Holds["Body"] = "It is ready";
                desk.After(1200, () => mail.Show(new Target("button", "New mail")));
            };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"type 1 \"To\" \"Sara\"\ntype 3 \"Body\" \"It is ready\"\nclick 4 \"Send\"\n{Done}" : Done));
            await rig.Say("email Sara that the report is ready");
            Same(new[] { ("Sara", "It is ready") }, desk.Sent, "sent");
            Same(new[] { (Tell.Answer, "Sent to Sara.") }, rig.Told, "told");
        });

        await on.Story("nothing shows whether it went out: it says so, and never tries again", async () =>
        {
            var (desk, discord) = Chat("Maiz");
            desk.Now = discord;
            // The app jumps to another chat, and its box has the keyboard now.
            desk.On = did => { if (did == "key return") { Open(discord, "Khaled"); discord.Focus = discord.Shows[^1]; } };
            var settings = new Settings();
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => $"type 3 \"{Late}\"\nkey return\nkey return\n{Sent}"), settings);
            await rig.Say("tell Maiz that I'm running late");
            Same(new[] { (Tell.Answer, "Typed it. Could not confirm it sent.") }, rig.Told, "told");
            Expect(Returns(rig) == 1 && rig.Brain.Turns.Count == 1, $"{Returns(rig)} Returns, {rig.Brain.Turns.Count} rounds");
            Expect(settings.Words.Count == 0, "a name was learned from a send nobody saw");
        });

        await on.Story("a picture is no text in the box: it was sent when it is gone from the box, and else nobody says that it was typed", async () =>
        {
            const string Told = "Sent the picture to Maiz.";
            foreach (var (named, leaves) in new[] { (true, true), (true, false), (false, true) })
            {
                var chat = FakeWindow.Discord("Maiz");
                var desk = new FakeDesk(chat);
                var picture = new Target("button", named ? "Remove Attachment" : "cat.png");
                desk.On = did => { if (did == "key ctrl+v") chat.Shows.Add(picture); if (did == "key return" && leaves) chat.Shows.Remove(picture); };
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"click 2 \"{Maiz}\"\nkey ctrl+v\nkey return\nsay \"{Told}\"\ndone"));
                await rig.Say("send the picture to Maiz");
                Expect(Returns(rig) == 1, $"{Returns(rig)} Returns");
                Same(new[] { (Tell.Answer, named && leaves ? Told : "Could not confirm it sent.") }, rig.Told, $"told, {(named ? "named" : "nameless")}, {(leaves ? "left" : "stayed")}");
            }
        });

        await on.Story("Return only picks the emoji from a list: that is not \"Sent\"", async () =>
        {
            var chat = FakeWindow.Discord("Maiz");
            var desk = new FakeDesk(chat);
            desk.On = did => { if (did == "key return") chat.Typed = "so good 🔥 "; };
            var settings = new Settings();
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"type 2 \"so good :fire\"\nkey return\n{Sent}"), settings);
            await rig.Say("tell Maiz so good with a fire");
            Same(new[] { (Tell.Answer, "Typed it. Could not confirm it sent.") }, rig.Told, "told");
            Expect(settings.Words.Count == 0, "a name was learned from a send nobody saw");
        });

        await on.Story("a send that nothing confirms is not repeated, but another person still gets the same words", async () =>
        {
            foreach (var next in new[] { "Maiz", "Khaled" })
            {
                var chat = Plain();
                var went = new List<string>();
                var desk = new FakeDesk(chat);
                desk.On = did =>
                {
                    if (did.StartsWith("click ", StringComparison.Ordinal) && did != "click Type a message") chat.Title = did[6..];
                    // After Return nothing has the keyboard, so nothing can be read. The row shows the new message.
                    if (did == "key return") { went.Add(chat.Title); chat.Focus = null; chat.Shows[1] = new("row", "Maiz hi 12:31"); }
                };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "click 2 \"Maiz\"\ntype 3 \"hi\"\nkey return\nlook"
                    : t.N == 2 ? $"click {(next == "Maiz" ? 2 : 1)} \"{next}\"\ntype 3 \"h\"\ntype \"i\"\nkey return\n{Sent}" : Sent));
                await rig.Say("say hi to Maiz and Khaled");
                Same(next == "Maiz" ? new[] { "Maiz" } : new[] { "Maiz", "Khaled" }, went, "went to");
                Expect(!rig.Shown.Contains("Sent to Maiz."), "it claimed a send: " + string.Join(" | ", rig.Shown));
            }
        });

        await on.Story("the list has Mazen and no Maiz: a message for Maiz goes to nobody, and only a yes to the one question lets it out", async () =>
        {
            const string text = "Thanks for yesterday";
            foreach (var words in new[] { "tell Maiz on Discord thanks for yesterday", "قول لمايز على ديسكورد شكرا على أمس" })
                foreach (var (answer, goes) in new[] { ("yes", true), ("no, Maiz", false) })
                {
                    var chat = new Discord("Sara", "Mazen", "Omar Khalid");
                    // What the real Claude did, twice, and then the question.
                    using var rig = await Rig.Start(new FakeDesk(chat), new ScriptedBrain(t => t.N == 3 ? "ask \"I find no Maiz. Mazen?\""
                        : $"{t.Click("Mazen")}\ntype 0 \"Message @Mazen\" \"{text}\"\nkey return\nsay \"Sent to Mazen.\"\ndone"));
                    await rig.Say(words);
                    Expect(rig.Desk.Sent.Count == 0 && chat.Unsent("Mazen").Length == 0, $"{words}: {string.Join(", ", rig.Desk.Did)}");
                    Expect(rig.Brain.Turns.Count == 3 && rig.Brain.Turns[1].Has(words[0] == 't' ? "\"Maiz\"" : "\"مايز\""), "the AI does not hear whom they named");
                    await rig.Say(answer);
                    Same(goes ? new[] { ("Message @Mazen", text) } : Array.Empty<(string, string)>(), rig.Desk.Sent, words + ", " + answer);
                }
        });

        await on.Story("what the last request left in the box goes out with what is added to it, but not with other words stuck onto it", async () =>
        {
            foreach (var (words, more, goes) in new[] { ("add that I bring food and send it", " and I bring food", true), ("tell Maiz that dinner is ready", "dinner is ready", false) })
            {
                var desk = new FakeDesk(FakeWindow.Discord("Maiz"));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? $"type 2 \"{Late}\"\ndone" : t.N == 2 ? $"type 2 \"{more}\"\nkey return\n{Sent}" : "say \"There was another text.\"\ndone"));
                await rig.Say("write to Maiz that I'm running late but don't send it");
                await rig.Say(words);
                Same(goes ? new[] { (Maiz, Late + more) } : Array.Empty<(string, string)>(), desk.Sent, words);
                Expect(goes == (rig.Brain.Turns.Count == 2), $"{words}: {rig.Brain.Turns.Count} rounds");
            }
        });
    }
}
