using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What Onyx knows of the hospital: a snapshot out of the owner's folder, read there and kept in memory only.</summary>
internal sealed partial class Engine
{
    private volatile Taiba? taiba;
    private DateTime? taibaAt;
    private (DateTime? At, DateTime Until) failed;
    private Task reading = Task.CompletedTask;
    /// <summary>The facts are read.</summary>
    internal bool KnowsTaiba => taiba is not null;
    /// <summary>The last look at the folder, for the checks.</summary>
    internal Task TaibaRead => reading;

    /// <summary>Reads the folder when it changed, away from the engine's thread: the drive may sleep. What is known stays until the new files are read whole.</summary>
    private void LoadTaiba()
    {
        if (!reading.IsCompleted) return;
        reading = Task.Run(() =>
        {
            try
            {
                if (Taiba.Changed(settings.Taiba, Settings.Site) is not { } at || at == taibaAt || at == failed.At && DateTime.UtcNow < failed.Until) return;
                // When they cannot be read, not again with every request.
                failed = (at, DateTime.UtcNow.AddMinutes(1));
                var clock = Stopwatch.StartNew();
                var (documents, of) = Documents(Taiba.Project(settings.Taiba));
                Taiba read;
                try { read = new Taiba(settings.Taiba, documents, of, Settings.Site); }
                // A damaged snapshot of the site is none. The owner's own files are still there.
                catch (Exception e) { Native.Log("taiba site", e); read = new Taiba(settings.Taiba, documents, of); }
                (taiba, taibaAt) = (read, at);
                AppLog.Info("taiba", $"{read.Doctors.Count} doctors and {read.Services.Count} services and {read.Extensions.Count} extensions and {documents.Count} documents read in {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception e) { Native.Log("taiba", e); }
        });
    }

    /// <summary>
    /// The answer to a plain question about a doctor, a service or a list, without the AI. The owner wants all of it at once, whenever it is asked: hands-free
    /// without the name, in a call and beside sound, too. It does nothing but tell, and only a whole sentence that fits one record or list counts.
    /// </summary>
    private Taiba.Answer? Fact(Job j) => Beside("taiba", () => Plainly(j) is { } a ? a.Asks ? a : a.Worded(settings.Rules) : null, null);

    /// <summary>What only helps must not stop the request itself.</summary>
    private static T Beside<T>(string what, Func<T> help, T without)
    {
        try { return help(); }
        catch (Exception e) { Native.Log(what, e); return without; }
    }

    private Taiba.Answer? Plainly(Job j)
    {
        // For the next question, when the snapshot was renewed.
        LoadTaiba();
        if (taiba is not { } known || j.From is not null || j.Split || j.Added.Count > 0) return null;
        // A rule that the owner had kept may be about a doctor, too.
        var newer = Since(known).Select(t => t.Said).Concat(settings.Rules);
        if (j.Asked is { } a) return known.Reply(a.Request, DateTime.Now, newer) is { Asks: true } mine && mine.Text == a.Question ? known.Reply(a.Request, DateTime.Now, newer, j.Text) : null;
        return known.Reply(j.Text, DateTime.Now, newer);
    }

    /// <summary>What the owner said since the snapshot, without questions. Nothing is read until somebody asks for the first one.</summary>
    private IEnumerable<(DateTime At, string Said, bool Unsure)> Since(Taiba known)
    {
        if (told.Of != known) told = (known, new());
        foreach (var s in (kept?.All ?? Enumerable.Empty<Memo>()).Select(k => (k.Id, k.At, k.Said, k.Unsure)).Concat(History.Select(h => (h.Done.Id, h.At, h.Done.Said, h.Done.Unsure))).DistinctBy(s => s.Id))
        {
            if (s.At.Date < known.Told.ToDateTime(default)) continue;
            if (!told.Tells.TryGetValue(s.Id, out var tells)) told.Tells[s.Id] = tells = !Core.Sees.Reads(s.Said) && known.Reply(s.Said, s.At) is null;
            if (tells) yield return (s.At, s.Said, s.Unsure);
        }
    }
    /// <summary>By the number of the request, whether it tells something. To look at months of them again would take longer than the answer.</summary>
    private (Taiba? Of, Dictionary<int, bool> Tells) told = (null, new());

    private sealed partial class Job
    {
        /// <summary>What the Taiba folder holds about its words, once it was looked up.</summary>
        public string? Hospital;
        /// <summary>What is spoken of a list, when all of it is shown.</summary>
        public string? Aloud;
    }

    /// <summary>The same for a question that needs the AI, for its first turn. It is empty for all that is no question.</summary>
    private string Hospital(Job j) => taiba is not { } known ? "" : j.Hospital ??= Beside("taiba", () => known.Block(j.Asked is { } a ? a.Request + " " + j.Text : j.Text, DateTime.Now, Since(known)), "");

    // Without git, or when it is no git folder, there are the facts alone.
    private static (List<(string File, string Text)> Texts, string Day) Documents(string project)
    {
        try { return Taiba.Documents(project); }
        catch (Exception e) { Native.Log("taiba documents", e); return (new(), ""); }
    }
}
