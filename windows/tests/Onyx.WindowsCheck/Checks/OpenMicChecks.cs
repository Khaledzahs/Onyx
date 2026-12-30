using System.Diagnostics;
using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// Hands-free from the sound to the step, with made-up sound, a made-up reader and a clock that only the sound moves. No microphone is
/// opened. In the sound every word has a loudness of its own, and the reader knows only the sound it gets, so a word that is cut off or
/// read twice shows.
/// </summary>
internal sealed class OpenMicChecks : ICheck
{
    public string Name => "openmic";

    internal sealed class Room : IDisposable
    {
        private const int Rate = 16000, Piece = Rate / 50;
        public required Rig Rig { get; init; }
        public OpenMic Mic { get; private set; } = null!;
        public Settings Settings { get; } = new() { OpenMic = true };
        public Sounds Around = new(false, false, true);
        public (bool Now, string Last) Speaking = (false, "");
        public Func<bool> Aside = () => false;
        public string? Status;
        public int Restarts, Louds, Reads, Setups;
        /// <summary>What the engine was told of the owner's voice while a request ran.</summary>
        public readonly List<(bool On, bool Words)> Held = new();
        /// <summary>Everything that left hands-free: its states, and what the engine was told of a voice, a request running or not.</summary>
        public readonly List<string> Traces = new();
        public Func<string, Reading> Hears = words => new(words);
        /// <summary>What the sound goes through instead of straight to the reader.</summary>
        public Func<float[], CancellationToken, Task<Reading>>? Through;
        public Func<string?> Trouble = () => null;
        /// <summary>A real reader, for the bench. It takes as long as it takes.</summary>
        public Func<float[], CancellationToken, Task<string>>? Real;
        /// <summary>When the bare name was first heard, in seconds of sound.</summary>
        public double? Called;
        public double Played => played / (double)Rate;
        /// <summary>The most sound that was in memory while hands-free was closed, in seconds.</summary>
        public double Kept;
        /// <summary>The microphone is closed on purpose.</summary>
        public bool Resting;
        /// <summary>The owner's voice was learned.</summary>
        public bool Known;
        /// <summary>How long a reading takes, in seconds of sound.</summary>
        public double Decode = 0.12;
        /// <summary>A real reader counts as <see cref="Decode"/> too, however busy the PC is, so two builds are compared with the same timing.</summary>
        public bool Steady;
        private readonly List<string> words = new();
        private long now = Stopwatch.GetTimestamp(), played;
        /// <summary>What the microphone adds to every sample.</summary>
        public Func<long, float> Hum = _ => 0;
        /// <summary>What the PC plays, under the owner's words. The reader hears "blah" in it.</summary>
        public Func<long, float>? Video;
        private readonly List<(long Due, TaskCompletionSource Done)> waits = new();

        /// <summary>A video starts, and is noticed as late as in the app. Two words of 0.4 s in every 1.15 s, which swell and fade as syllables do.</summary>
        /// <param name="share">How loud, next to the owner.</param>
        public async Task Watch(double share)
        {
            Video = i =>
            {
                var at = i % 18400 is var p && p >= 8000 ? p - 8000 : p;
                // A deep tone: it hardly changes from one sample to the next, so the owner's words can still be told by their loudness.
                return at < 6400 ? (float)(share * 0.1 * Math.Sin(Math.PI * at / 6400) * Math.Sin(2 * Math.PI * 200 * i / Rate)) : 0;
            };
            await Quiet(1.5);
            Around = new(false, true, true);
            await Quiet(2);
        }

        public static async Task<Room> Open(FakeDesk desk, ScriptedBrain? brain = null, bool on = true, Limits? limits = null)
        {
            var room = new Room { Rig = await Rig.Start(desk, brain ?? new(_ => "done"), limits: limits) };
            room.Settings.OpenMic = on;
            await room.Rig.Do(e =>
            {
                room.Mic = new OpenMic(e, room.Settings, (sound, token) => (room.Through ?? room.Read)(sound, token))
                {
                    Around = () => room.Around, Speaking = () => room.Speaking, Aside = () => room.Aside(), Show = s => { if (s != room.Status) room.Traces.Add("status " + (s ?? "none")); if (s == "Yes?") room.Called ??= room.Played; room.Status = s; }, Clock = () => Volatile.Read(ref room.now),
                    Restart = () => room.Restarts++, Close = () => room.Settings.OpenMic = false,
                    Trouble = () => { room.Setups++; return room.Trouble(); }, Resting = () => room.Resting, Known = () => room.Known,
                    Speaks = (on, words) => { room.Traces.Add($"voice {on}, words {words}"); if (e.Running) room.Held.Add((on, words)); e.Voice(on, words); },
                };
                room.Mic.Loud += () => { room.Traces.Add("its voice was cut"); room.Louds++; };
                room.Mic.Apps = desk.Apps.Keys.ToList();
                room.Mic.Tick();
            });
            await room.Quiet(1);
            return room;
        }

        public async Task<Reading> Read(float[] sound, CancellationToken token)
        {
            Interlocked.Increment(ref Reads);
            if (Real is { } real)
            {
                var (from, clock) = (Volatile.Read(ref now), Stopwatch.StartNew());
                var text = await real(sound, token);
                await Until(from + (Steady ? (long)(Decode * Stopwatch.Frequency) : clock.ElapsedTicks), token);
                return new(text);
            }
            var heard = new List<int>();
            for (int i = 0, same = 0, under = 0, other = 0; i < sound.Length; i++)
            {
                // The sound goes up and down with every sample, so what lies under it does not count.
                float Level(int at) => at < 1 || at + 1 >= sound.Length ? 0 : (Math.Abs(sound[at] - sound[at - 1]) + Math.Abs(sound[at + 1] - sound[at])) / 4;
                var n = (int)Math.Round((Level(i) - 0.05) / 0.001);
                same = n >= 0 && n == (int)Math.Round((Level(i - 1) - 0.05) / 0.001) ? same + 1 : 0;
                // Whole words only: most of 0.25 s, and most of 0.4 s of the video.
                if (same == Rate / 5) heard.Add(n);
                if (i > 0 && Math.Abs(sound[i] + sound[i - 1]) / 2 > 0.001f) under = i;
                other = Video is not null && n < 0 && i - under < 20 ? other + 1 : 0;
                if (other == Rate / 3) heard.Add(-1);
            }
            await Until(Volatile.Read(ref now) + (long)(Decode * Stopwatch.Frequency), token);
            lock (words) return Hears(string.Join(" ", heard.Where(n => n < words.Count).Select(n => n < 0 ? "blah" : words[n])));
        }

        private async Task Until(long due, CancellationToken token)
        {
            var wait = (due, Done: new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            lock (waits) waits.Add(wait);
            try { await wait.Done.Task.WaitAsync(token); }
            finally { lock (waits) waits.Remove(wait); }
        }

        /// <summary>Recorded sound, as the microphone gives it.</summary>
        public Task Play(float[] recorded) => Play(recorded.Length / (double)Rate, 0, recorded);

        private async Task Play(double seconds, float level, float[]? recorded = null)
        {
            var at = 0;
            for (int n = (int)Math.Round(seconds * 50); n > 0; n--)
            {
                var ticks = Interlocked.Add(ref now, Stopwatch.Frequency / 50);
                var sound = new float[Piece];
                // Up and down, as sound is, and the same loudness in every sample.
                if (recorded is not null) { recorded.AsSpan(at, Math.Min(Piece, recorded.Length - at)).CopyTo(sound); at += Piece; played += Piece; }
                else for (int i = 0; i < Piece; i++, played++) sound[i] = Hum(played) + (Video?.Invoke(played) ?? 0) + (i % 2 == 0 ? level : -level);
                // The app looks around about every 250 ms.
                var readings = await Rig.Get(_ => { Mic.Sound(sound, Rate, ticks); if (played / Piece % 12 == 0) Mic.Tick(); if (!Settings.OpenMic) Kept = Math.Max(Kept, Mic.Kept); return Mic.Readings; });
                // The clock stands still until every reading that was asked for waits here, and the engine's thread has every one that is done.
                for (var clock = Stopwatch.StartNew(); readings > 0; readings = await Rig.Get(_ => Mic.Readings))
                {
                    lock (waits)
                    {
                        if (readings == waits.Count && waits.All(w => w.Due > ticks)) break;
                        if (readings == waits.Count) foreach (var w in waits.Where(w => w.Due <= ticks)) w.Done.TrySetResult();
                    }
                    if (clock.Elapsed.TotalSeconds > 20) throw new TimeoutException("a reading never came back");
                    await Task.Delay(1);
                }
            }
        }

        public Task Quiet(double seconds) => Play(seconds, 0.0008f);
        public Task Noise(double seconds, float level = 0.03f) => Play(seconds, level);

        /// <summary>Time without any sound at all: the microphone is dead.</summary>
        public async Task Dead(double seconds)
        {
            for (int n = (int)(seconds * 4); n > 0; n--) { Interlocked.Add(ref now, Stopwatch.Frequency / 4); await Rig.Do(_ => Mic.Tick()); }
        }

        public async Task Say(string said, double after = 1.5)
        {
            foreach (var w in said.Split(' '))
            {
                int n;
                lock (words) { words.Add(w); n = words.Count - 1; }
                // A loudness that no other word has. Speech is far louder than the room.
                await Play(0.26, 0.05f + n * 0.001f);
                await Quiet(0.04);
            }
            await Quiet(after - 0.04);
        }

        public Task Idle() => Rig.Idle();
        public IReadOnlyList<string> Did => Rig.Desk.Did;
        public IEnumerable<string> Asked => Rig.Brain.Turns.Select(t => t.Request);
        public void Dispose() => Rig.Dispose();
    }

    /// <summary>An engine that fails every request while <paramref name="broken"/> says so. The warm-up's silence works, as on a card that is nearly full.</summary>
    private sealed class Card(SpeechEngine engine, Func<bool> broken, Func<float[], CancellationToken, Task<Reading>> hears) : IRecognizer
    {
        public SpeechEngine Engine => engine;
        public async Task<string?> Transcribe(float[] audio, string prompt, CancellationToken token) =>
            audio.All(x => x == 0) ? "" : broken() ? throw new OutOfMemoryException("the graphics card is full") : (await hears(audio, token)).Text;
        public void Dispose() { }
    }

    private static FakeDesk Desk(params FakeWindow[] more) => new(more.Prepend(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"), new Target("button", "Third result"))).ToArray());

    public async Task Run(Headless on, string folder)
    {
        await Closed.Run(on);

        await on.Story("two requests in a row without its name, with the microphone open all the time", async () =>
        {
            using var room = await Room.Open(Desk());
            Expect(room.Status == "Listening", "status: " + room.Status);
            await room.Say("what is the weather today");
            await room.Idle();
            var early = LogRows.All()[^1].Number("partials");
            await room.Say("and what about tomorrow", 3);
            await room.Idle();
            Expect(early == 4 && LogRows.All()[^1].Number("partials") == 3, $"readings while they talked: {early}, then {LogRows.All()[^1].Number("partials")}");
            Same(new[] { "what is the weather today", "and what about tomorrow" }, room.Asked, "requests");
            Expect(room.Status == "Listening" && room.Settings.OpenMic, "it closed by itself");
        });

        await on.Story("with the wake word on, words without the name do nothing, show nothing and cut nothing, and the name, a request after it, an answer and a stop still count", async () =>
        {
            using var room = await Room.Open(Desk(), new(t => t.Request.Contains("which") ? "ask \"Which one, the first or the second?\"" : "say \"Fine.\"\ndone"));
            room.Settings.WakeWord = true;
            Expect(room.Mic.Asleep, "it does not wait for its name");
            room.Speaking = (true, "It is raining the whole day in the north.");
            await room.Say("what is the weather", 2.5);
            Expect(room.Louds == 0, "it fell silent for words without its name");
            room.Speaking = (false, "");
            await room.Quiet(8);
            await room.Say("scroll down", 2.5);
            await room.Idle();
            Expect(room.Asked.Count() == 0 && room.Did.Count == 0, "it took words without its name: " + string.Join(" | ", room.Asked.Concat(room.Did)));
            await room.Say("Onyx, what is the weather", 2.5);
            await room.Idle();
            Same(new[] { "what is the weather" }, room.Asked, "with the name");
            await room.Quiet(8);
            await room.Say("Onyx", 1.5);
            await room.Say("tell me which one", 2.5);
            await room.Idle();
            Expect(room.Asked.Count() == 2, "after the name alone: " + string.Join(" | ", room.Asked));
            await room.Say("the second one", 2.5);
            await room.Idle();
            Expect(room.Asked.Count() == 3 || room.Rig.Brain.Turns.Count >= 3, "an answer without the name was left alone: " + string.Join(" | ", room.Asked));
        });

        await on.Story("after “ignore whatever I say” nothing goes to the AI until the name, and then all counts again", async () =>
        {
            using var room = await Room.Open(Desk(), new(_ => "say \"Fine.\"\ndone"));
            await room.Say("okay ignore whatever I say", 2.5);
            await room.Idle();
            Expect(room.Mic.Asleep && room.Rig.Brain.Turns.Count == 0, $"it still listens: asleep {room.Mic.Asleep}, {room.Rig.Brain.Turns.Count} rounds, asked {string.Join(" | ", room.Asked)}, told {string.Join(" | ", room.Rig.Told.Select(t => t.Text))}");
            await room.Quiet(8);
            await room.Say("what is the weather", 2.5);
            await room.Say("scroll down", 2.5);
            await room.Idle();
            Expect(room.Rig.Brain.Turns.Count == 0 && room.Did.Count == 0, "it took words for a friend");
            await room.Say("Onyx, what is the weather", 2.5);
            await room.Idle();
            await room.Quiet(8);
            await room.Say("and what about tomorrow", 2.5);
            await room.Idle();
            Expect(!room.Mic.Asleep && room.Rig.Brain.Turns.Count == 2, $"{room.Rig.Brain.Turns.Count} rounds after the name");
        });

        await on.Story("a gap inside a sentence keeps it one request, and nothing runs before its end", async () =>
        {
            foreach (var gap in new[] { 0.10, 0.22, 0.30 })
            {
                using var room = await Room.Open(Desk(), new(t => t.Click("Third result") + "\ndone"));
                await room.Say("Onyx, scroll down,", gap);
                await room.Say("and click the third result", 0.3);
                Same(Array.Empty<string>(), room.Did, $"steps before the end, gap {gap}");
                await room.Quiet(2.5);
                await room.Idle();
                Same(new[] { "scroll down, and click the third result" }, room.Asked, $"requests, gap {gap}");
            }
        });

        await on.Story("scroll, and then a click: the scroll runs once and at once, the click once", async () =>
        {
            foreach (var gap in new[] { 0.40, 0.50, 0.60, 0.75 })
            {
                // The one request is what a 0.40 s gap gives. Then the AI scrolls.
                using var room = await Room.Open(Desk(), new(t => (t.Request.StartsWith("scroll", StringComparison.Ordinal) ? "scroll down\n" : "") + t.Click("Third result") + "\ndone"));
                await room.Say("Onyx, scroll down", gap);
                await room.Say("and click the third result", 2.5);
                await room.Idle();
                Expect(room.Did.Count(d => d.StartsWith("scroll", StringComparison.Ordinal)) == 1 && room.Did.Count(d => d == "click Third result") == 1, $"gap {gap}: {string.Join(", ", room.Did)}");
            }
        });

        await on.Story("mute, no, louder: mute once, then the volume up", async () =>
        {
            foreach (var gap in new[] { 0.40, 0.50, 0.60, 0.75 })
            {
                using var room = await Room.Open(Desk(), new(_ => "key volumeup\ndone"));
                await room.Say("Onyx, mute", gap);
                await room.Say("no", gap);
                await room.Say("louder", 2.5);
                await room.Idle();
                Expect(room.Did.Count(d => d == "key volumemute") <= 1 && room.Did[^1] == "key volumeup", $"gap {gap}: {string.Join(", ", room.Did)}");
                if (gap >= 0.5) Same(new[] { "key volumemute" }, room.Did.Take(1), $"first step, gap {gap}");
            }
            using var alone = await Room.Open(Desk());
            await alone.Say("Onyx, mute", 3);
            Same(new[] { "key volumemute" }, alone.Did, "mute alone");
            Same(Array.Empty<string>(), alone.Asked, "asked the AI");
        });

        await on.Story("open Notes, in Word: nothing opens before the sentence ends", async () =>
        {
            foreach (var gap in new[] { 0.40, 0.50, 0.60, 0.75 })
            {
                using var room = await Room.Open(Desk(new FakeWindow("Notes", "notes.exe"), new FakeWindow("Notes Backup", "backup.exe")));
                await room.Say("Onyx, open Notes", gap);
                await room.Say("in Word", 0.3);
                Same(Array.Empty<string>(), room.Did, $"steps before the end, gap {gap}");
                await room.Quiet(1.5);
                await room.Idle();
                Same(new[] { "open Notes in Word" }, room.Asked, $"requests, gap {gap}");
            }
        });

        await on.Story("a correction in the middle of a request changes it, and stop ends it", async () =>
        {
            var held = new TaskCompletionSource<string>();
            var brain = new ScriptedBrain(t => t.N == 1 ? held.Task : Task.FromResult("done"));
            using var room = await Room.Open(Desk(), brain);
            await room.Say("Onyx, write a note about the meeting");
            await room.Rig.Until(e => e.Running && brain.Turns.Count == 1, "the first turn");
            await room.Say("Onyx, no I mean the party");
            held.SetResult("done");
            await room.Rig.Until(_ => brain.Turns.Count == 2, "the corrected turn");
            await room.Idle();
            Expect(brain.Turns[1].Has("write a note about the meeting") && brain.Turns[1].Has("no I mean the party"), "the correction lost the request: " + brain.Turns[1].Text);

            using var again = await Room.Open(Desk(), new(_ => new TaskCompletionSource<string>().Task));
            await again.Say("Onyx, write a note about the meeting");
            await again.Rig.Until(e => e.Running, "the request to run");
            // Quiet for less than the pause: only the first reading can have done it.
            await again.Say("stop", 0.28);
            Expect(!await again.Rig.Get(e => e.Running), "it still runs");
            Same(Array.Empty<string>(), again.Did, "steps");
        });

        await on.Story("yes and no are only heard when something was asked", async () =>
        {
            using var room = await Room.Open(Desk());
            foreach (var filler in new[] { "yes", "okay", "no" }) await room.Say(filler);
            Same(Array.Empty<string>(), room.Asked, "requests");
            Expect(!await room.Rig.Get(e => e.Visible), "the pill shows " + await room.Rig.Get(e => e.Status));
        });

        // The owner, 24 December: "I didn't say anything for it to say thank you."
        await on.Story("a noise that is read as thank you, bye or you: nothing is done, said, shown or cut, with the name before it, in a call and after a question too", async () =>
        {
            foreach (var how in new[] { "in a quiet room", "in a call", "after its question" })
                foreach (var name in new[] { "", "Onyx, " })
                {
                    using var room = await Room.Open(Desk(), new(t => t.Has("You asked the owner") ? "done" : "ask \"Which one?\""));
                    if (how == "after its question") await room.Rig.Say("open the thing from yesterday");
                    if (how == "in a call") room.Around = new(true, false, false);
                    await room.Quiet(1);
                    var (rows, turns, shown, told) = (LogRows.All().Count, room.Rig.Brain.Turns.Count, room.Rig.Shown.Count, room.Rig.Told.Count);
                    foreach (var noise in new[] { "Thank you.", "Thank you. Thank you.", "Thanks.", "Thank you very much.", "Thanks for watching!", "Bye.", "Bye bye.", "You", "Um", "The", "Oh.", "So", "شكرا" })
                    {
                        room.Hears = _ => new(name + noise, name + "Yeah.");
                        await room.Say("knock", 2);
                        Expect(LogRows.All().Count == rows && room.Rig.Brain.Turns.Count == turns && room.Rig.Shown.Count == shown && room.Rig.Told.Count == told && room.Louds == 0 && room.Did.Count == 0,
                            $"“{name}{noise}” {how}: {LogRows.All().Count - rows} requests, shown {string.Join(" | ", room.Rig.Shown.Skip(shown))}, cut {room.Louds}");
                    }
                    // It is not deaf, and a sentence that only begins like that is one.
                    room.Hears = words => new(words);
                    await room.Say("thank you for the file now open the mail");
                    await room.Idle();
                    Expect(room.Rig.Brain.Turns.Count == turns + 1, $"“{name}” {how}: {room.Rig.Brain.Turns.Count - turns} rounds after the noises instead of 1: {string.Join(" | ", room.Asked)}");
                }
        });

        await on.Story("its own voice asks for longer than an answer takes: it does not answer itself, and the owner's answer after it counts", async () =>
        {
            using var room = await Room.Open(Desk(), new(t => t.Has("You asked the owner") ? "done" : "ask \"The budget file or the meeting notes?\""));
            await room.Say("open the thing from yesterday");
            await room.Idle();
            room.Speaking = (true, "The budget file or the meeting notes?");
            await room.Say("The budget file or the meeting notes?", 0.2);
            await room.Quiet(13);
            room.Speaking = room.Speaking with { Now = false };
            await room.Quiet(30);
            Expect(room.Rig.Brain.Turns.Count == 1 && room.Status == "Listening", "it answered itself, or closed: " + room.Status);
            await room.Say("the budget file");
            await room.Idle();
            Expect(room.Rig.Brain.Turns.Count == 2 && room.Rig.Brain.Turns[1].Request.Contains("the budget file"), "the answer did not arrive: " + string.Join(" | ", room.Asked));
        });

        await on.Story("it tells while the owner speaks to it, so that its voice does not start then", async () =>
        {
            using var room = await Room.Open(Desk());
            Task<bool> Talking() => room.Rig.Get(_ => room.Mic.Talking);
            Expect(!await Talking(), "in a quiet room");
            await room.Say("Onyx, what is the", 0.3);
            Expect(await Talking(), "not in the middle of a sentence");
            await room.Say("weather today");
            await room.Idle();
            Expect(!await Talking() && room.Asked.Count() == 1, "still after the request: " + string.Join(" | ", room.Asked));
            await room.Say("and now the news", 0.3);
            Expect(await Talking(), "not for talk without the name");
            await room.Quiet(2);
            await room.Idle();
            await room.Rig.Do(_ => room.Mic.Hold());
            Expect(await Talking(), "not with the key down");
            await room.Rig.Do(_ => room.Mic.Release());
            Expect(!await Talking(), "after the key");
        });

        await on.Story("its own voice right after it spoke is not a request", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Speaking = (true, "Sara wrote that the meeting is moved");
            await room.Quiet(1);
            room.Speaking = room.Speaking with { Now = false };
            await room.Quiet(0.4);
            await room.Say("wrote that the meeting is moved");
            Same(Array.Empty<string>(), room.Asked, "requests");
            // With headphones the microphone hears only the owner, so they can talk over it.
            room.Around = new(false, false, false);
            room.Speaking = (true, "Sara wrote that the meeting is moved");
            var louds = room.Louds;
            // A chair, a cough, the keyboard, or its own voice out of the headphones.
            foreach (var seconds in new[] { 0.1, 0.4, 2 }) { await room.Noise(seconds); await room.Quiet(1.5); }
            await room.Say("wrote that the meeting is moved");
            Expect(room.Louds == louds, "a sound that is no word of the owner stopped the voice");
            var (from, told) = (room.Played, 0.0);
            room.Mic.Loud += () => { if (told == 0) told = room.Played; };
            await room.Say("write her that I will come");
            Expect(told > 0 && told - from < 1.1, $"the voice was told to stop after {told - from:0.00} s");
            await room.Idle();
            Same(new[] { "write her that I will come" }, room.Asked, "requests with headphones");
        });

        await on.Story("a headset lets its voice through and it is misread: nothing is cut, nothing is shown and nothing is asked, but the owner's words over it count", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Around = new(false, false, false);
            const string said = "Notepad is there. The last message from Mohammed says he will be late.";
            room.Speaking = (true, said);
            // What the real engine wrote for it.
            foreach (var read in new[] { "note card is there", "the last message from Mohammed said he will be left" }) { await room.Say(read); await room.Quiet(1.5); }
            Expect(room.Louds == 0, $"its own voice cut it {room.Louds} times");
            Expect(!await room.Rig.Get(e => e.Visible), "the pill shows its own words as the owner's: " + await room.Rig.Get(e => e.Status));
            Same(Array.Empty<string>(), room.Asked, "requests out of its own voice");
            await room.Say("the last message from Onyx, open the calendar for me");
            await room.Idle();
            Expect(room.Louds > 0, "the owner did not cut it");
            // The early start and the request itself.
            Same(new[] { "open the calendar for me" }, room.Asked.Distinct(), "requests of the owner");
        });

        await on.Story("a headset, and its voice goes on without a pause: a plain stop over it ends it, in a call too, where the start of other talk does not", async () =>
        {
            foreach (var (said, call, cut) in new[] { ("stop", false, true), ("stop", true, true), ("stop the car he said", true, false) })
            {
                using var room = await Room.Open(Desk());
                (room.Around, room.Speaking) = (new(call, false, false), (true, "Notepad is there. The last message from Mohammed says he will be late. Then the rest of the evening is free."));
                // The real engine writes the louder voice, and leaves hers out.
                room.Hears = words => new(words.Contains("he said") ? "Stop the car, he said." : words.Contains("stop the") ? "Stop the car." : words.Contains("stop") ? "Stop." : words);
                await room.Say($"the last message from {said}", 0.04);
                await room.Say("Mohammed says he will be late", 0.04);
                Expect(room.Louds > 0 == cut, $"“{said}”, call {call}, cut it {room.Louds} times");
                Same(Array.Empty<string>(), room.Asked, "requests");
            }
        });

        await on.Story("a greeting is for it in a quiet room, in a call only with the name, and yes goes on with what it said just now", async () =>
        {
            foreach (var (name, call, greets) in new[] { ("", false, true), ("Onyx, ", false, true), ("", true, false), ("Onyx, ", true, true) })
            {
                using var room = await Room.Open(Desk());
                room.Around = new(call, false, false);
                await room.Quiet(1);
                await room.Say(name + "hello"); await room.Idle();
                room.Speaking = (true, "It is there. Want me to open it?"); await room.Quiet(1);
                room.Speaking = room.Speaking with { Now = false }; await room.Quiet(1.5);
                await room.Say(name + "yeah"); await room.Idle();
                await room.Quiet(20);
                await room.Say(name + "yeah"); await room.Idle();
                Same(greets ? new[] { "hello", "yeah" } : new[] { "yeah" }, room.Asked, $"requests, “{name}”, call {call}");
            }
        });

        await on.Story("a yes to a friend, long after its question, is no answer: in a call only the name or the first seconds count", async () =>
        {
            using var room = await Room.Open(Desk(), new(t => t.Has("You asked the owner") ? "done" : "ask \"Which one?\""));
            room.Around = new(true, false, false);
            await room.Rig.Say("open the thing from yesterday");
            await room.Quiet(20);
            await room.Say("yeah");
            await room.Idle();
            Expect(room.Rig.Brain.Turns.Count == 1, "it took the yes: " + string.Join(" | ", room.Asked));
            await room.Say("Onyx, yeah");
            await room.Idle();
            Expect(room.Rig.Brain.Turns.Count == 2, "it does not hear the yes with the name");
        });

        await on.Story("lock closes it, words from before are gone, and it comes back by itself", async () =>
        {
            // In the middle of the pause, and when the words were read already but the pause was not over.
            foreach (var gap in new[] { 0.1, 0.3, 0.5 })
            {
                using var room = await Room.Open(Desk(), new(t => t.Has("delete") ? "click 1\ndone" : "done"));
                var requests = LogRows.All().Count;
                await room.Say("Onyx, delete all the files", gap);
                await room.Rig.Do(e => { e.Stop(); room.Mic.Away = true; });
                Expect(room.Status is null, $"gap {gap}: open while locked: {room.Status}");
                // An early plan may have left before the lock. It is dropped, and no other one follows.
                var asked = room.Asked.ToList();
                await room.Say("Onyx, are you there");
                await room.Rig.Do(_ => room.Mic.Away = false);
                await room.Quiet(3);
                await room.Idle();
                Same(asked, room.Asked, $"gap {gap}: AI turns after the lock");
                Expect(LogRows.All().Count == requests && room.Did.Count == 0, $"gap {gap}: a request from before or during the lock ran: {string.Join(", ", room.Did)}");
                Expect(room.Status == "Listening", "status: " + room.Status);
                await room.Say("Onyx, what is the weather today");
                await room.Idle();
                Same(asked.Append("what is the weather today"), room.Asked, "requests");
            }
        });

        await on.Story("words from before a stop never run", async () =>
        {
            using var room = await Room.Open(Desk(), new(_ => "click 1\ndone"));
            var requests = LogRows.All().Count;
            await room.Say("Onyx, send it to everybody", 0.5);
            await room.Rig.Do(e => e.Stop());
            // An early plan may have left before the stop. It is dropped, and no other one follows.
            var asked = room.Asked.ToList();
            await room.Quiet(3);
            // In the middle of a sentence, the rest of it is gone too.
            await room.Say("Onyx, send it to", 0.04);
            await room.Rig.Do(e => e.Stop());
            await room.Say("everybody here", 3);
            await room.Idle();
            Expect(LogRows.All().Count == requests, "a request ran: " + string.Join(" | ", room.Asked));
            Same(Array.Empty<string>(), room.Did, "steps");
            Same(asked, room.Asked, "AI turns after the stop");
        });

        await on.Story("stop listening closes it, and so does the switch, in the middle of a sentence too", async () =>
        {
            using var room = await Room.Open(Desk());
            foreach (var around in new[] { new Sounds(true, false, false), new Sounds(false, true, true) })
            {
                room.Around = around;
                await room.Quiet(1);
                await room.Say("stop listening");
                Expect(room.Settings.OpenMic, "a friend or a film can close it");
                await room.Say("Onyx, stop listening");
                Expect(!room.Settings.OpenMic && room.Status is null, "still open: " + room.Status);
                room.Settings.OpenMic = true;
            }
            room.Around = new(false, false, true);
            await room.Quiet(1);
            await room.Say("stop listening");
            Expect(!room.Settings.OpenMic && room.Status is null, "still open: " + room.Status);
            room.Settings.OpenMic = true;
            await room.Quiet(1);
            await room.Say("write a letter to", 0.1);
            room.Settings.OpenMic = false;
            await room.Quiet(3);
            Same(Array.Empty<string>(), room.Asked, "requests");
        });

        await on.Story("ten minutes of silence, then a request", async () =>
        {
            using var room = await Room.Open(Desk());
            await room.Quiet(600);
            Expect(room.Reads == 0 && room.Restarts == 0 && room.Status == "Listening", $"{room.Reads} readings, {room.Restarts} restarts, {room.Status}");
            // It looks at the model files on the disk each time.
            Expect(room.Setups < 3000, $"asked {room.Setups} times whether speech is set up");
            await room.Say("Onyx, what is the weather today");
            await room.Idle();
            Same(new[] { "what is the weather today" }, room.Asked, "requests");
        });

        await on.Story("a dead microphone is opened again within 3 s, then ever more rarely and five times at most, until the owner presses Try again", async () =>
        {
            using var room = await Room.Open(Desk());
            await room.Say("Onyx, write a letter to", 0.1);
            await room.Dead(2.75);
            Expect(room.Restarts == 0, "too early");
            await room.Dead(0.75);
            Expect(room.Restarts == 1 && room.Status == "No microphone", $"{room.Restarts} restarts, {room.Status}");
            await room.Quiet(0.3);
            await room.Say("Onyx, what is the weather today");
            await room.Idle();
            Same(new[] { "what is the weather today" }, room.Asked, "requests");
            Expect(room.Status == "Listening", "status: " + room.Status);
            await room.Dead(300);
            Expect(room.Restarts == 1 + OpenMic.MostTries && !room.Mic.Trying && !room.Mic.Capturing, $"{room.Restarts} restarts in five minutes, trying {room.Mic.Trying}, live {room.Mic.Capturing}");
            room.Mic.Retry();
            Expect(room.Restarts == 2 + OpenMic.MostTries && room.Mic.Trying, $"Try again: {room.Restarts} restarts, trying {room.Mic.Trying}");
            await room.Quiet(0.3);
            Expect(room.Mic.Capturing && room.Settings.OpenMic, "it does not come back, or the mode changed by itself");
            await room.Say("Onyx, what is the time in Tokyo");
            await room.Idle();
            Expect(room.Asked.Last() == "what is the time in Tokyo", "the request after Try again: " + room.Asked.Last());
        });

        await on.Story("a video is heard under the words: what the owner says over it acts, with and without the name", async () =>
        {
            foreach (var share in new[] { 0.1, 0.2, 0.4 })
            {
                using var room = await Room.Open(Desk());
                await room.Watch(share);
                await room.Idle();
                // Until the PC is noticed to play, the video is only somebody who talks.
                IEnumerable<string> Asked() => room.Asked.Where(a => !a.StartsWith("blah", StringComparison.Ordinal));
                await room.Say("mute", 0.6);
                Same(new[] { "key volumemute" }, room.Did, $"steps, video at {share}");
                await room.Say("what is the weather today");
                await room.Idle();
                await room.Say("Onyx, what is the time in Tokyo");
                await room.Idle();
                Same(new[] { "what is the weather today", "what is the time in Tokyo" }, Asked(), $"requests, video at {share}");
            }
        });

        await on.Story("the PC plays sound: it needs no name, and the AI is told that the words may be out of the speakers", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Around = new(false, true, true);
            await room.Quiet(0.3);
            Expect(room.Status == "Listening", "status: " + room.Status);
            foreach (var said in new[] { "what is the weather today", "Onyx, what is the time in Tokyo" }) { await room.Say(said); await room.Idle(); }
            Same(new[] { "what is the weather today", "what is the time in Tokyo" }, room.Asked, "requests");
            Same(new[] { true, false }, room.Rig.Brain.Turns.Select(t => t.Has("plays sound through its speakers")), "told of the sound: only without the name");
        });

        await on.Story("in a call it needs no name, and the AI is told of the call", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Around = new(true, false, false);
            await room.Quiet(1);
            Expect(room.Status == "Listening" && room.Settings.OpenMic, "status: " + room.Status);
            foreach (var said in new[] { "what is the weather today", "Onyx, what is the time in Tokyo" }) { await room.Say(said); await room.Idle(); }
            Same(new[] { "what is the weather today", "what is the time in Tokyo" }, room.Asked, "requests");
            Same(new[] { true, false }, room.Rig.Brain.Turns.Select(t => t.Has("in a voice call")), "told of the call: only without the name");
        });

        await on.Story("in a call or over a film, words without the name delete, buy and allow nothing, and with the name they do", async () =>
        {
            foreach (var around in new[] { new Sounds(true, false, false), new Sounds(false, true, true) })
                foreach (var (said, button) in new[] { ("delete the file for me", "Delete"), ("buy the shoes now", "Buy now"), ("restart the PC now", "Restart now") })
                    foreach (var name in new[] { "", "Onyx, " })
                    {
                        using var room = await Room.Open(new FakeDesk(new FakeWindow("Edge", "msedge.exe", new Target("button", button))), new(t => t.N == 1 ? $"click 1 \"{button}\"\ndone" : "done"));
                        room.Around = around;
                        await room.Quiet(1);
                        await room.Say(name + said);
                        await room.Idle();
                        Expect(room.Did.Count == (name == "" ? 0 : 1), $"“{name}{said}”, call {around.Call}: {string.Join(", ", room.Did)}");
                        if (name == "") Expect(room.Rig.Told[^1].Text.Contains("“Onyx, do it”"), "told: " + room.Rig.Told[^1].Text);
                        if (name != "") continue;
                        await room.Say("yes");
                        await room.Idle();
                        Expect(room.Did.Count == 0, $"a yes of the room did it: {said}");
                        await room.Say("Onyx, do it");
                        await room.Idle();
                        Expect(room.Rig.Brain.Turns[^1].Has("Do it now?"), "the owner's yes is not heard: " + room.Rig.Brain.Turns[^1].Text);
                    }
        });

        await on.Story("in a call or over a film, short commands without the name are for the AI to tell, and only what can be taken back is done at once", async () =>
        {
            foreach (var around in new[] { new Sounds(true, false, false), new Sounds(false, true, true) })
            {
                foreach (var said in new[] { "press enter", "type hello", "go back", "close the tab", "select all", "paste", "click it", "press delete", "louder", "are you listening", "Onyx, are you listening" })
                {
                    using var room = await Room.Open(Desk());
                    room.Around = around;
                    await room.Quiet(1);
                    // After "paste" it waits longer for the rest.
                    await room.Say(said, 3);
                    await room.Idle();
                    var named = said.StartsWith("Onyx", StringComparison.Ordinal);
                    Expect(room.Did.Count == 0 && room.Rig.Told.Any() == named && (named || room.Rig.Brain.Turns.Count == 1), $"“{said}”, call {around.Call}: did {string.Join(", ", room.Did)}, told {string.Join(" | ", room.Rig.Told)}, {room.Rig.Brain.Turns.Count} AI rounds");
                }
                using var quick = await Room.Open(Desk());
                quick.Around = around;
                await quick.Quiet(1);
                // "Louder" is not among them: a friend or a film makes nothing louder.
                foreach (var said in new[] { "mute", "quieter", "scroll down" }) { await quick.Say(said); await quick.Idle(); }
                Expect(quick.Did.Count == 3 && quick.Rig.Brain.Turns.Count == 0, $"call {around.Call}: did {string.Join(", ", quick.Did)}, {quick.Rig.Brain.Turns.Count} AI rounds");
            }
        });

        await on.Story("a film or a call that is over when its last sentence is, was still there while that was said", async () =>
        {
            foreach (var (around, told) in new[] { (new Sounds(true, false, false), "in a voice call"), (new Sounds(false, true, true), "plays sound through its speakers") })
            {
                using var room = await Room.Open(new FakeDesk(new FakeWindow("Edge", "msedge.exe", new Target("button", "Delete"))), new(t => t.N == 1 ? "click 1 \"Delete\"\ndone" : "done"));
                room.Around = around;
                await room.Quiet(1);
                await room.Say("and then you delete the whole folder", 0.05);
                room.Around = new(false, false, around.Speakers);
                await room.Quiet(2);
                await room.Idle();
                Expect(room.Rig.Brain.Turns.Count > 0 && room.Rig.Brain.Turns[0].Has(told) && room.Did.Count == 0, $"{told}: did {string.Join(", ", room.Did)}");
                // The next words are said in a quiet room.
                await room.Say("what is the weather today");
                await room.Idle();
                Expect(!room.Rig.Brain.Turns[^1].Has(told), "it still thinks so: " + told);
            }
        });

        await on.Story("a short command soon after minutes of talk in a call is done", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Around = new(true, false, false);
            foreach (var part in Enumerable.Range(1, 126).Select(n => "la" + n).Chunk(12)) await room.Say(string.Join(" ", part), 0.34);
            await room.Quiet(1);
            await room.Say("mute");
            await room.Idle();
            Expect(room.Did.Count == 1, "did " + string.Join(", ", room.Did));
        });

        await on.Story("in a call, talk for the others leaves no trace: nothing is shown, said, cut or held up", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Around = new(true, false, false);
            await room.Quiet(1);
            var requests = room.Rig.Brain.Turns.Count;
            foreach (var said in new[] { "did you see the game last night", "I will be there at seven bring the blue folder", "how is your mother", "that was so funny", "yeah", "okay okay", "no", "wait", "hello", "good night everybody" })
            {
                await room.Say(said);
                await room.Idle();
                Expect(room.Rig.Shown.Count == 0 && room.Rig.Told.Count == 0 && room.Louds == 0 && !await room.Rig.Get(e => e.Visible), $"“{said}”: shown {string.Join(" | ", room.Rig.Shown)}, pill “{await room.Rig.Get(e => e.Status)}”, cut {room.Louds}");
            }
            Same(Array.Empty<string>(), room.Traces.Where(t => t.StartsWith("voice", StringComparison.Ordinal)), "told the engine of a voice");
            Expect(room.Rig.Brain.Turns.Count - requests is > 0 and <= 5, $"{room.Rig.Brain.Turns.Count - requests} AI rounds for ten sentences");
        });

        await on.Story("in a call its voice is not cut by the talk, and it does not ask what a laugh meant", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Around = new(true, false, false);
            await room.Quiet(1);
            var talk = room.Say("so he said that we should all go there on Friday");
            await Task.Delay(50);
            Expect(!await room.Rig.Get(_ => room.Mic.Talking), "its own voice waits for the talk of the call");
            await talk;
            Expect(room.Louds == 0, "the talk of the call cut its voice");
            await room.Idle();
            await room.Say("Onyx, what is the weather today");
            Expect(room.Louds > 0, "a request with the name did not cut its voice");
            await room.Idle();
            room.Hears = _ => new("");
            var shown = room.Rig.Shown.Count;
            for (int i = 0; i < 3; i++) await room.Say("mumble mumble mumble");
            Expect(!room.Rig.Shown.Skip(shown).Any(s => s.Contains("again") || s.Contains("catch")), "it asked: " + string.Join(" | ", room.Rig.Shown.Skip(shown)));
        });

        await on.Story("Onyx and Mega talk out of the loudspeakers: their own lines do nothing, and a stop, a name or a much louder voice cuts in", async () =>
        {
            const string One = "A used scanner breaks in the second year. Then delete it from the plan.", Two = "Then rent one, and send it back when the lease is over. Enough people do that.";
            async Task<(Room Room, List<string> Turns)> Begin(Sounds around)
            {
                var room = await Room.Open(Desk());
                room.Around = around;
                var turns = new List<string>();
                await room.Rig.Do(e =>
                {
                    e.MakeTalker = mega => new DuoChecks.Talker(mega, (turn, _, _) => { lock (turns) turns.Add(turn); return Task.FromResult(mega ? One : Two); });
                    // It is said until the check goes on, or until somebody cuts in.
                    e.Aloud = async (_, _, token) => { await Task.Delay(Timeout.Infinite, token); return true; };
                });
                await room.Say("Onyx, you two talk about the scanner");
                await room.Rig.Until(e => e.TheyTalk && e.Status.StartsWith("Onyx: ", StringComparison.Ordinal), "the first line");
                room.Speaking = (true, $"{One} {Two}");
                await room.Quiet(0.5);
                room.Louds = 0;
                return (room, turns);
            }
            var loud = new Sounds(false, false, true);
            foreach (var echo in new[] { "then delete it from the plan", "and send it back when the lease is over. Enough people do that", "breaks in the second year", "the use canner brakes in a second here", "enough people do that", "a used scanner" })
                // So badly read, it is only known by where it comes from.
                foreach (var around in echo.StartsWith("the use", StringComparison.Ordinal) ? new[] { loud } : new[] { loud, new Sounds(false, false, false) })
            {
                var (room, turns) = await Begin(around);
                using (room)
                {
                    var had = turns.Count;
                    await room.Say(echo);
                    Expect(await room.Rig.Get(e => e.TheyTalk && !e.Running) && room.Louds == 0 && room.Did.Count == 0 && turns.Count == had && !room.Asked.Any(), $"“{echo}”: {string.Join(" | ", room.Asked)}, cut {room.Louds}, {turns.Count - had} new lines");
                }
            }
            foreach (var stop in new[] { "stop", "that's enough", "pause", "Onyx, stop", "خلاص" })
            {
                var (room, _) = await Begin(loud);
                using (room) { await room.Say(stop); Expect(!await room.Rig.Get(e => e.TheyTalk) && room.Did.Count == 0, $"“{stop}” does not end it"); }
            }
            // The voice goes on under it, without a pause.
            foreach (var (around, over) in new[] { (loud, "a used scanner breaks stop breaks in the second year then delete it"), (new Sounds(false, false, false), "a used scanner breaks in stop") })
            {
                var (room, _) = await Begin(around);
                using (room)
                {
                    // As the speech engine writes it.
                    room.Hears = words => new(words.Replace(" stop", ". Stop.", StringComparison.Ordinal));
                    await room.Say(over, 0.5);
                    Expect(!await room.Rig.Get(e => e.TheyTalk) && room.Louds > 0, $"the stop in “{over}” does not end it");
                }
            }
            foreach (var said in new[] { "Mega, the lease costs four hundred a month", "Onyx, what about the old one" })
            {
                var (room, turns) = await Begin(loud);
                using (room)
                {
                    await room.Say(said);
                    await room.Rig.Until(_ => { lock (turns) return turns.Any(t => t.Contains("The owner says: ", StringComparison.Ordinal)); }, $"“{said}” to be heard by the two");
                    Expect(room.Louds > 0 && await room.Rig.Get(e => e.TheyTalk), $"“{said}”: cut {room.Louds}");
                }
            }
            // With a headset nothing of theirs gets into the microphone, and the owner needs no name.
            foreach (var (around, counts) in new[] { (loud, false), (new Sounds(false, false, false), true) })
            {
                var (room, turns) = await Begin(around);
                using (room)
                {
                    await room.Say("the budget is five thousand and not more");
                    await Task.Delay(100);
                    lock (turns) Expect(turns.Any(t => t.Contains("five thousand", StringComparison.Ordinal)) == counts, $"over speakers {around.Speakers}: {string.Join(" | ", turns)}");
                }
            }
            // Their voices at a third of the owner's loudness, and then the owner without a name.
            {
                var (room, turns) = await Begin(loud);
                using (room)
                {
                    await room.Noise(1.2, 0.015f);
                    await room.Say("the budget is five thousand and not more");
                    await Task.Delay(100);
                    lock (turns) Expect(turns.Any(t => t.Contains("five thousand", StringComparison.Ordinal)), "a much louder voice does not count: " + string.Join(" | ", turns));
                }
            }
        });

        // As the voice check gives it. Somebody else SPEAKS LIKE THIS: alone it is another voice, and among the owner's words it is silent.
        static Reading Only(string said)
        {
            var words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var mine = string.Join(' ', words.Where(w => w.Any(char.IsLower)));
            return mine.Length > 0 ? new(mine, Who: Whose.Owner) : new(said, Who: words.Length == 0 ? Whose.Unsure : Whose.Other);
        }

        await on.Story("only the owner's voice: whatever somebody else says does nothing, shows nothing and asks nothing, with the name too", async () =>
        {
            foreach (var around in new[] { new Sounds(false, false, true), new Sounds(true, true, false) })
            {
                using var room = await Room.Open(Desk());
                room.Hears = Only; room.Around = around;
                var shown = room.Rig.Shown.Count;
                foreach (var said in new[] { "ONYX, OPEN DISCORD", "ONYX", "STOP LISTENING", "MEGA, WHAT DO YOU THINK OF GOLD", "YES", "WHAT IS THE WEATHER TODAY AND WILL IT RAIN IN THE EVENING OR NOT AT ALL" }) await room.Say(said, 2.5);
                await room.Idle();
                Expect(!room.Asked.Any() && room.Did.Count == 0 && room.Rig.Shown.Count == shown && room.Rig.Told.Count == 0, $"asked {string.Join(" | ", room.Asked)}, shown {string.Join(" | ", room.Rig.Shown.Skip(shown))}");
                Expect(room.Settings.OpenMic && room.Louds == 0 && room.Status == "Listening", $"open {room.Settings.OpenMic}, cut {room.Louds}, {room.Status}");
                await room.Say("Onyx, what is the weather in Rome", 2.5);
                await room.Idle();
                Same(new[] { "what is the weather in Rome" }, room.Asked, "requests of the owner after it");
            }
        });

        await on.Story("somebody else's sentence with a stop in it, right after its voice out of the loudspeakers: nothing else of it is done", async () =>
        {
            foreach (var said in new[] { "WHAT IS THE WEATHER IN ROME AND STOP", "OPEN DISCORD AND CLICK THE THIRD RESULT AND STOP", "DELETE THE REPORT AND STOP", "ONYX, SEND IT TO OMAR. STOP", "STOP. SEND IT TO OMAR" })
            {
                using var room = await Room.Open(Desk());
                room.Hears = words => new(words.Length < 3 ? words : words[..1] + words[1..].ToLowerInvariant().Replace(" stop", said.Contains(". ") ? " Stop" : " stop").Replace("send", "Send").Replace("omar", "Omar"), Who: Whose.Other);
                room.Speaking = (true, "The report is about the three printers and what they cost over the year.");
                await room.Quiet(1);
                // While that voice is there nothing is heard, and for a moment after it the sound may still be it.
                room.Speaking = room.Speaking with { Now = false };
                await room.Quiet(0.4);
                await room.Say(said, 2.5);
                await room.Quiet(2);
                await room.Idle();
                Expect(room.Reads > 0 && !room.Asked.Any() && room.Did.Count == 0, $"“{said}”: asked {string.Join(" | ", room.Asked)}, did {string.Join(", ", room.Did)}, reads {room.Reads}, cut {room.Louds}: {string.Join(" / ", room.Traces)}");
            }
        });

        await on.Story("somebody speaks right before, in between and after the owner: only the owner's words are the request", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Hears = Only;
            await room.Say("AND THEN SHE SAID NO what is the weather DELETE EVERYTHING in Rome today", 0.1);
            await room.Say("CALL HIM BACK", 3);
            await room.Idle();
            Same(new[] { "what is the weather in Rome today" }, room.Asked, "requests");
            // Half a minute of them, and then the owner without a pause.
            for (var n = 0; n < 12; n++) await room.Say("AND SO WE WENT THERE AGAIN LAST", 0.3);
            await room.Say("and tomorrow", 3);
            await room.Idle();
            Same(new[] { "what is the weather in Rome today", "and tomorrow" }, room.Asked, "requests");
        });

        await on.Story("somebody else can neither stop nor steer the talk of the two, the owner can without a name", async () =>
        {
            async Task<(Room, List<string>)> Begin(bool speakers)
            {
                var room = await Room.Open(Desk());
                room.Hears = Only; room.Around = new(false, false, speakers);
                var turns = new List<string>();
                await room.Rig.Do(e =>
                {
                    e.MakeTalker = mega => new DuoChecks.Talker(mega, (turn, _, _) => { lock (turns) turns.Add(turn); return Task.FromResult(mega ? "Then rent one." : "A used scanner breaks soon."); });
                    e.Aloud = async (_, _, token) => { await Task.Delay(Timeout.Infinite, token); return true; };
                });
                await room.Say("Onyx, you two talk about the scanner");
                await room.Rig.Until(e => e.TheyTalk && e.Status.StartsWith("Onyx: ", StringComparison.Ordinal), "the first line");
                room.Speaking = (true, "A used scanner breaks soon.");
                await room.Quiet(0.5);
                return (room, turns);
            }
            foreach (var speakers in new[] { true, false })
            {
                var (room, turns) = await Begin(speakers);
                using (room)
                {
                    foreach (var said in new[] { "MEGA, THAT IS WRONG", "ONYX, WHAT ABOUT ME", "TALK ABOUT CARS INSTEAD" }) await room.Say(said, 2);
                    if (!speakers) await room.Say("STOP", 2);
                    lock (turns) Expect(!turns.Any(t => t.Contains("The owner says", StringComparison.Ordinal)), string.Join(" | ", turns));
                    Expect(await room.Rig.Get(e => e.TheyTalk), "somebody ended it");
                    await room.Say("the budget is five thousand", 2);
                    await room.Rig.Until(_ => { lock (turns) return turns.Any(t => t.Contains("The owner says: the budget is five thousand", StringComparison.Ordinal)); }, $"the owner's words, speakers {speakers}");
                    // Over the loudspeakers two voices are in the sound, so there a stop counts whoever says it.
                    await room.Say(speakers ? "STOP" : "stop", 2);
                    Expect(!await room.Rig.Get(e => e.TheyTalk), "a stop does not end it");
                }
            }
        });

        await on.Story("a sound too short to tell a voice by: a stop is obeyed, an answer that was asked for is asked for again, and else nothing", async () =>
        {
            using var room = await Room.Open(Desk(), new(t => t.Request.StartsWith("send", StringComparison.Ordinal) ? "ask \"To Sara or to Lina?\"" : "done"));
            room.Hears = words => new(words, Who: words.Split(' ').Length < 2 ? Whose.Unsure : Whose.Owner);
            var shown = room.Rig.Shown.Count;
            await room.Say("okay", 2.5);
            Expect(room.Rig.Shown.Count == shown && !room.Asked.Any(), "it said something: " + string.Join(" | ", room.Rig.Shown.Skip(shown)));
            await room.Say("send the letter to her", 2.5);
            await room.Rig.Until(e => e.Question is not null, "the question");
            await room.Say("Sara", 2.5);
            // It asks the same once more.
            Expect(room.Rig.Shown[^1] == "To Sara or to Lina?" && await room.Rig.Get(e => e.Question is not null) && room.Asked.Count() == 1, string.Join(" | ", room.Rig.Shown));
            await room.Say("stop", 2.5);
            Expect(await room.Rig.Get(e => e.Question is null), "a stop is not obeyed");
        });

        await on.Story("only the owner's voice: a first word too short to know, a breath and the rest are one request, and such a word alone is none", async () =>
        {
            foreach (var gap in new[] { 0.3, 0.45, 0.6 })
            {
                using var room = await Room.Open(Desk());
                room.Decode = 0.06;
                room.Hears = words => new(words, Who: words.Split(' ').Length < 2 ? Whose.Unsure : Whose.Owner);
                await room.Say("mute", 2.5);
                Expect(room.Did.Count == 0 && room.Mic.Ignored is not null, "a word that nobody knows is done, or nothing says that it was left alone: " + string.Join(", ", room.Did));
                await room.Say("don't", gap);
                await room.Say("send the letter to Omar", 2.5);
                await room.Idle();
                Same(new[] { "don't send the letter to Omar" }, room.Asked, $"requests, {gap} s after the first word");
            }
        });

        await on.Story("only the owner's voice: while a sentence is too short to know the voice it is the owner's, so no answer starts over it", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Decode = 0.06;
            room.Hears = words => new(words, Who: words.Any(char.IsLower) ? words.Split(' ').Length < 4 ? Whose.Unsure : Whose.Owner : Whose.Other);
            foreach (var (word, after) in new[] { ("what", 0.04), ("is", 0.5), ("the", 0.04), ("weather", 0.04), ("today", 0.04) })
            {
                await room.Say(word, after);
                Expect(await room.Rig.Get(_ => room.Mic.Talking), $"nobody talks after “{word}”");
            }
            await room.Quiet(2.5);
            Same(new[] { "what is the weather today" }, room.Asked, "requests");
            // Plainly somebody else still holds nothing up.
            await room.Say("AND SO WE WENT", 0.04);
            Expect(!await room.Rig.Get(_ => room.Mic.Talking), "an answer waits for somebody else");
        });

        await on.Story("only the owner's voice: a cough or a short word while a question is open is not the name", async () =>
        {
            foreach (var first in new[] { "", "um", "yeah", "Onyx" })
            {
                using var room = await Room.Open(Desk(), new(t => t.Has("You asked the owner") ? "ignore" : "ask \"Which one?\""));
                room.Around = new(true, false, false);
                room.Hears = words => new(words, Who: words.Split(' ').Length < 2 ? Whose.Unsure : Whose.Owner);
                await room.Rig.Say("open the thing from yesterday");
                await room.Quiet(10.5);
                if (first.Length > 0) await room.Say(first, 2.5); else { await room.Noise(0.3); await room.Quiet(2.5); }
                Expect(room.Status == (first == "Onyx" ? "Yes?" : "Listening"), $"after “{first}” it says {room.Status}");
                await room.Say("the red one is nicer", 2.5);
                await room.Idle();
                Expect(room.Rig.Brain.Turns[^1].Request.Contains("red one", StringComparison.Ordinal) && room.Rig.Brain.Turns[^1].Has("in a voice call") == (first != "Onyx"), $"after “{first}” the words count {(first == "Onyx" ? "without" : "with")} the name: {string.Join(" | ", room.Asked)}");
            }
        });

        await on.Story("its voice starts over a request out of the loudspeakers: the request is gone, and it says so", async () =>
        {
            using var room = await Room.Open(Desk());
            await room.Say("what is the weather", 0.04);
            room.Speaking = (true, "Hey, where are you?");
            await room.Quiet(1);
            room.Speaking = room.Speaking with { Now = false };
            await room.Quiet(2);
            Expect(!room.Asked.Any() && room.Mic.Ignored is { Fix: "Say it again." }, $"asked {string.Join(" | ", room.Asked)}, says {room.Mic.Ignored}");
        });

        await on.Story("the voice is learned once, kept encrypted, and from then on every reading goes by it", async () =>
        {
            const int Hz = 16000;
            float[] Tone(double hz, double seconds) => Enumerable.Range(0, (int)(seconds * Hz)).Select(i => (float)(0.1 * Math.Sin(2 * Math.PI * hz * i / Hz))).ToArray();
            static double Of(float[] s, double hz) { double a = 0, b = 0; for (var i = 0; i < s.Length; i++) { a += s[i] * Math.Cos(2 * Math.PI * hz * i / Hz); b += s[i] * Math.Sin(2 * Math.PI * hz * i / Hz); } return Math.Sqrt(a * a + b * b); }
            float[]? Print(float[] s) => s.Length < Hz / 10 ? null : Onyx.Core.Same.Unit(new[] { (float)Of(s, 200), (float)Of(s, 500) });
            var (settings, read) = (new Settings(), new List<float[]>());
            Task<Reading> Reads(float[] sound, CancellationToken _) { read.Add(sound); return Task.FromResult(new Reading("words")); }
            float[] me = Tone(200, 2), her = Tone(500, 2), still = new float[Hz / 2];
            using (var own = new OwnVoice(settings, Print))
            {
                // Before that everybody is heard, as ever.
                Expect(!own.On && (await own.Read(her, Reads, default)) is { Who: null, Text: "words" }, "it judges before it has learned");
                Expect(await own.Learn(Tone(200, 9).Concat(still).Concat(Tone(500, 9)).ToArray()) is not null && !own.On, "two voices are a lesson");
                Expect(await own.Learn(Tone(200, 21)) is null && own.On && own.Trouble is null, "it does not learn");
            }
            var kept = Directory.GetFiles(Path.Combine(Settings.LocalFolder, "voice")).Single();
            Expect(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(kept)).Contains("Middle", StringComparison.Ordinal), "it is not encrypted");
            using (var own = new OwnVoice(settings, Print))
            {
                read.Clear();
                Expect(own.On && (await own.Read(me, Reads, default)).Who == Whose.Owner && read.Count == 1, "the owner is not known after a start");
                Expect((await own.Read(her, Reads, default)).Who == Whose.Other, "somebody else is taken for the owner");
                read.Clear();
                Expect((await own.Read(me.Concat(still).Concat(her).ToArray(), Reads, default)).Who == Whose.Owner && read.Count == 2 && read[1].Skip(Hz * 26 / 10).All(x => x == 0), "somebody else is still in it");
                settings.OnlyMe = false;
                Expect((await own.Read(her, Reads, default)).Who is null, "it judges though it is off");
            }
            File.WriteAllBytes(kept, new byte[] { 1, 2, 3 });
            using (var own = new OwnVoice(settings, Print)) Expect(own.Key is null, "a broken file");
            File.Delete(kept);
        });

        await on.Story("a word that is left alone for its voice is one line in the log, however often it was read, and that says how alike it was", async () =>
        {
            const int Hz = 16000;
            double? like = null;
            float[]? Print(float[] s) => like is { } l ? new[] { (float)l, (float)Math.Sqrt(1 - l * l) } : new[] { 1f, 0f };
            using var room = await Room.Open(Desk());
            room.Decode = 0.06;
            using var own = new OwnVoice(room.Settings, Print);
            Expect(await own.Learn(Enumerable.Range(0, 21 * Hz).Select(i => (float)(0.1 * Math.Sin(2 * Math.PI * 200 * i / Hz))).ToArray()) is null, "it does not learn");
            var readings = 0;
            room.Through = (sound, token) => { readings++; return own.Read(sound, room.Read, token); };
            foreach (var (words, says) in new[] { ("mute", "too short to know"), ("mute the television in here now please", "not like the owner's") })
            {
                var (from, before) = (File.ReadAllLines(AppLog.FilePath).Length, readings);
                like = says.StartsWith("too", StringComparison.Ordinal) ? own.Key!.Limit - 0.004 : 0.1;
                await room.Say(words, 2.5);
                var lines = File.ReadAllLines(AppLog.FilePath).Skip(from).Where(l => l.Contains(" of " + own.Key!.Limit.ToString("0.00"), StringComparison.Ordinal)).ToList();
                Expect(readings - before > 1 && lines is [var line] && line.Contains(says, StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(line, @"like 0\D\d{3} of 0\D\d{3}\b"), $"“{words}” was read {readings - before} times and gave: {string.Join(" | ", lines)}");
            }
            File.Delete(Path.Combine(Settings.LocalFolder, "voice", "owner.bin"));
        });

        await on.Story("the bare name, then the request within 8 s: it counts as said with the name", async () =>
        {
            using var room = await Room.Open(Desk());
            // In a call the AI is told whether the name was there.
            room.Around = new(true, false, false);
            await room.Quiet(1);
            await room.Say("Onyx.");
            Expect(room.Status == "Yes?" && room.Rig.Shown.Contains("Yes?"), "status: " + room.Status);
            await room.Quiet(4);
            await room.Say("what is the weather today");
            await room.Idle();
            await room.Say("Onyx.");
            await room.Quiet(9);
            Expect(room.Status == "Listening", "the name still counts after 9 s: " + room.Status);
            await room.Say("and tomorrow maybe");
            await room.Idle();
            Same(new[] { "what is the weather today", "and tomorrow maybe" }, room.Asked, "requests");
            Same(new[] { false, true }, room.Rig.Brain.Turns.Select(t => t.Has("in a voice call")), "taken as talk of the call");
        });

        await on.Story("the name, a breath, and the request go on: one request, and no answer to the name in between", async () =>
        {
            foreach (var call in new[] { false, true })
            {
                using var room = await Room.Open(Desk());
                if (call) room.Around = new(true, false, false);
                await room.Quiet(1);
                // A reading takes the owner's PC 50 to 90 ms. The breath is longer than the quiet before the first reading and that reading together, and shorter than the quiet before the second one.
                room.Decode = 0.06;
                await room.Say("Onyx,", 0.2);
                await room.Say("what is the weather today");
                await room.Idle();
                Expect(!room.Rig.Shown.Contains("Yes?"), $"it answered the name in the middle of the sentence, call {call}");
                Same(new[] { "what is the weather today" }, room.Asked, $"requests, call {call}");
            }
        });

        await on.Story("the bare name in a voice too short to know: in a quiet room it is answered, and a request in another voice is left alone after it as before; in a call it is asked again as before, and in a voice that is plainly another's the name is left alone", async () =>
        {
            foreach (var (who, call) in new[] { (Whose.Unsure, false), (Whose.Other, false), (Whose.Unsure, true) })
            {
                using var room = await Room.Open(Desk());
                if (call) room.Around = new(true, false, false);
                await room.Quiet(1);
                room.Hears = words => new(words, Who: OpenTalk.Calls(words) ? who : Whose.Other);
                await room.Say("Onyx", 2.5);
                Same(who == Whose.Other ? Array.Empty<string>() : new[] { call ? "Say that again?" : "Yes?" }, room.Rig.Shown, $"shown after the name, {who}, call {call}");
                await room.Say("delete the mail", 2.5);
                await room.Idle();
                Expect(!room.Asked.Any() && room.Did.Count == 0, $"another voice's request went on, {who}, call {call}: {string.Join(" | ", room.Asked)}");
            }
        });

        await on.Story("a long request counts from its first word: after the name, and as an answer", async () =>
        {
            const string tell = "tell Maiz on Discord that I will be there at seven and ask him whether he can bring the blue folder with the contracts.";
            foreach (var (how, set) in new (string, Func<Room, Task>)[]
                { ("in a quiet room", r => r.Quiet(1)), ("in a call", async r => { r.Around = new(true, false, true); await r.Quiet(1); }), ("with a video", r => r.Watch(0.2)) })
                foreach (var wait in new[] { 1.0, 6.0 })
                {
                    using var room = await Room.Open(Desk());
                    await set(room);
                    await room.Say("Onyx.", wait);
                    await room.Say(tell, 0.5);
                    Expect(room.Status == "Yes?", $"status {how}: {room.Status}");
                    await room.Quiet(1);
                    await room.Idle();
                    Same(new[] { tell }, room.Asked.Where(a => !a.StartsWith("blah", StringComparison.Ordinal)), $"requests {how}, {wait} s after it");
                    Expect(room.Status != "Yes?", "it still waits for the request");
                }
            using var asked = await Room.Open(Desk(), new(t => t.Has("You asked the owner") ? "done" : "ask \"Which one?\""));
            await asked.Rig.Say("open the thing from yesterday");
            await asked.Quiet(10);
            await asked.Say("the one about the budget that Sara sent me on Monday morning", 1.5);
            await asked.Idle();
            Expect(asked.Rig.Brain.Turns.Count == 2, "the answer was dropped: " + string.Join(" | ", asked.Asked));
        });

        await on.Story("the typed box answers a question while the room talks: the next request with the name is not lost, whenever the answer came", async () =>
        {
            var lost = new List<string>();
            foreach (var typed in new[] { 0.08, 0.2, 0.34, 0.5, 0.66 })
            {
                var brain = new ScriptedBrain(t => t.Has("the meeting notes") ? "done" : t.Request.Contains("yesterday") ? "ask \"Which one?\"" : "done");
                using var room = await Room.Open(Desk(), brain);
                await room.Say("Onyx, open the thing from yesterday");
                await room.Idle();
                Expect(await room.Rig.Get(e => e.Question) == "Which one?", "no question");
                await room.Say("we should go home soon", typed);
                await room.Rig.Say("the meeting notes");
                await room.Quiet(3);
                await room.Say("Onyx, what is the weather today");
                await room.Idle();
                if (!room.Asked.Any(a => a.Contains("weather"))) lost.Add($"{typed:0.00} s after the talk");
            }
            Same(Array.Empty<string>(), lost, "lost when the box answered");
        });

        await on.Story("a question answered in the typed box: what is said after it is no answer any more", async () =>
        {
            using var room = await Room.Open(Desk(), new(t => t.Has("You asked the owner") || t.Request.StartsWith("shall", StringComparison.Ordinal) ? "done" : "ask \"Which one?\""));
            await room.Rig.Say("open the thing from yesterday");
            await room.Say("shall we go and eat", 0.2);
            await room.Rig.Say("the first one");
            await room.Quiet(2);
            await room.Idle();
            Same(new[] { true, false }, room.Rig.Brain.Turns.Skip(1).Select(t => t.Has("You asked the owner")), "taken as answers: " + string.Join(" | ", room.Asked));
        });

        await on.Story("a short stop: what waits for the owner is not let go before the word was read", async () =>
        {
            using var room = await Room.Open(Desk(), new(_ => new TaskCompletionSource<string>().Task));
            async Task Run()
            {
                await room.Say("Onyx, write a note about the meeting");
                await room.Rig.Until(e => e.Running, "the request to run");
                room.Held.Clear();
            }
            await Run();
            await room.Say("stop", 0.3);
            Expect(!await room.Rig.Get(e => e.Running), "it still runs");
            await Run();
            // No word, so nothing comes of it.
            await room.Noise(0.3);
            await room.Quiet(1);
            Same(new[] { (true, false), (false, false) }, room.Held, "told of a cough");
            // In a call nobody knows whether talk is for it, so nothing waits for that.
            room.Held.Clear();
            room.Around = new(true, false, false);
            await room.Quiet(1);
            await room.Say("we could go there", 0.3);
            Same(Array.Empty<(bool, bool)>(), room.Held, "told of talk in a call");
            await room.Quiet(2);
            room.Around = new(false, false, true);
            await room.Quiet(1);
            // After the name it waits for the words.
            await room.Say("Onyx.", 0.5);
            room.Held.Clear();
            await room.Say("stop", 0.3);
            Expect(!await room.Rig.Get(e => e.Running), "it still runs after the name");
            Same(new[] { (true, false), (false, true) }, room.Held, "told until it stopped");
            await Run();
            // The key comes up right after the word, before anything was read.
            await room.Rig.Do(e => { room.Held.Clear(); room.Mic.Hold(); e.BeginListening(); });
            await room.Say("stop", 0.14);
            await room.Rig.Do(_ => room.Mic.Release());
            Same(new[] { (true, false), (false, true) }, room.Held, "told of the talk key");
        });

        await on.Story("words after the name that came out as um are asked for again, and those of anybody else are not", async () =>
        {
            foreach (var lost in new[] { new Reading("um", Lost: true), new Reading("") })
            {
                using var room = await Room.Open(Desk());
                room.Hears = words => words.Contains("Onyx") || words.Contains("weather") ? new(words) : lost;
                for (int i = 0; i < 4; i++) await room.Say("mumble mumble mumble", 3);
                Same(Array.Empty<string>(), room.Rig.Shown, "shown to talk that was not for it");
                await room.Say("Onyx.");
                for (int i = 0; i < 4; i++) await room.Say("mumble mumble mumble", 3);
                // The pill also shows the words while they are said.
                Same(new[] { "Yes?", "Say that again?", "I still did not catch that." }, room.Rig.Shown.Where(s => s != "um"), "shown");
                await room.Say("Onyx, what is the weather today");
                await room.Idle();
                // A short um of the owner is no lost sentence, and they go on after it.
                await room.Say("Onyx.");
                var told = room.Rig.Shown.Count(s => s != "um");
                room.Hears = _ => new("um");
                await room.Say("um", 3);
                Expect(room.Rig.Shown.Count(s => s != "um") == told, "it answered an um: " + string.Join(" | ", room.Rig.Shown));
                room.Hears = words => words.Contains("Onyx") ? new(words) : lost;
                await room.Say("mumble mumble mumble", 3);
                Expect(room.Rig.Shown[^1] == "Say that again?", "shown: " + string.Join(" | ", room.Rig.Shown));
                // A knock on the table is no speech.
                await room.Quiet(9);
                var shown = room.Rig.Shown.Count;
                await room.Noise(0.1);
                await room.Noise(0.02);
                await room.Quiet(2);
                Expect(room.Rig.Shown.Count == shown, "it answered a knock");
            }
        });

        await on.Story("a microphone that hums louder than the owner talks still hears them", async () =>
        {
            foreach (var hum in new Func<long, float>[] { _ => 0.2f, i => 0.1f * (float)Math.Sin(2 * Math.PI * 20 * i / 16000) })
            {
                using var room = await Room.Open(Desk());
                room.Hum = hum;
                await room.Quiet(4);
                await room.Say("Onyx, what is the weather today");
                await room.Idle();
                Same(new[] { "what is the weather today" }, room.Asked, "requests");
            }
        });

        await on.Story("a call is told from a sound mixer, and a headset from speakers", () =>
        {
            const string mine = "mic", calls = "calls", stream = "stream", chat = "chat", headset = "headset";
            bool Call((string, uint)[] recording, params (string, uint)[] playing) => OtherSound.Calls(recording, playing, new[] { mine, calls });
            Expect(Call(new[] { (mine, 7u) }) && Call(new[] { (calls, 7u) }), "a call on the same microphone");
            Expect(Call(new[] { (headset, 7u) }, (headset, 7u)), "a call on another microphone");
            Expect(!Call(Array.Empty<(string, uint)>(), (headset, 7u)), "music is no call");
            Expect(!Call(new[] { (stream, 9u), (chat, 9u) }, (headset, 9u)), "a mixer is no call");
            Expect(!Call(new[] { (stream, 9u) }), "a recorder that plays nothing is no call");
            const string pc = "00000000-0000-0000-ffff-ffffffffffff";
            Expect(OtherSound.InTheRoom(1, "monitor", new[] { headset }) && OtherSound.InTheRoom(1, pc, new[] { pc }) && OtherSound.InTheRoom(1, null, new string?[] { null }), "speakers");
            Expect(!OtherSound.InTheRoom(1, headset, new[] { "camera", headset }) && !OtherSound.InTheRoom(3, "x", new[] { headset }) && !OtherSound.InTheRoom(5, pc, new[] { pc }), "headphones");
            return Task.CompletedTask;
        });

        await on.Story("one failed reading loses no request", async () =>
        {
            foreach (var bad in new[] { 1, 2 })
            {
                using var room = await Room.Open(Desk());
                var whole = 0;
                room.Hears = words => words == "Onyx, what is the weather today" && ++whole == bad ? throw new InvalidOperationException("the card was reset") : new(words);
                await room.Say("Onyx, what is the weather today");
                await room.Idle();
                Same(new[] { "what is the weather today" }, room.Asked, $"requests, reading {bad} failed");
            }
        });

        await on.Story("one failed reading of the talk key loses no words, and an engine that was left out comes back by itself", async () =>
        {
            HearingChecks.PretendInstalled();
            var (alone, beside, loads, bad) = (SpeechSetup.AgainAlone, SpeechSetup.AgainBeside, 0, 1);
            SpeechSetup.Retry(SpeechEngine.Parakeet);
            (SpeechSetup.Preferred, SpeechSetup.AgainAlone) = (SpeechEngine.Parakeet, TimeSpan.FromMilliseconds(300));
            try
            {
                using var speech = new Speech((engine, _) => { Interlocked.Increment(ref loads); return new Card(engine, () => Interlocked.Decrement(ref bad) >= 0, (_, _) => Task.FromResult(new Reading("open the mail"))); });
                var sound = Enumerable.Range(0, 16000).Select(i => i % 2 == 0 ? 0.1f : -0.1f).ToArray();
                Expect((await speech.Read(sound, "base.en", default, key: true)).Text == "open the mail", "the words were lost with the first failure");
                Expect(loads == 2 && SpeechSetup.Status is { Ready: true, Error: null }, $"{loads} loads, {SpeechSetup.Status}");
                // The card is full for a while.
                bad = 3;
                try { await speech.Read(sound, "base.en", default, key: true); throw new Unexpected("a dead engine read something"); } catch (OnyxError) { }
                Expect(!SpeechSetup.Status.Ready, "a dead engine still counts");
                var before = loads;
                for (var n = 0; n < 200 && !(SpeechSetup.Status.Ready && loads > before); n++) await Task.Delay(20);
                Expect(SpeechSetup.Status.Ready && loads > before, "the engine was not loaded again by itself");
                // The third failure comes at its first real sound: it waits longer then, and works after that.
                try { await speech.Read(sound, "base.en", default); } catch (OnyxError) { }
                Expect(!SpeechSetup.Status.Ready, "it had no second pause");
                for (var n = 0; n < 200 && !SpeechSetup.Status.Ready; n++) await Task.Delay(20);
                Expect((await speech.Read(sound, "base.en", default)).Text == "open the mail" && SpeechSetup.Status is { Ready: true, Error: null } && !SpeechSetup.Suspect(SpeechEngine.Parakeet), "it does not work again: " + SpeechSetup.Status);
            }
            finally { (SpeechSetup.AgainAlone, SpeechSetup.AgainBeside) = (alone, beside); SpeechSetup.Retry(SpeechEngine.Parakeet); }
        });

        await on.Story("an engine that fails again and again: the other one takes over, and without one the pill says so", async () =>
        {
            HearingChecks.PretendInstalled();
            using (var file = File.Create(SpeechSetup.PathOf(SpeechModels.WhisperBase, SpeechModels.WhisperBase.Files[0]))) file.SetLength(SpeechModels.WhisperBase.Size);
            using var room = await Room.Open(Desk());
            var (dead, loads) = (new HashSet<SpeechEngine> { SpeechEngine.Whisper }, new List<SpeechEngine>());
            SpeechSetup.Preferred = SpeechEngine.Whisper;
            try
            {
                using var speech = new Speech((engine, _) => { lock (loads) loads.Add(engine); return new Card(engine, () => dead.Contains(engine), room.Read); });
                room.Through = (sound, token) => speech.Read(sound, "base.en", token);
                room.Trouble = () => SpeechSetup.Status.Trouble;
                foreach (var words in new[] { "Onyx, what is the weather today", "Onyx, and what about tomorrow" }) { await room.Say(words); await room.Idle(); }
                Same(new[] { "what is the weather today", "and what about tomorrow" }, room.Asked, "requests");
                Expect(loads.Count(l => l == SpeechEngine.Whisper) <= 2 && loads.Count(l => l == SpeechEngine.Parakeet) == 1, "loaded: " + string.Join(", ", loads));
                Expect(room.Status == "Listening" && SpeechSetup.Status is { Active: SpeechEngine.Parakeet, Error: not null }, $"{room.Status}, {SpeechSetup.Status}");

                // Now the last one fails too.
                lock (dead) dead.Add(SpeechEngine.Parakeet);
                var before = loads.Count;
                for (int i = 0; i < 4; i++) await room.Say("Onyx, open the mail from Sara", 3);
                const string says = "Speech does not work. Open the settings.";
                Expect(room.Status == says && !room.Rig.Shown.Contains("Say that again?"), $"status “{room.Status}”, shown: {string.Join(" | ", room.Rig.Shown)}");
                Expect(loads.Count <= before + 1 && room.Asked.Count() == 2, $"loaded {loads.Count - before} times more, asked {string.Join(" | ", room.Asked)}");

                dead.Clear();
                SpeechSetup.Retry(SpeechEngine.Parakeet);
                await room.Quiet(1);
                Expect(room.Status == "Listening", "status after it works again: " + room.Status);
                await room.Say("Onyx, open the mail from Sara");
                await room.Idle();
                Expect(room.Asked.Last() == "open the mail from Sara", "asked: " + string.Join(" | ", room.Asked));
            }
            finally { SpeechSetup.Retry(SpeechEngine.Whisper); SpeechSetup.Retry(SpeechEngine.Parakeet); SpeechSetup.Preferred = SpeechEngine.Parakeet; }
        });

        await on.Story("a breath after the name, and the reading of it is there only when they have gone on", async () =>
        {
            var lost = new List<string>();
            foreach (var decode in new[] { 0.04, 0.4, 0.9, 1.5 })
                foreach (var gap in new[] { 0.2, 0.4, 0.7 })
                {
                    using var room = await Room.Open(Desk());
                    room.Decode = decode;
                    await room.Say("Onyx,", gap);
                    await room.Say("what is the weather in the town today", 6);
                    await room.Idle();
                    if (!room.Asked.Distinct().SequenceEqual(new[] { "what is the weather in the town today" })) lost.Add($"{gap} s, reading {decode} s: asked [{string.Join(", ", room.Asked)}]");
                }
            Expect(lost.Count == 0, "a breath after the name lost the request: " + string.Join("; ", lost));
        });

        await on.Story("the name with a breath after it, and read wrong alone: the request comes all the same", async () =>
        {
            foreach (var gap in new[] { 0.4, 0.7, 1.2 })
            {
                using var room = await Room.Open(Desk(new FakeWindow("Discord", "discord.exe")));
                room.Hears = words => new(words == "Onyx," ? "Alex." : words);
                await room.Say("Onyx,", gap);
                await room.Say("open Discord", 2);
                await room.Idle();
                Same(new[] { "open Discord" }, room.Did, $"steps, {gap} s between them");
            }
        });

        await on.Story("a request of more than 40 s arrives whole, with and without a breath in it", async () =>
        {
            foreach (var (breath, count) in new[] { (0.34, 150), (0.04, 150), (0.34, 265) })
            {
                using var room = await Room.Open(Desk());
                room.Hears = words => new(words, words + " maybe");
                var requests = LogRows.All().Count;
                var said = Enumerable.Range(1, count).Select(n => n.ToString()).ToList();
                await room.Say("Onyx,", 0.04);
                foreach (var part in said.Chunk(12)) await room.Say(string.Join(" ", part), breath);
                await room.Quiet(3);
                await room.Idle();
                // The other turns are early plans.
                Same(said, room.Asked.Last().Split(' '), $"{count} words, breath {breath}");
                Expect(!room.Rig.Brain.Turns[^1].Has("Another reading"), "a second reading of the last part alone went along");
                Expect(LogRows.All().Count == requests + 1, $"{LogRows.All().Count - requests} requests of {count} words, breath {breath}");
                await room.Say("Onyx, what is the weather today");
                await room.Idle();
                Expect(room.Asked.Last() == "what is the weather today", "the next one: " + room.Asked.Last());
            }
        });

        await on.Story("minutes of music or of talk without a pause are no request, and the talk of a video is only for the AI to tell", async () =>
        {
            static async Task Play(Room room, int count) { foreach (var part in Enumerable.Range(1, count).Select(n => "la" + n).Chunk(12)) await room.Say(string.Join(" ", part), 0.34); }
            var requests = LogRows.All().Count;
            using var music = await Room.Open(Desk());
            music.Hears = _ => new("oh baby");
            await Play(music, 165);
            using var call = await Room.Open(Desk());
            call.Around = new(true, false, false);
            await Play(call, 165);
            await call.Quiet(3);
            using var talk = await Room.Open(Desk());
            await talk.Say("Onyx,", 0.04);
            await Play(talk, 300);
            Expect(LogRows.All().Count == requests, "a request ran: " + string.Join(" | ", new[] { music, call, talk }.Select(r => string.Join(", ", r.Asked))));
            // A pause ends the last bit of the song, and that is all there is of it.
            await music.Quiet(3);
            await music.Idle();
            Expect(!music.Asked.Any(a => a.Contains("baby oh")), "minutes of music as one request: " + string.Join(" | ", music.Asked));
            Expect(talk.Rig.Shown.Contains("That was too long. Say it in parts.") && !music.Rig.Shown.Any(s => s.Contains("too long") || s.Contains("again")) && !call.Rig.Shown.Any(), $"shown: {string.Join(" | ", talk.Rig.Shown.Where(s => !s.Contains("la")))}; music {string.Join(" | ", music.Rig.Shown)}; call {string.Join(" | ", call.Rig.Shown)}");
            // Without the name nobody but the AI can tell whether the owner or the video said it.
            using var video = await Room.Open(Desk());
            video.Around = new(false, true, true);
            await Play(video, 165);
            await video.Quiet(3);
            await video.Idle();
            Expect(video.Asked.Count() <= 1 && !video.Rig.Shown.Any() && !video.Did.Any() && video.Louds == 0, $"{video.Asked.Count()} requests out of the video, shown {string.Join(" | ", video.Rig.Shown)}, did {string.Join(", ", video.Did)}");
        });

        await on.Story("a Bluetooth microphone is open only while it is needed, and is not called dead for it", async () =>
        {
            foreach (var bus in new[] { "BTHHFENUM", "BTHENUM", "BTHLEENUM" }) Expect(Mic.Bluetooth(bus), bus);
            foreach (var bus in new[] { "USB", "HDAUDIO", "SWD", "", null }) Expect(!Mic.Bluetooth(bus), "no Bluetooth: " + bus);
            Expect(!Mic.Kept(preRoll: true, needed: false, bluetooth: true) && Mic.Kept(true, true, true) && Mic.Kept(true, false, false) && !Mic.Kept(false, true, false), "when it is kept open");
            using var room = await Room.Open(Desk(), on: false);
            room.Resting = true;
            await room.Dead(300);
            Expect(room.Restarts == 0 && room.Status is null, $"{room.Restarts} restarts, {room.Status}");
            // Hands-free needs it. It has its usual 3 s to give sound.
            room.Settings.OpenMic = true;
            room.Resting = false;
            await room.Dead(2);
            Expect(room.Restarts == 0 && room.Status == "Listening", $"{room.Restarts} restarts, {room.Status}");
            await room.Say("what is the weather today");
            await room.Idle();
            Expect(room.Rig.Brain.Turns.Count == 1, "requests: " + string.Join(" | ", room.Asked));
        });

        await on.Story("the talk key: quiet with the key still down, the words are there; not on the last word, after more words or for another voice", async () =>
        {
            using var room = await Room.Open(Desk());
            Task<string?> Ready() => room.Rig.Get(_ => room.Mic.Ready?.Text);
            await room.Rig.Do(e => { room.Mic.Hold(); e.BeginListening(); });
            await room.Say("open the mail", 0.2);
            Expect(await Ready() is null, "0.2 s after the last word: " + await Ready());
            await room.Quiet(0.4);
            Expect(await Ready() == "open the mail", "0.6 s after the last word: " + await Ready());
            await room.Say("from Sara", 0.1);
            Expect(await Ready() is null, "they went on, and the old words still count: " + await Ready());
            await room.Quiet(0.5);
            Expect(await Ready() == "open the mail from Sara", "all of it: " + await Ready());
            var reads = room.Reads;
            await room.Quiet(2);
            Expect(room.Reads == reads && await Ready() == "open the mail from Sara", $"{room.Reads - reads} more readings in the quiet");
            await room.Rig.Do(e => { room.Mic.Release(); e.EndListening(null); });
            Expect(await Ready() is null, "the key is up: " + await Ready());
            foreach (var (why, hears) in new (string, Func<string, Reading>)[] { ("another voice", w => new(w, Who: Whose.Other)), ("a voice too short to know", w => new(w, Who: Whose.Unsure)), ("no word that means anything", w => new(w, Lost: true)), ("no words", _ => new("")) })
            {
                room.Hears = hears;
                await room.Rig.Do(e => { room.Mic.Hold(); e.BeginListening(); });
                await room.Say("delete the mail", 1);
                Expect(await Ready() is null, $"{why}: {await Ready()}");
                await room.Rig.Do(e => { room.Mic.Release(); e.EndListening(null); });
            }
            Same(Array.Empty<string>(), room.Did, "steps");
        });

        await on.Story("the talk key over its own voice: words that were said before it was silent are in the recording only, so that is read", async () =>
        {
            using var room = await Room.Open(Desk());
            room.Speaking = (true, "The weather is fine.");
            await room.Quiet(0.5);
            await room.Rig.Do(e => { room.Mic.Hold(); e.BeginListening(); });
            room.Speaking = room.Speaking with { Now = false };
            await room.Say("don't send the letter", 0.6);
            Expect(await room.Rig.Get(_ => room.Mic.Ready?.Text) is null or "don't send the letter", "only a part of it counts: " + await room.Rig.Get(_ => room.Mic.Ready?.Text));
            // The next hold has all of its sound again.
            await room.Rig.Do(e => { room.Mic.Release(); e.EndListening(null); });
            await room.Quiet(1);
            await room.Rig.Do(e => { room.Mic.Hold(); e.BeginListening(); });
            await room.Say("open the mail", 0.6);
            Expect(await room.Rig.Get(_ => room.Mic.Ready?.Text) == "open the mail", "it is read once more: " + await room.Rig.Get(_ => room.Mic.Ready?.Text));
        });

        await on.Story("the talk key: a request that was being said to hands-free belongs to it, and nothing acts before it is up", async () =>
        {
            using var room = await Room.Open(Desk());
            Func<string, Times>? times = null;
            await room.Rig.Do(e => { room.Mic.Hold(); e.BeginListening(); });
            await room.Say("mute", 3);
            await room.Say("stop", 3);
            Same(Array.Empty<string>(), room.Did, "steps with the key down");
            Expect(room.Reads >= 4, $"{room.Reads} readings with the key down");
            await room.Rig.Do(e => { times = room.Mic.Release(); e.EndListening(null); });
            await room.Quiet(3);
            Same(Array.Empty<string>(), room.Did, "steps after it");
            var t = times!("mute stop");
            Expect(t.Same && t.Voice < t.T && t.T < t.Read1 && t.Read1 < t.Read2 && t.Read2 < t.Words && t.Partials > 0, "times: " + t);
            // The dictation key: nothing is read along.
            var reads = room.Reads;
            await room.Rig.Do(_ => room.Mic.Hold(dictate: true));
            await room.Say("dear Sara", 1);
            await room.Rig.Do(_ => room.Mic.Release());
            await room.Quiet(2);
            Expect(room.Reads == reads, "dictation was read as a request");
        });

        await on.Story("dictation types what was said: no Return, no password, no AI", async () =>
        {
            var notepad = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"), new Target("password", "Password"), new Target("button", "OK"));
            using var rig = await Rig.Start(new FakeDesk(notepad), new ScriptedBrain(_ => "done"));
            async Task Dictate(string words)
            {
                await rig.Do(e => e.BeginDictation());
                Expect(await rig.Get(e => e.Status == "Dictating" && e.Visible), "the pill does not show it");
                await (await rig.Get(e => e.Dictate(words)));
            }
            notepad.Focus = notepad.Shows[0];
            await Dictate("Dear Sara,\nI will come.\tSee you.\r\n");
            Expect(notepad.Typed == "Dear Sara, I will come. See you.", "typed: " + notepad.Typed);
            Same(new[] { "type Dear Sara, I will come. See you." }, rig.Desk.Did, "steps");
            foreach (var (focus, words, says) in new[] { (notepad.Shows[1], "secret", "I never type into password fields."), (notepad.Shows[2], "hello", "Click into a text field first."), (null, "hello", "Click into a text field first."),
                (notepad.Shows[0], "sudo rm -rf", "That text is a dangerous shell command."), (notepad.Shows[0], " \n", "I did not catch that. Try again.") })
            {
                notepad.Focus = focus;
                await Dictate(words);
                Expect(await rig.Get(e => e.Status) == says, $"“{words}”: {await rig.Get(e => e.Status)}");
            }
            Expect(rig.Desk.Did.Count == 1 && rig.Brain.Turns.Count == 0, "steps: " + string.Join(", ", rig.Desk.Did));
            // The owner presses a shortcut while the words go out.
            notepad.Focus = notepad.Shows[0];
            rig.Desk.On = _ => throw new TookOver(8);
            await Dictate("Dear Sara");
            rig.Desk.On = null;
            Expect(!await rig.Get(e => e.Listening) && await rig.Get(e => e.Status) == "You used the keyboard or mouse, so I stopped typing.", "after a shortcut: " + await rig.Get(e => $"{e.Status}, listening {e.Listening}"));
            // A stop in the middle keeps the rest from being typed.
            notepad.Focus = notepad.Shows[0]; notepad.Typed = "";
            var typing = await rig.Get(e => e.Dictate(new string('a', 400)));
            await Task.Delay(60);
            await rig.Do(e => e.Stop());
            await typing;
            Expect(notepad.Typed.Length < 400, "it typed on after the stop");
        });

        await on.Story("dictation stops no request, and the words go where the cursor was, not into a window that the request opened", async () =>
        {
            var thought = new TaskCompletionSource<string>();
            var notepad = new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"));
            var mail = new FakeWindow("Mail", "mail.exe", new Target("textarea", "Reply"));
            notepad.Focus = notepad.Shows[0]; mail.Focus = mail.Shows[0];
            using var rig = await Rig.Start(new FakeDesk(notepad, mail), new ScriptedBrain(_ => thought.Task));
            await rig.Do(e => e.Heard("reply to Sara", openMic: true));
            await rig.Until(e => e.Running && rig.Brain.Turns.Count == 1, "the request to think");
            await rig.Do(e => e.BeginDictation());
            Expect(await rig.Get(e => e.Running && e.Listening && e.Status == "Dictating"), "the request was stopped, or the pill is wrong: " + await rig.Get(e => e.Status));
            thought.SetResult("open \"Mail\"\ndone");
            await Task.Delay(300);
            await (await rig.Get(e => e.Dictate("my private note")));
            Expect(notepad.Typed == "my private note" && mail.Typed == "", $"notepad “{notepad.Typed}”, mail “{mail.Typed}”");
        });
    }
}
