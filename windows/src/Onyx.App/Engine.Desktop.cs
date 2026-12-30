using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>Steps that move between windows, slow scrolling, and the last look before a click in a picture.</summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>Set while a page scrolls by itself. Cancelling it ends the scrolling as a finished step, not as a stop.</summary>
        public CancellationTokenSource? Gliding;
        /// <summary>For the log: how long <see cref="Behind"/> took, in milliseconds.</summary>
        public int? WindowsMs;
    }

    /// <summary>"Put this on the left half", "minimize this": steps for spoken window commands that need no AI. Null: not one.</summary>
    private static Local? Windowed(string text) => WindowTalk.Match(text);

    /// <summary>The open windows and the screens, for "windows".</summary>
    private Task<(IReadOnlyList<Place> Windows, IReadOnlyList<RectD> Screens)> ListWindows(Job j) =>
        Task.Run<(IReadOnlyList<Place>, IReadOnlyList<RectD>)>(() => (desk.OpenWindows(), desk.Displays().Select(d => d.Whole).ToList()), j.Token);

    /// <summary>The same list when the words name an app that is open behind the one in front, or its title, or only say to go back to something, since going there needs its number. Null: they do not, or the list came late.</summary>
    private async Task<(IReadOnlyList<Place> Windows, IReadOnlyList<RectD> Screens)?> Behind(Job j, Front front)
    {
        var (clock, said) = (Stopwatch.StartNew(), Naming(j));
        var windows = await Part(() =>
        {
            var all = desk.OpenWindows();
            return all.Any(w => w.Id != (int)front.Hwnd && About(w, said)) || (Going.Of(j.Text) is { Back: true } && all.Count > 1) ? Named(j, all) : null;
        }, j.Token);
        j.WindowsMs = (int)clock.ElapsedMilliseconds;
        return windows is null ? null : (windows, desk.Displays().Select(d => d.Whole).ToList());
    }

    /// <summary>
    /// The words that may name an app to open. A job that the AI split off in words of its own ("minimize Claude" for "minimize like Cloud") may do
    /// nothing else by them, but an app that the owner named before the split is named.
    /// </summary>
    private static IReadOnlyList<string> Naming(Job j) => j is { Split: true, Unsure: false } ? j.Words.Concat(j.Owners).ToList() : j.Words;

    /// <summary>"window 2": that window of <see cref="Job.Listed"/> to the front, after <see cref="Safety.CheckWindow"/>.</summary>
    private async Task<string?> ToWindow(Job j, int n)
    {
        if (j.Listed is not { } listed || n < 1 || n > listed.Windows.Count) throw new Miss("That window is not on the list. The open windows are listed now.");
        var place = listed.Windows[n - 1];
        if (StillOpen(place.Id, place.Pid) is not { } goal) throw new Miss("That window is closed. The open windows are listed now.");
        // Text on a screen must not be able to pick the window: the owner named the app, or said where it is.
        Settle(j, Safety.CheckWindow(goal.Name, goal.Exe, Goal(j)), goal.Exe);
        return await BringUp(j, goal, $"brought the {Prompt.Quote(goal.Name, 40)} window to the front");
    }

    /// <summary>"back 12": to the app and window where that request ended.</summary>
    private async Task<string?> GoBack(Job j, int id)
    {
        if (talk.Find(t => t.Done.Id == id).Home is not { } home) throw new Miss($"Request #{id} is not in the recent conversation.");
        if (StillOpen(home.Hwnd, home.Pid) is not { } goal) throw new Miss($"The window of request #{id} is closed. Open {home.Name} and find it again.");
        // No CheckWindow: the owner worked there before. What is typed or pressed there is checked as everywhere.
        return await BringUp(j, goal, $"went back to {Prompt.Quote(goal.Name, 40)}, where request #{id} ended");
    }

    /// <summary>The window, unless it was closed. Windows uses the number of a closed one again, and lets a window that its program only hid (in the tray) take the front unseen.</summary>
    private Front? StillOpen(nint window, int pid) => desk.Of(window) is { } goal && goal.Pid == pid && !desk.Aside(window) ? goal : null;

    private async Task<string?> BringUp(Job j, Front goal, string did)
    {
        var was = desk.Front;
        await Quiet(j);
        // It leaves the window in front anyway, whichever that is.
        Still(j, null);
        j.Acted();
        await Task.Run(() => desk.Raise(goal.Hwnd, j.Pass), j.Token);
        // A dialog that belongs to the window takes the front in its place.
        bool There() => desk.Foreground is var front && (front == goal.Hwnd || desk.Main(front) == goal.Hwnd);
        if (!await Came(There, j.Token)) throw new Miss($"Windows did not bring the {goal.Name} window to the front.");
        return Moved(j, was, did);
    }

    /// <summary>"snap left": one of <see cref="Step.Snap.Places"/>.</summary>
    private async Task<string?> SnapTo(Job j, Front front, string where)
    {
        NotBlocked(front);
        Place? Find(nint id) => desk.OpenWindows().FirstOrDefault(p => p.Id == (int)id);
        var (window, screens) = await Task.Run(() => (Find(front.Hwnd) ?? Find(desk.Main(front.Hwnd)), desk.Displays()), j.Token);
        // The desktop is in front, or a window without a title.
        if (window is null) throw new Miss("There is no window in front to move.");
        nint id = window.Id;
        var own = j.Mark.Lane == "instant";
        if (!own) await Quiet(j);
        Still(j, front, own);
        if (where == "minimize")
        {
            j.Acted();
            await Quick(() => desk.Minimize(id), j.Token);
            if (!await Came(() => Find(id) is not { Minimized: false }, j.Token)) throw new Miss("That window does not let itself be minimized.");
            // Windows brings up the next window by itself, a moment later.
            await Came(() => desk.Foreground is var now && now != 0 && now != front.Hwnd, j.Token);
            return Moved(j, front, $"minimized {Prompt.Quote(window.App, 40)}");
        }
        if (SnapRect.For(where, window.Rect, screens) is not { } to) throw new Miss(where == "next" ? "There is only one screen." : "There is no screen to move it on.");
        j.Acted();
        await Quick(() => desk.Move(id, to, screens.Any(s => SnapRect.Fills(to, s.Free))), j.Token);
        var now = await Task.Run(() => Find(id)?.Rect ?? to, j.Token);
        if (SnapRect.Near(now, to, 8)) return "snapped " + where;
        if (now == window.Rect) throw new Miss("That window does not let itself be moved.");
        return $"snapped {where}, but the window keeps a size of its own";
    }

    /// <summary>
    /// The engine tells windows apart by their program (<see cref="Front.Same"/>). After a switch between two windows of one program the
    /// rest of the plan would run on the control list of the wrong one, so the step is written down here and null asks for a new look.
    /// </summary>
    private string? Moved(Job j, Front? was, string did)
    {
        if (was is null || desk.Front is not { } now || now.Hwnd == was.Hwnd || !now.Same(was)) return did;
        j.Trail.Add(did); Stamp(j, "acted"); Follow(j);
        return null;
    }

    /// <summary>Another program's window answers these calls itself, and a program that hangs never does.</summary>
    private static async Task Quick(Action call, CancellationToken token)
    {
        try { await Task.Run(call, token).WaitAsync(TimeSpan.FromSeconds(2), token); }
        catch (TimeoutException) { throw new Miss("That app does not respond."); }
    }

    private static async Task<bool> Came(Func<bool> there, CancellationToken token)
    {
        for (int n = 0; n < 50; n++)
        {
            if (await Task.Run(there, token)) return true;
            await Task.Delay(20, token);
        }
        return false;
    }

    /// <summary>"scroll down end" and "scroll down slowly": until the page ends, or the owner speaks, clicks or presses a key.</summary>
    private async Task<string?> Glide(Job j, Front front, bool down, bool toEnd, bool own)
    {
        NotBlocked(front);
        using var ends = j.Gliding = CancellationTokenSource.CreateLinkedTokenSource(j.Token);
        j.Acted();
        (PointD Home, PointD At)? put = null;
        try
        {
            return await Glide(async lines =>
            {
                // While the owner's hand moves the pointer outside the window, a scroll would take it there and back and undo the move.
                for (var was = desk.Pointer; !desk.Frame(front.Hwnd).Contains(was); was = desk.Pointer)
                {
                    await Task.Delay(60, ends.Token);
                    if (desk.Pointer == was) break;
                }
                if (!own && !j.Touched) await Quiet(j);
                ends.Token.ThrowIfCancellationRequested();
                // It may go on for minutes, so others get the floor between two scrolls.
                if (j.Pass is null && !await Grab(j, new Step.Scroll(lines))) throw new Miss("The window shows something else now.");
                Carry(j, front);
                Still(j, front, own);
                put ??= desk.Into(desk.Frame(front.Hwnd), j.Pass);
                await desk.Scroll(lines, desk.Frame(front.Hwnd), ends.Token, j.Pass);
                if (queue.Count > 0) await Release(j);
            }, () => Task.Run(() => desk.Layout(front), ends.Token), down, toEnd, ends.Token);
        }
        // New words end the scrolling, not the request.
        catch (OperationCanceledException) when (!j.Token.IsCancellationRequested) { return $"scrolled {(down ? "down" : "up")} until the owner spoke"; }
        finally { j.Gliding = null; if (put is { } p) desk.Home(p.Home, p.At); }
    }

    /// <param name="layout">Where things are in the window, or null when that cannot be read.</param>
    /// <param name="tick">The wait after each scroll, in milliseconds. Null: 220 to the end, and 370 for slow, which is about 90 pixels a second.</param>
    internal static async Task<string> Glide(Func<int, Task> scroll, Func<Task<Glance?>> layout, bool down, bool toEnd, CancellationToken token, int? tick = null)
    {
        var way = down ? 1 : -1;
        var before = await layout();
        var (still, blind) = (0, 0);
        async Task<bool> Ends()
        {
            var now = await layout();
            // A window that cannot be read looks the same each time and still moves.
            blind = now is null ? blind + 1 : 0;
            still = Settling.Steady(now, before) ? still + 1 : 0;
            before = now;
            return still >= 3;
        }
        if (toEnd)
        {
            for (int n = 0; n < 60 && blind < 20; n++)
            {
                await scroll(60 * way);
                await Task.Delay(tick ?? 220, token);
                if (await Ends()) return $"scrolled to the {(down ? "end" : "top")}";
            }
            return blind > 0 ? "scrolled a long way, but this app does not tell whether that is the end" : "scrolled a long way, and the page still goes on";
        }
        for (int n = 1; n <= 15 * 60 * 1000 / 370; n++)
        {
            await scroll(way);
            await Task.Delay(tick ?? 370, token);
            // Every one and a half seconds, so the reading does not make the scrolling stutter.
            if (n % 4 == 0 && await Ends()) return $"scrolled to the {(down ? "end" : "top")}";
        }
        return "scrolled for 15 minutes";
    }

    /// <summary>The screen around <paramref name="at"/> still shows what the picture showed, apart from what moves there by itself, such as a video.</summary>
    private async Task<bool> Unchanged(Job j, Glimpse picture, PointD at)
    {
        if (desk.Front is not { } front) return false;
        Task<Patch> Look() => Task.Run(() => desk.Compare(picture, at, front), j.Token);
        Task<Glance?> Layout() => Task.Run(() => desk.Layout(front, at), j.Token);
        if ((await Look()).Same) return true;
        var (layout, last) = (await Layout(), await Look());
        RectD? moving = null;
        for (int n = 0; n < 5; n++)
        {
            await Task.Delay(150, j.Token);
            var next = await Look();
            // It stands still, so what is different there came to stay.
            if ((moving = next.Moved(last, moving)) is null) return false;
            last = next;
            // A page that scrolls or loads moves too, and then something else is at the place.
            if (next.Fits(moving)) return Place.Top(at, await Task.Run(desk.Windows, j.Token)) == Place.Top(at, j.Seen)
                && (await Layout() is { } now ? Settling.Steady(now, layout) : layout is null)
                && !Later.Renamed(j.Read?.Title ?? "", desk.Title(front.Hwnd));
        }
        return false;
    }
}
