using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Onyx.App;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.WindowsCheck;

/// <summary>
/// What only a real desktop can tell about several jobs (--headed T1 to T7). It TAKES OVER the keyboard, the front window, the clipboard and
/// the default browser, so it runs only when the owner said yes and keeps their hands off. It uses its own windows and a page of its own
/// on this PC. "all" is T1 to T4 and T7: T5 needs the owner, and T6 starts six AI sessions of their plan.
/// </summary>
internal static class Headed
{
    private const string Known = "T1 T2 T3 T4 T5 T6 T7 all";

    public static Task Run(Report r, string what)
    {
        if (!Known.Split(' ').Contains(what)) { r.Fail("headed", 0, "one of " + Known); return Task.CompletedTask; }
        var done = new TaskCompletionSource();
        // The clipboard and the hooks need a thread like that of the app.
        var thread = new Thread(() =>
        {
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            ui.BeginInvoke(async () =>
            {
                try { await Tests(r, what, ui); done.SetResult(); }
                catch (Exception e) { done.SetException(e); }
                finally { ui.BeginInvokeShutdown(DispatcherPriority.Normal); }
            });
            Dispatcher.Run();
        }) { Name = "headed" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static async Task Tests(Report r, string what, Dispatcher ui)
    {
        if (what == "T5") { await WithTheOwner(r); return; }
        if (what == "T6") { await Memory(r); return; }
        var start = GetForegroundWindow();
        var desk = new RealDesk();
        using var hooks = new Hooks(ui, "", "");
        using var his = await Box.Start();
        using var pages = new Pages();
        // The hooks start on their own thread.
        for (var i = 0; i < 100 && desk.Deaf; i++) await Task.Delay(20);
        if (hooks.Problem is { } problem || desk.Deaf) { r.Fail("hooks", 0, hooks.Problem ?? "they hear nothing"); return; }
        try
        {
            if (what is "T3" or "all") await NewWindows(r, desk, his, pages);
            if (what is "T1" or "all") await Reading(r, desk, his, pages);
            if (what is "T4" or "all") await Swallowing(r, desk, his);
            if (what is "T7" or "all") await Whose(r, desk, his, pages);
            if (what is "T2" or "all") await Borrows(r, desk, his, pages);
        }
        finally
        {
            desk.GiveBack();
            foreach (var window in pages.Windows) PostMessageW(window, WM_CLOSE, 0, 0);
            Native.Raise(start);
            desk.Dispose();
        }
    }

    // ---- T1: a page read by its handle ---------------------------------------------------------------------------------

    /// <summary>Decides whether a covered page may be read. The page shows the time, so a read tells how old it is.</summary>
    private static async Task Reading(Report r, RealDesk desk, Box his, Pages pages)
    {
        if (await pages.Open(desk, "count") is not { } page || desk.Of(page) is not { } front) { r.Fail("T1", 0, "the page did not open"); return; }
        var screens = desk.Displays();
        var free = screens[0].Free;
        RectD place = new(free.X + 100, free.Y + 100, 1000, 700), beside = new(free.X + 1200, free.Y + 100, 600, 500);
        // The first read of a browser switches its page text on.
        for (var i = 0; i < 40 && Shown(desk.Words(front)) is null; i++) await Task.Delay(100);
        var cases = new List<(string Name, RectD Page, RectD His, bool Shows)>
        {
            ("uncovered", place, beside, true),
            ("half covered", place, new(place.X - 20, place.Y - 20, 520, 760), true),
            ("covered", place, new(place.X - 20, place.Y - 20, 1040, 760), false),
        };
        if (screens.Count > 1) cases.Add(("on the other screen", new(screens[1].Free.X + 100, screens[1].Free.Y + 100, 1000, 700), beside, true));
        else r.Skip("T1 on the other screen", "there is one screen");
        foreach (var (name, at, over, shows) in cases)
        {
            desk.Move(page, at, fill: false); desk.Move(his.Window, over, fill: false);
            await Task.Run(() => desk.Raise(his.Window));
            await Task.Delay(1500);
            var ages = new List<long>();
            var (says, clock) = (0, new Stopwatch());
            for (var i = 0; i < 20; i++)
            {
                if (desk.Readable(page)) says++;
                clock.Start();
                var words = await Task.Run(() => desk.Words(front));
                clock.Stop();
                ages.Add(Shown(words) is { } at100 ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - at100 * 100 : long.MaxValue);
                await Task.Delay(250);
            }
            var fresh = ages.Count(a => a < 1000);
            var detail = $"{fresh} of 20 reads fresh, Readable said yes {says} times, the oldest read is {(ages.Max() == long.MaxValue ? "empty" : ages.Max() + " ms old")}, a read takes {clock.ElapsedMilliseconds / 20} ms";
            // Old text under "readable" is the fault that matters. A fresh one under "not readable" only costs a borrow.
            if (shows ? says == 20 && fresh == 20 : says == 0) r.Pass("T1 " + name, clock.ElapsedMilliseconds, detail); else r.Fail("T1 " + name, clock.ElapsedMilliseconds, detail);
        }
    }

    private static long? Shown(IEnumerable<string> words) => words.Select(w => Regex.Match(w, @"count (\d+)")).FirstOrDefault(m => m.Success) is { } m ? long.Parse(m.Groups[1].Value) : null;

    // ---- T2: borrows while the owner types -----------------------------------------------------------------------------

    /// <summary>The times set <see cref="Limits"/>. All the owner's letters must land in their box, and a whole borrow should take less than a second.</summary>
    private static async Task Borrows(Report r, RealDesk desk, Box his, Pages pages)
    {
        if (await pages.Open(desk, "box") is not { } job || desk.Of(job) is not { } front) { r.Fail("T2", 0, "the page did not open"); return; }
        await Task.Run(() => desk.Raise(his.Window));
        his.Clear();
        var times = new Dictionary<string, List<long>>();
        var (whole, cut, lost, wait) = (new List<long>(), 0, 0, new List<long>());
        using var typist = new Typist(his.Window, job);
        for (var n = 1; n <= 200 && !typist.Away; n++)
        {
            var waited = Stopwatch.StartNew();
            while (desk.IdleMs < new Limits().PauseMs || desk.Held || desk.Deaf) await Task.Delay(10);
            wait.Add(waited.ElapsedMilliseconds);
            var (pass, text, since, all) = (new Pass(1, job), $"answer number {n}, sent by the check", Environment.TickCount64, Stopwatch.StartNew());
            var (ended, stuck) = ("typing between two steps", false);
            // As the engine does, a borrow ends when the owner types. What is sent already, and their window coming back, are waited for.
            async Task<bool> Step(string name, Func<Task<bool>> happened, bool stops = true, int limit = 3000)
            {
                var clock = Stopwatch.StartNew();
                while (!await happened())
                {
                    if (stops && Typing()) { ended = $"typing at “{name}” after {clock.ElapsedMilliseconds} ms"; return false; }
                    if (clock.ElapsedMilliseconds > limit) { ended = $"“{name}” did not happen in {limit} ms"; stuck = true; return false; }
                    await Task.Delay(5);
                }
                if (!times.TryGetValue(name, out var list)) times[name] = list = new();
                list.Add(clock.ElapsedMilliseconds);
                return true;
            }
            bool Typing() => (desk.Since(since).What & (His.Key | His.Click)) != 0;
            var sent = false;
            try
            {
                using var quiet = desk.NoEnter(job);
                var up = await Step("raise", async () => { if (desk.Foreground == job) return true; await Task.Run(() => desk.Raise(job, pass)); return desk.Foreground == job; });
                if (up && !Typing())
                {
                    desk.Lend(text, front, await desk.Keep(default), pass);
                    desk.Keys(new[] { "ctrl", "v" }, pass);
                    var there = await Step("paste until read", () => Task.FromResult(desk.Taken is not null))
                        && await Step("read back", async () => (await Task.Run(() => desk.Field(front)))?.Value?.TrimEnd('\n') == text);
                    if (there && !Typing())
                    {
                        desk.Keys(new[] { "return" }, pass);
                        sent = await Step("sent check", () => Task.FromResult(pages.Sent.Contains(text)), stops: false);
                        if (!sent) lost++;
                    }
                }
                // Only lengths and the kind of control: where the keyboard was when nothing came.
                if (stuck) ended += $"; the keyboard is in {desk.Focus(front)?.Target.Role ?? "nothing"}, the job's box holds {desk.Field(front)?.Value?.Length ?? -1} letters, {(desk.Foreground == job ? "its window is in front" : "its window is NOT in front")}";
            }
            catch (TookOver) { ended = "taken over"; }
            finally
            {
                pass.Live = false;
                desk.GiveBack();
                await Step("give back", async () => { if (desk.Foreground == his.Window) return true; await Task.Run(() => desk.Raise(his.Window)); return desk.Foreground == his.Window; }, stops: false);
            }
            if (sent) whole.Add(all.ElapsedMilliseconds); else { cut++; r.Note($"borrow {n} given up: {ended}"); }
        }
        typist.Dispose();
        await Task.Delay(500);
        if (typist.Away) { r.Fail("T2", 0, "another window came to the front, so the typing stopped. Run it again with nobody at the PC."); return; }
        static string Of(IReadOnlyCollection<long> all) => all.Count == 0 ? "none" : $"{all.Order().ElementAt(all.Count / 2)} ms, the longest {all.Max()} ms";
        foreach (var (name, list) in times) r.Note($"{name}: {Of(list)}");
        r.Note($"wait for a pause: {Of(wait)}");
        var (typed, landed) = (typist.Typed, his.Text);
        var where = $"{typed.Length} letters typed, {landed.Length} in their box, {pages.Strays.Sum(s => s.Length)} in the box of the job; {whole.Count} borrows sent, {cut} given up, {lost} sent without a sign";
        if (typed == landed) r.Pass("T2 letters", 0, where); else r.Fail("T2 letters", 0, where);
        var middle = whole.Count == 0 ? long.MaxValue : whole.Order().ElementAt(whole.Count / 2);
        if (middle < 1000) r.Pass("T2 borrow", middle, Of(whole)); else r.Fail("T2 borrow", whole.Count == 0 ? 0 : middle, Of(whole));
    }

    // ---- T3: a browser window of its own -------------------------------------------------------------------------------

    private static async Task NewWindows(Report r, RealDesk desk, Box his, Pages pages)
    {
        var name = Path.GetFileNameWithoutExtension(DefaultBrowser() ?? "");
        // It never closes the owner's browser, so a cold start is only seen when none runs.
        var cold = Process.GetProcessesByName(name).Length == 0;
        if (!cold) r.Skip("T3 cold", $"{name} is open. Close all its windows and its background process, then run T3 again");
        for (var i = 0; i < 6; i++)
        {
            await Task.Run(() => desk.Raise(his.Window));
            var clock = Stopwatch.StartNew();
            var window = await pages.Open(desk, "count");
            var there = clock.ElapsedMilliseconds;
            var title = i == 0 && cold ? "T3 cold" : "T3 warm " + i;
            if (window is null) { r.Fail(title, there, "no window that is surely ours"); continue; }
            await Task.Run(() => desk.Raise(his.Window));
            var back = clock.ElapsedMilliseconds - there;
            await Task.Delay(500);
            var detail = $"there after {there} ms, their window back after {back} ms more, the new one {(desk.Readable(window.Value) ? "readable" : "NOT readable")}";
            if (desk.Foreground == his.Window && desk.Readable(window.Value)) r.Pass(title, there, detail); else r.Fail(title, there, detail);
        }
    }

    // ---- T4: the Enter that must not reach a window --------------------------------------------------------------------

    /// <summary>Windows skips a hook that answers late, and on this PC it waits for one millisecond.</summary>
    private static async Task Swallowing(Report r, RealDesk desk, Box his)
    {
        await Task.Run(() => desk.Raise(his.Window));
        his.Clear();
        using (desk.NoEnter(his.Window))
            for (var i = 0; i < 200; i++)
            {
                if (desk.Foreground != his.Window) { r.Fail("T4", 0, $"another window came to the front after {i} tries"); return; }
                Typist.Press(0x0D); Typist.Press(0x41);
                await Task.Delay(50);
            }
        Typist.Press(0x0D);
        await Task.Delay(300);
        var got = his.Text;
        var detail = $"{got.TrimEnd('\n').Count(c => c == '\n')} of 200 Enters came through, {got.Count(c => c == 'a')} of 200 letters did, and the one after it {(got.EndsWith('\n') ? "did" : "did NOT")}";
        if (got == new string('a', 200) + "\n") r.Pass("T4", 0, detail); else r.Fail("T4", 0, detail);
    }

    // ---- T5: respond.io, with the owner --------------------------------------------------------------------------------

    /// <summary>
    /// The owner opens respond.io, writes a word in a chat, goes to another chat and comes back. It only looks. The report holds names of
    /// controls and lengths, never a customer's name, a message or a full address.
    /// </summary>
    private static async Task WithTheOwner(Report r)
    {
        r.Note("Click into respond.io in the browser within two minutes. A high beep starts 45 seconds: write a word in the message box of one chat without sending it, click into the message box of another chat, come back and click into the first box again. Two low beeps end it.");
        using var desk = new RealDesk();
        using var automation = new UIA3Automation();
        var (chats, looks, last) = (new List<(string, string?)>(), new List<(int Chat, int Letters)>(), "");
        var clock = new Stopwatch();
        // How the page tells of the open chat, wherever its name stands: kinds, sizes and lengths only.
        string Named(nint window, string who)
        {
            string Kind(FlaUI.Core.AutomationElements.AutomationElement e) => $"{e.Properties.ControlType.ValueOrDefault}{(e.Properties.IsKeyboardFocusable.ValueOrDefault ? " focusable" : "")}{(e.Patterns.Invoke.IsSupported ? " invoke" : "")}";
            var frame = desk.Frame(window);
            return string.Join("; ", automation.FromHandle(window).FindAllDescendants(c => c.ByName(who, FlaUI.Core.Definitions.PropertyConditionFlags.MatchSubstring)).Take(8).Select(e =>
            {
                var (at, chain, up) = (e.Properties.BoundingRectangle.ValueOrDefault, new List<string>(), e.Parent);
                for (var i = 0; i < 4 && up is not null; i++, up = up.Parent) chain.Add(Kind(up));
                return $"{Kind(e)} of {e.Properties.Name.ValueOrDefault?.Length} letters at {at.X - frame.MinX:0},{at.Y - frame.MinY:0} {at.Width}x{at.Height} in {string.Join(" < ", chain)}";
            }));
        }
        for (var wait = Stopwatch.StartNew(); clock.IsRunning ? clock.Elapsed.TotalSeconds < 45 : wait.Elapsed.TotalMinutes < 2; await Task.Delay(250))
        {
            var seen = await Task.Run(() =>
            {
                if (desk.Front is not { } front) return "";
                var url = automation.FromHandle(front.Hwnd).FindFirstDescendant(c => c.ByControlType(ControlType.Document))?.Patterns.Value.PatternOrDefault?.Value.ValueOrDefault;
                if (!Uri.TryCreate(url, UriKind.Absolute, out var at) || !at.Host.EndsWith("respond.io", StringComparison.OrdinalIgnoreCase)) return "";
                var box = desk.Focus(front)?.Target;
                var title = desk.Title(front.Hwnd);
                var open = (at.AbsolutePath, SendCheck.Titled(title));
                var chat = chats.IndexOf(open);
                if (chat < 0) { chat = chats.Count; chats.Add(open); }
                var letters = box is not null && Safety.Message(box, front.Exe, title) ? desk.Field(front)?.Value?.Trim().Length ?? -1 : -1;
                looks.Add((chat, letters));
                var line = $"address {at.Host}{Regex.Replace(at.AbsolutePath, "[0-9a-fA-F-]{4,}|[0-9]+", "#")}, chat {(char)('A' + chat % 26)}, the title names {(open.Item2 is null ? "nobody" : "somebody")}";
                var all = desk.Scan(front)?.Items.Select(i => i.Target).ToList() ?? new();
                var frame = desk.Frame(front.Hwnd);
                line += $", window {frame.MaxX - frame.MinX:0} wide, Onyx sees {string.Join(", ", all.GroupBy(t => t.Role).Select(g => $"{g.Count()} {g.Key}"))}{(open.Item2 is { } who ? "; the name stands in: " + Named(front.Hwnd, who) : "")}";
                if (box is not { IsField: true }) return line + ", no box has the keyboard";
                // What stands above the box in its own column is the head of the chat. The name in it is in the list on the left too.
                var head = all.Where(t => t.Rect.MaxY < box.Rect.MinY && t.Rect.MinX < box.Rect.MaxX && t.Rect.MaxX > box.Rect.MinX && t.Label.Length > 0).OrderBy(t => t.Rect.MinY).Take(5)
                    .Select(t => $"{t.Role} of {t.Label.Length} letters{(all.Any(o => o.Rect.MaxX <= box.Rect.MinX && o.Label.Contains(t.Label, StringComparison.OrdinalIgnoreCase)) ? ", also in the list" : "")}");
                // The engine tells two chats of one person apart by the channel right after the name in a row.
                var rows = all.Where(t => SendCheck.IsRow(t.Role) && t.Rect.MaxX <= box.Rect.MinX).Take(4)
                    .Select(t => $"{t.Role} of {t.Label.Length} letters, {(Regex.Match(t.Label, "WhatsApp|Instagram|Messenger|Facebook|Telegram|TikTok|Viber") is { Success: true } m ? $"{m.Value} after letter {m.Index}" : "no channel")}");
                return $"{line}, box {box.Role} “{Regex.Replace(box.Label, @"\d+", "#")}” holds {letters} letters; above it: {string.Join("; ", head)}; in the list: {string.Join("; ", rows)}";
            });
            if (seen.Length == 0 || seen == last) continue;
            // It counts from here, not from the start: only the window with the keyboard can be read, and the owner has to get there first.
            if (!clock.IsRunning) { clock.Start(); Console.Beep(1000, 300); }
            r.Note($"{clock.Elapsed.TotalSeconds:0} s: {seen}");
            last = seen;
        }
        if (clock.IsRunning) { Console.Beep(400, 200); Console.Beep(400, 200); }
        if (last.Length == 0) { r.Fail("T5", 0, "respond.io was not the window with the keyboard in two minutes; being visible on a screen is not enough"); return; }
        var (missing, kept) = Visits(looks);
        if (missing.Count > 0) r.Fail("T5", 0, "not seen: " + string.Join("; ", missing));
        else r.Pass("T5", 0, $"{chats.Count} chats seen; after coming back the letters were {(kept == true ? "still there" : "gone")}");
    }

    /// <summary>What a visit to the inbox did not show, and whether letters that were left in a box were there again on coming back.</summary>
    /// <param name="looks">Which chat was open, and how many letters its message box held, or -1 when no message box had the keyboard.</param>
    internal static (List<string> Missing, bool? Kept) Visits(IReadOnlyList<(int Chat, int Letters)> looks)
    {
        bool? kept = null;
        for (var i = 0; i + 1 < looks.Count && kept is null; i++)
        {
            var (chat, letters) = looks[i];
            if (letters <= 0 || looks[i + 1].Chat == chat) continue;
            var back = looks.Skip(i + 1).SkipWhile(l => l.Chat != chat).TakeWhile(l => l.Chat == chat).Where(l => l.Letters >= 0).ToList();
            if (back.Count > 0) kept = back.Exists(l => l.Letters == letters);
        }
        var missing = new List<string>();
        if (looks.All(l => l.Letters < 0)) missing.Add("a message box with the keyboard");
        if (looks.Select(l => l.Chat).Distinct().Count() < 2) missing.Add("a second chat");
        if (kept is null) missing.Add("a box that was left with letters in it and had the keyboard again later, so nobody knows whether they stay");
        return (missing, kept);
    }

    // ---- T6: memory ----------------------------------------------------------------------------------------------------

    private static async Task Memory(Report r)
    {
        static Dictionary<int, long> Now() => Process.GetProcesses().Where(p => p.ProcessName is "claude" or "node").ToDictionary(p => p.Id, p => { try { return p.PrivateMemorySize64; } catch (Exception) { return 0; } });
        var before = Now();
        var sessions = Enumerable.Range(0, 6).Select(n => new ClaudeSession("claude-sonnet-5-6", true, Path.Combine(Path.GetTempPath(), "onyx-check-warm-" + n))).ToList();
        try
        {
            foreach (var s in sessions) s.Warm();
            await Task.Delay(20_000);
            var ours = Now().Where(p => !before.ContainsKey(p.Key)).Select(p => p.Value / 1_000_000).ToList();
            var detail = $"{ours.Count} new processes hold {ours.Sum()} MB, the largest {ours.DefaultIfEmpty(0).Max()} MB. Another Claude Code that started meanwhile is counted too";
            if (ours.Count >= 6) r.Pass("T6", 0, detail); else r.Fail("T6", 0, detail);
        }
        finally { foreach (var s in sessions) s.Dispose(); }
    }

    // ---- T7: whose window it is -----------------------------------------------------------------------------------------

    /// <summary>A window that comes right after a click of theirs is not their choice, and a menu or an open list belongs to the window that opened it.</summary>
    private static async Task Whose(Report r, RealDesk desk, Box his, Pages pages)
    {
        static PointD Middle(RectD at) => new(at.X + at.Width / 2, at.Y + at.Height / 2);
        await Task.Run(() => desk.Raise(his.Window));
        var there = Middle(desk.Frame(his.Window));
        if (desk.Owner(there)?.Hwnd != his.Window) { r.Fail("T7", 0, "something covers their box"); return; }
        desk.Move(there);
        // Without the mark of Onyx's own input, so the hooks take it for the owner's.
        SendInput(2, new uint[] { 2, 4 }.Select(flag => new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = flag } } }).ToArray(), Marshal.SizeOf<INPUT>());
        await Task.Delay(50);
        var went = desk.Chosen;
        if (await pages.Open(desk, "list") is not { } page) { r.Fail("T7", 0, "the page did not open"); return; }
        await Task.Delay(500);
        var (now, detail) = (desk.Chosen, $"after the click {(went.Window == his.Window ? "their box" : "another window")}, after the page {(desk.Chosen.Window == his.Window ? "their box" : desk.Chosen.Window == page ? "the page" : "another window")}, {desk.Chosen.Count - went.Count} more choices");
        if (went.Window == his.Window && now == went) r.Pass("T7 choice", 0, detail); else r.Fail("T7 choice", 0, detail);

        foreach (var (name, window, right) in new[] { ("a program's menu", his.Window, true), ("a browser's menu", page, true), ("a browser's list", page, false) })
        {
            await Task.Run(() => desk.Raise(window));
            await Task.Delay(300);
            HashSet<nint> Tops()
            {
                var all = new HashSet<nint>();
                EnumWindows((h, _) => { if (IsWindowVisible(h) && Pid(h) == Pid(window) && !Cloaked(h) && desk.Frame(h) is { Width: > 4, Height: > 4 }) all.Add(h); return true; }, 0);
                return all;
            }
            var before = Tops();
            desk.Click(Middle(desk.Frame(window)), right: right);
            await Task.Delay(700);
            var came = Tops().Except(before).ToList();
            foreach (var h in came)
            {
                var owner = desk.Owner(Middle(desk.Frame(h)));
                var what = $"class {ClassName(h)}, a title of {Title(h).Length} letters, {(GetWindow(h, GW_OWNER) == 0 ? "no owner" : "an owner")}";
                if (owner is not null && desk.Of(window)!.Same(owner)) r.Pass("T7 " + name, 0, what); else r.Fail("T7 " + name, 0, what + ": it counts as another window");
            }
            if (came.Count == 0) r.Skip("T7 " + name, "no window of its own came");
            desk.Keys(new[] { "escape" });
            await Task.Delay(200);
        }
    }

    // ---- the stage -----------------------------------------------------------------------------------------------------

    /// <summary>The owner's box, a program of its own: Onyx never counts its own windows. It tells every letter that reaches it, and closes with this check.</summary>
    public static int Stage()
    {
        var thread = new Thread(() =>
        {
            var box = new System.Windows.Forms.TextBox { Multiline = true, Dock = System.Windows.Forms.DockStyle.Fill, AccessibleName = "Their box" };
            var form = new System.Windows.Forms.Form { Text = "Onyx check: do not type", Width = 700, Height = 500, Controls = { box } };
            box.KeyPress += (_, e) => Console.WriteLine("key " + (int)e.KeyChar);
            form.Shown += (_, _) =>
            {
                Console.WriteLine("window " + form.Handle);
                _ = Task.Run(() => { while (Console.ReadLine() is not null) { } form.BeginInvoke(form.Close); });
            };
            System.Windows.Forms.Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return 0;
    }

    private sealed class Box : IDisposable
    {
        private readonly Process process;
        private readonly StringBuilder text = new();
        private readonly TaskCompletionSource<nint> window = new();
        public nint Window => window.Task.Result;
        public string Text { get { lock (text) return text.ToString(); } }
        public void Clear() { lock (text) text.Clear(); }

        private Box()
        {
            process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--headed stage") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })!;
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data?.Split(' ') is not [var what, var n]) return;
                if (what == "window") window.TrySetResult(nint.Parse(n));
                else if (what == "key") lock (text) text.Append(n is "13" or "10" ? '\n' : (char)int.Parse(n));
            };
            process.BeginOutputReadLine();
        }

        public static async Task<Box> Start()
        {
            var box = new Box();
            await box.window.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return box;
        }

        public void Dispose()
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(3000)) process.Kill();
            process.Dispose();
        }
    }

    /// <summary>Writes as people chat: bursts of one to four seconds with pauses of one to two. Its keys carry no mark, so the hooks take them for the owner's.</summary>
    private sealed class Typist : IDisposable
    {
        private readonly CancellationTokenSource stop = new();
        private readonly StringBuilder typed = new();
        public string Typed { get { lock (typed) return typed.ToString(); } }
        /// <summary>A window that is not of this check was in front. Its app must not get these letters.</summary>
        public volatile bool Away;

        public Typist(nint his, nint job)
        {
            var dice = new Random(7);
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    for (var until = Environment.TickCount64 + dice.Next(1000, 4000); Environment.TickCount64 < until; await Task.Delay(125, stop.Token))
                    {
                        if (GetForegroundWindow() is var front && front != his && front != job)
                        {
                            // For a moment no window is in front while two of them change places.
                            if (front == 0) continue;
                            Away = true;
                            return;
                        }
                        var letter = dice.Next(26);
                        Press((ushort)(0x41 + letter));
                        lock (typed) typed.Append((char)('a' + letter));
                    }
                    await Task.Delay(dice.Next(1000, 2000), stop.Token);
                }
            });
        }

        public static void Press(ushort vk)
        {
            static INPUT Key(ushort vk, uint flags) => new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = flags } } };
            SendInput(2, new[] { Key(vk, 0), Key(vk, 2) }, Marshal.SizeOf<INPUT>());
        }

        public void Dispose() => stop.Cancel();
    }

    /// <summary>Two pages on this PC: one shows the time in tenths of a second, one is a message box that sends with Enter.</summary>
    private sealed class Pages : IDisposable
    {
        private readonly HttpListener server = new();
        private readonly string address;
        private readonly List<string> sent = new(), strays = new();
        public List<nint> Windows { get; } = new();
        public IReadOnlyList<string> Sent { get { lock (sent) return sent.ToList(); } }
        /// <summary>What was in the message box without being sent when the page lost the keyboard, and what was not the job's in a text that was sent.</summary>
        public IReadOnlyList<string> Strays { get { lock (sent) return strays.ToList(); } }

        public Pages()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            address = $"http://localhost:{((IPEndPoint)free.LocalEndpoint).Port}/";
            free.Stop();
            server.Prefixes.Add(address);
            server.Start();
            _ = Task.Run(async () =>
            {
                while (server.IsListening)
                {
                    HttpListenerContext c;
                    try { c = await server.GetContextAsync(); } catch (Exception) { return; }
                    var path = c.Request.Url!.AbsolutePath;
                    using var reader = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                    var body = await reader.ReadToEndAsync();
                    lock (sent)
                    {
                        if (path == "/sent") sent.Add(Regex.Match(body, @"answer number \d+, sent by the check") is { Success: true } m ? m.Value : body);
                        // A borrow that was given up leaves the job's own text in the box. Only the rest is the owner's.
                        body = Regex.Replace(body, @"answer number \d+, sent by the check", "");
                        if (path is "/sent" or "/stray" && body.Trim().Length > 0) strays.Add(body.Trim());
                    }
                    var page = Encoding.UTF8.GetBytes(path switch { "/count" => Count, "/box" => Message, "/list" => List, _ => "" });
                    c.Response.ContentType = "text/html; charset=utf-8";
                    c.Response.OutputStream.Write(page);
                    c.Response.Close();
                }
            });
        }

        private const string Count = """
            <!doctype html><title>Onyx check: time</title><p id=t>count 0</p>
            <script>setInterval(() => t.textContent = 'count ' + Math.floor(Date.now() / 100), 100)</script>
            """;
        private const string List = """
            <!doctype html><title>Onyx check: list</title><select style="position:fixed;inset:0;width:100%;height:100%"><option>one<option>two<option>three</select>
            """;
        private const string Message = """
            <!doctype html><title>Onyx check: message</title><h1>Test chat</h1><textarea id=box aria-label="Message" autofocus rows=4 cols=60></textarea>
            <script>
            const say = path => { const text = box.value; box.value = ''; if (text.trim()) navigator.sendBeacon(path, text) };
            box.onkeydown = e => { if (e.key === 'Enter') { e.preventDefault(); say('/sent') } };
            onblur = () => say('/stray');
            onfocus = () => box.focus();
            </script>
            """;

        public async Task<nint?> Open(RealDesk desk, string page)
        {
            var window = await desk.NewWindow(address + page, CancellationToken.None);
            if (window is { } w) Windows.Add(w);
            return window;
        }

        public void Dispose() => server.Close();
    }

    private const uint WM_CLOSE = 0x10;
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
}
