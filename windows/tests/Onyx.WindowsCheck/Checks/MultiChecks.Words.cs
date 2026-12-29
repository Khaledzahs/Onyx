using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the owner's words do to jobs that run or have ended: stop words, the send gate, quick commands, talk in the room, and facts without a source.</summary>
internal sealed partial class MultiChecks
{
    private static async Task Spoken(Headless on)
    {
        await Stops(on);
        await Gate(on);
        await After(on);
        await Unproven(on);
        await Whose(on);
        await Meant(on);
        await Calls(on);
    }

    /// <summary>The one they named gets it, and nobody whose name only sounds like it.</summary>
    private static async Task Whose(Headless on)
    {
        // The list has these, and the AI takes the one it finds nearest.
        string[] friends = { "Sara", "Mazen", "Omar Khalid", "Omar Saleh", "Dina", "سارة", "Khaled" };
        foreach (var (words, opens, goes) in new[]
        {
            ("tell Sarah I'm late", "Sara", true), ("tell mason I'm late", "Mazen", true), ("tell Omar I'm late", "Omar Khalid", true), ("قول لعمر اني متأخر", "Omar Khalid", true),
            ("tell Sara I'm late", "سارة", true), ("tell called I'm late", "Khaled", true), ("tell him I'm late", "Mazen", true), ("reply that I'm late", "Dina", true),
            ("tell Maiz I'm late", "Mazen", false), ("tell Lina I'm late", "Dina", false), ("tell Amr I'm late", "Omar Khalid", false), ("tell Samar I'm late", "Sara", false),
            ("خبر مايز اني متأخر", "Mazen", false), ("tell Omar Saleh I'm late", "Omar Khalid", false), ("tell my wife I'm late", "Dina", false), ("tell Dina that Sara is late", "Sara", false),
            // Everyday words, greetings and what the text is about name nobody.
            ("ask her for the address", "Dina", true), ("thank her for the gift", "Dina", true), ("send the list to Omar", "Omar Khalid", true), ("tell her later that I'm coming", "Dina", true),
            ("reply Inshallah", "Dina", true), ("reply God bless you", "Dina", true), ("reply that I'll send it to Fahad tomorrow", "Dina", true), ("send Merry Christmas to Sara", "Sara", true),
            ("ask her what time the salon closes", "Dina", true), ("answer Alhamdulillah we are fine", "Dina", true), ("say I gave the keys to Mazen", "Dina", true), ("رد اني برسل الملف لمازن", "Dina", true),
            ("ask the plumber when he comes", "Dina", false), ("send Merry Christmas to Priya", "Sara", false), ("send the list to Khaled", "Omar Khalid", false), ("reply to Mazen that I'll send it to Dina", "Dina", false),
        })
        {
            var desk = new FakeDesk(new Discord(friends.Select(f => (Contact)f).ToArray()));
            await Story(on, $"“{words}” with {opens} on the list {(goes ? "goes out at once" : "stays")}", desk, new ScriptedBrain(t =>
                t.Has("the owner said") ? "say \"Not there.\"\ndone" : Friend(t, opens, Late)), async rig =>
            {
                await rig.Hear(words); await rig.Idle();
                Same(goes ? new[] { ("Message @" + opens, Late) } : Array.Empty<(string, string)>(), desk.Sent, "sent");
                Expect(All(rig.Brain).Count == (goes ? 1 : 2), $"{All(rig.Brain).Count} turns");
            });
        }

        // What is added to a draft is one more thing to write, also when the AI presses Enter.
        foreach (var (then, goes) in new[] { ("tell her I'm sorry too", false), ("say thanks as well", false), ("reply in Arabic", false), ("رد بالعربي", false), ("tell her I'm sorry too and send it", true) })
        {
            var desk = new FakeDesk(new Discord("Sara", "Dina"));
            var read = new HashSet<string>();
            await Story(on, $"“prepare a message to Dina”, then “{then}”: the draft {(goes ? "goes out" : "stays until “send it”")}", desk, new ScriptedBrain(t =>
                !read.Add(t.Request) ? "done" : t.Request == "send it" ? "key return\nsay \"Sent.\"\ndone" : t.Request == then ? "key ctrl+a\ntype \"hello again\"\nkey return\ndone" : Friend(t, "Dina", Late)), async rig =>
            {
                await rig.Hear("prepare a message to Dina that I'm late"); await rig.Idle();
                Expect(desk.Sent.Count == 0, "the draft went out");
                await rig.Hear(then); await rig.Idle();
                Same(goes ? new[] { ("Message @Dina", "hello again") } : Array.Empty<(string, string)>(), desk.Sent, "sent after the addition");
                if (goes) return;
                await rig.Hear("send it"); await rig.Idle();
                Same(new[] { ("Message @Dina", "hello again") }, desk.Sent, "sent");
            });
        }

        // "Rajesh" may be Raj, so the AI looks for a better one first. Nobody is asked.
        foreach (var (name, opens, others, turns, goes) in new[] { ("Raj", "Rajesh Kumar", new[] { "Sara" }, 2, true), ("Omar", "Ali Omar", new[] { "Sara" }, 1, true), ("Omar", "Dr. Omar", new[] { "Sara" }, 1, true), ("Raj", "Rajesh Kumar", new[] { "Sara", "Raj" }, 3, false), ("Omar", "Ali Omar", new[] { "Sara", "Omar Khalid" }, 3, false) })
        {
            var desk = new FakeDesk(new Discord(others.Append(opens).Select(f => (Contact)f).ToArray()));
            await Story(on, $"“tell {name} I'm late” with {opens} and {string.Join(" and ", others)} on the list {(goes ? $"goes out in turn {turns}" : "stays")}", desk, new ScriptedBrain(t => t.N == 3 ? "say \"Not there.\"\ndone" : Friend(t, opens, Late)), async rig =>
            {
                await rig.Hear($"tell {name} I'm late"); await rig.Idle();
                Same(goes ? new[] { ("Message @" + opens, Late) } : Array.Empty<(string, string)>(), desk.Sent, "sent");
                Expect(All(rig.Brain).Count == turns, $"{All(rig.Brain).Count} turns");
            });
        }

        // Who is only to be called gets no message that is for somebody else.
        foreach (var opens in new[] { "Maiz", "Sara" })
        {
            var desk = new FakeDesk(new Discord("Maiz", "Sara"));
            await Story(on, $"“call Maiz and tell Sara I'm late”, and the AI writes to {opens}: it {(opens == "Sara" ? "goes out at once" : "stays")}", desk, new ScriptedBrain(t => t.N == 3 ? "say \"Not there.\"\ndone" : Friend(t, opens, Late)), async rig =>
            {
                await rig.Hear("call Maiz and tell Sara I'm late"); await rig.Idle();
                Same(opens == "Sara" ? new[] { ("Message @Sara", Late) } : Array.Empty<(string, string)>(), desk.Sent, "sent");
            });
        }

        // "Him" is the one of the request before, and "also to" somebody new is that one.
        foreach (var (then, opens, goes) in new[] { ("tell him I bring food too", "Mazen", false), ("tell him I bring food too", "Maiz", true), ("also to Sara", "Sara", true), ("also to Sara", "Maiz", false) })
        {
            var desk = new FakeDesk(new Discord("Sara", "Maiz", "Mazen"));
            await Story(on, $"“tell Maiz I'm late”, then “{then}”: {opens} gets {(goes ? "it" : "nothing")}", desk, new ScriptedBrain(t =>
                t.Has("the owner said") ? "say \"Not there.\"\ndone" : t.Request == then ? Friend(t, opens, "I bring food") : Friend(t, "Maiz", Late)), async rig =>
            {
                await rig.Hear("tell Maiz I'm late"); await rig.Idle();
                await rig.Hear(then); await rig.Idle();
                Same(new[] { ("Message @Maiz", Late) }.Concat(goes ? new[] { ("Message @" + opens, "I bring food") } : Array.Empty<(string, string)>()), desk.Sent, "sent");
            });
        }
    }

    private static async Task Meant(Headless on)
    {
        var desk = new FakeDesk(new Discord("Sara", "Dina", "Mazen"), new WhatsApp("Sara", "Dina"));
        await Story(on, "“my wife”: their yes for Dina counts from then on, in this app and for this name only", desk, new ScriptedBrain(t =>
            // What was held back before stands in the history, too.
            t.Has($"the owner said \"{(t.Request.Contains("boss") ? "boss" : "wife")}\"") ? "say \"Not there.\"\ndone" : t.Request == "tell my wife I'm late" ? "ask \"I find no wife here. Dina?\""
            : t.Request.Contains("WhatsApp") ? $"click 0 \"Dina\"\ntype 0 \"{WhatsApp.Write}\" \"hello\"\nkey return\nsay \"Sent.\"\ndone" : Friend(t, "Dina", t.Request == "yes" ? Late : t.Request[^5..])), async rig =>
        {
            foreach (var words in new[] { "tell my wife I'm late", "yes" }) { await rig.Hear(words); await rig.Idle(); }
            Same(new[] { ("Message @Dina", Late) }, desk.Sent, "after the yes");
            foreach (var words in new[] { "tell my wife dinner is ready", "text wife I'm there", "tell my boss lunch is ready" }) { await rig.Hear(words); await rig.Idle(); }
            desk.Now = Shown<WhatsApp>(desk);
            await rig.Hear("tell my wife on WhatsApp hello"); await rig.Idle();
            Same(new[] { ("Message @Dina", Late), ("Message @Dina", "ready"), ("Message @Dina", "there") }, desk.Sent, "sent");
            Expect(All(rig.Brain).Count == 2 + 1 + 1 + 2 + 2 && All(rig.Brain)[2].Has("in discord that is 'Dina'"), $"{All(rig.Brain).Count} turns, or the AI does not hear who is meant");
        });

        // WhatsApp shows whose chat is open only above the chat, and the AI types without a click on anybody.
        foreach (var (words, goes) in new[] { ("tell Mazen I'm late", true), ("tell him I'm late", true), ("tell Maiz I'm late", false), ("قول لمايز اني متأخر", false) })
        {
            var chats = new FakeDesk(new WhatsApp("Mazen", "Maiz"));
            await Story(on, $"“{words}” with Mazen's chat open in WhatsApp {(goes ? "goes out at once" : "stays")}", chats, new ScriptedBrain(t =>
                t.Has("the owner said") ? "say \"Not there.\"\ndone" : $"type 0 \"{WhatsApp.Write}\" \"{Late}\"\nkey return\nsay \"Sent.\"\ndone"), async rig =>
            {
                await rig.Hear(words); await rig.Idle();
                Expect(chats.Sent.Count == (goes ? 1 : 0) && All(rig.Brain).Count == (goes ? 1 : 2), $"sent {string.Join(", ", chats.Sent)}, {All(rig.Brain).Count} turns");
            });
        }
    }

    private static async Task Calls(Headless on)
    {
        foreach (var (words, rings) in new[] { ("call Mazen on Discord", true), ("call him", true), ("call Maiz on Discord", false), ("call Mazen and tell Sara I'm late", true), ("call Maiz and tell Mazen I'm late", false), ("اتصل بمايز على ديسكورد", false) })
        {
            var desk = new FakeDesk(new FakeWindow("Discord", "Discord.exe", new("row", "Sara"), new("row", "Mazen"), new("button", "Start Voice Call"), new("field", "Message @Mazen")) { Title = "@Mazen - Discord" });
            await Story(on, $"“{words}” with Mazen's chat open {(rings ? "rings at once" : "rings for nobody")}", desk, new ScriptedBrain(t =>
                t.Has("the owner said") ? "say \"Not there.\"\ndone" : $"{t.Click("Start Voice Call")}\nsay \"Calling.\"\ndone"), async rig =>
            {
                await rig.Hear(words); await rig.Idle();
                Expect(desk.Did.Any(d => d.Contains("Start Voice Call")) == rings && All(rig.Brain).Count == (rings ? 1 : 2), $"did {string.Join(", ", desk.Did)}, {All(rig.Brain).Count} turns");
            });
        }
    }

    private static async Task Stops(Headless on)
    {
        // The list and the message are in the hands of two jobs, and a poem was asked for last.
        foreach (var (words, ends) in new[] { ("stop answering", new[] { "Respond", "Maiz" }), ("لا ترسل", new[] { "Respond", "Maiz" }), ("cancel the message to Maiz", new[] { "Maiz" }), ("wait, stop", new[] { "Respond", "Maiz", "Write a poem" }) })
        {
            var desk = Desk(new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free")), out _);
            var (chats, friend, poem) = (new TaskCompletionSource<string>(), new TaskCompletionSource<string>(), new TaskCompletionSource<string>());
            await Story(on, $"“{words}” with three jobs: {(ends.Length == 3 ? "all stop" : ends.Length == 2 ? "both that send stop" : "only that one stops")}", desk, new ScriptedBrain(t =>
                t.Request.Contains("respond") ? t.Has("Inbox - respond.io") && !t.Has("Omar: are") ? chats.Task : Task.FromResult(Answers(t, true, "Omar"))
                : t.Request.Contains("Maiz") ? friend.Task : t.Request.Contains("poem") ? poem.Task : Task.FromResult("done")), async rig =>
            {
                await rig.Hear(Ask); await rig.Hear("tell Maiz I'm late"); await rig.Hear("write a poem about the sea");
                await rig.Until(_ => Of(rig.Brain, "poem").Count == 1 && Of(rig.Brain, "Maiz").Count == 1 && Of(rig.Brain, "respond").Exists(t => t.Has("Inbox - respond.io")), "all three to think");
                await rig.Hear(words);
                var stay = await rig.Get(e => e.Lines.Select(l => l.Label).ToList());
                var runs = await rig.Get(e => e.Running);
                var want = new[] { "Respond", "Maiz", "Write a poem" }.Except(ends).ToList();
                // One job alone has no line of its own.
                Expect(want.Count switch { 0 => !runs, 1 => runs && stay.Count <= 1, _ => want.All(stay.Contains) && stay.Count == want.Count }, $"still there: {string.Join(", ", stay)}, runs: {runs}");
                var turn = Of(rig.Brain, "respond").Last(t => t.Has("Inbox - respond.io"));
                chats.TrySetResult(Answers(turn, true, "Omar"));
                friend.TrySetResult(Friend(Of(rig.Brain, "Maiz")[0], "Maiz", "I'm late"));
                poem.TrySetResult("say \"Written.\"\ndone");
                await rig.Idle();
                Same(new[] { ("Message @Maiz", "I'm late"), ("Omar on WhatsApp", Reply("Omar")) }.Where(s => want.Contains(s.Item1.StartsWith("Omar") ? "Respond" : "Maiz")), desk.Sent.Order(), "sent");
                Expect(rig.Told.Any(t => t.Text == "Written.") == want.Contains("Write a poem"), "told " + string.Join(" | ", rig.Told));
            });
        }

        await on.Story("“wait” and “خلاص” from the room stop none of two jobs, and with the name all", async () =>
        {
            foreach (var words in new[] { "wait", "enough", "خلاص" })
            {
                using var room = await OpenMicChecks.Room.Open(Desk(new Inbox(), out _), new ScriptedBrain(_ => ScriptedBrain.Hangs));
                await room.Rig.Hear("write a poem about the sea"); await room.Rig.Hear("make me a sheet of my costs");
                await room.Rig.Until(_ => All(room.Rig.Brain).Count == 2, "both to think");
                await room.Say(words);
                Expect(await room.Rig.Get(e => e.Lines.Count) == 2, words + " stopped one");
                Expect(!room.Rig.Told.Any(), "it answered " + words + ": " + string.Join(" | ", room.Rig.Told));
                await room.Say("Onyx, " + words);
                Expect(!await room.Rig.Get(e => e.Running), "with the name something still runs after " + words);
                // With one alone it is as it was: "enough" is no stop word then.
                if (words == "enough") continue;
                await room.Rig.Hear("write a poem about the sea");
                await room.Rig.Until(_ => All(room.Rig.Brain).Count == 3, "the third to think");
                await room.Say(words);
                Expect(!await room.Rig.Get(e => e.Running), "one alone still runs after " + words);
            }
        });

        {
            var desk = Desk(new Inbox(), out _);
            desk.Plays.Add(new Player("spotify", "A song", true, 10, 200, true));
            var video = new TaskCompletionSource<string>();
            await Story(on, "“pause” while two jobs run is for the player, and no AI reads it", desk, new ScriptedBrain(_ => video.Task), async rig =>
            {
                await rig.Hear("write a poem about the sea"); await rig.Hear("make me a sheet of my costs");
                await rig.Until(_ => All(rig.Brain).Count == 2, "both to think");
                foreach (var words in new[] { "pause", "resume" }) { await rig.Hear(words); await Task.Delay(2 * Slow.PauseMs); }
                Same(new[] { "Pause spotify", "Play spotify" }, desk.Did, "done");
                Expect(await rig.Get(e => e.Lines.Count) == 2 && All(rig.Brain).Count == 2, $"{All(rig.Brain).Count} turns");
                video.SetResult("done");
                await rig.Idle();
                Expect(!All(rig.Brain).Exists(t => t.Has("added while you worked")), "an AI got the words");
            });
        }
    }

    private static async Task Gate(Headless on)
    {
        foreach (var words in new[] { "prepare replies on respond.io and answer politely", "prepare the replies on respond.io and answer in Arabic", "جهز الردود على respond.io وجاوب بالعربي", "answer the chats on respond.io but don't press enter" })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"));
            var desk = Desk(inbox, out _);
            await Story(on, "an AI that presses Enter all the same sends nothing: " + words, desk, new ScriptedBrain(t => t.Has("not asked for") ? "done" : Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, words);
                Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
                Same(Reply("Omar"), inbox.Unsent("Omar"), "the box");
            });
        }

        // Decision 4: what waits goes out together only when he says all of it.
        foreach (var words in new[] { "send it", "send the message", "ارسل الرسالة" })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _);
            await Story(on, "with two prepared answers this sends no list: " + words, desk, new ScriptedBrain(t => t.Request == words || t.Has($"added while you worked: \"{words}") ? "ask \"To Omar or to Lina?\"" : Answers(t, false, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                await rig.Hear(words); await rig.Idle();
                Expect(desk.Sent.Count < 2, "sent " + string.Join(", ", desk.Sent));
            });
        }
    }

    /// <summary>One request has ended in Notepad, and the owner is in Word now.</summary>
    private static async Task After(Headless on)
    {
        foreach (var (words, room, wants) in new[]
        {
            ("undo", false, "key ctrl+z"), ("copy this", false, "key ctrl+c"), ("paste it here", false, "key ctrl+v"), ("select everything", false, "key ctrl+a"), ("تراجع", false, "key ctrl+z"),
            ("fix the spelling here", false, "key ctrl+b"), ("remove the empty lines", false, "key ctrl+b"), ("make the title bigger", false, "key ctrl+b"),
            ("yeah see you tomorrow then", true, ""), ("did he go home already", true, ""), ("not bad at all really", true, ""), ("make it shorter", true, ""),
        })
        {
            FakeWindow Text(string name, string exe, string box) { var w = new FakeWindow(name, exe, new Target("textarea", box)); w.Focus = w.Shows[0]; return w; }
            var (notes, letter) = (Text("Notepad", "notepad.exe", "Text editor"), Text("Word", "winword.exe", "Page 1 content"));
            var desk = new FakeDesk(notes, letter);
            await Story(on, (room ? "talk in the room leaves a finished job and its window alone: " : "it is done in the window the owner is in: ") + words, desk, new ScriptedBrain(t => t.Has("Request: write hello") ? "type 1 \"Text editor\" \"hello\"\ndone" : room ? "done" : "key ctrl+b\ndone"), async rig =>
            {
                await rig.Say("write hello");
                Same("hello", notes.Typed, "typed");
                desk.Hands.Click(letter);
                await Task.Delay(2 * Slow.PauseMs);
                var (did, turns, shown) = (desk.Did.Count, All(rig.Brain).Count, rig.Shown.Count);
                await rig.Say(words, openMic: room);
                var (steps, seen) = (desk.Did.Skip(did).ToList(), All(rig.Brain).Skip(turns).ToList());
                Expect(string.Join(", ", steps) == wants, $"wanted “{wants}”, done: {string.Join(", ", steps)}");
                Expect(seen.All(t => t.In("Word") && t.Request == words), "an AI saw " + string.Join(" / ", seen.Select(t => t.Text.Split('\n')[0] + ", " + t.Request)));
                Expect(desk.Now == letter, desk.Now.Title + " is in front");
                if (room) Expect(!rig.Shown.Skip(shown).Any(s => s.Contains("write hello")), "the pill showed " + string.Join(" | ", rig.Shown.Skip(shown)));
            });
        }
    }

    private static async Task Unproven(Headless on)
    {
        foreach (var made in new[] { "It is free of charge", "It takes half an hour", "Come next week", "الكشف مجاني" })
        {
            var inbox = new Inbox(Asks("Omar", "tell me about whitening"));
            var desk = Desk(inbox, out _);
            await Story(on, "a fact without a digit that nobody said is not typed: " + made, desk, new ScriptedBrain(t =>
                t.Has("stands neither") ? "skip \"Omar\" \"asks about whitening\"" : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"{made}\"\nkey return\ndone" : Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
                Same("", inbox.Unsent("Omar"), "the box");
            });
        }

        // An AI that writes the same again after it was told.
        foreach (var (words, own) in new[] { ("make a sheet for my trips", true), ("track my gym in a sheet", true), ("I want a times table for seven in a sheet", false), ("make my son a times table in a sheet", false), ("ابي جدول ضرب لولدي", false) })
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, (own ? "amounts of the owner's own never get into a table: " : "a times table is written, whoever wants it: ") + words, desk, new ScriptedBrain(t =>
                !t.Has("Google Sheets") ? "web sheets.new \"\"\nlook" : t.N > 6 ? "done" : "fill \"One\\t7\\nTwo\\t14\"\nsay \"Made it.\"\ndone"), async rig =>
            {
                await rig.Say(words);
                Expect(Sheets(desk).Typed.Contains("14") != own, "the sheet holds " + Sheets(desk).Typed);
            });
        }
    }
}
