using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>"Habibi is Torvenko, always remember that": the owner says what else they call somebody.</summary>
public static class Naming
{
    private const string Lasts = @"(?:please\s+)?(?:always\s+)?(?:remember|keep in mind)(?:\s+(?:that|this|it))?|from now on|always|(?:دايما?|دائما?)?\s*تذكري?(?:\s+(?:هذا|هالشي|ان|أن))?|من الحين(?:\s+ورايح)?";
    private static readonly Regex[] Shapes =
    {
        Text.Rx(@"(?i)^\s*(?:(?:hey|ok|okay|" + Lasts + @")[\s,:،]+)*(?:when(?:ever)?|if|every time)\s+i\s+say\s+(?<called>.+?)[\s,،]+(?:i\s+(?:always\s+)?mean|that\s+means|that['’]?s|it\s+means)\s+(?<name>.+?)[\s.!]*$"),
        Text.Rx(@"^\s*(?:(?:" + Lasts + @")[\s,:،]+)*(?:لما|اذا|إذا|كل ما)\s+[اأ]?قول\s+(?<called>.+?)[\s,،]+(?:[اأ]قصد|قصدي|يعني)\s+(?<name>.+?)[\s.!]*$"),
        Text.Rx(@"(?i)^\s*(?:(?:hey|ok|okay|" + Lasts + @")[\s,:،]+)*(?<called>.+?)\s+(?:is|means|هو|هي|يعني)\s+(?<name>.+?)(?:\s*[,.،]?\s*(?:and\s+)?(?:" + Lasts + @"))?[\s.!]*$"),
    };
    private static readonly Regex Word = Text.Rx(@"[\p{L}\p{M}\p{N}]+");
    private static readonly HashSet<string> Points = new("it this that he she they who what where when there here i you we everything something nothing today tomorrow him her them his hers their theirs its me us mine yours ours these those one someone somebody anyone anybody everyone everybody هذا هذي هذول ذاك هو هي هم هن انا انت انتي احنا نحن له لها لهم اياه".Split(' '));

    private static readonly Regex Owned = Text.Rx(@"^(?i:my|our|the)\s"), Role = Text.Rx(@"(?i)\b(?:friend|bestie|buddy|mate|bro|brother|sis|sister|cousin|uncle|aunt|auntie|mom|mum|mama|mother|dad|baba|father|son|daughter|kid|wife|husband|fianc[eé]e?|boyfriend|girlfriend|partner|grandma|grandmother|grandpa|grandfather|nephew|niece|neighbou?r|roommate|colleague|coworker|manager|boss|supervisor|lead|leader|chief|director|secretary|assistant|receptionist|doctor|dentist|nurse|teacher|tutor|coach|trainer|lawyer|accountant|barber|driver|cook|nanny|maid|guard|landlord|guy|man|lady|girl|boy|love|heart|life|soul|dear|darling|honey|baby|babe|king|queen|angel)$");

    /// <summary>"My car", "the wifi": what is said of it is a fact. "My manager" is somebody.</summary>
    internal static bool Thing(string called) => Owned.IsMatch(called) && !Role.IsMatch(called);

    /// <summary>"Him" is somebody else each time, so it is nobody's nickname: a reply would go to the wrong person for good.</summary>
    internal static bool Pointing(string called) => Word.Matches(called).Any(w => Points.Contains(Known.Key(w.Value)));

    /// <summary>
    /// What they say, and who that is. Null when the words mean something else: a fact, or one person's name for another person, or no wish that it lasts.
    /// Those are for the AI.
    /// </summary>
    /// <param name="ordinary">A real word, so no name: "my car is outside, remember that".</param>
    public static (string Called, string Name)? Of(string text, Known known, Func<string, bool> ordinary)
    {
        text = text.Trim();
        if (text.Length > 120 || Recall.Secret(text)) return null;
        var at = Array.FindIndex(Shapes, s => s.IsMatch(text));
        if (at < 0 || (at == 2 && !Standing.Wished(text.Replace(",", "").Replace("،", "")))) return null;
        var m = Shapes[at].Match(text);
        var (called, name) = (m.Groups["called"].Value.Trim(' ', '"', '“', '”', '\'', ','), m.Groups["name"].Value.Trim(' ', '"', '“', '”', '\'', ','));
        return Fits(called, name, known, ordinary);
    }

    private static readonly Regex Over = Text.Rx(@"^\s*(?i:(?:please|ok|okay|no)[\s,]+)*(?:(?i:forget)(?:\s+(?i:that))?|انس[ىي]?(?:\s+[اأ]ن)?)\s+(?<called>.+?)\s+(?:(?i:is|means)|هو|هي|يعني)\s+(?<name>.+?)[\s.!]*$");

    /// <summary>"Forget that Habibi is Torvenko": the nickname and whose it was. Null: nobody on the list is called so.</summary>
    public static (string Called, KnownName Who)? Gone(string text, Known known) =>
        Over.Match(text) is { Success: true } m && known.All.FirstOrDefault(n => Known.Key(n.Name) == Known.Key(m.Groups["name"].Value)) is { } who
        && who.Called.FirstOrDefault(c => Known.Key(c) == Known.Key(m.Groups["called"].Value)) is { } called ? (called, who) : null;

    /// <summary>The same two when they are what somebody is called, and who.</summary>
    public static (string Called, string Name)? Fits(string called, string name, Known known, Func<string, bool> ordinary)
    {
        List<string> c = Words(called), n = Words(name);
        if (Thing(called)) return null;
        if (c.Count is 0 or > 3 || n.Count is 0 or > 4 || Pointing(called) || Known.Key(called) == Known.Key(name)) return null;
        // One name is never kept as another person's.
        if (known.Names.Any(k => Known.Key(k) == Known.Key(called)) || (c.Count == 1 && Sees.One(called) is not null)) return null;
        var there = known.All.Where(k => Known.Key(k.Name) == Known.Key(name)).ToList();
        if (there.Count == 1) return (called, there[0].Name);
        // "Dr" and "Abu" stand before a name.
        return n.All(w => w.All(char.IsLetter) && (Sees.One(w) is not null || !ordinary(w) || (w != n[^1] && Known.Key(w) is "dr" or "doctor" or "abu" or "um" or "al"))) ? (called, name) : null;
        static List<string> Words(string s) => Word.Matches(s).Select(x => x.Value).ToList();
    }
}
