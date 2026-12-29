using System.Text.RegularExpressions;

namespace Onyx.Core;

public static partial class Recall
{
    private static readonly Regex CodeBox = Text.Rx(@"\b(?:verification|security|log ?in|sign ?in|access|auth\w*|one ?time|confirmation|sms|pass|enter (?:the |your )?) ?code\b|^code$|\b(?:otp|2fa|pin|passcode|one ?time)\b|\b(?:\d|six|four) ?digit\b|\bdigit \d\b|\bcode (?:character|digit)\b|\bcode (?:we|i) (?:have )?(?:just )?(?:sent|texted|emailed)\b|\bcode (?:was |is )?sent\b|\bsteam ?guard\b|^sms$|^g$|(?:رمز|كود) (?:التحقق|الدخول|المرسل|الامان|التاكيد)|(?:ادخل|اكتب) (?:ال)?(?:رمز|كود)(?! ال?بريدي)|^(?:ال)?(?:رمز|كود)$"),
        EntryPage = Text.Rx(@"\b(?:sign|log) ?(?:in|on)\b|\blogin\b|\bverif(?:y|ication)\b|\b(?:two|2) ?(?:factor|step)\b|\b2fa\b|\bauthenticat\w*|\bsteam ?guard\b|\bconfirm (?:your|the) (?:e ?mail|phone|number|account|identity)\b|\bcheck your (?:phone|e ?mail)\b|تسجيل الدخول|التحقق|تحقق من|تاكيد (?:ال)?(?:بريد|رقم|حساب|هويه|هويتك)"),
        Dictated = Text.Rx(@$"\b{Digit}|@|\bat\b.*\bdot\b"), Number = Text.Rx(@"\d+"),
        // "Type 4711", "four seven one one": nothing but digits is a code more often than anything worth remembering.
        Bare = Text.Rx(@$"^\W*(?:(?:onyx|please|just|type|write|enter|put|it is|it's|(?:the )?(?:number|code|pin) (?:is|it's)|اكتب|ادخل|حط|(?:ال)?رقم(?: هو)?)\W+)*(?:[a-z]\W?)?(?:{Digit}\W*){{4,}}(?:(?:please|now|there|here|(?:and )?(?:press |hit )?enter|in(?:to)? (?:the |that |this )?(?:box|field)|لو سمحت|هنا|هناك|الحين)\W*)*$");

    /// <summary>
    /// The page asks who somebody is: its title or a box says so, or it has a row of boxes for one digit each. What goes in there is no memory,
    /// whatever the owner called it.
    /// </summary>
    /// <param name="boxes">The labels of its text boxes.</param>
    public static bool Entry(string title, IReadOnlyList<string> boxes) => boxes.Count > 0
        && (EntryPage.IsMatch(Router.Key(Text.Fold(title))) || boxes.Any(b => CodeBox.IsMatch(Router.Key(Text.Fold(b))))
            || boxes.Count <= 10 && boxes.GroupBy(b => Number.Replace(b, "").Trim()).Any(g => g.Count() is >= 4 and <= 8 && (g.Key.Length == 0 || g.All(b => Number.IsMatch(b)))));

    /// <summary>There are digits in it, also spelled out ones, or an address.</summary>
    public static bool Dictates(string words) => Dictated.IsMatch(Text.Fold(words).ToLowerInvariant());
}
