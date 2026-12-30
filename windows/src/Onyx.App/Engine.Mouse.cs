using System.Diagnostics;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>Dragging, drawing, hovering, other clicks, sideways scrolling and tables: the steps of MouseSteps.cs.</summary>
internal sealed partial class Engine
{
    /// <summary>The steps <see cref="Hand"/> does.</summary>
    private static bool ByHand(Step step) => step is Step.Drag or Step.Draw or Step.Hover or Step.Fill or Step.Fresh or Step.Bad
        or Step.Click { With: not null } or Step.Point { With: not null } or Step.Scroll { Sideways: true } or Step.Scroll { At: not null };

    /// <summary>The numbers of the list a step uses.</summary>
    private static IEnumerable<int> Numbers(Step step) => new[]
    {
        step switch { Step.Click c => c.N, Step.Type t => t.N, Step.Hover h => h.At.N, Step.Scroll s => s.At?.N, Step.Drag d => d.From.N, _ => null },
        (step as Step.Drag)?.To.N,
    }.OfType<int>();

    private Local? Handy(string text, string front) => Windowed(text) ?? Tuned(text) ?? MouseTalk.Match(text, app => desk.Find(app) is { Exact: true }, front);

    private sealed partial class Job
    {
        /// <summary>For the log: the kind of command that ran without the AI, or what kept it from that.</summary>
        public string Local = "none";
    }

    /// <summary>What needs no AI, for the program in front.</summary>
    private Local? Known(Job j, string front)
    {
        var now = clock.Elapsed.TotalSeconds;
        var hit = Handy(j.Text, front);
        if (hit is not null) router.Knew(hit, now);
        else hit = router.Match(j.Text, now);
        if (Router.Inside(hit, front)) { j.Local = "inside"; return null; }
        hit ??= ByItself(j);
        if (hit is null && Alone(j.Text) is not null) j.Local = j.Near == Nearby.Quiet ? "unsure" : "near";
        if (hit is not null) j.Local = hit switch { Local.Steps => "steps", Local.ClickPointer => "pointer", Local.ClickLabel => "click", Local.Stop => "stop", Clip => "clip", _ => "now" };
        return hit;
    }

    private Local? Alone(string text) => Router.Alone(text, app => desk.Find(app) is { Exact: true });

    /// <summary>The same, where this request may have it done.</summary>
    private Local? ByItself(Job j) => j.Near == Nearby.Quiet && Alone(j.Text) is { } alone && !(j.Unsure && ForOwner(alone)) ? alone : null;

    /// <summary>Of <see cref="Router.Alone"/> only bringing up an app is done for a voice without the name, and the time is told: whoever asked, it does no harm.</summary>
    private static bool ForOwner(Local alone) => alone is not (Local.Now or Local.Steps { Items: [Step.Open] });

    /// <summary>A press and a release on one of these is a click.</summary>
    internal static bool Clickable(string role) => role is "button" or "window button" or "link" or "menu" or "menuitem" or "tab" or "checkbox" or "radio" or "popup";

    /// <summary>What a list holds, such as a file or a mail. A press that moves takes it along.</summary>
    private static bool Carried(string role) => role is "listitem" or "row" or "treeitem";

    /// <summary>Where and when Onyx last pressed the left button.</summary>
    private (PointD At, long Ms)? pressed;
    private void Pressed(PointD at) => pressed = (at, clock.ElapsedMilliseconds);

    /// <summary>Waits until a press at this place is no longer the second one of a double click, which opens a file instead of moving it.</summary>
    private async Task Single(PointD at, CancellationToken token)
    {
        var (ms, far) = desk.Twice;
        if (pressed is not { } p || Math.Abs(p.At.X - at.X) > far || Math.Abs(p.At.Y - at.Y) > far) return;
        var left = p.Ms + ms + 20 - clock.ElapsedMilliseconds;
        if (left > 0) await Task.Delay((int)left, token);
    }

    /// <summary>Right before a step takes the pointer to a place. Where the owner points already, it still shows what they mean.</summary>
    private void Taking(PointD to) { if (to != desk.Pointer) Clicked = to; }

    /// <summary>
    /// What a step does to the pictures. Anything can move what a picture shows, so <see cref="Job.Picture"/> is only for the step right after it
    /// (<see cref="Hand"/> and the click in a picture drop it). A hover moves nothing, so it leaves the picture to the next step.
    /// <see cref="Job.Canvas"/> is the same picture for drawing. It lasts for the plan: picking a colour and drawing change the canvas, but
    /// do not move it.
    /// </summary>
    private static void Fade(Job j, Step step)
    {
        if (step is not (Step.Point or Step.Drag or Step.Hover or Step.Scroll { At: not null })) j.Picture = null;
        if (step is Step.Open or Step.Web or Step.Scroll or Step.Glide or Step.Window or Step.Back or Step.Snap or Step.Notifications or Step.Fresh) j.Canvas = null;
    }

    private static string DescribeHand(Step step) => step switch
    {
        Step.Drag => "Dragging",
        Step.Draw => "Drawing",
        Step.Fill => "Filling in the table",
        Step.Fresh f => "Opening " + f.App,
        _ => "",
    };

    private async Task<string?> Hand(Job j, Step step, Shot? shot, Front front)
    {
        var token = j.Token;
        if (step is Step.Bad bad) throw new Miss(bad.Why);
        NotBlocked(front);
        var picture = j.Picture;
        if (step is not Step.Hover) j.Picture = null;
        switch (step)
        {
            case Step.Click c:
            {
                // No number: where the pointer is.
                if (await Aim(j, c.N == 0 ? default : new Spot(c.N), shot, front, null) is not { } at) return null;
                return await Tapped(j, step, c.With!, at.At, at.There, at.There?.Label ?? "", front, own: shot is null);
            }
            case Step.Point p:
            {
                var at = await Aim(j, new Spot(null, p.X, p.Y), shot, front, picture);
                return await Tapped(j, step, p.With!, at!.Value.At, at.Value.There, p.Name, front, own: shot is null);
            }
            case Step.Hover h:
            {
                if (await Aim(j, h.At, shot, front, picture) is not { } at) return null;
                await desk.Free(token);
                if (shot is not null) await Quiet(j);
                Still(j, front, own: shot is null);
                Taking(at.At);
                // Two moves, so an app also hears of a pointer that was there already.
                desk.Move(at.At with { X = at.At.X - 1 }); desk.Move(at.At);
                j.Acted();
                // Menus open after 400 ms and tooltips after 500, both longer than the look after this waits.
                await Task.Delay(600, token);
                return "moved the pointer over " + Prompt.Quote(at.There?.Label ?? "that place", 50);
            }
            case Step.Scroll s:
            {
                var area = shot?.Window ?? desk.Frame(front.Hwnd);
                var itself = true;
                PointD? where = null;
                if (s.At is { } spot)
                {
                    if (await Aim(j, spot, shot, front, picture, scrolls: true) is not { } at) return null;
                    area = new RectD(at.At.X - 1, at.At.Y - 1, 2, 2);
                    itself = spot.N is null || at.There is not null;
                    where = at.At;
                }
                var before = await Task.Run(() => desk.Layout(front, where), token);
                if (shot is not null) await Quiet(j);
                Still(j, front, own: shot is null);
                j.Acted();
                await (s.Sideways ? desk.Sideways(s.Lines, area, token, j.Pass) : desk.Scroll(s.Lines, area, token, j.Pass));
                var did = s.Sideways ? $"scrolled {(s.Lines > 0 ? "right" : "left")} {Math.Abs(s.Lines)}" : $"scrolled {s.Lines}";
                if (before is null) return did;
                await Task.Delay(180, token);
                return Settling.Steady(await Task.Run(() => desk.Layout(front, where), token), before) ? did + (itself ? ", but nothing moved: that is its end" : ", but nothing moved: something else lies there") : did;
            }
            case Step.Drag d:
            {
                if (await Aim(j, d.From, shot, front, picture) is not { } from || await Aim(j, d.To, shot, front, picture, anywhere: true) is not { } to) return null;
                // Inside one control, such as a text to select from, nothing is dropped on it.
                Settle(j, Safety.CheckDrag(d.What, to.There is { } under && !under.Rect.Contains(from.At) ? under.Label : "", j.Words), front.Exe);
                foreach (var (on, other) in new[] { (from.There, to.At), (to.There, from.At) })
                {
                    if (on is null || !on.Rect.Contains(other)) continue;
                    if (Clickable(on.Role)) throw new Miss($"That starts and ends on the {on.Role} {Prompt.Quote(on.Label, 40)}, which clicks it. Use click if you mean that");
                    // The words on a button can be a control of their own. A longer text is one to select from.
                    if (on.Role == "text" && on.Label.Length <= 40) Gate(j, new Step.Click(0), on, null, front.Exe);
                }
                var moves = MousePath.Drag(from.At, to.At, desk.Slop) ?? throw new Miss("That is too far for one drag.");
                // Cut short, it lets go where it began, so half a drag drops nothing on what lies between. On a button such as Pay that is a click, so there it is the first place next to it.
                var pays = from.There is { } start && !start.Rect.Contains(to.At) && (Clickable(start.Role) || start.Role == "text") && Safety.Check(new Step.Click(0), start, null, front.Exe) is not Verdict.Allow;
                await Stroke(j, front, moves, back: moves.First(m => !pays || !from.There!.Rect.Contains(m.At)).At, rest: 50);
                return "dragged " + Prompt.Quote(d.What, 50);
            }
            case Step.Draw d:
            {
                if (j.Canvas is not { } canvas) throw new Miss("Drawing needs a new picture. Use see first.");
                var line = MousePath.Outline(d);
                if (line.Any(p => canvas.Place((int)Math.Round(p.X), (int)Math.Round(p.Y)) is null)) throw new Miss("That stroke reaches past the picture. Make it smaller.");
                var at = await Aim(j, new Spot(null, (int)Math.Round(line[0].X), (int)Math.Round(line[0].Y)), shot, front, canvas, drawing: true);
                // A place on a file can be its picture or its name, so the list counts too.
                var on = shot?.Items.FirstOrDefault(i => Carried(i.Target.Role) && i.Target.Rect.Contains(at!.Value.At))?.Target ?? at!.Value.There;
                if (on is not null && (Clickable(on.Role) || Carried(on.Role) || on.Role is "field" or "search" or "password" or "slider"))
                    throw new Miss($"The stroke starts on the {on.Role} {Prompt.Quote(on.Label, 40)}, not on the canvas.");
                var a = canvas.Area;
                PointD OnScreen(PointD p) => new(a.MinX + (p.X + 0.5) * a.Width / canvas.Width, a.MinY + (p.Y + 0.5) * a.Height / canvas.Height);
                var path = line.Select(OnScreen).ToList();
                // A card on a board can look like a canvas. The end tells when it would be thrown away.
                if (await Task.Run(() => desk.Under(path[^1], front), token) is { } end && end != at!.Value.There) Settle(j, Safety.CheckDrag("the stroke", end.Label, j.Words), front.Exe);
                await Stroke(j, front, MousePath.Draw(path, MousePath.Curved(d)) ?? throw new Miss("That stroke is too long. Split it into several."));
                return $"drew a {d.Shape}";
            }
            case Step.Fill f: return await Fill(j, f.Text, front);
            case Step.Fresh n: return await Fresh(j, n.App);
        }
        return null;
    }

    /// <summary>
    /// Where a spot is on the desktop, and what is there (null when something else lies on it), after the checks a click and a point get. Null: that control changed, so a new
    /// look is needed.
    /// </summary>
    /// <param name="anywhere">The place may be in another window: the end of a drag.</param>
    /// <param name="drawing">What shows there may have changed, because we drew on it.</param>
    /// <param name="scrolls">Only the wheel turns there: a list may go on beyond its window, and what lies on it in the same window scrolls with it.</param>
    private async Task<(PointD At, Target? There)?> Aim(Job j, Spot spot, Shot? shot, Front front, Glimpse? picture, bool anywhere = false, bool drawing = false, bool scrolls = false)
    {
        var token = j.Token;
        if (spot.N is { } n)
        {
            var it = shot is not null && n <= shot.Items.Count ? shot.Items[n - 1] : throw new Miss("That control is not on the list.");
            var now = await Task.Run(() => desk.Now(it), token);
            if (now is null || !SameKind(now.Role, it.Target.Role) || now.Label != it.Target.Label) return null;
            var r = now.Rect;
            if (scrolls && desk.Frame(front.Hwnd) is var f && Math.Min(r.MaxX, f.MaxX) - Math.Max(r.X, f.X) is > 0 and var wide && Math.Min(r.MaxY, f.MaxY) - Math.Max(r.Y, f.Y) is > 0 and var high)
                r = new(Math.Max(r.X, f.X), Math.Max(r.Y, f.Y), wide, high);
            var middle = new PointD(r.X + r.Width / 2, r.Y + r.Height / 2);
            var hit = await Task.Run(() => desk.HitTest(it, middle, front), token) is var found && found == Screen.Hit.Inside ? Screen.Hit.Clear : found;
            if (hit != Screen.Hit.Clear && !(scrolls && hit == Screen.Hit.Covered && desk.Owner(middle) is { } top && front.Same(top))) throw new Miss($"“{Native.Prefix(now.Label, 40)}” is covered by something.");
            return (middle, hit == Screen.Hit.Clear ? now : null);
        }
        if (spot.X is not { } x || spot.Y is not { } y)
        {
            var here = desk.Pointer;
            return (here, await Task.Run(() => desk.Under(here, front), token));
        }
        if (picture?.Place(x, y) is not { } place) throw new Miss("That place needs a new picture. Use see first.");
        // The same window must still show there, where it was when the picture was taken.
        var seen = Place.Top(place, j.Seen);
        if (Place.Top(place, await Task.Run(desk.Windows, token)) != seen) throw new Miss("The windows changed since the picture. Use see again.");
        var owner = desk.Owner(place);
        // No owner: a window of Onyx itself.
        if (owner is null || (!anywhere && (seen is null || !front.Same(owner)))) throw new Miss("Another app covers that place. Bring its window to the front first.");
        if (!drawing && !await Unchanged(j, picture, place)) throw new Miss("What shows there changed since the picture. Use see again.");
        return (place, await Task.Run(() => desk.Under(place, owner), token));
    }

    private async Task<string?> Tapped(Job j, Step step, Tap with, PointD at, Target? there, string name, Front front, bool own)
    {
        Gate(j, step, there, null, front.Exe);
        // What is checked before a send is checked at the plain click, and no Send button needs another kind. A link opens in a tab that way.
        if (j.Mark.Lane != "instant" && with.Button != "right" && !(there?.Role == "link" && (with.Button == "middle" || with.Keys.Contains("ctrl"))) && Safety.Check(step, there, null, front.Exe) is Verdict.Needs { Act: Act.Send })
            throw new Miss("That sends: use a plain click");
        if (j.Mark.Lane != "instant" && with.Button != "right" && await Unsure(j, front, there)) throw new Miss(LeaveIt) { Rule = true };
        await desk.Free(j.Token);
        if (!own) await Quiet(j);
        Still(j, front, own);
        Taking(at);
        desk.Tap(at, with, j.Pass);
        if (with.Button == "left") Pressed(at);
        j.Acted();
        var how = with.Button != "left" ? with.Button + "-" : with.Count == 2 ? "double-" : with.Count == 3 ? "triple-" : "";
        return $"{(with.Held.Length == 0 ? "" : with.Held + "+")}{how}clicked {Prompt.Quote(name, 50)}";
    }

    /// <summary>
    /// One press along <paramref name="moves"/>. The button comes up again whatever happens: at the end, on Escape or stop, when another
    /// app comes to the front, and when a move fails. Moves run on a worker thread, so the UI thread stays free to hear Escape.
    /// </summary>
    /// <param name="back">Where a press that is cut short lets go. Null: where it is by then.</param>
    /// <param name="rest">How long the pointer stays there before the press, in milliseconds.</param>
    private async Task Stroke(Job j, Front front, IReadOnlyList<Move> moves, PointD? back = null, int rest = 0)
    {
        var token = j.Token;
        await Single(moves[0].At, token);
        await desk.Free(token);
        await Quiet(j); Still(j, front);
        j.Acted();
        var (window, chosen) = (desk.Foreground, desk.Chosen);
        var last = moves[0].At;
        void Press()
        {
            var whole = false;
            Input.Fine(true);
            try
            {
                desk.Down(moves[0].At, rest, token, j.Pass);
                Pressed(moves[0].At);
                var clock = Stopwatch.StartNew();
                double due = 0;
                for (int i = 0; ; i++)
                {
                    due += moves[i].Ms;
                    while (clock.Elapsed.TotalMilliseconds < due) { token.ThrowIfCancellationRequested(); Thread.Sleep(1); }
                    if (i + 1 == moves.Count) break;
                    token.ThrowIfCancellationRequested();
                    // A tab pulled out of its window makes a new window of the same app. That is still this drag, unless the owner went there.
                    if (desk.Foreground is var now && now != window && (desk.Chosen != chosen || desk.Of(now)?.AppPid != front.AppPid)) Same(front);
                    desk.Move(last = moves[i + 1].At);
                }
                whole = true;
            }
            finally
            {
                // With its place, because the owner may have nudged the mouse while it rested there.
                var end = whole ? last : back;
                desk.Up(end);
                last = end ?? last;
                Input.Fine(false);
            }
        }
        // No token for Run itself: the work must reach its finally.
        try { await Task.Run(Press); } finally { Clicked = last; }
    }

    // ---- tables ------------------------------------------------------------------------------------------------

    private bool Sheet(Front front)
    {
        var browser = Browsers.Contains(front.Exe);
        return Sheets.Open(front.Exe, browser, desk.Title(front.Hwnd));
    }

    /// <summary>
    /// A cell of a sheet counts as a plain text field for the rules: typing works there, Return goes to the next row and sends nothing, and
    /// Delete empties the cell. Anything else stays what it is.
    /// </summary>
    private Target? Cell(Front front, Target? focus) =>
        // With no program given, only its own name makes a box one for messages.
        focus is not null && Sheets.Cell(focus) && !Safety.Message(focus, "") && Sheet(front) ? focus with { Role = "field", Label = "cell" } : focus;

    /// <summary><see cref="Cell"/> for text that goes there. A formula that would start a program or fetch from an unknown address is refused.</summary>
    private Target Cell(Job j, Front front, Target focus, string text)
    {
        if (Sheet(front) && Safety.BadFormula(text, j.Words) is { } bad) throw new Refused(bad);
        return Cell(front, focus)!;
    }

    /// <summary>After ctrl+v the table stays on the clipboard for the first time at least and the second at most, and the third after the app read it, in milliseconds.</summary>
    // shortcut: a page that is stuck for longer than ten seconds still pastes the owner's own clipboard; read a cell back if that is ever seen.
    private const int PasteMs = 1000, StuckMs = 10_000, TakenMs = 200;
    private Task<bool> pasting = Task.FromResult(true);

    /// <summary>Pastes what <see cref="IDesk.Lend"/> put there. False: the app never read it.</summary>
    private async Task<bool> Paste(Pass? pass)
    {
        try
        {
            desk.Keys(new[] { "ctrl", "v" }, pass);
            // Not cut short by a stop: the app must not find the owner's own clipboard when it gets to the paste.
            for (var waited = Stopwatch.StartNew(); waited.ElapsedMilliseconds < StuckMs; await Task.Delay(20, CancellationToken.None))
                if (waited.ElapsedMilliseconds >= PasteMs && desk.Taken >= TakenMs) return true;
            return false;
        }
        finally { desk.GiveBack(); }
    }

    /// <summary>
    /// The table goes in as one tab-separated paste: a single key press, so no key can get lost and no cell can complete itself to an older entry,
    /// as typed cells do. LibreOffice asks how to import pasted text, so there it is typed.
    /// </summary>
    private async Task<string?> Fill(Job j, string text, Front front)
    {
        var token = j.Token;
        if (!Sheet(front)) throw new Miss("fill works in Excel, Google Sheets and LibreOffice Calc. Open one and click the first cell");
        var focus = (await Task.Run(() => desk.Focus(front), token))?.Target;
        if (focus is null || (Cell(front, focus) is { Label: not "cell" } and not { Role: "password" })) throw new Miss("Click the first cell of the table, then fill");
        if (Sheets.Excel(front.Exe) && focus.IsField) throw new Miss("One cell is being edited. Write key escape, then fill");
        Settle(j, Safety.CheckFill(text, focus, front.Exe, j.Words), front.Exe);
        Amounts(j, text);
        // The table of a request that was stopped may still be on the clipboard.
        await Task.WhenAny(pasting);
        await desk.Free(token);
        // This can take seconds, so it comes before the last looks.
        var own = Sheets.Libre(front.Exe) ? null : await desk.Keep(token);
        Same(front);
        await Unmoved(front, focus, token);
        await Quiet(j); Still(j, front);
        j.Acted();
        if (own is null) await desk.Type(text, async () => { if (!j.Touched) await Quiet(j); Still(j, front); }, () => { Same(front); return Task.CompletedTask; }, token, j.Pass);
        else
        {
            // A letter of the owner opened the cell just now, and the Escape that takes it away would take the table too.
            if (j.Gives && hold is { } h && (desk.Since(h.At).What & His.Key) != 0) throw new TookOver();
            desk.Lend(text.Replace("\n", "\r\n"), front, own, j.Pass);
            if (!await (pasting = Paste(j.Pass))) throw new Miss("the table did not go in. Look at the sheet, then fill again");
        }
        var rows = text.Split('\n');
        return $"filled {rows.Length} rows and {rows.Max(r => r.Split('\t').Length)} columns";
    }

    // ---- new files ---------------------------------------------------------------------------------------------

    /// <summary>Opens an Office app and, once it is in front, a blank file in it.</summary>
    private async Task<string?> Fresh(Job j, string app)
    {
        var exe = app switch { "Excel" => "excel", "Word" => "winword", "PowerPoint" => "powerpnt", _ => "outlook|olk" };
        // One and not Perform: this step has the floor already.
        await One(j, new Step.Open(app), null);
        var waited = Stopwatch.StartNew();
        // Office takes seconds to start. Until it is in front, ctrl+n would reach whatever the owner had open.
        while (!Regex.IsMatch(desk.Front?.Exe ?? "", $@"(?i)^({exe})\.exe$", RegexOptions.CultureInvariant))
        {
            if (waited.ElapsedMilliseconds > 15_000) return "opened " + app;
            await Task.Delay(50, j.Token);
        }
        await Settled(j);
        await One(j, new Step.Key(new[] { "ctrl", "n" }), null);
        return "opened a blank file in " + app;
    }
}
