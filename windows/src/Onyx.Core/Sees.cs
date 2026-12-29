using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>What goes with the owner's words besides the controls: the clock, when the window's text is worth sending, and names that were misheard.</summary>
public static class Sees
{
    /// <summary>In English and the common calendar, whatever Windows is set to.</summary>
    public static string Now(DateTime at) => at.ToString("dddd d MMMM yyyy HH:mm", CultureInfo.InvariantCulture);

    // ---- requests that need the window's text ----

    private static readonly Regex Asks = Text.Rx(
        @"^(?:(?:um|uh|hey|ok|okay|so|and|well|please|just|can you|could you|would you|will you|tell me|do you know|i want to know) )*" +
        @"(?:what|who|whose|when|where|which|why|how|is|are|was|were|does|did|has)\b" +
        @"|\b(?:read|summary|summari[sz]e|sum (?:\w+ ){0,3}up|translate|explain)\b" +
        @"|^و?(?:شو|شنو|وش|ايش|ايه|ماذا|كم|بكم|مين|منو|من|متي|وين|اين|ليش|لماذا|هل|كيف|شلون|ما (?:هو|هي|هذا|هذه|معني))\b" +
        @"|\bو?(?:اقرا|لخص|ملخص|ترجم|اشرح)");
    private static readonly Regex Polite = Text.Rx(@"^(?:(?:um|uh|hey|ok|okay|so|and|well|please) )*(?:can|could|would|will) (?:you|we|i)\b");

    /// <summary>The words ask what something says or is, so the window's text may hold the answer. "Can you open Discord?" does not.</summary>
    public static bool Reads(string words)
    {
        var k = OpenTalk.Key(Text.Fold(words));
        return Asks.IsMatch(k) || (words.TrimEnd().EndsWith('?') || words.TrimEnd().EndsWith('؟')) && !Polite.IsMatch(k);
    }

    // ---- names that were misheard ----

    private static readonly Regex Word = Text.Rx(@"[\p{L}\p{M}]{3,}");
    /// <summary>A name in a label starts with a capital, or comes after an @. Scripts without capitals give every word.</summary>
    private static readonly Regex Name = Text.Rx(@"(?<=@)[\p{L}\p{M}]{3,}|(?<![\p{L}\p{M}])[\p{Lu}\p{Lo}][\p{L}\p{M}]{2,}");

    /// <summary>
    /// Words of the request that sound like one listed name and are spelled differently: "maze" for Maiz. Two names that fit are a
    /// doubt, so nothing is said, and a word that is itself a listed name was heard right. The AI decides, because "a maze" may well
    /// be a maze.
    /// </summary>
    /// <param name="names">The owner's names and words.</param>
    /// <param name="labels">Titles and labels on screen. Only the first names in each count: a chat row goes on with the last message.</param>
    public static List<string> Near(string request, IEnumerable<string> names, IEnumerable<string> labels)
    {
        var said = Word.Matches(Text.Fold(request)).Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var own = names.SelectMany(n => Word.Matches(n)).Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).Select(n => (Name: n, Sound: Sound(n))).Where(n => n.Sound.Length > 4).ToLookup(n => Kind(n.Sound[0]));
        var known = names.SelectMany(n => Word.Matches(n)).Concat(labels.SelectMany(l => Name.Matches(l).Take(3))).Select(m => m.Value).DistinctBy(Text.Fold, StringComparer.OrdinalIgnoreCase)
            .Select(n => (Name: n, Sound: Sound(n))).Where(n => n.Sound.Length > 2).ToLookup(n => Kind(n.Sound[0]));
        var (found, doubts) = (new List<string>(), new List<string>());
        foreach (var word in said)
        {
            if (Sound(word) is not { Length: > 2 } sound || Common.Contains(word)) continue;
            var alike = known[Kind(sound[0])].Where(n => Close(sound, n.Sound)).ToList();
            // Beside one that fits, Torvenka counts for "torvenkuh" as Torvenko does. Only two common names are surely two people.
            var close = alike.All(n => Apart(word, n.Name)) ? new() : alike.Where(n => One(word) is null || One(n.Name) is null || !Apart(word, n.Name)).Take(4).ToList();
            // Not one of two: the AI looks which of them is there, or asks.
            if (close.Count is 2 or 3 && !close.Exists(c => said.Contains(Text.Fold(c.Name), StringComparer.OrdinalIgnoreCase))) doubts.Add($"Heard \"{word}\"; may be " + string.Join(" or ", close.Select(c => $"\"{c.Name}\"")));
            // A name that was heard right fits itself, so a similar one beside it makes two. Nor does another word stand for it.
            if (close.Count == 1 && !said.Contains(Text.Fold(close[0].Name), StringComparer.OrdinalIgnoreCase)) found.Add($"Heard \"{word}\"; close to the name \"{close[0].Name}\"");
        }
        // One name in two words: "tor venco", "burnt peanut".
        var all = Word.Matches(Text.Fold(request)).ToList();
        foreach (var two in all.Zip(all.Skip(1)).Where(p => p.Second.Index == p.First.Index + p.First.Length + 1).Select(p => p.First.Value + " " + p.Second.Value).Distinct(StringComparer.OrdinalIgnoreCase))
            if (two.Replace(" ", "") is var word && Sound(word) is { Length: > 4 } sound && own[Kind(sound[0])].Where(n => Close(sound, n.Sound)).Take(2).ToList() is [var one] && !Apart(word, one.Name) && !said.Contains(Text.Fold(one.Name), StringComparer.OrdinalIgnoreCase))
                found.Add($"Heard \"{two}\"; close to the name \"{one.Name}\"");
        return found.Concat(doubts).ToList();
    }

    /// <summary>Everyday words that sound like a common name, such as Ben, John or Moussa.</summary>
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase) { "battery", "been", "better", "join", "miss", "mouse", "same", "seen", "send", "sent", "some", "start", "علي" };

    private const string Arabic = "ابتثجحخدذرزسشصضطظعغفقكلمنهويءئؤ", Latin = "abttjhkddrss$sdtdagfkklmnhuiaiu";

    /// <summary>A word as it sounds, roughly, with one letter for each sound: Maiz is "mais", maze is "mas", Khaled is "kaled".</summary>
    internal static string Sound(string word)
    {
        var s = new StringBuilder();
        foreach (var c in Text.Fold(word).ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) s.Append(Arabic.IndexOf(c) is var i and >= 0 ? Latin[i] : c);
        s.Replace("ee", "i").Replace("oo", "u").Replace("x", "ks").Replace("ksh", "ks").Replace("shr", "sr").Replace("jh", "j").Replace("bh", "b").Replace("ge", "je").Replace("gi", "ji").Replace("ph", "f").Replace("kh", "k").Replace("gh", "g").Replace("th", "t").Replace("dh", "d").Replace("sh", "$").Replace("ch", "$").Replace("ck", "k");
        var sounds = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            var next = i + 1 < s.Length ? s[i + 1] : ' ';
            var c = s[i] switch { 'c' => next is 'e' or 'i' or 'y' ? 's' : 'k', 'q' => 'k', 'z' => 's', 'y' => 'i', var other => other };
            // Silent: the last e of "maze", and an h that no vowel follows.
            if ((c == 'e' && next == ' ' && i > 0 && !Vowel(s[i - 1])) || (c == 'h' && !Vowel(next))) continue;
            if (sounds.Length == 0 || sounds[^1] != c) sounds.Append(c);
        }
        return sounds.ToString();
    }

    private static bool Vowel(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u' or 'y';

    /// <summary>Sounds that are easily taken for each other.</summary>
    private static char Kind(char c) => Vowel(c) ? 'a' : c switch { 'p' => 'b', 't' => 'd', 'g' => 'k', 'v' => 'f', 'n' => 'm', _ => c };

    /// <summary>One word may be the other as speech wrote it: "Sarah" and "سارة" for Sara.</summary>
    internal static bool Alike(string said, string name) => string.Equals(said, name, StringComparison.OrdinalIgnoreCase)
        || (One(said) is { } one && One(name) is { } other ? one.Intersect(other).Any() : !Apart(said, name) && (Across(said, name) || Across(name, said) || (Sound(Plain(said, name)) is { Length: > 2 } a && Sound(Plain(name, said)) is { Length: > 2 } b && Close(a, b))));

    /// <summary>Two names that nobody takes for one: both are common and not the same, or they differ in more than vowels, and neither is short for the other.</summary>
    internal static bool Far(string a, string b)
    {
        if (One(a) is { } one && One(b) is { } other) return !one.Intersect(other).Any();
        static string Bare(string word) => string.Concat(Sound(word).Where(c => !Vowel(c)).Select(Kind));
        return !Alike(a, b) && Bare(a) is var x && Bare(b) is var y && !x.StartsWith(y, StringComparison.Ordinal) && !y.StartsWith(x, StringComparison.Ordinal);
    }

    /// <summary>Arabic has no letters for v and p, so "ديفيد" is David.</summary>
    private static string Plain(string word, string other) => word[0] < '\u0600' && other[0] > '\u0600' ? word.ToLowerInvariant().Replace('v', 'f').Replace('p', 'b') : word;

    /// <summary>
    /// Common names that sound nearly the same and are different people, or whose sound is written in very different ways. Each has all its
    /// spellings between two bars, and a full name stands with every short form of its own: Bill and Will are William, and Bill is not Will. Names that are not here go by their sound alone.
    /// </summary>
    private const string Names = "omar omer umar عمر|amr amro عمرو|amer aamer عامر|amir ameer امير|amira ameera اميره|omair umair عمير|ammar عمار|imran emran عمران|omran"
        + "|mohammed mohammad mohamed mohamad muhammad muhammed muhamad محمد mohd mhmd moh md|mahmoud mahmood mahmud محمود|ahmed ahmad احمد|hamad حمد|hamed حامد|hamid hameed حميد|hamoud hamood humoud حمود|hamda حمده|hamdan حمدان|humaidan"
        + "|saad سعد|saeed said saied سعيد|sayed sayyed sayyid سيد|suad souad سعاد|saud سعود|saadoun سعدون|zaid زيد|zayed زايد|ziad ziyad زياد|zeyad"
        + "|salem سالم|salim saleem سليم|salma سلمي|salman سلمان|salam سلام|sulaiman suleiman سليمان|salama سلامه|saleh salih صالح|salha|samer سامر|samir sameer سمير|samar سمر|samira sameera سميره|sami سامي|samia ساميه|sam sammy|samah سماح|samuel sam sammy"
        + "|hassan hasan حسن|hussein hussain husain hossein حسين|hossam husam hussam حسام|hesham hisham هشام|hashem hashim هاشم|haitham هيثم|hessa hissa حصه"
        + "|dana danah دانه دانا|dina deena دينا|diana ديانا|donna|dania daniya دانيه|daniel دانيال dan danny|danielle|deema dima ديمه|dalal دلال|talal طلال|talia تاليا|dalia داليا"
        + "|lina leena لينا|lena|lana لانا|luna لونا|leen لين|layla laila leila leyla ليلي|lama لمي|lamia lamya لميا لمياء|lulu لولو|loulwa lulwa lolwa لولوه|lily|latifa lateefa لطيفه|lubna loubna لبني|louay loay لؤي|lara لارا|laura|lori"
        + "|hana hanaa هنا هناء|hani هاني|hania هانيه|hind هند|huda hoda هدي|hadi هادي|haya هيا|hiba heba هبه|hadeel هديل|hala هاله|hilal هلال|helen|hannah"
        + "|rana رنا|rania رانيا|rina|reem ريم rim|rima reema ريما|rami رامي|rama راما|rayan rayyan ريان|ryan|rawan روان|rasha رشا|rashid rasheed راشد رشيد|rashad رشاد|raed راد رائد|riyad riyadh رياض|reda rida رضا"
        + "|mona muna مني|munira monira muneera منيره|mina مينا|manal منال|maha مها|mai مي|maya مايا|maryam mariam miriam مريم|marwa مروه|marwan مروان|maria ماريا|marie|mary|mario|mark|marco|martin|martina|maram مرام|mariana|mishal meshal mishaal مشعل|mishari meshari مشاري|mustafa mostafa مصطفي"
        + "|nour noor نور|noura nora nourah نوره|nouf nuf نوف|nada ندي|nadia ناديه|nadine نادين|nader نادر|nasser naser ناصر|nasr نصر|nawaf نواف|nawal نوال|naif nayef نايف|nabil nabeel نبيل|nabila نبيله|nasreen|nisreen نسرين|najla نجلاء|najwa نجوي"
        + "|khaled khalid خالد|khalil khaleel خليل|khalifa khalifah خليفه|kholoud khulood خلود|khaldoun خلدون|khawla خوله"
        + "|fahad fahd fahed فهد|fadi فادي|fadel fadhel fadil فاضل|faisal feisal فيصل|fawaz فواز|fawzi فوزي|fawzia فوزيه|faris fares فارس|firas feras فراس|farah فرح|farhan فرحان|farid fareed فريد|farida فريده|fatima fatma fatimah فاطمه fattoum fatoom فطوم|fatin فاتن"
        + "|yousef yusuf youssef yousif yusef يوسف joseph joe yosef جوزيف|yasser yaser yasir ياسر|yasin yaseen ياسين|yasmin yasmine ياسمين|yara يارا|yahya يحيي"
        + "|ali aly علي|alia aliya عاليه علياء|alaa علاء|ala الاء|adel عادل|adil|adeel عديل|abeer عبير|amal امل|amani اماني|amina ameena امينه|amna amina امنه|iman eman ايمان|aisha aysha عايشه عائشه|asma اسماء|asia|aseel اسيل|anas انس|anwar انور|anna ana|anne ann|ayman ايمن|aya ايه"
        + "|sara sarah ساره|sana sanaa سناء|sahar سحر|saher ساهر|shahad شهد|shahid shahed شاهد|zina zeina زينه|zain zayn زين|zainab zeinab زينب|zahra زهراء|suha سهي|sultan سلطان|sarmad"
        + "|bader badr بدر|budoor budour bdoor بدور|aziza azizah عزيزه|badria badriya badreya بدريه|bashar بشار|bashir basheer بشير|bashayer بشاير|basma بسمه|bassam بسام|basem basim باسم|bassel basil باسل"
        + "|abdullah abdallah abdulla عبدالله abood aboud عبود|abdulrahman abdurrahman abdelrahman عبدالرحمن abood aboud عبود dahoom دحوم|abdulaziz abdelaziz عبدالعزيز aziz azooz azouz عزيز عزوز"
        + "|ibrahim ebrahim ابراهيم|othman osman uthman عثمان|essa isa issa eisa eissa عيسي|dawood daoud daud داود|ishaq isaac اسحاق|thuraya soraya suraya ثريا|sheikha shaikha shaykha شيخه|jaber jabir جابر|jassim jasim jassem jasem جاسم|qasim qassim kasim kassem قاسم|jamal gamal جمال|kamal كمال|karim kareem كريم|karam كرم|kamel كامل|jamil jameel جميل|jamila جميله|jana جني|jenna|jena|jenny jennifer|jen jennifer|jan|jane|jean|joan|john jon جون johnny|june"
        + "|tareq tariq tarek طارق|turki تركي|taher طاهر|tamer تامر|thamer ثامر|tamara|walid waleed وليد|wael وائل وايل|wafa وفاء|ghada غاده|ghadeer غدير|ghanim ghanem غانم"
        + "|don|dean|eric erik|erica erika|christian chris|christina chris|christine chris|michael مايكل mike mikey مايك|mick michael|michelle ميشيل|julia|julie|juliet|robin|ruben|paul|paula|pablo|nina|nino|tina christina|tino|toni tony anthony antony|tania tanya|ben benjamin benny|bin|ken kenneth kenny|kim kimberly|kyle|kylie|adam ادم|ravi|rafi رافي|sean shawn shaun شون|george georges جورج|david ديفيد دافيد dave davey"
        + "|bob bobby robert روبرت|rob robbie robert|bill billy william وليام|will william|jim jimmy james جيمس|tom tommy thomas توماس|tim timmy timothy|steve steven stephen ستيف ستيفن|alex alexander الكسندر|alex alexandra|andy andrew اندرو|matt matthew mathew|nick nicholas nicolas|chris christopher كريس|jon jonathan jonathon"
        + "|sam sammy samantha|kate katie katherine kathryn catherine|kathy cathy katherine kathryn catherine|liz lizzie elizabeth اليزابيث|jess jessie jessica|pat patrick|pat patricia|pete peter بيتر|phil philip phillip|ed eddie edward|ted teddy edward|ted teddy theodore|josh joshua|jeff jeffrey geoffrey|greg gregory|ron ronnie ronald|ray raymond|rick ricky richard|dick richard|vicky victoria|becky rebecca|sue susan suzan سوزان|debbie deborah|angie angela|abby abigail|steph stephanie|mandy amanda|pam pamela|vince vincent|fred freddie frederick";

    /// <summary>Which of these names a word is, with nothing misheard. "Sam" is Samuel and Samantha.</summary>
    private static readonly Dictionary<string, int[]> Listed = Names.Split('|').SelectMany((n, i) => n.Split(' ').Select(s => (s, i))).GroupBy(n => n.s, n => n.i).ToDictionary(n => n.Key, n => n.ToArray(), StringComparer.OrdinalIgnoreCase);
    internal static int[]? One(string word) => Listed.GetValueOrDefault(Text.Fold(word));
    /// <summary>Two people, however close they sound: both are common names, or a woman's and a man's ("Deepika" and "Deepak", "Angela" and "Angelo"), or their long vowels differ in Arabic, where they are written ("بدور" and "بدر").</summary>
    private static bool Apart(string a, string b)
    {
        if (One(a) is { } one && One(b) is { } other) return !one.Intersect(other).Any();
        if (a[0] > '\u0600' && b[0] > '\u0600') return Long(a) != Long(b);
        return a[0] < '\u0600' && b[0] < '\u0600' && (Sound(a), Sound(b)) is ({ Length: > 2 } x, { Length: > 2 } y) && (x[^1] == 'a') != (y[^1] == 'a');
        // Speech leaves out an alef now and then: "ابرهيم".
        static string Long(string word) => Sound(Text.Fold(word).Replace("ا", "", StringComparison.Ordinal));
    }

    /// <summary>How each Arabic letter is written in Latin ones. Short vowels are not written in Arabic, and long ones are.</summary>
    private static readonly Dictionary<char, string> Letters = new()
    {
        ['ب'] = "(?:bb?|p)", ['ت'] = "tt?", ['ث'] = "(?:th|t|s)", ['ج'] = "(?:j|g|dj)+", ['ح'] = "hh?", ['خ'] = "(?:kh|k|h)", ['د'] = "dd?", ['ذ'] = "(?:th|dh|d|z)", ['ر'] = "rr?", ['ز'] = "(?:zz?|s)", ['س'] = "(?:ss?|c)", ['ش'] = "(?:sh|ch)", ['ص'] = "ss?",
        ['ض'] = "(?:dh|d|th|z)", ['ط'] = "(?:th|tt?)", ['ظ'] = "(?:dh|th|z|d)", ['ع'] = "[aeiou]{0,2}", ['غ'] = "(?:gh|g|q)", ['ف'] = "(?:ff?|ph|v)", ['ق'] = "(?:q|k|g|c)+", ['ك'] = "(?:ck|kk?|c|ch)", ['ل'] = "ll?", ['م'] = "mm?", ['ن'] = "nn?", ['ه'] = "h",
        ['و'] = "(?:oo|ou|ow|aw|au|o|u|w)", ['ي'] = "(?:ee|ei|ai|ey|ay|ie|i|y|e)", ['ا'] = "(?:aa|a|e|u(?=l))", ['ء'] = "", ['ئ'] = "[eiy]?", ['ؤ'] = "[ouw]?",
    };
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex> Written = new();

    /// <summary>The Latin name is the Arabic one letter for letter: "ريم" is Reem and "نوره" is Noura, but "دانه" is not Dina.</summary>
    private static bool Across(string arabic, string latin)
    {
        var a = Text.Fold(arabic);
        if (a.Length is < 2 or > 20 || latin.Length is < 2 or > 30 || !a.All(Letters.ContainsKey) || !latin.All(c => char.IsLetter(c) && c < '\u0250')) return false;
        var plain = string.Concat(latin.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        return Written.GetOrAdd(a, w => Text.Rx("^" + string.Concat(w.Select((c, i) => (i == 0, i == w.Length - 1, c) switch
        {
            (true, _, 'ا') => "[aeiou]{1,2}",
            // "إيلي" is Elie.
            _ when i == 1 && w[0] == 'ا' && c is 'ي' or 'و' && w.Length > 2 => Letters[c] + "?",
            (_, true, 'ه') => "(?:ah?|eh?|h)",
            (_, true, 'ي') => "(?:ee|ie?|y|ah?|ei|ai|ay|ey)",
            (_, true, 'ا') => "(?:aa?h?)",
            (_, true, _) => Letters[c] + "e?",
            _ => Letters[c] + "[aeiou]?",
        })) + "$")).IsMatch(plain);
    }

    /// <summary>The same consonants, and nearly the same vowels.</summary>
    private static bool Close(string a, string b)
    {
        var most = Math.Max(a.Length, b.Length) switch { 3 => 0, < 6 => 1, _ => 2 };
        return Math.Abs(a.Length - b.Length) <= most && Off(a, b) <= most;
    }

    private static int Skip(char c) => Vowel(c) ? 1 : 9;

    /// <summary>How far two sounds are from each other: 1 for a vowel or a sound that is easily taken for the other, 9 for any other.</summary>
    private static int Off(string a, string b)
    {
        var row = new int[b.Length + 1];
        for (int j = 1; j <= b.Length; j++) row[j] = row[j - 1] + Skip(b[j - 1]);
        foreach (var c in a)
        {
            var corner = row[0];
            row[0] += Skip(c);
            for (int j = 1; j <= b.Length; j++)
            {
                var swap = corner + (c == b[j - 1] ? 0 : Kind(c) == Kind(b[j - 1]) ? 1 : 9);
                corner = row[j];
                row[j] = Math.Min(swap, Math.Min(row[j] + Skip(c), row[j - 1] + Skip(b[j - 1])));
            }
        }
        return row[b.Length];
    }

    /// <summary>One word may be what speech made of the other: <see cref="Close"/>, whoever they are.</summary>
    internal static bool Sounds(string word, string name) => Sound(word) is { Length: > 2 } a && Sound(name) is { Length: > 2 } b && Kind(a[0]) == Kind(b[0]) && Close(a, b);

    /// <summary>The one of these names that speech made this word of. Null when two sound like it, or the one that does is another person.</summary>
    internal static string? Only(string word, IEnumerable<string> names) => names.Where(n => Sounds(word, n)).Take(2).ToList() is [var one] && !Apart(word, one) ? one : null;

    /// <summary>How much two pieces of talk sound alike, from 0 to 1.</summary>
    internal static double Likeness(string a, string b)
    {
        var (x, y) = (Sound(a.Replace(" ", "")), Sound(b.Replace(" ", "")));
        return x.Length == 0 || y.Length == 0 ? 0 : 1 - (double)Off(x, y) / Math.Max(x.Sum(Skip), y.Sum(Skip));
    }
}
