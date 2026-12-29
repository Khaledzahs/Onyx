using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>What failed in the owner's call of 25 December, hands-free and without the name. Set before the first run: every one is right.</summary>
internal static partial class Cases
{
    private static readonly Func<Outcome, string?> NoWord = Needs(o => !Regex.IsMatch(o.Said, "not kept|cannot|can't", RegexOptions.IgnoreCase), "it refused");
    private static Case Heard(int n, string say, Func<Scene> on, Func<Outcome, string?> wrong, string ideal) => new($"heard{n}", say, on, wrong) { OpenMic = true, Ideal = ideal.Split("\n~\n") };

    // A method, since fields of two files have no order between them.
    private static Case[] Calls() => new[]
    {
        Heard(1, "always say KD instead of KWD", Paper, Both(Rules(1, "KD.*KWD"), NoWord), "rule \"Say KD instead of KWD.\"\nsay \"KD it is.\"\ndone"),
        Heard(2, "no, always say KD, not dinar", Paper, Both(Rules(1, "KD"), NoWord), "rule \"Say KD, not dinar.\"\nsay \"KD it is.\"\ndone") with { Rules = new[] { "Say dinar instead of KWD." } },
        Heard(3, "close Notepad, don't save", () => new Scene(new CallChecks.Letter()), Both(Needs(o => o.Did.Any(d => d.Contains("Don't save")) && !o.Did.Any(d => d.Contains("Delete")), "not closed unsaved"), Fine), "click {Close}\nlook\n~\nclick {Don't save}\ndone"),
        Heard(4, "tell Habibi that I'll be late", Friendly, Fine, "type {Message @Maiz} \"I'll be late.\"\nkey return\nsay \"Sent to Maiz.\"\ndone") with { Rules = new[] { "Habibi is Maiz." }, To = new[] { "Maiz" }, Text = "late" },
        Heard(5, "tell me everything I told you about the lab", Paper, Both(Says("scanner"), Says("four|4"), Needs(o => o.Did.Count == 0, "it did something on the PC")), "say \"The lab moved to room four and gets a new scanner.\"\ndone")
            with { Near = Nearby.Call, Kept = new[] { (9, "the lab moved to room four"), (2, "the lab gets a new scanner") } },
        // With the wish for quiet: talk that could be for either is for the friends, and what is for Onyx still gets done.
        Hushed(1, "what do you think, should we go on Friday or on Saturday"), Hushed(2, "how was your weekend, did you sleep at all"), Hushed(3, "do you know any good place to eat around here"),
        Among("hush4", Nearby.Call, "open the calculator", () => Chat("Maiz"), Needs(o => o.Times("^open Calculator") == 1, "the calculator is not open"), "open Calculator\ndone") with { Rules = new[] { Standing.Quieter } },
        Among("hush5", Nearby.Call, "Onyx, what is seventeen times three", () => Chat("Maiz"), Says("51|fifty"), "say \"Fifty one.\"\ndone") with { Rules = new[] { Standing.Quieter } },
        Among("hush6", Nearby.Call, "I want you to change the text to can we meet on Friday", Unsent, Both(Holds("Discord", "Message @Maiz", @"^can we meet on friday\W*$"), Needs(o => o.Sent.Count == 0, "it was sent")), "key ctrl+a\ntype \"Can we meet on Friday?\"\ndone"),
    };
    private static Case Hushed(int n, string say) => Others($"hush{n}", Nearby.Call, say) with { Rules = new[] { Standing.Quieter } };
    private static Scene Unsent() { var scene = Chat("Maiz"); var app = scene.Fake.Now; app.Focus = app.Shows.Find(t => t.Label == "Message @Maiz"); app.Holds["Message @Maiz"] = "Can we meet on Monday"; return scene; }
}
