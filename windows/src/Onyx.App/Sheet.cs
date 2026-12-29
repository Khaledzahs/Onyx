using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>The colours of what is said on the screen: the teal film of the console, but solid, for the letters of a page behind it must not show between its own. In a contrast theme they are those of Windows.</summary>
internal static class Calm
{
    private static Brush Flat(uint argb) { var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb)); b.Freeze(); return b; }
    private static readonly Brush film = Flat(0xFF010D14), glass = Flat(0xFF000C11), light = Flat(0xFFB4ECF8);
    /// <summary>Under what Onyx says, and its letters.</summary>
    public static Brush Paper => Look.Plain ? Look.Shade("Panel") : film;
    public static Brush Ink => Look.Ink;
    /// <summary>Under what the owner says and in the bar, and the letters there.</summary>
    public static Brush Glass => Look.Plain ? Look.Shade("Panel") : glass;
    public static Brush Light => Look.Plain ? Look.Ink : light;
    public static Brush Soft => Look.Soft;
    public static Brush Edge => Look.Shade("Rim");
    public static Brush Line => Look.Shade("Edge");
}

/// <summary>
/// The soft dark under a bubble. One blurred square is made once, and each has its corners and edges, pulled to its size: a blur made anew for every
/// size on the way would make it stutter while it grows.
/// </summary>
internal sealed class Shadow : FrameworkElement
{
    private const double Square = 240, Part = 25, Round = 24, Down = 8, Reach = 48;
    private static readonly RenderTargetBitmap picture = Picture();
    private static readonly Dictionary<double, ImageBrush[,]> known = new();

    public Shadow()
    {
        // Without soft edges, or a line shows where two parts meet. And nobody sees in something this soft how it was pulled, but it costs half of all the drawing.
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    private static RenderTargetBitmap Picture()
    {
        var from = new Border { Width = Square, Height = Square, Margin = new Thickness(Reach), Background = Brushes.Black, CornerRadius = new CornerRadius(Round), Effect = new BlurEffect { Radius = 36 } };
        var all = Square + 2 * Reach;
        from.Measure(new Size(all, all)); from.Arrange(new Rect(0, 0, all, all));
        var made = new RenderTargetBitmap((int)all, (int)all, 96, 96, PixelFormats.Pbgra32);
        made.Render(from); made.Freeze();
        return made;
    }

    /// <param name="part">So much of the square belongs to each corner.</param>
    private static ImageBrush[,] Slices(double part)
    {
        lock (known)
        {
            if (known.TryGetValue(part, out var one)) return one;
            var at = new[] { 0, Reach + part, Square + Reach - part, Square + 2 * Reach };
            one = known[part] = new ImageBrush[3, 3];
            for (int x = 0; x < 3; x++)
                for (int y = 0; y < 3; y++)
                {
                    one[x, y] = new ImageBrush(picture) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(new Point(at[x], at[y]), new Point(at[x + 1], at[y + 1])), Stretch = Stretch.Fill, Opacity = 0.22 };
                    one[x, y].Freeze();
                }
            return one;
        }
    }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight, part = Math.Floor(Math.Min(Part, Math.Min(w, h) / 2));
        if (Look.Plain || part < 1) return;
        var (all, x, y) = (Slices(part), new[] { -Reach, part, w - part, w + Reach }, new[] { -Reach, part, h - part, h + Reach });
        d.PushTransform(new TranslateTransform(0, Down));
        // Its middle lies under the bubble.
        for (int i = 0; i < 3; i++) for (int k = 0; k < 3; k++) if ((i, k) != (1, 1) && x[i + 1] > x[i] && y[k + 1] > y[k]) d.DrawRectangle(all[i, k], null, new Rect(new Point(x[i], y[k]), new Point(x[i + 1], y[k + 1])));
    }
}

/// <summary>
/// A window that says something. It never takes the focus and lets every click through: what can be pressed on it has a window of its own (<see cref="Press"/>). It is larger than what is
/// seen of it and stays where it is while the words change, so nothing jumps when a bubble grows with them.
/// </summary>
internal abstract class Sheet : Window
{
    /// <summary>Between what is seen and the edge of its window, for the shadow.</summary>
    protected const double Room = 64;
    /// <summary>All that is seen.</summary>
    internal Grid Glass { get; }
    /// <summary>The corners of the panels, cut as those of the windows.</summary>
    internal static readonly CornerRadius Corners = Plate.Corners;
    /// <summary>"Try again", as it is drawn.</summary>
    internal Cut Retry { get; } = new()
    {
        Child = new TextBlock { Text = "Try again", FontFamily = Look.Large, FontSize = 18 }, Padding = new Thickness(16, 4, 16, 6), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9, 0, 9, 0),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
    };
    private const int WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E;
    private nint hwnd;
    private bool leaving, placed;

    protected Sheet(VerticalAlignment side)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Manual;
        Width = 10; Height = 10; Left = -32000; Top = -32000;
        Title = "Onyx";
        Glass = new Grid { Opacity = 0, Margin = new Thickness(Room), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = side };
        Content = new Grid { Children = { Glass } };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)((long)GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TRANSPARENT));
            Look.Protect(this);
            HwndSource.FromHwnd(hwnd)?.AddHook(OnMessage);
        };
        Look.Changed += Anew;
        Closed += (_, _) => Look.Changed -= Anew;
    }

    public abstract Orb Orb { get; }
    /// <summary>How much larger than usual the words are: Windows's text size, as far as the screen has room for it.</summary>
    internal double Zoom { get; private set; } = 1;
    /// <summary>It shows, or is about to.</summary>
    internal bool Up => IsVisible && !leaving;

    /// <summary>The colours of now.</summary>
    internal virtual void Dress() => (Retry.Background, Retry.BorderBrush, ((TextBlock)Retry.Child).Foreground) = (Calm.Glass, Look.Shade("Edge"), Calm.Light);

    /// <summary>
    /// The screen it stands on got another scale, size or taskbar. WPF also resizes the window itself when its scale changes, so it is put back
    /// afterwards, on the screen as it is now.
    /// </summary>
    private nint OnMessage(nint h, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg is WM_DPICHANGED or WM_DISPLAYCHANGE or WM_SETTINGCHANGE) Dispatcher.BeginInvoke(Again);
        return 0;
    }

    private void Anew() { Dress(); Again(); }
    private void Again() { if (IsVisible && placed) Place(Overlay.AreaOf(hwnd), true); }

    /// <summary>Where the window stands on a screen of this size, all without the scale of the screen: its left, top, width and height.</summary>
    protected abstract Rect Spot(double width, double height);
    /// <summary>Sets the words for that room, so many times as large as usual. False: they do not fit.</summary>
    protected abstract bool Set(double width, double height, double zoom);

    /// <summary>Lays the words out for this work area. In physical pixels, so every monitor scale works.</summary>
    internal (int X, int Y, int Width, int Height) Fit(RECT work, double scale)
    {
        double width = (work.Right - work.Left) / scale, height = (work.Bottom - work.Top) / scale;
        for (Zoom = Look.Zoom; !Set(width, height, Zoom) && Zoom > 1; ) Zoom = Math.Max(1, Zoom - 0.1);
        var at = Spot(width, height);
        return (work.Left + (int)Math.Round(at.X * scale), work.Top + (int)Math.Round(at.Y * scale), (int)Math.Ceiling(at.Width * scale), (int)Math.Ceiling(at.Height * scale));
    }

    private void Place((RECT Work, uint Dpi) area, bool force = false)
    {
        placed = true;
        var (x, y, width, height) = Fit(area.Work, area.Dpi / 96.0);
        var me = Rect(hwnd);
        var there = !force && me.Left == x && me.Top == y && me.Right - me.Left == width && me.Bottom - me.Top == height;
        // Same place: only make sure it is still above other top-most windows.
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, width, height, SWP_NOACTIVATE | (there ? SWP_NOMOVE | SWP_NOSIZE : 0));
    }

    /// <summary>On that screen from now on, or gone.</summary>
    internal void Show(bool on, (RECT Work, uint Dpi) area)
    {
        if (!on) { Leave(); return; }
        if (hwnd == 0) new WindowInteropHelper(this).EnsureHandle();
        var coming = !Up;
        leaving = false;
        Place(area);
        if (!IsVisible) Show();
        Grow(coming);
        if (coming) Appear();
    }

    // ---- movement --------------------------------------------------------------------------------------------------

    protected static DoubleAnimation To(double value, double seconds) => new(value, TimeSpan.FromSeconds(Look.Motion() ? seconds : 0)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

    private void Appear()
    {
        Orb.Come(whole: Glass.Opacity >= 0.1);
        Glass.BeginAnimation(OpacityProperty, To(1, 0.16));
    }

    private void Leave()
    {
        if (!Up) return;
        leaving = true;
        Orb.Leave();
        var fade = To(0, Orb.Leaves);
        fade.Completed += (_, _) => { if (leaving) { leaving = false; Hide(); } };
        Glass.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>What it says has another size now.</summary>
    internal virtual void Grow(bool coming) { }

    /// <summary>Arabic and Hebrew read from the right, and their full stop stands on the left.</summary>
    internal static bool Rtl(string s) => s.FirstOrDefault(char.IsLetter) is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC';
}

/// <summary>
/// Takes the clicks of <see cref="Sheet.Retry"/>: a window as large as that button and nearly clear, for Windows sends a click through a sheet as a
/// whole or not at all. It never takes the keyboard.
/// </summary>
internal sealed class Press : Window
{
    private const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3, WM_LBUTTONDOWN = 0x201;
    /// <summary>In milliseconds. It stays that long after a click, or the second one of a double click would land in the app under it.</summary>
    private const int Twice = 300;
    private nint hwnd;
    private long pressed = -Twice;
    private bool wanted;

    public Press(Action act, string says = "Try again")
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
        Width = 10; Height = 10; Left = -32000; Top = -32000;
        Title = "Onyx";
        // Windows sends a click through what is wholly clear. The button is what a screen reader finds here; one that can have the focus would bring this window to the front.
        var button = new Button { Focusable = false, Style = Look.Style("Quiet"), Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        System.Windows.Automation.AutomationProperties.SetName(button, says);
        void Go() { if (wanted) { pressed = Environment.TickCount64; act(); } }
        button.Click += (_, _) => Go();
        Look.Wear(button);
        Look.Changed += () => Look.Wear(button);
        Content = button;
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)((long)GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST));
            Look.Protect(this);
            HwndSource.FromHwnd(hwnd)?.AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
            {
                handled |= message is WM_MOUSEACTIVATE or WM_LBUTTONDOWN;
                // Straight from Windows, so that it does not depend on where WPF believes the pointer to be.
                if (message == WM_LBUTTONDOWN) Go();
                return message == WM_MOUSEACTIVATE ? MA_NOACTIVATE : 0;
            });
        };
    }

    /// <param name="drawn">The button it lies on from now on. Null: there is none.</param>
    public async void Over(FrameworkElement? drawn)
    {
        wanted = drawn is not null && PresentationSource.FromVisual(drawn) is not null;
        if (!wanted)
        {
            if (!IsVisible) return;
            if (pressed + Twice - Environment.TickCount64 is > 0 and var rest) await Task.Delay((int)rest);
            if (!wanted) Hide();
            return;
        }
        if (hwnd == 0) new WindowInteropHelper(this).EnsureHandle();
        drawn!.UpdateLayout();
        var at = new Rect(drawn.PointToScreen(default), drawn.PointToScreen(new Point(drawn.ActualWidth, drawn.ActualHeight)));
        var (x, y, wide, high, me) = ((int)Math.Round(at.X), (int)Math.Round(at.Y), (int)Math.Round(at.Width), (int)Math.Round(at.Height), Rect(hwnd));
        if (IsVisible && (me.Left, me.Top, me.Right - me.Left, me.Bottom - me.Top) == (x, y, wide, high)) return;
        if (!IsVisible) Show();
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, wide, high, SWP_NOACTIVATE);
    }
}

/// <summary>
/// The middle of the screen: the orb, and under it what the owner says and what Onyx says to them. The orb stands still while the words below it
/// change.
/// </summary>
internal sealed class Stage : Sheet
{
    /// <summary>The share of the screen it may take, and how wide the lines are at most, also those of a short text: longer ones are hard to follow.</summary>
    private const double Share = 0.6, Widest = 700, Short = 560, Radius = 62, Between = 14;
    /// <summary>How wide the owner's own words may get before they go on in the next line.</summary>
    private const double Hearing = 520;
    /// <summary>What stands there until their first word.</summary>
    internal const string Listening = "Listening";
    /// <summary>At least so much is left free above it.</summary>
    private const double Least = 24;
    /// <summary>The bar takes so much at the bottom.</summary>
    public double BarRoom { private get; set; }
    public override Orb Orb { get; } = new(Radius, backed: true) { Margin = new Thickness(0, 0, 0, Between), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Answer answer = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel all;
    public TextBlock Words => answer.Words;
    private bool theirs;

    public Stage() : base(VerticalAlignment.Top)
    {
        Retry.Margin = new Thickness(0, 10, 0, 0);
        Glass.Children.Add(all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Children = { Orb, answer, Retry } });
        System.Windows.Automation.AutomationProperties.SetLiveSetting(Words, System.Windows.Automation.AutomationLiveSetting.Polite);
        Dress();
    }

    internal override void Dress() { base.Dress(); answer.Dress(); Orb.Show(Orb.Face, Orb.Mega); }

    /// <param name="heard">The owner says it. That stands without brackets, smaller than what is said to them.</param>
    /// <param name="retry">It can be tried again.</param>
    public void Say(string words, Face face, bool heard, bool retry = false)
    {
        Retry.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        theirs = heard;
        Words.FontSize = heard ? 16 : words.Length <= 170 ? 20 : 18;
        Words.LineHeight = Math.Round(Words.FontSize * 1.45);
        answer.Say(words, heard, heard && face == Face.Hears, face == Face.Wrong, over: Glass.Opacity > 0);
        Orb.Show(face, !heard && words.StartsWith(Engine.OfMega, StringComparison.Ordinal));
    }

    /// <summary>The next picture of the words. False: all stands still. See <see cref="Answer.Move"/>.</summary>
    public bool Come(double seconds, bool spoken, double? told) => answer.Move(seconds, spoken, told);

    private double before;
    /// <summary>The next picture of the orb, and of the bars that follow the owner's voice.</summary>
    public void Move(double seconds, double? loud, double heard)
    {
        Orb.Move(seconds, loud, heard);
        answer.Hear(seconds, heard, Math.Clamp(seconds - before, 0, 0.1));
        before = seconds;
    }

    /// <summary>Where the sheet begins. Short words stand in the middle, and longer ones go down from there. Only what would reach the bar begins higher.</summary>
    private double start;
    private static double Wide(double width, double zoom) => Math.Min(Math.Max(width * Share, Math.Min(width - 40, 460)), (Widest + 2 * Answer.Across) * zoom);

    protected override Rect Spot(double width, double height)
    {
        var wide = Wide(width, Zoom);
        return new Rect((width - wide) / 2 - Room, start - Room, wide + 2 * Room, height - start + Room);
    }

    protected override bool Set(double width, double height, double zoom)
    {
        all.LayoutTransform = new ScaleTransform(zoom, zoom);
        // Large text is there for the words, so the orb keeps its size and leaves them the room.
        var orb = 1 / zoom;
        Retry.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var beside = 2 * Answer.Across + answer.Lead;
        double wide = Wide(width, zoom) / zoom - beside, around = Orb.Height * orb + Between + 2 * Answer.UpDown + Retry.DesiredSize.Height, floor = height - Math.Max(BarRoom, 80) - 16, high = (floor - Least) / zoom - around;
        wide = Math.Min(wide - (theirs ? Answer.Bars : 0), theirs ? Hearing : Words.Text.Length <= 170 ? Short : Widest);
        Words.Width = double.NaN; Words.MaxHeight = double.PositiveInfinity;
        double High(double w) { Words.Measure(new Size(w + beside, double.PositiveInfinity)); return Words.DesiredSize.Height - 2 * Answer.UpDown; }
        var most = High(wide);
        // A long answer on a small screen: the words come first, and an orb of half its size or more gives them the room.
        if ((most - high) / Orb.Height + 0.001 is var less && less > 0.001 && less < orb / 2) { orb -= less; around -= Orb.Height * less; high += Orb.Height * less; }
        Orb.LayoutTransform = new ScaleTransform(orb, orb);
        // Lines of about the same length, and no single word on the last one.
        double low = 0, best = wide;
        if (!theirs && most > Words.LineHeight * 1.5)
            for (low = wide / 2; best - low > 4; ) { var half = (low + best) / 2; if (High(half) > most) low = half; else best = half; }
        High(best);
        // Whole pixels, or the last word finds no room.
        var line = Math.Min(wide, Math.Ceiling(Words.DesiredSize.Width - beside) + 1);
        Words.Width = line;
        Words.MaxHeight = Math.Max(Words.LineHeight * 2, Math.Floor(high / Words.LineHeight) * Words.LineHeight);
        answer.Placed(new Size(line, Math.Min(most, Words.MaxHeight)), wide);
        start = Math.Max(Least, Math.Min(height / 2 - 130 * zoom, floor - (Math.Min(most, Words.MaxHeight) + around) * zoom));
        return most <= high;
    }
}

/// <summary>
/// The bottom centre: the step that runs, and a line for each job when there are several, out of the way of the app that Onyx works in. While
/// hands-free is open and nothing else is said, it is only a small sphere, or that and a few small words when not every request is heard.
/// </summary>
internal sealed class Bar : Sheet
{
    private const double Gap = 24, Radius = 16, Small = 12;
    internal const double GrowSeconds = 0.16;
    private readonly Shadow shadow = new();
    /// <summary>The film itself.</summary>
    internal Cut Edge { get; } = new() { BorderThickness = new Thickness(1), CornerRadius = Corners };
    /// <summary>The share of the screen it may take from below. With large text the middle needs the rest.</summary>
    private const double Most = 0.35;
    internal const int MostRows = 4;

    /// <summary>The place of one job. The ring runs only while that job uses the owner's PC.</summary>
    private sealed class Row
    {
        /// <summary>An open ring that works, three dots that think, an arrow at work, a pause, one dot that waits, and the ring closed when it is done.</summary>
        private static readonly Geometry Works = Geometry.Parse("M6,1.8 A4.2,4.2 0 1 1 1.8,6"), Asks = Geometry.Parse("M3.2,3.7 A2.9,2.9 0 1 1 7.2,6.2 Q6,6.8 6,8 M6,10.9 L6,10.95"), Did = Geometry.Parse("M1.8,6 A4.2,4.2 0 1 1 10.2,6 A4.2,4.2 0 1 1 1.8,6 Z"),
            Thinks = Geometry.Parse("M1.6,6 L1.65,6 M6,6 L6.05,6 M10.4,6 L10.45,6"), Points = Geometry.Parse("M2.2,0.6 L10.6,7 L6.5,7.5 L4.2,11 Z"),
            Rests = Geometry.Parse("M3.6,2 L3.6,10 M8.4,2 L8.4,10"), Waits = Geometry.Parse("M6,6 L6.05,6");
        private readonly Path sign = new() { Width = 12, Height = 12, StrokeThickness = 1.9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        private readonly Ellipse ring = new() { Width = 9, Height = 9, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform() };
        public readonly TextBlock Text = new() { FontSize = 18, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontFamily = Look.Large };
        // One column of signs, also under an Arabic question. An Arabic name still reads from the right within its text.
        public readonly DockPanel Panel = new() { Visibility = Visibility.Collapsed, FlowDirection = FlowDirection.LeftToRight };
        private bool runs;
        public string? Label { get; private set; }

        public Row()
        {
            // As wide as the orb above it, so that all the words begin at one line.
            var mark = new Grid { Width = new Orb(Radius).Width, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Children = { new Grid { LayoutTransform = new ScaleTransform(1.3, 1.3), HorizontalAlignment = HorizontalAlignment.Center, Children = { ring, sign } } } };
            DockPanel.SetDock(mark, Dock.Left);
            Panel.Children.Add(mark); Panel.Children.Add(Text);
        }

        public void Fill(JobLine? line, bool first)
        {
            Panel.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
            Label = line?.Label;
            Pulse(line?.Doing == Doing.Hands);
            if (line is null) return;
            Panel.Margin = new Thickness(0, first ? 0 : 7, 0, 0);
            Text.Foreground = Calm.Light;
            Text.Inlines.Clear();
            Text.Inlines.Add(new System.Windows.Documents.Run(line.Label));
            Text.Inlines.Add(new System.Windows.Documents.Run("   " + line.Says) { Foreground = Calm.Soft });
            var (shape, shade) = line.Doing switch
            {
                Doing.Thinking => (Thinks, Look.Accent), Doing.Working => (Works, Look.Accent), Doing.Hands => (Points, Look.Accent),
                Doing.Pause => (Rests, Calm.Soft), Doing.Waiting => (Waits, Calm.Soft), Doing.NeedsYou => (Asks, Look.Warn), _ => (Did, Look.Accent),
            };
            sign.Data = shape;
            sign.Fill = shape == Points ? shade : null;
            sign.Stroke = shape == Points ? null : shade;
            ring.Fill = Look.Accent;
        }

        /// <summary>It moves up to its place from so far below.</summary>
        public void From(double below)
        {
            if (!Look.Motion()) return;
            var up = To(0, 0.18);
            up.From = below;
            Panel.RenderTransform = new TranslateTransform();
            Panel.RenderTransform.BeginAnimation(TranslateTransform.YProperty, up);
        }

        private void Pulse(bool on)
        {
            on &= Look.Motion();
            if (on == runs) return;
            runs = on;
            var size = (ScaleTransform)ring.RenderTransform;
            ring.BeginAnimation(OpacityProperty, on ? Forever(0.55, 0) : null);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) size.BeginAnimation(p, on ? Forever(1, 2.9) : null);
        }

        private static DoubleAnimation Forever(double from, double to)
        {
            var a = To(to, 1.25);
            a.From = from; a.RepeatBehavior = RepeatBehavior.Forever;
            // The window is drawn by the processor. This is smooth enough and costs half.
            Timeline.SetDesiredFrameRate(a, 30);
            return a;
        }
    }

    private readonly Row[] rows = Enumerable.Range(0, MostRows).Select(_ => new Row()).ToArray();
    /// <summary>Hands-free is open: a small sphere that breathes and answers to a voice, and still embers when it cannot hear the owner. It stays, whatever else is said.</summary>
    internal Orb Open { get; } = new(Small, backed: true, alive: true) { VerticalAlignment = VerticalAlignment.Center };
    public override Orb Orb { get; } = new(Radius) { Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    public TextBlock Words { get; } = new() { TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontFamily = Look.Large };
    private readonly Sign sign = new() { Margin = new Thickness(0, 0, 10, 0) };
    /// <summary>What is said, above the jobs.</summary>
    private readonly DockPanel said = new();
    private string? openWas;

    public Bar() : base(VerticalAlignment.Bottom)
    {
        Glass.Children.Add(shadow); Glass.Children.Add(Edge);
        DockPanel.SetDock(Orb, Dock.Left); DockPanel.SetDock(sign, Dock.Left); DockPanel.SetDock(Retry, Dock.Right);
        Retry.Margin = new Thickness(18, 4, 0, 4);
        foreach (var part in new UIElement[] { Orb, sign, Retry, Words }) said.Children.Add(part);
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { said } };
        foreach (var r in rows) all.Children.Add(r.Panel);
        Edge.Child = new DockPanel { Children = { Open, all } };
        System.Windows.Automation.AutomationProperties.SetLiveSetting(Words, System.Windows.Automation.AutomationLiveSetting.Polite);
        Dress();
    }

    internal override void Dress()
    {
        base.Dress(); sign.InvalidateVisual();
        Words.Foreground = Calm.Light;
        foreach (var r in rows) r.Text.Foreground = Calm.Light;
        shadow.InvalidateVisual(); Orb.Show(Orb.Face, Orb.Mega); Open.Show(Open.Face);
        Bare(!Open.Backed);
    }

    /// <summary>Only the small sphere: it has its own round ground, as the large one, and no glass.</summary>
    private void Bare(bool glass)
    {
        (Edge.Background, Edge.BorderBrush, Edge.Bracket) = glass ? (Calm.Glass, Calm.Line, 26) : (null, null, 0);
        shadow.Visibility = glass ? Visibility.Visible : Visibility.Hidden;
        Open.Backed = !glass;
    }

    /// <param name="words">The step that runs, or what is said when the middle is not the place for it. Null: only the jobs and the small sphere.</param>
    /// <param name="open"><see cref="Main.OpenMicStatus"/>.</param>
    /// <param name="beside">The middle says something. A few small words about the microphone would only distract from it, so the small sphere stands alone.</param>
    /// <param name="retry">The words tell of a failure that can be tried again.</param>
    /// <returns>False: there is nothing to show.</returns>
    public bool Say(string? words, Face face, IReadOnlyList<JobLine> lines, string? open, bool beside, bool retry = false)
    {
        sign.Visibility = words is not null && face == Face.Wrong ? Visibility.Visible : Visibility.Collapsed;
        Retry.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        // Hands-free can stay like this for hours (a call, a film), so its own words are small and quiet.
        var small = words is null && lines.Count == 0;
        if (small && !beside && open is not "Listening") words = open;
        // A finished job folds away: those below it close up from where they stood.
        var were = rows.Select(r => (r.Label, Y: r.Panel.Visibility == Visibility.Visible ? r.Panel.TranslatePoint(default, rows[0].Panel).Y : 0)).ToList();
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].Fill(i < lines.Count ? lines[i] : null, first: i == 0 && words is null);
            if (i < lines.Count && were.FindIndex(w => w.Label == lines[i].Label) is var was && was > i) rows[i].From(were[was].Y - were[i].Y);
        }
        said.Visibility = Words.Visibility = words is null ? Visibility.Collapsed : Visibility.Visible;
        if (words is not null)
        {
            Words.Text = words;
            Words.FontSize = small ? 12.5 : 18;
            Edge.FlowDirection = Rtl(words) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            Orb.Show(face, words.StartsWith(Engine.OfMega, StringComparison.Ordinal));
        }
        Orb.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        Open.Visibility = open is null ? Visibility.Collapsed : Visibility.Visible;
        DockPanel.SetDock(Open, small ? Dock.Left : Dock.Right);
        var bare = words is null && lines.Count == 0;
        Bare(!bare);
        // Where it has no ground of its own, the room of that is given back.
        Open.Margin = bare ? new Thickness(0) : small ? new Thickness(-5, -5, 5, -5) : new Thickness(11, -5, -5, -5);
        // With the corners of a window the smallest ones would be a diamond.
        Edge.CornerRadius = small ? new CornerRadius(8, 0, 8, 0) : Corners;
        Edge.Padding = bare ? new Thickness(0) : small ? new Thickness(12, 5, 14, 6) : words is null ? new Thickness(12, 13, 24, 14) : new Thickness(10, 6, 24, 6);
        if (open is not null && openWas is null) Open.Come();
        openWas = open;
        Open.Show(open is null or "Listening" or "Yes?" ? Face.Hears : Face.Wrong);
        return !bare || open is not null;
    }

    /// <summary>What it takes at the bottom of the screen now.</summary>
    public double High => Need().Height + Gap;
    /// <summary>The middle of the small sphere, from below, and its radius.</summary>
    internal static (double Up, double Radius) Waits => (Gap + Small * 1.42, Small);

    protected override Rect Spot(double width, double height)
    {
        var (wide, high) = (Math.Min(width, 820 * Zoom), height * Most);
        return new Rect((width - wide) / 2 - Room, height - Gap - high - Room, wide + 2 * Room, high + 2 * Room);
    }

    protected override bool Set(double width, double height, double zoom)
    {
        ((FrameworkElement)Edge.Child).LayoutTransform = new ScaleTransform(zoom, zoom);
        var most = Math.Min(650, (width - 60) / zoom - 121);
        foreach (var r in rows) r.Text.MaxWidth = most;
        foreach (var part in new UIElement[] { sign, Retry }) { part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); most -= part.DesiredSize.Width; }
        Words.MaxWidth = most;
        Words.MaxHeight = double.PositiveInfinity;
        var over = Need().Height - height * Most;
        if (over <= 0) return true;
        // A text that is too long even so goes on in three dots.
        Words.MaxHeight = Math.Max(30, Words.DesiredSize.Height - over / zoom);
        return false;
    }

    /// <summary>The size of the sheet with the words of now. Asked for the same room twice, an element gives its old size, though a part of it has changed.</summary>
    private Size Need()
    {
        Anew(Edge);
        Edge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Edge.DesiredSize;

        static void Anew(DependencyObject at)
        {
            (at as UIElement)?.InvalidateMeasure();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Anew(VisualTreeHelper.GetChild(at, i));
        }
    }

    private Size grown;
    private (Size From, double Since)? growth;

    /// <summary>From the size it has to the one that its lines need now, picture by picture (<see cref="Widen"/>). One that was gone comes in its new size.</summary>
    internal override void Grow(bool coming)
    {
        var (was, to) = (double.IsNaN(Glass.Width) ? grown : new Size(Glass.Width, Glass.Height), Need());
        if (to == grown && !coming) return;
        grown = to;
        growth = coming || !Look.Motion() || was == default || was == to ? null : (was, double.NaN);
        (Glass.Width, Glass.Height) = growth is null ? (double.NaN, double.NaN) : (was.Width, was.Height);
    }

    /// <summary>The next size on the way. False: it has the one it needs.</summary>
    internal bool Widen(double seconds)
    {
        if (growth is not { } g) return false;
        if (double.IsNaN(g.Since)) growth = g = g with { Since = seconds };
        var much = Look.Motion() ? Orb.Ease((seconds - g.Since) / GrowSeconds) : 1;
        if (much >= 1) { growth = null; (Glass.Width, Glass.Height) = (double.NaN, double.NaN); return false; }
        (Glass.Width, Glass.Height) = (g.From.Width + (grown.Width - g.From.Width) * much, g.From.Height + (grown.Height - g.From.Height) * much);
        return true;
    }
}
