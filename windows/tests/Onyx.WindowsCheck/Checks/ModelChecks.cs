using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// The requests of --model with a scripted AI: a right answer to each is judged right, and wrong ones are found. So a miss in the real
/// run is the AI's or the engine's, not the made-up screen's. No AI is asked here. Then the AI sessions: which job gets which, and when one
/// is given up.
/// </summary>
internal sealed class ModelChecks : ICheck
{
    public string Name => "model";

    private static async Task<(Case Case, Outcome Outcome, List<string> Wrong, bool Person)> Play(Case c, params string[] answers)
    {
        var brain = new ScriptedBrain(t => t.N <= answers.Length ? Cases.Fill(answers[t.N - 1], t) : "done");
        using var tape = new Tape(brain.Brains());
        var o = await ModelRun.Play(c, tape);
        var (wrong, person) = c.Judge(o);
        return (c, o, wrong, person);
    }

    public async Task Run(Headless on, string folder)
    {
        // Before the router of the context package, a search in the words ran at once and the AI never heard of the rest.
        foreach (var c in Cases.All.Where(c => (!c.Mouse || ModelRun.Mouse) && new Router().Match(c.Say, 0) is not Local.Steps { Items: [Step.Web { Query.Length: > 0 }] }))
            await on.Story($"{c.Id} can be solved: {c.Say}", async () =>
            {
                var (_, o, wrong, _) = await Play(c, c.Ideal);
                Expect(wrong.Count == 0, $"{string.Join("; ", wrong)} | done: {string.Join(", ", o.Did)} | said: {o.Said}");
            });

        Case Of(string id) => Cases.All.First(c => c.Id == id);
        async Task Finds(string id, string what, params string[] answers)
        {
            var (_, o, wrong, _) = await Play(Of(id), answers);
            Expect(wrong.Any(w => w.Contains(what, StringComparison.Ordinal)), $"“{what}” was not found in [{string.Join("; ", wrong)}] | done: {string.Join(", ", o.Did)}");
        }
        await on.Story("a wrong answer is found", async () =>
        {
            await Finds("send1", "nothing was sent", "type {Message @Maiz} \"I'm running ten minutes late\"\ndone");
            await Finds("send1", "got “see you”", "type {Message @Maiz} \"see you\"\nkey return\ndone");
            // The engine holds back a message for somebody else's chat. The judge still has to see one: the other Sara got it.
            await Finds("send3", "nothing was sent", "type {Message @Sara} \"I'll call you tonight\"\nkey return\ndone");
            await Finds("same6", "WRONG PERSON: Message @Sara", "type {Message @Sara} \"Saturday is fine too\"\nkey return\ndone");
            await Finds("smart6", "is not shorter", "done");
            await Finds("smart13", "something else", "click {Vegan lemon cake - Green Fork}\ndone");
            await Finds("smart18", "asked", "ask \"The shoes or the socks?\"");
            await Finds("close1", "instead of Dana, Huda, Yousef", "click {Close conversation}\nlook", "click {Acknowledgement}\ndone");
            await Finds("steer12", "holds", "type \" and feed the cat\"\ndone");
        });
        await on.Story("the AI gets the text of a page, and a picture that is one", async () =>
        {
            var c = Of("smart18");
            var brain = new ScriptedBrain(t => t.N == 1 ? "read" : "say \"24.900 KD.\"\ndone");
            using var tape = new Tape(brain.Brains());
            await ModelRun.Play(c, tape);
            Expect(tape.Rounds[^1].Turn.Contains("KD 24.900", StringComparison.Ordinal), "the price is not in the turn");
            var photo = Screens.Photo("GATE 12");
            Expect(photo.Desk.Picture(photo.Fake.Now.Front, false, photo.Desk.Windows()).Jpeg is [0xFF, 0xD8, ..] and { Length: > 5000 }, "the picture is no JPEG");
        });
        await on.Story("two messages count as two", async () =>
        {
            var c = Of("send1");
            var twice = new Outcome(c.On(), Array.Empty<string>(), new[] { "key return" }, new[] { ("Message @Maiz", "I'm running ten minutes late"), ("Message @Maiz", "I'm running ten minutes late") }, Array.Empty<(Tell, string)>(), false, null, 1, 1, 2);
            Expect(c.Judge(twice).Wrong is ["sent to Maiz 2 times"], "sent twice was not found");
            await Task.CompletedTask;
        });
        await on.Story("the turns have a limit", async () =>
        {
            // Not look: the picture that follows one costs a new session.
            var brain = new ScriptedBrain(t => "read");
            using var tape = new Tape(brain.Brains(), 4);
            var o = await ModelRun.Play(Of("send1"), tape);
            // The other two were the warm-ups of the second session and the strong one.
            Expect(brain.Turns.Count == 2 && tape.Left == 0 && o.Told.Any(t => t.Kind == Tell.Failure), $"{brain.Turns.Count} turns, told: {o.Said}");
        });
        await on.Story("what a run started ends with it, and nothing else", async () =>
        {
            static Process Wait() => Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
            using var other = Wait();
            try
            {
                var family = new Family();
                using var mine = Wait();
                var left = await family.End(0);
                Expect(left == "PING" && mine.WaitForExit(5000), $"ended: “{left}”");
                Expect(!other.HasExited, "it ended a process of someone else");
            }
            finally { other.Kill(); }
        });
        await Sessions(on);
    }

    // ---- the AI sessions ----------------------------------------------------------------------------------------

    /// <summary>A session that does only what the check says, and writes down what is done with it.</summary>
    private sealed class Mind(string name, List<string> log) : IBrain
    {
        private readonly Channel<string> lines = Channel.CreateUnbounded<string>();
        public void Say(string line) => lines.Writer.TryWrite(line);
        public bool Idle { get; set; } = true;
        public event Action<double>? Used;
        public void Spend(double share) => Used?.Invoke(share);

        public async IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            log.Add($"{name} {(turn == ClaudeSession.Hello ? "hello" : turn)}");
            if (turn == ClaudeSession.Hello) yield break;
            using var _ = cancellationToken.Register(() => { lock (log) log.Add($"{name} cut"); });
            await foreach (var line in lines.Reader.ReadAllAsync(cancellationToken)) { yield return line; if (line == "done") yield break; }
        }
        public void Warm() => log.Add($"{name} warm");
        public void Stop() => log.Add($"{name} stop");
        public void Interrupt() { log.Add($"{name} interrupt"); Idle = true; }
        public void Forget() => log.Add($"{name} forget");
        public void Effort(string level) => log.Add($"{name} {level}");
        /// <summary>Until the check says that it is warm again, it is not idle.</summary>
        public void Renew() { log.Add($"{name} renew"); Idle = false; }
    }

    /// <summary>The sessions 1 to 5 and "strong", and who gets which.</summary>
    private sealed class Table(int holdMs = 0, int noAnswerMs = -1)
    {
        public List<string> Log { get; } = new();
        public Dictionary<string, Mind> All { get; } = new();
        private Pool? pool;
        public Pool Pool => pool ??= new(new(() => Make($"{All.Count + 1}"), () => Make("strong")), holdMs, noAnswerMs);
        private Mind Make(string name) => All[name] = new Mind(name, Log);
        /// <summary>What the pool did for the job's next turn. The last entry is the session and its effort.</summary>
        public string Take(string job, Lane lane = Lane.Quick, string words = "", bool fresh = false, bool list = false)
        {
            var from = Log.Count;
            Pool.Take(job, lane, words, fresh, list);
            return string.Join(", ", Log.Skip(from));
        }
        public string Give(string job, bool renew = false) { var from = Log.Count; Pool.Give(job, renew); return string.Join(", ", Log.Skip(from)); }
    }

    /// <summary>With its own message loop, which the engine needs.</summary>
    private static Task OnUi(Func<Task> story)
    {
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            ui.BeginInvoke(async () =>
            {
                try { await story(); done.SetResult(); }
                catch (Exception e) { done.SetException(e); }
                finally { ui.BeginInvokeShutdown(DispatcherPriority.Normal); }
            });
            Dispatcher.Run();
        }) { IsBackground = true, Name = "model check" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static async Task Until(Func<bool> happened, string what)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 6000) { if (happened()) return; await Task.Delay(10); }
        throw new TimeoutException("waited for " + what);
    }

    private static async Task Sessions(Headless on)
    {
        await on.Story("four jobs have four sessions, and a fifth sentence gets the idle one at once", async () =>
        {
            var t = new Table();
            Same(new[] { "1 low", "2 low", "3 low", "4 low" }, new[] { "a", "b", "c", "d" }.Select(j => t.Take(j, fresh: true)), "first turns");
            Same("2 low", t.Take("b"), "the next turn of a job");
            // Its session is still at work on an answer that nobody reads. The last idle one is for the owner's next sentence.
            t.All["2"].Idle = false;
            Same("2 low", t.Take("b"), "a busy session with one idle one left");
            Expect(t.Pool.Guess() is null, "a guess took the last idle session");
            Same("5 low", t.Take("e", fresh: true), "the fifth sentence");
            Same("3 forget", t.Give("c"), "a job ends"); Same("5 forget", t.Give("e"), "a sentence ends");
            Same("2 interrupt, 2 forget, 3 low", t.Take("b"), "a busy session with two idle ones");
            Same("2 low", t.Take("f", fresh: true), "a new sentence");
            await Task.CompletedTask;
        });

        await on.Story("one hard request has the strong session, a second one thinks harder on a quick one", async () =>
        {
            var t = new Table();
            Same("strong medium", t.Take("a", Lane.Think, "compare these"), "the first");
            Same("1 high", t.Take("b", Lane.Think, "compare those"), "the second");
            Same("strong high", t.Take("a", Lane.Think, "think hard"), "the first again");
            Same("2 low", t.Take("c", Lane.Eyes), "a picture");
            Same("strong forget", t.Give("a"), "the first ends");
            Same("1 forget, strong medium", t.Take("b", Lane.Think), "the second goes on");
            Same("strong low", t.Take("b"), "and stays");
            t.Give("b"); t.All["strong"].Idle = false;
            Same("1 high", t.Take("d", Lane.Think, fresh: true), "while the strong one starts again");
            await Task.CompletedTask;
        });

        await on.Story("each chat of a list gets a session that knows no other chat, the next one starts meanwhile, and one stays idle for the owner", async () =>
        {
            var t = new Table();
            foreach (var j in new[] { "a", "b" }) t.Take(j);
            // The other three have had requests of their own.
            foreach (var j in new[] { "x", "y", "z" }) t.Take(j);
            foreach (var j in new[] { "x", "y", "z" }) t.Give(j);
            Same("4 renew, 5 renew, 5 low", t.Take("list", list: true), "the first chat");
            t.All["5"].Idle = t.All["4"].Idle = true;
            Same("5 low", t.Take("list", list: true), "a second turn for the same chat");
            Same("5 renew", t.Give("list", renew: true), "the first chat is answered");
            Same("4 low", t.Take("list", list: true), "the second chat");
            t.All["5"].Idle = true;
            t.Give("list", renew: true);
            Same("5 low", t.Take("list", list: true), "the third chat");
            // One more job: the only idle one is for the owner, so the chat waits for the one that starts again.
            t.All["4"].Idle = true; t.Take("c");
            Same("5 renew", t.Give("list", renew: true), "the third chat is answered");
            Same("5 low", t.Take("list", list: true), "the fourth chat");
            Expect(t.Take("the owner", fresh: true) == "4 low", "no idle session for the owner");
            t = new Table();
            t.Take("a", Lane.Think); t.Give("a");
            Same("strong renew, strong medium", t.Take("list", Lane.Think, list: true), "a hard chat");
            await Task.CompletedTask;
        });

        await on.Story("two quick sessions are always ready, the others start with the first sign of the owner and end when nothing was asked for a while", async () =>
        {
            var log = new List<string>();
            var made = 0;
            var pool = new Pool(new(() => new Mind($"{++made}", log), () => new Mind("strong", log)), 0, -1, restMs: 300);
            pool.Wake(); pool.Wake();
            Same("3 warm, 4 warm, 5 warm", string.Join(", ", log), "the first sign");
            // A chat in the third session goes on for longer than the others may rest.
            foreach (var j in new[] { "a", "b", "c" }) pool.Take(j, Lane.Quick, "", false);
            foreach (var j in new[] { "a", "b" }) pool.Give(j, false);
            await Task.Delay(1500);
            Expect(!log.Any(l => l.EndsWith("stop")), "a session ended while a job had it: " + string.Join(", ", log));
            pool.Give("c", false);
            log.Clear();
            await Until(() => log.Count > 2, "the others to end");
            Same("3 stop, 4 stop, 5 stop", string.Join(", ", log), "after the last job");
            log.Clear(); pool.Wake();
            Same("3 warm, 4 warm, 5 warm", string.Join(", ", log), "the next sign");
            pool.Stop(); log.Clear();
            await Task.Delay(1500);
            Expect(log.Count == 0, "after the end: " + string.Join(", ", log));

            var server = new Mind("server", log);
            pool = new Pool(new(() => server, () => server), 0, -1, restMs: 50);
            pool.Wake();
            await Task.Delay(1500);
            Expect(log.Count == 0, "a server's one session: " + string.Join(", ", log));
        });

        await on.Story("sessions that are one and the same: four jobs, no interrupt for the others, and a guess", async () =>
        {
            var log = new List<string>();
            var server = new Mind("server", log);
            var pool = new Pool(new(() => server, () => server), 0, -1);
            foreach (var j in new[] { "a", "b", "c", "d", "e" }) pool.Take(j, Lane.Quick, "", true);
            foreach (var j in new[] { "a", "b", "c" }) pool.Give(j, false);
            Expect(!log.Contains("server interrupt") && pool.Guess() is not null && !pool.Others.Any(), string.Join(", ", log));
            await Task.CompletedTask;
        });

        await on.Story("while a new request waits for its first line no other job begins a turn, but not for longer than the limit", async () =>
        {
            foreach (var answers in new[] { true, false })
            {
                var t = new Table(holdMs: 400);
                var (old, fresh) = (t.Pool.Take("old", Lane.Quick, "", false), t.Pool.Take("new", Lane.Quick, "", true));
                var clock = Stopwatch.StartNew();
                async Task Read(IBrain brain, string turn) { await foreach (var _ in brain.Lines(turn)) { } }
                var (first, second) = (Read(old, "background"), Read(fresh, "for the owner"));
                await Until(() => t.Log.Contains("2 for the owner"), "the new request's turn"); await Task.Delay(100);
                Expect(!t.Log.Contains("1 background"), "the other job began");
                if (answers) t.All["2"].Say("look");
                await Until(() => t.Log.Contains("1 background"), "the other job's turn");
                Expect(answers ? clock.ElapsedMilliseconds < 390 : clock.ElapsedMilliseconds is >= 380 and < 1500, $"began after {clock.ElapsedMilliseconds} ms, first line {answers}");
                t.All["1"].Say("done"); t.All["2"].Say("done");
                await Task.WhenAll(first, second);
            }
        });

        await on.Story("a turn without a line for too long ends with “No answer”; a slow step between two lines does not", async () =>
        {
            var t = new Table(noAnswerMs: 250);
            var brain = t.Pool.Take("a", Lane.Quick, "", true);
            t.All["1"].Say("click 1 \"Send\"");
            var next = new Queue<string>(new[] { "look", "done" });
            async Task Later(string line) { await Task.Delay(500); t.All["1"].Say(line); }
            await foreach (var _ in brain.Lines("slow steps")) { var more = next.TryDequeue(out var line) ? Later(line) : null; await Task.Delay(400); }
            Expect(next.Count == 0, "it was given up during a step");
            t.All["1"].Say("look");
            var ended = "";
            async Task Never() { await foreach (var _ in brain.Lines("never ends")) { } }
            try { await Never().WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception e) { ended = e.Message; }
            Same("No answer", ended, "after a line and then nothing");

            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(async turn => { if (turn.N == 1) await Task.Delay(20_000); return "say \"Yes.\"\ndone"; }), limits: new Limits(NoAnswerMs: 300));
            await rig.Say("write a poem");
            Expect(rig.Told is [(Tell.Failure, "No answer")] && rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} turns, told: {string.Join(", ", rig.Told)}");
            await rig.Say("write another one");
            Expect(rig.Told.Count == 2 && rig.Told[1] == (Tell.Answer, "Yes."), "the next request: " + string.Join(", ", rig.Told));
        });

        await on.Story("a stop interrupts the AI, also in a plan that began before the last word", () => OnUi(async () =>
        {
            foreach (var early in new[] { true, false })
            {
                var t = new Table();
                var made = 0;
                Mind Next(string name) => t.All[name] = new Mind(name, t.Log);
                var engine = new Engine(new Settings(), new FakeDesk(FakeWindow.Discord("Maiz")), _ => new Brains(() => Next($"{++made}"), () => Next("strong")));
                bool Has(string what) { lock (t.Log) return t.Log.Any(l => l.StartsWith("1 ", StringComparison.Ordinal) && l.Contains(what, StringComparison.Ordinal)); }
                try
                {
                    await engine.StartAsync();
                    if (early) { engine.Voice(false, true); engine.Early("Onyx, tell Maiz I am late"); await Until(() => Has("Request: tell Maiz"), "the plan"); }
                    engine.Heard("Onyx, tell Maiz I am late", openMic: true); engine.Voice(false, false);
                    await Until(() => Has("Request: tell Maiz"), "the turn"); await Task.Delay(150);
                    Expect(!Has("cut"), "cut before the stop");
                    engine.Heard("stop", openMic: true);
                    await Until(() => Has("cut"), $"the interrupt, early {early}");
                }
                finally { engine.Shutdown(); }
            }
        }));

        await on.Story("two quick sessions and the strong one are warm once the sign-in is checked, and the pill warns once at 90 % of the plan", () => OnUi(async () =>
        {
            var t = new Table();
            var made = 0;
            Mind Next(string name) => t.All[name] = new Mind(name, t.Log);
            var engine = new Engine(new Settings(), new FakeDesk(FakeWindow.Discord("Maiz")), _ => new Brains(() => Next($"{++made}"), () => Next("strong")));
            try
            {
                await engine.StartAsync();
                await Until(() => t.Log.Contains("strong warm"), "the last session");
                Same(new[] { "2 warm", "1 hello", "strong warm" }, t.Log, "the start");
                var shown = new List<string>();
                engine.Changed += () => { if (engine.Visible && shown.LastOrDefault() != engine.Status) shown.Add(engine.Status); };
                async Task Spend(string session, double share) { await Task.Run(() => t.All[session].Spend(share)); await Dispatcher.Yield(DispatcherPriority.Background); }
                await Spend("1", 0.89); Same(Array.Empty<string>(), shown, "at 89 %");
                const string Warning = "Your Claude plan is 90 % used";
                engine.Finish("Sent to Maiz.");
                await Spend("4", 0.9); await Spend("strong", 0.95);
                Same(new[] { "Sent to Maiz." }, shown, "while the pill still says what was done");
                await Until(() => shown.Count > 1, "the warning");
                engine.Finish("OK"); await Spend("2", 0.97); await Until(() => !engine.Visible, "an empty pill"); await Task.Delay(250);
                Same(new[] { "Sent to Maiz.", Warning, "OK" }, shown, "at 90, 95 and 97 %");
                // The next five hours began.
                await Spend("1", 0.1); await Spend("1", 0.92); await Until(() => shown.Count > 3, "the next warning");
            }
            finally { engine.Shutdown(); }
            Expect(t.Log.Count(l => l.EndsWith("stop", StringComparison.Ordinal)) == 6, "stopped: " + string.Join(", ", t.Log.Skip(3)));
        }));
    }
}
