using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>
        /// A microphone that Windows seems to have: buffers of 20 ms go through <see cref="Mic"/> itself, so every gate on the way is part of the check. Each command
        /// has a loudness of its own, and the reader knows it by that. So it is seen which sound became which request, and which was lost, came twice or came unasked.
        /// </summary>
        private sealed class Speaker(App app, IReadOnlyList<string> commands) : IDisposable
        {
            private readonly Mic mic = (Mic)Get(app.Main, "mic")!;
            private readonly Thread thread = null!;
            private readonly Queue<float> line = new();
            private volatile bool over, dead;
            public const float Quiet = 0.0008f;
            public static float Loud(int n) => 0.10f + n * 0.01f;

            /// <summary>Main as it starts, with this microphone, and the sound card that never waits for anybody.</summary>
            public static async Task<Speaker> On(App app, bool openMic, params string[] commands)
            {
                app.Settings.OpenMic = openMic; app.Settings.Save();
                app.Ear.Names = commands;
                Call(app.Main, "StartOpenMic");
                ((OtherSound)Get(app.Main, "other")!).Dispose();
                var s = new Speaker(app, commands);
                new Thread(s.Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
                await app.Until(() => app.Main.Microphone.Live, "the microphone does not work at the start: " + app.Main.Microphone);
                await Task.Delay(300);
                return s;
            }

            private void Run()
            {
                var (clock, sent) = (Stopwatch.StartNew(), 0L);
                while (!over)
                {
                    if (clock.ElapsedMilliseconds < sent * 20) { Thread.Sleep(2); continue; }
                    sent++;
                    float level;
                    lock (line) level = line.Count > 0 ? line.Dequeue() : Quiet;
                    var piece = new float[Piece];
                    for (var i = 0; i < Piece; i++) piece[i] = i % 2 == 0 ? level : -level;
                    if (dead || Get(mic, "capture") is not { } stream) continue;
                    Call(mic, "OnData", stream, new WaveInEventArgs(MemoryMarshal.AsBytes(piece.AsSpan()).ToArray(), Piece * 4));
                }
            }

            /// <summary>It is there, and sends nothing at all, not even silence.</summary>
            public bool Dead { set => dead = value; }
            public void Dispose() => over = true;

            /// <summary>Says a command, and comes back when the last sound of it has left the mouth.</summary>
            public Task Say(string command, double seconds = 0.7) => Say(commands.ToList().IndexOf(command), seconds);
            private async Task Say(int n, double seconds)
            {
                lock (line) for (var i = 0; i < seconds * 50; i++) line.Enqueue(Loud(n));
                await Said();
            }
            public async Task Said() { while (true) { lock (line) if (line.Count == 0) return; await Task.Delay(5); } }

            public void Down(string by = "key") { if (by == "button") app.Main.Hold(true); else Call(app.Main, "Press", "key", false); }
            public void Up(string by = "key") { if (by == "button") app.Main.Hold(false); else Call(app.Main, "LetGo", "key", true); }
        }

        private static ScriptedBrain Notes() => new(_ => "say \"Noted.\"\ndone");
        private static string[] Asked(App app) => app.Brain.Turns.Select(t => t.Request).ToArray();
        private static async Task Settled(App app, double seconds = 2.2) { await Task.Delay(TimeSpan.FromSeconds(seconds)); await app.Until(() => !app.Engine.Running, "a request does not end"); }

        /// <summary>How the owner is listened to: one hold is one request, nothing outside a hold is one, and whatever stops the microphone says so and never changes the mode.</summary>
        internal sealed class Holds : ICheck
        {
            public string Name => "holds";

            public async Task Run(Headless on, string folder)
            {
                const string Weather = "what is the weather today", Letter = "write a letter to my landlord", Time = "what is the time in Tokyo";

                await on.Story("Push to Talk: one hold is one request, with a key that repeats and the button beside it, and its last syllable is in it", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, false, Weather, Letter);
                    Expect(app.Main.Microphone.Title == "Ready to hold", "at rest it says " + app.Main.Microphone.Title);
                    s.Down();
                    await Task.Delay(200);
                    Expect(app.Main.Microphone.Title == "Listening", "while it is held it says " + app.Main.Microphone.Title);
                    var say = s.Say(Weather);
                    for (var i = 0; i < 8; i++) { await Task.Delay(35); s.Down(); }
                    Expect(app.Main.Microphone.Title == "Hearing speech", "while the owner speaks it says " + app.Main.Microphone.Title);
                    s.Down("button"); s.Up("button");
                    await say;
                    s.Up();
                    await Settled(app);
                    Same(new[] { Weather }, Asked(app), "requests after one hold");
                    // The key comes up 150 ms before the word ends.
                    s.Down("button");
                    await Task.Delay(150);
                    var last = s.Say(Letter, 0.6);
                    await Task.Delay(450);
                    s.Up("button");
                    await last;
                    await Settled(app);
                    Same(new[] { Weather, Letter }, Asked(app), "requests after the button");
                    Expect(app.Ear.Longest(1) > 0.55, $"only {app.Ear.Longest(1):0.00} s of 0.60 s were read: the end was cut");
                    Expect(!app.Settings.OpenMic, "the mode changed by itself");
                }));

                await on.Story("Push to Talk: what is said before, between and after the holds is no request, and a tap is none either", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, false, Weather, Letter);
                    await s.Say(Weather, 1.2);
                    await Settled(app);
                    s.Down(); await Task.Delay(600); s.Up();
                    await Settled(app, 1);
                    await s.Say(Letter, 1.2);
                    s.Down(); await Task.Delay(90); s.Up();
                    await Settled(app);
                    Expect(Asked(app).Length == 0, "it acted on " + string.Join(" | ", Asked(app)));
                }));

                await on.Story("Push to Talk: two holds right after each other are two requests, in their order", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, false, Weather, Letter, Time);
                    foreach (var command in new[] { Weather, Letter, Time })
                    {
                        s.Down();
                        await Task.Delay(200);
                        await s.Say(command, 0.5);
                        s.Up();
                        // Shorter than the tail of the hold before.
                        await Task.Delay(40);
                    }
                    await Settled(app, 3);
                    Same(new[] { Weather, Letter, Time }, Asked(app), "requests");
                }));

                await on.Story("Push to Talk: a tap right after a hold does not take the request of that hold with it", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, false, Weather);
                    s.Down();
                    await Task.Delay(200);
                    await s.Say(Weather, 0.6);
                    s.Up();
                    await Task.Delay(40);
                    s.Down(); await Task.Delay(30); s.Up();
                    await Settled(app, 2);
                    Same(new[] { Weather }, Asked(app), "requests");
                }));

                // A hundred in all. Four stories, so that they can run beside each other (STORY_PART).
                for (var n = 0; n < 4; n++)
                {
                    var seed = n;
                    await on.Story($"Push to Talk: 25 holds in every rhythm, none lost and none twice ({seed + 1} of 4)", () => Wired(Notes(), async app =>
                    {
                        var says = new[] { Weather, Letter, Time, "open the calendar", "take a note" };
                        using var s = await Speaker.On(app, false, says);
                        var (random, wanted, how, told, began) = (new Random(seed), new List<string>(), new List<string>(), new List<string>(), Stopwatch.GetTimestamp());
                        Action<string, object?, long> hear = (what, facts, at) => { lock (told) told.Add($"{Stopwatch.GetElapsedTime(began, at).TotalMilliseconds:0} {what} {facts}"); };
                        Trail.Told += hear;
                        for (var i = 0; i < 25; i++)
                        {
                            var (command, by) = (says[(i + seed) % says.Length], random.Next(3) == 0 ? "button" : "key");
                            // How long after the press they begin, how long they speak, how long they hold on after it, and how soon the next one comes.
                            var (wait, speak, on2, gap, tap) = (random.Next(0, 300), random.Next(35, 95) / 100.0, random.Next(0, 160), random.Next(4) == 0 ? random.Next(300, 900) : random.Next(30, 200), random.Next(6) == 0);
                            how.Add($"{i}: {by}, {wait} ms, {speak:0.00} s, {on2} ms, then {gap} ms{(tap ? " and a tap" : "")}");
                            s.Down(by);
                            await Task.Delay(wait);
                            await s.Say(command, speak);
                            await Task.Delay(on2);
                            s.Up(by);
                            wanted.Add(command);
                            await Task.Delay(gap);
                            if (tap) { s.Down(); await Task.Delay(70); s.Up(); await Task.Delay(60); }
                        }
                        await Settled(app, 3);
                        Trail.Told -= hear;
                        var got = Asked(app);
                        if (Environment.GetEnvironmentVariable("HOLDS_TRAIL") is { } trail) lock (told) System.IO.File.WriteAllLines(trail, told);
                        Expect(wanted.SequenceEqual(got), $"{wanted.Count} holds became {got.Length} requests.\n  wanted {string.Join(" | ", wanted)}\n  got    {string.Join(" | ", got)}\n  {string.Join("\n  ", how)}");
                    }));
                }

                await on.Story("Push to Talk with a Bluetooth microphone: it is live only while the key is down, and never called live after that", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather);
                    app.Bluetooth = true;
                    app.Main.SetOpenMic(false);
                    Call(Get(app.Main, "mic")!, "Restart");
                    await app.Until(() => !app.Open && app.Main.Microphone is { Live: false, Title: "Ready to hold" }, "before the hold: " + app.Main.Microphone);
                    s.Down();
                    await app.Until(() => app.Main.Microphone is { Live: true }, "in the hold: " + app.Main.Microphone);
                    await s.Say(Weather, 0.6);
                    s.Up();
                    await Settled(app);
                    Same(new[] { Weather }, Asked(app), "requests");
                    await app.Until(() => !app.Open && app.Main.Microphone is { Live: false, Title: "Ready to hold" }, "after the hold: " + app.Main.Microphone);
                }));

                await on.Story("while the owner's voice is learned the screen says so and that the microphone is live", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather);
                    app.Main.LearnVoice();
                    Expect(app.Main.Learning is not null, "the lesson did not begin");
                    await app.Until(() => app.Main.Microphone is { Live: true } m && m.Why.StartsWith("Learning your voice", StringComparison.Ordinal), "it says " + app.Main.Microphone);
                    app.Main.LearnVoice();
                    await app.Until(() => app.Main.Microphone is { Live: true, Title: "Listening" }, "after it: " + app.Main.Microphone);
                }));

                await on.Story("Push to Talk: when the pointer is taken away, or the PC is muted, locked or put to sleep in the middle of a hold, nothing of it is a request", async () =>
                {
                    foreach (var (name, stops, back) in new (string, Action<App>, Action<App>)[]
                    {
                        ("pointer", a => a.Main.Hold(false, cancelled: true), _ => { }),
                        ("mute", a => a.Main.SetMuted(true), a => a.Main.SetMuted(false)),
                        ("lock", a => a.Message(Native.WM_WTSSESSION_CHANGE, Native.WTS_SESSION_LOCK), a => a.Message(Native.WM_WTSSESSION_CHANGE, 8)),
                        ("sleep", a => a.Message(Native.WM_POWERBROADCAST, Native.PBT_APMSUSPEND), a => a.Message(Native.WM_POWERBROADCAST, 7)),
                    })
                        await Wired(Notes(), async app =>
                        {
                            using var s = await Speaker.On(app, false, Weather, Letter);
                            s.Down("button");
                            await Task.Delay(200);
                            await s.Say(Weather, 0.6);
                            stops(app);
                            if (name != "pointer")
                            {
                                Expect(!app.Main.Microphone.Live && app.Main.Microphone.Does == (name == "mute" ? MicDoes.Muted : MicDoes.Paused), $"{name}: it says {app.Main.Microphone}");
                                await app.Until(() => !app.Open, name + ": the microphone stays open");
                            }
                            s.Up("button");
                            await s.Say(Letter, 0.6);
                            await Settled(app, 1);
                            Expect(Asked(app).Length == 0, $"{name}: it acted on {string.Join(" | ", Asked(app))}");
                            back(app);
                            await app.Until(() => app.Main.Microphone is { Live: true, Title: "Ready to hold" }, $"{name}, and back: {app.Main.Microphone}");
                            s.Down("button"); await Task.Delay(200); await s.Say(Letter); s.Up("button");
                            await Settled(app);
                            Same(new[] { Letter }, Asked(app), name + ": the hold after it");
                            Expect(!app.Settings.OpenMic, name + ": the mode changed by itself");
                        });
                });

                await on.Story("Open Mic: it goes on by itself after each request, and mute closes it until the owner takes that back", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather, Letter, Time);
                    Expect(app.Main.Microphone.Title == "Listening", "at rest it says " + app.Main.Microphone.Title);
                    await s.Say(Weather);
                    await Settled(app);
                    app.Main.SetMuted(true);
                    Expect(app.Main.Microphone.Does == MicDoes.Muted && Settings.Load() is { Muted: true, OpenMic: true }, $"muted: {app.Main.Microphone}, saved {Settings.Load().Muted}, Open Mic {Settings.Load().OpenMic}");
                    await app.Until(() => !app.Open, "muted, and the microphone stays open");
                    await s.Say(Letter);
                    // A hold says why it hears nothing.
                    s.Down(); await Task.Delay(400);
                    Expect(app.Engine.Status.Contains("muted", StringComparison.Ordinal), "a hold while it is muted says " + app.Engine.Status);
                    s.Up();
                    await Settled(app, 1);
                    Same(new[] { Weather }, Asked(app), "requests while it is muted");
                    app.Main.SetMuted(false);
                    await app.Until(() => app.Main.Microphone is { Live: true, Title: "Listening" }, "not muted any more: " + app.Main.Microphone);
                    await Task.Delay(300);
                    await s.Say(Time);
                    await Settled(app);
                    Same(new[] { Weather, Time }, Asked(app), "requests");
                }));

                await on.Story("a refusal by Windows is said with what to do, it is tried a few times only, and Try again brings it back in the same mode", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather);
                    var (mic, hands) = ((Mic)Get(app.Main, "mic")!, Get(app.Main, "hands")!);
                    app.Refuses = new UnauthorizedAccessException();
                    mic.Restart();
                    await app.Until(() => app.Main.Microphone.Does == MicDoes.Reconnecting, "Windows took the microphone back: " + app.Main.Microphone, 6);
                    Expect(app.Main.Microphone.Why.Contains("Privacy", StringComparison.Ordinal) && mic.Denied, "it does not say what to do: " + app.Main.Microphone.Why);
                    Put(hands, "tries", OpenMic.MostTries);
                    await app.Until(() => app.Main.Microphone is { Does: MicDoes.Unavailable, Retry: true }, "after the last try: " + app.Main.Microphone);
                    var tried = app.Opened;
                    await Task.Delay(1500);
                    Expect(app.Opened == tried, "it goes on trying after the last try");
                    app.Refuses = null;
                    app.Main.RetryMic();
                    await app.Until(() => app.Main.Microphone.Live, "Try again: " + app.Main.Microphone);
                    await Task.Delay(300);
                    await s.Say(Weather);
                    await Settled(app);
                    Same(new[] { Weather }, Asked(app), "requests after Try again");
                    Expect(app.Settings.OpenMic, "the mode changed by itself");
                }));

                await on.Story("the chosen microphone is unplugged: the default stands in for it and says so, and there is only one stream", () => Wired(Notes(), async app =>
                {
                    app.Settings.MicDevice = "Headset"; app.Devices.Add("Headset");
                    using var s = await Speaker.On(app, true, Weather, Letter);
                    var mic = (Mic)Get(app.Main, "mic")!;
                    Expect(app.Main.MicInUse == ("Headset", false), "it uses " + app.Main.MicInUse);
                    var old = Get(mic, "capture")!;
                    app.Devices.Remove("Headset");
                    Put(mic, "openedAt", 0L);
                    Call(mic, "Broke", old, new COMException("gone", unchecked((int)0x88890004)));
                    await app.Until(() => app.Main is { Microphone.Live: true, MicInUse: ("Desk microphone", true) }, "it does not go on with the default: " + app.Main.MicInUse);
                    // What the old stream still sends is not heard a second time.
                    Call(mic, "OnData", old, new WaveInEventArgs(new byte[Piece * 4], Piece * 4));
                    Expect(!ReferenceEquals(old, Get(mic, "capture")), "the old stream is still the open one");
                    await Task.Delay(300);
                    await s.Say(Weather);
                    await Settled(app);
                    // It is back.
                    app.Devices.Add("Headset");
                    Call(mic, "Reopen");
                    await app.Until(() => app.Main is { Microphone.Live: true, MicInUse: ("Headset", false) }, "it does not go back to the chosen one: " + app.Main.MicInUse);
                    await Task.Delay(300);
                    await s.Say(Letter);
                    await Settled(app);
                    Same(new[] { Weather, Letter }, Asked(app), "requests");
                }));

                await on.Story("Windows has another default microphone during a hold: the next words come from it, however the hold ended", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, false, Weather);
                    foreach (var (how, talks) in new[] { ("all of it was read with the key down", true), ("it was a tap", false) })
                    {
                        s.Down();
                        await Task.Delay(talks ? 250 : 30);
                        app.Devices.Insert(0, how);
                        Call(Get(app.Main, "mic")!, "Reopen");
                        if (talks) { await s.Say(Weather); await Task.Delay(800); Expect(((OpenMic)Get(app.Main, "hands")!).Ready is not null, "it was not read with the key down"); }
                        s.Up();
                        await app.Until(() => app.Main.MicInUse == (how, false), $"{how}: it stays on {app.Main.MicInUse}");
                        await Settled(app);
                    }
                    Same(new[] { Weather }, Asked(app), "requests");
                }));

                await on.Story("a microphone is lost in a hold and the next one has another rate: what was said before sounds as it did", () => Wired(Notes(), async app =>
                {
                    var mic = (Mic)Get(app.Main, "mic")!;
                    mic.PreRoll = true;
                    await app.Until(() => app.Open, "the microphone does not open");
                    Expect(mic.Begin(0), "no take");
                    // A second of a device with 48,000 samples in it, and then the made-up one with 16,000.
                    Put(mic, "rate", 48_000);
                    ((List<float>)Get(mic, "take")!).AddRange(Enumerable.Range(0, 48_000).Select(i => (float)(0.1 * Math.Sin(2 * Math.PI * 200 * i / 48_000))));
                    var before = app.Opened;
                    mic.Restart();
                    await app.Until(() => app.Opened > before && app.Open, "it does not open again");
                    var got = await mic.End();
                    Expect(got is { Audio.Length: > 15_900 and < 16_100 }, $"a second became {got?.Audio.Length / 16_000.0:0.00} s");
                    mic.PreRoll = false;
                }));

                await on.Story("a stream that is open and sends nothing is not called live, and silence is", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather);
                    await Task.Delay(3500);
                    Expect(app.Main.Microphone is { Live: true, Title: "Listening" }, "in silence it says " + app.Main.Microphone);
                    s.Dead = true;
                    await app.Until(() => !app.Main.Microphone.Live, "no buffer comes, and it says " + app.Main.Microphone, 6);
                }));

                await on.Story("the console stands still for a second and a half while the owner speaks: no word of it is lost, in either mode", async () =>
                {
                    foreach (var open in new[] { true, false })
                        await Wired(Notes(), async app =>
                        {
                            using var s = await Speaker.On(app, open, Weather);
                            if (!open) { s.Down(); await Task.Delay(200); }
                            var say = s.Say(Weather, 1.4);
                            await Task.Delay(100);
                            Thread.Sleep(1500);
                            await say;
                            if (!open) s.Up();
                            await Settled(app, 2.6);
                            Same(new[] { Weather }, Asked(app), $"requests, Open Mic {open}");
                            Expect(app.Ear.Longest(0) > 1.3, $"Open Mic {open}: only {app.Ear.Longest(0):0.00} s of 1.40 s were read");
                        });
                });
            }
        }
    }
}
