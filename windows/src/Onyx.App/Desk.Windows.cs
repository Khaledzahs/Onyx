using Onyx.Core;

namespace Onyx.App;

/// <summary>Windows and screens: listing, moving, and the last look before a click in a picture.</summary>
internal partial interface IDesk
{
    /// <summary>The open windows, front to back, with their titles. <see cref="Windows"/> is every window that shows, for the place of a click.</summary>
    IReadOnlyList<Place> OpenWindows();
    IReadOnlyList<Display> Displays();
    /// <summary>The window itself, or for a dialog the window it belongs to.</summary>
    nint Main(nint window);
    /// <summary>Puts a window at a place, measured as it shows. <paramref name="fill"/>: the place is a whole screen, where it is maximised and keeps the size it goes back to.</summary>
    void Move(nint window, RectD to, bool fill);
    void Minimize(nint window);
    /// <summary>What a picture showed around a place, and what the screen shows there now.</summary>
    Patch Compare(Glimpse picture, PointD at, Front front);
}

internal sealed partial class RealDesk
{
    public IReadOnlyList<Place> OpenWindows() => Capture.Open();
    public IReadOnlyList<Display> Displays() => Capture.Displays();
    public nint Main(nint window) => Native.GetAncestor(window, Native.GA_ROOTOWNER);
    public Patch Compare(Glimpse picture, PointD at, Front front) => Capture.Compare(picture, at, front);

    public void Minimize(nint window) { if (!Native.IsHungAppWindow(window)) Native.ShowWindow(window, Native.SW_MINIMIZE); }

    public void Move(nint window, RectD to, bool fill)
    {
        static RectD Of(Native.RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        if (Native.IsHungAppWindow(window)) return;
        // Windows of a fixed size only move.
        var size = ((long)Native.GetWindowLongPtr(window, Native.GWL_STYLE) & Native.WS_THICKFRAME) == 0 ? Native.SWP_NOSIZE : 0;
        fill &= size == 0;
        // Never stretched to the whole screen first: Windows would take that for the size the window goes back to.
        if (fill && SnapRect.Fills(Of(Native.WorkArea(window)), to)) { Native.ShowWindow(window, Native.SW_MAXIMIZE); return; }
        // A minimised window can come back maximised, and a maximised one keeps its place whatever it is told.
        for (int n = 0; n < 2 && (Native.IsIconic(window) || Native.IsZoomed(window)); n++) Native.ShowWindow(window, Native.SW_RESTORE);
        var here = Of(Native.WorkArea(window));
        if (fill) to = SnapRect.For("next", Of(Native.Frame(window)), new[] { new Display(here, here), new Display(to, to) })!.Value;
        // A screen of another scale changes the size and the border while the window arrives there, so it may take a second try.
        for (int n = 0; n < 3 && !SnapRect.Near(Of(Native.Frame(window)), to, 1); n++)
        {
            var at = SnapRect.Outer(to, Of(Native.Rect(window)), Of(Native.Frame(window)));
            Native.SetWindowPos(window, 0, (int)at.X, (int)at.Y, (int)at.Width, (int)at.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | size);
        }
        if (fill) Native.ShowWindow(window, Native.SW_MAXIMIZE);
    }
}
