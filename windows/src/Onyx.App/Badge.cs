using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using static Onyx.App.Native;

namespace Onyx.App;

/// <summary>"● REC 00:42" in the corner of the screen, for as long as a test session is recorded and the dashboard is not there to say it. A click brings the dashboard back.</summary>
internal sealed class Badge : Window
{
    private readonly DispatcherTimer beat = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock says = new() { FontFamily = Look.Mono, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly Lamp lamp = new() { Margin = new Thickness(0, 0, 8, 0) };

    public Badge(Main main)
    {
        (Title, Topmost, ShowInTaskbar, ShowActivated, ResizeMode, SizeToContent, Cursor) = ("Onyx is recording", true, false, false, ResizeMode.NoResize, SizeToContent.WidthAndHeight, Cursors.Hand);
        (WindowStyle, Background, WindowStartupLocation) = (WindowStyle.None, Look.Shade("Back"), WindowStartupLocation.Manual);
        Content = new Border { BorderBrush = Look.Shade("Halt"), BorderThickness = new Thickness(1), Padding = new Thickness(10, 5, 12, 5), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { lamp, says } } };
        void Say()
        {
            if (main.Test is not { } t) return;
            (says.Text, says.Foreground, lamp.Of) = (Says(t), t.Paused is null ? Look.Ink : Look.Warn, Look.Shade(t.Paused is null ? "Halt" : "Warn"));
            AutomationProperties.SetName(this, "Onyx is recording a test session. " + says.Text);
        }
        beat.Tick += (_, _) => Say();
        MouseLeftButtonUp += (_, _) => main.OpenDeck();
        SourceInitialized += (_, _) => { var me = new WindowInteropHelper(this).Handle; SetWindowLongPtr(me, GWL_EXSTYLE, (nint)((long)GetWindowLongPtr(me, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW)); };
        SizeChanged += (_, _) => (Left, Top) = (SystemParameters.WorkArea.Right - ActualWidth - 16, SystemParameters.WorkArea.Bottom - ActualHeight - 16);
        Closed += (_, _) => beat.Stop();
        Say();
        beat.Start();
    }

    /// <summary>"REC 00:42", and why it stands still.</summary>
    public static string Says(Onyx.Core.TestSession t) => $"{(t.Paused is null ? "REC" : "PAUSED")} {TimeSpan.FromMilliseconds(t.Ms).ToString(t.Ms >= 3_600_000 ? @"h\:mm\:ss" : @"mm\:ss", CultureInfo.InvariantCulture)}";
}
