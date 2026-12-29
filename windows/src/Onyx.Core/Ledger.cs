namespace Onyx.Core;

/// <summary>What became of one chat of a list. Dirty: letters stand in its box that nobody meant to send. MaybeSent: it may have gone out, so its text is never typed again. Closed: its Close was pressed, and nothing else came of it.</summary>
public enum ChatState { Seen, Skipped, Draft, Dirty, Sent, MaybeSent, NeedsYou, Closed }

/// <summary>The chats of one list job: what was written to whom, and what is left for the owner. A chat is its contact's full name and its channel. In memory only.</summary>
public sealed class Ledger
{
    private sealed class Chat
    {
        public required (string, string) Key;
        public required string Contact, Channel;
        public ChatState State;
        public string Text = "", LastMessage = "", Why = "";
        /// <summary>Every text that went out there, or may have.</summary>
        public readonly List<string> Out = new();
    }

    /// <summary>In the order in which they were seen. The pill reads while the job writes.</summary>
    private readonly List<Chat> chats = new();
    private Chat? last;

    /// <summary>The whole name with its signs: "Sara 🌸" and "Sara" are two people.</summary>
    private static string Name(string s) => string.Join(' ', Text.Fold(s).ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private Chat? Find(string contact, string channel) => chats.Find(c => c.Key == (Name(contact), Name(channel)));

    /// <summary>Seen again, a chat keeps its state. One that may have gone out stays that way until it is known to be sent, or needs the owner for more.</summary>
    /// <param name="text">What was written. Without it the last text stays, as when a draft is sent.</param>
    /// <param name="lastMessage">The newest message there when the text was written.</param>
    /// <param name="why">Why it was skipped or needs the owner.</param>
    public void Set(string contact, string channel, ChatState state, string text = "", string lastMessage = "", string why = "")
    {
        lock (chats)
        {
            var chat = Find(contact, channel);
            if (chat is null) chats.Add(chat = new Chat { Key = (Name(contact), Name(channel)), Contact = contact.Trim(), Channel = channel.Trim() });
            else if (state == ChatState.Seen || (chat.State == ChatState.MaybeSent && state is not (ChatState.Sent or ChatState.MaybeSent or ChatState.NeedsYou))) return;
            (chat.State, chat.Why) = (state, why);
            if (text.Length > 0) chat.Text = text;
            if (lastMessage.Length > 0) chat.LastMessage = lastMessage;
            if (state is ChatState.Sent or ChatState.MaybeSent && chat.Text.Length > 0) chat.Out.Add(chat.Text);
            if (state is ChatState.Sent or ChatState.MaybeSent or ChatState.Draft) last = chat;
        }
    }

    /// <summary>This text went out in that chat, or may have.</summary>
    public bool WasSent(string contact, string channel, string text) { lock (chats) return Find(contact, channel)?.Out.Any(o => SendCheck.SameText(o, text)) == true; }

    /// <summary>What was prepared there and can go out. Null after stray letters: that chat is prepared again.</summary>
    public (string Text, string LastMessage)? Draft(string contact, string channel) { lock (chats) return Find(contact, channel) is { State: ChatState.Draft } c ? (c.Text, c.LastMessage) : null; }

    /// <summary>The chat that was answered last, or prepared.</summary>
    public string? Last { get { lock (chats) return last?.Contact; } }

    /// <summary>All of them, in the order in which they were seen.</summary>
    public IReadOnlyList<(string Contact, string Channel, ChatState State)> Chats { get { lock (chats) return chats.Select(c => (c.Contact, c.Channel, c.State)).ToList(); } }

    private List<Chat> In(params ChatState[] states) => chats.Where(c => states.Contains(c.State)).ToList();
    private List<Chat> Open => In(ChatState.NeedsYou, ChatState.MaybeSent, ChatState.Dirty);
    private static string Need(int n) => n == 1 ? "1 needs you" : $"{n} need you";

    /// <summary>For the pill: "3 of 9 sent · 1 needs you".</summary>
    public string Line
    {
        get
        {
            lock (chats)
            {
                if (chats.Count == 0) return "";
                var (sent, drafts, open) = (In(ChatState.Sent).Count, In(ChatState.Draft).Count, Open.Count);
                return (sent > 0 ? $"{sent} of {chats.Count} sent" : drafts > 0 ? $"{drafts} of {chats.Count} prepared" : $"0 of {chats.Count}") + (open > 0 ? " · " + Need(open) : "");
            }
        }
    }

    /// <summary>Said at the end: "Answered 8. 2 need you: Omar (price of whitening), Lina (a new time)."</summary>
    public string End
    {
        get
        {
            string Names(List<Chat> all) => string.Join(", ", all.Take(5).Select(c =>
            {
                var why = c.Why.Length > 0 ? c.Why : c.State switch { ChatState.MaybeSent => "check if it went out", ChatState.Dirty => "stray letters in the box", _ => "" };
                return c.Contact + (chats.Any(o => o != c && o.Key.Item1 == c.Key.Item1) ? " on " + c.Channel : "") + (why.Length > 0 ? $" ({why})" : "");
            })) + (all.Count > 5 ? $" and {all.Count - 5} more" : "");
            lock (chats)
            {
                var (sent, drafts, skipped, open, left) = (In(ChatState.Sent).Count, In(ChatState.Draft).Count, In(ChatState.Skipped), Open, In(ChatState.Seen).Count);
                return string.Join(' ', new[]
                {
                    sent > 0 ? $"Answered {sent}." : "", drafts > 0 ? $"Prepared {drafts}{(sent > 0 ? ", not sent" : "")}." : "",
                    // Only where it is certain.
                    drafts > 0 && sent == 0 && In(ChatState.MaybeSent).Count == 0 ? "Nothing sent." : "",
                    skipped.Count > 0 ? $"Skipped {skipped.Count}: {Names(skipped)}." : "",
                    open.Count > 0 ? $"{Need(open.Count)}: {Names(open)}." : "", left > 0 ? $"{left} left." : "",
                }.Where(s => s.Length > 0));
            }
        }
    }
}
