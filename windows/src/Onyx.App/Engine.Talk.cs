using System.IO;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What the owner sees of a talk of Onyx and Mega, while it runs and after it.</summary>
/// <param name="File">All that was said, as text.</param>
internal sealed record TalkState(bool Runs, bool CanGoOn, int Lines, TimeSpan For, long Read, long Written, double Dollars, string? File)
{
    public string Used => $"{Lines} lines, {(For.TotalMinutes < 1 ? "under a minute" : $"{For.TotalMinutes:0} min")}"
        + (Read == 0 ? "" : $", {(Read + Written) / 1000.0:0}k tokens of your plan") + (Dollars == 0 ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $" (${Dollars:0.00} at API prices)"));
}

/// <summary>A long talk of the two: it goes on by itself, moves on when a subject is used up, ends at its limit, and all of it can be read.</summary>
internal sealed partial class Engine
{
    /// <summary>So many lines at most. There is no such limit but in the checks: the owner's is in minutes.</summary>
    internal int TalkLines { get; set; } = int.MaxValue;
    /// <summary>From here on the owner's plan is kept for their own requests (<see cref="IBrain.Used"/>).</summary>
    private const double MostOfPlan = 0.9;
    internal double PlanUsed { get; set; }

    private sealed partial class Pair
    {
        /// <summary>The first line of the subject they are at, and the ones before it.</summary>
        public int Since;
        public readonly List<string> Subjects = new();
        /// <summary>A line that opens a new subject, once it is made.</summary>
        public string? Opens;
        /// <summary>When it began or went on, and how long it ran before that, in milliseconds.</summary>
        public long Began, Ran;
        public long In, Out;
        public double Dollars;
        /// <summary>All that was said, as text, and so many lines of it are written.</summary>
        public string? File;
        public int Written;
        /// <summary>Why it came to its end by itself.</summary>
        public string? Full;
        /// <summary>The owner ended it with the button, so "go on" does not mean it.</summary>
        public bool Closed;
    }

    private long Ran(Pair p) => p.Ran + (p.Runs ? clock.ElapsedMilliseconds - p.Began : 0);

    /// <summary>The newest talk. Null: there was none since the start.</summary>
    public TalkState? Talk => pair is not { } p ? null : new(p.Runs, CanGoOn(p), p.Lines.Count(l => l.Who is not null), TimeSpan.FromMilliseconds(Ran(p)), p.In, p.Out, p.Dollars, p.File);
    private bool CanGoOn(Pair p) => !p.Runs && !p.Closed && clock.ElapsedMilliseconds - p.At < MoreMinutes * 60_000;

    /// <summary>The limit is reached, so the next line is the point.</summary>
    private bool Due(Pair p)
    {
        p.Full = clock.ElapsedMilliseconds - p.Began >= settings.TalkMinutes * 60_000L ? $"That was our {settings.TalkMinutes} minutes." : PlanUsed >= MostOfPlan ? "Your Claude plan is nearly used up, so we stop here." : null;
        return p.Full is not null;
    }

    /// <summary>The button beside the talk: begins one, pauses it, or goes on with it.</summary>
    public void TalkButton()
    {
        if (TheyTalk) { PauseTalk(); return; }
        if (pair is { } p && CanGoOn(p)) { GoOn(p); return; }
        var line = Starts(new Said("Talk to each other about whatever is worth hearing"));
        Finish(line, failed: !TheyTalk);
    }
    public void PauseTalk() { EndPair("paused"); Finish("Paused. Say “go on” for more."); }
    /// <summary>The other button: it is over.</summary>
    public void EndTalk() { EndPair("stopped"); if (pair is { } p) p.Closed = true; Finish("Stopped"); }

    private void GoOn(Pair p)
    {
        p.InCall = Nearby == Nearby.Call;
        p.Left = Math.Max(p.Left, TalkLines); p.Point = null;
        Runs(p);
    }

    /// <summary>The AI understood that the two should talk, in words that <see cref="Duo.For"/> does not know.</summary>
    private string TheyShould(Job j, string about)
    {
        if (TheyTalk) return "you two talk already";
        // A film can say much.
        if (Loud(j) && !Duo.Names(j.Text)) return "left out: in a call or over sound the owner has to say one of your names for this";
        var line = Starts(new Said(j.Text, j.OpenMic, Named: !j.Unsure, Near: j.Near), about.Trim() is { Length: > 0 } a ? a : null);
        return TheyTalk ? "you two begin to talk as soon as this is done, by yourselves" : "not done: " + line;
    }

    // ---- what it used, and what was said -------------------------------------------------------------------------

    /// <summary>What this session used since it was looked at last belongs to this talk.</summary>
    private static void Counts(Pair p, Talker t)
    {
        var ((had, wrote), (all, answers)) = (t.Counted, t.Brain.Tokens);
        (p.In, p.Out, p.Dollars) = (p.In + all - had, p.Out + answers - wrote, p.Dollars + t.Brain.Dollars - t.Paid);
        (t.Counted, t.Paid) = ((all, answers), t.Brain.Dollars);
    }

    private static string TalkFolder => Path.Combine(Settings.Shared, "Talks");

    /// <summary>What was said and is not in the file yet.</summary>
    /// <param name="end">The last words of the file.</param>
    private void Writes(Pair p, string? end = null) => Beside("transcript", () =>
    {
        if (p.Written == p.Lines.Count && end is null) return true;
        var lines = p.Lines.Skip(p.Written).Select(l => $"{DateTime.Now:HH:mm}  {(l.Who is { } mega ? Duo.Name(mega) : "You")}: {l.Text}{(l.Cut ? " (cut off)" : "")}").ToList();
        if (p.File is null)
        {
            Directory.CreateDirectory(TalkFolder);
            var name = string.Concat(p.Asked.Take(50).Select(c => char.IsLetterOrDigit(c) || c == ' ' ? c : ' ')).Trim();
            p.File = Path.Combine(TalkFolder, $"{DateTime.Now:yyyy-MM-dd HH.mm.ss} {name}".Trim() + ".txt");
            lines.Insert(0, $"Onyx and Mega, {DateTime.Now:d MMMM yyyy, HH:mm}{Environment.NewLine}You asked: {p.Asked}{Environment.NewLine}");
        }
        if (end is not null) lines.Add($"{Environment.NewLine}({end}){Environment.NewLine}");
        File.AppendAllLines(p.File, lines);
        p.Written = p.Lines.Count;
        return true;
    }, false);

    /// <summary>Opens the text of the newest talk.</summary>
    public string ShowTalk()
    {
        var file = pair?.File ?? (Directory.Exists(TalkFolder) ? Directory.GetFiles(TalkFolder, "*.txt").Order(StringComparer.Ordinal).LastOrDefault() : null);
        if (file is null || !File.Exists(file)) return "We have not talked about anything yet.";
        ShowFile(file);
        return "Here is what we said.";
    }
}
