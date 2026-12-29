using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static Onyx.App.Native;
using Drawing = System.Drawing;

namespace Onyx.App;

/// <summary>
/// The look is that of a control room: near black, hairlines, two corners cut at 45 degrees with a bracket of light, and cyan for what
/// is alive. In a contrast theme of Windows every colour is one of that theme.
/// </summary>
internal static partial class Look
{
    /// <summary>
    /// Every colour, and which one of Windows's own it is in a contrast theme (after the line: how much of it, of 255). Two colours are a run
    /// from top to bottom. The styles use the same names.
    /// </summary>
    private static readonly (string Name, string Ours, string Theirs)[] Colours =
    {
        // Near black, crisp thin lines, and what is alive, chosen or on is cyan. This is the one place for all of them.
        ("Ink", "#D8F8FF", "WindowText"),
        ("Soft", "#5AB8CC", "WindowText"),
        // Luminous: words on a row that is chosen.
        ("Lit", "#8FFCFF", "WindowText"),
        // The ground of the dashboard, and the bar that Windows draws above it.
        ("Back", "#00060A", "Window"),
        // The sheet in the middle of the screen and the bar below. Nothing blurs behind a window that lets clicks through, so it is nearly solid:
        // the letters of a page behind it must not show between its own.
        ("Panel", "#FA010D14 #FC00060A", "Window"),
        ("Ground", "#001F2E #00060A", "Window"),
        // What a panel is made of.
        ("Film", "#010D14", "Window"),
        ("Line", "#0D3347", "WindowText"),
        ("Rim", "#0D3347", "WindowText"),
        // The edge of what is filled in or switched: without it nobody sees where the field is, so it stands out 3 to 1.
        ("Edge", "#A600D4FF", "WindowText"),
        ("Accent", "#00D4FF", "HotTrack"),
        ("Warn", "#FFB65C", "WindowText"),
        // An ember for what speaks and marks a title, green for what listens or is on, red for what stops and what is wrong.
        ("Spark", "#FF6B00", "HotTrack"),
        ("Live", "#00FF88", "WindowText"),
        ("LiveFill", "#001E16", "Window"),
        ("Halt", "#FF3B6B", "WindowText"),
        ("Fill", "#1200D4FF", "Window"),
        ("Over", "#2600D4FF", "Highlight|64"),
        ("Track", "#003744", "WindowText|51"),
        ("On", "#00D4FF", "WindowText"),
        ("Knob", "#5AB8CC", "WindowText"),
        // On something that is filled with the accent.
        ("KnobOn", "#000C11", "Window"),
        // The one thing to press. Not filled in a contrast theme: against its highlight colour the keyboard ring could not be seen.
        ("Act", "#003744 #001F2E", "Window"),
        ("ActEdge", "#00D4FF", "Highlight"),
        ("OnAct", "#FFFFFF", "WindowText"),
        // What is chosen among others.
        ("Chosen", "#001F2E", "Highlight|64"),
        ("List", "#FF000C11", "Window"),
        ("Thumb", "#8000D4FF", "WindowText"),
    };

    // What Windows says. Fields, so that a check can say it.
    internal static Func<bool> Contrast = () => System.Windows.Forms.SystemInformation.HighContrast;
    internal static Func<string, Drawing.Color> Theirs = Drawing.Color.FromName;
    internal static Func<double> TextSize = () =>
    {
        try { return new global::Windows.UI.ViewManagement.UISettings().TextScaleFactor; }
        catch (Exception e) { Log("text size", e); return 1; }
    };

    private static string known = "";
    private static bool contrast;
    private static ResourceDictionary shades = Shades(false);
    private static global::Windows.UI.ViewManagement.UISettings? size;
    /// <summary>A contrast theme with a light ground.</summary>
    public static bool Light { get; private set; }
    /// <summary>"Text size" of Windows, 1 to 2.25. All that is in a window grows with the words.</summary>
    public static double Zoom { get; private set; } = 1;
    /// <summary>A contrast theme or the size of text changed. Windows that live as long as the app take it on; the others are built again when they open.</summary>
    public static event Action? Changed;

    /// <summary>Takes on what Windows says now.</summary>
    internal static void Reread()
    {
        var (high, zoom) = (Contrast(), Math.Clamp(TextSize(), 1, 2.25));
        // One contrast theme can follow another, so their colours count too.
        var now = $"{zoom} " + (high ? string.Join(' ', Colours.Select(c => Of(c.Theirs))) : "");
        if (now == known) return;
        known = now;
        (contrast, Zoom, Light) = (high, zoom, high && Theirs("Window").GetBrightness() > 0.5);
        shades = Shades(high);
        Changed?.Invoke();
    }

    /// <summary>From now on takes on a contrast theme and a text size as soon as the owner chooses them in Windows. Once, on the UI thread.</summary>
    public static void Follow()
    {
        var ui = Dispatcher.CurrentDispatcher;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => ui.BeginInvoke(Reread);
        try { size = new(); size.TextScaleFactorChanged += (_, _) => ui.BeginInvoke(Reread); }
        catch (Exception e) { Log("text size", e); }
    }

    private static Color Of(string theirs)
    {
        var parts = theirs.Split('|');
        var c = Theirs(parts[0]);
        return Color.FromArgb(parts.Length > 1 ? byte.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : (byte)255, c.R, c.G, c.B);
    }

    /// <summary>A contrast theme of Windows: only its own flat colours.</summary>
    public static bool Plain => contrast;
    public static Brush Ink => Shade("Ink");
    public static Brush Soft => Shade("Soft");
    /// <summary>The hairline round a plate: clear where the light falls, faint below.</summary>
    public static Brush Line => Shade("Line");
    public static Brush Accent => Shade("Accent");
    public static Brush Warn => Shade("Warn");
    public static readonly FontFamily Font = new("Bahnschrift, Segoe UI"), Head = new("Bahnschrift, Segoe UI"), Large = Head,
        // For numbers that change: all figures are as wide.
        Mono = new("Cascadia Mono, Consolas");
    public static Brush Shade(string name) => (Brush)shades[name];

    /// <summary>These lines stand on whole pixels of the screen, whatever its scale and that of what they are in. Undone with Pop.</summary>
    public static void Snap(DrawingContext d, double[] x, double[] y)
    {
        var lines = new GuidelineSet(x, y);
        lines.Freeze();
        d.PushGuidelineSet(lines);
    }

    internal static Geometry Cut(Rect r, CornerRadius c)
    {
        var most = Math.Max(0, Math.Min(r.Width, r.Height) / 2);
        var (a, b, d, e) = (Math.Min(c.TopLeft, most), Math.Min(c.TopRight, most), Math.Min(c.BottomRight, most), Math.Min(c.BottomLeft, most));
        var all = new StreamGeometry();
        using (var g = all.Open())
        {
            g.BeginFigure(new Point(r.Left + a, r.Top), true, true);
            g.PolyLineTo(new Point[] { new(r.Right - b, r.Top), new(r.Right, r.Top + b), new(r.Right, r.Bottom - d), new(r.Right - d, r.Bottom), new(r.Left + e, r.Bottom), new(r.Left, r.Bottom - e), new(r.Left, r.Top + a) }, true, false);
        }
        all.Freeze();
        return all;
    }

    private static ResourceDictionary Shades(bool high)
    {
        var all = new ResourceDictionary();
        foreach (var c in Colours)
        {
            var stops = high ? new[] { Of(c.Theirs) } : c.Ours.Split(' ').Select(s => (Color)ColorConverter.ConvertFromString(s)).ToArray();
            Brush b = stops.Length == 1 ? new SolidColorBrush(stops[0]) : new LinearGradientBrush(stops[0], stops[1], 90);
            b.Freeze();
            all[c.Name] = b;
        }
        return all;
    }

    /// <summary>
    /// Only the pill and the sheet in the middle are left out of screenshots and screen recordings, so the AI and recordings never see it. The console
    /// and the typed box stay visible, so the owner can share them when asking for help, but the console not while the camera is on. A refusal (older Windows) changes nothing.
    /// </summary>
    /// <param name="on">Off again: the control room is left out only while it shows the camera.</param>
    public static void Protect(Window w, bool on = true)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd != 0) _ = SetWindowDisplayAffinity(hwnd, on ? WDA_EXCLUDEFROMCAPTURE : 0);
    }

    /// <summary>Makes a window a plate of the console, without the frame of Windows: before it shows, and again when the colours change.</summary>
    /// <param name="width">How wide the plate is at the usual text size.</param>
    /// <param name="height">None: as high as its content.</param>
    public static void Dress(Window w, FrameworkElement inner, double width, double height = double.NaN)
    {
        // WPF refuses both once the window has shown, even when nothing changes.
        if (!w.AllowsTransparency) (w.WindowStyle, w.AllowsTransparency) = (WindowStyle.None, true);
        (w.Background, w.UseLayoutRounding, w.FontFamily, w.FontSize) = (Brushes.Transparent, true, Font, 13);
        w.Content = new Plate(inner);
        Paint(w, width, height);
    }

    /// <summary>Gives a dressed window the colours and the text size of now. It is never larger than the work area.</summary>
    public static void Paint(Window w, double width, double height = double.NaN)
    {
        w.Width = Math.Min((width + 2 * Plate.Room) * Zoom, SystemParameters.WorkArea.Width);
        if (!double.IsNaN(height)) w.Height = Math.Min((height + 2 * Plate.Room) * Zoom, SystemParameters.WorkArea.Height);
        Wear(w);
        w.Foreground = Ink;
        var plate = (Plate)w.Content;
        plate.LayoutTransform = new ScaleTransform(Zoom, Zoom);
        plate.Paint();
    }

    /// <summary>The styles and the colours they name.</summary>
    public static void Wear(FrameworkElement w)
    {
        w.Resources.MergedDictionaries.Clear();
        if (Styles() is { } s) w.Resources.MergedDictionaries.Add(s);
        w.Resources.MergedDictionaries.Add(shades);
    }
}

/// <summary>A border whose corners are cut at 45 degrees where another one's are round: <see cref="Border.CornerRadius"/> says how much.</summary>
public sealed class Cut : Border
{
    public static readonly DependencyProperty RingProperty = DependencyProperty.Register(nameof(Ring), typeof(bool), typeof(Cut), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The keyboard is on it: its line is twice as thick, and nothing in it moves.</summary>
    public bool Ring { get => (bool)GetValue(RingProperty); set => SetValue(RingProperty, value); }

    public static readonly DependencyProperty BracketProperty = DependencyProperty.Register(nameof(Bracket), typeof(double), typeof(Cut), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>How far a line of light runs on from the upper left corner and from the lower right one. 0: there is none.</summary>
    public double Bracket { get => (double)GetValue(BracketProperty); set => SetValue(BracketProperty, value); }

    protected override void OnRender(DrawingContext d)
    {
        // Whole pixels, else a hairline is a grey smear.
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var thick = BorderThickness.Left <= 0 ? 0 : Math.Max(1, Math.Floor((Ring ? 2 : BorderThickness.Left) * dpi)) / dpi;
        if (ActualWidth <= thick || ActualHeight <= thick) return;
        var pen = thick == 0 || BorderBrush is null ? null : new Pen(BorderBrush, thick);
        double w = ActualWidth, h = ActualHeight;
        Look.Snap(d, new[] { 0, thick, w - thick, w }, new[] { 0, thick, h - thick, h });
        d.DrawGeometry(Background, pen, Look.Cut(new Rect(thick / 2, thick / 2, w - thick, h - thick), CornerRadius));
        d.Pop();
        // The ring of the keyboard is whole.
        if (Bracket <= 0 || Ring) return;
        // Two pixels of a usual screen, inside the edge.
        var (t, from, to) = (Math.Round(2 * dpi) / dpi, CornerRadius.TopLeft, CornerRadius.BottomRight);
        var (across, down) = (Math.Min(Bracket, w / 2 - from), Math.Min(Bracket / 2, h / 2 - from));
        if (across <= 0 || down <= 0) return;
        Look.Snap(d, new[] { 0, t, w - t, w }, new[] { 0, t, h - t, h });
        var light = new Pen(Look.Accent, t);
        var lines = new StreamGeometry();
        using (var g = lines.Open())
        {
            var i = t / 2;
            g.BeginFigure(new Point(i, from + down), false, false);
            g.PolyLineTo(new Point[] { new(i, from), new(from, i), new(from + across, i) }, true, false);
            g.BeginFigure(new Point(w - i, h - to - down), false, false);
            g.PolyLineTo(new Point[] { new(w - i, h - to), new(w - to, h - i), new(w - to - across, h - i) }, true, false);
        }
        lines.Freeze();
        d.DrawGeometry(null, light, lines);
        d.Pop();
    }
}
