using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>What is recorded beside each other: the microphone as it came in, and what Onyx and Mega said out loud.</summary>
public enum Track { Mic, Onyx, Mega }

/// <param name="Between">Also what is said between two holds of Push to Talk. The owner decides that each time.</param>
/// <param name="Build">Which build of Onyx it was.</param>
public sealed record SessionInfo(string Id, DateTimeOffset Started, string Build, bool Between);

/// <summary>
/// One test session while it runs. Whoever has sound or an event hands it over and goes on at once: a thread of its own writes it down. The sound goes
/// into short files that are whole after every second, so a crash costs a second at most. Each file has the time of its first sample in its name, on one
/// clock for all tracks. Nothing here leaves the folder.
/// </summary>
public sealed class TestSession : IDisposable
{
    /// <summary>About ten seconds of all three tracks. When the disk is slower than that, sound is left out and said so, and Onyx never waits.</summary>
    internal const int MostWaiting = 1500;
    /// <summary>A new file: a crash costs less, and the clocks of the sound card and of the PC never drift apart by more than a few milliseconds.</summary>
    internal const double SegmentMs = 60_000;
    /// <summary>Buffers come a little early or late. More than this is a hole.</summary>
    internal const double JitterMs = 100;
    public const long LeastFree = 500L << 20, StopsAt = 200L << 20;

    private readonly BlockingCollection<Item> waiting = new(MostWaiting);
    private readonly long zero;
    private readonly Func<long> free;
    private readonly Func<string, Stream> create;
    private readonly Segment?[] open = new Segment?[3];
    private readonly Thread writer;
    private readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Stream events = null!;
    private int lost;
    private volatile string? paused;
    /// <summary>When the last pause ended, in ticks. What belongs to a moment before that is told late, and is not recorded either.</summary>
    private long resumed;
    /// <summary>All that is written down during a pause: none of it holds words.</summary>
    private static readonly HashSet<string> Plain = ["gap began", "gap ended", "session ended", "mode", "muted", "unmuted", "microphone", "microphone opened", "microphone closed", "microphone failed", "frames"];
    private string? micGap;
    private volatile bool over;

    private readonly record struct Item(string? What, object? Facts, Track Track, short[]? Sound, int Rate, double At, bool Last = false, double Since = 0);

    public string Folder { get; }
    public SessionInfo Info { get; }
    /// <summary>What went wrong with the disk. Null: nothing did.</summary>
    public string? Trouble { get; private set; }
    /// <summary>Why nothing is recorded though the session is open. Null: it records.</summary>
    public string? Paused => paused;
    public bool Over => over;
    public double Ms => Relative(Stopwatch.GetTimestamp());
    /// <summary>It ended by itself, because of the disk. Raised on the writing thread.</summary>
    public event Action? Failed;
    /// <summary>Everything is on the disk.</summary>
    public Task Done => done.Task;

    /// <param name="free">How many bytes the disk has left. For the checks.</param>
    /// <param name="create">Opens a new file. For the checks.</param>
    public TestSession(string folder, SessionInfo info, Func<long>? free = null, Func<string, Stream>? create = null)
    {
        (Folder, Info, zero) = (folder, info, Stopwatch.GetTimestamp());
        this.free = free ?? (() => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace);
        this.create = create ?? (path => new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1 << 16));
        if (this.free() < LeastFree) throw new IOException($"The disk has less than {LeastFree >> 20} MB left, so nothing is recorded.");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "session.json"), JsonSerializer.Serialize(new { id = info.Id, started = info.Started, build = info.Build, between_holds = info.Between }, TestFiles.Pretty));
        events = this.create(Path.Combine(folder, "events.jsonl"));
        writer = new Thread(Write) { IsBackground = true, Name = "Onyx test recorder", Priority = ThreadPriority.BelowNormal };
        writer.Start();
        Event("session began", new { build = info.Build, between_holds = info.Between });
    }

    private double Relative(long ticks) => Math.Max(0, (ticks - zero) * 1000.0 / Stopwatch.Frequency);

    /// <summary>Sound, with the moment of its first sample. It costs a copy and never waits.</summary>
    public void Hear(Track track, short[] sound, int rate, long ticks)
    {
        if (over || paused is not null || ticks < Interlocked.Read(ref resumed) || sound.Length == 0 || (track == Track.Mic && micGap is not null)) return;
        if (!waiting.TryAdd(new(null, null, track, sound, rate, Relative(ticks)))) Interlocked.Increment(ref lost);
    }

    /// <param name="ticks">When it was. 0: now. Members called from, to and read are such moments too.</param>
    public void Event(string what, object? facts = null, long ticks = 0)
    {
        if (over) return;
        if (ticks == 0) ticks = Stopwatch.GetTimestamp();
        var since = Interlocked.Read(ref resumed);
        if (!Plain.Contains(what) && (paused is not null || ticks < since)) return;
        if (!waiting.TryAdd(new(what, facts, default, null, 0, Relative(ticks), Since: Relative(since)))) Interlocked.Increment(ref lost);
    }

    /// <summary>Nothing is recorded from this moment on, on no track, until <see cref="Resume"/>.</summary>
    public void Pause(string reason)
    {
        if (over || paused is not null) return;
        paused = reason;
        Event("gap began", new { track = "all", reason });
    }

    public void Resume()
    {
        if (over || paused is null) return;
        Interlocked.Exchange(ref resumed, Stopwatch.GetTimestamp());
        paused = null;
        Event("gap ended", new { track = "all" });
    }

    /// <summary>The microphone has nothing to record now, and why. Null: it has again.</summary>
    public void MicGap(string? reason)
    {
        if (over || reason == micGap) return;
        if (micGap is not null) Event("gap ended", new { track = "mic" });
        micGap = reason;
        if (reason is not null) Event("gap began", new { track = "mic", reason });
    }

    /// <summary>Ends it. What was handed over before is still written.</summary>
    public Task Stop(string reason)
    {
        if (over) return Done;
        Event("session ended", new { reason });
        over = true;
        // The line may be full for a moment, and this one must get through.
        _ = Task.Run(() => { try { waiting.Add(new(null, null, default, null, 0, Ms, Last: true)); } catch (InvalidOperationException) { } });
        return Done;
    }

    public void Dispose() { _ = Stop("closed"); Done.Wait(3000); }

    // ---- the thread that writes ----------------------------------------------------------------------------------

    private sealed class Segment(Stream to, int rate, double start)
    {
        public int Rate => rate;
        public double End => start + Samples * 1000.0 / rate;
        public double Long => Samples * 1000.0 / rate;
        public long Samples;
        public void Add(short[] sound) { to.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(sound.AsSpan())); Samples += sound.Length; }
        public void Save(bool sure)
        {
            to.Position = 0; to.Write(TestFiles.Header(rate, Samples)); to.Position = to.Length;
            if (sure && to is FileStream f) f.Flush(true); else to.Flush();
        }
        public void Close() { try { Save(true); } finally { to.Dispose(); } }
    }

    private void Write()
    {
        long saved = Environment.TickCount64, sure = saved;
        double sum = 0, peak = 0; long heard = 0;
        var ended = "stopped";
        try
        {
            while (true)
            {
                if (waiting.TryTake(out var item, 250))
                {
                    if (item.Last) break;
                    if (item.What is { } what) Line(what, item.Facts, item.At, item.Since);
                    else if (item.Sound is { } sound)
                    {
                        Sound(item.Track, sound, item.Rate, item.At);
                        if (item.Track == Track.Mic) { foreach (var s in sound) { var v = s / 32768.0; sum += v * v; peak = Math.Max(peak, Math.Abs(v)); } heard += sound.Length; }
                    }
                }
                var now = Environment.TickCount64;
                if (now - saved < 1000) continue;
                saved = now;
                if (Interlocked.Exchange(ref lost, 0) is > 0 and var n) Line("recorder overflow", new { pieces = n, reason = "the disk was too slow" }, Ms);
                if (heard > 0) Line("level", new { rms_db = Db(Math.Sqrt(sum / heard)), peak_db = Db(peak) }, Ms);
                (sum, peak, heard) = (0, 0, 0);
                foreach (var one in open) one?.Save(now - sure > 5000);
                events.Flush();
                if (now - sure > 5000) sure = now;
                if (free() < StopsAt) { Trouble = $"The disk is almost full (less than {StopsAt >> 20} MB left), so the recording stopped. What was recorded until then is saved."; ended = "low disk"; break; }
            }
        }
        catch (Exception e)
        {
            // Never the path or the words, only what Windows said of it.
            Trouble = $"The recording could not be written ({e.GetType().Name}), so it stopped. What was saved until then is kept.";
            ended = "write failure";
        }
        over = true;
        waiting.CompleteAdding();
        for (var i = 0; i < open.Length; i++) try { open[i]?.Close(); open[i] = null; } catch (Exception) { Trouble ??= "The end of the recording could not be saved."; }
        try { if (ended != "stopped") Line("session ended", new { reason = ended }, Ms); events.Dispose(); } catch (Exception) { Trouble ??= "The end of the recording could not be saved."; }
        done.TrySetResult();
        if (ended != "stopped") Failed?.Invoke();
    }

    private static double Db(double v) => Math.Round(20 * Math.Log10(Math.Max(v, 1e-5)), 1);

    private void Sound(Track track, short[] sound, int rate, double at)
    {
        var s = open[(int)track];
        if (s is null || s.Rate != rate || Math.Abs(at - s.End) > JitterMs || s.Long >= SegmentMs)
        {
            s?.Close();
            open[(int)track] = null;
            // Two files can never begin in the same millisecond: each has at least one buffer.
            var to = create(Path.Combine(Folder, $"{track.ToString().ToLowerInvariant()}-{(long)at:D10}.wav"));
            to.Write(TestFiles.Header(rate, 0));
            open[(int)track] = s = new(to, rate, (long)at);
        }
        s.Add(sound);
    }

    /// <param name="since">When the last pause ended. An event about speech that began before that is left out.</param>
    private void Line(string what, object? facts, double at, double since = 0)
    {
        var line = new JsonObject { ["t"] = Math.Round(at, 1), ["what"] = what };
        if (facts is not null && JsonSerializer.SerializeToNode(facts) is JsonObject more)
            foreach (var (name, value) in more.ToList())
            {
                more.Remove(name);
                if (since > 0 && name == "from" && value is JsonValue f && f.TryGetValue<long>(out var began) && Relative(began) < since) return;
                line[name] = value is JsonValue v && name is "from" or "to" or "read" && ((JsonValue)value!).TryGetValue<long>(out var ticks) ? Math.Round(Relative(ticks), 1)
                    : value is JsonValue w && w.TryGetValue<string>(out var text) ? Hidden.Of(text) : value;
            }
        events.Write(Encoding.UTF8.GetBytes(line.ToJsonString(TestFiles.Plain) + "\n"));
    }
}

/// <summary>Takes what looks like a password or a key out of a text before it is kept. It hides rather too much than too little.</summary>
public static partial class Hidden
{
    // shortcut: words that announce a secret, and long runs of letters mixed with figures. A password said in passing without such a word stays; the owner can cut that part out of the ZIP.
    [GeneratedRegex(@"\b(pass\s?word|pass\s?code|pass\s?phrase|pin(?:\s(?:code|number))?|api\skey|secret\skey|token|otp|كلمة\s(?:السر|المرور)|الرقم\sالسري)\b(\s*(?:is|are|to|:|=|هي|هو))*\s*(""[^""]*""|\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Told();
    [GeneratedRegex(@"\b(?=[\w\-]*[A-Za-z])(?=[\w\-]*\d)[\w\-]{20,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex Key();
    public static string Of(string text) => Key().Replace(Told().Replace(Outgoing.Clean(text, mask: "[hidden]"), "$1 [hidden]"), "[hidden]");
}

/// <summary>What the files of a test session look like.</summary>
public static class TestFiles
{
    public static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }, Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public const int HeaderBytes = 44;

    /// <summary>The beginning of a WAV with 16 bits and one channel.</summary>
    public static byte[] Header(int rate, long samples)
    {
        var bytes = (uint)Math.Min(samples * 2, uint.MaxValue - 36);
        var h = new byte[HeaderBytes];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(h, 0); BitConverter.GetBytes(36 + bytes).CopyTo(h, 4); Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(h, 8);
        BitConverter.GetBytes(16).CopyTo(h, 16); BitConverter.GetBytes((short)1).CopyTo(h, 20); BitConverter.GetBytes((short)1).CopyTo(h, 22);
        BitConverter.GetBytes(rate).CopyTo(h, 24); BitConverter.GetBytes(rate * 2).CopyTo(h, 28); BitConverter.GetBytes((short)2).CopyTo(h, 32); BitConverter.GetBytes((short)16).CopyTo(h, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(h, 36); BitConverter.GetBytes(bytes).CopyTo(h, 40);
        return h;
    }

    public static string Clock(double ms) { var t = TimeSpan.FromMilliseconds(Math.Max(0, ms)); return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds:000}"; }
}
