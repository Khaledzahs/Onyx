using System.Text.RegularExpressions;

namespace Onyx.App;

/// <summary>What a line of the screen agent tells.</summary>
internal enum Deed { Goal, Step, Looks, Waits, Done, Failed }

/// <summary>What Onyx did on the screen, step by step, for the dashboard. It lives in memory only.</summary>
internal sealed partial class Engine
{
    /// <param name="Number">Which step of its request it is. 0: it is none.</param>
    internal sealed record FeedLine(int Job, DateTime At, Deed Kind, string Text, int Number = 0);
    private const int MostMoves = 60;
    private readonly List<FeedLine> feed = new();
    /// <summary>The newest last.</summary>
    public IReadOnlyList<FeedLine> Feed => feed;

    private static readonly Regex Figures = new(@"\d+", RegexOptions.CultureInvariant);

    /// <summary>A request shows something new.</summary>
    private void Follows(Job j, string text)
    {
        if (!feed.Exists(m => m.Job == j.Id)) Add(new(j.Id, DateTime.Now, Deed.Goal, j.Text));
        if (text.Length == 0 || text == j.Text) return;
        var last = feed.FindLast(m => m.Job == j.Id)!;
        var kind = text.StartsWith("Waiting", StringComparison.Ordinal) ? Deed.Waits : text.StartsWith("Looking at", StringComparison.Ordinal) ? Deed.Looks : Deed.Step;
        if (text == "Waiting for you") text = "You were using the mouse or keyboard. I go on when you rest.";
        if (last.Text == text) return;
        var now = new FeedLine(j.Id, DateTime.Now, kind, text, kind == Deed.Step ? feed.Count(m => m.Job == j.Id && m.Number > 0) + 1 : 0);
        // "Writing, 120 letters" counts on in its own line.
        if (last.Kind == kind && Figures.Replace(last.Text, "") == Figures.Replace(text, "")) feed[feed.LastIndexOf(last)] = now with { Number = last.Number };
        else Add(now);
    }

    /// <summary>It ended.</summary>
    /// <param name="said">What the owner was told. It is the result, and no step.</param>
    private void Ends(Job j, string end, string? said)
    {
        if (j.Mark.Ignored) { feed.RemoveAll(m => m.Job == j.Id); return; }
        if (!feed.Exists(m => m.Job == j.Id)) Add(new(j.Id, DateTime.Now, Deed.Goal, j.Text));
        if (said is not null) feed.RemoveAll(m => m.Job == j.Id && m.Kind == Deed.Step && m.Text == said);
        Add(new(j.Id, DateTime.Now, end is "done" or "you asked the owner" ? Deed.Done : Deed.Failed, said ?? (end == "done" ? "Done." : end == "failed" ? "It did not work." : "Stopped.")));
    }

    private void Add(FeedLine m) { feed.Add(m); if (feed.Count > MostMoves) feed.RemoveAt(0); }
}
