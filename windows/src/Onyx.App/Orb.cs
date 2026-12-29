using System.Windows;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>What Onyx does or says, as its orb shows it.</summary>
internal enum Face { Hears, Works, Asks, Did, Wrong }

/// <summary>
/// Onyx itself: a sphere of small round dots, seen in slight perspective, and nothing else. At rest it is perfectly round and turns slowly. When
/// Onyx speaks, its surface swells into soft lobes that wander, as far as its voice is loud. All of it is drawn from numbers, picture by picture, and
/// the owner of the sheet moves it.
/// </summary>
internal sealed partial class Orb : FrameworkElement
{
    /// <summary>In seconds: how long the dots take to gather, and how long they take to go.</summary>
    internal const double Gathers = 0.35, Leaves = 0.25;
    /// <summary>In parts of its radius: how far the loudest voice swells it, how far that of the owner does, and how far away the eye is.</summary>
    private const double Swells = 0.25, Hears = 0.06, Eye = 10;
    /// <summary>What is behind the dots, in parts of the radius: a disc that is dense up to the first and gone at the second, so they can be seen on a white window.</summary>
    private const double Dense = 1.33, Outer = 1.42;
    /// <summary>In seconds. The swelling follows the voice through two of these, so it never jumps, and is flat again 0.4 s after it.</summary>
    private const double Rises = 0.045, Falls = 0.065, Settles = 0.33;
    /// <summary>A small one that waits: how far it breathes, in parts of its radius, and how many seconds one breath takes.</summary>
    private const double Breathes = 0.035, Breath = 5.2;
    private static readonly Color Ground = Color.FromRgb(0x02, 0x0F, 0x15), Rest = Color.FromRgb(0x3E, 0xC4, 0xE2), Speaks = Color.FromRgb(0x8D, 0xEB, 0xFC),
        Second = Color.FromRgb(0xE2, 0xF8, 0xFD);

    /// <summary>How a face looks: how large the dots are, how bright those behind are, how much only the nearest are lit, how strong the wave is that goes over it, its turns in a second, and how much of an ember it is.</summary>
    private readonly record struct Air(double Size, double Behind, double Near, double Wave, double Turns, double Ember)
    {
        public static Air Of(Face face) => face switch
        {
            Face.Hears => new(1.5, 1, 0, 0, 1 / 27.0, 0),
            Face.Works => new(1, 1, 0, 1, 1 / 8.0, 0),
            Face.Asks => new(1.2, 0.5, 1, 0, 1 / 27.0, 0),
            Face.Wrong => new(1.25, 0, 0, 0, 0, 1),
            _ => new(1, 1, 0, 0, 1 / 27.0, 0),
        };
        public Air To(Air b, double much) => new(Mix(Size, b.Size, much), Mix(Behind, b.Behind, much), Mix(Near, b.Near, much), Mix(Wave, b.Wave, much), Mix(Turns, b.Turns, much), Mix(Ember, b.Ember, much));
    }

    /// <summary>One dot on the picture. <c>Light</c>: 1 is as bright as the nearest at rest.</summary>
    internal readonly record struct Dot(Point At, double Radius, double Light, double Blue, bool Behind);

    /// <summary>The waves whose sum is the swelling: where each comes from, and how fast it goes.</summary>
    private static readonly (double X, double Y, double Z, double Speed, double From)[] Waves =
        { (5.4, 1.6, 1.7, 3.1, 0), (-1.9, 5.3, 1.3, -2.6, 1.9), (3.6, -4.2, 1.9, 2.8, 4.2), (-4.3, -3.4, 2.2, -3.5, 2.7), (3.9, 3.9, -2.0, 2.3, 5.4) };

    private double radius;
    private readonly bool alive;
    private bool backed;
    private readonly (double X, double Y, double Z)[] sphere;
    private readonly Dot[] dots;
    private Air air = Air.Of(Face.Did);
    /// <summary>When the last picture was. NaN: there was none.</summary>
    private double last = double.NaN;
    private double turned, phase, wave, peak, level;
    private enum Way { There, Comes, Goes }
    /// <summary>It comes, or goes, since then. NaN: from the next picture on.</summary>
    private (Way Way, double Since) way;
    /// <summary>How far the dots still are from their places, 0 to 1, and how far they drew in.</summary>
    private double apart, drawn;

    public Face Face { get; private set; } = Face.Did;
    /// <summary>It is Mega who speaks: every third dot belongs to a second, smaller sphere within, "a stone in a stone", and all of it is white.</summary>
    internal bool Mega { get; private set; }
    private const double Within = 0.52;
    /// <summary>How much of Mega there is, 0 to 1.</summary>
    private double second;
    internal IReadOnlyList<Dot> Dots => dots;
    /// <summary>It stands on the desktop, whatever is there, and has a dark disc behind it. Its size stays the same without.</summary>
    internal bool Backed { get => backed; set { if (value == backed) return; backed = value; InvalidateVisual(); } }
    /// <summary>Something of it still changes fast: it gathers, swells or takes on another face. Else it only turns, and few pictures are enough.</summary>
    internal bool Stirs => way.Way != Way.There || level > 0.002 || Math.Abs(air.Ember - Air.Of(Face).Ember) > 0.004 || Math.Abs(second - (Mega ? 1 : 0)) > 0.004;

    /// <param name="radius">Of the sphere at rest. A small one has fewer dots, or they would run into each other.</param>
    /// <param name="backed"><see cref="Backed"/> from the start.</param>
    /// <param name="alive">It is small and waits for the owner: it breathes, and their voice moves it as far as that of Onyx, or nobody would see it.</param>
    /// <param name="many">How many dots, when it is not the usual number.</param>
    public Orb(double radius, bool backed = false, bool alive = false, int? many = null)
    {
        (this.radius, this.backed, this.alive) = (radius, backed, alive);
        Width = Height = 2 * radius * (backed ? Outer : 1.3);
        // An Arabic sheet is drawn from the other side, and the sphere would turn the wrong way.
        FlowDirection = FlowDirection.LeftToRight;
        var all = many ?? (int)Math.Clamp(radius * radius * 0.25, 50, 560);
        // The golden angle: no two dots stand above each other, and all have the same room.
        sphere = Enumerable.Range(0, all).Select(i =>
        {
            var (y, a) = (1 - 2 * (i + 0.5) / all, i * Math.PI * (3 - Math.Sqrt(5)));
            var r = Math.Sqrt(1 - y * y);
            return (r * Math.Cos(a), y, r * Math.Sin(a));
        }).ToArray();
        dots = new Dot[all];
        Place();
    }

    /// <param name="mega">Mega says it.</param>
    public void Show(Face face, bool mega = false)
    {
        (Face, Mega) = (face, mega);
        if (double.IsNaN(last)) (air, second) = (Air.Of(face), mega ? 1 : 0);
        Place();
    }

    /// <summary>It was gone and appears: its dots gather out of a larger cloud.</summary>
    /// <param name="whole">It was only about to go, so it is there.</param>
    public void Come(bool whole = false) => way = whole || !Look.Motion() ? default : (Way.Comes, double.NaN);
    /// <summary>Its dots draw in and fade.</summary>
    public void Leave() => way = Look.Motion() ? (Way.Goes, double.NaN) : default;

    /// <summary>The next picture.</summary>
    /// <param name="seconds">On any clock that goes on.</param>
    /// <param name="loud">How loud Onyx speaks now, 0 to 1. Null: it is silent.</param>
    /// <param name="heard">How loud the owner speaks, while it listens.</param>
    public void Move(double seconds, double? loud, double heard = 0)
    {
        // After a pause it goes on from where it was. One that waits gets only six pictures a second.
        var passed = double.IsNaN(last) ? 0 : Math.Clamp(seconds - last, 0, alive ? 0.25 : 0.05);
        last = seconds;
        if (double.IsNaN(way.Since)) way.Since = seconds;
        var gone = seconds - way.Since;
        if (way.Way == Way.Comes && gone >= Gathers) way = default;
        apart = way.Way == Way.Comes ? 1 - Ease(gone / Gathers) : 0;
        drawn = way.Way == Way.Goes ? Math.Clamp(gone / Leaves, 0, 1) : 0;
        air = air.To(Air.Of(Face), 1 - Math.Exp(-passed / (Settles / 3)));
        second += ((Mega ? 1 : 0) - second) * (1 - Math.Exp(-passed / (Settles / 3)));
        // A voice is half loud most of the time, and that has to be seen too.
        var voice = loud is { } own ? Math.Sqrt(Math.Clamp(own, 0, 1)) : Face == Face.Hears ? Math.Clamp(heard, 0, 1) * (alive ? 1 : Hears / Swells) : 0;
        peak += (voice - peak) * (1 - Math.Exp(-passed / (voice > peak ? Rises : Falls)));
        level += (peak - level) * (1 - Math.Exp(-passed / Falls));
        turned += passed * air.Turns * 2 * Math.PI;
        phase += passed;
        wave = (wave + passed / 2.8) % 1;
        Place();
    }

    /// <summary>Where each dot is now, and how bright.</summary>
    private void Place()
    {
        var (look, turn, loud, over, within) = (air, turned, level, wave, second);
        // Nobody moves it then, so nothing may be left of how it came, spoke or went.
        if (!Look.Motion()) (way, apart, drawn, look, turn, loud, over, within) = (default, 0, 0, Air.Of(Face), 0, 0, 0.5, Mega ? 1 : 0);
        Opacity = (1 - apart) * (1 - drawn);
        var (sin, cos, lens, middle) = (Math.Sin(turn), Math.Cos(turn), Math.Sqrt(Eye * Eye - 1), great?.Middle ?? new Point(Width / 2, Width / 2));
        // Its axis leans to the side and towards the eye, or its rows would lie as straight as on a globe.
        var (leanSin, leanCos, tipSin, tipCos) = (Math.Sin(0.35), Math.Cos(0.35), Math.Sin(0.5), Math.Cos(0.5));
        // With an ember nothing moves.
        var breath = alive && Look.Motion() ? 1 + Breathes * (1 - look.Ember) * Math.Sin(phase * 2 * Math.PI / Breath) : 1;
        // 1.1 % of its width, and never thinner than a pixel can show.
        var size = Math.Max(0.7, radius * 0.0135) * look.Size;
        for (int i = 0; i < sphere.Length; i++)
        {
            var (x, y, z) = sphere[i];
            (x, z) = (x * cos + z * sin, z * cos - x * sin);
            (x, y) = (x * leanCos - y * leanSin, x * leanSin + y * leanCos);
            (y, z) = (y * tipCos - z * tipSin, y * tipSin + z * tipCos);
            var (lobe, far) = (0.0, breath);
            if (loud > 0.0005)
            {
                foreach (var w in Waves) lobe += Math.Sin(w.X * x + w.Y * y + w.Z * z + w.Speed * phase + w.From);
                far += Swells * loud * (lobe = Math.Tanh(lobe * 0.65));
            }
            // From above to below, and on the way a little further out.
            var crest = look.Wave * Math.Exp(-Math.Pow((y - (over * 3.4 - 1.7)) / 0.3, 2));
            far *= (1 + 0.05 * crest) * (1 + apart * (0.25 + 0.35 * (i * 0.618034 % 1))) * (1 - 0.15 * drawn);
            if (i % 3 == 0) far *= 1 - (1 - Within) * within;
            var glow = great is { } entrance ? Enter(entrance, i, ref x, ref y, z, ref far) : 1;
            var near = lens / (Eye - z * far);
            var light = z >= 0 ? 0.6 + 0.4 * z : 0.6 * Math.Pow(1 + z, 1.4 + 9 * (1 - look.Behind));
            light *= 1 - look.Near * (1 - Math.Clamp((z - 0.35) / 0.5, 0, 1)) * 0.85;
            light *= 1 - look.Wave * (0.3 - 0.6 * crest);
            // What bulges out at the side is grey. What is pressed in, and what faces the eye, is lit.
            var aside = Math.Max(0, lobe) * (1 - Math.Max(0, z));
            light *= (1 - 0.4 * loud * aside) * glow;
            dots[i] = new(new(middle.X + radius * x * far * near, middle.Y + radius * y * far * near), size * (1 + 0.35 * crest) * (0.5 + 0.5 * Math.Clamp((1 + z) * 0.7, 0, 1)) * near, Math.Min(1.25, light), Math.Min(1, loud * 3) * (1 - 0.8 * aside), z < 0);
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        var (ground, rest, blue, ember) = Look.Plain ? (Of("Panel"), Of("Ink"), Of("Ink"), Of("Warn")) : (Ground, Rest, Speaks, Of("Warn"));
        if (backed) d.DrawEllipse(Disc(ground), null, new(Width / 2, Width / 2), Width / 2, Width / 2);
        if (great is not null) { Entrance(d, ground, rest, blue); return; }
        var white = Look.Plain ? 0 : Look.Motion() ? second : Mega ? 1 : 0;
        Color Tint(Color of) => Color.FromRgb((byte)Mix(of.R, Second.R, white), (byte)Mix(of.G, Second.G, white), (byte)Mix(of.B, Second.B, white));
        (rest, blue) = (Tint(rest), Tint(blue));
        var hot = Look.Motion() ? air.Ember : Air.Of(Face).Ember;
        foreach (var behind in new[] { true, false })
            foreach (var dot in dots)
            {
                // Mixed colours are none of a contrast theme: there a dot is lit or not.
                if (dot.Behind != behind || dot.Light < (Look.Plain ? 0.2 : 0.03)) continue;
                double Part(byte g, byte r, byte b, byte e) => Mix(g, Mix(Mix(r, b, dot.Blue), e, hot), Look.Plain ? 1 : dot.Light);
                Round(d, dot.At, dot.Radius, Part(ground.R, rest.R, blue.R, ember.R), Part(ground.G, rest.G, blue.G, ember.G), Part(ground.B, rest.B, blue.B, ember.B));
            }
    }

    private static Color Of(string shade) => ((SolidColorBrush)Look.Shade(shade)).Color;
    private static Brush? disc;
    private static Color discs;
    private static Brush Disc(Color of)
    {
        if (disc is not null && discs == of) return disc;
        Color At(double much) => Color.FromArgb((byte)(much * 255), of.R, of.G, of.B);
        discs = of;
        disc = new RadialGradientBrush(new GradientStopCollection { new(At(1), 0), new(At(1), Dense / Outer), new(At(0.5), (Dense + Outer) / 2 / Outer), new(At(0), 1) });
        disc.Freeze();
        return disc;
    }

    /// <summary>One dot. A large one would be a hard disc, so its light fades out at the edge. The greeting has hard ones: it fills the screen, and soft ones cost it a fifth of its pictures.</summary>
    private static void Round(DrawingContext d, Point at, double size, double r, double g, double b)
    {
        var soft = size > 1.6 && !Look.Plain;
        if (soft) size *= 1.35;
        d.DrawEllipse(Paint(r, g, b, 1, soft), null, at, size, size);
    }

    /// <summary>The same few hundred colours come again and again.</summary>
    private static readonly Dictionary<(int, bool), Brush> paints = new();
    private static Brush Paint(double r, double g, double b, double much = 1, bool soft = false)
    {
        static int Step(double v) => (int)Math.Clamp(v, 0, 255) & ~3;
        var key = Step(much * 255) << 24 | Step(r) << 16 | Step(g) << 8 | Step(b);
        lock (paints)
        {
            if (paints.TryGetValue((key, soft), out var known)) return known;
            var of = Color.FromArgb(much >= 1 ? (byte)255 : (byte)(key >> 24), (byte)(key >> 16), (byte)(key >> 8), (byte)key);
            Brush made = soft ? new RadialGradientBrush(new GradientStopCollection { new(of, 0), new(of, 0.5), new(Color.FromArgb(0, of.R, of.G, of.B), 1) }) : new SolidColorBrush(of);
            made.Freeze();
            return paints[(key, soft)] = made;
        }
    }

    private static double Mix(double a, double b, double much) => a + (b - a) * much;
    internal static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);
}
