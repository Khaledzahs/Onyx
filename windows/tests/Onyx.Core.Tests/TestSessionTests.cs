using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace Onyx.Core.Tests;

/// <summary>The recorder of a test session, with tones instead of a microphone.</summary>
public sealed class TestSessionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "onyx-session-" + Guid.NewGuid().ToString("N"));
    public TestSessionTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);

    private const int Rate = 16000;
    private int made;
    private TestSession Session(bool between = true, Func<long>? free = null, Func<string, Stream>? create = null) =>
        new(Path.Combine(root, "s" + ++made), new("s" + made, DateTimeOffset.Now, "0.0.0+test", between), free ?? (() => 1L << 40), create);
    private static long At(long zero, double ms) => zero + (long)(ms * Stopwatch.Frequency / 1000);
    private static short[] Tone(double ms, short level, int rate = Rate) => Enumerable.Range(0, (int)(ms * rate / 1000)).Select(i => i % 2 == 0 ? level : (short)-level).ToArray();
    /// <summary>Twenty milliseconds at a time, as a sound card hands them over.</summary>
    private static void Play(TestSession s, Track track, long zero, double from, double ms, short level, int rate = Rate)
    {
        for (double t = 0; t < ms; t += 20) s.Hear(track, Tone(Math.Min(20, ms - t), level, rate), rate, At(zero, from + t));
    }
    private static async Task<TestRecording> End(TestSession s) { await s.Stop("test"); return TestRecording.Read(s.Folder)!; }
    private Dictionary<string, byte[]> Zip(TestRecording r, double from = 0, double? to = null)
    {
        var path = Path.Combine(root, "out.zip");
        r.Export(path, from, to, () => 1L << 40);
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(e => e.FullName, e => { using var s = e.Open(); var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); });
    }
    private static short[] Samples(byte[] wav) { var s = new short[(wav.Length - 44) / 2]; Buffer.BlockCopy(wav, 44, s, 0, s.Length * 2); return s; }
    private static int First(short[] s) => Array.FindIndex(s, v => v != 0);
    private static string Text(byte[] b) => System.Text.Encoding.UTF8.GetString(b);

    [Fact]
    public async Task TheTracksBeginTogetherAndStayAligned()
    {
        var s = Session();
        var zero = Stopwatch.GetTimestamp();
        // Onyx has another rate than the microphone, and both hear the same moment: at 700 ms.
        Play(s, Track.Mic, zero, 0, 700, 0); Play(s, Track.Mic, zero, 700, 500, 1000);
        Play(s, Track.Onyx, zero, 700, 500, 2000, 24000);
        Play(s, Track.Mega, zero, 1100, 100, 3000, 24000);
        await Task.Delay(1300);
        var files = Zip(await End(s));
        Assert.Equal(new[] { "events.jsonl", "manifest.json", "mega.wav", "mic.wav", "onyx.wav", "summary.txt", "transcript.txt" }, files.Keys.Order(StringComparer.Ordinal));
        double Ms(string file, int rate) => First(Samples(files[file])) * 1000.0 / rate;
        var mic = First(Samples(files["mic.wav"]).Select(v => Math.Abs(v) == 1000 ? v : (short)0).ToArray()) * 1000.0 / Rate;
        Assert.InRange(mic, 690, 740);
        Assert.InRange(Ms("onyx.wav", 24000) - mic, -5, 5);
        Assert.InRange(Ms("mega.wav", 24000) - mic, 395, 405);
        // All of them have the same length.
        Assert.Equal(Samples(files["mic.wav"]).Length / (double)Rate, Samples(files["onyx.wav"]).Length / 24000.0, 3);
        Assert.Equal(Samples(files["mic.wav"]).Length / (double)Rate, Samples(files["mega.wav"]).Length / 24000.0, 3);
    }

    [Fact]
    public async Task ARejectedPhraseCanBeHeardThoughNobodyKnowsItsWords()
    {
        var s = Session();
        var zero = Stopwatch.GetTimestamp();
        Play(s, Track.Mic, zero, 0, 400, 5000);
        await Task.Delay(420);
        s.Event("dropped", new { id = "U1", reason = "no words", words = (string?)null, from = (long?)zero, to = (long?)At(zero, 400) });
        s.Event("accepted", new { id = "U2", words = "open Discord", by = "open mic", who = "owner" });
        s.Event("dropped", new { id = "U3", reason = "another voice", words = "hello there", who = "other" });
        s.Event("accepted", new { id = "K4", words = "stop", by = "talk key", who = (string?)null });
        var files = Zip(await End(s));
        Assert.Contains(Samples(files["mic.wav"]), v => v > 4900);
        var text = Text(files["transcript.txt"]);
        Assert.Contains("NOT RECOGNIZED [U1]: (no words were recognized) -> left alone: no words", text);
        Assert.Contains("YOU [U2]: “open Discord” -> taken as a command", text);
        Assert.Contains("ANOTHER VOICE [U3]: “hello there” -> left alone: another voice", text);
        Assert.Contains("VOICE NOT CHECKED [K4]: “stop”", text);
        // The moments of the sound are on the clock of the session, not raw ticks.
        var dropped = Text(files["events.jsonl"]).Split('\n').Where(l => l.Contains("U1")).Select(l => JsonDocument.Parse(l).RootElement).Single();
        Assert.InRange(dropped.GetProperty("to").GetDouble() - dropped.GetProperty("from").GetDouble(), 395, 405);
        Assert.InRange(dropped.GetProperty("from").GetDouble(), 0, 60);
    }

    [Fact]
    public async Task NothingIsRecordedWhileItIsPausedAndTheGapSaysWhy()
    {
        var s = Session();
        var zero = Stopwatch.GetTimestamp();
        Play(s, Track.Mic, zero, 0, 200, 1000);
        await Task.Delay(220);
        s.Pause("you muted the microphone");
        var inside = Stopwatch.GetTimestamp();
        s.Event("accepted", new { id = "U1", words = "secret one" });
        s.Event("typed", new { words = "secret two" });
        s.Event("mode", new { mode = "Open Mic" });
        // Whatever still arrives.
        Play(s, Track.Mic, zero, 220, 200, 9000);
        Play(s, Track.Onyx, zero, 220, 200, 9000);
        await Task.Delay(200);
        s.Resume();
        // Told after the pause, and about something from inside of it.
        s.Event("accepted", new { id = "U1", words = "secret three" }, inside);
        s.Event("dropped", new { id = "U1", words = "secret four", reason = "no name", from = inside, to = inside });
        s.Event("dropped", new { id = "U2", words = "after it", reason = "no name", from = Stopwatch.GetTimestamp() });
        var again = s.Ms;
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 200, 2000);
        await Task.Delay(220);
        var r = await End(s);
        var gap = Assert.Single(r.Gaps());
        Assert.Equal(("all", "you muted the microphone"), (gap.Track, gap.Reason));
        Assert.InRange(gap.To - gap.From, 190, 400);
        var files = Zip(r);
        var mic = Samples(files["mic.wav"]);
        Assert.DoesNotContain(mic, v => v > 8000);
        Assert.All(mic[(int)(gap.From * 16 + 320)..(int)(gap.To * 16 - 320)], v => Assert.Equal(0, v));
        Assert.Contains(mic[(int)(again * 16)..], v => v == 2000);
        Assert.Contains("you muted the microphone", Text(files["summary.txt"]));
        Assert.DoesNotContain("secret", Text(files["events.jsonl"]));
        Assert.Contains("after it", Text(files["transcript.txt"]));
        Assert.Contains("Mode: Open Mic", Text(files["transcript.txt"]));
        Assert.Contains("not recorded (all tracks): you muted the microphone", Text(files["transcript.txt"]));
    }

    [Fact]
    public async Task OnlyTheMicrophoneHasAGapBetweenHoldsWhenTheOwnerWantsItSo()
    {
        var s = Session(between: false);
        s.MicGap("between two holds, left out as you chose");
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 200, 9000);
        Play(s, Track.Onyx, Stopwatch.GetTimestamp(), 0, 200, 4000, 24000);
        await Task.Delay(250);
        s.MicGap(null);
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 100, 1000);
        await Task.Delay(150);
        var files = Zip(await End(s));
        Assert.DoesNotContain(Samples(files["mic.wav"]), v => v == 9000);
        Assert.Contains(Samples(files["mic.wav"]), v => v == 1000);
        Assert.Contains(Samples(files["onyx.wav"]), v => v == 4000);
        Assert.False(JsonDocument.Parse(files["manifest.json"]).RootElement.GetProperty("recorded_between_holds").GetBoolean());
        Assert.Contains("You chose not to record between holds", Text(files["summary.txt"]));
    }

    [Fact]
    public async Task ASessionThatBrokeOffIsStillThere()
    {
        var s = Session();
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 1000, 1000);
        s.Event("accepted", new { id = "U1", words = "open Discord", who = "owner" });
        // It is on the disk after a second. Then the power goes, in the middle of a line, and nobody closes a file.
        await Task.Delay(1700);
        var copy = Path.Combine(root, "broken");
        Directory.CreateDirectory(copy);
        foreach (var f in Directory.GetFiles(s.Folder)) { using var from = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var to = File.Create(Path.Combine(copy, Path.GetFileName(f))); from.CopyTo(to); }
        await s.Stop("test");
        File.AppendAllText(Path.Combine(copy, "events.jsonl"), "{\"t\":17");
        // The header was a second old.
        var wav = Directory.GetFiles(copy, "mic-*.wav").Single();
        var bytes = File.ReadAllBytes(wav); BitConverter.GetBytes(0).CopyTo(bytes, 40); File.WriteAllBytes(wav, bytes);
        var r = TestRecording.Read(copy)!;
        Assert.True(r.Interrupted);
        var files = Zip(r);
        Assert.InRange(Samples(files["mic.wav"]).Count(v => v != 0), 15900, 16000);
        Assert.Contains("open Discord", Text(files["transcript.txt"]));
        Assert.True(JsonDocument.Parse(files["manifest.json"]).RootElement.GetProperty("interrupted").GetBoolean());
        Assert.Contains("broke off", Text(files["summary.txt"]));
    }

    [Fact]
    public async Task ADiskThatFillsUpEndsItSafelyAndSaysSo()
    {
        Assert.Throws<IOException>(() => Session(free: () => 100L << 20));
        var free = 1L << 40;
        var s = Session(free: () => Interlocked.Read(ref free));
        var told = new TaskCompletionSource(); s.Failed += told.SetResult;
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 500, 1000);
        Interlocked.Exchange(ref free, 50L << 20);
        await told.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(s.Over);
        Assert.Contains("almost full", s.Trouble);
        var r = TestRecording.Read(s.Folder)!;
        Assert.False(r.Interrupted);
        Assert.Contains("low disk", Text(Zip(r)["transcript.txt"]));
        // The ZIP needs room as well, and a half one is not left behind.
        var path = Path.Combine(root, "small.zip");
        Assert.Contains("shorter part", Assert.Throws<IOException>(() => r.Export(path, free: () => 1 << 20)).Message);
        Assert.Empty(Directory.GetFiles(root, "small*"));
    }

    /// <summary>Takes so many bytes and then fails, as a drive that is pulled out.</summary>
    private sealed class Failing(int most) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> b) { if (Length + b.Length > most) throw new IOException("the folder of somebody is gone"); base.Write(b); }
    }

    [Fact]
    public async Task AFailureToWriteIsSaidAndNobodyWaitsForIt()
    {
        var s = Session(create: path => path.EndsWith(".wav") ? new Failing(2000) : File.Create(path));
        var told = new TaskCompletionSource(); s.Failed += told.SetResult;
        var clock = Stopwatch.StartNew();
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 2000, 1000);
        Assert.True(clock.ElapsedMilliseconds < 200, $"the sound waited {clock.ElapsedMilliseconds} ms");
        await told.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("IOException", s.Trouble);
        Assert.DoesNotContain("somebody", s.Trouble);
    }

    [Fact]
    public async Task ASlowDiskLosesSoundInTheRecordingAndNeverHoldsAnybodyUp()
    {
        using var hold = new ManualResetEventSlim();
        var s = Session(create: path => { if (path.EndsWith(".wav")) hold.Wait(); return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read); });
        var clock = Stopwatch.StartNew();
        Play(s, Track.Mic, Stopwatch.GetTimestamp(), 0, 40_000, 1000);
        Assert.True(clock.ElapsedMilliseconds < 1000, $"the sound waited {clock.ElapsedMilliseconds} ms");
        hold.Set();
        await Task.Delay(1300);
        var r = await End(s);
        Assert.Contains(r.Events, e => (string?)e["what"] == "recorder overflow" && (int)e["pieces"]! > 400);
    }

    [Fact]
    public async Task OnlyTheChosenPartIsInTheZip()
    {
        var s = Session();
        var zero = Stopwatch.GetTimestamp();
        Play(s, Track.Mic, zero, 0, 1000, 1000); Play(s, Track.Mic, zero, 1000, 1000, 2000); Play(s, Track.Mic, zero, 2000, 1000, 3000);
        s.Event("typed", new { words = "the first one" }, At(zero, 500));
        s.Event("typed", new { words = "the second one" }, At(zero, 1500));
        await Task.Delay(2500);
        var files = Zip(await End(s), 1100, 1900);
        Assert.All(Samples(files["mic.wav"]), v => Assert.Equal(2000, Math.Abs(v)));
        Assert.Equal(800 * 16, Samples(files["mic.wav"]).Length);
        var text = Text(files["transcript.txt"]) + Text(files["events.jsonl"]);
        Assert.Contains("the second one", text);
        Assert.DoesNotContain("the first one", text);
        Assert.StartsWith("00:00:00.4", Text(files["transcript.txt"]));
    }

    [Fact]
    public async Task ALongOneIsManyFilesWithoutAHole()
    {
        var s = Session();
        var zero = Stopwatch.GetTimestamp();
        for (var i = 0; i < 1300; i++) { s.Hear(Track.Mic, Tone(100, 1000), Rate, At(zero, i * 100)); if (i % 200 == 0) await Task.Delay(20); }
        await s.Stop("test");
        Assert.Equal(3, Directory.GetFiles(s.Folder, "mic-*.wav").Length);
        var all = TestRecording.Read(s.Folder)!.Sound(Track.Mic, Rate, 1000, 129_000);
        Assert.Equal(128 * Rate, all.Length);
        Assert.DoesNotContain((short)0, all);
    }

    [Theory]
    [InlineData("my password is Blue-Horse7 and then", "my password [hidden] and then")]
    [InlineData("the PIN code: 4821", "the PIN code [hidden]")]
    [InlineData("كلمة المرور هي سر123", "كلمة المرور [hidden]")]
    [InlineData("use ab-abcdef0123456789abcdef0123 now", "use [hidden] now")]
    [InlineData("open Discord and write to Maiz", "open Discord and write to Maiz")]
    public void SecretsAreTakenOut(string text, string kept) => Assert.Equal(kept, Hidden.Of(text));
}
