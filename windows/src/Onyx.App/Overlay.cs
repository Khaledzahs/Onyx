using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>What a job does right now, as the bar says it. <c>Hands</c>: it uses the keyboard, the mouse or the front window. <c>Pause</c>: it could go on, but the owner is typing.</summary>
internal enum Doing { Thinking, Working, Hands, Pause, Waiting, NeedsYou, Done }

/// <summary>One job on the bar.</summary>
/// <param name="Label">Its short name, such as "Sheet".</param>
/// <param name="Note">How far it is ("3 of 9 sent"), or what it waits for.</param>
internal sealed record JobLine(string Label, Doing Doing, string Note = "")
{
    public string Says
    {
        get
        {
            var state = Doing switch
            {
                Doing.Thinking => "thinking", Doing.Done => "done", Doing.Pause => "waiting for a pause",
                Doing.Waiting => "waiting", Doing.NeedsYou => "needs you", _ => "working",
            };
            // "3 of 9 sent" says by itself that it works. What a job waits for does not say that it waits.
            return Note.Length == 0 ? state : Doing is Doing.Pause or Doing.Waiting or Doing.NeedsYou ? $"{state}: {Note}" : Note;
        }
    }
}

internal sealed partial class Engine
{
    /// <summary>
    /// The jobs in the order they were spoken, once there are two or more. Then <see cref="Status"/> is only what is said besides them:
    /// the question, the owner's words, a result, or nothing.
    /// </summary>
    public IReadOnlyList<JobLine> Lines { get; internal set; } = Array.Empty<JobLine>();
    /// <summary>The status is a text for the owner (<see cref="Finish"/>), not the step that runs.</summary>
    public bool Says => Visible && hide is not null;

    /// <summary>A request that failed, and all that is needed to run it once more.</summary>
    /// <param name="Shown">The text that says it failed.</param>
    internal sealed record Failure(string Shown, string Words, bool OpenMic, string? Heard);
    /// <summary>Null: nothing failed, or a second time could send, pay or delete twice.</summary>
    public Failure? Repeats { get; private set; }
    /// <summary>The same words again, with the same doubt about who said them.</summary>
    public void Repeat()
    {
        if (Running || Repeats is not { } again) return;
        Repeats = null;
        Handle(again.Words, again.OpenMic, again.Heard);
    }

    private sealed partial class Job
    {
        /// <summary>A step was tried that must not happen twice, whether it worked or not.</summary>
        public bool Risked;
    }

    /// <summary>Going somewhere and scrolling. A site is only its front page or a search (<see cref="Sites.Url"/>), never a link that agrees to something.</summary>
    private static bool Twice(Step step) => step is Step.Open or Step.Web or Step.Window or Step.Back or Step.Scroll or Step.Glide;

    /// <summary>It did nothing that counts, and its words alone are the whole request: no answer to a question, no part of another one, nothing said on top.</summary>
    private static bool Untouched(Job j) => !j.Risked && !j.Ruled && !j.Posted && !j.Unconfirmed && !j.SendAll && j.WroteAt == 0 && j.Out.Count == 0 && j.Added.Count == 0 && j.Text == j.Sentence
        && j is { Went: null, List: null, From: null, Asked: null, Granted: null } && !j.Mark.Path.Contains("picture");

    private readonly Dictionary<int, double> took = new();
    /// <summary>The seconds from the words to the end of the request in <see cref="History"/> with this number.</summary>
    public double? Took(int id) => took.TryGetValue(id, out var seconds) ? seconds : null;
}

/// <summary>
/// Decides what is shown where. What the owner says, and what is said to them (a question, an answer, a result, a failure), stands large in the
/// middle of the screen they work on (<see cref="Stage"/>). What Onyx only does stands in a bar at the bottom, out of the way of the app it
/// works in (<see cref="Bar"/>). A text in the middle goes down to the bar as soon as the owner types or works on beside it.
/// </summary>
internal sealed class Overlay
{
    /// <summary>The words they said stay for this long at least, so that a quick step does not tear them away. The middle never goes and comes faster than that.</summary>
    private const int HeardMs = 900;
    /// <summary>A failure with a button stays long enough to read it, decide and get there.</summary>
    private const int RetryMs = 10_000;
    /// <summary>A plan can take longer than anybody looks at their own words. And how long a question waits in the middle, as long as the microphone waits for the answer.</summary>
    private const int ThinkMs = 5000, AskedMs = (int)(OpenMic.AnswerSeconds * 1000);
    /// <summary>After its voice the words stay a moment. Who typed so shortly ago is still typing.</summary>
    private const int AfterMs = 700, TypingMs = 1500;
    /// <summary>One picture of the orb, and every how many of them the rest is looked at. A sheet of its own size and a small orb cost little at this rate.</summary>
    private const int FrameMs = 33, LookEvery = 3;
    /// <summary>The small sphere of hands-free waits for hours. As slowly as it turns and breathes, nobody sees that it has fewer pictures.</summary>
    private const int WaitMs = 160;
    /// <summary>From here on a sound moves it, and it gets as many pictures as the others.</summary>
    private const double Sounds = 0.08;
    /// <summary>More of the owner's own words than this do not help them. The newest stay.</summary>
    private const int MostHeard = 60;

    public Stage Stage { get; } = new();
    public Bar Bar { get; } = new();
    /// <summary>Takes the clicks of "Try again". Null until there was one.</summary>
    internal Press? Press { get; private set; }
    /// <summary>Takes the click on the owner's own words, which opens them for a change while the request runs.</summary>
    internal Press? Words { get; private set; }
    public Action Change { get; set; } = () => { };
    /// <summary><see cref="Voice.Texts"/>.</summary>
    public Func<IReadOnlyList<string>> Saying { get; set; } = () => Array.Empty<string>();
    /// <summary>How loud its voice is at this moment, 0 to 1.</summary>
    public Func<double> Loudness { get; set; } = () => 0;
    /// <summary>How much of the text that is spoken was heard already, 0 to 1. Null: nothing sounds yet.</summary>
    public Func<double?> Told { get; set; } = () => null;
    /// <summary>How loud the microphone hears the owner, 0 to 1.</summary>
    private volatile float heard;
    public double Heard => heard;
    /// <summary>The control room is in front and says it all, so nothing lies over it.</summary>
    public Func<bool> Elsewhere { get; set; } = () => false;
    /// <summary>What the owner's hands did since then (<see cref="Hands.Since"/>), on <see cref="Clock"/>.</summary>
    public Func<long, His> Did { get; set; } = _ => His.None;
    /// <summary>The box to type a request in stands in the middle.</summary>
    public Func<bool> Typing { get; set; } = () => false;
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;
    /// <summary>Has a screen reader say a question, an answer or a failure. Neither sheet ever has the focus, so nothing else would.</summary>
    internal Action<string> Announce { get; set; }

    /// <summary>What is said now, or was a moment ago.</summary>
    /// <param name="Heard">The owner said it.</param>
    /// <param name="Request">The newest request at that time.</param>
    /// <param name="Until">It stays that long, whatever Onyx does meanwhile.</param>
    /// <param name="Aside">The owner works on beside it, so it stands in the bar.</param>
    private sealed record Text(string Words, Face Face, bool Heard, int Request, long Since, long Until, bool Aside);
    private Text? now;
    private (Tell Kind, string Words)? told;
    /// <summary>The step that ran last, and a text whose time in the middle is over.</summary>
    private string? step, spent;
    private Engine? followed;
    private string? with;
    /// <summary>The monitor while a request runs, so nothing jumps between screens in the middle of it.</summary>
    private nint? locked;
    private readonly DispatcherTimer frames = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(FrameMs) };
    private readonly System.Diagnostics.Stopwatch running = System.Diagnostics.Stopwatch.StartNew();
    private int frame;
    /// <summary>It speaks, words are coming or a sheet grows, picture by picture of the screen. An orb that only turns needs half as many.</summary>
    private bool coming;
    /// <summary><see cref="Show"/> will look at the engine in a moment.</summary>
    private bool due;
    /// <summary>All that the sheets say now.</summary>
    private (string? Middle, Face, string? Bar, Face, string Jobs, string? OpenMic, bool Retry) shown;
    private (bool Middle, bool Bar) up;
    private bool away;

    public Overlay()
    {
        Announce = words => (UIElementAutomationPeer.FromElement(Stage) ?? UIElementAutomationPeer.CreatePeerForElement(Stage))?
            .RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, words, "onyx");
        frames.Tick += (_, _) =>
        {
            var open = Waits();
            if (!open) Move();
            if (Bar.Open.IsVisible) Bar.Open.Move(running.Elapsed.TotalSeconds, null, heard);
            // With nothing said there is nothing whose time can be over.
            if (!open && ++frame % LookEvery == 0 && followed is { } e) Refresh(e, again: true); else Pace();
        };
    }

    /// <param name="openMic"><see cref="Main.OpenMicStatus"/>.</param>
    public void Show(Engine e, string? openMic = null)
    {
        Follow(e);
        with = openMic;
        if (due) return;
        due = true;
        // Once for all that changes in one go, and before the next picture: the last step often is over as soon as it was named.
        Stage.Dispatcher.BeginInvoke(DispatcherPriority.Render, () => { due = false; Refresh(e); });
    }

    internal void Follow(Engine e)
    {
        if (followed == e) return;
        followed = e;
        e.Told += (kind, words) => { if (e.MegaSays) words = Engine.OfMega + words; told = (kind, words); Announce(words); };
    }

    /// <param name="again">Nobody told of a change: only what the time brings counts.</param>
    private void Refresh(Engine e, bool again = false)
    {
        var was = shown;
        var (middle, bar) = Draw(e, with);
        if (Elsewhere()) { away = true; middle = bar = false; }
        // What it kept to itself is shown now, though nothing about it changed.
        else if (away) { away = again = false; }
        if (!again || was != shown)
        {
            if (!e.Running) locked = null;
            var screen = middle || bar ? locked ?? ScreenFor(e) : 0;
            if (e.Running && (middle || bar)) locked = screen;
            // Its scale can have changed since.
            var area = screen == 0 ? default : AreaOn(screen);
            Bar.Show(bar, area);
            Stage.BarRoom = bar ? Bar.High : 0;
            Stage.Show(middle, area);
            Come(null, EventArgs.Empty);
        }
        // Each time, for a bar that grows takes its button along.
        if (shown.Retry && (middle || bar)) (Press ??= new(() => followed?.Repeat())).Over(middle ? Stage.Retry : Bar.Retry); else Press?.Over(null);
        if (middle && now is { Heard: true } && e.Running && !e.Listening) (Words ??= new(() => Change(), "Change these words")).Over(Stage.Words); else Words?.Over(null);
        Pace();
    }

    /// <summary>Nothing that is said shows, so at most the small sphere moves.</summary>
    private bool Waits() => !Stage.IsVisible && !Bar.Orb.IsVisible;

    /// <summary>As many pictures as there is something to see, and none when all stands still.</summary>
    private void Pace()
    {
        var (open, every) = (Bar.Open, FrameMs);
        if (Waits())
        {
            var fast = open.Stirs || (open.Face == Face.Hears && heard > Sounds);
            frames.IsEnabled = open.IsVisible && Look.Motion() && (fast || open.Face == Face.Hears);
            every = fast ? FrameMs : WaitMs;
        }
        else frames.IsEnabled = true;
        // A timer begins to wait anew when it is told.
        if (frames.Interval.Milliseconds != every) frames.Interval = TimeSpan.FromMilliseconds(every);
    }

    private void Move()
    {
        if (!Look.Motion()) { Come(null, EventArgs.Empty); return; }
        var at = running.Elapsed.TotalSeconds;
        var loud = now is { } n && Saying() is [var first, ..] && Is(n, first) ? Loudness() : (double?)null;
        if (Stage.IsVisible) Stage.Move(at, loud, heard);
        if (Bar.IsVisible) Bar.Orb.Move(at, now is { Aside: true } ? loud : null, heard);
    }

    /// <summary>The next picture of what grows and of the words that are written. It ends itself when all is there.</summary>
    private void Come(object? sender, EventArgs e)
    {
        // While it speaks the sphere moves as fast as the screen shows it.
        if (coming && Look.Motion()) Move();
        var all = Saying();
        var spoken = now is { } n && all.Any(said => Is(n, said));
        var at = running.Elapsed.TotalSeconds;
        var goes = (Stage.IsVisible && Stage.Come(at, spoken, spoken && Is(now!, all[0]) ? Told() : null)) | (Bar.IsVisible && Bar.Widen(at)) | (spoken && Look.Motion() && (Stage.IsVisible || Bar.IsVisible));
        if (goes == coming) return;
        coming = goes;
        if (goes) System.Windows.Media.CompositionTarget.Rendering += Come; else System.Windows.Media.CompositionTarget.Rendering -= Come;
    }

    /// <summary>A piece of sound from the microphone. From any thread.</summary>
    public void Hears(float[] sound)
    {
        double sum = 0;
        foreach (var v in sound) sum += v * v;
        // From a quiet room to a voice close by, in decibels, as the ear hears it.
        heard = sound.Length == 0 ? 0 : (float)Math.Clamp((10 * Math.Log10(sum / sound.Length + 1e-9) + 52) / 34, 0, 1);
    }

    /// <summary>Puts what the engine says on the two sheets, and tells which of them have something to show.</summary>
    internal (bool Middle, bool Bar) Draw(Engine e, string? openMic)
    {
        var time = Clock();
        now = Next(e, time);
        // With one job the bar says what that job does.
        var lines = e.Lines.Count > 1 ? e.Lines.Take(Bar.MostRows).ToList() : new();
        var middle = now is { Aside: false };
        var (words, face) = now is { Aside: true } ? (now.Words, now.Face)
            : e.Visible && e.Status.Length > 0 && e.Status != now?.Words && !Hearing(e) ? (e.Status, Of(e)) : (null, Face.Works);
        var all = (middle ? now!.Words : null, middle ? now!.Face : default, words, face, string.Join('\n', lines.Select(l => $"{l.Label} {l.Doing} {l.Says}")), openMic, now is { Face: Face.Wrong } failed && !e.Running && e.Repeats?.Shown == failed.Words);
        if (all == shown) return up;
        shown = all;
        if (middle) Stage.Say(now!.Words, now.Face, now.Heard, shown.Retry);
        return up = (middle, Bar.Say(words, face, lines, openMic, beside: middle, shown.Retry && !middle));
    }

    /// <summary>The owner is speaking.</summary>
    private static bool Hearing(Engine e) => e.Running ? e.Listening : e.Visible && e.Phase == Phase.Listening;

    private static Face Of(Engine e) => Hearing(e) ? Face.Hears : e.Phase == Phase.Asking || Asks(e.Status) ? Face.Asks
        : e.Says ? e.Failed ? Face.Wrong : Face.Did : e.Running || e.Phase is Phase.Thinking or Phase.Acting ? Face.Works : e.Failed ? Face.Wrong : Face.Did;
    /// <summary>"Say that again?" is as much a question as the AI's own.</summary>
    private static bool Asks(string words) => words.EndsWith('?') || words.EndsWith('؟');

    /// <summary>What is said now: something new, or the text before for as long as it has to stay.</summary>
    private Text? Next(Engine e, long time)
    {
        var heard = Hearing(e);
        (string Words, Face Face, bool Heard, int Ms)? news = null;
        if (heard) { news = (Newest(e.Status), Face.Hears, true, HeardMs); spent = null; }
        else if (told is { } t && !Spoken.Bare(t.Words))
        {
            spent = null;
            // With other jobs at work the status says of which one it is.
            var words = e.Says && e.Status.EndsWith(t.Words, StringComparison.Ordinal) ? e.Status : t.Words;
            news = (words, t.Kind == Tell.Failure || (e.Says && e.Failed) ? Face.Wrong : t.Kind == Tell.Question || Asks(words) ? Face.Asks : Face.Did, false, words == e.Question ? Waits(e) : Engine.ReadMs(words));
        }
        else if (e.Question is { } q) news = (q, Face.Asks, false, Waits(e));
        // What it did last is no news: it stands in the bar already.
        else if (e.Says) { if (e.Failed || (e.Status != step && !Spoken.Bare(e.Status))) news = (e.Status, Of(e), false, Engine.ReadMs(e.Status)); }
        // Their words stay while it thinks about them. The final ones can differ a little from the ones it heard on the way.
        else if (now is { Heard: true } mine && e.Visible && e.Lines.Count == 0 && e.Phase is Phase.Idle or Phase.Listening or Phase.Thinking && time - mine.Since < ThinkMs)
            news = (e.Running ? Newest(e.Status) : mine.Words == Stage.Listening ? e.Status : mine.Words, Face.Works, true, HeardMs);
        told = null;
        if (news is { } bad && e.Repeats?.Shown == bad.Words) news = bad with { Ms = Math.Max(bad.Ms, RetryMs) };
        if (news?.Words != spent) spent = null;
        if (!e.Says && !heard) step = e.Running && e.Visible ? e.Status : null;

        if (news is { } n && n.Words != spent && n.Words.Length > 0)
        {
            var same = now is { } old && old.Words == n.Words && old.Heard == n.Heard;
            now = same ? now! with { Face = n.Face } : new Text(n.Words, n.Face, n.Heard, e.Requests, time, time + n.Ms, now is { Aside: true, Heard: true } && n.Heard);
        }
        // They let the key go without a word.
        else if (now is { Heard: true, Words: Stage.Listening } && !e.Visible) return null;
        if (now is not { } it) return null;
        if (Saying().Any(said => Is(it, said))) it = it with { Until = Math.Max(it.Until, time + AfterMs) };
        // They typed the next request, so they have read it.
        else if (!it.Heard && e.Running && e.Visible && e.Requests != it.Request && e.Lines.Count <= 1 && news is null) return null;
        // Clicks before it came were no answer to it. For their own words only typing counts: people click where they want something and say it.
        var hands = Did(time - TypingMs) & (His.Key | His.Enter);
        if (!it.Heard) hands |= Did(it.Since) & (His.Key | His.Enter | His.Click);
        if (hands != His.None || Typing()) it = it with { Aside = true };
        // Its own words may stay for as long as the engine shows them, a question only for its time.
        var wanted = news?.Words == it.Words && news.Value.Words != spent && it.Words != e.Question;
        if (wanted || time < it.Until) return it;
        spent = it.Heard ? null : it.Words;
        return null;
    }

    /// <summary>That is what the voice says. What is shown can have the name of its job before it.</summary>
    private static bool Is(Text shown, string said) => !shown.Heard && shown.Words.EndsWith(said, StringComparison.Ordinal);

    /// <summary>With other jobs at work a question must not cover them for long.</summary>
    private static int Waits(Engine e) => e.Running ? Engine.ReadMs(e.Question!) : AskedMs;

    private static string Newest(string words)
    {
        var all = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return all.Length <= MostHeard ? words : "… " + string.Join(' ', all[^(MostHeard - 10)..]);
    }

    /// <summary>The screen of the app being worked on: the front app, else the last app, else the one under the pointer.</summary>
    private static nint ScreenFor(Engine e)
    {
        var target = GetForegroundWindow();
        if (target == 0 || Pid(target) == Environment.ProcessId || Front.IsShell(target)) target = e.LastApp;
        return ScreenOf(target);
    }

    private static nint ScreenOf(nint target)
    {
        if (target != 0 && IsWindow(target)) return MonitorFromWindow(target, MONITOR_DEFAULTTONEAREST);
        GetCursorPos(out var p);
        return MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST);
    }

    /// <summary>The screen this window is on, or the one under the pointer when it is gone.</summary>
    internal static (RECT Work, uint Dpi) AreaOf(nint target) => AreaOn(ScreenOf(target));

    /// <summary>Its room without the taskbar, and its scale. A screen that was pulled out is the one under the pointer.</summary>
    internal static (RECT Work, uint Dpi) AreaOn(nint mon)
    {
        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        var work = GetMonitorInfoW(mon, ref info) || GetMonitorInfoW(mon = ScreenOf(0), ref info) ? info.rcWork : new RECT { Right = 1280, Bottom = 800 };
        uint dpi = 96;
        try { if (GetDpiForMonitor(mon, MDT_EFFECTIVE_DPI, out var x, out _) == 0 && x > 0) dpi = x; } catch (Exception ex) { Log("dpi", ex); }
        return (work, dpi);
    }
}
