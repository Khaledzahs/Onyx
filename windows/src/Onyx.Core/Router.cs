using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Commands that run with no model call. Grammar ported from Freefall (instant.py) and OpenSky (commands.js), both MIT.</summary>
public abstract record Local
{
    /// <param name="Exact">Only for an app with exactly this name: "go to power" may be a page, and must not open Power BI.</param>
    public sealed record Steps(IReadOnlyList<Step> Items, bool Exact = false) : Local
    {
        public bool Equals(Steps? other) => other is not null && Exact == other.Exact && Core.Text.SeqEq(Items, other.Items);
        public override int GetHashCode() => Core.Text.SeqHash(Items);
    }
    public sealed record ClickLabel(string Label) : Local;
    public sealed record ClickPointer(int Count, bool Right) : Local;
    public sealed record Stop : Local;
    /// <summary>The time, or the date.</summary>
    public sealed record Now(bool Date) : Local;

    internal static Local One(Step s) => new Steps(new[] { s });
}

public sealed class Router
{
    private (double At, Step.Scroll Step)? lastScroll;

    private const string Hums = "um+|uh+|erm?|hmm+", Fillers = Hums + "|well|so";

    private static string Strip(string s, string pattern) => Regex.Replace(s, pattern, "", RegexOptions.CultureInvariant);
    private static bool Hit(string s, string pattern) => Regex.IsMatch(s, pattern, RegexOptions.CultureInvariant);

    public static string Clean(string raw)
    {
        var s = raw.Trim().Replace("’", "'");
        while (s.Length > 0 && ".!?,؟،".Contains(s[^1])) s = s[..^1];
        return Strip(Strip(s, $@"(?i)^(?:(?:please|hey|okay|ok|can you|could you|now|{Fillers})[, ]+)+"), @"(?i),? please$");
    }

    private const string Favour = @"(?:(?<!^save (?:it|this))[, ]+for me|[, ]+real quick)";
    /// <summary>Words after a whole command that change nothing. Not after a single word: "back now" is no command, and "save this for me" means keep it.</summary>
    internal const string Tail = $@"(?i)(?<=\w \w.*)(?:{Favour}|[, ]+(?:right )?now)+$";
    /// <summary>The same after the name of an app, which may end on "now".</summary>
    private const string NameTail = $@"(?i)(?<=\w \w.*){Favour}+$";

    private static string Without(string words, string s) => Core.Text.TrimSpaces(Regex.Replace(s, $@"(?i)[, ]*\b(?:{words})\b[, ]*", " ", RegexOptions.CultureInvariant));

    /// <summary>Words that mark a longer task, which belongs to the model.</summary>
    private static bool Tasky(string s) =>
        Hit(s, @"(?i)\b(and|then|in|into|on|onto|to|with|for|from|at|about|after|before|until|so|that|which|if)\b|[,;:!?]");

    // Mac original: cmd shortcuts. Windows uses ctrl, and redo is ctrl+y.
    private static readonly Dictionary<string, string[]> Fixed = new Dictionary<string, string[]>
    {
        ["next tab"] = new[] { "ctrl", "tab" }, ["previous tab"] = new[] { "ctrl", "shift", "tab" }, ["new tab"] = new[] { "ctrl", "t" },
        ["zoom in"] = new[] { "ctrl", "=" }, ["zoom out"] = new[] { "ctrl", "-" }, ["copy"] = new[] { "ctrl", "c" }, ["paste"] = new[] { "ctrl", "v" },
        ["undo"] = new[] { "ctrl", "z" }, ["redo"] = new[] { "ctrl", "y" }, ["select all"] = new[] { "ctrl", "a" },
        ["page down"] = new[] { "pagedown" }, ["page up"] = new[] { "pageup" },
        // One press each. No "unmute": the key is a switch, and in a call the word means the microphone.
        ["volume up"] = new[] { "volumeup" }, ["turn up the volume"] = new[] { "volumeup" }, ["turn the volume up"] = new[] { "volumeup" }, ["raise the volume"] = new[] { "volumeup" }, ["louder"] = new[] { "volumeup" },
        ["volume down"] = new[] { "volumedown" }, ["turn down the volume"] = new[] { "volumedown" }, ["turn the volume down"] = new[] { "volumedown" }, ["lower the volume"] = new[] { "volumedown" }, ["quieter"] = new[] { "volumedown" },
        ["mute"] = new[] { "volumemute" }, ["sound off"] = new[] { "volumemute" }, ["mute the sound"] = new[] { "volumemute" }, ["mute the volume"] = new[] { "volumemute" },
        ["next track"] = new[] { "nexttrack" }, ["next song"] = new[] { "nexttrack" }, ["skip this song"] = new[] { "nexttrack" },
        ["previous track"] = new[] { "previoustrack" }, ["previous song"] = new[] { "previoustrack" },
        ["علي الصوت"] = new[] { "volumeup" }, ["ارفع الصوت"] = new[] { "volumeup" }, ["زيد الصوت"] = new[] { "volumeup" },
        ["وطي الصوت"] = new[] { "volumedown" }, ["قصر الصوت"] = new[] { "volumedown" }, ["قصر على الصوت"] = new[] { "volumedown" }, ["نزل الصوت"] = new[] { "volumedown" }, ["اخفض الصوت"] = new[] { "volumedown" },
        ["اكتم الصوت"] = new[] { "volumemute" }, ["سكت الصوت"] = new[] { "volumemute" },
        ["الأغنية اللي بعدها"] = new[] { "nexttrack" }, ["الأغنية الجاية"] = new[] { "nexttrack" }, ["الأغنية التالية"] = new[] { "nexttrack" }, ["الأغنية اللي قبلها"] = new[] { "previoustrack" }, ["الأغنية السابقة"] = new[] { "previoustrack" },
        // The key is a switch. Not for "pause" alone, which can also mean Onyx.
        ["pause the music"] = new[] { "playpause" }, ["pause the song"] = new[] { "playpause" }, ["pause the video"] = new[] { "playpause" },
        ["stop the music"] = new[] { "playpause" }, ["stop the song"] = new[] { "playpause" }, ["stop the video"] = new[] { "playpause" }, ["وقف الموسيقى"] = new[] { "playpause" }, ["وقف الأغنية"] = new[] { "playpause" }, ["resume the music"] = new[] { "playpause" }, ["resume the video"] = new[] { "playpause" },
        ["back"] = new[] { "alt", "left" }, ["go back"] = new[] { "alt", "left" }, ["forward"] = new[] { "alt", "right" }, ["go forward"] = new[] { "alt", "right" },
        ["refresh"] = new[] { "f5" }, ["refresh the page"] = new[] { "f5" }, ["refresh this page"] = new[] { "f5" },
        ["reload"] = new[] { "f5" }, ["reload the page"] = new[] { "f5" }, ["reload this page"] = new[] { "f5" },
        ["close tab"] = new[] { "ctrl", "w" }, ["close the tab"] = new[] { "ctrl", "w" }, ["close this tab"] = new[] { "ctrl", "w" },
        ["show the desktop"] = new[] { "win", "d" },
        ["save"] = new[] { "ctrl", "s" }, ["save it"] = new[] { "ctrl", "s" }, ["save this"] = new[] { "ctrl", "s" }, ["save the file"] = new[] { "ctrl", "s" },
        // Not "undo that": it may be what Onyx did last, such as a zoom.
        ["undo this"] = new[] { "ctrl", "z" },
        ["copy this"] = new[] { "ctrl", "c" }, ["copy that"] = new[] { "ctrl", "c" }, ["copy it"] = new[] { "ctrl", "c" }, ["select everything"] = new[] { "ctrl", "a" },
        ["paste it"] = new[] { "ctrl", "v" }, ["paste this"] = new[] { "ctrl", "v" }, ["paste that"] = new[] { "ctrl", "v" }, ["paste here"] = new[] { "ctrl", "v" }, ["paste it here"] = new[] { "ctrl", "v" }, ["paste this here"] = new[] { "ctrl", "v" },
        ["تراجع"] = new[] { "ctrl", "z" }, ["انسخ"] = new[] { "ctrl", "c" }, ["انسخه"] = new[] { "ctrl", "c" }, ["انسخها"] = new[] { "ctrl", "c" }, ["انسخ هذا"] = new[] { "ctrl", "c" }, ["نسخ"] = new[] { "ctrl", "c" },
        ["الصق"] = new[] { "ctrl", "v" }, ["الصقه"] = new[] { "ctrl", "v" }, ["الصقها"] = new[] { "ctrl", "v" }, ["الصق هنا"] = new[] { "ctrl", "v" }, ["الصقه هنا"] = new[] { "ctrl", "v" }, ["لصق"] = new[] { "ctrl", "v" },
        ["احفظ"] = new[] { "ctrl", "s" }, ["احفظه"] = new[] { "ctrl", "s" }, ["احفظها"] = new[] { "ctrl", "s" }, ["احفظ الملف"] = new[] { "ctrl", "s" }, ["حفظ"] = new[] { "ctrl", "s" }, ["حدد الكل"] = new[] { "ctrl", "a" }, ["اختر الكل"] = new[] { "ctrl", "a" },
    }.ToDictionary(f => Core.Text.Fold(f.Key), f => f.Value);

    /// <summary>"Pause" and "resume" are the media key only while jobs run. This is how <see cref="Match"/> knows them. Null: they are neither.</summary>
    public static string? Media(string said) => Regex.IsMatch(OpenTalk.Key(said), "^" + OpenTalk.Kindly + "(?:pause|resume|unpause)(?: (?:it|that|this|now|please|for (?:a|one) (?:little )?\\w+))*$", RegexOptions.CultureInvariant) ? "pause the music" : null;

    private static readonly (string Verb, bool Exact)[] Openers = { ("open", false), ("launch", false), ("start", true), ("switch to", true), ("go to", true) };

    /// <summary>Apps and folders whose names are also pages and buttons inside other apps, or something to play or turn on. Only "open" means the app for sure.</summary>
    private static readonly HashSet<string> Places = new()
    {
        "settings", "home", "desktop", "start", "files", "documents", "downloads", "pictures", "videos", "movies", "music", "photos", "calendar", "mail", "messages", "people", "store", "search", "help", "camera",
        "terminal", "services", "documentation", "release notes", "license", "learn more", "get help",
        "موسيقي", "اغاني", "اغنيه", "فيديو", "فيديوهات", "صور", "افلام", "صوت", "منبه", "انترنت",
    };
    /// <summary>Programs with downloads, a store and settings of their own.</summary>
    private static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase)
        { "steam.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe", "Battle.net.exe", "XboxPcApp.exe", "GalaxyClient.exe", "EADesktop.exe", "upc.exe", "RiotClientUx.exe", "Spotify.exe" };
    /// <summary>"Open downloads" with Steam in front is its own page, most likely. The AI sees which program it is, and tells.</summary>
    public static bool Inside(Local? hit, string front) => hit is Local.Steps { Items: [Step.Open o] } && Launchers.Contains(front) && Places.Contains(o.Name.ToLowerInvariant());
    private static readonly KeyValuePair<string, string>[] SpokenPlaces = Places.Select(p => KeyValuePair.Create(p, p)).ToArray();

    /// <summary>"الموسيقى" (the music), and "ميوزك", which is the English word in Arabic letters.</summary>
    internal static bool ArabicPlace(string name) => Places.Contains(Strip(Core.Text.Fold(name), "^ال")) || Names.Pick(name, SpokenPlaces) is { Whole: true };

    private static readonly string[] Gliding =
    {
        "keep scrolling", "start scrolling", "scroll slowly", "scroll down slowly", "slowly scroll down", "auto scroll", "autoscroll", "scroll continuously",
        "keep scrolling down", "start scrolling down", "scroll through this", "scroll through the page", "scroll through this page", "continue scrolling",
    };

    /// <summary>What <see cref="Match"/> would answer, without counting as said: "again" still means the scroll before it.</summary>
    public Local? Peek(string raw, double now)
    {
        var kept = lastScroll;
        try { return Match(raw, now); }
        finally { lastScroll = kept; }
    }

    /// <summary>A command that <see cref="MouseTalk"/> knew: "again" after "scroll right" goes right, and after any other it is not the scroll before that.</summary>
    public void Knew(Local hit, double now) => lastScroll = hit is Local.Steps { Items: [Step.Scroll s] } ? (now, s) : null;

    /// <summary>
    /// Commands that a film, a call or somebody in the room says as well. <see cref="Match"/> does not know them, because its commands also run
    /// before the pause, between two steps and with sound near. All but "back to Chrome" need a request that is surely the owner's.
    /// </summary>
    /// <param name="installed">Whether an app with exactly this name is on the PC.</param>
    public static Local? Alone(string raw, Func<string, bool> installed)
    {
        var text = Strip(Without(Fillers, Clean(raw)), Tail);
        // In a room this is also a window in the wall.
        if (Hit(text, "(?i)^close (?:the|this) window$")) return Local.One(new Step.Key(new[] { "alt", "f4" }));
        if (Hit(text, "(?i)^(?:what time is it|what(?:'s| is) the time)$")) return new Local.Now(false);
        if (Hit(text, "(?i)^(?:what day is it(?: today)?|what(?:'s| is) (?:the date(?: today)?|today's date))$")) return new Local.Now(true);
        if (Regex.Match(text, "(?i)^(?:(?:go|switch) )?back to (.+)$", RegexOptions.CultureInvariant) is not { Success: true } back) return null;
        var app = AppName(back.Groups[1].Value);
        return Places.Contains(app.ToLowerInvariant()) || !installed(app) ? null : new Local.Steps(new[] { new Step.Open(app) }, true);
    }

    private static string AppName(string said) => Strip(said, @"(?i)^(the|my) | (app|application)$");

    public Local? Match(string raw, double now)
    {
        var text = Clean(raw);
        if (text.Length == 0) return null;
        // For whole sentences only: a filler inside a text to type is the owner's word.
        var low = Without(Fillers, text).ToLowerInvariant();
        if (OpenTalk.Kind(low) == OpenTalkKind.Stop || OpenTalk.Soft(low)) return new Local.Stop();
        string? After(string verb, string s) => s.StartsWith(verb + " ", StringComparison.OrdinalIgnoreCase) ? Core.Text.TrimSpaces(s[(verb.Length + 1)..]) : null;
        string? Rest(string verb) => After(verb, text);

        if (lastScroll is { } last && now - last.At < 15)
        {
            var half = new[] { "a little more", "a bit more", "little more" }.Contains(low);
            if (half || new[] { "again", "more", "scroll more", "scroll further" }.Contains(low))
            {
                lastScroll = (now, last.Step);
                return Local.One(half && Math.Abs(last.Step.Lines) > 1 ? last.Step with { Lines = last.Step.Lines / 2 } : last.Step);
            }
        }
        low = Strip(low, Tail);
        if (Gliding.Contains(low) || (low == "keep going" && lastScroll is { Step.Sideways: false } l2 && now - l2.At < 15)) return Local.One(new Step.Glide(true, false));
        if (new[] { "keep scrolling up", "start scrolling up", "scroll up slowly" }.Contains(low)) return Local.One(new Step.Glide(false, false));
        if (Hit(low, @"^(scroll|go) (all the way )?(down )?to the (very )?(bottom|end)( of (the|this) page)?$|^scroll all the way down$")) return Local.One(new Step.Glide(true, true));
        if (Hit(low, @"^(scroll|go) (all the way )?(back )?(up )?to the (very )?top( of (the|this) page)?$|^scroll all the way up$")) return Local.One(new Step.Glide(false, true));
        if (Hit(low, @"^(open|show)( me)?( the| my)? notifications?( cent(er|re))?$")) return Local.One(new Step.Notifications());
        low = Regex.Replace(low, "^(?:go|move) (up|down) (?:on|in) (?:the|this) page$", "scroll $1", RegexOptions.CultureInvariant);
        low = Regex.Replace(low, "^scroll (?:further|back) (up|down)$|^scroll (up|down) (?:(?:the|this) page|further)$", "scroll $1$2", RegexOptions.CultureInvariant);
        if (low.StartsWith("scroll ", StringComparison.Ordinal))
        {
            var words = Core.Text.Split(low[7..], ' ');
            var amounts = new Dictionary<string, int> { [""] = 12, ["more"] = 12, ["a little"] = 4, ["a bit"] = 4, ["a little bit"] = 4, ["a little more"] = 4, ["a little bit more"] = 4, ["a bit more"] = 4, ["a lot"] = 40 };
            if (words.Count == 0 || (words[0] != "up" && words[0] != "down")) return null;
            if (!amounts.TryGetValue(string.Join(" ", words.Skip(1)), out var amount)) return null;
            var lines = words[0] == "down" ? amount : -amount;
            var scroll = new Step.Scroll(lines);
            lastScroll = (now, scroll);
            return Local.One(scroll);
        }
        lastScroll = null;
        if (Fixed.TryGetValue(Strip(Core.Text.Fold(low), "^(?:(?:go|switch) to )?(?:the )?(?=(?:next|previous) tab$)|^(?:a (?:little bit|little|bit)|مره) (?=louder$|quieter$|\\S+ الصوت)|(?<= الصوت) شوي$"), out var keys)) return Local.One(new Step.Key(keys));
        // Ctrl+9 is the last tab, whatever its number.
        if (Regex.Match(Key(low), "^(?:(?:go|switch) to )?tab (?:number )?([1-8])$", RegexOptions.CultureInvariant) is { Success: true } tab) return Local.One(new Step.Key(new[] { "ctrl", tab.Groups[1].Value }));
        if (Rest("press") is { } key && Keys.Parse(Strip(key, "(?i)^the ")) is { } pressed) return Local.One(new Step.Key(pressed));
        if (Sites.Match(text) is { } web) return Local.One(web);
        if (Live.Arabic(text) is { } arabic)
        {
            if (arabic.More || (arabic.Start && ArabicPlace(arabic.Name))) return null;
            return Sites.Name(arabic.Name) is { } site ? Local.One(new Step.Web(site, "")) : new Local.Steps(new[] { new Step.Open(arabic.Name) }, arabic.Start);
        }
        // "So" and "well" may belong to a name, or start the rest of the request. "Um" does not.
        var whole = Without(Hums, text);
        var opening = Strip(Strip(whole, "(?i)(?<=^open) up(?= )"), NameTail);
        if (opening != whole && Sites.Match(opening) is Step.Web { Query: "" } home) return Local.One(home);
        foreach (var (verb, named) in Openers)
        {
            if (After(verb, opening) is not { } name) continue;
            // "Open up the file for me" is no app that only begins like that.
            var exact = named || opening != whole;
            var app = AppName(name);
            if (Core.Text.Split(app, ' ').Count > 4 || Tasky(app) || (exact && Places.Contains(app.ToLowerInvariant())) ||
                new[] { "it", "this", "tab", "window", "new tab", "a new tab" }.Contains(app.ToLowerInvariant())) return null;
            return new Local.Steps(new[] { new Step.Open(app) }, exact);
        }
        if (Rest("type") is { } body)
        {
            if (Step.Unquote(body) is { } quoted) return Local.One(new Step.Type(null, quoted));
            var article = Hit(body, @"(?i)^(a|an|the|my|some|this|that)\b");
            return article || Tasky(body) ? null : Local.One(new Step.Type(null, body));
        }
        switch (low)
        {
            case "click": case "click here": case "click it": case "click that": case "click this": case "click on this": case "click on that": case "click there":
                return new Local.ClickPointer(1, false);
            case "double click": case "double-click": return new Local.ClickPointer(2, false);
            case "right click": case "right-click": return new Local.ClickPointer(1, true);
        }
        foreach (var verb in new[] { "click on", "click", "tap", "press", "hit", "choose", "select" })
            if (Rest(verb) is { } label) return new Local.ClickLabel(label);
        return null;
    }

    /// <summary>Lower case letters and digits only, with digit words turned into digits.</summary>
    public static string Key(string s)
    {
        var sb = new StringBuilder();
        foreach (var r in s.ToLowerInvariant().EnumerateRunes()) sb.Append(Core.Text.Alnum(r) ? r.ToString() : " ");
        return string.Join(" ", Core.Text.Split(sb.ToString(), ' ').Select(w => Digits.TryGetValue(w, out var d) ? d : w));
    }

    /// <summary>Speech writes "seven" where a button may be named "7".</summary>
    private static readonly Dictionary<string, string> Digits = new()
    {
        ["zero"] = "0", ["one"] = "1", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5",
        ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10",
    };

    /// <summary>Only a single exact match clicks locally. Two matches go to the model. Returns the index or null.</summary>
    public static int? Find(string spoken, IReadOnlyList<Target> targets)
    {
        var full = Key(spoken); var noArticle = Strip(full, "^the ");
        var bare = Strip(noArticle, " (button|link|tab|checkbox|box|icon|menu|field)$");
        foreach (var wanted in new[] { full, noArticle, bare })
        {
            if (wanted.Length == 0) continue;
            var hits = Enumerable.Range(0, targets.Count).Where(i => Key(targets[i].Label) == wanted).ToList();
            if (hits.Count == 1) return hits[0];
            if (hits.Count > 1) return null;
        }
        return null;
    }
}
