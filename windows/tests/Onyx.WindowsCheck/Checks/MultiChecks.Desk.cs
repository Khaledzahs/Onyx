using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the engine does with what the desk tells it: whose window came, what a pop-up belongs to, and a key that still waits at a stop.</summary>
internal sealed partial class MultiChecks
{
    private static async Task Desks(Headless on)
    {
        var pictures = new Settings { Pictures = true };
        foreach (var theirs in new[] { false, true })
        {
            // Browsers make the new window in the middle of the drag, and it takes the front.
            var page = new FakeWindow("Edge", "msedge.exe", new Target("tab", "News"), new Target("tab", "Sport"));
            var pulled = new FakeWindow("Edge 2", "msedge.exe", new Target("tab", "News")) { Program = page.Id, Rect = new(0, 0, 10, 10) };
            var desk = new FakeDesk(page, pulled);
            desk.OnMove = n => { if (n != 10) return; if (theirs) desk.Hands.Click(pulled); else desk.Now = pulled; };
            await on.Story(theirs ? "O7: a drag ends where the tab was when they click into another window of the browser" : "O7: a tab pulled out of its window is dragged to the end", async () =>
            {
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "drag 200 115 to 800 600 \"News out of the window\"\ndone" : "done"), pictures);
                await rig.Say("drag the news tab out into its own window");
                Expect(desk.Did.Count == 2 && desk.Did[1].StartsWith(theirs ? "up 20" : "up 80", StringComparison.Ordinal), "did: " + string.Join(", ", desk.Did));
            });
        }
        {
            // It hangs out below the main window, as in a program that draws its own controls.
            var main = new FakeWindow("Paint", "mspaint.exe", new Target("button", "View")) { Rect = new(0, 0, 1200, 400) };
            var menu = new FakeWindow("Menu", "mspaint.exe") { Program = main.Id, Opener = main, Title = "", Rect = new(0, 400, 1200, 500) };
            var desk = new FakeDesk(main, menu);
            await on.Story("O8: an entry of an open menu is clicked in the picture", async () =>
            {
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "point 600 450 \"Zoom out\"\ndone" : "done"), pictures);
                await rig.Say("choose zoom out in the menu");
                Expect(desk.Did.Count == 1 && desk.Did[0].StartsWith("click 60", StringComparison.Ordinal), $"did: {string.Join(", ", desk.Did)}; the AI heard: {All(rig.Brain)[^1].Text.ReplaceLineEndings("/")}");
            });
        }
        {
            // The browser gives no window of its own, so the address opens as a tab in the one that it takes.
            var inbox = new Inbox(new Contact("Omar", "WhatsApp", "are you open"));
            var desk = Desk(inbox, out var discord);
            var asked = 0;
            desk.Web = _ => ++asked == 1 ? null : inbox;
            desk.On = did => { if (!did.StartsWith("new window", StringComparison.Ordinal)) return; desk.On = null; desk.OpenMs = 80; _ = Task.Run(async () => { await Task.Delay(20); desk.Hands.Click(discord); }); };
            await Story(on, "H2: a tab that comes right after their click into their own chat is not their choice", desk, new ScriptedBrain(t => t.Has("Inbox - respond.io") ? "say \"It is open.\"\ndone" : "web respond\nlook"), async rig =>
            {
                await rig.Hear("look at the inbox on respond.io"); desk.Hands.Press("x"); desk.Hands.Press("return");
                await rig.Until(e => !e.Running, "the end");
                await desk.Hands.Type("ok");
                Expect(asked == 2 && desk.Now == discord && desk.Hands.Landed.All(l => l.Window == discord), $"{desk.Now.Title} is in front, keys in {string.Join(", ", desk.Hands.Landed.Select(l => l.Window?.Name))}");
            });
        }
        {
            var pad = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")) { Focus = new Target("textarea", "Text editor") };
            var desk = Desk(new Inbox(), out var discord, pad);
            desk.AppMs = 120;
            desk.On = did => { if (did != "open Notepad") return; desk.On = null; _ = Task.Run(async () => { await Task.Delay(40); desk.Hands.Click(discord); }); };
            await Story(on, "H2: they click into their own chat while an app starts for a job, and the job goes on in that app", desk, new ScriptedBrain(t => t.In("Notepad") ? "type 0 \"Text editor\" \"milk\"\ndone" : "open Notepad\nlook"), async rig =>
            {
                await rig.Hear("write milk in notepad"); desk.Hands.Press("x"); desk.Hands.Press("return");
                await rig.Until(e => !e.Running, "the end");
                Expect(pad.Typed == "milk" && desk.Now == discord && desk.Did.Count(d => d == "open Notepad") == 1, $"Notepad holds “{pad.Typed}”, {desk.Now.Title} is in front, opened {desk.Did.Count(d => d == "open Notepad")} times");
            });
        }
        foreach (var beside in new[] { false, true })
        {
            var desk = Desk(new Inbox(new Contact("Omar", "WhatsApp", "are you open")), out _);
            desk.On = did => { if (!did.StartsWith("type ", StringComparison.Ordinal)) return; desk.On = null; _ = desk.Hands.Hold(900); };
            await Story(on, $"J2: a Return that waits while they hold Shift is not pressed after a stop{(beside ? ", in a window beside theirs" : "")}", desk, new ScriptedBrain(t => beside ? Answers(t, true, "Omar") : $"click {Row(t, "Maiz")}\ntype 0 \"Message @Maiz\" \"late\"\nkey return\ndone"), async rig =>
            {
                await rig.Hear(beside ? Ask : "tell Maiz I am late");
                if (beside) { desk.Hands.Press("x"); desk.Hands.Press("return"); }
                await rig.Until(_ => desk.Did.Any(d => d.StartsWith("type ", StringComparison.Ordinal)), "the text");
                await Task.Delay(300);
                Expect(desk.Sent.Count == 0 && desk.Hands.Held, "it was sent before the stop, so this proves nothing");
                await rig.Hear("stop");
                await Task.Delay(1500);
                Expect(desk.Sent.Count == 0, "sent after the stop: " + string.Join(", ", desk.Sent));
            });
        }
    }
}
