using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Whether the owner wants their own unsent text changed, now and by Onyx.</summary>
public static partial class SendCheck
{
    private const string Verb = "(?:change|edit|fix|correct|proofread|translate|rewrite|rephrase|reword|shorten|polish|improve|finish|complete|continue|add|append|insert|replace|delete|remove|clear|erase|make|turn|put|write|type|say)",
        Later = "(?:later|tomorrow|tonight|afterwards|another time|some other time|eventually|some ?day|not (?:now|yet)|in a (?:bit|minute|while|moment)|next (?:week|time|month))";

    /// <summary>"Don't delete it", "no need to change the text", "keep what I wrote". "Why don't you change it" and "don't forget to change it" are wishes.</summary>
    private static readonly Regex Denied = Text.Rx("(?:\\b(?:(?<!\\bwhy )don ?t|do not|does not|doesn ?t|never|not|without|no need(?: to| for you to)?|needn ?t|(?:shouldn|mustn|can|won|wouldn|didn) ?t(?! you\\b)|cannot|stop|avoid)"
        + $"(?: (?:you|to|ever|even|please|just|want|need|have|going|gonna|dare|try|bother|yet|it|or|and|touch|change|delete))* (?:{Verb}|send|touch|lose|wipe|overwrite)\\b|\\bnot instead\\b)"
        + "|^(?:(?:please|onyx|just|ok|okay|no|and|so|now) )*(?:keep|leave) |(?:^| )(?:و?لا ?ت(?!رجم)|(?:و?لا|بدون|بلا|من غير|مب|مو) (?:ما )?(?:ا?ت(?!رجم)|تغير|تعديل|مسح|حذف))");

    /// <summary>"I'll change it", "he wants to change it", "did you change it", "delete it later": it is said of somebody else, of another time, or asked.</summary>
    private static readonly Regex Others = Text.Rx(
        $"\\bi (?:(?:ll|will|can|could|should|must|might|may|have|had|did|already|ve|am|m|was|going|gonna|about|trying|always|usually|never|probably|maybe|also|just|to|not|t|later|then|still) )+{Verb}\\b"
        + $"|\\b(?!(?:i|you|d|would|really|also|now|still|just)\\b)\\w+ (?:(?:ll|will|would|can|could|should|must|might|may|(?:want|need|like|plan)s? to|wanted to|needed to|ha(?:s|ve|d) to|tr(?:ies|ied) to|(?:is|are|was|were|s|re) (?:going|about|trying|planning|supposed|allowed) to) (?:(?:probably|maybe|just|also|always|never|have to|to) )*|(?:said|says|told me|asked me|thinks) (?:(?:that|i|we|you|should|must|have|to) )*){Verb}\\b"
        + $"|\\b(?:should|shall|can|may|could|do|did|would|will|must) (?:i|we|he|she|they) {Verb}\\b|\\b(?:did|have|had) you (?:already )?{Verb}\\b|\\bhow (?:to|do|can|would|does) (?:\\w+ )?{Verb}\\b|\\b(?:if|when|because|whether|since|unless|in case) (?:i|you|we|he|she|they) {Verb}\\b"
        + "|\\b(?:he|she|they|we|nobody|someone|somebody) (?:\\w+ ){1,3}(?:what|that) i\\b"
        + $"|\\b{Verb} (?:(?:it|this|that|all|everything|them)(?: (?:text|message))?|(?:the|my) (?:\\w+ )?(?:text|message|words?|draft|box)|what i \\w+)(?: (?:for me|please|then|maybe))* {Later}\\b|\\b(?:later|tomorrow) (?:you (?:can|should|will|may) )?{Verb}\\b"
        + "|(?:^| )(?:هو|هي|هم|احنا) (?:\\w+ ){0,3}[يتن]\\w+|^(?:(?:لو سمحت|بس|ممكن) )*\\w+(?: (?:النص|الرساله|الكلام|هذا|هذي))? (?:بعدين|باجر|بكره|بكرا|غدا|لاحقا)(?!\\w)");

    private static readonly Regex Clause = new(@"[.,;:!?،؛؟\n]+", RegexOptions.CultureInvariant);

    private static bool Names(string key) => Edit.IsMatch(key) || Rewords.IsMatch(key);
    /// <summary>"Change it to I will fix it tomorrow": what comes then is the new text, and holds nothing back.</summary>
    private static readonly Regex NewText = Text.Rx($"(?<=\\b{Verb} (?:it|this|that|(?:the|my) (?:\\w+ )?\\w+|what i \\w+) (?:to|with|into)) .*$");
    private static bool Held(string key) => NewText.Replace(key, "") is var said && (Denied.IsMatch(said) || Others.IsMatch(said));

    /// <summary>The part of the sentence that names the change: "I don't like it, change it" is one, though it begins with a "don't". Without a pause between them all of it counts.</summary>
    private static List<string> Parts(string words)
    {
        var whole = Router.Key(Text.Fold(words));
        // "Tell Sara to change it" is a message of its own, also when a comma stands in it.
        if (!Names(whole)) return new();
        var parts = Clause.Split(Text.Fold(words)).Select(Router.Key).Where(Names).ToList();
        return parts.Count > 0 ? parts : new() { whole };
    }

    /// <summary>The owner wants what stands in the box changed: "fix what I wrote", "translate this". What they hold back, put off or tell of somebody else is no such wish.</summary>
    public static bool Edits(string words) => Parts(words).Exists(p => !Held(p));

    /// <summary>The same for all the words of a request, the newest first: "no, don't change it" takes back an older wish.</summary>
    public static bool Edits(IEnumerable<string> words) => words.FirstOrDefault(w => Edits(w) || Parts(w).Exists(Denied.IsMatch)) is { } counts && Edits(counts);
}
