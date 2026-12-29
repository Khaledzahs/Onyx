using System.Diagnostics;
using System.IO;
using Onyx.App;

namespace Onyx.WindowsCheck;

/// <summary>
/// One group of checks that needs no desktop, microphone, graphics card or AI. A class that implements this is found by itself and
/// runs with --headless Name, so a new group is only a new file in Checks.
/// </summary>
internal interface ICheck
{
    string Name { get; }
    /// <summary>Runs only by its own name, never with "all": it measures time and needs a quiet PC.</summary>
    bool Alone => false;
    /// <param name="folder">An empty folder for this run. Settings, logs and everything else the app writes are already under it.</param>
    Task Run(Headless on, string folder);
}

internal sealed class Headless(Report report)
{
    private int asked;
    /// <summary>
    /// One story. It passes when it returns and fails when it throws. <see cref="Expect"/> throws with what was found.
    /// </summary>
    public async Task Story(string name, Func<Task> story)
    {
        // Some alone, while working on them: STORY_ONLY="a rule is|every window". The others are not counted.
        if (Environment.GetEnvironmentVariable("STORY_ONLY") is { Length: > 0 } only && !only.Split('|').Any(name.Contains)) return;
        // STORY_PART="2/4": every fourth one from the second on, so a long group runs in several processes at once and none is left out.
        if (Environment.GetEnvironmentVariable("STORY_PART")?.Split('/') is [var part, var parts] && asked++ % int.Parse(parts) != int.Parse(part) - 1) return;
        var (clock, reached) = (Stopwatch.StartNew(), Hardware.Blocked);
        try { await story(); Expect(Hardware.Blocked == reached, "it reached for the real microphone or camera, which was refused: " + Hardware.Last); report.Pass(name, clock.ElapsedMilliseconds, "as expected"); }
        catch (Exception e) { report.Fail(name, clock.ElapsedMilliseconds, e is Unexpected or TimeoutException ? e.Message : e.ToString()); }
    }

    public void Note(string text) => report.Note(text);

    public static void Expect(bool right, string what) { if (!right) throw new Unexpected(what); }

    public static void Same<T>(IEnumerable<T> want, IEnumerable<T> got, string what)
    {
        var (w, g) = (want.ToList(), got.ToList());
        Expect(w.SequenceEqual(g), $"{what}: wanted [{string.Join(", ", w)}], got [{string.Join(", ", g)}]");
    }

    public sealed class Unexpected(string what) : Exception(what);

    /// <summary>All groups but the <see cref="ICheck.Alone"/> ones, or the named one. False when no group has that name.</summary>
    public static async Task<bool> Run(Report report, string wanted)
    {
        var all = typeof(ICheck).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(ICheck)))
            .Select(t => (ICheck)Activator.CreateInstance(t)!).OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var chosen = all.Where(c => wanted == "all" ? !c.Alone : c.Name == wanted).ToList();
        if (chosen.Count == 0) { report.Note($"No check is called “{wanted}”. There are: all, {string.Join(", ", all.Select(c => c.Name))}"); return false; }
        var root = Path.Combine(Path.GetTempPath(), "onyx-headless-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var check in chosen)
            {
                var folder = Path.Combine(root, check.Name);
                Directory.CreateDirectory(folder);
                // Before anything of the app runs: the owner's settings, history and logs stay out of it.
                Settings.UseFolder(folder);
                await check.Run(new Headless(report), folder);
            }
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (Exception e) { report.Note("could not remove " + root + ": " + e.Message); }
        }
        return true;
    }
}
