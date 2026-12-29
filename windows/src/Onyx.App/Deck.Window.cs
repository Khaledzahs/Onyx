using System.Windows;
using System.Windows.Interop;
using static Onyx.App.Native;
using Forms = System.Windows.Forms;

namespace Onyx.App;

/// <summary>Where the dashboard stands: in the middle of the screen the first time, then where the owner left it, on each screen its own place. F11 is the whole screen and back.</summary>
internal sealed partial class Deck
{
    /// <summary>It covers the whole screen, because the owner asked for it.</summary>
    public bool Full { get; private set; }
    private WindowState before;
    /// <summary>Where it stood as a usual window, in pixels.</summary>
    private RECT stood;
    private bool placed;

    public void Bring()
    {
        if (!IsVisible)
        {
            var on = Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == main.Settings.Display) ?? Forms.Screen.PrimaryScreen!;
            var at = At(Work(on), Scale(on), main.Settings.Places.GetValueOrDefault(on.DeviceName), Look.Zoom);
            Move(new WindowInteropHelper(this).EnsureHandle(), at);
            placed = true;
            Show();
        }
        if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
        Activate();
        var me = new WindowInteropHelper(this).Handle;
        if (me != 0 && GetForegroundWindow() != me) Raise(me);
    }

    private static RECT Work(Forms.Screen s) => new() { Left = s.WorkingArea.Left, Top = s.WorkingArea.Top, Right = s.WorkingArea.Right, Bottom = s.WorkingArea.Bottom };
    /// <summary>Pixels in one unit of a screen.</summary>
    private static double Scale(Forms.Screen s) => GetDpiForMonitor(MonitorFromPoint(new POINT { X = s.Bounds.Left, Y = s.Bounds.Top }, MONITOR_DEFAULTTONEAREST), 0, out var x, out _) == 0 ? x / 96.0 : 1;
    /// <summary>Twice: the first move may change the scale, and with it the size.</summary>
    private static void Move(nint me, RECT to) { for (var i = 0; i < 2; i++) SetWindowPos(me, 0, to.Left, to.Top, to.Right - to.Left, to.Bottom - to.Top, SWP_NOZORDER | SWP_NOACTIVATE); }

    /// <summary>The place of the window on a screen, in pixels and always whole inside of its work area.</summary>
    /// <param name="scale">Pixels in one unit of that screen.</param>
    /// <param name="kept">From the corner of the work area, in units: x, y, how wide and how high. Null: it was never there, so it stands in the middle.</param>
    internal static RECT At(RECT work, double scale, double[]? kept, double zoom = 1)
    {
        var (wide, high) = (work.Right - work.Left, work.Bottom - work.Top);
        var k = kept is { Length: 4 } && kept.All(double.IsFinite) && kept[2] >= 200 && kept[3] >= 200 ? kept : null;
        int Pixels(double units) => (int)Math.Round(Math.Clamp(units, -100_000, 100_000) * scale);
        var (w, h) = (Math.Min(wide, Pixels(k?[2] ?? Wide * zoom)), Math.Min(high, Pixels(k?[3] ?? High * zoom)));
        var (x, y) = k is null ? ((wide - w) / 2, (high - h) / 2) : (Math.Clamp(Pixels(k[0]), 0, wide - w), Math.Clamp(Pixels(k[1]), 0, high - h));
        return new RECT { Left = work.Left + x, Top = work.Top + y, Right = work.Left + x + w, Bottom = work.Top + y + h };
    }

    /// <summary>It was moved or made another size. Only a usual window has a place that is worth keeping.</summary>
    private void Stood()
    {
        if (!placed || Full || WindowState != WindowState.Normal || new WindowInteropHelper(this).Handle is not (not 0 and var me) || IsIconic(me)) return;
        stood = Rect(me);
    }

    /// <summary>Writes the place down, if it is another one.</summary>
    private void Keep()
    {
        if (stood.Right <= stood.Left) return;
        var on = Forms.Screen.FromRectangle(System.Drawing.Rectangle.FromLTRB(stood.Left, stood.Top, stood.Right, stood.Bottom));
        var (work, scale, s) = (Work(on), Scale(on), main.Settings);
        var now = new double[] { stood.Left - work.Left, stood.Top - work.Top, stood.Right - stood.Left, stood.Bottom - stood.Top }.Select(v => Math.Round(v / scale, 1)).ToArray();
        if (s.Display == on.DeviceName && s.Places.GetValueOrDefault(on.DeviceName) is { } was && was.SequenceEqual(now)) return;
        (s.Display, s.Places[on.DeviceName]) = (on.DeviceName, now);
        s.Save();
    }

    /// <summary>The whole screen, or back to the size and the place from before.</summary>
    public void Fullscreen(bool on)
    {
        if (on == Full) return;
        if (on)
        {
            Stood();
            before = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            Full = true;
            // From a maximized one Windows would keep the task bar free.
            WindowState = WindowState.Normal;
            (WindowStyle, ResizeMode) = (WindowStyle.None, ResizeMode.NoResize);
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            (WindowStyle, ResizeMode) = (WindowStyle.SingleBorderWindow, ResizeMode.CanResize);
            if (new WindowInteropHelper(this).Handle is not 0 and var me && stood.Right > stood.Left) Move(me, stood);
            Full = false;
            WindowState = before;
        }
        Edges();
        RefreshFly();
    }

    /// <summary>The bar that Windows draws above it, in the colours of the rest. Windows 10 knows only the first of the three, and refuses the others without harm.</summary>
    private void Edges()
    {
        if (new WindowInteropHelper(this).Handle is not (not 0 and var me)) return;
        static int Of(string shade) { var c = ((System.Windows.Media.SolidColorBrush)Look.Shade(shade)).Color; return c.R | c.G << 8 | c.B << 16; }
        const int Usual = -1;
        foreach (var (what, value) in new[] { (DWMWA_USE_IMMERSIVE_DARK_MODE, Look.Plain ? 0 : 1), (DWMWA_CAPTION_COLOR, Look.Plain ? Usual : Of("Back")), (DWMWA_BORDER_COLOR, Look.Plain ? Usual : Of("Line")) })
        {
            var v = value;
            _ = DwmSetWindowAttribute(me, what, ref v, sizeof(int));
        }
    }
}
