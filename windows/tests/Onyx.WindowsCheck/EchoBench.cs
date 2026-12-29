using System.IO;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// Onyx's own voice in its own microphone (--bench --echo): Emma says answers, softly and with a little noise, as a headset lets them through, and the
/// real speech engine reads them. Nothing of it may cut the voice or become a request. Then the owner talks over her, and that must do both.
/// ECHO_TALK names a folder with the lines of a real talk of Onyx and Mega (duo-real wrote them): then those are heard instead, with a headset and out of
/// the loudspeakers.
/// </summary>
internal static class EchoBench
{
    private const int Rate = AudioMath.SpeechRate;

    private static readonly string[] Answers =
    {
        "Notepad is there.", "Sent to Maiz.", "Discord is already open on your other screen.", "It is ten past nine in the evening.", "I turned the volume down to thirty percent.",
        "The last message from Mohammed says he will be late, and asks if you want to start without him.", "You have four unread messages, two of them from Taiba.",
        "I could not find a window called Budget, so I opened your Documents folder.", "Hey, I am doing well. What are we working on tonight?",
        "Honestly, I would start with the shorter one. It takes ten minutes, and then the rest of the evening is free.",
        "The sheet has twelve rows, and the total in the last column is five thousand five hundred and fifty.", "Paused.",
    };

    /// <summary>What the owner says while she speaks. Only "stop" needs no name, and it is no request. Talk that only begins with it does nothing.</summary>
    private static readonly string[] Owner = { "stop", "stop the car over there", "stop it from falling down", "Onyx, open Notepad", "Onyx, no, the other one", "Onyx, what time is it" };

    public static async Task Run(Report r, string outDir)
    {
        if (Environment.GetEnvironmentVariable("ONYX_VOICE") is not { Length: > 0 } files) { r.Skip("bench.echo", "ONYX_VOICE does not name the folder of the voice"); return; }
        using var voice = new NaturalVoice(files);
        await voice.Loaded;
        using var recognizer = Recognizers.Load(SpeechEngine.Cohere, SpeechSetup.WhisperModel);
        await recognizer.Transcribe(new float[Rate], "", default);
        Settings.UseFolder(Path.Combine(outDir, "app"));
        // One reading at a time, as in Speech.
        using var busy = new SemaphoreSlim(1, 1);
        var random = new Random(5);
        float[] Say(string text) => voice.Sentences(text).SelectMany(s => Samples(voice.Make(s))).ToArray();
        // 0.06 on the scale of the microphone is a voice at the desk.
        float[] At(float[] said, double level) { var rms = Math.Sqrt(said.Where(x => Math.Abs(x) > 0.01f).Average(x => (double)x * x)); return said.Select(x => (float)(x * level / rms)).ToArray(); }

        async Task<(int Cuts, double? First, string[] Requests, string Read)> One(string answer, double level, string? owner, float[]? sound = null, string? before = null, bool talk = false, bool speakers = false)
        {
            var spoken = before is null ? answer : $"{before} {answer}";
            using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), new FakeWindow("Discord", "discord.exe")));
            // A headset: the PC says that the microphone does not hear what it plays.
            room.Around = new(false, false, false);
            var read = new List<string>();
            room.Real = async (sound, token) =>
            {
                await busy.WaitAsync(token);
                try { var text = Speech.Clean(await recognizer.Transcribe(sound, "", token)); lock (read) read.Add(text); return text; }
                finally { busy.Release(); }
            };
            var given = new List<string>();
            if (talk)
            {
                await room.Rig.Do(e =>
                {
                    e.MakeTalker = mega => new DuoChecks.Talker(mega, (turn, _, _) => { lock (given) given.Add(turn); return Task.FromResult("It is so."); });
                    e.Aloud = async (_, _, token) => { await Task.Delay(Timeout.Infinite, token); return true; };
                });
                await room.Rig.Hear("you two talk about it");
                await room.Rig.Until(e => e.TheyTalk && e.Status.StartsWith("Onyx: ", StringComparison.Ordinal), "the talk");
                room.Around = new(false, false, speakers);
            }
            var said = At(sound ?? Say(answer), level);
            // The first sentence is made while the voice counts as speaking already.
            var audio = new float[(int)(0.4 * Rate) + said.Length + (owner is null ? 0 : 3 * Rate)];
            said.CopyTo(audio, (int)(0.4 * Rate));
            float[]? alone = null;
            if (owner is not null)
            {
                alone = new float[audio.Length];
                using var other = new System.Speech.Synthesis.SpeechSynthesizer();
                using var stream = new MemoryStream();
                other.SetOutputToAudioStream(stream, new System.Speech.AudioFormat.SpeechAudioFormatInfo(Rate, System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                other.Speak(owner);
                var bytes = stream.ToArray();
                var own = At(Enumerable.Range(0, bytes.Length / 2).Select(i => BitConverter.ToInt16(bytes, i * 2) / 32768f).ToArray(), 0.06);
                for (int i = 0; i < own.Length && (int)(1.2 * Rate) + i < audio.Length; i++) { audio[(int)(1.2 * Rate) + i] += own[i]; alone[(int)(1.2 * Rate) + i] = own[i]; }
            }
            float[] Noise(float[] x) => x.Select(v => v + (float)((random.NextDouble() * 2 - 1) * 0.001)).ToArray();
            await room.Play(Noise(new float[Rate]));
            double? first = null;
            room.Speaking = (true, spoken);
            for (int at = 0; at < audio.Length; at += Rate / 10)
            {
                await room.Play(Noise(audio[at..Math.Min(audio.Length, at + Rate / 10)]));
                // As in the app, a cut ends her voice, and only the owner is heard from there on.
                if (room.Louds > 0 && first is null) { first = at / (double)Rate + 0.1; (alone ?? new float[audio.Length]).CopyTo(audio, 0); room.Speaking = (false, spoken); }
                if (at >= said.Length + 0.4 * Rate) room.Speaking = (false, spoken);
            }
            room.Speaking = (false, spoken);
            await room.Play(Noise(new float[(int)(2.5 * Rate)]));
            await room.Idle();
            return (room.Louds, first, room.Rig.Brain.Turns.Select(t => t.Request).Concat(room.Did).Concat(given.SelectMany(g => g.Split('\n')).Where(l => l.StartsWith("The owner says: ", StringComparison.Ordinal)).Distinct()).Concat(talk && !await room.Rig.Get(e => e.TheyTalk) ? new[] { "the talk ended" } : Array.Empty<string>()).ToArray(), string.Join(" / ", read));
        }

        if (Environment.GetEnvironmentVariable("ECHO_TALK") is { Length: > 0 } lines)
        {
            var all = Directory.GetFiles(lines, "line-*.wav").Order(StringComparer.Ordinal).Select(f => (Text: File.ReadAllText(Path.ChangeExtension(f, ".txt")), Sound: Samples(File.ReadAllBytes(f)))).ToList();
            // The owner is at 0.06. A headset lets a little through, and loudspeakers can be as loud as the owner.
            foreach (var (level, loud) in new[] { (0.01, false), (0.02, false), (0.04, false), (0.03, true), (0.06, true) })
                foreach (var mega in new[] { false, true })
                {
                    var (n, wrong) = (0, 0);
                    foreach (var (at, line) in all.Index().Skip(1).Where(l => l.Item.Text.StartsWith("Mega: ", StringComparison.Ordinal) == mega))
                    {
                        var got = await One(line.Text[6..], level, null, line.Sound, all[at - 1].Text.Split(": ", 2)[^1], talk: true, speakers: loud);
                        n++;
                        if (got.Cuts + got.Requests.Length == 0) continue;
                        wrong++;
                        r.Note($"{level}: \"{line.Text}\" cut {got.Cuts} times, came through [{string.Join(", ", got.Requests)}], read as \"{got.Read}\"");
                    }
                    var what = $"{(loud ? "loudspeakers" : "headset")}, {(mega ? "Mega" : "Onyx")} at {level}: {wrong} of {n} lines cut the talk or counted as the owner's";
                    if (wrong == 0) r.Pass("bench.echo", 0, what); else r.Fail("bench.echo", 0, what);
                }
            foreach (var (level, loud) in new[] { (0.02, false), (0.03, true), (0.06, true) })
                foreach (var owner in new[] { "stop", "that is enough", "Mega, what does it cost", "Onyx, what about the old one" })
                {
                    var (at, line) = all.Index().Skip(1).First(l => l.Item.Text.StartsWith("Mega: ", StringComparison.Ordinal));
                    var got = await One(line.Text[6..], level, owner, line.Sound, all[at - 1].Text.Split(": ", 2)[^1], talk: true, speakers: loud);
                    var what = $"{(loud ? "loudspeakers" : "headset")}: the owner says \"{owner}\" over Mega at {level}: came through [{string.Join(", ", got.Requests)}], read as \"{got.Read}\"";
                    if (got.Requests.Length > 0) r.Pass("bench.echo", 0, what); else r.Fail("bench.echo", 0, what);
                }
            return;
        }
        foreach (var level in new[] { 0.01, 0.02, 0.04 })
        {
            var (cut, asked, firsts) = (0, 0, new List<double>());
            foreach (var answer in Answers)
            {
                var got = await One(answer, level, null);
                if (got.Cuts > 0) { cut++; firsts.Add(got.First ?? 0); }
                if (got.Requests.Length > 0) asked++;
                if (got.Cuts + got.Requests.Length > 0) r.Note($"{level}: \"{answer}\" cut {got.Cuts} times, first after {got.First:0.0} s, requests [{string.Join(", ", got.Requests)}], read as \"{got.Read}\"");
            }
            var what = $"her own voice at {level}: {cut} of {Answers.Length} answers cut ({string.Join(", ", firsts.Select(f => $"{f:0.0}"))} s), {asked} became a request";
            if (cut + asked == 0) r.Pass("bench.echo", 0, what); else r.Fail("bench.echo", 0, what);
        }
        foreach (var owner in Owner)
        {
            var got = await One(Answers[9], 0.01, owner);
            var what = $"the owner says \"{owner}\" over her: silent {got.First - 1.2:0.0} s after they began, requests [{string.Join(", ", got.Requests)}], read as \"{got.Read}\"";
            // Nothing runs that a "stop" could end, so it only silences her.
            if (owner.StartsWith("stop ", StringComparison.Ordinal) ? got.Cuts + got.Requests.Length == 0 : got.Cuts > 0 && (owner == "stop" ? got.Requests.Length == 0 : got.Requests.Length == 1 && OpenTalk.Hers(got.Requests[0], OpenTalk.Direct(owner)!))) r.Pass("bench.echo.owner", 0, what); else r.Fail("bench.echo.owner", 0, what);
        }
    }

    /// <summary>A WAV of 16 bits and one channel, at the rate of the speech engine.</summary>
    private static float[] Samples(byte[] wav) =>
        AudioMath.Resample(Enumerable.Range(0, (wav.Length - 44) / 2).Select(i => BitConverter.ToInt16(wav, 44 + i * 2) / 32768f).ToList(), BitConverter.ToInt32(wav, 24));
}
