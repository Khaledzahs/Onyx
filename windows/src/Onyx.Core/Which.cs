using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Where the owner's words go while jobs run: all jobs stop, one stops, all that send stop (<see cref="Which.Sends"/>), a quick command, a repeat, the job they name, the one spoken to last, the open question, or a new job.</summary>
public enum Goes { StopAll, StopOne, StopSends, Quick, Repeat, Job, Last, Answer, New }

/// <summary>A job as the owner and the AI know it.</summary>
/// <param name="Label">What the pill calls it, such as "Sheet".</param>
/// <param name="Words">The request.</param>
/// <param name="Place">The window or chat it works in.</param>
/// <param name="Contacts">Whom it writes to.</param>
/// <param name="Done">It ended a short time ago (<see cref="Limits.DoneMs"/>), and its window is still there.</param>
/// <param name="Gone">Done, and the owner has asked for other things since: "him", "it" and "send it" are not about it any more, only its name is.</param>
public sealed record Running(int Number, string Label, string Words, string Place, IReadOnlyList<string> Contacts, bool Done, bool Gone = false);

/// <summary>Which job the words are for, as far as rules can tell. The AI corrects it with join and apart.</summary>
public static class Which
{
    // Every pattern below reads words from Say: lower case, no punctuation ("what's" is "what s"), Arabic spelled one way.

    /// <summary>What a job is called, and the words that name it.</summary>
    private static readonly (string Label, string Nouns, Regex Is)[] Kinds = new (string Label, string Nouns)[]
    {
        ("Sheet", "sheets?|spreadsheets?|excel|table|شيت|جدول|اكسل"), ("YouTube", "youtube|يوتيوب"), ("Spotify", "spotify|سبوتيفاي"),
        (Music, "music|songs?|playlist|playing|موسيقي|اغنيه|اغاني|aghani"), (Video, "videos?|movie|فيديو|فيلم"), (Respond, "respond(?! to)|chats|conversations|رسبوند|ريسبوند|محادثات|شاتات"),
        ("Email", "e ?mails?|mail|gmail|outlook|ايميلا?ت?|بريد"), ("Document", "document|word (?:doc|file)|مستند"), ("Slides", "slides|presentation|powerpoint"),
        ("Picture", "pictures?|images?|photos?|صوره|صور"), ("Calendar", "calendar|تقويم"), ("Discord", "discord|ديسكورد"), ("WhatsApp", "whats ?app|واتس ?اب|واتس"), ("Telegram", "telegram|تيليجرام|تلغرام"),
    }.Select(k => (k.Label, k.Nouns, Rx($@"\b{Stuck}(?:{k.Nouns})\b"))).ToArray();
    private const string Music = "Music", Video = "Video", Respond = "Respond";
    private static readonly string Any = string.Join("|", Kinds.Select(k => k.Nouns));
    /// <summary>"The", "and the", "in the" and "for the" are part of the word in Arabic.</summary>
    private const string Stuck = "(?:و?[بلف]?(?:ال)?|لل)";

    private static readonly string Verbs = "(?:start|begin) \\w+ing|open|launch|close|start|play|watch|listen to|make|create|build|draw|design|write|draft|compose|prepare|send|forward|reply|respond|answer|tell|text|message|email|mail|"
        + "whatsapp|dm|call|ask|search|google|look|find|read|check|show|go to|book|order|buy|download|install|type|click|press|translate|calculate|count|compare|summari[sz]e|remind|schedule|explain|give me|get me|"
        + "set(?= (?:an?|my) )|turn o(?:n|ff)|cancel(?= my )|"
        + @"let(?= (?!me\b|us\b)(?:\w+ ){1,3}know\b)|say(?= (?:hi|hello|hey|salam|good \w+|happy \w+|thanks?|thank you|sorry|congrat\w*|good ?bye|bye)\b.* to )|notify|ping|inform|warn|invite|share|post|publish|print|upload|pay|congratulate|"
        + @"wish(?= \w+ )|thank(?! you)|apologi[sz]e(?= to )|shoot(?= \w+ )|drop(?= \w+ a )|give(?= \w+ a (?:call|ring|shout|heads up)\b)|wake me|pull up|bring up|hang up|lock|restart|shut down|"
        + @"take(?= (?:an? |the |another )?(?:screen ?shots?|pictures?|photos?|snapshot|selfie|video|note|look)\b)|put(?= (?:on )?(?:some |the |an? )?(?:music|songs?|jazz|quran|playlist|radio|movie|video|alarm|timer|reminder)\b| on (?!the |it\b|top\b|them\b|that\b)| .+ on (?:youtube|spotify)\b)|"
        + @"add(?= .* to my (?:\w+ )?(?:list|calendar|notes|cart)\b)|switch to(?= (?:the )?(?:" + Any + "|" + string.Join("|", OpenTalk.AppNames) + @"|edge|browser|notepad|word|teams|file explorer|\w+ (?:window|app|tab))\b)|i (?:want|need|d like|would like)(?= (?:an?|some|another|to) )|"
        + "افتح|شغل|سو|سوي|سولي|اعمل|اكتب|دور|فتش|ابحث|اقرا|ارسل|رد|جاوب|قول|قل|خبر|اسال|كلم|اتصل|ذكرني|ترجم|احسب|جهز|حضر|ابي|ابغي|ابغا|اريد|عطني|اعطني|ورني|شوف|"
        + "طرش|دز|ابع[ثت]|بلغ|علم|نبه|سلم(?= علي )|حط(?= (?:لي |لنا )?(?:موسيقي|اغنيه|اغاني|قران|فيديو|فيلم|منبه|تايمر|موعد))|سكر|خل(?= \\w+ (?:[يت]عرف|[يت]دري))|روح|شيك|احجز|اطلب|اشتر(?:ي|لي)?|اطبع|صور(?= )|دق(?= علي )|وصل(?= ل)|"
        + "shaghe?l|sha8e?l|efta7|e?ftah|i?ftah|saww?i|saww?ili|dawwe?r|goul|gool|arsel|ersel|jaweb";
    private static readonly string Verb = "^و?(?:" + Verbs + ")";
    private const string Bits = "(?:titles?|headings?|headers?|rows?|columns?|cells?|totals?|fonts?|borders?|formulas?)\\b";

    private static readonly Regex
        Lead = Rx("^(?:(?:onyx|ok|okay|oh|hey|now|and|then|also|please|so|well|um|uh|go ahead and|go and|let s|help me(?: to)?|(?:can|could|would|will) you|i (?:want|need|d like|would like) you to|"
            + "الحين|الان|لو سمحت|ممكن|ابيك|ابغاك|ايضا|كمان|بعد|ثم|و?بعدين) )+"),
        Side = Rx(@"\b(?:meanwhile|(?:in the|for the) meantime|at the same time|while (?:you|that|it)|in the background|separately|another thing|something else)\b|بنفس الوقت"),
        // "When Sara has answered, play some music" is for the job that waits for her.
        Asks = Rx(@"^(?:what(?! about)|who(?:se|m)?|where|when(?= (?:is|are|was|were|do|does|did|will|can|s)\b)|why|how(?! about)|which|is|are|was|were|does|did|will|should|can|(?:do|have|has|had|am) (?:i|we|you|he|she|they)|"
            + "شنو|شنهو|وش|ايش|شو|شلون|كيف|وين|اين|متي|ليش|لماذا|كم|منو|مين|هل|ما هو|ما هي)\\b"),
        OfWork = Rx(@"\b(?:it|that|them|he|she|they|him|her|you|ones?(?=$| (?:is|are|was|were|has|did|do|does|of|you|i|we|in|on|going|now|yet)\b)|done|finished|ready|left)\b"),
        OfWorld = Rx(@"\b(?:time is it|weather|rain|raining|snow|snowing|hot|cold|sunny)\b"),
        // "Text is too small" and "answer should be shorter" are no orders.
        Order = Rx(Verb + @"(?= \w)(?! (?:is|are|was|were|should|must|needs?|looks?|has)\b)"),
        // A new thing, whatever else the sentence says of it: "make another sheet with a total row".
        Fresh = Rx(Verb + $@"(?: (?:me|لي))?(?: (?:an?|another|some|one more|new)(?: \w+){{0,3}}?)? (?:{Any})\b"),
        // An order about what is there already: "send it", "tell him", "play the second one", "make the title bigger", "write January in the first cell", "send the answers".
        Back = Rx(Verb + @" (?:(?:to|at|for|up|on|off|me|all|both|some|each|one|of|with) )*(?:(?:it|them|him|her|those|there)\b|that(?=$| (?:one|again|now|back|to|in|on|for|and|as|with)\b)|"
                + @"(?:له|لها|لهم|عليه|عليها|عليهم|فيه|فيها|معه|معها|حقه|حقها|حقهم)\b)"
            + "|" + Verb + @" (?:me )?(?:(?:the|that|another|an?) (?:\w+ )?ones?\b|(?:the )?(?:number \w+|first|second|third|last|next|previous|other)$|(?:again|more|now|all|both|everything|over)$|(?:ال)?(?:اول|ثاني|ثالث|اخير)ه?$)"
            + "|^start (?:over|again|from|with|at)\\b|^(?:make|turn) (?:the|that|those|its|his|every|each|all|sure|everything)\\b"
            + "|^(?:make|create|write|type|read|show|send|go to|give me|draw|translate|i (?:want|need|d like|would like)) (?:\\w+ )*?(?:the|its|an?|another|more|every|each|new) (?:\\w+ ){0,2}?" + Bits
            + "|" + Verb + " .*" + Stuck + @"(?:عمود|صف|خانه|خليه|عنوان|مجموع)\b"
            // Only the job before knows what to tell her.
            + @"|^(?:tell|خبر) \w+$"
            // "Open the calendar after it" waits for what runs.
            + "|" + Verb + @" .*\bafter (?:it|that|this|them)$"
            + @"|^send (?:\w+ )?(?:the|my|your|those) (?:\w+ )?(?:drafts?|answers?|repl(?:y|ies)|messages?)\b"
            + "|" + Verb + @"(?<!^(?:tell|text|message|ask|reply|email|answer)) .*\b(?:of|with|from|in|on|to|into|about) (?:it|them|that|him|her)(?=$| (?:and|on|to|in|for)\b)|\b(?:منه|منها|منهم|عنه|عنها)\b"),
        Change = Rx("^و?(?:fix|correct|delete|remove|erase|add|change|edit|rename|select|highlight|move|insert|sort|sign|rewrite|rephrase|replace|put|bold|underline|cent(?:er|re)|align|format|copy|paste|save|resize|crop|rotate|shorten|cut|fill|"
            + "صلح|امسح|احذف|شيل|ضيف|زيد|غير|عدل|كبر|صغر|حدد|ظلل|رتب|لون|وقع|انقل|انسخ|احفظ|الصق|قص|عبي)\\b"),
        // The window he is in, and not "this month" or "tell him I'm here".
        Here = Rx(@"^(?!(?:tell|text|message|say|ask|reply|respond|answer|let|قول|قل|خبر|رد|جاوب) ).*(?:\bhere\b|\bthis\b(?! (?:week|month|year|time|morning|evening|afternoon|weekend|is|was|should|must|needs?|has)\b)|(?:^| )(?:هنا|هني|هذا|هذي|هذه|هال\w+)\b(?<!هالشهر|هالاسبوع|هالسنه|هالمره)(?! (?:الشهر|الاسبوع|السنه|المره)))"),
        OfWindow = Rx("^(?:close it|make it (?:full ?screen|full size)|(?:سكر|اغلق|اقفل)(?:ه|ها))(?: now)?$"),
        // What was made or written before.
        Pointed = Rx(@"\b(?:it|its|they|them|their|those|he|him|his|she|her)\b|\bthat(?=$| (?:one|again|now|back|to|in|on|for|and|as|with|is|was|should|looks?)\b)|^(?:make|turn|change) that\b|(?<=\w )ones?(?=$| (?:is|in|to|on|for|and|should|needs?|too|also|instead)\b)"
            + @"|(?:^| )(?:(?:خل|سو|حط|شيل|امسح|احذف|ارسل|طرش|دز|ابعث|عدل|صلح|غير|كبر|صغر|لون|رتب|افتح|سكر|شغل|اقرا|ترجم|اكتب|انقل|نزل|اسم|عنوان|حجم)(?:ه|ها|هم|يه|يها|يهم)|(?:ل|علي|في|من|مع|عن|حق)(?:ه|ها|هم))(?= |$)"),
        Values = Rx(@"\d|\b(?:hundred|thousand|(?:twen|thir|for|fif|six|seven|eigh|nine)ty)\b"),
        No = Rx("^" + OpenTalk.Kindly + "(?:no|nope|nah|don t(?: do (?:it|that))?|cancel(?: (?:it|that))?|never ?mind(?: that)?|forget (?:about )?(?:it|that)|leave it|scratch that|لا|مو لازم|ما يحتاج|الغاء|الغ|الغي|الغيه|كنسل|كنسله)(?: (?:please|now|then|thanks|thank you|شكرا))*$"),
        Halts = Rx("^" + OpenTalk.Kindly + @"(?:stop|cancel|end|abort|never ?mind|forget(?: about)?|(?:close|kill|drop)(?= (?:\w+ )*?(?:job|task|number)\b)|وقف|اوقف|الغ|الغي|كنسل) (?:\w+ing (?:(?:on|for|to|at) )?)?(.+?)(?: (?:please|now|الحين))*$"),
        // "Don't do the sheet anymore", "I don't need the sheet", "the sheet, cancel it", "الجدول كنسله". Only the whole name of a job: "don't make the title so big" is how.
        Drops = Rx("^" + OpenTalk.Kindly + @"(?:(?:(?:don t|do not|never|no need to|i (?:don t|do not) (?:need|want)(?: you to)?)(?: (?:do|make|play|finish|continue|keep|create|build|start|need|want))?|skip|scrap|(?:ما (?:ابي|ابغي|احتاج|يحتاج|نبي)|مو لازم|لا تسوي|بلاش)) (.+?)"
            + @"|(.+?) (?:(?:cancel|stop|skip|drop|scrap|forget(?: about)?) (?:it|that|them)|(?:(?:كنسل|الغ|وقف|اوقف|انس|بطل)(?:يه|ه|ها|هم)?|خلاص|ما (?:ابي|ابغي|احتاج)(?:ه|ها|هم)?)))(?: (?:any ?more|no more|at all|now|please|thanks|الحين|خلاص|بعد|عاد))*$"),
        // Why, or what goes on: "stop number three and keep the rest", "forget the sheet, I don't need it".
        Tail = Rx(@"(?<=\S)(?: (?:only|just|بس))?(?:(?: (?:and|but))? (?:(?:keep|leave|continue|carry on|let|go on)\b|(?:all )?(?:the )?(?:others?|rest|other (?:ones?|jobs?))\b|everything else\b|(?:i|we|he|she|they) (?!who\b)\w|it (?:s|is|was|isn|doesn|has)\b)| و?(?:ال)?باقي(?: |$)| و(?:كمل|خل|خلي|استمر)(?: |\S)| (?:خلاص|اني|انا) \S).*$| (?:(?:only|just)(?: (?:that|this|it|that one))?|بس)$"),
        // Another wish follows, so nothing is over.
        More = Rx(@"(?:^| )(?:tell|say|write|just|instead|but|only|send|make|و?(?:قول|قل|اكتب|ارسل|دز|طرش)\S*|بس)(?: |$)"),
        Apps = Rx(@"\b(?:respond|discord|whats ?app|telegram|instagram|e ?mail|gmail|ر[ي]?سبوند|ديسكورد|واتس ?اب|واتس|تيليجرام|انستقرام)\b"),
        // Something of the world, and not "the second one".
        Thing = Rx(@"^(?:(?:the|my|our|this|that|an?) (?!(?:\w+ )?(?:ones?|others?|rest)$)|ال(?!ثاني|اول|ثالث|اخير|باقي))"),
        Off = Rx("^" + OpenTalk.Kindly + @"(?:(?<halt>stop|cancel|end|abort|never ?mind|وقف|اوقف|الغ|الغي|كنسل)|skip|ignore|forget(?: about)?|leave(?! .*\ban? )|(?:there s )?no need (?:to|for)|don t|do not|never|لا(?= ت)|اترك|انس|طنش|مو لازم|خل عنك) ."),
        // One word of an order that calls a message off. With any other it is about something else: "cancel the meeting with Omar".
        Mail = Rx("^(?:the|that|this|my|his|her|your|an?|ones?|last|latest|s|msgs?|messages?|texts?|repl(?:y|ies)|answers?|responses?|drafts?|e ?mails?|dms?|notes?|chats?|job|task|request|thing|it|anything|to|for|with|on|in|at|back|about|please|now|any|more|anymore|then|actually|hmm?|wait|sorry|need|have|"
            + "stop|cancel|end|abort|never|mind|skip|ignore|forget|leave|there|no|don|t|do|not|tell|ask|call|contact|bother|send|write|respond|(?:tell|ask|call|" + Sending + ")ing|discord|whats ?app|telegram|"
            + "وقف|اوقف|الغ|الغي|كنسل|لا|اترك|انس|طنش|مو|لازم|خل|عنك|(?:ال)?(?:رساله|رد|مسج)|حق|علي|الي|مال|شي|الحين|خلاص|ت(?:قول|رد|رسل|خبر|كلم|جاوب|طرش|دز|بلغ|كتب|علم)(?:ي|ين)?)$"),
        Message = Rx(@"\b(?:msg|message|text|reply|answer|response|draft|e ?mail|dm|(?:ال)?(?:رساله|رد|مسج))\b"),
        NoMore = Rx("^" + OpenTalk.Kindly + "(?:"
            + "(?:(?:stop|quit|cease|halt|end|cancel|pause|no more|enough|hold(?: off)?(?: on)?)(?: with)?(?: (?:the|all|your|those|these|any|more))* (?:" + Sending + "ing|replies|answers|responses|messages|texts)(?: (?:it|that|this))?"
            + "|(?:don t|do not|never) " + Sending + "e?)(?: (?:to|back|on|in|with|for|the|all|any|my|those|these|more|anymore|now|please|at all|again|already|immediately|right now|them|people|every(?:one|body)|any(?:one|body|thing)|others|rest|"
            + "chats|messages|customers|clients|patients|conversations|replies|answers|drafts|texts|emails|respond|discord|whats ?app|telegram|instagram))*"
            + "|(?:(?:وقف|اوقف|كافي|يكفي)(?: عن)? (?:ال)?(?:رد|ردود|ارسال|رسايل|رسائل)|(?:وقف|اوقف)(?: عن)? (?:لا )?" + ArSending + "|لا (?:عاد )?" + ArSending + ")"
            + "(?: (?:علي(?:هم)?|احد|لاحد|الناس|العملاء|الزباين|الزبائن|المرضي|الكل|كلهم|لهم|حقهم|حق|شي|ولا|رسايل|رسائل|ردود|الردود|الرسايل|الرسائل|الشاتات|المحادثات|الحين|الان|خلاص|بعد|ابدا|لو سمحت|عاد|في|ب?(?:ال)?(?:ري?سبوند|ديسكورد|واتس ?اب|واتس|تيليجرام|انستقرام)|اكثر|زياده|للحين))*)$"),
        Ending = Rx(@"\b(?:stop|quit|cease|halt|no more|enough|anymore)\b|(?:^| )(?:وقف|اوقف|كافي|يكفي|عليهم)(?: |$)"),
        // Not one message: none at all.
        Nothing = Rx(@"\b(?:anything|any ?one|anybody|any of (?:them|it))\b|(?:^| )(?:شي|ل?احد)(?: |$)"),
        Whom = Rx(@"\b(?:(?:tell|text|message|call|ask|e ?mail|dm|ping|whats ?app|answer|notify|invite|let|send(?= \w+ (?:an?|the) (?:\w+ )?(?:message|text|msg|dm|e ?mail|note)\b))|(?:" + Sending + @"e?|say|talk|forward|share)\b.*? to(?: my)?) " + Nobody + @"(\w+)|(?:^| )و?(?:قول|قل|خبر|اسال|كلم|بلغ|سلم|رد|جاوب|ارسل|طرش|دز|ابعث|اكتب)(?: رساله| مسج)? (?:(?:حق|علي|الي) |ل)?(\w{2,})"),
        Another = Rx("(?:^| (?:and|then|also|و?بعدين|ثم) | و)(?:(?:then|also|now|بعدين) )*(?:" + Verbs + @")(?= \w)"),
        All = Rx(@"\b(?:all (?:of )?(?:them|the|my|those|your|chats|answers)|them all|(?:to|for|with) all|every(?:one|body| one| chat| answer| reply)|each (?:one|chat|answer|of them))\b|^all$|\b(?:ل?لكل|الكل|كلهم|جميعهم|الجميع|للجميع)\b");

    private const string Sending = "(?:answer|reply|respond|send|text|messag|writ|email)", ArSending = "ت(?:رد|رسل|جاوب|طرش|دز|بعث|كتب|راسل)(?:ي|ين|هم)?",
        Nobody = @"(?!(?:me|him|her|them|it|us|you|the|an?|my|our|your|his|their|this|that|these|those|all|every\w*|some|any\w*|people|customers|patients|clients|when|if|what|how)\b)";

    private static Regex Rx(string pattern) => Text.Rx(pattern);

    private static readonly Regex OfOne = Rx("^" + OpenTalk.Kindly + @"(?:tell|text|message|ask|answer|(?:reply|respond|write) to) (?:him|her)\b");

    /// <summary>"Tell her I'm late": an order for one person without a name. "Also tell her" goes on with what was said before.</summary>
    public static bool ToOne(string words) => OfOne.IsMatch(Say(words));

    /// <summary>An order of its own: "tell Omar I'm late", and not "tell him".</summary>
    public static bool Orders(string words) => Lead.Replace(Say(words), "") is var said && Order.IsMatch(said) && !Back.IsMatch(said);

    /// <summary>The one wish of a request of several that these words call off: "cancel that one", "don't tell Omar". Null when it is not clear which.</summary>
    public static string? CallsOff(string words, string request)
    {
        var last = StopsLast(words);
        var wishes = Joint.Wishes(request, named: !last);
        if (wishes.Count < 2 || Refuses(words)) return null;
        if (last) return wishes[^1];
        return wishes.FindAll(w => For(words, new[] { new Running(1, Label(w), w, "", Array.Empty<string>(), false) }, 1, false, false).Goes == Goes.StopOne) is [var one]
            // "And send her the file" needs what stands before it.
            && !wishes.Skip(wishes.IndexOf(one) + 1).Any(GoesOn) ? one : null;
    }

    /// <summary>"Also tell him that": they go on with what was said last.</summary>
    public static bool GoesOn(string words) => Back.IsMatch(Lead.Replace(Say(words), ""));

    /// <summary>They call something off, whatever it is.</summary>
    public static bool Offs(string words) => Off.IsMatch(Say(words));

    /// <summary>"No", "never mind", "cancel that", and nothing more.</summary>
    public static bool Refuses(string words) => No.IsMatch(Say(words));

    private static readonly Regex LastOne = Rx("^(?:that|(?:the )?(?:last|latest)|(?:هذ[اي]|هاذ[اي]|اخر)) ?(?:one|وحده|واحد)?$");
    /// <summary>"Cancel that one", "stop the last one": it is about what they said last.</summary>
    public static bool StopsLast(string words) => Halts.Match(Say(words)) is { Success: true } m && m.Groups[1].Value is not "that" && LastOne.IsMatch(m.Groups[1].Value);

    private static readonly Regex What = Rx("^(?:(?:and|so|ok|okay|hey) )*(?:what are you (?:still )?(?:doing|working on|up to|busy with)|what s (?:still )?running|what is (?:still )?running|(?:وش|شنو|ايش|شو) (?:قاعد )?(?:تسوي|تسوين|تعمل)|علي (?:وش|شنو|ايش) شغال)(?: (?:right )?now| at the moment| الحين| الان)?$");
    /// <summary>"What are you doing": it asks what runs, and nothing else.</summary>
    public static bool AsksWhat(string words) => What.IsMatch(Say(words));

    private static string Say(string words) => OpenTalk.Key(Text.Fold(OpenTalk.Direct(words) ?? words));

    /// <summary>"Stop answering", "no more messages", "وقف الرد", "لا ترد عليهم": nothing more goes out. "Don't send it" is about one message.</summary>
    public static bool EndsSending(string words) => NoMore.IsMatch(Say(words));

    /// <summary>It answers, or has a message to send.</summary>
    public static bool Sends(Running job) => !job.Done && (Many(job) || job.Contacts.Count > 0 || Asked.ToSend(job.Words));

    /// <summary>It answers chats, and not only one.</summary>
    private static bool Many(Running job) => job.Contacts.Count > 1 || job.Label == Respond;

    /// <summary>The message is all that it is for.</summary>
    private static bool Alone(Running job) => !Many(job) && Another.Matches(Lead.Replace(Say(job.Words), "")).Count < 2;

    /// <summary>Whom it writes to. Before it has written, only its words tell.</summary>
    /// <summary>The words name an app, and the words before them named only others.</summary>
    public static bool Elsewhere(string text, IReadOnlyList<string> before)
    {
        List<string> Named(string t) => Apps.Matches(Say(t)).Select(m => Kinds.FirstOrDefault(k => k.Is.IsMatch(m.Value)).Label ?? m.Value).ToList();
        var older = before.SelectMany(Named).ToList();
        return older.Count > 0 && Named(text) is { Count: > 0 } now && !now.Exists(older.Contains);
    }

    private static IEnumerable<string> People(Running job) => job.Contacts.Concat(Whom.Matches(Say(job.Words)).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Where(n => !Kinds.Any(k => k.Is.IsMatch(n))));

    /// <param name="last">The job the owner spoke to last.</param>
    /// <param name="question">A question is open.</param>
    /// <param name="draft">The last thing that was reported is one unsent draft.</param>
    /// <param name="sure">He held the key or said the name. Else it can be talk in the room.</param>
    /// <returns>
    /// The number of the job for <see cref="Goes.Job"/>, <see cref="Goes.Last"/>, <see cref="Goes.Repeat"/> and <see cref="Goes.StopOne"/>. The last one may be done
    /// already, and then there is nothing to stop. "Stop the music" is StopOne while a job for it runs, and the key of <see cref="Router"/> comes on top.
    /// </returns>
    // No clock here: a repeat is a repeat for as long as the job runs. Only the engine knows how long ago a job ended.
    public static (Goes Goes, int? Number) For(string words, IReadOnlyList<Running> jobs, int? last, bool question, bool draft, bool sure = true)
    {
        words = OpenTalk.Direct(words) ?? words;
        var said = Say(words);
        var to = jobs.FirstOrDefault(j => j.Number == last && !j.Gone) ?? jobs.Where(j => !j.Gone).MaxBy(j => j.Number);
        // The question comes first for whatever is no order of its own.
        var rest = question ? (Goes.Answer, (int?)null) : to is null ? (Goes.New, null) : (Goes.Last, to.Number);
        // What is done cannot be cancelled, so it is about what still runs.
        if (No.IsMatch(said)) return question || to is null ? rest : to.Done && jobs.Any(j => !j.Done) ? (Goes.StopAll, null) : (Goes.StopOne, to.Number);
        if (OpenTalk.Kind(said) == OpenTalkKind.Stop || (!question && (sure || jobs.Count(j => !j.Done) == 1) && OpenTalk.Soft(said))) return (Goes.StopAll, null);
        // The job he spoke to last wins when two have the same name, then the newest that still runs.
        // Talk in the room wakes none that is over.
        var near = jobs.Where(j => sure || !j.Done).OrderByDescending(j => j.Number == last).ThenBy(j => j.Done).ThenByDescending(j => j.Number).ToList();
        (Goes, int?) End(Running j) => (!j.Done && Alone(j) ? Goes.StopOne : Goes.Job, j.Number);
        // "I don't need the sheet" begins with him.
        var plain = said[..(Regex.Match(said, "^" + OpenTalk.Kindly + "(?:i (?:don t|do not) )?") is var lead ? lead.Length : 0)] is var kept ? kept + Tail.Replace(said[kept.Length..], "") : said;
        var drop = Drops.Match(plain);
        if (drop.Success && near.Find(j => !j.Done && Named(drop.Groups[1].Value + drop.Groups[2].Value, j, true) == true) is { } dropped) return (Goes.StopOne, dropped.Number);
        var what = Tail.Replace(Halts.Match(said).Groups[1].Value, "");
        if (what.Length > 0 && near.Find(j => !j.Done && Named(Regex.Replace(what, " (?:message|msg|reply|answer|text|search|thing|task)$", " one"), j, true) == true) is { } stop) return (Goes.StopOne, stop.Number);
        var heard = Heard(words);
        // Without why he calls it off, but "don't tell Maiz I'm late, tell him I'm sick" is a change.
        var called = More.IsMatch(said[plain.Length..]) ? heard : heard.Take(plain.Count(c => c == ' ') + 1 + heard.Count - Text.Split(said, ' ').Count).ToList();
        bool About(Running j) => People(j).Any(p => Says(said, heard, p));
        // "Omer" for Omar, as speech writes it.
        bool Nearly(Running j) => People(j).Select(First).Any(p => p.Length > 3 && heard.Skip(1).Any(w => w.Length == p.Length && char.IsUpper(w[0]) && char.ToLowerInvariant(w[0]) == char.ToLowerInvariant(p[0]) && Bones(w) is { } b && b == Bones(p)));
        bool Known(string w, Running j) => People(j).Any(p => Says(Say(w), new() { "", w }, p) || Text.Split(Say(p), ' ').Contains(Say(w)));
        var off = Off.Match(said);
        if (off.Success && near.Find(About) is { } theirs)
        {
            if (called.All(w => Mail.IsMatch(Say(w)) || Known(w, theirs))) return End(theirs);
            if (!off.Groups["halt"].Success) return (Goes.Job, theirs.Number);
        }
        var send = near.Where(j => !j.Gone && Sends(j)).ToList();
        if (NoMore.IsMatch(plain) && (!question || Ending.IsMatch(said)))
        {
            // "Stop answering on respond" leaves the message to Maiz alone.
            if (Apps.Match(plain) is { Success: true } app && Kinds.FirstOrDefault(k => k.Is.IsMatch(app.Value)).Is is { } place && send.FindAll(j => place.IsMatch(Say(j.Label + " " + j.Words + " " + j.Place))) is { Count: > 0 } there) send = there;
            return send.Count switch { 0 => (Goes.StopAll, null), 1 => (Goes.StopOne, send[0].Number), _ => (Goes.StopSends, null) };
        }
        if (Router.Media(words) is not null && jobs.Any(j => !j.Done)) return (Goes.Quick, null);
        if (new Router().Match(words, 0) is Local.Steps { Items: [var step] })
        {
            if (Quick.Safe(step, _ => false)) return (Goes.Quick, null);
            // "Undo", "paste" and "save" are for the window he is in, whatever runs.
            if (step is Step.Key) return (Goes.New, null);
        }
        // So are "maximize it" and "close it", unless he was asked about it.
        if (!question && (WindowTalk.Match(words) is not null || OfWindow.IsMatch(plain))) return (Goes.New, null);
        if (what.Length > 0)
        {
            var things = what.Split(' ').Where(w => !Mail.IsMatch(w)).ToList();
            if (things.Count == 0 && (Message.IsMatch(what) ? send.FirstOrDefault() : to) is { Done: false } one) return End(one);
            if (things.Count > 0 && near.Find(j => !j.Done && things.All(t => t.Length > 2 && Say(j.Words).Split(' ').Any(w => w.Length > 2 && (t.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(t, StringComparison.Ordinal))))) is { } does) return End(does);
            if (Thing.IsMatch(what)) return (Goes.New, null);
        }
        if (jobs.FirstOrDefault(j => !j.Done && Router.Key(j.Words) == Router.Key(words)) is { } same) return (Goes.Repeat, same.Number);
        var (order, own) = (Lead.Replace(said, ""), Own(said));
        foreach (var j in near)
            if (Named(said, j, !own || Here.IsMatch(order)) is { } bare) return bare && question ? rest : (Goes.Job, j.Number);
        if (!own && !question)
        {
            // Words that hold a message back are for a job that has one.
            if (send.Count > 0 && Asked.Holds(words) && (!send.Contains(to!) || (send.Count > 1 && Nothing.IsMatch(said))))
                return send.Count == 1 ? (Goes.Job, send[0].Number) : send.FindAll(Many) is [var list] && !Nothing.IsMatch(said) ? (Goes.Job, list.Number) : (Goes.StopSends, null);
            if (to is not null && !Order.IsMatch(order) && !About(to) && (near.Find(About) ?? near.Find(Nearly)) is { } whose) return (Goes.Job, whose.Number);
        }
        // "Yes" sends nothing by itself: with no question, only one draft that was just reported gives it a meaning.
        if (Asked.Agrees(words)) return question || draft ? rest : to is { Done: false } ? rest : (Goes.New, null);
        if (own) return (Goes.New, null);
        // One that is over gets only what points at it. Amounts alone are for the sheet that has just asked for them.
        return !question && to is { Done: true } && !(sure && (Pointed.IsMatch(order) || (Values.IsMatch(said) && !Change.IsMatch(order) && to.Label == "Sheet"))) ? (Goes.New, null) : rest;
    }

    /// <summary>The sentence asks for something of its own, and not for a change to what is there.</summary>
    private static bool Own(string said)
    {
        if (Side.IsMatch(said)) return true;
        said = Lead.Replace(said, "");
        if (Here.IsMatch(said) && (Asks.IsMatch(said) || Order.IsMatch(said) || Change.IsMatch(said))) return true;
        if (Asks.IsMatch(said)) return OfWorld.IsMatch(said) || !OfWork.IsMatch(said);
        return Order.IsMatch(said) && (Fresh.IsMatch(said) || !Back.IsMatch(said));
    }

    /// <summary>The words name the job: "number 2", "the sheet one", "in the sheet", "the music", "make the sheet blue". True: they are only the name. Null: they do not name it.</summary>
    /// <param name="loose">The sentence is no order of its own, so "to the sheet" and "of the sheet" name it too.</param>
    private static bool? Named(string said, Running j, bool loose)
    {
        var digits = string.Join(' ', Router.Key(Nth.Replace(said, m => $"number {Array.FindIndex(Orderly, o => o.Contains(m.Groups[1].Value)) + 1}")).Split(' ').Select(w => Array.IndexOf(Counts, w) is var i and >= 0 ? $"{i + 1}" : w));
        if (Rx($"^(?:(?:in|for|on|في) )?(?:(?:number|job|رقم) )?{j.Number}$").IsMatch(digits)) return true;
        if (Rx($@"^(?:(?:in|for|on|في) )?(?:number|job|رقم) {j.Number}\b|\b(?:in|for|on|to|في) (?:number|job|رقم) {j.Number}$").IsMatch(digits)) return false;
        string label = Say(j.Label), about = label + " " + Say(j.Words);
        var plays = Plays.IsMatch(about);
        // "The costs sheet" is the sheet when costs is in the request.
        var asked = Say(j.Words).Split(' ');
        said = Regex.Replace(said, $@"\bthe (\w+) (?=(?:{Any})\b)", m => asked.Contains(m.Groups[1].Value) ? "the " : m.Value);
        var nouns = string.Join("|", Kinds.Where(k => (plays && k.Label is Music or Video) || k.Is.IsMatch(about)).Select(k => k.Nouns).Append(Regex.Escape(label)));
        if (Rx($"^(?:(?:the|my|that|in the|on the) )?{Stuck}(?:{nouns})(?: (?:one|job)| ال[^ ]+)?$").IsMatch(said)) return true;
        // "The costs one", by a word of the request.
        if (Theirs.Match(said) is { Success: true } one && asked.Contains(one.Groups[1].Value)) return one.Length == said.Length;
        return Rx($@"\b(?:the|that) (?:{nouns}) (?:one|job)\b|\b(?:in|on|into{(loose ? "|to|of|from|for" : "")}) the (?:{nouns})\b|^(?:(?:make|turn|change|fix|rename|finish) )?the (?:{nouns})\b|(?:^|\b(?:في|حق|مال) {(loose ? "|(?:^| )" : "")}|\bب)ال(?:{nouns})\b{(loose ? $"|^(?:{nouns}) ال" : "")}").IsMatch(said) ? false : null;
    }
    private static readonly string[][] Orderly = { new[] { "first", "الاول", "الاولي" }, new[] { "second", "الثاني", "الثانيه" }, new[] { "third", "الثالث", "الثالثه" }, new[] { "fourth", "الرابع", "الرابعه" } };
    private static readonly Regex Nth = Rx("^(?:the )?(" + string.Join("|", Orderly.SelectMany(o => o)) + ")(?: (?:one|job|task))?$"),
        Theirs = Rx(@"\bthe (?!(?:open|new|old|last|first|next|other|same|right|wrong|best|good|big|small|whole)\b)(\w{3,}) (?:one|job)\b");
    private static readonly string[] Counts = { "واحد", "اثنين", "ثلاثه", "اربعه" };
    private static readonly Regex Plays = Rx(@"\b(?:play|playing|و?شغل|shaghe?l)\b");

    /// <summary>The short name of a job on the pill: whom it writes to, else what it is about, else its first words.</summary>
    public static string Label(string words)
    {
        words = Joint.Start.Replace(OpenTalk.Direct(words) ?? words, "");
        if (Rx(@"\b(?i:tell|text|message|call|ask|email|dm|ping|whatsapp|answer|(?:reply|respond|write|talk) to) (\p{Lu}[\p{L}'-]+)").Match(words) is { Success: true } who && !Rx($"^(?:{Any})$").IsMatch(Say(who.Groups[1].Value))) return who.Groups[1].Value;
        var said = Say(words);
        var kind = Kinds.Select(k => (k.Label, At: k.Is.Match(said))).Where(k => k.At.Success).OrderBy(k => k.At.Index).FirstOrDefault().Label;
        if (kind is not null) return kind;
        if (Plays.IsMatch(said)) return Music;
        var first = Text.Prefix(string.Join(' ', Text.Split(Lead.Replace(said, ""), ' ').Take(3)), 24);
        return first.Length == 0 ? "Request" : char.ToUpperInvariant(first[0]) + first[1..];
    }

    /// <summary>The "Running:" line of a turn. Empty when nothing else runs.</summary>
    public static string Line(IReadOnlyList<Running> jobs) => jobs.Count == 0 ? "" : "Running: " + string.Join("; ", jobs.Select(j =>
        $"#{j.Number} {Prompt.Plain(j.Label)}{(j.Done ? " (done)" : "")}, asked {Prompt.Quote(j.Words, 160)}" + (j.Place.Length > 0 ? $", in {Prompt.Quote(j.Place, 60)}" : "")
        + (j.Contacts.Count > 0 ? ", writes to " + string.Join(", ", j.Contacts.Take(12).Select(c => Prompt.Quote(c, 40))) : "")));

    /// <summary>What is left of the words once <paramref name="part"/> is a job of its own. The same words when the part does not stand in them.</summary>
    /// <remarks>Neither the "while you're doing that" that led to it.</remarks>
    public static string Without(string words, string part) => Cut(words, part) is var rest && rest != words ? Joint.Loose.Replace(rest, "").Trim() : words;

    private static string Cut(string words, string part)
    {
        static List<(string Key, int From, int To)> Words(string s) => Regex.Matches(s, @"[\p{L}\p{M}\p{N}]+").Select(m => (Text.Fold(Router.Key(m.Value)), m.Index, m.Index + m.Length)).ToList();
        List<(string Key, int From, int To)> all = Words(words), gone = Words(part);
        if (gone.Count == 0) return words;
        for (int i = 0; i + gone.Count <= all.Count; i++)
        {
            // The Arabic "and" is written onto the first word.
            if (!gone.Select((g, k) => all[i + k].Key == g.Key || (k == 0 && all[i].Key == "و" + g.Key)).All(same => same)) continue;
            const string joins = @"(?:[\s,;.،]|\b(?i:and|then|also|plus|و|ثم|بعدين)\b)+";
            string left = words[..all[i].From], right = words[all[i + gone.Count - 1].To..];
            if (Rx($"^{joins}$").IsMatch(right)) right = "";
            if (Rx($"^{joins}$").IsMatch(left)) left = "";
            if (left.Length == 0) return Rx("^" + joins).Replace(right, "");
            // One "and" is enough.
            return right.Length == 0 || Rx("^" + joins + @"(?<!^\s+)").IsMatch(right) ? Rx(joins + "$").Replace(left, "") + right : left.TrimEnd() + " " + right.TrimStart();
        }
        return words;
    }

    /// <summary>Words that are names too. They name somebody only when they are written like a name in the middle of a sentence.</summary>
    private static readonly HashSet<string> Ordinary = new() { "may", "will", "mark", "grace", "hope", "rose", "art", "bill", "joy", "sunny", "rich", "frank", "guy", "summer", "april", "june", "august" };

    private static readonly string[] Sounds = { "bpبپ", "tتطث", "dدضذظ", "kcqقكخ", "gjجغ", "fvفڤ", "hحه", "lل", "mم", "nن", "rر", "szسصز", "ش" };

    /// <summary>
    /// A name without its vowels, one way for both alphabets: "عمر" and "Omar", "نورة" and "Noura". Only where it begins or ends with a vowel is kept.
    /// Null with fewer than two consonants: "علي" is Ali, and also "on".
    /// </summary>
    private static string? Bones(string name)
    {
        var s = Text.Fold(name.ToLowerInvariant());
        foreach (var (two, one) in new[] { ("sh", "ش"), ("ch", "ش"), ("kh", "خ"), ("gh", "غ"), ("th", "ث"), ("dh", "ذ"), ("ph", "ف") }) s = s.Replace(two, one);
        s = Regex.Replace(s, @"(.)\1+|[hه]$", m => m.Value.Length > 1 ? m.Value[..1] : "a");
        var bones = string.Concat(s.Select((c, i) => Array.FindIndex(Sounds, g => g.Contains(c)) is var k and >= 0 ? ((char)('A' + k)).ToString() : i == 0 || i == s.Length - 1 ? "*" : ""));
        return bones.Count(c => c != '*') > 1 ? bones : null;
    }

    private static List<string> Heard(string words) => Regex.Matches(words, @"[\p{L}\p{M}\p{N}]+").Select(m => m.Value).ToList();
    private static string First(string name) => Text.Split(name, ' ').FirstOrDefault() ?? "";
    /// <summary>The words hold this name, or its first one.</summary>
    private static bool Says(string said, List<string> heard, string name) => Whole(said, heard, name) || Whole(said, heard, First(name));

    private static bool Whole(string said, List<string> heard, string name)
    {
        var key = Say(name);
        if (key.Length == 0) return false;
        if (Ordinary.Contains(key) && !heard.Skip(1).Any(w => char.IsUpper(w[0]) && Say(w) == key)) return false;
        // "To Sara" is one word in Arabic.
        return new[] { "", "ل", "و", "ول", "ب" }.Any(p => $" {said} ".Contains($" {p}{key} ", StringComparison.Ordinal))
            || (Bones(name) is { } bones && heard.Any(w => w.Length > 0 && char.IsAscii(w[0]) != char.IsAscii(name[0]) && (char.IsAscii(w[0]) ? char.IsUpper(w[0]) && Bones(w) == bones : Bones(w) == bones || Bones(w[1..]) == bones)));
    }

    /// <summary>Which chat of a list the added words are for: one of <paramref name="contacts"/>, or "*" for all. Null: none can be told.</summary>
    /// <param name="lastAnswered">The chat that was answered last.</param>
    public static string? Chat(string added, IReadOnlyList<string> contacts, string? lastAnswered)
    {
        var (said, heard) = (Say(added), Heard(added));
        var whole = contacts.Where(c => Whole(said, heard, c)).ToList();
        // "Sara Ahmed" is not also Sara.
        whole.RemoveAll(c => whole.Any(o => o != c && $" {Say(o)} ".Contains($" {Say(c)} ", StringComparison.Ordinal)));
        if (whole.Count > 0) return whole.Count == 1 ? whole[0] : null;
        // Two of one first name: the one he was just told about.
        var first = contacts.Where(c => Whole(said, heard, First(c))).ToList();
        if (first.Count > 0) return first.Count == 1 ? first[0] : first.Contains(lastAnswered!) ? lastAnswered : null;
        return All.IsMatch(said) ? "*" : lastAnswered;
    }
}
