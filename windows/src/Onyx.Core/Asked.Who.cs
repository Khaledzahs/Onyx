using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Whom the owner's words name for a message or a call, and whether the open chat is that person's.</summary>
public static partial class Asked
{
    private static HashSet<string> Set(string words) => new(words.Split(' '));

    /// <summary>What follows one of these is always a person: "tell maze", "call the landlord".</summary>
    private static readonly HashSet<string> ToOne = Set("tell ask remind notify inform thank warn congratulate invite alert call ring phone facetime");
    /// <summary>After these it can also be the text or a thing: "text running late", "send good morning", "answer yes".</summary>
    private static readonly HashSet<string> ToOneOrText = Set("text message massage dm whatsapp sms ping email mail buzz answer reply respond wish update");
    /// <summary>What they take goes "to" somebody, or somebody stands first: "send Omar the file", "say hi to Omar".</summary>
    private static readonly HashSet<string> Carries = Set("send resend forward share say write type post pass give show leave record drop shoot talk speak chat apologize apologise prepare draft make start compose reply respond text message email transfer get wish");
    /// <summary>What follows these at once is the text and never the person: "say the doctor is back".</summary>
    private static readonly HashSet<string> TextFirst = Set("say type post leave record prepare draft make start compose talk speak chat apologize apologise");
    private static readonly HashSet<string> Pronouns = Set("him her them he she they it me us you u this that these those back someone somebody anyone anybody nobody myself yourself ya one i we");
    /// <summary>Somebody, but the words do not say who: the open chat may well be theirs.</summary>
    private static readonly HashSet<string> Unnamed = Set("customer client patient person guy man woman lady girl boy kid sender caller user other last first next same new latest previous contact chat conversation message question text comment email request post review group number price address location point phone door bell truth story joke meeting "
        + "time date reason total cost rate fee size color colour weight height age schedule hours opening status news result results "
        + "زبون زبونه عميل عميله مريض مريضه مراجع مراجعه شخص رجال رجل مره بنت ولد رساله مسج ايميل سوال شات محادثه تعليق طلب رقم اخر اول ثاني جديد نفس واتس واتساب واتساپ ديسكورد انستا رسبوند خاص عام موضوع سعر باب تلفون جوال نقطه");
    private static readonly HashSet<string> Crowds = new(Crowd) { "rest", "chats", "conversations", "customers", "clients", "patients", "messages", "inbox", "colleagues", "friends", "staff", "students", "parents", "contacts", "leads", "questions", "each",
        "كلهم", "كلها", "الكل", "باقي", "باقين", "محادثات", "شاتات", "عملاء", "عملا", "زباين", "زبائن", "مرضي", "مراجعين", "ناس", "رسايل", "رسائل", "مسجات", "بنات", "اهل", "عايله", "عائله", "فريق", "موظفين", "ربعي", "شبابنا", "ثانين" };
    private static readonly HashSet<string> Each = Set("all the my our every each other others open new unread waiting of last first these those respondio whatsapp discord instagram whole");
    /// <summary>Everyday words that begin a text or stand after "to", and are no names.</summary>
    private static readonly HashSet<string> Plain = Set("hi hello hey yes yeah yep no nope ok okay sure good great nice happy thanks thank thx sorry well done perfect fine wait later tomorrow today tonight now morning evening night noon maybe also congratulations congrats love miss can could will would should shall must may might don won didn isn aren wasn "
        + "just only still already almost soon there then than because since until till before after during everything nothing something anything problem problems worries idea chance way time work school class home office gym hospital clinic airport mall bank store shop house car bed lunch dinner breakfast coffee food water money cash order print pdf word excel "
        + "english arabic french spanish hindi monday tuesday wednesday thursday friday saturday sunday january february march april june july august september october november december photo photos picture pictures video videos file files link links location voice note notes image images screenshot document documents report sheet invoice list details info "
        + "first second third half full big small old new short long quick politely nicely kindly quickly like want need let pick bring send tell ask give check start stop finish wait help try look read write reply answer finally regards cheers best dear hope wish welcome excuse pardon forget remember actually really very so too much many more less most least "
        + "never better best another other either neither both same important whatever whichever cool interesting excuse even ever once twice next "
        + "am pm o clock minutes hours days weeks minute hour day week month year left right up down out off over under again back away late early busy ready free closed open sick tired hungry coming going leaving arriving running sleeping driving eating working waiting keep hold mark save copy move open turn play s t m re ve ll d "
        + "mon tue tues wed thu thur thurs fri sat sun jan feb mar apr jun jul aug sep sept oct nov dec midnight ramadan eid christmas "
        + "kuwait salmiya hawalli hawally jahra fahaheel farwaniya farwaniyah mangaf fintas jabriya mishref shuwaikh rumaithiya dubai sharjah ajman doha qatar riyadh jeddah dammam khobar bahrain manama oman muscat aqaba cairo egypt beirut lebanon amman istanbul london europe america india");
    /// <summary>Family, jobs and titles, each kind with its words in both languages: a chat called "Yumma" is "mama", and "د. خالد" is "Doctor Khalid". The family stands first, the titles last.</summary>
    private static readonly string[][] Kin = ("mom mum mommy mama mumma yumma yuma yimma yama mother umi ummi امي ماما يمه يما والده والدتي امج امك|dad daddy baba papa yuba yubba yaba father ابوي بابا يبه يوبه والد والدي|wife wifey زوجتي مرتي حرمتي المدام زوجه|husband hubby زوجي ريلي رجلي زوج|brother bro اخوي اخي اخ|sister sis اختي اخت|son ولدي ابني|daughter بنتي|uncle ammo khalo عمي خالي عم خال|aunt aunty auntie khalti khalto amti ammto عمتي خالتي عمه خاله عمتو خالتو|grandma granny grandmother yadda jadda teta جدتي يدتي|grandpa grandfather جدي يدي|cousin|"
        + "boss manager مدير مديري|landlord|driver سايق سواق سواقي دريول دريولي|friend صديقي رفيجي ربيعي صاحبي خويي زميلي|neighbor neighbour جاري جيراننا|assistant مساعد مساعدي مساعدتي|secretary سكرتير سكرتيره|lawyer محامي|accountant accounts محاسب|nurse nurses nursing sr ممرض ممرضه ممرضات تمريض|pharmacy صيدليه|reception desk استقبال|"
        + "doctor dr دكتور دكتوره دكتورتي د|engineer eng مهندس مهندسه م|teacher مدرس مدرسه|captain capt كابتن|coach كوتش مدرب|professor prof بروفيسور|mr mister استاذ|mrs ms miss استاذه ابله abla|sheikh شيخ|haji hajji hajj حجي|madam|sir|ustad")
        .Split('|').Select(k => k.Split(' ')).ToArray();
    private static int KinOf(string word) => Array.FindIndex(Kin, k => k.Contains(word) || (word.Length > 3 && word.StartsWith("ال", StringComparison.Ordinal) && k.Contains(word[2..])));
    private static readonly HashSet<string> Dear = Set("love habibi habibti hayati rohi albi darling baby honey sweetheart life heart ام ابو العيال عيالي حبيبي حبيبتي حياتي روحي قلبي عمري الغالي الغاليه غاليتي الحب");
    private static readonly int Jobs = KinOf("boss"), Title = KinOf("doctor");
    /// <summary>What is said and is nobody's name, whatever capital speech gives it: "reply Inshallah", "send Merry Christmas to Sara".</summary>
    private static readonly HashSet<string> Sayings = Set("inshallah inshaallah insha mashallah mashaallah masha alhamdulillah alhamdullilah hamdulillah hamdillah wallah wallahi yalla khalas khallas habibi habibti hayati shukran afwan mabrook mabrouk mabruk salamat salaam ahlan marhaba tamam aiwa jumma jummah jumuah allah god lord merry sir madam "
        + "noted confirmed approved agreed understood received landed arrived accepted rejected cancelled canceled finished booked paid delivered sorted completed delayed copied exactly absolutely definitely certainly probably possibly seriously totally obviously sounds looks haha hahaha hehe lol lmao omg omw brb btw asap thx np cheers wow oh ah aww bravo cute amazing awesome brilliant excellent lovely beautiful true correct deal cancel");
    /// <summary>These are also people, so they are names only where the words say so or the list has them: "reply Zain", "send Salam", and "send Hala the file".</summary>
    private static readonly HashSet<string> Both = Set("zain zayn hala salam ameen amin");
    /// <summary>What somebody is given without "the" before it: "send Priya photos", and not "send Toyota invoice".</summary>
    private static readonly HashSet<string> Goods = Set("photos pictures pics videos files links documents docs screenshots notes details directions money cash info flowers");
    /// <summary>"Omar is coming" and "the timer is done" are the text, where "Omar that" and "Omar I'm late" are for him.</summary>
    private static readonly HashSet<string> Does = Set("is isn are was were will won has hasn had can called came comes said says wants wanted needs needed did didn does doesn asked sent left got just");
    /// <summary>Whom something goes to in the text: "say I'll give it to Fahad", "write that I talked to Omar".</summary>
    private static readonly Regex Gives = Text.Rx("^(?:sen[dt]s?|sending|gives?|gave|given|giving|brings?|brought|bringing|takes?|took|taken|taking|show(?:s|ed|n|ing)?|pass(?:es|ed|ing)?|hand(?:s|ed|ing)?|deliver(?:s|ed|ing)?|pays?|paid|paying|transfer(?:s|red|ring)?|talk(?:s|ed|ing)?|speaks?|spoke|spoken|speaking|listen(?:s|ed|ing)?|belongs?|explain(?:s|ed|ing)?|introduc(?:e|es|ed|ing)|forward(?:s|ed|ing)?|return(?:s|ed|ing)?|sells?|sold|selling|offer(?:s|ed|ing)?|assign(?:s|ed|ing)?|goes|went|wrote|written|writing|repl(?:y|ies|ied|ying)|apologi[sz](?:e|es|ed|ing)|promised?|owes?|owed|len[dt]|lending|ship(?:s|ped|ping)?|happen(?:s|ed|ing)?|married|engaged|related)$"
        + "|^[وف]?(?:ب[اني]?(?:رسل|طرش|بعث|بعت|دز|ودي|وصل|حول|سلم|عط|جيب|كلم|قول|رجع)\\S*|(?:ا?رسل|طرش|ا?بع[ثت]|دزي?|ودي|وصل|حول|سلم|ا?عطي|جب|كلم|رجع)(?:ت|نا)(?:ه|ها|هم)?)$");
    private static readonly Regex Adverb = Text.Rx("^(?!(?:em|l|b)ily$|\\w{1,3}lly$|(?:bever|kimber|car|wil)ly$)\\w+ly$");
    /// <summary>These need the word after them: "Abu Fahad" is not Fahad.</summary>
    private static readonly HashSet<string> With = Set("abu abo bu um umm om bin ibn al el abd abdul abdel abdal ابو بو ابا ام عبد ال ابن بن اخو زوجه مرت حرمه خطيب خطيبه راعي صاحب صاحبه بنت ولد اخت شركه"), Parents = Set("um umm om ام abu abo bu ابو بو ابا");
    /// <summary>After "Omar Khalid" the message begins with one of these, so Khalid is no part of it.</summary>
    private static readonly HashSet<string> Follow = Set("that i we to on in about saying if it im the my a at via for please what when where how why asking ان اني انه انها اننا انك بان علي في عن يقول اذا متي وين شنو");
    /// <summary>"On my way to Salmiya", "the flight to Dubai": a place.</summary>
    private static readonly HashSet<string> Motion = Set("way going go gone went come came coming back drive driving drove fly flying flight trip ticket head heading headed walk walking travel travelling traveling moving move moved close next up according due want need able used have has had like love ready directions road visit welcome subscribe listen listening deliver delivers delivering delivery ship shipping is are was from get getting got "
        + "رايح رايحه راح راحت بروح اروح نروح رحت رجعت راجع وصلت واصل جاي جايه ماشي طالع مسافر سافرت");
    private static readonly HashSet<string> Clause = Set("i m we he she they you that is are will was were can don t s it ان اني انا احنا انه انها");
    private static readonly HashSet<string> Rather = Set("no sorry wait actually mean meant i rather oops not لا اقصد قصدي عفوا اسف لحظه بل مو مش");
    /// <summary>"Text Khaled no sorry text Fahad": the order after one of these takes the place of the one before.</summary>
    private static readonly HashSet<string> Back = Set("no sorry actually rather mean meant oops لا اقصد قصدي عفوا اسف");
    private static readonly HashSet<string> NoReceiver = Set("لان لانه لانها لانك لاني لانهم لكن لين لما لو لي لك لنا لا لازم ليش لسه لسا لحد لحظه لحين للحين لليوم ليله لليله لبكره لباجر لباكر لبعدين لمن لوين لمده لاول لاخر لحالي لحاله لبس لون لغه لبن لحم لعب لعبه لقاء لجنه لقيت لازال لطفا للساعه لساعه للبيت للدوام للعمل للمطار للمستشفي للعياده للمحل للكويت لدبي للشغل للمكتب للطباعه للحفظ");

    // «قول لعمر», «خبر عمر», «رد على عمر», «دزها حق عمر».
    private static readonly Regex ArSay = Text.Rx("^[وف]?ت?(?:قول|قل)(?:ي|وا)?(?:ه|ها|هم|له|لها|لهم)?$"), ArTell = Text.Rx("^[وف]?[تا]?(?:خبر|بلغ|سال|كلم|راسل|علم|نبه|طمن|عزم|شكر|جاوب|بشر|ذكر|حاچي|حاكي)(?:ي|وا)?(?:ه|ها|هم)?$"),
        ArOn = Text.Rx("^[وف]?[تا]?(?:رد|تصل|دق|سلم|رن)(?:ي|وا)?$"), ArCarry = Text.Rx("^[وف]?[تا]?(?:رسل|بعث|بعت|طرش|دز|ودي|وصل|نقل|حول|شارك|كتب|حضر|جهز|سوي?|عطي?|نزل|صور|سجل)(?:ي|وا)?(?:ه|ها|هم|له|لها|لهم|هاله|هاله)?$"),
        ArHim = Text.Rx("^(?:له|لها|لهم|لهن|عليه|عليها|عليهم|وياه|معاه|فيه|فيها)$"), ArSuffix = Text.Rx("(?<=.{3})(?:ه|ها|هم)$"), ArLet = Text.Rx("^[وف]?خلي?$"), ArKnows = Text.Rx("^[يت](?:عرف|دري)(?:ون)?$");

    /// <summary>One whom the words name.</summary>
    /// <param name="Words">"omar", "omar khalid", "abu fahad", "wife".</param>
    /// <param name="Whole">All of the words are the name. Else the first one is enough where the chat has only one.</param>
    /// <param name="Rung">They are to be called, not written to.</param>
    /// <param name="Vague">Perhaps nobody at all: "the offer", "reception".</param>
    /// <param name="Before">The title or the word for the family in front of the name: "Dr", "my brother".</param>
    private sealed record Addressee(IReadOnlyList<string> Words, bool Whole, string Shown, bool Rung = false, bool Vague = false, string? Before = null);

    /// <summary>Whom the words name.</summary>
    /// <param name="Many">More than one can tell: "the open chats", "everybody but Omar".</param>
    /// <param name="Anew">They take back whom older words named: "no, Sara".</param>
    private sealed record Whom(List<Addressee> Who, bool Many, bool Anew);

    /// <summary>
    /// The name that the owner said for this message or call, when the open chat is of somebody else. Null: it is that person's, or the words
    /// name nobody ("tell him", "reply"), or they mean many. A name that is only talked about ("tell Sara that Omar is ill") is none.
    /// </summary>
    /// <param name="own">The words of this request, the newest first.</param>
    /// <param name="before">The words of the requests that it goes on from, the newest first. They count when its own name nobody.</param>
    /// <param name="open">Whose chat is open, as the box, the title or the list says it.</param>
    /// <param name="rows">The chats on the list: one that fits the name better is the one that was meant.</param>
    /// <param name="names">The names the owner uses. With them "text maze running late" has a name, and "text running late" none.</param>
    /// <param name="searched">The AI has looked for a better one and comes back to this chat, so one that only shares a name with the words will do: "Omar Khalid" for Omar Saleh.</param>
    /// <param name="call">True: it rings. False: a message goes out. "Call Omar and tell Sara" has one of each. Null: not known.</param>
    public static string? Stranger(IReadOnlyList<string> own, IReadOnlyList<string> before, string open, IEnumerable<string>? rows = null, IEnumerable<string>? names = null, bool searched = false, bool? call = null)
    {
        var contact = Pieces(open);
        if (contact.Count == 0) return null;
        var list = (rows ?? Array.Empty<string>()).ToList();
        var known = list.Concat(names ?? Array.Empty<string>()).Append(open).SelectMany(n => Pieces(n).Take(3)).Where(n => n.Length > 2 && !Everyday(n) && !Plain.Contains(n)).Distinct().ToList();
        var who = new List<Addressee>();
        foreach (var (texts, mine) in new[] { (own, true), (before, false) })
        {
            for (int i = 0; i < texts.Count && who.Count == 0 | mine; i++)
            {
                var told = new Reading(texts[i], known).Tell(mine && i < texts.Count - 1);
                if (told.Many) return null;
                // As he said it, for the one who reads it.
                var spelled = Pieces(texts[i], fold: false).DistinctBy(p => Text.Fold(p).ToLowerInvariant()).ToDictionary(p => Text.Fold(p).ToLowerInvariant());
                who.AddRange(told.Who.Select(n => n with { Shown = string.Join(' ', n.Shown.Split(' ').Select(p => spelled.GetValueOrDefault(p, p))) }));
                if (told.Anew && told.Who.Count > 0) break;
            }
            if (who.Count > 0) break;
        }
        if (call is not null && who.Exists(n => n.Rung == call)) who.RemoveAll(n => n.Rung != call);
        if (who.Count == 0) return null;
        // After a search nobody goes by the letters any more: speech writes Khaled and Khalid alike.
        int Fit(Addressee n, string chat, bool row = false) => Fits(n, chat, row) >> (searched ? 1 : 0);
        // "Khalid" with a Khalid on the list is not Khaled, and "Omar Saleh" not Omar Khalid.
        foreach (var n in who)
        {
            var (fits, better) = (Fits(n, open), list.Any(r => Fit(n, r, true) > Fit(n, open)));
            if (n.Vague ? searched || !better : fits >= (searched ? 1 : Enough) && !better) return null;
        }
        return who[0].Shown;
    }

    /// <summary>The words name whom a message or a call is for, or say that it is for many.</summary>
    internal static bool Addresses(string text) => new Reading(text, new()).Tell(false) is { Many: true } or { Who.Count: > 0 };

    /// <summary>The name in the words for a message or a call when it fits these two people alike, and no word says in which of the two apps. Null: it is clear.</summary>
    /// <param name="here">Whose chat is open, and the app (<see cref="Safety.App"/>).</param>
    public static string? Either(string text, (string Name, string App) here, (string Name, string App) there, IEnumerable<string>? names = null)
    {
        if (new[] { here, there }.Any(p => p.App == "respond.io" ? SiteRespond(text) : Words(text).Any(w => w == p.App || Sites.Name(w) == p.App || Names.Pick(w, new[] { KeyValuePair.Create(p.App, 0) }) is { Whole: true }))) return null;
        var (one, other) = (Pieces(here.Name), Pieces(there.Name));
        // "Sara Haddad" is only one of them.
        if (one.Except(other).Concat(other.Except(one)).Any(p => p.Length > 2 && Pieces(text).Any(t => Sees.Alike(t, p)))) return null;
        var known = (names ?? Array.Empty<string>()).SelectMany(n => Pieces(n)).Concat(one).Concat(other).Where(n => n.Length > 2 && !Everyday(n) && !Plain.Contains(n)).Distinct().ToList();
        var told = new Reading(text, known).Tell(false);
        return !told.Many && told.Who is [{ Vague: false } who, ..] && Fits(who, here.Name) >= Enough && Fits(who, there.Name) >= Enough ? Pieces(text, fold: false).Find(p => Text.Fold(p).ToLowerInvariant() == who.Words[0]) ?? here.Name : null;
    }

    /// <summary>An order to send that is not about the drafts before it: "tell Maiz I'm late" or "answer the chats" after "prepare replies for the open chats".</summary>
    /// <param name="drafted">The customers those drafts are for.</param>
    public static bool Anew(string text, IReadOnlyList<string> before, IReadOnlyCollection<string> drafted) => ToSend(text) && Otherwise(text, before, drafted);

    /// <summary>The newest text is for somebody else than the older ones: "tell Sara I'm late" after "prepare a reply to Omar".</summary>
    /// <param name="drafted">Whom the older ones mean by "the open chats". Null: not known, so a name can be one of them.</param>
    private static bool Otherwise(string text, IReadOnlyList<string> older, IReadOnlyCollection<string>? drafted = null)
    {
        var known = older.Append(text).Concat(drafted ?? Array.Empty<string>()).SelectMany(t => Pieces(t)).Where(n => Sees.One(n) is not null && !Everyday(n) && !Plain.Contains(n)).Distinct().ToList();
        var told = new Reading(text, known).Tell(false);
        var before = older.Select(t => new Reading(t, known).Tell(false)).ToList();
        if (before.Any(b => b.Many)) return drafted is { Count: > 0 } && (told.Many || (told.Who.Exists(n => !n.Vague) && !told.Who.Exists(n => drafted.Any(d => Fits(n, d) >= Enough))));
        return told.Many || (told.Who.Count > 0 && !told.Who.Any(n => before.Any(b => b.Who.Any(o => Fits(n, string.Join(' ', o.Words)) >= Enough))));
    }

    /// <summary>"Tell him", "قوله": somebody whom older words name.</summary>
    public static bool OfHim(string text) => Words(text).Any(x => x is "him" or "her" || ArHim.IsMatch(x) || (ArSuffix.IsMatch(x) && (ArSay.IsMatch(x) || ArTell.IsMatch(x) || ArCarry.IsMatch(x))));

    /// <summary>They said yes to a question that names the open chat: "I find no Maiz. Mazen?"</summary>
    public static bool Agrees(IEnumerable<string> answers, string open, string question)
    {
        var contact = Pieces(open);
        var known = contact.Concat(Pieces(question)).Where(n => n.Length > 2 && !Everyday(n) && !Plain.Contains(n)).ToList();
        return contact.Any(c => c.Length > 1 && !Everyday(c) && Pieces(question).Any(q => Sees.Alike(q, c)))
            && answers.All(a => Accepts(a) && new Reading(a, known).Tell(true).Who.All(n => Fits(n, open) >= Enough));
    }

    /// <summary>An answer to "Mazen?" that is no "no": "yes", "the second one", "go ahead".</summary>
    private static bool Accepts(string answer) => Words(answer) is { Count: > 0 } w && !(No.Contains(w[0]) || w[0] is "no" or "nope" or "nah" or "stop" or "cancel" or "who" or "what" or "why" or "which" or "منو" or "ليش" or "شنو" or "وقف" or "كنسل" or "كلا" or "ابدا") && !w.Contains("not") && !Holds(answer) && !answer.TrimEnd().EndsWith('?') && !answer.TrimEnd().EndsWith('؟');

    private static readonly Regex Piece = Text.Rx(@"\p{L}[\p{L}\p{M}]*|\p{N}+");
    /// <summary>The words at the front of a chat's label that can be its name. A row goes on with its last message, a time or a state.</summary>
    public static string NameOf(string row)
    {
        var name = new List<string>();
        var titles = 0;
        foreach (var m in Regex.Matches(row, @"[^\s]+").Select(m => m.Value))
        {
            var word = m.Trim(',', '.', ':', ';', '(', ')', '"', '،');
            var letters = word.Length > 0 && (char.IsLetter(word[0]) || Arabizi.IsMatch(word));
            if (name.Count == 0 && (!letters || Label.Contains(word.ToLowerInvariant()))) continue;
            if (word.Length == 0 || (char.IsDigit(word[0]) && !letters) || (char.IsLower(word[0]) && name.Count > 0 && !With.Contains(name[^1].ToLowerInvariant()))) break;
            // "حبيبتي تمام": the message begins.
            if (name.Count > 0 && ArNobody.Contains(Text.Fold(word)) && !With.Contains(Text.Fold(name[^1]))) break;
            // "Dr. Huda" and "O. Saleh" go on after the dot, and a title is no part of the name's length.
            var title = KinOf(Text.Fold(word).ToLowerInvariant()) >= Title;
            if (title) titles++;
            var dot = m == word + "." && (title || word.Length == 1);
            name.Add(dot ? m : word);
            // Arabic has no capitals to tell where the name ends.
            if (name.Count - titles == (word[0] < '\u0600' ? 3 : With.Contains(Text.Fold(name[0])) ? 3 : 2) || !(dot || m.EndsWith(word, StringComparison.Ordinal))) break;
        }
        return name.Count > 0 ? string.Join(' ', name) : row;
    }
    /// <summary>A name that begins with a digit for its letter: "7amad", "3omar", but not "5mins".</summary>
    private static readonly Regex Arabizi = Text.Rx(@"^[2356789](?!min|hour|hrs|day|week|month|year|sec)\p{L}[\p{L}\d]{2,}$");
    private static readonly HashSet<string> Label = Set("unread message messages chat direct group conversation pinned online offline muted user contact with from new");

    /// <summary>"Sara_K 🌸" is "sara" and "k", "MaizAhmed" is "maiz" and "ahmed", and "Sa'ad" is one word.</summary>
    private static List<string> Pieces(string name, bool fold = true) => Piece.Matches(Regex.Replace(Regex.Replace(name, @"(?<=\p{L})['’`](?=\p{Ll}{2}|d\b)", ""), @"(?<=\p{Ll})(?=\p{Lu})", " ")).Select(m => fold ? Text.Fold(m.Value).ToLowerInvariant() : m.Value).ToList();

    /// <summary>From here on nothing in the chat's name speaks against the words: one of the two has every word of the other.</summary>
    private const int Enough = 16;
    /// <summary>How well a chat is the one that was named. 0: it is somebody else's. Under <see cref="Enough"/>: they share a name. More for all the words, for the first name, for the title, and for the same letters.</summary>
    /// <param name="row">Another chat on the list. In the other alphabet it cannot show which of two spellings was meant.</param>
    private static int Fits(Addressee said, string label, bool row = false) => Math.Max(Fits(said, Pieces(label), row), label.Any(char.IsDigit) ? Fits(said, Pieces(Digits(label)), row) : 0);

    private static int Fits(Addressee said, List<string> chat, bool row)
    {
        var title = said.Before is { } t && KinOf(t) is var kind && chat.Any(c => KinOf(c) == kind);
        // "My brother Khalid" in a chat called Brother.
        if (title && chat.All(c => KinOf(c) == KinOf(said.Before!) || c is "my" or "the")) return Enough;
        // "My wife" may well be "My Love ❤", which is no name and nobody else in the family.
        if (KinOf(said.Words[0]) is >= 0 and var kin && kin < Jobs && chat.Exists(Dear.Contains) && chat.TrueForAll(c => c is "my" or "the" || KinOf(c) == kin || Dear.Contains(c))) return Enough;
        var a = said.Words[0];
        int Sum(int words, bool first, bool same) => 8 * words + (first ? 4 : 0) + (title ? 2 : 0) + (same ? 1 : 0);
        if (Parents.Contains(a) && said.Words.Count > 1)
        {
            var b = said.Words[1];
            return Enumerable.Range(0, chat.Count - 1).Any(i => Parent(a) == Parent(chat[i]) && (Parents.Contains(chat[i]) || KinOf(chat[i]) is 0 or 1) && Sees.Alike(b, chat[i + 1]))
                || chat.Any(c => Parents.Any(o => Parent(o) == Parent(a) && c.StartsWith(o, StringComparison.Ordinal) && c.Length > o.Length + 2 && Sees.Alike(b, c[o.Length..]))) ? Sum(3, true, true) : 0;
        }
        // "Um Omar" and "Mama Omar" are not Omar, but "mama Noura" is Mama Noura.
        var at = Enumerable.Range(0, chat.Count).Where(i => i == 0 || !(Parents.Contains(chat[i - 1]) || (KinOf(chat[i - 1]) is 0 or 1 && !title))).ToList();
        // "Abdul Rahman" is one name, written in one word or in two.
        int[] Where(string word) => at.Where(i => Like(word, chat[i]) || (i + 1 < chat.Count && With.Contains(chat[i]) && Sees.Alike(word, chat[i] + chat[i + 1]))).ToArray();
        if (With.Contains(a) && said.Words.Count > 1 && (Where(a + said.Words[1]) is { Length: > 0 } || at.Any(i => i + 1 < chat.Count && Sees.Alike(a + said.Words[1], chat[i] + chat[i + 1])))) return Sum(3, true, true);
        var words = said.Words.Where(w => !(With.Contains(w) && said.Words.Count > 1)).ToList();
        var found = words.Select(Where).ToList();
        // "Omar's lawyer" is not Omar.
        if (said.Whole && found.Exists(f => f.Length == 0)) return 0;
        // "Ali Plumber" and "Omar Plumber" share a job and no name.
        if (found[0].Length == 0 && !(found[^1].Length > 0 && (found[^1].Contains(0) || Sees.One(words[^1]) is not null))) return KinOf(words[0]) < 0 && at.Any(i => Short(words[0], chat[i])) ? 8 : 0;
        // "Sara Khalid" is not Sara Ahmed.
        if (words.Count > 1 && found[1].Length == 0 && Pieces(said.Shown) is var shown && Family(shown[^1], Link.Contains(shown[^2]))
            && found[0].Any(i => chat.FindIndex(i + 1, c => !Link.Contains(c)) is > 0 and var j && Family(chat[j], j > i + 1) && Sees.Far(Root(shown[^1]), Root(chat[j])))) return 0;
        // "Omar S." and "O. Saleh".
        var all = words.Zip(found).All(f => f.Second.Length > 0 || chat.Any(c => c.Length == 1 && c[0] == f.First[0]));
        // "Omar", "Dr Omar" and "Omar Work" have no word that speaks against "Omar Saleh".
        var part = found[0].Length > 0 && chat.Where((c, i) => !found.Any(f => f.Contains(i))).All(c => c.Length == 1 || KinOf(c) >= 0 || Plain.Contains(c) || char.IsDigit(c[0]) || With.Contains(c));
        // "Dr. Omar", "م. حاتم" and "Uncle Omar" begin with Omar.
        var lead = chat.TakeWhile(c => (c.Length == 1 && c[0] > '\u0600') || KinOf(c) > KinOf("husband") || c is "my" or "the").Count();
        return Sum(all ? 3 : part ? 2 : 1, found[0].Any(i => i <= lead), found[0].Any(i => words[0] == chat[i] || (!row && words[0][0] > '\u0600' != chat[i][0] > '\u0600')));
    }

    /// <summary>Perhaps a short form or a pet name that is in no list: "Raj" for Rajesh, "مريوم" for مريم. Marwan is a name of his own, and not short for Marwa.</summary>
    private static bool Short(string said, string part) => said.Length > 2 && part.Length > 2 && Sees.One(part) is null && said[0] > '\u0600' == part[0] > '\u0600'
        && ((Sees.One(said) is null && part.StartsWith(said, StringComparison.Ordinal)) || said.StartsWith(part, StringComparison.Ordinal) || part.TrimEnd('ه', 'ي').Replace("و", "", StringComparison.Ordinal) == said.TrimEnd('ه'));
    /// <summary>Digits that stand for Arabic letters: "7amad", "Sa3ad", "5aled". A digit behind a name is only a number.</summary>
    private static string Digits(string label) => Regex.Replace(label, @"(?<!\d)[2356789](?=\p{L})", d => d.Value switch { "3" => d.Result("$'")[0] is 'a' or 'e' or 'i' or 'o' or 'u' or 'A' or 'E' or 'I' or 'O' or 'U' ? "" : "a", "5" => "kh", "6" => "t", "7" => "h", "8" => "q", "9" => "s", _ => "" });

    private static readonly HashSet<string> Link = Set("al el bin ibn bint ال بن ابن بنت عبد abdul");
    /// <summary>Behind a first name this is the name of the father or the family, and no job, company or note.</summary>
    // shortcut: a family that is neither here nor written with Al counts as a note, so it goes out after one search; add it when that hits the wrong one.
    private static bool Family(string word, bool linked) => !Everyday(word) && !Plain.Contains(word) && KinOf(word) < 0 && !NoFamily.Contains(word) && (linked || Sees.One(Root(word)) is not null || Families.Contains(Root(word)) || (word.Length > 5 && word.StartsWith("ال", StringComparison.Ordinal) && word[^1] == 'ي'));
    private static readonly HashSet<string> Families = Set("ajmi mutairi enezi anezi anzi azmi shammari shamri dosari otaibi harbi rashidi kandari fadhli dashti behbehani ashkanani hajri sabah qahtani ghamdi zahrani haddad mansour khoury nassar najjar saab shah khan kumar singh sharma patel nair menon fernandez garcia santos reyes cruz smith johnson brown jones miller davis wilson taylor lee حداد منصور خوري نصار نجار دشتي بهبهاني اشكناني كندري"),
        NoFamily = Set("الكهربائي الصيدلي النادي الفني الثاني الميكانيكي");
    private static bool Parent(string word) => word[0] is 'u' or 'o' || word == "ام";
    /// <summary>"AlSaleh" and "الصالح" are Saleh, and Abdulmohsen is also called Mohsen.</summary>
    private static string Root(string word) => Front.Replace(word, "");
    private static readonly Regex Front = Text.Rx("^(?:abd[ue]l|[ae]l|عبدال|ال)(?=[a-z]{4}|[\u0600-\u06ff]{3})");
    /// <summary>خالتي is the mother's sister and عمتي the father's; "aunt" may be both.</summary>
    private static readonly Regex Mothers = Text.Rx("^(?:خال|khal)"), Fathers = Text.Rx("^(?:عم|am)");
    private static bool Like(string said, string part) => said == part || (Root(said) is var a && Root(part) is var b && a.Length + b.Length < said.Length + part.Length && Sees.Alike(a, b)) || (said.Length > 3 && said == part.Trim('x')) || (KinOf(said) is >= 0 and var k ? k == KinOf(part) && !(Mothers.IsMatch(said) && Fathers.IsMatch(part)) && !(Fathers.IsMatch(said) && Mothers.IsMatch(part)) : Sees.Alike(said, part))
        // A name on Discord can be "maizalotaibi" or "xfaisalx".
        || (said.Length > 3 && Sees.One(part) is null && part.IndexOf(said, StringComparison.Ordinal) is var at and >= 0 && part.Length - said.Length > (at > 0 && said.Length > 4 ? 1 : 2));

    /// <summary>One text of the owner's, read from its first word to its last.</summary>
    private sealed class Reading
    {
        private readonly List<string> w;
        private readonly List<int> from;
        /// <summary>Where a sentence begins that follows a full stop.</summary>
        private readonly HashSet<int> stops = new();
        /// <summary>Words with a capital that does not come from their place in the sentence.</summary>
        private readonly HashSet<string> capital;
        private readonly List<string> known;
        private readonly List<Addressee> who = new();
        private readonly bool hey;

        public Reading(string text, List<string> known)
        {
            // "Tell Sa'ad", but not "we'll".
            text = Inner.Replace(text, "");
            // "Dr. Huda" is one part of the sentence, and "Um Ali" no "um".
            var said = Mother.Replace(Dot.Replace(text, "$1"), "Om ");
            (w, from) = Parts(said);
            var at = 0;
            foreach (var s in Stop.Split(Router.Clean(said))) { if (at > 0) stops.Add(at); at += Keys(s).Count(x => !Fillers.Contains(x)); }
            this.known = known;
            hey = text.TrimStart().StartsWith("hey ", StringComparison.OrdinalIgnoreCase);
            capital = Regex.Matches(text, @"(?<=[\p{L}\p{N}'’][,]?\s+)\p{Lu}\p{Ll}[\p{L}\p{M}]*").Select(m => Text.Fold(m.Value).ToLowerInvariant()).ToHashSet();
        }

        private static readonly Regex Inner = Text.Rx(@"(?<=\b\p{Lu}\p{Ll}*)['’`](?!ll|re|ve)(?=\p{Ll}{2})"), Dot = Text.Rx(@"\b([DdMm]rs?|[Mm]s|[Pp]rof|[Ee]ng|[Ss]t)\."), Mother = Text.Rx(@"\bUmm? (?=\p{Lu})"),
            // Not after "9 a.m." or in "no. 5".
            Stop = Text.Rx(@"(?<=[\p{L}\p{N}]{2})[.!?؟]\s+(?=[\p{Lu}\p{Lo}])|\n");
        private string At(int k) => k >= 0 && k < w.Count ? w[k] : "";
        private bool Ends(int k) => k >= w.Count || from[k] == k;
        private static bool Ar(string word) => word.Length > 0 && word[0] > '\u0600';

        /// <param name="later">Words that came after others: "Sara" alone corrects them, and "and Sara too" goes on.</param>
        public Whom Tell(bool later)
        {
            var (many, anew, open) = (false, false, false);
            // Where the words go on after a chat that is only looked at.
            var seen = -1;
            for (int i = 0; i < w.Count; i++)
            {
                // After the first one the message begins, and only a new order names somebody else: "to come and tell Omar".
                var back = Back.Contains(At(i - 1));
                var lead = back || i == from[i] || Joins.Contains(At(i - 1)) || (Ar(w[i]) && w[i][0] == 'و') || (Softens.Contains(At(i - 1)) && (i - 1 == from[i] || Joins.Contains(At(i - 2))));
                if ((who.Count > 0 || open) && !lead) continue;
                // "Don't call, just text", "Anita not Sunita, tell her", and "لا طرش" is "no, send", where "don't send" is "لا تطرش".
                var not = Not(w, i, from[i]) && At(i - 1) is not ("just" or "only" or "but") && !(At(i - 2) == "not" && Name(i - 1, 1)) && !(who.Count > 0 && At(i - 1) == "لا" && w[i][0] != 'ت');
                if (not || !Mine(i)) continue;
                var count = who.Count;
                // "Tell Fahad the lift works, and Mama that dinner is ready", "قول لفهد ... ولامي ان العشا جاهز".
                if (count > 0 && Next(i) is { } too) { who.Add(too); continue; }
                var told = Order(i, ref many, out var end);
                if (many) return new(who, true, false);
                if (told == false && who.Count == 0 && (w.Skip(i + 1).Take(2).Any(x => x is "him" or "her" || ArHim.IsMatch(x)) || (Ar(w[i]) && ArSuffix.IsMatch(w[i]))) && Subject(i) is { } about) who.Add(about);
                if (told == false && who.Count == 0) open = true;
                if (who.Count > count)
                {
                    if (Rings.Contains(w[i]) || ArRings.IsMatch(w[i]) || (w[i] == "get" && w.Skip(i).Take(6).Contains("phone")))
                        for (int n = count; n < who.Count; n++) who[n] = who[n] with { Rung = true };
                    // "Tell Omar I'm late, no, tell Sara".
                    if (count > 0 && (back || Corrected(from[i]))) { who.RemoveRange(0, count); anew = true; }
                    // "Tell him, no, send it to Omar", but not "tell him no, call Omar".
                    if (open && !(Corrected(from[i]) || (back && i > from[i] && Rather.Contains(At(i - 2))))) return new(new(), false, false);
                    // "Read Omar's chat and tell Sara what he wants": only Sara gets it.
                    if (seen > 0 && who.Count > count && Enumerable.Range(seen, i - seen).All(x => Joins.Contains(w[x]))) who.RemoveRange(0, count);
                    seen = w.Take(i + 1).Skip(Math.Max(from[i], i - 3)).Any(Looks.Contains) ? end : -1;
                    i = Math.Max(i, end - 1);
                }
            }
            // "Hi Omar, the car is ready", also in "reply hi Omar, the car is ready".
            if (who.Count == 0 && Greeted(!open ? 0 : w[0] is "reply" or "answer" or "respond" or "say" or "write" or "رد" or "ردي" or "قول" or "قولي" or "اكتب" ? 1 : w.Count) is { } hello) who.Add(hello);
            if (who.Count > 0)
            {
                Second();
                return new(who, false, anew || (later && w.Count > 0 && (w[0] is "no" or "actually" or "sorry" or "wait" or "not" or "لا" or "اقصد" or "قصدي" || w.Contains("instead") || w.Contains("rather"))));
            }
            return !open && w.Count is > 0 and < 8 ? Alone() : new(who, false, false);
        }

        private static readonly HashSet<string> Looks = Set("open find read check see look show افتح افتحي شوف شوفي اقرا اقري راجع راجعي طالع");
        private static readonly HashSet<string> Rings = Set("call ring phone facetime");
        private static readonly Regex ArRings = Text.Rx("^[وف]?[تا]?(?:تصل|دق|رن)(?:ي|وا)?$");
        private static readonly Regex Greets = Text.Rx("^(?:(?:hi|hello|dear|ya|salam|salaam|marhaba|ahlan|(?:very )?good (?:morning|evening|afternoon|night)|morning|evening|(?:يا )?هلا|مرحبا|اهلا|حياك الله|(?:ال)?سلام عليكم|سلام|(?:صباح|مساء) (?:الخير|النور)|يا)(?: |$))+");
        /// <summary>Whom a text greets by name. "Hi Sara said yes", "good morning Doctor" and "يا رب" greet nobody that we know.</summary>
        private Addressee? Greeted(int at)
        {
            var k = at + Greets.Match(string.Join(' ', w.Skip(at))).Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            // "Hey" in front was taken away as said to the app.
            if ((k == at && !(at == 0 && hey)) || k >= w.Count || One(k, 1, out var end) is not { } one) return null;
            var x = one.Words[0];
            if (Unnamed.Contains(x) || Crowded(x) || KinOf(x) >= 0 || (Ar(x) && !one.Whole && Sees.One(x) is null && !Listed(x) && !(w[k - 1] == "يا" && Ends(end) && !Fond.Contains(x)))) return null;
            return Ends(end) || Ar(x) || Pronouns.Contains(w[end]) || Objects.Contains(w[end]) || w[end] is "are" or "can" or "could" or "will" or "did" or "do" or "have" or "how" or "what" or "where" or "when" or "please" or "thank" or "thanks" ? one : null;
        }

        /// <summary>What anybody is called after "يا".</summary>
        private static readonly HashSet<string> Fond = Set("رب ربي الله حبيبي حبيبتي قلبي عمري روحي حياتي بعدي بعد عيني غالي الغالي الغاليه غاليه عزيزي عزيزتي حلو الحلو حلوه حظي شباب جماعه جماعة ناس عالم هلا مرحبا ريت ليت خوي اخوي اختي خالي عمي دكتور دكتوره استاذ استاذه باشا معلم معلمه حجي شيخ شيخه مدير طويل كابتن فندم");

        /// <summary>One more person gets a message of their own, with the order of the one before.</summary>
        private Addressee? Next(int i)
        {
            if (!Ar(w[i])) return Joins.Contains(At(i - 1)) && (At(i + 1) is "that" or "to" or "not" || (from[i - 1] == i - 1 && Follow.Contains(At(i + 1)))) && (Certain(i) || KinOf(w[i]) >= 0) && Name(i, 1) ? One(i, 1, out _) : null;
            var k = w[i] is "وحق" or "والي" ? i + 1 : w[i].StartsWith("ول", StringComparison.Ordinal) && w[i].Length > 3 ? i : -1;
            return k > 0 && Off(At(k)) is var x && (Sees.One(x) is not null || KinOf(x) >= 0 || Listed(x)) ? ArabicOne(k, w[k], 2, out _) : null;
        }

        /// <summary>The one that the sentence is about before "tell him": "Omar wants to know the price, tell him ...", "I said Anita not Sunita, tell her ...".</summary>
        private Addressee? Subject(int until)
        {
            var k = 0;
            while (k < until && (Starts.Contains(w[k]) || w[k] is "if" or "when" or "once" or "hey" or "well" or "btw" or "yeah" || (w[k] == "i" && At(k + 1) is "said" or "mean" or "meant") || At(k - 1) == "i")) k++;
            if (k >= until || One(k, 2, out var end) is not { } one || end >= until) return null;
            // "Traffic is bad, tell him" is about nobody.
            var sure = one.Whole || KinOf(one.Words[0]) >= 0 || Sees.One(one.Words[0]) is not null || Listed(one.Words[0]) || capital.Contains(w[k]) || At(k - 1) is "said" or "mean" or "meant" || Speaks.Contains(w[end]);
            return sure && !Plain.Contains(one.Words[0]) && !Everyday(one.Words[0]) && !Things.Contains(w[end]) && w[end] != "it" ? one : null;
        }
        private static readonly HashSet<string> Speaks = Set("he she wants wanted asked asks sent said says called calls needs needed wrote texted messaged replied thinks forgot told keeps");

        /// <summary>An order, and not what somebody else does or did: "he told me to call Omar", "I'll text Sara".</summary>
        private bool Mine(int i) => At(i - 1) switch
        {
            _ when i == from[i] || w[i] is "chat" or "conversation" => true,
            "i" or "he" or "she" or "they" or "we" or "who" or "ll" or "did" or "does" or "will" or "would" or "ve" or "s" or "d" or "a" or "an" or "the" or "his" or "their" or "last" or "this" => false,
            "you" => At(i - 2) is "can" or "could" or "will" or "would" or "if" or "want" or "need" or "please" or "don" or "t",
            "to" => At(i - 2) is "want" or "need" or "like" or "you" or "forget" or "try" or "have" or "got" or "love" or "able" && !(who.Count > 0),
            "انا" or "هو" or "هي" or "هم" or "احنا" => false,
            _ => true,
        };

        /// <summary>The order at this word names somebody (true), or speaks to somebody without a name (false). Null: it is none.</summary>
        private bool? Order(int i, ref bool many, out int end)
        {
            end = i + 1;
            var v = w[i];
            var k = i + 1;
            if (Ar(v)) return Arabic(i, ref many, out end);
            if (v == "let") return w.FindIndex(i, x => x == "know") is var at && at > i + 1 && at <= i + 6 ? Take(k, 2, ref many, out end) : null;
            if (v is "message" or "messages" or "reply" or "replies" or "answer" or "email" or "text" or "note" or "chat" or "conversation" or "dm" or "call" && Things.Contains(At(i - 1)) || v is "chat" or "conversation" or "dms")
            {
                // "Open the chat with Omar", "a message for Omar".
                if (At(k) is "with" or "for" or "to") return Take(k + 1, 1, ref many, out end) is true ? true : null;
                return null;
            }
            // "In Omar's chat say hi", but not "copy it from Omar's chat".
            if (At(k) == "s" && At(k + 1) is "chat" or "dm" or "dms" or "conversation" or "inbox" && Name(i, 1))
            {
                var two = With.Contains(At(i - 1)) || (i > 0 && capital.Contains(At(i - 1)) && Name(i - 1, 1));
                if (At(two ? i - 2 : i - 1) == "from") return null;
                end = k + 2;
                who.Add(two ? new(new[] { w[i - 1], v }, With.Contains(w[i - 1]), w[i - 1] + " " + v) : new(new[] { v }, false, v));
                return true;
            }
            // "Check with Omar if", "get hold of Omar", "get in touch with Omar", "reach out to Omar", "get Omar on the phone".
            if (v is "check" or "confirm" or "catch") return At(k) is "with" or "up" && At(k) == "with" | At(k + 1) == "with" ? Take(At(k) == "with" ? k + 1 : k + 2, 2, ref many, out end) : null;
            if (v is "get" or "reach" && w.Skip(k).Take(4).ToList() is var on && (on.IndexOf("hold") is >= 0 and < 2 and var h && At(k + h + 1) == "of" ? k + h + 2 : on.IndexOf("touch") is 1 && on[^1] == "with" | At(k + 2) == "with" ? k + 3 : on.Count > 1 && on[0] == "out" && on[1] == "to" ? k + 2 : v == "reach" || (At(k + 1) == "on" && At(k + 2) is "the" && At(k + 3) is "phone" or "line") ? k : -1) is >= 0 and var reach) return Take(reach, 2, ref many, out end);
            if (v is "open" or "find" or "to" or "for" && (v is "open" or "find" || At(i - 1) is "go" or "search" or "look" || At(i - 2) is "go") && Name(k, 1) && Enumerable.Range(k + 1, 3).Any(x => At(x) is "and" && (At(x + 1) == "let" || ToOne.Contains(At(x + 1)) || ToOneOrText.Contains(At(x + 1)) || Carries.Contains(At(x + 1)))))
                return Take(k, 1, ref many, out end) is true ? true : null;
            var (one, text, carries) = (ToOne.Contains(v), ToOneOrText.Contains(v), Carries.Contains(v));
            if (!(one || text || carries)) return null;
            if (At(k) == "back") k++;
            else if (v == "get") return null;
            // "Tell that to Omar".
            if (one && At(k) is "that" or "it" or "this" && At(k + 1) == "to") k += 2;
            if (one) return Take(k, 3, ref many, out end);
            // "Reply to Omar", "write to him", "talk with Omar".
            if (At(k) is "to" or "with" && !Ends(k)) return Take(k + 1, 2, ref many, out end) ?? (v is "reply" or "respond" or "write" ? false : null);
            if (text && v is "answer" or "reply" or "respond" && Plenty(k, out _)) { many = true; return null; }
            var direct = Ends(k) || TextFirst.Contains(v) || (v == "write" && At(k + 1) is "is" or "was" or "will" or "can" or "has") ? null : Take(k, text ? 1 : 0, ref many, out end);
            if (direct is not null && !(direct == false && carries && At(k) is "it" or "this" or "that" or "these" or "those" or "them")) return direct;
            if (carries)
            {
                // "Reply that I'll send it to Fahad": the text begins at once, and who is in it does not get it.
                if (v is "reply" or "respond" or "answer" && Marks.Contains(At(k))) return false;
                for (int j = k, part = k; j + 1 < w.Count; j++)
                {
                    if (w[j - 1] == "to" && j > k) part = j;
                    if (j > k && Marks.Contains(w[j]) && w[j] is not "say" && !w.Skip(j).Contains("to") || (Joins.Contains(w[j]) && (ToOne.Contains(At(j + 1)) || SendVerbs.Contains(At(j + 1))))) break;
                    // "Prepare answers on respond for the open chats".
                    if (w[j] == "for" && w.Skip(i).Take(j - i).Any(Texts.Contains) && Plenty(j + 1, out _)) { many = true; return null; }
                    if (!(w[j] == "to" || (w[j] == "with" && v == "share") || (w[j] == "for" && (Written.Contains(At(j - 1)) || Texts.Contains(At(j - 1))))) || Ends(j + 1)) continue;
                    // What follows a full stop is the text, "Flights Dubai to Aqaba", but for a name we know and "Send it. To Omar".
                    if (!stops.Contains(j) && stops.Any(x => x > i && x < j) && !Listed(At(j + 1)) && Sees.One(At(j + 1)) is null) continue;
                    // "Say I'm on my way to Omar" can also name a place.
                    var clause = w.Skip(k).Take(j - k).Any(Clause.Contains);
                    if (Motion.Contains(At(j - 1)) && !Listed(At(j + 1))) continue;
                    // "Say I gave the keys to Fahad".
                    if (clause && w.Skip(part).Take(j - part).Any(x => Gives.IsMatch(x))) continue;
                    if (Take(j + 1, clause ? 0 : 1, ref many, out end) is { } to) return to;
                    if (many) return null;
                }
            }
            // "Reply and tell Omar": it is for him.
            return v is "reply" or "respond" or "answer" && !Joins.Contains(At(k)) ? false : null;
        }

        /// <summary>Whoever stands at this word, and those after "and". False: "him" or "the customer". Null: nobody.</summary>
        /// <param name="sure">2: only a person can stand here. 1: a thing or a text can, too. 0: most likely a thing.</param>
        private bool? Take(int k, int sure, ref bool many, out int end)
        {
            end = k;
            if (k >= w.Count) return null;
            // "Reply to the last message from Omar".
            if (w[k] is "the" or "that" or "his" or "her" && Enumerable.Range(k + 1, 4).FirstOrDefault(x => At(x) == "from" && (Written.Contains(At(x - 1)) || At(x - 1) is "messages" or "question" or "note" or "one")) is > 0 and var by && One(by + 1, 1, out _) is not null) (k, sure) = (by + 1, 1);
            if (!Group(k) && Plenty(k, out _) && (sure > 0 || Crowds.Contains(w[k]) || w[k] is "the" or "all" or "every")) { many = true; return null; }
            if (One(k, sure, out end) is not { } first) return Pronouns.Contains(w[k]) || w[k] is "his" or "her" or "their" || (w[k] is "the" or "my" && Unnamed.Contains(At(k + 1)) && sure > 0) || (sure >= 2 && Nobody.Contains(w[k])) || w[k].All(char.IsDigit) || (sure > 0 && App(w[k])) ? false : null;
            var found = new List<Addressee> { first };
            for (; end < w.Count; )
            {
                var j = end;
                if (At(j) is "first" or "too" or "also" or "now" or "please" or "اول" or "اولا" or "بالاول") j++;
                // "Tell Omar, no, Sara", "to Omar, I mean Sara", "to Sara, not Omar".
                var (no, not) = (j, false);
                while (Rather.Contains(At(no)) && no < j + 4) not |= At(no++) is "not" or "مو" or "مش";
                if (no > j)
                {
                    var to = At(no) is "to" or "for" or "حق" ? no + 1 : no;
                    if (Certain(to) && One(to, 2, out var e) is { } other)
                    {
                        if (!not) found = new() { other };
                        end = e; continue;
                    }
                    break;
                }
                if (At(j).StartsWith('و') && Crowded(At(j))) { many = true; return null; }
                var and = At(j) is "and" or "or" or "then" or "plus" or "but" or "ثم" or "بعدين" or "وبعدين" or "وبعدها";
                while (At(j) is "and" or "or" or "then" or "plus" or "also" or "but" or "ثم" or "بعدين" or "وبعدين" or "وبعدها" or "to" or "after" or "that" && j < end + 5) j++;
                if (!and && from[j < w.Count ? j : end] != j) break;
                if (j >= w.Count) break;
                if (and && Plenty(j, out var over) && (Ends(over) || At(over) is "too" or "also" or "after" or "later" or "that")) { many = true; return null; }
                // Another order is read on its own.
                if (Pronouns.Contains(w[j]) || (ToOne.Contains(w[j]) || ToOneOrText.Contains(w[j]) || Carries.Contains(w[j])) && !capital.Contains(w[j])) break;
                if (One(j, and ? 1 : 0, out var next) is not { } more) break;
                found.Add(more); end = next;
            }
            // The Arabic "and" is written onto the name.
            who.AddRange(found);
            return true;
        }

        /// <summary>"All the open chats", "the others", "everybody but Omar".</summary>
        private bool Plenty(int k, out int over)
        {
            over = k;
            while (over < w.Count && over < k + 5 && (Each.Contains(w[over]) && !(Crowds.Contains(w[over]) && !Each.Contains(At(over + 1)) && !Crowded(At(over + 1))) || w[over].All(char.IsDigit))) over++;
            if (At(over) is "them" or "you" && w.Skip(k).Take(over - k).Any(x => x is "all" or "each" or "every")) return true;
            return Crowded(At(over++)) && !(w[over - 1] is "all" && Plain.Contains(At(over)));
        }
        private static bool Crowded(string word) => word is not ("both" or "them" or "boss" or "manager" or "doctor" or "nurse" or "channel") && word.Length > 0 && (Crowds.Contains(word) || (word.Length > 3 && Crowds.Contains(Regex.Replace(word, "^و?(?:لل|ال|بال|ل)", ""))));

        /// <summary>One person at this word.</summary>
        private Addressee? One(int k, int sure, out int end)
        {
            end = k;
            var x = At(k);
            if (Unnamed.Contains(x) && !Ends(k + 1) && !Ar(x) && capital.Contains(w[k + 1])) return One(k + 1, 1, out end);
            if (x.Length == 0 || Ar(x)) return x.Length == 0 ? null : ArabicOne(k, x, sure, out end);
            if (x == "abu" && At(k + 1) == "dhabi") return null;
            if (x is "my" or "our" or "the" or "his" or "her" or "their")
            {
                var n = k + 1;
                while (At(n) is "old" or "little" or "big" or "dear" or "best" or "good" or "older" or "younger" or "new" && !Ends(n + 1)) n++;
                var noun = At(n);
                // "The customer Omar" has a name, and "the customer" none.
                if (Unnamed.Contains(noun) && !Ends(n + 1) && Name(n + 1, 1) && (capital.Contains(w[n + 1]) || Listed(w[n + 1]))) return One(n + 1, 1, out end);
                var next = Ends(n + 1) ? "" : At(n + 1);
                if (Ends(n) || Unnamed.Contains(noun) || Pronouns.Contains(noun) || Crowded(noun)) return null;
                // "Ask her for the address", "tell her mom is on the way", "ask her sister's name": "her" is the one who gets it.
                if (x == "her" && (KinOf(noun) < 0 || Does.Contains(next) || next == "s")) return null;
                // "Tell her Doctor Sami cancelled", "tell her uncle Jaber called".
                if (x == "her" && next.Length > 0 && Name(n + 1, 1) && !Ends(n + 2) && (KinOf(noun) >= Title ? !Goes(n + 2) : Does.Contains(w[n + 2]))) return null;
                var given = At(k - 1) is "to" or "with" or "for";
                // "Send my wife photos", but not "send the manager report" and "send the doctor's report".
                if (sure == 0 && !given && !(Given(n + 1) && !Later(n + 1))) return null;
                // "Text the driver is here".
                if (sure == 1 && (next == "s" ? !Theirs(n + 2) : !given && Does.Contains(next))) return null;
                // "Text the address", "ask the delivery time".
                if (KinOf(noun) < 0 && ((sure < 2 && !given) || Unnamed.Contains(next))) return null;
                // "My friend Omar", but not "the driver Omar is waiting for".
                if (KinOf(noun) >= 0 && !Ends(n + 1) && Name(n + 1, 1) && !Does.Contains(At(n + 2)) && (capital.Contains(next) || Listed(next) || (sure > 0 && Follow.Contains(At(n + 2)))) && One(n + 1, 1, out end) is { } named) return named with { Before = noun };
                end = n + 1;
                // "Reply to the offer".
                return new(new[] { noun }, false, noun, Vague: KinOf(noun) < 0 && next != "that" && At(k - 1) == "to" && At(k - 2) is "reply" or "respond" or "answer");
            }
            // "Omar's wife" is not Omar, but the answer to "Omar's message" goes to him.
            if (At(k + 1) == "s" && !Ends(k + 1) && k + 2 < w.Count && !Clause.Contains(At(k + 2)))
            {
                if (KinOf(At(k + 2)) >= 0) { end = k + 3; return new(new[] { x, w[k + 2] }, true, $"{x}'s {w[k + 2]}"); }
                if (sure == 0 || !Theirs(k + 2)) return null;
                end = k + 3; return Name(k, sure) ? new(new[] { x }, false, x) : null;
            }
            if (With.Contains(x) && !Ends(k + 1) && !Nobody.Contains(At(k + 1))) { end = k + 2; return new(new[] { x, w[k + 1] }, true, x + " " + w[k + 1]); }
            if (KinOf(x) is >= 0 and var kin && !Ends(k + 1) && (kin >= Title || Certain(k + 1)) && Name(k + 1, 1) && One(k + 1, 1, out end) is { } who) return who with { Before = x, Shown = x + " " + who.Shown };
            if (!Name(k, sure)) return null;
            end = k + 1;
            if (!Sure(x)) return new(new[] { x }, false, x, Vague: KinOf(x) < 0);
            // "Omar Al Rashid", "Omar bin Salem".
            if (!Ends(end) && w[end] is "al" or "el" or "bin" or "bint" or "ibn" && !Ends(end + 1) && (capital.Contains(w[end + 1]) || Listed(w[end + 1])) && !(!Ends(end + 2) && Does.Contains(w[end + 2]))) { end += 2; return new(new[] { x, w[end - 1] }, false, $"{x} {w[end - 2]} {w[end - 1]}"); }
            // "Tell Omar Khalid that", but "tell Omar Khalid is late" is for Omar.
            if (!Ends(end) && !Everyday(w[end]) && !Plain.Contains(w[end]) && !Sayings.Contains(w[end]) && !App(w[end]) && (capital.Contains(w[end]) || Listed(w[end])) && Goes(end + 1)) return new(new[] { x, w[end++] }, false, x + " " + w[end - 1]);
            return new(new[] { x }, false, x);
        }

        /// <summary>A name is over before this word: what they get or hear begins, or nothing follows.</summary>
        private bool Goes(int k) => Ends(k) || Follow.Contains(w[k]) || Pronouns.Contains(w[k]) || Objects.Contains(w[k]);

        /// <summary>It can only be a name. "Tell reception", "قول للسباك" and "قول لجارتي" may mean any chat.</summary>
        private bool Sure(string x) => KinOf(x) < 0 && (Listed(x) || Sees.One(x) is not null || (Ar(x) ? !x.StartsWith("ال", StringComparison.Ordinal) && !x.EndsWith("تي", StringComparison.Ordinal) : capital.Contains(x)));

        /// <summary>A name stands here.</summary>
        private bool Name(int k, int sure)
        {
            var x = At(k);
            if (x.Length < 2 || char.IsDigit(x[0]) || Pronouns.Contains(x) || App(x) || Nobody.Contains(x) || Unnamed.Contains(x) && !capital.Contains(x)) return false;
            if (sure >= 2) return !(Crowds.Contains(x) || Each.Contains(x) || x is "god" or "goodness" or "heaven" or "yourself" or "everyone" or "everybody" or "no" or "yes" or "thanks" or "so");
            // Months that are names as well: "send it to June", "text Jan I'm late", but not "from Dec to Jan".
            if (x is "jan" or "april" or "june" && capital.Contains(x) && (At(k - 1) == "to" ? !Plain.Contains(At(k - 2)) : At(k + 1) is "i" or "that" or "we")) return true;
            if (Everyday(x) || Plain.Contains(x)) return false;
            if (Listed(x)) return !(sure < 2 && Answers(k) && Does.Contains(At(k + 1)));
            if (Sayings.Contains(x) || Adverb.IsMatch(x)) return false;
            var (after, next) = (At(k - 1), Ends(k + 1) ? "" : At(k + 1));
            var known = capital.Contains(x) && Sees.One(x) is not null && !Both.Contains(x);
            if (Answers(k))
                // What to answer stands here far more often than whom: "reply Sounds good", "answer Omar is coming", but "answer Priya that" and "answer Priya".
                return known ? !Does.Contains(next) : capital.Contains(x) && (next is "that" or "about" or "to" or "saying" || (next is "on" or "in" or "via" && App(At(k + 2))) || (after == "answer" && next.Length == 0 && !Both.Contains(x)));
            if (capital.Contains(x) && sure == 1) return !(Does.Contains(next) && Direct(k)) && !(x.EndsWith("ing", StringComparison.Ordinal) && !known) && !(Both.Contains(x) && next.Length == 0 && Direct(k));
            if (capital.Contains(x) && (known || after is "to" or "with" or "for")) return true;
            // "Send Priya the file", "send Rajesh Kumar the invoice", but "send Merry Christmas to Sara" and "send Toyota invoice".
            if (capital.Contains(x)) return (Given(k + 1) || (capital.Contains(next) && Given(k + 2))) && !Later(k + 1);
            // Speech that writes names with a capital would have done so here, but for a name that it did not know: "text mays that I'm late".
            var follows = Ends(k + 1) || Follow.Contains(At(k + 1));
            return sure == 1 ? !x.EndsWith("ing", StringComparison.Ordinal) && (follows || capital.Count == 0) : At(k + 1) is "the" or "a" or "my" or "this" or "that" or "it" or "our" or "i";
        }

        /// <summary>The word stands right after "answer", "reply" or "respond".</summary>
        private bool Answers(int k) => At(k - 1) is "answer" or "reply" or "respond";
        /// <summary>It stands right after its verb, and not after "to".</summary>
        private bool Direct(int k) => ToOneOrText.Contains(At(k - 1)) || Carries.Contains(At(k - 1));
        /// <summary>What somebody gets begins here: "the address", "my number", "50 dinars", "photos".</summary>
        private bool Given(int k) => !Ends(k) && (Objects.Contains(w[k]) && w[k] is not ("them" or "it") || w[k] is "that" or "some" or "one" or "all" or "another" || char.IsDigit(w[k][0]) || Goods.Contains(w[k]));
        /// <summary>Somebody else gets it, further on, and nothing with "the" stands between: "send Toyota photos to Fahad".</summary>
        private bool Later(int k) => !Objects.Contains(At(k)) && Enumerable.Range(k, Math.Max(0, w.Count - k - 1)).TakeWhile(j => !Ends(j)).Any(j => w[j] == "to" && One(j + 1, 1, out _) is not null);
        /// <summary>"Omar's message": the answer to it goes to him.</summary>
        private bool Theirs(int k) => Written.Contains(At(k)) || At(k) is "messages" or "question" or "questions" or "chat" or "request" or "last" or "voice" or "story" or "review";

        /// <summary>A name beyond doubt, so it can take the place of another one.</summary>
        private bool Certain(int k) => At(k) is var x && x.Length > 1 && !Everyday(x) && !Plain.Contains(x) && !Clause.Contains(x) && (capital.Contains(x) && !(At(k + 1) is "is" or "will" or "can" or "has" or "was" or "s" or "said" or "won" or "isn" or "didn") || Listed(x) || Sees.One(Plainly(x)) is not null || (Ends(k + 1) && At(k - 1) is "mean" or "meant" or "اقصد" or "قصدي"));
        private static string Plainly(string x) => Ar(x) && x.Length > 3 && x[0] is 'ل' or 'و' && Sees.One(x) is null ? x[1..] : x;

        /// <summary>It is one of the names on the list, or sounds like it.</summary>
        private bool Listed(string x) => x.Length > 2 && known.Any(n => Sees.Alike(x, n));

        private static bool App(string x) => x is "siri" or "alexa" or "google" or "chatgpt" or "gpt" or "claude" or "gemini" or "copilot" or "grok" or "perplexity" or "deepseek" or "onyx" or Site || Sites.Name(x) is not null;

        // ---- Arabic ----------------------------------------------------------------------------------------------

        private bool? Arabic(int i, ref bool many, out int end)
        {
            end = i + 1;
            var (v, k) = (w[i], i + 1);
            if (v is "شات" or "محادثه" or "محادثة" or "دردشه" && !ArSuffix.IsMatch(At(i - 1)) && At(i - 1) is not ("من" or "هذا" or "هذي")) return !Ends(k) && TakeArabic(At(k) is "مع" or "حق" ? k + 1 : k, At(k) is "مع" or "حق" ? 2 : 1, ref many, out end) is true ? true : null;
            if (ArLet.IsMatch(v)) return ArKnows.IsMatch(At(i + 2)) || ArKnows.IsMatch(At(i + 3)) ? TakeArabic(k, 2, ref many, out end) : null;
            var (say, tell, on, carry) = (ArSay.IsMatch(v), ArTell.IsMatch(v), ArOn.IsMatch(v), ArCarry.IsMatch(v));
            if (!(say || tell || on || carry)) return null;
            // "حق عمر", "لعمر", "على عمر", "الى عمر".
            // "خبر علي" is Ali, and "اشكرها على الهدية" thanks her.
            int? Receiver(int j) => At(j) is "حق" or "الي" or "مع" && !Ends(j + 1) ? j + 1 : At(j) == "علي" && !Ends(j + 1) && (on || carry) ? j + 1 : ToSomebody(At(j)) && !NoReceiver.Contains(At(j)) && !ArHim.IsMatch(At(j)) ? j : null;
            if (!Ends(k) && Receiver(k) is { } at) return TakeArabic(at, 2, ref many, out end) ?? false;
            if (ArHim.IsMatch(At(k)) && !Ends(k)) return false;
            // "خبره", "قولها".
            if ((say || tell) && ArSuffix.IsMatch(v)) return false;
            if (on && !Ends(k) && w[k][0] == 'ب' && w[k].Length > 3 && (Sees.One(w[k][1..]) is not null || Listed(w[k][1..]) || v.EndsWith("تصل", StringComparison.Ordinal))) { who.Add(new(new[] { w[k][1..] }, false, w[k][1..])); end = k + 1; return true; }
            if (on) return Ends(k) || !(Listed(w[k]) || Sees.One(w[k]) is not null) ? (v.EndsWith("رد", StringComparison.Ordinal) ? false : null) : TakeArabic(k, 1, ref many, out end);
            // "جاوب بالعربي", "جاوب باختصار".
            if (tell && !Ends(k) && w[k][0] == 'ب' && Sees.One(w[k]) is null && !Listed(w[k]) && (v.EndsWith("جاوب", StringComparison.Ordinal) || w[k].StartsWith("بال", StringComparison.Ordinal) || w[k] is "بسرعه" or "باختصار" or "بادب")) return false;
            if (tell) return Ends(k) ? null : TakeArabic(k, 2, ref many, out end);
            // "قول هالكلام حق عمر".
            if (say && Enumerable.Range(k + 1, 2).FirstOrDefault(x => !Ends(x) && At(x) == "حق") is > 0 and var far) return TakeArabic(far + 1, 2, ref many, out end) ?? false;
            if (say) return Ends(k) ? null : Listed(w[k]) ? TakeArabic(k, 1, ref many, out end) : false;
            if (v.EndsWith("له", StringComparison.Ordinal) || v.EndsWith("لها", StringComparison.Ordinal) || v.EndsWith("لهم", StringComparison.Ordinal)) return false;
            // "عط عمر خبر".
            if (At(k + 1) == "خبر" && !Ends(k)) return TakeArabic(k, 2, ref many, out end);
            for (int j = k; j < w.Count && !(j > k && from[j] == j && !ToSomebody(w[j]) && w[j] != "حق"); j++)
            {
                if (Marks.Contains(w[j]) && w[j] is not ("ان" or "اني") || (j > k && w[j][0] == 'و' && (ArSay.IsMatch(w[j]) || ArTell.IsMatch(w[j]) || ArCarry.IsMatch(w[j])))) break;
                if (ArHim.IsMatch(w[j]) && w[j][0] == 'ل') return false;
                // "جهز الردود على المحادثات المفتوحة".
                if (At(j) == "علي" && Plenty(j + 1, out _)) { many = true; return null; }
                if (Receiver(j) is not { } to || At(j) == "علي" && !(Listed(At(to)) || Sees.One(At(to)) is not null) || At(j) is "مع") continue;
                if (Motion.Contains(At(j - 1)) && !Listed(Plainly(At(to)))) continue;
                // "اكتب اني برسل الملف لفهد".
                if (w.Skip(k).Take(j - k).Any(x => Gives.IsMatch(x))) continue;
                return TakeArabic(to, 1, ref many, out end);
            }
            return null;
        }

        private bool? TakeArabic(int k, int sure, ref bool many, out int end)
        {
            // "رد على رسالة عمر".
            if (At(k) is "رساله" or "مسج" or "ايميل" or "سوال" or "شات" or "محادثه" or "رسالت" && !Ends(k + 1) && !ArNobody.Contains(At(k + 1))) (k, sure) = (k + 1, 1);
            return Take(k, sure, ref many, out end);
        }

        private Addressee? ArabicOne(int k, string word, int sure, out int end)
        {
            end = k;
            // "To" and "and" are written onto the word: "لعمر", "وعمر", "للمدير".
            // After "to" the first letter belongs to the name: "حق لطيفه".
            var x = At(k - 1) is "حق" or "الي" or "علي" or "مع" ? word : Off(word);
            if (Unnamed.Contains(x.StartsWith("ال", StringComparison.Ordinal) ? x[2..] : x) && !Ends(k + 1) && (Sees.One(w[k + 1]) is not null || Listed(w[k + 1]))) return ArabicOne(k + 1, w[k + 1], sure, out end);
            // "قروب الصيدليه".
            if (Group(k)) { end = k + 2; return new(new[] { w[k + 1] }, true, x + " " + w[k + 1]); }
            // "On" and Ali are written the same.
            if (With.Contains(x) && !Ends(k + 1) && (Parents.Contains(x) || KinOf(w[k + 1]) >= 0 || Sees.One(w[k + 1]) is not null || Listed(w[k + 1]))) { end = k + 2; return new(new[] { x, w[k + 1] }, true, x + " " + w[k + 1]); }
            if (x.Length < 2 || (ArNobody.Contains(x) && !(x == "علي" && (sure >= 2 || word != x)) && !(x == "هلا" && (At(k - 1) is "حق" or "الي" || word != x))) || ArHim.IsMatch(x) || Unnamed.Contains(x) || (x.StartsWith("ال", StringComparison.Ordinal) && (Unnamed.Contains(x[2..]) || Crowded(x) || x.Length < 5)) || Times.Contains(x) || App(x)) return null;
            if (sure < 2 && word[0] != 'ل' && !(Listed(x) || Sees.One(x) is not null || KinOf(x) >= 0 || With.Contains(x))) { if (sure == 0 || Everyday(x) || x.StartsWith("ال", StringComparison.Ordinal)) return null; }
            end = k + 1;
            var next = Ends(end) ? "" : w[end];
            if (With.Contains(x) && next.Length > 0) { end++; return new(new[] { x, next }, true, x + " " + next); }
            // "قول للدكتور يكلمني" has no name.
            if (KinOf(x) >= 0 && next.Length > 0 && !ArNobody.Contains(next) && !Follow.Contains(next) && (Sees.One(next) is not null || Listed(next)) && ArabicOne(k + 1, next, sure, out var last) is { } who) { end = last; return who with { Before = x, Shown = x + " " + who.Shown }; }
            // "Tell the plumber", whoever that is.
            if (!Sure(x)) return new(new[] { x }, false, x, Vague: KinOf(x) < 0 && !(sure >= 2 && x.StartsWith("ال", StringComparison.Ordinal)));
            if (next.Length > 0 && (Sees.One(next) is not null || (next[0] != 'و' && Listed(next))) && KinOf(x) < 0 && (Ends(end + 1) || Follow.Contains(At(end + 1)))) { end++; return new(new[] { x, next }, false, x + " " + next); }
            // "محمد جابر الفاتوره", "فهد العنزي ان".
            var third = Ends(end + 1) ? "" : At(end + 1);
            if (next.Length > 0 && next != "علي" && Sees.One(next) is not null && KinOf(x) < 0 && third.Length > 3 && third.StartsWith("ال", StringComparison.Ordinal) && third != "اللي" && !Times.Contains(third)) { end++; return new(new[] { x, next }, false, x + " " + next); }
            if (next.Length > 4 && next.StartsWith("ال", StringComparison.Ordinal) && !Times.Contains(next) && !ArNobody.Contains(next) && KinOf(x) < 0 && third is "ان" or "اني" or "انه" or "انها" or "اننا" or "انك" or "بان") { end++; return new(new[] { x, Stem(next) }, false, x + " " + next); }
            // More names follow with "و": "لسارة وعمر".
            return new(new[] { x }, false, x);
        }

        /// <summary>A group by its name: "لقروب الشباب".</summary>
        private bool Group(int k) => Ar(At(k)) && Off(w[k]) is "قروب" or "كروب" or "جروب" or "مجموعه" && !Ends(k + 1) && !ArNobody.Contains(w[k + 1]) && w[k + 1].StartsWith("ال", StringComparison.Ordinal);

        private static string Stem(string word) => word.Length > 4 && word.StartsWith("ال", StringComparison.Ordinal) ? word[2..] : word;

        /// <summary>"لعمر" is Omar, "ليلى" is Layla, and "للمدير" the manager.</summary>
        private string Off(string word)
        {
            if (Sees.One(word) is not null) return word;
            if (word.Length > 3 && word[0] == 'و' && (word[1] == 'ل' || Sees.One(word[1..]) is not null || Listed(word[1..]))) return Off(word[1..]);
            if (!ToSomebody(word) || word.Length < 3) return word;
            return word[1] == 'ل' && Sees.One(word[1..]) is null ? "ال" + word[2..] : word[1..];
        }

        /// <summary>The names of a second person written with "و": they stand right after the first one.</summary>
        private void Second()
        {
            for (int k = 1; k < w.Count; k++)
            {
                if (from[k] == k || w[k].Length < 4 || w[k][0] != 'و' || Sees.One(w[k]) is not null) continue;
                var x = Off(w[k]);
                if (x == w[k] || !who.Any(n => n.Words[^1] == Off(w[k - 1]))) continue;
                who.Add(new(new[] { x }, false, x));
            }
        }

        // ---- a name alone ----------------------------------------------------------------------------------------

        private static readonly HashSet<string> Ahead = Set("no yes yeah ok okay i mean meant actually sorry wait and also to for the one called not it s is مو مش لا اي نعم اقصد قصدي حق الي وبعد بعد");
        private static readonly HashSet<string> Behind = Set("too also instead please one not اول بعد بدال");

        /// <summary>"Mazen", "no, to Sara", "also to Khaled", "Omar Khalid", "لا، سارة": an answer or an addition that is a name and no more.</summary>
        private Whom Alone()
        {
            var k = 0;
            var lead = new List<string>();
            var ends = from.ToHashSet();
            while (k < w.Count && Ahead.Contains(w[k])) lead.Add(w[k++]);
            // "Not Omar, Sara", and "not Omar" alone names nobody.
            if (lead.Count > 0 && lead[^1] is "not" or "مو" or "مش")
            {
                if (k + 1 >= w.Count) return new(who, false, false);
                // What stands there instead is the name, as after "I mean".
                if (from[k + 1] == k + 1 || Certain(k + 1) || (k + 2 == w.Count && !Behind.Contains(w[k + 1]) && !Plain.Contains(w[k + 1]))) { k++; lead.Add("mean"); }
            }
            var many = false;
            if (k >= w.Count || Nobody.Contains(w[k]) || Everyday(w[k]) && !Listed(w[k]) || Plain.Contains(w[k]) && !Listed(w[k])) return new(who, k < w.Count && Plenty(k, out _) && lead.Count > 0, false);
            // "Urgent", "mute", "no hurry": a word alone is a name only when it is one, or stands where one does.
            if (!lead.Any(x => x is "to" or "for" or "mean" or "meant" or "called" or "حق" or "الي" or "اقصد" or "قصدي") && !capital.Contains(w[k]) && !Listed(Plainly(w[k])) && Sees.One(Plainly(w[k])) is null) return new(who, false, false);
            if (Take(k, 1, ref many, out var end) is not true) return new(who, many, false);
            Second();
            while (end < w.Count && (Behind.Contains(w[end]) || At(end - 1) == "not")) end++;
            // More follows, so it is a sentence of its own: "Omar is late".
            if (end < w.Count) { who.Clear(); return new(who, false, false); }
            return new(who, false, !lead.Contains("also") && !lead.Contains("and") && !w.Contains("too") && !w.Contains("also") && !lead.Contains("بعد") && !lead.Contains("وبعد"));
        }

        /// <summary>The part before this one only takes back: "no", "I mean", "sorry".</summary>
        private bool Corrected(int start)
        {
            if (start < w.Count && w[start] is "no" or "actually" or "لا" or "اقصد" or "قصدي" && !Ends(start + 1)) return true;
            if (start == 0) return false;
            var p = from[start - 1];
            return Enumerable.Range(p, start - p).All(j => Rather.Contains(w[j]));
        }
    }

    private static readonly HashSet<string> ArNobody = Set("انا انت انتي انتو هو هي هم احنا اللي هذا هذي هذه هاي هاذا ذاك ذيك الحين الان اليوم بكره باجر امس عن ان اني انه انها اننا انك لو اذا شي شيء كل اي وين شنو ليش متي كيف شلون منو بس فقط لا نعم اوكي تمام مع في من الي علي حق بعد قبل عند لي لك لنا رقم صوره صور ملف الملف الصوره الصور موقع الموقع لوكيشن السلام سلام مرحبا هلا شكرا صباح مساء تصبح "
        // "الخميس" is Thursday, and "خميس" a man.
        + "السبت الاحد الاثنين الثلاثاء الثلاثا الاربعاء الاربعا الخميس الجمعه يناير فبراير مارس ابريل مايو يونيو يوليو اغسطس سبتمبر اكتوبر نوفمبر ديسمبر رمضان العيد "
        + "الكويت السالميه حولي الجهراء الجهرا الفحيحيل الفروانيه المنقف الفنطاس الجابريه مشرف الشويخ الرميثيه دبي الشارقه عجمان ابوظبي الدوحه قطر الرياض جده الدمام الخبر البحرين المنامه عمان مسقط القاهره مصر بيروت لبنان اسطنبول لندن");
}
