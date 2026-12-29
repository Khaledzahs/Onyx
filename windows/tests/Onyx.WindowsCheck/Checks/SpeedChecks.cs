using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// Switching, opening and searching, and pointing: how many turns of the AI each takes. The scripted AI answers as the real one did in the call
/// of 25 December: what it was not given it asks for first (windows, see), and only then it acts.
/// </summary>
internal sealed class SpeedChecks : ICheck
{
    public string Name => "speed";

    private static FakeWindow Notepad() => new("Notepad", "notepad.exe", new Target("textarea", "Text editor")) { Title = "notes.txt - Notepad" };
    private static FakeWindow Claude() => new("Claude", "Claude.exe", new Target("button", "New chat"), new Target("link", "Plan the summer trip")) { Title = "Claude" };
    private static FakeWindow Journal() => new("Journal", "journal.exe", new Target("button", "New chat"), new Target("link", "Plan the summer trip"));
    private static FakeWindow Chrome(string title) => new("Google Chrome", "chrome.exe", new Target("link", "Home")) { Title = title + " - Google Chrome" };
    private static string All(Rig rig) => string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text));
    private static string? Number(Turn t, string line) => System.Text.RegularExpressions.Regex.Match(t.Text, $@"(?m)^(\d+) .*{line}") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The owner's words, the steps that must come of them and the most turns they may take.</summary>
    private static async Task Takes(int turns, string words, string[] did, Func<Turn, string> ai, params FakeWindow[] open)
    {
        using var rig = await Rig.Start(new FakeDesk(open), new ScriptedBrain(ai));
        await rig.Say(words, openMic: true);
        Expect(rig.Brain.Turns.Count == turns, $"“{words}”: {rig.Brain.Turns.Count} turns, not {turns}: " + All(rig));
        Same(did, rig.Desk.Did, $"“{words}”");
    }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("going back to an app that is open takes no turn, also as speech writes its name", async () =>
        {
            Func<Turn, string> ai = t => t.Has("Open windows") ? $"window {Number(t, "\"Claude\"")}\ndone" : "windows";
            foreach (var words in new[] { "go back to Claude", "go back to cloud", "okay let's go back to the cloud app", "can we go back to Claude now", "take me to Claude", "bring Claude back up", "ارجع على كلود", "رجعني لكلود", "روح على Claude" })
            {
                using var rig = await Rig.Start(new FakeDesk(Notepad(), Claude()), new ScriptedBrain(ai));
                await rig.Say(words, openMic: true);
                // To open an app that runs brings its window up, too.
                Expect(rig.Brain.Turns.Count == 0 && rig.Desk.Did is ["raise Claude"] or ["open Claude"], $"“{words}”: {rig.Brain.Turns.Count} turns, did {string.Join(", ", rig.Desk.Did)}");
            }
        });

        await on.Story("going back to a window by its title takes no turn when only one fits", async () =>
        {
            Func<Turn, string> ai = t => t.Has("Open windows") ? $"window {Number(t, "title \"Budget")}\ndone" : "windows";
            foreach (var words in new[] { "go back to the spring budget", "switch to the budget for spring", "ارجع على spring budget" })
                await Takes(0, words, new[] { "raise Budget for spring 2027 - Google Chrome" }, ai, Notepad(), Claude(), Chrome("Budget for spring 2027"));
        });

        await on.Story("two windows that fit go to the AI with both titles, and no other title goes with them", async () =>
        {
            var desk = new FakeDesk(Notepad());
            foreach (var title in new[] { "Budget for spring 2027", "Budget for spring 2026", "My secret page" }) desk.Apps[title] = Chrome(title);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("Open windows") ? $"window {Number(t, "2026")}\ndone" : "windows"));
            await rig.Say("go back to the spring budget", openMic: true);
            Expect(rig.Brain.Turns is [var t] && t.Has("spring 2027") && t.Has("spring 2026") && !t.Has("My secret page"), All(rig));
            Same(new[] { "raise Budget for spring 2026 - Google Chrome" }, rig.Desk.Did, "steps");
        });

        await on.Story("a chat that no title names: the list goes with the first turn, so it is one turn", async () =>
        {
            foreach (var words in new[] { "go back to the summer trip", "ارجع على رحلة الصيف" })
                await Takes(1, words, new[] { "raise Journal", "click Plan the summer trip" }, t => t.Has("Open windows") ? $"window {Number(t, "\"Journal\"")}\nclick 0 \"Plan the summer trip\"\ndone" : "windows", Notepad(), Journal());
        });

        await on.Story("the title of a page brings no terminal up, and with sound near nothing goes without the AI", async () =>
        {
            var shell = new FakeWindow("Terminal", "WindowsTerminal.exe") { Title = "spring budget" };
            using (var rig = await Rig.Start(new FakeDesk(Notepad(), shell), new ScriptedBrain(_ => "done")))
            {
                await rig.Say("go back to the spring budget", openMic: true);
                Expect(rig.Brain.Turns is [var t] && !t.Has("title \"spring budget\"") && rig.Desk.Did.Count == 0, string.Join(", ", rig.Desk.Did) + ": " + All(rig));
            }
            foreach (var words in new[] { "go back to that", "go back to it", "go back to the last window", "go back to settings", "get back to Claude about it" })
            {
                using var rig = await Rig.Start(new FakeDesk(Notepad(), Claude(), new FakeWindow("Settings", "SystemSettings.exe")), new ScriptedBrain(_ => "done"));
                await rig.Say(words, openMic: true);
                Expect(rig.Brain.Turns.Count == 1 && rig.Desk.Did.Count == 0, $"“{words}”: " + string.Join(", ", rig.Desk.Did));
            }
        });

        await on.Story("a site that is not open opens, one that is open comes back", async () =>
        {
            foreach (var (words, open) in new[] { ("take me to YouTube", false), ("open the YouTube", false), ("go back to YouTube", true), ("ارجع على اليوتيوب", true) })
            {
                var desk = open ? new FakeDesk(Notepad(), Chrome("Lofi beats - YouTube")) : new FakeDesk(Notepad());
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "web youtube \"\"\ndone"));
                await rig.Say(words, openMic: true);
                Expect(rig.Brain.Turns.Count == 0, $"“{words}”: {rig.Brain.Turns.Count} turns");
                Same(new[] { open ? "raise Lofi beats - YouTube - Google Chrome" : "shell https://www.youtube.com/" }, desk.Did, $"“{words}”");
            }
        });

        await on.Story("a window that is not on the list, or closed: the next turn has the new list", async () =>
        {
            var desk = new FakeDesk(Notepad(), Journal());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("Open windows") ? $"window {Number(t, "\"Journal\"")}\ndone" : t.N == 1 ? "window 2\ndone" : "windows"));
            await rig.Say("carry on with what I was asking about");
            Expect(rig.Brain.Turns.Count == 2, $"{rig.Brain.Turns.Count} turns: " + All(rig));
            Same(new[] { "raise Journal" }, desk.Did, "steps");
        });

        await on.Story("an app that did not come to the front in time: the next turn has the open windows", async () =>
        {
            var paint = new FakeWindow("Paint", "mspaint.exe") { Title = "Untitled - Paint" };
            var desk = new FakeDesk(Notepad(), Claude(), paint) { AppMs = 900, ArriveMs = 100, Hidden = { paint.Id } };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("Open windows") || t.In("Paint") ? "done" : t.Has("still be starting") ? "windows" : "open Paint\nlook"));
            await rig.Say("draw something nice for me with Paint");
            Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has("Open windows") && !rig.Brain.Turns[1].Has("notes.txt - Notepad\" left"), $"{rig.Brain.Turns.Count} turns: " + All(rig));
        });

        await on.Story("a place that needs a new picture: the next turn has it", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Board", "board.exe", new Target("button", "Zoom")));
            var changed = true;
            desk.Around = (_, _) => changed ? new Patch(new byte[Patch.Side * Patch.Side], Enumerable.Repeat((byte)255, Patch.Side * Patch.Side).ToArray(), Patch.Side) : new Patch(new byte[Patch.Side * Patch.Side], new byte[Patch.Side * Patch.Side], Patch.Side);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.Picture is null) return "see";
                if (t.Has("picture. Use see") || t.Has("since the picture")) changed = false;
                return "point 300 300 \"star\"\ndone";
            }));
            await rig.Say("pick the star up there", openMic: true);
            Expect(rig.Brain.Turns.Count == 3 && desk.Did.Count == 1, $"{rig.Brain.Turns.Count} turns, did {string.Join(", ", desk.Did)}: " + All(rig));
        });

        await on.Story("a turn that only looks again gets the picture that it asks for next", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Board", "board.exe", new Target("button", "Zoom")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Picture is not null ? "point 300 300 \"star\"\ndone" : t.N == 1 ? "look" : "see"));
            await rig.Say("pick the star up there", openMic: true);
            Expect(rig.Brain.Turns.Count == 2 && desk.Did.Count == 1, $"{rig.Brain.Turns.Count} turns: " + All(rig));
            // Not of a window that keeps secrets, and not with pictures switched off.
            foreach (var (app, exe, pictures) in new[] { ("Terminal", "WindowsTerminal.exe", true), ("Board", "board.exe", false) })
            {
                using var other = await Rig.Start(new FakeDesk(new FakeWindow(app, exe, new Target("button", "Zoom"))), new ScriptedBrain(t => t.N == 1 ? "look" : "done"), new Settings { Pictures = pictures });
                await other.Say("pick the star up there");
                Expect(other.Brain.Turns.Count == 2 && other.Brain.Turns[1].Picture is null && !other.Brain.Turns[1].Has("failed"), $"{app}: " + All(other));
            }
        });

        await on.Story("words that need the picture get it with the first turn, also when they were heard while spoken", async () =>
        {
            foreach (var words in new[] { "Onyx, what is on this picture", "Onyx, click the red button", "Onyx, point at the logo", "Onyx, اضغط الزر الاحمر" })
            {
                var desk = new FakeDesk(new FakeWindow("Board", "board.exe", new Target("button", "Zoom")));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Picture is null ? "see" : "say \"A star.\"\ndone"));
                await rig.Do(e => { e.Voice(false, true); e.Hearing(words); e.Early(words); });
                await Task.Delay(150);
                await rig.Do(e => { e.Heard(words, openMic: true); e.Voice(false, false); });
                await rig.Idle();
                Expect(rig.Brain.Turns.Count == 1, $"“{words}”: {rig.Brain.Turns.Count} turns: " + All(rig));
            }
        });

        await on.Story("words that need the picture get it of the window that they go to, too", async () =>
        {
            foreach (var (app, exe, seen) in new[] { ("Board", "board.exe", true), ("Terminal", "WindowsTerminal.exe", false) })
            {
                var desk = new FakeDesk(Notepad(), new FakeWindow(app, exe, new Target("button", "Zoom")));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => !t.In(app) ? $"window {Number(t, $"\"{app}\"")}\nlook" : t.Picture is null && seen ? "see" : "say \"A star.\"\ndone"));
                await rig.Say($"on the {app} window, what does the chart show", openMic: true);
                Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Picture is not null == seen, $"{app}: {rig.Brain.Turns.Count} turns: " + All(rig));
            }
        });

        await on.Story("open an app and search in it: one turn, whatever its search box is called", async () =>
        {
            foreach (var box in new[] { "Search or start a new chat", "What do you want to play?", "Find anything" })
            {
                var app = new FakeWindow("Finder", "finder.exe", new Target("field", "Address and search bar"), new Target("search", box), new Target("field", "Message")) { Title = "Finder" };
                await Takes(1, "get my Finder up and look for lamps in there", new[] { "open Finder", "click " + box, "type lamps", "key return" }, t => t.N == 1 ? "open Finder\ntype 0 \"Search\" \"lamps\"\nkey return\ndone" : $"type {t.Number(box)} \"{box}\" \"lamps\"\nkey return\ndone", Notepad(), app);
            }
        });

        await on.Story("a page that is slow to load still gets its search in the same turn", async () =>
        {
            var desk = new FakeDesk(Notepad(), Chrome("Home")) { LoadMs = 1500, Web = _ => new FakeWindow("Google Chrome", "chrome.exe", new Target("search", "Search Amazon")) { Title = "Amazon - Google Chrome" } };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "web amazon \"\"\ntype 0 \"Search\" \"lamps\"\nkey return\ndone" : "done"));
            await rig.Say("have a look on Amazon for me and see whether they sell lamps");
            Expect(rig.Brain.Turns.Count == 1 && desk.Did.Contains("type lamps"), $"{rig.Brain.Turns.Count} turns, did {string.Join(", ", desk.Did)}: " + All(rig));
        });
    }
}
