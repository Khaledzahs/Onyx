using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>The rules for dragging, for clicks with other buttons, for tables and for the fields of an email.</summary>
public static partial class Safety
{
    // ---- mouse -------------------------------------------------------------------------------------------------

    /// <summary>A right click only opens a menu, but in a terminal it can paste. Every other button counts like a click.</summary>
    private static Verdict CheckTap(Tap with, string label, string bundle)
    {
        if (with.Button != "left" && RunsCode(bundle)) return new Verdict.Needs(Act.Code, $"{with.Button}-click here, where that can paste a command");
        return with.Button == "right" ? new Verdict.Allow() : Button(label, bundle) ?? new Verdict.Allow();
    }

    private static readonly Regex Bin = new(@"(?i)\b(recycle|recycling|trash|rubbish|bin|deleted?|remove|discard)\b|محذوفات|مهملات|حذف|زباله", O);
    private static readonly Regex Elsewhere = new(@"(?i)\([a-z]:\)|\b[a-z]:(\\|$)|\\\\|\b(usb|drive|flash|removable|network|shared?)\b|قرص|فلاش|مشترك", O);
    private static readonly HashSet<string> Vague = new() { "the", "and", "file", "files", "folder", "new", "all", "my", "this", "that" };

    /// <summary>
    /// Dropping on the Recycle Bin, on "delete", on another drive or on a shared folder takes a file away from where it was. The owner's
    /// words must ask to remove, or name that place. Any other drop can be dragged back.
    /// </summary>
    /// <param name="what">The AI's words for the drag: "report.docx to Recycle Bin".</param>
    /// <param name="end">The name of the control at the end, as Windows knows it.</param>
    public static Verdict CheckDrag(string what, string end, IReadOnlyList<string> words)
    {
        // The name of the thing itself does not count: "delete me.txt to Archive".
        var to = what.LastIndexOf(" to ", StringComparison.OrdinalIgnoreCase);
        foreach (var place in new[] { to < 0 ? what : what[(to + 4)..], end }.Select(Core.Text.Fold))
        {
            var bin = Bin.IsMatch(place);
            if (!bin && !Elsewhere.IsMatch(place)) continue;
            var name = Core.Text.Split(Router.Key(place), ' ').Where(w => (w.Length > 2 || Regex.IsMatch(place, $@"(?i)\b{Regex.Escape(w)}:", O)) && !Vague.Contains(w)).ToHashSet();
            if (words.Select(Core.Text.Fold).Any(w => bin && Bin.IsMatch(w) || name.Overlaps(Core.Text.Split(Router.Key(w), ' ')))) continue;
            return new Verdict.Needs(Act.Remove, $"drop {Shown(Core.Text.Prefix(what, 60))}, which moves it to {(bin ? "the bin" : "another drive or a shared folder")}");
        }
        return new Verdict.Allow();
    }

    // ---- tables ------------------------------------------------------------------------------------------------

    private static readonly Regex Fetches = new(@"(?i)\b(WEBSERVICE|IMPORTXML|IMPORTDATA|IMPORTHTML|IMPORTFEED|IMPORTRANGE|IMAGE)\s*\(", O);
    /// <summary>The same with a whole address in quotes as the first thing in the brackets, and nothing glued to it.</summary>
    private static readonly Regex FetchesFrom = new(@"(?i)\b(WEBSERVICE|IMPORTXML|IMPORTDATA|IMPORTHTML|IMPORTFEED|IMPORTRANGE|IMAGE)\s*\(\s*""(?:https?://)?([a-z0-9.-]+)(?:[:/?#][^""]*)?""\s*[,;)]", O);
    private static readonly Regex Links = new(@"(?i)[a-z]+://([a-z0-9.-]+)|\\\\([a-z0-9.-]+)", O);
    /// <summary>Excel starts a program for =cmd|'/c calc'!A0 (DDE), and for these functions.</summary>
    private static readonly Regex Starts = new(@"(?i)^=.*[\w.]\s*\||^[-+@].*[\w.]\s*\|.*!|^[-+=@].*\b(DDE|DDEAUTO|RTD|CALL|REGISTER|REGISTER\.ID|EXEC|SHELL)\s*\(", O);

    /// <summary>
    /// Formulas run by themselves the moment they are in a cell. Why this text must not go into a sheet, or null: a formula in it
    /// starts a program, or gets something from an address the owner did not say (which can also carry the sheet's contents off).
    /// </summary>
    public static string? BadFormula(string text, IReadOnlyList<string> words)
    {
        bool Said(string host) => words.Any(w => SaidAddress(host, w) is not null);
        foreach (var raw in text.Split('\t', '\n', '\r'))
        {
            var cell = raw.TrimStart(' ', '"', '\u00A0', '\u200B', '\uFEFF');
            if (cell.Length == 0 || cell[0] is not ('=' or '+' or '-' or '@')) continue;
            // What stands in quotes is text, so a | in it is harmless.
            if (Starts.IsMatch(Regex.Replace(cell, "\"[^\"]*\"", "\"\"", O))) return "I never write a formula that can start a program.";
            var from = FetchesFrom.Matches(cell);
            if (from.Count != Fetches.Matches(cell).Count || from.Any(m => !Said(m.Groups[2].Value))) return "That formula fetches from an address the owner did not say.";
            // A link in HYPERLINK waits for a click. Anywhere else the sheet opens it.
            if (Links.Matches(Regex.Replace(cell, @"(?i)\bHYPERLINK\s*\(\s*""[^""]*""", "", O)).Any(m => !Said(m.Groups[1].Value + m.Groups[2].Value))) return "That formula fetches from an address the owner did not say.";
        }
        return null;
    }

    /// <summary>A table counts like typing, except that its line breaks are rows and never send.</summary>
    public static Verdict CheckFill(string text, Target? focus, string bundle, IReadOnlyList<string> words) =>
        BadFormula(text, words) is { } bad ? new Verdict.Deny(bad)
            : Check(new Step.Type(null, Regex.Replace(text, @"[\t\r\n]+", " ", O)), null, focus, bundle);

    // ---- email -------------------------------------------------------------------------------------------------

    private static readonly Regex MailApps = new(@"(?i)(outlook|olk\.exe|thunderbird)", O);
    private static readonly Regex Forward = new(@"(?i)^\W*forward( message)?\W*$", O), Mail = new(@"(?i)outlook|\bolk\b|thunderbird|\bg?mail\b", O);

    /// <summary>In a mail "Forward" opens an editor. In a chat, such as Slack or Teams, the last button has that name too, and it sends.</summary>
    /// <param name="place">The program and the title of its window: in a browser only the title tells which page it is.</param>
    public static bool Forwards(string label, string place) => Forward.IsMatch(label) && MessageApps.IsMatch(place) && !Mail.IsMatch(place);

    /// <summary>
    /// The fields of an email that Return never sends from: the people, the subject and the body, where it is a new line. Only ctrl+enter
    /// and the Send button send an email. <paramref name="key"/> is <see cref="Router.Key"/> of the name.
    /// </summary>
    private static bool Letter(string key) => LetterFields.IsMatch(Core.Text.Fold(key));
    private static readonly Regex LetterFields = new(@"^(message body|add a subject|recipients?|to recipients|(type|enter|start typing) (a )?name|add (people|recipients?)|(ال)?موضوع|اضافه موضوع|الي|نسخه|نسخه مخفيه|(ال)?مستلم(ون|ين)?|نص الرساله)( |$)", O);
}
