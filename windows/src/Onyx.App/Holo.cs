using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Onyx.App;

/// <summary>
/// The stage in the middle of the console: a hologram of Onyx over its projector, with how busy the PC is, and the voice below. It fills the room it
/// gets. What stands still is drawn once for a size (Holo.Stage.cs); a picture only moves layers and writes the dots of the sphere (Holo.Sphere.cs).
/// </summary>
internal sealed partial class Holo : FrameworkElement
{
    /// <summary>The state and the words stand on so much of its lowest part, so there is only the floor. 0: they stand elsewhere.</summary>
    public double Calm { get; init; } = 130;
    private const double Tau = 2 * Math.PI;

    /// <summary>How a face looks: turns in a second, how far it opens, how large the dots are, how strong the band is that goes over them, how much it breathes, how much of it warns.</summary>
    private readonly record struct Air(double Turns, double Open, double Size, double Band, double Breath, double Wrong)
    {
        public static Air Of(Face face) => face switch
        {
            Face.Hears => new(0.045, 1.08, 1.15, 0, 0, 0),
            Face.Works => new(0.2, 1, 1, 1, 0, 0),
            Face.Asks => new(0.03, 1.04, 1.15, 0, 1, 0),
            Face.Wrong => new(0.008, 0.95, 1.1, 0, 0, 1),
            _ => new(0.037, 1, 1, 0, 0, 0),
        };
        public Air To(Air b, double much) => new(Mix(Turns, b.Turns, much), Mix(Open, b.Open, much), Mix(Size, b.Size, much), Mix(Band, b.Band, much), Mix(Breath, b.Breath, much), Mix(Wrong, b.Wrong, much));
    }

    private Face face = Face.Did;
    private Air air = Air.Of(Face.Did);
    private bool mega, speaks;
    private double last = double.NaN, turned, phase, spin, second, warm, level;
    /// <summary>How loud it was, the newest first at <see cref="newest"/>, one for each 1/60 s: the voice runs outwards in the bars and over the sphere.</summary>
    private readonly double[] heardBefore = new double[128];
    private int newest;
    private double since;

    public Holo()
    {
        layers = new(this);
        (IsHitTestVisible, ClipToBounds) = (false, true);
        // An Arabic console is drawn from the other side, and the sphere would turn the wrong way.
        FlowDirection = FlowDirection.LeftToRight;
        LayoutUpdated += (_, _) => Fit();
        IsVisibleChanged += (_, _) => Place();
    }

    protected override int VisualChildrenCount => layers.Count;
    protected override Visual GetVisualChild(int index) => layers[index];
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void Show(Face face, bool mega)
    {
        if (double.IsNaN(last)) (air, second) = (Air.Of(face), mega ? 1 : 0);
        var other = face == Face.Wrong != (this.face == Face.Wrong);
        (this.face, this.mega) = (face, mega);
        if (other) Build();
    }

    /// <summary>How busy the PC is, once a second.</summary>
    public void Show(Load load)
    {
        var now = new (string, string, double?)[]
        {
            ("PROCESSOR", Percent(load.Processor), load.Processor), ("GRAPHICS", load.Graphics is { } g ? Percent(g) : "", load.Graphics), ("MEMORY", Percent(load.Memory), load.Memory),
            ("NETWORK", load.KbPerSecond < 1000 ? Invariant($"{load.KbPerSecond:0} KB/s") : Invariant($"{load.KbPerSecond / 1024:0.0} MB/s"), null),
        };
        if (now.SequenceEqual(told)) return;
        told = now;
        AutomationProperties.SetName(this, string.Join(", ", Says));
        Tell();
        static string Percent(double of) => Invariant($"{of * 100:0}%");
        static string Invariant(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>What the callouts say. What is not known has none.</summary>
    internal IEnumerable<string> Says => told.Where(t => t.Value.Length > 0).Select(t => $"{t.Name} {t.Value}");
    private (string Name, string Value, double? Share)[] told = Array.Empty<(string, string, double?)>();

    /// <summary>The next picture.</summary>
    /// <param name="loud">How loud Onyx speaks, 0 to 1. Null: it is silent.</param>
    /// <param name="heard">How loud it hears the owner, 0 to 1.</param>
    public void Move(double seconds, double? loud, double heard)
    {
        // After a pause it goes on from where it was.
        var passed = double.IsNaN(last) ? 0 : Math.Clamp(seconds - last, 0, 0.15);
        last = seconds;
        // A page of the console lies over it.
        if (!IsVisible && PresentationSource.FromVisual(this) is not null) return;
        if (loud is not null != speaks) { speaks = loud is not null; Bars(); }
        double Near(double from, double to, double takes) => from + (to - from) * (1 - Math.Exp(-passed / takes));
        // A voice is half loud most of the time, and that has to be seen too.
        var voice = !Look.Motion() ? 0 : loud is { } own ? Math.Sqrt(Math.Clamp(own, 0, 1)) : face == Face.Hears ? Math.Sqrt(Math.Clamp(heard, 0, 1)) : 0;
        level = Near(level, voice, voice > level ? 0.03 : 0.07);
        warm = Near(warm, speaks ? 1 : 0, 0.12);
        second = Near(second, mega ? 1 : 0, 0.12);
        air = air.To(Air.Of(face), 1 - Math.Exp(-passed / 0.14));
        turned += passed * Tau * (air.Turns + 0.02 * warm);
        spin += passed * (0.35 + air.Turns * 9) * (1 - 0.9 * air.Wrong);
        phase += passed;
        for (since += passed * 60; since >= 1; since--) heardBefore[newest = (newest + heardBefore.Length - 1) % heardBefore.Length] = level;
        Place();
    }

    /// <summary>How loud it was so many seconds ago.</summary>
    private double Before(double seconds)
    {
        var at = Math.Max(0, seconds * 60 + since);
        var i = (int)at;
        if (i + 1 >= heardBefore.Length) return 0;
        double One(int k) => heardBefore[(newest + k) % heardBefore.Length];
        return Mix(One(i), One(i + 1), at - i);
    }

    private static double Mix(double a, double b, double much) => a + (b - a) * much;
}
