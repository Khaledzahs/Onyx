using System.Text.RegularExpressions;

namespace Onyx.Core;

/// <summary>What the speech engine is told to expect, and what counts as speech it did not make out.</summary>
public static class Hints
{
    /// <summary>More than any engine reads: Whisper stops after about 40 names.</summary>
    public const int Most = 150;
    private const int Longest = 60;

    /// <summary>The owner's own words first, then the app names: an engine reads only the start of the list.</summary>
    public static List<string> List(IEnumerable<string> words, IEnumerable<string> apps) =>
        // A comma parts the names in Whisper's prompt.
        words.Concat(apps).Select(w => Regex.Replace(w, @"[\s,]+", " ").Trim()).Where(w => w.Length is > 0 and <= Longest)
            .DistinctBy(w => w.ToLowerInvariant()).Take(Most).ToList();

    /// <summary>Sounds and leftovers that are no request and no answer. "Yes", "no", "ok" and "stop" are answers.</summary>
    private static readonly HashSet<string> Sounds = new()
    {
        "um", "umm", "uh", "uhh", "er", "erm", "hm", "hmm", "mm", "mhm", "ah", "oh", "the", "a", "an", "and", "so", "well", "but", "i", "you", "يعني", "امم", "اه", "ااه", "طيب", "و",
    };

    /// <summary>There was real speech in the audio (16 kHz), but no word that means anything came out of it.</summary>
    public static bool Lost(string text, IReadOnlyList<float> audio)
    {
        var words = Text.Split(OpenTalk.Key(Text.Fold(text)), ' ');
        if (!words.All(Sounds.Contains)) return false;
        // One "um" was heard right. A long stretch of speech that ends up as "um" was not.
        return Voiced(audio) >= (words.Count == 0 ? 0.4 : 1.0);
    }

    /// <summary>Seconds that are loud enough to be speech.</summary>
    private static double Voiced(IReadOnlyList<float> audio)
    {
        const int frame = AudioMath.SpeechRate / 100;
        var limit = Math.Max(0.01f, 0.1f * AudioMath.SpeechPeak(audio, AudioMath.SpeechRate, audio.Count));
        var loud = 0;
        for (int from = 0; from + frame <= audio.Count; from += frame)
            for (int i = from; i < from + frame; i++)
                if (Math.Abs(audio[i]) > limit) { loud++; break; }
        return loud / 100.0;
    }
}
