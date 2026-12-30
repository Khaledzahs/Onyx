using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// The dashboard of Onyx, a small window like any other: how busy the PC is and what comes at the left, the sphere and the screen agent in the middle, what was
/// said, the microphone and the box to type in at the right. The other places (Mind, Mega, Memory, Sight, Settings) lie over the left and the middle.
/// What stands in it is built in Deck.Build.cs, what listens in Deck.Mic.cs, what drops down in Deck.Fly.cs, what changes in Deck.Live.cs, and where the
/// window stands in Deck.Window.cs.
/// </summary>
internal sealed partial class Deck : Window
{
    /// <summary>The size it opens with, and the least that all of it needs. In a smaller window everything shrinks, so nothing is ever cut.</summary>
    internal const double Wide = 900, High = 670, LeastWide = 540, LeastHigh = 400;
    /// <summary>With less room than this the left column goes first, then what runs, then the transcript. The microphone and the box to type in always stay.</summary>
    internal const double Narrow = 860, Low = 530, Lowest = 440;
    /// <summary>From here on there is room for the network, for what to say, and for more steps.</summary>
    private const double Tall = 740;
    private const double Gap = 8;
    /// <summary>The colour of its lines.</summary>
    internal static Brush Cool => Look.Accent;

    private readonly Main main;
    private readonly Pacer beat;
    /// <summary>The clock and the values, and how loud the microphone is. Neither is work for a picture.</summary>
    private readonly DispatcherTimer second = new() { Interval = TimeSpan.FromSeconds(1) }, meter = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Machine machine = new();
    /// <summary>Asks the PC how busy it is. A field, so that a check can say it.</summary>
    internal Func<Load> Measure;
    /// <summary>Nobody can see this window, though it is open. A field, so that a check can say it.</summary>
    internal Func<bool> Covered;
    private bool measuring, showing, covered;

    public Deck(Main main)
    {
        (this.main, Measure, Covered, beat) = (main, machine.Now, () => main.Away || Hello.Over(new WindowInteropHelper(this).Handle), new(Move));
        Look.Reread();
        (Title, WindowStartupLocation, Width, Height, MinWidth, MinHeight) = ("Onyx", WindowStartupLocation.Manual, Wide, High, 420, 340);
        (FontFamily, FontSize, UseLayoutRounding) = (Look.Head, 13, true);
        // No clear window: Windows would have to mix every picture by hand.
        void All() { Look.Wear(this); (Foreground, Background) = (Look.Ink, Look.Shade("Back")); Content = Build(); Edges(); Refresh(); }
        All();
        void Again() => Dispatcher.BeginInvoke(All);
        Look.Changed += Again;
        second.Tick += (_, _) => Pace();
        meter.Tick += (_, _) => level.Show(main.Level, main.Microphone.Live);
        SizeChanged += (_, _) => Stood();
        LocationChanged += (_, _) => Stood();
        IsVisibleChanged += (_, _) => Pace();
        StateChanged += (_, _) => Pace();
        Activated += (_, _) => { Pace(); main.Redraw(); };
        Deactivated += (_, _) => { Release(); Keep(); main.Redraw(); };
        if (main.Sight is { } eye) eye.Saw += Saw;
        SourceInitialized += (_, _) => { Look.Protect(this, main.Settings.Sight); Edges(); };
        Closing += (_, _) => { Release(); Keep(); };
        Closed += (_, _) => { main.Sight?.Untaught(); Look.Changed -= Again; if (main.Sight is { } was) was.Saw -= Saw; beat.On = false; second.Stop(); meter.Stop(); };
        Drops();
        PreviewKeyDown += (_, e) =>
        {
            boot?.End();
            if (e.Key == Key.F11) { Fullscreen(!Full); e.Handled = true; }
            else if (e.Key == Key.Escape && open is not null) { Fly(null); e.Handled = true; }
        };
        // What drops down goes away with a click anywhere else.
        PreviewMouseDown += (_, e) => { if (open is not null && e.OriginalSource is DependencyObject at && !Within(at, flies[open].Plate) && !Within(at, flies[open].By)) Fly(null); };
        // Not the preview: a list that is open or a page takes it first.
        KeyDown += (_, e) => { if (e.Key == Key.Escape && Leaves(e.OriginalSource)) { Go(null); e.Handled = true; } };
    }

    /// <summary>It stands before the owner, so the words of Onyx are read here and not on its sheets.</summary>
    public bool InFront => IsActive && IsVisible && WindowState != WindowState.Minimized;

    /// <summary>
    /// Esc goes back to the sphere only when nothing else has a use for it: it stops what runs or speaks, and drops a question. By the time the window hears
    /// of the key that has happened already, so what ended a moment ago still counts. In a field it is the field's.
    /// </summary>
    private bool Leaves(object from) => Place is not null && from is not TextBoxBase and not PasswordBox && !Busy && Environment.TickCount64 - busyAt > 700;
    private bool Busy => main.Speaking.Now || main.Engine is { } e && (e.Running || e.Listening || e.TheyTalk || e.Question is not null);
    private long busyAt = -1000;

    /// <summary>
    /// Gives all of it the room there is. It grows with the text size of Windows, and a little on a large screen, as far as everything still fits. What
    /// has no room goes in a fixed order.
    /// </summary>
    internal void Fit(double wide, double high)
    {
        if (wide <= 0 || high <= 0) return;
        var scale = Math.Min(Math.Max(Look.Zoom, Math.Clamp(Math.Min(wide / 1280, high / 860), 1, 1.5)), Math.Min(wide / LeastWide, high / LeastHigh));
        if (desk.LayoutTransform is not ScaleTransform now || now.ScaleX != scale)
        {
            desk.LayoutTransform = new ScaleTransform(scale, scale);
            // A page grows with the text size by itself.
            room.LayoutTransform = new ScaleTransform(1 / Math.Min(scale, Look.Zoom), 1 / Math.Min(scale, Look.Zoom));
        }
        desk.SetValue(Strokes.PixelProperty, 1 / (scale * VisualTreeHelper.GetDpi(this).DpiScaleX));
        (roomWide, roomHigh) = (wide / scale, high / scale);
        Rooms();
    }
    private double roomWide = Wide, roomHigh = High;

    /// <summary>What shows in the room there is.</summary>
    private void Rooms()
    {
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        var (side, core) = (roomWide >= Narrow, page is null);
        (left.Visibility, middle.Visibility, over.Visibility) = (If(side && core), If(core), If(!core));
        (tasks.Visibility, status.Visibility) = (If(roomHigh >= Low + 20), If(roomHigh >= Lowest + 20));
        // Without the left column the other two share its room.
        columns[0].Width = new GridLength(side ? 21 : 0, GridUnitType.Star);
        (runs.Visibility, talked.Visibility) = (If(roomHigh >= Low), roomHigh >= Lowest ? Visibility.Visible : Visibility.Hidden);
        (network.Visibility, chips.Visibility, drop.Visibility) = (If(roomHigh >= Tall), If(roomHigh >= Tall), If(roomHigh >= 600));
        var most = mostRows;
        (runs.Height, mostRows) = roomHigh >= Tall ? (212, 8) : (138, 4);
        // What was laid out for the other size would be cut off until the next change.
        if (mostRows != most && IsLoaded) Refresh();
        (time.Visibility, keys.Visibility) = (If(roomWide >= 640), If(side));
    }

    /// <summary>Pictures only while somebody can see the sphere. Whether the window has the keyboard makes no difference.</summary>
    private void Pace()
    {
        // The clock goes on under a game or a locked screen: it notices when that is over.
        second.IsEnabled = IsVisible && WindowState != WindowState.Minimized;
        covered = second.IsEnabled && Covered();
        var shown = second.IsEnabled && !covered;
        beat.On = shown && page is null && Look.Motion();
        (page as HudPages)?.Still(covered);
        motes.Visibility = Plays ? Visibility.Visible : Visibility.Collapsed;
        beatsOrShows = meter.IsEnabled = shown;
        if (shown) Tick();
    }

    // ---- the places ----------------------------------------------------------------------------------------------

    private const string Eye = "Sight";
    /// <summary>The place that shows: Mind, Mega, Memory, Sight or Settings. Null: Core, the sphere.</summary>
    public string? Place { get; private set; }

    /// <summary>Goes to a place. Null: back to the sphere.</summary>
    public void Go(string? place)
    {
        Fly(null);
        Place = place;
        Lay(place switch { null => null, Eye => sight, _ => main.Page(place) });
        RefreshSight();
    }

    /// <summary>Lays a page over the sphere and what runs, or takes it away (null). The microphone and the box to type in stay.</summary>
    public void Lay(FrameworkElement? page)
    {
        room.Children.Clear();
        this.page = page;
        if (page is not null)
        {
            (page.Parent as Panel)?.Children.Remove(page);
            room.Children.Add(page);
        }
        Light();
        Rooms();
        Pace();
    }
}
