using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>The greeting at the start. No sound comes out, and all windows stand on a desktop that nobody sees.</summary>
        internal sealed class Greeting : ICheck
        {
            public string Name => "hello";
            private const double Step = 1 / 60.0, Lasts = 0.8;

            /// <summary>As a voice is: a loud syllable, a gap, a loud one.</summary>
            private static byte[] Wav(double seconds = Lasts) => NaturalVoice.Wav(Enumerable.Range(0, (int)(24000 * seconds)).Select(i => (i / 24000.0 % 0.45 < 0.33 ? 0.4f : 0.01f) * (i % 100 < 50 ? 1 : -1)).ToArray(), 24000);

            public async Task Run(Headless on, string folder)
            {
                await on.Story("its course: the dots come from far out, it beats with the first syllable, swells with the voice, and ends as the small sphere in its place, in 3 to 4 seconds", () => Drawn(() =>
                {
                    var (h, all) = Film(Wav());
                    var place = new Point(High / 2, High * Hello.Middle);
                    double Reach(Picture p) => p.Dots.Where(d => d.Light > 0.3).Select(d => (d.At - place).Length).DefaultIfEmpty().Max();
                    Picture At(double t) => all.MinBy(p => Math.Abs(p.At - t))!;
                    Expect(all[^1].At is > 3 and < 4, $"it lasts {all[^1].At:0.00} s");
                    var rest = Reach(At(h.Left - 0.05));
                    Expect(rest * 2 / 1440 is > 0.57 and < 0.63, $"it is {rest * 2 / 1440:0.00} of the screen high");
                    Expect(Reach(At(0.4)) > rest * 1.35 && Math.Abs(Reach(At(h.Beat - 0.03)) / rest - 0.92) < 0.03, $"the dots stand {Reach(At(0.4)) / rest:0.00} out at first and {Reach(At(h.Beat - 0.03)) / rest:0.00} when it draws its breath");
                    // The first loud step of the voice is heard 0.1 s after it was asked for.
                    Expect(Math.Abs(h.Beat - (Hello.Gathers - Hello.Ahead + 0.1)) < 0.05, $"the beat is at {h.Beat:0.00}, the first syllable at {Hello.Gathers - Hello.Ahead + 0.1:0.00}");
                    Expect(Reach(At(h.Beat + 0.14)) > rest * 1.12, $"the beat reaches {Reach(At(h.Beat + 0.14)) / rest:0.00}");
                    // Same time, same everything, but the voice is silent there.
                    var (_, still) = Film(Wav(), loud: false);
                    double Round(List<Picture> of, double t) => of.MinBy(p => Math.Abs(p.At - t))!.Dots.Where(d => d.Light > 0.3).Select(d => (d.At - place).Length).Max();
                    Expect(Round(all, h.Beat + 0.7) > Round(still, h.Beat + 0.7) * 1.08, "it does not swell with the voice");
                    for (int i = 1; i < all.Count; i++)
                        Expect(all[i].Dots.Zip(all[i - 1].Dots).Where(p => p.First.Light > 0.3 && p.Second.Light > 0.3).Select(p => (p.First.At - p.Second.At).Length).DefaultIfEmpty().Max() < High * 0.09, $"a dot jumps at {all[i].At:0.00} s");
                    var end = all[^1].Dots.Where(d => d.Light > 0.3).ToList();
                    var o = new Overlay(); o.Stage.Say("x", Face.Did, false); o.Bar.Say(null, Face.Works, [], "Listening", false);
                    var bar = (FrameworkElement)o.Bar.Content;
                    var (bx, by, bw, bh) = o.Bar.Fit(new Native.RECT { Right = 2560, Bottom = (int)High }, 1);
                    bar.Measure(new(bw, bh)); bar.Arrange(new(0, 0, bw, bh)); bar.UpdateLayout();
                    var small = o.Bar.Open.TransformToAncestor(bar).Transform(new Point(o.Bar.Open.Width / 2, o.Bar.Open.Width / 2)) + new Vector(bx - (2560 - High) / 2, by);
                    var mine = new Point((end.Min(d => d.At.X) + end.Max(d => d.At.X)) / 2, (end.Min(d => d.At.Y) + end.Max(d => d.At.Y)) / 2);
                    Expect((mine - small).Length < 2.5 && end.Count is >= 30 and < 90 && end.Max(d => (d.At - small).Length) is > 9 and < 15, $"it ends at {mine} with {end.Count} dots, and the small one is at {small}");
                }));

                await on.Story("the words are written with the voice and all there when it ends; without a voice, or when it is too late, it goes on all the same", () => Drawn(() =>
                {
                    var (h, all) = Film(Wav());
                    Expect(all.First(p => p.At > h.Beat + 0.25).Written is > 0 and < 9 && all.First(p => p.At > h.Beat + Lasts + 0.12).Written == Hello.Says.Length && all.Last(p => p.At < h.Beat).Written == 0, "the words do not come with the voice");
                    foreach (var (name, sound) in new (string, Func<double, Hello.Sound>)[] { ("silent", _ => Hello.Sound.None), ("never ready", _ => Hello.Sound.Waits), ("it broke at once", t => t < 1 ? Hello.Sound.Waits : Hello.Sound.Over) })
                    {
                        var (quiet, pictures) = Film(null, of: sound);
                        Expect(pictures[^1].At < 4.4 && quiet.Beat < Hello.Gathers + Hello.Waits + 0.05, $"{name}: it lasts {pictures[^1].At:0.00} s, beat at {quiet.Beat:0.00}");
                        Expect(pictures.Any(p => p.Written == Hello.Says.Length) && pictures.Count(p => p.Written == Hello.Says.Length && p.At < quiet.Left) > 0.35 / Step, name + ": nobody can read the words");
                    }
                }));

                await on.Story("without movement it is a still picture with all the words, and in a contrast theme it has only the colours of that theme", () => Drawn(() =>
                {
                    Look.Motion = () => false;
                    var (h, all) = Film(Wav());
                    Expect(all.All(p => p.Dots.SequenceEqual(all[0].Dots)) && all[0].Dots.Count(d => d.Light > 0.3) > 400, "it moves");
                    Expect(all[^1].At is > 2 and < 4 && all.First(p => p.At > h.Beat + 0.05).Written == Hello.Says.Length, $"it stands {all[^1].At:0.0} s");
                    var own = new[] { "Window", "WindowText", "HotTrack", "Highlight" }.Zip("#FFFAEF #3D3D3D #1C5E75 #903909".Split(' ').Select(System.Drawing.ColorTranslator.FromHtml)).ToDictionary(p => p.First, p => p.Second);
                    (Look.Contrast, Look.Theirs) = (() => true, name => own[name]);
                    Look.Reread();
                    var plain = new Hello(); plain.Fit(new Native.RECT { Right = 2560, Bottom = (int)High }, 1);
                    plain.Next(2, Hello.Sound.None, 0, null);
                    var root = (FrameworkElement)plain.Content; root.Measure(new(High, High)); root.Arrange(new(0, 0, High, High)); root.UpdateLayout();
                    var found = new HashSet<Color>();
                    Collect(VisualTreeHelper.GetDrawing(plain.Orb));
                    // Every sphere has its colours in steps of four.
                    Same(["#FF3C3C3C"], found.Select(c => c.ToString()), "colours of the dots");
                    void Collect(Drawing d) { if (d is DrawingGroup g) foreach (var part in g.Children) Collect(part); else if (d is GeometryDrawing { Brush: SolidColorBrush b }) found.Add(b.Color); }
                }));

                await on.Story("the kept greeting: made with the first sentence of the human voice, never made twice, and a damaged or endless one is not played", async () =>
                {
                    Expect(Hello.Kept("warm-woman") is null, "there is one already");
                    using (var program = new VoiceChecks.Stand())
                    using (var human = new HumanVoice(program.At, () => throw new InvalidOperationException("it sounds")))
                    {
                        human.Use(HumanVoice.Default);
                        for (var clock = Stopwatch.StartNew(); !human.Ready; await Task.Delay(20)) Expect(clock.Elapsed.TotalSeconds < 10, "the human voice is not ready");
                    }
                    var kept = Hello.Kept(HumanVoice.Default);
                    Expect(kept is not null && WindowsSpeaker.Seconds(kept) is > 0.4 and < 0.7 && WindowsSpeaker.Waves(kept).Max() == 1, $"kept: {(kept is null ? "nothing" : WindowsSpeaker.Seconds(kept) + " s")}");
                    // As loud as it was made: 3000 of 32768, no louder.
                    Expect(MemoryMarshal.Cast<byte, short>(kept.AsSpan(44)).ToArray().Max() is >= 2998 and <= 3000, "it is not as loud as the voice made it");
                    var file = Path.Combine(Settings.LocalFolder, "hello", "warm-woman.wav");
                    var was = File.ReadAllBytes(file);
                    Hello.Keep(HumanVoice.Default, Wav());
                    Expect(File.ReadAllBytes(file).SequenceEqual(was), "it is written anew");
                    Hello.Keep("calm-man", Wav(9)); Hello.Keep("calm-man", Wav(0.1));
                    Expect(Hello.Kept("calm-man") is null, "one without an end is kept");
                    foreach (var broken in new[] { new byte[2000], was[..500], [.. was[..28], 0, 0, 0, 0, .. was[32..]] })
                    {
                        File.WriteAllBytes(file, broken);
                        Expect(Hello.Kept(HumanVoice.Default) is null && !File.Exists(file), "a damaged one is played, or stays");
                    }
                });

                await on.Story("at the start of the app: it stands over the middle, lets every click through and takes no keyboard, speaks as Onyx, the ear does not take it for the owner, and all of it goes", () => App(async (app, played) =>
                {
                    var (main, heard) = (app.Main, new List<(bool, string)>());
                    app.HandsFree();
                    // With a headset nothing makes the ear deaf while it speaks.
                    Put(Get(main, "other")!, "now", new Sounds(false, false, false));
                    await Task.Delay(100);
                    Expect(app.Overlay.Bar.Open.IsVisible, "the small sphere is not there before it");
                    var gone = await Greeted(app, played, async h =>
                    {
                        var hwnd = new WindowInteropHelper(h).Handle;
                        var style = (long)Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
                        const long through = 0x20 | 0x80000 | 0x8000000 | 0x80;
                        Expect(Native.IsWindowVisible(hwnd) && (style & through) == through && Native.GetForegroundWindow() != hwnd && !h.IsActive, $"it takes clicks or the keyboard: {style:X}");
                        var at = Native.Rect(hwnd); var (work, _) = Overlay.AreaOn(Native.MonitorFromPoint(default, Native.MONITOR_DEFAULTTOPRIMARY));
                        Expect(at.Bottom - at.Top == work.Bottom - work.Top && at.Right - at.Left <= at.Bottom - at.Top + 1 && Math.Abs(at.Left + at.Right - work.Left - work.Right) <= 2, "it does not stand in the middle, or its window is larger than what is drawn");
                        await app.Until(() => main.Speaking == (true, Hello.Says), "it does not speak as Onyx speaks");
                        Expect(!app.Overlay.Bar.Open.IsVisible || app.Overlay.Bar.Glass.Opacity < 0.1, "the small sphere is there twice");
                        await app.Say("hey master");
                    });
                    await app.Until(() => app.Overlay.Bar.Open.IsVisible, "the small sphere does not come back");
                    Expect(played.Count == 1 && played[0].SequenceEqual(Wav()) && main.Speaking == (false, Hello.Says), $"{played.Count} sounds");
                    await app.Play(1, 0.0008f);
                    Expect(app.Brain.Turns.Count == 0 && !app.Engine.Running, "its own words became a request: " + string.Join(" | ", app.Brain.Turns.Select(t => t.Request)));
                    await Task.Delay(300);
                    for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Task.Delay(50); }
                    Expect(!gone.IsAlive, "its window is not freed");
                    await app.Say("what is the weather today");
                    await app.Until(() => app.Brain.Turns.Count == 1, "it does not hear after it");
                }));

                foreach (var (name, act) in new (string, Action<App>)[] { ("a request", a => a.Engine.Handle("what is the weather today")), ("the talk key", a => { Call(a.Main, "Hush", "the talk key"); Put(a.Main, "talkTimer", new System.Windows.Threading.DispatcherTimer()); }), ("a click", a => ((Action<bool, long>)Get(Get(a.Main, "hooks")!, "Touched")!)(false, 0)) })
                    await on.Story($"{name} ends it at once, its voice too", async () =>
                    {
                        // The very first request of a program holds the UI thread for 150 ms, greeting or not: it is shown, and the second is judged.
                        foreach (var first in new[] { true, false }) await App(async (app, played) =>
                        {
                            // Only the event of it: a real one would hook the owner's keyboard.
                            Put(app.Main, "hooks", RuntimeHelpers.GetUninitializedObject(typeof(Hooks)));
                            try
                            {
                                var ended = 0L;
                                await Greeted(app, played, async h =>
                                {
                                    await app.Until(() => app.Main.Speaking.Now, "it does not speak");
                                    await Task.Delay(100);
                                    var clock = Stopwatch.StartNew();
                                    act(app);
                                    var took = clock.ElapsedMilliseconds;
                                    await app.Until(() => Get(app.Main, "hello") is null && app.Main.Speaking != (true, Hello.Says), "it goes on");
                                    ended = clock.ElapsedMilliseconds;
                                    await app.Until(() => !h.IsVisible, "it stays");
                                    on.Note($"{name}{(first ? ", the first of this program" : "")}: silent and on its way out after {ended} ms, gone after {clock.ElapsedMilliseconds} ms ({took} ms are the act itself)");
                                });
                                Expect(first || ended < 150, $"it took {ended} ms");
                                if (name == "a request") await app.Until(() => app.Middle == "It is 18 degrees.", "the request has no answer");
                            }
                            finally { Put(app.Main, "hooks", null); Put(app.Main, "talkTimer", null); }
                        });
                    });

                await on.Story("no greeting when it is switched off or an app fills the screen, and a silent one in a call, with the voice off, and when Onyx was started a moment ago", () => App(async (app, played) =>
                {
                    async Task Try(string name, bool shows, bool sounds)
                    {
                        played.Clear();
                        Call(app.Main, "Greet");
                        Expect(Get(app.Main, "hello") is Hello == shows, name + (shows ? ": nothing shows" : ": it shows"));
                        await app.Until(() => Get(app.Main, "hello") is null, name + ": it does not end", 9);
                        Expect(played.Count == (sounds ? 1 : 0), $"{name}: {played.Count} sounds");
                    }
                    var mark = Path.Combine(Settings.LocalFolder, "hello", "started");
                    void Long() { if (File.Exists(mark)) File.SetLastWriteTimeUtc(mark, DateTime.UtcNow.AddMinutes(-3)); }
                    app.Settings.Greets = false; await Try("switched off", false, false); app.Settings.Greets = true;
                    Long(); Hello.Covered = () => true; await Try("a full screen", false, false); Hello.Covered = () => false;
                    Long(); OtherSound.Busy = _ => true; await Try("a call", true, false); OtherSound.Busy = _ => false;
                    Long(); app.Settings.Speak = false; await Try("the voice is off", true, false); app.Settings.Speak = true;
                    await Try("again after a moment", true, false);
                    Long(); await Try("later", true, true);
                    Expect(new Settings().Greets, "it is off at first");
                    app.Settings.Greets = false; app.Settings.Save();
                    Expect(!Settings.Load().Greets, "the switch is not kept");
                }));

                await on.Story("it costs less than 6 ms a picture, holds nothing up when it starts, and a request in the middle of it is as fast as without it", async () =>
                {
                    var asks = new List<double>[] { new(), new() };
                    for (int n = 0; n < 6; n++)
                        await App(async (app, _) =>
                        {
                            if (n % 2 == 1) { Call(app.Main, "Greet"); await Task.Delay(700); Expect(Get(app.Main, "hello") is not null, "no greeting"); }
                            else await Task.Delay(700);
                            var clock = Stopwatch.StartNew();
                            app.Engine.Handle("what is the weather today");
                            while (app.Brain.Turns.Count == 0) { Expect(clock.Elapsed.TotalSeconds < 5, "no request"); await Task.Delay(1); }
                            asks[n % 2].Add(clock.Elapsed.TotalMilliseconds);
                            await app.Until(() => app.Middle == "It is 18 degrees.", "no answer");
                        });
                    await App(async (app, _) =>
                    {
                        var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                        var (works, gaps, began, last, held) = (new List<double>(), new List<double>(), 0L, 0L, 0.0);
                        double since = 0;
                        ui.Hooks.OperationStarted += (_, _) => began = Stopwatch.GetTimestamp();
                        ui.Hooks.OperationCompleted += (_, _) => { var ms = Stopwatch.GetElapsedTime(began).TotalMilliseconds; since += ms; held = Math.Max(held, ms); };
                        void Tick(object? sender, EventArgs e)
                        {
                            if (last != 0) { gaps.Add(Stopwatch.GetElapsedTime(last).TotalMilliseconds); works.Add(since); }
                            (last, since) = (Stopwatch.GetTimestamp(), 0);
                        }
                        await Task.Delay(300);
                        var (memory, processor) = (GC.GetTotalMemory(true), Process.GetCurrentProcess().TotalProcessorTime);
                        held = 0;
                        var clock = Stopwatch.StartNew();
                        Call(app.Main, "Greet");
                        var start = clock.Elapsed.TotalMilliseconds;
                        CompositionTarget.Rendering += Tick;
                        await app.Until(() => Get(app.Main, "hello") is null, "it does not end", 9);
                        CompositionTarget.Rendering -= Tick;
                        var used = (Process.GetCurrentProcess().TotalProcessorTime - processor).TotalMilliseconds / gaps.Count;
                        await Task.Delay(1200);
                        double Of(List<double> all, double part) => all.Order().ElementAt((int)(part * (all.Count - 1)));
                        var after = (GC.GetTotalMemory(true) - memory) / 1024;
                        on.Note($"{gaps.Count} pictures; from one to the next {Of(gaps, 0.5):0.0} ms, p95 {Of(gaps, 0.95):0.0}, most {gaps.Max():0.0}; UI thread {Of(works, 0.5):0.0} ms, p95 {Of(works, 0.95):0.0}, most {works.Max():0.0}; all processors {used:0.0} ms a picture");
                        on.Note($"starting it takes {start:0} ms of the UI thread, the longest piece of work after it {held:0} ms; {after} KB more memory held after it; a request: {string.Join(", ", asks[0].Select(a => $"{a:0}"))} ms without it, {string.Join(", ", asks[1].Select(a => $"{a:0}"))} ms in the middle of it");
                        Expect(Of(works, 0.5) < 6 && Of(works, 0.95) < 6, "a picture takes too long");
                        Expect(start < 100, "it holds the start up");
                        Expect(asks[1].Order().ElementAt(1) < asks[0].Order().ElementAt(1) + 50, "it holds a request up");
                    });
                });
            }

            /// <summary>Runs the greeting, and looks at it on the way.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            private static async Task<WeakReference> Greeted(App app, List<byte[]> played, Func<Hello, Task> look)
            {
                Call(app.Main, "Greet");
                var h = (Hello?)Get(app.Main, "hello") ?? throw new Unexpected("no greeting");
                await look(h);
                await app.Until(() => Get(app.Main, "hello") is null, "it does not end");
                await app.Until(() => PresentationSource.FromVisual(h) is null, "its window stays");
                return new WeakReference(h);
            }

            /// <summary>The app with a voice that nobody hears and a greeting that was kept.</summary>
            private static Task App(Func<App, List<byte[]>, Task> story) => Wired(Weather(), async app =>
            {
                var (tools, busy, covered) = (HumanVoice.Tools, OtherSound.Busy, Hello.Covered);
                // No real voice program may start.
                HumanVoice.Tools = Path.Combine(Settings.LocalFolder, "no tools");
                (OtherSound.Busy, Hello.Covered) = (_ => false, () => false);
                try
                {
                    var mark = Path.Combine(Settings.LocalFolder, "hello", "started");
                    Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
                    File.Delete(mark);
                    File.Delete(Path.Combine(Settings.LocalFolder, "hello", "warm-woman.wav"));
                    Hello.Keep(HumanVoice.Default, Wav());
                    Call(app.Main, "StartVoice");
                    var played = new List<byte[]>();
                    Put(Get(app.Main, "speaker")!, "<Out>k__BackingField", (Func<byte[], bool>)(wav => { played.Add(wav); return true; }));
                    app.Settings.Speak = true;
                    await story(app, played);
                }
                finally { (HumanVoice.Tools, OtherSound.Busy, Hello.Covered) = (tools, busy, covered); }
            });

            // ---- drawn into memory -----------------------------------------------------------------------------------

            private const double High = 1392;
            private sealed record Picture(double At, Orb.Dot[] Dots, double Written);

            private static Task Drawn(Action story) => Task.Run(() =>
            {
                Exception? failed = null;
                var ui = new Thread(() => { NewLook("dark"); Look.Motion = () => true; try { story(); } catch (Exception e) { failed = e; } });
                ui.SetApartmentState(ApartmentState.STA); ui.Start(); ui.Join();
                if (failed is not null) throw failed;
            });

            /// <summary>On a screen of 2560 by 1440 with its taskbar, sixty pictures in a second.</summary>
            private static (Hello, List<Picture>) Film(byte[]? wav, bool loud = true, Func<double, Hello.Sound>? of = null)
            {
                var h = new Hello(); var root = (FrameworkElement)h.Content;
                var (_, _, w, high) = h.Fit(new Native.RECT { Right = 2560, Bottom = (int)High }, 1);
                var (waves, lasts, starts) = (wav is null ? [] : WindowsSpeaker.Waves(wav), wav is null ? 0 : WindowsSpeaker.Seconds(wav), Hello.Gathers - Hello.Ahead);
                var all = new List<Picture>();
                for (double t = 0; ; t += Step)
                {
                    var at = t - starts - 0.1;
                    var sound = of?.Invoke(t) ?? (t < starts ? Hello.Sound.Waits : at < lasts + 0.1 ? Hello.Sound.Plays : Hello.Sound.Over);
                    var step = (int)Math.Floor(at / WindowsSpeaker.StepSeconds);
                    var now = step >= 0 && step < waves.Length ? waves[step] : 0;
                    // Without its loudness, but for the first syllable.
                    var goes = h.Next(t, sound, loud || double.IsNaN(h.Beat) ? now : 0, sound == Hello.Sound.Plays ? Math.Clamp(at / lasts, 0, 1) : null);
                    root.Measure(new(w, high)); root.Arrange(new(0, 0, w, high)); root.UpdateLayout();
                    all.Add(new(t, h.Orb.Dots.ToArray(), double.IsNaN(h.Beat) ? 0 : ((Answer)Get(h, "answer")!).Written));
                    if (!goes) return (h, all);
                    Expect(t < 8, "it never ends");
                }
            }
        }
    }
}
