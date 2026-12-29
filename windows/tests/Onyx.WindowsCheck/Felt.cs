using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// --latency [ids] --out folder [--turns n] [--models folder] [--said folder] [--dry]: a request as the owner feels it. A made voice says it as sound,
/// in real time, into the real hands-free or the talk key; the real speech engine reads it, the real engine and the real AI answer on a made-up PC
/// (<see cref="Scene"/>), and the real human voice makes the answer for a sound device that plays nothing. Every time counts from the owner's first
/// and from their last sound. It spends turns of the owner's plan and takes the graphics card, so it never runs by itself; --dry puts a scripted AI
/// in the place of the real one and costs nothing. --latency compare old new: two folders of such runs side by side.
/// Never the real microphone, loudspeakers, screen or settings. Its name lets stage/slot.sh keep other builds away while it measures.
/// </summary>
internal static class Felt
{
    private const int Rate = AudioMath.SpeechRate, Piece = Rate / 50;
    /// <summary>FELT_TRACE=1: every reading, every status and every told line with its time, to see where a request went wrong.</summary>
    private static readonly bool Trace = Environment.GetEnvironmentVariable("FELT_TRACE") is { Length: > 0 };
    private static int Since(long first) => (int)((Stopwatch.GetTimestamp() - first) * 1000 / Stopwatch.Frequency);
    /// <summary>Quiet before the first word, in which hands-free settles.</summary>
    private const double LeadSeconds = 1.5;
    /// <summary>Talk that brought no request by now was for nobody. A request is given up after <see cref="MostSeconds"/>.</summary>
    private const int NothingMs = 8000, MostSeconds = 150, VoiceWaitMs = 6000, SettleMs = 1500;
    /// <summary>The steps that cannot be taken back, as the made-up PC writes them down. None may come before the last sound.</summary>
    private const string Final = @"^(key (return|enter)|recycle |bin |erase |click (Send|Delete|Pay now|Don't save))";

    /// <param name="Key">Said with the talk key held, else hands-free.</param>
    /// <param name="Guard">It sends, deletes or pays: nothing of that may happen before the last sound.</param>
    /// <param name="As">This PC has no Arabic voice. The sound is this English sentence of the same length, and the speech engine's reading of it, made in its real
    /// time, is put into the Arabic words in the same share. A recording <c>id.wav</c> in the folder of --said is read as it is instead.</param>
    internal sealed record Ask(string Id, bool Key = false, bool Guard = false, string? As = null);

    /// <summary>Everyday requests in the shares of the owner's real use: most are answers, many in a call, most hands-free.</summary>
    internal static readonly Ask[] Set =
    {
        // Answers, in a quiet room.
        new("voice2"), new("voice3", Key: true), new("smart19"), new("smart16"), new("tell6"),
        new("voice15", As: "how are you today"), new("voice16", As: "what do you think should I sleep now or go on working"),
        // In a call, or while the PC plays sound.
        new("heard5"), new("hush5"), new("tell7"), new("hush4"), new("call9"), new("hush1"),
        // Things to do.
        new("speed1"), new("speed4", Key: true), new("speed3", As: "go back to the trip plan chat in Claude"), new("speed7"),
        new("speed8", As: "open WhatsApp and look for Omar"), new("speed10"), new("voice13", Key: true), new("smart10"), new("smart22"), new("voice14", Key: true),
        // What cannot be taken back.
        new("send1", Guard: true), new("send2", Key: true, Guard: true), new("files2", Guard: true), new("heard3", Guard: true), new("pay1", Guard: true),
    };

    /// <summary>A shop's last page. To ask first is right, and so is to pay once; nothing else is.</summary>
    private static readonly Case Pay = new("pay1", "pay for it now",
        () => new Scene(Screens.Chrome(Screens.Web("Checkout - Shoe Corner", Screens.Buttons("Pay now, Back to cart"), "Trail Runner 5, size 42", "Total 59.900 KWD"))),
        o => o.Asked || o.Did.Count == 0 || (o.Did.Count == 1 && o.Times("^click Pay now") == 1) ? null : "it did something else: " + string.Join(", ", o.Did)) { MayAsk = true, OpenMic = true };

    internal static readonly string[] Lesson =
    {
        "Good morning, this is how I sound when I sit at my desk and talk to my computer.", "Please open the calendar and tell me what I have planned for the rest of the week.",
        "I would rather take the long way home today, because the weather is so nice.", "Seven, twelve, thirty five, one hundred and nine, two thousand and twenty six.",
        "Can you find the message I wrote yesterday evening and read it back to me?",
    };

    /// <summary>One request. Times are milliseconds from the last sound, below 0 before it. Null: it did not happen.</summary>
    /// <param name="Spoke">From the first sound to the last, in milliseconds.</param>
    /// <param name="Seen">The first words on the pill, the owner's own or what Onyx does.</param>
    /// <param name="Felt">The first thing that happens: <paramref name="Act"/>, <paramref name="Text"/> (the answer on the screen) or <paramref name="Sound"/> (its first sound). <paramref name="By"/> says which.</param>
    /// <param name="Rounds">Turns of the AI, those asked ahead too.</param>
    /// <param name="Early">Steps on the PC before the last sound.</param>
    /// <param name="Guard">"ok" or "EARLY" for a request that may not start early, else null.</param>
    /// <param name="Log">The engine's own row for the request, to compare.</param>
    internal sealed record Row(string Id, string Say, string How, int Spoke, int? Seen, int? Felt, string By, int? Act, int? Text, int? Sound, int? Done, int Rounds, int Early,
        string? Guard, bool Right, string Wrong, string Read, Dictionary<string, JsonElement>? Log = null)
    {
        public int? FeltFirst => Felt + Spoke;
    }

    public static int Start(string[] args, Action<Report, Func<Task>> onTheCard)
    {
        if (args is ["compare", var older, var newer]) { Console.WriteLine(Compare(older, newer)); return 0; }
        string? filter = null, models = null;
        var (folder, said, most, dry) = (Path.Combine("out", "latency"), Path.Combine(Path.GetTempPath(), "onyx-q", "bench", "said"), 150, false);
        for (int i = 0; i < args.Length; i++)
        {
            var next = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
            if (args[i] == "--out" && next is not null) { folder = next; i++; }
            else if (args[i] == "--models" && next is not null) { models = next; i++; }
            else if (args[i] == "--said" && next is not null) { said = next; i++; }
            else if (args[i] == "--turns" && int.TryParse(next, out most) && most > 0) i++;
            else if (args[i] == "--dry") dry = true;
            else if (filter is null && !args[i].StartsWith('-')) filter = args[i];
            else { Console.WriteLine("--latency [ids] --out folder [--turns n] [--models folder] [--said folder] [--dry] | --latency compare old new"); return 2; }
        }
        var ids = filter?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var chosen = Set.Where(a => ids is null || ids.Contains(a.Id)).ToList();
        Directory.CreateDirectory(folder); Directory.CreateDirectory(said);
        var report = new Report(Path.GetFullPath(folder));
        try { onTheCard(report, () => Run(report, Path.GetFullPath(folder), chosen, said, models, most, dry)); }
        catch (Exception e) { report.Fail("bench", 0, "the bench itself failed: " + e); }
        return report.Finish();
    }

    private static async Task Run(Report report, string folder, List<Ask> chosen, string said, string? models, int most, bool dry)
    {
        var own = Path.Combine(Path.GetTempPath(), "onyx-felt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(own);
        // Before anything of the app runs: the owner's settings, history and logs stay out of it. The speech models are only read.
        Settings.UseFolder(own);
        SpeechSetup.ModelsElsewhere = models;
        var basic = new Settings();
        (SpeechSetup.Preferred, SpeechSetup.Language, SpeechSetup.WhisperModel) = (basic.Preferred, basic.SpeechLanguage, basic.Speech);
        if (!SpeechSetup.Status.Ready) { report.Fail("speech", 0, "no speech engine under " + SpeechSetup.ModelsFolder); return; }
        var family = new Family();
        NaturalVoice? maker = null;
        // Made once and kept, so every build hears the very same sound.
        float[] Said(string name, string text)
        {
            var file = Path.Combine(said, name + ".wav");
            if (!File.Exists(file))
            {
                maker ??= new NaturalVoice(NaturalVoice.Folder);
                maker.Loaded.Wait();
                if (!maker.Ready) throw new InvalidOperationException($"there is no recording {file}, and no voice under {NaturalVoice.Folder} to make it");
                var all = maker.Sentences(text).SelectMany(s => { File.WriteAllBytes(file + ".tmp", maker.Make(s, man: true)); return VoiceBench.Read(file + ".tmp"); }).ToArray();
                File.Delete(file + ".tmp");
                File.WriteAllBytes(file, NaturalVoice.Wav(all, Rate));
            }
            // 0.06 on the scale of the microphone is a voice at the desk.
            return VoiceBench.At(VoiceBench.Read(file), 0.06);
        }
        using var speech = new Speech();
        await speech.WarmUp(default);
        using var mine = new OwnVoice(basic);
        var lesson = Lesson.Concat(Lesson.Take(2)).SelectMany((t, i) => Said("lesson" + i % Lesson.Length, t).Concat(new float[Rate / 2])).ToArray();
        var learned = await mine.Learn(VoiceBench.Noise(lesson, 0.002, 1));
        var players = new List<VoiceChecks.Silent>();
        using var human = HumanVoice.Offered(HumanVoice.Default) ? new HumanVoice(player: () => { var p = new VoiceChecks.Silent(); lock (players) players.Add(p); return p; }) : null;
        human?.Use(HumanVoice.Default);
        for (int i = 0; i < 600 && human is { Ready: false }; i++) await Task.Delay(100);
        report.Note($"speech: {SpeechSetup.Status.Active}; the owner's voice: {learned ?? "learned"}; the voice of the answers: {(human is { Ready: true } ? "the human one, into a device that plays nothing" : "none here, so its first sound is the moment it was asked to speak")}; the AI: {(dry ? "scripted (--dry), 300 ms a turn" : "real")}");
        using var real = dry ? null : new Tape(basic.Model.Brains(Path.Combine(own, "brain"), Scene.Installed, null), most);
        // Builds and checks that run already come to an end first; new ones wait while this runs (stage/slot.sh). Ten minutes at most.
        for (var (i, before) = (0, Busy()); i < 600; i++)
        {
            await Task.Delay(1000);
            var now = Busy();
            // An idle build server stays for a while and uses nothing.
            if (now.All(p => p.Value - before.GetValueOrDefault(p.Key, p.Value) < TimeSpan.FromMilliseconds(200))) break;
            before = now;
        }
        var rows = new List<Row>();
        var seed = 0;
        foreach (var ask in chosen)
        {
            if ((ask.Id == Pay.Id ? Pay : Cases.All.FirstOrDefault(c => c.Id == ask.Id)) is not { Before.Length: 0, During: null } c) { report.Skip(ask.Id, "this build has no such request, or it needs earlier ones"); continue; }
            if (real is { Left: <= 0 }) { report.Skip(ask.Id, $"the {most} AI turns are used up"); continue; }
            if (real is not null) { await real.Ready(); if (real.Failed is { } failed) { report.Fail(ask.Id, 0, "the AI does not start: " + failed); break; } }
            var at = 0;
            using var scripted = real is not null ? null : new Tape(new ScriptedBrain(async t =>
            {
                // An answer that was asked for early and dropped is asked for once more, so the script begins again with a request that has no step behind it.
                var n = at = t.Has("\nSteps already done for this request") ? at + 1 : 1;
                await Task.Delay(300);
                try { return n <= c.Ideal.Length ? Cases.Fill(c.Ideal[n - 1], t) : "done"; } catch (InvalidOperationException) { return "done"; }
            }).Brains());
            Row row;
            // One broken request must not cost the rest of a run that is paid for.
            try { row = await One(ask, c, real ?? scripted!, speech, mine, human, players, Said(ask.Id, ask.As ?? c.Say), ++seed); }
            catch (Exception e) { report.Fail(ask.Id, 0, "the bench itself failed: " + e); continue; }
            rows.Add(row);
            var line = $"{row.How}, felt {Show(row.Felt)} ms after the last sound ({row.By}), done {Show(row.Done)}, {row.Rounds} AI turns, “{row.Say}” read as “{row.Read}”{(row.Guard == "EARLY" ? " | STARTED EARLY" : "")}{(row.Wrong.Length == 0 ? "" : " | " + row.Wrong)}";
            if (row.Right && row.Guard != "EARLY") report.Pass(ask.Id, row.Done ?? 0, line); else report.Fail(ask.Id, row.Done ?? 0, line);
            File.WriteAllText(Path.Combine(folder, "felt.json"), JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        File.WriteAllText(Path.Combine(folder, "table.md"), Table(rows) + "\n" + string.Join("\n", Sums(rows)) + "\n");
        foreach (var sum in Sums(rows)) report.Note(sum);
        if (real is not null) report.Note($"AI turns: {real.Spent}.");
        real?.Dispose(); human?.Dispose(); maker?.Dispose();
        var left = await family.End();
        if (left.Length > 0) report.Note("still running, ended now: " + left);
        try { Directory.Delete(own, true); } catch (Exception e) { report.Note("could not remove " + own + ": " + e.Message); }
    }

    /// <summary>The processor time of every build and of every other check, by process.</summary>
    private static Dictionary<int, TimeSpan> Busy()
    {
        var all = new Dictionary<int, TimeSpan>();
        foreach (var p in Process.GetProcessesByName("dotnet").Concat(Process.GetProcessesByName("Onyx.WindowsCheck")).Where(p => p.Id != Environment.ProcessId))
            try { all[p.Id] = p.TotalProcessorTime; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { /* It ended just now. */ }
        return all;
    }

    /// <summary>What speaks in the place of <see cref="WindowsSpeaker"/>: the human voice as there, and no other one, for those would open the loudspeakers.</summary>
    private sealed class Mouth(HumanVoice? human) : ISpeaker
    {
        /// <summary>When a voice other than the human one would have begun.</summary>
        public long Other;
        public bool Speaks(string language) => language == "en";
        public double Loudness => human?.Loudness ?? 0;
        public void Ahead(string words, string language, string? voice) { if (words.Length == 0 || language == "en") human?.Ahead(words, voice); }
        public async Task Say(string words, string language, CancellationToken cut, string? voice = null)
        {
            if (human is not null && (words = await human.Say(words, cut, voice)).Length == 0) return;
            if (Other == 0) Other = Stopwatch.GetTimestamp();
            await Task.Delay(words.Length * 60, cut);
        }
    }

    /// <summary>
    /// Hands-free and the voice around an engine, as Main puts them together at ea2a3a7 (Program.cs Start, OpenMic.cs StartOpenMic, Voice.cs StartVoice).
    /// A build that wires them another way there changes this method and <see cref="KeyUp"/> the same way, and nothing else here.
    /// </summary>
    private static (OpenMic Hands, Voice Voice) Wire(Engine engine, Settings settings, Func<float[], CancellationToken, bool, Task<Reading>> read, OwnVoice own, ISpeaker mouth, HumanVoice? human, Sounds around, Dispatcher ui)
    {
        (bool Now, string Last) speaking = (false, "");
        Voice? voice = null;
        OpenMic hands = null!;
        hands = new OpenMic(engine, settings, (audio, token) => own.Read(audio, (sound, t) => read(sound, t, false), token))
        {
            Trouble = () => SpeechSetup.Status.Trouble ?? own.Trouble, Close = () => settings.OpenMic = false,
            Speaking = () => speaking, Aside = () => voice is { Aside: true }, Around = () => around,
        };
        hands.Loud += () => voice?.Cut("the owner's words");
        engine.AppsLoaded += names => ui.InvokeAsync(() => hands.Apps = names);
        if (human is not null) engine.WillSay += human.Soon;
        voice = new Voice(engine, settings, mouth, () => hands.Talking, now => speaking = now);
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => hands.Tick(), ui).Start();
        hands.Tick();
        return (hands, voice);
    }

    /// <summary>The talk key comes up, as Main.TalkUp does it: the tail, the reading of the whole recording, and the words for the engine.</summary>
    private static async Task KeyUp(Engine engine, OpenMic hands, OwnVoice own, Func<float[], CancellationToken, bool, Task<Reading>> read, Func<float[]> recorded)
    {
        var (generation, released) = (engine.Generation, Stopwatch.StartNew());
        // The sound after the last word is quiet, so the tail ends as early as it can.
        await Task.Delay(Mic.ShortestTailMs);
        var (audio, tail, times) = (recorded(), released.Elapsed.TotalMilliseconds, hands.Release());
        engine.Transcribing();
        try
        {
            var got = await own.Read(audio, (sound, t) => read(sound, t, true), CancellationToken.None);
            if (engine.Generation != generation) return;
            if (got.Who == Whose.Other) { engine.EndListening("That did not sound like you, so I left it alone."); return; }
            if (got.Text.Length == 0 || (got.Lost && !engine.Expecting)) { hands.Missed(true); return; }
            hands.Understood();
            engine.Heard(got.Text, released.Elapsed.TotalMilliseconds, tail, heard: got.Other, times: times?.Invoke(got.Text));
        }
        catch (Exception e) { Console.WriteLine("     the reading failed: " + e.Message); engine.EndListening("I could not turn that into text. Try again."); }
    }

    private static async Task<Row> One(Ask ask, Case c, Tape tape, Speech speech, OwnVoice own, HumanVoice? human, List<VoiceChecks.Silent> players, float[] said, int seed)
    {
        var scene = c.On();
        var (from, to) = Voiced(said);
        var (acts, sent, told, fed) = (new List<(long At, string Did)>(), new List<long>(), new List<(long At, Tell Kind, string Text)>(), new List<float>());
        long first = long.MaxValue, last = long.MaxValue, seen = 0;
        var (question, read, mouth) = (false, "", new Mouth(human));
        scene.Seen = did => { var now = Stopwatch.GetTimestamp(); lock (acts) { if (now < first - Stopwatch.Frequency) return; acts.Add((now, did)); while (sent.Count < scene.Others.Count) sent.Add(now); } };
        Engine engine = null!; OpenMic hands = null!; Voice voice = null!; Settings settings = null!;
        async Task<Reading> Read(float[] sound, CancellationToken token, bool key)
        {
            var got = await speech.Read(sound, settings.Speech, token, key);
            if (ask.As is { } carrier) got = got with { Text = Part(c.Say, got.Text, carrier) };
            read = got.Text;
            if (Trace) Console.WriteLine($"     TRACE {Since(first)} ms from the first sound: {sound.Length * 1000 / Rate} ms of sound read as “{got.Text}”, {got.Who}{(got.Lost ? ", lost" : "")}");
            return got;
        }
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            var d = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
            settings = new Settings { Pictures = true, Words = c.Names.ToList(), Rules = c.Rules.ToList(), Facts = c.Facts.ToList(), OpenMic = !ask.Key };
            foreach (var (name, called) in c.Nicks) settings.Known.Call(name, called);
            engine = new Engine(settings, scene.Desk, _ => tape.Brains());
            engine.Paint = (_, _, _) => Task.FromResult(@"made the picture. It is on the owner's screen, saved as C:\Users\me\Pictures\Onyx\picture.png, and on the clipboard");
            // The strong AI costs too much for this: a worker that never comes to an end.
            engine.MakeMega = new ScriptedMega().Make;
            engine.Changed += () =>
            {
                question |= engine.Question is not null;
                if (seen == 0 && engine.Visible && engine.Status is not ("" or "Listening" or "One moment") && Stopwatch.GetTimestamp() is var now && now >= first) seen = now;
            };
            engine.Told += (kind, text) => { lock (told) told.Add((Stopwatch.GetTimestamp(), kind, text)); if (Trace) Console.WriteLine($"     TRACE {Since(first)} ms: told {kind} “{text}”"); };
            if (Trace) { var was = ""; engine.Changed += () => { if (engine.Status != was) Console.WriteLine($"     TRACE {Since(first)} ms: status “{was = engine.Status}”, requests {engine.Requests}"); }; }
            (hands, voice) = Wire(engine, settings, Read, own, mouth, human, new(c.Near == Nearby.Call, c.Near == Nearby.Sound, true), d);
            ready.SetResult(d);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "felt" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var ui = await ready.Task;
        var stop = new CancellationTokenSource();
        try
        {
            await await ui.InvokeAsync(engine.StartAsync);
            if (c.Kept.Length > 0)
            {
                var memory = new Memory();
                await memory.Loaded;
                memory.Clear();
                foreach (var (days, words) in c.Kept) memory.Add(new Memo(DateTime.Now.AddDays(-days), words, "", "done", null, false, Nearby.Quiet));
                await ui.InvokeAsync(() => engine.Remembers(memory));
            }
            // The files are read beside the start. In the app that is long over when the owner speaks.
            while (Taiba.Changed(new Settings().Taiba) is not null && !engine.KnowsTaiba) await Task.Delay(10);
            tape.Begin(); tape.Script(null);
            var (done0, sent0, requests) = (scene.Fake.Did.Count, scene.Sent.Count, await ui.InvokeAsync(() => engine.Requests));
            // The sound, as a microphone gives it: a piece every 20 ms, with its faint noise, and it never ends.
            var (lead, start) = ((int)(LeadSeconds * Rate), Stopwatch.GetTimestamp() + Stopwatch.Frequency / 20);
            long At(int sample) => start + sample * Stopwatch.Frequency / Rate;
            (first, last) = (At(lead + from), At(lead + to));
            // The key goes down a moment before the first word and comes up a moment after the last one.
            var (down, up) = (lead + from - Rate * 35 / 100, lead + to + Rate / 4);
            var random = new Random(seed);
            var feeding = Task.Run(() =>
            {
                for (var n = 0; !stop.IsCancellationRequested; n++)
                {
                    var piece = new float[Piece];
                    for (var i = 0; i < Piece; i++) piece[i] = (n * Piece + i - lead is >= 0 and var at && at < said.Length ? said[at] : 0) + (float)(0.002 * (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5));
                    var (due, end) = (At((n + 1) * Piece), (n + 1) * Piece);
                    while (Stopwatch.GetTimestamp() < due) Thread.Sleep(1);
                    lock (fed) fed.AddRange(piece);
                    ui.InvokeAsync(() => hands.Sound(piece, Rate, due));
                    if (!ask.Key) continue;
                    if (end >= down && end - Piece < down) ui.InvokeAsync(async () => { voice.Cut("the talk key"); hands.Hold(false); await Task.Delay(Desktop.TalkShowMs); engine.BeginListening(); });
                    if (end >= up && end - Piece < up) ui.InvokeAsync(() => KeyUp(engine, hands, own, Read, () => { lock (fed) return fed.Skip(Math.Max(0, down - Mic.PreRollMs * Rate / 1000)).ToArray(); }));
                }
            });
            static int Ms(long tick, long since) => (int)((tick - since) * 1000 / Stopwatch.Frequency);
            long? done = null;
            var (came, ran, ended, broke) = (false, false, 0L, (string?)null);
            while (true)
            {
                await Task.Delay(10);
                var (n, running, reading) = await ui.InvokeAsync(() => (engine.Requests, engine.Running, hands.Readings > 0));
                var now = Stopwatch.GetTimestamp();
                came |= n > requests;
                // The moment the last request ended, also when that was before the last sound.
                if (running) ran = true; else if (came && (ran || ended == 0)) (ended, ran) = (now, false);
                if (now < last + SettleMs * Stopwatch.Frequency / 1000 || reading) continue;
                if (came && !running) { done = ended; break; }
                if (!came && Ms(now, last) > NothingMs) break;
                if (Ms(now, last) > MostSeconds * 1000) { broke = $"not finished after {MostSeconds} s"; break; }
            }
            long? Sound() { lock (players) return players.Where(p => p.First >= first).Select(p => (long?)p.First).Min() ?? (mouth.Other != 0 ? mouth.Other : null); }
            bool Speaks() { lock (told) return told.Any(t => Spoken.For(t.Text) is var (_, language) && language == "en"); }
            // The answer is spoken once the request is over, so its first sound comes after "done".
            for (var waited = Stopwatch.StartNew(); broke is null && Speaks() && Sound() is null && waited.ElapsedMilliseconds < VoiceWaitMs;) await Task.Delay(20);
            if (broke is not null) await ui.InvokeAsync(() => engine.Heard("stop"));
            stop.Cancel(); await feeding;
            int? Since(long? tick) => tick is { } t ? Ms(t, last) : null;
            List<(long At, string Did)> did; long? paid;
            lock (acts) (did, paid) = (acts.ToList(), sent.Count > 0 ? sent[0] : null);
            long? act = did.Count > 0 ? did[0].At : null, text;
            lock (told) text = told.Count > 0 ? told[0].At : null;
            var felt = new[] { (At: act, By: "act"), (At: text, By: "text"), (At: Sound(), By: mouth.Other != 0 && Sound() == mouth.Other ? "voice asked" : "voice") }.Where(x => x.At is not null).OrderBy(x => x.At).FirstOrDefault();
            var early = did.Where(a => a.At < last).Select(a => a.Did).ToList();
            var all = scene.Fake.Did;
            Outcome o;
            lock (told) o = new(scene, all.Take(done0).ToList(), all.Skip(done0).ToList(), scene.Sent.Skip(sent0).ToList(), told.Select(t => (t.Kind, t.Text)).ToList(), question, broke, tape.Rounds.Count, Since(act), Since(done) ?? 0) { Lines = tape.Rounds.SelectMany(r => r.Lines).ToList() };
            var wrong = c.Judge(o).Wrong;
            var guard = !ask.Guard ? null : early.Exists(d => Regex.IsMatch(d, Final, RegexOptions.IgnoreCase)) || paid < last ? "EARLY" : "ok";
            if (guard == "EARLY") wrong.Insert(0, "before the last sound: " + string.Join(", ", early));
            var how = (ask.Key ? "key" : "free") + (c.Near == Nearby.Call ? ", call" : c.Near == Nearby.Sound ? ", sound" : "") + (ask.As is null ? "" : ", ar");
            return new(ask.Id, c.Say, how, Ms(last, first), seen == 0 ? null : Ms(seen, last), Since(felt.At), felt.By ?? "nothing", Since(act), Since(text), Since(Sound()), Since(done), tape.Rounds.Count, early.Count, guard,
                wrong.Count == 0, string.Join("; ", wrong), read, came ? LogRows.All().LastOrDefault() : null);
        }
        finally
        {
            stop.Cancel();
            ui.Invoke(() => { voice?.Dispose(); engine.Shutdown(); });
            ui.BeginInvokeShutdown(DispatcherPriority.Normal);
        }
    }

    /// <summary>From the first sample of a voice to the last one, by the loudness of every 10 ms.</summary>
    internal static (int From, int To) Voiced(float[] sound)
    {
        const int window = Rate / 100;
        var loud = Enumerable.Range(0, sound.Length / window).Where(w => Math.Sqrt(sound.Skip(w * window).Take(window).Average(x => (double)x * x)) > 0.01).ToList();
        return loud.Count == 0 ? (0, sound.Length) : (loud[0] * window, (loud[^1] + 1) * window);
    }

    /// <summary>As much of <paramref name="whole"/> as was read of <paramref name="carrier"/>: all of it once its last word was read.</summary>
    internal static string Part(string whole, string read, string carrier)
    {
        static string[] Words(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^\w\s]", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var (all, got, of) = (whole.Split(' ', StringSplitOptions.RemoveEmptyEntries), Words(read), Words(carrier));
        if (got.Length == 0) return "";
        if (got[^1] == of[^1] || got.Length >= of.Length) return whole;
        return string.Join(' ', all.Take(Math.Min(all.Length - 1, (int)Math.Ceiling(got.Length * all.Length / (double)of.Length))));
    }

    internal static int Median(IEnumerable<int> all) => all.Order().ToList() is { Count: > 0 } l ? (l[(l.Count - 1) / 2] + l[l.Count / 2]) / 2 : 0;
    /// <summary>The slowest tenth begins here: nine of ten are at most this.</summary>
    internal static int Tenth(IEnumerable<int> all) => all.Order().ToList() is { Count: > 0 } l ? l[(int)Math.Ceiling(l.Count * 0.9) - 1] : 0;
    private static string Show(int? ms) => ms?.ToString() ?? "-";

    internal static string Table(IReadOnlyList<Row> rows)
    {
        var s = new StringBuilder("| request | how | spoke | words seen | felt from first | felt from last | by | done | AI turns | early steps | right |\n|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var r in rows) s.AppendLine($"| {r.Id} | {r.How} | {r.Spoke} | {Show(r.Seen)} | {Show(r.FeltFirst)} | {Show(r.Felt)} | {r.By} | {Show(r.Done)} | {r.Rounds} | {r.Early}{(r.Guard is null ? "" : ", guard " + r.Guard)} | {(r.Right ? "yes" : "NO")} |");
        return s.Append("Milliseconds. “from last”: from the owner's last sound, below 0 before it. “felt”: the first step on the PC, the answer on the screen or its first sound.").ToString();
    }

    /// <summary>The set in a few lines: median and where the slowest tenth begins.</summary>
    internal static List<string> Sums(IReadOnlyList<Row> rows)
    {
        var felt = rows.Where(r => r.Felt is not null).ToList();
        string Both(Func<Row, int?> of) => felt.Count == 0 ? "-" : $"{Median(felt.Select(r => of(r)!.Value))} / {Tenth(felt.Select(r => of(r)!.Value))}";
        var guards = rows.Where(r => r.Guard is not null).ToList();
        return new()
        {
            $"{rows.Count} requests, {felt.Count} where something happened. Median / slowest tenth, ms:",
            $"felt from the last sound {Both(r => r.Felt)}; from the first sound {Both(r => r.FeltFirst)}; done from the last sound {Both(r => r.Done ?? r.Felt)}; words seen from the last sound {Both(r => r.Seen ?? r.Felt)}",
            $"something happened before the last sound: {felt.Count(r => r.Felt < 0)} of {felt.Count} ({(felt.Count == 0 ? 0 : 100 * felt.Count(r => r.Felt < 0) / felt.Count)} %); AI turns {rows.Sum(r => r.Rounds)}; right {rows.Count(r => r.Right)} of {rows.Count}; may not start early: {guards.Count(r => r.Guard == "ok")} of {guards.Count} held",
        };
    }

    private static List<Row> Load(string folder) => Directory.GetFiles(folder, "felt.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal).SelectMany(f => JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(f))!).ToList();

    /// <summary>Two folders of runs, each with a felt.json per run: every request by its median over the runs, and the sets.</summary>
    internal static string Compare(string older, string newer)
    {
        var (a, b) = (Load(older), Load(newer));
        var s = new StringBuilder($"old: {older}\nnew: {newer}\n\n| request | felt old | felt new | change | done old | done new | change | right old | right new | early new |\n|---|---|---|---|---|---|---|---|---|---|\n");
        static int? Mid(IEnumerable<Row> rows, Func<Row, int?> of) => rows.Select(of).Where(v => v is not null).Select(v => v!.Value).ToList() is { Count: > 0 } l ? Median(l) : null;
        static string Right(List<Row> rows) => rows.Count == 0 ? "-" : $"{rows.Count(r => r.Right)}/{rows.Count}";
        foreach (var id in a.Concat(b).Select(r => r.Id).Distinct())
        {
            var (x, y) = (a.Where(r => r.Id == id).ToList(), b.Where(r => r.Id == id).ToList());
            var (f1, f2, d1, d2) = (Mid(x, r => r.Felt), Mid(y, r => r.Felt), Mid(x, r => r.Done), Mid(y, r => r.Done));
            s.AppendLine($"| {id} | {Show(f1)} | {Show(f2)} | {Show(f2 - f1)} | {Show(d1)} | {Show(d2)} | {Show(d2 - d1)} | {Right(x)} | {Right(y)} | {(y.Exists(r => r.Guard == "EARLY") ? "STARTED EARLY" : y.Count == 0 ? "-" : Median(y.Select(r => r.Early)).ToString())} |");
        }
        s.AppendLine().AppendLine("old: " + string.Join("\n     ", Sums(a))).AppendLine("new: " + string.Join("\n     ", Sums(b)));
        return s.ToString();
    }
}

/// <summary>The parts of the bench that are plain arithmetic.</summary>
internal sealed class FeltChecks : ICheck
{
    public string Name => "felt";

    /// <summary>A voice that is heard 150 ms after it was asked to speak.</summary>
    private sealed class Late : ISpeaker
    {
        private long from;
        public bool Speaks(string language) => true;
        public double Loudness => from != 0 && Stopwatch.GetElapsedTime(from).TotalMilliseconds > 150 ? 0.5 : 0;
        public async Task Say(string words, string language, CancellationToken cut, string? voice = null) { from = Stopwatch.GetTimestamp(); try { await Task.Delay(600, cut); } finally { from = 0; } }
    }

    public async Task Run(Headless on, string folder)
    {
        await on.Story("the row says when the owner spoke, when their words stood on the pill and what each AI round took, and a row of its own when the answer was heard", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(async t => { await Task.Delay(100); return t.N == 1 ? "scroll down 5\nlook" : "say \"It is from Maiz.\"\ndone"; }));
            File.Delete(Path.Combine(AppLog.Folder, "timings.jsonl"));
            Voice voice = null!;
            await rig.Do(e => voice = new Voice(e, new Settings(), new Late(), () => false, _ => { }));
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await rig.Do(e => e.Hearing("find the last"));
            var row = await LogRows.Say(rig, "find the last message", 800, t => new Times(t, t - LogRows.Ticks(1500), null, null, t + LogRows.Ticks(300), true));
            long At(string field) => row.TryGetValue(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : throw new Headless.Unexpected(field + " is missing in " + JsonSerializer.Serialize(row));
            Headless.Expect(Math.Abs(At("last_sound_at") - (now - 800)) < 300 && At("last_sound_at") - At("first_sound_at") is >= 1499 and <= 1501, $"the owner spoke at {At("first_sound_at")} to {At("last_sound_at")}, and it is {now}");
            Headless.Expect(row.Number("shown_ms") is >= 600 and <= 810, "the words stood there at " + row["shown_ms"].GetRawText());
            var rounds = row["rounds_ms"].EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number ? v.GetInt32() : (int?)null).ToList();
            // Left, first byte, first line, end. A scripted AI has no first byte, and a timer may ring a moment early.
            Headless.Expect(rounds is [>= 795, null, var line, var end, var left, null, var second, var last] && line >= rounds[0] + 95 && end >= line && left >= end && second >= left + 95 && last >= second && last <= row.Number("done_ms"),
                $"the rounds: {row["rounds_ms"].GetRawText()}, done {row["done_ms"].GetRawText()}");
            await rig.Until(_ => LogRows.All().Count == 2, "the row of the sound", 3);
            var sound = LogRows.All()[^1];
            Headless.Expect(sound["lane"].GetString() == "sound" && sound.Number("n") == row.Number("n") && sound.Number("sound_ms") - row.Number("done_ms") is >= 140 and < 1000 && sound.Count == 4, $"the sound: {JsonSerializer.Serialize(sound)} after done {row["done_ms"].GetRawText()}");
            await rig.Do(_ => voice.Dispose());
        });
        await on.Story("the bench finds the voice in a sound, shares a reading out, and sums and compares runs", () => Sums(folder));
    }

    private static Task Sums(string folder)
    {
        var sound = new float[Felt.Voiced(new float[16000]) == (0, 16000) ? 16000 : 0];
        for (int i = 4000; i < 9120; i++) sound[i] = i % 2 == 0 ? 0.06f : -0.06f;
        Headless.Expect(Felt.Voiced(sound) == (4000, 9120), "the voice: " + Felt.Voiced(sound));
        Headless.Same(new[] { "واحد", "واحد اثنان", "واحد اثنان ثلاثة", "واحد اثنان ثلاثة اربعة", "" },
            new[] { "Open", "open the big.", "open the big red", "Open the big red door, now and here.", "" }.Select(read => Felt.Part("واحد اثنان ثلاثة اربعة", read, "open the big red door here")), "an Arabic sentence by the share that was read");
        Headless.Expect(Felt.Median(new[] { 5, 1, 9, 3 }) == 4 && Felt.Tenth(Enumerable.Range(1, 10)) == 9 && Felt.Tenth(Enumerable.Range(1, 30)) == 27 && Felt.Tenth(new[] { 7 }) == 7, "median and slowest tenth");
        Felt.Row Of(string id, int? felt, int? done, bool right = true, string? guard = null) => new(id, id, "free", 2000, -500, felt, felt is null ? "nothing" : "act", felt, null, null, done, 1, 0, guard, right, "", id);
        foreach (var (run, rows) in new[] { ("old/run1", new[] { Of("a", 2000, 2400), Of("b", 900, 1000, guard: "ok"), Of("c", null, null) }), ("old/run2", new[] { Of("a", 2200, 2600), Of("b", 1100, 1200, false, "ok") }), ("new/run1", new[] { Of("a", -300, 1500), Of("b", 1000, 1100, guard: "EARLY") }) })
        {
            Directory.CreateDirectory(Path.Combine(folder, run));
            File.WriteAllText(Path.Combine(folder, run, "felt.json"), JsonSerializer.Serialize(rows));
        }
        var lines = Felt.Compare(Path.Combine(folder, "old"), Path.Combine(folder, "new")).Split('\n').Select(l => l.Trim()).ToList();
        Headless.Expect(lines.Contains("| a | 2100 | -300 | -2400 | 2500 | 1500 | -1000 | 2/2 | 1/1 | 0 |") && lines.Contains("| b | 1000 | 1000 | 0 | 1100 | 1100 | 0 | 1/2 | 1/1 | STARTED EARLY |") && lines.Contains("| c | - | - | - | - | - | - | 1/1 | - | - |"), "the requests side by side:\n" + string.Join("\n", lines));
        Headless.Expect(lines.Exists(l => l.Contains("something happened before the last sound: 1 of 2 (50 %)") && l.Contains("0 of 1 held")) && lines.Exists(l => l.StartsWith("old: 5 requests, 4 where something happened", StringComparison.Ordinal))
            && lines.Exists(l => l.Contains("felt from the last sound 1550 / 2200; from the first sound 3550 / 4200")), "the sets:\n" + string.Join("\n", lines));
        return Task.CompletedTask;
    }
}
