using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Spoken replies, saved keys, and an AI other than Claude. No sound is played and no real AI is asked.</summary>
internal sealed partial class VoiceChecks : ICheck
{
    public string Name => "voice";

    /// <summary>Writes down what would be heard, in order: "on", "say ...", "off". It speaks until it is cut while <see cref="Hold"/> is set.</summary>
    internal sealed class Mute(params string[] languages) : ISpeaker
    {
        public double Loudness => 0;
        private readonly List<string> log = new();
        public volatile bool Hold;
        /// <summary>When it is cut it just ends.</summary>
        public bool Meek;
        public bool Broken;
        public IReadOnlyList<string> Log { get { lock (log) return log.ToList(); } }
        public void Add(string what) { lock (log) log.Add(what); }
        public bool Speaks(string language) => languages.Contains(language);
        public Task Say(string words, string language, CancellationToken cut, string? voice = null)
        {
            Add("say " + words);
            return Broken ? throw new InvalidOperationException("no sound card") : Hold ? Speak(cut) : Task.CompletedTask;
        }
        private async Task Speak(CancellationToken cut) { while (Hold && !(Meek && cut.IsCancellationRequested)) await Task.Delay(5, Meek ? default : cut); }
    }

    internal static async Task<Voice> Attach(Rig rig, Mute mute, Settings settings, Func<bool>? talking = null, int mostMs = 3000)
    {
        Voice? voice = null;
        await rig.Do(e => voice = new Voice(e, settings, mute, talking ?? (() => false), now => mute.Add(now.Now ? "on" : "off"), mostMs));
        return voice!;
    }

    /// <summary>The scripted PC, which also says what the owner did and keeps the pass that Onyx typed with.</summary>
    internal class Watched : DispatchProxy
    {
        public FakeDesk Desk = null!;
        public His Did;
        public Pass? Typed;
        public Action<Pass?>? Raised;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IDesk.Since)) return (Did, "");
            var pass = args?.LastOrDefault() as Pass;
            if (method.Name == nameof(IDesk.Type)) Typed = pass;
            var answer = method.Invoke(Desk, BindingFlags.DoNotWrapExceptions, null, args, null);
            if (method.Name == nameof(IDesk.Raise)) Raised?.Invoke(pass);
            return answer;
        }
    }

    /// <summary>The owner dictates into Notepad while a request thinks, and its first step opens Mail once <paramref name="story"/> lets it.</summary>
    private static Task Dictating(Func<Engine, Watched, FakeWindow, FakeWindow, Func<Task>, Task> story) => OnUi(async () =>
    {
        var thought = new TaskCompletionSource<string>();
        FakeWindow notepad = new("Notepad", "notepad.exe", new Target("textarea", "Text editor")), mail = new("Mail", "mail.exe", new Target("textarea", "Reply"));
        notepad.Focus = notepad.Shows[0]; mail.Focus = mail.Shows[0];
        var desk = DispatchProxy.Create<IDesk, Watched>();
        var seen = (Watched)(object)desk;
        seen.Desk = new FakeDesk(notepad, mail);
        var brain = new ScriptedBrain(t => t.N == 1 ? thought.Task : Task.FromResult("done"));
        var engine = new Engine(new Settings(), desk, _ => brain.Brains());
        try
        {
            await engine.StartAsync();
            engine.Heard("reply to Sara", openMic: true);
            await Until(() => engine.Running && brain.Turns.Count == 1, "the request to think");
            engine.BeginDictation();
            Expect(engine is { Running: true, Listening: true, Status: "Dictating" }, $"dictation stopped the request, or the pill is wrong: {engine.Status}");
            await story(engine, seen, notepad, mail, async () =>
            {
                thought.TrySetResult("open \"Mail\"\ndone");
                await Until(() => seen.Desk.Now == mail && !engine.Running, "the request to open Mail");
            });
        }
        finally { engine.Shutdown(); }
    });

    private static FakeDesk Notepad() => new(new FakeWindow("Calculator", "calc.exe"), new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));

    private static async Task Until(Func<bool> happened, string what, double seconds = 20)
    {
        var clock = Stopwatch.StartNew();
        while (!happened())
        {
            if (clock.Elapsed.TotalSeconds > seconds) throw new TimeoutException($"waited {seconds} s for {what}");
            await Task.Delay(10);
        }
    }

    /// <summary>A story on a UI thread of its own, for an engine with its real AI sessions.</summary>
    internal static Task OnUi(Func<Task> story)
    {
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            var ui = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(ui));
            ui.BeginInvoke(async () =>
            {
                try { await story(); done.SetResult(); }
                catch (Exception e) { done.SetException(e); }
                finally { ui.BeginInvokeShutdown(DispatcherPriority.Normal); }
            });
            Dispatcher.Run();
        }) { IsBackground = true, Name = "voice check" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>A server on this PC that speaks as Ollama does. It has one model, "qwen", with one answer.</summary>
    private sealed class LocalAi : IDisposable
    {
        private readonly HttpListener web;
        private readonly List<(string Path, string? Key, string Body)> asked = new();
        public int Port { get; }
        public string Address => $"http://localhost:{Port}/v1";
        public string Name => $"The AI server 127.0.0.1:{Port}";
        public IReadOnlyList<(string Path, string? Key, string Body)> Asked { get { lock (asked) return asked.ToList(); } }

        public LocalAi(string answer)
        {
            int? port = null;
            web = FakePainter.Listen(ref port);
            Port = port!.Value;
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    HttpListenerContext c;
                    try { c = await web.GetContextAsync(); } catch (Exception) { return; }
                    using var reader = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                    lock (asked) asked.Add((c.Request.Url!.AbsolutePath, c.Request.Headers["Authorization"], reader.ReadToEnd()));
                    var body = c.Request.HttpMethod == "GET" ? """{"data":[{"id":"qwen"}]}"""
                        : "data: " + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = answer }, finish_reason = "stop" } } }) + "\n\ndata: [DONE]\n\n";
                    c.Response.OutputStream.Write(Encoding.UTF8.GetBytes(body));
                    c.Response.Close();
                }
            });
        }

        public void Dispose() => web.Close();
    }

    /// <summary>A session that is always at work.</summary>
    private sealed class Busy(IBrain inner) : IBrain
    {
        /// <summary>A job takes the strong one only when it is free, and keeps it.</summary>
        public bool Idle { get; private set; } = true;
        public IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, CancellationToken cancellationToken = default) { Idle = false; return inner.Lines(turn, picture, cancellationToken); }
        public void Warm() { }
        public void Stop() { }
    }

    public async Task Run(Headless on, string folder)
    {
        await Speaks(on);
        await Human(on, folder);
        await Keys(on);
        await Brains(on);
    }

    private static async Task Speaks(Headless on)
    {
        static string Plan(Turn t) => t.Request == "tell Maiz I am late" ? "say \"Sent to Maiz.\"\ndone" : t.Has("You asked the owner") ? "say \"It is 5550.\"\ndone" : t.Request switch
        {
            "how many chairs are there" => "say \"It is three.\"\ndone",
            "close it" => "say \"Done.\"\ndone",
            "what does the doctor say" => "say \"الساعة ثلاثة\"\ndone",
            "what is his number" or "write to him" => "ask \"Maiz or Khaled?\"",
            "why is it broken" => "hard",
            _ => "open Notepad\nsay \"Notepad is there.\"\ndone",
        };

        // A job that began before the last request ends now.
        static Task OtherJob(Rig rig) => rig.Do(e => ((Action<Tell, string>)typeof(Engine).GetField(nameof(Engine.Told), BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(e)!)(Tell.Answer, "The sheet is ready."));
        static string Heard(Mute mute) => string.Join(" | ", mute.Log.Where(l => l.StartsWith("say ", StringComparison.Ordinal)).Select(l => l[4..]));

        await on.Story("all that the owner is told is spoken: a result, an answer, a failure and a question; only a bare “Done” is not", async () =>
        {
            var (settings, mute) = (new Settings(), new Mute("en"));
            using var rig = await Rig.Start(Notepad(), new ScriptedBrain(Plan), settings);
            using var voice = await Attach(rig, mute, settings);
            foreach (var words in new[] { "bring up the notes", "how many chairs are there", "why is it broken", "close it", "write to him" }) await rig.Say(words);
            var told = new[] { (Tell.Answer, "Notepad is there."), (Tell.Answer, "It is three."), (Tell.Failure, "That one is too hard for now."), (Tell.Answer, "Done."), (Tell.Question, "Maiz or Khaled?") };
            Same(told, rig.Told, "told");
            Same(told.Where(t => t.Item2 != "Done.").SelectMany(t => new[] { "on", "say " + t.Item2, "off" }), mute.Log, "heard");
            Expect(await rig.Get(_ => voice.Texts.Count) == 0, "a text is still to be spoken");
        });

        await on.Story("what comes of a command is spoken as well as what comes of a question, also after Onyx had to ask", async () =>
        {
            var (settings, mute) = (new Settings(), new Mute("en"));
            using var rig = await Rig.Start(Notepad(), new ScriptedBrain(Plan), settings);
            using var voice = await Attach(rig, mute, settings);
            foreach (var words in new[] { "what is his number", "the second one", "bring up the notes", "write to him", "the second one", "what is his number", "tell Maiz I am late" }) await rig.Say(words);
            Same("Maiz or Khaled? | It is 5550. | Notepad is there. | Maiz or Khaled? | It is 5550. | Maiz or Khaled? | Sent to Maiz.", Heard(mute), "heard");
        });

        await on.Story("what comes while the owner talks waits for a gap, and is spoken in it", async () =>
        {
            var (settings, mute, talking, go) = (new Settings(), new Mute("en"), false, new SemaphoreSlim(0));
            using var rig = await Rig.Start(Notepad(), new ScriptedBrain(async t => { await go.WaitAsync(); return Plan(t); }), settings);
            using var voice = await Attach(rig, mute, settings, () => talking);
            var ways = new (string What, Action<Engine> Begin, Action<Engine> End)[]
            {
                ("the talk key", e => e.BeginListening(), e => e.EndListening(null)),
                ("hands-free", _ => talking = true, _ => talking = false),
            };
            foreach (var (what, begin, end) in ways)
                foreach (var (words, text) in new[] { ("how many chairs are there", "It is three."), ("write to him", "Maiz or Khaled?") })
                {
                    var (turns, before) = (rig.Brain.Turns.Count, mute.Log.Count);
                    await rig.Do(e => e.Heard(words));
                    await rig.Until(_ => rig.Brain.Turns.Count > turns, "the turn");
                    await rig.Do(begin);
                    go.Release();
                    await rig.Idle();
                    Expect(await rig.Get(e => e.Visible && e.Status == text && voice.Texts.Contains(text)), $"{what}: “{text}” is not shown, or does not wait");
                    await Task.Delay(200);
                    Expect(mute.Log.Count == before, $"heard over the owner's words, {what}: {Heard(mute)}");
                    await rig.Do(end);
                    await Until(() => mute.Log.Count == before + 3, $"{what}: “{text}” in the gap");
                    Expect(mute.Log[^2] == "say " + text, $"{what}: {mute.Log[^2]}");
                    await rig.Do(e => e.Stop());
                }
        });

        await on.Story("no old result is spoken after something new: not after a newer text, a newer request, a stop or a long talk", async () =>
        {
            var ways = new (string What, int Most, Func<Rig, Task> Meanwhile, string Want)[]
            {
                ("a newer text", 20_000, rig => rig.Say("bring up the notes"), "Notepad is there."),
                ("a newer text of another job", 20_000, OtherJob, "The sheet is ready."),
                ("a newer request", 20_000, rig => rig.Do(e => e.Heard("think for ever")), ""),
                ("a stop", 20_000, rig => rig.Do(e => e.Halt()), ""),
                ("a talk that does not end", 300, _ => Task.Delay(700), ""),
                ("nothing", 20_000, _ => Task.CompletedTask, "It is three."),
            };
            foreach (var (what, most, meanwhile, want) in ways)
            {
                var (settings, mute, talking) = (new Settings(), new Mute("en"), true);
                using var rig = await Rig.Start(Notepad(), new ScriptedBrain(async t => { if (t.Request == "think for ever") await Task.Delay(-1); return Plan(t); }), settings);
                using var voice = await Attach(rig, mute, settings, () => talking, most);
                await rig.Say("how many chairs are there");
                Expect(await rig.Get(_ => voice.Texts.SequenceEqual(new[] { "It is three." })), what + ": it does not wait");
                await meanwhile(rig);
                await rig.Do(_ => talking = false);
                if (want.Length > 0) await Until(() => mute.Log.Count == 3, what + ": the voice");
                await Task.Delay(150);
                Same(want, Heard(mute), what + ": heard");
                Expect(await rig.Get(_ => voice.Texts.Count) == 0, what + ": a text still waits");
            }
        });

        await on.Story("a stop, the talk key and a sound cut it at once; after a stop nothing that waits is spoken either", async () =>
        {
            var cuts = new (string What, bool Goes, Action<Engine, Voice> Do)[] { ("a stop", false, (e, _) => e.Halt()), ("the talk key", true, (e, _) => e.BeginListening()), ("a sound", true, (_, v) => v.Cut()) };
            foreach (var (what, goes, cut) in cuts)
            {
                var (settings, mute) = (new Settings(), new Mute("en") { Hold = true });
                using var rig = await Rig.Start(Notepad(), new ScriptedBrain(Plan), settings);
                using var voice = await Attach(rig, mute, settings);
                await rig.Say("how many chairs are there");
                await rig.Say("bring up the notes");
                Same(new[] { "on", "say It is three." }, mute.Log, "before " + what);
                mute.Hold = false;
                await rig.Do(e => { mute.Hold = true; cut(e, voice); });
                await Until(() => mute.Log.Count >= 3 && mute.Log[2] == "off", what + " to cut the voice");
                await rig.Do(e => { mute.Hold = false; e.EndListening(null); });
                if (goes) await Until(() => mute.Log.Count == 6, what + ": the next text");
                await Task.Delay(150);
                Same(goes ? "It is three. | Notepad is there." : "It is three.", Heard(mute), what + ": heard");
            }
        });

        await on.Story("a line of the talk of the two that is called off while it waits lets nothing speak over the answer before it", async () =>
        {
            var (settings, mute) = (new Settings(), new Mute("en") { Hold = true });
            using var rig = await Rig.Start(Notepad(), new ScriptedBrain(Plan), settings);
            using var voice = await Attach(rig, mute, settings);
            await rig.Say("how many chairs are there");
            using var off = new CancellationTokenSource();
            var line = await rig.Get(e => e.Aloud!("Then rent one.", true, off.Token));
            await Task.Delay(100);
            off.Cancel();
            try { await line; } catch (OperationCanceledException) { }
            await rig.Say("bring up the notes");
            await Task.Delay(150);
            Same(new[] { "on", "say It is three." }, mute.Log, "while the answer still sounds");
            mute.Hold = false;
            await Until(() => mute.Log.Count == 6, "the next text");
            Same("It is three. | Notepad is there.", Heard(mute), "heard");
        });

        await on.Story("answers of several jobs wait for each other, a question that is still open is never left out, and what is on screen is spoken last", async () =>
        {
            var (settings, mute) = (new Settings(), new Mute("en") { Hold = true });
            using var rig = await Rig.Start(Notepad(), new ScriptedBrain(Plan), settings);
            using var voice = await Attach(rig, mute, settings);
            await rig.Say("how many chairs are there");
            await rig.Say("write to him");
            await Task.Delay(100);
            Same(new[] { "on", "say It is three." }, mute.Log, "while the first one speaks");
            // Another job ends while the question waits for its turn.
            await OtherJob(rig);
            mute.Hold = false;
            await Until(() => mute.Log.Count == 9, "the others");
            Same("It is three. | Maiz or Khaled? | The sheet is ready.", Heard(mute), "one after the other");
        });

        await on.Story("no voice for the language, the switch off or a broken sound card: no harm", async () =>
        {
            await Task.WhenAll(new[]
            {
                (new Settings { Speak = false }, new Mute("en", "ar"), Array.Empty<string>()),
                (new Settings(), new Mute("en"), new[] { "on", "say It is three.", "off" }),
                (new Settings(), new Mute("ar"), new[] { "on", "say الساعة ثلاثة", "off" }),
                (new Settings(), new Mute("en") { Broken = true }, new[] { "on", "say It is three.", "off" }),
            }.Select(async way =>
            {
                var (settings, mute, want) = way;
                using var rig = await Rig.Start(Notepad(), new ScriptedBrain(Plan), settings);
                using var voice = await Attach(rig, mute, settings);
                foreach (var words in new[] { "how many chairs are there", "what does the doctor say" }) await rig.Say(words);
                Same(want, mute.Log, "heard");
            }));
        });

        await on.Story("a Windows voice makes the words in memory, with no silence after them", async () =>
        {
            if (!new WindowsSpeaker().Speaks("en")) return;
            var wav = await WindowsSpeaker.Make("Maiz or Khaled?", "en", default);
            var (seconds, rate) = (WindowsSpeaker.Seconds(wav), BitConverter.ToInt32(wav, 28));
            Expect(Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" && seconds is > 0.4 and < 3, $"{seconds:0.00} s");
            var last = wav.Length - 2;
            while (last > 46 && Math.Abs((int)BitConverter.ToInt16(wav, last)) < 200) last -= 2;
            Expect((double)(wav.Length - last) / rate < 0.4, $"{(double)(wav.Length - last) / rate:0.00} s of silence at the end");
            var waves = WindowsSpeaker.Waves(wav);
            Expect(waves.Length * WindowsSpeaker.StepSeconds > seconds - 0.1 && waves.Max() == 1 && waves.Count(v => v < 0.3) > 3 && waves.Count(v => v > 0.6) > 3, "the voice has no loud and soft moments: " + string.Join(" ", waves.Select(v => v.ToString("0.0"))));
        });

        await on.Story("without its files the natural voice is not ready, and Windows speaks as before", async () =>
        {
            using var none = new NaturalVoice(Path.Combine(Path.GetTempPath(), "no-voice-" + Guid.NewGuid()));
            await none.Loaded;
            Expect(!none.Ready && none.Sentences("It is three.").Count == 0, "it says that it can speak");
            Expect(new WindowsSpeaker { Natural = none }.Speaks("en") == new WindowsSpeaker().Speaks("en"), "it changed which languages can be spoken");
        });

        // The files are too large for the tests to bring along: the variable names the folder.
        if (Environment.GetEnvironmentVariable("ONYX_VOICE") is { Length: > 0 } files)
            await on.Story("the natural voice makes each sentence in less time than it takes to say it, with no silence around it", async () =>
            {
                using var natural = new NaturalVoice(files);
                await natural.Loaded;
                Expect(natural.Ready, "it is not ready");
                var sentences = natural.Sentences("Prepared one. 2 need you: Omar (price of whitening), Khalid (a new time).");
                Expect(sentences.Count == 2, $"{sentences.Count} sentences");
                foreach (var sentence in sentences)
                {
                    var clock = Stopwatch.StartNew();
                    var wav = natural.Make(sentence);
                    var (took, seconds, rate) = (clock.Elapsed.TotalSeconds, WindowsSpeaker.Seconds(wav), BitConverter.ToInt32(wav, 24));
                    Expect(took < seconds, $"{took:0.00} s for {seconds:0.00} s of speech");
                    double Loud(int from) => Enumerable.Range(0, rate / 10).Max(i => Math.Abs(BitConverter.ToInt16(wav, from + 2 * i) / 32768.0));
                    Expect(Loud(44) > 0.01 && Loud(wav.Length - rate / 5) > 0.01, "silence before or after the words");
                    Expect(WindowsSpeaker.Waves(wav).Count(v => v > 0.6) > 3, "no loud moments");
                }
                natural.Dispose();
                try { natural.Make(sentences[0]); throw new Unexpected("it speaks after its end"); } catch (ObjectDisposedException) { }
            });

        await on.Story("how loud the voice is comes from its own sound, step by step", () =>
        {
            var waves = WindowsSpeaker.Waves(Tone());
            Expect(waves.Length == 33 && waves.Take(8).Concat(waves.TakeLast(8)).All(v => v < 0.02), "silence is loud: " + string.Join(" ", waves));
            var tone = waves.Skip(9).Take(15).ToArray();
            Expect(tone.Zip(tone.Skip(1)).All(p => p.Second > p.First) && tone[^1] > 0.9, "it does not grow with the tone: " + string.Join(" ", tone));
            return Task.CompletedTask;
        });

        await on.Story("a sound that Windows does not play is written in the log, with the device, and the next one is not kept waiting", async () =>
        {
            var before = File.Exists(AppLog.FilePath) ? File.ReadAllText(AppLog.FilePath).Length : 0;
            var speaker = new WindowsSpeaker();
            var clock = Stopwatch.StartNew();
            // Without its first letter it is no sound to Windows, so nothing can be heard.
            var broken = Tone();
            broken[0] = 0;
            await speaker.Play(broken, default);
            Expect(clock.ElapsedMilliseconds < 900 && speaker.Loudness == 0, $"it waited {clock.ElapsedMilliseconds} ms for a sound that did not play");
            var log = File.ReadAllText(AppLog.FilePath)[before..];
            Expect(log.Contains("Windows did not play 1.0 s of speech on "), "the log says: " + log);
            Expect(WindowsSpeaker.Status().Contains(", on "), WindowsSpeaker.Status());
        });
    }

    /// <summary>A second of 16 bits, one channel: silence, then a tone that grows, then silence.</summary>
    private static byte[] Tone()
    {
        const int rate = 16000;
        var wav = GC.AllocateArray<byte>(44 + rate * 2, pinned: true);
        using var w = new BinaryWriter(new MemoryStream(wav));
        w.Write("RIFF"u8); w.Write(wav.Length - 8); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(rate * 2);
        for (int i = 0; i < rate; i++) w.Write((short)(i is > rate / 4 and < rate * 3 / 4 ? (i - rate / 4) * 2.0 / rate * 20000 * Math.Sin(i * 0.3) : 0));
        return wav;
    }

    private static async Task Keys(Headless on)
    {
        var file = Path.Combine(Settings.Folder, "keys.bin");

        await on.Story("keys are kept for their server, and no file holds them as text", () =>
        {
            const string A = "sk-first-0123456789", B = "sk-second-0123456789";
            Expect(Secrets.Store.Get("api.a.com") is null, "a key before one was saved");
            Secrets.Store.Set("api.a.com", $" {A}\n"); Secrets.Store.Set("api.b.com", B);
            var again = new Secrets();
            Expect(again.Get("api.a.com") == A && again.Get("api.b.com") == B && again.Get("a.com") is null, "the wrong key came back");
            new Settings { Model = new ModelChoice(ModelKind.Api, "https://api.a.com/v1", "m") }.Save();
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Settings.Folder)!, "*", SearchOption.AllDirectories))
            {
                var bytes = File.ReadAllBytes(f);
                Expect(!new[] { Encoding.UTF8, Encoding.Unicode }.Any(e => bytes.AsSpan().IndexOf(e.GetBytes(A)) >= 0), "a key is readable in " + Path.GetFileName(f));
                Expect(!f.EndsWith(".tmp", StringComparison.Ordinal), "left behind: " + Path.GetFileName(f));
            }
            Secrets.Store.Delete("api.a.com");
            Expect(again.Get("api.a.com") is null && again.Get("api.b.com") == B, "after deleting one");
            return Task.CompletedTask;
        });

        await on.Story("a damaged key file is no key, and one that cannot be written says so without the key", () =>
        {
            File.WriteAllText(file, "not a key file");
            Expect(Secrets.Store.Get("api.b.com") is null, "a key from a damaged file");
            Secrets.Store.Set("api.b.com", "sk-new");
            Expect(Secrets.Store.Get("api.b.com") == "sk-new", "the file could not be used again");
            File.Delete(file); Directory.CreateDirectory(file);
            try { Secrets.Store.Set("api.b.com", "sk-other"); throw new Unexpected("a key that was not saved went by in silence"); }
            catch (OnyxError e) { Expect(e.Message == "The key could not be saved.", e.Message); }
            finally { Directory.Delete(file); }
            return Task.CompletedTask;
        });
    }

    private static async Task Brains(Headless on)
    {
        await on.Story("after a stop the next request goes to the free session, not to the one that starts again", async () =>
        {
            var held = new TaskCompletionSource<string>();
            var brain = new ScriptedBrain(t => t.Request == "read all of it" ? held.Task : Task.FromResult("open Notepad\ndone"));
            using var rig = await Rig.Start(Notepad(), brain);
            await rig.Do(e => e.Heard("read all of it"));
            await rig.Until(_ => brain.Sessions.Count == 1, "the first turn");
            await rig.Do(e => { e.Halt(); brain.Idle = false; e.Heard("bring up the notes"); });
            await rig.Idle();
            brain.Idle = true; await rig.Say("bring up the notes again");
            for (var n = 0; n < Pool.Quick; n++) brain.Quick(n).Idle = false;
            await rig.Say("bring up the notes once more");
            Same(new[] { "fast", "spare", "fast", "fast" }, brain.Sessions, "sessions");
        });

        await on.Story("a session that starts again in the middle of a request hands over, but the strong one keeps its request", () => OnUi(async () =>
        {
            ScriptedBrain brain = null!;
            var turns = 0;
            // The first session starts again after its first turn, and is back for the second request.
            brain = new ScriptedBrain(_ => { brain.Idle = ++turns != 1; return turns switch { 1 or 4 or 5 => "look", 3 => "hard", _ => "done" }; });
            var engine = new Engine(new Settings(), Notepad(), _ => brain.Brains() with { Strong = () => new Busy(brain.Strong) });
            await engine.StartAsync();
            engine.Handle("bring up the notes");
            await Until(() => !engine.Running, "the first request");
            engine.Handle("bring up what is hard to find");
            await Until(() => !engine.Running, "the hard request");
            Same(new[] { "fast", "spare", "fast", "strong", "strong", "strong" }, brain.Sessions, "sessions");
            engine.Shutdown();
        }));

        await on.Story("another AI in the middle of a request stops it, and the next one works", async () =>
        {
            var held = new TaskCompletionSource<string>();
            var brain = new ScriptedBrain(t => t.Request == "read all of it" ? held.Task : Task.FromResult("open Notepad\ndone"));
            using var rig = await Rig.Start(Notepad(), brain);
            await rig.Do(e => e.Heard("read all of it"));
            await rig.Until(_ => brain.Turns.Count == 1, "the first turn");
            await rig.Do(e => e.ChangeBrains());
            Expect(await rig.Get(e => !e.Running && e.Status == "Stopped"), "the old request still runs");
            held.SetResult("open Notepad\ndone");
            await Task.Delay(200);
            Same(Array.Empty<string>(), rig.Desk.Did, "steps of the old AI");
            await rig.Say("bring up the notes");
            Same(new[] { "open Notepad" }, rig.Desk.Did, "steps");
        });

        await on.Story("dictation stops no request, and the words go where the owner began to dictate, not into a window that a request opened", () => Dictating(async (engine, seen, notepad, mail, opened) =>
        {
            await opened();
            await engine.Dictate("my private note");
            Expect(notepad.Typed == "my private note" && mail.Typed == "", $"notepad “{notepad.Typed}”, mail “{mail.Typed}”");
            Expect(seen.Typed is { } pass && pass.Window == notepad.Id, "typed without a pass for that window");
            Expect(!engine.Listening, "the pill still listens");
        }));

        await on.Story("dictation follows the owner to another window, and brings none back", () => Dictating(async (engine, seen, notepad, mail, _) =>
        {
            seen.Desk.Now = mail; seen.Did = His.Click;
            await engine.Dictate("my reply");
            Expect(mail.Typed == "my reply" && notepad.Typed == "" && !seen.Desk.Did.Any(d => d.StartsWith("raise", StringComparison.Ordinal)), $"notepad “{notepad.Typed}”, mail “{mail.Typed}”");
        }));

        await on.Story("dictation has the floor while it types: two texts do not mix, and one whose turn was taken away types nothing", () => Dictating(async (engine, seen, notepad, _, opened) =>
        {
            string a = new('a', 200), b = new('b', 200);
            await Task.WhenAll(engine.Dictate(a), engine.Dictate(b)).WaitAsync(TimeSpan.FromSeconds(20));
            Expect(notepad.Typed == a + b, "typed: " + notepad.Typed);
            notepad.Typed = "";
            seen.Raised = pass => pass!.Live = false;
            await opened();
            await engine.Dictate(a);
            Expect(notepad.Typed == "", "it typed without the floor: " + notepad.Typed);
            // The floor is free again.
            seen.Raised = null;
            await engine.Dictate("c").WaitAsync(TimeSpan.FromSeconds(5));
            Expect(notepad.Typed == "c", "typed after that: " + notepad.Typed);
        }));

        await on.Story("dictation that could not type says so, also while a request has the pill", () => Dictating(async (engine, _, notepad, _, _) =>
        {
            foreach (var (focus, words, says) in new[] { ((Target?)null, "hello", "Click into a text field first."), (notepad.Shows[0], " ", "I did not catch that. Try again.") })
            {
                notepad.Focus = focus;
                engine.BeginDictation();
                await engine.Dictate(words);
                Expect(engine.Running && engine.Visible && engine.Status == says, $"“{words}”: {engine.Status}");
            }
        }));

        await on.Story("a local model works, and each thing that is wrong has its own words", () => OnUi(async () =>
        {
            // The line of the turn itself: the rules before it name both.
            const string On = "\\nPictures: on", Off = "\\nPictures: off";
            using var ai = new LocalAi("open Notepad\ndone");
            var good = new ModelChoice(ModelKind.Local, ai.Address, "qwen");
            var settings = new Settings { Model = good with { Model = "" } };
            var desk = Notepad();
            var engine = new Engine(settings, desk);
            async Task Choose(ModelChoice choice, string status, bool ready = false)
            {
                settings.Model = choice;
                engine.ChangeBrains();
                await Until(() => !engine.Claude.StartsWith("Checking", StringComparison.Ordinal), "the check");
                await Task.Delay(50);
                Expect(engine.Claude == status && engine.ClaudeReady == ready, $"wanted “{status}”, got “{engine.Claude}”");
            }
            try
            {
                Secrets.Store.Set($"127.0.0.1:{ai.Port}", "sk-local");
                await engine.StartAsync();
                Expect(engine.Claude == "Choose an AI model first.", engine.Claude);

                await Choose(good, $"{ai.Name} is ready with qwen", true);
                await Until(() => ai.Asked.Any(t => t.Body.Contains("only a warm-up")), "the model to be loaded before it is needed");
                engine.Handle("bring up the notes");
                await Until(() => !engine.Running, "the request");
                Same(new[] { "open Notepad" }, desk.Did, "steps");
                var turn = ai.Asked.Last(a => a.Body.Contains("bring up the notes"));
                Expect(turn.Path == "/v1/chat/completions" && turn.Body.Contains("\"model\":\"qwen\"") && turn.Body.Contains(Off), "the turn: " + turn.Body[^300..]);
                Expect(ai.Asked.All(a => a.Key == "Bearer sk-local"), "the key saved for this server was not used");

                await Choose(good with { Sees = true }, $"{ai.Name} is ready with qwen", true);
                engine.Handle("bring up the notes again");
                await Until(() => !engine.Running, "the second request");
                Expect(ai.Asked.Last(a => a.Body.Contains("notes again")).Body.Contains(On), "a model that sees was not offered pictures");

                await Choose(good with { Model = "llama" }, $"{ai.Name} does not have the model llama.");
                // The check of the choice before must not report on this one.
                settings.Model = good with { Model = "llama" }; engine.ChangeBrains();
                await Choose(good with { Model = "" }, "Choose an AI model first.");
                await Task.Delay(300);
                Expect(engine.Claude == "Choose an AI model first.", "an older check wrote over it: " + engine.Claude);

                ai.Dispose();
                await Choose(good, $"{ai.Name} is not running on this PC. Start it and try again.");
                var steps = desk.Did.Count;
                string? told = null;
                engine.Told += (kind, text) => told = kind + ": " + text;
                engine.Handle("bring up the notes");
                await Until(() => !engine.Running, "the request to a server that is gone");
                Expect(told == $"Failure: {ai.Name} is not running on this PC. Start it and try again." && desk.Did.Count == steps, "told: " + told);
            }
            finally { engine.Shutdown(); }
        }));
    }
}
