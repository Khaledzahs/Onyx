using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What stands where in the dashboard.</summary>
internal sealed partial class Deck
{
    private Holo holo = null!;
    private Reactor reactor = null!;
    private Motes motes = null!;
    private Graph graph = null!;
    /// <summary>All of it, the two columns beside the right one, what lies over those two, and where a page is laid in there.</summary>
    private Grid desk = null!, left = null!, middle = null!, over = null!, room = null!;
    private ColumnDefinitionCollection columns = null!;
    /// <summary>What goes first when there is little room.</summary>
    private FrameworkElement status = null!, tasks = null!, runs = null!, talked = null!, command = null!, network = null!, chips = null!, time = null!;
    private FrameworkElement? page;
    /// <summary>It turns to the colour of a warning while something does not work.</summary>
    private Mark mark = null!;
    private TextBlock clock = null!, date = null!, words = null!, sightNote = null!, running = null!, planned = null!, asked = null!, keys = null!;
    private Caps state = null!, pillSays = null!, signNow = null!;
    private Cut pill = null!;
    private Lamp pillLamp = null!;
    private Border[] wings = null!;
    private StackPanel transcript = null!, now = null!, coming = null!;
    private ScrollViewer said = null!;
    private Grid sight = null!;
    private Image picture = null!;
    private Marks marks = null!;
    private Finder finder = null!;
    private Button camera = null!, learn = null!;
    private CheckBox signs = null!, steers = null!;
    private TextBox ask = null!;
    private readonly Dictionary<HandSign, (TextBlock Shown, string Name)> signNames = new();
    private Gauge[] gauges = null!;
    private FrameworkElement heat = null!;
    private readonly Dictionary<string, TextBlock> facts = new();
    private readonly Dictionary<string, (Lamp Lamp, TextBlock Says)> lamps = new();
    private WriteableBitmap? bitmap;

    private const string Microphone = "M9,1.8 A2.6,2.6 0 0 1 11.6,4.4 L11.6,8.6 A2.6,2.6 0 0 1 6.4,8.6 L6.4,4.4 A2.6,2.6 0 0 1 9,1.8 Z M3.8,8.4 A5.2,5.2 0 0 0 14.2,8.4 M9,13.6 L9,16.6 M6,16.6 L12,16.6",
        Halt = "M4.5,4.5 L13.5,4.5 L13.5,13.5 L4.5,13.5 Z", Arrow = "M2.5,3 L16,9 L2.5,15 L5.4,9 Z M5.4,9 L16,9",
        Gear = "M9,5.8 A3.2,3.2 0 1 1 8.99,5.8 Z M9,1.5 L9,4 M9,14 L9,16.5 M1.5,9 L4,9 M14,9 L16.5,9 M3.7,3.7 L5.5,5.5 M12.5,12.5 L14.3,14.3 M3.7,14.3 L5.5,12.5 M12.5,5.5 L14.3,3.7",
        Sliders = "M2,4.5 L9,4.5 M12.6,4.5 L16,4.5 M9,2.7 L9,6.3 L12.6,6.3 L12.6,2.7 Z M2,13.5 L5,13.5 M8.6,13.5 L16,13.5 M5,11.7 L5,15.3 L8.6,15.3 L8.6,11.7 Z",
        Corners = "M2.5,6.5 L2.5,2.5 L6.5,2.5 M11.5,2.5 L15.5,2.5 L15.5,6.5 M15.5,11.5 L15.5,15.5 L11.5,15.5 M6.5,15.5 L2.5,15.5 L2.5,11.5",
        Folder = "M2,4 L7,4 L8.6,6 L16,6 L16,14.5 L2,14.5 Z", Back = "M11,3.5 L5.5,9 L11,14.5", Flag = "M4,16 L4,2.5 L14,2.5 L11.5,6 L14,9.5 L4,9.5", Round = "M9,4 A5,5 0 1 1 8.99,4 Z";

    private Grid Build()
    {
        (comingNow, runsNow, shownState) = ("", "\n", "");
        saidKeys.Clear();
        signNames.Clear(); facts.Clear(); lamps.Clear(); flies.Clear(); rows.Clear();
        // The new picture gets its own from the next frame of the camera.
        (open, bitmap) = (null, null);
        left = Column(3, SystemsPanel(), network = Hud.Panel("Network", null, graph = new Graph { Height = 62 }), status = StatusPanel(), tasks = Hud.Panel("Tasks", planned = Small(""), new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FocusVisualStyle = ring, Content = coming = new StackPanel() }));
        left.Margin = new Thickness(0, 0, Gap, 0);
        middle = Middle();
        sight = SightPanel();
        var back = Press(Named(Back, "CORE", 12), "Back to Core", () => Go(null));
        (back.Style, back.HorizontalAlignment, back.Padding, back.MinHeight, back.ToolTip) = (Look.Style("Quiet"), HorizontalAlignment.Left, new Thickness(6, 3, 10, 3), 24, "Back to the sphere (Esc)");
        room = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        over = new Grid { Margin = new Thickness(0, 4, 0, 0), RowDefinitions = { new() { Height = GridLength.Auto }, new() }, Children = { back, At(room, 1) } };
        var right = Column(0, talked = TalkPanel(), command = CommandPanel());
        right.Margin = new Thickness(Gap, 0, 0, 0);
        var body = new Grid { Margin = new Thickness(10, 0, 10, 0), ColumnDefinitions = { new() { Width = new GridLength(21, GridUnitType.Star) }, new() { Width = new GridLength(47, GridUnitType.Star) }, new() { Width = new GridLength(32, GridUnitType.Star), MinWidth = 266 } } };
        columns = body.ColumnDefinitions;
        Grid.SetColumnSpan(over, 2);
        foreach (var part in new[] { left, At(middle, 0, 1), over, At(right, 0, 2) }) body.Children.Add(part);
        var top = Top();
        foreach (var plate in Flyouts()) body.Children.Add(plate);
        desk = new Grid { RowDefinitions = { new() { Height = new GridLength(44) }, new(), new() { Height = new GridLength(24) } }, Children = { top, At(body, 1), At(Foot(), 2) } };
        Lay(Place == Eye ? sight : page);
        // Its own ground, for the window keeps the one of the theme it began with.
        var whole = new Grid { Children = { desk }, Background = Look.Shade("Back") };
        whole.SizeChanged += (_, e) => Fit(e.NewSize.Width, e.NewSize.Height);
        return whole;
    }

    /// <summary>Parts one below the other. One of them takes the room that the others leave.</summary>
    private static Grid Column(int rest, params FrameworkElement[] parts)
    {
        var all = new Grid();
        for (var i = 0; i < parts.Length; i++)
        {
            all.RowDefinitions.Add(new() { Height = i == rest ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            parts[i].Margin = new Thickness(0, Gap, 0, 0);
            Grid.SetRow(parts[i], i);
            all.Children.Add(parts[i]);
        }
        return all;
    }

    private static TextBlock Text(string words, double size, Brush? of = null) => new() { Text = words, FontSize = size, Foreground = of ?? Look.Ink, TextWrapping = TextWrapping.Wrap };
    /// <summary>What stands small in letters of one width: a time, a value.</summary>
    private static TextBlock Small(string words, double size = 11, Brush? of = null) => new() { Text = words, FontSize = size, FontFamily = Look.Mono, Foreground = of ?? Look.Soft, VerticalAlignment = VerticalAlignment.Center };
    private static T At<T>(T what, int row, int column = 0) where T : UIElement { Grid.SetRow(what, row); Grid.SetColumn(what, column); return what; }
    private static T Docked<T>(T what, Dock side) where T : UIElement { DockPanel.SetDock(what, side); return what; }

    private static Button Press(object holds, string name, Action act)
    {
        var b = new Button { Content = holds, FontSize = 12.5 };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>A sign and its word. The word can be changed: it is the second one.</summary>
    private static StackPanel Named(string glyph, string says, double size) =>
        new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { Glyph.Of(glyph, 13), new Caps(says, size) { Margin = new Thickness(5, 0, 0, 0) } } };

    /// <summary>A button of the command panel, in a colour of its own.</summary>
    private static Button Act(string glyph, string says, string name, Brush of, Action act)
    {
        var b = Press(Named(glyph, says, 11), name, act);
        (b.MinHeight, b.Padding) = (30, new Thickness(2, 0, 2, 0));
        Paint(b, of);
        return b;
    }
    private static void Paint(Button b, Brush of) => (b.Foreground, b.BorderBrush, b.Background) = (of, of, Look.Plain ? Look.Shade("Fill") : Strokes.Tint(of, 0.1));
    private static void Say(Button b, string says) => ((Caps)((StackPanel)b.Content).Children[1]).Text = says;

    /// <summary>A small button with only a sign.</summary>
    private static Button Sign(string line, string says, Action act)
    {
        var b = Press(Glyph.Of(line, 15, Look.Accent), says, act);
        (b.Width, b.Height, b.MinHeight, b.Padding, b.ToolTip, b.Margin, b.VerticalAlignment) = (30, 28, 28, new Thickness(0), says, new Thickness(6, 0, 0, 0), VerticalAlignment.Center);
        return b;
    }

    // ---- above and below -----------------------------------------------------------------------------------------

    private Grid Top()
    {
        (clock, date) = (Small("", 17, Look.Ink), Small("", 10.5));
        clock.HorizontalAlignment = date.HorizontalAlignment = HorizontalAlignment.Right;
        pillSays = new Caps("", 13) { HorizontalAlignment = HorizontalAlignment.Center };
        pill = new Cut
        {
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8, 0, 8, 0), MinWidth = 150, Height = 28, Padding = new Thickness(12, 0, 16, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { (pillLamp = new Lamp { Margin = new Thickness(0, 0, 8, 0) }), pillSays } },
        };
        var setup = Sign(Gear, "Setup", () => Fly(open == Setup ? null : Setup));
        var quick = Sign(Sliders, "Controls", () => Fly(open == Quick ? null : Quick));
        (openers[Setup], openers[Quick]) = (setup, quick);
        var first = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { (mark = new Mark(26) { VerticalAlignment = VerticalAlignment.Center }), new Caps("ONYX", 18, Look.Ink) { Margin = new Thickness(9, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, setup, quick } };
        whole = Sign(Corners, "Full screen (F11)", () => Fullscreen(!Full));
        least = Sign(Glyph.Least, "Minimise", () => WindowState = WindowState.Minimized);
        shut = Sign(Glyph.Shut, "Close", Close);
        time = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { clock, date }, Margin = new Thickness(0, 0, 4, 0) };
        var last = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { time, whole, least, shut } };
        first.Margin = last.Margin = pill.Margin = new Thickness(0, 0, 0, 6);
        return new Grid { Margin = new Thickness(10, 0, 10, 0), Children = { new Horizon(), first, pill, last } };
    }
    private Button halt = null!;
    private TextBlock spent = null!;
    private Button whole = null!, least = null!, shut = null!;

    private Grid Foot()
    {
        var first = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var name in new[] { "ai", "speech", "camera", "stop" })
        {
            var (lamp, says) = (new Lamp(), Small("", 10.5));
            says.Margin = new Thickness(3, 0, 12, 0);
            lamps[name] = (lamp, says);
            first.Children.Add(lamp); first.Children.Add(says);
        }
        keys = Small($"F11 FULL SCREEN · ESC INTERRUPT · ONYX {Version}", 10.5);
        keys.HorizontalAlignment = HorizontalAlignment.Right;
        return new Grid { Margin = new Thickness(10, 4, 10, 0), Children = { new Border { BorderBrush = Look.Shade("Rim"), BorderThickness = new Thickness(0, 1, 0, 0) }, first, keys } };
    }

    // ---- the middle ----------------------------------------------------------------------------------------------

    private Grid Middle()
    {
        (holo, reactor, motes) = (new Holo { Calm = 78 }, new Reactor { Calm = 82 }, new Motes());
        state = new Caps("", 14) { HorizontalAlignment = HorizontalAlignment.Center };
        wings = new[] { new Border(), new Border() };
        foreach (var w in wings) (w.Width, w.Height, w.Margin) = (56, 1, new Thickness(12, 0, 12, 0));
        words = Text("", 15);
        (words.TextAlignment, words.HorizontalAlignment, words.MaxHeight, words.TextTrimming, words.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, 38, TextTrimming.CharacterEllipsis, new Thickness(22, 5, 22, 0));
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        // They stand on the floor of the stage, which leaves this much of itself empty.
        var says = new StackPanel { Height = 74, VerticalAlignment = VerticalAlignment.Bottom, Children = { new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { wings[0], state, wings[1] } }, words } };
        halt = Press(Glyph.Of(Glyph.Shut, 11), "Stop what runs", main.StopAll);
        (halt.Style, halt.ToolTip, halt.MinHeight, halt.MinWidth, halt.Padding, halt.Margin) = (Look.Style("Quiet"), "Stop what runs (Esc)", 18, 20, new Thickness(0), new Thickness(4, -3, 0, -3));
        runs = Hud.Panel("Screen agent", new StackPanel { Orientation = Orientation.Horizontal, Children = { (spent = Small("")), (running = Small("")), halt } }, now = new StackPanel());
        running.Margin = new Thickness(10, 0, 0, 0);
        runs.Margin = new Thickness(0, Gap, 0, 0);
        // What one says to it, for who does not know where to begin.
        var some = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var words in new[] { "What can you do?", "Open Microsoft Edge", "What is on my screen?", "What are my reminders?" })
        {
            var chip = Press(words, words, () => main.Typed(words));
            (chip.MinHeight, chip.Padding, chip.Margin, chip.Foreground) = (26, new Thickness(12, 2, 12, 2), new Thickness(4, 0, 4, 0), Look.Soft);
            some.Children.Add(chip);
        }
        (chips = some).Margin = new Thickness(0, Gap, 0, 0);
        return new Grid
        {
            Margin = new Thickness(0, Gap, 0, 0), RowDefinitions = { new(), new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
            Children = { new Border { Background = Mesh() }, motes, new Border { ClipToBounds = true, Child = holo }, reactor, new Finder { Empty = false }, says, At(chips, 1), At(runs, 2) },
        };
    }

    /// <summary>A fine grid, so faint that it is only seen beside the sphere.</summary>
    internal static Brush Mesh(double strong = 1)
    {
        if (Look.Plain) return Brushes.Transparent;
        var lines = new GeometryGroup { Children = { new LineGeometry(new(0, 0), new(20, 0)), new LineGeometry(new(0, 0), new(0, 20)) } };
        var b = new DrawingBrush(new GeometryDrawing(null, new Pen(Look.Accent, 1), lines)) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 20, 20), ViewboxUnits = BrushMappingMode.Absolute, Opacity = 0.055 * strong };
        b.Freeze();
        return b;
    }

    // ---- the left column -----------------------------------------------------------------------------------------

    private Grid SystemsPanel()
    {
        var all = new UniformGrid { Columns = 2 };
        gauges = new[] { new Gauge(), new Gauge(), new Gauge(), new Gauge() };
        var names = new[] { "PROCESSOR", "MEMORY", "GRAPHICS", "GPU HEAT" };
        for (var i = 0; i < names.Length; i++)
        {
            gauges[i].LayoutTransform = new ScaleTransform(0.82, 0.82);
            // Its name comes first for who hears it, and stands below for who sees it.
            var name = new Caps(names[i], 9.8, Look.Soft) { HorizontalAlignment = HorizontalAlignment.Center };
            var one = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } }, Margin = new Thickness(0, 0, 0, i < 2 ? 5 : 0), Children = { At(name, 1), At(gauges[i], 0) } };
            all.Children.Add(one);
            if (i == 3) heat = one;
        }
        heat.Visibility = Visibility.Hidden;
        return Hud.Panel("Systems", null, all);
    }

    /// <summary>A name, dots, and its value.</summary>
    private static DockPanel Row(FrameworkElement left, FrameworkElement right, double below) => new() { Margin = new Thickness(0, 0, 0, below), Children = { Docked(left, Dock.Left), Docked(right, Dock.Right), new Leader() } };

    private Grid StatusPanel()
    {
        var all = new StackPanel();
        foreach (var name in new[] { "PC on for", "Processes", "Network", "AI", "Voice", "Speech" })
        {
            var value = facts[name] = Small("", 11, Look.Ink);
            (value.MaxWidth, value.TextTrimming) = (82, TextTrimming.CharacterEllipsis);
            all.Children.Add(Row(new Caps(name.ToUpperInvariant(), 10.5, Look.Soft), value, name == "Speech" ? 0 : 4));
        }
        return Hud.Panel("Status", null, all);
    }

    // ---- the camera, a place of its own --------------------------------------------------------------------------

    private Grid SightPanel()
    {
        picture = new Image { Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(-1, 1) };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(picture, "The picture of the camera");
        marks = new Marks();
        // The marks lie on the picture, wherever it is in its room.
        picture.SizeChanged += (_, e) => (marks.Width, marks.Height) = (e.NewSize.Width, e.NewSize.Height);
        var list = new Grid { Margin = new Thickness(0, 6, 0, 0), ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto }, new() }, RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        foreach (var (sign, name, does) in new[]
        {
            (HandSign.Palm, "Open palm", "Stop everything"), (HandSign.Thumb, "Thumb up", "Yes, when Onyx asks"), (HandSign.Point, "One finger", "Move the pointer"),
            (HandSign.Pinch, "Pinch", "Click, hold to drag"), (HandSign.Two, "Two fingers", "Scroll"), (HandSign.Fist, "Fist, held", "Switch between Push to Talk and Open Mic"),
        })
        {
            var (first, second) = (Text(name, 12, Look.Soft), Text(does, 12));
            first.Margin = second.Margin = new Thickness(0, 1, 12, 1);
            var (row, column) = (signNames.Count % 3, signNames.Count / 3 * 2);
            signNames[sign] = (first, name);
            list.Children.Add(At(first, row, column)); list.Children.Add(At(second, row, column + 1));
        }
        signNow = new Caps("", 13, Look.Shade("Spark")) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10) };
        var glass = new Grid { MinHeight = 90, Background = Look.Shade("List"), Children = { picture, marks, (finder = new Finder()), signNow } };
        camera = Press("", "", () => main.SetSight(!main.Settings.Sight));
        learn = Press("", "", () => { if (main.Sight is not { } s) return; if (s.Key is not null && s.Learning is null) s.Forget(); else s.Teach(); Refresh(); });
        learn.Margin = new Thickness(8, 0, 0, 0);
        signs = new CheckBox { Content = new Caps("HAND SIGNS", 12, Look.Soft), IsChecked = main.Settings.Signs, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(signs, "Hand signs");
        void Count() { if (signs.IsChecked is { } on && on != main.Settings.Signs) { main.Settings.Signs = on; main.Settings.Save(); } }
        signs.Checked += (_, _) => Count(); signs.Unchecked += (_, _) => Count();
        steers = new CheckBox { Content = new Caps("HAND MOVES THE MOUSE", 12, Look.Soft), IsChecked = main.Settings.HandMouse, Margin = new Thickness(0, 8, 0, 0), ToolTip = "One finger, pinch, two fingers and fist work only with this on." };
        AutomationProperties.SetName(steers, "Hand moves the mouse");
        void Steer() { if (steers.IsChecked is { } on && on != main.Settings.HandMouse) { main.Settings.HandMouse = on; main.Settings.Save(); } }
        steers.Checked += (_, _) => Steer(); steers.Unchecked += (_, _) => Steer();
        signs.Margin = new Thickness(0, 8, 24, 0);
        sightNote = Text("", 12.5, Look.Soft);
        sightNote.Margin = new Thickness(0, 6, 0, 8);
        var buttons = new Grid { ColumnDefinitions = { new(), new() }, Children = { camera, At(learn, 0, 1) } };
        return Hud.Panel("Sight", null, new DockPanel { Children = { Docked(list, Dock.Bottom), Docked(new WrapPanel { Children = { signs, steers } }, Dock.Bottom), Docked(buttons, Dock.Bottom), Docked(sightNote, Dock.Bottom), glass } });
    }

    // ---- the right column ----------------------------------------------------------------------------------------

    private Grid TalkPanel()
    {
        // It takes the keyboard, for nobody could read on in it without a mouse.
        said = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FocusVisualStyle = ring, Content = transcript = new StackPanel() };
        AutomationProperties.SetName(said, "Communications");
        // Only marked: what Onyx answers is announced by the overlay already, and twice would be shouting.
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        return Hud.Panel("Communications", asked = Small(""), said);
    }

    private static readonly Style ring = Ring();
    private static Style Ring()
    {
        var line = new FrameworkElementFactory(typeof(System.Windows.Shapes.Rectangle));
        line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
        line.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 2.0);
        line.SetValue(MarginProperty, new Thickness(-6, -4, -6, -4));
        return new Style { Setters = { new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = line }) } };
    }

    private Grid CommandPanel()
    {
        ask = new TextBox { FontSize = 13.5, Tag = "› Type a command…", Padding = new Thickness(9, 6, 40, 6) };
        AutomationProperties.SetName(ask, "Type to Onyx");
        void Send() { if (ask.Text.Trim() is { Length: > 0 } text) { ask.Clear(); main.Typed(text); } }
        ask.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Send(); e.Handled = true; } };
        var send = Press(Glyph.Of(Arrow, 15, Look.Accent), "Send", Send);
        (send.Width, send.MinHeight, send.Padding, send.HorizontalAlignment, send.Margin, send.ToolTip) = (32, 0, new Thickness(0), HorizontalAlignment.Right, new Thickness(0, 3, 3, 3), "Send (Enter)");
        return Hud.Panel("Command", key = Small("", 10.5), new StackPanel { Children = { DropPart(), new Grid { Children = { ask, send } }, MicPart(), TestPart() } });
    }
}
