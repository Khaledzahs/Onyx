using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// "Go back to cloud", "take me to YouTube", "ارجع على كروم": where the owner wants to go, for windows that are open and for sites. For a whole
/// sentence in a quiet room only, as <see cref="Router.Alone"/>. Whether such a window is there, the engine knows.
/// </summary>
/// <param name="Name">What they called it, in small letters.</param>
/// <param name="Back">To what is there already. "Open" can mean a new one, so its name never counts for a title.</param>
public sealed record Going(string Name, bool Back)
{
    private const string Lead = "^(?:(?:um|uh|yeah|alright|all right|okay|ok|so|well|and|then|now|just|please|hey|let s|lets|let us|(?:can|could|would|will) (?:we|you)|i (?:want|need|would like) (?:you )?to|i wanna|please) )*";
    private const string Tail = "(?: (?:app|again|now|right now|please|for me|real quick|for a (?:second|moment|minute)|thanks|thank you))*$";
    private const string ArabicLead = "^(?:(?:يلا|هلا|طيب|اوكي|ممكن|لو سمحت|خلينا|خلنا|الحين|بس|ابي|ابيك|ابغي|ابغاك) )*و?";
    private const string ArabicTail = "(?: (?:الحين|الان|بليز|لو سمحت|من فضلك|مره ثانيه|تاني|ثاني))*$";

    private static readonly Regex To1 = Text.Rx(Lead + "(?:(?:go|switch|jump|return|come|take (?:me|us)|bring (?:me|us)) (?:(?:over|back) )*(?:to|on|onto) |back to |(?:bring|pull) (?:up|back) )(?:the |my |our )?(?<name>.+?)" + Tail);
    private static readonly Regex Up = Text.Rx(Lead + "bring (?:the |my |our )?(?<name>.+?) (?:back up|back|up|to the front)" + Tail);
    private static readonly Regex Open = Text.Rx(Lead + "(?:open|open up|launch) (?:the |my |our )?(?<name>.+?)" + Tail);
    private static readonly Regex ArabicTo = Text.Rx(ArabicLead + "(?:ارجع|ارجعي|رجع|رجعي|رجعني|رجعيني|نرجع|روح|روحي|نروح|خذني|خدني|ودني|وديني|انتقل|حول|بدل)(?: لي)? (?:(?:الي|علي|عند|ل) (?:ال)?|لل|ل)(?<name>.+?)" + ArabicTail);
    private static readonly Regex ArabicOpen = Text.Rx(ArabicLead + "(?:افتح|افتحي|افتحلي|اوبن|اوبين)(?: لي| اب)? (?:ال)?(?<name>.+?)" + ArabicTail);

    /// <summary>Null: the words are something else.</summary>
    public static Going? Of(string words)
    {
        var k = OpenTalk.Key(Text.Fold(words));
        Going? By(Regex rx, bool back) => rx.Match(k) is { Success: true } m ? new(m.Groups["name"].Value, back) : null;
        // A longer one is the start of a task, as for Router.
        return By(To1, true) ?? By(Up, true) ?? By(ArabicTo, true) ?? ((By(Open, false) ?? By(ArabicOpen, false)) is { } open && Text.Split(open.Name, ' ').Count <= 4 ? open : null);
    }

    /// <summary>All of the name is the name of this app, also as speech writes it. A page or a button of the app in front may be called "settings" too.</summary>
    public bool App(string app) => !Router.ArabicPlace(Name) && Text.Split(Name, ' ').Count <= Math.Max(1, Text.Split(Router.Key(app), ' ').Count) && Safety.Named(app, new[] { Name });

    /// <summary>The site of this name that opens without an address. Not one that makes something new.</summary>
    public string? Site => Sites.Name(Name) is { Length: > 1 } site && !site.Contains('.') && !site.StartsWith("new ", StringComparison.Ordinal) && !Google.Contains(Name) ? site : null;
    private static readonly HashSet<string> Google = new() { "web", "the web", "internet", "online" };

    /// <summary>This title is the one they mean: it holds every word they said, and those are two at least, or the name of a site.</summary>
    public bool Titled(string title, string app)
    {
        var words = Own(Name);
        var held = Held(title, app);
        return Back && (words.Count > 1 && words.All(held.Contains) || Site is { } site && held.Contains(site));
    }

    /// <summary>The words may be about a window with this title, so the AI gets to see it: two of its words were said, or a long one.</summary>
    public static bool Touches(string words, string title, string app)
    {
        var said = Held(title, app).Intersect(Own(words)).ToList();
        return said.Count > 1 || said.Exists(w => w.Length > 6) || (said.Count == 1 && Of(words) is { Back: true });
    }

    private static readonly HashSet<string> Small = new()
    {
        "the", "and", "for", "with", "from", "that", "this", "one", "chat", "page", "window", "tab", "conversation", "about", "what", "where", "how", "you", "your", "can", "back", "open", "new", "please", "all", "are", "was", "not", "have", "want", "make", "tell",
        "في", "من", "علي", "عن", "الي", "هذا", "هذي", "هذه",
    };

    /// <summary>The words that tell one thing from another.</summary>
    private static List<string> Own(string text) => Text.Split(Router.Key(Text.Fold(text)), ' ').Where(w => (w.Length > 2 || w.All(char.IsDigit)) && !Small.Contains(w)).Distinct().ToList();
    /// <summary>The same of a title, without the name of its app: every page of Google Chrome ends on "Google Chrome".</summary>
    private static List<string> Held(string title, string app)
    {
        var (all, own) = (Router.Key(Text.Fold(title)), " " + Router.Key(app));
        return Own((" " + all).EndsWith(own, StringComparison.Ordinal) ? (" " + all)[..^own.Length] : all);
    }
}
