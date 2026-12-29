using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>Where a spreadsheet is, and whether the keyboard is in its cells: UI Automation calls a cell a data item, not a text field.</summary>
public static class Sheets
{
    private const RegexOptions O = RegexOptions.CultureInvariant;
    private static readonly HashSet<string> Grid = new() { "row", "table", "datagrid", "dataitem", "custom", "document", "pane", "text", "cell" };
    private static readonly Regex Other = new(@"(?i)comment|reply|address|search|name box|rename|title|menu|find|replace|تعليق|بحث|عنوان", O);

    public static bool Excel(string exe) => exe.Equals("EXCEL.EXE", StringComparison.OrdinalIgnoreCase);
    public static bool Libre(string exe) => Regex.IsMatch(exe, @"(?i)^(soffice|scalc)\.(bin|exe)$", O);

    /// <param name="title">The title of the window. In a browser it tells which page is a sheet.</param>
    public static bool Open(string exe, bool browser, string title) =>
        Excel(exe) || (Libre(exe) && title.Contains("Calc", StringComparison.OrdinalIgnoreCase))
        || (browser && Page.IsMatch(title));

    /// <summary>The page puts its own name last. Only words of the browser follow: "and 3 more pages", the profile and the browser's name.</summary>
    private static readonly Regex Page = new(@"(?i)( - (Google Sheets|جداول بيانات Google|Microsoft Excel( Online)?|Excel for the web)|\.xls[xmb] - Excel)( and \d+ more pages?)?( [-–—] [^-–—]*){0,2}$", O);

    /// <summary>The keyboard is in the cells and not in a box, a bar or a comment around them.</summary>
    public static bool Cell(Target focus) => Grid.Contains(focus.Role) || (focus.Role is "field" or "textarea" && !Other.IsMatch(focus.Label));
}
