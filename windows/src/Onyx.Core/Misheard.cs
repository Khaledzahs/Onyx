using System.Text;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Names that speech wrote as something else, put right in a request before anything is done with it.</summary>
/// <param name="known">The owner's names.</param>
/// <param name="others">Other names that may be said: the installed apps.</param>
/// <param name="ordinary">A real word, or the right spelling of somebody. Such a word is never changed, for the owner may mean it.</param>
/// <param name="doctors">Those of the hospital. They count only where the words are about a doctor.</param>
public sealed class Misheard(Known known, IEnumerable<string> others, Func<string, bool> ordinary, IEnumerable<string>? doctors = null)
{
    private static readonly Regex Word = Text.Rx(@"[\p{L}\p{M}\p{N}]+"), Doctor = Text.Rx(@"(?i)\b(?:dr|doctors?)\b|دكتور|طبيب"),
        Chat = Text.Rx(@"(?i)\b(?:chats?|conversations?|dms?|messages?|inbox|calls?|contacts?)\b|شات|محادث|رسال|مسج|اتصل|كلم");
    /// <summary>Talk that no dictionary has.</summary>
    private static readonly HashSet<string> Slang = new("habibi habibti yalla khalas wallah inshallah mashallah hamdulillah alhamdulillah shukran salam marhaba akeed tayeb ahlan bro bruh lol omg btw idk gonna wanna gotta lemme gimme kinda dunno wifi wi fi app apps".Split(' '));

    private (IReadOnlyList<string>? Of, IReadOnlyList<string> Pieces) mine = (null, Array.Empty<string>());
    private IReadOnlyList<string> Own { get { if (mine.Of != known.Names) mine = (known.Names, Pieces(known.Names, _ => true)); return mine.Pieces; } }
    private readonly IReadOnlyList<string> rest = Pieces(others, w => !ordinary(w)), staff = Pieces(doctors ?? Array.Empty<string>(), w => !ordinary(w));

    /// <summary>An app that runs commands or holds passwords opens only when the owner names it, so its name is never put into their words.</summary>
    public static bool Guarded(string name) => Safety.IsPasswordApp(name) || Safety.CheckOpen(name, name, null, Array.Empty<string>()) is not Verdict.Allow;

    private static IReadOnlyList<string> Pieces(IEnumerable<string> names, Func<string, bool> counts) =>
        // Of "Zorvia Media Player" only the first word is a name. One that is a single word is one as a whole: "Steam".
        names.Where(n => !Guarded(n)).Select(n => Word.Matches(n).Select(m => m.Value).ToList()).SelectMany(n => n.Where(w => w.Length > 2 && w.All(Latin) && (n.Count == 1 || counts(w)))).DistinctBy(Known.Key).ToList();

    private static bool Latin(char c) => char.IsLetter(c) && c < '\u0250';

    /// <summary>
    /// Who gets a message or a call, whose chat opens, and what cannot be undone stands as it was heard. The AI reads there which name may be meant
    /// (<see cref="Sees.Near(string, IEnumerable{string}, IEnumerable{string})"/>), and the checks before a message compare with what the owner said.
    /// </summary>
    public static bool Keeps(string said) => Chat.IsMatch(Text.Fold(said)) || Asked.Addresses(said) || Enum.GetValues<Act>().Any(a => a != Act.Search && Asked.For(a, new[] { said }));

    /// <summary>
    /// The request with the names that surely were meant: what speech wrote is no word and nobody's name, and it sounds like exactly one name, or a
    /// correction taught it. What could be two of them stays as it was heard.
    /// </summary>
    /// <param name="changes">What was put right, as it was heard and as it stands now.</param>
    public string Repair(string said, out IReadOnlyList<(string Was, string Is)> changes)
    {
        var done = new List<(string, string)>();
        changes = done;
        var names = Own.Concat(rest).Concat(Doctor.IsMatch(said) ? staff : Array.Empty<string>()).DistinctBy(Known.Key).ToList();
        if (names.Count == 0 || Keeps(said)) return said;
        var right = names.Select(Known.Key).ToHashSet();
        bool Name(string w) => right.Contains(Known.Key(w)) || Sees.One(w) is not null || known.Find(w).Count > 0;
        bool Real(string w) => ordinary(w) || Slang.Contains(Known.Key(w)) || Name(w);
        var all = Word.Matches(said).ToList();
        var (text, from) = (new StringBuilder(), 0);
        for (int i = 0; i < all.Count; i++)
        {
            var word = all[i].Value;
            var (name, words) = Taught(said, all, i);
            if (name is null && word.All(Latin))
            {
                // Letters that are read out, as KWD, are no name.
                if (word.Length > 2 && !(word.Length < 5 && word.All(char.IsUpper)) && !Real(word)) (name, words) = (Sees.Only(word, names), 1);
                // "Tor venco" is one name in two pieces. Two real words are none: "burnt peanut" may well be one, and the AI reads that it can be BurntPeanut.
                if (name is null && i + 1 < all.Count && all[i + 1].Value is var next && next.All(Latin) && said[(all[i].Index + word.Length)..all[i + 1].Index] == " " && word.Length + next.Length > 5 && !Name(word) && !Name(next) && !(Real(word) && Real(next)))
                    (name, words) = (Sees.Only(word + next, names), 2);
            }
            if (name is null) continue;
            var end = all[i + words - 1].Index + all[i + words - 1].Length;
            done.Add((said[all[i].Index..end], name));
            text.Append(said, from, all[i].Index - from).Append(name);
            i += words - 1;
            from = end;
        }
        return done.Count == 0 ? said : text.Append(said, from, said.Length - from).ToString();
    }

    /// <summary>The words from here on were put right before. Not when they are real words, or stand for two names.</summary>
    private (string? Name, int Words) Taught(string said, List<Match> all, int at)
    {
        for (int n = Math.Min(4, all.Count - at); n > 0; n--)
        {
            var words = said[all[at].Index..(all[at + n - 1].Index + all[at + n - 1].Length)];
            if (known.Find(words) is [var one] && one.Misheard.Any(m => Known.Key(m) == Known.Key(words)) && !Guarded(one.Name) && !all.Skip(at).Take(n).All(m => ordinary(m.Value) || Slang.Contains(Known.Key(m.Value)))) return (one.Name, n);
        }
        return (null, 0);
    }
}
