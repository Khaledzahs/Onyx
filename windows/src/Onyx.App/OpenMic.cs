using System.Diagnostics;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Onyx.Core;

namespace Onyx.App;

/// <summary>What else this PC does with sound.</summary>
/// <param name="Call">Another app records.</param>
/// <param name="Playing">Sound has come out of the speakers for a while.</param>
/// <param name="Speakers">The microphone hears what the PC plays, Onyx's voice too. False with headphones.</param>
internal readonly record struct Sounds(bool Call, bool Playing, bool Speakers);

/// <summary>
/// Hands-free: turns all that the microphone hears into requests until the owner closes it, and reads along while the talk key is down. The name
/// is not needed; it only removes every doubt who the words are for. While hands-free is off, nothing but the talk key makes it listen.
/// The sound stays in memory, and only as long as a request is being spoken. Everything but the readings runs on the UI thread.
/// The microphone, the clock and the reader come from outside, so the checks run it without any of them.
/// </summary>
internal sealed class OpenMic
{
    /// <summary>Seconds a bare "yes" is surely the answer to its question, and the next words belong to the bare name.</summary>
    public const double AnswerSeconds = 12, NameSeconds = 8;
    /// <summary>Onyx's voice still sounds in the room this long. Talk that began up to this long after it can be a piece of it. It can be read this much later.</summary>
    private const double EchoSeconds = 0.3, EchoOnsetSeconds = 0.7, EchoReadSeconds = 5;
    /// <summary>A microphone without sound for this long is dead, since silence is sound too. A dead one is tried again ever more rarely.</summary>
    private const double DeadSeconds = 3, MostDeadSeconds = 60;
    /// <summary>So often a dead microphone is opened again by itself: after 3, 6, 12, 24 and 48 seconds. Then only another device or the owner starts it anew.</summary>
    internal const int MostTries = 5;
    /// <summary>So long the console says why words were left alone.</summary>
    private const double IgnoredSeconds = 8;
    /// <summary>A video is noticed about this long after it starts (<see cref="OtherSound"/>), so words that are younger may still be one.</summary>
    private const double NoticeSeconds = 1.5;
    private const double HumHz = 100;

    private readonly Engine engine;
    private readonly Settings settings;
    private readonly Func<float[], CancellationToken, Task<Reading>> read;
    private readonly Listener ear;
    private readonly Quick quick = new();

    /// <summary>Why speech cannot be read, for the pill. Null: it can.</summary>
    public Func<string?> Trouble { get; init; } = () => null;
    /// <summary><see cref="Mic.Resting"/>.</summary>
    public Func<bool> Resting { get; init; } = () => false;
    /// <summary>Only the owner's voice counts, and it is known.</summary>
    public Func<bool> Known { get; init; } = () => false;
    /// <summary>Opens the microphone again.</summary>
    public Action Restart { get; init; } = () => { };
    /// <summary>The owner said "stop listening".</summary>
    public Action Close { get; init; } = () => { };
    /// <summary><see cref="Main.OpenMicStatus"/>.</summary>
    public Action<string?> Show { get; init; } = _ => { };
    /// <summary><see cref="Main.Speaking"/>.</summary>
    public Func<(bool Now, string Last)> Speaking { get; init; } = () => (false, "");
    /// <summary><see cref="Voice.Aside"/>.</summary>
    public Func<bool> Aside { get; init; } = () => false;
    public Func<Sounds> Around { get; init; } = () => new(false, false, true);
    /// <summary>In <see cref="Stopwatch"/> ticks.</summary>
    public Func<long> Clock { get; init; } = Stopwatch.GetTimestamp;
    /// <summary><see cref="Engine.Voice"/>. "Off" without words says that nothing comes of the sound, so it is told only once that is known.</summary>
    public Action<bool, bool> Speaks { get; init; }
    /// <summary>The owner says something to Onyx, so it should stop talking. A sound alone is no reason: a chair or a cough would cut every answer.</summary>
    public event Action? Loud;
    /// <summary>The owner is speaking to Onyx, so its voice must not start now. In a call or over a video nobody knows yet whether it is for Onyx.</summary>
    public bool Talking => ear.Held || (ear.Open && !Among && stranger != ear.Request);
    /// <summary>
    /// The owner's voice, for a notification, which can wait. With a headset the friends of a call are not in the microphone. Out of the loudspeakers they are,
    /// and nobody can tell the two apart, so there they hold nothing back.
    /// </summary>
    public bool Voiced => ear.Held || (ear.Open && stranger != ear.Request && (!Among || !Around().Speakers));
    /// <summary>Seconds of sound in memory.</summary>
    public double Kept => rate == 0 ? 0 : sound.Count / (double)rate;
    /// <summary>How many readings are under way.</summary>
    public int Readings { get; private set; }

    // ---- what the console and the test recorder say of it ----

    /// <summary>The last words that were left alone, and what helps. Null after a few seconds, or once something was understood.</summary>
    public (string Why, string Fix)? Ignored => ignored is var (why, fix, at) && Now - at < IgnoredSeconds ? (why, fix) : null;
    private (string Why, string Fix, double At)? ignored;
    /// <summary>Somebody speaks and it is taken down: a request of hands-free, or anything while the key is down.</summary>
    public bool Hearing => ear.Open && ear.Request != stranger;
    /// <summary>The microphone is known to be gone or refused. Waiting for the silence to say so showed "Listening" for three seconds more.</summary>
    public Func<bool> Lost { get; init; } = () => false;
    /// <summary>Sound arrived a moment ago, and the microphone is still there.</summary>
    public bool Capturing => soundAt > 0 && Now - soundAt <= DeadSeconds && arrived && !Lost();
    /// <summary>Why words cannot be read. Null: they can.</summary>
    public string? Why => trouble;
    /// <summary>Something that is no request happened with the talk key: why, and what helps.</summary>
    public void Hint(string why, string fix) => ignored = (why, fix, Now);
    /// <summary>A dead microphone is still opened again by itself.</summary>
    public bool Trying => tries < MostTries;
    private int tries;
    /// <summary>A buffer came since it was opened.</summary>
    private bool arrived;

    /// <summary>The owner pressed Try again, or Windows has another microphone.</summary>
    public void Retry() { (tries, deadFor, restartedAt, soundAt) = (0, DeadSeconds, Now, Now); arrived = false; Restart(); Look(); }

    /// <summary>These words are no request. It says so, for the owner cannot see a reason that is only in the log.</summary>
    /// <param name="shows">Only for what may have been the owner's: nobody wants to read that a film was ignored.</param>
    private void Drop(string reason, string why, string fix, string? words = null, bool shows = true, Reading? got = null)
    {
        if (shows) ignored = (why, fix, Now);
        if (Trail.On) Trail.Note("dropped", new { id = Id, reason, why, words, who = Owner(got), from = ear.Open ? Ticks(ear.Onset) : (long?)null, to = ear.Open ? Ticks(ear.LastVoice) : (long?)null });
    }
    /// <summary>Whose voice it was, for the test recorder. Null: nobody looked, because only one voice matters when "Only my voice" is on.</summary>
    private static string? Owner(Reading? got) => got?.Who?.ToString().ToLowerInvariant();
    /// <summary>The number of the request that is being spoken, for the test recorder.</summary>
    private string Id => $"U{ear.Request}";

    /// <summary>The loudness from which a sound counts as speech in this room, for the reason of a missed command.</summary>
    public float Least => ear.Start;

    // The sound since a little before now, or since the open request began. "heard" samples of it went through the listener.
    private readonly List<float> sound = new();
    private int rate, heard;
    /// <summary>A moment of the listener's time and the clock at that moment.</summary>
    private (double At, long Ticks) sync;
    /// <summary>The last sample as it came and after the filter.</summary>
    private double raw, clean;

    private CancellationTokenSource turn = new();
    private int missed;
    private long? read1, read2;
    /// <summary>How many readings the request with this number got while it was spoken.</summary>
    private (int Request, int Count) partials;
    /// <summary>The words of the request with this number that were cut off its sound (<see cref="Cue.Cut"/>). Null: they could not be read.</summary>
    private (int Request, Task<string?> Words) parts;
    private Reading? last;
    /// <summary>All of the open request so far, too short to know the voice by. Whether it was the owner's is asked once the pause after it is over.</summary>
    private Reading? unsure;
    private string? trouble;
    /// <summary>The request with this number began with the name.</summary>
    private int named;
    /// <summary>The request with this number is somebody else's voice so far, or surely the owner's.</summary>
    private int stranger, owner;
    /// <summary>The last reading of talk that may be for somebody else.</summary>
    private string sofar = "";
    /// <summary>What was asked last, and how many requests there were then.</summary>
    private (string? Text, int Requests) question;
    private bool away, on, voiced, worded, dictated;
    /// <summary>Until when an answer counts, the request after the bare name, and the rest of a sentence of which a quick command was done already.</summary>
    private double openUntil, namedUntil, restUntil;
    private double soundAt, restartedAt, deadFor = DeadSeconds, spokeAt = double.MinValue, droppedAt = double.MinValue;

    public OpenMic(Engine engine, Settings settings, Func<float[], CancellationToken, Task<Reading>> read)
    {
        this.engine = engine; this.settings = settings; this.read = read;
        Speaks = engine.Voice;
        ear = new Listener(words => quick.Is(words, ear!.Now));
        engine.Told += (kind, _) => { if (kind == Tell.Question) { question = (engine.Question, engine.Requests); openUntil = Now + AnswerSeconds; Look(); } };
        // Words from before a stop never run after it.
        engine.Halted += () => { openUntil = namedUntil = restUntil = 0; Forget(); Look(); };
    }

    private double Now => Clock() / (double)Stopwatch.Frequency;
    /// <summary>When the owner began the request they are saying, else now. It decides whether a request is in time: a long one ends much later.</summary>
    private double Since => ear.Open && !ear.Held ? Ticks(ear.Onset) / (double)Stopwatch.Frequency : Now;

    /// <summary>The installed apps.</summary>
    public IReadOnlyList<string> Apps { set => quick.Apps = value; }

    /// <summary>The PC is locked or asleep: the only thing besides the owner that closes the microphone, until they are back.</summary>
    public bool Away
    {
        get => away;
        set { away = value; (soundAt, deadFor, tries, arrived) = (Now, DeadSeconds, 0, false); openUntil = namedUntil = restUntil = 0; Forget(); if (value) { sound.Clear(); heard = 0; ear.Skip(0); } Look(); }
    }

    /// <summary>The owner is in a call, or the PC plays sound.</summary>
    private bool Others => near != Nearby.Quiet;
    /// <summary>What else was heard since the open request began. A film can be silent again before the pause after its last sentence is over.</summary>
    private Nearby near;

    /// <summary>The name came just before: "Onyx." "Open Discord.", or "Onyx, scroll down ... and click the third result", where the scroll did not wait for the rest.</summary>
    private bool AfterName => Since < namedUntil || (Since < restUntil && !Others);

    /// <summary>The owner said the name before or in this request, or holds the key, so it may tell them that it did not understand.</summary>
    private bool Called => ear.Held || AfterName || named == ear.Request;

    /// <summary>The words may be a film's, or for a friend. The AI gets them all the same and tells, but until then nothing waits for them, shows them or falls silent.</summary>
    private bool Among => !Called && (Others || Room || Unnamed);

    /// <summary>The owner wants to be heard only after the name, and this has none. An answer to a question needs none.</summary>
    private bool Unnamed => (settings.WakeWord || engine.LeftAlone) && !Called && !engine.Expecting && Since >= openUntil;
    /// <summary>It waits for the name now.</summary>
    public bool Asleep => settings.OpenMic && (settings.WakeWord || engine.LeftAlone) && !ear.Held && !AfterName && !(ear.Open && Called) && !engine.Expecting && Since >= openUntil;

    /// <summary>
    /// Onyx and Mega talk out of the loudspeakers, and the microphone hears that. Then only a stop, a name at the beginning, the talk key and a voice
    /// that is much louder than theirs are the owner's. All else is dropped and not judged.
    /// </summary>
    private bool Room => engine.TheyTalk && Over && !ear.Loudly && Around().Speakers && owner != ear.Request;

    /// <summary>Without the name, too, nobody but the owner can have said these words, so the AI may think before the pause is over.</summary>
    private bool Alone => !Others && (!Around().Speakers || (Now - Since >= NoticeSeconds && Now - spokeAt >= EchoReadSeconds));

    /// <summary>The request began while Onyx spoke, so there can be a piece of its voice in it: a headset lets some of it through too.</summary>
    private bool Over => Since - spokeAt < EchoOnsetSeconds;

    // ---- the sound -----------------------------------------------------------------------------------------------

    /// <summary>A piece of sound, in order.</summary>
    /// <param name="ticks">The clock when its last sample was there.</param>
    public void Sound(float[] mono, int hz, long ticks)
    {
        // Also while the owner's voice is learned: the stream works, though nothing here listens to it.
        soundAt = Now; deadFor = DeadSeconds; tries = 0; arrived = true;
        if (away) return;
        if (hz != rate) { Forget(); sound.Clear(); heard = 0; rate = hz; }
        sound.AddRange(mono);
        sync = (ear.Now + (sound.Count - heard) / (double)rate, ticks);
        Look();
        // In a talk of the two it would be deaf for minutes, and the owner could not cut in.
        var deaf = Around().Speakers && !engine.TheyTalk && soundAt - spokeAt < EchoSeconds;
        var window = rate / 100;
        // Hum and a constant offset are louder than speech in some microphones, and lie below it.
        var keep = 1 / (1 + 2 * Math.PI * HumHz / rate);
        while (sound.Count - heard >= window)
        {
            double sum = 0;
            for (int i = heard; i < heard + window; i++)
            {
                clean = keep * (clean + sound[i] - raw); raw = sound[i];
                sum += clean * clean;
            }
            heard += window;
            if (deaf)
            {
                if (ear.Open && !ear.Held && Talking) Drop("spoken over", "I spoke at that moment, so I lost what you said.", "Say it again.");
                ear.Skip(window / (double)rate);
            }
            else Do(ear.Hear((float)Math.Sqrt(sum / window), window / (double)rate));
        }
        if (voiced && !ear.Open) Voice(false, false);
        // Half a second before the first word is kept, and the first word is only noticed after it began.
        var old = Index(ear.Open ? Math.Min(ear.From, ear.Now - 1) : ear.Now - 1);
        if (old > rate / 10) { sound.RemoveRange(0, old); heard -= old; }
    }

    private int Index(double time) => Math.Max(0, heard - (int)((ear.Now - time) * rate));
    private long Ticks(double time) => sync.Ticks - (long)((sync.At - time) * Stopwatch.Frequency);

    /// <summary>A few times a second: windows run out, a dead microphone is opened again, and the status is right.</summary>
    public void Tick()
    {
        // It is still being opened, or closed on purpose.
        if (soundAt == 0 || Resting()) { soundAt = Now; deadFor = DeadSeconds; arrived = false; sound.Clear(); heard = 0; }
        // It looks at the model files on the disk, too slow for every piece of sound.
        trouble = Trouble();
        if (!away && Trying && Now - soundAt > deadFor && Now - restartedAt > deadFor)
        {
            if (deadFor == DeadSeconds) AppLog.Info("mic", "no sound, so it is opened again");
            tries++;
            if (!Trying) AppLog.Info("mic", "no sound after every try: it waits for another microphone or for the owner");
            Trail.Note("mic retry", new { attempt = tries });
            restartedAt = Now;
            deadFor = Math.Min(deadFor * 2, MostDeadSeconds);
            Forget();
            Restart();
        }
        Look();
    }

    /// <summary>What it should do now, by everything that may have changed.</summary>
    private void Look()
    {
        var now = Now;
        var around = Around();
        // Closed in the middle of a sentence: that sentence is not for Onyx either.
        if (on && !settings.OpenMic) { openUntil = namedUntil = 0; engine.LeftAlone = false; Forget(); }
        on = settings.OpenMic;
        // The question was answered in the typed box, so what the room says is no answer any more.
        if (openUntil > 0 && question != (engine.Question, engine.Requests)) openUntil = 0;
        // An answer can only come after the question was heard.
        if (Speaking().Now) { spokeAt = now; if (openUntil > now) openUntil = now + AnswerSeconds; }
        var open = on && !away;
        ear.On = open && trouble is null;
        var also = around.Call ? Nearby.Call : around.Playing ? Nearby.Sound : Nearby.Quiet;
        if (!ear.Open || near == Nearby.Quiet || also == Nearby.Call) near = also;
        (engine.Nearby, engine.Speakers) = (near, around.Speakers);
        ear.Busy = engine.Running || engine.TheyTalk;
        ear.Playing = around.Playing;
        ear.Faint = Known();
        ear.Over = Speaking().Now;
        Show(!open ? null
            : trouble is not null ? trouble
            : now - soundAt > DeadSeconds || Lost() ? "No microphone"
            : Since < namedUntil ? "Yes?" : "Listening");
    }

    // ---- the words -----------------------------------------------------------------------------------------------

    private void Do(Cue cue)
    {
        if (ear.Held && dictated) return;
        switch (cue)
        {
            case Cue.Began: if (Trail.On) Trail.Note("speech began", new { id = Id, held = ear.Held }, Ticks(ear.Onset)); NextTurn(); if (!Among) Voice(true, false); break;
            case Cue.Click: Voice(false, false); break;
            // A reading keeps the next one waiting.
            case Cue.Partial: if (Readings == 0) Read(cue); break;
            case Cue.Cut: parts = (ear.Request, Part(Before, ear.Request, Piece(ear.Cut, ear.From), rate)); break;
            case Cue.First:
                if (Trail.On) Trail.Note("speech paused", new { id = Id }, Ticks(ear.LastVoice));
                NextTurn();
                // A short word was not read yet, and it may be "stop". Its reading tells.
                if (worded) Voice(false, true);
                Read(cue);
                break;
            case Cue.Second: Read(cue); break;
            case Cue.Act: if (unsure is { } got) Stranger(cue, ear.Turn, got); else Act(ear.Words!); break;
            case Cue.Missed or Cue.Endless:
                var called = Called;
                if (cue == Cue.Missed) Drop("no words", "I heard you but could not make out the words.", "Say it again, a little closer to the microphone."); else Drop("too long", "That went on for too long.", "Say it in parts.");
                Forget();
                if (called && cue == Cue.Missed) Missed(false);
                else if (called) engine.EndListening("That was too long. Say it in parts.");
                break;
        }
    }

    /// <summary>The owner pressed "Wake now": as if they had said the name.</summary>
    public void Wake() => Named();

    private void Named()
    {
        namedUntil = Now + NameSeconds;
        engine.LeftAlone = false;
        engine.Say("Yes?");
        Look();
    }

    /// <summary>Readings that were asked for before this moment say nothing any more. One that waits for the engine need not even start.</summary>
    private void NextTurn() { turn.Cancel(); turn = new(); read1 = read2 = null; last = unsure = null; sofar = ""; }

    private void Forget() { ear.Clear(); NextTurn(); Voice(false, false); }

    private void Voice(bool on, bool words)
    {
        // In a call nobody was told of the voice, but a plan may have begun.
        if (!on && !words && !voiced) { if (!ear.Held) engine.Forget(); return; }
        voiced = on || words; worded = words;
        // The key can be a shortcut until the engine was told that it listens.
        if (!ear.Held || engine.Listening) Speaks(on, words);
    }

    private int Partials => partials.Request == ear.Request ? partials.Count : 0;

    private Task<string?> Before => parts.Request == ear.Request && parts.Words is { } words ? words : Task.FromResult<string?>("");

    private List<float> Piece(double from, double to) => sound.GetRange(Index(from), Index(to) - Index(from));

    /// <summary>Null: it failed, or nobody waits for it any more.</summary>
    private async Task<Reading?> Ask(List<float> audio, int hz, CancellationToken token)
    {
        Readings++;
        var (id, from) = (Id, Stopwatch.GetTimestamp());
        try
        {
            var got = await Task.Run(() => read(AudioMath.Resample(audio, hz), token), token);
            if (Trail.On) Trail.Note("reading", new { id, ms = (int)Stopwatch.GetElapsedTime(from).TotalMilliseconds, seconds = Math.Round(audio.Count / (double)hz, 2), count = got.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length });
            return got;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception e) { Native.Log("hands-free", e); Trail.Note("recognition failed", new { id, error = e.GetType().Name }); return null; }
        finally { Readings--; }
    }

    /// <summary>The words of a request up to a cut, with those from before the last one.</summary>
    private async Task<string?> Part(Task<string?> before, int request, List<float> audio, int hz)
    {
        // The owner cannot say all of it again, so a failed reading is made once more.
        var got = await Ask(audio, hz, CancellationToken.None) ?? await Ask(audio, hz, CancellationToken.None);
        if (await before is not { } earlier || got is null) return null;
        // It stays open: the owner may speak next, without a pause.
        if (got.Who is Whose.Other or Whose.Unsure) return earlier;
        var words = $"{earlier} {got.Text.Trim()}".Trim();
        // Fewer than a word in two seconds is music or a crowd. So many seconds of talk without the name in a call, or while the PC plays, are no request.
        var talk = got.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= audio.Count / (double)hz / 2;
        if (request == ear.Request && ear.Open && (!talk || (Among && OpenTalk.Direct(words) is null))) { Drop("long talk", "That was a long talk without my name, so I left it alone.", "Say “Onyx” first.", words, Among); Forget(); droppedAt = Now; }
        return words;
    }

    private async void Read(Cue kind)
    {
        var (mine, asked, request, before, hz) = (ear.Turn, turn, ear.Request, Before, rate);
        if (kind == Cue.Partial) partials = (request, Partials + 1);
        var got = await Ask(Piece(ear.From, ear.To), hz, asked.Token);
        var earlier = await before;
        // The owner went on, or the request is over.
        if (asked != turn || !ear.Open || (kind == Cue.Partial ? request != ear.Request : mine != ear.Turn)) return;
        if (got is { Who: Whose.Other or Whose.Unsure })
        {
            var stop = Halts(got);
            if (stop is null && earlier is not { Length: > 0 }) { Stranger(kind, mine, got); return; }
            // Only the stop goes on, and none of what else was said. Without one the owner said enough before it.
            got = got with { Text = stop ?? "", Other = null };
        }
        if (got is { Who: Whose.Owner }) (owner, stranger) = (request, 0);
        var words = got is null || earlier is null ? null : $"{earlier} {got.Text.Trim()}".Trim();
        // A second reading of only the last part would look to the AI like another request.
        if (got is not null && kind != Cue.Partial) last = earlier is { Length: > 0 } ? got with { Other = null } : got;
        if (kind == Cue.First) read1 = Clock();
        if (kind == Cue.Second) read2 = Clock();
        var (over, spoken) = (Over && !ear.Held, Speaking().Last);
        // Its own voice is no word of the owner: it cuts nothing, shows nowhere and holds nothing up.
        // A "stop" is the owner's though it sounds like the "rest of" it is just saying, unless it says that very word.
        var own = words is not null && over && OpenTalk.Hers(words, spoken) && !(OpenTalk.Direct(words) is null && OpenTalk.Refuses(words) && OpenTalk.Interrupts(words, spoken, true));
        var theirs = words is null || own ? "" : over ? OpenTalk.Rest(words, spoken) : words;
        if (over && engine.TheyTalk)
        {
            // In a talk of the two the voice hardly pauses, so the owner's words stand in the middle of theirs.
            var his = Duo.Owners(words ?? "", spoken, out var goesOn);
            if (his is not null) (own, theirs) = (false, his);
            else if (words is not null && Duo.Own(words, spoken)) (own, theirs) = (true, "");
            // A stop that is only the beginning of a sentence has gone on by the next reading.
            var sure = his is not null && Duo.Ends(his) && (goesOn || kind != Cue.Partial || his == sofar);
            sofar = his ?? "";
            if (sure) { Loud?.Invoke(); Act(his!); return; }
        }
        if (!ear.Held && OpenTalk.Phantom(theirs)) theirs = "";
        // The voice check knows the owner, so a call, a film or a video that has just begun did not say this. Right after Onyx spoke a piece of its voice can be in the sound.
        var known = got is { Who: Whose.Owner } && !over;
        // A breath after the name is no end of it. Only the second reading, after a longer quiet, says that the name stands alone.
        if (kind == Cue.First && !ear.Held && named != ear.Request && OpenTalk.Calls(theirs)) { Do(ear.Got(mine, false, words)); return; }
        if (!ear.Held && named != ear.Request && OpenTalk.Names(theirs, kind != Cue.Partial))
        {
            named = ear.Request;
            // The bare name is over, and what comes next is the request.
            if (OpenTalk.Direct(theirs) is null) { Loud?.Invoke(); ear.Clear(); NextTurn(); Named(); return; }
        }
        // "Mega, ..." into the talk of the two. No line of theirs has a name in it.
        if (!ear.Held && engine.TheyTalk && Duo.To(theirs) is not null) named = ear.Request;
        if (Among)
        {
            // Only a stop counts at once. Onyx's voice in a headset leaves no pause after it, and two readings with nothing after it are as good: "stop the car" has gone on by then.
            var whole = kind != Cue.Partial || (Over && theirs.Length > 0 && theirs == sofar);
            sofar = theirs;
            if (whole && OpenTalk.Kind(theirs) == OpenTalkKind.Stop && OpenTalk.For(theirs, new Moment(Busy: engine.Running || Speaking().Now, Others: true, Many: engine.Many)) == Meant.Act)
            {
                if (Speaking().Now) Loud?.Invoke();
                Act(words!);
                return;
            }
            if (kind != Cue.Partial && theirs.Length > 0 && !Unnamed) engine.Early(theirs, near: near, own: known);
        }
        else if (words is not null && (!ear.Held || engine.Listening))
        {
            Voice(kind == Cue.Partial && !own, theirs.Length > 0);
            if (theirs.Length > 0)
            {
                if (got is { Lost: false } && (!over || OpenTalk.Interrupts(words, spoken, kind == Cue.Second))) Loud?.Invoke();
                engine.Hearing(theirs);
                engine.Early(Mine(theirs), Alone, own: known && !Others);
            }
        }
        if (kind != Cue.Partial) Do(ear.Got(mine, kind == Cue.Second, words));
    }

    /// <summary>
    /// A stop that may be the owner's: a word is too short to know a voice by, and over the voice out of the loudspeakers two are in the sound. It does no harm,
    /// and the owner must always be able to end what runs. Any other word needs their voice.
    /// </summary>
    /// <returns>Only the stop. Null: there is none.</returns>
    private string? Halts(Reading got)
    {
        if (got.Who != Whose.Unsure && !(Over && Around().Speakers)) return null;
        var said = Duo.Owners(got.Text, Speaking().Last, out _) ?? got.Text;
        said = OpenTalk.Direct(said) ?? said;
        return Duo.Ends(said) ? said : null;
    }

    /// <summary>Somebody else speaks. It holds nothing up, shows nowhere and is no request.</summary>
    /// <remarks>Too short to tell, it may well have been the owner when they were asked something, or when it is the name.</remarks>
    private void Stranger(Cue kind, int mine, Reading got)
    {
        if (ear.Held) return;
        // Too short to tell is no news in the middle of a request: it may be the owner's until it is over.
        if (got.Who != Whose.Unsure) { stranger = ear.Request; Voice(false, false); }
        if (kind == Cue.Partial) return;
        if (kind == Cue.First) { Do(ear.Got(mine, false, "")); return; }
        // The name alone is too short to tell a voice by, and it asks for nothing: the request after it is judged by its own sound.
        if (got.Who == Whose.Unsure && !Others && !Over && named != ear.Request && OpenTalk.Calls(got.Text)) { named = ear.Request; Loud?.Invoke(); ear.Clear(); NextTurn(); Named(); return; }
        // "Don't ... send it": the first word waits for the rest as long as any other, and then all of it is judged by its sound. Alone it never acts.
        if (got.Who == Whose.Unsure && kind == Cue.Second && !string.IsNullOrWhiteSpace(got.Text)) { unsure = got; ear.Got(mine, true, got.Text); return; }
        // A cough is no answer to a question, and only the name counts as the name.
        var called = got.Who == Whose.Unsure && (Called || OpenTalk.Names(got.Text, true));
        var asks = called || (got.Who == Whose.Unsure && !string.IsNullOrWhiteSpace(got.Text) && !OpenTalk.Phantom(got.Text) && (engine.Expecting || Since < openUntil));
        Forget();
        // Counts only, no words: they tell later whether the owner's short words are taken for somebody else's.
        if (got.Text.Length > 0 && !asks)
            Drop("another voice", got.Who == Whose.Unsure ? "That was too short or too unclear to know your voice." : "That did not sound like your voice.", "Hold the talk key, or teach me your voice again in Settings, Audio.", got.Text, got: got);
        if (asks) Missed(false, called); else AppLog.Info("hands-free", $"another voice: left alone ({(got.Who == Whose.Unsure ? "too short to know" : "not like the owner's")}, {got.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} words)");
    }

    /// <summary>After the bare name the words are as good as said with it.</summary>
    private string Mine(string words) => AfterName && !OpenTalk.Names(words, true) ? "Onyx, " + words : words;

    private void Act(string words)
    {
        var (times, got) = (Heard(words), last);
        var (over, spoken, all) = (Over, Speaking().Last, words);
        var (his, talks) = (over && engine.TheyTalk ? Duo.Owners(words, spoken, out _) : null, engine.TheyTalk);
        var echo = over && his is null && (talks ? Duo.Own(words, spoken) : OpenTalk.Echoes(words, spoken)
            // A notification asks nothing, so a short piece of it is no answer either.
            || (Aside() && OpenTalk.Hers(words, spoken) && !Spoken.Commands(words)));
        if (echo) AppLog.Info("hands-free", $"heard its own voice, {words.Split(' ').Length} words: left alone");
        else if (over) words = his ?? OpenTalk.Rest(words, spoken);
        var other = words == all ? got?.Other : all;
        words = Mine(words);
        // "Say do it if you want it": over its voice nobody can tell whose yes that was.
        if (!echo && Since <= spokeAt && OpenTalk.Direct(words) is null && Asked.Bids(words)) { echo = true; AppLog.Info("hands-free", "a yes while it spoke: left alone"); }
        // "Want me to open it?" "Yeah." In a call that is an answer only right after the question, or with the name.
        var expecting = Since < openUntil || (Since - spokeAt < AnswerSeconds && spoken.TrimEnd().EndsWith('?')) || (engine.Expecting && (!Others || OpenTalk.Direct(words) is not null));
        var called = Called;
        var room = !called && Room && !Duo.Ends(words) && Duo.To(words) is null;
        if (room && !echo) AppLog.Info("hands-free", $"{words.Split(' ').Length} words in the talk of the two, maybe their own: left alone");
        // The end of talk whose beginning was dropped for its length is only half a sentence. It goes on after the next breath, a few seconds later.
        if (echo) Drop("own voice", "", "", all, false, got); else if (room) Drop("their talk", "I could not tell that from our own talk.", "Say “Onyx” or “stop” first.", all, got: got);
        // A stop and "stop listening" are always heard.
        var unnamed = !echo && !room && !expecting && Unnamed && OpenTalk.Direct(words) is null && !Duo.Ends(words) && Duo.To(words) is null && OpenTalk.Kind(words) is not (OpenTalkKind.Stop or OpenTalkKind.Off);
        if (unnamed) { Drop("no name", "I listen only after my name.", "Say “Onyx” first.", all, !Others, got); ear.Clear(); NextTurn(); Voice(false, false); return; }
        var tail = Among && Since - droppedAt < 5 && OpenTalk.Kind(words) != OpenTalkKind.Stop && !quick.Is(words, ear.Now);
        if (tail && !echo && !room) Drop("tail of a long talk", "", "", all, false, got);
        var id = Id;
        ear.Clear(); NextTurn();
        switch (echo || tail || room ? Meant.Drop : OpenTalk.For(words, new Moment(expecting, engine.Running || engine.MegaWorks || engine.TheyTalk, Others, engine.Many)))
        {
            case Meant.Drop when got is { Lost: true } && !echo && called: Missed(false); break;
            case Meant.Drop when !echo && !tail && !room: Drop("no request", "That did not sound like a request.", "Say “Onyx” first.", all, !Others, got); break;
            case Meant.Called:
                Named();
                break;
            case Meant.Off:
                openUntil = namedUntil = 0;
                Close();
                Look();
                break;
            case Meant.Act:
                (openUntil, namedUntil, missed, ignored) = (0, 0, 0, null);
                if (Trail.On) Trail.Note("accepted", new { id, words, by = "open mic", who = Owner(got), read = times.Read2 is { } r ? r : (long?)null }, times.T);
                if (OpenTalk.Direct(words) is not null) restUntil = times.T / (double)Stopwatch.Frequency + Listener.ShortestPause;
                quick.Said(words, ear.Now);
                engine.Heard(words, openMic: true, heard: other, times: times);
                Look();
                break;
        }
        // Only now: a step that waits for these words must not run before the engine has them.
        Voice(false, false);
    }

    private static bool? SameKey(string? first, string words) => first is null ? null : OpenTalk.Key(first) == OpenTalk.Key(words);

    /// <summary>When the words of the open request were spoken and read.</summary>
    private Times Heard(string words) => new(Ticks(ear.LastVoice), Ticks(ear.Onset), read1, read2, read2 ?? read1, ear.Same) { Partials = Partials, SameKey = SameKey(ear.First, words) };

    /// <summary>
    /// The owner said the name or held the key, and no words came of it. It asks once, tells once, and with the key up it is then silent until
    /// it understands. After the name they need not say it again.
    /// </summary>
    /// <param name="named">The name was there. A short word that nobody knows, after a question, is none.</param>
    public void Missed(bool key, bool named = true)
    {
        if ((trouble = Trouble()) is not null) { Look(); engine.EndListening(trouble); return; }
        missed++;
        if (missed == 1) { engine.EndListening("Say that again?"); if (!key && named) namedUntil = Now + NameSeconds; Look(); }
        else if (missed == 2 || key) engine.EndListening("I still did not catch that.");
    }

    // ---- the talk key --------------------------------------------------------------------------------------------

    /// <summary>The talk key is down. Its words are read along; the last reading, of the whole recording, is made after it.</summary>
    /// <param name="dictate">It is the dictation key: those words are for no request, so nothing here reads them.</param>
    public void Hold(bool dictate = false) { NextTurn(); Voice(false, false); dictated = dictate; ear.Hold(true); }

    /// <summary>So many seconds before the key belong to it (<see cref="Listener.Lead"/>).</summary>
    public double Lead => ear.Lead;

    /// <summary>
    /// The words of the talk key when they need no reading after it: the owner went quiet with the key still down, so all of its sound was read twice as a
    /// request of hands-free is, and no voice came since. Null: the take is read once the key is up, as for a voice that is not surely theirs
    /// or sound that was not listened to.
    /// </summary>
    public Reading? Ready => ear.Whole && read2 is not null && ear.Words is { Length: > 0 } words && last is { Lost: false, Who: null or Whose.Owner } ? last with { Text = words } : null;

    /// <summary>The key is up, or it was no talk. Gives the times of its words once they are known.</summary>
    public Func<string, Times>? Release()
    {
        if (!ear.Held) return null;
        var (open, last, onset, one, two, first, count) = (ear.Open, Ticks(ear.LastVoice), Ticks(ear.Onset), read1, read2, ear.First, Partials);
        var up = Clock();
        // The engine gets the words of the key, or hears that there are none.
        ear.Hold(false); NextTurn(); Voice(false, worded || open);
        voiced = false;
        return words => new Times(open ? last : up, open ? onset : null, one, two, Clock(), first == words) { Partials = open ? count : 0, SameKey = SameKey(first, words) };
    }

    /// <summary>The words of the talk key were understood.</summary>
    public void Understood() { missed = 0; ignored = null; openUntil = namedUntil = 0; Look(); }
}

/// <summary>
/// Looks a few times a second at whether another app records and whether sound comes out of the speakers. It reads levels and lists,
/// never sound, on its own thread because each call asks the audio service.
/// </summary>
internal sealed partial class OtherSound : IDisposable
{
    /// <summary>A message tone is short, a video is not: this many of the last looks must have found sound.</summary>
    private const int Looks = 8, Loud = 5, EveryMs = 250;
    // shortcut: guessed, not measured on this PC; raise it if a quiet fan app counts as a video, lower it if a video is heard as the owner.
    private const float Audible = 0.005f;

    /// <summary>What Windows says of everything that is built into the PC. All the rest of one device has an ID of its own.</summary>
    private const string BuiltIn = "00000000-0000-0000-ffff-ffffffffffff";
    private static readonly PropertyKey Device = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    private readonly Func<bool> wanted, own;
    private readonly Func<string?> mic;
    private readonly CancellationTokenSource end = new();
    private volatile object now = new Sounds(false, false, true);
    public Sounds Now => (Sounds)now;

    /// <param name="wanted">Hands-free is open, else nothing is looked at.</param>
    /// <param name="own">Onyx itself is speaking.</param>
    /// <param name="mic">The microphone the owner chose. Null: the default one.</param>
    public OtherSound(Func<bool> wanted, Func<bool> own, Func<string?> mic)
    {
        this.wanted = wanted; this.own = own; this.mic = mic;
        new Thread(Loop) { IsBackground = true, Name = "Onyx other sound" }.Start();
    }

    private void Loop()
    {
        var loud = new Queue<bool>();
        var (call, speakers, failed) = (false, true, false);
        (bool, bool)? told = null;
        for (int n = 0; !end.Token.WaitHandle.WaitOne(EveryMs); n++)
        {
            if (!wanted()) { loud.Clear(); now = new Sounds(false, false, Now.Speakers); continue; }
            try
            {
                using var devices = new MMDeviceEnumerator();
                if (n % 4 == 0)
                {
                    speakers = InTheRoom(devices);
                    call = InCall(devices, mic());
                    if (told != (call, speakers)) AppLog.Info("hands-free", $"{(call ? "in a call" : "no call")}, {(speakers ? "over speakers" : "with a headset")}");
                    told = (call, speakers);
                }
                loud.Enqueue(speakers && Level(devices) > Audible && !own());
                if (loud.Count > Looks) loud.Dequeue();
                now = new Sounds(call, loud.Count(l => l) >= Loud, speakers);
                failed = false;
            }
            catch (Exception e)
            {
                // A device that goes away in the middle. The next look finds the new one.
                if (!failed) Native.Log("other sound", e);
                failed = true;
            }
        }
    }

    /// <summary>
    /// Another app is in a call: it records from the microphone that Onyx or that calls use, or from another one while it plays too.
    /// A sound mixer (Razer, SteelSeries) records all day long, but from several at once.
    /// </summary>
    /// <param name="recording">Which program (its process ID) records from which device. Onyx's own are left out.</param>
    internal static bool Calls(IReadOnlyList<(string Device, uint App)> recording, IReadOnlyList<(string Device, uint App)> playing, IReadOnlyList<string?> used) =>
        recording.Any(r => used.Contains(r.Device))
        || recording.GroupBy(r => r.App).Any(g => g.Select(r => r.Device).Distinct().Count() == 1 && playing.Any(p => p.App == g.Key));

    /// <summary>
    /// The room hears what this device plays. Many headsets call themselves speakers, but one that has a microphone too is a headset.
    /// </summary>
    /// <param name="form">What the device calls itself: 3 is headphones, 5 is a headset.</param>
    /// <param name="device">The hardware it belongs to.</param>
    /// <param name="microphones">The hardware of every microphone.</param>
    internal static bool InTheRoom(int form, string? device, IReadOnlyList<string?> microphones) =>
        form is not (3 or 5) && (device is null || string.Equals(device, BuiltIn, StringComparison.OrdinalIgnoreCase) || !microphones.Contains(device));

    private static bool InTheRoom(MMDeviceEnumerator devices)
    {
        if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var d)) return false;
        using (d)
        {
            var microphones = new List<string?>();
            using var all = devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var m in all) using (m) microphones.Add(Read(m, Device)?.ToString());
            return InTheRoom(Convert.ToInt32(Read(d, PropertyKeys.PKEY_AudioEndpoint_FormFactor) ?? 1), Read(d, Device)?.ToString(), microphones);
        }
    }

    internal static object? Read(MMDevice d, PropertyKey key) => d.Properties.Contains(key) ? d.Properties[key].Value : null;

    internal static string? Default(MMDeviceEnumerator devices, DataFlow flow, Role role)
    {
        if (!devices.TryGetDefaultAudioEndpoint(flow, role, out var d)) return null;
        using (d) return d.ID;
    }

    /// <summary>How loud the PC is, with its volume.</summary>
    private static float Level(MMDeviceEnumerator devices)
    {
        if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var d)) return 0;
        using (d) return d.AudioEndpointVolume.Mute ? 0 : d.AudioMeterInformation.MasterPeakValue * d.AudioEndpointVolume.MasterVolumeLevelScalar;
    }

    /// <summary>The sound page of Windows' own settings records for its level bar all the time it is open. That is no call.</summary>
    private static bool Meter(uint app)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById((int)app); return p.ProcessName == "SystemSettings"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    internal static List<(string Device, uint App)> Active(MMDeviceEnumerator devices, DataFlow flow)
    {
        var list = new List<(string, uint)>();
        using var all = devices.EnumerateAudioEndPoints(flow, DeviceState.Active);
        foreach (var d in all)
            using (d)
            {
                var sessions = d.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                    using (var s = sessions[i])
                        if (s.State == AudioSessionState.AudioSessionStateActive && !s.IsSystemSoundsSession && s.GetProcessID != Environment.ProcessId && !(flow == DataFlow.Capture && Meter(s.GetProcessID))) list.Add((d.ID, s.GetProcessID));
            }
        return list;
    }

    public void Dispose() => end.Cancel();
}

/// <summary>Hands-free in the app: one microphone for it, the talk key and dictation.</summary>
internal sealed partial class Main
{
    private readonly Mic mic = new();
    private OpenMic? hands;
    private OtherSound? other;
    private DispatcherTimer? beat;
    private bool locked, asleep;

    partial void StartOpenMic()
    {
        other = new OtherSound(() => OpenMicStatus is not null, () => Speaking.Now, () => Settings.MicDevice);
        hands = new OpenMic(Engine, Settings, (audio, token) => Own.Read(audio, (sound, t) => speech.Read(sound, Settings.Speech, t), token))
        {
            Trouble = () => SpeechSetup.Status.Trouble ?? Own.Trouble, Resting = () => mic.Resting, Known = () => Own.On, Restart = mic.Restart, Close = () => Switch(false, "“stop listening”"),
            Show = text => { OpenMicStatus = text; mic.Needed = Needs; }, Speaking = () => Speaking, Aside = () => voice is { Aside: true }, Around = () => other.Now, Lost = () => mic.Fault is not null,
        };
        hands.Loud += () => { if (Settings.TalkOver) Hush("the owner's words"); };
        AppLog.Info("hands-free", Settings.OpenMic ? "on at the start" : "off at the start");
        Engine.AppsLoaded += names => ui.BeginInvoke(() => hands.Apps = names);
        mic.Sound += (sound, rate, ticks) => attempts.Sound(sound, rate, ticks);
        mic.Sound += (sound, rate, ticks) => ui.BeginInvoke(() => { hands.Sound(sound, rate, ticks); Watchful(); if (lesson?.Hear(sound, rate) == true) pages?.RefreshOnlyMe(); });
        mic.DeviceId = Settings.MicDevice;
        // Always open, so no first syllable is cut: neither the talk key's nor hands-free's. Only Bluetooth is not (Mic.Needed).
        (mic.Shut, mic.PreRoll) = (Settings.Muted, true);
        Trail.Attempts = attempts;
        var beats = 0;
        beat = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => { hands.Tick(); Watchful(); if (++beats % 40 == 0) { Count(); Brief(); } }, ui);
        beat.Start();
        if (Settings.Muted) Attend();
        hands.Tick();
    }

    partial void StopOpenMic() { if (Test is { } t) { _ = StopTest("Onyx was closed"); t.Done.Wait(3000); } beat?.Stop(); Count(all: true); if (Trail.Attempts == attempts) Trail.Attempts = null; other?.Dispose(); mic.Dispose(); own?.Dispose(); }

    // ---- only the owner's voice ----------------------------------------------------------------------------------

    private OwnVoice? own;
    private Lesson? lesson;
    internal OwnVoice Own => own ??= new(Settings);
    /// <summary>Onyx is learning the owner's voice now: how much of it is there, from 0 to 1. Null: it is not.</summary>
    public double? Learning => lesson?.Share;
    /// <summary>Twenty seconds of reading have about fifty.</summary>
    private const int LessonWords = 20;
    /// <summary>What the last lesson came to. Null: it learned the voice, or there was none.</summary>
    public string? LessonTrouble { get; private set; }

    /// <summary>What the owner reads aloud, until there is enough of it.</summary>
    private sealed class Lesson(Action<float[]> done)
    {
        private readonly List<float> sound = new();
        private int rate, looked;
        public double Share { get; private set; }
        /// <returns>There is more of it than before.</returns>
        public bool Hear(float[] piece, int hz)
        {
            if (Share >= 1) return false;
            if (hz != rate) { sound.Clear(); (rate, looked) = (hz, 0); }
            sound.AddRange(piece);
            if (sound.Count - looked < rate / 2) return false;
            looked = sound.Count;
            Share = Math.Min(1, Same.Seconds(Same.Parts(sound.ToArray(), rate), rate) / Same.Lesson);
            if (Share >= 1) done(AudioMath.Resample(sound, rate));
            return true;
        }
    }

    /// <summary>Learns the owner's voice from what they read aloud now. A second time ends it. None of that is a request.</summary>
    public void LearnVoice()
    {
        LessonTrouble = null;
        if (lesson is not null) lesson = null;
        else
        {
            Lesson mine = null!;
            lesson = mine = new(sound => Learns(sound, mine));
        }
        Attend();
    }

    private async void Learns(float[] sound, Lesson mine)
    {
        string? trouble;
        try
        {
            // A fan or the television is no lesson: somebody has to have read it.
            var words = (await speech.Read(sound, Settings.Speech, CancellationToken.None, key: true)).Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            // Cancelled meanwhile.
            if (lesson != mine) return;
            trouble = words < LessonWords ? "I could not hear you read. Come closer to the microphone and try again." : await Own.Learn(sound);
        }
        catch (Exception e) { Native.Log("own voice", e); trouble = "I could not hear you. Try again."; }
        if (lesson == mine) lesson = null;
        LessonTrouble = trouble;
        Attend();
        Engine.Finish(trouble ?? "Got it. From now on I listen only to you.", failed: trouble is not null);
        pages?.Refresh();
    }

    partial void OpenMicChanged() { hands?.Tick(); Watchful(); }

    /// <summary>The owner changed the mode without looking at a window, so the pill says it.</summary>
    private void Switch(bool on, string by)
    {
        SetOpenMic(on, by);
        Engine.Finish($"{Mode(on)}. " + (Settings.Muted ? "The microphone is muted." : !on ? $"Hold {Settings.HotkeyName} and speak." : OpenMicStatus is "Listening" or null ? "Just talk." : $"{OpenMicStatus}.".Replace("..", ".")));
    }

    /// <summary>Nobody is at the PC while it is locked or asleep, and muted is muted, so nothing listens. It goes on as it was after that.</summary>
    private void Attend()
    {
        var away = locked || asleep || previewing || Settings.Muted;
        (mic.Shut, mic.PreRoll) = (away, !away);
        if (hands is not null) hands.Away = away || lesson is not null;
        mic.Needed = Needs;
        Watchful();
    }
}
