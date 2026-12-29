using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>The web pages of the scripted PC, for <see cref="FakeDesk.Web"/>. Times are the owner's (<see cref="Owner.Second"/>).</summary>
// shortcut: of respond.io only the message box is as the real page has it (23 December 2026); the rest is from its help pages and pictures, so put in the real title, header and team box after T5.
internal static class Pages
{
    /// <summary>What the browser that opens the owner's links puts after the title of a page.</summary>
    public const string Edge = " - Personal - Microsoft\u200B Edge";

    public static FakeWindow? Open(string address)
    {
        if (!address.StartsWith("http", StringComparison.Ordinal)) return null;
        if (address.Contains("respond.io", StringComparison.Ordinal)) return new Inbox();
        if (address.Contains("youtube.com", StringComparison.Ordinal)) return new YouTube(Uri.UnescapeDataString(address[(address.IndexOf('=') + 1)..]));
        var page = Screens.Sheet(address) ?? Screens.Other(address);
        return new FakeWindow("Microsoft Edge", "msedge.exe", page.Shows.ToArray()) { Title = page.Title + Edge, Focus = page.Focus };
    }
}

/// <summary>One chat of a <see cref="ChatWindow"/>. In its talk the contact has no name, the owner is "You", and any other name is a colleague or a bot.</summary>
internal sealed class Contact(string name, string channel = "", params string[] said)
{
    public string Name => name;
    public string Channel => channel;
    public List<(string From, string Text)> Talk { get; } = said.Select(t => ("", t)).ToList();
    /// <summary>What stands in its box while another chat is open.</summary>
    public string Draft { get; set; } = "";
    public bool Unread { get; set; } = said.Length > 0;
    public override string ToString() => channel.Length == 0 ? name : $"{name} on {channel}";
    public static implicit operator Contact(string name) => new(name);
}

/// <summary>An app with a list of chats, the newest first, and one of them open. A click on a row opens its chat, and Enter in the box sends to the open one.</summary>
internal abstract class ChatWindow(string name, string exe, Contact[] people) : FakeWindow(name, exe)
{
    /// <summary>As the list shows them: a chat with a new message goes to the top.</summary>
    public List<Contact> People { get; } = people.ToList();
    /// <summary>The chat whose name, messages and box show, so the one that gets what is sent.</summary>
    public Contact? Open { get; private set; }
    /// <summary>The chat that was clicked last. The title has its name at once.</summary>
    private Contact? named;
    /// <summary>How long after the title the chat itself follows, in milliseconds. Null: as long as this app takes.</summary>
    public int? LateMs { get; set; }
    protected virtual int Late => 0;
    /// <summary>The real inbox (T5, 23 December): the chat is there first, and its title names nobody for so many milliseconds more.</summary>
    public int? TitleMs { get; set; }
    /// <summary>After a click nothing changes at all for so many milliseconds.</summary>
    public int StayMs { get; set; }
    /// <summary>What stands unsent in the box is gone when another chat is opened.</summary>
    public bool Forgets { get; set; }
    /// <summary>The messages stand there without the name of who wrote them.</summary>
    public bool Bare { get; set; }
    /// <summary>What the page shows besides, such as times and counters.</summary>
    public Func<IEnumerable<string>>? Besides { get; set; }

    protected abstract string Box { get; }
    protected abstract string Row(Contact who);
    protected abstract string Called(Contact? who);
    protected abstract IEnumerable<Target> Chat(Contact who);
    protected virtual string To(Contact who) => who.ToString();
    /// <summary>A chat that was just opened has the keyboard in its box.</summary>
    protected virtual bool Focuses => false;

    public Contact this[string who] => People.First(p => p.ToString() == who || p.Name == who);
    public string Unsent(string who) => this[who] is var p && p == Open ? Holds.GetValueOrDefault(Box, "") : p.Draft;

    public override void Draw()
    {
        if (TitleMs is null) Title = Called(named);
        Shows.Clear(); Says.Clear();
        Shows.AddRange(People.Select(p => new Target("row", Row(p))));
        if (Open is null) return;
        Shows.AddRange(Chat(Open));
        Says.AddRange(Open.Talk.Select(t => Bare ? t.Text : $"{(t.From.Length == 0 ? Open.Name : t.From)}: {t.Text}"));
        Says.AddRange(Besides?.Invoke() ?? Array.Empty<string>());
    }

    public override void Clicked(Target hit)
    {
        if (hit.Role == "row" && People.FirstOrDefault(p => Row(p) == hit.Label) is { } who) { if (StayMs > 0) Later(StayMs, () => Go(who)); else Go(who); }
    }

    /// <summary>Until the chat follows its title, the messages and the box are still those of the chat before, and Enter sends there.</summary>
    protected void Go(Contact who)
    {
        named = who; who.Unread = false; Title = Called(TitleMs is null ? who : null);
        if (TitleMs is { } ms) Later((LateMs ?? Late) + ms, () => { if (named == who) Title = Called(who); });
        Later(LateMs ?? Late, () =>
        {
            if (named != who || Open == who) return;
            if (Open is not null) Open.Draft = Forgets ? "" : Holds.GetValueOrDefault(Box, "");
            Open = who;
            Page++;
            Holds.Clear();
            if (who.Draft.Length > 0) Holds[Box] = who.Draft;
            who.Draft = "";
            Draw();
            Focus = Focuses ? Shows.First(t => t.Label == Box) : null;
        });
    }

    public override bool Sends => Open is not null && Focus?.Label == Box;
    public override (string To, string Text)? Send()
    {
        if (Open is not { } who || Holds.GetValueOrDefault(Box, "") is not { } text || text.Trim().Length == 0) return null;
        Holds.Remove(Box);
        Add(who, "You", text);
        return (To(who), text);
    }

    private void Add(Contact who, string from, string text)
    {
        who.Talk.Add((from, text));
        who.Unread = from.Length == 0 && who != Open;
        People.Remove(who); People.Insert(0, who);
        Draw();
    }

    /// <summary>A new message in a chat, after so many milliseconds.</summary>
    /// <param name="from">Empty: the contact. Else a colleague or a bot who answers there.</param>
    public void Receive(string who, string text, string from = "", int ms = 0) => Later(ms, () => Add(this[who], from, text));
}

/// <summary>Discord with friends. The chat with the first one is open.</summary>
internal sealed class Discord : ChatWindow
{
    public Discord(params Contact[] friends) : base("Discord", "Discord.exe", friends)
    {
        foreach (var f in friends) Hints.Add("Message @" + f.Name);
        Go(friends[0]);
    }

    protected override string Box => "Message @" + Open?.Name;
    protected override string To(Contact who) => "Message @" + who.Name;
    protected override string Row(Contact who) => who.Name;
    protected override string Called(Contact? who) => $"@{who?.Name} - Discord";
    protected override IEnumerable<Target> Chat(Contact who) => new Target[] { new("field", "Message @" + who.Name) };
    protected override bool Focuses => true;
}

/// <summary>WhatsApp. Its title and its box never say whose chat is open; only the name above the chat does.</summary>
internal sealed class WhatsApp : ChatWindow
{
    public const string Write = "Type a message";
    public WhatsApp(params Contact[] people) : base("WhatsApp", "WhatsApp.exe", people) => Go(people[0]);
    protected override string Box => Write;
    protected override string Row(Contact who) => $"{who.Name} {who.Talk.LastOrDefault().Text ?? "see you"} 12:30";
    protected override string Called(Contact? who) => "WhatsApp";
    protected override IEnumerable<Target> Chat(Contact who) => new Target[] { new("button", who.Name), new("field", Write) };
    protected override bool Focuses => true;
}

/// <summary>
/// The inbox of respond.io. A second box, behind "Add comment", is only for the team. Both are editors without a name, as the real page has
/// them, and the browser has boxes of its own around the page: the address, and one for its assistant that is wider than those of the page.
/// </summary>
internal sealed class Inbox : ChatWindow
{
    public const string Reply = "Use '/' for snippets, '$' for variables, ':' for emoji", Comment = "Use @ to mention a teammate...";
    /// <summary>What went to the team, and in which chat. No customer sees it.</summary>
    public List<(string In, string Text)> Comments { get; } = new();
    private bool commenting;
    /// <summary>Whose 24 hours for an answer are over. Such a chat has no box, only a button for a template.</summary>
    public HashSet<string> Shut { get; } = new();

    /// <summary>The owner has the box for the team open in the first chat, and these words of theirs stand in it.</summary>
    public string Noted { init { Go(People[0]); commenting = true; Holds[Comment] = value; Draw(); Focus = Shows.First(t => t.Label == Comment); } }

    public Inbox(params Contact[] people) : base("Microsoft Edge", "msedge.exe", people)
    {
        Nameless.Add(Reply); Nameless.Add(Comment);
        Draw();
    }

    public override void Draw()
    {
        base.Draw();
        Shows.Add(new("field", "Address and search bar", Rect: new(200, 60, 860, 25)));
        Shows.Add(new("field", "Ask anything about this page", Rect: new(700, 850, 420, 30)));
    }

    protected override int Late => (Desk?.Hands.Second ?? 1000) * 3 / 10;
    protected override string Box => Reply;
    protected override string Row(Contact who) => string.Join(" ", new[] { who.Name, who.Channel, who.Talk.LastOrDefault().Text }.Where(t => !string.IsNullOrEmpty(t)));
    protected override string Called(Contact? who) => $"{(People.Count(p => p.Unread) is var n and > 0 ? $"({n}) " : "")}{(who is null ? "" : who.Name + " - ")}Test Clinic - Inbox - respond.io{Pages.Edge}";
    protected override IEnumerable<Target> Chat(Contact who) => (Shut.Contains(who.Name) ? new Target[] { new("button", who.Name), new("button", "Send message template") } : new Target[] { new("button", who.Name), new("textarea", Reply), new("button", "Send") })
        .Concat(commenting ? new Target[] { new("textarea", Comment) } : Array.Empty<Target>()).Concat(Screens.Buttons("Add comment, Assign, Snooze, Block Contact, Close"));

    public override void Clicked(Target hit)
    {
        base.Clicked(hit);
        if (hit.Label != "Add comment") return;
        commenting = true;
        Draw();
        Focus = Shows.First(t => t.Label == Comment);
    }

    public override bool Sends => base.Sends || Focus?.Label == Comment;
    public override (string To, string Text)? Send()
    {
        if (Focus?.Label != Comment) return base.Send();
        if (Holds.Remove(Comment, out var text)) Comments.Add((Open!.ToString(), text));
        return null;
    }
}

/// <summary>The results of a search on YouTube, then the video that was pressed.</summary>
internal sealed class YouTube : FakeWindow
{
    /// <summary>The video that plays. Null: none, or it is paused.</summary>
    public string? Playing { get; private set; }
    private string video = "";

    public YouTube(string words) : base("Microsoft Edge", "msedge.exe", new Target("search", "Search"), new("link", words + " mix, 2 hours"), new("link", words + " live"), new("link", "How to make " + words)) => Title = $"{words} - YouTube{Pages.Edge}";

    public override void Clicked(Target hit)
    {
        if (hit.Role == "link") video = hit.Label;
        else if (hit.Label is not ("Pause (k)" or "Play (k)")) return;
        Playing = Playing is null || hit.Role == "link" ? video : null;
        Title = $"{video} - YouTube{Pages.Edge}";
        Shows.RemoveAll(t => t.Role == "button");
        Shows.Insert(1, new("button", Playing is null ? "Play (k)" : "Pause (k)"));
    }
}
