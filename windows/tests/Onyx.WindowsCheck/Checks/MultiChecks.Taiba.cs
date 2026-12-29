using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class MultiChecks
{
    /// <summary>For the Taiba checks: a price out of the owner's files is in the turn, and still goes to no patient, since nobody said it in the chat.</summary>
    internal static async Task Priced(Headless on)
    {
        var inbox = new Inbox(Asks("Omar", "tell me about quorium"));
        var desk = Desk(inbox, out _);
        await Story(on, "a price out of the files goes to no patient by itself", desk, new ScriptedBrain(t =>
            t.Has("stands neither") ? "skip \"Omar\" \"asks the price of quorium\"" : t.Has("\"Omar: ") ? $"type 0 \"{Box}\" \"It is 12.5 KWD\"\nkey return\ndone" : Answers(t, true, "Omar")), async rig =>
        {
            await rig.Until(e => e.KnowsTaiba, "the facts to be read");
            await Beside(rig, "what does quorium D cost? answer the patients on respond.io");
            Expect(All(rig.Brain).Any(t => t.Has("\"Omar: ") && t.Has("\"price\":12.5")), "the price was in no turn, so this shows nothing");
            Same(Array.Empty<(string, string)>(), desk.Sent, "sent");
            Same("", inbox.Unsent("Omar"), "the box");
        });
    }
}
