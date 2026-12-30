using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using Onyx.App;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>The human voice with a program that only stands in for the real one, and a sound card that nobody hears.</summary>
internal sealed partial class VoiceChecks
{
    private const int Rate = 24000;

    /// <summary>Takes the sound as fast as it would be heard, and keeps it.</summary>
    internal sealed class Silent : IWavePlayer
    {
        private IWaveProvider from = null!;
        private readonly CancellationTokenSource end = new();
        private readonly List<short> heard = new();
        private Thread? thread;
        /// <summary>The device goes away after so many samples.</summary>
        public int LostAfter = int.MaxValue;
        public volatile bool Gone;
        /// <summary>When the first sound was taken, and the last.</summary>
        public long First, Last;
        public List<short> Heard { get { lock (heard) return heard.ToList(); } }
        public float Volume { get; set; } = 1;
        public PlaybackState PlaybackState => Gone ? PlaybackState.Stopped : PlaybackState.Playing;
        public WaveFormat OutputWaveFormat => from.WaveFormat;
        public event EventHandler<StoppedEventArgs>? PlaybackStopped;
        public void Init(IWaveProvider source) => from = source;
        public void Pause() { }
        public void Stop() => end.Cancel();
        public void Dispose() { end.Cancel(); thread?.Join(); Gone = true; }
        public void Play() => (thread = new Thread(() =>
        {
            Exception? lost = null;
            var piece = new byte[Rate / 50 * 2];
            var clock = Stopwatch.StartNew();
            for (int n = 1; !end.IsCancellationRequested; n++)
            {
                var got = MemoryMarshal.Cast<byte, short>(piece.AsSpan(0, from.Read(piece)));
                if (got.Length == 0) break;
                if (got.ContainsAnyExceptInRange((short)-327, (short)327)) { Last = Stopwatch.GetTimestamp(); if (First == 0) First = Last; }
                lock (heard) { heard.AddRange(got); if (heard.Count >= LostAfter) { lost = new IOException("the headset is off"); break; } }
                if (n * 20 - clock.ElapsedMilliseconds is > 0 and var ahead) end.Token.WaitHandle.WaitOne((int)ahead);
            }
            PlaybackStopped?.Invoke(this, new StoppedEventArgs(lost));
        }) { IsBackground = true }).Start();
    }

    /// <summary>The real device plays silence, as long as the sound would take.</summary>
    private sealed class Muted : IWavePlayer, IWaveProvider
    {
        private readonly WasapiPlayer real = new WasapiPlayerBuilder().WithLatency(60).Build();
        private IWaveProvider from = null!;
        private readonly List<short> heard = new();
        public long First;
        public List<short> Heard { get { lock (heard) return heard.ToList(); } }
        public WaveFormat WaveFormat => from.WaveFormat;
        public int Read(Span<byte> buffer)
        {
            var n = from.Read(buffer);
            var got = MemoryMarshal.Cast<byte, short>(buffer[..n]);
            if (First == 0 && got.ContainsAnyExceptInRange((short)-327, (short)327)) First = Stopwatch.GetTimestamp();
            lock (heard) heard.AddRange(got);
            buffer.Clear();
            return n;
        }
        public float Volume { get => 1; set { } }
        public PlaybackState PlaybackState => real.PlaybackState;
        public WaveFormat OutputWaveFormat => real.OutputWaveFormat;
        public event EventHandler<StoppedEventArgs>? PlaybackStopped { add => real.PlaybackStopped += value; remove => real.PlaybackStopped -= value; }
        public void Init(IWaveProvider source) { from = source; real.Init(this); }
        public void Play() => real.Play();
        public void Pause() => real.Pause();
        public void Stop() => real.Stop();
        public void Dispose() => real.Dispose();
    }

    /// <summary>The runs of sound that were heard: how loud each was, which tells the sentence, and where it began and ended.</summary>
    private static List<(int Level, int From, int To)> Runs(List<short> heard)
    {
        var runs = new List<(int Level, int From, int To)>();
        for (int i = 0; i < heard.Count; i++)
            if (Math.Abs((int)heard[i]) is > 327 and var level)
                if (runs.Count > 0 && runs[^1] is var last && last.Level == level && last.To == i) runs[^1] = (level, last.From, i + 1); else runs.Add((level, i, i + 1));
        return runs;
    }

    /// <summary>The program: it answers each sentence as the check wants.</summary>
    internal sealed class Stand : IDisposable
    {
        private readonly HttpListener web;
        public readonly string At;
        /// <summary>What it was asked for, without the sentence that warms it.</summary>
        public readonly List<(string Words, string Voice)> Asked = new();
        public Func<string, Answer, Task> Does = (_, a) => a.Say(3000);
        public Func<Task> Warms = () => Task.CompletedTask;
        public volatile int Left;
        /// <summary>The voices that were warmed, in order.</summary>
        public readonly List<string> Warmed = new();
        /// <summary>The words that the last sample is said to hold.</summary>
        public volatile string Held = "";

        internal sealed class Answer(HttpListenerResponse to)
        {
            public long First;
            public void Status(int code) => to.StatusCode = code;
            public async Task Line(string line) { await to.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"data: {line}\n\n")); await to.OutputStream.FlushAsync(); }
            public Task Sound(int ms, int level)
            {
                if (level > 0 && First == 0) First = Stopwatch.GetTimestamp();
                var sound = Enumerable.Range(0, Rate / 1000 * ms).Select(i => (short)(i % 2 == 0 ? level : -level)).ToArray();
                return Line(JsonSerializer.Serialize(new { type = "speech.audio.delta", audio = Convert.ToBase64String(MemoryMarshal.AsBytes<short>(sound)) }));
            }
            /// <summary>As the real one does it: silence, the words in pieces, silence.</summary>
            public async Task Say(int level, int ms = 400, bool whole = true)
            {
                await Sound(80, 0); await Sound(720, 0);
                // The first words may be the end of a piece, and the next one takes its time.
                await Sound(30, level); await Task.Delay(120);
                for (int i = 30; i < ms; i += 74) await Sound(74, level);
                if (!whole) return;
                await Sound(600, 0);
                await Line("""{"type":"speech.audio.done"}"""); await Line("[DONE]");
            }
        }

        public Stand()
        {
            int? port = null;
            web = FakePainter.Listen(ref port);
            At = $"http://127.0.0.1:{port}";
            _ = Task.Run(async () => { try { while (true) _ = One(await web.GetContextAsync()); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { } });
        }

        private async Task One(HttpListenerContext c)
        {
            try
            {
                using var ask = await JsonDocument.ParseAsync(c.Request.InputStream);
                string Of(string name) => ask.RootElement.GetProperty(name).GetString()!;
                var words = Of("input");
                Held = Of("reference_text");
                c.Response.SendChunked = true;
                if (words == Hello.Says) { lock (Warmed) Warmed.Add(Path.GetFileNameWithoutExtension(Of("voice_ref"))); await Warms(); await new Answer(c.Response).Say(3000); }
                else { lock (Asked) Asked.Add((words, Path.GetFileNameWithoutExtension(Of("voice_ref")))); await Does(words, new Answer(c.Response)); }
                c.Response.Close();
            }
            catch (Exception e) when (e is HttpListenerException or InvalidOperationException or IOException) { Left++; }
        }

        public void Dispose() => web.Close();
    }

    private static async Task<HumanVoice> Warm(Stand program, Func<IWavePlayer> player, string voice = HumanVoice.Default)
    {
        var human = new HumanVoice(program.At, player);
        human.Use(voice);
        await Until(() => human.Ready, "the human voice to be ready");
        return human;
    }

    /// <summary>What another voice has to say, after how long, and what was heard before.</summary>
    private static async Task<(string Left, double Seconds, List<(int Level, int From, int To)> Heard, Silent Player)> Say(Stand program, string words, int lostAfter = int.MaxValue)
    {
        var player = new Silent { LostAfter = lostAfter };
        using var human = await Warm(program, () => player);
        var clock = Stopwatch.StartNew();
        var rest = await human.Say(words, default);
        return (rest, clock.Elapsed.TotalSeconds, Runs(player.Heard), player);
    }

    private static async Task Human(Headless on, string folder)
    {
        const string Three = "One is here. Two is here. Three is here.";
        static int Level(string words) => words[..3] switch { "One" => 3000, "Two" => 5000, _ => 7000 };

        await on.Story("the human voice: heard with the first sound, without the silence around a sentence, and with no hole in it", async () =>
        {
            using var program = new Stand();
            var firsts = new List<long>();
            program.Does = async (words, a) => { await a.Say(Level(words)); lock (firsts) firsts.Add(a.First); };
            var player = new Silent();
            using var human = await Warm(program, () => player);
            Expect(human is { Loudness: 0, Told: null }, "it sounds before it speaks");
            var saying = human.Say("One is here. Two is here.", default);
            var (told, loud) = (new List<double>(), new List<double>());
            while (!saying.IsCompleted) { if (human.Told is { } t) told.Add(t); loud.Add(human.Loudness); await Task.Delay(10); }
            Expect(await saying == "", "something is left to say");
            var runs = Runs(player.Heard);
            Same(new[] { 3000, 5000 }, runs.Select(r => r.Level), "heard");
            Expect(runs.All(r => r.To - r.From == Rate * 4 / 10), "a sentence has a hole or lost sound: " + string.Join(", ", runs));
            var late = Stopwatch.GetElapsedTime(firsts[0], player.First).TotalMilliseconds;
            Expect(late < 200, $"heard {late:0} ms after its first sound was there");
            var pause = (runs[1].From - runs[0].To) * 1000 / Rate;
            Expect(pause is > 250 and < 400, $"{pause} ms between two sentences");
            Expect((player.Heard.Count - runs[1].To) * 1000 / Rate < 150, "silence at the end");
            Expect(told.Count > 10 && told[0] < 0.1 && told[^1] > 0.9 && told.Zip(told.Skip(1)).All(p => p.Second >= p.First), "the place in the text: " + string.Join(" ", told.Select(t => t.ToString("0.00"))));
            Expect(loud[0] == 0 && loud.Max() > 0.9 && loud.Count(l => l > 0.4) is var n && n > 20 && human.Loudness == 0, "the orb does not hear it: " + string.Join(" ", loud.Select(l => l.ToString("0.0"))));
        });

        await on.Story("the human voice while the graphics card is busy: it begins later and not in pieces", async () =>
        {
            using var program = new Stand { Does = async (_, a) => { await a.Sound(80, 0); await Task.Delay(800); await a.Sound(300, 3000); await Task.Delay(500); await a.Sound(1000, 3000); await a.Line("[DONE]"); } };
            var (rest, _, heard, _) = await Say(program, "One is here.");
            Expect(rest == "" && heard is [{ } one] && one.To - one.From == Rate * 13 / 10, $"left “{rest}”, heard {string.Join(", ", heard)}");
        });

        await on.Story("the human voice is cut: silent at once, the program stops too, and the next answer is heard", async () =>
        {
            using var program = new Stand();
            program.Does = async (words, a) => { if (words.StartsWith("Two")) { await a.Say(5000); return; } while (true) { await a.Sound(100, 3000); await Task.Delay(50); } };
            var players = new List<Silent>();
            using var human = await Warm(program, () => { var p = new Silent(); players.Add(p); return p; });
            using var cut = new CancellationTokenSource();
            var saying = human.Say("One goes on.", cut.Token);
            await Until(() => players is [{ First: > 0 }], "a sound");
            await Task.Delay(50);
            var clock = Stopwatch.StartNew();
            cut.Cancel();
            try { await saying; throw new Unexpected("it was not cut"); } catch (OperationCanceledException) { }
            Expect(clock.ElapsedMilliseconds < 100 && players[0].Gone && human.Loudness == 0, $"silent after {clock.ElapsedMilliseconds} ms, gone {players[0].Gone}, loudness {human.Loudness}");
            await Until(() => program.Left == 1, "the program to stop");
            Expect(clock.ElapsedMilliseconds < 1000, $"the program went on for {clock.ElapsedMilliseconds} ms");
            Expect(human.Ready && await human.Say("Two is here.", default) == "", "the next one is not spoken");
            Same(new[] { 5000 }, Runs(players[1].Heard).Select(r => r.Level), "heard next");
        });

        // Where the old answer is when the owner stops it. The next question follows at once, as people do.
        foreach (var stage in new[] { "the AI thinks", "the AI writes", "the voice is being made", "it speaks" })
            await on.Story($"stopped while {stage}: silent at once, nothing of it comes later, and the next question is asked once and answered once", async () =>
            {
                var silent = new List<double>();
                foreach (var (word, openMic) in new[] { ("stop", false), ("stop", true), ("wait", true), ("cancel", true), ("enough", true), ("hold on", true), ("enough", false), ("hold on", false), ("Onyx, stop", true) })
                {
                    using var program = new Stand();
                    program.Does = async (words, a) => { if (stage == "the voice is being made" && words.StartsWith("One")) await Task.Delay(700); await a.Say(Level(words), 600); };
                    var players = new List<Silent>();
                    using var human = await Warm(program, () => { var p = new Silent(); lock (players) players.Add(p); return p; });
                    var brain = new ScriptedBrain(async t =>
                    {
                        if (t.Request.Contains("next")) return "say \"Three is here.\"\ndone";
                        if (stage == "the AI thinks") await Task.Delay(700);
                        return "say \"One is here. Two is here.\"\ndone";
                    });
                    // Long enough to be stopped in the middle of the line.
                    if (stage == "the AI writes") for (var i = 0; i < 4; i++) brain.Quick(i).LetterMs = 25;
                    var settings = new Settings();
                    using var rig = await Rig.Start(Notepad(), brain, settings);
                    Voice voice = null!;
                    await rig.Do(e => { e.WillSay += human.Soon; voice = new Voice(e, settings, new WindowsSpeaker { Human = human, On = true, Out = _ => true }, () => false, _ => { }); });
                    long Sound(int level) { lock (players) return players.Select(p => p.Heard.Contains((short)level) ? p.Last : 0L).DefaultIfEmpty(0).Max(); }
                    await rig.Hear("what is the first thing");
                    switch (stage)
                    {
                        case "the AI thinks": await rig.Until(_ => brain.Turns.Count == 1, "the AI to be asked"); await Task.Delay(100); break;
                        case "the AI writes": await rig.Until(_ => brain.Turns.Count == 1, "the AI to be asked"); await Task.Delay(350); break;
                        case "the voice is being made": await Until(() => { lock (program.Asked) return program.Asked.Count > 0; }, "the voice to be asked"); await Task.Delay(150); break;
                        default: await Until(() => { lock (players) return players.Any(p => p.First > 0); }, "a sound"); await Task.Delay(100); break;
                    }
                    var cut = Stopwatch.GetTimestamp();
                    // As OpenMic does it: the voice falls silent with the first reading, and the words follow.
                    await rig.Do(e => { voice.Cut("the owner's words"); e.Heard(word, openMic: openMic); });
                    await rig.Hear("what is the next thing");
                    await rig.Idle();
                    await Until(() => Sound(7000) > 0, $"“{word}”: the next answer");
                    // Longer than whatever was on its way could need.
                    await Task.Delay(1500);
                    List<(int Level, int From, int To)> runs; lock (players) runs = players.SelectMany(p => Runs(p.Heard)).ToList();
                    var old = players.Where(p => p.Heard.Contains(3000) || p.Heard.Contains(5000)).Select(p => p.Last).DefaultIfEmpty(0).Max();
                    if (stage == "it speaks") silent.Add(Math.Max(0, (old - cut) * 1000.0 / Stopwatch.Frequency)); else Expect(old == 0, $"“{word}”: the old answer was heard");
                    Expect(runs.All(r => r.Level != 5000), $"“{word}”: it went on with its second sentence");
                    Expect(runs.Count(r => r.Level == 7000) == 1, $"“{word}”: the next answer was heard {runs.Count(r => r.Level == 7000)} times");
                    // Every session counts: the next question may get another one while the stopped job is still on its way out.
                    Same(new[] { "what is the first thing", "what is the next thing" }, Enumerable.Range(0, Pool.Quick).SelectMany(n => brain.Quick(n).Turns).Select(t => t.Request), $"“{word}”: asked");
                    await rig.Do(_ => voice.Dispose());
                }
                Expect(silent.All(ms => ms <= 90), "silent after " + string.Join(", ", silent.Select(ms => $"{ms:0} ms")));
            });

        await on.Story("the human voice does not come: nothing was heard, and another voice gets the whole text in time", async () =>
        {
            foreach (var (name, does) in new (string, Func<Stand.Answer, Task>)[]
            {
                ("no answer", _ => Task.Delay(5000)), ("an error", a => { a.Status(500); return Task.CompletedTask; }), ("an error in the sound", async a => { await a.Sound(80, 0); await a.Line("""{"type":"error","error":{"message":"x"}}"""); }),
                ("only silence", async a => { await a.Sound(900, 0); await a.Line("[DONE]"); }), ("silence that goes on", async a => { while (true) { await a.Sound(100, 0); await Task.Delay(50); } }), ("it breaks off", a => a.Sound(200, 0)),
            })
            {
                using var program = new Stand { Does = (_, a) => does(a) };
                var (rest, seconds, heard, _) = await Say(program, Three);
                Expect(rest == Three && heard.Count == 0, $"{name}: left “{rest}”, heard {heard.Count}");
                Expect(seconds < 1.8, $"{name}: after {seconds:0.0} s");
                Expect(program.Asked.Count == 1, $"{name}: asked for {program.Asked.Count}");
            }
        });

        await on.Story("while a picture is painted another voice has the whole text at once, and after it the human voice speaks again", async () =>
        {
            using var program = new Stand();
            using var human = await Warm(program, () => new Silent());
            using var fake = new FakePainter { Hangs = true };
            using var painter = fake.Client();
            using var enough = new CancellationTokenSource();
            var picture = painter.Paint("a cat", 64, 48, null, enough.Token);
            await Until(() => fake.Asked.Count > 0, "the painter to be asked");
            var clock = Stopwatch.StartNew();
            var rest = await human.Say(Three, default);
            Expect(rest == Three && program.Asked.Count == 0 && clock.ElapsedMilliseconds < 200, $"while painting: left “{rest}”, asked for {program.Asked.Count}, after {clock.ElapsedMilliseconds} ms");
            enough.Cancel();
            try { await picture; } catch (OperationCanceledException) { }
            rest = await human.Say(Three, default);
            Expect(rest == "" && program.Asked.Count == 3, $"after the picture: left “{rest}”, asked for {program.Asked.Count}");
        });

        await on.Story("the human voice breaks off in the middle: no sentence is heard twice or left out, and a lost sound card counts too", async () =>
        {
            using var before = new Stand { Does = (words, a) => words.StartsWith("Two") ? a.Sound(200, 0) : a.Say(Level(words)) };
            var (rest, _, heard, _) = await Say(before, Three);
            Expect(rest == "Two is here. Three is here.", $"broken before its sound: left “{rest}”");
            Same(new[] { 3000 }, heard.Select(r => r.Level), "broken before its sound");

            // Its sound waits behind the first sentence, so nobody has heard it.
            using var waiting = new Stand { Does = (words, a) => a.Say(Level(words), whole: !words.StartsWith("Two")) };
            (rest, _, heard, _) = await Say(waiting, Three);
            Expect(rest == "Two is here. Three is here.", $"broken while it waits: left “{rest}”");
            Same(new[] { 3000 }, heard.Select(r => r.Level), "broken while it waits");

            using var within = new Stand { Does = async (words, a) => { await a.Say(Level(words), whole: !words.StartsWith("Two")); if (words.StartsWith("Two")) await Task.Delay(1100); } };
            (rest, _, heard, _) = await Say(within, Three);
            Expect(rest == "Three is here.", $"broken within its sound: left “{rest}”");
            Same(new[] { 3000, 5000 }, heard.Select(r => r.Level), "broken within its sound");

            using var good = new Stand { Does = (words, a) => a.Say(Level(words)) };
            (rest, _, heard, _) = await Say(good, Three, lostAfter: Rate * 9 / 10);
            Expect(rest == "Three is here.", $"the sound card went in the second one: left “{rest}”");
            Same(new[] { 3000, 5000 }, heard.Select(r => r.Level), "until the sound card went");
            var log = File.ReadAllText(AppLog.FilePath);
            Expect(log.Contains("the human voice failed after") && !log.Contains("is here"), "the log does not say that it failed, or it holds what was said");
        });

        await on.Story("one answer, one voice: another one speaks while the human voice gets warm, and after it breaks only what is left, never at the same time", async () =>
        {
            if (!new WindowsSpeaker().Speaks("en")) return;
            using var program = new Stand { Does = (words, a) => a.Say(Level(words)) };
            var warm = new TaskCompletionSource();
            program.Warms = () => warm.Task;
            var players = new List<Silent>();
            var others = new List<byte[]>();
            var both = false;
            using var human = new HumanVoice(program.At, () => { var p = new Silent(); players.Add(p); return p; });
            var speaker = new WindowsSpeaker { Human = human, Out = wav => { both |= players.Any(p => !p.Gone); others.Add(wav); return true; } };
            async Task Other(string words, string when)
            {
                Expect(others.Count == 1, $"{when}: the other voice spoke {others.Count} times");
                var (want, got) = (WindowsSpeaker.Seconds(await WindowsSpeaker.Make(words, "en", default)), WindowsSpeaker.Seconds(others[0]));
                Expect(Math.Abs(want - got) < 0.05, $"{when}: it spoke for {got:0.00} s, and “{words}” takes {want:0.00} s");
                others.Clear();
            }
            human.Use(HumanVoice.Default);
            var answer = speaker.Say("One is here. Two is here.", "en", default);
            await Task.Delay(300);
            // Ready in the middle of the answer.
            warm.SetResult();
            await Until(() => human.Ready, "the human voice to be ready");
            await answer;
            Expect(program.Asked.Count == 0 && players.Count == 0, "the human voice joined in");
            await Other("One is here. Two is here.", "while it gets warm");

            program.Does = (words, a) => words.StartsWith("Two") ? a.Sound(200, 0) : a.Say(Level(words));
            var again = new TaskCompletionSource();
            program.Warms = () => again.Task;
            var told = new List<double>();
            answer = speaker.Say(Three, "en", default);
            while (!answer.IsCompleted) { if (speaker.Told is { } t) told.Add(t); await Task.Delay(10); }
            await answer;
            await Other("Two is here. Three is here.", "after it broke");
            Same(new[] { 3000 }, Runs(players[0].Heard).Select(r => r.Level), "the human voice said");
            Expect(told[^1] > 0.9 && told.Zip(told.Skip(1)).All(p => p.Second >= p.First - 0.001), "the words go back: " + string.Join(" ", told.Select(t => t.ToString("0.00"))));
            Expect(!human.Ready, "it counts as ready though it broke");

            program.Does = (words, a) => a.Say(Level(words));
            again.SetResult();
            await Until(() => human.Ready, "the human voice to come back");
            await speaker.Say(Three, "en", default);
            Expect(others.Count == 0 && !both, others.Count > 0 ? "the other voice spoke though the human one is back" : "two voices at once");
            Same(new[] { 3000, 5000, 7000 }, Runs(players[1].Heard).Select(r => r.Level), "after it came back");
        });

        await on.Story("the natural voice is in memory while the human one cannot speak or a picture is painted, and not for long after that", async () =>
        {
            using var program = new Stand();
            var warm = new TaskCompletionSource();
            program.Warms = () => warm.Task;
            using var human = new HumanVoice(program.At, () => new Silent());
            var speaker = new WindowsSpeaker { Human = human, KeepMs = 300, Out = _ => true };
            speaker.Settle();
            Expect(speaker.Natural is null, "it is read though the owner does not want to hear Onyx");
            speaker.On = true;
            human.Changed += speaker.Settle; Painter.Changed += speaker.Settle;
            try
            {
                human.Use(HumanVoice.Default); speaker.Settle();
                await Task.Delay(500);
                Expect(speaker.Natural is not null, "it is not there while the human voice gets warm");
                warm.SetResult();
                await Until(() => speaker.Natural is null, "it to go once the human voice is ready");
                Expect(human.Ready, "it went before the human voice was ready");

                using var fake = new FakePainter { Hangs = true };
                using (var client = fake.Client(1))
                {
                    var paint = client.Paint("a fox", 64, 48, null, default);
                    Expect(speaker.Natural is not null, "it is not read when a picture begins");
                    await Task.Delay(500);
                    Expect(speaker.Natural is not null, "it went while a picture is painted");
                    try { await paint; } catch (OperationCanceledException) { }
                }
                await Until(() => speaker.Natural is null, "it to go after the picture");

                speaker.Soon();
                Expect(speaker.Natural is not null, "it is not read ahead of a picture");
                await Until(() => speaker.Natural is null, "it to go when no picture comes");

                // Silence for so long that the other voice may have to go on.
                var end = new TaskCompletionSource();
                program.Does = async (_, a) => { await end.Task; await a.Say(3000); };
                var said = speaker.Say("One is here.", "en", default);
                var gaveUp = Task.Delay(HumanVoice.Patience);
                await Until(() => speaker.Natural is not null, "it to be read when the human voice is late");
                Expect(!gaveUp.IsCompleted, "it is only read once the human voice gave up");
                end.SetResult();
                await said;
                await Until(() => speaker.Natural is null, "it to go when the human voice went on");
                speaker.Soon(); speaker.On = false; speaker.Settle();
                await Until(() => speaker.Natural is null, "it to go when the owner wants silence");
            }
            finally { Painter.Changed -= speaker.Settle; }
        });

        await on.Story("the voice in the settings: the warm woman unless the owner chose, kept, and only those that are on this PC", async () =>
        {
            Settings File(string json) { Directory.CreateDirectory(Settings.Folder); System.IO.File.WriteAllText(Path.Combine(Settings.Folder, "settings.json"), json); return Settings.Load(); }
            Expect(new Settings().Voice == "warm-woman", "a new owner gets " + new Settings().Voice);
            var old = File("""{"theme":"light","speak":true,"words":["Maiz"]}""");
            Expect(old is { Voice: "warm-woman", Theme: "light" } && old.Words is ["Maiz"], "an older file: " + old.Voice);
            foreach (var (written, want) in new[] { ("emma", "emma"), ("calm-man", "calm-man"), ("butler", "butler"), ("bright-woman", "warm-woman"), ("../x", "warm-woman") })
                Expect(File($$"""{"voice":"{{written}}"}""").Voice == want, $"“{written}” became “{Settings.Load().Voice}”");
            new Settings { Voice = "calm-man" }.Save();
            Expect(Settings.Load().Voice == "calm-man", "the choice was not kept");

            var tools = HumanVoice.Tools;
            HumanVoice.Tools = Path.Combine(folder, "tools");
            try
            {
                string Offered() => string.Join(" ", HumanVoice.Voices.Where(v => HumanVoice.Offered(v.Id)).Select(v => v.Id));
                Expect(Offered() == "butler emma", "without the files: " + Offered());
                using var none = new HumanVoice();
                none.Use(HumanVoice.Default);
                await Task.Delay(200);
                Expect(!none.Ready && await none.Say("One is here.", default) == "One is here.", "it speaks without its files");
                none.Use(HumanVoice.Butler);
                await Task.Delay(200);
                Expect(!none.Ready && await none.Say("One is here.", default) == "One is here." && HumanVoice.IsMan(HumanVoice.Butler), "without his sample the butler is not left to the British man");
                foreach (var file in new[] { "audio-cpp/audiocpp_server.exe", "models/qwen-tts/qwen3-tts-12hz-1.7b-base-q8_0_v2.gguf", "voices/calm-man.wav" })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(HumanVoice.Tools, file))!);
                    System.IO.File.WriteAllText(Path.Combine(HumanVoice.Tools, file), "");
                }
                Expect(Offered() == "calm-man butler emma", "with the files of one: " + Offered());
            }
            finally { HumanVoice.Tools = tools; }

            // The one that is chosen is the one that is asked for, and Emma asks for none.
            using var program = new Stand();
            using var human = await Warm(program, () => new Silent(), "calm-man");
            await human.Say("One is here.", default);
            human.Use(HumanVoice.Default);
            await Until(() => human.Ready, "the other voice");
            await human.Say("Two is here.", default);
            human.Use(HumanVoice.Emma);
            Expect(!human.Ready && await human.Say("Three is here.", default) == "Three is here.", "it speaks for Emma");
            Same(new[] { ("One is here.", "calm-man"), ("Two is here.", "warm-woman") }, program.Asked, "asked for");
            // With the words of another sample the voice stumbles.
            Expect(program.Held == HumanVoice.Said("warm-woman") && program.Held.Contains("the cat", StringComparison.Ordinal), "the woman's sample: " + program.Held);
            human.Use(HumanVoice.Butler);
            await Until(() => human.Ready, "the butler");
            await human.Say("Four is here.", default);
            Expect(program.Asked[^1] == ("Four is here.", "butler") && program.Held.StartsWith("Good evening.", StringComparison.Ordinal), "the butler's sample: " + program.Held);
        });

        await on.Story("the voice program ends with Onyx, also when Onyx is killed", async () =>
        {
            using var owner = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--owner") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            var id = int.Parse((await owner.StandardOutput.ReadLineAsync())!, System.Globalization.CultureInfo.InvariantCulture);
            using var its = Process.GetProcessById(id);
            Expect(!its.HasExited, "it did not start");
            owner.Kill();
            var ended = its.WaitForExit(2000);
            if (!ended) its.Kill();
            Expect(ended, "it goes on without its owner");
        });

        await on.Story("Onyx and Mega: both voices are warmed, his after hers, and each text is said in its own", async () =>
        {
            using var program = new Stand { Does = (words, a) => a.Say(Level(words)) };
            using var human = new HumanVoice(program.At, () => new Silent());
            human.Use(HumanVoice.Default, HumanVoice.Man);
            await Until(() => program.Warmed.Count == 2 && human.Ready, "both voices");
            Same(new[] { "warm-woman", "calm-man" }, program.Warmed, "warmed");
            await Until(() => human.Say("One is here.", default, HumanVoice.Man).Result == "", "Mega's voice");
            Expect(await human.Say("Two is here.", default) == "", "Onyx has no voice");
            Same(new[] { ("One is here.", "calm-man"), ("Two is here.", "warm-woman") }, program.Asked, "asked for");
            // With Emma the program is off, and the graphics card is free.
            human.Use(HumanVoice.Emma, HumanVoice.Man);
            Expect(await human.Say("Two is here.", default, HumanVoice.Man) == "Two is here.", "the program runs for Mega alone");
        });

        await on.Story("the sound of the next line is made while this one is heard, after its sound is complete, and is heard at once", async () =>
        {
            // A program that takes 1.2 s to begin.
            var began = new List<(string Words, long At)>();
            var done = new List<long>();
            using var program = new Stand { Does = async (words, a) => { lock (began) began.Add((words, Stopwatch.GetTimestamp())); await Task.Delay(1200); await a.Say(Level(words), 2000); lock (began) done.Add(Stopwatch.GetTimestamp()); } };
            var players = new List<Silent>();
            using var human = new HumanVoice(program.At, () => { var p = new Silent(); players.Add(p); return p; });
            human.Use(HumanVoice.Default, HumanVoice.Man);
            await Until(() => program.Warmed.Count == 2 && human.Ready, "both voices");
            await Task.Delay(300);
            // Told of it before the present one began, and that must not cost it.
            human.Ahead("Two is here.", HumanVoice.Man);
            Expect(await human.Say("One is here.", default) == "", "the first");
            var asked = Stopwatch.GetTimestamp();
            Expect(await human.Say("Two is here.", default, HumanVoice.Man) == "", "the second");
            var gap = Stopwatch.GetElapsedTime(asked, players[1].First).TotalMilliseconds;
            Expect(gap < 300, $"the next line was heard {gap:0} ms after this one");
            Expect(program.Asked.Count(a => a.Words == "Two is here.") is 1 or 2 && began[^1].At >= done[0], "two texts were made at the same time");
            Same(new[] { 5000 }, Runs(players[1].Heard).Select(r => r.Level), "heard");
        });

        await on.Story("a line that was made ahead and is not said is never heard, and its making ends", async () =>
        {
            using var program = new Stand();
            program.Does = async (words, a) => { if (words.StartsWith("Two")) while (true) { await a.Sound(100, 5000); await Task.Delay(50); } await a.Say(Level(words)); };
            var players = new List<Silent>();
            using var human = await Warm(program, () => { var p = new Silent(); players.Add(p); return p; });
            human.Ahead("Two is here.", null);
            await Until(() => program.Asked.Count == 1, "the line ahead");
            human.Ahead("", null);
            await Until(() => program.Left == 1, "the program to stop");
            Expect(await human.Say("Three is here.", default) == "", "the next one is not spoken");
            Same(new[] { 7000 }, Runs(players[0].Heard).Select(r => r.Level), "heard");
        });

        await on.Story("the first sentence of an answer that is still written is made already, and heard as soon as the answer is said", async () =>
        {
            // A program that takes 0.6 s to begin.
            using var program = new Stand { Does = async (words, a) => { await Task.Delay(600); await a.Say(Level(words)); } };
            var players = new List<Silent>();
            using var human = await Warm(program, () => { var p = new Silent(); players.Add(p); return p; });
            async Task<double> First(string words) { var at = Stopwatch.GetTimestamp(); Expect(await human.Say(words, default) == "", "not all was said"); return Stopwatch.GetElapsedTime(at, players[^1].First).TotalMilliseconds; }
            var without = await First("One is here. Two is here.");
            human.Soon("One is here."); human.Soon("One is here.");
            await Task.Delay(1000);
            Expect(players.Count == 2 && players[1].First == 0, "it was heard before the answer, or the device is not open");
            var with = await First("One is here. Two is here.");
            Expect(without > 600 && with < 250, $"first sound after {with:0} ms, {without:0} without");
            Same(new[] { 3000, 5000 }, Runs(players[1].Heard).Select(r => r.Level), "heard");
            Same(new[] { "One is here.", "Two is here.", "One is here.", "Two is here." }, program.Asked.Select(a => a.Words), "asked for");
            // It is used once, and the next answer is made anew.
            Expect(await First("One is here.") > 600, "an old sound was heard again");
        });

        await on.Story("the sound device is open before the answer is there, for one answer, and closed when none comes", async () =>
        {
            using var program = new Stand { Does = (words, a) => a.Say(Level(words)) };
            var players = new List<Silent>(); var broken = false;
            using var human = new HumanVoice(program.At, () => { if (broken) { broken = false; throw new IOException("no device"); } var p = new Silent(); lock (players) players.Add(p); return p; }) { WaitMs = 400 };
            human.Use(HumanVoice.Default);
            await Until(() => human.Ready, "the voice");
            int Count() { lock (players) return players.Count; }
            human.Soon(""); human.Soon("");
            await Until(() => Count() == 1, "the device");
            Expect(await human.Say("One is here.", default) == "" && Count() == 1 && players[0].First != 0, "the answer took another device");
            Expect(await human.Say("Two is here.", default) == "" && Count() == 2, "a device was used twice");
            human.Soon("");
            await Until(() => Count() == 3 && players[2].Gone, "the device to be closed");
            Expect(players[2].First == 0 && players[2].Heard.Count == 0, "something was heard");
            // It went away while it was opened, and now there is another one.
            broken = true; human.Soon("");
            await Until(() => !broken, "the lost device");
            Expect(await human.Say("One is here.", default) == "" && Count() == 4 && players[3].First != 0, "no answer after a lost device");
        });

        await on.Story("a sentence that was made ahead of another answer, in another voice, or failed is never heard, and the answer is whole", async () =>
        {
            var fails = false;
            using var program = new Stand();
            program.Does = async (words, a) =>
            {
                if (words.StartsWith("Three")) while (true) { await a.Sound(100, 7000); await Task.Delay(50); }
                if (fails) { fails = false; a.Status(500); return; }
                await a.Say(Level(words));
            };
            var players = new List<Silent>();
            using var human = new HumanVoice(program.At, () => { var p = new Silent(); players.Add(p); return p; });
            human.Use(HumanVoice.Default, HumanVoice.Man);
            await Until(() => program.Warmed.Count == 2 && human.Ready, "both voices");
            human.Soon("Three is here.");
            await Until(() => program.Asked.Count == 1, "the sentence ahead");
            Expect(await human.Say("One is here.", default) == "", "the answer");
            await Until(() => program.Left == 1, "the program to stop");
            human.Soon("Two is here.");
            await Until(() => program.Asked.Count == 3, "the second one");
            Expect(await human.Say("Two is here.", default, HumanVoice.Man) == "" && program.Asked[^1] == ("Two is here.", "calm-man"), "Mega's words in Onyx's voice");
            fails = true;
            human.Soon("Two is here.");
            await Until(() => !fails, "the failure");
            Expect(await human.Say("Two is here. One is here.", default) == "", "after the failure");
            Same(new[] { "3000", "5000", "5000 3000" }, players.Select(p => string.Join(' ', Runs(p.Heard).Select(r => r.Level))), "heard");
        });

        await on.Story("Mega never ends in a woman's voice: another man goes on, else the name is said first", async () =>
        {
            static (string?, bool) Of(bool man, params string[] all) => WindowsSpeaker.Other(all, v => v[0] == 'm', man);
            Expect(Of(true, "w1", "w2", "m1") == ("m1", false) && Of(true, "w1", "w2") == ("w1", true) && Of(true, "m1") == ("m1", true) && Of(true, "m1", "m2") == ("m2", false) && Of(false, "m1", "w1") == ("w1", false) && Of(true) == (null, true), "the wrong voice of Windows");
            Expect(new Settings { Voice = "calm-man" }.Second == "warm-woman" && new Settings().Second == "calm-man" && new Settings { MegaVoice = "emma" }.Second == "emma" && new Settings { Voice = "emma" }.Second == "calm-man", "both have the same voice");
            Directory.CreateDirectory(Settings.Folder);
            await File.WriteAllTextAsync(Path.Combine(Settings.Folder, "settings.json"), """{"megaVoice":"../x"}""");
            Expect(Settings.Load().MegaVoice == "calm-man", "a voice that does not exist: " + Settings.Load().MegaVoice);
            new Settings { MegaVoice = "emma" }.Save();
            Expect(Settings.Load().MegaVoice == "emma", "the choice was not kept");
            if (Environment.GetEnvironmentVariable("ONYX_VOICE") is not { Length: > 0 } files) return;
            // The pitch tells: a man's voice swings 75 to 155 times a second, a woman's 160 to 300.
            using var natural = new NaturalVoice(files);
            await natural.Loaded;
            var sounds = natural.Sentences("I would wait until the price is lower than now.")[0];
            double Pitch(byte[] wav)
            {
                var (rate, all) = (BitConverter.ToInt32(wav, 24), MemoryMarshal.Cast<byte, short>(wav.AsSpan(44)).ToArray());
                var found = new List<double>();
                for (var at = 0; at + rate / 10 < all.Length; at += rate / 20)
                {
                    var part = all.AsSpan(at, rate / 10).ToArray().Select(s => s / 32768.0).ToArray();
                    if (part.Sum(s => s * s) / part.Length < 0.002) continue;
                    var (best, lag) = (0.0, 0);
                    for (var l = rate / 320; l <= rate / 65; l++) { double sum = 0; for (var i = 0; i + rate / 65 < part.Length; i++) sum += part[i] * part[i + l]; if (sum > best) (best, lag) = (sum, l); }
                    if (lag > 0) found.Add((double)rate / lag);
                }
                found.Sort();
                return found[found.Count / 2];
            }
            var (hers, his) = (Pitch(natural.Make(sounds)), Pitch(natural.Make(sounds, man: true)));
            Console.WriteLine($"natural voices: hers {hers:0} Hz, his {his:0} Hz");
            Expect(his is > 70 and < 155 && hers > his * 1.3, $"hers {hers:0} Hz, his {his:0} Hz");
        });

        // The real program and the real sound device, which gets silence. The variable names a file with a text on each line, and what was heard is
        // written beside it as a WAV for each.
        if (Environment.GetEnvironmentVariable("ONYX_HUMAN") is { Length: > 0 } lines)
            foreach (var voice in (Environment.GetEnvironmentVariable("ONYX_HUMAN_VOICE") ?? HumanVoice.Default).Split(','))
                await on.Story($"the real human voice says each line in time and without a hole: {voice}", async () =>
                {
                    var player = new Muted();
                    using var human = new HumanVoice(player: () => player = new());
                    var clock = Stopwatch.StartNew();
                    human.Use(voice);
                    await Until(() => human.Ready, "the real program", 60);
                    Console.WriteLine($"{voice}: ready after {clock.ElapsedMilliseconds} ms");
                    var (n, wrong) = (0, new List<string>());
                    foreach (var line in await File.ReadAllLinesAsync(lines))
                    {
                        // As when the AI needs so many milliseconds to write the rest of the answer.
                        if (int.TryParse(Environment.GetEnvironmentVariable("ONYX_HUMAN_SOON"), out var soon)) { human.Soon(HumanVoice.Sentences(line)[0]); await Task.Delay(soon); }
                        var asked = Stopwatch.GetTimestamp();
                        var left = await human.Say(line, default);
                        var all = Stopwatch.GetElapsedTime(asked).TotalSeconds;
                        var heard = player.Heard.SkipWhile(s => Math.Abs((int)s) <= 327).ToArray();
                        var first = player.First == 0 ? -1 : Stopwatch.GetElapsedTime(asked, player.First).TotalMilliseconds;
                        // Between two sentences there are 200 ms of nothing. The silence of the model itself is never nothing for so long.
                        var holes = string.Concat(heard.Select(s => s == 0 ? '0' : '1')).Split('1').Select(z => z.Length * 1000 / Rate).Where(ms => ms > 15 && ms is < 200 or > 210).ToList();
                        Console.WriteLine($"{voice} {++n}: first sound {first:0} ms, holes [{string.Join(' ', holes)}] ms, {heard.Length / (double)Rate:0.0} s of speech in {all:0.0} s{(left.Length > 0 ? ", LEFT: " + left : "")}");
                        using (var to = new WaveFileWriter($"{Path.ChangeExtension(lines, null)}-{voice}-{n}.wav", new WaveFormat(Rate, 16, 1))) to.Write(MemoryMarshal.AsBytes<short>(heard));
                        if (left.Length > 0 || first < 0 || first > HumanVoice.Patience.TotalMilliseconds || holes.Count > 0) wrong.Add(n.ToString());
                        if (!human.Ready) await Until(() => human.Ready, "it to come back", 60);
                    }
                    Expect(wrong.Count == 0, "late, broken or with a hole: " + string.Join(", ", wrong));
                });
    }
}
