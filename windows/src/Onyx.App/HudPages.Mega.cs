using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Onyx.Core;

namespace Onyx.App;

/// <summary>The second mind: what to say to them, their voice, and what they did last.</summary>
internal sealed partial class HudPages
{
    /// <summary>So many of their tasks show, so that the page fits its room.</summary>
    private const int LastTasks = 5;
    private StackPanel errands = null!;
    private string errandsNow = "";

    private StackPanel MegaPage()
    {
        errandsNow = "";
        megaVoice = Voices("Mega's voice", id => settings.MegaVoice = id);
        errands = new StackPanel();
        var folder = Press("Open their folder", () =>
        {
            try { Directory.CreateDirectory(Settings.Shared); Apps.Shell(Settings.Shared); }
            catch (Exception e) { Native.Log("open Mega's folder", e); }
        });
        folder.ToolTip = Settings.Shared;
        var say = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() } };
        foreach (var (words, what) in new[]
        {
            ("“Mega, find out …”", "They research, compare or write, and leave a file."),
            ("“Hey, Mega”", "They answer in their own voice, and you can talk with them."),
        })
        {
            var (left, right) = (Words(words, true), Note(what));
            (left.Margin, right.Margin) = (new Thickness(0, 3, 24, 3), new Thickness(0, 4, 0, 3));
            Grid.SetColumn(right, 1);
            Grid.SetRow(left, say.RowDefinitions.Count); Grid.SetRow(right, say.RowDefinitions.Count);
            say.RowDefinitions.Add(new() { Height = GridLength.Auto });
            say.Children.Add(left); say.Children.Add(right);
        }
        folder.Margin = new Thickness(0, 14, 0, 0);
        return Page(
            new Side(0.55, Part("What to say", Note("The second, stronger mind, with a voice of their own."), Ruled(say), Line("Mega's voice", null, megaVoice)), TwoPart()),
            Part("Last tasks", errands, folder));
    }

    private TextBlock talks = null!;
    private Button talkGo = null!, talkEnd = null!, talkText = null!;

    /// <summary>The two talk to each other: how it stands, what it used, and how long it may go on.</summary>
    private UIElement TwoPart()
    {
        talkGo = Press("Start", () => { main.Engine.TalkButton(); RefreshTalk(); });
        talkEnd = Press("Stop", () => { main.Engine.EndTalk(); RefreshTalk(); });
        talkText = Press("Read it", () => main.Engine.ShowTalk());
        AutomationProperties.SetName(talkText, "Read what they said");
        foreach (var b in new[] { talkEnd, talkText }) b.Margin = new Thickness(8, 0, 0, 0);
        int[] minutes = { 15, 30, 60, 120 };
        var limit = List("The longest talk", 100);
        foreach (var m in minutes) limit.Items.Add($"{m} min");
        limit.SelectedIndex = Array.IndexOf(minutes, settings.TalkMinutes);
        limit.SelectionChanged += (_, _) => { if (limit.SelectedIndex >= 0) { settings.TalkMinutes = minutes[limit.SelectedIndex]; Keep(); } };
        return Part("Talk together", talks = Note(""), Line("The longest talk", null, limit), new WrapPanel { Margin = new Thickness(0, 14, 0, 0), Children = { talkGo, talkEnd, talkText } });
    }

    private void RefreshTalk()
    {
        var t = main.Engine.Talk;
        talkGo.Content = t is { Runs: true } ? "Pause" : t is { CanGoOn: true } ? "Go on" : "Start";
        talkEnd.Visibility = t is { Runs: true } or { CanGoOn: true } ? Visibility.Visible : Visibility.Collapsed;
        talks.Text = t is { Lines: > 0 } ? $"{(t.Runs ? "They talk now" : "The last talk")}: {t.Used}." : "“You two, talk about …”, until “stop”, Esc or this limit.";
    }

    private void RefreshMega()
    {
        RefreshTalk();
        var all = main.Engine.MegaTasks;
        var last = all.TakeLast(LastTasks).Reverse().ToList();
        var works = main.Engine.MegaWorks;
        var now = $"{DateTime.Today} {works} " + string.Join('\n', last.Select(t => $"{t.At.Ticks} {t.End} {t.Answer?.Length} {string.Join('|', t.Files)}"));
        // Only a change builds it anew: else a button would lose the keyboard.
        if (now == errandsNow) return;
        errandsNow = now;
        errands.Children.Clear();
        foreach (var t in last) errands.Children.Add(Errand(t, works && t == all[^1]));
        if (last.Count == 0) errands.Children.Add(new TextBlock { Text = "Nothing yet.", Foreground = Look.Soft });
    }

    private Border Errand(MegaTask task, bool works)
    {
        static string Short(string words, int most) => Native.Prefix(words.ReplaceLineEndings(" "), most) is var cut && cut.Length < words.Length ? cut + "…" : cut;
        var words = new StackPanel { Children = { Words(Short(task.Asked[0], 120), true), Words(works ? "They work on it now." : task switch
        {
            { Answer: { } said } => Short(Mega.Report(said).Say, 160),
            { End: "stopped" } => "You stopped them.",
            _ => "They did not get to the end.",
        }, false) } };
        var files = new WrapPanel { Margin = new Thickness(-10, 2, 0, -4) };
        foreach (var name in task.Files.TakeLast(3))
        {
            Button open = null!;
            open = Press(name, () => { if (!main.Engine.ShowMegaFile(name)) open.Content = name + " cannot be opened"; });
            (open.Style, open.Padding, open.Foreground) = (Look.Style("Quiet"), new Thickness(10, 3, 10, 3), Look.Accent);
            AutomationProperties.SetName(open, "Open: " + name);
            files.Children.Add(open);
        }
        if (files.Children.Count > 0) words.Children.Add(files);
        var row = Ruled(Dated(task.At, words));
        row.Padding = new Thickness(0, 10, 0, 10);
        return row;
    }
}
