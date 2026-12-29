using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Jobs beside each other: which one the owner's words are for, which window belongs to whom, and what the pill says of each. Every job thinks
/// in its own AI session and works in its own window. They share the hands (Engine.Floor.cs).
/// </summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>What it does, for its line on the pill.</summary>
        public Doing Does = Doing.Working;
        /// <summary>Others ran when it ended, so its own line tells what came of it.</summary>
        public bool Beside;
        /// <summary>The AI split it off from another request, or found that its words are for another job.</summary>
        public bool Split, Joined;
        /// <summary>Its number went to a later request, so only its name reaches it.</summary>
        public bool Gone;
        /// <summary>What the owner had said when it was split off in other words than theirs, whole sentences. With their own words it needs no others.</summary>
        public IReadOnlyList<string> Owners = Array.Empty<string>();
        /// <summary>The finished job that it goes on with.</summary>
        public Job? From;
        /// <summary><see cref="Text"/> as it was said, before parts of it became jobs of their own.</summary>
        public string? Breath = said.Breath;
        /// <summary>It was thought about with more effort already.</summary>
        public bool Strong;
        /// <summary>A short command that needed no AI. It is no job to the owner.</summary>
        public bool Short => Mark.Lane == "instant";
    }

    /// <summary>What runs or waits, in the order it was spoken.</summary>
    private readonly List<Job> jobs = new();
    /// <summary>What ended a short time ago, oldest first. The owner's next words can still be for it.</summary>
    private readonly List<Job> past = new();
    /// <summary>The questions that wait for the owner. The first one shows.</summary>
    private readonly List<(string Text, Job Job)> asks = new();
    /// <summary>The browser windows that were opened for jobs.</summary>
    private readonly List<nint> pages = new();

    /// <summary>Of those that ended, the one the owner spoke to last.</summary>
    private Job? last => past.OrderBy(j => (j.SpokenAt, j.Id)).LastOrDefault();

    private void Keep(Job j)
    {
        j.EndedAt = clock.ElapsedMilliseconds;
        // Up to twelve wait here, and on a 4K screen one picture is 8 MB.
        j.Picture = j.Canvas = null;
        past.RemoveAll(p => j.EndedAt - p.EndedAt > limits.DoneMs);
        if (past.Count == 12) past.RemoveAt(0);
        past.Add(j);
    }

    /// <summary>The jobs that words can go to: those that run, and those that ended and left a window the owner is not in. In that one a new request knows all the same.</summary>
    private List<Job> Live()
    {
        var (now, here) = (clock.ElapsedMilliseconds, owner);
        return jobs.Concat(past.Where(p => p.Number > 0 && (p.Mark.Steps > 0 || p.From is not null) && now - p.EndedAt < limits.DoneMs && p.Home is { } h && h.Hwnd != here && desk.Exists(h.Hwnd)))
            .Where(j => !j.Short).ToList();
    }

    /// <summary>"Tell her" after a list for several people, said in another window with a chat: whose chat is open there, and none of the list.</summary>
    private bool OfHere(string text, Job over) => over is { List.Chats.Count: > 1, Home: { } was } && !jobs.Contains(over) && Which.ToOne(text)
        && OwnerApp is { } here && here.Hwnd != was.Hwnd && Safety.Chats(here.Exe, desk.Title(here.Hwnd));

    /// <summary>"Add lamps to the sheet" while another job runs elsewhere: the sheet that is done lies in the owner's own window, so it is a new request there.</summary>
    private bool InTheirs(Said said) => Question is null && past.FindLast(p => !p.Short && p.Home?.Hwnd == owner && Recently(p.EndedAt)) is { } done
        && Which.For(said.Text, Runs().Append(As(done) with { Number = 0 }).ToList(), null, false, false, said.Sure) == (Goes.Job, 0);

    /// <summary>The same for <see cref="Which"/> and the AI.</summary>
    private List<Running> Runs(Job? but = null) => Live().Where(j => j != but).Select(As).ToList();
    private Running As(Job j) => new(j.Number, j.Label, j.Text, Titled(j.Home),
        j.List?.Chats.Select(c => c.Contact).ToList() ?? j.Out.Select(o => o.To).OfType<string>().Distinct().ToList(), !jobs.Contains(j), j.Gone);

    /// <summary>The title of a window, unless it may hold a password or a command.</summary>
    private string Titled(Front? at)
    {
        try { return at is { } h && desk.Exists(h.Hwnd) && !Safety.IsPasswordApp(h.Name) && !Safety.IsPasswordApp(h.Exe) && !Safety.RunsCode(h.Exe) ? desk.Title(h.Hwnd) : ""; }
        catch (Exception e) { Native.Log("title", e); return ""; }
    }

    // ---- beginning and ending ----------------------------------------------------------------------------------

    private Job Make(Said said)
    {
        var j = new Job(++count, said) { Label = Which.Label(said.Text), Lane = Lanes.For(said.Text, Sees), Home = OwnerApp, Meanwhile = jobs.Count > 0 };
        var live = Live();
        while (live.Exists(o => o.Number == j.Number) || j.Number == 0) j.Number++;
        // What the owner is looking at was not in the way, but can be meant again once they are elsewhere.
        foreach (var p in past.Where(p => p.Number == j.Number)) (p.Gone, p.Number) = (true, Enumerable.Range(1, 99).First(n => n != j.Number && !jobs.Concat(past).Any(o => o.Number == n)));
        return j;
    }

    private void Go(Job j, Task<Shot?>? scan = null)
    {
        jobs.Add(j);
        if (Trail.On) Trail.Note("request began", new { id = $"R{j.Id}" });
        // An open microphone also hears talk that is not for this PC. The pill shows when there is something to do.
        if (!j.OpenMic) Show(j, j.Line);
        _ = Run(j, scan);
    }

    /// <summary>After "open Discord" the next request begins in Discord.</summary>
    private async Task Enter(Job j)
    {
        bool Opens() => jobs.TakeWhile(o => o != j).Any(o => o.Short);
        if (Opens())
        {
            while (Opens()) await Task.Delay(20, j.Token);
            if (!j.Gives) j.Home = desk.Of(owner);
        }
        await Below(j, limits.MaxJobs + 1);
    }

    /// <summary>
    /// At most <see cref="Limits.MaxJobs"/> do something. One more thinks already, because its words can be for one of them, and begins when one
    /// of those before it ends. One that goes on with what was done already waits for nobody.
    /// </summary>
    private async Task Below(Job j, int most)
    {
        bool Full() => jobs.TakeWhile(o => o != j).Count(o => !o.Short) >= most;
        if (j.Short || j.From is not null || !Full()) return;
        var since = j.Clock.ElapsedMilliseconds;
        Wait(j, Doing.Waiting);
        while (Full()) await Task.Delay(20, j.Token);
        j.SessionWait += j.Clock.ElapsedMilliseconds - since;
        Wait(j, Doing.Working);
    }

    /// <summary>The words go to that job. One that has ended goes on in its window and knows all it did.</summary>
    private void Reach(Job to, Said said)
    {
        Pick(to, said.Text, out var unclear);
        if (unclear.Length > 0) { Finish($"{unclear}? Say it again with the whole name."); Told?.Invoke(Tell.Question, Status); return; }
        if (jobs.Contains(to)) { Add(to, said); return; }
        past.Remove(to);
        // What it asked is answered, or not wanted any more.
        asks.RemoveAll(a => a.Job == to); to.Answered = true;
        var j = Make(new Said(to.Text, to.OpenMic, to.Heard, !to.Unsure, Near: to.Near, Breath: to.Breath));
        (j.From, j.Number, j.Label, j.Lane, j.Spoke, j.Asked, j.Own, j.Went, j.Page, j.Gives) = (to, to.Number, to.Label, to.Lane, to.Spoke.ToList(), to.Asked, to.Own, to.Went, to.Page, true);
        (j.List, j.Chat, j.Channel, j.ChatFrom, j.Pages, j.Known) = (to.List, to.Chat, to.Channel, to.ChatFrom, to.Pages, to.List?.End ?? "");
        j.Shown.UnionWith(to.Shown); (j.Sentence, j.Posted, j.WroteAt, j.InBox, j.Returned, j.Above) = (to.Sentence, to.Posted, to.WroteAt, to.InBox, to.Returned, to.Above);
        j.Home = desk.Of(to.Home!.Hwnd);
        j.Trail.AddRange(to.Trail); j.Out.AddRange(to.Out); j.Boxes.AddRange(to.Boxes);
        foreach (var (at, name) in to.Picked) j.Picked[at] = name;
        // They may have opened another chat after it wrote there.
        if (j.WroteAt > 0 && visited.GetValueOrDefault(to.Home.Hwnd) > Environment.TickCount64 - clock.ElapsedMilliseconds + j.WroteAt) j.Astray = j.Trail.Count;
        j.Added.AddRange(to.Added.Take(to.Told)); j.Told = j.Added.Count;
        Add(j, said);
        Go(j);
    }

    /// <summary>The owner ends one job. The others go on.</summary>
    private void Halt(Job j)
    {
        if (jobs.Count == 1 && Question is null) { Halt(); return; }
        j.Mark.Stopped = true; Log(j);
        jobs.Remove(j);
        j.Ended = true; j.Cts.Cancel();
        Finish("Stopped " + j.Label);
    }

    /// <summary>The one that Escape is for: at the PC right now, in front, or the one the owner spoke to last.</summary>
    private Job Nearest() => jobs.Find(j => j == hold?.Job) ?? jobs.Find(j => j.Mark.Steps > 0 && j.Home?.Hwnd == desk.Foreground) ?? jobs.OrderBy(j => j.SpokenAt).Last();

    // ---- what the AI says about its words ----------------------------------------------------------------------

    /// <summary>
    /// "apart": a part of the owner's words becomes a job of its own and leaves this one. Words that they did not say like that, or that they
    /// took back, allow nothing that needs to be asked for. False: nothing would be left for this one, and the next could say the same, for ever.
    /// </summary>
    private bool Split(Job j, string part)
    {
        var at = j.Added.FindIndex(a => Asked.Own(part, a.Text));
        var own = at >= 0 || Asked.Own(part, j.Text);
        // It gave them away before, and the other job does them.
        if (!own && jobs.Concat(past).Any(o => o.Split && o.Added.Select(a => a.Text).Append(o.Text).Any(t => Router.Key(t) == Router.Key(part)))) return true;
        if (Asked.Own(part, j.Text)) at = -1;
        var old = at < 0 ? j.Text : j.Added[at].Text;
        var owners = j.Added.Where(a => a.Sure).Select(a => a.Text).Append(j.Sentence).Concat(j.Owners).ToList();
        var rest = Which.Without(old, part);
        if (rest.Trim().Length == 0 && !j.Added.Where((_, i) => i != at).Select(a => a.Text).Append(at < 0 ? "" : j.Text).Any(t => t.Length > 0)) return false;
        var breath = at < 0 ? j.Breath ??= old : j.Added[at].Breath ?? old;
        if (at < 0) { j.Text = rest; j.Label = Which.Label(rest); } else j.Added[at] = j.Added[at] with { Text = rest, Breath = breath };
        j.Spoke = j.Spoke.Select(w => w.Text == old ? (rest, w.Chat) : w).Where(w => w.Item1.Length > 0).ToList();
        var from = at < 0 ? new Said(part, j.OpenMic, null, !j.Unsure, Near: j.Near, Breath: breath) : j.Added[at] with { Text = part };
        var other = Make(from);
        other.Split = true; other.Owners = own ? Array.Empty<string>() : owners; other.Times = j.Times; other.SpokenAt = j.SpokenAt;
        if (!own) other.Spoke.Clear();
        // The one of the two that has not got "don't save" in its words gets the question about the changes all the same.
        foreach (var (job, text) in new[] { (j, rest), (other, part) })
            if (Asked.ShutsUnsaved(text, breath) && !Asked.For(Act.Unsaved, new[] { text })) job.Trail.Add("the owner said not to save");
        if (at < 0) (other.Sentence, other.Meanwhile) = (j.Sentence, j.Meanwhile);
        // "Also tell him that" after "…, and text Omar" is about Omar, so it goes along with the last wish.
        while (own && at < 0 && old.TrimEnd(' ', '.', '!', '?').EndsWith(part.TrimEnd(' ', '.', '!', '?'), StringComparison.OrdinalIgnoreCase) && j.Added.FirstOrDefault() is { Passed: false } more && Which.GoesOn(more.Text))
        {
            j.Added.RemoveAt(0); j.Told = Math.Max(0, j.Told - 1);
            j.Spoke.Remove((more.Text, more.Chat));
            Add(other, more with { Passed = true });
        }
        Go(other);
        return true;
    }

    private static readonly HashSet<string> Small = new() { "what", "which", "who", "whom", "when", "where", "how", "should", "would", "could", "can", "does", "did", "you", "want", "mean", "the", "for", "with", "and", "that", "this", "are", "now", "one", "him", "her", "them", "your", "time" };

    /// <summary>A word of the question stands in the words, so they answer it, whatever they begin with.</summary>
    private static bool Shares(string words, string question)
    {
        static IEnumerable<string> Parts(string s) => Router.Key(s).Split(' ').SelectMany(w => new[] { w, Regex.Replace(w, "^(?:و?[بلف]?ال|لل|[وبلف])(?=..)", "") }).Where(w => w.Length > 2 && !Small.Contains(w));
        return Parts(words).Intersect(Parts(question)).Any();
    }

    /// <summary>"join 2": the words are for that job. When they came while this one ran, or after it, only those go there. False: there is no such job.</summary>
    /// <param name="told">How many of the added words the AI had read before this turn.</param>
    private bool Join(Job j, int number, int told)
    {
        // One that ended after the AI read the list can still be meant, whatever window it is in.
        if ((Live().Find(o => o != j && o.Number == number) ?? past.FindLast(o => o.Number == number && Recently(o.EndedAt) && o.Home is { } h && desk.Exists(h.Hwnd))) is not { } to) return false;
        var first = j.Mark.Rounds == 1;
        var moves = first && j.From is null ? j.Added.Prepend(new Said(j.Text, j.OpenMic, j.Heard, !j.Unsure, Near: j.Near)).ToList() : j.Added.Skip(told).ToList();
        if (moves.Count == 0 || moves.Exists(m => m.Passed)) return false;
        j.Joined = first;
        if (!first || j.From is not null) j.Added.RemoveRange(told, j.Added.Count - told); else j.Added.Clear();
        j.Told = j.Added.Count;
        j.Spoke.RemoveAll(w => moves.Exists(m => m.Text == w.Text));
        foreach (var words in moves) Reach(jobs.Find(o => o.Number == number) ?? to, words with { Passed = true });
        return true;
    }

    // ---- places ------------------------------------------------------------------------------------------------

    private bool Others(Job j) => jobs.Exists(o => o != j && !o.Short);

    /// <summary>Another job works in this window.</summary>
    private bool Taken(Job j, nint window) => !j.Short && jobs.Exists(o => o != j && o.Place == window);

    /// <summary>Waits until no other job works in the window that this one is in now. It keeps none itself meanwhile, so two never wait for each other.</summary>
    private async Task Alone(Job j)
    {
        if (j.Home is not { } home || !Taken(j, home.Hwnd)) return;
        await Release(j);
        j.Place = 0;
        Wait(j, Doing.Waiting);
        while (j.Home is { } now && Taken(j, now.Hwnd)) await Task.Delay(20, j.Token);
        Wait(j, Doing.Working);
    }

    /// <summary>A browser window that a job left, for one that finds no room for another. 0: none.</summary>
    private nint Spare(Job j) => pages.Find(w => desk.Exists(w) && w != owner && !jobs.Exists(o => o != j && (o.Own == w || o.Place == w)));

    private bool Room() { pages.RemoveAll(w => !desk.Exists(w)); return pages.Count < MostWindows; }

    // ---- the pill ----------------------------------------------------------------------------------------------

    /// <summary>A line for each job: what runs, what just ended beside others, and what asks.</summary>
    private List<JobLine> Rows()
    {
        var now = clock.ElapsedMilliseconds;
        return jobs.Where(j => !j.Short).Concat(past.Where(p => p.Beside && now - p.EndedAt < ReadMs(p.Line))).Concat(asks.Select(a => a.Job)).Distinct().OrderBy(j => j.Id)
            .Select(j => asks.Exists(a => a.Job == j) ? new JobLine(j.Label, Doing.NeedsYou) : !jobs.Contains(j) ? new JobLine(j.Label, Doing.Done, j.Mark.Said ? j.Line : "")
                : new JobLine(j.Label, j.Pass is { Live: true } ? Doing.Hands : j.Does, j.List?.Line ?? "")).Concat(MegaLine()).ToList();
    }

    private void Draw()
    {
        var rows = Rows();
        Lines = rows.Count > 1 ? rows : Array.Empty<JobLine>();
        Changed?.Invoke();
    }

    /// <summary>What the job does now. Alone, its own words say so.</summary>
    private void Wait(Job j, Doing does)
    {
        if (j.Does == does) return;
        j.Does = does;
        if (Lines.Count > 0 || Rows().Count > 1) Draw();
    }

    /// <summary>Nothing more is said, so the pill shows what runs, or goes.</summary>
    private void Calm()
    {
        if (Listening || Question is not null) { Draw(); return; }
        var done = past.LastOrDefault(p => p.Beside && clock.ElapsedMilliseconds - p.EndedAt < ReadMs(p.Line));
        if (Rows().Count > 1) (Status, Visible) = ("", true);
        // What an open microphone heard shows only once there is something to do.
        else if (jobs.LastOrDefault() is { } j && !(j.OpenMic && j.Line == j.Text)) Status = j.Line;
        else if (jobs.Count == 0 && done is not null) Status = done.Line;
        else if (jobs.Count == 0 && mega is { } m) (Status, Visible) = ("Mega: " + m.Now, true);
        else Visible = false;
        Draw();
    }
}
