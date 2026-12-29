using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Onyx.Core;

namespace Onyx.App;

/// <summary>"Push to Talk | Open Mic": two choices side by side, and one of them is always chosen. The same in the console, on the page Status and in the tray menu.</summary>
internal sealed class ModePick : UniformGrid
{
    private readonly RadioButton hold, open;
    /// <summary>It is being told what is chosen, so nobody chose anything.</summary>
    private bool told;

    /// <param name="group">Its own name, for more than one of them can be there at once.</param>
    /// <param name="pick">The owner chose. True: Open Mic.</param>
    public ModePick(string group, bool openMic, Action<bool> pick)
    {
        (Rows, Columns) = (1, 2);
        AutomationProperties.SetName(this, "How the microphone listens");
        RadioButton One(bool mic)
        {
            var r = new RadioButton
            {
                Content = Main.Mode(mic), GroupName = "onyx-mode-" + group, IsChecked = mic == openMic, Margin = new Thickness(mic ? 4 : 0, 0, 0, 0), Style = Look.Style("Chip"), FontFamily = Look.Head,
                ToolTip = mic ? "It listens all the time. No name and no key needed." : "It listens only while you hold the talk key or the button.",
            };
            AutomationProperties.SetHelpText(r, (string)r.ToolTip);
            r.Checked += (_, _) => { if (!told) pick(mic); };
            r.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
                var other = mic ? hold! : open!;
                other.IsChecked = true; other.Focus();
                e.Handled = true;
            };
            Children.Add(r);
            return r;
        }
        (hold, open) = (One(false), One(true));
    }

    public bool OpenMic
    {
        get => open.IsChecked == true;
        set { if (value == OpenMic) return; told = true; try { (value ? open : hold).IsChecked = true; } finally { told = false; } }
    }
}

/// <summary>How loud the microphone is right now, as a row of small bars. It moves whenever sound arrives, also while nothing of it is a request.</summary>
internal sealed class LevelBar : FrameworkElement
{
    private const double Step = 6;
    private double level = -1;
    private bool live;
    public LevelBar() { (Height, MinWidth, IsHitTestVisible) = (10, 40, false); AutomationProperties.SetName(this, "Microphone level"); }

    /// <param name="level">0 to 1.</param>
    /// <param name="live">Sound arrives. Else the bars are only outlines.</param>
    public void Show(double level, bool live)
    {
        var bars = Math.Round(Math.Clamp(level, 0, 1) * 40) / 40;
        if (bars == this.level && live == this.live) return;
        (this.level, this.live) = (bars, live);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        var all = (int)(ActualWidth / Step);
        var lit = live ? (int)Math.Round(all * Math.Max(0, level)) : 0;
        for (var i = 0; i < all; i++) d.DrawRectangle(i < lit ? Look.Shade("Live") : Look.Shade("Track"), null, new Rect(i * Step, 0, Step - 2, ActualHeight));
    }
}

internal static class MicLook
{
    /// <summary>The colour of a state. The words beside it always say it too.</summary>
    public static Brush Of(MicState m) => Look.Shade(m.Does switch
    {
        MicDoes.Unavailable => "Halt",
        MicDoes.Muted or MicDoes.Paused or MicDoes.Reconnecting => "Warn",
        MicDoes.Speaking => "Spark",
        MicDoes.Processing => "Accent",
        _ => m.Live ? "Live" : "Soft",
    });
}
