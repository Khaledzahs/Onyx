using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>Windows and screens of the scripted PC. What moves is written in <see cref="Did"/> as "move Edge to 0,0,960,1032" and "minimize Edge".</summary>
internal sealed partial class FakeDesk
{
    public List<Display> Screens { get; } = new() { new(new(0, 0, 1920, 1080), new(0, 0, 1920, 1032)) };
    /// <summary>Where a window is. One that never moved is at 100,100 and 800 by 600.</summary>
    public Dictionary<int, RectD> Places { get; } = new();
    public HashSet<int> Small { get; } = new();
    /// <summary>Windows their program hid instead of closing, as Discord does when it goes to the tray.</summary>
    public HashSet<int> Hidden { get; } = new();
    /// <summary>Windows that stay where they are, whatever they are told.</summary>
    public HashSet<int> Stuck { get; } = new();
    /// <summary>
    /// What is in front when no app is: nobody, or Onyx's own window (<see cref="Own"/>). On the real PC a key or a click would land on the desktop
    /// then, so every line of <see cref="Acts"/> with input for this one is a fault.
    /// </summary>
    public FakeWindow Nothing { get; } = new("nothing", "");
    /// <summary>While <see cref="Nothing"/> is in front, it is Onyx's own window, such as its settings.</summary>
    public bool Own { get; set; }
    /// <summary>Windows of programs that run as administrator.</summary>
    public HashSet<int> Admin { get; } = new();
    private readonly HashSet<FakeWindow> closed = new();
    /// <summary>Windows that go to the tray when they are closed (<see cref="Hidden"/>).</summary>
    public HashSet<int> Tray { get; } = new();
    /// <summary>The window closes. The next one comes to the front, if there is one.</summary>
    public void Close(FakeWindow w) => Change(() => { if (Tray.Contains(w.Id)) Hidden.Add(w.Id); else { closed.Add(w); w.Renew(); } Next(); });
    private void Next() => Now = Order().FirstOrDefault(w => !Small.Contains(w.Id) && !Hidden.Contains(w.Id)) ?? Nothing;

    /// <summary>What the picture and the screen show around a place. Null: the same.</summary>
    public Func<Glimpse, PointD, Patch>? Around { get; set; }

    private RectD PlaceOf(FakeWindow w) => Places.GetValueOrDefault(w.Id, new RectD(100, 100, 800, 600));
    private FakeWindow Window(nint id) => Apps.Values.First(w => w.Id == id);

    public IReadOnlyList<Place> OpenWindows() { Look().Wait(); return Read(() => Order().Where(w => Apps.ContainsValue(w) && !Hidden.Contains(w.Id)).Select(w => new Place(w.Name, PlaceOf(w), w.Front.Pid, w.Id, w.Title, Small.Contains(w.Id))).ToList()); }
    public IReadOnlyList<Display> Displays() => Screens;
    public nint Main(nint window) => window;
    bool IDesk.Aside(nint window) => Hidden.Contains((int)window) || window == Nothing.Id;

    bool IDesk.Small(nint window) => Small.Contains((int)window);

    public void Move(nint window, RectD to, bool fill) => Do($"move {Window(window).Name} to {to.X:0},{to.Y:0},{to.Width:0},{to.Height:0}{(fill ? " full" : "")}", () =>
    {
        if (!Stuck.Contains((int)window)) Places[(int)window] = Window(window).Rect = to;
    }, window: Window(window));

    public void Minimize(nint window) => Do("minimize " + Window(window).Name, () =>
    {
        if (Stuck.Contains((int)window)) return;
        Small.Add((int)window);
        Next();
    }, window: Window(window));

    public Patch Compare(Glimpse picture, PointD at, Front front) => Around?.Invoke(picture, at) ?? new Patch(new byte[Patch.Side * Patch.Side], new byte[Patch.Side * Patch.Side], Patch.Side);
}
