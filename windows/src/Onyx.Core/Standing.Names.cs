using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Which older rule a new one takes the place of, and the nicknames that the rules explain.</summary>
public static partial class Standing
{
    private static readonly Regex Instead = Text.Rx(@"\b(?:say|write|type|use|قل|قول|اكتب|استخدم) (?<a>.{1,40}?) (?:instead of|rather than|in place of|and not|not|بدل|بدال|وليس|مو|لا) (?<b>\S+)(?<rest>.*)$");
    private static readonly HashSet<string> Turns = new() { "never", "not", "don", "dont", "لا", "ابدا" }, Always = new(Turns) { "always", "do", "t", "please", "دايما", "دائما" };

    private static List<string> Plain(string rule) => Regex.Matches(Text.Fold(rule).ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value).ToList();

    /// <summary>The two cannot both be followed: "say KD instead of dinar" after "say dinar instead of KWD", "never" after "always", or one nickname for two people.</summary>
    // shortcut: only these three forms; any other rule that contradicts an older one goes when the AI writes unrule, as the prompt tells it
    public static bool Replaces(string rule, string old)
    {
        var (now, was) = (Plain(rule), Plain(old));
        if (now.SequenceEqual(was)) return false;
        if (Names(rule) is { } n && Names(old) is { } o) return n.Said.Equals(o.Said, StringComparison.OrdinalIgnoreCase);
        if (Instead.Match(string.Join(' ', now)) is { Success: true } x && Instead.Match(string.Join(' ', was)) is { Success: true } y)
        {
            // Of "KD to patients" the thing may be two words, so the rest is part of it or is the same in both.
            var (b, rest, a) = (x.Groups["b"].Value, x.Groups["rest"].Value, y.Groups["a"].Value);
            return rest == y.Groups["rest"].Value && (b == y.Groups["b"].Value || b == a) || y.Groups["rest"].Value.Length == 0 && b + rest == a;
        }
        return now.Exists(Turns.Contains) != was.Exists(Turns.Contains) && now.Where(w => !Always.Contains(w)).SequenceEqual(was.Where(w => !Always.Contains(w)));
    }

    private static readonly Regex Nick = Text.Rx(@"^(?i:(?:please |always )*remember (?:that )?)?(?i:when(?:ever)? i say )?(?!(?i:my name|the|it|he|she|this|that|there|today)\b|ال)(?<said>\p{L}[\p{L}'’-]*(?: \p{L}[\p{L}'’-]*)?),? "
        + @"(?i:is|means|it means|i mean|stands for|هو|هي|يعني) (?i:(?:always )?(?:my (?:\w+ )?(?:friend|brother|sister|cousin|colleague)|(?:a |the )?nickname (?:of|for)) )?(?<who>(?!ال)[\p{Lu}\p{Lo}][\p{L}'’-]*(?: [\p{Lu}\p{Lo}][\p{L}'’-]*){0,2})(?= (?:on|in|from)\b|[.,;]|$)");

    /// <summary>"Habibi is my friend Lina": the nickname, and whose it is. Null: the rule is about something else.</summary>
    public static (string Said, string Who)? Names(string rule) =>
        Nick.Match(Regex.Replace(rule.Trim(), "[\"“”«»]", "")) is { Success: true } m && !Naming.Pointing(m.Groups["said"].Value) ? (m.Groups["said"].Value, m.Groups["who"].Value) : null;

    /// <summary>The owner's words with each nickname that a rule explains as the name of the person.</summary>
    public static string Named(string words, IEnumerable<string> rules) =>
        rules.Select(Names).OfType<(string Said, string Who)>().Aggregate(words, (w, n) => Regex.Replace(w, $@"(?<!\p{{L}}){Regex.Escape(n.Said)}(?!\p{{L}})", n.Who.Replace("$", "$$"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
}
