using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text.Json;
using Onyx.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace Onyx.App;

/// <summary>What the camera shows at one moment. No picture is kept or sent.</summary>
/// <param name="Faces">Each face, and whether it is the owner's.</param>
/// <param name="Hand">The points of a hand, or null.</param>
/// <param name="Large">The same picture finer, for the screen. Null: there is no finer one. Its bytes are used again after a moment.</param>
internal sealed record Seeing(Frame Frame, IReadOnlyList<(RectD Box, bool Owner)> Faces, PointD[]? Hand, HandSign Sign, Frame? Large = null);

/// <summary>
/// The camera while the owner has it on: it knows their face and reads the signs of their hand. Other apps can use the camera at the same time. What
/// was learned of the face are numbers, encrypted for the owner's Windows account.
/// </summary>
internal sealed class Sight : IDisposable
{
    /// <summary>In milliseconds: between two pictures that are looked at, between two looks for faces, how long the owner counts as there after they were seen, and how long they were away before they are welcomed.</summary>
    private const int EveryMs = 70, FacesMs = 450, ThereMs = 2000, LessonMs = 30_000;
    internal const int AwayMs = 600_000;
    private static string Kept => Path.Combine(Settings.LocalFolder, "face", "owner.bin");

    private readonly Settings settings;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Held held = new();
    private MediaCapture? camera;
    private MediaFrameReader? reader;
    private Eyes? eyes;
    private int busy, run;
    /// <summary>What a sign of a run that is over would do comes after its end otherwise: a pinch, and nothing that lets go.</summary>
    private readonly Lock telling = new();
    private long lessonAt, lookedAt, facesAt, ownerAt = -AwayMs;
    private List<FaceSeen> faces = new();
    private IReadOnlyList<(RectD, bool)> seen = Array.Empty<(RectD, bool)>();
    private List<float[]>? lesson;

    /// <summary>From here on all is told on another thread than that of the windows.</summary>
    public event Action<Seeing>? Saw;
    /// <summary>A sign that counts, and where the tip of the index finger is, 0 to 1 as the owner sees it in a mirror. Null: none (any more).</summary>
    public event Action<HandSign, PointD>? Signed;
    /// <summary>The owner is back after a while.</summary>
    public event Action? Back;
    public event Action? Changed;

    /// <summary>What it learned. Null: nothing yet.</summary>
    public FaceKey? Key { get; private set; }
    public bool On => reader is not null;
    public string? Trouble { get; private set; }
    /// <summary>How much of the lesson is done, 0 to 1. Null: there is none.</summary>
    public double? Learning => lesson is { } l ? (double)l.Count / FaceKey.Looks : null;

    public Sight(Settings settings) { this.settings = settings; Key = Open(); }

    // ---- the camera ----------------------------------------------------------------------------------------------

    /// <summary>Switches the camera on or off. The last call counts.</summary>
    public async Task Turn(bool on)
    {
        await gate.WaitAsync();
        try
        {
            if (on == On) return;
            if (on) await Start(); else await Stop();
        }
        catch (Exception e)
        {
            Native.Log("camera", e);
            Trouble = e is UnauthorizedAccessException ? "Windows does not let apps use the camera. Settings, Privacy, Camera." : "The camera does not start. Is another app holding it?";
            await Stop();
        }
        finally { gate.Release(); }
        Changed?.Invoke();
    }

    private async Task Start()
    {
        Trouble = null;
        Hardware.Open("camera");
        if (!Eyes.Here) { Trouble = "The models for faces and hands are missing."; return; }
        var all = await MediaFrameSourceGroup.FindAllAsync();
        var group = all.FirstOrDefault(g => g.SourceInfos.Any(Colour));
        if (group is null) { Trouble = "I find no camera."; return; }
        eyes ??= await Task.Run(() => new Eyes());
        camera = new MediaCapture();
        camera.Failed += (from, e) => { AppLog.Info("camera", $"stopped by Windows (0x{e.Code:X8})"); Trouble = "The camera stopped."; _ = Turn(false); };
        // Shared: a call that has the camera keeps it, and one that begins gets it.
        await camera.InitializeAsync(new() { SourceGroup = group, SharingMode = MediaCaptureSharingMode.SharedReadOnly, MemoryPreference = MediaCaptureMemoryPreference.Cpu, StreamingCaptureMode = StreamingCaptureMode.Video });
        var source = camera.FrameSources[group.SourceInfos.First(Colour).Id];
        var (wide, high) = source.CurrentFormat?.VideoFormat is { Width: > 0 } format ? (format.Width, format.Height) : (16u, 9u);
        // Windows makes it small: the shared format can be as large as 4K. The screen gets twice as many points each way as the models, if the camera has them.
        var fine = wide >= 2 * Most ? 2u : 1u;
        reader = await camera.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Bgra8, new BitmapSize { Width = Most * fine, Height = Math.Min(Most, Most * high / wide / 2 * 2) * fine });
        reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        reader.FrameArrived += Arrived;
        var status = await reader.StartAsync();
        if (status != MediaFrameReaderStartStatus.Success) throw new IOException("the frames do not start: " + status);
        // Not there before they were seen, and not away for so long that they are welcomed.
        (ownerAt, facesAt) = (Environment.TickCount64 - ThereMs, 0);
        AppLog.Info("camera", $"on, {wide} x {high}");
    }

    private static bool Colour(MediaFrameSourceInfo s) => s.SourceKind == MediaFrameSourceKind.Color && s.MediaStreamType is MediaStreamType.VideoPreview or MediaStreamType.VideoRecord;

    private async Task Stop()
    {
        var was = reader;
        reader = null; lesson = null;
        lock (telling) { run++; Signed?.Invoke(HandSign.None, default); }
        if (was is not null)
        {
            was.FrameArrived -= Arrived;
            try { await was.StopAsync(); } catch (Exception e) { Native.Log("camera stop", e); }
            was.Dispose();
            AppLog.Info("camera", "off");
        }
        camera?.Dispose(); camera = null;
        faces = new(); seen = Array.Empty<(RectD, bool)>();
    }

    private void Arrived(MediaFrameReader from, MediaFrameArrivedEventArgs e)
    {
        var now = Environment.TickCount64;
        if (now - lookedAt < EveryMs || Interlocked.Exchange(ref busy, 1) == 1) return;
        lookedAt = now;
        var mine = run;
        try
        {
            using var frame = from.TryAcquireLatestFrame();
            using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (bitmap is null) return;
            // Three in turn, for the window still reads the last one. New ones of this size would have the garbage collector stop all threads again and again.
            ref var bytes = ref large[turn = (turn + 1) % large.Length];
            var size = bitmap.PixelWidth * bitmap.PixelHeight * 4;
            if (bytes?.Length != size) bytes = new byte[size];
            bitmap.CopyToBuffer(bytes.AsBuffer());
            var all = new Frame(bytes, bitmap.PixelWidth, bitmap.PixelHeight);
            var glance = Look(Small(all, ref small), now, mine);
            if (mine == run) Saw?.Invoke(glance with { Large = all });
        }
        catch (Exception x) { Native.Log("camera picture", x); }
        finally { busy = 0; }
    }

    /// <summary>The longest side of a picture for the models.</summary>
    internal const uint Most = 640;
    private readonly byte[]?[] large = new byte[3][];
    private byte[]? small;
    private int turn;

    /// <summary>The picture for the models: each point is the middle of those it stands for. One that is small enough stays as it is.</summary>
    /// <param name="into">Is used again.</param>
    internal static Frame Small(Frame f, ref byte[]? into)
    {
        var n = (Math.Max(f.Wide, f.High) + (int)Most - 1) / (int)Most;
        if (n <= 1) return f;
        var (wide, high, from, area) = (f.Wide / n, f.High / n, f.Bgra, n * n);
        if (into?.Length != wide * high * 4) into = new byte[wide * high * 4];
        for (int y = 0, to = 0; y < high; y++)
            for (var x = 0; x < wide; x++, to += 4)
            {
                int b = 0, g = 0, r = 0;
                for (var row = 0; row < n; row++)
                    for (int i = 0, at = ((y * n + row) * f.Wide + x * n) * 4; i < n; i++, at += 4) { b += from[at]; g += from[at + 1]; r += from[at + 2]; }
                (into[to], into[to + 1], into[to + 2]) = ((byte)(b / area), (byte)(g / area), (byte)(r / area));
            }
        return new(into, wide, high);
    }

    // ---- what is seen --------------------------------------------------------------------------------------------

    /// <summary>One picture, from the camera or a check.</summary>
    internal Seeing Look(Frame f, long now, int? of = null)
    {
        if (lesson is not null && now - lessonAt > LessonMs) { lesson = null; Trouble = "I did not see one face alone for long enough. Try again."; Changed?.Invoke(); }
        var see = eyes ??= new Eyes();
        if (now - facesAt >= (lesson is null ? FacesMs : 150))
        {
            facesAt = now;
            faces = see.Faces(f);
            var key = Key;
            seen = faces.Select(face => (face.Box, key is not null && key.Is(see.Print(f, face)))).ToList();
            if (lesson is not null) Learn(see, f);
            if (seen.Any(s => s.Item2))
            {
                var away = now - ownerAt;
                ownerAt = now;
                if (away >= AwayMs) Back?.Invoke();
            }
        }
        // Without a face that is known nobody's hand counts.
        var mine = settings.Signs && Key is not null && lesson is null && now - ownerAt < ThereMs;
        var hand = mine ? see.Hand(f, now) : null;
        var sign = hand is null ? HandSign.None : Signs.Of(hand);
        var tip = hand is null ? default : new PointD(1 - hand[8].X / f.Wide, hand[8].Y / f.High);
        lock (telling) if (of is null || of == run) Signed?.Invoke(held.Next(sign, now), tip);
        return new(f, seen, hand, sign);
    }

    // ---- the owner's face ----------------------------------------------------------------------------------------

    /// <summary>Begins to learn the face that is alone in the picture, or ends that.</summary>
    public void Teach() { Trouble = null; lessonAt = Environment.TickCount64; lesson = lesson is null && On ? new() : null; Changed?.Invoke(); }
    /// <summary>They left while it was learning, and the next face would be somebody else's.</summary>
    public void Untaught() { if (lesson is not null) Teach(); }

    private void Learn(Eyes see, Frame f)
    {
        if (lesson is not { } l) return;
        // Somebody beside them: nobody can tell who is meant.
        if (faces.Count != 1 || faces[0].Box.Width < 70) return;
        l.Add(see.Print(f, faces[0]));
        if (l.Count >= FaceKey.Looks)
        {
            if (Interlocked.CompareExchange(ref lesson, null, l) != l) return;
            if (FaceKey.Learn(l, DateTime.Now) is { } key) Keep(key); else Trouble = "That was not one face all the time. Try again.";
        }
        Changed?.Invoke();
    }

    private void Keep(FaceKey key)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Kept)!);
            File.WriteAllBytes(Kept + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(key), null, DataProtectionScope.CurrentUser));
            File.Move(Kept + ".tmp", Kept, true);
            Key = key;
            AppLog.Info("face", "learned");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("face", e); Trouble = "I could not keep it on the disk. Try again."; }
    }

    /// <summary>Deletes what was learned.</summary>
    public void Forget()
    {
        try { File.Delete(Kept); Key = null; seen = Array.Empty<(RectD, bool)>(); AppLog.Info("face", "forgotten"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("face", e); Trouble = "I could not delete it. Try again."; }
        Changed?.Invoke();
    }

    private static FaceKey? Open()
    {
        try { return File.Exists(Kept) && JsonSerializer.Deserialize<FaceKey>(ProtectedData.Unprotect(File.ReadAllBytes(Kept), null, DataProtectionScope.CurrentUser)) is { Middle.Length: > 0 } key ? key : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { Native.Log("face", e); return null; }
    }

    public void Dispose()
    {
        // Off this thread: the end of it would wait for the thread that waits here.
        Task.Run(() => Turn(false)).Wait(2000);
        // A picture may still be looked at.
        if (SpinWait.SpinUntil(() => busy == 0, 500)) eyes?.Dispose();
    }
}
