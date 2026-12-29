using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Onyx.App;

namespace Onyx.WindowsCheck;

/// <summary>Not checks, but what a person looks at: a film of the stage with its orb (--film), and what one picture of it costs (--cost). No window shows.</summary>
internal static class Film
{
    static void Sta(Action a) { var t = new Thread(() => a()); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); }
    static void Save(BitmapSource b, string f) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(f); e.Save(o); }

    /// <summary>At 150 %. A window draws only the part of it that changed, so the orb and the bubble are measured, with all that lies under them, and the whole only to compare.</summary>
    public static void Cost() => Sta(() =>
    {
        Look.Motion = () => true; Look.Reread();
        void Time(string name, FrameworkElement root, Size size, Func<Rect[]> parts, Action<double> move)
        {
            root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout();
            var (all, clock) = (new List<double>(), new Stopwatch());
            for (int f = 0; f < 500; f++)
            {
                clock.Restart();
                move(f / 60.0); root.UpdateLayout();
                foreach (var at in parts())
                {
                    var (picture, v) = (new RenderTargetBitmap((int)Math.Ceiling(at.Width * 1.5), (int)Math.Ceiling(at.Height * 1.5), 144, 144, PixelFormats.Pbgra32), VisualTreeHelper.GetOffset(root));
                    root.RenderTransform = new TranslateTransform(-at.X - v.X, -at.Y - v.Y);
                    picture.Render(root);
                }
                if (f >= 20) all.Add(clock.Elapsed.TotalMilliseconds);
            }
            all.Sort();
            Console.WriteLine($"{name}: {all[all.Count / 2]:0.00} ms, the slowest of 20 {all[all.Count * 19 / 20]:0.00} ms, the slowest {all[^1]:0.00} ms");
        }
        // Its course again and again: 1.2 s to come, the beat, 1.2 s of voice, 0.7 s to go.
        foreach (var (name, from, to) in new[] { ("comes", 0, 1.15), ("beats", 1.15, 1.95), ("speaks", 1.95, 2.35), ("goes", 2.75, 3.4) })
        {
            var hello = new Hello(); var (_, _, w, h) = hello.Fit(new Native.RECT { Right = 3840, Bottom = 2088 }, 1.5);
            void At(double t) => hello.Next(t, t < 1.08 ? App.Hello.Sound.Waits : t < 2.35 ? App.Hello.Sound.Plays : App.Hello.Sound.Over, t < 1.18 ? 0 : 0.5 + 0.5 * (t * 9 % 1), Math.Clamp((t - 1.2) / 1.1, 0, 1));
            for (double t = 0; t < from; t += 1 / 60.0) At(t);
            Time($"greeting {name}", (FrameworkElement)hello.Content, new Size(w / 1.5, h / 1.5), () => new[] { new Rect(0, 0, w / 1.5, h / 1.5) }, t => At(from + t % (to - from)));
        }
        foreach (var radius in new[] { 62.0, 16 })
            foreach (var face in Enum.GetValues<Face>())
            {
                var orb = new Orb(radius, backed: radius > 20); orb.Show(face);
                var size = new Size(orb.Width, orb.Height);
                Time($"orb {radius} {face}", orb, size, () => new[] { new Rect(size) }, t => orb.Move(t, face == Face.Did ? t * 9 % 1 : null, t * 7 % 1));
            }
        foreach (var (words, heard) in new[] { (Short, false), (string.Join(' ', Enumerable.Repeat(Short, 5)), false), (Asked, true) })
            foreach (var what in new[] { "what changes", "whole bubble", "whole window" })
            {
                var stage = new Stage(); var root = (FrameworkElement)stage.Content; stage.Glass.Opacity = 1;
                stage.Say(words, heard ? Face.Hears : Face.Did, heard); var (_, _, w, h) = stage.Fit(new Native.RECT { Right = 2880, Bottom = 1560 }, 1.5);
                var (size, answer) = (new Size(w / 1.5, h / 1.5), (Answer)VisualTreeHelper.GetParent(stage.Words));
                Rect Orb() => stage.Orb.TransformToAncestor(root).TransformBounds(new Rect(stage.Orb.RenderSize));
                var was = default(Rect);
                // While the bubble has its size, only the line changes that is being written.
                Rect Changed() { var (now, on) = (answer.Bubble, Bubble()); if (now == was && answer.Tip is { } tip) on = answer.TransformToAncestor(root).TransformBounds(new Rect(0, tip.At.Y - 20, now.Width, 34)); was = now; return on; }
                Rect Bubble() { var on = answer.TransformToAncestor(root).TransformBounds(answer.Bubble.IsEmpty || answer.Bubble.Width < 1 ? new Rect(0, 0, 50, 50) : answer.Bubble); on.Inflate(48, 48); on.Intersect(new Rect(size)); return on; }
                Time($"{what}, {words.Length} letters{(heard ? " of the owner" : ", the voice speaks")}", root, size, () => what switch { "whole bubble" => new[] { Orb(), Bubble() }, "whole window" => new[] { new Rect(size) }, _ => new[] { Orb(), Changed() } },
                    t => { stage.Move(t, heard ? null : t * 9 % 1, t * 7 % 1); stage.Come(t, !heard, Math.Min(1, t * 15 / words.Length)); });
            }
        Console.WriteLine($"{Environment.WorkingSet / 1048576} MB of memory");
    });

    private const string Short = "Your meeting moved to four, and the room is still the same. Maiz says that ten minutes are enough this time.",
        Asked = "Has my meeting with Maiz moved, and is the room still the same as last week?", Bad = "Discord did not open. Try again.", Arabic = "انتقل اجتماعك إلى الساعة الرابعة في الغرفة نفسها، ويقول مايز إن عشر دقائق تكفي.";
    static BitmapSource Shot(Visual of, double w, double h, double scale) { var b = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(of); return b; }

    /// <summary>How loud the voice of Onyx is when it says that, step by step, as the program itself measures it. Nothing sounds.</summary>
    static float[] Voice(NaturalVoice natural, string words, string language) =>
        language == "en" && natural.Ready ? natural.Sentences(words).SelectMany(s => WindowsSpeaker.Waves(natural.Make(s))).ToArray()
        : WindowsSpeaker.Waves(WindowsSpeaker.Make(words, language, default).GetAwaiter().GetResult());

    /// <summary>The stage as it stands at 150 %, 60 pictures for each second, and in a folder of its own the orb alone, four times as large. Its voice is the real one.</summary>
    public static void Make(string film) => Sta(() =>
    {
        Look.Motion = () => true; Look.Reread();
        Directory.CreateDirectory(Path.Combine(film, "orb"));
        Background(Path.Combine(film, "desk.png"), dark: false); Background(Path.Combine(film, "dark.png"), dark: true);
        using var natural = new NaturalVoice(NaturalVoice.Folder);
        for (int i = 0; i < 100 && !natural.Ready; i++) Thread.Sleep(100);
        // Somebody asks, as loud as a voice of Windows does.
        var (owner, answer, bad, arabic) = (WindowsSpeaker.Waves(WindowsSpeaker.Make(Asked, "en", default).GetAwaiter().GetResult()), Voice(natural, Short, "en"), Voice(natural, Bad, "en"), Voice(natural, Arabic, "ar"));
        double Long(float[] of) => of.Length * WindowsSpeaker.StepSeconds;
        var stage = new Stage(); var root = (FrameworkElement)stage.Content; stage.Glass.Opacity = 0;
        var close = new Orb(62, backed: true);
        const double Speaks = 1.9;
        var works = Speaks + Long(owner) + 0.4;
        var tells = works + 2.2; var fails = tells + 0.35 + Long(answer) + 2.6; var reads = fails + 0.35 + Long(bad) + 1.6; var goes = reads + 0.35 + Long(arabic) + 2;
        var all = new (double From, string Words, Face Face, bool Heard, float[] Voice)[] { (0.3, Stage.Listening, Face.Hears, true, []), (Speaks, Asked, Face.Hears, true, []), (works, Asked, Face.Works, true, []), (tells, Short, Face.Did, false, answer), (fails, Bad, Face.Wrong, false, bad), (reads, Arabic, Face.Did, false, arabic) };
        File.WriteAllLines(Path.Combine(film, "times.txt"), all.Select(a => $"{a.From:0.00} {a.Face} {(a.Voice.Length > 0 ? $"voice {a.From + 0.35:0.00} to {a.From + 0.35 + Long(a.Voice):0.00}" : "")}").Append($"{goes:0.00} goes"));
        var (w, h, said) = (900, 440, "");
        for (int f = 0; f / 60.0 < goes + 0.6; f++)
        {
            double at = f / 60.0;
            var now = all.LastOrDefault(a => a.From <= at);
            var name = $"{f:0000}.png";
            if (now.Words is null) { Save(Shot(new DrawingVisual(), w, h, 1.5), Path.Combine(film, name)); Save(Shot(new DrawingVisual(), 176, 176, 4), Path.Combine(film, "orb", name)); continue; }
            // The words come as speech recognition brings them: a few at a time.
            if (now.From == Speaks) { var upto = (int)((at - Speaks) / 0.45) * 0.45 / Long(owner) * Asked.Length; var some = Asked.LastIndexOf(' ', (int)Math.Clamp(upto, 0, Asked.Length - 1)); now.Words = upto >= Asked.Length ? Asked : some <= 0 ? Stage.Listening : Asked[..some]; }
            if (now.Words + now.Face != said && at < goes)
            {
                stage.Say(now.Words, now.Face, now.Heard); stage.Fit(new Native.RECT { Right = 1500, Bottom = 780 }, 1);
                if (said == "") { stage.Orb.Come(); close.Come(); }
                close.Show(now.Face);
                said = now.Words + now.Face;
            }
            if (Math.Abs(at - goes) < 0.017 && said != "gone") { stage.Orb.Leave(); close.Leave(); said = "gone"; }
            stage.Glass.Opacity = at < goes ? Orb.Ease((at - 0.3 + 0.017) / 0.16) : 1 - Orb.Ease((at - goes) / Orb.Leaves);
            void Lay() { root.Measure(new(w, h)); root.Arrange(new(0, 0, w, h)); root.UpdateLayout(); }
            Lay();
            static double At(float[] of, double t) => t >= 0 && (int)(t / WindowsSpeaker.StepSeconds) < of.Length ? of[(int)(t / WindowsSpeaker.StepSeconds)] : 0;
            var (t, lasts) = (at - now.From - 0.35, Long(now.Voice));
            var spoken = lasts > 0 && t < lasts;
            double? loud = spoken ? At(now.Voice, t) : null;
            var heard = At(owner, at - Speaks);
            stage.Come(at, spoken, spoken && t >= 0 ? t / lasts : null);
            stage.Move(at, loud, heard); close.Move(at, loud, heard);
            Lay();
            Save(Shot(root, w, h, 1.5), Path.Combine(film, name));
            var size = new Size(close.Width, close.Height); close.Measure(size); close.Arrange(new Rect(size)); close.UpdateLayout();
            Save(Shot(close, 176, 176, 4), Path.Combine(film, "orb", name));
        }
    });

    /// <summary>The greeting on a screen of 3840 by 2160 at 150 %, half as large, 30 pictures for each second, with the loudness of the real voice. The human voice runs for it on the graphics card and nothing sounds.</summary>
    public static void Hello(string film, string voice, bool dark) => Sta(() =>
    {
        Look.Motion = () => true; Look.Reread();
        Settings.UseFolder(Path.Combine(film, "app"));
        Directory.CreateDirectory(film);
        Background(Path.Combine(film, "desk.png"), dark);
        if (App.Hello.Kept(voice) is null)
        {
            if (voice == HumanVoice.Emma) { using var natural = new NaturalVoice(NaturalVoice.Folder); natural.Loaded.Wait(); App.Hello.Keep(voice, natural.Make(natural.Sentences(App.Hello.Says)[0])); }
            else { using var human = new HumanVoice(); human.Use(voice); for (int i = 0; i < 600 && !human.Ready; i++) Thread.Sleep(100); }
        }
        var wav = App.Hello.Kept(voice) ?? throw new IOException("no greeting was made");
        var (waves, lasts) = (WindowsSpeaker.Waves(wav), WindowsSpeaker.Seconds(wav));
        var (hello, desk) = (new Hello(), new BitmapImage(new Uri(Path.GetFullPath(Path.Combine(film, "desk.png")))));
        var root = (FrameworkElement)hello.Content; hello.Glass.Opacity = 1;
        var (x, y, w, h) = hello.Fit(new Native.RECT { Right = 2560, Bottom = 1392 }, 1);
        var small = new Orb(Bar.Waits.Radius, backed: true, alive: true); small.Show(Face.Hears);
        var (cells, lands, starts, over) = (new List<BitmapSource>(), new List<BitmapSource>(), App.Hello.Gathers - App.Hello.Ahead, double.NaN);
        for (int f = 0; double.IsNaN(over) || f / 120.0 < over + 0.8; f++)
        {
            // As many steps as his screen has, and every fourth is kept.
            var t = f / 120.0;
            var at = t - starts - 0.1;
            var sound = t < starts ? App.Hello.Sound.Waits : t < starts + lasts + 0.2 ? App.Hello.Sound.Plays : App.Hello.Sound.Over;
            var on = double.IsNaN(over) && hello.Next(t, sound, at >= 0 && (int)(at / WindowsSpeaker.StepSeconds) < waves.Length ? waves[(int)(at / WindowsSpeaker.StepSeconds)] : 0, sound == App.Hello.Sound.Plays ? Math.Clamp(at / lasts, 0, 1) : null);
            if (!on && double.IsNaN(over)) { over = t; small.Come(); }
            small.Move(t, null);
            if (f % 4 != 0) continue;
            hello.Glass.Opacity = double.IsNaN(over) ? 1 : 1 - Orb.Ease((t - over - Orb.Gathers) / Orb.Leaves);
            root.Measure(new(w, h)); root.Arrange(new(0, 0, w, h)); root.UpdateLayout();
            var size = new Size(small.Width, small.Height); small.Measure(size); small.Arrange(new Rect(size)); small.UpdateLayout();
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawImage(desk, new Rect(0, 0, 2560, 1440));
                d.DrawRectangle(new SolidColorBrush(Color.FromRgb(28, 30, 34)), null, new Rect(0, 1392, 2560, 48));
                d.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(x, y, w, h));
                if (!double.IsNaN(over)) d.DrawRectangle(new VisualBrush(small), null, new Rect(1280 - small.Width / 2, 1392 - Bar.Waits.Up - small.Width / 2, small.Width, small.Width));
            }
            var shot = Shot(v, 2560, 1440, 0.5);
            Save(shot, Path.Combine(film, $"{f / 4:000}.png"));
            cells.Add(Shot(Small(shot, t), 480, 270, 1));
            // How it comes to its place, as large as it is.
            if (hello.Left + 0.35 < t) { var near = new DrawingVisual(); using (var d = near.RenderOpen()) d.DrawDrawing(v.Drawing); near.Transform = new TranslateTransform(-1170, -1190); lands.Add(Shot(near, 220, 210, 1.5)); }
        }
        // All of it at a glance, twelve pictures in a second.
        var sheet = new DrawingVisual();
        var some = cells.Where((_, i) => i % 5 < 2 || i % 5 == 3).ToList();
        using (var d = sheet.RenderOpen()) for (int i = 0; i < some.Count; i++) d.DrawImage(some[i], new Rect(i % 6 * 320, i / 6 * 180, 320, 180));
        Save(Shot(sheet, 1920, (some.Count + 5) / 6 * 180, 1), Path.Combine(film, "all.png"));
        var end = new DrawingVisual();
        using (var d = end.RenderOpen()) for (int i = 0; i < Math.Min(24, lands.Count); i++) d.DrawImage(lands[i], new Rect(i % 6 * 330, i / 6 * 315, 330, 315));
        Save(Shot(end, 1980, 1260, 1), Path.Combine(film, "lands.png"));
        Console.WriteLine($"{voice}: {lasts:0.00} s of voice, beat at {hello.Beat:0.00}, goes at {hello.Left:0.00}, over at {over:0.00}");

        static DrawingVisual Small(BitmapSource of, double t)
        {
            var v = new DrawingVisual();
            using var d = v.RenderOpen();
            d.DrawImage(of, new Rect(0, 0, 480, 270));
            d.DrawText(new FormattedText($"{t:0.00}", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 18, Brushes.Orange, 1), new Point(6, 2));
            return v;
        }
    });

    /// <summary>A page, or a dark editor, on a desk, as somebody works in it.</summary>
    static void Background(string file, bool dark)
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            Brush B(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));
            d.DrawRectangle(dark ? new LinearGradientBrush(Color.FromRgb(38, 52, 74), Color.FromRgb(16, 20, 30), 60) : new LinearGradientBrush(Color.FromRgb(206, 218, 236), Color.FromRgb(170, 190, 218), 60), null, new Rect(0, 0, 1920, 1080));
            d.DrawRoundedRectangle(dark ? B(24, 26, 31) : B(255, 255, 255), null, new Rect(330, 60, 1260, 930), 9, 9); d.DrawRectangle(dark ? B(34, 37, 44) : B(236, 238, 241), null, new Rect(330, 69, 1260, 38));
            var r = new Random(4);
            if (dark) for (int i = 0; i < 31; i++) { double x = 390 + 26 * (i * 7 % 4); for (int k = 0; k < 4; k++) { var wide = r.Next(50, 260); d.DrawRoundedRectangle(new[] { B(92, 122, 168), B(120, 126, 138), B(146, 118, 92) }[r.Next(3)], null, new Rect(x, 140 + i * 27, wide, 8), 3, 3); x += wide + 12; } }
            else for (int i = 0; i < 27; i++) d.DrawRoundedRectangle(i % 7 == 0 ? B(70, 76, 88) : B(178, 182, 190), null, new Rect(430, 150 + i * 31, i % 7 == 0 ? 300 : r.Next(800, 1060), i % 7 == 0 ? 14 : 8), 3, 3);
        }
        Save(Shot(v, 1920, 1080, 1), file);
    }
}
