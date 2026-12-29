using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Panels nobody can read through, a failure that looks like one and can be tried again, hints that are true, and the last requests as a list.</summary>
internal sealed partial class UiChecks
{
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, int message, nint wParam, nint lParam);

    /// <summary>What of the overlay has a ground of its own, and the inner part of that ground on the screen. Its edge is left out: that is mixed with what lies beside it.</summary>
    private static List<(string Name, Geometry Shape)> Grounds(Overlay o, (bool Middle, bool Bar) up, Rect middle, Rect bar)
    {
        var all = new List<(string, Geometry)>();
        void Panel(string name, Rect at, CornerRadius corners) { at.Inflate(-3, -3); all.Add((name, Look.Cut(at, corners))); }
        if (up.Middle)
        {
            var ball = Rect.Offset(Place(o.Stage.Orb, o.Stage.Glass), middle.X, middle.Y);
            // The disc is dense that far, and fades out from there.
            var far = ball.Width / 2 * 1.33 / 1.42 - 2;
            all.Add(("the ball", new EllipseGeometry(new Point(ball.X + ball.Width / 2, ball.Y + ball.Height / 2), far, far)));
            var answer = All<Answer>(o.Stage.Content).Single();
            Panel("the bubble", Rect.Offset(answer.TransformToAncestor(o.Stage.Glass).TransformBounds(answer.Bubble), middle.X, middle.Y), new CornerRadius(26));
            if (o.Stage.Retry.Visibility == Visibility.Visible) Panel("its button", Rect.Offset(Place(o.Stage.Retry, o.Stage.Glass), middle.X, middle.Y), new CornerRadius(14));
        }
        if (up.Bar) Panel("the bar", Rect.Offset(Place(o.Bar.Edge, o.Bar.Glass), bar.X, bar.Y), new CornerRadius(26));
        return all;
    }

    private async Task Looks(Headless on, string pictures)
    {
        await on.Story("no letter of the page behind shows through the ball, the bubble or the bar, on black and on white, in every theme", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                var e = owner.Rig.Engine;
                foreach (var theirs in new[] { "", "#FFFAEF #3D3D3D #1C5E75 #903909", "#000000 #FFFFFF #8080FF #D6B4FD" })
                {
                    NewLook("dark");
                    Look.Motion = () => false;
                    if (theirs.Length > 0)
                    {
                        var own = new[] { "Window", "WindowText", "HotTrack", "Highlight" }.Zip(theirs.Split(' ').Select(System.Drawing.ColorTranslator.FromHtml)).ToDictionary(p => p.First, p => p.Second);
                        (Look.Contrast, Look.Theirs) = (() => true, name => own[name]);
                        Look.Reread();
                    }
                    var o = new Overlay();
                    long time = 0;
                    o.Clock = () => time;
                    void Solid(string name, string? open = null)
                    {
                        var (up, screen) = (o.Draw(e, open), Screens[1]);
                        var (middle, bar) = Lay(o, up, screen);
                        var grounds = Grounds(o, up, middle, bar);
                        Expect(grounds.Count > 0, name + ": nothing is shown");
                        foreach (var paper in new[] { Brushes.Black, Brushes.White })
                        {
                            var (page, plain) = (Pixels(Picture(o, up, screen, Page(paper), 1)), Pixels(Picture(o, up, screen, size => Fill(paper, size), 1)));
                            foreach (var (what, shape) in grounds)
                            {
                                var (at, seen, all) = (shape.Bounds, 0, 0);
                                for (var y = (int)at.Top + 1; y < at.Bottom; y++)
                                    for (var x = (int)at.Left + 1; x < at.Right; x++)
                                        if (shape.FillContains(new Point(x + 0.5, y + 0.5))) { all++; if (page[y * screen.Width + x] != plain[y * screen.Width + x]) seen++; }
                                Expect(all > 20 && seen == 0, $"{theirs} {name}, on {(paper == Brushes.White ? "white" : "black")}: the page shows through {what} in {seen} of {all} points");
                            }
                        }
                        time += 20_000;
                    }
                    e.BeginListening(); e.Hearing("Open Discord and tell Maiz that I am running late"); Solid("their own words"); e.EndListening(null);
                    e.Finish("It is 18 degrees in Istanbul, and dry until ten."); Solid("an answer", "Listening");
                    e.Finish("Discord did not open. Try again.", failed: true); Solid("a failure");
                    Solid("the small words of hands-free", "The microphone is used by another app"); Solid("the dot", "Listening");
                    e.Stop(); e.Lines = Jobs; Solid("four jobs", "Listening"); e.Lines = Array.Empty<JobLine>();
                }
            });
        });

        await on.Story("the bubble and the bar have the cut corners of the windows, and only the ball is round", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var (e, o) = (owner.Rig.Engine, new Overlay());
                var window = All<Cut>(new Plate(new Border())).First().CornerRadius;
                e.Finish("It is 18 degrees in Istanbul, and dry until ten."); e.Lines = Jobs;
                var up = o.Draw(e, "Listening");
                Lay(o, up, Screens[1]);
                foreach (var (name, sheet) in new (string, Sheet)[] { ("the middle", o.Stage), ("the bar", o.Bar) })
                {
                    var panel = All<Border>(sheet.Glass).Where(b => Seen(b) && b.Background is not null).MaxBy(b => b.ActualWidth * b.ActualHeight)!;
                    Expect(panel is Cut && panel.CornerRadius == window, $"{name} is a {panel.GetType().Name} with corners of {panel.CornerRadius}, the windows have {window}");
                    Expect(All<Border>(sheet.Glass).Where(b => Seen(b) && b.CornerRadius != default).All(b => b is Cut), name + " still has a round panel");
                }
                // The smallest ones keep a straight side: with the corners of a window they would be a diamond.
                e.Lines = Array.Empty<JobLine>(); e.Stop();
                foreach (var open in new[] { "Listening", "No microphone" })
                {
                    Lay(o, o.Draw(e, open), Screens[1]);
                    Expect(o.Bar.Edge.CornerRadius.TopLeft > 0 && o.Bar.Edge.CornerRadius.TopLeft <= o.Bar.Edge.ActualHeight * 0.3, $"“{open}”: corners of {o.Bar.Edge.CornerRadius.TopLeft} on {o.Bar.Edge.RenderSize}");
                }
            });
        });

        await on.Story("a failure has a sign in its bubble, and a button only when it can be tried again; both go along to the bar", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async e =>
            {
                var o = new Overlay();
                long time = 0;
                var did = His.None;
                (o.Clock, o.Did) = (() => time, _ => did);
                o.Follow(e);
                var shown = new List<(string, BitmapSource)>();
                void Check(string name, string where, bool sign, bool button, string? open = null)
                {
                    var up = o.Draw(e, open);
                    Expect(Where(up) == where, $"{name}: shown in “{Where(up)}”");
                    Sheet sheet = up.Middle ? o.Stage : o.Bar;
                    foreach (var screen in Screens) Stand($"{name}, {screen.Width} x {screen.Height}", o, up, screen);
                    foreach (var paper in new[] { Brushes.Black, Brushes.White }) shown.Add((name, Picture(o, up, Screens[0], Page(paper), 1.3, crop: true)));
                    var signs = All<Sign>(sheet.Glass).Where(s => Seen(s) && s.ActualWidth > 0).ToList();
                    Expect(signs.Count == (sign ? 1 : 0), $"{name}: {signs.Count} signs");
                    Expect(Says(sheet).Contains("Try again") == button && (sheet.Retry.Visibility == Visibility.Visible) == button, $"{name}: it says {string.Join(" | ", Says(sheet))}");
                    var words = Place(up.Middle ? o.Stage.Words : o.Bar.Words, sheet.Glass);
                    if (sign)
                    {
                        var (at, answer) = (Place(signs[0], sheet.Glass), All<Answer>(sheet.Glass).SingleOrDefault());
                        var ground = answer?.TransformToAncestor(sheet.Glass).TransformBounds(answer.Bubble) ?? Place(o.Bar.Edge, sheet.Glass);
                        Expect(ground.Contains(at) && at.Width >= 16 && !at.IntersectsWith(words), $"{name}: the sign at {at} is not beside the words {words} in {ground}");
                        var arabic = Sheet.Rtl((up.Middle ? o.Stage.Words : o.Bar.Words).Text);
                        Expect(at.Left > ground.Left + ground.Width / 2 == arabic, $"{name}: the sign stands at the end of the words");
                    }
                    if (button) Expect(!Place(sheet.Retry, sheet.Glass).IntersectsWith(words), $"{name}: the button lies on the words");
                }
                async Task Fails() { time += 60_000; did = His.None; e.Heard("this breaks"); while (e.Running) await Task.Delay(10); }
                e.Finish("The AI did not answer. Try again."); Check("the same words as a result", "m", false, false);
                await Fails(); Check("a request that failed", "m", true, true);
                Check("a request that failed, hands-free", "mb", true, true, "Listening");
                // The owner works on: all of it goes down, and is as good there.
                did = His.Click; Check("a failure in the bar", "b", true, true);
                Check("a failure in the bar, hands-free", "b", true, true, "Listening");
                time += 60_000; did = His.None;
                e.Finish("Discord did not open.", failed: true); Check("a failure of no request", "m", true, false);
                e.Finish("لم يفتح ديسكورد. حاول مرة أخرى.", failed: true); Check("an Arabic failure", "m", true, false);
                e.Finish(LongEnglish.TrimEnd('?') + ".", failed: true); Check("a long failure", "m", true, false);
                time += 60_000; e.Finish("It is three."); Check("a result after it", "m", false, false);
                // While another request runs its window stands where the button would be.
                await Fails();
                e.Lines = Jobs; e.Heard("which Ali"); Expect(e.Running, "nothing runs");
                o.Draw(e, null); Expect(o.Stage.Retry.Visibility != Visibility.Visible && o.Bar.Retry.Visibility != Visibility.Visible, "the button stays while a request runs");
                while (e.Running) await Task.Delay(10);
                e.Lines = Array.Empty<JobLine>(); e.Stop();
                Contact(shown, Path.Combine(pictures, "dark-failures.png"), 1);
                Contact(shown.Skip(2).Take(2).ToList(), Path.Combine(pictures, "dark-failure-again.png"), 1.5);
                Contact(shown.Skip(6).Take(2).ToList(), Path.Combine(pictures, "dark-failure-bar.png"), 1.5);

                // The largest text of Windows on the smallest screen, and two contrast themes.
                Look.TextSize = () => 2.25; Look.Reread();
                await Fails();
                var large = o.Draw(e, null);
                foreach (var screen in Screens) Stand($"the largest text, {screen.Width}", o, large, screen);
                Write(Picture(o, large, Screens[3], Wallpaper(), 1), Path.Combine(pictures, "large-failure-1366.png"));
                foreach (var (theme, theirs) in new[] { ("Desert", "#FFFAEF #3D3D3D #1C5E75 #903909"), ("Night-sky", "#000000 #FFFFFF #8080FF #D6B4FD") })
                {
                    var own = new[] { "Window", "WindowText", "HotTrack", "Highlight" }.Zip(theirs.Split(' ').Select(System.Drawing.ColorTranslator.FromHtml)).ToDictionary(p => p.First, p => p.Second);
                    (Look.Contrast, Look.Theirs, Look.TextSize) = (() => true, name => own[name], () => 1);
                    Look.Reread();
                    await Fails();
                    var up = o.Draw(e, "No microphone");
                    Stand(theme, o, up, Screens[0]);
                    foreach (var c in All<Border>(o.Stage.Glass).SelectMany(b => new[] { b.Background, b.BorderBrush }).Concat(Texts(o.Stage.Glass).Select(t => t.Foreground)).SelectMany(Stops).Where(c => c.A > 0))
                        Expect(own.Values.Any(w => (w.R, w.G, w.B) == (c.R, c.G, c.B)), $"{theme}: {c} is no colour of the theme");
                    Write(Picture(o, up, Screens[0], Wallpaper(), 1, crop: true), Path.Combine(pictures, theme + "-failure.png"));
                }
            });
        });

        await on.Story("“Try again” takes a click and nothing else: the app keeps the keyboard and every click beside it, and the request runs once more", () => DesktopChecks.OutOfSight(() =>
        {
            NewLook("dark");
            Look.Motion = () => true;
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            var (asked, fails) = (new List<string>(), true);
            var engine = new Engine(new Settings(), new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), _ => new ScriptedBrain(async t =>
            {
                asked.Add(t.Request);
                if (fails) throw new BrainError("The AI did not answer. Try again.");
                await Task.Delay(700);
                return "say \"The notes are there.\"\ndone";
            }).Brains());
            var o = new Overlay { Announce = _ => { } };
            engine.Changed += () => o.Show(engine, "Listening");
            var frame = new DispatcherFrame();
            Exception? failed = null;
            try
            {
                var screen = Capture.Displays()[0].Free;
                using var app = new System.Windows.Forms.Form { ShowInTaskbar = false, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Bounds = new((int)screen.X, (int)screen.Y, (int)screen.Width, (int)screen.Height) };
                var button = new System.Windows.Forms.Button { Dock = System.Windows.Forms.DockStyle.Fill, Text = "All of the app" };
                app.Controls.Add(button);
                app.Show(); app.Activate(); button.Focus();
                ui.BeginInvoke(async () =>
                {
                    try
                    {
                        await engine.StartAsync();
                        engine.Heard("bring up my notes");
                        for (var i = 0; i < 300 && o.Press is not { IsVisible: true }; i++) await Task.Delay(20);
                        Expect(o.Press is { IsVisible: true }, "there is no button: " + engine.Status);
                        await Task.Delay(300);
                        var press = new WindowInteropHelper(o.Press!).Handle;
                        const long want = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
                        var style = (long)Native.GetWindowLongPtr(press, Native.GWL_EXSTYLE);
                        Expect((style & want) == want && (style & Native.WS_EX_TRANSPARENT) == 0, $"its window has the style {style:X}");
                        Expect(GetWindowDisplayAffinity(press, out var kept) && kept == Native.WDA_EXCLUDEFROMCAPTURE, "it can be seen in pictures");
                        Expect(SendMessageW(press, 0x21, app.Handle, 0x02010001) == 3, "a click on it takes the focus");
                        Native.RECT at = Native.Rect(press), sheet = Native.Rect(new WindowInteropHelper(o.Stage).Handle);
                        // It lies on what is drawn, to the pixel.
                        var drawn = new Rect(o.Stage.Retry.PointToScreen(default), o.Stage.Retry.PointToScreen(new Point(o.Stage.Retry.ActualWidth, o.Stage.Retry.ActualHeight)));
                        Expect(Math.Abs(at.Left - drawn.Left) <= 1 && Math.Abs(at.Top - drawn.Top) <= 1 && Math.Abs(at.Right - drawn.Right) <= 1 && Math.Abs(at.Bottom - drawn.Bottom) <= 1, $"it stands at {at.Left},{at.Top} to {at.Right},{at.Bottom}, drawn is {drawn}");
                        var middle = new Native.POINT { X = (at.Left + at.Right) / 2, Y = (at.Top + at.Bottom) / 2 };
                        Expect(Native.WindowFromPoint(middle) == press, "a click on it goes through");
                        for (var x = sheet.Left + 5; x < sheet.Right; x += 23)
                            for (var y = sheet.Top + 5; y < sheet.Bottom; y += 17)
                                if (x < at.Left || x >= at.Right || y < at.Top || y >= at.Bottom)
                                    Expect(Native.WindowFromPoint(new Native.POINT { X = x, Y = y }) == button.Handle, $"at {x},{y}, beside the button at {at.Left},{at.Top}, a click does not reach the app");
                        var first = asked.Count;
                        fails = false;
                        var place = (nint)((middle.Y - at.Top) << 16 | (middle.X - at.Left));
                        foreach (var message in new[] { 0x0201, 0x0202 }) PostMessageW(press, message, message == 0x0201 ? 1 : 0, place);
                        for (var i = 0; i < 100 && !engine.Running; i++) await Task.Delay(5);
                        Expect(engine.Running, $"a click on it does nothing: {engine.Status}, {engine.Repeats}, asked {asked.Count}, over {((Button)o.Press!.Content).IsMouseOver}, {((FrameworkElement)o.Press.Content).RenderSize}");
                        // The second click of a double click must not land in the app.
                        Expect(Native.WindowFromPoint(middle) == press, "a second click goes to the app under it");
                        PostMessageW(press, 0x0201, 1, place);
                        await Task.Delay(350);
                        Expect(!Native.IsWindowVisible(press) && Native.WindowFromPoint(middle) == button.Handle, "the button stays while the request runs");
                        using (var desk = new RealDesk()) Expect(desk.Readable(app.Handle), "the app under it counts as covered");
                        while (engine.Running) await Task.Delay(20);
                        await Task.Delay(200);
                        Expect(o.Stage.Words.Text == "The notes are there." && !Native.IsWindowVisible(press), "the second try ended with " + o.Stage.Words.Text);
                        Expect(asked.Count == first + 1 && asked.All(a => a == "bring up my notes"), $"after {first} turns: {string.Join(" | ", asked)}");
                        Expect(GetFocus() == button.Handle && GetActiveWindow() == app.Handle, "the keyboard left the app");
                    }
                    catch (Exception e) { failed = e; }
                    finally { frame.Continue = false; }
                });
                Dispatcher.PushFrame(frame);
                if (failed is not null) throw new Unexpected(failed.ToString());
            }
            finally { engine.Shutdown(); o.Press?.Close(); o.Stage.Close(); o.Bar.Close(); ui.InvokeShutdown(); }
        }, wpf: true));

        await on.Story("the tray menu and Status say the same of the microphone: the state, why, what helps, and which one it is", async () =>
        {
            using var owner = await Owner.Start("dark", openMic: true);
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                static void Nothing() { }
                string[] Menu(MicState now, bool open, string? trouble = null) => Texts(new TrayMenu(new(null, now, trouble), open, Hears, false, Nothing, Nothing, Nothing, Nothing).Content).Where(t => Seen(t)).Select(t => t.Text).ToArray();
                string Says() => string.Join(" | ", Texts(Ready(owner).Content).Where(t => Seen(t)).Select(t => t.Text));
                foreach (var (facts, title, hint) in new[]
                {
                    (new MicFacts { OpenMic = true, Capturing = true, TalkKey = "right Ctrl" }, "Listening", "Just talk."),
                    (new MicFacts { Capturing = true, TalkKey = "right Ctrl" }, "Ready to hold", "Hold right Ctrl or the button and speak."),
                    (new MicFacts { OpenMic = true, Muted = true, TalkKey = "right Ctrl" }, "Muted", "Press Unmute"),
                    (new MicFacts { OpenMic = true, Fault = MicFault.Of(unchecked((int)0x8889000A)), TalkKey = "right Ctrl" }, "Mic unavailable", "Another program has taken the microphone"),
                    (new MicFacts { OpenMic = true, Trying = true, Fault = MicFault.None, TalkKey = "right Ctrl" }, "Reconnecting", "Trying again."),
                })
                {
                    var now = MicState.Of(facts);
                    var menu = Menu(now, facts.OpenMic);
                    Expect(menu.Contains(title) && menu.Any(t => t.Contains(hint)), $"{title}: the menu says {string.Join(" | ", menu)}");
                    owner.Settings.OpenMic = facts.OpenMic;
                    MicIs(owner.Main, now);
                    Expect(Says().Contains(title) && Says().Contains(hint), $"{title}: Status says {Says()}");
                    Expect(now.Live == (title is "Listening" or "Ready to hold"), $"{title}: live is {now.Live}");
                    Expect(All<Button>(Ready(owner).Content).Any(b => Seen(b) && AutomationName(b) == "Try again") == now.Retry, $"{title}: Try again");
                }
                Expect(!Menu(Hears(true), true, "The talk key does not work.").Any(t => t.Contains("Just talk")), "beside a fault it gives a hint that may not work");
            });
        });

        await on.Story("History says how long each request took", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var e = owner.Rig.Engine;
                var words = new[] { ("open Notepad", 0.64, "0.6 s"), ("ابعث رسالة إلى مايز وقل له أنا في الطريق", 7.2, "7.2 s"), ("fill the sheet", 125.0, "2.1 min") };
                foreach (var (w, s, _) in words) Remember(e, w, "Discord", s);
                var content = (FrameworkElement)Window(owner, "History").Content;
                Expect(All<Swipe>(content).Count() == words.Length, "History does not show the requests");
                foreach (var (w, _, took) in words) Expect(Texts(All<Swipe>(content).Single(s => Texts(s).Any(t => t.Text == w))).Any(t => t.Text.EndsWith(" · " + took, StringComparison.Ordinal)), $"“{w}” does not say that it took {took}");
                // Real ones have their time too.
                e.ClearHistory();
            });
            await owner.Rig.Say("open Notepad");
            await owner.Do(() => Expect(owner.Rig.Engine is var e && e.Took(e.History.Single().Done.Id) is > 0 and < 30, "the time of a request is not kept"));
        });

        await on.Story("History says where the requests are and how they go, and gives the date of those that are not from today", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var e = owner.Rig.Engine;
                foreach (var (words, ago) in new[] { ("fill the sheet", 400), ("ابعث رسالة إلى مايز وقل له أنا في الطريق", 9), ("what is the weather", 1), ("open Discord", 0) }) Remember(e, words, "Discord", ago: ago);
                var w = Window(owner, "History");
                var content = (FrameworkElement)w.Content;
                var size = Lay(content, Wide, High);
                var ground = Ground(owner);
                Save(content, size, Path.Combine(pictures, "History-days.png"), ground);
                Whole("History", content, size);
                Readable("History", content, ground, (0x00, 0xFF));
                var says = string.Join(" ", Texts(content).Where(t => Seen(t)).Select(t => t.Text));
                Expect(says.Contains("on this PC", StringComparison.Ordinal) && says.Contains("encrypted for your Windows account", StringComparison.Ordinal) && says.Contains("What you delete leaves the disk at once; Undo can bring it back until you leave these pages.", StringComparison.Ordinal) && !says.Contains("never on disk", StringComparison.Ordinal), says);
                foreach (var (at, done) in e.History)
                {
                    var line = All<Swipe>(content).Single(s => Texts(s).Any(t => t.Text == done.Said));
                    var texts = Texts(line).Select(t => t.Text).ToList();
                    var date = at.ToString(at.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy");
                    Expect(texts.Contains(at.ToString("t")), $"“{done.Said}” has no time: {string.Join(" | ", texts)}");
                    Expect(texts.Contains(date) == (at.Date != DateTime.Today), $"“{done.Said}” of {date}: {string.Join(" | ", texts)}");
                }
                Click(content, "Clear"); Again(content);
                Save(content, size, Path.Combine(pictures, "History-clear.png"), ground);
                Whole("History, the question", content, size);
                Readable("History, the question", content, ground, (0x00, 0xFF));
            });
        });

        await on.Story("with 200 requests History opens and scrolls as fast as with three, and all of them come", async () =>
        {
            using var owner = await Owner.Start("dark");
            async Task<double> Open(List<double> holds)
            {
                HudPages w = null!;
                var clock = Stopwatch.StartNew();
                await owner.Do(() => { clock.Restart(); w = Window(owner, "History"); Lay((FrameworkElement)w.Content, Wide, High); clock.Stop(); });
                var open = clock.Elapsed.TotalMilliseconds;
                // Between two frames nothing may hold the window for long, until every line is there.
                for (var wait = Stopwatch.StartNew(); ; await Task.Delay(1))
                {
                    var asked = Stopwatch.StartNew();
                    var there = await owner.Rig.Get(e => { Again(w.Content); return All<Swipe>(w.Content).Count() == e.History.Count; });
                    holds.Add(asked.Elapsed.TotalMilliseconds);
                    if (there) break;
                    Expect(wait.ElapsedMilliseconds < 10_000, "the lines never all come");
                }
                await owner.Do(() =>
                {
                    Same(owner.Rig.Engine.History.Reverse().Select(h => h.Done.Said), All<Swipe>(w.Content).Select(s => Texts(s).First(t => t.Text.StartsWith("request ", StringComparison.Ordinal)).Text), "the order of the lines");
                    var page = All<ScrollViewer>(w.Content).MaxBy(s => s.ExtentHeight)!;
                    for (var to = 0.0; to < page.ScrollableHeight; to += Math.Max(200, page.ScrollableHeight / 40)) { clock.Restart(); page.ScrollToVerticalOffset(to); Again(w.Content); holds.Add(clock.Elapsed.TotalMilliseconds); }
                });
                return open;
            }
            await owner.Do(() => { Look.Motion = () => false; for (var i = 0; i < 3; i++) Remember(owner.Rig.Engine, $"request {i}", "Discord"); });
            var (few, many, longest) = (new List<double>(), new List<double>(), new List<double>());
            for (var n = 0; n < 4; n++) few.Add(await Open(new()));
            await owner.Do(() => { for (var i = 3; i < 200; i++) Remember(owner.Rig.Engine, $"request {i}", "Discord", ago: 0); });
            for (var n = 0; n < 4; n++) { var holds = new List<double>(); many.Add(await Open(holds)); longest.Add(holds.Max()); }
            // Other programs of this PC can only make it slower, so the fastest of four tells what it needs.
            File.WriteAllText(Path.Combine(pictures, "History-200.txt"), $"opens in {few.Min():0} ms with 3 requests and {many.Min():0} ms with 200; the longest hold after that is {longest.Min():0} ms");
            Expect(many.Min() - few.Min() < 60, $"with 200 requests it opens {many.Min() - few.Min():0} ms later: {string.Join(", ", many.Select(m => $"{m:0}"))} against {string.Join(", ", few.Select(m => $"{m:0}"))}");
            Expect(longest.Min() < 60, $"the window stands still for {longest.Min():0} ms");
        });
    }
}
