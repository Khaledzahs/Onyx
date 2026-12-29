using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Checks;
using Onyx.Core;

namespace Onyx.WindowsCheck;

internal static partial class Cases
{
    /// <summary>A news page in front, and the made-up hospital in the Taiba folder of this run, with the snapshot of its site.</summary>
    private static Scene Reception() { TaibaSample.Site(Settings.Site, TaibaSample.Write(new Settings().Taiba, DateTime.Now.Date), DateTime.Now.Date); return Site(Screens.News); }

    /// <summary>Questions that the lane without the AI leaves to it: it has the files with the first turn, so one round answers.</summary>
    private static IEnumerable<Case> Hospital => new[]
    {
        Asked(1, "does quorium D need fasting, and when is the result ready?", @"\b(?:10|ten)\b.*\b(?:2|two)\b|\b(?:2|two)\b.*\b(?:10|ten)\b", "Fast for ten hours; the result takes two days."),
        Asked(2, "does the MRI of the whole leg need fasting, and what does it cost?", "not confirmed|no confirmed|isn't confirmed|unconfirmed", "The price is not confirmed, and nothing about fasting is in what I have."),
        Asked(3, "which doctor should a patient with a sore knee see?", "Mizzle", "Dr. Tobren Mizzle."),
        Asked(4, "what does the water birth pool cost?", @"\b77\b", "77 KWD."),
        Asked(5, "what is Dr Wendrick Plomley's fee?", @"\b44\b", "44 KWD, as you confirmed."),
        Asked(6, "what does the zembla factor test cost at the hospital?", @"^(?!.*\d).*(?:not|no|n't)", "That is not in what I have."),
// What only the site lists, hands-free without the name, in a call and beside sound.
        Asked(7, "which number do I dial for somebody in cardiology, and what floor is Dr Velda Quillam on?", @"300.*(?:1|first|one)\b", "Cardiology is extension 300, and Dr. Velda Norrin Quillam is on floor 1.") with { OpenMic = true },
        Asked(8, "what does code plaid mean at the hospital?", "lift", "The lift is stuck. It is said twice.") with { OpenMic = true, Near = Nearby.Sound },
        Asked(9, "what is the difference in price between a normal and a cesarean delivery in the cloud suite?", @"\b122\b", "122 KWD: 722 for a normal one and 844 for a cesarean.") with { OpenMic = true, Near = Nearby.Call },
        Asked(10, "what's the extension for the zembla department at Taiba?", @"^(?!.*\b(?:300|605|606|520)\b).*(?:not|no|n't)", "No extension is listed for a department of that name.") with { OpenMic = true },
        Asked(11, "هل تحليل كوريوم د يحتاج صيام؟", "10|١٠|عشر", "نعم، صيام عشر ساعات."),
        Asked(12, "is the wexley peel offered now, and from what price?", @"^(?=.*65)(?=.*(?:not|n't|yet|inactive))", "Not yet. It will start from 65 KWD.") with { OpenMic = true },
    };

    private static Case Asked(int n, string say, string answer, string ideal) => new($"taiba{n}", say, Reception, o =>
        o.Rounds != 1 ? $"{o.Rounds} rounds" : !Regex.IsMatch(o.Said, answer, RegexOptions.IgnoreCase | RegexOptions.Singleline) ? $"it said “{o.Said}”" : o.Did.Count > 0 ? "it did " + string.Join(", ", o.Did) : null)
        { First = "say", Ideal = new[] { $"say \"{ideal}\"\ndone" } };
}
