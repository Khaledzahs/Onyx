using System.Diagnostics;
using System.Reflection;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What begins before the last word: one app, and a plan of which nothing runs until the request has begun with exactly its words.</summary>
internal sealed class EarlyChecks : ICheck
{
    public string Name => "early";

    private const string Tell = "open Discord and tell Maiz I am late";
    private const string Send = "type 2 \"I am late\"\nkey return\ndone";

    /// <summary>Notepad in front. Discord with the chat, and apps that open early only under some conditions, or never.</summary>
    private static FakeDesk Desk() => new(new("Notepad", "notepad.exe", new Target("textarea", "Text editor")), FakeWindow.Discord("Maiz"), new("Steam", "steam.exe", new Target("link", "Store")),
        new("Paint", "mspaint.exe", new Target("button", "New")), new("Paint 3D", "paint3d.exe", new Target("button", "New")), new("PowerShell", "powershell.exe", new Target("textarea", "Console")));

    /// <summary>A reading while the owner still talks.</summary>
    private static Task Talks(Rig rig, string words) => rig.Do(e => { e.Voice(true, true); e.Hearing("Onyx, " + words); e.Early("Onyx, " + words); });
    /// <summary>A reading at a pause that may be the end. With the name, because only then a plan goes out in hands-free.</summary>
    private static Task Rests(Rig rig, string words) => rig.Do(e => { e.Voice(false, true); e.Hearing("Onyx, " + words); e.Early("Onyx, " + words); });
    /// <summary>The final words of hands-free, in the order in which <see cref="OpenMic"/> gives them.</summary>
    private static async Task Ends(Rig rig, string words)
    {
        await rig.Do(e => { e.Heard("Onyx, " + words, openMic: true); e.Voice(false, false); });
        await rig.Idle();
    }
    private static Task Planned(Rig rig, int turns = 1) => rig.Until(_ => rig.Brain.Turns.Count >= turns, $"plan {turns}");
    /// <summary>Longer than a scan, a look around and a plan take here, so what has not begun by then never will.</summary>
    private static Task Waits() => Task.Delay(500);
    private static void Count(int want, int got, string what) => Expect(want == got, $"{what}: {got}, not {want}");
    /// <summary>Another job has the floor. The result gives it back.</summary>
    private static async Task<Func<Task>> Busy(Rig rig)
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        object? Call(Engine e, string name, params object?[] with) => typeof(Engine).GetMethod(name, All)!.Invoke(e, with);
        var job = Activator.CreateInstance(typeof(Engine).GetNestedType("Job", All)!, All, null, new object[] { 99, new Said("another job") }, null);
        var pass = await await rig.Get(e => (Task<Pass>)Call(e, "Floor", job, (nint)0, CancellationToken.None, null)!);
        return () => rig.Do(e => Call(e, "Free", pass));
    }
    /// <summary>What the last row says about the plan of its request.</summary>
    private static void Row(string early, string? why, string what) =>
        Expect(LogRows.All()[^1] is var row && row.TryGetValue("early_why", out var said) && row["early"].GetString() == early && said.GetString() == why, $"{what}: not {early}, {why}: {string.Join(", ", LogRows.All()[^1])}");
    private static int Opened(Rig rig, string app) => rig.Desk.Did.Count(d => d == "open " + app);

    public async Task Run(Headless on, string folder)
    {
        await on.Story("open Discord and tell Maiz: open before the last word, planned on its screen, one AI round", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => Send));
            await Talks(rig, "open Discord");
            Same(Array.Empty<string>(), rig.Desk.Did, "opened before more words followed");
            await Talks(rig, "open Discord and tell");
            Same(new[] { "open Discord" }, rig.Desk.Did, "while the owner talks");
            await Rests(rig, Tell);
            await Planned(rig); await Waits();
            Same(new[] { "open Discord" }, rig.Desk.Did, "before the last word is known");
            await rig.Do(e => e.Heard("Onyx, " + Tell, openMic: true, times: new Times(Stopwatch.GetTimestamp(), null, null, null, null, true)));
            await rig.Idle();
            Same(new[] { "open Discord", "click Message @Maiz", "type I am late", "key return" }, rig.Desk.Did, "steps");
            Same(new[] { ("Message @Maiz", "I am late") }, rig.Desk.Sent, "sent");
            Expect(rig.Brain.Turns is [var turn] && turn.In("Discord") && turn.Has("opened discord") && turn.Request == Tell, "turns: " + string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text)));
            var row = LogRows.All()[^1];
            Expect(row["early"].GetString() == "used" && row["opened_early"].GetBoolean() && row.Number("first_action_ms") < 0 && row.Number("rounds") == 1, "row: " + string.Join(", ", row));
        });

        await on.Story("other final words: no step of the guess runs, and the free session answers", async () =>
        {
            var brain = new ScriptedBrain(t => t.Request.EndsWith("lunch", StringComparison.Ordinal) ? "type 2 \"late for lunch\"\nkey return\ndone" : Send);
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), brain);
            await Rests(rig, "tell Maiz I am late");
            await Planned(rig);
            // The guess is still being written, and only two sessions are free.
            brain.Idle = brain.Quick(3).Idle = brain.Quick(4).Idle = false;
            // The owner goes on. Another guess would leave no session free for the request.
            await Talks(rig, "tell Maiz I am late for");
            await Rests(rig, "tell Maiz I am late for lunch today"); await Waits();
            Count(1, brain.Turns.Count, "plans while one is being written");
            await Ends(rig, "tell Maiz I am late for lunch");
            Same(new[] { ("Message @Maiz", "late for lunch") }, rig.Desk.Sent, "sent");
            Same(new[] { "click Message @Maiz", "type late for lunch", "key return" }, rig.Desk.Did, "steps");
            Same(new[] { "fast", "spare" }, brain.Sessions, "sessions");
            Row("dropped", "no_session", "the row");
        });

        await on.Story("other words while the first plan is still being written get a plan of their own, with three sessions free", async () =>
        {
            var old = new TaskCompletionSource<string>();
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(t => t.Request.EndsWith("late", StringComparison.Ordinal) ? old.Task : Task.FromResult("type 2 \"late for lunch\"\nkey return\ndone")));
            await Rests(rig, "tell Maiz I am late");
            await Planned(rig);
            rig.Brain.Idle = false;
            await Rests(rig, "tell Maiz I am late for lunch");
            await rig.Until(_ => rig.Brain.Sessions.Count == 2, "a second plan");
            // Both are being written. A third would be too many.
            rig.Brain.Spare.Idle = false;
            await Rests(rig, "tell Maiz I am late for lunch today"); await Waits();
            Count(2, rig.Brain.Sessions.Count, "plans at the same time");
            await Rests(rig, "tell Maiz I am late for lunch");
            await Ends(rig, "tell Maiz I am late for lunch");
            old.SetResult(Send); await Waits();
            Same(new[] { ("Message @Maiz", "late for lunch") }, rig.Desk.Sent, "sent");
            Same(new[] { "fast", "spare" }, rig.Brain.Sessions, "sessions");
            Row("used", null, "the row");
        });

        await on.Story("a plan also for words that Onyx knows and still has to ask the AI about, and none for those that run without it", async () =>
        {
            foreach (var (words, plan, did, turns) in new[]
            {
                ("open disc", "open Discord\ndone", "open Discord", 1), ("click Sara", "click 1 \"Maiz\"\ndone", "click Maiz see you at seven 12:30", 1),
                ("scroll down", "", "", 0), ("open Discord", "", "", 0), ("click Maiz see you at seven 12:30", "", "", 0),
            })
            {
                using var rig = await Rig.Start(words.StartsWith("open", StringComparison.Ordinal) ? Desk() : new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(_ => plan));
                await Rests(rig, words);
                if (turns > 0) await Planned(rig); else await Waits();
                Count(turns, rig.Brain.Turns.Count, $"plans for “{words}”");
                Same(Array.Empty<string>(), rig.Desk.Did, $"before the end of “{words}”");
                await Ends(rig, words);
                Count(turns, rig.Brain.Turns.Count, $"AI rounds for “{words}”");
                Expect(rig.Desk.Did is [var one] && (did.Length == 0 || one == did), $"“{words}”: {string.Join(", ", rig.Desk.Did)}");
                Row(turns > 0 ? "used" : "none", turns > 0 ? null : "known", $"“{words}”");
            }
        });

        await on.Story("a sentence that is plainly not over gets one plan during the long pause; with more words no step of it runs", async () =>
        {
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.Request.EndsWith("to", StringComparison.Ordinal) ? "type 2 \"to\"\nkey return\ndone" : Send)))
            {
                await Talks(rig, "open Discord and tell"); await Rests(rig, "open Discord and tell Maiz to");
                await Planned(rig); await Waits();
                Count(1, rig.Brain.Turns.Count, "plans in the long pause");
                await Talks(rig, "open Discord and tell Maiz to wait for");
                await Rests(rig, "open Discord and tell Maiz to wait for"); await Waits();
                Count(1, rig.Brain.Turns.Count, "plans in the second long pause");
                await Talks(rig, Tell);
                await Ends(rig, Tell);
                Same(new[] { ("Message @Maiz", "I am late") }, rig.Desk.Sent, "sent");
                Row("dropped", "pause", "the row");
            }
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.Request == "type hello to" ? "type 1 \"hello to\"\ndone" : "type 1 \"hello to all\"\ndone")))
            {
                // A breath is no pause. Its plan would take the session that the whole sentence needs.
                await Rests(rig, "type hello to"); await Task.Delay(100); await Talks(rig, "type hello to"); await Waits();
                Count(0, rig.Brain.Turns.Count, "plans for a breath");
                await Rests(rig, "type hello to"); await Planned(rig);
                await Talks(rig, "type hello to all"); await Ends(rig, "type hello to all");
                Row("dropped", "words_changed", "the row");
                Expect(rig.Desk.Did.Count(d => d.StartsWith("type", StringComparison.Ordinal)) == 1 && rig.Desk.Did.Contains("type hello to all"), "steps: " + string.Join(", ", rig.Desk.Did));
                // The same words after all.
                await Rests(rig, "type hello to"); await Planned(rig, 3); await Ends(rig, "type hello to");
                Count(3, rig.Brain.Turns.Count, "AI rounds"); Row("used", null, "the same words after all");
            }
        });

        await on.Story("the log says why a request had no plan, and when its plan left", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done") { FirstByteMs = 7, Thought = true });
            await rig.Say("write a poem");
            Row("none", "unasked", "a request without a pause");
            Expect(LogRows.All()[^1].Number("first_byte_ms") == 7 && LogRows.All()[^1]["thought"].GetBoolean(), "the AI's first byte is not in the row");
            await Rests(rig, "what is in the left window"); await Waits(); await Ends(rig, "what is in the left window");
            Row("none", "place", "words about a place");
            await Rests(rig, "write a poem"); await Planned(rig, 3);
            await rig.Do(e => e.Touched(false));
            await Ends(rig, "write a poem");
            Row("dropped", "touched", "after the owner's hand");
            for (int n = 0; n < 4; n++) { await Rests(rig, "write a poem about " + n); await Waits(); }
            await Ends(rig, "write a poem about 3");
            Row("dropped", "cap", "a fourth plan");
            await Rests(rig, "write a poem"); await Planned(rig, 9);
            var last = Stopwatch.GetTimestamp();
            await rig.Do(e => { e.Heard("Onyx, write a poem", openMic: true, times: new Times(last - LogRows.Ticks(900), null, null, null, last, true)); e.Voice(false, false); });
            await rig.Idle();
            var row = LogRows.All()[^1];
            Expect(row["early"].GetString() == "used" && row.Number("plan_ms") is > 0 and <= 900 && row["first_byte_ms"].ValueKind == System.Text.Json.JsonValueKind.Null && row["thought"].ValueKind == System.Text.Json.JsonValueKind.Null, "row: " + string.Join(", ", row));
        });

        await on.Story("a long line counts as an answer while it grows, and the pill says so; thinking does not", async () =>
        {
            var text = string.Concat(Enumerable.Repeat("rain and snow ", 22));
            var limits = Rig.Small with { NoAnswerMs = 2500 };
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.N == 1 ? $"type 1 \"{text}\"\ndone" : $"note \"{text}\"\ndone") { LetterMs = 15 }, limits: limits))
            {
                await rig.Say("write a poem");
                Expect(rig.Desk.Did.Any(d => d.StartsWith("type rain", StringComparison.Ordinal)) && rig.Told.All(t => t.Kind != Onyx.App.Tell.Failure), $"steps: {string.Join(", ", rig.Desk.Did)}; told: {string.Join(", ", rig.Told)}");
                Expect(rig.Shown.Count(s => s.StartsWith("Writing, ", StringComparison.Ordinal)) >= 3, "the pill: " + string.Join(" | ", rig.Shown));
                // Also when the plan was asked for before the last word.
                var shown = rig.Shown.Count;
                await Rests(rig, "write about rain"); await rig.Until(_ => rig.Brain.Turns.Count == 2, "the plan");
                await Ends(rig, "write about rain");
                Row("used", null, "the row");
                Expect(rig.Shown.Skip(shown).Count(s => s.StartsWith("Writing, ", StringComparison.Ordinal)) >= 3, "the pill with an early plan: " + string.Join(" | ", rig.Shown.Skip(shown)));
                await rig.Say("write another one");
                Expect(!rig.Lines.Concat(rig.Shown.TakeLast(1)).Any(s => s.StartsWith("Writing", StringComparison.Ordinal)), "the pill at the end: " + string.Join(" | ", rig.Shown));
            }
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(async _ => { await Task.Delay(5000); return "done"; }), limits: limits))
            {
                await rig.Say("write a poem");
                Expect(rig.Told is [(Onyx.App.Tell.Failure, "No answer")], "told: " + string.Join(", ", rig.Told));
            }
        });

        await on.Story("a plan that types, clicks, sends, closes and deletes does nothing before the words are final, or without them", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(_ => "click 1 \"Maiz\"\ntype 2 \"hi\"\nkey return\nkey ctrl+w\nkey delete\nopen Discord\nweb google hi\nscroll down 5\ndone"));
            await Rests(rig, "clean up my chat with Maiz");
            await Planned(rig); await Waits();
            // For nobody after all, such as a voice in the room.
            await rig.Do(e => e.Voice(false, false)); await Waits();
            Same(Array.Empty<string>(), rig.Desk.Did, "steps");
            Expect(!await rig.Get(e => e.Running), "a request runs");
        });

        // The owner asked for it on 26 Dec. Before that nothing opened there before the last word.
        await on.Story("in a call and over a film a request with the name opens its app before its last word, and nothing else", async () =>
        {
            foreach (var near in new[] { Nearby.Call, Nearby.Sound })
            {
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => Send));
                await rig.Do(e => e.Nearby = near);
                await Talks(rig, "open Discord and"); await Talks(rig, "open Discord and tell Maiz"); await Rests(rig, Tell); await Waits();
                Same(new[] { "open Discord" }, rig.Desk.Did, $"before the last word, {near}");
            }
        });

        await on.Story("no camera, recorder, meeting, remote control, installer or console opens before the last word", async () =>
        {
            var desk = new FakeDesk(new("Notepad", "notepad.exe", new Target("textarea", "Text editor")), new("Camera", "WindowsCamera.exe", new Target("button", "Take photo")),
                new("Sound Recorder", "SoundRec.exe", new Target("button", "Record")), new("Zoom", "Zoom.exe", new Target("button", "Join")), new("AnyDesk", "AnyDesk.exe", new Target("button", "Connect")),
                new("Uninstall Paint", "unins000.exe", new Target("button", "Uninstall")), new("Terminal", "WindowsTerminal.exe", new Target("textarea", "Console")), new("Paint", "mspaint.exe", new Target("button", "New")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            foreach (var app in new[] { "Camera", "Sound Recorder", "Zoom", "AnyDesk", "Uninstall Paint", "Terminal" })
            {
                await Talks(rig, $"open {app} and"); await Talks(rig, $"open {app} and then"); await Waits();
                Same(Array.Empty<string>(), rig.Desk.Did, app);
                await rig.Do(e => e.Voice(false, false));
            }
            await Talks(rig, "open Paint and draw"); await Waits();
            Same(new[] { "open Paint" }, rig.Desk.Did, "an ordinary app");
        });

        await on.Story("he holds a key down while he speaks: nothing opens, and his window stays in front", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
            var held = rig.Desk.Hands.Hold(700);
            // The key was before the words, so it is no touch since he began to speak.
            await Talks(rig, "open Discord and"); await Talks(rig, "open Discord and tell"); await Task.Delay(300);
            Same(Array.Empty<string>(), rig.Desk.Did, "opened while a key is down");
            Expect(rig.Desk.Front?.Name == "Notepad", "in front: " + rig.Desk.Front?.Name);
            await held;
        });

        await on.Story("an app that waits behind a running step does not open once the words take it back", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
            var free = await Busy(rig);
            await Talks(rig, "open Discord and"); await Talks(rig, "open Discord and no wait, forget it");
            await free(); await Waits();
            Same(Array.Empty<string>(), rig.Desk.Did, "opened after it was taken back");
        });

        await on.Story("at most three plans for one request, none twice for the same words, and none without use", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
            foreach (var words in new[] { "scroll down", "right click this", "stop", "what is in the left window" })
            {
                await Rests(rig, words); await Waits();
                Count(0, rig.Brain.Turns.Count, $"plans for “{words}”");
            }
            await Talks(rig, "Onyx, write a poem"); await Waits();
            Count(0, rig.Brain.Turns.Count, "plans while the owner talks");
            var others = Enumerable.Range(1, Pool.Quick - 1).Select(rig.Brain.Quick).ToList();
            foreach (var other in others) other.Idle = false;
            await Rests(rig, "write a poem"); await Waits();
            Count(0, rig.Brain.Turns.Count, "plans while the other sessions are busy");
            foreach (var other in others) other.Idle = true;
            foreach (var (words, turns) in new[] { ("write a long poem", 1), ("write a long poem", 1), ("write a long poem about rain", 2), ("write a long poem about rain and snow", 3) })
            {
                await Talks(rig, words); await Rests(rig, words); await Planned(rig, turns); await Waits();
                Count(turns, rig.Brain.Turns.Count, "plans after “" + words + "”");
            }
            await Rests(rig, "write a long poem about rain and snow and ice"); await Waits();
            Count(3, rig.Brain.Turns.Count, "plans");
        });

        await on.Story("not opened early: a refusal, a question, a longer name, no exact app, a console, a name with more in it", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
            rig.Desk.Loose.Add("Steam");
            foreach (var words in new[]
            {
                "don't open Discord and", "should I open Discord and write", "I told him to open Discord and wait", "open Discord, no, open Notepad", "open Discord? and then", "open Paint and",
                "open Steam and check", "open PowerShell and run", "open Discord settings and turn", "open Word and write", "close Discord and open",
            })
            {
                await Talks(rig, words);
                Same(Array.Empty<string>(), rig.Desk.Did, words);
                await rig.Do(e => e.Voice(false, false));
            }
            await Talks(rig, "open Paint and draw");
            Same(new[] { "open Paint" }, rig.Desk.Did, "a whole word after a name that could have been longer");
        });

        await on.Story("the owner changes their mind after the app: the AI knows it is open, and the other app opens", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.In("Steam") ? "done" : "open Steam\ndone"));
            await Talks(rig, "open Discord and");
            await Talks(rig, "open Discord and no, open");
            await Ends(rig, "open Discord and no, open Steam instead");
            Same(new[] { "open Discord", "open Steam" }, rig.Desk.Did, "opened");
            Expect(rig.Brain.Turns[0].Has("opened discord"), "the AI does not know: " + rig.Brain.Turns[0].Text);
        });

        await on.Story("one app for each sentence, and never the same one twice", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "open Discord\nclick 1 \"Maiz\"\ndone"));
            foreach (var words in new[] { "open Discord and", "open Discord and open", "open Steam and open", "open Discord and open Maiz" }) await Talks(rig, words);
            await Ends(rig, "open Discord and open Maiz");
            Same(new[] { "open Discord", "click Maiz see you at seven 12:30" }, rig.Desk.Did, "steps");
            // The next sentence is another request.
            await rig.Do(e => rig.Desk.Raise((nint)rig.Desk.Apps["Notepad"].Id));
            await Talks(rig, "open Discord and open");
            Count(2, Opened(rig, "Discord"), "opened by the next sentence");
        });

        await on.Story("nothing begins early while a request runs or a question is open", async () =>
        {
            var gate = new TaskCompletionSource();
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(async t => { if (t.N == 1) await gate.Task; return t.N == 1 ? "ask \"Which one?\"" : "done"; }));
            await rig.Do(e => e.Heard("write a poem", openMic: true));
            await Planned(rig);
            await Talks(rig, "open Discord and tell"); await Rests(rig, Tell); await Waits();
            Same(Array.Empty<string>(), rig.Desk.Did, "opened while a request runs");
            gate.SetResult();
            await rig.Idle();
            Expect(await rig.Get(e => e.Question is not null), "no question is open");
            await rig.Do(e => e.Voice(false, false));
            await Talks(rig, "open Discord and tell"); await Rests(rig, Tell); await Waits();
            Same(Array.Empty<string>(), rig.Desk.Did, "opened while a question is open");
            Count(1, rig.Brain.Turns.Count, "turns");
        });

        await on.Story("beside a running request the next one is thought about on another session, and nothing is done to the PC", async () =>
        {
            var gate = new TaskCompletionSource();
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(async t => { if (t.Request == "write a poem") await gate.Task; return t.Request == "write a poem" ? "done" : Send; }));
            await rig.Do(e => e.Heard("write a poem", openMic: true));
            await Planned(rig);
            rig.Brain.Idle = false;
            await Rests(rig, "tell Maiz I am late");
            await rig.Until(_ => rig.Brain.Sessions.Count == 2, "the plan"); await Waits();
            Same(new[] { "fast", "spare" }, rig.Brain.Sessions, "sessions");
            Same(Array.Empty<string>(), rig.Desk.Did, "steps while the first one runs");
            gate.SetResult();
            await rig.Idle();
            await Ends(rig, "tell Maiz I am late");
            Count(1, rig.Desk.Sent.Count, "sent"); Count(2, rig.Brain.Sessions.Count, "AI rounds");
            Same("used", LogRows.All()[^1]["early"].GetString()!, "early");
        });

        await on.Story("an app opens early only once the floor is given, and a request that begins before that opens it itself", async () =>
        {
            static string Plan(Turn t) => t.In("Discord") ? Send : "open Discord\nlook";
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(Plan)))
            {
                var give = await Busy(rig);
                await Talks(rig, "open Discord and tell"); await Rests(rig, Tell); await Waits();
                Same(Array.Empty<string>(), rig.Desk.Did, "while another job has the floor");
                Count(0, rig.Brain.Turns.Count, "plans for a screen that is not there yet");
                await give();
                await Planned(rig);
                Same(new[] { "open Discord" }, rig.Desk.Did, "with the floor");
                await Ends(rig, Tell);
                Count(1, rig.Desk.Sent.Count, "sent"); Count(1, rig.Brain.Turns.Count, "AI rounds");
                // It was given back.
                await (await Busy(rig).WaitAsync(TimeSpan.FromSeconds(2)))();
            }
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(Plan)))
            {
                var give = await Busy(rig);
                await Talks(rig, "open Discord and tell");
                await rig.Do(e => { e.Heard("Onyx, " + Tell, openMic: true); e.Voice(false, false); });
                await Waits();
                Same(Array.Empty<string>(), rig.Desk.Did, "while another job has the floor");
                await give(); await rig.Idle();
                Count(1, rig.Desk.Sent.Count, "sent without the head start");
                await Waits();
                Count(1, Opened(rig, "Discord"), "opened");
                Expect(!LogRows.All()[^1]["opened_early"].GetBoolean(), "the log says that it opened early");
            }
            // The owner takes the mouse while it waits.
            using (var rig = await Rig.Start(Desk(), new ScriptedBrain(Plan)))
            {
                var give = await Busy(rig);
                await Talks(rig, "open Discord and tell");
                await rig.Do(e => e.Touched(false));
                await give(); await Waits();
                Same(Array.Empty<string>(), rig.Desk.Did, "after the owner used the mouse");
            }
        });

        await on.Story("words for the running request open nothing after it, nor do words that may answer its question", async () =>
        {
            foreach (var asks in new[] { false, true })
            {
                var gate = new TaskCompletionSource();
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(async t => { if (t.N == 1) await gate.Task; return asks ? "ask \"Which one?\"" : "done"; }));
                await rig.Do(e => e.Heard("write a poem"));
                await Planned(rig);
                await rig.Do(e => { e.BeginListening(); e.Voice(true, true); e.Early("open Discord and tell"); if (!asks) e.Heard(Tell); });
                // The second request reads the screen itself, for the one that runs may have changed it. Only then is the first let go: after it the main session would be free.
                if (!asks) await rig.Until(_ => rig.Brain.Spare.Turns.Count == 1, "the second request on another session");
                gate.SetResult();
                await rig.Idle(); await Waits();
                Same(Array.Empty<string>(), rig.Desk.Did, $"opened, question {asks}");
                var spare = rig.Brain.Spare.Turns;
                Expect(asks ? await rig.Get(e => e.Question is not null) : spare.Count == 1 && spare[0].Has(Tell),
                    $"the words did not begin a request of their own, or no question is open: main [{string.Join(" | ", rig.Brain.Turns.Select(t => t.Request))}], spare [{string.Join(" | ", spare.Select(t => t.Request))}]");
            }
        });

        await on.Story("the owner's mouse: nothing comes in front of busy hands, and a plan for the screen before a click is not used", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.N == 1 ? "type 1 \"old\"\ndone" : "done"));
            await rig.Do(e => e.Voice(true, false));
            await rig.Do(e => e.Touched(false));
            await Talks(rig, "open Discord and tell"); await Rests(rig, Tell); await Waits();
            Same(Array.Empty<string>(), rig.Desk.Did, "opened over the owner's hands");
            Count(0, rig.Brain.Turns.Count, "plans");
            await rig.Do(e => e.Voice(false, false));
            await Rests(rig, "write a poem"); await Planned(rig);
            await rig.Do(e => e.Touched(false));
            await Ends(rig, "write a poem");
            Same(Array.Empty<string>(), rig.Desk.Did, "steps of the plan from before the click");
            Count(2, rig.Brain.Turns.Count, "turns");
        });

        await on.Story("a touch after the app opened early counts as after any other step: hands first, and the AI hears of it", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => Send));
            // The first second of an engine counts as hands at work by itself.
            await Task.Delay(1100);
            await Talks(rig, "open Discord and tell");
            await rig.Do(e => { e.Touched(false); e.Heard("Onyx, " + Tell, openMic: true); e.Voice(false, false); });
            await Waits();
            Same(new[] { "open Discord" }, rig.Desk.Did, "while the owner's hands work");
            Count(0, rig.Brain.Turns.Count, "turns for a screen that the owner is changing");
            await rig.Idle();
            Count(1, rig.Desk.Sent.Count, "sent");
            Expect(rig.Brain.Turns is [var turn] && turn.Has("the owner used the mouse or keyboard"), "turns: " + string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text)));
        });

        await on.Story("a stop, a correction or more words after the final ones: no step of the early plan sends the old message", async () =>
        {
            foreach (var more in new[] { "stop", "no, tell Sara", "Onyx, and tell him to bring milk" })
            {
                var plan = new TaskCompletionSource<string>();
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.N == 1 ? plan.Task : Task.FromResult("done")));
                await Rests(rig, "tell Maiz I am late");
                await Planned(rig);
                await rig.Do(e => e.Heard("Onyx, tell Maiz I am late", openMic: true));
                await Waits();
                await rig.Do(e => e.Heard(more, openMic: true));
                plan.SetResult("open \"Discord\"\n" + Send);
                await rig.Idle();
                Count(0, rig.Desk.Sent.Count, $"sent after “{more}”");
                // Added words are no reason to wait with a step that sends nothing.
                Expect(rig.Desk.Did.Contains("open Discord") == more.StartsWith("Onyx", StringComparison.Ordinal), $"after “{more}”: {string.Join(", ", rig.Desk.Did)}");
                Same("used", LogRows.All()[^1]["early"].GetString()!, "early");
                Expect(more == "stop" || rig.Brain.Turns[^1].Has(OpenTalk.Direct(more) ?? more), $"the AI did not read “{more}”");
            }
        });

        await on.Story("words that came to nothing leave nothing for the next request", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
            foreach (var end in new Action<Engine>[] { e => e.Voice(false, false), e => e.EndListening(null), e => e.Stop(), e => e.BeginListening() })
            {
                var turns = rig.Brain.Turns.Count;
                await rig.Do(e => rig.Desk.Raise((nint)rig.Desk.Apps["Notepad"].Id));
                await Talks(rig, "open Discord and write"); await Rests(rig, "open Discord and write a poem");
                await Planned(rig, turns + 1);
                await rig.Do(end);
                await Ends(rig, "open Discord and write a poem");
                Count(turns + 2, rig.Brain.Turns.Count, "turns");
                Expect(!rig.Brain.Turns[^1].Has("opened discord") && !LogRows.All()[^1]["opened_early"].GetBoolean(), "the next request took over an app that was not opened for it");
            }
        });

        await on.Story("an app that does not come is told to the AI, and the request goes on", async () =>
        {
            var desk = Desk();
            desk.On = did => { if (did == "open Discord" && desk.Did.Count == 1) { desk.Now = desk.Apps["Notepad"]; throw new Miss("Discord is not in front yet. It may still be starting."); } };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.In("Discord") ? Send : "open Discord\nlook"));
            await Talks(rig, "open Discord and tell"); await Rests(rig, Tell); await Waits();
            Count(0, rig.Brain.Turns.Count, "plans for a screen that did not come");
            await Ends(rig, Tell);
            Count(1, rig.Desk.Sent.Count, "sent");
            Expect(rig.Brain.Turns[0].Has("failed, try another way: Discord is not in front yet") && !LogRows.All()[^1]["opened_early"].GetBoolean(), "the AI does not know: " + rig.Brain.Turns[0].Text);
        });

        await on.Story("a plan goes out early with the talk key, after the name, and when nobody else can be heard; else no app opens and the AI hears nothing before the end", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(t => t.In("Discord") ? Send : "open Discord\nlook"));
            await rig.Do(e => { e.Voice(true, true); e.Early("open Discord and tell"); e.Voice(false, true); e.Early(Tell); }); await Waits();
            Same(Array.Empty<string>(), rig.Desk.Did, "with others in the room");
            Count(0, rig.Brain.Turns.Count, "plans with others in the room");
            await rig.Do(e => e.Voice(false, false));
            await Talks(rig, "open Discord and tell"); await Rests(rig, Tell); await Planned(rig); await Ends(rig, Tell);
            Count(1, rig.Desk.Sent.Count, "sent"); Count(1, rig.Brain.Turns.Count, "AI rounds");
            await rig.Do(e => { e.BeginListening(); e.Voice(true, true); e.Voice(false, true); e.Early("tell Maiz I am late"); });
            await Planned(rig, 2);
            await rig.Do(e => e.Heard("tell Maiz I am late"));
            await rig.Idle();
            Count(2, rig.Desk.Sent.Count, "sent with the talk key"); Count(2, rig.Brain.Turns.Count, "AI rounds with the talk key");
            Same("used", LogRows.All()[^1]["early"].GetString()!, "early");
        });

        await on.Story("a conversation in the room: after three plans for nothing the AI gets no more of them, until Onyx has done something again", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
            Task Pause(string words) => rig.Do(e => { e.Voice(false, true); e.Early(words, alone: true); });
            async Task End(string words) { await rig.Do(e => { e.Heard(words, openMic: true); e.Voice(false, false); }); await rig.Idle(); }
            // Plans that are used cost nothing, so they do not count.
            for (int n = 1; n <= 4; n++) { await Pause("write a poem about rain"); await Planned(rig, n); await End("write a poem about rain"); }
            Count(4, rig.Brain.Turns.Count, "AI rounds for the same final words");
            for (int n = 1; n <= 3; n++) { await Pause("write a poem about snow"); await Planned(rig, 3 + 2 * n); await End("write a poem about snow and ice"); }
            await Pause("write a poem about wind"); await Waits();
            Count(10, rig.Brain.Turns.Count, "AI rounds after three plans for nothing");
            // Words that are surely for Onyx get their plan all the same.
            await Rests(rig, "write a poem about fog"); await Planned(rig, 11);
            await End("scroll down");
            Expect(rig.Desk.Did.Count == 1, "steps: " + string.Join(", ", rig.Desk.Did));
            await Pause("write a poem about wind"); await Planned(rig, 12);
        });

        await on.Story("from the microphone: opened in the middle of the speech, planned at the first quiet, done after the pause", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => Send));
            var ear = await Ear.Open(rig, "Onyx, " + Tell);
            double? opened = null;
            await ear.Play(1.4, 0.1f, at => { if (opened is null && rig.Desk.Did.Count > 0) opened = at; });
            Expect(opened is > 0.4 and < 1.3 && rig.Brain.Turns.Count == 0, $"opened after {opened} s of 1.4 s, {rig.Brain.Turns.Count} plans before the first quiet");
            await ear.Play(0.2, 0.0008f);
            await Planned(rig);
            Same(new[] { "open Discord" }, rig.Desk.Did, "before the pause is over");
            await ear.Play(1, 0.0008f);
            await rig.Idle();
            Count(1, rig.Desk.Sent.Count, "sent");
            Count(1, rig.Brain.Turns.Count, "AI rounds");
            Same("used", LogRows.All()[^1]["early"].GetString()!, "early");
        });

        await on.Story("words in a quiet room are planned at the first quiet; without the name not when they may still be a video or its own voice", async () =>
        {
            foreach (var name in new[] { "", "Onyx, " })
                foreach (var (seconds, spoke, speakers, plans) in new[] { (1.6, false, true, true), (1.4, false, true, false), (1.4, false, false, true), (1.6, true, true, false), (1.6, true, false, true) })
                {
                    var (what, early) = ($"“{name}”, {seconds} s of words, after its own voice {spoke}, speakers {speakers}", plans || name.Length > 0);
                    using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"Yes.\"\ndone"));
                    var ear = await Ear.Open(rig, name + "tell me how the weather is", new(false, false, speakers), spoke: spoke);
                    await ear.Play(seconds, 0.1f);
                    Count(0, rig.Brain.Turns.Count, "plans in the middle of " + what);
                    // A reading comes after 0.12 s of quiet, and 1.4 s and that are more than a video needs to be noticed; the second reading asks again.
                    await ear.Play(seconds == 1.4 && !early ? 0.05 : 0.2, 0.0008f);
                    if (early) await Planned(rig); else await Waits();
                    Count(early ? 1 : 0, rig.Brain.Turns.Count, "plans after " + what);
                    await ear.Play(1, 0.0008f);
                    await rig.Idle();
                    Count(1, rig.Brain.Turns.Count, "AI rounds for " + what);
                }
        });

        await on.Story("its own voice opens nothing early, not even when it says its name, and the owner's words right after it do", async () =>
        {
            foreach (var (spoke, words, opens) in new[] { ("You can open Discord and tell Maiz I am late.", Tell, false), ("Onyx, open Discord and tell Maiz I am late.", "Onyx, " + Tell, false), ("It is raining.", "Onyx, " + Tell, true), ("It is raining.", Tell, false) })
            {
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
                var ear = await Ear.Open(rig, words, spoke: true, last: spoke);
                await ear.Play(1.4, 0.1f); await Waits();
                Same(opens ? new[] { "open Discord" } : Array.Empty<string>(), rig.Desk.Did, $"after “{spoke}”");
            }
        });

        await on.Story("in a call and over a video nothing opens or is planned before all of the sentence is there without the name; with the name it does, and in a quiet room", async () =>
        {
            foreach (var around in new[] { new Sounds(true, true, true), new Sounds(false, true, true), new Sounds(true, false, false), new Sounds(false, false, false) })
                foreach (var name in new[] { "", "Onyx, " })
                {
                    using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => Send));
                    var ear = await Ear.Open(rig, name + Tell, around);
                    await ear.Play(1.4, 0.1f); await ear.Play(0.2, 0.0008f); await Waits();
                    // With the name the AI thinks ahead and the app opens, in a call too: the owner asked for that on 26 Dec.
                    var early = name != "" || around is { Call: false, Playing: false };
                    Same(early ? new[] { "open Discord" } : Array.Empty<string>(), rig.Desk.Did, $"“{name}”, call {around.Call}, video {around.Playing}");
                    Count(early ? 1 : 0, rig.Brain.Turns.Count, "plans");
                }
        });

        await on.Story("the owner's known voice over loudspeakers in a quiet room: a sentence too short to rule out a video is planned at the first quiet; not right after its own voice, not for another voice, and the app of the sentence opens for that voice only", async () =>
        {
            foreach (var (who, spoke, plans) in new[] { (Whose.Owner, false, true), ((Whose?)null, false, false), (Whose.Owner, true, false), (Whose.Other, false, false), (Whose.Unsure, false, false) })
            {
                var what = $"voice {who?.ToString() ?? "not learned"}, after its own voice {spoke}";
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"Yes.\"\ndone"));
                var ear = await Ear.Open(rig, "tell me how the weather", spoke: spoke, who: who);
                // One second of words and the first reading are over before a video would be noticed.
                await ear.Play(1, 0.1f); await ear.Play(0.2, 0.0008f);
                if (plans) await Planned(rig); else await Waits();
                Count(plans ? 1 : 0, rig.Brain.Turns.Count, "plans at the first quiet, " + what);
                await ear.Play(1, 0.0008f);
                await rig.Idle();
                var theirs = who is null or Whose.Owner;
                Count(theirs ? 1 : 0, rig.Brain.Turns.Count, "AI rounds, " + what);
                if (theirs) Same(plans ? "used" : "none", LogRows.All()[^1]["early"].GetString()!, "early, " + what);
            }
            // In a quiet room the app of the sentence comes up for that voice, and for no other.
            foreach (var who in new Whose?[] { Whose.Owner, Whose.Other, Whose.Unsure })
            {
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
                var ear = await Ear.Open(rig, Tell, who: who);
                await ear.Play(1, 0.1f); await ear.Play(0.2, 0.0008f); await Waits();
                Same(who == Whose.Owner ? new[] { "open Discord" } : Array.Empty<string>(), rig.Desk.Did, $"opened before the sentence was over, voice {who}");
                await ear.Play(1, 0.0008f);
                await rig.Idle();
            }
        });
    }

    /// <summary>The real <see cref="OpenMic"/> in a silent room. Its reader hears four words a second, and all of them after 1.3 s of voice.</summary>
    private sealed class Ear(Rig rig)
    {
        private const int Rate = 16000, Piece = Rate / 50;
        private OpenMic mic = null!;
        private long now = Stopwatch.GetTimestamp();

        /// <param name="who">What the voice check says of every sound. Null: it has not learned the owner.</param>
        public static async Task<Ear> Open(Rig rig, string words, Sounds? around = null, bool spoke = false, string last = "It is raining.", Whose? who = null)
        {
            var (ear, spoken, speaking) = (new Ear(rig), words.Split(' '), spoke);
            Task<Reading> Read(float[] sound, CancellationToken _)
            {
                var loud = sound.Count(x => Math.Abs(x) > 0.05f);
                return Task.FromResult(new Reading(string.Join(' ', spoken.Take(loud > 1.3 * Rate ? spoken.Length : loud * 4 / Rate + 1)), Who: who));
            }
            await rig.Do(e =>
            {
                ear.mic = new OpenMic(e, new Settings { OpenMic = true }, Read)
                    { Around = () => around ?? new(false, false, true), Speaking = () => (speaking, last), Show = _ => { }, Clock = () => ear.now, Restart = () => { }, Close = () => { } };
                ear.mic.Tick();
            });
            await ear.Play(1, 0.0008f);
            speaking = false;
            await ear.Play(0.4, 0.0008f);
            return ear;
        }

        public async Task Play(double seconds, float level, Action<double>? each = null)
        {
            for (int n = 1; n <= (int)Math.Round(seconds * 50); n++)
            {
                now += Stopwatch.Frequency / 50;
                await rig.Do(_ => { if (n % 12 == 0) mic.Tick(); mic.Sound(Enumerable.Range(0, Piece).Select(i => i % 2 == 0 ? level : -level).ToArray(), Rate, now); });
                // The clock of the sound stands still until the reading is there.
                await rig.Until(_ => mic.Readings == 0, "a reading");
                each?.Invoke(n / 50.0);
            }
        }
    }
}
