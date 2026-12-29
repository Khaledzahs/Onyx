using System.Diagnostics;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// The floor: keys, mouse, focus, clipboard, front window and pictures, held by one job at a time and only for the lines of one plan. The AI
/// never thinks on it. While the owner works on, a turn waits for their pause, brings the job's window to the front, and always gives theirs back.
/// </summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>It has the floor. A pass that is over presses nothing.</summary>
        public Pass? Pass;
        /// <summary>When its words came, on <see cref="Environment.TickCount64"/> as the hook counts.</summary>
        public long SpokenAt = Environment.TickCount64;
        /// <summary>The owner works on while it runs, or other jobs do, so what they had in front comes back after every turn. Else it leaves in front what it opened, as they asked.</summary>
        public bool Gives;
        /// <summary>The title of its window when it last saw it.</summary>
        public string Titled = "";
        /// <summary>The title of the owner's window while the chat in it is one that this job opened there, so it is none of theirs to go back to.</summary>
        public string Leading = "";
        /// <summary>For the end of the report: the owner's window shows a chat that this job opened, and theirs could not be opened again.</summary>
        public string Away = "";
        /// <summary>The owner's window that the one of this job came up in front of while they touched nothing, since when, and what they had chosen last by then.</summary>
        public (nint Window, long At, (long, nint) Chose)? Over;
        /// <summary>The window they spoke in, when they were still there as the first turn began.</summary>
        public nint? Stood;
        /// <summary>They clicked in its window when so many steps were done, so another chat may be open there.</summary>
        public int? Astray;
        /// <summary>Runs while the app that this job opened may still come up with its own window.</summary>
        public Task? Starts;
        /// <summary>The last text it typed into a message box, to type it again when the owner's keys got in between.</summary>
        public (Step.Type Step, Shot? Shot)? Wrote;
        /// <summary>The same text once it was taken out of the box again, until it is back.</summary>
        public (Step.Type Step, Shot? Shot)? Again;
        /// <summary>The owner used the keyboard in one of its turns: their letters may stand in its box, or their Enter may have sent what stood there.</summary>
        public (string Letters, bool Enter)? Strays;
        public int Borrows, Collisions;
        /// <summary>The window of an administrator that Windows kept in front of the one of this job, and when it did.</summary>
        public (nint Window, long At)? Barred;
        /// <summary>The browser window that was opened for it. 0: none.</summary>
        public nint Own;
        /// <summary>A page has just opened behind the owner's window and may still be on its way.</summary>
        public bool Loads;
        /// <summary>For the step that runs now: it ends with the request, and when it takes too long.</summary>
        public CancellationTokenSource? Limit;
        public CancellationToken Token => Limit?.Token ?? Cts.Token;
    }

    /// <summary>Who has the floor, and what the owner had in front when that began.</summary>
    private sealed class Hold(Job job, Pass pass)
    {
        public Job Job => job;
        public Pass Pass = pass;
        public readonly long At = Environment.TickCount64;
        public nint Window;
        public string Title = "";
        /// <summary>Once a step ran in the owner's own window: how many were done before it. <see cref="Title"/> has the name above their chat by then, where the app's title names nobody.</summary>
        public int? Steps;
        public bool Nameless;
        /// <summary>What they had chosen last, and where their pointer was.</summary>
        public (long, nint) Chose;
        public PointD Pointer;
        /// <summary>The job's own window is in front, so one that comes now is its next one.</summary>
        public bool Follows;
        /// <summary>It began in the window that was in front, because the owner had touched nothing since they spoke.</summary>
        public bool InTheirs;
        /// <summary>The owner's message box holds text they have not sent.</summary>
        public bool Unsent;
        /// <summary>Keeps the owner's Enter from a text of the job.</summary>
        public IDisposable? Quiet;
    }

    private sealed record Waiter(Job Job, nint Window, Func<bool> Ready, TaskCompletionSource<Pass> Got);

    private Hold? hold;
    private readonly List<Waiter> queue = new();
    private bool polling;

    /// <summary>Waits until the job may use the PC. Every pass goes back through <see cref="Free"/>. One queue: what the owner does themselves first (dictation, a quick command), then words that were just spoken, then in the order in which they were spoken.</summary>
    /// <param name="window">The window the turn is for.</param>
    /// <param name="ready">Asked again and again until it is true. Meanwhile others may go first.</param>
    private Task<Pass> Floor(Job j, nint window, CancellationToken token, Func<bool>? ready = null)
    {
        token.ThrowIfCancellationRequested();
        j.Stood ??= (desk.Since(j.SpokenAt).What & His.Switch) == 0 ? owner : 0;
        // Not inside of Free, which the job before is still in.
        var me = new Waiter(j, window, ready ?? (() => true), new(TaskCreationOptions.RunContinuationsAsynchronously));
        queue.Add(me);
        var ends = token.Register(() => { queue.Remove(me); me.Got.TrySetCanceled(token); });
        _ = me.Got.Task.ContinueWith(_ => ends.Dispose(), TaskScheduler.Default);
        Next();
        return me.Got.Task;
    }

    private void Next()
    {
        if (hold is not null || queue.Count == 0) return;
        if (queue.OrderBy(Rank).ThenBy(w => w.Job.Id).FirstOrDefault(w => w.Ready()) is { } go)
        {
            queue.Remove(go);
            var window = owner;
            hold = new(go.Job, new(go.Job.Number, go.Window, go.Job.Cts.Token)) { Window = window, Title = desk.Title(window), Chose = desk.Chosen, Pointer = desk.Pointer };
            if (go.Got.TrySetResult(hold.Pass)) return;
            hold = null;
        }
        if (!polling) Poll();
    }

    private static int Rank(Waiter w) => w.Job.Id == 0 || w.Job.Passing ? 0 : w.Job.Mark.Steps == 0 ? 1 : 2;

    /// <summary>The owner's hands tell nobody when they rest, so whoever waits for that asks.</summary>
    private async void Poll()
    {
        polling = true;
        try { while (hold is null && queue.Count > 0) { await Task.Delay(20); Next(); } }
        finally { polling = false; }
    }

    private void Free(Pass pass)
    {
        if (hold is not { } mine || mine.Pass != pass) return;
        // Before anybody else can paste.
        desk.GiveBack();
        pass.Live = false;
        mine.Quiet?.Dispose();
        hold = null;
        Next();
    }

    // ---- the owner ---------------------------------------------------------------------------------------------

    /// <summary>The window of <see cref="owner"/>, and the last choice of theirs that is known.</summary>
    private nint theirs;
    private (long Count, nint Window) chosen;
    /// <summary>When they last clicked into a window or went to it, on <see cref="Environment.TickCount64"/>.</summary>
    private readonly Dictionary<nint, long> visited = new();

    /// <summary>
    /// The window the owner works in, where a new request, an early read and a picture question begin. While a job has the floor, and when a job's
    /// window came to the front by itself, it is the one they chose last.
    /// </summary>
    private nint owner => hold is null && desk.Front is { } f && !Lent(f) ? theirs = f.Hwnd : Away(theirs) ? LastApp : theirs;

    /// <summary>The app of that window. Null when it is closed or put away, as when nothing is open.</summary>
    private Front? OwnerApp => owner is var window && Away(window) ? null : desk.Of(window);

    /// <summary>The window is closed, or its program only hid it, in the tray for example. A panel of Windows counts while it is in front.</summary>
    private bool Closed(nint window) => !desk.Exists(window) || (desk.Aside(window) && desk.Foreground != window);
    /// <summary>The same, or the owner minimised it. It stays like that until they ask for it.</summary>
    private bool Away(nint window) => desk.Small(window) || Closed(window);

    /// <summary>It belongs to a job that works beside the owner, and they did not go there.</summary>
    private bool Lent(Front f) => theirs != 0 && f.Hwnd != theirs && jobs.Concat(past).Any(j => j.Gives && (j.Own == f.Hwnd || j.Home?.Same(f) == true));

    /// <summary>They clicked into a window or switched to one.</summary>
    private void Choice(nint _ = 0)
    {
        if (desk.Chosen is var now && now == chosen) return;
        var more = now.Count - chosen.Count;
        chosen = now;
        if (now.Window == 0) return;
        theirs = now.Window;
        // One was taken back.
        if (more < 0) return;
        visited[theirs] = Environment.TickCount64;
        // Between two choices they may have been anywhere.
        foreach (var j in jobs.Where(j => j.Home is { } home && (more > 1 || home.Hwnd == theirs))) { j.Astray = j.Trail.Count; j.Away = ""; visited[j.Home!.Hwnd] = visited[theirs]; }
    }

    /// <summary>They clicked into a window or switched to one since this turn began.</summary>
    private bool Left(Hold h) => desk.Chosen != h.Chose;

    /// <summary>What is theirs to have in front after this turn: where they went meanwhile, else what they had before it.</summary>
    private nint Back(Hold h) => (Left(h) ? desk.Chosen.Window : h.Window) is var back && Away(back) ? 0 : back;

    /// <summary>How long after Windows refused to change the front window it is asked again while the same one is there.</summary>
    private const int BarredMs = 5000;

    // At the start of what they want: "answer the open chats" shows them nothing.
    private static readonly Regex ToSee = new(@"(?:^|[,.;:!?]\s*|\b(?:and|then|please|just|now|you|to|also)\s+)(?:show|open|go to|take me to|pull up|bring up|let me see|let's see|look at)\b|(?<!\p{L})و?(?:ورني|وريني|راويني|افتح|أفتح|طلع لي)(?!\p{L})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>They asked to see it, wait for it where they spoke, and it is no message. A key says that they work on.</summary>
    private bool Waited(Job j) => ToSee.IsMatch(j.Text) && theirs == j.Stood && (desk.Since(j.SpokenAt).What & His.Key) == 0 && j.Wrote is null;

    /// <summary>
    /// A turn may begin: the owner's hands have rested for a second. What they said a moment ago, with no key since, goes at once, and a command
    /// without the AI always does. Talking is no reason to wait here.
    /// </summary>
    private bool Rested(Job j)
    {
        if (desk.Held) return false;
        if (!Beside(j)) return true;
        if (desk.Deaf) return false;
        return Fresh(j) || desk.IdleMs >= limits.PauseMs;
    }

    private bool Fresh(Job j) => Environment.TickCount64 - j.SpokenAt < limits.SpokenMs && (desk.Since(j.SpokenAt).What & His.Key) == 0;

    /// <summary>The owner has used the PC since they said it, or nobody can tell, or other jobs run too. A command without the AI is what they do themselves.</summary>
    private bool Beside(Job j) => j.Gives = j.Id != 0 && j.Mark.Lane != "instant" && (j.Gives || Others(j) || desk.Deaf || desk.Since(j.SpokenAt).What != His.None);

    /// <summary>Their own message box holds text they have not sent. Then no turn goes into another one, however long they pause, and any other turn waits longer.</summary>
    private async Task<bool> Unsent(Job j)
    {
        if (!j.Gives || (desk.Since(0).What & His.Key) == 0 || desk.Front is not { } front) return false;
        // They wait for this one, and what stands in the box they are in may be what they mean.
        if ((desk.Since(j.SpokenAt).What & His.Key) == 0 && (Fresh(j) || j.Home?.Hwnd == front.Hwnd)) return false;
        var box = await Task.Run(() => desk.Field(front), j.Token);
        if (box is { Password: false, Value: { } value })
            return Safety.Message(new Target("field", box.Label), front.Exe, desk.Title(front.Hwnd)) && !SendCheck.Empty(value, box.Label)
                && !Drafted(desk.Title(front.Hwnd), value) && !(typed.GetValueOrDefault(front.Hwnd) is { } t && t.Box == box.Label && (SendCheck.SameText(value, t.Text)
                    || Mixed(value, t.Text, LettersSince(t.At))));
        // A box that does not tell: a letter since the last Enter, forgotten after half a minute.
        return desk.Since(Environment.TickCount64 - 30L * limits.PauseMs).Letters is { Length: > 0 } letters && letters[^1] != '\n';
    }

    /// <param name="at">On <see cref="clock"/>.</param>
    private string LettersSince(long at) => desk.Since(Environment.TickCount64 - clock.ElapsedMilliseconds + at).Letters;

    /// <summary>The step works in an app or a page for messages, or writes into a box for one.</summary>
    private bool Talks(Job j, Step? step, Shot? shot) => step is not (null or Step.Open or Step.Web or Step.Window or Step.Back or Step.Notifications or Step.Fresh) && j.Home is { } home
        && (Safety.Message(new Target("field", "text"), home.Exe, desk.Title(home.Hwnd))
            || (step is Step.Type t && Safety.Message(t.N is { } n && n >= 1 && n <= shot?.Items.Count ? shot.Items[n - 1].Target : new Target("field", t.Label ?? ""), home.Exe, desk.Title(home.Hwnd))));

    // ---- a turn ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The job gets the floor, with its window in front, and keeps it for the lines of this plan. False: its window shows something else by
    /// now, so the plan is out of date.
    /// </summary>
    /// <param name="step">What it is for. Null: only to read or for a picture.</param>
    private async Task<bool> Grab(Job j, Step? step, Shot? shot = null)
    {
        // These bring their own window.
        var brings = Brings(step);
        bool Mine() => brings || step is null || j.Home is not { } home || !Taken(j, home.Hwnd);
        if (j.Pass is { Live: true } && !(hold!.Unsent && Talks(j, step, shot)) && Mine()) return Claim();
        await Release(j);
        if (!Mine()) await Alone(j);
        var since = Stopwatch.StartNew();
        string? line = null;
        while (true)
        {
            bool Ready()
            {
                // Its app shows no more than a start picture yet.
                if (!brings && j.Starts is { IsCompleted: false } && j.Home is { } gone && !desk.Exists(gone.Hwnd)) { Wait(j, Doing.Waiting); return false; }
                if (!Mine() || (step is Step.Web && j.Gives && j.Own == 0 && !Room() && Spare(j) == 0)) { Wait(j, Doing.Waiting); return false; }
                var barred = !brings && j.Barred is { } bar && desk.Foreground == bar.Window && Environment.TickCount64 - bar.At < BarredMs;
                // To look at what is in front already takes nothing from the owner.
                if (!barred && Rested(j) || (step is null && j.Strays is null && j.Home is { } h && desk.Front?.Same(h) == true && !Elsewhere(j))) return true;
                if (line is null && since.ElapsedMilliseconds > 100) { line = j.Line; j.Does = Doing.Pause; Show(j, barred ? $"Waiting: Windows keeps {desk.Front?.Name ?? "that window"} in front" : "Waiting for a pause"); }
                return false;
            }
            j.Pass = await Floor(j, j.Home?.Hwnd ?? 0, j.Token, Ready);
            // They type on, and a key is no choice of a window. So theirs comes back, and the letters since then are none for the job's.
            if (j.Gives && j.Over is { } over && desk.Since(over.At) is var (did, astray) && (did & His.Key) != 0)
            {
                j.Over = null;
                if (desk.Chosen == over.Chose && desk.Exists(over.Window) && desk.Front?.Hwnd == j.Home?.Hwnd)
                {
                    j.Strays = (Runs(j.Strays?.Letters, astray), (did & His.Enter) != 0);
                    await Bring(over.Window, j.Pass);
                    (hold!.Window, hold.Title) = (theirs = over.Window, desk.Title(over.Window));
                }
            }
            hold!.Unsent = (step is not null || desk.Front?.Hwnd != j.Home?.Hwnd) && await Unsent(j);
            // They may have gone on typing while their box was read.
            var typing = j.Gives && desk.Since(hold.At).What != His.None && desk.Front?.Hwnd != j.Home?.Hwnd;
            if (!typing && (!hold.Unsent || (!Talks(j, step, shot) && desk.IdleMs >= limits.BusyPauseMs))) break;
            if (line is null) { line = j.Line; j.Does = Doing.Pause; Show(j, "Waiting for a pause"); }
            // Nothing was moved yet.
            var pass = j.Pass; j.Pass = null; Free(pass);
            await Task.Delay(100, j.Token);
        }
        j.Does = Doing.Working;
        if (line is not null) Show(j, line); else if (Lines.Count > 0) Draw();
        j.FloorWait += since.ElapsedMilliseconds;
        since.Restart();
        var mine = hold;
        if (!j.Gives) { mine.Follows = mine.InTheirs = true; return Claim(); }
        j.Touched = false;
        if (brings || j.Home is not { } home) return true;
        // One that closed its own window reads on, and sees that it is gone.
        if (Closed(home.Hwnd)) return step is null ? true : throw new Miss($"The {home.Name} window is closed.");
        var behind = desk.Front?.Same(home) != true;
        // Whatever they are writing, their Enter is not for this window, nor for another chat in theirs.
        if (behind || Talks(j, step, shot)) mine.Quiet ??= desk.NoEnter(home.Hwnd);
        if (behind)
        {
            j.Borrows++;
            await Bring(home.Hwnd, mine.Pass);
            if (desk.Front is { } over && !over.Same(home) && desk.Blocked(over)) j.Barred = (over.Hwnd, Environment.TickCount64);
        }
        mine.Follows = true;
        Carry(j, desk.Front?.Same(home) == true ? desk.Front! : throw new TookOver());
        if (!Later.Renamed(j.Titled, desk.Title(home.Hwnd)) || j.Titled.Length == 0) return Claim();
        // Their own window, where they went back to their own chat meanwhile.
        if (SendCheck.Titled(j.Titled) is null) return false;
        if (await Reopen(j, j.Titled)) return Claim();
        // Only the AI can find it, and until it did, another chat is open.
        (j.Titled, j.Astray) = ("", j.Trail.Count);
        return false;

        // From its first step on the window is this job's, and nobody else's.
        bool Claim() { if (!brings && step is not null && !j.Short && j.Home is { } mine) j.Place = mine.Hwnd; return true; }
    }

    /// <summary>Reads the job's window for the next turn of the AI: behind the owner's while it shows, else on the floor. Their hands end that, and it is read after their next pause.</summary>
    /// <param name="head">A read that began while they still spoke.</param>
    private async Task<Shot> Read(Job j, bool moved, bool picture, Task<Shot?>? head = null)
    {
        while (true)
        {
            // It chose no chat itself and left no text in one, so the one that it reads now is meant.
            if (SendCheck.Who(j.Trail, j.Picked) is null && Pieces(j).Count == 0) j.Astray = null;
            try
            {
                if (j.Mark.Steps > 0) await Alone(j);
                if (j.Loads) await Loaded(j);
                if (picture || !Shows(j)) await Grab(j, null);
                if (j.Pass is not null && j.Strays is not null) await Mend(j, null);
                var read = moved ? Settled(j) : Look(j, head);
                while (j.Gives && await Task.WhenAny(read, Task.Delay(15)) != read) if (j.Pass is not null && j.Touched) throw new TookOver();
                return await read;
            }
            catch (TookOver) when (j.Gives) { j.Collisions++; await Release(j); j.Touched = false; }
        }
    }

    /// <summary>The last turn: no letter of the owner stays in a box of the job.</summary>
    /// <param name="end">The job is done, so what they asked to see comes to the front and is theirs.</param>
    private async Task Tidy(Job j, bool end = false)
    {
        // Behind the owner's window nobody can read the box any more.
        if (j.Pass is not null && j.InBox is { IsCompleted: false } arrives) await arrives;
        if (end && j.Lent is { } own) await Settled(j, own.Text);
        await Release(j);
        try
        {
            if (end && j.Gives && Waited(j) && j.Home is { } shown)
            {
                var pass = await Floor(j, shown.Hwnd, j.Token, () => Rested(j) || !Waited(j));
                try { if (Waited(j) && desk.Exists(shown.Hwnd) && await Bring(shown.Hwnd, pass)) theirs = shown.Hwnd; }
                finally { Free(pass); }
            }
            while (j.Strays is { } s && (s.Enter || s.Letters.Length > 0) && !j.Token.IsCancellationRequested)
            {
                try { await Grab(j, null); await Mend(j, null); }
                catch (TookOver) { }
                await Release(j);
                j.Touched = false;
            }
        }
        // The floor goes back after this, whatever came of it.
        catch (Exception e) { if (e is not (Miss or OperationCanceledException)) Native.Log("tidy", e); }
    }

    /// <summary>The job's window can be read from here: the owner sees it, or it leaves in front what it opened.</summary>
    private bool Shows(Job j) => j.Pass is not null || !Beside(j) || j.Home is not { } home || (desk.Readable(home.Hwnd) && !Elsewhere(j));

    /// <summary>In the owner's own window the job has another chat open than they.</summary>
    private bool Elsewhere(Job j) => j.Home?.Hwnd == owner && j.Titled.Length > 0 && SendCheck.Titled(j.Titled) is not null && Later.Renamed(j.Titled, desk.Title(owner));

    /// <summary>Once the owner has their window back, nothing of the job's shows.</summary>
    private bool Hides(Job j)
    {
        if (j.Home is not { } home || hold is not { } h || Left(h)) return false;
        if (home.Hwnd == h.Window) return Later.Renamed(h.Title, desk.Title(h.Window));
        var (mine, over) = (desk.Frame(home.Hwnd), desk.Frame(h.Window));
        return mine.MinX >= over.MinX && mine.MinY >= over.MinY && mine.MaxX <= over.MaxX && mine.MaxY <= over.MaxY;
    }

    /// <summary>The pass is for the window the job works in now.</summary>
    private void Carry(Job j, Front to)
    {
        if (j.Pass is not { } pass || pass.Window == to.Hwnd) return;
        if (!pass.Live) throw new TookOver();
        pass.Live = false;
        j.Pass = hold!.Pass = new(j.Number, to.Hwnd, j.Cts.Token);
    }

    /// <summary>Off the UI thread: Windows can take more than a second.</summary>
    private async Task<bool> Bring(nint window, Pass? pass)
    {
        await Task.Run(() => desk.Raise(window, pass));
        return await Came(() => desk.Foreground is var front && (front == window || desk.Main(front) == window), CancellationToken.None);
    }

    /// <summary>Ends the turn. The owner gets back what they had in front, unless they went somewhere themselves.</summary>
    private async Task Release(Job j)
    {
        if (j.Pass is not { } pass || hold is not { } mine || mine.Pass != pass) { j.Pass = null; return; }
        try
        {
            Choice();
            // They may have gone back to their work since the turn began.
            var gives = Beside(j);
            var follows = gives && mine.Follows;
            if (mine.Follows && !Left(mine) && j.Home is { } home) j.Titled = desk.Title(home.Hwnd);
            // Such an app is read once more, and only when their own chat has to come back.
            var shown = gives && mine.Nameless && !Left(mine) && desk.Front is { } open && open.Hwnd == mine.Window && await Task.Run(() => desk.Scan(open)) is { } last ? Chat(open, last) : null;
            if (shown is not null && Later.Renamed(mine.Title, shown))
            {
                j.Titled = shown;
                // Nobody could tell later whether it is open again, so the AI opens it by its name.
                if (SendCheck.Titled(shown) is null) j.Astray = j.Trail.Count;
            }
            // What comes to the front now is the owner's.
            mine.Follows = false;
            if (!gives)
            {
                if (desk.Front is { } f)
                {
                    theirs = f.Hwnd;
                    if (j.Home?.Hwnd == f.Hwnd && desk.Title(f.Hwnd) is var now && (mine.Window != f.Hwnd || Later.Renamed(mine.Title, now))) j.Leading = now;
                    if (j.Home?.Hwnd == f.Hwnd && mine.Window != f.Hwnd && !Left(mine)) j.Over ??= (mine.Window, mine.At, mine.Chose);
                }
            }
            else if (Back(mine) is var back && desk.Exists(back))
            {
                // The way back is for the owner, also after a stop.
                pass.Live = false;
                j.Pass = mine.Pass = pass = new(j.Number, back);
                // Windows can refuse it, and what they type would go on into the job's window.
                if (desk.Front?.Hwnd != back) { for (var tries = 0; tries < 3 && !await Bring(Back(mine), pass); tries++) { } }
                else if (!Left(mine) && (shown ?? desk.Title(back)) is var now && (Later.Renamed(mine.Title, now) || (mine.Nameless && SendCheck.Titled(now) is null)))
                {
                    var (chat, other) = (SendCheck.Titled(mine.Title), Another(j, mine));
                    if (chat is null ? !mine.Nameless : !Later.Renamed(j.Leading, mine.Title)) j.Leading = now;
                    else if (chat is null ? other is not null : !await Reopen(j, mine.Title))
                        j.Away = (chat is null ? "" : $" I could not open your chat with {Native.Prefix(chat, 40)} again.") + ((SendCheck.Titled(now) ?? other) is { } name ? $" {Native.Prefix(name, 40)}'s chat is open now." : "");
                    else if (chat is not null) j.Away = "";
                }
                if (Clicked is { } at) desk.Home(mine.Pointer, at);
            }
            // Asked only now: until their window is back, a letter can fall into the job's.
            var keyed = follows && (desk.Since(mine.At).What & His.Key) != 0;
            if (keyed && j.Leaves is { } l && l.At >= mine.At && desk.Since(l.At).Letters.Replace("\n", "") is { Length: > 0 } astray) j.Stained.Add((l.Who, l.Channel, astray));
            j.Leaves = null;
            if (keyed) { var (what, letters) = desk.Since(mine.At); j.Strays = (Runs(j.Strays?.Letters, letters), j.Strays?.Enter == true || (what & His.Enter) != 0); }
        }
        catch (Exception e) { if (e is not OperationCanceledException) Native.Log("give back", e); }
        finally
        {
            j.Pass = null;
            j.FloorHeld += Environment.TickCount64 - mine.At;
            Free(mine.Pass);
            if (Lines.Count > 0) Draw();
        }
    }

    /// <summary>An app for messages with a chat open, whose title does not say which one, as WhatsApp.</summary>
    private bool Nameless(Front front, Shot shot) => desk.Title(front.Hwnd) is var title && SendCheck.Titled(title) is null
        && Safety.Message(new Target("field", "text"), Safety.App(front.Exe, title), title)
        && Chats(shot, front, title);

    /// <summary>The title of a window. For such an app one that does say it, by the message box or the name above the chat: "@Hala - whatsapp".</summary>
    private string Chat(Front front, Shot shot)
    {
        var title = desk.Title(front.Hwnd);
        return Nameless(front, shot) && (shot.Targets.Where(t => t.IsField).Select(t => SendCheck.Person(t.Label)).FirstOrDefault(p => p is not null) ?? SendCheck.Above(shot.Targets)) is { } who
            ? $"@{who} - {Safety.App(front.Exe, title)}" : title;
    }

    /// <summary>The chat whose row this job clicked in this turn.</summary>
    private static string? Another(Job j, Hold h) => SendCheck.Who(j.Trail.Skip(h.Steps ?? 0).ToList(), new Dictionary<int, string>()) is { } row ? Asked.NameOf(row) : null;

    /// <summary>Right before the first step of a turn in the owner's own window: whose chat they have open there.</summary>
    private async Task Note(Job j, Front front, Shot shot)
    {
        if (hold is not { Steps: null } mine || front.Hwnd != mine.Window) return;
        mine.Steps = j.Trail.Count;
        if (!(mine.Nameless = Nameless(front, shot))) return;
        // They may have opened another one since the list was read.
        if (visited.GetValueOrDefault(front.Hwnd) >= j.SpokenAt) shot = await Task.Run(() => desk.Scan(front), j.Token) ?? shot;
        mine.Title = Chat(front, shot);
    }

    /// <summary>Opens the chat again that a window had open under this title.</summary>
    private async Task<bool> Reopen(Job j, string title)
    {
        if (SendCheck.Titled(title) is not { } who || desk.Front is not { } front || j.Pass is not { Live: true }) return false;
        var shot = await Task.Run(() => desk.Scan(front));
        if (shot is null) return false;
        await Note(j, front, shot);
        // The name above the open chat leads to no other one.
        var rows = Enumerable.Range(0, shot.Targets.Count).Where(i => SendCheck.IsRow(shot.Targets[i].Role)).ToList();
        if ((Later.Find(who, rows.Select(i => shot.Targets[i]).ToList(), typing: false) is { } row ? rows[row] : Later.Find(who, shot.Targets, typing: false)) is not { } at) return false;
        Carry(j, front);
        var place = shot.Items[at].Target.Rect;
        var middle = new PointD(place.X + place.Width / 2, place.Y + place.Height / 2);
        desk.Click(middle, pass: j.Pass); Clicked = middle; Pressed(middle);
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < (IsInbox(title) ? NameMs : Later.MostMs); await Task.Delay(20))
            if (!Later.Renamed(title, desk.Title(front.Hwnd)) || (Nameless(front, shot) && await Task.Run(() => desk.Scan(front)) is { } now && !Later.Renamed(title, Chat(front, now)))) return true;
        return false;
    }

    /// <summary>
    /// The step with its own limit. Too late, its pass is over, so it presses nothing any more, and it ends. Only then the floor is free again.
    /// </summary>
    private async Task<bool> Within(Job j, Step step, Shot? shot)
    {
        var limit = step switch { Step.Glide => -1, Step.Type t => limits.StepMs + 20 * t.Text.Length, Step.Fill f => limits.StepMs + 20 * f.Text.Length, Step.Fresh => 2 * limits.StepMs, _ => limits.StepMs };
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(j.Cts.Token);
        var (done, late) = (false, false);
        async void Watch()
        {
            try { await Task.Delay(limit < 0 ? -1 : limit + limits.SlackMs, ends.Token); } catch (OperationCanceledException) { }
            if (done) return;
            if (!j.Cts.IsCancellationRequested) { late = true; if (j.Pass is { } pass) pass.Live = false; ends.Cancel(); }
            // shortcut: an app that hangs in a read may keep the step for ever; the others then go on after a moment, because its pass is over.
            await Task.Delay(1500);
            if (done || j.Pass is not { } held || hold is not { } turn || turn.Pass != held) return;
            if (j.Gives && Back(turn) is var back && desk.Front?.Hwnd != back && desk.Exists(back)) await Bring(back, null);
            Free(held);
        }
        j.Limit = ends;
        Watch();
        try { return await One(j, step, shot); }
        catch (OperationCanceledException e) when (late) { if (j.Gives) throw e as TookOver ?? new TookOver(); throw new Miss("That step took too long."); }
        finally { done = true; j.Limit = null; ends.Cancel(); }
    }

    /// <summary>The owner's hands ended the step, or it hung, in a turn that has to give their window back. It runs again after their next pause, without the AI.</summary>
    private bool Collided(Job j) => j.Gives && (j.Pass is not { Live: true } || (hold is { } h && h.Job == j && desk.Since(h.At).What != His.None));

    // ---- pages -------------------------------------------------------------------------------------------------

    private const int MostWindows = 3;

    /// <summary>The page has a title that holds still. That can be told behind the owner's window, too.</summary>
    private async Task Loaded(Job j)
    {
        var (title, since, clock) = ("", 0L, Stopwatch.StartNew());
        while (j.Home is { } home && clock.ElapsedMilliseconds < 3000 && !(title.Length > 0 && clock.ElapsedMilliseconds >= 400 && clock.ElapsedMilliseconds - since >= 200))
        {
            await Task.Delay(50, j.Token);
            if (desk.Title(home.Hwnd) is var now && now != title) (title, since) = (now, clock.ElapsedMilliseconds);
        }
        j.Loads = false; j.Titled = "";
    }

    /// <summary>The owner may be in the inbox of respond.io, or have it open behind.</summary>
    private static bool IsInbox(string title) => Safety.Internal(new Target("field", "comment"), title);
    private static bool ChatOpen(string title) => IsInbox(title) && SendCheck.Titled(title) is not null;

    /// <summary>
    /// Beside the owner a page gets a browser window of the job's own, and their pages stay as they are. An inbox that is open is used as it is.
    /// False: no window came, or there are enough of them, and the address opens as a tab in the window that the browser takes.
    /// </summary>
    private async Task<bool> Own(Job j, Uri url, CancellationToken token)
    {
        if (!j.Gives || url.Scheme is not ("https" or "http")) return false;
        nint window = 0;
        if (url.Host.EndsWith("respond.io", StringComparison.OrdinalIgnoreCase))
            window = (await Task.Run(desk.OpenWindows, token)).FirstOrDefault(w => IsInbox(w.Title) && !Taken(j, w.Id))?.Id ?? 0;
        if (window == 0)
        {
            // Another page of the same job: a tab in its own window.
            if (j.Own == 0 && !Room()) j.Own = Spare(j);
            if (j.Own != 0 && desk.Exists(j.Own)) { if (desk.Foreground != j.Own) await Bring(j.Own, j.Pass); return false; }
            if (!Room()) return false;
            var (turn, opening) = (hold!, desk.NewWindow(url.AbsoluteUri, CancellationToken.None));
            try { if (await opening.WaitAsync(token) is not { } came) return false; j.Own = window = came; }
            catch (OperationCanceledException) { Late(opening, turn); throw; }
            pages.Add(window);
        }
        if (desk.Of(window) is not { } front) return false;
        j.Home = front;
        return j.Loads = true;
    }

    /// <summary>Starts an app. A slow one comes up after the step has ended, and then it must not stay in front of what they do.</summary>
    private async Task Start(Job j, AppEntry app, CancellationToken token)
    {
        var turn = hold!;
        try { await desk.Open(app, token); }
        catch (Exception e) when (e is Miss or OperationCanceledException) { _ = Late(j, app, turn); throw; }
        j.Starts = Late(j, app, turn, desk.Foreground);
    }

    /// <param name="picture">What came up may be a start picture only. Once it is gone, the app's own window takes its place.</param>
    private async Task Late(Job j, AppEntry app, Hold turn, nint picture = 0)
    {
        try
        {
            // A window that was there before comes to the front only when they bring it.
            var there = (await Task.Run(desk.OpenWindows)).Select(w => w.Id).ToHashSet();
            var since = Environment.TickCount64;
            for (var until = Environment.TickCount64 + 30_000; Environment.TickCount64 < until; await Task.Delay(20))
            {
                if (picture != 0 && desk.Exists(picture)) continue;
                bool New(Front f) => !there.Contains((int)f.Hwnd) && Apps.InFront(app, f.Exe, f.Name, desk.Title(f.Hwnd));
                if (desk.Front is not { } came || !New(came))
                {
                    // Windows may put it behind the one they type in. From there only they bring it, or the job's turn.
                    if (picture == 0) continue;
                    if ((await Task.Run(desk.OpenWindows)).Select(w => desk.Of(w.Id)).FirstOrDefault(f => f is not null && New(f)) is not { } behind) continue;
                    there.Add((int)behind.Hwnd);
                    if (j.Home?.Hwnd == picture) j.Home = behind;
                    // Steam took six seconds after its start picture and came up behind Discord. They only waited for it, so it is still what they asked for.
                    if (hold is null && !j.Token.IsCancellationRequested && desk.Since(since).What == His.None && !Beside(j)) { await Bring(behind.Hwnd, null); return; }
                    continue;
                }
                if (picture != 0 && j.Home?.Hwnd == picture) j.Home = came;
                desk.Opened(came.Hwnd);
                // A turn that runs now gives their window back at its end.
                if (hold is null && (j.Token.IsCancellationRequested || (Beside(j) && !Waited(j))) && Back(turn) is var back && desk.Exists(back)) await Bring(back, null);
                return;
            }
        }
        catch (Exception e) { Native.Log("late app", e); }
    }

    /// <summary>The job was stopped, or its step took too long, while its browser window was on the way. When that comes, the owner gets back what is theirs.</summary>
    private async void Late(Task<nint?> opening, Hold turn)
    {
        try
        {
            if (await opening is not { } came) return;
            pages.Add(came);
            if (desk.Front?.Hwnd == came && Back(turn) is var back && desk.Exists(back)) await Bring(back, null);
        }
        catch (Exception e) { Native.Log("late window", e); }
    }

    // ---- after a collision -------------------------------------------------------------------------------------

    /// <summary>
    /// Puts the message box right before the step runs again: Onyx's text with the owner's letters in it is typed anew. False: the plan
    /// cannot go on, and the AI hears why.
    /// </summary>
    private async Task<bool> Mend(Job j, Step? step)
    {
        var strays = j.Strays;
        try { return await Mended(j, step, () => strays = null); }
        // They went on typing. The next try has to know the letters of before, too.
        catch (TookOver) { j.Strays ??= strays is { } s && j.Home is { } h && typed.GetValueOrDefault(h.Hwnd)?.Wiped == true ? (s.Letters, false) : strays; throw; }
    }

    /// <param name="emptied">The box is empty, so none of their letters stands there any more.</param>
    private async Task<bool> Mended(Job j, Step? step, Action emptied)
    {
        if (j.Home is { } cells && Sheet(cells))
        {
            // Their letters opened a cell. Escape leaves it as it was, and typed after a paste they would change what was pasted.
            j.Strays = null;
            desk.Keys(new[] { "escape" }, j.Pass);
            await Task.Delay(30, j.Token);
            return true;
        }
        if (j.Home is not { } home || await Task.Run(() => desk.Field(home), j.Token) is not { Password: false, Value: { } value } box) { j.Strays = null; return true; }
        // One of this turn may stand there, too.
        var (did, last) = desk.Since(hold!.At);
        var (letters, enter) = (Runs(Runs(j.Stain, j.Strays?.Letters ?? ""), last), j.Strays?.Enter == true || (did & His.Enter) != 0);
        j.Strays = null;
        var was = typed.GetValueOrDefault(home.Hwnd) is { } t && t.Box == box.Label && j.Wrote is not null ? t : null;
        var mine = was?.Text ?? "";
        if (mine.Length == 0 && !Safety.Message(new Target("field", box.Label), home.Exe, desk.Title(home.Hwnd))) return true;
        // A space of theirs would go out before the text.
        var empty = SendCheck.Empty(value, box.Label) && !(value.Length > 0 && value.All(c => c == ' '));
        var (now, all) = (value.ReplaceLineEndings("\n").TrimEnd('\n'), mine.ReplaceLineEndings("\n").TrimEnd('\n'));
        if (empty && mine.Length == 0) return await Rewrite();
        // Their Enter may have been faster than the hook. What was typed after it is the rest of the text.
        if (letters.Length + (enter ? 1 : 0) > 0 && mine.Length > 0 && ((empty && (enter || !was!.Wiped)) || (enter && !empty && now != all && all.EndsWith(now, StringComparison.Ordinal))))
        {
            if (!empty) { await Clear(j); emptied(); }
            typed.Remove(home.Hwnd); j.Went = Sent.Unknown; j.Unsent = null;
            j.Out.Add((SendCheck.Person(box.Label) ?? SendCheck.Titled(desk.Title(home.Hwnd)), j.Wrote!.Value.Step.Text));
            j.Unconfirmed = true;
            Put(j, ChatState.MaybeSent, j.Wrote.Value.Step.Text);
            j.Trail.Add("the owner's own Enter may have sent the text: never type or send it again, and say that they should check that chat");
            return false;
        }
        var cut = step is Step.Type && j.Wrote?.Step == step;

        if (now == all && !cut) return true;
        // The app may have put a full stop there as well.
        bool Pointed() => Letters(all) is { Length: > 0 } text && Letters(now) is var has && has.Length > text.Length && Mixed(has, text, string.Join('\0', letters.Split('\0').Select(Letters)));
        if (now != all && !Mixed(now, all, letters) && !Mixed(now, "", letters) && !Pointed())
        {
            j.Trail.Add("stopped: the box holds other text now, " + Prompt.Quote(value, 100));
            // Letters that fell in are no change of theirs.
            j.InBox = null;
            Put(j, ChatState.Dirty);
            return false;
        }
        await Clear(j); emptied();
        if (mine.Length == 0) return await Rewrite();
        typed.Remove(home.Hwnd);
        if (cut) return true;
        j.Again = j.Wrote;
        if (j.Trail.FindLastIndex(s => s.StartsWith("typed \"", StringComparison.Ordinal)) is >= 0 and var at) j.Trail.RemoveAt(at);
        return await Rewrite();

        async Task<bool> Rewrite()
        {
            if (j.Again is not { } text) return true;
            try { if (!await One(j, text.Step, text.Shot)) return false; }
            // The AI hears why, and it types what it wants to there.
            catch (Miss) { j.Again = null; throw; }
            j.Again = null;
            return true;
        }
    }

    /// <summary>Empties the box with the keyboard, and looks whether it is.</summary>
    private async Task Clear(Job j)
    {
        var front = desk.Front;
        desk.Keys(new[] { "ctrl", "a" }, j.Pass);
        await Task.Delay(30, j.Token);
        if (front is not null && typed.GetValueOrDefault(front.Hwnd) is { } text) typed[front.Hwnd] = text with { Wiped = true };
        desk.Keys(new[] { "delete" }, j.Pass);
        for (var clock = Stopwatch.StartNew(); ;)
        {
            await Task.Delay(30, j.Token);
            if (front is null || await Task.Run(() => desk.Field(front), j.Token) is not { Value: { } value } box || SendCheck.Empty(value, box.Label)) return;
            if (j.Gives && j.Touched) throw new TookOver();
            if (clock.ElapsedMilliseconds >= BeforeMs) throw new Miss("the box could not be emptied");
        }
    }

    /// <summary><paramref name="now"/> is all of <paramref name="mine"/> with some of <paramref name="his"/> letters anywhere between, of each <see cref="Runs">turn</see> some in a row: the others went into the owner's own chat. Their Enter was held back, so it need not be there.</summary>
    internal static bool Mixed(string now, string mine, string his)
    {
        his = his.Replace("\n", "");
        if (now.Length < mine.Length || now.Length > mine.Length + his.Length) return false;
        // What the part read so far can hold: this much of mine, and as the last of theirs this letter.
        var some = new HashSet<(int Mine, int Last)> { (0, -1) };
        foreach (var c in now)
        {
            var next = new HashSet<(int, int)>();
            foreach (var (m, last) in some)
            {
                if (m < mine.Length && mine[m] == c) next.Add((m + 1, last));
                var fits = true;
                for (var k = last + 1; k < his.Length; k++)
                {
                    if (his[k] == '\0') fits = true;
                    else if (fits && his[k] == c) next.Add((m, k));
                    if (last >= 0 && k == last + 1 && his[k] != '\0') fits = false;
                }
            }
            if ((some = next).Count == 0) return false;
        }
        return some.Any(s => s.Mine == mine.Length);
    }

    /// <summary>Their letters of one more turn that they broke.</summary>
    private static string Runs(string? before, string letters) => before is { Length: > 0 } ? before + '\0' + letters : letters;
}
