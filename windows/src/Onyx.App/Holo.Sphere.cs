using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Onyx.App;

/// <summary>
/// The sphere. Its dots are written into one picture that has exactly the pixels it covers on the screen, with their edges between them: hundreds of
/// shapes would have to be made anew for each picture, and this makes nothing.
/// </summary>
internal sealed partial class Holo
{
    private const int Dots = 860, Steps = 512, Sizes = 80;
    /// <summary>In parts of the radius: how far away the eye is, how much room is round the sphere, and how large the inner one of Mega is.</summary>
    private const double Eye = 3.6, Room = 1.28, Within = 0.52;
    /// <summary>A dot is this much larger than its hard part: the rest is its light.</summary>
    private const double Halo = 2.6;

    private static readonly (double X, double Y, double Z)[] sphere = Enumerable.Range(0, Dots).Select(i =>
    {
        // The golden angle gives all the same room, and a little chance takes the rows out of it.
        double Chance(int seed) { var v = Math.Sin(i * 12.9898 + seed * 78.233) * 43758.5453; return v - Math.Floor(v) - 0.5; }
        var (x, y, z) = (0.0, 1 - 2 * (i + 0.5) / Dots, i * Math.PI * (3 - Math.Sqrt(5)));
        var r = Math.Sqrt(1 - y * y);
        (x, y, z) = (r * Math.Cos(z) + Chance(1) * 0.1, y + Chance(2) * 0.1, r * Math.Sin(z) + Chance(3) * 0.1);
        var far = Math.Sqrt(x * x + y * y + z * z);
        return (x / far, y / far, z / far);
    }).ToArray();

    /// <summary>How dense a dot is, 0 to 256, by the square of the distance from its middle: one row for each quarter of a pixel of its radius, without and with its light.</summary>
    private static readonly int[][] soft = Shapes(false), lit = Shapes(true);
    private static int[][] Shapes(bool light) => Enumerable.Range(0, Sizes).Select(n =>
    {
        var r = Math.Max(1, n) / 4.0;
        var wide = Reach(r, light);
        return Enumerable.Range(0, Steps).Select(i =>
        {
            var d = Math.Sqrt(i / (double)Steps) * wide;
            var edge = Math.Clamp((r + 0.75 - d) / 1.5, 0, 1);
            var hard = edge * edge * (3 - 2 * edge) * (1 - 0.18 * Math.Min(1, d / r));
            var glow = light ? 0.3 * Math.Pow(Math.Max(0, 1 - d / wide), 2) : 0;
            return (int)(256 * (hard + (1 - hard) * glow));
        }).ToArray();
    }).ToArray();
    private static double Reach(double r, bool light) => Math.Max(r + 0.75, light ? r * Halo : 0);

    private WriteableBitmap? picture;
    private int[] pixels = Array.Empty<int>();
    private readonly double[] ages = new double[64];

    private void Sphere(bool still)
    {
        if (picture is null) return;
        var (side, radius) = (picture.PixelWidth, this.radius * pixel);
        Array.Clear(pixels);
        var (cool, hot, bright) = (Tint(Cool), Tint(Look.Shade("Spark")), Tint(Look.Ink));
        var ember = Tint(Look.Warn);
        var turn = still ? 0.4 : turned;
        var (sin, cos, lens, half) = (Math.Sin(turn), Math.Cos(turn), Math.Sqrt(Eye * Eye - 1), side / 2.0);
        // Its axis leans to the side and towards the eye.
        var (leanSin, leanCos, tipSin, tipCos) = (Math.Sin(0.3), Math.Cos(0.3), Math.Sin(0.38), Math.Cos(0.38));
        var breath = still ? 0.5 : 0.5 + 0.5 * Math.Sin(phase * Tau / 2.4);
        var open = air.Open * (1 + 0.02 * air.Breath * breath);
        var band = still ? 0.2 : phase / 1.7 % 1 * 3 - 1.5;
        // The voice goes from the middle to both ends.
        for (var i = 0; i < ages.Length; i++) ages[i] = Before(i * 0.42 / ages.Length);
        for (var behind = 1; behind >= 0; behind--)
            for (var i = 0; i < Dots; i++)
            {
                var (x, y, z) = sphere[i];
                (x, z) = (x * cos + z * sin, z * cos - x * sin);
                (x, y) = (x * leanCos - y * leanSin, x * leanSin + y * leanCos);
                (y, z) = (y * tipCos - z * tipSin, y * tipSin + z * tipCos);
                if (z < 0 != (behind == 1)) continue;
                var voice = ages[Math.Min(ages.Length - 1, (int)(Math.Abs(y) * ages.Length))];
                var crest = air.Band * Math.Exp(-(y - band) * (y - band) / 0.045);
                var far = open * (1 + (0.09 * voice + 0.03 * crest) * (1 + 0.35 * (i % 5 - 2)));
                if (i % 3 == 0) far *= 1 - (1 - Within) * second;
                var near = lens / (Eye - z * far);
                var deep = (1 + z) / 2;
                // Few of them are large, as few are near.
                var size = radius * (0.005 + 0.0083 * deep * deep * deep) * (0.7 + 0.75 * Math.Pow(i * 0.618034 % 1, 2)) * near * air.Size * (1 + 0.35 * voice * deep + 0.5 * crest);
                var light = (0.3 + 0.7 * deep * deep) * (1 - 0.35 * air.Band + 0.8 * crest) * (1 + 0.5 * voice) * (1 - 0.3 * air.Breath * breath) * (1 + (i % 3 == 0 ? 0.6 : -0.5) * second);
                if (Look.Plain) { if (z < 0.1) continue; light = 1; }
                // Quickly from the one colour to the other: halfway between cyan and orange lies grey.
                var heat = Look.Plain ? speaks ? 1 : 0 : warm * Math.Clamp((voice - 0.45) * 14, 0, 1);
                var white = Look.Plain ? 0 : 0.18 * deep * deep * (1 - heat);
                var ash = Look.Plain ? face == Face.Wrong ? 1 : 0 : air.Wrong;
                double Part(double c, double h, double w, double e) => Mix(Mix(Mix(c, w, white), h, heat), e, ash);
                Dot(half + radius * x * far * near, half + radius * y * far * near, size, Math.Min(1, light),
                    Part(cool.R, hot.R, bright.R, ember.R), Part(cool.G, hot.G, bright.G, ember.G), Part(cool.B, hot.B, bright.B, ember.B), side);
            }
        picture.WritePixels(new Int32Rect(0, 0, side, side), pixels, side * 4, 0);
    }

    /// <summary>One dot over what is there.</summary>
    private void Dot(double x, double y, double size, double light, double r, double g, double b, int side)
    {
        var step = Math.Clamp((int)Math.Round(size * 4), 3, Sizes - 1);
        var glows = !Look.Plain && light > 0.55;
        var (shape, wide) = ((glows ? lit : soft)[step], Reach(step / 4.0, glows));
        var (left, right, top, bottom) = (Math.Max(0, (int)(x - wide)), Math.Min(side - 1, (int)(x + wide)), Math.Max(0, (int)(y - wide)), Math.Min(side - 1, (int)(y + wide)));
        // Two colours in one number, each already as strong as it is dense.
        var (redBlue, alphaGreen) = ((uint)(r * light) << 16 | (uint)(b * light), (uint)(255 * light) << 16 | (uint)(g * light));
        var per = (float)(Steps / (wide * wide));
        for (var row = top; row <= bottom; row++)
        {
            var dy = (float)(row + 0.5 - y);
            var line = pixels.AsSpan(row * side + left, right - left + 1);
            for (var k = 0; k < line.Length; k++)
            {
                var dx = (float)(left + k + 0.5 - x);
                var at = (int)((dx * dx + dy * dy) * per);
                if (at >= Steps) continue;
                var much = (uint)shape[at];
                if (much == 0) continue;
                var (rb, ag) = (redBlue * much >> 8 & 0xFF00FF, (uint)((ulong)alphaGreen * much >> 8) & 0xFF00FF);
                var rest = 256 - (ag >> 16);
                var under = (uint)line[k];
                line[k] = (int)(rb + ((under & 0xFF00FF) * rest >> 8 & 0xFF00FF) | ag + ((under >> 8 & 0xFF00FF) * rest >> 8 & 0xFF00FF) << 8);
            }
        }
    }

    private static Color Tint(Brush of) => ((SolidColorBrush)of).Color;
}
