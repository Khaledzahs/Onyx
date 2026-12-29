using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// Spoken commands for the window in front that need no AI, English and Arabic. Only whole sentences, and only when they can mean
/// nothing but the window: "move this to the left" may be about a picture, so it goes to the AI.
/// </summary>
public static class WindowTalk
{
    // Words as OpenTalk.Key writes them: lower case, no marks, one space. Arabic also folded (Text.Fold).
    private const string Window = "(?:(?:this|that|the|my) )?(?:(?:current|front|whole) )?(?:window|app)", It = "(?:this|that|it|" + Window + ")",
        Put = "(?:put|move|snap|send|place|dock|push|shift)", Screen = "(?:the|my|this) (?:screen|monitor|display)",
        Side = "(?<where>left|right|top|bottom|upper|lower)";
    private const string ArThis = "(?:(?:هذه|هذي|هاي|هذا) )?", ArFrame = "(?:النافذه|الويندو|الشباك)", ArWindow = ArThis + "(?:" + ArFrame + "|التطبيق|البرنامج)", ArIt = "(?:ها|ه)?(?: (?:هذه|هذي|هاي|هذا|" + ArWindow + "))?",
        ArPut = "(?:ضع|حط|خلي|خل|انقل|حرك|ودي)", ArOn = "(?:علي |في |الي |ع )?", ArSide = "(?<where>(?:ال)?(?:ايسر|يسار|ايمن|يمين|علوي|اعلي|سفلي|اسفل))";

    private static readonly (Regex Said, string? Where)[] Commands = new (string, string?)[]
    {
        ($"minimi[sz]e(?: {It})?|hide {Window}", "minimize"),
        ($"maximi[sz]e(?: {It})?|make {Window} (?:full ?screen|full size)", "full"),
        ($"(?:center|centre) {Window}|{Put} {It} (?:in|to|at) the (?:middle|center|centre) of {Screen}|{Put} {Window} (?:in|to|at) the (?:middle|center|centre)", "center"),
        ($"{Put} {It} (?:to|on|onto) (?:the|my) (?:other|next) (?:screen|monitor|display)", "next"),
        ($"{Put} {It} (?:to|on|in|onto|into|at) the {Side} half(?: of {Screen})?", null),
        ($"{Put} {It} (?:to|on|at) the {Side}(?: hand)? side of {Screen}", null),
        // "To the top" can also mean in front of the others.
        ($"{Put} {Window} (?:to|on|at) the (?<where>left|right)(?:(?: hand)? side)?", null),
        ($"snap(?: {It})?(?: to| on)?(?: the)? {Side}(?: half| side)?", null),

        // With an app, نزل means "download".
        ($"(?:صغر|اخفي|اخف) {ArWindow}|نزل {ArThis}{ArFrame}", "minimize"),
        ($"كبر {ArWindow}", "full"),
        ($"وسط {ArWindow}|{ArPut} {ArWindow} (?:في |ب)?(?:الوسط|المنتصف|النص)|{ArPut}{ArIt} (?:في |ب)?(?:وسط|منتصف|نص) الشاشه", "center"),
        ($"{ArPut}{ArIt} (?:علي الشاشه|الي الشاشه|الشاشه|للشاشه|عالشاشه) (?:الثانيه|التانيه|الاخري|التاليه)", "next"),
        ($"{ArPut}{ArIt} {ArOn}(?:النصف|النص) {ArSide}(?: (?:من|في) الشاشه)?|{ArPut}{ArIt} {ArOn}(?:نصف|نص) الشاشه {ArSide}", null),
        ($"{ArPut}{ArIt} {ArOn}{ArSide} الشاشه", null),
        ($"{ArPut} {ArWindow} {ArOn}(?<where>(?:ال)?(?:يسار|يمين))", null),
    }.Select(c => (Text.Rx($"^(?:{c.Item1})$"), c.Item2)).ToArray();

    /// <summary>The steps, or null when the words are not plainly a command for the window in front.</summary>
    public static Local? Match(string raw)
    {
        var said = Regex.Replace(OpenTalk.Key(Text.Fold(Router.Clean(raw))), " (?:لو سمحت|من فضلك)$|" + Router.Tail, "");
        foreach (var (command, where) in Commands)
            if (command.Match(said) is { Success: true } hit) return Local.One(new Step.Snap(where ?? Place(hit.Groups["where"].Value)));
        return null;
    }

    private static string Place(string side) => side switch
    {
        "upper" => "top",
        "lower" => "bottom",
        _ when side.EndsWith("ايسر", StringComparison.Ordinal) || side.EndsWith("يسار", StringComparison.Ordinal) => "left",
        _ when side.EndsWith("ايمن", StringComparison.Ordinal) || side.EndsWith("يمين", StringComparison.Ordinal) => "right",
        _ when side.EndsWith("علوي", StringComparison.Ordinal) || side.EndsWith("اعلي", StringComparison.Ordinal) => "top",
        _ when side.EndsWith("سفلي", StringComparison.Ordinal) || side.EndsWith("اسفل", StringComparison.Ordinal) => "bottom",
        _ => side,
    };
}
