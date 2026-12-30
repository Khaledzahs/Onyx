using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Onyx.App;

/// <summary>
/// The places Mind, Mega, Memory and Settings, laid into the middle of the console (<see cref="Deck.Lay"/>), one page at a time. Memory and Settings have several pages, as tabs in
/// their heading. On first launch it is the welcome, with only what has to work first. Each page is in a file of its own.
/// </summary>
internal sealed partial class HudPages : ContentControl
{
    private readonly Main main;
    private readonly bool welcome;
    /// <summary>It is the welcome of the first launch, and has no places.</summary>
    public bool Welcomes => welcome;
    private Settings settings => main.Settings;
    private SpeechSetupPanel speech = null!;
    private TextBlock hooks = null!;
    private Saved saved = null!;
    private Ink ink = null!;
    /// <summary>Somebody can see it. Else nothing in it is kept up to date.</summary>
    private bool live = true;
    private (string Name, (string Name, StackPanel Page, Action Refresh)[] Tabs)[] places = [];
    private int page;
    /// <summary>The tab that each place is on. It outlives the pages that are built again for new colours.</summary>
    private readonly int[] tab = new int[4];
    /// <summary>The tabs of each place. A place with one page has none.</summary>
    private readonly List<List<RadioButton>> strips = new();
    private WrapPanel top = null!;
    private Caps head = null!;
    private ScrollViewer body = null!;
    private Gutter sheet = null!;

    // Every drop-down list in the pages, also one that a page adds later.
    static HudPages() => EventManager.RegisterClassHandler(typeof(ComboBox), PreviewMouseWheelEvent, new MouseWheelEventHandler(PassWheel));

    public HudPages(Main main, bool welcome)
    {
        this.main = main; this.welcome = welcome;
        (Focusable, IsTabStop, FontFamily, FontSize) = (false, false, Look.Head, 13);
        Look.Reread();
        beat.Tick += (_, _) => orb.Move(Environment.TickCount64 / 1000.0, null);
        All();
        Look.Changed += Again;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { Back(); return; }
            Finish();
            // New colours take it off the console and lay it back in one go. Only if it stays away did the owner leave it.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (!IsVisible && live) Leave(); });
        };
    }

    internal void Again() => Dispatcher.BeginInvoke(() => { Finish(); All(); });
    private void All() { Look.Wear(this); Foreground = Look.Ink; Content = Build(); }

    /// <summary>The owner looks at it again: the console opened a place, or came back to the front.</summary>
    public void Back()
    {
        if (!live) (live, opened, beat.IsEnabled) = (true, Environment.TickCount64 - Fresh, orb.IsVisible && Look.Motion());
        // The microphone list changes rarely: read it now, not on every change of the pill.
        RefreshMic();
        Refresh();
    }

    /// <summary>The owner went back to the sphere, or minimised or closed the console.</summary>
    /// <param name="away">Not when it is only minimised: a voice lesson goes on, as it did when the settings were a window.</param>
    public void Leave(bool away = true)
    {
        if (away && main.Learning is not null) main.LearnVoice();
        StopListening();
        if (!live) return;
        // What still stands in a box that is being changed counts, as it does when the owner clicks elsewhere.
        Finish();
        live = false;
        beat.Stop();
        // What they said and deleted is gone for good now.
        if (settings.Gone is { Said: true }) settings.Gone = null;
    }

    /// <summary>It never comes back.</summary>
    public void Close()
    {
        Leave();
        Look.Changed -= Again;
        speech.Detach();
    }

    /// <summary>Everything in it, in the colours of now. A change of them builds it again.</summary>
    private Grid Build()
    {
        speech?.Detach();
        speech = new SpeechSetupPanel(main, Mark);
        hooks = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Look.Warn, Margin = new Thickness(0, 16, 0, 0) };
        (saved, ink) = (new Saved(), new Ink());
        var all = new Grid { Children = { welcome ? Welcome() : Places(), ink }, LayoutTransform = new ScaleTransform(Look.Zoom, Look.Zoom), UseLayoutRounding = true };
        RefreshMic();
        if (welcome) Refresh(); else Show(page, tab[page]);
        return all;
    }

    /// <summary>The heading, what is wrong, the page, and what was deleted last.</summary>
    private DockPanel Places()
    {
        void Lists() => RefreshLists();
        places =
        [
            ("Mind", [("Mind", MindPage(), RefreshAi)]),
            ("Mega", [("Mega", MegaPage(), () => { RefreshMega(); RefreshVoices(); })]),
            ("Memory", [("Rules", RulesPage(), Lists), ("Names", NamesPage(), Lists), ("Facts", FactsPage(), Lists), ("History", MemoryPage(), RefreshHistory)]),
            // How it is comes first: it has what needs the owner.
            ("Settings", [("Status", StatusPage(), RefreshStatus), ("Audio", AudioPage(), () => { speech.Refresh(); RefreshHears(); RefreshOnlyMe(); RefreshVoices(); }), ("Keys", KeysPage(), () => { RefreshKeys(); RefreshHooks(); }), ("Recordings", RecordingsPage(), RefreshRecordings)]),
        ];
        head = new Caps("", 18) { Margin = new Thickness(11, 8, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level1);
        saved.Margin = new Thickness(14, 6, 0, 0);
        // The heading: the name of the place, or its tabs. With Windows's largest text they take a second line.
        // A word of it begins where the panels below begin, so the edge of its button stands outside.
        top = new WrapPanel { Margin = new Thickness(-11, 0, 0, 0), MinHeight = 32 };
        // The chosen tab is the heading of the page.
        static void Leads(Caps word, bool on) => AutomationProperties.SetHeadingLevel(word, on ? AutomationHeadingLevel.Level1 : AutomationHeadingLevel.None);
        strips.Clear();
        for (var i = 0; i < places.Length; i++)
        {
            var n = i;
            var strip = new List<RadioButton>();
            for (var t = 0; places[i].Tabs.Length > 1 && t < places[i].Tabs.Length; t++)
            {
                var at = t;
                var name = new Caps(places[i].Tabs[t].Name.ToUpperInvariant(), 18);
                // A screen reader hears the place with it: "Memory, Rules".
                AutomationProperties.SetName(name, $"{places[i].Name}, {places[i].Tabs[t].Name}");
                Leads(name, t == tab[i]);
                var one = new RadioButton { Content = name, GroupName = "onyx-tab-" + places[i].Name, IsChecked = t == tab[i], Style = Look.Style("Tab") };
                AutomationProperties.SetName(one, places[i].Tabs[t].Name);
                one.Checked += (_, _) => { Leads(name, true); if ((page, tab[n]) != (n, at)) Show(n, at); };
                one.Unchecked += (_, _) => Leads(name, false);
                strip.Add(one);
            }
            Arrows(strip, Key.Left, Key.Right);
            strips.Add(strip);
        }
        var logs = Press("Logs", main.OpenLogs);
        (logs.Style, logs.Padding, logs.VerticalAlignment, logs.ToolTip) = (Look.Style("Quiet"), new Thickness(10, 3, 10, 3), VerticalAlignment.Center, "Times and errors only, never what you said, typed or saw.");
        AutomationProperties.SetName(logs, "Open logs folder");
        // The keyboard comes to the tabs first.
        var line = new Grid { Margin = new Thickness(0, 0, 0, 8), ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { top, logs } };
        Grid.SetColumn(logs, 1);
        body = Scroll(sheet = new Gutter());
        var undo = Offer();
        need = new Border { Margin = new Thickness(0, 0, 0, 10) };
        var whole = new DockPanel { Margin = Around };
        foreach (var (part, side) in new (UIElement, Dock)[] { (line, Dock.Top), (need, Dock.Top), (undo, Dock.Bottom) }) { DockPanel.SetDock(part, side); whole.Children.Add(part); }
        whole.Children.Add(body);
        return whole;
    }
    /// <summary>The bar to scroll with has its room on the right.</summary>
    private static readonly Thickness Around = new(10, 2, 10, 0);

    private void Show(int p, int t)
    {
        Finish();
        var (other, now) = (p != page || top.Children.Count == 0, places[p].Tabs[t]);
        if (now.Name != "Recordings") StopListening();
        (page, tab[p]) = (p, t);
        if (other)
        {
            top.Children.Clear();
            head.Text = places[p].Name.ToUpperInvariant();
            if (strips[p].Count == 0) top.Children.Add(head);
            // The letters of the tabs come as those of a name that changes.
            foreach (var one in strips[p]) { top.Children.Add(one); ((Caps)one.Content).Search(); }
            top.Children.Add(saved);
        }
        if (strips[p].Count > 0) strips[p][t].IsChecked = true;
        sheet.Child = now.Page;
        body.ScrollToTop();
        Refresh();
        Look.Come(now.Page);
    }

    /// <summary>Goes to a place, on the tab that was used there last, or to a page by its name. A name that neither has is a mistake in the code, and says so.</summary>
    public void Go(string name)
    {
        for (var p = 0; p < places.Length; p++)
            for (var t = 0; t < places[p].Tabs.Length; t++)
            {
                var place = places[p].Name == name;
                if (!place && places[p].Tabs[t].Name != name) continue;
                var at = place ? tab[p] : t;
                if ((page, tab[p]) != (p, at)) Show(p, at);
                return;
            }
        throw new InvalidOperationException($"There is no page “{name}”.");
    }

    /// <summary>The place that the page belongs to.</summary>
    public string Place => places[page].Name;

    /// <summary>As <see cref="Go"/>, from a button in here: the console has to know where it is now, and the keyboard goes along.</summary>
    private void Take(string name) { Go(name); main.Follow(Place); Rest(); }

    /// <summary>The keyboard was on something that is gone: it goes to the tab of the page, or to the first thing on it.</summary>
    private void Rest() { if (strips[page].Count > 0) strips[page][tab[page]].Focus(); else body.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }

    /// <summary>Ctrl+Z anywhere in the console, but not in a box to write in: that has an undo of its own.</summary>
    public void Pressed(KeyEventArgs e)
    {
        if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBoxBase || !live || welcome || !Offers()) return;
        Undo();
        e.Handled = true;
    }

    /// <summary>The arrow keys go from one to the next and choose it, as in the lists of Windows.</summary>
    private static void Arrows(List<RadioButton> all, Key back, Key on)
    {
        foreach (var one in all)
            one.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != back && e.Key != on) return;
                var next = all[(all.IndexOf(one) + (e.Key == on ? 1 : all.Count - 1)) % all.Count];
                next.IsChecked = true;
                next.Focus();
                e.Handled = true;
            };
    }

    private static ScrollViewer Scroll(Gutter content) =>
        new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Margin = new Thickness(0, 0, -Gutter.Bar, 0) };

    /// <summary>Keeps the bar to scroll with beside the panels, and the panels as wide with it as without.</summary>
    private sealed class Gutter : Decorator
    {
        public const double Bar = 16;
        // The bar itself is 10 wide (Look.Styles), and gone from the room when it shows.
        private double Left(double all) => Math.Max(0, all - (Parent is ScrollViewer { ComputedVerticalScrollBarVisibility: Visibility.Visible } ? Bar - 10 : Bar));
        protected override Size MeasureOverride(Size room) { Child?.Measure(new Size(Left(room.Width), room.Height)); return new Size(room.Width, Child?.DesiredSize.Height ?? 0); }
        protected override Size ArrangeOverride(Size size) { Child?.Arrange(new Rect(0, 0, Left(size.Width), size.Height)); return size; }
    }

    /// <summary>
    /// The page scrolls, not what lies under the pointer: a closed list that was just used takes the wheel as "next item".
    /// </summary>
    private static void PassWheel(object at, MouseWheelEventArgs e)
    {
        if (at is ComboBox { IsDropDownOpen: true }) return;
        e.Handled = true;
        ((UIElement)VisualTreeHelper.GetParent((UIElement)at)).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    /// <summary>The parts of a page, from the top.</summary>
    private static StackPanel Page(params UIElement[] parts)
    {
        var s = new StackPanel();
        foreach (var p in parts) s.Children.Add(p);
        return s;
    }

    private static Grid Part(string name, params UIElement[] lines)
    {
        // The edge of the panel is under the last line already.
        if (lines[^1] is Border last) last.BorderThickness = default;
        return Hud.Panel(name, null, Page(lines));
    }

    /// <summary>Two parts beside one another, as high as each other, and below one another where there is no room for both.</summary>
    private sealed class Side : Panel
    {
        private const double Least = 900, Gap = 10;
        private readonly double share;

        /// <param name="share">How much of the width the left one has.</param>
        public Side(double share, UIElement left, UIElement right) { this.share = share; Children.Add(left); Children.Add(right); }

        private (bool Beside, double Left, double Right) Widths(double all)
        {
            var left = Math.Floor((all - Gap) * share);
            return all < Least ? (false, all, all) : (true, left, all - Gap - left);
        }

        protected override Size MeasureOverride(Size room)
        {
            var (beside, left, right) = Widths(room.Width);
            Children[0].Measure(new Size(left, double.PositiveInfinity)); Children[1].Measure(new Size(right, double.PositiveInfinity));
            var (a, b) = (Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
            return new Size(room.Width, beside ? Math.Max(a, b) : a + b);
        }

        protected override Size ArrangeOverride(Size size)
        {
            var (beside, left, right) = Widths(size.Width);
            var a = Children[0].DesiredSize.Height;
            Children[0].Arrange(new Rect(0, 0, left, beside ? size.Height : a));
            Children[1].Arrange(beside ? new Rect(left + Gap, 0, right, size.Height) : new Rect(0, a, right, size.Height - a));
            return size;
        }
    }

    /// <summary>One line of a page: what it is, a few words about it, and on the right what changes it. A hairline closes it.</summary>
    /// <param name="below">What needs the whole width.</param>
    private static Border Line(string name, UIElement? words, UIElement? change = null, UIElement? below = null)
    {
        var left = Named(name, words);
        var line = new DockPanel();
        if (change is FrameworkElement c)
        {
            c.VerticalAlignment = VerticalAlignment.Center;
            c.Margin = new Thickness(24, 0, 0, 0);
            DockPanel.SetDock(c, Dock.Right);
            line.Children.Add(c);
        }
        line.Children.Add(left);
        return Ruled(below is null ? line : new StackPanel { Children = { line, below } });
    }

    private static Border Ruled(UIElement line) => new() { Child = line, BorderBrush = Look.Shade("Track"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 7, 0, 7) };

    private static StackPanel Named(string name, UIElement? words)
    {
        var title = new TextBlock { Text = name, FontFamily = Look.Head, FontSize = 14 };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (words is not null) s.Children.Add(words);
        return s;
    }

    public static TextBlock Note(string t) => new() { Text = t, Foreground = Look.Soft, TextWrapping = TextWrapping.Wrap, LineHeight = 17, Margin = new Thickness(0, 3, 0, 0) };

    /// <summary>One choice as a row of chips. Chips with the same group name share one selection, even across rows.</summary>
    public static WrapPanel Chips(string group, string[] items, int selected, Action<int> changed)
    {
        var panel = new WrapPanel();
        for (int i = 0; i < items.Length; i++)
        {
            var n = i;
            var r = new RadioButton { Content = items[i], GroupName = "onyx-" + group, IsChecked = i == selected };
            // Without the style the default look keeps its own.
            if (Look.Style("Chip") is { } style) r.Style = style;
            r.Checked += (_, _) => changed(n);
            panel.Children.Add(r);
        }
        return panel;
    }

    /// <summary>One choice as lines, each with what it is good for.</summary>
    public static StackPanel Rows(string group, (string Name, string About)[] items, int selected, Action<int> changed)
    {
        var panel = new StackPanel();
        for (var i = 0; i < items.Length; i++)
        {
            var n = i;
            var words = Note(items[i].About);
            words.Margin = new Thickness(0, 1, 0, 0);
            var r = new RadioButton { Content = new StackPanel { Children = { new TextBlock { Text = items[i].Name, FontFamily = Look.Head, FontSize = 13 }, words } }, GroupName = "onyx-" + group, IsChecked = i == selected, Style = Look.Style("Choice") };
            AutomationProperties.SetName(r, items[i].Name);
            AutomationProperties.SetHelpText(r, items[i].About);
            r.Checked += (_, _) => changed(n);
            panel.Children.Add(r);
        }
        return panel;
    }

    /// <summary>A line that is a switch, all of it.</summary>
    private static CheckBox Switch(string name, UIElement? words, bool on, Action<bool> changed)
    {
        var c = new CheckBox { Content = Named(name, words), IsChecked = on };
        AutomationProperties.SetName(c, name);
        c.Checked += (_, _) => changed(true);
        c.Unchecked += (_, _) => changed(false);
        return c;
    }

    private static Button Press(string text, Action act)
    {
        var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        b.Click += (_, _) => act();
        return b;
    }

    private static ComboBox List(string name, double wide = 220)
    {
        var c = new ComboBox { Width = wide, MaxDropDownHeight = 320 };
        AutomationProperties.SetName(c, name);
        return c;
    }

    /// <summary>A name above a box, a list or a key field.</summary>
    private static StackPanel Above(string name, Control box)
    {
        AutomationProperties.SetName(box, name);
        return new StackPanel { Margin = new Thickness(0, 14, 0, 0), Children = { new TextBlock { Text = name, Foreground = Look.Soft, Margin = new Thickness(0, 0, 0, 5) }, box } };
    }

    /// <summary>Keeps what was changed, and says so.</summary>
    private void Keep() { main.Save(); Mark(); }

    /// <summary>Says that it is saved, if it is. What is wrong stands above the page (<see cref="Needs"/>).</summary>
    private void Mark() { if (settings.Trouble is null) saved.Draw(); else Refresh(); }

    /// <summary>What shows, and only that: the engine calls this at every step of a request.</summary>
    public void Refresh()
    {
        if (!live) return;
        if (welcome) { RefreshAi(); RefreshKeys(); RefreshHooks(); speech.Refresh(); return; }
        places[page].Tabs[tab[page]].Refresh();
        RefreshNeed();
        RefreshOffer();
    }

    private void RefreshHooks() => (hooks.Text, hooks.Visibility) = (main.HooksProblem ?? "", main.HooksProblem is null ? Visibility.Collapsed : Visibility.Visible);
}
