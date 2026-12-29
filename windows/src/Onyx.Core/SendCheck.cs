using System.Globalization;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// The rules around a step that sends: is this the chat that was meant, does the box hold what was typed, and did it leave the box.
/// Who is meant comes from the steps of the request (<see cref="Done.Steps"/>), never from the owner's words, which may be misheard.
/// </summary>
public static partial class SendCheck
{
    private const RegexOptions O = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline;

    // ---- who ---------------------------------------------------------------------------------------------------

    private static readonly Regex Tagged = new(@"(?:^|\s)(@|#)(\S.*)$", O);
    private static readonly Regex Plainly = new(@"^\W*(?:(?:send|write|type)\s+)?(?:(?:a|your|new|direct)\s+)*(?:(?:message|reply|dm)\s+(?:to\s+)?|(?:chat\s+with|write\s+to)\s+)\W*(\w.*)$", O);
    /// <summary>What can follow "Message" and is no person: parts of an app, and the AIs, whose box has one name in every chat.</summary>
    private static readonly HashSet<string> Nobody = new(StringComparer.OrdinalIgnoreCase)
    {
        "body", "text", "input", "field", "box", "content", "contents", "editor", "composer", "area", "here", "message", "options", "all", "everyone", "thread", "group", "channel", "team",
        "chatgpt", "claude", "gemini", "copilot", "grok", "perplexity", "deepseek", "meta", "ai",
    };

    /// <summary>Whose chat a message box says it is: "Message @Maiz", "Message Maiz Ahmed", "Reply to Maiz". A channel keeps its #. Null when it does not say.</summary>
    public static string? Person(string label)
    {
        if (Tagged.Match(label) is { Success: true } t) return (t.Groups[1].Value == "#" ? "#" : "") + t.Groups[2].Value.TrimEnd();
        if (Plainly.Match(label) is not { Success: true } m) return null;
        var name = m.Groups[1].Value.TrimEnd(' ', '.', '…', '"', '”');
        // "Message your team", "Reply to thread": a name begins with a capital, or in a script that has none.
        return char.IsLower(name[0]) || Nobody.Contains(Regex.Match(name, @"^\w+").Value) ? null : name;
    }

    private static readonly Regex AtTitle = new(@"(?:^|\s)@(\S.*?)(?:\s+[-–—|]\s.*)?$", O);

    /// <summary>"(5) Maiz Test - Test Clinic - Inbox - respond.io". Without an open chat the name is missing.</summary>
    private static readonly Regex InboxTitle = new(@"^(?:\(\d+\+?\)\s*)?(\S.*)\s[-–—|]\s\S.*?\s[-–—|]\sInbox\s[-–—|]\srespond\.io(?=$|\s[-–—|]\s|\sand\s\d)", O);

    /// <summary>Whose chat a window title says it is: "@Maiz - Discord", or the one open on respond.io. Any other title may name a page, a server or a list.</summary>
    public static string? Titled(string title) =>
        InboxTitle.Match(title) is { Success: true } i ? i.Groups[1].Value.TrimEnd() : AtTitle.Match(title) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>
    /// The box is clearly somebody else's. A row can hold more than the name, such as the last message, and a box a longer name, so either
    /// may contain the other in whole words. A channel or a group holds the names of people who would not get the message alone, so only a row
    /// with all of its name will do. Not knowing is not a no.
    /// </summary>
    /// <param name="group">The box is known to be that of a group.</param>
    public static bool Other(string? box, string? meant, bool group = false)
    {
        var (a, b) = (Router.Key(box ?? ""), Router.Key(meant ?? ""));
        if (a.Length == 0 || b.Length == 0) return false;
        var many = group || Many(box!);
        // The steps keep the first 50 characters of a label only.
        return !Has(b, a) && (many || !Has(a, b)) && !((many ? meant!.Length >= 50 : b.Length >= 12) && a.StartsWith(b, StringComparison.Ordinal));
    }

    private static bool Has(string all, string part) => $" {all} ".Contains($" {part} ", StringComparison.Ordinal);

    /// <summary>A chat in a list of chats is one of these.</summary>
    public static bool IsRow(string role) => role is "row" or "listitem" or "treeitem" or "link";

    /// <summary>The same name, letter for letter. A name without letters or digits is never the same.</summary>
    public static bool Same(string? a, string? b) => Router.Key(a ?? "") is { Length: > 0 } key && key == Router.Key(b ?? "");

    private static readonly Regex Row = new("^clicked ([\\w ]+?) \"(.*)\"", O), Box = new("^clicked (?:field|textarea) \"(.*)\"", O);
    /// <summary>Steps after which the same chat is still open.</summary>
    private static readonly Regex Stays = new(@"^(typed|clicked|scrolled|note|failed|stopped|refused|not asked|did not|stuck|the owner (used|spoke)|the page did not|pressed (shift\+return|ctrl\+a|delete|forwarddelete|home|end|escape)$)", O);
    private static readonly Regex Answers = new("^clicked (?:button|menuitem|menu|tab|popup|link) \"\\W*(?:reply|comment)\\b", O);
    /// <summary>A chat can be a link too, and "Maiz sent a photo" is one, so a link has to begin with the word.</summary>
    private static readonly Regex Attaches = new("^clicked (?:(?:button|menuitem|menu|tab|popup) \".*\\b(?:upload|attach\\w*|browse|files?|photos?|gifs?|emojis?|stickers?)|link \"\\W*(?:upload|attach|browse))\\b", O);
    /// <summary>The buttons on a file that waits in a message box. They are gone once it was sent.</summary>
    // shortcut: these are Discord's names in English; add those of another app or language when a file there is not confirmed.
    private static readonly Regex OnFile = new(@"^\W*(?:remove|modify|spoiler) attachment\b", O);
    /// <summary>A picture or another file waits in the message box, which no reading of its text tells.</summary>
    public static bool Attached(IReadOnlyList<Target> all) => all.Any(t => t.Role == "button" && OnFile.IsMatch(t.Label));
    /// <summary>What opens after this has no name yet.</summary>
    private static readonly Regex Begins = new("^clicked (?:button|menuitem|tab|link) \"\\W*new (?:chat|conversation)\\b", O);
    private static readonly Regex Mention = new("^typed \"(?:.*\\s)?([@#]\\w+)\"$", O);

    /// <summary>The row at <paramref name="i"/> was picked from the names that show while "@Ma" is typed. Returns what was typed for it.</summary>
    private static string? Mentions(IReadOnlyList<string> steps, int i) =>
        i > 0 && Row.Match(steps[i]) is { Success: true } row && IsRow(row.Groups[1].Value) && Mention.Match(steps[i - 1]) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The row is no chat: a link that does something, a message that got a reply, a name in the text of the box, or a file.</summary>
    /// <param name="one">The box is one person's. Their messages begin with their name, so a row with another one is another chat.</param>
    private static bool Inside(IReadOnlyList<string> steps, int i, bool one, string held) =>
        Answers.IsMatch(steps[i]) || Attaches.IsMatch(steps[i])
        || (!one && steps.Skip(i + 1).FirstOrDefault(s => s.StartsWith("clicked", StringComparison.Ordinal)) is { } next && Answers.IsMatch(next))
        // The app's own search takes "@Maiz" too, but then the box does not hold it.
        || (Mentions(steps, i) is { } part && held.Contains(part, StringComparison.OrdinalIgnoreCase))
        || steps.Take(i).Reverse().TakeWhile(s => Stays.IsMatch(s)).Any(s => Attaches.IsMatch(s));

    /// <summary>The box of a channel or a group, by whose chat it says it is.</summary>
    public static bool Many(string person) => person.StartsWith('#') || person.Contains(',');

    /// <summary>
    /// The box of a group in Discord. This rests on Discord's own names for its boxes: "Message @Maiz" for a person and "Message #general" for a
    /// channel, so a box with neither sign is a group. Other apps write a person without a sign.
    /// </summary>
    /// <param name="place">The program, and for a browser the title of its window.</param>
    public static bool Group(string label, string place) => place.Contains("discord", StringComparison.OrdinalIgnoreCase) && !Tagged.IsMatch(label) && Person(label) is not null;

    /// <summary>Who the message is meant for: the row clicked last, or the box a step named after it. Null when neither says, or something else may have opened since.</summary>
    /// <param name="names">The names the plan gave to controls it found later, by step. They are cleaner than a row, which can hold the last message too.</param>
    /// <param name="label">The message box, and what it holds.</param>
    /// <param name="old">The step with this number did not open the chat of this box: it was there before. So a click on the box does not say who is meant.</param>
    // An older row that does name the open chat proves nothing: after Khaled the AI may have clicked Maiz, and the app hangs.
    public static string? Who(IReadOnlyList<string> steps, IReadOnlyDictionary<int, string> names, string label = "", string? held = null, Func<int, bool>? old = null)
    {
        string? boxed = null;
        var one = Person(label) is { } open && !Many(open);
        for (int i = steps.Count - 1; i >= 0; i--)
        {
            var name = names.GetValueOrDefault(i);
            if (Row.Match(steps[i]) is { Success: true } row && IsRow(row.Groups[1].Value) && !Begins.IsMatch(steps[i]))
            {
                if (Inside(steps, i, one, held ?? "")) continue;
                var (role, text) = (row.Groups[1].Value, row.Groups[2].Value);
                if (name is null || !Step.Fits(name, new Target(role, text))) name = text;
                else if (name.StartsWith(role + " ", StringComparison.OrdinalIgnoreCase)) name = name[(role.Length + 1)..];
                return boxed is not null && !(old?.Invoke(i) == true && Other(boxed, name)) ? boxed : name;
            }
            if (Box.Match(steps[i]) is { Success: true } box) name = box.Groups[1].Value;
            else if (!steps[i].StartsWith("typed", StringComparison.Ordinal)) name = null;
            boxed ??= name is null ? null : Person(name);
            if (!Stays.IsMatch(steps[i]) || Begins.IsMatch(steps[i])) break;
        }
        return boxed;
    }

    /// <summary>The name at the start of the row that was clicked shows outside the lists now, as it does above an open chat.</summary>
    /// <param name="waited">The app had its time, so a name that showed before the click means that the chat was open already.</param>
    public static bool Opened(string row, IReadOnlyList<Target> was, IReadOnlyList<Target> now, bool waited)
    {
        int Named(IReadOnlyList<Target> all) => all.Count(t => !IsRow(t.Role) && Heads(row, t.Label));
        return Named(now) > (waited ? 0 : Named(was));
    }

    /// <summary>
    /// The name above the open chat, for a window whose title and box name nobody, as WhatsApp's: the topmost control outside the lists that a
    /// chat in the list begins with. Null: it cannot be read, or the names of two chats begin with it.
    /// </summary>
    public static string? Above(IReadOnlyList<Target> all)
    {
        var rows = all.Where(t => IsRow(t.Role)).Select(t => t.Label).Distinct().ToList();
        var name = all.Where(t => !IsRow(t.Role) && !t.IsField && rows.Exists(r => Heads(r, t.Label))).MinBy(t => t.Rect.MinY)?.Label;
        return name is not null && rows.Count(r => Heads(r, name)) == 1 ? name : null;
    }

    /// <summary>This name stands at the head of the row, in whole words.</summary>
    public static bool Heads(string row, string name) => Router.Key(name) is { Length: > 0 } key && $"{Router.Key(row)} ".StartsWith(key + " ", StringComparison.Ordinal);

    // ---- what --------------------------------------------------------------------------------------------------

    private static readonly Regex Wrote = new("^typed \"(.*)\"( and \\d+ more characters)?$", O);
    /// <summary>The owner's hands or words ended the typing after so many characters.</summary>
    private static readonly Regex Cut = new("; typed (\\d+) of \\d+ characters of \"(.*)\"(?: and \\d+ more characters)?$", O);
    /// <summary>Steps between two texts of one message.</summary>
    private static readonly Regex GoesOn = new("^(pressed (shift\\+return|(ctrl\\+)?end)$|clicked (field|textarea) )", O);
    private static readonly Regex Went = new("^(pressed (ctrl\\+)?return|clicked ([\\w ]+ )?\"send)", O);

    /// <summary>One text that was typed. Not whole: only its first characters are known. Cut: the owner ended the typing here, and the rest comes after it.</summary>
    public sealed record Piece(string Text, bool Whole = true, bool Cut = false);

    /// <summary>The texts typed one after the other for the message that has not gone out yet.</summary>
    public static IReadOnlyList<Piece> Typed(IReadOnlyList<string> steps)
    {
        var run = new List<Piece>();
        for (int i = steps.Count - 1; i >= 0; i--)
        {
            // The app writes the rest of a name that is picked for a mention.
            if (Wrote.Match(steps[i]) is { Success: true } m) run.Insert(0, new(m.Groups[1].Value, !m.Groups[2].Success && !(i + 1 < steps.Count && Mentions(steps, i + 1) is not null)));
            else if (Cut.Match(steps[i]) is { Success: true } c)
            {
                var (n, text) = (int.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), c.Groups[2].Value);
                if (n > 0) run.Insert(0, new(text[..Math.Min(n, text.Length)], n <= text.Length, Cut: true));
            }
            else if (run.Count == 0 ? Went.IsMatch(steps[i]) : !GoesOn.IsMatch(steps[i]) && Mentions(steps, i) is null) break;
        }
        return run;
    }

    /// <summary>Letters and digits only. Editors change quotes, line breaks and smileys, and the steps keep the text on one line.</summary>
    private static string Letters(string s) => string.Concat(s.ToLowerInvariant().EnumerateRunes().Where(Text.Alnum));

    /// <summary>A box for a new mail or an answer to one. More text in it is a signature or the mail it answers.</summary>
    public static bool Mail(string label, IReadOnlyList<Target> targets) =>
        Regex.IsMatch(label, @"\bbody\b", O) || targets.Any(t => t.IsField && Router.Key(t.Label) is "to" or "subject");

    /// <summary>Tells the AI about a text in the box that this request did not type.</summary>
    public static string Draft(string value) => "the box already holds other text: " + Prompt.Part(value, 100);

    private static readonly Regex Edit = Text.Rx("^(?:(?:onyx|please|now|ok|okay|yes|no|so|and|then|just|go ahead and|can you|could you|لو سمحت|الحين|بس|ممكن) )*"
        + "(?:(?:fix|correct|proofread|change|edit|translate|rewrite|rephrase|reword|shorten|polish|improve|finish|complete|continue|add|append|insert|replace|delete|remove|clear|erase|(?:make|turn|put) (?:it|this|that|my))\\b"
        + "|(?:صحح|عدل|غير|ترجم|اختصر|قصر|كمل|اكمل|زيد|ضيف|اضف|امسح|احذف|شيل|بدل))"
        + "|\\b(?:what|that) i(?: have| ve)? (?:just )?(?:wrote|written|typed|started)\\b|(?:^| )(?:اللي|الي|ما) (?:كتبت|كاتب)");

    /// <summary>"I want you to change the text to ...", "write ... instead of that". After "tell", "say" or "write to" the same words are a message.</summary>
    private static readonly Regex Rewords = Text.Rx("^(?:(?!(?:tell|ask|text|message|let|remind|reply|answer|say|write|type|send|email|inform)\\b)\\w+ )*?(?:"
        + "(?:change|edit|fix|correct|rewrite|rephrase|reword|replace|delete|remove|clear|erase|shorten|translate) (?:it|this|that|all|everything|what|(?:the|my) (?:text|message|words?|draft|box))\\b"
        + "|(?:write|type|put|say) (?:.* instead of (?:it|this|that|what)|(?:it|this|that) instead)\\b)");

    /// <summary>Why the text in the box must not go out. Null: it is what was typed, or nothing can tell.</summary>
    /// <param name="told">The AI knows already that the box holds something a little different, and wants it sent.</param>
    /// <param name="before">What the request before this one typed there and did not send.</param>
    /// <param name="all">Everything that was typed in this box, where it is known. The steps keep the beginning of a long text only.</param>
    public static string? Wrong(string? value, string label, IReadOnlyList<Piece> typed, bool mail, bool told = false, IReadOnlyList<Piece>? before = null, string? all = null)
    {
        if (value is null || typed.Count == 0 || Empty(value, label) || (before is { Count: > 0 } && GoesOnFrom(value, before, typed))) return null;
        // Half a message is never sent, however often the AI wants it out.
        if (Begun(Letters(value), typed, all)) return "the app kept only the beginning of the text: " + Prompt.Part(value, 100);
        var (has, want, not) = (Letters(value), "$", $"the box holds {Prompt.Part(value, 100)}, not what was typed");
        for (int k = typed.Count - 1; k >= 0; k--)
        {
            want = Letters(typed[k].Text) + (typed[k].Whole ? "" : ".*") + want;
            // The rest alone is half a message: the beginning is in another box. The AI may also have typed all of it again.
            if (Regex.IsMatch(has, "^" + want)) return k > 0 && typed[k - 1].Cut && !typed[k].Text.StartsWith(typed[k - 1].Text, StringComparison.Ordinal) ? not : null;
        }
        if (has.Contains(Letters(typed[^1].Text), StringComparison.Ordinal)) return mail ? null : Draft(value);
        return told ? null : not;
    }

    /// <summary>A smiley with a letter or a digit in it, which editors turn into a picture: ":D", "<3", ":fire:".</summary>
    private static readonly Regex Smiley = new(@"(?<!\w)(?:[:;=xX8]-?[\p{L}\d](?!\w)|<3+|:\w+:)", RegexOptions.CultureInvariant);

    /// <summary>The first letters of what was typed and no more. A shorter text that was typed anew is all there.</summary>
    // shortcut: after a mention, whose name the app finishes itself, and above a mail's signature nobody can tell; there it is held back once, as any other difference.
    private static bool Begun(string has, IReadOnlyList<Piece> typed, string? all)
    {
        var texts = Enumerable.Range(0, typed.Count).Select(k => string.Concat(typed.Skip(k).Select(t => t.Text))).Append(all ?? "").Where(t => t.Length > 0);
        var whole = texts.SelectMany(t => new[] { Letters(t), Letters(Smiley.Replace(t, " ")) }).ToList();
        return !whole.Contains(has) && whole.Exists(w => w.StartsWith(has, StringComparison.Ordinal));
    }

    /// <summary>
    /// The box holds the text of the last request and then the new one, as separate words: "running late" and " and I bring food". Glued
    /// together they are no sentence, so whoever typed the new one did not know of the first.
    /// </summary>
    private static bool GoesOnFrom(string value, IReadOnlyList<Piece> before, IReadOnlyList<Piece> typed)
    {
        static string All(IEnumerable<Piece> texts) => string.Join(" ?", texts.Select(t => Router.Key(t.Text) + (t.Whole ? "" : ".*")).Where(t => t.Length > 0));
        return Regex.IsMatch(Router.Key(value), $"^{All(before)}{(All(typed) is { Length: > 0 } added ? " " + added : "")}$");
    }

    /// <summary>The same words, whatever the editor did to quotes, line breaks and smileys.</summary>
    public static bool SameText(string a, string b)
    {
        static string Plain(string s) => Letters(s) is { Length: > 0 } text ? text : Bare(s);
        return Plain(a) is { Length: > 0 } text && text == Plain(b);
    }

    /// <summary>
    /// A name and nothing else: up to four words with a capital, or in a script that has none, or a phone number. The row of a chat goes on
    /// with its last message, a day or a time.
    /// </summary>
    // shortcut: "Maiz Fine" and "محمد وصلت" pass for names; give Again whole: true where the box or the title names the chat.
    private static readonly Regex NameOnly = new(@"^(?!.*(?i:\b(?:hi|hello|hey|ok|okay|thanks|thank|yes|no|sure|good|great|you|photo|video|voice|sticker|online|typing|yesterday|today|(?:mon|tues|wednes|thurs|fri|satur|sun)day|السلام|مرحبا|هلا|اهلا|شكرا|تمام|نعم|لا|كم|بكم|متى|وين|ممكن|انت|امس|اليوم)\b))"
        + @"(?:(?:^|\s)(?:\+?\d{3,}|[\p{Lu}\p{Lt}\p{Lo}][\w'’.-]*)){1,4}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The same words for the same chat, as far as anyone can tell. Two full names are the same chat only when one holds all of the other:
    /// "Mohammed Ali" is not "Mohammed Saleh". The row of a chat changes with every message, so with a row they are two chats only when
    /// neither has the first word of the other.
    /// </summary>
    /// <param name="whole">Both names are whole and alone: they stand in the box or in the title.</param>
    public static bool Again((string? To, string Text) was, (string? To, string Text) now, bool whole = false)
    {
        if (!SameText(was.Text, now.Text)) return false;
        var (a, b) = (Router.Key(was.To ?? ""), Router.Key(now.To ?? ""));
        if (a.Length == 0 || b.Length == 0) return true;
        whole |= NameOnly.IsMatch(was.To!.Trim()) && NameOnly.IsMatch(now.To!.Trim());
        return Has(a, whole ? b : b.Split(' ')[0]) || Has(b, whole ? a : a.Split(' ')[0]);
    }

    /// <summary>Spaces, and the invisible marks some editors keep in an empty box.</summary>
    private static string Bare(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format));

    private static readonly Regex Clears = new("^(pressed (delete|forwarddelete|ctrl\\+x)$|the owner used|clicked (?!field|textarea|search|row|listitem|treeitem))", O);
    /// <summary>After this step an empty box does not show that the message left it. A box with the same name in every chat may be another one after a click on a row.</summary>
    public static bool Empties(string step, string label) => Clears.IsMatch(step) || (Person(label) is null && Row.Match(step) is { Success: true } row && IsRow(row.Groups[1].Value));

    /// <summary>Nothing is written in it. Some boxes read as their own label then.</summary>
    public static bool Empty(string value, string label) => Bare(value).Length == 0 || Bare(value) == Bare(label);

    /// <summary>The message is still in the box, maybe with a line break or a finished name behind it. Any other text there is a hint of the app.</summary>
    /// <param name="was">What the box held right before the step that sends.</param>
    public static bool Still(string value, string label, string was) =>
        !Empty(value, label) && (Letters(was) is { Length: > 0 } text ? Letters(value).StartsWith(text, StringComparison.Ordinal) : Bare(value).StartsWith(Bare(was), StringComparison.Ordinal));

    /// <summary>Return may only have picked an entry from a list, as for ":fire": the box holds a part of the message, or a picture instead of it.</summary>
    public static bool Partly(string value, string was) =>
        Letters(was) is { Length: > 0 } text && Letters(value) is var now && (now.Length == 0 ? Bare(value).Length > 0 : now.StartsWith(text[..((text.Length + 1) / 2)], StringComparison.Ordinal));
}
