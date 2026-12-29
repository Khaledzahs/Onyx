using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>
/// Controls that a plan names before they show: click 0 "Send" (the Mac's Step.find and Step.fresh). Only one clear match counts,
/// and only once it is surely the new screen. Else nothing is clicked or typed and the AI looks again.
/// </summary>
public static class Later
{
    /// <summary>The same right after an app or a page opened.</summary>
    public const int LoadMs = 2500;

    /// <summary>How long a control gets to show from the first read, how often to look, when a screen that does not change counts, and when a longer name than the searched one does, in milliseconds.</summary>
    public const int MostMs = 900, EveryMs = 60, UnchangedMs = 250, SearchMs = 700;

    /// <summary>
    /// The place in the list of the one control with this name: an exact name first, then the start of a label. Text goes only into
    /// fields. A nameless row takes the name of the link in it, so the two are one: the inner one. The owner says "acknowledgment" and a menu
    /// writes "Acknowledgement": one letter more or less in a long name counts when nothing else fits, but never for a person in a list.
    /// </summary>
    public static int? Find(string name, IReadOnlyList<Target> targets, bool typing)
    {
        var wanted = Router.Key(name);
        if (wanted.Length == 0) return null;
        // "Message @Maiz" is a person and "Message #maiz" a channel, and a key drops both signs. Some apps write "Message Maiz".
        bool Signed(Target t) => !t.IsField || "@#".All(c => !name.Contains(c) || t.Label.Contains(c)) || (!name.Contains('#') && !t.Label.Contains('#') && Router.Key(t.Label) == wanted);
        var pool = Enumerable.Range(0, targets.Count).Where(i => targets[i].Label.Length > 0 && (typing ? targets[i].IsField : targets[i].Role != "window button") && Signed(targets[i])).ToList();
        int? One(Func<Target, bool> named)
        {
            var hits = pool.Where(i => named(targets[i])).ToList();
            hits.RemoveAll(i => hits.Any(j => Holds(targets, i, j)));
            return hits.Count == 1 ? hits[0] : null;
        }
        bool Exact(Target t) => Router.Key(t.Label) is { Length: > 0 } label && (label == wanted || Router.Key(t.Role) + " " + label == wanted);
        if (pool.Any(i => Exact(targets[i]))) return One(Exact);
        // "Search" is any search box: "What do you want to play?" says so only by its role. Never the address bar, which searches too.
        if (typing && Searches.IsMatch(Text.Fold(wanted)) && !pool.Any(i => Step.Fits(name, targets[i]))) return One(t => t.Role == "search") ?? One(t => Word.IsMatch(Text.Fold(Router.Key(t.Label))));
        if (typing || wanted.Length < 10 || pool.Any(i => Step.Fits(name, targets[i]))) return One(t => Step.Fits(name, t));
        return One(t => t.Role is "menuitem" or "button" or "tab" or "radio" or "checkbox" && Router.Key(t.Label) is var label && (OneMore(label, wanted) || OneMore(wanted, label)));
    }

    private static readonly Regex Searches = Text.Rx("^(?:the )?(?:search|find|بحث|ابحث|البحث)(?: (?:box|bar|field|here))?$"), Word = Text.Rx(@"^(?!.*\b(?:address|عنوان)\b).*\b(?:search|find|بحث|ابحث|البحث)\b");

    private static bool OneMore(string longer, string other) => longer.Length == other.Length + 1 && Enumerable.Range(0, longer.Length).Any(i => longer.Remove(i, 1) == other);

    /// <summary>The control at <paramref name="outer"/> has the other one inside it, with the same name. At the same place the later one is the inner one.</summary>
    private static bool Holds(IReadOnlyList<Target> all, int outer, int inner)
    {
        var (a, b) = (all[outer].Rect, all[inner].Rect);
        return outer != inner && b is { Width: > 0, Height: > 0 } && Router.Key(all[outer].Label) == Router.Key(all[inner].Label)
            && a.MinX <= b.MinX && a.MinY <= b.MinY && a.MaxX >= b.MaxX && a.MaxY >= b.MaxY && (a != b || inner > outer);
    }

    /// <summary>
    /// Whether a match is the new control and not one the old screen had (<paramref name="old"/>). A screen that never changes, such as a
    /// keypad, counts after a moment, but only for a harmless click: never typing, and never sending, paying or deleting.
    /// </summary>
    /// <param name="changed">For a click: anything on the screen. For typing: the name of the box or the window's title, since a chat list changes before the chat does.</param>
    public static bool Fresh(bool old, bool changed, bool typing, bool waited, bool harmless) => !old || changed || (!typing && waited && harmless);

    private static readonly Regex Unread = new(@"^(\W*\(\d+\+?\))?\W*", RegexOptions.CultureInvariant);

    /// <summary>A window title is another one now. The count of unread messages at its start does not matter.</summary>
    public static bool Renamed(string was, string now) => Unread.Replace(was, "", 1) != Unread.Replace(now, "", 1);
}
