namespace Onyx.Core;

/// <summary>Whose voice a sound is. <c>Unsure</c>: too short, or not clear enough, to say.</summary>
public enum Whose { Owner, Other, Unsure }

/// <summary>What the owner's voice is like. It is made of what they read aloud once, and no sound can be made from it.</summary>
/// <param name="Middle">The middle of their pieces.</param>
/// <param name="Limit">So alike a sound must be to be theirs.</param>
public sealed record VoiceKey(float[] Middle, double Limit, DateTime At);

/// <summary>Whether a sound is the owner's voice, by the numbers that a model makes of it. Without the model itself, so it is tested anywhere.</summary>
public static class Same
{
    /// <summary>Made voices measured with WindowsCheck --bench --voices: other voices stay under 0.35 in 96 to 99 of 100 sounds, and their middle is 0.06.</summary>
    private const double Least = 0.3, Most = 0.45;
    /// <summary>In a sound that is the owner's as a whole, a part this far from them is somebody who spoke in between.</summary>
    private const double Stranger = 0.2;
    /// <summary>In seconds: the pause between two parts, the shortest part that says whose it is, one that says it surely, a sound that is long enough to say no, and one of which all is asked.</summary>
    private const double Pause = 0.3, Short = 0.5, Sure = 0.7, Long = 1.2, Full = 2.5;
    /// <summary>In seconds: how much the owner reads aloud, and the pieces that are made of it.</summary>
    public const double Lesson = 20, Piece = 2.5;

    public static float[] Unit(float[] v)
    {
        var length = Math.Sqrt(v.Sum(x => (double)x * x));
        return length > 0 ? v.Select(x => (float)(x / length)).ToArray() : v;
    }

    /// <summary>1: the same direction. Around 0: nothing in common.</summary>
    public static double Alike(float[] a, float[] b) { double sum = 0; for (var i = 0; i < a.Length; i++) sum += (double)a[i] * b[i]; return sum; }

    public static float[] Middle(IReadOnlyList<float[]> all) => Unit(Enumerable.Range(0, all[0].Length).Select(i => all.Average(v => v[i])).ToArray());

    /// <summary>Where there is speech, as samples, one part for each breath.</summary>
    public static List<(int From, int To)> Parts(float[] sound, int rate)
    {
        var window = rate / 50;
        var levels = Enumerable.Range(0, sound.Length / window).Select(n => { double sum = 0; for (var i = n * window; i < (n + 1) * window; i++) sum += (double)sound[i] * sound[i]; return Math.Sqrt(sum / window); }).ToList();
        if (levels.Count == 0) return new();
        // Against its own loudest part, for every microphone has another level.
        var loud = Math.Max(0.0015, 0.12 * levels.Order().ElementAt(levels.Count * 95 / 100));
        var parts = new List<(int From, int To)>();
        for (var n = 0; n < levels.Count; n++)
        {
            if (levels[n] < loud) continue;
            var (from, to) = (n * window, (n + 1) * window);
            if (parts.Count > 0 && from - parts[^1].To < Pause * rate) parts[^1] = (parts[^1].From, to); else parts.Add((from, to));
        }
        // A click of the mouse.
        parts.RemoveAll(p => p.To - p.From < rate / 10);
        return parts;
    }

    public static double Seconds(IEnumerable<(int From, int To)> parts, int rate) => parts.Sum(p => p.To - p.From) / (double)rate;

    private static float[] Cut(float[] sound, (int From, int To) part, int rate) => sound[Math.Max(0, part.From - rate / 10)..Math.Min(sound.Length, part.To + rate / 10)];

    /// <summary>
    /// A longer sound is surer, so more is asked of it, little by little: all of it at once made a request of 1.3 seconds fail that passed at 1.1.
    /// </summary>
    internal static double Harder(double seconds) => 1 + 0.15 * Math.Clamp((seconds - Long) / (Full - Long), 0, 1);

    /// <summary>Whose voice this is.</summary>
    /// <param name="print">The numbers for a sound, of length one. Null: it is too short for that.</param>
    /// <param name="note">Gets the length and the likeness of the sound. It is not called when there was too little to compare.</param>
    /// <returns>With <see cref="Whose.Owner"/> the sound in which what others said is silent. It is the same array when nobody else spoke.</returns>
    public static (Whose Whose, float[] Sound) Judge(float[] sound, int rate, Func<float[], float[]?> print, VoiceKey key, Action<double, double>? note = null)
    {
        double Length((int From, int To) p) => (p.To - p.From) / (double)rate;
        double? Like(float[] s, double seconds) => print(s) is { } p ? Alike(key.Middle, p) / Harder(seconds) : null;
        var parts = Parts(sound, rate);
        if (parts.Count == 0) return (Whose.Unsure, sound);
        var likes = parts.Select(p => parts.Count == 1 || Length(p) >= Short ? Like(Cut(sound, p, rate), Length(p)) : null).ToList();
        var whole = parts.Count == 1 ? likes[0] : Like(parts.SelectMany(p => Cut(sound, p, rate)).ToArray(), Seconds(parts, rate));
        var best = likes.Append(whole).Max();
        if (best is null) return (Whose.Unsure, sound);
        var seconds = Seconds(parts, rate);
        note?.Invoke(seconds, best.Value);
        if (best < key.Limit)
        {
            // One short word does not say whose it is, so it does not say that it is somebody else's either.
            return (seconds < Sure || (seconds < Long && best >= key.Limit * 0.6) ? Whose.Unsure : Whose.Other, sound);
        }
        // Somebody else spoke too. When they said most of it, only what is surely the owner's stays.
        var least = whole >= key.Limit ? Stranger : key.Limit * 0.8;
        var gone = parts.Select((p, i) => likes[i] is { } l && l < least && (Length(p) >= Sure || whole < key.Limit)).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            // One word alone does not tell. It goes with the part beside it that is nearest.
            if (likes[i] is not null) continue;
            var near = Enumerable.Range(0, parts.Count).Where(n => likes[n] is not null).OrderBy(n => n < i ? parts[i].From - parts[n].To : parts[n].From - parts[i].To).ToList();
            if (near.Count > 0) gone[i] = gone[near[0]];
        }
        if (!gone.Contains(true)) return (Whose.Owner, sound);
        var kept = sound.ToArray();
        for (var i = 0; i < parts.Count; i++)
            if (gone[i]) Array.Clear(kept, Math.Max(0, parts[i].From - rate / 20), Math.Min(kept.Length, parts[i].To + rate / 20) - Math.Max(0, parts[i].From - rate / 20));
        return (Whose.Owner, kept);
    }

    /// <summary>What the owner's voice is like, out of what they read aloud. Null: it was more than one voice, or too loud around them.</summary>
    public static VoiceKey? Learn(float[] sound, int rate, Func<float[], float[]?> print, DateTime now)
    {
        // Only speech, in pieces as long as a request.
        var speech = Parts(sound, rate).SelectMany(p => Cut(sound, p, rate)).ToArray();
        var size = (int)(Piece * rate);
        var prints = Enumerable.Range(0, speech.Length / size).Select(n => print(speech[(n * size)..((n + 1) * size)])).OfType<float[]>().ToList();
        if (prints.Count < 4) return null;
        // Two voices make a middle that is like both, so each piece is held against each other one.
        var pairs = prints.SelectMany((a, i) => prints.Skip(i + 1).Select(b => Alike(a, b))).ToList();
        if (pairs.Count(p => p < Least) > pairs.Count * 0.15) return null;
        var likes = prints.Select((p, i) => Alike(p, Middle(prints.Where((_, n) => n != i).ToList()))).Order().ToList();
        // A short request is less like its owner than these pieces are.
        return new(Middle(prints), Math.Clamp(likes[likes.Count / 10] * 0.5, Least, Most), now);
    }
}
