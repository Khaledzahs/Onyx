namespace Onyx.Core;

/// <summary>What is due after a window of sound or a reading.</summary>
public enum Cue
{
    None,
    /// <summary>The owner began, or went on after a gap: what was read so far is only the first part.</summary>
    Began,
    /// <summary>A sound shorter than any word has ended.</summary>
    Click,
    /// <summary>Read the sentence so far, while the owner still talks.</summary>
    Partial,
    /// <summary>The request got too long for one reading: read <see cref="Listener.Cut"/> to <see cref="Listener.From"/> now. It goes on after that.</summary>
    Cut,
    /// <summary>The owner went quiet. Read it now, and once more a moment later.</summary>
    First, Second,
    /// <summary><see cref="Listener.Words"/> are a request now.</summary>
    Act,
    /// <summary>Real speech, and no words in it.</summary>
    Missed,
    /// <summary>It went on for longer than anyone asks for something.</summary>
    Endless,
}

/// <summary>
/// Decides when a request from the microphone begins, joins, ends or acts early. It gets loudness and readings and keeps no sound.
/// Time is the length of the sound it heard, so ten minutes of silence are a loop in a test.
/// </summary>
/// <param name="quick">These words may act as soon as both readings agree (<see cref="Quick"/>).</param>
public sealed class Listener(Func<string, bool> quick)
{
    /// <summary>Sound kept from before the first word, and from before the talk key.</summary>
    public const double Before = 0.5, BeforeKey = 0.3;
    /// <summary>Sound kept on both sides of the words while the PC plays: enough for a soft first or last letter, too little for a word of a video.</summary>
    public const double Beside = 0.2;
    /// <summary>Quiet before the first and the second reading. Longer is safer: a reading of a sentence that is cut too early can be wrong.</summary>
    public const double FirstAt = 0.12, SecondAt = 0.30;
    /// <summary>
    /// Between two readings while the owner talks, and the length up to which that is worth its time. A reading takes 50 to 90 ms for up to
    /// eight seconds of speech (the owner's log), so what a sentence opens is known a word after it was said, and whether they talk over Onyx too.
    /// </summary>
    public const double PartialEvery = 0.3, PartialMost = 15;
    /// <summary>Clicks and key taps are shorter than any word. Speech this long must have words in it. Sound this long is music or a crowd.</summary>
    public const double Blip = 0.15, Speech = 0.5, Longest = 90;
    /// <summary>A request is read in parts of about this length, cut where the owner last drew breath.</summary>
    public const double Part = 40;
    /// <summary>
    /// The shortest pause that ends a request. <see cref="OpenTalk.Pause"/> says 0.6 s for "open Notes", which would cut
    /// "open Notes, in Word". An app name that is surely whole is on the <see cref="Quick"/> list and acts sooner than that.
    /// </summary>
    public const double ShortestPause = 0.8;

    private readonly RoomEar ear = new();
    private double voicedFrom, used, keyFrom, peeked, breath;
    private int asked;
    /// <summary>The loudest 50 ms of Onyx's own voice in this request, and the 50 ms under way.</summary>
    private double hers, part, parted;
    /// <summary>The owner is this much nearer to the microphone than Onyx's voice out of a headset.</summary>
    // shortcut: a guess that was tried on Emma's voice at a sixth of the owner's loudness; a wrong one only reads her sentence from its middle.
    private const double Nearer = 2;

    /// <summary>Hands-free: speech opens a request. A request that is open already is always heard to its end.</summary>
    public bool On { get; set; }
    /// <summary>Something runs that "stop" can end. Else "cancel" is only the start of "cancel the meeting".</summary>
    public bool Busy { get; set; }
    /// <summary>The PC plays sound that the microphone hears.</summary>
    public bool Playing { get; set; }
    /// <inheritdoc cref="RoomEar.Faint"/>
    public bool Faint { set => ear.Faint = value; }
    /// <inheritdoc cref="RoomEar.Start"/>
    public float Start => ear.Start;
    /// <summary>Onyx speaks, and the microphone may hear that.</summary>
    public bool Over { get; set; }
    public bool Held { get; private set; }
    /// <summary>In the open request somebody was much louder than Onyx's own voice.</summary>
    public bool Loudly { get; private set; }
    /// <summary>A request is being spoken.</summary>
    public bool Open { get; private set; }
    /// <summary>Seconds of sound heard so far.</summary>
    public double Now { get; private set; }
    /// <summary>Where the sound of the open request starts, and where it ends so far.</summary>
    public double From { get; private set; }
    /// <summary>Where the part of <see cref="Cue.Cut"/> starts. It ends at <see cref="From"/>.</summary>
    public double Cut { get; private set; }
    public double To => ear.Playing && !Held ? Math.Min(Now, LastVoice + Beside) : Now;
    /// <summary>When the first sound of the open request began, and the last voice of all.</summary>
    public double Onset => voicedFrom;
    public double LastVoice => ear.LastVoice ?? 0;
    /// <summary>Changes with every <see cref="Cue.Began"/> and when the request is over. A reading belongs to the turn it was asked in.</summary>
    public int Turn { get; private set; }
    /// <summary>The key is down, and all of its sound so far was listened to. False: Onyx's own voice still played, or the microphone changed.</summary>
    public bool Whole => Held && used <= keyFrom;
    /// <summary>Counts requests: it stays the same while more speech joins one.</summary>
    public int Request { get; private set; }
    public string? Words { get; private set; }
    /// <summary>The reading at the quiet edge.</summary>
    public string? First { get; private set; }
    /// <summary>Both readings are the same, letter for letter.</summary>
    public bool Same => First is not null && First == Words;

    /// <summary>One window of about 10 ms.</summary>
    public Cue Hear(float level, double seconds)
    {
        Now += seconds;
        // A voice that was there before the video is the owner's, and would be taken for the video: it may end first.
        if (!Playing || !Open || Now - Onset is < 2 or > 10) ear.Playing = Playing;
        var edge = ear.Hear(level, seconds, Now);
        if (Open && Now - voicedFrom > Longest)
        {
            if (!Held) return Cue.Endless;
            // A held key has no limit. It is only not read early any more, but what was read must not count as all of it once the owner goes on.
            if (edge != RoomEar.Edge.Began) return Cue.None;
        }
        if (edge == RoomEar.Edge.Began)
        {
            if (!Open && !On && !Held) return Cue.None;
            if (!Open) Begin(ear.Onset ?? Now);
            Turn++; asked = 0; First = Words = null;
            return Cue.Began;
        }
        if (!Open) return Cue.None;
        if (ear.Voiced)
        {
            if (Louder(level, seconds))
            {
                Loudly = true;
                // Speech recognition goes on with the voice it began with and leaves a "stop" over it out, so the owner's words are read alone.
                From = Math.Max(From, Now - Before); voicedFrom = peeked = Now - Beside;
                Turn++; asked = 0; First = Words = null;
                return Cue.Began;
            }
            // Without a breath in it, between two sounds.
            if (!Held && Now - From > Part && (breath > From || ear.Quiet >= 0.02))
            {
                Cut = From;
                From = breath > From ? breath : Now;
                return Cue.Cut;
            }
            // Not in the quiet after a word: it may be the last one, and its reading must not wait behind this one.
            // Nor a faint one, which is mostly somebody else's: it is read once it is over.
            if (ear.Quiet > 0 || Now - peeked < PartialEvery || Now - From > PartialMost || (ear.Distant && !Held)) return Cue.None;
            peeked = Now;
            return Cue.Partial;
        }
        // Rounding: twelve windows of 0.01 s are a little less than 0.12.
        var quiet = ear.Quiet + 0.001;
        var blip = LastVoice - voicedFrom < Blip;
        if (quiet >= FirstAt && asked == 0) breath = Now;
        if (asked == 0 && quiet >= FirstAt) { asked = 1; return blip ? Cue.Click : Cue.First; }
        if (asked == 1 && quiet >= SecondAt)
        {
            asked = 2;
            if (!blip) return Cue.Second;
            if (!Held) Clear();
            return Cue.None;
        }
        return !Held && Words is { } words && quiet >= Math.Max(ShortestPause, OpenTalk.Pause(words)) ? Cue.Act : Cue.None;
    }

    /// <summary>Somebody much louder than Onyx's own voice talks over it.</summary>
    private bool Louder(float level, double seconds)
    {
        if (!Over || Held) return false;
        part += level * seconds; parted += seconds;
        if (parted < 0.0495) return false;
        var now = part / parted; part = parted = 0;
        // Its first syllables say nothing yet about how loud it is.
        var louder = hers > 0 && Now - voicedFrom > 0.4 && now > hers * Nearer;
        hers = Math.Max(hers, now);
        return louder;
    }

    private void Begin(double onset)
    {
        Open = true; Loudly = false; Request++; hers = part = parted = 0;
        voicedFrom = peeked = onset; breath = 0;
        From = Math.Max(Held ? keyFrom : onset - (ear.Playing ? Beside : Before), used);
    }

    /// <summary>A reading is ready.</summary>
    /// <param name="turn"><see cref="Turn"/> when it was asked for.</param>
    /// <param name="words">Null: the reading failed.</param>
    public Cue Got(int turn, bool second, string? words)
    {
        // The owner went on meanwhile, or it is over.
        if (turn != Turn || !Open) return Cue.None;
        if (!second)
        {
            First = words;
            // Stop must not wait for the pause.
            if (Held || !Busy || words is null || OpenTalk.Kind(OpenTalk.Direct(words) ?? words) != OpenTalkKind.Stop) return Cue.None;
            Words = words;
            return Cue.Act;
        }
        words ??= First;
        if (Held) { Words = words; return Cue.None; }
        if (string.IsNullOrWhiteSpace(words))
        {
            if (LastVoice - voicedFrom >= Speech) return Cue.Missed;
            Clear();
            return Cue.None;
        }
        Words = words;
        return First is not null && OpenTalk.Key(First) == OpenTalk.Key(words) && quick(words) ? Cue.Act : Cue.None;
    }

    /// <summary>
    /// The request is over: it was acted on, or it must be forgotten. Later speech starts a new one without these words, and the rest
    /// of a sentence that is still being spoken belongs to neither.
    /// </summary>
    public void Clear()
    {
        used = Math.Max(used, ear.Voiced ? Now : Math.Min(Now, LastVoice + FirstAt));
        Open = false; Turn++; asked = 0; First = Words = null;
    }

    /// <summary>
    /// So many seconds before a key that goes down now are its own: the first syllable is often a little early. Not what belonged to the request or the hold
    /// before it, and not a voice that was over already.
    /// </summary>
    public double Lead => Math.Clamp(Now - Math.Max(used, ear.Voiced ? 0 : LastVoice + FirstAt), 0, BeforeKey);

    /// <summary>The talk key: while it is down only the key ends a request.</summary>
    public void Hold(bool down)
    {
        var lead = Lead;
        Clear();
        Held = down;
        if (!down) return;
        keyFrom = used = Now - lead;
        // Already talking when the key goes down.
        if (ear.Voiced) Begin(Now);
    }

    /// <summary>Time passes, but nothing is heard: Onyx's own voice is playing.</summary>
    public void Skip(double seconds)
    {
        Now += seconds;
        if (Open) Clear();
        used = Now;
    }
}
