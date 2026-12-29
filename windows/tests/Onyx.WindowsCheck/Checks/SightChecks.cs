using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The real models on photographs that others published for this, in OnyxTools\models\sight\test. The camera of this PC is never switched on.</summary>
internal sealed class SightChecks : ICheck
{
    public string Name => "sight";
    private static string Photos => Path.Combine(Eyes.Folder, "test");

    /// <param name="longest">As large as the models get them. The camera gives twice that.</param>
    private static Frame Photo(string name, double longest = 640)
    {
        BitmapSource all = new BitmapImage(new Uri(Path.Combine(Photos, name)));
        var small = longest / Math.Max(all.PixelWidth, all.PixelHeight);
        var made = new FormatConvertedBitmap(new TransformedBitmap(all, new ScaleTransform(small, small)), PixelFormats.Bgra32, null, 0);
        var bytes = new byte[made.PixelWidth * made.PixelHeight * 4];
        made.CopyPixels(bytes, made.PixelWidth * 4, 0);
        return new(bytes, made.PixelWidth, made.PixelHeight);
    }

    public async Task Run(Headless on, string folder)
    {
        if (!Eyes.Here || !Directory.Exists(Photos)) { await on.Story("the models or the photographs are not on this PC, so nothing was looked at", () => Task.CompletedTask); return; }

        await on.Story("each sign is read from a photograph of a hand", () =>
        {
            var wrong = new List<string>();
            foreach (var (photo, sign) in new[] { ("thumb_up.jpg", HandSign.Thumb), ("victory.jpg", HandSign.Two), ("fist.jpg", HandSign.Fist), ("pointing_up.jpg", HandSign.Point) })
            {
                using var eyes = new Eyes();
                // The second time it follows the hand and does not look for it.
                foreach (var time in new[] { "found", "followed" })
                    if (eyes.Hand(Photo(photo)) is var hand && (hand is null ? HandSign.None : Signs.Of(hand)) is var got && got != sign) wrong.Add($"{photo} {time}: {got}{(hand is null ? " (no hand)" : "")}");
            }
            Expect(wrong.Count == 0, string.Join("; ", wrong));
            return Task.CompletedTask;
        });

        await on.Story("a face is found, two pictures of one person are alike, and somebody else is not", () =>
        {
            using var eyes = new Eyes();
            float[] Of(string photo) { var f = Photo(photo); var faces = eyes.Faces(f); Expect(faces.Count == 1, $"{faces.Count} faces in {photo}"); return eyes.Print(f, faces[0]); }
            // The portrait is the first photograph again, cut otherwise.
            var (one, again, cut) = (Of("obama.jpg"), Of("obama2.jpg"), Of("portrait.jpg"));
            var key = new FaceKey(one, DateTime.Now);
            var others = new[] { "biden.jpg", "lin-manuel-miranda.png", "alex-lacamoire.png" }.Select(Of).ToList();
            var says = $"same {Core.Same.Alike(one, again):0.00} and {Core.Same.Alike(one, cut):0.00}, others {string.Join(", ", others.Select(o => Core.Same.Alike(one, o).ToString("0.00")))}";
            Expect(key.Is(again) && key.Is(cut) && !others.Any(key.Is), says);
            Console.WriteLine("  " + says);
            return Task.CompletedTask;
        });

        await on.Story("a hand counts only beside the owner's face, and a face is learned only when it is alone", async () =>
        {
            var settings = new Settings();
            using var sight = new Sight(settings);
            var signs = new List<HandSign>(); var backs = 0;
            sight.Signed += (s, _) => { if (s != HandSign.None) signs.Add(s); };
            sight.Back += () => backs++;
            var (thumb, me, other) = (Photo("thumb_up.jpg"), Photo("obama.jpg"), Photo("biden.jpg"));
            long now = 10_000_000;
            void Show(Frame f, int times, int ms = 200) { for (var i = 0; i < times; i++) sight.Look(f, now += ms); }
            Show(thumb, 6);
            Expect(signs.Count == 0, "a sign counted before a face was known");
            // The camera does not run here, so the lesson is begun by hand.
            typeof(Sight).GetField("lesson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(sight, new List<float[]>());
            typeof(Sight).GetField("lessonAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(sight, now);
            Show(me, FaceKey.Looks);
            Expect(sight.Key is not null, "the face was not learned: " + sight.Trouble);
            var seen = sight.Look(me, now += 1000);
            Expect(seen.Faces is [{ Owner: true }], "the owner is not known");
            Expect(sight.Look(other, now += 1000).Faces is [{ Owner: false }], "somebody else is taken for the owner");
            now += 5000;
            Show(thumb, 6);
            Expect(signs.Count == 0, "a hand counted long after the owner was seen");
            sight.Look(me, now += 1000);
            Show(thumb, 6);
            Expect(signs.SequenceEqual(new[] { HandSign.Thumb }), "after the owner: " + string.Join(", ", signs));
            Expect(new Sight(settings).Key is not null, "the face is not there after a new start");
            var was = backs;
            now += Sight.AwayMs + 1000;
            sight.Look(me, now);
            Expect(backs == was + 1, "nobody noticed that they are back");
            settings.Signs = false; signs.Clear();
            sight.Look(me, now += 1000); Show(thumb, 6);
            Expect(signs.Count == 0, "signs are off and one counted");
            // A picture of a run that is over comes late: its sign must not press a button that nothing lets go.
            settings.Signs = true; signs.Clear();
            sight.Look(me, now += 5000); for (var i = 0; i < 6; i++) sight.Look(thumb, now += 200, of: -1);
            Expect(signs.Count == 0, "a sign of an earlier run counted");
            sight.Forget();
            // They pressed Learn and left: whoever comes later is not learned.
            typeof(Sight).GetField("lesson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(sight, new List<float[]>());
            typeof(Sight).GetField("lessonAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(sight, now);
            now += 31_000; Show(other, FaceKey.Looks + 2);
            Expect(sight.Key is null && sight.Learning is null && sight.Trouble is not null, "somebody who came later was learned as the owner");
            Expect(new Sight(settings).Key is null, "the face was not forgotten");
            await Task.CompletedTask;
        });

        await on.Story("the fine picture of the camera is made small for the models, quickly, and they read the same in it", () =>
        {
            byte[]? kept = null;
            using var eyes = new Eyes();
            foreach (var (photo, sign) in new[] { ("thumb_up.jpg", HandSign.Thumb), ("fist.jpg", HandSign.Fist) })
            {
                var small = Sight.Small(Photo(photo, 1280), ref kept);
                Expect(Math.Max(small.Wide, small.High) == 640, $"{photo} is {small.Wide} x {small.High}");
                Expect(eyes.Hand(small) is { } hand && Signs.Of(hand) == sign, photo + " is read otherwise");
            }
            var already = Photo("obama.jpg");
            Expect(ReferenceEquals(Sight.Small(already, ref kept), already), "a small picture was copied");
            // Four points, two by two: their middle.
            var four = new Frame(new byte[1280 * 2 * 4], 1280, 2);
            for (var c = 0; c < 3; c++) { four.Bgra[c] = 10; four.Bgra[4 + c] = 20; four.Bgra[1280 * 4 + c] = 30; four.Bgra[1280 * 4 + 4 + c] = 40; }
            Expect(Sight.Small(four, ref kept) is { Wide: 640, High: 1 } one && one.Bgra[0] == 25 && one.Bgra[2] == 25 && one.Bgra[4] == 0, "the middle of four points is wrong");
            var camera = new Frame(new byte[1280 * 720 * 4], 1280, 720);
            Sight.Small(camera, ref kept);
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 20; i++) Sight.Small(camera, ref kept);
            var ms = clock.Elapsed.TotalMilliseconds / 20;
            Console.WriteLine($"  made small in {ms:0.0} ms");
            Expect(ms < 15, $"{ms:0.0} ms to make one small");
            return Task.CompletedTask;
        });

        await on.Story("one picture is looked at quickly enough", () =>
        {
            using var eyes = new Eyes();
            var (f, hand) = (Photo("obama.jpg"), Photo("victory.jpg"));
            double Ms(Action act) { act(); var c = Stopwatch.StartNew(); for (var i = 0; i < 10; i++) act(); return c.Elapsed.TotalMilliseconds / 10; }
            var (face, print, follow, search) = (Ms(() => eyes.Faces(f)), Ms(() => eyes.Print(f, eyes.Faces(f)[0])), Ms(() => eyes.Hand(hand)), Ms(() => eyes.Hand(f)));
            Console.WriteLine($"  faces {face:0} ms, with whose {print:0} ms, hand followed {follow:0} ms, hand searched {search:0} ms");
            Expect(face < 200 && follow < 70 && search < 70, $"faces {face:0} ms, hand {follow:0} ms, search {search:0} ms");
            return Task.CompletedTask;
        });
    }
}
