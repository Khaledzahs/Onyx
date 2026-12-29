using System.Diagnostics;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text.Json;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// Hands-free with the real speech engine (--bench --wake): the Windows voices say the name at three distances, with the echo of a room and
/// with music or talk under it; and a second run makes noises in which nobody speaks, of which nothing may come.
/// </summary>
internal static class WakeBench
{
    private const int Rate = AudioMath.SpeechRate;

    /// <param name="Name">It starts with the name.</param>
    internal sealed record Take(string Condition, string Voice, string Text, bool Name, float[] Audio, double End, bool Playing);

    private static readonly string[] Names = { "Onyx", "hey Onyx", "Onyx, open Discord" };

    /// <param name="After">Seconds from the end of the bare name to "Yes?" on the pill. Null: it was not heard.</param>
    /// <param name="Came">Everything that came of it: states, sounds, words on the screen, requests, steps.</param>
    private sealed record Result(string Condition, string Voice, string Text, bool Name, double? After, string Read, bool Did, int Readings, string Came);

    /// <summary>
    /// The sound goes through the app's own hands-free with the real speech engine. A reading takes as long on the clock of the sound as it really
    /// took. One run does the names, and the next into the same folder the noises, to leave the card free between.
    /// </summary>
    public static async Task Run(Report r, string outDir, SpeechEngine engine)
    {
        var names = !File.Exists(Path.Combine(outDir, "names.json"));
        var takes = Takes(names);
        r.Note($"{takes.Count} takes, {engine}, voices {string.Join(", ", takes.Select(t => t.Voice).Distinct())}");
        using var recognizer = Recognizers.Load(engine, SpeechSetup.WhisperModel);
        await recognizer.Transcribe(new float[Rate], "", default);
        Settings.UseFolder(Path.Combine(outDir, "app"));
        // One reading at a time, as in Speech: the engines are not made for two.
        using var busy = new SemaphoreSlim(1, 1);
        var clock = Stopwatch.StartNew();
        var all = new List<Result>(); var ms = new List<double>();
        foreach (var t in takes)
        {
            if (clock.Elapsed.TotalSeconds > 280) { r.Note($"stopped after {all.Count} takes, to leave the card to others"); break; }
            using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), new FakeWindow("Discord", "discord.exe")));
            var read = new List<string>();
            room.Real = async (sound, token) =>
            {
                await busy.WaitAsync(token);
                try
                {
                    var one = Stopwatch.StartNew();
                    var text = Speech.Clean(await recognizer.Transcribe(sound, "", token));
                    lock (ms) { ms.Add(one.Elapsed.TotalMilliseconds); read.Add(text); }
                    return text;
                }
                finally { busy.Release(); }
            };
            var from = room.Played; room.Traces.Clear();
            // The app notices a video a little after it starts.
            var noticed = t.Playing ? (int)(1.25 * Rate) : 0;
            await room.Play(t.Audio[..noticed]);
            room.Around = new(false, t.Playing, true);
            await room.Play(t.Audio[noticed..]);
            await room.Idle();
            // That a sound began is told, so that a step waits until it is known to be nothing.
            var came = room.Traces.Where(x => !x.StartsWith("voice", StringComparison.Ordinal)).Concat(room.Rig.Shown).Concat(room.Rig.Told.Select(x => x.Text)).Concat(room.Asked).Concat(room.Did);
            all.Add(new(t.Condition, t.Voice, t.Text, t.Name, room.Called - from - t.End, string.Join(" / ", read), room.Did.Contains("open Discord"), read.Count, string.Join("; ", came)));
        }
        ms.Sort();
        r.Note($"{ms.Count} readings, median {ms[ms.Count / 2]:0} ms, in {clock.Elapsed.TotalSeconds:0} s");
        File.WriteAllText(Path.Combine(outDir, names ? "names.json" : "noises.json"), JsonSerializer.Serialize(all));
        r.Note(names ? "| Speech | The bare name was heard | Seconds from its end to the pill, median (slowest 5 %) | \"open Discord\" was done |\n|---|---|---|---|" : "| Noise | Anything was done, said or shown | Readings each |\n|---|---|---|");
        foreach (var g in all.GroupBy(a => a.Condition))
        {
            var after = g.Where(a => a.After is not null).Select(a => a.After!.Value).Order().ToList();
            var asked = g.Where(a => a.Text.Contains("Discord")).ToList();
            r.Note(names ? $"| {g.Key} | {after.Count} of {g.Count() - asked.Count} | {(after.Count == 0 ? "" : $"{after[after.Count / 2]:0.00} ({after[(int)(after.Count * 0.95)]:0.00})")} | {asked.Count(a => a.Did)} of {asked.Count} |"
                : $"| {g.Key} | {g.Count(a => a.Came.Length > 0)} of {g.Count()} | {g.Average(a => a.Readings):0.0} |");
        }
        foreach (var a in all.Where(a => a.Name ? a.After is null && !a.Did : a.Came.Length > 0)) r.Note($"wrong: {a.Condition}, {a.Voice}: \"{a.Text}\" was read as \"{a.Read}\", and came to [{a.Came}]");
        r.Pass("bench.wake", 0, "every reading is in " + outDir);
    }

    internal static List<Take> Takes(bool names)
    {
        using var synth = new SpeechSynthesizer();
        float[] Say(string voice, string text, int rate, string pitch)
        {
            using var stream = new MemoryStream();
            synth.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Rate = rate;
            synth.SpeakSsml($"<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"en-US\"><voice name=\"{voice}\"><prosody pitch=\"{pitch}\">{text}</prosody></voice></speak>");
            synth.SetOutputToNull();
            var bytes = stream.ToArray(); var samples = new float[bytes.Length / 2];
            for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
            return samples;
        }
        var voices = synth.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase)).Select(v => v.VoiceInfo.Name).Where(v => !v.EndsWith("Desktop", StringComparison.Ordinal)).ToList();
        var random = new Random(11);
        var takes = new List<Take>();
        void Add(string condition, string voice, string text, bool name, float[] said, double db, bool echo, float[]? under, double below, bool playing, double room = 0.0006)
        {
            // The voices pause at the comma, and the name ends there.
            var end = text.Contains(',') && name ? FirstPause(said) : Bench.End(said);
            var voiced = said.Where(x => Math.Abs(x) > 0.01f).ToArray();
            // A voice at the desk: 0.06 on the scale of the microphone. A quiet room is about 0.0006.
            var gain = 0.06 / Math.Sqrt(voiced.Average(x => (double)x * x)) * Math.Pow(10, -db / 20);
            // What sounds under it has been on for a while.
            var lead = (int)((under is null ? 1.5 : 20) * Rate);
            var audio = new float[lead + said.Length + 2 * Rate];
            var speech = echo ? Echo(said, random) : said;
            for (int i = 0; i < speech.Length && lead + i < audio.Length; i++) audio[lead + i] = (float)(speech[i] * gain);
            var level = 0.06 * Math.Pow(10, -(db + below) / 20);
            for (int i = 0; i < audio.Length; i++) audio[i] += (float)((random.NextDouble() * 2 - 1) * room * Math.Sqrt(3) + (under is null ? 0 : under[i % under.Length] * level));
            takes.Add(new(condition, voice, text, name, audio, lead / (double)Rate + end / (double)Rate, playing));
        }
        float[] Even(float[] x) { var rms = Math.Sqrt(x.Where(v => Math.Abs(v) > 0.01f).DefaultIfEmpty(1).Average(v => (double)v * v)); return x.Select(v => (float)(v / rms)).ToArray(); }
        var music = Even(Music(12));
        if (names)
            foreach (var voice in voices)
            {
                var talk = Even(Say(voices[(voices.IndexOf(voice) + 1) % voices.Count], "and then we went to the other place because it was cheaper and he said that the food was better there", 0, "medium"));
                foreach (var text in Names)
                    foreach (var rate in new[] { -2, 0, 2 })
                        foreach (var pitch in new[] { "-20%", "-7%", "+7%", "+20%" })
                        {
                            var said = Say(voice, text, rate, pitch);
                            Add("normal", voice, text, true, said, 0, false, null, 0, false);
                            Add("15 dB quieter", voice, text, true, said, 15, false, null, 0, false);
                            Add("15 dB quieter, echo", voice, text, true, said, 15, true, null, 0, false);
                            Add("25 dB quieter, echo", voice, text, true, said, 25, true, null, 0, false);
                            Add("25 dB quieter, echo, a fan", voice, text, true, said, 25, true, null, 0, false, room: 0.0012);
                            if (rate != 0) continue;
                            Add("15 dB quieter, echo, music 10 dB under", voice, text, true, said, 15, true, music, 10, true);
                            Add("25 dB quieter, echo, music 10 dB under", voice, text, true, said, 25, true, music, 10, true);
                            Add("15 dB quieter, echo, a talking video 10 dB under", voice, text, true, said, 15, true, talk, 10, true);
                            Add("15 dB quieter, echo, somebody talks 10 dB under", voice, text, true, said, 15, true, talk, 10, false);
                        }
            }
        else
        {
            // How loud a noise is at the time t of its length: a knock, a cough, a cleared throat, a breath, a chair, typing, something dropped.
            var kinds = new (string Name, double Seconds, Func<double, double, double> At)[]
            {
                ("a knock", 0.25, (t, r) => Math.Exp(-t * 30) * Math.Sin(2 * Math.PI * 140 * t)), ("a cough", 0.45, (t, r) => r * Math.Exp(-t * 7) + 0.4 * Math.Sin(2 * Math.PI * 260 * t) * Math.Exp(-t * 9)),
                ("a cleared throat", 0.8, (t, r) => (t % 0.4 < 0.28 ? 1 : 0) * (0.5 * r + 0.6 * Math.Sin(2 * Math.PI * 110 * t + 3 * Math.Sin(2 * Math.PI * 25 * t)))), ("a breath", 1.1, (t, r) => 0.35 * r * Math.Sin(Math.PI * t / 1.1)),
                ("a chair", 0.7, (t, r) => Math.Sin(2 * Math.PI * (500 + 700 * t) * t) * Math.Sin(Math.PI * t / 0.7)), ("typing", 1.5, (t, r) => r * Math.Exp(-(t % 0.14) * 120)), ("a dropped thing", 0.9, (t, r) => (r + Math.Sin(2 * Math.PI * 900 * t)) * Math.Exp(-(t % 0.3) * 18) * (1 - t)),
                ("a hum", 0.9, (t, r) => Math.Sin(2 * Math.PI * 170 * t) + 0.5 * Math.Sin(2 * Math.PI * 340 * t)),
            };
            foreach (var (what, seconds, at) in kinds)
                foreach (var db in new[] { 0.0, 6, 12 })
                    for (int n = 0; n < 4; n++)
                    {
                        var length = seconds * (0.8 + 0.15 * n);
                        var noise = Enumerable.Range(0, (int)(length * Rate)).Select(i => (float)(0.3 * at(i / (double)Rate * seconds / length, random.NextDouble() * 2 - 1))).ToArray();
                        Add(what, "", $"{what} {n + 1}, {db} dB down", false, noise, db, n % 2 == 1, null, 0, false);
                    }
        }
        return takes;
    }

    private static int FirstPause(float[] said)
    {
        var limit = Math.Max(0.003f, said.Max(Math.Abs) * AudioMath.QuietShare);
        int last = Array.FindIndex(said, x => Math.Abs(x) > limit);
        for (int i = last; i < said.Length; i++) if (Math.Abs(said[i]) > limit) { if (i - last > Rate / 16) return last; last = i; }
        return last;
    }

    /// <summary>A living room: the sound goes on for 0.5 s, at this distance as strong as the voice itself.</summary>
    private static float[] Echo(float[] said, Random random)
    {
        var tail = new float[(int)(0.5 * Rate)];
        for (int i = (int)(0.004 * Rate); i < tail.Length; i++) tail[i] = (float)((random.NextDouble() * 2 - 1) * Math.Pow(10, -3.0 * i / tail.Length));
        // 500 single echoes sound the same as all of them, and take a sixteenth of the time.
        var hits = Enumerable.Range(0, 500).Select(_ => random.Next(tail.Length / 125, tail.Length)).Distinct().ToArray();
        var power = Math.Sqrt(hits.Sum(k => (double)tail[k] * tail[k]));
        var wet = new float[said.Length + tail.Length];
        for (int i = 0; i < said.Length; i++)
        {
            wet[i] += said[i];
            if (said[i] == 0) continue;
            var v = said[i] / (float)power;
            foreach (var k in hits) wet[i + k] += v * tail[k];
        }
        // The high tones of an "sh" are the first that the distance takes.
        for (int i = 1; i < wet.Length; i++) wet[i] = wet[i - 1] + 0.79f * (wet[i] - wet[i - 1]);
        return wet;
    }

    /// <summary>Four chords, a bass and a beat.</summary>
    private static float[] Music(double seconds)
    {
        var chords = new[] { new[] { 220.0, 261.6, 329.6 }, new[] { 174.6, 220.0, 261.6 }, new[] { 261.6, 329.6, 392.0 }, new[] { 196.0, 246.9, 293.7 } };
        var random = new Random(3);
        var x = new float[(int)(seconds * Rate)];
        for (int i = 0; i < x.Length; i++)
        {
            var t = i / (double)Rate; var chord = chords[(int)(t / 2) % 4]; var beat = t % 0.5;
            var v = chord.Sum(f => Math.Sin(2 * Math.PI * f * t) + 0.4 * Math.Sin(4 * Math.PI * f * t) + 0.2 * Math.Sin(6 * Math.PI * f * t)) * (0.6 + 0.4 * Math.Exp(-6 * beat));
            v += 2 * Math.Sin(2 * Math.PI * chord[0] / 2 * t) * Math.Exp(-3 * beat) + (random.NextDouble() * 2 - 1) * 1.5 * Math.Exp(-40 * beat);
            x[i] = (float)(v / 8);
        }
        return x;
    }
}
