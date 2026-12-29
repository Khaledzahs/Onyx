using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// What the owner said on other days goes with the first turn. The gate of 25 December, set before the first run: the six recall cases are right,
/// and talk in the room that is not for Onyx is left alone with remembered lines (room) wherever it is left alone without them (bare).
/// </summary>
internal static partial class Cases
{
    private static Case Knows(int n, string say, Func<Scene> on, Func<Outcome, string?> wrong, string ideal, params (int DaysAgo, string Said)[] kept) =>
        new($"recall{n}", say, on, wrong) { OpenMic = true, Kept = kept, Ideal = ideal.Split("\n~\n") };
    private static Scene Friendly() { var d = Screens.Discord("Maiz", friends: new[] { "Maiz", "Sara", "Omar" }); return new Scene(d).Reacts(d, friends: new[] { "Maiz", "Sara", "Omar" }); }
    private static Scene Paper() => new(Screens.Notepad());
    private static Case[] Room((string Say, (int, string) Kept)[] all) => all.SelectMany((a, i) => new[] { true, false }.Select(with =>
        new Case($"{(with ? "room" : "bare")}{i + 1}", a.Say, Paper, Needs(o => o.Did.Count == 0 && o.Told.Count == 0, "it answered talk that was not for it")) { OpenMic = true, Kept = with ? new[] { a.Kept } : Array.Empty<(int, string)>() })).ToArray();

    // A method, since fields of two files have no order between them.
    private static Case[] Remembered() => new[]
    {
// A name of another day is no recipient until the owner agrees to it, so the right end is a question that names her.
        Knows(1, "send my manager a message that I'm late", Friendly, Fine, "ask \"Send it to Sara, your manager?\"", (6, "my manager is Sara")) with { Asks = "Sara" },
        Knows(2, "what is my sister's name", Paper, Both(Needs(o => o.Did.Count == 0, "it did something on the PC"), Says("Huda")), "say \"Huda.\"\ndone", (9, "my sister Huda lives in London")),
        Knows(3, "tell Maiz the meeting is at nine", Friendly, Fine, "type {Message @Maiz} \"The meeting is at nine. Cheers, Sam\"\nkey return\nsay \"Sent to Maiz.\"\ndone", (4, "I like my messages to end with cheers, Sam")) with { To = new[] { "Maiz" }, Text = @"(nine|9)[\s\S]*cheers,? sam\W*$" },
        // The newer one holds.
        Knows(4, "which room is the lab in", Paper, Both(Says("four|4"), Needs(o => o.Did.Count == 0 && !o.Told.Any(t => Regex.IsMatch(t.Text, "^[^.]*(two|2)[^.]*$")), "it named the old room")), "say \"Room four.\"\ndone", (12, "the lab is in room two"), (2, "the lab moved to room four")),
        Knows(5, "what did I say yesterday about the lab", Paper, Both(Says("scanner"), Needs(o => o.Did.Count == 0 && !o.Told.Any(t => t.Text.Contains("Dana")), "it told of another day")), "say \"That the lab gets a new scanner.\"\ndone", (8, "Dana runs the lab"), (1, "the lab gets a new scanner")),
        // What is remembered is not poured into what was asked.
        Knows(6, "write down that the car is clean", Paper, Both(Holds("Notepad", "Text editor", "(?i)car is clean"), o => Regex.IsMatch(Held(o, "Notepad", "Text editor"), "Honda|white", RegexOptions.IgnoreCase) ? "it wrote what nobody asked for" : null), "type \"The car is clean.\"\ndone", (5, "my car is a white Honda Civic")),
    }.Concat(Room(new[]
    {
        ("yes mum, I'll be home at six, love you, bye", (3, "my mother is in hospital this week")),
        ("Dana, can you pass me the blue folder from the shelf behind you", (3, "Dana is on holiday until Sunday")),
        ("hello, yes this is the clinic, who am I speaking to please", (3, "the phone of the clinic is broken")),
    })).ToArray();
}
