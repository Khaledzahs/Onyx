using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// The hospital facts out of the owner's Taiba folder, in memory only. A plain question about one doctor or one service is answered here, without the AI;
/// everything else is null and goes to the AI. A wrong name said as true is the worst that can happen here, so every word of a name must fit and only one record may.
/// </summary>
public sealed partial class Taiba
{
    public sealed record Doctor(string NameEn, string NameAr, string Department, string? DepartmentAr = null, string? Grade = null, decimal? FeeKwd = null, string? AgeGroup = null, string? Focus = null, Dictionary<string, Day>? Schedule = null,
        string? Floor = null, string? Extension = null, string? ExtensionKind = null, string? Booking = null, string? Note = null, string? Care = null, string? Page = null, int? Minutes = null, int? PerHour = null, string? ReplyEn = null, string? ReplyAr = null)
    {
        internal string Name => Titled.IsMatch(NameEn) ? NameEn : "Dr. " + NameEn;
        internal string[] En { get; } = NameOf(NameEn);
        internal string[] Ar { get; } = NameOf(NameAr);
    }

    /// <param name="State">clinic, off, leave, oncall, other, emergency, none or not_on_roster.</param>
    public sealed record Day(string State, string[]? Hours = null, string[]? Emergency = null, string[]? Oncall = null);

    public sealed record Service(string En, string Ar, string? Code = null, string? FullEn = null, string? FullAr = null, decimal? Price = null, string[]? Aliases = null, bool NotActive = false, bool Conditional = false, JsonElement Companions = default, JsonElement PriceNote = default, JsonElement Details = default, string? T = null, string? Group = null, [property: JsonPropertyName("groupAr")] string? GroupAr = null, bool Program = false)
    {
        /// <summary>Every name it has, without the words that any test has.</summary>
        internal string[][] Names { get; } = new[] { En, Ar, FullEn, FullAr }.Concat(Aliases ?? Array.Empty<string>()).OfType<string>().Select(n => Words(n).Except(Filler).ToArray()).Where(n => n.Length > 0).ToArray();
        internal string Id { get; } = string.Concat(Words(Code ?? ""));
        /// <summary>The record as it stands in the file, for the AI.</summary>
        internal string Raw { get; init; } = "";
    }

    private sealed record Meta(string Snapshot, string ScheduleFirst, string ScheduleLast);

    /// <param name="Asks">It is a question back: more than one record fits, or only a first name was said.</param>
    /// <param name="Aloud">What is spoken, when it is less than what is shown: the beginning of a list.</param>
    public sealed record Answer(string Text, bool Asks = false, string? Aloud = null)
    {
        private static readonly Regex Instead = Core.Text.Rx("""(?i)\b(?:say|write|use|call it)\W+(\w+)\W+(?:instead of|and not|not|never)\W+(\w+)|\binstead of\W+(\w+)\W+(?:say|write|use)\W+(\w+)""");
        /// <summary>With the owner's word for a word: "say KD instead of KWD". The AI is not there to follow that rule.</summary>
        public Answer Worded(IEnumerable<string> rules)
        {
            var mine = this;
            foreach (var m in rules.Select(r => Instead.Match(r)).Where(m => m.Success))
            {
                var (word, old) = m.Groups[1].Success ? (m.Groups[1].Value, m.Groups[2].Value) : (m.Groups[4].Value, m.Groups[3].Value);
                string With(string text) => Regex.Replace(text, $@"\b{Regex.Escape(old)}\b", word.Replace("$", "$$"), RegexOptions.IgnoreCase);
                mine = mine with { Text = With(mine.Text), Aloud = mine.Aloud is { } a ? With(a) : null };
            }
            return mine;
        }
    }

    public IReadOnlyList<Doctor> Doctors { get; }
    public IReadOnlyList<Service> Services { get; }
    /// <summary>What the owner confirmed against the data, line by line. It wins.</summary>
    public IReadOnlyList<string> Owner { get; }
    public DateOnly Snapshot { get; }
    /// <summary>The day of the owner's own files. What the owner says is newer than those, also when the site was read later.</summary>
    public DateOnly Told { get; }
    public DateOnly First { get; }
    public DateOnly Last { get; }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>The folder with the snapshot, below the owner's Taiba folder, and the files that are read there.</summary>
    public static string Skill(string root) => Path.Combine(root, "reply-assistant", "skill");
    private static string Data(string root, string file) => Path.Combine(Skill(root), "data", file + ".json");

    /// <summary>When the newest of its files was written. Null: there is no such folder.</summary>
    /// <param name="site">The folder with the snapshot of the site. It may not be there.</param>
    public static DateTime? Changed(string root, string? site = null) => File.Exists(Data(root, "meta"))
        ? new[] { FileOf(site ?? "", "meta"), Data(root, "meta"), Data(root, "doctors"), Data(root, "services"), Path.Combine(Skill(root), "SKILL.md"), Path.Combine(Project(root), ".git", "refs", "remotes", "origin", "main") }.Max(File.GetLastWriteTimeUtc) : null;

    /// <summary>The project with its documents, a git folder.</summary>
    public static string Project(string root) => Path.Combine(root, "Taiba Workspace");

    /// <summary>Reads the snapshot. It throws when a file is missing or half written.</summary>
    /// <param name="documents">Texts of the project by file name, as they stood on the day <paramref name="of"/>.</param>
    /// <param name="site">The folder with the snapshot of the site, when there is one.</param>
    public Taiba(string root, IEnumerable<(string File, string Text)>? documents = null, string of = "", string? site = null)
    {
        var from = Fresher(root, site);
        var meta = Read<Meta>(from, "meta");
        (Snapshot, First, Last) = (DayOf(meta.Snapshot), DayOf(meta.ScheduleFirst), DayOf(meta.ScheduleLast));
        Told = DayOf(Read<Meta>(Path.Combine(Skill(root), "data"), "meta").Snapshot) is var own && own < Snapshot ? own : Snapshot;
        var doctors = Read<List<Doctor>>(from, "doctors");
        Doctors = site is not null && File.Exists(FileOf(site, "meta")) ? Beside(site, from, doctors) : doctors;
        Services = Read<List<JsonElement>>(from, "services").Select(e => e.Deserialize<Service>(Json)! with { Raw = JsonSerializer.Serialize(e, Line) }).ToList();
        if (File.Exists(FileOf(from, "delivery"))) births = Read<Births>(from, "delivery");
        // Without them the data would be told where the owner knows better, so a file without this part is an error, too.
        var lines = File.ReadAllLines(Path.Combine(Skill(root), "SKILL.md")).SkipWhile(l => !(l.StartsWith('#') && l.Contains("Owner-confirmed", StringComparison.OrdinalIgnoreCase))).ToList();
        if (lines.Count == 0) throw new JsonException("SKILL.md has no owner-confirmed facts");
        dated = of.Length == 0 ? "" : " as of " + of;
        Owner = lines.Skip(1).TakeWhile(l => !l.StartsWith('#')).Select(l => l.Trim().TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        Index(from, from == site, documents ?? Array.Empty<(string, string)>());
    }

    // ---- names ----

    private static readonly Regex Titled = new(@"^(?:dr|prof|doctor)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex Token = Text.Rx(@"\d+|[\p{L}\p{M}]+");
    private static readonly HashSet<string> Titles = new() { "dr", "doctor", "prof", "professor", "د", "دكتور", "دكتوره", "الدكتور", "الدكتوره", "al", "el", "ال" },
        Filler = new() { "the", "a", "an", "of", "for", "test", "tests", "scan", "scans", "analysis", "session", "تحليل", "التحليل", "فحص" },
        Joining = new() { "and", "or", "with", "without", "in", "to", "by", "on", "is", "not", "و", "مع", "في", "او", "بدون" },
        Pointing = new() { "it", "this", "that", "these", "those", "one", "he", "she", "هذا", "هذه", "هاذا" };

    /// <summary>In small letters and one spelling. "B12" and "B 12" are the same.</summary>
    private static List<string> Words(string s)
    {
        var plain = string.Concat(Text.Fold(s.Normalize(NormalizationForm.FormKC)).ToLowerInvariant().Select(c => c is >= '٠' and <= '٩' ? (char)(c - '٠' + '0') : c));
        return Token.Matches(plain).Select(m => m.Value).ToList();
    }

    private static string[] NameOf(string s) => Words(s).Where(w => !Titles.Contains(w)).ToArray();

    /// <summary>One word may be the other as speech wrote it, also with the article grown on.</summary>
    private static bool Same(string said, string name)
    {
        if (said == name) return true;
        if (!char.IsLetter(said[0]) || !char.IsLetter(name[0])) return false;
        static string Bare(string w) => w.Length > 4 && (w.StartsWith("al", StringComparison.Ordinal) || w.StartsWith("el", StringComparison.Ordinal) || w.StartsWith("ال", StringComparison.Ordinal)) ? w[2..] : w;
        return Sees.Alike(said, name) || (Bare(said), Bare(name)) is var (a, b) && (a != said || b != name) && (a == b || Sees.Alike(a, b));
    }

    /// <summary>All of them stand in the name, in this order: "Sara Hassan" is Sara Ali Hassan.</summary>
    private static bool InOrder(IReadOnlyList<string> said, IReadOnlyList<string> name)
    {
        int at = 0;
        foreach (var word in name) if (at < said.Count && Same(said[at], word)) at++;
        return at == said.Count;
    }

    /// <summary>Each of them is another word of the name: "knee MRI" is MRI Knee.</summary>
    private static bool Within(IReadOnlyList<string> said, IReadOnlyList<string> name)
    {
        var left = name.ToList();
        return said.All(w => (left.IndexOf(w) is var i and >= 0 ? i : left.FindIndex(n => Same(w, n))) is var at and >= 0 && Drop(at));
        bool Drop(int at) { left.RemoveAt(at); return true; }
    }

    private List<Doctor> Called(IReadOnlyList<string> said) => said.Count == 0 ? new() : Doctors.Where(d => InOrder(said, d.En) || InOrder(said, d.Ar)).ToList();

    /// <summary>It is their own first name, and no word was only alike: "Mohammed Soliman" is also in the name of a daughter of his, and "Ahmed" is not Ayman.</summary>
    private static bool Surely(IReadOnlyList<string> said, Doctor d)
    {
        var name = IsArabic(said[0]) ? d.Ar : d.En;
        // What is left when a vowel is heard or spelled in another way.
        static string Bones(string w) => Regex.Replace(Regex.Replace(w, "^(?:al|el|ال)(?=...)|(?<=.)h$|[aeiouاويى]|(?<=.)ه$", ""), @"(.)\1+", "$1");
        return name.Length > 0 && Bones(said[0]) == Bones(name[0]) && said.All(w => name.Any(n => Bones(w) == Bones(n)));
    }

    /// <param name="named">The sentence says that it is about a test or a scan, so a part of the name will do.</param>
    private List<Service> Offered(string words, bool named)
    {
        var all = Words(words);
        var said = all.Except(Filler).ToList();
        if (said.Count == 0 || said.All(Pointing.Contains)) return new();
        if (Services.Where(s => s.Id.Length > 0 && s.Id == string.Concat(all)).ToList() is { Count: > 0 } coded) return Different(coded);
        var whole = Services.Where(s => s.Names.Any(n => n.Length == said.Count && Within(said, n))).ToList();
        return Different(whole.Count > 0 || !named ? whole : Services.Where(s => s.Names.Any(n => Within(said, n))).ToList());
        // The same thing at the same price in two lists is one.
        static List<Service> Different(List<Service> all) => all.DistinctBy(s => (s.En, Costs(s, false))).ToList();
    }

    /// <summary>The words speak of this doctor, by two names or by one after the title.</summary>
    internal static bool Names(string words, Doctor d)
    {
        var all = Words(words);
        bool Any(string w) => d.En.Any(n => Same(w, n)) || d.Ar.Any(n => Same(w, n));
        return all.Where(w => w.Length > 2 && !Titles.Contains(w)).Distinct().Count(Any) >= 2 || all.Zip(all.Skip(1)).Any(p => Titles.Contains(p.First) && Any(p.Second));
    }

    /// <summary>The words speak of this service, by its code or by two words of its name, or by its only one.</summary>
    internal static bool Names(string words, Service s)
    {
        var all = Words(words);
        return s.Id.Length > 0 && string.Join(' ', all).Contains(string.Join(' ', Words(s.Code!)), StringComparison.Ordinal) || s.Names.Any(n => n.Except(Joining).ToList() is { Count: > 0 } own && own.Count(all.Contains) >= Math.Min(2, own.Count));
    }

    // ---- questions ----

    private enum Ask { Fee, Department, Grade, Hours, Clinic, Price, Extension, Floor }

    private const string Dr = "(?:the )?(?:dr|doctor|prof|professor) (?<who>.+?)", MaybeDr = "(?:(?:the )?(?:dr|doctor|prof|professor) )?(?<who>.+?)", ArDr = "(?:(?:ال)?(?:دكتوره|دكتور)|د) (?<who>.+?)",
        In = "(?:in the clinic|in clinic|in|here|on duty|working|available)", When = "(?: (?<day>.+))?";
    /// <summary>Whole sentences only. What follows "how much is" may be anything, so prices come last and must fit a service.</summary>
    private static readonly (Ask Kind, Regex Rule)[] Rules = new (Ask, string)[]
    {
        (Ask.Fee, $"what is {MaybeDr}(?:'s)? (?:consultation |clinic |visit )?(?:fee|fees)"),
        (Ask.Fee, $"what is {Dr}(?:'s)? (?:consultation |clinic |visit )?(?:price|cost|charge)"),
        (Ask.Fee, $"{MaybeDr}(?:'s)? (?:consultation |clinic |visit )?(?:fee|fees)"),
        (Ask.Fee, $"(?:what is|what are|how much is|how much are) the (?:consultation |clinic |visit )?(?:fee|fees) (?:of|for|with) {MaybeDr}"),
        (Ask.Fee, $"(?:what is|how much is) (?:the |a )?(?:price of a )?(?:consultation|visit|appointment) with {Dr}"),
        (Ask.Fee, $"how much (?:is|are|does|do) {Dr}(?:'s)?(?: (?:consultation |clinic |visit )?(?:fee|fees)| consultation| visit)?(?: (?:cost|charge|take))?(?: for a (?:consultation|visit))?"),
        (Ask.Fee, $"what does {Dr} (?:charge|cost|take)(?: for a (?:consultation|visit))?"),
        (Ask.Department, $"(?:which|what) (?:department|clinic|specialty|speciality) (?:is|does) {Dr}(?: in| work in| belong to)?"),
        (Ask.Department, $"what is {Dr}(?:'s)? (?:department|specialty|speciality)"),
        (Ask.Grade, $"what (?:grade|rank) is {Dr}"),
        (Ask.Grade, $"what is {Dr}(?:'s)? (?:grade|rank)"),
        (Ask.Hours, $"(?:is|when is|what time is) {Dr} {In}{When}"),
        (Ask.Hours, $"(?:does|when does|what time does) {Dr} (?:have (?:a )?clinic|work){When}"),
        (Ask.Hours, $"(?:what|when) are {Dr}(?:'s)? (?:clinic |working )?hours{When}"),
        (Ask.Clinic, @"(?:who|which doctors?) (?:has|have) (?:a )?clinic in (?:the )?(?<who>.+?)(?: department| clinic)?(?: (?<day>today|tomorrow|(?:on |this )?\S*day|on .+))?"),
        (Ask.Clinic, @"(?:who|which doctors?) (?:has|have) (?:a )?clinic (?<day>today|tomorrow|on \S+day) in (?:the )?(?<who>.+?)(?: department| clinic)?"),
        (Ask.Extension, $"(?:(?:what is|give me|do you have|find) )?(?:the )?(?:extension|ext)(?: number)? (?:of|for|to) {MaybeDr}"), (Ask.Extension, $"(?:(?:what is|give me|do you have|find) )?{MaybeDr}(?:'s)? (?:extension|ext)(?: number)?"),
        (Ask.Extension, $"(?:كم |شنو )?(?:رقم )?تحويله {ArDr}"),
        (Ask.Floor, $"(?:which|what) floor is {MaybeDr}(?: on| in)?"), (Ask.Floor, $"(?:what|which) floor does {Dr} work on"), (Ask.Floor, $"where is {Dr}(?:'s)? (?:clinic|office|room)"), (Ask.Floor, $"(?:في )?(?:اي|شنو) (?:دور|طابق) {ArDr}"),
        (Ask.Fee, $"(?:كم |بكم )?(?:سعر |رسوم )?(?:كشفيه|كشف|استشاره|رسوم) (?:عند )?{ArDr}"),
        (Ask.Department, $"{ArDr} (?:في |ب)?(?:اي|شنو) قسم"), (Ask.Department, $"(?:في )?(?:اي|شنو) قسم {ArDr}"),
        (Ask.Price, "how much (?:is|are|for) (?<who>.+?)(?: cost)?"), (Ask.Price, "how much (?:does|do) (?<who>.+?) cost"),
        (Ask.Price, "what (?:is|are) the (?:price|prices|cost) (?:of|for) (?<who>.+)"), (Ask.Price, "what (?:does|do) (?<who>.+) cost"),
        (Ask.Price, "(?:what is )?(?:the )?(?:price|cost) (?:of|for) (?<who>.+)"), (Ask.Price, "(?:what is )?(?:the )?(?<who>.+?)(?:'s)? (?:price|cost)"),
        (Ask.Price, "(?:كم|بكم) (?:سعر |قيمه |تكلفه )?(?<who>.+)"), (Ask.Price, "سعر (?<who>.+)"),
    }.Select(r => (r.Item1, new Regex($"^(?:{r.Item2})$", RegexOptions.CultureInvariant | RegexOptions.Compiled))).ToArray();

    private static readonly Regex Before = Text.Rx("^(?:(?:um|uh|hey|ok|okay|so|and|well|please|can you|could you|would you|tell me|do you know|من فضلك|لو سمحت) )+"), After = Text.Rx("(?: (?:please|for me|(?:at|in) (?:taiba|the hospital)|من فضلك|لو سمحت))+$"),
        Kinds = Text.Rx(@"\b(?:test|tests|scan|scans|mri|ct|x ?ray|ultrasound|sonar|laser|session|package|(?:at|in) (?:taiba|the hospital)|(?:ال)?تحليل|فحص|اشعه|رنين|سونار|ليزر)\b");

    private static string Plain(string words)
    {
        var k = Text.Fold(words).ToLowerInvariant().Replace('’', '\'').Replace("x-ray", "x ray", StringComparison.Ordinal);
        k = Regex.Replace(Regex.Replace(k, @"[?!؟]|[.,;:،](?=\s|$)", ""), @"\s+", " ").Trim();
        k = Regex.Replace(Before.Replace(k, ""), @"^(what|who|when)'s ", "$1 is ");
        return k;
    }

    /// <summary>A whole question about one fact that is in the data. Null: the AI answers.</summary>
    /// <param name="told">What the owner told Onyx since the snapshot. A record they spoke of is not answered here: they may know better.</param>
    /// <param name="pick">What the owner said to the question that came back.</param>
    public Answer? Reply(string words, DateTime now, IEnumerable<string>? told = null, string? pick = null)
    {
        var all = Plain(words);
        List<string>? newer = null;
        List<string> Newer() => newer ??= Owner.Concat(told ?? Array.Empty<string>()).ToList();
        var k = After.Replace(all, "");
        var asOf = Date(Snapshot) + (Snapshot.Year == now.Year ? "" : " " + Snapshot.Year);
        foreach (var (kind, rule) in Rules)
        {
            if (rule.Match(k) is not { Success: true } m) continue;
            var who = m.Groups["who"].Value;
            if ((kind switch
            {
                Ask.Price => Price(who),
                Ask.Clinic => Clinic(who, m.Groups["day"].Value),
                _ => Person(kind, who, m.Groups["day"].Value),
            }) is { } answer) return answer;
        }
        return pick is null ? List(k, now, Newer) : null;

        Answer? Price(string who)
        {
            if (Born(who, now, Newer) is { } born) return born;
            // "The prices of the MRI scans" are all of them.
            if (pick is null && Regex.IsMatch(k, @"\bprices\b") && List(k, now, Newer) is { } whole) return whole;
            var found = Offered(who, Kinds.IsMatch(all));
            if (pick is not null) found = Picked(found, s => s.Names.SelectMany(n => n).Append(s.Id));
            // Twenty knee scans are for the AI to sort out.
            if (found.Count is 0 or > 5) return null;
            if (found.Exists(s => Newer().Exists(l => Names(l, s)))) return null;
            // Two of one name: "which one" with the same name twice says nothing, so both are told, with their kind.
            if (found.Count > 1 && found.Select(s => string.Join(' ', Words(s.En))).Distinct().Count() == 1) return new(string.Join(IsArabic(who) ? "؛ " : "; ", found.Select(s => $"{(IsArabic(who) ? s.Ar : s.En)}: {Costs(s, IsArabic(who))} ({(IsArabic(who) ? s.GroupAr : null) ?? s.Group ?? s.Code})")) + (IsArabic(who) ? $"، حسب بيانات {asOf}" : $", as of {asOf}."));
            if (found.Count > 1 && pick is null) return new($"Which one: {Either(found.Select(s => s.En + (found.Count(o => o.En == s.En) > 1 && s.Code is { } c ? $" ({c})" : "")))}?", true);
            if (found is not [var one]) return null;
            return new(IsArabic(who) ? $"{one.Ar}: {Costs(one, true)}، حسب بيانات {asOf}" : $"{one.En}: {Costs(one, false)}, as of {asOf}.");
        }

        Answer? Person(Ask kind, string who, string day)
        {
            var said = Words(who).Where(w => !Titles.Contains(w)).ToList();
            // "When is he in" without a day wants the week.
            DateOnly? on = null;
            if (kind == Ask.Hours && (on = day.Length > 0 || k.StartsWith("is ", StringComparison.Ordinal) ? On(day, now) : null) is null) return null;
            // "The extension for cardiology" is no name, and without the list of the site nothing is known of either.
            if (kind is Ask.Extension or Ask.Floor && (Extensions.Count == 0 || Meaning(who).Count > 0)) return null;
            var found = Called(said);
            // Whole the name of somebody on the list of extensions, which may write a doctor in another way.
            if (kind is Ask.Extension && (found.Count != 1 || !Surely(said, found[0])) && Extensions.Any(e => !e.Own && (said.SequenceEqual(e.NameEn) || said.SequenceEqual(e.NameAr)))) return null;
            if (found.Count == 0) return null;
            if (pick is not null) found = found.Count == 1 && Yes.IsMatch(Plain(pick)) ? found : Picked(found, d => d.En.Concat(d.Ar).Concat(Words(d.Department)));
            else if (found.Count > 5) return new($"{found.Count} doctors have that name. Which one?", true);
            else if (found.Count > 1) return new($"Which one: {Either(found.Select(d => $"{d.Name}, {d.Department}"))}?", true);
            // A first name alone is not enough to be sure of anybody.
            else if (said.Count == 1 || !Surely(said, found[0])) return new($"Do you mean {found[0].Name}, {found[0].Department}?", true);
            if (found is not [var one] || Newer().Exists(l => Names(l, one))) return null;
            var arabic = IsArabic(who);
            var seen = Date(listed) + (listed.Year == now.Year ? "" : " " + listed.Year);
            return kind switch
            {
                Ask.Extension => new(arabic ? $"{one.NameAr}: {(one.Extension is { Length: > 0 } x ? $"تحويلة {x}{(one.ExtensionKind == "clinic" ? " للعيادة" : "")}" : "لا توجد تحويلة")}، حسب بيانات {seen}"
                    : $"{one.Name}, {one.Department}: {(one.Extension is { Length: > 0 } e ? $"extension {e}{(one.ExtensionKind == "clinic" ? " of the clinic" : "")}" : "no extension is listed")}, as of {seen}."),
                Ask.Floor => new(arabic ? $"{one.NameAr}: {(one.Floor is { Length: > 0 } y ? FloorOf(y, true) : "الدور غير مذكور")}، حسب بيانات {seen}" : $"{one.Name}, {one.Department}: {(one.Floor is { Length: > 0 } z ? FloorOf(z, false) : "no floor is listed")}, as of {seen}."),
                Ask.Fee when arabic => new(one.FeeKwd is > 0 and var f ? $"{one.NameAr}، {one.DepartmentAr ?? one.Department}: {Money(f)} د.ك، حسب بيانات {asOf}" : $"{one.NameAr}: الرسوم غير مذكورة في بيانات {asOf}"),
                Ask.Department when arabic => new($"{one.NameAr}: {one.DepartmentAr ?? one.Department}، حسب بيانات {asOf}"),
                Ask.Fee => new($"{one.Name}, {Post(one)}: " + (one.FeeKwd is > 0 and var fee ? $"{Money(fee)} KWD, as of {asOf}." : $"no fee is listed in the Taiba data of {asOf}.")),
                Ask.Department or Ask.Grade => new($"{one.Name}: {Post(one)}, as of {asOf}."),
                _ => Known(on!.Value) is { } no ? new(no) : new($"{one.Name}, {one.Department}, {Named(on.Value)}: {Hours(one, on.Value)}, as of {asOf}."),
            };
        }

        Answer? Clinic(string where, string day)
        {
            if (On(day, now) is not { } on) return null;
            var said = Words(where);
            var all = Doctors.Select(d => d.Department).Distinct().ToList();
            var found = all.Where(d => Words(d) is var w && w.Count == said.Count && Within(said, w)).ToList();
            if (found.Count == 0) found = all.Where(d => Within(said, Words(d))).ToList();
            if (found is not [var one]) return null;
            if (Known(on) is { } no) return new(no);
            var here = Doctors.Where(d => d.Department == one).ToList();
            // A list with a line that the owner corrected would be wrong as a whole.
            if (here.Exists(d => Newer().Exists(l => Names(l, d)))) return null;
            var open = here.Where(d => At(d, on)?.State == "clinic").Select(d => $"{d.Name} {string.Join(" and ", At(d, on)!.Hours ?? Array.Empty<string>())}".TrimEnd()).ToList();
            return new($"{one}, {Named(on)}: {(open.Count == 0 ? "nobody has clinic hours" : string.Join("; ", open))}, as of {asOf}.");
        }

        List<T> Picked<T>(List<T> from, Func<T, IEnumerable<string>> names)
        {
            var said = Words(pick!).Where(w => !Titles.Contains(w) && !Small.Contains(w)).ToList();
            if (said is [var n] && Array.IndexOf(Order, n) is var at and >= 0 && from.Count <= 5) return at < from.Count ? new() { from[at] } : new();
            return said.Count == 0 ? new() : from.Where(f => names(f).ToList() is var all && said.TrueForAll(w => all.Exists(a => Same(w, a)))).ToList();
        }
    }

    private static readonly Regex Yes = Text.Rx("^(?:yes|yeah|yep|yup|correct|right|exactly|نعم|اي|ايوه)\\b");
    private static readonly string[] Order = { "first", "second", "third", "fourth", "fifth" };
    private static readonly HashSet<string> Small = new() { "the", "one", "in", "from", "i", "mean", "meant", "for", "of", "it", "s", "is", "please", "with" };

    private static bool IsArabic(string s) => s.Any(c => c is >= '\u0600' and <= '\u06FF');
    private static string Money(decimal kd) => kd.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Either(IEnumerable<string> names) => names.ToList() is var all ? string.Join("; ", all.SkipLast(1)) + "; or " + all[^1] : "";
    private static string Post(Doctor d) => string.IsNullOrWhiteSpace(d.Grade) ? d.Department : $"{d.Grade}, {d.Department}";
    private static string Date(DateOnly d) => d.ToString("d MMMM", CultureInfo.InvariantCulture);
    private static string Named(DateOnly d) => d.ToString("dddd d MMMM", CultureInfo.InvariantCulture);

    // ---- days ----

    private static readonly string[] Weekdays = { "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday" }, Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames.Take(12).Select(m => m.ToLowerInvariant()).ToArray();
    private static readonly Regex Dated = Text.Rx(@"^(?:the )?(?:(?<d>\d{1,2})(?:st|nd|rd|th)?(?: of)? (?<m>[a-z]+)|(?<m>[a-z]+)(?: the)? (?<d>\d{1,2})(?:st|nd|rd|th)?)$");

    /// <summary>The day that the words name, none for today. Null when they name none, or one that can be two: "next Monday".</summary>
    private static DateOnly? On(string words, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        var w = Regex.Replace(words, "^(?:on|this) ", "");
        if (w is "" or "today" or "now" or "right now") return today;
        if (w == "tomorrow") return today.AddDays(1);
        if (Array.IndexOf(Weekdays, w) is var day and >= 0) return today.AddDays((day - (int)today.DayOfWeek + 7) % 7);
        if (Dated.Match(w) is not { Success: true } m || Array.IndexOf(Months, m.Groups["m"].Value) is not (var month and >= 0)) return null;
        // In December "3 January" is the next one, and in January "28 December" the last.
        return new[] { -1, 0, 1 }.Select(y => DateOnly.TryParseExact($"{today.Year + y}-{month + 1}-{m.Groups["d"].Value}", "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null)
            .OfType<DateOnly>().OrderBy(d => Math.Abs(d.DayNumber - today.DayNumber)).Select(d => (DateOnly?)d).FirstOrDefault();
    }

    /// <summary>Why nothing is known of that day, or null when it is in the roster.</summary>
    private string? Known(DateOnly on) => on >= First && on <= Last ? null : $"My roster covers {Date(First)} to {Date(Last)} only, so I do not know {Named(on)}.";

    private static Day? At(Doctor d, DateOnly on) => d.Schedule?.GetValueOrDefault(on.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static string Hours(Doctor d, DateOnly on)
    {
        var day = At(d, on);
        static string All(string[]? hours) => hours is { Length: > 0 } ? " " + string.Join(" and ", hours) : "";
        var said = day?.State switch { "clinic" => "clinic" + All(day.Hours), "off" => "off", "leave" => "on leave", "oncall" => "on call, no clinic hours", "emergency" => "emergency duty, no clinic hours", "other" => "working, but no clinic hours", _ => "not on the roster" };
        return said + (day?.Emergency is { Length: > 0 } e ? ", emergency" + All(e) : "") + (day?.Oncall is { Length: > 0 } c ? ", on call" + All(c) : "");
    }
}
