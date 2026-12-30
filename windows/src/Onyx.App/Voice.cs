using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using Onyx.Core;
using Windows.Media.SpeechSynthesis;

namespace Onyx.App;

/// <summary>What makes the sound. The checks put a silent one in its place.</summary>
internal interface ISpeaker
{
    /// <summary>There is a voice for this language ("en", "ar").</summary>
    bool Speaks(string language);
    /// <summary>Ends when the last sound was played, or at once when it is cut.</summary>
    /// <param name="voice">An id from <see cref="HumanVoice.Voices"/>, which is waited for longer. Null: the voice of Onyx.</param>
    Task Say(string words, string language, CancellationToken cut, string? voice = null);
    /// <summary>These words are said next, so their sound can be made while others are heard. Empty: nothing is.</summary>
    void Ahead(string words, string language, string? voice) { }
    /// <summary>How loud the voice is at this moment, 0 to 1. 0 while it is silent.</summary>
    double Loudness { get; }
    /// <summary>How much of the text was heard already, 0 to 1. Null: nothing sounds.</summary>
    double? Told => null;
}

/// <summary>
/// Speaks all that the owner is told: an answer, a result, a failure and a question. A text waits while somebody talks, and it is not spoken any
/// more once something newer has taken its place, for that one is what the owner sees. It runs on the UI thread.
/// </summary>
internal sealed partial class Voice : IDisposable
{
    /// <summary>How long a text waits for a gap in the talk, and how often it looks for one.</summary>
    private readonly int mostMs;
    private const int LookMs = 40;
    /// <summary>A reminder waits this many times longer, about as long as anybody says one request: spoken over it, it would wipe that request out.</summary>
    private const int Longer = 13;
    private readonly Engine engine;
    private readonly Settings settings;
    private readonly ISpeaker speaker;
    private readonly Func<bool> talking;
    private readonly Action<(bool Now, string Last)> speaking;
    /// <summary>Cancelled for the text that is spoken, and for that one and all that wait behind it.</summary>
    private CancellationTokenSource? sounding;
    private CancellationTokenSource all = new();
    /// <summary>For reminders: a stop ends the one that sounds, and not one that still waits for its turn.</summary>
    private readonly CancellationTokenSource lasting = new();
    /// <summary>Ends when the text before the next one is over. It never fails.</summary>
    private Task before = Task.CompletedTask;
    private int newest, asking;
    private readonly List<string> texts = new();

    /// <summary>The whole texts that will be heard, the one that is spoken first.</summary>
    public IReadOnlyList<string> Texts => texts;

    /// <param name="talking">The owner is speaking, though <see cref="Engine.Listening"/> does not say so: hands-free, or a key that just went down.</param>
    /// <param name="speaking">Told on the UI thread before the first sound and after the last one.</param>
    public Voice(Engine engine, Settings settings, ISpeaker speaker, Func<bool> talking, Action<(bool Now, string Last)> speaking, int mostMs = 3000)
    {
        this.engine = engine; this.settings = settings; this.speaker = speaker; this.talking = talking; this.speaking = speaking; this.mostMs = mostMs;
        engine.Told += Told;
        engine.Halted += Halted;
        engine.Changed += Changed;
        engine.Told += Newer;
        engine.Changed += Newer;
        Talks();
    }

    private void Changed() { if (engine.Listening) Cut("the talk key"); }
    private void Halted() { why = "a stop"; Silence(); }
    /// <summary>What cut it, for the log.</summary>
    private string why = "";

    private async void Told(Tell kind, string text)
    {
        if (!settings.Speak || Spoken.For(text) is not var (words, language) || !speaker.Speaks(language)) return;
        var voice = Who(engine.MegaSays);
        var onTime = engine.OnTime;
        var (mine, request, asked, turn, over, end) = (onTime ? newest : ++newest, engine.Requests, engine.Asking == text, before, new TaskCompletionSource(), (onTime ? lasting : all).Token);
        // A question that is still open is not replaced by what another job says.
        bool Old() => end.IsCancellationRequested || !settings.Speak || !onTime && (engine.Requests != request || (asked ? engine.Asking != text || mine != asking : mine != newest));
        if (asked) asking = mine;
        // This one waits for its gap as long as it is open, and counts as told only once it was read to its end.
        var must = engine.Reads(text, over: false);
        before = over.Task;
        texts.Add(text);
        if (!turn.IsCompleted) engine.Unheard = text;
        try
        {
            await turn;
            if (Old()) return;
            for (var waited = Stopwatch.StartNew(); engine.Listening || talking(); )
            {
                if (waited.ElapsedMilliseconds > mostMs * Longer && onTime && !engine.Listening) break;
                if (waited.ElapsedMilliseconds > mostMs && !must && !onTime) { AppLog.Info("voice", $"not spoken: somebody talked for {mostMs / 1000.0:0.#} s"); Trail.Note("not spoken", new { reason = "somebody talked" }); return; }
                await Task.Delay(LookMs, end);
                if (Old()) return;
            }
            using var cut = sounding = CancellationTokenSource.CreateLinkedTokenSource(end);
            if (engine.Unheard == text) engine.Unheard = null;
            Sounds((true, words));
            var clock = Stopwatch.StartNew();
            _ = Heard(cut);
            try { await Say(words, language, cut.Token, voice, voice is not null); if (must && !cut.IsCancellationRequested && words.Contains('?')) engine.Reads(text, over: true); }
            catch (OperationCanceledException) { AppLog.Info("voice", $"cut after {clock.Elapsed.TotalSeconds:0.0} s, {words.Split(' ').Length} words: {why}"); throw; }
            finally { sounding = null; Sounds((false, words)); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Native.Log("voice", e); Trail.Note("voice failed", new { error = e.GetType().Name }); }
        finally { texts.Remove(text); if (engine.Unheard == text) engine.Unheard = null; over.SetResult(); }
    }

    /// <summary>Speaks, and tells the test recorder afterwards which part of the words was really heard.</summary>
    private async Task Say(string words, string language, CancellationToken cut, string? voice, bool mega)
    {
        if (!Trail.Words) { await speaker.Say(words, language, cut, voice); return; }
        var (began, told, said) = (Stopwatch.GetTimestamp(), 0.0, speaker.Say(words, language, cut, voice));
        while (!said.IsCompleted) { told = speaker.Told ?? told; await Task.WhenAny(said, Task.Delay(50)); }
        // Where a word was cut in two, it does not count.
        static string Part(string all, double share) => all[..(int)(all.Length * Math.Clamp(share, 0, 1))] is var part && part.LastIndexOf(' ') is > 0 and var end ? part[..end] : "";
        var broke = said.IsCompletedSuccessfully ? null : said.IsFaulted ? "the voice failed" : why.Length > 0 ? why : "a stop";
        Trail.Note("spoken", new { voice = mega ? "mega" : "onyx", words = broke is null ? words : Part(words, told), cut = broke, all = broke is null ? null : words }, began);
        await said;
    }

    /// <summary>Tells the engine when the first sound of this text is heard, for the log.</summary>
    private async Task Heard(CancellationTokenSource mine)
    {
        while (sounding == mine && speaker.Loudness <= 0) await Task.Delay(20);
        if (sounding == mine) engine.Sounded();
    }

    /// <summary>Falls silent at once. What waits still waits for its gap.</summary>
    public void Cut(string by = "a sound") { why = by; sounding?.Cancel(); }

    /// <summary>The same, and what waits is not spoken either.</summary>
    public void Silence() { all.Cancel(); all = new(); sounding?.Cancel(); }

    public void Dispose()
    {
        engine.Told -= Told;
        engine.Halted -= Halted;
        engine.Changed -= Changed;
        engine.Told -= Newer;
        engine.Changed -= Newer;
        lasting.Cancel();
        Silence();
    }
}

internal sealed partial class Engine
{
    /// <summary>Counts the requests of this run.</summary>
    public int Requests => count;
}

/// <summary>The human voice when it is ready, else the natural one, else those that come with Windows. The words stay on this PC.</summary>
internal sealed partial class WindowsSpeaker : ISpeaker
{
    private const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4;
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW")] private static extern bool PlaySound(nint sound, nint module, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveOutGetNumDevs();
    /// <summary>Windows starts a sound a little after it is asked to.</summary>
    private const int StartMs = 200;
    /// <summary>A little faster than Windows reads by itself, and every word is still clear.</summary>
    private const double Pace = 1.15;
    /// <summary>One number for the loudness of so much sound.</summary>
    internal const double StepSeconds = 0.03;
    private readonly SemaphoreSlim turn = new(1, 1);
    /// <summary>Plays a WAV and tells whether Windows took it. The checks listen here instead of the owner.</summary>
    internal Func<byte[], bool> Out { get; init; } = wav =>
        // Windows opens the device later and tells nobody when that fails, so ask for one first.
        waveOutGetNumDevs() > 0 && PlaySound(Marshal.UnsafeAddrOfPinnedArrayElement(wav, 0), 0, SND_ASYNC | SND_MEMORY | SND_NODEFAULT);
    /// <summary>Null: she is not in memory, see <see cref="Settle"/>.</summary>
    public NaturalVoice? Natural { get; set; }
    /// <summary>The owner wants to hear Onyx.</summary>
    public bool On { get; set; }
    /// <summary>How long she stays when the human voice can speak again.</summary>
    internal int KeepMs { get; init; } = 60_000;
    private readonly Lock reading = new();
    private int settled;
    /// <summary>Null: the voices above speak alone.</summary>
    public HumanVoice? Human { get; set; }
    /// <summary>The words that are spoken now are Mega's. One text at a time (<see cref="turn"/>).</summary>
    private bool megas;
    private bool Needed => On && (Human is not { Sure: true } || Painter.Busy);

    /// <summary>
    /// The natural voice takes 500 to 700 MB and about a second to read, so she is in memory while the human voice cannot speak and a little longer.
    /// To be called when that may have changed, on any thread.
    /// </summary>
    public async void Settle()
    {
        var mine = Interlocked.Increment(ref settled);
        if (Needed) { Read(); return; }
        if (On) await Task.Delay(KeepMs);
        await turn.WaitAsync();
        try
        {
            NaturalVoice? gone;
            lock (reading)
            {
                if (mine != settled || Needed) return;
                (gone, Natural) = (Natural, null);
            }
            gone?.Dispose();
        }
        finally { turn.Release(); }
    }

    /// <summary>She will be needed in a moment.</summary>
    public void Soon() { if (On) Read(); Settle(); }

    private NaturalVoice Read() { lock (reading) return Natural ??= new(NaturalVoice.Folder); }

    /// <summary>The part of the text that the human voice said before another one went on.</summary>
    private double said;
    private volatile Tuple<float[], long>? playing;
    /// <summary>The part of the text that is over before the sound that plays, and the part that this sound is.</summary>
    private volatile Tuple<double, double>? part;

    private static VoiceInformation? Find(string language) => All(language).FirstOrDefault();
    private static IEnumerable<VoiceInformation> All(string language) =>
        SpeechSynthesizer.AllVoices.Prepend(SpeechSynthesizer.DefaultVoice).OfType<VoiceInformation>().Where(v => v.Language.StartsWith(language, StringComparison.OrdinalIgnoreCase));

    /// <summary>The voice of Onyx, so that another one can be a man too when she is none.</summary>
    public string Own { get; set; } = HumanVoice.Default;

    /// <summary>What Windows has for Mega: a man when Mega is to be one, or a woman, but not the voice of Onyx. There is none: that one, and the name before the words.</summary>
    internal static (T? Voice, bool Named) Other<T>(IReadOnlyList<T> all, Func<T, bool> man, bool wanted) where T : class =>
        all.FirstOrDefault(v => man(v) == wanted && v != all[0]) is { } other ? (other, false) : (all.FirstOrDefault(), true);

    public bool Speaks(string language) => Find(language) is not null || (language == "en" && (Natural is { Ready: true } || Human is { Ready: true }));

    public double Loudness
    {
        get
        {
            if (playing is not var (waves, since)) return Human?.Loudness ?? 0;
            var at = (Stopwatch.GetElapsedTime(since).TotalSeconds - StartMs / 2000.0) / StepSeconds;
            return at >= 0 && at < waves.Length ? waves[(int)at] : 0;
        }
    }

    /// <summary>How much of the text was heard already, 0 to 1. Null: nothing sounds yet, or nothing any more.</summary>
    public double? Told
    {
        get
        {
            if (part is not var (before, mine)) return Human?.Told;
            (before, mine) = (said + (1 - said) * before, (1 - said) * mine);
            // Between two sentences it stands where the next one begins.
            if (playing is not var (waves, since)) return before;
            return before + mine * Math.Clamp((Stopwatch.GetElapsedTime(since).TotalSeconds - StartMs / 2000.0) / (waves.Length * StepSeconds), 0, 1);
        }
    }

    public void Ahead(string words, string language, string? voice) { if (words.Length == 0 || language == "en") Human?.Ahead(words, voice); }

    public Task Say(string words, string language, CancellationToken cut, string? voice = null) => Task.Run(async () =>
    {
        // One that was just cut must have stopped the sound before the next one starts, or it would stop that one.
        await turn.WaitAsync(cut);
        try
        {
            (said, megas) = (0, voice is not null && voice != Own);
            if (language == "en" && Human is { } human && await human.Say(words, cut, voice, megas) is var rest && rest != words)
            {
                if (rest.Length == 0) return;
                // One voice begins an answer, and another one ends it only when the first broke off.
                (said, words) = (1 - (double)rest.Length / words.Length, rest);
                part = Tuple.Create(0.0, 0.0);
            }
            var man = (voice ?? Own) == HumanVoice.Man;
            // Both would sound alike.
            var another = voice is not null && voice != Own;
            var alike = another && man == (Own == HumanVoice.Man);
            if (language == "en" && On) await Task.WhenAny(Read().Loaded, Task.Delay(2000, cut));
            if (language == "en" && Natural is { } natural && await Naturally(natural, alike ? Engine.OfMega + words : words, man, cut)) return;
            var (other, named) = !another ? (Find(language), false) : Other(All(language).ToList(), v => v.Gender == VoiceGender.Male, man);
            var wav = await Make(named ? (language == "ar" ? "ميغا: " : Engine.OfMega) + words : words, language, cut, other);
            cut.ThrowIfCancellationRequested();
            part = Tuple.Create(0.0, 1.0);
            await Play(wav, cut);
        }
        finally { part = null; turn.Release(); }
    }, cut);

    /// <summary>Sentence by sentence: the next one is made while this one is heard. False: nothing was heard.</summary>
    private async Task<bool> Naturally(NaturalVoice natural, string words, bool man, CancellationToken cut)
    {
        var heard = false;
        try
        {
            var sentences = natural.Sentences(words);
            // Sounds and letters are about as many in each sentence.
            double all = sentences.Sum(s => s.Length), before = 0;
            Task<byte[]> Next(int n) => Task.Run(() => natural.Make(sentences[n], man), cut);
            for (var (n, next) = (0, sentences.Count > 0 ? Next(0) : null); next is not null; n++)
            {
                var wav = await next;
                cut.ThrowIfCancellationRequested();
                next = n + 1 < sentences.Count ? Next(n + 1) : null;
                heard = true;
                part = Tuple.Create(before, sentences[n].Length / all);
                await Play(wav, cut);
                part = Tuple.Create(before += sentences[n].Length / all, 0.0);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { Native.Log("natural voice", e); }
        return heard;
    }

    /// <param name="wav">In memory that does not move.</param>
    internal async Task Play(byte[] wav, CancellationToken cut)
    {
        try
        {
            if (!Out(wav))
            {
                AppLog.Info("voice", $"Windows did not play {Seconds(wav):0.0} s of speech on {Output()}");
                return;
            }
            playing = Tuple.Create(Waves(wav), Stopwatch.GetTimestamp());
            if (Trail.Plays) await Record(wav, Stopwatch.GetTimestamp(), cut);
            else await Task.Delay(TimeSpan.FromSeconds(Seconds(wav)) + TimeSpan.FromMilliseconds(StartMs), cut);
        }
        finally { playing = null; PlaySound(0, 0, 0); GC.KeepAlive(wav); }
    }

    /// <summary>Waits as long as it plays, and hands each tenth of a second to the test recorder when its turn has come: what is cut off was not heard.</summary>
    private async Task Record(byte[] wav, long from, CancellationToken cut)
    {
        var rate = BitConverter.ToInt32(wav, 24);
        var piece = rate / 10 * 2;
        TimeSpan Until(double seconds) => TimeSpan.FromSeconds(Math.Max(0, seconds - Stopwatch.GetElapsedTime(from).TotalSeconds));
        for (var at = Header; at + 1 < wav.Length; at += piece)
        {
            var begins = StartMs / 2000.0 + (at - Header) / 2.0 / rate;
            await Task.Delay(Until(begins), cut);
            Trail.Play(megas, MemoryMarshal.Cast<byte, short>(wav.AsSpan(at, Math.Min(piece, wav.Length - at) & ~1)), rate, from + (long)(begins * Stopwatch.Frequency));
        }
        await Task.Delay(Until(Seconds(wav) + StartMs / 1000.0), cut);
    }

    /// <summary>The words as a WAV in memory that does not move, since Windows reads it while it plays.</summary>
    internal static async Task<byte[]> Make(string words, string language, CancellationToken cut, VoiceInformation? who = null)
    {
        using var synth = new SpeechSynthesizer { Voice = who ?? Find(language) };
        // Windows adds 0.8 s of silence by default.
        synth.Options.AppendedSilence = SpeechAppendedSilence.Min;
        synth.Options.SpeakingRate = Pace;
        using var stream = await synth.SynthesizeTextToStreamAsync(words).AsTask(cut);
        var wav = GC.AllocateUninitializedArray<byte>((int)stream.Size, pinned: true);
        await stream.AsStreamForRead().ReadExactlyAsync(wav, cut);
        return wav;
    }

    private const int Header = 44;

    /// <summary>How long it plays: its size by the bytes per second in its header.</summary>
    internal static double Seconds(byte[] wav) => (double)wav.Length / BitConverter.ToInt32(wav, 28);

    /// <summary>How loud it is, step by step, next to its loudest moment. The voices of Windows write 16 bits and one channel.</summary>
    internal static float[] Waves(byte[] wav)
    {
        var step = (int)(BitConverter.ToInt32(wav, 28) * StepSeconds) & ~1;
        var all = new float[Math.Max(0, (wav.Length - Header) / step)];
        for (int i = 0; i < all.Length; i++)
        {
            double sum = 0;
            for (int at = Header + i * step; at < Header + (i + 1) * step; at += 2) { var v = BitConverter.ToInt16(wav, at) / 32768.0; sum += v * v; }
            all[i] = (float)Math.Sqrt(sum / (step / 2));
        }
        var most = all.Append(0.001f).Max();
        // Soft syllables are far softer than loud ones, and the eye should see them too.
        for (int i = 0; i < all.Length; i++) all[i] = (float)Math.Pow(all[i] / most, 0.7);
        return all;
    }

    /// <summary>What a silent voice is looked for by: which voices there are, and what they come out of.</summary>
    public static string Status() => $"{Find("en")?.DisplayName ?? "no English voice"}, {Find("ar")?.DisplayName ?? "no Arabic voice"}, on {Output()}";

    private static string Output()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Console, out var d)) return "no output device";
            using (d) return $"{d.FriendlyName}, volume {d.AudioEndpointVolume.MasterVolumeLevelScalar:0 %}{(d.AudioEndpointVolume.Mute ? ", muted" : "")}";
        }
        catch (Exception e) { return "an unknown device: " + e.Message; }
    }
}

internal sealed partial class Main
{
    private Voice? voice;
    private WindowsSpeaker? speaker;

    private void Wake() { if (speaker is null) return; (speaker.On, speaker.Own) = (Settings.Speak, Settings.Voice); speaker.Settle(); }

    /// <summary>The human voice takes room on the graphics card, so its program only runs while the owner wants to hear it.</summary>
    private void WakeHuman() => speaker?.Human?.Use(Settings.Speak ? Settings.Voice : HumanVoice.Emma, Settings.Second);

    partial void StartVoice()
    {
        speaker = new WindowsSpeaker { Human = new HumanVoice() };
        Wake();
        speaker.Human.Changed += speaker.Settle;
        Engine.WillSay += speaker.Human.Soon;
        Painter.Changed += speaker.Settle;
        // Not before Onyx is up and can hear: both models at once would hold that up by a quarter of a second.
        _ = speech.WarmUp(CancellationToken.None).ContinueWith(t => { _ = t.Exception; ui.BeginInvoke(WakeHuman, DispatcherPriority.ApplicationIdle); });
        voice = new Voice(Engine, Settings, speaker, () => hands is { Talking: true }, now => { Speaking = now; Redraw(); });
        if (overlay is not null)
        {
            (overlay.Saying, overlay.Loudness, overlay.Told) = (() => voice.Texts, () => speaker.Loudness, () => speaker.Told);
            mic.Sound += (sound, _, _) => overlay.Hears(sound);
            (overlay.Did, overlay.Typing) = (since => Hands.Owner.Since(since).What, () => ask is { IsVisible: true });
        }
        _ = Task.Run(() => AppLog.Info("voice", WindowsSpeaker.Status()));
    }

    partial void StopVoice() { if (speaker is not null) { Painter.Changed -= speaker.Settle; Engine.WillSay -= speaker.Human!.Soon; } voice?.Dispose(); speaker?.Natural?.Dispose(); speaker?.Human?.Dispose(); }
    partial void VoiceChanged() { Wake(); if (!Settings.Speak) voice?.Silence(); WakeHuman(); }

    /// <summary>The owner makes a sound, so Onyx stops talking at once.</summary>
    private void Hush(string by) => voice?.Cut(by);
}
