using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Onyx.App;

/// <summary>What a window of Onyx is made of: a dark plate with two corners cut, a hairline round it, a bracket of light on each cut and its shadow. The window itself is clear.</summary>
internal sealed class Plate : Grid
{
    /// <summary>Between the plate and the edge of its window, for the shadow.</summary>
    public const double Room = 18;
    internal static readonly CornerRadius Corners = new(14, 0, 14, 0);
    private readonly Cut shade = new() { CornerRadius = Corners, Margin = new Thickness(Room) }, face = new() { CornerRadius = Corners, Margin = new Thickness(Room) },
        edge = new() { CornerRadius = Corners, Margin = new Thickness(Room), BorderThickness = new Thickness(1), Bracket = 56, IsHitTestVisible = false };

    public Plate(FrameworkElement inner)
    {
        var inside = new Grid { Margin = new Thickness(Room), Children = { inner } };
        inside.SizeChanged += (_, e) => inside.Clip = Look.Cut(new Rect(e.NewSize), Corners);
        // The shadow is kept as a picture: else it would be made anew whenever something moves.
        foreach (var part in new FrameworkElement[] { new Border { Child = shade, CacheMode = new BitmapCache() }, face, inside, edge }) Children.Add(part);
        Paint();
    }

    public void Paint()
    {
        shade.Background = Look.Plain ? null : Brushes.Black;
        shade.Effect = Look.Plain ? null : new DropShadowEffect { BlurRadius = Room, ShadowDepth = 3, Direction = 270, Opacity = 0.8, Color = Colors.Black };
        face.Background = Look.Shade("Ground");
        edge.BorderBrush = Look.Line;
    }
}

/// <summary>The mark of Onyx: a sphere of dots, seen from the front. In the ember colour something is wrong.</summary>
internal sealed class Mark : FrameworkElement
{
    private bool wrong;
    public bool Wrong { get => wrong; set { if (value == wrong) return; wrong = value; InvalidateVisual(); } }

    public Mark(double size)
    {
        (Width, Height, IsHitTestVisible) = (size, size, false);
        VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>Its dots in a circle of radius 1: few when it is small, so that each can still be told from the next.</summary>
    /// <param name="pixels">How large the mark is on the screen.</param>
    public static IEnumerable<(double X, double Y, double Radius, double Light)> Dots(double pixels)
    {
        // Rings, as they stand on a globe looked at from above: nearer to one another towards the edge, and smaller.
        var rings = pixels < 18 ? new[] { 1, 6, 8 } : pixels < 40 ? new[] { 1, 6, 12 } : pixels < 64 ? new[] { 1, 6, 12, 16 } : pixels < 128 ? new[] { 1, 6, 12, 17, 20 } : new[] { 1, 6, 12, 18, 22, 24 };
        for (var ring = 0; ring < rings.Length; ring++)
        {
            var lean = ring / (rings.Length - 0.5) * Math.PI / 2;
            for (var i = 0; i < rings[ring]; i++)
            {
                var a = (i + ring * 0.5) * 2 * Math.PI / rings[ring] - Math.PI / 2;
                yield return (0.9 * Math.Sin(lean) * Math.Cos(a), 0.9 * Math.Sin(lean) * Math.Sin(a), 0.54 / Math.Sqrt(rings.Sum()) * (0.6 + 0.4 * Math.Cos(lean)), 0.55 + 0.45 * Math.Cos(lean));
            }
        }
    }

    protected override void OnRender(DrawingContext d)
    {
        var half = Width / 2;
        var ink = wrong ? Look.Warn : Look.Accent;
        foreach (var (x, y, r, light) in Dots(Width * VisualTreeHelper.GetDpi(this).DpiScaleX * Look.Zoom))
        {
            // A contrast theme has no halves of its colours.
            d.PushOpacity(Look.Plain ? 1 : light);
            d.DrawEllipse(ink, null, new Point(half + x * half, half + y * half), r * half, r * half);
            d.Pop();
        }
    }
}

/// <summary>A triangle with an exclamation mark: what is said beside it is a failure, also for who sees no colours.</summary>
internal sealed class Sign : FrameworkElement
{
    internal const double Size = 22;
    private static readonly Geometry Edge = Geometry.Parse("M11,2.5 L20.5,19.5 L1.5,19.5 Z"), Mark = Geometry.Parse("M11,8.5 L11,13.5 M11,16.6 L11,16.65");

    public Sign() => (Width, Height, IsHitTestVisible) = (Size, Size, false);

    protected override void OnRender(DrawingContext d)
    {
        static Pen Of(double thick) => new(Look.Plain ? Look.Ink : Look.Warn, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        d.DrawGeometry(null, Of(1.6), Edge);
        d.DrawGeometry(null, Of(2), Mark);
    }
}

/// <summary>A keyboard in hairlines. The talk key is filled, the keys to dictate and to type are tinted, and each of them says its name. The lines of the page below say the same in words.</summary>
internal sealed class Board : FrameworkElement
{
    private const double U = 37, High = 27, Gap = 4;
    private string talk = "";
    private string[] others = Array.Empty<string>();

    public Board() { (Width, Height) = (18.4 * U, 6 * (High + Gap) + 6); IsHitTestVisible = false; }

    /// <param name="type">The keys that open the box to type in, with + between them. Null: none.</param>
    public void Show(string talk, string dictate, string? type)
    {
        (this.talk, others) = (talk, (dictate + "+" + type).Split('+', StringSplitOptions.RemoveEmptyEntries));
        InvalidateVisual();
    }

    /// <summary>What stands on a key while it is lit.</summary>
    public IEnumerable<string> Legends => Keys().Where(k => k.Id.Length > 0 && (k.Id == talk || others.Contains(k.Id))).Select(k => Legend(k.Id));

    private static string Legend(string id) => id switch { "capslock" => "Caps Lock", "copilot" => "Copilot", "rightctrl" => "Ctrl", "rightalt" => "Alt", _ => char.ToUpperInvariant(id[0]) + id[1..] };

    private static IEnumerable<(string Id, double X, int Row, double Wide)> Keys()
    {
        yield return ("", 0, 0, 1);
        for (var i = 0; i < 12; i++) yield return ("f" + (13 + i), 2 + i + i / 4 * 0.5, 0, 1);
        // The block beside it, with the arrows below.
        foreach (var (x, row) in new[] { (0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1), (0, 2), (1, 2), (2, 2), (1, 4), (0, 5), (1, 5), (2, 5) }) yield return ("", 15.4 + x, row, 1);
        var rows = new[]
        {
            Enumerable.Repeat(1.0, 13).Append(2), Enumerable.Repeat(1.0, 12).Prepend(1.5).Append(1.5), Enumerable.Repeat(1.0, 11).Prepend(1.75).Append(2.25),
            Enumerable.Repeat(1.0, 10).Prepend(2.25).Append(2.75), new[] { 1.25, 1.25, 1.25, 6.25, 1.25, 1.25, 1.25, 1.25 },
        };
        for (var r = 0; r < rows.Length; r++)
        {
            var (x, n) = (0.0, 0);
            foreach (var wide in rows[r])
            {
                yield return ((r, n) switch { (2, 0) => "capslock", (3, 0) => "shift", (4, 0) => "ctrl", (4, 1) => "win", (4, 2) => "alt", (4, 3) => "space", (4, 4) => "rightalt", (4, 5) => "copilot", (4, 7) => "rightctrl", _ => "" }, x, r + 1, wide);
                x += wide; n++;
            }
        }
    }

    protected override void OnRender(DrawingContext d)
    {
        foreach (var (id, x, row, wide) in Keys())
        {
            var (on, lit) = (id.Length > 0 && id == talk, id.Length > 0 && others.Contains(id));
            var at = new Rect(Math.Round(x * U) + 0.5, row * (High + Gap) + (row > 0 ? 6 : 0) + 0.5, Math.Round(wide * U) - Gap, High);
            Look.Snap(d, new[] { at.Left - 0.5, at.Left + 0.5, at.Right - 0.5, at.Right + 0.5 }, new[] { at.Top - 0.5, at.Top + 0.5, at.Bottom - 0.5, at.Bottom + 0.5 });
            d.DrawGeometry(on ? Look.Accent : Look.Shade(lit ? "Chosen" : "Fill"), new Pen(on || lit ? Look.Accent : Look.Shade("Rim"), 1), Look.Cut(at, new CornerRadius(5, 0, 5, 0)));
            d.Pop();
            if (!on && !lit) continue;
            var name = new FormattedText(Legend(id), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Look.Head, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11.5, on ? Look.Shade("KnobOn") : Look.Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(name, new Point(at.X + (at.Width - name.Width) / 2, at.Y + (at.Height - name.Height) / 2));
        }
    }
}

/// <summary>Signs, each in a square of 18, in one line of one weight.</summary>
internal static class Glyph
{
    public const string Shut = "M4,4 L14,14 M14,4 L4,14", Least = "M3.5,13.5 L14.5,13.5", Copy = "M6,5.5 L6,2.5 L16,2.5 L16,12.5 L13,12.5 M2.5,5.5 L12.5,5.5 L12.5,15.5 L2.5,15.5 Z";

    /// <param name="ink">Null: the colour of the text around it.</param>
    public static Path Of(string line, double size = 18, Brush? ink = null, double thick = 1.3)
    {
        var p = new Path { Data = Geometry.Parse(line), StrokeThickness = thick * 18 / size, Width = 18, Height = 18, LayoutTransform = new ScaleTransform(size / 18, size / 18), VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = false };
        if (ink is not null) p.Stroke = ink;
        else p.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource = System.Windows.Data.RelativeSource.Self });
        return p;
    }
}
