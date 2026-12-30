using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NAudio.CoreAudioApi;
using Path = System.IO.Path;

namespace Onyx.App;

/// <summary>
/// The greeting at the start: a large sphere in the middle of the main screen. Its dots come from far out, it draws its breath, and with the first
/// syllable of "Hey, master." it beats once. It speaks, the words stand under it, and then it goes down to where the small one lives. It never takes
/// the keyboard or a click, and whatever the owner does ends it.
/// </summary>
internal sealed class Hello : Sheet
{
    internal const string Says = "Hey, master.";
    /// <summary>In seconds: how long the dots come, how much before that the voice is asked for (Windows needs a moment), and how long the beat waits for it at most.</summary>
    internal const double Gathers = 1.2, Ahead = 0.12, Waits = 0.6;
    /// <summary>In seconds: from the beat until all is read when nobody speaks, how long at least after it when somebody does, how long it stays after its last word, and how long it goes down.</summary>
    internal const double Reads = 1.5, Least = 0.8, Holds = 0.35, Goes = 0.7;
    /// <summary>In parts of the height it has: its radius, and how far from above its middle is. 0.31 of the room above the taskbar is 60 % of the screen across.</summary>
    internal const double Share = 0.31, Middle = 0.46;
    /// <summary>So many dots stand as close as those of the sphere that answers, and still apart.</summary>
    private const int Many = 1100;
    /// <summary>The words are as many times as large as those of an answer.</summary>
    private const double Large = 2.1;
    /// <summary>Started again so soon, after a crash or by hand, it says nothing.</summary>
    internal static readonly TimeSpan Again = TimeSpan.FromMinutes(2);

    /// <summary>What becomes of its voice.</summary>
    internal enum Sound { Waits, Plays, Over, None }

    public override Orb Orb { get; } = new(100, many: Many);
    private readonly Rectangle ground = new() { Opacity = 0 };
    private readonly Answer answer = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private double high;
    private double beat = double.NaN, goes = double.NaN;

    public Hello() : base(VerticalAlignment.Stretch)
    {
        Glass.Margin = new Thickness(0);
        Glass.HorizontalAlignment = HorizontalAlignment.Stretch;
        foreach (var part in new UIElement[] { ground, Orb, answer }) Glass.Children.Add(part);
        answer.Words.FontSize = 20; answer.Words.LineHeight = 29;
        Dress();
    }

    internal override void Dress()
    {
        base.Dress(); answer?.Dress();
        if (ground is null) return;
        // The nearest of the sphere's own ground, but its edge is so soft that nobody sees where it ends.
        var of = Look.Plain ? ((SolidColorBrush)Look.Shade("Panel")).Color : Color.FromRgb(0x02, 0x0F, 0x15);
        Color At(double much) => Color.FromArgb((byte)(much * 240), of.R, of.G, of.B);
        var reach = 0.5 / Share;
        // Its middle is the sphere's, and it ends at the edges of the window.
        ground.Fill = new RadialGradientBrush(new GradientStopCollection { new(At(1), 1.12 / reach), new(At(0.9), 1.24 / reach), new(At(0.5), 1.4 / reach), new(At(0.14), 1.53 / reach), new(At(0), 1) });
    }

    /// <summary>A square as high as the room above the taskbar, and as wide: no larger than what is drawn.</summary>
    protected override Rect Spot(double width, double height) => new((width - high) / 2, height - high, high, high);

    protected override bool Set(double width, double height, double zoom)
    {
        high = Math.Min(width, height);
        Orb.Width = Orb.Height = high;
        ground.Width = ground.Height = high;
        ground.RenderTransformOrigin = new Point(0.5, 0.5);
        ground.RenderTransform = new MatrixTransform(1, 0, 0, 1, 0, high * (Middle - 0.5));
        answer.LayoutTransform = new ScaleTransform(Large * zoom, Large * zoom);
        answer.Margin = new Thickness(0, high * (Middle + Share * 1.17), 0, 0);
        return true;
    }

    // ---- its course ------------------------------------------------------------------------------------------------

    /// <summary>When it beat. NaN: not yet.</summary>
    internal double Beat => beat;
    /// <summary>When it began to go down.</summary>
    internal double Left => goes;

    /// <summary>The next picture.</summary>
    /// <param name="t">Seconds since its first one.</param>
    /// <param name="loud"><see cref="WindowsSpeaker.Loudness"/>.</param>
    /// <param name="told"><see cref="WindowsSpeaker.Told"/>.</param>
    /// <returns>False: it is over.</returns>
    internal bool Next(double t, Sound sound, double loud, double? told)
    {
        // The first syllable, or none comes.
        if (double.IsNaN(beat) && t >= Gathers - 0.05 && (sound == Sound.Plays && loud > 0.12 || sound is Sound.Over or Sound.None || t > Gathers + Waits))
        {
            beat = t;
            answer.Say(Says, heard: false, hearing: false, wrong: false, over: false);
            answer.Words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var wide = Math.Ceiling(answer.Words.DesiredSize.Width - 2 * Answer.Across) + 1;
            answer.Words.Width = wide;
            answer.Placed(new Size(wide, answer.Words.LineHeight), wide);
        }
        // It beat without a voice, so none comes any more.
        if (sound == Sound.Waits && !double.IsNaN(beat)) sound = Sound.None;
        if (double.IsNaN(goes) && !double.IsNaN(beat) && sound is Sound.Over or Sound.None && t >= beat + (sound == Sound.None ? Reads : Least)) goes = t + Holds;
        if (!Look.Motion())
        {
            ground.Opacity = 1;
            Orb.Enter(new(new(high / 2, high * Middle), high * Share, 1, double.NaN, 0, 0.5 / Share), t, null);
            return double.IsNaN(goes) || t < goes;
        }
        var down = double.IsNaN(goes) ? 0 : Math.Clamp((t - goes) / Goes, 0, 1);
        // Slowly at first, and it comes to rest.
        var way = down * down * down * (down * (6 * down - 15) + 10);
        var (up, small) = Bar.Waits;
        var from = high * Share;
        var (middle, radius) = (high * Middle + (high - up - high * Middle) * way, from * Math.Pow(small / from, way));
        // The dark goes with the sphere, and turns into the round ground of the small one.
        ground.Opacity = Soft(t / 0.4) * (1 - Soft((down - 0.7) / 0.3));
        ground.RenderTransform = new MatrixTransform(radius / from, 0, 0, radius / from, 0, middle - high / 2);
        answer.Opacity = double.IsNaN(goes) ? 1 : 1 - Soft((t - goes + 0.12) / 0.2);
        if (!double.IsNaN(beat)) answer.Move(t, sound == Sound.Plays, told);
        Orb.Enter(new(new(high / 2, middle), radius, Math.Clamp(t / Gathers, 0, 1), t - beat, down, 0.5 / Share), t, sound == Sound.Plays ? loud : null);
        return down < 1;
    }

    internal static double Soft(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Shows it on that screen until it is over or <paramref name="ends"/>. The words are said by <paramref name="say"/>.</summary>
    /// <param name="wav">Null in the end: it says nothing.</param>
    /// <returns>False: it was ended.</returns>
    public async Task<bool> Run((Native.RECT Work, uint Dpi) area, Task<byte[]?> wav, Func<byte[], Task> say, ISpeaker speaker, Func<double?> told, Func<bool> ends)
    {
        Show(true, area);
        Orb.Come(whole: true);
        Task? saying = null;
        var (clock, over) = (new Stopwatch(), new TaskCompletionSource<bool>());
        void Tick(object? sender, EventArgs e)
        {
            try
            {
                clock.Start();
                var t = clock.Elapsed.TotalSeconds;
                if (saying is null && t >= Gathers - Ahead && wav is { IsCompletedSuccessfully: true, Result: { } sound } && double.IsNaN(beat)) saying = say(sound);
                var now = saying is { IsCompleted: false } ? Sound.Plays : saying is not null ? Sound.Over : wav is { IsCompleted: true } and not { IsCompletedSuccessfully: true, Result: not null } ? Sound.None : Sound.Waits;
                if (ends()) over.TrySetResult(false); else if (!Next(t, now, speaker.Loudness, told())) over.TrySetResult(true);
            }
            catch (Exception failed) { over.TrySetException(failed); }
        }
        CompositionTarget.Rendering += Tick;
        try { return await over.Task; } finally { CompositionTarget.Rendering -= Tick; }
    }

    // ---- when ------------------------------------------------------------------------------------------------------

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    /// <summary>Nobody is there, or an app fills the screen: a game, a film, a presentation.</summary>
    internal static Func<bool> Covered { get; set; } = () => SHQueryUserNotificationState(out var state) == 0 && state is >= 1 and <= 4;

    /// <summary>
    /// Nobody can see <paramref name="window"/>: the app in front fills the whole screen it is on. A game on another screen does not count, nor does Onyx itself.
    /// shortcut: a game that is not in front, because the owner is on another screen just now, is not noticed; look through all the windows above if that ever costs too much.
    /// </summary>
    internal static bool Over(nint window)
    {
        var front = Native.GetForegroundWindow();
        return front != 0 && Native.Pid(front) != Environment.ProcessId && !Front.IsShell(front) && Fills(Native.Frame(front), Native.MonitorFromWindow(window, Native.MONITOR_DEFAULTTONEAREST));
    }

    internal static bool Fills(Native.RECT app, nint screen)
    {
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        return Native.GetMonitorInfoW(screen, ref info) && info.rcMonitor is var all && app.Left <= all.Left && app.Top <= all.Top && app.Right >= all.Right && app.Bottom >= all.Bottom;
    }

    /// <summary>Notes this start. True: the one before was only a moment ago.</summary>
    internal static bool Repeated()
    {
        var mark = Path.Combine(Folder, "started");
        var before = File.Exists(mark) ? File.GetLastWriteTimeUtc(mark) : DateTime.MinValue;
        Directory.CreateDirectory(Folder);
        File.WriteAllText(mark, "");
        return DateTime.UtcNow - before < Again;
    }

    // ---- its voice -------------------------------------------------------------------------------------------------

    private static string Folder => Path.Combine(Settings.LocalFolder, "hello");
    private static string At(string voice) => Path.Combine(Folder, voice + ".wav");

    /// <summary>In seconds. A model that found no end, or no word, is not kept.</summary>
    private static bool Fits(double seconds) => seconds is > 0.4 and < 2.5;

    /// <summary>The first sentence of the human voice, which nobody hears, is the greeting of the next start.</summary>
    internal static void Keep(string voice, HumanVoice.Track said)
    {
        said.Close();
        var sound = new byte[(int)(said.Rest.TotalSeconds * said.WaveFormat.SampleRate) * 2];
        said.Read(sound);
        Keep(voice, NaturalVoice.Wav(MemoryMarshal.Cast<byte, short>(sound).ToArray().Select(s => s / 32767f).ToArray(), said.WaveFormat.SampleRate));
    }

    internal static void Keep(string voice, byte[] wav)
    {
        try
        {
            if (File.Exists(At(voice)) || !Fits(WindowsSpeaker.Seconds(wav))) return;
            Directory.CreateDirectory(Folder);
            var temp = At(voice) + ".tmp";
            File.WriteAllBytes(temp, wav);
            File.Move(temp, At(voice), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("greeting", e); }
    }

    /// <summary>In memory that does not move. Null: there is none, or it is no greeting.</summary>
    internal static byte[]? Kept(string voice)
    {
        try
        {
            if (!File.Exists(At(voice))) return null;
            using var file = File.OpenRead(At(voice));
            if (file.Length is > 1000 and < 1_000_000)
            {
                var wav = GC.AllocateUninitializedArray<byte>((int)file.Length, pinned: true);
                file.ReadExactly(wav);
                if (wav.AsSpan(0, 4).SequenceEqual("RIFF"u8) && wav.AsSpan(36, 4).SequenceEqual("data"u8) && BitConverter.ToInt32(wav, 28) > 0 && Fits(WindowsSpeaker.Seconds(wav))) return wav;
            }
            AppLog.Info("voice", "the kept greeting is damaged, so it is made anew");
        }
        catch (Exception e) { Native.Log("greeting", e); return null; }
        try { File.Delete(At(voice)); } catch (Exception e) { Native.Log("greeting", e); }
        return null;
    }
}

internal sealed partial class Orb
{
    /// <summary>The large sphere at the start. Null: it is any other.</summary>
    private Great? great;

    /// <param name="Middle">Where it stands in this element.</param>
    /// <param name="Came">How far its dots have come, 0 to 1.</param>
    /// <param name="Beat">Seconds since its one beat. NaN or less than nothing: it was not yet.</param>
    /// <param name="Gone">How far it is on its way to the small one, 0 to 1.</param>
    /// <param name="Edge">In parts of its first radius: where nothing is seen any more.</param>
    internal readonly record struct Great(Point Middle, double Radius, double Came, double Beat, double Gone, double Edge);

    internal void Enter(in Great now, double seconds, double? loud)
    {
        (great, radius) = (now, now.Radius);
        Move(seconds, loud);
    }

    /// <summary>In seconds: how long the beat runs over the sphere, and how long a shell of it goes out into the room.</summary>
    private const double Runs = 0.55, Shell = 0.8;
    /// <summary>So much larger than those of the others are its dots, or it would look empty at this size.</summary>
    private const double Full = 1.15;

    /// <summary>Where a dot is on its way, and how much of its light it has.</summary>
    private double Enter(in Great now, int i, ref double x, ref double y, double z, ref double far)
    {
        if (!Look.Motion()) return 1;
        var (u, v, beat) = (i * 0.618034 % 1, i * 0.754878 % 1, now.Beat);
        var apart = 1 - Hello.Soft((now.Came - 0.25 * u) / 0.75);
        // It draws its breath, and beats.
        var breath = 0.09 * Hello.Soft((now.Came - 0.7) / 0.3);
        var glow = 1.0;
        if (beat >= 0)
        {
            breath = breath * Math.Exp(-beat / 0.05) - 0.24 * Math.Exp(-beat / 0.17) * Math.Sin(2 * Math.PI * beat / 0.55);
            // From the front over its side to behind.
            var crest = Math.Exp(-Math.Pow((Math.Acos(Math.Clamp(z, -1, 1)) - beat / Runs * Math.PI) / 0.4, 2)) * Math.Max(0, 1 - beat / Runs);
            far *= 1 + 0.1 * crest;
            glow += 0.6 * crest;
        }
        far *= (1 - breath) * (1 + apart * (0.8 + 4.2 * v));
        var (sin, cos) = Math.SinCos(apart * (2 + 1.6 * v) + Hello.Soft(now.Gone) * 2.4);
        // The cloud is further away than the sphere will be, so more of it is in sight.
        var away = 1 / (1 + 1.5 * apart);
        (x, y) = ((x * cos - y * sin) * away, (x * sin + y * cos) * away);
        var aside = Math.Sqrt(x * x + y * y) * far * Eye / (Eye - z * far);
        // A small one has fewer dots, or they would run into each other. Not by u: that goes round with the spiral, and one side would be left.
        var room = Math.Clamp(((now.Radius * now.Radius * 0.25 + 50) / sphere.Length - v) * 40, 0, 1);
        return glow * Hello.Soft(now.Came / 0.2) * (1 - Hello.Soft((aside - now.Edge + 0.5) / 0.45)) * room;
    }

    private void Entrance(DrawingContext d, Color ground, Color rest, Color blue)
    {
        var now = great!.Value;
        if (now.Gone > 0.6)
        {
            d.PushOpacity(Hello.Soft((now.Gone - 0.6) / 0.3));
            d.DrawEllipse(Disc(ground), null, now.Middle, now.Radius * Outer, now.Radius * Outer);
            d.Pop();
        }
        // Not mixed with the ground as those of the others: on their way they stand before whatever is on the screen.
        void Draw(in Dot dot, Point at, double size, double light)
        {
            if (light < (Look.Plain ? 0.2 : 0.03)) return;
            // What is lit more than the nearest dot at rest goes towards white. In few steps, for each is a brush that is kept.
            var (much, white, tint) = (Look.Plain ? 1 : Math.Min(1, light), Look.Plain ? 0 : Math.Round(Math.Clamp(light - 1, 0, 0.25) * 32) / 10, Math.Round(dot.Blue * 12) / 12);
            double Part(byte r, byte b) => Mix(Mix(r, b, tint), 255, white);
            d.DrawEllipse(Paint(Part(rest.R, blue.R), Part(rest.G, blue.G), Part(rest.B, blue.B), Math.Ceiling(much * 24) / 24), null, at, size, size);
        }
        if (now.Beat is >= 0 and < Shell && Look.Motion())
        {
            var (far, left) = (1 + 0.75 * Ease(now.Beat / Shell), Math.Pow(1 - now.Beat / Shell, 1.6));
            foreach (var dot in dots) Draw(dot, now.Middle + (dot.At - now.Middle) * far, dot.Radius * 0.75, dot.Light * left * (1 - Hello.Soft(((dot.At - now.Middle).Length * far / now.Radius - now.Edge + 0.4) / 0.4)));
        }
        // The small one has dots half as large again as this makes them, and it must not go dark on its way there.
        var full = Mix(Full, Air.Of(Face.Hears).Size, Hello.Soft((now.Gone - 0.4) / 0.4));
        foreach (var behind in new[] { true, false })
            foreach (var dot in dots)
                if (dot.Behind == behind) Draw(dot, dot.At, dot.Radius * full, dot.Light);
    }
}

internal sealed partial class Voice
{
    /// <summary>The greeting is spoken as any text is: the ear knows it, whatever cuts an answer cuts it, and what is told meanwhile waits for its end.</summary>
    public async Task Greet(Func<CancellationToken, Task> say, CancellationToken end)
    {
        if (engine.Listening || talking()) return;
        var over = new TaskCompletionSource();
        before = over.Task;
        using var cut = sounding = CancellationTokenSource.CreateLinkedTokenSource(all.Token, end);
        speaking((true, Hello.Says));
        try { await say(cut.Token); }
        catch (OperationCanceledException) { }
        catch (Exception e) { Native.Log("greeting", e); }
        finally { sounding = null; speaking((false, Hello.Says)); over.SetResult(); }
    }
}

internal sealed partial class WindowsSpeaker
{
    /// <summary>As it is in the file: as loud as this voice always is.</summary>
    public async Task Greet(byte[] wav, CancellationToken cut)
    {
        await turn.WaitAsync(cut);
        try { part = Tuple.Create(0.0, 1.0); await Play(wav, cut); }
        finally { part = null; turn.Release(); }
    }

    /// <summary>The kept one of this voice, else what another one can make at once. Null: nobody may speak now.</summary>
    public async Task<byte[]?> Greeting(string voice, Func<bool> call, CancellationToken cut)
    {
        if (call()) { AppLog.Info("voice", "no spoken greeting in a call"); return null; }
        if (Hello.Kept(voice) is { } kept) return kept;
        await Read().Loaded.WaitAsync(cut);
        if (Natural is not { Ready: true } natural || natural.Sentences(Hello.Says) is not [var words, ..]) return Speaks("en") ? await Make(Hello.Says, "en", cut) : null;
        var wav = natural.Make(words);
        if (voice == HumanVoice.Emma) Hello.Keep(voice, wav);
        return wav;
    }
}

internal sealed partial class OtherSound
{
    /// <summary>For a moment when nobody looks yet.</summary>
    internal static Func<string?, bool> Busy { get; set; } = mic =>
    {
        // Who does not know stays silent.
        try { using var devices = new MMDeviceEnumerator(); return InCall(devices, mic); } catch (Exception e) { Native.Log("other sound", e); return true; }
    };

    private static bool InCall(MMDeviceEnumerator devices, string? mic) =>
        Calls(Active(devices, DataFlow.Capture), Active(devices, DataFlow.Render), [mic ?? Default(devices, DataFlow.Capture, Role.Console), Default(devices, DataFlow.Capture, Role.Communications)]);
}

internal sealed partial class Main
{
    private Hello? hello;

    /// <summary>Once, when all the rest is up. A failure of it is nobody's trouble.</summary>
    private async void Greet()
    {
        using var end = new CancellationTokenSource();
        var landed = false;
        try
        {
            var quiet = Hello.Repeated() || !Settings.Speak;
            if (!Settings.Greets || overlay is null || voice is not { } says || speaker is not { } loud || Hello.Covered()) return;
            hello = new Hello();
            Redraw();
            var touched = false;
            void Touch(bool escape, long at) => touched = true;
            if (hooks is not null) hooks.Touched += Touch;
            var wav = quiet ? Task.FromResult<byte[]?>(null) : Task.Run(() => loud.Greeting(Settings.Voice, () => OtherSound.Busy(Settings.MicDevice), end.Token));
            try
            {
                landed = await hello.Run(Overlay.AreaOn(Native.MonitorFromPoint(default, Native.MONITOR_DEFAULTTOPRIMARY)), wav, sound => says.Greet(cut => loud.Greet(sound, cut), end.Token), loud, () => loud.Told,
                    () => touched || talkTimer is not null || talkShown || Engine.Running || Engine.Visible || hands is { Talking: true } || ask is { IsVisible: true } || pages is { IsVisible: true });
            }
            finally { if (hooks is not null) hooks.Touched -= Touch; }
        }
        catch (Exception e) { Native.Log("greeting", e); }
        finally
        {
            // Its own voice only: what is told after it goes on.
            end.Cancel();
            if (hello is { } gone)
            {
                hello = null;
                Redraw();
                // The small one gathers under it first.
                if (landed) await Task.Delay(TimeSpan.FromSeconds(Orb.Gathers));
                gone.Show(false, default);
                await Task.Delay(TimeSpan.FromSeconds(Orb.Leaves + 0.1));
                gone.Close();
            }
        }
    }
}
