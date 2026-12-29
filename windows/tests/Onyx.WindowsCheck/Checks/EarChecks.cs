using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Names heard right, and corrections by voice and by hand. All names are made up.</summary>
internal sealed class EarChecks : ICheck
{
    public string Name => "ear";

    internal static readonly string[] Names = { "Torvenko", "Velmora", "BurntPeanut", "Quilby", "Maiz", "Kestrin", "Zorvia", "Sandrock", "Taiba Center", "Mirelda", "Pagelo", "Streemzy", "Dorsan", "Karoven", "Lorienne", "Fernika", "Nadirel", "Hanlo", "Mikkelo", "Omar" },
        Apps = { "Notepad", "Discord", "WhatsApp", "Spotify", "Google Chrome", "Microsoft Edge", "Valorant", "Steam", "Figma", "Notion", "Netflix", "OBS Studio", "CapCut", "PowerShell", "Bitwarden", "Windows Terminal", "Visual Studio Code", "Roblox", "Epic Games Launcher", "VLC media player", "Excel", "Outlook", "Telegram Desktop", "Canva", "Blender" };

    /// <summary>What speech may write for a name, and the name. Null: the words could be two names, or are real words, so they stay.</summary>
    internal static readonly (string Heard, string? Name)[] Pairs =
    {
        ("Torvenco", "Torvenko"), ("Tor Venko", "Torvenko"), ("Torvinko", "Torvenko"), ("Torfenko", "Torvenko"), ("Tour Venko", "Torvenko"), ("Velmorra", "Velmora"), ("Vellmora", "Velmora"), ("Vel Mora", "Velmora"), ("Felmora", "Velmora"),
        ("Quilbee", "Quilby"), ("Quillby", "Quilby"), ("Kwilby", "Quilby"), ("Kestrinn", "Kestrin"), ("Kestren", "Kestrin"), ("Cestrin", "Kestrin"), ("Zorveea", "Zorvia"), ("Sorvia", "Zorvia"),
        ("Sandrok", "Sandrock"), ("Merelda", "Mirelda"), ("Mirrelda", "Mirelda"), ("Pajelo", "Pagelo"), ("Streamzy", "Streemzy"), ("Streemsy", "Streemzy"), ("Dorsen", "Dorsan"), ("Dorssan", "Dorsan"), ("Karovin", "Karoven"), ("Caroven", "Karoven"),
        ("Lorrienne", "Lorienne"), ("Lorien", "Lorienne"), ("Fernica", "Fernika"), ("Nadirell", "Nadirel"), ("Hanlow", "Hanlo"), ("Mikelo", "Mikkelo"), ("Spotifi", "Spotify"), ("Valorent", "Valorant"), ("Figmah", "Figma"), ("Netflicks", "Netflix"), ("Tayba Center", "Taiba Center"),
        // For the AI: real words, a letter or a whole sound is missing, or somebody else.
        ("maze", null), ("table center", null), ("Cadet", null), ("no tea", null), ("Streamy", null), ("sand rock", null), ("burnt peanut", null), ("burn peanut", null), ("Amar", null), ("Power Shel", null), ("Bitwardin", null),
    };

    private static Settings Owner(params string[] names) => new() { Words = [.. names] };

    public async Task Run(Headless on, string folder)
    {
        var known = new Known();
        foreach (var n in Names) known.Add(n);
        var ear = new Misheard(known, Apps, Spelling.Ordinary);

        await on.Story("the dictionary of this PC is there", () =>
        {
            Expect(Spelling.Ordinary("table") && Spelling.Ordinary("london") && !Spelling.Ordinary("torvenco"), "it does not tell a word from a name");
            return Task.CompletedTask;
        });

        await on.Story($"of {EarSentences.All.Count} everyday sentences none is changed", () =>
        {
            Expect(EarSentences.All.Count >= 500, EarSentences.All.Count + " sentences");
            var wrong = EarSentences.All.Select(s => (s.Kind, s.Text, Now: ear.Repair(s.Text, out _))).Where(s => s.Now != s.Text).ToList();
            Expect(wrong.Count == 0, $"{wrong.Count} changed: " + string.Join("; ", wrong.Select(w => $"[{w.Kind}] {w.Text} -> {w.Now}")));
            return Task.CompletedTask;
        });

        var (right, left, wrong) = (0, new List<string>(), new List<string>());
        foreach (var (heard, name) in Pairs)
        {
            var now = ear.Repair($"open the page of {heard} please", out _);
            if (now == $"open the page of {heard} please") left.Add(name is null ? "" : heard);
            else if (now == $"open the page of {name} please") right++;
            else wrong.Add($"{heard} -> {now}");
        }
        var (missed, stay) = (left.Where(l => l.Length > 0).ToList(), left.Count(l => l.Length == 0));
        await on.Story($"of {Pairs.Length} words that speech may write for a name {right} are put right, {left.Count} are left ({stay} of them have to be) and {wrong.Count} are wrong", () =>
        {
            Expect(wrong.Count == 0, "wrongly changed: " + string.Join("; ", wrong));
            Expect(right >= 34, "left: " + string.Join(", ", missed));
            return Task.CompletedTask;
        });
        await Voice(on);
        await Hand(on);
    }

    private static readonly Target[] People = { new("row", "Quilby"), new("row", "Maiz"), new("row", "Torvenko") };

    /// <summary>A Discord where a click on a person opens the chat with them, and three apps.</summary>
    private static FakeDesk Desk()
    {
        var discord = new FakeWindow("Discord", "Discord.exe", People) { Title = "Friends - Discord" };
        var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), discord, new("Notion", "notion.exe"), new("Motion", "motion.exe"));
        desk.On = did =>
        {
            foreach (var p in People.Where(p => did == "click " + p.Label))
            {
                discord.Show(People.Append(new Target("field", "Message @" + p.Label)).ToArray());
                discord.Hints.Add("Message @" + p.Label);
                discord.Title = $"@{p.Label} - Discord";
            }
        };
        return desk;
    }

    private static string To(string who) => $"open Discord\nclick 0 \"{who}\"\ntype 0 \"Message @{who}\" \"hello\"\nkey return\nsay \"Sent to {who}.\"\ndone";
    private static string Requests(Rig rig) => string.Join(" | ", rig.Brain.Turns.Select(t => t.Request));
    private static string Misheard(Settings s) => string.Join("; ", s.Known.All.Where(n => n.Misheard.Count > 0).Select(n => $"{n.Name}: {string.Join(", ", n.Misheard)}"));

    private static async Task Voice(Headless on)
    {
        await on.Story("the AI gets the name that surely was meant, and what was heard beside it", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"), Owner("Torvenko"));
            await rig.Say("find the page of tor venco in my notes");
            Same(new[] { "find the page of Torvenko in my notes" }, rig.Brain.Turns.Select(t => t.Request), "request");
            Expect(rig.Brain.Turns[0].Has("Another reading of the same audio: \"find the page of tor venco in my notes\""), rig.Brain.Turns[0].Text);
            Expect(rig.Shown.Any(s => s.Contains("Torvenko")), "shown: " + string.Join(" | ", rig.Shown));
        });

        await on.Story("whom a message is for stays as it was heard, and the AI reads which name may be meant, or which two", async () =>
        {
            foreach (var (names, hint) in new[] { (new[] { "Torvenko" }, "Heard \\\"Torvenco\\\"; close to the name \\\"Torvenko\\\""), (new[] { "Torvenko", "Torvenku" }, "Heard \\\"Torvenco\\\"; may be \\\"Torvenko\\\" or \\\"Torvenku\\\"") })
            {
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"), Owner(names));
                await rig.Say("tell Torvenco that I'm late");
                Same(new[] { "tell Torvenco that I'm late" }, rig.Brain.Turns.Select(t => t.Request), "request");
                Expect(rig.Brain.Turns[0].Text.Replace("\\\"", "'").Replace('"', '\'').Contains(hint.Replace("\\\"", "'"), StringComparison.Ordinal), "no hint: " + rig.Brain.Turns[0].Text);
            }
        });

        await on.Story("“no, I said Notion” runs the request again with that word, and it is learnt", async () =>
        {
            var settings = Owner();
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.Request.Contains("Notion") ? "open Notion\ndone" : "open Motion\ndone"), settings);
            await rig.Say("please open Motion for my list");
            await rig.Say("no, I said Notion");
            Same(new[] { "open Motion", "open Notion" }, rig.Desk.Did, "steps");
            Expect(Requests(rig).EndsWith("please open Notion for my list"), Requests(rig));
            Expect(settings.Known.All.Count == 0 || Misheard(settings) == "Notion: Motion", "learnt: " + Misheard(settings));
            await rig.Say("find the page of Dorvenka in my notes");
            await rig.Say("I mean Torvenko");
            Expect(Requests(rig).EndsWith("find the page of Torvenko in my notes") && Misheard(settings).Contains("Torvenko: Dorvenka"), $"{Requests(rig)}; learnt: {Misheard(settings)}");
            Expect(rig.Shown.Any(s => s.Contains("“Dorvenka” is Torvenko from now on.")), "shown: " + string.Join(" | ", rig.Shown));
            // Heard wrong a second time, too.
            await rig.Say("find the page of Borvenca in my notes");
            await rig.Say("no, I said Torvenco");
            Expect(Requests(rig).EndsWith("find the page of Torvenko in my notes"), Requests(rig));
            // The next time it is right at once.
            await rig.Say("find the list of Dorvenka in my notes");
            Expect(Requests(rig).EndsWith("find the list of Torvenko in my notes"), Requests(rig));
        });

        await on.Story("a correction while the request still thinks: only the right one is done, once", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(async t => { if (t.Request.Contains("Quilbee")) await Task.Delay(1500); return To("Quilby"); }), Owner("Quilby"));
            await rig.Hear("tell Quilbee hello on Discord");
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the first turn");
            await rig.Say("no, I said Quilby");
            await Task.Delay(1700);
            Expect(rig.Desk.Sent is [var (to, text)] && (to, text) == ("Message @Quilby", "hello"), "sent: " + string.Join(", ", rig.Desk.Sent));
            Expect(rig.Brain.Turns[^1].Request == "tell Quilby hello on Discord", rig.Brain.Turns[^1].Text);
        });

        await on.Story("a correction after the message went out sends nothing by itself: the AI reads it", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.N == 1 ? To("Quilby") : "say \"It went to Quilby already.\"\ndone"), Owner("Quilby", "Maiz"));
            await rig.Say("tell Quilby hello on Discord");
            await rig.Say("no, I said Quilbo");
            Expect(rig.Desk.Sent.Count == 1, "sent: " + string.Join(", ", rig.Desk.Sent));
            Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Text.Contains("no, I said Quilbo"), Requests(rig));
        });

        await on.Story("a correction that fits two people, or that nobody surely said, changes no request", async () =>
        {
            foreach (var (first, then, openMic) in new[] { ("ask Torvenka and Torvenku for the file", "no, I said Torvenko", false), ("tell Quilbee hello on Discord", "no, I said Quilby", true) })
            {
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"Who?\"\ndone"), Owner());
                await rig.Say(first);
                await rig.Say(then, openMic);
                Expect(rig.Brain.Turns.All(t => t.Request == first || t.Text.Contains(then)) && rig.Desk.Sent.Count == 0, Requests(rig));
            }
        });

        await on.Story("a film corrects nothing, and a correction that led nowhere teaches nothing", async () =>
        {
            foreach (var (film, answer) in new[] { (true, "open Notepad\ndone"), (false, "done"), (false, "") })
            {
                var settings = Owner();
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.N == 1 ? "open Notepad\ndone" : answer.Length > 0 ? answer : throw new BrainError("The AI did not answer. Try again.")), settings);
                await rig.Say("find the page of Dorvenka in my notes");
                if (film) await rig.Do(e => e.Nearby = Nearby.Sound);
                await rig.Say("I mean Torvenko", film);
                Expect(rig.Brain.Turns.Any(t => t.Request == "find the page of Torvenko in my notes") != film, $"film {film}: {Requests(rig)}");
                Expect(Misheard(settings).Length == 0, $"film {film}, “{answer}”: learnt {Misheard(settings)}");
            }
        });

        await on.Story("a name that was put right wrongly: the correction takes that back for good", async () =>
        {
            var settings = Owner("Torvenko");
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "open Notepad\ndone"), settings);
            await rig.Say("find the page of Torvenco in my notes");
            await rig.Say("no, I said Torvenco");
            await rig.Say("find the list of Torvenco in my notes");
            Same(new[] { "find the page of Torvenko in my notes", "find the page of Torvenco in my notes", "find the list of Torvenco in my notes" }, rig.Brain.Turns.Select(t => t.Request), "requests");
        });

        await on.Story("“Habibi is Maiz, always remember that” is kept without the AI, and “tell Habibi” may go to Maiz and to nobody else", async () =>
        {
            foreach (var (opens, sent) in new[] { ("Maiz", 1), ("Quilby", 0) })
            {
                var settings = Owner("Maiz");
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => To(opens)), settings);
                await rig.Say("Habibi is Maiz, always remember that");
                Expect(rig.Brain.Turns.Count == 0 && rig.Told is [(Tell.Answer, "OK, “Habibi” is Maiz.")], $"{rig.Brain.Turns.Count} turns, told {string.Join(", ", rig.Told)}");
                Expect(settings.Known.All is [{ Name: "Maiz", Called: ["Habibi"] }], "kept: " + string.Join(", ", settings.Known.All));
                await rig.Say("tell Habibi hello on Discord");
                Expect(rig.Brain.Turns[0].Request == "tell Habibi hello on Discord" && rig.Brain.Turns[0].Text.Replace("\\", "").Contains("Habibi") && rig.Brain.Turns[0].Text.Contains("The owner calls"), rig.Brain.Turns[0].Text);
                Expect(rig.Desk.Sent.Count == sent, $"chat of {opens}: sent {string.Join(", ", rig.Desk.Sent)}");
            }
        });

        await on.Story("a nickname in a rule of before still says whom a message is for, and the rule stays as it is", async () =>
        {
            foreach (var (words, opens, sent) in new[] { ("tell Habibi hello on Discord", "Maiz", 1), ("tell Habibi hello on Discord", "Quilby", 0), ("reply to habibi hello on Discord", "Quilby", 0) })
            {
                var settings = new Settings { Rules = { "Habibi is my friend Maiz." } };
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => To(opens)), settings);
                await rig.Say(words);
                Expect(rig.Desk.Sent.Count == sent, $"“{words}”, chat of {opens}: sent {string.Join(", ", rig.Desk.Sent)}");
                Same(new[] { "Habibi is my friend Maiz." }, settings.Rules, "rules");
                Expect(settings.Known.All.All(n => n.Called.Count == 0), "written into the names, too");
            }
        });

        await on.Story("a rule of before and the list name two people for one nickname: nothing goes out to either, however it is said", async () =>
        {
            foreach (var words in new[] { "tell Habibi hello on Discord", "reply to habibi hello on Discord" })
                foreach (var opens in new[] { "Maiz", "Quilby" })
                {
                    var settings = new Settings { Rules = { "Habibi is my friend Maiz." } };
                    using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => To(opens)), settings);
                    await rig.Say("remember that Habibi is Quilby");
                    Expect(rig.Told[^1].Text.Contains("I will ask which one") && settings.Rules.Count == 1, rig.Told[^1].Text);
                    await rig.Say(words);
                    Expect(rig.Desk.Sent.Count == 0 && rig.Brain.Turns[0].Text.Contains("ask which"), $"“{words}”, chat of {opens}: sent {string.Join(", ", rig.Desk.Sent)}; {rig.Brain.Turns[0].Text}");
                }
        });

        await on.Story("a chat that is named Habibi itself is right for “tell Habibi”, whoever else is called so", async () =>
        {
            var settings = Owner(); settings.Known.Call("Maiz", "Habibi");
            using var rig = await Rig.Start(new FakeDesk(new Discord("Habibi", "Maiz")), new ScriptedBrain(_ => "click 0 \"Habibi\"\ntype \"hello\"\nkey return\ndone"), settings);
            await rig.Say("tell Habibi hello on Discord");
            Same(new[] { ("Message @Habibi", "hello") }, rig.Desk.Sent, "sent");
        });

        await on.Story("“my manager is Sara” is somebody, “my bank is Zorvia” is a fact, and each is kept once", async () =>
        {
            var settings = new Settings();
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"), settings);
            await rig.Say("remember that my manager is Sara");
            await rig.Say("remember that my bank is Zorvia");
            Expect(settings.Known.All is [{ Name: "Sara", Called: ["my manager"] }], "names: " + string.Join(", ", settings.Known.All));
            Same(new[] { "My bank is Zorvia" }, settings.Facts, "facts"); Same(Array.Empty<string>(), settings.Rules, "rules");
            await rig.Say("forget that my manager is Sara");
            Expect(settings.Known.All is [{ Name: "Sara", Called: [] }] && rig.Told[^1].Text == "OK, “my manager” is no longer Sara." && rig.Brain.Turns.Count == 0, rig.Told[^1].Text);
            // The same in a rule of before: that is for the AI, which drops it by its number.
            settings.Known.Call("Maiz", "Habibi"); settings.AddRule("Habibi is Maiz.");
            await rig.Say("forget that Habibi is Maiz");
            Expect(settings.Known.Find("Habibi").Count == 0 && rig.Brain.Turns.Count == 1, "names: " + string.Join(", ", settings.Known.All));
        });

        await on.Story("an order that ran without the AI stays as it was said, and “no, I said X” after it runs it again with that word", async () =>
        {
            static FakeDesk Tube(params string[] links) => new(new FakeWindow("Microsoft Edge", "msedge.exe", links.Select(l => new Target("link", l + " 10 minutes, 4 seconds")).Prepend(new("button", "Reload")).ToArray()) { Title = "rice - YouTube - Personal - Microsoft\u200b Edge" })
                { Page = "{\"videoRenderer\":{\"videoId\":\"abcdefghi-_\",\"title\"" };
            var desk = Tube("Rice", "Fried rice");
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"), Owner(Names));
            await rig.Say("open the first video");
            Same(new[] { "click Rice 10 minutes, 4 seconds" }, desk.Did, "steps");
            await rig.Say("play songs of Halvinda on YouTube");
            // The clock of the requests goes in steps of 16 ms, and the first one can be over before the next step.
            const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            await rig.Do(e => { var at = Environment.TickCount64; foreach (var j in (System.Collections.IEnumerable)typeof(Engine).GetField("past", All)!.GetValue(e)!) j.GetType().GetField("SpokenAt", All)!.SetValue(j, at); });
            await rig.Say("no, I said Halvenda");
            Same(new[] { "songs of Halvinda", "songs of Halvenda" }, desk.Asked, "looked up; to the AI: " + Requests(rig));
            Expect(rig.Brain.Turns.Count == 0, Requests(rig));
        });

        await on.Story("“open X, not Y” opens X and teaches the name alone, and a sentence of its own goes to the AI as it was said", async () =>
        {
            var settings = Owner();
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"I see no such page.\"\ndone"), settings);
            await rig.Say("find the page of Quilbee");
            await rig.Say("the page of Quilby, not Quilbee");
            Expect(rig.Brain.Turns[^1].Request == "find the page of Quilby" && Misheard(settings) == "Quilby: Quilbee", $"{Requests(rig)}; learnt: {Misheard(settings)}");
            await rig.Say("show Quilbo, not Quilby");
            await rig.Say("what is on my list for Sunday");
            await rig.Say("Omar is coming on Monday, not Sunday");
            Expect(Requests(rig).EndsWith("| show Quilbo, not Quilby | what is on my list for Sunday | Omar is coming on Monday, not Sunday") && Misheard(settings) == "Quilby: Quilbee", $"{Requests(rig)}; learnt: {Misheard(settings)}");
        });

        await on.Story("two hundred names and a full window: the nicknames are looked up once, and not for each control", async () =>
        {
            var settings = new Settings();
            settings.Known.Set(Enumerable.Range(0, Known.Most).Select(i => new KnownName($"Tor{(char)('a' + i % 26)}en{(char)('a' + i / 26)}ko") { Called = [$"Bud{i}", $"Pal{i}"] }));
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(async _ => { await Task.Delay(3000); return "done"; }), settings);
            await rig.Hear("tell Bud7 that I am late today and that the others may start without me");
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the first turn");
            var ms = await rig.Get(e =>
            {
                const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
                var jobs = (System.Collections.IList)typeof(Engine).GetField("jobs", inside)!.GetValue(e)!;
                var front = new Front(1, 1, 1, "WhatsApp.exe", "WhatsApp");
                var shot = new Shot(front, default, Enumerable.Range(0, 150).Select(i => new Item(new Target("text", "Line " + i), null!)).ToList(), true, 0);
                var ask = typeof(Engine).GetMethod("Stranger", inside)!;
                // The best of five: another program may take the processor once.
                return Enumerable.Range(0, 5).Min(_ => { var t = System.Diagnostics.Stopwatch.StartNew(); var who = ask.Invoke(e, [jobs[^1], "", "WhatsApp", front, null, null, shot, false]); Expect(who is not null, "nobody"); return t.Elapsed.TotalMilliseconds; });
            });
            Console.WriteLine($"     {ms:0.0} ms with {Known.Most} names and 150 controls");
            // 30 to 36 ms, and 500 when each control looked the nicknames up again. The room is for a busy PC.
            Expect(ms < 150, $"{ms:0.0} ms");
        });

        await on.Story("two who are called the same: nothing goes out, and a film sets no name", async () =>
        {
            var settings = Owner("Maiz", "Quilby");
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => To("Maiz")), settings);
            await rig.Say("remember that Habibi is Maiz");
            await rig.Say("remember that Habibi is Quilby");
            Expect(rig.Told[^1].Text.Contains("I will ask which one"), rig.Told[^1].Text);
            await rig.Say("tell Habibi hello on Discord");
            Expect(rig.Desk.Sent.Count == 0 && rig.Brain.Turns[0].Text.Contains("ask which"), $"sent {string.Join(", ", rig.Desk.Sent)}; {rig.Brain.Turns[0].Text}");
            await rig.Do(e => e.Nearby = Nearby.Sound);
            await rig.Say("remember that Boss is Torvenko", openMic: true);
            Expect(settings.Known.Find("Boss").Count == 0, "a film set a name");
        });

        await on.Story("a plan from before the last word is still the plan when a name in it is put right", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"), Owner("Torvenko"));
            await rig.Do(e => { e.Voice(false, true); e.Early("Onyx, find the page of Torvenco in my notes"); });
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the plan");
            await rig.Do(e => e.Heard("Onyx, find the page of Torvenco in my notes", openMic: true));
            await rig.Idle();
            Expect(LogRows.All()[^1]["early"].GetString() == "used" && rig.Brain.Turns.Count == 1, string.Join(", ", LogRows.All()[^1]));
        });
    }

    private static async Task Hand(Headless on)
    {
        await on.Story("a click on the words stops the request, Enter runs what they became, and it is learnt", async () =>
        {
            var settings = Owner();
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(async t => { if (t.Request.Contains("Dorvenka")) await Task.Delay(1500); return "open Notepad\ndone"; }), settings);
            await rig.Hear("find the page of Dorvenka in my notes");
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the first turn");
            var words = await rig.Get(e => e.Edit());
            Expect(words == "find the page of Dorvenka in my notes" && !await rig.Get(e => e.Running), $"to edit: {words}");
            await rig.Do(e => e.Edited("find the page of Torvenko in my notes"));
            await rig.Idle();
            Expect(Requests(rig).EndsWith("| find the page of Torvenko in my notes") && Misheard(settings) == "Torvenko: Dorvenka", $"{Requests(rig)}; learnt: {Misheard(settings)}");
        });

        await on.Story("words changed by hand after a message went out send nothing a second time", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(async t =>
            {
                if (t.N == 1) return "open Discord\nclick 0 \"Quilby\"\ntype 0 \"Message @Quilby\" \"hello\"\nkey return\nlook";
                if (t.N == 2) await Task.Delay(1500);
                return "say \"It went to Quilby already.\"\ndone";
            }), Owner("Quilby"));
            await rig.Hear("tell Quilby hello on Discord");
            await rig.Until(_ => rig.Brain.Turns.Count == 2, "the second turn");
            await rig.Get(e => e.Edit());
            await rig.Do(e => e.Edited("tell Quilbo hello on Discord"));
            await rig.Idle();
            Expect(rig.Desk.Sent.Count == 1 && rig.Brain.Turns[^1].Text.Contains("No, I said tell Quilbo hello on Discord"), $"sent {string.Join(", ", rig.Desk.Sent)}; {rig.Brain.Turns[^1].Text}");
        });

        await on.Story("another request in the box is a request of its own, and typed names stay as typed", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"), Owner("Torvenko"));
            await rig.Do(e => e.Edited("find the page of Torvenco in my notes"));
            await rig.Idle();
            Same(new[] { "find the page of Torvenco in my notes" }, rig.Brain.Turns.Select(t => t.Request), "request");
        });

        await on.Story("the pill: while the request thinks a click on the owner's words opens them in the box, and Enter there runs them", () => DesktopChecks.OutOfSight(() =>
        {
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            var asked = new List<string>();
            var engine = new Engine(Owner(), Desk(), _ => new ScriptedBrain(async t => { asked.Add(t.Request); await Task.Delay(1500); return "say \"Found it.\"\ndone"; }).Brains());
            var (o, box) = (new Overlay { Announce = _ => { } }, new AskBox());
            // As in Program.cs.
            box.Sent += (text, _) => { box.Hide(); engine.Edited(text); };
            box.Dropped += engine.Unedited;
            o.Change = () => { if (engine.Edit() is { } words) box.Open(0, words); };
            engine.Changed += () => o.Show(engine);
            var (frame, failed) = (new DispatcherFrame(), (Exception?)null);
            ui.BeginInvoke(async () =>
            {
                try
                {
                    async Task Until(Func<bool> done, string what) { for (var n = 0; n < 250 && !done(); n++) await Task.Delay(20); Expect(done(), what + "; the pill says " + engine.Status); }
                    await engine.StartAsync();
                    engine.BeginListening(); engine.Hearing("find the page of Dorvenka in my notes");
                    await Task.Delay(200);
                    Expect(o.Words is null, "words that are not over take clicks");
                    engine.Heard("find the page of Dorvenka in my notes");
                    await Until(() => o.Words is { IsVisible: true }, "the words take no click");
                    PostMessageW(new WindowInteropHelper(o.Words!).Handle, 0x0201, 1, 0);
                    await Until(() => box.IsVisible, "no box");
                    var text = (TextBox)typeof(AskBox).GetField("box", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(box)!;
                    Expect(text.Text == "find the page of Dorvenka in my notes" && !engine.Running, $"in the box: {text.Text}");
                    text.Text = "find the page of Torvenko in my notes";
                    text.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(text)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
                    await Until(() => !engine.Running && asked.Count == 2, "it does not run");
                    Expect(asked[1] == "find the page of Torvenko in my notes", string.Join(" | ", asked));
                    // Escape leaves nothing behind: what is typed later is a request of its own, and what was typed for itself stays a draft.
                    void Press(Key key) => text.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(text)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
                    object? Edited() => typeof(Engine).GetField("edited", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(engine);
                    engine.Heard("find the page of Velmorra in my notes");
                    await Until(() => engine.Running, "it does not begin");
                    o.Change!();
                    Expect(box.IsVisible && text.Text.Contains("Velmorra") && Edited() is not null, "in the box: " + text.Text);
                    Press(Key.Escape);
                    Expect(!box.IsVisible && text.Text == "" && Edited() is null, $"after Escape: “{text.Text}”, {(Edited() is null ? "forgotten" : "still being changed")}");
                    box.Open(0); text.Text = "a draft"; Press(Key.Escape); box.Open(0);
                    Expect(text.Text == "a draft", "the draft is gone"); Press(Key.Escape);
                    await Until(() => o.Words is { IsVisible: false }, "the words of a request that is over still take clicks");
                }
                catch (Exception e) { failed = e; }
                finally { frame.Continue = false; }
            });
            try { Dispatcher.PushFrame(frame); }
            finally { engine.Shutdown(); o.Words?.Close(); o.Press?.Close(); box.Close(); o.Stage.Close(); o.Bar.Close(); ui.InvokeShutdown(); }
            if (failed is not null) throw new Unexpected(failed.ToString());
        }, wpf: true));
    }

    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, int message, nint w, nint l);
}
