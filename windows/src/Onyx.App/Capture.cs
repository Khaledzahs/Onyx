using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Takes single pictures, and only when the owner switched them on and a request asked for one (the Windows twin of
/// Look.swift). Nothing is recorded, and no picture is written to disk. The pill is never in one: see Look.Protect.
/// </summary>
internal static class Capture
{
    private static RectD Of(Native.RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    /// <summary>
    /// The windows that show, front to back, each named by its app and its program. Click-through overlays and Onyx's
    /// own windows never count.
    /// </summary>
    public static List<Place> Windows()
    {
        var found = new List<Place>();
        Native.EnumWindows((h, _) =>
        {
            try
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.Cloaked(h)) return true;
                if (((long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE) & Native.WS_EX_TRANSPARENT) != 0) return true;
                var r = Of(Native.Frame(h));
                if (r.Width < 8 || r.Height < 8 || Front.Of(h, shell: true) is not { } f) return true;
                var name = $"{f.Name} {f.Exe}";
                // Past the first 80 only password apps still count, so one far behind is painted over all the same.
                if (found.Count < 80 || Safety.IsPasswordApp(name)) found.Add(new Place(name, r, f.Pid, (int)h));
            }
            catch (Exception e) { Native.Log("windows", e); }
            return true;
        }, 0);
        return found;
    }

    /// <summary>
    /// The open windows for the AI's list, front to back, each with its title: no shell windows, dialogs or palettes, and minimised ones marked.
    /// </summary>
    public static List<Place> Open()
    {
        var found = new List<Place>();
        Native.EnumWindows((h, _) =>
        {
            try
            {
                if (Front.Of(h) is not { } f) return true;
                var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
                var title = Native.Title(h);
                var owner = Native.GetWindow(h, Native.GW_OWNER);
                if (!Listing.Counts(Native.ClassName(h), title.Length > 0, owner != 0 && Shows(owner), (ex & Native.WS_EX_TOOLWINDOW) != 0,
                                    (ex & Native.WS_EX_APPWINDOW) != 0, (ex & Native.WS_EX_TRANSPARENT) != 0)) return true;
                found.Add(new Place(f.Name, Of(Native.Frame(h)), f.Pid, (int)h, Safety.IsPasswordApp($"{f.Name} {f.Exe}") ? "" : title, Native.IsIconic(h)));
            }
            catch (Exception e) { Native.Log("open windows", e); }
            return found.Count < 40;
        }, 0);
        return found;
    }

    /// <summary>Some programs have a hidden or empty main window that owns every real one.</summary>
    private static bool Shows(nint h) => Native.IsWindowVisible(h) && Of(Native.Rect(h)) is { Width: > 8, Height: > 8 };

    public static List<Display> Displays()
    {
        var found = new List<Display>();
        Native.EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
            if (Native.GetMonitorInfoW(monitor, ref info)) found.Add(new Display(Of(info.rcMonitor), Of(info.rcWork)));
            return true;
        }, 0);
        return found;
    }

    /// <summary>
    /// One picture of the front window with its open menus, or of the whole screen that window is on.
    /// <paramref name="windows"/> is <see cref="Windows"/> from the same moment.
    /// </summary>
    /// <param name="part">Only this piece of the desktop, for a closer look. It never shows more than the picture would without it.</param>
    public static Glimpse Take(Front front, bool whole, IReadOnlyList<Place> windows, RectD? part = null)
    {
        if (!whole && Safety.IsPasswordApp($"{front.Name} {front.Exe}")) throw new Miss("I never take pictures of password apps.");
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfoW(Native.MonitorFromWindow(front.Hwnd, Native.MONITOR_DEFAULTTONEAREST), ref info)) throw new Miss("There is no screen to look at.");
        var screen = Of(info.rcMonitor);
        var frame = Of(Native.Frame(front.Hwnd));
        // An open menu can reach past the edge of its window.
        var area = Area(screen, whole ? new() : front.Popups().Select(h => Of(Native.Frame(h))).Append(frame).ToList(), part);
        if (area.Width <= 8 || area.Height <= 8) throw new Miss("That window is not on a screen.");
        return Taken(() =>
        {
            using var full = Copy(area, front, frame, whole, windows);
            return Small(full, area, whole);
        });
    }

    /// <summary>What the picture shows of <paramref name="screen"/>: all of it, or what the window and its menus take up, and of that only <paramref name="part"/>.</summary>
    internal static RectD Area(RectD screen, IReadOnlyList<RectD> window, RectD? part)
    {
        static RectD Both(RectD a, RectD b)
        {
            double left = Math.Max(a.MinX, b.MinX), top = Math.Max(a.MinY, b.MinY);
            return new RectD(left, top, Math.Min(a.MaxX, b.MaxX) - left, Math.Min(a.MaxY, b.MaxY) - top);
        }
        if (window.Count > 0)
        {
            double left = window.Min(r => r.MinX), top = window.Min(r => r.MinY);
            screen = Both(screen, new RectD(left, top, window.Max(r => r.MaxX) - left, window.Max(r => r.MaxY) - top));
        }
        return part is { } p ? Both(screen, p) : screen;
    }

    private static T Taken<T>(Func<T> take)
    {
        try { return take(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ExternalException or ArgumentException)
        {
            // A locked screen or a secure desktop gives nothing to copy.
            Native.Log("picture", e);
            throw new Miss("Windows did not give me a picture.");
        }
    }

    /// <summary>The place around <paramref name="at"/> in a picture taken before, and the same place on the screen now.</summary>
    public static Patch Compare(Glimpse picture, PointD at, Front front)
    {
        var piece = Patch.Around(picture, at);
        return Taken(() =>
        {
            using var now = Copy(Source(picture, piece), front, Of(Native.Frame(front.Hwnd)), picture.Whole, Windows());
            return Compare(picture, piece, now);
        });
    }

    /// <summary>The part of the desktop that a piece of the picture shows, in whole pixels.</summary>
    internal static RectD Source(Glimpse picture, RectD piece)
    {
        double sx = picture.Area.Width / picture.Width, sy = picture.Area.Height / picture.Height;
        double left = Math.Floor(picture.Area.MinX + piece.MinX * sx), top = Math.Floor(picture.Area.MinY + piece.MinY * sy);
        double right = Math.Min(picture.Area.MaxX, Math.Ceiling(picture.Area.MinX + piece.MaxX * sx)), bottom = Math.Min(picture.Area.MaxY, Math.Ceiling(picture.Area.MinY + piece.MaxY * sy));
        return new(left, top, right - left, bottom - top);
    }

    /// <param name="now">What <see cref="Source"/> shows now.</param>
    internal static Patch Compare(Glimpse picture, RectD piece, Bitmap now)
    {
        var from = Source(picture, piece);
        int across = (int)picture.Area.Width, x = (int)(from.X - picture.Area.X), y = (int)(from.Y - picture.Area.Y);
        var was = new byte[now.Width * now.Height];
        for (int row = 0; row < now.Height; row++) Array.Copy(picture.Greys, (y + row) * across + x, was, row * now.Width, now.Width);
        return new Patch(was, Greys(now), now.Width);
    }

    private static byte[] Greys(Bitmap of)
    {
        // Asking a Bitmap for its width is a call into GDI+, too slow for each of eight million pixels.
        int width = of.Width, height = of.Height;
        var data = of.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var greys = new byte[width * height];
            var row = new byte[data.Stride];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < width; x++) greys[y * width + x] = (byte)((row[3 * x] * 29 + row[3 * x + 1] * 150 + row[3 * x + 2] * 77) >> 8);
            }
            return greys;
        }
        finally { of.UnlockBits(data); }
    }

    /// <summary>What shows in <paramref name="area"/>, with password apps painted black. <paramref name="frame"/> is the front window's place.</summary>
    private static Bitmap Copy(RectD area, Front front, RectD frame, bool whole, IReadOnlyList<Place> windows)
    {
        var full = new Bitmap((int)area.Width, (int)area.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var g = Graphics.FromImage(full);
            g.CopyFromScreen((int)area.MinX, (int)area.MinY, 0, 0, full.Size);
            // The windows are listed again after the copy: a password app that opened or moved in between is in the second list.
            foreach (var all in new[] { windows, Windows() }) Cover(g, area, (int)front.Hwnd, frame, whole, all);
            return full;
        }
        catch { full.Dispose(); throw; }
    }

    /// <summary>Paints the password apps black in a picture of <paramref name="area"/>.</summary>
    internal static void Cover(Graphics g, RectD area, int id, RectD frame, bool whole, IReadOnlyList<Place> all)
    {
        RectangleF In(RectD r) => new((float)(r.MinX - area.MinX), (float)(r.MinY - area.MinY), (float)r.Width, (float)r.Height);
        // Beside the front window, a password app behind it can show: next to an open menu, or anywhere on the screen.
        if (!whole) g.SetClip(In(frame), CombineMode.Exclude);
        foreach (var r in Place.Secret(all, id, whole: true)) g.FillRectangle(Brushes.Black, In(r));
        g.ResetClip();
        foreach (var r in Place.Secret(all, id, whole)) g.FillRectangle(Brushes.Black, In(r));
    }

    private static Bitmap Scale(Bitmap full, RectangleF part, int width, int height)
    {
        var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(small);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(full, new Rectangle(0, 0, width, height), part.X, part.Y, part.Width, part.Height, GraphicsUnit.Pixel, edges);
        return small;
    }

    /// <summary>The picture the AI gets of what <paramref name="full"/> shows.</summary>
    internal static Glimpse Small(Bitmap full, RectD area, bool whole)
    {
        var (w, h) = Glimpse.Size(area);
        using var small = Scale(full, new(0, 0, full.Width, full.Height), w, h);
        using var jpeg = new MemoryStream();
        using var options = new EncoderParameters(1);
        options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)Math.Round(Glimpse.Quality * 100));
        small.Save(jpeg, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), options);
        return new Glimpse(jpeg.ToArray(), w, h, area, whole) { Greys = Greys(full) };
    }
}
