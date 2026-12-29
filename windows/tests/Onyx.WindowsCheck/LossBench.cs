using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// What becomes of short commands under hard conditions: <c>--losses folder speech models tune|judge</c>. Made voices only, said into the real hands-free
/// with the real speech engine and voice model, on a clock of its own, so two builds are compared with the same sound and the same timing.
/// Rules are chosen with "tune" and reported with "judge", which has other voices and other commands. It says nothing about the owner's voice or room.
/// </summary>
internal static class LossBench
{
    private const int Rate = AudioMath.SpeechRate;
    private static readonly string[] Lesson =
    {
        "Good morning, this is how I sound when I sit at my desk and talk to my computer.", "Please open the calendar and tell me what I have planned for the rest of the week.",
        "I would rather take the long way home today, because the weather is so nice.", "Seven, twelve, thirty five, one hundred and nine, two thousand and twenty six.",
        "Can you find the message I wrote yesterday evening and read it back to me?",
    };
    private static readonly Dictionary<string, (int[] Voices, string[] Says)> Sets = new()
    {
        ["tune"] = ([1, 3, 5, 7, 9], ["Open Discord.", "Next song.", "Volume up.", "Take a note.", "Scroll down.", "Close this window.", "What time is it?", "Show me my mail."]),
        ["judge"] = ([2, 4, 6, 8, 10], ["Open Chrome.", "Pause the music.", "New tab.", "Read it.", "Minimize this.", "Save the file.", "What day is it?", "Call my brother."]),
    };

    /// <param name="Level">Loudness of the voice (RMS). 0.06 is a voice at the desk.</param>
    /// <param name="Hiss">Loudness of the room.</param>
    private sealed record Place(string Name, double Level, double Hiss, bool Far = false, bool Narrow = false, double Lost = 0);
    private static readonly Place[] Places =
    {
        new("desk", 0.06, 0.0005), new("quiet", 0.02, 0.0005), new("very quiet", 0.008, 0.0003), new("faint", 0.004, 0.0002), new("fainter", 0.002, 0.0001), new("far", 0.02, 0.0008, Far: true),
        new("noisy", 0.04, 0.005), new("clipped", 0.6, 0.002), new("narrow headset", 0.05, 0.0008, Narrow: true), new("lost buffers", 0.06, 0.0005, Lost: 0.05),
    };

    /// <summary>While a rule is worked on: LOSS_ONLY="faint|far".</summary>
    private static readonly Place[] Some = Environment.GetEnvironmentVariable("LOSS_ONLY") is { Length: > 0 } only ? Places.Where(p => only.Split('|').Contains(p.Name)).ToArray() : Places;

    /// <summary>The voice in this place, with the room around it.</summary>
    private static float[] In(Place p, float[] said, double after, int seed)
    {
        var random = new Random(seed);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var voice = VoiceBench.At(said, p.Level).Concat(new float[(int)(after * Rate)]).ToArray();
        if (p.Far)
        {
            // Half a second of echo, about as loud as the voice itself.
            var echoes = Enumerable.Range(0, 60).Select(_ => (At: random.Next(Rate / 100, Rate / 2), Sign: random.Next(2) * 2 - 1)).Select(e => (e.At, Gain: e.Sign * 0.44 * Math.Exp(-6.9 * e.At / (Rate / 2.0)))).ToArray();
            var dry = voice.ToArray();
            foreach (var (at, gain) in echoes) for (var i = at; i < voice.Length; i++) voice[i] += (float)(gain * dry[i - at]);
        }
        if (p.Narrow)
        {
            // A headset that calls: little over 3.4 kHz.
            var a = 1 - Math.Exp(-2 * Math.PI * 3400 / Rate);
            for (var pass = 0; pass < 4; pass++) { double low = 0; for (var i = 0; i < voice.Length; i++) { low += a * (voice[i] - low); voice[i] = (float)low; } }
        }
        for (var i = 0; i < voice.Length; i++) voice[i] = (float)Math.Clamp(voice[i] + p.Hiss * Gauss(), -1, 1);
        if (p.Lost > 0) voice = voice.Chunk(Rate / 50).Where(_ => random.NextDouble() >= p.Lost).SelectMany(c => c).ToArray();
        return voice;
    }

    /// <summary>What the talk key makes of the loudness alone. An older build that this is compared with has a fixed peak instead.</summary>
    private static string Silent(float[] held) => typeof(AudioMath).GetMethod("Speaks") is { } rule ? (bool)rule.Invoke(null, [held, Rate, held.Max(Math.Abs)])! ? "yes" : "no" : held.Max(Math.Abs) < 0.01f ? "no" : "yes";

    /// <summary>
    /// Ways to tell whose voice a short command is, side by side: <c>--prints folder speech models tune|judge</c>. Only the voice model, so it needs no graphics card.
    /// </summary>
    public static async Task<int> Prints(string folder, string speech, string models, string set)
    {
        Directory.CreateDirectory(folder);
        SpeechSetup.ModelsElsewhere = models;
        var (voices, says) = Sets[set];
        float[] Speak(int who, string text) => VoiceBench.Read(Path.Combine(speech, $"{who} {string.Concat(text.Where(char.IsLetterOrDigit).Take(60))}.wav"));
        // One model a thread: it lets one sound in at a time.
        using var prints = new ThreadLocal<VoicePrint>(() => new VoicePrint(VoicePrint.Model), true);
        float[] Longer(float[] s) { if (s.Length >= Rate * 5 / 2 || s.Length == 0) return s; var parts = Same.Parts(s, Rate); if (parts.Count == 0) return s; var cut = s[Math.Max(0, parts[0].From - Rate / 20)..Math.Min(s.Length, parts[^1].To + Rate / 20)]; return Enumerable.Range(0, (Rate * 5 / 2 + cut.Length - 1) / cut.Length).SelectMany(_ => cut).ToArray(); }
        var desk = Places[0];
        float[] LessonIn(Place p, int me) => Lesson.Concat(Lesson.Take(2)).SelectMany((t, i) => In(p, Speak(me, t), 0.5, i)).ToArray();
        VoiceKey Learned(int me, Func<float[], float[]?> print, Place p) => Same.Learn(LessonIn(p, me), Rate, print, default) ?? throw new InvalidOperationException($"k{me} was not learned in {p.Name}");
        // Pieces as long as a short command, out of the same lesson.
        float[] Brief(int me, Func<float[], float[]?> print) { var s = LessonIn(desk, me); var all = Same.Parts(s, Rate).SelectMany(p => s[p.From..p.To]).ToArray(); return Same.Middle(all.Chunk(Rate).Where(c => c.Length == Rate).Select(c => print(c)).OfType<float[]>().ToList()); }
        var ways = new (string Name, Func<int, (Func<float[], float[]?> Print, VoiceKey[] Keys)> Make)[]
        {
            ("as it is", me => { float[]? P(float[] s) => prints.Value!.Of(s); return (P, [Learned(me, P, desk)]); }),
            ("a short sound said over and over", me => { float[]? P(float[] s) => prints.Value!.Of(s); return (s => P(Longer(s)), [Learned(me, P, desk)]); }),
            ("short pieces of the lesson too", me => { float[]? P(float[] s) => prints.Value!.Of(s); var k = Learned(me, P, desk); return (P, [k, k with { Middle = Brief(me, P) }]); }),
            ("the lesson with echo and clipping too", me => { float[]? P(float[] s) => prints.Value!.Of(s); return (P, Places.Where(p => p.Name is "desk" or "far" or "clipped").Select(p => Learned(me, P, p)).ToArray()); }),
            ("both, the short sound over and over and the lesson with echo and clipping", me => { float[]? P(float[] s) => prints.Value!.Of(s); return (s => P(Longer(s)), Places.Where(p => p.Name is "desk" or "far" or "clipped").Select(p => Learned(me, P, p)).ToArray()); }),
        };
        var clock = Stopwatch.StartNew();
        foreach (var (name, make) in ways)
        {
            var found = new System.Collections.Concurrent.ConcurrentBag<(string Place, bool Mine, Whose Whose)>();
            var made = voices.ToDictionary(v => v, make);
            Parallel.ForEach(from me in voices from p in Places from who in voices from n in Enumerable.Range(0, says.Length) select (me, p, who, n), new ParallelOptions { MaxDegreeOfParallelism = 8 }, x =>
            {
                var sound = In(x.p, Speak(x.who, says[x.n]), 0.3, x.who * 1000 + x.n * 10);
                var (print, keys) = made[x.me];
                // Whoever is taken for the owner by one of the keys is the owner.
                found.Add((x.p.Name, x.me == x.who, keys.Select(k => Same.Judge(sound, Rate, print, k).Whose).Min()));
            });
            string Of(IEnumerable<(string Place, bool Mine, Whose Whose)> f, bool mine) { var all = f.Where(x => x.Mine == mine).ToList(); return $"{all.Count(x => x.Whose == Whose.Owner)}/{all.Count} taken, {all.Count(x => x.Whose == Whose.Unsure)} unsure"; }
            Console.WriteLine($"  {name}: the owner {Of(found, true)}; somebody else {Of(found, false)}. Lost: " + string.Join(", ", Places.Select(p => (p.Name, N: found.Count(f => f.Place == p.Name && f.Mine && f.Whose != Whose.Owner))).Where(x => x.N > 0).Select(x => $"{x.Name} {x.N}")));
        }
        Console.WriteLine($"  {set}, in {clock.Elapsed.TotalSeconds:0} s");
        foreach (var p in prints.Values) p.Dispose();
        await Task.CompletedTask;
        return 0;
    }

    /// <summary>
    /// Nobody asks for anything: <c>--exposure folder speech models tune|judge</c>. For each owner ten minutes of a quiet room with other people who talk far away, typing and
    /// breathing. Every request that comes of it is one too many.
    /// </summary>
    public static async Task<int> Exposure(string folder, string speech, string models, string set)
    {
        const double Minutes = 10;
        Directory.CreateDirectory(folder);
        Settings.UseFolder(Path.Combine(folder, "profile"));
        SpeechSetup.ModelsElsewhere = models;
        var (voices, says) = Sets[set];
        float[] Speak(int who, string text) => VoiceBench.Read(Path.Combine(speech, $"{who} {string.Concat(text.Where(char.IsLetterOrDigit).Take(60))}.wav"));
        using var engine = Recognizers.Load(SpeechSetup.Installed(SpeechEngine.Cohere) ? SpeechEngine.Cohere : SpeechEngine.Parakeet, SpeechSetup.WhisperModel);
        await engine.Transcribe(new float[Rate], "", default);
        using var busy = new SemaphoreSlim(1, 1);
        using var learning = new SemaphoreSlim(1, 1);
        var (made, read, sounds, clock) = (new List<string>(), 0, 0, Stopwatch.StartNew());
        await Task.WhenAll(voices.Select(me => Task.Run(async () =>
        {
            using var own = new OwnVoice(new Settings());
            var lesson = Lesson.Concat(Lesson.Take(2)).SelectMany((t, i) => In(Places[0], Speak(me, t), 0.5, i)).ToArray();
            await learning.WaitAsync();
            try { if (await own.Learn(lesson) is { } trouble) throw new InvalidOperationException($"k{me} was not learned: {trouble}"); } finally { learning.Release(); }
            using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")));
            room.Steady = true;
            typeof(OpenMicChecks.Room).GetField("Known")?.SetValue(room, true);
            room.Real = async (sound, token) => { await busy.WaitAsync(token); try { return Speech.Clean(await engine.Transcribe(sound, "", token) ?? ""); } finally { busy.Release(); } };
            room.Through = (sound, token) => own.Read(sound, room.Read, token);
            var random = new Random(me);
            double Gauss() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            for (var played = 0.0; played < Minutes * 60;)
            {
                var kind = random.Next(10) switch { < 6 => "talk", < 8 => "typing", _ => "breath" };
                var level = new[] { 0.002, 0.003, 0.004, 0.006, 0.012, 0.03 }[random.Next(6)];
                var others = voices.Where(v => v != me).ToArray();
                var all = Lesson.Concat(says).ToArray();
                var sound = kind == "talk" ? VoiceBench.At(Speak(others[random.Next(others.Length)], all[random.Next(all.Length)]), level)
                    : kind == "breath" ? Enumerable.Range(0, Rate * 8 / 10).Select(i => (float)(level / 2 * Math.Sin(Math.PI * i / (Rate * 0.8)) * Gauss())).ToArray()
                    : Enumerable.Range(0, 12).SelectMany(_ => { var gap = random.Next(Rate / 12, Rate / 4); return Enumerable.Range(0, gap).Select(i => (float)(level * 3 * Math.Exp(-i / 60.0) * Gauss())); }).ToArray();
                sound = sound.Concat(new float[(int)(Rate * (1 + random.NextDouble() * 4))]).Select(v => (float)(v + 0.0002 * Gauss())).ToArray();
                var had = await room.Rig.Get(e => e.Requests);
                await room.Play(sound); await room.Idle();
                played += sound.Length / (double)Rate;
                Interlocked.Increment(ref sounds);
                if (await room.Rig.Get(e => e.Requests) - had is > 0 and var n) lock (made) made.Add($"{n} from {kind} at {level}, owner k{me}");
            }
            Interlocked.Add(ref read, room.Reads);
        })));
        Console.WriteLine($"  exposure, {set}: {voices.Length * Minutes} minutes, {sounds} sounds of others, typing and breath, {read} readings, {made.Count} unintended requests in {clock.Elapsed.TotalSeconds:0} s. {string.Join("; ", made)}");
        return 0;
    }

    public static async Task<int> Run(string folder, string speech, string models, string set)
    {
        Directory.CreateDirectory(folder); Directory.CreateDirectory(speech);
        Settings.UseFolder(Path.Combine(folder, "profile"));
        SpeechSetup.ModelsElsewhere = models;
        var (voices, says) = Sets[set];
        using var maker = new NaturalVoice(NaturalVoice.Folder);
        await maker.Loaded;
        float[] Speak(int who, string text)
        {
            var file = Path.Combine(speech, $"{who} {string.Concat(text.Where(char.IsLetterOrDigit).Take(60))}.wav");
            if (!File.Exists(file))
            {
                var one = file + ".tmp";
                var all = maker.Sentences(text).SelectMany(s => { File.WriteAllBytes(one, maker.Make(s, who)); return VoiceBench.Read(one); }).ToArray();
                File.Delete(one);
                File.WriteAllBytes(file, NaturalVoice.Wav(all, Rate));
            }
            return VoiceBench.Read(file);
        }
        // All of it before the clock runs.
        foreach (var v in voices) foreach (var t in Lesson.Concat(says)) Speak(v, t);

        var active = SpeechSetup.Installed(SpeechEngine.Cohere) ? SpeechEngine.Cohere : SpeechEngine.Parakeet;
        using var engine = Recognizers.Load(active, SpeechSetup.WhisperModel);
        await engine.Transcribe(new float[Rate], "", default);
        using var busy = new SemaphoreSlim(1, 1);
        async Task<string> Hear(float[] sound, CancellationToken token) { await busy.WaitAsync(token); try { return Speech.Clean(await engine.Transcribe(sound, "", token) ?? ""); } finally { busy.Release(); } }

        var rows = new List<string[]>();
        var clock = Stopwatch.StartNew();
        using var learning = new SemaphoreSlim(1, 1);
        await Task.WhenAll(voices.Select(me => Task.Run(async () =>
        {
            using var own = new OwnVoice(new Settings());
            // Learned once at the desk, as the owner does it, whatever the place is later.
            var lesson = Lesson.Concat(Lesson.Take(2)).SelectMany((t, i) => In(Places[0], Speak(me, t), 0.5, i)).ToArray();
            await learning.WaitAsync();
            try { if (await own.Learn(lesson) is { } trouble) throw new InvalidOperationException($"k{me} was not learned: {trouble}"); } finally { learning.Release(); }
            var other = voices[(Array.IndexOf(voices, me) + 1) % voices.Length];
            foreach (var place in Some)
            {
                using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")));
                room.Steady = true;
                room.Real = Hear;
                // An older build that this is compared with has no such thing.
                typeof(OpenMicChecks.Room).GetField("Known")?.SetValue(room, true);
                var heard = "";
                room.Through = async (sound, token) => { var got = await own.Read(sound, room.Read, token); heard = got.Text; return got; };
                foreach (var who in new[] { me, other })
                    for (var n = 0; n < says.Length; n++)
                    {
                        var seed = me * 1000 + n * 10 + (who == me ? 0 : 5);
                        // Longer than anything that was dropped is remembered, and the room is learned.
                        await room.Play(In(place, [], 8.5, seed + 1));
                        var (had, reads) = (await room.Rig.Get(e => e.Requests), room.Reads);
                        var sound = In(place, Speak(who, says[n]), 1.8, seed);
                        await room.Play(sound);
                        await room.Idle();
                        var asked = await room.Rig.Get(e => e.Requests) - had;
                        var read = room.Reads - reads;
                        var why = asked > 0 ? "" : read == 0 ? "never noticed" : await room.Rig.Get(_ => room.Mic.Ignored?.Why) ?? "nothing was said about it";
                        // The talk key: the same sound, let go 0.2 s after the last word.
                        var held = sound[..(sound.Length - (int)(1.6 * Rate))];
                        var key = await own.Read(held, async (s, t) => new Reading(await Hear(s, t)), default);
                        lock (rows) rows.Add([set, $"k{me}", place.Name, who == me ? "owner" : "other", says[n], asked.ToString(CultureInfo.InvariantCulture), heard, read.ToString(CultureInfo.InvariantCulture), why, held.Max(Math.Abs).ToString("0.0000", CultureInfo.InvariantCulture), key.Text, key.Who?.ToString() ?? "", Silent(held)]);
                    }
            }
        })));
        File.WriteAllLines(Path.Combine(folder, "losses.csv"), rows.OrderBy(r => string.Join("|", r[1..5]), StringComparer.Ordinal).Prepend(["set", "owner", "condition", "who", "said", "requests", "heard", "reads", "reason", "peak", "key_words", "key_who", "key_speaks"])
            .Select(r => string.Join(",", r.Select(c => "\"" + c.Replace("\"", "\"\"") + "\""))));

        var r12 = rows.Any(r => r[12].Length > 0);
        static string Plain(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^\w\s]", "").Trim();
        Console.WriteLine($"{set}, {active}, {rows.Count} commands in {clock.Elapsed.TotalSeconds:0} s. Open Mic: one request each. Talk key: words were read and nobody else was heard.");
        foreach (var p in Some)
        {
            var (mine, theirs) = (rows.Where(r => r[2] == p.Name && r[3] == "owner").ToList(), rows.Where(r => r[2] == p.Name && r[3] == "other").ToList());
            var lost = mine.Where(r => r[5] == "0").GroupBy(r => r[8]).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}");
            Console.WriteLine($"  {p.Name,-15} owner {mine.Count(r => r[5] == "1")}/{mine.Count}, word for word {mine.Count(r => r[5] == "1" && Plain(r[6]) == Plain(r[4]))}, twice {mine.Count(r => int.Parse(r[5]) > 1)}; somebody else taken {theirs.Count(r => r[5] != "0")}/{theirs.Count}; "
                + $"key {mine.Count(r => r[10].Length > 0 && r[11] != "Other")}/{mine.Count}, right words {mine.Count(r => Plain(r[10]) == Plain(r[4]))}, under the peak of 0.01 {mine.Count(r => double.Parse(r[9], CultureInfo.InvariantCulture) < 0.01)}{(r12 ? $", called silence {mine.Count(r => r[12] == "no")}" : "")}. Lost: {string.Join("; ", lost)}");
        }
        return 0;
    }
}
