using System.Globalization;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The page Recordings: listen to a test session, pack a part of it into a ZIP, or delete it.</summary>
internal sealed partial class HudPages
{
    private ComboBox sessions = null!;
    private TextBlock aboutSession = null!, sessionSays = null!, allSessions = null!, lastMissed = null!;
    private TextBox fromTime = null!, toTime = null!;
    private Button listen = null!, pack = null!, throwAway = null!;
    private StackPanel sessionActs = null!, sureSession = null!;
    private List<TestRecording> recorded = new();
    private string recordedKey = "?";
    private SoundPlayer? player;
    private string? playing;
    private bool packing;
    /// <summary>Counts the plays, so that one that is still being made knows that it was stopped.</summary>
    private int plays;

    /// <summary>Where the ZIP goes. A field, so that a check can say it.</summary>
    internal static Func<string, string?> AskWhere = name =>
    {
        var ask = new Microsoft.Win32.SaveFileDialog { FileName = name, DefaultExt = ".zip", Filter = "ZIP|*.zip", InitialDirectory = Main.TestsFolder, Title = "Save the test session as a ZIP" };
        return ask.ShowDialog() == true ? ask.FileName : null;
    };

    private TestRecording? Picked => sessions.SelectedIndex is >= 0 and var i && i < recorded.Count ? recorded[i] : null;

    private StackPanel RecordingsPage()
    {
        StopListening();
        recordedKey = "?";
        sessions = List("Test session", 300);
        sessions.HorizontalAlignment = HorizontalAlignment.Left;
        sessions.SelectionChanged += (_, _) => { StopListening(); ShowSession(); };
        (aboutSession, sessionSays, allSessions, lastMissed) = (Note(""), Note(""), Note(""), Note(""));
        AutomationProperties.SetLiveSetting(lastMissed, AutomationLiveSetting.Polite);
        var logs = Press("Open the log folder", main.OpenLogs);
        logs.Margin = new Thickness(8, 0, 0, 0);
        AutomationProperties.SetLiveSetting(sessionSays, AutomationLiveSetting.Polite);
        (fromTime, toTime) = (new TextBox { Width = 90 }, new TextBox { Width = 90 });
        listen = Press("Play", Listen);
        pack = Press("Export ZIP", () => _ = Pack());
        throwAway = Press("Delete", () => Sure(true));
        var gone = Press("Delete for good", Delete);
        var keep = Press("Keep", () => Sure(false));
        foreach (var b in new[] { pack, throwAway, keep }) b.Margin = new Thickness(8, 0, 0, 0);
        sessionActs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0), Children = { listen, pack, throwAway } };
        sureSession = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed, Children = { gone, keep } };
        var part = new StackPanel { Orientation = Orientation.Horizontal, Children = { Above("From", fromTime), Above("To", toTime) } };
        ((FrameworkElement)part.Children[1]).Margin = new Thickness(12, 14, 0, 0);
        var folder = Press("Open recordings folder", main.OpenTests);
        ComboBox Pick(string name, int now, (int Id, string Name)[] all, Action<int> take)
        {
            var list = List(name, 220);
            // One that was written into the file by hand is shown as it is.
            foreach (var (id, says) in all.Any(a => a.Id == now) ? all : all.Append((now, now.ToString(CultureInfo.InvariantCulture)))) list.Items.Add(new ComboBoxItem { Content = says, Tag = id, IsSelected = id == now });
            list.SelectionChanged += (_, _) => { if (list.SelectedItem is ComboBoxItem { Tag: int id }) { take(id); Keep(); } };
            return list;
        }
        var longest = Pick("A recording ends by itself", settings.TestMinutes, [(10, "after 10 minutes"), (30, "after 30 minutes"), (60, "after 1 hour"), (240, "after 4 hours"), (480, "after 8 hours"), (0, "only when the disk is full")], m => settings.TestMinutes = m);
        var kept = Pick("Recordings are kept", settings.TestDays, [(0, "until I delete them"), (7, "for 7 days"), (30, "for 30 days"), (90, "for 90 days")], d => settings.TestDays = d);
        return Page(
            Part("Test sessions", Ruled(new StackPanel { Children = { sessions, aboutSession, part, sessionActs, sureSession, sessionSays } })),
            Part("How long", Ruled(new StackPanel { Children = { Above("A recording ends by itself", longest), Above("Recordings are kept", kept), Note("Older ones are deleted for good the next time Onyx starts. The length counts from the next recording on."), allSessions } })),
            Part("Missed commands", Ruled(new StackPanel { Children = { Note("You said something and nothing came of it? Press Ctrl+Alt+M in any app, or the button here, within half a minute. Onyx says at which step it was lost and keeps the times and numbers of it, no words and no sound, in “missed.jsonl” beside the log."), lastMissed, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Children = { Press("Mark missed command", main.MarkMissed), logs } } } })),
            Part("Where they are", Ruled(new StackPanel { Children = { Note(Main.TestsFolder), Note("Only your Windows account can open this folder, and nothing in it is sent anywhere. To share a session, export the part you want as a ZIP and attach that file yourself. It holds your voice and everything that was said near the microphone, so listen to it first."), new Border { Height = 10 }, folder } })));
    }

    private void RefreshRecordings()
    {
        var names = Directory.Exists(Main.TestsFolder) ? Directory.GetDirectories(Main.TestsFolder) : [];
        // The one that is being recorded has no end yet, and one that was just stopped is still being written.
        var now = main.Unfinished.ToHashSet();
        var key = string.Join('|', names) + "|" + string.Join('|', now);
        if (key != recordedKey)
        {
            recordedKey = key;
            var was = Picked?.Info.Id;
            recorded = TestRecording.All(Main.TestsFolder).Where(r => !now.Contains(r.Info.Id)).ToList();
            sessions.ItemsSource = recorded.Select(r => $"{r.Info.Started.LocalDateTime.ToString("ddd d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)}, {TestFiles.Clock(r.Ms)}").ToList();
            sessions.SelectedIndex = recorded.Count == 0 ? -1 : Math.Max(0, recorded.FindIndex(r => r.Info.Id == was));
            ShowSession();
            allSessions.Text = recorded.Count == 0 ? "" : $"All {recorded.Count} together take {recorded.Sum(r => r.Bytes) / 1048576.0:0.0} MB on this PC.";
        }
        lastMissed.Text = main.LastMissed is var (at, says) ? $"{at:HH:mm}: {says}" : "";
        listen.IsEnabled = Picked is not null && main.Test is null;
        listen.ToolTip = main.Test is null ? null : "Not while a session is recorded.";
    }

    private void ShowSession()
    {
        Sure(false);
        var r = Picked;
        (sessions.IsEnabled, pack.IsEnabled, throwAway.IsEnabled, fromTime.IsEnabled, toTime.IsEnabled) = (r is not null, r is not null && !packing, r is not null && !packing, r is not null, r is not null);
        listen.IsEnabled = r is not null && main.Test is null;
        sessionSays.Text = "";
        if (r is null) { (aboutSession.Text, fromTime.Text, toTime.Text) = ("There is no test session yet. “Record test session” on the dashboard makes one.", "", ""); return; }
        var gaps = r.Gaps();
        aboutSession.Text = $"{r.Bytes / 1048576.0:0.0} MB. Build {r.Info.Build}. " + (r.Interrupted ? "It broke off, and everything up to then is there. " : "") + (gaps.Count == 0 ? "Nothing is missing." : $"{gaps.Count} {(gaps.Count == 1 ? "gap" : "gaps")}, each with its reason in the summary of the ZIP.");
        (fromTime.Text, toTime.Text) = (TestFiles.Clock(0), TestFiles.Clock(r.Ms));
    }

    private void Sure(bool ask) => (sessionActs.Visibility, sureSession.Visibility) = (ask ? Visibility.Collapsed : Visibility.Visible, ask ? Visibility.Visible : Visibility.Collapsed);

    /// <summary>"1:05", "65" or "0:01:05.5" as milliseconds. Null: it is no time.</summary>
    internal static double? Time(string text)
    {
        var all = 0.0;
        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return null;
        foreach (var p in parts) { if (!double.TryParse(p, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)) return null; all = all * 60 + n; }
        return all * 1000;
    }

    private (double From, double To)? Span(TestRecording r)
    {
        if (Time(fromTime.Text) is { } from && Time(toTime.Text) is { } to && from < r.Ms && to > from) return (from, to);
        sessionSays.Text = "Write both times as minutes and seconds, like 1:05, the second one after the first.";
        return null;
    }

    private async void Listen()
    {
        if (playing is not null) { StopListening(); return; }
        if (Picked is not { } r || main.Test is not null || Span(r) is not { } part) return;
        // One that Onyx could not delete because it ended while it played.
        foreach (var old in Directory.GetFiles(Main.TestsFolder, "preview-*.wav")) Gone(old);
        // In the folder that only the owner can open, not among the files of all programs.
        var (file, mine) = (playing = Path.Combine(Main.TestsFolder, $"preview-{Guid.NewGuid():N}.wav"), ++plays);
        (listen.Content, sessionSays.Text) = ("Stop", "Getting it ready...");
        SoundPlayer? made = null;
        try
        {
            // An hour of three tracks takes a moment, and the keys must go on working.
            made = await Task.Run(() => { r.Mix(file, part.From, part.To); var p = new SoundPlayer(file); p.Load(); return p; });
            if (mine != plays || main.Test is not null) { made.Dispose(); Gone(file); if (mine == plays) StopListening(); return; }
            player = made;
            main.Previewing = true;
            player.Play();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Native.Log("play recording", e); Gone(file); if (mine == plays) { StopListening(); sessionSays.Text = "It could not be played: " + e.Message; } return; }
        sessionSays.Text = "Playing. The microphone is closed until it ends.";
        // The player of Windows does not tell its end.
        _ = Task.Delay(TimeSpan.FromMilliseconds(Math.Min(part.To, r.Ms) - part.From + 400)).ContinueWith(_ => Dispatcher.BeginInvoke(() => { if (mine == plays) StopListening(); }), TaskScheduler.Default);
    }

    private void StopListening()
    {
        if (playing is null) return;
        plays++;
        // While it is still being made there is no player, and whoever makes it deletes it.
        if (player is not null) { player.Stop(); player.Dispose(); Gone(playing); }
        (player, playing, main.Previewing) = (null, null, false);
        (listen.Content, sessionSays.Text) = ("Play", "");
    }

    private static void Gone(string file) { try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("preview", e); } }

    private async Task Pack()
    {
        if (packing || Picked is not { } r || Span(r) is not { } part || AskWhere($"Onyx-test-{r.Info.Id}.zip") is not { } zip) return;
        (packing, pack.IsEnabled, throwAway.IsEnabled, sessionSays.Text) = (true, false, false, "Packing...");
        Sure(false);
        string says;
        try { await Task.Run(() => r.Export(zip, part.From, part.To)); says = $"Saved as {zip}. Attach this file yourself where you want to share it."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Native.Log("export", e); says = "It was not saved. " + e.Message; }
        (packing, pack.IsEnabled, throwAway.IsEnabled, sessionSays.Text) = (false, Picked is not null, Picked is not null, says);
    }

    private void Delete()
    {
        if (Picked is not { } r) return;
        StopListening();
        var says = "";
        try { r.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("delete recording", e); says = "Not all of it could be deleted. " + e.Message; }
        recordedKey = "?";
        RefreshRecordings();
        sessionSays.Text = says;
    }
}
