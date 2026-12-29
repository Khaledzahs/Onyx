using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>
        /// Not a check: how evenly the console really moves (--frames folder seconds wide high idle|speaking|transcribing|recording). It stands on the real desktop
        /// for that long, behind all other windows and without the keyboard, on a profile of its own, with no microphone, no sound and no AI.
        /// Two things are counted: the pictures that WPF makes, and those that Windows put on the screen for this window (Windows.Graphics.Capture).
        /// </summary>
        internal static int Frames(string folder, double seconds, double wide, double high, string what)
        {
            Settings.UseFolder(Path.Combine(folder, "profile"));
            Directory.CreateDirectory(folder);
            Exception? failed = null;
            var thread = new Thread(() => { try { Frame(folder, seconds, wide, high, what); } catch (Exception e) { failed = e; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start(); thread.Join();
            if (failed is not null) Console.WriteLine(failed);
            return failed is null ? 0 : 1;
        }

        private static void Frame(string folder, double seconds, double wide, double high, string what)
        {
            Input.Out = inputs => (uint)inputs.Length;
            NewLook("dark");
            Look.Motion = () => true;
            HearingChecks.PretendInstalled();
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            var settings = new Settings { OpenMic = true, Speak = false, Welcomed = true };
            settings.Save();
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
            var brain = Weather();
            var engine = new Engine(settings, desk, _ => brain.Brains());
            var main = Owner.Made(engine, settings, new Speech((_, _) => new Reads()));
            // Never shown: the middle of the screen is the owner's.
            var clock = Stopwatch.StartNew();
            var overlay = new Overlay { Announce = _ => { }, Loudness = () => 0.5 + 0.5 * Math.Sin(clock.Elapsed.TotalSeconds * 19) * Math.Sin(clock.Elapsed.TotalSeconds * 5.3) };
            Put(main, "overlay", overlay);
            var deck = new Deck(main) { ShowActivated = false, ShowInTaskbar = false, WindowState = WindowState.Normal, WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40, Width = wide, Height = high };
            Put(main, "deck", deck);
            engine.Changed += deck.Refresh;
            var frame = new DispatcherFrame();
            ui.BeginInvoke(async () =>
            {
                try
                {
                    await engine.StartAsync();
                    deck.SourceInitialized += (_, _) => Behind(deck);
                    deck.Show();
                    Behind(deck);
                    var feed = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                    var asked = 0;
                    feed.Tick += (_, _) =>
                    {
                        var t = clock.Elapsed.TotalSeconds;
                        if (what == "speaking") { if (!main.Speaking.Now) { main.Speaking = (true, "It is 18 degrees, and it stays dry until the evening."); deck.Refresh(); } }
                        if (what is "transcribing" or "recording" && t > asked * 1.5) { asked++; engine.Heard($"what is the weather number {asked}"); }
                    };
                    if (what == "recording") Recorded?.Invoke(main, folder);
                    feed.Start();
                    await Task.Delay(4000);
                    // The older console has a slower beat behind other windows. This gives it the one it has in front, without taking the keyboard from the owner.
                    if (Environment.GetEnvironmentVariable("FRAMES_FRONT") is not null && deck.GetType().GetField("beat", Any)?.GetValue(deck) is DispatcherTimer beat) beat.Interval = TimeSpan.FromMilliseconds(33);
                    var seen = new List<long>(); var made = new List<double>();
                    double lastMade = -1;
                    void Made(object? _, EventArgs e) { var at = ((RenderingEventArgs)e).RenderingTime.TotalMilliseconds; if (at != lastMade) made.Add(lastMade = at); }
                    using var screen = new Watched(new WindowInteropHelper(deck).Handle, at => { lock (seen) seen.Add(at); });
                    using var me = Process.GetCurrentProcess();
                    var (cpu, bytes) = (me.TotalProcessorTime, GC.GetTotalAllocatedBytes());
                    var watch = Stopwatch.StartNew();
                    var steps = new List<double>(); var cost = new List<double>();
                    if (deck.GetType().GetField("beat", Any)?.GetValue(deck) is { } pacer && pacer.GetType().GetFields(Any).FirstOrDefault(f => f.FieldType == typeof(Action<double>)) is { } calls)
                    {
                        var move = (Action<double>)calls.GetValue(pacer)!;
                        calls.SetValue(pacer, (Action<double>)(at => { steps.Add(clock.Elapsed.TotalMilliseconds); var t = Stopwatch.GetTimestamp(); move(at); cost.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds); }));
                    }
                    CompositionTarget.Rendering += Made;
                    await Task.Delay(TimeSpan.FromSeconds(seconds));
                    CompositionTarget.Rendering -= Made;
                    me.Refresh();
                    var ran = watch.Elapsed.TotalSeconds;
                    long[] all; lock (seen) all = seen.ToArray();
                    var dpi = VisualTreeHelper.GetDpi(deck).DpiScaleX;
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what} {wide}x{high} at {dpi:P0}, {ran:0} s | on the screen: {Line(all.Select(a => a / 10000.0).ToList(), ran)} | made by WPF: {Line(made, ran)} | processor {(me.TotalProcessorTime - cpu).TotalSeconds / ran * 100:0.0} % of one core, {me.WorkingSet64 / 1048576} MB, {(GC.GetTotalAllocatedBytes() - bytes) / 1048576.0 / ran:0.00} MB/s made"));
                    if (steps.Count > 1) Console.WriteLine($"moved by the pacer: {Line(steps, ran)}; each takes {cost.Order().ElementAt(cost.Count / 2):0.00} ms, p95 {cost.Order().ElementAt((int)(cost.Count * 0.95)):0.00} ms");
                    feed.Stop();
                }
                catch (Exception e) { Console.WriteLine(e); }
                finally { Stopped?.Invoke(); deck.Close(); engine.Shutdown(); frame.Continue = false; }
            });
            Dispatcher.PushFrame(frame);
            ui.InvokeShutdown();
        }
        /// <summary>Set by the checks of the test recorder, which the older builds that this is compared with do not have.</summary>
        internal static Action<Main, string>? Recorded; internal static Action? Stopped;

        private static void Behind(Window w) => SetWindowPos(new WindowInteropHelper(w).Handle, 1, 0, 0, 0, 0, 0x0013);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int wide, int high, uint flags);

        private static string Line(List<double> at, double seconds)
        {
            var gaps = at.Zip(at.Skip(1), (a, b) => b - a).Order().ToList();
            if (gaps.Count < 2) return $"{at.Count} pictures";
            double Of(double share) => gaps[(int)Math.Min(gaps.Count - 1, gaps.Count * share)];
            return string.Create(CultureInfo.InvariantCulture, $"{at.Count / seconds:0.0} fps, median {Of(0.5):0.0}, p95 {Of(0.95):0.0}, p99 {Of(0.99):0.0}, longest {gaps[^1]:0} ms, {gaps.Count(g => g > 50)} over 50 ms");
        }

        /// <summary>Tells when Windows put a new picture of a window on the screen. It keeps none of them.</summary>
        private sealed class Watched : IDisposable
        {
            private readonly Direct3D11CaptureFramePool pool; private readonly GraphicsCaptureSession session;
            public Watched(nint window, Action<long> each)
            {
                Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out var made, out _, out _));
                var dxgi = Guid.Parse("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(made, in dxgi, out var plain));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(plain, out var device));
                const string Name = "Windows.Graphics.Capture.GraphicsCaptureItem";
                Marshal.ThrowExceptionForHR(WindowsCreateString(Name, Name.Length, out var text));
                var (interop, item) = (Guid.Parse("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), Guid.Parse("79C3F95B-31F7-4EC2-A464-632EF5D30760"));
                Marshal.ThrowExceptionForHR(RoGetActivationFactory(text, in interop, out var factory));
                Marshal.ThrowExceptionForHR(((ICaptureInterop)Marshal.GetObjectForIUnknown(factory)).CreateForWindow(window, in item, out var it));
                var of = GraphicsCaptureItem.FromAbi(it);
                pool = Direct3D11CaptureFramePool.CreateFreeThreaded(WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(device), DirectXPixelFormat.B8G8R8A8UIntNormalized, 4, of.Size);
                pool.FrameArrived += (p, _) => { using var f = p.TryGetNextFrame(); if (f is not null) each(f.SystemRelativeTime.Ticks); };
                session = pool.CreateCaptureSession(of);
                Tell("F2CDD966-22AE-5EA1-9596-3A289344C3BE", 0);         // no yellow frame round it
                Tell("67C0EA62-1F85-5061-925A-239BE0AC09CB", 10_000);    // as often as every millisecond, not 60 times a second
                session.StartCapture();
            }

            /// <summary>The second method of a newer face of the session. An older Windows has none.</summary>
            private unsafe void Tell(string face, long value)
            {
                var id = Guid.Parse(face);
                if (Marshal.QueryInterface(((WinRT.IWinRTObject)session).NativeObject.ThisPtr, in id, out var p) != 0) return;
                var put = (*(nint**)p)[7];
                _ = value == 0 ? ((delegate* unmanaged<nint, byte, int>)put)(p, 0) : ((delegate* unmanaged<nint, long, int>)put)(p, value);
                Marshal.Release(p);
            }
            public void Dispose() { session.Dispose(); pool.Dispose(); }

            [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface ICaptureInterop { [PreserveSig] int CreateForWindow(nint window, in Guid id, out nint item); }
            [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(nint adapter, int kind, nint software, uint flags, nint levels, uint many, uint sdk, out nint device, out int level, out nint context);
            [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);
            [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint made);
            [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, in Guid id, out nint factory);
        }
    }
}
