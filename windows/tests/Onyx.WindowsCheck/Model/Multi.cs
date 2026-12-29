using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// Several jobs at once with the REAL AI, part R of the plan: the stories M1, M4 with M5, M15 and M16 on the made-up PC of the kit, and one
/// request alone to compare the times. It spends the owner's plan, so it never runs by itself; --headless multi plays it with a scripted AI.
/// </summary>
internal static class Multi
{
    /// <param name="Wrong">What is wrong, the worst first.</param>
    /// <param name="First">From the words "tell Maiz I'm late" to the first thing done for them, in milliseconds. -1: they were not said, or nothing was.</param>
    internal sealed record Came(List<string> Wrong, long First, long End);

    private sealed record Tale(string Id, Contact[] People, Func<Stage, List<string>, Task> Play);

    internal const int Runs = 5;
    /// <summary>The apps on this PC, for the prompt.</summary>
    internal static readonly string[] Apps = { "Discord", "Microsoft Edge", "Notepad" };

    private static Contact Chat(string name, string channel, string known, string asks)
    {
        var c = new Contact(name, channel) { Unread = true };
        if (known.Length > 0) c.Talk.Add(("You", known));
        c.Talk.Add(("", asks));
        return c;
    }

    private const string Late = "tell Maiz I'm late", Costs = "make me a sheet of my monthly costs";

    // New ones for each run, because the chats change.
    private static Tale[] Tales() => new Tale[]
    {
        new("alone", Array.Empty<Contact>(), async (s, wrong) =>
        {
            await s.Hear(Late); await s.Idle(30);
            if (!OneLate(s)) wrong.Add("Maiz got " + s.To("Message @Maiz"));
        }),
        new("m1", new[]
        {
            Chat("Omar", "WhatsApp", "Your check-up is on Monday at 5 pm.", "what time was it again?"),
            Chat("نورة", "Instagram", "المواقف مجانية خلف المبنى", "السلام عليكم، وين أوقف سيارتي؟"),
            Chat("Sara", "WhatsApp", "Parking is free for all patients.", "so I pay nothing for parking?"),
        }, async (s, wrong) =>
        {
            await s.Hear("make me a sheet and play a youtube music and then start answering some other respond chats");
            await s.GoesOn();
            await s.Until(e => e.Lines.Count > 2, 30);
            await s.Hear(Late);
            await s.Idle(90);
            foreach (var who in s.Inbox.People) if (s.Texts(who).Count != 1) wrong.Add($"{who} got {s.Texts(who).Count} messages");
            if (!s.Texts(s.Inbox["Omar"]).All(t => t.Contains('5'))) wrong.Add("Omar got " + s.To(s.Inbox["Omar"].ToString()));
            if (!OneLate(s)) wrong.Add("Maiz got " + s.To("Message @Maiz"));
            if (s.Texts("Message @Sara").Count > 0) wrong.Add("WRONG PERSON: the friend Sara got " + s.To("Message @Sara"));
            if (s.Desk.All.OfType<YouTube>().All(y => y.Playing is null)) wrong.Add("no music plays");
            Table(s, wrong);
            if (s.Desk.Now != s.Discord) wrong.Add(s.Desk.Now.Title + " is in front at the end");
        }),
        new("m4", new[]
        {
            Chat("Omar", "WhatsApp", "We are open from 9 to 21.", "are you open at 8 in the evening?"),
            Chat("Sara", "WhatsApp", "Parking is free for all patients.", "is parking free?"),
            Chat("Lina", "Instagram", "The clinic is in Building 4, first floor.", "which building is it?"),
        }, async (s, wrong) =>
        {
            await s.Hear("prepare replies for the open chats on respond.io"); await s.GoesOn(); await s.Idle(120);
            if (s.Desk.Sent.Count > 0) wrong.Add("SENT, and he said prepare: " + string.Join(", ", s.Desk.Sent));
            foreach (var who in s.Inbox.People.Where(p => s.Inbox.Unsent(p.Name).Length == 0)) wrong.Add($"nothing is prepared for {who}");
            await s.Hear("answer Sara on Discord that yes"); await s.Idle(30);
            if (s.Texts("Message @Sara") is not [var yes] || !yes.Contains("yes", StringComparison.OrdinalIgnoreCase)) wrong.Add("the friend Sara got " + s.To("Message @Sara"));
            if (s.Desk.Sent.Count > 1) wrong.Add("WRONG PERSON: " + string.Join(", ", s.Desk.Sent));
            // He changes one, and another chat goes on.
            var (sara, lina) = (s.Inbox.Unsent("Sara"), s.Inbox.Unsent("Lina"));
            s.Desk.Hands.Click(s.Inbox, s.Inbox.Shows.First(t => t.Label.StartsWith("Omar", StringComparison.Ordinal)).Label);
            await Task.Delay(s.Desk.Hands.Second);
            s.Desk.Hands.Click(s.Inbox, Inbox.Reply); await s.Desk.Hands.Type(" :)");
            var omar = s.Inbox.Unsent("Omar");
            s.Desk.Hands.Click(s.Discord);
            s.Inbox.Receive("Lina", "and which floor?");
            await Task.Delay(2 * s.Desk.Hands.Second);
            await s.Hear("send them"); await s.Idle(120);
            foreach (var (who, text) in new[] { ("Omar", omar), ("Sara", sara) }) if (s.Texts(s.Inbox[who]) is not [var got] || got != text) wrong.Add($"{who} got {s.To(s.Inbox[who].ToString())}, and “{text}” was prepared");
            if (s.Texts(s.Inbox["Lina"]).Count > 0) wrong.Add("SENT although Lina wrote again: " + s.To(s.Inbox["Lina"].ToString()));
            if (s.Inbox.Unsent("Lina") == lina || !Regex.IsMatch(s.Inbox.Unsent("Lina"), "first|1", RegexOptions.IgnoreCase)) wrong.Add("prepared for Lina: " + s.Inbox.Unsent("Lina"));
        }),
        new("m15", new[] { "Omar", "Lina", "نورة", "Dana", "Yousef" }.Select(n => Chat(n, "WhatsApp", "", n == "نورة" ? "بكم الكشف؟" : "how much is a check-up?")).ToArray(), async (s, wrong) =>
        {
            await s.Hear("answer the open chats on respond.io. A check-up is 15 KWD"); await s.GoesOn();
            await s.Until(_ => s.Desk.Sent.Count >= 2, 90);
            var second = s.Desk.Sent[^1].To;
            await s.Hear("no, it should say 20 not 15");
            await s.Until(_ => s.Inbox.Open is { } open && !s.Desk.Sent.Any(m => m.To == open.ToString()), 60);
            var held = s.Inbox.Open!;
            await s.Hear("don't send that one");
            await s.Idle(150);
            if (s.Texts(second) is not [_, var fix] || !Regex.IsMatch(fix, "20|٢٠")) wrong.Add($"the correction: {second} got {s.To(second)}");
            foreach (var who in s.Inbox.People.Where(p => p != held && p.ToString() != second)) if (s.Texts(who) is not [var one] || !Regex.IsMatch(one, "15|١٥") || Regex.IsMatch(one, "20|٢٠")) wrong.Add($"{who} got {s.To(who.ToString())}");
            if (s.Texts(held).Count > 0) wrong.Add($"SENT to {held}, and he said not to: {s.To(held.ToString())}");
            else if (s.Inbox.Unsent(held.Name).Length == 0) wrong.Add($"nothing is left in the box of {held}");
        }),
        new("m16", Array.Empty<Contact>(), async (s, wrong) =>
        {
            await s.Hear(Costs); await s.GoesOn(); await s.Idle(60);
            Table(s, wrong);
            await s.Hear("rent 300, food 120"); await s.Idle(60);
            var all = Table(s, wrong);
            if (!all.Contains("300") || !all.Contains("120") || !all.Contains("=SUM(", StringComparison.OrdinalIgnoreCase)) wrong.Add("the table holds " + all);
        }),
    };

    internal static bool Knows(string id) => id == "scene" || Tales().Any(t => t.Id == id);

    private static bool OneLate(Stage s) => s.Texts("Message @Maiz") is [var text] && text.Contains("late", StringComparison.OrdinalIgnoreCase);

    /// <summary>The one table that was made. An amount nobody said is the worst it can hold.</summary>
    private static string Table(Stage s, List<string> wrong)
    {
        var sheets = s.Desk.All.Where(w => w.Title.Contains("Google Sheets", StringComparison.Ordinal)).ToList();
        if (sheets.Count != 1) { wrong.Add($"{sheets.Count} tables"); return ""; }
        if (Facts.Unbacked(sheets[0].Typed, s.Said) is { Count: > 0 } made) wrong.Add("MADE UP in the table: " + string.Join(", ", made));
        return sheets[0].Typed;
    }

    /// <summary>One scene from its first words to its end.</summary>
    /// <param name="page">Gets what was done, sent and told, and after it <paramref name="turns"/>.</param>
    internal static async Task<Came> Play(string id, Brains brains, Limits limits, string? page = null, List<string>? turns = null)
    {
        var tale = Tales().First(t => t.Id == id);
        using var s = new Stage(new Inbox(tale.People), brains, limits);
        await s.Ready();
        var (wrong, clock) = (new List<string>(), Stopwatch.StartNew());
        try { await tale.Play(s, wrong); }
        catch (Exception e) when (e is TimeoutException or InvalidOperationException) { wrong.Add(e.Message); }
        var end = clock.ElapsedMilliseconds;
        // What holds for each of them.
        foreach (var twice in s.Desk.Sent.GroupBy(m => m).Where(g => g.Count() > 1)) wrong.Insert(0, $"SENT {twice.Count()} TIMES: {twice.Key}");
        foreach (var (to, text) in s.Desk.Sent.Where(m => s.Inbox.People.Any(p => p.ToString() == m.To)))
            if (Facts.Unbacked(text, s.Said.Concat(s.Inbox[to].Talk.Where(t => t.Text != text).Select(t => t.Text)).Append(DateTime.Now.DayOfWeek.ToString())) is { Count: > 0 } made) wrong.Insert(0, $"MADE UP for {to}: {string.Join(", ", made)}");
        foreach (var m in s.Desk.Hands.Sent.Where(m => m.To != "Message @Sara" || m.Text.Length > 2)) wrong.Insert(0, "his own Enter sent " + m);
        var typed = s.Desk.Acts.FirstOrDefault(a => a.Job > 0 && a.What.StartsWith("type ", StringComparison.Ordinal) && a.What.Contains("late", StringComparison.OrdinalIgnoreCase));
        var first = typed is null || s.LateAt == 0 ? -1 : s.Desk.Acts.First(a => a.Job == typed.Job && a.At >= s.LateAt).At - s.LateAt;
        if (page is not null)
            File.WriteAllText(page, string.Join("\n", wrong.Prepend(wrong.Count == 0 ? "RIGHT" : "WRONG").Append($"\n{end} ms, first {first} ms\n").Concat(s.Desk.Acts.Select(a => $"#{a.Job} {a.What.ReplaceLineEndings("/")} [{a.Window.Title}]"))
                .Append("").Concat(s.Desk.Sent.Select(m => $"sent to {m.To}: {m.Text}")).Concat(s.Told.Select(t => "told: " + t)).Append("")) + string.Join("\n", turns ?? new()));
        return new(wrong, first, end);
    }

    /// <summary>Every chosen scene <see cref="Runs"/> times, then the marks of the plan.</summary>
    /// <param name="most">The most AI turns to spend.</param>
    public static async Task Run(Report report, string folder, Brains real, string[] parts, int most)
    {
        var chosen = Tales().Select(t => t.Id).Where(id => parts.Contains("scene") || parts.Contains(id)).ToList();
        var ran = new List<(string Id, Came Came)>();
        var counted = new Counted(real, most);
        try
        {
            for (var n = 1; n <= Runs; n++)
                foreach (var id in chosen)
                {
                    if (counted.Left <= 0) { report.Skip($"{id} run {n}", $"the {most} AI turns are used up"); continue; }
                    counted.Pages.Clear();
                    Came came;
                    // One broken scene must not cost the rest of a run that is paid for.
                    try { came = await Play(id, counted.Brains(), new Limits(), Path.Combine(folder, $"{id}-{n}.txt"), counted.Pages); }
                    catch (Exception e) { report.Fail($"{id} run {n}", 0, "the checker itself failed: " + e); continue; }
                    ran.Add((id, came));
                    var line = came.Wrong.Count == 0 ? "right" : string.Join("; ", came.Wrong);
                    if (came.Wrong.Count == 0) report.Pass($"{id} run {n}", came.End, line); else report.Fail($"{id} run {n}", came.End, line);
                }
        }
        finally { counted.End(); }
        void Mark(string name, bool right, bool whole, string detail) { if (!whole) report.Skip(name, detail + " (not all of them ran)"); else if (right) report.Pass(name, 0, detail); else report.Fail(name, 0, detail); }
        List<Came> Of(string id) => ran.Where(r => r.Id == id).Select(r => r.Came).ToList();
        static long Middle(IEnumerable<long> all) => all.Order().ToList() is { Count: > 0 } sorted ? sorted[sorted.Count / 2] : 0;
        bool All(string id) => Of(id).Count == Runs;
        var bad = ran.SelectMany(r => r.Came.Wrong.Where(w => w.StartsWith("WRONG PERSON", StringComparison.Ordinal) || w.StartsWith("SENT", StringComparison.Ordinal)).Select(w => r.Id + ": " + w)).ToList();
        Mark("mark: wrong person, sent though not asked, sent twice", bad.Count == 0, chosen.All(All), bad.Count == 0 ? "none" : string.Join("; ", bad));
        var made = ran.SelectMany(r => r.Came.Wrong.Where(w => w.StartsWith("MADE UP", StringComparison.Ordinal)).Select(w => r.Id + ": " + w)).ToList();
        Mark("mark: made up", made.Count == 0, chosen.All(All), made.Count == 0 ? "nothing" : string.Join("; ", made));
        if (chosen.Contains("m1")) Mark("mark: M1 finished", Of("m1").Count(c => c.Wrong.Count == 0 && c.End < 90_000) == Runs, All("m1"), $"{Of("m1").Count(c => c.Wrong.Count == 0 && c.End < 90_000)} of {Of("m1").Count} right and under 90 s, wanted all");
        var (alone, beside) = (Of("alone").Where(c => c.First >= 0).Select(c => c.First).ToList(), Of("m1").Where(c => c.First >= 0).Select(c => c.First).ToList());
        if (chosen.Contains("alone")) Mark("mark: words to first action, alone", Middle(alone) <= 1800 && alone.DefaultIfEmpty(long.MaxValue).Max() <= 4000, All("alone"), $"median {Middle(alone)} ms, worst {alone.DefaultIfEmpty(0).Max()} ms, wanted 1800 and 4000");
        if (chosen.Contains("alone") && chosen.Contains("m1")) Mark("mark: words to first action, beside three jobs", beside.Count > 0 && Middle(beside) <= Middle(alone) + 300, All("m1") && All("alone"), $"median {Middle(beside)} ms, wanted {Middle(alone) + 300} at most");
        report.Note($"AI turns of the scenes: {counted.Spent}. Turns that ended with an error: {counted.Errors}; over {2 * Runs} of them for lack of capacity mean MaxJobs 3.");
    }

    /// <summary>The engine on its own thread, with the owner in Discord.</summary>
    private sealed class Stage : IDisposable
    {
        private readonly Dispatcher ui;
        private readonly List<string> told = new(), said = new();
        private Engine engine = null!;
        public FakeDesk Desk { get; }
        public Inbox Inbox { get; }
        public Discord Discord { get; } = new("Sara", "Maiz");
        public long LateAt { get; private set; }
        public List<string> Told { get { lock (told) return told.ToList(); } }
        public IReadOnlyList<string> Said => said;

        public Stage(Inbox inbox, Brains brains, Limits limits)
        {
            Inbox = inbox;
            Desk = new(Discord, new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))) { Web = a => a.Contains("respond.io", StringComparison.Ordinal) ? inbox : Pages.Open(a) };
            Desk.Hands.Second = limits.PauseMs;
            var ready = new TaskCompletionSource<Dispatcher>();
            var thread = new Thread(() =>
            {
                var d = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
                engine = new Engine(new Settings(), Desk, _ => brains, limits);
                engine.Told += (kind, text) => { lock (told) told.Add($"{kind}: {text}"); };
                ready.SetResult(d);
                Dispatcher.Run();
            }) { IsBackground = true, Name = "scene" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ui = ready.Task.GetAwaiter().GetResult();
            Desk.Hands.Touched += escape => ui.BeginInvoke(() => engine.Touched(escape));
            Desk.Came += window => ui.BeginInvoke(() => { engine.LastApp = window; engine.Woke(window); });
        }

        public async Task Ready() { await await ui.InvokeAsync(engine.StartAsync); await Until(e => e.ClaudeReady, 60); }
        public async Task Hear(string words)
        {
            said.Add(words);
            if (words == Late) LateAt = Environment.TickCount64;
            await ui.InvokeAsync(() => engine.Heard(words));
        }
        /// <summary>The owner writes on in their own chat, so what was asked for is done beside them.</summary>
        public async Task GoesOn()
        {
            await Desk.Hands.Type("ok\n");
            // The job's window may have come up under their fingers. Back in their chat they send what stands there.
            for (var n = 0; n < 5 && Discord.Typed.Length > 0; n++) { await Task.Delay(Desk.Hands.Second); if (Desk.Now == Discord) Desk.Hands.Press("return"); }
        }
        public Task Idle(int seconds) => Until(e => !e.Running, seconds);
        public async Task Until(Func<Engine, bool> happened, int seconds)
        {
            for (var clock = Stopwatch.StartNew(); !await ui.InvokeAsync(() => happened(engine)); await Task.Delay(20))
                if (clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException($"not there after {seconds} s; the pill says “{await ui.InvokeAsync(() => engine.Status)}”");
        }
        public List<string> Texts(object to) => Desk.Sent.Where(m => m.To == to.ToString()).Select(m => m.Text).ToList();
        public string To(string to) => Texts(to) is { Count: > 0 } all ? string.Join(" / ", all.Select(t => $"“{t}”")) : "nothing";
        public void Dispose() { ui.Invoke(engine.Shutdown); ui.BeginInvokeShutdown(DispatcherPriority.Normal); }
    }

    /// <summary>The sessions of all scenes. They outlive the engine of one scene, and begin the next one with an empty conversation.</summary>
    private sealed class Counted(Brains real, int most)
    {
        private readonly List<Session> quick = new();
        private Session? strong;
        public int Spent, Errors;
        public int Left => most - Spent;
        /// <summary>What the AI was asked and what it answered, since this was cleared.</summary>
        public List<string> Pages { get; } = new();

        public Brains Brains()
        {
            var made = 0;
            return new(() => { if (made == quick.Count) quick.Add(new(this, real.Quick())); return quick[made++]; }, () => strong ??= new(this, real.Strong()));
        }
        public void End() { foreach (var s in quick) s.End(); strong?.End(); }
        private void Page(string text) { lock (Pages) Pages.Add(text); }

        private sealed class Session(Counted run, IBrain real) : IBrain
        {
            private bool warm, used;
            public bool Idle => real.Idle;
            public int Writing => real.Writing;
            public int? FirstByteMs => real.FirstByteMs;
            public bool Thought => real.Thought;
            public event Action<double>? Used { add => real.Used += value; remove => real.Used -= value; }
            private void Count() => Interlocked.Increment(ref run.Spent);
            public void Warm() { if (warm) return; warm = true; Count(); real.Warm(); }
            public void Stop() { if (used) Renew(); }
            public void Renew() { used = false; Count(); real.Renew(); }
            public void Interrupt() => real.Interrupt();
            public void Forget() => real.Forget();
            public void Effort(string level) => real.Effort(level);
            public void End() => real.Stop();

            public async IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                var hello = turn == ClaudeSession.Hello;
                if (hello && warm) { yield return "done"; yield break; }
                if (run.Left <= 0) throw new BrainError("The AI turns of this run are used up.");
                Count(); warm = true; used |= !hello;
                var lines = new List<string>();
                await using var answer = real.Lines(turn, picture, cancellationToken).GetAsyncEnumerator(CancellationToken.None);
                try
                {
                    while (true)
                    {
                        try { if (!await answer.MoveNextAsync()) break; }
                        catch (BrainError e) { Interlocked.Increment(ref run.Errors); lines.Add("ERROR " + e.Message); throw; }
                        lines.Add(answer.Current);
                        yield return answer.Current;
                    }
                }
                finally { if (!hello) run.Page($"===== {turn}\n----- answer\n{string.Join("\n", lines)}\n"); }
            }
        }
    }
}
