using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// What is said of new notifications: who and which app, and never what they say. Title and app name are somebody else's text, and many apps put a code, an
/// amount or a subject where others put the name. So a title is only said when it is surely a name.
/// </summary>
public static class Noticed
{
    private const int LongestName = 40, LongestApp = 30;
    private static readonly string[] Counts = { "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten" };

    /// <summary>Apps whose title is the person or the group that writes. Outlook is none: the title of its reminders is the subject.</summary>
    private static readonly Regex Messenger = Text.Rx(@"^(?i:whatsapp|telegram|signal|discord|messenger|instagram|viber)\b");
    private static readonly Regex Letters = Text.Rx(@"^[\p{L}\p{M}][\p{L}\p{M}'’-]{1,19}(?: [\p{L}\p{M}][\p{L}\p{M}'’-]{1,19}){0,3}$");
    private static readonly Regex Strange = Text.Rx(@"[^\p{L}\p{M}\p{N} .&+-]+"), Number = Text.Rx(@"\d{4}"), Two = Text.Rx(@"(?i)\b(?:onyx|mega)\b|[أا]ونكس|ميغا");

    /// <param name="all">At least one, the oldest first.</param>
    /// <param name="ordinary">The word is in the dictionary, so it may be no name.</param>
    public static string Say(IReadOnlyList<(string App, string Title)> all, Known known, Func<string, bool> ordinary)
    {
        if (all is [var (from, title)])
            return App(from) is not { Length: > 0 } app ? "A notification." : Who(title, app, known, ordinary) is { } who ? $"{who}, on {app}." : $"A notification from {app}.";
        var apps = all.GroupBy(n => App(n.App)).ToList();
        if (apps.Count > 3 || apps.Exists(a => a.Key.Length == 0)) return $"{Count(all.Count)} notifications.";
        var said = string.Join(", ", apps.Select(a => $"{Count(a.Count()).ToLowerInvariant()} from {a.Key}"));
        return char.ToUpperInvariant(said[0]) + said[1..] + ".";
    }

    private static string Count(int n) => n > Counts.Length ? "More than ten" : Counts[n - 1];

    /// <summary>The app as it can be said. Empty: its name is a number or an order.</summary>
    public static string App(string name)
    {
        var app = Text.Prefix(string.Join(' ', Strange.Replace(name, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)), LongestApp).Trim();
        return Number.IsMatch(app) || Orders(app) ? "" : app;
    }

    /// <summary>Null: the title is not surely a name.</summary>
    private static string? Who(string title, string app, Known known, Func<string, bool> ordinary)
    {
        if (title.Length > LongestName || !Letters.IsMatch(title) || Orders(title) || Known.Same(title, app)) return null;
        if (known.All.Any(n => Known.Same(n.Name, title))) return title;
        // Arabic has no capitals, so there only the owner's own list tells a name from a word.
        return Messenger.IsMatch(app) && title.Split(' ').All(w => char.IsUpper(w[0]) && !w.Skip(1).All(char.IsUpper) && !ordinary(w)) ? title : null;
    }

    /// <summary>The microphone may hear it again, so nothing is said that Onyx could take for the owner's word.</summary>
    private static bool Orders(string text) => Two.IsMatch(text) || Asked.Agrees(text) || Filing.DoIt(text) || OpenTalk.Refuses(text);
}
