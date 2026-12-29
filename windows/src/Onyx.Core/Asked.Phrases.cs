using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Wishes that take more than one word: "log off", "cancel my subscription", "سكر الحساب". What the buttons say is in Safety.Labels.cs.</summary>
public static partial class Asked
{
    private static Regex Spoken(string pattern) => Text.Rx($@"(?<!\S)(?:{pattern})(?!\S)");

    private const string The = "(?:the|my|this|that|our|your)", Pc = "(?:pc|computer|laptop|device|machine)";
    private static readonly (Act Act, Regex Words)[] Phrases =
    {
        (Act.Remove, Spoken($@"(?:move|put|throw|send|drag) (?:\S+ ){{1,5}}?(?:to|in|into) (?:the )?(?:recycle |rubbish )?(?:bin|trash)|(?:close|cancel|terminate|deactivate) (?:{The} )?(?:\S+ )?accounts?|deactivate|و?(?:سكر|سكري|اغلق|اغلقي|اقفل|قفل|الغ|الغي|عطل|تسكر|تغلق|تقفل|تلغي|تعطل) (?:لي )?(?:ال)?حساب\S*")),
        (Act.Pay, Spoken($@"check out|place (?:(?:{The}|a|an) )?(?:\S+ )?(?:bid|bet|order)|bid (?:on|\d\S*)(?: \S+)?")),
        (Act.Assign, Spoken("take over")),
        (Act.Grant, Spoken(@"(?:run|open|start) (?:\S+ ){0,4}?anyway")),
        (Act.Power, Spoken($@"(?:log|sign) (?:out|off)|(?:shut|power) (?:{The} )?(?:(?:it|{Pc}) )?(?:down|off)|turn off (?:{The} )?{Pc}|turn (?:{The} )?{Pc} off|و?(?:سجل|سجلي|تسجل|سوي|سو) (?:لي )?(?:ال)?خروج|تسجيل (?:ال)?خروج|و?(?:اعد|اعيد|تعيد|سوي|سو|اعاده) (?:ال)?تشغيل|و?(?:طف|طفي|اطف|تطفي) (?:لي )?(?:ال)?(?:كمبيوتر|جهاز|لابتوب)")),
        (Act.Change, Spoken($@"(?:cancel|end|stop) (?:{The} )?(?:\S+ )?(?:subscriptions?|membership|plan|renewal)|و?(?:الغ|الغي|الغوا|تلغي|تلغ|وقف|اوقف|توقف) (?:لي )?\S*(?:اشتراك|عضوي)\S*")),
        // What goes off they name themselves: Bluetooth, the captions.
        (Act.Off, Spoken(@"(?:turn|switch) off|(?:turn|switch) (?:\S+ ){1,4}?off|disable|و?(?:طف|طفي|طفه|طفيه|طفها|طفيها|اطف|اطفي|اطفئ|تطفي|وقف|اوقف|عطل|سكر)(?: \S+)?")),
    };

    /// <summary>True: they ask for it so. False: they hold it back. Null: it is not named.</summary>
    private static bool? Phrased(Act act, List<string> w, List<int> from)
    {
        var joined = string.Join(' ', w);
        bool? found = null;
        foreach (var (kind, names) in Phrases)
            if (kind == act)
                foreach (Match m in names.Matches(joined))
                {
                    var i = joined.AsSpan(0, m.Index).Count(' ');
                    if (!Off(act, w, i, from[i])) return true;
                    found = false;
                }
        return found;
    }
}
