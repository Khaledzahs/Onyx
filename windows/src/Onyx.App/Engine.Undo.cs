using Onyx.Core;

namespace Onyx.App;

/// <summary>The one undo of a delete: the button in the settings and "put it back" do the same.</summary>
internal sealed partial class Engine
{
    /// <summary>What was asked, taken off the page and the disk. Only <see cref="Settings.Gone"/> still holds it, so that it can come back.</summary>
    private void TakeOut(string what, Func<int, bool> which, Func<Memory, bool> change, Predicate<MegaTask> tasks)
    {
        var lines = kept?.All.Where(k => which(k.Id)).ToList() ?? new();
        var (said, done) = (talk.Where(t => which(t.Done.Id)).ToList(), past.Where(p => which(p.Id)).ToList());
        var before = Tasks().ToList();
        if (!Deletes(change) || !Forgets(tasks)) return;
        var handed = before.Except(Tasks()).ToList();
        talk.RemoveAll(said.Contains); past.RemoveAll(done.Contains);
        // Its words also stand in the activity list. What still runs stays there.
        var moves = feed.Where(m => which(m.Job) && !jobs.Exists(j => j.Id == m.Job)).ToList();
        feed.RemoveAll(moves.Contains);
        settings.Gone = new(what, () =>
        {
            if (kept is not null && !kept.Return(lines)) return false;
            if (handed.Count > 0) { Tasks().InsertRange(0, handed); KeepTasks(); }
            talk.AddRange(said); talk.Sort((a, b) => a.At.CompareTo(b.At));
            past.InsertRange(0, done);
            var all = feed.Concat(moves).OrderBy(m => m.At).TakeLast(MostMoves).ToList();
            feed.Clear(); feed.AddRange(all);
            Draw();
            return true;
        }, Said: true);
        Draw();
    }

    /// <summary>The delete that an earlier request came after.</summary>
    private Settings.Taken? seen;

    /// <summary>"Undo that", right after something was deleted. Said later, or with another request in between, it means something else, and the AI reads it.</summary>
    private bool PutsBack(Job j)
    {
        var (gone, before) = (settings.Gone, seen);
        seen = gone;
        if (gone is not { Fresh: true } || gone == before || !TakeBack.Asked(j.Text) || j.Unsure && j.Near != Nearby.Quiet) return false;
        j.Mark.Lane = "instant";
        Show(j, settings.Undo() ? "Back again: " + gone.What : "There is no room for it any more");
        j.Mark.Said = true;
        return true;
    }
}
