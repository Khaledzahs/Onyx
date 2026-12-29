namespace Onyx.Core;

/// <summary>
/// The editors of web pages that say neither what they are nor how they are called, such as the message box of respond.io. While one is empty
/// its hint stands in it, and the first letter takes that away. So it keeps the name it was first seen with, and whoever looks for it by that
/// name while it is being filled still finds it. Any thread.
/// </summary>
public sealed class Editors
{
    /// <summary>The name of one that held text when it was first seen, on a page that did not say more.</summary>
    public const string Box = "text box";
    private const int Most = 1000;
    private readonly Dictionary<(string Page, string Id), (string Label, string Hint)> known = new();

    /// <param name="page">What tells the page from every other one.</param>
    /// <param name="id">And the box from every other one on it.</param>
    /// <param name="hint">The hint that stands in it now, "" when text does, and null when that could not be read.</param>
    /// <returns>Its name, and the last hint it showed itself: "" when it held text whenever it was read, and then nobody knows what it is for.</returns>
    public (string Label, string Hint) Name(string page, string id, string? hint)
    {
        lock (known)
        {
            var key = (page, id);
            if (!known.TryGetValue(key, out var was))
            {
                if (hint is null) return (Box, "");
                // Each chat can bring its own box. One with a draft in it is called like those that the page has shown empty.
                var others = known.Where(k => k.Value.Hint.Length > 0 && k.Key.Page == page).Select(k => k.Value.Hint).Distinct().Take(2).ToList();
                was = (hint.Length > 0 ? hint : others.Count == 1 ? others[0] : Box, hint);
                // shortcut: nobody tells when a page is gone, so all are forgotten at once and a box can change its name while it is filled; forget the oldest if that is ever seen.
                if (known.Count >= Most) known.Clear();
            }
            // A page can use one box for the customer and for the team in turn, and then it is another one.
            else if (hint is { Length: > 0 } && hint != was.Hint) was = (was.Hint.Length > 0 ? hint : was.Label, hint);
            return known[key] = was;
        }
    }

    /// <summary>Two boxes that show at once are two, so one with a draft must not be called like the other.</summary>
    /// <param name="shown">The page and the id of each one that shows.</param>
    /// <returns>Whether one has another name now.</returns>
    public bool Apart(IEnumerable<(string Page, string Id)> shown)
    {
        lock (known)
        {
            var all = shown.Where(known.ContainsKey).ToList();
            var same = all.Where(k => known[k].Hint.Length == 0 && all.Exists(o => o.Page == k.Page && known[o].Hint == known[k].Label)).ToList();
            foreach (var k in same) known[k] = (Box, "");
            return same.Count > 0;
        }
    }
}
