using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    /// <summary>
    /// How <see cref="Main"/> ties the parts together. The other groups build each part by hand, so a part that Main never connects is green there.
    /// Here Main's own methods connect them. <see cref="Main.Start"/> itself cannot run: it hooks the keyboard, puts up a tray icon, opens the
    /// microphone and starts the AI. All windows stand on a desktop that nobody sees.
    /// </summary>
    internal sealed partial class Wiring : ICheck
    {
        public string Name => "wiring";
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private const int Rate = 16000, Piece = Rate / 50;

        private static object? Get(object of, string field) => of.GetType().GetField(field, Any)!.GetValue(of);
        private static void Put(object of, string field, object? value) => of.GetType().GetField(field, Any)!.SetValue(of, value);
        private static object? Call(object of, string method, params object?[] with) => of.GetType().GetMethod(method, Any)!.Invoke(of, with);

        /// <summary>What the speech engine reads in any sound that is not silence.</summary>
        private sealed class Reads : IRecognizer
        {
            public volatile string Says = "";
            public volatile bool Broken;
            /// <summary>How many sounds with a voice in them it read.</summary>
            public int Count;
            public SpeechEngine Engine => SpeechEngine.Parakeet;
            public Task<string?> Transcribe(float[] audio, string prompt, CancellationToken token) =>
                !audio.Any(x => Math.Abs(x) > 0.05f) ? Task.FromResult<string?>("") : Broken ? throw new OutOfMemoryException("the graphics card is full") : Task.FromResult<string?>(Interlocked.Increment(ref Count) > 0 ? Names.Count > 0 ? Read(audio) : Says : null);

            /// <summary>With these the loudness says which one was spoken (<see cref="Speaker"/>), and not <see cref="Says"/>.</summary>
            public IReadOnlyList<string> Names = [];
            private readonly System.Collections.Concurrent.ConcurrentDictionary<int, double> longest = new();
            /// <summary>How many seconds of this one were ever read at once.</summary>
            public double Longest(int n) => longest.GetValueOrDefault(n);
            private string Read(float[] audio)
            {
                var said = new List<int>();
                var (now, run) = (-1, 0);
                for (var at = 0; at + 160 <= audio.Length; at += 160)
                {
                    var n = (int)Math.Round((audio.Skip(at).Take(160).Average(x => Math.Abs(x)) - 0.10) / 0.01);
                    (now, run) = n == now ? (now, run + 1) : (n, 1);
                    if (n < 0 || n >= Names.Count) continue;
                    // Where two meet, or a piece begins in the middle of a window, the loudness is of neither.
                    if (run == 8) said.Add(n);
                    longest.AddOrUpdate(n, run / 100.0, (_, was) => Math.Max(was, run / 100.0));
                }
                return string.Join(" ", said.Select(n => Names[n]));
            }
            public void Dispose() { }
        }

        /// <summary>The app as <see cref="Main.Start"/> leaves it, but for the hooks, the icon and the real microphone.</summary>
        private sealed record App(Main Main, Engine Engine, FakeDesk Desk, ScriptedBrain Brain, Overlay Overlay, Settings Settings, Reads Ear)
        {
            private Mic Mic => (Mic)Get(Main, "mic")!;
            public string Middle => Native.IsWindowVisible(new WindowInteropHelper(Overlay.Stage).Handle) ? Overlay.Stage.Words.Text : "";

            /// <summary>As <see cref="Main"/> does it, on a microphone that says it is open already.</summary>
            public void HandsFree()
            {
                Put(Mic, "preRoll", true);
                Device();
                Call(Main, "StartOpenMic");
                // What other programs of this PC play now is not part of the check.
                ((OtherSound)Get(Main, "other")!).Dispose();
                // Three seconds without sound, on a busy PC, would open the real microphone.
                Put(Get(Main, "hands")!, "<Restart>k__BackingField", (Action)(() => { }));
            }

            /// <summary>What Windows says when the microphone is opened from now on: null, it opens; else this error. The owner's real one is never opened.</summary>
            public Exception? Refuses;
            /// <summary>The devices that are there, the default one first.</summary>
            public List<string> Devices = new() { "Desk microphone" };
            public bool Bluetooth;
            public int Opened;
            public void Windows() => ((Mic)Get(Main, "mic")!).Source = chosen =>
            {
                Opened++;
                if (Refuses is { } no) throw no;
                if (Devices.Count == 0) throw new COMException("not found", unchecked((int)0x80070490));
                var name = chosen is not null && Devices.Contains(chosen) ? chosen : Devices[0];
#pragma warning disable CS0618
                var none = (WasapiCapture)RuntimeHelpers.GetUninitializedObject(typeof(WasapiCapture));
#pragma warning restore CS0618
                GC.SuppressFinalize(none);
                return (none, name, name, Bluetooth);
            };

            /// <summary>A device that is none.</summary>
            private void Device()
            {
#pragma warning disable CS0618
                var none = RuntimeHelpers.GetUninitializedObject(typeof(WasapiCapture));
#pragma warning restore CS0618
                GC.SuppressFinalize(none);
                Put(Mic, "capture", none);
            }
            public bool Open => Get(Mic, "capture") is not null;
            /// <summary>Main will ask for the microphone again, and it is there without being opened.</summary>
            public void Reopened() { Device(); Put(Mic, "preRoll", true); }

            public void Sound(float[] sound) => ((Action<float[], int, long>)Get(Mic, "Sound")!)(sound, Rate, Stopwatch.GetTimestamp());
            public async Task Play(double seconds, float level)
            {
                var clock = Stopwatch.StartNew();
                for (int n = 0; n < seconds * 50; n++)
                {
                    Sound(Enumerable.Range(0, Piece).Select(i => i % 2 == 0 ? level : -level).ToArray());
                    while (clock.Elapsed.TotalSeconds * 50 < n) await Task.Delay(5);
                }
            }
            /// <summary>The owner says it to the microphone, and is quiet then.</summary>
            public async Task Say(string words) { Ear.Says = words; await Play(1.3, 0.1f); await Play(1.6, 0.0008f); }

            /// <summary>The microphone has recorded a second of talk for the key.</summary>
            public void Record()
            {
                Put(Mic, "rate", Rate); Put(Mic, "loudest", 0.1f); Put(Mic, "taking", true); Put(Mic, "began", DateTime.UtcNow.AddSeconds(-1.3));
                var take = (List<float>)Get(Mic, "take")!;
                take.Clear();
                take.AddRange(Enumerable.Range(0, Rate * 13 / 10).Select(i => i > Rate ? 0f : i % 2 == 0 ? 0.1f : -0.1f));
                Put(Main, "micOn", true);
            }

            public async Task Until(Func<bool> so, string what, double seconds = 5)
            {
                for (var clock = Stopwatch.StartNew(); !so(); await Task.Delay(20))
                    Expect(clock.Elapsed.TotalSeconds < seconds, $"{what}; status “{Main.OpenMicStatus}”, middle “{Middle}”, engine “{Engine.Status}”, asked {string.Join(" | ", Brain.Turns.Select(t => t.Request))}, did {string.Join(", ", Desk.Did)}");
            }

            public void Message(int message, int with) => Call(Main, "OnMessage", (nint)0, message, (nint)with, (nint)0, false);
            public HudPages Window() { Main.OpenSettings(); return (HudPages)Get(Main, "pages")!; }

            public void Dispose()
            {
                Put(Mic, "preRoll", false); Put(Mic, "capture", null);
                Call(Main, "StopOpenMic"); Call(Main, "StopVoice");
                (Get(Main, "deck") as Window)?.Close(); (Get(Main, "ask") as Window)?.Close();
                Engine.Shutdown(); Overlay.Stage.Close(); Overlay.Bar.Close();
            }
        }

        private static Task Wired(ScriptedBrain brain, Func<App, Task> story) => DesktopChecks.OutOfSight(() =>
        {
            var send = Input.Out;
            // Windows that come to the front press Alt for it.
            Input.Out = inputs => (uint)inputs.Length;
            NewLook("dark");
            Look.Motion = () => true;
            HearingChecks.PretendInstalled();
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            // No sound may come out of a check.
            var settings = new Settings { OpenMic = true, Speak = false, Welcomed = true };
            settings.Save();
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
            var ear = new Reads();
            var engine = new Engine(settings, desk, _ => brain.Brains());
            var speech = new Speech((_, _) => ear);
            var main = Owner.Made(engine, settings, speech);
            var app = new App(main, engine, desk, brain, new Overlay { Announce = _ => { } }, settings, ear);
            Put(main, "overlay", app.Overlay);
            app.Windows();
            engine.Changed += () => Call(main, "Redraw");
            engine.Halted += () => Call(main, "DropHold");
            try
            {
                var frame = new DispatcherFrame();
                Exception? failed = null;
                ui.BeginInvoke(async () => { try { await engine.StartAsync(); await story(app); } catch (Exception e) { failed = e; } finally { frame.Continue = false; } });
                Dispatcher.PushFrame(frame);
                if (failed is not null) throw failed is Unexpected ? failed : new Unexpected(failed.ToString());
            }
            finally { app.Dispose(); speech.Dispose(); Input.Out = send; ui.InvokeShutdown(); }
        }, wpf: true);

        private static ScriptedBrain Weather() => new(_ => "say \"It is 18 degrees.\"\ndone");

        public async Task Run(Headless on, string folder)
        {
            await on.Story("hands-free: from the sound of the microphone to the answer in the middle, off by voice and on by a hand sign, never by two taps, and the open window follows", () => Wired(Weather(), async app =>
            {
                app.HandsFree();
                var w = app.Window();
                // Each page is open before anything happens, so what it shows then came by itself.
                void Page(string name) { Find<RadioButton>(w.Content, name).IsChecked = true; w.UpdateLayout(); }
                Page("Status");
                bool Switch() => Find<RadioButton>(w.Content, "Open Mic").IsChecked == true;
                bool Bar() => Native.IsWindowVisible(new WindowInteropHelper(app.Overlay.Bar).Handle);
                Expect(app.Main.OpenMicStatus == "Listening" && Switch(), $"it is “{app.Main.OpenMicStatus}” at the start");
                await app.Play(0.5, 0.0008f);
                await app.Until(Bar, "the bar does not show that it listens");

                Page("Status");
                await app.Say("what is the weather today");
                await app.Until(() => app.Middle == "It is 18 degrees.", "no answer in the middle");
                Same(new[] { "what is the weather today" }, app.Brain.Turns.Select(t => t.Request), "requests");
                await app.Until(() => AutomationName(All<Odometer>(w.Content).First()) == "1 requests done", "the open window does not count it");
                Page("Status");

                await app.Say("Onyx, stop listening");
                await app.Until(() => !app.Settings.OpenMic, "it does not close");
                Expect(app.Main.OpenMicStatus is null && !Settings.Load().OpenMic, $"closed, and it is “{app.Main.OpenMicStatus}”, saved {Settings.Load().OpenMic}");
                Expect(!Switch(), "the open window still says Open Mic");
                await app.Until(() => app.Middle.StartsWith("Push to Talk. Hold ", StringComparison.Ordinal), "nobody hears that it closed");
                await app.Until(() => !Bar(), "the bar still shows that it listens");

                for (var n = 0; n < 2; n++) { Call(app.Main, "Press", "key", false); await Task.Delay(60); Call(app.Main, "LetGo", "key", true); await Task.Delay(60); }
                Expect(!app.Settings.OpenMic, "two taps of the talk key changed the mode");
                // As a hand sign does it: without a window to look at, so it is said. The choice on the screen says nothing.
                Call(app.Main, "Switch", true, "a hand sign");
                Expect(app.Settings.OpenMic && Settings.Load().OpenMic && app.Main.OpenMicStatus == "Listening" && Switch(), $"chosen: {app.Settings.OpenMic}, “{app.Main.OpenMicStatus}”, the window says {Switch()}");
                await app.Until(() => app.Middle == "Open Mic. Just talk.", "nobody hears that it opened");
            }));

            await on.Story("speech that stops working stands in the bar and in the open window until it works again", () => Wired(Weather(), async app =>
            {
                const string Says = "Speech does not work. Open the settings.";
                app.HandsFree();
                var w = app.Window();
                bool Stands() => Native.IsWindowVisible(new WindowInteropHelper(app.Overlay.Bar).Handle) && app.Overlay.Bar.Words is { IsVisible: true, Text: Says };
                app.Ear.Broken = true;
                try
                {
                    for (int i = 0; i < 4 && app.Main.OpenMicStatus != Says; i++) await app.Say("Onyx, open the mail from Sara");
                    await app.Until(Stands, "the bar does not say that speech is broken");
                    Expect(app.Middle != "Say that again?" && Texts(w.Content).Any(t => t.Text == "Speech does not work"), "the window is calm: " + string.Join(" | ", Texts(w.Content).Select(t => t.Text).Take(20)));
                }
                finally { app.Ear.Broken = false; SpeechSetup.Retry(SpeechEngine.Parakeet); }
                await app.Play(0.6, 0.0008f);
                await app.Until(() => app.Main.OpenMicStatus == "Listening" && !Stands(), "it works again, and the bar says it does not");
            }));

            await on.Story("locked or asleep: what runs stops, the microphone closes and nothing is heard, and then it goes on as it was", async () =>
            {
                foreach (var (name, message, away, back) in new[] { ("lock", Native.WM_WTSSESSION_CHANGE, Native.WTS_SESSION_LOCK, 8), ("sleep", Native.WM_POWERBROADCAST, Native.PBT_APMSUSPEND, 0x12) })
                    await Wired(new(async t => { if (t.Request.Contains("poem")) await Task.Delay(30_000); return "done"; }), async app =>
                    {
                        app.HandsFree();
                        app.Engine.Handle("write a poem");
                        await app.Until(() => app.Brain.Turns.Count == 1, "no request");
                        app.Message(message, away);
                        await app.Until(() => !app.Engine.Running, name + ": it goes on");
                        await app.Until(() => !app.Open, name + ": the microphone stays open");
                        Expect(app.Main.OpenMicStatus is null, $"{name}: it is “{app.Main.OpenMicStatus}”");
                        await app.Say("Onyx, are you there");
                        app.Reopened();
                        app.Message(message, back);
                        await app.Play(1.5, 0.0008f);
                        Expect(app.Main.OpenMicStatus == "Listening" && app.Brain.Turns.Count == 1, $"{name}, and back: “{app.Main.OpenMicStatus}”, asked {string.Join(" | ", app.Brain.Turns.Select(t => t.Request))}");
                        await app.Say("Onyx, write a letter");
                        await app.Until(() => app.Brain.Turns.Count == 2, name + ": it does not hear again");
                    });
            });

            await on.Story("the talk key and the dictation key: from the recording to the AI, and to the box", () => Wired(Weather(), async app =>
            {
                app.HandsFree();
                async Task Key(bool dictate, string words)
                {
                    app.Record();
                    Put(app.Main, "dictating", dictate);
                    Call(app.Main, "ShowTalk");
                    Expect(app.Engine.Listening, "the key is down and nothing listens: " + app.Engine.Status);
                    app.Ear.Says = words;
                    await (Task)Call(app.Main, "TalkUp", true)!;
                }
                await Key(false, "what is the weather today");
                await app.Until(() => app.Middle == "It is 18 degrees.", "no answer to the talk key");
                Same(new[] { "what is the weather today" }, app.Brain.Turns.Select(t => t.Request), "requests");
                app.Desk.Now.Focus = app.Desk.Now.Shows[0];
                await Key(true, "I am running late");
                await app.Until(() => app.Desk.Now.Typed.Contains("I am running late"), "dictation wrote nothing");
                Expect(app.Brain.Turns.Count == 1, "dictation went to the AI");
            }));

            await on.Story("the talk key: words that were read while it was down go to the AI the moment it comes up, and are not read again", () => Wired(Weather(), async app =>
            {
                app.HandsFree();
                // The room before the key: without it the voice itself would count as the room.
                await app.Play(0.5, 0.0008f);
                app.Record();
                Call(Get(app.Main, "hands")!, "Hold", false);
                Call(app.Main, "ShowTalk");
                app.Ear.Says = "what is the weather today";
                await app.Play(1.3, 0.1f);
                await app.Play(0.7, 0.0008f);
                var (hands, ear) = ((OpenMic)Get(app.Main, "hands")!, (Listener)Get(Get(app.Main, "hands")!, "ear")!);
                await app.Until(() => hands.Ready is not null || ear.Words is not null, "the words were not read with the key down");
                Expect(hands.Ready is not null, $"read, and not ready: held {ear.Held}, words “{ear.Words}”, second reading {Get(hands, "read2")}, {Get(hands, "last")}");
                // Whatever is read from now on is not what they said.
                var (reads, clock) = (app.Ear.Count, Stopwatch.StartNew());
                app.Ear.Says = "read once more";
                await (Task)Call(app.Main, "TalkUp", true)!;
                var up = clock.ElapsedMilliseconds;
                await app.Until(() => app.Brain.Turns.Count == 1, "nothing was asked");
                Same(new[] { "what is the weather today" }, app.Brain.Turns.Select(t => t.Request), "requests");
                Expect(app.Ear.Count == reads && up < Mic.ShortestTailMs, $"{app.Ear.Count - reads} more readings, {up} ms from the key to the words");
                Expect(!(bool)Get(Get(app.Main, "mic")!, "taking")!, "the recording goes on");
            }));

            await on.Story("its voice: the words in the middle come with it, the orb hears both of them, and the typed box moves the text away", () => Wired(Weather(), async app =>
            {
                Call(app.Main, "StartVoice");
                const string Said = "The first sheet has twelve rows and the second one has forty, and both of them were saved a minute ago.";
                var (voice, speaker) = (Get(app.Main, "voice")!, Get(app.Main, "speaker")!);
                Expect(((Action<string>?)Get(app.Engine, nameof(Engine.WillSay)))?.Method.Name == nameof(HumanVoice.Soon), "the voice does not hear what will be said first");
                var texts = (List<string>)Get(voice, "texts")!;
                // As in the middle of Say: this text is spoken, and nothing of it was heard yet.
                texts.Add(Said); Put(speaker, "part", Tuple.Create(0.0, 1.0)); Put(speaker, "playing", Tuple.Create(Enumerable.Repeat(0.8f, 2000).ToArray(), Stopwatch.GetTimestamp()));
                app.Engine.Finish(Said); ((Action<Tell, string>)Get(app.Engine, nameof(Engine.Told))!)(Tell.Answer, Said);
                await app.Until(() => app.Middle == Said, "the answer does not stand in the middle");
                await Task.Delay(1500);
                var written = (Answer)Get(app.Overlay.Stage, "answer")!;
                Expect(written.Written is > 0 and < 12, $"the voice has said nothing yet, and {written.Written:0} of {Said.Length} letters are there");
                Expect(app.Overlay.Loudness() > 0.5, "the orb does not hear the voice");
                Put(speaker, "playing", null); Put(speaker, "part", Tuple.Create(1.0, 0.0));
                await app.Until(() => written.Written >= Said.Length, "the voice has said it, and the words are not there");
                app.Sound(Enumerable.Range(0, Piece).Select(i => i % 2 == 0 ? 0.2f : -0.2f).ToArray());
                Expect((float)Get(app.Overlay, "heard")! > 0.5, "the orb does not hear the owner");
                var ask = new AskBox();
                Put(app.Main, "ask", ask);
                Expect(!app.Overlay.Typing(), "nobody types");
                app.Main.OpenAsk();
                Expect(ask.IsVisible, "the box does not open");
                await app.Until(() => app.Middle.Length == 0, "the text covers the box to type in");
                ask.Hide(); texts.Clear();
            }));

            await on.Story("notifications: from the list of Windows to the voice, the ear knows it for one, and lock, switch and settings line reach it", () => Wired(Weather(), async app =>
            {
                app.HandsFree();
                app.Settings.Speak = true;
                var (shelf, mouth) = (new NotifyChecks.Shelf(), new NotifyChecks.Mouth());
                Put(app.Main, "voice", new Voice(app.Engine, app.Settings, mouth, () => false, now => app.Main.Speaking = now));
                Call(app.Main, "StartNotices", shelf);
                var ear = (OpenMic)Get(app.Main, "hands")!;
                Expect(!ear.Aside(), "the ear takes nothing for a notification");
                await app.Until(() => shelf.Looks > 0, "it does not look");
                shelf.Add("WhatsApp", "Omar");
                await app.Until(() => mouth.Said.Count == 1, "it says nothing", 12);
                Expect(mouth.Said[0] == "Omar, on WhatsApp." && ear.Aside() && app.Middle.Length == 0, $"“{mouth.Said[0]}”, the ear knows it: {ear.Aside()}, shown: “{app.Middle}”");
                var w = app.Window();
                Find<RadioButton>(w.Content, "Audio").IsChecked = true; w.UpdateLayout();
                bool Line(string part) => Texts(w.Content).Any(t => t.Text.Contains(part, StringComparison.Ordinal));
                Expect(Line("never what it says"), "the settings have no line for it");
                shelf.State = NoticeState.Refused;
                await app.Until(() => { w.Refresh(); return Line("Windows does not let Onyx see them"); }, "the settings do not say that Windows refuses");
                shelf.State = NoticeState.Open;
                app.Message(Native.WM_WTSSESSION_CHANGE, Native.WTS_SESSION_LOCK);
                await Task.Delay(2500);
                var looks = shelf.Looks;
                shelf.Add("WhatsApp", "Omar");
                await Task.Delay(2500);
                Expect(shelf.Looks == looks && mouth.Said.Count == 1, $"locked: {shelf.Looks - looks} looks, {mouth.Said.Count} said");
            }));

            await on.Story("the menu of the tray icon: its switch, its state and its lines reach the app", () => Wired(Weather(), async app =>
            {
                app.HandsFree();
                Put(app.Main, "ask", new AskBox());
                // Its constructor would put the icon beside the owner's clock.
                var tray = (Tray)RuntimeHelpers.GetUninitializedObject(typeof(Tray));
                foreach (var (field, value) in new (string, object)[] { ("main", app.Main), ("type", (Action)app.Main.OpenAsk), ("settings", (Action)app.Main.OpenSettings), ("quit", () => { }) }) Put(tray, field, value);
                TrayMenu Menu() { Call(tray, "Open"); return (TrayMenu)Get(tray, "menu")!; }
                var menu = Menu();
                Expect(menu.IsVisible && Texts(menu.Content).Any(t => t.Text == app.Main.Microphone.Title), "the menu does not say what the microphone does: " + string.Join(" | ", Texts(menu.Content).Select(t => t.Text)));
                Find<RadioButton>(menu.Content, "Push to Talk").IsChecked = true;
                Expect(!app.Settings.OpenMic && !Settings.Load().OpenMic && app.Main.OpenMicStatus is null, "the menu does not choose Push to Talk");
                Find<RadioButton>(menu.Content, "Open Mic").IsChecked = true;
                Expect(app.Settings.OpenMic && Settings.Load().OpenMic && app.Main.OpenMicStatus == "Listening", "the menu does not choose Open Mic");
                foreach (var (line, field) in new[] { ("Settings", "deck"), ("Type a request", "ask") })
                {
                    menu = Menu();
                    Find<Button>(menu.Content, line).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    await app.Until(() => Get(app.Main, field) is Window { IsVisible: true } && !menu.IsVisible, $"“{line}” opens nothing");
                    if (field == "deck") Expect(((Deck)Get(app.Main, "deck")!).Place == "Settings" && Get(app.Main, "pages") is HudPages { IsVisible: true }, "the console does not show the settings");
                }
            }));

            await on.Story("the menu of the tray icon offers the keys that open the box, others when those were taken, and none when no keys work", () => Wired(Weather(), app =>
            {
                var tray = (Tray)RuntimeHelpers.GetUninitializedObject(typeof(Tray));
                // Never visible, so nothing stands beside the owner's clock.
                using var icon = new System.Windows.Forms.NotifyIcon();
                foreach (var (field, value) in new (string, object)[] { ("main", app.Main), ("icon", icon), ("type", (Action)app.Main.OpenAsk), ("settings", (Action)app.Main.OpenSettings), ("quit", () => { }) }) Put(tray, field, value);
                Put(app.Main, "tray", tray);
                try
                {
                    foreach (var combo in new[] { Desktop.TypeCombos[0], Desktop.TypeCombos[1], null })
                    {
                        Put(app.Main, "typeCombo", combo);
                        Call(app.Main, "UpdateTray"); Call(tray, "Open");
                        var menu = (TrayMenu)Get(tray, "menu")!;
                        Find<Button>(menu.Content, combo is null ? "Type a request" : "Type a request, " + combo.Name);
                        Expect(combo is not null || !Texts(menu.Content).Any(t => t.Text.Contains("Space")), "the menu offers keys that do not work: " + string.Join(" | ", Texts(menu.Content).Select(t => t.Text)));
                        menu.Leave();
                    }
                }
                finally { Put(app.Main, "tray", null); }
                return Task.CompletedTask;
            }));

            await on.Story("every place opens inside the console and none in a window of its own, the welcome too, and what stands in an open box counts when the page is left, minimised or closed", () => Wired(Weather(), async app =>
            {
                Look.Motion = () => false;
                var s = app.Settings;
                (s.Welcomed, s.Rules) = (false, ["Be brief"]);
                s.Known.Set([new KnownName("Khaled"), new KnownName("Maiz")]);
                Deck Console() => (Deck)Get(app.Main, "deck")!;
                HudPages Pages() => (HudPages)Get(app.Main, "pages")!;
                Task Settled() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
                void Press(string name)
                {
                    if (Get(Console(), "open") is null) Click(Console().Content, "Setup");
                    Console().UpdateLayout();
                    All<Button>(Console().Content).Single(b => AutomationName(b).Split(',')[0] == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                void Alone(string what) => Expect(Pages() is { IsVisible: true } p && System.Windows.Window.GetWindow(p) == Console()
                    && PresentationSource.CurrentSources.OfType<HwndSource>().Select(h => h.RootVisual).OfType<Window>().Where(w => w.IsVisible && w is not (Sheet or Onyx.App.Press)).SequenceEqual([Console()]), what + " is not inside the console, or not alone");

                app.Main.OpenDeck(); await Settled();
                Alone("the welcome");
                Expect(Pages().Welcomes, "the first launch does not begin with the welcome");
                // Without its button it is there again the next time.
                Press("Core"); await Settled();
                app.Main.OpenDeck(); await Settled();
                Expect(Pages() is { Welcomes: true, IsVisible: true }, "the welcome does not come back before it is done");
                Click(Pages().Content, "Done"); await Settled();
                Expect(s.Welcomed && Settings.Load().Welcomed && !Pages().IsVisible && Console().Place is null, "after the welcome the sphere is not there");

                foreach (var (place, page) in Leaves)
                {
                    if (Console().Place != place) Press(place);
                    await Settled();
                    if (place != page) Find<RadioButton>(Pages().Content, page).IsChecked = true;
                    await Settled();
                    Alone(page);
                    Expect(!Pages().Welcomes && Console().Place == place && At(Pages().Content).EndsWith(page, StringComparison.Ordinal), $"{page}: the console is at {Console().Place}, the heading says {At(Pages().Content)}");
                }
                app.Main.OpenSettings(); await Settled();
                Alone("the line Settings of the tray menu");
                Expect(Console().Place == "Settings", "the settings are not there");
                // A button that mends goes to another place, and the console with it.
                Call(Pages(), "Take", "Mind"); await Settled();
                Expect(Console().Place == "Mind" && At(Pages().Content) == "Mind", "the header stays behind");

                void Forget() { Remember(app.Engine, "open Notepad", "Notepad"); app.Main.OpenPage("History"); Pages().Refresh(); Again(Pages().Content); Click(Pages().Content, "Delete: open Notepad"); }
                // Each way to leave: what stands in the box counts, and what was deleted is gone for good.
                async Task Leaves1(string way, Func<Task> leave)
                {
                    Forget();
                    app.Main.OpenPage("Rules"); await Settled();
                    Expect(Pages().IsVisible && s.Gone is { Said: true }, way + ": the page is not there, or nothing is held");
                    var old = s.Rules.Single();
                    Click(Pages().Content, "Edit: " + old);
                    All<TextBox>(Pages().Content).Single(t => AutomationName(t) == "Rule").Text = "Written before " + way;
                    await leave(); await Settled();
                    Expect(s.Rules.Single() == "Written before " + way && s.Gone is null, $"{way}: the rule is “{s.Rules.Single()}”, held: {s.Gone is not null}");
                }
                await Leaves1("Core", () => { Press("Core"); return Task.CompletedTask; });
                await Leaves1("minimising", () => { Console().WindowState = WindowState.Minimized; return Task.CompletedTask; });
                await Leaves1("closing", () => { Console().Close(); return Task.CompletedTask; });
                // Other colours build it all again: the box counts, and it is not left, so Undo still has what was deleted.
                Forget();
                app.Main.OpenPage("Rules"); await Settled();
                Click(Pages().Content, "Edit: " + s.Rules.Single());
                All<TextBox>(Pages().Content).Single(t => AutomationName(t) == "Rule").Text = "Written before new colours";
                (var was, Look.TextSize) = (Look.TextSize, () => 1.25);
                Look.Reread(); await Settled(); await Settled();
                Expect(s.Rules.Single() == "Written before new colours" && s.Gone is not null && Pages().IsVisible && At(Pages().Content) == "Memory, Rules" && ((FrameworkElement)Pages().Content).LayoutTransform.Value.M11 == 1.25, $"larger text: “{s.Rules.Single()}”, held: {s.Gone is not null}, at {At(Pages().Content)}");
                Look.TextSize = was; Look.Reread(); await Settled(); await Settled();
            }));

            await on.Story("the pages in the console, as they look on a screen of 1920 and of 3840, in the dark and in a contrast theme", () => Wired(Weather(), async app =>
            {
                Look.Motion = () => false;
                var s = app.Settings;
                s.Rules = ["Answer briefly", "Never open a second window of the browser when one is open already"]; s.RulesOff = ["Speak Arabic in the evening"];
                s.Facts = ["My car is a red one", "I work until five from Sunday to Thursday"];
                s.Known.Set([new KnownName("Khaled"), new KnownName("Maiz") { Called = ["Mays"] }]);
                foreach (var (words, from) in new[] { ("open Discord and tell Maiz I am running late", "Discord"), ("what is the weather in Istanbul on Friday", "Edge"), ("open Notepad", "Notepad") }) Remember(app.Engine, words, from);
                Deck Console() => (Deck)Get(app.Main, "deck")!;
                Task Settled() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
                var keep = Environment.GetEnvironmentVariable("DECK_SHOTS") is { Length: > 0 } to ? to : folder;
                async Task Shoot(string name)
                {
                    app.Main.Redraw(); await Settled();
                    var content = (FrameworkElement)Console().Content;
                    content.UpdateLayout();
                    foreach (var scale in new[] { 1, 2 }) Write(Draw(content.RenderSize, scale, content), Path.Combine(keep, $"page-{name}-{1920 * scale}.png"));
                    var pages = (HudPages)Get(app.Main, "pages")!;
                    // Nothing of a page may stand outside of it on either side: only down it scrolls.
                    foreach (var t in All<FrameworkElement>(pages.Content).Where(e => e is TextBlock or Caps && Seen(e)))
                        Expect(t.TransformToAncestor(pages).TransformBounds(new Rect(t.RenderSize)) is var at && at.Left >= -1 && at.Right <= pages.ActualWidth + 1, $"{name}: “{AutomationName(t)}” stands at {at} in a room of {pages.ActualWidth}");
                }
                async Task Size() { var deck = Console(); (deck.WindowState, deck.Left, deck.Top, deck.Width, deck.Height) = (WindowState.Normal, 0, 0, 1920, 1080); await Settled(); await Settled(); }
                foreach (var theme in new[] { "dark", "contrast" })
                {
                    if (theme == "contrast")
                    {
                        var own = new Dictionary<string, string> { ["Window"] = "#000000", ["WindowText"] = "#FFFFFF", ["HotTrack"] = "#FFFF00", ["Highlight"] = "#1AEBFF", ["HighlightText"] = "#000000", ["GrayText"] = "#3FF23F", ["ControlText"] = "#FFFFFF", ["Control"] = "#000000" };
                        (Look.Contrast, Look.Theirs) = (() => true, name => own.TryGetValue(name, out var c) ? System.Drawing.ColorTranslator.FromHtml(c) : System.Drawing.Color.FromName(name));
                        Look.Reread(); await Settled();
                    }
                    s.Welcomed = false;
                    app.Main.OpenDeck(); await Size();
                    await Shoot(theme + "-welcome");
                    s.Welcomed = true;
                    foreach (var (place, page) in Leaves) { app.Main.OpenPage(page); Expect(Console().Place == place, $"{page} does not light {place} in the header"); await Shoot($"{theme}-{page}"); }
                }
            }));

            const string Which = "Which style: oil painting, anime, watercolour, 3D or photo? Or shall I choose?";
            ScriptedBrain Asks() => new(t => t.Has("made the picture") ? "say \"Here is your cat.\"\ndone" : t.Has(Which) ? $"picture photo wide \"a beautiful cat, {t.Request}\"\nlook" : $"ask \"{Which}\"");
            await on.Story("the styles of a picture: the page gets the cards of the question, and its click is the answer; another page's is not", () => Wired(Asks(), async app =>
            {
                using var page = new Page("Onyx");
                var made = await Cards(app, page);
                var state = State();
                Same(new[] { "Oil painting", "Anime", "Watercolour", "3D", "Photo" }, Regex.Matches(state, "\"name\":\"([^\"]+)\"").Select(m => m.Groups[1].Value), "cards");
                foreach (Match m in Regex.Matches(state, "\"file\":\"([^\"]+)\"")) Expect(File.Exists(Path.Combine(Settings.LocalFolder, "easel", m.Groups[1].Value)), "no sample " + m.Groups[1].Value);
                var key = Regex.Match(state, "\"key\":\"([^\"]+)\"").Groups[1].Value;
                page.Title("Onyx: 00000000 1 - [Guest]");
                await Task.Delay(400);
                Expect(made.Count == 1 && app.Engine.Question == Which, "the click of another page counts");
                page.Title($"Onyx: {key} 2 - [Guest]");
                await app.Until(() => made.Count == 2, "a click on a card answers nothing");
                Expect(made[1].Text == "a beautiful cat, Anime", "the second card gave " + made[1].Text);
                await app.Until(() => app.Middle == "Here is your cat." && !State().Contains("\"cards\":["), "the cards stay, or the end is not told");
            }));

            await on.Story("the styles of a picture: a spoken answer takes the cards away, and the page does not say that it was stopped", () => Wired(Asks(), async app =>
            {
                using var page = new Page("Onyx");
                var made = await Cards(app, page);
                app.Engine.Heard("the second one");
                await app.Until(() => made.Count == 2 && !State().Contains("\"cards\":["), "the cards stay");
                await Task.Delay(300);
                var says = Regex.Match(State(), "\"say\":\"([^\"]*)\"").Groups[1].Value;
                Expect(says == "One moment", $"the picture is on its way, and the page says “{says}”");
            }));

            await on.Story("the styles of a picture: a real stop while they show, and the page says that it was stopped", async () =>
            {
                foreach (var stop in new Action<Engine>[] { e => e.Heard("stop"), e => e.Touched(escape: true), e => e.Stop() }) await Wired(Asks(), async app =>
                {
                    using var page = new Page("Onyx");
                    var made = await Cards(app, page);
                    stop(app.Engine);
                    await app.Until(() => app.Engine.Question is null && !State().Contains("\"cards\":["), "the cards stay");
                    await Task.Delay(300);
                    var says = Regex.Match(State(), "\"say\":\"([^\"]*)\"").Groups[1].Value;
                    Expect(says == "Stopped" && !made.Exists(m => m.Kind == "photo"), $"it was stopped, and the page says “{says}”; pictures: {string.Join(" | ", made)}");
                });
            });

            await on.Story("the styles of a picture: behind another open question the cards wait, and then a click on one is the answer", async () =>
            {
                const string Day = "For which day?";
                var asked = new TaskCompletionSource();
                var draws = Asks().Plan;
                await Wired(new ScriptedBrain(async t =>
                {
                    if (t.Request.Contains("Friday")) return "say \"Booked.\"\ndone";
                    if (t.Request.Contains("table")) return $"ask \"{Day}\"";
                    await asked.Task;
                    return await draws(t);
                }), async app =>
                {
                    using var page = new Page("Onyx");
                    var made = Painted(app, page);
                    app.Engine.Handle("book a table for two");
                    app.Engine.Handle("draw a beautiful cat");
                    await app.Until(() => app.Engine.Question == Day, "the first question does not come");
                    asked.SetResult();
                    await app.Until(() => app.Engine.Lines.Count(l => l.Doing == Doing.NeedsYou) == 2, "the second question does not come");
                    await Task.Delay(400);
                    Expect(app.Engine.Question == Day && made.Count == 0, "the cards show, and a click on one answers nothing");
                    app.Engine.Heard("on Friday");
                    await app.Until(() => app.Engine.Question == Which && made.Count == 1 && State().Contains("\"cards\":["), "the cards do not come after the first answer");
                    page.Title($"Onyx: {Regex.Match(State(), "\"key\":\"([^\"]+)\"").Groups[1].Value} 2 - [Guest]");
                    await app.Until(() => made.Exists(m => m.Text == "a beautiful cat, Anime"), "a click on a card answers nothing");
                });
            });

            string State()
            {
                // The easel may be putting the next one in its place.
                for (int i = 0; ; i++) try { return File.ReadAllText(Path.Combine(Settings.LocalFolder, "easel", "state.js")); } catch (IOException) when (i < 20) { Thread.Sleep(5); }
            }

            // Asks for a picture without a style and waits for the cards.
            async Task<List<Step.Picture>> Cards(App app, Page page)
            {
                var made = Painted(app, page);
                app.Engine.Handle("draw a beautiful cat");
                var file = Path.Combine(Settings.LocalFolder, "easel", "state.js");
                await app.Until(() => app.Engine.Question == Which && File.Exists(file) && State().Contains("\"cards\":["), "the page gets no cards");
                return made;
            }

            // The real easel shows the cards; no picture is painted.
            List<Step.Picture> Painted(App app, Page page)
            {
                // Without this window the easel would start Edge on the owner's desktop.
                Expect((nint)typeof(Easel).GetMethod("Window", Any)!.Invoke(null, null)! == page.Handle, "the easel does not find the window that stands in for Edge");
                var easel = new Easel();
                // Neither the painter nor its director may start. Both only get warm here, and the painter takes any failure of that.
                Put(easel, "painter", RuntimeHelpers.GetUninitializedObject(typeof(Painter)));
                var director = RuntimeHelpers.GetUninitializedObject(typeof(ClaudeSession));
                GC.SuppressFinalize(director);
                Put(easel, "director", director);
                var made = new List<Step.Picture>();
                app.Engine.Paint = (what, says, token) => { made.Add(what); return what.Kind is "styles" or "stopped" ? easel.Make(what, says, token) : Task.FromResult("made the picture"); };
                return made;
            }
        }

        /// <summary>A window with the class of Edge's.</summary>
        private sealed class Page : IDisposable
        {
            private delegate nint Proc(nint hwnd, uint message, nint w, nint l);
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct WNDCLASSW { public uint Style; public nint Proc; public int Extra, More; public nint Instance, Icon, Cursor, Back; public string? Menu; public string Name; }
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassW(ref WNDCLASSW c);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string c, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint more);
            [DllImport("user32.dll")] private static extern nint DefWindowProcW(nint hwnd, uint message, nint w, nint l);
            [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetWindowTextW(nint hwnd, string title);
            // Kept: Windows calls it for as long as the class is there.
            private static readonly Proc Answers = DefWindowProcW;
            public nint Handle { get; }

            public Page(string title)
            {
                var c = new WNDCLASSW { Proc = Marshal.GetFunctionPointerForDelegate(Answers), Name = "Chrome_WidgetWin_1" };
                RegisterClassW(ref c);
                const uint popup = 0x80000000, visible = 0x10000000;
                Handle = CreateWindowExW(0, c.Name, title, popup | visible, 0, 0, 300, 200, 0, 0, 0, 0);
            }
            public void Title(string title) => SetWindowTextW(Handle, title);
            public void Dispose() => DestroyWindow(Handle);
        }
    }
}
