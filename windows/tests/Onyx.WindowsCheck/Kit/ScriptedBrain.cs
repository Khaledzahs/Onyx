using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>One turn as the AI gets it. <paramref name="N"/> counts from 1.</summary>
internal sealed record Turn(int N, string Text, bool Strong)
{
    /// <summary>The session that got it: "fast", "spare", "quick 3" and so on, or "strong".</summary>
    public string Session { get; init; } = "";
    /// <summary>How many turns that session still remembers from before. 0: its conversation is empty.</summary>
    public int Before { get; init; }
    /// <summary>The title of the window that the picture with it shows. Null: no picture.</summary>
    public string? Picture { get; init; }
    /// <summary>The owner's words, after everything else in the turn.</summary>
    public string Request => Text[(Text.LastIndexOf("\nRequest: ", StringComparison.Ordinal) + 10)..];
    public bool Has(string part) => Text.Contains(part, StringComparison.Ordinal);
    public bool In(string app) => Text.StartsWith($"App: {app}\n", StringComparison.Ordinal);
    private string Targets => Text[..(Text.IndexOf("\nPictures: ", StringComparison.Ordinal) is var i and >= 0 ? i : Text.Length)];
    /// <summary>The number of the control with this name on the list, or null.</summary>
    public int? Number(string label) => Regex.Match(Targets, $@"(?m)^(\d+) \w[\w ]*? {Regex.Escape(label)}( \(on\)| \(off\))?$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;
    /// <summary>The click line for it. An unlisted name is a bug in the script.</summary>
    public string Click(string label) => $"click {Number(label) ?? throw new InvalidOperationException($"“{label}” is not listed in turn {N}")} \"{label}\"";
}

/// <summary>An AI whose answers come from a function. It keeps every turn it got.</summary>
internal sealed class ScriptedBrain(Func<Turn, Task<string>> plan) : IBrain
{
    /// <summary>A line of an answer after which no other comes, until the engine stops waiting.</summary>
    public const string Hangs = "(hangs)";

    private readonly List<Turn> turns = new();
    private List<string> sessions = new();
    private List<string> calls = new();
    private int[] busy = new int[2];
    private string name = "fast";
    private int before;
    public ScriptedBrain(Func<Turn, string> plan) : this(t => Task.FromResult(plan(t))) { }

    public IReadOnlyList<Turn> Turns { get { lock (turns) return turns.ToList(); } }
    /// <summary>Which session got each turn, in order: "fast", "spare" or "strong".</summary>
    public IReadOnlyList<string> Sessions { get { lock (sessions) return sessions.ToList(); } }
    /// <summary>What the engine told its sessions besides turns, in order: "fast interrupt", "spare stop", "strong effort high", "fast renew".</summary>
    public IReadOnlyList<string> Calls { get { lock (calls) return calls.ToList(); } }
    /// <summary>The most turns that were ever answered at the same moment.</summary>
    public int AtOnce { get { lock (busy) return busy[1]; } }
    /// <summary>The script of this session. At first all have the same one.</summary>
    public Func<Turn, Task<string>> Plan { get; set; } = plan;
    /// <summary>What comes before the answer to the start-up check, which counts as no turn.</summary>
    public Func<CancellationToken, Task> Hello { get; init; } = _ => Task.CompletedTask;
    /// <summary>What the engine is told when it looks for a free session.</summary>
    public bool Idle { get; set; } = true;
    /// <summary>The wait before each line after the first, in milliseconds. A wait before the first belongs in the script.</summary>
    public int LineMs { get; set; }
    /// <summary>How long each letter of a line takes, in milliseconds. The line grows by 30 letters at a time.</summary>
    public int LetterMs { get; set; }
    public int Writing { get; private set; }
    public int? FirstByteMs { get; init; }
    public bool Thought { get; init; }
    /// <summary>The same for the turns of one job, by its words, whichever session it gets. Null: <see cref="LineMs"/>.</summary>
    public Func<Turn, int?>? Pace { get; set; }
    /// <summary>The second quick session: the same script, but its own turns, <see cref="Idle"/> and <see cref="LineMs"/>.</summary>
    public ScriptedBrain Spare => Quick(1);
    /// <summary>The quick session with this number, like <see cref="Spare"/>. 0 is this one.</summary>
    public ScriptedBrain Quick(int n)
    {
        lock (more)
        {
            while (more.Count < n) more.Add(new ScriptedBrain(Plan) { name = more.Count == 0 ? "spare" : $"quick {more.Count + 2}", sessions = sessions, calls = calls, busy = busy, Pace = turn => Pace?.Invoke(turn) });
            return n == 0 ? this : more[n - 1];
        }
    }
    private readonly List<ScriptedBrain> more = new();
    /// <summary>The strong session: the same script and the same list of turns.</summary>
    public IBrain Strong => strong ??= new Second(this);
    private IBrain? strong;
    /// <summary>The sessions of one engine: this one, then one more for every further quick one.</summary>
    public Brains Brains() { var made = 0; return new(() => Quick(made++), () => Strong); }

    private async IAsyncEnumerable<string> Answer(string text, Glimpse? picture, string session, int earlier, [EnumeratorCancellation] CancellationToken token)
    {
        if (Check(text)) { await Hello(token); yield return "done"; yield break; }
        Turn turn;
        lock (turns) turns.Add(turn = new Turn(turns.Count + 1, text, session == "strong") { Session = session, Before = earlier, Picture = picture is null ? null : Encoding.UTF8.GetString(picture.Jpeg) });
        lock (sessions) sessions.Add(session);
        lock (busy) busy[1] = Math.Max(busy[1], ++busy[0]);
        try
        {
            var lines = (await Task.Run(() => Plan(turn), token).WaitAsync(token)).Split('\n');
            var wait = Pace?.Invoke(turn) ?? LineMs;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] == Hangs) await Task.Delay(Timeout.Infinite, token);
                if (i > 0 && wait > 0) await Task.Delay(wait, token);
                for (int got = 0; LetterMs > 0 && got < lines[i].Length; got += 30) { Writing = got; await Task.Delay(30 * LetterMs, token); }
                Writing = 0;
                yield return lines[i];
            }
        }
        finally { lock (busy) busy[0]--; }
    }

    /// <summary>The start-up check is not a request.</summary>
    private static bool Check(string text) => text == ClaudeSession.Hello;
    private void Call(string session, string what) { lock (calls) calls.Add($"{session} {what}"); }

    public IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, CancellationToken cancellationToken = default) => Answer(turn, picture, name, Check(turn) ? 0 : before++, cancellationToken);
    public void Warm() { }
    public void Stop() { before = 0; Call(name, "stop"); }
    public void Interrupt() => Call(name, "interrupt");
    public void Effort(string level) => Call(name, "effort " + level);
    public void Renew() { before = 0; Call(name, "renew"); }

    private sealed class Second(ScriptedBrain first) : IBrain
    {
        private int before;
        public IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, CancellationToken cancellationToken = default) => first.Answer(turn, picture, "strong", Check(turn) ? 0 : before++, cancellationToken);
        public void Warm() { }
        public void Stop() { before = 0; first.Call("strong", "stop"); }
        public void Interrupt() => first.Call("strong", "interrupt");
        public void Effort(string level) => first.Call("strong", "effort " + level);
        public void Renew() { before = 0; first.Call("strong", "renew"); }
    }
}
