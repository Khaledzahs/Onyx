using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

// A functional check of Onyx on a real Windows desktop (the windows-latest CI runner has one).
// Every step calls the app's own code: Apps (index and open), Screen (scan and focus), Input (typing and keys),
// SpeechSetup (download, SHA-256 check, unpack, load) and Speech (the same Transcribe the talk key uses).
// The checks read results back on their own, through a separate UI Automation client, so a wrong app answer cannot
// pass itself. Prints one PASS, FAIL or SKIP line per check with its timings and exits 1 on any FAIL.
//
//   Onyx.WindowsCheck.exe --desktop --out <folder> [--no-speech] [--no-whisper]
//
// That mode takes over the keyboard for a minute, so it never starts by itself: no mode, or a misspelt one, only prints the
// choices (Usage). --headless runs the engine against a scripted PC and AI (Kit, Checks) and touches nothing on this one.
//
// The folder gets check.log, results.json, desktop-after-input.png and the test sentence as speech.wav.
internal static class Program
{
    private const string NotepadExe = "notepad.exe";
    private const string Sentence = "open notepad and type hello world";

    private static readonly string[] Modes = { "--desktop", "--headless", "--own", "--bench", "--headed" }, Options = { "--out", "--no-speech", "--no-whisper", "--brain", "--early", "--wake", "--echo", "--voices", "--names", "--parakeet", "--models" };

    /// <summary>By the rule of <see cref="OtherSound"/>, for a program beside Onyx: Onyx, which listens all day, is left out here too.</summary>
    private static int InCall()
    {
        using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        var onyx = Process.GetProcessesByName("Onyx").Select(p => (uint)p.Id).ToHashSet();
        var recording = OtherSound.Active(devices, NAudio.CoreAudioApi.DataFlow.Capture).Where(r => !onyx.Contains(r.App)).ToList();
        var call = OtherSound.Calls(recording, OtherSound.Active(devices, NAudio.CoreAudioApi.DataFlow.Render), [OtherSound.Default(devices, NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.Role.Console), OtherSound.Default(devices, NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.Role.Communications)]);
        static string Name(uint id) { try { return Process.GetProcessById((int)id).ProcessName; } catch (ArgumentException) { return "?"; } }
        Console.WriteLine($"{(call ? "a call runs" : "no call")}; recording: {string.Join(", ", recording.Select(r => Name(r.App)).Distinct())}; Onyx runs: {onyx.Count > 0}");
        return call ? 1 : 0;
    }

    private const string Usage = """
        Onyx.WindowsCheck, one of:
          --headless <name|all>  the engine against a scripted PC and AI; safe at any time
          --model [filter]       the real AI on made-up screens; spends turns of the owner's plan
          --latency [ids]        a request as the owner feels it, from made speech to the first thing that happens; spends turns too (--dry: none)
          --own [--brain]        one picture in memory and Cohere speech; --brain asks the real AI twice
          --bench [--early|--wake]
                                 the installed speech engines side by side; --early: only what may start before a sentence is over;
                                 --wake: the name from across the room, and in a second run into the same folder talk without it
                                 --names: made-up names, before and after they are put right
                                 --parakeet: with that engine; --models <folder>: speech models of another place, only read
          --headed <T1|T2|T3|T4|T5|T6|T7|all>
                                 several jobs on the real desktop: TAKES OVER keyboard, front window, clipboard and browser for some minutes,
                                 only with the owner's yes; all is T1 to T4 and T7, T5 needs the owner, T6 spends turns of their plan
          --desktop [--no-speech] [--no-whisper]
                                 opens Notepad and TAKES OVER THE KEYBOARD for a minute; downloads speech models
          --icon <folder>        the mark of the tray in every size as PNG, and Onyx.ico made of them
        and --out <folder> for the report.
        """;

    /// <summary>Exactly one mode and nothing unknown. A typing mistake must never start the mode that uses the keyboard.</summary>
    internal static string? Mode(string[] args)
    {
        string? mode = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (Modes.Contains(args[i])) { if (mode is not null) return null; mode = args[i]; }
            else if (!Options.Contains(args[i])) return null;
            if (args[i] is "--out" or "--headless" or "--headed" or "--models" && (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal))) return null;
        }
        return mode;
    }

    /// <summary>No mode may open the owner's microphone or camera. One that tried is refused (<see cref="Hardware"/>) and never ends well, also when it tried between two stories.</summary>
    public static async Task<int> Main(string[] args)
    {
        var code = await Run(args);
        if (Hardware.Blocked == 0) return code;
        Console.WriteLine($"FAIL: the real microphone or camera was asked for {Hardware.Blocked} times, and refused each time");
        return code == 0 ? 3 : code;
    }

    private static async Task<int> Run(string[] args)
    {
        if (args is ["--cost"]) { Film.Cost(); return 0; }
        if (args is ["--commands", var way, var at, var spoken, var engines]) return UiChecks.Wiring.Commands(way, at, spoken, engines);
        if (args is ["--talk", var kept, var engines2, var which]) return TalkBench.Run(kept, engines2, which);
        if (args is ["--exposure", var openTo, var openSaid, var openModels, var openSet]) return await LossBench.Exposure(openTo, openSaid, openModels, openSet);
        if (args is ["--losses", var lossTo, var lossSaid, var lossModels, var lossSet]) return await LossBench.Run(lossTo, lossSaid, lossModels, lossSet);
        if (args is ["--prints", var printTo, var printSaid, var printModels, var printSet]) return await LossBench.Prints(printTo, printSaid, printModels, printSet);
        if (args is ["--recall", var records]) return RecallBench.Run(records);
        if (args is ["--frames", var into, var lasts, var wide, var high, var what]) return UiChecks.Wiring.Frames(into, double.Parse(lasts), double.Parse(wide), double.Parse(high), what);
        // For the installer: 1 while a call runs, by the rule that Onyx itself uses. It only lists the sound sessions and opens none.
        if (args is ["--in-call"]) return InCall();
        if (args is ["--film", var film]) { Film.Make(film); return 0; }
        if (args is ["--hello", var hello, var voice, .. var dark]) { Film.Hello(hello, voice, dark.Length > 0); return 0; }
        if (args.FirstOrDefault() == "--model") return await ModelRun.Start(args[1..]);
        if (args.FirstOrDefault() == "--latency") return Felt.Start(args[1..], OnTheCard);
        if (args is ["--easel", var kind, var shape, .. var texts])
        {
            // Spends turns of the owner's plan and opens the picture window. Each text is one picture; "change" alters the one before.
            Easel.Pictures = Path.Combine(Path.GetTempPath(), "onyx-easel");
            using var easel = new Easel(new Settings()) { Copy = _ => { } };
            foreach (var text in texts) Console.WriteLine(await easel.Make(new Step.Picture(text.StartsWith("change:", StringComparison.Ordinal) ? "change" : kind, shape, text.Replace("change:", "")), s => Console.WriteLine(s), CancellationToken.None));
            return 0;
        }
        if (args is ["--crash", var tools])
        {
            // For the check of a crash: this process ends without a word to its painter.
            _ = new Painter($"http://127.0.0.1:{FakePainter.Free()}", tools).Warm();
            int pid;
            while ((pid = Process.GetProcessesByName("sd-server").FirstOrDefault(p => p.MainModule?.FileName.StartsWith(tools, StringComparison.OrdinalIgnoreCase) == true)?.Id ?? 0) == 0) await Task.Delay(50);
            Console.WriteLine(pid);
            Process.GetCurrentProcess().Kill();
        }
        // The owner of a program for the check of the voice group, which ends it as a crash does.
        if (args is ["--owner"]) { Console.WriteLine(HumanVoice.Launch(new("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }).Id); Thread.Sleep(60_000); return 0; }
        // The other program for the checks of the screen group.
        if (args is ["--page", var page]) return ReaderChecks.Host(page);
        // The same for Mega. Its program is this one again, which stands in for claude.exe: never the real one.
        // Stands in for claude.exe and keeps every byte that it is given: the file with the instructions, and all lines.
        if (args.FirstOrDefault() == "-p" && Environment.GetEnvironmentVariable(OutgoingChecks.Caught) is { Length: > 0 } caught) return OutgoingChecks.StandIn(args, caught);
        if (args is ["-p", "--restricted", ..]) { File.WriteAllText("standin.txt", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)); Thread.Sleep(60_000); return 0; }
        if (args is ["--owner-of-mega", var megas])
        {
            Settings.UseFolder(megas);
            var (stop, noted) = (new CancellationTokenSource(), Path.Combine(Settings.Shared, "standin.txt"));
            _ = Task.Run(async () => { await foreach (var _ in Engine.RealMega(Path.Combine(megas, "brain"), "x", null, Environment.ProcessPath ?? throw new InvalidOperationException("no stand-in")).Work("", "x", stop.Token)) { } });
            while (!File.Exists(noted) || new FileInfo(noted).Length == 0) await Task.Delay(50);
            Console.WriteLine(File.ReadAllText(noted));
            Console.ReadLine(); stop.Cancel(); Environment.Exit(0);
        }
        if (args is ["--icon", var icons]) { Icons(icons); return 0; }
        if (args is ["--headed", "stage"]) return Headed.Stage();
        if (Mode(args) is not { } mode) { Console.WriteLine(Usage); return 2; }
        var outDir = Arg(args, "--out") ?? Path.Combine("out", "check");
        Directory.CreateDirectory(outDir);
        SpeechSetup.ModelsElsewhere = Arg(args, "--models");
        var r = new Report(outDir);
        r.Note($"Onyx Windows check on {Environment.OSVersion.VersionString}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} cores");
        if (mode == "--headless")
        {
            try { if (!await Headless.Run(r, Arg(args, "--headless")!)) return 2; }
            catch (Exception e) { r.Fail("checker", 0, "the checker itself failed: " + e); }
            return r.Finish();
        }
        if (mode == "--headed")
        {
            try { await Headed.Run(r, Arg(args, "--headed")!); }
            catch (Exception e) { r.Fail("checker", 0, "the checker itself failed: " + e); }
            return r.Finish();
        }
        if (mode == "--own")
        {
            try { OnTheCard(r, () => OwnChecks(r, outDir)); }
            catch (Exception e) { r.Fail("checker", 0, "the checker itself failed: " + e); }
            return r.Finish();
        }
        if (mode == "--bench")
        {
            try { Bench.SelfCheck(); OnTheCard(r, () => args.Contains("--voices") ? VoiceBench.Run(r, outDir) : args.Contains("--echo") ? EchoBench.Run(r, outDir) : args.Contains("--names") ? EarBench.Run(r, outDir, args.Contains("--parakeet") ? SpeechEngine.Parakeet : SpeechEngine.Cohere) : args.Contains("--wake") ? WakeBench.Run(r, outDir, args.Contains("--parakeet") ? SpeechEngine.Parakeet : SpeechEngine.Cohere) : args.Contains("--early") ? Bench.StartEarly(r, outDir) : Bench.Run(r, outDir)); }
            catch (Exception e) { r.Fail("checker", 0, "the checker itself failed: " + e); }
            return r.Finish();
        }
        Front? notepad = null;
        try
        {
            notepad = await AppsChecks(r);
            await ScreenChecks(r, notepad);
            await InputChecks(r, notepad);
            Screenshot(r, Path.Combine(outDir, "desktop-after-input.png"));
            if (args.Contains("--no-speech")) r.Skip("speech", "--no-speech");
            else await SpeechChecks(r, outDir, whisper: !args.Contains("--no-whisper"));
        }
        catch (Exception e)
        {
            r.Fail("checker", 0, "the checker itself failed: " + e);
        }
        finally
        {
            Modifiers.ReleaseAll();
            if (notepad is not null) Kill(notepad.Pid);
            CopyAppLog(r, outDir);
        }
        return r.Finish();
    }

    /// <summary>The small sizes stand in the file as plain pixels, which every part of Windows reads, and only the largest as a PNG.</summary>
    private static void Icons(string folder)
    {
        Directory.CreateDirectory(folder);
        var all = new[] { 16, 20, 24, 32, 40, 48, 64, 256 }.Select(size =>
        {
            using var bmp = Tray.Mark(size);
            bmp.Save(Path.Combine(folder, $"onyx-{size}.png"));
            using var body = new MemoryStream();
            if (size == 256) bmp.Save(body, System.Drawing.Imaging.ImageFormat.Png);
            else
            {
                using var w = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true);
                // Twice as high as the picture: below it follows an empty mask, for the pixels carry how clear they are.
                foreach (var n in new[] { 40, size, size * 2, 1 | 32 << 16, 0, 0, 0, 0, 0, 0 }) w.Write(n);
                for (var y = size - 1; y >= 0; y--) for (var x = 0; x < size; x++) w.Write(bmp.GetPixel(x, y).ToArgb());
                w.Write(new byte[(size + 31) / 32 * 4 * size]);
            }
            return (Size: size, Body: body.ToArray());
        }).ToList();
        using var ico = new BinaryWriter(File.Create(Path.Combine(folder, "Onyx.ico")));
        ico.Write((short)0); ico.Write((short)1); ico.Write((short)all.Count);
        var at = 6 + 16 * all.Count;
        foreach (var (size, body) in all)
        {
            ico.Write((byte)size); ico.Write((byte)size); ico.Write((short)0); ico.Write((short)1); ico.Write((short)32); ico.Write(body.Length); ico.Write(at);
            at += body.Length;
        }
        foreach (var (_, body) in all) ico.Write(body);
    }

    /// <summary>One check at a time on the graphics card: two would slow each other down and spoil both times.</summary>
    private static void OnTheCard(Report r, Func<Task> work)
    {
        using var card = new Mutex(false, @"Local\Onyx.WindowsCheck.Gpu");
        try
        {
            if (!card.WaitOne(0)) { r.Note("waiting for another check to leave the graphics card"); card.WaitOne(); }
        }
        catch (AbandonedMutexException) { }   // that check was stopped, and the card is ours
        // Blocks on purpose: only the thread that took a mutex can let it go.
        try { work().GetAwaiter().GetResult(); } finally { card.ReleaseMutex(); }
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    // ---- 1. Apps ---------------------------------------------------------------------------------------------------

    private static async Task<Front?> AppsChecks(Report r)
    {
        var clock = Stopwatch.StartNew();
        var apps = await Apps.LoadAsync();
        var loadMs = clock.ElapsedMilliseconds;
        var found = apps.Find("Notepad");
        if (apps.Names.Count == 0 || found is null)
        {
            r.Fail("apps.index", loadMs, $"{apps.Names.Count} apps indexed; Notepad {(found is null ? "not found" : "found")}. First names: {string.Join(", ", apps.Names.Take(15))}");
            return null;
        }
        var entry = found.Value.Entry;
        r.Pass("apps.index", loadMs, $"{apps.Names.Count} apps indexed; Notepad is {entry.Kind} \"{entry.Target}\" (exe {entry.Exe ?? "unknown"}, exact {found.Value.Exact})");

        // The app's own open path: Engine's Step.Open calls exactly this.
        const int limitMs = 5000;
        var before = Front.Current();
        r.Note($"front before open: {(before is null ? "none" : before.Exe + " \"" + before.Title + "\"")}");
        clock.Restart();
        try { await apps.Open(entry, new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token); }
        catch (Exception e) { r.Fail("apps.open", clock.ElapsedMilliseconds, "Apps.Open threw " + e.GetType().Name + ": " + e.Message); return null; }
        var openMs = clock.ElapsedMilliseconds;
        var front = Front.Current();
        if (front is null || !front.Exe.Equals(NotepadExe, StringComparison.OrdinalIgnoreCase))
        {
            // Not counted as a pass: Open must return with Notepad in front. Waiting longer only tells the log how late it was.
            var late = Stopwatch.StartNew();
            while (late.ElapsedMilliseconds < 5000 && !(Front.Current()?.Exe.Equals(NotepadExe, StringComparison.OrdinalIgnoreCase) ?? false)) await Task.Delay(50);
            var now = Front.Current();
            r.Fail("apps.open", openMs, $"Open returned with {(front is null ? "no app" : front.Exe)} in front; "
                + (now?.Exe.Equals(NotepadExe, StringComparison.OrdinalIgnoreCase) == true ? $"Notepad came to the front {late.ElapsedMilliseconds} ms later" : $"5 s later the front is still {now?.Exe ?? "none"}"));
            // Still read and type when Notepad did come up late, so the log shows the rest; apps.open stays failed.
            return now?.Exe.Equals(NotepadExe, StringComparison.OrdinalIgnoreCase) == true ? now : null;
        }
        if (openMs > limitMs) { r.Fail("apps.open", openMs, $"Notepad came to the front, but after the {limitMs} ms limit"); return front; }
        r.Pass("apps.open", openMs, $"Notepad in front (pid {front.Pid}, \"{front.Title}\", name \"{front.Name}\")");
        return front;
    }

    // ---- 2. Screen -------------------------------------------------------------------------------------------------

    private static async Task ScreenChecks(Report r, Front? notepad)
    {
        if (notepad is null) { r.Fail("screen.scan", 0, "Notepad is not in front, so there is nothing to read"); return; }
        // Engine makes its Screen on a worker thread and reads from worker threads; the same here.
        using var screen = await Task.Run(() => new Screen());
        var clock = Stopwatch.StartNew();
        // Engine.Look: a fresh window may list almost nothing; it scans again every 200 ms for up to 8 s.
        var shot = await Task.Run(() => screen.Scan(notepad));
        var firstMs = shot?.Ms ?? 0;
        while (clock.ElapsedMilliseconds < 8000 && shot?.HasPage != true)
        {
            await Task.Delay(200);
            shot = await Task.Run(() => screen.Scan(notepad));
        }
        var pageMs = clock.ElapsedMilliseconds;
        // Engine.Settled: two reads that agree on roles and labels, for at most 1.2 s.
        var settle = Stopwatch.StartNew();
        var last = shot;
        var settled = false;
        while (last is not null && settle.ElapsedMilliseconds + 70 < 1200)
        {
            await Task.Delay(70);
            var next = await Task.Run(() => screen.Scan(notepad));
            if (next is null) break;
            if (Settling.Same(next.Front.Same(last.Front), last.Targets, last.Complete, next.Targets, next.Complete)) { last = next; settled = true; break; }
            last = next;
        }
        var settleMs = settle.ElapsedMilliseconds;
        if (last is null) { r.Fail("screen.scan", pageMs, "Screen.Scan returned nothing for the Notepad window"); return; }
        var editor = last.Items.FirstOrDefault(i => i.Target.Role is "textarea" or "field");
        var list = string.Join("; ", last.Targets.Take(25).Select(t => $"{t.Role} \"{t.Label}\""));
        r.Note($"Notepad targets ({last.Targets.Count}, complete {last.Complete}): {list}");
        var detail = $"first scan {firstMs:0} ms, last scan {last.Ms:0} ms, page after {pageMs} ms, settle {settleMs} ms ({(settled ? "two reads agreed" : "did not settle in 1.2 s")}), {last.Targets.Count} targets";
        if (editor is null) r.Fail("screen.scan", pageMs, "no textarea or field target in Notepad; " + detail);
        else if (editor.Target.Rect.Width < 100 || editor.Target.Rect.Height < 50) r.Fail("screen.scan", pageMs, $"the editor target is too small ({editor.Target.Rect.Width}x{editor.Target.Rect.Height}); " + detail);
        else if (!settled) r.Fail("screen.scan", pageMs, "the Notepad window did not settle; " + detail);
        else r.Pass("screen.scan", (long)last.Ms, $"editor is {editor.Target.Role} \"{editor.Target.Label}\" {editor.Target.Rect.Width:0}x{editor.Target.Rect.Height:0}; " + detail);

        clock.Restart();
        var focus = await Task.Run(() => screen.Focus(notepad));
        if (focus?.Target is { IsField: true } f) r.Pass("screen.focus", clock.ElapsedMilliseconds, $"keyboard is in {f.Role} \"{f.Label}\"");
        else r.Fail("screen.focus", clock.ElapsedMilliseconds, $"the keyboard is not in a text field (focus: {(focus is null ? "none" : focus.Value.Target.Role + " \"" + focus.Value.Target.Label + "\"")})");
    }

    // ---- 3. Input --------------------------------------------------------------------------------------------------

    private static async Task InputChecks(Report r, Front? notepad)
    {
        if (notepad is null) { r.Fail("input", 0, "Notepad is not in front, so there is nowhere to type"); return; }
        using var uia = new UIA3Automation();
        Task StillNotepad()
        {
            if (Front.Current() is not { } f || f.Pid != notepad.Pid) throw new InvalidOperationException($"the front app changed to {Front.Current()?.Exe ?? "none"}");
            return Task.CompletedTask;
        }
        Task NoKey() => Task.CompletedTask;
        var token = new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;

        // Typing.
        const string typed = "hello from Onyx 123 (test)";
        var clock = Stopwatch.StartNew();
        await Input.Type(typed, StillNotepad, NoKey, token);
        var typeMs = clock.ElapsedMilliseconds;
        var (got, readMs) = await ReadUntil(uia, notepad.Hwnd, typed);
        if (got == typed) r.Pass("input.type", typeMs, $"read back exactly via UI Automation after {readMs} ms");
        else { r.Fail("input.type", typeMs, $"read back \"{got}\", expected \"{typed}\""); return; }

        // A key combination: select all, then type over it.
        const string replaced = "replaced 456";
        clock.Restart();
        Input.Keys(new[] { "ctrl", "a" }, token);
        await Task.Delay(50, token);
        await Input.Type(replaced, StillNotepad, NoKey, token);
        var keysMs = clock.ElapsedMilliseconds;
        (got, readMs) = await ReadUntil(uia, notepad.Hwnd, replaced);
        if (got == replaced) r.Pass("input.keys", keysMs, $"ctrl+a then typing replaced the text; read back after {readMs} ms");
        else { r.Fail("input.keys", keysMs, $"read back \"{got}\", expected \"{replaced}\""); return; }

        // A held modifier must not leak into Onyx's input. Typing waits while Ctrl is down.
        var withEnd = replaced + " end";
        Modifiers.Down(Modifiers.Ctrl);
        Task typing;
        try
        {
            typing = Input.Type(" end", StillNotepad, NoKey, token);
            await Task.Delay(700, token);
            var waiting = !typing.IsCompleted;
            var during = ReadText(uia, notepad.Hwnd);
            Modifiers.Up(Modifiers.Ctrl);
            if (!waiting || during != replaced) { r.Fail("input.modifier.type", 700, $"typing did not wait for Ctrl to come up (done {!waiting}, text \"{during}\")"); return; }
        }
        finally { Modifiers.Up(Modifiers.Ctrl); }
        clock.Restart();
        if (await Task.WhenAny(typing, Task.Delay(5000, token)) != typing) { r.Fail("input.modifier.type", 5000, "typing did not go on within 5 s after Ctrl came up"); return; }
        await typing;
        var resumeMs = clock.ElapsedMilliseconds;
        (got, readMs) = await ReadUntil(uia, notepad.Hwnd, withEnd);
        if (got == withEnd) r.Pass("input.modifier.type", resumeMs, $"typing waited while Ctrl was held, went on {resumeMs} ms after release, text exact");
        else { r.Fail("input.modifier.type", resumeMs, $"read back \"{got}\", expected \"{withEnd}\""); return; }

        // Keys wait for Shift. If Shift leaked, Home would select the line and the X would replace all of it.
        var withX = "X" + withEnd;
        Modifiers.Down(Modifiers.Shift);
        Task home;
        try
        {
            home = Task.Run(() => Input.Keys(new[] { "home" }, token));
            await Task.Delay(700, token);
            var waiting = !home.IsCompleted;
            Modifiers.Up(Modifiers.Shift);
            if (!waiting) { r.Fail("input.modifier.keys", 700, "the Home key did not wait for Shift to come up"); return; }
        }
        finally { Modifiers.Up(Modifiers.Shift); }
        clock.Restart();
        if (await Task.WhenAny(home, Task.Delay(5000, token)) != home) { r.Fail("input.modifier.keys", 5000, "the Home key did not go out within 5 s after Shift came up"); return; }
        await home;
        await Task.Delay(50, token);
        await Input.Type("X", StillNotepad, NoKey, token);
        var homeMs = clock.ElapsedMilliseconds;
        (got, readMs) = await ReadUntil(uia, notepad.Hwnd, withX);
        if (got == withX) r.Pass("input.modifier.keys", homeMs, "Home waited while Shift was held and moved the caret without a selection");
        else r.Fail("input.modifier.keys", homeMs, $"read back \"{got}\", expected \"{withX}\" (\"X\" alone means Shift leaked into Home)");

        var stuck = Modifiers.Held();
        if (stuck.Count == 0) r.Pass("input.modifiers.up", 0, "no Ctrl, Alt, Shift or Windows key is left down");
        else r.Fail("input.modifiers.up", 0, "keys left down: " + string.Join(", ", stuck.Select(k => $"0x{k:X2}")));
    }

    /// <summary>The editor's text through UI Automation, read again until it matches or 2 s pass (Notepad draws after the input queue empties).</summary>
    private static async Task<(string Text, long Ms)> ReadUntil(UIA3Automation uia, nint hwnd, string want)
    {
        var clock = Stopwatch.StartNew();
        var text = ReadText(uia, hwnd);
        while (text != want && clock.ElapsedMilliseconds < 2000)
        {
            await Task.Delay(50);
            text = ReadText(uia, hwnd);
        }
        return (text, clock.ElapsedMilliseconds);
    }

    /// <summary>
    /// The text of the Notepad editor, by its own UI Automation client (not the app's Screen). Classic Notepad is an
    /// Edit; the Windows 11 Notepad is a Document. Text pattern first, then Value.
    /// </summary>
    private static string ReadText(UIA3Automation uia, nint hwnd)
    {
        try
        {
            var root = uia.FromHandle(hwnd);
            var el = root.FindFirstDescendant(cf => cf.ByControlType(ControlType.Document).Or(cf.ByControlType(ControlType.Edit)));
            if (el is null) return "<no editor>";
            if (el.Patterns.Text.TryGetPattern(out var t)) return (t.DocumentRange.GetText(-1) ?? "").TrimEnd('\r', '\n');
            if (el.Patterns.Value.TryGetPattern(out var v)) return (v.Value.ValueOrDefault ?? "").TrimEnd('\r', '\n');
            return "<no text pattern>";
        }
        catch (Exception e) { return "<read failed: " + e.Message + ">"; }
    }

    // ---- 4 and 5. Speech -------------------------------------------------------------------------------------------

    private static async Task SpeechChecks(Report r, string outDir, bool whisper)
    {
        // Speech's constructor sets SpeechSetup.Warmer, so the install ends by loading the model, as in the app.
        using var speech = new Speech();
        SpeechSetup.Preferred = SpeechEngine.Parakeet;

        var wav = Path.Combine(outDir, "speech.wav");
        var clock = Stopwatch.StartNew();
        float[] audio;
        try { audio = Synthesize(wav, Sentence); }
        catch (Exception e) { r.Fail("speech.wav", clock.ElapsedMilliseconds, "System.Speech could not make the test sentence: " + e.Message); return; }
        r.Pass("speech.wav", clock.ElapsedMilliseconds, $"\"{Sentence}\" as 16 kHz mono, {audio.Length / (double)AudioMath.SpeechRate:0.00} s, peak {audio.Max(Math.Abs):0.00}");

        if (await Install(r, SpeechEngine.Parakeet, TimeSpan.FromMinutes(15)))
        {
            // The load on its own, through the same Recognizers.Load the app uses (Speech's warm-up already loaded it once).
            clock.Restart();
            using (Recognizers.Load(SpeechEngine.Parakeet, SpeechSetup.WhisperModel)) { }
            r.Note($"Parakeet cold load on its own: {clock.ElapsedMilliseconds} ms");
            await Decode(r, "speech.parakeet", speech, audio);
        }

        if (!whisper) { r.Skip("speech.whisper", "--no-whisper"); return; }
        // The fallback: Whisper base.en, which the app uses when Parakeet is missing or broken.
        clock.Restart();
        SpeechSetup.Preferred = SpeechEngine.Whisper;
        try
        {
            if (await Install(r, SpeechEngine.Whisper, TimeSpan.FromMinutes(4)))
                await Decode(r, "speech.whisper", speech, audio);
        }
        finally { SpeechSetup.Preferred = SpeechEngine.Parakeet; }
        r.Note($"Whisper fallback total: {clock.ElapsedMilliseconds} ms");
    }

    // ---- The private build's additions (--own) -----------------------------------------------------------------------

    /// <summary>
    /// One picture of the screen and Cohere speech on the graphics card. Nothing is typed, clicked or downloaded, and the
    /// picture stays in memory, so this is safe to run on a desktop in use.
    /// </summary>
    private static async Task OwnChecks(Report r, string outDir)
    {
        var clock = Stopwatch.StartNew();
        if (Front.Of(Native.GetForegroundWindow(), shell: true) is not { } front) r.Skip("own.picture", "no window is in front");
        else
        {
            var windows = Capture.Windows();
            var shot = Capture.Take(front, whole: true, windows);
            var ms = clock.ElapsedMilliseconds;
            using var bmp = new System.Drawing.Bitmap(new MemoryStream(shot.Jpeg));
            var colours = new HashSet<int>();
            for (int y = 0; y < bmp.Height; y += 16)
                for (int x = 0; x < bmp.Width; x += 16) colours.Add(bmp.GetPixel(x, y).ToArgb());
            var detail = $"{shot.Width}x{shot.Height} JPEG of {shot.Jpeg.Length / 1000} KB for a {shot.Area.Width}x{shot.Area.Height} screen, {colours.Count} colours sampled, {windows.Count} windows listed";
            var right = (bmp.Width, bmp.Height) == (shot.Width, shot.Height) && (shot.Width, shot.Height) == Glimpse.Size(shot.Area) && Math.Max(shot.Width, shot.Height) <= Glimpse.Longest;
            if (right && colours.Count > 8 && windows.Count > 0) r.Pass("own.picture", ms, detail);
            else r.Fail("own.picture", ms, "the picture should be a real, scaled view of the screen; " + detail);
        }

        if (Environment.GetCommandLineArgs().Contains("--brain")) await BrainChecks(r);
        else r.Skip("own.brain", "add --brain to ask the real AI (two small requests on the Claude sign-in)");

        if (!SpeechSetup.Installed(SpeechEngine.Cohere)) { r.Skip("own.cohere", "Cohere speech is not installed in " + SpeechSetup.ModelsFolder); return; }
        var audio = Synthesize(Path.Combine(outDir, "speech.wav"), Sentence);
        clock.Restart();
        using (var cohere = (CohereEngine)Recognizers.Load(SpeechEngine.Cohere, SpeechSetup.WhisperModel))
            r.Note($"Cohere cold load on its own: {clock.ElapsedMilliseconds} ms on \"{cohere.Backend}\"");
        SpeechSetup.Preferred = SpeechEngine.Cohere;
        using var speech = new Speech();
        await speech.WarmUp(CancellationToken.None);
        await Decode(r, "own.cohere", speech, audio);
        // A Cohere that failed hands over to another engine without a word, so the decode alone proves nothing.
        var status = SpeechSetup.Status;
        if (status.Active == SpeechEngine.Cohere && status.Error is null) r.Pass("own.cohere.active", 0, "the words came from Cohere");
        else r.Fail("own.cohere.active", 0, $"the active engine is {status.Active?.ToString() ?? "none"}; error {status.Error ?? "none"}");

        // One word again and again, as a song or a laugh is heard: the model writes it without an end, and the library stops it with an error.
        var word = Synthesize(Path.Combine(outDir, "word.wav"), "Sent.");
        SpeechSetup.Language = "en";
        clock.Restart();
        var problem = "";
        foreach (var (share, seconds) in new[] { (0.4, 12), (0.6, 16), (1, 24) })
        {
            var loop = Enumerable.Range(0, seconds * AudioMath.SpeechRate).Select(i => word[i % (int)(word.Length * share)]).ToArray();
            try { await speech.Transcribe(loop, SpeechSetup.WhisperModel, default); } catch (Exception e) { problem += e.Message + "; "; }
        }
        if (SpeechSetup.Status.Active == SpeechEngine.Cohere && problem.Length == 0) r.Pass("own.cohere.loop", clock.ElapsedMilliseconds, "a sound without an end leaves Cohere as it is");
        else r.Fail("own.cohere.loop", clock.ElapsedMilliseconds, $"{problem}the active engine is {SpeechSetup.Status.Active?.ToString() ?? "none"}");
        // The same after a request, and before one: the request must come out, alone.
        foreach (var (name, first) in new[] { ("own.cohere.request-then-loop", true), ("own.cohere.loop-then-request", false) })
        {
            var loop = Enumerable.Range(0, 12 * AudioMath.SpeechRate).Select(i => word[i % (int)(word.Length * 0.4)]).ToArray();
            var gap = new float[AudioMath.SpeechRate * 3 / 10];
            clock.Restart();
            var text = await speech.Transcribe(first ? audio.Concat(gap).Concat(loop).ToArray() : loop.Concat(gap).Concat(audio).ToArray(), SpeechSetup.WhisperModel, default, key: true);
            var good = text.Contains("Notepad", StringComparison.OrdinalIgnoreCase) && text.Contains("hello", StringComparison.OrdinalIgnoreCase) && !text.Contains("sent", StringComparison.OrdinalIgnoreCase);
            if (good && SpeechSetup.Status.Active == SpeechEngine.Cohere) r.Pass(name, clock.ElapsedMilliseconds, $"heard \"{text}\""); else r.Fail(name, clock.ElapsedMilliseconds, $"heard \"{text}\", the active engine is {SpeechSetup.Status.Active}");
        }
        await Decode(r, "own.cohere.after", speech, audio);
    }

    /// <summary>
    /// The see and point steps with the real AI and a drawn picture, never the screen. Asked to click something that has
    /// no named control, it should ask to see; shown a picture with one orange button, it should point inside that button.
    /// </summary>
    private static async Task BrainChecks(Report r)
    {
        const string app = "Paint mspaint.exe", request = "click the orange button";
        var button = new System.Drawing.Rectangle(520, 300, 180, 60);
        using var brain = new ClaudeSession("claude-sonnet-5-6", true, Path.Combine(Path.GetTempPath(), "onyx-own-check-brain"), new[] { "Paint" });
        async Task<List<string>> Ask(string turn, Glimpse? picture)
        {
            var lines = new List<string>();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            await foreach (var line in brain.Lines(turn, picture, limit.Token)) lines.Add(line);
            return lines;
        }

        var clock = Stopwatch.StartNew();
        var first = await Ask(Onyx.Core.Prompt.Turn(app, Array.Empty<Target>(), request, Array.Empty<string>(), pictures: true), null);
        var heard = string.Join(" | ", first);
        if (first.Select(Step.Parse).OfType<Step.See>().Any()) r.Pass("own.brain.see", clock.ElapsedMilliseconds, "with no named control it asked for a picture: " + heard);
        else r.Fail("own.brain.see", clock.ElapsedMilliseconds, "it should have answered see; it said: " + heard);

        byte[] jpeg;
        using (var bmp = new System.Drawing.Bitmap(800, 500))
        {
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            using (var font = new System.Drawing.Font("Segoe UI", 18))
            {
                g.Clear(System.Drawing.Color.FromArgb(240, 240, 240));
                g.FillRectangle(System.Drawing.Brushes.SteelBlue, 60, 300, 180, 60);
                g.DrawString("Cancel", font, System.Drawing.Brushes.White, 100, 312);
                g.FillRectangle(System.Drawing.Brushes.DarkOrange, button);
                g.DrawString("Export", font, System.Drawing.Brushes.White, button.X + 45, button.Y + 12);
            }
            using var memory = new MemoryStream();
            bmp.Save(memory, System.Drawing.Imaging.ImageFormat.Jpeg);
            jpeg = memory.ToArray();
        }
        // The window sits at 1000,400 on the desktop and is twice the picture's size, as on a 4K screen.
        var picture = new Glimpse(jpeg, 800, 500, new RectD(1000, 400, 1600, 1000), whole: false);
        clock.Restart();
        var second = await Ask(Onyx.Core.Prompt.Turn(app, Array.Empty<Target>(), request, Array.Empty<string>(), pictures: true, picture: picture), picture);
        heard = string.Join(" | ", second);
        var point = second.Select(Step.Parse).OfType<Step.Point>().FirstOrDefault();
        if (point is not null && button.Contains(point.X, point.Y) && picture.Place(point.X, point.Y) is { } place)
            r.Pass("own.brain.point", clock.ElapsedMilliseconds, $"it pointed inside the orange button, which is {place.X:0},{place.Y:0} on the desktop: " + heard);
        else r.Fail("own.brain.point", clock.ElapsedMilliseconds, $"it should have pointed inside {button}; it said: " + heard);
    }

    private static async Task<bool> Install(Report r, SpeechEngine engine, TimeSpan limit)
    {
        var name = engine == SpeechEngine.Parakeet ? "speech.install.parakeet" : "speech.install.whisper";
        var model = SpeechModels.For(engine, SpeechSetup.WhisperModel);
        var progress = new Stages();
        var clock = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource(limit);
        try { await SpeechSetup.StartInstall(engine, progress, cts.Token); }
        catch (Exception e)
        {
            r.Fail(name, clock.ElapsedMilliseconds, $"StartInstall threw {e.GetType().Name}: {e.Message}; stages {progress.Text()}; status error {SpeechSetup.Status.Error ?? "none"}");
            return false;
        }
        var total = clock.ElapsedMilliseconds;
        var status = SpeechSetup.Status;
        var problems = new List<string>();
        var seen = progress.Seen;
        // A fresh install: the archive or file is checked against its SHA-256 and the archive unpacked, every run.
        if (!seen.Contains(SpeechStage.Checking)) problems.Add("no SHA-256 check ran (the model was already installed?)");
        if (model.Archive && !seen.Contains(SpeechStage.Unpacking)) problems.Add("no unpack ran");
        if (!seen.Contains(SpeechStage.Loading)) problems.Add("no load ran");
        if (!seen.Contains(SpeechStage.Ready)) problems.Add("never reported Ready");
        if (seen.Contains(SpeechStage.Failed)) problems.Add("reported Failed");
        if (!SpeechSetup.Installed(engine)) problems.Add("Installed() is false after the install");
        if (status.Active != engine) problems.Add($"the active engine is {status.Active?.ToString() ?? "none"}");
        if (status.Error is { } err) problems.Add("status error: " + err);
        if (model.Archive)
        {
            var marker = SpeechSetup.PathOf(model, SpeechModels.Marker);
            var text = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "missing";
            if (text != model.Sha256) problems.Add($"marker holds {text}, expected the archive SHA-256");
        }
        var detail = $"{(seen.Contains(SpeechStage.Downloading) ? "downloaded" : "archive from the CI cache, not downloaded")}; {progress.Text()}; total {total} ms";
        if (problems.Count > 0) { r.Fail(name, total, string.Join("; ", problems) + "; " + detail); return false; }
        r.Pass(name, total, $"SHA-256 matched {model.Sha256[..12]}..., loaded; " + detail);
        return true;
    }

    private static async Task Decode(Report r, string name, Speech speech, float[] audio)
    {
        var clock = Stopwatch.StartNew();
        string text;
        // The same call the talk key makes (Main hands the recorded audio to Speech.Transcribe).
        try { text = await speech.Transcribe(audio, SpeechSetup.WhisperModel, new CancellationTokenSource(TimeSpan.FromMinutes(2)).Token); }
        catch (Exception e) { r.Fail(name, clock.ElapsedMilliseconds, $"Transcribe threw {e.GetType().Name}: {e.Message}"); return; }
        var ms = clock.ElapsedMilliseconds;
        var lower = text.ToLowerInvariant();
        var rtf = ms / 1000.0 / (audio.Length / (double)AudioMath.SpeechRate);
        var detail = $"decode {ms} ms (x{rtf:0.00} real time), heard \"{text}\"";
        if (lower.Contains("notepad") && lower.Contains("hello")) r.Pass(name, ms, detail);
        else r.Fail(name, ms, "the words should contain \"notepad\" and \"hello\"; " + detail);
    }

    /// <summary>Speaks the sentence with the Windows voice into a 16 kHz mono 16-bit WAV, and returns its samples.</summary>
    private static float[] Synthesize(string path, string sentence)
    {
        using (var synth = new SpeechSynthesizer())
        {
            var voices = synth.GetInstalledVoices().Where(v => v.Enabled).ToList();
            if (voices.Count == 0) throw new InvalidOperationException("no Windows voice is installed");
            var english = voices.FirstOrDefault(v => v.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase)) ?? voices[0];
            synth.SelectVoice(english.VoiceInfo.Name);
            synth.SetOutputToWaveFile(path, new SpeechAudioFormatInfo(AudioMath.SpeechRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(sentence);
            synth.SetOutputToNull();
        }
        return ReadWav(path);
    }

    /// <summary>16-bit PCM mono at 16 kHz to floats. Anything else is an error, so the engine is fed what it expects.</summary>
    private static float[] ReadWav(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RIFF") throw new InvalidDataException("not a RIFF file");
        reader.ReadInt32();
        if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "WAVE") throw new InvalidDataException("not a WAVE file");
        short format = 0, channels = 0, bits = 0; int rate = 0;
        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            var id = Encoding.ASCII.GetString(reader.ReadBytes(4));
            var size = reader.ReadInt32();
            var start = reader.BaseStream.Position;
            if (id == "fmt ")
            {
                format = reader.ReadInt16(); channels = reader.ReadInt16(); rate = reader.ReadInt32();
                reader.ReadInt32(); reader.ReadInt16(); bits = reader.ReadInt16();
            }
            else if (id == "data")
            {
                if (format != 1 || channels != 1 || bits != 16 || rate != AudioMath.SpeechRate)
                    throw new InvalidDataException($"WAV is format {format}, {channels} channels, {bits} bits, {rate} Hz");
                var bytes = reader.ReadBytes(size);
                var samples = new float[bytes.Length / 2];
                for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
                return samples;
            }
            reader.BaseStream.Position = start + size + (size & 1);
        }
        throw new InvalidDataException("no data chunk");
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static void Screenshot(Report r, string path)
    {
        try
        {
            var b = System.Windows.Forms.SystemInformation.VirtualScreen;
            using var bmp = new System.Drawing.Bitmap(b.Width, b.Height);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(b.Left, b.Top, 0, 0, bmp.Size);
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            r.Note("screenshot: " + path);
        }
        catch (Exception e) { r.Note("screenshot failed: " + e.Message); }
    }

    private static void Kill(int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(3000); }
        catch (Exception) { /* Already gone. */ }
    }

    private static void CopyAppLog(Report r, string outDir)
    {
        try
        {
            if (!File.Exists(AppLog.FilePath)) { r.Note("the app log is empty (nothing failed inside the app code)"); return; }
            File.Copy(AppLog.FilePath, Path.Combine(outDir, "app.log"), true);
            r.Note("app log copied to app.log (errors the app code logged while the checks ran)");
        }
        catch (Exception e) { r.Note("could not copy the app log: " + e.Message); }
    }
}

/// <summary>Records when each install stage first appears. Called on worker threads.</summary>
internal sealed class Stages : IProgress<SpeechProgress>
{
    private readonly object gate = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<(SpeechStage Stage, long At)> order = new();

    public void Report(SpeechProgress value)
    {
        lock (gate) if (!order.Any(o => o.Stage == value.Stage)) order.Add((value.Stage, clock.ElapsedMilliseconds));
    }

    public HashSet<SpeechStage> Seen { get { lock (gate) return order.Select(o => o.Stage).ToHashSet(); } }

    /// <summary>"Downloading 41210 ms, Checking 1830 ms, ..." with each stage's time until the next one.</summary>
    public string Text()
    {
        lock (gate)
        {
            var now = clock.ElapsedMilliseconds;
            return string.Join(", ", order.Select((o, i) => $"{o.Stage} {(i + 1 < order.Count ? order[i + 1].At : now) - o.At} ms"));
        }
    }
}

/// <summary>Presses and releases real modifier keys for the leak checks, through SendInput's older twin.</summary>
internal static class Modifiers
{
    public const byte Ctrl = 0x11, Shift = 0x10;
    private const uint KEYEVENTF_KEYUP = 0x2;

    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);

    public static void Down(byte vk) => keybd_event(vk, 0, 0, 0);
    public static void Up(byte vk) => keybd_event(vk, 0, KEYEVENTF_KEYUP, 0);

    public static List<int> Held() => Desktop.HeldModifiers.Where(vk => (GetAsyncKeyState(vk) & 0x8000) != 0).ToList();

    public static void ReleaseAll()
    {
        foreach (var vk in Held()) keybd_event((byte)vk, 0, KEYEVENTF_KEYUP, 0);
    }
}

/// <summary>PASS, FAIL and SKIP lines on the console and in check.log, and results.json at the end.</summary>
internal sealed class Report(string folder)
{
    private readonly List<object> results = new();
    private readonly StringBuilder log = new();
    private int failed;

    private void Line(string s)
    {
        Console.WriteLine(s);
        log.AppendLine(s);
    }

    public void Note(string s) => Line("     " + s);

    public void Pass(string name, long ms, string detail) => Add("PASS", name, ms, detail);

    public void Fail(string name, long ms, string detail) { failed++; Add("FAIL", name, ms, detail); }

    public void Skip(string name, string why) => Add("SKIP", name, 0, why);

    private void Add(string status, string name, long ms, string detail)
    {
        results.Add(new { status, name, ms, detail });
        Line($"{status} {name} ({ms} ms): {detail}");
    }

    public int Finish()
    {
        Line(failed == 0 ? $"All {results.Count} checks passed or skipped." : $"{failed} of {results.Count} checks FAILED.");
        try
        {
            File.WriteAllText(Path.Combine(folder, "check.log"), log.ToString());
            File.WriteAllText(Path.Combine(folder, "results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Console.WriteLine("could not write the report: " + e.Message); }
        return failed == 0 ? 0 : 1;
    }
}
