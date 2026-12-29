using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>
        /// The whole app for as long as SOAK_MINUTES says (else one minute): one thing after another goes wrong and comes back, and after each a command must be one request.
        /// Every ten seconds or so a row goes to the file that SOAK_ROWS names. SOAK_ONLY="mute|lock" keeps to these.
        /// </summary>
        internal sealed class Soak : ICheck
        {
            public string Name => "soak";
            // It measures its own process, and it can take hours.
            public bool Alone => true;

            [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, int kind);

            private const string Weather = "what is the weather today", Letter = "write a letter to my landlord", Time = "what is the time in Tokyo";

            private sealed record Row(double Minute, double Managed, double Private, int Handles, int Threads, int Gdi, int User);

            public async Task Run(Headless on, string folder)
            {
                var minutes = double.TryParse(Environment.GetEnvironmentVariable("SOAK_MINUTES"), CultureInfo.InvariantCulture, out var m) ? m : 1;
                await on.Story($"{minutes} minutes of faults: each command after one is one request, it never says that it listens when it cannot, and nothing piles up", () =>
                {
                    var broken = 0;
                    var brain = new ScriptedBrain(_ => Interlocked.Decrement(ref broken) >= 0 ? throw new BrainError("Claude: overloaded") : "say \"Noted.\"\ndone");
                    return Wired(brain, async app =>
                    {
                        app.Settings.MicDevice = "Headset"; app.Devices.Add("Headset");
                        using var s = await Speaker.On(app, true, Weather, Letter, Time);
                        app.Main.OpenDeck();
                        var mic = (Mic)Get(app.Main, "mic")!;
                        var deck = (Window)Get(app.Main, "deck")!;
                        async Task Lock(bool gone) { app.Message(Native.WM_WTSSESSION_CHANGE, gone ? Native.WTS_SESSION_LOCK : 8); await Task.Delay(gone ? 300 : 0); }
                        async Task Sleep(bool gone) { app.Message(Native.WM_POWERBROADCAST, gone ? Native.PBT_APMSUSPEND : 7); await Task.Delay(gone ? 300 : 0); }
                        void Gone() { Put(mic, "openedAt", 0L); Call(mic, "Broke", Get(mic, "capture")!, new COMException("gone", unchecked((int)0x88890004))); }
                        var faults = new (string Name, Func<Task> Do, Func<Task> Back)[]
                        {
                            ("nothing", () => Task.CompletedTask, () => Task.CompletedTask),
                            ("mute", async () => { app.Main.SetMuted(true); await Task.Delay(300); }, () => { app.Main.SetMuted(false); return Task.CompletedTask; }),
                            ("lock", () => Lock(true), () => Lock(false)),
                            ("sleep", () => Sleep(true), () => Sleep(false)),
                            ("unplugged", async () => { app.Devices.Remove("Headset"); Gone(); await Task.Delay(500); }, () => { app.Devices.Add("Headset"); Call(mic, "Reopen"); return Task.CompletedTask; }),
                            ("no microphone at all", async () => { app.Devices.Clear(); Gone(); await Task.Delay(500); }, () => { app.Devices.AddRange(["Desk microphone", "Headset"]); app.Main.RetryMic(); return Task.CompletedTask; }),
                            ("Windows refuses", async () => { app.Refuses = new UnauthorizedAccessException(); mic.Restart(); await Task.Delay(500); }, () => { app.Refuses = null; app.Main.RetryMic(); return Task.CompletedTask; }),
                            ("no buffer comes", async () => { s.Dead = true; await app.Until(() => !app.Main.Microphone.Live, "no buffer comes, and it says " + app.Main.Microphone, 6); }, () => { s.Dead = false; app.Main.RetryMic(); return Task.CompletedTask; }),
                            ("the AI fails", () => { Volatile.Write(ref broken, 2); return Task.CompletedTask; }, () => Task.CompletedTask),
                            ("minimised", async () => { deck.WindowState = WindowState.Minimized; await Task.Delay(200); }, () => { deck.WindowState = WindowState.Normal; return Task.CompletedTask; }),
                            ("recorded", async () => { Expect(app.Main.StartTest(true), "no recording: " + app.Main.TestTrouble); await Task.Delay(300); }, () => app.Main.StopTest()),
                            ("the other mode", () => { Call(app.Main, "Switch", false, "a check"); return Task.CompletedTask; }, () => { Call(app.Main, "Switch", true, "a check"); return Task.CompletedTask; }),
                        };

                        if (Environment.GetEnvironmentVariable("SOAK_ONLY") is { Length: > 0 } only) faults = faults.Where(f => only.Split('|').Contains(f.Name)).ToArray();

                        // What it says, looked at twenty times a second.
                        var (lies, at) = (new List<string>(), "the start");
                        long? since = null;
                        var look = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Send, (_, _) =>
                        {
                            var says = app.Main.Microphone;
                            if (!says.Live || app.Open) { since = null; return; }
                            since ??= Environment.TickCount64;
                            if (Environment.TickCount64 - since > 250) { lies.Add($"{at}: “{says.Title}” with no stream"); since = null; }
                        }, Dispatcher.CurrentDispatcher);

                        using var process = Process.GetCurrentProcess();
                        var rows = new List<Row>();
                        void Note(double minute)
                        {
                            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                            process.Refresh();
                            rows.Add(new(minute, GC.GetTotalMemory(false) / 1048576.0, process.PrivateMemorySize64 / 1048576.0, process.HandleCount, process.Threads.Count, GetGuiResources(process.Handle, 0), GetGuiResources(process.Handle, 1)));
                            if (Environment.GetEnvironmentVariable("SOAK_ROWS") is { Length: > 0 } path) File.WriteAllLines(path, rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Minute:0.00},{r.Managed:0.0},{r.Private:0},{r.Handles},{r.Threads},{r.Gdi},{r.User}")).Prepend("minute,managed_mb,private_mb,handles,threads,gdi,user"));
                        }

                        var clock = Stopwatch.StartNew();
                        var (back, wrong, random) = (new Dictionary<string, List<double>>(), new List<string>(), new Random(1));
                        var (commands, next) = (0, 0.0);
                        var words = new[] { Weather, Letter, Time };
                        while (clock.Elapsed.TotalMinutes < minutes)
                        {
                            // Each of them once, in another order each time.
                            foreach (var (name, fault, mended) in faults.OrderBy(_ => random.Next()).ToList())
                            {
                                at = name;
                                await fault();
                                // These are there while the command is said.
                                var during = name is "the AI fails" or "minimised" or "recorded" or "the other mode";
                                if (!during) await mended();
                                var again = Stopwatch.StartNew();
                                try { await app.Until(() => app.Main.Microphone.Live, $"{name}: it does not come back: {app.Main.Microphone}", 20); }
                                catch (Unexpected e) { wrong.Add($"{clock.Elapsed.TotalMinutes:0.0} min, {e.Message}"); app.Main.RetryMic(); await Task.Delay(3000); }
                                if (!back.TryGetValue(name, out var times)) back[name] = times = [];
                                times.Add(again.Elapsed.TotalMilliseconds);
                                await Task.Delay(300);
                                var (before, command) = (app.Engine.Tally.Count, words[commands++ % words.Length]);
                                if (app.Settings.OpenMic && random.Next(3) > 0) await s.Say(command);
                                else { s.Down(); await Task.Delay(200); await s.Say(command); await Task.Delay(60); s.Up(); }
                                await Settled(app, 1.6);
                                var got = app.Engine.Tally.Count - before;
                                var last = app.Brain.Turns.LastOrDefault()?.Request;
                                if (got != 1 || last != command) wrong.Add($"{clock.Elapsed.TotalMinutes:0.0} min, after “{name}”: “{command}” became {got} requests, the last one “{last}”; the microphone: {app.Main.Microphone}");
                                if (during) await mended();
                                if (clock.Elapsed.TotalSeconds >= next) { Note(clock.Elapsed.TotalMinutes); next = clock.Elapsed.TotalSeconds + Math.Max(10, minutes); }
                            }
                        }
                        look.Stop();
                        Note(clock.Elapsed.TotalMinutes);
                        Console.WriteLine($"  soak: {clock.Elapsed.TotalMinutes:0.0} minutes, {commands} commands, {wrong.Count} wrong, {lies.Count} times it said that it listens and could not");
                        foreach (var (name, ms) in back) Console.WriteLine($"  {name}: {ms.Count} times, back after {ms.Order().ElementAt(ms.Count / 2):0} ms, at most {ms.Max():0} ms");
                        // The first quarter still loads things.
                        var part = Math.Max(1, rows.Count / 4);
                        var (early, late) = (rows.Skip(rows.Count / 4).Take(part).ToList(), rows.TakeLast(part).ToList());
                        var all = new (string Name, Func<Row, double> Of, double Most)[] { ("managed MB", r => r.Managed, 25), ("private MB", r => r.Private, 120), ("handles", r => r.Handles, 80), ("threads", r => r.Threads, 8), ("GDI objects", r => r.Gdi, 20), ("windows and menus", r => r.User, 10) };
                        foreach (var a in all) Console.WriteLine($"  {a.Name}: {early.Average(a.Of):0.0}, later {late.Average(a.Of):0.0}");
                        Expect(wrong.Count == 0 && lies.Count == 0, string.Join("\n  ", wrong.Take(12).Concat(lies.Distinct())));
                        foreach (var a in all) Expect(late.Average(a.Of) - early.Average(a.Of) < a.Most, $"{a.Name} went from {early.Average(a.Of):0.0} to {late.Average(a.Of):0.0}");
                    });
                });
            }
        }
    }
}
