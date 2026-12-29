using System.Runtime.InteropServices;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>Presses that last: drags, strokes, and clicks with other buttons or with keys held.</summary>
internal static partial class Input
{
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x20, MOUSEEVENTF_MIDDLEUP = 0x40, MOUSEEVENTF_HWHEEL = 0x1000;
    private const int SM_CXDRAG = 68, SM_CYDRAG = 69, SM_CXDOUBLECLK = 36, SM_CYDOUBLECLK = 37, SM_SWAPBUTTON = 23;
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();

    /// <summary>How far the pointer may go from a press before Windows calls it a drag. The owner can change it.</summary>
    public static double Slop => Math.Max(GetSystemMetrics(SM_CXDRAG), GetSystemMetrics(SM_CYDRAG));

    /// <summary>Two presses within this time, in milliseconds, and this many pixels are a double click. The owner can change both.</summary>
    public static (int Ms, double Far) Twice => ((int)GetDoubleClickTime(), Math.Max(GetSystemMetrics(SM_CXDOUBLECLK), GetSystemMetrics(SM_CYDOUBLECLK)));

    /// <summary>SendInput presses the button as it lies on the mouse. For an owner who swapped the two, the main one is the right one.</summary>
    private static uint Swapped(uint flags) => GetSystemMetrics(SM_SWAPBUTTON) == 0 ? flags : flags switch
    {
        MOUSEEVENTF_LEFTDOWN => MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_LEFTUP => MOUSEEVENTF_RIGHTUP,
        MOUSEEVENTF_RIGHTDOWN => MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_RIGHTUP => MOUSEEVENTF_LEFTUP,
        _ => flags,
    };

    /// <summary>Keys, move and clicks go out as one group, so nothing the owner does lands between them.</summary>
    public static void Tap(PointD p, Tap with, Pass? pass = null)
    {
        var (down, up) = with.Button switch
        {
            "right" => (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP),
            "middle" => (MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP),
            _ => (MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP),
        };
        var held = with.Keys.Select(Code).ToList();
        var list = held.Select(k => Press(k, false)).Append(MoveTo(p)).ToList();
        for (int n = 0; n < with.Count; n++) { list.Add(Mouse(down)); list.Add(Mouse(up)); }
        // Alt that comes up after nothing but itself opens the menu bar. The blank key prevents that.
        if (with.Keys.Contains("alt")) { list.Add(Key(0xE8, false)); list.Add(Key(0xE8, true)); }
        for (int i = held.Count - 1; i >= 0; i--) list.Add(Press(held[i], true));
        Send(pass, CancellationToken.None, list.ToArray());
    }

    // ---- a button that stays down ------------------------------------------------------------------------------

    private static readonly object holding = new();
    private static bool held, watching;
    /// <summary>A button is down, for a job or for the owner's hand.</summary>
    public static bool Holding { get { lock (holding) return held; } }
    /// <summary>Counts the presses. <c>late</c>: the one Windows did not let end at the first try, and <c>end</c>: where it is to end.</summary>
    private static int press, late;
    private static PointD? end;

    /// <summary>Moves at once. While a button is down there is no time to wait for the owner's keys: <see cref="Ready"/> did that before.</summary>
    public static void Move(PointD p) => SendNow(MoveTo(p));

    /// <summary>Turns the wheel where the pointer is, so many notches at once. Up is above 0.</summary>
    public static void Wheel(double notches) => SendNow(Mouse(MOUSEEVENTF_WHEEL, data: (int)(notches * 120)));

    /// <param name="rest">How long the pointer is there before the press, in milliseconds: some handles show only under the pointer.</param>
    public static void Down(PointD p, int rest, CancellationToken token, Pass? pass = null)
    {
        Mine(pass);
        lock (holding)
        {
            Up();
            if (held) throw new OnyxError("Windows refused the input event.");
        }
        if (rest > 0) { Move(p); token.WaitHandle.WaitOne(rest); token.ThrowIfCancellationRequested(); }
        lock (holding)
        {
            if (!watching)
            {
                // A crash must not leave the owner with a button that is stuck down.
                watching = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Up();
                AppDomain.CurrentDomain.UnhandledException += (_, _) => Up();
            }
            Mine(pass);
            SendNow(MoveTo(p), Mouse(MOUSEEVENTF_LEFTDOWN));
            // Refused, it never went down, and there is nothing to let go.
            held = true; press++;
        }
    }

    /// <summary>
    /// Lets go of the button <see cref="Down"/> pressed, or does nothing. It never waits and never throws, so it can run while anything
    /// else fails. Windows refuses the event while the lock screen or a question of its own is up: then it tries again until it goes through.
    /// </summary>
    /// <param name="back">Goes there first.</param>
    public static void Up(PointD? back = null)
    {
        lock (holding)
        {
            if (!held) return;
            // Never where the owner's pointer is by then: half a drag could drop its file on anything.
            if (late == press) back = end;
            try
            {
                if (back is { } p) SendNow(MoveTo(p), Mouse(MOUSEEVENTF_LEFTUP)); else SendNow(Mouse(MOUSEEVENTF_LEFTUP));
                held = false;
            }
            catch (OnyxError e)
            {
                if (late == press) return;
                Log("letting go", e);
                (late, end) = (press, back);
                _ = Again(press);
            }
        }
    }

    private static async Task Again(int mine)
    {
        while (true)
        {
            await Task.Delay(200).ConfigureAwait(false);
            PointD home;
            lock (holding)
            {
                if (!held || press != mine) return;
                home = Pointer;
                Up();
                if (held) continue;
            }
            // The owner has worked on since. First the app has to see the button come up at its place.
            await Task.Delay(100).ConfigureAwait(false);
            lock (holding) if (press == mine && end is { } there) Home(home, there);
            return;
        }
    }

    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    /// <summary>Lets <see cref="Thread.Sleep(int)"/> wait single milliseconds. Without it every wait is 16 ms, and a curve gets corners.</summary>
    public static void Fine(bool on) => _ = on ? timeBeginPeriod(1) : timeEndPeriod(1);
}
