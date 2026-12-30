using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>The typed request box (the typed-box hotkey or the tray). It hands the request back to the app that was in front.</summary>
internal sealed class AskBox : Window
{
    private readonly TextBox box = new() { FontSize = 20, Padding = new Thickness(13, 10, 13, 11), FontFamily = Look.Font, Tag = "What should I do?" };
    internal const double Wide = 660;
    private nint target;

    /// <summary>The words and the app that was in front when the box opened.</summary>
    public event Action<string, nint>? Sent;
    /// <summary>It was closed, and the words of a request that stood in it were not sent.</summary>
    public event Action? Dropped;
    private bool lent;

    public AskBox()
    {
        Topmost = true;
        ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height;
        Title = "Type a request";
        AutomationProperties.SetName(box, "Request");
        void Fill()
        {
            // The box is in the content from before.
            if (box.Parent is Panel old) old.Children.Remove(box);
            StackPanel Key(string key, string does) => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 0), Children = { new Caps(key, 12, Look.Accent), new Caps(does, 12, Look.Soft) { Margin = new Thickness(8, 0, 0, 0) } } };
            Look.Dress(this, new StackPanel
            {
                Margin = new Thickness(22, 15, 22, 22),
                Children = { Hud.Head("Type a request", new StackPanel { Orientation = Orientation.Horizontal, Children = { Key("ENTER", "SENDS IT"), Key("ESC", "CLOSES") } }), box },
            }, Wide);
        }
        Fill();
        Look.Changed += Fill;
        Deactivated += (_, _) => Hide();
        // Alt+F4 closes it as Esc does: it is made once, and a window that is really closed never opens again. Windows allows no Hide in the middle of it.
        Closing += (_, e) => { e.Cancel = true; Dispatcher.BeginInvoke(Hide); };
        // What the owner began to type stays for the next time. The words of a request before are no draft.
        IsVisibleChanged += (_, _) => { if (!IsVisible && lent) { lent = false; box.Clear(); Dropped?.Invoke(); } };
        box.TextChanged += (_, _) => box.FlowDirection = Sheet.Rtl(box.Text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Hide(); e.Handled = true; }
            else if (e.Key == Key.Enter && box.Text.Trim().Length > 0)
            {
                var t = box.Text.Trim();
                box.Clear(); lent = false;
                e.Handled = true;
                Sent?.Invoke(t, target);
            }
        };
    }

    /// <summary>Opens in front, in the middle of the screen of <paramref name="app"/>, with the cursor in the box. That app is the one the request is for.</summary>
    /// <param name="words">What stands in it already.</param>
    public void Open(nint app, string? words = null)
    {
        target = app;
        if (words is not null) (box.Text, box.CaretIndex, lent) = (words, words.Length, true);
        var opens = !IsVisible;
        // Out of sight until it is on the right screen, whose scale decides its size.
        if (opens) { Left = -32000; Top = -32000; }
        Show();
        var me = new WindowInteropHelper(this).Handle;
        var work = Overlay.AreaOf(app).Work;
        // Twice: the first move may change the scale, and with it the size.
        for (var i = 0; opens && i < 2; i++)
        {
            var now = Rect(me);
            SetWindowPos(me, HWND_TOPMOST, (work.Left + work.Right - now.Right + now.Left) / 2, (work.Top + work.Bottom - now.Bottom + now.Top) / 2, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            UpdateLayout();
        }
        Activate();
        if (!IsActive && me != 0) Raise(me);
        box.Focus();
        Keyboard.Focus(box);
    }
}
