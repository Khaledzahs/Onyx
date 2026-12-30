using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Rows of timings.jsonl, and requests with a made-up last sound.</summary>
internal static class LogRows
{
    public static List<Dictionary<string, JsonElement>> All() => !File.Exists(Path.Combine(AppLog.Folder, "timings.jsonl")) ? new()
        : File.ReadAllLines(Path.Combine(AppLog.Folder, "timings.jsonl")).Select(l => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(l)!).ToList();

    /// <summary>The owner says something whose last sound was <paramref name="ago"/> ms ago. Returns the row of the request.</summary>
    public static async Task<Dictionary<string, JsonElement>> Say(Rig rig, string words, int ago, Func<long, Times> times)
    {
        var t = Stopwatch.GetTimestamp() - Ticks(ago);
        await rig.Do(e => e.Heard(words, times: times(t)));
        await rig.Idle();
        return All()[^1];
    }

    public static long Ticks(int ms) => ms * Stopwatch.Frequency / 1000;
    /// <summary>A time or a count. A missing one fails the story.</summary>
    public static int Number(this Dictionary<string, JsonElement> row, string field) =>
        row.TryGetValue(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : throw new Unexpected($"{field} is {(v.ValueKind == JsonValueKind.Undefined ? "missing" : v.GetRawText())} in {JsonSerializer.Serialize(row)}");
}

/// <summary>What a row of timings.jsonl says about a request: every moment from the last sound, and never a word.</summary>
internal sealed class ClockChecks : ICheck
{
    public string Name => "clock";

    private static readonly string[] Fields =
    {
        "voice_ms", "read1_ms", "read2_ms", "words_ms", "scan_ms", "wait_ms", "brain_first_ms", "first_action_ms", "acted_ms", "sent_ms", "done_ms", "settle_ms",
        "rounds", "controls", "model", "warm", "early", "same", "partials", "opened_early", "held", "refused", "sent_verified", "named", "over", "path",
        "early_why", "plan_ms", "link_ms", "first_byte_ms", "thought", "same_key", "near", "local",
    };

    public async Task Run(Headless on, string folder)
    {
        await on.Story("every moment of a spoken request counts from the last sound, and a step from its end", async () =>
        {
            var desk = new FakeDesk(FakeWindow.Discord("Maiz")) { On = did => Thread.Sleep(did.StartsWith("type", StringComparison.Ordinal) ? 150 : did == "key return" ? 60 : 0) };
            using var rig = await Rig.Start(desk, new ScriptedBrain(async _ => { await Task.Delay(120); return "type 2 \"see you\"\nkey return\ndone"; }));
            var clock = Stopwatch.StartNew();
            var row = await LogRows.Say(rig, "send this to Maiz on Discord", 800,
                t => new Times(t, t - LogRows.Ticks(1500), t + LogRows.Ticks(270), t + LogRows.Ticks(450), t + LogRows.Ticks(800), true) { Partials = 3, SameKey = true });
            Same(new[] { -1500, 270, 450, 800, 3 }, new[] { "voice_ms", "read1_ms", "read2_ms", "words_ms", "partials" }.Select(row.Number), "what the microphone reported");
            Expect(row["same"].ValueKind == JsonValueKind.True && row["same_key"].ValueKind == JsonValueKind.True, "same");
            // The one counts from the last sound, the other from the turn.
            Expect(row.Number("link_ms") is >= 115 and var link && link < row.Number("brain_first_ms"), "the turn alone: " + row["link_ms"].GetRawText());
            var (line, first, acted, done) = (row.Number("brain_first_ms"), row.Number("first_action_ms"), row.Number("acted_ms"), row.Number("done_ms"));
            // A timer may ring a moment early.
            Expect(line >= 915 && first >= line + 145 && acted >= first + 55 && done >= acted && done <= 801 + clock.ElapsedMilliseconds,
                $"first line {line}, first step {first}, last step {acted}, done {done}, {clock.ElapsedMilliseconds} ms after the words");
            Expect(row["over"].GetArrayLength() == 0, "over: " + row["over"].GetRawText());
        });

        await on.Story("a request past its marks says which", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(t => t.Click("Message @Maiz") + "\ndone"));
            var row = await LogRows.Say(rig, "click the message box", 5000, t => new Times(t, null, t + LogRows.Ticks(300), null, t + LogRows.Ticks(800), false));
            Same(new[] { "read1_ms", "brain_first_ms" }, row["over"].EnumerateArray().Select(f => f.GetString()), "over");
        });

        await on.Story("every row carries every field, and nothing that was said, shown or typed", async () =>
        {
            File.Delete(Path.Combine(AppLog.Folder, "timings.jsonl"));
            var waits = new TaskCompletionSource<string>();
            using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")), new ScriptedBrain(t =>
                t.Request.Contains("hello", StringComparison.Ordinal) ? Task.FromResult("type 2 \"hello Maiz\"\nkey return\nsay \"Sent to Maiz.\"\ndone")
                : t.Request.Contains("Khaled", StringComparison.Ordinal) ? Task.FromResult("ask \"Which Khaled?\"")
                : t.Request.Contains("hospital", StringComparison.Ordinal) ? Task.FromResult("the hospital is closed")
                : t.Request.Contains("forever", StringComparison.Ordinal) ? waits.Task : Task.FromResult("done")));
            await rig.Do(e => e.Handle("scroll down"));
            await rig.Idle();
            await rig.Say("send hello to Maiz");
            await rig.Say("did you see the game last night", openMic: true);
            await rig.Say("call the hospital");
            await rig.Do(e => e.Heard("read this forever"));
            await rig.Until(e => rig.Brain.Turns.Any(t => t.Request.Contains("forever", StringComparison.Ordinal)), "the turn");
            await rig.Do(e => e.Halt());
            await rig.Say("open the chat with Khaled");

            var rows = LogRows.All();
            Same(new[] { "instant", "claude", "claude", "claude", "claude", "claude" }, rows.Select(r => r["lane"].GetString()), "one row for each request");
            foreach (var row in rows) Same(Array.Empty<string>(), Fields.Where(f => !row.ContainsKey(f)), "missing fields");
            // Typed or not timed: from the arrival of the words, with nothing about the sound.
            Expect(rows[0].Number("first_action_ms") >= 0 && rows[0]["words_ms"].ValueKind == JsonValueKind.Null && rows[0]["model"].ValueKind == JsonValueKind.Null, "the typed request: " + JsonSerializer.Serialize(rows[0]));
            var known = Fields.Concat(new[] { "", "instant", "claude", "windows", "none", "OnyxError", "round", "missed", "unasked", "quiet", "steps", "click" }).Concat(typeof(Step).GetNestedTypes().Select(t => t.Name.ToLowerInvariant())).ToHashSet();
            var texts = rows.SelectMany(r => r.Values).SelectMany(v => v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Repeat(v, 1)).Where(v => v.ValueKind is not (JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null));
            Same(Array.Empty<string>(), texts.Select(v => v.ToString()).Where(v => !known.Contains(v) && !System.Text.RegularExpressions.Regex.IsMatch(v, @"^missed [A-Za-z.]+ \d+$")), "texts in the rows");
        });
    }
}

/// <summary>
/// What the engine itself adds to a request, apart from what the script waits for. It says nothing about the real AI, microphone or
/// screen. Alone, on a quiet PC.
/// </summary>
internal sealed class LatencyChecks : ICheck
{
    private const int Most = 150, Runs = 5;

    public string Name => "latency";
    public bool Alone => true;

    public async Task Run(Headless on, string folder)
    {
        await Adds(on, "a normal PC and AI", line: 1265, between: 0, layout: 0);
        await Adds(on, "a slow PC and AI", line: 2506, between: 250, layout: 120);

        // What the engine looks up after a scroll may not hold up a step, and may not get lost either.
        await on.Story("before its next turn the AI hears that a page did not move, and only then", async () =>
        {
            foreach (var end in new[] { true, false })
            {
                var brain = new ScriptedBrain(t => t.N == 1 ? "scroll down 25\nlook" : "done");
                using var rig = await Rig.Start(new FakeDesk(FakeWindow.Discord("Maiz")) { AtEnd = end }, brain);
                await rig.Say("find the last message");
                Expect(brain.Turns.Count == 2 && brain.Turns[1].Has("the page did not move") == end, $"at the end: {end}, turns: {brain.Turns.Count}, the last: {brain.Turns[^1].Text}");
            }
        });
    }

    private static async Task Adds(Headless on, string name, int line, int between, int layout)
    {
        var plan = "scroll down 5\nclick 1 \"Maiz see you at seven 12:30\"\ntype 2 \"see you\"\nkey return\nsay \"Sent to Maiz.\"\ndone";
        // The AI has to hear when a page is at its end, so its scroll needs one look at the layout first. Any other look is the engine's own time.
        foreach (var (words, ai, script) in new[] { ("scroll down", false, 0), ("send see you to Maiz", true, line + between * plan.Count(c => c == '\n') + layout) })
            await on.Story($"{name}, “{words}”: the engine adds under {Most} ms", async () =>
            {
                var brain = new ScriptedBrain(async _ => { await Task.Delay(line); return plan; }) { LineMs = between };
                var took = new List<int>();
                for (int i = 0; i < Runs; i++)
                {
                    var desk = new FakeDesk(FakeWindow.Discord("Maiz")) { LayoutMs = layout };
                    using var rig = await Rig.Start(desk, brain);
                    var row = await LogRows.Say(rig, words, 0, t => new Times(t, null, null, null, t, true));
                    Expect(desk.Sent.Count == (ai ? 1 : 0) && desk.Did.Count == (ai ? 5 : 1), "steps: " + string.Join(", ", desk.Did));
                    took.Add(row.Number("done_ms") - script);
                }
                Console.WriteLine($"     added {string.Join(", ", took)} ms to {script}");
                // Less than the script waits for would mean that the clock is wrong. A timer may ring a moment early.
                Expect(took.Min() >= -5 && took.Order().ElementAt(Runs / 2) < Most, $"added {string.Join(", ", took)} ms to {script}");
            });
    }
}

internal sealed partial class FakeDesk
{
    /// <summary>The page is at its end, so nothing moves it.</summary>
    public bool AtEnd { get; set; }
    /// <summary>How often the page moved by itself.</summary>
    public int Slid { get; set; }

    /// <summary>Stands in for the public one, which always says null: with that the engine skips what it does after a scroll on a real page.</summary>
    Glance? IDesk.Layout(Front front, PointD? at) { Layout(front); return new([AtEnd ? 0 : Did.Count + Slid], true); }
}
