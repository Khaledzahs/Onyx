using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Sites Onyx can open or search directly, so it never has to find the address bar.</summary>
public static class Sites
{
    /// <summary>One video on YouTube, by its ID (<see cref="Media.FirstId"/>). No spoken word is written like this.</summary>
    public const string Video = "watch?v";

    private static readonly Dictionary<string, (string Home, string Search)> Table = new()
    {
        ["google"] = ("https://www.google.com/", "https://www.google.com/search?q="),
        ["youtube"] = ("https://www.youtube.com/", "https://www.youtube.com/results?search_query="),
        ["instagram"] = ("https://www.instagram.com/", "https://www.instagram.com/explore/search/keyword/?q="),
        ["wikipedia"] = ("https://en.wikipedia.org/", "https://en.wikipedia.org/w/index.php?search="),
        ["reddit"] = ("https://www.reddit.com/", "https://www.reddit.com/search/?q="),
        ["github"] = ("https://github.com/", "https://github.com/search?q="),
        ["amazon"] = ("https://www.amazon.com/", "https://www.amazon.com/s?k="),
        ["linkedin"] = ("https://www.linkedin.com/", "https://www.linkedin.com/search/results/all/?keywords="),
        ["x"] = ("https://x.com/", "https://x.com/search?q="),
        ["tiktok"] = ("https://www.tiktok.com/", "https://www.tiktok.com/search?q="),
        ["facebook"] = ("https://www.facebook.com/", "https://www.facebook.com/search/top?q="),
        ["gmail"] = ("https://mail.google.com/", "https://mail.google.com/mail/u/0/#search/"),
        // Opens inside the Spotify app (the spotify: protocol works on Windows too).
        ["spotify"] = ("spotify:home", "spotify:search:"),
        ["drive"] = ("https://drive.google.com/", "https://drive.google.com/drive/search?q="),
        ["maps"] = ("https://www.google.com/maps", "https://www.google.com/maps/search/"),
        ["respond"] = ("https://app.respond.io/", ""),
        [Video] = ("", "https://www.youtube.com/watch?v="),
        // Pages that make something new. They have no dot in their names, so the owner need not say an address, and no search.
        ["new sheet"] = ("https://sheets.new/", ""), ["new document"] = ("https://docs.new/", ""), ["new slides"] = ("https://slides.new/", ""),
        ["new form"] = ("https://forms.new/", ""), ["new email"] = ("https://mail.google.com/mail/?view=cm&fs=1", ""),
    };

    private static readonly Dictionary<string, string> Alias = new()
    {
        ["twitter"] = "x", ["google maps"] = "maps", ["google drive"] = "drive", ["my drive"] = "drive", ["you tube"] = "youtube", ["insta"] = "instagram", ["git hub"] = "github",
        ["respond.io"] = "respond", ["respond io"] = "respond", ["respond inbox"] = "respond", ["app.respond.io"] = "respond",
        ["linked in"] = "linkedin", ["web"] = "google", ["the web"] = "google", ["internet"] = "google", ["the internet"] = "google", ["online"] = "google",
        ["sheets.new"] = "new sheet", ["sheet.new"] = "new sheet", ["docs.new"] = "new document", ["doc.new"] = "new document", ["slides.new"] = "new slides",
        ["forms.new"] = "new form", ["form.new"] = "new form", ["mail.new"] = "new email", ["email.new"] = "new email",
    };

    private static readonly KeyValuePair<string, string>[] Spoken = Table.Keys.Select(k => KeyValuePair.Create(k, k)).Concat(Alias).ToArray();

    /// <summary>A known site name, in English or Arabic letters, or a plain domain such as example.com. Never a path or a full link.</summary>
    public static string? Name(string raw)
    {
        var s = Core.Text.TrimSpaces(raw.ToLowerInvariant()).Replace(" dot ", ".");
        var known = Alias.TryGetValue(s, out var a) ? a : s;
        if (Table.ContainsKey(known)) return known;
        var bare = known.StartsWith("www.", StringComparison.Ordinal) ? known[4..] : known;
        if (bare.EndsWith(".com", StringComparison.Ordinal) && Table.ContainsKey(bare[..^4])) return bare[..^4];
        return Regex.IsMatch(known, @"^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$", RegexOptions.CultureInvariant) ? known
            : Names.Pick(s, Spoken) is { Whole: true } arabic ? arabic.Value : null;
    }

    public static Uri? Url(string site, string query)
    {
        if (Name(site) is not { } name) return null;
        if (!Table.TryGetValue(name, out var entry)) return query.Length == 0 ? Make($"https://{name}/") : null;
        if (query.Length == 0) return Make(entry.Home);
        return Make(entry.Search + Uri.EscapeDataString(query));
    }

    private static Uri? Make(string s) => Uri.TryCreate(s, UriKind.Absolute, out var u) ? u : null;

    /// <summary>Direct requests, with no model call. Longer tasks return null.</summary>
    internal static Step? Match(string text)
    {
        string[]? Groups(string pattern)
        {
            var m = Regex.Match(text, "(?i)^" + pattern + "$", RegexOptions.CultureInvariant);
            return m.Success ? m.Groups.Cast<Group>().Skip(1).Select(g => g.Value).ToArray() : null;
        }
        Step? WebStep(string site, string query)
        {
            if (Name(site) is not { } name) return null;
            var isLong = Regex.IsMatch(query, @"(?i)\b(then|and (click|open|play|send|type|scroll|go|find|select|press|show|tell|read|like|follow|message))\b", RegexOptions.CultureInvariant) || Joint.Wishes(query).Count > 1;
            // "His latest video", "this song": the AI knows who and what, a search box does not.
            var points = Regex.IsMatch(query, @"(?i)\b(my|his|her|their|it|that|this|last|latest|cheapest)\b", RegexOptions.CultureInvariant);
            return isLong || points || Url(name, query) is null ? null : new Step.Web(name, query);
        }
        if (Groups(@"(?:search|find|look up) (?:on |in )?(.+?) for (.+)") is { } g1 && WebStep(g1[0], g1[1]) is { } s1) return s1;
        if (Groups(@"(?:search|find|look up) (?:for )?(.+) (?:on|in) (.+?)") is { } g2 && WebStep(g2[1], g2[0]) is { } s2) return s2;
        if (Groups(@"(?:open|open up|launch|go to) (.+?)(?:,? and|,? then|, and then| and then|,) (?:search|look up|find)(?: for)? (.+)") is { } g3 && WebStep(g3[0], g3[1]) is { } s3) return s3;
        if (Groups(@"(?:search|go to|visit|open|open up|launch) (?:on |in )?(.+)") is { } g4 && WebStep(g4[0], "") is { } s4) return s4;
        if (Groups(@"google (.+)") is { } g5 && Name(text) is null && WebStep("google", g5[0]) is { } s5) return s5;
        return null;
    }
}
