using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What the owner's call of 25 December showed: lasting rules by voice, work that is closed unsaved, text without a box, and a search that never ends.</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>The rules as the AI was last shown them, which the number in "unrule 2" counts.</summary>
        public IReadOnlyList<string> Rules = Array.Empty<string>();
        /// <summary>How many rules were turned down, and the last one.</summary>
        public int Unkept;
        public string Refused = "";
        /// <summary>Rounds in a row that only looked for something.</summary>
        public int Hunts;
        /// <summary>How often a window was looked at again after it was closed.</summary>
        public int Shuts;
    }

    // ---- lasting rules -----------------------------------------------------------------------------------------

    /// <summary>A film, a call or another speaker could have said it.</summary>
    private static bool Loud(Said said) => !said.Sure && said.Near != Nearby.Quiet;
    private static bool Loud(Job j) => j.Unsure && j.Near != Nearby.Quiet;

    /// <summary>The words of the owner that can ask for a rule. "As a habit, I meant" goes on from what they said before.</summary>
    private List<string> Wishes(Job j) => (Loud(j) ? Enumerable.Empty<string>() : j.Words.Except(j.Added.Where(Loud).Select(a => a.Text)))
        .Concat(Loud(j) ? j.Added.Where(a => a.Sure).Select(a => a.Text) : talk.TakeLast(4).Where(t => !t.Done.Loud).Select(t => t.Done.Said)).ToList();

    /// <summary>Keeps a rule only when the owner's words ask for one and it is made of their words. What the AI hears of it. True: it needs another turn for that.</summary>
    private bool Rule(Job j, string rule)
    {
        var said = Wishes(j);
        // Of a nickname each name has to be theirs: it decides who gets a message.
        var theirs = said.Any(Standing.Wished) && Standing.Theirs(rule, said) && (Standing.Names(rule) is not { } nick || said.Any(s => Asked.Says(s, nick.Said)) && said.Any(s => Asked.Says(s, nick.Who)));
        if (!theirs)
        {
            j.Trail.Add("failed: the rule was not kept. " + (Loud(j) ? "Other voices or sound are near, so the owner has to begin it with your name. Tell them that, and write no rule" : "Only what the owner asked to have kept, in their own words"));
            j.ToldRule = true; j.Refused = rule;
            // The second one changes nothing. The owner hears it at the end, whatever the AI says.
            return ++j.Unkept == 1;
        }
        // "Remember that my car is at B2" comes as a rule, too. A fact goes on its own list, and only there.
        if (Lasting.Fact(rule, said) is { } fact) { j.Ruled = j.Fact = true; j.Unkept = 0; j.Trail.Add(Keep(fact)); return false; }
        // What somebody is called goes on the list of names, and only there.
        if (Standing.Names(rule) is { } n && Core.Naming.Fits(n.Said, n.Who, settings.Known, Spelling.Ordinary) is var (called, name))
        {
            var (kept, says) = Nickname(called, name);
            j.Trail.Add((kept ? "kept for good: " : "failed: ") + says);
            if (kept) { j.Ruled = true; j.Unkept = 0; return false; }
            j.Refused = rule;
            return ++j.Unkept == 1;
        }
        if (Settings.Unfit(rule) is { } unfit) { j.Refused = ""; j.Trail.Add("failed: " + unfit); return ++j.Unkept == 1; }
        var gone = settings.Rules.Where(r => Standing.Replaces(rule, r)).ToList();
        j.Ruled = true;
        if (settings.AddRule(rule)) j.Trail.Add("kept for good: " + Prompt.Quote(rule, Standing.Longest) + (gone.Count > 0 ? ", in place of " + string.Join(" and ", gone.Select(g => Prompt.Quote(g, Standing.Longest))) : "") + Unsaved);
        else if (settings.Rules.Count < Standing.Most) j.Trail.Add("this rule is kept already");
        else { j.Ruled = false; j.Refused = rule; j.Trail.Add($"failed: {Standing.Most} rules are kept already. Say that one has to go first"); return ++j.Unkept == 1; }
        j.Unkept = 0;
        return false;
    }

    /// <summary>A wish that only makes Onyx quieter does no harm from any voice in a call, so it needs no name. Its end does.</summary>
    private string Hush() => settings.AddRule(Standing.Quieter) || settings.Rules.Contains(Standing.Quieter)
        ? $"OK. When you talk to others I stay quiet, until you say “Onyx, you can talk again”.{Unsaved}" : $"{Standing.Most} rules are kept already. One has to go first.";

    /// <summary>Drops the rule, or after them the fact, that had this number when the AI wrote it. A film cannot take the owner's rules away. True: the AI has to hear why not.</summary>
    private bool Unrule(Job j, int n)
    {
        var fact = j.Facts.ElementAtOrDefault(n - 1 - j.Rules.Count);
        if (n < 1 || n > j.Rules.Count && fact is null) { j.Trail.Add("failed: there is no rule with that number"); return true; }
        if (Loud(j) && !j.Added.Exists(a => a.Sure)) { j.Trail.Add("failed: the rule stays. Other voices or sound are near, so the owner has to begin it with your name"); return ++j.Unkept == 1; }
        // "I took the car home" ends the fact of where the car is.
        if (!Wishes(j).Any(w => Standing.Ends(w) || fact is not null && Lasting.About(w, fact))) { j.Trail.Add("failed: the rule stays. Only the owner's own words end it"); return ++j.Unkept == 1; }
        j.Ruled = true;
        if (fact is not null) { settings.DropFact(fact); j.Trail.Add("no longer remembered: " + Prompt.Quote(fact, Lasting.Longest)); return false; }
        settings.DropRule(j.Rules[n - 1]);
        j.Trail.Add("dropped the rule " + Prompt.Quote(j.Rules[n - 1], Standing.Longest));
        return false;
    }

    /// <summary>The owner never hears a yes to a rule that was not kept, nor one that is not saved without a word of it.</summary>
    private string? Kept(Job j, string? say) => j.Unkept < 2 ? j.Ruled && Unsaved is { Length: > 0 } only && say?.Contains(only.Trim(), StringComparison.Ordinal) != true ? (say ?? "OK.") + only : say
        : (j.Refused.Length > 0 ? $"Not kept as a rule: {Prompt.Quote(j.Refused, 80)}." : "That rule stays.") + (Loud(j) ? " There is other sound, so begin with “Onyx”." : "");

    // ---- closing without saving --------------------------------------------------------------------------------

    /// <summary>
    /// The owner said that these changes may go. Unlike "delete it", that also counts from the open microphone while Onyx is already closing the window:
    /// the question on the screen is what they answer. The end of a breath counts for each part of it that closes something.
    /// </summary>
    private static bool Discards(Job j)
    {
        static string Whole(string part, string? breath) => breath is not null && Asked.ShutsUnsaved(part, breath) ? breath : part;
        var said = j.Added.Where(a => For(j, a.Chat) && !Loud(a)).Select(a => Whole(a.Text, a.Breath)).Reverse()
            .Concat(Loud(j) ? Array.Empty<string>() : j.Owners.Where(o => Asked.ShutsUnsaved(j.Text, o)).Prepend(Whole(j.Text, j.Breath))).Concat(j.Words).ToList();
        return Asked.For(Act.Unsaved, said);
    }

    /// <summary>The owner named the programs that are to go, and this is none of them: "close Notepad, don't save" throws nothing away in Paint. What names no program ("the drawing", "everything") is for the AI to place.</summary>
    private bool Unnamed(Job j) => j.Home is { } home && j.Words.Concat(j.Owners).SelectMany(Asked.Shuts).Distinct().ToList() is { Count: > 0 } names
        && names.TrueForAll(n => desk.Find(n) is { Entry: var e } && !e.Name.Equals(home.Name, StringComparison.OrdinalIgnoreCase) && !Asked.Says(home.Name, n)
            && !(e.Exe is { } exe && System.IO.Path.GetFileName(exe).Equals(System.IO.Path.GetFileName(home.Exe), StringComparison.OrdinalIgnoreCase)));

    private static readonly System.Text.RegularExpressions.Regex Shutting = new(@"^(?:clicked .*(?:\b(?:close|exit|quit)\b|إغلاق|اغلاق)|pressed (?:alt\+f4|ctrl\+w)$|closed )", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The owner said whether to save, and the AI is done right after it closed the window: the question that came then is still open. One more look, five in a request.</summary>
    private static bool Unanswered(Job j) => j.Trail.LastOrDefault() is { } last && Shutting.IsMatch(last) && (Discards(j) || j.Words.Any(Asked.Saves)) && ++j.Shuts <= 5;

    // ---- text without a box ------------------------------------------------------------------------------------

    /// <summary>
    /// The AI types, and nothing has the keyboard. The box of a window that has just opened gets it a moment later; else the text goes into the one box
    /// that the window has. Null: the keyboard is in a box by now, or nobody can tell which box is meant.
    /// </summary>
    private async Task<(Shot Shot, int N)?> OnlyBox(Job j, Front front)
    {
        Target? last = null;
        for (var clock = Stopwatch.StartNew(); ; await Task.Delay(Later.EveryMs, j.Token))
        {
            if ((await Task.Run(() => desk.Focus(front), j.Token))?.Target is { } f && (Cell(front, f)!.IsField || f.Role == "password")) return null;
            // After ctrl+f or ctrl+k the box is one that is still to come, and never the one that shows now.
            if (clock.ElapsedMilliseconds >= BeforeMs || j.Trail.LastOrDefault()?.StartsWith("pressed ", StringComparison.Ordinal) == true && clock.ElapsedMilliseconds >= BeforeMs / 2) return null;
            if (j.Trail.LastOrDefault()?.StartsWith("pressed ", StringComparison.Ordinal) == true) continue;
            var now = await Look(j);
            if (now.Blocked || !now.Front.Same(front)) return null;
            var title = desk.Title(front.Hwnd);
            var boxes = now.Targets.Where(t => t.IsField || t.Role == "password").Where(t => !(Browsers.Contains(front.Exe) && Bar.IsMatch(t.Label))).ToList();
            var one = boxes is [{ IsField: true } only] ? only : null;
            // A message may only follow a click on its chat: a search that opens late would send its words to whoever is open.
            if (one is not null && Safety.Message(one, front.Exe, title) && !Opens.IsMatch(j.Trail.LastOrDefault() ?? "")) return null;
            if (one is not null && one == last) return (now, now.Targets.ToList().IndexOf(one) + 1);
            last = one;
        }
    }

    /// <summary>"open Notepad", "type hello": the text needs no number of the old list, so the new window is looked at right here. Not where people chat: there the AI sees first who is open.</summary>
    private bool Blank(Job j, Step step, Shot shot) => step is Step.Type { N: null } && j.Trail.LastOrDefault()?.StartsWith("opened ", StringComparison.Ordinal) == true
        && j.Home is { } home && !shot.Front.Same(home) && !Browsers.Contains(home.Exe) && !Safety.Chats(home.Exe, desk.Title(home.Hwnd));

    private static readonly System.Text.RegularExpressions.Regex Bar = new("(?i)address|location bar|شريط العناوين", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // ---- a search that finds nothing ---------------------------------------------------------------------------

    /// <summary>After so many rounds that only looked, the AI hears it, and after so many more the request ends.</summary>
    private const int MostHunts = 5, LastHunts = 4;

    /// <summary>These steps only look for something. Any other one that works brings the request on.</summary>
    private static bool Searches(Step step) => step is Step.Hover or Step.Window or Step.Back;

    /// <summary>The round is over. One that only read neither counts nor starts the count again.</summary>
    private static void Hunt(Job j, bool got, bool searched) => j.Hunts = got ? 0 : searched ? j.Hunts + 1 : j.Hunts;
}
