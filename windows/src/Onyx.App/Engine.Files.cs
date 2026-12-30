using System.Diagnostics;
using System.IO;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Files and folders without the mouse: find, zip, recycle, delete for good, open, and give to an upload. Every path is a real one that <see cref="Reach"/> allows.
/// Nothing goes for good before the owner heard the whole path with its size, and said "do it" with the name or on the talk key (<see cref="Erases"/>).
/// </summary>
internal sealed partial class Engine
{
    /// <summary>What is to go for good, as the owner was told. A yes counts for exactly this.</summary>
    private sealed class Doom(string path, bool folder, Disk.Contents holds, string question, string aloud)
    {
        public string Path => path;
        public bool Folder => folder;
        public Disk.Contents Holds => holds;
        public string Question { get; private set; } = question;
        public string Aloud { get; private set; } = aloud;
        /// <summary>What is told before the question.</summary>
        public void First(string words) => (Question, Aloud) = (words + " " + Question, words + " " + Aloud);
        /// <summary>When the owner was told to the end, in <see cref="Stopwatch"/> ticks. 0: not yet.</summary>
        public long ToldAt;
    }

    private sealed partial class Job
    {
        /// <summary>What it did with files, in sentences for the owner. The AI's words come after them.</summary>
        public readonly List<string> Filed = new();
        /// <summary>The steps behind <see cref="Filed"/>.</summary>
        public int FileSteps;
        /// <summary>The last of these steps that did not work, for when the AI says nothing about it.</summary>
        public string? Unfiled;
        /// <summary>Its question is about deleting this for good.</summary>
        public Doom? Doom;
        /// <summary>The owner agreed to it, and that is all this request does.</summary>
        public Doom? Doomed;
        /// <summary>What could not be zipped, with the reason. Nobody deletes it in this request.</summary>
        public readonly Dictionary<string, string> NoZip = new();
        /// <summary>What the owner said since it began, whichever request that went to.</summary>
        public readonly List<string> Spared = new();
        /// <summary>They took back the yes to <see cref="Doomed"/>.</summary>
        public volatile bool Halts;
        /// <summary>Its question is whether this one is meant, as nobody named it, and whether it would be deleted.</summary>
        public (string Path, bool Gone)? Offer;
    }

    /// <summary>What Onyx made or showed last for the owner. "Delete it" is about that.</summary>
    private (string Path, long At)? handled;
    /// <summary>The owner said yes to <see cref="Job.Offer"/>. It counts for the request that this yes began.</summary>
    private (string Path, bool Gone, long At)? agreed;
    /// <summary>The step that was left out last, and for an upload the window. A "do it" after it is for this one, not for any other that the AI thinks of then.</summary>
    private (string Path, string To)? leftOut;
    /// <summary>Those that the last "Which one?" was about.</summary>
    private IReadOnlyList<string> choices = Array.Empty<string>();
    /// <summary>How long a yes to deleting for good is waited for.</summary>
    internal long DoomMs { get; set; } = 30_000;
    /// <summary>How long a name is looked for.</summary>
    internal int SearchMs { get; set; } = 2000;

    private bool Known(string path) => handled is { } k && Recently(k.At) && k.Path.Equals(path, StringComparison.OrdinalIgnoreCase);
    private bool Agreed(Job j, string path, bool gone) => j.Asked is not null && agreed is { } k && k.Gone == gone && Recently(k.At) && k.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || Granted(j, path, gone);
    private bool Granted(Job j, string path, bool gone, string? to = null) => leftOut is { } l && l.Path == path && (to is null || l.To == to) && j.ForStep is { } n && n.What.StartsWith($"{(gone ? "delete" : "give")} {Path.GetFileName(path)}", StringComparison.Ordinal) && AgreedTo(j, n);
    private Unasked LeftOut(string path, string to, Verdict.Needs step) { leftOut = (path, to); return new(step); }

    /// <summary>What the owner was told last. A yes is about that.</summary>
    private string? toldLast;
    /// <summary>It waits behind another text of the voice, so the owner cannot mean it yet. Null: nothing does.</summary>
    public string? Unheard { get; set; }
    /// <summary>When Mega's last report was told. A yes after it is not for an older step or draft.</summary>
    private long reportedAt = -1;
    /// <summary>When the talk key went down for words that did not come yet. 0: it did not.</summary>
    private long pressedAt;

    // ---- the yes -----------------------------------------------------------------------------------------------

    /// <summary>The question as it is told. For what goes for good the time begins.</summary>
    private string Telling(string question)
    {
        if (Dooming is { } doom) doom.ToldAt = Stopwatch.GetTimestamp();
        return Asking ?? question;
    }

    /// <summary>What the open question would delete for good. Null: it is about something else.</summary>
    private Doom? Dooming => Question is { } q && asks[0].Job.Doom is { } doom && doom.Question == q ? doom : null;
    /// <summary>The open question is about deleting something. A sign of the hand never answers that: nobody can tell whose hand it is.</summary>
    public bool AsksToDelete => Question is not null && (Dooming is not null || asks[0].Job.Offer is not null);
    /// <summary>The open question as it is told.</summary>
    public string? Asking => Dooming?.Aloud ?? Question;

    /// <summary>The voice reads this out, and only when it is <paramref name="over"/> the owner was told. False: it is no question about deleting for good.</summary>
    public bool Reads(string text, bool over)
    {
        if (Dooming is not { } doom || doom.Aloud != text) return false;
        doom.ToldAt = over ? Stopwatch.GetTimestamp() : 0;
        return true;
    }

    /// <summary>"Keep the test folder" while the AI thinks or while it is counted, whichever request the words go to.</summary>
    private void Holds(string words)
    {
        foreach (var j in jobs)
        {
            j.Spared.Add(words);
            if (j.Doomed is { } doom && (Filing.Keeps(words, Path.GetFileName(doom.Path)) || OpenTalk.Corrects(words) || Which.Offs(words))) j.Halts = true;
        }
    }
    /// <summary>They want to keep it, or a folder around it.</summary>
    private static bool Held(Job j, string path) => path.Split('\\').Any(part => j.Spared.Exists(w => Filing.Keeps(w, part)));

    /// <summary>
    /// "Do it" after the question whether something shall go for good. It counts from the owner alone: with the name, with the talk key or typed, begun after they
    /// were told, and within <see cref="DoomMs"/>. No AI is asked, and no other yes of any kind comes here.
    /// </summary>
    private bool Erases(Said said, bool byHand)
    {
        Holds(said.Text);
        if (Question is not { } question || asks[0].Job is not { } j) return false;
        var agrees = Asked.Agrees(said.Text) || Filing.DoIt(said.Text);
        var offers = j.Offer is { } o && question.EndsWith(Offered(o.Path, o.Gone), StringComparison.Ordinal);
        // Something else was told since, and the yes can be about that.
        if ((offers || Dooming is not null) && agrees && said.Sure && toldLast != Asking) { AskNext(); return true; }
        if (over.Question == Asking && agrees && (toldLast == over.Told || Unheard == Asking)) { AskNext(); return true; }
        if (offers && agrees && said.Sure) agreed = (j.Offer!.Value.Path, j.Offer.Value.Gone, clock.ElapsedMilliseconds);
        if (Dooming is not { } doom) return false;
        // "No, zip it first" is more than a no, and for the AI.
        if (OpenTalk.Refuses(said.Text) && Router.Key(said.Text).Split(' ').Length <= 2) { Drop(); return true; }
        if (!agrees) return false;
        // Anybody in the room or in a call can say it. The question stays.
        if (!said.Sure) return true;
        // When they began. The words of a key began after it went down. 0: nobody knows, so it was not now.
        var from = byHand ? Stopwatch.GetTimestamp() : heardAt?.Voice ?? (said.OpenMic ? 0 : pressedAt);
        if (from != 0 && doom.ToldAt != 0 && Stopwatch.GetElapsedTime(doom.ToldAt, from).TotalMilliseconds > DoomMs)
        {
            asks.RemoveAt(0);
            Finish("That was too long ago, so I deleted nothing. Ask me again.", failed: true);
            Told?.Invoke(Tell.Failure, "That was too long ago, so I deleted nothing. Ask me again.");
            AskNext();
            return true;
        }
        // "Yes" alone is said to everybody, and words from before the question were not about it.
        if (!Filing.DoIt(said.Text) || doom.ToldAt == 0 || from < doom.ToldAt) { AskNext(); return true; }
        asks.RemoveAt(0); j.Answered = true;
        var next = Make(said);
        (next.Doomed, next.Mark.Lane, next.Times, next.Asked) = (doom, "instant", heardAt, (question, j.Whole));
        early = null; Forget();
        Go(next);
        AskNext();
        return true;
    }

    /// <summary>Deletes for good what the owner agreed to, when it is still the same.</summary>
    private async Task Erase(Job j, Doom doom)
    {
        var (reach, token, name) = (Disk.Reach(settings), j.Token, Path.GetFileName(doom.Path));
        Show(j, $"Deleting {name}");
        var said = await Task.Run(() => Barred(reach, doom.Path) is { } no ? $"I deleted nothing: {no}." : !Disk.Read(doom.Path, token).Same(doom.Holds) ? $"{name} has changed since I asked, so I deleted nothing. Ask me again." : null);
        await Quiet(j);
        if (j.Halts) said ??= $"You said something else, so I deleted nothing. {name} is still there.";
        token.ThrowIfCancellationRequested();
        said ??= await Task.Run(() =>
        {
            j.Risked = true;
            var stayed = Disk.Erase(doom.Holds, () => token.IsCancellationRequested || j.Halts);
            if (stayed.Count == 0 && !Path.Exists(doom.Path)) return $"Deleted {name} for good: {doom.Holds.Size()}, from {Filing.Place(doom.Path, reach.Home)}.";
            var left = doom.Holds.Files.Count(File.Exists);
            var which = string.Join(", ", stayed.Take(3).Select(s => $"{Path.GetFileName(s.Path)}, {s.Why}")) + (stayed.Count > 3 ? $", and {stayed.Count - 3} more" : "");
            return $"{name} is not all gone: deleted {doom.Holds.Files.Count - left} of {doom.Holds.Files.Count} files for good. What stayed: {which}.";
        });
        handled = null;
        // The owner hears it also when they stopped it half way.
        if (j.Ended) { Finish(said, longer: true); Told?.Invoke(Tell.Failure, said); return; }
        j.Acted();
        Show(j, said); j.Mark.Said = true;
    }

    // ---- which one ---------------------------------------------------------------------------------------------

    private static string? Barred(Reach reach, string path) => reach.Refuse(path) ?? (!Path.Exists(path) ? "it is not there any more" : !Disk.Straight(path) ? "a link leads there, and I only touch the real place" : null);

    /// <summary>The one file or folder that is meant. Several are a question, and so is one that the owner did not name when that matters.</summary>
    private async Task<(string Path, bool Folder)?> Meant(Job j, Step.File f, Reach reach)
    {
        var (words, token, gone) = (j.Words, j.Token, f.Do is "bin" or "erase");
        var whole = Path.IsPathFullyQualified(f.Name) ? f.Name.TrimEnd('\\') : null;
        var name = whole is null ? f.Name.Trim('\\', '/') : Path.GetFileName(whole);
        if (whole is null && name.IndexOfAny(new[] { '\\', '/' }) >= 0) name = name[(name.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        if (name.Length == 0) throw new Refused("That is a whole drive, and I leave it alone.");
        // Not even looked at: another PC, which would learn who asks, and a drive that is not theirs.
        if (whole is not null && (whole.Length < 4 || !char.IsAsciiLetter(whole[0]) || whole[1] != ':' || Path.GetFullPath(whole) != whole || !reach.Drives.Append(reach.Home).Any(r => Core.Reach.In(whole, r)))) throw new Refused($"I leave {name} alone: that is not on a drive of yours.");
        if (whole is not null && reach.Closed(whole) is { } closed) throw new Refused($"I leave {name} alone: {closed}.");
        // Others that the words name count too: "clinic photos old" is not "clinic photos".
        var longer = words.Take(2).ToList();
        var (found, late) = await Task.Run(() => Disk.Search(reach, (n, folder) => Filing.Same(name, n, folder) || Filing.Compact(n).Length > Filing.Compact(name).Length && longer.Any(w => Filing.Names(w, n, folder)), token, SearchMs), token);
        var all = found.Where(p => Filing.Same(name, Path.GetFileName(p.Path), p.Folder)).ToList();
        if (whole is not null && Path.Exists(whole) && !all.Exists(p => p.Path.Equals(whole, StringComparison.OrdinalIgnoreCase))) all.Add((whole, Directory.Exists(whole)));
        if (f.Do == "give") all.RemoveAll(p => p.Folder);
        if (all.Count == 0) throw new Miss($"I found no {(f.Do == "give" ? "file" : "file or folder")} called {name} on the desktop, in documents, downloads, the home folder or the first levels of the drives{(late ? ", but I could not look everywhere in time" : "")}.");
        // With its ending said, "report.pdf" is not report.docx.
        if (all.FindAll(p => Path.GetFileName(p.Path).Equals(name, StringComparison.OrdinalIgnoreCase) && Path.HasExtension(name) && !p.Folder) is { Count: > 0 } exact) all = exact;
        var other = false;
        if (words.Select(w => Filing.Folders(Filing.Without(w, name, true))).FirstOrDefault(k => k is not null) is { } kind) { if (all.FindAll(p => p.Folder == kind) is { Count: > 0 } kinds) all = kinds; else other = true; }
        var there = all;
        foreach (var w in words)
        {
            var near = Filing.There(all.Select(p => p.Path).ToList(), w);
            if (near.Count == all.Count) continue;
            there = all.FindAll(p => near.Contains(p.Path));
            break;
        }
        if (there.Count == 0) throw new Miss($"{name} is not there. It is in " + string.Join(" and in ", all.Take(3).Select(p => Filing.Place(p.Path, reach.Home))) + ".");
        // The AI took one of those that the owner was asked about, or it is what "it" means.
        if (there.Count > 1 && there.Find(p => j.Asked is not null && choices.Contains(p.Path) && p.Path.Equals(whole, StringComparison.OrdinalIgnoreCase) || Agreed(j, p.Path, gone) || Known(p.Path) && words.Count > 0 && Filing.Points(words[0])) is { Path: not null } one) there = new() { one };
        if (there.Count > 1)
        {
            choices = there.Select(p => p.Path).ToList();
            var places = there.Take(4).Select(p => (p.Folder == there[0].Folder ? "" : p.Folder ? "the folder " : "the file ") + (Path.GetFileName(p.Path) == Path.GetFileName(there[0].Path) ? "" : Path.GetFileName(p.Path) + " ") + "in " + Filing.Place(p.Path, reach.Home));
            Asks(j, $"I found {there.Count} called {name}: {string.Join(", or ", places)}. Which one?");
            return null;
        }
        var it = there[0];
        var called = Path.GetFileName(it.Path);
        if (!gone && f.Do != "give" || Agreed(j, it.Path, gone) || gone && (Barred(reach, it.Path) ?? Unzipped(j, it.Path)) is not null) return it;
        var better = found.FirstOrDefault(p => Filing.Compact(Path.GetFileName(p.Path)).Contains(Filing.Compact(name), StringComparison.Ordinal) && !all.Contains(p) && longer.Any(w => Filing.Names(w, Path.GetFileName(p.Path), p.Folder)));
        var known = Known(it.Path);
        if (better.Path is null && !(gone && (late || other)) && (f.Do == "give" ? words.Any(w => Filing.Names(w, called, it.Folder) || known && Filing.Points(w)) : Filing.Dooms(words, called, it.Folder, known, j.Asked is not null))) return it;
        // A name that was misheard, or one that only stands on the screen.
        if (gone && !Filing.Wished(words) && j.Granted != Act.Remove) return it;
        j.Offer = (it.Path, gone);
        var why = gone && other ? $"{called} is a {(it.Folder ? "folder" : "file")}." : gone && late ? $"I could not look everywhere in time, so there may be another {called}."
            : better.Path is null && words.Any(w => Filing.Said(w, called, it.Folder)) ? $"I am not sure that you mean {called} itself." : $"You did not say {called}.";
        Asks(j, $"{why} {Offered(it.Path, gone)}");
        return null;
    }

    private static string Offered(string path, bool gone) => gone ? $"Shall I delete {path}?" : $"Do you mean {path}?";

    private static void Asks(Job j, string question)
    {
        j.Question = string.Join(' ', j.Filed.Append(question));
        j.Mark.Asked = true;
    }

    // ---- the steps ---------------------------------------------------------------------------------------------

    /// <summary>One step on a file or folder. It needs no window, so the screen stays the owner's. A question for the owner ends the request (<see cref="Job.Question"/>).</summary>
    private async Task<bool> Files(Job j, Step.File f)
    {
        await Release(j);
        await Quiet(j);
        if (j.Corrected) return false;
        string? at = null;
        var token = j.Token;
        var reach = await Task.Run(() => Disk.Reach(settings), token);
        Show(j, f.Do switch { "zip" => "Zipping ", "give" => "Handing over ", "bin" or "erase" => "Looking up ", _ => "Finding " } + Native.Prefix(f.Name, 40));
        try
        {
            if (await Meant(j, f, reach) is not var (path, folder)) return true;
            var (name, place) = (Path.GetFileName(path), Filing.Place(path, reach.Home));
            var gone = f.Do is "bin" or "erase";
            at = path;
            // Before anything is counted, so that nobody hears of what they did not ask for.
            if (gone && (Strict(j, Act.Remove) || !(Agreed(j, path, true) || Filing.Wished(j.Words)))) throw LeftOut(path, "", new(Act.Remove, $"delete {name}"));
            if (f.Do is not ("find" or "show") && Barred(reach, path) is { } no) throw new Refused($"I leave {name} alone: {no}.");
            if (f.Do == "show")
            {
                // Opening one of these starts a program, so its folder shows instead.
                var opens = folder || Filing.Shows(name);
                token.ThrowIfCancellationRequested();
                desk.Shell(opens ? path : Path.GetDirectoryName(path)!);
                Done(opens ? $"Opened {name}." : $"Opened the folder of {name}. It is a program or a page, so I did not start it.", path);
                return true;
            }
            // It holds right before the deed: they can speak while it is counted, and the AI has not read that.
            async Task<bool> Free()
            {
                await Quiet(j);
                if (Held(j, path)) throw new Refused($"I left {name} alone, as you said.");
                token.ThrowIfCancellationRequested();
                return !j.Corrected && !j.Added.Skip(j.Told).Any(a => a.Sure);
            }
            if (gone && Unzipped(j, path) is { } both) throw new Refused(both);
            if (f.Do == "give")
            {
                var window = j.Home?.Hwnd ?? 0;
                var title = desk.Title(desk.Main(window));
                if (!Granted(j, path, false, title) && !j.Words.Any(w => Filing.Uploads(Filing.Without(w, name, false), title))) throw LeftOut(path, title, new(Act.Send, $"give {name} to {Native.Prefix(title, 40)}", ByName: true));
                if (!await Free()) return false;
                if (Filing.Withheld(j.Spared, name)) throw new Refused($"I did not give {name}, as you said.");
                j.Risked = true;
                if (await desk.Give(path, window, token) is { } not) throw new Miss($"{name} was not given: {not}.");
                Done($"Gave {name} to the upload.", path);
                j.Moved = true;
                return true;
            }
            var holds = await Task.Run(() => Disk.Read(path, token), token);
            var links = holds.Links.Count == 0 ? "" : $" I left out {holds.Links.Count} link{(holds.Links.Count == 1 ? "" : "s")} to other places.";
            if (f.Do == "find") { Done(folder ? $"{name} is a folder in {place}: {holds.Size()}." : $"{name} is in {place}: {holds.Size()}.", path); return true; }
            if (f.Do == "zip")
            {
                var title = Filing.Title(f.As) ?? (folder ? name : Path.GetFileNameWithoutExtension(name));
                var zip = await Task.Run(() => Disk.Zip(path, title, holds, reach, token), token);
                var made = Path.GetFileName(zip);
                j.NoZip.Remove(path);
                Done($"Zipped {name} into {made} in {place}: {holds.Size()}.{(made == title + ".zip" ? "" : $" {title}.zip was there already.")}{links}", zip);
                return true;
            }
            if (!await Free()) return false;
            if (Forever(j, name, folder, f.Do == "erase"))
            {
                if (holds.Links.Count > 0) throw new Refused($"{name} holds a link to another place, {Path.GetFileName(holds.Links[0])}, so I do not delete it for good. The Recycle Bin is possible.");
                if (holds.Files.Concat(holds.Folders).Any(p => Path.GetFileName(p).Equals(".git", StringComparison.OrdinalIgnoreCase))) throw new Refused($"{name} holds the history of a project, so I do not delete it for good. The Recycle Bin is possible.");
                if (holds.Shut > 0) throw new Refused($"Windows does not let me read all of {name}, so I cannot tell what would go. I deleted nothing.");
                // Without the words that count as a yes, as the microphone may hear this from the speakers.
                // The voice reads no long text to its end, so what was done before is left out then.
                string Say(string where, bool aloud) => string.Join(' ', (aloud && string.Concat(j.Filed).Length > 200 ? Enumerable.Empty<string>() : j.Filed).Append($"Delete for good {(folder ? "the folder" : "the file")} {where}: {holds.Size(aloud)}? {(Disk.Cloud(path) ? "It lies in OneDrive, so it goes from the cloud and from your other PCs too. " : "")}Nothing brings it back. Say “do it” with my name, or on the talk key."));
                j.Doom = new(path, folder, holds, Say(path, false), Say($"{name}, on {Filing.Aloud(Path.GetDirectoryName(path)!)}", true));
                (j.Question, j.Mark.Asked) = (j.Doom.Question, true);
                return true;
            }
            j.Risked = true;
            if (await Task.Run(() => desk.Recycle(path, holds.Bytes)) is { } why)
            {
                var now = Path.Exists(path) ? await Task.Run(() => Disk.Read(path, default)) : null;
                throw new Miss(now is not null && now.Files.Count == holds.Files.Count ? $"{name} was not deleted: {why}." : $"Only a part of {name} is in the Recycle Bin: {why}.");
            }
            Done($"{name} is in the Recycle Bin: {holds.Size()}, from {place}.", null);
            return true;
        }
        catch (Exception e) when (e is Miss or Refused)
        {
            if (f.Do == "zip" && at is not null) j.NoZip[at] = e.Message;
            j.Unfiled = e.Message;
            throw;
        }

        void Done(string said, string? path)
        {
            handled = path is null ? null : (path, clock.ElapsedMilliseconds);
            j.Unfiled = null; j.FileSteps++;
            j.Filed.Add(said);
            j.Trail.Add("done, and the owner is told: " + said + (path is null ? "" : $" Its path: {path}"));
            j.Acted(); Stamp(j, "acted");
        }
    }

    /// <summary>A second one that the plan wants gone. Only one is asked about, and the owner hears that the other stays.</summary>
    private static void Behind(Job j, string line)
    {
        if (j.Doom is not { } doom || Step.Parse(line) is not Step.File { Do: "bin" or "erase" } more || Filing.Same(more.Name, Path.GetFileName(doom.Path), doom.Folder)) return;
        doom.First($"{Path.GetFileName(more.Name.TrimEnd('\\'))} is not deleted, as I ask for one at a time.");
        j.Question = doom.Question;
    }

    private static string Unzipped(KeyValuePair<string, string> z) => $"{z.Value} {Path.GetFileName(z.Key)} was not deleted.";
    /// <summary>Why this stays: its zip failed, or that of a folder around it or in it.</summary>
    private static string? Unzipped(Job j, string path) => j.NoZip.Where(z => Core.Reach.In(path, z.Key) || Core.Reach.In(z.Key, path)).Select(Unzipped).FirstOrDefault();

    /// <summary>The owner said "permanently" about this, and not only as a part of its name.</summary>
    private static bool Forever(Job j, string name, bool folder, bool erase)
    {
        foreach (var w in j.Words)
        {
            if (Filing.Forever(Filing.Without(w, name, folder)) is { } good) return good;
            // What they said before this wish was about something else, unless this one only answers.
            if (Filing.Rids(w) && !(erase && j.Asked is not null)) return false;
        }
        return false;
    }

    /// <summary>What the owner hears at the end: first what was done with files, by the code that did it, then the AI's words when it did more than that.</summary>
    private static string? Filings(Job j, string? say)
    {
        // The AI may still believe in its zip.
        var told = j.Filed.Concat(j.NoZip.Select(z => Filing.Wished(j.Words) ? Unzipped(z) : z.Value)).ToList();
        if (told.Count == 0) return say ?? j.Unfiled;
        return string.Join(' ', told.Append(j.Mark.Steps > j.FileSteps || j.Unfiled is not null && j.NoZip.Count == 0 ? say ?? j.Unfiled ?? "" : "")).Trim();
    }
}
