using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// The words between two requests in one breath: "and while you're doing that", "and at the same time", "وبنفس الوقت". What stands before
/// and after them are two wishes, and a sentence that ends on them has only just begun its second one.
/// </summary>
public static class Joint
{
    private const string While = @"while you(?:['’ ]?re| are)? (?:still )?(?:(?:doing|working on|busy with|at|on) (?:that|this|it|them)|do (?:that|this|it))\b|while (?:that|this|it)(?:['’ ]?s| is)? (?:still )?(?:running|going on|happening)\b";
    private const string ArWhile = @"وا?نت تسوي(?:ه|ها| هذا| هذي| هذه| كذا| جذي)?(?!\w)";
    private const string Beside = While + @"|(?:at the same time|in the meantime|meanwhile)\b|" + ArWhile + @"|و?بنفس الوقت(?!\w)";
    private const string Links = @"(?:(?:and|also|then|but|so|plus|okay|ok|oh)\b[\s,]*|و(?:بعدين|كمان)(?!\w)\s*|و\s+)";
    private const string Ask = @"(?:i (?:want|need|would like) you to|i['’ ]?d like you to|(?:can|could|would|will) you|please|ا?بي[كج]|ا?بغا[كج])(?!\w)";

    private const string Wish = @"(?:i (?:want|need|would like) you to|i['’ ]?d like you to)";

    private static Regex Rx(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>"While you're doing that" as the beginning of a wish. In "wait there while you're doing that" it belongs to the sentence.</summary>
    private static readonly Regex Aside = Rx($@"^\s*(?:(?:{Beside})[\s,،]*)+(?=\S)|(?:[,.;:!?،؛؟]\s*|(?<=\b(?:and|also|then|but|so|ok|okay|oh|you to)\s+))(?:{While})[\s,،]*(?=\S)");
    /// <summary>The words with only "then" where it says "while you're doing that". Whom something is told, and that "that", are read from what is left.</summary>
    internal static string Plain(string words) => Aside.Replace(words, ". then ");

    /// <summary>The "while you're doing that" that a wish begins with.</summary>
    internal static readonly Regex Start = Rx($@"^\s*{Links}*(?:{Beside})[\s,،]*");
    /// <summary>Nothing after the joint, so it joins nothing any more.</summary>
    internal static readonly Regex Loose = Rx($@"[\s,;،]*(?:\b{Links}+)?(?<!\w)(?:{Beside})(?:[\s,،]*(?:{Wish}|{Ask}))?(?=[\s,،]*(?:$|[.;!?]|{Links}*(?:{Beside})))");

    private const string End = @"[\s,.…،-]*$";
    /// <summary>It ends on the beginning of the next wish: "and while you're doing that I want you to", "and also".</summary>
    /// <remarks>"Wait while you're doing that", "see you then" and "I think so" are whole.</remarks>
    private static readonly Regex Hangs = Rx($@"(?:^\s*(?:{Links}+(?:{Ask})?|{Links}*{Wish})"
        + $@"|(?:^\s*|[,.;:،]\s*|\s+(?={Links}|و)){Links}*(?:{Beside})[\s,،]*{Links}*(?:{Ask})?|[\s,.;،]+{Links}+{Wish}|[\s,.;،]+(?:and\b(?:\s+(?:also|then)\b)*|و(?:بعدين|كمان)?(?!\w))[\s,،]*(?:{Ask})?){End}");
    /// <summary>"Make me a sheet of my", "tell Dina that", "open Notepad and write": the last word cannot be the last one.</summary>
    private static readonly Regex Thing = Rx($@"(?:(?<=\w\s+)(?:my|the|an?|your)|(?<=\b(?:find|look|book|search|get|add|move|copy|send|go|switch|translate)\b.*(?<!\b(?:i|you|we|he|she|they)\s+(?:\w+\s+)?\w+)\s+)(?:to|for|of|from|into|near|about)|(?<=\b(?:find|look|book|search)\b.*\w{{3,}}\s+)in){End}"),
        Breaks = Rx($@"(?:\b(?:tell|text|message|ask|remind)\s+(?:my\s+)?\w+(?:\s+(?:on|in)\s+\w+)?\s+that|\b(?:saying|say)\s+that|\b(?:play|put)(?:\s+on)?\s+some|\b(?:sheet|table|list)\s+(?:of|for|with)|\bsearch\s+for"
            + $@"|(?:^|\b(?:and|then|also|you to|please|onyx|at the same time|meanwhile|(?:doing|do|at) (?:that|this|it)),?\s+)(?:write|type|tell|text|message|ask|open|find|put|make|create|add)|\b(?:قول|قل|خبر|بلغ)\s+\S+\s+ان|(?:^|\s)و?(?:افتح|اكتب|خبر)){End}"),
        // "What is it for" and "who is this my" ask.
        Asks = Rx(@"(?:^|[.,;!?،]|\b(?:and|also|then)\s)\s*(?:what|who|whose|where|which|why|how|when|is|are|was|did|does|do)\b(?:(?![.,;!?،]|\b(?:and|also|then)\b).)*$");

    /// <summary>"Okay", "so" and "ok then" are an answer or a sound, and begin nothing. "And also" does.</summary>
    private static readonly Regex Small = Rx(@"^\s*(?:(?:ok|okay|oh|so|then|but|plus|please)\b[\s,.…!]*)+$");
    /// <summary>"Who is on duty and".</summary>
    private static readonly Regex And = Rx(@"^[\s,.،]*(?:and|و)[\s,.…]*$");

    /// <summary>The message is what comes next: "tell Dina that", "قول لعمر ان".</summary>
    private static readonly Regex Letter = Rx($@"(?:\b(?:tell|text|message|ask|remind)(?:\s+(?:my\s+)?\w+(?:\s+(?:on|in)\s+\w+)?\s+that)?|\b(?:saying|say)\s+that|\b(?:قول|قل|خبر|بلغ)\s+\S+\s+ان|(?:^|\s)و?خبر){End}");

    /// <summary>The sentence is not over: the owner drew breath in the middle of it.</summary>
    public static bool Open(string words) => !Small.IsMatch(words) && (Hangs.IsMatch(words) || (Thing.IsMatch(words) || Breaks.IsMatch(words)) && !Asks.IsMatch(words));

    /// <summary>The whole wishes of an open sentence. Empty when it has only begun one: "search for" is no search, and "tell Dina that" no message.</summary>
    public static string Whole(string words)
    {
        if (Hangs.IsMatch(words)) return Hangs.Replace(words, "");
        foreach (var named in new[] { true, false })
            if (Wishes(words, named) is { Count: > 1 } all && words[..words.LastIndexOf(all[^1], StringComparison.Ordinal)] is var head && head[..(head.LastIndexOf(all[^2], StringComparison.Ordinal) + all[^2].Length)].TrimEnd(' ', ',', '،') is { Length: > 0 } before
                // "Tell Omar to cook and tell Dina that" can be one message to Omar.
                && !(named && Asked.ToSend(before))) return before;
        return "";
    }

    /// <summary>Only a joint and nothing before it: "and while you're doing that I want you to".</summary>
    public static bool Bare(string words) => Hangs.IsMatch(words) && Hangs.Replace(words, "").Length == 0;

    /// <summary>A whole question and one "and" too many. It is answered without its rest.</summary>
    public static bool Answerable(string words) => Whole(words) is { Length: > 0 } whole && And.IsMatch(words[whole.Length..]) && Spoken.Asks(whole);

    /// <summary>
    /// The places where a new wish clearly begins: after a sentence, "and while you're doing that", "and also". A message can say the last ones too
    /// ("tell Omar to cook and at the same time call me"), so after an order to send they count only before a question. A plain "and" never does.
    /// </summary>
    private static readonly Regex Seam = Rx($@"(?<sure>[.;!?؟؛]\s+{Links}*(?:(?:{Beside})[\s,،]*)?(?:{Ask}\s+)?|[\s,،]+{Links}*(?:{While}|{ArWhile})[\s,،]*(?:{Ask}\s+)?)|[\s,،]+(?:{Links}*(?:{Beside})|{Links}+(?={Wish}\s)|and\s+also\b|also\b|وكمان(?!\w))[\s,،]*(?:{Ask}\s+)?");

    /// <summary>The same, and "and message Dina", which is clear once the owner names Dina.</summary>
    private static readonly Regex Named = Rx($@"{Seam}|(?<sure>[\s,،]+(?:and\s+(?:then\s+|also\s+)?(?=(?:tell|text|message|ask|email|send)\s)|و(?=(?:قول|قل|خبر|ارسل|بلغ)\s)))");

    private static readonly Regex Link = Rx($@"^\s*{Links}*$");

    /// <summary>The wishes of one breath, as far as they are clearly apart.</summary>
    /// <param name="named">Every joint counts, because the owner says which wish they mean, and no more than that may go.</param>
    public static List<string> Wishes(string words, bool named = false)
    {
        var (all, from) = (new List<string>(), 0);
        foreach (Match m in (named ? Named : Seam).Matches(words))
        {
            if (m.Index == 0 || m.Index + m.Length >= words.Length || (!named && !m.Groups["sure"].Success && Asked.ToSend(words[from..m.Index]) && !Asks.IsMatch(words[(m.Index + m.Length)..]))) continue;
            // "Okay and then" is no wish.
            if (!Link.IsMatch(words[from..m.Index])) all.Add(words[from..m.Index]);
            from = m.Index + m.Length;
        }
        all.Add(words[from..]);
        return all;
    }

    /// <summary>These words are what the open sentence waited for. After "a sheet of my" comes a thing, and after "tell Dina that" a message: an order there is one of its own.</summary>
    /// <remarks>"Write" takes any words, also "buy milk".</remarks>
    public static bool Goes(string open, string rest) => !(Thing.IsMatch(open) || Letter.IsMatch(open)) || !(Which.Orders(rest) || Spoken.Commands(rest));
}
