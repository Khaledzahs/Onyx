using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>What may begin while the owner is still talking: one app, and the AI's plan for words that may turn out to be all of them.</summary>
public static class Guess
{
    private const string Marks = "[,.;:!?،؛؟]";

    /// <summary>
    /// What shows that the name is over: "and", "then", or a comma and the next command. "Steam, VR", "Notes, in Word" and "Word search"
    /// show nothing of the kind.
    /// </summary>
    private static readonly Regex GoesOn = new(
        $@"(?i)^(?: app(?:lication)?)?(?:{Marks}* (?:and|then|ثم|بعدين|بعدها|و\p{{L}}*)(?!\p{{L}})|{Marks}+ (?<next>\p{{L}}+))", RegexOptions.CultureInvariant);
    /// <summary>A name ends before this word, so it begins a command.</summary>
    private static bool Command(string word) => Live.Opens("open a " + word) is [{ Closed: true }];
    /// <summary>The owner may be taking the app back.</summary>
    private static readonly Regex Changes = new(@"(?i)\b(no|nope|not|don'?t|wait|actually|instead|rather|mean|meant|sorry|never|stop|cancel|nothing|forget|scratch|later|لا|لأ|مو|مش|ما|بلاش|خلاص|[اإ]نس[ىي]|كنسل|بدل|قصدي|وقف)\b", RegexOptions.CultureInvariant);
    /// <summary>Words that may take a step back: "no wait", "forget it", "لا خلاص". A second net only: what runs before the last word is harmless without it.</summary>
    public static bool TakesBack(string words) => Changes.IsMatch(words);

    /// <summary>
    /// The app that a sentence opens first, as soon as the words after its name show that the name is whole. Null: not yet, or none.
    /// The end of <paramref name="words"/> may be cut off in the middle of a word.
    /// </summary>
    /// <param name="apps">The installed apps. "Visual Studio" may still become "Visual Studio Code".</param>
    public static string? App(string words, IEnumerable<string> apps)
    {
        var text = Router.Clean(words);
        if (text.Contains('?') || text.Contains('؟') || Live.Opens(text) is not [{ Closed: true } lead, ..]) return null;
        // A site opens in the browser, unless it is an address that an app owns.
        if (Sites.Url(lead.Name, "") is { Scheme: "https" }) return null;
        var at = text.IndexOf(lead.Name, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        var rest = text[(at + lead.Name.Length)..];
        if (GoesOn.Match(Text.Fold(rest)) is not { Success: true } on || (on.Groups["next"] is { Success: true } next && !Command(next.Value)) || Changes.IsMatch(text)) return null;
        var name = Router.Key(lead.Name);
        var longer = apps.Select(Router.Key).Where(a => a.StartsWith(name + " ", StringComparison.Ordinal)).ToList();
        if (longer.Count == 0) return lead.Name;
        // The last word may be half of another one, so it tells nothing about a name that could go on.
        var after = Text.Split(Router.Key(rest), ' ');
        var said = string.Join(" ", after.SkipLast(1).Prepend(name)) + " ";
        return longer.Any(a => (a + " ").StartsWith(said, StringComparison.Ordinal) || said.StartsWith(a + " ", StringComparison.Ordinal)) ? null : lead.Name;
    }

    /// <summary>These are the final words, so a plan that was made for the guess is the plan. Only the spelling of Arabic letters may differ.</summary>
    public static bool Same(string guess, string final) => Text.Fold(guess) == Text.Fold(final);
}
