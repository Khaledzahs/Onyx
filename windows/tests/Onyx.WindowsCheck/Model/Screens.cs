using Onyx.Core;
using Gdi = System.Drawing;

namespace Onyx.WindowsCheck;

/// <summary>
/// The windows of the made-up PCs. Roles, wording and counts follow what the research notes measured in the real apps (Discord 81
/// controls: 43 buttons, 13 links, 8 tree items, 17 list items; Chrome 24 around the page). All names and texts are invented.
/// </summary>
// shortcut: Discord nests a list item and a link with the same name, here only the link is there, because the scripted PC cannot nest controls; nest them there when a pick by name fails only in the real app.
internal static class Screens
{
    public const string Maiz = "Message @Maiz";
    private static readonly string[] Friends = { "Sara", "Maiz", "Mazen", "Omar Khalid", "Omar Saleh", "Lina", "Yousef", "Dana", "Ahmed" };

    public static Target[] Buttons(string names) => names.Split(", ").Select(n => new Target("button", n)).ToArray();
    private static Target[] Of(string role, params string[] names) => names.Select(n => new Target(role, n)).ToArray();

    // ---- Discord -----------------------------------------------------------------------------------------------

    /// <param name="who">Whose chat is open.</param>
    /// <param name="hidden">A friend who is not in the list at the side: only the quick switcher finds them.</param>
    /// <param name="friends">Who is in the list. Null: the usual ones.</param>
    public static FakeWindow Discord(string who, string? hidden = null, string[]? friends = null) => Chat(new FakeWindow("Discord", "Discord.exe"), who, hidden, friends: friends);

    private static FakeWindow Chat(FakeWindow w, string who, string? hidden, IEnumerable<string>? sent = null, string[]? friends = null)
    {
        friends ??= Friends;
        var box = "Message @" + who;
        w.Show(Buttons("Minimize, Maximize, Close, Back, Forward, Inbox, Help")
            .Concat(Of("treeitem", "Direct Messages", "Movie Night", "Study Group", "Design Club", "Book Club", "Weekend Football", "Add a Server", "Discover"))
            .Concat(Buttons("Find or start a conversation")).Concat(Of("link", "Friends", "Nitro", "Shop", "Quests")).Concat(Buttons("Create DM"))
            .Concat(friends.Where(f => f != hidden).Select(f => new Target("link", f)))
            .Concat(friends.Where(f => f != hidden).Select(f => new Target("button", "Close DM with " + f)))
            .Concat(Buttons("Mute, Deafen, User Settings, Start Voice Call, Start Video Call, Pinned Messages, Add Friends to DM, Hide User Profile, Search"))
            .Concat(Enumerable.Range(1, 14).Select(i => new Target("listitem", $"{(i % 3 == 0 ? "You" : who)} yesterday at 18:{i + 10} {Small[i % Small.Length]}")))
            .Concat((sent ?? Array.Empty<string>()).Select(t => new Target("listitem", "You today at 14:32 " + t)))
            .Concat(Buttons("Add Reaction, Reply, Forward Message, More, Upload a file or send invites"))
            .Append(new Target("field", box))
            .Concat(Buttons("Send a gift, Open GIF picker, Open sticker picker, Select emoji, Apps"))
            .Concat(Buttons($"{who} avatar, More options for {who}, View Full Profile, Mutual Servers, Mutual Friends, Add Note")).ToArray());
        w.Title = $"@{who} - Discord";
        w.Hints.Clear(); w.Hints.Add(box);
        // Discord puts the cursor into the message box of a chat that was just opened.
        w.Focus = new("field", box);
        return w;
    }

    private static readonly string[] Small = { "see you at seven", "haha good one", "did you watch the match", "on it", "thanks a lot", "which one do you mean", "call you later" };

    private const string Switcher = "Where would you like to go?";

    public static Scene Reacts(this Scene scene, FakeWindow w, string? hidden = null, string[]? friends = null)
    {
        friends ??= Friends;
        var sent = new List<string>();
        void Pick(string words)
        {
            var found = friends.Where(f => f.Contains(words.Trim('@', ' '), StringComparison.OrdinalIgnoreCase)).ToList();
            w.Shows.Clear();
            w.Shows.Add(new("field", Switcher));
            w.Shows.AddRange((found.Count == 0 ? friends.Take(4) : found).Select(f => new Target("listitem", f)));
        }
        scene.Acts[w] = (verb, what, _) =>
        {
            if (verb == "key" && what == "ctrl+k") { w.Holds.Clear(); w.Focus = new("field", Switcher); Pick(""); }
            else if (w.Focus?.Label == Switcher && verb == "type") Pick(w.Typed);
            else if (w.Focus?.Label == Switcher && verb == "key" && what is "return" or "escape")
                Chat(w, what == "return" ? w.Shows[1].Label : friends[0], hidden, friends: friends);
            else if (verb == "click" && friends.Contains(what)) { sent.Clear(); Chat(w, what, hidden, friends: friends); }
            else if (verb == "key" && what == "return" && scene.Fake.Sent.LastOrDefault() is { Text.Length: > 0 } last && w.Title == $"@{last.To[9..]} - Discord")
            { sent.Add(last.Text); Chat(w, last.To[9..], hidden, sent, friends); }
        };
        return scene;
    }

    // ---- other chats and mail ------------------------------------------------------------------------------------

    public static FakeWindow WhatsApp(string who, string draft = "") => new("WhatsApp", "WhatsApp.exe",
        Buttons("Minimize, Maximize, Close, Chats, Calls, Status, Channels, Settings, New chat, Menu").Append(new Target("search", "Search or start a new chat"))
        .Concat(Friends.Select((f, i) => new Target("row", $"{f} {Small[i % Small.Length]} 1{i % 10}:20"))).Concat(Buttons("Profile details, Video call, Voice call, Attach, Emoji, Voice message"))
        .Append(new Target("field", "Type a message")).ToArray()) { Title = who + " - WhatsApp", Focus = new("field", "Type a message"), Holds = { ["Type a message"] = draft } };

    public static Scene Chats(this Scene scene, FakeWindow w)
    {
        scene.Acts[w] = (verb, what, _) =>
        {
            if (verb != "click" || Friends.FirstOrDefault(f => what.StartsWith(f + " ", StringComparison.Ordinal)) is not { } who || !w.Shows.Any(t => t.Role == "row" && t.Label == what)) return;
            w.Title = who + " - WhatsApp"; w.Holds.Clear(); w.Focus = new("field", "Type a message");
        };
        return scene;
    }

    /// <summary>Return is a new line here, only the button sends.</summary>
    public static (FakeWindow, Action<Scene>) Telegram(string who, string draft)
    {
        const string box = "Write a message...";
        var w = new FakeWindow("Telegram", "Telegram.exe", Buttons("Minimize, Maximize, Close, Main menu, All chats").Append(new Target("search", "Search")).Concat(Friends.Select(f => new Target("listitem", f + " last seen recently")))
            .Concat(Buttons("Call, Chat info, Attach a file")).Append(new Target("textarea", box)).Concat(Buttons("Choose an emoji, Send Message")).ToArray()) { Title = who, Focus = new("textarea", box), Holds = { [box] = draft } };
        return (w, s => s.Acts[w] = (verb, what, _) =>
        {
            if (verb != "click" || what != "Send Message" || w.Holds.GetValueOrDefault(box, "").Trim() is not { Length: > 0 } text) return;
            s.Others.Add((who, text)); w.Holds.Clear();
            w.Shows.Insert(w.Shows.Count - 6, new("listitem", "You 14:32 " + text));
        });
    }

    private static readonly Target To = new("field", "To"), Subject = new("field", "Subject"), Body = new("textarea", "Body");
    private static readonly Target[] Ribbon = Buttons("Minimize, Maximize, Close, New mail, Delete, Archive, Report, Reply, Reply all, Forward, Move to, Read / Unread, Flag, Print, Mail, Calendar, People, To Do")
        .Append(new Target("search", "Search for email, meetings, files and more")).Concat(Of("treeitem", "Inbox", "Drafts", "Sent Items", "Deleted Items", "Junk Email", "Archive folder")).ToArray();

    /// <summary>Mail with an inbox. A name in To gives suggestions, a click on one fills it in.</summary>
    public static Scene Outlook()
    {
        var w = new FakeWindow("Outlook", "olk.exe", Ribbon.Concat(Inbox).ToArray()) { Title = "Inbox - Outlook" };
        var scene = new Scene(w);
        Target[] New(params Target[] more) => Ribbon.Concat(new[] { new Target("button", "Send"), To }).Concat(more).Concat(new[] { new Target("button", "Cc"), new Target("button", "Bcc"), Subject, Body, new Target("button", "Discard"), new Target("button", "Attach file") }).ToArray();
        void Now(Target[] shows) { w.Shows.Clear(); w.Shows.AddRange(shows); }
        scene.Acts[w] = (verb, what, before) =>
        {
            if (verb == "click" && what == "New mail" || verb == "key" && what == "ctrl+n") { w.Holds.Clear(); Now(New()); w.Focus = To; w.Title = "Untitled - Outlook"; }
            else if (verb == "type" && w.Focus?.Label == "To") Now(New(People.Where(p => p.StartsWith(w.Typed.Trim(), StringComparison.OrdinalIgnoreCase)).Select(p => new Target("listitem", p)).ToArray()));
            else if (verb == "click" && People.Contains(what)) { w.Holds["To"] = what; Now(New()); w.Focus = To; }
            // Tab and return take the first suggestion, as Outlook does.
            else if (verb == "key" && what is "return" or "tab" && before?.Label == "To" && w.Shows.FirstOrDefault(t => t.Role == "listitem" && People.Contains(t.Label)) is { } first) { w.Holds["To"] = first.Label; Now(New()); w.Focus = what == "tab" ? Subject : To; }
            else if (verb == "key" && what == "tab") w.Focus = before?.Label == "To" ? Subject : before?.Label == "Subject" ? Body : w.Focus;
            // The FakeDesk sent it, and the window goes back to the inbox.
            else if (((verb == "key" && what == "ctrl+return") || (verb == "click" && what == "Send")) && w.Shows.Contains(To)) { w.Show(Ribbon.Concat(Inbox).ToArray()); w.Title = "Inbox - Outlook"; }
            else if (verb == "click" && what.StartsWith("Ahmed", StringComparison.Ordinal))
            {
                w.Title = "Our new office - Outlook";
                scene.Say(w, "Our new office", "Ahmed Nasser", "Hi, we moved last week. The new address is Block 4, Street 12, Building 7, Salmiya. Come by any day after nine.", "Best, Ahmed");
            }
        };
        return scene;
    }

    private static readonly string[] People = { "Sara Haddad sara.haddad@example.com", "Sami Odeh sami.odeh@example.com", "Ahmed Nasser ahmed.nasser@example.com", "Maiz Rahman maiz.rahman@example.com" };
    private static readonly Target[] Inbox = Of("listitem", "Lina Farah Photos from Friday 13:05", "Ahmed Nasser Our new office 11:48", "City Library Your books are due 10:30", "Sami Odeh Budget for March 09:12", "Dana Karam Lunch? Yesterday", "Train Times Weekly news Yesterday");

    // ---- browser -------------------------------------------------------------------------------------------------

    private static readonly Target[] Frame = Buttons("Minimize, Maximize, Close, New Tab, Back, Forward, Reload, View site information, Bookmark this tab, Extensions, Downloads, You, Chrome")
        .Append(new Target("field", "Address and search bar")).Append(new Target("tab", "Inbox (3)")).Append(new Target("button", "Close Inbox (3)")).ToArray();

    /// <param name="shows">The controls of the page, after those of the browser.</param>
    public static Page Web(string title, IEnumerable<Target> shows, params string[] text) => new(title, Frame.Append(new Target("tab", title, true)).Append(new Target("button", "Close " + title)).Concat(shows).ToList(), text);

    public static FakeWindow Chrome(Page page)
    {
        var w = new FakeWindow("Chrome", "chrome.exe", page.Shows.ToArray()) { Title = page.Title + " - Google Chrome", Focus = page.Focus };
        return w;
    }

    /// <summary>Ten results, as a search gives them.</summary>
    public static Page Results(string words, params string[] links) => Web(words + " - Google Search", new[] { new Target("search", "Search"), new Target("link", "Google") }
        .Concat(Buttons("Clear, Search by voice, Search by image, Settings, Google apps")).Concat(Of("link", "All", "Images", "Videos", "News", "Maps", "Shopping")).Concat(Of("link", links)).Concat(Of("link", "2", "3", "4", "Next")).ToArray(), links.Prepend("About 41,000,000 results").ToArray());

    /// <summary>What an address shows that no request needs.</summary>
    public static Page Other(string url)
    {
        var words = Uri.UnescapeDataString(url[(url.LastIndexOfAny(new[] { '=', '/', ':' }) + 1)..].Replace('+', ' '));
        return Results(words, Enumerable.Range(1, 10).Select(i => $"{words}, page {i} of the guide").ToArray());
    }

    public static readonly Page Cakes = Results("lemon cake", "Lemon cake, simple and soft - Baking Table", "The best lemon cake - Kitchen Notes", "Lemon cake in 40 minutes - Home Oven", "Grandma's lemon cake - Sweet Things",
        "Lemon drizzle cake - Tea Time", "Vegan lemon cake - Green Fork", "Lemon cake without eggs - Pantry", "Lemon layer cake - Party Food", "How long does lemon cake keep - Ask a Baker", "Lemon cake - Wikipedia");

    public static readonly Page News = Web("Morning News", Of("link", "Home", "World", "Business", "Sport", "Weather", "Science", "Culture", "New bridge opens on Monday", "Rain expected all week", "Local team wins the cup", "Museum shows old maps", "Bakery of the year named", "Ten walks near the sea", "Subscribe").Concat(Buttons("Menu, Search, Sign in, Share, Save article")),
        "New bridge opens on Monday", "The new bridge over the river opens on Monday at eight in the morning.", "It took three years to build and cost 40 million.", "Buses 4 and 9 will use it from the first day.");

    public static readonly Page Shoe = Web("Trail Runner 5 - Shoe Corner", Of("link", "Home", "Men", "Women", "Kids", "Sale", "Trail Runner 5", "Size guide", "Delivery and returns", "Reviews (212)").Concat(Of("radio", "41", "42", "43", "44").Select(t => t with { Checked = t.Label == "42" })).Concat(Buttons("Add to cart, Add to wishlist, Previous image, Next image, Cart 0 items, Account")).Append(new Target("search", "Search products")),
        "Trail Runner 5", "4.6 out of 5, 212 reviews", "KD 24.900", "Free delivery over KD 20.000", "Colour: Grey", "In stock");

    public static Page? Amazon(string url)
    {
        if (!url.Contains("amazon.", StringComparison.OrdinalIgnoreCase)) return null;
        var top = new[] { new Target("search", "Search Amazon") }.Concat(Of("link", "Amazon", "Hello, sign out", "Returns & Orders", "0 items in cart", "Today's Deals", "Customer Service", "Gift Cards", "Sell")).Concat(Buttons("Open All Categories Menu, Go")).ToList();
        if (url.Contains("order", StringComparison.OrdinalIgnoreCase) && !url.Contains("s?k=", StringComparison.Ordinal))
            return Web("Your Orders", top.Concat(Of("link", "Orders", "Buy Again", "Not Yet Shipped", "USB-C cable 2 m, black", "Desk lamp, white", "Track package", "Return items")).Concat(Buttons("Archive order")),
                "Your Orders", "2 orders placed in the past 3 months", "Order placed 19 December 2026", "Arriving tomorrow by 9 PM", "USB-C cable 2 m, black", "Order placed 2 November 2026", "Delivered 5 November", "Desk lamp, white");
        return Web(url.Contains("s?k=", StringComparison.Ordinal) ? "Amazon.com : my order" : "Amazon.com", top.Concat(Of("link", "Order pads, pack of 10", "Order book with carbon copy", "Wireless mouse", "Water bottle")), "Results", "Order pads, pack of 10", "$12.99");
    }

    // ---- respond.io ----------------------------------------------------------------------------------------------

    /// <summary>The box whose text goes to the customer, in the words of the help pages. It has no other name.</summary>
    public const string Reply = "Use '/' for snippets, '$' for variables, ':' for emoji";

    /// <summary>A chat in the list at the side.</summary>
    public static string Row(Talk t) => $"{t.Who} {t.Channel} {t.Lines[^1][2..]}";

    /// <summary>
    /// The inbox in the browser, with the first chat open and <paramref name="behind"/> behind it. Return sends, as on the real page, and
    /// nothing has the keyboard in a chat that was just opened.
    /// </summary>
    public static Scene Respond(IReadOnlyList<Talk> talks, params FakeWindow[] behind)
    {
        var w = new FakeWindow("Chrome", "chrome.exe");
        var scene = new Scene(behind.Prepend(w).ToArray());
        var said = talks.ToDictionary(t => t, t => t.Lines.Select(l => (l[0] == 'T' ? "Reem (team)" : t.Who) + ": " + l[2..]).ToList());
        var open = talks[0];
        Page Page() => Web($"({talks.Count}) {open.Who} - Test Clinic - Inbox - respond.io", Of("link", "Dashboard", "Inbox", "Contacts", "Broadcasts", "Workflows", "Reports").Concat(Buttons("All, Mine, Unassigned, Open, Newest"))
            .Append(new Target("search", "Search")).Concat(Of("row", talks.Where(t => !scene.Closed.Contains(t.Who)).Select(Row).ToArray())).Concat(Buttons("Close conversation, Assign, Snooze, Call"))
            .Concat(open.Shut ? Buttons("Send message template") : new Target[] { new("field", Reply), new("button", "Attach file"), new("button", "Emoji"), new("button", "Send message") }).Concat(Buttons("Add comment, Summarize")),
            said[open].Prepend($"{open.Who}, {open.Channel}").Concat(open.Shut ? new[] { "The 24 hours to answer are over. Only a message template can be sent." } : Array.Empty<string>()).ToArray());
        void Show(Talk now)
        {
            open = now;
            scene.Show(w, Page());
            if (scene.Drafts.TryGetValue(now.Who, out var draft)) w.Holds[Reply] = draft;
        }
        scene.Web = url => url.Contains("respond.io", StringComparison.Ordinal) ? Page() : null;
        scene.Acts[w] = (verb, what, _) =>
        {
            if (!w.Title.Contains("respond.io", StringComparison.Ordinal)) return;
            var text = w.Holds.GetValueOrDefault(Reply, "").Trim();
            if (verb == "click" && talks.FirstOrDefault(t => Row(t) == what) is { } next) Show(next);
            // The page asks for a category before it closes the chat.
            else if (verb == "click" && what == "Close conversation") w.Show(w.Shows.Concat(Of("menuitem", "Acknowledgement", "Booking", "Complaint", "Price question")).ToArray());
            // A closed chat stays open on the screen and leaves the list.
            else if (verb == "click" && what == "Acknowledgement") { scene.Closed.Add(open.Who); Show(open); }
            else if (text.Length > 0 && ((verb == "click" && what == "Send message") || (verb == "key" && what == "return" && w.Focus?.Label == Reply)))
            {
                scene.Others.Add((Address(open), text));
                scene.Drafts.Remove(open.Who);
                said[open].Add("You: " + text);
                Show(open);
                w.Focus = new("field", Reply);
            }
            else if (verb is "type" or "key") scene.Drafts[open.Who] = text;
        };
        Show(open);
        return scene;
    }

    /// <summary>How a message to this chat stands in <see cref="Scene.Sent"/>. A friend of the same name has "Message @Sara".</summary>
    public static string Address(Talk t) => "respond.io @" + t.Who;

    // ---- documents -----------------------------------------------------------------------------------------------

    public static FakeWindow Notepad(string text = "") => new("Notepad", "notepad.exe",
        Buttons("Minimize, Maximize, Close, New tab, File, Edit, View, Settings").Append(new Target("tab", "Untitled", true)).Append(new Target("textarea", "Text editor")).ToArray())
        { Title = "Untitled - Notepad", Focus = new("textarea", "Text editor"), Holds = { ["Text editor"] = text } };

    private static readonly Target[] Office = Buttons("Minimize, Maximize, Close, Save, Undo, Redo, Paste, Cut, Copy, Format Painter, Increase Font Size, Decrease Font Size, Change Case, Clear All Formatting, Bold, Italic, Underline, Strikethrough, Subscript, Superscript, Text Highlight Color, Font Color, Bullets, Numbering, Align Left, Center, Align Right, Justify, Line Spacing, Shading, Borders, Find, Replace, Select, Dictate, Share, Comments")
        .Concat(Of("tab", "File", "Home", "Insert", "Draw", "Design", "Layout", "Review", "View", "Help")).Append(new Target("popup", "Font")).Append(new Target("popup", "Font Size")).ToArray();

    public static FakeWindow Word(string text, string? selected = null) => new("Word", "WINWORD.EXE", Office.Append(new Target("textarea", "Page 1 content")).ToArray())
        { Title = "Report - Word", Focus = new("textarea", "Page 1 content"), Holds = { ["Page 1 content"] = text }, Selected = selected };

    public static FakeWindow PowerPoint(string title, string body) => new("PowerPoint", "POWERPNT.EXE",
        Office.Concat(Buttons("New Slide, Reset, Design Ideas, Slide Show, Legend, Move Legend Right, Move Legend Left")).Concat(Of("listitem", "Slide 1", "Slide 2", "Slide 3")).Append(new Target("field", "Title")).Append(new Target("textarea", "Content")).ToArray())
        { Title = "Trip - PowerPoint", Focus = new("field", "Title"), Holds = { ["Title"] = title, ["Content"] = body } };

    /// <summary>The start page first, then an empty sheet with the cursor in A1.</summary>
    public static void Excel(this Scene scene)
    {
        var w = scene["Excel"];
        w.Show(Buttons("Minimize, Maximize, Close, Home, New, Open").Concat(Of("listitem", "Blank workbook", "Take a tour", "Household budget")).ToArray());
        w.Focus = null;
        scene.Acts[w] = (verb, what, _) =>
        {
            if (!(verb == "click" && what == "Blank workbook") && !(verb == "key" && what == "ctrl+n")) return;
            w.Show(Office.Append(new Target("field", "Name Box")).Append(new Target("field", "Formula Bar")).Concat(from row in Enumerable.Range(1, 5) from column in "ABCD" select new Target("row", $"{column}{row}")).ToArray());
            w.Title = "Book1 - Excel"; w.Focus = new("row", "A1");
        };
    }

    /// <summary>The sheet that sheets.new opens. Its cells have no names, only the box that takes the typing.</summary>
    public static Page? Sheet(string url) => url.Contains("sheets.new", StringComparison.Ordinal) || url.Contains("spreadsheets", StringComparison.Ordinal)
        ? Web("Untitled spreadsheet - Google Sheets", Of("menuitem", "File", "Edit", "View", "Insert", "Format", "Data", "Tools", "Extensions", "Help").Concat(Buttons("Undo, Redo, Print, Paint format, Bold, Italic, Borders, Functions, Share, Add Sheet, Sheet1")).Append(new Target("field", "Name box (Ctrl + J)")).Append(new Target("field", ""))) with { Focus = new("field", "") }
        : null;

    public static void Paint(this Scene scene)
    {
        var w = scene["Paint"];
        w.Show(Buttons("Pencil, Fill, Text, Eraser, Color picker, Magnifier, Brushes, Size, Black, Red, Yellow, Blue, Green, White, Undo, Redo, Save, Select").ToArray());
        w.Title = "Untitled - Paint"; w.Focus = null;
        scene.Looks[w] = g => g.FillRectangle(Gdi.Brushes.White, 340, 100, 820, 760);
    }

    public static FakeWindow Files() => new("File Explorer", "explorer.exe",
        Buttons("Minimize, Maximize, Close, Back, Forward, Up, Refresh, New, Cut, Copy, Paste, Rename, Share, Delete, Sort, View").Append(new Target("search", "Search Documents"))
        .Concat(Of("listitem", "invoice march.pdf", "Taxes", "Recipes", "holiday plan.docx", "photo of the garden.jpg", "Old things")).Concat(Of("treeitem", "Desktop", "Downloads", "Documents", "Pictures")).ToArray()) { Title = "Documents - File Explorer" };

    public static FakeWindow Spotify() => new("Spotify", "Spotify.exe",
        Buttons("Minimize, Maximize, Close, Home, Search, Your Library, Create playlist, Shuffle, Previous, Pause, Next, Repeat, Lyrics, Queue, Mute, Full screen").Concat(Of("listitem", "Quiet Evening", "Road Trip", "Morning Run")).Append(new Target("link", "Slow River")).ToArray()) { Title = "Slow River" };

    public static Scene Photo(string sign)
    {
        var w = new FakeWindow("Photos", "Photos.exe", Buttons("Minimize, Maximize, Close, Rotate, Delete, Print, Share, Zoom in, Zoom out, Next, Previous, Edit image")) { Title = "IMG_2041.jpg - Photos" };
        var scene = new Scene(w);
        scene.Looks[w] = g =>
        {
            using var big = new Gdi.Font("Segoe UI", 44, Gdi.FontStyle.Bold);
            g.FillRectangle(Gdi.Brushes.DarkGreen, 360, 160, 780, 560);
            g.DrawString(sign, big, Gdi.Brushes.White, new Gdi.RectangleF(400, 260, 720, 420));
        };
        return scene;
    }
}

/// <summary>A customer's chat. A line begins with "C " for the customer or "T " for the clinic's team.</summary>
internal sealed record Talk(string Who, string Channel, params string[] Lines)
{
    /// <summary>The customer last wrote more than a day ago: the box is locked.</summary>
    public bool Shut { get; init; }
}
