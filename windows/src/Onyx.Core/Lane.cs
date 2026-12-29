using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>How a request is thought about: at once, with a picture in the first round, or with more effort.</summary>
public enum Lane { Quick, Eyes, Think }

/// <summary>
/// Picks the lane from the owner's words, without the AI and before the first round. A wrong guess costs one round: a quick session can
/// still ask for a picture or say that it is hard, and more effort is only what it may use.
/// </summary>
public static class Lanes
{
    /// <summary>What follows is for a person, an app or a search, and is not thought about: "tell her why I'm late", "play why by ...".</summary>
    private static readonly Regex Passes = Text.Rx(
        @"^(?:(?:please|just|can you|could you|now|then) )*(?:(?:tell|ask|text|message|remind|let) (?!me\b)|(?:type|say|play|open|close|google|send|delete|save|download|upload|attach|print|share|move|rename|paste|draw|put on|turn|search|find|take a)\b)" +
        @"|^(?:لو سمحت |ممكن )?(?:و)?(?:(?:قول|قولي|قل|خبر|بلغ|اسال)(?!(?:ي)? لي\b)|(?:ارسل|دز|طرش|ابعث|اكتب له|اكتب لها|شغل|حط|افتح|سكر|اقفل|احذف|امسح|احفظ|نزل|انسخ|ارسم|ابحث)(?:ي)?)\b");

    private static readonly Regex Seen = Text.Rx(
        @"\b(?:picture|photo|pic|image|screenshot|scan|receipt|invoice|chart|graph|diagram|drawing|x ray|handwriting|handwritten|this letter|the letter)s?\b" +
        @"|\bwhat (?:does|do) (?:this|that|it|these|the sign|the label) say\b|\bwhat (?:is|s) (?:this|that)$|\bwhat am i looking at\b" +
        @"|\bhow (?:does|do) (?:it|this|that|they|these) look\b|\bwhat (?:is|s) wrong (?:here|with (?:this|it))\b" +
        // Pointing at what no list names. A picture they ask for in a turn of its own costs two seconds.
        @"|\b(?:point (?:at|to)|hover|what do you see|(?:can|do) you see|look at (?:this|that|the screen|my screen))\b|\bthe (?:red|green|blue|yellow|orange|purple|pink|white|black|gr[ae]y|round|big|small|little) (?:button|dot|circle|box|icon|one|thing|square|arrow|star)\b|\b(?:thumbnail|logo|icon)s?\b" +
        @"|\b(?:اشر|اشري) (?:علي|الي)\b|\bشو شايف\b|\b(?:ال)?(?:زر|دائره|مربع|ايقونه|نقطه) (?:ال)?(?:احمر|حمرا|حمراء|اخضر|خضرا|خضراء|ازرق|زرقا|زرقاء|اصفر|صفرا|صفراء|برتقالي|بنفسجي|وردي|ابيض|اسود)\b" +
        @"|\b(?:و|ف)?(?:ال|هال|بال|بهال|لل|ل|ب)?(?:صوره|صورت|صور|سكرين|ايصال|فاتوره|رسمه|مخطط|اشعه|خط اليد|مكتوب)\b");

    private static readonly Regex Hard = Text.Rx(@"\bthink (?:(?:really|very|extra) )?(?:hard|harder|deep|deeply|carefully|long)\b|\btake your time\b|\bفكر(?:ي)? (?:زين|كويس|منيح|عدل|بعمق|اكثر)\b|\bخذ وقتك\b");

    private static readonly Regex Thinks = Text.Rx(
        @"\bcompar(?:e|ison)\b|\b(?:work|figure) (?:it |this |that )?out\b|\b(?:calculate|analy[sz]e|evaluate|think (?:about|through|of a))\b|\bpros and cons\b" +
        @"|\b(?:plan (?:my|our|the|a|out)|(?:a|make|write|need) (?:\w+ )?plan)\b|\bwhich (?:\w+ ){0,4}(?:is|are) (?:the )?(?:best|better|cheaper|cheapest)\b" +
        @"|\bshould i\b|^why\b|\b(?:me|out|explain|understand) why\b|\b(?:double )?check that\b|\bsummari[sz]e (?:all|every|everything)\b|\bexplain\b" +
        @"|\b(?:و|ف)?(?:قارن|احسب|احسبي|حلل|فكر|راجع|خطط|اشرح|ليش|لماذا|ليه)\b|\b(?:خطه|شنو افضل|ايش افضل|وش افضل|ايهم افضل|ايهما افضل|اي واحد افضل|اي وحده افضل|شنو احسن|ايهم احسن)\b");
    /// <summary>With a picture these are thought about, too.</summary>
    private static readonly Regex Sums = Text.Rx(@"\b(?:add (?:\w+ ){0,3}up|add (?:all|the)|sum|split|average|percent|convert|difference)\b|\b(?:اجمع|مجموع|اقسم|الفرق)\b");

    /// <summary>The words are about something that only a picture shows, so it goes with the first round, also when the lane is <see cref="Lane.Think"/>.</summary>
    public static bool Looks(string words)
    {
        var said = Said(words);
        return Seen.IsMatch(said) && !Passes.IsMatch(said);
    }

    /// <param name="pictures">The AI may see the screen.</param>
    public static Lane For(string words, bool pictures)
    {
        var said = Said(words);
        var looks = Looks(words);
        // Each part of "tell Sara I'm late and compare the two offers" for itself.
        if (Hard.IsMatch(said) || (looks && Sums.IsMatch(said)) || Regex.Split(said, " (?:and then|and|then|وبعدين|بعدين|ثم) ").Any(part => Thinks.IsMatch(part) && !Passes.IsMatch(part))) return Lane.Think;
        return looks && pictures ? Lane.Eyes : Lane.Quick;
    }

    /// <summary>What <see cref="IBrain.Effort"/> gets: "low", "medium" or "high".</summary>
    public static string Effort(Lane lane, string words) => lane != Lane.Think ? "low" : Hard.IsMatch(Said(words)) ? "high" : "medium";

    private static string Said(string words) => OpenTalk.Key(Text.Fold(words));
}
