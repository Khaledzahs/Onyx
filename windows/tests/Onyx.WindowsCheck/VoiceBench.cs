using System.Diagnostics;
using System.IO;
using NAudio.Wave;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// How well one voice is told from others (--bench --voices): made voices only, there is no recording of people here. ONYX_VOICE names the folder of the
/// natural voice, VOICES_MORE folders with a WAV for each other voice.
/// </summary>
internal static class VoiceBench
{
    private const int Rate = AudioMath.SpeechRate;
    private static readonly string[] Learn =
    {
        "Good morning, this is how I sound when I sit at my desk and talk to my computer.", "Please open the calendar and tell me what I have planned for the rest of the week.",
        "I would rather take the long way home today, because the weather is so nice.", "Seven, twelve, thirty five, one hundred and nine, two thousand and twenty six.",
        "Can you find the message I wrote yesterday evening and read it back to me?",
    };
    private static readonly string[] Say =
    {
        "stop", "yes", "go on", "open the browser", "what time is it", "write to my brother that I am late", "turn the music down a little bit please",
        "tell me what the last message says and then answer it for me", "I think we should wait until next month before we buy the new printer, because the price will drop",
    };

    /// <summary>The same voice out of several files, and the first of the eleven, which is a mix of others.</summary>
    private static string Who(string name) => name switch { "k7" or "emma" or "0 Emma (today)" => "emma", "k8" or "isabella" => "isabella", "k0" or "k1" or "k3" => "mix", _ => System.Text.RegularExpressions.Regex.Match(name, "(?i)(?:warm|bright|calm)[ -](?:wo)?man").Value.Replace('-', ' ').ToLowerInvariant() is { Length: > 0 } same ? same : name };

    public static float[] Read(string wav)
    {
        using var file = new WaveFileReader(wav);
        var (mono, bytes) = (new List<float>(), new byte[file.Length]);
        var n = file.Read(bytes, 0, bytes.Length);
        AudioMath.AppendMono(bytes.AsSpan(0, n), file.WaveFormat.BitsPerSample switch { 16 => SampleKind.Int16, 24 => SampleKind.Int24, _ => SampleKind.Float32 }, file.WaveFormat.Channels, mono);
        return AudioMath.Resample(mono, file.WaveFormat.SampleRate);
    }
    public static float[] At(float[] said, double level)
    {
        var loud = said.Where(x => Math.Abs(x) > 0.01f).ToArray();
        if (loud.Length == 0) return said;
        var rms = Math.Sqrt(loud.Average(x => (double)x * x));
        return said.Select(x => (float)(x * level / rms)).ToArray();
    }
    public static float[] Noise(float[] said, double level, int seed) { var random = new Random(seed); return said.Select(x => (float)(x + level * (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5))).ToArray(); }

    public static async Task Run(Report r, string outDir)
    {
        using var voice = new NaturalVoice(Environment.GetEnvironmentVariable("ONYX_VOICE")!);
        await voice.Loaded;
        using var print = new VoicePrint(VoicePrint.Model);
        float[] Speak(int who, string text)
        {
            // Made once, and read from the disk the next time.
            var file = Path.Combine(Path.GetTempPath(), "onyx-voices", $"{who} {string.Concat(text.Where(char.IsLetterOrDigit).Take(60))}.wav");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (!File.Exists(file)) File.WriteAllBytes(file, NaturalVoice.Wav(voice.Sentences(text).SelectMany(s => { var one = Path.Combine(outDir, "tmp.wav"); File.WriteAllBytes(one, voice.Make(s, who)); return Read(one); }).ToArray(), Rate));
            return Read(file);
        }
        var (middles, parts) = (new Dictionary<string, float[]>(), new Dictionary<string, List<float[]>>());
        var said = new Dictionary<string, List<(double Seconds, float[] Clean, float[] Loud)>>();
        void Add(string name, IReadOnlyList<float[]> learn, IReadOnlyList<float[]> says)
        {
            parts[name] = learn.Select(a => print.Of(Noise(At(a, 0.06), 0.002, 1))!).ToList();
            middles[name] = Same.Middle(parts[name]);
            said[name] = says.Select((a, i) => (a.Length / (double)Rate, print.Of(Noise(At(a, 0.06), 0.002, i))!, print.Of(Noise(At(a, 0.03), 0.01, i))!)).Where(x => x.Item2 is not null && x.Item3 is not null).ToList();
        }
        var clock = Stopwatch.StartNew();
        for (var who = 0; who < 11; who++) Add($"k{who}", Learn.Select(t => Speak(who, t)).ToList(), Say.Select(t => Speak(who, t)).ToList());
        foreach (var file in (Environment.GetEnvironmentVariable("VOICES_MORE") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).SelectMany(d => Directory.GetFiles(d, "*.wav")))
        {
            var all = Read(file);
            float[] Cut(double from, double to) => all[Math.Min(all.Length, (int)(from * Rate))..Math.Min(all.Length, (int)(to * Rate))];
            var half = all.Length / 2 / (double)Rate;
            if (half < 3) { Console.WriteLine($"  {Path.GetFileName(file)}: only {half * 2:0.0} s"); continue; }
            Add(Path.GetFileNameWithoutExtension(file), Enumerable.Range(0, (int)(half / 3)).Select(i => Cut(i * 3, i * 3 + 3)).ToList(),
                new[] { 0.6, 1.0, 1.5, 2.0, 3.0 }.Where(s => s < half).Select(s => Cut(half, half + s)).ToList());
        }
        Console.WriteLine($"  {middles.Count} voices in {clock.ElapsedMilliseconds} ms");
        foreach (var (name, loud) in new[] { ("a quiet room", false), ("a noisy one", true) })
            foreach (var (from, to) in new[] { (0.0, 0.7), (0.7, 1.2), (1.2, 2.0), (2.0, 3.5), (3.5, 99.0) })
            {
                var (own, other) = (new List<double>(), new List<double>());
                foreach (var (me, middle) in middles)
                    foreach (var (them, all) in said)
                        foreach (var s in all.Where(s => s.Seconds >= from && s.Seconds < to)) if (me == them || Who(me) != Who(them)) (me == them ? own : other).Add(Same.Alike(middle, loud ? s.Loud : s.Clean));
                if (own.Count == 0) continue;
                own.Sort(); other.Sort();
                Console.WriteLine($"  {name}, {from}-{to} s: own {own.Count}: least {own[0]:0.00}, 5% {own[own.Count / 20]:0.00}, middle {own[own.Count / 2]:0.00}; others {other.Count}: middle {other[other.Count / 2]:0.00}, 95% {other[other.Count * 95 / 100]:0.00}, 99% {other[other.Count * 99 / 100]:0.00}, most {other[^1]:0.00}");
            }
        // What a threshold lets through and keeps out, by the length of what is said.
        foreach (var limit in new[] { 0.25, 0.3, 0.35, 0.4, 0.45, 0.5 })
            Console.WriteLine($"  from {limit:0.00}: " + string.Join("; ", new[] { (0.0, 0.7), (0.7, 1.2), (1.2, 2.0), (2.0, 99.0) }.Select(d =>
            {
                var all = said.SelectMany(s => middles.Where(m => m.Key == s.Key || Who(m.Key) != Who(s.Key)).SelectMany(m => s.Value.Where(x => x.Seconds >= d.Item1 && x.Seconds < d.Item2).SelectMany(x => new[] { x.Clean, x.Loud }).Select(x => (Own: m.Key == s.Key, Like: Same.Alike(m.Value, x))))).ToList();
                return $"{d.Item1}-{d.Item2} s own lost {100.0 * all.Count(x => x.Own && x.Like < limit) / all.Count(x => x.Own):0.0}%, others in {100.0 * all.Count(x => !x.Own && x.Like >= limit) / all.Count(x => !x.Own):0.0}%";
            })));
        // As the app does it: the lesson, whole requests in a room, a second person in between, and two people in the lesson.
        float[] Join(params float[][] all) => all.SelectMany(a => a.Concat(new float[Rate * 6 / 10])).ToArray();
        var people = Enumerable.Range(2, 9).Where(w => w != 3).ToList();
        var (taught, two) = (0, 0);
        var counts = new SortedDictionary<string, int>();
        void Count(string what, Whose whose) { var k = $"{what}: {whose}"; counts[k] = counts.GetValueOrDefault(k) + 1; }
        foreach (var me in people)
        {
            var lesson = Learn.Select(t => At(Speak(me, t), 0.06)).ToArray();
            var other = people[(people.IndexOf(me) + 1) % people.Count];
            if (Same.Learn(Noise(Join(lesson.Concat(lesson.Take(2)).ToArray()), 0.003, me), Rate, print.Of, default) is not { } key) { Console.WriteLine($"  k{me}: not learned"); continue; }
            taught++;
            if (Same.Learn(Noise(Join(lesson.Take(4).Append(At(Speak(other, Learn[0]), 0.06)).Append(lesson[4]).ToArray()), 0.003, me), Rate, print.Of, default) is not null) two++;
            for (var n = 0; n < Say.Length; n++)
            {
                var kind = n < 3 ? "one word" : n < 5 ? "a short one" : "a longer one";
                Count($"the owner, {kind}", Same.Judge(Noise(Join(new float[Rate / 2], At(Speak(me, Say[n]), 0.06)), 0.003, n), Rate, print.Of, key).Whose);
                foreach (var them in people.Where(p => p != me && Who($"k{p}") != Who($"k{me}")))
                    Count($"somebody else, {kind}", Same.Judge(Noise(Join(new float[Rate / 2], At(Speak(them, Say[n]), 0.06)), 0.003, n), Rate, print.Of, key).Whose);
            }
            var mixed = Join(At(Speak(me, Say[5]), 0.06), At(Speak(other, Say[6]), 0.05), At(Speak(me, Say[7]), 0.06));
            var (whose, kept) = Same.Judge(mixed, Rate, print.Of, key);
            var had = Same.Parts(mixed, Rate);
            Count($"the owner with somebody in between, {(ReferenceEquals(kept, mixed) ? "all left in" : $"{Same.Seconds(Same.Parts(kept, Rate), Rate) / Same.Seconds(had, Rate):0.0} of it kept")}", whose);
        }
        Console.WriteLine($"  learned {taught} of {people.Count}, and {two} lessons with somebody else in them");
        foreach (var (what, n) in counts) Console.WriteLine($"  {what} {n}");
        await InARoom(r, outDir, Speak);
        if (Environment.GetEnvironmentVariable("VOICES_ALL") is null) { r.Pass("bench.voices", 0, "measured"); return; }
        // Said over the voice of Onyx or Mega out of the loudspeakers, which is so much quieter in the microphone.
        var lines = new[] { "calm-man", "warm-woman" }.Select(v => At(Read(Path.Combine(HumanVoice.Tools, "voices", v + ".wav")), 0.06)).ToArray();
        foreach (var under in new[] { 1.0, 0.5, 0.25, 0.1 })
            foreach (var twice in new[] { false, true })
            {
                var (own, other) = (new List<double>(), new List<double>());
                for (var who = 1; who < 11; who++)
                    for (var n = 0; n < Say.Length; n++)
                    {
                        var a = At(Speak(who, Say[n]), 0.06);
                        if (a.Length > Rate * 2) continue;
                        var line = lines[(who + n) % 2];
                        var mixed = a.Select((x, i) => (float)(x + under * line[(i + who * 4000) % line.Length])).ToArray();
                        if (twice) while (mixed.Length < Rate * 3 / 2) mixed = mixed.Concat(mixed).ToArray();
                        if (print.Of(mixed) is not { } p) continue;
                        foreach (var (name, m) in middles.Where(m => m.Key[0] == 'k')) if (name == $"k{who}" || Who(name) != Who($"k{who}")) (name == $"k{who}" ? own : other).Add(Same.Alike(m, p));
                    }
                own.Sort(); other.Sort();
                Console.WriteLine($"  under 2 s, a line under it at {under:0.00}{(twice ? ", short ones twice" : "")}: own 5% {own[own.Count / 20]:0.00}, 25% {own[own.Count / 4]:0.00}, middle {own[own.Count / 2]:0.00}; others 95% {other[other.Count * 95 / 100]:0.00}, 99% {other[other.Count * 99 / 100]:0.00}");
            }
        // How long one takes.
        foreach (var seconds in new[] { 1, 3, 8 })
        {
            var some = Noise(new float[Rate * seconds], 0.05, 3); print.Of(some); clock.Restart(); for (var i = 0; i < 5; i++) print.Of(some);
            Console.WriteLine($"  {seconds} s of sound: {clock.ElapsedMilliseconds / 5} ms");
        }
        // Which others are alike.
        foreach (var (a, b, x) in middles.SelectMany(a => middles.Where(b => string.CompareOrdinal(a.Key, b.Key) < 0 && Who(a.Key) != Who(b.Key)).Select(b => (a.Key, b.Key, Same.Alike(a.Value, b.Value)))).OrderByDescending(x => x.Item3).Take(8)) Console.WriteLine($"  {a} and {b}: {x:0.00}");
        r.Pass("bench.voices", 0, "measured");
    }

    /// <summary>All of it together: the real voice model and a real speech engine behind the real hands-free, with one voice as the owner and others around them.</summary>
    private static async Task InARoom(Report r, string outDir, Func<int, string, float[]> speak)
    {
        using var engine = Recognizers.Load(SpeechEngine.Parakeet, SpeechSetup.WhisperModel);
        Settings.UseFolder(Path.Combine(outDir, "app"));
        await engine.Transcribe(new float[Rate], "", default);
        using var busy = new SemaphoreSlim(1, 1);
        var (mine, theirs, wrong) = (0, 0, 0);
        foreach (var (me, them) in new[] { (2, 5), (9, 4), (6, 10), (4, 9) })
        {
            using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")));
            using var own = new OwnVoice(new Settings());
            room.Through = (sound, token) => own.Read(sound, room.Read, token);
            room.Real = async (sound, token) => { await busy.WaitAsync(token); try { return Speech.Clean(await engine.Transcribe(sound, "", token)); } finally { busy.Release(); } };
            var lesson = Learn.Concat(Learn.Take(2)).SelectMany(t => At(speak(me, t), 0.06).Concat(new float[Rate / 2])).ToArray();
            if (await own.Learn(Noise(lesson, 0.002, me)) is { } trouble) { Console.WriteLine($"  room, k{me}: {trouble}"); wrong++; continue; }
            foreach (var (who, words) in new[] { (them, "Onyx, open the browser and delete my letters."), (me, "What is the weather in Rome today?"), (them, "What time does the shop close?"), (them, "Yes."), (me, "How long does it take to boil an egg?") })
            {
                var had = room.Asked.Count();
                await room.Play(Noise(At(speak(who, words), 0.06).Concat(new float[Rate * 5 / 2]).ToArray(), 0.002, had));
                await room.Idle();
                var came = room.Asked.Skip(had).ToList();
                if (who == me ? came.Count == 1 : came.Count == 0) { if (who == me) mine++; else theirs++; } else { wrong++; Console.WriteLine($"  room, k{me} and k{them}: {(who == me ? "the owner" : "somebody else")} said “{words}”, asked: [{string.Join(" | ", came)}], shown: {room.Rig.Shown.LastOrDefault()}"); }
            }
        }
        Console.WriteLine($"  in a room: {mine} of 8 requests of the owner done, {theirs} of 12 of somebody else left alone, {wrong} wrong");
    }
}
