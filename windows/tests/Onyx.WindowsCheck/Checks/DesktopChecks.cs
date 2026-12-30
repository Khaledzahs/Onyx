using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using IDataObject = System.Windows.IDataObject;

namespace Onyx.WindowsCheck;

/// <summary>Windows by voice, clicks in a picture, scrolling to the end and what the control list says. The only window that moves is one of its own, on a desktop that never shows.</summary>
internal sealed class DesktopChecks : ICheck
{
    public string Name => "desktop";

    private static FakeWindow Notepad() => new("Notepad", "notepad.exe", new Target("textarea", "Text editor")) { Title = "notes.txt - Notepad" };
    private static FakeWindow Edge() => new("Edge", "msedge.exe", new Target("link", "News")) { Title = "News - Edge" };
    private static FakeWindow Terminal() => new("Terminal", "WindowsTerminal.exe", new Target("textarea", "Terminal")) { Title = "build" };
    private static ScriptedBrain NoAi() => new(string (t) => throw new InvalidOperationException("the AI was asked: " + t.Request));

    public async Task Run(Headless on, string folder)
    {
        await on.Story("windows, then window 2", async () =>
        {
            var (notes, edge) = (Notepad(), Edge());
            var desk = new FakeDesk(notes, edge) { Small = { edge.Id } };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.In("Edge") ? "say \"Edge is here.\"\ndone" : t.Has("Open windows") ? "window 2\nlook" : "windows"));
            await rig.Say("let me see the news");
            Same(new[] { "raise News - Edge" }, desk.Did, "steps");
            var list = rig.Brain.Turns[1];
            Expect(list.Has("\n1 \"Notepad\" title \"notes.txt - Notepad\" left 100 top 100 width 800 height 600\n2 \"Edge\" title \"News - Edge\" minimized"), "the list: " + list.Text);
            Expect(rig.Brain.Turns[2].Has("brought the 'Edge' window to the front") || rig.Brain.Turns[2].Has("brought the \"Edge\" window to the front"), "the step is not in the next turn: " + rig.Brain.Turns[2].Text);
            Expect(!rig.Asked, "a question was open");
        });

        await on.Story("words about places bring the list without a turn for it", async () =>
        {
            var desk = new FakeDesk(Notepad(), Edge());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.In("Edge") ? "done" : "window 2\nlook"));
            await rig.Say("go to the window on the left");
            Expect(rig.Brain.Turns[0].Has("Open windows, front to back"), "no list in the first turn: " + rig.Brain.Turns[0].Text);
            Same(new[] { "raise News - Edge" }, desk.Did, "steps");
        });

        await on.Story("an open app that the words name is on the list of the first turn, so going there is one turn", async () =>
        {
            var desk = new FakeDesk(Notepad(), Edge());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("Open windows") ? $"window {System.Text.RegularExpressions.Regex.Match(t.Text, @"(?m)^(\d+) .Edge.").Groups[1].Value}\ndone" : t.Has("not on the list") ? "windows" : "window 2\ndone"));
            await rig.Say("could you tidy up my Edge for a moment");
            Expect(rig.Brain.Turns is [var turn] && turn.Has("\n2 \"Edge\" title \"News - Edge\""), "turns: " + string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text)));
            Same(new[] { "raise News - Edge" }, desk.Did, "steps");
            Expect(LogRows.All()[^1].Number("windows_ms") >= 0, "windows_ms");
        });

        await on.Story("words that name no open app, or only the one in front, get no list", async () =>
        {
            foreach (var words in new[] { "tidy up my notes a little", "write a poem in my Notepad" })
            {
                using var rig = await Rig.Start(new FakeDesk(Notepad(), Edge()), new ScriptedBrain(_ => "done"));
                await rig.Say(words);
                Expect(rig.Brain.Turns is [var turn] && !turn.Has("Open windows"), $"“{words}”: " + string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text)));
            }
        });

        await on.Story("a terminal nobody named stays in the back", async () =>
        {
            var desk = new FakeDesk(Notepad(), Terminal());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("not asked for") ? "done" : "window 2\ndone"));
            await rig.Say("which windows are open");
            Same(Array.Empty<string>(), desk.Did, "steps");
            Expect(!rig.Asked, "a question was open");
        });

        await on.Story("a number that is not on the list, or whose window closed, goes back to the AI", async () =>
        {
            var desk = new FakeDesk(Notepad(), Edge());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.Has("That window is closed")) return "done";
                if (t.Has("not on the list")) { desk.Apps.Remove("Edge"); return "window 2\ndone"; }
                return "window 9\ndone";
            }));
            await rig.Say("go to the window on the left");
            Expect(rig.Brain.Turns.Count == 3 && desk.Did.Count == 0, $"{rig.Brain.Turns.Count} turns, did {string.Join(", ", desk.Did)}");
        });

        await on.Story("back goes to the window where that request ended", async () =>
        {
            var desk = new FakeDesk(Notepad(), Edge());
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
                t.Request != "go back to that" ? "click 1 \"News\"\ndone"
                : t.Has("is closed") || t.In("Edge") ? "done"
                : $"back {System.Text.RegularExpressions.Regex.Match(t.Text, @"#(\d+)[^\n]*click the news").Groups[1].Value}\nlook"));
            await rig.Say("open Edge");
            await rig.Say("click the news");
            await rig.Say("open Notepad");
            await rig.Say("go back to that");
            Expect(desk.Did[^1] == "raise News - Edge", "steps: " + string.Join(", ", desk.Did) + "\n" + rig.Brain.Turns[^1].Text);
            // Gone for good: the AI hears it, and nothing else comes to the front.
            await rig.Say("open Notepad");
            desk.Apps.Remove("Edge");
            var before = desk.Did.Count;
            await rig.Say("go back to that");
            Same(Array.Empty<string>(), desk.Did.Skip(before), "steps after it closed");
            Expect(rig.Brain.Turns[^1].Has("is closed"), "the AI was not told: " + rig.Brain.Turns[^1].Text);
            Expect(!rig.Asked, "a question was open");
        });

        await on.Story("a window that went to the tray is closed, for back and for window 2", async () =>
        {
            var (notes, edge) = (Notepad(), Edge());
            var desk = new FakeDesk(notes, edge);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t =>
            {
                if (t.Has("is closed")) return "done";
                if (t.Request == "click the news") return "click 1 \"News\"\ndone";
                if (t.Request == "go back to that") return $"back {System.Text.RegularExpressions.Regex.Match(t.Text, @"#(\d+)[^\n]*click the news").Groups[1].Value}\nlook";
                desk.Hidden.Add(edge.Id);
                return "window 2\nlook";
            }));
            await rig.Say("open Edge");
            await rig.Say("click the news");
            await rig.Say("open Notepad");
            desk.Hidden.Add(edge.Id);
            var before = desk.Did.Count;
            await rig.Say("go back to that");
            Same(Array.Empty<string>(), desk.Did.Skip(before), "steps for back");
            Expect(rig.Brain.Turns[^1].Has("is closed. Open Edge and find it again"), "the AI was not told: " + rig.Brain.Turns[^1].Text);
            // Hidden after the list was made.
            desk.Hidden.Clear();
            await rig.Say("go to the window on the left");
            Same(Array.Empty<string>(), desk.Did.Skip(before), "steps for window 2");
            Expect(rig.Brain.Turns[^1].Has("That window is closed"), "the AI was not told: " + rig.Brain.Turns[^1].Text);
        });

        await on.Story("each spoken place moves the window at once, without the AI", async () =>
        {
            foreach (var (said, did) in new[]
            {
                ("put this on the left half", "move Notepad to 0,0,960,1032"), ("snap right", "move Notepad to 960,0,960,1032"),
                ("move this to the top half", "move Notepad to 0,0,1920,516"), ("حطها في النصف السفلي", "move Notepad to 0,516,1920,516"),
                ("maximize this", "move Notepad to 0,0,1920,1032 full"), ("center the window", "move Notepad to 560,216,800,600"),
                ("move it to the other screen", "move Notepad to 1987,97,533,581"), ("minimize this", "minimize Notepad"),
            })
            {
                var desk = new FakeDesk(Notepad(), Edge()) { Screens = { new(new(1920, 0, 1280, 1024), new(1920, 0, 1280, 1000)) } };
                using var rig = await Rig.Start(desk, NoAi());
                await rig.Say(said);
                Same(new[] { did }, desk.Did, said);
                Expect(!rig.Told.Any(t => t.Kind == Tell.Failure) && !rig.Asked, said + ": " + string.Join(" | ", rig.Told));
                if (said == "minimize this") Expect(desk.Now.Name == "Edge", "the next window is not in front");
            }
        });

        await on.Story("a window that cannot go there says so", async () =>
        {
            var notes = Notepad();
            var desk = new FakeDesk(notes, Edge());
            using var rig = await Rig.Start(desk, NoAi());
            await rig.Say("move it to the other screen");
            Expect(desk.Did.Count == 0 && rig.Told[^1] == (Tell.Failure, "There is only one screen."), "told: " + rig.Told[^1]);
            desk.Stuck.Add(notes.Id);
            await rig.Say("snap left");
            Expect(rig.Told[^1] == (Tell.Failure, "That window does not let itself be moved."), "told: " + rig.Told[^1]);
            await rig.Say("minimize this");
            Expect(rig.Told[^1] == (Tell.Failure, "That window does not let itself be minimized."), "told: " + rig.Told[^1]);
        });

        await on.Story("a window that filled a screen gets its old size back", () => OutOfSight(() =>
        {
            using var desk = new RealDesk();
            using var form = new System.Windows.Forms.Form { ShowInTaskbar = false };
            form.Show();
            var window = form.Handle;
            var free = desk.Displays()[0].Free;
            var old = new RectD(free.X + 60, free.Y + 40, Math.Floor(free.Width / 3), Math.Floor(free.Height / 2));
            RectD At() { var r = Native.Frame(window); return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }
            void Put(RectD to, bool fill) { desk.Move(window, to, fill); System.Windows.Forms.Application.DoEvents(); }
            void Back() { Native.ShowWindow(window, Native.SW_RESTORE); System.Windows.Forms.Application.DoEvents(); }
            Put(old, false);
            Expect(SnapRect.Near(At(), old, 1), $"it did not move: {At()}");
            foreach (var small in new[] { false, true })
            {
                if (small) desk.Minimize(window);
                Put(free, true);
                Expect(Native.IsZoomed(window) && SnapRect.Fills(At(), free), $"it does not fill {free}: {At()}");
                Put(free, true);
                Back();
                Expect(SnapRect.Near(At(), old, 1), $"it was {old} and came back as {At()}");
            }
            // Maximised, then to the other screen. Half of this one stands in for it.
            Put(free, true);
            var half = SnapRect.For("right", free, new[] { new Display(free, free) })!.Value;
            Put(half, true);
            Expect(Native.IsZoomed(window), $"it is not maximised: {At()}");
            Back();
            Expect(At() is var now && now.MinX >= half.MinX - 1 && now.MaxX <= half.MaxX + 1 && now.Width < half.Width / 2, $"on the other screen {half} it came back as {At()}");
        }));

        await on.Story("a place in an unchanged picture is clicked, in a changed one it is not", async () =>
        {
            foreach (var moved in new[] { false, true })
            {
                var desk = new FakeDesk(Notepad());
                using var was = Page(1200, 900, 1);
                using var now = Page(1200, 900, 1, down: moved ? 24 : 0, caret: true);
                var picture = Capture.Small(was, new RectD(0, 0, 1200, 900), false);
                desk.Around = (_, at) => Now(picture, at, now);
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "point 600 450 \"the drawing\"\ndone" : "done"));
                await rig.Say("click the drawing");
                Same(moved ? Array.Empty<string>() : new[] { "click 601,451" }, desk.Did, moved ? "changed" : "unchanged");
                if (moved) Expect(rig.Brain.Turns[^1].Has("changed since the picture"), "the AI was not told: " + rig.Brain.Turns[^1].Text);
                Expect(!rig.Asked, "a question was open");
            }
        });

        await on.Story("a request in a window without named controls gets three times as many pictures, and none once the AI cannot take them", async () =>
        {
            foreach (var (what, named, breaks, clicks) in new[] { ("no names", false, false, 24), ("named controls", true, false, 8), ("an AI without eyes", false, true, 0) })
            {
                var desk = new FakeDesk(named ? Notepad() : new FakeWindow("Game", "game.exe", new Target("window button", "Close")));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => !t.Has("The picture shows") ? t.Has("\nPictures: off") ? "done" : "see" : breaks ? throw new BrainError("No pictures here.") : "point 600 450 \"the tile\"\nlook"));
                await rig.Say("click the tiles one after another");
                Same(Enumerable.Repeat("click 601,451", clicks), desk.Did, what);
                var seen = rig.Brain.Turns.Count(t => t.Has("The picture shows"));
                Expect(seen == (breaks ? 1 : clicks), $"{what}: {seen} pictures");
            }
        });

        await on.Story("a place pointed at with a hover leaves the picture for the next step, and a scroll there does not", async () =>
        {
            foreach (var (step, clicked) in new[] { ("hover 300 300", true), ("scroll down 5 at 300 300", false) })
            {
                var desk = new FakeDesk(Notepad());
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? step + "\npoint 600 450 \"the drawing\"\ndone" : "done"));
                await rig.Say("click the drawing");
                Expect(desk.Did.Contains("click 601,451") == clicked && rig.Brain.Turns.Count == (clicked ? 2 : 3), $"{step}: {string.Join(", ", desk.Did)} in {rig.Brain.Turns.Count} turns");
                if (!clicked) Expect(rig.Brain.Turns[^1].Has("needs a new picture"), rig.Brain.Turns[^1].Text);
            }
        });

        await on.Story("beside something that moves a place is clicked, and not when the place itself, the page or the window changed", async () =>
        {
            foreach (var (what, clicked) in new[]
                { ("a spinner", true), ("a spinner on a page that was scrolled", false), ("a video over the place", true), ("a video that stopped", false), ("a page that scrolls", false), ("a video on another page", false), ("a video in a window that moved away", false) })
            {
                var (notes, edge) = (Notepad(), Edge());
                var desk = new FakeDesk(notes, edge);
                var video = what.Contains("video") || what.Contains("scrolls");
                Bitmap Screen(int look)
                {
                    var page = Page(1200, 900, video ? 50 + look : 1, down: what.Contains("was scrolled") && look > 0 ? 24 : 0);
                    using var g = Graphics.FromImage(page);
                    if (!video) { g.FillRectangle(Brushes.White, 612, 430, 24, 24); g.FillPie(Brushes.DarkBlue, 612, 430, 24, 24, 70 * look, 90); }
                    return page;
                }
                using var was = Screen(0);
                var picture = Capture.Small(was, new RectD(0, 0, 1200, 900), false);
                var look = 0;
                desk.Around = (_, at) =>
                {
                    look++;
                    if (look == 3 && what.Contains("scrolls")) desk.Slid++;
                    if (look == 3 && what.Contains("another page")) notes.Title = "another - Notepad";
                    if (look == 3 && what.Contains("moved away")) notes.Rect = new(0, 0, 400, 300);
                    using var now = Screen(what.Contains("stopped") ? 1 : look);
                    return Now(picture, at, now);
                };
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "see" : t.N == 2 ? "point 600 450 \"the drawing\"\ndone" : "done"));
                await rig.Say("click the drawing");
                Same(clicked ? new[] { "click 601,451" } : Array.Empty<string>(), desk.Did, what);
                if (!clicked) Expect(rig.Brain.Turns[^1].Has("changed since the picture"), what + ": the AI was not told: " + rig.Brain.Turns[^1].Text);
            }
        });

        await on.Story("real pictures: the same page is the same at every scale, another one never", () =>
        {
            foreach (var (width, height, size) in new[] { (400, 300, 14), (1000, 700, 14), (2560, 1400, 16), (3840, 2100, 28) })
                foreach (var dark in new[] { false, true })
                {
                    using var page = Page(width, height, 3, size: size, dark: dark);
                    var picture = Capture.Small(page, new RectD(0, 0, width, height), false);
                    var middle = new PointD(width / 2, height / 2);
                    bool Kept(int seed = 3, int down = 0, bool caret = false, bool hover = false)
                    {
                        using var now = Page(width, height, seed, down, caret, hover, size, dark);
                        return Now(picture, middle, now).Same;
                    }
                    var what = $"{width} x {height}, {(dark ? "dark" : "light")}";
                    Expect(Kept() && Kept(caret: true) && Kept(hover: true), what + ": taken for changed");
                    Expect(!Kept(down: 3) && !Kept(down: size) && !Kept(down: 100) && !Kept(seed: 9), what + ": the change was missed");
                }
            return Task.CompletedTask;
        });

        await on.Story("real pictures: a small icon that became another one is a change, one under the pointer is not", () =>
        {
            // 24 pixels are a toolbar icon at 150 per cent. In the picture of a window 3840 wide it has 8 left.
            foreach (var (width, height, size) in new[] { (3840, 2100, 24), (3840, 2100, 36), (2560, 1400, 24), (1920, 1040, 16) })
                foreach (var dark in new[] { false, true })
                {
                    Bitmap Icon(string glyph, bool hover = false) => IconAt(width, height, glyph, size, dark, hover);
                    foreach (var (was, now) in new[] { ("\uE769", "\uE768"), ("\uE97A", "\uE74D"), ("\uE74D", "\uE7B8"), ("\uE711", " "), ("\uE734", "\uE735"), ("\uE767", "\uE74F"), ("\uE76B", "\uE76C") })
                    {
                        using var before = Icon(was);
                        var picture = Capture.Small(before, new RectD(0, 0, width, height), false);
                        using var other = Icon(now);
                        using var hovered = Icon(was, hover: true);
                        using var both = Icon(now, hover: true);
                        var middle = new PointD(width / 2, height / 2);
                        var what = $"{width} wide, {size} pixels, {(dark ? "dark" : "light")}, U+{(int)was[0]:X4} to U+{(int)now[0]:X4}";
                        Expect(Now(picture, middle, before).Same && Now(picture, middle, hovered).Same, what + ": taken for changed");
                        Expect(!Now(picture, middle, other).Same && !Now(picture, middle, both).Same, what + ": the change was missed");
                    }
                }
            return Task.CompletedTask;
        });

        await on.Story("a closer look shows that piece at full detail, never more than the picture did, and a password app in it is black", () =>
        {
            RectD screen = new(-3840, 0, 3840, 2160), window = new(-3000, 100, 2000, 1200), menu = new(-1100, 1200, 300, 400);
            foreach (var (parts, piece, want, what) in new (RectD[], RectD?, RectD, string)[]
            {
                (Array.Empty<RectD>(), null, screen, "the whole screen"),
                (new[] { window }, null, window, "a window"),
                (new[] { menu, window }, null, new(-3000, 100, 2200, 1500), "a window with its menu"),
                (new[] { new RectD(-4000, -50, 500, 500) }, null, new(-3840, 0, 340, 450), "a window past the edge"),
                (new[] { window }, new RectD(-2900, 200, 400, 200), new(-2900, 200, 400, 200), "a piece of a window"),
                (new[] { window }, new RectD(-3100, 0, 400, 200), new(-3000, 100, 300, 100), "a piece that reaches past the window"),
                (Array.Empty<RectD>(), new RectD(-400, 2000, 900, 900), new(-400, 2000, 400, 160), "a piece that reaches past the screen"),
            }) Expect(Capture.Area(screen, parts, piece) == want, $"{what}: {Capture.Area(screen, parts, piece)}");
            Expect(Capture.Area(screen, new[] { window }, new RectD(-500, 100, 400, 200)).Width <= 0, "a piece beside the window shows something");

            var part = new RectD(-2900, 200, 400, 200);
            var secret = new Place("Bitwarden Bitwarden.exe", new RectD(-2800, 150, 100, 100), 9, 9);
            Bitmap Piece(bool whole, params Place[] all)
            {
                var full = new Bitmap(400, 200, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using var g = Graphics.FromImage(full);
                g.Clear(Color.White);
                Capture.Cover(g, part, 7, window, whole, all);
                return full;
            }
            var mine = new Place("Edge msedge.exe", window, 7, 7);
            using (var above = Piece(false, secret, mine))
            {
                // It lies from 100 to 200 across and to 50 down in the piece.
                Expect(above.GetPixel(150, 25).R == 0 && above.GetPixel(101, 48).R == 0 && above.GetPixel(98, 25).R == 255 && above.GetPixel(150, 52).R == 255, "the password app shows, or the wrong place is black");
                var look = Capture.Small(above, part, false);
                Expect(look.Width >= 400 && look.Height >= 200 && look.Area == part, $"less detail than the screen: {look.Width} x {look.Height} of {look.Area}");
            }
            using var behind = Piece(false, mine, secret);
            Expect(behind.GetPixel(150, 25).R == 255, "one that is behind the window blackens it");
            using var all = Piece(true, mine, secret);
            Expect(all.GetPixel(150, 25).R == 0, "a piece of the whole screen shows it");
            return Task.CompletedTask;
        });

        await on.Story("scrolling to the end stops there, and never goes on for ever", async () =>
        {
            async Task<(string Text, List<int> Lines)> To(Func<int, int?> layout, bool down = true, bool toEnd = true)
            {
                var lines = new List<int>();
                return (await Engine.Glide(n => { lines.Add(n); return Task.CompletedTask; }, () => Task.FromResult(layout(lines.Count) is { } place ? new Glance([place], true) : null), down, toEnd, default, tick: 0), lines);
            }
            var end = await To(n => Math.Min(n, 7));
            Expect(end.Text == "scrolled to the end" && end.Lines.Count == 10 && end.Lines.All(n => n == 60), $"{end.Text}, {end.Lines.Count} times");
            var top = await To(n => Math.Min(n, 7), down: false);
            Expect(top.Text == "scrolled to the top" && top.Lines.All(n => n == -60), top.Text);
            var endless = await To(n => n);
            Expect(endless.Lines.Count == 60 && endless.Text.Contains("still goes on"), $"{endless.Text}, {endless.Lines.Count} times");
            var blind = await To(_ => null);
            Expect(blind.Lines.Count == 20 && blind.Text.Contains("does not tell"), $"{blind.Text}, {blind.Lines.Count} times");
            var slow = await To(n => Math.Min(n, 40), toEnd: false);
            Expect(slow.Text == "scrolled to the end" && slow.Lines.Count is > 40 and <= 56 && slow.Lines.All(n => n == 1), $"{slow.Text}, {slow.Lines.Count} times");
        });

        await on.Story("two windows of one program: the plan does not go on in the other one", async () =>
        {
            var first = Edge();
            var second = new FakeWindow("Edge 2", "msedge.exe", new Target("link", "Sport"), new Target("link", "News")) { Title = "Sport - Edge", Program = first.Id };
            var desk = new FakeDesk(first, second);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("brought the") ? "click 1 \"Sport\"\ndone" : "window 2\nclick 1 \"News\"\ndone"));
            await rig.Say("go to the window on the left");
            Same(new[] { "raise Sport - Edge", "click Sport" }, desk.Did, "steps");
        });

        await on.Story("a stop, a correction, a touch or a voice right before keeps back every step that moves windows or scrolls slowly", async () =>
        {
            async Task Try(string step, string? what)
            {
                Rig? rig = null;
                var desk = new FakeDesk(Notepad(), Edge());
                desk.On = did =>
                {
                    if (did != "key down") return;
                    // Going to a window takes no look, but it waits for a scroll that the owner asked for in between.
                    if (step is "window 2" or "back 1") rig!.Engine.Heard("scroll down");
                    if (what is not null) desk.Meanwhile = () => rig!.Do(e => MouseChecks.Interrupt(e, what));
                };
                using (rig = await Rig.Start(desk, new ScriptedBrain(t => t.Request == "read the news" ? "open Edge\ndone" : t.N == 2 ? "open Notepad\nwindows" : t.N == 3 ? $"key down\n{step}\ndone" : "done")))
                {
                    await rig.Say("read the news");
                    await rig.Do(e => e.Heard("tidy up here"));
                    List<string> Steps() => desk.Did.SkipWhile(d => d != "key down").Skip(1).Where(d => d != "scroll 12").ToList();
                    if (what == "voice")
                    {
                        await rig.Until(_ => desk.Did.Contains("key down") && desk.Meanwhile is null, "the last look");
                        await Task.Delay(400);
                        Expect(Steps().Count == 0, $"{step} while the owner spoke: " + string.Join(", ", desk.Did));
                        await rig.Do(e => { e.Voice(false, false); e.Voice(false, false); });
                    }
                    if (step.StartsWith("scroll", StringComparison.Ordinal) && what is null or "voice") { await rig.Until(_ => Steps().Count > 0, "the scrolling"); await rig.Do(e => e.Heard("stop")); }
                    await rig.Idle();
                    Expect(Steps().Count == 0 == what is "stop" or "touch" or "no, the other one", $"{step}, {what ?? "nothing"}: " + string.Join(", ", desk.Did));
                }
            }
            await Task.WhenAll(
                from step in new[] { "window 2", "back 1", "snap left", "snap minimize", "scroll down slowly", "scroll down end" }
                from what in new[] { null, "stop", "no, the other one", "touch", "voice" }
                select Try(step, what));
        });

        await on.Story("keep scrolling ends with new words, which are then carried out, and with a touch", async () =>
        {
            foreach (var words in new[] { "click the news", "scroll up", null })
            {
                var desk = new FakeDesk(Edge());
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "click 1 \"News\"\ndone"));
                await rig.Do(e => e.Heard("keep scrolling"));
                await rig.Until(_ => desk.Did.Count >= 3, "three scrolls");
                await rig.Do(e => { if (words is null) e.Touched(false); else e.Heard(words); });
                await rig.Until(e => !e.Running, "the end", 5);
                var n = desk.Did.Count;
                await Task.Delay(600);
                Expect(desk.Did.Count == n && rig.Told.All(t => t.Kind != Tell.Failure), $"{words}: it went on, or failed: {string.Join(", ", desk.Did)} {string.Join(" | ", rig.Told)}");
                Expect(words is null ? desk.Did.All(d => d == "scroll 1") : desk.Did[^1] == (words == "scroll up" ? desk.Did[^1] : "click News") && desk.Did[^1] != "scroll 1", $"{words}: {string.Join(", ", desk.Did)}");
            }
        });

        await on.Story("slow scrolling takes the pointer into its window once, and back at the end unless the owner moved it", async () =>
        {
            PointD away = new(3000, 500), inside = new(200, 200);
            foreach (var moves in new[] { false, true })
            {
                var desk = new FakeDesk(Edge()) { Pointer = away };
                using var rig = await Rig.Start(desk, NoAi());
                await rig.Do(e => e.Heard("keep scrolling"));
                await rig.Until(_ => desk.Did.Count >= 5, "five scrolls");
                if (moves) desk.Pointer = inside;
                await rig.Do(e => e.Heard("stop"));
                await rig.Idle();
                // The engine is idle at the word, and the scroll that was going out ends right after it.
                if (moves) await Task.Delay(300); else await rig.Until(_ => desk.Pointer == away, "the pointer to come back");
                Expect(desk.Pulled == 1 && desk.Did.All(d => d == "scroll 1"), $"{desk.Pulled} pulls in {string.Join(", ", desk.Did)}");
                Expect(desk.Pointer == (moves ? inside : away), $"the pointer is at {desk.Pointer}");
            }
        });

        await on.Story("slow scrolling waits while the owner's hand moves the pointer outside the window", async () =>
        {
            var desk = new FakeDesk(Edge()) { Pointer = new(200, 200) };
            using var rig = await Rig.Start(desk, NoAi());
            await rig.Do(e => e.Heard("keep scrolling"));
            await rig.Until(_ => desk.Did.Count >= 2, "two scrolls");
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.ElapsedMilliseconds < 1500; await Task.Delay(5)) desk.Pointer = new(3000 + clock.ElapsedMilliseconds, 500);
            var (did, pulled) = (desk.Did.Count, desk.Pulled);
            await rig.Until(_ => desk.Did.Count > did, "the scrolling to go on");
            await rig.Do(e => e.Heard("stop"));
            await rig.Idle();
            Expect(did <= 3 && pulled == 0, $"{did} scrolls and {pulled} pulls while the hand moved");
        });

        await on.Story("a stop ends the scrolling at once", async () =>
        {
            foreach (var toEnd in new[] { true, false })
            {
                using var stop = new CancellationTokenSource();
                var n = 0;
                try
                {
                    await Engine.Glide(_ => { if (++n == 5) stop.Cancel(); return Task.CompletedTask; }, () => Task.FromResult<Glance?>(new([n], true)), true, toEnd, stop.Token, tick: 1);
                    throw new Unexpected("it went on");
                }
                catch (OperationCanceledException) { }
                Expect(n == 5, $"{n} scrolls");
            }
        });

        await on.Story("input goes out only while the job has the floor and its window is in front", () => OutOfSight(() =>
        {
            // Else the first form sends every await back to this thread, which waits for it.
            System.Windows.Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
            using var work = new System.Windows.Forms.Form { ShowInTaskbar = false };
            using var dialog = new System.Windows.Forms.Form { ShowInTaskbar = false, Owner = work };
            using var other = new System.Windows.Forms.Form { ShowInTaskbar = false };
            var (send, front, down) = (Input.Out, Input.InFront, Input.IsDown);
            var sent = 0;
            nint here = 0;
            var held = false;
            // From here on nothing of this class reaches Windows.
            Input.Out = inputs => { sent += inputs.Length; return (uint)inputs.Length; };
            Input.InFront = () => here;
            Input.IsDown = _ => held;
            try
            {
                using var desk = new RealDesk();
                var at = new PointD(5, 5);
                // The pointer is inside, so a scroll has no way to go first.
                var around = new RectD(desk.Pointer.X - 50, desk.Pointer.Y - 50, 100, 100);
                Task Ok() => Task.CompletedTask;
                var ways = new (string Name, Action<Pass?> Do)[]
                {
                    ("keys", p => desk.Keys(new[] { "return" }, p)), ("click", p => desk.Click(at, pass: p)), ("tap", p => desk.Tap(at, new Tap("right"), p)),
                    ("type", p => desk.Type("hello", Ok, Ok, default, p).GetAwaiter().GetResult()), ("scroll", p => desk.Scroll(3, around, default, p).GetAwaiter().GetResult()),
                    ("sideways", p => desk.Sideways(3, around, default, p).GetAwaiter().GetResult()), ("press and hold", p => { desk.Down(at, 0, default, p); desk.Up(); }),
                };
                // Null: it went out. Else what stopped it.
                Exception? Try(Action act) { sent = 0; try { act(); return null; } catch (Exception e) { return e; } }
                foreach (var (name, act) in ways)
                {
                    here = work.Handle;
                    Expect(Try(() => act(new Pass(1, work.Handle))) is null && sent > 0, name + " did not go out with a good pass");
                    Expect(Try(() => act(null)) is null && sent > 0, name + " needs a pass now");
                    here = dialog.Handle;
                    Expect(Try(() => act(new Pass(1, work.Handle))) is null && sent > 0, name + " did not reach the window's own dialog");
                    here = other.Handle;
                    Expect(Try(() => act(new Pass(1, work.Handle))) is TookOver && sent == 0, $"{name}: {sent} events went to another window of the same program");
                    here = work.Handle;
                    Expect(Try(() => act(new Pass(1, work.Handle) { Live = false })) is TookOver && sent == 0, $"{name}: {sent} events went out after the job lost the floor");
                }
                Expect(Try(() => desk.Raise(work.Handle, new Pass(1, work.Handle) { Live = false })) is TookOver, "a job without the floor raised its window");
                // These end before the clipboard is touched.
                var mine = new Front(work.Handle, 7, 7, "msedge.exe", "Edge");
                Expect(Try(() => desk.Lend("text", mine, new(0, null), new Pass(1, work.Handle) { Live = false })) is TookOver, "a job without the floor took the clipboard");
                here = other.Handle;
                Expect(Try(() => desk.Lend("text", mine, new(0, null), new Pass(1, work.Handle))) is TookOver, "a job took the clipboard with another window in front");

                // The owner holds Ctrl for longer than the job may have the floor, then another window comes, then they let go.
                foreach (var dies in new[] { true, false })
                    foreach (var (name, act) in ways.Where(w => w.Name is "keys" or "type"))
                    {
                        var pass = new Pass(1, work.Handle);
                        (held, here) = (true, work.Handle);
                        using var later = new System.Threading.Timer(_ => { if (dies) pass.Live = false; else { here = other.Handle; held = false; } }, null, 60, Timeout.Infinite);
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        Expect(Try(() => act(pass)) is TookOver && sent == 0 && clock.ElapsedMilliseconds < 5000, $"{name}, {(dies ? "the floor was lost" : "another window came")} behind a held key: {sent} events after {clock.ElapsedMilliseconds} ms");
                    }
                // Or they say stop, and let go right after it.
                foreach (var (name, act) in ways.Where(w => w.Name is "keys" or "type" or "click"))
                {
                    using var stop = new CancellationTokenSource();
                    (held, here) = (true, work.Handle);
                    using var later = new System.Threading.Timer(_ => { stop.Cancel(); held = false; }, null, 60, Timeout.Infinite);
                    Expect(Try(() => act(new Pass(1, work.Handle, stop.Token))) is OperationCanceledException && sent == 0, $"{name}: {sent} events went out after a stop that came while a key was held");
                }
                // Some handles show only under the pointer, so a press waits there, and the owner can go elsewhere meanwhile.
                (held, here) = (false, work.Handle);
                using var leaves = new System.Threading.Timer(_ => here = other.Handle, null, 30, Timeout.Infinite);
                Expect(Try(() => { desk.Down(at, 200, default, new Pass(1, work.Handle)); desk.Up(); }) is TookOver && sent == 1, $"a press after a rest: {sent} events, and one is the way there");
            }
            finally { (Input.Out, Input.InFront, Input.IsDown) = (send, front, down); }
        }));

        await on.Story("the owner's clipboard is read beside the UI thread and comes back whole; one that is not handed over, or is newer, is left alone", () => VoiceChecks.OnUi(async () =>
        {
            var (owners, number, put, current, most) = (RealDesk.Owners, RealDesk.Number, RealDesk.Put, RealDesk.Current, RealDesk.KeepMs);
            var here = Environment.CurrentManagedThreadId;
            var on = new List<(IDataObject Data, bool Stays)>();
            var state = 7u;
            var promised = true;
            using var never = new ManualResetEventSlim();
            // From here on nothing of this class reaches the clipboard.
            (RealDesk.Number, RealDesk.Put, RealDesk.Current) = (() => state, (data, stays) => on.Add((data, stays)), _ => true);
            RealDesk.Owners = () =>
            {
                Expect(Environment.CurrentManagedThreadId != here && Thread.CurrentThread.GetApartmentState() == ApartmentState.STA, "it is read on the UI thread, or on one the clipboard does not answer");
                Thread.Sleep(300);
                // An app that hands over what it had only promised counts as a change.
                if (promised) { promised = false; state++; }
                var his = new DataObject();
                his.SetData(DataFormats.UnicodeText, "his own", false);
                his.SetData(DataFormats.Bitmap, new System.Windows.Media.Imaging.WriteableBitmap(3, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null), false);
                return his;
            };
            try
            {
                using var desk = new RealDesk();
                var to = new Front(1, 7, 7, "excel.exe", "Excel");
                var ticks = 0;
                var clock = new DispatcherTimer(TimeSpan.FromMilliseconds(20), DispatcherPriority.Send, (_, _) => ticks++, Dispatcher.CurrentDispatcher);
                var own = await desk.Keep(default);
                clock.Stop();
                Expect(ticks >= 5, $"the UI thread stood still: {ticks} ticks in 600 ms");
                desk.Lend("table", to, own);
                desk.GiveBack();
                Expect(on.Count == 2 && !on[0].Stays && on[1].Stays, $"{on.Count} times on the clipboard");
                Expect(on[1].Data.GetData(DataFormats.UnicodeText, false) as string == "his own" && on[1].Data.GetData(DataFormats.Bitmap, false) is System.Windows.Media.Imaging.BitmapSource { PixelWidth: 3 }, "the owner did not get back what they had");

                // Another program holds the clipboard open as it is to come back: it is tried again, unless they copy something meanwhile.
                foreach (var copied in new[] { false, true })
                {
                    desk.Lend("table", to, await desk.Keep(default));
                    on.Clear();
                    RealDesk.Put = (_, _) => throw new COMException("held");
                    desk.GiveBack();
                    Expect(await Refuses(() => desk.Keep(default)) == "Another app holds the clipboard. Try the same fill again.", "Onyx's own text would be kept as theirs");
                    (RealDesk.Put, RealDesk.Current) = ((data, stays) => on.Add((data, stays)), _ => !copied);
                    for (var since = System.Diagnostics.Stopwatch.StartNew(); on.Count == 0 && since.ElapsedMilliseconds < 2000;) await Task.Delay(20);
                    Expect(on.Count == (copied ? 0 : 1), $"held by another program{(copied ? ", and they copied something" : "")}: put back {on.Count} times");
                }
                RealDesk.Current = _ => true;

                async Task<string> Refuses(Func<Task> act) { on.Clear(); try { await act(); return "it went on"; } catch (Miss m) { Expect(on.Count == 0, "it took the clipboard"); return m.Text; } }
                own = await desk.Keep(default);
                state++;
                Expect((await Refuses(() => { desk.Lend("table", to, own); return Task.CompletedTask; })).Contains("copied something just now"), "what the owner copied meanwhile would be lost");
                RealDesk.KeepMs = 200;
                RealDesk.Owners = () => { never.Wait(); return null; };
                var waited = System.Diagnostics.Stopwatch.StartNew();
                Expect((await Refuses(() => desk.Keep(default))).Contains("does not hand it over") && waited.ElapsedMilliseconds < 3000, $"an app that hangs held it up for {waited.ElapsedMilliseconds} ms");
                RealDesk.KeepMs = most;
                RealDesk.Owners = () => { state++; return null; };
                Expect((await Refuses(() => desk.Keep(default))).Contains("holds the clipboard"), "a clipboard that keeps changing passed for one that was read");
            }
            finally { never.Set(); (RealDesk.Owners, RealDesk.Number, RealDesk.Put, RealDesk.Current, RealDesk.KeepMs) = (owners, number, put, current, most); }
        }));

        await on.Story("a release that Windows refuses happens later at its own place and leaves the owner's pointer alone; a press it refuses needs none", async () =>
        {
            var (send, at) = (Input.Out, Input.At);
            const uint move = 0x1, down = 0x2 | 0x8, up = 0x4 | 0x10;
            PointD pointer = new(5, 5), begin = new(100, 100), end = new(200, 200), work = new(700, 500), next = new(400, 300);
            var did = new List<string>();
            var refuse = false;
            var leaves = false;
            static bool Near(PointD a, PointD b) => Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1;
            // From here on nothing of this class reaches Windows.
            Input.At = () => { lock (did) return pointer; };
            Input.Out = inputs =>
            {
                lock (did)
                {
                    if (refuse) return 0;
                    foreach (var m in inputs.Select(i => i.u.mi))
                    {
                        if ((m.dwFlags & move) != 0)
                            pointer = new(Native.GetSystemMetrics(76) + Math.Round(m.dx * (Native.GetSystemMetrics(78) - 1) / 65535.0), Native.GetSystemMetrics(77) + Math.Round(m.dy * (Native.GetSystemMetrics(79) - 1) / 65535.0));
                        if ((m.dwFlags & down) != 0) did.Add("down " + (Near(pointer, begin) ? "begin" : pointer));
                        if ((m.dwFlags & up) != 0) did.Add("up " + (Near(pointer, end) ? "end" : pointer));
                    }
                    if (leaves && did.Count == 2) pointer = next;
                    return (uint)inputs.Length;
                }
            };
            try
            {
                foreach (var moves in new[] { false, true })
                {
                    lock (did) { did.Clear(); leaves = moves; }
                    Input.Down(begin, 0, default);
                    lock (did) refuse = true;
                    Input.Up(end);
                    lock (did) pointer = work;
                    await Task.Delay(500);
                    lock (did) { Expect(did.Count == 1 && pointer == work, $"while Windows refuses: {string.Join(", ", did)}, the pointer at {pointer}"); refuse = false; }
                    for (var n = 0; n < 200 && did.Count < 2; n++) await Task.Delay(10);
                    await Task.Delay(300);
                    lock (did)
                    {
                        Same(new[] { "down begin", "up end" }, did, "the button");
                        Expect(Near(pointer, moves ? next : work), $"the pointer is at {pointer}, and the owner had it at {(moves ? next : work)}");
                    }
                }
                lock (did) { did.Clear(); (refuse, leaves, pointer) = (true, false, work); }
                try { Input.Down(begin, 0, default); throw new Unexpected("a refused press passed for one"); } catch (OnyxError) { }
                Input.Up(end);
                lock (did) refuse = false;
                await Task.Delay(500);
                lock (did) Expect(did.Count == 0 && pointer == work, $"after a refused press: {string.Join(", ", did)}, the pointer at {pointer}");
            }
            finally { (Input.Out, Input.At) = (send, at); }
        });

        await on.Story("a window is the same place with its dialog, and not with another window of the program", () => OutOfSight(() =>
        {
            using var work = new System.Windows.Forms.Form { ShowInTaskbar = false };
            using var dialog = new System.Windows.Forms.Form { ShowInTaskbar = false, Owner = work };
            using var nested = new System.Windows.Forms.Form { ShowInTaskbar = false, Owner = dialog };
            using var other = new System.Windows.Forms.Form { ShowInTaskbar = false };
            Front Of(System.Windows.Forms.Form f, int pid = 7) => new(f.Handle, pid, pid, "msedge.exe", "Edge");
            foreach (var (a, b, same) in new[] { (work, work, true), (dialog, work, true), (work, dialog, true), (nested, work, true), (other, work, false), (work, other, false), (dialog, other, false) })
                Expect(Of(a).Same(Of(b)) == same, $"{(a == work ? "window" : a == other ? "other" : "dialog")} and {(b == work ? "window" : b == other ? "other" : "dialog")}: not {same}");
            Expect(!Of(work).Same(Of(work, 8)) && !Of(work).Same(null), "another program, or nothing, is the same place");
            // The lent clipboard: the page of another window of the same browser asks for it.
            var (to, live, dead) = (Of(work), new Pass(1, work.Handle), new Pass(1, work.Handle) { Live = false });
            Expect(RealDesk.MayRead(7, work.Handle, to, live) && RealDesk.MayRead(null, dialog.Handle, to, null), "the window it is for may not read it");
            Expect(!RealDesk.MayRead(7, other.Handle, to, live), "another window of the program reads it");
            Expect(!RealDesk.MayRead(8, work.Handle, to, live), "another program reads it");
            Expect(!RealDesk.MayRead(7, work.Handle, to, dead), "it is read after the job lost the floor");
        }));

        await on.Story("what the owner's hands did: keys, clicks and the wheel, never what Onyx does", () => OutOfSight(() =>
        {
            using var work = new System.Windows.Forms.Form { ShowInTaskbar = false };
            using var chat = new System.Windows.Forms.Form { ShowInTaskbar = false };
            const uint enter = 0x0D, back = 0x08, ctrl = 0xA3, alt = 0xA4, tab = 0x09, win = 0x5B;
            var down = new HashSet<uint>();
            var hands = new Hands(down.Contains);
            var t = 100_000L;
            bool Key(uint vk, string letter = "", bool shell = false) { var kept = hands.Key(t, vk, true, chat.Handle, shell, letter); return hands.Key(t, vk, false, chat.Handle) | kept; }
            void Type(string words) { foreach (var c in words) Key(c, c.ToString()); }

            var start = t;
            Type("helo"); Key(back); Type("lo"); t += 500;
            Expect(hands.IdleMs(t) == 500, $"idle for {hands.IdleMs(t)} ms");
            Expect(hands.Since(start) == (His.Key, "hello"), "typed: " + hands.Since(start));
            Expect(hands.Since(t) == (His.None, ""), "nothing was done since: " + hands.Since(t));
            Key(enter); Type("so");
            Expect(hands.Since(start) == (His.Key | His.Enter, "hello\nso"), "typed and sent: " + hands.Since(start));
            t += 61_000; Type("x");
            Expect(hands.Since(start).Letters == "x", "it keeps letters for more than a minute: " + hands.Since(start).Letters);

            // The typed box of Onyx: busy, but nothing for an app. The talk key: neither.
            t += 5000; var own = t;
            hands.Key(t, 'A', true, 0, letter: "a"); hands.Key(t, 'A', false, 0);
            Expect(hands.Since(own) == (His.None, "") && hands.IdleMs(t) == 0, "Onyx's own box: " + hands.Since(own));
            t += 5000; down.Add(ctrl); hands.Talking(ctrl, true);
            Expect(hands.Held && hands.IdleMs(t) == 5000, "the talk key is down");
            down.Remove(ctrl);
            Expect(!hands.Held, "a key whose release was missed counts as held");
            hands.Talking(ctrl, false);

            t += 5000; var wheel = t; hands.Wheel(t);
            Expect(hands.Since(wheel).What == His.Wheel && hands.IdleMs(t) == 0, "the wheel");
            // A swapped mouse: the hook says left, Windows says right.
            t += 5000; var click = t; hands.Button(t, 1, true, app: true); down.Add(2);
            Expect(hands.Since(click).What == His.Click && hands.Held, "a button that is down");
            hands.Button(t, 1, false);
            Expect(!hands.Held, "a button that was let go");
            down.Clear();

            // Whose choice is the window that comes to the front?
            His Fronted(Action before, int after, bool raised = false)
            {
                t += 20_000; var from = t;
                before(); t += after;
                if (raised) hands.Raised(t, work.Handle);
                hands.Fronted(t, work.Handle);
                return hands.Since(from).What & His.Switch;
            }
            Expect(Fronted(() => { }, 0) == 0, "a window that pushed itself to the front");
            Expect(Fronted(() => Type("so"), 10) == 0, "a key is a choice of window");
            Expect(Fronted(() => hands.Button(t, 1, true, app: true), 50) == His.Switch, "a click on it");
            Expect(Fronted(() => hands.Button(t, 1, true, app: true), 50, raised: true) == 0, "Onyx raised it");
            Expect(Fronted(() => { down.Add(alt); hands.Key(t, alt, true, chat.Handle); Key(tab); t += 3000; hands.Key(t, alt, false, chat.Handle); down.Remove(alt); }, 50) == His.Switch, "Alt+Tab, held for a while");
            Expect(Fronted(() => Key(tab), 50) == 0, "Tab alone");
            Expect(Fronted(() => { hands.Key(t, win, true, chat.Handle); Key('2'); hands.Key(t, win, false, chat.Handle); }, 3000) == His.Switch, "an app started with the Windows key");
            Expect(Fronted(() => Key(enter, shell: true), 3000) == His.Switch, "an app started from Start");
            Expect(Fronted(() => hands.Button(t, 1, true, shell: true), 3000) == His.Switch, "an app started from the taskbar");
            // After Win+L and Ctrl+Alt+Del the keys come up on another desktop, where no hook of this one hears it.
            Expect(Fronted(() => { hands.Key(t, win, true, chat.Handle); hands.Key(t, 'L', true, chat.Handle); t += 600_000; Type("so"); }, 3000) == 0, "a letter after a Windows key that came up unheard");
            Expect(Fronted(() => { hands.Key(t, alt, true, chat.Handle); t += 600_000; Key(tab); }, 500) == 0, "Tab after an Alt that came up unheard");
            Expect(Fronted(() => { down.Add(alt); hands.Key(t, alt, true, chat.Handle); Key(tab); down.Remove(alt); t += 600_000; Key('A', "a"); hands.Key(t, alt, true, chat.Handle); hands.Key(t, alt, false, chat.Handle); }, 500) == 0, "Alt alone after an Alt+Tab whose end was unheard");
        }));

        await on.Story("the window the owner went to last is the one they clicked into or switched to, and never one that Onyx opened", () =>
        {
            // Made-up handles: this class only compares them.
            const nint chat = 101, sheet = 202, job = 303, page = 404;
            const uint alt = 0xA4, tab = 0x09, win = 0x5B;
            var down = new HashSet<uint>();
            var hands = new Hands(down.Contains);
            var (t, had) = (100_000L, 0L);
            nint there = 0;
            void Comes(long at, nint window) { there = window; hands.Fronted(at, window); }
            void Click(nint window) { hands.Button(t, 1, true, app: true, window: window); hands.Button(t, 1, false); if (there != window) Comes(t, window); }
            void AltTab() { down.Add(alt); hands.Key(t, alt, true, chat); hands.Key(t, tab, true, chat); hands.Key(t, tab, false, chat); hands.Key(t, alt, false, chat); down.Remove(alt); }
            void Is(nint window, int times, nint front, string what)
            {
                var now = hands.Chosen(t, front);
                Expect(now == (had + times, window), $"{what}: window {now.Window} after {now.Count - had} choices, wanted {window} after {times}");
                had = now.Count; t += 20_000;
            }

            Click(chat);
            Is(chat, 1, chat, "a click into the window that is in front already");
            Click(sheet); Click(chat);
            Is(chat, 2, chat, "two clicks within one tick of the clock");
            Click(chat); t += 150; Comes(t, job); hands.Opened(t + 40, job);
            Is(chat, 1, job, "a job's window that came right after their click");
            Click(chat); t += 150; hands.Opened(t, job); Comes(t + 10, job);
            Is(chat, 1, job, "the same, and Windows told of it late");
            Click(chat); t += 150; hands.Raised(t, job); Comes(t, job);
            Is(chat, 1, job, "a window that Onyx raised");
            // By the taskbar, to the window they had clicked last. A job must hear that they left it.
            hands.Button(t, 1, true, shell: true); hands.Button(t, 1, false); Comes(t, chat);
            Is(chat, 1, chat, "back from the job's window by the taskbar");
            hands.Button(t, 1, true, app: true, window: sheet); hands.Chosen(t, sheet); Comes(t, sheet); hands.Button(t, 1, false);
            Is(sheet, 1, sheet, "a click into another window, which was asked for before Windows told");
            Click(chat); t += 150; Comes(t, page);
            Is(page, 2, page, "a page that their click opened");
            Click(chat); t += 150; Comes(t, page); Comes(t + 100, job); hands.Opened(t + 140, job);
            Is(page, 2, job, "a page that their click opened, and a job's window after it");
            AltTab(); Comes(t, sheet); t += 200; Comes(t, job); hands.Opened(t + 40, job);
            Is(sheet, 1, job, "Alt+Tab, and a job's window right after it");
            AltTab(); hands.Chosen(t, chat); Comes(t + 10, chat);
            Is(chat, 1, chat, "Alt+Tab, asked before Windows told of the new window");
            Comes(t, job); Click(job); hands.Opened(t, job);
            Is(job, 1, job, "a click into the job's own window");
            Click(chat); t += 10_000; Comes(t, job); hands.Key(t, win, true, job); hands.Key(t, win, false, job); t += 1000;
            Is(chat, 1, job, "a Windows key that changed nothing");
            return Task.CompletedTask;
        });

        await on.Story("a menu, an open list and a pop-up belong to the window that opened them, and a second window of the program does not", () => OutOfSight(() =>
        {
            using var list = new System.Windows.Forms.ComboBox { Items = { "one", "two" }, DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList };
            // In the taskbar: else Windows Forms gives them a hidden owner.
            using var second = new System.Windows.Forms.Form { Text = "second" };
            using var main = new System.Windows.Forms.Form { Text = "main", Controls = { list } };
            using var dialog = new System.Windows.Forms.Form { Text = "dialog", Owner = main };
            using var palette = new System.Windows.Forms.Form { Text = "tools", FormBorderStyle = System.Windows.Forms.FormBorderStyle.SizableToolWindow };
            using var owned = new System.Windows.Forms.Form { Text = "tools of the second", FormBorderStyle = System.Windows.Forms.FormBorderStyle.SizableToolWindow, Owner = second };
            // Windows Forms asks for a button on the taskbar, which a palette has not.
            foreach (var tools in new[] { palette, owned }) Native.SetWindowLongPtr(tools.Handle, Native.GWL_EXSTYLE, Native.GetWindowLongPtr(tools.Handle, Native.GWL_EXSTYLE) & ~(nint)Native.WS_EX_APPWINDOW);
            second.Show(); palette.Show(); owned.Show(); dialog.Show(); main.Show();
            nint Shown(string cls)
            {
                nint found = 0;
                Native.EnumWindows((h, _) => { if (Native.Pid(h) == Environment.ProcessId && Native.IsWindowVisible(h) && Native.ClassName(h) == cls) found = h; return found == 0; }, 0);
                return found;
            }
            void Of(nint window, nint opener, string what)
            {
                Expect(window != 0, what + ": it did not open");
                Expect(Front.Opener(window) == opener, $"{what}: of “{Native.Title(Front.Opener(window))}”, {(Front.Opener(window) == window ? "itself" : "another window")}, wanted “{Native.Title(opener)}”");
            }
            foreach (var form in new[] { main, second, dialog, owned }) Of(form.Handle, form.Handle, form.Text);
            Of(palette.Handle, main.Handle, "a palette");

            list.DroppedDown = true;
            var open = Shown("ComboLBox");
            Expect(Native.GetWindow(open, Native.GW_OWNER) == 0, "Windows gives a list an owner now, so this check proves nothing");
            Of(open, main.Handle, "a drop-down list");
            list.DroppedDown = false;

            var menu = CreatePopupMenu();
            AppendMenuW(menu, 0, 1, "Zoom out");
            Exception? wrong = new Unexpected("the menu did not open");
            using var look = new System.Windows.Forms.Timer { Interval = 50 };
            look.Tick += (_, _) => { look.Stop(); try { Of(Shown("#32768"), main.Handle, "a menu"); wrong = null; } catch (Exception e) { wrong = e; } finally { EndMenu(); } };
            look.Start();
            TrackPopupMenuEx(menu, 0, 10, 10, main.Handle, 0);
            DestroyMenu(menu);
            if (wrong is not null) throw wrong;

            var window = new System.Windows.Window { Title = "wpf", Width = 300, Height = 200, Content = new Grid() };
            window.Show(); window.Activate();
            var entry = new TextBlock { Text = "entry", Width = 80, Height = 30 };
            var pop = new System.Windows.Controls.Primitives.Popup { Child = entry, PlacementTarget = window, IsOpen = true };
            Of((System.Windows.PresentationSource.FromVisual(entry) as HwndSource)?.Handle ?? 0, new WindowInteropHelper(window).Handle, "a pop-up of WPF");
            pop.IsOpen = false; window.Close();
        }, wpf: true));

        await on.Story("while Onyx's text stands in a message box, only Enter is kept from that window", () => OutOfSight(() =>
        {
            using var work = new System.Windows.Forms.Form { ShowInTaskbar = false };
            using var chat = new System.Windows.Forms.Form { ShowInTaskbar = false };
            const uint enter = 0x0D;
            var hands = new Hands(_ => false);
            bool Down(uint vk, nint front) => hands.Key(1000, vk, true, front);
            bool Up(uint vk, nint front) => hands.Key(1000, vk, false, front);
            using (hands.NoEnter(work.Handle))
            {
                Expect(Down(enter, work.Handle) && Down(enter, work.Handle) && Up(enter, work.Handle), "Enter reached the box");
                Expect(!Down('A', work.Handle) && !Up('A', work.Handle), "a letter was kept");
                Expect(!Down(enter, chat.Handle) && !Up(enter, chat.Handle), "Enter in the owner's own window was kept");
                Expect(hands.Since(1000).What.HasFlag(His.Enter), "the job does not hear of the Enter");
                Down(enter, work.Handle);
            }
            // Down in the box, up after it: an app that gets half of it thinks the key is stuck.
            Expect(Up(enter, chat.Handle), "the release of a kept Enter went on");
            Expect(!Down(enter, work.Handle), "Enter is kept after the send");
            var rest = hands.NoEnter(work.Handle);
            Expect(Down(enter, work.Handle) && !Up(enter, work.Handle), "an Enter that was down before must come up again");
            // The next job's window, and then the late end of this one's.
            using var next = hands.NoEnter(chat.Handle);
            rest.Dispose();
            Expect(Down(enter, chat.Handle), "the end of one send let Enter into the next one");
        }));

        await on.Story("a hook that died is noticed when the PC goes on being used", () =>
        {
            const uint t = uint.MaxValue - 500;
            Expect(Hands.Missed(t, t) == 0 && Hands.Missed(unchecked(t + 1500), t) == 1500 && Hands.Missed(t, unchecked(t + 1500)) == -1500, "the count of milliseconds starts again every 49 days");
            Expect(new Hands(_ => false).Deaf, "it hears before there is a hook");
            return Task.CompletedTask;
        });

        await on.Story("what the owner did unheard counts, and a second after it the hooks go back in place", () =>
        {
            var hands = new Hands(_ => false);
            Expect(!hands.Unheard(100_000, Hands.DeafMs, 5000) && hands.Since(0).What == His.None, "a hook that hears counted as dead");
            // Three seconds unheard, which nobody mended before.
            Expect(!hands.Unheard(103_000, 3000, 0) && hands.Since(103_000).What == His.Key && hands.IdleMs(103_000) == 0, "they are still busy");
            Expect(!hands.Unheard(103_900, 3000, 900) && hands.IdleMs(103_900) == 900, "the pause is still too short");
            Expect(hands.Unheard(104_000, 3000, 1000) && hands.IdleMs(104_000) == 1000, "their hands rest, and the job goes on waiting");
            hands.Doubt();
            Expect(!hands.Unheard(105_000, 1, 0) && hands.IdleMs(105_000) == 0, "over an administrator's window they type on, and hooks that were just put back hide it for two seconds");
            hands.Heard = 0;
            Expect(!hands.Unheard(106_000, 1, 0) && hands.IdleMs(106_000) == 1000, "a hook that hears again is doubted for ever");
            return Task.CompletedTask;
        });

        await on.Story("a job's window can be read while a part of it shows", () => OutOfSight(() =>
        {
            using var desk = new RealDesk();
            var free = desk.Displays()[0].Free;
            System.Windows.Forms.Form Window(double x, double y, double width, double height)
            {
                var form = new System.Windows.Forms.Form { ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Bounds = new((int)(free.X + x), (int)(free.Y + y), (int)width, (int)height) };
                form.Show();
                return form;
            }
            using var page = Window(100, 100, 600, 400);
            Expect(desk.Readable(page.Handle), "nothing covers it");
            using var over = Window(60, 60, 400, 480);
            Expect(desk.Readable(page.Handle), "half of it shows");
            // All but a strip at the right.
            over.Width = 600;
            Expect(desk.Readable(page.Handle), "a strip of it shows");
            over.Width = 700;
            Expect(!desk.Readable(page.Handle), "it is covered");
            over.Hide();
            Expect(desk.Readable(page.Handle), "it shows again");
            desk.Minimize(page.Handle);
            Expect(!desk.Readable(page.Handle), "it is minimised");
            page.Hide();
            Expect(!desk.Readable(page.Handle) && !desk.Readable(0), "it is hidden, or there is none");
        }));

        await on.Story("a job's window goes to the screen the owner is not on, and only web pages open in one", () =>
        {
            // The owner's two screens, one above the other.
            Display upper = new(new(0, -1440, 2560, 1440), new(0, -1440, 2560, 1400)), lower = new(new(0, 0, 2560, 1440), new(0, 0, 2560, 1400));
            var both = new[] { upper, lower };
            RectD discord = new(200, 100, 1200, 900), page = new(300, 150, 1600, 1000), there = new(300, -1290, 1600, 1000);
            Expect(RealDesk.Beside(discord, page, both) == there, "from their screen: " + RealDesk.Beside(discord, page, both));
            Expect(RealDesk.Beside(discord, there, both) == there, "it was on the other one already: " + RealDesk.Beside(discord, there, both));
            Expect(RealDesk.Beside(there, page, both) == page, "they are on the upper one: " + RealDesk.Beside(there, page, both));
            Expect(RealDesk.Beside(discord, page, new[] { lower }) == lower.Free, "with one screen: " + RealDesk.Beside(discord, page, new[] { lower }));
            Expect(RealDesk.Page("https://app.respond.io/") == "https://app.respond.io/", "a web page");
            foreach (var no in new[] { "file:///C:/Windows/notepad.exe", "javascript:alert(1)", "--load-extension=C:/x", "respond.io", "spotify:home", "" })
                Expect(RealDesk.Page(no) is null, "it would open " + no);
            return Task.CompletedTask;
        });

        await on.Story("the spoken names of respond.io open the inbox, and the verb does not", () =>
        {
            foreach (var name in new[] { "respond io", "respond.io", "Respond inbox", "respond" })
                Expect(Sites.Url(name, "")?.AbsoluteUri == "https://app.respond.io/", $"{name}: {Sites.Url(name, "")}");
            foreach (var words in new[] { "respond to Sara", "respond to her", "answer Sara" })
                Expect(Sites.Name(words) is null && new Router().Match(words, 0) is null, words + " opens a page");
            Expect(Sites.Url("youtube", "lofi beats")?.AbsoluteUri == "https://www.youtube.com/results?search_query=lofi%20beats", "a YouTube search is not the search page");
            return Task.CompletedTask;
        });

        await on.Story("check marks, the selected tab and boxes one types into, from real controls", async () =>
        {
            var shown = await Controls();
            Same(new[] { "checkbox on box True", "checkbox off box False", "radio radio on True", "radio radio off False", "popup plain ", "field search page ", "listitem one ", "listitem two True", "tab first True", "tab second " },
                 shown.Where(s => !s.Contains("editable")).OrderBy(s => Array.IndexOf(Order, s.Split(' ')[0])), "controls");
            // The text box inside a WPF drop-down is the field.
            Same(new[] { "field editable ", "popup editable " }, shown.Where(s => s.Contains("editable")).Order(StringComparer.Ordinal), "editable drop-down");
            Expect(!shown.Any(s => s.StartsWith("search")), "a label made a search field");
        });

        await on.Story("what a real page says: the same words twice, one character, no icon, and no control twice", async () =>
        {
            static TextBlock Line(string text) => new() { Text = text };
            var said = await Reads(() => new StackPanel
            {
                Children = { Line("Omar"), Line("ok"), Line("Sara"), Line("ok"), Line("5"), Line("?"), Line("\uE711"), Named(new Button { Content = Line("Send") }, "Send") },
            }, (screen, front) => screen.Words(front));
            Same(new[] { "Omar", "ok", "Sara", "ok", "5", "?", "Send" }, said.Where(l => l != "Onyx check"), "lines");
        });

        await on.Story("a real page that is too long is read to the end of its chat, and says so when nobody told where the chat is", async () =>
        {
            var (chat, plain) = await Reads(() => Inbox(100), Both);
            Same(new[] { "Omar", "are you open", "make it 5", "ok" }, chat.TakeLast(4), "the end of the page");
            Expect(chat.Distinct().Count() == 90 && !chat.Contains(Onyx.App.Screen.More), $"{chat.Distinct().Count()} different lines, the last is “{chat[^1]}”");
            Expect(plain[^1] == Onyx.App.Screen.More && plain.Count == 91, $"{plain.Count} lines, the last is “{plain[^1]}”");
        });

        await on.Story("a real page with too many parts for one look: its chat gets a look of its own", async () =>
        {
            var (chat, plain) = await Reads(() => Inbox(3000), Both);
            Same(new[] { "Omar", "are you open", "make it 5", "ok" }, chat.TakeLast(4), "the end of the chat");
            Expect(plain[^1] == Onyx.App.Screen.More, $"the last of {plain.Count} lines is “{plain[^1]}”");
        });

        await on.Story("a real rich edit box takes a letter at the cursor in place of what is selected, and a plain box is left to the keys", async () =>
        {
            const string Letter = "To: Sara\nSubject: wwww 1,2 \u2014 \u062A\u062C\u0631\u0628\u0629\n\n\tDear  Sara,\n- one\nEnd";
            var ready = new TaskCompletionSource<(nint Rich, nint Plain, Dispatcher Ui)>();
            System.Windows.Forms.RichTextBox? rich = null; System.Windows.Forms.TextBox? plain = null;
            var thread = new Thread(() =>
            {
                rich = new() { Text = "first OLD last" }; plain = new() { Text = "x", Multiline = true };
                var made = (rich.Handle, plain.Handle, Dispatcher.CurrentDispatcher);
                rich.Select(6, 3);
                ready.SetResult(made);
                Dispatcher.Run();
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            var (box, other, ui) = await ready.Task;
            try
            {
                using var screen = new Onyx.App.Screen();
                using var automation = new FlaUI.UIA3.UIA3Automation();
                Expect(!await Task.Run(() => screen.Insert(automation.FromHandle(box), Letter)), "a rich box that takes keys well was not left to them");
                screen.Garbles = "RichEdit";
                ui.Invoke(() => rich!.ReadOnly = true);
                Expect(!await Task.Run(() => screen.Insert(automation.FromHandle(box), Letter)) && ui.Invoke(() => rich!.Text) == "first OLD last", "a box to read only counts as typed in");
                ui.Invoke(() => rich!.ReadOnly = false);
                Expect(await Task.Run(() => screen.Insert(automation.FromHandle(box), Letter)), "the rich box took nothing");
                Same(new[] { "first " + Letter + " last" }, new[] { ui.Invoke(() => rich!.Text) }, "the box");
                Expect(!await Task.Run(() => screen.Insert(automation.FromHandle(other), Letter)) && ui.Invoke(() => plain!.Text) == "x", "the plain box was written in");
            }
            finally { ui.InvokeShutdown(); }
        });

        await on.Story("an app that was read before and is busy for a moment is asked again, and the AI hears of one that stays silent", async () =>
        {
            var desk = new FakeDesk(Edge());
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            foreach (var (mute, sees, told) in new[] { (0, true, false), (3, true, false), (int.MaxValue, false, true) })
            {
                desk.Mute = mute;
                await rig.Say("tidy up this page a little");
                var turn = rig.Brain.Turns[^1];
                Expect(turn.Has("link News") == sees && turn.Has("does not answer") == told, $"after {mute} reads without an answer: {turn.Text}");
            }
            using var again = await Rig.Start(new FakeDesk(Edge()) { Mute = int.MaxValue }, new ScriptedBrain(t => t.N < 3 ? "look" : "done"));
            await again.Say("tidy up this page a little");
            Expect(again.Brain.Turns.Count >= 3 && again.Brain.Turns.Sum(t => t.Text.Split("does not answer now").Length - 1) <= again.Brain.Turns.Count && again.Brain.Turns[^1].Text.Split("does not answer now").Length <= 2,
                "told in every round: " + string.Join(" || ", again.Brain.Turns.Select(t => t.Text)));
        });

        await on.Story("a real page of which a part answers too late, or that does not answer at all, never passes for one that was read", async () =>
        {
            var more = Onyx.App.Screen.More;
            var box = await Reads(() => Inbox(1), Box);
            var plain = await Reads(() => Inbox(1, late: true), (screen, front) => screen.Words(front), cold: true);
            Expect(plain.Contains("ok") && !plain.Contains("chat 0") && plain[^1] == more, "a late part: " + string.Join(" | ", plain));
            var chat = await Reads(() => Inbox(1, late: true), (screen, front) => screen.Words(front, box), cold: true);
            Same(new[] { "Omar", "are you open", "make it 5", "ok" }, chat.TakeLast(4), "the end of the chat beside a late part");
            DockPanel? page = null;
            var busy = await Reads(() => page = Inbox(1), (screen, front) => { page!.Dispatcher.InvokeAsync(() => Thread.Sleep(3000)); Thread.Sleep(50); return screen.Words(front, box); });
            Same(new[] { more }, busy, "an app that answers nothing");
        });
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateDesktopW(string name, nint device, nint mode, int flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetThreadDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nuint id, string text);
    [DllImport("user32.dll")] private static extern bool TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint owner, nint around);
    [DllImport("user32.dll")] private static extern bool EndMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);

    private static int desktops;
    /// <summary>Runs on a second Windows desktop, which is never switched to: real windows, and the owner sees none of them.</summary>
    /// <param name="wpf">For windows of the app itself.</param>
    internal static Task OutOfSight(Action check, bool wpf = false)
    {
        const uint all = 0x10000000;
        // A name of its own each time: Windows may leave windows of its text input on the last one, and then a new window there takes two seconds and counts as hung.
        var desktop = CreateDesktopW($"Onyx check {Environment.ProcessId} {Interlocked.Increment(ref desktops)}", 0, 0, 0, all, 0);
        Exception? failed = null;
        // Its own thread: one that was on that desktop must not go on with other checks.
        var thread = new Thread(() =>
        {
            try
            {
                Expect(desktop != 0 && SetThreadDesktop(desktop), $"there is no second desktop: error {Marshal.GetLastWin32Error()}");
                check();
            }
            catch (Exception e) { failed = e; }
        });
        using var over = new ManualResetEventSlim();
        if (wpf)
        {
            thread.SetApartmentState(ApartmentState.STA);
            // The first such thread of a program gets a hidden window from COM, and Windows lets no thread with a window change its desktop. So that is another one.
            using var there = new ManualResetEventSlim();
            var first = new Thread(() => { there.Set(); over.Wait(); }) { IsBackground = true };
            first.SetApartmentState(ApartmentState.STA);
            first.Start();
            there.Wait();
        }
        thread.Start();
        thread.Join();
        over.Set();
        CloseDesktop(desktop);
        return failed is null ? Task.CompletedTask : Task.FromException(failed);
    }

    private static readonly string[] Order = { "checkbox", "radio", "popup", "field", "listitem", "tab" };

    /// <summary>A page of text as an app draws it.</summary>
    private static Bitmap Page(int width, int height, int seed, int down = 0, bool caret = false, bool hover = false, int size = 14, bool dark = false)
    {
        var page = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(page);
        g.Clear(dark ? Color.FromArgb(49, 51, 56) : Color.White);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var font = new Font("Segoe UI", size, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(dark ? Color.FromArgb(219, 222, 225) : Color.FromArgb(30, 30, 30));
        using var tint = new SolidBrush(dark ? Color.FromArgb(56, 58, 64) : Color.FromArgb(232, 232, 236));
        if (hover) g.FillRectangle(tint, width / 2 - 200, height / 2 - 30, 400, 60);
        var words = new[] { "message", "Thursday", "seven", "Send", "the", "meeting", "report", "invoice", "at", "room", "phone", "reply", "is", "you" };
        var dice = new Random(seed);
        for (var y = 10f - down; y < height; y += size * 1.6f) g.DrawString(string.Join(" ", Enumerable.Range(0, 40).Select(_ => words[dice.Next(words.Length)])), font, ink, 10, y);
        if (caret) g.FillRectangle(dark ? Brushes.White : Brushes.Black, width / 2 + 3, height / 2 - size * .7f, 2, size * 1.4f);
        return page;
    }

    /// <summary>One toolbar icon in the middle of an empty window.</summary>
    private static Bitmap IconAt(int width, int height, string glyph, int size, bool dark, bool hover)
    {
        var page = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(page);
        g.Clear(dark ? Color.FromArgb(49, 51, 56) : Color.White);
        using var tint = new SolidBrush(dark ? Color.FromArgb(66, 69, 76) : Color.FromArgb(229, 229, 229));
        if (hover) g.FillRectangle(tint, width / 2 - size, height / 2 - size, 2 * size, 2 * size);
        using var font = new Font("Segoe MDL2 Assets", size, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(dark ? Color.FromArgb(181, 186, 193) : Color.FromArgb(95, 99, 104));
        using var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, font, ink, new RectangleF(width / 2 - 100, height / 2 - 100, 200, 200), middle);
        return page;
    }

    /// <summary>What <see cref="Capture"/> compares, with <paramref name="now"/> in place of the screen.</summary>
    private static Patch Now(Glimpse picture, PointD at, Bitmap now)
    {
        var piece = Patch.Around(picture, at);
        var from = Capture.Source(picture, piece);
        using var cut = now.Clone(new Rectangle((int)from.X, (int)from.Y, (int)from.Width, (int)from.Height), now.PixelFormat);
        return Capture.Compare(picture, piece, cut);
    }

    /// <summary>A drop-down that holds text itself, as the search box of a web page does.</summary>
    private sealed class WebBox : TextBox
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer(TextBox box) : TextBoxAutomationPeer(box)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ComboBox;
        }
    }

    private static T Named<T>(T control, string name) where T : Control { AutomationProperties.SetName(control, name); return control; }

    /// <summary>A list of so many chats on the left, in pieces, and on the right a chat above its box.</summary>
    /// <param name="late">The list takes longer to answer than the reader waits.</param>
    private static DockPanel Inbox(int chats, bool late = false)
    {
        var (page, list, talk, box) = (new DockPanel(), new StackPanel(), new StackPanel(), Named(new TextBox(), "Write a message"));
        for (var from = 0; from < chats; from += 100)
        {
            var part = new StackPanel();
            for (var i = from; i < Math.Min(chats, from + 100); i++) part.Children.Add(new TextBlock { Text = $"chat {i}", FontSize = 1, Height = 200.0 / chats });
            list.Children.Add(late ? new Late { Content = part } : new UserControl { Content = part });
        }
        foreach (var text in new[] { "Omar", "are you open", "make it 5", "ok" }) talk.Children.Add(new TextBlock { Text = text });
        var side = new GroupBox { Content = list, Width = 200 };
        DockPanel.SetDock(side, Dock.Left); DockPanel.SetDock(box, Dock.Bottom);
        foreach (var part in new System.Windows.UIElement[] { side, box, talk }) page.Children.Add(part);
        return page;
    }

    /// <summary>What it says when the reader knows where the message box is, and when it does not.</summary>
    private static (List<string> Chat, List<string> Plain) Both(Onyx.App.Screen screen, Front front) => (screen.Words(front, Box(screen, front)), screen.Words(front));
    private static RectD Box(Onyx.App.Screen screen, Front front) => screen.Scan(front, 5000)!.Targets.Single(t => t.Label == "Write a message").Rect;

    /// <summary>A part of a page that needs its time to say what is in it.</summary>
    private sealed class Late : UserControl
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        private sealed class Peer(UserControl it) : UserControlAutomationPeer(it)
        {
            protected override List<AutomationPeer> GetChildrenCore() { Thread.Sleep(Onyx.App.Screen.TransactionMs * 7 / 4); return base.GetChildrenCore(); }
        }
    }

    /// <summary>Reads real controls in a window that never shows.</summary>
    private static Task<List<string>> Controls() => Reads(() => new StackPanel
    {
        Children =
        {
            new CheckBox { Content = "on box", IsChecked = true }, new CheckBox { Content = "off box" },
            new RadioButton { Content = "radio on", IsChecked = true }, new RadioButton { Content = "radio off" },
            Named(new ComboBox { Items = { "a", "b" }, SelectedIndex = 0 }, "plain"), Named(new ComboBox { IsEditable = true, Items = { "a", "b" } }, "editable"),
            Named(new WebBox { Text = "written" }, "search page"),
            new ListBox { Items = { "one", "two" }, SelectedIndex = 1 },
            new TabControl { Items = { new TabItem { Header = "first" }, new TabItem { Header = "second" } } },
        },
    }, (screen, front) => (screen.Scan(front, 5000) ?? throw new Unexpected("the window could not be read")).Items.Select(i => $"{i.Target.Role} {i.Target.Label} {i.Target.Checked}").ToList());

    /// <summary>Reads a page through UI Automation as the app does, in a window that never shows.</summary>
    /// <param name="cold">Nobody has read the page before. WPF makes its parts for the first one who asks, and that takes a while.</param>
    private static async Task<T> Reads<T>(Func<System.Windows.UIElement> page, Func<Onyx.App.Screen, Front, T> read, bool cold = false)
    {
        var ready = new TaskCompletionSource<(nint Window, Dispatcher Ui)>();
        var thread = new Thread(() =>
        {
            const int popup = unchecked((int)0x80000000);
            using var window = new HwndSource(new HwndSourceParameters("Onyx check") { WindowStyle = popup, Width = 600, Height = 600 });
            window.RootVisual = page();
            ready.SetResult((window.Handle, Dispatcher.CurrentDispatcher));
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var (handle, ui) = await ready.Task;
        try
        {
            static void Make(AutomationPeer part) { foreach (var p in part.GetChildren() ?? new()) Make(p); }
            await ui.InvokeAsync(() => { if (!cold) Make(UIElementAutomationPeer.CreatePeerForElement((System.Windows.UIElement)HwndSource.FromHwnd(handle)!.RootVisual) ?? throw new Unexpected("the page has no parts")); }, DispatcherPriority.ApplicationIdle);
            return await Task.Run(() =>
            {
                using var screen = new Onyx.App.Screen();
                return read(screen, new Front(handle, Environment.ProcessId, Environment.ProcessId, "check.exe", "Check"));
            });
        }
        finally { ui.InvokeShutdown(); }
    }
}
