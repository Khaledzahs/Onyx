using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using NAudio.Wave;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>
        /// Not one of the checks of "all", for it needs the installed speech engine: <c>--commands free|key folder said models</c>. A made voice says a list of
        /// commands in real time into the app as Main wires it. The real engine reads them, a scripted AI answers "Noted.", and nothing is done to the PC. Then
        /// each command stands beside what became of it. It says nothing about the owner's voice, room or headset.
        /// </summary>
        /// <param name="Say">What is said. Empty: only a noise.</param>
        /// <param name="Kind">What it tries.</param>
        /// <param name="Gap">Seconds of quiet since the last sound before it. 0: the answer to the one before is waited for.</param>
        /// <param name="Rest">Said after a breath of <paramref name="Breath"/> seconds, as part of the same command.</param>
        /// <param name="For">It is for Onyx, so it has to become one request. Else it may become none.</param>
        /// <param name="Other">Somebody else says it.</param>
        /// <param name="By">What is held meanwhile in Push to Talk: "key", "button" or, for talk beside a hold, nothing.</param>
        private sealed record Utterance(string Say, string Kind, double Gap = 0, string? Rest = null, double Breath = 0.6, bool For = true, bool Other = false, string By = "key", Action<App>? Before = null)
        {
            public string All => Rest is null ? Say : Say + " " + Rest;
            public long First, Last; public int Asked;
        }

        private static Utterance[] Lines(bool free)
        {
            var other = free ? new Utterance[]
            {
                new("Did you see the football match last night?", "another voice", For: false, Other: true),
                new("Dinner is ready, come to the kitchen.", "another voice", For: false, Other: true),
            } :
            [
                new("I will call you back in ten minutes.", "talk beside a hold", For: false, By: ""),
                new("Where did I put my keys?", "talk beside a hold", For: false, By: ""),
            ];
            Utterance To(string say, bool open) => new(say, open ? "after the change to Open Mic" : "after the change to Push to Talk", By: open ? "" : "key", Before: a => a.Main.SetOpenMic(open));
            Utterance Beside(string say) => new(say, "talk beside a hold, in Push to Talk", For: false, By: "", Before: a => a.Main.SetOpenMic(false));
            return
            [
                new("What is the weather like today?", "plain"),
                new("Open the calendar.", "short"),
                new("Write a letter to my landlord about the broken heater in the kitchen.", "long"),
                new("What is my next meeting?", "plain"),
                other[0],
                new("Take a note.", "short"),
                new("Remind me tomorrow morning", "a breath in the middle", Rest: "to call the garage about the car."),
                new("How long does it take to boil an egg?", "right after the last one", free ? 1.5 : 0.35),
                new("Who wrote the first novel?", "right after the last one", free ? 1.5 : 0.35),
                new("Show me the photos from last summer.", "right after the last one", free ? 1.5 : 0.35),
                new("", "a cough", For: false),
                new("Translate good morning into French.", "plain", By: "button"),
                new("What is twelve times fifteen?", "short", By: "button"),
                other[1],
                new("Send my sister a message", "a breath in the middle", Rest: "that I will be late for dinner.", By: "button"),
                new("Find the report from last week.", "after 12 s of quiet", Gap: 12),
                new("", "a knock on the desk", For: false),
                new("Explain how a fridge works.", "plain"),
                .. free ? new[] { Beside("This is only talk, please do nothing."), To("What should I cook tonight?", true) } : [To("What should I cook tonight?", true), To("Which day is it on Friday week?", false)],
                new("Add milk to the shopping list.", "short"),
                new("Give me three ideas for a birthday present.", "plain"),
                new("How far is the moon?", "right after the last one", free ? 1.5 : 0.35),
                new("Read my newest message to me.", "plain"),
                new("What is the capital of Australia?", "plain"),
                new("Make a list of things to pack for the beach.", "long"),
            ];
        }

        private static string Plain(string words) => Regex.Replace(words.ToLowerInvariant().Replace("-", " "), @"[^\w\s]", "").Trim();
        /// <summary>How much of the words is the same, from 0 to 1.</summary>
        private static double Alike(string a, string b)
        {
            var (x, y) = (Plain(a).Split(' ', StringSplitOptions.RemoveEmptyEntries), Plain(b).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            var d = new int[x.Length + 1, y.Length + 1];
            for (var i = 0; i <= x.Length; i++) for (var j = 0; j <= y.Length; j++)
                d[i, j] = i == 0 ? j : j == 0 ? i : Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (x[i - 1] == y[j - 1] ? 0 : 1));
            return 1 - d[x.Length, y.Length] / (double)Math.Max(1, Math.Max(x.Length, y.Length));
        }

        internal static int Commands(string mode, string folder, string said, string models)
        {
            Directory.CreateDirectory(folder); Directory.CreateDirectory(said);
            Settings.UseFolder(Path.Combine(folder, "profile"));
            SpeechSetup.ModelsElsewhere = models;
            var basic = new Settings();
            (SpeechSetup.Preferred, SpeechSetup.Language, SpeechSetup.WhisperModel) = (basic.Preferred, basic.SpeechLanguage, basic.Speech);
            if (!SpeechSetup.Status.Ready) { Console.WriteLine("no speech engine under " + SpeechSetup.ModelsFolder); return 2; }
            var (free, bad, failed) = (mode == "free", 0, (Exception?)null);
            var thread = new Thread(() =>
            {
                Input.Out = inputs => (uint)inputs.Length;
                NewLook("dark");
                var ui = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
                var settings = new Settings { OpenMic = free, Speak = false, Welcomed = true };
                settings.Save();
                var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
                var brain = new ScriptedBrain(async _ => { await Task.Delay(300); return "say \"Noted.\"\ndone"; });
                var engine = new Engine(settings, desk, _ => brain.Brains());
                using var speech = new Speech();
                var main = Owner.Made(engine, settings, speech);
                var app = new App(main, engine, desk, brain, new Overlay { Announce = _ => { } }, settings, new Reads());
                Put(main, "overlay", app.Overlay);
                app.Windows();
                engine.Changed += () => Call(main, "Redraw");
                var frame = new DispatcherFrame();
                ui.BeginInvoke(async () =>
                {
                    try { await speech.WarmUp(default); await engine.StartAsync(); bad = await Sequence(app, free, folder, said, speech); }
                    catch (Exception e) { failed = e; }
                    finally { frame.Continue = false; }
                });
                Dispatcher.PushFrame(frame);
                app.Dispose(); ui.InvokeShutdown();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start(); thread.Join();
            if (failed is not null) Console.WriteLine(failed);
            return failed is not null ? 2 : bad > 0 ? 1 : 0;
        }

        private static async Task<int> Sequence(App app, bool free, string folder, string said, Speech speech)
        {
            NaturalVoice? maker = null;
            float[] Voice(string text, bool other)
            {
                var file = Path.Combine(said, Regex.Replace(Plain(text), @"\s+", "-") + (other ? "-other" : "") + ".wav");
                if (!File.Exists(file))
                {
                    maker ??= new NaturalVoice(NaturalVoice.Folder);
                    maker.Loaded.Wait();
                    var all = maker.Sentences(text).SelectMany(s => { File.WriteAllBytes(file + ".tmp", maker.Make(s, man: !other)); return VoiceBench.Read(file + ".tmp"); }).ToArray();
                    File.Delete(file + ".tmp");
                    File.WriteAllBytes(file, NaturalVoice.Wav(all, Rate));
                }
                // 0.06 is a voice at the desk.
                var sound = VoiceBench.At(VoiceBench.Read(file), 0.06);
                var (from, to) = Felt.Voiced(sound);
                return sound[from..to];
            }
            var lines = Lines(free);
            var lesson = Felt.Lesson.Concat(Felt.Lesson.Take(2)).SelectMany(t => Voice(t, false).Concat(new float[Rate / 2])).ToArray();
            var sounds = await Task.Run(() => lines.Select(l => (Say: l.Say.Length > 0 ? Voice(l.Say, l.Other) : [], More: l.Rest is { } r ? Voice(r, l.Other) : [])).ToArray());
            maker?.Dispose();
            if (await app.Main.Own.Learn(VoiceBench.Noise(lesson, 0.002, 1)) is { } trouble) throw new InvalidOperationException("the voice was not learned: " + trouble);

            // ---- the microphone: 20 ms at a time, with its faint noise, and it never ends
            // An older build that this is compared with has no such microphone and no button: there it is put in, and its key is used.
            var newer = typeof(Main).GetMethod("Press", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) is not null;
            var (mic, line, over) = ((Mic)Get(app.Main, "mic")!, new Queue<float>(), false);
            // The owner's own microphone stays shut: the app gets one that is made up, before it opens any.
            if (newer) { typeof(App).GetMethod("Windows")!.Invoke(app, null); Call(app.Main, "StartOpenMic"); ((OtherSound)Get(app.Main, "other")!).Dispose(); }
            else { Put(mic, "rate", Rate); Put(mic, "channels", 1); Put(mic, "kind", SampleKind.Float32); app.HandsFree(); }
            var random = new Random(7);
            void Mine() { if (Get(mic, "device") is not null || Get(mic, "openId") is not null and not "Desk microphone") throw new InvalidOperationException("a real microphone was opened"); }
            for (var i = 0; i < 100 && Get(mic, "capture") is null; i++) await Task.Delay(20);
            Mine();
            new Thread(() =>
            {
                var (clock, sent) = (Stopwatch.StartNew(), 0L);
                while (!Volatile.Read(ref over))
                {
                    if (clock.ElapsedMilliseconds < sent * 20) { Thread.Sleep(1); continue; }
                    sent++;
                    var piece = new float[Piece];
                    lock (line) for (var i = 0; i < Piece; i++) piece[i] = (line.Count > 0 ? line.Dequeue() : 0) + (float)(0.002 * (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5));
                    if (Get(mic, "capture") is { } stream) Call(mic, "OnData", stream, new WaveInEventArgs(MemoryMarshal.AsBytes(piece.AsSpan()).ToArray(), Piece * 4));
                }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
            async Task Play(float[] sound)
            {
                lock (line) foreach (var v in sound) line.Enqueue(v);
                while (true) { lock (line) if (line.Count == 0) return; await Task.Delay(5); }
            }
            static float[] Noise(int ms, int seed) { var r = new Random(seed); return Enumerable.Range(0, Rate * ms / 1000).Select(i => (float)(0.25 * (r.NextDouble() * 2 - 1) * Math.Exp(-i / (Rate * ms / 4000.0)))).ToArray(); }

            var asked = new List<(long At, int Count)>();
            var watch = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Send, (_, _) => { if (app.Engine.Requests is var n && (asked.Count == 0 || asked[^1].Count != n)) asked.Add((Stopwatch.GetTimestamp(), n)); }, Dispatcher.CurrentDispatcher);
            var (notes, began) = (new List<object>(), Stopwatch.GetTimestamp());
            // An older build that this is compared with tells nothing.
            Action<string, object?, long> hear = (what, facts, at) => { lock (notes) notes.Add(new { t = Math.Round(Stopwatch.GetElapsedTime(began, at).TotalMilliseconds), what, facts }); };
            typeof(Main).Assembly.GetType("Onyx.App.Trail")?.GetEvent("Told")!.AddEventHandler(null, hear);
            await Task.Delay(1500);
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                Mine();
                if (l.Gap == 0) { await Task.Delay(1600); await app.Until(() => !app.Engine.Running, "a request does not end", 20); await Task.Delay(300); }
                else await Task.Delay(TimeSpan.FromSeconds(l.Gap));
                l.Before?.Invoke(app);
                if (l.Before is not null) await Task.Delay(700);
                var hold = !app.Settings.OpenMic && l.By.Length > 0 && l.Say.Length > 0;
                void Key(bool down) { if (!newer) Call(app.Main, down ? "TalkDown" : "TalkUp", !down); else if (l.By == "button") Call(app.Main, "Hold", down, false); else Call(app.Main, down ? "Press" : "LetGo", "key", !down); }
                if (hold) { Key(true); await Task.Delay(180); }
                l.First = Stopwatch.GetTimestamp();
                l.Asked = app.Engine.Requests;
                await Play(l.Say.Length > 0 ? sounds[i].Say : Noise(l.Kind == "a cough" ? 260 : 60, i));
                if (sounds[i].More.Length > 0) { await Task.Delay(TimeSpan.FromSeconds(l.Breath)); await Play(sounds[i].More); }
                l.Last = Stopwatch.GetTimestamp();
                if (hold) { await Task.Delay(120); Key(false); }
            }
            await Task.Delay(5000);
            await app.Until(() => !app.Engine.Running, "the last request does not end", 20);
            watch.Stop(); Volatile.Write(ref over, true);

            // ---- each command beside what became of it
            var came = app.Engine.History.OrderBy(h => h.At).ThenBy(h => h.Done.Id).Select(h => h.Done.Said).ToList();
            var (taken, text, rows) = (new bool[came.Count], new StringBuilder("| # | What it tries | Said | Expected | Heard and routed | Result | From the last sound to the request |\n| --- | --- | --- | --- | --- | --- | --- |\n"), new List<object>());
            var (hits, exact, misses, doubles, falses, waits) = (0, 0, 0, 0, 0, new List<int>());
            for (var i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                var mine = Enumerable.Range(0, came.Count).Where(n => !taken[n] && Alike(l.All, came[n]) >= 0.6).ToList();
                foreach (var n in mine) taken[n] = true;
                var result = l.For ? mine.Count switch { 0 => "MISSED", 1 => "ok", _ => $"TWICE ({mine.Count})" } : mine.Count == 0 ? "ok, left alone" : "FALSE";
                if (l.For && mine.Count > 0) { hits++; if (Alike(l.All, came[mine[0]]) == 1) exact++; doubles += mine.Count - 1; } else if (l.For) misses++; else falses += mine.Count;
                int? wait = l.For && mine.Count > 0 && asked.FirstOrDefault(a => a.Count > l.Asked && a.At > l.First) is { At: > 0 } a ? (int)((a.At - l.Last) * 1000 / Stopwatch.Frequency) : null;
                if (wait is { } w) waits.Add(w);
                text.Append($"| {i + 1} | {l.Kind}{(l.By == "button" && !free ? ", with the button" : "")} | {(l.Say.Length > 0 ? l.All : "(noise)")} | {(l.For ? "one request" : "none")} | {(mine.Count > 0 ? string.Join(" // ", mine.Select(n => came[n])) : "nothing")} | {result} | {(wait is { } ms ? ms + " ms" : "")} |\n");
            }
            var rest = Enumerable.Range(0, came.Count).Where(n => !taken[n]).Select(n => came[n]).ToList();
            falses += rest.Count;
            waits.Sort();
            string Wait(double part) => waits.Count == 0 ? "-" : waits[(int)(waits.Count * part)] + " ms";
            var sum = $"{(free ? "Open Mic" : "Push to Talk")}, {SpeechSetup.Status.Active}: {lines.Count(l => l.For)} commands and {lines.Count(l => !l.For)} sounds that are for nobody. Routed {hits}, word for word {exact}, missed {misses}, twice {doubles}, false {falses}{(rest.Count > 0 ? $" ({string.Join(" // ", rest)})" : "")}. From the last sound to the request: median {Wait(0.5)}, p95 {Wait(0.95)}. At the end the mode is {(app.Settings.OpenMic ? "Open Mic" : "Push to Talk")}.";
            Console.WriteLine(sum + "\n\n" + text);
            File.WriteAllText(Path.Combine(folder, "commands.md"), sum + "\n\n" + text);
            File.WriteAllLines(Path.Combine(folder, "trail.jsonl"), notes.Select(n => JsonSerializer.Serialize(n)));
            return misses + doubles + falses;
        }
    }
}
