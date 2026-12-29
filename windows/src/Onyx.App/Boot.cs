using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>
/// The opening: a line of light, dots that fly together to the mark of Onyx, rings that build themselves round it, the name, and what is ready. Then it
/// bursts and the dashboard stands behind it. It lies over a dashboard that works already, holds nothing up, and any key or click ends it.
/// </summary>
internal sealed class Boot : Drawn
{
    /// <summary>In seconds: when the dots are together, when it opens onto the dashboard, and when it is gone.</summary>
    internal const double Lands = 1.55, Opens = 4.1, Lasts = 4.85;
    /// <param name="Says">"READY", or what it still waits for.</param>
    internal sealed record Part(string Name, string Says, bool Ready);

    private readonly Func<IReadOnlyList<Part>> parts;
    private readonly string version;
    private readonly Pacer clock;
    private double began = double.NaN, at;
    private bool opened, over;
    /// <summary>It opens: what lies under it may come in. And it is gone.</summary>
    public event Action? Opened, Over;

    private static readonly (double X, double Y, double Radius, double Light, double From, double Far, double Late)[] dots = Dots();
    private static readonly (double Angle, double Far, double Speed, double Size)[] sparks = Sparks();
    private Brush? glow, heat, ground;
    private readonly Dictionary<(string, double, bool), (Geometry Shape, double Wide)> written = new();

    /// <param name="parts">What is ready at this moment. Asked for with every picture.</param>
    public Boot(string version, Func<IReadOnlyList<Part>> parts)
    {
        (this.version, this.parts, clock) = (version, parts, new(Move));
        (ClipToBounds, Focusable) = (true, false);
        PreviewMouseDown += (_, e) => { End(); e.Handled = true; };
        Unloaded += (_, _) => Leave();
    }
    public override string Says => "Onyx is starting up";

    /// <summary>The moment that is drawn, in seconds. A check sets it.</summary>
    internal double At { get => at; set { at = value; InvalidateVisual(); } }

    /// <summary>Nothing of the dashboard is seen through it.</summary>
    public bool Covers => !opened;

    public void Play() { Opacity = 1; clock.On = true; }

    /// <summary>The owner does not want to wait: it opens now.</summary>
    public void End() { if (!double.IsNaN(began) && at < Opens) began -= Opens - at; else if (double.IsNaN(began)) Leave(); }

    private void Move(double seconds)
    {
        if (double.IsNaN(began)) began = seconds;
        at = seconds - began;
        if (at >= Opens && !opened) { opened = true; Opened?.Invoke(); }
        if (at >= Lasts) { Leave(); return; }
        InvalidateVisual();
    }

    private void Leave()
    {
        clock.On = false;
        if (over) return;
        over = true;
        if (!opened) { opened = true; Opened?.Invoke(); }
        Over?.Invoke();
    }

    // ---- what flies ----------------------------------------------------------------------------------------------------

    private static (double, double, double, double, double, double, double)[] Dots()
    {
        var r = new Random(3);
        return Mark.Dots(200).Select(p => (p.X, p.Y, p.Radius, p.Light, r.NextDouble() * 2 * Math.PI, 3 + r.NextDouble() * 4.5, r.NextDouble() * 0.45)).ToArray();
    }
    private static (double, double, double, double)[] Sparks()
    {
        var r = new Random(11);
        return Enumerable.Range(0, 110).Select(_ => (r.NextDouble() * 2 * Math.PI, 1.2 + r.NextDouble() * 5, 0.5 + r.NextDouble(), 0.8 + r.NextDouble() * 1.8)).ToArray();
    }

    private static double Part01(double t, double from, double takes) => Math.Clamp((t - from) / takes, 0, 1);
    /// <summary>Fast at first, and it comes to rest.</summary>
    private static double Out(double p) => 1 - Math.Pow(1 - p, 4);
    private static double Soft(double p) => p * p * (3 - 2 * p);
    /// <summary>A little too far, and back.</summary>
    private static double Spring(double p) => p <= 0 ? 0 : p >= 1 ? 1 : 1 + 2.4 * Math.Pow(p - 1, 3) + 1.4 * Math.Pow(p - 1, 2);

    // ---- a picture -----------------------------------------------------------------------------------------------------

    protected override void OnRender(DrawingContext d)
    {
        var (w, h, t) = (ActualWidth, ActualHeight, at);
        if (w < 40 || h < 40) return;
        glow ??= Rings.Glow(Look.Accent, (0, 0.34), (0.3, 0.13), (0.65, 0.04), (1, 0));
        heat ??= Rings.Glow(Look.Shade("Lit"), (0, 0.95), (0.18, 0.5), (0.45, 0.14), (1, 0));
        var away = Part01(t, Opens, Lasts - Opens);
        var unit = Math.Clamp(Math.Min(w / 900, h / 632), 0.45, 2.6);
        var r = 78 * unit;
        var middle = new Point(w / 2, h * 0.36);

        // The dark goes last, and the light runs on into the dashboard.
        d.PushOpacity(1 - Soft(Part01(away, 0.05, 0.95)));
        d.DrawRectangle(Look.Shade("Back"), null, new Rect(0, 0, w, h));
        var lit = Out(Part01(t, 0.1, 1.6));
        d.PushOpacity(lit);
        d.DrawRectangle(ground ??= Deck.Mesh(1.6), null, new Rect(0, 0, w, h));
        d.Pop();
        // It breathes, and flares up when the dots land.
        var flash = t < Lands ? 0 : Math.Exp(-(t - Lands) * 4.2);
        var burst = Math.Sin(Math.PI * Math.Min(1, away * 1.5));
        d.PushOpacity(Math.Min(1, lit * (0.75 + 0.1 * Math.Sin(t * 2.4)) + flash));
        var wide = Math.Max(w, h) * (0.62 + 0.1 * flash);
        d.DrawEllipse(glow, null, middle, wide, wide);
        d.Pop();

        // It comes towards who looks at it when it opens.
        var near = 1 + away * away * 0.9;
        d.PushTransform(new ScaleTransform(near, near, middle.X, middle.Y));
        Flying(d, middle, r, t, unit);
        Rings.Draw(d, middle, r, t * 1.6 + away * 3, i => Spring(Part01(t, 0.5 + i * 0.17, 0.62)), Look.Accent, flash);
        Together(d, middle, r, t, flash);
        Waves(d, middle, r, t, w);
        Flare(d, middle, w, r, t, flash + burst);
        Name(d, middle, r, t, unit, h);
        d.Pop();
        Ready(d, t, unit, h);
        d.Pop();
        // For a moment all of it is light.
        if (flash > 0.02) { d.PushOpacity(Math.Min(1, flash) * 0.5); d.DrawEllipse(heat, null, middle, w * 0.75, w * 0.75); d.Pop(); }
        if (burst > 0) { d.PushOpacity(burst * 0.55); d.DrawEllipse(heat, null, middle, w * (0.2 + away), w * (0.2 + away)); d.Pop(); }
    }

    /// <summary>Sparks that are drawn in until the dots land, and thrown out then.</summary>
    private static void Flying(DrawingContext d, Point middle, double r, double t, double unit)
    {
        foreach (var (angle, far, speed, size) in sparks)
        {
            double Away(double when) => when < Lands ? far * (1 - Math.Pow(Part01(when, 0.1, Lands - 0.1), 2.2)) + 0.2 : 0.2 + (when - Lands) * speed * 3.4 * Math.Exp(-(when - Lands) * 0.35);
            double Turn(double when) => angle + (when < Lands ? (Lands - when) * 0.9 : (when - Lands) * 0.12);
            Point On(double when) => new(middle.X + Math.Cos(Turn(when)) * Away(when) * r * 1.6, middle.Y + Math.Sin(Turn(when)) * Away(when) * r * 1.25);
            var much = t < Lands ? Part01(t, 0.1, 0.5) * 0.7 : Math.Exp(-(t - Lands) * 0.8) * 0.9;
            if (much < 0.03) continue;
            d.PushOpacity(much);
            d.DrawLine(Strokes.Pen(Look.Accent, size * unit, 0.45), On(t - 0.05), On(t));
            d.DrawEllipse(Look.Shade("Lit"), null, On(t), size * unit * 0.7, size * unit * 0.7);
            d.Pop();
        }
    }

    /// <summary>The dots of the mark, on their way and in their places.</summary>
    private void Together(DrawingContext d, Point middle, double r, double t, double flash)
    {
        foreach (var (x, y, radius, light, from, far, late) in dots)
        {
            Point On(double when)
            {
                var p = Out(Part01(when, 0.2 + late, Lands - 0.65));
                var (a, away) = (from + p * 2.2, far * (1 - p));
                return new(middle.X + (x * p + Math.Cos(a) * away) * r, middle.Y + (y * p + Math.Sin(a) * away) * r);
            }
            var there = Part01(t, 0.2 + late, 0.25);
            if (there <= 0) continue;
            var (now, before) = (On(t), On(t - 0.045));
            d.PushOpacity(there * Math.Min(1, light + flash));
            if ((now - before).Length > 2) d.DrawLine(Strokes.Pen(Look.Accent, radius * r, 0.45), before, now);
            d.DrawEllipse(flash > 0.35 ? Look.Shade("Lit") : Look.Accent, null, now, radius * r * (1 + 0.8 * flash), radius * r * (1 + 0.8 * flash));
            d.Pop();
        }
        if (flash > 0.02) { d.PushOpacity(Math.Min(1, flash)); d.DrawEllipse(heat, null, middle, r * (1.3 + 2.4 * (1 - flash)), r * (1.3 + 2.4 * (1 - flash))); d.Pop(); }
    }

    /// <summary>Rings that run out over everything: when the dots land, a second one behind it, and when it opens.</summary>
    private static void Waves(DrawingContext d, Point middle, double r, double t, double w)
    {
        foreach (var (from, takes, thick) in new[] { (Lands, 0.9, 5.0), (Lands + 0.16, 1.1, 1.6), (Opens - 0.08, 0.6, 9.0), (Opens + 0.05, 0.65, 2.5) })
        {
            var p = Part01(t, from, takes);
            if (p is <= 0 or >= 1) continue;
            var size = r * 0.6 + w * 0.62 * Out(p);
            d.PushOpacity(1 - p);
            d.DrawEllipse(null, Strokes.Pen(Look.Shade("Lit"), thick, 0.7), middle, size, size);
            d.DrawEllipse(null, Strokes.Pen(Look.Accent, thick * 4, 0.16), middle, size, size);
            d.Pop();
        }
    }

    /// <summary>The line of light that it begins with. It stays behind the mark, and is hot for a moment when the dots land and when it opens.</summary>
    private void Flare(DrawingContext d, Point middle, double w, double r, double t, double heats)
    {
        var grown = Out(Part01(t, 0, 0.55));
        var half = w * 0.56 * grown;
        if (half <= 1) return;
        var much = Math.Clamp(1 - 0.62 * Part01(t, 0.45, 0.7) + heats, 0, 1);
        d.PushOpacity(much);
        d.DrawEllipse(glow, null, middle, half, r * (0.34 + 0.5 * heats));
        d.DrawEllipse(heat, null, middle, half * 0.96, 2 + 5 * heats + 3 * (1 - Part01(t, 0.3, 0.6)));
        // Small ones beside it, as a lens has them.
        foreach (var (x, size) in new[] { (-0.62, 0.16), (-0.33, 0.07), (0.41, 0.11), (0.74, 0.2) }) d.DrawEllipse(glow, null, new(middle.X + x * half, middle.Y), r * size * 2, r * size * 2);
        d.Pop();
    }

    private void Name(DrawingContext d, Point middle, double r, double t, double unit, double h)
    {
        const string name = "ONYX";
        var size = 62 * unit;
        var top = middle.Y + r * Rings.Reach + 14 * unit;
        var letters = name.Select(c => Written(c.ToString(), size, false)).ToList();
        var air = size * 0.42;
        var all = letters.Sum(l => l.Wide) + air * (name.Length - 1);
        var x = middle.X - all / 2;
        for (var i = 0; i < name.Length; i++)
        {
            var p = Part01(t, 1.5 + i * 0.13, 0.5);
            if (p > 0)
            {
                // Each comes from in front, white, and cools down to its colour.
                var large = 1 + 1.7 * (1 - Out(p));
                var centre = new Point(x + letters[i].Wide / 2, top + size * 0.6);
                d.PushOpacity(Math.Min(1, p * 2.4));
                d.PushTransform(new ScaleTransform(large, large, centre.X, centre.Y));
                d.PushTransform(new TranslateTransform(x, top));
                var hot = 1 - Soft(p);
                foreach (var (thick, much) in new[] { (0.4, 0.03), (0.3, 0.04), (0.2, 0.06), (0.12, 0.09), (0.05, 0.16) }) d.DrawGeometry(null, Strokes.Pen(Look.Accent, size * thick, much), letters[i].Shape);
                d.DrawGeometry(Look.Ink, null, letters[i].Shape);
                if (hot > 0.02) { d.PushOpacity(hot); d.DrawGeometry(Look.Shade("OnAct"), Strokes.Pen(Look.Shade("Lit"), size * 0.05), letters[i].Shape); d.Pop(); }
                d.Pop(); d.Pop(); d.Pop();
            }
            x += letters[i].Wide + air;
        }
        // The line under it is drawn from its middle.
        var line = Out(Part01(t, 2.05, 0.6)) * (all / 2 + 26 * unit);
        var under = top + size * 1.24;
        if (line > 1)
        {
            d.DrawEllipse(glow, null, new(middle.X, under), line * 1.15, 15 * unit);
            d.DrawEllipse(heat, null, new(middle.X, under), line, 1.8 * unit);
        }
        // Written one letter after the other.
        var words = $"V{version} · STARTING UP";
        var shown = words[..(int)Math.Round(words.Length * Part01(t, 2.25, 0.7))];
        if (shown.Length == 0) return;
        var whole = Written(words, 12.5 * unit, true).Wide;
        Write(d, shown, 12.5 * unit, Look.Soft, new(middle.X - whole / 2, under + 13 * unit));
    }

    /// <summary>What is ready, one line after the other, at the lower left. It says what is so at this moment.</summary>
    private void Ready(DrawingContext d, double t, double unit, double h)
    {
        var all = parts();
        var size = 11 * unit;
        var row = 20 * unit;
        var (left, top) = (26 * unit, h - 22 * unit - all.Count * row);
        for (var i = 0; i < all.Count; i++)
        {
            var (name, says, ready) = all[i];
            var p = Part01(t, 0.95 + i * 0.34, 0.3);
            if (p <= 0) return;
            var y = top + i * row;
            d.PushOpacity(p);
            d.PushTransform(new TranslateTransform(-30 * unit * (1 - Out(p)), 0));
            Write(d, name, size, Look.Accent, new(left, y));
            var of = ready ? Look.Shade("Live") : Look.Warn;
            var bar = new Rect(left + 92 * unit, y + size * 0.42, 86 * unit, 4 * unit);
            d.DrawRectangle(Strokes.Tint(of, 0.18), null, bar);
            // What is not ready does not fill it.
            var full = Soft(Part01(t, 1.1 + i * 0.34, 0.5)) * (ready ? 1 : 0.35 + 0.1 * Math.Sin(t * 5));
            var end = bar.Left + bar.Width * full;
            d.DrawRectangle(of, null, bar with { Width = bar.Width * full });
            if (full < 1) d.DrawEllipse(heat, null, new(end, bar.Top + 2 * unit), 12 * unit, 5 * unit);
            if (Part01(t, 1.5 + i * 0.34, 0.1) > 0) Write(d, says, size, of, new(bar.Right + 12 * unit, y));
            d.Pop(); d.Pop();
        }
    }

    private void Write(DrawingContext d, string text, double size, Brush of, Point at)
    {
        d.PushTransform(new TranslateTransform(at.X, at.Y));
        d.DrawGeometry(of, null, Written(text, size, true).Shape);
        d.Pop();
    }

    /// <summary>Letters as shapes, made once. The small ones have one width and air between them.</summary>
    private (Geometry Shape, double Wide) Written(string text, double size, bool small)
    {
        size = Math.Round(size, 1);
        if (written.TryGetValue((text, size, small), out var known)) return known;
        var face = new Typeface(small ? Look.Mono : Look.Head, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        FormattedText One(string s) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        var x = 0.0;
        foreach (var c in text) { var one = One(c.ToString()); all.Children.Add(one.BuildGeometry(new Point(x, 0))); x += one.WidthIncludingTrailingWhitespace + (small ? size * 0.12 : 0); }
        all.Freeze();
        return written[(text, size, small)] = (all, x);
    }
}
