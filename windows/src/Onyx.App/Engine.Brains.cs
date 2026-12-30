using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The AI sessions: starting them with the installed app names, checking the sign-in, changing to another AI.</summary>
internal sealed partial class Engine
{
    public const string InstallText = "Claude Code for Windows is not installed. Open PowerShell and run: irm https://claude.ai/install.ps1 | iex. Then run claude and sign in.";
    public const string SignInText = "Open PowerShell, run claude and sign in, then try again.";
    public const string KeyText = "Check the API key and its credit in the Claude Console.";

    /// <summary>What the page Mind says about the AI.</summary>
    public string Claude { get; private set; } = "Checking Claude Code for Windows";
    public bool ClaudeReady { get; private set; }

    /// <summary>Raised on a worker thread when the installed app names are known.</summary>
    public event Action<IReadOnlyList<string>>? AppsLoaded;

    private readonly Func<IReadOnlyList<string>, Brains>? makeBrains;
    private Pool? pool;
    /// <summary>Bumped when the AI sessions are replaced, so a check of old sessions does not report on the new ones.</summary>
    private int brainsVersion;
    private IReadOnlyList<string> appNames = Array.Empty<string>();
    /// <summary>The installed apps are known.</summary>
    private bool loaded;

    private bool Ready => loaded && pool is not null;
    private bool OnClaude => settings.Model.Kind == ModelKind.Claude;
    /// <summary>The AI may ask for pictures of the screen.</summary>
    private bool Sees => settings.Pictures && (OnClaude || settings.Model.Sees);
    private static string BrainFolder => Path.Combine(Settings.LocalFolder, "brain");

    /// <summary>
    /// Reads the installed apps (their names go in the AI's instructions), starts the AI and checks the Claude sign-in.
    /// The app names of the last start are kept in a file (<see cref="AppNameCache"/>), so Claude Code can start and spend
    /// its slow first turn while the apps are still being read. When the apps on this PC changed, the sessions start again
    /// with the new names. On the first start there is no file, and the AI starts after the apps, as before.
    /// </summary>
    public async Task StartAsync()
    {
        try
        {
            var clock = Stopwatch.StartNew();
            var loading = desk.LoadApps();
            LoadTaiba();
            var cached = AppNameCache.Read(Path.Combine(BrainFolder, AppNameCache.FileName));
            if (cached.Count > 0)
            {
                // A failure here is reported once the apps are read, by the start below.
                try { UseBrains(cached); }
                catch (BrainError) { cached.Clear(); }
            }
            var found = await loading;
            var appsMs = clock.Elapsed.TotalMilliseconds;
            var names = AppNameCache.Clean(found);
            // Only the instructions matter: the same instructions mean the early sessions are the right ones.
            // Requests wait for the apps (Ready), so no request can be using the early sessions when they are replaced here:
            // loaded is set only after the swap. UseBrains marks the AI as checking (not ready) until the new check ends.
            var early = cached.Count > 0 && AppNameCache.SamePrompt(cached, names);
            // A choice that cannot start says why, and the owner can still make another one.
            if (!early && !Running) Renew(names);
            else if (!early) Native.Log("start", new InvalidOperationException("a request ran before the apps were read"));
            loaded = true;
            AppsLoaded?.Invoke(found.ToArray());
            AppNameCache.Write(Path.Combine(BrainFolder, AppNameCache.FileName), names);
            AppLog.Info("start", $"apps read in {(int)appsMs} ms ({names.Count}); AI started {(early ? "before" : "after")} the apps");
        }
        catch (Exception e)
        {
            Native.Log("start", e);
            SetClaude("Onyx could not start. Right-click its icon next to the clock, choose Quit Onyx and open it again.", false);
        }
    }

    private void SetClaude(string text, bool ready) { Claude = text; ClaudeReady = ready; Changed?.Invoke(); }

    /// <summary>The owner chose another AI in the settings. What runs now stops, because it uses the old one.</summary>
    public void ChangeBrains()
    {
        if (Running) Halt();
        Renew(appNames);
    }

    private void Renew(IReadOnlyList<string> names)
    {
        try { UseBrains(names); }
        catch (BrainError e) { StopBrains(); SetClaude(e.Message, false); }
    }

    private void StopBrains()
    {
        brainsVersion++;
        EndPair("stopped"); EndTalkers();
        pool?.Stop();
        pool = null;
    }

    /// <summary>Starts new AI sessions with these app names, stops any earlier ones, and checks the sign-in.</summary>
    private void UseBrains(IReadOnlyList<string> names)
    {
        // Also when the choice below fails: the next one still needs them.
        appNames = names;
        var old = pool;
        var brains = makeBrains?.Invoke(names) ?? settings.Model.Brains(BrainFolder, names, Key(settings.Model), settings.Wit);
        // A server has its own limit: a model on this PC may load for a minute first.
        var next = pool = new Pool(brains, limits.FreshHoldMs, OnClaude ? limits.NoAnswerMs : Timeout.Infinite);
        var ui = SynchronizationContext.Current;
        next.Used += share => ui?.Post(_ => { if (pool == next) Spent(share); }, null);
        next.Began += Began;
        next.Began += (_, _) => { if (pool == next && !ClaudeReady) Answers(next); };
        next.Writes += Writes;
        next.Says += words => { if (pool == next) WillSay?.Invoke(words); };
        brainsVersion++;
        old?.Stop();
        _ = CheckClaude();
    }

    /// <summary>As <see cref="IBrain.Says"/>. Maybe nobody will hear it: it can be of a plan that is for nothing.</summary>
    public event Action<string>? WillSay;

    /// <summary>The owner has been told that the plan is nearly used up.</summary>
    private bool warned;

    private async void Spent(double share)
    {
        const double Most = 0.9;
        PlanUsed = share;
        var before = warned;
        warned = share >= Most;
        if (!warned || before) return;
        // This comes with the last line of a turn, and what the request says then would cover it.
        while (Visible || Running) await Task.Delay(100);
        Finish("Your Claude plan is 90 % used", longer: true);
    }

    /// <summary>The first line of a turn is there. Only the first round counts, and not one that a plan from before the last word answered.</summary>
    private static void Began(object job, IBrain brain)
    {
        if (job is Job { Mark.Rounds: 1 } j) (j.FirstByte, j.Thought) = (brain.FirstByteMs, brain.FirstByteMs is null ? null : brain.Thought);
    }

    private sealed partial class Job
    {
        /// <summary>What its line on the pill said before <see cref="Writes"/>.</summary>
        public string? LineBefore { get; set; }
        /// <summary>For the request of an early plan, which never runs: the one that uses the plan.</summary>
        public Job? Real { get; set; }
    }

    /// <summary>A long line is being written, or (0) is there. Only its length is shown: what it says may still be refused.</summary>
    private void Writes(object job, int letters)
    {
        // An early plan is for nobody yet.
        var j = ((Job)job).Real ?? (Job)job;
        if (j.Id == 0) return;
        // What is being said to the owner stays until it is read.
        if (letters > 0 && !Says) { j.LineBefore ??= j.Line; Show(j, $"Writing, {letters} letters"); }
        else if (letters == 0 && j.LineBefore is { } line)
        {
            (j.Line, j.LineBefore) = (line, null);
            // Not by Show: talk in the room stays off the pill.
            if (hide is null) Calm(); else Draw();
        }
    }

    /// <summary>The key that was saved for exactly this server.</summary>
    private static string? Key(ModelChoice choice) => choice.KeyName is { } server ? Secrets.Store.Get(server) : null;

    /// <summary>
    /// Finds claude.exe, then spends the slow first turn now (the Mac warms the same way). A failure here means not installed
    /// or not signed in. The second quick session warms at the same time, as on the Mac, instead of after the check. The strong one follows
    /// once it succeeded, and the other quick ones when somebody speaks (<see cref="Pool.Wake"/>).
    /// Another server is asked for its models, which is free, and a local model is loaded.
    /// </summary>
    /// <param name="tries">So many checks before it failed, and it is done again by itself. The page then keeps what it says.</param>
    public async Task CheckClaude(int tries = 0)
    {
        if (pool is not { } mine) return;
        checks++;
        var version = brainsVersion;
        var clock = Stopwatch.StartNew();
        if (!OnClaude && makeBrains is null)
        {
            var choice = settings.Model;
            SetClaude("Checking " + choice.Model, false);
            var wrong = await ServerSession.Check(choice, Key(choice));
            if (version != brainsVersion) return;
            if (wrong is null) mine.Fast.Warm();
            SetClaude(wrong ?? $"{ModelChoice.ServerName(choice.Server())} is ready with {choice.Model}", wrong is null);
            return;
        }
        try
        {
            if (makeBrains is null && ClaudeSession.Executable() is null) { SetClaude(InstallText, false); return; }
        }
        catch (BrainError e) { SetClaude(e.Message, false); return; }
        if (tries == 0) SetClaude("Checking Claude Code for Windows", false);
        // The second quick session has its own slow first turn. Spend it now too, alongside the check.
        mine.Spare.Warm();
        try
        {
            await foreach (var _ in mine.Fast.Lines(ClaudeSession.Hello)) { }
            if (version != brainsVersion) return;
            Answers(mine);
            AppLog.Info("claude", $"ready in {(int)clock.Elapsed.TotalMilliseconds} ms");
        }
        // A request that was answered meanwhile knows better.
        catch (BrainError e) { if (version != brainsVersion || ClaudeReady) return; SetClaude(Explain(e), false); if (!Trouble.Lasts(e)) ChecksAgain(tries); }
        catch (OnyxError) { if (version != brainsVersion || ClaudeReady) return; SetClaude("Claude did not answer in time. Check again.", false); ChecksAgain(tries); }
        catch (OperationCanceledException) { if (version != brainsVersion || ClaudeReady) return; SetClaude("Claude Code for Windows is installed", false); }
    }

    /// <summary>Counts the checks of the AI, so that only the last one is done again.</summary>
    private int checks;
    private const int MostCheckMs = 600_000;

    /// <summary>The internet may not be there yet when Windows starts, and an outage passes. Until then nothing else would ask again.</summary>
    private async void ChecksAgain(int tries)
    {
        var last = checks;
        do await Task.Delay((int)Math.Min((long)limits.CheckAgainMs << Math.Min(tries, 10), MostCheckMs));
        // A request that runs there tells it too.
        while (last == checks && !ClaudeReady && pool is { Fast.Idle: false });
        if (last == checks && !ClaudeReady) _ = CheckClaude(tries + 1);
    }

    /// <summary>The AI answered, the check or a request.</summary>
    private void Answers(Pool mine)
    {
        mine.Strong.Warm();
        SetClaude(!OnClaude && makeBrains is null ? $"{ModelChoice.ServerName(settings.Model.Server())} is ready with {settings.Model.Model}"
            : settings.Model.Paid ? "Claude, paid with your API key" : "Claude Code for Windows, signed in", true);
    }

    /// <summary>The session for the job's next round: its own, else an idle one. One quick session stays idle and warm for the next sentence.</summary>
    private IBrain Take(Job j, Lane lane) { Rouse(); return j.Brain = pool!.Take(j, lane, j.Text, fresh: j.Mark.Rounds == 0, list: j.List is not null); }

    /// <summary>The owner begins to speak or to type, so more than one session may be needed soon.</summary>
    public void Rouse() => pool?.Wake();

    /// <summary>The job needs its session no more. A turn that still runs is interrupted.</summary>
    /// <param name="renew">It starts again with an empty conversation, as after every chat of a list.</param>
    private void Give(Job j, bool renew) { pool?.Give(j, renew); j.Brain = null; }

    private string Explain(BrainError e)
    {
        if (!OnClaude) return e.Message;
        try { if (ClaudeSession.Executable() is null) return InstallText; }
        catch (BrainError cmd) { return cmd.Message; }
        return Trouble.SignedOut(e) || settings.Model.Paid && Trouble.Lasts(e) ? e.Message + " " + (settings.Model.Paid ? KeyText : SignInText) : e.Message;
    }
}

/// <summary>
/// The AI sessions, and which job has which: <see cref="Quick"/> quick ones, of which one is always left idle for the next sentence, and a
/// strong one for one hard request at a time. Each turn also gets its limit here. Only the UI thread takes, gives and asks.
/// </summary>
internal sealed class Pool
{
    /// <summary>Four for jobs and one for the next sentence.</summary>
    public const int Quick = 5;
    /// <summary>So many of them are ready while nobody asks for anything: one answers, and one is left for the next sentence. A program takes 180 MB.</summary>
    private const int Resting = 2;
    /// <summary>How long after the last sign of the owner the others end.</summary>
    private const int RestMs = 600_000;

    private readonly List<Seat> quick;
    private readonly Seat strong;
    private readonly int holdMs, noAnswerMs;
    /// <summary>What <see cref="Guess"/> gave away and nobody has taken over.</summary>
    private readonly HashSet<Seat> guesses = new();
    private readonly int restMs;
    private long needed;
    private bool awake, stopped;

    /// <param name="holdMs"><see cref="Limits.FreshHoldMs"/>.</param>
    /// <param name="noAnswerMs"><see cref="Limits.NoAnswerMs"/>.</param>
    /// <param name="restMs"><see cref="RestMs"/>. The checks pass less.</param>
    public Pool(Brains brains, int holdMs, int noAnswerMs, int restMs = RestMs)
    {
        (this.holdMs, this.noAnswerMs, this.restMs) = (holdMs, noAnswerMs, restMs);
        quick = Enumerable.Range(0, Quick).Select(_ => new Seat(this, brains.Quick())).ToList();
        strong = new Seat(this, brains.Strong());
        foreach (var brain in Others.Append(quick[0].Brain)) { brain.Used += share => Used?.Invoke(share); brain.Says += words => Says?.Invoke(words); }
    }

    public IBrain Fast => quick[0];
    public IBrain Spare => quick[1];
    public IBrain Strong => strong;
    /// <summary>Every session but the first, each once: a server's quick ones are all the same.</summary>
    public IEnumerable<IBrain> Others => quick.Append(strong).Select(s => s.Brain).Distinct().Where(b => b != quick[0].Brain);
    /// <summary><see cref="IBrain.Used"/> of any of them.</summary>
    public event Action<double>? Used;
    /// <summary><see cref="IBrain.Says"/> of any of them.</summary>
    public event Action<string>? Says;
    /// <summary>The first line of a job's turn is there, with the session that wrote it.</summary>
    public event Action<object, IBrain>? Began;
    /// <summary>So many letters of a long line of this job are written. 0: the line is there.</summary>
    public event Action<object, int>? Writes;
    /// <summary>A line of so many letters is long, and how often its length is looked at.</summary>
    private const int LongLine = 80, LookMs = 1000;

    /// <summary>Starts the sessions that end while nobody asks for anything. They take two to three seconds, about as long as a sentence and its first answer.</summary>
    public async void Wake()
    {
        needed = Environment.TickCount64;
        if (awake) return;
        awake = true;
        // A server's sessions are all the same one, and that stays.
        var others = quick.Skip(Resting).Where(s => !quick.Take(Resting).Any(q => q.Brain == s.Brain)).ToList();
        foreach (var seat in others) seat.Warm();
        while (Environment.TickCount64 - needed is var gone && (gone < restMs || others.Exists(s => s.Job is not null || (guesses.Contains(s) && !s.Idle))))
            await Task.Delay((int)Math.Max(restMs - gone, 1000));
        awake = false;
        if (stopped) return;
        foreach (var seat in others) { seat.Stop(); seat.Clean = true; }
    }

    /// <summary>The session for the next turn of a job.</summary>
    /// <param name="fresh">The first turn of a request, which the owner waits for. It gets the reserve, too, and other jobs begin no turn until its first line.</param>
    /// <param name="list">A chat of a list: a session that has heard of no other chat, and not the reserve.</param>
    public IBrain Take(object job, Lane lane, string words, bool fresh, bool list = false)
    {
        var own = quick.Append(strong).FirstOrDefault(s => s.Job == job);
        var free = quick.Where(s => s.Job is null).ToList();
        var idle = free.Where(s => s.Idle).ToList();
        Seat seat;
        if (lane == Lane.Think && (own == strong || (strong.Job is null && strong.Idle))) seat = strong;
        else if (own is not null) seat = own.Idle || list || idle.Count < 2 ? own : idle[0];
        else if (list)
        {
            // With one idle session left, the chat waits for one that is starting again.
            seat = (idle.Count > 1 ? idle.Find(s => s.Clean) : null) ?? free.Find(s => !s.Idle) ?? idle.LastOrDefault() ?? quick[^1];
            // The one for the next chat starts while this one is answered.
            if (idle.Where(s => s != seat).ToList() is { Count: > 1 } rest && !rest.Exists(s => s.Clean)) rest[^1].Renew();
        }
        // shortcut: when every session has a job, one more waits behind the last; make more sessions if more than four jobs may run.
        else seat = idle.FirstOrDefault() ?? free.FirstOrDefault() ?? quick[^1];
        if (own != seat)
        {
            if (own is not null) Leave(own, false);
            seat.Job ??= job;
            if (list && !seat.Clean) seat.Renew();
        }
        seat.Clean = false;
        if (fresh) seat.Wait();
        // A quick session that has to think makes up for it with effort.
        seat.Effort(lane == Lane.Think && seat != strong ? "high" : Lanes.Effort(lane, words));
        return seat;
    }

    /// <summary>The job needs its session no more.</summary>
    public void Give(object job, bool renew)
    {
        if (quick.Append(strong).FirstOrDefault(s => s.Job == job) is { } seat) Leave(seat, renew);
    }

    private static void Leave(Seat seat, bool renew)
    {
        seat.Job = null;
        seat.Heard();
        // Nobody reads the rest. A server that answers several turns at once is always idle, and an interrupt would end those of other jobs.
        if (!seat.Idle) seat.Interrupt();
        if (renew) seat.Renew(); else seat.Forget();
    }

    /// <summary>
    /// A session for a plan that may be for nothing, and only when another session is idle, so the request itself never waits for a guess. While
    /// an older plan is still being written, for words that have changed since, one more is given when two others stay idle.
    /// </summary>
    /// <param name="plan">What <see cref="Writes"/> calls it.</param>
    public IBrain? Guess(object? plan = null)
    {
        guesses.RemoveWhere(s => s.Job is not null || s.Idle);
        var idle = quick.Where(s => s.Job is null && s.Idle).ToList();
        if (idle.Count < 2 + guesses.Count) return null;
        (idle[0].Clean, idle[0].Plan) = (false, plan);
        guesses.Add(idle[0]);
        return idle[0];
    }

    /// <summary>The first line of a job came another way: from a plan that was asked for before the last word.</summary>
    public void Heard(object job) => quick.Append(strong).FirstOrDefault(s => s.Job == job)?.Heard();

    public void Stop() { stopped = true; foreach (var seat in quick.Append(strong)) seat.Stop(); }

    /// <summary>One session as the engine uses it.</summary>
    private sealed class Seat(Pool pool, IBrain brain) : IBrain
    {
        public IBrain Brain => brain;
        public object? Job;
        /// <summary>What the last guess was for.</summary>
        public object? Plan;
        /// <summary>No request has had a turn in this conversation.</summary>
        public bool Clean = true;
        private TaskCompletionSource? first;
        private long since;

        /// <summary>The owner waits for the first line of what comes now.</summary>
        public void Wait() { first = new(TaskCreationOptions.RunContinuationsAsynchronously); since = Stopwatch.GetTimestamp(); }
        public void Heard() => first?.TrySetResult();
        private bool Waits => first is { Task.IsCompleted: false };

        public async IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var other in pool.quick.Append(pool.strong))
                if (!Waits && other.Waits && pool.holdMs - Stopwatch.GetElapsedTime(other.since).TotalMilliseconds is > 0 and var left)
                    await Task.WhenAny(other.first!.Task, Task.Delay((int)left, cancellationToken));
            var (job, begun, shown) = (Job ?? Plan, false, false);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            await using var lines = brain.Lines(turn, picture, limit.Token).GetAsyncEnumerator(limit.Token);
            while (true)
            {
                bool more;
                // Only while a line is waited for: the steps between two lines may take long.
                limit.CancelAfter(pool.noAnswerMs);
                try
                {
                    var next = lines.MoveNextAsync().AsTask();
                    for (int had = brain.Writing, now; !next.IsCompleted && await Task.WhenAny(next, Task.Delay(LookMs)) != next; had = now)
                    {
                        // Words that come are an answer, thinking alone is none.
                        if ((now = brain.Writing) <= had) continue;
                        limit.CancelAfter(pool.noAnswerMs);
                        if (now > LongLine && job is not null) { shown = true; pool.Writes?.Invoke(job, now); }
                    }
                    more = await next;
                }
                catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested) { throw new OnyxError("No answer"); }
                finally { Heard(); }
                limit.CancelAfter(Timeout.Infinite);
                if (shown) { shown = false; pool.Writes?.Invoke(job!, 0); }
                if (!begun && job is not null) { begun = true; pool.Began?.Invoke(job, brain); }
                if (!more) yield break;
                yield return lines.Current;
            }
        }

        public bool Idle => brain.Idle;
        public void Warm() => brain.Warm();
        public void Stop() => brain.Stop();
        public void Interrupt() => brain.Interrupt();
        public void Forget() => brain.Forget();
        public void Effort(string level) => brain.Effort(level);
        public void Renew() { Clean = true; brain.Renew(); }
    }
}
