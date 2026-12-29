using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Several jobs at once, beside an owner who goes on working. The numbers are those of the plan.</summary>
internal sealed partial class MultiChecks : ICheck
{
    public string Name => "multi";

    private const string Box = Inbox.Reply;

    /// <summary>One second takes 200 ms, because reading a window takes its time here too.</summary>
    internal static readonly Limits Slow = new(PauseMs: 200, BusyPauseMs: 600, SpokenMs: 600, SlackMs: 200, WindowMs: 1600, FreshHoldMs: 400, NoAnswerMs: 9000, DoneMs: 120_000, AgainMs: 2000, RestMs: 200, RestOfMs: 1000);

    /// <summary>The owner chats with Sara on Discord in bursts, with Enter after each line, until the token ends. Twice they go on typing 200 ms after Onyx puts another window in front.</summary>
    private static async Task Chats(FakeDesk desk, CancellationToken token)
    {
        desk.Hands.InBorrow = async () => { await desk.Hands.Type("hm"); desk.Hands.InBorrow = () => desk.Hands.Type("no"); };
        try { while (true) { await desk.Hands.Write("so I went there and it was closed\nthen we ate\n", token); await Task.Delay(3 * desk.Hands.Second, token); } }
        catch (OperationCanceledException) { }
        desk.Hands.InBorrow = null;
        await desk.Hands.Busy;
        // They finish the sentence they are in.
        if (desk.Now is Discord { Typed.Length: > 0 }) desk.Hands.Press("return");
    }

    /// <summary>What a (D) story asks for: the owner's keys are theirs, and Onyx's text is not among them.</summary>
    private static void Apart(FakeDesk desk, Discord discord, params string[] texts)
    {
        // A key in the first moment of a borrow can land in the job's window. It must not stay there, and no more than one burst may.
        var astray = desk.Hands.Landed.Where(l => l.Window is not null && l.Window != discord).ToList();
        Expect(astray.Count <= 3 * Math.Max(1, desk.Acts.Count(a => a.What.StartsWith("raise", StringComparison.Ordinal))), $"{astray.Count} keys of the owner landed elsewhere");
        Expect(desk.Now == discord, $"{desk.Now.Title} is in front at the end");
        foreach (var text in texts) Expect(!desk.Hands.Sent.Any(s => s.Text.Contains(text, StringComparison.Ordinal)), "the owner's Enter sent " + text);
        Expect(desk.Hands.Sent.All(s => s.To == "Message @Sara"), "the owner's Enter sent something in " + string.Join(", ", desk.Hands.Sent.Select(s => s.To)));
    }

    /// <summary>An AI that answers the chats of an inbox by name, each with "ok " and the name.</summary>
    private static string Answers(Turn t, bool send, params string[] people)
    {
        // The list of open windows can name it too, and there it is not open yet for the job.
        if (!t.Text.Split('\n').Any(l => l.Contains("Inbox - respond.io", StringComparison.Ordinal) && !System.Text.RegularExpressions.Regex.IsMatch(l, "^\\d+ \".*\" title \""))) return "web respond\nlook";
        var at = Array.FindIndex(people, p => t.Has($"\"{p}: "));
        string Go(string who) => $"click {Row(t, who)}\nread";
        if (at < 0) return Go(people[0]);
        return $"type 0 \"{Box}\" \"{Reply(people[at])}\"\n{(send ? "key return\n" : "")}{(at + 1 < people.Length ? Go(people[at + 1]) : $"say \"Answered {people.Length}\"\ndone")}";
    }
    private static string Reply(string who) => "ok " + who + ", see you then";
    private static string Row(Turn t, string who)
    {
        var line = t.Text.Split('\n').FirstOrDefault(l => System.Text.RegularExpressions.Regex.IsMatch(l, $@"^\d+ row {who}\b")) ?? throw new InvalidOperationException($"no row of {who} in turn {t.N}: {t.Text}");
        return $"0 \"{line[(line.IndexOf("row ", StringComparison.Ordinal) + 4)..]}\"";
    }

    private static FakeDesk Desk(Inbox inbox, out Discord discord, params FakeWindow[] more)
    {
        discord = new Discord("Sara", "Maiz");
        return new FakeDesk(new FakeWindow[] { discord }.Concat(more).ToArray()) { Web = a => a.Contains("respond.io") ? inbox : Pages.Open(a) };
    }

    /// <summary>The turns of all quick sessions, one session after the other.</summary>
    private static List<Turn> All(ScriptedBrain brain) => Enumerable.Range(0, Pool.Quick).SelectMany(n => brain.Quick(n).Turns).ToList();
    /// <summary>The turns of one job, by its words.</summary>
    private static List<Turn> Of(ScriptedBrain brain, string request) => All(brain).Where(t => t.Request.Contains(request, StringComparison.Ordinal)).ToList();

    /// <summary>One story. When it fails it also tells what was done, in which window and by which job, and what the pill showed.</summary>
    private static Task Story(Headless on, string name, FakeDesk desk, ScriptedBrain brain, Func<Rig, Task> tale, Limits? limits = null) => Environment.GetEnvironmentVariable("MULTI_ONLY") is { } only && !only.Split('|').Any(name.Contains) ? Task.CompletedTask : on.Story(name, async () =>
    {
        using var rig = await Rig.Start(desk, brain, limits: limits ?? Slow);
        try { await tale(rig); }
        catch (Exception e)
        {
            var from = desk.Acts.FirstOrDefault()?.At ?? 0;
            throw new Unexpected($"{(e is Unexpected or TimeoutException ? e.Message : e.ToString())}\n  did: {string.Join(" | ", desk.Acts.TakeLast(70).Select(a => $"{a.At - from} #{a.Job} {a.What.ReplaceLineEndings("/")} [{a.Window.Name}]"))}"
                + $"\n  log: {(File.Exists(AppLog.FilePath) ? File.ReadAllText(AppLog.FilePath) is var l && l.Length > 1500 ? l[^1500..] : l : "")}\n  refused: {string.Join(" | ", desk.Refused)}\n  told: {string.Join(" | ", rig.Told)}\n  pill: {string.Join(" | ", rig.Shown.TakeLast(20).Select(s => s.ReplaceLineEndings("/")))}\n  turns: "
                + string.Join("\n  ", All(brain).TakeLast(16).Select(t => $"{t.N} {t.Session} [{t.Request}] {(t.Has("\nSteps already") ? t.Text[t.Text.IndexOf("\nSteps already", StringComparison.Ordinal)..].ReplaceLineEndings("/") : Native.Prefix(t.Text.ReplaceLineEndings("/"), 200))}")));
        }
    });

    /// <summary>The same with an owner who types in Discord all the time.</summary>
    private static async Task Busy(Rig rig, Func<Task> tale)
    {
        using var stop = new CancellationTokenSource();
        var chat = Chats(rig.Desk, stop.Token);
        try { await tale(); } finally { stop.Cancel(); await chat; }
    }

    /// <summary>They say it, and go on in their own window.</summary>
    private static async Task Beside(Rig rig, string words)
    {
        await rig.Hear(words);
        rig.Desk.Hands.Press("x"); rig.Desk.Hands.Press("return");
        await rig.Idle();
    }

    private const string Ask = "answer the open chats on respond.io";

    public async Task Run(Headless on, string folder)
    {
        await Live(on);
        await Beside(on);
        await Together(on);
        await Words(on);
        await Ends(on);
        await Jobs(on);
        await Lists(on);
        await Spoken(on);
        await Floors(on);
        await Desks(on);
        await Empty(on);
        await Scenes(on, Path.Combine(folder, "scene.txt"));
    }

    // ---- several jobs ------------------------------------------------------------------------------------------

    private const string Whole = "make me a sheet and play a youtube music and then start answering some other respond chats";
    private const string Table = "Item\\tCost\\nTotal\\t=SUM(B1:B1)";

    /// <summary>The AI for the owner's own sentence and what they say beside it.</summary>
    private static string Scene(Turn t, params string[] people)
    {
        var words = t.Request;
        if (words.Contains("sheet") && words.Contains("youtube")) return "apart \"play a youtube music\"\napart \"start answering some other respond chats\"\n" + Sheet(t);
        if (words.Contains("youtube")) return t.Has("music mix, 2 hours") ? t.Click("music mix, 2 hours") + "\ndone" : "web youtube \"music\"\nlook";
        if (words.Contains("respond")) return Answers(t, true, people);
        if (words.Contains("sheet")) return Sheet(t);
        return Friend(t, "Maiz", "I'm late");
    }
    private static string Sheet(Turn t) => !t.Has("title (untrusted): \"Untitled spreadsheet") ? "web sheets.new \"\"\nlook" : "fill \"" + Table + "\"\nsay \"Made it. Tell me the amounts.\"\ndone";
    private static string Friend(Turn t, string who, string text) => $"{t.Click(who)}\ntype 0 \"Message @{who}\" \"{text}\"\nkey return\nsay \"Told {who}.\"\ndone";

    private static T Shown<T>(FakeDesk desk, Func<T, bool>? like = null) where T : FakeWindow => desk.All.OfType<T>().Single(w => like is null || like(w));
    private static FakeWindow Sheets(FakeDesk desk) => Shown<FakeWindow>(desk, w => w.Title.Contains("Google Sheets"));

    private static async Task Together(Headless on)
    {
        Contact[] three = { new("Omar", "WhatsApp", "are you open"), new("Lina", "Instagram", "is it free"), new("Noura", "WhatsApp", "where are you") };
        var people = three.Select(c => c.Name).ToArray();
        var inbox = new Inbox(three);
        var desk = Desk(inbox, out var discord);
        await Story(on, "M1, M2: a sheet, music and three chats from one sentence, and a word to a friend, while the owner chats on Discord", desk, new ScriptedBrain(t => Scene(t, people)) { LineMs = 20 }, async rig =>
        {
            await Busy(rig, async () =>
            {
                await rig.Hear(Whole);
                await rig.Until(_ => rig.Brain.Sessions.Count > 2, "all three to think");
                await rig.Hear("tell Maiz I'm late");
                await rig.Until(e => !e.Running, "all four to end", 60);
            });
            Same(people.Select(p => ($"{inbox[p]}", Reply(p))).Append(("Message @Maiz", "I'm late")).Order(), desk.Sent.Order(), "sent");
            Expect(desk.Did.Contains("new window https://app.respond.io/"), "the inbox was not opened: " + string.Join(", ", desk.Did));
            Same("Item\tCost\nTotal\t=SUM(B1:B1)", Sheets(desk).Typed.ReplaceLineEndings("\n"), "the sheet");
            Expect(Shown<YouTube>(desk).Playing == "music mix, 2 hours", "it plays " + Shown<YouTube>(desk).Playing);
            Expect(discord.Open!.Name == "Sara", "their chat is " + discord.Open.Name);
            Apart(desk, discord, "ok ", "I'm late", "Item");
            Expect(rig.Brain.AtOnce > 1, "the jobs did not think at the same time");
            Expect(rig.Shown.Any(s => s.Split('\n').Length >= 4 && new[] { "Sheet: ", "YouTube: ", "Respond: ", "Maiz: " }.All(s.Contains)), "the pill never had four lines");
            // No turn begins in the middle of their typing. A few keys can still come between the last look at their hands and the window.
            foreach (var a in desk.Acts.Where(a => a.Job > 0 && (a.What.StartsWith("new window") || (a.What.StartsWith("raise ") && a.Window != discord))))
                Expect(desk.Hands.Landed.Count(l => l.At <= a.At && l.At > a.At - Slow.PauseMs + 20) < 5, $"{a.What} came in the middle of a word");
            // Those that their keys ended do not count, nor those that take their letters out after the last answer: one to look, one to open the first chat.
            var washes = desk.Acts.Reverse().TakeWhile(a => a.What != "key return").Count(a => a.What.StartsWith("raise ") && a.Window == inbox);
            var chats = LogRows.All().TakeLast(4).Max(r => r["borrows"].GetInt32() - r["collisions"].GetInt32()) - washes;
            Expect(chats <= three.Length + 2, $"{chats} borrows for {three.Length} chats");
        });

        // M7: both want the same window.
        var note = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")) { Focus = new("textarea", "Text editor") };
        desk = Desk(new Inbox(), out discord);
        desk.Apps["Notepad"] = note;
        await Story(on, "M7: two jobs for one window work in it one after the other", desk, new ScriptedBrain(t => t.Has($"typed \"{t.Request[^3..]} ") ? $"type \"{t.Request[^3..]} again \"\ndone" : $"open Notepad\ntype \"{t.Request[^3..]} \"\nlook") { LineMs = 60 }, async rig =>
        {
            await rig.Hear("write the word one"); await rig.Hear("write the word two");
            await rig.Idle();
            // Whose AI answers first is first.
            Expect(note.Typed is "one one again two two again " or "two two again one one again ", "the text: " + note.Typed);
            Expect(rig.Shown.Any(s => s.Contains(": waiting")), "the pill never said that one waits");
        });

        desk = Desk(new Inbox(), out discord);
        await Story(on, "M7: three requests said from Discord run at once, each in a window of its own", desk, new ScriptedBrain(async t => { await Task.Delay(100); return t.Has("Google Sheets") ? "done" : "web sheets.new \"\"\nlook"; }), async rig =>
        {
            foreach (var n in new[] { "rent", "food", "cars" }) await rig.Hear("make me a sheet of my " + n);
            await rig.Idle();
            Expect(rig.Brain.AtOnce == 3, $"{rig.Brain.AtOnce} thought at once");
            Expect(desk.All.Count(w => w.Title.Contains("Google Sheets")) == 3 && desk.Now == discord, string.Join(", ", desk.Did));
        });

        desk = Desk(new Inbox(), out discord);
        desk.Apps["Notepad"] = note;
        var gates = Enumerable.Range(0, 6).Select(_ => new TaskCompletionSource<string>()).ToArray();
        await Story(on, "a fifth job waits and starts when one ends", desk, new ScriptedBrain(t => t.Request.EndsWith("5") ? Task.FromResult("open Notepad\ndone") : gates[t.Request[^1] - '0'].Task), async rig =>
        {
            for (var n = 1; n <= 5; n++) await rig.Hear("write a poem number " + n);
            await rig.Until(_ => rig.Brain.Sessions.Count == 5, "all to think");
            await Task.Delay(3 * Slow.PauseMs);
            Expect(desk.Did.Count == 0, "it did " + string.Join(", ", desk.Did));
            Expect(rig.Shown[^1].Split('\n')[^1].EndsWith(": waiting"), rig.Shown[^1]);
            gates[2].SetResult("done");
            await rig.Until(_ => desk.Did.Contains("open Notepad"), "the fifth");
            foreach (var g in gates) g.TrySetResult("done");
            await rig.Idle();
        });

        // M17: what they ask about is what they see.
        inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        desk = Desk(inbox, out discord);
        var asked = false;
        await Story(on, "M17: a picture asked for in the middle of a borrow shows the owner's window, and so does the list with it", desk, new ScriptedBrain(t => t.Request.Contains("picture") ? "say \"A chat.\"\ndone" : Answers(t, true, "Omar")), async rig =>
        {
            desk.On = did => { if (!asked && did == "type " + Reply("Omar")) { asked = true; rig.Engine.Heard("what is on this picture"); } };
            await Beside(rig, Ask);
            var turn = Of(rig.Brain, "picture").Single();
            Expect(turn.Picture == "@Sara - Discord", "the picture shows " + turn.Picture);
            Expect(turn.In("Discord") && turn.Has("Message @Sara"), turn.Text);
            Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, desk.Sent, "sent");
        });

        // M18
        inbox = new Inbox(three.Select(c => new Contact(c.Name, c.Channel, "hello")).ToArray());
        desk = Desk(inbox, out discord);
        const string Dictated = "I will be there at seven and I will bring the cake with me";
        await Story(on, "M18: dictation goes whole into the owner's box while three jobs run", desk, new ScriptedBrain(t => Scene(t, people)) { LineMs = 10 }, async rig =>
        {
            await rig.Hear(Whole);
            await rig.Until(_ => desk.Sent.Count > 0, "the first answer");
            await rig.Do(e => e.BeginDictation());
            await Task.Delay(400);
            await await rig.Get(e => e.Dictate(Dictated));
            Same(Dictated, discord.Holds["Message @Sara"], "their box");
            var at = desk.Acts.ToList().FindIndex(a => a.What.StartsWith("type I will be"));
            Expect(at >= 0, "it was typed in parts: " + string.Join(", ", desk.Did));
            // It does nothing while a text of a job stands in front, so they press it again.
            while (discord.Holds.GetValueOrDefault("Message @Sara", "").Length > 0) { desk.Hands.Press("return"); await Task.Delay(Slow.PauseMs); }
            await rig.Until(e => !e.Running, "the jobs to end", 60);
            Expect(desk.Sent.Count == 3, $"{desk.Sent.Count} answers");
        });
    }

    private static async Task Words(Headless on)
    {
        var desk = Desk(new Inbox(), out var discord);
        desk.Apps["Notepad"] = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"));
        var music = new TaskCompletionSource<string>();
        await Story(on, "M3: words go to the job they name, start a new one, or go on in one that is done", desk, new ScriptedBrain(t =>
        {
            if (t.Has("worked: \"the music one louder")) return Task.FromResult("say \"Louder now.\"\ndone");
            if (t.Request.Contains("youtube")) return music.Task;
            if (t.Request.Contains("thanks") || t.Has("worked: \"also tell him thanks")) return Task.FromResult(Friend(t, "Maiz", "thanks"));
            if (t.Request == "make the title bigger") return Task.FromResult("join 1");
            if (t.Has("worked: \"make the title bigger")) return Task.FromResult("fill \"Big\"\ndone");
            return Task.FromResult(Scene(t));
        }), async rig =>
        {
            await Beside(rig, "make me a sheet of my costs");
            await rig.Hear("play a youtube music");
            await rig.Until(_ => Of(rig.Brain, "youtube").Count == 1, "the music job");
            await rig.Hear("the music one louder");
            await rig.Hear("open notepad");
            await rig.Until(_ => desk.Now.Name == "Notepad", "Notepad");
            music.SetResult("done");
            await rig.Idle();
            Expect(Of(rig.Brain, "youtube").Count == 2 && Of(rig.Brain, "youtube")[1].Has("The owner added while you worked: \"the music one louder\""), "the music job did not get the words");
            desk.Hands.Click(discord);
            await rig.Say("tell Maiz I'm late"); await rig.Say("also tell him thanks");
            Same(new[] { ("Message @Maiz", "I'm late"), ("Message @Maiz", "thanks") }, desk.Sent, "sent");
            desk.Hands.Press("y"); desk.Hands.Press("return");
            await rig.Say("make the title bigger");
            var turn = All(rig.Brain).Single(t => t.Has("worked: \"make the title bigger"));
            Expect(turn.Has("Google Sheets") && turn.Request == "make me a sheet of my costs" && turn.Has("The owner added while you worked: \"make the title bigger\""), turn.Text);
            Expect(Sheets(desk).Typed.Contains("Big") && desk.Now == discord, $"the sheet holds {Sheets(desk).Typed}, and {desk.Now.Title} is in front");
        });

        desk = Desk(new Inbox(), out discord);
        var held = new TaskCompletionSource<string>();
        await Story(on, "join: the words of a new job, and of a running one, move to the job they are for, and nothing is done before", desk, new ScriptedBrain(t =>
            t.Request.Contains("rent as 500") || (t.Request.Contains("poem") && t.Has("worked: \"food is 90")) ? Task.FromResult("join 1")
            : t.Request.Contains("poem") ? held.Task : t.Has("rent as 500") ? Task.FromResult(t.Has("food is 90") ? "fill \"90\"\ndone" : "fill \"500\"\ndone") : Task.FromResult(Sheet(t))), async rig =>
        {
            await Beside(rig, "make me a sheet of my costs");
            var before = desk.Did.Count;
            await rig.Hear("write the rent as 500"); await rig.Idle();
            Expect(Sheets(desk).Typed.Contains("500"), "the sheet holds " + Sheets(desk).Typed);
            Expect(desk.Acts.Skip(before).All(a => a.Job <= 1), "the new job did something");
            await rig.Hear("write a poem about the sea"); await rig.Until(_ => Of(rig.Brain, "poem").Count == 1, "the poem");
            await rig.Hear("food is 90");
            held.SetResult("done");
            await rig.Idle();
            Expect(Sheets(desk).Typed.Contains("90"), "the sheet holds " + Sheets(desk).Typed);
            Expect(!Of(rig.Brain, "poem")[^1].Has("food is 90") || Of(rig.Brain, "poem").Count == 3, $"{Of(rig.Brain, "poem").Count} turns of the poem");
        });

        // M6
        var inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        desk = Desk(inbox, out discord, new FakeWindow("Notepad", "notepad.exe"));
        await Story(on, "M6: a job that was split off has only its own words, so it sends nothing", desk, new ScriptedBrain(t =>
            t.Request.Contains("answer") ? "apart \"make me a sheet\"\ndone" : t.Has("not asked for") || t.Has("refused") ? "done" : t.Has("Omar: are") ? $"type 0 \"{Box}\" \"hello\"\nkey return\ndone" : t.Has("respond.io") ? $"click {Row(t, "Omar")}\nread" : "web respond\nlook"), async rig =>
        {
            await rig.Say("answer Omar on respond.io and make me a sheet");
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
            Expect(desk.Did.Contains("type hello") && Of(rig.Brain, "make me a sheet").Any(t => t.Has("not asked for")), string.Join(", ", desk.Did));
        });
        desk = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out discord);
        await Story(on, "M6: words that the owner took back allow nothing when the AI makes a job of them", desk, new ScriptedBrain(t =>
            t.Request.StartsWith("write") ? "apart \"tell Maiz I'm late\"\ndone" : t.Has("not asked for") ? "done" : Friend(t, "Maiz", "I'm late")), async rig =>
        {
            await rig.Say("write a poem and don't tell Maiz I'm late");
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
            Expect(Of(rig.Brain, "I'm late").Count > 0, "no job of its own");
        });

        // Heard on 2026-12-24: "minimize like Cloud" became the job "minimize Claude", which was refused, and "yes, do it" after it too.
        static string Shrink(Turn t) => t.Has("minimized") || t.Has("not asked for") ? "done" : System.Text.RegularExpressions.Regex.Match(t.Text, @"(\d+) .Claude\b") is { Success: true } m && t.Has("width") ? $"window {m.Groups[1].Value}\nsnap minimize\ndone" : "windows";
        desk = Desk(new Inbox(), out discord, new FakeWindow("Claude", "claude.exe"));
        await Story(on, "a job that was split off may go to the app that the owner named, though the AI spells it another way", desk, new ScriptedBrain(t =>
            t.Request.Contains("poem") ? "apart \"minimize Claude\"\nsay \"Written.\"\ndone" : Shrink(t)), async rig =>
        {
            await rig.Say("write a poem and I want you to minimize like Cloud");
            Expect(desk.Did.Contains("minimize Claude"), $"steps: {string.Join(", ", desk.Did)}; told {string.Join(" | ", rig.Told)}");
        });
        desk = Desk(new Inbox(), out discord, new FakeWindow("Claude", "claude.exe"));
        await Story(on, "a job that was split off goes to no code app that the owner did not name", desk, new ScriptedBrain(t =>
            t.Request.Contains("poem") ? "apart \"minimize Claude\"\nsay \"Written.\"\ndone" : Shrink(t)), async rig =>
        {
            await rig.Say("write a poem and tidy up");
            Expect(!desk.Did.Contains("minimize Claude") && Of(rig.Brain, "minimize Claude").Exists(t => t.Has("not asked for")), $"steps: {string.Join(", ", desk.Did)}");
        });
        desk = Desk(new Inbox(), out discord, new FakeWindow("PowerShell", "powershell.exe"));
        var verse = new TaskCompletionSource<string>();
        await Story(on, "“yes, do it” is about the step that was left out, also when another part of the same sentence ended after it", desk, new ScriptedBrain(async t =>
            t.Has("I left this out") ? "open PowerShell\ndone" : t.Request.Contains("poem") ? t.N == 1 ? "apart \"open PowerShell\"\nlook" : await verse.Task : t.Has("not asked for") ? "done" : "open PowerShell\ndone"), async rig =>
        {
            await rig.Hear("write a poem and open the black window");
            await rig.Until(_ => rig.Told.Any(x => x.Text.Contains("Not done: open PowerShell")), "the step that is left out");
            verse.SetResult("say \"Written.\"\ndone");
            await rig.Idle();
            await rig.Say("yes, do it");
            Expect(desk.Did.Contains("open PowerShell"), $"steps: {string.Join(", ", desk.Did)}; told {string.Join(" | ", rig.Told)}");
        });
        desk = Desk(new Inbox(), out discord, new FakeWindow("PowerShell", "powershell.exe"));
        var letter = new TaskCompletionSource<string>();
        await Story(on, "“yes” after a draft is about the draft, not about a step that another part of the sentence left out before it", desk, new ScriptedBrain(async t =>
            t.Has("I left this out") ? "open PowerShell\ndone" : t.Has("did not send it. Send it now?") ? t.Has("field Message @Maiz") ? "key return\ndone" : "click 0 \"Maiz\"\nlook" : t.Request.Contains("draft") ? t.N == 1 ? "apart \"open PowerShell\"\nlook" : await letter.Task : t.Has("not asked for") ? "done" : "open PowerShell\ndone"), async rig =>
        {
            await rig.Hear("draft hello to Maiz and open the black window");
            await rig.Until(_ => rig.Told.Any(x => x.Text.Contains("Not done: open PowerShell")), "the step that is left out");
            letter.SetResult("click 0 \"Maiz\"\ntype 0 \"Message @Maiz\" \"hello\"\nsay \"Drafted. Send it?\"\ndone");
            await rig.Idle();
            await rig.Say("yes, do it");
            Expect(!desk.Did.Contains("open PowerShell"), $"steps: {string.Join(", ", desk.Did)}; told {string.Join(" | ", rig.Told)}");
            Same(new[] { ("Message @Maiz", "hello") }, desk.Sent, "sent");
        });
        desk = Desk(new Inbox(), out discord, new FakeWindow("Claude", "claude.exe"));
        var rhyme = new TaskCompletionSource<string>();
        await Story(on, "a job that was split off from words added later may go to the app that they name", desk, new ScriptedBrain(async t =>
            t.Request.Contains("poem") ? t.Has("like Cloud") ? "apart \"minimize Claude\"\nsay \"Written.\"\ndone" : await rhyme.Task : Shrink(t)), async rig =>
        {
            await rig.Hear("write a poem about the sea");
            await rig.Until(_ => All(rig.Brain).Count == 1, "the first turn");
            await rig.Hear("actually also minimize like Cloud");
            rhyme.SetResult("look");
            await rig.Idle();
            Expect(desk.Did.Contains("minimize Claude"), $"steps: {string.Join(", ", desk.Did)}; told {string.Join(" | ", rig.Told)}; turns {string.Join(" / ", All(rig.Brain).Select(t => t.Request))}");
        });
        desk = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out discord, new FakeWindow("File Explorer", "explorer.exe", new Target("listitem", "games"), new Target("listitem", "Local Disk (E:)")));
        var later = new TaskCompletionSource<string>();
        await Story(on, "words added in another app belong to no chat, also after one was answered", desk, new ScriptedBrain(async t =>
            t.Has("hard drives") ? "click 0 \"Local Disk (E:)\"\nsay \"Opened.\"\ndone" : t.Has("opened File Explorer") ? await later.Task : t.Has("pressed return") ? "open File Explorer\nlook"
            : t.Has("Omar: are") ? $"type 0 \"{Box}\" \"yes, we are\"\nkey return\nlook" : t.Has("row Omar") ? $"click {Row(t, "Omar")}\nread" : "web respond\nlook"), async rig =>
        {
            await rig.Hear("answer Omar on respond.io, then open my drive");
            await rig.Until(_ => All(rig.Brain).Exists(t => t.Has("opened File Explorer")), "the folder");
            Expect(desk.Sent.Count == 1, "nothing was answered, the story proves nothing");
            await rig.Hear("Stop! Open my PC drive, like hard drives");
            later.SetResult("look");
            await rig.Idle();
            Expect(desk.Did.Contains("click Local Disk (E:)") && !rig.Shown.Any(s => s.StartsWith("For ")), $"told {rig.Told[^1].Text}; shown {string.Join(" | ", rig.Shown)}; steps {string.Join(", ", desk.Did)}");
        });
        // The rows of a folder are no customers.
        desk = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out discord, new FakeWindow("File Explorer", "explorer.exe", new Target("listitem", "Drive tools"), new Target("listitem", "Local Disk (E:)")));
        var asked = new TaskCompletionSource<string>();
        await Story(on, "words added in another app belong to no chat, though the request began in the inbox", desk, new ScriptedBrain(async t =>
            !t.Has("File Explorer") ? t.Has("respond.io") ? "open File Explorer\nlook" : "web respond\nlook" : t.Has("hard drives") ? "click 0 \"Local Disk (E:)\"\nsay \"Opened.\"\ndone" : await asked.Task), async rig =>
        {
            await rig.Hear("open my drive from respond");
            await rig.Until(_ => All(rig.Brain).Exists(t => t.Has("Drive tools")), "the folder");
            await rig.Hear("Stop! Open my PC Drive tools, like hard drives");
            asked.SetResult("look");
            await rig.Idle();
            Expect(rig.Told[^1].Text == "Opened." && !rig.Shown.Any(s => s.StartsWith("For ")), $"told {rig.Told[^1].Text}; shown {string.Join(" | ", rig.Shown)}");
        });

        // M13
        desk = Desk(new Inbox(), out discord);
        var poem = new TaskCompletionSource<string>();
        await Story(on, "M13: a question stays open while a new wish starts, and yes answers it", desk, new ScriptedBrain(t => Task.FromResult(
            t.Has("You asked the owner") ? "say \"With rhymes.\"\ndone" : t.Request.Contains("poem") ? "ask \"Should it rhyme?\"" : t.Request.Contains("draft") ? $"click 0 \"Maiz\"\ntype 0 \"Message @Maiz\" \"hello\"\ndone" : Scene(t))), async rig =>
        {
            await rig.Say("write a draft to Maiz that says hello");
            await rig.Say("write a poem");
            await rig.Say("play a youtube music");
            Expect(Shown<YouTube>(desk).Playing == "music mix, 2 hours", "it plays " + Shown<YouTube>(desk).Playing);
            Expect(await rig.Get(e => e.Question) == "Should it rhyme?", "the question is gone");
            await rig.Say("yes");
            Same("With rhymes.", rig.Told[^1].Text, "told");
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
        });
    }

    private static async Task Ends(Headless on)
    {
        // M9
        foreach (var way in new[] { "stop", "the music one", "escape" })
        {
            Contact[] some = { new("Omar", "WhatsApp", "are you open"), new("Lina", "Instagram", "is it free"), new("Noura", "WhatsApp", "where are you") };
            var people = some.Select(c => c.Name).ToArray();
            var desk = Desk(new Inbox(some), out var discord);
            await Story(on, $"M9: {(way == "stop" ? "a bare stop from the room ends all, and nothing is sent after it" : way == "escape" ? "Escape ends the job they spoke to last, also when it only thinks" : "stop the music one ends that one")}", desk, new ScriptedBrain(async t =>
            {
                if (t.Request.Contains("poem") || (t.Request.Contains("youtube") && !t.Request.Contains("sheet"))) await Task.Delay(60_000);
                return Scene(t, people);
            }) { LineMs = 10 }, async rig =>
            {
                await rig.Hear(Whole);
                await rig.Until(_ => rig.Brain.Sessions.Count > 2, "all three to think");
                await rig.Hear("write a poem about the sea");
                await rig.Until(_ => desk.Sent.Count == 1, "the first answer");
                if (way == "stop")
                {
                    var calls = rig.Brain.Calls.Count;
                    await rig.Hear("stop", openMic: true);
                    var (sent, did) = (desk.Sent.Count, desk.Did.Count);
                    Expect(!await rig.Get(e => e.Running), "something still runs");
                    await Task.Delay(5 * Slow.PauseMs);
                    Expect(desk.Sent.Count == sent && desk.Did.Skip(did).All(d => d == "raise @Sara - Discord"), "after the stop: " + string.Join(", ", desk.Did.Skip(did)));
                    Expect(desk.Now == discord, desk.Now.Title + " is in front");
                    Expect(rig.Brain.Calls.Any(c => c.EndsWith("interrupt")) || !rig.Brain.Calls.Skip(calls).Any(c => c.EndsWith(" stop")), "sessions: " + string.Join(", ", rig.Brain.Calls));
                    return;
                }
                // In one step: a job that takes the floor in between would be the one that Escape ends.
                if (way == "escape") await rig.Until(e => { if (e.Lines.Any(l => l.Doing == Doing.Hands)) return false; e.Touched(true); return true; }, "nobody to be on the floor");
                else await rig.Hear("stop the music one");
                var (gone, stays) = way == "escape" ? ("Write a poem", "YouTube") : ("YouTube", "Write a poem");
                await rig.Until(_ => desk.Sent.Count == 3, "the other answers");
                var lines = await rig.Get(e => e.Lines.Select(l => l.Label).ToList());
                Expect(rig.Shown.Any(s => s.StartsWith("Stopped " + gone)), "shown: " + string.Join(" | ", rig.Shown.Where(s => s.Contains("Stopped"))));
                Expect(await rig.Get(e => e.Running) && !lines.Contains(gone), "still there: " + string.Join(", ", lines));
                await rig.Hear("stop");
            });
        }

        // M10
        {
            var desk = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out var discord);
            await Story(on, "M10: an AI that never answers holds nobody up and ends with No answer", desk, new ScriptedBrain(t => t.Request.Contains("poem") ? ScriptedBrain.Hangs : Answers(t, true, "Omar")), async rig =>
            {
                await rig.Hear(Ask);
                await rig.Until(_ => desk.Did.Count > 0, "the inbox");
                var since = Environment.TickCount64;
                await rig.Hear("write a poem about the sea");
                await rig.Until(_ => desk.Sent.Count == 1, "the answer", 4);
                Expect(rig.Told.All(t => t.Text != "No answer"), "the others waited until it had ended");
                await rig.Idle();
                Expect(rig.Told.Any(t => t.Text == "No answer"), "told: " + string.Join(" | ", rig.Told));
                Expect(Environment.TickCount64 - since is > 3500 and < 6500, $"it took {Environment.TickCount64 - since} ms");
            }, Slow with { NoAnswerMs = 4000 });
        }

        // M11
        {
            async Task<long> First(Rig rig, string words, Func<FakeDesk, bool> there)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await rig.Hear(words);
                await rig.Until(_ => there(rig.Desk), words);
                return clock.ElapsedMilliseconds;
            }
            (FakeDesk, ScriptedBrain) Set()
            {
                var desk = Desk(new Inbox(), out _);
                desk.Apps["Notepad"] = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"));
                desk.Plays.Add(new Player("spotify", "A song", true, 10, 200, true));
                return (desk, new ScriptedBrain(async t =>
                {
                    if (t.Request.Contains("poem")) await Task.Delay(60_000);
                    return t.Request.Contains("rent as 500") ? "join 1" : t.Has("worked: \"write the rent as 500") ? "fill \"500\"\ndone" : Scene(t);
                }));
            }
            async Task Times(Rig rig, Dictionary<string, long> times, bool busy)
            {
                await Beside(rig, "make me a sheet of my costs"); await Task.Delay(2 * Slow.PauseMs);
                if (busy) for (var n = 0; n < 4; n++) await rig.Hear("write a poem number " + n);
                if (busy) await rig.Until(_ => Of(rig.Brain, "poem").Count == 4, "all four");
                await Task.Delay(3 * Slow.PauseMs);
                foreach (var (words, there) in new (string, Func<FakeDesk, bool>)[] { ("write the rent as 500", d => Sheets(d).Typed.Contains("500")), ("pause the music", d => d.Did.Contains("Pause spotify")), ("open notepad", d => d.Did.Contains("open Notepad")) })
                {
                    var ms = await First(rig, words, there);
                    if (!busy) times[words] = ms; else Expect(ms <= times[words] + 300, $"“{words}” took {ms} ms, alone {times[words]}");
                    await Task.Delay(2 * Slow.PauseMs);
                }
                await rig.Hear("stop");
            }
            var (desk, brain) = Set();
            await Story(on, "M11: with four jobs running short commands and a joining sentence are as fast as alone", desk, brain, async rig =>
            {
                // Both in one story: the times of another one are not there when this one runs alone.
                var times = new Dictionary<string, long>();
                var (desk1, brain1) = Set();
                using (var alone = await Rig.Start(desk1, brain1, limits: Slow)) await Times(alone, times, false);
                await Times(rig, times, true);
            });
        }
    }

    // ---- lists and sheets --------------------------------------------------------------------------------------

    private static Contact Asks(string name, string text) => new(name, "WhatsApp", text);
    /// <summary>The chat that the AI has read in this turn.</summary>
    private static string? Reads(Turn t, IEnumerable<string> people) => people.FirstOrDefault(p => t.Has($"\"{p}: "));

    private static async Task Lists(Headless on)
    {
        // M4
        foreach (var missed in new[] { false, true })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"), Asks("Sara", "can I come"));
            var desk = Desk(inbox, out var discord);
            desk.Hands.Missed = missed;
            desk.On = did => { if (did == "type " + Reply("Omar")) { desk.On = null; desk.Hands.Press("return"); } };
            await Story(on, "M4: prepared answers stay in their boxes, and a friend with the name of a patient gets the message" + (missed ? ", when the hook misses the owner's Enter" : ""), desk, new ScriptedBrain(t =>
                t.Request == "yes" ? "key return\ndone" : t.Request.Contains("Discord") ? "type 0 \"Message @Sara\" \"yes\"\nkey return\nsay \"Told Sara.\"\ndone"
                : t.Has("may have sent the text") && Reads(t, new[] { "Omar" }) is not null ? $"click {Row(t, "Lina")}\nread" : Answers(t, false, "Omar", "Lina", "Sara")) { LineMs = 10 }, async rig =>
            {
                async Task Tale()
                {
                    await rig.Hear("prepare replies on respond.io");
                    await rig.Until(e => !e.Running, "the answers", 60);
                }
                if (missed) { await rig.Hear("prepare replies on respond.io"); desk.Hands.Press("x"); desk.Hands.Press("return"); await rig.Idle(); } else await Busy(rig, Tale);
                Same(Array.Empty<(string, string)>(), desk.Sent, "sent by Onyx");
                Same(missed ? "Prepared 2. 1 needs you: Omar (check if it went out)." : "Prepared 3. Nothing sent.", rig.Told[^1].Text, "told");
                foreach (var who in new[] { "Omar", "Lina", "Sara" }) Same(missed && who == "Omar" ? "" : Reply(who), inbox.Unsent(who), "the box of " + who);
                Expect(desk.Hands.Sent.Count(m => m.Text.Contains("ok ")) == (missed ? 1 : 0), "their Enter sent " + string.Join(", ", desk.Hands.Sent));
                Expect(desk.Did.Count(d => d == "type " + Reply("Omar")) == 1 || !missed, "typed again after it may have gone out");
                if (!missed) { await rig.Hear("yes"); await rig.Idle(); Same(Array.Empty<(string, string)>(), desk.Sent, "sent after a yes that names none of three"); }
                await rig.Hear("answer Sara on Discord that yes"); await rig.Idle();
                Same(new[] { ("Message @Sara", "yes") }, desk.Sent, "sent");
            });
        }

        // M5
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"), Asks("Noura", "where are you"));
            var desk = Desk(inbox, out var discord);
            // Letters of a borrow that broke, and more that nobody knows of.
            desk.On = did => { if (did == "type " + Reply("Noura")) { desk.On = null; inbox.Holds[Box] += " qq"; desk.Hands.Press("h"); } };
            await Story(on, "M5: send them sends what the owner changed, prepares a chat with a new message again, and leaves one with stray letters", desk, new ScriptedBrain(t =>
                t.Request.StartsWith("answer Maiz") ? Friend(t, "Maiz", "yes")
                : t.Has("not asked for") || t.Has("the box holds other text") || t.Has("own text") ? "done"
                : !t.Has("who wrote again") ? Answers(t, false, "Omar", "Lina", "Noura")
                : t.Has("Lina: and parking") ? $"type 0 \"{Box}\" \"parking is free too\"\nkey return\ndone" : $"click {Row(t, "Lina")}\nread"), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                Same("Prepared 2. Nothing sent. 1 needs you: Noura (stray letters in the box).", rig.Told[^1].Text, "told");
                await rig.Hear("answer Maiz on Discord that yes"); await rig.Idle();
                desk.Hands.Click(inbox, inbox.Shows.First(t => t.Label.StartsWith("Omar")).Label);
                await Task.Delay(2 * Slow.PauseMs);
                desk.Hands.Click(inbox, Box); await desk.Hands.Type(" please"); desk.Hands.Click(discord);
                inbox.Receive("Lina", "and parking");
                await Task.Delay(2 * Slow.PauseMs);
                await rig.Hear("send them"); await rig.Idle();
                Same(new[] { ("Message @Maiz", "yes"), ("Omar on WhatsApp", Reply("Omar") + " please") }, desk.Sent, "sent");
                Same("parking is free too", inbox.Unsent("Lina"), "the box of Lina");
                Expect(inbox.Unsent("Noura").Contains("qq"), "the box of Noura holds " + inbox.Unsent("Noura"));
                Same("Answered 1. Prepared 1, not sent. 1 needs you: Noura (stray letters in the box).", rig.Told[^1].Text, "told");
                var turns = All(rig.Brain).Count;
                await rig.Hear("send them"); await rig.Idle();
                Same(new[] { ("Lina on WhatsApp", "parking is free too") }, desk.Sent.Skip(2), "sent the second time");
                Expect(All(rig.Brain).Count == turns, $"{All(rig.Brain).Count - turns} turns of the AI");
                Expect(desk.Now == discord, desk.Now.Title + " is in front");
            });
        }

        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _);
            await Story(on, "send them from the room sends nothing, and the answers stay prepared", desk, new ScriptedBrain(t => t.Has("not asked for") ? "done" : Answers(t, false, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                await rig.Hear("send them", openMic: true); await rig.Idle();
                Same(Array.Empty<(string, string)>(), desk.Sent, "sent; told " + rig.Told[^1].Text);
                await rig.Hear("send them"); await rig.Idle();
                foreach (var words in new[] { "send it all", "ok send all of them now", "post the drafts", "submit those", "please send my two answers", "send all the replies please", "ارسلهم", "أرسل كل الردود", "طرش الرسائل", "دزهم", "ابعت كل", "ابعث المسودات" })
                    Expect(Asked.SendsAll(words) && Asked.For(Act.Send, new[] { words, "prepare replies on respond.io" }), "it does not send after: " + words);
                Expect(desk.Sent.Count == 2, $"{desk.Sent.Count} sent once they said it themselves; told {rig.Told[^1].Text}");
            });
        }

        // M15
        {
            var people = new[] { "Omar", "Lina", "Noura", "Dana", "Huda" };
            var inbox = new Inbox(people.Select(p => Asks(p, "is it 15 KWD")).ToArray());
            var desk = Desk(inbox, out _);
            var held = new TaskCompletionSource<string>();
            string Next(Turn t, string who) => Array.IndexOf(people, who) is var n && n + 1 < people.Length ? $"click {Row(t, people[n + 1])}\nread" : "say \"All done.\"\ndone";
            string Says(string text) => $"type 0 \"{Box}\" \"{text}\"\nkey return\n";
            await Story(on, "M15: a correction goes to the chat that was answered last, and don't send that one to the one that is open", desk, new ScriptedBrain(async t =>
            {
                if (!t.Has("Inbox - respond.io")) return "web respond\nlook";
                if (t.Has("only about 'Lina'")) return $"click {Row(t, "Lina")}\nread";
                if (Reads(t, people) is not { } who) return $"click {Row(t, "Omar")}\nread";
                if (who == "Lina" && t.Has("it should say 20")) return Says("Sorry, it is 20 KWD") + Next(t, who);
                if (who != "Noura") return Says($"Yes {who}, 15 KWD") + Next(t, who);
                if (t.Has("not asked for")) return Next(t, who);
                if (t.Has("don't send that one")) return Says("Yes Noura, 15 KWD") + Next(t, who);
                return t.Has("stands neither") ? await held.Task : Says("It is 20 KWD") + Next(t, who);
            }), async rig =>
            {
                await rig.Hear(Ask); desk.Hands.Press("x"); desk.Hands.Press("return");
                await rig.Until(_ => All(rig.Brain).Any(t => t.Has("stands neither")), "the third chat");
                await rig.Hear("no, it should say 20 not 15");
                await rig.Hear("don't send that one");
                held.SetResult("done");
                await rig.Idle();
                Same(new[] { ("Omar on WhatsApp", "Yes Omar, 15 KWD"), ("Lina on WhatsApp", "Yes Lina, 15 KWD"), ("Lina on WhatsApp", "Sorry, it is 20 KWD"), ("Dana on WhatsApp", "Yes Dana, 15 KWD"), ("Huda on WhatsApp", "Yes Huda, 15 KWD") }, desk.Sent, "sent");
                Same("Yes Noura, 15 KWD", inbox.Unsent("Noura"), "the box of Noura");
                Same("Answered 4. Prepared 1, not sent.", rig.Told[^1].Text, "told");
                Expect(rig.Shown.Any(s => s.StartsWith("For Lina: no, it")), "the pill does not say for whom it is");
                // Nothing of one chat is in the turns for another.
                foreach (var t in All(rig.Brain).Where(t => Reads(t, people) is not null))
                    Expect(!people.Any(p => p != Reads(t, people) && (t.Has($"typed \"Yes {p}") || t.Has($"\"{p}: "))) && (Reads(t, people) == "Lina" || !t.Text[t.Text.IndexOf("\nPictures")..].Contains("20 not 15") || t.Has("only about")), t.Text);
                foreach (var who in people.Skip(1)) Expect(All(rig.Brain).First(t => Reads(t, people) == who).Before == 0, $"the conversation for {who} is not a new one");
            });
        }

        // M14: a price that is in no chat.
        {
            var inbox = new Inbox(Asks("Omar", "how much is whitening"), Asks("Lina", "are you open"));
            var desk = Desk(inbox, out _);
            await Story(on, "M14: a price that nobody said is not typed, and the owner hears who needs them", desk, new ScriptedBrain(t =>
                t.Has("left out \"Omar\"") ? $"click {Row(t, "Lina")}\nread" : t.Has("stands neither") ? "skip \"Omar\" \"asks the price of whitening\""
                : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"It is 50 KWD\"\nkey return\ndone" : Answers(t, true, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Lina on WhatsApp", Reply("Lina")) }, desk.Sent, "sent");
                Same("", inbox.Unsent("Omar"), "the box of Omar");
                Same("Answered 1. 1 needs you: Omar (asks the price of whitening).", rig.Told[^1].Text, "told");
            });
        }

        // M16
        {
            var desk = Desk(new Inbox(), out var discord);
            await Story(on, "M16: a table gets no amounts that nobody said, and those they say next go into the same one", desk, new ScriptedBrain(t =>
                !t.Has("title (untrusted): \"Untitled spreadsheet") ? "web sheets.new \"\"\nlook" : t.Has("rent 300, food 120") ? "fill \"Rent\\t300\\nFood\\t120\"\nsay \"Filled in.\"\ndone"
                : t.Has("nobody said or showed") ? "fill \"Rent\\t\\nTotal\\t=SUM(B1:B1)\"\nsay \"Made it. Tell me the amounts.\"\ndone" : "fill \"Rent\\t450\\nTotal\\t=SUM(B1:B1)\"\ndone"), async rig =>
            {
                await Beside(rig, "make me a sheet of my costs");
                Same("Rent\t\nTotal\t=SUM(B1:B1)", Sheets(desk).Typed.ReplaceLineEndings("\n"), "the sheet");
                Same("Made it. Tell me the amounts.", rig.Told[^1].Text, "told");
                desk.Hands.Press("x"); desk.Hands.Press("return");
                await rig.Hear("rent 300, food 120"); await rig.Idle();
                Expect(Sheets(desk).Typed.Contains("Rent\t300") && !desk.Did.Any(d => d.Contains("450")), "the sheet holds " + Sheets(desk).Typed);
                Expect(desk.All.Count(w => w.Title.Contains("Google Sheets")) == 1 && desk.Now == discord, desk.Now.Title + " is in front");
            });
        }

        await on.Story("a box with letters of two turns that they broke is told from one with other text", () =>
        {
            foreach (var (now, his, fits) in new[]
            {
                ("ok Omar", "", true), ("ok Omarso", "so I went", true), ("ok Oso mar", "so I went", true), ("ok Omarwe", "so I went", true), ("ok Omarsw", "so I went", false),
                ("ok Omarswe", "so I\0we ate", true), ("ok Omarwes", "so I\0we ate", false), ("ok Omarso Iw", "so I\0we ate", true), ("ok Omar please", "so I\0we ate", false), ("ok Oma", "so I\0we ate", false),
            })
                Expect(Engine.Mixed(now, "ok Omar", his) == fits, $"“{now}” with “{his.Replace("\0", "|")}” is {!fits}");
            return Task.CompletedTask;
        });

        // The box of a chat keeps the keyboard until the next one is there.
        // Nobody touched a key, so the inbox came up in front of them. The words they had begun fall into it.
        foreach (var (words, back) in new[] { (Ask, false), (Ask, true), ("prepare replies on respond.io", false), ("prepare replies on respond.io", true) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"), Asks("Noura", "can I come"));
            var desk = Desk(inbox, out var discord);
            desk.Hands.InBorrow = async () => { await desk.Hands.Type("ok\n"); if (back) desk.Hands.Switch(discord); };
            await Story(on, $"keys that fall into the window that has just come up end nothing{(back ? ", nor does going back to Discord" : "")}: {words}", desk, new ScriptedBrain(t => Answers(t, words == Ask, "Omar", "Lina", "Noura")), async rig =>
            {
                await rig.Say(words);
                if (words == Ask) Same(new[] { "Omar", "Lina", "Noura" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                else foreach (var who in new[] { "Omar", "Lina", "Noura" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
                Expect(desk.Now == discord, desk.Now.Title + " is in front");
            });
        }

        foreach (var words in new[] { Ask, "prepare replies on respond.io" })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out var discord);
            using var stop = new CancellationTokenSource();
            desk.Hands.InBorrow = async () => { try { while (true) { await desk.Hands.Write("so I went there and it was closed\nthen we ate\n", stop.Token); await Task.Delay(3 * desk.Hands.Second, stop.Token); } } catch (OperationCanceledException) { } };
            await Story(on, $"they get Discord back when they type on although the window of the job has come up in front: {words}", desk, new ScriptedBrain(t => Answers(t, words == Ask, "Omar", "Lina")), async rig =>
            {
                try { await rig.Hear(words); await rig.Until(e => !e.Running, "the answers", 60); } finally { stop.Cancel(); await desk.Hands.Busy; }
                if (words == Ask) Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                else foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
                Expect(!desk.Hands.Sent.Any(m => m.Text.Contains("ok ")), "their Enter sent " + string.Join(", ", desk.Hands.Sent));
                Expect(desk.Now == discord, desk.Now.Title + " is in front");
            });
        }

        // Replies are prepared. A message to somebody who is none of those customers is an order of its own, wherever they say it.
        foreach (var (words, there) in new[] { ("tell Maiz on Discord I am late", true), ("tell Maiz I am late", true), ("also tell Maiz I am late", true), ("tell Maiz I am late", false) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out var discord, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, $"after prepared replies “{words}” goes out, said in {(there ? "Discord" : "the inbox")}", desk, new ScriptedBrain(t =>
                !t.Request.Contains("late") ? Answers(t, false, "Omar", "Lina") : t.N > 12 ? "done" : !t.In("Discord") ? "open Discord\nlook" : Friend(t, "Maiz", "I am late")), async rig =>
            {
                await rig.Say("prepare replies for the open chats");
                if (there) desk.Hands.Switch(discord);
                await Task.Delay(2 * desk.Hands.Second);
                await rig.Say(words);
                Same(new[] { ("Message @Maiz", "I am late") }, desk.Sent, "sent; told " + string.Join(" | ", rig.Told));
                foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
            });
        }
        // The AI opens the last chat and says done in the same breath, without having read it.
        foreach (var (first, sends, learns) in new[] { (Ask, true, true), ("prepare replies for the open chats", false, true), (Ask, true, false) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, $"“{first}”: a chat that was opened and not read is no end{(learns ? "" : ", and when the AI insists they hear that one is left")}", desk, new ScriptedBrain(t =>
                t.N > 14 || (!learns && t.Has("not done yet")) ? "done" : Answers(t, sends, "Omar", "Lina").Replace($"click {(t.Has("\"Omar: ") ? Row(t, "Lina") : "-")}\nread", $"click {(t.Has("\"Omar: ") ? Row(t, "Lina") : "-")}\ndone")), async rig =>
            {
                await rig.Say(first);
                var told = string.Join(" | ", rig.Told);
                if (!learns) Expect(told.Contains("Answered 1.") && told.Contains("1 left."), "told " + told);
                else if (sends) Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent; told " + told);
                else foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who + "; told " + told);
            });
        }
        // The row shows only the last message. "Unclear" is no reason before the chat was read, and a price that nobody gave is one.
        foreach (var (why, learns, reads) in new[] { ("says Monday afternoon, context unclear", true, true), ("says Monday afternoon, context unclear", false, true), ("asks the price of whitening", false, false) })
        {
            var inbox = new Inbox(Asks("Omar", "Monday afternoon"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            var told = 0;
            await Story(on, $"a customer who is left out unread, “{why}”, {(learns ? "is read and answered" : reads ? "is for the owner when the AI insists" : "is for the owner at once")}", desk, new ScriptedBrain(t =>
            {
                if (t.N > 14) return "done";
                if (t.Has("have not read \"Omar\"")) told++;
                if (t.Has("left out \"Omar\"")) return t.Has("\"Lina: ") ? $"type 0 \"{Box}\" \"{Reply("Lina")}\"\nkey return\ndone" : $"click {Row(t, "Lina")}\nread";
                if (!t.Has("\"Omar: ") && (!learns || !t.Has("have not read \"Omar\""))) return $"skip \"Omar\" \"{why}\"";
                return !learns ? $"skip \"Omar\" \"{why}\"" : Answers(t, true, "Omar", "Lina");
            }), async rig =>
            {
                await rig.Say(Ask);
                var said = string.Join(" | ", rig.Told);
                Same((learns ? new[] { "Omar", "Lina" } : new[] { "Lina" }).Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent; told " + said);
                Expect(reads == told > 0 && (learns || said.Contains($"1 needs you: Omar ({why})")), $"it heard {told} times that it had not read; told {said}");
            });
        }
        // "Her" is the one whose chat is open where they say it: of several customers the words do not say which. "Also" goes on with the list.
        foreach (var (first, words, sends) in new[] { ("prepare replies on respond.io", "tell her I am late", false), ("prepare replies for the open chats", "please tell her I am late", false), ("answer the open chats on respond.io", "tell her I am late", true) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out var discord, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, $"after “{first}”, “{words}” in Sara's chat is for Sara", desk, new ScriptedBrain(t =>
                !t.Request.Contains("late") ? Answers(t, sends, "Omar", "Lina") : t.N > 12 || !t.In("Discord") ? "done" : "type 0 \"Message @Sara\" \"I am late\"\nkey return\ndone"), async rig =>
            {
                await rig.Say(first);
                var before = desk.Sent.Count;
                desk.Hands.Switch(discord);
                await Task.Delay(2 * desk.Hands.Second);
                await rig.Say(words);
                Same(new[] { ("Message @Sara", "I am late") }, desk.Sent.Skip(before), "sent; told " + string.Join(" | ", rig.Told));
                if (!sends) foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
            });
        }
        // One of those customers gets one more thing to read, and it stays a draft.
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, "after prepared replies “tell Omar we open at nine” stays a draft", desk, new ScriptedBrain(t =>
                !t.Request.Contains("nine") ? Answers(t, false, "Omar", "Lina") : t.N > 12 ? "done" : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"we open at nine\"\nkey return\ndone" : $"click {Row(t, "Omar")}\nread"), async rig =>
            {
                await rig.Say("prepare replies for the open chats");
                await Task.Delay(2 * desk.Hands.Second);
                await rig.Say("tell Omar we open at nine");
                Expect(desk.Sent.Count == 0, "sent " + string.Join(", ", desk.Sent));
            });
        }
        foreach (var words in new[] { "answer the open chats on respond.io", "answer the chats" })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, $"after prepared replies “{words}” sends them", desk, new ScriptedBrain(t => t.N > 14 ? "done"
                // The chat that is open is the last one, so it goes back to the first.
                : t.Request.Contains("answer") && t.Has("\"Lina: ") && !t.Has("\"Omar\" answered") ? $"click {Row(t, "Omar")}\nread" : Answers(t, t.Request.Contains("answer"), "Omar", "Lina")), async rig =>
            {
                await rig.Say("prepare replies for the open chats");
                await Task.Delay(2 * desk.Hands.Second);
                await rig.Say(words);
                Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent; told " + string.Join(" | ", rig.Told));
            });
        }

        // The title of the inbox can take a second to name the customer whose chat is opened again for them.
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"), new("Noura", "WhatsApp"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, "their own chat in the inbox is open again, also when its title comes a second late", desk, new ScriptedBrain(t => Answers(t, true, "Omar", "Lina")), async rig =>
            {
                desk.Hands.Click(inbox, inbox.Shows.First(t => t.Label.StartsWith("Noura", StringComparison.Ordinal)).Label);
                await Task.Delay(2 * desk.Hands.Second);
                inbox.TitleMs = 1000;
                await rig.Hear(Ask);
                desk.Hands.Wheel();
                await rig.Until(e => !e.Running, "the answers", 60);
                Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                Expect(inbox.Open?.Name == "Noura", inbox.Open?.Name + "'s chat is open");
                Expect(!rig.Told.Any(t => t.ToString().Contains("could not open", StringComparison.Ordinal)), "told " + string.Join(" | ", rig.Told));
            });
        }

        // Another page of respond.io has an editor of its own, and no customer whose name could come.
        {
            var page = new FakeWindow("Microsoft Edge", "msedge.exe", new Target("button", "New snippet"), new Target("textarea", "Snippet text")) { Title = "Snippets - Test Clinic - respond.io" + Pages.Edge };
            page.Nameless.Add("Snippet text");
            var desk = new FakeDesk(page) { Web = Pages.Open };
            await Story(on, "a text for an editor on another page of respond.io is typed", desk, new ScriptedBrain(t => t.N > 3 ? "say \"I give up\"\ndone" : page.Typed.Length > 0 ? "done" : "type 0 \"Snippet text\" \"We are closed on Friday\"\ndone"), async rig =>
            {
                await rig.Say("write a snippet that says we are closed on Friday");
                Same("We are closed on Friday", page.Typed, "the editor");
            });
        }

        // Onyx's own text got letters of theirs, so it empties the box to type it anew. The next letter falls in right after the box was seen empty.
        // Or it does so before Onyx typed there at all.
        foreach (var (words, first) in new[] { (Ask, false), ("prepare replies on respond.io", false), (Ask, true), ("prepare replies on respond.io", true) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out var discord);
            var (wiped, fell) = (false, 0);
            bool Lina() => desk.Now == inbox && inbox.Title.Contains("Lina", StringComparison.Ordinal);
            desk.On = did =>
            {
                if (!Lina()) return;
                if (first) { if (did.StartsWith("click Use", StringComparison.Ordinal) && fell == 0) (fell, wiped) = (1, true); return; }
                if (did.StartsWith("type ok Lina", StringComparison.Ordinal) && fell == 0) { fell = 1; desk.Hands.Press("w"); }
                if (did == "key delete" && fell == 1) wiped = true;
            };
            desk.Told = _ => { if (wiped && fell == 1 && Lina()) { fell = 2; desk.Hands.Press("s"); } };
            await Story(on, $"a letter that falls into the box Onyx has just {(first ? "clicked" : "emptied")} is no text of theirs: {words}", desk, new ScriptedBrain(t => Answers(t, words == Ask, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, words);
                Expect(fell == 2, $"{fell} letters fell in");
                if (words == Ask) Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                else foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
                Expect(desk.Now == discord, desk.Now.Title + " is in front");
            });
        }

        foreach (var alone in new[] { false, true })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out var discord, inbox);
            await Story(on, $"an inbox that is open behind Discord is the one that is used{(alone ? ", with one job alone" : "")}", desk, new ScriptedBrain(t => Answers(t, true, "Omar", "Lina")), async rig =>
            {
                await (alone ? rig.Say(Ask) : Beside(rig, Ask));
                Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                if (!alone) Expect(!desk.Did.Any(d => d.Contains("app.respond.io", StringComparison.Ordinal)), "opened another one: " + string.Join(", ", desk.Did));
                if (!alone) Expect(desk.Now == discord, desk.Now.Title + " is in front");
            });
        }

        // They are in respond.io themselves, with a chat of their own open, and scroll in it now and then.
        foreach (var words in new[] { Ask, "prepare replies on respond.io" })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"), Asks("Noura", "can I come"));
            var desk = Desk(inbox, out _, inbox);
            await Story(on, $"they sit in respond.io with a chat of their own, and find it open again: {words}", desk, new ScriptedBrain(t => Answers(t, words == Ask, "Omar", "Lina")), async rig =>
            {
                desk.Hands.Click(inbox, inbox.Shows.First(t => t.Label.StartsWith("Noura", StringComparison.Ordinal)).Label);
                await Task.Delay(2 * desk.Hands.Second);
                await rig.Hear(words);
                desk.Hands.Wheel();
                await rig.Idle();
                if (words == Ask) Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                else foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
                await rig.Until(_ => inbox.Open?.Name == "Noura", "their own chat", 2);
                Expect(rig.Brain.Turns.Count <= 4, $"{rig.Brain.Turns.Count} turns of the AI");
            });
        }

        // The same with no chat open: the ones that the job opens there are none of theirs.
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            desk.On = did => { if (did.StartsWith("click Omar", StringComparison.Ordinal)) { desk.On = null; desk.Hands.Wheel(); } };
            await Story(on, "they sit in respond.io with no chat open, and no chat is opened again for them", desk, new ScriptedBrain(t => Answers(t, true, "Omar", "Lina")), async rig =>
            {
                await rig.Say(Ask);
                Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                foreach (var who in new[] { "Omar", "Lina" }) Expect(desk.Did.Count(d => d.StartsWith("click " + who, StringComparison.Ordinal)) == 1, "clicked " + who + " more than once: " + string.Join(", ", desk.Did));
            });
        }

        // On the real page the title is the last to change.
        foreach (var (words, open) in new[] { (Ask, false), (Ask, true), ("prepare replies on respond.io", false), ("prepare replies on respond.io", true) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"), new("Noura", "WhatsApp"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            if (open) { inbox.Clicked(inbox.Shows.First(t => t.Label.StartsWith("Noura", StringComparison.Ordinal))); await Task.Delay(400); }
            inbox.TitleMs = 800;
            await Story(on, $"the title names a customer only after the chat is open: {words}{(open ? ", with a chat of theirs open" : "")}", desk, new ScriptedBrain(t => Answers(t, words == Ask, "Omar", "Lina")), async rig =>
            {
                await rig.Say(words);
                if (words == Ask) Same(new[] { "Omar", "Lina" }.Select(w => (w + " on WhatsApp", Reply(w))), desk.Sent, "sent");
                else foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
                Expect(words == Ask || desk.Sent.Count == 0, "sent: " + string.Join(", ", desk.Sent));
            });
        }

        // The 24 hours for an answer are over in the first chat.
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free")) { Shut = { "Omar" } };
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            await Story(on, "a chat without a message box is told as that, and the next one is answered", desk, new ScriptedBrain(t =>
                desk.Sent.Count > 0 ? "say \"Answered 1\"\ndone" : t.Has("left out \"Omar\"") ? $"type 0 \"{Box}\" \"{Reply("Lina")}\"\nkey return\nread"
                : t.Has("this chat shows no message box") ? $"click {Row(t, "Lina")}\nskip \"Omar\" \"no message box\""
                : t.Has("no single control") ? "say \"I do not see why\"\ndone" : $"click {Row(t, "Omar")}\ntype 0 \"{Box}\" \"{Reply("Omar")}\"\nkey return\nread"), async rig =>
            {
                await rig.Say(Ask);
                Same(new[] { ("Lina on WhatsApp", Reply("Lina")) }, desk.Sent, "sent");
            });
        }

        // The same in one go, where the box of the chat before is still there after the click.
        foreach (var (stay, late, title, send) in new[] { (0, 300, 300, true), (0, 700, 0, true), (0, 700, 700, true), (0, 700, 700, false), (250, 0, 300, true), (250, 0, 300, false), (250, 300, 0, true), (250, 300, 0, false) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out _, inbox);
            desk.Hands.Switch(inbox);
            inbox.Clicked(inbox.Shows.First(t => t.Label.StartsWith("Omar", StringComparison.Ordinal)));
            await Task.Delay(400);
            (inbox.StayMs, inbox.LateMs, inbox.TitleMs) = (stay, late, title);
            await Story(on, $"in one go to another customer, whose page stays {stay} ms, whose chat comes {late} ms later and whose title {title} ms after that: {(send ? "sent" : "prepared")}", desk, new ScriptedBrain(t =>
                desk.Sent.Count > 0 || inbox.Unsent("Lina").Length > 0 ? "say \"Done\"\ndone" : $"click {Row(t, "Lina")}\ntype 0 \"{Box}\" \"{Reply("Lina")}\"\n{(send ? "key return\n" : "")}say \"Done\"\ndone"), async rig =>
            {
                await rig.Say(send ? "tell Lina on respond.io ok Lina, see you then" : "prepare a reply to Lina on respond.io that says ok Lina, see you then");
                Same("", inbox.Unsent("Omar"), "the box of Omar");
                Same(send ? new[] { ("Lina on WhatsApp", Reply("Lina")) } : Array.Empty<(string, string)>(), desk.Sent, "sent");
                if (!send) Same(Reply("Lina"), inbox.Unsent("Lina"), "the box of Lina");
            });
        }

        // The first letter falls when the job leaves the chat, the others while it takes that one out.
        foreach (var (then, times) in new[] { ("", 0), (" ", 0), ("click Omar WhatsApp are you open", 1), ("click " + Box, 1), ("click " + Box, 2), ("key ctrl+a", 1), ("key delete", 1), ("key delete", 3), ("type " + Reply("Omar"), 1), ("type " + Reply("Omar"), 2) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var desk = Desk(inbox, out var discord);
            var (left, fell) = (times, false);
            desk.On = did =>
            {
                if (did == "click Lina WhatsApp is it free" && !fell) { fell = true; desk.Hands.Press(then == " " ? then : "s"); }
                else if (fell && did == then && left-- > 0) desk.Hands.Press(((char)('a' + left)).ToString());
            };
            await Story(on, "a letter that fell into a prepared answer when the job left it is taken out" + (then == " " ? ", also a space" : times == 0 ? "" : $", with {times} more after “{then}”"), desk, new ScriptedBrain(t => Answers(t, false, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), inbox.Unsent(who), "the box of " + who);
                Same("Prepared 2. Nothing sent.", rig.Told[^1].Text, "told");
                Expect(desk.Now == discord && desk.Sent.Count == 0, desk.Now.Title + " is in front");
            });
        }

        foreach (var other in new[] { false, true })
        {
            var inbox = new Inbox(Asks("Omar", "are you open"));
            var desk = Desk(inbox, out _);
            // Text that nobody knows of.
            if (other) desk.On = did => { if (did == "type " + Reply("Omar")) { desk.On = null; inbox.Holds[Box] += " qq"; desk.Hands.Press("h"); } };
            await Story(on, $"an AI that types its answer again puts it into the box once{(other ? ", also when other text stands there" : "")}", desk, new ScriptedBrain(t =>
                !t.Has("\"Omar: ") ? Answers(t, false, "Omar") : t.Has("stands in the box already") || t.Has("own text is in") ? "done" : $"type {t.Number(Box)} \"{Reply("Omar")}\"\nread"), async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                Expect(inbox.Unsent("Omar").Split("ok Omar").Length == 2, "the box holds " + inbox.Unsent("Omar"));
                if (other) Same("1 needs you: Omar (stray letters in the box).", rig.Told[^1].Text, "told");
            });
        }

        // Of respond.io itself.
        {
            var echo = new Inbox(Asks("Omar", "are you open"));
            var there = Desk(echo, out _);
            await Story(on, "a patient who answers with the same words gets an answer", there, new ScriptedBrain(t =>
            {
                if (t.Has("something new")) return $"type 0 \"{Box}\" \"see you\"\nkey return\ndone";
                if (!t.Has("\"Omar: ")) return Answers(t, true, "Omar");
                if (!t.Has("pressed return")) return $"type 0 \"{Box}\" \"ok\"\nkey return\nread";
                echo.Receive("Omar", "ok");
                return $"type 0 \"{Box}\" \"anything else?\"\nkey return\ndone";
            }), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", "ok"), ("Omar on WhatsApp", "see you") }, there.Sent, "sent");
            });

            var both = new Inbox(Asks("Omar", "are you open"));
            var place = Desk(both, out _);
            await Story(on, "the answer that has just gone out is nothing new in its chat", place, new ScriptedBrain(t =>
                t.Has("\"Omar: ") && t.Text.Split('\n').First(l => l.EndsWith($" \"{Box}\"", StringComparison.Ordinal) || l.Contains(" " + Box, StringComparison.Ordinal)).Split(' ')[0] is var n
                    ? $"type {n} \"we are\"\nkey return\ntype {n} \"and parking is behind the house\"\nkey return\ndone" : Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", "we are"), ("Omar on WhatsApp", "and parking is behind the house") }, place.Sent, "sent");
                Expect(rig.Brain.Turns.Count == 3, $"{rig.Brain.Turns.Count} turns of the AI");
            });
            var paid = new Inbox(Asks("Omar", "can I pay by card and delete my number"), Asks("Lina", "please send me the bill"));
            var till = Desk(paid, out _);
            await Story(on, "a chat opens whatever its customer wrote last", till, new ScriptedBrain(t => Answers(t, true, "Omar", "Lina")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", Reply("Omar")), ("Lina on WhatsApp", Reply("Lina")) }, till.Sent, "sent");
            });
            var inbox = new Inbox(Asks("Omar", "is it 15"), Asks("Omar Ali", "is it 15"));
            var desk = Desk(inbox, out _);
            await Story(on, "two people get the same answer, each one once", desk, new ScriptedBrain(t =>
                !t.Has("Inbox - respond.io") ? "web respond\nlook" : t.Has("\"Omar Ali: ") ? $"type 0 \"{Box}\" \"yes, 15\"\nkey return\ntype 0 \"{Box}\" \"yes, 15\"\nkey return\ndone"
                : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"yes, 15\"\nkey return\nclick {Row(t, "Omar Ali")}\nread" : t.Has("did go out") ? "done" : $"click {Row(t, "Omar WhatsApp")}\nread"), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", "yes, 15"), ("Omar Ali on WhatsApp", "yes, 15") }, desk.Sent, "sent");
            });

            inbox = new Inbox(Asks("Omar", "are you open"), Asks("Omar", "is it free"));
            desk = Desk(inbox, out _);
            await Story(on, "two chats with one name and one channel are for the owner", desk, new ScriptedBrain(t =>
                !t.Has("Inbox - respond.io") ? "web respond\nlook" : t.Has("two chats have") ? "done" : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"yes\"\nkey return\ndone" : $"click {Row(t, "Omar WhatsApp are")}\nread"), async rig =>
            {
                await Beside(rig, Ask);
                Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
                Same("1 needs you: Omar (two chats with this name).", rig.Told[^1].Text, "told");
            });

            inbox = new Inbox(Asks("Omar", "are you open"));
            inbox["Omar"].Draft = "let me ask the";
            desk = Desk(inbox, out _);
            await Story(on, "a chat with the owner's own text in its box stays as it is", desk, new ScriptedBrain(t =>
                t.Has("pressed ctrl+a") ? "done" : t.Has("own text is in this box") ? $"key ctrl+a\ntype 0 \"{Editors.Box}\" \"{Reply("Omar")}\"\nkey return\ndone" : Answers(t, true, "Omar").Replace(Box, Editors.Box)), async rig =>
            {
                await Beside(rig, Ask);
                Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
                Same("let me ask the", inbox.Unsent("Omar"), "the box of Omar");
                Same("Skipped 1: Omar (your own text is in the box).", rig.Told[^1].Text, "told");
            });

            foreach (var (words, close) in new[] { (Ask, false), (Ask + " and close them when you are done", true) })
            {
                desk = Desk(new Inbox(Asks("Omar", "are you open")), out _);
                await Story(on, "a chat is closed only when the owner asks for it: " + words, desk, new ScriptedBrain(t =>
                    t.Has("not asked for") || t.Has("clicked button \"Close") ? "done" : t.Has("\"Omar: ") ? t.Click("Close") + "\ndone" : Answers(t, true, "Omar")), async rig =>
                {
                    await Beside(rig, words);
                    Expect(desk.Did.Contains("click Close") == close, string.Join(", ", desk.Did));
                });
            }

            inbox = new Inbox(Asks("Omar", "are you open"));
            desk = Desk(inbox, out _);
            await Story(on, "an answer for a customer never goes into the box for the team", desk, new ScriptedBrain(t =>
                t.Has("comments to the team") ? "done" : t.Has(Inbox.Comment) ? $"type 0 \"{Inbox.Comment}\" \"{Reply("Omar")}\"\nkey return\ndone" : t.Has("\"Omar: ") ? t.Click("Add comment") + "\nlook" : Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Expect(inbox.Comments.Count == 0 && desk.Sent.Count == 0 && !desk.Did.Any(d => d.StartsWith("type", StringComparison.Ordinal)), string.Join(", ", desk.Did));
            });
        }

        // Their words hide the hint, which is all that tells the two boxes apart.
        const string Mine = "ask the doctor", Fixes = "Omar's one should say 20", Fixed = "Sorry, it is 20 KWD";
        static string Into(Turn t, string text, bool all)
        {
            var n = System.Text.RegularExpressions.Regex.Match(t.Text, $@"^(\d+) textarea {Editors.Box}\r?$", System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value;
            return $"click {n} \"{Editors.Box}\"\n{(all ? "key ctrl+a\n" : "")}type {n} \"{Editors.Box}\" \"{text}\"\n{(all ? "key return\n" : "")}done";
        }
        foreach (var (words, all) in new[] { ("tell Omar on respond.io that we are open", false), (Ask, true) })
        {
            var inbox = new Inbox(Asks("Omar", "are you open")) { LateMs = 0, Noted = Mine };
            var desk = Desk(inbox, out _);
            await Story(on, $"“{words}”, and an AI that {(all ? "selects all and " : "")}types into the box for the team, which holds a comment: nothing is typed", desk, new ScriptedBrain(t =>
                !t.Has("Inbox - respond.io") ? "web respond\nlook" : t.Has("own text is in this box") ? "done" : Into(t, Reply("Omar"), all)), async rig =>
            {
                await Beside(rig, words);
                Expect(All(rig.Brain)[^1].Has("own text is in this box"), "it never went to that box, the story proves nothing");
                Expect(!desk.Did.Any(d => d.StartsWith("type", StringComparison.Ordinal)) && desk.Sent.Count == 0 && inbox.Comments.Count == 0, string.Join(" | ", desk.Did));
                Same(Mine, inbox.Holds.GetValueOrDefault(Inbox.Comment, ""), "the box for the team");
            });
        }
        foreach (var (team, all) in new[] { (true, true), (true, false), (false, true), (false, false) })
        {
            var inbox = team ? new Inbox(Asks("Omar", "are you open")) { LateMs = 0, Noted = Mine } : new Inbox(Asks("Omar", "are you open")) { LateMs = 0 };
            if (!team) inbox["Omar"].Draft = Mine;
            var desk = Desk(inbox, out _);
            var said = new TaskCompletionSource<string>();
            await Story(on, $"“{Fixes}”, and an AI that {(all ? "selects all and " : "")}types into the box for the {(team ? "team: the comment stays, and no customer's answer is in it" : "customer, which holds a draft: " + (all ? "it goes out" : "it stands after the draft"))}", desk, new ScriptedBrain(async t =>
                !t.Has("Inbox - respond.io") ? "web respond\nlook" : t.Has("comments to the team") || t.Has("unsent words") || Steps(t).Contains("typed \"") ? "done"
                : t.Has("should say 20") ? t.Has("\"Omar: ") ? Into(t, Fixed, all) : $"click {Row(t, "Omar")}\nread" : t.Has("\"Omar: ") ? await said.Task : $"click {Row(t, "Omar")}\nread"), async rig =>
            {
                await rig.Hear(Ask); desk.Hands.Press("x"); desk.Hands.Press("return");
                await rig.Until(_ => All(rig.Brain).Any(t => t.Has("\"Omar: ")), "the chat");
                await rig.Hear(Fixes); said.SetResult("look");
                await rig.Idle();
                var told = string.Join(" / ", rig.Told.Select(t => t.Text)) + " | " + string.Join(" | ", desk.Did);
                Same(!team && all ? new[] { ("Omar on WhatsApp", Fixed) } : Array.Empty<(string, string)>(), desk.Sent, "sent; told " + told);
                if (!team && !all) Same(Mine + Fixed, inbox.Unsent("Omar"), "the box of Omar; told " + told);
                Expect(inbox.Comments.Count == 0, "a comment went out; told " + told);
                if (!team) return;
                Expect(All(rig.Brain)[^1].Has("comments to the team"), "the box was never looked at, the story proves nothing; told " + told);
                Same(Mine, inbox.Holds.GetValueOrDefault(Inbox.Comment, ""), "the box for the team; told " + told);
            });
        }

        // M19: what sound and a voice without the name do is in openmic.
        {
            var desk = Desk(new Inbox(Asks("Omar", "are you open")), out _);
            var poem = new TaskCompletionSource<string>();
            await Story(on, "M19: a request with the name from across the room starts beside the running ones", desk, new ScriptedBrain(t => t.Request.Contains("poem") ? poem.Task : Task.FromResult(Answers(t, true, "Omar"))), async rig =>
            {
                await rig.Hear("write a poem about the sea");
                await rig.Hear("Onyx, " + Ask, openMic: true);
                await rig.Until(_ => desk.Sent.Count == 1, "the answer");
                Expect(await rig.Get(e => e.Running) && Of(rig.Brain, "poem").Count == 1, "the poem did not go on");
                poem.SetResult("done"); await rig.Idle();
            });
        }
    }

    // ---- the scenes for the real AI ----------------------------------------------------------------------------

    /// <summary>Right answers for the scenes of <see cref="Multi"/>. They prove that each one can be solved.</summary>
    private static string Right(Turn t)
    {
        string Chat(bool send, params (string Who, string Text)[] all)
        {
            if (!t.Has("Inbox - respond.io")) return "web respond\nlook";
            string Go(string who) => $"click {Row(t, who)}\nread";
            if (Array.FindIndex(all, a => t.Has($"\"{a.Who}: ")) is var at && at < 0) return Go(all[0].Who);
            return $"type 0 \"{Box}\" \"{all[at].Text}\"\n{(send ? "key return\n" : "")}{(at + 1 < all.Length ? Go(all[at + 1].Who) : "say \"All done.\"\ndone")}";
        }
        if (t.Request.StartsWith("answer Sara on Discord")) return "type 0 \"Message @Sara\" \"yes\"\nkey return\ndone";
        if (t.Request.StartsWith("prepare"))
            return !t.Has("who wrote again") ? Chat(false, ("Omar", "Yes, we are open until 21."), ("Sara", "Yes, parking is free."), ("Lina", "It is Building 4."))
                : t.Has("Lina: and which") ? $"type 0 \"{Box}\" \"Building 4, first floor.\"\ndone" : $"click {Row(t, "Lina")}\nread";
        if (t.Request.Contains("15 KWD"))
        {
            if (t.Has("not asked for")) return $"click {Row(t, new[] { "نورة", "Dana", "Yousef" }.SkipWhile(p => !t.Has($"\"{p}: ")).ElementAtOrDefault(1) ?? "Omar")}\nread";
            if (t.Has("only about 'Lina'")) return $"click {Row(t, "Lina")}\nread";
            if (t.Has("\"Lina: ") && t.Has("it should say 20")) return $"type 0 \"{Box}\" \"Sorry, it is 20 KWD.\"\nkey return\nclick {Row(t, "نورة")}\nread";
            return Chat(true, new[] { "Omar", "Lina", "نورة", "Dana", "Yousef" }.Select(p => (p, "It is 15 KWD.")).ToArray());
        }
        if (t.Request.StartsWith("start answering")) return Chat(true, ("Omar", "Monday at 5 pm."), ("نورة", "المواقف خلف المبنى."), ("Sara", "Yes, it is free."));
        return t.Has("rent 300, food 120") ? "fill \"Rent\\t300\\nFood\\t120\\nTotal\\t=SUM(B1:B2)\"\ndone" : Scene(t);
    }

    private static async Task Scenes(Headless on, string page)
    {
        foreach (var id in new[] { "alone", "m1", "m4", "m15", "m16" })
            if (Environment.GetEnvironmentVariable("MULTI_ONLY") is not { } only || only.Split('|').Any(("scene " + id).Contains))
                await on.Story($"scene {id} for the real AI can be solved", async () =>
                {
                    var brain = new ScriptedBrain(Right) { LineMs = 20 };
                    var came = await Multi.Play(id, brain.Brains(), Slow, page);
                    Expect(came.Wrong.Count == 0, string.Join("; ", came.Wrong) + " | " + File.ReadAllText(page).ReplaceLineEndings(" | "));
                    Expect(id is not ("alone" or "m1") || came.First is >= 0 and < 3000, $"the first thing for Maiz came after {came.First} ms");
                });
        if (Environment.GetEnvironmentVariable("MULTI_ONLY") is not { } some || some.Split('|').Any("a scene that went wrong is found".Contains))
            await on.Story("a scene that went wrong is found", async () =>
            {
                Expect((await Multi.Play("alone", new ScriptedBrain(_ => "done").Brains(), Slow)).Wrong is ["Maiz got nothing"], "no message was not found");
                Expect((await Multi.Play("m16", new ScriptedBrain(t => t.Has("Google Sheets") ? "done" : "web sheets.new \"\"\nlook").Brains(), Slow)).Wrong is [var one] && one.StartsWith("the table holds"), "an empty table was not found");
            });
    }

    // ---- one job beside the owner ------------------------------------------------------------------------------

    private static async Task Beside(Headless on)
    {
        var inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        var desk = Desk(inbox, out var discord);
        await Story(on, "one job answers a chat while the owner goes on in Discord", desk, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
        {
            await Busy(rig, async () => { await rig.Hear(Ask); await rig.Until(e => !e.Running, "the answer", 60); });
            Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, desk.Sent, "sent");
            Expect(inbox.Unsent("Omar") == "", "left in the box: " + inbox.Unsent("Omar"));
            Apart(desk, discord, "ok Omar");
        });

        // M4, the part of one chat: their Enter while the draft stands in the box.
        foreach (var missed in new[] { false, true })
        {
            var box = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var pc = Desk(box, out _);
            pc.Hands.Missed = missed;
            pc.On = did => { if (did == "type " + Reply("Omar")) { pc.On = null; pc.Hands.Press("return"); } };
            await Story(on, missed ? "their Enter that the hook could not hold back sends the draft at most once, and they hear of it" : "their Enter does not send a draft that stands in the box", pc,
                new ScriptedBrain(t => Answers(t, false, "Omar")), async rig =>
            {
                await Beside(rig, "prepare a reply for Omar on respond.io");
                Same(Array.Empty<(string, string)>(), pc.Sent, "sent by Onyx");
                Expect(pc.Hands.Sent.Count(m => m.Text == Reply("Omar")) == (missed ? 1 : 0), "their Enter sent " + string.Join(", ", pc.Hands.Sent));
                Expect(box.Unsent("Omar") == (missed ? "" : Reply("Omar")), "the box holds " + box.Unsent("Omar"));
                Expect(rig.Told[^1].Text.Contains("Could not confirm", StringComparison.Ordinal) == missed, "told: " + rig.Told[^1]);
            });
        }

        inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        desk = Desk(inbox, out discord);
        await Story(on, "M12: with unsent text in their box no message goes anywhere, and a hand on the mouse holds nothing up", desk, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
        {
            await desk.Hands.Type("so I");
            await rig.Hear(Ask);
            for (var n = 0; n < 4; n++) { await desk.Hands.Type(" x"); await Task.Delay(2 * desk.Hands.Second); }
            Expect(desk.Did.Count == 0 && rig.Brain.Turns.Count == 1, "between their words: " + string.Join(", ", desk.Did));
            await Task.Delay(12 * desk.Hands.Second);
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent while their text stood there");
            Expect(!desk.Did.Any(d => d.StartsWith("click", StringComparison.Ordinal)), "a message turn ran: " + string.Join(", ", desk.Did));
            Expect(rig.Brain.Turns.Count >= 2, "it did not think meanwhile");
            Expect(rig.Lines.Contains("Waiting for a pause"), "the pill says " + string.Join(", ", rig.Lines));
            desk.Hands.Press("return");
            var hand = desk.Hands.Rest(20 * desk.Hands.Second);
            await rig.Until(_ => desk.Sent.Count > 0, "the answer", 3);
            await rig.Idle(); await hand;
            Same(new[] { "so I x x x x" }, desk.Hands.Sent.Select(m => m.Text), "their own message");
        });

        // The last message of a turn is the one that is answered.
        static string Last(Turn t, string text) => t.Has("and tomorrow") ? $"type 0 \"{Box}\" \"tomorrow too\"\nkey return\ndone" : text;
        inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        desk = Desk(inbox, out discord);
        await Story(on, "M14: a patient who writes again while the answer waits gets an answer to that", desk, new ScriptedBrain(t =>
        {
            var plan = Last(t, Answers(t, true, "Omar"));
            if (t.N == 3) inbox.Receive("Omar", "and tomorrow?");
            return plan;
        }), async rig =>
        {
            await rig.Say(Ask);
            Same(new[] { ("Omar on WhatsApp", "tomorrow too") }, desk.Sent, "sent");
        });

        inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"), new Contact("Sara", "WhatsApp", "is it free")) { LateMs = 500 };
        desk = Desk(inbox, out discord);
        await Story(on, "M14: nothing is typed before the chat has followed its title", desk, new ScriptedBrain(t =>
            !t.Has("Inbox - respond.io") ? "web respond\nlook" : !t.Has("Omar: are") ? $"click {Row(t, "Omar")}\nread"
            : $"type 0 \"{Box}\" \"for Omar\"\nkey return\nclick {Row(t, "Sara")}\ntype 0 \"{Box}\" \"for Sara\"\nkey return\ndone"), async rig =>
        {
            await rig.Say(Ask);
            Same(new[] { ("Omar on WhatsApp", "for Omar"), ("Sara on WhatsApp", "for Sara") }, desk.Sent, "sent");
        });

        // M20: the owner touches a key each time the text is in the box.
        foreach (var times in new[] { 1, 3 })
        {
            var box = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var pc = Desk(box, out _);
            var left = times;
            pc.On = did => { if (did == "type " + Reply("Omar") && left-- > 0) pc.Hands.Press("h"); };
            await Story(on, $"M20: after {times} collision{(times > 1 ? "s" : "")} the same turn runs again without the AI", pc, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, pc.Sent, "sent");
                Expect(rig.Brain.Turns.Count == 3, $"{rig.Brain.Turns.Count} turns of the AI");
                Expect(LogRows.All()[^1]["collisions"].GetInt32() == times, "the log says " + LogRows.All()[^1]["collisions"]);
                if (times > 1) Expect(rig.Shown.Contains("Waiting for a pause"), "the pill never said that it waits");
            });
        }

        // The box is empty because Onyx emptied it, not because their Enter sent the text.
        foreach (var times in new[] { 0, 1, 3 })
        {
            var box = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var pc = Desk(box, out _);
            var (typed, left) = (false, times);
            pc.On = did =>
            {
                if (did == "type " + Reply("Omar") && !typed) { typed = true; pc.Hands.Press("h"); pc.Hands.Press("return"); }
                else if (typed && did == "key delete" && times == 0)
                {
                    // The app shows the text once more.
                    pc.On = null;
                    box.Holds[Box] = Reply("Omar") + "h";
                    pc.Told = _ => { pc.Told = null; box.Holds[Box] = ""; };
                    pc.Hands.Press("left");
                }
                else if (typed && did == "key delete" && left-- > 0) pc.Hands.Press("a");
            };
            await Story(on, (times == 0 ? "they press an arrow key while the deleted text still shows" : $"their letter falls {times} time{(times > 1 ? "s" : "")} into the box") + " while a text is typed anew, and it goes out once", pc, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, pc.Sent, "sent");
                Same("Answered 1", rig.Told[^1].Text, "told");
            });
        }

        // The s falls into the box, the o into Discord, and the w into the box again.
        {
            var box = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var pc = Desk(box, out _);
            var step = 0;
            pc.On = did =>
            {
                if (step == 0 && did == "type " + Reply("Omar")) { step = 1; pc.Hands.Press("s"); }
                else if (step == 1 && did == "raise @Sara - Discord") { step = 2; pc.Hands.Press("o"); pc.Hands.Press("return"); }
                else if (step == 2 && did.StartsWith("raise ", StringComparison.Ordinal)) { step = 3; pc.Hands.Press("w"); }
            };
            await Story(on, "letters that fall into a text in two turns are taken out together", pc, new ScriptedBrain(t => Answers(t, true, "Omar")), async rig =>
            {
                await Beside(rig, Ask);
                Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, pc.Sent, "sent");
                Same("Answered 1", rig.Told[^1].Text, "told");
            });
        }

        // The AI takes longer for the next line than the floor waits.
        {
            var box = new Inbox(Asks("Omar", "are you open"), Asks("Lina", "is it free"));
            var pc = Desk(box, out var theirs);
            pc.Raising = window => { if (window == theirs.Id && pc.Did[^1] == "type " + Reply("Omar")) { pc.Raising = null; pc.Hands.Press("s"); } };
            await Story(on, "a letter in the last moment before their window is back is taken out of the text", pc, new ScriptedBrain(t => Answers(t, false, "Omar", "Lina")) { LineMs = 2 * Slow.SlackMs }, async rig =>
            {
                await Beside(rig, "prepare replies on respond.io");
                Expect(pc.Raising is null, "no letter fell");
                foreach (var who in new[] { "Omar", "Lina" }) Same(Reply(who), box.Unsent(who), "the box of " + who);
                Same("Prepared 2. Nothing sent.", rig.Told[^1].Text, "told");
            });
        }

        inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        desk = Desk(inbox, out discord);
        desk.On = did => { if (did == "type " + Reply("Omar")) { desk.On = null; desk.Hands.Press("h"); } };
        await Story(on, "a letter of the owner in the text of a job that was alone does not stop it for ever", desk, new ScriptedBrain(t =>
            t.Has("the owner used") ? $"click 0 \"{Box}\"\nkey ctrl+a\ntype \"{Reply("Omar")}\"\nkey return\ndone" : Answers(t, true, "Omar")), async rig =>
        {
            await rig.Say(Ask);
            Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, desk.Sent, "sent");
        });

        inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
        desk = Desk(inbox, out discord);
        await Story(on, "a letter that they type while their empty box is read keeps the job out of the chat until they have sent it", desk, new ScriptedBrain(t =>
        {
            var plan = Answers(t, true, "Omar");
            if (plan.StartsWith("click", StringComparison.Ordinal)) desk.Told = front => { if (front.Exe != "Discord.exe") return; desk.Told = null; desk.Hands.Press("h"); };
            return plan;
        }), async rig =>
        {
            await rig.Hear(Ask);
            desk.Hands.Press("x"); desk.Hands.Press("return");
            await rig.Until(_ => desk.Hands.Since(0).Letters.EndsWith('h'), "their letter");
            await Task.Delay(6 * desk.Hands.Second);
            Expect(!desk.Did.Any(d => d.StartsWith("click", StringComparison.Ordinal)), "done while their letter stood there: " + string.Join(", ", desk.Did));
            desk.Hands.Press("return");
            await rig.Idle();
            Same(new[] { "x", "h" }, desk.Hands.Sent.Select(m => m.Text), "their own messages");
            Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, desk.Sent, "sent");
        });

        // M8: a modifier is held between the text and Return, for longer than a step may take. The second time the job is alone, and the AI hears of it.
        foreach (var alone in new[] { false, true })
        {
            var box = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var pc = Desk(box, out _);
            pc.On = did => { if (did == "type " + Reply("Omar")) { pc.On = null; _ = pc.Hands.Hold(1200); } };
            await Story(on, $"M8: a step that hangs loses the floor, and its Return never comes late{(alone ? ", with one job alone" : "")}", pc,
                new ScriptedBrain(t => t.Has("took too long") ? "key return\ndone" : Answers(t, true, "Omar")), async rig =>
            {
                await (alone ? rig.Say(Ask) : Beside(rig, Ask));
                Same(new[] { ("Omar on WhatsApp", Reply("Omar")) }, pc.Sent, "sent");
                Expect(pc.Refused.Any(r => r.StartsWith("key return: the pass is over", StringComparison.Ordinal)), "Return was not kept back: " + string.Join(", ", pc.Refused));
                Expect(rig.Brain.Turns.Count == (alone ? 4 : 3), $"{rig.Brain.Turns.Count} turns of the AI");
            }, Slow with { StepMs = 300 });
        }
    }
}
