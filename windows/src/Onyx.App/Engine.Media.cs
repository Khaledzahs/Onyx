using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>Video, music and volume without the AI (<see cref="Media"/>). Every order says what must be true afterwards and is read back. In doubt about the player the AI decides.</summary>
internal sealed partial class Engine
{
    /// <summary>The last media order, its program (null: the PC) and the volume that was before. "A little more" means that one for a minute, until another request begins or another step is done.</summary>
    private (Step.Media Step, string? App, double? Was, long At)? tuned;
    private const int TunedMs = 60_000;
    /// <summary>How long a player may take to show that it did what it was told, and to appear after its program was opened.</summary>
    private const int ShownMs = 1000, StartsMs = 5000;
    /// <summary>How long the service of Windows that knows the players may take for one answer.</summary>
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(2);

    /// <summary>What that service answers. When it fails or hangs, <paramref name="none"/>: the media key or the AI does it, as without a player.</summary>
    private static async Task<T> Answer<T>(Task<T> asked, T none, CancellationToken token = default)
    {
        try { return await asked.WaitAsync(AnswerTime, token); }
        catch (Exception e) when (!token.IsCancellationRequested) { Native.Log("players", e); return none; }
    }

    private Task<IReadOnlyList<Player>> Listed(CancellationToken token = default) => Answer(desk.Players(), Array.Empty<Player>(), token);

    private Local? Tuned(string text) => Media.Match(text, tuned is { } t && clock.ElapsedMilliseconds - t.At < TunedMs ? t.Step : null, () => Media.Site(desk.Title(owner)));

    /// <summary>
    /// Orders for a player or the sound, which need no window and so run beside any job. Null when it is something else, when it can be meant for
    /// the open question, or when a film or a friend may have said it.
    /// </summary>
    private List<Step.Media>? Beside(Said said) => Tuned(said.Text) is Local.Steps s && s.Items.All(i => i is Step.Media { Do: not (Play.Full or Play.Window) } m && (Question is null || !m.Loose))
        && Instant(s, said.Near) ? s.Items.Cast<Step.Media>().ToList() : null;

    /// <summary>Does them at once, in the middle of whatever runs. The AI of a job that is alone reads about it with its next turn.</summary>
    private async void Aside(Job? j, List<Step.Media> orders, Said said)
    {
        var quick = new Job(0, said);
        var generation = Generation;
        try
        {
            foreach (var m in orders)
            {
                if (await Tune(quick, m) is not { } done)
                {
                    // Nothing was done to the wrong player. The AI looks into it.
                    if (Generation != generation) return;
                    if (Running && !Ready) Finish("I can't tell which player you mean.", failed: true); else Begin(said);
                    return;
                }
                if (Generation != generation) return;
                Finish(done.Line);
                j?.Trail.Add($"the owner said {Prompt.Quote(said.Text)}, done at once: {done.Did}");
            }
        }
        catch (Exception e) { Native.Log("media", e); Finish("That did not work. Try again.", failed: true); }
    }

    /// <summary>The same for a request of its own. False: the AI goes on, and reads what was done.</summary>
    private async Task<bool> Tunes(Job j, IReadOnlyList<Step> steps)
    {
        var lane = j.Mark.Lane;
        j.Mark.Lane = "instant";
        j.Passing = steps.All(s => s is Step.Media);
        foreach (var step in steps)
        {
            if (step is Step.Open o)
            {
                if (desk.Find(o.Name) is not { Exact: true }) { j.Local = "no_app"; break; }
                if (await Perform(j, step, null)) continue;
                break;
            }
            if (await Tune(j, (Step.Media)step, opened: steps[0] is Step.Open) is not { } done) { if (j.Local != "near") j.Local = "no_player"; break; }
            j.Trail.Add(done.Did);
            Show(j, done.Line);
            if (step == steps[^1]) return true;
        }
        (j.Mark.Lane, j.Passing) = (lane, false);
        return false;
    }

    /// <summary>One order. Returns what the AI may read about it and what the owner sees, or null when it is not certain and nothing was done.</summary>
    private async Task<(string Did, string Line)?> Tune(Job j, Step.Media m, bool opened = false)
    {
        if (m.Do is Play.Full or Play.Window) return await Fill(j, m);
        if (m.Do is Play.Volume or Play.VolumeBy or Play.Mute or Play.Unmute) return await Louder(j, m);
        var all = await Listed(j.Token);
        // Old players know only the key. These two are no switches.
        if (all.Count == 0 && m is { On: "" or "music", Do: Play.Next or Play.Previous })
        {
            desk.Keys(new[] { m.Do == Play.Next ? "nexttrack" : "previoustrack" });
            Given(j, m, null);
            return ("pressed the media key", m.Do == Play.Next ? "Next" : "Previous");
        }
        var p = await Playing(m, all);
        // Its player comes a moment after its window.
        for (var waited = Stopwatch.StartNew(); p is null && opened && waited.ElapsedMilliseconds < StartsMs;)
        {
            await Task.Delay(100, j.Token);
            p = await Playing(m, await Listed(j.Token));
        }
        if (p is null) return null;
        var (name, at) = (Media.Named(p.App), 0.0);
        switch (m.Do)
        {
            case Play.Pause or Play.Play when p.Playing == (m.Do == Play.Play):
                tuned = (m, p.App, null, clock.ElapsedMilliseconds);
                var state = p.Playing ? "playing" : "paused";
                return ($"{name} is {state} already", $"{name} is {state} already");
            case Play.Next when !p.Next: case Play.Previous when !p.Previous: return null;
            case Play.Seek or Play.Skip:
                // A live stream has no end. Netflix breaks off when its place is changed from outside.
                if (!p.Seeks || p.End <= 0 || Windows(p.App).Any(w => Media.Site(w.Title) == "netflix")) return null;
                if (m.Do == Play.Seek && m.Amount >= p.End) return ($"did not seek: it ends at {Clocked(p.End)}", $"It is only {Clocked(p.End)} long");
                at = m.Do == Play.Seek ? m.Amount : Math.Clamp(p.At + m.Amount, 0, Math.Max(0, p.End - 1));
                break;
        }
        j.Token.ThrowIfCancellationRequested();
        var taken = await Answer(desk.Give(p, m.Do == Play.Skip ? Play.Seek : m.Do, at), false, j.Token);
        Given(j, m, p.App);
        var line = m.Do switch { Play.Pause => name + " paused", Play.Play => name + " plays", Play.Next => "Next", Play.Previous => "Previous", _ => $"{name} at {Clocked(at)}" };
        // Without a yes it may have done it all the same.
        if (m.Do is Play.Next or Play.Previous ? taken : await Answer(Task.Run(() => Shown(() => desk.Now(p) is { } now && (m.Do is Play.Pause or Play.Play ? now.Playing == (m.Do == Play.Play) : Math.Abs(now.At - at) < 3), j.Token)), false, j.Token)) return (line, line);
        j.Trail.Add($"failed: told the player {(m.Do is Play.Seek or Play.Skip ? "to go to " + Clocked(at) : "to " + m.Do.ToString().ToLowerInvariant())}, and it does not show that it did");
        return null;
    }

    private void Given(Job j, Step.Media m, string? app, double? was = null)
    {
        j.Acted(); Stamp(j, "acted");
        tuned = (m, app, was, clock.ElapsedMilliseconds);
    }

    private static async Task<bool> Shown(Func<bool> done, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.ElapsedMilliseconds > ShownMs) return false;
            await Task.Delay(20, token);
        }
        return true;
    }

    private static string Clocked(double seconds) => TimeSpan.FromSeconds(Math.Round(seconds)) is var t && t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t.Minutes}:{t:ss}";

    // ---- which one -----------------------------------------------------------------------------------------------

    /// <summary>The windows of a program. Their titles are app text and only compared.</summary>
    private IEnumerable<(string App, string Title)> Windows(string? app = null) =>
        desk.OpenWindows().Select(w => (App: Media.Stem(desk.Of(w.Id)?.Exe ?? ""), w.Title)).Where(w => app is null || w.App == app);

    private async Task<Player?> Playing(Step.Media m, IReadOnlyList<Player> all)
    {
        if (all.Count == 0) return null;
        var front = (Media.Stem(desk.Of(owner)?.Exe ?? ""), desk.Title(owner));
        var windows = Windows().ToList();
        var last = tuned is { } t && clock.ElapsedMilliseconds - t.At < TunedMs ? t.App : null;
        if (Media.Choose(m, all, front, windows, last) is { } found) return found;
        if (m.On is "" or "last" or "video" or "music" || Media.App(m.On) is not null) return null;
        // "On YouTube", and the video is in a tab behind another one: the browser's row of tabs tells.
        var tabs = await Task.Run(() => desk.OpenWindows().Select(w => desk.Of(w.Id)).OfType<Front>().Where(f => all.Any(p => p.App == Media.Stem(f.Exe)) && Browsers.Contains(f.Exe) && desk.Readable(f.Hwnd))
            .SelectMany(f => (desk.Scan(f)?.Targets ?? Array.Empty<Target>()).Where(t => t.Role == "tab").Select(t => (Media.Stem(f.Exe), Media.Tab(t.Label)))).ToList());
        return Media.Choose(m, all, front, tabs, last);
    }

    /// <summary>What a press of the play key left behind: it is a switch, and Windows picks the player. The AI, which has only that key, can put it right.</summary>
    private async Task<string> Switched()
    {
        await Task.Delay(150);
        var all = await Listed();
        return all.Count == 0 ? "" : ": now " + string.Join(", ", all.Select(p => $"{Media.Named(p.App)} {(p.Playing ? "plays" : "is paused")}"));
    }

    // ---- volume --------------------------------------------------------------------------------------------------

    private async Task<(string, string)?> Louder(Job j, Step.Media m)
    {
        var last = tuned;
        string? app = null;
        // Without a target it is the PC's own volume, by the keys that show it on the screen.
        if (m.On == "" && m.Do != Play.Volume)
        {
            // No key turns the sound on, and Windows lets none through to a program that runs as administrator.
            if (m.Do == Play.Unmute || (desk.Front is { } on && desk.Blocked(on))) return await Louder(j, m with { On = "pc" });
            var pc = desk.Loud(null);
            if (m.Do == Play.Mute && pc is { Muted: true }) return ("the PC is muted already", "The PC is muted already");
            var key = m.Do == Play.Mute ? "volumemute" : m.Amount > 0 ? "volumeup" : "volumedown";
            for (int i = Math.Abs(m.Amount) >= Media.Far ? 10 : 1; i > 0; i--) desk.Keys(new[] { key });
            Given(j, m, null, pc?.Level);
            return ("pressed " + key, m.Do == Play.Mute ? "PC muted" : m.Amount > 0 ? "PC volume up" : "PC volume down");
        }
        if (m.On == "last") app = last?.App;
        else if (m.On != "pc" && (app = Media.App(m.On)) is null)
        {
            if (await Playing(m, await Listed(j.Token)) is not { } p) return null;
            app = p.App;
        }
        if (await Task.Run(() => desk.Loud(app)) is not { } before) return null;
        var to = m.Do switch { Play.Volume => m.Amount, Play.VolumeBy => Math.Clamp(before.Level + m.Amount, 0, 100), _ => before.Level };
        // A film can say "volume ninety", but it can only make it quieter.
        if (j.Near != Nearby.Quiet && (to > before.Level || (before.Muted && m.Do != Play.Mute))) { j.Local = "near"; return null; }
        // "Volume of the video": it was not the one that was just changed.
        if (m.Instead && last is { Was: { } was } wrong && wrong.App != app) await Task.Run(() => desk.Loud(wrong.App, was, false));
        await Task.Run(() => desk.Loud(app, m.Do is Play.Mute or Play.Unmute ? null : to, m.Do == Play.Mute));
        Given(j, m, app, before.Level);
        var line = Media.Named(app) + (m.Do switch { Play.Mute => " muted", Play.Unmute => " not muted", _ => $" volume {to:0}%" });
        return (line, line);
    }

    // ---- full screen ---------------------------------------------------------------------------------------------

    /// <summary>Sites whose player fills the screen with F, and does it only when no text box has the keyboard.</summary>
    private static readonly HashSet<string> Filled = new() { "youtube", "netflix", "twitch", "vimeo" };

    private async Task<(string, string)?> Fill(Job j, Step.Media m)
    {
        if (j.Id == 0 || desk.Of(owner) is not { } front || !Browsers.Contains(front.Exe) || Media.Site(desk.Title(front.Hwnd)) is not { } site || !Filled.Contains(site)) return null;
        bool Is() => desk.Frame(front.Hwnd) is var at && desk.Displays().Any(d => d.Whole == at);
        var full = m.Do == Play.Full;
        if (Is() == full) return full ? ("it fills the screen already", "It is full screen already") : ("it does not fill the screen", "It is not full screen");
        if (full && (await Task.Run(() => desk.Focus(front), j.Token))?.Target.IsField == true) return null;
        if (!await Perform(j, new Step.Key(new[] { full ? "f" : "escape" }), null)) return null;
        if (!await Shown(() => Is() == full, j.Token)) return null;
        tuned = (m, Media.Stem(front.Exe), null, clock.ElapsedMilliseconds);
        return full ? ("the video fills the screen", "Full screen") : ("left full screen", "Left full screen");
    }

    // ---- videos of a page ----------------------------------------------------------------------------------------

    /// <summary>"Go to 1:20" after it is a place in that video.</summary>
    private void Watched() => tuned = (new(Play.Play, On: "video"), null, null, clock.ElapsedMilliseconds);

    /// <summary>"Play X on YouTube" and "open the first video". What is not certain goes on with the AI.</summary>
    private async Task Clips(Job j, Clip clip, Task<Shot?>? scan)
    {
        if (clip is Clip.Find find)
        {
            var id = await desk.Results(find.Words).WaitAsync(j.Token) is { } page ? Media.FirstId(page) : null;
            if (id is not null) j.Mark.Lane = "instant";
            var there = await Perform(j, id is null ? new Step.Web("youtube", find.Words) : new Step.Web(Sites.Video, id), null);
            if (id is not null && there) { Show(j, "Playing the first result"); Watched(); return; }
            j.Mark.Lane = ""; j.Local = "no_video";
            await Plan(j, await Settled(j));
            return;
        }
        var shot = await Look(j, scan);
        if (shot.Complete && Media.Find((Clip.Open)clip, shot.Targets) is { } i)
        {
            j.Mark.Lane = "instant";
            if (await Perform(j, new Step.Click(i + 1), shot)) Watched();
            return;
        }
        j.Local = shot.Complete ? "no_label" : "incomplete";
        await Plan(j, shot);
    }
}
