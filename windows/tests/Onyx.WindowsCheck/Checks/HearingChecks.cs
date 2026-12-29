using System.Diagnostics;
using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>From sound to words to the right app, with scripted speech engines and no microphone.</summary>
internal sealed class HearingChecks : ICheck
{
    public string Name => "hearing";

    /// <summary>An engine that answers from a function. The warm-up's second of silence is not a request.</summary>
    private sealed class FakeEngine(Func<int, Task<string>> says) : IRecognizer
    {
        private int asked;
        public List<string> Prompts { get; } = new();
        public int Loads { get; private set; }
        public int Gone { get; private set; }
        public FakeEngine(string text) : this(_ => Task.FromResult(text)) { }
        public SpeechEngine Engine => SpeechEngine.Parakeet;
        public IRecognizer Load(SpeechEngine engine, string whisper) { Loads++; return this; }
        public Task<string?> Transcribe(float[] audio, string prompt, CancellationToken token)
        {
            if (audio.All(x => x == 0)) return Task.FromResult("");
            Prompts.Add(prompt);
            return says(++asked);
        }
        public void Dispose() => Gone++;
    }

    private static readonly float[] Talk = Enumerable.Range(0, 2 * AudioMath.SpeechRate).Select(i => 0.2f * MathF.Sin(i * 0.1f)).ToArray();

    /// <summary>Files that count as an installed engine. Nothing loads them: the engines here are scripted.</summary>
    internal static void PretendInstalled()
    {
        var m = SpeechModels.Parakeet;
        Directory.CreateDirectory(Path.GetDirectoryName(SpeechSetup.PathOf(m, SpeechModels.Marker))!);
        foreach (var f in m.Files) File.WriteAllText(SpeechSetup.PathOf(m, f), "x");
        File.WriteAllText(SpeechSetup.PathOf(m, SpeechModels.Marker), m.Sha256);
    }

    private static Apps Installed()
    {
        var apps = new Apps();
        foreach (var (name, exe) in new[]
        {
            ("Discord", "Update.exe"), ("Google Chrome", "chrome.exe"), ("Chrome Remote Desktop", "chrome_proxy.exe"), ("File Explorer", "explorer.exe"), ("Zoom Workplace", "Zoom.exe"),
            ("Visual Studio Code", "Code.exe"), ("Visual Studio 2022", "devenv.exe"), ("Command Prompt", "cmd.exe"), ("Notepad", "notepad.exe"), ("Telegram Desktop", "Telegram.exe"),
            // What installers and Windows add next to the programs, and names that ordinary Arabic words once opened.
            ("Run", "Run.lnk"), ("Services", "services.msc"), ("Documentation", "Documentation.url"), ("Release Notes", "NEWS.txt"), ("IDM Help", "idman.chm"), ("Visual Studio Installer", "setup.exe"),
        }) apps.Add(new AppEntry(name, "lnk", name + ".lnk", exe));
        apps.Add(new AppEntry("Settings", "store", "settings!App", "settings!App"));
        apps.Add(new AppEntry("Downloads", "folder", @"C:\Downloads", null));
        apps.Add(new AppEntry("Bongo Cat", "url", "Bongo Cat.url", null));
        apps.Add(new AppEntry("Learn More", "url", "Learn More.url", null), shown: false);
        apps.Add(new AppEntry("Computer Management", "apps", @"C:\Windows\system32\compmgmt.msc", null));
        apps.Add(new AppEntry("YouTube Music", "apps", "Chrome._crx_x", null));
        return apps;
    }

    public async Task Run(Headless on, string folder)
    {
        PretendInstalled();
        Expect(SpeechSetup.Status.Active == SpeechEngine.Parakeet, "the pretended engine must count as installed");

        await on.Story("speech without words is lost, an answer is not, and there is one reading", async () =>
        {
            foreach (var (text, lost) in new[] { ("", true), ("Um.", true), ("[BLANK_AUDIO]", true), ("the", true), ("yes", false), ("open Discord", false), ("افتح ديسكورد", false) })
            {
                using var speech = new Speech(new FakeEngine(text).Load);
                var read = await speech.Read(Talk, "base.en", default);
                Expect(read.Lost == lost && read.Other is null && read.Text == Speech.Clean(text), $"“{text}” gave {read}");
            }
            using var quiet = new Speech(new FakeEngine("").Load);
            Expect(!(await quiet.Read(new float[AudioMath.SpeechRate], "base.en", default)).Lost, "a quiet room is not lost speech");
        });

        await on.Story("the owner's words reach the engine before the app names", async () =>
        {
            var engine = new FakeEngine("hi");
            using var speech = new Speech(engine.Load);
            speech.Vocabulary = Hints.List(new[] { "Maiz", "Noura" }, new[] { "Discord", "maiz", "Notepad" });
            await speech.Read(Talk, "base.en", default);
            Same(new[] { "Maiz, Noura, Discord, Notepad" }, engine.Prompts, "what the engine was told");
        });

        await on.Story("a cancelled reading ends at once, and the next one is heard", async () =>
        {
            var slow = new TaskCompletionSource<string>();
            var began = new TaskCompletionSource();
            using var speech = new Speech(new FakeEngine(n => { began.TrySetResult(); return n == 1 ? slow.Task : Task.FromResult("second"); }).Load);
            using var stop = new CancellationTokenSource();
            var first = speech.Read(Talk, "base.en", stop.Token);
            await began.Task.WaitAsync(TimeSpan.FromSeconds(10));
            stop.Cancel();
            var clock = Stopwatch.StartNew();
            var gone = false;
            try { await first.WaitAsync(TimeSpan.FromSeconds(5)); } catch (OperationCanceledException) { gone = true; }
            Expect(gone && clock.ElapsedMilliseconds < 2000, $"cancelled: {gone}, after {clock.ElapsedMilliseconds} ms");
            slow.SetResult("first");
            Expect((await speech.Read(Talk, "base.en", default)).Text == "second", "the words of the cancelled reading came back");
        });

        // It said "for the next request" and wanted the first one to fail. The owner had to say it again then, so now the same sound is read again.
        await on.Story("an engine that fails is loaded again at once and reads the same sound", async () =>
        {
            var engine = new FakeEngine(n => n == 1 ? throw new InvalidOperationException("the graphics card was reset") : Task.FromResult("open Discord"));
            using var speech = new Speech(engine.Load);
            var read = await speech.Read(Talk, "base.en", default);
            Expect(read == new Reading("open Discord") && engine.Loads == 2, $"{read}, loaded {engine.Loads} times");
        });

        await on.Story("a sound that the best engine gives up on is read by the next one after the talk key, and only that sound", async () =>
        {
            static string Again(string word, int times) => string.Join(", ", Enumerable.Repeat(word, times));
            // Whisper stands for Cohere, whose pretended file would fill the disk.
            using (var file = File.Create(SpeechSetup.PathOf(SpeechModels.WhisperBase, SpeechModels.WhisperBase.Files[0]))) file.SetLength(SpeechModels.WhisperBase.Size);
            SpeechSetup.Preferred = SpeechEngine.Whisper;
            try
            {
                Expect(SpeechSetup.Status.Active == SpeechEngine.Whisper, "the pretended engine must count as installed");
                foreach (var (second, text, lost) in new[]
                {
                    ("Open Discord. " + Again("Ha", 20) + ".", "Open Discord.", false), (Again("ha", 20) + ". Open Discord.", "Open Discord.", false), (Again("Sent", 24), "", true), (Again("oh yeah", 12), "", true),
                    ("call 5 5 5 5 5 5 5 5", "call 5 5 5 5 5 5 5 5", false), ("no no no open Discord", "no no no open Discord", false),
                })
                {
                    var (best, next) = (new FakeEngine(n => Task.FromResult(n == 2 ? "open Notepad" : null!)), new FakeEngine(second));
                    using var speech = new Speech((engine, whisper) => (engine == SpeechEngine.Whisper ? best : next).Load(engine, whisper));
                    var read = await speech.Read(Talk, "base.en", default, key: true);
                    Expect(read == new Reading(text, null, lost), $"“{second}” gave {read}");
                    Expect((await speech.Read(Talk, "base.en", default, key: true)).Text == "open Notepad" && next.Prompts.Count == 1, "the best engine did not read the next sound alone");
                    await speech.Read(Talk, "base.en", default, key: true);
                    Expect(next is { Loads: 1, Prompts.Count: 2 } && best.Loads == 1 && SpeechSetup.Status is { Active: SpeechEngine.Whisper, Error: null }, $"loaded {best.Loads} and {next.Loads} times, {SpeechSetup.Status}");
                }

                // It is large and rarely needed, so it does not stay in memory.
                var (keep, rare) = (Speech.NextKeep, new FakeEngine("open Discord"));
                Speech.NextKeep = TimeSpan.FromMilliseconds(400);
                try
                {
                    using var speech = new Speech((engine, whisper) => (engine == SpeechEngine.Whisper ? new FakeEngine(_ => Task.FromResult<string>(null!)) : rare).Load(engine, whisper));
                    for (int i = 0; i < 3; i++) { await speech.Read(Talk, "base.en", default, key: true); await Task.Delay(200); }
                    Expect(rare is { Loads: 1, Gone: 0 }, $"in use it was loaded {rare.Loads} times and freed {rare.Gone} times");
                    await Task.Delay(600);
                    Expect(rare.Gone == 1, $"without use it was freed {rare.Gone} times");
                    Expect((await speech.Read(Talk, "base.en", default, key: true)).Text == "open Discord" && rare.Loads == 2, "it did not come back");
                }
                finally { Speech.NextKeep = keep; }

                // It reads beside the best engine, which goes on with the next sound.
                var (began, slow) = (new TaskCompletionSource(), new TaskCompletionSource<string>());
                var (one, two) = (new FakeEngine(n => Task.FromResult(n == 1 ? null! : "open Notepad")), new FakeEngine(_ => { began.TrySetResult(); return slow.Task; }));
                using (var speech = new Speech((engine, whisper) => (engine == SpeechEngine.Whisper ? one : two).Load(engine, whisper)))
                {
                    var first = speech.Read(Talk, "base.en", default, key: true);
                    await began.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    Expect((await speech.Read(Talk, "base.en", default, key: true).WaitAsync(TimeSpan.FromSeconds(5))).Text == "open Notepad", "the next sound");
                    slow.SetResult("open Discord");
                    Expect((await first).Text == "open Discord", "the first sound");
                }

                // Hands-free hears laughs too, and the next engine would make words of them.
                var never = new FakeEngine("Five hours I tried.");
                using (var speech = new Speech((engine, whisper) => (engine == SpeechEngine.Whisper ? new FakeEngine(_ => Task.FromResult<string>(null!)) : never).Load(engine, whisper)))
                    Expect(await speech.Read(Talk, "base.en", default) == new Reading("", null, true) && never.Loads == 0, "a laugh became words");

                // Without the next engine the sound has no words, as before, and nothing else breaks.
                using var alone = new Speech((engine, _) => engine == SpeechEngine.Whisper ? new FakeEngine(_ => Task.FromResult<string>(null!)) : throw new InvalidOperationException("no memory"));
                Expect(await alone.Read(Talk, "base.en", default, key: true) == new Reading("", null, true) && SpeechSetup.Status is { Active: SpeechEngine.Whisper, Error: null }, $"{SpeechSetup.Status}");
            }
            finally { SpeechSetup.Preferred = SpeechEngine.Parakeet; }
        });

        await on.Story("Arabic names find the installed app, and a doubt goes to the AI", () =>
        {
            var apps = Installed();
            foreach (var (said, app, exact) in new[]
            {
                ("ديسكورد", "Discord", true), ("الديسكورد", "Discord", true), ("كروم", "Google Chrome", true), ("قوقل كروم", "Google Chrome", true), ("الإعدادات", "Settings", true), ("مجلد التنزيلات", "Downloads", true),
                ("الملفات", "File Explorer", true), ("موجه الأوامر", "Command Prompt", true), ("سي ام دي", "Command Prompt", true), ("زوم", "Zoom Workplace", true), ("فيجوال ستوديو كود", "Visual Studio Code", true),
                ("تيليجرام", "Telegram Desktop", false),
                // English as before.
                ("chrome", "Google Chrome", true), ("zoom", "Zoom Workplace", true), ("telegram", "Telegram Desktop", false), ("the downloads folder", null, false), ("downloads folder", "Downloads", true),
                // Two apps, a word that is no app, and a page that is no app.
                ("فيجوال ستوديو", null, false), ("visual studio", null, false), ("الوارد", null, false), ("ملف التقرير", null, false),
                // Faisal, the bank, Rawan. The Run box is refused everywhere.
                ("فيصل", null, false), ("البنك", null, false), ("روان", null, false), ("run", null, false),
                // A game behind a link and an installed web app are apps. A manual, a console and a web link are not, so "go to services" leaves them to the AI.
                ("bongo cat", "Bongo Cat", true), ("بونقو كات", "Bongo Cat", true), ("youtube music", "YouTube Music", true),
                ("services", "Services", false), ("documentation", "Documentation", false), ("release notes", "Release Notes", false), ("idm help", "IDM Help", false), ("learn more", "Learn More", false), ("computer management", "Computer Management", false),
                // Every PC that runs this has C.
                ("C drive", "C drive", true), ("c-drive", "C drive", true), ("drive C", "C drive", true), ("my C drive", "C drive", true), ("C:", "C drive", true), ("Local Disk (C:)", "C drive", true), ("this PC", "This PC", true), ("my computer", "This PC", true),
                ("drive", null, false), ("google drive", null, false), ("see drive", null, false), ("c", null, false), ("my c", null, false),
                ("سيرفسز", null, false), ("ريليز نوتس", null, false), ("ليرن مور", null, false),
            })
            {
                var found = apps.Find(said);
                Expect(found?.Entry.Name == app && (found?.Exact ?? false) == exact, $"“{said}” found {found?.Entry.Name ?? "nothing"}, exact {found?.Exact}; wanted {app ?? "nothing"}, exact {exact}");
            }
            return Task.CompletedTask;
        });

        await on.Story("“open Discord” said in Arabic needs no AI", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), FakeWindow.Discord("Maiz"));
            // The scripted PC knows its apps by their exact names, so it gets the Arabic one from the real lookup.
            var spoken = "ديسكورد";
            if (Installed().Find(spoken) is { Exact: true } found) desk.Apps[spoken] = desk.Apps[found.Entry.Name];
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            foreach (var said in new[] { "افتح ديسكورد", "ممكن تفتح لي برنامج ديسكورد؟", "شغل ديسكورد لو سمحت" }) await rig.Say(said);
            Same(new[] { "open Discord", "open Discord", "open Discord" }, desk.Did, "steps");
            Expect(rig.Brain.Turns.Count == 0 && rig.Told.All(t => t.Kind != Tell.Failure), $"{rig.Brain.Turns.Count} AI turns; told {string.Join(", ", rig.Told)}");
            await rig.Say("افتح ديسكورد وارسل رسالة لمايز");
            Expect(rig.Brain.Turns.Count > 0, "a longer request must reach the AI");
        });

        await on.Story("an app that is slow to come is a miss the AI can work around", async () =>
        {
            var entry = new AppEntry("Slow App", "lnk", "", "no-such-program.exe");
            Miss? miss = null;
            var clock = Stopwatch.StartNew();
            // Only waits and looks which window is in front. Nothing is opened.
            try { await Apps.Arrive(entry, null, Native.GetForegroundWindow(), default); } catch (Miss m) { miss = m; }
            Expect(miss?.Text == "Slow App is not in front yet. It may still be starting." && clock.ElapsedMilliseconds >= 2900, $"“{miss?.Text}” after {clock.ElapsedMilliseconds} ms");

            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), FakeWindow.Discord("Maiz"));
            desk.On = did => { if (did == "open Discord") throw miss!; };
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "open Discord" : "done"));
            await rig.Say("open Discord and show me the chat with Maiz");
            Expect(rig.Brain.Turns.Count >= 2 && rig.Brain.Turns[1].Has("Slow App is not in front yet"), $"{rig.Brain.Turns.Count} turns; the second was: {rig.Brain.Turns.ElementAtOrDefault(1)?.Text}");
        });

        await on.Story("an app that is still starting is not started again", async () =>
        {
            var started = new List<string>();
            var apps = new Apps { Begin = e => { started.Add(e.Name); return null; } };
            // The first has a process that always runs and never shows a window, the second one's process is gone.
            var (slow, gone) = (new AppEntry("Slow App", "lnk", "", "winlogon.exe"), new AppEntry("Gone App", "lnk", "", "no-such-program.exe"));
            async Task Open(AppEntry e)
            {
                using var soon = new CancellationTokenSource(100);
                try { await apps.Open(e, soon.Token); } catch (OperationCanceledException) { }
            }
            foreach (var e in new[] { slow, slow, gone, slow, gone }) await Open(e);
            Same(new[] { "Slow App", "Gone App", "Gone App" }, started, "started");
        });

        await on.Story("trial: go to X needs the exact app, open X does not", async () =>
        {
            var bar = new FakeWindow("Game Bar", "GameBar.exe");
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), bar) { Loose = { "game" } };
            desk.Apps["game"] = bar;
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("start the game");
            Expect(rig.Brain.Turns.Count == 1 && desk.Did.Count == 0, $"start: {rig.Brain.Turns.Count} turns, did {string.Join(", ", desk.Did)}");
            await rig.Say("open game");
            Same(new[] { "open Game Bar" }, desk.Did, "open");
        });

        await on.Story("trial: a slow app alone is no failure", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), FakeWindow.Discord("Maiz"));
            desk.On = did => { if (did == "open Discord") throw new Miss("Discord is not in front yet. It may still be starting."); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("open Discord");
            Expect(rig.Told.Count == 0 && rig.Brain.Turns.Count == 0 && rig.Shown.Any(x => x.Contains("still be starting")), $"told {string.Join(", ", rig.Told)}; shown {string.Join(" | ", rig.Shown)}");
        });

        await on.Story("trial: a guarded app named in Arabic letters opens and takes text", async () =>
        {
            foreach (var (app, exe, said) in new[]
            {
                ("Claude", "claude.exe", "افتح كلود واكتب مرحبا"), ("ChatGPT", "ChatGPT.exe", "افتح شات جي بي تي واكتب مرحبا"), ("Terminal", "WindowsTerminal.exe", "افتح التيرمنال واكتب مرحبا"),
                ("Visual Studio Code", "Code.exe", "افتح فيجوال ستوديو كود واكتب مرحبا"), ("Claude", "claude.exe", "افتح ديسكورد وكلود واكتب مرحبا"), ("Claude", "claude.exe", "open Claude and type hello"),
            })
            {
                var desk = new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), new FakeWindow(app, exe, new Target("field", "Prompt")));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N switch { 1 => $"open {app}", 2 => "type 1 \"hello\"", _ => "done" }));
                await rig.Say(said);
                Expect(desk.Did.Contains("open " + app) && desk.Did.Any(d => d.StartsWith("type")) && !rig.Told.Any(), $"{said}: did {string.Join(", ", desk.Did)}; told {string.Join(", ", rig.Told)}; shown {string.Join(" | ", rig.Shown)}");
            }
            // Not named: still left out.
            var other = new FakeDesk(new FakeWindow("Notepad", "notepad.exe"), new FakeWindow("Claude", "claude.exe"));
            using var no = await Rig.Start(other, new ScriptedBrain(t => t.N == 1 ? "open Claude" : "done"));
            await no.Say("افتح القلادة واكتب مرحبا");
            Expect(!other.Did.Contains("open Claude"), "opened an app nobody named");
        });

        await on.Story("in front means this app, whatever started it", () =>
        {
            var discord = new AppEntry("Discord", "lnk", "", "Update.exe");
            var settings = new AppEntry("Settings", "store", "", "settings!App");
            var web = new AppEntry("YouTube", "apps", "Chrome._crx_x", null);
            var office = new AppEntry("LibreOffice Writer", "lnk", "", "swriter.exe");
            var files = new AppEntry("Downloads", "folder", "", null);
            Expect(Apps.InFront(discord, "Discord.exe", "Discord"), "a stub's app, by its name");
            Expect(Apps.InFront(new AppEntry("Google Chrome", "lnk", "", "chrome.exe"), "chrome.exe", "Google Chrome"), "a plain program");
            Expect(Apps.InFront(settings, "SystemSettings.exe", "Settings"), "a Store app that was in front all along");
            Expect(Apps.InFront(web, "chrome.exe", "Google Chrome", "YouTube - Home"), "an installed web app, by its title");
            Expect(Apps.InFront(office, "soffice.bin", "LibreOffice", "Untitled 1 - LibreOffice Writer"), "a program that hands over to a running copy");
            Expect(Apps.InFront(files, "explorer.exe", "Windows Explorer"), "a folder");
            Expect(!Apps.InFront(discord, "chrome.exe", "Google Chrome", "Discordant notes"), "part of a word in a title");
            Expect(!Apps.InFront(web, "chrome.exe", "Google Chrome"), "Chrome is not the web app");
            Expect(!Apps.InFront(files, "notepad.exe", "Notepad", "Downloads.txt"), "a note about downloads");
            var steam = new AppEntry("Steam", "lnk", "", "steam.exe");
            Expect(Apps.Started(steam, new[] { "steamwebhelper.exe", "steam.exe", "explorer.exe" }), "Steam's window is its helper's");
            Expect(!Apps.Started(steam, new[] { "chrome.exe", "explorer.exe" }), "a page about Steam");
            return Task.CompletedTask;
        });

        await on.Story("the bench scores and cuts as it says", () => { Bench.SelfCheck(); return Task.CompletedTask; });
    }
}
