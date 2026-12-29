using System.Diagnostics;
using System.IO;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary><c>--recall folder</c>: how long the memory of 1,000 to 50,000 made-up requests takes to open, to search and to grow, encrypted on the disk as always.</summary>
internal static class RecallBench
{
    private static readonly string[] Who = { "Omar", "Sara", "Huda", "Maiz", "my manager", "the landlord", "my sister", "the garage" }, What = { "parcel", "invoice", "holiday", "meeting", "garden", "car", "dentist", "report", "recipe", "ticket" },
        Asks = { "what did I tell Omar about the parcel", "write to my manager that I am late", "when is the dentist", "what do you know about the garden", "tell Sara about the meeting", "شنو قلت لسارة عن الاجتماع" };

    private static Memo One(int n) => new(DateTime.Now.AddMinutes(-n * 7), (n % 4) switch
    {
        0 => $"tell {Who[n % 8]} that the {What[n % 10]} number {n} came to the wrong house again",
        1 => $"remember that {Who[n % 8]} likes the {What[n % 10]} number {n % 97}",
        2 => $"what is the plan for the {What[n % 10]} with {Who[n % 8]} on day {n % 300}",
        _ => $"ذكرني عن {n % 500} الاجتماع مع سارة",
    }, "Notepad", "done", n % 3 == 0 ? $"The {What[n % 10]} is on Monday." : null, false, Nearby.Quiet);

    public static int Run(string folder)
    {
        Settings.UseFolder(folder);
        var file = Path.Combine(Settings.LocalFolder, "memory", "said.bin");
        foreach (var many in new[] { 1_000, 10_000, 50_000 })
        {
            if (File.Exists(file)) File.Delete(file);
            // The lines are sealed as Add does it, and then written at once: a year of single writes would take minutes.
            var seal = typeof(Memory).GetMethod("Seal", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, string.Concat(Enumerable.Range(0, many).AsParallel().AsOrdered().Select(n => "\n" + seal.Invoke(null, new object[] { One(many - n) }))));
            var opens = new List<double>(); Memory m = null!;
            for (var i = 0; i < 5; i++) { var c = Stopwatch.StartNew(); m = new Memory(); m.Loaded.Wait(); opens.Add(c.Elapsed.TotalMilliseconds); }
            var (finds, adds) = (new List<double>(), new List<double>());
            for (var i = 0; i < 60; i++) { var c = Stopwatch.StartNew(); var all = m.All; _ = Recall.Lines(Recall.Find(all, Asks[i % Asks.Length], DateTime.Now)); finds.Add(c.Elapsed.TotalMilliseconds); }
            for (var i = 0; i < 40; i++) { var c = Stopwatch.StartNew(); m.Add(One(i)); adds.Add(c.Elapsed.TotalMilliseconds); }
            if (m.All.Count != many + 40) { Console.WriteLine($"{m.All.Count} records instead of {many + 40}"); return 1; }
            Console.WriteLine($"{many} records: open {Show(opens)} | search {Show(finds)} | keep one {Show(adds)}");
        }
        return 0;
    }

    private static string Show(List<double> all) { var first = all[0]; all = all.Order().ToList(); return $"n {all.Count}, first {first:0.0}, median {all[all.Count / 2]:0.00}, p95 {all[(int)(all.Count * 0.95)]:0.00} ms"; }
}
