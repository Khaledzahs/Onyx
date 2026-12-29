using System.Diagnostics;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// What happens on the way from a word to an answer, told to whoever asked for it: the test recorder, the timing checks and <see cref="Attempts"/>.
/// It is never written to app.log, because it holds words.
/// </summary>
internal static class Trail
{
    /// <summary>What happened, its facts, and when (<see cref="Stopwatch"/> ticks). Raised on the thread where it happened, so a listener must only put it aside.</summary>
    public static event Action<string, object?, long>? Told;
    /// <summary>16-bit mono sound as it goes to the loudspeakers: whose voice, the samples, their rate, and when the first of them is heard. The memory is the player's own.</summary>
    public static event Played? Sound;
    public delegate void Played(bool mega, ReadOnlySpan<short> samples, int rate, long ticks);

    /// <summary>Keeps what explains a missed command, without the words. Null: only the checks run without it.</summary>
    public static Attempts? Attempts { get; set; }

    public static bool On => Told is not null || Attempts is not null;
    /// <summary>Somebody takes the words down too, which costs more.</summary>
    public static bool Words => Told is not null;
    public static bool Plays => Sound is not null;
    public static void Note(string what, object? facts = null, long at = 0)
    {
        if (at == 0) at = Stopwatch.GetTimestamp();
        Attempts?.Note(what, facts, at);
        Told?.Invoke(what, facts, at);
    }
    public static void Play(bool mega, ReadOnlySpan<short> samples, int rate, long at) => Sound?.Invoke(mega, samples, rate, at);
}
