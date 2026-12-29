namespace Onyx.Core;

/// <summary>What a hand says. <c>Point</c>, <c>Pinch</c> and <c>Two</c> last as long as they are shown; the others count once.</summary>
public enum HandSign { None, Palm, Thumb, Fist, Point, Pinch, Two }

/// <summary>Reads a sign from the 21 points of a hand, as MediaPipe numbers them: 0 is the wrist, then four for each finger from the thumb on. y grows downwards.</summary>
public static class Signs
{
    private static double Far(PointD a, PointD b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    public static HandSign Of(IReadOnlyList<PointD> hand)
    {
        if (hand.Count != 21) return HandSign.None;
        var size = Far(hand[0], hand[9]);
        if (size <= 0) return HandSign.None;
        // Straight: its tip is further from the wrist than its middle joint, whichever way the hand is turned.
        bool Straight(int finger) => Far(hand[finger * 4 + 4], hand[0]) > Far(hand[finger * 4 + 2], hand[0]) * 1.12;
        var (index, middle, ring, little) = (Straight(1), Straight(2), Straight(3), Straight(4));
        // Two of the others stand up, or a fist with the thumb on the index finger would be one too.
        if (Far(hand[4], hand[8]) < size * 0.3 && (middle ? 1 : 0) + (ring ? 1 : 0) + (little ? 1 : 0) >= 2) return HandSign.Pinch;
        var thumb = Far(hand[4], hand[17]) > Far(hand[2], hand[17]) * 1.15;
        if (index && middle && ring && little) return thumb ? HandSign.Palm : HandSign.None;
        if (index && middle && !ring && !little) return HandSign.Two;
        if (index && !middle && !ring && !little) return HandSign.Point;
        if (index || middle || ring || little) return HandSign.None;
        // Up, and clear of the hand: a thumb that lies on a fist is a fist, and one that points down or aside is nothing.
        var top = hand.Skip(5).Min(p => p.Y);
        if (hand[4].Y < hand[3].Y && hand[3].Y < hand[2].Y && hand[4].Y < top - size * 0.25) return HandSign.Thumb;
        return Far(hand[4], hand[10]) < size * 0.75 ? HandSign.Fist : HandSign.None;
    }
}

/// <summary>Whether a sign was meant: it has to be held, and counts once until the hand shows something else.</summary>
public sealed class Held
{
    private HandSign now;
    private long since;
    private bool done;
    /// <summary>What counted last, and when it was last seen: one picture without the hand does not make the same sign a new one.</summary>
    private (HandSign Sign, long At) spent = (HandSign.None, 0);
    private const long GoneMs = 400;

    private static long Needs(HandSign sign) => sign switch { HandSign.Fist => 1000, HandSign.Palm or HandSign.Thumb => 500, _ => 120 };

    /// <param name="ms">On any clock that goes on.</param>
    /// <returns>The sign once it was held long enough. Those that last come each time, the others once.</returns>
    public HandSign Next(HandSign sign, long ms)
    {
        if (sign != now) (now, since, done) = (sign, ms, sign == spent.Sign && ms - spent.At < GoneMs);
        if (done) spent = (sign, ms);
        if (sign == HandSign.None || ms - since < Needs(sign)) return HandSign.None;
        if (sign is HandSign.Point or HandSign.Pinch or HandSign.Two) return sign;
        if (done) return HandSign.None;
        done = true; spent = (sign, ms);
        return sign;
    }
}

/// <summary>What the owner's face is like, in numbers. No picture can be made from it.</summary>
public sealed record FaceKey(float[] Middle, DateTime At)
{
    /// <summary>So alike two pictures of one person are. The makers of SFace measured 0.363; a little more, for a stranger must not steer the PC.</summary>
    public const double Limit = 0.42;
    /// <summary>So many looks at the face make a key.</summary>
    public const int Looks = 15;

    public bool Is(float[] face) => Same.Alike(Middle, face) >= Limit;

    /// <summary>Null: these are not all of one face.</summary>
    public static FaceKey? Learn(IReadOnlyList<float[]> looks, DateTime now)
    {
        if (looks.Count < Looks) return null;
        var middle = Same.Middle(looks);
        return looks.All(l => Same.Alike(middle, l) >= 0.6) ? new(middle, now) : null;
    }
}
