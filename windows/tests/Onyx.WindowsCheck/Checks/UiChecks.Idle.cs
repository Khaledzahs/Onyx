using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What stands on the screen while hands-free only waits: a small sphere that lives, and costs next to nothing.</summary>
internal sealed partial class UiChecks
{
    [DllImport("kernel32.dll")] private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(nint thread, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentThread();

    private const string Deaf = "The microphone is used by another app";

    /// <summary>As a list that goes through any type: before this the thing was a plain ellipse.</summary>
    private static Orb Small(Overlay o) => (object)o.Bar.Open as Orb ?? throw new Unexpected($"hands-free at rest is a {o.Bar.Open.GetType().Name}, no sphere");

    private static async Task Idle(Headless on, string pictures)
    {
        await on.Story("hands-free at rest is a small sphere of dots that turns and breathes, swells when it hears a voice, and is an ember and still when it cannot hear", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                var (e, o) = (owner.Rig.Engine, new Overlay());
                // Only so that the sheet in the middle can be laid out.
                o.Stage.Say("It is three.", Face.Did, false);
                Expect(o.Draw(e, "Listening") is { Middle: false, Bar: true }, "nothing shows");
                Lay(o, (false, true), Screens[1]);
                var orb = Small(o);
                Expect(Seen(orb) && !Seen(o.Bar.Orb) && o.Bar.Glass.ActualWidth is >= 24 and <= 44 && o.Bar.Glass.ActualHeight == o.Bar.Glass.ActualWidth, $"it is {o.Bar.Glass.RenderSize} large");
                var middle = new Point(orb.Width / 2, orb.Height / 2);
                double Reach() => orb.Dots.Max(d => (d.At - middle).Length);
                var t = 0.0;
                List<double> For(double seconds, double heard, double step = 0.1)
                {
                    var all = new List<double>();
                    for (var from = t; t - from < seconds; t += step)
                    {
                        var were = orb.Dots.Select(d => d.At).ToArray();
                        orb.Move(t, null, heard);
                        if (t > 1 && step == 0.1) Expect(orb.Dots.Zip(were).Max(p => (p.First.At - p.Second).Length) < 0.6, $"a dot jumps at rest, {t:0.0} s");
                        all.Add(Reach());
                    }
                    return all;
                }
                For(1, 0);
                var at = orb.Dots.Select(d => d.At).ToArray();
                var rest = For(12, 0);
                Expect(orb.Dots.Zip(at).Average(p => (p.First.At - p.Second).Length) > 2, "it does not turn");
                Expect(rest.Max() / rest.Min() is > 1.03 and < 1.12, $"at rest it breathes from {rest.Min():0.00} to {rest.Max():0.00}");
                var loud = For(1.5, 1, 1 / 30.0);
                Expect(loud.Skip(15).Max() > rest.Max() * 1.12, $"a loud voice makes it {loud.Max():0.0} large, at rest it is up to {rest.Max():0.0}");
                Expect(orb.Dots.Max(d => (d.At - middle).Length) < orb.Width / 2 - 0.5, "a dot leaves the disc behind it");
                For(0.7, 0, 1 / 30.0);
                Expect(For(1, 0).Max() < rest.Max() * 1.02, "it stays large after the voice");

                o.Draw(e, Deaf);
                Expect(Small(o) == orb && orb.Face == Face.Wrong && Says(o.Bar).Single() == Deaf, "it does not say that it cannot hear");
                For(2, 1);
                at = orb.Dots.Select(d => d.At).ToArray();
                For(3, 1);
                Expect(orb.Dots.Zip(at).All(p => (p.First.At - p.Second).Length < 0.001), "it moves though it hears nothing");
                Lay(o, (false, true), Screens[1]);
                foreach (var face in new[] { Face.Hears, Face.Wrong })
                    Expect(Dots(orb, face).Count(c => Contrast(c, Color.FromRgb(0x02, 0x0F, 0x15)) >= 3 && c.R > c.B * 1.3) > 10 == (face == Face.Wrong), face + " has the wrong light");
            });
        });

        await on.Story("the small sphere in every state, as large as it is and four times as large", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                var e = owner.Rig.Engine;
                var shown = new List<(string, BitmapSource)>();
                void Take(string name, string status, double heard, double seconds)
                {
                    var o = new Overlay();
                    o.Stage.Say("It is three.", Face.Did, false);
                    var up = o.Draw(e, status);
                    var orb = Small(o);
                    Expect(orb.Dots.Count >= 40, "too few dots for a sphere");
                    foreach (var paper in new[] { Brushes.Black, Brushes.White })
                    {
                        for (var t = 0.0; t < seconds; t += 1 / 30.0) orb.Move(t, null, heard);
                        // The largest screen of the owner, seen through a glass.
                        shown.Add((name, Picture(o, up, (3840, 2160, 4), Page(paper), 1, crop: true)));
                        for (var t = 0.0; t < seconds; t += 1 / 30.0) orb.Move(t, null, heard);
                    }
                    Stand(name, o, up, Screens[0]);
                    Write(Picture(o, up, Screens[0], Wallpaper(), 1, crop: true), Path.Combine(pictures, $"idle-{name.Replace(" ", "-")}.png"));
                }
                Take("breathing out", "Listening", 0, 3.4);
                Take("breathing in", "Listening", 0, 1.2);
                Take("a quiet voice", "Listening", 0.45, 2);
                Take("a loud voice", "Listening", 1, 2);
                Take("called by its name", "Yes?", 0, 2);
                Take("it cannot hear", "No microphone", 0, 2);
                Look.Motion = () => false;
                Take("without movement", "Listening", 1, 2);
                foreach (var (theme, theirs) in new[] { ("Desert", "#FFFAEF #3D3D3D #1C5E75 #903909"), ("Night sky", "#000000 #FFFFFF #8080FF #D6B4FD") })
                {
                    var own = new[] { "Window", "WindowText", "HotTrack", "Highlight" }.Zip(theirs.Split(' ').Select(System.Drawing.ColorTranslator.FromHtml)).ToDictionary(p => p.First, p => p.Second);
                    (Look.Contrast, Look.Theirs) = (() => true, name => own[name]);
                    Look.Reread();
                    Take(theme, "Listening", 0, 2);
                    Take(theme + ", it cannot hear", "No microphone", 0, 2);
                }
                Contact(shown, Path.Combine(pictures, "idle.png"), 2);
            });
        });

        await on.Story("the small sphere takes under one percent of one core, and nothing wakes up when it is hidden, when it cannot hear or when nothing may move", () => DesktopChecks.OutOfSight(() =>
        {
            NewLook("dark");
            Look.Motion = () => true;
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            var engine = new Engine(new Settings(), new FakeDesk(new FakeWindow("Notepad", "notepad.exe")), _ => new ScriptedBrain(_ => "done").Brains());
            var o = new Overlay { Announce = _ => { } };
            var frame = new DispatcherFrame();
            Exception? failed = null;
            var told = new List<string>();
            ui.BeginInvoke(async () =>
            {
                try
                {
                    var timer = (DispatcherTimer)typeof(Overlay).GetField("frames", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(o)!;
                    var ticks = 0;
                    timer.Tick += (_, _) => ticks++;
                    bool Shown() => Native.IsWindowVisible(new WindowInteropHelper(o.Bar).Handle);
                    // What all threads of this program had of a processor, WPF's own among them, in percent of one core. In cycles, for the usual clock counts
                    // only in steps of 16 ms, and most pictures are over before that.
                    static ulong Cycles() { QueryProcessCycleTime(Process.GetCurrentProcess().Handle, out var c); return c; }
                    var (busy, from) = (Stopwatch.StartNew(), 0ul);
                    QueryThreadCycleTime(GetCurrentThread(), out from);
                    while (busy.ElapsedMilliseconds < 300) { }
                    QueryThreadCycleTime(GetCurrentThread(), out var to);
                    var core = (to - from) / busy.Elapsed.TotalSeconds;
                    async Task<(double Percent, double Ticks)> Costs(double seconds)
                    {
                        ticks = 0;
                        var (before, clock) = (Cycles(), Stopwatch.StartNew());
                        await Task.Delay(TimeSpan.FromSeconds(seconds));
                        return ((Cycles() - before) / core / clock.Elapsed.TotalSeconds * 100, ticks / clock.Elapsed.TotalSeconds);
                    }
                    async Task<(double Percent, double Ticks)> Usual(int runs, double seconds)
                    {
                        var all = new List<(double Percent, double Ticks)>();
                        for (var i = 0; i < runs; i++) all.Add(await Costs(seconds));
                        return all.OrderBy(a => a.Percent).ElementAt(runs / 2);
                    }
                    void Say(string what, (double Percent, double Ticks) cost) => told.Add(FormattableString.Invariant($"{what}: {cost.Percent:0.00} % of one core, {cost.Ticks:0.0} pictures a second"));
                    await engine.StartAsync();
                    o.Show(engine, "Listening");
                    await Task.Delay(1500);
                    Expect(Shown() && timer.IsEnabled, "it stands still, or does not show");
                    o.Show(engine, null);
                    await Task.Delay(1000);
                    Expect(!Shown() && !timer.IsEnabled, "nothing listens, and it still shows or wakes up");
                    var nothing = await Usual(5, 4);
                    Say("hidden", nothing);
                    o.Show(engine, "Listening");
                    await Task.Delay(1500);
                    var idle = await Usual(5, 4);
                    Say("at rest", idle);
                    var sound = Enumerable.Range(0, 1600).Select(i => (float)Math.Sin(i * 0.09) * 0.2f).ToArray();
                    o.Hears(sound);
                    var hears = await Usual(3, 4);
                    Say("while a voice sounds", hears);
                    o.Hears(new float[1600]);
                    await Task.Delay(1500);
                    Expect((await Costs(1)).Ticks < 13, "after the voice it goes on as fast as with it");
                    o.Show(engine, Deaf);
                    await Task.Delay(1500);
                    Expect(Shown() && !timer.IsEnabled, "it cannot hear, and still wakes up");
                    o.Show(engine, "Listening");
                    await Task.Delay(300);
                    Expect(timer.IsEnabled, "it hears again, and stands still");
                    Look.Motion = () => false;
                    await Task.Delay(500);
                    Expect(Shown() && !timer.IsEnabled, "nothing may move, and it still wakes up");
                    File.WriteAllLines(Path.Combine(pictures, "idle-cost.txt"), told.Prepend($"{DateTime.Now:g}, median of 5, 5 and 3 runs of 4 s, all threads of the program, on a desktop nobody sees (without the part of Windows itself that puts windows together)"));
                    Expect(nothing.Ticks == 0, "hidden, and it makes pictures");
                    Expect(idle.Percent - nothing.Percent < 1, string.Join("; ", told));
                }
                catch (Exception e) { failed = e; }
                finally { frame.Continue = false; }
            });
            Dispatcher.PushFrame(frame);
            engine.Shutdown(); o.Stage.Close(); o.Bar.Close(); ui.InvokeShutdown();
            foreach (var line in told) Console.WriteLine("     " + line);
            if (failed is not null) throw new Unexpected(failed is Unexpected ? failed.Message : failed.ToString());
        }, wpf: true));
    }
}
