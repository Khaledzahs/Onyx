using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.App.Native;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>The dashboard (<see cref="Deck"/>): its window is real and stands on a desktop that nobody sees. The camera stays off.</summary>
        internal sealed class DeckChecks : ICheck
        {
            public string Name => "deck";

            private static Deck Open(App app) { if (app.Main.Sight is null) Call(app.Main, "StartSight"); app.Main.OpenDeck(); return (Deck)Get(app.Main, "deck")!; }
            /// <summary>All that can be read, also what is drawn by hand.</summary>
            private static IEnumerable<string> Texts(object root) => All<TextBlock>(root).Select(t => t.Text).Concat(All<Drawn>(root).Select(t => t.Says));
            private static void Shoot(FrameworkElement content, string file, bool asLaid = false)
            {
                if (!asLaid) content.UpdateLayout();
                // DECK_SHOTS names a folder that keeps the pictures.
                if (Environment.GetEnvironmentVariable("DECK_SHOTS") is { Length: > 0 } keep) file = Path.Combine(keep, Path.GetFileName(file));
                Write(Draw(content.RenderSize, 1, content), file);
            }

            /// <summary>Lays it out as on a screen of this size. The next UpdateLayout gives it the size of the window again.</summary>
            private static void Lay(Deck deck, FrameworkElement content, double wide, double high)
            {
                deck.UpdateLayout();
                deck.Fit(wide, high);
                content.Measure(new Size(wide, high)); content.Arrange(new Rect(0, 0, wide, high));
                foreach (var h in All<Holo>(content).Where(Seen)) h.Move(5, null, 0);
                Expect(content.RenderSize == new Size(wide, high), $"laid out in {content.RenderSize}, not in {wide} x {high}");
            }

            private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            /// <summary>Words that are wider than their room, or that stand outside of the window or of the part that holds them.</summary>
            private static List<string> Cut(FrameworkElement content)
            {
                var wrong = new List<string>();
                foreach (var t in All<FrameworkElement>(content).Where(t => (t is TextBlock { Text.Length: > 0 } || t is Drawn { Says.Length: > 0 }) && Seen(t)))
                {
                    var name = t is TextBlock b ? b.Text : ((Drawn)t).Says;
                    var at = t.TransformToAncestor(content).TransformBounds(new Rect(t.RenderSize));
                    var rolls = false;
                    for (DependencyObject? up = t; up is not null && !rolls; up = VisualTreeHelper.GetParent(up)) rolls = up is ScrollContentPresenter;
                    if (rolls ? at.Right > content.ActualWidth + 1 || at.Left < -1 : at.Right > content.ActualWidth + 1 || at.Bottom > content.ActualHeight + 1 || at.Left < -1 || at.Top < -1) wrong.Add($"“{name}” at {at:0}");
                    // What a list scrolls is out of its room on purpose.
                    for (DependencyObject? up = t; up is not null && up != content && up is not ScrollContentPresenter; up = VisualTreeHelper.GetParent(up))
                    {
                        if (up is not FrameworkElement of || of is Holo || LayoutInformation.GetLayoutClip(of) is not { } room) continue;
                        var mine = t.TransformToAncestor(of) is var way && t == of ? new Rect(t.RenderSize) : way.TransformBounds(new Rect(t.RenderSize));
                        if (!System.Windows.Rect.Inflate(room.Bounds, 1, 1).Contains(mine)) { wrong.Add($"“{name}” is cut by its {of.GetType().Name}, {mine:0} in {room.Bounds:0}"); break; }
                    }
                }
                return wrong;
            }

            public async Task Run(Headless on, string folder)
            {
                await on.Story("the dashboard shows what was said, what runs and what comes, in the dark and in a contrast theme", () => Wired(new ScriptedBrain(t => t.Request.Contains("which") ? "ask \"Which Ali, Hassan or Reda?\"" : "say \"It is 18 degrees.\"\ndone"), async app =>
                {
                    app.Settings.OpenMic = false;
                    var deck = Open(app);
                    await app.Until(() => deck.InFront || deck.IsVisible, "the dashboard");
                    app.Engine.Heard("what is the weather");
                    await app.Until(() => app.Engine.History.Count == 1 && !app.Engine.Running, "the first request");
                    app.Engine.Heard("ابعث رسالة إلى مايز وقل له أنا في الطريق");
                    await app.Until(() => app.Engine.History.Count == 2 && !app.Engine.Running, "the second request");
                    var timed = (System.Collections.IList)Get(app.Engine, "timed")!;
                    timed.Add(new Engine.Reminder("Call the garage", DateTime.Today.AddDays(1).AddHours(9), false));
                    timed.Add(new Engine.Reminder("Good morning, here is the weather for a very long day that does not fit on this line", DateTime.Today.AddDays(1).AddHours(7.5), true));
                    Put(app.Main, "<Microphone>k__BackingField", Hears(false));
                    deck.Refresh();
                    var content = (FrameworkElement)deck.Content;
                    content.UpdateLayout();
                    var all = Texts(content).ToList();
                    foreach (var wanted in new[] { "what is the weather", "It is 18 degrees.", "tomorrow 09:00", "every day 07:30", "Call the garage", "Nothing is running.", "READY TO HOLD", "2 ASKED", "2 PLANNED", "IDLE", "AI READY", "CAMERA OFF", "STOP READY", "ESC INTERRUPT", "ONYX 0.", "HOLD TO TALK", "MUTE", "INTERRUPT", "RECORD TEST SESSION" })
                        Expect(all.Any(t => t.Contains(wanted)), $"“{wanted}” is not there: {string.Join(" | ", all)}");
                    await Task.Delay(1500);
                    Expect(Cut(content) is { Count: 0 }, "outside: " + string.Join("; ", Cut(content)));
                    Shoot(content, Path.Combine(folder, "deck.png"));
                    app.Engine.Heard("which one is it");
                    await app.Until(() => app.Engine.Question is not null, "the question");
                    deck.Refresh();
                    Expect(Texts(content).Contains("YOUR ANSWER") && Texts(content).Contains("Which Ali, Hassan or Reda?"), "the question is not there");
                    Shoot(content, Path.Combine(folder, "deck-asks.png"));
                    foreach (var b in All<Button>(content)) Expect(AutomationName(b).Length > 0, "a button without a name");
                    app.Main.Speaking = (true, "Which Ali, Hassan or Reda?");
                    deck.Refresh();
                    var pill = (Onyx.App.Cut)Get(deck, "pill")!;
                    Expect(Texts(pill).Contains("SPEAKING") && pill.BorderBrush == Look.Shade("Spark"), "it speaks and the light above says " + string.Join(" | ", Texts(pill)));
                    await Task.Delay(500);
                    Shoot(content, Path.Combine(folder, "deck-speaks.png"));
                    app.Main.Speaking = (false, "");
                    deck.Refresh();
                    var own = new Dictionary<string, string> { ["Window"] = "#000000", ["WindowText"] = "#FFFFFF", ["HotTrack"] = "#FFFF00", ["Highlight"] = "#1AEBFF", ["HighlightText"] = "#000000", ["GrayText"] = "#3FF23F", ["ControlText"] = "#FFFFFF", ["Control"] = "#000000" };
                    (Look.Contrast, Look.Theirs) = (() => true, name => own.TryGetValue(name, out var c) ? System.Drawing.ColorTranslator.FromHtml(c) : System.Drawing.Color.FromName(name));
                    Look.Reread();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    await Task.Delay(1200);
                    Expect(!ReferenceEquals(content, deck.Content), "a contrast theme did not reach it");
                    Shoot((FrameworkElement)deck.Content, Path.Combine(folder, "deck-contrast.png"));
                }));

                await on.Story("a minimised dashboard draws nothing, not even for a request, and a voice lesson goes on in it but not on the sphere", () => Wired(new ScriptedBrain(_ => "say \"It is 18 degrees.\"\ndone"), async app =>
                {
                    var deck = Open(app);
                    var holo = Get(deck, "holo")!;
                    var last = holo.GetType().GetField("last", Any)!;
                    // It has no time until a picture is made.
                    bool Draws() { last.SetValue(holo, double.NaN); deck.Refresh(); return !double.IsNaN((double)last.GetValue(holo)!); }
                    Look.Motion = () => false;
                    Call(deck, "Pace");
                    Expect((bool)Get(deck, "beatsOrShows")! && Draws(), "it makes no picture while it is open");
                    deck.Go("Settings");
                    app.Main.LearnVoice();
                    deck.WindowState = WindowState.Minimized;
                    await app.Until(() => !(bool)Get(deck, "beatsOrShows")!, "the end of the pictures of the camera");
                    Expect(app.Main.Learning is not null, "minimising ended the voice lesson");
                    Expect(!Draws(), "it draws the sphere while it is minimised");
                    deck.Bring();
                    await app.Until(() => (bool)Get(deck, "beatsOrShows")! && Draws(), "the pictures again");
                    deck.Go(null);
                    await app.Until(() => app.Main.Learning is null, "the end of the voice lesson");
                }));

                await on.Story("under a game that fills its screen the dashboard makes no pictures and measures nothing, and goes on after it", () => Wired(new ScriptedBrain(_ => "say \"It is 18 degrees.\"\ndone"), async app =>
                {
                    var deck = Open(app);
                    var (game, asked, measure, holo) = (false, 0, deck.Measure, Get(deck, "holo")!);
                    var last = holo.GetType().GetField("last", Any)!;
                    deck.Measure = () => { asked++; return measure(); };
                    bool Pictures() => ((Pacer)Get(deck, "beat")!).On;
                    bool Meter() => ((DispatcherTimer)Get(deck, "meter")!).IsEnabled;
                    bool Ball() => ((DispatcherTimer)Get(Get(app.Main, "pages")!, "beat")!).IsEnabled;
                    await app.Until(() => Pictures() && Meter() && asked > 0, "the pictures");
                    Put(app.Main, "locked", true);
                    await app.Until(() => !Pictures() && !Meter(), "the end of the pictures on a locked PC");
                    Put(app.Main, "locked", false);
                    await app.Until(() => Pictures() && Meter(), "the pictures after it");
                    // What fills the screen covers it, and what leaves the taskbar free or fills another screen does not.
                    var screen = Native.MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(deck).Handle, Native.MONITOR_DEFAULTTONEAREST);
                    var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
                    Expect(Native.GetMonitorInfoW(screen, ref info) && info.rcMonitor is var all && Hello.Fills(all, screen) && !Hello.Fills(all with { Bottom = all.Bottom - 48 }, screen)
                        && !Hello.Fills(all with { Left = all.Right, Right = 2 * all.Right - all.Left }, screen), "what covers it");
                    deck.Covered = () => game;
                    game = true;
                    await app.Until(() => !Pictures() && !Meter() && !(bool)Get(deck, "beatsOrShows")!, "the end of the pictures");
                    await Task.Delay(300);
                    asked = 0; last.SetValue(holo, double.NaN);
                    // Each step of a request comes by here.
                    deck.Refresh(); deck.Go("Settings");
                    await Task.Delay(1200);
                    Expect(!Ball(), "the orb of the page Status moves");
                    deck.Go(null);
                    await Task.Delay(2300);
                    Expect(asked == 0 && double.IsNaN((double)last.GetValue(holo)!) && !Pictures(), $"measured {asked} times, or it draws");
                    game = false;
                    await app.Until(() => Pictures() && Meter() && asked > 0 && (bool)Get(deck, "beatsOrShows")!, "the pictures again");
                    deck.Go("Settings");
                    await app.Until(Ball, "the orb of the page Status");
                }));
                await on.Story("the dashboard shows the values that the PC gives, on every size of screen, and nothing is cut", () => Wired(new ScriptedBrain(_ => "say \"It is 18 degrees.\"\ndone"), async app =>
                {
                    var deck = Open(app);
                    app.Settings.OpenMic = false; Put(app.Main, "<Microphone>k__BackingField", Hears(false)); deck.Refresh();
                    var load = new Load(0.42, 0.63, 0.07, 129, 58, 291);
                    deck.Measure = () => load;
                    var content = (FrameworkElement)deck.Content;
                    IEnumerable<string> Values() => All<Gauge>(content).Where(Seen).Select(g => g.Says);
                    await app.Until(() => Texts(content).Contains("291"), "the values");
                    Same(new[] { $"{0.42:P0}", $"{0.63:P0}", $"{0.07:P0}", "58°C" }, Values(), "the gauges");
                    foreach (var wanted in new[] { "129 KB/s", "Claude", SpeechSetup.Status.Active is null ? "SPEECH NOT WORKING" : "SPEECH READY" }) Expect(Texts(content).Contains(wanted), $"“{wanted}” is not there: {string.Join(" | ", Texts(content))}");
                    // A card that says nothing about its heat, and a line that is busy.
                    load = new Load(1, 0.63, null, 3000);
                    await app.Until(() => Texts(content).Contains("2.9 MB/s"), "the next values");
                    Same(new[] { $"{1:P0}", $"{0.63:P0}", "none" }, Values(), "the gauges without a heat");
                    app.Engine.Heard("what is the weather");
                    await app.Until(() => app.Engine.History.Count == 1 && !app.Engine.Running, "the request");
                    app.Settings.Rules.Clear();
                    app.Engine.Lines = Enumerable.Range(1, 6).Select(n => new JobLine($"Job {n} with a name that is a good deal longer than the names that they usually have here", n == 2 ? Doing.NeedsYou : Doing.Working, n == 2 ? "which Ali, Hassan or Reda" : "")).ToList();
                    load = new Load(0.42, 0.63, 0.07, 129, 58, 291);
                    var timed = (System.Collections.IList)Get(app.Engine, "timed")!;
                    for (var i = 0; i < 5; i++) timed.Add(new Engine.Reminder($"Reminder {i}, with more words than there is room for on a line of this column", DateTime.Today.AddDays(1).AddHours(9 + i), false));
                    deck.Refresh();
                    await app.Until(() => Values().Contains("58°C"), "the first values again");
                    Expect(Texts(content).Contains("And 3 more.") && Texts(content).Contains("6 RUNNING") && Texts(content).Contains("5 PLANNED"), "six jobs and five reminders: " + string.Join(" | ", Texts(content)));
                    // The letters of a new state still search for their place.
                    await Task.Delay(500);
                    foreach (var zoom in new[] { 1, 1.5, 2 })
                    {
                        if (zoom > 1)
                        {
                            Look.TextSize = () => zoom;
                            Look.Reread();
                            await app.Until(() => !ReferenceEquals(content, deck.Content), "the larger text");
                            content = (FrameworkElement)deck.Content;
                            await app.Until(() => All<Gauge>(content).Any(g => g.Says == "58°C"), "the values in larger text");
                            await Task.Delay(500);
                        }
                        // The size it opens with, the small ones it can be made, the work area of a small laptop, and whole screens.
                        foreach (var (wide, high) in new[] { (900, 632), (760, 560), (640, 480), (420, 340), (1200, 632), (1366, 720), (1920, 1080), (2560, 1440), (3440, 1440) })
                        {
                            Lay(deck, content, wide, high);
                            Shoot(content, Path.Combine(folder, $"deck-{wide}x{high}{(zoom > 1 ? $"-text{zoom * 100:0}" : "")}.png"), true);
                            Expect(Cut(content) is { Count: 0 }, $"{wide} x {high}, text {zoom}: " + string.Join("; ", Cut(content)));
                            // Whatever goes for lack of room, this never does, and nothing has to be scrolled for it.
                            foreach (var name in new[] { "Hold to talk", "Mute", "Interrupt", "Record test session", "Send", "Setup", "Controls" })
                            {
                                var b = Find<Button>(content, name);
                                var at = Place(b, content);
                                Expect(Seen(b) && at.Width > 10 && at.Height > 10 && at.Left >= 0 && at.Top >= 0 && at.Right <= wide + 1 && at.Bottom <= high + 1, $"{wide} x {high}, text {zoom}: {name} is at {at:0}");
                            }
                            Expect(Seen(All<ModePick>(content).Single()) && Seen(All<LevelBar>(content).Single()) && Seen((UIElement)Get(deck, "ask")!), $"{wide} x {high}: the choice, the level or the box is away");
                        }
                    }
                    Look.TextSize = () => 1;
                }));

                await on.Story("a page lies over the middle and what runs, its tab is lit, and Esc goes back only when nothing else wants it", () => Wired(new ScriptedBrain(_ => "wait 5\ndone"), async app =>
                {
                    var deck = Open(app);
                    var content = (FrameworkElement)deck.Content;
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    var field = new TextBox();
                    var page = new Grid { Background = Look.Shade("List"), Children = { field } };
                    void To(string? place) { Put(deck, "<Place>k__BackingField", place); deck.Lay(place is null ? null : page); }
                    bool Esc(UIElement at)
                    {
                        var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(deck)!, 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
                        at.RaiseEvent(e);
                        return e.Handled;
                    }
                    var beat = (Pacer)Get(deck, "beat")!;
                    Expect(beat.On, "the sphere does not move");
                    To("Mind");
                    Lay(deck, content, 900, 632);
                    Expect(page.ActualWidth >= 560 && page.ActualHeight >= 480, $"the page has {page.RenderSize}");
                    Expect(!Seen(All<Holo>(content).Single()) && !beat.On, "the sphere still moves behind the page");
                    foreach (var part in new[] { "COMMUNICATIONS", "COMMAND", "MUTE", "INTERRUPT" }) Expect(All<FrameworkElement>(content).Any(t => (t is TextBlock b ? b.Text : (t as Drawn)?.Says) == part && Seen(t)), part + " went with the sphere");
                    // What drops down over it takes the first Esc, also from a field.
                    Click(Find<Button>(content, "Setup"));
                    deck.UpdateLayout();
                    Find<Button>(content, "Mind, you are here"); Find<Button>(content, "Core");
                    var first = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(deck)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    field.RaiseEvent(first);
                    Expect(first.Handled && Get(deck, "open") is null && deck.Place == "Mind", "Esc did not close what dropped down, or it did more than that");
                    await Task.Delay(800);
                    Expect(!Esc(field) && deck.Place == "Mind", "Esc in a field left the page");
                    app.Engine.Heard("something long");
                    await app.Until(() => app.Engine.Running, "the request");
                    deck.Refresh();
                    Expect(!Esc(page) && deck.Place == "Mind", "Esc left the page while a request runs");
                    // As the keyboard hook has it: the request has ended when the window hears of the key.
                    app.Engine.Touched(true);
                    await app.Until(() => !app.Engine.Running, "Esc to stop it");
                    deck.Refresh();
                    Expect(!Esc(page) && deck.Place == "Mind", "the Esc that stopped a request left the page too");
                    await Task.Delay(800);
                    Expect(Esc(page) && deck.Place is null && Seen(All<Holo>(content).Single()) && beat.On, "Esc did not go back to the sphere");
                    Find<Button>(content, "Core, you are here");
                }));

                await on.Story("the transcript changes only where something is new, and stays where the owner reads", () => Wired(new ScriptedBrain(_ => "say \"It is 18 degrees, and it stays so for the whole of the day and the day after that.\"\ndone"), async app =>
                {
                    var deck = Open(app);
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    var said = (StackPanel)Get(deck, "transcript")!;
                    var scroll = (ScrollViewer)Get(deck, "said")!;
                    async Task Ask(int n) { app.Engine.Heard("question number " + n); await app.Until(() => app.Engine.History.Count == n && !app.Engine.Running, "request " + n); deck.Refresh(); deck.UpdateLayout(); }
                    await Ask(1); await Ask(2);
                    var first = said.Children[0];
                    await Ask(3);
                    Expect(said.Children.Count == 6 && ReferenceEquals(first, said.Children[0]), $"{said.Children.Count} parts, and the first is {(ReferenceEquals(first, said.Children[0]) ? "the same" : "another")}");
                    for (var n = 4; n <= 13; n++) await Ask(n);
                    Expect(said.Children.Count == 24 && Texts(said.Children[0]).Contains("question number 2") && Texts(said.Children[22]).Contains("question number 13"), "the oldest did not go: " + string.Join(" | ", Texts(said)));
                    Expect(scroll.ScrollableHeight > 0 && scroll.VerticalOffset >= scroll.ScrollableHeight - 1, "it does not show the newest");
                    scroll.ScrollToVerticalOffset(0); deck.UpdateLayout();
                    await Ask(14);
                    Expect(scroll.VerticalOffset < 1, "it ran away from who reads");
                }));

                await on.Story("the picture of the camera fills its frame, finer than what the models get, with the face and the sign on it", () => Wired(new ScriptedBrain(_ => "done"), async app =>
                {
                    var deck = Open(app);
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    var (sight, content) = (app.Main.Sight!, (FrameworkElement)deck.Content);
                    deck.Go("Sight");
                    content.UpdateLayout();
                    Expect(Texts(content).Contains("The camera is off."), "it does not say that the camera is off");
                    // No camera: only the mark that one runs.
                    Put(sight, "reader", System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(global::Windows.Media.Capture.Frames.MediaFrameReader)));
                    try
                    {
                        deck.Refresh();
                        Find<Button>(content, "Turn on the camera"); Find<Button>(content, "Learn my face");
                        Expect(Texts(content).Contains("CAMERA ON"), "the light below does not say that the camera is on");
                        var fine = new Onyx.App.Frame(new byte[1280 * 720 * 4], 1280, 720);
                        for (var y = 0; y < 720; y++) for (var x = 0; x < 1280; x++) { var at = (y * 1280 + x) * 4; (fine.Bgra[at], fine.Bgra[at + 1], fine.Bgra[at + 2]) = ((byte)(60 + y / 8), (byte)(40 + x / 16), (byte)(30 + (x + y) / 20)); }
                        byte[]? kept = null;
                        var seen = new Seeing(Sight.Small(fine, ref kept), new[] { (new RectD(230, 70, 150, 190), true) }, Enumerable.Range(0, 21).Select(i => new PointD(470 + i % 5 * 18, 280 - i * 7)).ToArray(), HandSign.Palm, fine);
                        await app.Until(() => { ((Action<Seeing>)Get(sight, "Saw")!)(seen); return Texts(content).Contains("OPEN PALM"); }, "the picture");
                        await Task.Delay(500);
                        content.UpdateLayout();
                        var (picture, marks) = ((Image)Get(deck, "picture")!, All<Marks>(content).Single());
                        Expect(picture.Source is System.Windows.Media.Imaging.BitmapSource { PixelWidth: 1280, PixelHeight: 720 }, "the picture shown is the one for the models");
                        Expect(picture.ActualWidth > 150 && Math.Abs(picture.ActualWidth / picture.ActualHeight - 16.0 / 9) < 0.03 && System.Windows.Rect.Inflate(Place(picture, content), 0.5, 0.5).Contains(Place(marks, content)), $"the picture is at {Place(picture, content)}, the marks at {Place(marks, content)}");
                        Expect(Cut(content) is { Count: 0 }, "outside: " + string.Join("; ", Cut(content)));
                        Shoot(content, Path.Combine(folder, "deck-camera.png"));
                        // As after another text size or contrast theme, which build the dashboard again while the camera goes on.
                        ((Action)typeof(Look).GetField("Changed", Any)!.GetValue(null)!)();
                        await app.Until(() => deck.Content != content, "the new dashboard");
                        content = (FrameworkElement)deck.Content;
                        await app.Until(() => { ((Action<Seeing>)Get(sight, "Saw")!)(seen); return Texts(content).Contains("OPEN PALM"); }, "the picture again");
                        Expect(((Image)Get(deck, "picture")!).Source is not null, "the picture stays empty");
                    }
                    finally { Put(sight, "reader", null); }
                    deck.Refresh();
                    Expect(((Image)Get(deck, "picture")!).Source is null && !Texts(content).Contains("OPEN PALM"), "the last picture stayed");
                }));

                await on.Story("the sphere moves about sixty times a second on any display, and there is one clock for it however often the window comes and goes", () => DesktopChecks.OutOfSight(() =>
                {
                    foreach (var hz in new[] { 60, 75, 100, 120, 144, 165, 239, 360 })
                    {
                        var times = new List<double>();
                        var pacer = new Pacer(times.Add);
                        // The times of a display tremble by a little.
                        for (var n = 0; n < hz * 4; n++) { pacer.Each(n / (double)hz + 0.0002 * (n % 3)); pacer.Each(n / (double)hz + 0.0002 * (n % 3)); }
                        var fps = times.Count / 4.0;
                        Expect(fps is >= 55 and <= 101, $"{fps} pictures a second at {hz} Hz");
                    }
                    var late = new List<double>();
                    var one = new Pacer(late.Add);
                    foreach (var at in new[] { 1, 1.0167, 1.0333, 1.2, 1.2167 }) one.Each(at);
                    Same(new[] { 1, 1.0167, 1.0333, 1.2, 1.2167 }, late, "after a late picture it goes on from the time it is, with nothing made up for");
                    var made = 0;
                    var many = new Pacer(_ => made++);
                    for (var n = 0; n < 50; n++) { many.On = true; many.On = true; many.On = false; }
                    many.On = true;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var frame = new DispatcherFrame();
                    new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Send, (t, _) => { ((DispatcherTimer)t!).Stop(); frame.Continue = false; }, Dispatcher.CurrentDispatcher);
                    Dispatcher.PushFrame(frame);
                    var was = made;
                    many.On = false;
                    Expect(was <= 101 * clock.Elapsed.TotalSeconds + 2, $"{was} pictures in {clock.Elapsed.TotalSeconds:0.0} s: it has more than one clock");
                    // Off is off: neither what still waited nor a clock from before moves anything.
                    frame.Continue = true;
                    new DispatcherTimer(TimeSpan.FromSeconds(0.3), DispatcherPriority.Send, (t, _) => { ((DispatcherTimer)t!).Stop(); frame.Continue = false; }, Dispatcher.CurrentDispatcher);
                    Dispatcher.PushFrame(frame);
                    Expect(made == was, $"{made - was} pictures after it was switched off");
                }, wpf: true));

                await on.Story("the window opens small in the middle, stays whole inside of the work area, and each screen keeps its own place", () => Wired(new ScriptedBrain(_ => "done"), async app =>
                {
                    static RECT Area(int left, int top, int wide, int high) => new() { Left = left, Top = top, Right = left + wide, Bottom = top + high };
                    static double[] Of(RECT r) => [r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top];
                    // A 4K screen at each scale, less the task bar.
                    foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
                        Same(new[] { Math.Floor((3840 - 900 * scale) / 2), Math.Floor((2088 - 670 * scale) / 2), 900 * scale, 670 * scale }.Select(v => Math.Round(v)), Of(Deck.At(Area(0, 0, 3840, 2088), scale, null)).Select(v => v), $"at {scale:P0}");
                    // A small laptop at 150 %: 853 x 480 units, less than it wants.
                    Same(new double[] { 0, 0, 1280, 672 }, Of(Deck.At(Area(0, 0, 1280, 672), 1.5, null)), "on a small laptop");
                    // On a screen at the left of the first one, and what was kept lies outside of it by now.
                    Same(new double[] { -1000, 380, 1000, 700 }, Of(Deck.At(Area(-1920, 0, 1920, 1080), 1, [5000, 5000, 1000, 700])), "kept outside of the screen");
                    Same(new double[] { -1820, 50, 800, 600 }, Of(Deck.At(Area(-1920, 0, 1920, 1080), 1, [100, 50, 800, 600])), "kept");
                    Same(Of(Deck.At(Area(0, 0, 1920, 1040), 1, null)), Of(Deck.At(Area(0, 0, 1920, 1040), 1, [double.NaN, 0, 1, 1])), "with nonsense in the settings");

                    var deck = Open(app);
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    Expect(deck is { WindowState: WindowState.Normal, WindowStyle: WindowStyle.SingleBorderWindow, ResizeMode: ResizeMode.CanResize, Full: false }, "it is no usual window");
                    var me = new System.Windows.Interop.WindowInteropHelper(deck).Handle;
                    var screen = System.Windows.Forms.Screen.FromHandle(me);
                    double[] Now() => Of(Native.Rect(me));
                    SetWindowPos(me, 0, screen.WorkingArea.Left + 60, screen.WorkingArea.Top + 40, 1100, 800, SWP_NOZORDER | SWP_NOACTIVATE);
                    await Task.Delay(100);
                    var stood = Now();
                    for (var n = 0; n < 3; n++)
                    {
                        deck.Fullscreen(true);
                        await Task.Delay(100);
                        Expect(deck is { Full: true, WindowStyle: WindowStyle.None } && Native.Rect(me).Bottom >= screen.Bounds.Bottom && Seen(Find<Button>(deck.Content, "Close")), "it does not fill the screen, or has no way out");
                        deck.Fullscreen(false);
                        await Task.Delay(100);
                        Same(stood, Now(), "back from the whole screen");
                    }
                    deck.WindowState = WindowState.Minimized; await Task.Delay(100);
                    app.Main.OpenDeck(); await Task.Delay(100);
                    Same(stood, Now(), "back from the task bar");
                    // Closed in full screen: the usual place is what counts.
                    deck.Fullscreen(true);
                    deck.Close();
                    Expect(Settings.Load().Places.Count == 1 && Settings.Load().Display == screen.DeviceName, "its place was not written down");
                    app.Main.OpenDeck();
                    deck = (Deck)Get(app.Main, "deck")!;
                    me = new System.Windows.Interop.WindowInteropHelper(deck).Handle;
                    Expect(!deck.Full && Now().Zip(stood).All(p => Math.Abs(p.First - p.Second) <= 1), $"opened again it stands at {string.Join(", ", Now())}, not at {string.Join(", ", stood)}");
                }));

                await on.Story("each state of the microphone and each place can be read in the size it opens with, on a screen of every scale", () => Wired(new ScriptedBrain(_ => "say \"It is 18 degrees, and it stays dry until the evening.\"\ndone"), async app =>
                {
                    app.Settings.OpenMic = false;
                    var deck = Open(app);
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    deck.Measure = () => new Load(0.23, 0.41, 0.07, 129, 46, 291);
                    app.Engine.Heard("what is the weather");
                    await app.Until(() => app.Engine.History.Count == 1 && !app.Engine.Running, "the request");
                    var content = (FrameworkElement)deck.Content;
                    void Shot(string name, double scale = 1)
                    {
                        Lay(deck, content, 900, 632);
                        Expect(Cut(content) is { Count: 0 }, name + ", outside: " + string.Join("; ", Cut(content)));
                        if (Environment.GetEnvironmentVariable("DECK_SHOTS") is { Length: > 0 } keep) Write(Draw(content.RenderSize, scale, content), Path.Combine(keep, name + ".png"));
                    }
                    var ok = new MicFacts { Capturing = true, TalkKey = "right Ctrl" };
                    var all = new (string Name, bool Open, MicFacts Facts, string Title, Brush Of)[]
                    {
                        ("ready", false, ok, "READY TO HOLD", Look.Shade("Live")),
                        ("listening", true, ok with { OpenMic = true }, "LISTENING", Look.Shade("Live")),
                        ("hearing", true, ok with { OpenMic = true, Voice = true }, "HEARING SPEECH", Look.Shade("Live")),
                        ("ignored", true, ok with { OpenMic = true, Ignored = ("That did not sound like your voice.", "Say it again, or turn off Only my voice.") }, "LISTENING", Look.Shade("Live")),
                        ("call", true, ok with { OpenMic = true, Call = true }, "LISTENING", Look.Shade("Live")),
                        ("muted", true, ok with { OpenMic = true, Muted = true }, "MUTED", Look.Warn),
                        ("reconnecting", true, ok with { OpenMic = true, Capturing = false, Fault = "The microphone was unplugged.", Trying = true }, "RECONNECTING", Look.Warn),
                        ("error", true, ok with { OpenMic = true, Capturing = false, Fault = MicFault.Of(unchecked((int)0x80070005)) }, "MIC UNAVAILABLE", Look.Shade("Halt")),
                    };
                    foreach (var (name, open, facts, title, of) in all)
                    {
                        app.Settings.OpenMic = open; app.Settings.Muted = facts.Muted;
                        Put(app.Main, "<Microphone>k__BackingField", MicState.Of(facts));
                        deck.Refresh();
                        await Task.Delay(450);
                        var says = (Caps)Get(deck, "micSays")!;
                        Expect(says.Text == title && ((SolidColorBrush)says.Foreground).Color == ((SolidColorBrush)of).Color, $"{name}: it says {says.Text} in {says.Foreground}");
                        Expect(((TextBlock)Get(deck, "why")!).Text == app.Main.Microphone.Why && Seen((UIElement)Get(deck, "retry")!) == (name == "error"), name + ": the reason or the way out is missing");
                        Expect(((Caps)Get(deck, "pillSays")!).Text == title || name is "ready", $"{name}: the light above says {((Caps)Get(deck, "pillSays")!).Text}");
                        Shot("state-" + name);
                    }
                    app.Settings.Muted = false; app.Settings.OpenMic = true;
                    Put(app.Main, "<Microphone>k__BackingField", MicState.Of(ok with { OpenMic = true }));
                    deck.Refresh(); await Task.Delay(450);
                    foreach (var scale in new[] { 1, 1.25, 1.5, 2 }) Shot($"scale-{scale * 100:0}", scale);
                    foreach (var place in new[] { "Mind", "Mega", "Memory", "Sight", "Settings" })
                    {
                        deck.Go(place);
                        await Task.Delay(300);
                        deck.UpdateLayout();
                        Shot("place-" + place.ToLowerInvariant());
                    }
                    foreach (var tab in new[] { "Audio", "Keys", "Recordings" }) { app.Main.OpenPage(tab); await Task.Delay(300); deck.UpdateLayout(); Shot("place-" + tab.ToLowerInvariant()); }
                }));

                await on.Story("what drops down has every place and switch by name, takes the keyboard and gives it back, and holds nothing that was left out on purpose", () => Wired(new ScriptedBrain(_ => "done"), async app =>
                {
                    var deck = Open(app);
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    var content = (FrameworkElement)deck.Content;
                    var found = new List<string>();
                    // The longest words that the lines can hold.
                    Put(app.Main, "typeCombo", Desktop.TypeCombos.MaxBy(c => c.Name.Length)!);
                    app.Settings.Notices = false;
                    foreach (var (opener, file) in new[] { ("Setup", "deck-setup.png"), ("Controls", "deck-controls.png"), ("Record test session", "deck-consent.png") })
                    {
                        Click(Find<Button>(content, opener));
                        Lay(deck, content, 900, 632);
                        await Task.Delay(300);
                        Expect(Cut(content) is { Count: 0 }, opener + ", outside: " + string.Join("; ", Cut(content)));
                        Shoot(content, Path.Combine(folder, file), true);
                        found.AddRange(Texts(content).Concat(All<ButtonBase>(content).Select(AutomationName)));
                        deck.Refresh();
                    }
                    foreach (var name in new[] { "Core, you are here", "Mind", "Mega", "Memory", "Sight", "Settings", "Recordings", "Full screen", "Camera: off", "Recordings folder", "Start recording", "Cancel recording", "Also record between holds" })
                        Expect(found.Contains(name), $"“{name}” is not there: " + string.Join(" | ", found.Distinct()));
                    foreach (var no in new[] { "remote", "phone", "pair", "report a problem", "suggest", "invite", "cloud", "desktop shortcut" })
                        Expect(!found.Any(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"\b" + no, System.Text.RegularExpressions.RegexOptions.IgnoreCase)), $"it offers “{no}”");
                    Expect(app.Main.Test is null, "it records before anybody agreed");
                    Click(Find<Button>(content, "Cancel recording"));
                    Expect(app.Main.Test is null && Get(deck, "open") is null, "Cancel did something else");
                    // A switch says what it is, and does it.
                    Click(Find<Button>(content, "Setup"));
                    var was = app.Settings.Notices;
                    Click(Find<Button>(content, "New notifications: " + (was ? "on" : "off")));
                    Expect(app.Settings.Notices != was && Settings.Load().Notices != was, "the switch was not kept");
                    Find<Button>(content, "New notifications: " + (was ? "off" : "on"));
                }));

                await on.Story("the buttons of the dashboard do what they say, and its words are not said twice", () => Wired(new ScriptedBrain(t => t.Request.Contains("long") ? "wait 5\ndone" : "say \"It is 18 degrees.\"\ndone"), async app =>
                {
                    var deck = Open(app);
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    object Root() => deck.Content;
                    deck.UpdateLayout();
                    void Press(string name) => Find<Button>(Root(), name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    void To(string place) { Press("Setup"); deck.UpdateLayout(); Press(All<Button>(Root()).Select(AutomationName).First(n => n.Split(',')[0] == place)); }
                    foreach (var place in new[] { "Mind", "Mega", "Memory", "Settings" })
                    {
                        To(place);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        var pages = (HudPages)Get(app.Main, "pages")!;
                        Expect(deck.Place == place && pages.IsVisible && System.Windows.Window.GetWindow(pages) == deck && At(pages.Content).Split(", ")[0] == place, place + " did not open in the console");
                    }
                    To("Sight"); Expect(deck.Place == "Sight", "Sight did not open");
                    To("Core"); Expect(deck.Place is null, "Core did not bring the sphere back");
                    // In front it says all itself.
                    app.Overlay.Elsewhere = () => true;
                    var box = All<TextBox>(Root()).Single();
                    box.Text = "what is the weather";
                    Press("Send");
                    await app.Until(() => app.Brain.Turns.Count == 1 && !app.Engine.Running, "the typed request");
                    Expect(box.Text.Length == 0 && app.Middle.Length == 0, $"the box holds “{box.Text}”, the middle “{app.Middle}”");
                    app.Overlay.Elsewhere = () => false;
                    app.Engine.Heard("what is the weather now");
                    await app.Until(() => app.Middle.Contains("18 degrees"), "the words in the middle, with another app in front");
                    foreach (var (name, open) in new[] { ("Open Mic", true), ("Push to Talk", false), ("Open Mic", true) })
                    {
                        Find<RadioButton>(Root(), name).IsChecked = true;
                        Expect(app.Settings.OpenMic == open && Settings.Load().OpenMic == open, name + " was chosen and not kept");
                        Expect(Seen(Find<Button>(Root(), "Hold to talk")) != open, "the button to hold is there in the wrong mode");
                    }
                    Press("Mute");
                    Expect(app.Settings is { Muted: true, OpenMic: true } && AutomationName((Button)Get(deck, "mute")!) == "Unmute", "mute did not mute, or it changed the mode");
                    Press("Unmute");
                    Expect(app.Settings is { Muted: false, OpenMic: true }, "it stayed muted, or the mode changed");
                    app.Engine.Heard("something long");
                    await app.Until(() => app.Engine.Running, "the long request");
                    Press("Interrupt");
                    await app.Until(() => !app.Engine.Running, "the stop");
                    var middle = (TextBlock)Get(deck, "words")!;
                    await app.Until(() => middle.Text == "Stopped", "the word that it stopped");
                    await app.Until(() => middle.Text == app.Main.Microphone.Why, "the usual words after it");
                    deck.WindowState = WindowState.Minimized;
                    Expect(!deck.InFront, "it says it is in front while it is minimised");
                    app.Main.OpenDeck();
                    Expect(deck.WindowState == WindowState.Normal, "it did not come back as a usual window");
                    deck.Close();
                    Expect(Get(app.Main, "deck") is null, "it is still known after the end");
                    app.Main.OpenDeck();
                    Expect(Get(app.Main, "deck") is Deck { IsVisible: true }, "it did not open again");
                }));

                await on.Story("a sign of the hand does its one thing: palm stops, thumb answers, fist switches, a finger moves, a pinch presses and lets go", () => Wired(new ScriptedBrain(t => t.Request.Contains("which") ? "ask \"Shall I?\"" : t.Request.Contains("long") ? "wait 5\ndone" : "say \"Fine.\"\ndone"), async app =>
                {
                    void Show(HandSign sign, double x = 0.5, double y = 0.5) => Call(app.Main, "Signed", sign, new PointD(x, y));
                    var sent = new List<INPUT>();
                    Input.Out = inputs => { sent.AddRange(inputs); return (uint)inputs.Length; };
                    int With(uint flag) => sent.Count(i => i.type == INPUT_MOUSE && (i.u.mi.dwFlags & flag) != 0);
                    app.Engine.Heard("something long");
                    await app.Until(() => app.Engine.Running, "the request");
                    Show(HandSign.Palm);
                    await app.Until(() => !app.Engine.Running, "the palm to stop it");
                    // No question is open, so a thumb means nothing.
                    var turns = app.Brain.Turns.Count;
                    Show(HandSign.Thumb);
                    await Task.Delay(200);
                    Expect(app.Brain.Turns.Count == turns, "a thumb with no question asked the AI");
                    app.Engine.Heard("which one");
                    await app.Until(() => app.Engine.Question is not null, "the question");
                    Show(HandSign.Thumb);
                    await app.Until(() => app.Brain.Turns.Count > turns + 1 && !app.Engine.Running, "the thumb to answer");
                    Expect(app.Brain.Turns[^1].Request.Contains("yes", StringComparison.OrdinalIgnoreCase), "answered: " + app.Brain.Turns[^1].Request);
                    var was = app.Settings.OpenMic;
                    // The camera alone gives the hand neither the mouse nor the microphone: one at rest beside the face makes these signs too.
                    sent.Clear();
                    foreach (var sign in new[] { HandSign.Fist, HandSign.Point, HandSign.Pinch, HandSign.Two }) { Show(sign, 0.4, 0.4); Show(sign, 0.6, 0.6); }
                    Expect(app.Settings.OpenMic == was && sent.Count == 0, $"a hand nobody asked for did something: {sent.Count} inputs");
                    app.Settings.HandMouse = true;
                    Show(HandSign.Fist);
                    Expect(app.Settings.OpenMic != was, "the fist did nothing");
                    sent.Clear();
                    Show(HandSign.Point, 0.5); Show(HandSign.Point, 0.501); Expect(With(MOUSEEVENTF_MOVE) == 0, "a tremble moved the pointer");
                    Show(HandSign.Point, 0.55); Expect(With(MOUSEEVENTF_MOVE) > 0, "the finger moved nothing");
                    sent.Clear();
                    Show(HandSign.Pinch); Show(HandSign.Pinch, 0.51); Expect(With(MOUSEEVENTF_LEFTDOWN) == 1 && With(MOUSEEVENTF_LEFTUP) == 0, "the pinch did not press once");

                    // One picture without the hand drops nothing; with none any more the button must not stay down.
                    Show(HandSign.None); Show(HandSign.Pinch, 0.51); Expect(With(MOUSEEVENTF_LEFTUP) == 0 && With(MOUSEEVENTF_LEFTDOWN) == 1, "one lost picture dropped it");
                    await app.Until(() => With(MOUSEEVENTF_LEFTUP) == 1, "the button to come up", 1);
                    sent.Clear();
                    Show(HandSign.Two); Show(HandSign.Two, 0.5, 0.45); Expect(With(MOUSEEVENTF_WHEEL) == 1 && With(MOUSEEVENTF_LEFTDOWN) == 0, "two fingers did not scroll");
                }));

                await on.Story("a control that another process shows inside the window in front is one of that app, and one in another window is not", () => DesktopChecks.OutOfSight(() =>
                {
                    using var form = new System.Windows.Forms.Form(); using var other = new System.Windows.Forms.Form();
                    var (mine, theirs) = (new System.Windows.Forms.TextBox { Text = "a" }, new System.Windows.Forms.TextBox { Text = "b" });
                    form.Controls.Add(mine); other.Controls.Add(theirs);
                    form.Show(); other.Show();
                    using var screen = new Onyx.App.Screen(); using var automation = new FlaUI.UIA3.UIA3Automation();
                    // Neither number is that of this process, as WhatsApp is not the one of the page in it.
                    var front = new Front(form.Handle, 1, 1, "whatsapp.root.exe", "WhatsApp");
                    bool In(nint window, Front f) => (bool)Call(screen, "Within", automation.FromHandle(window), f)!;
                    Expect(In(mine.Handle, front), "the box in the window counts as another app's");
                    Expect(!In(theirs.Handle, front), "a box in another window counts as this app's");
                    Expect(!In(mine.Handle, front with { Hwnd = 0 }), "with no window in front a box belongs to it");
                    Expect(In(theirs.Handle, front with { Pid = Environment.ProcessId }), "the app's own process does not count");
                }, wpf: true));
            }
        }
    }
}
