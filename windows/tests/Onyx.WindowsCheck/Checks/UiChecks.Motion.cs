using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What moves in the windows, and the way of the keyboard through them.</summary>
internal sealed partial class UiChecks
{
    private static async Task Motions(Headless on)
    {
        await on.Story("every movement goes somewhere and ends where it should, and without movement it is there at once", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async _ =>
            {
                static T Laid<T>(T e) where T : FrameworkElement { Lay(e, 700); return e; }
                static Swipe Row() => new(new TextBlock { Text = "a line" }, new Button { Content = "Copy" }, 14);
                // What moves, what of it, and where it ends.
                var all = new (string Name, Func<(DependencyObject At, DependencyProperty What)> Act, double End)[]
                {
                    ("a page that comes in", () => { var e = Laid(new Border()); Look.Come(e); return (e.RenderTransform, TranslateTransform.XProperty); }, 0),
                    ("its light", () => { var e = Laid(new Border()); Look.Come(e); return (e, UIElement.OpacityProperty); }, 1),
                    ("something that folds away", () => { var e = Laid(new Border { Child = new TextBlock { Text = "a line" } }); Look.Fold(e, false, () => { }); return (e, FrameworkElement.HeightProperty); }, 0),
                    ("a name that folds away", () => { var e = Laid(new Border { Child = new TextBlock { Text = "a name" } }); Look.Fold(e, true, () => { }); return (e, FrameworkElement.WidthProperty); }, 0),
                    ("a heading", () => (new Caps("VOICE", 27), Caps.FoundProperty), 1),
                    ("a counter", () => (Laid(new Odometer(40, 3, 1) { Value = 12.34 }), Odometer.ShownProperty), 12.3),
                    ("the circle of what was saved", () => { var e = Laid(new Saved()); e.Draw(); return (e, Saved.DoneProperty); }, 1),
                    ("the ink", () => { var e = Laid(new Ink()); e.Run(new Point(3, 3)); return (e, Ink.SpreadProperty); }, 1),
                    ("a line that slides", () => { var e = Laid(Row()); e.Slide(true); return (e.Children[0].RenderTransform, TranslateTransform.XProperty); }, -14),
                    ("what comes in behind it", () => { var e = Laid(Row()); e.Slide(true); return (e.Children[1].RenderTransform, ScaleTransform.ScaleXProperty); }, 1),
                };
                foreach (var moves in new[] { true, false })
                {
                    Look.Motion = () => moves;
                    foreach (var (name, act, end) in all)
                    {
                        var (at, what) = act();
                        Expect((double)((IAnimatable)at).GetAnimationBaseValue(what) == end, $"{name}: it does not have its end from the start, but {((IAnimatable)at).GetAnimationBaseValue(what)}");
                        Expect(((IAnimatable)at).HasAnimatedProperties == moves, moves ? $"{name}: it does not move" : $"{name}: it moves though animations are off");
                        if (!moves) { Expect((double)at.GetValue(what) == end, $"{name}: it stands at {at.GetValue(what)}, not {end}"); continue; }
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        var between = false;
                        while ((!between || (double)at.GetValue(what) != end) && clock.ElapsedMilliseconds < 3000) { between |= (double)at.GetValue(what) != end; await Task.Delay(10); }
                        Expect(between, $"{name}: it never stood anywhere else than at its end");
                        Expect(clock.ElapsedMilliseconds < 1600 && (double)at.GetValue(what) == end, $"{name}: after {clock.ElapsedMilliseconds} ms it is at {at.GetValue(what)}, not {end}");
                    }
                }
            });
        });

        await on.Story("a heading says its final words at once and stops searching in time, a counter that rolled looks like one that never did", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async _ =>
            {
                static int[] Look1(FrameworkElement e) { e.InvalidateVisual(); var size = Lay(e, 300); return Pixels(Draw(size, e)); }
                Expect(Caps.Seconds <= 0.35, $"a heading searches for {Caps.Seconds} s");
                var caps = new Caps("CORE", 27);
                var wide = Lay(caps, 300);
                var first = Look1(caps);
                caps.Text = "MEMORY";
                Expect(AutomationName(caps) == "MEMORY", "a screen reader hears " + AutomationName(caps));
                await Task.Delay(60);
                var searching = Look1(caps);
                var count = new Odometer(42, 3, 0) { Value = 109 };
                Look1(count);
                count.Value = 110;
                Expect(AutomationName(count) == "110", "a screen reader hears " + AutomationName(count));
                await Task.Delay(900);
                var (stands, rolled) = (Look1(caps), Look1(count));
                Look.Motion = () => false;
                Expect(!searching.SequenceEqual(stands), "the letters never searched");
                Expect(stands.SequenceEqual(Look1(new Caps("MEMORY", 27))), "the heading does not end as its words");
                Expect(rolled.SequenceEqual(Look1(new Odometer(42, 3, 0) { Value = 110 })), "the counter rolled to something else");
                Expect(!rolled.SequenceEqual(Look1(new Odometer(42, 3, 0) { Value = 119 })), "a counter shows the same for every number");
                // Over the edge of its wheels it stays at the most it can show.
                Expect(new Odometer(42, 3, 0) { Value = 4000 }.Says == "999" && new Odometer(42, 3, 1) { Value = 250 }.Says == "99.9", "a counter overflows");
            });
        });

        await on.Story("in the pages: choosing Open Mic spreads the ink, and what is removed folds away before it goes", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async e =>
            {
                // Without it the switch reaches no microphone.
                Expect(typeof(Main).GetField("hands", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner.Main) is null, "this check would open the real microphone");
                var w = Window(owner, "Status");
                var ink = All<Ink>(w.Content).Single();
                Choose(w.Content, "Open Mic");
                await Task.Delay(100);
                Expect(ink.Spread < 1, "no ink for Open Mic");
                Expect(Settings.Load().OpenMic, "Open Mic was not saved");
                await Task.Delay(1300);
                Expect(ink.Spread == 1, "the ink stays");
                Choose(w.Content, "Push to Talk");
                await Task.Delay(100);
                Expect(ink.Spread == 1, "ink for Push to Talk");
                // From the tray: the window is told and shows it, and nothing runs over it.
                owner.Main.SetOpenMic(true); w.Refresh();
                await Task.Delay(100);
                Expect(Find<RadioButton>(w.Content, "Open Mic").IsChecked == true && ink.Spread == 1, "the choice does not follow the tray, or the ink runs for it");
                owner.Main.SetOpenMic(false); w.Refresh();

                To(w.Content, "Names");
                var chip = All<Border>(w.Content).Last(c => All<Button>(c).Count() == 2 && All<TextBlock>(c).Any(t => t.Text == "Khaled"));
                var before = chip.ActualHeight;
                Click(w.Content, "Delete: Khaled");
                w.Refresh();
                Expect(chip.HasAnimatedProperties && !chip.IsHitTestVisible && All<Button>(w.Content).Any(b => AutomationName(b) == "Delete: Khaled"), "a removed name does not fold");
                await Task.Delay(120); Again(w.Content);
                Expect(chip.ActualHeight > 0 && chip.ActualHeight < before, $"it is {chip.ActualHeight} high on its way, from {before}");
                await Task.Delay(700); Again(w.Content);
                Expect(!All<Button>(w.Content).Any(b => AutomationName(b) == "Delete: Khaled"), "it never goes");

                Remember(e, "open Notepad", "Notepad"); Remember(e, "open Discord", "Discord");
                w.Refresh();
                To(w.Content, "History");
                Click(w.Content, "Delete: open Notepad");
                w.Refresh(); Again(w.Content);
                Expect(All<Swipe>(w.Content).Count() == 2, "a removed request is gone at once");
                await Task.Delay(700); Again(w.Content);
                Expect(All<Swipe>(w.Content).Count() == 1 && Texts(w.Content).Any(t => t.Text == "open Discord"), "a removed request never goes, or the wrong one does");
            });
        });

        await on.Story("the keyboard reaches everything on every page, sees where it is, the header opens each place, and the arrows go through the tabs and the cards", () => DesktopChecks.OutOfSight(() =>
        {
            var send = Input.Out;
            Input.Out = inputs => (uint)inputs.Length;
            NewLook("dark");
            Look.Motion = () => false;
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            var settings = new Settings { Words = ["Maiz", "Khaled"], Welcomed = true };
            settings.Save();
            var engine = new Engine(settings, new FakeDesk(new FakeWindow("Notepad", "notepad.exe")), _ => new ScriptedBrain(_ => "done").Brains());
            foreach (var words in new[] { "open Notepad", "open Discord" }) Remember(engine, words, "Notepad");
            var speech = new Speech();
            var main = Owner.Made(engine, settings, speech);
            Deck deck = null!;
            HudPages w = null!;
            try
            {
                // In the real console, as the owner opens it.
                object? Of(string field) => typeof(Main).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main);
                main.OpenPage("Mind");
                (deck, w) = ((Deck)Of("deck")!, (HudPages)Of("pages")!);
                // The places drop down behind the gear. The one that shows says so after its name.
                Button Header(string name)
                {
                    if (typeof(Deck).GetField("open", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(deck) is null) { Find<Button>(deck.Content, "Setup").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Settle(); }
                    return All<Button>(deck.Content).Single(b => AutomationName(b).Split(',')[0] == name);
                }
                void Settle() => ui.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                void Press(Key key)
                {
                    var at = (UIElement)Keyboard.FocusedElement;
                    foreach (var way in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                    {
                        var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(at)!, 0, key) { RoutedEvent = way };
                        at.RaiseEvent(e);
                        if (e.Handled) break;
                    }
                    Settle();
                }
                Settle();
                Expect(w.IsVisible && deck.Place == "Mind" && w.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)), "the pages do not take the keyboard");
                Expect(System.Windows.Application.Current is null || System.Windows.Application.Current.Windows.OfType<Window>().Count(o => o.IsVisible) == 1, "a place opens a window of its own");
                string At() => Keyboard.FocusedElement is RadioButton { IsChecked: true } chosen ? AutomationName(chosen) : "something else";
                for (var n = 0; n < Leaves.Length; n++)
                {
                    var (place, page) = Leaves[n];
                    // Enter on its name in the header goes to a place, and Right to the next tab of it.
                    if (n == 0 || Leaves[n - 1].Place != place)
                    {
                        Header(place).Focus();
                        Press(Key.Enter);
                        Expect(deck.Place == place && w.IsVisible && UiChecks.At(w.Content).Split(", ")[0] == place, $"Enter does not go to {place}, but to {UiChecks.At(w.Content)}");
                        if (place != page) Find<RadioButton>(w, page).Focus(); else w.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                    }
                    else Press(Key.Right);
                    Expect(place == page || At() == page, $"the arrow does not go to {page}, but to {At()}");
                    var want = All<Control>(w.Content).Where(c => c.IsVisible && c.IsEnabled && c.Focusable && c.IsTabStop && c.TemplatedParent is null && (c is ButtonBase and not RadioButton || c is TextBox or ComboBox || c is RadioButton { IsChecked: true })).ToList();
                    var got = new List<UIElement>();
                    var start = Keyboard.FocusedElement;
                    do
                    {
                        var at = (UIElement)Keyboard.FocusedElement;
                        got.Add(at);
                        // Every template shows it in the edge of the border that is called b, h or on.
                        Expect(All<Cut>(at).Any(c => c.Ring), $"{page}: {AutomationName(at)} has the keyboard and does not show it");
                        at.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                        Settle();
                    }
                    while (Keyboard.FocusedElement != start && got.Count < 80);
                    var lost = want.Except(got).ToList();
                    Expect(lost.Count == 0 && got.Count < 80, $"{page}: the keyboard never reaches {string.Join(", ", lost.Select(AutomationName))}; it went {string.Join(", ", got.Select(AutomationName))}");
                    if (page == "History") Expect(want.Count(c => AutomationName(c).StartsWith("Delete: ", StringComparison.Ordinal)) == 2, "the requests have no buttons");
                }
                // The arrows go round, and back: from the last tab to the first.
                Press(Key.Right);
                Expect(At() == "Status" && All<Odometer>(w.Content).Any(), $"Right does not go round to the first tab, but to {At()}");
                main.OpenPage("Memory"); Settle();
                Find<RadioButton>(w, "History").Focus();
                Press(Key.Left); Press(Key.Left);
                Expect(At() == "Names" && All<TextBox>(w.Content).Any(b => AutomationName(b) == "New name"), $"Left does not go back through the tabs, but to {At()}");
                Header("Core").Focus(); Press(Key.Enter);
                Expect(deck.Place is null && !w.IsVisible, "Core still shows a page");
                Header("Memory").Focus(); Press(Key.Enter);
                Expect(w.IsVisible && Find<RadioButton>(w, "Names").IsChecked == true, "Memory does not come back on the tab it had");
                // A line of the memory slides for the keyboard as it does for the pointer.
                main.OpenPage("Memory"); Settle();
                Find<RadioButton>(w, "History").IsChecked = true; Settle();
                Find<Button>(w, "Copy: open Notepad").Focus(); Settle();
                Expect(All<Swipe>(w.Content).Single(s => s.IsKeyboardFocusWithin).Out && All<Swipe>(w.Content).Count(s => s.Out) == 1, "the line does not slide for the keyboard");
                Find<RadioButton>(w, "History").Focus(); Settle();
                Expect(!All<Swipe>(w.Content).Any(s => s.Out), "the line stays out");
                main.OpenPage("Mind"); Settle();
                Find<RadioButton>(w, "Claude").Focus();
                Press(Key.Right);
                Expect(AutomationName((UIElement)Keyboard.FocusedElement) == "With an API key" && Find<RadioButton>(w, "With an API key").IsChecked == true && settings.Model.Kind == ModelKind.Claude, "the arrow does not go to the next card, or it already counts");
                Press(Key.Left); Press(Key.Left);
                Expect(AutomationName((UIElement)Keyboard.FocusedElement) == "On this PC", "the arrow does not go round to the last card");
                Hands(w, settings, Press, Settle);
                // Other colours and larger text while it is open: the same place and tab, all of it new, and the other place still knows its tab.
                main.OpenPage("Memory"); Settle();
                Find<RadioButton>(w, "Facts").IsChecked = true; Settle();
                main.OpenPage("Settings"); Settle();
                Find<RadioButton>(w, "Keys").IsChecked = true;
                (Look.Contrast, Look.TextSize) = (() => true, () => 1.5);
                Look.Reread(); Settle();
                Expect(w.IsVisible && UiChecks.At(w.Content) == "Settings, Keys" && Find<RadioButton>(w, "Keys").IsChecked == true && All<Board>(w.Content).Any() && ((FrameworkElement)w.Content).LayoutTransform.Value.M11 == 1.5, "it does not take on new colours while it is open, or forgets its page");
                main.OpenPage("Memory"); Settle();
                Expect(Find<RadioButton>(w, "Facts").IsChecked == true && All<TextBox>(w.Content).Any(b => AutomationName(b) == "New fact"), "built again, Memory forgets the tab it was on");
                deck.WindowState = WindowState.Minimized; Settle();
                Expect(deck.WindowState == WindowState.Minimized, "it does not minimise");
                main.OpenDeck(); Settle();
                Expect(deck.WindowState == WindowState.Normal && w.IsVisible && UiChecks.At(w.Content) == "Memory, Facts", "it does not come back as it was");
                deck.Close(); Settle();
                Expect(PresentationSource.FromVisual(w) is null && Of("deck") is null && Of("pages") is null, "it does not close");
            }
            finally { Input.Out = send; deck?.Close(); speech.Dispose(); engine.Shutdown(); ui.InvokeShutdown(); }
        }, wpf: true));
    }
}
