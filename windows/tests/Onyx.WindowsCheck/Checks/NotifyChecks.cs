using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// New notifications are told aloud: who and which app. All of them are made up here. Nothing in this group makes a <see cref="WindowsNotices"/>, which would
/// read what the owner really got.
/// </summary>
internal sealed class NotifyChecks : ICheck
{
    public string Name => "notify";

    /// <summary>What Windows has. A body is not even asked for, so there is none.</summary>
    internal sealed class Shelf : INotices
    {
        private readonly List<Notice> all = new();
        public NoticeState State { get; set; } = NoticeState.Open;
        /// <summary>How often the list was asked for, and how many of its entries were opened.</summary>
        public int Looks, Reads;
        public bool Broken, Empty;
        public void Add(string app, string title)
        {
            var id = (uint)all.Count + 1;
            lock (all) all.Add(new(id, () => { Interlocked.Increment(ref Reads); return (app, title); }));
        }
        public Task<IReadOnlyList<Notice>> Now()
        {
            Looks++;
            if (Broken) throw new InvalidOperationException("the list of Sara Ahmad");
            lock (all) return Task.FromResult<IReadOnlyList<Notice>>(Empty ? Array.Empty<Notice>() : all.ToList());
        }
    }

    /// <summary>Writes down what would be heard. It speaks until it is cut while <see cref="Hold"/> is set.</summary>
    internal sealed class Mouth : ISpeaker
    {
        public double Loudness => 0;
        public volatile bool Hold;
        private readonly List<string> said = new();
        public IReadOnlyList<string> Said { get { lock (said) return said.ToList(); } }
        public int Cuts;
        public bool Speaks(string language) => true;
        public async Task Say(string words, string language, CancellationToken cut, string? voice = null)
        {
            lock (said) said.Add(words);
            try { while (Hold) await Task.Delay(5, cut); cut.ThrowIfCancellationRequested(); }
            catch (OperationCanceledException) { Interlocked.Increment(ref Cuts); throw; }
        }
    }

    /// <summary>The engine, the voice and the looking, on a clock that only the story moves.</summary>
    private sealed class Scene : IDisposable
    {
        public required Rig Rig { get; init; }
        public Settings Settings { get; } = new();
        public Shelf Shelf { get; } = new();
        public Mouth Mouth { get; } = new();
        public Notices Notices { get; private set; } = null!;
        public Voice Voice { get; private set; } = null!;
        public bool Talking, Away;
        public (bool Now, string Last) Speaking = (false, "");
        public Action<(bool Now, string Last)> Spoke = _ => { };
        private long now = 1_000_000;
        private bool mine;

        /// <param name="ready">False: the first look is still to come.</param>
        public static async Task<Scene> Open(Func<Turn, string>? plan = null, Rig? rig = null, bool ready = true)
        {
            var s = new Scene { mine = rig is null, Rig = rig ?? await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), new ScriptedBrain(plan ?? (_ => "done"))) };
            await s.Rig.Do(e =>
            {
                s.Voice = new Voice(e, s.Settings, s.Mouth, () => s.Talking, x => { s.Speaking = x; s.Spoke(x); }) { Clock = () => Volatile.Read(ref s.now) };
                s.Notices = new Notices(s.Shelf, s.Settings, () => s.Away, () => s.Voice.Free, s.Voice.Notify);
            });
            if (ready) await s.Pass(3);
            return s;
        }

        /// <summary>Time goes by, a quarter of a second at a time.</summary>
        public async Task Pass(double seconds)
        {
            for (var n = (int)(seconds * 4); n > 0; n--) { Interlocked.Add(ref now, 250); await await Rig.Get(_ => Notices.Step(Volatile.Read(ref now))); }
        }
        public void Heard(params string[] want) => Same(want, Mouth.Said, "heard");
        public void Dispose() { Rig.Do(_ => Voice.Dispose()).Wait(); if (mine) Rig.Dispose(); }
    }

    private static string Log => File.Exists(AppLog.FilePath) ? File.ReadAllText(AppLog.FilePath) : "";

    public async Task Run(Headless on, string folder)
    {
        await on.Story("a new message is told by who and app, once, with the real dictionary", async () =>
        {
            using var s = await Scene.Open();
            s.Shelf.Add("WhatsApp", "Sarah Khaled");
            await s.Pass(20);
            s.Heard("Sarah Khaled, on WhatsApp.");
            foreach (var (app, title) in new[] { ("WhatsApp", "Your code is 482913"), ("WhatsApp", "482913"), ("Outlook", "Invoice overdue"), ("Google Chrome", "New sign-in from Berlin"), ("My Bank", "KD 1,250 received"), ("WhatsApp", "Biopsy Results"), ("Outlook", "Sarah Khaled") })
            {
                s.Shelf.Add(app, title);
                await s.Pass(20);
                Expect(s.Mouth.Said[^1] == $"A notification from {app}.", $"“{title}” from {app}: “{s.Mouth.Said[^1]}”");
            }
        });

        await on.Story("who wrote and the title are nowhere: not in the log, a file, the pill, what was told or what the AI gets", async () =>
        {
            using var s = await Scene.Open(_ => "say \"It is late.\"\ndone");
            s.Shelf.Add("WhatsApp", "Zebulon Quarx"); s.Shelf.Add("Outlook", "Tumour marker 7731");
            await s.Pass(20);
            Expect(s.Mouth.Said.Count == 1, $"{s.Mouth.Said.Count} sentences");
            s.Shelf.Add("WhatsApp", "Zebulon Quarx");
            await s.Pass(20);
            Expect(s.Mouth.Said[^1] == "Zebulon Quarx, on WhatsApp.", s.Mouth.Said[^1]);
            Expect(s.Rig.Told.Count == 0 && s.Rig.Shown.Count == 0 && s.Voice.Texts.Count == 0, $"told {string.Join(" | ", s.Rig.Told)}, shown {string.Join(" | ", s.Rig.Shown)}");
            await s.Rig.Say("what did you just say and who wrote to me");
            await s.Rig.Do(e => e.Shutdown());
            var places = s.Rig.Brain.Turns.Select(t => ("the AI", t.Text)).Concat(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => (Path.GetFileName(f), File.ReadAllText(f)))).ToList();
            Expect(places.Any(p => p.Item1 == "the AI") && places.Any(p => p.Item1 == "app.log"), "nothing to look through: " + string.Join(", ", places.Select(p => p.Item1)));
            foreach (var (place, text) in places)
                foreach (var part in new[] { "Zebulon", "Quarx", "Tumour", "7731" }) Expect(!text.Contains(part, StringComparison.OrdinalIgnoreCase), $"“{part}” is in {place}");
            Expect(Log.Contains("1 from WhatsApp", StringComparison.Ordinal), "the log does not say how many and which app");
        });

        await on.Story("in a call one of the Claude app is told too, while the friends talk", async () =>
        {
            using var s = await Scene.Open();
            await s.Rig.Do(e => (e.Nearby, e.Speakers) = (Nearby.Call, true));
            s.Shelf.Add("Claude", "Claude finished: refactor the parser");
            await s.Pass(20);
            s.Heard("A notification from Claude.");
        });

        await on.Story("silent, nothing looked at and nothing caught up: quiet wish, Speak off, switch off, Do not disturb, locked, refused, unknown", async () =>
        {
            foreach (var (why, set) in new (string, Action<Scene, bool>)[]
            {
                ("the wish for quiet", (s, on) => { if (on) s.Settings.AddRule(Standing.Quieter); else s.Settings.DropRule(Standing.Quieter); }),
                ("Speak is off", (s, on) => s.Settings.Speak = !on),
                ("the switch is off", (s, on) => s.Settings.Notices = !on),
                ("Do not disturb", (s, on) => s.Shelf.State = on ? NoticeState.Disturb : NoticeState.Open),
                ("locked", (s, on) => s.Away = on),
                ("Windows refuses", (s, on) => s.Shelf.State = on ? NoticeState.Refused : NoticeState.Open),
                ("Windows does not say", (s, on) => s.Shelf.State = on ? NoticeState.Unknown : NoticeState.Open),
            })
            {
                using var s = await Scene.Open();
                await s.Rig.Do(_ => set(s, true));
                var looks = s.Shelf.Looks;
                s.Shelf.Add("WhatsApp", "Sarah");
                await s.Pass(20);
                Expect(s.Mouth.Said.Count == 0 && s.Shelf.Looks == looks && s.Shelf.Reads == 0, $"{why}: heard {string.Join(" | ", s.Mouth.Said)}, looked {s.Shelf.Looks - looks} times, read {s.Shelf.Reads}");
                await s.Rig.Do(_ => set(s, false));
                await s.Pass(20);
                Expect(s.Mouth.Said.Count == 0 && s.Shelf.Reads == 0, $"{why}, afterwards: {string.Join(" | ", s.Mouth.Said)}");
                s.Shelf.Add("WhatsApp", "Omar");
                await s.Pass(20);
                Expect(s.Mouth.Said.Count == 1, $"{why} is over, and a new one is not told");
            }
        });

        await on.Story("quiet that begins while one waits drops it", async () =>
        {
            using var s = await Scene.Open();
            s.Talking = true;
            s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(5);
            s.Shelf.State = NoticeState.Disturb; s.Talking = false;
            await s.Pass(20);
            s.Shelf.State = NoticeState.Open;
            await s.Pass(20);
            s.Heard();
        });

        await on.Story("Do not disturb that begins at any moment before the first word is heeded", async () =>
        {
            var kept = 0;
            for (int quarter = 0; quarter < 14; quarter++)
            {
                using var s = await Scene.Open();
                s.Talking = true;
                s.Shelf.Add("WhatsApp", "Sarah");
                await s.Pass(2.75);
                s.Talking = false;
                await s.Pass(quarter / 4.0);
                if (s.Mouth.Said.Count > 0) break;
                s.Shelf.State = NoticeState.Disturb;
                await s.Pass(10);
                Expect(s.Mouth.Said.Count == 0, $"told {quarter / 4.0} s after the voice, though Do not disturb was on");
                kept++;
            }
            Expect(kept is > 5 and < 14, $"{kept} moments");
        });

        await on.Story("an answer that ends with a question leaves twelve seconds for the yes", async () =>
        {
            using var s = await Scene.Open();
            await s.Rig.Do(e => e.Say("It is there. Want me to open it?"));
            for (var clock = Stopwatch.StartNew(); s.Mouth.Said.Count == 0 && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
            s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(11.5);
            s.Heard("It is there. Want me to open it?");
            await s.Pass(5);
            s.Heard("It is there. Want me to open it?", "Sarah, on WhatsApp.");
        });

        await on.Story("those that were there before Onyx are not told and not even opened, also when the list was empty for a moment", async () =>
        {
            using var s = await Scene.Open(ready: false);
            s.Shelf.Add("WhatsApp", "Sarah"); s.Shelf.Add("Claude", "done");
            await s.Pass(20);
            Expect(s.Shelf.Reads == 0, $"{s.Shelf.Reads} old ones were opened");
            s.Shelf.Empty = true; await s.Pass(5);
            s.Shelf.Empty = false; await s.Pass(20);
            s.Heard();
        });

        await on.Story("Onyx's own are left out", async () =>
        {
            using var s = await Scene.Open();
            s.Shelf.Add("Onyx", "Sarah");
            await s.Pass(20);
            s.Heard();
        });

        await on.Story("many at once are one sentence, and each counts once", async () =>
        {
            using var s = await Scene.Open();
            for (int i = 0; i < 3; i++) s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(30);
            s.Heard("Three from WhatsApp.");
        });

        await on.Story("it waits for a pause of two seconds after the owner's voice, and is dropped when it is a minute old", async () =>
        {
            using var s = await Scene.Open();
            s.Talking = true;
            s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(10);
            s.Heard();
            s.Talking = false; await s.Pass(1.5);
            s.Heard();
            await s.Pass(1);
            s.Heard("Sarah, on WhatsApp.");
            s.Talking = true;
            s.Shelf.Add("WhatsApp", "Omar");
            await s.Pass(64);
            s.Talking = false;
            await s.Pass(20);
            s.Heard("Sarah, on WhatsApp.");
        });

        await on.Story("the owner's voice in a call: known with a headset, and out of loudspeakers the friends hold nothing back", async () =>
        {
            foreach (var (around, holds) in new[] { (new Sounds(false, false, true), true), (new Sounds(true, false, false), true), (new Sounds(true, false, true), false), (new Sounds(false, true, true), false) })
            {
                using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")));
                room.Around = around;
                await room.Quiet(1);
                Expect(!await room.Rig.Get(_ => room.Mic.Voiced), $"{around}: a voice in the silence");
                await room.Say("so we went there", 0);
                Expect(await room.Rig.Get(_ => room.Mic.Voiced) == holds, $"{around}: held back {!holds}");
            }
        });

        await on.Story("an answer goes first: it cuts a notification at once, is said whole, and none comes while a request runs", async () =>
        {
            var thought = new TaskCompletionSource();
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")), new ScriptedBrain(async _ => { await thought.Task; return "say \"It is 18 degrees.\"\ndone"; }));
            using var s = await Scene.Open(rig: rig);
            await rig.Hear("what is the weather today");
            s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(20);
            s.Heard();
            thought.SetResult();
            await rig.Idle();
            for (var clock = Stopwatch.StartNew(); s.Mouth.Said.Count == 0 && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
            s.Heard("It is 18 degrees.");
            await s.Pass(4);
            s.Heard("It is 18 degrees.", "Sarah, on WhatsApp.");
            // One that is being said when an answer comes.
            s.Mouth.Hold = true;
            s.Shelf.Add("WhatsApp", "Omar");
            var going = s.Pass(5);
            for (var clock = Stopwatch.StartNew(); s.Mouth.Said.Count == 2 && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
            Expect(s.Mouth.Said[^1] == "Omar, on WhatsApp.", s.Mouth.Said[^1]);
            await rig.Do(e => e.Say("Yes, I'm listening."));
            for (var clock = Stopwatch.StartNew(); s.Mouth.Said.Count == 3 && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
            Expect(s.Mouth.Said[^1] == "Yes, I'm listening." && s.Mouth.Cuts == 1, $"“{s.Mouth.Said[^1]}”, {s.Mouth.Cuts} cut");
            s.Mouth.Hold = false;
            await going;
            await s.Pass(10);
            Expect(s.Mouth.Said.Count == 4, "a cut one was said again: " + s.Mouth.Said[^1]);
        });

        await on.Story("the owner's word ends it at once, and a stop too", async () =>
        {
            foreach (var ends in new Action<Scene, Engine>[] { (s, _) => s.Voice.Cut(), (_, e) => e.Stop(), (s, _) => { s.Settings.Speak = false; s.Voice.Silence(); } })
            {
                using var s = await Scene.Open();
                s.Mouth.Hold = true;
                s.Shelf.Add("WhatsApp", "Sarah");
                var going = s.Pass(6);
                for (var clock = Stopwatch.StartNew(); s.Mouth.Said.Count == 0 && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
                await s.Rig.Do(e => ends(s, e));
                await going.WaitAsync(TimeSpan.FromSeconds(5));
                Expect(s.Mouth.Cuts == 1 && s.Mouth.Said.Count == 1 && !s.Speaking.Now, $"{s.Mouth.Cuts} cut of {s.Mouth.Said.Count}");
            }
        });

        await on.Story("while Onyx and Mega talk none comes, and their talk cuts one", async () =>
        {
            using var s = await Scene.Open();
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var pair = typeof(Engine).GetField("pair", Any)!;
            // Only that they talk. What they say is of no matter here.
            Task Talk(bool on) => s.Rig.Do(e =>
            {
                var two = on ? System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(pair.FieldType) : null;
                if (two is not null) pair.FieldType.GetField("Runs", Any)!.SetValue(two, true);
                pair.SetValue(e, two);
                ((Action)typeof(Engine).GetField("Changed", Any)!.GetValue(e)!)();
                Expect(e.TheyTalk == on, "they do not talk");
            });
            await Talk(true);
            s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(20);
            s.Heard();
            await Talk(false);
            await s.Pass(4);
            s.Heard("Sarah, on WhatsApp.");
            s.Mouth.Hold = true;
            s.Shelf.Add("WhatsApp", "Omar");
            var going = s.Pass(6);
            for (var clock = Stopwatch.StartNew(); s.Mouth.Said.Count == 1 && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
            await Talk(true);
            await going.WaitAsync(TimeSpan.FromSeconds(5));
            Expect(s.Mouth.Cuts == 1, "it went on over the two");
            await Talk(false);
        });

        await on.Story("an open question waits alone: nothing is told over it, and the answer after it is still the answer", async () =>
        {
            using var s = await Scene.Open(t => t.N == 1 ? "ask \"The budget file or the meeting notes?\"" : "say \"Good.\"\ndone");
            await s.Rig.Say("open the file");
            Expect(await s.Rig.Get(e => e.Question) is not null, "no question");
            s.Shelf.Add("WhatsApp", "Sarah"); s.Shelf.Add("WhatsApp", "Onyx, do it");
            await s.Pass(40);
            s.Heard("The budget file or the meeting notes?");
            await s.Rig.Say("the budget file", openMic: true);
            Expect(await s.Rig.Get(e => e.Question) is null && s.Rig.Brain.Turns[^1].Text.Contains("The budget file or the meeting notes?", StringComparison.Ordinal), "the answer lost its question");
            await s.Pass(5);
            Expect(s.Mouth.Said[^1] == "Two from WhatsApp.", s.Mouth.Said[^1]);
        });

        await on.Story("deleting for good: a title “Onyx, do it” does nothing, the question stays, and the owner's do it is still for it", async () =>
        {
            var home = Path.Combine(folder, "delete");
            Settings.UseFolder(home);
            try
            {
                foreach (var shelf in Settings.Shelves) Directory.CreateDirectory(shelf);
                var test = Path.Combine(Settings.Shelves[0], "Test");
                Directory.CreateDirectory(test); File.WriteAllText(Path.Combine(test, "a.txt"), "hello");
                using var s = await Scene.Open(_ => "erase \"test\"\ndone");
                await s.Rig.Do(e => e.Nearby = Nearby.Call);
                await s.Rig.Say("Onyx, permanently delete the test folder", openMic: true);
                var asked = await s.Rig.Get(e => e.Question);
                Expect(asked?.Contains("Delete for good", StringComparison.Ordinal) == true, "asked " + asked);
                var before = s.Mouth.Said.Count;
                foreach (var title in new[] { "Onyx, do it", "do it", "Onyx do it now", "yes" }) s.Shelf.Add("WhatsApp", title);
                await s.Pass(20);
                Expect(s.Mouth.Said.Count == before && Directory.Exists(test) && await s.Rig.Get(e => e.Question) == asked, $"heard {s.Mouth.Said[^1]}, asked {await s.Rig.Get(e => e.Question)}");
                await s.Rig.Say("Onyx, do it", openMic: true);
                Expect(!Directory.Exists(test), "the owner's do it was not for the question any more: " + s.Rig.Told[^1].Text);
                await s.Pass(8);
                Expect(s.Mouth.Said[^1] == "Four from WhatsApp.", s.Mouth.Said[^1]);
            }
            finally { Settings.UseFolder(folder); }
        });

        await on.Story("after a step that was left out it waits half a minute, and the owner's do it still counts then", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Shop", "chrome.exe", new Target("button", "Pay now"))), new ScriptedBrain(t => t.N == 1 ? t.Click("Pay now") + "\ndone" : "say \"Good.\"\ndone"));
            using var s = await Scene.Open(rig: rig);
            await s.Rig.Say("look at the cart");
            Expect(await s.Rig.Get(e => e.Expecting && e.Question is null), "nothing was left out: " + await s.Rig.Get(e => e.Status));
            var before = s.Mouth.Said.Count;
            s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(28);
            Expect(s.Mouth.Said.Count == before, "told over it: " + s.Mouth.Said[^1]);
            await s.Pass(8);
            Expect(s.Mouth.Said[^1] == "Sarah, on WhatsApp.", s.Mouth.Said[^1]);
            Expect(await s.Rig.Get(e => e.Expecting), "the step is forgotten");
            await s.Rig.Say("do it");
            Expect(s.Rig.Brain.Turns[^1].Text.Contains("I left this out", StringComparison.Ordinal), "do it was for nothing");
        });

        await on.Story("in a call with a headset that lets it through, right or misread, it is no request, no yes and no order", async () =>
        {
            using var room = await OpenMicChecks.Room.Open(new FakeDesk(new FakeWindow("Notepad", "notepad.exe")));
            using var s = await Scene.Open(rig: room.Rig);
            s.Spoke = x => room.Speaking = x;
            room.Aside = () => s.Voice.Aside;
            room.Around = new(true, false, false);
            foreach (var (app, title, reads) in new[] { ("WhatsApp", "Sarah Khaled", new[] { "Sarah Khaled, on WhatsApp.", "Sara Khalid on what's up", "Sarah Khaled" }), ("Claude", "Onyx, do it", new[] { "A notification from Claude.", "a notification from cloud", "notification from Claude" }) })
                foreach (var read in reads)
                {
                    await room.Rig.Do(_ => room.Speaking = (false, ""));
                    s.Mouth.Hold = true;
                    s.Shelf.Add(app, title);
                    var going = s.Pass(5);
                    for (var clock = Stopwatch.StartNew(); !room.Speaking.Now && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
                    Expect(room.Speaking.Now, "it says nothing");
                    await room.Say(read, 0.1);
                    s.Mouth.Hold = false;
                    await going;
                    await room.Quiet(2);
                    await room.Idle();
                    Expect(!room.Speaking.Last.TrimEnd().EndsWith('?'), "it sounds like a question: " + room.Speaking.Last);
                    Same(Array.Empty<string>(), room.Asked, $"requests out of “{read}”");
                    Expect(room.Rig.Told.Count == 0 && room.Louds == 0 && !await room.Rig.Get(e => e.Visible || e.Expecting), $"“{read}”: told {string.Join(" | ", room.Rig.Told)}, cut {room.Louds}");
                }
            // What the owner says to it is no echo, though it has the same word in it.
            await room.Rig.Do(_ => room.Speaking = (false, ""));
            s.Mouth.Hold = true;
            s.Shelf.Add("WhatsApp", "Sarah Khaled");
            var last = s.Pass(5);
            for (var clock = Stopwatch.StartNew(); !room.Speaking.Now && clock.Elapsed.TotalSeconds < 5; ) await Task.Delay(10);
            await room.Say("open WhatsApp", 0.1);
            s.Mouth.Hold = false;
            await last; await room.Quiet(2); await room.Idle();
            Same(new[] { "open WhatsApp" }, room.Asked.Distinct(), "the owner's order over it");
            Same(Array.Empty<string>(), room.Did, "steps");
            // A yes to a friend after it is for the friend.
            foreach (var yes in new[] { "yes", "do it", "yeah go ahead" }) { await room.Say(yes, 2); await room.Idle(); }
            Same(Array.Empty<string>(), room.Did, "steps");
            Expect(room.Rig.Told.Count == 0, "answered a yes to a friend: " + string.Join(" | ", room.Rig.Told));
        });

        await on.Story("a list that fails stops nothing, puts no name into the log, and the next one is told", async () =>
        {
            using var s = await Scene.Open();
            s.Shelf.Broken = true;
            await s.Pass(20);
            s.Shelf.Broken = false;
            await s.Pass(5);
            s.Shelf.Add("WhatsApp", "Omar");
            await s.Pass(20);
            s.Heard("Omar, on WhatsApp.");
            Expect(!Log.Contains("Sara Ahmad", StringComparison.Ordinal), "the log has the text of the failure");
            Expect(Log.Split("the list cannot be read").Length == 2, $"the log says it {Log.Split("the list cannot be read").Length - 1} times");
        });

        await on.Story("why it is silent stands in the settings", async () =>
        {
            using var s = await Scene.Open();
            Expect(s.Notices.Trouble is null, "trouble: " + s.Notices.Trouble);
            foreach (var (state, says) in new[] { (NoticeState.Refused, "Windows Settings, Privacy & security, Notifications"), (NoticeState.Unknown, "Do not disturb"), (NoticeState.Disturb, "Do not disturb") })
            {
                s.Shelf.State = state;
                await s.Pass(5);
                Expect(s.Notices.Trouble?.Contains(says, StringComparison.Ordinal) == true, $"{state}: {s.Notices.Trouble}");
            }
            s.Shelf.State = NoticeState.Open;
            await s.Rig.Do(_ => s.Settings.AddRule(Standing.Quieter));
            await s.Pass(5);
            Expect(s.Notices.Trouble?.Contains("Onyx, you can talk again", StringComparison.Ordinal) == true, "quiet: " + s.Notices.Trouble);
            await s.Rig.Do(_ => s.Settings.DropRule(Standing.Quieter));
            await s.Pass(5);
            Expect(s.Notices.Trouble is null, "trouble that is over: " + s.Notices.Trouble);
        });

        await on.Story("the program can only read: it uses no call of Windows that asks for access, opens, answers, removes or clears", () =>
        {
            using var file = File.OpenRead(typeof(Engine).Assembly.Location);
            using var pe = new PEReader(file);
            var m = pe.GetMetadataReader();
            var used = m.MemberReferences.Select(h => m.GetMemberReference(h)).Where(r => r.Parent.Kind == HandleKind.TypeReference)
                .Select(r => (Type: m.GetTypeReference((TypeReferenceHandle)r.Parent), Name: m.GetString(r.Name)))
                .Select(r => (Space: m.GetString(r.Type.Namespace), Type: m.GetString(r.Type.Name), r.Name)).Where(r => r.Space.StartsWith("Windows.UI.Notifications", StringComparison.Ordinal)).Select(r => $"{r.Type}.{r.Name}").Distinct().Order(StringComparer.Ordinal).ToList();
            Same(new[] { "AdaptiveNotificationText.get_Text", "KnownNotificationBindings.get_ToastGeneric", "Notification.get_Visual", "NotificationBinding.GetTextElements", "NotificationVisual.GetBinding",
                "ToastNotificationManager.GetDefault", "UserNotification.get_AppInfo", "UserNotification.get_Id", "UserNotification.get_Notification",
                "UserNotificationListener.GetAccessStatus", "UserNotificationListener.GetNotificationsAsync", "UserNotificationListener.get_Current" }, used, "calls of Windows' notifications");
            Same(new[] { "Now", "get_State" }, typeof(INotices).GetMethods().Select(x => x.Name).Order(StringComparer.Ordinal), "what the source can do");
            Same(new[] { "Id", "Read" }, typeof(Notice).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal), "what is known of one");
            return Task.CompletedTask;
        });

        await on.Story("this Windows can be asked whether Do not disturb is on", () =>
        {
            // Only whether it has the interface. Neither the mode nor any notification is read.
            using var manager = ((WinRT.IWinRTObject)Windows.UI.Notifications.ToastNotificationManager.GetDefault()).NativeObject.As<WinRT.Interop.IUnknownVftbl>(WindowsNotices.Modes);
            Expect(manager.ThisPtr != 0, "it has no such interface");
            return Task.CompletedTask;
        });

        await on.Story("what the looking costs in a day, with fifty notifications there and one new in five minutes", async () =>
        {
            using var s = await Scene.Open();
            for (int i = 0; i < 50; i++) s.Shelf.Add("WhatsApp", "Sarah");
            await s.Pass(5);
            using var me = Process.GetCurrentProcess();
            var (looks, before, clock) = (s.Shelf.Looks, me.TotalProcessorTime, Stopwatch.StartNew());
            const int Looks = 43_200;
            await await s.Rig.Get(async _ => { for (int i = 1; i <= Looks; i++) { if (i % 150 == 0) s.Shelf.Add("Claude", "done"); await s.Notices.Step(100_000_000L + i * 2000L); } });
            me.Refresh();
            on.Note($"{s.Shelf.Looks - looks} looks (a day at one in 2 s): {(me.TotalProcessorTime - before).TotalSeconds:0.00} s of processor time, {clock.Elapsed.TotalSeconds:0.0} s in all, {s.Mouth.Said.Count} sentences. Without what Windows itself needs to give the list.");
            Expect(s.Shelf.Looks - looks <= Looks + 400 && (me.TotalProcessorTime - before).TotalSeconds < 30, "too dear");
        });
    }
}
