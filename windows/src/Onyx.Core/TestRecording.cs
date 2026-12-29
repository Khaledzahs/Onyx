using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Onyx.Core;

/// <summary>A test session on the disk: to look through, to play, and to pack into a ZIP. One that broke off is read as far as it goes.</summary>
public sealed class TestRecording
{
    private readonly record struct Piece(string Path, double Start, int Rate, long Samples) { public double End => Start + Samples * 1000.0 / Rate; }
    private readonly Dictionary<Track, List<Piece>> pieces = new();
    private readonly List<JsonObject> events = new();

    public string Folder { get; }
    public SessionInfo Info { get; }
    /// <summary>How long it is, in milliseconds.</summary>
    public double Ms { get; }
    /// <summary>It has no end: Onyx or the PC stopped in the middle.</summary>
    public bool Interrupted { get; }
    public long Bytes { get; }
    internal IReadOnlyList<JsonObject> Events => events;

    public static TestRecording? Read(string folder)
    {
        try { return new(folder); } catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException or FormatException or KeyNotFoundException) { return null; }
    }

    /// <summary>The newest first.</summary>
    public static List<TestRecording> All(string folder) =>
        Directory.Exists(folder) ? Directory.GetDirectories(folder).Select(Read).OfType<TestRecording>().OrderByDescending(r => r.Info.Started).ToList() : new();

    /// <summary>All of it. A file that another program holds stops it, and then the session is still listed, to be deleted again.</summary>
    public void Delete()
    {
        IOException? held = null;
        foreach (var file in Directory.GetFiles(Folder)) if (Path.GetFileName(file) != "session.json") try { File.Delete(file); } catch (IOException e) { held = e; }
        if (held is not null) throw held;
        Directory.Delete(Folder, true);
    }

    private TestRecording(string folder)
    {
        Folder = folder;
        using (var info = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "session.json"))))
        {
            var i = info.RootElement;
            Info = new(i.GetProperty("id").GetString()!, i.GetProperty("started").GetDateTimeOffset(), i.GetProperty("build").GetString()!, i.GetProperty("between_holds").GetBoolean());
        }
        var log = Path.Combine(folder, "events.jsonl");
        // Its last line may be half a line after a crash.
        if (File.Exists(log))
        {
            using var from = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            while (from.ReadLine() is { } line) try { if (JsonNode.Parse(line) is JsonObject one) events.Add(one); } catch (JsonException) { }
        }
        foreach (var track in Enum.GetValues<Track>())
        {
            var all = pieces[track] = new();
            foreach (var file in Directory.GetFiles(folder, track.ToString().ToLowerInvariant() + "-*.wav"))
            {
                if (!long.TryParse(Path.GetFileNameWithoutExtension(file).AsSpan(track.ToString().Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var start)) continue;
                using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                Bytes += f.Length;
                if (f.Length <= TestFiles.HeaderBytes) continue;
                var head = new byte[TestFiles.HeaderBytes];
                f.ReadExactly(head);
                // By the length of the file, not by its header: that one is a second old after a crash.
                all.Add(new(file, start, Math.Max(1, BitConverter.ToInt32(head, 24)), (f.Length - TestFiles.HeaderBytes) / 2));
            }
            all.Sort((a, b) => a.Start.CompareTo(b.Start));
        }
        var end = events.LastOrDefault(e => What(e) == "session ended");
        Interrupted = end is null;
        Ms = end is not null ? T(end) : Math.Max(events.Count > 0 ? T(events[^1]) : 0, pieces.Values.SelectMany(p => p).Select(p => p.End).DefaultIfEmpty(0).Max());
    }

    private static string What(JsonObject e) => Word(e, "what") ?? "";
    private static double T(JsonObject e) => Number(e, "t") ?? 0;
    private static string? Word(JsonObject e, string name) => e[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    private static double? Number(JsonObject e, string name) => e[name] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    // ---- the sound -----------------------------------------------------------------------------------------------

    private int Rate(Track t) => pieces[t].Count > 0 ? pieces[t][0].Rate : AudioMath.SpeechRate;

    private static short[] Samples(Piece p, int rate)
    {
        using var f = new FileStream(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        f.Position = TestFiles.HeaderBytes;
        var all = new short[p.Samples];
        f.ReadExactly(MemoryMarshal.AsBytes(all.AsSpan()));
        return p.Rate == rate ? all : AudioMath.Resample(all.Select(s => s / 32768f).ToArray(), p.Rate, rate).Select(s => (short)Math.Clamp(s * 32768f, short.MinValue, short.MaxValue)).ToArray();
    }

    /// <summary>One track from one moment to another. Where nothing was recorded it is silent, so all tracks have the same length and the same clock.</summary>
    private void Copy(Track track, int rate, double from, double to, Action<ReadOnlySpan<short>> into)
    {
        long total = (long)Math.Round((to - from) * rate / 1000), at = 0;
        var quiet = new short[4096];
        void Silence(long until) { for (until = Math.Min(until, total); at < until;) { var n = (int)Math.Min(quiet.Length, until - at); into(quiet.AsSpan(0, n)); at += n; } }
        foreach (var p in pieces[track].Where(p => p.End > from && p.Start < to))
        {
            var begins = (long)Math.Round((p.Start - from) * rate / 1000);
            Silence(begins);
            var sound = Samples(p, rate);
            // The clocks differ a little, so a file may begin a few samples before the one before it ends.
            var skip = Math.Max(0, at - begins);
            var n = Math.Min(sound.Length - skip, total - at);
            if (n <= 0) continue;
            into(sound.AsSpan((int)skip, (int)n));
            at += n;
        }
        Silence(total);
    }

    internal short[] Sound(Track track, int rate, double from, double to) { var all = new List<short>(); Copy(track, rate, from, to, s => all.AddRange(s)); return all.ToArray(); }

    /// <summary>All tracks on top of each other, to listen to on this PC.</summary>
    public void Mix(string path, double from = 0, double? to = null)
    {
        const int rate = AudioMath.SpeechRate;
        var end = Math.Min(to ?? Ms, Ms);
        using var f = File.Create(path);
        f.Write(new byte[TestFiles.HeaderBytes]);
        long count = 0;
        for (var at = Math.Max(0, from); at < end; at += TestSession.SegmentMs)
        {
            int[]? sum = null;
            foreach (var t in Enum.GetValues<Track>()) { var one = Sound(t, rate, at, Math.Min(end, at + TestSession.SegmentMs)); sum ??= new int[one.Length]; for (var i = 0; i < one.Length; i++) sum[i] += one[i]; }
            var mixed = sum!.Select(s => (short)Math.Clamp(s, short.MinValue, short.MaxValue)).ToArray();
            f.Write(MemoryMarshal.AsBytes(mixed.AsSpan()));
            count += mixed.Length;
        }
        f.Position = 0;
        f.Write(TestFiles.Header(rate, count));
    }

    // ---- what happened -------------------------------------------------------------------------------------------

    /// <param name="Track">"mic" or "all".</param>
    public sealed record Gap(string Track, string Reason, double From, double To);

    /// <summary>When nothing was recorded, and why.</summary>
    public List<Gap> Gaps()
    {
        var all = new List<Gap>();
        var open = new Dictionary<string, (string Reason, double From)>();
        foreach (var e in events)
        {
            if (Word(e, "track") is not { } track) continue;
            if (What(e) == "gap began") open[track] = (Word(e, "reason") ?? "", T(e));
            else if (What(e) == "gap ended" && open.Remove(track, out var g)) all.Add(new(track, g.Reason, g.From, T(e)));
        }
        foreach (var (track, g) in open) all.Add(new(track, g.Reason, g.From, Ms));
        return all.OrderBy(g => g.From).ToList();
    }

    /// <summary>What was said and what came of it, a line each. Words that nobody recognized are never guessed.</summary>
    public string Transcript(double from = 0, double? to = null)
    {
        var text = new StringBuilder();
        foreach (var e in events.Where(e => T(e) >= from && T(e) <= (to ?? Ms)).OrderBy(T))
        {
            string? Words(string name = "words") => Word(e, name) is { Length: > 0 } w ? $"“{w}”" : null;
            var id = Word(e, "id") is { } n ? $" [{n}]" : "";
            var who = Word(e, "who") switch { "owner" => "YOU", "other" => "ANOTHER VOICE", "unsure" => "UNKNOWN VOICE", _ => "VOICE NOT CHECKED" };
            var line = What(e) switch
            {
                "session began" => "Recording began.",
                "session ended" => $"Recording ended: {Word(e, "reason")}.",
                "mode" => $"Mode: {Word(e, "mode")}.",
                "gap began" => $"--- not recorded ({(Word(e, "track") == "mic" ? "microphone" : "all tracks")}): {Word(e, "reason")} ---",
                "gap ended" => "--- recorded again ---",
                "accepted" => $"{who}{id}: {Words() ?? "(no words)"} -> taken as a command",
                "dropped" => $"{(Words() is null ? "NOT RECOGNIZED" : who)}{id}: {Words() ?? "(no words were recognized)"} -> left alone: {Word(e, "reason")}",
                "typed" => $"YOU, TYPED: {Words()}",
                "dictated" => $"YOU, DICTATED{id}: {Words() ?? "(no words were recognized)"}",
                "answer" => $"ONYX SHOWS: {Words()}",
                "spoken" => $"{(Word(e, "voice") == "mega" ? "MEGA" : "ONYX")} SPEAKS: {Words() ?? "(nothing was heard)"}{(Word(e, "cut") is { } cut ? $" -> cut off: {cut}. The whole text was {Words("all")}" : "")}",
                "missed command" => "*** You marked: a command was missed here ***",
                "request failed" => $"FAILED: {Word(e, "category")}",
                _ => null,
            };
            if (line is not null) text.Append(TestFiles.Clock(T(e) - from)).Append("  ").AppendLine(line);
        }
        return text.ToString();
    }

    private string Summary(double from, double to)
    {
        var part = events.Where(e => T(e) >= from && T(e) <= to).ToList();
        int Count(string what) => part.Count(e => What(e) == what);
        static string Middle(List<double> all, string unit) { if (all.Count == 0) return "not measured"; all.Sort(); return $"median {all[all.Count / 2]:0} {unit}, 95 of 100 below {all[Math.Min(all.Count - 1, (int)(all.Count * 0.95))]:0} {unit} ({all.Count} samples)"; }
        var gaps = Gaps().Where(g => g.To > from && g.From < to).ToList();
        var s = new StringBuilder();
        s.AppendLine($"Onyx test session {Info.Id}").AppendLine($"Build: {Info.Build}").AppendLine($"Started: {Info.Started:yyyy-MM-dd HH:mm:ss zzz}");
        s.AppendLine($"This part: {TestFiles.Clock(from)} to {TestFiles.Clock(to)} of {TestFiles.Clock(Ms)}");
        if (Interrupted) s.AppendLine("The recording broke off without an end. Everything until about a second before that is here.");
        s.AppendLine().AppendLine($"Commands taken: {Count("accepted")}").AppendLine($"Sound left alone: {Count("dropped")}");
        foreach (var g in part.Where(e => What(e) == "dropped").GroupBy(e => Word(e, "reason") ?? "unknown").OrderByDescending(g => g.Count())) s.AppendLine($"  {g.Key}: {g.Count()}");
        s.AppendLine($"Marked by you as missed: {Count("missed command")}").AppendLine($"Typed: {Count("typed")}").AppendLine($"Requests that failed: {Count("request failed")}");
        foreach (var g in part.Where(e => What(e) == "request failed").GroupBy(e => Word(e, "category") ?? "unknown")) s.AppendLine($"  {g.Key}: {g.Count()}");
        s.AppendLine($"End of speech to first sound of the answer: {Middle(part.Where(e => What(e) == "reply heard").Select(e => Number(e, "ms")).OfType<double>().ToList(), "ms")}");
        var frames = part.Where(e => What(e) == "frames").ToList();
        s.AppendLine($"Frames of the window: {(frames.Count == 0 ? "not measured (the window was not visible)" : $"{frames.Average(e => Number(e, "fps") ?? 0):0.0} per second on average, {frames.Sum(e => Number(e, "dropped") ?? 0):0} dropped")}");
        s.AppendLine().AppendLine($"Not recorded: {(gaps.Count == 0 ? "nothing, the recording has no gaps" : gaps.Count + " gaps")}");
        foreach (var g in gaps.Take(200)) s.AppendLine($"  {TestFiles.Clock(Math.Max(g.From, from) - from)} to {TestFiles.Clock(Math.Min(g.To, to) - from)}  {(g.Track == "mic" ? "microphone" : "all tracks")}: {g.Reason}");
        if (!Info.Between) s.AppendLine("You chose not to record between holds, so what was said while the key was up in Push to Talk is missing.");
        return s.ToString();
    }

    /// <summary>Packs one part of it. All times in the ZIP count from the beginning of that part. A ZIP that could not be finished is not left behind.</summary>
    public void Export(string zip, double from = 0, double? until = null, Func<long>? free = null)
    {
        from = Math.Clamp(from, 0, Ms);
        var to = Math.Clamp(until ?? Ms, from, Ms);
        if (to - from < 1) throw new InvalidOperationException("That part is empty.");
        var part = zip + ".part";
        // Uncompressed at worst.
        var needs = (long)((to - from) / 1000 * 2 * Enum.GetValues<Track>().Sum(Rate)) + (10L << 20);
        if ((free?.Invoke() ?? new DriveInfo(Path.GetPathRoot(Path.GetFullPath(zip))!).AvailableFreeSpace) < needs) throw new IOException($"The ZIP needs up to {needs >> 20} MB, and the disk has less than that. Choose a shorter part or free some space.");
        try
        {
            using (var archive = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
            {
                void Text(string name, string text) { using var w = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write(text); }
                foreach (var track in Enum.GetValues<Track>())
                {
                    using var w = archive.CreateEntry(track.ToString().ToLowerInvariant() + ".wav", CompressionLevel.Fastest).Open();
                    var rate = Rate(track);
                    w.Write(TestFiles.Header(rate, (long)Math.Round((to - from) * rate / 1000)));
                    Copy(track, rate, from, to, s => w.Write(MemoryMarshal.AsBytes(s)));
                }
                var lines = new StringBuilder();
                foreach (var e in events.Where(e => T(e) >= from && T(e) <= to))
                {
                    var one = (JsonObject)e.DeepClone();
                    foreach (var name in new[] { "t", "from", "to", "read" }) if (Number(one, name) is { } t) one[name] = Math.Round(t - from, 1);
                    lines.AppendLine(one.ToJsonString(TestFiles.Plain));
                }
                Text("events.jsonl", lines.ToString());
                Text("transcript.txt", Transcript(from, to));
                Text("summary.txt", Summary(from, to));
                Text("manifest.json", JsonSerializer.Serialize(new
                {
                    id = Info.Id, build = Info.Build, started = Info.Started, interrupted = Interrupted, session_ms = Math.Round(Ms),
                    part = new { from_ms = Math.Round(from), to_ms = Math.Round(to) },
                    clock = "Every time in this ZIP is in milliseconds from the beginning of this part. All WAV files begin there and have the same length.",
                    tracks = Enum.GetValues<Track>().Select(t => new { file = t.ToString().ToLowerInvariant() + ".wav", what = t switch { Track.Mic => "the microphone, before Onyx decided whether to listen", Track.Onyx => "what Onyx said out loud, as far as it played", _ => "what Mega said out loud, as far as it played" }, rate = Rate(t), bits = 16, channels = 1, has_sound = pieces[t].Any(p => p.End > from && p.Start < to) }),
                    recorded_between_holds = Info.Between,
                    gaps = Gaps().Where(g => g.To > from && g.From < to).Select(g => new { track = g.Track, reason = g.Reason, from_ms = Math.Round(Math.Max(g.From, from) - from), to_ms = Math.Round(Math.Min(g.To, to) - from) }),
                    files = new[] { "manifest.json", "mic.wav", "onyx.wav", "mega.wav", "transcript.txt", "events.jsonl", "summary.txt" },
                }, TestFiles.Pretty));
            }
            File.Move(part, zip, true);
        }
        catch { try { File.Delete(part); } catch (IOException) { } throw; }
    }
}
