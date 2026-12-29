using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>A person, or a word that speech gets wrong, as the owner spells it.</summary>
public sealed record KnownName(string Name)
{
    /// <summary>What else the owner calls it: "Habibi" for a friend. These words stay as they are in a request, for they can mean something else.</summary>
    public IReadOnlyList<string> Called { get; init; } = Array.Empty<string>();
    /// <summary>What speech wrote when the owner had said the name.</summary>
    public IReadOnlyList<string> Misheard { get; init; } = Array.Empty<string>();
}

/// <summary>
/// The owner's names and words: the one list of them, saved with the settings. Nothing on it is ever changed in place, so <see cref="All"/> is also
/// what an undo puts back with <see cref="Set"/>, and any thread may read it.
/// </summary>
public sealed class Known
{
    public const int Most = 200, Longest = 40, MostEach = 20;

    public IReadOnlyList<KnownName> All { get; private set; } = Array.Empty<KnownName>();
    /// <summary>The spellings alone. A new list only when they changed.</summary>
    public IReadOnlyList<string> Names { get; private set; } = Array.Empty<string>();
    /// <summary>After every change, on the thread that made it. The settings save themselves then.</summary>
    public event Action? Changed;

    /// <summary>Trimmed, each once, at most <paramref name="most"/> of <see cref="Longest"/> characters.</summary>
    public static List<string> Clean(IEnumerable<string>? words, int most = Most) =>
        (words ?? Array.Empty<string>()).Select(w => Text.Prefix((w ?? "").ReplaceLineEndings(" ").Trim(), Longest)).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(most).ToList();

    /// <summary>One way to write what is heard: no capitals, marks or Arabic vowel signs.</summary>
    internal static string Key(string s) => OpenTalk.Key(Text.Fold(s));

    /// <summary>The same but for capitals.</summary>
    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The names that these words are: spelled so, called so, or heard so before. More than one is a doubt, and then nobody may be picked.</summary>
    public IReadOnlyList<KnownName> Find(string said)
    {
        var key = Key(said);
        return key.Length == 0 ? Array.Empty<KnownName>() : All.Where(n => n.Called.Concat(n.Misheard).Append(n.Name).Any(w => Key(w) == key)).ToList();
    }

    /// <summary>The nicknames for which <see cref="Find"/> gives more than one.</summary>
    public IEnumerable<string> Shared()
    {
        var many = All.SelectMany(n => n.Called.Concat(n.Misheard).Append(n.Name).Select(Key).Distinct()).GroupBy(k => k).Where(k => k.Key.Length > 0 && k.Count() > 1).Select(k => k.Key).ToHashSet();
        return All.SelectMany(n => n.Called).Where(c => many.Contains(Key(c)));
    }

    private static readonly Regex Word = Text.Rx(@"[\p{L}\p{M}\p{N}]+");

    /// <summary>Where the words say one of these names in another way: called so, or misheard so. The longest piece counts, up to four words.</summary>
    public IEnumerable<(int At, string Words, IReadOnlyList<KnownName> Who)> In(string text)
    {
        var all = Word.Matches(text).ToList();
        for (int i = 0; i < all.Count; i++)
            for (int n = Math.Min(4, all.Count - i); n > 0; n--)
            {
                var (at, end) = (all[i].Index, all[i + n - 1].Index + all[i + n - 1].Length);
                var who = Find(text[at..end]);
                // "لحبيبي" is "to Habibi" in one word.
                if (who.Count == 0 && text[at] is 'ل' or 'و' or 'ب' or 'ف' && end - at > 3) who = Find(text[++at..end]);
                if (who.Count == 0) continue;
                if (!who.Any(w => Key(w.Name) == Key(text[at..end]))) yield return (at, text[at..end], who);
                i += n - 1;
                break;
            }
    }

    /// <summary>For the AI: whom these words of the request can be for.</summary>
    public static string Line(string words, IReadOnlyList<KnownName> who)
    {
        var names = string.Join(" or ", who.Select(w => $"\"{w.Name}\""));
        return who.Count > 1 ? $"\"{words}\" may be {names}: ask which" : who[0].Called.Any(c => Key(c) == Key(words)) ? $"The owner calls {names} \"{words}\"" : $"Heard \"{words}\"; the owner put that right to {names} before";
    }

    /// <summary>The words with the names in place of what the owner calls them. What was only misheard stays, and so does what two are called.</summary>
    /// <param name="skip">Nicknames that stay: the chat that is open is named so itself.</param>
    public string Named(string text, Func<string, bool>? skip = null) => Namer(text)(skip);

    /// <summary><see cref="Named"/> for many chats: where the nicknames stand is looked up once.</summary>
    public Func<Func<string, bool>?, string> Namer(string text)
    {
        var there = In(text).Where(n => n.Who is [var one] && one.Called.Any(c => Key(c) == Key(n.Words))).Reverse().ToList();
        return skip =>
        {
            var now = text;
            foreach (var (at, words, who) in there)
                if (skip?.Invoke(words) != true) now = now[..at] + who[0].Name + now[(at + words.Length)..];
            return now;
        };
    }

    /// <summary>False: it is there already, or there is no room.</summary>
    public bool Add(string name) => Put(All.Append(new(name)));

    /// <summary>A new spelling, or other words for it. False: there is no such name, the new one is another entry's, or nothing changed.</summary>
    public bool Change(string name, KnownName to) =>
        Clean(new[] { to.Name }) is [var spelled] && (Same(name, spelled) || !Names.Contains(spelled, StringComparer.OrdinalIgnoreCase)) && Put(All.Select(n => Same(n.Name, name) ? to : n));

    public bool Remove(string name) => Put(All.Where(n => !Same(n.Name, name)));

    /// <summary>"Habibi is Khaled". The name comes onto the list with it.</summary>
    public bool Call(string name, string called) => With(name, n => n with { Called = n.Called.Prepend(called).ToList() });

    /// <summary>Speech wrote <paramref name="misheard"/> for this name. False too when that is somebody else: one person's name never comes to stand for another's.</summary>
    public bool Learn(string name, string misheard) => !Person(misheard) && Find(misheard).All(n => Same(n.Name, name)) && With(name, n => n with { Misheard = n.Misheard.Prepend(misheard).ToList() });

    /// <summary>It is a common first name, or has one in it.</summary>
    private static bool Person(string words) => Key(words).Split(' ').Any(w => Sees.One(w) is not null);

    /// <summary>These with more nicknames, to read only. Nobody is left out for want of room: that could make one person of two.</summary>
    public Known And(IEnumerable<(string Called, string Name)> more)
    {
        var all = All.ToList();
        foreach (var (called, name) in more)
        {
            var at = all.FindIndex(n => Key(n.Name) == Key(name));
            if (at < 0) { at = all.Count; all.Add(new(name)); }
            all[at] = all[at] with { Called = all[at].Called.Append(called).ToList() };
        }
        return new() { All = all, Names = all.Select(n => n.Name).ToList() };
    }

    /// <summary>All of them at once, as <see cref="All"/> gave them before.</summary>
    public void Set(IEnumerable<KnownName> names) => Put(names);

    private bool With(string name, Func<KnownName, KnownName> change)
    {
        var there = Names.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);
        return Put((there ? All : All.Append(new(name))).Select(n => Same(n.Name, name.Trim()) ? change(n) : n));
    }

    private bool Put(IEnumerable<KnownName> names)
    {
        if (!Load(names)) return false;
        Changed?.Invoke();
        return true;
    }

    /// <summary>The same without telling anybody, for what comes from the file.</summary>
    public bool Load(IEnumerable<KnownName?> names)
    {
        static List<string> Words(string name, IReadOnlyList<string>? words) => Clean((words ?? Array.Empty<string>()).Where(w => w is not null && Key(w).Length > 0 && Key(w) != Key(name)), MostEach);
        var all = new List<KnownName>();
        foreach (var n in names)
            if (n is not null && Clean(new[] { n.Name }) is [var name] && all.Count < Most && !all.Exists(a => Same(a.Name, name)))
                all.Add(new(name) { Called = Words(name, n.Called), Misheard = Words(name, n.Misheard) });
        static string Whole(IEnumerable<KnownName> list) => string.Join('\n', list.Select(n => $"{n.Name}\t{string.Join('\t', n.Called)}\r{string.Join('\t', n.Misheard)}"));
        if (Whole(all) == Whole(All)) return false;
        All = all;
        if (!all.Select(n => n.Name).SequenceEqual(Names)) Names = all.Select(n => n.Name).ToList();
        return true;
    }
}
