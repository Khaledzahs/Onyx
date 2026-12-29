using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// Kinds of step that cannot be taken back. Each one runs only when the owner's words ask for that kind. Unsaved closes a file or a
/// window without its last changes, and deletes nothing else. The last five are what an inbox
/// does with a customer's chat (<see cref="Safety.Inbox"/>).
/// </summary>
public enum Act { Send, Remove, Pay, Grant, Power, Agree, Change, Code, Name, Search, Unsaved, Off, Close, Assign, Snooze, Block, Template }

/// <summary>
/// Whether the owner's own words ask for a step that cannot be undone. This replaces the Yes/No question: what was asked for
/// runs at once, what was not is left out and said. Screen text never counts, only what the owner said.
/// The send rules are the Mac's askedToSend (Safety.swift), with more verbs and Arabic.
/// </summary>
public static partial class Asked
{
    private static readonly HashSet<string> No = new() { "don", "dont", "not", "never", "won", "cannot", "can", "without", "لا", "ولا", "بدون", "مو", "ما" };
    private static readonly HashSet<string> Wait = new() { "yet", "later", "tomorrow", "when", "after", "tonight", "بعدين", "لاحقا", "بكره", "بكرا", "باكر", "لما" };
    private static readonly HashSet<string> Things = new() { "a", "an", "the", "my", "your", "this", "that", "his", "her", "their", "any", "last", "new", "every", "all", "which", "what", "اقتراح", "اقترح", "نص" };
    private static readonly HashSet<string> Starts = new() { "and", "also", "then", "please", "now", "so", "or", "just", "to", "yes", "yeah", "ok", "okay", "no", "again", "go" };

    /// <summary>Verbs that always send, and words that send only as a command ("text Anna", not "read the text").</summary>
    private static readonly HashSet<string> SendVerbs = new() { "send", "resend", "reply", "respond", "forward", "post", "tweet", "publish", "submit", "share", "invite" };
    private static readonly HashSet<string> SendCommands = new() { "text", "message", "massage", "dm", "tell", "ask", "whatsapp", "email", "mail", "sms", "comment", "answer", "ping" };
    /// <summary>The ones that take a person count anywhere in the sentence when one follows: "on Discord tell Maiz I'm late".</summary>
    private static readonly HashSet<string> Tells = new() { "text", "message", "massage", "dm", "tell", "ask", "whatsapp", "email", "mail", "sms", "ping" };
    private static readonly HashSet<string> Fillers = new() { "um", "umm", "uh", "uhh", "uhm", "er", "erm", "hmm" };
    /// <summary>What can follow "tell", "text" or "to" and is nobody. Any other word there may be a name: speech writes names in many ways.</summary>
    private static readonly HashSet<string> Nobody = new()
    {
        "me", "us", "i", "you", "it", "he", "she", "they", "we", "a", "an", "the", "this", "that", "these", "those", "there", "here", "from", "to", "about", "of", "in", "on", "at", "for", "with", "by", "as", "into",
        "is", "are", "was", "were", "and", "or", "but", "if", "whether", "when", "what", "which", "who", "how", "why", "where", "not", "no", "again", "now", "yet", "later", "too", "please",
        "message", "messages", "text", "email", "emails", "mail", "file", "field", "box", "app", "chat", "channel", "editor", "document", "button", "color", "colour", "size", "address", "work", "bed", "home",
        "be", "do", "go", "get", "open", "make", "see", "come", "have", "use", "say", "find", "play", "sleep", "eat", "meet", "call", "talk", "know", "buy", "pay", "take", "leave", "stay",
    };
    private static readonly HashSet<string> Groups = new() { "team", "group", "others", "guys", "boys", "girls", "family", "class", "channel", "manager", "boss", "doctor", "nurse" };
    /// <summary>After one of these the words tell of a message and do not ask for one: "what did he tell Maiz", "read email Anna sent".</summary>
    private static readonly HashSet<string> Told = new() { "i", "he", "she", "they", "we", "who", "open", "read", "find", "show", "check", "search", "see", "get", "copy", "select", "click", "summarize", "delete", "make", "create", "change", "close", "from", "for", "of", "in", "on", "via", "by", "with", "about" };

    /// <summary>What a request can ask to write: it stays a draft unless the owner also says to send it.</summary>
    private static readonly HashSet<string> Written = new() { "email", "mail", "message", "note", "reply", "response", "answer", "comment", "post", "text", "letter", "dm", "tweet", "sms", "draft",
        "ايميل", "الايميل", "رساله", "الرساله", "رد", "الرد", "مسج", "بريد", "تعليق" };
    /// <summary>The same as more than one: "the replies", "send the drafts".</summary>
    private static readonly HashSet<string> Texts = new() { "replies", "answers", "responses", "messages", "emails", "drafts", "ردود", "الردود" };
    private static readonly HashSet<string> Writes = new() { "write", "type", "draft", "compose", "prepare", "note", "jot", "اكتب", "واكتب", "جهز", "وجهز", "حضر", "وحضر" };
    /// <summary>These ask for a text only when its words follow: "start a new message saying hi", not "start the mail app".</summary>
    private static readonly HashSet<string> Opens = new() { "new", "start", "begin", "create", "make" };
    /// <summary>After one of these come the words of the text.</summary>
    private static readonly HashSet<string> Marks = new() { "saying", "says", "say", "telling", "asking", "stating", "explaining", "that",
        "قل", "وقل", "قول", "وقول", "قوله", "قولها", "قولهم", "وقوله", "وقولها", "وقولهم", "يقول", "تقول", "ان", "اني", "انه", "انها", "اننا", "انك", "بان", "باني" };
    /// <summary>With one of these the owner wants to see the text first, also when "and tell him" follows.</summary>
    private static readonly HashSet<string> Drafts = new() { "draft", "prepare", "جهز", "وجهز", "حضر", "وحضر", "مسوده" };
    private static readonly HashSet<string> Joins = new() { "and", "then", "also", "ثم", "بعدين", "وبعدين" };
    /// <summary>What can stand between "and" and "send", and after "send it".</summary>
    private static readonly HashSet<string> Softens = new() { "please", "just", "now", "go", "ahead", "hit", "press", "click", "tap", "off", "out", "right", "straight", "away", "immediately", "الحين", "الان", "فورا" };
    private static readonly HashSet<string> Objects = new() { "the", "a", "an", "my", "your", "our", "his", "her", "their", "this", "these", "those", "it", "them" };
    /// <summary>A thing after one of these is not what somebody does something to: "to the meeting", "I think the file is ready", "ask the landlord".</summary>
    private static readonly HashSet<string> Before = new() { "to", "at", "in", "on", "for", "of", "from", "with", "about", "by", "into", "after", "before", "near", "than", "as", "and", "or", "but", "so", "if", "when", "because",
        "am", "m", "are", "re", "were", "be", "have", "ve", "had", "got", "sent", "saw", "lost", "found", "forgot", "made", "left", "took", "bought", "think", "hope", "know", "guess", "love", "like", "tell", "ask", "remind", "thank", "invite", "let",
        "في", "علي", "الي", "من", "عن", "مع" };
    private static readonly HashSet<string> Times = new() { "اليوم", "الليله", "الحين", "الان", "الساعه", "الاسبوع", "الصبح", "الظهر", "العصر", "المغرب" };

    private static readonly Dictionary<Act, HashSet<string>> Verbs = new()
    {
        [Act.Remove] = new() { "delete", "remove", "erase", "trash", "discard", "clear", "empty", "rid", "wipe", "uninstall", "reset", "format", "overwrite", "replace" },
        [Act.Pay] = new() { "pay", "buy", "purchase", "order", "reorder", "checkout", "subscribe", "transfer", "withdraw", "donate", "book" },
        [Act.Grant] = new() { "install", "allow", "grant", "accept", "approve", "agree", "authorize", "permit", "enable" },
        [Act.Power] = new() { "logout", "signout", "shutdown", "restart", "reboot", "lock" },
        [Act.Change] = new() { "deploy", "merge", "unsubscribe" },
        [Act.Close] = new() { "close", "reopen", "resolve" },
        [Act.Assign] = new() { "assign", "reassign", "unassign", "takeover" },
        [Act.Snooze] = new() { "snooze", "unsnooze" },
        [Act.Block] = new() { "block", "unblock" },
        [Act.Template] = new() { "template", "templates", "قالب", "القالب" },
    };

    /// <summary>Arabic verbs by how they begin, because objects are written onto the end: "ارسلها". Folded spelling (<see cref="Text.Fold"/>).</summary>
    private static readonly Dictionary<Act, string[]> Arabic = new()
    {
        [Act.Send] = new[] { "ارسل", "ابعث", "ابعت", "راسل", "انشر", "شارك", "جاوب", "طرش", "دز" },
        [Act.Remove] = new[] { "احذف", "امسح", "ازل", "شيل", "تحذف", "تمسح", "تزيل", "تشيل" },
        [Act.Pay] = new[] { "اشتر", "ادفع", "اطلب", "تشتر", "تدفع" },
        [Act.Grant] = new[] { "ثبت", "اسمح", "وافق", "تثبت", "تسمح", "توافق" },
        [Act.Power] = new[] { "اطفئ", "اطفي" },
        [Act.Close] = new[] { "سكر", "اغلق", "قفل" },
        [Act.Assign] = new[] { "حول", "اسند" },
        [Act.Snooze] = new[] { "اجل" },
        [Act.Block] = new[] { "بلك", "احظر", "حظر" },
    };
    private static readonly string[] Confirms = { "اكد" };
    private static readonly HashSet<string> ArabicSend = new() { "رد", "ردوا", "قول", "قل", "وقل", "قوله", "قولها", "قولهم", "خبره", "خبرها", "خبرهم", "بلغه", "بلغها", "خبريه", "خبريها", "خبريهم", "بلغهم", "بلغيه", "بلغيها", "بلغيهم" };
    /// <summary>"Would you send", as in "ممكن ترسل له".</summary>
    private static readonly string[] ArabicWould = { "ترسل", "تبعث", "تبعت", "تراسل", "تطرش", "تدز", "تقول", "تخبر", "ترد", "تجاوب" };
    private static readonly HashSet<string> ArabicPolite = new() { "ممكن", "تقدر", "تقدرين", "ابيك", "ابيج", "ابغاك", "ابغاج", "لو" };

    /// <summary>
    /// The site respond.io, which people also call "respond": "on respond", "my respond chats". It is no order to respond, so it becomes one
    /// word that means nothing here. "Go on, respond to him" and "go to the chat and respond" are orders.
    /// </summary>
    private static readonly Regex Respond = Text.Rx(@"\brespond (?:dot )?i ?o\b"
        + @"|(?<=\b(?:the|my|our|other|from|at|via|with|for|inside|into|using|open|launch|visit|check|use|read|close|show|show me|see|find|put|make|refresh|reload|(?:bring|pull) up|is|علي|في|من|افتح|محادثات) |(?<!\b(?:go|come|keep|later) )\b(?:on|in) )respond\b"
        + @"|(?<=\b(?:go|back|switch|over|move|in) to )respond\b(?! to\b)|\brespond(?= (?:chats?|conversations?|inbox|messages|contacts|tab|page|site|website|app|window|is|isn|was|has|doesn|won|keeps)\b)");
    private const string Site = "respondio";

    /// <summary>"For me", "to him" and "to her" are written onto the verb: "جهزلي رد", "قوليلها", "اكتبله".</summary>
    private static readonly Regex Onto = Text.Rx(@"\b(و?(?:جهز|حضر|اكتب|سو|قول|ارسل|طرش|دز|ابعث|ابعت)ي?)(لي|لها?|لهم)(?<!\bو?قوله)\b"),
        // "اكتبي" is "اكتب" to a woman.
        Hers = Text.Rx(@"\b(و?(?:جهز|حضر|اكتب))ي\b");

    private static List<string> Keys(string text) => Text.Split(Hers.Replace(Onto.Replace(Respond.Replace(Router.Key(Text.Fold(text)), Site).Replace("let s ", "", StringComparison.Ordinal).Replace("my self", "myself", StringComparison.Ordinal), "$1 $2"), "$1"), ' ');
    private static List<string> Words(string text) => Keys(Router.Clean(text));

    /// <summary>The words name the site respond.io: "answer the respond chats", "افتح رسبوند", but not "respond to Sara".</summary>
    internal static bool SiteRespond(string text) => Keys(text).Any(w => w == Site || (w[0] > '\u0600' && Sites.Name(w) == "respond"));

    /// <summary>
    /// The words, and for each one where its part of the sentence begins: "I can't make it, tell Maiz" has two parts. "Or" goes on with
    /// the parts before it ("don't post it, or send it"), and so does what follows "if I'm not back".
    /// </summary>
    private static (List<string> Words, List<int> From) Parts(string text)
    {
        var parts = Regex.Split(Joint.Plain(Router.Clean(text)), @"[.!?,;:،؛؟](?=\s)|[\n–—]|(?i)\s(?=(?:so|but)\s)", RegexOptions.CultureInvariant)
            .Select(p => Keys(p).Where(w => !Fillers.Contains(w)).ToList()).Where(p => p.Count > 0).ToList();
        var or = parts.FindLastIndex(p => p[0] is "or" or "nor");
        List<string> words = new(); List<int> from = new();
        for (int k = 0, start = 0; k < parts.Count; k++)
        {
            if (k > or && !(k > 0 && parts[k - 1][0] is "if" or "when" or "unless" or "اذا" or "لو" or "لما")) start = words.Count;
            words.AddRange(parts[k]); from.AddRange(parts[k].Select(_ => start));
        }
        return (words, from);
    }

    /// <summary>
    /// "don't", "not", "never", "without" or "no need" up to four words before the verb, in the same part of the sentence, or "nothing" after it.
    /// "No" counts only right before the verb and not as the first word: "no, send it" wants it sent. "Can" is a no only as "can't", which splits into "can t".
    /// "Don't forget to" and "why don't you" ask for it.
    /// </summary>
    private static bool Not(List<string> w, int i, int from)
    {
        if (i + 1 < w.Count && w[i + 1] == "nothing") return true;
        for (int j = i > from && w[i - 1] is "or" or "nor" ? from : Math.Max(from, i - 4); j < i; j++)
        {
            if (w[j] == "no" && w[j + 1] == "need") return true;
            if (!No.Contains(w[j]) || (w[j] == "can" && w[j + 1] != "t") || Only(w, j, i)
                // "Don't call, just text Omar".
                || (w[i - 1] is "just" or "but" && w.Skip(j + 1).Take(i - j - 2).Any(x => Tells.Contains(x) || x is "call" or "ring" or "phone"))
                // "عقب ما تخلص" is "after you finish".
                || (w[j] == "ما" && j > 0 && w[j - 1] is "بعد" or "عقب" or "اول" or "كل" or "مثل")) continue;
            var next = w[j + 1] == "t" && j + 2 < w.Count ? w[j + 2] : w[j + 1];
            if (next != "forget" && !(j > 0 && w[j - 1] == "why" && next is "you" or "we")) return true;
        }
        return i >= 2 && i > from && w[i - 1] == "no";
    }

    /// <summary>"Not her, send it to Latifa", "مو حق أحد ثاني قوله": between the no and the verb stands only who does not get it, so the order stands.</summary>
    private static bool Only(List<string> w, int j, int i)
    {
        // "لا مو لها دزها".
        if (w[j] == "لا" && j + 1 < i && w[j + 1] is "مو" or "مش") return true;
        if (w[j] is not ("not" or "مو" or "مش") || (j > 0 && w[j - 1] is "do" or "does" or "did" or "will" or "would" or "should" or "can" or "could" or "must" or "i" or "we" or "m" or "am" or "is" or "s" or "are" or "re" or "was" or "were")) return false;
        var k = j + 1;
        if (w[k] is "to" or "for" or "حق") k++;
        if (k >= i) return false;
        if (w[k] is "احد" or "حد" or "anyone" or "anybody") return i == k + (w[k + 1] is "ثاني" or "غيره" or "else" ? 2 : 1);
        // "I said Anita not Sunita, tell her".
        var name = Tells.Contains(w[i]) && i + 1 < w.Count && w[i + 1] is "him" or "her" or "them" && !(Plain.Contains(w[k]) || Everyday(w[k]) || Nobody.Contains(w[k]) || Wait.Contains(w[k]) || w[k] is "gonna" or "wanna");
        return i == k + 1 && (name || w[k] is "him" or "her" or "them" || ArHim.IsMatch(w[k]) || Sees.One(w[k]) is not null || KinOf(w[k]) >= 0 || (ToSomebody(w[k]) && (Sees.One(w[k][1..]) is not null || KinOf(w[k][1..]) >= 0)));
    }

    /// <summary>A no before the verb, or "yet", "later" and the like up to three words after it.</summary>
    private static bool Held(List<string> w, int i, int from) => Not(w, i, from) || w.Skip(i + 1).Take(3).Any(Wait.Contains);

    /// <summary>
    /// "Send it later", "reply after lunch", "text Anna tonight". The words of the message do not count, so "tell Maiz tomorrow works" goes out now:
    /// the waiting word must come right after the verb or "it", or end the sentence right after who or what is sent.
    /// </summary>
    private static bool Later(List<string> w, int i)
    {
        bool At(int k) => k < w.Count && Wait.Contains(w[k]);
        var next = i + 1 < w.Count ? w[i + 1] : "";
        return At(i + 1) || (next is "it" or "this" or "that" && At(i + 2)) || (w.Count == i + 3 && At(i + 2)) || (w.Count == i + 4 && next is "the" or "my" && At(i + 3));
    }

    /// <summary>
    /// "Tell me what to answer", "a list of the chats to answer", "something to send": what it is for, not an order. Neither is "the chats I
    /// need to answer" or "I forgot to answer Sara", but "I need to answer the chats" is one.
    /// </summary>
    private static bool Purpose(List<string> w, List<int> from, int i) => i > 1 && w[i - 1] == "to" && (w[i - 2] is "what" or "how" or "who" or "whom" or "which" or "when" or "where" or "something" or "anything" or "things"
        or "chats" or "conversations" or "messages" or "customers" or "people" or "list" or "left"
        || (Answers(w[i]) && i > 2 && w[i - 3] is "i" or "we" or "still" && (w[i - 2] == "forgot" || (w[i - 2] is "need" or "have" or "want" or "got" && i - 3 > from[i] && Over(w, from, i + 1)))));

    /// <summary>Nothing follows in this part of the sentence.</summary>
    private static bool Over(List<string> w, List<int> from, int k) => k >= w.Count || from[k] == k;
    private static bool Answers(string word) => word == "answer" || SendVerbs.Contains(word);

    /// <summary>"How do I reply to Sara", "which chats do I need to answer", "will she reply". "Will you" and "why don't you" ask for it.</summary>
    private static readonly Regex Question = Text.Rx(@"^(?:(?:and|ok|okay|hey|also|well) )*(?:has|had|(?:do|have) (?:i|we|they|you|he|she)|(?:should|shall|can|could|will|would|may|must) (?!you\b|u\b)\w+"
        + @"|(?:is|are|was|were|am) (?!it (?:possible|ok)|you able)\w+|(?:(?:whom|whose|what|which|how)(?: \w+){0,3}?|when|where|why) (?:do|does|did|should|shall|can|could|will|would|is|are|was|were|has|have|had) (?!t\b))");

    /// <summary>"Did he reply to Sara", "منو رد عليها" ask. "Who wrote today, answer them" and "did he write and reply to him" also hold an order.</summary>
    private static bool Inquires(List<string> w, int from, int i) => from < i
        && (w[from] is "did" or "does" or "who" or "هل" or "منو" or "مين" or "وش" or "شنو" or "ليش" or "فيه" or "كم" or "جم" or "شكثر" or "متي" or "وين" or "شلون" or "كيف" || (Answers(w[i]) && Question.IsMatch(string.Join(' ', w.Skip(from).Take(i - from)))))
        && !w.Skip(from).Take(i - from).Any(Joins.Contains) && w[i][0] != 'و';

    /// <summary>What can stand between "I'll" and "send": "I'll just check them and press send".</summary>
    private static readonly HashSet<string> Between = new() { "just", "only", "then", "and", "check", "read", "review", "edit", "fix", "look", "at", "over", "through", "it", "them", "go", "ahead", "press", "hit", "click", "tap" };
    private static readonly Regex ArabicWill = Text.Rx("^و?ب(?:رسل|طرش|بعث|بعت|دز|نشر)");

    /// <summary>
    /// "I'll send them", "let me check and send it", "وانا ارسلها", "برسلها انا": the owner does it, so it is no order. Gives the word where
    /// they begin to speak of themselves. "I want to send it" is an order, but not with "myself".
    /// </summary>
    private static int? Mine(List<string> w, List<int> from, int i)
    {
        string At(int k) => k >= from[i] ? w[k] : "";
        var will = ArabicWill.IsMatch(w[i]);
        if (will || Begins(w[i], Arabic[Act.Send]))
        {
            var p = At(i - 1) == "راح" ? i - 1 : i;
            return At(p - 1) is "انا" or "وانا" or "خلني" or "خليني" or "وخلني" or "وخليني" ? p - 1 : will || p < i || (i + 1 < w.Count && w[i + 1] == "انا") ? p : null;
        }
        if (!SendVerbs.Contains(w[i]) && !Tells.Contains(w[i])) return null;
        var k = i - 1;
        while (Between.Contains(At(k))) k--;
        return (At(k - 1), At(k)) switch
        {
            ("i" or "we", "ll" or "will" or "shall" or "should" or "can" or "could") or ("let", "me") => k - 1,
            (_, "lemme" or "gonna") or ("going", "to") => k,
            ("want" or "need" or "have" or "like" or "prefer", "to") when w.Skip(i + 1).Take(5).Contains("myself") => k - 1,
            // "And I send them", "I press send".
            (_, "i" or "we") => k,
            _ => null,
        };
    }

    /// <summary>What stands between "the" and the reply: "the last reply". After "a" it can be any word but a thing of its own: "open a chat, reply to him" without its comma.</summary>
    private static readonly Regex Kind = Text.Rx("^(?:first|second|third|last|latest|next|previous|new|old|other|same|whole|full|final|real|right|wrong|exact|proper|nice|good|great|best|better|quick|short|long|polite|kind|clear|simple|small|brief|warm|formal|friendly|personal|arabic|english|\\w+(?:ful|ive|ed))$");
    private static readonly HashSet<string> Places = new() { "chat", "conversation", "sheet", "note", "table", "file", "page", "tab", "window", "picture", "photo", "video", "song", "list", "document", "app", "reminder", "meeting", "call", "minute", "hour", "second", "while", "and", "then" };
    /// <summary>What is done to a reply that is there.</summary>
    private static readonly HashSet<string> Edits = new() { "read", "open", "show", "see", "hear", "check", "find", "review", "fix", "change", "edit", "correct", "improve", "translate", "shorten", "rewrite", "copy", "compare", "summarize", "delete", "need", "want", "get", "have" };

    /// <summary>
    /// "Write a reply", "a nice short reply", "Sara's reply" and "read Omar reply" name a thing, not the act. "Click the send button" does ask for it.
    /// </summary>
    private static bool Noun(List<string> w, int i)
    {
        if (i == 0) return false;
        if (Things.Contains(w[i - 1]) && !(i > 1 && Only(w, i - 2, i))) return !(i > 1 && w[i - 2] is "click" or "press" or "hit" or "tap" or "push" && i + 1 < w.Count && w[i + 1] == "button");
        if (!Written.Contains(w[i]) || Named(w, i)) return false;
        if (Edits.Contains(w[i - 1]) || (i > 1 && (w[i - 1] == "s" || (Edits.Contains(w[i - 2]) && i + 1 == w.Count && w[i - 1] != Site && Person(w, i - 1))))) return true;
        for (int k = i - 2; k >= Math.Max(0, i - 4) && !Places.Contains(w[k + 1]); k--)
            if (w[k] is "a" or "an" || (Things.Contains(w[k]) && w.Skip(k + 1).Take(i - k - 1).All(Kind.IsMatch))) return true;
        return false;
    }

    /// <summary>A name, "him", "my wife" or "the team" stands here. After <paramref name="told"/>, which is said to people only, so does "the landlord".</summary>
    private static bool Person(List<string> w, int i, bool told = false) => i < w.Count && !char.IsDigit(w[i][0])
        && (w[i] is "my" or "our" ? i + 1 < w.Count : w[i] == "the" ? i + 1 < w.Count && (Groups.Contains(w[i + 1]) || (told && !Nobody.Contains(w[i + 1]))) : !Nobody.Contains(w[i]));

    /// <summary>"Tell Maiz", "text the landlord".</summary>
    private static bool Named(List<string> w, int i) => Tells.Contains(w[i]) && Person(w, i + 1, w[i] is "tell" or "text" or "message" or "dm" or "sms");

    /// <summary>"And" is written onto an Arabic word: "وارسلها".</summary>
    private static bool Begins(string word, string[] stems) => stems.Any(s => word.StartsWith(s, StringComparison.Ordinal) || word.StartsWith("و" + s, StringComparison.Ordinal));

    /// <summary>
    /// "Prepare replies and answer politely", "and reply in Arabic", "and answer them all": after what is to be prepared it only says how, so it
    /// is no order to answer. "And answer Omar" and "and answer the chats" are. "Prepare and answer for Omar" is one wish, to prepare.
    /// </summary>
    private static bool How(List<string> w, List<int> from, int i)
    {
        if (w[i] is not ("answer" or "reply" or "respond") && !ArabicAnswer.IsMatch(w[i])) return false;
        if (i > 0 && Drafts.Contains(w[w[i][0] == 'و' ? i - 1 : Math.Max(0, Lead(w, i) - 1)]) && (w[i][0] == 'و' || Joins.Contains(w[Lead(w, i)]))) return true;
        var made = Enumerable.Range(0, i).Any(k => (Writes.Contains(w[k]) || w[k] is "suggest" or "ready") && !Not(w, k, from[k]) && w.Skip(w[k] == "ready" ? 0 : k + 1).Take(i - (w[k] == "ready" ? 0 : k + 1)).Any(x => Written.Contains(x) || Texts.Contains(x)));
        return made && Manner.IsMatch(string.Join(' ', w.Skip(i + 1).TakeWhile((x, k) => from[i + 1 + k] != i + 1 + k && x is not ("then" or "ثم"))));
    }
    private static readonly Regex ArabicAnswer = Text.Rx(@"^و?(?:رد(?:وا)?|جاوب\S*)$");
    private const string Way = @"(?:(?:in|with|as|like|using|by|without|from|based|very|really|so|more|less|nice|kind|short|brief|quick|fast|polite|formal|friendly|warm|simple|well|now|again|(?!(?:em|l|b)ily\b|(?:s|m|h|k|w)\w?lly\b)\w+ly)\b.*)";
    private static readonly Regex Manner = Text.Rx(@"^(?:(?:(?:to )?(?:them|it|him|her|this|that|these|those|each(?: one| of them)?|all of them|all)(?: all)?(?: |$))?(?:$|" + Way + ")"
        + @"|(?:to )?(?:(?:the|my|our|all|every|each|open|waiting|these|those) )*(?:chats?|conversations?|messages?|questions?|customers?|clients?|patients?|people|everyone|everybody) " + Way
        + @"|(?:علي(?:هم|ها|ه))?(?: ?كلهم)?(?: ?(?:ب(?!رسبوند)\S+|مثل|زين|الحين|مع|كانك)\b.*)?)$");

    public static bool ToSend(string text) => Parts(text) is var (w, from) && ToSend(w, from);

    /// <summary>"Write to Maiz that ...", "اكتب لمايز ...", "اكتبي حق سارة ...": a message that goes out, though "write" alone sounds like a draft.</summary>
    public static bool WritesTo(string text) => Parts(text) is var (w, from) && ToSend(w, from)
        && Enumerable.Range(0, w.Count).Any(i => w[i] is "write" or "اكتب" or "واكتب" && !(i + 1 < w.Count && w[i + 1] == "back") && SendsInOtherWords(w, i));

    private static bool ToSend(List<string> w, List<int> from)
    {
        if (Looks(w, from) || Stays.IsMatch(string.Join(' ', w))) return false;
        var (verb, head, start) = Draft(w, from);
        // "Don't send it to Maiz, send it to Khaled": only an order after it counts. "I'll send it myself" is none, and "write it and tell him" is what was held back.
        var kept = Enumerable.Range(0, w.Count).LastOrDefault(i => Kept(w, from, i), -1);
        bool After(int i) => kept < 0 || (i > kept && w[Lead(w, i)] is not ("i" or "ll" or "we" or "will" or "say") && (verb == w.Count || SendVerbs.Contains(w[i]) || Begins(w[i], Arabic[Act.Send])));
        return Enumerable.Range(0, w.Count).Any(i => After(i) && !Not(w, i, from[i]) && !Noun(w, i) && !Purpose(w, from, i) && !Inquires(w, from[i], i) && !Theirs(w, from[i], i) && !Set(w, from[i], i) && !How(w, from, i) && Mine(w, from, i) is null && (i < verb || (i > head && (i < start ? Another(w, from, head, i) : Closes(w, from, start, i))))
            && (Sends(w, i, from[i] == i) || SendsInOtherWords(w, i) || (i < verb && Reaches(w, i, from[i] == i))));
    }

    /// <summary>
    /// A text that is only to be written: "write an email to Sara saying please send the report". Gives the verb, the last word of what is
    /// to be written ("email") and where its own words begin; from there on only "and send it" is for Onyx. All are past the end when
    /// there is none. "Write to Maiz that ..." is a message to him, not a text.
    /// </summary>
    private static (int Verb, int Head, int Start) Draft(List<string> w, List<int> from)
    {
        for (int v = 0; v + 1 < w.Count; v++)
        {
            if (!(Writes.Contains(w[v]) || Opens.Contains(w[v])) || Not(w, v, from[v]) || (Noun(w, v) && w[v - 1] is not ("a" or "an")) || w[v + 1] is "to" or "back") continue;
            // "Write down what I want to tell him": a note.
            var head = w[v + 1] == "down" ? v + 1 : -1;
            for (int k = v + 1; head < 0 && k <= v + 5 && k < w.Count && from[k] == from[v] && !Marks.Contains(w[k]) && !Joins.Contains(w[k]) && w[k] != "to"; k++) if (Written.Contains(w[k]) || (Drafts.Contains(w[v]) && Texts.Contains(w[k]))) { head = k; break; }
            if (head < 0)
            {
                if (w[v] is not ("write" or "type" or "اكتب" or "واكتب")) continue;
                // "Write in the chat that I will send it", "type please send the report", "write that I will send it".
                if (w[v + 1] is "in" or "on" or "into" or "في" or "علي") head = v + 1;
                else if (w[v + 1] is "please" or "i" or "we" || SendVerbs.Contains(w[v + 1]) || Begins(w[v + 1], Arabic[Act.Send]) || (w[v + 1] == "that" && v + 2 < w.Count && w[v + 2] is "i" or "we" or "he" or "she" or "they" or "you" or "the" or "my")) return (v, v, v + 1);
                else continue;
            }
            var start = head + 1;
            while (start < w.Count && !Mark(w, start)) start++;
            if (start < w.Count || Writes.Contains(w[v])) return (v, head, start);
        }
        return (w.Count, w.Count, w.Count);
    }

    /// <summary>
    /// "Don't send it", "wait, don't send" or "لا ترسلها": the owner holds the message back. "Tell her not to send the report", "tell him don't
    /// send it" and "tell him I can't send it" are words of the message. So is "tell Maiz I'm late, I'll send it tomorrow", but not with "myself".
    /// </summary>
    private static bool Kept(List<string> w, List<int> from, int i)
    {
        if (Mine(w, from, i) is { } own) return (All(w, from, i) || (Tells.Contains(w[i]) && w[i + 1] is "him" or "her")) && !Addressed(w, own - 1, from[i])
            && (w.Skip(i + 1).Take(5).Any(x => x is "myself" or "بنفسي") || !Enumerable.Range(0, own).Any(k => Named(w, k) || SendsInOtherWords(w, k) || Marks.Contains(w[k])));
        var arabic = Begins(w[i], Arabic[Act.Send]) || Begins(w[i], ArabicWould);
        if (!(arabic || SendVerbs.Contains(w[i]) || w[i] == "sending") || !Not(w, i, from[i])) return false;
        var no = Enumerable.Range(from[i], i - from[i]).LastOrDefault(k => No.Contains(w[k]) || w[k] == "no", i);
        var p = no;
        do p--; while (p > from[i] && (Softens.Contains(w[p]) || w[p] is "do" or "to"));
        // Where the sentence begins, "I don't want to send it yet" is said to Onyx.
        var begins = p <= from[i] + (w[from[i]] is "but" or "so" ? 1 : 0) || w[p] is "بس" or "لكن";
        if (w[no] is "can" or "cannot" or "won" || (!begins && (w[no] == "ما" || w[p] is "i" or "we" or "he" or "she" or "they" or "you"))) return false;
        if (Addressed(w, p, from[i])) return false;
        return All(w, from, i);
    }

    /// <summary>"Send it", "send them", "send the replies", "ارسلها" and "send" alone: all there is to send. "Send the file" and "send the price" are not.</summary>
    private static bool All(List<string> w, List<int> from, int i) => i + 1 == w.Count || from[i + 1] == i + 1 || Wait.Contains(w[i + 1])
        || (w[i][0] > '\u0600' ? w[i][^1] is 'ه' or 'ا' or 'م' || w[i + 1] is "شي" or "انا"
            : w[i + 1] is "it" or "this" or "that" or "them" or "these" or "those" or "now" or "anything" or "myself" || (i + 2 < w.Count && (Written.Contains(w[i + 2]) || Texts.Contains(w[i + 2])) && Noun(w, i + 2)));

    /// <summary>The person of "tell Maiz", "text my wife", "قول لمايز" or "خبره" stands here, so the message begins after it.</summary>
    private static bool Addressed(List<string> w, int p, int from) =>
        (p > from && (Named(w, p - 1) || (p > from + 1 && Named(w, p - 2) && w[p - 1] is "my" or "our" or "the") || (w[p][0] == 'ل' && ArabicSend.Contains(w[p - 1]))))
        || (p >= from && w[p].Length > 3 && ArabicSend.Contains(w[p]));

    private const string Thing = "(?: (?:it|this|that|them|(?:the|my|your) (?:message|text|email|mail|reply|draft|post|comment|answers|replies|drafts)))?";
    private const string See = "(?:see|check|read|review|hear|view|approve|(?:(?:take|have) a )?look(?: at)?)" + Thing + "(?: over| through)?";
    private const string Unsent = "before (?:(?:(?:you|u) )?(?:send|sending|post|posting|reply|replying|(?:hit|press|click|tap|push)(?:ting|ing|ping)?(?: on)?(?: the)? (?:enter|return|send))|it (?:goes|is sent|gets sent))\\b";
    private const string First = "(?:first(?= \\.|$| (?:and|then|before|please|thanks|ok|okay)\\b)|" + Unsent + ")";
    private const string ArSee = "[ابن]{0,2}(?:شوف|شيك|قرا|راجع|طالع|تاكد)\\S*(?: (?:عليها|عليه|منها|منه|الرساله|الردود))?";
    private const string ArBefore = "قبل (?:(?:ما|لا|ان) )?(?:ترسل|تبعث|تبعت|تطرش|تدز|ترد|ارسال|الارسال|تروح|تنرسل|تضغط|تدوس|تكبس)";
    private const string ArFirst = "(?:اولا?(?= \\.|$| (?:قبل|ثم|بعدين|وبعدين|وارسل|لو سمحت))|" + ArBefore + ")";
    private static readonly Regex Look = Text.Rx("\\G(?:(?:(?:can|could|would) you )?(?:(?:let me|lemme) (?:just )?" + See + "|(?:show|read) (?:me" + Thing + "|(?:it|them) (?:back )?to me)) " + First
        + "|i (?:(?:want|need|have|d like|would like) to|wanna) " + See + " " + Unsent
        + "|(?:wait|stop|pause|hold on|hold off)(?: \\w+){0,3}? " + Unsent + "|و?(?:وقف|اوقف|انطر|انتظر|اصبر|استني)\\S* " + ArBefore
        + "|(?:ask|check with|confirm with) me " + First + "|leave (?:the )?sending"
        + "|(?:answer|reply|respond|write|send|type|leave|keep|save|put)(?: [^. ]+){1,8}? (?:as (?:a )?drafts?|unsent)\\b"
        + "|(?:خل|خلي|خلو)(?:ه|ها|هم) ك?مسود|كمسود"
        + "|و?(?:(?:خلني|خليني) " + ArSee + "|(?:وريني|ورني|ارني)(?: (?:اياها|اياه|الرساله|الردود))?) " + ArFirst
        + "|و?(?:(?:ابي|ابغي|ابغا|لازم|ودي) )?" + ArSee + " " + ArBefore + ")");
    /// <summary>What comes after one of these is about somebody else, or part of what is said to them: "to let me see it first".</summary>
    private static readonly HashSet<string> Others = new() { "to", "can", "could", "will", "would", "should", "must", "ll", "t", "not", "never", "always", "he", "she", "they", "we", "you", "who", "if" };

    private const string Enter = "(?: on| علي)?(?: the)? (?:enter|return|send|انتر|ارسال|الارسال)\\b";
    private const string Them = "(?:them|it|all(?: of (?:them|it))?|everything|these|those|that|this|the (?:chats?|messages?|reply|replies|answers?|texts?|emails?|customers|patients|people))";
    private const string Ill = "(?:i ll|i will|i can|i want to|i d rather|i d prefer to|i prefer to|let me|lemme|i m going to|i m gonna|gonna|i need to|i have to|i should)";
    private const string ArMine = "و?(?:انا|خلني|خليني|خلوني) (?:راح )?[ابي]{0,2}";
    /// <summary>"Don't press enter", "I press send", "as a draft": nobody writes this to a friend.</summary>
    private static readonly Regex Press = Text.Rx("\\G(?:(?:don t|dont|do not|not|never|without|no)(?: \\w+){0,2}? (?:press|hit|click|tap|push)(?:ing|ting|ping)?" + Enter
        + "|i (?:(?:ll|will|can|want to|would like to|d like to) )?(?:just )?(?:press|hit|click|tap|push)" + Enter
        + "|(?<!\\b(?:saved?|keep|kept|leave|left|write|wrote|put|have|has) \\w+ )as (?:a )?drafts?(?= \\.|$| (?:only|please|first|for now)\\b)"
        + "|و?لا ت(?:ضغط|دوس|كبس)\\S*" + Enter + "|" + ArMine + "(?:ضغط|دوس|كبس)\\S*" + Enter + ")");
    /// <summary>The same in words that can also be those of a message: "only drafts", "wait for my okay", "when I say go", "I'll answer them myself".</summary>
    private static readonly Regex Hold = Text.Rx("\\G(?:(?<draft>(?:only|just)(?: (?:as|in|make|write|type|prepare|save|leave|keep))?(?: (?:them|it|the|some|me))?(?: as)? (?:a draft|drafts)|drafts? only"
        + "|(?:make|keep|leave|save|put|turn|hold)(?: just| only)? " + Them + "(?: all)?(?: just| only)?(?: as| into| in)?(?: the| a| my)? drafts?)\\b(?!(?: \\.)? (?:and|then)(?: then)? send\\b)"
        + "|(?:leave|keep|hold|save) " + Them + "(?: all)? (?:unsent|back|in the box(?:es)?)\\b|(?:but|and|all) unsent\\b"
        + "|(?:i|i d like to|i would like to|" + Ill + ") (?:do|handle|take care of|make) (?:the |all the |all )?sending\\b"
        + "|(?:wait|hold on|hold off|hold it|hold them)(?: \\w+){0,3}? (?:for my (?:okay|ok|go|approval|signal|word|yes|confirmation|permission|check|review)\\b|for me to \\w+)|(?<all>wait for me)(?= \\.|$)"
        + "|(?:till|until|unless|once|after|when|(?<=\\b(?:not|t|never|nothing)\\b(?: \\w+){0,4} )before) i (?:say|tell|give|approved?|ok|okay|confirm(?:ed)?|check(?:ed)?|read|see|saw|look(?:ed)?|review(?:ed)?|agreed?|allow|ve \\w+)\\b"
        + "|" + Ill + " (?:(?:answer|reply|respond|write|send)|(?:\\w+ (?:to )?){1,2}?" + Them + "(?: all)?) myself\\b"
        + "|(?<!\\b(?:و?ارسل|و?ابعث|و?ابعت|و?طرش|و?دز) )(?:بس |فقط |ك)?مسود(?:ه|ات)(?= \\.|$| بس| فقط)|بدون (?:ال)?(?:ارسال|دز|طرش)|الارسال (?:علي|لي)(?= \\.|$)"
        + "|و?(?:انطر|انتظر|استني|اصبر)\\S* (?:موافقتي|كلمتي|اوكي|ردي|لين|لما|حتي|لحد)|(?:لين|لما|حتي|لحد ما|اذا|بعد ما) (?:انا )?(?:اقول|اوافق|وافقت|اشوف|اشيك|شيكت|اقرا|اعطيك|اراجع|قلت)\\S*"
        + "|" + ArMine + "(?:رسل|طرش|بعث|بعت|دز|نشر)\\S*)");
    // The owner takes the sending back in more ways than a list of sentences can hold, so these go by what the parts of it mean.
    private const string Few = "(?: [^. ]+){0,3}?", Some = "(?: [^. ]+){0,7}?";
    private const string Of = "(?:the |all |all the |all of |all of the |your |my |those |any of |any of the |each of |every )*";
    private const string Texted = "(?:them|it|those|these|everything|anything|all|each(?: one| of them)?|every (?:one|single one|reply|answer|message)|any(?: one| of them)?|answers?|repl(?:y|ies)|messages?|drafts?|texts?)";
    private const string Judge = "(?:see|check|read|review|approve|look|confirm|verify|inspect|edit|correct|proofread|double check|go (?:through|over)|sign off|(?:have|take|get) an? (?:\\w+ )?look)";
    private const string Away = "(?:go|goes|going|leaves?|out|sent|sends?|posted|published|delivered)\\b";
    /// <summary>Nothing goes out before he has done or said something, or it stays where it is.</summary>
    private static readonly Regex Reserve = Text.Rx("\\G(?:"
        // "Hold them till I come back", but not "answer them until I come back" nor "don't stop until I say so".
        + "(?:hold|keep|leave|save|park|wait|stays?|rest|don t(?! (?:stop|finish|quit|forget|wait))|do not(?! (?:stop|finish|quit|forget|wait))|never|nothing|none|not)" + Some + " (?:till|til|until|unless|before|without)" + Few + " (?:i|my|me|we)\\b"
        + "|before (?:you |u )?(?:send|post|reply|answer|press|hit|click)\\w*" + Few + " (?:i (?:want|need|have|must|will|ll|like)|let me|show me|ask me|tell me|call me|read (?:it|them) to me|wait|check with me)\\b"
        + "|before (?:it|they|them|that|those|any\\w*|each|every\\w*|one|all|the)" + Few + " " + Away
        + "|(?:don t|do not|never|nothing|none|no \\w+)(?: (?:of|should|must|can|may|will|is|are|to|be|gets?|them|it|those|one|the|answers?|replies|messages?))* (?:go(?:es)?(?: (?:out|through|anywhere|yet))?|get out|sent|delivered|leaves?(?! (?:any\\w*|out|some|the|it|them|him|her|blank|a|that|this)\\b))\\b"
        + "|(?:don t|do not|never) let" + Few + " (?:go|out|leave|through)\\b"
        + "|(?:hold|park|freeze) " + Of + Texted + "\\b|(?:wait|hold off|hold on|hold back|careful) (?:with|on) (?:the )?(?:sending|send|enter)\\b"
        + "|(?<!\\b(?:t|not|never) )(?:keep|leave|save|put|store) " + Of + Texted + "(?: (?:all|both|just|only|all of them))* (?:unsent|there|here|open|ready|waiting|aside|back|pending|parked|for (?:me|later|now|tonight|tomorrow|\\w+day|the morning)|with me|to me|till|til|until|where|"
            + "as (?:they are|it is|is|drafts?|a draft)|(?:in|inside|on) (?:the |a |my )?(?:box(?:es)?|fields?|drafts?|chats?|text ?box(?:es)?|window|screen|hold|queue|page|side))\\b"
        + "|(?:leave|keep) (?:[^. ]+ ){1,5}?(?:to|for) me(?= \\.|$)|(?:the )?(?:sending|send|last (?:click|step|part|button)|final (?:click|step|part|button)|enter)(?: \\w+){0,2} (?:is|s) (?:mine|my (?:job|part|thing)|for me|on me)\\b"
        + "|(?:just|only|simply)(?: \\w+ly)? (?:write|type|draft|prepare|compose|fill)(?: (?:them|it|those|these|the|in|down|all|answers?|replies|text|your|box(?:es)?|fields?|chats?))*(?= \\.|$| (?:and don|but|for now|there|here|don t|no|without|then i)\\b)"
        + "|(?:let me|lemme|(?:i|we)(?: (?:want|need|have|like|d like|would like|wanna|gonna|must|should|will|ll|m going|prefer|love|always|still|first))*(?: to)?)(?: (?:just|quickly|personally|first|still|also))* " + Judge
            + "(?=(?: [^. ]+){0,5} (?:first|before|each|every\\w*|all|answers?|replies|drafts?|messages)\\b)"
        // The same in Arabic.
        + "|(?:و?(?:خلني|خليني|ابي|ابغي|ابغا|لازم|ودي|احب) )(?:\\S+ )?[ان](?:شوف|شيك|قرا|راجع|طالع|تاكد|وافق)\\S*(?= \\.|$| (?:كل|عليهم|عليها|عليه|الردود|الرد|قبل|اول|اولا|بنفسي)\\b)"
        + "|قبل (?:(?:ما|لا|ان) )?[يت]\\S*(?:رسل|طلع|روح|طرش|دز|بعث|نشر|ضغط|دوس|كبس)\\S*(?=" + Some + " \\S*(?:شوف|شيك|قرا|راجع|طالع|تاكد|وافق|وري|راو|ارن|خبرن|قولي|كلمن))"
        + "|و?(?:خل|خلي|خلو|اترك|حط|حطي)(?:ه|ها|هم)?(?: (?:ال)?(?:ردود|رد|رسايل|رسائل|رساله|مسج|مسجات|كل|كلهم|كلها|شي))* (?:ك?(?:مسود|درافت)\\S*|مكان\\S*|(?:ب|في )(?:ال)?(?:خانه|خانات|بوكس|صندوق|مربع|درافت\\S*|مسود\\S*|شاشه|شات)|(?:علي )?(?:ال)?جنب|جاهز\\S*|عندي|معلق\\S*|واقف\\S*|لبعدين|لين|لما|لحد|بدون|مثل ما هم)"
        + "|(?:خل|لا|ما|محد|ولا|انطر|اصبر|وقف|استني)\\S*" + Some + " (?:لين|الين|لما|لحد|حتي|الا اذا|الا لما|قبل لا|قبل ما) (?:ما )?(?:انا|اني|[ان](?:رجع|وصل|شوف|شيك|قرا|راجع|طالع|قول|وافق|عطيك|كون|جي|رد|خلص|تاكد))\\S*"
        + "|(?:لا|ما|محد|ولا شي) [ي]\\S*(?:طلع|روح|نرسل|وصل)\\S*(?= \\.|$| (?:شي|ولا|اي|منهم|قبل|الا|بدون)\\b)"
        + "|بس (?:اكتب|جهز|حضر|عب)(?:ه|ها|هم|ي)?(?= \\.|$| (?:و|بس|الردود|الرد|بدون)\\S*)|(?:و?(?:الباقي|الارسال|الدز|الضغطه|خل(?:ه|ها|هم))) (?:علي|عندي)(?= \\.|$)|ك?درافت\\S*(?= \\.|$| بس)"
        + ")");
    /// <summary>Not now, or he first makes sure himself. In a message to somebody these can be its words, but not after "email Sara the file".</summary>
    private static readonly Regex Defer = Text.Rx("\\G(?:not (?:now|yet|today|tonight|right now|right away|immediately)\\b|مو (?:الحين|الان|اليوم|هالحين|هسه)(?= |$)"
        + "|(?:(?:let me|lemme|i (?:must|should|(?:have|need|want|got) to))(?: (?:first|just|quickly|still))* (?:check|see|read|look|review)|(?:let me|lemme|i (?:ll|will|must|should|(?:have|need|want|got) to))(?: (?:first|just|quickly|still))* (?:ask|think|confirm|make sure|find out|verify|decide|call))\\b"
        + "|(?:مو|ماني|مب) متاكد\\S*|ما ?ادري\\b|(?:i m |i am |am )?not sure\\b|(?:خله|خلها|خلهم) (?:شوي|بعدين)(?= \\.|$)|(?:خل|خلني|خليني|لازم|ابي|راح|انا) ?[ابن]{0,2}(?:تاكد|شوف|شيك|سال|راجع|فكر|قرا|طالع)\\S*|ب(?:تاكد|شوف|شيك|سال|راجع|فكر)\\S*"
        + "|(?:خلاص )?انا (?:راح )?[ابي]{0,2}(?:كلم|قول|خبر|بلغ|تصل|راسل)\\S*"
        + "|(?:give|hand) me (?:the |all the |your )?(?:text|words?|answers?|repl(?:y|ies)|drafts?|messages?)\\b|(?:عطني|اعطني|عطيني|هات) (?:ال)?(?:نص|كلام|رد|ردود|رساله|مسج)(?= |$)"
        + "|show me(?! (?:the |my |all |new |open |all the )*(?:messages|chats|conversations|inbox)\\b)" + Few + " (?:first|before)\\b|(?:(?:must|should|(?:has|have|needs?) to) )?(?:pass|go|come|run) (?:by|through|past) me\\b|(?:الا )?(?:بموافقتي|باذني|بعد موافقتي)(?= |$))");
    /// <summary>These cannot be words for somebody else: "sorry, only write it", "بس خل اشوف الكلام اول".</summary>
    private static readonly Regex Surely = Text.Rx("\\G(?:(?:sorry|no|wait|actually|i mean|i meant)(?: (?:sorry|no|wait|actually|i mean|i meant))* (?:just|only) (?:write|type|draft|prepare) (?:it|them|that)(?= \\.|$)"
        + "|بس (?:خل|خلني|خليني) ?[ابن]{0,2}(?:شوف|شيك|قرا|راجع|طالع)\\S*(?: \\S+){0,2} (?:اول|اولا|قبل)(?= |$))");
    /// <summary>It waits for what somebody else does: "if Ali writes again tell him". "When you are done" and "when the sheet is ready" are Onyx's own work.</summary>
    private static readonly Regex Awaits = Text.Rx("^(?:(?:and|ok|okay|also|then|و) )*(?:(?:if|once|when|whenever|as soon as|after|next time)(?! (?:you|i|we|it|there|this|that)\\b)(?: \\w+){1,4}? "
        + "(?:writes?|texts?|calls?|repl(?:y|ies)|answers?|asks?|confirms?|arrives?|comes?|says?|sends?|agrees?|pays?|accepts?|messages?|leaves?|(?:has|have) (?:written|called|replied|answered|asked|confirmed|arrived|come|said|sent|agreed|paid|accepted|left))\\b"
        + "|(?:و?(?:اذا|لما|لو|اول ما|بعد ما|عقب ما|متي ما)) (?:\\S+ ){0,2}?[يت]?(?:رد|كتب|اتصل|تصل|دق|سال|اكد|وصل|وافق|دفع|ارسل|رسل|طرش|جا|جي|قال|قول|كلم|خلص(?<!تخلص(?=(?:ي|ين|ون)? $)))(?:ت|وا?|ون|ني|لي|علي)?(?= ))");
    /// <summary>"Add to my list ...", "take a note ...": what follows is written down, not done.</summary>
    private static readonly Regex Notes = Text.Rx("^(?:(?:and|ok|okay|also|please|و) )*(?:(?:(?:take|make|write|add|create|put|set|leave)(?: me| down)? )?(?:a |an |the |new |another )+(?:note|memo|reminder|task|to ?do)|new (?:note|task|reminder)"
        + "|(?:add|put|write|note|save)(?: this| it| down)? (?:to|in|on|into) (?:my |the )?(?:\\w+ ){0,3}?(?:list|notes?|tasks?|reminders?|calendar)"
        + "|(?:حط|حطي|ضيف|اضف|سجل|اكتب)(?: لي)? (?:ب|في |علي )?(?:ال)?(?:قائمه|ليست\\S*|ملاحظ\\S*|مهام|نوت\\S*|تذكير)(?: (?:ال)?(?:مهام|مهمات))?)(?! (?:and|then|of|about|with|for|ثم|و\\S+)\\b) ");

    /// <summary>The order at i is for another time, or only the text of a note.</summary>
    private static bool Set(List<string> w, int from, int i) => from < i && (w[i - 1] is "اذا" or "لما" or "واذا" or "ولما") || from < i && string.Join(' ', w.Skip(from).Take(i - from)) + " " is var before && (Awaits.IsMatch(before) || Notes.IsMatch(before));

    /// <summary>Somebody hears these words: "tell Maiz ...". "Email Sara the file" names a thing, and what follows it is for Onyx.</summary>
    private static bool Heard(List<string> w, int from, int i) => Enumerable.Range(from, i - from).Any(k => Named(w, k) && w[k] is not ("tell" or "ask") && k + (w[k + 1] is "the" or "my" or "our" ? 3 : 2) is var t && t < w.Count && w[t] is "the" or "my" or "a" or "an" or "our") is var thing
        && Within(w, from, i) && !(thing && !w.Skip(from).Take(i - from).Any(x => x is "tell" or "ask" || Marks.Contains(x)));

    /// <summary>"I want to read it", "let me check them": alone it says so, after the words of a message it can be one of them.</summary>
    private static readonly Regex Peeks = Text.Rx("\\G(?:let me|lemme|(?:i|we) (?:want|need|have|like|d like|would like|wanna|must|should|prefer)(?: to)?|(?:i|we)(?= (?:check|review|approve|read)\\b))(?: (?:just|quickly|personally|first|still|also))* " + Judge + "(?: (?:at|over|through|on))? (?:it|them|those|these)\\b");

    /// <summary>Only words that come after the order can say these: in "answer Omar, I'll do the rest" and "stop writing and answer Sara" the order stands.</summary>
    private static readonly Regex Ends = Text.Rx("\\G(?:(?:stop|quit|cease|halt|pause|enough|no more|hold off(?: on)?)(?: with)?(?: (?:the|all|your|those|these|any|more))* (?:answering|replying|responding|sending|texting|messaging|emailing|writing|replies|answers|responses|messages|texts)\\b"
        + "|(?:stop|cancel|abort|scrap|drop|never ?mind|forget(?: about)?)(?: (?:the|that|this|those|my|your|his|her|last|discord|whats ?app|telegram))* (?:messages?|msgs?|texts?|repl(?:y|ies)|answers?|e ?mails?|dms?|drafts?)\\b|no need to\\b"
        + "|(?:وقف|اوقف|الغ|الغي|كنسل|انس) (?:ال)?(?:رساله|مسج|رد|ردود|رسايل|رسائل)\\b"
        + "|(?:don t|dont|do not|never)(?: \\w+){0,2}? (?:answering|replying|responding|sending|texting|messaging|continue|go on|carry on)\\b"
        + "|" + Ill + " (?:\\w+ (?:to |with |of )?){1,3}?(?:" + Them + "|the rest|the others)(?: myself| from here)?(?= \\.|$)|" + Ill + " take over\\b|(?:leave|keep) (?:" + Them + "|the rest|the others) (?:to|for|with) me\\b"
        + "|(?:وقف|اوقف|بطل|كافي|يكفي|خلاص|بس)(?: عن)? (?:الرد|ردود|الردود|ارسال|الارسال|رسايل|الرسايل|رسائل|الرسائل)\\b|(?:وقف|اوقف|بطل)(?: عن)? (?:رد|ت(?:رد|رسل|جاوب|طرش|دز|بعث|كتب)\\S*)|لا (?:عاد )?(?:تكمل|تستمر)\\S*"
        + "|" + ArMine + "(?:رد|جاوب|كمل|سوي)\\S*(?= \\.|$| علي(?:هم|ها|ه)\\b| الباقي| الكل)|\\S+(?: \\S+){0,2} (?:بنفسي|بروحي)\\b)");

    /// <summary>The words up to here speak to somebody else or are a text: "tell Maiz I'll do it myself". "The chats that are open" is none.</summary>
    private static bool Within(List<string> w, int from, int i) => Enumerable.Range(from, i - from).Any(k => Named(w, k) || (Marks.Contains(w[k]) && !(w[k] == "that" && w[k + 1] is "is" or "are" or "was" or "were" or "has" or "have" or "need" or "came"))
        || w[k] is "خبر" or "وخبر" or "اسال" or "واسال" || (w[k].Length > 3 && ArabicSend.Contains(w[k]) && w[k] != "ردوا")
        // "طرش حق نورة لا تطلعين ...", but not "طرش حق نورة الصور بس لا ...".
        || (k + 3 <= i && w[k + 1] == "حق" && w[k + 3] is "لا" or "اني" or "ان" or "انه" or "اننا" && Begins(w[k], Arabic[Act.Send])) || SendsInOtherWords(w, k));

    /// <summary>Where these words stand in the sentence. A part of it ends with " .".</summary>
    private static IEnumerable<(int At, Match Is)> Find(List<string> w, List<int> from, params Regex[] any)
    {
        var at = new int[w.Count];
        var all = new System.Text.StringBuilder();
        for (int k = 0; k < w.Count; k++)
        {
            all.Append(k == 0 ? "" : from[k] == k ? " . " : " ");
            at[k] = all.Length;
            all.Append(w[k]);
        }
        var text = all.ToString();
        return Enumerable.Range(0, w.Count).SelectMany(i => any.Select(r => (i, r.Match(text, at[i]))).Where(m => m.Item2.Success));
    }

    /// <summary>
    /// "But let me see it first", "show me before you send it", "ask me first", "leave them as drafts", "خلني اشوفها اول": the owner looks
    /// before anything goes out, or sends it himself, whatever else the words say.
    /// "Tell Maiz to let me see it first" and "tell Maiz let me check it first" are words of the message.
    /// </summary>
    private static bool Looks(List<string> w, List<int> from) => Find(w, from, Look, Press).Any(m =>
    {
        var p = m.At - 1;
        while (p >= 0 && Softens.Contains(w[p])) p--;
        return p < 0 || !(Others.Contains(w[p]) || Marks.Contains(w[p]) || Addressed(w, p, 0) || (SendVerbs.Contains(w[p]) || SendCommands.Contains(w[p])) && (p == 0 || Starts.Contains(w[p - 1])));
    }) || Find(w, from, Reserve).Any(m => !Within(w, from[m.At], m.At)) || Find(w, from, Peeks).Any(m => (from[m.At] == m.At || !Enumerable.Range(from[m.At], m.At - from[m.At]).Any(k => Person(w, k + 1) && (Answers(w[k]) || w[k] == "to"))) && !Within(w, 0, m.At))
        || Find(w, from, Surely).Any() || Find(w, from, Defer).Any(m => !Heard(w, 0, m.At) && !(m.At > 0 && Others.Contains(w[m.At - 1])))
        || Find(w, from, Hold).Any(m => !Within(w, m.Is.Groups["all"].Success ? 0 : from[m.At], m.At)
        // "Don't wait for me", "send only the drafts".
        && !(m.At > 0 && (w[m.At - 1] is "t" or "not" or "never" || (m.Is.Groups["draft"].Success && SendVerbs.Contains(w[m.At - 1])))));

    /// <summary>
    /// "Write to Omar that I'm late and wait", "and leave it", "وخلها": it is typed and stays there. In "tell Omar to take the box and leave it"
    /// and "write to him that I'll come and wait" he or I do that.
    /// </summary>
    private static readonly Regex Stays = Text.Rx("^(?!.*\\b(?:(?<!\\b(?:write|back|reply|respond|hi|hello|sorry|thanks|message|text) )to|ll|will|can|could|would|should|must|gonna|please) (?!(?:him|her|them|the|my|our|be)\\b)\\w+(?: \\w+){0,4} and )(?:.*(?:^| )and (?:just )?leave (?:it|that|this)(?: (?:there|here|alone|for now|like that|at that))?|.*\\b(?:write|type)\\b.* and (?:just )?wait)$"
        + "|(?:^| )(?:وخل(?:ي)?(?:ه|ها)(?: (?:مكانها|مكانه|هناك|بس|الحين))?|(?<=\\bو?اكتب\\b.* )وا?(?:نطر|نتظر|صبر))$");

    /// <summary>"And tell him I'm late", "and let her know", "وقل لها" after what is to be written: the owner's own order, so the text goes out.</summary>
    private static bool Order(List<string> w, int i) => !w.Take(i).Any(Drafts.Contains)
        && (w[i] is "وقوله" or "وقولها" or "وقولهم" || (i + 1 < w.Count && w[i] is "وقل" or "وقول" && w[i + 1][0] == 'ل')
            || (Joins.Contains(w[Lead(w, i)]) && (w[i] is "tell" or "ask" || (w[i] == "let" && i + 2 < w.Count && w[i + 2] == "know"))));

    private static bool Mark(List<string> w, int i) => !Order(w, i) && (Marks.Contains(w[i])
        || (i + 1 < w.Count && ((w[i] is "tell" or "ask" or "remind" or "let" && w[i + 1] is "her" or "him" or "them") || (w[i] == "to" && (SendVerbs.Contains(w[i + 1]) || w[i + 1] is "say" or "tell" or "ask" or "remind" or "let")))));

    /// <summary>Before the text's own words: "and tell Maiz", ", message Khaled" and "send it" are requests of their own, "I will send the file" is not.</summary>
    private static bool Another(List<string> w, List<int> from, int head, int i)
    {
        var p = Lead(w, i);
        if (w[i] is "tell" or "ask" or "let" && w.Take(i).Any(Drafts.Contains)) return false;
        return Joins.Contains(w[p]) || w[i][0] == 'و' || (from[i] == p + 1 && Named(w, i)) || Closes(w, from, head + 1, i, false);
    }

    /// <summary>The last word before "please send".</summary>
    private static int Lead(List<string> w, int i)
    {
        do i--; while (i > 0 && Softens.Contains(w[i]));
        return i;
    }

    /// <summary>
    /// "And send it", "then please send it to her now", "وارسله": the text is over. "Saying please sign the form and send it" can also go on
    /// with the text, so it stays a draft, unless the text already has its own "send".
    /// </summary>
    private static bool Closes(List<string> w, List<int> from, int start, int i, bool text = true)
    {
        var arabic = w[i][0] == 'و' ? w[i][1..] : w[i];
        arabic = Arabic[Act.Send].FirstOrDefault(s => arabic.StartsWith(s, StringComparison.Ordinal) && arabic[s.Length..] is "" or "ه" or "ها" or "هم" or "هن");
        if (arabic is null && w[i] is not ("send" or "resend" or "post" or "submit" or "publish" or "tweet" or "share")) return false;
        var p = Lead(w, i);
        var joined = Joins.Contains(w[p]) || w[i][0] == 'و';
        if (p < start - 1 || !(joined || from[i] == p + 1)) return false;

        bool End(int k) => k >= w.Count || Joins.Contains(w[k]) || from[k] == k || (arabic is not null && w[k][0] == 'و');
        var e = i + 1;
        if (!End(e) && w[e] is "it" or "this" or "that") e++;
        else if (!End(e) && w[e] is "the" or "my" && e + 1 < w.Count && Written.Contains(w[e + 1])) e += 2;
        while (!End(e) && Softens.Contains(w[e])) e++;
        if (!End(e) && (w[e] is "to" or "on" or "via" or "from" or "through" or "الي" or "علي" || (arabic is not null && w[e][0] == 'ل'))) for (int most = e + 5; !End(e) && e < most;) e++;
        if (!End(e) || w.Skip(i).Take(e - i).Any(Wait.Contains)) return false;

        if (!text || Enumerable.Range(start, i - start).Any(k => SendVerbs.Contains(w[k]) || Begins(w[k], ArabicWould))) return true;
        return !Enumerable.Range(start + 1, Math.Max(0, p - start - (joined && Joins.Contains(w[p]) ? 1 : 0))).Any(k =>
            (Objects.Contains(w[k]) || (w[k].StartsWith("ال", StringComparison.Ordinal) && w[k].Length > 4 && !Times.Contains(w[k]))) && (Marks.Contains(w[k - 1]) ? !joined : Acts(w[k - 1])));
    }

    /// <summary>It can be a verb that "and send it" goes on from: "sign", but not "signed", "signing", "signs" or "to".</summary>
    private static bool Acts(string word) => !(Before.Contains(word) || word.EndsWith("ed", StringComparison.Ordinal) || (word.EndsWith("ing", StringComparison.Ordinal) && word != "bring") || (word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal)));

    private static bool Sends(List<string> w, int i, bool first)
    {
        var told = i > 0 && (Told.Contains(w[i - 1]) || (i > 1 && w[i - 1] == "you" && w[i - 2] is "did" or "do" or "have" or "had"));
        var named = Named(w, i) && !told && !(i + 2 < w.Count && w[i + 2] is "sent" or "wrote" or "said" or "posted");
        // "Open WhatsApp, answer the chats", "on respond.io answer the chats", but not "prepare the respond.io answer".
        // Speech has no comma in "while I'm on Discord answer the chats".
        var answer = w[i] == "answer" && i > 0 && (first || (w[i - 1] == Site && !(i > 1 && Things.Contains(w[i - 2]))) || (i > 1 && (w[i - 2], w[i - 1]) is ("help", "me") or ("while", "you")) || (i > 1 && w[i - 2] == "you" && w[i - 1] == "can" && (i == 2 || Starts.Contains(w[i - 3]))) || w[i - 1] is "done" or "ready" or "finished"
            // Speech has no comma in "clear the inbox answer everybody" either.
            || (i > 1 && i + 1 < w.Count && w[i + 1] is "them" or "everybody" or "everyone" && !told && !Things.Contains(w[i - 1]) && !Others.Contains(w[i - 1]) && w[i - 1] is not ("did" or "does" or "and"))
            // "Will you answer the chats", "why don't you answer the chats".
            || (i > 1 && w[i - 1] == "you" && (w[i - 2] is "will" or "would" or "could" || (i > 3 && (w[i - 4], w[i - 3], w[i - 2]) is ("why", "don", "t"))))
            || (w.FindLastIndex(i, x => x is "on" or "in" or "while") is >= 0 and var at && at < i - 1 && !told && !Things.Contains(w[i - 1]) && !Others.Contains(w[i - 1]) && w[i - 1] is not (Site or "did" or "does") && i + 1 < w.Count));
        var command = answer || (SendCommands.Contains(w[i]) && (i == 0 || Starts.Contains(w[i - 1])));
        if (!(named || command || SendVerbs.Contains(w[i]) || ArabicSends(w, i, first))) return false;
        // "Send me a summary" and "tell me the time" ask for something to come to the owner.
        if (i + 1 < w.Count && w[i + 1] is "me" or "us" or "لي" or "لنا") return false;
        if (w[i] == "answer" && i + 2 < w.Count && w[i + 1] is "my" or "this" or "a" or "one" && w[i + 2] is "question" or "questions") return false;
        // "قوله بكره اوصل": the person is part of the word, so what follows is the message already.
        return w[i].Length > 3 && ArabicSend.Contains(w[i]) ? !(w.Count == i + 2 && Wait.Contains(w[i + 1])) : !Later(w, i);
    }

    private static readonly Regex Wanted = Text.Rx("^و?(?:ناطر\\S*|[ين]\\S*نطر\\S*|[ين]\\S*نتظر\\S*|منتظر\\S*|وصل\\S*|جا(?:ه|ها|هم|ني|نا)?|لي|لنا|اي|كل|هذا|هال|وين|وش|شنو|اخر|اول|احسن|افضل|نص|فيه|في|بدون|قبل|بعد|مع|عن|من|الي|حق|عند|ابي|ابغي|ابغا|نبي|اريد|ودي|محتاج|احتاج|سو|(?:عط|اعط|جيب|هات|سوي|اكتب|جهز|حضر|اقرا|شوف|غير|عدل|صلح|امسح|احذف|ترجم|انسخ|افتح|قصر|طول|راجع|شيك|ورني|وريني|اقترح)\\S*)$");
    private static readonly Regex Answered = Text.Rx("^(?:علي\\S*|ان\\S*|[بو]\\S*|نعم|لا|اي|ايوه|تمام|اوكي|الحين|الان|فورا|كلهم|شكرا|هلا|مرحبا|قول\\S*)$");
    /// <summary>"رد" is also "a reply": "جهز لي رد على سارة", "اقرا رد سارة", "رد سارة خله اقصر". An order is "رد على سارة", "رد بالعربي" or "رد" alone.</summary>
    private static bool Reply(List<string> w, int i) => w[i] == "رد" && ((i > 0 && Wanted.IsMatch(w[i - 1])) || (i + 1 < w.Count && !Answered.IsMatch(w[i + 1])));

    /// <summary>"دزيت", "ارسلتها": you or I did, or did we.</summary>
    private static readonly Regex Did = Text.Rx("^و?(?:ا?رسل|طرش|دزي?|ا?بعث|راسل|جاوب|نشر|ردي)ت(?:ه|ها|هم)?$");

    private static bool ArabicSends(List<string> w, int i, bool first = false) => !Did.IsMatch(w[i]) && (
        (ArabicSend.Contains(w[i]) && !Reply(w, i)) || (w[i] is "ورد" or "ردي" or "وردي" && i + 1 < w.Count && w[i + 1].StartsWith("علي", StringComparison.Ordinal)) || (w[i].Length > 3 && w[i][0] == 'و' && ArabicSend.Contains(w[i][1..])) || Begins(w[i], Arabic[Act.Send])
        || (i > 0 && ArabicPolite.Contains(w[i - 1]) && Begins(w[i], ArabicWould))
        // "خبر سارة", but not "افتح خبر اليوم": the word is also "news".
        || (w[i] is "خبر" or "وخبر" or "اسال" or "واسال" && (first || i == 0 || w[i][0] == 'و' || Starts.Contains(w[i - 1]) || w[i - 1] is "كمان" or "وكمان" || (i > 1 && w[i - 2] is "بنفس" or "وبنفس" or "تسوي")) && i + 1 < w.Count && !Times.Contains(w[i + 1]) && w[i + 1] is not ("عاجل" or "جديد" or "مهم" or "سار" or "حلو" or "جوجل" or "قوقل" or "شات" or "نفسك")));

    private static readonly Regex Modal = Text.Rx(@"(?<!\b(?:i|we|you|t) )(?<!^)\b(?:(?:should|must|will|would|can|could)(?! (?:i|we|you|u)\b)|has to|have to|needs to|need to|had to|wants to|is going to|is gonna)\b|\b(?:remind (?:me|us)|ذكري?(?:ني|نا))\b");
    /// <summary>"Reem should go to the bank and send Adel the number" is what she does, and "remind me to tell him" what the owner does himself.</summary>
    private static bool Theirs(List<string> w, int from, int i) => from < i && Modal.IsMatch(string.Join(' ', w.Skip(from).Take(i - from)));

    /// <summary>"Let Maiz know", "say hi to Maiz", "write to Maiz", "shoot Maiz a message", and the first three in Arabic.</summary>
    private static bool SendsInOtherWords(List<string> w, int i)
    {
        // "Let him know later" waits, "let him know later is fine" does not.
        bool Ends(int k) => k == w.Count - 1 && Wait.Contains(w[k]);
        bool Near(int from, params string[] any) => w.Skip(from).Take(3).Any(any.Contains);
        if (i > 0 && Told.Contains(w[i - 1])) return false;
        switch (w[i])
        {
            case "let": return Person(w, i + 1, true) && w.FindIndex(i, x => x == "know") is var k && k > i + 1 && k <= i + 4 && !Ends(k + 1);
            case "say":
                if (i + 1 < w.Count && w[i + 1] is "how" or "what" or "when" or "if" or "whether") return false;
                // "Say to Omar that", but not "what did you say to Omar".
                return Enumerable.Range(i + 1, w.Count - i - 1).Any(j => (j > i + 1 || i == 0 || Starts.Contains(w[i - 1])) && w[j] == "to" && Person(w, j + 1) && !Ends(j + 2));
            case "write":
                if (i + 1 < w.Count && w[i + 1] == "back" && ++i + 1 < w.Count && Marks.Contains(w[i + 1])) return true;
                return i + 1 < w.Count && w[i + 1] == "to" && Person(w, i + 2) && !Ends(i + 3);
            case "shoot" or "drop": return Person(w, i + 1) && Near(i + 2, "a", "an") && Near(i + 3, "message", "text", "line", "email", "note", "dm");
            case "خل" or "خلي": return Near(i + 2, "يعرف", "يدري", "تعرف", "تدري", "يعرفون", "يدرون");
            case "سلم": return Near(i + 1, "علي");
            case "اكتب" or "واكتب": return i + 1 < w.Count && (ToSomebody(w[i + 1]) || (w[i + 1] == "حق" && i + 2 < w.Count));
            default: return false;
        }
    }

    /// <summary>"To" is written onto an Arabic word: "لمايز", "له". "لي" is the owner, and the others are no people.</summary>
    private static bool ToSomebody(string word) => word.Length > 1 && word[0] == 'ل' && word is not ("لي" or "لنا" or "لا" or "لو" or "لك" or "لما" or "ليش" or "لان" or "لين" or "لكن" or "لازم");

    /// <summary>Tell, ask and remind, to a man or a woman, with him or her written onto it: "ذكر طارق", "اساليه", "خبري هند".</summary>
    private static readonly Regex ArReach = Text.Rx("^و?(?:خبر|بلغ|علم|نبه|ذكر|اسال|طمن|بشر|اشكر)(?:ي|وا)?(?<one>ه|ها|هم)?$");

    /// <summary>
    /// "Notify Maiz", "thank Maiz for the gift", "write back yes" and the like. These words are used for much else, so they count only as a
    /// command: not in "did you thank Maiz", "I'll notify Maiz myself" or "remind me to call Maiz".
    /// </summary>
    private static bool Reaches(List<string> w, int i, bool first)
    {
        string At(int k) => k >= 0 && k < w.Count ? w[k] : "";
        bool Near(int from, params string[] any) => w.Skip(from).Take(3).Any(any.Contains);
        var command = first || i == 0 || ArabicPolite.Contains(At(i - 1)) || Softens.Contains(At(i - 1)) || Joins.Contains(At(i - 1))
            || At(i - 1) switch { "to" => At(i - 2) is "want" or "like" or "you", "you" => At(i - 2) is "can" or "could" or "would" or "will", var before => Starts.Contains(before) }
            // "After you finish remind Tareq", "عقب ما تخلص ذكر طارق".
            || (At(i - 2) == "you" && At(i - 3) is "after" or "when" or "once") || (At(i - 2) == "ما" && At(i - 1).StartsWith("تخلص", StringComparison.Ordinal));
        if (!command || Later(w, i)) return false;
        if (ArReach.Match(At(i)) is { Success: true } reach) return reach.Groups["one"].Success
            || (i + 1 < w.Count && (Sees.One(At(i + 1)) is not null || KinOf(At(i + 1)) >= 0 || (With.Contains(At(i + 1)) && i + 2 < w.Count))) || (i + 2 < w.Count && Near(i + 2, "ان", "اني", "انه", "انها", "اننا", "انهم", "انك", "بان", "باني", "لا", "ما"))
            // "ذكر الممرضات بالدورة", but not "ذكرى زواجنا باجر", an anniversary.
            || (At(i + 2).StartsWith('ب') && !Wait.Contains(At(i + 2)) && At(i + 2) != "باجر" && (At(i) is "ذكر" or "وذكر" || (At(i) is "ذكري" or "وذكري" && At(i + 1).StartsWith("ال", StringComparison.Ordinal))));
        return At(i) switch
        {
            "notify" or "inform" or "remind" => Person(w, i + 1, true),
            "thank" => Person(w, i + 1, true) && At(i + 1) is not ("god" or "goodness" or "heaven" or "heavens" or "u"),
            "wish" => Person(w, i + 1, true) && Near(i + 2, "a", "an", "the", "all", "well", "good", "happy", "merry", "luck"),
            "update" => Person(w, i + 1) && Near(i + 2, "that", "about"),
            "apologize" or "apologise" => At(i + 1) == "to" && Person(w, i + 2, true),
            "check" => At(i + 1) == "with" && Person(w, i + 2, true) && Near(i + 3, "if", "whether", "about", "that", "when", "what", "where", "how", "why"),
            "get" => At(i + 1) == "back" && At(i + 2) == "to" && Person(w, i + 3, true) && (Near(i + 4, "with", "that", "saying", "and", "about") || Near(i + 3, "customers", "clients", "patients", "people", "everyone", "everybody", "them")),
            "write" => At(i + 1) == "back" && At(i + 2) is not ("" or "to" or "in" or "on" or "into" or "later" or "tomorrow" or "tonight"),
            "start" or "begin" or "keep" or "continue" or "resume" or "go" or "carry" => At(At(i + 1) == "on" ? i + 2 : i + 1) is "answering" or "replying" or "responding",
            "ابدا" or "وابدا" or "كمل" or "وكمل" => At(i + 1) is "الرد" or "بالرد",
            "say" => At(i + 1) is "thanks" or "thank" or "sorry" or "congrats" or "congratulations",
            "قولي" or "وقولي" => ToSomebody(At(i + 1)) || (At(i + 1) == "حق" && i + 2 < w.Count),
            "عطه" or "عطها" or "عطهم" or "اعطه" or "اعطها" or "اعطهم" => At(i + 1) == "خبر",
            "عط" or "عطي" or "اعط" or "اعطي" => At(i + 2) == "خبر",
            "خله" or "خلها" or "خلهم" => At(i + 1) is "يعرف" or "يدري" or "تعرف" or "تدري" or "يعرفون" or "يدرون",
            "ودي" => (ToSomebody(At(i + 1)) && Near(i + 2, "رساله", "مسج", "ايميل")) || (At(i + 1) is "رساله" or "مسج" or "ايميل" && ToSomebody(At(i + 2))),
            _ => false,
        };
    }

    // ---- who -----------------------------------------------------------------------------------------------------

    private static readonly HashSet<string> Crowd = new(Groups) { "everyone", "everybody", "all", "both", "folks", "people", "them", "gc", "قروب", "جروب", "مجموعه", "شباب", "ربع", "كل", "جميع" };

    /// <summary>"The team", "للقروب": more than one person.</summary>
    private static bool Many(string word) => Crowd.Contains(word) || (word.Length > 3 && Crowd.Contains(Regex.Replace(word, "^و?(?:لل|ال|بال)", "")));

    /// <summary>
    /// Whether the words that <paramref name="words"/> hold, newest first, are meant for the group with this name: they say its whole name, or
    /// name no person. "Tell Maiz" is not for "Maiz Birthday"; "tell the birthday group" and "send it here" are.
    /// </summary>
    public static bool ForGroup(IReadOnlyList<string> words, string group)
    {
        var parts = Words(group);
        foreach (var text in words)
        {
            var w = Words(text);
            if (Whole(w, parts)) return true;
            if (Enumerable.Range(1, Math.Max(0, w.Count - 1)).Any(i => One(w, i, parts))) return false;
            if (w.Any(Many)) return true;
        }
        return true;
    }

    /// <summary>One person who gets the message stands here: "tell Maiz", "قول لمايز", and "message Maiz" when the group is called after Maiz.</summary>
    private static bool One(List<string> w, int i, List<string> group)
    {
        var at = w[i] is "the" or "my" or "our" ? i + 1 : i;
        if (at >= w.Count || Many(w[at]) || (at + 1 < w.Count && Many(w[at + 1]))) return false;
        var to = ToSomebody(w[at]);
        var part = group.Any(g => Sees.Alike(to ? w[at][1..] : w[at], g));
        return w[i - 1] switch
        {
            "tell" or "ask" => Person(w, i, true) && w[i] is not ("him" or "her"),
            "قول" or "وقول" or "قل" or "وقل" or "قولي" => to && w[at] is not ("له" or "لها" or "لهم"),
            "خبر" or "وخبر" or "اسال" or "واسال" or "بلغ" or "وبلغ" => true,
            // "Message running late" names nobody, so after any other verb it has to be a word of the group's name.
            var verb => part && (to || Tells.Contains(verb) || verb is "to" or "let" or "notify" or "inform" or "remind" or "thank" or "wish"),
        };
    }

    /// <summary>The words say this whole name, in Arabic or Latin letters: "tell Maiz Birthday".</summary>
    public static bool Says(string text, string name) => Whole(Words(text), Words(name));

    private static bool Whole(List<string> w, List<string> name)
    {
        w = w.Where(x => x != "and").ToList(); name = name.Where(x => x != "and").ToList();
        return name.Count > 0 && Enumerable.Range(0, Math.Max(0, w.Count - name.Count + 1)).Any(s => name.Select((n, k) => (n, k)).All(p =>
            w[s + p.k] is var x && (x == p.n || Sees.Alike(x, p.n) || (x.Length > 2 && x[0] is 'ل' or 'و' && Sees.Alike(x[1..], p.n)))));
    }

    /// <summary>
    /// The words that may name who an email goes to: not the everyday ones, and none of the text after "saying" but for "and cc Khaled".
    /// "To" and "and" are written onto Arabic words, so these come without them too.
    /// </summary>
    public static IEnumerable<string> People(string text)
    {
        var w = Words(text);
        var start = w.FindIndex(Marks.Contains);
        var last = -2;
        for (int i = 0; i < w.Count; i++)
        {
            // "To Sara Ahmed and Khaled" names all three.
            var also = last == i - 1 || (i > 0 && (w[i - 1] is "to" or "cc" or "bcc" or "add" or "include" or "copy" || (w[i - 1] == "and" && last == i - 2)));
            if (Everyday(w[i]) || !(start < 0 || i < start || also || ToSomebody(w[i]))) continue;
            last = i;
            yield return w[i];
            if (w[i].Length > 2 && w[i][0] is 'ل' or 'و') yield return w[i][1..];
        }
    }

    private static bool Everyday(string word) => Nobody.Contains(word) || SendVerbs.Contains(word) || SendCommands.Contains(word) || Written.Contains(word) || Writes.Contains(word)
        || Opens.Contains(word) || Starts.Contains(word) || Softens.Contains(word) || Things.Contains(word) || Marks.Contains(word) || No.Contains(word) || Wait.Contains(word);

    /// <summary>"Close them when you are done" and "snooze it until tomorrow" are orders all the same.</summary>
    private static bool Off(Act act, List<string> w, int i, int from) => act >= Act.Close ? Not(w, i, from) : Held(w, i, from);

    private static bool Said(Act act, string text)
    {
        if (act == Act.Send) return ToSend(text);
        var (w, from) = Parts(text);
        // "Just discard it" says it too.
        if (act == Act.Unsaved) return Unsaved.IsMatch(string.Join(' ', w)) || Said(Act.Remove, text);
        if (Verbs.TryGetValue(act, out var verbs))
            for (int i = 0; i < w.Count; i++) if (verbs.Contains(w[i]) && !Off(act, w, i, from[i]) && (act == Act.Template || !Noun(w, i))) return true;
        if (Arabic.TryGetValue(act, out var stems))
            for (int i = 0; i < w.Count; i++) if (Begins(w[i], stems) && !Off(act, w, i, from[i])) return true;
        return Phrased(act, w, from) == true;
    }

    /// <summary>
    /// <paramref name="words"/> are the owner's words that count for this request: the request itself, the request a question
    /// was about, and the one before it when this one goes on from it. The newest one wins: "don't send it" takes back "send it".
    /// </summary>
    public static bool For(Act act, IReadOnlyList<string> words)
    {
        if (act == Act.Agree) return new[] { Act.Send, Act.Remove, Act.Unsaved, Act.Pay, Act.Grant, Act.Power, Act.Off, Act.Change }.Any(a => For(a, words)) || words.Any(t => Words(t).Any(x => x == "confirm" || Begins(x, Confirms)));
        for (int i = 0; i < words.Count; i++)
        {
            if (Said(act, words[i])) return act != Act.Send || !Adds(words, i);
            if (Refuses(act, words[i])) return false;
        }
        return false;
    }

    /// <summary>
    /// "Tell him I'm sorry too", "say thanks as well" and "reply in Arabic" after "prepare a reply to Omar" say what the draft is to hold, and it
    /// stays one. "Send it", a yes before them, or somebody else's name sends.
    /// </summary>
    private static bool Adds(IReadOnlyList<string> words, int at)
    {
        var (w, from) = Parts(words[at]);
        if (Enumerable.Range(0, w.Count).Any(i => (SendVerbs.Contains(w[i]) && w[i] is not ("reply" or "respond") || Begins(w[i], Delivers)) && Sends(w, i, from[i] == i) && !Not(w, i, from[i]) && Mine(w, from, i) is null
            && (!Within(w, 0, i) || Closes(w, from, 1, i)))) return false;
        var older = words.Skip(at + 1).ToList();
        var draft = older.FindIndex(Unsends);
        if (draft < 0 || older.Take(draft).Any(GoesAhead) || For(Act.Send, older)) return false;
        return !Otherwise(words[at], older.Take(draft + 1).ToList());
    }
    /// <param name="before">The words of the request before it, the newest first.</param>
    public static bool Adds(string text, IReadOnlyList<string> before) => ToSend(text) && !Which.Elsewhere(text, before) && Adds(before.Prepend(text).ToList(), 0);
    private static readonly string[] Delivers = { "ارسل", "ابعث", "ابعت", "طرش", "دز", "انشر" };

    /// <summary>The words ask for a text that nobody gets yet. A note is no message.</summary>
    private static bool Unsends(string text)
    {
        var (w, from) = Parts(text);
        var (verb, head, _) = Draft(w, from);
        return (verb < w.Count && w[head] is not ("note" or "down")) || Looks(w, from) || Stays.IsMatch(string.Join(' ', w))
            || Enumerable.Range(0, w.Count).Any(i => Prepares(w, from, i) || (Kept(w, from, i) && w.Any(x => Wait.Contains(x) || Writes.Contains(x) || Tells.Contains(x))));
    }

    /// <summary>
    /// "No, just prepare them" and "now prepare a reply to Omar" after "tell Maiz I'm late": that order does not count for this text. "Write
    /// that I'm late" may only correct the text, so there it does.
    /// </summary>
    private static bool Prepares(List<string> w, List<int> from, int i) => !Not(w, i, from[i]) && !Noun(w, i)
        && (Drafts.Contains(w[i]) ? i + 1 == w.Count || from[i + 1] == i + 1 || w[i + 1] is "it" or "them" || Draft(w, from).Verb == i || (i + 2 < w.Count && How(w, from, w[i + 1][0] == 'و' ? i + 1 : i + 2)) : Begins(w[i], new[] { "جهز", "حضر" }) && w[i][^1] is 'ه' or 'ا' or 'م');

    /// <summary>The words name the act and hold it back.</summary>
    internal static bool Refuses(Act act, string text)
    {
        var (w, from) = Parts(text);
        if (act == Act.Unsaved) return Keeps.IsMatch(string.Join(' ', w)) || Refuses(Act.Remove, text);
        if (act == Act.Send && (Second.IsMatch(string.Join(' ', w)) || Stays.IsMatch(string.Join(' ', w)) || Looks(w, from) || Find(w, from, Ends).Any(m => !Within(w, from[m.At], m.At)) || Enumerable.Range(0, w.Count).Any(i => Kept(w, from, i) || Prepares(w, from, i)))) return true;
        bool Names(int i) => act == Act.Send
            ? SendVerbs.Contains(w[i]) || w[i] == "answer" || (Named(w, i) && !Noun(w, i)) || ArabicSends(w, i) || Begins(w[i], ArabicWould) || Reaches(w, i, true)
            : Verbs.TryGetValue(act, out var v) && v.Contains(w[i]) || Arabic.TryGetValue(act, out var stems) && Begins(w[i], stems);
        return Phrased(act, w, from) == false || Enumerable.Range(0, w.Count).Any(i => Names(i) && Off(act, w, i, from[i]));
    }

    // "Why don't you save it" and "I'm not sure, save it" do save.
    private static readonly Regex Unsaved = Text.Rx(@"\b(?:don ?t|do not|does not|doesn t|not|never|without|no need to|needn t)(?: (?:have to|need to|want to|want|need|even|ever|bother|bother to|it|them|to|be))* (?:sav(?:e|ing|ed)|keep(?:ing)? (?:it|them|the changes|anything))\b|\bno saving\b|\bdon t keep\b"
        + @"|(?<!\S)(?:و?لا|بدون|بلا|من غير|ما|مو)(?: (?:ما|يحتاج|يحتاجه|ابي|ابيك|داعي|لازم))* \S{0,3}حفظ\S*"),
        Keeps = Text.Rx(@"\bsave\b|(?<!\S)و?احفظ");

    private static readonly Regex Closing = Text.Rx(@"(?:\b(?:close|quit|exit|shut)(?: down)?|(?<!\S)و?(?:سكر|اغلق|قفل))\s+(.+?)(?=[\s,]*(?:\b(?:and|but) )?(?:\b(?:don.?t|do not|without|just|never|no need|no saving|discard|throw|you|please|save|then)\b|(?<!\S)و?(?:بدون|بلا|لا|من غير|احفظ)(?!\S))|[.!?؟;]|$)");

    /// <summary>What the words name to be closed: "close Spotify, the windows tab and Notepad" gives the three, "close it" gives "it".</summary>
    public static IReadOnlyList<string> Shuts(string text) => Closing.Matches(Text.Fold(text).ToLowerInvariant()).SelectMany(m => Regex.Split(m.Groups[1].Value, @"\s*[,،]\s*(?:and\s+)?|\s+and\s+|\s+و\s*"))
        .Select(n => Regex.Replace(n.Trim(), @"^(?:the |my |ال)|(?: app| window| program)$", "")).Where(n => n.Length > 0).ToList();

    /// <summary>"Close it and save": these words tell how the question about the changes is answered.</summary>
    public static bool Saves(string text) => Keeps.IsMatch(string.Join(' ', Words(text)));
    /// <summary>All that the words name is to be closed unsaved: none of it is to be saved after all.</summary>
    public static bool NothingSaved(string text) => For(Act.Unsaved, new[] { text }) && !Keeps.IsMatch(Unsaved.Replace(string.Join(' ', Words(text)), " "));

    /// <summary>"Close Paint and close Notepad, don't save": the end of one breath is for every program that it closes, so also for a <paramref name="part"/> that is a job of its own. In "close Paint without saving and close Notepad" it is not the end, and "delete" is no word on saving here.</summary>
    public static bool ShutsUnsaved(string part, string breath) => Shuts(part).Count > 0 && NothingSaved(breath) && string.Join(' ', Words(breath)) is var all
        && Unsaved.Matches(all).Concat(Discard.Matches(all)).Select(m => m.Index).DefaultIfEmpty(-1).Max() is >= 0 and var end && !Shut.IsMatch(all[end..]);
    private static readonly Regex Discard = Text.Rx(@"\b(?:discard|throw away|lose) (?:(?:all|any|the|my|their|unsaved) )*changes\b"), Shut = Text.Rx(@"\b(?:close|quit|exit|shut)\b|(?<!\S)و?(?:سكر|اغلق|قفل)(?!\S)");

    /// <summary>A second thought about what was asked before: "wait ...", "it's the wrong file, cancel it", "leave it, I'll call him".</summary>
    private static readonly Regex Second = Text.Rx("^(?:(?:oh|ok|okay|no|and|but|sorry|so|لا|بس|اوكي) )*(?:leave it(?= i\\b|$)|never ?mind\\b|forget it\\b|(?:wait|hold on|hang on|اصبر|انطر|انتظر|استني|لحظه)(?: (?:please|now|شوي|a \\w+))*$)|\\b(?:cancel|scrap|forget|stop) (?:it|that|this|them)(?: (?:please|now))?$|(?:^| )(?:كنسل|الغ|وقف)(?:ه|ها|هم|يه|يها)(?: الحين)?$");

    /// <summary>The words hold a message back: "don't send it yet", "only prepare it".</summary>
    public static bool Holds(string text) => Refuses(Act.Send, text);

    private static readonly Regex Everything = Text.Rx("^(?:(?:ok|okay|yes|yeah|yep|now|and|please|then|so|just|no|you can|can you|could you|go ahead(?: and)?) )*(?:send|post|submit|publish) (?:(?:them|those|these)(?: all| both)?|it all|both(?: of them)?|everything"
        + "|all(?: (?:of )?(?:them|those|these|it))?|(?:all )?(?:of )?(?:(?:the|my|your|those|these) )?(?:\\w+ )?(?:drafts|answers|replies|messages))(?: (?:now|please|out|off|already|right now|(?:that )?you (?:have )?\\w+))*$"
        + "|^(?:(?:يلا|اي|نعم|اوكي|الحين|تمام|خلاص|زين|لو سمحت) )*(?:ارسل|طرش|دز|ابع[ثت]|انشر)(?:وا?)?(?:هم(?: (?:كلهم|الكل))?| (?:الكل|كل(?: (?:ال)?(?:ردود|رسايل|رسائل|مسودات|مسجات))?|(?:ال)?(?:ردود|رسايل|رسائل|مسودات|مسجات)))(?: (?:كلها|الحين|الان|لو سمحت|يلا))*$");

    /// <summary>"Send them", "send the drafts", "ارسل الردود": all that wait. "Send it" and "send the message" mean one, and never a list.</summary>
    public static bool SendsAll(string text) => Everything.IsMatch(Router.Key(Text.Fold(text)));

    private static readonly HashSet<string> Small = new() { "it", "this", "that", "the", "message", "now", "please", "just", "ok", "okay", "yes", "yeah", "yep", "so", "and", "then", "go", "ahead", "can", "could", "would", "you",
        "press", "hit", "click", "tap", "push", "button", "key", "enter", "return", "to", "الحين", "الان", "يلا" };

    /// <summary>"Reply to it", "جاوبها" and "جاوب الرسالة" ask for an answer that nobody has written yet.</summary>
    private static readonly Regex Replies = Text.Rx("(?:^| )(?:(?:reply|respond) to |و?ت?(?:جاوب|راسل|رد|قول|خبر|بلغ)(?:ه|ها|هم| ال(?!حين|ان)))");

    /// <summary>Only "send it", "click send" or "send the message": the words name neither the text nor who gets it.</summary>
    public static bool Bare(string text)
    {
        var w = Words(text);
        var left = Enumerable.Range(0, w.Count).Where(i => !(Small.Contains(w[i]) || Fillers.Contains(w[i]) || ArabicPolite.Contains(w[i]) || (Written.Contains(w[i]) && Noun(w, i))
            || (w[i].StartsWith("ال", StringComparison.Ordinal) && Written.Contains(w[i][2..])))).ToList();
        return left.Count == 1 && (SendVerbs.Contains(w[left[0]]) || ArabicSends(w, left[0])) && !Replies.IsMatch(string.Join(' ', w));
    }

    private static readonly HashSet<string> Leads = new() { "also", "and", "again", "then", "same", "no", "actually", "instead", "yes", "yeah", "now", "or", "كمان", "ايضا", "بعد" };

    /// <summary>The words go on from the request before them: "also to Khaled", "the second one". Then what was asked before still counts.</summary>
    public static bool Continues(string text)
    {
        var w = Words(text);
        return w.Count > 0 && (w.Count <= 4 || Leads.Contains(w[0]));
    }

    private static readonly HashSet<string> Yes = new() { "yes", "yes please", "yeah", "yep", "yup", "sure", "do it", "yes do it", "go ahead", "yes go ahead", "go on", "ok", "okay", "ok please", "okay please", "ok do it", "please do", "confirm",
        "نعم", "ايوه", "ايوا", "اي", "موافق", "نفذ", "اكد", "تمام" };

    /// <summary>Plain agreement. It counts only for a step that was just left out.</summary>
    public static bool Agrees(string text) => Yes.Contains(Once(string.Join(" ", Words(text)))) || Yes.Contains(Once(Router.Key(Text.Fold(text)))) || Bids(text);
    /// <summary>"Do it. Do it." is one "do it", and "yes yes do it" one "yes do it".</summary>
    private static string Once(string words) => Twice.Replace(words, "$1");
    private static readonly Regex Twice = Text.Rx(@"^(.+?)(?: \1)+(?= |$)");

    private static readonly Regex Praise = Text.Rx("^(?:(?:ok|okay|yes|yeah|it|that|this|all|is|s|looks?|good|great|perfect|nice|fine) )+(?=(?:yes )?(?:go ahead|do it)$)");
    /// <summary>"Yes", "go ahead" and "do it" after a draft send it. "OK" may only mean that the owner has read it.</summary>
    public static bool GoesAhead(string text) => Once(Praise.Replace(string.Join(" ", Words(text)), "")) is var said && (Bids(text) || Yes.Contains(said)) && said is not ("ok" or "okay" or "ok please" or "okay please" or "sure" or "go on" or "تمام");

    /// <summary>The part stands word for word in what the owner said. A job that the AI split off gets only such words, else it may not send, pay or delete.</summary>
    /// <remarks>What stands around it counts too: "send it" in "don't send it", in "I'll send it" and in "tell Maiz to send it" is no order of theirs, and neither is "answer them" before "but don't send".</remarks>
    public static bool Own(string part, string said)
    {
        var (p, _) = Parts(part);
        var (w, from) = Parts(said);
        if (p.Count == 0 || Enum.GetValues<Act>().Any(a => a is not (Act.Send or Act.Agree) && For(a, new[] { part }) && !For(a, new[] { said }))) return false;
        var held = ToSend(part) && !ToSend(said);
        bool Order(int i) => Sends(w, i, from[i] == i) && !Not(w, i, from[i]) && Mine(w, from, i) is null;
        bool Prepare(int i) => Drafts.Contains(w[i]) && !Noun(w, i);
        return Enumerable.Range(0, Math.Max(0, w.Count - p.Count + 1)).Any(s => (w[s] == p[0] || w[s] == "و" + p[0]) && w.Skip(s + 1).Take(p.Count - 1).SequenceEqual(p.Skip(1)) && !Not(w, s, from[s]) && !(ToSend(part) && Theirs(w, from[s], s))
            && (s == from[s] || !(Marks.Contains(w[s - 1]) || w[s - 1] is "i" or "we" or "he" or "she" or "they" or "who" or "ll" or "will" or "did" or "انا" or "وانا" || (s > 1 && w[s - 1] == "to" && w[s - 2] == "me") || Addressed(w, w[s - 1] == "to" ? s - 2 : s - 1, from[s])))
            && !Enumerable.Range(s + p.Count, w.Count - s - p.Count).TakeWhile(i => !Order(i) && !Prepare(i)).Any(i => Kept(w, from, i))
            && (!held || Beside(w, from, s, Prepare)));
    }

    /// <summary>
    /// "Prepare the replies and tell Maiz I'm late": what holds the sentence back is only the draft, and Maiz is not in it. "Draft an email to
    /// Sara and tell her", "don't send anything, prepare them and tell Maiz" and "tell Maiz, but let me see it first" stay held back.
    /// </summary>
    private static bool Beside(List<string> w, List<int> from, int s, Func<int, bool> prepare)
    {
        var k = s + (w[s][0] < '\u0600' ? 1 : w[s] is "خبر" or "وخبر" or "اسال" or "واسال" ? 1 : s + 1 < w.Count && w[s + 1] == "حق" ? 2 : 1);
        if (k < w.Count && w[k] is "my" or "our" or "the") k++;
        if (k >= w.Count || !(w[s][0] < '\u0600' ? Tells.Contains(w[s]) || w[s] == "let" : k == s + 2 || w[s] is "خبر" or "وخبر" or "اسال" or "واسال" || ToSomebody(w[k])) || !Person(w, k, true)
            || w[k] is "him" or "her" or "them" or "everyone" or "everybody" or "all" or "له" or "لها" or "لهم" || w.Take(s).Contains(w[k])) return false;
        if (!(s == from[s] || Joins.Contains(w[s - 1]) || w[s][0] == 'و')) return false;
        var first = Enumerable.Range(0, s).FirstOrDefault(prepare, s);
        if (Enumerable.Range(0, s).Any(i => Kept(w, from, i) && (i < first || (i + 1 < w.Count && w[i + 1] is "anything" or "شي")))) return false;
        var end = Enumerable.Range(s, w.Count - s).FirstOrDefault(i => i > s && prepare(i), w.Count);
        return ToSend(w.GetRange(s, end - s), from.GetRange(s, end - s).Select(f => Math.Max(0, f - s)).ToList());
    }
}
