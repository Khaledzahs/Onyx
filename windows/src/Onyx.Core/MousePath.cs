namespace Onyx.Core;

/// <summary>Go there, then wait this long before the next move.</summary>
public readonly record struct Move(PointD At, double Ms);

/// <summary>Where the pointer goes while the button is down, and how fast. Pure maths; <c>Input</c> does the moving.</summary>
public static class MousePath
{
    /// <summary>No move is longer than this many pixels.</summary>
    public const double Jump = 12;
    /// <summary>The longest press, about 16 seconds.</summary>
    public const int Most = 4000;

    // Pixels per millisecond. Many apps look at the pointer once per frame (16 ms) and join the places with straight lines:
    // 24 pixels apart is still round on a circle, and a straight line can go faster.
    private const double Curve = 1.5, Straight = 3, Carry = 2.5;
    /// <summary>A corner is held for more than one frame, so no app cuts it.</summary>
    private const double Corner = 25;

    /// <summary>The stroke in picture pixels. Closed shapes end exactly where they began.</summary>
    public static IReadOnlyList<PointD> Outline(Step.Draw d)
    {
        var n = d.Numbers;
        switch (d.Shape)
        {
            case "line": return new PointD[] { new(n[0], n[1]), new(n[2], n[3]) };
            case "box": return new PointD[] { new(n[0], n[1]), new(n[2], n[1]), new(n[2], n[3]), new(n[0], n[3]), new(n[0], n[1]) };
            case "circle":
            {
                var steps = Math.Clamp((int)(2 * Math.PI * Math.Max(n[2], n[3]) / 4), 24, 1500);
                return Enumerable.Range(0, steps + 1).Select(i => 2 * Math.PI * (i % steps) / steps)
                    .Select(a => new PointD(n[0] + n[2] * Math.Cos(a), n[1] + n[3] * Math.Sin(a))).ToList();
            }
            default: return Smooth(n.Chunk(2).Select(p => new PointD(p[0], p[1])).ToList());
        }
    }

    /// <summary>Straight lines with corners, or a curve.</summary>
    public static bool Curved(Step.Draw d) => d.Shape is "circle" or "path";

    /// <summary>A centripetal Catmull-Rom curve: it goes through every point and makes no loops where points are close together.</summary>
    public static IReadOnlyList<PointD> Smooth(IReadOnlyList<PointD> through)
    {
        var p = through.Where((q, i) => i == 0 || q != through[i - 1]).ToList();
        if (p.Count < 3) return p;
        var closed = p[0] == p[^1];
        static PointD Beyond(PointD a, PointD b) => new(2 * a.X - b.X, 2 * a.Y - b.Y);
        var all = p.Prepend(closed ? p[^2] : Beyond(p[0], p[1])).Append(closed ? p[1] : Beyond(p[^1], p[^2])).ToList();
        var res = new List<PointD> { p[0] };
        for (int i = 1; i + 2 < all.Count; i++)
        {
            PointD a = all[i - 1], b = all[i], c = all[i + 1], d = all[i + 2];
            double t1 = Math.Sqrt(Far(a, b)), t2 = t1 + Math.Sqrt(Far(b, c)), t3 = t2 + Math.Sqrt(Far(c, d));
            var steps = Math.Max(1, (int)Math.Ceiling(Far(b, c) / 4));
            for (int k = 1; k < steps; k++)
            {
                var t = t1 + (t2 - t1) * k / steps;
                PointD ab = Mix(a, b, t / t1), bc = Mix(b, c, (t - t1) / (t2 - t1)), cd = Mix(c, d, (t - t2) / (t3 - t2));
                res.Add(Mix(Mix(ab, bc, t / t2), Mix(bc, cd, (t - t1) / (t3 - t1)), (t - t1) / (t2 - t1)));
            }
            res.Add(c);
        }
        return res;
    }

    private static double Far(PointD a, PointD b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static PointD Mix(PointD a, PointD b, double part) => new(a.X + (b.X - a.X) * part, a.Y + (b.Y - a.Y) * part);

    /// <summary>Moves to <paramref name="to"/> in steps of at most <paramref name="step"/> pixels. The last one is exactly there.</summary>
    private static void Go(List<Move> moves, PointD to, double step, double speed)
    {
        var from = moves[^1].At;
        var far = Far(from, to);
        // Counted before anything is made, so a huge path costs nothing.
        var n = (int)Math.Min(Most + 1, Math.Max(1, Math.Ceiling(far / step)));
        for (int i = 1; i <= n && moves.Count <= Most; i++) moves.Add(new Move(i == n ? to : Mix(from, to, (double)i / n), far / n / speed));
    }

    /// <summary>A stroke along <paramref name="line"/>, in desktop pixels. Null when it is too long for one press.</summary>
    public static IReadOnlyList<Move>? Draw(IReadOnlyList<PointD> line, bool curved)
    {
        // The app gets a moment to see the press, and the last place before the button comes up.
        var moves = new List<Move> { new(line[0], 30) };
        // A small circle takes 400 ms too, so an app that looks once per frame still sees it round.
        var speed = curved ? Math.Min(Curve, line.Zip(line.Skip(1), Far).Sum() / 400) : Straight;
        foreach (var to in line.Skip(1))
        {
            Go(moves, to, curved ? Jump / 2 : Jump, speed);
            if (!curved) moves[^1] = moves[^1] with { Ms = moves[^1].Ms + Corner };
        }
        moves[^1] = moves[^1] with { Ms = moves[^1].Ms + 40 };
        return moves.Count <= Most ? moves : null;
    }

    /// <summary>
    /// A drag begins once the pointer is <paramref name="slop"/> pixels from the press (SM_CXDRAG, SM_CYDRAG), so the first pixels go
    /// slowly. At the end it rests, with one small move, because a drop target only lights up when the pointer moves over it.
    /// </summary>
    public static IReadOnlyList<Move>? Drag(PointD from, PointD to, double slop)
    {
        var far = Far(from, to);
        var moves = new List<Move> { new(from, 80) };
        var leave = Math.Min(far, 2 * slop + 6);
        if (leave > 0) Go(moves, leave == far ? to : Mix(from, to, leave / far), 2, 0.15);
        Go(moves, to, Jump, Carry);
        if (far > 0) moves.Add(new Move(Mix(to, from, Math.Min(1, 1 / far)), 40));
        moves.Add(new Move(to, 300));
        return moves.Count <= Most ? moves : null;
    }
}
