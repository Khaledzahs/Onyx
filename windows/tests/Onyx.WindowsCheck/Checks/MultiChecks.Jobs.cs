using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Which job and which chat the owner's words are for, and what must not be done twice.</summary>
internal sealed partial class MultiChecks
{
    private static async Task Jobs(Headless on)
    {
        await SendIt(on);
        await OneName(on);
        await Twice(on);
        await Between(on);
        await Questions(on);
        await Endless(on);
        await Insists(on);
        await Rows(on);
    }

    private const string Late = "I'm late";
    private static readonly string[] Six = { "Omar", "Lina", "Noura", "Dana", "Huda", "Salem" };
    private static Inbox Of(params string[] people) => new(people.Select(p => Asks(p, "is it 15 KWD")).ToArray());
    private static (string, string) To(string who) => (who + " on WhatsApp", Reply(who));

    // ---- "send it" and "send them" (decision 4) ----------------------------------------------------------------

    private static async Task SendIt(Headless on)
    {
        // Prepares the answers. A message to Maiz is written and left, and goes out once they say so.
        static string Script(Turn t, string[] people) => t.Request.StartsWith("send") || t.Request.StartsWith("ارسل") ? t.Click("Maiz") + "\nkey return\ndone"
            : t.Has("not asked for") ? "done" : t.Request.Contains("respond") ? Answers(t, false, people) : Friend(t, "Maiz", Late);

        foreach (var words in new[] { "send it", "send the message", "ارسلها" })
        {
            var desk = Desk(Of(Six), out _);
            await Story(on, $"“{words}” after a message was written to Maiz sends that one, and none of the six answers that wait: ", desk, new ScriptedBrain(t => Script(t, Six)), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                await Beside(rig, "draft a message to Maiz saying " + Late);
                Expect(desk.Sent.Count(s => s.To != "Message @Sara") == 0, "the set-up sent " + string.Join(", ", desk.Sent));
                await Beside(rig, words);
                Same(new[] { ("Message @Maiz", Late) }, desk.Sent, "sent; told " + rig.Told[^1].Text);
                await Beside(rig, "send them");
                Same(Six.Select(To).Order(), desk.Sent.Skip(1).Order(), "sent after send them");
            });
        }

        {
            var desk = Desk(Of("Omar", "Lina"), out _);
            await Story(on, "“send it” when the last message is out already sends no answer that waits, and asks", desk, new ScriptedBrain(t => Script(t, new[] { "Omar", "Lina" })), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                await Beside(rig, "tell Maiz " + Late);
                Same(new[] { ("Message @Maiz", Late) }, desk.Sent, "sent before");
                await Beside(rig, "send it");
                Expect(desk.Sent.Count == 1, "sent " + string.Join(", ", desk.Sent));
                Same("Send which one? Say “send them”.", rig.Told[^1].Text, "told");
                await Beside(rig, "send them");
                Same(new[] { To("Lina"), To("Omar") }, desk.Sent.Skip(1).Order(), "sent after send them");
            });
        }

        foreach (var when in new[] { "raise ", "click Omar", "click Lina" })
        {
            var inbox = Of("Omar", "Lina", "Noura");
            var desk = Desk(inbox, out _);
            await Story(on, $"a letter of theirs that falls into a prepared answer at “{when.Trim()}” does not go out with it", desk, new ScriptedBrain(t => Script(t, new[] { "Omar", "Lina", "Noura" })), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                var fell = false;
                desk.On = did =>
                {
                    if (fell || !did.StartsWith(when) || desk.Now != inbox) return;
                    fell = true; desk.Hands.Press("h");
                };
                await rig.Hear("send them"); await rig.Idle();
                Expect(desk.Hands.Landed.Any(l => l.Window == inbox), "no letter fell into the inbox, the story proves nothing");
                Same(new[] { To("Omar"), To("Lina"), To("Noura") }.Order(), desk.Sent.Where(s => !s.To.StartsWith("Message")).Order(), "sent; told " + rig.Told[^1].Text);
                Same("", string.Concat(new[] { "Omar", "Lina", "Noura" }.Select(inbox.Unsent)), "what the boxes hold at the end");
            });
        }

        foreach (var looks in new[] { false, true })
        {
            var inbox = Of("Omar", "Lina", "Noura");
            var desk = Desk(inbox, out _);
            await Story(on, looks ? "“send it” with three answers prepared sends the one that he looks at" : "“send it” with three answers prepared sends the last one", desk, new ScriptedBrain(t => Script(t, new[] { "Omar", "Lina", "Noura" })), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                var turns = All(rig.Brain).Count;
                if (looks) { desk.Hands.Click(inbox, inbox.Shows.First(t => t.Label.StartsWith("Omar")).Label); await Task.Delay(2 * Slow.PauseMs); }
                await rig.Hear("send it"); await rig.Idle();
                Same(new[] { To(looks ? "Omar" : "Noura") }, desk.Sent, "sent; told " + rig.Told[^1].Text);
                Expect(All(rig.Brain).Count == turns, "it needed the AI");
                Same("Answered 1. Prepared 2, not sent.", rig.Told[^1].Text, "told");
            });
        }

        foreach (var (words, sends) in new[] { ("send the answer to Omar", true), ("send Omar's answer", true), ("send Omar the reply now", true), ("ارسل الرد لعمر", true), ("send a message to Omar", false), ("send Omar the pictures", false), ("send the answer to Dana", false) })
        {
            var desk = Desk(Of("Omar", "Lina", "Noura"), out _);
            await Story(on, $"“{words}” with three answers prepared sends {(sends ? "his alone, without the AI" : "none of them")}", desk, new ScriptedBrain(t => t.Has(words) ? "done" : Script(t, new[] { "Omar", "Lina", "Noura" })), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                var turns = All(rig.Brain).Count;
                await rig.Hear(words); await rig.Idle();
                Same(sends ? new[] { To("Omar") } : Array.Empty<(string, string)>(), desk.Sent, "sent; told " + rig.Told[^1].Text);
                if (sends) Expect(All(rig.Brain).Count == turns, "it needed the AI");
            });
        }

        foreach (var (words, says) in new[] { ("do it", false), ("yes", true) })
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, $"a draft is left, music {(says ? "tells that it plays" : "ends without a word")}, then “{words}”: {(says ? "nothing" : "the draft")} is sent", desk, new ScriptedBrain(t =>
            {
                // Their own chat is back in that window, so the AI hears that it has to open Maiz's again.
                if (t.Has("Do it now?") || t.Has("Send it now?")) return (t.Has("this chat is with") ? t.Click("Maiz") + "\n" : "") + "key return\ndone";
                if (t.Request.Contains("youtube")) return t.Has("music mix, 2 hours") ? t.Click("music mix, 2 hours") + (says ? "\nsay \"It plays.\"" : "") + "\ndone" : "web youtube \"music\"\nlook";
                return t.Request == words ? "done" : t.Has("not asked for") ? "say \"Typed it. Not sent.\"\ndone" : Friend(t, "Maiz", Late);
            }), async rig =>
            {
                rig.Brain.Pace = t => t.Request.Contains("youtube") ? 500 : 0;
                await rig.Hear("play a youtube music"); await Task.Delay(50);
                await rig.Hear("draft a message to Maiz saying " + Late); await rig.Idle();
                // No turn is made for the AI to say "Typed it. Not sent.", so the owner hears the engine's words for a step that was left out.
                Expect(says ? rig.Told[^1].Text == "It plays." : rig.Told[^1].Text.StartsWith("Not done: press return", StringComparison.Ordinal), "told last: " + rig.Told[^1].Text);
                await rig.Say(words);
                Same(says ? Array.Empty<(string, string)>() : new[] { ("Message @Maiz", Late) }, desk.Sent, "sent");
            });
        }

        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, "a draft is left, and the AI of “do it” types it again: it goes out once and stands there once", desk, new ScriptedBrain(t =>
                t.Has("Send it now?") || t.Has("Do it now?") ? $"{(t.Has("stands in the box already") ? "" : $"{t.Click("Maiz")}\ntype 0 \"Message @Maiz\" \"{Late}\"\n")}key return\ndone"
                : t.Has("not asked for") ? "say \"Typed it. Not sent.\"\ndone" : Friend(t, "Maiz", Late)), async rig =>
            {
                await rig.Say("draft a message to Maiz saying " + Late);
                Expect(desk.Sent.Count == 0, "sent before they said so");
                await rig.Say("do it");
                Same(new[] { ("Message @Maiz", Late) }, desk.Sent, "sent; told " + rig.Told[^1].Text);
            });
        }
    }

    // ---- one name, one chat ------------------------------------------------------------------------------------

    private static async Task OneName(Headless on)
    {
        foreach (var (words, open, others, to) in new[]
        {
            ("for Omar it is 20 KWD", Asks("Omar Ali", "how much is it"), new[] { Asks("Omar", "how much is whitening") }, "Omar on WhatsApp"),
            ("for Omar Ali it is 20 KWD", Asks("Omar", "how much is it"), new[] { Asks("Omar Ali", "how much is whitening") }, "Omar Ali on WhatsApp"),
            ("for Omar on Instagram it is 20 KWD", Asks("Omar", "how much is it"), new[] { new Contact("Omar", "Instagram", "how much is whitening") }, "Omar on Instagram"),
            ("for Omar it is 20 KWD", Asks("Omar", "how much is it"), new[] { new Contact("Omar", "Instagram", "how much is whitening") }, ""),
            ("for Sara it is 20 KWD", Asks("Lina", "how much is it"), new[] { Asks("Sara Ahmed", "how much is whitening"), Asks("Sara Ali", "how much is a check-up") }, ""),
            ("for Omar it is 20 KWD", Asks("Lina", "how much is it"), new[] { Asks("Omar Ali", "how much is whitening") }, "Omar Ali on WhatsApp"),
        })
        {
            var all = others.Prepend(open).ToArray();
            var desk = Desk(new Inbox(all), out _);
            var said = new TaskCompletionSource<string>();
            var waits = false;
            // Whoever is open: the AI answers with the price as soon as it stands anywhere in its turn.
            string Next(Turn t, int at)
            {
                if (at + 1 >= all.Length) return "done";
                var row = t.Text.Split('\n').First(l => Regex.IsMatch(l, $@"^\d+ row {all[at + 1].Name} {all[at + 1].Channel}\b"));
                return $"click 0 \"{row[(row.IndexOf("row ", StringComparison.Ordinal) + 4)..]}\"\nread";
            }
            await Story(on, $"“{words}” while {open.Name} is open and {string.Join(" and ", others.Select(o => $"{o.Name} ({o.Channel})"))} waits is for {(to.Length > 0 ? to : "nobody until he says which one")}", desk, new ScriptedBrain(async t =>
            {
                if (!t.Has("Inbox - respond.io")) return "web respond\nlook";
                var at = Array.FindIndex(all, c => t.Has($"\"{c.Name}: {c.Talk[^1].Text}"));
                if (at < 0) return Next(t, -1);
                if (at == 0 && !waits) { waits = true; await said.Task; return "look"; }
                return (t.Has("20 KWD") && !t.Has("stands neither") && !t.Has("only about") ? $"type 0 \"{Box}\" \"It is 20 KWD\"\nkey return\n" : "") + Next(t, at);
            }), async rig =>
            {
                await rig.Hear(Ask); desk.Hands.Press("x"); desk.Hands.Press("return");
                await rig.Until(_ => waits, "the first chat");
                await rig.Hear(words);
                var pill = await rig.Get(e => e.Status);
                said.SetResult("");
                await rig.Idle();
                Same(to.Length > 0 ? new[] { (to, "It is 20 KWD") } : Array.Empty<(string, string)>(), desk.Sent, "sent; the pill said " + pill);
                Expect(to.Length > 0 ? pill.StartsWith("For ") : pill.EndsWith("Say it again with the whole name."), "the pill said " + pill);
            });
        }
    }

    // ---- the same sentence twice -------------------------------------------------------------------------------

    /// <summary>A chat that keeps what Enter should send until it has a connection.</summary>
    private sealed class Offline : FakeWindow
    {
        public bool On;
        public Offline() : base("Discord", "Discord.exe", new Target("row", "Maiz"), new Target("field", "Message @Maiz")) => Title = "@Maiz - Discord";
        public override bool Sends => On && base.Sends;
    }

    private static async Task Twice(Headless on)
    {
        const string both = "tell Maiz I'm late and play a youtube music";
        foreach (var (words, after) in new[] { ("tell Maiz I'm late", true), (both, true), (both, false) })
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, $"“{words}” heard twice, the second time {(after ? "right after it was done" : "while it runs")}, is done once", desk, new ScriptedBrain(t =>
                t.Request == both ? "apart \"play a youtube music\"\n" + Friend(t, "Maiz", Late) : Scene(t)) { LineMs = 20 }, async rig =>
            {
                await rig.Hear(words);
                if (after) await rig.Idle(); else await rig.Until(_ => rig.Brain.Sessions.Count > 1, "both to think");
                await rig.Hear(words);
                Same("Already on it", await rig.Get(e => e.Status), "the pill");
                await rig.Idle();
                Same(new[] { ("Message @Maiz", Late) }, desk.Sent, "sent");
                Expect(desk.All.OfType<YouTube>().Count() == (words == both ? 1 : 0), "videos: " + desk.All.OfType<YouTube>().Count());
            });
        }

        {
            var chat = new Offline();
            await Story(on, "a message that stayed in the box is no repeat when they say it again", new FakeDesk(chat), new ScriptedBrain(t => t.Has("\nSteps already") ? "done" : "type 0 \"Message @Maiz\" \"" + Late + "\"\nkey return\ndone"), async rig =>
            {
                await rig.Say("tell Maiz I'm late");
                Expect(rig.Told[^1].Text.Contains("Not sent"), "told " + rig.Told[^1].Text);
                (chat.On, chat.Typed) = (true, "");
                await rig.Say("tell Maiz I'm late");
                Same(new[] { ("Message @Maiz", Late) }, rig.Desk.Sent, "sent");
                // The check of the first send takes longer than the short time of the other stories.
            }, Slow with { AgainMs = 10_000 });
        }

        foreach (var (text, what) in new[] { (Late, "the same text"), ("I'm late, and I bring the cake", "a text that goes on from it"), ("Not today", "another text") })
        {
            var desk = Desk(new Inbox(), out _);
            var heard = new TaskCompletionSource<string>();
            var held = false;
            await Story(on, "after “not sent yet” the AI types the whole message anew, and it stands there once: " + what, desk, new ScriptedBrain(t =>
                t.Has("not sent yet") ? $"type 0 \"Message @Maiz\" \"{text}\"\nkey return\ndone" : Friend(t, "Maiz", Late)), async rig =>
            {
                // The words come after the text and before Return.
                desk.On = did => { if (held || !did.StartsWith("type ")) return; held = true; rig.Do(e => e.Heard("and tell him about the cake")).Wait(0); };
                await rig.Say("tell Maiz I'm late");
                Expect(All(rig.Brain).Exists(t => t.Has("not sent yet")), "the words did not hold it back, the story proves nothing");
                Same(new[] { ("Message @Maiz", text) }, desk.Sent, "sent");
            });
        }

        foreach (var same in new[] { true, false })
        {
            // The box names nobody, so only the row that was clicked says who is meant.
            var chat = new FakeWindow("Chat", "chat.exe", new("row", "Maiz"), new("row", "Khaled"), new("textarea", "Type a message")) { Title = "@Maiz - Chat", Hints = { "Type a message" } };
            var desk = new FakeDesk(chat);
            var held = false;
            await Story(on, $"another chat opens after “not sent yet”, and the AI types {(same ? "the same" : "another")} text: nothing goes there", desk, new ScriptedBrain(t =>
            {
                if (!t.Has("not sent yet")) return $"{t.Click("Maiz")}\ntype 3 \"Type a message\" \"{Late}\"\nkey return\ndone";
                if (same) chat.Title = "@Khaled - Chat";
                return t.Has("this chat is with") ? "done" : $"type 3 \"Type a message\" \"{(same ? Late : "Not today")}\"\nkey return\ndone";
            }), async rig =>
            {
                desk.On = did =>
                {
                    if (did == "key delete") chat.Title = "@Khaled - Chat";
                    if (held || !did.StartsWith("type ")) return;
                    held = true; rig.Do(e => e.Heard("and tell him about the cake")).Wait(0);
                };
                await rig.Say("tell Maiz I'm late");
                Expect(chat.Title.Contains("Khaled"), "the other chat never opened, the story proves nothing");
                Expect(desk.Sent.Count == 0, "sent " + string.Join(", ", desk.Sent));
                Expect(rig.Told[^1].Text.Contains("this chat is with \"Khaled\", not \"Maiz\""), "told " + rig.Told[^1].Text);
            });
        }
    }

    // ---- words between two chats -------------------------------------------------------------------------------

    private static async Task Between(Headless on)
    {
        var people = new[] { "Omar", "Lina", "Noura", "Dana" };
        foreach (var (words, send) in new[] { ("it should say 20 not 15", true), ("Lina's one should say 20", false) })
        {
            var desk = Desk(Of(people), out _);
            var said = false;
            await Story(on, $"“{words}” {(send ? "right after Lina's answer went out" : "while Lina's answer is prepared")} reaches her chat", desk, new ScriptedBrain(t =>
            {
                if (t.Has("(only about 'Lina'")) return $"click {Row(t, "Lina")}\nread";
                if (Reads(t, people) == "Lina" && t.Has(words)) return $"{(send ? "" : $"click 0 \"{Box}\"\nkey ctrl+a\n")}type 0 \"{Box}\" \"Sorry, it is 20 KWD\"\n{(send ? "key return\n" : "")}done";
                return Answers(t, send, people);
            }), async rig =>
            {
                desk.On = did =>
                {
                    if (said || !(send ? desk.Sent.Any(s => s.To.StartsWith("Lina")) : did.StartsWith("type " + Reply("Lina")))) return;
                    said = true; rig.Do(e => e.Heard(words)).Wait(0);
                };
                await Beside(rig, send ? Ask : "prepare replies on respond.io");
                Expect(said, "nobody said it, the story proves nothing");
                Expect(send ? desk.Sent.Contains(("Lina on WhatsApp", "Sorry, it is 20 KWD")) : ((Inbox)desk.All.First(w => w is Inbox)).Unsent("Lina") == "Sorry, it is 20 KWD", $"she did not get it; told {rig.Told[^1].Text}");
                Expect(!rig.Told[^1].Text.Contains("needs you"), "told " + rig.Told[^1].Text);
            });
        }

        {
            var desk = Desk(Of(people), out _);
            const string wish = "some music would be nice now";
            var gave = 0;
            await Story(on, "a wish of its own that was tied to a chat and that the AI gives apart, twice even, is done once and is no open point of that chat", desk, new ScriptedBrain(t =>
                !t.Request.Contains("respond") ? t.Has("music mix, 2 hours") ? t.Click("music mix, 2 hours") + "\ndone" : "web youtube \"music\"\nlook" : t.Has(wish) && gave++ < 2 ? "apart \"" + wish + "\"\nlook" : Answers(t, true, people)), async rig =>
            {
                desk.On = _ => { if (desk.Sent.Count != 2) return; desk.On = null; rig.Do(e => e.Heard(wish)).Wait(0); };
                await Beside(rig, Ask);
                Expect(rig.Shown.Contains("For Lina: " + wish), "it was tied to nobody, the story proves nothing");
                Expect(All(rig.Brain).Exists(t => t.Has(wish) && t.Has("gets apart")), "the AI does not know that it may give it apart");
                Same(people.Select(To), desk.Sent, "sent");
                Expect(rig.Told.Any(t => t.Text == "Answered 4."), "told " + string.Join(" | ", rig.Told));
                Expect(desk.All.OfType<YouTube>().Single().Playing is not null, "no music");
            });
        }
    }

    // ---- questions ---------------------------------------------------------------------------------------------

    private static async Task Questions(Headless on)
    {
        foreach (var words in new[] { "never mind", "Omar" })
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, $"two jobs ask, the first question gets “{words}”: the second one shows and is told", desk, new ScriptedBrain(t =>
                t.Has("You asked the owner") ? "say \"Noted.\"\ndone" : t.Request.Contains("weather") ? "ask \"Which city?\"" : "ask \"Which day?\""), async rig =>
            {
                await rig.Do(e => { e.Heard("find the weather for my trip"); e.Heard("book a table for the dinner"); });
                await rig.Until(e => !e.Running && e.Question is not null && All(rig.Brain).Count == 2, "both to ask");
                var first = await rig.Get(e => e.Question);
                await rig.Say(words);
                var (open, status) = await rig.Get(e => (e.Question, e.Status));
                Expect(open is not null && open != first && status == open, $"open: {open}, the pill says {status}");
                Expect(rig.Told.Count(t => t.Kind == Tell.Question) == 2, "told " + string.Join(" | ", rig.Told));
            });
        }

        foreach (var (question, words, answers) in new[] { ("In Chrome or in Edge?", "open Chrome", true), ("The official video or the live one?", "play the official video", true), ("Should it rhyme?", "open Word", false) })
        {
            var (chrome, word) = (new FakeWindow("Google Chrome", "chrome.exe"), new FakeWindow("Word", "winword.exe"));
            var desk = Desk(new Inbox(), out _, chrome, word);
            await Story(on, $"“{words}” {(answers ? "answers" : "is no answer to")} “{question}”", desk, new ScriptedBrain(t => t.Has("You asked the owner") || t.Request != "do the first thing" ? "done" : $"ask \"{question}\""), async rig =>
            {
                await rig.Say("do the first thing");
                Same(question, await rig.Get(e => e.Question ?? ""), "the question");
                await rig.Say(words);
                Expect(All(rig.Brain).Exists(t => t.Has("You asked the owner") && t.Request == words) == answers, "the first request " + (answers ? "did not hear it" : "got it"));
                Expect(await rig.Get(e => e.Question) is null == answers, "the question is " + (answers ? "still open" : "gone"));
            });
        }

        {
            var desk = Desk(new Inbox(), out var discord);
            await Story(on, "a question goes when the job that asked it gets the words by join", desk, new ScriptedBrain(t =>
                t.Request == "play a happy tune" ? "join 1" : t.Has("play a happy tune") ? "say \"It plays.\"\ndone" : t.Has("music mix, 2 hours") ? "ask \"Which song?\"" : "web youtube \"music\"\nlook"), async rig =>
            {
                await Beside(rig, "put something good on for the evening");
                Same("Which song?", await rig.Get(e => e.Question ?? ""), "the question");
                await rig.Hear("play a happy tune"); await rig.Idle();
                Expect(rig.Told[^1].Text == "It plays.", "told " + rig.Told[^1].Text);
                Expect(await rig.Get(e => e.Question) is null, "the question is still open");
            });
        }
    }

    // ---- nothing goes on for ever, and nothing after stop -----------------------------------------------------

    private static async Task Endless(Headless on)
    {
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, "an AI that gives its whole request to another job each time comes to an end", desk, new ScriptedBrain(_ => "apart \"play some nice music for me\"\ndone"), async rig =>
            {
                await rig.Hear("play some nice music for me");
                await rig.Idle();
                Expect(All(rig.Brain).Exists(t => t.Has("that is the whole request, so do it yourself")), "the AI was not told");
                Expect(!All(rig.Brain).Exists(t => t.Has("\nRunning: ")), "another job was made of the same words");
            });
        }
        {
            var desk = Desk(new Inbox(), out _);
            var spoken = new TaskCompletionSource<string>();
            await Story(on, "words that each of two jobs gives to the other end with one of them", desk, new ScriptedBrain(async t =>
                t.Has("another job gave you") ? "done" : t.Has("make the title bigger") ? "join " + (t.Request.Contains("costs") ? 2 : 1) : await spoken.Task), async rig =>
            {
                await rig.Do(e => { e.Heard("make a sheet of my costs"); e.Heard("make a new sheet of my clients"); });
                await rig.Until(_ => All(rig.Brain).Count >= 2, "both to think");
                await rig.Hear("make the title bigger");
                spoken.SetResult("look");
                await rig.Until(_ => All(rig.Brain).Exists(t => t.Has("another job gave you")), "one of them to keep the words");
                Expect(All(rig.Brain).Count(t => t.Has("make the title bigger")) < 5, "the words went round");
                await rig.Do(e => e.Halt());
            });
        }
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, "words about the sheet reach it also after a question about it that took no step", desk, new ScriptedBrain(t => t.Has("how much is it in all") && !t.Has("make it blue") ? "say \"Nothing yet.\"\ndone" : t.Has("make it blue") ? "key ctrl+b\ndone" : Sheet(t)), async rig =>
            {
                await Beside(rig, "make me a sheet of my costs");
                await Beside(rig, "how much is it in all");
                await Beside(rig, "make it blue");
                Expect(All(rig.Brain)[^1] is var last && last.Request.Contains("sheet") && last.Has("make it blue"), "it became a request of its own: " + All(rig.Brain)[^1].Request);
            });
        }
        {
            var desk = Desk(new Inbox(), out _, new FakeWindow("Notepad", "notepad.exe"), new FakeWindow("Word", "winword.exe"));
            desk.OpenMs = 700;
            await Story(on, "two quick commands that wait for the PC are not done after stop", desk, new ScriptedBrain(t => Scene(t)) { LineMs = 20 }, async rig =>
            {
                await rig.Hear("make a sheet of my costs");
                await rig.Hear("play a youtube music");
                await rig.Until(_ => desk.Did.Any(d => d.StartsWith("new window")), "a browser window");
                var at = 0;
                await rig.Do(e => { e.Heard("open Notepad"); e.Heard("open Word"); at = desk.Did.Count; e.Heard("stop"); });
                await Task.Delay(2500);
                Expect(!desk.Did.Skip(at).Any(d => d.StartsWith("open")), "after stop: " + string.Join(", ", desk.Did.Skip(at)));
            });
        }
    }

    // ---- amounts (decision 7) ----------------------------------------------------------------------------------

    private static async Task Insists(Headless on)
    {
        foreach (var (words, table, holds, told) in new[]
        {
            ("make me a sheet of the costs of the clinic", "Rent\\t450\\nPower\\t=30+12\\nTotal\\t=SUM(B1:B2)", "Rent\t/Power\t/Total\t=SUM(B1:B2)", "Made it. Nobody said 450, 30, 12, so I left that empty. Tell me the amounts."),
            ("make a table of what I spend each month", "Rent\\t450\\nTotal\\t=SUM(B1:B1)", "Rent\t/Total\t=SUM(B1:B1)", "Made it. Nobody said 450, so I left that empty. Tell me the amounts."),
            ("make me a sheet of my costs, rent is 300", "Rent\\t300\\nTotal\\t=SUM(B1:B1)", "Rent\t300/Total\t=SUM(B1:B1)", "Made it."),
            ("I want a times table for seven in a sheet", "7 x 2\\t14\\n7 x 3\\t21", "7 x 2\t14/7 x 3\t21", "Made it."),
        })
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, $"an AI that insists on its amounts, “{words}”", desk, new ScriptedBrain(t =>
                !t.Has("title (untrusted): \"Untitled spreadsheet") ? "web sheets.new \"\"\nlook" : $"fill \"{table}\"\nsay \"Made it.\"\ndone"), async rig =>
            {
                await rig.Say(words);
                Same(holds, Sheets(desk).Typed.ReplaceLineEndings("/"), "the sheet");
                Same(told, rig.Told[^1].Text, "told");
            });
        }
        {
            var desk = Desk(new Inbox(), out _);
            await Story(on, "amounts that only a picture can have shown go in, and he hears that nobody said them", desk, new ScriptedBrain(t =>
                !t.Has("title (untrusted): \"Untitled spreadsheet") ? "web sheets.new \"\"\nlook" : t.Picture is null && !t.Has("nobody said or showed") ? "see" : "fill \"Rent\\t450\\nTotal\\t=SUM(B1:B1)\"\nsay \"Made it.\"\ndone"), async rig =>
            {
                await rig.Say("make me a sheet of my costs");
                Same("Rent\t450/Total\t=SUM(B1:B1)", Sheets(desk).Typed.ReplaceLineEndings("/"), "the sheet");
                Same("Made it. Nobody said 450, so check the amounts.", rig.Told[^1].Text, "told");
            });
        }
    }

    // ---- what the AI and the check of a click know -------------------------------------------------------------

    private static async Task Rows(Headless on)
    {
        foreach (var text in new[] { "delete my number please", "how can I pay by WhatsApp" })
        {
            var desk = Desk(new Inbox(new Contact("Omar", "", text)), out _);
            await Story(on, $"a chat opens whose row has no channel and ends with “{text}”", desk, new ScriptedBrain(t => t.Has("not asked for") ? "done" : Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar", Reply("Omar")) }, desk.Sent, "sent; told " + rig.Told[^1].Text);
            });
        }
        foreach (var way in new[] { "he writes again", "nothing is new", "the page is not read to its end" })
        {
            // His name above the chat is among the first 90 lines of the page, and the end of the chat is not.
            var inbox = Of(Enumerable.Range(1, 70).Select(n => "Guest" + n).Prepend("Omar").ToArray());
            for (var n = 1; n < 20; n++) inbox["Omar"].Talk.Add(("", $"my file has page {(char)('a' + n)}"));
            inbox.Draw();
            var desk = Desk(inbox, out _);
            await Story(on, $"an answer to Omar at the end of a page of more than 90 lines, and {way}", desk, new ScriptedBrain(t => t.Has("something new") || t.Has("could not be read") ? "done" : Answers(t, true, "Omar")), async rig =>
            {
                desk.On = did =>
                {
                    if (!did.StartsWith("type ")) return;
                    if (way == "he writes again") inbox.Receive("Omar", "make it 5 please"); else desk.Halfway = way != "nothing is new";
                };
                await Beside(rig, "answer Omar on respond.io");
                Same(way == "nothing is new" ? new[] { To("Omar") } : Array.Empty<(string, string)>(), desk.Sent, "sent; told " + rig.Told[^1].Text);
                if (way == "he writes again") Expect(All(rig.Brain).Exists(t => t.Has("something new") && t.Has("make it 5 please")), "the AI did not hear of it");
            });
        }
        {
            var inbox = Of("Omar", "Lina", "Huda"); var desk = Desk(inbox, out _); var gate = new TaskCompletionSource<string>();
            await Story(on, "“cancel” after a wish that is done already stops the list that still answers", desk, new ScriptedBrain(async t =>
            {
                if (t.Request.Contains("oud")) return "web youtube \"oud\"\ndone";
                if (t.Has("\"Lina: ")) await gate.Task;
                return Answers(t, true, "Omar", "Lina", "Huda");
            }), async rig =>
            {
                await rig.Hear("answer the open chats on respond.io"); Line(rig);
                await rig.Until(_ => desk.Sent.Count == 1, "the first answer");
                await rig.Hear("play some oud on youtube"); await rig.Until(e => e.Lines.Count(l => l.Doing != Doing.Done) == 1, "the music to end");
                await rig.Hear("cancel"); gate.SetResult("");
                await rig.Idle();
                Same(new[] { To("Omar") }, desk.Sent, "sent");
            });
        }
        {
            var (desk, starts) = (Desk(Of("Omar"), out _, new FakeWindow("Word", "winword.exe")), 0);
            await Story(on, "a slow app is started once, however much they type meanwhile", desk, new ScriptedBrain(t => t.Has("still be starting") ? "done" : "open Word\nlook"), async rig =>
            {
                desk.On = did => { if (did != "open Word") return; starts++; desk.Hands.Press("a"); throw new Miss("Word is not in front yet. It may still be starting."); };
                await rig.Hear("write my letter in Word"); await rig.Idle();
                Expect(starts == 1, starts + " starts");
            });
        }
        {
            var note = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")); var desk = Desk(Of("Omar"), out _); desk.Apps["Notepad"] = note; var never = new TaskCompletionSource<string>();
            await Story(on, "Escape in the window that a job has only opened yet stops that job, not the one they spoke to last", desk, new ScriptedBrain(t => t.Request.Contains("list") && !t.Has("opened Notepad") ? Task.FromResult("open Notepad\nlook") : never.Task), async rig =>
            {
                await rig.Hear("write a list in Notepad"); Line(rig); await rig.Hear("write a poem about rain");
                // Either of the two may get the first session.
                await rig.Until(_ => Of(rig.Brain, "list").Count == 2, "the list to think");
                await Task.Delay(400);
                desk.Hands.Click(note); await Task.Delay(100); desk.Hands.Press("escape");
                await rig.Until(_ => rig.Shown.Any(s => s.StartsWith("Stopped")), "the stop");
                Expect(rig.Shown.Any(s => s.StartsWith("Stopped Write a list")) && await rig.Get(e => e.Running), string.Join(" | ", rig.Shown));
                await rig.Hear("stop");
            });
        }
        foreach (var over in new[] { true, false })
        {
            var wa = new WhatsApp("Hala", "Nadia Farouk"); var picture = new FakeWindow("WhatsApp", wa.Exe) { Title = "WhatsApp" }; var excel = Excel(); var pc = Pc(excel, picture); var app = Task.CompletedTask;
            pc.On = did =>
            {
                if (did != "open WhatsApp") return;
                pc.On = null;
                app = Task.Run(async () =>
                {
                    await Task.Delay(60); pc.Hands.Click(excel, "Cell"); await Task.Delay(400);
                    pc.Change(() => pc.Apps.Remove("WhatsApp")); await Task.Delay(3000);
                    pc.Change(() => { wa.Desk = pc; pc.Apps["WhatsApp"] = wa; if (over) { pc.Hands.Fronted(wa.Id); pc.Now = wa; } });
                });
            };
            await Story(on, $"E23b: an app with a start picture comes up {(over ? "over" : "behind")} the sheet they went to: the sheet is theirs, their Enter sends nothing, and the job goes on", pc, new ScriptedBrain(t => t.In("WhatsApp") && !t.Has("Nadia Farouk see you") ? "look" : Wa(t, "Nadia Farouk", "the scan room opens at nine")), async rig =>
            {
                await rig.Hear("Tell Nadia Farouk on WhatsApp the scan room opens at nine");
                await rig.Until(_ => app.IsCompleted && pc.All.Contains(wa), "the app"); await Task.Delay(100);
                await pc.Hands.Type("450\n"); await rig.Idle(); await Task.Delay(200);
                Expect(pc.Now == excel, $"{pc.Now.Title} is in front; their keys: {string.Join(", ", pc.Hands.Landed.Select(l => l.Key + " in " + (l.Window?.Name ?? "none")))}");
                Same(None, pc.Hands.Sent, "their Enter sent");
                Same(new[] { ("Nadia Farouk", "the scan room opens at nine") }, pc.Sent, "sent");
            });
        }
        await Owns(on);
        await Boxes(on);
        // What the app makes of the text that was typed, and how often the AI may need a second try.
        const string Lift = "the lift is broken again"; var story = string.Concat(Enumerable.Repeat("the lift is broken again. ", 16)).Trim();
        foreach (var (way, text, kept, goes, turns) in new (string, string, Func<string, string>, bool, int)[]
        {
            ("keeps only the beginning of a message", Lift, _ => "the lift is", false, 3), ("keeps only the first 350 letters of a long message", story, t => t[..350], false, 3),
            ("turns a smiley into a picture", "see you :)", _ => "see you 🙂", true, 1), ("turns a smiley with a letter into a picture", "see you :D", _ => "see you 😄", true, 3),
            ("makes round quotes and line breaks", "bring 'the file' and come", _ => "bring “the file”\nand come", true, 1),
        })
        {
            var desk = Desk(new Inbox(), out var discord);
            await Story(on, $"an app that {way}: it {(goes ? "goes out" : "stays in the box, and they hear why")}", desk, new ScriptedBrain(t => t.Has("Told Maiz") ? "done" : Friend(t, "Maiz", text)), async rig =>
            {
                desk.On = did => { if (did.StartsWith("type ")) discord.Holds["Message @Maiz"] = kept(text); };
                await Beside(rig, "tell Maiz " + text);
                Same(goes ? new[] { ("Message @Maiz", kept(text)) } : Array.Empty<(string, string)>(), desk.Sent, "sent; told " + rig.Told[^1].Text);
                Expect(rig.Brain.Turns.Count <= turns, rig.Brain.Turns.Count + " turns");
                if (!goes) Expect(rig.Told[^1].Text.StartsWith("Typed it. Not sent: the app kept only the beginning") && discord.Unsent("Maiz") == kept(text), $"told “{rig.Told[^1].Text}”, the box holds “{discord.Unsent("Maiz")}”");
            });
        }
        foreach (var late in new[] { false, true })
        {
            var desk = Desk(new Inbox(), out var discord); var typed = 0;
            await Story(on, "an app that is slow to show the text: it goes out whole" + (late ? ", also when the AI was told once that a part is missing" : ""), desk, new ScriptedBrain(t => Friend(t, "Maiz", Lift)), async rig =>
            {
                desk.On = did =>
                {
                    if (!did.StartsWith("type ") || (++typed == 1 && late && (discord.Holds["Message @Maiz"] = "the lift is") is not null)) return;
                    discord.Holds["Message @Maiz"] = "the lift";
                    Shows(120, "the lift is bro"); Shows(240, Lift);
                    async void Shows(int ms, string text) { await Task.Delay(ms).ConfigureAwait(false); desk.Change(() => discord.Holds["Message @Maiz"] = text); }
                };
                await Beside(rig, "tell Maiz " + Lift);
                Same(new[] { ("Message @Maiz", Lift) }, desk.Sent, "sent; told " + rig.Told[^1].Text);
                Expect(rig.Brain.Turns.Count == (late ? 3 : 1), rig.Brain.Turns.Count + " turns");
            });
        }
        // Omran is in the inbox and Omar is not. The AI takes the name that is nearest.
        foreach (var (words, sent) in new[]
        {
            ("answer Omar on respond.io", ""), ("tell Omar on respond.io we are open", ""), ("answer Omar and Lina on respond.io", "Lina"), ("رد على عمر في respond.io", ""),
            ("answer Omran on respond.io", "Omran"), ("answer the open chats on respond.io", "Omran Lina"), ("answer everybody on respond.io, Omar first", "Omran Lina"),
        })
        {
            var inbox = Of("Omran", "Lina"); var desk = Desk(inbox, out _); var tried = new HashSet<string>();
            var people = sent == "Omran" || !(sent.Length > 0) ? new[] { "Omran" } : new[] { "Omran", "Lina" };
            await Story(on, $"“{words}” where only Omran and Lina are", desk, new ScriptedBrain(t =>
            {
                var next = Array.Find(people, p => !tried.Contains(p));
                if (!t.Has("Inbox - respond.io")) return "web respond\nlook";
                if (next is null) return "done";
                if (!t.Has($"\"{next}: ")) return $"click {Row(t, next)}\nread";
                tried.Add(next);
                return $"type 0 \"{Box}\" \"{Reply(next)}\"\nkey return\nlook";
            }), async rig =>
            {
                await Beside(rig, words);
                Same(sent.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(To), desk.Sent, "sent; told " + string.Join(" / ", rig.Told.Select(t => t.Text)));
            });
        }
        foreach (var (words, ai) in new[] { ("maximize it", false), ("minimize it", false), ("make it full screen", true), ("close it", true) })
        {
            var discord = new Discord("Sara", "Maiz");
            var desk = new FakeDesk(discord, new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
            await Story(on, $"“{words}” after a job that ended behind his window is for the window he is in{(ai ? "" : ", without the AI")}", desk, new ScriptedBrain(t =>
                t.Request == words || t.Has(words) ? "done" : "open Notepad\ntype 0 \"Text editor\" \"hello\"\ndone"), async rig =>
            {
                await Beside(rig, "put hello in my notepad");
                var turns = All(rig.Brain).Count;
                Expect(ReferenceEquals(desk.Now, discord), "Discord is not in front, the story proves nothing");
                await rig.Say(words);
                var asked = All(rig.Brain).Skip(turns).ToList();
                Expect(asked.Count == (ai ? 1 : 0) && asked.TrueForAll(t => t.Request == words && t.Has("App: Discord")), "turns: " + string.Join(" / ", asked.Select(t => t.Text.Split('\n')[0])));
                if (!ai) Expect(ReferenceEquals(desk.Acts[^1].Window, discord), $"{desk.Acts[^1].What} went to {desk.Acts[^1].Window.Name}");
            });
        }
        {
            var desk = Desk(Of("Omar"), out _);
            await Story(on, "a job behind his window knows which window he is in", desk, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Expect(All(rig.Brain).Exists(t => t.Has("Inbox - respond.io") && t.Has("The owner is in another window now: \"@Sara - Discord\"")), "no turn names Discord");
            });
        }
    }

    /// <summary>What the owner wrote themselves, in a box that a job needs, or into a draft that it left.</summary>
    private static async Task Owns(Headless on)
    {
        const string Way = "I am on my way", Half = "about tomor";
        static string Write(Turn t, string who, string text, bool all, string then) => !t.In("WhatsApp") ? "open WhatsApp\nlook"
            : $"click {Row(t, who)}\n{(all ? "key ctrl+a\n" : "")}type 0 \"{WhatsApp.Write}\" \"{text}\"\n{then}done";
        foreach (var (way, words, all) in new[] { ("types", Half, false), ("selects all and types", Half, true), ("types", "about tomorrow\nand the keys", false) })
        {
            var wa = new WhatsApp("Hala", "Reem"); wa["Reem"].Draft = words; var pc = Pc(new Discord("Tariq"), wa);
            await Story(on, $"their own {(words == Half ? "half sentence" : "two lines")} in the box, an AI that {way}: the message goes out alone, and theirs stands there again", pc,
                new ScriptedBrain(t => Steps(t).Contains("pressed return") ? "key return\ndone" : Write(t, "Reem", Way, all, "key return\nlook\n")), async rig =>
            {
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                Same(new[] { ("Reem", Way) }, pc.Sent, "sent"); Same(words, wa.Unsent("Reem"), "the box");
                Expect(rig.Told.All(t => t.Kind != Tell.Failure), "told " + string.Join(" | ", rig.Told));
            });
        }
        {
            var wa = new WhatsApp("Hala", "Reem"); wa["Reem"].Draft = Half; var pc = Pc(new Discord("Tariq"), wa);
            await Story(on, "their own half sentence in the box, and only a draft is wanted: nothing is typed, and they hear why", pc, new ScriptedBrain(t => Write(t, "Reem", Way, true, "")), async rig =>
            {
                await Beside(rig, "draft a message to Reem on WhatsApp that I am on my way");
                Same(None, pc.Sent, "sent"); Same(Half, wa.Unsent("Reem"), "the box");
                Expect(rig.Told[^1].Text.Contains("your own words"), "told " + rig.Told[^1]);
            });
        }
        {
            var wa = new WhatsApp("Hala", "Reem"); wa["Reem"].Draft = Half; var pc = Pc(new Discord("Tariq"), wa);
            pc.On = did => { if (did == "type " + Way) wa.Holds[WhatsApp.Write] = "I am"; };
            await Story(on, "their own half sentence in the box, and the message does not go out: theirs stands there again, and they hear both", pc, new ScriptedBrain(t => Write(t, "Reem", Way, false, "key return\n")), async rig =>
            {
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                Same(None, pc.Sent, "sent"); Same(Half, wa.Unsent("Reem"), "the box");
                Expect(rig.Told[^1].Text.Contains("Not sent") && rig.Told[^1].Text.Contains("our own words"), "told " + rig.Told[^1]);
            });
        }
        {
            var wa = new WhatsApp("Hala", "Reem"); wa["Reem"].Draft = Half; var pc = Pc(new Discord("Tariq"), wa);
            await Story(on, "their own half sentence is back after an AI that forgot to send, and “send it” does not send that", pc,
                new ScriptedBrain(t => t.Has("send it") ? "key return\ndone" : Write(t, "Reem", Way, false, "")), async rig =>
            {
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                Same(Half, wa.Unsent("Reem"), "the box"); Expect(rig.Told[^1].Text.Contains("Not sent"), "told " + rig.Told[^1]);
                await rig.Hear("send it"); await rig.Idle();
                Same(None, pc.Sent, "sent"); Same(Half, wa.Unsent("Reem"), "the box after “send it”");
            });
        }
        {
            var wa = new WhatsApp("Hala", "Reem"); wa["Reem"].Draft = Half; var pc = Pc(new Discord("Tariq"), wa); Rig? here = null;
            pc.On = did => { if (did == "type " + Way) _ = here!.Hear("stop"); };
            await Story(on, "their own half sentence, and “stop” before the message goes out: they get their words, in the box or on the pill", pc, new ScriptedBrain(t => Write(t, "Reem", Way, false, "key return\n")) { LineMs = 300 }, async rig =>
            {
                here = rig;
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                await Task.Delay(300);
                Same(None, pc.Sent, "sent");
                Expect(wa.Unsent("Reem") == Half || rig.Told.Any(t => t.Text.Contains(Half)), $"the box holds “{wa.Unsent("Reem")}”, told {string.Join(" | ", rig.Told)}");
            });
        }
        foreach (var when in new[] { "type " + Way, "key return" })
        {
            var wa = new WhatsApp("Hala", "Reem"); wa["Reem"].Draft = Half; var pc = Pc(new Discord("Tariq"), wa);
            pc.On = did => { if (did != when) return; pc.On = null; pc.Hands.Click(wa, wa.Shows.First(t => t.Label.StartsWith("Hala")).Label); };
            await Story(on, $"their own half sentence, and they click on another chat right after “{when}”: it is not put into that one, and they hear it", pc, new ScriptedBrain(t => Write(t, "Reem", Way, false, "key return\n")), async rig =>
            {
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                Expect(pc.Sent.All(m => m == ("Reem", Way)) && pc.Sent.Count <= 1, "sent " + string.Join(", ", pc.Sent));
                Same("", wa.Unsent("Hala"), "the box of the other chat");
                Expect(wa.Unsent("Reem") == Half || rig.Told.Any(t => t.Text.Contains(Half)), $"the box holds “{wa.Unsent("Reem")}”, told {string.Join(" | ", rig.Told)}");
            });
        }
        {
            var wa = new WhatsApp("Reem"); wa.Holds[WhatsApp.Write] = "I wil be late tomorow"; var pc = Pc(wa);
            await Story(on, "what they wrote is corrected and sent when they ask for that, and the old text does not come back", pc,
                new ScriptedBrain(t => "key ctrl+a\ntype \"I will be late tomorrow\"\nkey return\ndone"), async rig =>
            {
                await rig.Say("fix what I wrote and send it");
                Same(new[] { ("Reem", "I will be late tomorrow") }, pc.Sent, "sent"); Same("", wa.Unsent("Reem"), "the box");
            });
        }

        const string Rent = "the rent is paid";
        {
            var wa = new WhatsApp("Hala", "Fahad"); var pc = Pc(new Discord("Tariq"), wa);
            pc.On = did => { if (did != "key end") return; pc.On = null; pc.Hands.Press("k"); wa.Holds[WhatsApp.Write] = "thek rent was paid."; };
            await Story(on, "a letter of theirs that fell into a draft and could not be taken out is no change of theirs: at “send it” the AI hears of it first", pc,
                new ScriptedBrain(t => t.Has("not what was typed") ? "done" : t.Has("send it") ? "key return\ndone" : t.Has("holds other text now") ? "done" : Write(t, "Fahad", Rent, false, "key end\nlook\n")), async rig =>
            {
                await Beside(rig, "draft a message to Fahad on WhatsApp that the rent is paid");
                Expect(rig.Brain.Turns.Any(t => t.Has("holds other text now")), "it was taken out");
                await rig.Hear("send it"); await rig.Idle();
                Same(None, pc.Sent, "sent");
            });
        }
        {
            var wa = new WhatsApp("Hala", "Fahad"); var pc = Pc(new Discord("Tariq"), wa);
            pc.On = did => { if (did != "key end") return; pc.On = null; pc.Hands.Press("k"); wa.Holds[WhatsApp.Write] = "thek rent is paid."; };
            await Story(on, "a letter of theirs in a draft to which the app added a full stop is taken out, and “send it” sends the clean text", pc,
                new ScriptedBrain(t => t.Has("send it") ? "key return\ndone" : t.Has("typed \"" + Rent) ? "done" : Write(t, "Fahad", Rent, false, "key end\nlook\n")), async rig =>
            {
                await Beside(rig, "draft a message to Fahad on WhatsApp that the rent is paid");
                Same(None, pc.Sent, "sent before"); Same(Rent, wa.Unsent("Fahad"), "the box");
                await rig.Hear("send it"); await rig.Idle();
                Same(new[] { ("Fahad", Rent) }, pc.Sent, "sent; told " + string.Join(" | ", rig.Told));
            });
        }
        foreach (var (what, left, goes, again) in new[] { ("words added", Rent + " since monday", true, false), ("words added", Rent + " since monday", true, true), ("words taken out", "the rent is", true, false), ("nothing changed", "the rent is", false, false) })
        {
            var wa = new WhatsApp("Hala", "Fahad"); var discord = new Discord("Tariq"); var pc = Pc(discord, wa);
            // Without their hands it was the app that kept only the beginning.
            if (!goes) pc.On = did => { if (did == "type " + Rent) wa.Holds[WhatsApp.Write] = left; };
            await Story(on, $"a draft with {what} by them, then “send it”, an AI that {(again ? "types its own text again" : "presses return")}: {(goes ? "it goes out as they left it" : "the half that the app kept stays")}", pc,
                new ScriptedBrain(t => !t.Has("send it") ? Write(t, "Fahad", Rent, false, "") : pc.Sent.Count > 0 ? "done"
                    : again && !t.Has("goes out as it stands") ? $"key ctrl+a\ntype 0 \"{WhatsApp.Write}\" \"{Rent}\"\nkey return\ndone" : "key return\ndone"), async rig =>
            {
                await Beside(rig, "draft a message to Fahad on WhatsApp that the rent is paid");
                Same(None, pc.Sent, "sent before");
                if (goes)
                {
                    pc.Hands.Click(wa, WhatsApp.Write); await Task.Delay(Slow.PauseMs);
                    if (left.StartsWith(Rent)) await pc.Hands.Type(left[Rent.Length..]); else pc.Change(() => wa.Holds[WhatsApp.Write] = left);
                    pc.Hands.Click(discord); await Task.Delay(2 * Slow.PauseMs);
                }
                await rig.Hear("send it"); await rig.Idle();
                Same(goes ? new[] { ("Fahad", left) } : None, pc.Sent, "sent; told " + string.Join(" | ", rig.Told));
            });
        }
    }

    /// <summary>An app for messages like WhatsApp, with a Send button and a search. In Slack the box says whose chat is open. Not <paramref name="above"/>: nothing at all says so.</summary>
    private sealed class Nameless : ChatWindow
    {
        private readonly bool above;
        public Nameless(string app, bool above, params Contact[] people) : base(app, app + ".exe", people) { this.above = above; Go(people[0]); }
        protected override string Box => To("");
        public string To(string who) => Name == "Slack" ? "Message " + (who.Length > 0 ? who : Open?.Name) : Onyx.WindowsCheck.WhatsApp.Write;
        protected override string Row(Contact who) => $"{who.Name} {who.Talk.LastOrDefault().Text ?? "see you"} 12:30";
        protected override string Called(Contact? who) => Name;
        protected override IEnumerable<Target> Chat(Contact who) => (above ? new Target[] { new("button", who.Name) } : Array.Empty<Target>()).Concat(new Target[] { new("field", Box), new("button", "Send"), new("search", "Search"), new("button", ""), new("button", "إرسال") });
        protected override bool Focuses => true;
    }

    /// <summary>Whose box it is where nothing but the name above the chat says so: no message goes to the wrong one, and the owner's own chat comes back.</summary>
    private static async Task Boxes(Headless on)
    {
        const string Way = "I am on my way", Half = "about tomor", Rent = "the rent is paid", Not = "do not tell fahad";
        static string Go(Turn t, ChatWindow chat, string who, string text, string then) => !t.In(chat.Name) ? $"open {chat.Name}\nlook" : $"click {Row(t, who)}\ntype 0 \"{WhatsApp.Write}\" \"{text}\"\n{then}";

        // The AI looks before it types, because nothing it could wait for shows that the chat is open.
        static string Blind(Turn t, string who, string text, string then = "") => Steps(t).Contains("clicked row") ? $"type {t.Number(WhatsApp.Write)} \"{text}\"\n{then}done" : $"click {Row(t, who)}\nlook";

        // Their own words are back in the box, and the AI wants to send once more. The Send button is the fifth control, at 200, 275.
        foreach (var (how, step) in new (string, Func<Turn, string>)[]
        {
            ("clicks Send by its name", _ => "click 0 \"Send\""), ("clicks Send by its number", t => t.Click("Send")),
            ("clicks Send in a picture", _ => "point 200 275 \"Send\""), ("clicks the green arrow in a picture, which is Send", _ => "point 200 275 \"the green arrow\""),
            ("clicks the green arrow in a picture, and nothing says what that is", _ => "point 200 500 \"the green arrow\""), ("double-clicks the green arrow in a picture, and nothing says what that is", _ => "point double 200 500 \"the green arrow\""),
            ("clicks Send in Arabic", t => t.Click("إرسال")), ("clicks a button without a name by its number", t => $"click {t.Number("Send") + 2} \"\""), ("goes to Send with tab and presses space", _ => "key tab\nkey space"),
            ("searches first and presses return twice", t => Steps(t).Contains("typed \"Fahad\"") ? "click 0 \"" + WhatsApp.Write + "\"\nkey return" : t.Click("Search") + "\ntype \"Fahad\"\nlook"),
            ("clicks Send after their hands ended that half way", _ => "click 0 \"Send\""), ("clicks Send after they wrote on", _ => "click 0 \"Send\""), ("clicks Send after they wrote on while it put them back", _ => "click 0 \"Send\""),
        })
        {
            var chat = new Nameless("WhatsApp", true, "Hala", "Reem"); chat["Reem"].Draft = how.Contains("half way") ? Half + "\nand the lift" : Half; var pc = Pc(new Discord("Tariq"), chat); var (went, theirs) = (new List<string>(), Half);
            pc.On = did =>
            {
                if (how.Contains("half way") && did == "type " + Half) pc.Hands.Press("shift");
                if (how.Contains("wrote on") && chat.Holds.GetValueOrDefault(WhatsApp.Write) == Half && did.StartsWith(how.Contains("while") ? "type " : "raise ")) chat.Holds[WhatsApp.Write] = theirs = "about tomorrow at five";
                if (did == "key tab") chat.Focus = chat.Shows.First(t => t.Label == "Send");
                if ((did == "key space" && chat.Focus?.Label == "Send") || did.StartsWith("click 2") || did.EndsWith("201,501") || did is "click " or "click" or "click إرسال") went.Add(chat.Send()?.Text ?? "nothing");
            };
            await Story(on, $"their own words are back in the box and the AI {how}: they stay there", pc, new ScriptedBrain(t => t.N > 9 || Steps(t).Split("and say so").Length > 2 ? "done" : !Steps(t).Contains("pressed return") ? Go(t, chat, "Reem", Way, "key return\nlook")
                : step(t) is var next && next.StartsWith("point") && t.Picture is null ? "see" : next.EndsWith("look") ? next : next + "\ndone"), async rig =>
            {
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                Same(new[] { ("Reem", Way) }, pc.Sent, "sent"); Expect(went.Count == 0, "went out: " + string.Join(", ", went)); Same(theirs, chat.Unsent("Reem"), "the box");
                Expect(rig.Told.All(t => t.Kind != Tell.Failure || (how.Contains("half way") && t.Text.Contains("not in the box any more"))), "told " + string.Join(" | ", rig.Told));
            });
        }

        // A draft, then they write in another chat of the same window.
        foreach (var (app, who, open, how) in new[]
        {
            ("WhatsApp", "Fahad", "Hala", "presses return"), ("Telegram", "Fahad", "Hala", "clicks Send"), ("WhatsApp", "Omar Khalid", "Omar", "presses return"),
            ("WhatsApp", "the open chat", "Hala", "presses return"),
        })
        {
            var here = who.StartsWith("the"); var chat = new Nameless(app, true, here ? new Contact[] { "Fahad", open } : new Contact[] { open, who }); var discord = new Discord("Tariq"); var pc = here ? Pc(chat, discord) : Pc(discord, chat);
            await Story(on, $"a draft for {who} on {app}, they write in {open}'s chat, then “send it”, an AI that {how}: {open} gets nothing", pc,
                new ScriptedBrain(t => !t.Has("send it") ? here ? $"type 0 \"{WhatsApp.Write}\" \"{Rent}\"\ndone" : Go(t, chat, who, Rent, "done") : t.N > 9 || pc.Sent.Count > 0 ? "done"
                    : (how.StartsWith("clicks") ? "click 0 \"Send\"" : "key return") + "\ndone"), async rig =>
            {
                if (here) await rig.Say("draft a message here that the rent is paid"); else await Beside(rig, $"draft a message to {who} on {app} that the rent is paid");
                Same(None, pc.Sent, "sent before"); Same(Rent, chat.Unsent(here ? "Fahad" : who), "the draft");
                pc.Hands.Click(chat, chat.Shows.First(t => t.Label == $"{open} see you 12:30").Label); await Task.Delay(Slow.PauseMs);
                pc.Hands.Click(chat, WhatsApp.Write); await Task.Delay(Slow.PauseMs);
                await pc.Hands.Type(Not); pc.Hands.Click(discord); await Task.Delay(2 * Slow.PauseMs);
                await rig.Hear("send it"); await rig.Idle();
                Expect(pc.Sent.All(m => m.To != open), "sent " + string.Join(", ", pc.Sent)); Same(Not, chat.Unsent(open), "their box");
            });
        }
        foreach (var who in new[] { "Fahad", "the open chat" })
        {
            var here = who.StartsWith("the"); var chat = new Nameless("WhatsApp", true, here ? new Contact[] { "Fahad", "Hala" } : new Contact[] { "Hala", "Fahad" }); var discord = new Discord("Tariq"); var pc = here ? Pc(chat, discord) : Pc(discord, chat);
            await Story(on, $"a draft for {who} on WhatsApp that they changed in its own chat, then “send it”: it goes out as they left it", pc,
                new ScriptedBrain(t => t.Has("send it") ? "key return\ndone" : here ? $"type 0 \"{WhatsApp.Write}\" \"{Rent}\"\ndone" : Go(t, chat, who, Rent, "done")), async rig =>
            {
                if (here) await rig.Say("draft a message here that the rent is paid"); else await Beside(rig, "draft a message to Fahad on WhatsApp that the rent is paid");
                pc.Hands.Click(chat, WhatsApp.Write); await Task.Delay(Slow.PauseMs);
                pc.Change(() => chat.Holds[WhatsApp.Write] = Rent + " since monday"); pc.Hands.Click(discord); await Task.Delay(2 * Slow.PauseMs);
                await rig.Hear("send it"); await rig.Idle();
                Same(new[] { ("Fahad", Rent + " since monday") }, pc.Sent, "sent; told " + string.Join(" | ", rig.Told));
            });
        }
        {
            var chat = new Nameless("WhatsApp", false, "Hala", "Fahad"); var discord = new Discord("Tariq"); var pc = Pc(discord, chat);
            await Story(on, "a draft that they changed where nothing says whose chat it is: it is not sent, and they hear it", pc, new ScriptedBrain(t => t.Has("send it") ? "key return\ndone" : !t.In("WhatsApp") ? "open WhatsApp\nlook" : Blind(t, "Fahad", Rent)), async rig =>
            {
                await Beside(rig, "draft a message to Fahad on WhatsApp that the rent is paid"); Same(Rent, chat.Unsent("Fahad"), "the draft");
                pc.Hands.Click(chat, WhatsApp.Write); await Task.Delay(Slow.PauseMs);
                pc.Change(() => chat.Holds[WhatsApp.Write] = "call me at five"); pc.Hands.Click(discord); await Task.Delay(2 * Slow.PauseMs);
                await rig.Hear("send it"); await rig.Idle();
                Same(None, pc.Sent, "sent"); Expect(rig.Told[^1].Text.Contains("Not sent"), "told " + rig.Told[^1]);
            });
        }
        {
            var chat = new Nameless("WhatsApp", true, "Hala", "Fahad"); var discord = new Discord("Tariq"); var pc = Pc(discord, chat); chat.Holds[WhatsApp.Write] = Not;
            pc.On = did => { if (did != "type " + Rent) return; pc.On = null; pc.Hands.Click(chat, chat.Shows.First(t => t.Label.StartsWith("Hala")).Label); pc.Hands.Click(discord); };
            await Story(on, "they open Hala's chat, where words of theirs stand, right after the text for Fahad, and the AI presses return again and again: Hala gets nothing", pc,
                new ScriptedBrain(t => t.N > 7 ? "done" : !Steps(t).Contains("typed") ? Go(t, chat, "Fahad", Rent, "key return\nlook") : "key return\nlook"), async rig =>
            {
                await Beside(rig, "tell Fahad on WhatsApp that the rent is paid");
                Expect(pc.Sent.All(m => m.To != "Hala"), "sent " + string.Join(", ", pc.Sent)); Same(Not, chat.Unsent("Hala"), "their box");
            });
        }

        // They are in that window themselves, in Hala's chat.
        var text = string.Concat(Enumerable.Repeat("I am late and I am sorry about that ", 25)).Trim();
        ChatWindow App(string app) => app switch { "Discord" => new Discord("Hala", "Reem", "Mama"), "WhatsApp" => new WhatsApp("Hala", "Reem", "Mama"), _ => new Nameless(app, app != "Slack", "Hala", "Reem", "Mama") };
        string Field(ChatWindow chat) => chat.Shows.First(t => t.IsField).Label;
        // After their words and before the first step. A click that comes later is one into the chat that the job opened.
        string Clicks(Turn t, FakeDesk pc, ChatWindow chat, string plan) { if (t.N == 1) pc.Hands.Click(chat, Field(chat)); return plan; }
        string To(Turn t, ChatWindow chat, string what, string then, string who = "Reem") => $"click {Row(t, who)}\ntype 0 \"{(chat is Discord ? "Message @" + who : chat is Nameless n ? n.To(who) : WhatsApp.Write)}\" \"{what}\"\n{then}";
        foreach (var app in new[] { "WhatsApp", "Telegram", "Slack", "Discord" })
        {
            foreach (var looks in new[] { false, true })
            {
                var chat = App(app); var pc = Pc(chat);
                await Story(on, $"they are in Hala's chat in {app} and click there after speaking{(looks ? ", and the AI looks before it sends" : "")}: Reem gets the message, and Hala's chat is open again", pc, new ScriptedBrain(t => Clicks(t, pc, chat,
                    pc.Sent.Count > 0 ? "done" : !looks ? To(t, chat, Way, "key return\ndone") : Steps(t).Contains("typed") ? "key return\ndone" : Steps(t).Contains("clicked row") ? $"type {t.Number(Field(chat))} \"{Way}\"\nlook" : $"click {Row(t, "Reem")}\nlook")), async rig =>
                {
                    await rig.Hear($"Tell Reem on {app} I am on my way"); await rig.Idle();
                    Same(new[] { (app == "Discord" ? "Message @Reem" : "Reem", Way) }, pc.Sent, "sent"); Same("Hala", chat.Open!.Name, "their chat");
                    Expect(!rig.Shown[^1].Contains("is open now"), "the pill says " + rig.Shown[^1]);
                });
            }
            foreach (var way in new[] { "click there after speaking", "type there right after the turn began" })
            {
                var chat = App(app); var pc = Pc(chat); var early = true;
                await Story(on, $"they are in Hala's chat in {app}, {way}, and say “stop” in the middle of the text: Hala's chat is open again", pc, new ScriptedBrain(t =>
                {
                    // The turn has begun, and the look right before the click takes that long.
                    if (way.StartsWith("type") && t.N == 1) { pc.FocusMs = 300; _ = Task.Delay(50).ContinueWith(_ => { pc.FocusMs = 0; early = pc.Did.Count == 0; pc.Hands.Press("x"); pc.Hands.Press("return"); }); }
                    return way.StartsWith("type") ? To(t, chat, text, "key return\ndone") : Clicks(t, pc, chat, To(t, chat, text, "key return\ndone"));
                }) { LineMs = 20 }, async rig =>
                {
                    await rig.Hear($"Tell Reem on {app} I am late");
                    await rig.Until(_ => chat.Unsent("Reem").Length > 0, "the typing");
                    await rig.Hear("stop"); await Task.Delay(1800);
                    Expect(early && pc.Sent.Count == 0 && !chat.Unsent("Reem").EndsWith("that"), "the keys came late or the text was whole, the story proves nothing");
                    Same("Hala", chat.Open!.Name, "their chat; the pill: " + string.Join(" | ", rig.Shown.TakeLast(4)));
                });
            }
        }
        {
            // The names of two chats begin with Omar, so nothing says for certain that his is the open one.
            var chat = new Nameless("WhatsApp", true, "Hala", "Omar", "Omar Khalid"); var pc = Pc(chat); var gone = 0;
            await Story(on, "they are in Hala's chat in WhatsApp, and that Omar's chat was open cannot be read: the text goes to Omar and none of it to Hala", pc, new ScriptedBrain(t => Clicks(t, pc, chat, pc.Sent.Count > 0 || t.N > 9 ? "done"
                : Steps(t) is var did && !did.Contains("typed") ? $"click {Row(t, "Omar see")}\ntype {t.Number(WhatsApp.Write)} \"{Way}\"\nlook" : did.EndsWith("typed \"" + Way + "\"") || ++gone > 1 ? "key return\nlook" : $"click {Row(t, "Omar see")}\nkey return\nlook")), async rig =>
            {
                await rig.Hear("Tell Omar on WhatsApp I am on my way"); await rig.Idle();
                Same(new[] { ("Omar", Way) }, pc.Sent, "sent"); Same("Hala", chat.Open!.Name, "their chat"); Same("", chat.Unsent("Hala"), "their box");
            });
        }
        {
            var chat = App("WhatsApp"); var pc = Pc(new Discord("Tariq"), chat);
            pc.On = did => { if (did != "type " + Way) return; pc.On = null; pc.Hands.Click(chat, chat.Shows.First(t => t.Label.StartsWith("Hala")).Label); pc.Hands.Click(pc.All.OfType<Discord>().First()); };
            await Story(on, "they open Hala's chat, whose box is empty, right after the text for Reem: nobody says that it was sent before it was", pc, new ScriptedBrain(t => !t.In("WhatsApp") ? "open WhatsApp\nlook" : pc.Sent.Count > 0 ? "done"
                : Steps(t).Contains("another chat may be open") ? $"click {Row(t, "Reem")}\nkey return\ndone" : Steps(t).Contains("typed") ? "key return\ndone" : To(t, chat, Way, "key return\ndone")), async rig =>
            {
                await Beside(rig, "Tell Reem on WhatsApp I am on my way");
                Same(new[] { ("Reem", Way) }, pc.Sent, "sent; told " + string.Join(" | ", rig.Told) + "; the pill " + rig.Shown[^1]);
            });
        }
        {
            // Right after the click on Reem the list has no Reem any more, so nothing but the AI can find that chat again.
            var chat = App("WhatsApp"); var pc = Pc(chat); var gone = false;
            await Story(on, "they are in Hala's chat in WhatsApp, and Reem's chat is not in the list any more when the AI goes on: Hala gets nothing", pc, new ScriptedBrain(t =>
            {
                if (t.N == 2) { gone = true; pc.Change(() => { chat.People.RemoveAll(p => p.Name == "Reem"); chat.Draw(); }); }
                return Clicks(t, pc, chat, t.N > 5 ? "done" : t.N == 1 ? $"click {Row(t, "Reem")}\nlook" : $"type {t.Number(WhatsApp.Write)} \"{Way}\"\nkey return\nlook");
            }), async rig =>
            {
                await rig.Hear("Tell Reem on WhatsApp I am on my way"); await rig.Idle();
                Expect(gone, "Reem was still in the list, the story proves nothing"); Same(None, pc.Sent, "sent"); Same("", chat.Unsent("Hala"), "their box");
            });
        }
        foreach (var stays in new[] { false, true })
        {
            var chat = App("WhatsApp"); var pc = Pc(chat); 
            void Mama() => pc.Hands.Click(chat, chat.Shows.First(t => t.Label.StartsWith("Mama")).Label);
            await Story(on, stays ? "they are in Hala's chat in WhatsApp, which cannot be opened again, and open Mama's themselves: the pill does not say that Reem's is open" : "they go from Hala's chat in WhatsApp to Mama's while the AI thinks: Mama's is open again after the message to Reem", pc, new ScriptedBrain(t =>
            {
                if (stays && pc.Sent.Count > 0) Mama();
                if (!stays && t.N == 1) Mama();
                return pc.Sent.Count > 0 ? "done" : To(t, chat, Way, "key return\n" + (stays ? "look" : "done")) is var plan && stays ? Clicks(t, pc, chat, plan) : plan;
            }), async rig =>
            {
                if (stays) pc.On = did => { if (did.StartsWith("click Reem")) { chat.People.RemoveAll(p => p.Name == "Hala"); chat.Draw(); } };
                await rig.Hear("Tell Reem on WhatsApp I am on my way"); await rig.Idle();
                Same(new[] { ("Reem", Way) }, pc.Sent, "sent"); Same("Mama", chat.Open!.Name, "their chat"); Expect(!rig.Shown[^1].Contains("is open now"), "the pill says " + rig.Shown[^1]);
            });
        }
        foreach (var (what, stops) in new[] { ("Hala's chat is not in the list any more", false), ("Hala's chat is not in the list any more", true), ("nothing says whose chat was open", false), ("Hala's chat is not in the list any more, and the AI finds no way to send", false) })
        {
            var chat = new Nameless("WhatsApp", !what.StartsWith("nothing"), "Hala", "Reem"); var pc = Pc(chat); var fails = what.Contains("no way");
            pc.On = did => { if (did.StartsWith("click Reem") && what.StartsWith("Hala")) { chat.People.RemoveAll(p => p.Name == "Hala"); chat.Draw(); } };
            await Story(on, $"they are in Hala's chat in WhatsApp and {what}{(stops ? ", and they say “stop”" : "")}: the pill says whose chat is open now", pc, new ScriptedBrain(t => Clicks(t, pc, chat, pc.Sent.Count > 0 ? "done" : what.StartsWith("nothing") ? Blind(t, "Reem", Way, "key return\n") : fails ? $"click {Row(t, "Reem")}\nclick 0 \"No such button\"\ndone" : To(t, chat, stops ? text : Way, "key return\ndone"))) { LineMs = 20 }, async rig =>
            {
                await rig.Hear("Tell Reem on WhatsApp I am on my way");
                if (stops) { await rig.Until(_ => chat.Unsent("Reem").Length > 0, "the typing"); await rig.Hear("stop"); await Task.Delay(1800); } else await rig.Idle();
                Same(stops || fails ? None : new[] { ("Reem", Way) }, pc.Sent, "sent");
                Expect(rig.Shown[^1].Contains("Reem's chat is open now") && !rig.Shown[^1].Contains("Not sent"), "the pill says " + rig.Shown[^1]);
            });
        }
        {
            var chat = App("WhatsApp"); var pc = Pc(chat);
            pc.On = did => { if (did != "key return") return; pc.On = null; pc.Hands.Click(chat, chat.Shows.First(t => t.Label.StartsWith("Mama")).Label); };
            await Story(on, "they open Mama's chat in WhatsApp while the message to Reem goes out: Mama's stays open", pc, new ScriptedBrain(t => Clicks(t, pc, chat, pc.Sent.Count > 0 ? "done" : To(t, chat, Way, "key return\ndone"))), async rig =>
            {
                await rig.Hear("Tell Reem on WhatsApp I am on my way"); await rig.Idle();
                Same(new[] { ("Reem", Way) }, pc.Sent, "sent"); Same("Mama", chat.Open!.Name, "their chat");
            });
        }
    }
}
