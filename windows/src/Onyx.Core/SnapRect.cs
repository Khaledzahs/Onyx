namespace Onyx.Core;

/// <summary>One screen in pixels of the desktop: all of it, and the part the taskbar leaves free.</summary>
public sealed record Display(RectD Whole, RectD Free);

/// <summary>
/// Where "snap left" and the other places (<see cref="Step.Snap.Places"/>) put a window. Everything is in pixels of the desktop, so
/// screens of different scale need no special case. Windows are measured as they show, without the invisible border (<see cref="Outer"/>).
/// </summary>
public static class SnapRect
{
    /// <summary>Null for "minimize", and when there is no such place: "next" with one screen.</summary>
    public static RectD? For(string where, RectD window, IReadOnlyList<Display> screens)
    {
        if (screens.Count == 0) return null;
        var on = screens.MaxBy(s => Shared(s.Whole, window))!;
        var (x, y, width, height) = on.Free;
        double half = Math.Floor(width / 2), middle = Math.Floor(height / 2);
        return where switch
        {
            "left" => new(x, y, half, height),
            "right" => new(x + half, y, width - half, height),
            "top" => new(x, y, width, middle),
            "bottom" => new(x, y + middle, width, height - middle),
            "full" => on.Free,
            "center" => Center(window, on.Free),
            "next" when screens.Count > 1 => Across(window, on.Free, After(on, screens).Free),
            _ => null,
        };
    }

    private static double Shared(RectD a, RectD b) =>
        Math.Max(0, Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX)) * Math.Max(0, Math.Min(a.MaxY, b.MaxY) - Math.Max(a.MinY, b.MinY));

    /// <summary>From left to right, then round again.</summary>
    private static Display After(Display on, IReadOnlyList<Display> screens)
    {
        var order = screens.OrderBy(s => s.Whole.X).ThenBy(s => s.Whole.Y).ToList();
        return order[(order.IndexOf(on) + 1) % order.Count];
    }

    private static RectD Center(RectD window, RectD free)
    {
        // A window that fills the screen has no middle to go to, so it gets two thirds of it.
        var (width, height) = Fills(window, free) ? (free.Width * 2 / 3, free.Height * 2 / 3) : (Math.Min(window.Width, free.Width), Math.Min(window.Height, free.Height));
        return Whole(free.X + (free.Width - width) / 2, free.Y + (free.Height - height) / 2, width, height);
    }

    /// <summary>The same share of the other screen, at the same spot and never past its edges.</summary>
    private static RectD Across(RectD window, RectD from, RectD to)
    {
        double wide = to.Width / from.Width, high = to.Height / from.Height;
        double width = Math.Min(window.Width * wide, to.Width), height = Math.Min(window.Height * high, to.Height);
        return Whole(Math.Clamp(to.X + (window.X - from.X) * wide, to.X, to.MaxX - width), Math.Clamp(to.Y + (window.Y - from.Y) * high, to.Y, to.MaxY - height), width, height);
    }

    private static RectD Whole(double x, double y, double width, double height) => new(Math.Round(x), Math.Round(y), Math.Round(width), Math.Round(height));

    /// <summary>Two places are the same but for a pixel or two, which rounding and borders cost.</summary>
    public static bool Near(RectD a, RectD b, double by) =>
        Math.Abs(a.MinX - b.MinX) <= by && Math.Abs(a.MinY - b.MinY) <= by && Math.Abs(a.MaxX - b.MaxX) <= by && Math.Abs(a.MaxY - b.MaxY) <= by;

    public static bool Fills(RectD window, RectD free) => Near(window, free, 2);

    /// <summary>
    /// What Windows must be told so that the window shows at <paramref name="to"/>: the invisible border, which is what
    /// <paramref name="rect"/> has more than <paramref name="shown"/>, goes around it.
    /// </summary>
    public static RectD Outer(RectD to, RectD rect, RectD shown) =>
        new(to.X + rect.X - shown.X, to.Y + rect.Y - shown.Y, to.Width + rect.Width - shown.Width, to.Height + rect.Height - shown.Height);
}
