namespace Onyx.Core;

/// <summary>
/// A piece of the window when the AI got its picture and the same piece of the screen now, as grey levels, row by row. Full size, not
/// as in the picture: a small icon in a wide window has too few pixels left there to tell it from another one. Memory only.
/// </summary>
public sealed record Patch(byte[] Was, byte[] Now, int Width)
{
    /// <summary>The piece is a square of this many pixels of the picture.</summary>
    public const int Side = 96;
    /// <summary>The light tint of a button under the pointer changes a pixel by no more than this.</summary>
    private const int Tint = 40;
    /// <summary>A text caret is at most this wide and at least this tall, in pixels of the desktop.</summary>
    private const int CaretWide = 4, CaretTall = 10;

    /// <summary>Still the same place: nothing but a tint or a caret that came or went.</summary>
    // shortcut: an icon that only lost or got one thin upright, as from a plus to a minus, passes for a caret; look at the keyboard focus as well if that gets in the way.
    public bool Same => Fits(null);

    /// <summary>The same place, apart from what moves there by itself. <paramref name="moving"/> is where <see cref="Moved"/> saw that.</summary>
    public bool Fits(RectD? moving)
    {
        if (Width <= 0 || Was.Length == 0 || Was.Length != Now.Length) return false;
        // It was watched for a moment only, so it gets twice the room.
        var room = moving is { } m ? new RectD(m.X - m.Width / 2, m.Y - m.Height / 2, 2 * m.Width, 2 * m.Height) : RectD.Zero;
        return Differs(Was, room) is not { } box || box.Width <= CaretWide && box.Height >= CaretTall;
    }

    /// <summary>Where something moved since <paramref name="before"/>, an earlier look at the same piece, together with <paramref name="seen"/>. Null: nothing moved.</summary>
    public RectD? Moved(Patch before, RectD? seen)
    {
        if (before.Now.Length != Now.Length || Differs(before.Now, RectD.Zero) is not { } box) return null;
        if (seen is not { } s) return box;
        double left = Math.Min(box.MinX, s.MinX), top = Math.Min(box.MinY, s.MinY);
        return new(left, top, Math.Max(box.MaxX, s.MaxX) - left, Math.Max(box.MaxY, s.MaxY) - top);
    }

    /// <summary>The box around every pixel outside <paramref name="but"/> that is another one now.</summary>
    private RectD? Differs(byte[] was, RectD but)
    {
        int left = Width, right = -1, top = -1, bottom = -1;
        for (int i = 0; i < was.Length; i++)
        {
            if (Math.Abs(was[i] - Now[i]) <= Tint || but.Contains(new(i % Width, i / Width))) continue;
            left = Math.Min(left, i % Width); right = Math.Max(right, i % Width);
            if (top < 0) top = i / Width;
            bottom = i / Width;
        }
        return right < 0 ? null : new RectD(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>The piece around a place on the desktop, in pixels of the picture and never outside it.</summary>
    public static RectD Around(Glimpse picture, PointD at)
    {
        int width = Math.Min(Side, picture.Width), height = Math.Min(Side, picture.Height);
        double x = Math.Floor((at.X - picture.Area.X) * picture.Width / picture.Area.Width), y = Math.Floor((at.Y - picture.Area.Y) * picture.Height / picture.Area.Height);
        return new(Math.Clamp(x - width / 2, 0, picture.Width - width), Math.Clamp(y - height / 2, 0, picture.Height - height), width, height);
    }
}
