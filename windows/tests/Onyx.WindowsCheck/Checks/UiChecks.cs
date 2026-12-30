using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace Onyx.WindowsCheck;

/// <summary>
/// Every window the owner sees, built and drawn into memory. None is ever shown and there is no tray icon. The pictures go to --out/ui, on a desktop
/// painted by <see cref="Backdrop"/>.
/// </summary>
internal sealed partial class UiChecks : ICheck
{
    public string Name => "ui";

    private const string LongEnglish = "I found three flights to Istanbul on Friday. The cheapest is Pegasus at 08:15 for 42 dinars, then Kuwait Airways at 13:40 for 61 dinars, and Turkish Airlines at 19:05 for 74 dinars. All three land at Istanbul Airport, and only the last one includes a checked bag. Should I open the booking page for the cheapest one?";
    private const string LongArabic = "وجدت ثلاث رحلات إلى إسطنبول يوم الجمعة. أرخصها بيغاسوس الساعة 08:15 بسعر 42 ديناراً، ثم الخطوط الكويتية الساعة 13:40 بسعر 61 ديناراً، ثم الخطوط التركية الساعة 19:05 بسعر 74 ديناراً. هل أفتح صفحة الحجز لأرخص رحلة؟";
    private static readonly JobLine[] Jobs = { new("Sheet", Doing.Thinking), new("YouTube", Doing.Working), new("Respond", Doing.Hands, "3 of 9 sent · 1 needs you"), new("Discord", Doing.Pause) };
    private static readonly JobLine[] JobsLater = { new("Sheet", Doing.Done), new("Respond", Doing.NeedsYou, "check if it went out"), new("Discord", Doing.Waiting, "after Sheet"), new("تقرير", Doing.Hands) };
    /// <summary>The nine pages, each with the place of the console that holds it. A place with one page has its name.</summary>
    private static readonly (string Place, string Page)[] Leaves = { ("Mind", "Mind"), ("Mega", "Mega"), ("Memory", "Rules"), ("Memory", "Names"), ("Memory", "Facts"), ("Memory", "History"), ("Settings", "Status"), ("Settings", "Audio"), ("Settings", "Keys"), ("Settings", "Recordings") };
    private static readonly string[] Pages = Leaves.Select(l => l.Page).ToArray();

    public async Task Run(Headless on, string folder)
    {
        var args = Environment.GetCommandLineArgs();
        var pictures = Path.Combine(Array.IndexOf(args, "--out") is var o and >= 0 ? args[o + 1] : folder, "ui");
        Directory.CreateDirectory(pictures);

        foreach (var theme in new[] { "dark" })
        {
            await on.Story($"{theme}: every window is drawn, its words can be read and nothing is cut off", async () =>
            {
                using var owner = await Owner.Start(theme, openMic: true);
                await owner.Do(() =>
                {
                    owner.Main.OpenMicStatus = "The microphone is used by another app";
                    var under = Ground(owner);
                    foreach (var (name, content, width, least) in Windows(owner))
                    {
                        // A page lies on the console, a window on whatever the owner has open.
                        var ground = least > 0 ? under : Brushes.Transparent;
                        var size = Lay(content, width, least);
                        Save(content, size, Path.Combine(pictures, name + ".png"), ground);
                        Lay(content, width, least);
                        Readable(name, content, ground, (0x00, 0xFF));
                        Stands(name, content, ground, (0x00, 0xFF));
                        Whole(name, content, size);
                    }
                });
            });

            await on.Story($"{theme}: the sheet in the middle and the bar below in every state, large, whole and readable over a white and over a black page", async () =>
            {
                using var owner = await Owner.Start(theme, openMic: true);
                await await owner.Rig.Get<Task>(async e =>
                {
                    var o = new Overlay();
                    long time = 0;
                    o.Clock = () => time;
                    o.Follow(e);
                    var shown = new List<(string, BitmapSource)>();
                    // "m": in the middle, "b": in the bar. The small sphere of hands-free is a bar too.
                    void Check(string name, string where, string? openMic = null, double seconds = 1.3)
                    {
                        var up = o.Draw(e, openMic);
                        Expect(Where(up) == where, $"{name}: shown in “{Where(up)}” (m: the middle, b: the bar)");
                        foreach (var screen in Screens) Stand($"{theme}, {name}, {screen.Width} x {screen.Height} at {screen.Scale}", o, up, screen);
                        foreach (var paper in new[] { Brushes.Black, Brushes.White }) shown.Add((name, Picture(o, up, Screens[0], Page(paper), seconds, crop: true)));
                        // Those that matter most, as large as they are, and three on the whole screen.
                        var file = Path.Combine(pictures, $"{theme}-overlay-{name.Replace(" ", "-")}");
                        if (name is "listening" or "the words so far" or "a result" or "a failure" or "a short answer" or "a long answer" or "a long Arabic answer" or "a question" or "working" or "3 jobs, Sheet") Contact(shown.TakeLast(2).ToList(), file + ".png", 1.5);
                        if (name is "a short answer" or "working, hands-free" or "a question and four jobs") Write(Picture(o, up, Screens[0], Wallpaper(), seconds), file + "-screen.png");
                    }
                    void Later(double seconds) => time += (long)(seconds * 1000);
                    e.BeginListening(); Check("listening", "m"); Check("listening, hands-free", "mb", "Listening");
                    e.Hearing("Open Discord and tell Maiz that I am running late"); Check("the words so far", "m");
                    e.Hearing("ابعث رسالة إلى مايز وقل له أنا في الطريق"); Check("Arabic words", "m");
                    e.EndListening(null); Later(1);
                    Expect(Where(o.Draw(e, null)) == "", "an idle engine and a closed microphone must show nothing");
                    Check("hands-free, idle", "b", "Listening");
                    Expect(o.Bar.Open.Face == Face.Hears && Seen(o.Bar.Open) && !Texts(o.Bar.Content).Any(t => Seen(t)), "a working open microphone is a small sphere and no words");
                    foreach (var status in new[] { "No microphone", "Speech is not set up yet", "The microphone is used by another app", "Yes?" })
                    {
                        Check("hands-free: " + status, "b", status);
                        Same(new[] { status }, Says(o.Bar), "the bar says");
                        Expect(o.Bar.Open.Face == (status == "Yes?" ? Face.Hears : Face.Wrong), status + ": the small sphere has the wrong face");
                    }
                    e.Finish("Sent to Maiz."); Check("a result", "m");
                    Expect(o.Draw(e, "No microphone").Bar && !Says(o.Bar).Any() && o.Bar.Open.Face == Face.Wrong, "beside a result the small sphere stays an ember, without its small words");
                    e.Finish("Discord did not open. Try again.", failed: true); Check("a failure", "m");
                    e.Finish("It is 18 degrees in Istanbul, and dry until ten."); Check("a short answer", "m");
                    e.Finish(LongEnglish, true); Check("a long answer", "mb", "Listening");
                    e.Finish(LongArabic, true); Check("a long Arabic answer", "m");
                    Expect(o.Stage.Words.FlowDirection == FlowDirection.RightToLeft, "Arabic must read from the right");
                    e.Heard("which Ali"); o.Draw(e, null); Later(6);
                    Expect(e.Running, "no request runs"); Check("working", "b"); Check("working, hands-free", "b", "Listening");
                    while (e.Running) await Task.Delay(10);
                    Expect(e.Question is not null, "no question is open");
                    Check("a question", "mb", "Listening");
                    Same(new[] { e.Question! }, Says(o.Stage), "the question");
                    // The talk key held and let go without a word: the question is still open.
                    e.BeginListening(); e.EndListening(null);
                    Expect(o.Draw(e, null).Middle && Says(o.Stage).Single() == e.Question, "the open question left the middle");
                    e.Lines = Jobs; Check("a question and four jobs", "mb", "Listening");
                    e.Stop(); e.BeginListening(); e.Lines = Jobs; Check("listening with four jobs", "mb"); e.EndListening(null); Later(20);
                    foreach (var some in new[] { Jobs.Take(2), Jobs.Take(3), Jobs, JobsLater }) { e.Lines = some.ToList(); Check(some.Count() + " jobs, " + some.First().Label, "b", "Listening"); }
                    Contact(shown, Path.Combine(pictures, $"{theme}-overlay.png"));
                });
            });
        }

        // The four that come with Windows 11: Window, WindowText, HotTrack, Highlight.
        foreach (var (contrast, theirs) in new[] { ("Aquatic", "#202020 #FFFFFF #75E9FC #8EE3F0"), ("Desert", "#FFFAEF #3D3D3D #1C5E75 #903909"), ("Dusk", "#2D3236 #FFFFFF #70EBDE #A1BFDE"), ("Night sky", "#000000 #FFFFFF #8080FF #D6B4FD") })
            await on.Story($"contrast theme {contrast}: every colour is one of its own, and everything can be read", async () =>
            {
                using var owner = await Owner.Start("dark");
                await owner.Do(() =>
                {
                    var own = new[] { "Window", "WindowText", "HotTrack", "Highlight" }.Zip(theirs.Split(' ').Select(System.Drawing.ColorTranslator.FromHtml)).ToDictionary(p => p.First, p => p.Second);
                    (Look.Contrast, Look.Theirs) = (() => true, name => own[name]);
                    Look.Reread();
                    var under = Ground(owner);
                    foreach (var (name, content, width, least) in Windows(owner))
                    {
                        var ground = least > 0 ? under : Brushes.Transparent;
                        var size = Lay(content, width, least);
                        if (contrast is "Desert" or "Night sky") Save(content, size, Path.Combine(pictures, $"{contrast.Replace(' ', '-')}-{name}.png"), ground);
                        Readable($"{contrast} {name}", content, ground, (0x00, 0xFF));
                        Stands($"{contrast} {name}", content, ground, (0x00, 0xFF));
                        Whole($"{contrast} {name}", content, size);
                        Expect(!Texts(content).Any(t => t.Text.Contains("pink", StringComparison.OrdinalIgnoreCase) || t.Text.Contains("amber", StringComparison.OrdinalIgnoreCase)), $"{contrast} {name}: it names a colour that is not there");
                        foreach (var b in All<Border>(content).SelectMany(b => new[] { b.Background, b.BorderBrush }).Concat(Texts(content).Select(t => t.Foreground)).Concat(All<Drawn>(content).Select(t => t.Foreground)).Concat(All<System.Windows.Shapes.Shape>(content).Select(t => t.Stroke)).OfType<Brush>())
                            foreach (var c in Stops(b).Where(c => c.A > 0))
                                Expect(own.Values.Any(o => (o.R, o.G, o.B) == (c.R, c.G, c.B)), $"{contrast} {name}: {c} is no colour of the theme");
                    }
                    var o = new Overlay();
                    var e = owner.Rig.Engine;
                    e.Finish(LongEnglish); e.Lines = Jobs;
                    var up = o.Draw(e, "No microphone");
                    Expect(Where(up) == "mb", "shown in " + Where(up));
                    Stand(contrast, o, up, Screens[0]);
                    foreach (var sheet in new Sheet[] { o.Stage, o.Bar })
                        foreach (var c in All<Border>(sheet.Content).SelectMany(b => new[] { b.Background, b.BorderBrush }).Concat(Texts(sheet.Content).Select(t => t.Foreground)).SelectMany(Stops).Where(c => c.A > 0))
                            Expect(own.Values.Any(w => (w.R, w.G, w.B) == (c.R, c.G, c.B)), $"{contrast}: {c} is no colour of the theme");
                    foreach (var radius in new[] { 54.0, 18 }) Apart(radius, contrast);
                    o.Stage.Orb.Show(Face.Asks);
                    if (contrast is "Desert" or "Night sky") Write(Picture(o, up, Screens[0], Wallpaper(), 1, crop: true), Path.Combine(pictures, $"{contrast.Replace(' ', '-')}-overlay.png"));
                });
            });

        await on.Story("with Windows's largest text every window, the sheet in the middle and the bar grow with it, and nothing is cut off or leaves the screen", async () =>
        {
            const double zoom = 2.25;
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.TextSize = () => zoom;
                Look.Reread();
                var under = Ground(owner);
                foreach (var (name, content, width, least) in Windows(owner).Where(w => w.Name != "states"))
                {
                    // A page has the room of the console and scrolls in it; a window grows, up to the screen.
                    var window = System.Windows.Window.GetWindow(content);
                    var wide = window?.Width ?? width;
                    Expect((window is null) == least > 0 && content.LayoutTransform.Value.M11 == zoom && (window is null || wide >= Math.Min(width * zoom, SystemParameters.WorkArea.Width) && wide <= SystemParameters.WorkArea.Width), $"{name}: {content.LayoutTransform.Value.M11} times as large in a window of {wide}");
                    if (window is null)
                    {
                        content.Measure(new Size(Wide, High)); content.Arrange(new Rect(0, 0, Wide, High)); content.UpdateLayout();
                        var scroll = All<ScrollViewer>(content).First(s => s.TemplatedParent is null);
                        Expect(Place(scroll, content) is var at && at.Bottom <= High / zoom + 1 && at.Height > High / zoom / 3, $"{name}: the part that scrolls stands at {at} in a room of {High / zoom}");
                    }
                    // As wide as the room of the page here, and as on a very wide screen.
                    foreach (var room in least > 0 ? new[] { wide, 1366 } : new[] { wide })
                    {
                        var size = Lay(content, room);
                        // All of them are checked. A picture of this size takes seconds to write, so only those that differ get one.
                        if (name is "Status" or "Audio" or "Keys" or "Mind" or "History" or "Mega-full" or "Names-full" or "Rules-edit-refused" or "welcome") Save(content, size, Path.Combine(pictures, $"large-{name}{(room == wide ? "" : "-1366")}.png"), least > 0 ? under : null);
                        Whole("large " + name, content, new Size(size.Width / zoom, size.Height / zoom));
                    }
                }
                var o = new Overlay();
                var e = owner.Rig.Engine;
                // How large at least: a long answer alone, and above four jobs.
                foreach (var (width, height, scale, alone, above) in new[] { (3840, 2160, 1.5, 2.2, 1.7), (2560, 1440, 1, 2.2, 1.7), (1920, 1080, 1.5, 1.2, 1), (1366, 768, 1, 1.2, 1) })
                    foreach (var (text, jobs, least) in new[] { ("Sent to Maiz.", 0, 2.2), (LongEnglish, 0, alone), (LongEnglish, 4, above) })
                    {
                        e.Finish(text, true); e.Lines = Jobs.Take(jobs).ToList();
                        var up = o.Draw(e, "Listening");
                        var where = $"large text on {width} x {height} at {scale}, {jobs} jobs";
                        Stand(where, o, up, (width, height, scale));
                        Expect(o.Stage.Zoom >= least && o.Stage.Zoom <= zoom, $"{where}: the words are {o.Stage.Zoom:0.00} times as large");
                        if (jobs > 0) Write(Picture(o, up, (width, height, scale), Wallpaper(), 1), Path.Combine(pictures, $"large-overlay-{width}.png"));
                    }
            });
        });

        await on.Story("a text size or a contrast theme that is chosen while Onyx runs is taken on, and nothing else redraws it", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async _ =>
            {
                var (changes, own) = (0, new Dictionary<string, string> { ["Window"] = "#000000", ["WindowText"] = "#FFFFFF", ["HotTrack"] = "#8080FF", ["Highlight"] = "#D6B4FD" });
                Look.Changed += () => changes++;
                var settings = Window(owner, "Keys");
                var box = new AskBox();
                async Task Now(int count, double zoom, Color ink, string what)
                {
                    Look.Reread();
                    // The settings are built again after the click that asked for it.
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Expect(changes == count, $"{what}: {changes} changes");
                    // The box is a window and grows. The pages have the room of the console, and only what is in them grows.
                    Expect(box.Width == Math.Min((AskBox.Wide + 2 * Plate.Room) * zoom, SystemParameters.WorkArea.Width), $"{what}: {box.Title} is {box.Width} wide");
                    foreach (var w in new ContentControl[] { settings, box })
                        Expect(((FrameworkElement)w.Content).LayoutTransform.Value.M11 == zoom && ((SolidColorBrush)w.Foreground).Color == ink, $"{what}: {w.GetType().Name} did not take it on");
                    Lay((FrameworkElement)settings.Content, Wide);
                    Expect(Texts(settings.Content).Any(t => t.Text == "Dictation key"), what + ": the settings show another page");
                }
                var dark = Color.FromRgb(0xD8, 0xF8, 0xFF);
                await Now(0, 1, dark, "nothing");
                Look.TextSize = () => 1.5; await Now(1, 1.5, dark, "larger text");
                await Now(1, 1.5, dark, "the same again");
                (Look.Contrast, Look.Theirs) = (() => true, name => System.Drawing.ColorTranslator.FromHtml(own[name])); await Now(2, 1.5, Color.FromRgb(0xFF, 0xFF, 0xFF), "a contrast theme");
                own["WindowText"] = "#FFEE32"; await Now(3, 1.5, Color.FromRgb(0xFF, 0xEE, 0x32), "another contrast theme");
                (Look.Contrast, Look.TextSize) = (() => false, () => 1); await Now(4, 1, dark, "back");
                settings.Close();
            });
        });

        await on.Story("several jobs have a line each in the bar, and what is said besides them stands in the middle", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async e =>
            {
                var o = new Overlay();
                long time = 0;
                o.Clock = () => time;
                (IReadOnlyList<string> Middle, IReadOnlyList<string> Bar) See()
                {
                    var up = o.Draw(e, null);
                    Lay(o, up, Screens[1]);
                    return (up.Middle ? Says(o.Stage) : Array.Empty<string>(), up.Bar ? Says(o.Bar) : Array.Empty<string>());
                }
                void Is(string what, string[] middle, string[] bar) { var now = See(); Same(middle, now.Middle, what + ", the middle"); Same(bar, now.Bar, what + ", the bar"); }
                // The signs whose ring runs.
                int Pulsing() => All<Ellipse>(o.Bar.Content).Count(d => d.RenderTransform is ScaleTransform { HasAnimatedProperties: true });
                e.Finish("Opened Notepad.");
                e.Lines = Jobs.Take(1).ToList();
                Is("one job", new[] { "Opened Notepad." }, Array.Empty<string>());
                e.Lines = Jobs.Take(2).ToList();
                Is("two jobs and a result", new[] { "Opened Notepad." }, new[] { "Sheet   thinking", "YouTube   working" });
                Expect(Pulsing() == 0, "it pulses though no job uses the PC");
                e.Lines = Jobs.Append(new JobLine("Fifth", Doing.Waiting)).ToList();
                Is("more than four", new[] { "Opened Notepad." }, new[] { "Sheet   thinking", "YouTube   working", "Respond   3 of 9 sent · 1 needs you", "Discord   waiting for a pause" });
                Expect(Pulsing() == 1, $"{Pulsing()} rings run, and one job uses the PC");
                e.Heard("which Ali");
                while (e.Running) await Task.Delay(10);
                // The engine draws its own jobs now.
                e.Lines = Jobs.ToList();
                Is("an open question", new[] { "Which Ali, Hassan or Reda?" }, new[] { "Sheet   thinking", "YouTube   working", "Respond   3 of 9 sent · 1 needs you", "Discord   waiting for a pause" });
                e.Stop(); e.EndListening(null); e.Lines = Jobs.ToList(); time += 20_000;
                Expect(!e.Visible && See() is { Middle.Count: 0, Bar.Count: 4 }, "the jobs left the bar with the words");
                o.Draw(e, "The microphone is used by another app");
                Expect(Says(o.Bar).Count == 4, "hands-free takes a line from the jobs");
                e.Lines = JobsLater;
                Is("the other states", Array.Empty<string>(), new[] { "Sheet   done", "Respond   needs you: check if it went out", "Discord   waiting: after Sheet", "تقرير   working" });
                e.Lines = new[] { new JobLine(string.Join(' ', Enumerable.Repeat("a very long name", 10)), Doing.Working), Jobs[1] };
                See();
                Expect(o.Bar.Glass.ActualWidth <= 760 && o.Bar.Glass.ActualHeight <= 110, $"a long name makes the bar {o.Bar.Glass.ActualWidth} x {o.Bar.Glass.ActualHeight}");
                e.Lines = Array.Empty<JobLine>();
                Expect(Where(o.Draw(e, null)) == "", "no job, and the bar stays");
                // Hands-free is open for hours: a small sphere, no words and no warning.
                Expect(o.Draw(e, "Listening").Bar && !Says(o.Bar).Any() && o.Bar.Open.Face == Face.Hears, "hands-free at rest is more than its small sphere: " + string.Join(", ", Says(o.Bar)));
            });
        });

        await on.Story("a text stays in the middle until it was read and spoken, goes to the bar when they type or click on, and never comes back by itself", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async e =>
            {
                Overlay o = null!;
                long time = 0;
                var (did, typing, saying) = (new List<(long At, His What)>(), false, new List<string>());
                void Anew()
                {
                    e.Stop(); e.EndListening(null); did.Clear(); saying.Clear(); typing = false; time += 100_000;
                    o = new Overlay { Clock = () => time, Saying = () => saying, Typing = () => typing, Did = since => did.Where(d => d.At >= since).Aggregate(His.None, (all, d) => all | d.What) };
                    o.Follow(e);
                }
                // After so many seconds: what stands in the middle, and what in the bar.
                void After(double seconds, string middle, string bar = "")
                {
                    time += (long)(seconds * 1000);
                    var up = o.Draw(e, null);
                    Expect(((up.Middle ? o.Stage.Words.Text : ""), up.Bar ? o.Bar.Words.Text : "") == (middle, bar), $"after {time % 100_000 / 1000.0:0.0} s: “{o.Stage.Words.Text}” is {(up.Middle ? "" : "not ")}in the middle, “{o.Bar.Words.Text}” is {(up.Bar ? "" : "not ")}in the bar; wanted “{middle}” and “{bar}”");
                }
                void Tells(Tell kind, string text) { e.Finish(text); ((Action<Tell, string>)typeof(Engine).GetField(nameof(Engine.Told), BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(e)!)(kind, text); }
                void Hides() => typeof(Engine).GetMethod("Hide", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, null);
                const string Answer = "It is three.", Question = "Which Ali, Hassan or Reda?";

                // Read: at least two seconds, whatever the engine hides before that.
                Anew(); Tells(Tell.Answer, Answer); After(0, Answer); Hides(); After(1.9, Answer); After(0.4, "");
                // Spoken: until the voice is through, also one that waits behind another text.
                Anew(); saying.AddRange(new[] { "Another.", Answer }); Tells(Tell.Answer, Answer); After(0, Answer); Hides(); After(6, Answer); saying.RemoveAt(0); After(6, Answer); saying.Clear(); After(0.5, Answer); After(0.3, "");
                // What went wrong of one of several jobs is said without its name, and stands there with it.
                Anew(); saying.Add("No answer."); e.Finish("Sheet: No answer.", failed: true); After(0, "Sheet: No answer."); Hides(); After(9, "Sheet: No answer.");
                // They type or click on: out of the way at once, and there it stays.
                foreach (var hand in new[] { His.Key, His.Click })
                {
                    Anew(); Tells(Tell.Answer, Answer); After(0, Answer); time += 300; did.Add((time, hand)); After(0, "", Answer); After(1.4, "", Answer);
                    if (hand == His.Key) { Anew(); Tells(Tell.Question, Question); After(0, Question); time += 300; did.Add((time, hand)); After(0, "", Question); After(3, "", Question); }
                }
                // Clicked just before: that was no answer to it. Typed just before: they are still at it.
                Anew(); did.Add((time, His.Click)); time += 500; Tells(Tell.Answer, Answer); After(0, Answer);
                Anew(); did.Add((time, His.Key)); time += 500; Tells(Tell.Answer, Answer); After(0, "", Answer);
                Anew(); did.Add((time, His.Key)); time += 2000; Tells(Tell.Answer, Answer); After(0, Answer);
                // The wheel moves nothing out of the way: people scroll while they read.
                Anew(); Tells(Tell.Answer, Answer); did.Add((time + 1, His.Wheel)); After(0.1, Answer);
                // The box to type in stands in the middle itself.
                Anew(); typing = true; Tells(Tell.Answer, Answer); After(0, "", Answer);
                // The next text begins in the middle again.
                Tells(Tell.Answer, "It is four."); typing = false; After(0, "It is four.");
                // What only says that it was done does not need the middle.
                Anew(); Tells(Tell.Answer, "Done."); After(0, "", "Done.");
                // A question goes down to the bar after a while and is not forgotten there.
                Anew(); e.Heard("which Ali");
                while (e.Running) await Task.Delay(10);
                After(0, Question); After(11, Question); After(2, "", Question); After(60, "", Question);
                // They answer: their eyes are on it again.
                e.BeginListening(); After(0, Question); e.EndListening(null); After(1, Question);
                // Their own words: the newest are what they look for.
                Anew(); e.BeginListening(); e.Hearing(string.Join(' ', Enumerable.Range(1, 200).Select(i => "word" + i))); o.Draw(e, null);
                Expect(o.Stage.Words.Text.EndsWith("word200") && o.Stage.Words.Text.Split(' ').Length is > 40 and <= 61, "of two hundred words the middle shows " + o.Stage.Words.Text);
            });
        });

        await on.Story("through a whole request the middle comes and goes once, their words stay for a moment, and nothing is said in two places", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Calculator", "calc.exe"), new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
            using var rig = await Rig.Start(desk, new ScriptedBrain(async t => { await Task.Delay(150); return t.N == 1 ? "open Notepad\nlook" : "say \"The notes are there, three of them.\"\ndone"; }), new Settings());
            var film = new List<(long At, string Middle, string Bar)>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await rig.Do(e =>
            {
                NewLook("dark");
                Look.Motion = () => true;
                var o = new Overlay { Clock = () => clock.ElapsedMilliseconds };
                o.Follow(e);
                void Picture()
                {
                    var up = o.Draw(e, null);
                    var now = (up.Middle ? o.Stage.Words.Text : "", up.Bar ? o.Bar.Words.Text : "");
                    if (film.Count == 0 || (film[^1].Middle, film[^1].Bar) != now) film.Add((clock.ElapsedMilliseconds, now.Item1, now.Item2));
                }
                // As the app does it: once for all that changes in one go.
                e.Changed += () => Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Render, Picture);
                var often = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                often.Tick += (_, _) => Picture();
                often.Start();
                e.BeginListening();
            });
            // On a busy PC the first words came before the first picture.
            await rig.Until(_ => film.Count > 0, "the first picture");
            foreach (var part in new[] { "Bring", "Bring up", "Bring up my notes" }) { await rig.Do(e => e.Hearing(part)); await Task.Delay(60); }
            await rig.Do(e => { e.EndListening(null); e.Heard("Bring up my notes"); });
            await rig.Idle();
            await Task.Delay(2500);
            await rig.Until(e => !e.Visible, "the result to go");
            await Task.Delay(300);
            var seen = await rig.Get(_ => film.ToList());
            var told = string.Join("\n  ", seen.Select(f => $"{f.At,5}  {f.Middle}  |  {f.Bar}"));
            Expect(seen.All(f => f.Middle.Length == 0 || f.Middle != f.Bar), "the same words stand in two places:\n  " + told);
            var comes = seen.Zip(seen.Skip(1)).Count(p => p.First.Middle.Length == 0 && p.Second.Middle.Length > 0);
            Expect(comes <= 1 && seen[0].Middle == "Listening" && seen[^1] is { Middle: "", Bar: "" }, $"the middle came back {comes} times:\n  {told}");
            var words = seen.FindIndex(f => f.Middle == "Bring up my notes");
            var after = seen.FindIndex(words, f => f.Middle != "Bring up my notes");
            Expect(seen[after].At - seen[words].At >= 850, $"their words stood there for {seen[after].At - seen[words].At} ms:\n  {told}");
            Expect(seen.Any(f => f.Middle == "The notes are there, three of them."), "the result never stood in the middle:\n  " + told);
            Expect(!seen.Any(f => f.Bar.StartsWith("The notes are")), "the result stood in the bar first:\n  " + told);
        });

        await on.Story("listening, working, asking, done and an error each look different, also in grey, and an error is an ember and not cold", async () =>
        {
            foreach (var theme in new[] { "dark" })
            {
                using var owner = await Owner.Start(theme);
                await await owner.Rig.Get<Task>(async e =>
                {
                    // Without movement every state has to have its own form.
                    Look.Motion = () => false;
                    var o = new Overlay();
                    long time = 0;
                    o.Clock = () => time;
                    var seen = new List<(string State, Face Shape)>();
                    foreach (var radius in new[] { 54.0, 18 }) Apart(radius, theme);
                    void See(string state, bool wrong = false)
                    {
                        time += 10_000;
                        var up = o.Draw(e, null);
                        Expect(up.Middle || up.Bar, state + ": nothing is shown");
                        Lay(o, up, Screens[0]);
                        var orb = up.Middle ? o.Stage.Orb : o.Bar.Orb;
                        foreach (var radius in new[] { 54.0, 18 })
                        {
                            var each = new Orb(radius);
                            var dots = Dots(each, orb.Face).Where(c => Contrast(c, Stops(Look.Shade("Panel"))[0]) >= 3).ToList();
                            Expect(dots.Count > 60, $"{state}: only {dots.Count} points of light of the sphere can be seen");
                            Expect(dots.All(c => c.R > c.B * 1.3) == wrong && dots.Any(c => c.R > c.B * 1.1) == wrong, $"{state}: the light has the wrong colour");
                        }
                        seen.Add((state, orb.Face));
                    }
                    async Task Over(string words) { e.Heard(words); while (e.Running) await Task.Delay(10); }
                    e.BeginListening(); See("listening");
                    e.Transcribing(); See("reading the words"); e.EndListening(null);
                    e.Heard("which Ali"); See("working");
                    while (e.Running) await Task.Delay(10);
                    See("asking");
                    // A new wish leaves the question open.
                    e.Stop();
                    await Over("open Notepad"); See("done");
                    await Over("this breaks"); See("error", wrong: true);
                    Expect(seen.Select(s => s.Shape).Distinct().Count() == 5 && seen[1].Shape == seen[2].Shape, "two states look the same: " + string.Join(" | ", seen));
                    // Nothing came of these either. Speech that asks to hear it again asks.
                    await Over("mumble mumble"); See("not done", wrong: true);
                    e.EndListening("I did not catch that. Try again."); See("not heard", wrong: true);
                    e.EndListening("Say that again?"); See("asked again");
                    Same(new[] { seen[5].Shape, seen[5].Shape, seen[3].Shape }, seen.Skip(6).Select(s => s.Shape), "states");
                    static double Hue(Brush b) { var c = ((SolidColorBrush)b).Color; return System.Drawing.Color.FromArgb(c.R, c.G, c.B).GetHue(); }
                    var apart = Math.Abs(Hue(Look.Warn) - Hue(Look.Accent));
                    Expect(Math.Min(apart, 360 - apart) > 45, $"{theme}: an error has the colour of the accent");
                });
            }
        });

        await on.Story("every setting has its line on its page, what is gone is gone, and every control has a name for a screen reader", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                var titles = new List<string>();
                foreach (var (name, content, width, least) in Windows(owner))
                {
                    Lay(content, width, least);
                    foreach (var c in All<Control>(content).Where(c => c.TemplatedParent is null && c is ButtonBase or ComboBox or TextBox or PasswordBox))
                        Expect(UIElementAutomationPeer.CreatePeerForElement(c)!.GetName().Trim().Length > 0, $"{name}: a {c.GetType().Name} has no name");
                    if (Pages.Contains(name))
                    {
                        // The names of the panels and of the lines in them, whatever they are drawn with.
                        titles.Add(name + ": " + string.Join(", ", All<FrameworkElement>(content).Where(t => t is TextBlock or Caps && Seen(t) && System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level2).Select(AutomationName)));
                        // The tabs are the heading: the chosen one is it, and a screen reader hears its place with it.
                        var place = Leaves.Single(l => l.Page == name).Place;
                        var head = All<Caps>(content).Single(c => Seen(c) && System.Windows.Automation.AutomationProperties.GetHeadingLevel(c) == System.Windows.Automation.AutomationHeadingLevel.Level1);
                        Expect(head.Text == name.ToUpperInvariant() && AutomationName(head) == (place == name ? head.Text : place + ", " + name), $"{name} has the heading “{AutomationName(head)}”");
                        // The tray menu has no line for it any more, so this is the only way to the logs.
                        Expect(All<Button>(content).Any(b => AutomationName(b) == "Open logs folder" && b.IsEnabled && Seen(b) && Clear(b, content) > 0), "there is no way to the logs");
                    }
                    foreach (var gone in new[] { "Theme", "Onyx light", "Only act on words that start with “Onyx”", "Saying “Onyx” turns hands-free on", "Update", "Usage data" })
                        Expect(!Texts(content).Select(t => t.Text).Concat(All<Control>(content).Select(AutomationName)).Contains(gone), $"{name} still has “{gone}”");
                }
                // The AI is ready here, so its card says that it is in use and no line repeats it.
                Same(new[] { "Mind: Who thinks, Set it up, Paid by, What it sees, Let it see the screen", "Mega: What to say, Mega's voice, Talk together, The longest talk, Last tasks", "Rules: New rule, Your rules", "Names: New name, Names it knows", "Facts: New fact, What it knows", "History: What you asked",
                    "Status: State, Microphone, How it listens, Mute, Requests", "Audio: Listening, Microphone, Only my voice, Speech engine, Speaking, Spoken replies, Voice, Humour, New notifications, Greeting at start", "Keys: Keyboard, What they do, Talk key, Dictation key, Type a request", "Recordings: Test sessions, How long, Missed commands, Where they are" }.Select(t => t.ToUpperInvariant()), titles.Select(t => t.ToUpperInvariant()), "lines");
                // The owner, 26 December: two modes by name, and what each of them does.
                var voice = string.Join(" ", Texts(Window(owner, "Status").Content).Select(t => t.Text));
                Expect(voice.Contains("Push to Talk: only while you hold the talk key. Open Mic: all the time, no name needed.", StringComparison.Ordinal) && !voice.Contains("Say “Onyx”", StringComparison.Ordinal), "Status does not say when it hears: " + voice);
                Expect(Texts(Window(owner, "Mind").Content).Any(t => t.Text.StartsWith("The text you are working on goes to the AI you chose.", StringComparison.Ordinal)), "the privacy line is missing");
            });
        });

        await on.Story("the keys for typing a request: the ones that work are chosen, and without any the words say what to do", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                void Now(int? works, string? taken)
                {
                    foreach (var (name, value) in new (string, object?)[] { ("typeCombo", works is { } n ? Desktop.TypeCombos[n] : null), ("typeComboTaken", taken) })
                        typeof(Main).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(owner.Main, value);
                }
                void Shows(HudPages w, string? chosen, string words)
                {
                    w.Refresh();
                    Again(w.Content);
                    var list = Find<ComboBox>(w.Content, "Type a request");
                    Same(Desktop.TypeCombos.Select(c => c.Name), list.Items.Cast<ComboBoxItem>().Select(i => (string)i.Content), "keys on offer");
                    Expect((list.SelectedItem as ComboBoxItem)?.Content as string == chosen, $"chosen is {(list.SelectedItem as ComboBoxItem)?.Content}, not {chosen}");
                    Expect(Texts(w.Content).Any(t => t.Text.Contains(words, StringComparison.Ordinal)), $"it does not say “{words}”");
                    Same(chosen is null ? new[] { "None free" } : new[] { chosen }, Texts(list).Where(t => Seen(t)).Select(t => t.Text), "in the list stands");
                }
                // The keys that are lit carry their names: the one to talk, the one to dictate and the ones to type.
                void Lit(HudPages w, params string[] names) => Same(names.Order(), All<Board>(w.Content).Single().Legends.Order(), "lit keys");
                var keys = Window(owner, "Keys");
                Shows(keys, null, "Right-click the Onyx icon next to the clock and choose Type a request"); Lit(keys, "Ctrl");
                Now(0, null); Shows(keys, "Ctrl+Alt+Space", "Press Ctrl+Alt+Space and write"); Lit(keys, "Ctrl", "Ctrl", "Alt", "Space");
                owner.Settings.DictateKey = "f13"; keys.Refresh(); Lit(keys, "Ctrl", "F13", "Ctrl", "Alt", "Space");
                Now(1, "Ctrl+Alt+Space"); Shows(keys, "Ctrl+Space", "Another app uses Ctrl+Alt+Space. Press Ctrl+Space and write");
                Expect(owner.Settings.TypeHotkey == "ctrl+alt+space", "showing the keys that work changed the ones the owner chose");
                Pick(keys.Content, "Type a request", "Win+Alt+Space");
                Expect(Settings.Load().TypeHotkey == "win+alt+space", "other keys cannot be chosen");
            });
        });

        await on.Story("the speech engines stand behind “Change”, say what was measured, and recommend none that was worse", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                foreach (var content in new[] { Window(owner, "Audio").Content, new HudPages(owner.Main, true).Content })
                {
                    Again(content);
                    const string Best = "Cohere";
                    Expect(!All<RadioButton>(All<SpeechSetupPanel>(content).Single()).Any(r => Seen(r) && (r.Style == Look.Style("Chip") || r.Style == Look.Style("Choice"))), "the engines show before anyone asked");
                    Click(content, "Change the speech engine");
                    Expect(Seen(Find<RadioButton>(content, Best)), "“Change” shows no engines");
                    Again(content);
                    // A line each, one below the other, and each says what it is good for.
                    var lines = new[] { "Parakeet", "Whisper", Best }.Select(n => Find<RadioButton>(content, n)).Select(r => (At: Place(r, content), Words: string.Join(" ", Texts(r).Select(t => t.Text)))).ToList();
                    Expect(lines.Zip(lines.Skip(1)).All(p => p.Second.At.Top >= p.First.At.Bottom - 0.01 && p.Second.At.Left == p.First.At.Left), "the engines are no lines: " + string.Join(", ", lines.Select(l => l.At)));
                    Same(new[] { "Parakeet English. Needs no graphics card.", "Whisper English. The smallest download.", "Cohere The most accurate. English and Arabic. Needs a graphics card." }, lines.Select(l => l.Words), "engines");
                    foreach (var words in Texts(content).Select(t => t.Text)) Expect(!words.Contains("recommend", StringComparison.OrdinalIgnoreCase), $"it says “{words}”");
                    Click(content, "Change the speech engine");
                    Expect(!Seen(Find<RadioButton>(content, Best)), "they stay open");
                }
            });
        });

        await on.Story("the app calls itself Onyx, in every window and title", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                foreach (var (name, content, width, least) in Windows(owner))
                {
                    Lay(content, width, least);
                    foreach (var t in Texts(content).Select(t => t.Text).Concat(All<Caps>(content).Select(c => c.Text)).Concat(All<Control>(content).Where(c => c.TemplatedParent is null && c is ButtonBase or TextBox).Select(AutomationName)))
                        Expect(!t.Contains("Dive", StringComparison.OrdinalIgnoreCase) && !t.Contains("Rush", StringComparison.OrdinalIgnoreCase), $"{name} says “{t}”");
                }
                static void Nothing() { }
                // The welcome is no window of its own any more: its name is its heading.
                var welcome = (FrameworkElement)new HudPages(owner.Main, true).Content;
                Again(welcome);
                Expect(string.Join(" ", All<Caps>(welcome).Where(c => Seen(c)).Select(c => c.Text)).Contains("WELCOME TO ONYX", StringComparison.Ordinal), "the welcome does not say to what");
                Same(new[] { "Onyx", "Onyx menu", "Onyx", "Onyx" },
                    new Window[] { new Deck(owner.Main), new TrayMenu(new(null, Hears(false), null), false, Hears, false, Nothing, Nothing, Nothing, Nothing), new Stage(), new Bar() }.Select(w => w.Title), "titles");
            });
        });

        await on.Story("the icon is a sphere of dots on a round dark ground in every size, each dot stands alone, and at 16 pixels it is no plain disc", () =>
        {
            foreach (var (size, least, most) in new[] { (16, 12, 20), (20, 12, 20), (24, 12, 20), (32, 12, 20), (48, 21, 99), (256, 0, 0) })
            {
                using var drawn = Tray.Mark(size);
                // Windows takes the largest one by itself; this class cannot.
                if (size < 256)
                {
                    using var stream = typeof(Tray).Assembly.GetManifestResourceStream("Onyx.ico")!;
                    using var icon = new System.Drawing.Icon(stream, size, size);
                    using var kept = icon.ToBitmap();
                    Expect(kept.Width == size, $"there is no icon of {size} pixels, only {kept.Width}");
                    for (var x = 0; x < size; x++)
                        for (var y = 0; y < size; y++)
                        {
                            var (a, b) = (kept.GetPixel(x, y), drawn.GetPixel(x, y));
                            Expect(Math.Abs(a.R - b.R) < 9 && Math.Abs(a.G - b.G) < 9 && Math.Abs(a.B - b.B) < 9 && a.A == b.A || a.A < 40, $"Onyx.ico is not the drawing at {x},{y} of {size}: {a}, {b}");
                        }
                }
                foreach (var wrong in new[] { false, true })
                {
                    using var mark = Tray.Mark(size, wrong);
                    System.Drawing.Color At(int x, int y) => x < 0 || y < 0 || x >= size || y >= size ? default : mark.GetPixel(x, y);
                    var ground = Color.FromRgb(0x02, 0x0F, 0x15);
                    Expect(At(0, 0).A == 0 && At(size - 1, size - 1).A == 0 && At(size / 2, 0).A > 0 && At(0, size / 2).A > 0, $"at {size} the ground is not round");
                    double Light(int x, int y) => At(x, y) is { A: > 250 } c ? Contrast(Color.FromRgb(c.R, c.G, c.B), ground) : 0;
                    // A dot: as bright a pixel as any beside it, 3 to 1 on the ground at least. Of equal ones only the first counts.
                    var dots = (from x in Enumerable.Range(0, size) from y in Enumerable.Range(0, size) where Light(x, y) >= 3
                        && (from i in Enumerable.Range(-1, 3) from j in Enumerable.Range(-1, 3) where (i, j) != (0, 0) select Light(x + i, y + j) - Light(x, y) is var more && (more < 0 || more == 0 && (i, j).CompareTo((0, 0)) > 0)).All(b => b) select (x, y)).Count();
                    var dark = (from x in Enumerable.Range(0, size) from y in Enumerable.Range(0, size) where Light(x, y) is > 0 and < 1.6 select 1).Count();
                    if (size < 256) Expect(dots >= least && dots <= most, $"at {size} pixels {dots} dots can be told apart, not {least} to {most}");
                    Expect(dark > size * size / 4, $"at {size} pixels only {dark} are dark between the dots");
                    var c = At(size / 2, size / 2);
                    Expect(wrong ? c.R > c.B + 80 : c.B > c.R + 20, $"at {size}, {(wrong ? "trouble" : "calm")}: the light is {c}");
                }
            }
            return Task.CompletedTask;
        });

        await on.Story("a changed control on any page changes the saved settings at once, and a circle closes for it, which a screen reader hears as “Saved”", async () =>
        {
            using var owner = await Owner.Start("dark", openMic: true);
            // Whatever voices this PC has.
            var tools = HumanVoice.Tools;
            HumanVoice.Tools = Path.Combine(Settings.Folder, "tools");
            foreach (var file in new[] { "audio-cpp/audiocpp_server.exe", "models/qwen-tts/qwen3-tts-12hz-1.7b-base-q8_0_v2.gguf", "voices/warm-woman.wav" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(HumanVoice.Tools, file))!);
                File.WriteAllText(Path.Combine(HumanVoice.Tools, file), "");
            }
            try { await owner.Do(() =>
            {
                var w = Window(owner, "Status");
                // Each one at once: a later save writes them all.
                void Kept(string what, Func<Settings, bool> right)
                {
                    Expect(right(Settings.Load()), what + " was not saved");
                    var circle = All<Saved>(w.Content).Single();
                    Expect(circle is { Visibility: Visibility.Visible, Opacity: 1 } && AutomationName(circle) == "Saved", what + ": no circle");
                    circle.Visibility = Visibility.Hidden;
                }
                // Push to Talk first: with Open Mic, saving anything may open the real microphone.
                Choose(w.Content, "Push to Talk"); Kept("Push to Talk", s => !s.OpenMic);
                Flip(w.Content, "Mute", true); Kept("mute", s => s.Muted && !s.OpenMic);
                Flip(w.Content, "Mute", false); Kept("no mute", s => !s.Muted);
                To(w.Content, "Audio");
                Flip(w.Content, "Spoken replies", false); Kept("spoken replies", s => !s.Speak);
                // The voice that Mega has is marked in the list: whoever takes it gives Mega the other one.
                Same(new[] { "Warm woman", "British butler", "Emma · Mega" }, Find<ComboBox>(w.Content, "Voice").Items.Cast<ComboBoxItem>().Select(i => (string)i.Content), "voices");
                Pick(w.Content, "Voice", "Emma · Mega"); Kept("Emma", s => s.Voice == "emma");
                Pick(w.Content, "Voice", "Warm woman"); Kept("the warm woman", s => s.Voice == "warm-woman");
                foreach (var wit in new[] { "Calm", "Witty", "Butler", "Unhinged" }) { Choose(w.Content, wit); Kept(wit, s => s.Humour == wit.ToLowerInvariant()); }
                Flip(w.Content, "New notifications", false); Kept("the notifications", s => !s.Notices);
                Flip(w.Content, "Greeting at start", false); Kept("the greeting", s => !s.Greets);
                To(w.Content, "Mind");
                Flip(w.Content, "Let it see the screen", false); Kept("pictures", s => !s.Pictures);

                To(w.Content, "Audio");
                Click(w.Content, "Change the speech engine");
                Choose(w.Content, "Cohere"); Kept("the speech engine", s => s.Engine == "cohere");
                Choose(w.Content, "Arabic"); Kept("the language", s => s.SpeechLanguage == "ar");
                var mics = Find<ComboBox>(w.Content, "Microphone");
                mics.Items.Add(new ComboBoxItem { Content = "Another microphone", Tag = "another" });
                mics.SelectedIndex = mics.Items.Count - 1; Kept("the microphone", s => s.MicDevice == "another");
                mics.SelectedIndex = 0; Kept("the usual microphone", s => s.MicDevice is null);

                To(w.Content, "Keys");
                Pick(w.Content, "Talk key", "Caps Lock"); Kept("the talk key", s => s.Hotkey == "capslock");
                Pick(w.Content, "Dictation key", "F13"); Kept("the dictation key", s => s.DictateKey == "f13");
                Pick(w.Content, "Talk key", "F13"); Kept("the talk key", s => s is { Hotkey: "f13", DictateKey: "" });
                Expect(!Find<ComboBox>(w.Content, "Dictation key").Items.Cast<ComboBoxItem>().Any(i => (string)i.Tag == "f13"), "the talk key is still offered for dictation");
                Pick(w.Content, "Type a request", "Ctrl+Shift+Space"); Kept("the keys to type", s => s.TypeHotkey == "ctrl+shift+space");

                To(w.Content, "Names");
                Set(w.Content, "New name", "  Fahad ");
                Click(w.Content, "Add name"); Kept("a new name", s => s.Words is ["Maiz", "Khaled", "مايز", "Fahad"]);
                Click(w.Content, "Delete: Maiz"); Kept("a name less", s => s.Words is ["Khaled", "مايز", "Fahad"]);
            }); }
            finally { HumanVoice.Tools = tools; }
        });

        await on.Story("the mouse wheel scrolls the page and never changes a setting", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                foreach (var (place, what) in new[] { ("Keys", "Talk key"), ("Keys", "Dictation key"), ("Keys", "Type a request"), ("Audio", "Microphone"), ("Names", "Delete: Maiz") })
                {
                    var page = (FrameworkElement)Window(owner, place).Content;
                    page.Measure(new Size(Wide, 240)); page.Arrange(new Rect(0, 0, Wide, 240)); page.UpdateLayout();
                    var at = Find<Control>(page, what);
                    if (what == "Microphone") ((ComboBox)at).Items.Add(new ComboBoxItem { Content = "Another microphone", Tag = "another" });
                    var scroll = All<ScrollViewer>(page).FirstOrDefault(s => s.ScrollableHeight > 60 && s.IsAncestorOf(at)) ?? throw new Unexpected($"{what}: its page cannot scroll, {string.Join(", ", All<ScrollViewer>(page).Where(s => s.IsAncestorOf(at)).Select(s => s.ScrollableHeight))}");

                    // A list that was just used keeps the keyboard. No window is shown here, so WPF's flag for it is set by hand.
                    var flags = typeof(UIElement).Assembly.GetType("System.Windows.CoreFlags")!;
                    typeof(UIElement).GetMethod("WriteFlag", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(at, new[] { Enum.Parse(flags, "IsKeyboardFocusWithinCache"), true });
                    scroll.ScrollToTop(); page.UpdateLayout();
                    Wheel(at, -120); page.UpdateLayout();
                    var name = AutomationName(at);
                    Expect(owner.Settings is { Hotkey: "rightctrl", DictateKey: "", MicDevice: null, TypeHotkey: "ctrl+alt+space" }, $"{name}: scrolling chose {owner.Settings.Hotkey}, {owner.Settings.DictateKey}, {owner.Settings.MicDevice}, {owner.Settings.TypeHotkey}");
                    Expect(scroll.VerticalOffset > 0, $"{name}: the page did not scroll");
                }
            });
        });

        await on.Story("each line of the tray menu does its job, with the keyboard too, and Escape closes it", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                var did = new List<string>();
                TrayMenu Menu()
                {
                    var m = new TrayMenu(new("Ctrl+Alt+Space", Hears(false), null), false, on => { did.Add("open mic " + on); return Hears(on); }, false, () => did.Add("mute"), () => did.Add("type"), () => did.Add("settings"), () => did.Add("quit"));
                    new WindowInteropHelper(m).EnsureHandle();
                    m.Closed += (_, _) => did.Add("closed");
                    Lay((FrameworkElement)m.Content, MenuWide);
                    return m;
                }
                static void Key(Window m, UIElement at, System.Windows.Input.Key key) =>
                    at.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, HwndSource.FromHwnd(new WindowInteropHelper(m).Handle)!, 0, key) { RoutedEvent = at == m ? UIElement.PreviewKeyDownEvent : UIElement.KeyDownEvent });

                Same(new[] { "Push to Talk", "Open Mic", "Mute the microphone", "Type a request, Ctrl+Alt+Space", "Settings", "Quit" }, All<ButtonBase>(Menu().Content).Where(b => b.TemplatedParent is null).Select(AutomationName), "the menu, from the top");
                foreach (var line in new[] { "Mute the microphone", "Type a request, Ctrl+Alt+Space", "Settings", "Quit" })
                    Find<Button>(Menu().Content, line).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Same(new[] { "closed", "mute", "closed", "type", "closed", "settings", "closed", "quit" }, did, "lines");
                did.Clear();
                var menu = Menu();
                // The arrows choose, as in any list of radio buttons.
                void Arrow(string at, System.Windows.Input.Key key) { var r = Find<RadioButton>(menu.Content, at); r.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, HwndSource.FromHwnd(new WindowInteropHelper(menu).Handle)!, 0, key) { RoutedEvent = UIElement.PreviewKeyDownEvent }); }
                Arrow("Push to Talk", System.Windows.Input.Key.Right);
                Expect(Texts(menu.Content).Any(t => t.Text == "Just talk."), "the menu does not say at once how to talk now");
                Arrow("Open Mic", System.Windows.Input.Key.Left);
                Expect(All<Control>(menu.Content).Where(c => c.TemplatedParent is null && c is ButtonBase).All(c => c is { Focusable: true, IsTabStop: true }), "a line cannot be reached with the keyboard");
                Key(menu, menu, System.Windows.Input.Key.Escape);
                Same(new[] { "open mic True", "open mic False", "closed" }, did, "keys");
            });
        });

        await on.Story("the cards of the AIs stand in one order whichever is chosen, and none of them promises what is not so", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var ai = (FrameworkElement)Window(owner, "Mind").Content;
                foreach (var chosen in new[] { "Claude", "With an API key", "On this PC", "Claude" })
                {
                    Choose(ai, chosen);
                    Again(ai);
                    var at = new[] { "Claude", "With an API key", "On this PC" }.Select(n => Place(Find<RadioButton>(ai, n), ai)).ToList();
                    Expect(at[0].Right <= at[1].Left && at[1].Right <= at[2].Left && at.All(a => a.Top == at[0].Top && a.Size == at[0].Size), $"with {chosen} chosen they stand at {string.Join(", ", at)}");
                    var words = string.Join(" ", Texts(ai).Where(t => Seen(t)).Select(t => t.Text));
                    // Easel plans every picture with Claude, whichever AI is chosen.
                    Expect(!words.Contains("Nothing leaves", StringComparison.Ordinal) && !words.Contains("Everything stays", StringComparison.Ordinal) && words.Contains("Only drawing still asks Claude.", StringComparison.Ordinal), "it promises too much: " + words);
                    Expect(words.Contains("Claude still plans every picture you ask it to draw.", StringComparison.Ordinal) == (chosen != "Claude"), $"with {chosen} chosen: {words}");
                }
            });
        });

        await on.Story("every line of a list begins at the same left edge, Arabic too", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                foreach (var words in new[] { "open Discord", "ابعث رسالة إلى مايز وقل له أنا في الطريق", "افتح ديسكورد" }) Remember(owner.Rig.Engine, words, "Discord");
                foreach (var page in new[] { "History" })
                {
                    var content = (FrameworkElement)Window(owner, page).Content;
                    var size = Lay(content, Wide, High);
                    Expect(Texts(content).Count(t => Seen(t) && owner.Rig.Engine.History.Any(h => h.Done.Said == t.Text)) == 3, page + " does not show the three requests");
                    var picture = Draw(size, content);
                    var (pixels, across) = (Pixels(picture), picture.PixelWidth);
                    foreach (var t in Texts(content).Where(t => Seen(t) && owner.Rig.Engine.History.Any(h => h.Done.Said == t.Text)))
                    {
                        var at = Place(t, content);
                        var first = Enumerable.Range((int)(at.Left * 2), (int)(at.Width * 2)).First(x => Enumerable.Range((int)(at.Top * 2), (int)(at.Height * 2)).Any(y => (pixels[y * across + x] >> 8 & 255) > 0x90));
                        Expect(first / 2.0 - at.Left < 4, $"{page}: “{t.Text}” begins {first / 2.0 - at.Left} from the left edge");
                    }
                }
            });
        });

        await on.Story("another AI counts only after its button, and its key is never shown or put in the settings file", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                var ai = Window(owner, "Mind").Content;
                Expect(!All<TextBox>(ai).Any(t => AutomationName(t) == "Server address"), "the fields of another AI show though Claude is chosen");
                Choose(ai, "On this PC");
                Expect(owner.Settings.Model.Kind == ModelKind.Claude, "looking at the form changed the AI");
                Set(ai, "Server address", "http://192.168.1.5:11434/v1");
                Set(ai, "Model", "a-model");
                Click(ai, "Use this AI");
                Expect(owner.Settings.Model.Kind == ModelKind.Claude && Texts(ai).Any(t => t.Text.Contains("must run on this PC")), "a server elsewhere was taken as local");
                Choose(ai, "Ollama");
                Flip(ai, "This model accepts pictures", true);
                Click(ai, "Use this AI");
                Expect(Settings.Load().Model is { Kind: ModelKind.Local, Address: "http://localhost:11434/v1", Model: "a-model", Sees: true }, "the local AI was not saved");

                Choose(ai, "With an API key");
                Set(ai, "Model", "some-model");
                Click(ai, "Use this AI");
                Expect(owner.Settings.Model.Kind == ModelKind.Local, "an AI with no key was taken");
                All<PasswordBox>(ai).Single().Password = "sk-not-a-real-key";
                Click(ai, "Use this AI");
                Expect(All<PasswordBox>(ai).Single().Password.Length == 0 && Texts(ai).All(t => !t.Text.Contains("sk-not")), "the key stayed on screen");
                // Until keys can be kept, the choice is refused; after that it is taken.
                Expect(owner.Settings.Model.Kind == ModelKind.Api == (Secrets.Store.Get("api.openai.com") is not null), "an AI without its key");
                Expect(!Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains("sk-not-a-real-key")), "the key is in a file as text");
                Choose(ai, "Claude");
                Expect(Settings.Load().Model.Kind == ModelKind.Claude && !All<TextBox>(ai).Any(t => AutomationName(t) == "Server address"), "back to Claude");
            });
        });

        await on.Story("Claude is paid by the plan or by the owner's API key: the key counts after its button, and the plan at once", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                const string Made = "sk-ant-made-up-for-this-check";
                var server = new ModelChoice(ModelKind.Claude, ModelChoice.ClaudeApi).KeyName!;
                Secrets.Store.Delete(server);
                var ai = Window(owner, "Mind").Content;
                ModelChoice Kept() => Settings.Load().Model;
                bool Shown(string name) => All<Button>(ai).Any(b => AutomationName(b) == name && Seen(b));
                string Words() => string.Join(" | ", Texts(ai).Where(t => Seen(t)).Select(t => t.Text));
                Expect(Find<RadioButton>(ai, "My Claude plan").IsChecked == true && !Shown("Use this key") && !Seen(All<PasswordBox>(ai).Single()), "the plan is not what it begins with, or the key is asked for");
                Expect(Words().Contains("It uses your Claude plan or your API key.", StringComparison.Ordinal), "the card: " + Words());

                Choose(ai, "My API key");
                Expect(Shown("Use this key") && !Shown("Forget the key") && !All<TextBox>(ai).Any(t => AutomationName(t) is "Server address" or "Model") && !owner.Settings.Model.Paid, "looking at it changed the payment, or it asks for more than the key");
                Expect(Words().Contains("Billed to your Claude Console credit. The key is kept encrypted on this PC.", StringComparison.Ordinal), "the note: " + Words());
                Click(ai, "Use this key");
                Expect(!owner.Settings.Model.Paid && Words().Contains("Type the API key first.", StringComparison.Ordinal), "no key was taken as one: " + Words());

                All<PasswordBox>(ai).Single().Password = Made;
                Click(ai, "Use this key");
                Expect(owner.Settings.Model.Paid && Kept() is { Paid: true, Address: ModelChoice.ClaudeApi } && Secrets.Store.Get(server) == Made, "the key or the choice was not saved");
                Expect(All<PasswordBox>(ai).Single().Password.Length == 0 && !Words().Contains("Type the API key", StringComparison.Ordinal) && Shown("Forget the key"), "the key stayed on screen, or cannot be forgotten: " + Words());
                Expect(!Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains(Made, StringComparison.Ordinal)), "the key is in a file as text");

                // A look at another AI and back is no change of who pays.
                Choose(ai, "On this PC");
                Choose(ai, "Claude");
                Expect(Kept().Paid && Find<RadioButton>(ai, "My API key").IsChecked == true && Shown("Use this key"), "the card of Claude put it back on the plan");

                Choose(ai, "My Claude plan");
                Expect(Kept() is { Kind: ModelKind.Claude, Address: "", Paid: false } && !Shown("Use this key") && Secrets.Store.Get(server) == Made, "back on the plan, or the key is gone with it");
                Choose(ai, "My API key");
                Click(ai, "Use this key");
                Expect(Kept().Paid, "the saved key has to be typed again");
                object? Sessions() => typeof(Engine).GetField("pool", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner.Rig.Engine);
                var given = Sessions();
                Click(ai, "Forget the key");
                Expect(Secrets.Store.Get(server) is null && !Shown("Forget the key"), "the key was not forgotten");
                Expect(given is not null && Sessions() != given, "the sessions that were given the key still run");
            });
        });

        await on.Story("the history shows the requests, newest first; one can be taken out, and Clear asks once and then empties it", async () =>
        {
            using var owner = await Owner.Start("dark");
            foreach (var words in new[] { "which Ali", "open Notepad", "this breaks" }) await owner.Rig.Say(words);
            await await owner.Rig.Get<Task>(async e =>
            {
                Look.Motion = () => false;
                var w = Window(owner, "History");
                var said = Texts(w.Content).Select(t => t.Text).ToList();
                Expect(said.IndexOf("open Notepad") is > 0 and var first && said.IndexOf("which Ali") > first, "history: " + string.Join(" | ", said));
                Expect(said.Any(t => t.Contains("Which Ali, Hassan or Reda?")), "the answer is missing");
                Click(w.Content, "Delete: open Notepad");
                w.Refresh(); Again(w.Content);
                Same(new[] { "this breaks", "which Ali" }, e.History.Reverse().Select(h => h.Done.Said), "kept");
                Expect(!Texts(w.Content).Any(t => t.Text == "open Notepad"), "it still stands there");
                bool Asks() => All<Button>(w.Content).Any(b => Seen(b) && AutomationName(b) == "Delete all requests");
                Expect(!Asks(), "it asks before anyone wants to clear");
                Click(w.Content, "Clear"); Again(w.Content);
                Expect(e.History.Count == 2 && Asks() && Texts(w.Content).Any(t => Seen(t) && t.Text.StartsWith("Delete all of them?", StringComparison.Ordinal)), "Clear does not ask first");
                Expect(!All<Button>(w.Content).Any(b => Seen(b) && AutomationName(b) == "Clear"), "Clear still stands beside its own question");
                w.Refresh(); Again(w.Content);
                Expect(Asks(), "the question goes by itself");
                Click(w.Content, "Keep"); Again(w.Content);
                Expect(e.History.Count == 2 && !Asks() && !Texts(w.Content).Any(t => Seen(t) && t.Text.StartsWith("Delete all of them?", StringComparison.Ordinal)), "Keep does not keep them, or the question stays");
                Click(w.Content, "Clear"); Again(w.Content);
                Click(w.Content, "Delete all requests");
                w.Refresh(); Again(w.Content);
                Expect(!Asks() && e.History.Count == 0 && Texts(w.Content).Any(t => t.Text == "Nothing yet." && Seen(t)), "not cleared");
                await Task.CompletedTask;
            });
        });

        await on.Story("Rules shows each lasting rule, a new one at once, and takes one away", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                owner.Settings.AddRule("Greet with a flower.");
                var w = Window(owner, "Rules");
                bool Shows(string rule) { w.Refresh(); Again(w.Content); return Texts(w.Content).Any(t => t.Text == rule && Seen(t)); }
                Expect(Shows("Greet with a flower.") && !Shows("No names."), "the kept rule is not there");
                owner.Settings.AddRule("No names.");
                Expect(Shows("No names."), "the new rule is not there");
                Click(w.Content, "Delete: Greet with a flower.");
                Expect(!Shows("Greet with a flower.") && Shows("No names."), "it still stands there, or both are gone");
                Same(new[] { "No names." }, Settings.Load().Rules, "on the disk");
            });
        });

        await on.Story("Status tells how Onyx is, counts what came to a good end, and has the button for what is wrong", async () =>
        {
            using var owner = await Owner.Start("dark");
            foreach (var words in new[] { "open Notepad", "which Ali", "this breaks" }) await owner.Rig.Say(words);
            await owner.Do(() =>
            {
                Look.Motion = () => false;
                var e = owner.Rig.Engine;
                var w = Window(owner, "Status");
                string Says() { w.Refresh(); Again(w.Content); return string.Join(" | ", Texts(w.Content).Where(t => Seen(t)).Select(t => t.Text)); }
                // One of the three was a question and one failed.
                Expect(e.Tally.Count == 1 && All<Odometer>(w.Content).Select(o => AutomationName(o)).First() == "1 requests done", $"{e.Tally.Count} counted, {string.Join(", ", All<Odometer>(w.Content).Select(o => AutomationName(o)))}");
                // This check has no speech engine and may have no microphone, so something is always wrong here.
                // The headline is the fault itself, and no hint about a key that does not work stands under it.
                SpeechSetup.Preferred = SpeechEngine.Parakeet;
                typeof(Main).GetProperty(nameof(Main.Microphone))!.SetValue(owner.Main, MicState.Of(new MicFacts { Capturing = true, Speech = "Words cannot be read yet.", TalkKey = "right Ctrl" }));
                Expect(Says().Contains("Speech is not set up | The talk key works once it is. | Set up speech (482 MB) | ", StringComparison.Ordinal) && !Says().Contains("Hold right Ctrl"), "it does not say what is missing: " + Says());
                Expect(Texts(w.Content).Single(t => Seen(t) && t.Text == "Speech is not set up").FontSize > 18, "the fault is no headline");
                var console = new Deck(owner.Main);
                Expect(All<Mark>(console.Content).Single().Wrong, "the mark is calm while something is wrong");
                console.Close();
                // There is no rail with a dot any more: each other page has the dot in its notice. It is whole, on a narrow page too.
                var rules = Window(owner, "Rules").Content;
                foreach (var wide in new[] { 700, Wide })
                {
                    Lay((FrameworkElement)rules, wide, High);
                    var dot = All<System.Windows.Shapes.Ellipse>(rules).Single(d => d.Fill == Look.Warn && Seen(d));
                    Expect(dot.RenderSize is { Width: > 0, Height: > 0 }, "the dot has no size");
                    for (FrameworkElement at = dot; at != rules; at = (FrameworkElement)VisualTreeHelper.GetParent(at))
                        Expect(LayoutInformation.GetLayoutClip(at) is not { } clip || clip.Bounds.Contains(Rect.Inflate(Place(dot, at), -0.1, -0.1)), $"{wide} wide the dot of the notice is cut");
                }
                // Every page says it once, with the same button. Audio, where it is mended, says it in the line of the speech engine.
                // With hands-free on the open microphone has the same trouble, and its words must not come on top.
                (owner.Settings.OpenMic, owner.Main.OpenMicStatus) = (true, SpeechSetup.Status.Trouble);
                foreach (var page in Pages)
                {
                    var other = Window(owner, page);
                    other.Refresh(); Again(other.Content);
                    Same(new[] { page == "Audio" ? "Speech is not set up. The talk key works once it is." : "Speech is not set up" }, Texts(other.Content).Where(t => Seen(t) && t.Text.Contains("Speech is not set up", StringComparison.Ordinal)).Select(t => t.Text), page + " says what is wrong");
                    Expect(All<Button>(other.Content).Count(b => Seen(b) && AutomationName(b) == "Set up speech (482 MB)") == 1, page + " has no button for what is wrong, or two");
                }
                (owner.Settings.OpenMic, owner.Main.OpenMicStatus) = (false, null);
                foreach (var (name, other) in new[] { ("Audio", Window(owner, "Audio")), ("the welcome", new HudPages(owner.Main, true)) })
                {
                    Again(other.Content);
                    Expect(Texts(other.Content).Any(t => Seen(t) && t.Text == "Speech is not set up. The talk key works once it is.") && All<Button>(other.Content).Any(b => Seen(b) && AutomationName(b) == "Set up speech (482 MB)"), name + " has other words for it");
                }
                // The size is that of what it would fetch.
                SpeechSetup.Preferred = SpeechEngine.Cohere;
                Expect(Says().Contains($"Set up speech ({SpeechSetup.SizeText(SpeechEngine.Cohere)})") && !Says().Contains("482"), "another engine, the same size: " + Says());
                SpeechSetup.Preferred = SpeechEngine.Parakeet;
                void Claude(string text, bool ready) { typeof(Engine).GetProperty(nameof(Engine.Claude))!.SetValue(e, text); typeof(Engine).GetProperty(nameof(Engine.ClaudeReady))!.SetValue(e, ready); }
                Claude(Engine.SignInText, false);
                Expect(Says().Contains("Claude is not ready | " + Engine.SignInText, StringComparison.Ordinal) && Says().Contains("Speech is not set up") && All<Button>(w.Content).Any(b => AutomationName(b) == "Check again"), "signed out, and there is no way back");
                Claude("Claude Code for Windows, signed in", true);
                Expect(!Says().Contains(Engine.SignInText), "signed in again, and it still complains");
                Expect(All<Orb>(w.Content).Single().Face == Face.Wrong, "the orb is calm while something is wrong");
            });
        });

        await Places(on, pictures);
        await Idle(on, pictures);
        await You(on, pictures);
        await Motions(on);
        await Looks(on, pictures);

        await on.Story("a screen reader hears each question and answer once", async () =>
        {
            using var owner = await Owner.Start("dark");
            var heard = new List<string>();
            await owner.Do(() => { var o = new Overlay { Announce = heard.Add }; o.Follow(owner.Rig.Engine); o.Follow(owner.Rig.Engine); });
            await owner.Rig.Say("which Ali");
            Same(new[] { "Which Ali, Hassan or Reda?" }, heard, "announced");
        });

        await on.Story("the question reaches Windows as a notification, which is what a screen reader listens to", async () =>
        {
            using var owner = await Owner.Start("dark");
            var hwnd = await owner.Rig.Get(e =>
            {
                var o = new Overlay();
                o.Follow(e);
                var h = new WindowInteropHelper(o.Stage).EnsureHandle();
                // Show would do this. Without it Windows sees an empty window that says nothing.
                HwndSource.FromHwnd(h)!.RootVisual = o.Stage;
                return h;
            });
            Expect(!Native.IsWindowVisible(hwnd), "the check showed a window");
            var heard = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var reader = new FlaUI.UIA3.UIA3Automation();
            using var listening = reader.FromHandle(hwnd).RegisterNotificationEvent(FlaUI.Core.Definitions.TreeScope.Element, (_, _, _, words, _) => heard.Enqueue(words));
            await owner.Rig.Say("which Ali");
            for (int i = 0; i < 500 && heard.IsEmpty; i++) await Task.Delay(10);
            Same(new[] { "Which Ali, Hassan or Reda?" }, heard, "Windows passed on");
        });

        await on.Story("things move when Windows animates, and jump when it does not", async () =>
        {
            using var owner = await Owner.Start("dark");
            await await owner.Rig.Get<Task>(async e =>
            {
                async Task<double> Pressed(int ms)
                {
                    var b = new Button { Content = "Press" };
                    Look.Wear(b);
                    Lay(b, 100);
                    typeof(ButtonBase).GetProperty(nameof(ButtonBase.IsPressed))!.SetValue(b, true);
                    await Task.Delay(ms);
                    return ((ScaleTransform)All<Border>(b).First().RenderTransform).ScaleX;
                }
                Expect(await Pressed(400) is > 0.94 and < 0.96, "a pressed button did not shrink");
                static int[] At(Orb orb, double seconds, double? loud)
                {
                    Lay(orb, orb.Width);
                    for (int i = 11; i >= 0; i--) orb.Move(seconds - i / 30.0, loud);
                    orb.UpdateLayout();
                    return Pixels(Draw(new Size(orb.Width, orb.Height), orb));
                }
                static bool Moves(Orb orb, double? loud) => !At(orb, 1, loud).SequenceEqual(At(orb, 1.4, loud));
                // How far its dots reach. The disc behind them keeps its size.
                static double Large(Orb orb, double loud) { At(orb, 1, loud); return orb.Dots.Max(d => (d.At - new Point(orb.Width / 2, orb.Height / 2)).Length); }
                var moving = new Overlay();
                foreach (var orb in new[] { moving.Stage.Orb, moving.Bar.Orb })
                    foreach (var face in Enum.GetValues<Face>()) { orb.Show(face); Expect(Moves(orb, null) && Moves(orb, 0.8), $"the orb stands still: {face}"); }
                moving.Stage.Orb.Show(Face.Did);
                Expect(Large(moving.Stage.Orb, 1) > Large(moving.Stage.Orb, 0) * 1.12, "the sphere is as large in a loud syllable as in a silence");
                moving.Draw(e, "Listening");
                Expect(moving.Bar.Open.Stirs, "the small sphere does not gather when hands-free opens");
                At(moving.Bar.Open, 1, null); At(moving.Bar.Open, 2, null);
                moving.Draw(e, "Listening");
                Expect(!moving.Bar.Open.Stirs, "it must be calm while nothing changes");
                moving.Draw(e, "In a call");
                Expect(moving.Bar.Open.Stirs, "it does not change when hands-free does");
                Look.Motion = () => false;
                Expect(!Look.StylesXaml.Contains("Duration=\"00:00:00.", StringComparison.Ordinal) && !Look.StylesXaml.Contains("Forever"), "a style still moves");
                Expect(await Pressed(60) is > 0.94 and < 0.96, "a pressed button looks the same as a free one");
                var still = new Overlay();
                still.Draw(e, "Listening");
                Expect(!Moves(still.Bar.Open, null), "the small sphere moves though animations are off");
                foreach (var face in Enum.GetValues<Face>()) { still.Stage.Orb.Show(face); Expect(!Moves(still.Stage.Orb, 0.8), $"the orb moves though animations are off: {face}"); }
            });
        });

        await on.Story("both windows let clicks through, never take the focus and stay out of pictures", async () =>
        {
            using var owner = await Owner.Start("dark");
            await owner.Do(() =>
            {
                foreach (var sheet in new Sheet[] { new Stage(), new Bar() })
                {
                    var hwnd = new WindowInteropHelper(sheet).EnsureHandle();
                    const long want = Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
                    Expect(((long)Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE) & want) == want, "a window style is missing");
                    Expect(GetWindowDisplayAffinity(hwnd, out var kept) && kept == Native.WDA_EXCLUDEFROMCAPTURE, "it can be seen in pictures");
                    Expect(!Native.IsWindowVisible(hwnd), "the check showed a window");
                    sheet.Close();
                }
            });
        });

        await on.Story("while both stand over an app, every click, the look before a click and the keyboard still reach that app, and they go when all is said", () => DesktopChecks.OutOfSight(() =>
        {
            NewLook("dark");
            Look.Motion = () => true;
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            // This thread answers messages meanwhile, as in the app.
            void Pump(Func<Task> story)
            {
                var frame = new DispatcherFrame();
                Exception? failed = null;
                ui.BeginInvoke(async () => { try { await story(); } catch (Exception e) { failed = e; } finally { frame.Continue = false; } });
                Dispatcher.PushFrame(frame);
                if (failed is not null) throw new Unexpected(failed.ToString());
            }
            static bool Shown(Sheet sheet) => Native.IsWindowVisible(new WindowInteropHelper(sheet).Handle);
            var engine = new Engine(new Settings(), new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), _ => new ScriptedBrain(async t => { await Task.Delay(400); return "say \"The notes are there.\"\ndone"; }).Brains());
            var o = new Overlay { Announce = _ => { } };
            engine.Changed += () => o.Show(engine, "Listening");
            try
            {
                var screen = Capture.Displays()[0].Free;
                using var app = new System.Windows.Forms.Form { ShowInTaskbar = false, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Bounds = new((int)screen.X, (int)screen.Y, (int)screen.Width, (int)screen.Height) };
                var button = new System.Windows.Forms.Button { Dock = System.Windows.Forms.DockStyle.Fill, Text = "All of the app" };
                app.Controls.Add(button);
                app.Show(); app.Activate(); button.Focus();
                Pump(async () =>
                {
                    await engine.StartAsync();
                    engine.BeginListening(); engine.Hearing("Bring up my notes and tell me what stands in them");
                    await Task.Delay(500);
                    engine.EndListening(null); engine.Heard("Bring up my notes and tell me what stands in them");
                    await Task.Delay(150);
                    // A second job, so that the bar shows as well.
                    engine.Lines = Jobs;
                    o.Show(engine, "Listening");
                    await Task.Delay(400);
                    foreach (var sheet in new Sheet[] { o.Stage, o.Bar })
                    {
                        var hwnd = new WindowInteropHelper(sheet).Handle;
                        Expect(Shown(sheet), sheet.GetType().Name + " does not show");
                        var glass = sheet.Glass.TransformToAncestor((Visual)sheet.Content).TransformBounds(new Rect(sheet.Glass.RenderSize));
                        var scale = PresentationSource.FromVisual(sheet)!.CompositionTarget.TransformToDevice.M11;
                        var at = Native.Rect(hwnd);
                        // Else the check proves nothing.
                        Expect(Above(hwnd, app.Handle), sheet.GetType().Name + " stands behind the app");
                        for (double x = 0.05; x < 1; x += 0.15)
                            for (double y = 0.05; y < 1; y += 0.15)
                            {
                                var p = new Native.POINT { X = at.Left + (int)((glass.X + glass.Width * x) * scale), Y = at.Top + (int)((glass.Y + glass.Height * y) * scale) };
                                Expect(Native.WindowFromPoint(p) == button.Handle, $"at {p.X},{p.Y} Windows finds {Native.WindowFromPoint(p)}, not the button {button.Handle}");
                            }
                    }
                    using (var desk = new RealDesk()) Expect(desk.Readable(app.Handle), "the app under it counts as covered");
                    Expect(GetFocus() == button.Handle && GetActiveWindow() == app.Handle, "the keyboard left the app");
                    while (engine.Running) await Task.Delay(20);
                    engine.Lines = Array.Empty<JobLine>();
                    o.Show(engine);
                    await Task.Delay(300);
                    Expect(o.Stage.Words.Text == "The notes are there." && Shown(o.Stage), "the result does not stand in the middle, but " + o.Stage.Words.Text);
                    Expect(!Shown(o.Bar), "the bar stays though nothing runs");
                    // The overlay itself has to bring the words, picture by picture.
                    await Task.Delay(700);
                    Expect(o.Stage.Words.Opacity == 1 && double.IsNaN(o.Stage.Glass.Width), $"a second later the words are not there, {o.Stage.Words.Opacity:0.0} of them, in a sheet of {o.Stage.Glass.Width}");
                    engine.Changed += () => o.Show(engine);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    while (Shown(o.Stage) && clock.ElapsedMilliseconds < 8000) await Task.Delay(20);
                    Expect(!Shown(o.Stage) && !Shown(o.Bar), "the result never goes");
                    object? Of(string field) => typeof(Overlay).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(o);
                    bool Rests() => Of("coming") is false && Of("frames") is DispatcherTimer { IsEnabled: false };
                    // It looks at every third picture whether something shows, so this takes a tenth of a second.
                    for (var i = 0; i < 50 && !Rests(); i++) await Task.Delay(20);
                    Expect(Rests(), "nothing shows, and pictures are still made");
                    Expect(GetFocus() == button.Handle, "the keyboard left the app");
                });
            }
            finally { engine.Shutdown(); o.Stage.Close(); o.Bar.Close(); ui.InvokeShutdown(); }
        }, wpf: true));

        await on.Story("when its screen gets another scale, size or taskbar, a sheet that stands there takes its place for the screen as it is now", () => DesktopChecks.OutOfSight(() =>
        {
            NewLook("dark");
            var ui = Dispatcher.CurrentDispatcher;
            void Settle() => ui.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var (now, dpi) = Overlay.AreaOf(0);
            // What was true a moment ago: a smaller scale, and a taskbar on another side.
            var then = (new Native.RECT { Left = now.Left + 200, Top = now.Top + 100, Right = now.Right, Bottom = now.Bottom - 60 }, dpi == 96 ? 120u : 96u);
            foreach (var sheet in new Sheet[] { new Bar(), new Stage() })
                foreach (var (message, what) in new[] { (0x02E0, "scale"), (0x007E, "size"), (0x001A, "taskbar") })
                {
                    if (sheet is Bar bar) bar.Say(null, Face.Works, Array.Empty<JobLine>(), "Listening", beside: false); else ((Stage)sheet).Say("It is three.", Face.Did, false);
                    sheet.Show(true, then);
                    Settle();
                    var hwnd = new WindowInteropHelper(sheet).Handle;
                    var before = Native.Rect(hwnd);
                    var suggested = Marshal.AllocHGlobal(16);
                    Marshal.StructureToPtr(before, suggested, false);
                    // WPF reads the scale of the message, and the screen has the one of now.
                    SendMessageW(hwnd, message, message == 0x02E0 ? (nint)(dpi | dpi << 16) : 0, message == 0x02E0 ? suggested : 0);
                    Settle();
                    var (x, y, w, h) = sheet.Fit(now, dpi / 96.0);
                    var at = Native.Rect(hwnd);
                    Expect((at.Left, at.Top, at.Right - at.Left, at.Bottom - at.Top) == (x, y, w, h) && before.Left != at.Left, $"{sheet.GetType().Name}, another {what}: it stands at {at.Left},{at.Top} {at.Right - at.Left} x {at.Bottom - at.Top} and belongs at {x},{y} {w} x {h}");
                    Marshal.FreeHGlobal(suggested);
                    sheet.Hide();
                }
            ui.InvokeShutdown();
        }, wpf: true));

        await on.Story("the box to type in opens in the middle of the screen its app is on", () => DesktopChecks.OutOfSight(() =>
        {
            var send = Input.Out;
            // The box asks for the front, and with that for the Alt key.
            Input.Out = inputs => (uint)inputs.Length;
            NewLook("dark");
            try
            {
                var box = new AskBox();
                foreach (var screen in Capture.Displays().Concat(Capture.Displays().Take(1)))
                {
                    using var app = new System.Windows.Forms.Form { ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Bounds = new((int)screen.Free.X + 60, (int)screen.Free.Y + 60, 400, 300) };
                    box.Open(app.Handle);
                    var at = Native.Rect(new WindowInteropHelper(box).Handle);
                    var (x, y) = ((at.Left + at.Right) / 2.0, (at.Top + at.Bottom) / 2.0);
                    Expect(at.Right - at.Left > 500 && Math.Abs(x - screen.Free.X - screen.Free.Width / 2) <= 1 && Math.Abs(y - screen.Free.Y - screen.Free.Height / 2) <= 1, $"on {screen.Free} it is at {at.Left},{at.Top} to {at.Right},{at.Bottom}");
                    // Open already, it stays where the owner sees it.
                    box.Open(0);
                    Expect(Native.Rect(new WindowInteropHelper(box).Handle) is var same && same.Left == at.Left && same.Top == at.Top, "it jumped though it was open");
                    box.Hide();
                }
                box.Close();
            }
            finally { Input.Out = send; Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }, wpf: true));

        await on.Story("the box to type in that was closed with Alt+F4 opens again, and gives its words back", () => DesktopChecks.OutOfSight(() =>
        {
            var send = Input.Out;
            Input.Out = inputs => (uint)inputs.Length;
            NewLook("dark");
            try
            {
                var (box, dropped) = (new AskBox(), 0);
                box.Dropped += () => dropped++;
                for (var n = 1; n < 3; n++)
                {
                    box.Open(0, "Tell Maiz that I am late");
                    // What Alt+F4 sends.
                    SendMessageW(new WindowInteropHelper(box).Handle, 0x112, 0xF060, 0);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Expect(!box.IsVisible && dropped == n, $"it stays open, or the words are not given back: {box.IsVisible}, {dropped}");
                }
                box.Open(0);
                Expect(box.IsVisible, "it does not open again");
            }
            finally { Input.Out = send; Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }, wpf: true));

        await on.Story("the tray menu stands where it fits, on every screen", () =>
        {
            var left = new Native.RECT { Left = -1920, Top = 0, Right = 0, Bottom = 1040 };
            foreach (var p in new Native.POINT[] { new() { X = -5, Y = 1060 }, new() { X = -1920, Y = 0 }, new() { X = -900, Y = 500 } })
            {
                var at = TrayMenu.Beside(p, 444, 480, left);
                Expect(at.X >= left.Left && at.X + 444 <= left.Right && at.Y >= left.Top && at.Y + 480 <= left.Bottom, $"menu for {p.X},{p.Y} at {at}");
            }
            return Task.CompletedTask;
        });
    }

    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint hwnd, out uint affinity);
    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll")] private static extern nint GetActiveWindow();
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint which);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint hwnd, int message, nint wParam, nint lParam);

    /// <summary>This window stands before the other one.</summary>
    private static bool Above(nint window, nint other)
    {
        for (; window != 0; window = GetWindow(window, 2)) if (window == other) return true;
        return false;
    }

    // ---- the windows ------------------------------------------------------------------------------------------------

    /// <summary>The real engine on a scripted PC, and a <see cref="Main"/> that was never started: no hooks, tray or microphone.</summary>
    private sealed record Owner(Rig Rig, Main Main, Settings Settings, Speech Speech) : IDisposable
    {
        /// <param name="openMic">Only for a story that saves nothing before it switches hands-free off: saving with it on may open the real microphone.</param>
        public static async Task<Owner> Start(string theme, bool openMic = false)
        {
            var settings = new Settings { OpenMic = openMic, Words = ["Maiz", "Khaled", "مايز"] };
            settings.Save();
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")), FakeWindow.Discord("Maiz"));
            var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Request.Contains("breaks") ? throw new BrainError("The AI did not answer. Try again.") : t.Request.Contains("Ali") ? "ask \"Which Ali, Hassan or Reda?\"" : "done"), settings);
            Speech speech = null!;
            var main = await rig.Get(e =>
            {
                Look.Motion = () => true;
                NewLook(theme);
                return Made(e, settings, speech = new Speech());
            });
            return new Owner(rig, main, settings, speech);
        }

        /// <summary>Start would hook the keyboard and put up a tray icon, so the parts that the windows and a save need are put in by hand.</summary>
        public static Main Made(Engine e, Settings settings, Speech speech)
        {
            var m = new Main(Dispatcher.CurrentDispatcher);
            typeof(Main).GetField($"<{nameof(Main.Settings)}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(m, settings);
            typeof(Main).GetProperty(nameof(Main.Engine))!.SetValue(m, e);
            typeof(Main).GetField("speech", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(m, speech);
            MicIs(m, Hears(settings.OpenMic));
            // A page can ask for the microphone too, and must not get the owner's.
            ((Mic)typeof(Main).GetField("mic", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(m)!).Source = NoMic;
            // As Main.Start does it. Else it is what the story before chose.
            SpeechSetup.Preferred = settings.Preferred;
            return m;
        }

        /// <summary>A microphone that opens and never sends anything.</summary>
        private static readonly Func<string?, (NAudio.CoreAudioApi.WasapiCapture, string, string, bool)> NoMic = _ =>
        {
#pragma warning disable CS0618
            var none = (NAudio.CoreAudioApi.WasapiCapture)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NAudio.CoreAudioApi.WasapiCapture));
#pragma warning restore CS0618
            GC.SuppressFinalize(none);
            return (none, "Desk microphone", "Desk microphone", false);
        };

        public Task Do(Action act) => Rig.Do(_ => act());
        public void Dispose() { Speech.Dispose(); Rig.Dispose(); }
    }

    /// <summary>Sheets and styles of earlier owners belong to threads that are gone. The app has one thread.</summary>
    private static void NewLook(string theme)
    {
        typeof(Look).GetField(nameof(Look.Changed), BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
        typeof(Look).GetField("styles", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
        // Whatever the owner of this PC has chosen in Windows.
        (Look.Contrast, Look.Theirs, Look.TextSize) = (() => false, System.Drawing.Color.FromName, () => 1);
        Look.Reread();
    }

    /// <summary>The room in the middle of the console, between its side columns.</summary>
    private const double Wide = 1180, High = 940;
    private const double MenuWide = TrayMenu.Wide + 2 * Plate.Room;

    private static HudPages Window(Owner owner, string page)
    {
        var w = new HudPages(owner.Main, false);
        // A save tells the open window, as in the app.
        typeof(Main).GetField("pages", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(owner.Main, w);
        Again(w.Content);
        To(w.Content, page);
        return w;
    }

    /// <summary>Goes to a page as the owner does: its place, as the header of the console does it, then its tab. Another name is a mistake of the check, and must not open something else.</summary>
    private static void To(object root, string page)
    {
        var place = Leaves.FirstOrDefault(l => l.Page == page).Place ?? throw new Unexpected($"there is no page “{page}”");
        GoTo(root, place);
        if (place != page) Choose(root, page);
    }

    private static void GoTo(object root, string place) { ((HudPages)LogicalTreeHelper.GetParent((DependencyObject)root)).Go(place); Again(root); }

    /// <summary>The page that shows: the name of its heading.</summary>
    private static string At(object root)
    {
        var name = AutomationName(All<Caps>(root).Single(h => Seen(h) && System.Windows.Automation.AutomationProperties.GetHeadingLevel(h) == System.Windows.Automation.AutomationHeadingLevel.Level1));
        return Leaves.Select(l => l.Place).FirstOrDefault(p => p.ToUpperInvariant() == name) ?? name;
    }

    /// <summary>What the pages lie on: the ground of the real console, in the colours of now.</summary>
    private static Brush Ground(Owner owner)
    {
        var deck = new Deck(owner.Main);
        try { return All<Panel>(deck.Content).Select(p => p.Background).FirstOrDefault(b => Stops(b) is { Length: > 0 } all && all.All(c => c.A == 255)) ?? throw new Unexpected("the console has no ground of its own"); }
        finally { deck.Close(); }
    }

    private static IEnumerable<(string Name, FrameworkElement Content, double Width, double Least)> Windows(Owner owner)
    {
        var e = owner.Rig.Engine;
        // As they stand in the end, not on their way.
        Look.Motion = () => false;
        // Nothing wrong but what this check cannot have: speech and perhaps a microphone.
        foreach (var page in Pages)
        {
            if (page == "History" && e.History.Count == 0)
                foreach (var (words, app) in new[] { ("open Discord and tell Maiz I am running late", "Discord"), ("ابعث رسالة إلى مايز وقل له أنا في الطريق", "Discord"), ("what is the weather in Istanbul on Friday, and do I need a coat in the evening when we walk back from the restaurant", "Edge") }) Remember(e, words, app);
            var w = Window(owner, page);
            yield return (page, (FrameworkElement)w.Content, Wide, High);
        }
        // Every key in use: to talk, to dictate and to type.
        var combo = typeof(Main).GetField("typeCombo", BindingFlags.Instance | BindingFlags.NonPublic)!;
        (owner.Settings.DictateKey, var before) = ("capslock", owner.Settings.DictateKey);
        combo.SetValue(owner.Main, Desktop.TypeCombos[0]);
        var keys = Window(owner, "Keys");
        yield return ("Keys-all", (FrameworkElement)keys.Content, Wide, High);
        owner.Settings.DictateKey = before;
        combo.SetValue(owner.Main, null);
        foreach (var (kind, name) in new[] { ("On this PC", "local"), ("With an API key", "api") })
        {
            var w = Window(owner, "Mind");
            Choose(w.Content, kind);
            yield return ("Mind-" + name, (FrameworkElement)w.Content, Wide, High);
        }
        var paid = Window(owner, "Mind");
        Choose(paid.Content, "My API key");
        yield return ("Mind-paid", (FrameworkElement)paid.Content, Wide, High);
        var speech = Window(owner, "Audio");
        Click(speech.Content, "Change the speech engine");
        yield return ("Audio-engines", (FrameworkElement)speech.Content, Wide, High);
        var lesson = Window(owner, "Audio");
        owner.Main.LearnVoice(); lesson.Refresh(); Again(lesson.Content);
        yield return ("Audio-learning", (FrameworkElement)lesson.Content, Wide, High);
        owner.Main.LearnVoice();
        // While the model comes down nothing is wrong, only not ready.
        foreach (var page in new[] { "Status", "Audio" })
        {
            var (running, now) = (typeof(SpeechSetup).GetField("running", BindingFlags.Static | BindingFlags.NonPublic)!, typeof(SpeechSetup).GetField("progressNow", BindingFlags.Static | BindingFlags.NonPublic)!);
            running.SetValue(null, new TaskCompletionSource().Task);
            now.SetValue(null, new SpeechProgress(SpeechEngine.Parakeet, SpeechStage.Downloading, 0.4, 193_000_000, 482_000_000));
            HudPages w;
            try { w = Window(owner, page); w.Refresh(); Again(w.Content); }
            finally { running.SetValue(null, null); now.SetValue(null, null); }
            yield return (page + "-installing", (FrameworkElement)w.Content, Wide, High);
        }
        foreach (var (name, content) in Yours(owner)) yield return (name, content, Wide, High);
        // After a slip of the pointer over one of them.
        var swiped = Window(owner, "History");
        All<Swipe>(swiped.Content).First().Slide(true);
        yield return ("History-swipe", (FrameworkElement)swiped.Content, Wide, High);
        var welcome = new HudPages(owner.Main, true);
        yield return ("welcome", (FrameworkElement)welcome.Content, Wide, High);
        static void Nothing() { }
        var tray = new TrayMenu(new("Ctrl+Alt+Space", Hears(true), null), true, Hears, false, Nothing, Nothing, Nothing, Nothing);
        yield return ("tray", (FrameworkElement)tray.Content, MenuWide, 0);
        var trouble = new TrayMenu(new("Ctrl+Shift+Space", Hears(false), "The talk key does not work: Windows refused the keyboard hook (error 1404). Quit Onyx and open it again."), false, Hears, false, Nothing, Nothing, Nothing, Nothing);
        yield return ("tray-trouble", (FrameworkElement)trouble.Content, MenuWide, 0);
        foreach (var (name, words) in new[] { ("askbox", ""), ("askbox-english", "Tell Maiz on Discord that I am running late"), ("askbox-arabic", "ابعث رسالة إلى مايز") })
        {
            var ask = new AskBox();
            var width = AskBox.Wide + 2 * Plate.Room;
            Lay((FrameworkElement)ask.Content, width);
            All<TextBox>((Visual)ask.Content).Single().Text = words;
            yield return (name, (FrameworkElement)ask.Content, width, 0);
        }
        yield return ("states", States(), 1000, 0);
    }

    /// <summary>A page on a usual day: speech is there, and nothing needs a look.</summary>
    private static HudPages Ready(Owner owner, string page = "Status")
    {
        Expect(SpeechSetup.ModelsFolder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase), "these are the owner's own models: " + SpeechSetup.ModelsFolder);
        var put = SpeechModels.Parts(SpeechEngine.Parakeet, "").SelectMany(m => m.Files.Select(f => (File: SpeechSetup.PathOf(m, f), Text: "x")).Append((File: SpeechSetup.PathOf(m, SpeechModels.Marker), Text: m.Sha256))).ToList();
        foreach (var (file, text) in put) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); }
        HudPages calm;
        try { calm = Window(owner, page); calm.Refresh(); Again(calm.Content); }
        finally { foreach (var (file, _) in put) File.Delete(file); }
        return calm;
    }

    /// <summary>Puts a finished request in the engine's list without running it.</summary>
    /// <param name="ago">In days.</param>
    private static void Remember(Engine e, string words, string app, double seconds = 3.4, int ago = 0)
    {
        var talk = (System.Collections.IList)typeof(Engine).GetField("talk", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(e)!;
        typeof(Engine).GetProperty(nameof(Engine.Tally))!.SetValue(e, (e.Tally.Count + 1, e.Tally.Seconds + seconds));
        ((Dictionary<int, double>)typeof(Engine).GetField("took", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(e)!)[talk.Count + 1] = seconds;
        talk.Add((-86_400_000L * ago, (Front?)null, new Done(talk.Count + 1, words, app, Array.Empty<string>(), app == "Edge" ? "18 degrees and dry until ten. A light coat is enough." : "Sent to Maiz.", "done")));
    }

    /// <summary>Each kind of control at rest, under the pointer, held down and with the keyboard on it.</summary>
    private static FrameworkElement States()
    {
        var table = new StackPanel { Margin = new Thickness(20), Background = Look.Shade("Ground") };
        Look.Wear(table);
        var makers = new Func<Control>[]
        {
            () => new Button { Content = "Button" }, () => new Button { Content = "Chosen", Style = Look.Prominent },
            () => new RadioButton { Content = "Chip", Style = Look.Style("Chip"), GroupName = Guid.NewGuid().ToString() }, () => new RadioButton { Content = "Chip", IsChecked = true, Style = Look.Style("Chip"), GroupName = Guid.NewGuid().ToString() },
            () => new CheckBox { Content = "Switch" }, () => new CheckBox { Content = "Switch", IsChecked = true }, () => new Button { Content = "Menu line", Style = Look.Style("Row") },
            () => new Button { Content = "Quiet", Style = Look.Style("Quiet") },
            () => new RadioButton { Content = "Card", IsChecked = true, Style = Look.Style("Card"), GroupName = Guid.NewGuid().ToString() },
        };
        foreach (var state in new[] { "at rest", "hover", "pressed", "focus" })
        {
            var row = new WrapPanel { Children = { new TextBlock { Text = state, Width = 70, Foreground = Look.Ink, Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center } } };
            table.Children.Add(row);
            foreach (var make in makers)
            {
                var c = make();
                c.Margin = new Thickness(0, 0, 12, 10); c.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(c);
                c.ApplyTemplate();
                if (state != "at rest") foreach (var h in All<Border>(c).Where(b => b.Name == "h")) h.Opacity = 1;
                // WPF gives the keyboard only to a window that shows. Its flag starts the same trigger.
                if (state == "focus") c.SetValue((DependencyPropertyKey)typeof(UIElement).GetField("IsKeyboardFocusedPropertyKey", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!, true);
                if (state == "pressed") foreach (var b in All<Border>(c).Where(b => b.Name == "b" && b.RenderTransform is ScaleTransform)) b.RenderTransform = new ScaleTransform(0.95, 0.95);
            }
        }
        table.Children.Add(new ProgressBar { Value = 45, Width = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 14) });
        // The open list of a drop-down is a window of its own. Here it stands under its box.
        var pick = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Items = { new ComboBoxItem { Content = "Off", IsSelected = true }, new ComboBoxItem { Content = "Right Ctrl" }, new ComboBoxItem { Content = "F13" } } };
        System.Windows.Automation.AutomationProperties.SetName(pick, "List");
        table.Children.Add(pick);
        Lay(table, 1000);
        var popup = (Popup)pick.Template.FindName("PART_Popup", pick);
        var list = (FrameworkElement)popup.Child;
        popup.Child = null;
        // The line the arrow keys are on.
        typeof(ComboBoxItem).GetProperty(nameof(ComboBoxItem.IsHighlighted))!.SetValue(pick.Items[1], true);
        list.HorizontalAlignment = HorizontalAlignment.Left;
        list.Margin = new Thickness(0, 4, 0, 0);
        table.Children.Add(list);
        return table;
    }

    // ---- using the controls -----------------------------------------------------------------------------------------

    private static IEnumerable<T> All<T>(object root) where T : DependencyObject
    {
        if (root is T t) yield return t;
        if (root is not Visual v) yield break;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(v); i++)
            foreach (var c in All<T>(VisualTreeHelper.GetChild(v, i))) yield return c;
    }

    /// <summary>IsVisible is false for everything in a window that was never shown.</summary>
    private static bool Seen(DependencyObject? at)
    {
        for (; at is not null; at = VisualTreeHelper.GetParent(at)) if (at is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static List<TextBlock> Texts(object root) => All<TextBlock>(root).Where(t => t.Text.Length > 0 || t.Inlines.Count > 0).ToList();
    private static Rect Place(FrameworkElement e, object of) => e.TransformToAncestor((Visual)of).TransformBounds(new Rect(e.RenderSize));
    private static string AutomationName(UIElement e) => UIElementAutomationPeer.CreatePeerForElement(e)?.GetName() ?? "";
    private static T Find<T>(object root, string name) where T : Control =>
        All<T>(root).FirstOrDefault(c => c.TemplatedParent is null && AutomationName(c) == name) ?? throw new Unexpected($"there is no {typeof(T).Name} “{name}”");
    private static void Again(object root) => Lay((FrameworkElement)root, Wide, High);
    /// <summary>A microphone that works, in this mode.</summary>
    private static MicState Hears(bool openMic) => MicState.Of(new MicFacts { OpenMic = openMic, Capturing = true, TalkKey = "right Ctrl" });
    /// <summary>What this owner's console says of the microphone: here there is no real one.</summary>
    private static void MicIs(Main main, MicState now) => typeof(Main).GetProperty(nameof(Main.Microphone))!.SetValue(main, now);
    private static void Flip(object root, string name, bool on) { var c = Find<CheckBox>(root, name); Expect(c.IsChecked != on, name + " was already so"); c.IsChecked = on; }
    private static void Choose(object root, string name) { Find<RadioButton>(root, name).IsChecked = true; Again(root); }
    private static void Click(object root, string name) { Find<Button>(root, name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Again(root); }
    private static void Set(object root, string name, string text) { Find<TextBox>(root, name).Text = text; Again(root); }
    /// <summary>One notch as Windows sends it: down from the window first, and up again only if nobody took it.</summary>
    private static void Wheel(UIElement at, int delta)
    {
        foreach (var way in new[] { UIElement.PreviewMouseWheelEvent, UIElement.MouseWheelEvent })
        {
            var e = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, delta) { RoutedEvent = way };
            at.RaiseEvent(e);
            if (e.Handled) return;
        }
    }
    private static void Pick(object root, string name, string item) { var c = Find<ComboBox>(root, name); c.SelectedItem = c.Items.Cast<ComboBoxItem>().Single(i => (string)i.Content == item); }

    // ---- drawing and measuring --------------------------------------------------------------------------------------

    /// <summary>As wide as asked and as high as it wants, so a page is drawn whole and not only what fits the screen.</summary>
    /// <param name="least">As high as its window is at least.</param>
    private static Size Lay(FrameworkElement content, double width, double least = 0)
    {
        var size = new Size();
        // Twice: the rail folds or opens only once it knows its width, and the page beside it is then higher or lower.
        for (var pass = 0; pass < 2; pass++)
        {
            content.Measure(new Size(width, double.PositiveInfinity));
            size = new Size(width, Math.Max(least, Math.Ceiling(content.DesiredSize.Height)));
            content.Arrange(new Rect(size));
            content.UpdateLayout();
        }
        return size;
    }

    /// <summary>A made-up desktop: strong colours, a white page and dark text, to be hard on the glass.</summary>
    private static DrawingVisual Backdrop(Size size, double blur)
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x24, 0x5B, 0xC8), Color.FromRgb(0xE0, 0x7A, 0x9C), 40), null, new Rect(-60, -60, size.Width + 120, size.Height + 120));
            d.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x2F, 0xB5, 0xA5)), null, new Point(size.Width * 0.2, size.Height * 0.75), size.Width * 0.3, 160);
            d.DrawRectangle(Brushes.White, null, new Rect(size.Width * 0.5, -60, size.Width * 0.38, size.Height * 0.55 + 60));
            for (var y = 14.0; y < size.Height * 0.5; y += 15) d.DrawRectangle(Brushes.Black, null, new Rect(size.Width * 0.52, y, size.Width * (0.2 + 0.13 * Math.Abs(Math.Sin(y))), 6));
        }
        if (blur > 0) v.Effect = new BlurEffect { Radius = blur };
        return v;
    }

    private static RenderTargetBitmap Draw(Size size, params Visual[] layers) => Draw(size, 2, layers);

    private static RenderTargetBitmap Draw(Size size, double scale, params Visual[] layers)
    {
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        foreach (var l in layers) bmp.Render(l);
        return bmp;
    }

    private static DrawingVisual Fill(Brush brush, Size size)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.DrawRectangle(brush, null, new Rect(size));
        return v;
    }

    private static void Write(BitmapSource bmp, string file)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var s = File.Create(file);
        png.Save(s);
    }

    /// <summary>The window as it should look, over a blurred desktop that no window has asked for.</summary>
    /// <param name="ground">What a page of the console lies on instead.</param>
    private static void Save(FrameworkElement content, Size size, string file, Brush? ground = null) => Write(Draw(size, ground is null || ground == Brushes.Transparent ? Backdrop(size, 60) : Fill(ground, size), content), file);

    // ---- the sheet in the middle and the bar ------------------------------------------------------------------------

    /// <summary>The owner's own screen first, then usual ones.</summary>
    private static readonly (int Width, int Height, double Scale)[] Screens = { (3840, 2160, 1.5), (1920, 1080, 1), (2560, 1440, 1.25), (1366, 768, 1) };

    private static string Where((bool Middle, bool Bar) up) => (up.Middle ? "m" : "") + (up.Bar ? "b" : "");

    /// <summary>What it says, from the top down.</summary>
    private static IReadOnlyList<string> Says(Sheet sheet) =>
        Texts(sheet.Content).Where(t => Seen(t)).OrderBy(t => t.TranslatePoint(new Point(), (UIElement)sheet.Content).Y).Select(t => new TextRange(t.ContentStart, t.ContentEnd).Text).ToList();

    /// <summary>Lays both out as their windows would be on that screen, with a taskbar of 48.</summary>
    /// <returns>Where the glass of each stands, without the scale of the screen.</returns>
    private static (Rect Middle, Rect Bar) Lay(Overlay o, (bool Middle, bool Bar) up, (int Width, int Height, double Scale) screen)
    {
        // Until all words are there, as nobody reads them before. Only then the checks see them.
        for (double t = 0; up.Middle && o.Stage.Come(t, false, null); t += 0.05) Expect(t < 2, "the words never come");
        Rect On(Sheet sheet)
        {
            var (x, y, w, h) = sheet.Fit(new Native.RECT { Right = screen.Width, Bottom = screen.Height - (int)(48 * screen.Scale) }, screen.Scale);
            sheet.Glass.BeginAnimation(UIElement.OpacityProperty, null);
            sheet.Glass.Opacity = 1;
            var content = (FrameworkElement)sheet.Content;
            var at = new Rect(x / screen.Scale, y / screen.Scale, w / screen.Scale, h / screen.Scale);
            content.Measure(at.Size); content.Arrange(at); content.UpdateLayout();
            return Rect.Offset(new Rect(sheet.Glass.TranslatePoint(new Point(), content), sheet.Glass.RenderSize), at.X, at.Y);
        }
        var bar = On(o.Bar);
        o.Stage.BarRoom = up.Bar ? o.Bar.High : 0;
        return (On(o.Stage), bar);
    }

    /// <summary>Large in the middle, out of the way below, nothing cut, nothing off the screen, and all of it can be read.</summary>
    private static void Stand(string where, Overlay o, (bool Middle, bool Bar) up, (int Width, int Height, double Scale) screen)
    {
        var (middle, bar) = Lay(o, up, screen);
        double width = screen.Width / screen.Scale, height = screen.Height / screen.Scale - 48;
        foreach (var (sheet, at, on) in new (Sheet, Rect, bool)[] { (o.Stage, middle, up.Middle), (o.Bar, bar, up.Bar) })
        {
            if (!on) continue;
            var content = (FrameworkElement)sheet.Content;
            var name = $"{where}, {sheet.GetType().Name}";
            Expect(at.Left >= 8 && at.Top >= 8 && at.Right <= width - 8 && at.Bottom <= height - 8, $"{name}: it stands at {at} on {width} x {height}");
            Expect(Math.Abs(at.Left + at.Right - width) <= 2, $"{name}: it is not in the middle, {at} on {width}");
            Expect(sheet.Glass.DesiredSize.Height <= content.RenderSize.Height + 0.5 && sheet.Glass.DesiredSize.Width <= content.RenderSize.Width + 0.5, $"{name}: the window has {content.RenderSize}, the glass and its shadow need {sheet.Glass.DesiredSize}");
            Whole(name, content, content.RenderSize);
            Readable(name, content, Brushes.Transparent, (0x00, 0xFF));
        }
        if (up.Middle)
        {
            var words = o.Stage.Words;
            // The owner's own words are smaller than what is said to them.
            Expect(words.FontSize >= (o.Stage.Orb.Face == Face.Hears || words.Foreground == Calm.Light ? 15 : words.Text.Length <= 170 ? 20 : 18), $"{where}: the words are {words.FontSize} large");
            Expect(middle.Width <= Math.Max(width * 0.6, 460) + 1, $"{where}: it takes {middle.Width / width:0 %} of the width");
            Expect(middle.Top < height / 2 && middle.Bottom > height / 2, $"{where}: it stands from {middle.Top} to {middle.Bottom} of {height}");
            if (up.Bar) Expect(middle.Bottom + 8 <= bar.Top, $"{where}: it stands on the bar, {middle.Bottom} and {bar.Top}");
        }
        // The small words of hands-free have no orb beside them.
        if (up.Bar && (Seen(o.Bar.Orb) || o.Bar.Orb.Visibility == Visibility.Visible))
            foreach (var t in Texts(o.Bar.Content).Where(t => Seen(t))) Expect(t.FontSize >= 18, $"{where}: “{t.Text}” is {t.FontSize} large");
    }

    /// <summary>What the owner sees on that screen: the page behind, then both sheets where they stand.</summary>
    /// <param name="crop">Only the part around them.</param>
    private static BitmapSource Picture(Overlay o, (bool Middle, bool Bar) up, (int Width, int Height, double Scale) screen, Func<Size, Visual> page, double seconds, bool crop = false, double? loud = null)
    {
        var (middle, bar) = Lay(o, up, screen);
        foreach (var orb in new[] { o.Stage.Orb, o.Bar.Orb }) { for (int i = 0; i < 30; i++) orb.Move(seconds - 1 + i / 29.0, loud); orb.UpdateLayout(); }
        var whole = new Size(screen.Width / screen.Scale, screen.Height / screen.Scale);
        var bmp = new RenderTargetBitmap(screen.Width, screen.Height, 96 * screen.Scale, 96 * screen.Scale, PixelFormats.Pbgra32);
        bmp.Render(page(whole));
        if (up.Middle) bmp.Render((Visual)o.Stage.Content);
        if (up.Bar) bmp.Render((Visual)o.Bar.Content);
        if (!crop) return bmp;
        var part = up.Middle ? middle : bar;
        part.Inflate(70, up.Middle ? 60 : 22);
        part.Intersect(new Rect(whole));
        return new CroppedBitmap(bmp, new Int32Rect((int)(part.X * screen.Scale), (int)(part.Y * screen.Scale), (int)(part.Width * screen.Scale), (int)(part.Height * screen.Scale)));
    }

    private static Func<Size, Visual> Page(Brush paper) => size => Paper(paper, size);
    private static Func<Size, Visual> Wallpaper() => size => Backdrop(size, 0);

    /// <summary>A page of text, black on white or the other way round: the hardest thing behind a glass.</summary>
    private static Visual Paper(Brush paper, Size size)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.DrawRectangle(paper, null, new Rect(size));
        var ink = paper == Brushes.White ? Color.FromRgb(0x30, 0x30, 0x30) : Color.FromRgb(0xD8, 0xD8, 0xD8);
        var line = string.Join(' ', Enumerable.Repeat("The quick brown fox jumps over the lazy dog, and nobody minds.", 9));
        for (double y = 8; y < size.Height; y += 24) d.DrawText(new FormattedText(line, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, new SolidColorBrush(ink), 1.5), new Point(20 - y % 90, y));
        return v;
    }

    private static int[] Pixels(BitmapSource bmp)
    {
        var all = new int[bmp.PixelWidth * bmp.PixelHeight];
        bmp.CopyPixels(all, bmp.PixelWidth * 4, 0);
        return all;
    }

    /// <summary>The colours of the sphere as it stands there without movement.</summary>
    private static List<Color> Dots(Orb orb, Face face)
    {
        Look.Motion = () => false;
        orb.Show(face);
        Lay(orb, orb.Width);
        var (size, sheet) = (new Size(orb.Width, orb.Height), new DrawingVisual());
        using (var d = sheet.RenderOpen()) d.DrawRectangle(new SolidColorBrush(Stops(Look.Shade("Panel"))[0]), null, new Rect(size));
        var picture = Draw(size, sheet, orb);
        return Pixels(picture).Where((_, i) => Math.Sqrt(Math.Pow(i % picture.PixelWidth / 2.0 - size.Width / 2, 2) + Math.Pow(i / picture.PixelWidth / 2.0 - size.Height / 2, 2)) < size.Width * 0.5)
            .Select(p => Color.FromRgb((byte)(p >> 16), (byte)(p >> 8), (byte)p)).ToList();
    }

    /// <summary>What stands out from the sheet, 3 to 1, has another form in each state. So nobody has to see its colour.</summary>
    private static void Apart(double radius, string theme)
    {
        var all = Enum.GetValues<Face>().Select(f => (Face: f, Form: Dots(new Orb(radius), f).Select(c => Contrast(c, Stops(Look.Shade("Panel"))[0]) >= 3).ToList())).ToList();
        foreach (var a in all)
            foreach (var b in all.Where(b => b.Face > a.Face))
            {
                var (off, most) = (a.Form.Zip(b.Form).Count(p => p.First != p.Second), Math.Max(a.Form.Count(p => p), b.Form.Count(p => p)));
                Expect(off > most * 0.15, $"{theme}, {radius}: {a.Face} and {b.Face} look the same, {off} of {most} points");
            }
    }

    /// <summary>All pictures of a list on one, two in a line.</summary>
    private static void Contact(List<(string Name, BitmapSource Picture)> all, string file, double scale = 0.6)
    {
        var v = new DrawingVisual();
        double y = 0, wide = all.Max(a => a.Picture.Width);
        using (var d = v.RenderOpen())
        {
            for (int i = 0; i < all.Count; i += 2)
            {
                for (int k = 0; k < 2; k++)
                {
                    d.DrawImage(all[i + k].Picture, new Rect(k * (wide + 10), y + 20, all[i + k].Picture.Width, all[i + k].Picture.Height));
                    d.DrawText(new FormattedText(all[i + k].Name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.Black, 1.5), new Point(k * (wide + 10) + 4, y + 2));
                }
                y += all[i].Picture.Height + 24;
            }
        }
        var size = new Size(wide * 2 + 10, y);
        Write(Draw(size, scale, Fill(Brushes.White, size), v), file);
    }

    /// <summary>Every text inside the content, and none of it cut.</summary>
    private static void Whole(string where, FrameworkElement content, Size size)
    {
        foreach (var c in All<Drawn>(content).Where(c => Seen(c) && c.Says.Length > 0))
        {
            var at = c.TransformToAncestor(content).TransformBounds(new Rect(c.RenderSize));
            // What is around it can cut it too: the rail did.
            for (DependencyObject up = c; up != content; up = VisualTreeHelper.GetParent(up))
                if (up is FrameworkElement f && LayoutInformation.GetLayoutClip(f) is { } cut) Expect(c.TransformToAncestor(f) is var to && to.TransformBounds(new Rect(c.RenderSize)) is var all && all.Left > cut.Bounds.Left - 1.5 && all.Right < cut.Bounds.Right + 1.5, $"{where}: “{c.Says}” is cut");
            Expect(c.RenderSize.Width + 1 >= c.DesiredSize.Width - c.Margin.Left - c.Margin.Right && LayoutInformation.GetLayoutClip(c) is null && at.Left > -1 && at.Right < size.Width + 1 && at.Bottom < size.Height + 1, $"{where}: “{c.Says}” is cut or outside, at {at} of {size}");
        }
        foreach (var t in Texts(content).Where(t => Seen(t) && !(Clear(t, content) == 0 && Inside<Swipe>(t) && Inside<Button>(t)) && t.Text.Length > 0))
        {
            var at = t.TransformToAncestor(content).TransformBounds(new Rect(t.RenderSize));
            for (DependencyObject up = t; up != content; up = VisualTreeHelper.GetParent(up))
                if (up is FrameworkElement f && LayoutInformation.GetLayoutClip(f) is { } clip)
                {
                    var (seen, all) = (clip.Bounds, t.TransformToAncestor(f).TransformBounds(new Rect(t.RenderSize)));
                    Expect(all.Left > seen.Left - 1.5 && all.Top > seen.Top - 1.5 && all.Right < seen.Right + 1.5 && all.Bottom < seen.Bottom + 1.5, $"{where}: “{t.Text}” is cut at {seen}, it needs {all}");
                }
            Expect(at.Left > -1 && at.Right < size.Width + 1 && at.Bottom < size.Height + 1, $"{where}: “{t.Text}” is outside, at {at} of {size}");
            // The line about a delete shows how a long text began. The pointer finds all of its words.
            if (t.TextTrimming == TextTrimming.CharacterEllipsis && t.ToolTip as string == t.Text) continue;
            var need = new TextBlock { FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, TextWrapping = t.TextWrapping, LineHeight = t.LineHeight };
            // The name of a job has a font of its own.
            if (t.Inlines.Count > 1) foreach (var r in t.Inlines.Cast<System.Windows.Documents.Run>()) need.Inlines.Add(new System.Windows.Documents.Run(r.Text) { FontFamily = r.FontFamily, FontWeight = r.FontWeight });
            else need.Text = t.Text;
            need.Measure(new Size(t.TextWrapping == TextWrapping.NoWrap ? double.PositiveInfinity : t.ActualWidth + 1, double.PositiveInfinity));
            Expect(need.DesiredSize.Width <= t.ActualWidth + 1.5 && need.DesiredSize.Height <= t.ActualHeight + 1.5, $"{where}: “{t.Text}” is cut: it needs {need.DesiredSize}, it has {t.RenderSize}");
        }
    }

    /// <summary>How much of an element shows: what is dim is dim with all that is on it.</summary>
    private static double Clear(DependencyObject at, DependencyObject content)
    {
        var clear = 1.0;
        for (; at != content; at = VisualTreeHelper.GetParent(at)) clear *= (at as UIElement)?.Opacity ?? 1;
        return clear;
    }

    private static bool Inside<T>(DependencyObject at) { for (; at is not null; at = VisualTreeHelper.GetParent(at)) if (at is T) return true; return false; }

    /// <summary>
    /// Each text against everything painted under it, 4.5 to 1 at least (WCAG AA). What lies behind the window can be any grey from
    /// <paramref name="behind"/>.Low to High. A gradient counts with both its ends.
    /// </summary>
    private static void Readable(string where, FrameworkElement content, Brush ground, (int Low, int High) behind)
    {
        var start = Over(Grey(behind.Low, behind.High), ground, 1);
        void Test(FrameworkElement e, Brush ink, string text)
        {
            for (DependencyObject at = e; at != content; at = VisualTreeHelper.GetParent(at)) if (at is Control { IsEnabled: false }) return;
            // What is dim is dim with all that is on it.
            var clear = Clear(e, content);
            // Only the buttons of a line that slides wait out of sight: nobody can press them but with the keyboard, which brings them out.
            if (clear == 0) { Expect(Inside<Swipe>(e) && Inside<Button>(e), $"{where}: “{text}” cannot be seen"); return; }
            foreach (var u in Under(content, e, start))
                foreach (var c in Over(new[] { u }, ink, clear))
                    Expect(Contrast(c, u) >= 4.5, $"{where}: “{text}” has only {Contrast(c, u):0.0} to 1 ({c} on {u})");
        }
        foreach (var t in Texts(content).Where(t => Seen(t)))
            if (t.Inlines.OfType<Hyperlink>().FirstOrDefault() is { } link) Test(t, link.Foreground, "link");
            else Test(t, t.Foreground, t.Text);
        foreach (var t in All<Drawn>(content).Where(t => Seen(t) && t.Says.Length > 0)) Test(t, t.Foreground, t.Says);
        foreach (var box in All<TextBox>(content).Where(b => Seen(b))) Test(All<ScrollViewer>(box).First(), box.Foreground, box.Text);
    }

    private static Color[] Grey(params int[] all) => all.Select(v => Color.FromRgb((byte)v, (byte)v, (byte)v)).ToArray();

    /// <summary>Every colour that can be painted under an element, its own background included.</summary>
    private static Color[] Under(FrameworkElement content, DependencyObject e, Color[] start)
    {
        var path = new List<DependencyObject>();
        for (DependencyObject at = e; at != content; at = VisualTreeHelper.GetParent(at)) path.Insert(0, at);
        path.Insert(0, content);
        var under = start;
        for (int i = 0; i < path.Count; i++)
        {
            if (path[i] is Border b) under = Over(under, b.Background, b.Opacity);
            else if (path[i] is Panel p) under = Over(under, p.Background, p.Opacity);
            if (i + 1 < path.Count && path[i] is Grid g)
                foreach (var sheet in g.Children.OfType<Border>().TakeWhile(c => c != path[i + 1]).Where(c => Touches(c, (FrameworkElement)e, content)))
                    under = Over(under, sheet.Background, sheet.Opacity);
        }
        return under;
    }

    /// <summary>A sheet beside a text is not under it.</summary>
    private static bool Touches(FrameworkElement a, FrameworkElement b, Visual of)
    {
        static Rect At(FrameworkElement e, Visual of) => e.TransformToAncestor(of).TransformBounds(new Rect(e.RenderSize));
        var (own, both) = (At(b, of), Rect.Intersect(At(a, of), At(b, of)));
        // What is folded up has no width, and still lies on something.
        return !both.IsEmpty && (both is { Width: > 0, Height: > 0 } || own.Width == 0 || own.Height == 0);
    }

    /// <summary>What shows where a control is, what it is set to and that the keyboard is on it, against what is around it: 3 to 1 at least (WCAG AA).</summary>
    private static void Stands(string where, FrameworkElement content, Brush ground, (int Low, int High) behind)
    {
        var start = Over(Grey(behind.Low, behind.High), ground, 1);
        void Test(DependencyObject at, Brush line, string what)
        {
            foreach (var u in Under(content, VisualTreeHelper.GetParent(at), start))
                foreach (var c in Over(new[] { u }, line, 1))
                    Expect(Contrast(c, u) >= 3, $"{where}: {what} has only {Contrast(c, u):0.0} to 1 ({c} on {u})");
        }
        foreach (var c in All<Control>(content).Where(c => c.TemplatedParent is null && c.IsEnabled && Seen(c)))
        {
            Border? Part(string name) => All<Border>(c).FirstOrDefault(b => b.Name == name);
            if (c is ProgressBar)
            {
                var track = Under(content, Part("PART_Track")!, start);
                foreach (var u in track) Expect(Contrast(((SolidColorBrush)Part("PART_Indicator")!.Background).Color, u) >= 3, $"{where}: the bar has too little contrast on {u}");
                continue;
            }
            if (Part("b") is not { } b) continue;
            var name = $"{c.GetType().Name} “{AutomationName(c)}”";
            if (c is ComboBoxItem) { Test(b, Look.Accent, "the ring of the list's line " + name); continue; }
            // What has a lit edge anyway gets a ring in the colour of the text, for one light instead of the same cannot be seen.
            var filled = c.Style == Look.Prominent;
            var lit = filled || c is RadioButton { IsChecked: true } r && r.Style == Look.Style("Chip") || c.Style == Look.Style("Card");
            var ring = Look.Shade(lit ? "Ink" : "Accent");
            Test(b, ring, "the keyboard ring of " + name);
            if (filled) foreach (var stop in Over(Grey(0), Look.Shade("Act"), 1)) Expect(Contrast(((SolidColorBrush)ring).Color, stop) >= 3, $"{where}: the keyboard ring of {name} on {stop}");
            if ((bool)c.GetValue(UIElement.IsKeyboardFocusedProperty)) Expect(((SolidColorBrush)b.BorderBrush).Color == ((SolidColorBrush)ring).Color && ((Cut)b).Ring, $"{where}: {name} has the keyboard and does not show it");
            else if (lit && c is not RadioButton { IsChecked: false }) Test(b, b.BorderBrush, "the edge of " + name);
            if (c is TextBox or PasswordBox or ComboBox && b.BorderThickness.Left > 0) Test(b, b.BorderBrush, "the edge of " + name);
            if (c is CheckBox { IsChecked: var on }) Test(b, on == true ? Part("on")!.Background : ((Border)((Grid)b.Child).Children[0]).BorderBrush, "the switch " + name);
            if (c is RadioButton { IsChecked: true } && !lit) Test(b, Part("on")!.Background, "the chosen page " + name);
        }
    }

    private static Color[] Over(IEnumerable<Color> under, Brush? brush, double opacity)
    {
        var sheets = Stops(brush);
        if (sheets.Length == 0 || opacity == 0) return under.ToArray();
        return under.SelectMany(u => sheets.Select(s =>
        {
            var a = s.A / 255.0 * opacity;
            byte Mix(byte top, byte low) => (byte)Math.Round(top * a + low * (1 - a));
            return Color.FromRgb(Mix(s.R, u.R), Mix(s.G, u.G), Mix(s.B, u.B));
        })).Distinct().ToArray();
    }

    private static Color[] Stops(Brush? brush) => brush switch { SolidColorBrush s => new[] { s.Color }, GradientBrush g => g.GradientStops.Select(s => s.Color).ToArray(), _ => Array.Empty<Color>() };

    private static double Contrast(Color a, Color b)
    {
        static double Light(Color c)
        {
            static double Part(byte v) { var x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        var (x, y) = (Light(a), Light(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
