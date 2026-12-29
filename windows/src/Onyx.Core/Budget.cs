namespace Onyx.Core;

/// <summary>
/// How fast one request has to be, in milliseconds from the last voiced sample. These are goals, taken from sums of old measurements.
/// A row of timings.jsonl lists the ones it missed in "over". Medians, such as 0.55 s for "scroll down", need many rows and are not here.
/// </summary>
public static class Budget
{
    /// <summary>The fields of a request's row that are past their mark.</summary>
    public static IReadOnlyList<string> Over(IReadOnlyDictionary<string, object?> row)
    {
        int? At(string field) => row.GetValueOrDefault(field) as int?;
        // The pause that ends a sentence is 0.6 to 2.2 s, by its words. What comes after it counts from the words; typed ones come at 0.
        var words = At("words_ms") ?? 0;
        var line = At("brain_first_ms");
        var marks = new (string Field, int? Most)[]
        {
            ("read1_ms", 270),
            ("read2_ms", 450),
            // Nine in ten first lines came 2,506 ms after the turn left. A guess leaves 0.3 s after the last sound.
            ("brain_first_ms", row.GetValueOrDefault("early") is "used" ? 2800 : words + 2506),
            // Only without the AI. A step ends when its result shows, so opening an app or a page is often past this.
            ("first_action_ms", line is null ? words + 100 : null),
            ("sent_ms", words + 2500),
            // "Sent to Maiz." has to show within a second of the Return.
            ("done_ms", At("sent_ms") + 1000),
        };
        return marks.Where(m => At(m.Field) > m.Most).Select(m => m.Field).ToList();
    }
}
