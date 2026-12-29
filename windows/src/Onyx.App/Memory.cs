using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// What the owner said to Onyx, in %LocalAppData%\Onyx\memory\said.bin: one line for each request. Windows encrypts every line for this user
/// on this PC, as in <see cref="Secrets"/>. A line that is torn or was changed is left out, and the others still count.
/// </summary>
// shortcut: each line is sealed by itself, about 0.1 ms to open. Good for some 50,000 of them; past that seal them with one key.
internal sealed class Memory
{
    private static string File => Path.Combine(Settings.LocalFolder, "memory", "said.bin");

    private readonly object gate = new();
    private readonly string file = File;
    /// <summary>Oldest first.</summary>
    private List<Memo> all = new();
    private bool cleared;

    /// <summary>The lines of earlier runs are there. Until then only those of this run are.</summary>
    public Task Loaded { get; }
    public IReadOnlyList<Memo> All { get { lock (gate) return all.ToArray(); } }

    public Memory()
    {
        // What this run adds comes after this place, so nothing is read twice.
        long end = 0;
        try { if (System.IO.File.Exists(file)) end = new FileInfo(file).Length; } catch (Exception e) { Native.Log("memory", e); }
        Loaded = Task.Run(() => Load(end));
    }

    private void Load(long end)
    {
        try
        {
            string[] lines;
            lock (gate)
            {
                if (end == 0 || cleared) return;
                using var from = System.IO.File.OpenRead(file);
                var bytes = new byte[Math.Min(end, from.Length)];
                from.ReadExactly(bytes);
                lines = Lines(Encoding.ASCII.GetString(bytes));
            }
            var old = new List<Memo>(lines.Length);
            foreach (var line in lines) if (Open(line) is { } kept) old.Add(kept);
            // One that was deleted and came back stands at the end of the file.
            old = old.OrderBy(o => o.At).ToList();
            // Numbers below zero, so they are never those of a request of this run.
            for (int n = 0; n < old.Count; n++) { old[n] = old[n] with { Id = n - old.Count }; _ = old[n].Words; _ = old[n].Tells; }
            lock (gate) if (!cleared) all = old.Concat(all).ToList();
            AppLog.Info("memory", $"{old.Count} lines{(old.Count < lines.Length ? $", {lines.Length - old.Count} cannot be read" : "")}");
        }
        catch (Exception e) { Native.Log("memory", e); }
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    /// <summary>The end of a line is a checksum with a key, and no two are the same.</summary>
    private static string Key(string line) => line.Length < 24 ? line : line[^24..];

    private static string Seal(Memo kept) => Convert.ToBase64String(ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(kept), null, DataProtectionScope.CurrentUser));

    private static Memo? Open(string line)
    {
        try { return JsonSerializer.Deserialize<Memo>(ProtectedData.Unprotect(Convert.FromBase64String(line), null, DataProtectionScope.CurrentUser)) is { Said: not null } kept ? kept with { Key = Key(line) } : null; }
        catch (Exception e) when (e is CryptographicException or FormatException or JsonException) { return null; }
    }

    /// <summary>On the disk when it returns. A line begins with its line break, so one that was torn by a power cut ends there.</summary>
    public void Add(Memo kept)
    {
        try
        {
            var line = Seal(kept);
            lock (gate)
            {
                all.Add(kept with { Key = Key(line) });
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using var to = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
                to.Write(Encoding.ASCII.GetBytes("\n" + line));
                to.Flush(true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("memory", e); }
    }

    /// <summary>Takes one out of the file too. False: it is still there.</summary>
    public bool Forget(int id) => Change(() =>
    {
        if (all.Find(k => k.Id == id) is not { } kept) return;
        if (System.IO.File.Exists(file))
        {
            // A line that cannot be read stays: another day it may be.
            var temp = file + ".tmp";
            using (var to = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                foreach (var line in Lines(System.IO.File.ReadAllText(file)).Where(l => Key(l) != kept.Key)) to.Write(Encoding.ASCII.GetBytes("\n" + line));
                to.Flush(true);
            }
            System.IO.File.Move(temp, file, true);
        }
        all = all.Where(k => k.Id != id).ToList();
    });

    public bool Clear() => Change(() =>
    {
        foreach (var f in new[] { file, file + ".tmp" }) if (System.IO.File.Exists(f)) System.IO.File.Delete(f);
        (all, cleared) = (new(), true);
    });

    /// <summary>What was just taken out is there again, under its old numbers and dates. False: the disk has none of it.</summary>
    public bool Return(IReadOnlyList<Memo> back) => back.Count == 0 || Change(() =>
    {
        var lines = back.Select(k => (k, Line: Seal(k))).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var to = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            foreach (var (_, line) in lines) to.Write(Encoding.ASCII.GetBytes("\n" + line));
            to.Flush(true);
        }
        all = all.Concat(lines.Select(l => l.k with { Key = Key(l.Line) })).OrderBy(k => k.At).ToList();
    });

    private bool Change(Action change)
    {
        try { lock (gate) change(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("memory", e); return false; }
    }
}
