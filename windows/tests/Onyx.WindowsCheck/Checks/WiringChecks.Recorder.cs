using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Onyx.App;
using Onyx.Core;
using static Onyx.App.Native;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>"Record test session" in the whole app: from its button to the ZIP, with a microphone that is none and words that nobody said.</summary>
        internal sealed class Recorder : ICheck
        {
            public string Name => "recorder";

            /// <summary>The frame runs record a real session while they count, with sound that arrives as a microphone sends it.</summary>
            [ModuleInitializer]
            internal static void Frames()
            {
                Main? of = null;
                Timer? sends = null;
                Recorded = (main, _) =>
                {
                    of = main;
                    Expect(main.StartTest(true), "the session did not begin: " + main.TestTrouble);
                    var (mic, piece) = (Get(main, "mic")!, Enumerable.Range(0, 320).Select(i => i % 2 == 0 ? 0.02f : -0.02f).ToArray());
                    sends = new(_ => (Get(mic, "Sound") as Action<float[], int, long>)?.Invoke(piece, 16000, System.Diagnostics.Stopwatch.GetTimestamp()), null, 0, 20);
                };
                Stopped = () => { sends?.Dispose(); of?.StopTest().Wait(5000); };
            }

            private static Button Find(Deck deck, string name) => UiChecks.Find<Button>(deck.Content, name);
            private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            /// <summary>What a session became: its ZIP, unpacked.</summary>
            private sealed class Zip
            {
                public readonly Dictionary<string, byte[]> Files = new();
                public readonly TestRecording From;
                public Zip(string folder)
                {
                    From = TestRecording.All(Main.TestsFolder).First();
                    var path = Path.Combine(folder, Guid.NewGuid().ToString("N")[..8] + ".zip");
                    From.Export(path);
                    using var zip = ZipFile.OpenRead(path);
                    foreach (var e in zip.Entries) { using var from = e.Open(); using var to = new MemoryStream(); from.CopyTo(to); Files[e.Name] = to.ToArray(); }
                }
                public string Text(string name) => System.Text.Encoding.UTF8.GetString(Files[name]);
                public List<JsonObject> Events => Text("events.jsonl").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => (JsonObject)JsonNode.Parse(l)!).ToList();
                /// <summary>How loud a track is on average from one moment to another.</summary>
                public double Loud(string track, double from, double to)
                {
                    var wav = Files[track + ".wav"];
                    var rate = BitConverter.ToInt32(wav, 24);
                    var (a, b) = ((int)(from * rate / 1000), Math.Min((int)(to * rate / 1000), (wav.Length - 44) / 2));
                    double sum = 0;
                    for (var i = a; i < b; i++) sum += Math.Abs(BitConverter.ToInt16(wav, 44 + i * 2) / 32768.0);
                    return b > a ? sum / (b - a) : -1;
                }
                public double Seconds(string track) => (Files[track + ".wav"].Length - 44) / 2.0 / BitConverter.ToInt32(Files[track + ".wav"], 24);
            }

            /// <summary>The stories of one run share the temporary profile.</summary>
            private static void Fresh()
            {
                Expect(Main.TestsFolder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase), "this is not the temporary profile: " + Main.TestsFolder);
                if (Directory.Exists(Main.TestsFolder)) Directory.Delete(Main.TestsFolder, true);
            }

            public async Task Run(Headless on, string folder)
            {
                const string Weather = "what is the weather today", Letter = "write a letter to my landlord";

                await on.Story("Push to Talk: what is said between two holds is in the recording and becomes no request, and a hold is both", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, false, Weather, Letter);
                    Expect(app.Main.Test is null, "it recorded from the start");
                    Expect(app.Main.StartTest(true), "it did not begin: " + app.Main.TestTrouble);
                    await Task.Delay(500);
                    var a = app.Main.Test!.Ms; await s.Say(Letter, 1.2); var b = app.Main.Test.Ms;
                    await Task.Delay(700);
                    s.Down(); await Task.Delay(250);
                    var c = app.Main.Test.Ms; await s.Say(Weather, 0.8); var d = app.Main.Test.Ms;
                    s.Up();
                    await Settled(app);
                    app.Main.MarkMissed();
                    await app.Main.StopTest();
                    Same(new[] { Weather }, Asked(app), "requests");
                    var zip = new Zip(folder);
                    // Their middle: a buffer more or less at the ends is no matter.
                    Expect(zip.Loud("mic", a + 250, b - 250) > 0.08, $"what was said between the holds is not to be heard: {zip.Loud("mic", a + 250, b - 250):0.000}");
                    Expect(zip.Loud("mic", c + 250, d - 150) > 0.08, "what was said in the hold is not to be heard");
                    Expect(zip.Loud("mic", b + 250, c - 250) < 0.01, "the pause is not quiet, so the tracks do not fit the clock");
                    var text = zip.Text("transcript.txt");
                    Expect(!text.Contains(Letter) && text.Contains($"“{Weather}” -> taken as a command") && text.Contains("You marked: a command was missed here"), "the transcript says\n" + text);
                    var events = zip.Events.Select(e => (string)e["what"]!).ToList();
                    foreach (var what in new[] { "setup", "hold began", "speech began", "hold ended", "accepted", "answer", "missed command", "session ended" }) Expect(events.Contains(what), $"no event “{what}”: " + string.Join(", ", events));
                    var id = (string)zip.Events.First(e => (string)e["what"]! == "accepted")["id"]!;
                    Expect(zip.Events.Any(e => (string)e["what"]! == "hold began" && (string)e["id"]! == id), $"the request {id} has no hold with the same number");
                    Expect(new[] { "mic", "onyx", "mega" }.Select(zip.Seconds).Distinct().Count() == 1, "the tracks have different lengths");
                }));

                await on.Story("Open Mic: a phrase that nobody understood is to be heard, and in the transcript it has no words", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    // The reader knows only the first one.
                    using var s = await Speaker.On(app, true, Weather, "");
                    Expect(app.Main.StartTest(false), "it did not begin");
                    await Task.Delay(400);
                    var a = app.Main.Test!.Ms; await s.Say("", 1.2); var b = app.Main.Test.Ms;
                    await Settled(app, 3);
                    await s.Say(Weather, 0.9);
                    await Settled(app, 3);
                    await app.Main.StopTest();
                    Same(new[] { Weather }, Asked(app), "requests");
                    var zip = new Zip(folder);
                    var text = zip.Text("transcript.txt");
                    Expect(zip.Loud("mic", a + 250, b - 250) > 0.08, "it is not to be heard");
                    Expect(text.Contains("NOT RECOGNIZED") && text.Contains("(no words were recognized) -> left alone") && text.Contains($"“{Weather}” -> taken as a command"), "the transcript says\n" + text);
                }));

                await on.Story("mute and a locked PC halt the recording at once, nothing of that time is in it, and it goes on only when the owner says so", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, true, Weather, Letter);
                    Expect(app.Main.StartTest(true), "it did not begin");
                    foreach (var (halt, back, why) in new (Action, Action, string)[]
                    {
                        (() => app.Main.SetMuted(true), () => app.Main.SetMuted(false), "you muted the microphone"),
                        (() => { Put(app.Main, "locked", true); Call(app.Main, "Attend"); }, () => { Put(app.Main, "locked", false); Call(app.Main, "Attend"); }, "the PC was locked"),
                    })
                    {
                        await Task.Delay(400);
                        halt();
                        var a = app.Main.Test!.Ms;
                        Expect(app.Main.Test.Paused == why && !app.Main.CanResume, $"halted: {app.Main.Test.Paused}");
                        app.Main.ResumeTest();
                        Expect(app.Main.Test.Paused is not null, "it went on while the reason was still there");
                        await s.Say(Letter, 0.6);
                        back();
                        await app.Until(() => app.Main.Microphone.Live, "the microphone to come back");
                        await s.Say(Weather, 0.6);
                        Expect(app.Main.Test.Paused is not null && app.Main.CanResume, "it went on by itself");
                        var b = app.Main.Test.Ms;
                        app.Main.ResumeTest();
                        Expect(app.Main.Test.Paused is null, "it did not go on");
                        await Settled(app, 2);
                        marks.Add((a, b, why));
                    }
                    await app.Main.StopTest();
                    var zip = new Zip(folder);
                    foreach (var (a, b, why) in marks)
                    {
                        // The last buffer from before it may stand a few hundredths of a second late.
                        Expect(zip.Loud("mic", a + 40, b - 5) == 0, $"{why}: there is sound in that time, {zip.Loud("mic", a + 40, b - 5)}");
                        Expect(zip.Text("transcript.txt").Contains(why) && zip.From.Gaps().Any(g => g.Reason == why && Math.Abs(g.From - a) < 60 && Math.Abs(g.To - b) < 60), $"no gap says “{why}”");
                    }
                    // While it stood still nobody may write down what was said either.
                    var said = zip.Events.Where(e => (string)e["what"]! is "accepted" or "dropped" && marks.Any(m => (double)e["t"]! > m.From + 5 && (double)e["t"]! < m.To - 5)).ToList();
                    Expect(said.Count == 0, "words from that time are in it: " + string.Join(" | ", said.Select(e => e.ToJsonString())));
                }));

                await on.Story("between two holds nothing is recorded when the owner did not agree to that, and the gap says so", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, false, Weather, Letter);
                    Expect(app.Main.StartTest(false), "it did not begin");
                    await Task.Delay(500);
                    var a = app.Main.Test!.Ms; await s.Say(Letter, 1.2); var b = app.Main.Test.Ms;
                    await Task.Delay(500);
                    s.Down(); await Task.Delay(250); var c = app.Main.Test.Ms; await s.Say(Weather, 0.8); var d = app.Main.Test.Ms; s.Up();
                    await Settled(app);
                    await app.Main.StopTest();
                    var zip = new Zip(folder);
                    Expect(zip.Loud("mic", a, b) == 0, "it recorded what was said between the holds");
                    Expect(zip.Loud("mic", c + 250, d - 150) > 0.08, "it did not record the hold");
                    Expect(zip.Text("summary.txt").Contains("You chose not to record between holds") && zip.Text("transcript.txt").Contains("between two holds, left out as you chose"), "nothing says that a part is missing:\n" + zip.Text("summary.txt"));
                    Same(new[] { Weather }, Asked(app), "requests");
                }));

                await on.Story("the button asks first, then the dashboard, the title, a badge and the folder say that it records, until Stop and save", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, false, Weather);
                    app.Main.OpenDeck();
                    var deck = (Deck)Get(app.Main, "deck")!;
                    await app.Until(() => deck.IsVisible, "the dashboard");
                    Click(Find(deck, "Record test session")); deck.UpdateLayout();
                    Expect(app.Main.Test is null, "it records before the owner agreed");
                    // To record the room all the time is the owner's choice, so nothing is ticked for them.
                    Expect(Find<CheckBox>(deck.Content, "Also record between holds").IsChecked == false, "it would record between holds without being asked to");
                    Click(Find(deck, "Start recording")); deck.UpdateLayout();
                    Expect(app.Main.Test is { Info.Between: false } && Get(app.Main, "badge") is null, "it did not begin as chosen");
                    var content = (FrameworkElement)deck.Content;
                    string Says() => ((TextBlock)Get(deck, "testSays")!).Text;
                    await app.Until(() => Says().Contains("REC 00:01"), "the time to run: " + Says());
                    Expect(deck.Title.Contains("Recording") && !Seen(Find(deck, "Record test session")) && Seen(Find(deck, "Stop and save")), "the window does not say that it records");
                    Click(Find(deck, "Mark missed command"));
                    Expect(Says().Contains("1 marked"), "nothing says that the mark was made: " + Says());
                    if (Environment.GetEnvironmentVariable("DECK_SHOTS") is { Length: > 0 } keep) { deck.UpdateLayout(); Write(Draw(content.RenderSize, 1, content), Path.Combine(keep, "deck-recording.png")); }
                    deck.WindowState = WindowState.Minimized;
                    await app.Until(() => Get(app.Main, "badge") is Badge { IsVisible: true }, "the badge while the dashboard is away");
                    var badge = (Badge)Get(app.Main, "badge")!;
                    var mine = new System.Windows.Interop.WindowInteropHelper(badge).Handle;
                    Expect(badge.Topmost && ((long)GetWindowLongPtr(mine, GWL_EXSTYLE) & WS_EX_NOACTIVATE) != 0 && UiChecks.AutomationName(badge).Contains("recording"), "the badge hides, or takes the keyboard");
                    app.Main.SetMuted(true);
                    await app.Until(() => All<TextBlock>(badge).Any(t => t.Text.Contains("PAUSED")), "the badge to say that it stands still");
                    app.Main.MarkMissed();
                    Expect(app.Main.Marked == 1, "a mark was counted that nothing writes down");
                    app.Main.OpenDeck();
                    await app.Until(() => Get(app.Main, "badge") is null && deck.WindowState == WindowState.Normal, "the badge to go");
                    Expect(!Find(deck, "Resume recording").IsEnabled && Says().Contains("you muted the microphone"), "it does not say why it stands still: " + Says());
                    app.Main.SetMuted(false);
                    await app.Until(() => Find(deck, "Resume recording").IsEnabled, "Resume");
                    Click(Find(deck, "Resume recording"));
                    Expect(app.Main.Test is { Paused: null }, "Resume did nothing");
                    // Closing the dashboard does not end it, and neither hides it.
                    deck.Close();
                    Expect(app.Main.Test is not null && Get(app.Main, "badge") is Badge, "without the dashboard nothing says that it records");
                    app.Main.OpenDeck(); deck = (Deck)Get(app.Main, "deck")!; deck.UpdateLayout();
                    Click(Find(deck, "Stop and save"));
                    Expect(app.Main.Test is null && deck.Title == "Onyx" && Seen(Find(deck, "Record test session")) && Get(app.Main, "badge") is null, "it goes on after Stop and save");
                    // Only the owner and Windows itself.
                    var who = new DirectoryInfo(Main.TestsFolder).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(r => r.IdentityReference).Distinct().ToList();
                    Expect(who.Count == 2 && who.Contains(WindowsIdentity.GetCurrent().User!) && who.Contains(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)), "the folder is open to " + string.Join(", ", who));
                    var one = TestRecording.All(Main.TestsFolder).Single();
                    Expect(!one.Interrupted && !one.Info.Between, "it was not saved whole");
                    Expect(!string.Concat(Directory.GetFiles(AppLog.Folder, "*.log").Select(File.ReadAllText)).Contains(Weather), "words are in the ordinary log");
                }));

                await on.Story("the page Recordings plays, packs the chosen part and deletes after a question, and Onyx is deaf while it plays", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, true, Weather);
                    Expect(app.Main.StartTest(true), "it did not begin");
                    await Task.Delay(3200);
                    app.Main.OpenPage("Recordings");
                    var pages = (HudPages)Get(app.Main, "pages")!;
                    pages.UpdateLayout();
                    Expect(At(pages.Content) == "Settings, Recordings", "it is at " + At(pages.Content));
                    // The page is open while the end of it is still being written.
                    _ = app.Main.StopTest();
                    await app.Until(() => ((ComboBox)Get(pages, "sessions")!).Items.Count == 1, "the session in the list");
                    Expect(!((TextBlock)Get(pages, "aboutSession")!).Text.Contains("broke off"), "a whole session is called broken off");
                    Expect(((ComboBox)Get(pages, "sessions")!).Items.Count == 1, "the session is not in the list");
                    var (from, to, says) = ((TextBox)Get(pages, "fromTime")!, (TextBox)Get(pages, "toTime")!, (TextBlock)Get(pages, "sessionSays")!);
                    void Press(string name) { UiChecks.Find<Button>(pages.Content, name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); pages.UpdateLayout(); }
                    from.Text = "nonsense";
                    Press("Export ZIP");
                    Expect(says.Text.StartsWith("Write both times", StringComparison.Ordinal), "nonsense was taken: " + says.Text);
                    (from.Text, to.Text) = ("0:01", "0:02.5");
                    var path = Path.Combine(folder, "part.zip");
                    var asks = HudPages.AskWhere;
                    HudPages.AskWhere = _ => path;
                    try { Press("Export ZIP"); await app.Until(() => says.Text.StartsWith("Saved as", StringComparison.Ordinal), "the ZIP: " + says.Text); } finally { HudPages.AskWhere = asks; }
                    using (var zip = ZipFile.OpenRead(path))
                    {
                        Same(new[] { "events.jsonl", "manifest.json", "mega.wav", "mic.wav", "onyx.wav", "summary.txt", "transcript.txt" }, zip.Entries.Select(e => e.Name).Order(StringComparer.Ordinal), "what is in the ZIP");
                        Expect(Math.Abs((zip.GetEntry("mic.wav")!.Length - 44) / 2 - 24000) <= 2, "the part is not 1.5 s long");
                    }
                    // Silence on the owner's loudspeakers, but the whole way of it.
                    Press("Play");
                    await app.Until(() => app.Main.Previewing, "it to play");
                    Expect(app.Main.Previewing && !app.Main.Microphone.Live && app.Main.Microphone.Why.Contains("test recording") && !app.Main.StartTest(true), "while it plays it says " + app.Main.Microphone);
                    await app.Until(() => !app.Main.Previewing && app.Main.Microphone.Live, "the end of it");
                    Expect(Directory.GetFiles(Main.TestsFolder).Length == 0, "what was played is still on the disk");
                    // Whoever goes away while it plays gets the microphone back at once.
                    (from.Text, to.Text) = ("0:00", "0:03");
                    Press("Play");
                    await app.Until(() => app.Main.Previewing, "it to play again");
                    app.Main.OpenPage("Audio");
                    Expect(!app.Main.Previewing && Directory.GetFiles(Main.TestsFolder).Length == 0, "it plays on another page");
                    app.Main.OpenPage("Recordings");
                    Press("Delete");
                    Expect(TestRecording.All(Main.TestsFolder).Count == 1, "it was deleted without a question");
                    // Another program has a file of it open.
                    using (File.Open(Directory.GetFiles(TestRecording.All(Main.TestsFolder)[0].Folder, "mic-*.wav")[0], FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        Press("Delete for good");
                        Expect(says.Text.StartsWith("Not all of it", StringComparison.Ordinal) && ((ComboBox)Get(pages, "sessions")!).Items.Count == 1, "what is left of it can no longer be deleted: " + says.Text);
                        Press("Delete");
                    }
                    Press("Keep"); Press("Delete"); Press("Delete for good");
                    Expect(TestRecording.All(Main.TestsFolder).Count == 0 && ((ComboBox)Get(pages, "sessions")!).Items.Count == 0, "it is still there");
                }));

                await on.Story("a recording ends by itself after the time the owner allows, is saved and says so", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, true, Weather);
                    app.Settings.TestMinutes = 10;
                    var minute = Main.MinuteMs;
                    Main.MinuteMs = 120;
                    try
                    {
                        Expect(app.Main.StartTest(true), "it did not begin");
                        await app.Until(() => app.Main.Test is null, "the end of it");
                        Expect(app.Main.TestTrouble?.Contains("after 10 minutes") == true, "nothing says why it ended: " + app.Main.TestTrouble);
                        await app.Until(() => TestRecording.All(Main.TestsFolder) is [{ Interrupted: false }], "it to be saved whole");
                        // The end of the first one is not the end of the next.
                        app.Settings.TestMinutes = 0;
                        Expect(app.Main.StartTest(true), "the next one did not begin");
                        await Task.Delay(1500);
                        Expect(app.Main.Test is not null, "one without a limit ended");
                    }
                    finally { Main.MinuteMs = minute; await app.Main.StopTest(); }
                }));

                await on.Story("old recordings go only when the owner chose for how long they are kept, and only the old ones", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, true, Weather);
                    foreach (var _ in new[] { 1, 2 }) { Expect(app.Main.StartTest(true), "it did not begin"); await Task.Delay(1100); await app.Main.StopTest(); }
                    await app.Until(() => !app.Main.Unfinished.Any(), "both to be written");
                    var old = TestRecording.All(Main.TestsFolder)[1];
                    var info = Path.Combine(old.Folder, "session.json");
                    var text = File.ReadAllText(info);
                    var year = old.Info.Started.ToString("yyyy-", System.Globalization.CultureInfo.InvariantCulture);
                    File.WriteAllText(info, text.Replace("\"" + year, "\"2020-"));
                    Expect(TestRecording.All(Main.TestsFolder).Count(r => r.Info.Started.Year == 2020) == 1, "the check could not make one old:\n" + text);
                    Expect(app.Main.OldTests() == 0 && TestRecording.All(Main.TestsFolder).Count == 2, "one was deleted that nobody asked for");
                    app.Settings.TestDays = 30;
                    Expect(app.Main.OldTests() == 1 && TestRecording.All(Main.TestsFolder) is [{ Info.Started.Year: not 2020 }], "not only the old one went");
                }));

                await on.Story("the answers are on tracks of their own, only as far as they were played, and beside the microphone in time", () => Wired(Notes(), async app =>
                {
                    Fresh();
                    using var s = await Speaker.On(app, true, Weather);
                    Expect(app.Main.StartTest(true), "it did not begin");
                    // As the player of the voices hands it over: a tenth of a second at a time, and no more after the cut.
                    var tone = Enumerable.Range(0, 2400).Select(i => (short)(8000 * Math.Sin(i * 0.1))).ToArray();
                    async Task<(double From, double To)> Plays(bool mega, int pieces)
                    {
                        var from = app.Main.Test!.Ms;
                        for (var i = 0; i < pieces; i++) { Trail.Play(mega, tone, 24000, System.Diagnostics.Stopwatch.GetTimestamp()); await Task.Delay(100); }
                        return (from, app.Main.Test.Ms);
                    }
                    await Task.Delay(300);
                    var a = await Plays(false, 8);
                    Trail.Note("spoken", new { voice = "onyx", words = "It is 18", cut = "you interrupted", all = "It is 18 degrees and dry." });
                    await Task.Delay(500);
                    var b = await Plays(true, 6);
                    await app.Main.StopTest();
                    var zip = new Zip(folder);
                    foreach (var (mine, other, at) in new[] { ("onyx", "mega", a), ("mega", "onyx", b) })
                        Expect(zip.Loud(mine, at.From + 60, at.To - 150) > 0.1 && zip.Loud(other, at.From + 60, at.To - 150) == 0 && zip.Loud("mic", at.From, at.To) < 0.01, $"{mine} is not alone on its track");
                    Expect(zip.Loud("onyx", a.To + 120, b.To) == 0, "the track goes on after the cut");
                    Expect(zip.Text("transcript.txt").Contains("ONYX SPEAKS: “It is 18” -> cut off: you interrupted. The whole text was “It is 18 degrees and dry.”"), zip.Text("transcript.txt"));
                    Expect(Asked(app).Length == 0, "what it said itself became a request");
                }));
            }
            private readonly List<(double From, double To, string Why)> marks = new();
        }
    }
}
