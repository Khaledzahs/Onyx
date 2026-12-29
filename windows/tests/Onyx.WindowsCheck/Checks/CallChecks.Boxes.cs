using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Text in a message box that the owner wants changed, and clicks that missed though the control or the place was there.</summary>
internal sealed partial class CallChecks
{
    /// <summary>A page whose box gets the keyboard only a moment after the click.</summary>
    private sealed class Slowpoke(int ms) : FakeWindow("Edge", "msedge.exe", new Target("field", "Name"), new Target("button", "Next"))
    {
        public override void Clicked(Target hit)
        {
            if (hit.Label != "Name") return;
            Focus = null;
            Later(ms, () => Focus = Shows[0]);
        }
    }

    private static async Task Boxes(Headless on)
    {
        const string Old = "Can we meet on Monday", New = "Can we meet on Friday";

        foreach (var (words, changes) in new[]
        {
            ("replace it with can we meet on Friday", true), ("I want you to change the text to can we meet on Friday", true), ("no I need you to rewrite this for Friday", true),
            ("you have to delete that and write can we meet on Friday", true), ("write can we meet on Friday instead of that", true), ("put this instead, can we meet on Friday", true),
            ("write can we meet on Friday", false), ("tell him he can change it to Friday", false), ("write to him that I want to change it to Friday", false), ("say I will delete that on Friday", false),
        })
            await on.Story($"their own text stands in the box, and they say “{words}”: it {(changes ? "is changed" : "stays")}", async () =>
            {
                var chat = FakeWindow.Discord("Maiz", Old);
                chat.Focus = chat.Shows[1];
                using var rig = await InCall(new FakeDesk(chat), new ScriptedBrain(t => t.N > 1 ? "done" : $"key ctrl+a\ntype \"{New}\"\ndone"));
                await rig.Say(words, openMic: true);
                Expect(chat.Holds["Message @Maiz"] == (changes ? New : Old) && rig.Desk.Sent.Count == 0, $"holds “{chat.Holds["Message @Maiz"]}”, sent {rig.Desk.Sent.Count}: {Told(rig)}");
                // It has to hear which words work.
                if (rig.Brain.Turns[^1].Has("nobody asked to change")) Expect(rig.Brain.Turns[^1].Has("replace it"), rig.Brain.Turns[^1].Text);
            });

        await on.Story("a box that gets the keyboard late is typed into, and one that never gets it is not", async () =>
        {
            foreach (var (ms, types) in new[] { (430, true), (5000, false) })
            {
                var page = new Slowpoke(ms);
                using var rig = await Rig.Start(new FakeDesk(page), new ScriptedBrain(t => t.N > 1 ? "done" : "type 1 \"Name\" \"Maiz\"\ndone"));
                await rig.Say("write Maiz as the name");
                Expect(rig.Desk.Did.Contains("type Maiz") == types && rig.Brain.Turns.Count == (types ? 1 : 2), $"after {ms} ms: {string.Join(", ", rig.Desk.Did)}, {rig.Brain.Turns.Count} rounds");
            }
        });
    }

    private static async Task Misses(Headless on)
    {
        var row = new Target("row", "Second account", Rect: new RectD(100, 100, 400, 80));

        foreach (var hit in new[] { Screen.Hit.Covered, Screen.Hit.OtherApp })
            await on.Story($"the middle of a control is {hit}, and it is clicked where it shows", async () =>
            {
                var desk = new FakeDesk(new FakeWindow("Discord", "Discord.exe", row)) { Hits = at => at.X > 250 ? hit : Screen.Hit.Clear };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N > 1 ? "done" : "click 1 \"Second account\"\ndone"));
                await rig.Say("switch to the second account");
                Expect(desk.Did.SequenceEqual(new[] { "click Second account" }) && desk.Pointer.X is > 100 and <= 250 && rig.Brain.Turns.Count == 1, $"{string.Join(", ", desk.Did)} at {desk.Pointer}, {rig.Brain.Turns.Count} rounds");
            });

        await on.Story("a control that shows nowhere is not clicked, nor one of its buttons in its place", async () =>
        {
            foreach (var inside in new[] { false, true })
            {
                // The button stands first, so it is what the PC finds there.
                var remove = new Target("button", "Remove account", Rect: new RectD(100, 100, 200, 80));
                var desk = new FakeDesk(new FakeWindow("Discord", "Discord.exe", remove, row)) { Hits = at => inside && at.X < 300 ? Screen.Hit.Clear : Screen.Hit.OtherApp };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N > 1 ? "done" : "click 2 \"Second account\"\ndone"));
                await rig.Say("switch to the second account");
                Expect(desk.Did.Count == 0 && rig.Brain.Turns[^1].Has("covers that control"), $"button inside {inside}: {string.Join(", ", desk.Did)}");
            }
        });

        await on.Story("an invisible window of another app lies over the screen: a place in the picture is clicked, and under a real one it is not", async () =>
        {
            foreach (var glass in new[] { true, false })
            {
                var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", Editor)) { Over = new("Overlay overlay.exe", new RectD(0, 0, 1200, 900), 77, 78), Glass = glass };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "point 600 450 \"the drawing\"\ndone" : "done"));
                await rig.Say("click the drawing");
                Same(glass ? new[] { "click 601,451" } : Array.Empty<string>(), desk.Did, $"glass {glass}");
                if (!glass) Expect(rig.Brain.Turns[^1].Has("Another app covers that place"), rig.Brain.Turns[^1].Text);
            }
        });
    }
}
