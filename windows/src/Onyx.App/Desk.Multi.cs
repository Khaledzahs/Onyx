using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>Input that belongs to a job, what the owner's own hands do, and windows behind theirs. The declarations are in Desk.cs, the rest of the mouse and the clipboard in Desk.Mouse.cs.</summary>
internal sealed partial class RealDesk
{
    // ---- with a pass ----

    /// <summary>On the UI thread it returns before the window is there: Windows can take more than a second, and the pill and the other jobs need the thread.</summary>
    public void Raise(nint window, Pass? pass = null)
    {
        if (pass is { Live: false }) throw new TookOver();
        if (Dispatcher.FromThread(Thread.CurrentThread) is null) Native.Raise(window); else _ = Native.RaiseAsync(window);
    }
    public void Click(PointD at, int count = 1, bool right = false, Pass? pass = null) => Input.Click(at, count, right, pass: pass);
    public void Keys(IReadOnlyList<string> keys, Pass? pass = null) => Input.Keys(keys, pass: pass);
    public Task<int> Type(string text, Func<Task> stillOk, Func<Task> afterKey, CancellationToken token, Pass? pass = null) => Input.Type(text, stillOk, afterKey, token, pass);
    public Task Scroll(int lines, RectD window, CancellationToken token, Pass? pass = null) => Input.Scroll(lines, window, token, pass: pass);

    // ---- the owner's hands ----

    public long IdleMs => Hands.Owner.IdleMs(Environment.TickCount64);
    public bool Held => Hands.Owner.Held;
    public bool Deaf => Hands.Owner.Deaf;
    public (His What, string Letters) Since(long tick) => Hands.Owner.Since(tick);
    public (long Count, nint Window) Chosen => Hands.Owner.Chosen(Environment.TickCount64, Foreground is var front && Aside(front) ? 0 : front);
    public void Opened(nint window) => Hands.Owner.Opened(Environment.TickCount64, window);
    public IDisposable NoEnter(nint window) => Hands.Owner.NoEnter(window);

    // ---- windows behind theirs ----

    /// <summary>
    /// A browser stops drawing a window that is covered whole, and then it answers with what the page showed before. So one of nine places,
    /// the corners, the edges and the middle, must be the window itself.
    /// </summary>
    public bool Readable(nint window)
    {
        if (!Native.IsWindowVisible(window) || Native.IsIconic(window) || Native.Cloaked(window)) return false;
        var r = Native.Frame(window);
        // The corners of a window are round, so not the first pixels.
        const int edge = 12;
        var across = new[] { r.Left + edge, (r.Left + r.Right) / 2, r.Right - edge };
        var down = new[] { r.Top + edge, (r.Top + r.Bottom) / 2, r.Bottom - edge };
        return across.Any(x => down.Any(y => Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = x, Y = y }), Native.GA_ROOT) == window));
    }

    /// <summary>These all know --new-window. Another one could open the address in the window that the owner reads.</summary>
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase) { "msedge.exe", "chrome.exe", "brave.exe", "vivaldi.exe", "opera.exe", "firefox.exe", "comet.exe" };

    /// <summary>The address goes to a program as an argument, so it must be a web page: never a file, and never a switch.</summary>
    internal static string? Page(string address) => Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme is "https" or "http" ? url.AbsoluteUri : null;

    /// <summary>
    /// The new window comes to the front by itself, once. It is moved out of the owner's way here; giving their window back belongs to the
    /// job, as after every borrow, also when this returns null.
    /// </summary>
    public Task<nint?> NewWindow(string address, CancellationToken token) => Task.Run<nint?>(async () =>
    {
        if (Page(address) is not { } page) return null;
        if (Native.DefaultBrowser() is not { } exe || !Browsers.Contains(Path.GetFileName(exe))) return null;
        var theirs = Native.GetForegroundWindow();
        var before = PageWindows(exe);
        try { using var started = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--new-window", page }, UseShellExecute = false }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { Native.Log("new window", e); return null; }
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < new Limits().WindowMs;)
        {
            await Task.Delay(50, token);
            var came = PageWindows(exe).Except(before).ToList();
            if (came.Count == 0) continue;
            // Two at once: the browser brought back what was open the last time, or the owner opened one. Nobody can tell which is ours.
            if (came.Count > 1) return null;
            Opened(came[0]);
            var alone = Displays().Count < 2;
            Move(came[0], Beside(Frame(theirs), Frame(came[0]), Displays()), fill: false);
            if (alone && theirs != 0) Native.SetWindowPos(came[0], theirs, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            return came[0];
        }
        return null;
    }, token);

    /// <summary>The browser's windows with a page: no menus, bubbles or dialogs.</summary>
    private static List<nint> PageWindows(string exe)
    {
        var found = new List<nint>();
        Native.EnumWindows((h, _) =>
        {
            if (Native.IsWindowVisible(h) && !Native.Cloaked(h) && Native.GetWindow(h, Native.GW_OWNER) == 0
                && ((long)Native.GetWindowLongPtr(h, Native.GWL_STYLE) & Native.WS_THICKFRAME) != 0
                && ((long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) == 0
                && string.Equals(Native.ExePath(Native.Pid(h)), exe, StringComparison.OrdinalIgnoreCase)) found.Add(h);
            return true;
        }, 0);
        return found;
    }

    /// <summary>
    /// Where a job's window goes: off the screen the owner's window is on. With one screen it fills that, behind their window, and what
    /// theirs leaves free is the strip that keeps it readable.
    /// </summary>
    internal static RectD Beside(RectD theirs, RectD mine, IReadOnlyList<Display> screens)
    {
        Display? On(RectD r) => screens.FirstOrDefault(s => s.Whole.Contains(new PointD(r.X + r.Width / 2, r.Y + r.Height / 2)));
        if (screens.Count == 1) return screens[0].Free;
        return On(mine) is { } here && here != On(theirs) ? mine : SnapRect.For("next", mine, screens) ?? mine;
    }
}
