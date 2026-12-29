using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// Finds an English name that speech wrote in Arabic letters: "ديسكورد" is Discord, "جوجل كروم" is Google Chrome. Arabic has no
/// fixed spelling for these (كروم, قوقل/جوجل/غوغل), so each English name becomes a pattern of the letters that people write for its sounds.
/// </summary>
public static class Names
{
    private static readonly ConcurrentDictionary<string, (Regex Whole, Regex? Start)> Patterns = new();

    private static bool Arabic(char c) => c is >= '\u0620' and <= '\u064A' or 'پ' or 'چ' or 'ڤ' or 'گ' or 'ک' or 'ی';

    /// <summary>
    /// The one name that fits, and whether it is the whole name or the name without its <see cref="Kinds"/>. Null when none or more
    /// than one fits, so a doubt goes to the AI. Several names may stand for one value.
    /// </summary>
    public static (T Value, bool Whole)? Pick<T>(string spoken, IEnumerable<KeyValuePair<string, T>> names) where T : notnull
    {
        var said = Letters(spoken);
        if (said.Length < 2 || !said.Any(Arabic)) return null;
        // "الديسكورد" has the article, "اليستريتور" (Illustrator) only looks like it.
        var forms = said.StartsWith("ال", StringComparison.Ordinal) && said.Length > 4 ? new[] { said, said[2..] } : new[] { said };
        HashSet<T> whole = new(), start = new();
        foreach (var (name, value) in names)
        {
            var (all, first) = Patterns.GetOrAdd(name, Build);
            if (forms.Any(all.IsMatch)) whole.Add(value);
            else if (said.Length > 2 && first is not null && forms.Any(first.IsMatch)) start.Add(value);
        }
        var found = whole.Count > 0 ? whole : start;
        return found.Count == 1 ? (found.First(), whole.Count > 0) : null;
    }

    /// <summary>What Arabic calls Windows' own apps and folders, spelled as <see cref="Text.Fold"/> spells it and without the article.</summary>
    private static readonly Dictionary<string, string> Own = new()
    {
        ["اعدادات"] = "settings", ["متصفح"] = "browser", ["انترنت"] = "browser", ["حاسبه"] = "calculator", ["اله الحاسبه"] = "calculator", ["اله حاسبه"] = "calculator",
        ["ملفات"] = "file explorer", ["مستكشف الملفات"] = "file explorer", ["تنزيلات"] = "downloads", ["تحميلات"] = "downloads", ["مستندات"] = "documents", ["صور"] = "pictures",
        ["فيديوهات"] = "videos", ["موسيقي"] = "music", ["سطح المكتب"] = "desktop", ["مفكره"] = "notepad", ["ملاحظات"] = "sticky notes", ["رسام"] = "paint", ["متجر"] = "microsoft store",
        ["تقويم"] = "calendar", ["ساعه"] = "clock", ["منبه"] = "clock", ["طقس"] = "weather", ["خرائط"] = "maps", ["لوحه التحكم"] = "control panel", ["مدير المهام"] = "task manager",
        ["موجه الاوامر"] = "command prompt",
    };

    /// <summary>The English name of a Windows app or folder that was said in Arabic: "الإعدادات" is Settings. Else null.</summary>
    public static string? English(string spoken) => Own.GetValueOrDefault(Regex.Replace(Text.Fold(Router.Key(spoken)), "^(?:مجلد )?(?:ال)?(?!ه )", ""));

    /// <summary>Spelled one way and without spaces: "واتس آب" and "واتساب" are the same name.</summary>
    private static string Letters(string s) => string.Concat(Text.Fold(Router.Key(s)).Where(c => c != ' '));

    /// <summary>Words that people leave out at the end of a name. After any other word it is another thing: "القروب" is a group and not Crop Images.</summary>
    private static readonly HashSet<string> Kinds = new() { "desktop", "launcher", "player", "media", "app", "studio", "workplace", "games" };

    private static (Regex, Regex?) Build(string name)
    {
        var names = Text.Split(Text.Fold(Router.Key(name)), ' ');
        var words = names.Select(Word).ToList();
        var own = names.FindLastIndex(w => !Kinds.Contains(w)) + 1;
        var rest = "";
        for (int i = words.Count - 2; i >= own; i--) rest = $"(?:{words[i]}{rest})?";
        return (Text.Rx("^" + string.Concat(words) + "$"), own > 0 && own < words.Count ? Text.Rx("^" + string.Concat(words.Take(own)) + rest + "$") : null);
    }

    private static readonly Regex Sounds = Text.Rx(
        "^one|^gm|^x|^kn|^wr|^wh|gpt|tch|sch|[ts]+ion|st|cc(?=[eiy])|xc(?=[eiy])|sc(?=[eiy])|ch|sh|th|ph|gh|dg|pb|ng(?![aeiouwy])|[ckq]+|[aeiouwy]+|(.)\\1*");

    /// <summary>One word as Arabic letters. A short word may also be spelled out. One without a vowel, or of two vowels, always is: "في ال سي" for VLC, "اي ايه" for EA.</summary>
    private static string Word(string word)
    {
        var parts = Sounds.Matches(word).ToList();
        static bool Vowel(Match m) => "aeiouwy".Contains(m.Value[0]) && !m.Value.StartsWith("wr", StringComparison.Ordinal) && !m.Value.StartsWith("wh", StringComparison.Ordinal) && m.Value != "one";
        // The only vowel, or one between two sounds, tells the name from other words: "سلك" is a wire and not Slack.
        var few = parts.Count(m => !Vowel(m)) <= 2 || parts.Count(m => Vowel(m) && (m.Value != "e" || m.Index + 1 < word.Length)) == 1;
        var sb = new StringBuilder();
        // "اسبوتيفاي", "انفيديا": Arabic does not start with two consonants.
        if (word.Length > 1 && !Vowel(parts[0]) && !"aeiouwyh".Contains(word[1]) && !Arabic(word[0])) sb.Append("ا?");
        foreach (var m in parts)
        {
            var end = m.Index + m.Length;
            var next = end < word.Length ? word[end] : ' ';
            // A silent e is never written: "ستوري" is a story and not the Store. Adobe is "ادوبي".
            if (m.Value == "e" && next == ' ' && parts.Count(Vowel) > 1 && word != "adobe") continue;
            sb.Append(Vowel(m) ? Vowels(m.Value, m.Index == 0, few, next) : Consonant(m.Value, m.Index == 0, next));
        }
        if (!word.All(char.IsAsciiLetter)) return sb.ToString();
        var spelled = string.Concat(word.Select(Spelled));
        return !word.Any("aeiouy".Contains) || (word.Length == 2 && parts.Count == 1 && Vowel(parts[0])) ? spelled : word.Length <= 3 ? $"(?:{sb}|{spelled})" : sb.ToString();
    }

    private static string Consonant(string s, bool first, char next) => s switch
    {
        "one" => "وا?ن",
        "gm" => "جيم",
        "x" when first => "(?:اي?كس|ز)",
        "kn" => "ن",
        "wr" => "و?ر",
        "wh" => "و",
        "gpt" => "جيبيتي",
        "tch" => "تش",
        "sch" => "(?:ش|س[كق])",
        "st" => "[سصز]ت",
        "cc" or "xc" => "كس",
        "sc" => "سس?",
        "ch" => "(?:تش|[شكچخ])",
        "sh" => "ش",
        "th" => "(?:[ثذد]|ته)",
        "ph" => "ف",
        "gh" => "[غجق]?",
        "dg" => "د?ج",
        "pb" => "[بپ]ب?",
        "ng" => "ن[جقغكگ]?",
        _ when s.EndsWith("ion", StringComparison.Ordinal) => "ش[اوي]?ن",
        _ => s[0] switch
        {
            'c' when s == "c" && next is 'e' or 'i' or 'y' => "[سص]",
            'c' or 'k' or 'q' => "[كقک]",
            'b' or 'p' => "[بپ]",
            'd' => "[دض]",
            'f' => "ف",
            'g' => "[جقغكگ]",
            'h' => first ? "[هح]" : "[هح]?",
            'j' => "ج",
            'l' => "ل",
            'm' => "م",
            'n' => "ن",
            'r' => "ر",
            // "Visual" is فيجوال.
            's' => next == 'u' ? "[سصزجش]" : "[سصز]",
            't' => "[تط]",
            'v' => "[فڤ]",
            'x' => "[كق][سز]",
            'z' => "[زسظ]",
            '1' => "(?:[1١]|وا?ن)",
            '7' => "(?:[7٧]|سي?فن)",
            var d when char.IsAsciiDigit(d) => $"[{d}{(char)(d - '0' + '٠')}]{{{s.Length}}}",
            _ => Regex.Escape(s),
        },
    };

    private static string Vowels(string run, bool first, bool few, char next)
    {
        // "تايمز" is the Times and not Teams.
        if (!first && run is "ea" or "ee") return "يا?ي?";
        if (first || run.Length > 1)
        {
            bool Has(string any) => run.Any(any.Contains);
            var letters = "ءئؤ" + (Has("aeiuy") || run.Contains("ow") ? "ا" : "") + (Has("ouw") ? "و" : "") + (Has("aeiuy") ? "ي" : "");
            var most = Math.Min(run.Length + 1, 4);
            if (first) return (run[0] switch { 'w' => "و", 'y' => "ي", 'u' => "[اي]", _ => "ا" }) + $"[{letters}]{{0,{most}}}";
            return $"[{letters}]{{{(run == "ue" ? 0 : 1)},{most}}}";
        }
        // The vowel at the end is always written: "قمر" is the moon and not Camera.
        if (run == "a" && next == ' ') return "[اه]";
        // One letter, or "اي" as in "درايف", or "يو" as in "ميوزك": "روان" is a name and not Run.
        var one = run switch { "a" when next == 'l' => "اي?|[وي]", "a" or "i" => "اي?|ي", "e" => "[اي]", "u" => "يو|[اوي]", "y" => "ا?ي", _ => "و" };
        return $"(?:{one})" + (run != "e" && (next == ' ' || (few && run is not ("i" or "u"))) ? "" : "?");
    }

    private static string Spelled(char c) => c switch
    {
        'a' => "ايه?", 'b' => "بي", 'c' => "سي", 'd' => "دي", 'e' => "اي", 'f' => "اي?ف", 'g' => "جي", 'h' => "ات?ش", 'i' => "اي", 'j' => "جيه?", 'k' => "كيه?", 'l' => "اي?ل", 'm' => "اي?م",
        'n' => "اي?ن", 'o' => "او", 'p' => "[بپ]ي", 'q' => "كيو", 'r' => "ا+ر", 's' => "اي?س", 't' => "تي", 'u' => "يو", 'v' => "[فڤ]ي", 'w' => "دبليو", 'x' => "اي?كس", 'y' => "واي", _ => "زي?د?",
    };
}
