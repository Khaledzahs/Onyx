using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// What needs neither a window nor the quick AI: words for Mega, the second AI that works in the background, and facts to be kept. Mega is no
/// <see cref="Job"/>: it touches nothing on the screen, so it runs beside all of them and goes on while the PC is locked.
/// </summary>
internal sealed partial class Engine
{
    private sealed partial class Job
    {
        /// <summary>Does what the words want without the AI, and tells what came of it.</summary>
        public Func<string>? Reply;
        /// <summary>It was about a fact that is kept, or not any more.</summary>
        public bool Fact;
        /// <summary>The facts as the AI was last shown them. Their numbers go on after those of <see cref="Rules"/>.</summary>
        public List<string> Facts = new();
        /// <summary>Mega got the words already.</summary>
        public bool Handed;
    }

    /// <summary>What Mega does now.</summary>
    private sealed class Errand(IMega worker)
    {
        public readonly IMega Worker = worker;
        public readonly CancellationTokenSource Cts = new();
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public readonly List<string> Files = new();
        public int Searches, Pages;
        /// <summary>The newest step, for the pill.</summary>
        public string Now = "thinking";
    }

    /// <summary>Makes the worker from its instructions. The checks put a scripted one here, and an engine with a scripted AI has none.</summary>
    internal Func<string, IMega>? MakeMega { get; set; }
    /// <summary>Shows a file of Mega's to the owner. In the editor, which runs nothing that stands in it.</summary>
    internal Action<string> ShowFile { get; set; } = file => { using var p = Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { file }, UseShellExecute = false }); };

    private Errand? mega;
    public bool MegaWorks => mega is not null;
    /// <summary>The owner talks to somebody else and asked not to be heard (<see cref="Standing.Rests"/>). Their next words with the name or the key end it.</summary>
    public bool LeftAlone { get; internal set; }

    /// <summary>
    /// Words for Mega, or a fact to keep or to forget. "Mega, ..." names whom it is for, also in a call, and touches nothing on the PC. What is kept
    /// for good comes from a quiet room or with the name.
    /// </summary>
    private bool Direct(Said said)
    {
        var fact = true;
        Func<string> does;
        if (said.Sure) LeftAlone = false;
        if (Core.Mega.Call(said.Text) is { } call) { fact = false; does = () => Calls(call.Ask, call.Task); }
        else if (said.Near != Nearby.Sound && Standing.Hushes(said.Text)) (fact, does) = (false, Hush);
        else if (Standing.Rests(said.Text)) (fact, does) = (false, () => { LeftAlone = true; return "OK, I ignore everything until you say “Onyx”."; });
        else if (!said.Sure && said.Near != Nearby.Quiet) return false;
        else if (settings.Rules.Contains(Standing.Quieter) && Standing.Speaks(said.Text)) (fact, does) = (false, () => { settings.DropRule(Standing.Quieter); return $"OK, I talk again.{Unsaved}"; });
        else if (Lasting.Fact(said.Text) is { } news) does = () => Keep(news);
        else if ((JustKept(said.Text) ?? (Lasting.Gone(said.Text, settings.Facts) is { } n ? settings.Facts[n] : null)) is { } old) does = () => { settings.DropFact(old); newest = null; return $"Forgotten: {old}.{Unsaved}"; };
        else return false;
        var j = Make(said);
        (j.Reply, j.Fact, j.Mark.Lane, j.Times) = (does, fact, "instant", heardAt);
        early = null; Forget();
        Go(j);
        return true;
    }

    private IEnumerable<JobLine> MegaLine() => mega is { } m ? new[] { new JobLine("Mega", Doing.Working, m.Now) } : Array.Empty<JobLine>();

    // ---- facts -------------------------------------------------------------------------------------------------

    /// <summary>The fact that was kept a moment ago. "Forget that" is about it.</summary>
    private (string Fact, long At)? newest;

    private string? JustKept(string text) => newest is { } f && Recently(f.At) && !Running && Question is null && Lasting.Takes(text) && settings.Facts.Contains(f.Fact) ? f.Fact : null;

    private string Keep(string fact)
    {
        if (Lasting.Refused(fact) is { } no) return no;
        fact = Recall.Clean(fact);
        settings.AddFact(fact); newest = (fact, clock.ElapsedMilliseconds);
        return $"I'll remember: {fact}.{Unsaved}";
    }

    /// <summary>What the owner has to know with it when the disk did not take what they asked to have kept.</summary>
    private string Unsaved => settings.Trouble is { } trouble ? $" But only until Onyx closes. {trouble}" : "";

    // ---- Mega --------------------------------------------------------------------------------------------------

    private string Calls(MegaAsk ask, string task)
    {
        switch (ask)
        {
            case MegaAsk.Status: return HowFar();
            case MegaAsk.Stop:
                if (mega is not { } m) return "Mega is not working on anything.";
                EndMega("stopped");
                return "Stopped Mega." + (m.Files.Count > 0 ? $" What they wrote so far stays: {string.Join(", ", m.Files)}." : "");
            case MegaAsk.Show:
                // Asked of the wall again: the list of its files lies on the disk.
                if (Tasks().LastOrDefault(t => t.Files.Count > 0)?.Files[^1] is not { } name || new MegaGate(Settings.Shared).Place(name) is not { } file || !File.Exists(file)) return "Mega has written no file yet.";
                ShowFile(file);
                return $"Here is {name}.";
            default: return Hand(task);
        }
    }

    private string HowFar()
    {
        static string Many(int n, string what) => $"{n} {what}{(n == 1 ? "" : what.EndsWith("ch", StringComparison.Ordinal) ? "es" : "s")}";
        if (mega is not { } m) return Tasks().LastOrDefault() switch { { Answer: { } said } => "Mega is done. " + Core.Mega.Report(said).Say, { End: "stopped" } => "You stopped Mega.", { End: "failed" } => "Mega did not get to the end of its last task.", _ => "Mega is not working on anything." };
        var minutes = (int)m.Clock.Elapsed.TotalMinutes;
        var did = new[] { m.Searches > 0 ? Many(m.Searches, "search") : "", m.Pages > 0 ? Many(m.Pages, "page") + " read" : "", m.Files.Count > 0 ? "writing " + m.Files[^1] : "" }.Where(d => d.Length > 0).ToList();
        return $"Mega has worked for {(minutes < 1 ? "less than a minute" : Many(minutes, "minute"))}: {(did.Count == 0 ? "still thinking" : string.Join(", ", did))}.";
    }

    /// <summary>The owner's words go to Mega: more of the task that runs, or a new one.</summary>
    private string Hand(string task)
    {
        if (Core.Mega.Secret(task)) return "There is a password or a code in that, so I don't pass it on to Mega.";
        if (mega is not null && Tasks()[^1].Asked.Any(a => Router.Key(a) == Router.Key(task))) return "Mega is already on it.";
        var worker = mega is null ? Worker() : null;
        if (mega is null && worker is null) return "Mega is not here.";
        var (with, without, nothing) = Fetch(task);
        if (nothing) return without.TrimStart();
        if (mega is { } runs)
        {
            var now = Tasks()[^1];
            Note(now with { Asked = now.Asked.Append(task).ToList() }, true);
            runs.Worker.Add(task + with);
            return "Told Mega." + without;
        }
        var before = Core.Mega.Known(settings.Facts) + Core.Mega.Before(Tasks());
        Note(new MegaTask(DateTime.Now, new[] { task }, null, Array.Empty<string>()), false);
        Works(mega = new(worker!), before + "The owner says now: ", task + with);
        return "Mega is on it." + without;
    }

    private IMega? Worker()
    {
        var system = Core.Mega.Instructions(settings.Words, settings.Rules, settings.Wit);
        if (MakeMega is not null) return MakeMega(system);
        // Never the real one beside a scripted AI.
        return makeBrains is not null ? null : RealMega(BrainFolder, system, settings.Model is { Kind: ModelKind.Claude, Paid: true } paid ? Key(paid) : null);
    }

    /// <param name="executable">What a check starts in place of claude.exe.</param>
    internal static MegaSession RealMega(string prompts, string system, string? key, string? executable = null) => new(Settings.Shared, prompts, system, key, executable, start: HumanVoice.Launch);

    /// <summary>The step "mega" of the quick AI. Mega gets the owner's words and never the AI's, which can hold what stood on the screen.</summary>
    private string HandOver(Job j, string words)
    {
        if (j.Handed) return "Mega has it already";
        j.Handed = true;
        return "handed over: " + Hand(new[] { j.Text }.Concat(j.Words).FirstOrDefault(w => Asked.Own(words, w)) is null ? j.Whole : words);
    }

    private async void Works(Errand m, string before, string said)
    {
        string? report = null, failure = null;
        try
        {
            await foreach (var news in m.Worker.Work(before, said, m.Cts.Token))
            {
                if (mega != m) return;
                switch (news.Did)
                {
                    case MegaDid.Done: report = news.What; break;
                    case MegaDid.Search: m.Searches++; m.Now = "searching, " + m.Searches; break;
                    case MegaDid.Page: m.Pages++; m.Now = $"reading {news.What}, page {m.Pages}"; break;
                    case MegaDid.Read: m.Now = "reading " + news.What; break;
                    case MegaDid.Wrote:
                        m.Files.Remove(news.What); m.Files.Add(news.What); m.Now = "writing " + news.What;
                        Note(Tasks()[^1] with { Files = m.Files.ToList() }, true);
                        break;
                    // No word of why: that can hold an address or a name.
                    case MegaDid.Refused: AppLog.Info("mega", "refused: " + news.What.Split(':')[0]); break;
                }
                if (Lines.Count > 0) Draw(); else if (hide is null && Visible) Calm();
            }
            if (report is null) failure = "Mega stopped without a report.";
        }
        catch (OperationCanceledException) { return; }
        catch (BrainError e) { failure = e.Message; }
        catch (Exception e) { Native.Log("mega", e); failure = "Mega stopped. Tell them to go on."; }
        // Here its program has ended, however that came. The copies of a newer task stay.
        finally { if (mega is null || mega == m) Clears(); }
        if (mega != m) return;
        AppLog.Info("mega", $"{(failure is null ? "done" : "failed")} after {(int)m.Clock.Elapsed.TotalSeconds} s: {m.Searches} searches, {m.Pages} pages, {m.Files.Count} files");
        mega = null;
        var asked = string.Join(". Then they said: ", Tasks()[^1].Asked);
        Note(Tasks()[^1] with { Answer = report, End = failure is null ? "done" : "failed" }, true);
        // It waits until the owner has finished talking, and for a while until the open question is answered.
        for (var waits = Stopwatch.StartNew(); Listening || voiced || Question is not null && waits.ElapsedMilliseconds < limits.AskedMs;) await Task.Delay(100);
        var (say, wish) = failure is null ? Core.Mega.Report(report!) : (failure, null);
        // "Read me what it found" is about this one now.
        talk.Add((clock.ElapsedMilliseconds, null, new Done(++count, "(to Mega) " + asked, "", m.Files.Select(f => $"Mega wrote {f} in {Settings.Shared}").ToList(), "Mega: " + say, failure is null ? "done" : "failed")));
        (left, reportedAt) = (null, clock.ElapsedMilliseconds);
        if (failure is not null) { Finish(say, failed: true); Told?.Invoke(Tell.Failure, say); _ = AsksAgain(say); return; }
        Finish(OfMega + say); Answered(OfMega + say, say); _ = AsksAgain(say);
        if (wish is null) return;
        // Only a proposal. It is read as a question of Onyx, and none of its words are the owner's, so every step it leads to meets the same gates as always.
        var j = Make(new Said(asked, false, Near: Nearby.Quiet));
        j.Spoke.Clear(); j.Ended = true;
        asks.Add(($"Mega wants me to do this: {Prompt.Quote(wish, 300)}. Shall I?", j));
        if (asks.Count > 1) Draw(); else AskNext();
    }

    private void EndMega(string end)
    {
        if (mega is not { } m) return;
        mega = null; m.Cts.Cancel();
        Note(Tasks()[^1] with { End = end }, true);
        Draw();
    }

    /// <summary>"Stop everything" ends Mega too. A bare "stop" is for what is done at the screen, and for Mega when there is nothing.</summary>
    private bool StopsMega(Said said)
    {
        if (mega is null || (!said.Sure && said.Near != Nearby.Quiet)) return false;
        var alone = !Running && Question is null;
        if (!alone && !Core.Mega.All(said.Text)) return false;
        EndMega("stopped");
        if (alone) Finish("Stopped Mega");
        return alone;
    }

    /// <summary>After a restart: a task that was cut off begins again, once, with what it had written.</summary>
    private void GoesOn()
    {
        if (mega is null) Clears();
        if (mega is not null || Tasks().LastOrDefault() is not { End: null, Again: false } cut || (DateTime.Now - cut.At).TotalHours > 24 || Worker() is not { } worker) return;
        var before = Core.Mega.Known(settings.Facts) + Core.Mega.Before(Tasks().SkipLast(1).ToList());
        Note(cut with { Again = true }, true);
        mega = new(worker);
        mega.Files.AddRange(cut.Files);
        var asked = string.Join(". Then they said: ", cut.Asked);
        Works(mega, before + "You were cut off in the middle of this, so look at what is in your folder already and finish it. The owner said: ", asked + Fetch(asked).With);
        Finish("Mega goes on where it was cut off");
    }

    // ---- the files it may read ---------------------------------------------------------------------------------

    /// <summary>
    /// Copies the files that the owner names into Mega's folder, since it sees no other. Only from the desktop, the documents and the downloads
    /// themselves. What it may not have is left out: Mega and the owner hear of it, and the rest is done.
    /// </summary>
    /// <returns>For Mega; for the owner; and whether nothing is left to do without that file.</returns>
    private static (string With, string Without, bool Nothing) Fetch(string task)
    {
        var (files, left) = (new List<string>(), new List<(string Name, string Why)>());
        try
        {
            var there = Settings.Shelves.Where(Directory.Exists).SelectMany(s => new DirectoryInfo(s).EnumerateFiles("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }).Take(5000)).ToList();
            foreach (var name in MegaFiles.Named(task, there.Select(f => f.Name)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var f = there.First(f => f.Name == name);
                try { if ((f.LinkTarget is not null ? $"{name} is only a link, so Mega does not get it." : MegaFiles.Problem(name, f.Length, () => File.ReadAllText(f.FullName))) is { } no) left.Add((name, no)); else files.Add(Copy(f)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("mega file", e); left.Add((name, $"I could not read {name} for Mega. It may be open somewhere.")); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("mega file", e); left.Add(("the files", "I could not look for your files.")); }
        var with = (files.Count == 0 ? "" : $"\n(Onyx copied for you: {string.Join(", ", files.Select(f => $"{MegaGate.Handed}/{f}"))})") + (left.Count == 0 ? "" : $"\n(You do not get: {string.Join(", ", left.Select(l => l.Name))}. Do the rest without.)");
        return (with, left.Count == 0 ? "" : " " + left[0].Why + (left.Count > 1 ? $" The same goes for {string.Join(" and ", left.Skip(1).Select(l => l.Name))}." : ""), files.Count == 0 && left.Count == 1 && MegaFiles.Only(task, left[0].Name));
    }

    /// <summary>A copy that Onyx made in Mega's folder. When its time is another one, somebody made it theirs. Null: it was cut off while it was made.</summary>
    private sealed record Copied(string Name, DateTime? Written);
    /// <summary>A list of its own: the tasks can be taken out of the history, and the copies have to go all the same.</summary>
    private static string CopiesFile => Path.Combine(Settings.LocalFolder, "memory", "handed.bin");

    private static string Copy(FileInfo from)
    {
        var (place, name) = (new MegaGate(Settings.Shared), from.Name);
        string To() => place.Place($"{MegaGate.Handed}/{name}") ?? throw new IOException("no name for a file of Mega's");
        // What lies there is not for Onyx to write over.
        for (var n = 2; File.Exists(To()); n++) name = $"{Path.GetFileNameWithoutExtension(from.Name)} ({n}){from.Extension}";
        Directory.CreateDirectory(Path.GetDirectoryName(To())!);
        // First on the list, so that none is forgotten when the PC goes out here.
        var before = Unseal<List<Copied>>(CopiesFile);
        Seal(CopiesFile, before.Append(new(name, null)).ToList());
        // Not CopyTo: that would keep "read only", and such a copy cannot be deleted.
        File.WriteAllBytes(To(), File.ReadAllBytes(from.FullName));
        Seal(CopiesFile, before.Append(new(name, File.GetLastWriteTimeUtc(To()))).ToList());
        return name;
    }

    /// <summary>Takes Onyx's copies out of Mega's folder: that one can go to the cloud. What cannot be deleted yet stays on the list for the next time.</summary>
    private static void Clears()
    {
        var copies = Unseal<List<Copied>>(CopiesFile);
        if (copies.Count == 0) return;
        try
        {
            var place = new MegaGate(Settings.Shared);
            Seal(CopiesFile, copies.Where(c =>
            {
                try { if (place.Place($"{MegaGate.Handed}/{c.Name}") is { } file && File.Exists(file) && (c.Written is null || File.GetLastWriteTimeUtc(file) == c.Written)) File.Delete(file); return false; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("mega copy", e); return true; }
            }).ToList());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("mega copy", e); }
    }

    // ---- what it did before ------------------------------------------------------------------------------------

    private const int MostTasks = 30;
    private static string TaskFile => Path.Combine(Settings.LocalFolder, "memory", "mega.bin");
    private List<MegaTask>? tasks;

    /// <summary>Oldest first. On the disk Windows encrypts them for this user, as <see cref="Memory"/> does.</summary>
    private List<MegaTask> Tasks() => tasks ??= Unseal<List<MegaTask>>(TaskFile);

    private static T Unseal<T>(string file) where T : new()
    {
        try { if (File.Exists(file)) return JsonSerializer.Deserialize<T>(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { Native.Log("mega memory", e); }
        return new();
    }

    private static void Seal<T>(string file, T what)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(what), null, DataProtectionScope.CurrentUser));
        File.Move(file + ".tmp", file, true);
    }

    /// <param name="same">It takes the place of the newest one.</param>
    private void Note(MegaTask task, bool same)
    {
        var all = Tasks();
        if (same && all.Count > 0) all[^1] = task; else all.Add(task);
        if (all.Count > MostTasks) all.RemoveAt(0);
        KeepTasks();
    }

    private bool Forgets(Predicate<MegaTask> which)
    {
        // The one that runs now goes on, and is kept again with its end.
        if (Tasks().RemoveAll(t => which(t) && !(mega is not null && t == Tasks()[^1])) == 0 || KeepTasks()) return true;
        Finish("That could not be deleted from the disk. Try again.", failed: true);
        return false;
    }

    private bool KeepTasks()
    {
        try { Seal(TaskFile, Tasks()); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("mega memory", e); return false; }
    }
}
