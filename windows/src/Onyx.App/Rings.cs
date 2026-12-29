using System.Windows;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>
/// The rings of the opening and of the reactor core, one round the other. Their lines are made once, for a radius of 100, and a picture only turns and sizes
/// them, so that they cost next to nothing.
/// </summary>
internal static class Rings
{
    /// <summary>How many there are, from the inside out. Each can be at its own point of its way in.</summary>
    public const int Count = 7;
    /// <summary>In radii: how far the outermost reaches.</summary>
    public const double Reach = 2.0;
    private static readonly Point zero = new(0, 0);

    private static readonly Geometry hexagon = Corners(6, 116), broken = Pieces(130, (0, 1.3), (1.75, 1.0), (3.4, 1.9)), thin = Pieces(137, (0.5, 2.3), (3.6, 1.6)), ticks = Ticks(72, 146, 151), large = Ticks(12, 144, 154),
        scale = Ticks(180, 184, 187), bold = Ticks(36, 182, 189), embers = Pieces(174, (0.3, 0.55), (0.3 + Math.PI, 0.55)), brackets = Pieces(196, (-0.22, 0.44), (Math.PI / 2 - 0.22, 0.44), (Math.PI - 0.22, 0.44), (1.5 * Math.PI - 0.22, 0.44));
    private const int Parts = 40;
    private static readonly Geometry[] parts = Enumerable.Range(0, Parts).Select(i => Strokes.Arc(zero, 163, i * 2 * Math.PI / Parts, 2 * Math.PI / Parts * 0.68)).ToArray();

    private static Geometry Lines(Action<StreamGeometryContext> draw) { var g = new StreamGeometry(); using (var c = g.Open()) draw(c); g.Freeze(); return g; }
    private static Point On(double a, double r) => new(Math.Cos(a) * r, Math.Sin(a) * r);
    private static Geometry Corners(int count, double r) => Lines(c => { for (var i = 0; i < count; i++) if (i == 0) c.BeginFigure(On(0, r), false, true); else c.LineTo(On(i * 2 * Math.PI / count, r), true, false); });
    private static Geometry Pieces(double r, params (double From, double Wide)[] all) =>
        Lines(c => { foreach (var (from, wide) in all) { c.BeginFigure(On(from, r), false, false); c.ArcTo(On(from + wide, r), new Size(r, r), 0, wide > Math.PI, SweepDirection.Clockwise, true, false); } });
    private static Geometry Ticks(int count, double inner, double outer) =>
        Lines(c => { for (var i = 0; i < count; i++) { var a = i * 2 * Math.PI / count; c.BeginFigure(On(a, inner), false, false); c.LineTo(On(a, outer), true, false); } });

    /// <param name="r">The radius of what stands in the middle of them.</param>
    /// <param name="t">In seconds. They turn with it.</param>
    /// <param name="grown">How far each is there, 0 to 1.</param>
    /// <param name="tone">What is cyan while all is well.</param>
    /// <param name="loud">A voice, 0 to 1: it lights the lines and turns the embers.</param>
    public static void Draw(DrawingContext d, Point middle, double r, double t, Func<int, double> grown, Brush tone, double loud = 0)
    {
        var ember = Look.Shade("Spark");
        void Ring(int which, double turns, Action draw)
        {
            var g = Math.Clamp(grown(which), 0, 1);
            if (g <= 0) return;
            // They come out of the middle with a swing.
            var size = r / 100 * (0.55 + 0.45 * g);
            d.PushTransform(new MatrixTransform(new Matrix(size, 0, 0, size, middle.X, middle.Y)));
            d.PushTransform(new RotateTransform(t * turns + (1 - g) * (turns < 0 ? 140 : -140)));
            if (!Look.Plain) d.PushOpacity(g);
            draw();
            if (!Look.Plain) d.Pop();
            d.Pop(); d.Pop();
        }
        Ring(0, 5, () => { d.DrawGeometry(null, Strokes.Pen(tone, 1.1, 0.55), hexagon); });
        Ring(1, -26, () => d.DrawGeometry(null, Strokes.Pen(tone, 3.2, 0.9), broken));
        Ring(1, 34, () => d.DrawGeometry(null, Strokes.Pen(tone, 1, 0.5), thin));
        Ring(2, 9, () =>
        {
            foreach (var lean in new[] { -28.0, 28 }) { d.PushTransform(new RotateTransform(lean - t * 9)); d.DrawEllipse(null, Strokes.Pen(tone, 0.9, 0.5), zero, 158, 48); d.Pop(); }
        });
        Ring(3, -4, () => { d.DrawGeometry(null, Strokes.Pen(tone, 0.9, 0.5), ticks); d.DrawGeometry(null, Strokes.Pen(tone, 1.6, 0.9), large); });
        Ring(4, 0, () =>
        {
            // A light runs round, with a tail behind it.
            var at = t * 0.42 % 1 * Parts;
            for (var i = 0; i < Parts; i++)
            {
                var behind = (at - i + Parts) % Parts / Parts;
                d.DrawGeometry(null, Strokes.Pen(tone, 5, behind < 0.1 ? 1 : behind < 0.2 ? 0.65 : behind < 0.35 ? 0.4 : loud > 0.3 ? 0.3 : 0.16), parts[i]);
            }
        });
        Ring(5, 22 + 60 * loud, () => d.DrawGeometry(null, Strokes.Pen(ember, 3.4), embers));
        Ring(6, 2, () => { d.DrawGeometry(null, Strokes.Pen(tone, 0.8, 0.4), scale); d.DrawGeometry(null, Strokes.Pen(tone, 1.1, 0.7), bold); });
        Ring(6, 0, () => d.DrawGeometry(null, Strokes.Pen(tone, 1.8, 0.9), brackets));
    }

    /// <summary>Light that fades out from the middle of a circle. Frozen: make it once.</summary>
    public static Brush Glow(Brush of, params (double At, double Much)[] stops)
    {
        var c = of is SolidColorBrush s ? s.Color : Colors.White;
        var b = new RadialGradientBrush(new GradientStopCollection(stops.Select(x => new GradientStop(Color.FromArgb((byte)(255 * x.Much), c.R, c.G, c.B), x.At))));
        b.Freeze();
        return b;
    }
}

/// <summary>The other thing that can stand in the middle of the dashboard: a reactor core, whose heat is the voice.</summary>
internal sealed class Reactor : FrameworkElement
{
    /// <summary>The state and the words stand on so much of its lowest part.</summary>
    public double Calm { get; init; }
    private const int Coils = 10;
    private static readonly Geometry coil = Coil();
    private Face face;
    private bool mega, shown;
    private double t, last = double.NaN, level;
    private Brush? of, glow, hot;

    public Reactor() => (IsHitTestVisible, ClipToBounds) = (false, true);

    private static Geometry Coil()
    {
        const double wide = Math.PI / Coils * 0.74;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            Point On(double a, double r) => new(Math.Cos(a) * r, Math.Sin(a) * r);
            c.BeginFigure(On(-wide, 88), true, true);
            c.ArcTo(On(wide, 88), new Size(88, 88), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(On(wide * 0.8, 58), true, true);
            c.ArcTo(On(-wide * 0.8, 58), new Size(58, 58), 0, false, SweepDirection.Counterclockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    public void Show(Face face, bool mega) { if (shown && face == this.face && mega == this.mega) return; (this.face, this.mega, shown) = (face, mega, true); InvalidateVisual(); }

    /// <param name="loud">How loud Onyx speaks. Null: it is silent.</param>
    public void Move(double seconds, double? loud, double heard)
    {
        var passed = double.IsNaN(last) ? 0 : Math.Clamp(seconds - last, 0, 0.15);
        last = seconds;
        if (!IsVisible) return;
        // It works faster than it waits.
        t += passed * (face == Face.Works ? 2.6 : face == Face.Wrong ? 0.3 : 1);
        var to = Math.Sqrt(Math.Clamp(loud ?? (face == Face.Hears ? heard : 0), 0, 1));
        level += (to - level) * (1 - Math.Exp(-passed / (to > level ? 0.03 : 0.09)));
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        var (wide, high) = (ActualWidth, ActualHeight - Calm);
        if (wide < 160 || high < 120) return;
        var tone = face == Face.Wrong ? Look.Warn : mega ? Look.Shade("Spark") : Look.Accent;
        if (!ReferenceEquals(tone, of)) (of, glow, hot) = (tone, Rings.Glow(tone, (0, 0.42), (0.35, 0.16), (1, 0)), Rings.Glow(Look.Shade("Lit"), (0, 1), (0.35, 0.75), (0.6, 0.25), (1, 0)));
        var middle = new Point(wide / 2, high / 2);
        var r = Math.Min(wide, high) / 2 / Rings.Reach * 0.98;
        if (!Look.Plain) d.DrawEllipse(glow, null, middle, r * (2.1 + 0.5 * level), r * (2.1 + 0.5 * level));
        Rings.Draw(d, middle, r, t, _ => 1, tone, level);
        var breath = 0.5 + 0.5 * Math.Sin(t * 1.7);
        d.PushTransform(new MatrixTransform(r / 100, 0, 0, r / 100, middle.X, middle.Y));
        d.DrawEllipse(null, Strokes.Pen(tone, 2, 0.8), default, 97, 97);
        d.DrawEllipse(null, Strokes.Pen(tone, 1.2, 0.5), default, 50, 50);
        for (var i = 0; i < Coils; i++)
        {
            d.PushTransform(new RotateTransform(i * 360.0 / Coils + t * 6));
            d.DrawGeometry(Strokes.Tint(tone, level > 0.55 ? 0.65 : level > 0.25 ? 0.4 : 0.22), Strokes.Pen(tone, 1.3, 0.85), coil);
            d.Pop();
        }
        var core = 30 + 5 * breath + 16 * level;
        if (Look.Plain) d.DrawEllipse(tone, null, default, 18, 18); else { d.DrawEllipse(hot, null, default, core * 1.5, core * 1.5); d.DrawEllipse(Look.Shade("Lit"), null, default, core * 0.42, core * 0.42); }
        d.Pop();
    }
}

/// <summary>Soft lights that float up through the stage. Each has its own way, size and time.</summary>
internal sealed class Motes : FrameworkElement
{
    private static readonly (double X, double Y, double Size, double Speed, double Sway)[] all = Make();
    private double t;
    private Brush? of, glow;
    public Motes() => (IsHitTestVisible, ClipToBounds) = (false, true);
    private static (double, double, double, double, double)[] Make()
    {
        var r = new Random(7);
        return Enumerable.Range(0, 26).Select(_ => (r.NextDouble(), r.NextDouble(), 3 + r.NextDouble() * r.NextDouble() * 13, 0.012 + r.NextDouble() * 0.022, r.NextDouble() * 6.28)).ToArray();
    }
    public void Move(double seconds) { t = seconds; if (IsVisible) InvalidateVisual(); }
    protected override void OnRender(DrawingContext d)
    {
        if (Look.Plain) return;
        if (!ReferenceEquals(of, Look.Accent)) (of, glow) = (Look.Accent, Rings.Glow(Look.Accent, (0, 0.34), (0.4, 0.12), (1, 0)));
        foreach (var (x, y, size, speed, sway) in all)
        {
            var at = 1 - (y + t * speed) % 1;
            // Out of the dark and into it again, so none is cut off.
            d.PushOpacity(Math.Sin(at * Math.PI));
            d.DrawEllipse(glow, null, new((x + 0.02 * Math.Sin(t * 0.4 + sway)) * ActualWidth, at * ActualHeight), size, size);
            d.Pop();
        }
    }
}

/// <summary>How much came and went over the network in the last minute or so. Its height is that of the busiest second in it.</summary>
internal sealed class Graph : Drawn
{
    private const int Most = 60;
    private readonly List<double> values = new();
    private string text = "";
    public override string Says => text;
    public Graph() => (MinHeight, IsHitTestVisible) = (46, false);
    public void Add(double value) { values.Add(value); if (values.Count > Most) values.RemoveAt(0); text = "Most " + Load.Rate(values.Max()); InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        var (w, h) = (ActualWidth, ActualHeight);
        for (var i = 1; i <= 3; i++) Strokes.Hair(d, this, Strokes.Tint(Look.Accent, 0.14), 0, h * i / 4, w, 1);
        for (var i = 1; i < 6; i++) Strokes.Hair(d, this, Strokes.Tint(Look.Accent, 0.1), w * i / 6, 0, 1, h);
        Strokes.Hair(d, this, Strokes.Tint(Look.Accent, 0.5), 0, h - 1, w, 1);
        if (values.Count < 2) return;
        var top = Math.Max(10, values.Max());
        Point At(int i) => new(w - (values.Count - 1 - i) * w / (Most - 1), h - 2 - values[i] / top * (h - 16));
        var (line, body) = (new StreamGeometry(), new StreamGeometry());
        using (var c = line.Open()) { c.BeginFigure(At(0), false, false); for (var i = 1; i < values.Count; i++) c.LineTo(At(i), true, true); }
        using (var c = body.Open()) { c.BeginFigure(new(At(0).X, h - 1), true, true); for (var i = 0; i < values.Count; i++) c.LineTo(At(i), false, true); c.LineTo(new(w, h - 1), false, true); }
        line.Freeze(); body.Freeze();
        if (!Look.Plain) d.DrawGeometry(Strokes.Tint(Look.Accent, 0.16), null, body);
        d.DrawGeometry(null, Strokes.Pen(Look.Accent, 1.4), line);
        var says = Strokes.Figures(this, text.ToUpperInvariant(), 9.5, Look.Soft);
        d.DrawText(says, new(w - says.Width, 0));
    }
}

/// <summary>The dashed edge of the place where a file can be dropped, with two corners cut.</summary>
internal sealed class Dashes : FrameworkElement
{
    private Brush of = Brushes.Transparent;
    public Brush Of { get => of; set { if (ReferenceEquals(value, of)) return; of = value; InvalidateVisual(); } }
    public Dashes() => IsHitTestVisible = false;
    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 20 || ActualHeight < 20) return;
        var pen = new Pen(of, 1) { DashStyle = new DashStyle(new[] { 5.0, 4.0 }, 0) };
        pen.Freeze();
        d.DrawGeometry(null, pen, Look.Cut(new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1), new CornerRadius(8, 0, 8, 0)));
    }
}
