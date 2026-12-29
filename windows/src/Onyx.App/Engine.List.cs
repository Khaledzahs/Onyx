using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// A job that goes through the chats of an inbox, and what an answer or a table may say. Every chat is answered in a conversation of its own,
/// from what stands in it and what the owner said about it. What became of each one is in the <see cref="Ledger"/>.
/// </summary>
// shortcut: only the inbox of respond.io is a list; other apps do not name the open chat in the title of their window, so there the AI keeps count itself.
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>The owner's words that can ask for a step (<see cref="Core.Asked.For"/>), newest first: this request and those it goes on from. With a chat they count only there.</summary>
        public List<(string Text, Who? Chat)> Spoke = new() { (said.Text, null) };
        public IReadOnlyList<string> Words => WordsFor(Chat, Channel);
        public IReadOnlyList<string> WordsFor(string? chat, string channel) => Spoke.Where(w => For(w.Chat, chat, channel)).Select(w => w.Text).ToList();
        /// <summary>The chat of the list that is open: the full name of its contact, and its channel where the row tells.</summary>
        public string? Chat;
        public string Channel = "";
        /// <summary>The one that was open when the owner spoke. "This chat" is that one, also in the turn for another.</summary>
        public string? This;
        /// <summary>Where the steps in that chat begin.</summary>
        public int ChatFrom;
        /// <summary>The last turn was for another chat.</summary>
        public bool NextChat;
        /// <summary>How many steps were done when the AI last got the text of a chat.</summary>
        public int ReadAt = -1;
        /// <summary>What the AI read in each chat, to see later what is new there.</summary>
        public Dictionary<(string, string), (string Title, List<string> Lines)> Pages = new();
        /// <summary>The AI wanted to end with words that it has not read in their chat, and heard so.</summary>
        public bool ToldDue;
        /// <summary>"Send them", "send it": what was prepared goes out, where the words count.</summary>
        public bool SendAll;
        /// <summary>When it typed a message last, on <see cref="clock"/>. 0: never.</summary>
        public long WroteAt;
        /// <summary>The chat had a new message right before the answer to the last one went out.</summary>
        public bool Newer;
        /// <summary>The chat that a click has just left, and those where a letter of the owner came right after that.</summary>
        public (string Who, string Channel, long At)? Leaves;
        public readonly List<(string Who, string Channel, string Letters)> Stained = new();
        /// <summary>Those letters, while the box of that chat is cleaned.</summary>
        public string Stain = "";
        /// <summary>All that the AI was shown, for the amounts of a table.</summary>
        public readonly HashSet<string> Shown = new();
        public bool ToldAmounts;
        /// <summary>What the owner was told of the list when the job ended the last time.</summary>
        public string Known = "";
        /// <summary>What the owner hears of amounts that nobody said, about the table that went in last.</summary>
        public string Nobody = "";
    }

    /// <summary>One of the names may go on where the other ends: "Omar" and "Omar Ali".</summary>
    private static bool Is(string a, string? b) => b is not null && (SendCheck.Same(a, b) || a.StartsWith(b + " ", StringComparison.OrdinalIgnoreCase) || b.StartsWith(a + " ", StringComparison.OrdinalIgnoreCase));

    /// <summary>Words count in this chat: they are for all, or for the one with this name.</summary>
    private static bool For(Who? who, string? chat, string channel) => who is null || (chat is not null && (who.Channel.Length == 0 || who.Channel == channel) && (who.Whole ? SendCheck.Same(who.Name, chat) : Is(who.Name, chat)));
    private static bool For(Job j, Who? who) => For(who, j.Chat, j.Channel);

    private static readonly Regex Channels = new(@"(?<=\s)(?:WhatsApp|Instagram|Messenger|Facebook|Telegram|TikTok|Viber|LINE|WeChat|SMS|E-?mail|Web ?chat|Website|Twilio)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex Opens = new("^clicked (?:row|listitem|treeitem|link) \"(.*)\"", RegexOptions.CultureInvariant);

    /// <summary>The channel stands right after the name.</summary>
    private static string ChannelOf(string row, string who) => Channels.Match(row, Math.Min(who.Length, row.Length)) is { Success: true } m && row[who.Length..m.Index].All(c => !char.IsLetterOrDigit(c)) ? m.Value : "";
    /// <summary>A row goes on with its last message, so without a channel two words are taken for the name.</summary>
    private static string NameOf(string row) => Channels.Match(row) is { Success: true } m ? row[..m.Index].Trim() : string.Join(' ', row.Split(' ').Take(2));
    private static List<string> ChatRows(Shot? shot) => shot?.Targets.Where(t => SendCheck.IsRow(t.Role)).Select(t => t.Label).ToList() ?? new();

    /// <summary>Notes which chat of the inbox is open now.</summary>
    private void Chatting(Job j, Front front, Shot? shot)
    {
        var title = desk.Title(front.Hwnd);
        if (!IsInbox(title)) return;
        j.List ??= new();
        if (SendCheck.Titled(title) is not { } who) return;
        if (j.Mark.Rounds == 0) j.This = who;
        // An older click opened it another time.
        var at = j.Trail.FindLastIndex(s => Opens.Match(s) is { Success: true } m && m.Groups[1].Value.StartsWith(who, StringComparison.OrdinalIgnoreCase));
        if (at < j.ChatFrom) at = -1;
        var rows = ChatRows(shot).Where(r => r.StartsWith(who, StringComparison.OrdinalIgnoreCase)).ToList();
        var channel = at >= 0 ? ChannelOf(Opens.Match(j.Trail[at]).Groups[1].Value, who) : rows.Count == 1 ? ChannelOf(rows[0], who) : "";
        if (who == j.Chat && (channel == j.Channel || channel.Length == 0)) return;
        Close(j);
        var first = j.Chat is null;
        j.NextChat |= !first;
        (j.Chat, j.Channel, j.ChatFrom, j.ToldText, j.ToldDraft) = (who, channel, at >= 0 ? at : j.Trail.Count, false, false);
        // Each request finds the open chat anew. What the one before typed there is still Onyx's.
        if (!first || typed.GetValueOrDefault(front.Hwnd)?.Chat != who) typed.Remove(front.Hwnd);
        j.List.Set(who, channel, ChatState.Seen);
    }

    /// <summary>What it typed for the message that has not gone out. In a list only in the open chat.</summary>
    private static IReadOnlyList<SendCheck.Piece> Pieces(Job j) => SendCheck.Typed(j.Chat is null ? j.Trail : j.Trail.Skip(j.ChatFrom).ToList());

    /// <summary>The job is done with the open chat. A message that was held back there is for the owner now.</summary>
    private static void Close(Job j)
    {
        if (j.List is null || j.Unsent is not { } why) return;
        Put(j, ChatState.NeedsYou, why: "not sent: " + Native.Prefix(why, 60));
        j.Unsent = null;
    }

    private static void Put(Job j, ChatState state, string text = "", string why = "")
    {
        if (j.List is { } list && j.Chat is { } who) list.Set(who, j.Channel, state, text, j.Page?.Lines.LastOrDefault() ?? "", why);
    }

    /// <summary>What the step that sent came to, or the owner's own Enter.</summary>
    private static void Put(Job j) => Put(j, j.Went == Sent.Verified ? ChatState.Sent : ChatState.MaybeSent, j.Message.Text);

    // ---- what the AI gets --------------------------------------------------------------------------------------

    /// <summary>The steps for its next turn. In a list only those in the open chat and its notes: what was written to others is no source for this one.</summary>
    private static IReadOnlyList<string> Steps(Job j)
    {
        if (j.List is not { } list || j.Chat is null) return j.Trail;
        var others = list.Chats.Where(c => (c.Contact, c.Channel) != (j.Chat, j.Channel)).Select(c => $"{Prompt.Quote(c.Contact, 40)} {c.State switch
        {
            ChatState.Sent => "answered", ChatState.MaybeSent => "maybe answered, so never again", ChatState.Draft => "prepared", ChatState.Seen => "not answered", ChatState.Closed => "closed", _ => "left for the owner",
        }}").ToList();
        return j.Trail.Take(j.ChatFrom).Where(s => s.StartsWith("note: ", StringComparison.Ordinal)).Concat(others.Count == 0 ? others : new() { "the other chats: " + string.Join(", ", others) })
            .Concat(j.This is { } spoken && spoken != j.Chat && j.Added.Count == 0 ? new[] { $"when the owner spoke, {Prompt.Quote(spoken, 40)} was open: \"this chat\" is that one" } : Array.Empty<string>()).Concat(j.Trail.Skip(j.ChatFrom)).ToList();
    }

    /// <summary>What the owner added. In a list the words about one chat show only there, and before the AI is there, if it has to go back.</summary>
    private static List<(string, bool)> Additions(Job j) => j.Added.Where(a => a.Text.Length > 0 && (For(j, a.Chat) || (!a.Read && (j.ToldDue || j.List?.Chats.Any(c => For(a.Chat, c.Contact, c.Channel) && c.State != ChatState.Seen) == true))))
        .Select(a => (For(j, a.Chat) ? a.Text : $"(only about {Prompt.Quote(a.Chat!.ToString(), 60)}, whose chat is done: open it again by its name, and read. A wish that is not about this chat gets apart) {a.Text}", a.Sure)).ToList();

    // ---- what the owner adds -----------------------------------------------------------------------------------


    /// <summary>A job wrote this into that chat and left it there.</summary>
    private bool Drafted(string title, string value) => SendCheck.Titled(title) is { } who && jobs.Concat(past).Any(j => j.List is { } list && list.Chats.Any(c => c.Contact == who && list.Draft(who, c.Channel) is { } d && SendCheck.SameText(d.Text, value)));

    private static bool Prepared(Job j) => j.List?.Chats.Any(c => c.State == ChatState.Draft) == true;

    /// <summary>"Send the answer to Omar", whose answer is prepared: without his name it says no more than "send it".</summary>
    private static bool SendsTo(Job j, string text) => j.List is { } list && list.Chats.Where(c => c.State == ChatState.Draft).Select(c => c.Contact).Any(who =>
    {
        bool Names(string said) => Which.Chat(said, new[] { who }, null) == who;
        var parts = Router.Key(who).Split(' ');
        return Names(text) && Asked.Bare(string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Names(w) || parts.Contains(Router.Key(w)) ? "the" : w)));
    });

    /// <summary>The message that it wrote last has not gone out.</summary>
    private bool Waits(Job j) => j.List is { Last: { } last } list ? list.Chats.Any(c => c.Contact == last && c.State == ChatState.Draft)
        : j.Went is null && j.Home is { } home && typed.ContainsKey(home.Hwnd) && SendCheck.Typed(j.Trail).Count > 0;

    /// <summary>The chat that is open in the window of a list.</summary>
    private string? InView(Job j) => Titled(j.Home) is var title && IsInbox(title) ? SendCheck.Titled(title) : null;

    /// <summary>The chat of a list that the words are for: the one they name, else the one that was answered last. Null: all of them, or no chat can be told.</summary>
    /// <param name="unclear">They fit each of these alike.</param>
    private Who? Pick(Job j, string text, out string unclear)
    {
        unclear = "";
        if (j.List is not { } list) return null;
        var all = list.Chats.Select(c => new Who(c.Contact, c.Channel, true)).ToList();
        // The rows of a folder are no customers: "open my drive" was once taken for the chat "Drive", and the AI never read the words.
        foreach (var row in j.Read is { } read && IsInbox(read.Title) ? ChatRows(read.Shot) : new())
        {
            // Without a channel the name is a guess, and so is one of many words: they may be the message.
            var (name, channel) = (NameOf(row), Channels.Match(row).Value);
            var whole = channel.Length > 0 && name.Count(c => c == ' ') < 3;
            if (!all.Exists(k => whole && k.Whole ? SendCheck.Same(k.Name, name) && (k.Channel.Length == 0 || k.Channel == channel) : row.StartsWith(k.Name, StringComparison.OrdinalIgnoreCase))) all.Add(new(name, whole ? channel : "", whole));
        }
        var names = all.Select(a => a.Name).Distinct().ToList();
        var named = Which.Chat(text, names, "") is not "";
        // In a folder "open my drive" is not about the chat that was answered last either.
        if (!named && j.Read is { } at && !IsInbox(at.Title)) return null;
        var who = Which.Chat(text, names, list.Last ?? "");
        if (who is "" or "*") return null;
        if (who is null) { unclear = string.Join(" or ", names.Where(n => Which.Chat(text, new[] { n }, "") == n)); return null; }
        bool Now(string name, params ChatState[] states) => list.Chats.Any(c => c.Contact == name && states.Contains(c.State));
        // "Send it" is the draft that he looks at. "Don't send that one": what is out cannot be held back, so it is about the one that comes, which the AI may not have read yet.
        if (!named && (Asked.Bare(text) ? j.Home?.Hwnd == owner && InView(j) is { } seen && Now(seen, ChatState.Draft) ? seen : null
            : Now(who, ChatState.Sent, ChatState.MaybeSent) && !Asked.For(Act.Send, new[] { text, "send it" }) ? InView(j) ?? j.Chat : null) is { } open) who = open;
        var same = all.FindAll(a => SendCheck.Same(a.Name, who));
        if (same.Count < 2) return same.Count == 0 ? new(who, "", true) : same[0] with { Channel = "" };
        // Two people with one name, on two channels.
        var said = Channels.Match(" " + text).Value;
        var fits = said.Length > 0 ? same.FindAll(s => s.Channel.Equals(said, StringComparison.OrdinalIgnoreCase)) : named ? same
            : same.FindAll(s => list.Chats.Any(c => (c.Contact, c.Channel) == (s.Name, s.Channel) && c.State != ChatState.Seen));
        if (!named && fits.Count > 1 && fits.Find(s => (s.Name, s.Channel) == (j.Chat, j.Channel)) is { } now) return now;
        if (fits.Count == 1) return fits[0];
        unclear = string.Join(" or ", same);
        return null;
    }

    /// <summary>Words added to a list are for one chat, unless they are for all.</summary>
    private Said About(Job j, Said said)
    {
        var who = Pick(j, said.Text, out _);
        // The engine does it itself at the end, so the AI has not to go back for it.
        var sends = Prepared(j) && (Asked.SendsAll(said.Text) || Asked.Bare(said.Text) || SendsTo(j, said.Text));
        j.SendAll |= sends;
        if (sends && Asked.SendsAll(said.Text)) who = null;
        if (who is not null) j.ToldDue = false;
        return said with { Chat = who, Read = sends };
    }

    /// <summary>The AI wants to end, but the owner said something about a chat, and it has not been there since. The second time the owner hears of it.</summary>
    private static bool Owes(Job j)
    {
        // A question of theirs is answered with words, and nothing is left to do in the chat.
        var due = j.Added.FindAll(a => a is { Chat: not null, Read: false, Text.Length: > 0 } && !Onyx.Core.Spoken.Asks(a.Text));
        if (due.Count == 0) return false;
        if (!j.ToldDue) { j.ToldDue = true; j.Trail.Add("failed: not done yet. The owner said something about " + string.Join(", ", due.Select(d => Prompt.Quote(d.Chat!.ToString(), 60)).Distinct())); return true; }
        foreach (var a in due)
        {
            var chat = j.List!.Chats.FirstOrDefault(c => For(a.Chat, c.Contact, c.Channel));
            j.List.Set(chat.Contact ?? a.Chat!.Name, chat.Channel ?? a.Chat!.Channel, ChatState.NeedsYou, why: "you said: " + Native.Prefix(a.Text, 60));
            a.Read = true;
        }
        return false;
    }

    /// <summary>They want something done in the chats themselves. "No, it should say 20" and "open the chat with Omar" do not.</summary>
    private static bool InChats(Job j) => j.Words.Any(w => Asked.ToSend(w) || Asked.Holds(w)) || Asked.For(Act.Close, j.Words);

    /// <summary>The AI ends a list with a click on one more chat, which nobody has read. It is told once for each, and then the chat counts as left.</summary>
    private static bool Unread(Job j)
    {
        if (j.List is not { Chats.Count: > 0 } || j.Trail.Count == 0 || j.ReadAt == j.Trail.Count || !InChats(j) || Opens.Match(j.Trail[^1]) is not { Success: true } click) return false;
        var note = $"failed: not done yet. You opened {Prompt.Quote(click.Groups[1].Value, 60)} and have not read it. It is on the screen now";
        if (j.Trail.Contains(note)) return false;
        j.Trail.Add(note);
        return true;
    }

    private static readonly Regex Puzzled = new(@"\b(?:unclear|not clear|context|not visible|(?:can ?not|can't|could not) (?:see|tell))\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>The AI leaves a customer out because it does not understand, and has seen no more than the last message in the row. It is told once for each.</summary>
    private bool Blind(Job j, Step.Skip skip)
    {
        if (!Puzzled.IsMatch(skip.Why) || !IsInbox(Titled(j.Home)) || j.List?.Chats.Any(c => Is(c.Contact, skip.Name)) == true) return false;
        var note = $"failed: you have not read {Prompt.Quote(skip.Name, 60)}, only the last message. Open that chat by its name and read it, then answer or leave it out";
        if (j.Trail.Contains(note)) return false;
        j.Trail.Add(note);
        return true;
    }

    // ---- what became of a chat ---------------------------------------------------------------------------------

    /// <summary>Reasons that leave nothing to do for the owner.</summary>
    private static readonly Regex Nothing = new(@"\b(?:thank\w*|thanks|no (?:answer|reply|question|message)|nothing to|already|colleague|agent|team ?mate|bot|closed|locked|(?:somebody|someone) else|own (?:text|draft))\b|شكر|زميل", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static void Leave(Job j, Step.Skip skip)
    {
        if (j.List is not { } list) return;
        var state = Nothing.IsMatch(skip.Why) ? ChatState.Skipped : ChatState.NeedsYou;
        if (j.Chat is { } open && Is(open, skip.Name)) Put(j, state, why: skip.Why);
        else if (list.Chats.OrderByDescending(c => SendCheck.Same(c.Contact, skip.Name)).FirstOrDefault(c => Is(c.Contact, skip.Name)) is { Contact: { } who } chat) list.Set(who, chat.Channel, state, why: skip.Why);
        else list.Set(skip.Name, "", state, why: skip.Why);
    }

    /// <summary>
    /// What the pill says at the end of a list. Null: the AI's own words are enough. It was one chat, or nothing became of any since the owner heard
    /// of them, and they did not ask for a message: "2 left" is no answer to "close that conversation".
    /// </summary>
    private static string? Report(Job j)
    {
        if (j.List is not { End: { Length: > 0 } end } list || !(list.Chats.Count > 1 || list.Chats.Any(c => c.State is ChatState.Skipped or ChatState.NeedsYou or ChatState.Dirty))) return null;
        // "Find every chat like that and close it" is no list of answers, so what was only read is not left over.
        if (list.Chats.All(c => c.State is ChatState.Seen or ChatState.Closed) && (j.Closed.Count > 0 || Asked.For(Act.Close, Newly(j)))) return null;
        var news = end != j.Known && list.Chats.Any(c => c.State is not (ChatState.Seen or ChatState.Closed));
        return news || Newly(j).Any(w => Asked.ToSend(w) || Asked.Holds(w)) ? end : null;
    }

    /// <summary>What the owner said since the last time that this job ended.</summary>
    private static List<string> Newly(Job j) => (j.From is { } from ? j.Added.Skip(from.Told).Select(a => a.Text) : j.Words).ToList();

    // ---- closing chats -----------------------------------------------------------------------------------------

    /// <summary>The Close of this chat was pressed, or its Reopen.</summary>
    private static void Shut(Job j, string who, bool again)
    {
        j.Closed.Remove(who);
        if (again) return;
        j.Closed.Add(who);
        // One that was answered or prepared stays that.
        if (j.List is { } list && who == j.Chat && list.Chats.Contains((who, j.Channel, ChatState.Seen))) list.Set(who, j.Channel, ChatState.Closed);
    }

    /// <summary>
    /// The owner always hears which chats were closed, by name, or that none was: a chat that is closed is gone from their list.
    /// "Pressed", because the page does not tell whether it wants a category first.
    /// </summary>
    private static string? Shut(Job j, string? say)
    {
        if (j.Closed.Count == 0) return j.List is { Chats.Count: > 1 } && Asked.For(Act.Close, Newly(j)) ? $"Closed no chat. {say}".Trim() : say;
        if (say is not null && j.Closed.TrueForAll(c => say.Contains(c, StringComparison.OrdinalIgnoreCase))) return say;
        return $"Pressed Close in {(j.Closed.Count == 1 ? "1 chat" : j.Closed.Count + " chats")}: {string.Join(", ", j.Closed)}. {say}".Trim();
    }

    // ---- lasting rules -----------------------------------------------------------------------------------------

    private static readonly Regex InPaint = new(@"(?i)\b(?:open|launch|start|in|use|using|inside)(?: up)?(?: (?:the|ms|microsoft|my))* paint\b(?! (?:style|colou?rs?|strokes?)\b)", RegexOptions.CultureInvariant);



    /// <summary>
    /// "Send them": every chat that was prepared gets what stands in its box now, so also what the owner changed there. Where they wrote again,
    /// the AI prepares a new answer, and it is not sent. False: there are such chats.
    /// </summary>
    private async Task<bool> SendPrepared(Job j)
    {
        j.SendAll = false; j.Told = j.Added.Count;
        var again = new List<Who>();
        foreach (var (who, channel, state) in j.List!.Chats)
        {
            if (state != ChatState.Draft || !Asked.For(Act.Send, j.WordsFor(who, channel))) continue;
            // A letter of theirs from the turn before may stand in this one.
            await Wash(j);
            if (!j.List.Chats.Contains((who, channel, ChatState.Draft))) continue;
            void Needs(string why) => j.List.Set(who, channel, ChatState.NeedsYou, why: why);
            try
            {
                var box = await Enter(j, who, channel);
                (j.Went, j.Page, j.Newer) = (null, j.Pages.TryGetValue((who, channel), out var read) ? read : null, false);
                if (await Perform(j, new Step.Click(box.N), box.Shot) && (await Lost(j) is not { } text || await Perform(j, new Step.Type(box.N, text), box.Shot))
                    && await Perform(j, new Step.Key(new List<string> { "return" }), box.Shot)) continue;
                if (j.Went is not null) Put(j, ChatState.MaybeSent, j.Message.Text);
            }
            catch (Miss) when (j.Newer) { again.Add(new(who, channel, true)); Needs("wrote again"); }
            catch (Miss m) { Needs(m.Text); }
            // It was not the owner who said it, so the answer stays prepared.
            catch (Unasked) { }
            finally { j.Unsent = null; await Release(j); }
        }
        if (again.Count == 0) { Show(j, j.List.End); j.Mark.Said = true; return true; }
        // The words that let the others out do not count for what comes now.
        foreach (var who in again) j.Spoke.Insert(0, ("don't send it", who));
        j.Trail.Add("note: the prepared answers were sent, but not to " + string.Join(", ", again.Select(a => Prompt.Quote(a.Name, 40))) + ", who wrote again. Open each of these by its name, read, type a new answer and leave it in the box. The others are done");
        return false;
    }

    /// <summary>Opens a chat of the list again, without the AI. Returns the box for the customer.</summary>
    private async Task<(Shot Shot, int N)> Enter(Job j, string who, string channel)
    {
        var shot = await Read(j, false, false);
        var rows = Enumerable.Range(0, shot.Targets.Count).Where(i => shot.Targets[i] is var t && SendCheck.IsRow(t.Role) && t.Label.StartsWith(who, StringComparison.OrdinalIgnoreCase) && ChannelOf(t.Label, who) == channel).ToList();
        if (rows.Count != 1) throw new Miss(rows.Count == 0 ? "not in the list any more" : "two chats with this name");
        var steps = j.Trail.Count;
        if (!await Perform(j, new Step.Click(rows[0] + 1), shot)) throw new Miss("the chat did not open");
        for (var tries = 0; ; tries++)
            try
            {
                await Grab(j, null);
                if (await Opened(j, j.Home!) is not null) throw new Miss("the chat did not open");
                var now = await Look(j);
                var title = desk.Title(now.Front.Hwnd);
                var boxes = Safety.Boxes(now.Targets, now.Front.Exe, title);
                var at = Enumerable.Range(0, now.Targets.Count).Where(i => now.Targets[i] is var t && boxes.Contains(t) && !Safety.Internal(t, title)).ToList();
                if (at.Count != 1 || SendCheck.Titled(title) != who) throw new Miss("the chat did not open");
                Chatting(j, now.Front, now);
                j.ChatFrom = steps;
                return (now, at[0] + 1);
            }
            catch (TookOver) when (j.Gives && tries < 10) { await Release(j); j.Touched = false; }
    }

    /// <summary>
    /// A letter of the owner that came right after the job left a chat went into the box there. It is taken out again before anybody sends it.
    /// </summary>
    private async Task Wash(Job j)
    {
        for (var washed = 0; j.Stained.Count > 0; washed++)
        {
            var (who, channel, _) = j.Stained[0];
            // It may have happened there more than once.
            var here = j.Stained.FindAll(s => s.Who == who && s.Channel == channel);
            j.Stained.RemoveAll(here.Contains);
            try
            {
                // Leaving a chat can catch a letter again, for as long as they type.
                if (washed >= 10) throw new Miss("");
                var box = await Enter(j, who, channel);
                var draft = j.List!.Draft(who, channel)?.Text ?? "";
                var (front, label) = (box.Shot.Front, box.Shot.Targets[box.N - 1].Label);
                Step click = new Step.Click(box.N), type = draft.Length > 0 ? new Step.Type(box.N, draft) : click;
                // Mend knows what stood in the box, however often their letters come in between.
                typed.Remove(front.Hwnd); j.Wrote = null;
                j.Stain = here.Aggregate("", (all, s) => Runs(all, s.Letters));
                if (type is Step.Type t) { typed[front.Hwnd] = new(clock.ElapsedMilliseconds, label, draft, false, null, Chat: who); j.Wrote = (t, box.Shot); }
                if (!await Perform(j, click, box.Shot)) throw new Miss("");
                if ((await Task.Run(() => desk.Field(front), j.Token))?.Value is { } value && (draft.Length > 0 ? value.ReplaceLineEndings("\n").TrimEnd('\n') == draft.ReplaceLineEndings("\n").TrimEnd('\n') : SendCheck.Empty(value, label))) continue;
                j.Strays ??= ("", false);
                if (!await Perform(j, type, box.Shot)) throw new Miss("");
            }
            catch (Miss m) { j.List!.Set(who, channel, ChatState.Dirty, why: m.Text == "the chat did not open" ? "" : m.Text); }
            finally { j.Stain = ""; await Release(j); }
        }
    }

    // ---- nothing that nobody said ------------------------------------------------------------------------------

    /// <summary>Right before an answer is typed into a chat of a list. A text says why not.</summary>
    /// <param name="held">What stands in the box.</param>
    private async Task<string?> BeforeAnswer(Job j, Front front, Shot? shot, string? held, string label, string text)
    {
        var rows = ChatRows(shot);
        if (j.Channel.Length > 0 && rows.Count(r => r.StartsWith(j.Chat!, StringComparison.OrdinalIgnoreCase) && ChannelOf(r, j.Chat!) == j.Channel) > 1)
        {
            Put(j, ChatState.NeedsYou, why: "two chats with this name");
            return "two chats have this name and this channel, so leave both to the owner";
        }
        bool Mine(string value) => j.List!.Draft(j.Chat!, j.Channel) is { } draft && SendCheck.SameText(draft.Text, value) || typed.GetValueOrDefault(front.Hwnd) is { } t && (SendCheck.SameText(t.Text, value) || Mixed(value, t.Text, LettersSince(t.At)))
            || (Pieces(j) is { Count: > 0 } pieces && SendCheck.Wrong(value, label, pieces, mail: false) is null);
        // They may have asked to change what stands there.
        if (held is not null && !SendCheck.Empty(held, label) && !Mine(held) && !j.Added.Exists(a => a.Chat is not null && For(j, a.Chat)))
        {
            if (!j.List!.Chats.Contains((j.Chat!, j.Channel, ChatState.Dirty))) Put(j, ChatState.Skipped, why: "your own text is in the box");
            return "the owner's own text is in this box, so leave this chat as it is";
        }
        var title = desk.Title(front.Hwnd);
        if (j.Page is not { } page || Later.Renamed(page.Title, title)) j.Page = page = (title, await Task.Run(() => Both(front).Words, j.Token));
        // The list shows the last messages of the others.
        var lines = page.Lines.Where(l => !rows.Exists(r => !r.StartsWith(j.Chat!, StringComparison.OrdinalIgnoreCase) && r.Contains(l, StringComparison.Ordinal)));
        var made = Facts.Unbacked(text, lines.Concat(j.Words).Concat(Spoken(j)).Concat(settings.Rules).Append(DateTime.Now.DayOfWeek.ToString()));
        if (made.Count == 0) return null;
        var what = string.Join(", ", made.Select(m => Prompt.Quote(m, 30)));
        Put(j, ChatState.NeedsYou, why: string.Join(", ", made) + " was said nowhere");
        return $"{what} stands neither in this chat nor in the owner's words. Answer without it, or leave the chat with skip";
    }

    /// <summary>What the owner said for this job, and for the open chat.</summary>
    private static IEnumerable<string> Spoken(Job j) => j.Added.Where(a => For(j, a.Chat)).Select(a => a.Text).Append(j.Text).Append(j.Asked?.Request ?? "");

    /// <summary>The amounts of a table that only the owner, a customer or a clinic can know and that were neither said nor shown. A times table has none.</summary>
    private IReadOnlyList<string> Unsaid(Job j, string table) => Spoken(j).Any(Facts.Owners) ? Facts.Unbacked(table, j.Words.Concat(Spoken(j)).Concat(j.Shown).Concat(Recent(j))) : Array.Empty<string>();

    /// <summary>The AI hears of them once.</summary>
    private void Amounts(Job j, string table)
    {
        if (j.ToldAmounts || Unsaid(j, table) is not { Count: > 0 } made) return;
        j.ToldAmounts = true;
        throw new Miss("nobody said or showed " + string.Join(", ", made.Take(8).Select(m => Prompt.Quote(m, 30))) + ". Leave these empty, write what is worked out as formulas, and say \"Made it. Tell me the amounts.\"");
    }

    /// <summary>After that they stay out of the table, however often it writes them, and the owner hears why. Only a picture can show what no text tells.</summary>
    private Step.Fill Honest(Job j, Step.Fill fill)
    {
        j.Nobody = "";
        if (!j.ToldAmounts || Unsaid(j, fill.Text) is not { Count: > 0 } made) return fill;
        var what = "Nobody said " + string.Join(", ", made.Take(4)) + (made.Count > 4 ? " and more" : "");
        j.Nobody = what + (j.Looks > 0 ? ", so check the amounts." : ", so I left that empty. Tell me the amounts.");
        if (j.Looks > 0) return fill;
        return fill with { Text = string.Join('\n', fill.Text.Split('\n').Select(row => string.Join('\t', row.Split('\t').Select(cell => made.Any(cell.Contains) && Unsaid(j, cell + "\t").Count > 0 ? "" : cell)))) };
    }
}
