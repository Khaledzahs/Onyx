using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Several jobs, or one beside the owner's hands, while no app is in front.</summary>
internal sealed partial class MultiChecks
{
    /// <summary>The first window is open, and of the others only the app is installed.</summary>
    private static FakeDesk Alone(FakeWindow open, params FakeWindow[] apps)
    {
        var desk = new FakeDesk(apps.Prepend(open).ToArray()) { Web = Pages.Open };
        foreach (var app in apps) desk.Close(app);
        return desk;
    }
    private static FakeWindow ChatGpt() => new("ChatGPT", "ChatGPT.exe", new Target("textarea", "Ask anything"));
    private static FakeWindow Notes() => new("Notepad", "notepad.exe", new Target("textarea", "Text editor"));
    private static void Fine(Rig rig)
    {
        Expect(rig.Told.All(t => t.Kind != Tell.Failure), "told " + string.Join(" | ", rig.Told));
        // The address of a page goes to the browser, and the keys for the sound to no window.
        Same(Array.Empty<string>(), rig.Desk.Acts.Where(a => a.Window == rig.Desk.Nothing && !a.What.StartsWith("new window ", StringComparison.Ordinal) && !a.What.StartsWith("shell ", StringComparison.Ordinal) && a.What != "key volumemute").Select(a => a.What), "what went to the desktop");
    }

    private static async Task Empty(Headless on)
    {
        foreach (var (look, tray) in new[] { (false, false), (true, false), (true, true) })
        {
            var only = ChatGpt();
            var desk = Alone(only, new WhatsApp("Maiz"));
            if (tray) desk.Tray.Add(only.Id);
            await Story(on, $"beside the owner's hands one request closes the only app and opens another one{(look ? ", with a look between" : "")}{(tray ? ", and the first one goes to the tray" : "")}", desk, new ScriptedBrain(t =>
                t.In("WhatsApp") ? "done" : t.Has("pressed alt+f4") ? "open WhatsApp\nlook" : look ? "key alt+f4\nlook" : "key alt+f4\nopen WhatsApp\nlook"), async rig =>
            {
                await rig.Hear("close ChatGPT and open WhatsApp");
                desk.Hands.Wheel();
                await rig.Idle();
                // They asked to see it, so it may come up once more at the end.
                Same(new[] { "key alt+f4", "open WhatsApp" }, desk.Did.Where(d => d != "raise WhatsApp"), "steps");
                Fine(rig);
                // They had no window to go back to.
                Expect(desk.Now is WhatsApp, desk.Now.Name + " is in front at the end");
            });
        }
        foreach (var (name, leave) in new (string, Action<FakeDesk, FakeWindow>)[]
        {
            ("put away", (d, w) => { d.Small.Add(w.Id); d.Now = d.Nothing; }), ("put away behind Onyx's own window", (d, w) => { d.Own = true; d.Small.Add(w.Id); d.Now = d.Nothing; }),
            ("in the tray", (d, w) => { d.Hidden.Add(w.Id); d.Now = d.Nothing; }), ("closed", (d, w) => d.Close(w)),
        })
        {
            var only = ChatGpt();
            var desk = Alone(only, new WhatsApp("Maiz"), Notes());
            await Story(on, $"the owner's only window is {name}: a job beside their hands leaves it there, and so does the next one", desk, new ScriptedBrain(t =>
                t.Request.Contains("notes") ? t.In("Notepad") ? "type 1 \"Text editor\" \"socks\"\ndone" : "open Notepad\nlook"
                : t.In("WhatsApp") ? "done" : "open WhatsApp\nlook"), async rig =>
            {
                await rig.Do(_ => desk.Now = only);
                await rig.Do(_ => leave(desk, only));
                foreach (var words in new[] { "find my chat with Maiz", "write socks in my notes" })
                {
                    await rig.Hear(words);
                    desk.Hands.Wheel();
                    await rig.Idle();
                    Expect(!desk.Did.Any(d => d == "raise ChatGPT") && desk.Now != only, $"“{words}” brought it back; did {string.Join(", ", desk.Did)}");
                    Expect(All(rig.Brain)[0].Text.StartsWith("App: none, ", StringComparison.Ordinal) && !All(rig.Brain)[0].Has("ChatGPT"), All(rig.Brain)[0].Text);
                }
                Expect(desk.Did.Contains("open WhatsApp") && desk.Did.Contains("type socks"), "steps: " + string.Join(", ", desk.Did));
                Fine(rig);
            });
        }
        {
            var discord = new Discord("Sara", "Maiz");
            var chat = ChatGpt();
            var desk = new FakeDesk(chat, discord, Notes());
            await Story(on, "a job that closed its own window beside the owner's goes on with the rest, and theirs stays as it is", desk, new ScriptedBrain(t =>
                t.In("Notepad") ? "type 1 \"Text editor\" \"closed\"\ndone" : t.Has("pressed alt+f4") ? "open Notepad\nlook" : "key alt+f4\nlook"), async rig =>
            {
                await rig.Hear("close ChatGPT and write closed in my notes");
                desk.Hands.Click(discord);
                await rig.Idle();
                Expect(!desk.All.Contains(chat), "ChatGPT is still open; the AI saw " + string.Join(", ", All(rig.Brain).Select(t => t.Text.Split('\n')[0])));
                Expect(desk.Did.Count(d => d == "key alt+f4") == 1 && desk.Did.Contains("type closed"), "steps: " + string.Join(", ", desk.Did));
                Expect(desk.Now == discord && desk.All.Contains(discord), desk.Now.Name + " is in front at the end");
                Fine(rig);
            });
        }
        // Words for the window they spoke in, and a click into another one between any two looks of Onyx. Up to the third look the words are no request yet.
        await on.Story("a click right after the words does not take the request along to the window they went to", async () =>
        {
            for (var nth = 4; nth <= 28; nth++)
            {
                var (discord, chat, looks) = (new Discord("Sara", "Maiz"), ChatGpt(), 0);
                var desk = new FakeDesk(chat, discord, Notes());
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("pressed alt+f4") ? "done" : "key alt+f4\nlook"));
                desk.Looking = () => { if (Interlocked.Increment(ref looks) == nth) Task.Run(() => desk.Hands.Click(discord)).Wait(2000); };
                await rig.Say("close this");
                Expect(looks >= nth && !desk.All.Contains(chat) && desk.All.Contains(discord), $"clicked before look {nth} of {looks}: open are {string.Join(", ", desk.All.Select(w => w.Name))}; the AI saw {string.Join(", ", All(rig.Brain).Select(t => t.Text.Split('\n')[0]))}");
            }
        });
        {
            var only = ChatGpt();
            var desk = Alone(only);
            await Story(on, "with nothing open two jobs run beside each other, each in a window of its own", desk, new ScriptedBrain(t =>
                t.Request.Contains("sheet") && t.Request.Contains("youtube") ? "apart \"play a youtube music\"\n" + Sheet(t) : Scene(t)), async rig =>
            {
                desk.Close(only);
                await rig.Say("make me a sheet and play a youtube music");
                Expect(Sheets(desk).Typed.Length > 0 && desk.Did.Any(d => d == "click music mix, 2 hours"), "steps: " + string.Join(", ", desk.Did));
                Fine(rig);
            });
        }
        foreach (var (words, did) in new[] { ("open WhatsApp", "open WhatsApp"), ("mute", "key volumemute") })
        {
            var only = ChatGpt();
            var desk = Alone(only, new WhatsApp("Maiz"));
            var held = new TaskCompletionSource<string>();
            await Story(on, $"with nothing open “{words}” works at once, also while the AI thinks about another request", desk, new ScriptedBrain(async t => t.Request.Contains("poem") ? await held.Task : "done"), async rig =>
            {
                desk.Close(only);
                await rig.Hear("think of a poem about the sea");
                await rig.Until(_ => All(rig.Brain).Count == 1, "the first turn");
                await rig.Hear(words);
                try { await rig.Until(_ => desk.Did.Count > 0, "“" + words + "”", seconds: 5); }
                finally { held.TrySetResult("say \"The sea is wide.\"\ndone"); }
                await rig.Idle();
                Same(new[] { did }, desk.Did, "steps");
                Fine(rig);
            });
        }
        {
            var only = ChatGpt();
            var desk = Alone(only, new WhatsApp("Maiz"));
            await Story(on, "the owner closes the last window while a job writes in it: it says so, and no letter lands on the desktop", desk, new ScriptedBrain(t =>
                t.In("ChatGPT") ? "type 1 \"Ask anything\" \"" + new string('a', 240) + "\"\ndone" : "say \"The window is closed.\"\ndone"), async rig =>
            {
                desk.TypeMs = 20;
                await rig.Hear("write a very long text there");
                desk.Hands.Wheel();
                await rig.Until(_ => only.Typed.Length > 16, "the first letters");
                desk.Close(only);
                await rig.Idle();
                Expect(rig.Told.Count > 0, "nothing was told");
                Same(Array.Empty<string>(), desk.Acts.Where(a => a.Window == desk.Nothing).Select(a => a.What), "what went to the desktop");
                await rig.Say("open WhatsApp");
                Expect(desk.Now is WhatsApp, "WhatsApp did not open after that; told " + string.Join(" | ", rig.Told));
            });
        }
    }
}
