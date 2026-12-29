using System.Globalization;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// Numbers, dates, times and names of doctors in a text that is about to go out, in English and Arabic. It knows only whether each one was
/// said, not whether the sentence around it is true: "open on Friday" passes when the chat or the owner's words say "Friday closed".
/// </summary>
public static class Facts
{
    private const RegexOptions O = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    /// <summary>One thing that must have been said. In a text any of the keys will do, in a source each of them is said.</summary>
    /// <param name="From">Where it stands.</param>
    /// <param name="Names">The words of a doctor's name, which may be written in other letters there.</param>
    private sealed record Fact(int From, int To, IReadOnlyList<string> Keys, IReadOnlyList<string>? Names = null);

    /// <summary>The ones in <paramref name="text"/> that stand in none of the sources: the chat it answers, the owner's words for it, or their screen.</summary>
    /// <param name="text">A message, or a table with tabs. In a table only the amounts count.</param>
    /// <param name="sources">Add today's date in words if the text may name it.</param>
    public static IReadOnlyList<string> Unbacked(string text, IEnumerable<string> sources)
    {
        var all = sources.Select(Plain).ToList();
        var known = all.SelectMany(s => Read(s, source: true)).SelectMany(f => f.Keys).ToHashSet();
        var words = all.SelectMany(s => Word.Matches(s)).Select(m => m.Value).Distinct().ToList();
        var prices = all.SelectMany(s => Priced(s, source: true)).ToList();
        var here = Priced(Plain(text), source: false).ToList();
        // "Filling is 20 KWD", when 20 is said only of the consultation and the filling has another price.
        bool Other(Fact f) => here.Find(p => p.Fact.From == f.From) is { Things: { } things } && prices.Exists(p => p.Things.Overlaps(things) && !p.Fact.Keys.Any(f.Keys.Contains))
            && prices.Where(p => p.Fact.Keys.Any(f.Keys.Contains)).All(p => p.Things.Count > 0 && !p.Things.Overlaps(things));
        bool Backed(Fact f) => f.Names?.All(n => words.Any(w => Sees.Alike(n, w))) ?? (f.Keys.Any(known.Contains) && !Other(f));
        return (Amounts(text) ?? new[] { (text, Read(Plain(text), source: false)) }).SelectMany(p => p.Facts.Where(f => !Backed(f)).OrderBy(f => f.From).Select(f => p.Part[f.From..f.To])).Distinct().ToList();
    }

    private const string Money = "(?:costs?|expenses?|spendings?|budgets?|salar(?:y|ies)|wages?|incomes?|rents?|bills?|debts?|savings|sales|revenues?|profits?|loans?|instal?lments?)",
        Counted = "(?:prices?|fees?|payments?|invoices?|hours|weights?|grades?|marks|scores?|orders?|stock|inventory|subscriptions?|appointments?|patients?|customers?|clients?|purchases|numbers|kilos|calls)";
    private static readonly Regex Own = new($@"\b{Money}\b|\b(?:clinic|hospital|patients?|appointments?|bookings?|staff|employees?|customers?|clients?|doctors?|shifts?)\b|\bowes? (?:me|us)\b|\b(?:my|our|his|her|their|\w+['’]s|\w+ s) (?:\w+ ){{0,2}}{Counted}\b"
        + @"|(?<!\p{L})(?:[وبف]?ال|و?لل)?(?:عياد[هة]|مستشفى|مرضى|مواعيد|موظفين|دكاتر[هة]|اطباء|أطباء|عملاء|زباين|مراجعين)(?!\p{L})|(?<!\p{L})[وبلف]{0,2}(?:ال)?(?:مصاريف|مصروفات|رواتب|ميزاني[هة]|ديون|مبيعات|ارباح|أرباح|فواتير|[اإ]يجارات?)(?!\p{L})|(?<!\p{L})[وبلف]{0,2}(?:مصاريف|مصروف\w{0,2}|راتب|رواتب|ميزاني[هة]?ت?|[اأ]سعار|سعر|فواتير|ديون|مبيعات|[اإ]يجار|ساعات|وزن|درجات|مواعيد|مرضا|زباين|طلبات)(?:ي|نا)(?!\p{L})", O);

    /// <summary>What is his, but not the people it is for: "a times table for my son". In Arabic also not the verbs and other words that end the same way.</summary>
    private static readonly Regex Ours = new(@"\b(?:my|our) (?!(?:\w+ )?(?:son|sons|daughter|daughters|kids?|child|children|wife|husband|mother|mom|mum|father|dad|brother|sister|friends?|boss|class|students?|teacher|kitchen)\b)|\b(?:mine|ours)\b|\b(?:i|we)(?:['’]ve| have)? (?:spen[dt]|paid|pay|earn(?:ed)?|made|owe|bought|sold|ate|lost|walked|ran|slept|worked)\b"
        + @"|(?<!\p{L})(?!(?:و|ل|حق )?(?:[اأ]ب[يغ]ي?|[اأ]بغي|سوي|[اأ]?عطني|خلني|خلي|ورني|حطي|قولي|ساعدني|علمني|اللي|هذي|يومي|اسبوعي|شهري|سنوي|التالي|الحالي|الثاني|ثاني|عربي|انجليزي|ولدي|بنتي|عيالي|زوجتي|امي|ابوي|اخوي|اختي|ربعي|صفي|طلابي|طلابنا|ولدنا|عيالنا)(?!\p{L}))\p{L}{3,}(?:ي|نا)(?!\p{L})"
        + @"|(?<!\p{L})(?:صرفت|دفعت|شريت|اشتريت|بعت|صرفنا|دفعنا|شرينا|كسبت)(?:ه|ها|هم)?(?!\p{L})", O),
        // The same for everybody. An average is that too, but not "my average sales".
        Average = new(@"\b(?:average|typical|usual|normal|recommended|countries|world)\b|(?<!\p{L})(?:ب|ال)?(?:متوسط|معدل)(?!\p{L})", O),
        General = new(@"\b(?:times|multiplication|conversion|periodic) tables?\b|\bexchange rates?\b|\bcalories\b|(?<!\p{L})(?:ال)?(?:ضرب|تحويل|سعرات|كواكب)(?!\p{L})", O);

    /// <summary>The words are about amounts that only the owner, a customer or a clinic can know: "my costs", "the clinic's fees". A times table is none, whoever wants it.</summary>
    public static bool Owners(string words) => Ours.IsMatch(words) ? Own.IsMatch(words) || !General.IsMatch(words) : Own.IsMatch(words) && !Average.IsMatch(words);

    private static readonly Regex Clause = new(@"(?:[^,،;؛!?؟\n.]|[.,](?=\d))+", O), Joint = new(@"\band\b| و(?=\p{L}{3})", O),
        Plainly = new(@"^(?:the|and|but|for|from|with|only|just|now|not|yes|its|this|that|them|him|her|you|your|our|are|was|were|will|would|should|must|can|say|says|said|tell|write|make|put|per|each|every|all|any|both|together|total|have|has|price|prices|cost|costs|fee|fees|come|time|today|"
        + @"kwd|kd|dinars?|fils|usd|dollars?|sar|riyals?|aed|dirhams?|qar|دينار|دنانير|فلس|ريال|درهم|دولار|سعر\p{L}*|تكلف\p{L}*|رسوم|هذا|هذي|هذه|الي|علي|عندنا|عليه|عليها|قول\p{L}*|الحين|بس|يكون|تكون|صار|صارت|كان|كانت|مو|حق|لكم|لك|لها|له|كل)$", O);

    /// <summary>The amounts of money, each with the words of its part of the sentence that can name what it is for.</summary>
    private static IEnumerable<(Fact Fact, HashSet<string> Things)> Priced(string s, bool source)
    {
        var facts = Read(s, source).Where(f => f.Keys.Any(k => k[0] == 'n' && k[^1] == 'm')).ToList();
        foreach (Match clause in Clause.Matches(s))
        {
            var from = clause.Index;
            foreach (var cut in Joint.Matches(clause.Value).Select(m => clause.Index + m.Index).Append(clause.Index + clause.Length))
            {
                var things = Word.Matches(s[from..cut]).Select(m => Regex.Replace(Text.Fold(m.Value).ToLowerInvariant(), "^و?[بل]?ال(?=..)", "")).Where(w => w.Length > 2 && !Plainly.IsMatch(w) && !Values.ContainsKey(w)).ToHashSet();
                foreach (var f in facts.Where(f => f.From >= from && f.From < cut)) yield return (f, things);
                from = cut;
            }
        }
    }

    /// <summary>The digits of every script and the Arabic number signs as English ones. Each letter keeps its place.</summary>
    private static string Plain(string s) => string.Concat(s.Select(c => c switch
    {
        '\u066B' => '.', '\u066C' => ',', '\u066A' => '%', _ => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c,
    }));

    // ---- what stands in a text ---------------------------------------------------------------------------------

    private static readonly Regex Word = new(@"[\p{L}\p{M}]+", O);
    private const string Months = "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?"
        + "|يناير|فبراير|مارس|[اأ]بريل|مايو|يونيو|يوليو|[اأ]غسطس|سبتمبر|[اأ]كتوبر|نوفمبر|ديسمبر";
    private static readonly string[] MonthNames = { "jan يناير", "feb فبراير", "mar مارس", "apr ابريل", "may مايو", "jun يونيو", "jul يوليو", "aug اغسطس", "sep سبتمبر", "oct اكتوبر", "nov نوفمبر", "dec ديسمبر" };

    /// <summary>Digits, but not those of a name such as B12, except after a currency.</summary>
    private const string Start = @"(?:(?<![a-z<]\d*)(?<![a-z]\d+[.,]\d*)|(?<=(?<![a-z])(?:kwd|kd|usd|sar|aed|qar)))";
    private static readonly Regex Digits = new(Start + @"(?:(?<year>\d{4})-(?<m>\d{1,2})-(?<d>\d{1,2})(?!\d)|(?<d>\d{1,2})/(?<m>\d{1,2})(?!\d)|(?<h>\d{1,2}):(?<min>\d{2})(?!\d)"
        + @"|(?<d>\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<month>" + Months + @")(?!\p{L})|(?<n>\d+(?:[.,]\d+)*))|(?<!\p{L})(?<month>" + Months + @")\.?\s+(?:the\s+)?(?<d>\d{1,2})(?!\d)", O);

    private static readonly Regex Noon = new(@"^\s*(?:(?<am>a\.?m\b|in the morning\b|صباح\w*|الصبح|ص(?!\p{L}))|(?<pm>p\.?m\b|in the (?:evening|afternoon)\b|مساء\w*|المسا(?!\p{L})|العصر|المغرب|العشا\w*|م(?!\p{L}))|(?<noon>الظهر)|(?<night>الليل|بالليل|ليلا\w*))", O);
    /// <summary>What a number counts. "15 minutes" is no proof for "15 KWD".</summary>
    private static readonly Regex Unit = new(@"^\s*(?:(?<m>(?:kwd|kd|dinars?|fils|usd|dollars?|sar|riyals?|aed|dirhams?|qar)\b|[$€£]|د\.?\s?ك|دينار|دنانير|فلس|ريال|درهم|دولار)|(?<p>%|percent\b|بالم[يئا]\w*)"
        + @"|(?<d>(?:min(?:ute)?s?|hours?|hrs?|days?|weeks?|months?|years?|sessions?|visits?)\b|دقي?[قا]\w*|ساع\w*|[ايأ]*يام|يوم|[اأ]?س[اب]و?[بيع]ع?|شه[ور]\w*|سن[هةي]\w*|جلس\w*))", O);
    private static readonly Regex Currency = new(@"(?:(?<![a-z])(?:kwd|kd|usd|sar|aed|qar)|[$€£])\s*$", O);

    private static readonly string[][] Days =
    {
        new[] { "sunday", "sun", "احد" }, new[] { "monday", "mon", "اثنين", "اتنين" }, new[] { "tuesday", "tue", "tues", "ثلاثاء", "ثلاثا", "تلات" }, new[] { "wednesday", "wed", "weds", "اربعاء", "اربعا" },
        new[] { "thursday", "thu", "thur", "thurs", "خميس" }, new[] { "friday", "fri", "جمعه" }, new[] { "saturday", "sat", "سبت" },
    };
    private static readonly HashSet<string> Until = new() { "to", "till", "til", "until", "through", "thru", "الي", "لين", "حتي" };
    private static readonly HashSet<string> Tomorrow = new() { "tomorrow", "tmrw", "tomorow", "بكره", "بكرا", "باجر", "باكر", "غدا" };
    private static readonly Regex Doctor = new("^(?:dr|doctor|د|[وفبل]{0,2}(?:ال|ل)?دكتوره?)$", O);
    /// <summary>What follows "the doctor" in Arabic and is no name. English names have a capital.</summary>
    private static readonly HashSet<string> NoName = new()
    {
        "راح", "موجود", "موجوده", "متواجد", "متواجده", "متوفر", "متوفره", "متاح", "متاحه", "يرد", "ترد", "بيرد", "بترد", "سيقوم", "ستقوم", "يقدر", "تقدر", "يشوف", "تشوف", "يحدد", "تحدد", "يكون", "تكون", "بيكون", "بتكون", "يقرر", "تقرر",
        "المختص", "المختصه", "المعالج", "المعالجه", "المناوب", "الاستشاري", "المناسب", "مختص", "مختصه", "اسنان", "الاسنان", "جلديه", "الجلديه", "عيون", "العيون", "اطفال", "الاطفال", "يوم", "من", "في", "علي", "ما", "لا", "غير", "هو", "هي",
        "عنده", "عندها", "عندنا", "حاليا", "اليوم", "بكره", "باجر", "و", "او", "ان", "انه", "انها", "كل", "بعد", "قبل", "مع", "لازم", "ممكن", "اذا", "لو", "اللي", "الذي", "التي", "هذا", "هذه",
    };

    private const string Free = @"\bfree of charge\b|\bfor free\b|\b(?:(?:is|are|it['’]?s|be|completely|totally|absolutely) )free\b(?! (?:to|on|at|from|after|before|until|tomorrow|today|next|now|if)\b)|\bfree (?:\w+ )?(?:consultations?|check ?-?ups?|visits?|delivery|shipping|sessions?|parking|follow[ -]?ups?|x ?-?rays?|cleaning|trial|samples?|gift)\b"
        + @"|\b(?:no|without(?: any| an)?) (?:(?:extra|additional|added|more) )?(?:charge|cost|fee)s?\b|\bcomplimentary\b|\b(?:costs?|pays?) (?:\w+ )?nothing\b|\bon the house\b|(?<!\p{L})(?:ال)?مجان[\p{L}\p{M}]*|(?<!\p{L})ب?بلاش(?!\p{L})|(?<!\p{L})بدون (?:مقابل|رسوم|تكلف[هة]|فلوس)";
    private const string Every = @"(?:\b(?:every ?day|daily|all week|(?:the )?whole week|(?:7|seven) days a week)\b|(?<!\p{L})(?:كل يوم|يومي[اً]+|طول ال[اأ]سبوع)(?!\p{L}))";
    /// <summary>When they are open or there. "Take it daily" is no time of the clinic's.</summary>
    private const string There = @"(?:\b(?:open|here|there|available|work|working|closed|visits?)\b|مفتوح|فاتح|دوام|نداوم|موجود|متواجد|متوفر)[^.!?\n]{0,30}?";

    /// <summary>A price, a length of time or a day without a digit, and the amount or the words that say the same. The longer ones come first: "half an hour" is no "an hour".</summary>
    private static readonly (Regex Is, decimal Amount, char Unit, string Key)[] Phrases = new (string, decimal, char, string)[]
    {
        (Free, 0, ' ', "free"), (There + Every, 0, ' ', "daily"),
        (@"\b(?:an|one|1) hours? and (?:a )?half\b|(?<!\p{L})ساع[هة] ?و ?نصف?(?!\p{L})", 90, 'd', ""), (@"\bhalf (?:an? )?hour\b|(?<!\p{L})نصف? ساع[هة](?!\p{L})", 30, 'd', ""), (@"\bquarter of an hour\b|(?<!\p{L})ربع ساع[هة](?!\p{L})", 15, 'd', ""),
        (@"\ban hour\b|(?<!\p{L})و?(?:بعد|قبل|خلال|لمد[هة]|مد[هة]|[تي]اخ[ذد]|[تي]ستغرق|[تي]طول) ساع[هة](?!\p{L}|\s*\d)", 60, 'd', "n1d"), (@"\ba (?:day|week|month|year)\b|(?<!\p{L})(?:بعد|خلال|لمد[هة]|مد[هة]) (?:يوم|[اأ]سبوع|شهر|سن[هة])(?!\p{L})", 1, 'd', ""),
        (@"\ba couple of (?:hours|days|weeks|months)\b|(?<!\p{L})[وبلف]?(?:ساعتين|يومين|[اأ]سبوعين|شهرين|سنتين)(?!\p{L})", 2, 'd', ""), (@"(?<!\p{L})[وبلف]?دينارين(?!\p{L})", 2, 'm', ""),
        (@"\bhalf (?:the )?price\b|\bhalf off\b|(?<!\p{L})نصف? (?:ال)?(?:سعر|قيم[هة])(?!\p{L})", 50, 'p', ""),
        (@"\b(?:the )?day after tomorrow\b|(?<!\p{L})(?:بعد|عقب) (?:بكر[هةا]|باجر|باكر|غد\p{L}*)", 0, ' ', "after tomorrow"),
        (@"\b(?:tonight|this evening)\b|(?<!\p{L})الليل[هة](?!\p{L})", 0, ' ', "tonight"),
        (@"\b(?:next|coming|following) week\b|(?<!\p{L})(?:ال)?[اأ]سبوع (?:اللي )?(?:ال)?(?:جاي|ياي|قادم|مقبل)(?!\p{L})", 0, ' ', "next week"), (@"\b(?:next|coming|following) month\b|(?<!\p{L})(?:ال)?شهر (?:اللي )?(?:ال)?(?:جاي|ياي|قادم|مقبل)(?!\p{L})", 0, ' ', "next month"),
        (@"\b(?:next|coming|following) year\b|(?<!\p{L})(?:ال)?سن[هة] (?:اللي )?(?:ال)?(?:جاي|ياي|قادم|مقبل)[هة]?(?!\p{L})", 0, ' ', "next year"), (@"\b(?:next|coming|following) weekend\b", 0, ' ', "next weekend"),
        (@"\bend of (?:the|this) month\b|(?<!\p{L})(?:[اآ]خر|نهاي[هة]) (?:هال|ال)شهر(?!\p{L})", 0, ' ', "this month"), (@"\bend of (?:the|this) week\b|(?<!\p{L})(?:[اآ]خر|نهاي[هة]) (?:هال|ال)[اأ]سبوع(?!\p{L})", 0, ' ', "this week"),
        (@"\bthis week\b|(?<!\p{L})(?:هال|هذا ال)[اأ]سبوع(?!\p{L})", 0, ' ', "this week"), (@"\bthis month\b|(?<!\p{L})(?:هال|هذا ال)شهر(?!\p{L})", 0, ' ', "this month"), (@"\b(?:this|the|on) weekends?\b|(?<!\p{L})الويكند(?!\p{L})", 0, ' ', "this weekend"),
    }.Select(p => (new Regex(p.Item1, O), p.Item2, p.Item3, p.Item4)).ToArray();
    /// <summary>Who asks whether it is free has said it. "Every day" says each of them.</summary>
    private static readonly Regex AnyFree = new(@"\b(?:they|you|he|she|patients?|customers?|clients?|people|nobody|no one|we) (?:(?:do(?:es)?|wo)n['’ ]?t|(?:does|do|will) not) (?:(?:have|need) to )?(?:pay|charge)\b|\b(?:nobody|no one) pays\b|(?<!\bfeel |\byou are |\byou['’]re )\bfree\b", O), AnyDay = new(Every, O);

    /// <summary>"Half past six", "a quarter to six", "الساعة خمس ونص". Without "الساعة" the Arabic one may also be an amount.</summary>
    private static readonly Regex Past = new(@"\b(?<at>)(?<part>half|(?:a )?quarter) (?:past|after|(?<less>to|before)) (?<h>\w+)|(?<at>(?<!\p{L})(?:ال)?ساع[هة] )?(?<!\p{L}|\d)(?<h>\p{L}+|\d{1,2}) (?:و ?(?<part>نصف?|ربع)|(?<less>[اإ]لا) (?<part>ربع))(?!\p{L})", O);

    private static List<Fact> Read(string s, bool source)
    {
        var facts = new List<Fact>();
        foreach (var (regex, amount, unit, key) in Phrases)
            foreach (Match m in regex.Matches(s))
            {
                if (facts.Exists(f => f.From < m.Index + m.Length && m.Index < f.To)) continue;
                var keys = unit == ' ' ? new List<string>() : Number(amount, unit, source);
                if (key.Length > 0) keys.Add(key);
                facts.Add(new(m.Index, m.Index + m.Length, keys));
            }
        if (source && AnyFree.IsMatch(s)) facts.Add(new(0, 0, new[] { "free" }));
        if (source && AnyDay.IsMatch(s)) facts.Add(new(0, 0, Enumerable.Range(0, 7).Select(d => "w" + d).Append("daily").ToList()));
        foreach (Match m in Past.Matches(s))
        {
            var (hour, part) = (Text.Fold(m.Groups["h"].Value).ToLowerInvariant(), Text.Fold(m.Groups["part"].Value).ToLowerInvariant());
            if ((int.TryParse(hour, out var h) || Values.TryGetValue(hour, out h)) && h is > 0 and <= 12 && (source || m.Groups["at"].Success))
                facts.Add(Clock(s, m.Index, m.Index + m.Length, m.Groups["less"].Success ? h == 1 ? 12 : h - 1 : h, part.Contains("half") || part.Contains('ن') ? 30 : m.Groups["less"].Success ? 45 : 15, source));
        }
        var phrases = facts.ToList();
        var words = Word.Matches(s).Select(m => (m.Index, End: m.Index + m.Length, Raw: m.Value, Key: Text.Fold(m.Value).ToLowerInvariant()))
            // Only marks or a stretch: "ـــ".
            .Where(w => w.Key.Length > 0).ToList();

        foreach (Match m in Digits.Matches(s))
        {
            // "1. Bring your card": a number of a list.
            if (m.Groups["n"].Success && !source && Regex.IsMatch(s[..m.Index], @"(?:^|\n)\s*$", O) && Regex.IsMatch(s[(m.Index + m.Length)..], @"^[.)]\s", O)) continue;
            if (m.Groups["d"].Success)
            {
                var (d, name) = (Int(m.Groups["d"].Value), Text.Fold(m.Groups["month"].Value).ToLowerInvariant());
                var month = name.Length > 0 ? Array.FindIndex(MonthNames, x => name.StartsWith(x[..3], StringComparison.Ordinal) || x[4..] == name) + 1 : Int(m.Groups["m"].Value);
                // 5/12 is read either way.
                var keys = new List<string> { $"d{d}-{month}" };
                if (m.Value.Contains('/')) keys.Add($"d{month}-{d}");
                if (source) keys.AddRange(Number(d, ' ', true));
                facts.Add(new(m.Index, m.Index + m.Length, keys));
                if (m.Groups["year"].Success) facts.Add(new(m.Index, m.Index + 4, Number(Int(m.Groups["year"].Value), ' ', source)));
            }
            else if (m.Groups["h"].Success) facts.Add(Clock(s, m.Index, m.Index + m.Length, Int(m.Groups["h"].Value), Int(m.Groups["min"].Value), source));
            else facts.Add(Count(s, m.Index, m.Index + m.Length, Amount(m.Value), source));
        }

        foreach (var (from, to, value, scale) in Spoken(s, words))
        {
            var (start, end) = (words[from].Index, words[to].End);
            var unit = Unit.IsMatch(s[end..]) || (value <= 12 && Noon.IsMatch(s[end..]));
            // "At one of our branches", "one more thing", "الف شكر": small numbers count with a unit or after "at".
            var hour = value is >= 2 and <= 12 && from > 0 && words[from - 1].Key is "at" or "until" or "till" or "by" or "الساعه";
            if (source || unit || hour || (value > 10 && !scale)) facts.Add(Count(s, start, end, value, source));
        }

        int? Day(int i)
        {
            var (raw, key) = (words[i].Raw, words[i].Key);
            var arabic = Regex.Match(key, "^[وف]?(?:[بك]?ال|لل)(.+)$", O);
            if (arabic.Success) key = arabic.Groups[1].Value;
            // "اثنين" is two and "احد" anyone, and "sat", "sun" and "wed" are words too.
            else if (key[0] > '\u0600' ? !(i > 0 && words[i - 1].Key.EndsWith("يوم", StringComparison.Ordinal)) : !source && key.Length < 6 && !char.IsUpper(raw[0])) return null;
            return Array.FindIndex(Days, d => d.Contains(key) || (key.EndsWith('s') && d[0] == key[..^1])) is >= 0 and var day ? day : null;
        }
        for (int i = 0; i < words.Count; i++)
        {
            var (start, end, key) = (words[i].Index, words[i].End, words[i].Key);
            if (Day(i) is { } day)
            {
                var keys = new List<string> { "w" + day };
                // "Sat to Thu" says every day between them.
                var last = i + 1 < words.Count && Regex.IsMatch(s[end..words[i + 1].Index], @"^\s*[-–—]\s*$", O) || (i + 1 < words.Count && words[i + 1].Key.StartsWith("لل", StringComparison.Ordinal)) ? Day(i + 1)
                    : i + 2 < words.Count && Until.Contains(words[i + 1].Key) ? Day(i + 2) : null;
                if (source && last is { } until) for (int d = day; d != until; d = (d + 1) % 7) keys.Add("w" + d);
                facts.Add(new(start, end, keys));
            }
            if (Tomorrow.Contains(key) && !phrases.Exists(p => p.From <= start && end <= p.To)) facts.Add(new(start, end, new[] { "tomorrow" }));
            if (key is "noon" or "midnight") facts.Add(new(start, end, Times(source, key == "noon" ? 720 : 0)));
            // "د.ك" is the dinar.
            if (source || !Doctor.IsMatch(key) || (key == "د" && !Regex.IsMatch(s[end..], @"^\s*\.(?!\s*ك(?!\p{L}))", O))) continue;
            var names = key[0] > '\u0600' ? words.Skip(i + 1).Take(1).Where(n => !NoName.Contains(n.Key)).ToList()
                : words.Skip(i + 1).Take(3).TakeWhile((n, k) => char.IsUpper(n.Raw[0]) && Regex.IsMatch(s[words[i + k].End..n.Index], k == 0 ? @"^\.?\s*$" : @"^[\s-]+$", O)).ToList();
            if (names.Count > 0) facts.Add(new(start, names[^1].End, Array.Empty<string>(), names.Select(n => n.Raw).ToList()));
        }
        // "One hour and a half" is one fact.
        facts.RemoveAll(f => (!source || phrases.Exists(p => p.From <= f.From && f.From < p.To && p.Keys.Any(k => k[0] == 'h' && k.Length > 1 && char.IsDigit(k[1])))) && !phrases.Contains(f) && phrases.Exists(p => p.From <= f.From && f.From < p.To));
        return facts;
    }

    private static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>"15.000" is 15 and "1,500" is 1500.</summary>
    private static decimal Amount(string s)
    {
        var thousands = Regex.IsMatch(s, @"^\d{1,3}(,\d{3})+(\.\d+)?$", O) || s.Count(c => c == ',') > 1;
        s = thousands ? s.Replace(",", "") : s.Replace(',', '.');
        if (s.Count(c => c == '.') > 1) s = s.Replace(".", "");
        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : -1;
    }

    private static string Key(decimal v) => v.ToString("0.############", CultureInfo.InvariantCulture);
    private static string[] Times(bool source, params int[] minutes) => minutes.SelectMany(t => source ? new[] { "h" + t, "H" + t } : new[] { "h" + t }).ToArray();
    private static bool Hour(decimal v) => v is >= 0 and <= 24 && v == decimal.Truncate(v);
    private static int[] Either(int h) => h is > 0 and <= 12 ? new[] { h % 12 * 60, (h % 12 + 12) * 60 } : new[] { h % 24 * 60 };

    private static List<string> Number(decimal v, char unit, bool source)
    {
        var keys = new List<string> { source || unit != ' ' ? $"n{Key(v)}{(unit == ' ' ? "" : unit)}" : "n" + Key(v) };
        if (source) keys.AddRange(unit != ' ' ? new[] { "n" + Key(v) } : new[] { 'm', 'p', 'd' }.Select(u => $"n{Key(v)}{u}"));
        // "From 9 to 21" is said by "9:00 to 21:00", and "5 pm" by "at five".
        if (unit == ' ' && Hour(v)) keys.AddRange(Either((int)v).Select(t => (source ? "h" : "H") + t));
        return keys;
    }

    /// <summary>A number with what stands around it: "5 pm", "15 KWD", "$15" or "15".</summary>
    private static Fact Count(string s, int start, int end, decimal v, bool source)
    {
        if (v is >= 0 and < 25 && Noon.Match(s[end..]) is { Success: true })
        {
            // 9.30 pm
            var minutes = (int)(v * 100) % 100;
            if (minutes < 60) return Clock(s, start, end, (int)v, minutes, source);
        }
        var (after, before) = (Unit.Match(s[end..]), Currency.IsMatch(s[..start]));
        var unit = before || after.Groups["m"].Success ? 'm' : after.Groups["p"].Success ? 'p' : after.Groups["d"].Success ? 'd' : ' ';
        return new(start, end + after.Length, Number(v, unit, source));
    }

    private static Fact Clock(string s, int start, int end, int h, int min, bool source)
    {
        var part = Noon.Match(s[end..]);
        var hours = !part.Success || h > 12 || h == 0 ? Either(h)
            : part.Groups["am"].Success ? new[] { h % 12 * 60 }
            : part.Groups["pm"].Success || (part.Groups["noon"].Success && h < 11) || (part.Groups["night"].Success && h is > 5 and < 12) ? new[] { (h % 12 + 12) * 60 }
            : part.Groups["noon"].Success ? new[] { h * 60 } : new[] { h % 12 * 60 };
        return new(start, end + part.Length, Times(source, hours.Select(t => t + min).ToArray()));
    }

    // ---- numbers in words --------------------------------------------------------------------------------------

    private static readonly Dictionary<string, int> Values = new[]
    {
        "0 zero صفر", "1 one واحد وحده", "2 two اثنين اتنين ثنين", "3 three ثلاثه ثلاث تلاته", "4 four اربعه اربع", "5 five خمسه خمس", "6 six سته ست", "7 seven سبعه سبع", "8 eight ثمانيه ثمان ثماني تمانيه",
        "9 nine تسعه تسع", "10 ten عشره عشر", "11 eleven احدعش احدعشر حدعش", "12 twelve اثنعش اثنعشر ثنعش", "13 thirteen ثلطعش ثلاثتعش", "14 fourteen اربعتعش اربعطعش", "15 fifteen خمستعش خمسطعش", "16 sixteen ستعش سطعش",
        "17 seventeen سبعتعش سبعطعش", "18 eighteen ثمنتعش ثمنطعش", "19 nineteen تسعتعش تسعطعش", "20 twenty عشرين عشرون", "30 thirty ثلاثين ثلاثون تلاتين", "40 forty fourty اربعين اربعون", "50 fifty خمسين خمسون",
        "60 sixty ستين ستون", "70 seventy سبعين سبعون", "80 eighty ثمانين ثمانون تمانين", "90 ninety تسعين تسعون", "100 hundred ميه مئه مايه مائه", "200 ميتين مئتين مايتين", "300 ثلاثميه ثلثميه", "400 اربعميه", "500 خمسميه خمسمئه",
        "600 ستميه", "700 سبعميه", "800 ثمانميه ثمنميه", "900 تسعميه", "1000 thousand الف الاف", "2000 الفين",
    }.Select(x => x.Split(' ')).SelectMany(x => x.Skip(1).Select(w => (w, int.Parse(x[0], CultureInfo.InvariantCulture)))).ToDictionary(x => x.w, x => x.Item2);

    /// <summary>"Twenty five", "one hundred and fifty", "خمسه وعشرين" and "ميه وخمسين". Scale: only "hundred" or "الف", which can be a way of speaking.</summary>
    private static IEnumerable<(int From, int To, decimal Value, bool Scale)> Spoken(string s, IReadOnlyList<(int Index, int End, string Raw, string Key)> words)
    {
        (int Value, bool And)? At(int i) => i >= words.Count ? null : Values.TryGetValue(words[i].Key, out var v) ? (v, false)
            : words[i].Key[0] is 'و' or 'ب' or 'ل' or 'ف' && Values.TryGetValue(words[i].Key[1..], out v) ? (v, words[i].Key[0] == 'و') : null;
        for (int i = 0; i < words.Count; i++)
        {
            if (At(i) is not { } first) continue;
            // sum: the finished thousands. part: what is below them.
            var (from, sum, part) = (i, 0, first.Value);
            if (part >= 1000) (sum, part) = (part, 0);
            while (true)
            {
                var and = i + 2 < words.Count && words[i + 1].Key == "and" && (part >= 100 || sum > 0);
                var next = i + (and ? 2 : 1);
                if (next >= words.Count || At(next) is not { } n || !Regex.IsMatch(s[words[i].End..words[next].Index], and ? @"^\s+\p{L}+\s+$" : @"^[\s-]+$", O)) break;
                var low = part % 100;
                if (n.Value == 1000 && !n.And && part > 0) (sum, part) = (sum + part * 1000, 0);
                else if (n.Value == 100 && !n.And && part is > 0 and < 10) part *= 100;
                else if (n.Value < 100 && low == 0 && (part > 0 || sum > 0)) part += n.Value;
                else if (n.Value is >= 100 and < 1000 && part == 0 && sum > 0) part = n.Value;
                else if (low is >= 20 and < 100 && low % 10 == 0 && n.Value is > 0 and < 10 && !n.And) part += n.Value;
                else if (low is > 0 and < 10 && ((n.And && n.Value is >= 20 and < 100) || (words[next].Key == "عشر" && !n.And))) part += n.Value;
                else break;
                i = next;
            }
            yield return (from, i, sum + part, i == from && first.Value is 100 or 1000);
        }
    }

    // ---- tables ------------------------------------------------------------------------------------------------

    private static readonly Regex CellName = new(@"\$?\b[a-z]{1,3}\$?\d{1,7}\b", O), Only = new(@"^[\s(+-]*\d[\d.,]*[\s)]*$", O);

    /// <summary>The amounts of a table, and null when the text is none. "Week 1", dates and times are no amounts, a formula has none but its own numbers, and neither has a column that counts 1, 2, 3.</summary>
    private static IEnumerable<(string Part, List<Fact> Facts)>? Amounts(string text)
    {
        if (!text.Contains('\t') && !text.TrimStart().StartsWith('=')) return null;
        var rows = text.ReplaceLineEndings("\n").Split('\n').Select(r => r.Split('\t')).ToList();
        var counted = rows.Select(r => Plain(r[0]).Trim().TrimEnd('.')).Where(c => c.Length > 0 && c.All(char.IsAsciiDigit)).ToList();
        var counts = counted.Count > 1 && counted.Select((c, i) => c == (i + 1).ToString(CultureInfo.InvariantCulture)).All(x => x);
        return rows.SelectMany(r => r.Skip(counts ? 1 : 0)).Select(cell =>
        {
            var (s, formula) = (Plain(cell), cell.TrimStart().StartsWith('='));
            return (cell, Digits.Matches(formula ? CellName.Replace(s, m => new string(' ', m.Length)) : s)
                .Where(m => m.Groups["n"].Success && (formula || Only.IsMatch(s) || Currency.IsMatch(s[..m.Index]) || Unit.Match(s[(m.Index + m.Length)..]) is { Success: true } u && !u.Groups["d"].Success))
                .Select(m => Count(s, m.Index, m.Index + m.Length, Amount(m.Value), source: false)).ToList());
        });
    }
}
