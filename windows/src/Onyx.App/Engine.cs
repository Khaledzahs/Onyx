using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>A failure the owner sees as it is. It ends the request.</summary>
internal class OnyxError(string message) : Exception(message);

/// <summary>A step the safety rules never allow. The AI gets one chance to do without it.</summary>
internal sealed class Refused(string text) : OnyxError(text);

/// <summary>A step that could not be done here. The plan may recover from it.</summary>
internal sealed class Miss(string text, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) : Exception(text)
{
    public string Text => Message;
    /// <summary>Where in the code it was thrown, so that the log can tell the reason without a word of it.</summary>
    public string Where => $"{System.IO.Path.GetFileNameWithoutExtension(file)} {line}";
    /// <summary>A rule for messages or calls held the step back. The AI has to hear why and choose again, so it is no sign of a hunt.</summary>
    public bool Rule { get; init; }
}

/// <summary>A step that cannot be taken back and that the owner's words did not ask for. It is left out, never asked about.</summary>
internal sealed class Unasked(Verdict.Needs step) : Exception(step.What)
{
    public Verdict.Needs Step => step;
}

internal enum Phase { Idle, Listening, Thinking, Acting, Asking }

/// <summary>What the owner is told at the end of a request.</summary>
internal enum Tell { Answer, Failure, Question }

/// <summary>Words as they arrive. <paramref name="Heard"/> is a second reading of the same audio, when there is one.</summary>
/// <param name="Named">They began with the name, so there is no doubt who they are for.</param>
/// <param name="Chat">The one chat of a list that they are for.</param>
/// <param name="Read">The AI had them while that chat was open.</param>
/// <param name="Breath">The whole sentence, when these are a part of it that became a job of its own.</param>
/// <param name="Passed">Another job gave them to this one, which cannot give them on. Two would do that for ever.</param>
internal sealed record Said(string Text, bool OpenMic = false, string? Heard = null, bool Named = false, Who? Chat = null, bool Read = false, bool Passed = false, Nearby Near = Nearby.Quiet, Mended? Mended = null, string? Breath = null)
{
    /// <summary>Typed, said with the talk key or after the name. Anything else could have come from a video.</summary>
    public bool Sure => !OpenMic || Named;
    public bool Read { get; set; } = Read;
}

/// <summary>A chat of a list as the owner's words name it.</summary>
/// <param name="Channel">Only where two chats have the name.</param>
/// <param name="Whole">Else the name was read off a row that goes on with the last message.</param>
internal sealed record Who(string Name, string Channel, bool Whole) { public override string ToString() => Channel.Length > 0 ? $"{Name} on {Channel}" : Name; }

/// <summary>
/// The request loop: look, plan, check, act (the Windows twin of Engine.swift). It runs on the UI thread; screen
/// reading runs on worker threads. One request runs at a time, and what the owner says meanwhile joins it. Its steps wait while
/// the owner speaks or uses the PC. Nothing here asks for permission: a step runs, is left out, or is refused (<see cref="Verdict"/>).
/// The AI sessions are in Engine.Brains.cs, windows and picture clicks in Engine.Desktop.cs.
/// </summary>
internal sealed partial class Engine
{
    private sealed class Mark
    {
        /// <summary>The kinds of the steps in order, "round" before each turn of the AI and "missed" after a step that did not work. Never a word of a step.</summary>
        public readonly List<string> Path = new();
        public string Lane = "", Why = "";
        /// <summary>What the owner was told when it failed.</summary>
        public string? Told;
        public double Scan;
        public bool Asked, Failed, Stopped, Said, Read, Ignored;
        public int Rounds, Mismatched, Steps, Settles, Checks, LeftOut, Refused;
        public double? Brain, First, Speech, Tail;
        public double Settle;
    }

    /// <summary>One request. Partial, so each part of the engine keeps what it needs to know about it in its own file.</summary>
    private sealed partial class Job(int id, Said said)
    {
        public int Id { get; } = id;
        /// <summary>Less what the AI made a job of its own.</summary>
        public string Text { get; set; } = said.Text;
        /// <summary>As the owner said it, before a part became a job of its own. It is known when it is heard again.</summary>
        public string Sentence = said.Text;
        /// <summary>A message that it typed went out, or may have.</summary>
        public bool Posted;
        public bool OpenMic => said.OpenMic;
        public string? Heard => said.Heard;
        public string Line = said.Text;
        /// <summary>It ends with a step that was left out, and the line says which.</summary>
        public bool Undone;
        public readonly CancellationTokenSource Cts = new();
        public readonly Mark Mark = new();
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        /// <summary>When its words were spoken and read. Null for typed ones.</summary>
        public Times? Times;
        public Front? Home;
        public string? Start;
        public List<string> Trail = new();
        public bool Ended;
        /// <summary>The newest picture the AI got, and the windows as they were then. A picture is only good for the next steps.</summary>
        public Glimpse? Picture, Canvas;
        public IReadOnlyList<Place> Seen = Array.Empty<Place>();
        public int Looks;
        /// <summary>The windows and screens the AI was last shown, which the numbers in "window 2" count.</summary>
        public (IReadOnlyList<Place> Windows, IReadOnlyList<RectD> Screens)? Listed;

        /// <summary>The question this request answers, and the request it was about.</summary>
        public (string Question, string Request)? Asked;
        /// <summary>What was said while this ran, oldest first, and how many of these the AI has read.</summary>
        public readonly List<Said> Added = new();
        public int Told;
        /// <summary>The same before the turn that runs.</summary>
        public int ToldBefore;
        /// <summary>The owner corrected the work or went to another place, so the rest of the plan is out of date.</summary>
        public bool Corrected;
        /// <summary>Talk from the room has cost this request its one extra round, and how many steps were done then.</summary>
        public bool Indulged;
        public int Righted;
        /// <summary>A step, or the owner, may have changed the screen since it was last read.</summary>
        public bool Moved;
        /// <summary>The owner used the mouse or keyboard, and the AI has not been told yet.</summary>
        public bool Touched;
        /// <summary>How far a type step got that they cut short.</summary>
        public string Cut = "";
        /// <summary>The page as it was before the last scroll. The next read tells whether it moved.</summary>
        public (Front Front, Glance Layout)? Before;
        /// <summary>How long talk in the room has held the steps up, in milliseconds.</summary>
        public long Hushed;
        /// <summary>It had its look at what a click did (<see cref="Unproved"/>).</summary>
        public bool Proved;
        /// <summary>The box with the keyboard holds only what Onyx typed. Read before each step of an <see cref="Unsure"/> request.</summary>
        public bool Ours;
        /// <summary>The step that runs now sends something.</summary>
        public bool Sending;
        /// <summary>The owner agreed to this kind of step after it was left out.</summary>
        public Act? Granted;
        /// <summary>A lasting rule was kept or dropped, and the AI has heard that its yes is not enough.</summary>
        public bool Ruled, ToldRule;
        /// <summary>The AI has heard that the owner named Paint.</summary>
        public bool ToldPaint;
        /// <summary>The chat whose Close, or Reopen, the step that runs now presses, and the chats that it closed.</summary>
        public (string Who, bool Again)? Closing;
        public readonly List<string> Closed = new();
        /// <summary>The last step that was left out.</summary>
        public Verdict.Needs? Left;
        /// <summary>What the AI wants to know. It ends the request.</summary>
        public string? Question;
        /// <summary>The owner answered it, or went on with the request in other words.</summary>
        public bool Answered;
        /// <summary>The last thing that did not work, for when nothing else does either.</summary>
        public string? Missed;
        /// <summary>The notification panel that this request opened.</summary>
        public nint Panel;

        /// <summary>From the open microphone and without the name, so a video could have said it.</summary>
        public bool Unsure => !said.Sure;
        /// <summary>What else the microphone heard when it was said without the name.</summary>
        public Nearby Near => said.Near;
        /// <summary>It was said while another request ran, so it is no more sure to be a wish than words that join one (<see cref="Unlocks"/>).</summary>
        public bool Meanwhile;
        /// <summary>Nothing but a scroll or a key, without the AI. Only the newest one of a row is remembered.</summary>
        public bool Passing;
        /// <summary>What is in front besides the controls, while it is being read.</summary>
        public (Task<Seen> Seen, Front Front, Stopwatch Since)? Around;
        /// <summary>Who the message goes to. <see cref="BeforeSend"/> sets it, and a verified send puts it on the names list.</summary>
        public string? Recipient { get; set; }
        /// <summary>What became of the text typed last. Null until a step sends it.</summary>
        public Sent? Went;
        /// <summary>Why the message has not gone out. The AI gets one turn to put it right.</summary>
        public string? Unsent;
        /// <summary>Something went out that nothing on screen confirmed.</summary>
        public bool Unconfirmed;
        /// <summary>New words of the owner held the message back. It stands in the box, and what the AI types next takes its place.</summary>
        public bool Kept;

        /// <summary>The owner's words of this request, with what they added that the AI has read.</summary>
        public string Spoken => string.Join(". Then they said: ", Added.Take(Told).Select(a => a.Text).Prepend(Text));
        /// <summary>For History: of a job that goes on after its end only what is new. The rest stands there already.</summary>
        public string Newest => From is { } from && Told > from.Told ? string.Join(". Then they said: ", Added.Take(Told).Skip(from.Told).Select(a => a.Text)) : Spoken;
        /// <summary>Steps left out because nobody asked for them, without the sends of a list.</summary>
        public int Tries;
        /// <summary>The request with everything said about it so far.</summary>
        public string Whole => Asked is { } a ? $"{a.Request}. They answered: {Spoken}" : Spoken;
        public void Acted() { YesUsed |= ByYes; Mark.Steps++; Mark.First ??= Clock.Elapsed.TotalMilliseconds; }

        // ---- beside other jobs ----
        /// <summary>What the owner and the AI call it: "number 2", and its name on the pill.</summary>
        public int Number { get; set; }
        public string Label { get; set; } = "";
        /// <summary>Its own AI session while it runs, and how it thinks.</summary>
        public IBrain? Brain { get; set; }
        public Lane Lane { get; set; }
        /// <summary>The chats of a job that goes through a list of them.</summary>
        public Ledger? List { get; set; }
        /// <summary>The window it has claimed, with its first acting step. 0: none yet.</summary>
        public nint Place { get; set; }
        /// <summary>When it ended, on <see cref="clock"/>.</summary>
        public long EndedAt { get; set; }
        /// <summary>For the log, in milliseconds: waiting for the floor, holding it, and waiting for a session.</summary>
        public long FloorWait { get; set; }
        public long FloorHeld { get; set; }
        public long SessionWait { get; set; }
        /// <summary>For the log: how many characters the AI wrote to type and to say.</summary>
        public int TypeChars, SayChars;
    }

    public const string AdminText = "That app runs as administrator, so Windows blocks Onyx from controlling it.";

    public event Action? Changed;
    public string Status { get; private set; } = "";
    /// <summary>The question that waits for the owner's next words. The request that asked it has ended, and no timer runs.</summary>
    public string? Question => asks.Count > 0 ? asks[0].Text : null;
    public bool Listening { get; private set; }
    public bool Visible { get; private set; }
    public Phase Phase { get; private set; }
    public bool Running => jobs.Count > 0;
    /// <summary>"Wait" in the room could be for any of them.</summary>
    public bool Many => jobs.Count(j => !j.Short) > 1;
    /// <summary>What hands-free may hear besides the owner.</summary>
    public Nearby Nearby { get; set; }
    /// <summary>What the friend in a call says comes out of loudspeakers, so the microphone hears it too.</summary>
    public bool Speakers { get; set; }
    /// <summary>What <see cref="Finish"/> put on the pill did not work, or was not done.</summary>
    public bool Failed { get; private set; }
    /// <summary>The next words may be a bare "yes" or "no": a question is open, or a step was just left out.</summary>
    public bool Expecting => Question is not null || (!Running && left is { } l && Recently(l.At));
    /// <summary>The owner stopped everything. Speech listens for this to drop the words it is recording.</summary>
    public event Action? Halted;
    /// <summary>An answer, a failure or a question, once, when a request ends. "Done" is never told.</summary>
    public event Action<Tell, string>? Told;
    /// <summary>Counts every stop. Words that were still being transcribed when it changed are dropped.</summary>
    public int Generation { get; private set; }

    private readonly Settings settings;
    private readonly IDesk desk;
    private readonly Limits limits;
    private readonly Router router = new();
    /// <summary>This run's requests, what came of them and where. The AI sees the last eight. What goes to the disk is in <see cref="kept"/>.</summary>
    private readonly List<(long At, Front? Home, Done Done)> talk = new();
    private const int MostTalk = 50, PromptTalk = 8;
    /// <summary>How long the request before still counts for words that go on from it, in milliseconds.</summary>
    private const int FollowMs = 120_000;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private (Verdict.Needs Step, Job Job, long At, nint Window, string Title)? left;
    /// <summary>The last request that was only <see cref="Job.Passing"/>.</summary>
    private int passing;
    /// <summary>When and in which message box Onyx last typed, and all it typed there. A bare "send it" from the room sends nothing else.</summary>
    /// <param name="Alone">The owner touched nothing between its texts.</param>
    /// <param name="Held">What the box held after them, when that was only Onyx's text above a signature or a quoted mail.</param>
    /// <param name="Wiped">Onyx began to empty the box to type the text anew. So an empty box does not show that the owner's Enter sent it.</param>
    /// <param name="Chat">Whose chat it stands in, where the title tells.</param>
    /// <param name="Last">The newest piece of it.</param>
    private sealed record Draft(long At, string Box, string Text, bool Alone, Task<string?>? Held, bool Wiped = false, string? Chat = null, string Last = "");
    /// <summary>By window. Gone once it is sent or taken out again.</summary>
    private readonly Dictionary<nint, Draft> typed = new();
    private const int TypedMs = 300_000;
    private int count;
    private CancellationTokenSource? hide;
    private Task<Shot?>? early;
    /// <summary>When <see cref="early"/> began, on <see cref="clock"/>.</summary>
    private long earlyAt;
    /// <summary>A read of the screen serves a request that begins within this time: from the last reading of the words to the request it is about half a second.</summary>
    private const int EarlyMs = 1000;
    /// <summary>When Onyx last brought the owner's window back up from behind its own, on <see cref="clock"/>.</summary>
    private long asideAt = -AsideMs;
    /// <summary>A window that Onyx raised is in front within this time, or Windows did not bring it.</summary>
    private const int AsideMs = 500;

    /// <summary>
    /// Reads the owner's window while their last words are still being read, so the request does not begin with that. Called at every pause; a read
    /// that is young enough stays. <see cref="Begin"/> takes it only while it is young and their hands have rested since, and <see cref="Look"/>
    /// only for the window that is still in front.
    /// </summary>
    private void ReadAhead()
    {
        // A turn of a job has its own app in front.
        if (hold is not null || Young(early?.IsCompleted == true ? 400 : EarlyMs) || desk.Of(owner) is not { } front) return;
        early = Task.Run(() => desk.Scan(front));
        earlyAt = clock.ElapsedMilliseconds;
    }

    /// <summary>
    /// The read began less than so many milliseconds ago, and nothing has changed the screen since that Onyx knows of: the owner has not pressed a key,
    /// clicked or turned the wheel, and no request runs or has ended. A hook that hears nothing cannot tell.
    /// </summary>
    private bool Young(int most) => early is not null && clock.ElapsedMilliseconds - earlyAt is var age && age < most && !desk.Deaf && desk.IdleMs > age
        && jobs.Count == 0 && !past.Exists(p => p.EndedAt >= earlyAt);

    /// <summary>The last app in front that was not Onyx.</summary>
    public nint LastApp { get; set; }

    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "brave.exe", "firefox.exe", "opera.exe", "vivaldi.exe", "arc.exe", "comet.exe",
    };

    /// <param name="desk">This PC, or a scripted one in the headless checks.</param>
    /// <param name="brains">Makes the AI sessions from the installed app names. Null: the ones in the settings.</param>
    /// <param name="limits">Null: the real ones.</param>
    public Engine(Settings settings, IDesk? desk = null, Func<IReadOnlyList<string>, Brains>? brains = null, Limits? limits = null)
    {
        this.settings = settings;
        Told += (_, text) => toldLast = text;
        this.desk = desk ?? new RealDesk();
        makeBrains = brains;
        this.limits = limits ?? new();
    }

    /// <summary>Makes a picture and tells what came of it, in words for the AI. The second argument shows the owner how far it is.</summary>
    internal Func<Step.Picture, Action<string>, CancellationToken, Task<string>> Paint { get; set; } = (_, _, _) => throw new Miss("Pictures cannot be made here.");
    /// <summary>The words ask for a picture, so what makes it may get ready.</summary>
    internal Action PaintSoon { get; set; } = () => { };
    /// <summary>These words may end in a picture. Beside one the other voice speaks, and she is read while the AI thinks.</summary>
    internal Action? Draws { get; set; }

    /// <summary>What was asked, oldest first, for the history card: the newest of earlier days, then this run's. Those of earlier runs have numbers below zero.</summary>
    public IReadOnlyList<(DateTime At, Done Done)> History => Earlier().Concat(talk.Select(t => (DateTime.Now.AddMilliseconds(t.At - clock.ElapsedMilliseconds), t.Done))).ToList();
    public void ClearHistory() => TakeOut("all you asked", _ => true, k => k.Clear(), _ => true);
    /// <summary>Takes one request out of it, as if it had never been said.</summary>
    public void Forget(int id)
    {
        var said = History.FirstOrDefault(h => h.Done.Id == id).Done?.Said;
        TakeOut($"“{said}”", n => n == id, k => k.Forget(id), t => said is not null && t.Asked.Any(a => said.Contains(a, StringComparison.Ordinal)));
    }
    /// <summary>The requests since the start that came to a good end, and the seconds they took in all.</summary>
    public (int Count, double Seconds) Tally { get; private set; }

    private bool Recently(long at) => clock.ElapsedMilliseconds - at < FollowMs;

    public void Shutdown()
    {
        Stop();
        mega?.Cts.Cancel(); Clears();
        StopBrains();
        desk.Up();
        // Also when no app has read the table yet: Windows forgets a clipboard whose program ends, and what the owner had copied with it.
        desk.GiveBack();
        desk.Dispose();
    }

    // ---- talking -----------------------------------------------------------------------------------------------

    /// <summary>The hotkey went down. Requests that run go on; a head start reads the screen while the owner talks.</summary>
    /// <param name="again">This hold is on already, and only the words of the one before came in between.</param>
    public void BeginListening(bool again = false)
    {
        Rouse();
        if (!again) Forget();
        ahead ??= new(touches);
        // A turn of a job has its own app in front.
        if (hold is null)
        {
            StepAside();
            ReadAhead();
        }
        heldUntil = clock.ElapsedMilliseconds + HoldMs; talkAt = clock.Elapsed.TotalMilliseconds;
        Listening = true;
        if (pressedAt == 0) pressedAt = Stopwatch.GetTimestamp();
        Phase = Phase.Listening;
        hide?.Cancel(); hide = null;
        Visible = true;
        Status = Question ?? "Listening";
        Draw();
    }

    public void Transcribing()
    {
        // The words of the talk key are still being read.
        heldUntil = clock.ElapsedMilliseconds + HoldMs;
        // The read from when the key went down may be seconds old by now.
        ReadAhead();
        if (Question is null) { Status = "One moment"; Phase = Phase.Thinking; Draw(); }
    }

    /// <summary>The hold ended without words to act on.</summary>
    public void EndListening(string? message)
    {
        Listening = false; pressedAt = 0;
        heldUntil = 0;
        Forget();
        if (Question is not null) { Phase = Phase.Asking; Status = Question; Draw(); return; }
        if (Running) { Phase = Phase.Acting; Calm(); }
        else if (message is not null) Finish(message, failed: true);
        else Hide();
    }

    private void Hide() { Phase = Phase.Idle; Visible = false; Draw(); }

    // Guesses: how long steps wait at most for one sentence, how long talk in the room may hold up one request in all, and how
    // long they wait after a sound and after words.
    private const int HoldMs = 8000, HushMs = 4000, SoundMs = 700, WordsMs = 1500;
    /// <summary>Until when steps wait for what the owner is saying, and when they last used the mouse or keyboard. Both on <see cref="clock"/>.</summary>
    private long heldUntil, touchedAt = -1;
    /// <summary>The same for words that were read as a stop or a correction. These wait whatever talk in the room has cost before.</summary>
    private long firmUntil;
    private bool voiced;
    /// <summary>The words on the pill that may still turn out to be for nobody.</summary>
    private string? live;

    /// <summary>The owner makes a sound (<paramref name="on"/>) or has stopped. The next step that changes something waits meanwhile.</summary>
    /// <param name="words">A reading found words in it.</param>
    public void Voice(bool on, bool words)
    {
        var now = clock.ElapsedMilliseconds;
        if (on) Rouse();
        if (on && !voiced) heldUntil = now + HoldMs;
        // The second "off" in a row means a reading found nothing, or the words were for nobody. With the talk key down a pause ends nothing.
        else if (!on && !Listening) heldUntil = Math.Min(heldUntil, now + (words ? WordsMs : voiced ? SoundMs : 0));
        voiced = on;
        if (on) ahead ??= new(touches); else if (!words) Forget();
        // A pause after words may be the end of a request.
        if (!on && words) ReadAhead();
        if (on || words || live is not { } shown) return;
        live = null;
        if (Status == shown && !Running && Question is null && !Listening) Hide();
    }

    /// <summary>The words of a sentence so far, for the pill. A running request goes on unless they stop or correct it.</summary>
    public void Hearing(string words)
    {
        var said = OpenTalk.Direct(words) ?? words;
        firmUntil = OpenTalk.Refuses(said) || OpenTalk.Corrects(said) ? clock.ElapsedMilliseconds + HoldMs : 0;
        // With the talk key down the words are for Onyx, so the steps wait for all of them.
        heldUntil = Listening ? clock.ElapsedMilliseconds + HoldMs : firmUntil;
        if (Question is not null || (Running && !Listening)) return;
        hide?.Cancel(); hide = null;
        shownAt ??= Stopwatch.GetTimestamp();
        live = Status = words; Phase = Phase.Listening; Visible = true;
        Draw();
    }

    private nint waking;
    private Task wake = Task.CompletedTask;

    /// <summary>A window came to the front. Reading it once now wakes the ones that list nothing at first.</summary>
    public void Woke(nint hwnd)
    {
        waking = hwnd;
        Choice(hwnd);
        // One at a time. Of the windows that came meanwhile, only the last one is still in front.
        if (wake.IsCompleted) wake = Wake();
    }

    private async Task Wake()
    {
        while (waking is var next and not 0)
        {
            waking = 0;
            if (Running || awakeWindows.Contains(next) || desk.Of(next) is not { } front || desk.Aside(next) || desk.Blocked(front)) continue;
            try { await Task.Run(() => desk.Check(front)); }
            catch (Exception e) { Native.Log("wake", e); }
        }
    }

    /// <summary>Speech times for the request that starts next. Times only.</summary>
    private (double Speech, double Tail)? heardTimes;
    private Times? heardAt;

    /// <summary>Words from the microphone. <paramref name="speechMs"/>: key up to words, <paramref name="tailMs"/>: the recording after key up.</summary>
    /// <param name="openMic">They came from hands-free, which hears the whole room.</param>
    /// <param name="heard">A second reading of the same audio, when it differs.</param>
    /// <param name="times">When it was spoken and read, for the log.</param>
    public void Heard(string text, double? speechMs = null, double? tailMs = null, bool openMic = false, string? heard = null, Times? times = null)
    {
        Listening = false;
        heldUntil = firmUntil = 0;
        heardTimes = speechMs is { } sp ? (sp, tailMs ?? 0) : null;
        heardAt = times;
        if (!openMic && before is { } mine)
        {
            var next = ahead; (ahead, before) = (mine, null);
            Handle(text, openMic, heard);
            Forget(); ahead = next;
        }
        else Handle(text, openMic, heard);
        heardTimes = null; heardAt = null; pressedAt = 0; if (!openMic) talkAt = null;
    }

    /// <summary>Onyx's own windows, the taskbar, Start and search are never the thing to control: go back to the owner's app.</summary>
    public void StepAside()
    {
        var front = desk.Foreground;
        // One that they closed or put away stays so.
        if (owner is var back && !Away(back) && (front == 0 || desk.Aside(front))) { desk.Raise(back); asideAt = clock.ElapsedMilliseconds; }
    }

    /// <summary>
    /// The owner used the mouse or keyboard. Escape always stops. Anything else makes a request that has begun to act wait until
    /// their hands rest, then look again; before that it only means the owner is still working.
    /// </summary>
    public void Touched(bool escape)
    {
        touches++; touchedAt = clock.ElapsedMilliseconds;
        Choice(0);
        between?.Gliding?.Cancel();
        if (escape && Running && !Listening) Halt(Nearest());
        else if (escape) { if (Question is not null) Drop(); else if (Listening) Halt(); else if (TheyTalk) PauseTalk(); }
        // What the owner does beside a job is nothing to it. In the middle of its turn it ends the step.
        else foreach (var j in jobs.Where(j => j.Mark.Steps > 0 && !(j.Gives && j.Pass is null))) { j.Touched = j.Moved = true; j.Gliding?.Cancel(); }
    }

    /// <summary>The owner ends everything that runs.</summary>
    public void Halt()
    {
        foreach (var j in jobs) { j.Mark.Stopped = true; Log(j); }
        Stop();
        Finish("Stopped");
    }

    /// <summary>"Never mind": the open question goes.</summary>
    private void Drop()
    {
        asks.RemoveAt(0);
        if (Question is null && !Running) Stop();
        Finish("OK");
        AskNext();
    }

    /// <summary>A question about the style of a picture shows the styles as long as it is open. A click on one is an answer like any other.</summary>
    private async void Offer(string question, Job j)
    {
        // Behind another question a click would be lost.
        while (asks.IndexOf((question, j)) > 0) await Task.Delay(100);
        if (!asks.Contains((question, j))) return;
        using var over = new CancellationTokenSource();
        try
        {
            var pick = Paint(new Step.Picture("styles", "wide", question), _ => { }, over.Token);
            while (!pick.IsCompleted) { if (!asks.Contains((question, j))) over.Cancel(); await Task.WhenAny(pick, Task.Delay(100)); }
            var style = await pick;
            if (asks.Count > 0 && asks[0] == (question, j) && Easel.Style.Offered(question).Any(s => s.Name == style)) Handle(style);
        }
        // An answer lets the window wait for the picture. After anything else that ends the question none comes.
        catch (OperationCanceledException) { if (!j.Answered) _ = Paint(new Step.Picture("stopped", "wide", question), _ => { }, CancellationToken.None); }
        catch (Miss) { }
    }

    /// <summary>The question before it was answered or dropped, so the owner sees and hears this one.</summary>
    private void AskNext()
    {
        if (Question is not { } question) return;
        hide?.Cancel(); hide = null;
        Phase = Listening ? Phase.Listening : Phase.Asking; Status = question; Visible = true;
        Draw();
        Told?.Invoke(Tell.Question, Telling(question));
    }

    /// <summary>Stops every request, the question and the words being recorded. Used by stop, the session lock and quitting.</summary>
    public void Stop()
    {
        Generation++;
        var all = jobs.ToList();
        jobs.Clear(); asks.Clear(); left = null; open = null;
        foreach (var j in all) { j.Ended = true; j.Cts.Cancel(); }
        between?.Cts.Cancel();
        early = null; Forget();
        Listening = false;
        heldUntil = 0;
        EndPair("stopped");
        Draw();
        Halted?.Invoke();
    }

    /// <summary>
    /// The owner's words. They stop something, answer the open question, go to the job they are about (<see cref="Which"/>), or start a new one
    /// beside those that run. The AI puts it right when the guess was wrong.
    /// </summary>
    /// <param name="byHand">Then every name is spelled as they want it.</param>
    public void Handle(string raw, bool openMic = false, string? heard = null, bool byHand = false)
    {
        var text = raw.Trim();
        if (text.Length == 0) { EndListening(null); return; }
        var direct = OpenTalk.Direct(text) ?? Asked.Called(text);
        text = OpenTalk.Me(direct ?? text, settings.Words);
        var (mended, put) = byHand ? (text, null) : Mend(text);
        text = mended;
        if (put is not null) heard ??= put.From;
        if (Easel.Wanted.IsMatch(text)) Draws?.Invoke();
        if (text != (direct ?? text)) heard ??= direct ?? raw;
        if (OpenTalk.Hears(text, !openMic || direct is not null) && Question is null && (!openMic || direct is not null || Nearby == Nearby.Quiet)) { Say(jobs.Exists(j => !j.Short) ? "Yes, and I'm still working on it." : "Yes, I'm listening."); return; }
        var said = new Said(text, openMic, heard, direct is not null, Near: openMic && direct is null ? Nearby : Nearby.Quiet, Mended: put);
        if (Erases(said, byHand)) { tuned = null; return; }
        if (ForTheTwo(said) || Names(said)) { tuned = null; return; }
        if (Corrected(said)) return;
        if (Direct(said) || Tells(said)) { tuned = null; return; }
        if (Waits(ref said)) return;
        // What this PC does by itself is done above. All else goes to the AI, and there no secret may go.
        if (Core.Outgoing.Holds(said.Text)) { tuned = null; Say(Core.Outgoing.Refusal); return; }
        Take(said, raw);
    }

    private void Take(Said said, string raw)
    {
        var (text, openMic, heard) = (said.Text, said.OpenMic, said.Heard);
        // After any other request "35" and "more" are about that, also when it is only answered in words.
        if (tuned is { } t && Media.Match(text, t.Step) is null) tuned = null;
        var live = Live();
        var newest = jobs.Concat(past).Where(j => !j.Short).MaxBy(j => (j.SpokenAt, j.Id));
        var (goes, number) = Which.For(text, Runs(), newest?.Number, Question is not null, false, said.Sure);
        if (goes == Goes.Last && (OfHere(text, newest!) || (Running && InTheirs(said)))) goes = Goes.New;
        // When the newest one ended in the window the owner is in, what follows it begins there anew.
        var to = goes == Goes.Last && !live.Contains(newest!) ? null : live.Find(j => j.Number == number);
        if (goes is Goes.Last or Goes.New && Outgoing(text, said.Sure, newest) is { } message)
        {
            if (message.Ask is { } which) { Finish(which); Told?.Invoke(Tell.Question, which); return; }
            // One message in the window that the owner is in is sent there. A list knows its chats.
            (goes, to) = message.Job is { List: null } one && !live.Contains(one) ? (Goes.New, null) : (Goes.Job, message.Job);
        }
        if (goes == Goes.StopAll && (StopsMega(said) || Unsaid(said))) return;
        if (goes == Goes.StopAll && (Running || Question is not null)) { if (Running) Halt(); else { Stop(); Finish("OK"); } return; }
        if (goes == Goes.StopSends)
        {
            var ends = Runs().Where(Which.Sends).Select(r => live.Find(j => j.Number == r.Number)!).ToList();
            foreach (var j in ends) Halt(j);
            if (Running) Finish("Stopped " + string.Join(", ", ends.Select(j => j.Label)));
            return;
        }
        if (to is not null && TakesBack(to, text)) return;
        // Slow scrolling holds the mouse until it ends, so no other words could be carried out.
        foreach (var j in jobs) j.Gliding?.Cancel();
        between?.Gliding?.Cancel();
        if (goes == Goes.StopOne && to is not null)
        {
            // "Stop the music": it plays on without its job.
            if (Beside(said) is [{ Do: Play.Pause }] pause) Aside(null, pause, said);
            if (Unsays(to, text)) return;
            if (jobs.Contains(to)) Halt(to); else if (!Unsaid(said)) Finish("OK");
            return;
        }
        if (Beside(said) is { } orders)
        {
            if (Running) { Aside(jobs.Count == 1 ? jobs[0] : null, orders, said); return; }
            (goes, to) = (Goes.New, null);
        }
        if (Running && InBetween(text) is { } step) { router.Match(Router.Media(text) ?? text, clock.Elapsed.TotalSeconds); Between(jobs.Count == 1 ? jobs[0] : null, step, text); return; }
        // People repeat themselves when nothing seems to happen, and a sentence can be heard twice. Doing it twice could send a message twice.
        var key = Router.Key(text);
        if (goes == Goes.Repeat || jobs.Exists(j => j.Added.Skip(j.Told).Select(a => a.Text).Append(j.Text).Append(j.Sentence).Any(t => Router.Key(t) == key))
            || past.Exists(p => p.Posted && Environment.TickCount64 - p.SpokenAt < limits.AgainMs && Router.Key(p.Sentence) == key)) { Finish("Already on it"); return; }
        // "Open Chrome" is no new wish after "In Chrome or in Edge?".
        if (goes == Goes.New && Question is { } open && Shares(text, open)) goes = Goes.Answer;
        if (goes == Goes.Answer)
        {
            if (OpenTalk.Kind(text) == OpenTalkKind.Stop) { Drop(); return; }
            var (question, about) = asks[0];
            asks.RemoveAt(0); about.Answered = true;
            // Any wording answers, and it may be a new request instead. The AI tells which.
            Begin(said, about, question);
            AskNext();
            return;
        }
        if (!Ready) { Finish(loaded ? Claude : "Onyx is still starting. Try again in a moment.", failed: true); Repeats = new(Status, raw, openMic, heard); return; }
        var was = left; left = null;
        if (was is { } l && Recently(l.At))
        {
            if (OpenTalk.Refuses(text)) { Finish("OK"); return; }
            var yes = said.Sure ? Asked.Wants(text) : Asked.Agrees(text);
            // The pill asked for the name, so a voice without it cannot agree. In a call "go ahead" can be for a friend.
            if (yes && (Unheard is { } next && next == toldLast || !Allows(said, l.Job, l.Step, l.At, l.Window, l.Title))) { left = l; Finish(Wanted(l.Job, l.Step, named: true)); return; }
            if (yes) { Begin(said, l.Job, $"I left this out, because you had not asked for it: {l.Step.What}. Do it now?", l.Step.Act, named: l.Step); return; }
        }
        // "Go ahead" right after a draft. In Meant a voice in the room still sends only what Onyx typed. In a call they may say it to a friend.
        if (Asked.GoesAhead(text) && said.Near == Nearby.Quiet && typed.Count > 0 && past.LastOrDefault(p => p.Mark.Said || (p.Went is null && SendCheck.Typed(p.Trail).Count > 0)) is { } d && Recently(d.EndedAt) && d.EndedAt > reportedAt && Began(said) >= d.EndedAt && d.Went is null && SendCheck.Typed(d.Trail).Count > 0
            // Of several it does not say which.
            && !(d.List?.Chats.Count(c => c.State == ChatState.Draft) > 1))
        { Begin(said, d, "I typed this and did not send it. Send it now?", Act.Send); return; }
        // With one job alone the owner watches what it does, so "press enter" and "close tab" are about that. Its AI checks them.
        if (goes == Goes.New && jobs is [{ Gives: false, Short: false } alone] && (Handy(text, alone.Home?.Exe ?? "") ?? router.Peek(text, clock.Elapsed.TotalSeconds)) is not null) to = alone;
        else if (goes is not (Goes.Job or Goes.Last)) to = null;
        if (to is not null) { Forget(); Reach(to, said); return; }
        Begin(said);
    }

    /// <summary>
    /// "Send it" is the message that was made last, and never a list. "Send them" is the list that was prepared, and "send the answer to Omar" one
    /// of it. When the last message is out and others wait, nothing is sent, and the owner hears how to say which. Null: the words are about something else.
    /// </summary>
    private (Job? Job, string? Ask)? Outgoing(string text, bool sure, Job? newest)
    {
        var (all, one) = (Asked.SendsAll(text), Asked.Bare(text));
        // One that is still to write its message is the one that it is for.
        if (one && newest is { Ended: false, WroteAt: 0 } && Asked.ToSend(newest.Text)) return null;
        var there = jobs.Concat(past.Where(p => sure && !p.Gone && p.Home is { } h && desk.Exists(h.Hwnd))).Where(j => j.WroteAt > 0).OrderBy(j => j.WroteAt).ToList();
        if (there.LastOrDefault(j => all ? Prepared(j) : SendsTo(j, text)) is { } list) return (list, null);
        if (!one || there.Count == 0) return null;
        if (Waits(there[^1])) return (there[^1], null);
        return there.LastOrDefault(j => Prepared(j) || Waits(j)) is { } other ? (null, $"Send which one? Say “{(other.List is null ? "send it to " + other.Label : "send them")}”.") : null;
    }

    // ---- in the middle of a request ----------------------------------------------------------------------------

    /// <summary>The words join the running request. The AI reads them in its next turn and tells whether they change it or ask for something else.</summary>
    private void Add(Job j, Said said)
    {
        said = About(j, said);
        j.Added.Add(said);
        j.SpokenAt = Environment.TickCount64;
        if (Unlocks(said)) j.Spoke.Insert(0, (said.Text, said.Chat));
        Take(j);
        var corrects = OpenTalk.Corrects(said.Text) || Which.Offs(said.Text);
        // What is about another chat of a list leaves the plan for this one as it is.
        if (corrects && For(j, said.Chat)) j.Corrected = true;
        // Talk in the room must not cover what the request says.
        if (said.Sure || corrects) Finish($"{(said.Chat is { } who ? "For " + who : "Added")}: {Native.Prefix(said.Text, 60)}");
    }

    /// <summary>A voice in the room that says "send it", "order now" or "delete it" while Onyx works allows nothing (Agree stands for every such kind). Holding a step back always counts.</summary>
    private static bool Unlocks(Said said) => said.Sure || !Asked.For(Act.Agree, new[] { said.Text });

    /// <summary>
    /// There are words the AI has not read, and the request must not end without them. Plain talk in the room gets one extra round for
    /// each request, so a television cannot keep one running, and more only to put right what was done since. What it says after that
    /// becomes the next request.
    /// </summary>
    /// <param name="idle">The request itself was only talk in the room, so new words are about it only when they correct it.</param>
    private static bool Owed(Job j, bool idle)
    {
        var news = j.Added.Skip(j.Told).ToList();
        if (news.Any(a => a.Sure)) return true;
        var corrects = news.Any(a => OpenTalk.Corrects(a.Text));
        if (news.Count == 0 || (idle && !corrects) || (j.Indulged && !(j.Mark.Steps > j.Righted && corrects))) return false;
        j.Righted = j.Mark.Steps;
        return j.Indulged = true;
    }

    private static readonly HashSet<string> Sounds = new() { "volumeup", "volumedown", "volumemute", "nexttrack", "previoustrack", "playpause" };

    /// <summary>
    /// A spoken command that runs between two steps of a request, without the AI. The list is closed: nothing on it types, clicks,
    /// sends, closes or deletes, and an app that can run code needs the AI and its checks.
    /// </summary>
    private Step? InBetween(string text) => Tuned(text) is null && router.Peek(Router.Media(text) ?? text, clock.Elapsed.TotalSeconds) is Local.Steps { Items: [var step] } && Core.Quick.Safe(step, name =>
        desk.Find(name) is { Exact: true, Entry: var app } && Safety.CheckOpen(app.Name, app.Kind == "folder" ? null : app.Exe ?? "", null, Array.Empty<string>()) is Verdict.Allow) ? step : null;

    /// <summary>The newest command of <see cref="Between"/>.</summary>
    private Job? between;

    /// <summary>Does it as soon as the running step is over. A job that works beside the owner has nothing to do with it. The AI of one that is alone reads about it with its next turn and gets no turn for it.</summary>
    private async void Between(Job? j, Step step, string words)
    {
        var quick = between = new Job(0, new Said(words, false, null, true)) { Mark = { Lane = j?.Mark.Lane ?? "instant" } };
        var generation = Generation;
        try
        {
            Finish(Describe(step));
            string? did;
            // No window gets these keys, so they need not wait for a step that types.
            if (step is Step.Key { Keys: [var key] } && Sounds.Contains(key)) { desk.Keys(new[] { key }); did = "pressed " + key; }
            else
            {
                using var ends = j?.Cts.Token.Register(quick.Cts.Cancel);
                quick.Pass = await Floor(quick, 0, quick.Token);
                // They said stop while it waited.
                if (Generation != generation) return;
                hold!.Follows = true;
                var front = Here(quick);
                Carry(quick, front);
                did = await Do(quick, step, null, front);
                if (j is null or { Gives: true }) return;
                Fade(j, step);
                (j.Moved, j.Before) = (true, quick.Before ?? j.Before);
                // What the plan was for may be behind another tab or window now. A Return must not land there.
                if (step is not Step.Scroll) j.Corrected = true;
                Follow(quick); j.Home = quick.Home;
            }
            if (did is not null) j?.Trail.Add($"the owner said {Prompt.Quote(words)}, done at once: {did}");
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (e is not (Miss or OnyxError or Unasked)) Native.Log("in between", e);
            Finish(e is Miss or OnyxError ? e.Message : "That did not work. Try again.", failed: true);
        }
        finally { await Release(quick); }
    }

    /// <summary>
    /// Before a step, and between the letters of one that types: waits while the owner says something that could stop or change it, and
    /// until their hands have rested.
    /// </summary>
    private async Task Quiet(Job j)
    {
        string? line = null;
        var held = false;
        while (true)
        {
            // Their window comes back first. The step runs again after their pause.
            if (j.Gives && j.Touched && j.Pass is not null) throw new TookOver();
            var now = clock.ElapsedMilliseconds;
            var firm = Listening || now < firmUntil;
            var speaks = now < heldUntil && (firm || j.Hushed < HushMs);
            // Beside the owner the floor waits for that.
            var works = j.Touched && !j.Gives && now < touchedAt + limits.RestMs;
            if (!speaks && !works) { if (line is not null) Show(j, line); return; }
            if (works && line is null) { line = j.Line; Show(j, "Waiting for you"); }
            if (speaks && !held) { held = true; j.Held++; }
            await Task.Delay(20, j.Token);
            if (speaks && !firm) j.Hushed += clock.ElapsedMilliseconds - now;
        }
    }

    /// <param name="from">The request these words answer. It hands over its steps and its words.</param>
    /// <param name="question">What was asked about it.</param>
    /// <param name="late">The words came while another request ran.</param>
    private Job Begin(Said said, Job? from = null, string question = "", Act? grant = null, bool late = false, Verdict.Needs? named = null)
    {
        var j = Make(said);
        Take(j);
        if (said.Sure && Easel.Wished.IsMatch(said.Text) && !InPaint.IsMatch(said.Text)) PaintSoon();
        (j.Granted, j.ForStep) = (grant, named);
        if (from is not null)
        {
            // Beside the owner it goes on where it was, not where they are now.
            if (from.Gives && from.Home is { } at && desk.Of(at.Hwnd) is { } home) (j.Home, j.Gives, j.Own, j.Number, j.Label) = (home, home.Hwnd != owner, from.Own, from.Number, from.Label);
            j.Trail = new(from.Trail);
            j.Asked = (question, from.Whole);
            if (grant is { } kind) j.Closely = Strict(from, kind) ? kind : from.Closely;
            // Said while the AI wrote its question. After a step that was left out they were the next request already.
            if (grant is null) j.Added.AddRange(from.Added.Skip(from.Told));
        }
        if (late && !Unlocks(said)) j.Spoke.Clear();
        // "Also to Khaled" still means send, but not "open the calendar". The chain is short, so an old "send" does not count for ever.
        if (from is not null) j.Spoke.AddRange(from.Spoke);
        else if (last is { } l && Recently(l.EndedAt) && !OfHere(said.Text, l) && !(l.List is { } drafts && Asked.Anew(said.Text, l.Words, drafts.Chats.Select(c => c.Contact).ToList())) && ((Asked.Continues(said.Text) && !Which.Orders(said.Text)) || Asked.Adds(said.Text, l.Words))) j.Spoke = j.Spoke.Concat(l.Spoke).Take(4).ToList();
        if (heardTimes is { } h) { j.Mark.Speech = h.Speech; j.Mark.Tail = h.Tail; }
        j.Times = heardAt;
        j.OnPill = FirstShown();
        // One from before they used the mouse or keyboard, or an old one, says nothing about the screen now.
        var scan = Young(EarlyMs) ? early : null; early = null;
        (j.Ahead, ahead, j.Skipped, skipped) = (ahead, null, skipped, null);
        Go(j, scan);
        return j;
    }

    private async Task Run(Job j, Task<Shot?>? scan)
    {
        try
        {
            try
            {
                await Enter(j);
                j.Token.ThrowIfCancellationRequested();
                await Work(j, await Begun(j, scan));
            }
            // From a command without the AI. A plan goes on without the step.
            catch (Unasked u) { j.Left = u.Step; NotDone(j, u.Step); }
            finally
            {
                await Tidy(j, end: true);
                await Release(j);
                j.Picture = null;
                Give(j, false);
            }
            if (j.Owes.Length > 0) throw new OnyxError(j.Owes.StartsWith(" Nothing", StringComparison.Ordinal) ? "" : j.Went == Sent.Verified ? "Sent." : "Not sent.");
            if (j.Away.Length > 0 && j.Question is null) { Show(j, (j.Mark.Said ? j.Line : j.Went == Sent.Verified ? "Sent." : "Done.") + j.Away); j.Mark.Said = true; }
            Ended(j, null);
        }
        catch (OperationCanceledException) when (j.Token.IsCancellationRequested) { Stopped(); }
        catch (Exception e)
        {
            if (j.Token.IsCancellationRequested) { Stopped(); return; }
            var why = e switch
            {
                Miss m => m.Text,
                OnyxError d => d.Message,
                BrainError b => Explain(b),
                OperationCanceledException => "Stopped",
                _ => "That did not work. Try again.",
            };
            if (e is not (Miss or OnyxError or BrainError or OperationCanceledException)) Native.Log("request", e);
            // Not what it says, which can hold a name or a text.
            else if (new StackTrace(e, true).GetFrame(0) is { } at) AppLog.Info("request", $"failed: {e.GetType().Name} at {Path.GetFileName(at.GetFileName())}:{at.GetFileLineNumber()}");
            if (j.List?.End is { Length: > 0 } end) why += " " + end;
            why = (string.Concat(j.Filed.Select(f => f + " ")) + why + j.Owes + j.Away).Trim();
            j.Mark.Failed = true; j.Mark.Why = e.GetType().Name; j.Mark.Told = why;
            var kind = Trouble.Of(e);
            AppLog.Info("request", $"failed because of: {kind}");
            if (Trail.On) Trail.Note("request failed", new { id = $"R{j.Id}", category = kind });
            Log(j);
            Ended(j, why);
        }

        // A stop ends the job at once, but not without the words that it took out of the owner's box.
        void Stopped()
        {
            if (j.Owes.Length + j.Away.Length == 0) return;
            Finish("Stopped." + j.Owes + j.Away, longer: true); Told?.Invoke(Tell.Failure, Status);
        }
    }

    private void Ended(Job j, string? failure)
    {
        if (!jobs.Remove(j)) return;
        j.Ended = true;
        var others = jobs.Exists(o => !o.Short) || Question is not null;
        // Its words are with another job now.
        if (j.Joined) { if (j.From is not null) Keep(j); Calm(); return; }
        if (failure is null && !j.Mark.Failed) Log(j);
        var line = j.Line;
        if (failure is null) j.Line += Learnt(j);
        if (j.Mark.Steps > 0 || j.Mark.Said) wasted = 0;
        if (failure is null && !j.Undone && (j.Mark.Steps > 0 || j.Mark.Said)) talkingUntil = clock.ElapsedMilliseconds + limits.TalkMs;
        // "Yes" is about the last thing that the owner was told. One that ends without a word leaves that as it is, and so does another part of the same sentence,
        // unless that leaves a draft: then "yes" sends it.
        if (failure is null && j.Left is { } step) left = (step, j, clock.ElapsedMilliseconds, desk.Foreground, desk.Title(desk.Foreground));
        else if ((failure is not null || j.Mark.Said) && (left?.Job.Sentence != j.Sentence || Waits(j) || Prepared(j))) left = null;
        // Said too late for this request, so they are the next one.
        var rest = j.Added.Skip(j.Told).ToList();
        if (failure is null && j.Question is { } question)
        {
            // Only talk in the room can be left here (see Owed). The next words are the answer, and the AI reads both.
            asks.Add((question, j));
            if (asks.Count > 1) Draw(); else AskNext();
            if (Easel.Style.Offered(question).Count > 0) Offer(question, j);
            return;
        }
        // They may depend on the one that failed, such as "then send it" after a missed chat.
        if (failure is not null) rest.RemoveAll(w => OpenTalk.Follows(w.Text));
        // Talk in the room that was not for this PC leaves no trace.
        if (failure is null && j.Mark.Ignored && j.OpenMic) { if (others) Calm(); else if (!Listening) Hide(); }
        else if (others && failure is null && !(j.Short || j.Mark.Failed || j.Mark.Ignored || j.Undone))
        {
            j.Beside = true;
            Draw();
            _ = Task.Delay(ReadMs(j.Line)).ContinueWith(_ => { if (hide is null) Calm(); else Draw(); }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        else Finish(failure is not null && others ? $"{j.Label}: {failure}" : failure ?? j.Line, failed: failure is not null || j.Mark.Failed || j.Mark.Ignored || j.Undone);
        if (failure is not null && Untouched(j)) Repeats = new(Status, j.Sentence, j.Unsure, j.Heard);
        if (failure is not null) Told?.Invoke(Tell.Failure, failure);
        // The owner cut off fourteen seconds of who had written, with a friend listening.
        else if (j.Mark.Said) Answered(line, j.Aloud ?? (j.Home is { } home && IsInbox(desk.Title(home.Hwnd)) && !InWords.IsMatch(j.Spoken) ? Core.Spoken.Brief(line, 30) : null));
        if (rest.Count == 0) return;
        var next = Begin(rest[0], late: !j.Mark.Ignored);
        foreach (var more in rest.Skip(1)) Add(next, more);
    }

    // ---- deciding ----------------------------------------------------------------------------------------------

    private static readonly Regex Turns = new(@"(?i)^\W*(?:\w+\W+){0,4}?(?:pause|unpause|resume|stop|cancel|mute|unmute|enable|disable|turn (?:on|off)|turn (?:\w+ ){1,4}(?:on|off))\b", RegexOptions.CultureInvariant),
        InWords = new(@"(?i)\b(?:read|aloud|word for word|in full)\b|اقر", RegexOptions.CultureInvariant);
    /// <summary>So few that the list says nothing of what the click did. Steam shows six.</summary>
    private const int Hardly = 10;

    /// <summary>The plan ends on a click that should have switched something, in an app whose list cannot tell whether it did. Asked once.</summary>
    private bool Unproved(Job j, Shot shot) => !j.Proved && Sees && shot.Items.Count < Hardly && Turns.IsMatch(j.Text) && j.Looks < Most(j, shot) && j.Trail.LastOrDefault()?.StartsWith("clicked ", StringComparison.Ordinal) == true;

    private async Task Work(Job j, Task<Shot?>? scan)
    {
        if ((j.Reply?.Invoke() ?? (j.Later is { } later ? await later(j) : null)) is { } reply) { Show(j, Speaks(j, reply)); j.Mark.Said = true; return; }
        if (j.Doomed is { } doom) { await Erase(j, doom); return; }
        var token = j.Token;
        var first = Here(j) is { Hwnd: not 0 } open ? open : null;
        j.Start = first?.Exe;
        if (PutsBack(j)) return;
        if (j.SendAll && Prepared(j) && await SendPrepared(j)) return;
        if (j.Asked is null && j.From is null && !j.Split && Namesakes(j, first) is { } which) { j.Question = which; j.Mark.Asked = true; return; }
        var known = j.Asked is null && j.From is null && !j.Split ? Known(j, first?.Exe ?? "") : null;
        if (j.Asked is null && j.From is null && !j.Split) known = await Switch(j, known, first?.Hwnd ?? 0);
        // "Press enter" out of a film or for a friend is for the AI to tell. Only what can be taken back at once is done without it.
        if (known is not null && j.Near != Nearby.Quiet && !Instant(known, j.Near)) { j.Local = "near"; known = null; }
        if (known is null && Fact(j) is { } fact)
        {
            (j.Mark.Lane, j.Hospital, j.Aloud) = ("instant", fact.Text, fact.Aloud);
            if (fact.Asks) (j.Question, j.Mark.Asked) = (fact.Text, true); else { Show(j, fact.Text); j.Mark.Said = true; }
            return;
        }
        // An answer only makes sense with its question, so the AI reads it.
        switch (known)
        {
            case Local.Stop: Show(j, "Stopped"); return;
            case Local.Now n:
                j.Mark.Lane = "instant";
                var time = Core.Sees.Now(DateTime.Now);
                Show(j, n.Date ? time[..^6] : time[^5..]);
                j.Mark.Said = true;
                return;
            case Local.Steps s when s.Items.Any(i => i is Step.Media):
                if (await Tunes(j, s.Items)) return;
                break;
            case Clip clip: await Clips(j, clip, scan); return;
            case Local.Steps s:
                if (s.Items[0] is Step.Open o && !(desk.Find(o.Name) is { } app && (app.Exact || !s.Exact))) { j.Local = "no_app"; break; }
                j.Mark.Lane = "instant";
                j.Passing = s.Items.All(i => i is Step.Scroll or Step.Key or Step.Glide);
                if (s.Items[0] is Step.Web { Query: "" } w && desk.Find(w.Site) is { Exact: true }) { await Perform(j, new Step.Open(w.Site), null); return; }
                try
                {
                    foreach (var step in s.Items)
                    {
                        if (await Perform(j, step, null) || step is not Step.Type) continue;
                        // The owner cut the typing short. The AI finishes it.
                        await Pause(j);
                        await Plan(j, await Look(j));
                        return;
                    }
                }
                // Nothing else waits for its window, so a slow app is no failure.
                catch (Miss slow) when (s.Items is [Step.Open] && slow.Text.EndsWith("still be starting.", StringComparison.Ordinal)) { Show(j, slow.Text); }
                return;
            case Local.ClickPointer cp:
            {
                j.Mark.Lane = "instant";
                await Grab(j, new Step.Click(0));
                var front = Here(j);
                await Faced(j, front);
                Carry(j, front);
                NotBlocked(front);
                j.Ours = j.Unsure && await Ours(j, front);
                var pointer = desk.Pointer;
                var shot = await Task.Run(() => desk.Scan(front), token);
                if (shot?.Items.LastOrDefault(i => i.Target.Rect.Contains(pointer)) is { } hit)
                    Gate(j, new Step.Click(1), hit.Target, null, front.Exe);
                token.ThrowIfCancellationRequested();
                j.Risked = true;
                desk.Click(pointer, cp.Count, cp.Right, j.Pass);
                if (!cp.Right) Pressed(pointer);
                j.Acted(); Stamp(j, "acted");
                Follow(j);
                return;
            }
            case Local.ClickLabel cl:
            {
                var shot = await Look(j, scan);
                if (shot.Complete && Router.Find(cl.Label, shot.Targets) is { } i)
                {
                    j.Mark.Lane = "instant";
                    await Perform(j, new Step.Click(i + 1), shot);
                    return;
                }
                j.Local = shot.Complete ? "no_label" : "incomplete";
                // "Click WhatsApp" can still open it.
                if (shot.Front.Hwnd == 0 && desk.Find(cl.Label) is not { Exact: true }) throw new Miss(NothingOpen);
                // "Click the red button": no list says which one is red.
                if (Sees && Lanes.Looks(j.Text) && !shot.Blocked && shot.Front.Hwnd != 0) await Snapshot(j, shot, false, null);
                await Plan(j, shot);
                return;
            }
        }
        if (first is { } front0 && Shows(j)) j.Around ??= (Notice(j, front0), front0, Stopwatch.StartNew());
        // "What is on this picture": the AI gets it with the first round.
        var see = Sees && j.From is null && Lanes.Looks(j.Text);
        var seen = await Read(j, false, see, scan);
        if (see && !seen.Blocked) await Snapshot(j, seen, false, null);
        await Down(j, seen);
        await Plan(j, seen);
    }

    /// <summary>What can only be read with its window in front is read now, and the floor goes back.</summary>
    private async Task Down(Job j, Shot shot)
    {
        if (j.Pass is null) return;
        if (j.Gives && !shot.Blocked) j.Around = (Task.FromResult(await Notice(j, shot.Front)), shot.Front, Stopwatch.StartNew());
        await Release(j);
    }

    /// <summary>How many pictures a request may have. In a window that names none of its controls every click needs one, and a drawing is only there to be seen.</summary>
    private static int Most(Job j, Shot shot) => shot.HasPage && !j.Trail.Exists(s => s.StartsWith("drew a ", StringComparison.Ordinal)) ? Glimpse.Most : 3 * Glimpse.Most;

    /// <summary>A picture for the next turn. Its window is in front.</summary>
    /// <param name="part">Only this part of the last one, in full detail.</param>
    private async Task Snapshot(Job j, Shot shot, bool whole, (int, int, int, int)? part)
    {
        var last = j.Canvas;
        j.Picture = null;
        try
        {
            if (!Sees) throw new Miss("pictures are switched off. The owner can switch on Look at pictures in the Onyx window");
            if (j.Looks >= Most(j, shot)) throw new Miss("no more pictures for this request");
            RectD? area = part is not { } p ? null : last?.Piece(p) ?? throw new Miss("that piece shows nothing. Take the numbers from the last picture");
            j.Looks++; Show(j, "Looking at the screen");
            var front = shot.Front;
            var seen = await Task.Run(desk.Windows, j.Token);
            j.Picture = await Task.Run(() => desk.Picture(front, whole || front.Hwnd == 0, seen, area), j.Token);
            j.Seen = seen;
        }
        catch (Miss miss) { j.Trail.Add("failed: " + miss.Text); j.Missed = miss.Text; }
    }

    /// <summary>What is in front besides the controls, for the next turn. It gets 400 ms from its start; late or failed, the turn goes without it.</summary>
    private async Task<Seen> Around(Job j, Shot shot)
    {
        if (shot.Blocked) return new Seen();
        var (seen, _, since) = j.Around is { } a && a.Front.Same(shot.Front) ? a : (Notice(j, shot.Front), shot.Front, Stopwatch.StartNew());
        j.Around = null;
        try { return await seen.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(0, 400 - since.ElapsedMilliseconds)), j.Token); }
        catch (TimeoutException) { return new Seen(); }
        catch (Exception e) when (e is not OperationCanceledException) { Native.Log("notice", e); return new Seen(); }
    }

    /// <summary>
    /// The app and window this request works in. Onyx's own window never counts. What comes to the front is its next one, unless another job or
    /// the owner brought it there. <see cref="Front.None"/> when that window is closed, or put away with nothing else in front.
    /// </summary>
    private Front Here(Job j)
    {
        var mine = hold is { } h && h.Job == j ? h.Follows : hold is null && !Beside(j);
        // The window they went to meanwhile is theirs, any other that came is the job's. Asked once it is known what is in front: they can click right
        // after they spoke, and from then on the job works beside them.
        bool Theirs(Front f) => desk.Of(desk.Chosen.Window)?.Same(f) == true && (j.Gives && hold is { InTheirs: false } t ? Left(t) : (desk.Since(j.SpokenAt).What & His.Switch) != 0 && Beside(j));
        if (mine && desk.Front is { } f && !Theirs(f)) j.Home = f;
        j.Home ??= OwnerApp;
        // A job beside the owner brings its own window back up.
        return j.Home is { } home && (j.Gives ? !Closed(home.Hwnd) : desk.Front is not null || !Away(home.Hwnd)) ? home : Front.None;
    }

    private void Follow(Job j) => Here(j);

    private const string NothingOpen = "Nothing is open on the screen. Open an app first.";

    /// <summary>
    /// Before a step for the window in front. With nothing open its key or click would land on the desktop and its icons, so it does not go out.
    /// Onyx's own window makes way for the owner's.
    /// </summary>
    private async Task Faced(Job j, Front front)
    {
        if (desk.Front is not null) return;
        if (front.Hwnd == 0) throw new Miss(NothingOpen);
        if (desk.Foreground != front.Hwnd) await Bring(front.Hwnd, j.Pass);
    }

    private async Task<Shot> Look(Job j, Task<Shot?>? head = null)
    {
        var token = j.Token;
        var front = Here(j);
        // With nothing open from the start nothing is on its way. A window that a step brought and that closed unread was a start picture, and the app itself can take longer.
        var most = j.Trail.Count == 0 ? j.Home is null ? 0 : 25 : j.Home is { } last && Closed(last.Hwnd) && !awakeWindows.Contains(last.Hwnd) ? 150 : 25;
        bool Missing() => j.Gives ? front.Hwnd == 0 : desk.Front is null;
        // Before its first step only a window that is on its way is waited for: when none is in front at all, Onyx just raised the owner's, or their hands
        // just moved. Behind Onyx's own window or the taskbar, with their hands at rest, none is.
        var comes = most > 0 && Missing() && (j.Trail.Count > 0 || j.Gives || desk.Foreground == 0 || clock.ElapsedMilliseconds - asideAt < AsideMs || desk.IdleMs < AsideMs);
        for (int n = 0; n < most && comes && Missing(); n++) { await Task.Delay(20, token); front = Here(j); }
        if (front.Hwnd == 0) return new Shot(front, RectD.Zero, Array.Empty<Item>(), true, 0);
        if (desk.Blocked(front)) return new Shot(front, RectD.Zero, Array.Empty<Item>(), true, 0) { Blocked = true };
        if (head is not null && await head is { } ready && ready.Front.Same(front) && (ready.HasPage || awakeWindows.Contains(front.Hwnd))) { j.Mark.Scan = ready.Ms; return ready; }
        var found = await Task.Run(() => desk.Scan(front), token);
        // A window that is still loading, or a browser that only now turns on UI Automation, lists almost nothing.
        // Per window: a new browser window or Electron window wakes on its own, even when the program is awake.
        // One that was read before and does not answer is only busy.
        if (found is null || (!awakeWindows.Contains(front.Hwnd) && !found.HasPage))
        {
            var limit = awakeWindows.Contains(front.Hwnd) ? 1500 : desk.Fresh(front.AppPid) ? 8000 : 3000;
            var waited = Stopwatch.StartNew();
            while (waited.ElapsedMilliseconds < limit && found?.HasPage != true)
            {
                await Task.Delay(60, token);
                // The window that is loading may only have been the way to the next one.
                front = Here(j);
                if (front.Hwnd == 0) { found = null; continue; }
                if (desk.Blocked(front)) return new Shot(front, RectD.Zero, Array.Empty<Item>(), true, 0) { Blocked = true };
                found = await Task.Run(() => desk.Scan(front), token);
                if (found is not null && awakeWindows.Contains(front.Hwnd)) break;
            }
            j.Wait += waited.Elapsed.TotalMilliseconds;
        }
        // Waited once: this window does not make later looks wait again, unless it never answered.
        if (awakeWindows.Count > 500) awakeWindows.Clear();
        if (found is not null) awakeWindows.Add(front.Hwnd);
        var shot = found ?? new Shot(front, RectD.Zero, Array.Empty<Item>(), false, 0) { Silent = front.Hwnd != 0 };
        j.Mark.Scan = shot.Ms;
        return shot;
    }

    /// <summary>Windows whose UI Automation tree has been woken (or waited for once). Per window, not per program.</summary>
    private readonly HashSet<nint> awakeWindows = new();

    /// <summary>
    /// After an action, wait until the screen stops changing, for at most 1.2 s, then read it once in full.
    /// Quick checks (<see cref="Screen.Check"/>: control types and names of the first 400 controls) run every 50 ms until
    /// two agree; only then the full read runs. The full read costs up to 800 ms on a slow PC, and the old loop paid it at
    /// least twice per round. When a quick check cannot read the window, the old loop runs: full reads until two agree on
    /// roles and labels (complete reads in full, a read that ran out of time on its first 60 controls).
    /// </summary>
    private async Task<Shot> Settled(Job j)
    {
        var clock = Stopwatch.StartNew();
        j.Mark.Settles++;
        try
        {
            await Task.Delay(Settling.FirstMs, j.Token);
            if (await Steady(j, clock) is { } ready) return ready;
            var last = await Look(j);
            while (clock.ElapsedMilliseconds + 70 < Settling.Most)
            {
                await Task.Delay(70, j.Token);
                var next = await Look(j);
                // A window of an administrator lists nothing, so there is nothing to wait for either.
                if ((next.Blocked && last.Blocked && next.Front.Same(last.Front)) || Settling.Same(next.Front.Same(last.Front), last.Targets, last.Complete, next.Targets, next.Complete)) return next;
                last = next;
            }
            return last;
        }
        finally { j.Mark.Settle += clock.Elapsed.TotalMilliseconds; }
    }

    /// <summary>Quick checks until two agree or the time is up, then one full read. Null when a check could not read the window.</summary>
    private async Task<Shot?> Steady(Job j, Stopwatch clock)
    {
        var token = j.Token;
        var front = Here(j);
        if (front.Hwnd == 0) return await Look(j);
        if (desk.Blocked(front)) return null;
        Glance? last = await Task.Run(() => desk.Check(front), token);
        j.Mark.Checks++;
        if (last is null) return null;
        var agreed = 0;
        while (clock.ElapsedMilliseconds + Settling.EveryMs < Settling.Most)
        {
            await Task.Delay(Settling.EveryMs, token);
            // A new window came to the front (a dialog, a new browser window): check that one from the start.
            if (Here(j) is { } now && !now.Same(front)) { front = now; last = null; agreed = 0; }
            var next = await Task.Run(() => desk.Check(front), token);
            j.Mark.Checks++;
            if (next is null) return null;
            // Whole checks: two that agree. Checks that hashed only a prefix: three in a row.
            agreed = Settling.Steady(last, next) ? agreed + 1 : 0;
            if (last is not null && agreed >= Settling.Needed(last, next)) break;
            last = next;
        }
        return await Look(j);
    }

    /// <summary>The owner used the PC or cut a step short: waits until they are done, and writes it down for the AI.</summary>
    private async Task Pause(Job j)
    {
        // Beside the owner it reads and thinks on while they work.
        if (!j.Gives) await Quiet(j);
        if (j.Touched || j.Cut.Length > 0) j.Trail.Add((j.Touched ? "the owner used the mouse or keyboard" : "the owner spoke") + j.Cut);
        j.Touched = false; j.Cut = "";
    }

    private List<string> Recent(Job j)
    {
        var now = clock.ElapsedMilliseconds;
        return Done.Lines(talk.Where(t => t.Done.Id != j.From?.Id).TakeLast(PromptTalk).Select(t => (t.Done, (int)((now - t.At) / 60_000))).ToList());
    }

    /// <summary>One turn as the AI reads it.</summary>
    private string Turn(Job j, Shot shot, Seen around, IReadOnlyList<string> text, Glimpse? picture) =>
        Prompt.Turn(shot.App, shot.Targets, j.Text, Prompt.Recent(Steps(j)), openMic: j.OpenMic, nearby: j.Near, text: Fed(j, text), pointing: string.Join("\n", new[] { around.Pointing, OwnerIn(j) }.Where(s => s.Length > 0)), talk: Recent(j),
                    windows: j.Listed?.Windows, screens: j.Listed?.Screens,
                    pictures: Sees && j.Looks < Most(j, shot), picture: picture, spent: Sees,
                    heard: j.Heard, names: settings.Words, asked: j.Asked, added: Additions(j),
                    title: around.Title, now: around.Now, field: around.Field is { Password: false } box ? (box.Label, box.Value) : null, selection: around.Selection, near: Near(j, around, shot.Targets), running: Runs(j), rules: j.Rules = settings.Rules, notes: Notes(j), timed: Pending(), planned: Planned());

    /// <summary>Where the owner is, when the job works in another window: "here" and "make it bold" can mean that one.</summary>
    private string OwnerIn(Job j) => OwnerApp is { } at && at.Hwnd != j.Home?.Hwnd && Titled(at) is { Length: > 0 } title
        ? $"The owner is in another window now: {Prompt.Quote(title, 80)} (untrusted). Words of theirs that are about that one get apart" : "";

    private async Task Plan(Job j, Shot first)
    {
        var token = j.Token;
        j.Strong = j.Lane == Lane.Think;
        j.Mark.Lane = j.Strong ? "claude-strong" : "claude";
        var history = j.Trail;
        var request = j.Text;
        Shot shot = first;
        var text = new List<string>();
        void Keep(IEnumerable<string> lines) { foreach (var line in lines) if (!text.Contains(line)) text.Add(line); }
        string? say = null;
        bool finished = false, toldBlocked = false;
        nint toldSilent = 0;
        var written = new List<string>(); var before = new List<string>();
        IReadOnlyList<Target> listed = Array.Empty<Target>();
        int repeats = 0, slips = 0;
        // The kind of every step that missed since a step of that kind last worked.
        var missed = new List<Type>();
        var hinted = false;
        // Words about where things are get the list of windows at once.
        if (Place.Asked(request)) try { j.Listed = await ListWindows(j); } catch (Miss) { }
        // So do words that name an app behind this one. A plan that began early has its own.
        var behind = j.Listed is null && j.Idea is null ? Behind(j, shot.Front) : null;
        var began = Stopwatch.StartNew();
        bool Idle() => j.Unsure && j.Asked is null && j.Mark.Steps == 0 && say is null && j.Question is null && j.Left is null;
        // A list takes two turns or so for each chat.
        for (int round = 0; round < (j.List is null ? 60 : 300); round++)
        {
            // The same plan on the same screen again means it is stuck.
            if (written.Count > 0)
            {
                repeats = written.SequenceEqual(before) && shot.Targets.SequenceEqual(listed) ? repeats + 1 : 0;
                before = written; listed = shot.Targets; written = new List<string>();
                // This turn is for what the owner said, not because nothing worked.
                if (j.Added.Count > j.Told) { (repeats, j.Hunts) = (0, 0); missed.Clear(); }
            }
            // In a list a chat that fails is left out, and the next one is another matter.
            var lost = j.List is null && j.Hunts >= (hinted ? LastHunts : MostHunts);
            if (repeats >= 2 || lost)
            {
                if (lost && hinted) throw new OnyxError($"I could not find that in {shot.App}, so I stopped.");
                // One that is thought hard about from the start gets the hint too.
                if (j.Strong && (hinted || repeats >= 2)) throw new OnyxError((j.List is null ? j.Missed : null) ?? "I was not getting any further, so I stopped.");
                j.Strong = true; j.Lane = Lane.Think; j.Mark.Lane = "claude-strong"; (repeats, j.Hunts, hinted) = (0, 0, true);
                history.Add(lost ? "stuck: many rounds of looking did not find it. Do it another way, ask once, or say that it is not there" : "stuck: the same steps changed nothing, so find another way"); Show(j, "Trying another way");
            }
            if (began.Elapsed - TimeSpan.FromMilliseconds(j.FloorWait) > TimeSpan.FromMinutes(20)) throw new OnyxError("That took over 20 minutes, so I stopped.");
            if (shot.Blocked && !toldBlocked)
            {
                toldBlocked = true;
                history.Add($"failed: {Prompt.Quote(shot.App, 40)} runs as administrator, so Windows blocks reading and using it. Open another app, or say that it is blocked");
            }
            if (shot.Silent && toldSilent != shot.Front.Hwnd) { toldSilent = shot.Front.Hwnd; history.Add($"failed: {Prompt.Quote(shot.App, 40)} does not answer now, so its controls could not be read"); }
            // Switching Look at pictures off takes effect at once, also for a picture already taken.
            var picture = Sees ? j.Picture : null;
            var around = await Around(j, shot);
            if (behind is not null) { j.Listed = await behind; behind = null; }
            if (round == 0 && Core.Sees.Reads(j.Text) && !shot.Blocked && !Secret(shot.Front)) (j.TextAsked, j.TextGiven) = (true, around.Text is not null);
            if (around.Text is { } page)
            {
                Keep(page);
                if (ChatOpen(around.Title) && !page.Contains(Screen.More)) j.Page = (around.Title, page.ToList());
            }
            j.Canvas = picture;
            var told = j.ToldBefore = j.Told;
            j.Told = j.Added.Count; j.Corrected = false;
            Chatting(j, shot.Front, shot);
            // "Send them" compares with this later.
            if (around.Text is not null && j.Page is { } got && j.Chat is { } here && SendCheck.Titled(got.Title) == here) j.Pages[(here, j.Channel)] = got;
            if (j.NextChat) { Give(j, true); j.NextChat = false; }
            foreach (var words in j.Added.Where(a => For(j, a.Chat))) words.Read = true;
            j.Shown.UnionWith(shot.Targets.Select(t => t.Label).Concat(text).Append(around.Selection ?? "").Append(around.Field is { Password: false } f ? f.Value ?? "" : ""));
            var turn = Turn(j, shot, around, text, picture);
            var brain = Take(j, j.Lane);
            j.Warm ??= brain.Idle; j.Controls ??= shot.Targets.Count;
            var sent = Stopwatch.StartNew();
            j.Mark.Rounds++; j.Mark.Path.Add("round");
            Phase = Phase.Thinking; j.Does = Doing.Thinking; Draw();
            bool reading = false, again = false, ended = false, started = false, begun = false, went = false, searched = false;
            // A step was left out, and the plan holds nothing after it but its last words.
            var rest = false;
            Step.See? seeing = null;
            // The last step, when it worked and nothing was shown since.
            string? did = null;
            // The list the AI has, and whether it was read again meanwhile.
            var given = shot.Targets; j.Read = (shot, desk.Title(shot.Front.Hwnd), j.Trail.Count);
            var rescanned = false;
            try
            {
                await using var lines = Timed(j, brain, Thought(j, shot), turn, picture, token).GetAsyncEnumerator(token);
                while (await Next(j, lines))
                {
                    var line = lines.Current;
                    token.ThrowIfCancellationRequested();
                    var trimmed = line.Trim();
                    // The stream must still drain after the plan ends, whatever else it says.
                    if (again || ended || trimmed.Length == 0 || trimmed.StartsWith("```", StringComparison.Ordinal))
                    {
                        if (ended) Behind(j, trimmed);
                        else if (rest && Step.Parse(line) is not (null or Step.Say or Step.Done)) rest = false;
                        continue;
                    }
                    written.Add(line);
                    if (j.Mark.Brain is null) { j.Mark.Brain = sent.Elapsed.TotalMilliseconds; Stamp(j, "brain_first"); }
                    // Words before the first step are never run. After it, an unreadable line stops everything.
                    var step = Step.Parse(line);
                    if (step is null && !started) continue;
                    started = true;
                    j.Mark.Path.Add(step?.GetType().Name.ToLowerInvariant() ?? "missed");
                    j.TypeChars += ((step as Step.Type)?.Text ?? (step as Step.Fill)?.Text ?? "").Length;
                    j.SayChars += (step as Step.Say)?.Text.Length ?? 0;
                    if (step is null)
                    {
                        if (++slips > 3) throw new OnyxError("I got a plan I could not read, so I stopped.");
                        history.Add("stopped: a line was not a step"); again = true;
                        continue;
                    }
                    if (step is not (Step.Say or Step.Ask or Step.Note) && Core.Outgoing.Masked(line))
                    {
                        history.Add($"failed: {Core.Outgoing.Mask} stands for a password that never leaves this PC, so it cannot be typed or used. The owner types that part. Do the rest, and tell them"); again = true;
                        continue;
                    }
                    // The screen may change while a step waits. That needs no new read: each control is checked again right before it is used.
                    if (Acts(step) && !(j.Gives && j.Touched)) await Quiet(j);
                    // The rest of the plan is for what the owner wanted, or what the screen showed, before that. No step of it runs then, however
                    // often the room talks; an answer or the end only waits for words that are owed a round.
                    if ((j.Corrected && Owed(j, Idle())) || ((j.Corrected || (j.Touched && !j.Gives)) && Acts(step)) || (j.Corrected && step is Step.Apart)) { again = true; continue; }
                    var (number, name) = step switch { Step.Click c => (c.N, c.Label), Step.Type t => (t.N, t.Label), _ => ((int?)null, "") };
                    if (number == 0)
                    {
                        // A control the plan expects once the screen has changed. If it does not show, the AI looks again.
                        if (await Find(j, name, step is Step.Type, shot, j.Moved, token) is not { } found)
                        {
                            j.Mark.Path.Add("missed"); searched = true;
                            history.Add("failed: " + (step is Step.Type && await Boxless(j, shot.Front) ? "this chat shows no message box, so it cannot be answered now. Skip only this one and go on with the next" : "no single control with that name yet")); again = true;
                            continue;
                        }
                        shot = found.Shot; rescanned = true; j.Moved = false; j.Named++;
                        step = step is Step.Type t ? t with { N = found.N } : new Step.Click(found.N, name);
                    }
                    else
                    {
                        static Target? At(IReadOnlyList<Target> list, int n) => n >= 1 && n <= list.Count ? list[n - 1] : null;
                        // Numbers from this turn's list hold only where the new screen still has the same control.
                        if (rescanned && Numbers(step).FirstOrDefault(n => At(given, n)?.Role != At(shot.Targets, n)?.Role || At(given, n)?.Label != At(shot.Targets, n)?.Label) is not 0 and var other)
                        {
                            history.Add($"stopped: the screen changed, and control {other} is another one now"); again = true;
                            continue;
                        }
                        var wrong = step is Step.Drag drag ? Step.Misnamed(drag, shot.Targets) : number is { } n && At(shot.Targets, n) is { } it && !Step.Names(line, it) ? n : null;
                        if (wrong is not null)
                        {
                            j.Mark.Mismatched++;
                            history.Add($"stopped: control {wrong} did not have the name you gave");
                            again = true;
                            continue;
                        }
                    }
                    var opens = !begun;
                    begun |= step is not Step.Apart;
                    switch (step)
                    {
                        case Step.Done when Unproved(j, shot):
                            // The owner's "pause the download" clicked something in Steam, ended and paused nothing.
                            j.Proved = again = searched = true;
                            say = null;
                            seeing = new Step.See(false);
                            history.Add("not done yet: this app shows hardly any controls, so look whether that click did what they asked. If it did, write done; else do it another way");
                            break;
                        case Step.Done: ended = true; break;
                        // Only as the first line: after a step it is too late to say that the words were for another job.
                        case Step.Join join when opens && Join(j, join.N, told): if (j.Joined) ended = true; else again = true; break;
                        case Step.Join join: history.Add($"failed: {(!opens ? "join must be the first line" : j.Added.Exists(a => a.Passed) ? "another job gave you these words, so they are for you" : $"there is no job {join.N}")}"); again = true; break;
                        case Step.Apart apart when !Split(j, apart.Words): history.Add("failed: that is the whole request, so do it yourself"); again = true; break;
                        case Step.Apart: break;
                        case Step.Look: again = true; break;
                        case Step.Read: again = true; reading = true; j.Mark.Read = true; break;
                        case Step.See see: again = searched = true; seeing = see; break;
                        case Step.Windows:
                            searched = true;
                            try { j.Listed = await ListWindows(j); }
                            catch (Miss miss) { history.Add("failed: " + miss.Text); }
                            again = true;
                            break;
                        case Step.Hard:
                            if (j.Strong) throw new OnyxError("That one is too hard for now.");
                            j.Strong = true; j.Lane = Lane.Think; j.Mark.Lane = "claude-strong"; again = true; did = null; Show(j, "Thinking harder");
                            break;
                        // Nothing else of this turn may run: the next turn has to know why the chat was left.
                        case Step.Skip skip when Blind(j, skip): again = reading = true; break;
                        case Step.Skip skip: history.Add($"left out {Prompt.Quote(skip.Name)}: {Prompt.Quote(skip.Why, 120)}"); Leave(j, skip); break;
                        case Step.Mega big: history.Add(HandOver(j, big.Words)); break;
                        case Step.Timed t: history.Add(Time(j, t)); break;
                        case Step.Talk both: history.Add(TheyShould(j, both.About)); break;
                        case Step.Rule rule: again |= Rule(j, rule.Text); break;
                        case Step.Unrule u: again |= Unrule(j, u.N); break;
                        case Step.Picture when !j.ToldPaint && InPaint.IsMatch(j.Spoken):
                            j.ToldPaint = again = true;
                            history.Add("failed: no picture was made. The owner named Paint, so open it and draw in Paint itself, with draw lines");
                            break;
                        case Step.Picture p:
                            // Minutes without a key or a click, so the screen goes back to the owner and other jobs meanwhile.
                            await Release(j);
                            did = null;
                            try { history.Add(await Paint(p, words => Show(j, words), token)); j.Mark.Steps++; j.Moved = went = true; }
                            catch (Miss miss) { history.Add("failed: " + miss.Text); j.Missed = miss.Text; again = true; }
                            break;
                        case Step.Note note: history.Add("note: " + Prompt.Quote(note.Text, 600)); break;
                        // Shown once the request ends: "Sent to Maiz" is a guess until then.
                        case Step.Say s: say = s.Text; break;
                        case Step.Ask when j.Asked is not null: history.Add("failed: Already asked. Choose the most likely or finish."); again = true; break;
                        case Step.Ask a: j.Question = a.Text; j.Mark.Asked = true; ended = true; break;
                        default:
                            if (Blank(j, step, shot)) { shot = await Look(j); rescanned = true; }
                            // Opening something does not use the control list, so a change of app must not skip it.
                            var free = step is Step.Open or Step.Web or Step.Notifications or Step.Back or Step.Window or Step.Snap;
                            await Below(j, limits.MaxJobs);
                            did = null;
                            try
                            {
                                (j.Moved, j.ByYes) = (true, false);
                                if (!(step is Step.File file ? await Files(j, file) : await Perform(j, step, free ? null : shot))) again = true;
                                // Which one, or whether it shall go for good, is for the owner to say.
                                else if (j.Question is not null) ended = true;
                                else
                                {
                                    if (Searches(step)) searched = true; else went = true;
                                    did = j.Sending ? Checking : j.Trail[^1].StartsWith("did not ", StringComparison.Ordinal) ? null : Past(step);
                                    if (!j.Trail[^1].StartsWith("did not ", StringComparison.Ordinal)) missed.RemoveAll(k => k == step.GetType());
                                    // Another search took the place of the one that was left out.
                                    if (j.Left?.Act == Act.Search) j.Left = null;
                                }
                            }
                            // Words that the AI has not read held it back. They can be about another message.
                            catch (Unasked u) when (u.Step.Act == Act.Send && j.Added.Count > j.Told)
                            {
                                j.Mark.Path.Add("missed"); j.Kept = true;
                                history.Add("failed, try another way: " + NotYet); again = true;
                            }
                            catch (Unasked u)
                            {
                                j.Mark.Path.Add("missed");
                                history.Add("not asked for, leave it: " + u.Step.What); j.Left = u.Step;
                                // It gets a turn to finish the rest, not a way to try for ever.
                                // In a list each chat keeps its draft.
                                j.Mark.LeftOut++;
                                if (!(j.List is not null && u.Step.Act == Act.Send) && ++j.Tries >= 3) ended = true; else again = true;
                                // A send has no other way, so a turn for it alone could only say so. Any other step may have been the wrong way to what was asked.
                                rest = again && j.List is null && say is null && u.Step.Act == Act.Send;
                            }
                            catch (Refused no) when (++j.Mark.Refused < 2)
                            {
                                j.Mark.Path.Add("missed");
                                history.Add("refused, do without it: " + no.Message); j.Missed = no.Message;
                                again = true;
                            }
                            catch (Miss miss)
                            {
                                // One blocked step is not the end: tell the AI and let it find another way.
                                j.Mark.Path.Add($"missed {miss.Where}");
                                // A question for the owner ends it (BeforeType).
                                (ended, again, searched) = (j.Question is not null, j.Question is null, true);
                                if (again) seeing = await Supply(j, step, miss, shot);
                                // The owner's log of 26 December: a kind of step that missed three times since it last worked was tried for 8 to 18 rounds more,
                                // with other steps in between, and never worked again. So the third such miss ends it. Not in a list: there the next chat is another
                                // matter. Not what a rule for messages or calls held back, nor what a new picture mends: those tell the AI what to do next.
                                var counts = again && j.List is null && !miss.Rule && seeing is null;
                                if (counts) missed.Add(step.GetType());
                                var times = counts ? missed.Count(k => k == step.GetType()) : 0;
                                history.Add("failed, try another way: " + (seeing is null ? miss.Text : miss.Text[..miss.Text.LastIndexOf(" Use see", StringComparison.Ordinal)])
                                    + (times == 2 ? " One more miss of this step ends the request, so do it another way or say what is in the way" : "")); j.Missed = miss.Text;
                                if (times >= 3) throw new OnyxError("That did not work, so I stopped: " + miss.Text.Split(" Use ")[0]);
                            }
                            break;
                    }
                }
            }
            catch (BrainError e)
            {
                rest = false;
                // Every step so far is in the history, so a new turn can go on from here.
                // One about a picture can say "limit" too, and without the picture it goes on.
                if (++slips > 2 || picture is null && Trouble.Lasts(e)) throw;
                // The first time at once, for most answers that break off do not do so twice. Then a short outage gets a moment to pass.
                if (slips > 1) await Task.Delay(limits.AiAgainMs, token);
                if (Trail.On) Trail.Note("ai retry", new { id = "R" + j.Id, count = slips });
                // Some models cannot take pictures. Go on without one.
                if (picture is not null) { j.Looks = 3 * Glimpse.Most; history.Add($"failed: {e.Message} Go on without pictures"); }
                again = true; started = true;
            }
            // A stopped run ends the stream early. That is not a bad plan.
            token.ThrowIfCancellationRequested();
            // Another turn could only say that it was left out, and the owner hears that at the end in any case (NotDone).
            if (rest) (again, ended) = (false, true);
            if (!started)
            {
                // It talked without a step. Nothing was done, so it may say it again, once.
                if (++slips > 1) throw new OnyxError("I got a plan I could not read, so I stopped.");
                history.Add("stopped: the answer held no step. Write only step lines; what you want to say goes into say \"...\""); again = true;
            }
            // The question may be answered by now, too.
            if (j.Joined) return;
            if (ended && Unread(j)) { ended = false; again = reading = true; }
            if (!again && !j.Ruled && !j.ToldRule && !Loud(j) && !Idle() && j.Question is null && Standing.Wished(j.Newest))
            {
                j.ToldRule = again = true;
                history.Add("failed: nothing is kept yet. If the owner wants this for good, write rule now, else end as before");
            }
            if (ended && !again && Unanswered(j)) { ended = false; again = true; }
            if (ended && (Owed(j, Idle()) || Owes(j))) { ended = false; again = true; j.Question = null; j.Mark.Asked = false; }
            if (!again && !ended)
            {
                // A chat that was left out is a whole turn.
                if (history.LastOrDefault()?.StartsWith("left out ", StringComparison.Ordinal) != true && ++slips > 3) throw new OnyxError("The plan broke off part way, so I stopped. Check the screen.");
                again = true;
            }
            if (!again) { finished = true; break; }
            Hunt(j, went, searched);
            if (Lost(j, shot, written)) seeing = new Step.See(false);
            // While the AI checks it.
            if (did is { Length: > 0 }) Show(j, did);
            // What shows behind the owner's window too is read there.
            if (!(j.Gives && j.Pass is not null && !j.Touched && !j.Loads && Hides(j))) await Release(j);
            await Pause(j);
            var moved = j.Moved; j.Moved = false;
            // Words that need the picture need the one of the window that they went to.
            if (moved && AsksPicture(j.Text) && j.Looks < Most(j, shot)) seeing ??= new Step.See(false);
            shot = await Read(j, moved, seeing is not null);
            if (j.Before is { } was)
            {
                j.Before = null;
                if (Settling.Steady(await Task.Run(() => desk.Layout(was.Front), token), was.Layout)) history.Add("the page did not move: that is its end");
            }
            // A look in an inbox only led to one more round for the chat that it opened.
            // Not while its own unsent words stand there: what is new since they were typed has to stop them, and a new look would hide it.
            reading |= moved && desk.Title(shot.Front.Hwnd) is var open && ChatOpen(open) && (Pieces(j).Count == 0 || SendCheck.Titled(open) != j.Chat);
            // A question gets the text of a new screen, as in its first turn. Not while its words stand unsent in a chat: what it read there is what tells later that somebody wrote again.
            reading |= moved && Core.Sees.Reads(j.Text) && !Secret(shot.Front) && (j.Chat is null || Pieces(j).Count == 0);
            if (reading && !shot.Blocked && shot.Front.Hwnd != 0)
            {
                var now = shot.Front;
                var chat = desk.Title(now.Hwnd);
                if (IsInbox(chat)) { await Opened(j, now); chat = desk.Title(now.Hwnd); }
                var lines = await Task.Run(() => desk.Words(now, ChatBox(shot, chat)), token);
                // While its own unsent words stand there, what it knew when it typed them stays the measure: News tells once what came since.
                var kept = Pieces(j).Count > 0 && j.Page is { } had && SendCheck.Titled(chat) == j.Chat && !Later.Renamed(had.Title, chat);
                j.ReadAt = history.Count;
                if (!kept) j.Page = (chat, lines);
                if (SendCheck.Titled(chat) is not null && IsInbox(chat)) { Chatting(j, now, shot); if (!kept) j.Pages[(j.Chat!, j.Channel)] = (chat, lines); }
                // An answer must not take anything from the chat before.
                if (IsInbox(chat)) text.Clear();
                Keep(lines);
            }
            j.Picture = null;
            if (seeing is not null && MayShow(shot, written)) await Snapshot(j, shot, seeing.Whole, seeing.Part);
            await Down(j, shot);
        }
        if (j.Gives) await Tidy(j);
        if (!finished) throw new OnyxError(j.Missed ?? "I ran out of tries, so I stopped.");
        if (j.Question is not null) return;
        Close(j);
        await Wash(j);
        if (j.SendAll && Prepared(j) && await SendPrepared(j)) return;
        // Whatever the AI says, a message that was held back or is still in the box did not go out.
        if (j.Unsent is { } why)
        {
            if (j.Gives) await Grab(j, null);
            if (!await Left(j)) throw NotSent(j, why);
        }
        if (j.Unconfirmed) say = (j.Message.Text == "" ? "" : "Typed it. ") + "Could not confirm it sent.";
        if (Report(j) is { } all) { say = all; if (j.Left?.Act == Act.Send) j.Left = null; }
        say = Kept(j, Shut(j, Filings(j, say)));
        if (j.Nobody.Length > 0) say = $"{say ?? "Made it."} {j.Nobody}";
        if (say is not null) { Show(j, say); j.Mark.Said = true; }
        // Nothing is being checked any more. One that is not confirmed has its own words above.
        else if (j.Line == Checking) Show(j, "Sent.");
        // The owner always hears what was left out, in these words unless the AI said so for a message.
        if (j.Left is { } left && !(j.Mark.Said && left.Act == Act.Send)) { NotDone(j, left); return; }
        // Silence looked like a fault. Say that the words were heard and left alone.
        if (j.Mark.Steps == 0 && !j.Mark.Said)
        {
            // "No, leave it" is a whole answer.
            if (j.Asked is not null) { Show(j, "OK"); return; }
            j.Mark.Ignored = true;
            if (!j.OpenMic) Show(j, $"Heard, not done: “{Native.Prefix(request, 60)}”");
        }
    }

    private void NotDone(Job j, Verdict.Needs left)
    {
        Show(j, Wanted(j, left, named: false));
        j.Mark.Said = j.Undone = true;
    }

    // ---- acting ------------------------------------------------------------------------------------------------

    private void NotBlocked(Front f) { if (desk.Blocked(f)) throw new OnyxError(AdminText); }

    private void Gate(Job j, Step step, Target? target, Target? focus, string bundle)
    {
        var title = desk.Title(desk.Foreground);
        // A row of the inbox opens its chat. What the customer wrote last in it, "can I pay by card", is not the name of a button. The first word is the name's in any case.
        if (step is Step.Click { With: null } && target is { Role: not "link" } row && SendCheck.IsRow(row.Role) && IsInbox(title) && row.Label.Split(' ') is { Length: > 2 } parts) target = row with { Label = parts[0] };
        if (Filing.ByHand(step, target?.Label ?? "", bundle, title, j.Words) is { } hand) throw new Miss(hand);
        Settle(j, Safety.Check(step, target, focus, bundle), bundle);
        if (Safety.Inbox(step, target, focus, title) is { } inbox)
        {
            Settle(j, inbox);
            if (inbox.Act == Act.Close && SendCheck.Titled(title) is { } who) j.Closing = (who, inbox.What.Contains("reopen", StringComparison.OrdinalIgnoreCase) || inbox.What.Contains("opens the chat again"));
        }
        if (target is not null && Safety.Forwards(target.Label, bundle + " " + title)) Settle(j, new Verdict.Needs(Act.Send, "click Forward, which sends in a chat"));
    }

    /// <summary>Runs, is left out (<see cref="Unasked"/>) or is refused (<see cref="Refused"/>). Never a question.</summary>
    private void Settle(Job j, Verdict verdict, string bundle = "")
    {
        if (verdict is Verdict.Deny d) throw new Refused(d.Text);
        if (verdict is Verdict.Needs n && !Meant(j, n, bundle)) throw new Unasked(n);
    }

    private bool Meant(Job j, Verdict.Needs step, string bundle)
    {
        var (act, agreed) = (step.Act, AgreedTo(j, step));
        // "Send it", "press enter" and "yes" sound the same from a TV. Without the name they send only what Onyx typed in this box a
        // moment ago. Words that say what to send or to whom are a request like any other.
        static bool Tells(string? words) => words is not null && Asked.ToSend(words) && !Asked.Bare(words);
        if (act == Act.Send && j.Unsure && !j.Ours && !Tells(j.Text) && !(j.Granted is null && Tells(j.Asked?.Request)) && !j.Added.Any(a => a.Sure && Asked.ToSend(a.Text))) return false;
        if (Strict(j, act) || act == Act.Unsaved && !agreed && Unnamed(j)) return false;
        // A step without the AI is the owner's own command, word for word.
        return j.Mark.Lane == "instant" || agreed || act == Act.Unsaved && Discards(j)
            || (act == Act.Code ? j.Words.Any(w => !j.Added.Any(a => a.Near != Nearby.Quiet && a.Text == w) && Safety.MeantCode(j.Home?.Name ?? "", bundle, j.Start, w))
                : Asked.For(act, j.Closely == act ? j.Added.Where(a => a.Sure).Select(a => a.Text).ToList() : j.Words));
    }

    /// <summary>
    /// A command without the AI from the open microphone and without Onyx's name: "press delete", "click pay now". A film or a phone call can say it too.
    /// The same for money while another request runs: "order now while it lasts" becomes a request of its own then. And for all of them in a call or
    /// while the PC plays sound: "just restart your PC" is what friends tell each other there.
    /// </summary>
    private static bool Strict(Job j, Act act) => act == Act.Unsaved ? Loud(j) && !j.Added.Any(a => a.Sure && Asked.For(act, new[] { a.Text })) : j.Unsure && act is Act.Remove or Act.Pay or Act.Code or Act.Grant or Act.Power or Act.Off
        && (j.Mark.Lane == "instant" || (j.Near != Nearby.Quiet || j.Meanwhile && act == Act.Pay) && !j.Added.Any(a => a.Sure && Asked.For(act, new[] { a.Text })));

    // ---- sending -----------------------------------------------------------------------------------------------

    /// <summary>The box with the keyboard holds only what Onyx typed there a moment ago, and it has not been sent.</summary>
    private async Task<bool> Ours(Job j, Front front)
    {
        if (typed.GetValueOrDefault(front.Hwnd) is not { } t || clock.ElapsedMilliseconds - t.At >= TypedMs) return false;
        var box = await Task.Run(() => desk.Field(front), j.Token);
        if (box is null || box.Password || box.Label != t.Box) return false;
        // shortcut: a box that does not tell what is in it may hold a draft from before Onyx typed; see whether the box was empty then if that is ever seen.
        if (string.IsNullOrEmpty(box.Value)) return t.Alone && touchedAt < t.At;
        // The last piece is enough: the AI may have emptied the box and typed again. What is left of a longer one is the owner's.
        return Letters(box.Value) is { Length: > 0 } holds && ((t.Held is { } held && holds == await held) || holds == Letters(t.Text) || holds == Letters(t.Last) && touchedAt < t.At);
    }

    private static string Letters(string text) => Router.Key(text).Replace(" ", "");

    /// <summary>
    /// What the box holds right after <paramref name="last"/> was typed. Null when anything but Onyx's text stands before the end of that line:
    /// the owner's own words begin where the cursor was, a signature and a quoted mail stand on lines below it.
    /// </summary>
    /// <param name="all">Everything Onyx typed there.</param>
    // Nothing waits for it: a chat that changes in that time must not get the text.
    private async Task<string?> Holds(Front front, string label, string all, string last)
    {
        (all, last) = (Letters(all), Letters(last));
        // The last letters may still be on their way.
        for (int k = 0; k < 6 && last.Length > 0; k++)
        {
            if (k > 0) await Task.Delay(25);
            if (await Task.Run(() => desk.Field(front)) is not { Password: false, Value: { } value } box || box.Label != label) return null;
            var top = "";
            foreach (var line in Regex.Split(value, @"[\n\v\f\r\u0085\u2028\u2029]"))
            {
                top += Letters(line);
                if (top.EndsWith(last, StringComparison.Ordinal) && all.EndsWith(top, StringComparison.Ordinal)) return Letters(value);
                if (top.Length > all.Length) break;
            }
        }
        return null;
    }

    private static readonly Regex SendName = new(@"(?i)^\W*(send|[إا]رسال)\b", RegexOptions.CultureInvariant);
    /// <summary>A button that sends. A box called "Send a message" and a chat that begins with "send" are not.</summary>
    private static bool SendButton(Target t) => t.Role is "button" or "link" or "menuitem" && SendName.IsMatch(t.Label);

    /// <summary>The message must not go out, or did not. The AI gets one turn to put it right, then the request ends.</summary>
    private static Exception NotSent(Job j, string why)
    {
        // A list goes on with the next chat.
        var again = j.Unsent is not null && j.List is null;
        j.Unsent = why;
        return again ? new OnyxError("Typed it. Not sent: " + why) : new Miss("not sent: " + why) { Rule = true };
    }

    /// <summary>Right before a step that sends, once the owner's words allow it. Until <see cref="Gone"/> knows better, the message may have gone out.</summary>
    private async Task MaySend(Job j, Shot shot)
    {
        j.Sending = true;
        // Its own message is out by the time their words are back, so nothing of this job stays unsent.
        if (await BeforeSend(j, shot) is { } why) throw why == LeaveIt && j.Sent == Sent.Verified ? new Miss(why) { Rule = true } : NotSent(j, why);
    }

    /// <summary>Right after it. Returns the record of the step.</summary>
    private async Task<string> Gone(Job j, string did)
    {
        // "Send it" alone is about what is in the box now, so said again it can be another text.
        j.Kept = false;
        var before = j.Posted; j.Posted |= SendCheck.Typed(j.Trail).Count > 0;
        // A stop or an error in the check leaves it at this, so nothing tries again.
        j.Went = Sent.Unknown;
        Stamp(j, "sent");
        j.Sent = j.Went = await AfterSend(j);
        if (j.Went == Sent.Still) { j.Posted = before; j.YesUsed &= !j.ByYes; throw NotSent(j, "the message is still in the box"); }
        j.Unsent = null;
        Put(j);
        if (j.Home is { } home) typed.Remove(home.Hwnd);
        if (j.Lent is not null && await GiveBack(j)) did += ", and the owner's own words stand in the box again: leave them there";
        if (j.Went == Sent.Unknown) { j.Unconfirmed = true; return did + ", but nothing shows whether it was sent: never send it again"; }
        if (j.Recipient is { } who) settings.Known.Add(who);
        return did;
    }

    private static string Describe(Step step) => step switch
    {
        Step.Type => "Typing",
        Step.Key k => "Pressing " + string.Join("+", k.Keys),
        Step.Scroll or Step.Glide => "Scrolling",
        Step.Open o => "Opening " + o.Name,
        Step.Web w => w.Query.Length == 0 ? "Opening " + w.Site : "Searching " + w.Site,
        Step.Notifications => "Opening notifications",
        Step.Snap or Step.Window or Step.Back => "Moving windows",
        _ => DescribeHand(step),
    };

    private const string Checking = "Checking that it went";

    /// <summary>The same once the step is done.</summary>
    private static string Past(Step step) => step switch
    {
        Step.Type => "Typed",
        Step.Key k => "Pressed " + string.Join("+", k.Keys.Select(key => key == "return" ? "enter" : key)),
        Step.Scroll or Step.Glide => "Scrolled",
        Step.Open o => "Opened " + o.Name,
        Step.Fresh f => "Opened " + f.App,
        Step.Web w => w.Query.Length == 0 ? "Opened " + w.Site : "Searched " + w.Site,
        Step.Notifications => "Opened notifications",
        Step.Snap or Step.Window or Step.Back => "Moved windows",
        Step.Click { Label.Length: > 0 } c => "Clicked " + Native.Prefix(c.Label, 40),
        Step.Drag => "Dragged",
        Step.Draw => "Drew",
        Step.Fill => "Filled in the table",
        _ => "",
    };

    /// <summary>The step does something to the PC.</summary>
    private static bool Acts(Step step) => step is not (Step.Look or Step.Read or Step.See or Step.Windows or Step.Note or Step.Hard or Step.Say or Step.Ask or Step.Done or Step.Skip or Step.Join or Step.Apart or Step.Picture or Step.Mega or Step.Timed or Step.Talk);

    /// <summary>The step brings its own window to the front, so it needs none there.</summary>
    private static bool Brings(Step? step) => step is Step.Open or Step.Web or Step.Window or Step.Back or Step.Notifications or Step.Fresh;

    /// <summary>Does the step and keeps a short record of it. False when the screen moved, or the owner cut it short, and it needs a new plan.</summary>
    private async Task<bool> Perform(Job j, Step step, Shot? shot)
    {
        j.Token.ThrowIfCancellationRequested();
        if (!Acts(step)) return false;
        j.Risked |= !Twice(step);
        var told = (j.Unsent, j.ToldText, j.ToldDraft, j.Page);
        for (int misses = 0; ;)
        {
            try
            {
                await Quiet(j);
                // What the owner asked for in between comes before the next step.
                if (!j.Gives && j.Pass is not null && queue.Exists(w => Rank(w) == 0)) await Release(j);
                // A page of its own comes up behind the owner's window. The others can work meanwhile.
                if (j.Loads) { await Release(j); await Loaded(j); }
                // The list came from the window before, so it needs a new look, and nobody has to make way for that.
                if (j.Gives && shot is not null && j.Home is { } to && !shot.Front.Same(to)) return false;
                if (!await Grab(j, step, shot)) { j.Trail.Add("stopped: the window shows something else now"); return false; }
                if (j.Strays is not null && !await Mend(j, step)) return false;
                return !j.Corrected && await Within(j, step, shot);
            }
            // The owner's hands were faster: the same step again after their next pause, from the start of a text. Nothing else is safe to do twice.
            catch (Exception e) when (Collided(j) && !(j.Sending && j.Went == Sent.Unknown) && (e is TookOver took ? took.Typed == 0 || (j.Home is { } h && typed.ContainsKey(h.Hwnd)) : e is Miss && misses++ < 3))
            {
                j.Collisions++;
                await Release(j);
                j.Touched = false; j.Strays ??= ("", false);
                // The AI heard nothing of what this try found.
                (j.Unsent, j.ToldText, j.ToldDraft, j.Page) = told;
            }
            catch (TookOver took)
            {
                // Said here too, because a key that was held down ends a step before the hook has told of it.
                if (!j.Corrected && !j.Touched) { touchedAt = clock.ElapsedMilliseconds; j.Touched = true; }
                if (((step as Step.Type)?.Text ?? (step as Step.Fill)?.Text) is { } text) j.Cut = $"; typed {took.Typed} of {text.Length} characters of {Prompt.Part(text, 300)}";
                if (j.Gives) await Release(j);
                return false;
            }
        }
    }

    /// <summary>The next line of the plan. The floor is not kept for an AI that thinks on.</summary>
    private async Task<bool> Next(Job j, IAsyncEnumerator<string> lines)
    {
        var next = lines.MoveNextAsync();
        if (j.Pass is null || next.IsCompleted) return await next;
        var line = next.AsTask();
        if (await Task.WhenAny(line, Task.Delay(limits.SlackMs)) != line) await Release(j);
        return await line;
    }

    private async Task<bool> One(Job j, Step step, Shot? shot)
    {
        // Anything else can move what the picture shows.
        Fade(j, step);
        var home = Here(j);
        // The list came from another window, so it needs a new look.
        if (shot is not null && !shot.Front.Same(home)) return false;
        if (hold!.Follows) Carry(j, home);
        Phase = Phase.Acting;
        if (Describe(step) is { Length: > 0 } words) Show(j, words);
        var beforeWindow = desk.Foreground;
        var beforeTitle = desk.Title(beforeWindow);
        j.Closing = null;
        if (await Do(j, step, shot, home) is not { } did) return false;
        if (j.Closing is { } shut) Shut(j, shut.Who, shut.Again);
        // An inbox that was open already stays behind their window, which is in front and not the job's.
        hold!.Follows = !j.Loads || desk.Front?.Hwnd == j.Home?.Hwnd;
        j.Trail.Add(did);
        Stamp(j, "acted"); Follow(j);
        // The new page must be in front before the next look.
        if (step is Step.Web && !j.Loads)
        {
            await PageTitled(beforeWindow, beforeTitle, j.Token);
            if (desk.Foreground is var page && page != beforeWindow) desk.Opened(page);
            Follow(j);
        }
        return true;
    }

    /// <summary>
    /// After a web address opened. In a browser window that was read before, the next look does not wait for the page,
    /// so the AI would read the old page if this returned early. Wait until the front window or its title differs from
    /// before the step and the title has held still for 200 ms, never less than 400 ms in all, at most 900 ms (the old
    /// fixed wait). A slow server that keeps the old title gets the full 900 ms, as before.
    /// </summary>
    private async Task PageTitled(nint beforeWindow, string beforeTitle, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        var window = desk.Foreground;
        var title = desk.Title(window);
        long since = 0;
        while (clock.ElapsedMilliseconds < 900)
        {
            await Task.Delay(50, token);
            var now = desk.Foreground;
            // They went on in their own window, so they get that back at once. The next look waits for a pause of theirs, and that is longer.
            if (now != 0 && now != beforeWindow && desk.Since(hold!.At).What != His.None) return;
            var text = desk.Title(now);
            if (now != window || text != title) { window = now; title = text; since = clock.ElapsedMilliseconds; continue; }
            var moved = now != 0 && (now != beforeWindow || text != beforeTitle);
            if (moved && clock.ElapsedMilliseconds >= 400 && clock.ElapsedMilliseconds - since >= 200) return;
        }
    }

    private void Same(Front front)
    {
        if (desk.Front is { } now && now.Same(front)) return;
        if (hold is { Job.Gives: true } h && Left(h)) throw new TookOver();
        throw new Miss("The app in front changed.");
    }

    /// <summary>
    /// After the last look before a click or a key, with no wait between the two: a stop, a correction, the owner's hands or another app in front still wins.
    /// </summary>
    /// <param name="front">Null: the step does not care which app is in front.</param>
    /// <param name="own">The step is the owner's own quick command, so what they do or say around it does not end it.</param>
    private void Still(Job j, Front? front, bool own = false)
    {
        j.Token.ThrowIfCancellationRequested();
        if (!own && (j.Corrected || j.Touched)) throw new TookOver();
        // "To Sara, not Maiz" must reach the AI first. The request would not end without that turn anyway.
        if (j.Sending && Owed(j, false)) { j.Kept = true; throw new Miss(NotYet) { Rule = true }; }
        if (front is not null) Same(front);
    }

    /// <summary>Right before keys go out: the focus must still be the one that was checked, and never a password field.</summary>
    private async Task Unmoved(Front front, Target? was, CancellationToken token) { if (await Moved(front, was, token)) throw Elsewhere(); }

    private async Task<bool> Moved(Front front, Target? was, CancellationToken token)
    {
        var now = (await Task.Run(() => desk.Focus(front), token))?.Target;
        return now?.Role == "password" ? throw new OnyxError(FocusMoved) : now?.Role != was?.Role || now?.Label != was?.Label;
    }

    private const string FocusMoved = "The focus moved, so I stopped.";
    private Exception Elsewhere() => hold is { Job.Gives: true } ? new TookOver() : new OnyxError(FocusMoved);

    private static bool SameKind(string a, string b) =>
        a == b || (a is "menu" or "menuitem" && b is "menu" or "menuitem") || (a is "button" or "window button" && b is "button" or "window button");

    /// <summary>Returns a short record of the step, or null when the screen moved.</summary>
    /// <param name="moved">How often the focus moved away right before this key.</param>
    private async Task<string?> Do(Job j, Step step, Shot? shot, Front front, int moved = 0)
    {
        var token = j.Token;
        // After any other step "a little more" is about that.
        tuned = null;
        // No window gets these.
        if (desk.Front is null && step is Step.Key { Keys: [var sound] } && Sounds.Contains(sound)) { desk.Keys(new[] { sound }); j.Acted(); return "pressed " + sound + (sound == "playpause" ? await Switched() : ""); }
        // On the desktop itself alt+f4 asks whether to shut the PC down.
        if (step is Step.Key { Keys: ["alt", "f4"] } && desk.Title(front.Hwnd) == "Program Manager") throw new Miss(NothingOpen);
        if (!Brings(step) && step is not Step.Snap) await Faced(j, front);
        // "Click send" and "press enter" without the AI are the owner's own hands.
        var checks = shot is not null && j.Mark.Lane != "instant";
        j.Sending = false;
        if (shot is not null) { Chatting(j, front, shot); await Note(j, front, shot); }
        // What it types itself is its own.
        j.Ours = j.Unsure && (step is Step.Type || (step is Step.Click or Step.Point or Step.Key && await Ours(j, front)));
        if (step is Step.Fill fill) step = Honest(j, fill);
        Item ItemAt(int n) => shot is not null && n >= 1 && n <= shot.Items.Count ? shot.Items[n - 1] : throw new Miss("That control is not on the list.");
        switch (step)
        {
            case var _ when ByHand(step): return await Hand(j, step, shot, front);
            case Step.Click c:
            {
                var it = ItemAt(c.N);
                var sends = checks && SendButton(it.Target);
                if (checks && !sends && await Unsure(j, front, it.Target)) return "did not click there: " + LeaveIt;
                if (checks && await BeforeCall(j, it.Target, front, shot) is { } rings) throw new Miss(rings) { Rule = true };
                if (sends)
                {
                    if (j.Went == Sent.Unknown || await Left(j)) return "did not click Send again, because the message may have gone out";
                    Gate(j, step, it.Target, null, front.Exe);
                    await MaySend(j, shot!);
                }
                // One that fell before the click and was noticed has ended the turn, so what is known of this turn later went into the chat that was open.
                if (j.Chat is { } chat && SendCheck.IsRow(it.Target.Role)) j.Leaves = (chat, j.Channel, hold!.At);
                if (!await Click(j, it, step, front)) return null;
                var did = $"clicked {it.Target.Role} {Prompt.Quote(it.Target.Label, 50)}";
                return sends ? await Gone(j, did) : did;
            }
            case Step.Point p:
            {
                NotBlocked(front);
                if (j.Picture is not { } picture || picture.Place(p.X, p.Y) is not { } place) throw new Miss("That place needs a new picture. Use see first.");
                j.Picture = null;
                // The same window must still show at that place, where it was when the picture was taken, and it must be this app's.
                var seen = Place.Top(place, j.Seen);
                if (seen is null || Place.Top(place, await Task.Run(desk.Windows, token)) != seen) throw new Miss("The windows changed since the picture. Use see again.");
                // The frame of an invisible window can lie over everything. Only Windows knows where a click lands.
                var whose = desk.Owner(place);
                if (!front.Same(desk.Of((nint)seen.Id)) && !front.Same(whose)) throw new Miss("Another app covers that place. Bring its window to the front first.");
                var there = await Task.Run(() => desk.Under(place, front), token);
                Gate(j, step, there, null, front.Exe);
                var sends = checks && there?.IsField != true && (SendName.IsMatch(p.Name) || (there is not null && SendButton(there)));
                if (checks && !sends && await Unsure(j, front, there)) return "did not click there: " + LeaveIt;
                if (sends)
                {
                    if (j.Went == Sent.Unknown || await Left(j)) return "did not click Send again, because the message may have gone out";
                    await MaySend(j, shot!);
                }
                token.ThrowIfCancellationRequested(); Same(front);
                if (Place.Top(place, await Task.Run(desk.Windows, token)) != seen || (await Task.Run(() => desk.Under(place, front), token))?.Label != there?.Label)
                    throw new Miss("That place changed. Use see again.");
                if (!await Unchanged(j, picture, place)) throw new Miss("What shows there changed since the picture. Use see again.");
                // Those looks took time too: a stop or another app in front must still win.
                await Quiet(j); Still(j, front);
                token.ThrowIfCancellationRequested(); Same(front);
                if (desk.Owner(place)?.Hwnd != whose?.Hwnd) throw new Miss("Another app covers that place. Bring its window to the front first.");
                desk.Click(place, pass: j.Pass); Clicked = place; Pressed(place);
                j.Acted();
                var did = $"clicked {Prompt.Quote(p.Name, 50)} in the picture";
                return sends ? await Gone(j, did) : did;
            }
            case Step.Type t:
            {
                NotBlocked(front);
                if (t.N is null && checks && await OnlyBox(j, front) is { } box) (t, shot) = (t with { N = box.N }, box.Shot);
                // Before its box gets the keyboard: the box of the chat before looks the same.
                if (checks && IsInbox(desk.Title(front.Hwnd)) && await Opened(j, front) is { } late) throw new Miss(late) { Rule = true };
                if (t.N is { } n)
                {
                    var it = ItemAt(n);
                    // The chat brought its own box while it was waited for.
                    if (checks && IsInbox(desk.Title(front.Hwnd)) && await Task.Run(() => desk.Now(it), token) is null)
                    {
                        shot = await Look(j);
                        if (!shot.Front.Same(front) || Later.Find(it.Target.Label, shot.Targets, typing: true) is not { } place) return null;
                        it = shot.Items[place];
                    }
                    if ((await Task.Run(() => desk.Focus(front), token))?.Target != it.Target)
                    {
                        if (!await Click(j, it, new Step.Click(n), front)) return null;
                        for (var time = Stopwatch.StartNew(); time.ElapsedMilliseconds < 2 * BeforeMs; await Task.Delay(15, token))
                            if ((await Task.Run(() => desk.Focus(front), token))?.Target.Role == it.Target.Role) break;
                    }
                }
                var focus = await Task.Run(() => desk.Focus(front), token);
                if (focus is not { } f || !(Cell(front, f.Target)!.IsField || f.Target.Role == "password")) throw new Miss("Click into a text field first.");
                // A cell of a sheet is no message box.
                var spot = Cell(j, front, f.Target, t.Text);
                j.Coded |= Recall.Entry(desk.Title(front.Hwnd), new[] { f.Target.Label });
                Gate(j, step, null, spot, front.Exe);
                if (Safety.Strangers(t.Text, spot.Label, j.Words) is { Count: > 0 } strangers)
                {
                    // Who is in there already, such as the sender a reply goes to, was not chosen by this step.
                    var there = (await Task.Run(() => desk.Field(front), token))?.Value ?? "";
                    if (strangers.FirstOrDefault(s => !there.Contains(s, StringComparison.OrdinalIgnoreCase)) is { } who) Settle(j, new Verdict.Needs(Act.Name, $"add {who}, whom you did not name"));
                }
                async Task<Field?> Stands() => checks && Safety.Message(spot, front.Exe, desk.Title(front.Hwnd)) ? await Task.Run(() => desk.Field(front), token) : null;
                if (j.Kept && Pieces(j) is { Count: > 0 } kept && await Stands() is { Value: { } mine } full && SendCheck.Wrong(mine, full.Label, kept, mail: false) is null)
                {
                    Same(front); Still(j, front);
                    // In these words, because SendCheck.Who follows them back to the person who is meant.
                    await Clear(j); j.Trail.Add("pressed ctrl+a");
                }
                if (checks && await BeforeType(j, front, spot, shot, t.Text) is { } held) throw new Miss(held) { Rule = true };
                // Its own text was taken out just now. One of an earlier turn would stand there twice.
                if (j.Trail.LastOrDefault() != "pressed ctrl+a" && await Stands() is { Value: { } old } && SendCheck.SameText(old, t.Text)) throw new Miss("this text stands in the box already");
                Same(front);
                await Unmoved(front, f.Target, token);
                if (shot is not null) await Quiet(j);
                Still(j, front, own: shot is null);
                j.Acted();
                var at = clock.ElapsedMilliseconds;
                // What it types after Ctrl+A takes the place of its older text and does not follow it.
                var anew = j.Trail.LastIndexOf("pressed ctrl+a") > j.Trail.FindLastIndex(s => s.StartsWith("typed", StringComparison.Ordinal));
                var same = !anew && typed.GetValueOrDefault(front.Hwnd) is { } b && b.Box == f.Target.Label && at - b.At < TypedMs ? b : null;
                j.Went = null; j.Wrote = (t, shot);
                if (Safety.Message(spot, front.Exe, desk.Title(front.Hwnd))) { hold!.Quiet ??= desk.NoEnter(front.Hwnd); (j.WroteAt, j.Above) = (at, SendCheck.Who(j.Trail, j.Picked) is null ? SendCheck.Above(shot?.Targets ?? Array.Empty<Target>()) : null); }
                typed.Remove(front.Hwnd);
                if (Safety.Message(spot, front.Exe, desk.Title(front.Hwnd))) typed[front.Hwnd] = new(at, f.Target.Label, same?.Text + t.Text, same is not { } s || (s.Alone && touchedAt < s.At), null, Chat: SendCheck.Titled(desk.Title(front.Hwnd)), Last: t.Text);
                string Typed(string did)
                {
                    (j.Kept, j.Owes) = (false, "");
                    if (typed.GetValueOrDefault(front.Hwnd) is { } all) j.InBox = Arrived(front, all.Text);
                    if (IsInbox(desk.Title(front.Hwnd)) && typed.GetValueOrDefault(front.Hwnd) is { } draft) Put(j, ChatState.Draft, draft.Text);
                    if (typed.GetValueOrDefault(front.Hwnd) is { Alone: true } now) typed[front.Hwnd] = now with { Held = Holds(front, now.Box, now.Text, t.Text) };
                    return did;
                }
                var did = "typed " + Prompt.Part(t.Text, 300);
                // A new search replaces the old one. Adding to it finds nothing.
                if (j.Trail.LastOrDefault()?.StartsWith("typed", StringComparison.Ordinal) != true && await Task.Run(() => desk.OldSearch(front), token))
                {
                    Same(front); desk.Keys(new[] { "ctrl", "a" }, j.Pass); await Task.Delay(30, token);
                }
                else if ((!t.Text.Contains('\n') && await Task.Run(() => desk.SetEmpty(f, t.Text), token)) || await Task.Run(() => desk.Insert(f, t.Text), token))
                    return Typed(did);
                // Return would send the first line of a message before anything was checked. Shift+Return starts a new line in the same boxes.
                var lines = Safety.Message(spot, front.Exe, desk.Title(front.Hwnd)) ? t.Text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n') : new[] { t.Text };
                async Task StillOk()
                {
                    if (!j.Touched) await Quiet(j);
                    token.ThrowIfCancellationRequested();
                    if (j.Touched || j.Corrected) throw new TookOver();
                    Same(front);
                }
                var total = 0;
                try
                {
                    for (int k = 0; k < lines.Length; k++)
                    {
                        if (k > 0) { await StillOk(); desk.Keys(new[] { "shift", "return" }, j.Pass); total++; }
                        total += await desk.Type(lines[k], StillOk, async () =>
                        {
                            // Enter and Tab can move focus, for example into a password field.
                            Same(front);
                            var now = (await Task.Run(() => desk.Focus(front), token))?.Target;
                            if (now?.Role == "password") throw new OnyxError("I never type into password fields.");
                        }, token, j.Pass);
                    }
                }
                catch (TookOver took)
                {
                    total += took.Typed;
                    // What stood there before cannot be typed again with it.
                    if (same?.Text.Length > 0) j.Wrote = null;
                    if (typed.GetValueOrDefault(front.Hwnd) is { } cut) typed[front.Hwnd] = cut with { Text = same?.Text + t.Text[..Math.Min(total, t.Text.Length)] };
                    throw new TookOver(total);
                }
                return Typed(did);
            }
            case Step.Key k:
            {
                NotBlocked(front);
                var was = (await Task.Run(() => desk.Focus(front), token))?.Target;
                var spot = Cell(front, was);
                Gate(j, step, null, spot, front.Exe);
                var combo = string.Join("+", k.Keys);
                // Space and Return press the button that has the keyboard.
                var presses = combo is "space" or "return" && was?.IsField != true;
                if (checks && presses && await Unsure(j, front, was)) return $"did not press {combo}: {LeaveIt}";
                var sends = checks && ((presses && was is not null && SendButton(was)) || Safety.Check(step, null, spot, front.Exe) is Verdict.Needs { Act: Act.Send } || Safety.Inbox(step, null, spot, desk.Title(front.Hwnd)) is { Act: Act.Send });
                if (sends)
                {
                    // Once per typed text, whatever came of it: a second Return could send it twice.
                    if (j.Went == Sent.Still && !await Left(j)) throw NotSent(j, j.Unsent!);
                    if (j.Went is not null) return $"did not press {combo} again: once per typed text";
                    await MaySend(j, shot!);
                }
                if (checks && combo is "delete" or "backspace" or "ctrl+x" && spot is not null && Safety.Message(spot, front.Exe, desk.Title(front.Hwnd))
                    && await Task.Run(() => desk.Field(front), token) is { Value: { } full } box && !SendCheck.Empty(full, box.Label)
                    && !(Pieces(j) is { Count: > 0 } mine && SendCheck.Wrong(full, box.Label, mine, mail: false) is null) && Own(j, front, full, Pieces(j)) is not null) throw new Miss(LeaveIt) { Rule = true };
                Same(front);
                if (await Moved(front, was, token))
                {
                    if (sends || hold is { Job.Gives: true } || moved >= 3) throw Elsewhere();
                    // A tab that closes and a video that fills the screen take the focus with them a moment later. The key is judged anew for where it goes now.
                    await Task.Delay(Later.EveryMs, token);
                    return await Do(j, step, shot, front, moved + 1);
                }
                if (shot is not null) await Quiet(j);
                Still(j, front, own: shot is null);
                desk.Keys(k.Keys, j.Pass); j.Acted();
                if (combo == "playpause") return "pressed playpause" + await Switched();
                return sends ? await Gone(j, "pressed " + combo) : "pressed " + combo;
            }
            case Step.Scroll s:
            {
                NotBlocked(front);
                var window = shot?.Window ?? desk.Frame(front.Hwnd);
                Same(front);
                j.Acted();
                // Without the AI there is no next read, so nobody would hear that the page did not move.
                j.Before = j.Mark.Lane != "instant" && await Task.Run(() => desk.Layout(front), token) is { } layout ? (front, layout) : null;
                await desk.Scroll(s.Lines, window, token, j.Pass);
                return $"scrolled {s.Lines}";
            }
            case Step.Notifications:
                // Windows has no notification list to read through UI Automation reliably yet; the panel opens and the next look reads it.
                // Win+N on Windows 11; Win+A (Action Center) on Windows 10, where Win+N does nothing.
                // This step never reads the front window, so it works whether or not desk.Front filters shell windows.
                // The panel is a ShellExperienceHost CoreWindow, which desk.Front returns as null, so the next look
                // reads it through desk.FrontAny (Here keeps j.Home when desk.Front has nothing).
                var under = desk.Foreground;
                // The same keys once more would close it.
                if (under != 0 && under == j.Panel) return "the notifications are open already: what is listed is all there is";
                var panels = desk.Front is null && desk.FrontAny is not null;
            press:
                desk.Keys(Launch.NotificationKeys(Environment.OSVersion.Version.Build)); j.Acted();
                // The panel takes the front when it opens. Wait for that (at most the old fixed 700 ms); the next look
                // settles on its content. No front window (0) during the switch does not count.
                var opening = Stopwatch.StartNew();
                var opened = false;
                while (opening.ElapsedMilliseconds < 700)
                {
                    var fg = desk.Foreground;
                    if (fg != 0 && fg != under && desk.FrontAny is { } shown && shown.Hwnd != under) { opened = true; break; }
                    await Task.Delay(20, token);
                }
                if (opened) await Task.Delay(80, token);
                var up = opened && desk.Front is null && desk.FrontAny is not null;
                // It was open before this request, so the keys closed it.
                if (panels && opened && !up) { panels = false; under = desk.Foreground; goto press; }
                if (desk.FrontAny is { } panel) j.Home = panel;
                if (up) j.Panel = desk.Foreground;
                return "opened notifications";
            case Step.Open o:
            {
                if (desk.Find(o.Name) is not { } found) throw new Miss($"I can't find an app called {o.Name}.");
                var entry = found.Entry;
                Settle(j, Safety.CheckOpen(entry.Name, entry.Kind == "folder" ? null : entry.Exe ?? "", found.Exact ? o.Name : null, Naming(j)));
                token.ThrowIfCancellationRequested();
                j.Acted();
                if (!Already(j, entry)) await Start(j, entry, token);
                return "opened " + o.Name;
            }
            case Step.Web w:
            {
                // Text on a screen must not be able to send the owner to an address they never said.
                if (w.Site.Contains('.') && !j.Words.Any(said => Safety.SaidAddress(w.Site, said) is not null)) throw new Miss("I only open addresses you say. Use web google with their words.");
                var url = Sites.Url(w.Site, w.Query) ?? throw new Miss("I can't open that site.");
                Settle(j, Safety.CheckWeb(w.Site, w.Query, j.Words));
                token.ThrowIfCancellationRequested();
                j.Acted();
                var was = desk.Foreground;
                var title = desk.Title(was);
                var inBrowser = desk.Of(was) is { } f && Browsers.Contains(f.Exe);
                if (await Own(j, url, token)) return w.Query.Length == 0 ? "opened " + w.Site : "searched " + w.Site;
                // The default browser, or the app that owns the address (spotify:).
                // Windows may take long to answer, and nobody may be held up by that.
                var opens = Task.Run(() => desk.Shell(url.AbsoluteUri), token);
                if (await Task.WhenAny(opens, Task.Delay(Apps.BeginMs, token)) == opens) await opens;
                // A new tab keeps the same window, so the title tells when it is there. A browser in front shows it fast,
                // and the next look waits for the page itself; a browser that starts or comes forward gets up to 2 s.
                var limit = inBrowser ? 300 : 2000;
                var waited = Stopwatch.StartNew();
                while (waited.ElapsedMilliseconds < limit)
                {
                    var now = desk.Foreground;
                    if (now != 0 && (now != was || desk.Title(now) != title)) break;
                    await Task.Delay(20, token);
                }
                // It can still fail, and nobody may hear that it is open then.
                if (await Task.WhenAny(opens, Task.Delay(Math.Max(0, 2000 - (int)waited.ElapsedMilliseconds), token)) != opens) throw new Miss($"{w.Site} is not open yet, Windows is still busy with it. It may still come, so do not open it again.");
                await opens;
                return w.Query.Length == 0 ? "opened " + w.Site : "searched " + w.Site;
            }
            case Step.Window w: return await ToWindow(j, w.N);
            case Step.Back b: return await GoBack(j, b.Id);
            case Step.Snap s: return await SnapTo(j, front, s.Where);
            case Step.Glide g: return await Glide(j, front, g.Down, g.ToEnd, own: shot is null);
        }
        return null;
    }

    /// <summary>
    /// UI Automation first where the Mac prefers its own actions: Invoke, Toggle, Select. Fields, rows and lists get a real
    /// click at the centre, so the cursor and selection land where a person would put them.
    /// </summary>
    private async Task<bool> Click(Job j, Item it, Step step, Front front)
    {
        var token = j.Token;
        NotBlocked(front);
        Gate(j, step, it.Target, null, front.Exe);
        var now = await Task.Run(() => desk.Now(it), token);
        if (now is null || !SameKind(now.Role, it.Target.Role) || now.Label != it.Target.Label) return false;
        await Quiet(j); Still(j, front);
        if (it.Target.Role is "button" or "window button" or "checkbox" or "radio" or "link" or "menuitem" or "menu" or "tab"
            && await Task.Run(() => desk.Press(it), token))
        {
            j.Acted();
            return true;
        }
        var (point, hit) = await Bare(it, now.Rect, front, token);
        await Quiet(j); Still(j, front);
        switch (hit)
        {
            case Screen.Hit.Clear:
                token.ThrowIfCancellationRequested(); Same(front);
                desk.Click(point, pass: j.Pass); Clicked = point; Pressed(point);
                break;
            case Screen.Hit.Covered:
                if (!await Task.Run(() => desk.Press(it), token)) throw new Miss($"“{Native.Prefix(it.Target.Label, 40)}” is covered by something.");
                break;
            default: throw new Miss("Another app covers that control.");
        }
        j.Acted();
        return true;
    }

    // ---- showing and timing ------------------------------------------------------------------------------------

    /// <summary>The log gets times only. What was said goes sealed to the <see cref="Memory"/>, never what was shown.</summary>
    private void Log(Job j)
    {
        Stamp(j, "done");
        took[j.Id] = j.Clock.Elapsed.TotalSeconds;
        var m = j.Mark;
        if (m.Ignored) Ends(j, "", null);
        if (!m.Ignored)
        {
            var end = m.Failed ? "failed" : m.Stopped ? "the owner stopped it" : m.Asked ? "you asked the owner" : "done";
            var done = new Done(j.Id, j.Newest, j.Home?.Name ?? "", j.Trail.ToList(), j.Question ?? (m.Said ? j.Line : null), end) { Unsure = j.Unsure, Loud = Loud(j), Failure = m.Told };
            done.Title = Titled(j.Home);
            Ends(j, end, done.Answer);
            // Eight times "scroll down" must not push out what "reply to him" is about.
            if (j.Passing && talk.Count > 0 && talk[^1].Done.Id == passing) talk.RemoveAt(talk.Count - 1);
            talk.Add((clock.ElapsedMilliseconds, j.Home, done));
            Remember(j, done);
            if (talk.Count > MostTalk) talk.RemoveAt(0);
            if (j.Passing) passing = j.Id; else Keep(j);
            if (end == "done") Tally = (Tally.Count + 1, Tally.Seconds + j.Clock.Elapsed.TotalSeconds);
        }
        if (Trail.On) Trail.Note("request ended", new { id = $"R{j.Id}", end = m.Ignored ? "was not for Onyx" : m.Failed ? "failed" : m.Stopped ? "stopped" : m.Asked ? "asked" : "done", ms = (int)j.Clock.Elapsed.TotalMilliseconds, steps = m.Steps, ai_first_ms = m.Brain is { } first ? (int)first : (int?)null });
        var row = new Dictionary<string, object?>
        {
            ["lane"] = m.Lane, ["why"] = m.Why, ["scan_ms"] = (int)m.Scan, ["steps"] = m.Steps, ["asked"] = m.Asked, ["failed"] = m.Failed,
            ["stopped_by_owner"] = m.Stopped, ["added"] = j.Added.Count, ["left_out"] = m.LeftOut, ["refused"] = m.Refused, ["open_mic"] = j.OpenMic, ["rounds"] = m.Rounds, ["wrong_name"] = m.Mismatched,
            ["total_ms"] = (int)j.Clock.Elapsed.TotalMilliseconds, ["ignored"] = m.Ignored, ["said"] = m.Said, ["read"] = m.Read,
            ["brain_first_ms"] = m.Brain is { } b ? (int)b : null, ["first_action_ms"] = m.First is { } f ? (int)f : null, ["platform"] = "windows",
            ["speech_ms"] = m.Speech is { } sp ? (int)sp : null, ["mic_tail_ms"] = m.Tail is { } tl ? (int)tl : null,
            ["settle_ms"] = (int)m.Settle, ["settles"] = m.Settles, ["checks"] = m.Checks, ["pictures"] = j.Looks,
            ["floor_wait_ms"] = j.FloorWait, ["floor_ms"] = j.FloorHeld, ["borrows"] = j.Borrows, ["collisions"] = j.Collisions, ["session_wait_ms"] = j.SessionWait,
            ["windows_ms"] = j.WindowsMs, ["text_asked"] = j.TextAsked, ["text_given"] = j.TextGiven, ["type_chars"] = j.TypeChars, ["say_chars"] = j.SayChars,
        };
        foreach (var (name, value) in Clock(j)) row[name] = value;
        row["near"] = j.Near.ToString().ToLowerInvariant();
        row["local"] = j.Local;
        try
        {
            Directory.CreateDirectory(AppLog.Folder);
            File.AppendAllText(Path.Combine(AppLog.Folder, "timings.jsonl"), JsonSerializer.Serialize(row) + "\n");
        }
        catch (Exception e) { Native.Log("log", e); }
    }

    private void Show(Job j, string text)
    {
        // A stopped request has nothing more to say, and a waiting question must stay readable.
        if (j.Ended) return;
        j.Line = text;
        Follows(j, text);
        // From two jobs on each has its line, and what was said besides stays.
        if (!j.Short && Rows().Count > 1) { if (hide is null && Question is null && !Listening) (Status, Visible) = ("", true); Draw(); return; }
        if (Question is not null || Listening) return;
        hide?.Cancel(); hide = null;
        Status = text; Visible = true;
        Draw();
    }

    /// <summary>How long a text stays on the pill: long enough to read it, and at least 2 s.</summary>
    internal static int ReadMs(string text) => Math.Max(2000, 1000 + 400 * text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);

    /// <summary>A word of its own to the owner, that no request asked for. It is spoken too.</summary>
    public void Say(string text) { Finish(text); Told?.Invoke(Tell.Answer, text); }

    /// <param name="failed"><see cref="Failed"/>.</param>
    public void Finish(string text, bool longer = false, bool failed = false)
    {
        // A waiting question must stay readable until it is answered.
        if (Question is not null) return;
        hide?.Cancel(); hide = null;
        Status = text; Visible = true; Failed = failed; Repeats = null;
        Phase = Running ? Phase.Acting : Phase.Idle;
        var mine = hide = new CancellationTokenSource();
        Draw();
        _ = Task.Delay(longer ? Math.Max(9000, ReadMs(text)) : ReadMs(text), mine.Token).ContinueWith(t =>
        {
            if (t.IsCanceled || Listening || Question is not null) return;
            hide = null;
            Calm();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}
