using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// How a text sounds in British English, for a voice that takes sounds and not letters: from a word list, and by rules for the names that are not in it.
/// </summary>
/// <param name="words">Words in small letters, and their sounds.</param>
public sealed class Pronounce(IReadOnlyDictionary<string, string> words)
{
    // shortcut: numbers from here on are read digit by digit, like a phone number; say them in full if an amount that big is ever told.
    private const long MostNumber = 1_000_000;
    /// <summary>A comma ends a piece that has so many signs, about five seconds of speech. The voice makes a piece as a whole, and a long one would keep the owner waiting.</summary>
    private const int Breath = 100;

    /// <summary>Reads a list with a word and its sounds on each line: "chat ʧ ˈ a t".</summary>
    public static Pronounce Load(string file)
    {
        var all = new Dictionary<string, string>(200_000);
        foreach (var line in File.ReadLines(file))
            if (line.IndexOf(' ') is > 0 and var at) all.TryAdd(line[..at], line[(at + 1)..].Replace(" ", ""));
        return new(all);
    }

    /// <summary>Words that the list does not have, or has as a letter or with the stress they have only when they stand alone.</summary>
    private static readonly Dictionary<string, string> Own = new()
    {
        ["a"] = "ɐ", ["to"] = "tə", ["and"] = "ənd", ["of"] = "əv", ["an"] = "ən", ["that's"] = "ðˈats", ["vs"] = "vˈɜːsəs",
        ["whatsapp"] = "wˈɒtsap", ["gmail"] = "dʒˈiːmeɪl", ["spotify"] = "spˈɒtɪfaɪ", ["io"] = "ˌaɪ ˈəʊ", ["ui"] = "jˌuː ˈaɪ", ["kwd"] = "dˈiːnɑːz",
        ["omar"] = "ˈəʊmɑː", ["khalid"] = "kˈɑːlɪd", ["khaled"] = "kˈɑːlɪd", ["ctrl"] = "kəntɹˈəʊl", ["taiba"] = "tˈaɪbə", ["maiz"] = "mˈeɪz",
    };

    private static readonly Regex Parts = Text.Rx(@"(?<time>\d{1,2}:\d\d)(?!\d)|(?<order>\d{1,6})(?:st|nd|rd|th)\b|(?<number>\d{1,3}(?:,\d{3})+(?!\d)|\d+)(?:\.(?<rest>\d+))?|(?<word>\p{L}[\p{L}\p{M}]*(?:['’]\p{L}+)*)|(?<dot>(?<=\w)\.(?=\p{L}))|(?<mark>[.,!?;:…—–()·&%+@=/]|\n)");
    /// <summary>In "WhatsApp" and "Onyx" each part is a word.</summary>
    private static readonly Regex Hump = new(@"(?<=\p{Ll})(?=\p{Lu})", RegexOptions.CultureInvariant);
    /// <summary>Capitals that are read as letters, though the list may know such a word: AI, PC. In "TO" and "OK" they are only loud.</summary>
    private static readonly Regex Loud = new("^(?:OK|NO|SO|IT|IS|ON|IN|TO|GO|UP|AT|BY|IF|WE|ME|MY|HE|OR|OF|AS|DO|HI|US|THE|AND|ALL|NOT|YES|YOU|FOR|BUT|NOW|NEW|SHE|HER|HIS|ARE|WAS|CAN|DR|MR|MS|MRS)$", RegexOptions.CultureInvariant);
    private static readonly string[] Small = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' '),
        Tens = "zero ten twenty thirty forty fifty sixty seventy eighty ninety".Split(' ');
    private static readonly Dictionary<string, string> Orders = new() { ["one"] = "first", ["two"] = "second", ["three"] = "third", ["five"] = "fifth", ["eight"] = "eighth", ["nine"] = "ninth", ["twelve"] = "twelfth" };

    /// <summary>The sounds of the text, sentence by sentence. Pictures and other signs are left out.</summary>
    public List<string> Sentences(string text)
    {
        var (all, now) = (new List<string>(), new StringBuilder());
        // Marks stick to the word before them, and none begins a sentence.
        void Mark(char mark) { if (now.Length > 0 && !",.!?;:".Contains(now[^1])) now.Append(mark); else if (now.Length > 0 && mark is '.' or '!' or '?') now[^1] = mark; }
        void Say(string word) { if (Sound(word) is { Length: > 0 } sounds) { if (now.Length > 0) now.Append(' '); now.Append(sounds); } }
        void Pause(char mark) { Mark(mark); if (now.Length >= Breath) { all.Add(now.ToString()); now.Clear(); } }
        void End(char mark) { Mark(mark); if (now.Length > 0) all.Add(now.ToString()); now.Clear(); }
        foreach (Match m in Parts.Matches(text.Normalize(NormalizationForm.FormC)))
        {
            string? Got(string name) => m.Groups[name] is { Success: true } g ? g.Value : null;
            if (Got("time") is { } time)
            {
                var (hour, minute) = (int.Parse(time[..^3], CultureInfo.InvariantCulture), int.Parse(time[^2..], CultureInfo.InvariantCulture));
                foreach (var w in Number(hour)) Say(w);
                if (minute is > 0 and < 10) Say("oh");
                if (minute > 0) foreach (var w in Number(minute)) Say(w);
            }
            else if (Got("order") is { } order)
            {
                var spoken = Number(long.Parse(order, CultureInfo.InvariantCulture)).ToList();
                var last = spoken[^1];
                spoken[^1] = Orders.GetValueOrDefault(last) ?? (last.EndsWith('y') ? last[..^1] + "ieth" : last + "th");
                foreach (var w in spoken) Say(w);
            }
            else if (Got("number") is { } digits)
            {
                var plain = digits.Replace(",", "");
                // "0096599887766" and "007" are no amounts.
                if (plain.Length > 7 || (plain.Length > 1 && plain[0] == '0') || long.Parse(plain, CultureInfo.InvariantCulture) >= MostNumber) Spell(plain);
                else foreach (var w in Number(long.Parse(plain, CultureInfo.InvariantCulture))) Say(w);
                if (Got("rest") is { } rest) { Say("point"); Spell(rest); }
            }
            else if (Got("word") is { } word) Say(word);
            else if (Got("dot") is not null) Say("dot");
            else switch (m.Value[0])
            {
                case '\n' or '…': End('.'); break;
                case ('.' or '!' or '?') and var mark: End(mark); break;
                case '%': Say("percent"); break;
                case '&': Say("and"); break;
                case '+': Say("plus"); break;
                case '@': Say("at"); break;
                case '=': Say("equals"); break;
                case (';' or ':') and var pause: Pause(pause); break;
                default: Pause(','); break;
            }
        }
        End('.');
        return all;

        void Spell(string number) { foreach (var d in number) Say(Small[d - '0']); }
    }

    private static IEnumerable<string> Number(long n)
    {
        if (n >= 1000) { foreach (var w in Number(n / 1000)) yield return w; yield return "thousand"; if (n % 1000 == 0) yield break; if (n % 1000 < 100) yield return "and"; n %= 1000; }
        if (n >= 100) { yield return Small[n / 100]; yield return "hundred"; if (n % 100 == 0) yield break; yield return "and"; n %= 100; }
        if (n < 20) { yield return Small[n]; yield break; }
        yield return Tens[n / 10];
        if (n % 10 > 0) yield return Small[n % 10];
    }

    private string Sound(string word)
    {
        var small = word.Replace('’', '\'').ToLowerInvariant();
        var capitals = word.Length is 2 or 3 && word.All(char.IsUpper);
        if (Own.TryGetValue(small, out var own)) return own;
        if (capitals && !Loud.IsMatch(word)) return Letters(small);
        if (words.TryGetValue(small, out var known)) return Old(known);
        if (small.EndsWith("'s", StringComparison.Ordinal)) return Sound(word[..^2]) is { Length: > 0 } of ? of + Ending(of) : "";
        if (Bent(small) is { } bent) return bent;
        if (Hump.Split(word) is { Length: > 1 } parts) return string.Join(' ', parts.Select(Sound));
        return small.Any(c => "aeiouy".Contains(c)) ? Guess(small) : Letters(small);
    }

    /// <summary>"Opened", "retyping", "chats": the list has the word without its ending.</summary>
    private string? Bent(string word)
    {
        string? Of(string ending, params string[] adds) => !word.EndsWith(ending, StringComparison.Ordinal) || word.Length < ending.Length + 3 ? null
            : adds.Select(add => words.GetValueOrDefault(word[..^ending.Length] + add)).FirstOrDefault(s => s is not null) is { } known ? Old(known) : null;
        // "Stopped" doubles the letter of "stop".
        string? Twice(string ending) => word.Length > ending.Length + 3 && word[^(ending.Length + 1)] == word[^(ending.Length + 2)] && words.TryGetValue(word[..^(ending.Length + 1)], out var known) ? Old(known) : null;
        if ((Of("ed", "", "e") ?? Twice("ed")) is { } past) return past + (past[^1] switch { 't' or 'd' => "ɪd", 's' or 'ʃ' or 'p' or 'k' or 'f' or 'θ' => "t", _ => "d" });
        if ((Of("ing", "", "e") ?? Twice("ing")) is { } now) return now + "ɪŋ";
        if (Of("ies", "y") is { } tries) return tries + "z";
        return (Of("s", "") ?? Of("es", "")) is { } many ? many + Ending(many) : null;
    }

    private static string Ending(string of) => of[^1] switch { 's' or 'z' or 'ʃ' or 'ʒ' => "ɪz", 'p' or 't' or 'k' or 'f' or 'θ' => "s", _ => "z" };

    /// <summary>Letter by letter. "A" is a word in the list only by its letter.</summary>
    private string Letters(string word) => string.Join(' ', word.Where(char.IsLetter).Select(c => words.TryGetValue(c.ToString(), out var name) ? Old(name.Length == 1 ? "ˈ" + name : name) : "").Where(s => s.Length > 0));

    /// <summary>The list writes a sound that glides, such as the one in "day", as one capital. The voice learned them as two signs.</summary>
    private static string Old(string sounds)
    {
        var all = new StringBuilder(sounds.Length + 4);
        foreach (var c in sounds)
            all.Append(c switch { 'A' => "eɪ", 'I' => "aɪ", 'O' => "oʊ", 'Q' => "əʊ", 'W' => "aʊ", 'Y' => "ɔɪ", 'ᵊ' => "ə", 'ʤ' => "dʒ", 'ʧ' => "tʃ", _ => c.ToString() });
        return all.ToString();
    }

    /// <summary>Longest first.</summary>
    private static readonly (string Letters, string Sound)[] Rules =
        ("tch tʃ|sch ʃ|sh ʃ|ch tʃ|th θ|ph f|kh k|gh ɡ|dh d|ck k|qu kw|wh w|ng ŋ|aa ɑː|ai eɪ|ay eɪ|ei eɪ|ey i|ee iː|ea iː|ie iː|oo uː|ou uː|ow aʊ|au ɔː|aw ɔː|oa əʊ|oe əʊ|ar ɑː|er ɜː|ir ɜː|ur ɜː|or ɔː"
        + "|a a|b b|c k|d d|e ɛ|f f|g ɡ|h h|i ɪ|j dʒ|k k|l l|m m|n n|o ɒ|p p|q k|r ɹ|s s|t t|u ʊ|v v|w w|x ks|y i|z z").Split('|').Select(r => r.Split(' ')).Select(r => (r[0], r[1])).ToArray();

    /// <summary>A name that no list has, as an English reader would try it.</summary>
    private static string Guess(string word)
    {
        // "José" is read as "Jose".
        word = string.Concat(word.Normalize(NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        var (all, stressed) = (new StringBuilder(), false);
        bool Vowel(int at) => at < word.Length && "aeiou".Contains(word[at]);
        for (int i = 0; i < word.Length;)
        {
            if (i > 0 && word[i] == word[i - 1] && !Vowel(i)) { i++; continue; }
            // In "Omari" the r belongs to the next syllable.
            var (letters, sound) = Rules.FirstOrDefault(r => string.CompareOrdinal(word, i, r.Letters, 0, r.Letters.Length) == 0 && !(r.Letters.Length == 2 && r.Letters[1] == 'r' && Vowel(i + 2)));
            if (letters is null) { i++; continue; }
            var last = i + letters.Length == word.Length;
            if (letters == "c" && i + 1 < word.Length && "eiy".Contains(word[i + 1])) sound = "s";
            if (letters == "y" && i == 0) sound = "j";
            if (last && i > 0) sound = letters switch { "a" => "ə", "i" => "i", "o" => "əʊ", "u" => "uː", "e" when stressed => "", "er" or "ar" when stressed => "ə", _ => sound };
            if (!stressed && sound.Length > 0 && (Vowel(i) || (letters == "y" && i > 0))) { all.Append('ˈ'); stressed = true; }
            all.Append(sound);
            i += letters.Length;
        }
        return all.ToString();
    }
}
