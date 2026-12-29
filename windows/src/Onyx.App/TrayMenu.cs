using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Onyx.Core;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>
/// The menu of the tray icon, by how often each line is used: how the microphone is, how it listens, and what there is to do. The arrow keys and Tab move through it, Enter or Space chooses,
/// Escape or a click elsewhere closes it.
/// </summary>
internal sealed class TrayMenu : Window
{
    /// <param name="Trouble">What does not work, or null.</param>
    internal sealed record State(string? TypeCombo, MicState Mic, string? Trouble);
    internal const double Wide = 288;
    private readonly StackPanel rows = new() { Margin = new Thickness(9, 12, 9, 18) };
    private bool gone;

    /// <param name="setOpenMic">Chooses the mode and gives back what the microphone does then.</param>
    public TrayMenu(State now, bool openMic, Func<bool, MicState> setOpenMic, bool muted, Action mute, Action type, Action settings, Action quit, Action? missed = null)
    {
        Title = "Onyx menu";
        Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        KeyboardNavigation.SetDirectionalNavigation(rows, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(rows, KeyboardNavigationMode.Cycle);

        var wrong = now.Trouble is not null;
        var sign = new Mark(24) { Wrong = wrong };
        (sign.VerticalAlignment, sign.Margin) = (VerticalAlignment.Top, new Thickness(0, 0, 13, 0));
        DockPanel.SetDock(sign, Dock.Left);
        TextBlock Words(string text, double size, string shade) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, MaxHeight = 84, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Look.Shade(shade) };
        var state = Words("", wrong ? 13 : 16, wrong ? "Warn" : "Ink");
        if (!wrong) state.FontFamily = Look.Head;
        var hold = Words("", 13, "Soft");
        void Say(MicState mic) => (state.Text, hold.Text) = (now.Trouble ?? mic.Title, mic.Why);
        Say(now.Mic);
        hold.Margin = new Thickness(0, 3, 0, 0);
        // Not beside the news that the key does not work.
        if (wrong) hold.Visibility = Visibility.Collapsed;
        rows.Children.Add(new DockPanel { Margin = new Thickness(14, 4, 14, 3), Children = { sign, new StackPanel { Children = { state, hold } } } });
        Gap();
        rows.Children.Add(new ModePick("tray", openMic, on => Say(setOpenMic(on))) { Margin = new Thickness(14, 5, 12, 5) });
        Row(muted ? "Unmute the microphone" : "Mute the microphone", null, mute);
        Row("Type a request", now.TypeCombo, type);
        if (missed is not null) Row("Mark missed command", "Ctrl+Alt+M", missed);
        Row("Settings", null, settings);
        Gap();
        Row("Quit", null, quit);
        Look.Dress(this, rows, Wide);
        Deactivated += (_, _) => Leave();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Leave(); } };
    }

    private void Gap() => rows.Children.Add(new Ruler { Margin = new Thickness(14, 11, 14, 6) });

    private void Row(string text, string? keys, Action act)
    {
        var line = new DockPanel();
        if (keys is not null)
        {
            var k = new TextBlock { Text = keys, FontSize = 13, Foreground = Look.Soft, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(k, Dock.Right);
            line.Children.Add(k);
        }
        line.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis });
        if (keys is not null) line.Children.Add(new Leader());
        var row = new Button { Content = line, Style = Look.Style("Row") };
        AutomationProperties.SetName(row, keys is null ? text : $"{text}, {keys}");
        // The menu goes first, so what opens next comes to the front of the app the owner was in.
        row.Click += (_, _) => { Leave(); act(); };
        rows.Children.Add(row);
    }

    /// <summary>Opens beside this point, inside the work area of its screen, with the keyboard on the first line.</summary>
    public void OpenAt(POINT p)
    {
        // Out of sight until it has a size, which depends on the scale of the screen.
        Left = -32000; Top = -32000;
        Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        var work = GetMonitorInfoW(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST), ref info) ? info.rcWork : new RECT { Right = 1280, Bottom = 800 };
        // Twice: the first move may change the scale, and with it the size.
        for (var i = 0; i < 2; i++)
        {
            var me = Rect(hwnd);
            var (x, y) = Beside(p, me.Right - me.Left, me.Bottom - me.Top, work);
            SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE);
            UpdateLayout();
        }
        Activate();
        if (!IsActive) Raise(hwnd);
        rows.Children.OfType<ModePick>().First().Children.OfType<RadioButton>().First(r => r.IsChecked == true).Focus();
    }

    /// <summary>Above and to the left of the point, as a tray menu opens, and pushed back into the work area.</summary>
    internal static (int X, int Y) Beside(POINT p, int width, int height, RECT work)
    {
        // The shadow round the plate is gap enough.
        const int gap = 0;
        int Keep(int at, int size, int low, int high) => Math.Max(low + gap, Math.Min(at, high - gap - size));
        return (Keep(p.X - width / 2, width, work.Left, work.Right), Keep(p.Y - height - gap, height, work.Top, work.Bottom));
    }

    public void Leave()
    {
        // Closing takes the focus away, which calls this again.
        if (gone) return;
        gone = true;
        Close();
    }
}
