namespace Onyx.Core;

/// <summary>
/// Finds where speech starts and pauses in a room that is not silent. The floor is the quietest
/// moment of the last three seconds, so a fan or a video that starts mid-sentence raises it too.
/// A video is never quiet for long. While the PC plays one, the floor is its loud moments, and a voice is what stands out from them.
/// </summary>
public sealed class RoomEar
{
    public enum Edge { Began, Ended }

    /// <summary>
    /// The owner's voice is known, so a faint sound may begin a sentence: whoever else it is, is left out later. Without that somebody in the next room would be heard.
    /// </summary>
    public bool Faint { get; set; }
    /// <summary>The loudness from which a sound can be a voice, by that of the room. A faint voice counts only where the room is much quieter still.</summary>
    public static float Least(float floor, bool faint) => faint ? Math.Clamp(floor * 8, 0.002f, 0.006f) : 0.006f;

    public bool Voiced { get; private set; }
    public double? Onset { get; private set; }
    public double? LastVoice { get; private set; }
    public double Quiet { get; private set; }

    /// <summary>How much louder than the loud moments of a video a voice begins. It goes on down to their loudness.</summary>
    // shortcut: tuned on two computer voices and made-up music mixed in files, good up to 40 % of the owner's loudness; tune it again on a real room if a video hides the owner.
    private const float Louder = 1.4f;
    /// <summary>A voice over a video that goes on for longer than this is the video, now louder.</summary>
    private const double Longest = 10;
    /// <summary>Counted in 50 ms: 3 s for the quietest moment, 15 s for the loud ones, and for how long a video has been playing when it is noticed.</summary>
    private const int Quietest = 60, Loudest = 300, Noticed = 25;

    private readonly List<float> recent = new();   // 50 ms averages
    private float sum;
    private int parts;
    private double above, voice;
    private float loudest;
    private bool playing;
    private double heard;

    /// <summary>The PC plays sound that the microphone hears.</summary>
    public bool Playing
    {
        get => playing;
        set
        {
            // The room before a video says nothing about the video.
            if (value && !playing) recent.RemoveRange(0, Math.Max(0, recent.Count - Noticed));
            playing = value;
        }
    }

    /// <summary>The sentence was never loud, so it may well be somebody far away.</summary>
    public bool Distant => loudest < 0.006f;
    /// <summary>The loudness from which a sound begins a sentence now.</summary>
    public float Start => playing ? Math.Max(Least(Floor, false), Floor * Louder) : Math.Max(Math.Max(Least(Floor, Faint), Fades ? Math.Min(0.006f, loudest * 0.1f) : 0), Floor * 3);
    /// <summary>A sentence is only just over. What the room sends back of it is as loud as a faint voice, and it would begin another one.</summary>
    private bool Fades => LastVoice is { } last && heard - last < 1;

    public float Floor => recent.Count == 0 ? 0 : playing ? LouderThan(0.95) : recent.Min();
    private float LouderThan(double share) => recent.Order().ElementAt((int)(recent.Count * share));

    /// <summary>One window of about 10 ms.</summary>
    public Edge? Hear(float level, double seconds, double end)
    {
        sum += level; parts++; heard = end;
        if (parts == 5)
        {
            voice = Math.Clamp(voice + (Voiced ? 5 : -5) * seconds, 0, Longest);
            // The owner's own words are no part of the video.
            if (!playing || !Voiced || voice == Longest) recent.Add(sum / 5);
            sum = 0; parts = 0;
            if (recent.Count > (playing ? Loudest : Quietest)) recent.RemoveRange(0, recent.Count - (playing ? Loudest : Quietest));
        }
        if (recent.Count < 4) return null;   // the first 0.2 s only learn the room
        loudest = Math.Max(level, loudest * 0.998f);
        // Steady sound, rain for one, is always about as loud as its loud moments, so its ordinary ones count too.
        var line = !Voiced ? Start
            : playing ? Math.Max(0.006f, Math.Clamp(LouderThan(0.5) * 1.3f, Floor, Floor * Louder))
            // A faint voice goes on below what ends a louder one.
            : Math.Max(Math.Max(Math.Min(0.0025f, loudest * 0.4f), Floor * 1.8f), loudest * 0.1f);
        if (level >= line)
        {
            above += seconds; Quiet = Voiced ? 0 : Quiet; LastVoice = Voiced ? end : LastVoice;
            if (!Voiced && above >= 0.039)
            {
                Voiced = true; Quiet = 0; LastVoice = end; Onset = end - above; loudest = level;
                return Edge.Began;
            }
        }
        else
        {
            above = 0; Quiet += seconds;
            if (Voiced && Quiet >= 0.119) { Voiced = false; return Edge.Ended; }
        }
        return null;
    }
}
