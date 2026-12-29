using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>A request with one word put right.</summary>
/// <param name="Wrong">What stood there.</param>
/// <param name="Right">What the owner says or types instead.</param>
public sealed record Correction(string Text, string Wrong, string Right)
{
    private static readonly Regex Word = Core.Text.Rx(@"[\p{L}\p{M}\p{N}]+(?:['’]\p{L}+)?");
    private const string So = @"^(?:(?:no|nope|nah|not that|oh|sorry|wait|hey|ok|okay|actually|well|wrong|لا|لأ|مو هذا|عفوا)[\s,.!،-]+)*", End = @"[\s.!?,،؟]*$", Gap = @"(?:\s*[,.;،-]\s*|\s+)",
        Said = @"(?:i\s+(?:really\s+|just\s+)?(?:said|meant|mean|say|was\s+saying|wanted\s+to\s+say)|i['’]?m\s+talking\s+about|i\s+am\s+talking\s+about|(?:أنا\s+|انا\s+)?(?:قلت(?:\s+لك)?|[اأ]قصد|قصدي|[اأ]عني))\s*[,:،]?\s*(?:that\s+)?", Not = @"(?:not|مو|مش|موب)\s+";
    private static Regex Rx(string p) => Core.Text.Rx("(?i)" + p);
    private static readonly Regex[] Shapes =
    {
        // "Marc with a C", "I said Sarah with an H". What is right is not in the words.
        Rx(So + $@"(?:{Said}|it['’]?s\s+|that['’]?s\s+)?(?<right>\S+(?:\s\S+)?)\s+with\s+an?\s+(?<letter>[a-z]|bee|cee|see|sea|dee|gee|jay|kay|tea|tee|you|why|zee|zed)(?:\s+(?:at the (?:end|start|beginning)|in it|please))?{End}"),
        // "Not Meez, Maiz", "I said not Meez but Maiz".
        Rx(So + $@"(?:{Said})?{Not}(?<wrong>.+?)(?:\s*[,.;،]\s*(?:but\s+)?|\s+(?:but|بل)\s+)(?:{Said}|it['’]?s\s+)?(?<right>.+?){End}"),
        // "I said Maiz, not Meez", "it's Maiz, not Meez".
        Rx(So + $@"(?:{Said}|it['’]?s\s+|that['’]?s\s+)?(?<right>[^,.;،]+?){Gap}{Not}(?<wrong>[^,.;،]+?){End}"),
        // "No, I said Maiz", "I mean Maiz".
        Rx(So + $@"{Said}(?<right>.+?){End}"),
        // "Maiz, I mean".
        Rx(So + $@"(?<right>[^,.;،]+?){Gap}(?:i\s+(?:mean|meant|said)|[اأ]قصد|قصدي){End}"),
        // "No, Maiz".
        Rx($@"^(?:(?:oh|sorry|wait|hey)[\s,.!-]+)*(?:no|nope|wrong|لا|لأ)[\s,.!،-]+(?:it['’]?s\s+)?(?<right>\S+(?:\s\S+)?){End}"),
    };
    /// <summary>Words that begin an answer or point at something. "No, the other one" is for the AI.</summary>
    private static readonly HashSet<string> Points = new("it this that these those them him her he she they we you i me my your his their one ones other another thing the thanks thank please stop wait now then here there not never don do just yes yeah what who why how when where which هذا هذي هذه ذاك الثاني الثانيه".Split(' '));

    /// <summary>Speech took the one for the other, so it can happen again. "Fifteen" for "fifty" and "the calendar" for "the invoice" are nothing to keep.</summary>
    /// <param name="heard">What was heard at first.</param>
    /// <param name="ordinary">A real word. Next to a name it may be a verb, "invite Maiz", so with one of them nothing is learnt.</param>
    public bool Teaches(string heard, Func<string, bool> ordinary) => !Recall.Secret(Text) && !heard.Any(char.IsDigit) && !Right.Any(char.IsDigit) && !Misheard.Guarded(Right) && Sees.Likeness(heard, Right) >= 0.5
        && Word.Matches(Right).Select(m => m.Value).ToList() is { Count: > 0 and <= 4 } words && words.TrueForAll(w => !Holds(w) && !Joined(w) && !Owns(w) && (!ordinary(w) || Sees.One(w) is not null));

    /// <summary>The words that hold a request together. Speech rarely gets them wrong, and nobody corrects them alone: "Dalia" is never for "tell".</summary>
    private static readonly HashSet<string> Frame = new("tell ask send call ring text message email write reply answer say open close find show play search look go click type read make add put set get give take start stop scroll turn move copy delete remove remind switch bring launch please and or but the a an to for with from in on of at by about is are was be has have will can now hello hi good افتح سكر شغل ارسل قول قل اكتب رد دور ابحث على في من الى عن مع و".Split(' '));

    private static bool Holds(string word) => Frame.Contains(Key(word)) || Points.Contains(Key(word));

    /// <summary>"لمايز" is "to Maiz" in one word, "وعمر" is "and Omar". A name that begins so is only known when it is a common one.</summary>
    private static bool Joined(string word) => word.Length > 3 && word[0] is 'ل' or 'و' or 'ب' or 'ف' && Sees.One(word) is null;

    private static bool Owns(string word) => word.EndsWith("'s", StringComparison.Ordinal) || word.EndsWith("’s", StringComparison.Ordinal);

    private static string Key(string s) => Known.Key(s);
    private static bool Same(string a, string b) => Key(a) == Key(b);

    /// <summary>The words may put a request right. What they name counts as it was said.</summary>
    public static bool Shaped(string said) => said.Length <= 160 && Shapes.Any(s => s.IsMatch(said.Trim()));

    /// <summary>
    /// The request before with the word that <paramref name="said"/> puts right, or null when it is no correction or nobody can be sure which word is meant:
    /// two that sound alike are never chosen between. Then the AI reads it as it always did.
    /// </summary>
    /// <param name="before">The request as it was done.</param>
    /// <param name="names">Names that may be meant by "with a C".</param>
    public static Correction? Of(string said, string before, IEnumerable<string> names)
    {
        said = said.Trim();
        if (said.Length > 160 || Shapes.Select(s => s.Match(said)).FirstOrDefault(m => m.Success) is not { } m) return null;
        var right = m.Groups["right"].Value.Trim(' ', '"', '“', '”', '\'', ',', '.', '،');
        var words = Word.Matches(right).Select(w => w.Value).ToList();
        if (words.Count is 0 or > 8 || Nots.IsMatch(right)) return null;
        var there = Word.Matches(before).ToList();
        if (m.Groups["letter"] is { Success: true } letter)
            return words.Count <= 2 && Best(there, before, right, 0.7) is var (at, n) && Spelled(Cut(before, there, at, n), right, letter.Value.ToLowerInvariant() switch
            {
                "see" or "sea" or "cee" => 'c', "you" => 'u', "why" => 'y', "zee" or "zed" => 'z', "kay" => 'k', "jay" => 'j', "gee" => 'g', var other => other[0],
            }, names) is { } spelled ? Put(before, there, at, n, spelled) : null;
        if (m.Groups["wrong"] is { Success: true } g)
        {
            var wrong = Word.Matches(g.Value).Select(w => w.Value).ToList();
            if (wrong.Count is 0 or > 6 || Points.Contains(Key(wrong[0])) || words.All(w => Points.Contains(Key(w)))) return null;
            // The word may have been heard in another way this time: "maze" for "Meez".
            var not = string.Join(' ', wrong);
            var near = Best(there, before, not, 0.74) is var (i, many) && HeardFor(Cut(before, there, i, many), not, right) ? (i, many) : ((int, int)?)null;
            return (Find(there, wrong) ?? near) is var (at, n) ? Instead(before, there, at, n, right) : null;
        }
        if (Points.Contains(Key(words[0])) || Points.Contains(Key(words[^1]))) return null;
        // "I said open Notion" after "open Notepad": what both have shows where the wrong word stands.
        int from = 0, to = there.Count, first = 0, last = words.Count;
        var lead = Enumerable.Range(1, words.Count - 1).Reverse().Select(k => (K: k, At: Find(there, words.Take(k).ToList()))).FirstOrDefault(x => x.At is not null);
        if (lead.At is var (start, _)) (first, from) = (lead.K, start + lead.K);
        var tail = Enumerable.Range(1, Math.Max(0, words.Count - first - 1)).Reverse().Select(k => (K: k, At: Find(there, words.TakeLast(k).ToList(), from))).FirstOrDefault(x => x.At is not null);
        if (tail.At is var (stop, _)) (last, to) = (words.Count - tail.K, stop);
        var core = Cut(right, Word.Matches(right).ToList(), first, last - first);
        (int, int)? spot = null;
        if (first > 0 && last < words.Count) spot = to - from is > 0 and <= 4 ? (from, to - from) : null;
        else if (first > 0)
        {
            // The word right after what both have, as long as it sounds most alike.
            var most = Math.Min(there.Count - from, last - first + 1);
            spot = most < 1 ? null : Enumerable.Range(1, most).Select(k => (K: k, Alike: Sees.Likeness(Cut(before, there, from, k), core))).MaxBy(x => x.Alike) is var best && (best.Alike >= 0.4 || there.Count - from == last - first) ? (from, best.K) : null;
        }
        else if (last < words.Count)
        {
            var most = Math.Min(to, last + 1);
            spot = most < 1 ? null : Enumerable.Range(1, most).Select(k => (K: k, Alike: Sees.Likeness(Cut(before, there, to - k, k), core))).MaxBy(x => x.Alike) is { Alike: >= 0.5 } best ? (to - best.K, best.K) : null;
        }
        // One amount for another needs no likeness, when there is only one.
        else if (words is [var number] && number.All(char.IsDigit)) spot = Enumerable.Range(0, there.Count).Where(i => there[i].Value.All(char.IsDigit)).ToList() is [var one] ? (one, 1) : null;
        else spot = Best(there, before, right, 0.68);
        return spot is var (p, c) ? Put(before, there, p, c, core) : null;
    }

    /// <summary>What the owner changed by hand, when it is one word or name that sounds like the one before. Else null: another request.</summary>
    public static Correction? Between(string before, string after)
    {
        List<Match> a = Word.Matches(before).ToList(), b = Word.Matches(after).ToList();
        int front = 0, back = 0;
        while (front < Math.Min(a.Count, b.Count) && Same(a[front].Value, b[front].Value)) front++;
        while (back < Math.Min(a.Count, b.Count) - front && Same(a[^(back + 1)].Value, b[^(back + 1)].Value)) back++;
        int was = a.Count - front - back, now = b.Count - front - back;
        if (was is 0 or > 4 || now is 0 or > 4) return null;
        var (wrong, right) = (Cut(before, a, front, was), Cut(after, b, front, now));
        return Sees.Likeness(wrong, right) >= 0.55 ? new(after, wrong, right) : null;
    }

    /// <summary>
    /// The request has these words for the ones that the owner takes back: with other spaces ("7pm", "7 pm"), or nearly the same sound. "Near" sounds
    /// like "Omar", "nice" like "Meez" and "redo" like "red", so it takes the first letter, too, and a name or something right that sounds alike.
    /// </summary>
    private static bool HeardFor(string there, string wrong, string right)
    {
        string a = Key(there).Replace(" ", "", StringComparison.Ordinal), b = Key(wrong).Replace(" ", "", StringComparison.Ordinal);
        return a == b || Sees.Likeness(there, wrong) >= 0.94 && a.FirstOrDefault() == b.FirstOrDefault() && (Sees.One(wrong) is not null || Sees.Likeness(there, right) >= 0.5);
    }

    /// <summary>
    /// "Open Maiz, not Meez" says again what stands around the word, and that is no part of what is right. Null when more is left than another word for
    /// the wrong one: "Omar comes on Monday, not Sunday" is a sentence of its own.
    /// </summary>
    private static Correction? Instead(string before, List<Match> there, int at, int count, string right)
    {
        var words = Word.Matches(right).ToList();
        bool Alike(int word, int place, int many) => Enumerable.Range(0, many).All(i => Same(words[word + i].Value, there[place + i].Value));
        words.RemoveRange(0, Enumerable.Range(1, Math.Min(at, words.Count - 1)).LastOrDefault(k => Alike(0, at - k, k)));
        var after = Enumerable.Range(1, Math.Min(there.Count - at - count, words.Count - 1)).LastOrDefault(k => Alike(words.Count - k, at + count, k));
        words.RemoveRange(words.Count - after, after);
        // Never the 6 of "6:15" and "6:50": a time stays whole.
        while (count > 1 && words.Count > 1 && !char.IsDigit(words[0].Value[0]) && Alike(0, at, 1)) { words.RemoveAt(0); at++; count--; }
        while (count > 1 && words.Count > 1 && !char.IsDigit(words[^1].Value[0]) && Alike(words.Count - 1, at + count - 1, 1)) { words.RemoveAt(words.Count - 1); count--; }
        string core = Cut(right, words, 0, words.Count), wrong = Cut(before, there, at, count);
        if (words.Exists(w => Holds(w.Value) && !there.Skip(at).Take(count).Any(t => Same(t.Value, w.Value)))) return null;
        // It is there already: "Omar, not Khalid" after "tell Khalid that Omar won" may mean the other way round.
        if (Enumerable.Range(0, Math.Max(0, there.Count - words.Count + 1)).Any(i => (i + words.Count <= at || i >= at + count) && Alike(0, i, words.Count))) return null;
        // "9, not 8" after "8:30".
        int from = there[at].Index, to = from + wrong.Length;
        if (Part(before, from - 1, from - 2) || Part(before, to, to + 1)) return null;
        // More or fewer words are the same one only when all of them sound like it: "Table Center" for "tablecenter", never "invite Maiz" for "Meez" or "6" for "7 pm".
        if (Pieces.Count(core) != Pieces.Count(wrong))
        {
            var whole = Sees.Likeness(core, wrong);
            var (more, less) = words.Count > count ? (core, wrong) : (wrong, core);
            var each = Word.Matches(more).ToList();
            if (whole < 0.6 || Enumerable.Range(1, Math.Max(0, each.Count - 1)).Any(k => Sees.Likeness(Cut(more, each, 0, k), less) >= whole || Sees.Likeness(Cut(more, each, k, each.Count - k), less) >= whole)) return null;
        }
        return Put(before, there, at, count, core);
    }

    /// <summary>The mark in the middle of "8:30" or "2.5".</summary>
    private static bool Part(string text, int mark, int digit) => mark >= 0 && digit >= 0 && mark < text.Length && digit < text.Length && text[mark] is ':' or '.' && char.IsDigit(text[digit]);

    private static readonly Regex Pieces = Core.Text.Rx(@"\p{N}+|[\p{L}\p{M}]+(?:['’]\p{L}+)?"), Nots = Core.Text.Rx($@"(?i)(?<!\p{{L}}){Not}");

    private static string Cut(string text, List<Match> words, int at, int count) => count == 0 ? "" : text[words[at].Index..(words[at + count - 1].Index + words[at + count - 1].Length)];

    private static Correction? Put(string before, List<Match> there, int at, int count, string right)
    {
        var wrong = Cut(before, there, at, count);
        // Heard the same again, so nothing would change. "قول لعمر" without its "to" would be broken, and "from Maiz" with "Maiz's", too.
        return wrong == right || Owns(wrong) != Owns(right) || Joined(Core.Text.Split(wrong, ' ')[0]) != Joined(Core.Text.Split(right, ' ')[0]) ? null : new(before[..there[at].Index] + right + before[(there[at].Index + wrong.Length)..], wrong, right);
    }

    /// <summary>Where these words stand. Null: nowhere, or more than once.</summary>
    private static (int At, int Count)? Find(List<Match> there, IReadOnlyList<string> words, int from = 0) =>
        Enumerable.Range(from, Math.Max(0, there.Count - words.Count + 1 - from)).Where(i => words.Select((w, k) => Same(there[i + k].Value, w)).All(same => same)).Take(2).ToList() is [var one] ? (one, words.Count) : null;

    /// <summary>The words of the request that sound most like these. Null when none do, or another place does nearly as well.</summary>
    private static (int At, int Count)? Best(List<Match> there, string before, string right, double least)
    {
        // "Works space" for "workspace" is less common than one word for another, and "Umar is" is no Maiz.
        var size = Word.Matches(right).Count;
        var all = (from at in Enumerable.Range(0, there.Count) from n in Enumerable.Range(Math.Max(1, size - 1), 3) where at + n <= there.Count
                   let words = Cut(before, there, at, n) where !Holds(there[at].Value) && !Holds(there[at + n - 1].Value)
                   select (At: at, Count: n, Alike: Sees.Likeness(words, right) - 0.2 * Math.Abs(n - size))).OrderByDescending(x => x.Alike).ThenBy(x => x.Count).ToList();
        if (all.Count == 0 || all[0].Alike < least) return null;
        var best = all[0];
        return all.Exists(x => (x.At + x.Count <= best.At || x.At >= best.At + best.Count) && x.Alike > best.Alike - 0.15) ? null : (best.At, best.Count);
    }

    private static readonly string[] Swaps = { "ck", "sz", "sc", "iy", "ie", "ey", "gj", "kq", "cq", "vf", "vw", "ou", "ao", "ae", "td", "pb" };

    /// <summary>The name with that letter: the one that the owner has, what they said, or the word with the letter that sounds the same. Null when two would do.</summary>
    private static string? Spelled(string was, string said, char letter, IEnumerable<string> names)
    {
        bool With(string w) => w.Contains(letter, StringComparison.OrdinalIgnoreCase);
        var fit = names.Where(n => With(n) && !Same(n, was) && Sees.Likeness(n, was) >= 0.8).DistinctBy(Key).Take(2).ToList();
        if (fit.Count > 0) return fit is [var one] ? one : null;
        if (With(said) && !Same(said, was)) return said;
        if (With(was)) return null;
        var swapped = Enumerable.Range(0, was.Length).Where(i => Swaps.Any(s => s.Contains(char.ToLowerInvariant(was[i])) && s.Contains(letter)))
            .Select(i => was[..i] + (char.IsUpper(was[i]) ? char.ToUpperInvariant(letter) : letter) + was[(i + 1)..]).ToList();
        return swapped.Count > 0 ? swapped is [var only] ? only : null : letter == 'h' ? was + "h" : null;
    }
}
