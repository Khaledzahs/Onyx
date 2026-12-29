using System.Diagnostics;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Onyx and Mega talk to each other while the owner listens, and Mega answers a question in seconds. Both think in sessions of their own that have
/// no tools and know no steps. A line is shown and said, and that is all: it is no <see cref="Said"/> and no <see cref="Job"/>, so no gate, rule or
/// fact ever sees one. What the owner says into the talk stays in it, too.
/// </summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>An answer that takes a moment and comes from no step: Mega's own.</summary>
        public Func<Job, Task<string>>? Later;
    }

    /// <summary>A talk, also one that is over: "go on" and "what did you two conclude" are about the newest.</summary>
    private sealed partial class Pair(string asked, IReadOnlyList<string> before, Nearby near, bool inCall, int left)
    {
        public readonly string Asked = asked;
        public readonly IReadOnlyList<string> Before = before;
        public readonly List<DuoLine> Lines = new();
        /// <summary>What else was heard when the owner asked for it.</summary>
        public readonly Nearby Near = near;
        /// <summary>It was asked for in a call, so a call does not pause it.</summary>
        public bool InCall = inCall;
        /// <summary>So many lines, and then the point.</summary>
        public int Left = left;
        /// <summary>Whose line is next. True: Mega's.</summary>
        public bool Next;
        public bool Runs;
        public string? Point;
        /// <summary>The line that is said now. -1: none.</summary>
        public int Now = -1;
        /// <summary>The whole of it, and the line that is said now with the one that is made meanwhile.</summary>
        public CancellationTokenSource Cts = new(), Turn = new();
        /// <summary>How many requests there were when it ended, and when that was.</summary>
        public int Requests;
        public long At;
    }

    /// <summary>One of the two, for the talk alone.</summary>
    private sealed class Talker(IBrain brain)
    {
        public readonly IBrain Brain = brain;
        /// <summary>The talk that its session knows, and how many lines of it.</summary>
        public Pair? Of;
        public int Seen, Turns;
        /// <summary>Its last line was made and never said.</summary>
        public bool Unheard;
        /// <summary>The tokens that were logged already.</summary>
        public (long In, long Out) Logged;
        /// <summary>What it used is counted for a talk up to here.</summary>
        public (long In, long Out) Counted;
        public double Paid;
    }

    /// <summary>In minutes: how long the two sessions stay for "go on", and how long that means the last talk.</summary>
    private const int StayMinutes = 5, MoreMinutes = 30;
    /// <summary>A session forgets all after sixteen turns (<see cref="ClaudeSession"/>). Before that it begins anew and gets the whole talk again.</summary>
    private const int MostTurns = 12;
    /// <summary>After a sound that cut a line, so long for the words to be read.</summary>
    private const int WordsWaitMs = 1500;
    /// <summary>What stands for "in which app" in the memory.</summary>
    private const string Together = "Onyx and Mega";

    /// <summary>Makes one of the two talkers, Mega or Onyx. The checks put a scripted one here, and an engine with a scripted AI has none.</summary>
    internal Func<bool, IBrain>? MakeTalker { get; set; }
    /// <summary>Says a line of Onyx or Mega, and tells whether it was heard to its end. Null: there is no voice, so it is only read.</summary>
    internal Func<string, bool, CancellationToken, Task<bool>>? Aloud { get; set; }
    /// <summary>This line comes next, so its sound can be made. Empty: none does.</summary>
    internal Action<string, bool>? Coming { get; set; }

    private readonly Talker?[] talkers = new Talker?[2];
    private Pair? pair;
    private int stays;
    /// <summary>The owner called Mega and speaks with them: until then their words are Mega's, without the name.</summary>
    private long withMega;
    private const int WithMegaMs = 30_000;
    /// <summary>What Mega offered to look into.</summary>
    private (string Task, long At)? digs;

    /// <summary>The two talk now.</summary>
    public bool TheyTalk => pair is { Runs: true };

    /// <summary>What shows that Mega says this, and not Onyx.</summary>
    internal const string OfMega = Duo.Mega + ": ";

    /// <summary>Words for the two, or about them. False: they are for something else, and take the way of all others.</summary>
    private bool ForTheTwo(Said said)
    {
        var text = said.Text;
        // A film can say much. Mega's name in it is as good as Onyx's, as in Direct.
        var sure = said.Sure || said.Near == Nearby.Quiet;
        var dig = digs; digs = null;
        if (dig is { } d && Question is null && sure && Recently(d.At) && (Asked.Agrees(text) || Digs.IsMatch(text))) { Replies(said, () => Calls(MegaAsk.Task, d.Task)); return true; }
        var call = Core.Mega.Call(text);
        if ((call is { Ask: MegaAsk.Answer, Task: var to } ? Duo.About(text, to) is { } own ? OfMega + own : null : Duo.About(text)) is { } about) { Replies(said, () => about); return true; }
        if ((sure || Duo.Names(text)) && Duo.For(text) is { } ask && (ask != DuoAsk.Show || pair is not null || Duo.Names(text)))
        {
            switch (ask)
            {
                case DuoAsk.Point: Replies(said, Conclusion); break;
                case DuoAsk.Show: Replies(said, ShowTalk); break;
                case DuoAsk.Can: Replies(said, () => "Yes. Say: you two talk about, and then what. You can cut in at any time."); break;
                default: Replies(said, () => Starts(said), passing: true); break;
            }
            return true;
        }
        if (pair is { Runs: false } was && sure && !Running && Question is null && Duo.GoesOn(text) && was.Requests == count && CanGoOn(was))
        {
            Forgets();
            GoOn(was);
            return true;
        }
        if (!TheyTalk && Question is null && Duo.Calls(text, sure))
        {
            withMega = clock.ElapsedMilliseconds + WithMegaMs;
            Replies(said, () => OfMega + (text.Any(c => c is >= '\u0600' and <= '\u06FF') ? "معاك ميغا. تفضل." : "I'm here. Go ahead."));
            return true;
        }
        if (TheyTalk && Into(pair!, said, call)) return true;
        // They called Mega and speak with them, until they turn to Onyx or to the PC, or fall silent.
        if (clock.ElapsedMilliseconds < withMega && !TheyTalk)
        {
            if (sure && call is null && Question is null && !said.Named && OpenTalk.Direct(text) is null && !Duo.Elsewhere(text, false) && OpenTalk.Kind(text) != OpenTalkKind.Stop) { Replies(said, null, j => Answers(j, text)); return true; }
            if (call is not { Ask: MegaAsk.Answer }) withMega = 0;
        }
        // While Mega works, "only small ones" belongs to that work. A question does not.
        if (call is not { Ask: MegaAsk.Answer, Task: var question } || (MegaWorks && !Core.Mega.Wonders(question))) return false;
        Replies(said, null, j => Answers(j, question));
        return true;
    }

    private static readonly Regex Digs = new(@"(?i)^\W*(?:(?:yes|yeah|ok|okay|sure|please|mega|and|then)\W+)*(?:dig|look|find|check|research)\b.{0,25}$|^\W*(?:(?:اي|ايه|نعم|تمام)\W+)?(?:[اأ]بحث|دور)(?!\w).{0,15}$", RegexOptions.CultureInvariant);

    /// <summary>What needs no session that plans steps.</summary>
    private void Replies(Said said, Func<string>? does, Func<Job, Task<string>>? later = null, bool passing = false)
    {
        var j = Make(said);
        (j.Reply, j.Later, j.Passing, j.Mark.Lane, j.Times) = (does, later, passing, "instant", heardAt);
        Forgets();
        Go(j);
    }
    private void Forgets() { early = null; Forget(); }

    /// <summary>In <see cref="Work"/>: what is said is Mega's when its text begins with their name. The voice says it without.</summary>
    private static string Speaks(Job j, string text)
    {
        if (text.StartsWith(OfMega, StringComparison.Ordinal)) j.Aloud = text[OfMega.Length..];
        return text;
    }

    /// <summary>What <see cref="Told"/> tells just now is Mega's, and not Onyx's.</summary>
    public bool MegaSays { get; private set; }

    /// <param name="aloud">The words for the voice. Null: the line itself.</param>
    private void Answered(string line, string? aloud)
    {
        MegaSays = line.StartsWith(OfMega, StringComparison.Ordinal);
        try { Told?.Invoke(Tell.Answer, aloud ?? line); } finally { MegaSays = false; }
    }

    // ---- Mega's own answers ------------------------------------------------------------------------------------

    /// <summary>Mega's view in seconds. Their errand in the background has a session of its own and does not hear of it.</summary>
    private async Task<string> Answers(Job j, string question)
    {
        if (Core.Mega.Secret(question)) return "There is a password or a code in that, so I don't pass it on to Mega.";
        if (Talks(true) is not { } mega) return "Mega is not here.";
        Show(j, OfMega + "thinking");
        var (clocks, lines) = (Stopwatch.StartNew(), new List<string>());
        // It may be another talk that this session knows.
        await foreach (var line in mega.Brain.Lines(Duo.Question(question, Refers(question)), null, j.Token)) lines.Add(line);
        mega.Turns++;
        var (words, dig) = Duo.Clean(lines);
        if (words.Length == 0) throw new BrainError("Mega said nothing. Ask again.");
        AppLog.Info("duo", $"Mega answered in {clocks.ElapsedMilliseconds} ms{(dig ? " and offers to look into it" : "")}{Spent(mega)}");
        if (dig) (words, digs) = (words + (words.Any(c => c is >= '\u0600' and <= '\u06FF') ? " تبيني أبحث عنه؟" : " Shall I look into it?"), (question, clock.ElapsedMilliseconds));
        Stays();
        if (withMega > 0) withMega = clock.ElapsedMilliseconds + WithMegaMs;
        return OfMega + words;
    }

    private static readonly Regex Pointing = new(@"(?i)\b(?:it|that|this|them|these|those|he|she|him|her)\b|\b(?:talk|discuss|debate|argue)\W*$|(?:هذا|هذي|هذه|عنه|عنها|فيه|فيها)", RegexOptions.CultureInvariant);

    /// <summary>The last things that were said, when these words lean on them. Nothing with a password or a code, and nothing out of a loud room.</summary>
    private List<string> Refers(string words) => !Pointing.IsMatch(words) ? new() : talk.TakeLast(3).Select(t => t.Done).Where(d => !d.Loud && !Recall.Secret($"{d.Said} {d.Answer}"))
        .Select(d => $"Owner: {Prompt.Quote(d.Said, 200)}{(d.Answer is { } a ? " | Onyx: " + Prompt.Quote(a, 300) : "")}").ToList();

    // ---- the talk ----------------------------------------------------------------------------------------------

    /// <param name="about">The subject, when the AI made it out. Else the owner's own words say it.</param>
    private string Starts(Said said, string? about = null)
    {
        if (Core.Mega.Secret(said.Text)) return "There is a password or a code in that, so we leave it alone.";
        if (Talks(true) is null || Talks(false) is null) return "Mega is not here.";
        EndPair("stopped");
        withMega = 0;
        Runs(new Pair(about is null ? said.Text : $"{said.Text} ({about})", Refers(said.Text), said.Near, Nearby == Nearby.Call, TalkLines));
        return "Mega and I will talk it over.";
    }

    /// <summary>What the owner says while the two talk. False: it is for the PC, or for the errand of Mega.</summary>
    private bool Into(Pair p, Said said, (MegaAsk Ask, string Task)? call)
    {
        var (text, to) = (said.Text, said.Named ? false : Duo.To(said.Text));
        // A piece of the last two lines, out of the loudspeakers. It must never count as the owner's words.
        if (!said.Sure && to is null && Duo.Own(text, string.Join(' ', p.Lines.Where(l => l.Who is not null).TakeLast(2).Select(l => l.Text)))) return true;
        if (Duo.Ends(text))
        {
            EndPair("stopped");
            // What runs at the same time is meant as well.
            if (Running || Question is not null || Core.Mega.All(text)) return false;
            Forgets();
            Finish("Stopped. Say “go on” for more.");
            return true;
        }
        if (Question is not null || call is { Ask: not MegaAsk.Answer } || Duo.Elsewhere(text, said.Named)) return false;
        // A friend in the call, or a film.
        if (!said.Sure && to is null && said.Near != Nearby.Quiet) return true;
        Forgets();
        if (Core.Mega.Secret(text)) { Finish("There is a password or a code in that, so we leave it out."); return true; }
        p.Lines.Add(new(null, text));
        p.Next = to ?? !(p.Lines.LastOrDefault(l => l.Who is not null)?.Who ?? true);
        // Both take it up, also near the end. It is a subject of its own.
        p.Left = Due(p) ? 2 : Math.Max(p.Left, 2);
        p.Since = p.Lines.Count;
        p.Turn.Cancel();
        return true;
    }

    private Talker? Talks(bool mega)
    {
        if (talkers[mega ? 1 : 0] is { } there) return there;
        // Never the real ones beside a scripted AI.
        if (MakeTalker is null && makeBrains is not null) return null;
        var words = Duo.Instructions(mega, settings.Wit);
        var brain = MakeTalker?.Invoke(mega) ?? (mega ? new ClaudeSession(Core.Mega.Model, true, BrainFolder, instructions: words, key: settings.Model is { Kind: ModelKind.Claude, Paid: true } paid ? Key(paid) : null)
            : settings.Model.Talker(BrainFolder, words, Key(settings.Model)));
        // The plan pays for the talk as well, so it is told how much is left.
        var ui = SynchronizationContext.Current;
        brain.Used += share => ui?.Post(_ => Spent(share), null);
        return talkers[mega ? 1 : 0] = new(brain);
    }

    /// <summary>The next line of one of the two. It is asked for while the line before it is said.</summary>
    private async Task<string> Line(Pair p, bool mega, CancellationToken token)
    {
        var last = p.Left == 0;
        for (var again = false; ; again = true)
        {
            var t = Talks(mega) ?? throw new BrainError("Mega is not here.");
            if (t.Turns >= MostTurns) { t.Brain.Renew(); (t.Of, t.Turns) = (null, 0); }
            var (whole, upTo, lines, clocks) = (t.Of != p, p.Lines.Count, new List<string>(), Stopwatch.StartNew());
            var move = !last && Duo.Moves(p.Lines, p.Since);
            var news = whole ? p.Lines.ToList() : p.Lines.Skip(t.Seen).Where(l => l.Who != mega).ToList();
            try
            {
                t.Turns++;
                await foreach (var line in t.Brain.Lines(Duo.Turn(mega, whole ? p.Asked : null, p.Before, news, last, !whole && t.Unheard, move, p.Subjects), null, token)) lines.Add(line);
                var words = Duo.Clean(lines, one: last).Words;
                if (words.Length == 0) throw new BrainError("There was no answer.");
                (t.Of, t.Seen, t.Unheard) = (p, upTo, false);
                p.Opens = move ? words : null;
                AppLog.Info("duo", $"{Duo.Name(mega)}'s line after {clocks.ElapsedMilliseconds} ms, {words.Split(' ').Length} words");
                return words;
            }
            // Its session is gone, and what it knew of the talk with it.
            catch (BrainError e) when (!again) { AppLog.Info("duo", $"{Duo.Name(mega)} is asked again: {Explain(e)}"); t.Brain.Renew(); (t.Of, t.Turns) = (null, 0); }
            finally { Counts(p, t); }
        }
    }

    /// <summary>One line after the other, until the point, a stop or a failure. While the owner speaks or a request runs it waits.</summary>
    private async void Runs(Pair p)
    {
        (pair, p.Runs, p.Cts, p.Began, p.Full) = (p, true, new(), clock.ElapsedMilliseconds, null);
        Task<string>? made = null;
        // A pause and "go on" right after it give the talk another one, and then this loop is over.
        var mine = p.Cts;
        try
        {
            while (true)
            {
                var token = (p.Turn = CancellationTokenSource.CreateLinkedTokenSource(mine.Token)).Token;
                var (last, mega, then, ready) = (p.Left == 0, p.Left != 0 && p.Next, false, false);
                try
                {
                    var words = await (made ?? Made(p, mega, token));
                    (made, ready) = (null, true);
                    await Rests(p, token);
                    // The owner spoke while it was made, so it does not fit any more.
                    token.ThrowIfCancellationRequested();
                    if (!p.Runs || mine != p.Cts) return;
                    (p.Now, p.Next) = (p.Lines.Count, !mega);
                    if (p.Lines.Count == 0 || p.Opens == words) { p.Since = p.Lines.Count; p.Subjects.Add(Duo.Subject(words)); }
                    p.Lines.Add(new(mega, words));
                    // After a line of Mega's, for Onyx says the point. Not when only the two lines for the owner's last words are left.
                    if (!last && mega && p.Left > 2 && Due(p)) p.Left = 1;
                    if (!last) { p.Left--; made = Made(p, then = p.Left != 0 && !mega, token); }
                    Finish($"{Duo.Name(mega)}: {words}");
                    var heard = true;
                    if (Aloud is { } say) heard = await say(words, mega, token); else await Task.Delay(ReadMs(words), token);
                    if (heard) p.Now = -1; else Cuts(p);
                    Writes(p);
                    if (last)
                    {
                        var full = p.Full;
                        p.Point = words; EndPair("done");
                        if (full is not null) { full += " Say “go on” for more."; Finish(full); Told?.Invoke(Tell.Answer, full); }
                        return;
                    }
                    if (heard) continue;
                    // It was a sound, or their words come in a moment.
                    for (var waits = Stopwatch.StartNew(); voiced || Listening || waits.ElapsedMilliseconds < WordsWaitMs; ) await Task.Delay(40, token);
                }
                catch (OperationCanceledException) when (!mine.IsCancellationRequested)
                {
                    // The owner said something for the two. What was made ahead does not fit any more.
                    Coming?.Invoke("", false);
                    var still = p.Now < 0;
                    Cuts(p); Writes(p);
                    // One of the two made a line that nobody will hear.
                    if ((still ? ready : made is { IsCompletedSuccessfully: true }) && talkers[(still ? mega : then) ? 1 : 0] is { } its) its.Unheard = true;
                    made = null;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (e is not BrainError) Native.Log("duo", e);
            if (!p.Runs || pair != p) return;
            EndPair("failed");
            var why = e is BrainError b ? Explain(b) : "Our talk broke off. Say “go on” to try again.";
            Finish(why, failed: true); Told?.Invoke(Tell.Failure, why);
        }
    }

    /// <summary>The line that is said now is not heard to its end.</summary>
    private static void Cuts(Pair p) { if (p.Now >= 0) p.Lines[p.Now] = p.Lines[p.Now] with { Cut = true }; p.Now = -1; }

    /// <summary>The next line, and its sound as soon as its words are there.</summary>
    private async Task<string> Made(Pair p, bool mega, CancellationToken token)
    {
        var made = Line(p, mega, token);
        // Whoever waits for it hears of a failure. After a cut nobody does.
        _ = made.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        var words = await made;
        if (!token.IsCancellationRequested) Coming?.Invoke(words, mega);
        return words;
    }

    private async Task Rests(Pair p, CancellationToken token)
    {
        while (Listening || voiced || Question is not null || Running) await Task.Delay(40, token);
        if (Nearby != Nearby.Call || p.InCall) return;
        // Nobody asked for it in this call.
        EndPair("paused");
        Finish("You are in a call, so we paused. Say “Onyx, go on” for the rest.");
    }

    private void EndPair(string end)
    {
        if (pair is not { Runs: true } p) return;
        p.Ran = Ran(p);
        p.Runs = false;
        p.Cts.Cancel();
        Coming?.Invoke("", false);
        Cuts(p);
        var said = p.Lines.Count(l => l.Who is not null);
        AppLog.Info("duo", $"the talk is {end} after {said} lines{string.Concat(talkers.OfType<Talker>().Select(Spent))}");
        if (said > 0) Keeps(p, end);
        (p.Requests, p.At) = (count, clock.ElapsedMilliseconds);
        if (said > 0) Writes(p, $"{end}: {Talk!.Used}");
        Stays();
    }

    /// <summary>The owner's words and what the two came to. No line of the talk is kept as the owner's.</summary>
    private void Keeps(Pair p, string end)
    {
        var point = p.Point is { } came && !Recall.Secret(came) ? "You two came to this: " + came : null;
        talk.Add((clock.ElapsedMilliseconds, null, new Done(++count, "(a talk of Onyx and Mega) " + p.Asked, "", Array.Empty<string>(), point, end == "done" ? "done" : "the owner stopped it") { Loud = p.Near != Nearby.Quiet }));
        if (talk.Count > MostTalk) talk.RemoveAt(0);
        // What was said before it can hold text of a window.
        var id = count;
        Beside("memory", () => { if (!Recall.Secret(p.Asked)) kept?.Add(new Memo(DateTime.Now, Recall.Clean(p.Asked), Together, end, p.Before.Count == 0 && p.Point is not null && point is not null ? Recall.Clean(p.Point) : null, false, p.Near) { Id = id }); return true; }, false);
    }

    private string Conclusion()
    {
        if (pair is { } p)
            return p.Runs ? "We are still at it."
                : p.Point is { } point ? "We came to this: " + point
                : p.Lines.LastOrDefault(l => l is { Who: not null, Cut: false }) is { } l ? $"We did not get to the end. The last thing {(l.Who == true ? "Mega" : "I")} said was: {l.Text}" : "We did not get far.";
        return kept?.All.LastOrDefault(m => m.App == Together && m.Answer is not null) is { } m ? $"On {m.At.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)} we came to this: {m.Answer}" : "We have not talked about anything yet. Say: you two talk about, and then what.";
    }

    // ---- the two sessions --------------------------------------------------------------------------------------

    /// <summary>What a session used since the last time it was written down. Every token counts on the owner's plan.</summary>
    private static string Spent(Talker t)
    {
        var ((had, wrote), (all, answers)) = (t.Logged, t.Brain.Tokens);
        t.Logged = (all, answers);
        return all == had ? "" : $"; {all - had} tokens read, {answers - wrote} written";
    }

    /// <summary>They stay a few minutes for "go on" and for the next question, and then their programs end.</summary>
    private async void Stays()
    {
        var mine = ++stays;
        await Task.Delay(TimeSpan.FromMinutes(StayMinutes));
        if (mine == stays && !TheyTalk) EndTalkers();
    }

    private void EndTalkers()
    {
        foreach (var t in talkers) t?.Brain.Stop();
        Array.Clear(talkers);
    }
}
