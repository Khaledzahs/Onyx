using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Onyx.App;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>How the words are written in the middle of the screen, and how the orb lives. Drawn into memory, no window shows.</summary>
internal sealed class StageChecks : ICheck
{
    public string Name => "stage";

    private const string Answer = "Your meeting moved to four. Maiz says that ten minutes are enough, and the room is the same.", Other = "Discord did not open. Try again.",
        Arabic = "انتقل اجتماعك إلى الساعة الرابعة، ويقول مايز إن عشر دقائق تكفي، والغرفة هي نفسها كما في الأسبوع الماضي.";
    private static readonly string Long = string.Join(' ', Enumerable.Repeat(Answer, 40));
    private const double Step = 1 / 60.0, Radius = 62;

    public async Task Run(Headless on, string folder)
    {
        foreach (var (language, text) in new[] { ("English", Answer), ("Arabic", Arabic), ("too long for the screen", Long) })
            await on.Story($"{language}: the letters are written one after another at an even pace, and none that is written ever moves", () => Ui(() =>
            {
                var s = new Shown();
                s.Say(text);
                Expect(s.Stage.Words.Text == text && UIElementAutomationPeer.CreatePeerForElement(s.Stage.Words)!.GetName() == text, "a screen reader does not get the whole text at once");
                var size = s.Stage.Words.RenderSize;
                var whole = new Shown(); whole.Say(text); whole.Words.Finish(); whole.Lay();
                var end = whole.Picture();
                var (all, last, looks, steps) = (0.0, 0.0, 0, new List<double>());
                for (double t = 0; s.Come(t, false, null); t += Step)
                {
                    var now = s.Words.Written;
                    Expect(now >= last, "a letter was taken back");
                    if (now > last) steps.Add(now - last);
                    if (s.Written && all == 0) all = t;
                    last = now;
                    Expect(s.Stage.Words.RenderSize == size, "the text changed its size");
                    if (steps.Count % 4 != 1 && !s.Written) continue;
                    // What is lit now is lit in the finished text at the same point. Half a pixel of the screen would be seen. The edge of the bubble grows and is no letter.
                    var picture = s.Picture();
                    var tip = s.Words.Tip!.Value;
                    int ink = 0, off = 0;
                    for (int i = 0; i < picture.Length; i++)
                    {
                        var at = new Point(i % s.Wide / 2.0, i / s.Wide / 2.0);
                        if ((picture[i] & 255) < 165 || !s.Words.Bubble.Contains(at) || at.X < Onyx.App.Answer.Across - 2 || at.X > s.Words.Bubble.Right - Onyx.App.Answer.Across + 2 || at.Y < 4 || at.Y > s.Words.Bubble.Bottom - 4 || (at - tip.At).Length < tip.Radius + 1.5) continue;
                        ink++;
                        if ((end[i] & 255) < 125) off++;
                    }
                    if (s.Words.Seen.Count() > 5) { looks++; Expect(ink > 100 && off < ink / 100, $"{off} of {ink} lit points are not where the finished text has them, {t:0.00} s"); }
                }
                Expect(looks > 5, $"only {looks} pictures were looked at");
                Expect(all is > 0.3 and < 0.53, $"it took {all:0.00} s");
                // The first and the last picture hold only a part of a step.
                var even = steps.Skip(1).SkipLast(1).ToList();
                Expect(even.Max() < even.Min() * 1.6 + 1, $"the pace is not even: from {even.Min():0.0} to {even.Max():0.0} letters in a picture");
                s.Lay();
                Expect(Far(end, s.Picture()) == 0, "at the end it is not the finished text");
            }));

        await on.Story("a spoken answer goes with the voice: never far ahead of it, never behind it, and all is there when it ends", () => Ui(() =>
        {
            const double Starts = 0.4, Lasts = 6;
            var s = new Shown();
            s.Say(Answer);
            double t = 0, last = 0;
            for (; t < Starts + Lasts - 0.3; t += Step)
            {
                double? told = t < Starts ? null : (t - Starts) / Lasts;
                Expect(s.Come(t, true, told), $"all was there after {t:0.0} s of {Starts + Lasts}");
                // In seconds of its voice.
                var ahead = (s.Words.Written / Answer.Length - (told ?? 0)) * Lasts;
                Expect(t < 0.8 || ahead > -0.1, $"the pen is {-ahead:0.00} s behind the voice, {t:0.00} s");
                Expect(ahead < 0.7, $"the pen is {ahead:0.00} s ahead of the voice, {t:0.00} s");
                Expect(s.Words.Written - last < 2, $"{s.Words.Written - last:0.0} letters came in one picture, {t:0.00} s");
                last = s.Words.Written;
            }
            for (; !s.Written; t += Step) { s.Come(t, t < Starts + Lasts, Math.Min(1, (t - Starts) / Lasts)); Expect(t < Starts + Lasts + 0.1, "the voice is over and letters are missing"); }
            while (s.Come(t, false, null)) { t += Step; Expect(t < Starts + Lasts + 1.2, "the dot does not go"); }
        }));

        await on.Story("a voice that never begins keeps no word back, and one that is cut leaves no half text", () => Ui(() =>
        {
            var s = new Shown();
            s.Say(Answer);
            double t = 0;
            for (; !s.Written; t += Step) { s.Come(t, true, null); Expect(t < Answer.Length / 14.0 + 0.6, "it waits for the voice"); }
            Expect(t > Answer.Length / 14.0 * 0.8, $"without a voice it was there after {t:0.0} s");
            s.Say(Other); s.Say(Answer);
            for (t = 0; t < 1.5; t += Step) s.Come(t, true, t / 6);
            Expect(!s.Written && s.Words.Written > 5, "nothing to cut");
            var cut = t;
            for (; !s.Written; t += Step) s.Come(t, false, null);
            Expect(t - cut < 0.4, $"the rest took {t - cut:0.00} s");
        }));

        await on.Story("a new answer in the middle of one: the old words go first, then the new ones come, and never both", () => Ui(() =>
        {
            var s = new Shown();
            s.Say(Answer);
            double t = 0;
            for (; t < 1; t += Step) s.Come(t, true, t / 6);
            var (stood, half) = (s.Letters(), s.Words.Written);
            Expect(Ink(stood) > 0, "nothing to replace");
            s.Say(Other);
            var from = t;
            s.Come(t, false, null);
            Expect(Ink(s.Letters()) > Ink(stood) * 0.5 && s.Words.Written == 0, "the old words were gone at once, or the new ones there");
            t += 0.125; s.Come(t, false, null);
            Expect(s.Words.Written == 0 && Ink(s.Letters()) == 0, "between the two something is left");
            for (; !s.Written; t += Step) s.Come(t, false, null);
            Expect(t - from < 0.67, $"it took {t - from:0.00} s");
            while (s.Come(t, false, null)) t += Step;
            var alone = new Shown(); alone.Say(Other); alone.Words.Finish(); alone.Lay();
            Expect(Far(alone.Picture(), s.Picture()) == 0, "something of the old words is left");
            // The same words with another face or a bar beside them go on, and do not begin again.
            s.Say(Answer); for (t = 0; t < 1; t += Step) s.Come(t, true, t / 6);
            var seen = s.Words.Written;
            s.Say(Answer);
            Expect(seen > 3 && s.Words.Written == seen, "the same words began again");
            // Windows may draw the sheet right after it was laid out anew, before the next picture of the words.
            var line = Ink(s.Letters());
            s.Stage.Dress(); s.Lay();
            Expect(Ink(s.Letters()) == line, "the line that is being written is gone for a moment");
            // Words that read from the other side go from where they stood, and their letters are not mirrored.
            foreach (var (old, next) in new[] { (Arabic, Other), (Other, Arabic), (Arabic, Answer) })
            {
                s = new Shown();
                s.Say(old);
                for (t = 0; s.Come(t, false, null); t += Step) { }
                stood = s.Letters();
                s.Say(next); s.Come(t, false, null);
                var (off, step) = (Far(stood, s.Letters()), Far(stood, stood.Prepend(0).SkipLast(1).ToArray()));
                Expect(off < step / 2, $"“{old[..12]}” is not where it stood when “{next[..12]}” is said: {off:0.00}, and one point further is {step:0.00}");
            }
        }));

        await on.Story("from any text to any other the bubble changes its size smoothly, and at no moment cuts a letter that can be seen", () => Ui(() =>
        {
            var all = new (string Text, bool Heard)[] { (Stage.Listening, true), ("Has my meeting with Maiz moved?", true), (string.Join(' ', Enumerable.Repeat("and the owner goes on", 12)), true), (Answer, false), (Other, false), (Arabic, false), (Long, false), ("It is three.", false) };
            var (sizes, looks) = (0, 0);
            foreach (var a in all)
                foreach (var b in all)
                    foreach (var wait in new[] { 5, 0.05, 0.3 })
                    {
                        var s = new Shown();
                        var names = $"“{a.Text[..Math.Min(30, a.Text.Length)]}” to “{b.Text[..Math.Min(30, b.Text.Length)]}”";
                        s.Say(a.Text, a.Heard);
                        double t = 0;
                        for (; t < wait && s.Come(t, false, null); t += Step) { }
                        var stand = s.Orb().X;
                        s.Say(b.Text, b.Heard);
                        var last = default(Rect);
                        for (var go = true; go; t += Step)
                        {
                            go = s.Come(t, false, null);
                            var bubble = s.Words.Bubble;
                            foreach (var letter in s.Words.Seen)
                            {
                                looks++;
                                if (letter.Left < bubble.Left + 8 || letter.Right > bubble.Right - 8 || letter.Top < bubble.Top + 4 || letter.Bottom > bubble.Bottom - 4) Expect(false, $"{names}: a letter at {letter} is cut by a bubble at {bubble}, {t:0.00} s");
                            }
                            Expect(Math.Abs(s.Orb().X - stand) < 1, "the orb moved to the side");
                            // A whole screen of words comes so fast that its first line is there in one picture.
                            if (last.Width > 0 && bubble != last && b.Text != Long) { sizes++; Expect(Math.Abs(bubble.Width - last.Width) < 150 && Math.Abs(bubble.Height - last.Height) < Math.Max(30, s.Words.ActualHeight / 4), $"{names}: the bubble jumped from {last} to {bubble}, {t:0.00} s"); }
                            last = bubble;
                        }
                        Expect(Math.Abs(last.Left + last.Width / 2 - s.Words.ActualWidth / 2) < 1 && last.Height <= s.Words.ActualHeight + 1, $"{names}: at the end the bubble at {last} does not stand in the middle of {s.Words.RenderSize}");
                        var middle = s.Words.TranslatePoint(new(s.Words.ActualWidth / 2, 0), s.Stage.Orb).X - s.Stage.Orb.Width / 2;
                        Expect(Math.Abs(middle) < 1, $"{names}: it stands {middle:0.0} beside the orb");
                    }
            Expect(sizes > 200 && looks > 1000, $"only {sizes} sizes and {looks} letters were looked at");
        }));

        await on.Story("the owner's words stand on a dark pill, smaller than an answer: it widens smoothly, never gets smaller while words come, and closes round them at the end", () => Ui(() =>
        {
            foreach (var all in new[] { "Tell Maiz that I am ten minutes late and ask him whether the room is still the same as last week", Arabic })
            {
                var s = new Shown();
                var words = all.Split(' ');
                var (orb, t, wide, most) = (default(Point?), 0.0, 0.0, 0.0);
                s.Say(Stage.Listening, heard: true);
                for (; t < 0.5; t += Step) s.Come(t, false, null);
                for (int n = 1; n <= words.Length; n++)
                {
                    // Now and then what was understood gets shorter, for speech is heard again with each word.
                    s.Say(string.Join(' ', words[..(n % 5 == 4 ? n - 2 : n)]), heard: true);
                    // In the middle of it too: they often speak faster than it writes.
                    var from = t;
                    for (var go = true; go && t - from < (n % 3 == 0 ? 0.05 : 9); t += Step)
                    {
                        Expect(t - from < 1, $"it never rests after word {n}");
                        go = s.Come(t, false, null);
                        var now = s.Words.Bubble;
                        Expect(now.Width >= wide, $"the pill went from {wide:0} to {now.Width:0} with word {n}");
                        most = Math.Max(most, wide > 0 ? now.Width - wide : 0);
                        wide = now.Width;
                        Expect(Math.Abs(now.Left + now.Width / 2 - s.Words.ActualWidth / 2) < 1, "the pill left the middle");
                        Expect(s.Words.Tip is null, "the owner's words are written with the dot of an answer");
                    }
                    Expect(orb is null || orb == s.Orb(), "the orb moved");
                    orb = s.Orb();
                }
                Expect(most < 60 && wide > 400, $"it jumped by {most:0} on its way to {wide:0}");
                s.Say(all, heard: true, hears: false);
                var closes = 0.0;
                for (var (go, last) = (true, wide); go; t += Step) { go = s.Come(t, false, null); closes = Math.Max(closes, last - s.Words.Bubble.Width); last = s.Words.Bubble.Width; }
                Expect(closes < (wide - s.Words.Bubble.Width) * 0.4 + 1, $"it snaps shut by {closes:0} of {wide - s.Words.Bubble.Width:0}");
                var widest = s.Words.Seen.Max(l => l.Right) - s.Words.Seen.Min(l => l.Left);
                Expect(s.Words.Bubble.Width < wide - 10 && Math.Abs(s.Words.Bubble.Width - widest - 36) < 4, $"at the end it is {s.Words.Bubble.Width:0} wide round words of {widest:0}, and it was {wide:0}");
                var (size, ink) = (s.Stage.Words.FontSize, ((SolidColorBrush)s.Stage.Words.Foreground).Color);
                s.Say(all);
                Expect(size is 15 or 16 && s.Stage.Words.FontSize is >= 18 and <= 20 && ink == Color.FromRgb(0xB4, 0xEC, 0xF8) && ((SolidColorBrush)s.Stage.Words.Foreground).Color is var said && said == Color.FromRgb(0xD8, 0xF8, 0xFF) && said.R > ink.R + 30, "they look like an answer");
            }
        }));

        await on.Story("the four bars and the caret: they are there while the owner is heard, the bars follow the voice, and the caret stands behind the last letter", () => Ui(() =>
        {
            foreach (var text in new[] { "Has my meeting moved", "انتقل اجتماعي" })
            {
                var s = new Shown();
                s.Say(text, heard: true);
                double t = 0;
                // Light points in the pill behind the last letter, and how wide the last of them stands from it.
                (int Much, double First) Behind(double loud, double seconds)
                {
                    for (var from = t; t - from < seconds; t += Step) { s.Come(t, false, null); s.Stage.Move(t, null, loud); }
                    s.Lay();
                    var end = s.Words.Seen.Max(l => l.Right);
                    var lit = s.Picture(Brushes.Black).Select((p, i) => (P: p & 255, X: i % s.Wide / 2.0)).Where(p => p.P > 170 && p.X > end + 0.5 && p.X < s.Words.Bubble.Right - 4).ToList();
                    return (lit.Count, lit.Count == 0 ? 99 : lit.Min(p => p.X) - end);
                }
                var (quiet, half, loud) = (Behind(0, 1), Behind(0.5, 0.5), Behind(1, 0.5));
                Expect(quiet.First < 4 && loud.First < 4, $"the caret stands {quiet.First:0.0} behind the last letter");
                Expect(half.Much > quiet.Much * 1.15 && loud.Much > half.Much * 1.15, $"{quiet.Much}, {half.Much} and {loud.Much} light points for a silence, half and all of the voice");
                Expect(Behind(0, 0.5).Much < half.Much, "the bars stay up after the voice");
                s.Say(text, heard: true, hears: false);
                Expect(Behind(1, 0.5).Much == 0, "they are there though nobody listens any more");
            }
        }));

        await on.Story("the pen dot is as high as a small letter, runs directly behind the last letter and never on one, and slips out of the bubble at the end", () => Ui(() =>
        {
            foreach (var text in new[] { Answer, Other, Arabic })
            {
                var s = new Shown();
                s.Say(text);
                double t = 0;
                var (lasts, white, before, looks, slips) = (text.Length / 14.0, 0, 0.0, 0, 0);
                for (; !s.Written; t += Step)
                {
                    s.Come(t, true, Math.Min(1, t / lasts));
                    if (s.Written) break;
                    before = s.Words.Tip!.Value.At.X;
                    var (tip, letters) = (s.Words.Tip!.Value, s.Words.Seen.ToList());
                    Expect(tip.Radius * 2 / s.Stage.Words.FontSize is > 0.42 and < 0.6, $"it is {tip.Radius * 2} high");
                    Expect(s.Words.Bubble.Contains(new Rect(tip.At.X - tip.Radius, tip.At.Y - tip.Radius, 2 * tip.Radius, 2 * tip.Radius)), "it is not in the bubble");
                    var line = letters.Where(l => l.Top < tip.At.Y && l.Bottom > tip.At.Y).ToList();
                    if (line.Count == 0) continue;
                    var gap = tip.At.X - tip.Radius - line.Max(l => l.Right);
                    Expect(gap > 1, $"it lies on a letter, {t:0.00} s");
                    if (looks++ % 7 != 0) continue;
                    // On the picture: from the dot back to the first lit point of its line. A blank is between them now and then.
                    var (picture, left) = (s.Picture(), (int)((tip.At.X - tip.Radius) * 2) - 1);
                    bool Lit(int x) => Enumerable.Range((int)(line[0].Top * 2), (int)(line[0].Height * 2)).Any(y => (picture[y * s.Wide + x] & 255) > 135);
                    var free = Enumerable.Range(0, left).TakeWhile(n => !Lit(left - n)).Count() / 2.0;
                    Expect(free is >= 1 and < 14, $"there are {free:0.0} between it and what is written, {t:0.00} s");
                }
                for (var last = before; s.Come(t, false, null); t += Step)
                {
                    var tip = s.Words.Tip!.Value;
                    Expect(tip.At.X >= last - 0.01 && tip.At.X - last < 60, $"it went from {last:0} to {tip.At.X:0}");
                    if (tip.At.X > last + 0.01) slips++;
                    last = tip.At.X;
                    if (tip.Much < 1 || tip.At.X - tip.Radius < s.Words.Bubble.Right + 2) continue;
                    if (white++ % 5 == 0) Expect(s.Light(tip.At) is > 230, $"outside it is no light but {s.Light(tip.At)}, at {tip.At} beside {s.Words.Bubble}");
                }
                Expect(white > 10, "it never left the bubble");
                Expect(slips is > 12 and < 30, $"it was outside after {slips} pictures");
                Expect(s.Words.Tip is null, "it stays");
            }
        }));

        await on.Story("at rest the sphere is perfectly round and turns once in 25 to 30 seconds, and nothing else moves", () => Ui(() =>
        {
            foreach (var radius in new[] { Radius, 110 })
            {
                var orb = new Orb(radius);
                Expect(orb.Dots.Count is >= 540 and <= 580, $"{orb.Dots.Count} dots");
                for (double t = 0; t < 10; t += Step)
                {
                    orb.Move(t, null);
                    var out_ = Outline(orb, radius);
                    Expect(out_.Min() > 0.99 && out_.Max() < 1.01, $"{radius}: it is not round, from {out_.Min():0.000} to {out_.Max():0.000}, {t:0.0} s");
                }
                // The same picture comes again after one turn.
                var start = orb.Dots.Select(d => d.At).ToArray();
                var (best, when) = (double.MaxValue, 0.0);
                for (double t = 10; t < 45; t += Step)
                {
                    orb.Move(t, null);
                    if (t > 15 && orb.Dots.Zip(start).Sum(p => (p.First.At - p.Second).Length) is var off && off < best) (best, when) = (off, t - 10);
                }
                Expect(when is >= 25 and <= 30 && best / orb.Dots.Count < radius * 0.02, $"{radius}: one turn took {when:0.0} s, and the dots are {best / orb.Dots.Count:0.00} from where they were");
                // One in front is about 1.1 % of the width, one behind about half of that, and no dot lies behind its disc.
                var (front, behind) = (orb.Dots.Max(d => d.Radius) / radius, orb.Dots.Min(d => d.Radius) / radius);
                Expect(front is > 0.011 and < 0.02 && behind / front is > 0.25 and < 0.6, $"{radius}: {front:0.000} in front and {behind:0.000} behind");
            }
        }));

        await on.Story("the sphere swells with the voice into 5 to 7 lobes that wander, and is round again half a second after it", () => Ui(() =>
        {
            foreach (var radius in new[] { Radius, 16 })
            {
                var (orb, t) = (new Orb(radius), 0.0);
                orb.Show(Face.Did);
                double[] After(double seconds, double? loud, double heard = 0) { for (var from = t; t - from < seconds; t += Step) orb.Move(t, loud, heard); return Outline(orb, radius); }
                var (most, soft, lobes, blue) = (new List<double>(), new List<double>(), new List<int>(), 0.0);
                After(1, 1);
                for (int i = 0; i < 30; i++)
                {
                    var was = After(0.1, 1);
                    most.Add(was.Max());
                    lobes.Add(Enumerable.Range(0, was.Length).Count(k => was[k] > was[(k + 1) % was.Length] && was[k] >= was[(k + was.Length - 1) % was.Length] && was[k] - Enumerable.Range(1, 4).Min(n => Math.Min(was[(k + n) % was.Length], was[(k + was.Length - n) % was.Length])) > 0.04));
                    blue = Math.Max(blue, orb.Dots.Average(d => d.Blue));
                    var next = After(0.4, 1);
                    Expect(was.Zip(next).Average(p => Math.Abs(p.First - p.Second)) > 0.03, $"{radius}: after 0.4 s it has the same outline");
                }
                Expect(most.All(m => m is > 1.10 and < 1.30), $"{radius}: with a loud voice it reaches {most.Min():0.00} to {most.Max():0.00}");
                if (radius > 20) Expect(lobes.Average() is >= 4 and <= 7.5, $"{lobes.Average():0.0} lobes");
                Expect(blue > 0.5, $"{radius}: the dots do not turn blue");
                After(1, 0.15);
                for (int i = 0; i < 30; i++) soft.Add(After(0.1, 0.15).Max());
                Expect(soft.Average() < 1 + (most.Average() - 1) * 0.6 && soft.Average() > 1.02, $"{radius}: a soft voice swells it to {soft.Average():0.00}, a loud one to {most.Average():0.00}");
                After(1, 1);
                var silent = After(0.5, null);
                Expect(silent.Max() < 1.01 && silent.Min() > (radius > 20 ? 0.99 : 0.95), $"{radius}: half a second after the voice it goes from {silent.Min():0.000} to {silent.Max():0.000}");
                // The owner's voice moves it a little, and only while it listens.
                orb.Show(Face.Hears);
                var heard = Enumerable.Range(0, 20).Select(_ => After(0.1, null, 1).Max()).Skip(5).Max();
                Expect(heard is > 1.02 and < 1.075, $"{radius}: the owner's voice swells it to {heard:0.000}");
                orb.Show(Face.Did);
                After(1, null, 1);
                Expect(After(0.1, null, 1).Max() < 1.01, $"{radius}: it moves with the microphone though it does not listen");
            }
        }));

        await on.Story("no dot ever jumps: with a voice that begins and ends at once, from state to state, and after a pause", () => Ui(() =>
        {
            var faces = Enum.GetValues<Face>();
            foreach (var step in new[] { 1 / 60.0, 1 / 30.0 })
            {
                var (orb, r, t, most) = (new Orb(Radius), new Random(3), 0.0, 0.0);
                orb.Move(0, null);
                var last = orb.Dots.ToArray();
                double? loud = null;
                for (int i = 0; i < 1500; i++)
                {
                    // Slower than the screen it is only drawn while it is silent.
                    if (i % 12 == 0 && step < 0.02) loud = r.Next(4) == 0 ? null : r.Next(3) / 2.0;
                    if (i % 40 == 0) orb.Show(faces[r.Next(faces.Length)]);
                    t += i % 200 == 199 ? 9 : step;
                    orb.Move(t, loud, r.NextDouble());
                    var now = orb.Dots;
                    for (int k = 0; k < last.Length; k++)
                    {
                        var far = (now[k].At - last[k].At).Length;
                        if (i % 200 == 199) Expect(far < 11.5, $"after a pause a dot moved {far:0.0}"); else most = Math.Max(most, far);
                        Expect(i % 200 == 199 || Math.Abs(now[k].Light - last[k].Light) < 0.35, $"a dot went from {last[k].Light:0.00} to {now[k].Light:0.00} of its light");
                    }
                    last = now.ToArray();
                }
                // It is 124 wide, and that are 3 % of it.
                Expect(most < 3.8, $"a dot moved {most:0.0} between two pictures, {step:0.000} s apart");
            }
        }));

        await on.Story("the states differ in grey too, and each can be seen on a white, a black and a photo-like ground", () => Ui(() =>
        {
            foreach (var (radius, bare) in new[] { (Radius, false), (16.0, true) })
            {
                var size = new Size(new Orb(radius, backed: !bare).Width, new Orb(radius, backed: !bare).Width);
                (int[] Grey, int[] All) Look(Face face, double? loud, Brush ground, double heard = 0)
                {
                    var orb = new Orb(radius, backed: !bare);
                    orb.Show(face);
                    for (double t = 0; t < 2; t += Step) orb.Move(t, loud, heard);
                    orb.Measure(size); orb.Arrange(new Rect(size)); orb.UpdateLayout();
                    var under = new DrawingVisual(); using (var d = under.RenderOpen()) d.DrawRectangle(ground, null, new Rect(size));
                    var all = Pixels(orb, size, under);
                    return (all.Select(p => (int)(0.2126 * (p >> 16 & 255) + 0.7152 * (p >> 8 & 255) + 0.0722 * (p & 255))).ToArray(), all);
                }
                var photo = new LinearGradientBrush(new GradientStopCollection { new(Color.FromRgb(0xE0, 0x7A, 0x9C), 0), new(Color.FromRgb(0xF4, 0xD2, 0x90), 0.4), new(Color.FromRgb(0x24, 0x5B, 0xC8), 1) }, 40);
                // A small one has no disc of its own: it stands on the film of the bar.
                var glass = new SolidColorBrush(Color.FromRgb(0x02, 0x0F, 0x15));
                var states = new (string Name, Func<Brush, (int[] Grey, int[] All)> See)[] { ("rest", g => Look(Face.Did, null, g)), ("speaks", g => Look(Face.Did, 0.8, g)), ("listens", g => Look(Face.Hears, null, g, 0.6)), ("works", g => Look(Face.Works, null, g)), ("asks", g => Look(Face.Asks, null, g)), ("wrong", g => Look(Face.Wrong, null, g)) };
                foreach (var ground in bare ? new Brush[] { glass } : new Brush[] { Brushes.White, Brushes.Black, photo })
                {
                    var seen = states.Select(s => (s.Name, s.See(ground).Grey)).ToList();
                    foreach (var (name, grey) in seen)
                    {
                        // Within the sphere: the points of light against what is between them, 3 to 1.
                        var wide = (int)Math.Ceiling(size.Width * 2);
                        var inside = grey.Where((_, i) => Math.Sqrt(Math.Pow(i % wide - wide / 2.0, 2) + Math.Pow(i / wide - wide / 2.0, 2)) < radius * 1.8).OrderBy(v => v).ToList();
                        double Shine(int v) => (v <= 10 ? v / 3294.6 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4)) + 0.05;
                        var (dark, lit) = (Shine(inside[inside.Count / 2]), inside.Count(v => Shine(v) >= 3 * Shine(inside[inside.Count / 2])));
                        Expect(dark < 0.07 && lit > (bare ? 60 : 500), $"{radius} on {ground}: only {lit} points of “{name}” stand out from {dark:0.000}");
                    }
                    // One that speaks has another outline, which is looked at in a story of its own.
                    seen.RemoveAll(s => s.Name == "speaks");
                    for (int a = 0; a < seen.Count; a++)
                        for (int b = a + 1; b < seen.Count; b++)
                        {
                            // A soft look at both: one that is as bright, with its dots elsewhere, would else count as another.
                            var (x, y) = (Blurred(seen[a].Grey), Blurred(seen[b].Grey));
                            var far = x.Zip(y).Sum(p => Math.Abs(p.First - p.Second)) / Math.Max(x.Sum(), y.Sum());
                            Expect(far > 0.2, $"{radius} on {ground}: “{seen[a].Name}” and “{seen[b].Name}” look the same in grey, {far:0.00}");
                        }
                }
                // Trouble is an ember, and nothing else is.
                foreach (var (name, see) in states)
                {
                    var lit = see(bare ? glass : Brushes.Black).All.Where(p => Math.Max(p >> 16 & 255, p & 255) > 90).ToList();
                    Expect(lit.All(p => (p >> 16 & 255) > (p & 255) * 1.2) == (name == "wrong") && lit.Any(p => (p >> 16 & 255) > (p & 255) * 1.1) == (name == "wrong"), $"{radius}: “{name}” has the wrong colour");
                }
                double[] Blurred(int[] grey)
                {
                    var (wide, cell) = ((int)Math.Ceiling(size.Width * 2), bare ? 8 : 24);
                    var cells = wide / cell;
                    // Only what is lighter than the disc.
                    bool In(int x, int y) => Math.Sqrt(Math.Pow(x - wide / 2.0, 2) + Math.Pow(y - wide / 2.0, 2)) < radius * 2.6;
                    var disc = grey.Where((_, i) => In(i % wide, i / wide)).OrderBy(v => v).ElementAt((int)(radius * radius * 10)) + 2;
                    var all = new double[cells * cells];
                    for (int y = 0; y < cells * cell; y++) for (int x = 0; x < cells * cell; x++) if (In(x, y)) all[y / cell * cells + x / cell] += Math.Max(0, grey[y * wide + x] - disc);
                    return all;
                }
            }
        }));

        await on.Story("a small sphere has fewer dots, and none of those in front touches another", () => Ui(() =>
        {
            foreach (var radius in new[] { 12.0, 16, 20, Radius, 110 })
            {
                var orb = new Orb(radius);
                orb.Move(0, null);
                var front = orb.Dots.Where(d => d.Light > 0.8).ToList();
                var least = front.Min(a => front.Where(b => b != a).Min(b => (a.At - b.At).Length - a.Radius - b.Radius));
                Expect(front.Count > 10 && least > 1, $"{radius}: {orb.Dots.Count} dots, and two of them are {least:0.0} apart");
            }
        }));

        await on.Story("the sphere of Mega is another one, in grey too, and the sheet shows it for what Mega says and for nothing else", () => Ui(() =>
        {
            static int[] Grey(int[] picture) => picture.Select(p => (int)(0.3 * (p >> 16 & 255) + 0.59 * (p >> 8 & 255) + 0.11 * (p & 255)) * 0x10101 | p & unchecked((int)0xFF000000)).ToArray();
            foreach (var radius in new[] { Radius, 110 })
            {
                var (onyx, mega) = (new Orb(radius), new Orb(radius));
                mega.Show(Face.Did, mega: true);
                onyx.Move(0, null); mega.Move(0, null);
                Expect(Far(Grey(Seen(onyx)), Grey(Seen(mega))) > 0.3, $"{radius}: in grey they differ by {Far(Grey(Seen(onyx)), Grey(Seen(mega))):0.00}");
                // A sphere within a sphere: a third of the dots, and nothing outside of the old outline.
                double Out(Orb.Dot d) => (d.At - new Point(mega.Width / 2, mega.Height / 2)).Length / radius;
                Expect(mega.Dots.Where((_, i) => i % 3 == 0).Max(Out) is > 0.48 and < 0.6 && mega.Dots.Max(Out) is > 0.97 and < 1.02, "there is no stone in the stone");
                // One becomes the other in well under a second, and never jumps.
                var before = onyx.Dots.Select(d => d.At).ToArray();
                onyx.Show(Face.Did, mega: true);
                Expect(onyx.Stirs, "it stands still while it changes");
                for (double t = 0; t < 0.8; t += Step)
                {
                    onyx.Move(t, null);
                    var most = onyx.Dots.Zip(before).Max(p => (p.First.At - p.Second).Length) / radius;
                    Expect(most < 0.12, $"{radius}: a dot jumped {most:0.00}");
                    before = onyx.Dots.Select(d => d.At).ToArray();
                }
                Expect(!onyx.Stirs && onyx.Dots.Where((_, i) => i % 3 == 0).Max(Out) < 0.6, "it did not become Mega's");
            }
            var s = new Shown();
            s.Say("Mega: I would wait."); Expect(s.Stage.Orb.Mega, "Mega speaks, and it is the sphere of Onyx");
            s.Say("Onyx: I would not."); Expect(!s.Stage.Orb.Mega, "Onyx speaks, and it is the sphere of Mega");
            s.Say("Mega: research lasers", true); Expect(!s.Stage.Orb.Mega, "the owner's own words count as Mega's");
            var bar = new Bar();
            bar.Say("Mega: I would wait.", Face.Did, Array.Empty<JobLine>(), null, false); Expect(bar.Orb.Mega, "in the bar it is the sphere of Onyx");
            bar.Say("Mega is on it.", Face.Did, Array.Empty<JobLine>(), null, false); Expect(!bar.Orb.Mega, "a word about Mega counts as Mega's");
        }));

        await on.Story("it comes out of a larger, fainter cloud and holds up no word, and it goes by drawing in", () => Ui(() =>
        {
            var s = new Shown();
            s.Say(Other);
            s.Stage.Orb.Come();
            var (first, all, t) = (double.NaN, double.NaN, 0.0);
            for (; t < 1; t += Step)
            {
                s.Come(t, false, null);
                if (s.Written && double.IsNaN(all)) all = t;
                if (double.IsNaN(first) && s.Words.Written >= 1) first = t;
                s.Stage.Orb.Move(t, null);
            }
            Expect(first < 0.25 && all < 0.55, $"the first letter came after {first:0.00} s and the last after {all:0.00} s");

            var orb = new Orb(Radius);
            void To(double end) { for (; t < end; t += Step) orb.Move(t, null); }
            double Size() => Outline(orb, Radius).Max();
            To(2); Expect(orb.Opacity == 1, "without an arrival it is there");
            orb.Come();
            To(2.05); var (size, much) = (Size(), orb.Opacity);
            Expect(size is > 1.15 and < 1.7 && much < 0.5, $"it begins {size:0.00} as large and {much:0.00} there");
            for (var end = 2.1; end < 2.4; end += 0.05) { To(end); Expect(Size() <= size + 0.001 && orb.Opacity >= much, "it does not gather evenly"); (size, much) = (Size(), orb.Opacity); }
            To(2.4); Expect(Size() < 1.01 && orb.Opacity == 1, $"after 0.35 s it is {Size():0.00} as large and {orb.Opacity:0.00} there");
            orb.Leave();
            To(2.52); Expect(Size() < 0.97 && orb.Opacity is > 0.1 and < 0.9, $"on its way it is {Size():0.00} as large and {orb.Opacity:0.00} there");
            To(2.7); Expect(orb.Opacity == 0, "it is still there");
            orb.Come(); To(3.5); Expect(orb.Opacity == 1, "it did not come back");
        }));

        await on.Story("without movement every answer is there at once, also when it is switched off in the middle, and the sphere stands still", () => Ui(() =>
        {
            var s = new Shown();
            s.Say(Answer); s.Come(0, true, null); s.Come(0.4, true, null);
            Look.Motion = () => false;
            Expect(!s.Come(0.41, true, 0.1) && s.Written && s.Stage.Words.Clip is null, "the rest never came");
            foreach (var (words, heard) in new[] { (Other, false), ("Has my meeting moved", true), ("Has my meeting moved to four", true), (Answer, false) })
            {
                s.Say(words, heard);
                Expect(!s.Words.Coming && s.Stage.Words is { Opacity: 1, Clip: null } && !s.Come(0, true, null) && s.Words.Tip is null, "it moves");
                Expect(s.Words.Bubble.Width > 60 && s.Words.Bubble.Height > 40, $"the bubble is {s.Words.Bubble}");
            }
            foreach (var face in Enum.GetValues<Face>())
            {
                static int[] Now(Orb orb, Face face) { orb.Show(face); return Seen(orb); }
                // Switched off while it comes, while it speaks, and after it went.
                foreach (var (what, seconds) in new[] { ("comes", 0.2), ("speaks", 2.0), ("went", 3.0) })
                {
                    var (still, other) = (new Orb(Radius), new Orb(Radius));
                    Look.Motion = () => true;
                    other.Show(Face.Hears); other.Come();
                    for (double t = 0; t < seconds; t += Step) { if (what == "went" && Math.Abs(t - 2) < Step / 2) other.Leave(); other.Move(t, 0.8); }
                    Look.Motion = () => false;
                    if (what == "went") other.Come();
                    Expect(Far(Now(still, face), Now(other, face)) == 0 && other.Opacity == 1, $"{face}: it is not as one that never moved, switched off when it {what}");
                }
            }
        }));

        await on.Story("a loud voice counts as loud, and a quiet room as nothing", () => Ui(() =>
        {
            var o = new Overlay();
            float After(double loud) { o.Hears(Enumerable.Range(0, 480).Select(i => (float)(loud * Math.Sin(i * 0.3))).ToArray()); return (float)typeof(Overlay).GetField("heard", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(o)!; }
            Expect(After(0) == 0 && After(0.002) < 0.05 && After(0.05) is > 0.4f and < 0.95f && After(0.7) == 1, $"{After(0.002)}, {After(0.05)}, {After(0.7)}");
            o.Hears(Array.Empty<float>());
        }));
    }

    /// <summary>How far the sphere reaches, in parts of its radius, in each of 24 directions, or 12 when it has few dots.</summary>
    private static double[] Outline(Orb orb, double radius)
    {
        var (all, middle) = (new double[radius > 20 ? 24 : 12], orb.Width / 2);
        foreach (var d in orb.Dots)
        {
            var at = d.At - new Point(middle, middle);
            var side = (int)((Math.Atan2(at.Y, at.X) / Math.PI + 1) / 2 * all.Length) % all.Length;
            all[side] = Math.Max(all[side], at.Length / radius);
        }
        return all;
    }

    /// <summary>A stage as it stands in its window on a usual screen.</summary>
    private sealed class Shown
    {
        public Stage Stage { get; } = new();
        public Answer Words { get; }
        private Size window;
        public Shown() => Words = (Answer)VisualTreeHelper.GetParent(Stage.Words);
        /// <summary>All letters are written.</summary>
        public bool Written => Words.Tip is null ? !Words.Coming : Words.Written >= Stage.Words.Text.Length - 1 || Stage.Words.Clip is null;
        /// <summary>The width of <see cref="Picture"/>.</summary>
        public int Wide => (int)Math.Ceiling(Words.RenderSize.Width * 2);

        /// <summary>What Sheet.Show does, without a window.</summary>
        public void Say(string words, bool heard = false, bool hears = true)
        {
            Stage.Say(words, heard ? hears ? Face.Hears : Face.Works : Face.Asks, heard);
            var (_, _, w, h) = Stage.Fit(new Native.RECT { Right = 1920, Bottom = 1032 }, 1);
            window = new Size(w, h);
            Stage.Glass.Opacity = 1;
            Lay();
        }

        public bool Come(double seconds, bool spoken, double? told) { if (seconds > 120) Expect(false, "it never rests"); var more = Stage.Come(seconds, spoken, told); Lay(); return more; }
        public Point Orb() => Stage.Orb.TranslatePoint(default, (UIElement)Stage.Content);

        public void Lay()
        {
            var root = (FrameworkElement)Stage.Content;
            root.Measure(window); root.Arrange(new Rect(window)); root.UpdateLayout();
        }

        /// <summary>Only the bubble with its words, on that ground. Arabic is mirrored back, so that every line begins on the left as its places do.</summary>
        public int[] Picture(Brush? ground = null)
        {
            var all = Pixels(Words, Words.RenderSize, Flat(ground ?? Brushes.Black));
            return Words.FlowDirection == FlowDirection.LeftToRight ? all : all.Select((_, i) => all[i / Wide * Wide + Wide - 1 - i % Wide]).ToArray();
        }

        /// <summary>How light the window is at this place of the bubble, on black.</summary>
        public int Light(Point at)
        {
            var root = (FrameworkElement)Stage.Content;
            var there = Words.TranslatePoint(at, root);
            return Pixels(root, window, Flat(Brushes.Black))[(int)(there.Y * 2) * (int)Math.Ceiling(window.Width * 2) + (int)(there.X * 2)] & 255;
        }

        /// <summary>The lit points under the orb, in the window.</summary>
        public int[] Letters()
        {
            var under = (int)((Orb().Y + Stage.Orb.ActualHeight + 4) * 2) * (int)Math.Ceiling(window.Width * 2);
            return Pixels((FrameworkElement)Stage.Content, window).Select((p, i) => i > under && (p >> 24 & 255) > 200 && (p >> 8 & 255) > 135 ? (p >> 8 & 255) << 24 : 0).ToArray();
        }
    }

    /// <summary>An orb by itself, at twice its size.</summary>
    private static int[] Seen(Orb orb)
    {
        var size = new Size(orb.Width, orb.Height);
        orb.Measure(size); orb.Arrange(new Rect(size)); orb.UpdateLayout();
        return Pixels(orb, size);
    }

    private static Visual Flat(Brush ground) { var under = new DrawingVisual(); using (var d = under.RenderOpen()) d.DrawRectangle(ground, null, new Rect(0, 0, 4000, 4000)); return under; }

    private static int[] Pixels(FrameworkElement of, Size size, Visual? under = null)
    {
        var (wide, high, at) = ((int)Math.Ceiling(size.Width * 2), (int)Math.Ceiling(size.Height * 2), VisualTreeHelper.GetOffset(of));
        // It is drawn at its place in what it stands in, and only it is wanted.
        var (x, y) = ((int)Math.Round(at.X * 2), (int)Math.Round(at.Y * 2));
        var picture = new RenderTargetBitmap(wide + x, high + y, 192, 192, PixelFormats.Pbgra32);
        if (under is not null) picture.Render(under);
        picture.Render(of);
        var all = new int[wide * high];
        picture.CopyPixels(new Int32Rect(x, y, wide, high), all, wide * 4, 0);
        return all;
    }

    private static long Ink(int[] picture) => picture.Sum(p => (long)(p >> 24 & 255));
    /// <summary>How much two pictures differ, as a part of what there is on the first.</summary>
    private static double Far(int[] a, int[] b)
    {
        Expect(a.Length == b.Length && Ink(a) > 0, "two pictures of different sizes, or nothing on them");
        return a.Zip(b).Sum(p => (double)new[] { 0, 8, 16, 24 }.Max(k => Math.Abs((p.First >> k & 255) - (p.Second >> k & 255)))) / Ink(a);
    }

    /// <summary>On a thread that may draw, and with movement.</summary>
    private static Task Ui(Action story)
    {
        var done = new TaskCompletionSource();
        var ui = new Thread(() =>
        {
            typeof(Look).GetField(nameof(Look.Changed), BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, null);
            (Look.Contrast, Look.TextSize, Look.Motion) = (() => false, () => 1, () => true);
            Look.Reread();
            try { story(); done.SetResult(); } catch (Exception e) { done.SetException(e); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        return done.Task;
    }
}
