using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Onyx.App;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The hologram in the middle of the console. Drawn into memory; only the time of a picture is measured in a window, on a desktop that nobody sees.</summary>
internal sealed class HoloChecks : ICheck
{
    public string Name => "holo";

    private const double Step = 1 / 30.0;
    private static readonly Load Busy = new(0.16, 0.54, 0.04, 129);
    private static readonly (string Name, Face Face, bool Mega, bool Speaks, double Heard)[] States =
    {
        ("ready", Face.Did, false, false, 0), ("listening", Face.Hears, false, false, 0.5), ("working", Face.Works, false, false, 0), ("asking", Face.Asks, false, false, 0),
        ("speaking", Face.Did, false, true, 0), ("wrong", Face.Wrong, false, false, 0), ("mega", Face.Did, true, false, 0),
    };

    [DllImport("kernel32.dll")] private static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);

    /// <summary>A voice: syllables, four in a second.</summary>
    private static double Voice(double t) => Math.Pow(Math.Abs(Math.Sin(t * 12.5)), 1.5) * (0.35 + 0.3 * Math.Sin(t * 2.9));

    /// <summary>One on a stage of this many units, as large as the console makes it.</summary>
    private static (Holo Holo, Grid Root) Stand(double wide, double high, double scale)
    {
        var holo = new Holo();
        var root = new Grid { Children = { new Grid { Width = wide, Height = high, LayoutTransform = new ScaleTransform(scale, scale), Children = { holo } } } };
        Lay(root, wide * scale, high * scale);
        return (holo, root);
    }
    private static void Lay(FrameworkElement of, double wide, double high) { of.Measure(new Size(wide, high)); of.Arrange(new Rect(0, 0, wide, high)); of.UpdateLayout(); }

    private static void Play(Holo holo, (string Name, Face Face, bool Mega, bool Speaks, double Heard) state, double seconds = 2.6)
    {
        holo.Show(state.Face, state.Mega);
        for (double t = 0; t < seconds; t += Step) holo.Move(t, state.Speaks ? Voice(t) : null, state.Heard * 2 * Voice(t));
    }

    private static BitmapSource Seen(FrameworkElement of, Brush ground)
    {
        var under = new DrawingVisual();
        using (var d = under.RenderOpen()) d.DrawRectangle(ground, null, new Rect(of.RenderSize));
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(of.RenderSize.Width), (int)Math.Ceiling(of.RenderSize.Height), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(under); bmp.Render(of);
        return bmp;
    }
    private static int[] Pixels(BitmapSource of)
    {
        var all = new int[of.PixelWidth * of.PixelHeight];
        of.CopyPixels(all, of.PixelWidth * 4, 0);
        return all;
    }
    private static void Keep(BitmapSource of, string name)
    {
        if (Environment.GetEnvironmentVariable("DECK_SHOTS") is not { Length: > 0 } folder) return;
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(of));
        using var s = File.Create(Path.Combine(folder, $"holo-{name}.png"));
        png.Save(s);
    }
    private static Brush Dark => new RadialGradientBrush(Color.FromRgb(0x04, 0x16, 0x1C), Color.FromRgb(0x01, 0x07, 0x0A)) { Center = new(0.5, 0.42), GradientOrigin = new(0.5, 0.42), RadiusX = 0.7, RadiusY = 0.75 };

    public async Task Run(Headless on, string folder)
    {
        await on.Story("each state has a picture of its own, at the size of the screen of the owner and at a small one, and the lowest part stays calm", () => Ui(() =>
        {
            foreach (var (wide, high, scale) in new[] { (1000.0, 700.0, 2.0), (860, 702, 4 / 3.0), (520, 420, 1) })
            {
                var all = new List<(string Name, int[] Pixels)>();
                foreach (var state in States)
                {
                    var (holo, root) = Stand(wide, high, scale);
                    holo.Show(Busy);
                    Play(holo, state);
                    var seen = Seen(root, Dark);
                    Keep(seen, $"{state.Name}-{seen.PixelWidth}");
                    var pixels = Pixels(seen);
                    // The words of the console stand on the lowest part, and there is only the floor behind them.
                    var from = (int)((high - holo.Calm + 2) * scale) * seen.PixelWidth;
                    Expect(pixels.Skip(from).All(p => (p >> 8 & 255) < 70), $"{state.Name}: something bright stands behind the words");
                    int Lit(Func<int, int, int, bool> how) => pixels.Count(p => how(p >> 16 & 255, p >> 8 & 255, p & 255));
                    var (cyan, orange) = (Lit((r, g, b) => b > 120 && b > r * 1.25), Lit((r, g, b) => r > 120 && r > b * 1.4));
                    if (state.Name == "wrong") Expect(orange > cyan * 5, $"trouble has {orange} warm points and {cyan} cold ones");
                    else Expect(cyan > seen.PixelWidth, $"{state.Name}: only {cyan} cold points");
                    all.Add((state.Name, pixels));
                }
                for (var a = 0; a < all.Count; a++)
                    for (var b = a + 1; b < all.Count; b++)
                        Expect(all[a].Pixels.Zip(all[b].Pixels).Count(p => Math.Abs((p.First >> 8 & 255) - (p.Second >> 8 & 255)) + Math.Abs((p.First >> 16 & 255) - (p.Second >> 16 & 255)) > 40) > wide * scale * 2, $"{all[a].Name} and {all[b].Name} look the same");
            }
        }));

        await on.Story("the voice moves its bars: orange while Onyx speaks, cyan while it hears the owner, and almost flat when it is quiet", () => Ui(() =>
        {
            (int High, bool Warm) Bars(bool speaks, double loud, Face face)
            {
                var (holo, root) = Stand(1000, 700, 1);
                holo.Show(face, false);
                for (double t = 0; t < 1.5; t += Step) holo.Move(t, speaks ? loud : null, speaks ? 0 : loud);
                var pixels = Pixels(Seen(root, Brushes.Black));
                // The column in the middle, just above the calm part.
                var column = Enumerable.Range(520, 50).Select(y => pixels[y * 1000 + 500]).Where(p => Math.Max(p >> 16 & 255, p & 255) > 110).ToList();
                return (column.Count, column.Count(p => (p >> 16 & 255) > (p & 255)) > column.Count / 2);
            }
            var (speaking, softly, hearing, quiet, deaf) = (Bars(true, 0.8, Face.Did), Bars(true, 0.1, Face.Did), Bars(false, 0.8, Face.Hears), Bars(true, 0, Face.Did), Bars(false, 0.8, Face.Did));
            Expect(speaking.Warm && !hearing.Warm, "a voice has the wrong colour");
            Expect(speaking.High > 20 && hearing.High > 20 && softly.High < speaking.High * 0.6 && softly.High > quiet.High, $"loud {speaking.High}, soft {softly.High}, heard {hearing.High}");
            Expect(quiet.High <= 3 && deaf.High <= 3, $"quiet it is {quiet.High} high, and {deaf.High} while it does not listen");
        }));

        await on.Story("the callouts say what the PC does, and what is not known has none", () => Ui(() =>
        {
            var (holo, root) = Stand(1000, 700, 1);
            holo.Move(0, null, 0);
            Expect(!holo.Says.Any(), "it says something before anything is known");
            var none = Pixels(Seen(root, Brushes.Black));
            holo.Show(Busy);
            Same(new[] { "PROCESSOR 16%", "GRAPHICS 4%", "MEMORY 54%", "NETWORK 129 KB/s" }, holo.Says, "callouts");
            var four = Pixels(Seen(root, Brushes.Black));
            holo.Show(Busy with { Graphics = null, KbPerSecond = 5 * 1024 });
            Same(new[] { "PROCESSOR 16%", "MEMORY 54%", "NETWORK 5.0 MB/s" }, holo.Says, "callouts without a graphics card");
            var three = Pixels(Seen(root, Brushes.Black));
            // Where the one of the graphics card was there is now what was there before.
            int Differs(int[] a, int[] b, bool left, bool low) => Enumerable.Range(0, a.Length).Count(i => i % 1000 < 290 == left && i / 1000 > 200 == low && a[i] != b[i]);
            Expect(Differs(four, none, true, true) > 500 && Differs(three, none, true, true) == 0 && Differs(three, none, true, false) > 500, "the callout of an unknown value still stands there");
            Keep(Seen(root, Dark), "no-graphics");
        }));

        await on.Story("a contrast theme uses only its own colours", () => Ui(() =>
        {
            foreach (var (theme, theirs) in new[] { ("night", "#000000 #FFFFFF #FFFF00 #1AEBFF"), ("desert", "#FFFAEF #3D3D3D #1C5E75 #903909") })
            {
                var own = new[] { "Window", "WindowText", "HotTrack", "Highlight" }.Zip(theirs.Split(' ').Select(System.Drawing.ColorTranslator.FromHtml)).ToDictionary(p => p.First, p => p.Second);
                (Look.Contrast, Look.Theirs) = (() => true, name => own[name]);
                Look.Reread();
                foreach (var state in States)
                {
                    var (holo, root) = Stand(1000, 700, 1.5);
                    holo.Show(Busy);
                    Play(holo, state);
                    var seen = Seen(root, Look.Shade("Panel"));
                    Keep(seen, $"{theme}-{state.Name}");
                    // At the edge of a shape two of them meet.
                    var colours = own.Values.Select(c => new Vector3D(c)).ToList();
                    var known = new Dictionary<int, bool>();
                    var strange = 0;
                    foreach (var p in Pixels(seen))
                    {
                        if (!known.TryGetValue(p, out var fine)) known[p] = fine = colours.Any(a => colours.Any(b => new Vector3D(System.Drawing.Color.FromArgb(p)).From(a, b) < 14));
                        if (!fine) strange++;
                    }
                    Expect(strange < seen.PixelWidth, $"{theme}, {state.Name}: {strange} points have a colour of their own");
                    Expect(Pixels(seen).Count(p => (p & 0xFFFFFF) != (own["Window"].ToArgb() & 0xFFFFFF)) > 8000, $"{theme}, {state.Name}: there is hardly anything on it");
                }
            }
        }));

        await on.Story("with the animations of Windows off it is one good picture of each state, and nothing moves", () => Ui(() =>
        {
            Look.Motion = () => false;
            var all = new List<int[]>();
            foreach (var state in States.Where(s => !s.Speaks))
            {
                var (holo, root) = Stand(1000, 700, 1);
                holo.Show(Busy); holo.Show(state.Face, state.Mega);
                holo.Move(0, null, 0);
                var seen = Seen(root, Dark);
                Keep(seen, "still-" + state.Name);
                holo.Move(3, null, 0.7);
                Expect(Pixels(seen).SequenceEqual(Pixels(Seen(root, Dark))), $"{state.Name}: it moves");
                all.Add(Pixels(seen));
            }
            for (var i = 1; i < all.Count; i++) Expect(!all[i].SequenceEqual(all[0]), "two states are one picture");
        }));

        await on.Story("a picture takes less than 4 ms of the thread of the windows and leaves next to nothing to clear away", () => DesktopChecks.OutOfSight(() =>
        {
            Fresh();
            // The stage of the console on the screen of the owner, 3840 x 2160 points for 2560 x 1440 units, and one that fills all of it.
            foreach (var (what, wide, high) in new[] { ("the stage of the console", 1000.0, 700.0), ("the whole screen", 1920, 1080) })
            {
                var (holo, root) = Stand(wide, high, 4 / 3.0);
                var parameters = new System.Windows.Interop.HwndSourceParameters("holo") { Width = 3840, Height = 2160, WindowStyle = unchecked((int)0x90000000) };
                using var source = new System.Windows.Interop.HwndSource(parameters);
                source.CompositionTarget.BackgroundColor = Colors.Black;
                root.Background = Brushes.Black;
                source.RootVisual = root;
                holo.Show(Busy); holo.Show(Face.Did, false);
                var ui = Dispatcher.CurrentDispatcher;
                void Drain() => ui.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                double t = 0;
                void Picture() { holo.Move(t += Step, Voice(t), 0); Drain(); }
                for (var i = 0; i < 60; i++) Picture();
                // How many cycles are a millisecond.
                var (clock, me) = (Stopwatch.StartNew(), GetCurrentThread());
                QueryThreadCycleTime(me, out var a); while (clock.ElapsedMilliseconds < 100) { } QueryThreadCycleTime(me, out var b);
                var perMs = (b - a) / clock.Elapsed.TotalMilliseconds;
                var (each, moves) = (new List<double>(), new List<double>());
                var (made, all) = (GC.GetAllocatedBytesForCurrentThread(), Process.GetCurrentProcess().TotalProcessorTime);
                for (var i = 0; i < 200; i++)
                {
                    QueryThreadCycleTime(me, out a);
                    holo.Move(t += Step, Voice(t), 0);
                    QueryThreadCycleTime(me, out b);
                    moves.Add((b - a) / perMs);
                    Drain();
                    QueryThreadCycleTime(me, out b);
                    each.Add((b - a) / perMs);
                    Thread.Sleep(10);
                }
                var bytes = (GC.GetAllocatedBytesForCurrentThread() - made) / 200.0;
                var process = (Process.GetCurrentProcess().TotalProcessorTime - all).TotalMilliseconds / 200;
                each.Sort(); moves.Sort();
                on.Note($"{what}, {holo.ActualWidth * 4 / 3:0} x {holo.ActualHeight * 4 / 3:0} units at {VisualTreeHelper.GetDpi(root).DpiScaleX:P0}: a picture takes {each[100]:0.00} ms (of it Move {moves[100]:0.00}), the slowest of 20 {each[190]:0.00}; {bytes / 1024:0.0} KB made; all threads {process:0.0} ms; graphics tier {RenderCapability.Tier >> 16}");
                Expect(each[100] < 4 && bytes < 32 * 1024, $"{what}: {each[100]:0.00} ms and {bytes / 1024:0.0} KB for each picture");
            }
        }, wpf: true));
    }

    /// <summary>A colour as a point.</summary>
    private readonly record struct Vector3D(double R, double G, double B)
    {
        public Vector3D(System.Drawing.Color c) : this(c.R, c.G, c.B) { }
        /// <summary>How far it is from the line between two.</summary>
        public double From(Vector3D a, Vector3D b)
        {
            var (x, y, z) = (b.R - a.R, b.G - a.G, b.B - a.B);
            var all = x * x + y * y + z * z;
            var at = all == 0 ? 0 : Math.Clamp(((R - a.R) * x + (G - a.G) * y + (B - a.B) * z) / all, 0, 1);
            return Math.Sqrt(Math.Pow(a.R + at * x - R, 2) + Math.Pow(a.G + at * y - G, 2) + Math.Pow(a.B + at * z - B, 2));
        }
    }

    private static void Fresh()
    {
        typeof(Look).GetField(nameof(Look.Changed), BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
        (Look.Contrast, Look.Theirs, Look.TextSize, Look.Motion) = (() => false, System.Drawing.Color.FromName, () => 1, () => true);
        Look.Reread();
    }

    /// <summary>On a thread that may draw.</summary>
    private static Task Ui(Action story)
    {
        var done = new TaskCompletionSource();
        var ui = new Thread(() =>
        {
            try { Fresh(); story(); done.SetResult(); } catch (Exception e) { done.SetException(e); }
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        return done.Task;
    }
}
