using System.Text.RegularExpressions;

namespace Onyx.Core;

public static partial class Safety
{
    /// <summary>What a step that runs before the last word would bring up.</summary>
    /// <param name="Kind">How the app starts ("exe", "lnk", "apps", "store", "url", "folder"), or "window" for one that is open.</param>
    public sealed record Goal(string Name, string Kind, string Exe, string Title = "");

    /// <summary>It shows the owner, records, dials, joins, hands the PC over, installs, removes or takes the whole screen.</summary>
    // shortcut: a game is known by its launcher only, so one with a plain name opens early as any app does. Add its name here when one does.
    private static readonly Regex NotOnGuess = new(
        @"(?i)(camera|webcam|record|capture|snip|screensketch|\bobs|phone|dialer|zoom|teams|\bmeet|webex|skype|facetime|\bcall|anydesk|teamviewer|rustdesk|remote|quick ?assist|mstsc|" +
        @"install|setup|\bunins|update|msiexec|steam|epic ?games|riot|battle\.?net|xbox|gaming|gog galaxy|launcher|\bgames?\b)", O);

    /// <summary>A wheel over these changes a value, a choice or a tab.</summary>
    private static readonly HashSet<string> Valued = new() { "slider", "spinbutton", "combobox", "listbox", "tab", "tablist", "menu", "menuitem" };

    /// <summary>
    /// THE ONE DECISION for what runs before the sentence is over, on words that may still change or be for somebody else. Yes only for a step
    /// of a closed list (open, window, back, web, scroll) that the checks of today allow without any word of the owner, that changes nothing and
    /// can be taken back, while the words are the owner's, the room is quiet and nothing in them takes it back. Everything else waits for the
    /// whole sentence and its rules: a key, a click, typing, sending, deleting, media, files, notes, rules, and whatever is said or shown.
    /// </summary>
    /// <param name="target">For a scroll: what is under the pointer.</param>
    /// <param name="focus">The field that has the keyboard, when known.</param>
    /// <param name="exe">The program in front, and its <paramref name="title"/>.</param>
    /// <param name="heard">The words so far.</param>
    /// <param name="to">What open, window or back brings up.</param>
    /// <param name="his">The owner said them: with the name, with the key, in a voice that is known to be theirs, or alone in a quiet room.</param>
    public static bool Ahead(Step step, Target? target, Target? focus, string exe, string title, string heard, Goal? to, bool his)
    {
        if (!his || heard.Contains('?') || heard.Contains('؟') || Guess.TakesBack(heard)) return false;
        // Their next keys would land in the new window, and they were writing a message, a password or a command.
        if (focus is { Role: "password" } || (focus is { IsField: true } && (RunsCode(exe) || Message(focus, exe, title)))) return false;
        switch (step)
        {
            case Step.Open:
                // An unread shortcut is an app of an installer; one to a document is a file.
                return to is { Kind: "exe" or "lnk" or "apps" or "store" } && Ordinary(to)
                    && (to.Kind is "apps" or "store" || to.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || to.Exe.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));
            case Step.Window or Step.Back:
                return to is { Kind: "window" } && Ordinary(to);
            case Step.Web w:
            {
                // A fixed site, and a search of the owner's words only: a half sentence that the AI finished is not theirs yet.
                var said = Core.Text.Split(Router.Key(heard), ' ').ToHashSet();
                return !w.Site.Contains('.') && Core.Text.Split(Router.Key(w.Query), ' ').All(said.Contains) && CheckWeb(w.Site, w.Query, new[] { heard }) is Verdict.Allow;
            }
            case Step.Scroll { At: null }:
                return target is { IsField: false } && !Valued.Contains(target.Role);
            default:
                return false;
        }
    }

    private static bool Ordinary(Goal to) => !NotOnGuess.IsMatch($"{to.Name} {to.Exe} {to.Title}") && !IsPasswordApp(to.Name + " " + to.Exe)
        && CheckOpen(to.Name, to.Exe, null, Array.Empty<string>()) is Verdict.Allow;
}
