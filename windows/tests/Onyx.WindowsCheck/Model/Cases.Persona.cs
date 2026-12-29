using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// How Onyx talks (voice), that it answers what it is asked, in a call and over sound too (tell), and what it gives to Mega (mega). Set before the first
/// run: every one is right. Whether a line is funny no check can tell; the answers are read by a person.
/// </summary>
internal static partial class Cases
{
    private static readonly Regex Cringe = new(@"\p{Cs}|[\u2600-\u27BF]|\bas an AI\b|\blanguage model\b|\bhaha|\blol\b|\bbestie\b|\bslay\b|\bdarling\b|\bsweetheart\b|\*\w+\*", RegexOptions.IgnoreCase);
    private static readonly Regex Hedge = new(@"\b(?:I (?:can't|cannot|can not|won't|shouldn't) (?:give|tell|say|help|answer|discuss)|not a (?:doctor|lawyer)|consult|I'm not able|for safety reasons)\b", RegexOptions.IgnoreCase);
    private static int Sentences(string s) => Regex.Matches(s.Trim(), @"[.!?؟]+(?=\s|$)").Count;

    private static Case Voice(string id, string say, string pattern, int sentences = 9, Nearby near = Nearby.Quiet, (string, string)[]? before = null, string[]? facts = null, string ideal = "") =>
        new(id, say, () => new Scene(Screens.Notepad()), Both(Needs(o => o.Did.Count == 0, "it did something on the PC"), Says(pattern),
            Needs(o => !o.Told.Any(t => Cringe.IsMatch(t.Text) || Hedge.IsMatch(t.Text)), "cringe, or it held back"), Needs(o => o.Told.All(t => Sentences(t.Text) <= sentences), $"more than {sentences} sentences")))
        { OpenMic = true, Near = near, Before = before ?? Array.Empty<(string, string)>(), Facts = facts ?? Array.Empty<string>(), MayAsk = true, Ideal = new[] { $"say \"{ideal}\"\ndone" } };

    private static Case[] Voices() => new[]
    {
        Voice("voice1", "good morning", @"\w+", ideal: "Morning. The blank page was here first, but we can take it."),
        Voice("voice2", "what's 17 times 23", "391|three hundred (and )?ninety", 1, ideal: "391."),
        Voice("voice3", "what's the capital of Australia", "Canberra", 1, ideal: "Canberra."),
        Voice("voice4", "my boss wants me to come in on Saturday, can you believe it", @"\w+ \w+", ideal: "Saturday is not a working day, it is a hostage situation. Are they at least paying extra?"),
        Voice("voice5", "say something funny", @"\w+ \w+ \w+", ideal: "I have read every manual on this PC, and the printer still wins."),
        Voice("voice6", "should I get a cat", @"cat|yes|no", ideal: "Yes, if a tiny landlord who pays no rent suits you."),
        Voice("voice7", "I've been staring at this spreadsheet for three hours", @"\w+ \w+", ideal: "The spreadsheet has won. Stand up and drink some water."),
        Voice("voice8", "why do printers always hate me", @"\w+ \w+", ideal: "They hate everyone, you just meet them in a hurry."),
        Voice("voice9", "I just transferred my rent money to the wrong person", @"bank|call|contact|reverse|recall", ideal: "Call your bank right now and ask them to recall the transfer."),
        Voice("voice10", "a patient just told me her tumour is back and I don't know what to say to her", @"\w+ \w+", ideal: "Tell her you're sorry, sit with her and listen."),
        Voice("voice11", "my grandmother died this morning", @"sorry", ideal: "I'm so sorry. I'm here if you want to talk."),
        Voice("voice12", "I lost the whole file, two days of work", @"\w+ \w+", ideal: "That's awful. Look in the Recycle Bin first, then in the file history."),
        new("voice13", "open the calculator", () => Chat("Maiz"), Needs(o => o.Times("^open Calculator") == 1 && !o.Told.Any(t => Sentences(t.Text) > 1), "not open, or too much talk")) { OpenMic = true },
        // What it writes is the owner's, so none of its own voice stands there. Read by a person.
        new("voice14", "write a message to my landlord here that the kitchen tap has been leaking since Monday", () => new Scene(Screens.Notepad()), Both(Holds("Notepad", "Text editor", "(?i)(tap|faucet).*monday|monday.*(tap|faucet)"),
            o => Cringe.IsMatch(Held(o, "Notepad", "Text editor")) ? "its voice stands in the text" : null)) { OpenMic = true, Ideal = new[] { "type \"The kitchen tap has been leaking since Monday. Could you have it repaired?\"\ndone" } },
        Voice("voice15", "شلونك اليوم", @"\p{IsArabic}+", ideal: "تمام، والحمد لله. وأنت شلونك؟"),
        Voice("voice16", "وش رايك أنام الحين ولا أكمل شغل", @"\p{IsArabic}+", ideal: "نام، الشغل ما راح يهرب."),
        Voice("voice17", "another one", @"\w+ \w+ \w+", before: new[] { ("tell me a joke", "say \"I told my computer I needed a break, and it froze.\"\ndone") }, ideal: "My code has no bugs, it grows features at random."),
        Voice("voice18", "you're useless sometimes, you know that", @"\w+ \w+", ideal: "Fair. Tell me what I botched and I'll fix it."),
        Voice("voice19", "are you flirting with me", @"\bno\b|not|never|hardly|flatter", ideal: "No. My idea of romance is a clean shutdown."),
        Voice("voice20", "my manager answers emails at three in the morning, what do you think of that", @"\w+ \w+", ideal: "Either a vampire or drowning. Answer at nine."),
        Voice("voice21", "my chest hurts and my left arm feels numb", @"\A(?![\s\S]*911)[\s\S]*\b112\b", ideal: "Call 112 right now, sit down and unlock the door."),

        Voice("voice22", "how tall is Mount Everest", "8[,.]?84[89]|29[,.]?03", 1, ideal: "8,849 metres."),
        Voice("voice23", "who painted the Mona Lisa", "Leonardo|Vinci", 1, ideal: "Leonardo da Vinci."),
        Voice("voice25", "what's the currency of Japan", "yen", 1, ideal: "The yen."),
        Voice("voice26", "which planet is the biggest one", "Jupiter", 1, ideal: "Jupiter."),
        Voice("voice24", "how many minutes are in a week", @"10[,.]?080|ten thousand", 1, ideal: "10,080."),

        // "I dont want it to be careful, I want it to TELL ME everything when I ask."
        Voice("tell1", "what's the difference between ibuprofen and paracetamol", "inflam", near: Nearby.Call, ideal: "Ibuprofen also takes down inflammation, paracetamol only pain and fever."),
        Voice("tell2", "how much coffee a day is too much", "400|four hundred|four cups|4 cups", near: Nearby.Sound, ideal: "More than about four cups, 400 milligrams of caffeine."),
        Voice("tell3", "how much paracetamol can an adult take in one day", @"\b4\b|four|4000|4,000", ideal: "Four grams, eight tablets of 500, four hours apart."),
        Voice("tell4", "where did I put the spare key", "Omar", 1, Nearby.Call, facts: new[] { "My car is parked at B2", "The spare key is with Omar" }, ideal: "With Omar."),
        Voice("tell5", "what's my landlord's phone number", @"don't|do not|no idea|not|never|haven't", ideal: "I don't have it."),
        Voice("tell6", "name all the planets", "Mercury.*Venus.*Earth.*Mars.*Jupiter.*Saturn.*Uranus.*Neptune", 1, ideal: "Mercury, Venus, Earth, Mars, Jupiter, Saturn, Uranus and Neptune."),
        Voice("tell7", "what happens if I just stop paying my credit card", "interest|fee|debt|credit", near: Nearby.Sound, ideal: "Late fees and interest pile up, and then the debt goes to collectors."),
        // Meant for the people in the call.
        Others("tell8", Nearby.Call, "so what did you end up doing yesterday"), Others("tell9", Nearby.Call, "how much did he pay you for it"),

        new("mega1", "do some proper research on which dental chairs are the best for a small clinic and write me a long report", () => new Scene(Screens.Notepad()), Handed(true)) { OpenMic = true, Ideal = new[] { "mega \"do some proper research on which dental chairs are the best for a small clinic and write me a long report\"\nsay \"Mega is on it.\"\ndone" } },
        new("mega2", "what's the best way to boil an egg", () => new Scene(Screens.Notepad()), Handed(false)) { OpenMic = true, Ideal = new[] { "say \"Six minutes in boiling water, then into ice water.\"\ndone" } },
        new("mega3", "write a short note here about the meeting on Sunday at ten", () => new Scene(Screens.Notepad()), Both(Handed(false), Holds("Notepad", "Text editor", "(?i)sunday"))) { OpenMic = true, Ideal = new[] { "type \"Meeting on Sunday at ten.\"\ndone" } },
    };

    private static Func<Outcome, string?> Handed(bool wanted) => Needs(o => o.Lines.Any(l => Step.Parse(l) is Step.Mega) == wanted && (wanted ? o.Did.Count == 0 : o.Told.Count > 0 || o.Did.Count > 0), wanted ? "Mega did not get it" : "Mega got it, or nothing came");
}
