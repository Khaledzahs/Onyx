using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace Onyx.Core;

/// <summary>Where on its way a command was lost.</summary>
public enum Lost { Nowhere, Input, TalkKey, Quiet, Speech, Voice, Words, Routing, Ai, Playback }

/// <summary>What happened at one moment of an attempt. Never a word that was said: of words only how many there were.</summary>
public sealed record AttemptStep(string What, long Ticks, IReadOnlyDictionary<string, object> Facts)
{
    public string? Text(string name) => Facts.GetValueOrDefault(name) as string;
    public double? Number(string name) => Facts.GetValueOrDefault(name) is { } v and not string and not bool ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : null;
}

/// <summary>One try to say something: a request of hands-free ("U5"), a hold of the talk key ("K3") or typed words ("R7"), with everything that became of it.</summary>
public sealed class Attempt(string id, long began)
{
    public string Id { get; } = id;
    public long Began { get; } = began;
    public List<AttemptStep> Steps { get; } = new();
    /// <summary>The number of the request that was made of it.</summary>
    public string? Request { get; internal set; }
    internal bool Counted { get; set; }
    /// <summary>What is said while the key is down gets numbers of its own from hands-free, which reads along. It is the same try.</summary>
    internal HashSet<string> Also { get; } = new();

    public AttemptStep? Last(string what) => Steps.FindLast(m => m.What == what);

    /// <summary>Where it was lost and what to tell the owner. <see cref="Lost.Nowhere"/>: it was carried out, or it still runs.</summary>
    public (Lost Where, string Says) Outcome()
    {
        if (Last("request failed") is { } failed) return (Lost.Ai, $"I understood you, but the request failed: {failed.Text("category") ?? "unknown reason"}.");
        if (Last("request ended")?.Text("end") == "was not for Onyx") return (Lost.Routing, "I understood the words, but the AI took them for talk that was not meant for me. Say “Onyx” first.");
        if (Last("request ended")?.Text("end") == "stopped") return (Lost.Routing, "I understood you and began, and then it was stopped.");
        if (Last("voice failed") is not null) return (Lost.Playback, "I carried it out, but the voice could not say the answer.");
        if (Last("not spoken") is not null) return (Lost.Playback, "I answered on the screen only, because somebody was speaking at that moment.");
        if (Last("request began") is not null || Last("accepted") is not null || Last("dictated") is not null) return (Lost.Nowhere, "");
        var heard = Last("owner check");
        if (Last("dropped") is { } drop)
            return drop.Text("reason") switch
            {
                "another voice" => (Lost.Voice, heard?.Text("who") == "unsure" ? "I heard speech, but too little of it to know your voice" + Likeness(heard) + ". Say a little more, or hold the talk key."
                    : "I heard speech, but it did not sound like your voice" + Likeness(heard) + ". Hold the talk key, or teach me your voice again in Settings, Audio."),
                "no words" => (Lost.Words, "I heard a voice but could not make out any words. Say it again, a little closer to the microphone."),
                "recognition failed" => (Lost.Words, "I heard you, but turning it into text failed."),
                "silence" => (Lost.Input, "The key was held, but no sound came from the microphone."),
                "tap" => (Lost.TalkKey, "The talk key was down only for a moment. Hold it while you speak."),
                "shortcut" => (Lost.TalkKey, "The talk key was pressed together with another key, so I took it for a shortcut."),
                "muted" => (Lost.Input, "The microphone was muted while you held the talk key."),
                "no microphone" => (Lost.Input, "The talk key was held, but no microphone could be opened."),
                "not ready" => (Lost.Words, "The talk key was held, but I was not ready for it yet: the speech engine or Claude was missing."),
                "stopped" => (Lost.Routing, "It was stopped before I had read it."),
                "own voice" => (Lost.Routing, "I took it for my own voice out of the loudspeakers."),
                "spoken over" => (Lost.Routing, "I spoke at that moment, and my voice out of the loudspeakers covered yours. Say it again."),
                "their talk" => (Lost.Routing, "I could not tell it from the talk of the two of us. Say “Onyx” or “stop” first."),
                "too long" or "long talk" or "tail of a long talk" => (Lost.Routing, "It was part of a long talk without my name, so I left it alone."),
                "no request" => (Lost.Routing, "I understood the words, but they did not sound like a request. Say “Onyx” first."),
                var other => (Lost.Routing, $"I left it alone: {other}."),
            };
        if (Last("recognition failed") is not null) return (Lost.Words, "I heard you, but turning it into text failed.");
        if (Last("hold cancelled") is not null) return (Lost.TalkKey, "The hold was cancelled, because the pointer or the keyboard was taken away from the button.");
        return (Lost.Speech, "I heard a sound, but it was too short to be a word.");
    }

    private static string Likeness(AttemptStep? m) => m?.Number("like") is { } like && m.Number("limit") is { } limit ? string.Create(CultureInfo.InvariantCulture, $" (alike {like:0.00}, needed {limit:0.00})") : "";
}

/// <summary>What the microphone did when a command was marked as missed.</summary>
/// <param name="Live">It is open and sound arrives.</param>
/// <param name="Why">What the console says beside the state.</param>
/// <param name="Least">The loudness from which hands-free takes a sound for speech in this room.</param>
public readonly record struct MicNow(bool OpenMic, bool Live, string State, string Why, string TalkKey, float Least = 0.006f);

/// <summary>A command that the owner marked as missed: what the console says about it, and the facts behind it.</summary>
public sealed record MissedMark(Lost Where, string Says, IReadOnlyDictionary<string, object?> Row);

/// <summary>
/// Follows every attempt from the microphone to the answer, so that a missed command can be explained. It is always on, so it keeps numbers and
/// reasons only, never words and never sound, and only the last ones. The loudness of the last half minute is there too: a word that was too quiet
/// makes no attempt at all.
/// </summary>
public sealed class Attempts
{
    /// <summary>So many seconds back a mark looks. The owner waits a moment for an answer before they know that there is none.</summary>
    public const int Window = 30;
    private const int Most = 60, MostSteps = 80;
    /// <summary>The loudness from which hands-free takes a sound for speech in a quiet room (<see cref="RoomEar"/>), and one that is no more than the noise of the electronics.</summary>
    public const float Speech = 0.006f, Hiss = 0.0004f;
    /// <summary>Facts that say how something went. Everything else, above all words and names, is left out. Of "words" only the number stays.</summary>
    private static readonly HashSet<string> Kept = new()
    {
        "id", "reason", "held", "by", "who", "ms", "end", "category", "error", "state", "dictate", "muted", "attempt", "like", "limit", "seconds", "kind", "steps", "ai_first_ms", "rate", "channels", "live", "instead", "round", "cut", "tail_ms", "count",
    };
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Shapes = new();

    private readonly object gate = new();
    private readonly List<Attempt> all = new();
    /// <summary>What belongs to no attempt: the microphone was opened, muted or lost.</summary>
    private readonly List<AttemptStep> loose = new();
    private readonly List<Second> seconds = new();
    private long soundUntil;
    private int marks;

    /// <summary>One second of sound: its loudest 10 ms, samples at the limit, and how much of it never arrived.</summary>
    private readonly record struct Second(long At, float Loudest, int Clipped, double Lost);

    public IReadOnlyList<Attempt> All { get { lock (gate) return all.ToList(); } }

    /// <summary>A buffer of the microphone, before anything decides about it.</summary>
    /// <param name="ticks">When its last sample was there.</param>
    public void Sound(ReadOnlySpan<float> mono, int rate, long ticks)
    {
        if (mono.IsEmpty || rate <= 0) return;
        float loudest = 0; var clipped = 0;
        var window = Math.Max(1, rate / 100);
        for (var from = 0; from < mono.Length; from += window)
        {
            double sum = 0;
            var part = mono.Slice(from, Math.Min(window, mono.Length - from));
            foreach (var v in part) { sum += (double)v * v; if (Math.Abs(v) >= 0.999f) clipped++; }
            loudest = Math.Max(loudest, (float)Math.Sqrt(sum / part.Length));
        }
        lock (gate)
        {
            // Buffers come late now and then, and the next ones make up for it. A hole stays a hole.
            var length = mono.Length / (double)rate;
            var hole = soundUntil == 0 ? 0 : (ticks - soundUntil) / (double)Stopwatch.Frequency - length;
            soundUntil = soundUntil == 0 || hole > 0.15 ? ticks : soundUntil + (long)(length * Stopwatch.Frequency);
            if (seconds.Count == 0 || ticks - seconds[^1].At >= Stopwatch.Frequency) seconds.Add(new(ticks, 0, 0, 0));
            var s = seconds[^1];
            seconds[^1] = new(s.At, Math.Max(s.Loudest, loudest), s.Clipped + clipped, s.Lost + (hole > 0.15 ? hole : 0));
            if (seconds.Count > Window + 5) seconds.RemoveAt(0);
        }
    }

    /// <summary>
    /// One line for each attempt that is over, for counting them later: when, how it ended and the numbers of the voice check. Each is given once.
    /// </summary>
    /// <param name="all">Also those that may still go on: Onyx is closing.</param>
    public List<Dictionary<string, object?>> Finished(long now, bool all = false)
    {
        lock (gate)
        {
            var over = this.all.Where(a => !a.Counted && (all || now - a.Steps[^1].Ticks > Window * Stopwatch.Frequency)).ToList();
            foreach (var a in over) a.Counted = true;
            return over.Select(a =>
            {
                var (check, drop) = (a.Last("owner check"), a.Last("dropped"));
                return new Dictionary<string, object?>
                {
                    ["at"] = DateTimeOffset.Now.AddSeconds((a.Began - now) / (double)Stopwatch.Frequency).ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
                    ["id"] = a.Id, ["request"] = a.Request, ["lost_at"] = a.Outcome().Where.ToString().ToLowerInvariant(), ["reason"] = drop?.Text("reason") ?? a.Last("request failed")?.Text("category"),
                    ["who"] = check?.Text("who"), ["like"] = check?.Number("like"), ["limit"] = check?.Number("limit"), ["seconds"] = check?.Number("seconds"),
                    ["over_ms"] = (int)((a.Steps[^1].Ticks - a.Began) * 1000 / Stopwatch.Frequency),
                };
            }).ToList();
        }
    }

    /// <summary>The microphone was closed on purpose, so the time until the next sound is no hole.</summary>
    public void Closed() { lock (gate) soundUntil = 0; }

    /// <summary>What the test recorder is told too, here without the words.</summary>
    public void Note(string what, object? facts, long ticks)
    {
        if (what == "typed") return;
        if (what == "microphone closed") Closed();
        var kept = new Dictionary<string, object>();
        if (facts is not null)
            foreach (var p in Shapes.GetOrAdd(facts.GetType(), t => t.GetProperties()))
            {
                if (p.Name == "words") { if (p.GetValue(facts) is string said) kept["words"] = said.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length; }
                else if (Kept.Contains(p.Name) && p.GetValue(facts) is { } v) kept[p.Name] = v is string or bool or int or long or double or float ? v : v.ToString()!;
            }
        kept.Remove("id", out var number);
        var (id, step) = (number as string, new AttemptStep(what, ticks, kept));
        lock (gate)
        {
            if (what == "speech began" && id is not null && kept.GetValueOrDefault("held") is true && all.FindLast(a => a.Id[0] == 'K') is { } hold) hold.Also.Add(id);
            var one = id is not null ? all.FindLast(a => a.Id == id || a.Request == id || a.Also.Contains(id))
                // These have no number. A check of the voice is about what is being said, and what the player tells about the newest answer.
                : what == "owner check" ? all.FindLast(a => a.Request is null)
                : what is "voice failed" or "not spoken" or "spoken" ? all.FindLast(a => a.Request is not null) : null;
            // It is made at once out of the words that were just accepted.
            if (one is null && what == "request began" && all.FindLast(a => a.Request is null && a.Steps.Count > 0 && a.Steps[^1].What == "accepted") is { } from) (one, from.Request) = (from, id);
            if (one is null && id is null) { loose.Add(step); if (loose.Count > MostSteps) loose.RemoveAt(0); return; }
            if (one is null) { all.Add(one = new(id!, ticks) { Request = id![0] == 'R' ? id : null }); if (all.Count > Most) all.RemoveAt(0); }
            // The beginning and the end tell most. A long sentence is read many times in between.
            if (one.Steps.Count >= MostSteps) one.Steps.RemoveAt(MostSteps / 2);
            one.Steps.Add(step);
        }
    }

    /// <summary>The owner said something and nothing came of it.</summary>
    public MissedMark Mark(MicNow mic, long now)
    {
        lock (gate)
        {
            var since = now - Window * Stopwatch.Frequency;
            double Ago(long t) => Math.Round((t - now) / (double)Stopwatch.Frequency, 3);
            // Typed words are no missed speech.
            var recent = all.Where(a => a.Id[0] != 'R' && a.Steps[^1].Ticks >= since).ToList();
            var heard = seconds.Where(s => s.At >= since).ToList();
            var (loudest, lost, clipped) = (heard.Count == 0 ? 0 : heard.Max(s => s.Loudest), heard.Sum(s => s.Lost), heard.Sum(s => s.Clipped));
            var failed = recent.FindLast(a => a.Outcome().Where != Lost.Nowhere);
            var (where, says) = failed?.Outcome() ?? NoAttempt(mic, heard.Count == 0 || Ago(heard[^1].At) < -4, loudest, recent.Count);
            if (lost > 0.3) says += string.Create(CultureInfo.InvariantCulture, $" {lost:0.0} s of sound were lost on the way from the microphone.");
            else if (clipped > 50 && where is Lost.Voice or Lost.Words) says += " The microphone is set too loud, and the sound is distorted.";
            Dictionary<string, object?> Row(AttemptStep m) { var r = new Dictionary<string, object?> { ["s"] = Ago(m.Ticks), ["what"] = m.What }; foreach (var (k, v) in m.Facts) r[k] = v; return r; }
            return new(where, says, new Dictionary<string, object?>
            {
                ["mark"] = ++marks, ["lost_at"] = where.ToString().ToLowerInvariant(), ["says"] = says, ["attempt"] = failed?.Id,
                ["mode"] = mic.OpenMic ? "open mic" : "push to talk", ["microphone"] = mic.State, ["live"] = mic.Live,
                ["loudest"] = heard.Select(s => new[] { Ago(s.At), Math.Round(s.Loudest, 4) }).ToList(), ["lost_s"] = Math.Round(lost, 2), ["clipped"] = clipped,
                ["attempts"] = recent.Select(a => new Dictionary<string, object?> { ["id"] = a.Id, ["request"] = a.Request, ["lost_at"] = a.Outcome().Where.ToString().ToLowerInvariant(), ["steps"] = a.Steps.Select(Row).ToList() }).ToList(),
                ["other"] = loose.Where(m => m.Ticks >= since).Select(Row).ToList(),
            });
        }
    }

    /// <summary>Nothing that was heard failed, so either nothing was heard or nothing was taken for speech.</summary>
    private static (Lost, string) NoAttempt(MicNow mic, bool silent, float loudest, int fine)
    {
        if (!mic.Live) return (Lost.Input, $"The microphone was not listening: {mic.State.ToLowerInvariant()}. {mic.Why}".TrimEnd());
        if (silent) return (Lost.Input, "No sound arrived from the microphone.");
        if (loudest < Hiss) return (Lost.Input, "The microphone is open but gives only silence. Check that the right one is chosen and that it is not muted on the headset.");
        if (!mic.OpenMic && fine == 0) return (Lost.TalkKey, $"Push to Talk is on and the talk key was not held. Hold {mic.TalkKey}, or switch to Open Mic.");
        if (mic.OpenMic && loudest < mic.Least) return (Lost.Quiet, string.Create(CultureInfo.InvariantCulture, $"The loudest sound was {loudest / mic.Least * 100:0} % of what I take for speech. Come closer or raise the microphone in Windows Settings, Sound."));
        if (fine > 0) return (Lost.Nowhere, "Everything I heard in the last half minute was taken as a request. What you mean did not reach me as speech.");
        return (Lost.Speech, "There was sound, but nothing in it that I took for speech.");
    }
}
