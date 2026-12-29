using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What was asked, the newest first.</summary>
internal sealed partial class HudPages
{
    private const string Kept = "Kept on this PC, encrypted for your Windows account. What fits a later request goes to the AI with it. What you delete leaves the disk at once; Undo can bring it back until you leave these pages.";
    /// <summary>So many lines are made at once: more than the page shows, and no more than it has time for between two frames.</summary>
    private const int Batch = 12;
    private StackPanel history = null!, sure = null!;
    private TextBlock empty = null!, kept = null!;
    private Button clearHistory = null!, keep = null!;
    /// <summary>The day that the dates were written for, and whether more lines are on their way.</summary>
    private DateTime day;
    private bool filling;
    private readonly Dictionary<int, FrameworkElement> remembered = new();

    private StackPanel MemoryPage()
    {
        remembered.Clear();
        clearHistory = Press("Clear", () => Ask(true));
        var delete = Press("Delete all", () => { Ask(false); main.Engine.ClearHistory(); });
        AutomationProperties.SetName(delete, "Delete all requests");
        // On the right, where Clear was: the second click of a double click deletes nothing.
        keep = Press("Keep", () => Ask(false));
        keep.Margin = new Thickness(8, 0, 0, 0);
        sure = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Children = { delete, keep } };
        clearHistory.HorizontalAlignment = sure.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetLiveSetting(kept = Note(Kept), AutomationLiveSetting.Assertive);
        var clear = new Grid { Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { clearHistory, sure } };
        DockPanel.SetDock(clear, Dock.Right);
        var page = Page(Part("What you asked", Ruled(new DockPanel { Children = { clear, kept } }),
            empty = new TextBlock { Text = "Nothing yet.", Foreground = Look.Soft, Margin = new Thickness(0, 18, 0, 0) }, history = new StackPanel()));
        // Whoever comes back later is not one click away from losing them.
        page.IsVisibleChanged += (_, _) => Ask(false);
        return page;
    }

    /// <summary>Clear asks here first, once.</summary>
    private void Ask(bool now)
    {
        if (now == (sure.Visibility == Visibility.Visible)) return;
        var keyboard = clearHistory.IsKeyboardFocused || sure.IsKeyboardFocusWithin;
        (sure.Visibility, clearHistory.Visibility) = now ? (Visibility.Visible, Visibility.Hidden) : (Visibility.Collapsed, Visibility.Visible);
        kept.Text = now ? "Delete all of them? Undo can bring them back until you leave these pages." : Kept;
        kept.Foreground = now ? Look.Ink : Look.Soft;
        if (keyboard) (now ? keep : clearHistory).Focus();
    }

    private void RefreshHistory()
    {
        var all = main.Engine.History;
        if (day != DateTime.Today) { day = DateTime.Today; remembered.Clear(); history.Children.Clear(); }
        var ids = all.Select(h => h.Done.Id).ToHashSet();
        foreach (var (id, line) in remembered.Where(r => !ids.Contains(r.Key)).ToList())
        {
            remembered.Remove(id);
            Look.Fold(line, false, () => history.Children.Remove(line));
        }
        int place = 0, made = 0;
        foreach (var (at, done) in all.Reverse())
        {
            if (remembered.TryGetValue(done.Id, out var line)) { place = history.Children.IndexOf(line) + 1; continue; }
            if (made++ == Batch) { More(); break; }
            history.Children.Insert(place++, remembered[done.Id] = Entry(at, done));
        }
        if (all.Count == 0) { Ask(false); clearHistory.Visibility = Visibility.Hidden; }
        else if (sure.Visibility != Visibility.Visible) clearHistory.Visibility = Visibility.Visible;
        empty.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void More()
    {
        if (filling) return;
        filling = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { filling = false; RefreshHistory(); });
    }

    private Border Entry(DateTime at, Done done)
    {
        var end = string.Join(" · ", new[] { done.App, done.Unsure ? "Open Mic" : "", Ending(done), Time(main.Engine.Took(done.Id)) }.Where(s => s.Length > 0));
        var line = Dated(at, new StackPanel { Children = { Words(done.Said, true), Words(end, false) } });
        line.Margin = new Thickness(0, 15, 0, 15);
        line.ColumnDefinitions.Add(new() { Width = new GridLength(178) });

        Button Act(string name, string about, Action act)
        {
            var b = Press(name, act);
            AutomationProperties.SetName(b, about + done.Said);
            (b.Padding, b.Margin, b.VerticalAlignment) = (new Thickness(14, 5, 14, 5), new Thickness(8, 0, 0, 0), VerticalAlignment.Center);
            return b;
        }
        Button copy = null!;
        copy = Act("Copy", "Copy: ", () => copy.Content = Copy(done.Said + Environment.NewLine + Ending(done)) ? "Copied" : "Try again");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Children = { copy, Act("Delete", "Delete: ", () => main.Engine.Forget(done.Id)) } };
        var row = Ruled(new Swipe(line, actions, 14));
        row.Padding = new Thickness(0);
        return row;
    }

    /// <summary>When it was, and beside it what it was.</summary>
    private static Grid Dated(DateTime at, StackPanel words)
    {
        TextBlock When(string format) => new() { Text = at.ToString(format), Foreground = Look.Soft, FontFamily = Look.Head, FontSize = 14 };
        var when = new StackPanel { Margin = new Thickness(0, 1, 0, 0), Children = { When("t") } };
        if (at.Date != DateTime.Today) when.Children.Insert(0, When(at.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy"));
        Grid.SetColumn(words, 1);
        return new Grid { ColumnDefinitions = { new() { Width = new GridLength(92) }, new() }, Children = { when, words } };
    }

    private static string Time(double? seconds) => seconds is not { } s ? "" : FormattableString.Invariant(s < 99.95 ? $"{s:0.0} s" : (FormattableString)$"{s / 60:0.0} min");

    private static bool Copy(string text)
    {
        try { Clipboard.SetDataObject(text, true); return true; }
        // Another program can hold the clipboard for a moment.
        catch (Exception e) { Native.Log("copy", e); return false; }
    }

    private static TextBlock Words(string text, bool said) => Begins(new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = said ? 14.5 : 13, Foreground = said ? Look.Ink : Look.Soft, Margin = new Thickness(0, said ? 0 : 3, 0, 0),
    });

    /// <summary>Arabic is read from the right, and still begins at the left edge that every line of its list has: Right is the other way round in it.</summary>
    private static TextBlock Begins(TextBlock t)
    {
        if (Sheet.Rtl(t.Text)) (t.FlowDirection, t.TextAlignment) = (FlowDirection.RightToLeft, TextAlignment.Right);
        return t;
    }

    /// <summary>What the owner was told, else how it ended, in words for them. <see cref="Done.End"/> is written for the AI.</summary>
    internal static string Ending(Done d) => d.Answer ?? d.Failure ?? d.End switch
    {
        "the owner stopped it" => "You stopped it",
        "the owner changed it" => "You changed it",
        _ => Capital(d.End),
    };
}
