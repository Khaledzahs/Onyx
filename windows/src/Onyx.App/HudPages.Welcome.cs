using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Onyx.App;

/// <summary>The first start: only what has to work first, on one page.</summary>
internal sealed partial class HudPages
{
    private ScrollViewer Welcome()
    {
        var over = new Caps("WELCOME TO", 12, Look.Soft) { HorizontalAlignment = HorizontalAlignment.Center };
        var head = new Caps("ONYX", 38) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level1);
        var about = Note("Hold a key, say what you want done on this PC, let go. Check these once, then you are set.");
        (about.TextAlignment, about.Margin) = (TextAlignment.Center, new Thickness(34, 12, 34, 20));
        var ball = Ball(84);
        ball.Show(Face.Hears);
        orb.Move(0, null);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { ball, over, head, about } };
        ball.Margin = new Thickness(0, 0, 0, 20);

        var done = Press("Done", () => { settings.Welcomed = true; main.Save(); main.Welcomed(); });
        (done.Style, done.HorizontalAlignment, done.Padding) = (Look.Prominent, HorizontalAlignment.Right, new Thickness(34, 8, 34, 8));
        var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        DockPanel.SetDock(done, Dock.Right);
        foot.Children.Add(done); foot.Children.Add(saved);
        var lines = Part("Check these once", AiState(), speech, MicLine(), TalkLine(), TypedLine(),
            SeesLine("The AI may ask for one picture of the window or the screen. It is never saved, and password managers are blacked out."), hooks, foot);
        return Scroll(new Gutter { Child = new Side(0.38, left, lines) { Margin = Around, VerticalAlignment = VerticalAlignment.Center } });
    }
}
