using System.Diagnostics;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What became of a message after the step that sends it. Unknown: nothing on screen can tell.</summary>
internal enum Sent { Verified, Still, Unknown }

/// <summary>Planning through a screen change by a control's name, and the checks around every step that sends. The rules are in <see cref="Later"/> and <see cref="SendCheck"/>.</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        private (Shot Shot, string Title, int Steps)? read;
        /// <summary>The newest list the plan goes by, with the title its window had then and how many steps were done.</summary>
        public (Shot Shot, string Title, int Steps)? Read
        {
            get => read;
            set { read = value; if (value is { } r) Boxes.Add((r.Steps, r.Title, r.Shot.Targets.Where(t => t.IsField).Select(t => t.Label).ToList())); }
        }
        /// <summary>The boxes of each such list, oldest first.</summary>
        public readonly List<(int Steps, string Title, List<string> Labels)> Boxes = new();
        /// <summary>The names the plan gave to controls it found later, by the step that uses them.</summary>
        public readonly Dictionary<int, string> Picked = new();
        /// <summary>The message box right before the step that sent.</summary>
        public Field? Box;
        /// <summary>The same box when it belongs to a mail, which closes once it is sent.</summary>
        public Item? Mail;
        /// <summary>The AI heard once that the box holds other text than what was typed, and once that it was not empty before.</summary>
        public bool ToldText, ToldDraft;
        /// <summary>The owner's own words that had to leave a message box for this job's message: where they stood, and whose chat that was.</summary>
        public (Front Front, string Box, string Title, string? Who, string Text)? Lent;
        /// <summary>The ones that stand in a box of this window again, so what it holds is no message of this job.</summary>
        public (nint Window, string Text)? Returned;
        /// <summary>The name above the chat that it wrote in last, where it did not open that chat itself.</summary>
        public string? Above;
        /// <summary>What became of the owner's own words, for the end of the report.</summary>
        public string Owes = "";
        /// <summary>What the box held once the last text was typed. Another text there later is the owner's doing.</summary>
        public Task<string?>? InBox;
        /// <summary>How often it was about to write to somebody else than the one the owner named.</summary>
        public int Strangers;
        /// <summary>Chats that were refused once, so the AI has looked for a better one since: "Ali Omar" for "Omar".</summary>
        public readonly HashSet<string> Searched = new();
        /// <summary>The message was still in the box a second after the step that sent: how many steps were done then, when that was and in which window. It may have left late.</summary>
        public (int Steps, long At, Front Front)? Stuck;
        /// <summary>The message that is about to go out, and the ones that went out, or may have, although the AI could think that they did not.</summary>
        public (string? To, string Text) Message;
        /// <summary>It is only a picture or another file, seen in the box right before the step that sends.</summary>
        public bool Attached;
        public readonly List<(string? To, string Text)> Out = new();
        /// <summary>What the AI read of the chat it answers, and the title it had.</summary>
        public (string Title, List<string> Lines)? Page;
    }

    /// <summary>How long the box and the title get to catch up before a send, and how long the text gets to leave the box after it, in milliseconds.</summary>
    private const int BeforeMs = 500, AfterMs = 1000;
    /// <summary>How much longer it gets before anybody hears that it was not sent. The next round of the AI takes most of it.</summary>
    private const int LateMs = 2000;

    /// <summary>Waits until exactly one control has this name. Returns the new list and the control's number on it, or null when none does in time.</summary>
    /// <param name="typing">The step types, so a box that was there before must not be taken for the new one.</param>
    /// <param name="old">The list the plan was made from.</param>
    /// <param name="moved">A step ran since <paramref name="old"/> was read.</param>
    private async Task<(Shot Shot, int N)?> Find(Job j, string name, bool typing, Shot old, bool moved, CancellationToken token)
    {
        (Shot, int) Found(Shot shot, int at)
        {
            j.Read = (shot, desk.Title(shot.Front.Hwnd), j.Trail.Count);
            j.Picked[j.Trail.Count] = name;
            return (shot, at + 1);
        }
        var place = Later.Find(name, old.Targets, typing);
        // Nothing can have changed since the list was read.
        if (!moved) return place is { } here ? Found(old, here) : null;
        var was = place is { } at ? old.Targets[at] : null;
        var read = j.Read is { } r && ReferenceEquals(r.Shot, old) ? j.Read : null;
        // On a form, text in one box leaves the others as they are.
        var filled = read is { } f && j.Trail.Skip(f.Steps).All(s => s.StartsWith("typed \"", StringComparison.Ordinal));
        var searched = j.Trail.LastOrDefault()?.StartsWith("typed \"", StringComparison.Ordinal) == true;
        var (home, who) = (j.Home, SendCheck.Who(j.Trail, j.Picked));
        // A page or an app that just opened may still load. Another turn of the AI would take as long.
        var most = j.Trail.LastOrDefault() is { } step && (step.StartsWith("opened ", StringComparison.Ordinal) || step.StartsWith("searched ", StringComparison.Ordinal)) ? Later.LoadMs : Later.MostMs;
        Target? last = null;
        Stopwatch? since = null;
        do
        {
            if (since is not null) await Task.Delay(Later.EveryMs, token);
            var now = await Look(j);
            // The first look may have waited for a window that was still opening.
            since ??= Stopwatch.StartNew();
            // Another app in front is not where the last step went.
            if (now.Blocked || !now.Front.Same(home)) return null;
            if (Later.Find(name, now.Targets, typing) is not { } i) { last = null; continue; }
            var it = now.Targets[i];
            var mail = SendCheck.Mail(it.Label, now.Targets);
            // The title can change before the chat does, and a box with another person's name is still the old one then.
            var others = SendCheck.Person(it.Label) is { } person && !SendCheck.Many(person) && SendCheck.Other(person, who);
            var changed = now.Front.Hwnd != old.Front.Hwnd || (filled && (mail || (typing && !Safety.Message(it, now.Front.Exe, desk.Title(now.Front.Hwnd)))))
                || (typing ? it.Label != was?.Label || SendCheck.Same(SendCheck.Person(it.Label), who)
                                || (!others && ((read is { } t && Later.Renamed(t.Title, desk.Title(now.Front.Hwnd)))
                                    || (who is not null && SendCheck.Opened(who, old.Targets, now.Targets, since.ElapsedMilliseconds >= Later.SearchMs))))
                           : !now.Targets.SequenceEqual(old.Targets));
            var fresh = Later.Fresh(was is not null, changed, typing, since.ElapsedMilliseconds >= Later.UnchangedMs, Safety.Check(new Step.Click(1), it, null, now.Front.Exe) is Verdict.Allow);
            // A search shows "Omar Group" from its own list before the server finds "Omar".
            var early = searched && !mail && SendCheck.IsRow(it.Role) && !SendCheck.Same(it.Label, name) && since.ElapsedMilliseconds < Later.SearchMs;
            // Two reads at the same place, so a window that is still opening is not clicked half way.
            if (last == it && fresh && !early) { j.Mark.Settle += since.ElapsedMilliseconds; return Found(now, i); }
            last = it;
        } while (since.ElapsedMilliseconds < most);
        j.Mark.Settle += since.ElapsedMilliseconds;
        return null;
    }

    /// <summary>What the request before this one typed in this window a moment ago and did not send.</summary>
    private IReadOnlyList<SendCheck.Piece> LeftOver(Job j) =>
        past.LastOrDefault(p => clock.ElapsedMilliseconds - p.EndedAt < TypedMs && p.Home?.Hwnd == j.Home?.Hwnd) is { } l ? SendCheck.Typed(l.Trail) : Array.Empty<SendCheck.Piece>();

    /// <summary>
    /// The message that was still in the box a second after the step that sent it has left by now. Asked wherever the request would
    /// say or do something because it did not go out.
    /// </summary>
    private async Task<bool> Left(Job j)
    {
        if (j.Stuck is not { } stuck) return false;
        for (; ; await Task.Delay(50, j.Token))
        {
            var box = await Task.Run(() => desk.Field(stuck.Front), j.Token);
            if (box is null && await Closed(j, stuck.Front)) break;
            if (box is not { Value: { } value } || box.Label != j.Box?.Label) return false;
            if (SendCheck.Empty(value, box.Label)) break;
            if (!SendCheck.Still(value, box.Label, j.Box!.Value!) || clock.ElapsedMilliseconds - stuck.At >= LateMs) return false;
        }
        var emptied = j.Trail.Skip(stuck.Steps).Any(s => SendCheck.Empties(s, j.Box!.Label));
        j.Unconfirmed |= emptied;
        j.Went = emptied ? Sent.Unknown : Sent.Verified;
        j.Unsent = null; j.Stuck = null; typed.Remove(stuck.Front.Hwnd);
        j.Out.Add(j.Message);
        Put(j);
        if (!emptied && j.Recipient is { } to) settings.Known.Add(to);
        return true;
    }

    /// <summary>The mail closed, and not because the app hangs.</summary>
    private async Task<bool> Closed(Job j, Front front) =>
        j.Mail is { } mail && (!desk.Exists(front.Hwnd) || await Task.Run(() => desk.Now(mail)?.Label != mail.Target.Label && desk.Check(front) is not null, j.Token));

    /// <summary>
    /// Right before text goes into a message box. A text says why not: the chat that was chosen may not be open yet, a draft is in the box,
    /// which the AI hears once, or the message went out already, and typing it again would send it twice.
    /// </summary>
    private async Task<string?> BeforeType(Job j, Front front, Target box, Shot? shot, string text)
    {
        var title = desk.Title(front.Hwnd);
        if (!Safety.Message(box, front.Exe, title)) return null;
        if (Team(j, box, title)) return NotHere;
        if (IsInbox(title) && await News(j, front) is { } not) return not;
        var left = await Left(j);
        var held = await Task.Run(() => desk.Field(front), j.Token);
        // The box was empty right before its text is typed anew, so letters of this borrow only fell in. The next try takes them out.
        if (j.Again is not null && j.Gives && held?.Value is { Length: > 0 } fell && Mixed(fell, "", desk.Since(hold!.At).Letters)) throw new TookOver();
        // The text is still there, or another one is, so what the AI types now is no second copy.
        if (!left && held?.Value is not null) j.Stuck = null;
        var mail = SendCheck.Mail(box.Label, shot?.Targets ?? Array.Empty<Target>());
        var named = SendCheck.Person(box.Label) ?? SendCheck.Titled(title);
        var who = SendCheck.Who(j.Trail, j.Picked, box.Label, held?.Value);
        if (!mail && Stranger(j, box.Label, title, front, named, SendCheck.Who(j.Trail, j.Picked, box.Label, held?.Value, Stood(j, box.Label, title)), shot) is var (said, whose))
        {
            j.Searched.Add(whose);
            if (++j.Strangers > 2 && j.List is null)
            {
                // Nobody has that name, or it is a nickname. The owner knows, and their yes counts from then on (Asked.Agrees).
                if (named is null || j.Asked is not null) throw new OnyxError($"Not sent: {whose}, not {said}");
                (j.Question, j.Mark.Asked) = ($"I find no {said}. Is it {Prompt.Quote(named, 40)}?", true);
            }
            return $"{whose}, and the owner said {said}. Search the app for {said}. If nobody has that name, ask once whether the nearest one is meant";
        }
        // Neither the title nor the box would tell.
        if (named is null && !mail && await Strayed(j))
            return OpenIt;
        // Every time, whatever the AI tries. Another text is the next message.
        if (j.List is { } list && j.Chat is { } open ? list.WasSent(open, j.Channel, text) : j.Out.Any(o => SendCheck.Again(o, (named ?? who, text), whole: named is not null))) return $"the message {(j.Unconfirmed ? "may have gone" : "did go")} out after all, so do not send it again";
        // The same text stands there already, mostly the job's own: the owner opened another chat in between, or the AI types it once more.
        if (held?.Value is { } there && SendCheck.SameText(there, text) && j.Trail.LastOrDefault() != "pressed ctrl+a")
        {
            await Clear(j);
            j.Trail.Add("pressed ctrl+a"); held = held with { Value = "" };
        }
        if (j.List is not null && j.Chat is not null && IsInbox(title)) written[(j.Chat, j.Channel)] = Environment.TickCount64;
        if (j.List is not null && j.Chat is not null && IsInbox(title) && await BeforeAnswer(j, front, shot, held?.Value, held?.Label ?? "", text) is { } no) return no;
        // The AI planned from a list that is older than its click on a row. A box that names somebody is checked before the send. This one
        // looks the same in every chat, so a new title, a new box or the name above the chat has to show that it did open. Clicked twice, it
        // was open before.
        if (named is null && who is not null && !mail && j.Read is { } read && !SendCheck.Same(who, SendCheck.Who(j.Trail.Take(read.Steps).ToList(), j.Picked))
            && read.Shot.Targets.Any(t => t.IsField && t.Label == box.Label))
        {
            var clock = Stopwatch.StartNew();
            for (; !Later.Renamed(read.Title, desk.Title(front.Hwnd)) && !SendCheck.Opened(who, read.Shot.Targets, (await Look(j)).Targets, clock.ElapsedMilliseconds >= Later.SearchMs); await Task.Delay(Later.EveryMs, j.Token))
                if (clock.ElapsedMilliseconds >= Later.MostMs) return $"nothing shows yet that the chat with {Prompt.Quote(who, 40)} is open. If it is, type without clicking it again";
            // The new chat may bring its own box, which has the keyboard a moment later.
            clock.Restart();
            do
            {
                if (clock.ElapsedMilliseconds >= BeforeMs) return "the chat is open now, but no text field has the keyboard";
                await Task.Delay(Later.EveryMs, j.Token);
                held = await Task.Run(() => desk.Field(front), j.Token);
            } while (held?.Label != box.Label);
        }
        // Selected text is replaced, and what Onyx typed itself is no draft when the text goes on from it.
        var typed = Pieces(j);
        if (held?.Value is not { } value || SendCheck.Empty(value, held.Label) || mail
            || (typed.Count > 0 && SendCheck.Wrong(value, held.Label, typed, mail: false, before: LeftOver(j)) is null)
            || (LeftOver(j) is { Count: > 0 } before && SendCheck.Wrong(value + text, held.Label, typed.Append(new(text)).ToList(), mail: false, before: before) is null)) return null;
        var (selected, newest) = (j.Trail.LastOrDefault() == "pressed ctrl+a", j.Added.LastOrDefault()?.Text ?? j.Text);
        if (Edited(j, value) && (Asked.Bare(newest) || Asked.GoesAhead(newest))) return "the owner changed this text themselves, and it goes out as it stands: press return and type nothing";
        if (Own(j, front, value, typed) is { } words)
        {
            if (Asked.For(Act.Send, j.Words) ? !await Lend(j, front, held, words, title) : selected || who is not null)
            {
                j.Owes = " Nothing typed: your own words are in the box.";
                return LeaveIt;
            }
            if (j.Lent is not null) return null;
        }
        if (j.ToldDraft || selected) return box.Hint is "" && IsInbox(title) ? await Whose(j, front, box, held, title, selected) : null;
        j.ToldDraft = true;
        return SendCheck.Draft(value);
    }

    /// <summary>
    /// A text hides the hint of its box, and only that says whether it is the one for the customer or the one for the team. So the text is taken
    /// out for a look. Null: it is for the customer.
    /// </summary>
    private async Task<string?> Whose(Job j, Front front, Target box, Field held, string title, bool selected)
    {
        if (!await Lend(j, front, held, held.Value!, title)) return LeaveIt;
        string? hint = null;
        for (var clock = Stopwatch.StartNew(); string.IsNullOrEmpty(hint) && clock.ElapsedMilliseconds < BeforeMs; await Task.Delay(Later.EveryMs, j.Token))
            hint = (await Task.Run(() => desk.Focus(front), j.Token))?.Target.Hint;
        var team = Team(j, box with { Hint = hint }, title);
        if (team || string.IsNullOrEmpty(hint)) { await GiveBack(j); return team ? NotHere : LeaveIt; }
        // What was selected is replaced, and what was not goes on.
        if (selected) j.Lent = null;
        else if (!await GiveBack(j)) return LeaveIt;
        return null;
    }

    // ---- the owner's own words in the box ----------------------------------------------------------------------

    private const string OpenIt = "the owner clicked in this window, so another chat may be open. Open the right one by its name again";
    private const string NotHere = "this box is for comments to the team, and the customer never sees them. Use the message box";
    /// <summary>The box is for comments to the team, and the owner did not ask for one.</summary>
    private static bool Team(Job j, Target? box, string title) => Safety.Internal(box, title) && !j.Words.Any(w => Asked.Says(w, "comment") || Asked.Says(w, "comments"));

    private const string LeaveIt = "the owner's own unsent words stand in this box, and nobody asked to change them, so leave them there and say so, and that \"replace it\" or \"delete it\" changes them";

    /// <summary>The owner changed the text in the box after it was typed and before they last spoke.</summary>
    private bool Edited(Job j, string? value) => value is not null && j.InBox is { IsCompletedSuccessfully: true, Result: { } was }
        && j.SpokenAt > Environment.TickCount64 - clock.ElapsedMilliseconds + j.WroteAt && !SendCheck.SameText(was, value);

    /// <summary>
    /// The owner clicked in the job's window after it had opened or found its chat, and the name above the chat does not say that it is still
    /// that one. For a window where neither the title nor the box tells.
    /// </summary>
    private async Task<bool> Strayed(Job j)
    {
        if (j.Astray is not { } since || SendCheck.Who(j.Trail.Skip(since).ToList(), new Dictionary<int, string>()) is not null) return false;
        return (SendCheck.Who(j.Trail, j.Picked) ?? j.Above) is not { } meant || SendCheck.Above((await Look(j)).Targets) is not { } open || !SendCheck.Heads(meant, open);
    }

    /// <summary>The owner's own words stand in the box again, as they were or written on.</summary>
    private static bool Theirs(Job j, string value) => j.Returned is { } own
        && (SendCheck.SameText(value, own.Text) || (Letters(own.Text) is { Length: > 0 } words && Letters(value).Contains(words, StringComparison.Ordinal)));

    /// <summary>Nothing says what this control is, so it may be the one that sends the owner's own words, which stand in a box of this window again.</summary>
    private async Task<bool> Unsure(Job j, Front front, Target? on)
    {
        if (j.Returned?.Window != front.Hwnd || (on is { Label.Length: > 0 } && (on.IsField || SendCheck.IsRow(on.Role) || ((Clickable(on.Role) || on.Role == "text") && !SendName.IsMatch(on.Label))))) return false;
        var box = await Task.Run(() => desk.Field(front), j.Token);
        return !(box is { Value: { } value } && Safety.Message(new Target("field", box.Label), front.Exe, desk.Title(front.Hwnd))
            && (SendCheck.Empty(value, box.Label) || (Pieces(j) is { Count: > 0 } mine && SendCheck.Wrong(value, box.Label, mine, mail: false) is null)));
    }

    /// <summary>What the box holds as soon as the text that was just typed has arrived there.</summary>
    private async Task<string?> Arrived(Front front, string text)
    {
        string? held = null;
        for (var time = Stopwatch.StartNew(); time.ElapsedMilliseconds < BeforeMs && typed.ContainsKey(front.Hwnd); await Task.Delay(Later.EveryMs))
            if (await Task.Run(() => desk.Field(front)) is { Password: false, Value: { } now } && SendCheck.SameText(held = now, text)) break;
        return held;
    }

    /// <summary>The words in the box that the owner wrote and did not ask to change. Null: what stands there is Onyx's, or a draft of it that they changed.</summary>
    private string? Own(Job j, Front front, string value, IReadOnlyList<SendCheck.Piece> pieces)
    {
        // In a list such a chat is left alone.
        if (j.List is not null || SendCheck.Edits(j.Words)) return null;
        var draft = typed.GetValueOrDefault(front.Hwnd);
        foreach (var mine in new[] { draft?.Text, pieces.Select(p => p.Text).LastOrDefault(), LeftOver(j).Select(p => p.Text).LastOrDefault() }.OfType<string>().Where(t => Letters(t).Length > 0))
        {
            // Written on while this job was at it.
            if (Letters(value).Contains(Letters(mine), StringComparison.Ordinal))
                return j.Wrote is not null && value.Contains(mine, StringComparison.Ordinal) && value.Replace(mine, "").Trim() is { Length: > 0 } rest ? rest : null;
            if (Letters(mine).StartsWith(Letters(value), StringComparison.Ordinal)) return null;
        }
        return draft is not null && Mixed(value, draft.Text, LettersSince(draft.At)) ? null : value;
    }

    /// <summary>Takes the owner's words out of the box, so that the message goes out alone. False: they could not be put back.</summary>
    private async Task<bool> Lend(Job j, Front front, Field held, string words, string title)
    {
        // Of a longer text only this much was read.
        if (held.Value!.Length >= RealDesk.MostText || (j.Lent is { } other && other.Text != words)) return false;
        j.Lent = (front, held.Label, title, SendCheck.Who(j.Trail, j.Picked, held.Label), words);
        try { await Clear(j); }
        // What no key takes out is no text, but the hint of an empty box.
        catch (Miss) when (desk.Field(front)?.Value == held.Value) { j.Lent = null; return j.ToldDraft = true; }
        j.Trail.Add("pressed ctrl+a");
        return true;
    }

    /// <summary>Puts the owner's words back where they stood. False: they are not there. Never throws, because the message may just have gone out.</summary>
    // shortcut: plain text only, so a mention in their words comes back as its name; a picture that waits in the box is not seen at all.
    private async Task<bool> GiveBack(Job j)
    {
        if (j.Lent is not { } l) return true;
        try
        {
            async Task<string?> Now() => await Task.Run(() => desk.Field(l.Front)) is { Password: false } f && f.Label == l.Box ? f.Value : null;
            async Task Ok() { if (j.Touched) throw new TookOver(); Same(l.Front); await Task.CompletedTask; }
            await Ok();
            var title = desk.Title(l.Front.Hwnd);
            // Where neither the box nor the title names the chat, a click of theirs may have opened another one.
            if (Later.Renamed(l.Title, title) || SendCheck.Who(j.Trail, j.Picked, l.Box) != l.Who || (j.Astray is not null && SendCheck.Person(l.Box) is null && SendCheck.Titled(title) is null)) return false;
            if (await Now() is not { } now) return false;
            if (!SendCheck.SameText(now, l.Text))
            {
                if (!SendCheck.Empty(now, l.Box))
                {
                    if (j.Stuck is not null || typed.GetValueOrDefault(l.Front.Hwnd) is not { } mine || !Letters(mine.Text).StartsWith(Letters(now), StringComparison.Ordinal)) return false;
                    await Clear(j);
                    j.Owes = " Your own words are in the box again.";
                }
                hold!.Quiet ??= desk.NoEnter(l.Front.Hwnd);
                // From the first letter on, also when the owner's hands end it half way.
                j.Returned = (l.Front.Hwnd, l.Text);
                var lines = l.Text.ReplaceLineEndings("\n").Split('\n');
                for (var k = 0; k < lines.Length; k++)
                {
                    if (k > 0) { await Ok(); desk.Keys(new[] { "shift", "return" }, j.Pass); }
                    await desk.Type(lines[k], Ok, Ok, j.Token, j.Pass);
                }
                for (var time = Stopwatch.StartNew(); !Theirs(j, await Now() ?? ""); await Task.Delay(Later.EveryMs))
                    if (time.ElapsedMilliseconds >= BeforeMs) return false;
            }
            typed.Remove(l.Front.Hwnd);
            (j.Lent, j.Returned, j.InBox) = (null, (l.Front.Hwnd, l.Text), null);
            return true;
        }
        catch (Exception e) when (e is Miss or TookOver or OnyxError or OperationCanceledException) { return false; }
    }

    /// <summary>The job ends, and its report says what became of the owner's words.</summary>
    private async Task Settled(Job j, string own)
    {
        var back = false;
        try { if (!j.Token.IsCancellationRequested) { await Grab(j, null); back = await GiveBack(j); } }
        catch (Exception e) when (e is Miss or OperationCanceledException) { }
        if (!back) j.Owes = $" Your own words are not in the box any more: “{own}”";
    }

    /// <summary>The box was there before the step with this number, so that step did not open its chat.</summary>
    private static Func<int, bool> Stood(Job j, string label, string title) =>
        step => j.Boxes.LastOrDefault(b => b.Steps <= step) is { Labels: { } there } was && there.Contains(label) && !Later.Renamed(was.Title, title);

    /// <summary>Whom the owner meant by a name that no chat has, as "wife" for Dina, by their own yes and for that app only. Kept while Onyx runs, so nobody is asked twice.</summary>
    private readonly HashSet<(string Said, string Whose, string App)> meant = new();

    /// <summary>
    /// The owner said "tell Sara", a Sara's chat is open here, and the Sara they wrote to last is in another app. Nobody can know which one
    /// they mean, and a friend's words must not reach a customer, so they are asked before anything is done. Null: it is clear.
    /// </summary>
    // shortcut: only where the window's title says whose chat is open, as on Discord and respond.io. WhatsApp's does not; read its page if they use both names there.
    private string? Namesakes(Job j, Front? first)
    {
        if (first is null || SendCheck.Titled(Titled(first)) is not { } here || SendCheck.Many(here) || here[0] == '#') return null;
        var app = Safety.App(first.Exe, Titled(first));
        // As far back as the AI knows of it: it would take the one of the last message.
        foreach (var (_, home, done) in talk.TakeLast(PromptTalk).Reverse())
        {
            if (home is null || SendCheck.Titled(done.Title) is not { } there || !done.Steps.Any(s => s.StartsWith("typed \"", StringComparison.Ordinal))) continue;
            var other = Safety.App(home.Exe, done.Title);
            if (Asked.Either(j.Text, (here, app), (there, other), settings.Words) is not { } name) continue;
            return other == app ? null : $"{name} on {Shown(app)}, or {name} on {Shown(other)}?";
        }
        return null;
        static string Shown(string app) => app == "respond.io" ? "respond" : char.ToUpperInvariant(app[0]) + app[1..];
    }

    /// <summary>The name that the owner said and whose chat is open, when that is somebody else's (<see cref="Asked.Stranger"/>) or nothing shows that it is theirs.</summary>
    /// <param name="named">Whose chat the box or the title says it is.</param>
    /// <param name="who">The row that was clicked for it. The box can be a moment behind it, so one of the two is enough.</param>
    private (string Said, string Whose)? Stranger(Job j, string label, string title, Front front, string? named, string? who, Shot? shot, bool call = false)
    {
        var chat = new[] { named, who is null ? null : Asked.NameOf(who) }.OfType<string>().ToList();
        if ((chat.Count > 0 && SendCheck.Many(chat[0])) || SendCheck.Group(label, front.Exe + (Browsers.Contains(front.Exe) ? " " + title : ""))) return null;
        var own = j.Added.Where(a => For(j, a.Chat) && j.Words.Contains(a.Text)).Select(a => a.Text).Reverse().Append(j.Text).Concat(new[] { j.Heard, j.Asked?.Request }.OfType<string>()).ToList();
        var whose = chat.Count == 0 ? "nothing here shows whose chat this is" : "this chat is with " + Prompt.Quote(chat[0], 40);
        var searched = j.Searched.Contains(whose);
        var called = Called();
        // Two who are called so are nobody, so the word itself is the name that no chat here has.
        var names = called.Names.Concat(called.Shared()).ToList();
        var read = new Dictionary<string, Func<Func<string, bool>?, string>>();
        List<string> Meant(IEnumerable<string> words, string name) => words.Select(w => (read.TryGetValue(w, out var named) ? named : read[w] = called.Namer(w))(c => SendCheck.Same(c, name))).ToList();
        if (chat.Count == 0)
        {
            // WhatsApp shows the name only above the chat. A row of the list says nothing about the chat that is open.
            var open = shot?.Targets.Where(t => !t.IsField && !SendCheck.IsRow(t.Role)).Select(t => Asked.NameOf(t.Label) is var name ? Asked.Stranger(Meant(own, name), Array.Empty<string>(), name, null, names, searched, call) : null).ToList();
            return open is { Count: > 0 } && open.TrueForAll(o => o is not null) ? (Prompt.Quote(open[0]!, 40), whose) : null;
        }
        // "Him" is the one whose chat was open all along, or who got the last message. Anybody else has to be the one of the words before.
        var before = who is null || (last?.Out.LastOrDefault().To is { } to && SendCheck.Same(to, chat[0])) ? new() : j.Words.Except(own).ToList();
        if (who is not null && before.Count == 0 && last is { } l && Recently(l.EndedAt) && !(l.Out.LastOrDefault().To is { } got && SendCheck.Same(got, chat[0])) && own.Any(Asked.OfHim)) before = l.Words.ToList();
        var rows = shot?.Targets.Where(t => SendCheck.IsRow(t.Role)).Select(t => Asked.NameOf(t.Label)).ToList();
        var app = Safety.App(front.Exe, title);
        string? said = null;
        foreach (var name in chat)
        {
            // What the owner calls somebody is that person, except in a chat that has the nickname itself.
            string? Not(params string[] words) => Asked.Stranger(Meant(words, name), Meant(before, name), name, rows, names, searched, call);
            if (j.Asked is { } asked && Asked.Agrees(own.SkipLast(1), name, asked.Question))
            {
                if (j.Words.Contains(j.Text) && Not(asked.Request) is { } other) meant.Add((other.ToLowerInvariant(), name, app));
                return null;
            }
            if ((said = Not(own.ToArray())) is null || meant.Contains((said.ToLowerInvariant(), name, app))) return null;
        }
        return (Prompt.Quote(said!, 40), whose);
    }

    /// <summary>Right before a click that calls somebody. A text says that it would ring for another person. Null: call.</summary>
    private async Task<string?> BeforeCall(Job j, Target button, Front front, Shot? shot)
    {
        var title = desk.Title(front.Hwnd);
        if (!Safety.Calls(button, front.Exe, title)) return null;
        var label = (await Task.Run(() => desk.Field(front), j.Token))?.Label ?? shot?.Targets.FirstOrDefault(t => Safety.Message(t, front.Exe, title))?.Label ?? "";
        if (Stranger(j, label, title, front, SendCheck.Person(label) ?? SendCheck.Titled(title), SendCheck.Who(j.Trail, j.Picked, label, null, Stood(j, label, title)), shot, call: true) is not var (said, whose)) return null;
        j.Searched.Add(whose);
        return $"{whose}, and the owner said {said}. Search the app for {said}. If nobody has that name, ask once whether the nearest one is meant";
    }

    /// <summary>Right before a step that sends. A text says why it must not go out. Null: send.</summary>
    private async Task<string?> BeforeSend(Job j, Shot shot)
    {
        // Typed again after a send that seemed stuck, and nobody knows whether the first one left after all.
        if (j.Stuck is not null && j.Went is null) return "the message may have gone out already";
        var front = j.Home ?? shot.Front;
        var (typed, before) = (Pieces(j), LeftOver(j));
        string? label = null;
        for (var clock = Stopwatch.StartNew(); ; await Task.Delay(40, j.Token))
        {
            var box = j.Box = await Task.Run(() => desk.Field(front), j.Token);
            // The chat changed under the text, so the text may be in the old one.
            if (label is not null && box?.Label != label) return "another chat opened meanwhile";
            label = box?.Label;
            var title = desk.Title(front.Hwnd);
            var (person, titled) = (SendCheck.Person(label ?? ""), SendCheck.Titled(title));
            var who = SendCheck.Who(j.Trail, j.Picked, label ?? "", box?.Value, Stood(j, label ?? "", title));
            string Not(string name) => $"this chat is with {Prompt.Quote(name, 40)}, not {Prompt.Quote(who!, 40)}";
            var group = SendCheck.Group(label ?? "", front.Exe + (Browsers.Contains(front.Exe) ? " " + title : ""));
            if (group && !Asked.ForGroup(j.Words, person!)) return $"{Prompt.Quote(person!, 40)} is a group, and the owner named one person";
            if (SendCheck.Other(person, who, group) && !(group && j.Words.Any(w => Asked.Says(w, person!)))) return Not(person!);
            // The rest can be a moment late: the title after the box, and the text after the keys.
            var mail = SendCheck.Mail(label ?? "", shot.Targets);
            // What was typed since then may be a name in a search.
            if (j.Returned?.Window == front.Hwnd && box?.Value is { } theirs && !SendCheck.Empty(theirs, box.Label)
                && (Theirs(j, theirs) ? typed.Count == 0 || !this.typed.ContainsKey(front.Hwnd) : typed.Count + before.Count == 0)) return LeaveIt;
            var strayed = !mail && person is null && titled is null && await Strayed(j);
            // Without typed text it is the owner's own, unless the AI heard that it is an old draft.
            var wrong = typed.Count == 0 && j.ToldDraft && box?.Value is { } old && !SendCheck.Empty(old, box.Label) ? SendCheck.Draft(old)
                : !strayed && Edited(j, box?.Value) ? null
                : SendCheck.Wrong(box?.Value, label ?? "", typed, mail, j.ToldText && !strayed && !Theirs(j, box?.Value ?? ""), before, box?.Value?.Length < RealDesk.MostText ? this.typed.GetValueOrDefault(front.Hwnd)?.Text : null);
            var elsewhere = SendCheck.Other(titled, who);
            var empty = typed.Count > 0 && box?.Value is { } value && SendCheck.Empty(value, box.Label);
            var stranger = mail || group ? null : Stranger(j, label ?? "", title, front, person ?? titled, who, shot);
            if ((elsewhere || wrong is not null || empty || stranger is not null) && clock.ElapsedMilliseconds < BeforeMs) continue;
            if (elsewhere) return Not(titled!);
            // Words that the AI has not read yet reach it first, and it gets its turn for them.
            if (stranger is var (said, whose)) { j.Searched.Add(whose); Still(j, null); return $"{whose}, not {said}"; }
            if (wrong is not null) { j.ToldText = true; return wrong; }
            if (empty && strayed) return OpenIt;
            if (IsInbox(title))
            {
                if (await Opened(j, front) is { } late) return late;
                if (await News(j, front) is { } news)
                {
                    // The next text is a whole new answer, not the rest of this one.
                    if (typed.Count > 0 || (j.Chat is { } chat && j.List?.Draft(chat, j.Channel) is { } draft && SendCheck.SameText(draft.Text, box?.Value ?? ""))) { await Clear(j); j.Trail.Add("emptied the box again"); this.typed.Remove(front.Hwnd); }
                    return news;
                }
                // Return in an empty box sends nothing, and afterwards nobody could tell that.
                if (typed.Count == 0 && box?.Value is { } none && SendCheck.Empty(none, box.Label) && j.Chat is { } prepared && j.List?.Draft(prepared, j.Channel) is not null) return "its box is empty now";
            }
            j.Message = (person ?? titled ?? who, box?.Value is { } goes && !SendCheck.Empty(goes, box.Label) ? goes : string.Concat(typed.Select(t => t.Text)));
            if (j.List is { } list && j.Chat is { } open ? list.WasSent(open, j.Channel, j.Message.Text) : j.Out.Any(o => SendCheck.Again(o, j.Message, whole: (person ?? titled) is not null))) return "the message may have gone out already";
            j.Attached = j.Message.Text.Length == 0 && await Task.Run(() => desk.Scan(front), j.Token) is { } full && SendCheck.Attached(full.Targets);
            j.Mail = mail ? await Task.Run(() => desk.Focus(front), j.Token) : null;
            // A channel or a group is no name to learn.
            j.Recipient = person ?? titled ?? (who is not null && j.Picked.ContainsValue(who) ? who : null);
            if (group || (j.Recipient is { } to && SendCheck.Many(to))) j.Recipient = null;
            return null;
        }
    }

    /// <summary>
    /// The box of respond.io is the same in every chat, and its title changes before the chat does. So the name has to stand above the chat,
    /// too, in two reads. On the real page the title can also be the last to change, and names nobody until then. Null: the name is there, or
    /// no chat is open.
    /// </summary>
    private async Task<string?> Opened(Job j, Front front)
    {
        var agreed = 0;
        long? named = null;
        for (var clock = Stopwatch.StartNew(); ; await Task.Delay(Later.EveryMs, j.Token))
        {
            var title = desk.Title(front.Hwnd);
            var (shot, words) = await Task.Run(() => Both(front), j.Token);
            if (SendCheck.Titled(title) is not { } who)
            {
                if (!Chats(shot, front, title) || OtherPage.IsMatch(title)) return null;
                if (clock.ElapsedMilliseconds >= NameMs) return "the title does not say yet whose chat is open. Look again";
                continue;
            }
            named ??= clock.ElapsedMilliseconds;
            var late = clock.ElapsedMilliseconds - named >= Later.MostMs;
            var list = shot?.Targets.Where(t => SendCheck.IsRow(t.Role)).Select(t => t.Label).ToList() ?? new();
            // "Sara", or "Sara, WhatsApp".
            bool Name(string text) => text.StartsWith(who, StringComparison.OrdinalIgnoreCase) && (text.Length == who.Length || text[who.Length] is ',' or '(' or '·' or '|' or '\n');
            // shortcut: a name that is plain text may be the one in the list of chats, so it counts only after a while; use its real place once T5 has shown it.
            var there = shot?.Targets.Any(t => !SendCheck.IsRow(t.Role) && !t.IsField && Name(t.Label)) == true || words.Any(w => Name(w) && (late || !list.Exists(r => r.Contains(w, StringComparison.Ordinal))));
            agreed = there ? agreed + 1 : 0;
            if (agreed >= 2 || (late && there)) return null;
            if (late) return $"nothing shows yet that the chat with {Prompt.Quote(who, 40)} is open. Look again";
        }
    }

    /// <summary>How long the title of the inbox may name nobody while a chat is open. The real page took up to a second (T5, 23 December).</summary>
    private const int NameMs = 2500;
    /// <summary>"Snippets - Test Clinic - respond.io": a page that says which one it is, and it is not the inbox. A title that says less can be the inbox's before the name comes.</summary>
    private static readonly Regex OtherPage = new(@"^(?!.*\bInbox\b)(?:\(\d+\+?\)\s*)?\S.*?\s[-–—|]\s\S.*?\s[-–—|]\srespond\.io(?=$|\s[-–—|]\s|\sand\s\d)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    /// <summary>A message box of the page itself shows. The browser has boxes of its own around it.</summary>
    private static bool Chats(Shot? shot, Front front, string title) => shot is not null && Safety.Boxes(shot.Targets, front.Exe, title).Exists(t => t.Hint is not null || !IsInbox(title));

    /// <summary>A chat of the inbox is open and has no message box, as when its 24 hours are over and only a template can be sent.</summary>
    private Task<bool> Boxless(Job j, Front front) => Task.Run(() => (j.Home ?? front) is var f && desk.Title(f.Hwnd) is var title && IsInbox(title) && SendCheck.Titled(title) is not null
        && desk.Scan(f) is { } now && !now.Targets.Any(t => t.IsField && (t.Hint is not null || Safety.Message(t, ""))), j.Token);

    /// <summary>When an answer was typed last into a chat of the inbox, on <see cref="Environment.TickCount64"/>.</summary>
    private readonly Dictionary<(string Who, string Channel), long> written = new();

    /// <summary>The prepared answer of the open chat when the page has not kept it. One that the owner may have taken out themselves is never typed again.</summary>
    private async Task<string?> Lost(Job j)
    {
        if (j.Home is not { } home || j.List?.Draft(j.Chat ?? "", j.Channel) is not { } draft
            || await Task.Run(() => desk.Field(home), j.Token) is not { Value: { } value } box || !SendCheck.Empty(value, box.Label)) return null;
        if (visited.GetValueOrDefault(home.Hwnd) >= written.GetValueOrDefault((j.Chat!, j.Channel))) throw new Miss("its box is empty now");
        return draft.Text;
    }

    private static readonly Regex Marks = new(@"[\s\p{Cf}]+", RegexOptions.CultureInvariant), Digits = new(@"[\d٠-٩\s\p{Cf}]+", RegexOptions.CultureInvariant),
        Typing = new(@"^(?:.{0,60}\b(?:is|are) )?typing\W*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        Ago = new(@"^\W*(?:just now|(?:a few|an?|\d+) sec(?:ond)?s? ago|(?:an?|[0-2]) min(?:ute)?s? ago|(?:منذ|قبل) (?:لحظات|(?:[\d٠-٩]+ )?ثوان\w*|(?:[0-2٠-٢] )?دقيق\w+|[0-2٠-٢] دقائق))\W*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        At = new(@"^\W*(?:(?:today|اليوم)\W+(?:at )?)?(\d{1,2})[:.](\d{2})(?: ?(?:[ap]\.?m\.?|[صم]))?\W*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Nothing but when something was written just now, as a page shows it beside the job's own message. "3 days ago" and other times can be an answer.</summary>
    internal static bool Stamp(string line, DateTime now)
    {
        if (Ago.IsMatch(line)) return true;
        if (At.Match(line) is not { Success: true } m) return false;
        static int Number(Group g) => g.Value.Aggregate(0, (n, c) => 10 * n + (int)char.GetNumericValue(c));
        // Of a clock with twelve hours.
        var since = (now.Hour * 60 + now.Minute - Number(m.Groups[1]) * 60 - Number(m.Groups[2]) + 2 * 720) % 720;
        return since is <= 3 or 719;
    }

    /// <summary>What the page offers and what it says, a chat to its end.</summary>
    private (Shot? Shot, List<string> Words) Both(Front front) { var shot = desk.Scan(front); return (shot, desk.Words(front, ChatBox(shot, desk.Title(front.Hwnd)))); }

    /// <summary>Where the message box stands.</summary>
    private static RectD? ChatBox(Shot? shot, string title) => shot is null ? null : Safety.Boxes(shot.Targets, shot.Bundle, title).MaxBy(t => t.Rect.Width)?.Rect;

    /// <summary>The chat shows something that the AI had not read when it wrote its answer: another message, or a colleague's. Said once for each.</summary>
    private async Task<string?> News(Job j, Front front)
    {
        var title = desk.Title(front.Hwnd);
        if (j.Page is not { } page || Later.Renamed(page.Title, title) || SendCheck.Titled(title) is not { } who) return null;
        var (shot, lines) = await Task.Run(() => Both(front), j.Token);
        if (lines.Contains(Screen.More)) return "this chat could not be read to its end, so a new message may stand there. Look again";
        // The lines that stand there more often than they did, so also words that were said before.
        HashSet<string> More(Regex without)
        {
            var were = page.Lines.GroupBy(l => without.Replace(l, "")).ToDictionary(g => g.Key, g => g.Count());
            return lines.GroupBy(l => without.Replace(l, "")).Where(g => g.Count() > were.GetValueOrDefault(g.Key)).SelectMany(g => g).ToHashSet();
        }
        // A counter or a clock takes the place of the line it was before. A message comes in addition, whatever number is in it.
        var (more, besides) = (More(Marks), More(Digits));
        var rows = ChatRows(shot);
        // Other chats get messages, too.
        var others = rows.Where(r => !r.Contains(who, StringComparison.OrdinalIgnoreCase) && !page.Lines.Contains(r)).ToList();
        var mine = Pieces(j);
        // What went out stands in the chat, after "You: " perhaps. The same words from the customer are news.
        bool Went(string text) => j.Chat is { } open && j.List?.WasSent(open, j.Channel, text) == true;
        bool Ours(string line) => Went(line) || (line.IndexOf(": ", StringComparison.Ordinal) is > 0 and var at && !line.StartsWith(who, StringComparison.OrdinalIgnoreCase) && Went(line[(at + 2)..]));
        var news = lines.Distinct().Where(l => more.Contains(l) && besides.Contains(l) && !Stamp(l, DateTime.Now) && !Typing.IsMatch(l) && !rows.Contains(l) && !others.Exists(o => o.Contains(l, StringComparison.Ordinal))
            && !mine.Any(m => SendCheck.SameText(m.Text, l)) && !Ours(l)).ToList();
        if (news.Count == 0) return null;
        j.Page = (title, lines);
        j.Newer = true;
        if (j.Chat is not null) j.Pages[(j.Chat, j.Channel)] = (title, lines);
        return "the chat shows something new, so answer that, too, or leave the chat if somebody has answered: " + string.Join(", ", news.TakeLast(4).Select(l => Prompt.Quote(l, 300)));
    }

    /// <summary>Right after it. Only what the box shows counts, never what the AI says.</summary>
    private async Task<Sent> AfterSend(Job j)
    {
        var front = j.Home!;
        var seen = Sent.Unknown;
        j.Stuck = null;
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < AfterMs; await Task.Delay(50, j.Token))
        {
            var box = await Task.Run(() => desk.Field(front), j.Token);
            if (box is not null && box.Label == j.Box?.Label)
            {
                seen = box.Value is not { } now || j.Box.Value is not { } was || SendCheck.Empty(was, j.Box.Label) ? Sent.Unknown
                    : SendCheck.Still(now, box.Label, was) ? Sent.Still : !SendCheck.Empty(now, box.Label) && SendCheck.Partly(now, was) ? Sent.Unknown : Sent.Verified;
                if (j.Attached && await Task.Run(() => desk.Scan(front), j.Token) is { Complete: true } left && !SendCheck.Attached(left.Targets)) seen = Sent.Verified;
            }
            // Another chat in front says nothing about this one.
            else seen = box is null && await Closed(j, front) ? Sent.Verified : Sent.Unknown;
            if (seen == Sent.Verified) return seen;
        }
        if (seen == Sent.Still) j.Stuck = (j.Trail.Count, this.clock.ElapsedMilliseconds, front); else j.Out.Add(j.Message);
        return seen;
    }
}
