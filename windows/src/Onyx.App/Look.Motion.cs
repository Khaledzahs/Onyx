using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Onyx.App;

/// <summary>
/// Everything that moves in the windows. Each of these holds its final state from the start and only plays the way there, so nothing waits for
/// a movement, and without movement (<see cref="Look.Motion"/>) it simply stands there.
/// </summary>
internal static partial class Look
{
    /// <summary>Glides a number to its new value, which it has from now on.</summary>
    public static void Go(DependencyObject at, DependencyProperty what, double to, double seconds, double? from = null, Action? then = null)
    {
        var start = from ?? (double)at.GetValue(what);
        var it = (IAnimatable)at;
        it.BeginAnimation(what, null);
        at.SetValue(what, to);
        if (!Motion() || double.IsNaN(start) || start == to) { then?.Invoke(); return; }
        var way = new DoubleAnimation(start, to, TimeSpan.FromSeconds(seconds)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
        if (then is not null) way.Completed += (_, _) => then();
        it.BeginAnimation(what, way);
    }

    /// <summary>Something new comes in: a short way, and out of the dark.</summary>
    public static void Come(FrameworkElement e, double from = 18, double seconds = 0.26)
    {
        if (e.RenderTransform is not TranslateTransform { IsFrozen: false } way) e.RenderTransform = way = new TranslateTransform();
        Go(way, TranslateTransform.XProperty, 0, seconds, from);
        Go(e, UIElement.OpacityProperty, 1, seconds, 0);
    }

    /// <summary>Folds something away, and the others close the gap.</summary>
    /// <param name="across">It gives up its width, not its height.</param>
    /// <param name="gone">Takes it out.</param>
    public static void Fold(FrameworkElement e, bool across, Action gone)
    {
        e.IsHitTestVisible = false;
        // Tab must not stop at what is leaving.
        KeyboardNavigation.SetTabNavigation(e, KeyboardNavigationMode.None);
        e.ClipToBounds = true;
        Go(e, UIElement.OpacityProperty, 0, 0.16, 1);
        Go(e, across ? FrameworkElement.WidthProperty : FrameworkElement.HeightProperty, 0, 0.26, across ? e.ActualWidth : e.ActualHeight, gone);
    }
}

/// <summary>Something drawn by hand that still tells a screen reader what it says.</summary>
internal abstract class Drawn : FrameworkElement
{
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Drawn), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    /// <summary>What it says once it stands still.</summary>
    public abstract string Says { get; }

    protected static DependencyProperty Number<T>(string name) => DependencyProperty.Register(name, typeof(double), typeof(T), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    protected virtual FontWeight Weight => FontWeights.Normal;
    protected FormattedText Letters(string text, double size, Brush? ink = null) =>
        new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Look.Head, FontStyles.Normal, Weight, FontStretches.Normal), size, ink ?? Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    private sealed class Peer(Drawn of) : FrameworkElementAutomationPeer(of)
    {
        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : of.Says;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => "Text";
        protected override bool IsControlElementCore() => of.Says.Length > 0;
        protected override bool IsContentElementCore() => of.Says.Length > 0;
    }
}

/// <summary>
/// A heading or a small label: capitals with air between them, which WPF's own text cannot do. When it is new its letters search for a moment
/// and then stand. The room for each letter is that of the final one, so nothing around it moves.
/// </summary>
internal sealed class Caps : Drawn
{
    public const double Seconds = 0.32;
    private const string Wild = "/\\|-+=<>#*01X";
    public static readonly DependencyProperty FoundProperty = Number<Caps>(nameof(Found));
    /// <summary>How many of the letters stand, 0 to 1.</summary>
    public double Found { get => (double)GetValue(FoundProperty); set => SetValue(FoundProperty, value); }
    private readonly double size, air;
    private string text = "";
    public string Text
    {
        get => text;
        set { if (value == text) return; text = value; InvalidateMeasure(); InvalidateVisual(); Search(); }
    }
    public override string Says => text;
    protected override FontWeight Weight => FontWeights.SemiBold;

    public Caps(string text, double size, Brush? ink = null)
    {
        this.size = size;
        air = size > 20 ? size * 0.16 : size * 0.2;
        if (ink is not null) Foreground = ink;
        VerticalAlignment = VerticalAlignment.Center; HorizontalAlignment = HorizontalAlignment.Left;
        FlowDirection = FlowDirection.LeftToRight;
        Text = text;
    }

    public void Search() => Look.Go(this, FoundProperty, 1, Seconds, 0);

    protected override Size MeasureOverride(Size room)
    {
        var all = text.Select(c => Letters(c.ToString(), size)).ToList();
        return new Size(Math.Max(0, all.Sum(l => l.WidthIncludingTrailingWhitespace + air) - air), Letters("H", size).Height);
    }

    protected override void OnRender(DrawingContext d)
    {
        var (x, stand) = (0.0, Found * (text.Length + 1));
        for (var i = 0; i < text.Length; i++)
        {
            var real = Letters(text[i].ToString(), size);
            var room = real.WidthIncludingTrailingWhitespace;
            var shown = i < stand - 1 || text[i] == ' ' ? real : Letters(Wild[(i * 7 + (int)(Found * 16) * 5) % Wild.Length].ToString(), size);
            if (shown != real) d.PushOpacity(0.6);
            d.DrawText(shown, new Point(x + (room - shown.WidthIncludingTrailingWhitespace) / 2, 0));
            if (shown != real) d.Pop();
            x += room + air;
        }
    }
}

/// <summary>A counter whose figures roll. A wheel turns on only while the one to its right goes from nine to nought. Leading noughts are dim.</summary>
internal sealed class Odometer(double size, int wheels, int decimals) : Drawn
{
    public static readonly DependencyProperty ShownProperty = Number<Odometer>(nameof(Shown));
    /// <summary>What the wheels stand at.</summary>
    public double Shown { get => (double)GetValue(ShownProperty); set => SetValue(ShownProperty, value); }
    private double value;
    public double Value
    {
        get => value;
        set
        {
            value = Math.Clamp(Math.Round(value, decimals), 0, Math.Pow(10, wheels - decimals) - Math.Pow(10, -decimals));
            if (value == this.value) return;
            var from = Shown;
            this.value = value;
            Look.Go(this, ShownProperty, value, 0.42, from);
        }
    }
    public override string Says => value.ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture);

    private double Figure => Letters("0", size).Width + size * 0.06;
    private double Point => decimals > 0 ? size * 0.28 : 0;
    protected override Size MeasureOverride(Size room) => new(Figure * wheels + Point, Letters("0", size).Height);

    protected override void OnRender(DrawingContext d)
    {
        var (wide, high) = (Figure, Letters("0", size).Height);
        var at = Shown * Math.Pow(10, decimals);
        if (Math.Abs(at - Math.Round(at)) < 1e-6) at = Math.Round(at);
        d.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        for (var k = 0; k < wheels; k++)
        {
            var step = Math.Pow(10, k);
            var stands = Math.Floor(at / step);
            var turns = Math.Max(0, at - stands * step - step + 1);
            var x = (wheels - 1 - k) * wide + (k < decimals ? Point : 0);
            var dim = stands == 0 && k > decimals;
            if (dim) d.PushOpacity(0.28);
            d.DrawText(Letters((stands % 10).ToString("0"), size), new Point(x, -turns * high));
            if (turns > 0) d.DrawText(Letters(((stands + 1) % 10).ToString("0"), size), new Point(x, (1 - turns) * high));
            if (dim) d.Pop();
        }
        if (decimals > 0) d.DrawText(Letters(".", size), new Point((wheels - decimals) * wide - size * 0.02, 0));
        d.Pop();
    }
}

/// <summary>A change was kept: a hairline circle closes, a pulse of cold light leaves it, and it fades. A screen reader is told "Saved".</summary>
internal sealed class Saved : Drawn
{
    public static readonly DependencyProperty DoneProperty = Number<Saved>(nameof(Done));
    /// <summary>Up to 0.6 the circle closes, and then the light goes out from it.</summary>
    public double Done { get => (double)GetValue(DoneProperty); set => SetValue(DoneProperty, value); }
    private readonly DispatcherTimer stay;
    private const double Ring = 8;

    public Saved()
    {
        (Width, Height, Visibility, Foreground) = (32, 32, Visibility.Hidden, Look.Accent);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        stay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.1) };
        stay.Tick += (_, _) => { stay.Stop(); Look.Go(this, OpacityProperty, 0, 0.3, 1, () => { if (!stay.IsEnabled) Visibility = Visibility.Hidden; }); };
        // A window that closes meanwhile.
        Unloaded += (_, _) => stay.Stop();
    }

    public override string Says => Visibility == Visibility.Visible ? "Saved" : "";

    public void Draw()
    {
        stay.Stop();
        BeginAnimation(OpacityProperty, null);
        (Visibility, Opacity) = (Visibility.Visible, 1);
        Look.Go(this, DoneProperty, 1, 0.42, 0);
        stay.Start();
        UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    protected override void OnRender(DrawingContext d)
    {
        var c = new Point(16, 16);
        var (around, pulse) = (Math.Min(1, Done / 0.6), Math.Clamp((Done - 0.6) / 0.4, 0, 1));
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y - Ring), false, around >= 1);
            for (var a = 0.0; a <= 360 * around; a += 6) g.LineTo(new Point(c.X + Ring * Math.Sin(a * Math.PI / 180), c.Y - Ring * Math.Cos(a * Math.PI / 180)), true, true);
        }
        d.DrawGeometry(null, new Pen(Foreground, 1.2), line);
        if (pulse is 0 or 1 || Look.Plain) return;
        d.PushOpacity(1 - pulse);
        d.DrawEllipse(null, new Pen(Foreground, 2.5), c, Ring + 6 * pulse, Ring + 6 * pulse);
        d.Pop();
    }
}

/// <summary>Cold light that runs over the window from one point like ink, once, and settles.</summary>
internal sealed class Ink : FrameworkElement
{
    public static readonly DependencyProperty SpreadProperty = DependencyProperty.Register(nameof(Spread), typeof(double), typeof(Ink), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>0: a drop. 1: it covered everything and is gone.</summary>
    public double Spread { get => (double)GetValue(SpreadProperty); set => SetValue(SpreadProperty, value); }
    private Point from;

    public Ink() { IsHitTestVisible = false; ClipToBounds = true; }

    public void Run(Point at) { from = at; Look.Go(this, SpreadProperty, 1, 0.9, 0); }

    protected override void OnRender(DrawingContext d)
    {
        if (Spread >= 1 || Look.Plain) return;
        var far = new[] { new Point(), new Point(ActualWidth, 0), new Point(0, ActualHeight), new Point(ActualWidth, ActualHeight) }.Max(p => (p - from).Length) * 1.15;
        var cold = ((SolidColorBrush)Look.Accent).Color;
        // Three sheets one behind the other, each with an edge of its own, as ink runs in water.
        for (var k = 0; k < 3; k++)
        {
            var r = far * Math.Clamp(Spread * 1.5 - k * 0.16, 0, 1.2);
            if (r <= 0) continue;
            var edge = new StreamGeometry();
            using (var g = edge.Open())
                for (var i = 0; i <= 96; i++)
                {
                    var a = i * Math.PI / 48;
                    var wave = r * (1 + 0.07 * Math.Sin(3 * a + k * 2.1) + 0.045 * Math.Sin(5 * a - k * 1.3 + Spread * 3) + 0.02 * Math.Sin(11 * a + k));
                    var p = new Point(from.X + wave * Math.Cos(a), from.Y + wave * Math.Sin(a));
                    if (i == 0) g.BeginFigure(p, true, true); else g.LineTo(p, true, true);
                }
            var left = Math.Min(1, (1 - Spread) * 1.6);
            var body = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = from, GradientOrigin = from, RadiusX = r, RadiusY = r };
            body.GradientStops.Add(new(Color.FromArgb((byte)(20 * left), cold.R, cold.G, cold.B), 0));
            body.GradientStops.Add(new(Color.FromArgb((byte)(76 * left), cold.R, cold.G, cold.B), 1));
            d.DrawGeometry(body, new Pen(new SolidColorBrush(Color.FromArgb((byte)(210 * left), cold.R, cold.G, cold.B)), k == 0 ? 1.6 : 0.8), edge);
        }
    }
}

/// <summary>A line that slides aside under the pointer or the keyboard, and what can be done with it stretches in behind it.</summary>
internal sealed class Swipe : Grid
{
    private readonly TranslateTransform way = new();
    private readonly ScaleTransform stretch = new(0, 1);
    private readonly double far;
    private readonly UIElement behind;
    public bool Out { get; private set; }

    /// <param name="line">It keeps room on its right for the actions, so that nothing is ever covered.</param>
    /// <param name="far">How far it slides, all of it in one piece.</param>
    public Swipe(FrameworkElement line, FrameworkElement actions, double far)
    {
        this.far = far;
        behind = actions;
        Background = Brushes.Transparent;
        line.RenderTransform = way;
        actions.RenderTransformOrigin = new Point(1, 0.5);
        actions.RenderTransform = stretch;
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Opacity = 0;
        Children.Add(line); Children.Add(actions);
        MouseEnter += (_, _) => Slide();
        MouseLeave += (_, _) => Slide();
        IsKeyboardFocusWithinChanged += (_, _) => Slide();
    }

    private void Slide() => Slide(IsMouseOver || IsKeyboardFocusWithin);

    internal void Slide(bool to)
    {
        if (to == Out) return;
        Out = to;
        Look.Go(way, TranslateTransform.XProperty, to ? -far : 0, 0.24);
        Look.Go(stretch, ScaleTransform.ScaleXProperty, to ? 1 : 0, 0.24);
        Look.Go(behind, OpacityProperty, to ? 1 : 0, 0.24);
    }
}
