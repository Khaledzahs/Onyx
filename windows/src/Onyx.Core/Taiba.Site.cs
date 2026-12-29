using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// What the site lists beside doctors and services: extensions, departments, floors, rooms, the emergency and booking guides. It comes from the snapshot that
/// tools/taiba/snapshot.py makes, a folder of its own. A question for a whole list is answered here in full, and only its beginning is spoken.
/// </summary>
public sealed partial class Taiba
{
    /// <param name="Ext">Empty: the site names it without a number.</param>
    /// <param name="Kind">department or contact.</param>
    /// <param name="Department">The key of a <see cref="Place"/>.</param>
    public sealed record Extension(string Ext, string Kind, string En, string Ar, string Department, string? Role = null)
    {
        internal bool Own => Kind == "department";
        internal string[] NameEn { get; } = NameOf(En);
        internal string[] NameAr { get; } = NameOf(Ar);
    }
    /// <summary>A department.</summary>
    /// <param name="Key">As the doctors and the extensions have it.</param>
    /// <param name="En">As the site shows it now.</param>
    public sealed record Place(string Key, string En, string Ar, string[] Aliases);
    public sealed record Guide(string Section, string En, string Ar, string Text, string TextAr);
    private sealed record Listed(List<Extension> Extensions, List<Place> Departments, List<Guide> Guide);

    private sealed record Room(string Id, string En, string Ar, [property: JsonPropertyName("extraNight")] decimal ExtraNight);
    private sealed record Birth(string Id, string En, string Ar, int Nights, Dictionary<string, decimal> Prices);
    private sealed record Births(List<Room>? Rooms, List<Birth>? Types);

    public IReadOnlyList<Extension> Extensions { get; private set; } = Array.Empty<Extension>();
    public IReadOnlyList<Guide> Guides { get; private set; } = Array.Empty<Guide>();
    private IReadOnlyList<Place> places = Array.Empty<Place>();
    private Births births = new(null, null);
    /// <summary>The day of the extensions and floors, which may be another one than that of the fees.</summary>
    private DateOnly listed;

    private static string FileOf(string folder, string file) => Path.Combine(folder, file + ".json");
    private static T Read<T>(string folder, string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(FileOf(folder, file)), Json) ?? throw new JsonException(file + " is empty");
    private static DateOnly DayOf(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The folder with the newer facts: the snapshot of the site, unless the owner has renewed their own files since.</summary>
    private static string Fresher(string root, string? site)
    {
        var own = Path.Combine(Skill(root), "data");
        if (site is null || !File.Exists(FileOf(site, "meta"))) return own;
        var order = string.CompareOrdinal(Read<Meta>(site, "meta").Snapshot, Read<Meta>(own, "meta").Snapshot);
        return order > 0 || order == 0 && File.GetLastWriteTimeUtc(FileOf(site, "meta")) >= File.GetLastWriteTimeUtc(FileOf(own, "meta")) ? site : own;
    }

    /// <summary>The lists of the site, and what it knows of a doctor when the fees come from the owner's newer files.</summary>
    private List<Doctor> Beside(string site, string from, List<Doctor> doctors)
    {
        var all = Read<Listed>(site, "site");
        (Extensions, places, Guides, listed) = (all.Extensions, all.Departments, all.Guide, DayOf(Read<Meta>(site, "meta").Snapshot));
        if (from == site) return doctors;
        var known = Read<List<Doctor>>(site, "doctors").ToLookup(d => d.NameEn);
        return doctors.Select(d => known[d.NameEn].FirstOrDefault() is { } k ? d with { Floor = k.Floor, Extension = k.Extension, ExtensionKind = k.ExtensionKind, Booking = k.Booking, Note = k.Note, Care = k.Care, Page = k.Page, Minutes = k.Minutes, PerHour = k.PerHour } : d).ToList();
    }

    // ---- which department ----

    /// <summary>What people call a department, by one word of its key. The names of the site come first.</summary>
    private static readonly Dictionary<string, string> Nicknames = new[]
    {
        ("emergency", "er|a e|accident|emergency|emergency department"), ("obstetrics", "gyn|gyne|gynecology|gynaecology|obgyn|ob gyn|ob|women|womens|women s health|نساء|نسا"), ("pediatrics", "kids|kid|children|child|childrens|children s|pediatric|peds|ped|paediatric|paediatrics"),
        ("orthopedics", "ortho|orthopedic|orthopaedic|orthopaedics|bones|bone"), ("physiotherapy", "physio|physical therapy|rehab|rehabilitation|physiotherapists"), ("dermatology", "derma|skin"), ("ophthalmology", "eye|eyes"), ("dental", "teeth|dentist|dentists|dentistry"),
        ("gastroenterology", "gi|gastro|stomach|digestive"), ("cardiology", "heart|cardio|cardiac"), ("radiology", "x ray|xray|imaging"), ("laboratory", "lab|labs|تحاليل"), ("nutrition", "diet|dietetics|dietitian|dietitians|dietician|dieticians|nutritionist|nutritionists"),
        ("psychiatry", "psych|psychology|psychologists|psychiatrist|psychiatrists|نفسيه"), ("intensive", "icu"), ("ent", "ear nose throat|ears|انف واذن|انف واذن وحنجره"), ("neurosurgery", "neuro|spine|brain|اعصاب"), ("pain", "pain|pain clinic"),
        ("endocrinology", "endo|endocrine|diabetes|سكر|سكري"), ("general", "surgery|surgeons|surgical|جراحه"), ("operating", "or|operating room|operating rooms|theatre|theater|theatres"), ("sterile", "cssd|sterilization|sterilisation"), ("anesthesia", "anaesthesia|anesthesiology"),
        ("internal", "im|internists|باطنه|باطني"), ("urology", "uro|مسالك"),
    }.SelectMany(n => n.Item2.Split('|').Select(w => (Said: w, Key: n.Item1))).ToDictionary(n => n.Said, n => n.Key);

    private static readonly Regex Around = Text.Rx("^(?:the|our|your|قسم|عياده|دكاتره|اطباء) | (?:department|departments|clinic|clinics|unit|team|section)$");
    private static readonly string[] And = { "and", "و", "of", "the" };
    private static readonly HashSet<string> Common = new() { "department", "departments", "room", "rooms", "unit", "clinic", "center", "centre", "icc", "management", "care", "medicine", "health", "medical", "قسم", "غرفه", "طب", "مركز" };
    private static string Unarticled(string w) => w.Length > 3 && w.StartsWith("ال", StringComparison.Ordinal) ? w[2..] : w;

    /// <summary>The departments that the words are a name of, whole: "orthopedics today" is none. "Ward" names three.</summary>
    private List<Place> Meaning(string who)
    {
        for (string was = ""; was != who; ) (was, who) = (who, Around.Replace(who, ""));
        // "All the cardiologists" are those of cardiology.
        who = Regex.Replace(Regex.Replace(who, "ologists?$", "ology"), "iatricians?$", "iatrics");
        var said = Words(who).Except(And).Select(Unarticled).ToList();
        // "Department" is a part of many names, and the name of none.
        if (said.TrueForAll(Common.Contains)) return new();
        var names = Places.Select(p => (Place: p, Names: p.Aliases.Append(p.Key).Append(p.En).Append(p.Ar).Concat(Extensions.Where(e => e.Own && e.Department == p.Key).SelectMany(e => new[] { e.En, e.Ar })).Select(n => Words(n).Except(And).Select(Unarticled).ToList()).Where(n => n.Count > 0).ToList())).ToList();
        List<Place> Fit(Func<List<string>, bool> fits) => names.Where(p => p.Names.Exists(n => fits(n))).Select(p => p.Place).ToList();
        if (Fit(n => n.Count == said.Count && said.TrueForAll(n.Contains)) is { Count: > 0 } whole) return whole;
        if (Nicknames.TryGetValue(string.Join(' ', said), out var key) && Places.Where(p => Words(p.Key).Contains(key)).ToList() is [var called]) return new() { called };
        if (Fit(n => said.TrueForAll(n.Contains)) is { Count: > 0 and <= 5 } part) return part;
        // Misheard by a vowel. Only when it sounds like one of them.
        return Fit(n => n.Count == said.Count && said.Zip(n).All(p => p.First.Length > 3 && Same(p.First, p.Second))) is [var one] ? new() { one } : new();
    }

    /// <summary>The departments that a sentence names, by the longest words that are a name.</summary>
    private List<Place> Spotted(string words)
    {
        var all = Words(words);
        return Enumerable.Range(1, 4).Reverse().SelectMany(n => Enumerable.Range(0, Math.Max(0, all.Count - n + 1)).Select(i => all.GetRange(i, n))).Where(p => !p.Exists(Everyday.Contains)).Select(p => Meaning(string.Join(' ', p))).FirstOrDefault(p => p.Count > 0) ?? new();
    }

    /// <summary>Those of the site, and without it those that the doctors have.</summary>
    private IReadOnlyList<Place> Places => known ??= places.Concat(Doctors.Where(d => !places.Any(p => p.Key == d.Department)).DistinctBy(d => d.Department).Select(d => new Place(d.Department, d.Department, d.DepartmentAr ?? "", Array.Empty<string>()))).ToList();
    private IReadOnlyList<Place>? known;
    private Place PlaceOf(string key) => Places.FirstOrDefault(p => p.Key == key) ?? new(key, key, "", Array.Empty<string>());
    /// <summary>With both names, when the staff gave it a new one.</summary>
    private static string Title(Place p, bool arabic) => arabic && p.Ar.Length > 0 ? p.Ar : p.En == p.Key ? p.Key : $"{p.En} ({p.Key})";

    // ---- questions ----

    private enum Of { Extensions, Doctors, Floor, Services, Data }

    private const string Lead = "(?:(?:give me|show me|get me|read me|list|name|find|find me|i need|i want|i want to see|do we have|do you know|what is|what are|which are|who are|do you have|have you got|is there|are there|what|which|how many|كم|شنو|شو|ما|ما هي|وش|منو|مين|عندك|عندكم|اعطني|اعطيني|عطني|ابي|اريد|هات|من هم) )?",
        Every = "(?:(?:a|an|any|the|all|all of|every|each|full|complete|whole|entire|list|lists|names|names of|of|our|your|كل|جميع|اسماء|قائمه|لسته) )*", Whole = "(?: (?:the|a|in a) (?:full|complete|whole|entire) list| all of them| (?:and|with) (?:their|the) (?:fees|prices|names|grades|extensions)| please| كلهم| كامله)?", Have = "(?: (?:do (?:you|we) (?:have|offer)|are there|we have|you have|you know))?";
    private static readonly (Of Kind, Regex Rule)[] Lists = new (Of, string)[]
    {
        (Of.Data, "(?:how (?:old|fresh|recent|new|up to date) (?:is|are)|when was|what is the date of) (?:the|your) (?:taiba|hospital|clinic) (?:data|information|info|snapshot|files|prices)(?: from| last updated| updated)?"),
        (Of.Extensions, $"{Lead}{Every}(?:internal )?(?:phone )?(?:extensions?|ext)(?: numbers?| list)?{Have}(?: (?:of|for|to|in|at) (?<who>.+?))?{Whole}"),
        (Of.Extensions, $"{Lead}{Every}(?<who>.+?)(?:'s|s')? (?:extensions?|ext)(?: numbers?)?{Whole}"),
        (Of.Extensions, $"{Lead}{Every}(?:رقم |ارقام )?(?:ال)?(?:تحويله|تحويلات)(?: (?<who>.+?))?{Whole}"),
        (Of.Extensions, "(?:what|which) (?:extension|number) is (?:for )?(?<who>.+)"), (Of.Extensions, $"(?:{Lead}(?:the )?)?(?:phone |internal |telephone )?numbers? (?:of|for) (?<who>.+?)"),
        (Of.Floor, "(?:which|what) floor is (?<who>.+?)(?: on| in)?"), (Of.Floor, "where is (?<who>.+)"), (Of.Floor, "(?:وين|اين) (?<who>.+)"), (Of.Extensions, "(?:كم |شنو )?رقم (?<who>.+)"), (Of.Floor, "(?:في )?(?:اي|شنو) (?:دور|طابق) (?<who>.+)"),
        (Of.Doctors, $"{Lead}{Every}(?:doctors?|physicians)(?: names| list)?{Have}(?: (?:are|work|working))?(?: there)?(?: (?:in|of|at|for|from) (?<who>.+?))?{Whole}"),
        (Of.Doctors, $"{Lead}{Every}(?<who>.+?)(?:'s|s')? (?:doctors|physicians)(?: names| list)?{Have}{Whole}"),
        (Of.Doctors, "who works (?:in|at) (?<who>.+)"), (Of.Doctors, "(?:give me|show me|list|name) (?:everybody|everyone|all of them|all the people) (?:in|at|of) (?<who>.+)"),
        (Of.Doctors, "(?:what is )?(?:the )?(?:number of|how many) doctors(?: (?:in|at|of) (?<who>.+?))?"), (Of.Doctors, "(?:كم )?(?:عدد )(?:ال)?(?:دكاتره|اطباء)(?: (?:في )?(?<who>.+?))?"),
        (Of.Doctors, $"(?:give me|show me|list|name|who are|who is|all|every|do (?:we|you) have|is there|how many) {Every}(?<who>\\w*(?:ologist|iatrician|dentist|surgeon|dietitian|dietician|physiotherapist|psychiatrist)s?){Have}{Whole}"),
        (Of.Doctors, "(?:how much|what) do (?:the |our )?(?<who>.+?) doctors (?:charge|cost|take)"),
        (Of.Doctors, $"{Lead}{Every}(?:consultation )?(?:fees|prices) (?:of|for) {Every}(?:doctors(?: (?:in|of|at) (?<who>.+?))?|(?<who>.+?) doctors)"),
        (Of.Doctors, $"{Lead}{Every}(?:ال)?(?:دكتور|دكاتره|اطباء|طبيب)(?: (?:في|عند|عندكم|عندك))*(?: (?<who>.+?))?{Whole}"),
        (Of.Services, $"{Lead}{Every}(?:(?:prices|price list) (?:of|for) {Every})?(?<who>.+?)(?: (?:tests|scans|services|procedures|prices|treatments|options))?{Have}{Whole}"),
    }.Select(r => (r.Item1, new Regex($"^(?:{r.Item2})$", RegexOptions.CultureInvariant | RegexOptions.Compiled))).ToArray();
    /// <summary>A list of services is asked for with a word for all of it, or with "what ... do you have".</summary>
    private static readonly Regex AsList = Text.Rx(@"^(?:(?:give|show|get|read) me |i (?:need|want) |do you have )?(?:the )?(?:list|names|all|every|full|complete|كل|جميع|قائمه)\b|^(?:what|which|how many)\b.* (?:do (?:you|we) (?:have|offer)|are there)$|^what are (?:the|your|our) .*\b(?:packages|programs|programmes|tests|scans|services|prices)$|^(?:what|which) .*(?:packages|programs) "),
        Everybody = Text.Rx("^(?:taiba|(?:the )?(?:whole )?hospital|everybody|everyone|all departments|every department|المستشفي|طيبه)$");

    /// <summary>A whole question for something that only the site lists, or for all of a list. Null: the AI answers.</summary>
    /// <param name="newer">What the owner said themselves. In a list it stands below, and it stops an answer about one person.</param>
    private Answer? List(string k, DateTime now, Func<List<string>> newer)
    {
        var arabic = IsArabic(k);
        string AsOf(DateOnly day) => (arabic ? "حسب بيانات " : "as of ") + Date(day) + (day.Year == now.Year ? "" : " " + day.Year);
        string End(DateOnly day) => arabic ? "، " + AsOf(day) : ", " + AsOf(day) + ".";
        string All(IReadOnlyCollection<string> names, int shown = 3) => string.Join(arabic ? "، " : ", ", names.Take(shown)) + (names.Count <= shown ? "." : arabic ? $"، و{names.Count - shown} على الشاشة." : $", and {names.Count - shown} more on the screen.");
        string Fits(Doctor d) => arabic ? d.NameAr : d.Name;
        foreach (var (kind, rule) in Lists)
        {
            if (rule.Match(k) is not { Success: true } m) continue;
            var who = Everybody.Replace(Regex.Replace(m.Groups["who"].Value, "^(?:the|all the|all|every) ", ""), "");
            if ((kind switch
            {
                Of.Data => new($"The Taiba data is of {Date(Snapshot)} {Snapshot.Year}{(listed == default || listed == Snapshot ? "" : $", extensions and floors of {Date(listed)}")}. Clinic hours: {Date(First)} to {Date(Last)}."),
                Of.Extensions => Phones(who),
                Of.Floor => Floors(who),
                Of.Doctors => People(who),
                _ => AsList.IsMatch(k) ? Group(who) : null,
            }) is { } answer) return answer;
        }
        return null;

        Answer? Phones(string who)
        {
            if (Extensions.Count == 0) return null;
            string Name(Extension e) => (arabic && e.Ar.Length > 0 ? e.Ar : e.En) + (string.IsNullOrEmpty(e.Role) ? "" : ", " + e.Role);
            string Number(Extension e) => e.Ext.Length > 0 ? e.Ext : arabic ? "لا يوجد رقم" : "no number";
            List<string> Own(IEnumerable<Extension> of) => of.Where(e => e.Own && e.Ext.Length > 0).Select(e => e.Ext).ToList();
            if (who.Length == 0)
            {
                var all = Extensions.GroupBy(e => e.Department).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
                // A department without a number of its own is reached through its people.
                var lines = all.Select(g => $"{Title(PlaceOf(g.Key), arabic)}: {(Own(g) is { Count: > 0 } own ? string.Join(", ", own) : string.Join("; ", g.Where(e => !e.Own).Select(e => $"{Name(e)} {Number(e)}").DefaultIfEmpty(arabic ? "لا يوجد رقم" : "no number")))}");
                var people = Extensions.Count(e => !e.Own);
                return arabic ? new($"تحويلات {all.Count} قسماً و{people} شخصاً، {AsOf(listed)}\n" + string.Join("\n", lines), Aloud: $"نعم، عندي تحويلات {all.Count} قسماً و{people} شخصاً. قل اسم القسم أو الشخص.")
                    : new($"Extensions of {all.Count} departments and {people} people, {AsOf(listed)}\n" + string.Join("\n", lines), Aloud: $"Yes, the extensions of {all.Count} departments and {people} people. The departments are on the screen. Say one, or a name, for its people.");
            }
            var found = (Titled.IsMatch(who) ? new() : Meaning(who)).Select(p => (Place: p, Lines: Extensions.Where(e => e.Department == p.Key).ToList())).ToList();
            if (found.Exists(f => f.Lines.Count > 0)) found.RemoveAll(f => f.Lines.Count == 0);
            // Not one is listed for it: those of its doctors.
            else found = found.Select(f => (f.Place, Doctors.Where(d => d.Department == f.Place.Key && !string.IsNullOrEmpty(d.Extension)).Select(d => new Extension(d.Extension!, "contact", d.Name, d.NameAr, d.Department)).ToList())).ToList();
            if (found.Count > 0)
            {
                // Without a number of its own, a few others are told instead.
                string Head(Place p, List<Extension> lines) => Title(p, arabic) + ": " + (Own(lines) is { Count: > 0 } own ? (arabic ? "تحويلة " : "extension ") + string.Join(", ", own) : arabic ? "لا توجد تحويلة للقسم نفسه" : "no extension of its own is listed");
                var rest = found.Sum(f => f.Lines.Count(e => !e.Own));
                return new(string.Join("\n", found.SelectMany(f => f.Lines.Where(e => !e.Own).Select(e => $"{Name(e)}: {Number(e)}").Prepend(Head(f.Place, f.Lines)))) + "\n" + AsOf(listed),
                    Aloud: string.Join(". ", found.Select(f => Head(f.Place, f.Lines) + (Own(f.Lines).Count == 0 && rest is > 0 and <= 3 ? ". " + string.Join(", ", f.Lines.Where(e => !e.Own).Select(e => $"{Name(e)}: {Number(e)}")) : ""))) + End(listed) + (rest == 0 || rest <= 3 && found.TrueForAll(f => Own(f.Lines).Count == 0) ? "" : arabic ? $" وعلى الشاشة {rest} غيرها." : rest == 1 ? " One more is on the screen." : $" {rest} more are on the screen."));
            }
            // Someone who is no doctor.
            var said = Words(who).Where(w => !Titles.Contains(w)).ToList();
            var some = said.Count == 0 ? new() : Extensions.Where(e => !e.Own && (InOrder(said, e.NameEn) || InOrder(said, e.NameAr))).ToList();
            if (some.Count is 0 or > 5 || newer().Exists(l => Words(l) is var w && some.Exists(e => e.NameEn.Count(w.Contains) >= Math.Min(2, e.NameEn.Length)))) return null;
            return new(string.Join("; ", some.Select(e => $"{Name(e)}{(arabic ? "، " : ", ")}{Title(PlaceOf(e.Department), arabic)}: {(e.Ext.Length > 0 ? (arabic ? "تحويلة " : "extension ") + e.Ext : arabic ? "لا توجد تحويلة" : "no extension is listed")}")) + End(listed));
        }

        Answer? Floors(string who)
        {
            if (Meaning(who) is not [var place]) return null;
            var floors = Doctors.Where(d => d.Department == place.Key && !string.IsNullOrEmpty(d.Floor)).Select(d => d.Floor!).Distinct().ToList();
            // Of those without a clinic, the guide of the departments knows it: "Floor: B floor. MRI; ..."
            if (floors.Count == 0) return Guides.Where(g => g.Section == "department guide" && Meaning(Plain(g.En)) is [var p] && p == place).Select(g => Regex.Match(arabic ? g.TextAr : g.Text, "^Floor: ([^.]+)")).FirstOrDefault(f => f.Success) is { } told ? new($"{Title(place, arabic)}: {told.Groups[1].Value}{End(listed)}") : null;
            return new($"{Title(place, arabic)}: {string.Join(arabic ? " و" : " and ", floors.Select(f => FloorOf(f, arabic)))}{End(listed)}");
        }

        Answer? People(string who)
        {
            var found = who.Length == 0 ? Places.Where(p => Doctors.Any(d => d.Department == p.Key)).ToList() : Meaning(who);
            var here = Doctors.Where(d => found.Exists(p => p.Key == d.Department)).ToList();
            if (here.Count == 0) return null;
            string One(Doctor d) => arabic ? d.NameAr + (d.FeeKwd is > 0 and var kd ? $"، {Money(kd)} د.ك" : "") : $"{d.Name}{(string.IsNullOrWhiteSpace(d.Grade) ? "" : ", " + d.Grade)}, {(d.FeeKwd is > 0 and var fee ? Money(fee) + " KWD" : "no fee listed")}";
            var count = $"{(who.Length == 0 ? arabic ? "المستشفى" : "The hospital" : string.Join(arabic ? " و" : " and ", found.Where(p => here.Exists(d => d.Department == p.Key)).Select(p => Title(p, arabic))))}: {here.Count} {(arabic ? "من الأطباء" : here.Count == 1 ? "doctor" : "doctors")}";
            var lines = who.Length == 0 ? found.Select(p => $"{Title(p, arabic)}: " + string.Join("; ", here.Where(d => d.Department == p.Key).Select(Fits))) : here.Select(One);
            var said = newer().Where(l => here.Exists(d => Names(l, d))).Distinct().Select(l => (arabic ? "كلامك أحدث من البيانات: " : "Your own word, it wins: ") + Text.Prefix(l, 300)).ToList();
            return new($"{count}{(arabic ? "، " : ", ")}{AsOf(Snapshot)}\n{string.Join("\n", lines.Concat(said))}",
                Aloud: who.Length == 0 ? count + (arabic ? $" في {found.Count} قسماً، وكلهم على الشاشة." : $", in {found.Count} departments. All of them are on the screen.") + (said.Count == 0 ? "" : arabic ? " وكلامك مكتوب تحتها." : " What you said yourself stands below them.") : count + (arabic ? ": " : ". ") + All(here.Select(Fits).ToList()) + (said.Count == 0 ? "" : arabic ? " وكلامك مكتوب تحتها." : " What you said yourself stands below them."));
        }

        Answer? Group(string who)
        {
            if (Born(who, now, newer) is { } born) return born;
            var said = Words(who).Except(And).ToList();
            var packs = said.Exists(w => w is "packages" or "package" or "باقات"); var programs = said.Exists(w => w.StartsWith("program", StringComparison.Ordinal) || w == "برامج");
            var plain = said.Except(new[] { "packages", "package", "programs", "program", "programmes", "care", "tests", "scans", "services", "باقات", "برامج" }).Select(w => Stem(Unarticled(w))).ToList();
            var from = packs || programs ? Services.Where(s => s.Program || packs && s.T == "package").ToList() : Services;
            List<Service> found = new();
            if (plain.Count == 0) { if (packs || programs) found = from.ToList(); }
            else
            {
                var kind = said.Except(new[] { "tests", "scans", "services" }).ToList() is [var word] ? word switch { "laboratory" => "lab", "radiology" => "imaging", _ => word } : "";
                bool Of(string? group, bool whole) => group is not null && Words(group).Except(And).Select(w => Stem(Unarticled(w))).ToList() is var w && plain.TrueForAll(w.Contains) && (!whole || w.Count == plain.Count);
                foreach (var whole in new[] { true, false }) if (found.Count == 0) found = from.Where(s => s.T == kind || Of(s.Group, whole) || Of(s.GroupAr, whole)).ToList();
            }
            if (found.Count == 0) return null;
            var head = arabic ? $"{who}: {found.Count}، {AsOf(Snapshot)}" : $"{char.ToUpperInvariant(who[0])}{who[1..]}: {found.Count} in the list, {AsOf(Snapshot)}";
            var own = newer().Where(l => found.Exists(s => Names(l, s))).Distinct().Select(l => (arabic ? "كلامك أحدث من البيانات: " : "Your own word, it wins: ") + Text.Prefix(l, 300));
            // Hundreds of tests are told by their groups. Each group is a list of its own.
            if (found.Count > 150 && found.GroupBy(s => (arabic ? s.GroupAr : s.Group) ?? "").ToList() is { Count: > 1 } groups)
                return new(head + "\n" + string.Join("\n", groups.Select(g => $"{g.Key}: {g.Count()}")), Aloud: (arabic ? $"{found.Count} في {groups.Count} مجموعة: " : $"{found.Count}, in {groups.Count} groups: ") + All(groups.Select(g => g.Key).ToList()));
            return new(head + "\n" + string.Join("\n", found.Select(s => $"{(arabic ? s.Ar : s.En)}: {Costs(s, arabic)}{(s.Code is null ? "" : $" ({s.Code})")}").Concat(own)), Aloud: $"{found.Count}: " + All(found.Select(s => arabic ? s.Ar : s.En).ToList()));
        }
    }

    private static string FloorOf(string floor, bool arabic) => floor == "G" ? arabic ? "الدور الأرضي" : "ground floor" : arabic ? "الدور " + floor : "floor " + floor;

    private static readonly HashSet<string> Bearing = new("delivery deliveries birth births cesarean caesarean section csection ولاده ولادات قيصريه".Split(' ')), Harmless = new("a an the for of in with and or giving normal natural vaginal c repeat repeated second package packages price prices room rooms suite suites extra night nights per rate rates bundle bundles طبيعيه متكرره باقه باقات غرفه غرف جناح في ليله اضافيه".Split(' '));

    /// <summary>The prices of giving birth, by the kind and the room that the words name, or all of them. The rooms have no other price on the site than an extra night.</summary>
    private Answer? Born(string who, DateTime now, Func<List<string>> newer)
    {
        if (births is not { Rooms: { Count: > 0 } rooms, Types: { Count: > 0 } types }) return null;
        var (arabic, said) = (IsArabic(who), Words(who).Select(Unarticled).ToList());
        List<string> Of(Room r) => Words(r.En).Concat(Words(r.Ar)).Except(new[] { "room", "suite", "غرفه", "جناح" }).Select(Unarticled).ToList();
        if (!said.TrueForAll(w => Bearing.Contains(w) || Harmless.Contains(w) || rooms.Exists(r => Of(r).Contains(w)))) return null;
        bool Any(params string[] words) => said.Exists(words.Contains);
        var (birth, inside) = (said.Exists(Bearing.Contains), rooms.Where(r => Of(r).Exists(said.Contains)).ToList());
        var (repeat, cut, normal) = (Any("repeat", "repeated", "second", "متكرره"), Any("cesarean", "caesarean", "section", "csection", "قيصريه"), Any("normal", "natural", "vaginal", "طبيعيه"));
        // "How much is the delivery" may be of anything.
        if (!(birth && (cut || normal || inside.Count > 0 || Any("birth", "births", "ولاده", "ولادات", "package", "packages", "prices", "price", "bundles", "rooms")) || !birth && (inside.Count > 0 && Any("room", "suite", "night", "غرفه", "جناح", "ليله") || Any("rooms", "suites", "غرف")))) return null;
        if (newer().Exists(l => Words(l).Exists(w => Bearing.Contains(Unarticled(w))))) return null;
        if (inside.Count == 0) inside = rooms;
        var (comma, kd) = arabic ? ("، ", " د.ك") : (", ", " KWD");
        var lines = types.Where(t => birth && (repeat ? t.Id.StartsWith("repeat", StringComparison.Ordinal) : cut && !normal ? t.Id.Contains("cesarean", StringComparison.Ordinal) : !normal || cut || t.Id == "normal"))
            .Select(t => $"{(arabic ? $"{t.Ar}، {t.Nights} ليالٍ" : $"{t.En}, {t.Nights} nights")}: {string.Join(comma, inside.Where(r => t.Prices.ContainsKey(r.Id)).Select(r => $"{(arabic ? r.Ar : r.En)} {Money(t.Prices[r.Id])}"))}{kd}").ToList();
        lines.Add($"{(arabic ? "ليلة إضافية" : "Extra night")}: {string.Join(comma, inside.Select(r => $"{(arabic ? r.Ar : r.En)} {Money(r.ExtraNight)}"))}{kd}");
        return new($"{string.Join("\n", lines)}\n{(arabic ? "حسب بيانات" : "as of")} {Date(Snapshot)}{(Snapshot.Year == now.Year ? "" : " " + Snapshot.Year)}", Aloud: lines[0] + "." + (lines.Count == 1 ? "" : arabic ? " والباقي على الشاشة." : " The rest is on the screen."));
    }

    private const string Unconfirmed = "the price is not confirmed";
    /// <summary>Its price as the site has it, with every mark that it carries: "from 60", not confirmed, not active yet, a condition.</summary>
    private static string Costs(Service s, bool arabic)
    {
        string? In(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } text ? text.Trim() : null;
        string? Mine(JsonElement e, string en, string ar) => In(e, arabic ? ar : en) ?? In(e, en) ?? In(e, ar);
        var note = Mine(s.PriceNote, "en", "ar");
        if (note is not null && Regex.IsMatch(note, "^price not confirmed$|^السعر غير مؤكد$", RegexOptions.IgnoreCase)) note = null;
        var parts = new List<string> { s.Price is { } kd ? Money(kd) + (arabic ? " د.ك" : " KWD") + (note is null ? "" : $" ({note})") : note is null ? arabic ? "السعر غير مؤكد" : Unconfirmed : note.Any(char.IsDigit) ? note : arabic ? $"بدون سعر مؤكد ({note})" : $"no confirmed price ({note})" };
        if (s.NotActive) parts.Add(arabic ? "غير مفعّل بعد" : "not active yet");
        if (s.Conditional && s.Details.ValueKind == JsonValueKind.Array && s.Details.EnumerateArray().Select(d => Mine(d, "v", "vAr")).FirstOrDefault(d => d is not null) is { } condition) parts.Add(Text.Prefix(condition.ReplaceLineEndings(" "), 160));
        if (s.Companions.ValueKind == JsonValueKind.Array && s.Companions.EnumerateArray().Select(c => Mine(c, "en", "ar")).OfType<string>().ToList() is { Count: > 0 } with) parts.Add((arabic ? "يُطلب عادةً مع " : "usually requested together with ") + string.Join(arabic ? " و" : " and ", with));
        return string.Join(arabic ? "، " : ", ", parts);
    }

    // ---- for the AI ----

    private static readonly Regex Phoned = Text.Rx(@"\b(?:extensions?|ext|numbers?|call|dial|reach|phone)\b|تحويل|رقم"), Scripted = Text.Rx(@"\b(?:scripts?|repl(?:y|ies)|templates?|messages?|text)\b|سكربت|رساله"),
        Staffed = Text.Rx(@"\b(?:doctors?|dr|consultants?|specialists?|registrars?|professors?|physicians?|fees?)\b|دكتور|دكاتره|اطباء|طبيب|استشاري");

    /// <summary>The extensions that a sentence speaks of: those of a department or a person in it. When it names nobody that is listed, which departments have one.</summary>
    private List<string> Dialled(string words)
    {
        if (Extensions.Count == 0 || !Phoned.IsMatch(Plain(words))) return new();
        var (all, near) = (Words(words), Spotted(words));
        var some = Extensions.Where(e => near.Exists(p => p.Key == e.Department) || !e.Own && (e.NameEn.Count(all.Contains) >= 2 || e.NameAr.Count(all.Contains) >= 2)).ToList();
        if (some.Count > 0) return some.Chunk(12).Select(part => "Extensions (for the owner, not for a patient): " + string.Join("; ", part.Select(e => $"{e.En}{(string.IsNullOrEmpty(e.Role) ? "" : ", " + e.Role)}, {Title(PlaceOf(e.Department), false)}{(e.Own ? " (the department itself)" : "")}: {(e.Ext.Length > 0 ? e.Ext : "no number is listed")}"))).ToList();
        if (!Regex.IsMatch(Plain(words), @"\bext|تحويل")) return new();
        return Extensions.GroupBy(e => e.Department).OrderBy(g => g.Key, StringComparer.Ordinal).Chunk(20).Select(part => "Extensions are listed for these departments only: " + string.Join("; ", part.Select(g => $"{Title(PlaceOf(g.Key), false)} {string.Join(", ", g.Where(e => e.Own && e.Ext.Length > 0).Select(e => e.Ext))}".Trim()))).ToList();
    }

    /// <summary>"How much does a delivery cost" may be of anything, so the AI decides, and has the prices.</summary>
    private List<string> Borne(string words) => births is { Rooms: { Count: > 0 } rooms, Types: { Count: > 0 } types } && Words(words).Exists(w => Bearing.Contains(Unarticled(w)) || w is "room" or "rooms" or "suite" or "suites" || Unarticled(w) is "غرفه" or "غرف" or "جناح")
        ? new() { "Giving birth: " + string.Join("; ", types.Select(t => $"{t.En}, {t.Nights} nights: {string.Join(", ", rooms.Where(r => t.Prices.ContainsKey(r.Id)).Select(r => $"{r.En} {Money(t.Prices[r.Id])} KWD"))}")) + ". Extra night: " + string.Join(", ", rooms.Select(r => $"{r.En} {Money(r.ExtraNight)} KWD")) + ". The site has no other room price." } : new();

    /// <summary>What only the site has of a doctor.</summary>
    private static string Inside(Doctor d) => string.Concat(new[]
    {
        d.Floor is { Length: > 0 } f ? FloorOf(f, false) : null, d.Extension is { Length: > 0 } e ? $"extension {e}{(d.ExtensionKind == "clinic" ? " of the clinic" : "")}" : null, d.Booking is { Length: > 0 } b ? "booking: " + b : null, d.Minutes is { } n ? $"{n} minutes for each patient" : null,
        d.PerHour is { } h ? $"{h} patients an hour" : null, d.Note, d.Care, d.Page,
    }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => "; " + p));
}
