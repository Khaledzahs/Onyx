using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Several requests at the same time, each with its own words, window, recipient and text.</summary>
internal sealed partial class JobsChecks : ICheck
{
    public string Name => "jobs";

    public async Task Run(Headless on, string folder)
    {
        await Two(on);
        await Broken(on);
        await Own(on);
        await Mixes(on);
    }

    private static Wish Friend(string words, string text, string to) => new(Kind.Discord, words, text, to);

    /// <summary>One story with the scripted AI of the mixes. When it fails it tells what was done and said.</summary>
    private static Task Tale(Headless on, string name, Wish[] wishes, Func<Rig, FakeWindow, Task> tale, Func<Turn, string?>? plan = null) => on.Story(name, async () =>
    {
        var word = new FakeWindow("Word", "winword.exe", new Target("textarea", "Page 1 content"));
        word.Focus = word.Shows[0];
        var desk = new FakeDesk(new Discord(Friends.Prepend("Sara").Select(f => (Contact)f).ToArray()), word) { Web = Pages.Open };
        var brain = new ScriptedBrain(async t => { await Task.Delay(150); return plan?.Invoke(t) ?? Think(t, wishes.ToList()); });
        using var rig = await Rig.Start(desk, brain, limits: MultiChecks.Slow);
        try { await tale(rig, word); }
        catch (Exception e)
        {
            throw new Unexpected($"{e.Message}\n  did: {string.Join(" | ", desk.Acts.Select(a => $"#{a.Job} {a.What.ReplaceLineEndings("/")} [{a.Window.Name}]"))}\n  told: {string.Join(" | ", rig.Told)}\n  pill: {string.Join(" | ", rig.Shown.TakeLast(12).Select(s => s.ReplaceLineEndings("/")))}\n  asked: {string.Join(" | ", Turns(rig).Select(t => t.Request))}");
        }
    });

    private static List<Turn> Turns(Rig rig) => Enumerable.Range(0, Pool.Quick).SelectMany(n => rig.Brain.Quick(n).Turns).ToList();
    private static void Went(Rig rig, params (string, string)[] sent) => Same(sent, rig.Desk.Sent, "sent");

    /// <summary>"Do A, and while you're doing that do B", with the talk key and without, in both languages.</summary>
    private static async Task Two(Headless on)
    {
        Wish milk = new(Kind.Letter, "put buy milk into my Word document", "buy milk"), maiz = Friend("tell Maiz I'm late", "I'm late", "Maiz"), omar = Friend("text Omar that we won", "we won", "Omar");
        Wish arMilk = new(Kind.Letter, "اكتب اشتر حليب في وورد", "اشتر حليب"), arMaiz = Friend("قول لمايز اني متأخر", "اني متأخر", "Maiz");
        foreach (var open in new[] { false, true })
            foreach (var (words, a, b) in new[]
            {
                ($"{milk.Words}, and while you're doing that {maiz.Words}", milk, maiz), ($"{milk.Words}. While you do that, {maiz.Words}", milk, maiz),
                ($"{arMilk.Words} وانت تسوي هذا {arMaiz.Words}", arMilk, arMaiz),
            })
                await Tale(on, $"“{words}”{(open ? " without the name" : "")}: two jobs, and each does only its own", new[] { a, b }, async (rig, word) =>
                {
                    await rig.Hear(words, open); await rig.Idle();
                    Went(rig, ("Message @Maiz", b.Mark));
                    Expect(word.Typed.Trim() == a.Mark + ".", $"Word holds “{word.Typed}”");
                    Expect(!rig.Asked, "it asked");
                    // It opens Word and types in the turn that parts them, so the first job has no other turn. What it holds from then on stands in the turns of the second.
                    var first = Turns(rig).Where(t => t.Request == b.Words).SelectMany(t => Job.Matches(t.Text)).Select(m => m.Groups[3].Value.TrimEnd('.')).ToList();
                    Expect(first.Count > 0 && first.TrueForAll(w => w == a.Words) && Turns(rig).Skip(1).All(t => t.Request == b.Words || t.Request.TrimEnd('.') == a.Words), "a job has more or less than its own words: " + string.Join(" | ", first));
                });

        await Tale(on, "“while you're doing that, tell Omar ...” during a job for Maiz: each gets their own text", new[] { maiz, omar }, async (rig, _) =>
        {
            await rig.Hear(maiz.Words); await rig.Hear("while you're doing that, " + omar.Words); await rig.Idle();
            Same(new[] { ("Message @Maiz", maiz.Mark), ("Message @Omar", omar.Mark) }.Order(), rig.Desk.Sent.Order(), "sent");
        });
    }

    /// <summary>A sentence that breaks off.</summary>
    private static async Task Broken(Headless on)
    {
        const string Tail = "and while you're doing that I want you to";
        Wish milk = new(Kind.Letter, "put buy milk into my Word document", "buy milk"), maiz = Friend("tell Maiz I'm late", "I'm late", "Maiz");
        foreach (var open in new[] { false, true })
        {
            await Tale(on, $"“{Tail}” during a job{(open ? ", without the name" : "")}: it waits, and the next words are its rest", new[] { milk, maiz }, async (rig, word) =>
            {
                await rig.Hear(milk.Words, open); await rig.Hear(Tail, open); await Task.Delay(500); await rig.Hear(maiz.Words, open); await rig.Idle();
                Went(rig, ("Message @Maiz", maiz.Mark));
                Expect(word.Typed.Trim() == "buy milk.", $"Word holds “{word.Typed}”");
                Expect(!rig.Asked, "it asked");
                Expect(!Turns(rig).Any(t => t.Request == Tail || t.Text.Contains($"\"{Tail}\"")), "an AI got half a sentence");
            });
            await Tale(on, $"“{milk.Words}, {Tail}” and nothing more{(open ? ", without the name" : "")}: the first is done, and the pill says that the rest is missing", new[] { milk }, async (rig, word) =>
            {
                await rig.Hear($"{milk.Words}, {Tail}", open);
                await rig.Until(e => e.Running, "the request to begin"); await rig.Idle();
                Expect(word.Typed.Trim() == "buy milk.", $"Word holds “{word.Typed}”");
                Expect(rig.Shown.Any(s => s.Contains("did not hear the rest")), "nobody said that the rest is missing");
                Expect(!rig.Asked, "it asked");
            });
        }
        await Tale(on, $"“{Tail}”, then “never mind”: nothing comes of it, and the job goes on", new[] { milk }, async (rig, word) =>
        {
            await rig.Hear(milk.Words); await rig.Hear(Tail); await rig.Hear("never mind"); await rig.Idle();
            await Task.Delay(MultiChecks.Slow.RestOfMs + 200);
            Expect(word.Typed.Trim() == "buy milk.", $"Word holds “{word.Typed}”");
            Expect(!rig.Shown.Any(s => s.Contains("did not hear the rest")), "it still waited");
        });
        await Tale(on, $"“{Tail}”, then “stop”: all stops, and the words are gone", new[] { milk, maiz }, async (rig, word) =>
        {
            await rig.Hear(milk.Words); await rig.Hear(Tail); await rig.Hear("stop"); await rig.Idle();
            await rig.Hear(maiz.Words); await rig.Idle();
            Went(rig, ("Message @Maiz", maiz.Mark));
            Expect(word.Typed == "" && Turns(rig).All(t => !t.Text.Contains(Tail)), "the words came back");
        });
        await Tale(on, "“tell Maiz that”, then “I'm late”: one message", new[] { Friend("tell Maiz that I'm late", "I'm late", "Maiz") }, async (rig, _) =>
        {
            await rig.Hear("tell Maiz that"); await rig.Hear("I'm late"); await rig.Idle();
            Went(rig, ("Message @Maiz", "I'm late"));
            Expect(!Turns(rig).Any(t => t.Request == "tell Maiz that"), "an AI got half a sentence");
        });

        // ---- what is no broken sentence, and what may not be made of one ----
        foreach (var yes in new[] { "okay", "ok", "okay please" })
            await Tale(on, $"“{yes}” after a message that was left unsent: it is sent at once, and nobody waits for a rest", Array.Empty<Wish>(), async (rig, _) =>
            {
                await rig.Hear("write I'm late in Maiz's chat"); await rig.Idle();
                Went(rig);
                await rig.Hear(yes); await Task.Delay(20); await rig.Idle();
                Went(rig, ("Message @Maiz", "I'm late"));
                Expect(!rig.Shown.Any(s => s.Contains("did not hear") || s.EndsWith("…")), "the answer was held");
            }, t => t.Has("Do it now?") ? "key return\ndone" : t.Has("not asked for") ? "done" : $"{t.Click("Maiz")}\ntype 0 \"Message @Maiz\" \"I'm late\"\nkey return\ndone");
        await Tale(on, "“so”, “oh”, “then”, “okay so” and “ok then” in the room: the pill does not say that a rest is missing", Array.Empty<Wish>(), async (rig, _) =>
        {
            foreach (var word in new[] { "so", "oh", "then", "okay so", "ok then" }) { await rig.Hear(word, true); await Task.Delay(MultiChecks.Slow.RestOfMs + 100); await rig.Idle(); }
            Expect(!rig.Shown.Any(s => s.Contains("did not hear the rest")), string.Join(" | ", rig.Shown));
        }, _ => "done");
        foreach (var open in new[] { "tell Dina that", "قول لدينا ان" })
            await Tale(on, $"“{open}”, then “open Word”: Word opens, Dina gets nothing, and the owner hears that the message is not finished", Array.Empty<Wish>(), async (rig, _) =>
            {
                await rig.Hear(open); await rig.Hear("open Word"); await rig.Idle();
                Went(rig);
                Expect(rig.Desk.Now.Name == "Word" && Turns(rig).Count == 0, $"{rig.Desk.Now.Name} is in front after {Turns(rig).Count} turns");
                Expect(rig.Told.Any(t => t.Text.Contains(open)), "told: " + string.Join(" | ", rig.Told));
            });
        await Tale(on, $"“{Tail}”, then “open Word”: it opens at once, without the AI", Array.Empty<Wish>(), async (rig, _) =>
        {
            await rig.Hear(Tail); await rig.Hear("open Word"); await rig.Idle();
            Expect(rig.Desk.Now.Name == "Word" && Turns(rig).Count == 0, $"{rig.Desk.Now.Name} is in front after {Turns(rig).Count} turns");
        });
        await on.Story("“search for” with YouTube in front, and no rest: nothing is searched, and the owner hears it", async () =>
        {
            foreach (var words in new[] { "search for", "look for" })
            {
                using var rig = await Rig.Start(new FakeDesk(new YouTube("lofi")) { Web = Pages.Open }, new ScriptedBrain(_ => "done"), limits: MultiChecks.Slow);
                await rig.Hear(words); await Task.Delay(MultiChecks.Slow.RestOfMs + 200); await rig.Idle();
                Expect(rig.Desk.Did.Count == 0 && rig.Brain.Turns.Count == 0 && rig.Told.Any(t => t.Text.Contains("did not hear the rest")), $"“{words}”: {string.Join(", ", rig.Desk.Did)}; {rig.Brain.Turns.Count} turns; {string.Join(" | ", rig.Told)}");
            }
        });
        await Tale(on, "“who is on duty and”: the question is answered after a short pause, and nothing is missing", Array.Empty<Wish>(), async (rig, _) =>
        {
            await rig.Hear("who is on duty and"); await Task.Delay(MultiChecks.Slow.RestOfMs - 300);
            Expect(Turns(rig) is [{ Request: "who is on duty" }], "asked: " + string.Join(" | ", Turns(rig).Select(t => t.Request)));
            await rig.Idle(); await Task.Delay(400);
            Expect(!rig.Shown.Any(s => s.Contains("did not hear the rest")), "something is said to be missing");
        }, _ => "say \"Sara.\"\ndone");
    }

    /// <summary>What one job may, fails at or stops for is nothing to the others.</summary>
    private static async Task Own(Headless on)
    {
        Wish milk = new(Kind.Letter, "put buy milk into my Word document", "buy milk"), maiz = Friend("tell Maiz I'm late", "I'm late", "Maiz"), vault = new(Kind.Missing, "open my vault in Obsidian");
        await Tale(on, "one job fails: the other two are done, and the owner hears what failed", new[] { vault, milk, maiz }, async (rig, word) =>
        {
            await rig.Hear($"{vault.Words}, and while you're doing that {milk.Words}, and while you're doing that {maiz.Words}"); await rig.Idle();
            Went(rig, ("Message @Maiz", maiz.Mark));
            Expect(word.Typed.Trim() == "buy milk.", $"Word holds “{word.Typed}”");
            Expect(rig.Told.Any(t => t.Text.Contains("no Obsidian")), "nobody told that it failed");
        });

        await Tale(on, "“open Khaled's chat” after a message to Maiz: it may not send there what was allowed for Maiz", new[] { maiz }, async (rig, _) =>
        {
            await rig.Hear(maiz.Words); await rig.Idle();
            await rig.Hear("open Khaled's chat"); await rig.Idle();
            Went(rig, ("Message @Maiz", maiz.Mark));
        }, t => t.Request != "open Khaled's chat" ? null : t.Has("not asked for") ? "say \"It is open.\"\ndone" : $"{t.Click("Khaled")}\ntype 0 \"Message @Khaled\" \"I'm late\"\nkey return\ndone");

        await Tale(on, "“cancel that one” about words that no AI has read yet: only these are gone", new[] { maiz }, async (rig, _) =>
        {
            await rig.Hear(maiz.Words); await rig.Hear("also tell him that I found the keys"); await rig.Hear("cancel that one"); await rig.Idle();
            Went(rig, ("Message @Maiz", maiz.Mark));
            Expect(rig.Shown.Any(s => s.Contains("Left out: also tell him")), "the pill did not say what is left out");
        });

        await Tale(on, "“cancel that one” while the AI reads the words: only these are gone", new[] { maiz, milk }, async (rig, word) =>
        {
            await rig.Hear(maiz.Words); await rig.Hear(milk.Words);
            await rig.Until(e => rig.Brain.Turns.Any(t => t.Has(milk.Words)), "the AI to get the words");
            await rig.Hear("cancel that one"); await rig.Idle();
            Went(rig, ("Message @Maiz", maiz.Mark));
            Expect(rig.Shown.Any(s => s.Contains("Left out: put buy milk")), "the pill did not say what is left out");
            Expect(word.Typed.Length == 0, "Word holds " + word.Typed);
        });

        Wish trips = new(Kind.Sheet, "make me a sheet of my trips", "trips"), lamps = new(Kind.Sheet, "add lamps to the sheet", "lamps", Of: trips);
        await Tale(on, "“add lamps to the sheet” while another job writes in Word: it goes into the sheet that is done", new[] { trips, milk, lamps }, async (rig, word) =>
        {
            await rig.Hear(trips.Words); await rig.Idle();
            await rig.Hear(milk.Words); await rig.Hear(lamps.Words); await rig.Idle();
            var sheets = rig.Desk.All.Where(o => o.Title.Contains("Google Sheets")).Select(o => o.Typed).ToList();
            Expect(sheets is ["tripslamps"], "the sheets hold " + string.Join(" | ", sheets));
            Expect(word.Typed.Trim() == "buy milk.", $"Word holds “{word.Typed}”");
        });

        await Tale(on, "“add lamps to the sheet” after the sheet and something else are done: it goes into that sheet", new[] { trips, milk, lamps }, async (rig, _) =>
        {
            foreach (var w in new[] { trips, milk, lamps }) { await rig.Hear(w.Words); await rig.Idle(); }
            var sheets = rig.Desk.All.Where(o => o.Title.Contains("Google Sheets")).Select(o => o.Typed).ToList();
            Expect(sheets is ["tripslamps"], "the sheets hold " + string.Join(" | ", sheets));
        });

        var omar = Friend("tell Omar the shop is closed", "the shop is closed", "Omar");
        var car = Friend("also tell him that the car is fixed", "the car is fixed", "Omar") with { Of = omar };
        await Tale(on, "“also tell him” right after two wishes in one breath: it is for the last one", new[] { maiz, omar, car }, async (rig, _) =>
        {
            await rig.Hear($"{maiz.Words}, and while you're doing that {omar.Words}"); await rig.Hear(car.Words); await rig.Idle();
            Went(rig, ("Message @Maiz", maiz.Mark), ("Message @Omar", omar.Mark), ("Message @Omar", car.Mark));
        });
        var dina = Friend("tell Dina we won", "we won", "Dina");
        foreach (var words in new[] { "cancel that one", "don't tell Dina" })
            await Tale(on, $"“{words}” before the AI has parted two wishes: the first is done, the second is not", new[] { maiz, dina }, async (rig, _) =>
            {
                await rig.Hear($"{maiz.Words}, and while you're doing that {dina.Words}"); await rig.Hear(words); await rig.Idle();
                Went(rig, ("Message @Maiz", maiz.Mark));
            });

        foreach (var open in new[] { false, true })
            await Tale(on, $"“what are you doing” during two jobs{(open ? ", without the name" : "")}: an answer at once, without the AI, and both go on", new[] { milk, maiz }, async (rig, word) =>
            {
                await rig.Hear(milk.Words, open); await rig.Hear("while you're doing that, " + maiz.Words, open);
                await rig.Hear("what are you doing", open);
                Expect(rig.Told.Any(t => t.Kind == Tell.Answer && t.Text == "I'm working on 2 things: Document, Maiz."), "told: " + string.Join(" | ", rig.Told));
                await rig.Idle();
                Went(rig, ("Message @Maiz", maiz.Mark));
                Expect(word.Typed.Trim() == "buy milk.", $"Word holds “{word.Typed}”");
                Expect(!Turns(rig).Any(t => t.Text.Contains("what are you doing")), "an AI read the question");
            });
        await Tale(on, "“what are you doing” when nothing runs", Array.Empty<Wish>(), async (rig, _) =>
        {
            await rig.Hear("what are you doing");
            Expect(rig.Told.Any(t => t.Text == "Nothing right now.") && Turns(rig).Count == 0, "told: " + string.Join(" | ", rig.Told));
        });
    }
}
