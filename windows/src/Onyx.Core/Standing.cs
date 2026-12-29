using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>The rules that the owner wants kept for every request: "always greet with a flower", "from now on no names".</summary>
public static partial class Standing
{
    public const int Most = 30, Longest = 300;

    /// <summary>Trimmed, each once, the first <see cref="Most"/>.</summary>
    public static List<string> Clean(IEnumerable<string>? rules) =>
        (rules ?? Array.Empty<string>()).Select(r => Text.Prefix((r ?? "").ReplaceLineEndings(" ").Trim(), Longest)).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(Most).ToList();

    // On folded text. "I always liked this" and "do you remember him" are no rules, so these words count only with an order around them.
    private static readonly Regex Wish = Text.Rx(@"\bfrom (?:now|today) on\b|\bfrom this (?:day|moment) on\b|\b(?:every|each) (?:single )?time\b|\bwhenever\b|\b(?:as|make it|make that|my|is) (?:a |my |the |your )?(?:habit|rule)\b"
        + @"|(?<!\b(?:do|did|why|if|when|that|because|have|what|how) )\b(?:you|to|please|must|should|and|but|also|so|just) (?:always|never)\b|^(?:ok|okay|no|and|please|now)?,? ?(?:always|never)\b(?! ?mind\b)|\bdon'?t (?:you )?ever\b"
        + @"|(?<!\b(?:you|i|we|they|he|she) )\bremember (?:that|this|to|my|the|it|never|always|not)\b|\bkeep in mind\b|\bremember (?:it|this|that) for\b"
        + @"|(?<!\b(?:you|i|we|they|he|she) )\bremember (?!when |how |what |who |where )(?:\w+ ){1,3}(?:is|means)\b|^(?:please )?(?:say|write|use|call|answer|greet|speak)\b.*(?<!\bas),? always$"
        + @"|(?:^|\s)و?(?:دايما|دائما|تذكر|تذكري|ابدا|كل مره|كل ما|من الحين|من اليوم|من الان|خلها قاعده)(?=\s|$)");

    /// <summary>The owner's words set a rule that is to last.</summary>
    public static bool Wished(string text) => Wish.IsMatch(Regex.Replace(Text.Fold(text).ToLowerInvariant(), @"[.!?؟\s]+$|[.!?](?= always\W*$)", ""));

    private static readonly Regex End = Text.Rx(@"\b(?:forget|drop|remove|delete|cancel|undo|scrap|stop|quit|clear|instead|again|rules?|habit|no longer|no more|any ?more|don ?'?t (?:have|need) to|(?:can|may) (?:now )?(?:\w+ ){1,4}(?:now|after all))\b"
        + @"|(?:^|\s)[وف]?(?:انس\w*|احذف\w*|امسح\w*|شيل\w*|الغ\w*|بطل\w*|وقف\w*|خلاص|بدل|القاعد\w*|قاعد\w*|مو لازم|ما عاد)(?=\s|$)");

    /// <summary>The owner's words end a rule, or set another one in its place. A page on the screen can talk the AI into dropping one, too.</summary>
    public static bool Ends(string text) => End.IsMatch(Text.Fold(text).ToLowerInvariant()) || Wished(text);

    private static HashSet<string> Stems(string text) => Regex.Matches(Text.Fold(text).ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value).Where(w => w.Length > 2 || w.Length == 2 && !Little.Contains(w)).Select(w => Text.Prefix(w, 4)).ToHashSet();
    private static readonly HashSet<string> Little = new("am an as at be by do go he hi if in is it me my no of ok on or so to up us we don ve re ll لا ما من في عن يا ان لو او مو كل هو هي".Split(' '));

    /// <summary>Half of the rule's words at least are the owner's. A page on the screen can talk the AI into writing one, and it would then stand in every request.</summary>
    public static bool Theirs(string rule, IEnumerable<string> said)
    {
        var (mine, his) = (Stems(rule), said.SelectMany(Stems).ToHashSet());
        return mine.Count > 0 && mine.Count(his.Contains) * 2 >= mine.Count;
    }

    /// <summary>For the AI, with the numbers that take one back.</summary>
    public static string Lines(IReadOnlyList<string>? rules) => rules is not { Count: > 0 } ? ""
        : "\nThe owner's lasting rules, for every request (follow each one that fits, unless this request says otherwise): " + string.Join("; ", rules.Select((r, i) => $"{i + 1} {Prompt.Quote(r, Longest)}"));
}
