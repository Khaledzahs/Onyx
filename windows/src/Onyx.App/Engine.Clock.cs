using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Onyx.Core;

namespace Onyx.App;

/// <summary>When the words of a request came, in <see cref="Stopwatch.GetTimestamp"/> ticks.</summary>
/// <param name="T">The last voiced sample. Every time in the log counts from here.</param>
/// <param name="Voice">The first voiced sample.</param>
/// <param name="Read1">The reading at the first quiet edge was ready.</param>
/// <param name="Read2">The second reading was ready.</param>
/// <param name="Words">The final words were ready.</param>
/// <param name="Same">The first reading and the final words are equal.</param>
internal sealed record Times(long T, long? Voice, long? Read1, long? Read2, long? Words, bool Same)
{
    /// <summary>How many readings were made while the owner still talked.</summary>
    public int Partials { get; init; }
    /// <summary>They differ at most in commas and capitals.</summary>
    public bool? SameKey { get; init; }
}

/// <summary>The clock of a request, from the last voiced sample to the result.</summary>
internal sealed partial class Engine
{
    /// <summary>What only the log needs to know. The parts of the engine that know it set it.</summary>
    private sealed partial class Job
    {
        private readonly long began = Stopwatch.GetTimestamp();
        /// <summary>The moments of <see cref="Stamp"/>, in milliseconds.</summary>
        public readonly Dictionary<string, int> At = new();
        /// <summary>How long looks waited for a window that listed almost nothing, in milliseconds.</summary>
        public double Wait { get; set; }
        /// <summary>The first turn: how many controls it listed, and whether its session could start at once.</summary>
        public int? Controls { get; set; }
        public bool? Warm { get; set; }
        /// <summary>What became of a plan made before the last word: "none", "used" or "dropped".</summary>
        public string Early { get; set; } = "none";
        /// <summary>The AI's first answer: when its first byte came after the turn, and whether it thought first. Null for a plan made before the last word.</summary>
        public int? FirstByte { get; set; }
        public bool? Thought { get; set; }
        /// <summary>The app was opened before the last word.</summary>
        public bool OpenedEarly { get; set; }
        /// <summary>Steps that waited because the owner made a sound.</summary>
        public int Held { get; set; }
        /// <summary>Controls found by name after the screen changed.</summary>
        public int Named { get; set; }
        /// <summary>What became of the last message. Null: none went out.</summary>
        public Sent? Sent { get; set; }

        /// <summary>For each AI round four moments from the last voiced sample: the turn left, its first byte came, its first line, its end. Null: that one did not come.</summary>
        public readonly List<int?> RoundsAt = new();
        /// <summary>The first words of the request stood on the pill.</summary>
        public long? OnPill { get; set; }
        /// <summary>The tick its times count from.</summary>
        public long Zero => Times?.T ?? began;

        /// <summary>Milliseconds from the last voiced sample to this tick, below 0 when it came before. Typed words count from their arrival.</summary>
        public int? Since(long? tick) => tick is { } t ? (int)Stopwatch.GetElapsedTime(Times?.T ?? began, t).TotalMilliseconds : null;
    }

    /// <summary>A moment of the request: "brain_first" (the first line of the AI), "acted" (after every step), "sent", "done".</summary>
    private void Stamp(Job j, string moment)
    {
        var ms = j.Since(Stopwatch.GetTimestamp())!.Value;
        // "acted" is the last step. Of everything else the first one counts.
        if (moment == "acted") { j.At[moment] = ms; moment = "first_action"; }
        j.At.TryAdd(moment, ms);
    }

    /// <summary>When the words that are being said first stood on the pill.</summary>
    private long? shownAt;
    /// <summary>The request whose answer is heard next.</summary>
    private (int Id, long From)? spoken;

    /// <summary>For the request that starts now: when its first words stood on the pill while they were said, else now.</summary>
    private long FirstShown()
    {
        var at = shownAt is { } early && heardAt?.Voice is { } voice && early >= voice ? early : Stopwatch.GetTimestamp();
        shownAt = null;
        return at;
    }

    /// <summary>The lines of one AI round, and its moments for the log.</summary>
    /// <param name="plan">The answer that was asked for before the last word. Null: the AI is asked now.</param>
    private async IAsyncEnumerable<string> Timed(Job j, IBrain brain, IAsyncEnumerable<string>? plan, string turn, Glimpse? picture, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        var at = j.RoundsAt.Count;
        j.RoundsAt.AddRange(new int?[] { j.Since(Stopwatch.GetTimestamp()), null, null, null });
        var (round, asked) = (at / 4 + 1, Stopwatch.GetTimestamp());
        if (Trail.On) Trail.Note("ai asked", new { id = $"R{j.Id}", round, kind = plan is null ? "now" : "before the last word" });
        try
        {
            await foreach (var line in (plan ?? brain.Lines(turn, picture, token)).WithCancellation(token))
            {
                if (j.RoundsAt[at + 2] is null && Trail.On) Trail.Note("ai answered", new { id = $"R{j.Id}", round, ms = (int)Stopwatch.GetElapsedTime(asked).TotalMilliseconds });
                if (j.RoundsAt[at + 2] is null) (j.RoundsAt[at + 1], j.RoundsAt[at + 2]) = (plan is null ? j.RoundsAt[at] + brain.FirstByteMs : null, j.Since(Stopwatch.GetTimestamp()));
                yield return line;
            }
        }
        finally { j.RoundsAt[at + 3] = j.Since(Stopwatch.GetTimestamp()); }
    }

    /// <summary>
    /// The first sound of an answer is heard now. That is after the request's row was written, so it gets a row of its own with the request's
    /// number. A time and a count only.
    /// </summary>
    public void Sounded()
    {
        if (spoken is not var (id, from)) return;
        spoken = null;
        if (Trail.On) Trail.Note("reply heard", new { id = $"R{id}", ms = (int)Stopwatch.GetElapsedTime(from).TotalMilliseconds });
        var row = new Dictionary<string, object?> { ["lane"] = "sound", ["n"] = id, ["sound_ms"] = (int)Stopwatch.GetElapsedTime(from).TotalMilliseconds, ["platform"] = "windows" };
        try { File.AppendAllText(Path.Combine(AppLog.Folder, "timings.jsonl"), JsonSerializer.Serialize(row) + "\n"); }
        catch (Exception e) { Native.Log("log", e); }
    }

    /// <summary>More fields for the request's row in timings.jsonl. Times, counts and flags only: never a word, a label or a title.</summary>
    private IReadOnlyDictionary<string, object?> Clock(Job j)
    {
        object? At(string moment) => j.At.TryGetValue(moment, out var ms) ? ms : null;
        var (t, choice) = (j.Times, settings.Model);
        var unix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        // The clock time, in milliseconds since 1970: the rows had none.
        long? Day(long? tick) => tick is { } at ? unix - (long)Stopwatch.GetElapsedTime(at).TotalMilliseconds : null;
        var row = new Dictionary<string, object?>
        {
            ["voice_ms"] = j.Since(t?.Voice), ["read1_ms"] = j.Since(t?.Read1), ["read2_ms"] = j.Since(t?.Read2), ["words_ms"] = j.Since(t?.Words),
            ["wait_ms"] = (int)j.Wait, ["brain_first_ms"] = At("brain_first"), ["first_action_ms"] = At("first_action"), ["acted_ms"] = At("acted"),
            ["sent_ms"] = At("sent"), ["done_ms"] = At("done"), ["controls"] = j.Controls, ["warm"] = j.Warm, ["early"] = j.Early,
            ["model"] = j.Mark.Rounds == 0 ? null : OnClaude ? "claude" : j.Mark.Lane == "claude-strong" && choice.Strong.Length > 0 ? choice.Strong : choice.Model,
            ["same"] = t?.Same, ["partials"] = t?.Partials, ["opened_early"] = j.OpenedEarly, ["held"] = j.Held,
            ["sent_verified"] = j.Sent is { } sent ? sent == Sent.Verified : null, ["named"] = j.Named, ["path"] = j.Mark.Path,
            // "unasked": no pause came before the end, as for typed words. "unsure": the voice may not have been the owner's.
            ["early_why"] = j.Early == "used" ? null : j.Ahead is { Why.Length: > 0 } a ? a.Why : j.Skipped ?? "unasked", ["plan_ms"] = j.Since(j.Ahead?.Idea?.Left),
            // The wait for the first line alone. With a used plan: what was left of it.
            ["link_ms"] = j.Mark.Brain is { } link ? (int)link : null, ["first_byte_ms"] = j.FirstByte, ["thought"] = j.Thought, ["same_key"] = t?.SameKey,
        };
        (row["n"], row["first_sound_at"], row["last_sound_at"], row["shown_ms"], row["rounds_ms"]) = (j.Id, Day(t?.Voice), Day(t?.T), j.Since(j.OnPill), j.RoundsAt);
        spoken = j.Mark.Ignored ? spoken : (j.Id, j.Zero);
        row["over"] = Budget.Over(row);
        return row;
    }
}
