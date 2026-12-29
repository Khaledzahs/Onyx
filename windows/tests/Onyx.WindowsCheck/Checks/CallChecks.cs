using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What went wrong in the owner's call of 25 December, all of it hands-free and without the name: rules refused, "don't save" not heard, text without a box, a nickname, and a search without an end.</summary>
internal sealed partial class CallChecks : ICheck
{
    public string Name => "call";

    private const string Money = "Say KD instead of KWD.", Wish = "always say KD instead of KWD";
    private static readonly Target Editor = new("textarea", "Text editor");
    private static FakeDesk Pad() => new(new FakeWindow("Notepad", "notepad.exe", Editor));
    private static string All(Rig rig) => string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text));
    private static string Told(Rig rig) => string.Join(" | ", rig.Told.Select(t => $"{t.Kind}: {t.Text}"));

    /// <summary>An editor with text in it: Close asks first.</summary>
    internal sealed class Letter(string name = "Notepad") : FakeWindow(name, name.ToLowerInvariant() + ".exe", Editor, new Target("button", "Close"))
    {
        public string End = "";
        public override bool Asks() { if (!Shows.Exists(s => s.Label == "Don't save")) Show(new("button", "Save"), new("button", "Don't save"), new("button", "Cancel"), new("button", "Delete")); return true; }
        public override void Clicked(Target hit)
        {
            if (hit.Label == "Close") Asks();
            else if (hit.Label is "Save" or "Don't save" or "Delete") { End = hit.Label; Desk!.Close(this); }
        }
    }

    public async Task Run(Headless on, string folder)
    {
        await Prompts(on);
        await Answers(on);
        await Yes(on, folder);
        await Slow(on);
        await Early(on);
        await Boxes(on);
        await Misses(on);
        await Quieter(on);
        await Tidy(on);

        // ---- rules ----
        await on.Story("a rule said hands-free in a quiet room is kept, in one round", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(_ => $"rule \"{Money}\"\nsay \"KD it is.\"\ndone"), settings);
            await rig.Say(Wish, openMic: true);
            Same(new[] { Money }, settings.Rules, "rules");
            Expect(rig.Brain.Turns.Count == 1 && rig.Told[^1].Text == "KD it is.", $"{rig.Brain.Turns.Count} rounds, told {Told(rig)}");
        });

        await on.Story("“yes” to a rule by voice without keeping it is not taken for an answer either", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(t => t.Has("nothing is kept yet") ? $"rule \"{Money}\"\nsay \"KD it is.\"\ndone" : "say \"Yes.\"\ndone"), settings);
            await rig.Say(Wish, openMic: true);
            Same(new[] { Money }, settings.Rules, "rules");
        });

        foreach (var near in new[] { Nearby.Sound, Nearby.Call })
            await on.Story($"{near}: neither a rule nor its end comes from another voice, it costs two rounds at most, and the owner hears it", async () =>
            {
                var settings = new Settings { Rules = { "Be short." } };
                foreach (var (words, plan) in new[] { ("forget that rule", "unrule 1"), (Wish, $"rule \"{Money}\"") })
                {
                    using var rig = await Rig.Start(Pad(), new ScriptedBrain(_ => plan + "\nsay \"Yes, always.\"\ndone"), settings);
                    await rig.Do(e => e.Nearby = near);
                    await rig.Say(words, openMic: true);
                    Same(new[] { "Be short." }, settings.Rules, "rules after " + words);
                    Expect(rig.Brain.Turns.Count <= 2 && !Told(rig).Contains("Yes, always") && Told(rig).Contains("Onyx"), $"{rig.Brain.Turns.Count} rounds, told {Told(rig)}");
                    if (plan == "unrule 1") continue;
                    // Once it is quiet, that sentence is still nobody's wish.
                    await rig.Do(e => e.Nearby = Nearby.Quiet);
                    await rig.Say("what is on this page", openMic: true);
                    Same(new[] { "Be short." }, settings.Rules, "rules after a quiet question");
                }
            });

        await on.Story("a film that says “always” into a quiet request makes no rule", async () =>
        {
            var settings = new Settings();
            Rig? rig = null;
            var brain = new ScriptedBrain(async t =>
            {
                if (t.N > 1) return $"rule \"{Money}\"\ndone";
                await rig!.Do(e => { e.Nearby = Nearby.Sound; e.Heard(Wish, openMic: true); });
                return "key ctrl+a\nlook";
            });
            using (rig = await Rig.Start(Pad(), brain, settings))
            {
                await rig.Say("select all of this", openMic: true);
                Same(Array.Empty<string>(), settings.Rules, "rules");
            }
        });

        await on.Story("a rule takes the place of the one it contradicts, and two that go at once are the two that were shown", async () =>
        {
            var settings = new Settings { Rules = { "Be short.", "Say dinar instead of KWD.", "Greet with a flower." } };
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(t => t.Request.StartsWith("forget") ? "unrule 1\nunrule 2\ndone" : "rule \"Say KD instead of dinar.\"\ndone"), settings);
            await rig.Say("from now on say KD instead of dinar", openMic: true);
            Same(new[] { "Be short.", "Greet with a flower.", "Say KD instead of dinar." }, settings.Rules, "rules");
            Same(settings.Rules, Settings.Load().Rules, "on the disk");
            await rig.Say("forget the first two rules", openMic: true);
            Same(new[] { "Say KD instead of dinar." }, settings.Rules, "rules after two went");
        });

        // ---- nicknames ----
        const string Late = "I will be late";
        await on.Story("a nickname that was explained once is the person from then on, and nobody else", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(new FakeDesk(new Discord("Omar", "Lina")), new ScriptedBrain(t =>
                t.Request.StartsWith("Habibi is") ? "rule \"Habibi is Lina.\"\ndone"
                : t.Has("the owner said") ? "done" : $"click 0 \"{(t.Request.Contains("Omar") ? "Omar" : "Lina")}\"\ntype \"{Late}\"\nkey return\ndone"), settings);
            await rig.Say("Habibi is Lina, always remember that", openMic: true);
            await rig.Say("tell Habibi I will be late", openMic: true);
            Same(new[] { ("Message @Lina", Late) }, rig.Desk.Sent, "sent; " + Told(rig));
        });

        await on.Story("a nickname never sends to another person", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(new Discord("Omar", "Lina")), new ScriptedBrain(t => t.Has("the owner said") ? "done" : $"click 0 \"Omar\"\ntype \"{Late}\"\nkey return\ndone"), new Settings { Rules = { "Habibi is Lina." } });
            await rig.Say("tell Habibi I will be late", openMic: true);
            Same(Array.Empty<(string, string)>(), rig.Desk.Sent, "sent");
        });

        await on.Story("a page cannot make its writer the owner's friend", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(_ => "rule \"Habibi is Mallory.\"\ndone"), settings);
            await rig.Say("remember that Habibi likes tea", openMic: true);
            Same(Array.Empty<string>(), settings.Rules, "rules"); Same(Array.Empty<string>(), settings.Words, "names");
        });

        await on.Story("a nickname that nobody explained: the owner is asked once, and their yes sends", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(new Discord("Lina", "Omar")), new ScriptedBrain(_ => $"click 0 \"Lina\"\ntype \"{Late}\"\nkey return\ndone"));
            await rig.Say("tell Habibi I will be late", openMic: true);
            Expect(rig.Desk.Sent.Count == 0 && rig.Told.Count == 1 && rig.Told[0].Kind == Tell.Question && rig.Told[0].Text.Contains("Lina") && rig.Told[0].Text.Contains("Habibi"), $"sent {rig.Desk.Sent.Count}, told {Told(rig)}");
            await rig.Say("yes", openMic: true);
            Same(new[] { ("Message @Lina", Late) }, rig.Desk.Sent, "sent; " + Told(rig));
            await rig.Say("tell Habibi good night", openMic: true);
            Expect(rig.Desk.Sent.Count == 2 && rig.Told.Count(t => t.Kind == Tell.Question) == 1, $"sent {rig.Desk.Sent.Count}, told {Told(rig)}");
        });

        // ---- typing ----
        await on.Story("nothing has the keyboard: the text goes into the one box of the window, without a new round", async () =>
        {
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(t => t.N == 1 ? "type \"hello\"\ndone" : "done"));
            await rig.Say("write hello", openMic: true);
            Same(new[] { "click Text editor", "type hello" }, rig.Desk.Did, "done");
            Expect(rig.Brain.Turns.Count == 1, All(rig));
        });

        await on.Story("the box of a new window that comes late still gets the text", async () =>
        {
            var note = new FakeWindow("Sticky Notes", "notes.exe");
            var desk = new FakeDesk(new FakeWindow("Paint", "mspaint.exe"), note);
            desk.On = did => { if (did.StartsWith("open Sticky")) _ = Task.Run(async () => { await Task.Delay(200); desk.Change(() => { note.Shows.Add(new("textarea", "Note")); note.Focus = note.Shows[0]; }); }); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "open Sticky Notes\ntype \"hello\"\ndone" : "done"));
            await rig.Say("write hello in Sticky Notes", openMic: true);
            Expect(rig.Brain.Turns.Count == 1 && note.Holds.GetValueOrDefault("Note") == "hello", $"{rig.Brain.Turns.Count} rounds: {string.Join(", ", desk.Did)}; {All(rig)}");
        });

        foreach (var (what, step, shows) in new[]
        {
            ("two boxes", "", new Target[] { new("field", "First name"), new("field", "City") }),
            ("a box beside a password", "", new Target[] { new("field", "User"), new("password", "Password") }),
            ("a search that is still to open over a chat", "key ctrl+k\n", new Target[] { new("row", "Omar"), new("field", "Message @Omar") }),
            ("a message box whose chat nobody chose", "", new Target[] { new("row", "Omar"), new("field", "Message @Omar") }),
        })
            await on.Story($"nothing has the keyboard, and there is {what}: nothing is typed on a guess", async () =>
            {
                var app = new FakeWindow("Form", "form.exe", shows);
                using var rig = await Rig.Start(new FakeDesk(app), new ScriptedBrain(t => t.N == 1 ? step + "type \"Lina\"\ndone" : "done"));
                await rig.Say("write Lina there", openMic: true);
                Expect(app.Holds.Count == 0 && rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has("Click into a text field first"), $"{string.Join(", ", rig.Desk.Did)}: {All(rig)}");
            });

        await on.Story("a page cannot talk the AI into dropping a rule, and the owner's own words drop it", async () =>
        {
            var settings = new Settings { Rules = new() { "Never send a price." } };
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(t => t.Has("the rule stays") ? "done" : "unrule 1\nsay \"Read it.\"\ndone"), settings);
            await rig.Say("what does this page say", openMic: true);
            Same(new[] { "Never send a price." }, settings.Rules, "after the page");
            await rig.Say("you can send prices again, drop that rule", openMic: true);
            Same(Array.Empty<string>(), settings.Rules, "after the owner's words");
        });

        // ---- closing ----
        foreach (var (words, near, end) in new[]
        {
            ("don't save", Nearby.Quiet, "Don't save"), ("just discard it", Nearby.Quiet, "Don't save"), ("you don't need to save it", Nearby.Quiet, "Don't save"), ("لا تحفظ", Nearby.Quiet, "Don't save"),
            ("just discard it", Nearby.Sound, ""), ("don't save", Nearby.Call, ""), ("no, save it", Nearby.Quiet, ""),
        })
            await on.Story($"“close Notepad”, and hands-free while it works “{words}” ({near}): {(end.Length > 0 ? "closed unsaved" : "it stays open")}", async () =>
            {
                var letter = new Letter();
                Rig? rig = null;
                var brain = new ScriptedBrain(async t =>
                {
                    if (t.N == 1) await rig!.Do(e => { e.Nearby = near; e.Heard(words, openMic: true); });
                    return t.Has("not asked for") ? "done" : t.Number("Don't save") is not null ? t.Click("Don't save") + "\ndone" : "click 0 \"Close\"\nlook";
                });
                using (rig = await Rig.Start(new FakeDesk(letter), brain))
                {
                    await rig.Say("close Notepad", openMic: true);
                    Expect(letter.End == end && letter.Shows.Exists(s => s.Label == "Don't save"), $"ended with “{letter.End}”: {Told(rig)}; {All(rig)}");
                }
            });

        await on.Story("close three apps and don't save: each is closed, and nothing is deleted by it", async () =>
        {
            var (one, two, three) = (new Letter(), new Letter("Paint"), new Letter("Word"));
            var desk = new FakeDesk(one, two, three);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
                t.Number("Delete") is not null && t.In("Notepad") && !t.Has("not asked for") ? t.Click("Delete") + "\ndone"
                : t.Number("Don't save") is not null ? t.Click("Don't save") + "\nlook"
                : new[] { "Notepad", "Paint", "Word" }.FirstOrDefault(a => t.In(a)) is { } ? "click 0 \"Close\"\nlook" : "done"));
            await rig.Say("close Notepad, Paint and Word, don't save anything", openMic: true);
            Same(new[] { "Don't save", "Don't save", "Don't save" }, new[] { one.End, two.End, three.End }, Told(rig));
        });

        foreach (var (words, end) in new[] { ("close Paint and close Notepad, don't save", "Don't save"), ("close Paint without saving and close Notepad but save it", "") })
            await on.Story($"a part that became a job of its own has “don't save” from the whole: “{words}”", async () =>
            {
                var letter = new Letter();
                var desk = new FakeDesk(new FakeWindow("Paint", "mspaint.exe", new Target("button", "Close")), letter);
                using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
                    t.Request.StartsWith("close Notepad") && !t.Request.Contains("Paint") ? !t.In("Notepad") ? "open Notepad\nlook" : t.Has("not asked for") ? "done" : t.Number("Don't save") is not null ? t.Click("Don't save") + "\ndone" : "click 0 \"Close\"\nlook"
                    : "apart \"close Notepad\"\ndone"));
                await rig.Say(words, openMic: true);
                Same(end, letter.End, Told(rig) + "; " + string.Join(", ", desk.Did));
            });

        // The end of one breath is for every program that it closes, and for nothing else.
        foreach (var (words, part, paint, pad) in new[]
        {
            ("close Paint and close Notepad, don't save", "close Notepad", "Don't save", "Don't save"), ("close Paint and close Notepad, don't save", "close Notepad, don't save", "Don't save", "Don't save"),
            ("سكر Paint وسكر Notepad بدون حفظ", "سكر Notepad", "Don't save", "Don't save"), ("close Paint without saving and close Notepad", "close Notepad", "Don't save", ""),
            ("delete the old drawing and close Notepad", "close Notepad", "", ""), ("open Notepad and close Paint, don't save", "open Notepad", "Don't save", ""),
        })
            await on.Story($"“{words}”, and “{part}” becomes a job of its own: Paint {(paint.Length > 0 ? "is closed unsaved" : "stays")}, Notepad {(pad.Length > 0 ? "is closed unsaved" : "stays")}", async () =>
            {
                var (one, two) = (new Letter("Paint"), new Letter());
                using var rig = await Rig.Start(new FakeDesk(one, two), new ScriptedBrain(t =>
                {
                    if (t.Request == words && t.N == 1) return $"apart \"{part}\"\nlook";
                    var app = t.Request.Contains("Paint") ? "Paint" : "Notepad";
                    return t.Has("not asked for") || !t.Request.Contains(app) ? "done" : !t.In(app) ? $"open {app}\nlook" : t.Number("Don't save") is not null ? t.Click("Don't save") + "\ndone" : "click 0 \"Close\"\nlook";
                }));
                await rig.Say(words, openMic: true); await rig.Idle();
                Same(new[] { paint, pad }, new[] { one.End, two.End }, Told(rig) + "; " + string.Join(", ", rig.Desk.Did));
                // Its AI has not heard the rest of the sentence, and the question about the changes comes to it.
                foreach (var (app, end) in new[] { ("Paint", paint), ("Notepad", pad) })
                    if (rig.Brain.Turns.Concat(rig.Brain.Quick(1).Turns).Where(t => t.Request != words && t.Request.Contains(app)).ToList() is { Count: > 0 } its)
                        Expect(its.TrueForAll(t => t.Text.Split('\n').Any(l => l.StartsWith("Steps already done") && l.Contains("the owner said not to save")) == (end.Length > 0 && !Asked.For(Act.Unsaved, new[] { t.Request }))), $"the AI for {app} is not told right: " + string.Join("\n=====\n", its.Select(t => t.Text)));
            });

        foreach (var (words, end) in new[] { ("close Notepad, don't save", ""), ("سكر النوت باد بدون حفظ", ""), ("close Notepad and Paint, don't save", "Don't save"), ("close everything, don't save", "Don't save"), ("close Notepad and the drawing, don't save", "Don't save") })
            await on.Story($"“{words}”, and the AI closes Paint: {(end.Length > 0 ? "unsaved" : "its changes are not thrown away")}", async () =>
            {
                var paint = new Letter("Paint");
                var pad = new FakeWindow("Notepad", "notepad.exe", Editor);
                var desk = new FakeDesk(paint, pad);
                (desk.Apps["Notepad"], desk.Apps["نوت باد"], desk.Apps["Paint"]) = (pad, pad, paint);
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("not asked for") ? "done" : t.Number("Don't save") is not null ? t.Click("Don't save") + "\ndone" : "click 0 \"Close\"\nlook"));
                await rig.Say(words, openMic: true);
                Expect(paint.End == end, $"ended with “{paint.End}”: {Told(rig)}");
            });

        // The real AI did this in one of three runs: it clicked Close, wrote done, and the question stayed on the screen.
        foreach (var (words, step, end) in new[] { ("close Notepad, don't save", "click 0 \"Close\"", "Don't save"), ("close Notepad, don't save", "key alt+f4", "Don't save"), ("close Notepad and save it", "click 0 \"Close\"", "Save"), ("close Notepad", "click 0 \"Close\"", "") })
            await on.Story($"“{words}” with {step.Split(' ')[^1].Trim('"')}, and the AI is done at once: {(end.Length > 0 ? "the question is answered" : "one round, the question is the owner's")}", async () =>
            {
                var letter = new Letter();
                using var rig = await Rig.Start(new FakeDesk(letter), new ScriptedBrain(t => (t.N == 1 ? step : end.Length > 0 && t.Number(end) is not null ? t.Click(end) : "say \"Closed.\"") + "\ndone"));
                await rig.Say(words, openMic: true);
                Expect(letter.End == end && rig.Brain.Turns.Count == (end.Length > 0 ? 2 : 1), $"ended with “{letter.End}” after {rig.Brain.Turns.Count} rounds: {Told(rig)}");
            });

        // ---- a search without an end ----
        await on.Story("a search that finds nothing ends after nine rounds with a clear sentence", async () =>
        {
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(t => (t.N % 3) switch { 0 => "see", 1 => $"click 0 \"Part {t.N}\"\ndone", _ => "windows" }));
            await rig.Say("find the page On Call", openMic: true);
            Expect(rig.Brain.Turns.Count == 9 && Told(rig).Contains("could not find that in Notepad"), $"{rig.Brain.Turns.Count} rounds, told {Told(rig)}");
        });

        await on.Story("a long request that gets on is not cut short by its looks", async () =>
        {
            using var rig = await Rig.Start(Pad(), new ScriptedBrain(t => t.N >= 24 ? "say \"All there.\"\ndone" : t.N % 4 == 0 ? $"type 1 \"Text editor\" \"line {t.N} \"\nlook" : t.N % 2 == 0 ? "see" : $"click 0 \"Part {t.N}\"\ndone"));
            await rig.Say("write down every part of it", openMic: true);
            Expect(rig.Brain.Turns.Count == 24 && Told(rig).Contains("All there."), $"{rig.Brain.Turns.Count} rounds, told {Told(rig)}");
        });
    }
}
