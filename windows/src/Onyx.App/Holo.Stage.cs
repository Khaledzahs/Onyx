using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Onyx.App;

/// <summary>What stands round the sphere, layer by layer from the back to the front. A picture only moves them.</summary>
internal sealed partial class Holo
{
    /// <summary>In parts of the radius of the sphere: the ring round it, and the foot of the projector.</summary>
    private const double Orbit = 1.27, OrbitHigh = 0.3, Foot = 0.96, FootHigh = 0.2;
    private const int Bar = 34;

    private static Brush Cool => Look.Accent;
    /// <summary>What is cyan while all is well.</summary>
    private Brush Tone => face == Face.Wrong ? Look.Warn : Cool;

    private readonly VisualCollection layers;
    private readonly DrawingVisual ground = new(), auraCool = new(), auraWarm = new(), beam = new(), foot = new(), footArcs = new(), ringBack = new(), ball = new(), ringFront = new(), callouts = new();
    private readonly DrawingVisual[] ripples = { new(), new() };
    private readonly ScaleTransform[] ripple = { new(), new() };
    private readonly ScaleTransform auraSize = new();
    private readonly MatrixTransform tilt = new();
    private readonly Arc[] footTurns = { new(), new(), new(), new() };
    private readonly Arc orbitBack = new(), orbitFront = new();
    private readonly ContainerVisual bars = new();
    private readonly ScaleTransform[] barHigh = Enumerable.Range(0, 2 * Bar + 1).Select(_ => new ScaleTransform(1, 0)).ToArray();

    /// <summary>What it was drawn for. The offset is where it begins between two pixels.</summary>
    private (Size Size, double Pixel, double X, double Y) fitted;
    /// <summary>Real pixels in one unit, a hairline on whole ones, and how large all details are.</summary>
    private double pixel = 1, hair = 1, unit = 1;
    private double radius;
    private Point middle;
    private double floor, footAt;

    /// <summary>A part of an ellipse round (0, 0) that moves without being made anew.</summary>
    private sealed class Arc
    {
        private readonly PathFigure figure = new() { IsClosed = false, IsFilled = false };
        private readonly ArcSegment line = new() { SweepDirection = SweepDirection.Clockwise };
        public readonly PathGeometry Shape = new();
        public Arc() { figure.Segments.Add(line); Shape.Figures.Add(figure); }
        public void Turn(double wide, double high, double from, double to)
        {
            if (line.Size.Width != wide || line.Size.Height != high) line.Size = new Size(wide, high);
            Point On(double a) => new(Math.Cos(a) * wide, Math.Sin(a) * high);
            if (line.IsLargeArc != to - from > Math.PI) line.IsLargeArc = to - from > Math.PI;
            (figure.StartPoint, line.Point) = (On(from), On(to));
            // Else the round ends of one that has no length are a dot.
            if (line.IsStroked != to > from) line.IsStroked = to > from;
        }
    }

    /// <summary>Draws the stage again when its room, or where that lies on the pixels of the screen, is another one.</summary>
    private void Fit()
    {
        if (RenderSize.Width < 1 || RenderSize.Height < 1) return;
        Visual root = this;
        while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var at = root == this ? Matrix.Identity : (TransformToAncestor(root) as Transform)?.Value ?? Matrix.Identity;
        double Part(double v) => Math.Round((v * dpi - Math.Floor(v * dpi)) * 16) / 16 % 1;
        var now = (RenderSize, Math.Round(Math.Abs(at.M11) * dpi, 4), Part(at.OffsetX), Part(at.OffsetY));
        if (now == fitted || now.Item2 <= 0) return;
        fitted = now;
        Build();
    }

    /// <summary>The nearest edge between two pixels, or the middle of one for a line that is an odd number of them wide.</summary>
    private double Edge(double at, bool down, double thick = 0)
    {
        var (part, half) = (down ? fitted.Y : fitted.X, (int)Math.Round(thick * pixel) % 2 / 2.0);
        return (Math.Round(at * pixel + part - half) + half - part) / pixel;
    }
    private Point On(double x, double y, double thick = 0) => new(Edge(x, false, thick), Edge(y, true, thick));
    private double Whole(double thick) => Math.Max(1, Math.Round(thick * pixel)) / pixel;

    /// <summary>A contrast theme has no halves of its colours.</summary>
    private static Brush Part(Brush of, double much)
    {
        if (Look.Plain || much >= 1) return of;
        var b = of.Clone(); b.Opacity = much; b.Freeze();
        return b;
    }
    private static Pen Stroke(Brush of, double thick, double much = 1, PenLineCap end = PenLineCap.Flat) { var p = new Pen(Part(of, much), thick) { StartLineCap = end, EndLineCap = end }; p.Freeze(); return p; }
    private static Color Clear(Brush of, double much) { var c = Tint(of); return Color.FromArgb((byte)(255 * much), c.R, c.G, c.B); }
    /// <summary>A run of one colour between two points of the stage.</summary>
    private static Brush Run(Brush of, Point from, Point to, params (double At, double Much)[] stops)
    {
        var b = new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(Clear(of, s.Much), s.At))), from, to) { MappingMode = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }
    private static Brush Round(Brush of, params (double At, double Much)[] stops)
    {
        var b = new RadialGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(Clear(of, s.Much), s.At))));
        b.Freeze();
        return b;
    }

    private void Build()
    {
        if (fitted.Pixel <= 0) return;
        (pixel, hair) = (fitted.Pixel, Whole(Math.Floor(fitted.Pixel) / fitted.Pixel));
        var (wide, high) = (RenderSize.Width, RenderSize.Height);
        floor = high - Calm;
        layers.Clear(); bars.Children.Clear();
        // Less room than this has none for a stage.
        if (floor < 120 || wide < 240) { picture = null; radius = 0; return; }
        radius = Math.Min(floor * 0.268, wide * 0.19);
        unit = radius / 160;
        middle = On(wide / 2, floor * 0.345);
        footAt = Edge(Math.Min(floor * 0.79, middle.Y + radius * 1.62), true);
        foreach (var v in new Visual[] { ground, auraCool, auraWarm, foot, footArcs, ripples[0], ripples[1], beam, ringBack, ball, ringFront, callouts, bars }) layers.Add(v);

        using (var d = ground.RenderOpen()) Ground(d, wide, high);
        Glow(auraCool, Tone, true); Glow(auraWarm, Look.Shade("Spark"), false);
        Beam();
        FootLines();
        Rings();
        // Even, so that the middle lies between two pixels.
        var side = 2 * (int)Math.Ceiling(radius * Room * pixel);
        if (picture?.PixelWidth != side) { picture = new WriteableBitmap(side, side, 96, 96, PixelFormats.Pbgra32, null); pixels = new int[side * side]; }
        using (var d = ball.RenderOpen()) d.DrawImage(picture, new Rect(middle.X - side / 2 / pixel, middle.Y - side / 2 / pixel, side / pixel, side / pixel));
        Tell();
        Bars();
        Place();
    }

    private void Ground(DrawingContext d, double wide, double high)
    {
        var plain = Look.Plain;
        var horizon = Edge(middle.Y + radius * 0.66, true, hair);
        if (!plain)
        {
            // The light of the horizon, and the floor before it.
            var rise = 58 * unit;
            d.DrawRectangle(Run(Tone, new(0, horizon - rise), new(0, horizon), (0, 0), (0.6, 0.035), (1, 0.13)), null, new Rect(0, horizon - rise, wide, rise));
            d.DrawRectangle(Run(Tone, new(0, horizon), new(0, floor), (0, 0.05), (1, 0)), null, new Rect(0, horizon, wide, floor - horizon));
            var (far, near) = (new Point(0, horizon), new Point(0, high - 40));
            // Sideways it fades by the light of the brush, downwards by that of each line.
            var fan = new Pen(Run(Tone, far, near, (0, 0), (0.25, 0.09), (0.6, 0.07), (1, 0)), hair); fan.Freeze();
            var (from, way) = (new Point(middle.X, horizon - radius * 0.1), wide / 7);
            for (var i = -16; i <= 16; i++) d.DrawLine(fan, new(from.X + i * way * 0.1, horizon), new(from.X + i * way, near.Y));
            for (var i = 1; i < 12; i++)
            {
                var y = Edge(horizon + (near.Y - horizon) / Math.Pow(1.33, i), true, hair);
                var much = 0.12 * Math.Clamp((near.Y - y) / (near.Y - floor + 60), 0, 1) * Math.Min(1, (y - horizon) / (30 * unit));
                var row = new Pen(Run(Tone, new(0, 0), new(wide, 0), (0, much * 0.2), (0.5, much), (1, much * 0.2)), hair); row.Freeze();
                d.DrawLine(row, new(0, y), new(wide, y));
            }
        }
        var edge = new Pen(plain ? Tone : Run(Tone, new(0, 0), new(wide, 0), (0, 0.12), (0.5, 0.75), (1, 0.12)), hair); edge.Freeze();
        d.DrawLine(edge, new(0, horizon), new(wide, horizon));

        // The rulers at both sides.
        var (high0, low) = (floor * 0.07, floor * 0.97);
        var (small, large) = (Stroke(Tone, hair, 0.28), Stroke(Tone, hair, 0.7));
        foreach (var side in new[] { -1, 1 })
        {
            var x = Edge(side < 0 ? 14 * unit : wide - 14 * unit, false, hair);
            d.DrawLine(small, On(x, high0), On(x, low));
            for (var i = 0; i <= 50; i++)
            {
                var (y, big) = (Edge(high0 + (low - high0) * i / 50, true, hair), i % 5 == 0);
                d.DrawLine(big ? large : small, new(x, y), new(x - side * (big ? 11 : 5) * unit, y));
            }
        }

        // The field in which it stands.
        var (thick, arm) = (Whole(1.3 * unit), 30 * unit);
        var pen = Stroke(Tone, thick, 0.75);
        foreach (var (i, j) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            var p = On(middle.X + i * radius * 1.5, middle.Y + (j < 0 ? -radius * 1.14 : radius * 1.22), thick);
            Corner(d, pen, p, -i * arm, -j * arm);
        }
    }

    private static void Corner(DrawingContext d, Pen pen, Point at, double x, double y)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(new(at.X + x, at.Y), false, false); c.LineTo(at, true, false); c.LineTo(new(at.X, at.Y + y), true, false); }
        g.Freeze();
        d.DrawGeometry(null, pen, g);
    }

    /// <summary>The air round the sphere and a light at its edge, round (0, 0).</summary>
    private void Glow(DrawingVisual v, Brush of, bool air)
    {
        using (var d = v.RenderOpen())
            if (!Look.Plain)
            {
                if (air) d.DrawEllipse(Round(of, (0, 0.1), (0.55, 0.055), (1, 0)), null, new(), radius * 1.75, radius * 1.75);
                d.DrawEllipse(Round(of, (0, 0), (0.6, air ? 0.015 : 0), (0.9, 0.09), (0.955, air ? 0.13 : 0.3), (1, 0)), null, new(), radius * 1.06, radius * 1.06);
            }
        v.Transform = new TransformGroup { Children = { auraSize, new TranslateTransform(middle.X, middle.Y) } };
    }

    /// <summary>The light of the projector.</summary>
    private void Beam()
    {
        using var d = beam.RenderOpen();
        var (top, low) = (middle.Y + radius * 0.8, footAt);
        Point[] Sides(double share) => new Point[] { new(middle.X - radius * 0.62 * share, top), new(middle.X - radius * 0.19 * share, low), new(middle.X + radius * 0.19 * share, low), new(middle.X + radius * 0.62 * share, top) };
        var edge = Sides(1);
        if (Look.Plain) { d.DrawLine(Stroke(Tone, hair), edge[0], edge[1]); d.DrawLine(Stroke(Tone, hair), edge[2], edge[3]); return; }
        // Written point by point, once for a size: so faint a light in gradients one over the other gets stripes.
        var (wide, high) = ((int)(radius * 1.26 * pixel), (int)((low - top) * pixel));
        if (wide < 2 || high < 2) return;
        var (light, c, chance) = (new int[wide * high], Tint(Tone), new Random(5));
        for (var y = 0; y < high; y++)
        {
            var down = (y + 0.5) / high;
            var half = Mix(0.62, 0.19, down) * radius * pixel;
            for (var x = 0; x < wide; x++)
            {
                var aside = Math.Abs(x + 0.5 - wide / 2.0);
                var much = Math.Clamp(half - aside, 0, 1) * Math.Pow(down, 1.4) * (0.62 - 0.36 * Math.Pow(aside / half, 1.5));
                // A little chance hides the steps between two shades.
                int Shade(double of) => (int)Math.Clamp(of * much + chance.NextDouble(), 0, 255 * much);
                light[y * wide + x] = (int)(255 * much) << 24 | Shade(c.R) << 16 | Shade(c.G) << 8 | Shade(c.B);
            }
        }
        var cone = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Pbgra32, null, light, wide * 4);
        cone.Freeze();
        d.DrawImage(cone, new Rect(Edge(middle.X - wide / 2 / pixel, false), low - high / pixel, wide / pixel, high / pixel));
        var rim = new Pen(Run(Tone, new(0, top), new(0, low), (0, 0), (1, 0.8)), hair); rim.Freeze();
        d.DrawLine(rim, edge[0], edge[1]); d.DrawLine(rim, edge[3], edge[2]);
        d.DrawEllipse(Round(Tone, (0, 0.8), (0.45, 0.3), (1, 0)), null, new(middle.X, footAt), radius * 0.36, radius * 0.36 * FootHigh * 1.5);
    }

    private void FootLines()
    {
        var (thin, thick) = (Whole(1.2 * unit), Whole(2.6 * unit));
        double R(double share) => radius * Foot * share;
        using (var d = foot.RenderOpen())
        {
            if (!Look.Plain) d.DrawEllipse(Round(Tone, (0, 0.2), (0.6, 0.07), (1, 0)), null, new(), R(1.35), R(1.35) * FootHigh);
            foreach (var (share, much) in new[] { (1.0, 0.85), (0.72, 0.4), (0.46, 0.8) }) d.DrawEllipse(null, Stroke(Tone, thin, much), new(), R(share), R(share) * FootHigh);
            var (small, large) = (Stroke(Tone, hair, 0.35), Stroke(Tone, hair, 0.8));
            for (var i = 0; i < 96; i++)
            {
                var a = i * Tau / 96;
                Point At(double share) => new(Math.Cos(a) * R(share), Math.Sin(a) * R(share) * FootHigh);
                d.DrawLine(i % 8 == 0 ? large : small, At(1.05), At(i % 8 == 0 ? 1.13 : 1.09));
            }
        }
        using (var d = footArcs.RenderOpen())
            foreach (var (arc, i) in footTurns.Select((a, i) => (a, i)))
            {
                var of = i < 3 ? Look.Shade("Spark") : Tone;
                Lit(d, arc, of, thick, 1);
            }
        foreach (var v in new[] { foot, footArcs }) v.Offset = new Vector(middle.X, footAt);
        for (var i = 0; i < ripples.Length; i++)
        {
            using (var d = ripples[i].RenderOpen()) d.DrawEllipse(null, Stroke(Cool, thin), new(), R(1), R(1) * FootHigh);
            ripples[i].Transform = new TransformGroup { Children = { ripple[i], new TranslateTransform(middle.X, footAt) } };
        }
    }

    /// <summary>An arc and the light round it.</summary>
    private static void Lit(DrawingContext d, Arc arc, Brush of, double thick, double much)
    {
        if (!Look.Plain) foreach (var wide in new[] { 5.5, 4, 2.7, 1.7 }) d.DrawGeometry(null, Stroke(of, thick * wide, 0.065 * much, PenLineCap.Round), arc.Shape);
        d.DrawGeometry(null, Stroke(of, thick, much, PenLineCap.Round), arc.Shape);
    }

    private void Rings()
    {
        var (thin, thick) = (Whole(1.3 * unit), Whole(3 * unit));
        foreach (var (v, arc, front) in new[] { (ringBack, orbitBack, false), (ringFront, orbitFront, true) })
        {
            using (var d = v.RenderOpen())
            {
                var half = new Arc();
                half.Turn(radius * Orbit, radius * OrbitHigh, front ? 0 : Math.PI, front ? Math.PI : Tau);
                d.DrawGeometry(null, Stroke(Tone, thin, front ? 0.9 : 0.4), half.Shape);
                Lit(d, arc, Look.Shade("Spark"), thick, front ? 1 : 0.55);
            }
            v.Transform = tilt;
        }
    }

    // ---- what the PC does ------------------------------------------------------------------------------------------

    private static readonly FontFamily Digits = new("Cascadia Mono, Consolas");

    private void Tell()
    {
        using var d = callouts.RenderOpen();
        if (radius <= 0) return;
        // They grow with the text size of Windows as far as there is room beside the ring. Smaller than this nobody can read them.
        const double Wide = 136, High = 62;
        var room = middle.X - radius * Orbit * 1.08 - 30 * unit;
        var size = Math.Min(Math.Clamp(unit, 0.9, 2.4) * Look.Zoom, room / (Wide + 12));
        if (size < 0.9) return;
        var (thin, dots) = (Stroke(Tone, hair, 0.55), Stroke(Tone, hair, 0.8));
        for (var i = 0; i < told.Length; i++)
        {
            var (name, value, share) = told[i];
            if (value.Length == 0) continue;
            var (side, up) = (i < 2 ? -1 : 1, i % 2 == 0);
            // Those on the right stand a little higher, so the four are no table.
            var y = middle.Y + radius * (up ? side < 0 ? -0.66 : -0.8 : side < 0 ? 0.42 : 0.3);
            // Halfway between the ring and the ruler.
            var outer = middle.X + side * (radius * Orbit * 1.08 + (room - Wide * size) * 0.42 + Wide * size);
            var box = new Rect(On(side < 0 ? outer : outer - Wide * size, y - High * size / 2, hair), On(side < 0 ? outer + Wide * size : outer, y + High * size / 2, hair));
            var plate = Look.Cut(box, side < 0 ? new CornerRadius(9 * size, 0, 0, 0) : new CornerRadius(0, 9 * size, 0, 0));
            // Nearly solid, so nothing swims between the figures.
            d.DrawGeometry(Part(Look.Shade("List"), 0.85), null, plate);
            d.DrawGeometry(Look.Plain ? null : Part(Tone, 0.1), thin, plate);
            // What is on the side of the sphere is lit.
            var inner = side < 0 ? box.Right : box.Left;
            var bar = Whole(3 * size);
            d.DrawRectangle(Tone, null, new Rect(Edge(side < 0 ? inner - bar : inner, false), box.Top + 10 * size, bar, box.Height - 20 * size));

            var left = box.Left + (side < 0 ? 12 : 16) * size;
            Spaced(d, name, left, box.Top + 7 * size, 13.5 * size, Tone);
            var text = Letters(value, 21 * size, Look.Ink, Digits);
            d.DrawText(text, new(left, box.Top + 25 * size));
            if (share is { } full)
            {
                var (from, all, line) = (Edge(left, false), box.Width - 28 * size, Whole(2 * size));
                var at = Edge(box.Bottom - 9 * size, true);
                d.DrawRectangle(Part(Tone, 0.22), null, new Rect(from, at, all, Look.Plain ? hair : line));
                d.DrawRectangle(Tone, null, new Rect(from, at - (Look.Plain ? line : 0), all * Math.Clamp(full, 0, 1), Look.Plain ? 2 * line : line));
            }

            // The leader: level at the box, then over to the sphere.
            var start = new Point(inner, Edge(box.Top + box.Height / 2, true, hair));
            var end = new Point(middle.X + side * radius * (up ? 0.74 : 0.84), middle.Y + radius * (up ? side < 0 ? -0.36 : -0.52 : side < 0 ? 0.28 : 0.2));
            var knee = new Point(start.X - side * Math.Abs(end.X - start.X) * 0.38, start.Y);
            d.DrawLine(dots, start, knee); d.DrawLine(dots, knee, end);
            if (!Look.Plain) d.DrawEllipse(Round(Tone, (0, 0.55), (1, 0)), null, end, 8 * unit, 8 * unit);
            d.DrawEllipse(Look.Ink, null, end, 2.4 * unit, 2.4 * unit);
        }
    }

    private FormattedText Letters(string text, double size, Brush of, FontFamily font) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, of, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Spaced(DrawingContext d, string text, double x, double y, double size, Brush of)
    {
        foreach (var c in text)
        {
            var one = Letters(c.ToString(), size, of, Look.Head);
            d.DrawText(one, new(x, y));
            x += one.WidthIncludingTrailingWhitespace + size * 0.12;
        }
    }

    // ---- the voice -------------------------------------------------------------------------------------------------

    /// <summary>The bars of the voice, one unit high each and stretched for a picture. Below the line stands their reflection.</summary>
    private void Bars()
    {
        bars.Children.Clear();
        if (radius <= 0) return;
        var of = speaks ? Look.Shade("Spark") : Tone;
        var step = Math.Max(3, Math.Round(5.4 * unit * pixel)) / pixel;
        var wide = Math.Max(2, Math.Round(step * pixel * 0.62)) / pixel;
        for (var i = 0; i < barHigh.Length; i++)
        {
            var far = Math.Abs(i - Bar) / (double)Bar;
            var v = new DrawingVisual();
            var much = 1 - 0.75 * far * far;
            using (var d = v.RenderOpen())
            {
                d.DrawRectangle(Part(of, much), null, new Rect(0, -1, wide, 1));
                if (!Look.Plain) d.DrawRectangle(Part(of, much * 0.3), null, new Rect(0, 0, wide, 0.55));
            }
            v.Transform = barHigh[i];
            var one = new ContainerVisual { Children = { v }, Offset = new Vector(Edge(middle.X - wide / 2, false) + (i - Bar) * step, Edge(floor - 20 * unit, true)) };
            bars.Children.Add(one);
        }
    }

    // ---- one picture -----------------------------------------------------------------------------------------------

    /// <summary>Puts everything where it is now.</summary>
    private void Place()
    {
        if (radius <= 0) return;
        // With the animations of Windows off nobody moves it, so nothing may be left of how it moved: one good picture of each state.
        var still = !Look.Motion();
        if (still) (air, second, warm, level, phase, spin) = (Air.Of(face), mega ? 1 : 0, speaks ? 1 : 0, 0, 0, 0.5);
        Sphere(still);
        var loud = level;

        if (!Look.Plain)
        {
            var breath = 0.5 + 0.5 * Math.Sin(phase * Tau / 5.2);
            var glow = 0.78 + 0.12 * breath + 0.3 * loud;
            (auraCool.Opacity, auraWarm.Opacity) = (Math.Min(1, glow), warm * loud);
            // It flickers a little.
            beam.Opacity = Math.Min(1, 0.74 + 0.05 * breath + 0.03 * Math.Sin(phase * 17) * Math.Sin(phase * 5.3) + 0.3 * loud);
        }
        auraSize.ScaleX = auraSize.ScaleY = air.Open * (1 + 0.05 * loud);

        // Listening opens the ring, and the voice of Onyx makes its arc longer.
        var around = Matrix.Identity;
        around.Scale(air.Open, air.Open * (1 + 1.6 * (air.Open - 1)));
        around.Rotate(-6);
        around.Translate(middle.X, middle.Y);
        tilt.Matrix = around;
        var (from, wider) = (spin % Tau, 0.85 + 1.5 * warm * level + 0.5 * air.Breath);
        var (across, down) = (radius * Orbit, radius * OrbitHigh);
        void Half(Arc arc, double begins)
        {
            // Less than half a turn, so it meets each half once.
            var start = from > begins + Math.PI ? from - Tau : from;
            var (a, b) = (Math.Clamp(start, begins, begins + Math.PI), Math.Clamp(start + wider, begins, begins + Math.PI));
            arc.Turn(across, down, a, b);
        }
        Half(orbitFront, 0); Half(orbitBack, Math.PI);

        for (var i = 0; i < footTurns.Length; i++)
        {
            var at = i < 3 ? -spin * 0.7 + i * Tau / 3 + (i == 1 ? 0.4 : 0) : spin * 1.3;
            var share = radius * Foot * (i < 3 ? 1 : 0.72);
            footTurns[i].Turn(share, share * FootHigh, at, at + (i switch { 0 => 0.75, 1 => 0.45, 2 => 0.6, _ => 1.1 }) + 0.5 * warm * level);
        }
        for (var i = 0; i < ripple.Length; i++)
        {
            // From the middle outwards, as strong as the voice. A question calls with them.
            var way = (phase / 1.6 + i * 0.5) % 1;
            ripple[i].ScaleX = ripple[i].ScaleY = 0.45 + 1.15 * way;
            ripples[i].Opacity = Look.Plain || still ? 0 : Math.Max(loud, 0.8 * air.Breath) * (1 - way);
        }

        var most = 38 * unit;
        for (var i = 0; i < barHigh.Length; i++)
        {
            var far = Math.Abs(i - Bar);
            // Its own height, so that a held tone is no block.
            var voice = Before(far * 0.024) * (0.82 + 0.18 * Math.Cos(far * 2.4)) * (1 - 0.5 * far / Bar);
            var tall = Math.Max(1, Math.Round(most * voice * pixel)) / pixel;
            if (barHigh[i].ScaleY != tall) barHigh[i].ScaleY = tall;
        }
    }
}
