using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>The parts that every place of the console is made of.</summary>
internal static class Hud
{
    /// <summary>A part of the desk: its name, something small beside it, and what it holds.</summary>
    public static Grid Panel(string title, UIElement? beside, UIElement holds)
    {
        var inside = new DockPanel { Margin = new Thickness(14, 9, 14, 11) };
        var head = Head(title, beside);
        DockPanel.SetDock(head, Dock.Top);
        inside.Children.Add(head); inside.Children.Add(holds);
        return new Grid
        {
            Margin = new Thickness(0, 0, 0, 10),
            Children = { new Cut { Background = Look.Shade("Film"), BorderBrush = Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12, 0, 12, 0), Bracket = 34 }, inside },
        };
    }

    /// <summary>The name of a part in capitals behind a small ember, something small on its right, and a ruler under both.</summary>
    public static StackPanel Head(string title, UIElement? beside = null)
    {
        var name = new Caps(title.ToUpperInvariant(), 12, Look.Accent);
        // A screen reader would spell capitals.
        AutomationProperties.SetName(name, title);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level2);
        var mark = new Border { Background = Look.Shade("Spark"), Width = 3, Height = 11, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        var line = new DockPanel { MinHeight = 16 };
        if (beside is not null) { DockPanel.SetDock(beside, Dock.Right); line.Children.Add(beside); }
        line.Children.Add(mark); line.Children.Add(name);
        return new StackPanel { Children = { line, new Ruler { Margin = new Thickness(0, 4, 0, 4) } } };
    }
}

/// <summary>A hairline, brighter at its beginning, with the fine marks of a ruler hanging from its end.</summary>
internal sealed class Ruler : FrameworkElement
{
    private const int Marks = 14;
    private const double Step = 5;
    public Ruler() { Height = 7; IsHitTestVisible = false; }

    protected override void OnRender(DrawingContext d)
    {
        void Bar(Brush of, Rect at) { Look.Snap(d, new[] { at.Left, at.Right }, new[] { at.Top, at.Bottom }); d.DrawRectangle(of, null, at); d.Pop(); }
        Bar(Look.Shade("Rim"), new Rect(0, 0, ActualWidth, 1));
        Bar(Look.Accent, new Rect(0, 0, Math.Min(46, ActualWidth), 1));
        for (var i = 0; i < Marks && ActualWidth > 2 * Marks * Step; i++) Bar(Look.Shade("Rim"), new Rect(ActualWidth - 1 - i * Step, 1, 1, i % 5 == 0 ? 6 : 3));
    }
}

/// <summary>The dots that lead from a name to its value.</summary>
internal sealed class Leader : FrameworkElement
{
    public Leader() { (Height, MinWidth, Margin, VerticalAlignment, IsHitTestVisible) = (2, 12, new Thickness(9, 5, 9, 0), VerticalAlignment.Center, false); }

    protected override void OnRender(DrawingContext d)
    {
        for (var x = 1.0; x < ActualWidth; x += 4) d.DrawEllipse(Look.Shade("Rim"), null, new Point(x, 1), 0.7, 0.7);
    }
}
