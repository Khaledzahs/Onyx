using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;
using NAudio.Wave;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// The real Onyx and Mega on the owner's login, and the real voice program into a player that has no device. Alone, never part of "all": a talk is
/// five turns of the quick AI and four of Mega. DUO_TALK is what the owner says, DUO_CUT what they say into the third line, DUO_ASK questions to
/// Mega with "|" between them, DUO_MINUTES a long talk with that limit. What was heard is written into DUO_OUT, a WAV for each line.
/// </summary>
internal sealed class DuoReal : ICheck
{
    public string Name => "duo-real";
    public bool Alone => true;

    /// <summary>Only a clock around a session: when it was asked, and when its answer was whole.</summary>
    private sealed class Timed(IBrain real, string who, Action<string> log) : IBrain
    {
        public int Turns;
        public async IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
        {
            var (clock, n) = (Stopwatch.StartNew(), ++Turns);
            await foreach (var line in real.Lines(turn, picture, token)) yield return line;
            log($"{who} turn {n}: {clock.ElapsedMilliseconds} ms");
        }
        public void Warm() => real.Warm();
        public void Stop() => real.Stop();
        public void Renew() => real.Renew();
        public (long In, long Out) Tokens => real.Tokens;
        public double Dollars => real.Dollars;
    }

    public async Task Run(Headless on, string folder)
    {
        var place = Environment.GetEnvironmentVariable("DUO_OUT") ?? folder;
        Directory.CreateDirectory(place);
        if (Environment.GetEnvironmentVariable("DUO_SWITCH") is { Length: > 0 } order)
        {
            await on.Story("how long each voice takes to its first sound, after itself and after the other", async () =>
            {
                VoiceChecks.Silent player = null!;
                using var human = new HumanVoice(player: () => player = new());
                human.Use(HumanVoice.Default, HumanVoice.Man);
                await Task.Delay(500);
                for (var clock = Stopwatch.StartNew(); !(human.Ready && Both()); await Task.Delay(50)) Expect(clock.Elapsed.TotalSeconds < 90, "the voice program does not come");
                HumanVoice.Patience = HumanVoice.Patient = TimeSpan.FromSeconds(10);
                foreach (var who in order)
                {
                    var asked = Stopwatch.GetTimestamp();
                    var left = await human.Say("I would wait until the price is lower than now.", default, who == 'm' ? HumanVoice.Man : null);
                    Console.WriteLine($"  {who}: first sound after {Stopwatch.GetElapsedTime(asked, player.First).TotalMilliseconds:0} ms{(left.Length > 0 ? ", FAILED" : "")}");
                }
            });
            return;
        }
        await on.Story("a real talk, or real questions to Mega, with the real voices and no gap over a second", async () =>
        {
            var brain = Path.Combine(folder, "brain");
            Directory.CreateDirectory(brain);
            var minutes = int.Parse(Environment.GetEnvironmentVariable("DUO_MINUTES") ?? "0");
            var (settings, made, players, texts) = (new Settings { TalkMinutes = minutes }, new List<Timed>(), new List<VoiceChecks.Silent>(), new List<(string Who, string Text)>());
            void Log(string s) => Console.WriteLine($"  {DateTime.Now:HH:mm:ss.fff} {s}");
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")), new ScriptedBrain(_ => "done"), settings);
            using var human = new HumanVoice(player: () => { var p = new VoiceChecks.Silent(); lock (players) players.Add(p); return p; });
            var other = 0;
            var speaker = new WindowsSpeaker { Human = human, On = true, Out = _ => { other++; return true; } };
            var clock = Stopwatch.StartNew();
            human.Use(settings.Voice, settings.Second);
            for (; !(human.Ready && Both()); await Task.Delay(50)) Expect(clock.Elapsed.TotalSeconds < 90, "the voice program does not come");
            Log($"both voices ready after {clock.ElapsedMilliseconds} ms");
            Voice voice = null!;
            await rig.Do(e =>
            {
                // The short trial has eight lines and the point, DUO_MINUTES a whole talk.
                if (minutes == 0) e.TalkLines = 8;
                e.MakeTalker = mega =>
                {
                    var words = Duo.Instructions(mega, settings.Wit);
                    var t = new Timed(mega ? new ClaudeSession(Core.Mega.Model, true, brain, instructions: words) : new ModelChoice(ModelKind.Claude).Talker(brain, words, null), Duo.Name(mega), Log);
                    made.Add(t);
                    return t;
                };
                voice = new Voice(e, settings, speaker, () => false, now => { if (now.Now) Log("speaks"); });
            });
            var (gaps, cutAt, answered) = (new List<double>(), 0L, 0.0);
            // The human voice speaks English. Arabic is for the voice of Windows, when there is one.
            var arabic = ((Environment.GetEnvironmentVariable("DUO_TALK") ?? "") + Environment.GetEnvironmentVariable("DUO_ASK")).Any(c => c is >= '\u0600' and <= '\u06FF');
            Log($"Windows speaks Arabic: {speaker.Speaks("ar")}");
            async Task Heard(int n) { await rig.Until(_ => { lock (players) return players.Count(p => p.First > 0) >= n; }, "a sound", 60); }
            foreach (var ask in (Environment.GetEnvironmentVariable("DUO_ASK") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int had; lock (players) had = players.Count(p => p.First > 0);
                var asked = Stopwatch.GetTimestamp();
                await rig.Hear(ask);
                if (!arabic) await Heard(had + 1);
                if (!arabic) lock (players) Log($"“{ask}” first sound after {Stopwatch.GetElapsedTime(asked, players.Last(p => p.First > 0).First).TotalMilliseconds:0} ms");
                await rig.Idle();
                if (arabic) Log($"“{ask}” answered after {Stopwatch.GetElapsedTime(asked).TotalMilliseconds:0} ms");
                Log("answer: " + rig.Shown[^1]);
                await rig.Until(_ => !Speaks(voice), "it to be said", 60);
            }
            if (Environment.GetEnvironmentVariable("DUO_TALK") is { Length: > 0 } talk)
            {
                int had; lock (players) had = players.Count;
                var asked = Stopwatch.GetTimestamp();
                await rig.Hear(talk);
                if (Environment.GetEnvironmentVariable("DUO_CUT") is { Length: > 0 } cut)
                {
                    // The word that they talk, two lines, and a second into the third.
                    await Heard(had + 4);
                    await Task.Delay(1000);
                    Log("the owner cuts in: " + cut);
                    cutAt = Stopwatch.GetTimestamp();
                    await rig.Hear(cut, openMic: true);
                }
                if (Environment.GetEnvironmentVariable("DUO_STOP") is { Length: > 0 } stop)
                {
                    await rig.Until(_ => { lock (players) return players.Any(p => p.First > cutAt); }, "the answer to the owner", 30);
                    await rig.Hear(stop, openMic: true);
                }
                await rig.Until(e => !e.TheyTalk, "the talk to end", 280 + 60 * minutes);
                if (await rig.Get(e => e.Talk) is { } t)
                {
                    Log("used: " + t.Used);
                    if (t.File is not null) File.Copy(t.File, Path.Combine(place, "transcript.txt"), true);
                }
                await Task.Delay(300);
                List<VoiceChecks.Silent> all; lock (players) all = players.Skip(had).Where(p => p.First > 0).ToList();
                if (all.Count > 0) Log($"first word after {Stopwatch.GetElapsedTime(asked, all[0].First).TotalMilliseconds:0} ms");
                for (int i = 1; i < all.Count; i++)
                    if (cutAt > all[i - 1].First && cutAt < all[i].First) answered = Stopwatch.GetElapsedTime(cutAt, all[i].First).TotalMilliseconds;
                    else gaps.Add(Stopwatch.GetElapsedTime(all[i - 1].Last, all[i].First).TotalMilliseconds);
                if (cutAt != 0) Log($"the first sound {answered:0} ms after the owner cut in");
                foreach (var said in rig.Shown.Where(s => s.StartsWith("Onyx: ", StringComparison.Ordinal) || s.StartsWith("Mega: ", StringComparison.Ordinal))) Console.WriteLine("  " + said);
                Log("gaps between two texts, ms: " + string.Join(" ", gaps.Select(g => g.ToString("0"))));
                // The first is Onyx's word that they will talk.
                var shown = rig.Shown.Where(s => s.StartsWith("Onyx: ", StringComparison.Ordinal) || s.StartsWith("Mega: ", StringComparison.Ordinal)).Prepend("Onyx: Mega and I will talk it over.").ToList();
                for (int i = 0; i < Math.Min(all.Count, shown.Count); i++) File.WriteAllText(Path.Combine(place, $"line-{i:00}.txt"), shown[i]);
                for (int i = 0; i < all.Count; i++)
                    using (var to = new WaveFileWriter(Path.Combine(place, $"line-{i:00}.wav"), new WaveFormat(24000, 16, 1))) to.Write(MemoryMarshal.AsBytes<short>(all[i].Heard.ToArray()));
            }
            // The console has no Arabic letters.
            File.WriteAllLines(Path.Combine(place, "said.txt"), rig.Shown);
            foreach (var line in File.ReadAllLines(AppLog.FilePath).Where(l => l.Contains("duo", StringComparison.Ordinal) || l.Contains("human voice", StringComparison.Ordinal))) Console.WriteLine("  log: " + line);
            Console.WriteLine($"  turns: {string.Join(", ", made.Select(m => m.Turns))}; texts by another voice: {other}");
            await rig.Do(e => { voice.Dispose(); e.Shutdown(); });
            foreach (var m in made) m.Stop();
            if (arabic) return;
            Expect(other == 0, "another voice had to go on");
            Expect(gaps.All(g => g < 1000) && answered < 4000, "a gap over a second, or four until the owner is answered");
        });
    }

    /// <summary>Both samples were warmed.</summary>
    private static bool Both() => File.Exists(AppLog.FilePath) && File.ReadAllText(AppLog.FilePath).Split("human voice ready").Length > 2;
    private static bool Speaks(Voice voice) => voice.Texts.Count > 0;
}
