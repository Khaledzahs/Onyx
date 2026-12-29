using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>What Onyx says aloud, and how. The pill always shows the whole text.</summary>
public static class Spoken
{
    /// <summary>About half a minute. The owner can talk over it at any time.</summary>
    private const int MostWords = 80;

    private static readonly Regex Lead = Text.Rx(@"^(?:(?:hey|ok|okay|so|and|but|also|then|now|well|please|just|quickly|oh|um|uh|no|yes|yeah|sorry) )+");
    private static readonly Regex Polite = Text.Rx(@"^(?:can|could|would|will) you (?:(?:please|just|quickly|also) )*");
    private static readonly Regex Question = Text.Rx(@"^(?:what|whats|who|whos|whose|which|why|where|how|hows|any|is|isn|are|aren|am|was|were|does|doesn|did|didn|has|had|should|can|could|will|would|might|may"
        + @"|when (?:s|is|are|was|were|am|do|does|did|will|can|could|should|would|has|have)|(?:do|don t|have|haven t) (?:i|we|they|you)"
        + @"|ما|ماذا|ماهو|ماهي|من|منو|متي|اين|وين|كيف|شلون|كم|هل|ليش|ليه|لماذا|شنو|شو|ايش|وش)\b");
    /// <summary>Commands whose only result is words for the owner.</summary>
    private static readonly Regex Wants = Text.Rx(@"^(?:(?:tell|give) (?:me|us)|let me know|i (?:want|need|d like|would like) to know|i wonder|read|summari[sz]e|translate|explain|describe|define|count|calculate|compare"
        + @"|check (?:if|whether|what|who|when|where|how|for)|see (?:if|whether|me|my|this|that|the)|hear|understand|find out|look up"
        + @"|اقرا|لخص|ترجم|اشرح|خبرني|قل لي)\b");

    /// <summary>Speech writes a question mark after a command too: "Open Discord?"</summary>
    private static readonly Regex Command = Text.Rx(@"^(?:open|close|launch|quit|play|pause|scroll|click|press|type|write|search|go (?:to|back)|switch|move|minimi[sz]e|maximi[sz]e|put|turn|set|make|create"
        + @"|add|copy|paste|save|delete|remove|rename|download|mute|show|find|bring|افتح|شغل|سكر|اغلق|اكتب|ابحث)\b");
    private static readonly Regex Breaks = Text.Rx("[.,;:?!،؛؟]+");

    private static string Start(string words) => Lead.Replace(OpenTalk.Key(Text.Fold(words)), "");
    private static bool Inquires(string start) => Question.IsMatch(start) && !Polite.IsMatch(start);

    /// <summary>
    /// Part by part: "did you send it?" sends nothing, "where are you, send that to Maiz" does, and in "reply to him, when can we meet?"
    /// the "when" is his message and no reason to wait.
    /// </summary>
    private static bool Sends(string request)
    {
        var parts = Breaks.Split(request);
        // In "his name, email and phone number" the part after the comma only looks like a command when it stands alone.
        return (Asked.ToSend(request) || Asked.ToSend(parts[0])) && parts.Any(part => !Inquires(Start(part)) && Asked.ToSend(part));
    }

    /// <summary>The owner wants something done or sent. What comes of it is no answer.</summary>
    public static bool Orders(string request) => Commands(request) || Sends(request);
    /// <summary>They begin with a command: "delete the file". "The shop is closed, and tell Omar" does not.</summary>
    public static bool Commands(string request) => Command.IsMatch(Polite.Replace(Start(request), ""));

    /// <summary>
    /// The owner wants to know something, so what comes of it is an answer and is spoken. "Can you open Discord?" is a command, and
    /// "Sent to Maiz." after "read this and reply" is not an answer.
    /// </summary>
    public static bool Asks(string request)
    {
        if (Sends(request)) return false;
        var start = Start(request);
        return Wants.IsMatch(Polite.Replace(start, "")) || Inquires(start)
            || (request.TrimEnd() is [.., '?' or '؟'] && !Polite.IsMatch(start) && !Command.IsMatch(start));
    }

    private static readonly Regex Ends = new(@"(?<!\b(?:\d+|\p{L}|Mr|Mrs|Ms|Dr|St|vs|No|e\.g|i\.e)\.)(?<=[.!?…])\s+", RegexOptions.CultureInvariant);
    /// <summary>The first sentences of a long list for the voice; the rest stands on the screen. Null: it is short enough, or one sentence.</summary>
    public static string? Brief(string text, int most)
    {
        int Count(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var (all, says) = (Sentences(text), new List<string>());
        if (Count(text) <= most + 10) return null;
        foreach (var s in all) { if (says.Count > 0 && says.Sum(Count) + Count(s) > most) break; says.Add(s.Trim()); }
        return says.Count == all.Count ? null : string.Join(" ", says) + (text.Any(c => c is >= '\u0600' and <= '\u06FF') ? " والباقي على الشاشة." : " The rest is on the screen.");
    }
    public static IReadOnlyList<string> Sentences(string text) => Ends.Split(text).Where(s => s.Any(char.IsLetterOrDigit)).ToList();

    /// <summary>What this line of the AI holds is said to the owner.</summary>
    public static bool Aloud(string line) => line.AsSpan().TrimStart() is var l && (l.StartsWith("say ") || l.StartsWith("ask "));

    /// <summary>The first sentence that a line of the AI says aloud, in English, as soon as its end is written. Null until then, and for every other step.</summary>
    /// <param name="whole">Nothing more comes on this line.</param>
    public static string? Opening(string line, bool whole)
    {
        if (!Aloud(line)) return null;
        var text = line.TrimStart()[4..];
        if (!whole && !Ends.IsMatch(text)) return null;
        return For(text) is (var words, "en") && Sentences(words) is [var first, ..] rest && (whole || rest.Count > 1 || Ends.IsMatch(words + " ")) ? first : null;
    }

    private static readonly HashSet<string> Nothing = new() { "done", "ok", "okay", "تم" };

    /// <summary>"Done." Nobody needs to hear or to read that from a chair.</summary>
    public static bool Bare(string text) => Nothing.Contains(OpenTalk.Key(text));

    private static readonly Regex Address = Text.Rx(@"(?i)\b(?:https?://)?(?:www\.)?((?:[\w-]+\.)+[a-z]{2,})(?:(?:/|[/?#:]\S+?)(?=[.,;!?)]*(?:\s|$)))?");
    private static readonly Regex PathName = Text.Rx(@"(?:\b[A-Za-z]:[\\/]|\\\\|%\w+%[\\/])(?:[^\\/:*?""<>|\r\n]+[\\/])*[^\\/:*?""<>|\s]*");
    private static readonly Regex Marks = Text.Rx("[\"“”„«»‘`*]");

    /// <summary>
    /// How a text is said, and in which language: without quote marks, only the site of an address and the last name of a path, and at
    /// most <see cref="MostWords"/>, but always to the end of a sentence. Null: there is nothing to say, or only <see cref="Bare"/>.
    /// </summary>
    public static (string Words, string Language)? For(string text)
    {
        text = Address.Replace(text, "$1");
        text = PathName.Replace(text, m => m.Value.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "");
        var words = Marks.Replace(text, "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > MostWords)
        {
            // "1." of a list is not the end of a sentence.
            static bool Ends(string w) => w[^1] is '.' or '!' or '?' or '؟' && w.Length > 1 && char.IsLetter(w[^2]);
            var end = Array.FindLastIndex(words, MostWords - 1, Ends);
            if (end < 0) end = Array.FindIndex(words, Ends);
            if (end >= 0) words = words[..(end + 1)];
        }
        var said = string.Join(' ', words);
        if (!said.Any(char.IsLetterOrDigit) || Bare(said)) return null;
        // One voice reads the whole text, and an English one leaves Arabic words out.
        return (said, said.Any(c => c is >= '\u0600' and <= '\u06FF' && char.IsLetter(c)) ? "ar" : "en");
    }
}
