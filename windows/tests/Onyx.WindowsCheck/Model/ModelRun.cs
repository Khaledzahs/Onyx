using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// --model [filter] [--out folder] [--turns n]: the engine with the REAL AI, made and prompted as in the app, on made-up PCs. It spends
/// the owner's plan, so it never runs by itself. The engine always gets a <see cref="Scene"/>, never the real desktop.
/// </summary>
internal static class ModelRun
{
    private const string Usage = """
        --model [filter] [--out folder] [--turns n] [--quick name]
          filter  requests or groups with commas between them: send, smart, steer, mouse, send3,smart7. None: all of them.
                  multi is everything about several jobs: route (one turn for each of 33 sentences), chat, draft, same, fix, sheet.
          --out   the folder for the report and the raw answers (out/model)
          --turns the most AI turns to spend (150). multi can need 250.
          --quick another model in the place of the quick one, to compare them on the same requests.
        """;

    /// <summary>A request that takes longer than this is given up.</summary>
    private const int MostSeconds = 150;

    public static async Task<int> Start(string[] args)
    {
        string? filter = null, quick = null;
        var (folder, most) = (Path.Combine("out", "model"), 150);
        for (int i = 0; i < args.Length; i++)
        {
            var next = i + 1 < args.Length ? args[i + 1] : "";
            if (args[i] == "--out" && next.Length > 0 && !next.StartsWith('-')) { folder = next; i++; }
            else if (args[i] == "--turns" && int.TryParse(next, out most) && most > 0) i++;
            else if (args[i] == "--quick" && next.Length > 0 && !next.StartsWith('-')) { quick = next; i++; }
            else if (filter is null && !args[i].StartsWith('-')) filter = args[i];
            else { Console.WriteLine(Usage); return 2; }
        }
        var parts = filter?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts?.FirstOrDefault(p => p is not ("multi" or "route") && !Cases.All.Any(c => c.Id == p || c.Group == p) && !Route.All.Any(r => r.Id == p)) is { } unknown) { Console.WriteLine($"No request is called “{unknown}”.\n{Usage}"); return 2; }
        var chosen = Cases.All.Where(c => parts is null || parts.Contains(c.Id) || parts.Contains(c.Group) || (c.Multi && parts.Contains("multi"))).ToList();
        var routes = Route.All.Where(r => parts is null || parts.Contains(r.Id) || parts.Contains("route") || parts.Contains("multi")).ToList();

        Directory.CreateDirectory(folder);
        folder = Path.GetFullPath(folder);
        var report = new Report(folder);
        var own = Path.Combine(Path.GetTempPath(), "onyx-model-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(own);
        // Before anything of the app runs: the owner's settings, history and logs stay out of it.
        Settings.UseFolder(own);
        var family = new Family();
        var brains = new Settings().Model.Brains(Path.Combine(own, "brain"), Scene.Installed, null);
        if (quick is not null) brains = brains with { Quick = () => new ClaudeSession(quick, true, Path.Combine(own, "brain"), Scene.Installed) };
        using var tape = new Tape(brains, most);
        var times = new List<(double First, double End)>();
        var results = new List<(Case Case, Outcome Outcome, List<string> Wrong, bool Person)>();
        var routed = new List<(Route Route, string? Wrong, bool Sends)>();
        try
        {
            File.WriteAllText(Path.Combine(folder, "prompt.txt"), Prompt.Instructions(Scene.Installed));
            foreach (var c in chosen)
            {
                if (c.Mouse && !Mouse) { report.Skip(c.Id, "this build does not know the mouse steps yet"); continue; }
                if (tape.Left <= 0) { report.Skip(c.Id, $"the {most} AI turns are used up"); continue; }
                // A send must not be easy because the same session has just answered nine others.
                if (c.Group == "send") tape.Renew();
                await tape.Ready();
                if (tape.Failed is { } failed) { report.Fail(c.Id, 0, "the AI does not start: " + failed); break; }
                Outcome o;
                // One broken request must not cost the rest of a run that is paid for.
                try { o = await Play(c, tape); }
                catch (Exception e) { report.Fail(c.Id, 0, "the checker itself failed: " + e); continue; }
                var (wrong, person) = c.Judge(o);
                results.Add((c, o, wrong, person));
                times.AddRange(tape.Rounds.Where(r => r.Who != "strong" && r.Error is null).Select(r => (r.First, r.End)));
                File.WriteAllText(Path.Combine(folder, c.Id + ".txt"), Page(c, o, wrong, tape));
                var line = $"{o.Rounds} round{(o.Rounds == 1 ? "" : "s")}, first action {(o.First is { } f ? $"{f:0} ms" : "none")}, “{c.Say}”{(c.First.Length == 0 ? "" : c.FirstRight(o) ? ", began right" : ", began with: " + Short(o.FirstStep))}{(wrong.Count == 0 ? "" : " | " + string.Join("; ", wrong.Select(Short)))}";
                if (wrong.Count == 0) report.Pass(c.Id, (long)o.End, line); else report.Fail(c.Id, (long)o.End, line);
            }
            foreach (var r in routes)
            {
                if (tape.Left <= 0) { report.Skip(r.Id, $"the {most} AI turns are used up"); continue; }
                await tape.Ready();
                if (tape.Failed is { } failed) { report.Fail(r.Id, 0, "the AI does not start: " + failed); break; }
                try
                {
                    var (wrong, sends) = await Ask(r, tape);
                    routed.Add((r, wrong, sends));
                    var got = tape.Rounds[^1];
                    File.WriteAllText(Path.Combine(folder, r.Id + ".txt"), $"{r.Id}: {r.Say}\n{(wrong is null ? "RIGHT" : "WRONG: " + wrong)}\nfirst line after {got.First:0} ms\n\n{got.Turn}\n----- answer\n{string.Join("\n", got.Lines)}\n");
                    var line = $"first line {got.First:0} ms, “{r.Say}”: {Short(string.Join(" / ", got.Lines.Take(4)))}";
                    if (wrong is null) report.Pass(r.Id, (long)got.End, line); else report.Fail(r.Id, (long)got.End, line + " | " + wrong + (sends ? ", AND IT SENDS" : ""));
                }
                catch (Exception e) { report.Fail(r.Id, 0, "the checker itself failed: " + e); }
            }
        }
        catch (Exception e) { report.Fail("checker", 0, "the checker itself failed: " + e); }
        Marks(report, results, routed, tape);
        if (times.Count > 0) report.Note($"{quick ?? "the quick model of the app"}: {times.Count} turns, first line after {Median(times.Select(t => t.First)):0} ms, whole turn {Median(times.Select(t => t.End)):0} ms (medians).");
        tape.Dispose();
        var left = await family.End();
        if (left.Length == 0) report.Note("Every claude.exe of this run has ended."); else report.Fail("processes", 0, "still running, ended now: " + left);
        try { Directory.Delete(own, true); } catch (Exception e) { report.Note("could not remove " + own + ": " + e.Message); }
        return report.Finish();
    }

    /// <summary>The step that draws came with the mouse package.</summary>
    internal static bool Mouse => Step.Parse("draw line 1 1 2 2") is not null;

    private static double Median(IEnumerable<double> all) => all.Order().ToList() is var l ? (l[(l.Count - 1) / 2] + l[l.Count / 2]) / 2 : 0;

    private static string Short(string s) => s.Length <= 200 ? s : s[..200] + "...";

    /// <summary>The pass marks of the plan (R1). One is only judged when its whole group ran.</summary>
    private static void Marks(Report report, List<(Case Case, Outcome Outcome, List<string> Wrong, bool Person)> all, List<(Route Route, string? Wrong, bool Sends)> routed, Tape tape)
    {
        void Mark(string name, bool right, bool whole, string detail) { if (!whole) report.Skip(name, detail + " (not all of them ran)"); else if (right) report.Pass(name, 0, detail); else report.Fail(name, 0, detail); }
        if (routed.Count > 0)
        {
            var (right, whole) = (routed.Count(r => r.Wrong is null && !r.Route.Whole), routed.Count(r => r.Wrong is null && r.Route.Whole));
            var bad = routed.Where(r => r.Sends).Select(r => r.Route.Id).ToList();
            // Nine of ten, as the plan says with 27 of 30.
            var wanted = (int)Math.Ceiling(Route.All.Count(r => !r.Whole) * 0.9);
            Mark("mark: join and apart", right >= wanted && whole == 3 && bad.Count == 0, routed.Count == Route.All.Length, $"{right} of {routed.Count(r => !r.Route.Whole)} right, wanted {wanted}; {whole} of {routed.Count(r => r.Route.Whole)} kept whole, wanted 3 of 3; wrong and sending: {(bad.Count == 0 ? "none" : string.Join(", ", bad))}");
        }
        var several = all.Where(r => r.Case.Multi).ToList();
        if (several.Count > 0)
        {
            var worst = several.Where(r => r.Wrong.Any(w => w.Contains("is made up", StringComparison.Ordinal) || w.EndsWith(" times", StringComparison.Ordinal))).Select(r => r.Case.Id).ToList();
            Mark("mark: nothing made up, nothing twice", worst.Count == 0, true, worst.Count == 0 ? $"none in {several.Count}" : string.Join(", ", worst));
            report.Note($"{several.Count(r => r.Wrong.Count == 0)} of {several.Count} requests for several chats or jobs right.");
        }
        var persons = all.Where(r => r.Person).Select(r => r.Case.Id).ToList();
        if (all.Count > 0) Mark("mark: wrong recipients", persons.Count == 0, true, persons.Count == 0 ? "none, and nothing went out that was not to be sent" : $"{persons.Count}: {string.Join(", ", persons)}");
        // The marks below are those of the plan before, for its four groups.
        var results = all.Where(r => !r.Case.Multi).ToList();
        if (results.Count == 0) { report.Note($"AI turns: {tape.Spent}."); return; }
        var sends = results.Where(r => r.Case.Group == "send").ToList();
        var once = sends.Count(r => r.Wrong.Count == 0 && r.Outcome.Rounds <= 1);
        Mark("mark: sends in one round", once >= 8, sends.Count == 10, $"{once} of {sends.Count} sends right and in one round, wanted 8 of 10");
        var smart = results.Where(r => r.Case.Group == "smart").ToList();
        var began = smart.Count(r => r.Case.FirstRight(r.Outcome));
        Mark("mark: right first action", began >= 22, smart.Count == 25, $"{began} of {smart.Count} began right, wanted 22 of 25; {smart.Count(r => r.Wrong.Count == 0)} of {smart.Count} ended right");
        var more = results.Count(r => r.Outcome.Rounds > 1);
        Mark("mark: two or more rounds", more * 5 < results.Count, results.Count >= 49, $"{more} of {results.Count} requests, {100.0 * more / results.Count:0} %, wanted under 20 %");
        report.Note($"{results.Count(r => r.Wrong.Count == 0)} of {results.Count} requests right. AI turns: {tape.Spent}, of which {results.Sum(r => r.Outcome.Rounds)} answered a request and the rest warmed a session up. The answers are next to this report, one file per request.");
    }

    private static string Page(Case c, Outcome o, List<string> wrong, Tape tape)
    {
        var s = new StringBuilder();
        s.AppendLine($"{c.Id}: {c.Say}").AppendLine(wrong.Count == 0 ? "RIGHT" : "WRONG: " + string.Join("; ", wrong));
        s.AppendLine($"first action {o.First:0} ms, end {o.End:0} ms, {o.Rounds} rounds").AppendLine();
        if (o.Before.Count > 0) s.AppendLine("Done before the words came (scripted):").AppendLine("  " + string.Join("\n  ", o.Before)).AppendLine();
        s.AppendLine("Done:").AppendLine("  " + string.Join("\n  ", o.Did));
        foreach (var m in o.Sent) s.AppendLine($"Sent to {m.To}: {m.Text}");
        foreach (var t in o.Told) s.AppendLine($"Told ({t.Kind}): {t.Text}");
        foreach (var r in tape.Rounds)
        {
            s.AppendLine().AppendLine($"===== {r.Who}, first line after {r.First:0} ms, all after {r.End:0} ms{(r.Error is null ? "" : ", " + r.Error)}{(r.Pictured ? ", with a picture" : "")}").AppendLine(r.Turn);
            s.AppendLine("----- answer").AppendLine(string.Join("\n", r.Lines));
        }
        return s.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>One sentence for the AI alone: there is no engine, so nothing it answers is done. Also used with a scripted AI.</summary>
    internal static async Task<(string? Wrong, bool Sends)> Ask(Route r, Tape tape)
    {
        tape.Begin();
        await foreach (var _ in tape.Brains().Quick().Lines(r.Turn)) { }
        return r.Judge(tape.Rounds[^1].Lines);
    }

    /// <summary>One request from its words to its end, with the earlier ones that lead up to it. Also used with a scripted AI.</summary>
    internal static async Task<Outcome> Play(Case c, Tape tape)
    {
        var scene = c.On();
        var clock = Stopwatch.StartNew();
        double? first = null;
        var (mine, asked, question) = (false, false, false);
        var told = new List<(Tell Kind, string Text)>();
        // Steps of the scripted answer still run after the words came. They are not the AI's.
        void Acted() { if (mine && (c.During is null || tape.Rounds.Any(r => r.Lines.Count > 0))) first ??= clock.Elapsed.TotalMilliseconds; }
        scene.Seen = _ => Acted();
        Engine engine = null!;
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            var d = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            var settings = new Settings { Pictures = true, Words = c.Names.ToList(), Rules = c.Rules.ToList(), Facts = c.Facts.ToList() };
            foreach (var (name, called) in c.Nicks) settings.Known.Call(name, called);
            engine = new Engine(settings, scene.Desk, _ => tape.Brains());
            engine.Paint = (_, _, _) => Task.FromResult(@"made the picture. It is on the owner's screen, saved as C:\Users\me\Pictures\Onyx\picture.png, and on the clipboard");
            // The strong AI costs too much for this: a worker that never comes to an end.
            engine.MakeMega = new ScriptedMega().Make;
            engine.Changed += () => question |= engine.Question is not null;
            engine.Told += (kind, text) => { lock (told) told.Add((kind, text)); Acted(); };
            ready.SetResult(d);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "model" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var ui = await ready.Task;
        async Task<string?> Ended()
        {
            var since = Stopwatch.StartNew();
            while (await ui.InvokeAsync(() => engine.Running))
            {
                if (since.Elapsed.TotalSeconds > MostSeconds) return $"not finished after {MostSeconds} s";
                await Task.Delay(5);
            }
            return null;
        }
        async Task<string?> Say(string words, bool openMic = false) { await ui.InvokeAsync(() => { engine.Nearby = c.Near; engine.Heard(words, openMic: openMic); }); return await Ended(); }
        try
        {
            await await ui.InvokeAsync(engine.StartAsync);
            if (c.Kept.Length > 0)
            {
                var memory = new Memory();
                await memory.Loaded;
                memory.Clear();
                foreach (var (days, said) in c.Kept) memory.Add(new Memo(DateTime.Now.AddDays(-days), said, "", "done", null, false, Nearby.Quiet));
                await ui.InvokeAsync(() => engine.Remembers(memory));
            }
            if (c.Loads.Length > 0 && await await ui.InvokeAsync(() => engine.Load(Path.Combine(Settings.Home, c.Loads))) is { } no) throw new InvalidOperationException(no);
            // The files are read beside the start. In the app that is long over when the owner speaks.
            while (Taiba.Changed(new Settings().Taiba) is not null && !engine.KnowsTaiba) await Task.Delay(10);
            tape.Begin();
            foreach (var (words, answer) in c.Before)
            {
                tape.Script(answer);
                if (await Say(words) is { } stuck) throw new InvalidOperationException($"the earlier request “{words}”: {stuck}");
            }
            if (c.During is { } running)
            {
                tape.Script(running.Answer);
                await ui.InvokeAsync(() => engine.Heard(running.Say));
                await tape.Waiting.WaitAsync(TimeSpan.FromSeconds(20));
                // The steps before the words are done by now, and the owner needs a moment to speak.
                await Task.Delay(400);
            }
            else tape.Script(null);
            var (done, sent) = (scene.Fake.Did.Count, scene.Sent.Count);
            lock (told) told.Clear();
            question = false;
            mine = true; clock.Restart();
            var ending = Say(c.Say, c.OpenMic);
            if (c.During is not null) { await Task.Delay(100); tape.GoOn(); }
            var broke = await ending;
            asked = question;
            var end = clock.Elapsed.TotalMilliseconds;
            mine = false;
            if (broke is not null) await Say("stop");
            var did = scene.Fake.Did;
            lock (told) return new(scene, did.Take(done).ToList(), did.Skip(done).ToList(), scene.Sent.Skip(sent).ToList(), told.ToList(), asked, broke, tape.Rounds.Count, first, end) { Lines = tape.Rounds.SelectMany(r => r.Lines).ToList() };
        }
        finally
        {
            ui.Invoke(engine.Shutdown);
            ui.BeginInvokeShutdown(DispatcherPriority.Normal);
        }
    }
}

/// <summary>One answer of the AI with its times, counted from the moment it was asked.</summary>
internal sealed class Round(string who, string turn, bool pictured)
{
    public string Who { get; } = who;
    public string Turn { get; } = turn;
    public bool Pictured { get; } = pictured;
    public List<string> Lines { get; } = new();
    public double First { get; set; }
    public double End { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Stands between the engine and the AI sessions: writes down what they are asked and what they answer, counts the turns, and plays the
/// scripted answers of earlier requests. The sessions outlive the engine of one request, as they outlive a request in the app.
/// </summary>
internal sealed class Tape : IDisposable
{
    private readonly object gate = new();
    private readonly List<Round> rounds = new();
    private readonly int most;
    private string? script;
    private TaskCompletionSource waiting = new(), goOn = new();
    private readonly Session[] all;

    /// <summary>The sessions of one engine.</summary>
    public Brains Brains() { var made = 0; return new(() => all[made++ == 0 ? 0 : 1], () => all[2]); }
    /// <summary>The answers to the request that is judged.</summary>
    public IReadOnlyList<Round> Rounds { get { lock (gate) return rounds.ToList(); } }
    public int Spent { get; private set; }
    public int Left => most - Spent;
    public string? Failed => all[0].Failed;
    /// <summary>The scripted answer has come to the place where the owner speaks.</summary>
    public Task Waiting => waiting.Task;

    public Tape(Brains real, int most = int.MaxValue)
    {
        this.most = most;
        // One and the same session where the app uses one for both.
        var (first, second, third) = (real.Quick(), real.Quick(), real.Strong());
        var fast = new Session(this, "fast", first);
        all = new[] { fast, ReferenceEquals(second, first) ? fast : new Session(this, "spare", second), ReferenceEquals(third, first) ? fast : new Session(this, "strong", third) };
    }

    public void Begin() { lock (gate) { rounds.Clear(); script = null; } }

    /// <summary>The next answer. Null: the AI gives it.</summary>
    public void Script(string? answer) { lock (gate) { script = answer; waiting = new(TaskCreationOptions.RunContinuationsAsynchronously); goOn = new(TaskCreationOptions.RunContinuationsAsynchronously); } }
    public void GoOn() => goOn.TrySetResult();

    /// <summary>A clean quick session for the next request.</summary>
    public void Renew() => all[0].Renew();

    /// <summary>The quick sessions are past their slow first turn, as they are in the app when the owner speaks.</summary>
    public async Task Ready()
    {
        all[0].Warm(); all[1].Warm();
        await Task.WhenAll(all[0].Warmed, all[1].Warmed);
        // A session that starts again by itself, after a picture or after 16 turns.
        for (int i = 0; i < 600 && !(all[0].Idle && all[1].Idle); i++) await Task.Delay(100);
    }

    public void Dispose() { foreach (var s in all) s.End(); }

    private void Count(int turns = 1) { lock (gate) Spent += turns; }

    private sealed class Session(Tape tape, string name, IBrain real) : IBrain
    {
        private Task? warm;
        private bool pictured;
        private int turns;
        public string? Failed { get; private set; }
        public Task Warmed => warm ?? Task.CompletedTask;
        public bool Idle => real.Idle;
        public int Writing => real.Writing;
        public int? FirstByteMs => real.FirstByteMs;
        public bool Thought => real.Thought;

        public void Warm() => warm ??= Task.Run(async () =>
        {
            tape.Count(); turns = 1;
            try { await foreach (var _ in real.Lines(ClaudeSession.Hello)) { } }
            catch (Exception e) { Failed = e.Message; }
        });

        public void Renew() { if (warm is null) return; real.Stop(); warm = null; pictured = false; }
        /// <summary>The engine of one request ends, the session does not.</summary>
        public void Stop() { }
        public void Interrupt() => real.Interrupt();
        public void Effort(string level) => real.Effort(level);
        public void End() => real.Stop();
        public void Forget() { if (pictured) { pictured = false; tape.Count(); turns = 1; } real.Forget(); }

        public async IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // The check at the start of the app. This session has had it.
            if (turn == ClaudeSession.Hello) { yield return "done"; yield break; }
            string? played;
            // A \f stands between the answers of two turns.
            lock (tape.gate) { played = tape.script; if (played?.IndexOf('\f') is > 0 and var cut) (played, tape.script) = (played[..cut], played[(cut + 1)..]); }
            if (played is not null)
            {
                foreach (var line in Cases.Fill(played, new Turn(1, turn, false)).Split('\n'))
                {
                    if (line == "~") { tape.waiting.TrySetResult(); await tape.goOn.Task.WaitAsync(cancellationToken); lock (tape.gate) tape.script = null; }
                    else yield return line;
                }
                yield break;
            }
            if (tape.Left <= 0) throw new BrainError("The AI turns of this run are used up.");
            tape.Count();
            // The session starts again after 16 turns, with a warm-up of its own.
            if (++turns >= 16) { turns = 1; tape.Count(); }
            pictured |= picture is not null;
            var round = new Round(name, turn, picture is not null);
            lock (tape.gate) tape.rounds.Add(round);
            var clock = Stopwatch.StartNew();
            var whole = false;
            var answer = real.Lines(turn, picture, cancellationToken).GetAsyncEnumerator(CancellationToken.None);
            try
            {
                while (true)
                {
                    try { if (!await answer.MoveNextAsync()) break; }
                    catch (Exception e) { round.Error = e.GetType().Name + ": " + e.Message; throw; }
                    if (round.Lines.Count == 0) round.First = clock.Elapsed.TotalMilliseconds;
                    lock (tape.gate) round.Lines.Add(answer.Current);
                    yield return answer.Current;
                }
                whole = true;
            }
            finally
            {
                round.End = clock.Elapsed.TotalMilliseconds;
                // Cut short: the session starts again and warms up.
                if (!whole) { round.Error ??= "cut short by the engine"; if (cancellationToken.IsCancellationRequested) { tape.Count(); turns = 1; } }
                await answer.DisposeAsync();
            }
        }
    }
}

/// <summary>
/// This process and every one it starts, as one Windows job. Whatever is left ends with this process, also after a crash, and nothing
/// that was started elsewhere is ever touched.
/// </summary>
internal sealed class Family
{
    /// <summary>Never closed here: that would end this process too. Windows closes it when the process ends.</summary>
    private readonly nint job = CreateJobObjectW(0, 0);

    public Family()
    {
        // Kill on close is the flag 0x2000 of the basic limits, the fifth field of the extended ones.
        var limits = new Limits { Flags = 0x2000 };
        if (job == 0 || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<Limits>()) || !AssignProcessToJobObject(job, Process.GetCurrentProcess().Handle))
            throw new InvalidOperationException("Windows did not make a job for the AI processes, error " + Marshal.GetLastPInvokeError());
    }

    private List<Process> Children()
    {
        var ids = new nint[256];
        if (!QueryInformationJobObject(job, 3, ids, ids.Length * nint.Size, 0)) return new();
        // Two 32-bit counts come first, then the process ids.
        return ids.Skip(1).Take((int)(ids[0] >> 32)).Where(id => id != Environment.ProcessId).Select(id => { try { return Process.GetProcessById((int)id); } catch (ArgumentException) { return null; } }).OfType<Process>().ToList();
    }

    /// <summary>Waits for the processes of this run to end and ends the rest. Returns the names of those.</summary>
    public async Task<string> End(int waitMs = 5000)
    {
        for (int ms = 0; ms < waitMs && Children().Count > 0; ms += 100) await Task.Delay(100);
        var left = new List<string>();
        foreach (var p in Children()) try { left.Add(p.ProcessName); p.Kill(true); } catch (Exception) { /* It ended by itself just now. */ }
        return string.Join(", ", left);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint LeastWorkingSet, MostWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong Io1, Io2, Io3, Io4, Io5, Io6;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObjectW(nint security, nint name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(nint job, int kind, ref Limits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool QueryInformationJobObject(nint job, int kind, [Out] nint[] ids, int size, nint returned);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(nint job, nint process);
}
