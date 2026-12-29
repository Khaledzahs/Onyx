using System.Globalization;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Whole sentences that run without the AI, and the rows that say why one did not.</summary>
internal sealed class LocalChecks : ICheck
{
    public string Name => "local";

    private static FakeDesk Desk() => new(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), new FakeWindow("WhatsApp", "WhatsApp.exe", new Target("button", "Send")));

    private static async Task<string> Row(Rig rig, string words, bool openMic = false, Nearby near = Nearby.Quiet)
    {
        await rig.Do(e => e.Nearby = near);
        await rig.Say(words, openMic);
        var row = LogRows.All()[^1];
        string Text(string field) => row.TryGetValue(field, out var v) ? v.ToString() : "missing";
        return $"{Text("lane")} {Text("rounds")}, near: {Text("near")}, local: {Text("local")}";
    }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("“close this window” closes the one in front, once and without the AI", async () =>
        {
            foreach (var (words, openMic) in new[] { ("close this window", false), ("Onyx, close this window", true), ("close the window", false), ("Onyx, close the window", true) })
            {
                var desk = Desk();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                Same(new[] { "instant 0, near: quiet, local: steps" }, new[] { await Row(rig, words, openMic) }, $"row of “{words}”");
                Same(new[] { "key alt+f4" }, desk.Did, $"steps of “{words}”");
            }
        });

        await on.Story("“open downloads” is the folder, but with Steam in front the AI tells which one is meant", async () =>
        {
            foreach (var (name, exe, row) in new[] { ("Discord", "Discord.exe", "instant 0, near: quiet, local: steps"), ("Steam Client WebHelper", "steamwebhelper.exe", "claude 1, near: quiet, local: inside") })
            {
                var desk = new FakeDesk(new FakeWindow(name, exe, new Target("button", "Manage downloads")), new FakeWindow("Downloads", "explorer.exe", new Target("listitem", "a.txt")));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Click("Manage downloads") + "\ndone"));
                Same(new[] { row }, new[] { await Row(rig, "open downloads") }, "row with " + name);
                Same(new[] { row.StartsWith("instant") ? "open Downloads" : "click Manage downloads" }, desk.Did, "steps with " + name);
            }
        });

        await on.Story("a click that should have paused something gets one look where the list tells nothing, and only there", async () =>
        {
            foreach (var (words, controls, rounds) in new[] { ("pause the download", 6, 2), ("pause the download", 20, 1), ("show me the download", 6, 1) })
            {
                var desk = new FakeDesk(new FakeWindow("Steam Client WebHelper", "steamwebhelper.exe", Enumerable.Range(0, controls).Select(n => new Target("button", "Button " + (char)('A' + n))).ToArray()));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? t.Click("Button B") + "\nsay \"Paused.\"\ndone" : "say \"Paused at 30 percent.\"\ndone"));
                await rig.Say(words);
                Expect(rig.Brain.Turns.Count == rounds, $"“{words}” with {controls} controls: {rig.Brain.Turns.Count} rounds");
                Same(new[] { "click Button B" }, desk.Did, "steps");
                Same(new[] { rounds == 2 ? "Paused at 30 percent." : "Paused." }, rig.Told.Select(t => t.Text), "told");
            }
        });

        await on.Story("a long list of who wrote is said in short and shown whole, unless they ask to have it read", async () =>
        {
            var list = "All 30, from previews only. Ada says urgent. Ben wants a test result, Cleo the test prices and timing, Dina another appointment, Edd a booking, Fay some invoices. Gus mentions a visit on the 29th, and someone wants an earlier ear test. Hal and Ida were told to wait for staff. Nothing sent.";
            foreach (var (title, words, whole) in new[] { ("Inbox - respond.io - Google Chrome", "check all the unassigned", false), ("Inbox - respond.io - Google Chrome", "read me all the unassigned", true), ("Morning News - Google Chrome", "check all the headlines", true) })
            {
                var desk = new FakeDesk(new FakeWindow("Google Chrome", "chrome.exe", Enumerable.Range(0, 12).Select(n => new Target("link", "Row " + (char)('A' + n))).ToArray()) { Title = title });
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => $"say \"{list}\"\ndone"));
                await rig.Say(words);
                Expect(rig.Told[^1].Text == list == whole && (whole || rig.Told[^1].Text.EndsWith("The rest is on the screen.")), $"“{words}” in {title}: told {rig.Told[^1].Text}");
                Expect(rig.Shown.Any(s => s.Contains("Nothing sent.")), "the whole list was not shown");
            }
        });

        await on.Story("on the desktop itself “close this window” asks nobody to shut the PC down", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Windows Explorer", "explorer.exe", new Target("listitem", "Recycle Bin")) { Title = "Program Manager" });
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("close this window");
            Same(Array.Empty<string>(), desk.Did, "steps");
            Same(new[] { Tell.Failure }, rig.Told.Select(t => t.Kind), "told");
        });

        await on.Story("“show the desktop” is one key, and the volume goes down with sound near too", async () =>
        {
            foreach (var (words, near, did) in new[] { ("show the desktop", Nearby.Quiet, "key win+d"), ("lower the volume", Nearby.Sound, "key volumedown") })
            {
                var desk = Desk();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                Same(new[] { $"instant 0, near: {near.ToString().ToLowerInvariant()}, local: steps" }, new[] { await Row(rig, words, true, near) }, $"row of “{words}”");
                Same(new[] { did }, desk.Did, $"steps of “{words}”");
            }
        });

        await on.Story("the time and the date come from the clock, hands-free without the name too", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"From the AI.\"\ndone"));
            foreach (var (words, form) in new[] { ("what time is it", "HH:mm"), ("what's the time right now?", "HH:mm"), ("what's the date today", "dddd d MMMM yyyy") })
                foreach (var (named, open) in new[] { (false, false), (true, true), (false, true) })
                {
                    var before = DateTime.Now;
                    Same(new[] { "instant 0, near: quiet, local: now" }, new[] { await Row(rig, named ? "Onyx, " + words : words, open) }, $"row of “{words}”");
                    var told = rig.Told[^1];
                    Expect(told.Kind == Tell.Answer && new[] { before, DateTime.Now }.Any(t => told.Text == t.ToString(form, CultureInfo.InvariantCulture)), $"“{words}”: {told}");
                }
            Expect(rig.Brain.Turns.Count == 0, $"{rig.Brain.Turns.Count} turns");
        });

        await on.Story("what somebody in the room or a film may say as well is for the AI", async () =>
        {
            foreach (var (words, near, why) in new[]
            {
                ("what time is it", Nearby.Call, "near"), ("close the window", Nearby.Quiet, "unsure"), ("close this window", Nearby.Quiet, "unsure"), ("what's the date", Nearby.Call, "near"), ("back to WhatsApp", Nearby.Sound, "near"),
                ("close this window", Nearby.Sound, "near"), ("show the desktop", Nearby.Call, "near"), ("minimize this window", Nearby.Sound, "near"), ("what time is it in Tokyo", Nearby.Quiet, "none"),
            })
            {
                var desk = Desk();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                Same(new[] { $"claude 1, near: {near.ToString().ToLowerInvariant()}, local: {why}" }, new[] { await Row(rig, words, true, near) }, $"row of “{words}”");
                Same(Array.Empty<string>(), desk.Did, $"steps of “{words}”");
            }
        });

        await on.Story("“back to” an app that is there brings it up, and any other place is for the AI", async () =>
        {
            foreach (var (words, open) in new[] { ("go back to WhatsApp", true), ("back to WhatsApp now", true), ("back to the invoice", false), ("go back to what you were doing", false) })
            {
                var desk = Desk();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                Same(new[] { open ? "instant 0, near: quiet, local: steps" : "claude 1, near: quiet, local: none" }, new[] { await Row(rig, words, true) }, $"row of “{words}”");
                Same(open ? new[] { "open WhatsApp" } : Array.Empty<string>(), desk.Did, $"steps of “{words}”");
            }
        });

        await on.Story("a row says which kind of command it was, or what kept it from running without the AI", async () =>
        {
            var more = new Target("button", "More");
            foreach (var (words, row) in new[]
            {
                ("scroll down", "instant 0, near: quiet, local: steps"), ("click here", "instant 0, near: quiet, local: pointer"), ("click Send", "instant 0, near: quiet, local: click"),
                ("click More", "claude 1, near: quiet, local: no_label"), ("open Chess for me", "claude 1, near: quiet, local: no_app"), ("write a poem", "claude 1, near: quiet, local: none"),
            })
            {
                using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("button", "Send"), more, more)), new ScriptedBrain(_ => "done"));
                Same(new[] { row }, new[] { await Row(rig, words) }, $"row of “{words}”");
            }
        });

        await on.Story("no plan is made early for the time, and one is for a place that is no app", async () =>
        {
            foreach (var (words, turns) in new[] { ("Onyx, what time is it", 0), ("Onyx, back to WhatsApp", 0), ("Onyx, back to the invoice", 1), ("Onyx, what time is it in Tokyo", 1) })
            {
                using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "done"));
                await rig.Do(e => { e.Voice(false, true); e.Early(words); });
                // Longer than a scan, a look around and a plan take here.
                await Task.Delay(500);
                Expect(rig.Brain.Turns.Count == turns, $"“{words}”: {rig.Brain.Turns.Count} early turns, not {turns}");
            }
        });
    }
}
