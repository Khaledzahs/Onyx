using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>"Undo that", "put it back": the owner wants back what was just deleted. Whether something was is for the caller to know.</summary>
public static class TakeBack
{
    // Not "undo" alone and not "undo this": those are ctrl+z in the window in front (Router).
    private static readonly Regex Rx = new(@"^\W*(?:(?:please|ok|okay|no|oh|wait|sorry|actually|onyx|لا|لو سمحت)\W+)*(?:undo (?:that|it|the delete|the deletion)|(?:put|bring|get) (?:it|that|them) back|restore (?:it|that|them)|(?:ا?رجع|ا?سترجع)(?:ه|ها|هم|يه|يها)|تراجع عن (?:الحذف|هذا))(?:\W+(?:please|again|لو سمحت))*\W*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static bool Asked(string text) => Rx.IsMatch(Text.Fold(text));
}
