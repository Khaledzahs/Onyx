using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What changes in the dashboard. Only what is new is touched: a refresh comes with every step of a request.</summary>
internal sealed partial class Deck
{
    /// <summary>Requests under Communications.</summary>
    private const int MostLines = 12;
    /// <summary>Rows under Screen agent.</summary>
    private int mostRows = 4;
    private string comingNow = "", runsNow = "", shownState = "";
    private readonly List<string> saidKeys = new();

    public void Refresh()
    {
        if (main.Engine is not { } e) return;
        stale = true;
        if (Busy || wasBusy) busyAt = Environment.TickCount64;
        wasBusy = Busy;
        var speaks = main.Speaking.Now;
        var face = e.Failed && e.Says ? Face.Wrong : e.Question is not null ? Face.Asks : e.Listening ? Face.Hears : speaks ? Face.Did : e.Running ? Face.Works : main.Settings.OpenMic ? Face.Hears : Face.Did;
        holo.Show(face, e.MegaSays);
        reactor.Show(face, e.MegaSays);
        var core = main.Settings.Hud == "reactor";
        (holo.Visibility, reactor.Visibility) = core ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Hidden);
        // The owner wants something, so the opening does not stand in the way.
        if (Busy) boot?.End();
        var says = !e.ClaudeReady ? "NOT READY" : speaks ? "SPEAKING" : e.Question is not null ? "YOUR ANSWER" : e.Listening ? "LISTENING" : e.Running ? "WORKING" : main.Microphone.Title.ToUpperInvariant();
        // Green only while sound really arrives.
        if (says + main.Microphone.Live is var key && key != shownState)
        {
            shownState = key;
            var of = says switch { "NOT READY" => Look.Warn, "SPEAKING" or "YOUR ANSWER" => Look.Shade("Spark"), "WORKING" => Look.Accent, _ => MicLook.Of(main.Microphone) };
            (state.Text, pillSays.Text) = (says, says);
            (state.Foreground, pillSays.Foreground, pillLamp.Of, pill.BorderBrush) = (of, of, of, of);
            pill.Background = Look.Plain ? Look.Shade("Fill") : Strokes.Tint(of, 0.12);
            foreach (var w in wings) w.Background = Strokes.Tint(of, 0.55);
        }
        words.Text = !e.ClaudeReady ? e.Claude : speaks && main.Speaking.Last.Length > 0 ? main.Speaking.Last : e.Question ?? (e.Visible && e.Status.Length > 0 ? e.Status : main.Microphone.Why);
        words.FlowDirection = Sheet.Rtl(words.Text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        RefreshMic();
        RefreshTest();
        RefreshDrop(e);
        RefreshSaid(e);
        RefreshRuns(e);
        RefreshComing(e);
        RefreshSight();
        RefreshFoot(e);
        // One still picture where none move, but not for a window that nobody sees: every step of a request comes by here.
        if (!beat.On && !covered && WindowState != WindowState.Minimized) holo.Move(0, speaks ? 0 : null, 0);
    }
    private bool wasBusy;

    private static StackPanel Said(string who, DateTime at, string text, Brush of)
    {
        var line = Text(text, 13, of);
        // Its left is the right side then.
        if (Sheet.Rtl(text)) line.FlowDirection = FlowDirection.RightToLeft;
        return new StackPanel { Margin = new Thickness(0, 0, 6, 8), Children = { Small($"{who,-4}  {at.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}", 11, of == Look.Ink ? Look.Soft : Strokes.Tint(of, 0.75)), line } };
    }

    /// <summary>The requests and their answers, and between them what Onyx did or was told to be. Each is a part of its own, in the order of the time.</summary>
    private void RefreshSaid(Engine e)
    {
        var history = e.History;
        var shown = history.TakeLast(MostLines).ToList();
        var parts = new List<(DateTime At, string Key, Func<FrameworkElement> Make)>();
        foreach (var (at, done) in shown)
        {
            var key = $"{done.Id} {done.Said} {done.Answer} {done.End}";
            parts.Add((at, "you " + key, () => Said("YOU", at, done.Said, Look.Ink)));
            parts.Add((at, "onyx " + key, () => Said("ONYX", at, HudPages.Ending(done), Look.Accent)));
        }
        foreach (var (at, text) in main.News)
        {
            // What was before the first request that is left goes with those.
            if (history.Count > shown.Count && at < shown[0].At) continue;
            var before = parts.FindIndex(p => p.At > at);
            parts.Insert(before < 0 ? parts.Count : before, (at, $"sys {at.Ticks} {text}", () => { var s = Said("SYS", at, text, Look.Soft); s.Tag = "SYS"; return s; }));
        }
        if (shown.Count == 0) parts.Add((default, "none", () => Text("What you say and what Onyx answers stands here.", 12.5, Look.Soft)));
        if (parts.Select(p => p.Key).SequenceEqual(saidKeys)) return;
        // Who reads further up stays there.
        var atEnd = said.VerticalOffset >= said.ScrollableHeight - 4;
        // The oldest go, and from the first that is another one on all is new.
        while (saidKeys.Count > 0 && saidKeys[0] != parts[0].Key) { saidKeys.RemoveAt(0); transcript.Children.RemoveAt(0); }
        var same = 0;
        while (same < saidKeys.Count && same < parts.Count && saidKeys[same] == parts[same].Key) same++;
        transcript.Children.RemoveRange(same, transcript.Children.Count - same);
        saidKeys.RemoveRange(same, saidKeys.Count - same);
        foreach (var (_, key, make) in parts.Skip(same)) { transcript.Children.Add(make()); saidKeys.Add(key); }
        asked.Text = history.Count == 0 ? "" : $"{history.Count} ASKED";
        if (atEnd) said.ScrollToEnd();
    }

    private static TextBlock OneLine(string words, double size, Brush? of = null)
    {
        var t = Text(words.ReplaceLineEndings(" "), size, of);
        (t.TextWrapping, t.TextTrimming, t.ToolTip, t.VerticalAlignment) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, words, VerticalAlignment.Center);
        return t;
    }

    private void RefreshRuns(Engine e)
    {
        // With one job there is no list of them, and the status says what it does.
        var rows = e.Lines.Count > 0 ? e.Lines.Select(l => (l.Label, l.Says, l.Doing)).ToList() : e.Running ? new() { (e.Status.Length > 0 ? e.Status : "One request", "working", Doing.Working) } : new List<(string Label, string Says, Doing Doing)>();
        // The last row says how many have no room.
        var fits = rows.Count > mostRows ? mostRows - 1 : rows.Count;
        // Under them the steps of the newest, or how it ended.
        var free = mostRows - Math.Max(1, Math.Min(rows.Count, mostRows));
        var feed = e.Feed;
        var steps = feed.Count == 0 || rows.Count == 0 && mostRows <= 4 ? [] : feed.Where(m => m.Job == feed[^1].Job).ToList();
        // The goal stays above, whatever else has no room.
        if (steps.Count > free) steps = free < 2 ? steps.TakeLast(free).ToList() : [steps[0], .. steps.TakeLast(free - 1)];
        // And the last ones that ended, and how long each took.
        var ended = e.History.Where(h => e.Took(h.Done.Id) is not null).TakeLast(Math.Max(0, free - steps.Count)).Reverse().ToList();
        var key = $"{mostRows}\n" + string.Join('\n', rows) + "\n\n" + string.Join('\n', steps) + "\n\n" + string.Join('\n', ended.Select(h => h.Done.Id));
        if (key == runsNow) return;
        runsNow = key;
        now.Children.Clear();
        void Add(FrameworkElement sign, TextBlock what, string does, Brush of)
        {
            var says = Small(does, 11, of);
            (says.Margin, says.MaxWidth, says.TextTrimming) = (new Thickness(10, 0, 0, 0), 150, TextTrimming.CharacterEllipsis);
            now.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 3), Children = { Docked(sign, Dock.Left), Docked(says, Dock.Right), what } });
        }
        static Lamp Lit(Brush of) => new() { Of = of, Margin = new Thickness(-4, 0, 6, 0) };
        foreach (var (name, does, doing) in rows.Take(fits)) Add(Lit(doing switch { Doing.NeedsYou => Look.Shade("Spark"), Doing.Done => Look.Shade("Live"), Doing.Waiting or Doing.Pause => Look.Soft, _ => Look.Accent }), OneLine(name, 13), does, Look.Ink);
        if (rows.Count > fits) now.Children.Add(Text($"And {rows.Count - fits} more.", 12.5, Look.Soft));
        if (rows.Count == 0) now.Children.Add(new Border { Margin = new Thickness(0, 0, 0, 5), Child = Text("Nothing is running.", 13, Look.Soft) });
        foreach (var m in steps)
        {
            var (glyph, of) = m.Kind switch { Deed.Goal => (Aim, Look.Shade("Spark")), Deed.Looks => (Eyes, Look.Accent), Deed.Waits => (Rest, Look.Warn), Deed.Done => (Check, Look.Shade("Live")), Deed.Failed => (Glyph.Shut, Look.Warn), _ => (Next, Look.Soft) };
            var sign = Glyph.Of(glyph, 11, of);
            sign.Margin = new Thickness(0, 0, 7, 0);
            Add(sign, OneLine((m.Number > 0 ? $"[{m.Number}] " : "") + m.Text, 12.5, m.Kind is Deed.Goal ? Look.Ink : m.Kind == Deed.Step ? Look.Soft : of), m.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture), Look.Soft);
        }
        foreach (var (at, done) in ended) Add(Lit(Look.Soft), OneLine(done.Said, 12.5, Look.Soft), $"{at.ToString("HH:mm", CultureInfo.InvariantCulture)}, took {e.Took(done.Id)!.Value.ToString("0.0", CultureInfo.InvariantCulture)} s", Look.Soft);
        running.Text = rows.Count == 0 ? "IDLE" : $"{rows.Count} RUNNING";
        running.Foreground = rows.Count == 0 ? Look.Soft : Look.Accent;
        halt.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Spent(e);
    }
    private const string Aim = "M9,2.5 A6.5,6.5 0 1 1 8.99,2.5 Z M9,6.5 A2.5,2.5 0 1 1 8.99,6.5 Z", Eyes = "M1.5,9 Q9,1.5 16.5,9 Q9,16.5 1.5,9 Z M9,6.8 A2.2,2.2 0 1 1 8.99,6.8 Z", Rest = "M6,3.5 L6,14.5 M12,3.5 L12,14.5", Check = "M3,9.5 L7.5,14 L15.5,4.5", Next = "M6,3.5 L12,9 L6,14.5";

    /// <summary>How long the newest one takes already.</summary>
    private void Spent(Engine e)
    {
        var began = e.Running && e.Feed is { Count: > 0 } f ? f.FirstOrDefault(m => m.Job == f[^1].Job)?.At : null;
        spent.Text = began is { } at ? $"{(DateTime.Now - at):m\\:ss}" : "";
    }

    private void RefreshComing(Engine e)
    {
        var reminders = e.Reminders;
        var all = reminders.Take(4).ToList();
        static string When(DateTime at, bool daily) => daily ? $"every day {at:HH:mm}" : at.Date == DateTime.Today ? $"today {at:HH:mm}" : at.Date == DateTime.Today.AddDays(1) ? $"tomorrow {at:HH:mm}" : at.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        var key = "·" + string.Join('\n', all.Select(r => r.Text + When(r.Due, r.Daily)));
        if (key == comingNow) return;
        comingNow = key;
        coming.Children.Clear();
        foreach (var (text, due, daily) in all) coming.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 0, 5), Children = { Small(When(due, daily), 10.5, Look.Accent), OneLine(text, 12.5) } });
        if (all.Count == 0) coming.Children.Add(Text("Nothing planned. Say “remind me tomorrow at nine to call the garage”.", 12, Look.Soft));
        planned.Text = reminders.Count() is > 0 and var n ? $"{n} PLANNED" : "";
    }

    private void RefreshSight()
    {
        if (main.Sight is not { } s) return;
        // No picture of the camera gets into a screenshot, and so none to the AI.
        Look.Protect(this, main.Settings.Sight || s.On);
        void Say(Button b, string shown, string name) { if (b.Content as string != shown) b.Content = shown; AutomationProperties.SetName(b, name); }
        var alone = !s.On && s.Key is null;
        learn.Visibility = alone ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(camera, alone ? 2 : 1);
        var turn = main.Settings.Sight ? "Turn off" : "Turn on";
        Say(camera, alone ? turn + " the camera" : turn, turn + " the camera");
        var teach = s.Learning is not null ? "Cancel" : s.Key is not null ? "Forget my face" : "Learn my face";
        Say(learn, teach, teach);
        sightNote.Text = s.Trouble ?? (s.Learning is { } share ? $"Look at the camera and turn your head a little. {share:P0}" : !s.On ? "The camera is off." : s.Key is null ? "Camera on. Learn your face first: hand signs count only beside it." : "Camera on. No picture is kept or sent. A photo of you counts as you, so signs never confirm a deletion.");
        sightNote.Foreground = s.Trouble is not null ? Look.Warn : Look.Soft;
        finder.Empty = !s.On;
        if (!s.On) { picture.Source = null; bitmap = null; marks.Show(null); signNow.Text = ""; }
    }

    private void RefreshFoot(Engine e)
    {
        void Say(string lamp, Brush of, string says) { lamps[lamp].Lamp.Of = of; lamps[lamp].Says.Text = says; }
        Say("ai", e.ClaudeReady ? Look.Shade("Live") : Look.Warn, e.ClaudeReady ? "AI READY" : "AI NOT READY");
        var hears = SpeechSetup.Status;
        Say("speech", hears.Active is not null ? Look.Shade("Live") : hears.Installing is not null ? Look.Soft : Look.Warn, hears.Active is not null ? "SPEECH READY" : hears.Installing is not null ? "SETTING UP SPEECH" : "SPEECH NOT WORKING");
        var sight = main.Sight;
        Say("camera", sight?.Trouble is not null ? Look.Warn : sight is { On: true } ? Look.Shade("Live") : Look.Soft, sight is { On: true } ? "CAMERA ON" : "CAMERA OFF");
        Say("stop", main.HooksProblem is null ? Look.Shade("Halt") : Look.Warn, main.HooksProblem is null ? "STOP READY" : "STOP KEY NOT WORKING");
        mark.Wrong = new[] { "ai", "speech", "stop" }.Any(l => lamps[l].Lamp.Of == Look.Warn);
    }

    /// <summary>From the thread of the camera.</summary>
    private void Saw(Seeing seen)
    {
        // The one before is not drawn yet, or nobody looks.
        if (showing || !beatsOrShows) return;
        showing = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            showing = false;
            if (main.Sight is not { On: true }) return;
            var f = seen.Large ?? seen.Frame;
            if (bitmap is null || bitmap.PixelWidth != f.Wide || bitmap.PixelHeight != f.High) picture.Source = bitmap = new WriteableBitmap(f.Wide, f.High, 96, 96, PixelFormats.Bgr32, null);
            bitmap.WritePixels(new Int32Rect(0, 0, f.Wide, f.High), f.Bgra, f.Wide * 4, 0);
            marks.Show(seen);
            foreach (var (sign, (name, _)) in signNames) name.Foreground = sign == seen.Sign ? Look.Shade("Spark") : Look.Soft;
            signNow.Text = signNames.TryGetValue(seen.Sign, out var known) ? known.Name.ToUpperInvariant() : "";
        });
    }
    private volatile bool beatsOrShows;

    private bool odd;
    /// <summary>The next picture, at this time of the display.</summary>
    private void Move(double at)
    {
        var loud = main.Speaking.Now ? main.Loud : (double?)null;
        // Nothing of it is seen yet.
        if (boot is { Covers: true }) return;
        if (reactor.IsVisible) reactor.Move(at, loud, main.Heard); else holo.Move(at, loud, main.Heard);
        // They are slow, so half as many pictures are enough.
        if (odd = !odd) motes.Move(at);
    }

    /// <summary>The settings may have changed, so what has to be looked up on the disk is asked for anew, once a second at most.</summary>
    private bool stale = true;

    private static (string Ai, string Voice, string Speech) Used(Settings s)
    {
        var ai = s.Model.Kind switch { ModelKind.Claude => s.Model.Paid ? "Claude, API key" : "Claude", ModelKind.ChatGpt => "ChatGPT", _ => s.Model.Model.Length > 0 ? s.Model.Model : "None chosen" };
        // The one that speaks when the chosen one is not there, as in the settings.
        var voices = HumanVoice.Voices.Where(v => HumanVoice.Offered(v.Id)).ToList();
        var voice = !s.Speak ? "Off" : voices.FirstOrDefault(v => v.Id == s.Voice).Name ?? voices.LastOrDefault().Name ?? "Windows";
        var speech = SpeechSetup.Status;
        return (ai, voice, speech.Installing is not null ? "Installing" : speech.Active?.ToString() ?? "Not set up");
    }

    private async void Tick()
    {
        var time = DateTime.Now;
        clock.Text = time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        date.Text = time.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
        if (main.Engine is { } e) { RefreshComing(e); Spent(e); }
        if (main.Test is { } test)
        {
            RefreshTest();
            if (beat.Count() is { } f) test.Event("frames", new { fps = Math.Round(f.Fps, 1), dropped = f.Dropped });
        }
        if (measuring) return;
        measuring = true;
        try
        {
            var (settings, ask) = (main.Settings, stale);
            stale = false;
            var (load, used) = await Task.Run(() => (Measure(), ask ? Used(settings) : default((string Ai, string Voice, string Speech)?)));
            holo.Show(load);
            gauges[0].Show(load.Processor, $"{load.Processor:P0}");
            gauges[1].Show(load.Memory, $"{load.Memory:P0}");
            gauges[2].Show(load.Graphics ?? 0, load.Graphics is { } g ? $"{g:P0}" : "none");
            heat.Visibility = load.Degrees is null ? Visibility.Hidden : Visibility.Visible;
            if (load.Degrees is { } hot) gauges[3].Show(hot / 100, $"{hot:0}°C");
            graph.Add(load.KbPerSecond);
            facts["Network"].Text = Load.Rate(load.KbPerSecond);
            var on = TimeSpan.FromMilliseconds(Environment.TickCount64);
            facts["PC on for"].Text = on.Days > 0 ? $"{on.Days} d {on:hh\\:mm}" : $"{on:hh\\:mm}";
            facts["Processes"].Text = load.Processes.ToString(CultureInfo.InvariantCulture);
            if (used is { } u) (facts["AI"].Text, facts["AI"].ToolTip, facts["Voice"].Text, facts["Speech"].Text) = (u.Ai, u.Ai, u.Voice, u.Speech);
        }
        catch (Exception x) { Native.Log("machine", x); }
        finally { measuring = false; }
    }
}
