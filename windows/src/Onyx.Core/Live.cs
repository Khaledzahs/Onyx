using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// What can already start while the owner is still talking. Only opening an app they name first:
/// it is easy to undo, and no later word can turn it into something else.
/// </summary>
public static class Live
{
    /// <param name="Name">The app name, lower case.</param>
    /// <param name="Closed">More words follow the name, so it cannot grow any longer.</param>
    public sealed record Lead(string Name, bool Closed);

    private static readonly HashSet<string> Verbs = new() { "play", "search", "find", "look", "click", "type", "make", "create", "show", "tell", "write", "send", "open", "work", "go", "start", "check" };

    /// <summary>The apps to open, in order, from the start of the sentence up to the first other kind of request.</summary>
    public static List<Lead> Opens(string text)
    {
        // "شغل" may mean play, so it waits for the whole sentence.
        if (Arabic(Router.Clean(text)) is { } arabic) return arabic.Start ? new() : new() { new Lead(arabic.Name.ToLowerInvariant(), arabic.More) };
        var joined = Regex.Replace(Router.Clean(text), @"[,.;!?]+(\s|$)", " and ", RegexOptions.CultureInvariant);
        // Punctuation at the very end of a partial sentence is a guess, not a pause.
        var words = Core.Text.Split(OpenTalk.Key(joined), ' ');
        var leads = new List<Lead>();
        int i = 0;
        while (i < words.Count)
        {
            while (i < words.Count && (words[i] == "and" || words[i] == "then")) i++;
            if (i < words.Count && (words[i] == "open" || words[i] == "launch")) i++; else return leads;
            if (i < words.Count && words[i] == "up") i++;
            if (i < words.Count && (words[i] == "the" || words[i] == "my")) i++;
            int from = i;
            while (i < words.Count && words[i] != "and" && words[i] != "then" && (i == from || !Verbs.Contains(words[i]))) i++;
            var name = words.GetRange(from, i - from);
            if (name.Count > 0 && name[^1] == "app") name.RemoveAt(name.Count - 1);
            if (name.Count == 0 || name.Count > 4) return leads;
            leads.Add(new Lead(string.Join(" ", name), i < words.Count));
        }
        return leads;
    }

    // All spelled as Text.Fold spells them.
    private static readonly HashSet<string> ArabicOpen = new() { "افتح", "افتحي", "افتحلي", "افتحيلي", "فتح", "تفتح", "تفتحي", "تفتحلي", "تفتحيلي", "اوبن" };
    private static readonly HashSet<string> ArabicStart = new() { "شغل", "شغلي", "شغللي", "تشغل", "تشغلي", "تشغللي" };
    private static readonly HashSet<string> Polite = new() { "لو", "سمحت", "سمحتي", "من", "فضلك", "ممكن", "تقدر", "ابي", "ابيك", "ابغي", "ابغاك", "اريد", "اريدك", "رجاء", "بليز", "يلا", "طيب", "اوكي", "الحين", "الان", "يعني", "امم", "اه" };
    /// <summary>Between the verb and the name: "for me", "the program", "the app", "the game", "the site", and fillers.</summary>
    private static readonly HashSet<string> Between = new() { "لي", "لنا", "برنامج", "تطبيق", "لعبه", "موقع", "يعني", "امم", "اه" };
    private static readonly HashSet<string> After = new() { "ثم", "بعدين", "بعدها", "في", "علي", "من", "الي", "عن", "مع", "عشان", "علشان", "and", "then" };
    /// <summary>"و" in front of a word is "and", but these begin with it.</summary>
    private static readonly HashSet<string> WithWaw = new() { "وورد", "ويب", "ويندوز", "واتساب" };
    private static readonly char[] Marks = { '.', ',', '!', '?', ':', ';', '،', '؛', '؟' };

    /// <summary>"افتح ديسكورد وارسل رسالة": the name exactly as it was said, whether the verb is شغل (start, but also play), and whether more words follow the name.</summary>
    internal static (string Name, bool Start, bool More)? Arabic(string text)
    {
        var words = Core.Text.Split(text, ' ');
        string Word(int at) => Core.Text.Fold(words[at]).Trim(Marks);
        while (words.Count > 0 && Polite.Contains(Word(words.Count - 1))) words.RemoveAt(words.Count - 1);
        int i = 0;
        while (i < words.Count && Polite.Contains(Word(i))) i++;
        if (i == words.Count) return null;
        var start = ArabicStart.Contains(Word(i));
        if (!start && !ArabicOpen.Contains(Word(i))) return null;
        i++;
        while (i < words.Count && Between.Contains(Word(i))) i++;
        int from = i;
        bool Ends(int at) => Marks.Contains(words[at - 1][^1]) || After.Contains(Word(at)) || (Word(at).StartsWith('و') && !WithWaw.Contains(Word(at)));
        while (i < words.Count && (i == from || !Ends(i))) i++;
        if (i == from || i - from > 4) return null;
        var name = string.Join(" ", words.GetRange(from, i - from)).Trim(Marks);
        // "الDiscord": speech joins the Arabic article to an English name.
        return (Regex.Replace(name, "^ال ?(?=[A-Za-z])", ""), start, i < words.Count);
    }
}
