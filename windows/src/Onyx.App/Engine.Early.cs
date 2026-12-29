using System.Diagnostics;
using System.Threading.Channels;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// What begins while the owner still talks: one app that the sentence opens first, and the AI's plan for words that may be all of them.
/// Opening that app is the only thing it does to the PC, only when <see cref="Safety.Ahead"/> says yes, and it waits for the floor and for
/// resting hands as every job does: beside a running one only reading and thinking begin early. No step of a plan runs before a request
/// has begun with exactly its words.
/// </summary>
internal sealed partial class Engine
{
    /// <summary>For the words that are being spoken. The request they become takes it over.</summary>
    /// <param name="touches">How often the owner had used the mouse or keyboard when they began to speak. Once they do it again nothing begins early.</param>
    private sealed class Ahead(int touches)
    {
        public int Touches => touches;
        /// <summary>The words at the last pause. Null while the owner speaks.</summary>
        public string? Words;
        /// <summary>The app that opens, one for each request, and what the AI reads about it once its window is still.</summary>
        public AppEntry? App;
        public Task<string>? Opening;
        /// <summary>It has the floor. Until then the app is not touched.</summary>
        public bool Goes;
        public readonly CancellationTokenSource Cts = new();
        /// <summary>Its window, and when that was in front. Null until then, and when it did not come.</summary>
        public (Front Window, long At)? Opened;
        /// <summary>How many plans were asked for, and the last one.</summary>
        public int Guesses;
        public Idea? Idea;
        /// <summary>For the log: why the last pause got no plan, or why its plan was no use. A fixed word, never one of the owner's.</summary>
        public string Why = "";
    }

    /// <summary>A plan that is being written for words that may be all of them.</summary>
    /// <param name="For">The request as it would be. It never runs.</param>
    /// <param name="Stop">Interrupts the AI once nobody can want the rest.</param>
    /// <param name="Left">When its turn left for the AI.</param>
    private sealed record Idea(Job For, Shot Shot, Seen Seen, ChannelReader<string> Lines, CancellationTokenSource Stop, long Left);

    private sealed partial class Job
    {
        /// <summary>What began before the last word, and the plan that turned out to be for exactly these words.</summary>
        public Ahead? Ahead;
        /// <summary>Why no pause of it asked for a plan.</summary>
        public string? Skipped;
        public Idea? Idea;
    }

    private Ahead? ahead;
    /// <summary>For the log: why the last pause did not even ask for a plan. A fixed word, never one of the owner's.</summary>
    private string? skipped;
    /// <summary>The same for the hold before, whose words are still being read while the next one is spoken.</summary>
    private Ahead? before;
    /// <summary>How often the owner used the mouse or keyboard.</summary>
    private int touches;
    /// <summary>Plans in a row for words without the name that nobody needed. After this many the room is talking, and Onyx waits until it has done something again.</summary>
    private const int MostWasted = 3;
    /// <summary>An unfinished sentence that has rested for this long after its reading is not only drawing breath. A guess: such a sentence waits 1.6 to 2.2 s in all.</summary>
    private const int BreathMs = 300;
    private int wasted;
    /// <summary>In a call the owner is talking to Onyx until then: it just did or answered something.</summary>
    private long talkingUntil;

    /// <summary>The words came to nothing. A plan that is being written runs out: half a turn would stay in the conversation of its session.</summary>
    internal void Forget() { ahead?.Cts.Cancel(); ahead = null; }

    /// <summary>The talk key goes down again before the words of the hold before are read. What began for those stays theirs, or the AI would be asked for it twice.</summary>
    internal void HoldAgain() { if (before is null) (before, ahead) = (ahead ?? new(touches), null); }

    /// <summary>All holds are read. What began for one that came to nothing runs out.</summary>
    internal void HoldsRead() { before?.Cts.Cancel(); before = null; }

    /// <summary>The words that this began for are still wanted.</summary>
    private bool Wanted(Ahead a) => a == ahead || a == before;

    /// <summary>Words so far, of a sentence that may go on. Nothing that types, clicks, sends, closes or deletes may come of them.</summary>
    /// <param name="alone">Without the name, too, nobody but the owner can have said them: no video, no call and not its own voice.</param>
    /// <param name="near">A call, for words in it without the name. While the owner is talking to Onyx the AI may think ahead there; no app opens for such words.</param>
    /// <param name="own">The voice is known to be the owner's, whatever else sounds. The AI may think ahead and the app of the sentence may open, in a call too (the owner's choice of 26 Dec, though the words may be for a friend).</param>
    public void Early(string words, bool alone = false, Nearby near = Nearby.Quiet, bool own = false)
    {
        if (Question is not null || !Ready || TheyTalk) { skipped = Question is not null ? "question" : !Ready ? "not ready" : "they talk"; return; }
        // In a call this is all the engine hears of a pause.
        if (!voiced) ReadAhead();
        var direct = OpenTalk.Direct(words);
        var text = Mend(direct ?? words).Text;
        // For Mega, or for a talk of the two: the AI that plans steps never gets these.
        if (Core.Mega.Call(text) is not null || Duo.For(text) is not null || Standing.Rests(text)) { Forget(); return; }
        var said = new Said(text, !Listening, text == (direct ?? words) ? null : direct ?? words, direct is not null, Near: near);
        // In a call, over a video or right after its own voice only the whole sentence tells whose it is.
        if (!said.Sure && !alone && !own && !(near == Nearby.Call && !Speakers && clock.ElapsedMilliseconds < talkingUntil)) { skipped = "unsure"; return; }
        // "No, I mean the party" is for the request that runs, and its next turn reads it.
        if (Running && Which.For(said.Text, Runs(), null, false, false, said.Sure).Goes != Goes.New) { skipped = "running"; return; }
        // The app still waits for the floor, and the words now take it back.
        if (ahead is { App: not null, Goes: false } && Guess.TakesBack(said.Text)) Forget();
        var a = ahead ??= new(touches);
        if (a.Touches != touches) { a.Why = "touched"; return; }
        // In a call or over a film too, since the owner asked for it (26 Dec): only words that are surely theirs open an app before the last one.
        if (a.App is null && Guess.App(said.Text, appNames) is { } name && desk.Find(name) is { Exact: true, Entry: { } app }
            && May(new Step.Open(name), new(app.Name, app.Kind, app.Exe ?? ""), said.Text, said.Sure || alone || own))
        {
            // A plan for the old screen is of no use any more.
            a.App = app; a.Idea = null;
            a.Opening = Open(a, app, name);
        }
        if (voiced) a.Words = null;
        else if (a.Words != said.Text) { a.Words = said.Text; Think(a, said); }
    }

    /// <summary>The only place that asks <see cref="Safety.Ahead"/>: may this step run before the sentence is over?</summary>
    /// <param name="his">The owner said the words: with the name, alone in a quiet room, or in a voice that is known to be theirs.</param>
    private bool May(Step step, Safety.Goal? to, string heard, bool his)
    {
        var front = desk.Front;
        return Safety.Ahead(step, null, front is null ? null : desk.Focus(front)?.Target, front?.Exe ?? "", front is null ? "" : desk.Title(front.Hwnd), heard, to, his);
    }

    private async Task<string> Open(Ahead a, AppEntry app, string name)
    {
        try
        {
            // The front window is still that of a job that is alone, and a question may be about this.
            while (jobs.Exists(j => !j.Gives) || Question is not null) await Task.Delay(20, a.Cts.Token);
            // Their hands rest, as before any step: a new window would take the keys that they are typing.
            var pass = await Floor(new Job(0, new Said(name, false, null, true)), 0, a.Cts.Token, () => !desk.Held && desk.IdleMs >= limits.PauseMs);
            try
            {
                // Meanwhile the owner may have gone on with something else.
                if (a.Touches != touches || !Wanted(a)) throw new OperationCanceledException();
                a.Goes = true;
                await desk.Open(app, a.Cts.Token);
                if (desk.Front is { } window) a.Opened = (window, Stopwatch.GetTimestamp());
            }
            finally { Free(pass); }
            return "opened " + name;
        }
        catch (Miss miss) { return "failed, try another way: " + miss.Text; }
        catch (Exception e) when (e is not OperationCanceledException) { Native.Log("early", e); return $"failed: {name} did not open"; }
    }

    /// <summary>
    /// These words run without the AI. "Press enter" out of a film or for a friend is for the AI to tell: beside a call or a sound only what can be
    /// taken back at once is done without it. A label (<see cref="Local.ClickLabel"/>) still has to be on the screen.
    /// </summary>
    private bool Instant(Local? known, Nearby near) => known switch
    {
        Local.Stop => true,
        Local.Steps s => (near == Nearby.Quiet || s.Items.All(i => i is Step.Media { Calm: true }) || (s.Items is [var only] && Core.Quick.Safe(only, _ => true)))
            && (s.Items[0] is not Step.Open o || (desk.Find(o.Name) is { } app && (app.Exact || !s.Exact))),
        _ => known is not null && near == Nearby.Quiet,
    };

    /// <summary>Asks for a plan at a pause that may be the end. Only when two quick sessions are free, so the request itself never waits for a guess.</summary>
    private async void Think(Ahead a, Said said)
    {
        // What an older pause finds out late says nothing about this one.
        void No(string why) { if (a.Words is null || a.Words == said.Text) a.Why = why; }
        a.Why = "";
        try
        {
            if (a.Idea is { } same && Guess.Same(same.For.Text, said.Text)) return;
            if (a.Guesses >= settings.Model.EarlyPlans) { No("cap"); return; }
            if (OpenTalk.Kind(said.Text) != OpenTalkKind.Request) { No("kind"); return; }
            // The long pause after "tell Maiz to" is time to think, but most such sentences go on. So only the first plan of a request, and not for a
            // breath: the plan would take the session that the whole sentence needs.
            if (OpenTalk.Pause(said.Text) >= 1)
            {
                if (a.Guesses == 0) await Task.Delay(BreathMs);
                if (a.Guesses > 0 || voiced || a != ahead || a.Words != said.Text) { No("pause"); return; }
            }
            if (Place.Asked(said.Text)) { No("place"); return; }
            if (Core.Outgoing.Holds(said.Text)) { No("secret"); return; }
            // The picture goes with the request itself: a plan without it would only ask for it.
            if (AsksPicture(said.Text)) { No("picture"); return; }
            var j = new Job(0, said);
            var hit = Handy(said.Text, desk.Of(owner)?.Exe ?? "") ?? router.Peek(said.Text, clock.Elapsed.TotalSeconds);
            if (Router.Inside(hit, desk.Of(owner)?.Exe ?? "")) hit = null;
            hit = await Switch(j, hit, owner);
            var known = Instant(hit, j.Near) ? hit : null;
            if (known is not (null or Local.ClickLabel) || hit is null && ByItself(j) is not null || known is null && Fact(j) is not null) { No("known"); return; }
            if (j.Unsure && wasted >= (j.Near == Nearby.Quiet ? MostWasted : 1)) { No("wasted"); return; }
            if (a.Opening is { } opening)
            {
                j.Trail.Add(await opening);
                if (a.Opened is null) { No("not_open"); return; }
            }
            var shot = a.Opening is null ? await Theirs(j) : await Arrived(j, a);
            if (shot is null or { Blocked: true }) { No("blocked"); return; }
            if (known is Local.ClickLabel on && shot.Complete && Router.Find(on.Label, shot.Targets) is not null) { No("known"); return; }
            var behind = Behind(j, shot.Front);
            var seen = await Notice(j, shot.Front);
            j.Listed = await behind;
            // Meanwhile the owner may have gone on, or the request may have begun.
            if (!Wanted(a) || a.Words != said.Text || a.Touches != touches || !shot.Front.Same(a.Opening is null ? desk.Of(owner) : desk.Front)) { No("moved_on"); return; }
            if (pool?.Guess(j) is not { } brain) { No("no_session"); return; }
            a.Guesses++;
            if (j.Unsure) wasted++;
            var (lines, stop) = (Channel.CreateUnbounded<string>(), new CancellationTokenSource());
            a.Idea = new(j, shot, seen, lines.Reader, stop, Stopwatch.GetTimestamp());
            _ = Pump(brain.Lines(Turn(j, shot, seen, (seen.Text ?? Array.Empty<string>()).Distinct().ToList(), null), null, stop.Token), lines.Writer);
        }
        catch (Exception e) { if (e is not (OperationCanceledException or OnyxError)) Native.Log("early", e); }
    }

    /// <summary>The owner's window, also while a job has another one in front. Null when it cannot be read there.</summary>
    private async Task<Shot?> Theirs(Job j)
    {
        var window = owner;
        if (desk.Front?.Hwnd == window) return await Look(j, early);
        return desk.Of(window) is { } front && desk.Readable(window) && !desk.Blocked(front) ? await Task.Run(() => desk.Scan(front), j.Token) : null;
    }

    /// <summary>Nothing leaves for the AI until its answer is read, so it is read at once.</summary>
    private static async Task Pump(IAsyncEnumerable<string> lines, ChannelWriter<string> to)
    {
        try
        {
            await foreach (var line in lines) to.TryWrite(line);
            to.Complete();
        }
        catch (Exception e) { to.Complete(e); }
    }

    /// <summary>The request goes on from what began before its last word. Returns the read of the screen that is still good.</summary>
    private async Task<Task<Shot?>?> Begun(Job j, Task<Shot?>? scan)
    {
        if (j.Ahead is not { } a) return scan;
        // Another job is at the PC. This one thinks meanwhile, and opens the app itself.
        if (!a.Goes) a.Cts.Cancel();
        else if (a.Opening is { } opening)
        {
            using var stop = j.Token.Register(a.Cts.Cancel);
            j.Trail.Add(await opening.WaitAsync(j.Token));
            if (a.Opened is { } opened)
            {
                j.OpenedEarly = true; j.Acted();
                j.At["first_action"] = j.At["acted"] = j.Since(opened.At)!.Value;
                // As after any other step: the next one waits for the owner's hands, and the AI hears of them.
                if (a.Touches != touches) { j.Touched = true; await Pause(j); }
            }
        }
        if (a.Guesses > 0) j.Early = "dropped";
        if (a.Idea is not { } idea || a.Touches != touches || j.Asked is not null || !Guess.Same(idea.For.Heard ?? "", j.Heard ?? "") || j.OpenMic != idea.For.OpenMic || j.Near != idea.For.Near || !Guess.Same(idea.For.Text, j.Text))
        {
            // The pause before may have said why there is none for these words.
            if (a.Why.Length == 0) a.Why = a.Touches != touches ? "touched" : a.Idea is not { } other ? "" : Guess.Same(other.For.Text, j.Text) ? "room" : "words_changed";
            return a.Opened is null ? scan : Task.FromResult<Shot?>(await Arrived(j, a));
        }
        j.Idea = idea; j.Pointed = idea.For.Pointed;
        // Its numbers count the list that it was given.
        (j.Listed, j.WindowsMs, j.Rules, j.Facts) = (idea.For.Listed, idea.For.WindowsMs, idea.For.Rules, idea.For.Facts);
        j.Token.Register(idea.Stop.Cancel);
        j.Around = (Task.FromResult(idea.Seen), idea.Shot.Front, Stopwatch.StartNew());
        return Task.FromResult<Shot?>(idea.Shot);
    }

    /// <summary>The screen of the app that opened early. In its first moments it still changes, as after any other step.</summary>
    private Task<Shot> Arrived(Job j, Ahead a) => Stopwatch.GetElapsedTime(a.Opened!.Value.At).TotalMilliseconds < Settling.Most ? Settled(j) : Look(j);

    /// <summary>The plan that was asked for before the last word. Null when it was for another screen, or the owner has said more.</summary>
    private IAsyncEnumerable<string>? Thought(Job j, Shot shot)
    {
        var idea = j.Idea; j.Idea = null;
        if (idea is null) return null;
        if (idea.Shot != shot || j.Added.Count > 0) { j.Ahead!.Why = j.Added.Count > 0 ? "added" : "screen"; return null; }
        j.Early = "used";
        idea.For.Real = j;
        pool?.Heard(j);
        wasted = 0;
        return idea.Lines.ReadAllAsync(j.Token);
    }

    /// <summary>The app is still in front since it opened early, so this step is done. Some programs would open a second window.</summary>
    private bool Already(Job j, AppEntry app) => j.Ahead is { Opened: { } opened } a && a.App == app && opened.Window == desk.Front;
}
