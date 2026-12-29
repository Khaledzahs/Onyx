using System.IO;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Onyx.Core;

namespace Onyx.App;

/// <summary>One picture of the camera, four bytes for each point: blue, green, red and nothing.</summary>
internal sealed record Frame(byte[] Bgra, int Wide, int High)
{
    /// <summary>The colour at a place between the points. Outside it is black.</summary>
    public (float B, float G, float R) At(double x, double y)
    {
        var (left, top) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (fx, fy) = ((float)(x - left), (float)(y - top));
        float b = 0, g = 0, r = 0;
        for (var i = 0; i < 4; i++)
        {
            var (px, py) = (left + (i & 1), top + (i >> 1));
            if (px < 0 || py < 0 || px >= Wide || py >= High) continue;
            var much = ((i & 1) == 0 ? 1 - fx : fx) * ((i >> 1) == 0 ? 1 - fy : fy);
            var at = (py * Wide + px) * 4;
            b += much * Bgra[at]; g += much * Bgra[at + 1]; r += much * Bgra[at + 2];
        }
        return (b, g, r);
    }
}

/// <summary>A face in a picture, in its points.</summary>
/// <param name="Marks">The eye, the other eye, the nose and both corners of the mouth, from the left of the picture.</param>
internal sealed record FaceSeen(RectD Box, PointD[] Marks, double Sure);

/// <summary>
/// Finds faces and a hand in a picture, and tells faces apart. YuNet and SFace of the OpenCV Zoo, and MediaPipe's two models for hands from there. All of
/// it runs on the processor of this PC. Not for two threads at once.
/// </summary>
internal sealed class Eyes : IDisposable
{
    /// <summary>They are put here by hand, as the voice models are.</summary>
    internal static string Folder => Path.Combine(HumanVoice.Tools, "models", "sight");
    private static readonly string[] Files = { "face_detection_yunet_2023mar.onnx", "face_recognition_sface_2021dec.onnx", "palm_detection_mediapipe_2023feb.onnx", "handpose_estimation_mediapipe_2023feb.onnx" };
    public static bool Here => Files.All(f => File.Exists(Path.Combine(Folder, f)));

    private readonly InferenceSession find, tell, palm, pose;
    /// <summary>Where the hand was in the last picture, so that it need not be looked for again.</summary>
    private Turned? hand;
    /// <summary>With no hand there it is looked for only this often, in milliseconds.</summary>
    private const int SearchMs = 210;
    private long searched = -SearchMs;
    // Kept, for new ones of this size at each picture would have the garbage collector stop all threads again and again.
    private readonly float[] faceIn = new float[3 * FaceSide * FaceSide], palmIn = new float[3 * PalmSide * PalmSide], poseIn = new float[3 * PoseSide * PoseSide];

    public Eyes()
    {
        // Two threads each: the speech engine needs the others.
        InferenceSession Open(int n) { using var o = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR }; return new(Path.Combine(Folder, Files[n]), o); }
        (find, tell, palm, pose) = (Open(0), Open(1), Open(2), Open(3));
    }

    public void Dispose() { find.Dispose(); tell.Dispose(); palm.Dispose(); pose.Dispose(); }

    // ---- faces ---------------------------------------------------------------------------------------------------

    private const int FaceSide = 640, KeySide = 112;
    private const double FaceSure = 0.8;

    public List<FaceSeen> Faces(Frame f)
    {
        var scale = Math.Max(1, Math.Max(f.Wide, f.High) / (double)FaceSide);
        var input = faceIn;
        Array.Clear(input);
        var (wide, high) = ((int)(f.Wide / scale), (int)(f.High / scale));
        for (int y = 0; y < high; y++)
            for (int x = 0; x < wide; x++)
            {
                var at = ((int)(y * scale) * f.Wide + (int)(x * scale)) * 4;
                for (var c = 0; c < 3; c++) input[c * FaceSide * FaceSide + y * FaceSide + x] = f.Bgra[at + c];
            }
        using var got = Run(find, input, 1, 3, FaceSide, FaceSide);
        float[] Named(string name) => got.First(o => o.Name == name).AsEnumerable<float>().ToArray();
        var all = new List<FaceSeen>();
        foreach (var step in new[] { 8, 16, 32 })
        {
            var (cls, obj, box, marks) = (Named("cls_" + step), Named("obj_" + step), Named("bbox_" + step), Named("kps_" + step));
            var side = FaceSide / step;
            for (var i = 0; i < side * side; i++)
            {
                var sure = Math.Sqrt(Math.Clamp(cls[i], 0, 1) * Math.Clamp(obj[i], 0, 1));
                if (sure < FaceSure) continue;
                var (col, row) = (i % side, i / side);
                var (w, h) = (Math.Exp(box[i * 4 + 2]) * step, Math.Exp(box[i * 4 + 3]) * step);
                var (cx, cy) = ((col + box[i * 4]) * step, (row + box[i * 4 + 1]) * step);
                all.Add(new(new((cx - w / 2) * scale, (cy - h / 2) * scale, w * scale, h * scale),
                    Enumerable.Range(0, 5).Select(n => new PointD((col + marks[i * 10 + 2 * n]) * step * scale, (row + marks[i * 10 + 2 * n + 1]) * step * scale)).ToArray(), sure));
            }
        }
        return Best(all, a => a.Sure, a => a.Box);
    }

    /// <summary>Where SFace wants the eyes, the nose and the mouth in its picture.</summary>
    private static readonly PointD[] Places = { new(38.2946, 51.6963), new(73.5318, 51.5014), new(56.0252, 71.7366), new(41.5493, 92.3655), new(70.7299, 92.2041) };

    /// <summary>The numbers of a face, of length one: the product of two tells how alike they are.</summary>
    public float[] Print(Frame f, FaceSeen face)
    {
        // The turn, size and shift that bring the five places onto those of the face, with the least squares.
        PointD Middle(PointD[] p) => new(p.Average(q => q.X), p.Average(q => q.Y));
        var (from, to) = (Middle(Places), Middle(face.Marks));
        double a = 0, b = 0, all = 0;
        for (var i = 0; i < 5; i++)
        {
            var (px, py, qx, qy) = (Places[i].X - from.X, Places[i].Y - from.Y, face.Marks[i].X - to.X, face.Marks[i].Y - to.Y);
            a += px * qx + py * qy; b += px * qy - py * qx; all += px * px + py * py;
        }
        (a, b) = (a / all, b / all);
        var input = new float[3 * KeySide * KeySide];
        for (var y = 0; y < KeySide; y++)
            for (var x = 0; x < KeySide; x++)
            {
                var (px, py) = (x - from.X, y - from.Y);
                var (blue, green, red) = f.At(a * px - b * py + to.X, b * px + a * py + to.Y);
                var at = y * KeySide + x;
                (input[at], input[KeySide * KeySide + at], input[2 * KeySide * KeySide + at]) = (red, green, blue);
            }
        using var got = Run(tell, input, 1, 3, KeySide, KeySide);
        return Same.Unit(got[0].AsEnumerable<float>().ToArray());
    }

    // ---- a hand --------------------------------------------------------------------------------------------------

    private const int PalmSide = 192, PoseSide = 224;
    private const double PalmSure = 0.6, PoseSure = 0.7;

    /// <summary>A square in the picture that is turned as the hand in it is.</summary>
    private readonly record struct Turned(PointD Middle, double Side, double Angle)
    {
        public PointD Of(double x, double y)
        {
            var (dx, dy) = ((x / PoseSide - 0.5) * Side, (y / PoseSide - 0.5) * Side);
            return new(Middle.X + dx * Math.Cos(Angle) - dy * Math.Sin(Angle), Middle.Y + dx * Math.Sin(Angle) + dy * Math.Cos(Angle));
        }
    }

    /// <summary>The 21 points of a hand, in points of the picture. Null: there is none.</summary>
    /// <param name="now">Null: look at once.</param>
    public PointD[]? Hand(Frame f, long? now = null)
    {
        var at = hand;
        if (at is null && now is { } ms) { if (ms - searched < SearchMs) return null; searched = ms; }
        for (var tries = 0; tries < 2; tries++)
        {
            var known = at is not null;
            if ((at ??= Palm(f)) is not { } place) return null;
            if (Pose(f, place) is { } points) { hand = Around(points); return points; }
            (at, hand) = (null, null);
            if (!known) return null;
        }
        return null;
    }

    private Turned? Palm(Frame f)
    {
        var scale = Math.Max(f.Wide, f.High) / (double)PalmSide;
        var (left, top) = ((PalmSide - f.Wide / scale) / 2, (PalmSide - f.High / scale) / 2);
        var input = palmIn;
        for (var y = 0; y < PalmSide; y++)
            for (var x = 0; x < PalmSide; x++)
            {
                var (b, g, r) = f.At((x + 0.5 - left) * scale - 0.5, (y + 0.5 - top) * scale - 0.5);
                var at = (y * PalmSide + x) * 3;
                (input[at], input[at + 1], input[at + 2]) = (r / 255, g / 255, b / 255);
            }
        using var got = Run(palm, input, 1, PalmSide, PalmSide, 3);
        var all = got.Select(o => o.AsEnumerable<float>().ToArray()).ToList();
        var (boxes, sure) = (all.MaxBy(o => o.Length)!, all.MinBy(o => o.Length)!);
        var best = -1; var most = 0.0;
        for (var i = 0; i < sure.Length; i++) if (1 / (1 + Math.Exp(-Math.Clamp(sure[i], -60, 60))) is var s && s > PalmSure && s > most) (best, most) = (i, s);
        if (best < 0) return null;
        var (ax, ay) = Anchor(best);
        PointD Back(double x, double y) => new((x - left) * scale, (y - top) * scale);
        double Value(int n) => boxes[best * 18 + n];
        var middle = Back(Value(0) + ax, Value(1) + ay);
        var side = Math.Max(Value(2), Value(3)) * scale;
        PointD Mark(int n) => Back(Value(4 + 2 * n) + ax, Value(5 + 2 * n) + ay);
        var angle = Upright(Mark(0), Mark(2));
        // The box is that of the palm. The fingers are half of it further up, and all of the hand is 2.6 times as large.
        return new(new(middle.X + 0.5 * side * Math.Sin(angle), middle.Y - 0.5 * side * Math.Cos(angle)), side * 2.6, angle);
    }

    /// <summary>Two for each field of a grid of 24, then six for each of one of 12.</summary>
    private static (double X, double Y) Anchor(int i)
    {
        var (side, each) = i < 24 * 24 * 2 ? (24, 2) : (12, 6);
        var cell = (i < 24 * 24 * 2 ? i : i - 24 * 24 * 2) / each;
        return ((cell % side + 0.5) * PalmSide / side, (cell / side + 0.5) * PalmSide / side);
    }

    /// <summary>How far the hand is turned from fingers up, by its wrist and the root of its middle finger.</summary>
    private static double Upright(PointD wrist, PointD finger) => Math.Atan2(finger.X - wrist.X, wrist.Y - finger.Y);

    private PointD[]? Pose(Frame f, Turned at)
    {
        var input = poseIn;
        for (var y = 0; y < PoseSide; y++)
            for (var x = 0; x < PoseSide; x++)
            {
                var p = at.Of(x, y);
                var (b, g, r) = f.At(p.X, p.Y);
                var n = (y * PoseSide + x) * 3;
                (input[n], input[n + 1], input[n + 2]) = (r / 255, g / 255, b / 255);
            }
        using var got = Run(pose, input, 1, PoseSide, PoseSide, 3);
        // In this order: the points, how sure it is that there is a hand, which hand, and the points in metres.
        if (got[1].AsEnumerable<float>().First() < PoseSure) return null;
        var points = got[0].AsEnumerable<float>().ToArray();
        return Enumerable.Range(0, 21).Select(i => at.Of(points[3 * i], points[3 * i + 1])).ToArray();
    }

    private static Turned Around(PointD[] p)
    {
        var angle = Upright(p[0], p[9]);
        var (sin, cos) = (Math.Sin(-angle), Math.Cos(-angle));
        var flat = p.Select(q => new PointD(q.X * cos - q.Y * sin, q.X * sin + q.Y * cos)).ToList();
        var (l, r, t, b) = (flat.Min(q => q.X), flat.Max(q => q.X), flat.Min(q => q.Y), flat.Max(q => q.Y));
        var side = Math.Max(r - l, b - t);
        var (x, y) = ((l + r) / 2, (t + b) / 2 - 0.05 * side);
        return new(new(x * cos + y * sin, y * cos - x * sin), side * 1.7, angle);
    }

    // ---- both ----------------------------------------------------------------------------------------------------

    private static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> Run(InferenceSession model, float[] input, params int[] shape) =>
        model.Run(new[] { NamedOnnxValue.CreateFromTensor(model.InputMetadata.Keys.First(), new DenseTensor<float>(input, shape)) });

    /// <summary>Of those that lie on one another only the surest.</summary>
    private static List<T> Best<T>(List<T> all, Func<T, double> sure, Func<T, RectD> box)
    {
        var kept = new List<T>();
        foreach (var one in all.OrderByDescending(sure))
        {
            var a = box(one);
            if (kept.Select(box).All(b =>
            {
                var both = Math.Max(0, Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX)) * Math.Max(0, Math.Min(a.MaxY, b.MaxY) - Math.Max(a.MinY, b.MinY));
                return both / (a.Width * a.Height + b.Width * b.Height - both) < 0.3;
            })) kept.Add(one);
        }
        return kept;
    }
}
