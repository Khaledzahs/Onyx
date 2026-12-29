using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

public enum OpenTalkKind { Ignore, Stop, Off, Request }

/// <summary>What hands-free does with a whole sentence. <c>Called</c>: only the name, so the request comes next.</summary>
public enum Meant { Drop, Called, Off, Act }

/// <summary>What else the microphone may hear while it is open.</summary>
public enum Nearby { Quiet, Call, Sound }

/// <summary>What hands-free knows when a sentence ends.</summary>
/// <param name="Expecting">A bare "yes" or "no" means something now.</param>
/// <param name="Busy">Something runs that "stop" can end.</param>
/// <param name="Others">The owner is in a call, or the PC plays sound: the words may be somebody else's, or for somebody else.</param>
/// <param name="Many">Several jobs run, so a "wait" is as likely for someone else.</param>
public readonly record struct Moment(bool Expecting = false, bool Busy = false, bool Others = false, bool Many = false);

/// <summary>What to do with words from the always-on microphone, before any model sees them.</summary>
public static class OpenTalk
{
    private static readonly HashSet<string> Fillers = new() { "yeah", "yes", "yep", "no", "nope", "ok", "okay", "um", "uh", "hmm", "mm", "mhm", "mm hmm", "uh huh", "oh", "ah",
        "so", "and", "well", "right", "alright", "all right", "cool", "nice", "wow", "hello", "hi", "hey", "bye", "thanks", "thank you", "i", "you", "the" };
    private static readonly HashSet<string> Greets = new() { "hello", "hi", "hey" };
    private static readonly HashSet<string> Stops = new() { "cancel", "cancel that", "wait", "wait stop", "never mind", "nevermind", "الغاء", "خلاص" };
    private static readonly HashSet<string> Offs = new() { "stop listening", "go to sleep", "hands free off", "turn off hands free", "turn hands free off", "onyx stop listening", "stop hands free" };
    /// <summary>Ending on one of these means the owner is only drawing breath.</summary>
    private static readonly HashSet<string> Unfinished = new() { "and", "then", "the", "a", "an", "to", "for", "of", "in", "on", "with", "my", "or", "um", "uh", "so", "also", "called", "from", "at", "into", "because", "but", "that", "و" };

    private static readonly Regex Again = Rx(@"^(?!no\b)(\w+)(?: \1)+$");

    private static Regex Rx(string p) => new(p, RegexOptions.CultureInvariant);

    public static string Key(string s)
    {
        var sb = new StringBuilder();
        foreach (var r in s.ToLowerInvariant().EnumerateRunes()) sb.Append(Core.Text.Alnum(r) ? r.ToString() : " ");
        return string.Join(" ", Core.Text.Split(sb.ToString(), ' '));
    }

    public static OpenTalkKind Kind(string text)
    {
        var k = Key(text);
        // "Okay okay" says no more than "okay". "No no no" does: something goes wrong.
        if (k.Length == 0 || Fillers.Contains(Again.Replace(k, "$1"))) return OpenTalkKind.Ignore;
        if (Offs.Contains(k)) return OpenTalkKind.Off;
        k = Core.Text.Fold(k);
        return Stops.Contains(k) || Halt.IsMatch(k) ? OpenTalkKind.Stop : OpenTalkKind.Request;
    }

    /// <summary>What may stand before an order and changes nothing: "okay, can you please".</summary>
    internal const string Kindly = "(?:(?:ok|okay|oh|hey|no|hmm?|wait|sorry|actually|(?:that s )?enough|please|just|and|now|well|so|but|onyx|(?:i )?changed my mind|غيرت رايي|i (?:said|say|told you(?: to)?|(?:want|need) you to)|(?:can|could|will|would) you|you (?:can|should|must|need to|have to|better)|"
        + "لا|بس|خلاص|كافي|يكفي|يلا|اقول|قلت(?: لك)?|لو سمحت|رجاء|ممكن|اوكي|طيب|زين|الحين) )*";
    private const string Jobs = "(?:(?:of )?(?:the|your|my|those|these) )?(?:(?:two|three|four|\\d) )?(?:jobs|tasks|work|requests)|(?:two|three|four|\\d)(?: of them)?", ArAll = "(?:كل (?:ال)?(?:شيء?|شغل|مهام|طلبات|اشياء)|الكل|كله|كلهم)";

    /// <summary>"Okay, stop everything please", "stop stop stop", "I said stop", "وقف الحين". Not for "wait": a machine says "please wait" too. "لا توقف" is the opposite.</summary>
    private static readonly Regex Halt = Rx("^" + Kindly + "(?:(?:stop|abort|halt)(?: (?:stop|it|that|this|them|now|please|already|immediately|everything|all(?: of)?|right (?:now|away|there)|at once|there|for now|for a \\w+|a (?:second|sec|minute|moment|bit)|"
        + "thanks|thank you|onyx|i said|(?:doing|working)(?: on)?|typing|clicking|(?:what(?:ever)?|everything|all)(?: that)? you (?:do|(?:are|re) doing)|" + Jobs + "))*"
        + "|(?:cancel|end|kill) (?:everything|them all|all(?: of)?(?: (?:it|this|that|them|" + Jobs + "))?)(?: (?:now|please))*"
        + "|(?:وقف|اوقف|قف|(?<!لا )توقف|ستوب|(?:ا?وقف)(?:ي|وا|ه|ها|هم))(?: (?:وقف|الحين|الان|فورا|بس|خلاص|" + ArAll + "|هذا|شغل(?:ك|هم)?|الشغل|اللي تسويه|لو سمحت|رجاء|عاد|يا اونيكس|اونيكس|شوي))*|(?:كنسل|الغ|الغي|انه)(?:ي|وا)? " + ArAll + "(?: (?:الحين|خلاص|لو سمحت))*)$");

    private static readonly Regex Softly = Rx("^" + Kindly + "(?:wait|hold on|hold up|hang on|enough|that i?s enough|khala+s+|خلاص|كافي|يكفي|بس|اصبر|انطر|انتظر|استني|لحظه|دقيقه)"
        + "(?: (?:wait|enough|up|now|please|(?:a|one|just a) (?:second|sec|minute|moment|bit)|thanks|thank you|خلاص|كافي|يكفي|بس|شوي|عاد|الحين|شكرا|لو سمحت))*$");

    /// <summary>"Wait", "enough", "خلاص": people say it to each other all day. It stops all when it is surely for Onyx.</summary>
    public static bool Soft(string text) => Softly.IsMatch(Core.Text.Fold(Key(text)));

    /// <summary>
    /// The name, as the speech engines write it when somebody says "Onyx" near or far (WindowsCheck --bench --wake). None of these begins an
    /// ordinary sentence. "On X" and "honest" do, so they are left out, though some calls from across the room are written like that.
    /// </summary>
    /// <remarks>"Oni" is what its owner calls it for short, in both alphabets.</remarks>
    internal const string Own = "(?:on{1,2}[iyeu]?(?:x|c|ck?s|ks)|oni|o[dlm][iy]x|(?:[اأإآ]ون[يى]?|ون[يى]|[اأإآ]ن[يى])(?:كس|x)|[اأإآ]ون[يى]|オニ(?:ッ)?クス)";
    private const string Name = @"(?i)^\W*(?:(?:(?:hey|hay|hi|hello|okay|ok|yeah|ya|yo|um|uh|يا|هي|هاي|اوكي)[,.،!\s]+)?" + Own
        // "Hey Onyx" in one word: "Chaonics", "Hayonics", "Chaotics". None of these is a word.
        + @"|(?:ch|[cghp])?ay?o[nt](?:[iy]x|i[ck]s)|(?:hey|hay)[,\s]+[mn]on(?:[iy]x|i[ck]s))";
    private static readonly Regex Bare = Rx(Name + @"\W*$"), NameThenWords = Rx(Name + @"\b[^\w'’]\W*(?=\w)");

    /// <summary>Only the name, so the request comes next.</summary>
    public static bool Calls(string text) => Bare.IsMatch(text);

    /// <summary>The words begin with the name.</summary>
    /// <param name="whole">They paused after these words. Else it is a reading in the middle of the talk, and a bare name may still be half a word.</param>
    public static bool Names(string words, bool whole) => Direct(words) is not null || (whole && Calls(words));

    /// <summary>The request after the name. Then there is no doubt who the words are for.</summary>
    public static string? Direct(string text) => NameThenWords.Match(text) is { Success: true } m ? text[(m.Index + m.Length)..] : null;

    private static readonly Regex NameLast = Rx(@"(?i)^(.*\w)\W+(?:يا\s+)?" + Own + @"\W*$");
    /// <summary>What stands before the name when that comes last.</summary>
    public static string? Before(string text) => NameLast.Match(text) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The owner means the thing under the pointer.</summary>
    public static bool Points(string text) => Regex.IsMatch(text, @"(?i)\b(this|that|these|those|here|there|pointing|looking at|[وبل]?(هذا|هذه|هذي|هذاك|هذيك|ذاك|ذلك|تلك|هنا|هني|هناك))\b", RegexOptions.CultureInvariant);

    /// <summary>The owner is changing the work that is running, such as "no, the other one" or "stop, use Edge instead".</summary>
    public static bool Corrects(string text) => Regex.IsMatch(Key(Core.Text.Fold(text)),
        @"^((oh|ok|okay|hey|sorry|please|and|but) )*(no|nope|not|stop|wait|hold on|actually|cancel|don t|do not|never mind|nevermind|i mean|i meant|wrong|instead|rather|leave (it|that)|forget (it|that))\b|\binstead\b|\bnot (that|this)( one)?$"
        // The same in Arabic, as it is spoken in the Gulf and in Egypt.
        + @"|^(لا|مو|مش|استني|استنا|لحظه|وقف|اوقف|خلاص|انسي|بلاش|غلط|قصدي|اقصد|كنسل)\b|\b(لا خلاص|مو (هذا|كذا)|مش (هذا|ده|كده))$",
        RegexOptions.CultureInvariant);

    /// <summary>The words only make sense after the work that is still running, such as "then send it".</summary>
    public static bool Follows(string text) => Regex.IsMatch(Key(text), @"^(and then|then|after (that|this)|next|when|once)\b", RegexOptions.CultureInvariant);

    /// <summary>A bare command word such as "open" still needs its object.</summary>
    private static readonly HashSet<string> NeedsObject = new() { "open", "close", "search", "play", "type", "write", "click", "send", "find", "show", "make", "create", "set", "go", "switch", "scroll", "select",
        "launch", "start", "quit", "delete", "add", "put", "take", "copy", "paste", "read", "turn", "press", "use", "move", "drag", "tell", "ask",
        "email", "remind", "schedule", "summarize", "please", "could", "would", "where", "how", "why", "who", "افتح", "شغل" };
    /// <summary>A command that ends on one of these, straight after open, launch, switch to or go to, is whole.</summary>
    internal static readonly HashSet<string> AppNames = new() { "notes", "safari", "chrome", "spotify", "mail", "slack", "finder", "terminal", "messages", "calendar", "music", "photos", "settings", "maps", "xcode",
        "zoom", "discord", "notion", "figma", "preview", "reminders", "whatsapp", "brave", "firefox", "arc", "telegram", "youtube", "gmail" };

    private static bool OpensApp(IReadOnlyList<string> words)
    {
        var n = words.Count;
        if (n < 2 || !AppNames.Contains(words[n - 1])) return false;
        return words[n - 2] is "open" or "launch" || (n >= 3 && words[n - 2] == "to" && words[n - 3] is "go" or "switch");
    }

    /// <summary>What stands before "say" when the text comes next: "prepare a draft and say". In "what did she say" the sentence is over.</summary>
    private static readonly HashSet<string> BeforeText = new() { "and", "then", "to", "please", "just", "or", "draft", "message", "reply", "answer", "text" }, Inquiry = new() { "what", "who", "why", "how", "did", "does", "do" };

    private static readonly Regex Hearing = Rx("^(?:(?:hey|hello|hi|ok|okay|so|wait|onyx) )*(?:(?:are )?you (?:(?:still|even) )?(?<it>listening|there|hearing me|awake)(?: to me)?|(?:can|do) you (?:(?:still|even) )?hear me)(?: (?:right )?now)?$");
    /// <summary>"Are you still listening?", and nothing else. No AI has to think about it, and no job that runs gets it as a wish.</summary>
    /// <param name="sure">Certainly meant for Onyx. "Can you hear me?" from the open microphone may be said in a call, "are you listening?" is not.</param>
    public static bool Hears(string text, bool sure) => Hearing.Match(Key(Direct(text) ?? text)) is { Success: true } m && (sure || m.Groups["it"].Value == "listening");

    private static readonly Regex MeOn = Rx(@"(?i)^((?:\W*\b(?:hey|ok|okay|so|and|now|please|onyx|can you|could you)\b)*\W*(?:tell|text|message|dm)\s+)me(\s+on\s+(?:discord|whats ?app|telegram|instagram)\b)(?=\W+(?:that\s+)?(?:i|i['’](?:m|ll|ve|d)|we|we['’](?:re|ll|ve))\b)");
    /// <summary>"Tell me on Discord I'm late": nobody sends themselves news in a chat app. It is the one short name that begins like "me", such as Maiz.</summary>
    /// <param name="names">Those the owner uses.</param>
    public static string Me(string text, IEnumerable<string> names) =>
        names.Where(n => n.Length is > 2 and < 6 && char.ToLowerInvariant(n[0]) == 'm' && "aeiy".Contains(char.ToLowerInvariant(n[1])) && !n.Contains(' ')).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one]
            ? MeOn.Replace(text, m => m.Groups[1].Value + char.ToUpperInvariant(one[0]) + one[1..] + m.Groups[2].Value) : text;

    /// <summary>Seconds of quiet that end a request: long when the sentence is plainly unfinished, short only for a bare "open app". Punctuation from a partial read is a guess, so it never shortens the wait.</summary>
    public static double Pause(string after)
    {
        var words = Core.Text.Split(Key(after), ' ');
        if (words.Count == 0) return 0.8;
        var last = words[^1];
        if (Unfinished.Contains(last) || ((last == "saying" || (last == "say" && (words.Count == 1 || BeforeText.Contains(words[^2])))) && !Inquiry.Contains(words[0]))) return 2.2;
        var tail = after.Trim();
        if (tail.EndsWith(',') || tail.EndsWith("...", StringComparison.Ordinal) || tail.EndsWith('\u2026') || tail.EndsWith('-')) return 1.6;
        // "Join the first Discord" goes on with "server".
        if (NeedsObject.Contains(last) || (words.Count > 2 && AppNames.Contains(last) && words[^2] is "first" or "second" or "third" or "last" or "next" or "other" or "another")) return 1.6;
        return OpensApp(words) ? 0.6 : 0.8;
    }

    private const string Noises = "(?:(?:thank you|thanks)(?: (?:very|so) much| a lot| for (?:watching|listening))?|(?:good ?)?bye|you|the|i|u[mh]+|oh|ah|m+|hm+|and|so|well|شكرا(?: لك| جزيلا| للمشاهده| علي المشاهده)?)";
    private static readonly Regex Phantoms = Rx($"^{Noises}(?: {Noises})*$");

    /// <summary>
    /// What speech recognition writes for a cough, a chair or a breath. Nobody waits for an answer to it, so from the open microphone it is never
    /// words. The name before it changes nothing: that came out of the noise too.
    /// </summary>
    public static bool Phantom(string words) => Phantoms.IsMatch(Core.Text.Fold(Key(Direct(words) ?? words)));

    /// <summary>What to do with a sentence from the open microphone. It needs no name: whose words they are, the AI tells.</summary>
    public static Meant For(string words, Moment m)
    {
        if (Calls(words)) return Meant.Called;
        if (Phantom(words)) return Meant.Drop;
        var direct = Direct(words);
        var (said, named, stops) = (direct ?? words, direct is not null, m.Busy || m.Expecting);
        // "Wait" and "enough" are said to anybody.
        if (!named && Soft(said) && (m.Others || m.Many || !stops)) return Meant.Drop;
        return Kind(said) switch
        {
            // Stopping is always safe, even when a video says it. Closing the microphone is not.
            OpenTalkKind.Stop => stops ? Meant.Act : Meant.Drop,
            OpenTalkKind.Off => named || !m.Others ? Meant.Off : Meant.Drop,
            OpenTalkKind.Request => Meant.Act,
            _ => m.Expecting || (Greets.Contains(Key(said)) && (named || !(m.Others || m.Busy))) ? Meant.Act : Meant.Drop,
        };
    }

    // ---- its own voice in the microphone -------------------------------------------------------------------------------

    private static readonly Dictionary<string, string> Numbers = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty".Split(' ')
        .Select((w, i) => (w, i + 1)).Concat("thirty forty fifty sixty seventy eighty ninety".Split(' ').Select((w, i) => (w, 10 * i + 30))).ToDictionary(x => x.w, x => x.Item2.ToString());

    /// <summary>Only what is heard: "Twelve rows." and "12 rows" are the same.</summary>
    private static string Letters(string s) => string.Concat(Key(s).Split(' ').Select(w => Numbers.GetValueOrDefault(w, w)));

    /// <summary>How many letters have to change until <paramref name="heard"/> is a piece of <paramref name="said"/>.</summary>
    private static int Off(string heard, string said)
    {
        // The piece may begin and end anywhere.
        var row = new int[said.Length + 1];
        for (int i = 1; i <= heard.Length; i++)
        {
            var before = row[0]; row[0] = i;
            for (int j = 1; j <= said.Length; j++)
                (before, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, before + (heard[i - 1] == said[j - 1] ? 0 : 1)));
        }
        return row.Min();
    }

    /// <summary>
    /// These words are a piece of what Onyx says, as speech recognition writes a soft voice: "Note card" for "Notepad", "sent to maize" for "Sent to Maiz".
    /// </summary>
    // shortcut: the shares are tuned on Emma's voice and the Cohere engine (WindowsCheck --bench --echo); tune them again for another voice or engine.
    public static bool Hers(string words, string spoken) =>
        Letters(words) is { Length: > 0 } heard && Letters(spoken) is { Length: > 0 } said && Off(heard, said) <= (heard.Length < 8 ? heard.Length / 4 : Math.Max(3, heard.Length / 4));

    /// <summary>
    /// The words are Onyx's own voice, heard by the microphone: all of what it said, one of its sentences or a long piece of it. A short piece may
    /// be the answer, such as "the budget file" to "the meeting notes or the budget file?".
    /// </summary>
    public static bool Echoes(string words, string spoken) =>
        Hers(words, spoken) && (Core.Text.Split(Key(words), ' ').Count > 4
            || Sentences.Split(spoken).Append(spoken).Any(s => Letters(words).Length >= 0.6 * Letters(s).Length && Hers(words, s)));
    private static readonly Regex Sentences = Rx(@"(?<=[.!?؟])\s+");

    /// <summary>The owner talks to Onyx over its voice, so it should fall silent. "Yeah" and "okay" only say that they listen.</summary>
    /// <param name="words">All that was heard, and that may begin with a piece of what Onyx says.</param>
    /// <param name="whole">They paused. Else the words are read in the middle, and few of them are often wrong.</param>
    public static bool Interrupts(string words, string spoken, bool whole)
    {
        if (Direct(words) is not null) return true;
        var (key, said) = (Key(words), $" {Key(spoken)} ");
        // By the word that carries it: "on" of "hold on" is in much of what it says. "Honestly, stop": the end is the owner's.
        var word = Refuses(words) || Soft(words) ? key.Split(' ').OrderBy(w => w.Length).Last() : key.EndsWith(" stop", StringComparison.Ordinal) ? "stop" : null;
        if (word is not null && !said.Contains($" {word} ", StringComparison.Ordinal)) return true;
        return Kind(words) != OpenTalkKind.Ignore && (whole || (Letters(words).Length >= 8 && key.Contains(' '))) && !Hers(words, spoken);
    }

    /// <summary>What the owner said over Onyx's voice, without the piece of that voice before it: "open Notepad" of "Honestly, open Notepad".</summary>
    public static string Rest(string words, string spoken)
    {
        var (all, said) = (Core.Text.Split(words, ' '), Letters(spoken));
        if (said.Length == 0) return words;
        // Each wrong letter weighs as much as three right ones, or the first words of the owner would go with it.
        int Fits(int n) => Letters(string.Join(' ', all.Take(n))) is var part ? part.Length - 3 * Off(part, said) : 0;
        var most = Enumerable.Range(1, Math.Max(0, all.Count - 1)).Select(n => (n, Fits: Fits(n))).DefaultIfEmpty().MaxBy(x => x.Fits);
        return most.Fits >= 5 && string.Join(' ', all.Skip(most.n)) is var rest && (Kind(rest) == OpenTalkKind.Ignore || Interrupts(rest, spoken, true)) ? rest : words;
    }

    /// <summary>A plain no. It stops what runs, or drops a step that was left out.</summary>
    public static bool Refuses(string text) =>
        new[] { "no", "nope", "no thanks", "don t", "cancel" }.Contains(Key(text)) || Kind(text) == OpenTalkKind.Stop;
}
