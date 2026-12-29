using System.Windows;
using System.Windows.Media;
using Onyx.Core;

namespace Onyx.App;

/// <summary>Pens, tints and letters that are made once and used for every picture. After a change of theme the brushes are others, so the old ones go.</summary>
internal static class Strokes
{
    private static readonly Dictionary<(Brush, double, double, bool), Pen> pens = new();
    private static readonly Dictionary<(Brush, double), Brush> tints = new();
    private static readonly Typeface figures = new(Look.Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    static Strokes() => Look.Changed += () => { pens.Clear(); tints.Clear(); };

    public static Brush Tint(Brush of, double much)
    {
        // A contrast theme has no halves of its colours.
        if (Look.Plain || much >= 1) return of;
        if (tints.TryGetValue((of, much), out var known)) return known;
        var b = of.Clone(); b.Opacity = much; b.Freeze();
        return tints[(of, much)] = b;
    }

    /// <param name="dotted">A row of round dots.</param>
    public static Pen Pen(Brush of, double thick, double much = 1, bool dotted = false)
    {
        if (pens.TryGetValue((of, thick, much, dotted), out var known)) return known;
        var pen = new Pen(Tint(of, much), thick);
        if (dotted) (pen.DashStyle, pen.DashCap, pen.StartLineCap) = (new DashStyle(new[] { 0.0, 3.2 }, 0), PenLineCap.Round, PenLineCap.Round);
        pen.Freeze();
        return pens[(of, thick, much, dotted)] = pen;
    }

    /// <summary>One point of the screen, in the units of what is drawn. The window says it when it learns its size, and all that has hairlines draws them anew.</summary>
    public static readonly DependencyProperty PixelProperty = DependencyProperty.RegisterAttached("Pixel", typeof(double), typeof(Strokes), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>A line, upright or level, with both of its edges on whole points of the screen: else it is a grey smear. On a small screen it is one point at least.</summary>
    public static void Hair(DrawingContext d, FrameworkElement on, Brush of, double x, double y, double wide, double high)
    {
        var least = (double)on.GetValue(PixelProperty);
        (wide, high) = (Math.Max(wide, least), Math.Max(high, least));
        d.PushGuidelineSet(new GuidelineSet(new[] { x, x + wide }, new[] { y, y + high }));
        d.DrawRectangle(of, null, new Rect(x, y, wide, high));
        d.Pop();
    }

    public static FormattedText Figures(Visual on, string text, double size, Brush of) =>
        new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, figures, size, of, VisualTreeHelper.GetDpi(on).PixelsPerDip);

    /// <summary>A piece of a circle.</summary>
    public static Geometry Arc(Point middle, double radius, double from, double wide)
    {
        Point On(double a) => new(middle.X + Math.Cos(a) * radius, middle.Y + Math.Sin(a) * radius);
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(On(from), false, false); c.ArcTo(On(from + wide), new Size(radius, radius), 0, wide > Math.PI, SweepDirection.Clockwise, true, false); }
        g.Freeze();
        return g;
    }
}

/// <summary>A round instrument: ticks, a ring that fills, and the value in it. It is open below.</summary>
internal sealed class Gauge : Drawn
{
    private const double Across = 82, From = Math.PI * 0.75, Wide = Math.PI * 1.5, Ring = 27, Full = 0.85;
    private static readonly Point middle = new(Across / 2, Across / 2);
    private static readonly Geometry track = Strokes.Arc(middle, Ring, From, Wide), ticks = Ticks(41, 35, 38), large = Ticks(9, 34, 40);
    private double share = double.NaN;
    private string text = "";
    private Geometry? filled;
    public override string Says => text;

    public Gauge() => (Width, Height, IsHitTestVisible) = (Across, Across - 6, false);

    /// <param name="share">0 to 1.</param>
    public void Show(double share, string text)
    {
        if (text == this.text && Math.Abs(share - this.share) < 0.004) return;
        (this.share, this.text) = (Math.Clamp(share, 0, 1), text);
        filled = this.share < 0.004 ? null : Strokes.Arc(middle, Ring, From, Wide * this.share);
        InvalidateVisual();
    }

    private static Geometry Ticks(int count, double inner, double outer)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < count; i++)
            {
                var a = From + Wide * i / (count - 1);
                c.BeginFigure(new(middle.X + Math.Cos(a) * inner, middle.Y + Math.Sin(a) * inner), false, false);
                c.LineTo(new(middle.X + Math.Cos(a) * outer, middle.Y + Math.Sin(a) * outer), true, false);
            }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext d)
    {
        d.DrawGeometry(null, Strokes.Pen(Look.Accent, 1, 0.35), ticks);
        d.DrawGeometry(null, Strokes.Pen(Look.Accent, 1.4, 0.8), large);
        d.DrawGeometry(null, Look.Plain ? Strokes.Pen(Look.Soft, 1) : Strokes.Pen(Look.Accent, 6, 0.14), track);
        d.DrawEllipse(null, Strokes.Pen(Look.Accent, 1, 0.3), middle, Ring - 6.5, Ring - 6.5);
        if (filled is not null) d.DrawGeometry(null, Strokes.Pen(share >= Full ? Look.Warn : Look.Accent, 6), filled);
        if (text.Length == 0) return;
        var words = Strokes.Figures(this, text, 13.5, Look.Ink);
        d.DrawText(words, new(middle.X - words.Width / 2, middle.Y - words.Height / 2));
    }
}

/// <summary>A small round light with a glow round it.</summary>
internal sealed class Lamp : FrameworkElement
{
    private Brush of = Brushes.Transparent;
    public Brush Of { get => of; set { if (ReferenceEquals(value, of)) return; of = value; InvalidateVisual(); } }
    public Lamp() => (Width, Height, VerticalAlignment, IsHitTestVisible) = (16, 16, VerticalAlignment.Center, false);
    protected override void OnRender(DrawingContext d)
    {
        if (!Look.Plain) { d.DrawEllipse(Strokes.Tint(of, 0.12), null, new(8, 8), 8, 8); d.DrawEllipse(Strokes.Tint(of, 0.25), null, new(8, 8), 5.6, 5.6); }
        d.DrawEllipse(of, null, new(8, 8), 3.4, 3.4);
    }
}

/// <summary>The line under the heading: a hairline, lit in the middle, with the ticks of a ruler that fade to both sides.</summary>
internal sealed class Horizon : FrameworkElement
{
    private const double Lit = 110, Step = 7;
    private const int Ticks = 48;
    public Horizon() => (Height, VerticalAlignment, IsHitTestVisible) = (9, VerticalAlignment.Bottom, false);
    protected override void OnRender(DrawingContext d)
    {
        var middle = ActualWidth / 2;
        Strokes.Hair(d, this, Strokes.Tint(Look.Accent, 0.35), 0, 8, ActualWidth, 1);
        for (var i = -Ticks; i <= Ticks; i++)
            // Eight shades, each made once.
            Strokes.Hair(d, this, Strokes.Tint(Look.Accent, Math.Ceiling((1 - Math.Abs(i) / (Ticks + 1.0)) * 8) / 10), middle + i * Step, i % 5 == 0 ? 1 : 4, 1, i % 5 == 0 ? 6 : 3);
        Strokes.Hair(d, this, Look.Accent, middle - Lit, 7, 2 * Lit, 2);
    }
}

/// <summary>The corners of a finder round the picture of the camera, and a cross in its middle while there is none.</summary>
internal sealed class Finder : FrameworkElement
{
    private bool empty = true;
    public bool Empty { get => empty; set { if (value == empty) return; empty = value; InvalidateVisual(); } }
    public Finder() => IsHitTestVisible = false;
    protected override void OnRender(DrawingContext d)
    {
        var (w, h, of) = (ActualWidth, ActualHeight, Strokes.Tint(Look.Accent, 0.9));
        if (w < 60 || h < 40) return;
        foreach (var (x, y) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            Strokes.Hair(d, this, of, x ? w - 24 : 6, y ? h - 7 : 6, 18, 1);
            Strokes.Hair(d, this, of, x ? w - 7 : 6, y ? h - 24 : 6, 1, 18);
        }
        if (!empty) return;
        d.DrawEllipse(null, Strokes.Pen(Look.Accent, 1, 0.3), new(w / 2, h / 2), 30, 30);
        foreach (var (x, y, wide, high) in new[] { (-38.0, 0.0, 16.0, 1.0), (22, 0, 16, 1), (0, -38, 1, 16), (0, 22, 1, 16) }) Strokes.Hair(d, this, Strokes.Tint(Look.Accent, 0.5), w / 2 + x, h / 2 + y, wide, high);
    }
}

/// <summary>What Onyx draws over the picture of the camera: a frame round each face, and the hand. The picture is a mirror, so this is too.</summary>
internal sealed class Marks : FrameworkElement
{
    private Seeing? seen;
    private static readonly int[][] Bones = { new[] { 0, 1, 2, 3, 4 }, new[] { 0, 5, 6, 7, 8 }, new[] { 5, 9, 10, 11, 12 }, new[] { 9, 13, 14, 15, 16 }, new[] { 13, 17, 18, 19, 20 }, new[] { 0, 17 } };
    public Marks() => IsHitTestVisible = false;
    public void Show(Seeing? now) { seen = now; InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        if (seen is not { } s || ActualWidth <= 0) return;
        var scale = ActualWidth / s.Frame.Wide;
        Point At(double x, double y) => new(ActualWidth - x * scale, y * scale);
        void Words(string text, Brush of, Point at) => d.DrawText(new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Look.Head, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 14, of, VisualTreeHelper.GetDpi(this).PixelsPerDip), at);
        foreach (var (box, owner) in s.Faces)
        {
            var pen = Strokes.Pen(owner ? Look.Shade("Live") : Look.Accent, 2);
            var (right, left) = (At(box.MinX, box.MinY), At(box.MaxX, box.MaxY));
            var r = new Rect(left.X, right.Y, right.X - left.X, left.Y - right.Y);
            var c = r.Width * 0.22;
            foreach (var (x, y, i, j) in new[] { (r.Left, r.Top, 1, 1), (r.Right, r.Top, -1, 1), (r.Left, r.Bottom, 1, -1), (r.Right, r.Bottom, -1, -1) })
            {
                d.DrawLine(pen, new(x, y), new(x + c * i, y));
                d.DrawLine(pen, new(x, y), new(x, y + c * j));
            }
            Words(owner ? "You" : "Someone else", pen.Brush, new(r.Left, Math.Max(0, r.Top - 20)));
        }
        if (s.Hand is not { } hand) return;
        var line = Strokes.Pen(Look.Accent, 2);
        foreach (var bone in Bones) for (var i = 1; i < bone.Length; i++) d.DrawLine(line, At(hand[bone[i - 1]].X, hand[bone[i - 1]].Y), At(hand[bone[i]].X, hand[bone[i]].Y));
        foreach (var p in hand) d.DrawEllipse(Look.Ink, null, At(p.X, p.Y), 3, 3);
    }
}
