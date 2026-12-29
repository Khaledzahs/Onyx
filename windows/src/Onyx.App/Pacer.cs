using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;

namespace Onyx.App;

/// <summary>
/// The one clock for what moves. It goes with the pictures that Windows puts on the display, and leaves out some only where that is still sixty a second.
/// Each picture gets its time, so after a late one the movement goes on from where it should be, and nothing is made up for.
/// </summary>
/// <remarks>
/// WPF has such a clock too (<see cref="CompositionTarget.Rendering"/>), but on a fast display it waits with a timer that is up to 16 ms late: at 240 Hz its
/// pictures came 8 to 33 ms apart. It is what is left on a Windows without the other one (Windows 10).
/// </remarks>
internal sealed class Pacer(Action<double> move)
{
    /// <summary>What it aims at: sixty a second.</summary>
    internal const double Usual = 1 / 60.0;
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private bool on;
    /// <summary>The thread that waits for Windows. Another one, or none, tells it to end.</summary>
    private volatile Thread? clock;
    private int waiting;
    private double last = double.NaN, heard = double.NaN;
    private int made, dropped;
    private long since = Environment.TickCount64;

    public bool On
    {
        get => on;
        set
        {
            if (value == on) return;
            (on, last, heard) = (value, double.NaN, double.NaN);
            Count();
            CompositionTarget.Rendering -= Each;
            clock = null;
            if (!on) return;
            if (Exists) (clock = new Thread(Listen) { IsBackground = true, Name = "Onyx pacer" }).Start();
            else CompositionTarget.Rendering += Each;
        }
    }

    /// <summary>Waits for one picture after the other and has the window move for it. A window that is busy gets the next one only when it is through.</summary>
    private void Listen()
    {
        while (clock == Thread.CurrentThread)
        {
            var began = Stopwatch.GetTimestamp();
            var ticked = DCompositionWaitForCompositorClock(0, 0, 100) == 0;
            // With the display off it may not wait at all.
            if (!ticked) { if (Stopwatch.GetElapsedTime(began).TotalMilliseconds < 50) Thread.Sleep(50); continue; }
            if (Interlocked.Exchange(ref waiting, 1) == 1) continue;
            var mine = Thread.CurrentThread;
            ui.BeginInvoke(DispatcherPriority.Render, () => { waiting = 0; if (clock == mine) Each(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency); });
        }
    }

    [DllImport("dcomp.dll")] private static extern uint DCompositionWaitForCompositorClock(uint count, nint handles, uint ms);
    private static bool Exists { get; } = NativeLibrary.TryLoad("dcomp.dll", typeof(Pacer).Assembly, DllImportSearchPath.System32, out var dll) && NativeLibrary.TryGetExport(dll, nameof(DCompositionWaitForCompositorClock), out _);

    private void Each(object? _, EventArgs e) => Each(((RenderingEventArgs)e).RenderingTime.TotalSeconds);

    internal void Each(double at)
    {
        // WPF tells of one picture twice when something else wants one.
        if (at - heard < 0.002) return;
        // It waits only when the next one still comes in time for sixty a second: each one at 60 or 100 Hz, every second at 120 or 144, every fourth at 240.
        var (gap, step) = (at - last, at - heard);
        heard = at;
        if (gap + step <= Usual * 1.05) return;
        last = at;
        made++;
        // The first one after a pause has none before it.
        if (gap > 1.5 * Usual) dropped += (int)Math.Round(gap / Usual) - 1;
        move(at);
    }

    /// <summary>The pictures since it was asked last: how many a second, and how many of sixty a second were left out. Null: it stood still, or was asked a moment ago.</summary>
    public (double Fps, int Dropped)? Count()
    {
        var (now, was, n, d) = (Environment.TickCount64, since, made, dropped);
        (since, made, dropped) = (now, 0, 0);
        return n == 0 || now - was < 500 ? null : (n * 1000.0 / (now - was), d);
    }
}
