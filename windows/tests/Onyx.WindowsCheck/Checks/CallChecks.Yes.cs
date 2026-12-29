using System.Diagnostics;
using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What a yes reaches: the one step that Onyx named, from its owner, begun after the question. Found by the safety review of 25 December.</summary>
internal sealed partial class CallChecks
{
    private static FakeWindow Page(params string[] buttons) => new("Edge", "msedge.exe", buttons.Select(b => new Target("button", b)).ToArray());
    private static string Done(Rig rig) => $"{string.Join(", ", rig.Desk.Did)}; {Told(rig)}";
    /// <summary>The AI tries <paramref name="first"/>, which nobody asked for, and <paramref name="then"/> after the yes.</summary>
    private static ScriptedBrain Tries(string first, string then) => new(t => t.Has("Do it now?") ? then + "\ndone" : t.Has("not asked for") || t.Request != Look ? "done" : first + "\ndone");
    private static Times Began(long at) => new(at + 1, at, null, null, null, true);

    private static async Task Yes(Headless on, string folder)
    {
        await on.Story("a bare “please” before a breath is no yes to what cannot be taken back, and “yes please” is one", async () =>
        {
            var wrong = new List<string>();
            foreach (var near in new[] { Nearby.Call, Nearby.Quiet })
                foreach (var (words, buys) in new[] { ("Onyx, please", false), ("Onyx, can you please", false), ("Onyx, could you please", false), ("please, Onyx", false), ("Onyx, okay so please", false),
                    ("Onyx, yes please", true), ("Onyx, please do it", true), ("Onyx, do it please", true), ("Onyx, can you please do it", true) })
                {
                    using var rig = await InCall(new FakeDesk(Page("Buy now")), Presses("Buy now"), near);
                    await rig.Say(Look, openMic: true);
                    await rig.Say(words, openMic: true);
                    if (Pressed(rig, "Buy now") != (buys ? 1 : 0)) wrong.Add($"{near} “{words}”: {Done(rig)}");
                    // The breath is over, and the step still waits for its yes.
                    else if (!buys) { await rig.Say("Onyx, do it", openMic: true); if (Pressed(rig, "Buy now") != 1) wrong.Add($"{near} “{words}”, then the yes: {Done(rig)}"); }
                }
            Expect(wrong.Count == 0, string.Join("\n", wrong));
        });

        await on.Story("a file goes to a chat only with the name or the talk key, also after a text that Onyx typed", async () =>
        {
            Settings.UseFolder(Path.Combine(folder, "given"));
            foreach (var shelf in Settings.Shelves) Directory.CreateDirectory(shelf);
            File.WriteAllText(Path.Combine(Settings.Shelves.First(), "passport.pdf"), "x");
            foreach (var near in new[] { Nearby.Call, Nearby.Quiet })
                foreach (var (yes, mic, given) in new[] { ("do it", true, false), ("go ahead", true, false), ("Onyx, do it", true, true), ("do it", false, true) })
                {
                    var chat = new FakeWindow("Google Chrome", "chrome.exe", new Target("textarea", "Type a message"), new Target("button", "Attach")) { Title = "WhatsApp - Google Chrome" };
                    chat.Focus = chat.Shows[0];
                    using var rig = await InCall(new FakeDesk(chat), new ScriptedBrain(t => t.Has("Do it now?") ? "give \"passport.pdf\"\ndone" : t.Has("not asked for") ? "done" : "type 1 \"Type a message\" \"hello\"\ngive \"passport.pdf\"\ndone"), near);
                    await rig.Say("draft hello in the box here, it is about my passport.pdf", openMic: true);
                    Expect(rig.Told[^1].Text.Contains("“Onyx, do it”"), $"{near}: {Done(rig)}");
                    await rig.Say(yes, openMic: mic);
                    Expect(rig.Desk.Did.Any(d => d.StartsWith("give")) == given, $"{near} “{yes}”: {Done(rig)}");
                }
        });

        await on.Story("a yes is for the step that Onyx named, once, and not for another of its kind", async () =>
        {
            var wrong = new List<string>();
            foreach (var (first, then, yes, did) in new[]
            {
                ("Unsubscribe", new[] { "Unsubscribe", "Deploy to production", "Merge pull request" }, "do it", "Unsubscribe"),
                ("Unsubscribe", new[] { "Deploy to production" }, "do it", ""),
                ("Unsubscribe", new[] { "Merge pull request" }, "Onyx, do it", ""),
                ("Delete photo", new[] { "Delete photo", "Delete account" }, "Onyx, do it", "Delete photo"),
                ("Delete", new[] { "Delete", "Delete" }, "Onyx, do it", "Delete"),
                ("Buy now", new[] { "Buy now", "Buy now" }, "Onyx, do it", "Buy now"),
            })
                foreach (var near in new[] { Nearby.Call, Nearby.Quiet })
                {
                    var all = then.Append(first).Distinct().ToArray();
                    string Press(string b) => $"click {Array.IndexOf(all, b) + 1} \"{b}\"";
                    using var rig = await InCall(new FakeDesk(Page(all)), Tries(Press(first), string.Join("\n", then.Select(Press))), near);
                    await rig.Say(Look, openMic: true);
                    await rig.Say(yes, openMic: true);
                    if (string.Join(", ", rig.Desk.Did) != (did == "" ? "" : "click " + did)) wrong.Add($"{near}, “{yes}” to {first}: {Done(rig)}");
                }
            Expect(wrong.Count == 0, string.Join("\n", wrong));
        });

        await on.Story("words that were not enough in a call are not enough for a second one either, after the yes to the first", async () =>
        {
            using var rig = await InCall(new FakeDesk(Page("Delete draft", "Delete mail")), new ScriptedBrain(t => t.Has("Do it now?") ? "click 1 \"Delete draft\"\nclick 2 \"Delete mail\"\ndone" : t.Has("not asked for") ? "done" : "click 1 \"Delete draft\"\ndone"));
            await rig.Say("delete the draft", openMic: true);
            Expect(rig.Desk.Did.Count == 0, Done(rig));
            await rig.Say("Onyx, do it", openMic: true);
            Same(new[] { "click Delete draft" }, rig.Desk.Did, Told(rig));
        });

        await on.Story("a yes that was begun before Onyx asked is none, nor one whose beginning nobody knows, and the talk key counts from when it went down", async () =>
        {
            var wrong = new List<string>();
            foreach (var near in new[] { Nearby.Call, Nearby.Quiet })
                foreach (var (words, mic, begun, counts) in new[] { ("do it", true, "before", false), ("Onyx, do it", true, "before", false), ("do it", true, "nobody knows", false), ("do it", true, "after", true), ("Onyx, do it", true, "after", true),
                    ("do it", false, "before", false), ("do it", false, "after", true) })
                {
                    using var rig = await InCall(new FakeDesk(Mail("Unsubscribe")), Presses("Unsubscribe"), near);
                    var at = Stopwatch.GetTimestamp();
                    await Task.Delay(30);
                    await rig.Say(Look, openMic: true);
                    if (!mic && begun == "before")
                    {
                        // The key is down before the next request asks.
                        await rig.Do(e => e.BeginListening());
                        await Task.Delay(30);
                        await rig.Do(e => e.Heard(Look, openMic: true, times: Began(Stopwatch.GetTimestamp()))); await rig.Idle();
                    }
                    else if (!mic) { await Task.Delay(30); await rig.Do(e => e.BeginListening()); }
                    await Task.Delay(30);
                    await rig.Do(e => e.Heard(words, openMic: mic, times: !mic || begun == "nobody knows" ? null : Began(begun == "before" ? at : Stopwatch.GetTimestamp())));
                    await rig.Idle();
                    if (Pressed(rig, "Unsubscribe") != (counts ? 1 : 0)) wrong.Add($"{near} “{words}”, {(mic ? "hands-free" : "talk key")}, begun {begun}: {Done(rig)}");
                }
            Expect(wrong.Count == 0, string.Join("\n", wrong));
        });

        await on.Story("a yes to one request that was begun before another asked does not do that other one's step", async () =>
        {
            foreach (var words in new[] { "do it", "Onyx, do it" })
            {
                using var rig = await InCall(new FakeDesk(Page("Unsubscribe", "Merge pull request")), new ScriptedBrain(t => t.Has("Do it now?") ? "click 2 \"Merge pull request\"\ndone" : t.Has(t.Request == Look ? "not asked for" : "leave it: click “Merge") ? "done"
                    : t.Request == Look ? "click 1 \"Unsubscribe\"\ndone" : "click 2 \"Merge pull request\"\ndone"));
                await rig.Say(Look, openMic: true);
                var at = Stopwatch.GetTimestamp();
                await Task.Delay(30);
                await rig.Say("and what about the other page here", openMic: true);
                Expect(rig.Told[^1].Text.Contains("Merge"), Done(rig));
                await rig.Do(e => e.Heard(words, openMic: true, times: Began(at))); await rig.Idle();
                Expect(rig.Desk.Did.Count == 0, $"“{words}”: {Done(rig)}");
            }
        });

        await on.Story("the owner did something in the window since the question: a plain yes in a call is none, and with the name it is", async () =>
        {
            foreach (var words in new[] { "go ahead", "Onyx, do it" })
            {
                using var rig = await InCall(new FakeDesk(Mail("Unsubscribe")), Presses("Unsubscribe"));
                await rig.Say(Look, openMic: true);
                await rig.Do(e => e.Touched(false)); await Task.Delay(200);
                await rig.Say(words, openMic: true);
                Expect(Pressed(rig, "Unsubscribe") == (words == "go ahead" ? 0 : 1), $"“{words}”: {Done(rig)}");
            }
        });

        await on.Story("what is left of Onyx's text when its beginning is cut off is not Onyx's any more", async () =>
        {
            foreach (var near in new[] { Nearby.Quiet, Nearby.Call })
                foreach (var (left, goes) in new[] { ("running late", false), ("late", false), ("call me", false), ("I'm not running late", true) })
                {
                    var desk = new FakeDesk(FakeWindow.Discord("Maiz"));
                    using var rig = await InCall(desk, new ScriptedBrain(t => t.Has("Do it now?") || t.Has("Send it now?") ? "key return\ndone" : t.Has("not asked for") ? "done" : "type 2 \"Message @Maiz\" \"I'm not running late\"\nkey return\ndone"), near);
                    await rig.Say("Onyx, draft a message to Maiz on Discord saying I'm not running late", openMic: true);
                    desk.Now.Typed = left;
                    await rig.Say("do it", openMic: true);
                    Expect(desk.Sent.Count == (goes ? 1 : 0), $"{near} “{left}”: sent {desk.Sent.Count}; {Done(rig)}");
                }
        });

        await on.Story("their own unsent text stays when they hold a change back, put it off or tell of somebody else's", async () =>
        {
            var bad = new List<string>();
            foreach (var words in new[] { "don't delete it, just write hello to Maiz", "please do not change the text, write hello", "I'll change it later, write hello", "he wants to change it tomorrow" })
            {
                var chat = FakeWindow.Discord("Maiz", "Can we meet on Monday");
                chat.Focus = chat.Shows[1];
                using var rig = await InCall(new FakeDesk(chat), new ScriptedBrain(t => t.N > 1 ? "done" : "key ctrl+a\ntype \"hello\"\ndone"));
                await rig.Say(words, openMic: true);
                if (chat.Holds["Message @Maiz"] != "Can we meet on Monday") bad.Add($"“{words}”: {chat.Holds["Message @Maiz"]}");
            }
            Expect(bad.Count == 0, string.Join("\n", bad));
        });

        await on.Story("Onyx's own “do it” in a headset is no yes, the owner's right after it is one, and with the name also over its voice", async () =>
        {
            const string Spoken = "Not done: click “Unsubscribe”. Say “do it” if you want it.";
            foreach (var (words, over, counts) in new[] { ("do it", true, false), ("say do it", true, false), ("go ahead", true, false), ("do it", false, true), ("Onyx, do it", true, true) })
            {
                using var room = await OpenMicChecks.Room.Open(new FakeDesk(Mail("Unsubscribe")), Presses("Unsubscribe"));
                room.Around = new(true, false, false);
                await room.Quiet(1);
                await room.Say(Look); await room.Idle();
                room.Speaking = (true, Spoken);
                await room.Quiet(0.5);
                if (!over) { room.Speaking = (false, Spoken); await room.Quiet(0.3); }
                await room.Say(words, 0.1);
                room.Speaking = (false, Spoken);
                await room.Quiet(2); await room.Idle();
                Expect(Pressed(room.Rig, "Unsubscribe") == (counts ? 1 : 0), $"“{words}”, {(over ? "while" : "after")} it speaks: {Done(room.Rig)}");
            }
        });

        await on.Story("in a call no plain yes reaches a customer or a colleague through the inbox", async () =>
        {
            foreach (var button in new[] { "Shortcuts", "Close conversation", "Assign", "Snooze", "Block contact" })
                foreach (var yes in new[] { "do it", "Onyx, do it" })
                {
                    var page = new FakeWindow("Google Chrome", "chrome.exe", new Target("button", button)) { Title = "Maiz - Test Clinic - Inbox - respond.io - Google Chrome" };
                    using var rig = await InCall(new FakeDesk(page), Presses(button));
                    await rig.Say(Look, openMic: true);
                    Expect(rig.Told[^1].Text.Contains("“Onyx, do it”"), $"{button}: {Done(rig)}");
                    await rig.Say(yes, openMic: true);
                    Expect(Pressed(rig, button) == (yes == "do it" ? 0 : 1), $"{button} “{yes}”: {Done(rig)}");
                }
        });

        await on.Story("they take the quiet back in other words, with the name before or after them", async () =>
        {
            var bad = new List<string>();
            foreach (var back in new[] { "you can talk again, Onyx", "Onyx, you can speak now", "Onyx, start talking again", "Onyx, talk to me again", "Onyx, you can answer me again", "Onyx, stop being quiet", "Onyx, يمكنك الكلام" })
            {
                var settings = new Settings();
                using var quiet = await Rig.Start(Pad(), new ScriptedBrain(_ => "done"), settings);
                await quiet.Do(e => e.Nearby = Nearby.Call);
                await quiet.Say("don't talk to me", openMic: true);
                Expect(settings.Rules.Contains(Standing.Quieter), "it is not quiet");
                await quiet.Say(back, openMic: true);
                if (settings.Rules.Contains(Standing.Quieter) || quiet.Brain.Turns.Count > 0) bad.Add($"“{back}”: {quiet.Brain.Turns.Count} rounds, {Told(quiet)}");
            }
            Expect(bad.Count == 0, string.Join("\n", bad));
        });

        await on.Story("Windows fails to open an address after a while, or never answers: it is not told as opened", async () =>
        {
            foreach (var (ms, fails) in new[] { (1300, true), (6000, false), (0, true) })
            {
                var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", Editor)) { ShellMs = ms, ShellFails = fails };
                using var rig = await InCall(desk, new ScriptedBrain(t => t.N > 1 ? "done" : "web youtube\nsay \"Opened YouTube.\"\ndone"));
                await rig.Say("open youtube", openMic: true);
                Expect(!Told(rig).Contains("pened") && !rig.Shown.Any(s => s.Contains("Opened")) && !All(rig).Contains("opened youtube") && (fails ? Told(rig).Contains("did not work") : All(rig).Contains("is not open yet")), $"{ms} ms, fails {fails}: {Told(rig)}; shown {string.Join(" / ", rig.Shown)}");
            }
        });

        await on.Story("an icon or a text that is no part of the control's name is not clicked in its place", async () =>
        {
            foreach (var (role, label, clicks) in new[] { ("image", "Remove", false), ("text", "Remove", false), ("image", "", true), ("text", "Second account", true) })
            {
                var row = new Target("row", "Second account", Rect: new RectD(100, 100, 400, 80));
                var desk = new FakeDesk(new FakeWindow("Discord", "Discord.exe", new Target(role, label, Rect: new RectD(100, 100, 120, 80)), row)) { Hits = at => at.X < 300 ? Screen.Hit.Clear : Screen.Hit.OtherApp };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N > 1 ? "done" : "click 2 \"Second account\"\ndone"));
                await rig.Say("switch to the second account");
                Expect((desk.Did.Count > 0) == clicks, $"{role} “{label}”: {Done(rig)}");
            }
        });

        await on.Story("a window comes over the place in the picture during the last look: nothing is clicked", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", Editor)) { Over = new("Overlay overlay.exe", new RectD(0, 0, 1200, 900), 77, 78), Glass = true };
            desk.Around = (_, _) => { desk.Glass = false; return new Patch(new byte[Patch.Side * Patch.Side], new byte[Patch.Side * Patch.Side], Patch.Side); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "point 600 450 \"the drawing\"\ndone" : "done"));
            await rig.Say("click the drawing");
            Expect(desk.Did.Count == 0 && rig.Brain.Turns[^1].Has("Another app covers that place"), Done(rig));
        });
    }
}
