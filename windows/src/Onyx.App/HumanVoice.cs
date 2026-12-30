using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Channels;
using NAudio.Wave;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// A warm human voice: Qwen3-TTS speaks like a short sample, in the program audio.cpp, which runs on this PC's graphics card and ends with Onyx.
/// The words go to that program and nowhere else. Its files are put into <see cref="Tools"/> by hand. Until it is warm, and whenever it fails, the
/// caller speaks with <see cref="NaturalVoice"/>.
/// </summary>
/// <param name="at">A server that runs already, for the checks.</param>
/// <param name="player">What makes the sound. The checks put a silent one in its place.</param>
internal sealed partial class HumanVoice(string? at = null, Func<IWavePlayer>? player = null) : IDisposable
{
    public const string Emma = "emma", Default = "warm-woman", Man = "calm-man", Butler = "butler";
    /// <summary>What the owner can choose.</summary>
    public static readonly (string Id, string Name)[] Voices = { (Default, "Warm woman"), (Man, "Calm man"), (Butler, "British butler"), (Emma, "Emma") };
    public static bool IsMan(string voice) => voice is Man or Butler;

    internal static string Tools { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OnyxTools");
    private static string Program => Path.Combine(Tools, "audio-cpp", "audiocpp_server.exe");
    private static string Model => Path.Combine(Tools, "models", "qwen-tts", "qwen3-tts-12hz-1.7b-base-q8_0_v2.gguf");
    private static string Sample(string voice) => Path.Combine(Tools, "voices", voice + ".wav");
    /// <summary>What is said in the sample, word for word. The voice takes over its manner, too.</summary>
    internal static string Said(string voice) => voice == Butler
        ? "Good evening. The system checks are complete, and everything is running as it should. Shall I begin with your appointments, or would you prefer the good news first?"
        : "Okay, your picture is ready. I gave the cat a little more light around the eyes, and honestly, I love it.";
    /// <summary>The files for this voice are there.</summary>
    private static bool Here(string voice) => new[] { Program, Model, Sample(voice) }.All(File.Exists);
    /// <summary>It can be chosen. Emma has her files elsewhere, and there is a British man beside her who speaks for the butler.</summary>
    public static bool Offered(string voice) => voice is Emma or Butler || Here(voice);

    private const int Rate = 24000;
    /// <summary>
    /// So long nothing may sound before <see cref="NaturalVoice"/> takes over: before the first word, and later once all that came was played.
    /// </summary>
    internal static TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(1.5);
    /// <summary>The same for Mega. The voice that would go on is another one than Mega's, so it is worth to wait.</summary>
    internal static TimeSpan Patient { get; set; } = TimeSpan.FromSeconds(4);
    /// <summary>After a start that failed. Each one takes the graphics card for some seconds.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMinutes(1);

    /// <summary>A sound device that says nothing any more is lost.</summary>
    private static readonly TimeSpan Spare = TimeSpan.FromSeconds(3);

    // A request that is cut must not be read to its end first.
    private readonly HttpClient http = new(new SocketsHttpHandler { ResponseDrainTimeout = TimeSpan.Zero, UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly SemaphoreSlim starts = new(1, 1);
    private readonly CancellationTokenSource end = new();
    private Process? server;
    private long failedAt;
    private string asked = Emma;
    /// <summary>The voice of Onyx and that of Mega, and those of them that can speak now. None: the program does not run.</summary>
    private volatile string[] wanted = [], ready = [];
    private bool Can(string voice) => wanted.Contains(voice) && ready.Contains(voice);
    /// <summary>The sentence that is made now is late, so another voice may have to go on soon.</summary>
    private volatile bool late;
    private volatile Track? playing;

    /// <summary>The voice that the owner chose can speak now.</summary>
    public bool Ready => wanted is [var first, ..] && Can(first);
    /// <summary>It can speak, and nothing says that it will not.</summary>
    public bool Sure => Ready && !late;
    /// <summary><see cref="Sure"/> may have changed. Raised on any thread.</summary>
    public event Action? Changed;
    /// <summary>As <see cref="ISpeaker.Loudness"/> and <see cref="WindowsSpeaker.Told"/>.</summary>
    public double Loudness => playing?.Loudness ?? 0;
    public double? Told => playing?.Told;

    /// <summary>Gets this voice ready in the background. With <see cref="Emma"/>, or without its files, the program ends and the graphics card is free.</summary>
    /// <param name="second">The voice of Mega. It is not worth the graphics card alone.</param>
    public void Use(string voice, string? second = null)
    {
        // Every change of any setting comes here.
        if (asked == voice + second) return;
        asked = voice + second;
        if (voice != Emma && !theirs && !Here(voice)) { AppLog.Info("voice", "no human voice: a file is not there"); voice = Emma; }
        wanted = voice == Emma ? [] : second is null or Emma || second == voice || !(theirs || Here(second)) ? [voice] : [voice, second];
        _ = Warm();
    }

    /// <summary>The first sentence of a program and of a sample takes longer than those after it, so nobody hears that one. It never fails.</summary>
    private Task Warm() => Task.Run(async () =>
    {
        await starts.WaitAsync();
        try
        {
            var voices = wanted;
            if (voices.All(ready.Contains) && ready.All(voices.Contains) || end.IsCancellationRequested) return;
            ready = ready.Where(voices.Contains).ToArray();
            if (voices.Length == 0) { Stop(); return; }
            var clock = Stopwatch.StartNew();
            using var late = CancellationTokenSource.CreateLinkedTokenSource(end.Token);
            late.CancelAfter(TimeSpan.FromMinutes(1));
            var address = await Serve(late.Token);
            var started = clock.ElapsedMilliseconds;
            // Onyx's first: Mega's can come a moment later.
            foreach (var voice in voices.Except(ready).ToList())
            {
                var first = new Track();
                await Ask(address, Hello.Says, voice, first, late.Token);
                Hello.Keep(voice, first);
                // The model is on the graphics card now, and the program still holds its file and its own copy: 4 GB.
                if (server is { } running) Native.Trim(running);
                (ready, failedAt) = ([.. ready, voice], 0);
                Changed?.Invoke();
                AppLog.Info("voice", $"human voice ready in {clock.ElapsedMilliseconds} ms, the program took {started}");
            }
        }
        catch (Exception e)
        {
            (ready, failedAt) = ([], Stopwatch.GetTimestamp());
            Stop();
            if (!end.IsCancellationRequested) { Native.Log("human voice", e); Changed?.Invoke(); }
        }
        finally { starts.Release(); }
    });

    /// <summary>
    /// Speaks sentence by sentence, each from its first sound on, while the next ones are made. It ends when the last sound was played.
    /// </summary>
    /// <returns>What another voice has to say: nothing, all of it while this one is not ready, or what follows the last sentence that was heard.</returns>
    /// <param name="who">Mega's voice. Null: that of Onyx.</param>
    /// <param name="mega">The words are Mega's, for the test recorder.</param>
    public async Task<string> Say(string words, CancellationToken cut, string? who = null, bool mega = false)
    {
        var (early, orders) = (Interlocked.Exchange(ref ahead, null), Volatile.Read(ref ordered));
        var voice = who ?? (wanted is [var first, ..] ? first : Emma);
        Early? other = null;
        if (early is not null && (early.Words != words || early.Voice != voice || !Can(voice) || Painter.Busy)) { early.Quit.Cancel(); (other, early) = (early.Words != words ? early : null, null); }
        if (!Can(voice))
        {
            if (failedAt != 0 && Stopwatch.GetElapsedTime(failedAt) > Rest) { failedAt = 0; _ = Warm(); }
            return words;
        }
        // Beside a picture most answers would begin after Patience, and then with the other voice anyway.
        if (Painter.Busy) return words;
        var sentences = Sentences(words);
        var track = early?.Track ?? new Track(sentences.Select(s => s.Length).ToArray());
        track.Patience = who is null ? Patience : Patient;
        track.Begin();
        var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IWavePlayer? sound = null;
        var clock = Stopwatch.StartNew();
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cut, end.Token);
            // The device opens while the first sentence is made.
            using var gone = early is null ? default : stop.Token.Register(early.Quit.Cancel);
            var making = sounding = early?.Making ?? Make(track, sentences, voice, stop.Token);
            // It was made for the words after these.
            if (other is not null && orders == Volatile.Read(ref ordered)) Ahead(other.Words, other.Voice);
            try
            {
                Outlet to;
                try { (sound, to) = await (Interlocked.Exchange(ref device, null) ?? Task.Run(Open)); }
                // The device that waited went away.
                catch (Exception) when (!stop.IsCancellationRequested) { (sound, to) = Open(); }
                (to.From, to.Mega) = (track, mega);
                sound.PlaybackStopped += (_, e) => { if (e.Exception is { } lost) over.TrySetException(lost); else over.TrySetResult(); };
                sound.Play();
                playing = track;
                await await Task.WhenAny(making, over.Task).WaitAsync(stop.Token);
                track.Close();
                await over.Task.WaitAsync(track.Rest + Spare, stop.Token);
                return "";
            }
            catch (Exception e) when (!cut.IsCancellationRequested)
            {
                var program = making.IsFaulted;
                stop.Cancel();
                // No sound device, or it went away: what waits in the track is not heard.
                if (!program) { Native.Log("human voice, sound", e); return Left(track.Heard); }
                // An error of the program may repeat the words, so only its kind is written down.
                AppLog.Info("voice", $"the human voice failed after {clock.Elapsed.TotalSeconds:0.0} s ({e.GetType().Name}), the other one goes on");
                ready = [];
                _ = Warm();
                var from = track.Drop();
                try { await over.Task.WaitAsync(track.Rest + Spare, cut); } catch (Exception lost) when (!cut.IsCancellationRequested) { Native.Log("human voice, sound", lost); }
                return Left(from);
            }
            finally { stop.Cancel(); _ = making.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); }
        }
        finally { playing = null; sound?.Dispose(); if (late) { late = false; Changed?.Invoke(); } }

        string Left(int from) => string.Join(' ', sentences.Skip(from));
    }

    /// <summary>A text whose sound is made before its turn.</summary>
    private sealed record Early(string Words, string Voice, Track Track, CancellationTokenSource Quit) { public Task Making = Task.CompletedTask; }
    private Early? ahead;
    private int ordered;
    /// <summary>The sound of the text that is said now.</summary>
    private volatile Task sounding = Task.CompletedTask;

    /// <summary>These words are said next. Their sound is made as soon as that of the present ones is complete. Empty: none are.</summary>
    /// <param name="who">As in <see cref="Say"/>.</param>
    public void Ahead(string words, string? who)
    {
        Interlocked.Increment(ref ordered);
        Interlocked.Exchange(ref ahead, null)?.Quit.Cancel();
        if ((who ?? (wanted is [var first, ..] ? first : Emma)) is var voice && (words.Length == 0 || !Can(voice) || Painter.Busy)) return;
        var (sentences, now) = (Sentences(words), sounding);
        var next = new Early(words, voice, new Track(sentences.Select(s => s.Length).ToArray()) { Patience = Patient }, CancellationTokenSource.CreateLinkedTokenSource(end.Token));
        next.Making = Task.Run(async () =>
        {
            // The program makes one text at a time as fast as it is heard, but maybe not two.
            await Task.WhenAny(now, Task.Delay(Timeout.Infinite, next.Quit.Token));
            next.Quit.Token.ThrowIfCancellationRequested();
            await Make(next.Track, sentences, voice, next.Quit.Token);
        });
        _ = next.Making.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        ahead = next;
    }

    /// <summary>What an open device plays.</summary>
    private sealed class Outlet : IWaveProvider
    {
        public Track From = null!;
        public WaveFormat WaveFormat { get; } = new(Rate, 16, 1);
        public bool Mega;
        public int Read(Span<byte> buffer)
        {
            var n = From.Read(buffer);
            if (Trail.Plays && n > 0) Trail.Play(Mega, MemoryMarshal.Cast<byte, short>(buffer[..n]), Rate, Stopwatch.GetTimestamp() + (long)(Track.LagSeconds * Stopwatch.Frequency));
            return n;
        }
    }
    private Task<(IWavePlayer Device, Outlet To)>? device;

    private (IWavePlayer, Outlet) Open()
    {
        var (to, sound) = (new Outlet(), player?.Invoke() ?? new WasapiPlayerBuilder().WithLatency(60).Build());
        try { sound.Init(to); return (sound, to); } catch { sound.Dispose(); throw; }
    }

    /// <summary>To open the sound device takes 140 ms. It waits a few seconds and plays nothing; after them another one may be the owner's.</summary>
    private async void Unlock()
    {
        var mine = new Task<(IWavePlayer, Outlet)>(Open);
        if (Interlocked.CompareExchange(ref device, mine, null) is not null) return;
        mine.Start();
        try { await Task.Delay(WaitMs, end.Token); } catch (OperationCanceledException) { }
        if (Interlocked.CompareExchange(ref device, null, mine) != mine) return;
        try { (await mine).Item1.Dispose(); } catch (Exception e) { Native.Log("human voice, sound", e); }
    }
    internal int WaitMs { get; init; } = 5000;

    /// <summary>The first sentence of an answer that is still being written, and the pieces of its sound.</summary>
    private sealed record Start(string Words, string Voice, Channel<short[]> Sound, CancellationTokenSource Quit);
    private Start? soon;

    /// <summary>
    /// Onyx will probably say this sentence first. Its sound is made while the AI writes the rest, and nobody hears it before the text itself is said.
    /// When something else is said it is thrown away. Empty: it begins to write what it will say, so only the sound device is opened.
    /// </summary>
    public void Soon(string sentence)
    {
        if (wanted is not [var voice, ..] || !Can(voice) || Painter.Busy || !sounding.IsCompleted) return;
        Unlock();
        if (sentence.Length == 0 || soon is { } had && had.Words == sentence && had.Voice == voice) return;
        var next = new Start(sentence, voice, Channel.CreateUnbounded<short[]>(), CancellationTokenSource.CreateLinkedTokenSource(end.Token));
        Interlocked.Exchange(ref soon, next)?.Quit.Cancel();
        _ = Task.Run(async () =>
        {
            try { await Ask(address!, sentence, voice, sound => next.Sound.Writer.TryWrite(sound), next.Quit.Token); next.Sound.Writer.Complete(); }
            catch (Exception e) { next.Sound.Writer.Complete(e); }
        });
    }

    /// <summary>What was made of this sentence ahead, and the rest as it comes. Without any of it the sentence is asked for again.</summary>
    private async Task Pour(Start made, Track to, CancellationToken token)
    {
        using var gone = token.Register(made.Quit.Cancel);
        var some = false;
        try { await foreach (var sound in made.Sound.Reader.ReadAllAsync(token)) { some = true; to.Add(sound); } }
        catch (Exception) when (!some && !token.IsCancellationRequested) { await Ask(address!, made.Words, made.Voice, to, token); return; }
        to.End();
    }

    private async Task Make(Track track, IReadOnlyList<string> sentences, string voice, CancellationToken token)
    {
        var made = Interlocked.Exchange(ref soon, null);
        if (made is not null && (sentences.Count == 0 || made.Words != sentences[0] || made.Voice != voice)) { made.Quit.Cancel(); made = null; }
        foreach (var sentence in sentences)
        {
            track.Next();
            using var quit = CancellationTokenSource.CreateLinkedTokenSource(token);
            var asked = made is null ? Ask(address!, sentence, voice, track, quit.Token) : Pour(made, track, quit.Token);
            made = null;
            _ = asked.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            try
            {
                while (await Task.WhenAny(asked, Task.Delay(20, token)) != asked)
                {
                    token.ThrowIfCancellationRequested();
                    if (!late && track.Hungry > track.Patience / 2) { late = true; Changed?.Invoke(); }
                    if (track.Hungry > track.Patience) throw new TimeoutException();
                }
                await asked;
            }
            // This may be reached before the cut has gone on to the request, and then it never does.
            finally { quit.Cancel(); }
        }
    }

    private readonly bool theirs = at is not null;
    private string? address = at;

    /// <summary>One sentence, into the track while it is made.</summary>
    private async Task Ask(string address, string words, string voice, Track to, CancellationToken token) { await Ask(address, words, voice, sound => to.Add(sound), token); to.End(); }

    private async Task Ask(string address, string words, string voice, Action<short[]> to, CancellationToken token)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, address + "/v1/audio/speech")
        {
            Content = JsonContent.Create(new
            {
                model = "qwen", input = words, voice_ref = Sample(voice), reference_text = Said(voice), language = "en", seed = 7, stream_format = "sse", response_format = "pcm",
                // It rarely finds no end. There are 12.5 of them in a second, and a slow reader needs one for each letter.
                max_tokens = 100 + 3 * words.Length,
            }),
        };
        using var got = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, token);
        got.EnsureSuccessStatusCode();
        using var lines = new StreamReader(await got.Content.ReadAsStreamAsync(token));
        while (await lines.ReadLineAsync(token) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            if (line[5..].Trim() == "[DONE]") return;
            using var data = JsonDocument.Parse(line[5..]);
            if (data.RootElement.TryGetProperty("audio", out var sound)) to(MemoryMarshal.Cast<byte, short>(sound.GetBytesFromBase64()).ToArray());
            else if (data.RootElement.GetProperty("type").GetString() == "error") break;
        }
        throw new IOException("the voice program broke off");
    }

    /// <summary>Its address, once it answers.</summary>
    private async Task<string> Serve(CancellationToken token)
    {
        if (theirs || server is { HasExited: false }) return address!;
        Stop();
        int port;
        using (var free = new TcpListener(IPAddress.Loopback, 0)) { free.Start(); port = ((IPEndPoint)free.LocalEndpoint).Port; }
        address = $"http://127.0.0.1:{port}";
        var info = new ProcessStartInfo(Program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Program)! };
        foreach (var a in new[] { "--no-ui", "--host", "127.0.0.1", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture), "--backend", "vulkan", "--threads", "4",
                                  "--family", "qwen3_tts", "--model", Model, "--model-id", "qwen", "--task", "tts", "--mode", "streaming",
                                  // Onyx's sample and Mega's. With one slot, each change of the voice read its sample again: 1.5 s to the first sound instead of 0.3.
                                  "--session-option", "qwen3_tts.voice_prompt_cache_slots=2" }) info.ArgumentList.Add(a);
        server = Launch(info);
        // The next answer starts it again, but not before a while: it may end each time.
        server.Exited += (gone, _) => { if (gone == server) { (ready, failedAt) = ([], Stopwatch.GetTimestamp()); AppLog.Info("voice", "the voice program ended by itself"); Changed?.Invoke(); } };
        server.EnableRaisingEvents = true;
        while (true)
        {
            await Task.Delay(100, token);
            if (server.HasExited) throw new IOException($"the voice program ended with {server.ExitCode}");
            try { using var r = await http.GetAsync(address + "/health", token); if (r.IsSuccessStatusCode) return address; }
            catch (HttpRequestException) { }
        }
    }

    private void Stop()
    {
        var gone = server;
        server = null;
        try { gone?.Kill(); } catch (Exception e) { Native.Log("human voice", e); }
        gone?.Dispose();
    }

    internal static IReadOnlyList<string> Sentences(string text) => Spoken.Sentences(text);

    public void Dispose()
    {
        end.Cancel();
        Stop();
        http.Dispose();
    }

    /// <summary>
    /// The sound of one text, which plays while it is made. It leaves out the silence that the model puts around the words, up to a second, and it
    /// knows what is heard at this moment.
    /// </summary>
    /// <param name="letters">How long each sentence is.</param>
    internal sealed class Track(params int[] letters) : IWaveProvider
    {
        private const int Silent = 327, Before = Rate / 50, After = Rate / 10, Gap = Rate / 5, Step = (int)(Rate * WindowsSpeaker.StepSeconds);
        /// <summary>About as many letters are said in a second. Only a guess for a sentence that is not complete yet.</summary>
        private const int Pace = 14;
        /// <summary>From a sample that is handed to Windows until it is heard.</summary>
        internal const double LagSeconds = 0.06;
        private readonly Lock gate = new();
        private readonly List<short> all = new(), held = new();
        /// <summary>Where each sentence begins, and how loud each step is.</summary>
        private readonly List<int> starts = new();
        private readonly List<float> loud = new();
        /// <summary>The place that was handed over at each step of the clock. While the track waits it is the next place, turned round (~).</summary>
        private readonly List<int> steps = new();
        private int taken;
        private long given, began, hungry = Stopwatch.GetTimestamp();
        /// <summary>It plays.</summary>
        private bool flows;
        /// <summary>Somebody waits for its sound. One that is made ahead can take its time.</summary>
        private bool begun;
        /// <summary>So long nothing may sound before another voice goes on.</summary>
        public TimeSpan Patience { get; set; } = HumanVoice.Patience;
        /// <summary>It is heard from now on.</summary>
        public void Begin() { lock (gate) { begun = true; if (hungry != 0) hungry = Stopwatch.GetTimestamp(); } }
        /// <summary>
        /// So much is there before it plays, and again when it ran dry: the next piece comes after about 160 ms, and the first one can be very short.
        /// While the card paints as well the pieces come in bursts, and then it waits for more.
        /// </summary>
        private int enough = Rate / 5;
        private static readonly TimeSpan Late = TimeSpan.FromSeconds(0.7);
        private bool sounds, whole, closed;
        // Its loudest moments are 0.13 to 0.29, and a quiet beginning is none of them.
        private float most = 0.15f;
        private double told;

        public WaveFormat WaveFormat { get; } = new(Rate, 16, 1);

        /// <summary>A sentence begins.</summary>
        public void Next()
        {
            lock (gate)
            {
                if (starts.Count > 0) Append(new short[Gap]);
                starts.Add(all.Count);
                held.Clear();
                (sounds, whole) = (false, false);
            }
        }

        public void Add(ReadOnlySpan<short> sound)
        {
            lock (gate)
            {
                if (closed) return;
                held.AddRange(sound);
                var last = held.FindLastIndex(s => Math.Abs((int)s) > Silent) + 1;
                if (!sounds)
                {
                    held.RemoveRange(0, Math.Max(0, (last > 0 ? held.FindIndex(s => Math.Abs((int)s) > Silent) : held.Count) - Before));
                    if (last == 0) return;
                    last = held.FindLastIndex(s => Math.Abs((int)s) > Silent) + 1;
                    sounds = true;
                    if (hungry != 0 && Stopwatch.GetElapsedTime(hungry) > Late) enough = Rate;
                }
                // The silence after it may be the end.
                Append(CollectionsMarshal.AsSpan(held)[..last]);
                held.RemoveRange(0, last);
                if (last > 0) hungry = 0;
            }
        }

        /// <summary>The sentence is complete.</summary>
        public void End()
        {
            lock (gate)
            {
                if (!sounds) throw new IOException("the voice program made no sound");
                Append(CollectionsMarshal.AsSpan(held)[..Math.Min(held.Count, After)]);
                whole = true;
            }
        }

        /// <summary>Nothing comes any more: the sound ends with what is there.</summary>
        public void Close() { lock (gate) closed = true; }

        /// <summary>The last sentence broke off. Without a sound of it yet it is taken out. Returns the first sentence that has to be said by another voice.</summary>
        public int Drop()
        {
            lock (gate)
            {
                closed = true;
                if (starts.Count == 0 || taken > starts[^1]) return starts.Count;
                all.RemoveRange(starts[^1], all.Count - starts[^1]);
                loud.RemoveRange(all.Count / Step, loud.Count - all.Count / Step);
                return starts.Count - 1;
            }
        }

        /// <summary>How many sentences were heard, the one that sounds too.</summary>
        public int Heard { get { lock (gate) return starts.Count(s => s < taken); } }

        /// <summary>So much is still to be heard.</summary>
        public TimeSpan Rest { get { lock (gate) return TimeSpan.FromSeconds((double)(all.Count - taken) / Rate); } }

        /// <summary>So long there was nothing to play.</summary>
        public TimeSpan Hungry { get { lock (gate) return hungry == 0 || !begun ? TimeSpan.Zero : Stopwatch.GetElapsedTime(hungry); } }

        private void Append(ReadOnlySpan<short> sound)
        {
            all.AddRange(sound);
            while ((loud.Count + 1) * Step <= all.Count)
            {
                double sum = 0;
                for (int i = loud.Count * Step; i < (loud.Count + 1) * Step; i++) sum += all[i] / 32768.0 * (all[i] / 32768.0);
                loud.Add((float)Math.Sqrt(sum / Step));
                most = Math.Max(most, loud[^1]);
            }
        }

        public int Read(Span<byte> buffer)
        {
            var to = MemoryMarshal.Cast<byte, short>(buffer);
            lock (gate)
            {
                if (began == 0) began = Stopwatch.GetTimestamp();
                var ready = all.Count - taken;
                if (flows && ready < to.Length && sounds && !whole) enough = Rate;
                flows = closed || (flows && ready > 0) || ready >= enough || (whole && ready > 0);
                var n = flows ? Math.Min(to.Length, ready) : 0;
                CollectionsMarshal.AsSpan(all).Slice(taken, n).CopyTo(to);
                if (!closed) { to[n..].Clear(); hungry = n == to.Length ? 0 : hungry == 0 ? Stopwatch.GetTimestamp() : hungry; }
                var played = closed ? n : to.Length;
                for (long at; (at = steps.Count * (long)Step - given) < played; ) steps.Add(at < n ? taken + (int)at : ~(taken + n));
                taken += n;
                given += played;
                return played * 2;
            }
        }

        /// <summary>The one of <see cref="steps"/> that is heard now.</summary>
        private int Now() => began == 0 || (int)((Stopwatch.GetElapsedTime(began).TotalSeconds - LagSeconds) / WindowsSpeaker.StepSeconds) is var at && (at < 0 || steps.Count == 0) ? ~0 : steps[Math.Min(at, steps.Count - 1)];

        public double Loudness { get { lock (gate) return Now() is >= 0 and var at && at / Step < loud.Count ? Math.Pow(loud[at / Step] / most, 0.7) : 0; } }

        public double? Told
        {
            get
            {
                lock (gate)
                {
                    var now = Now();
                    // Nothing of it was heard yet.
                    if (now == ~0) return null;
                    if (now < 0) now = ~now;
                    var n = Math.Max(0, starts.FindLastIndex(s => s <= now));
                    var complete = n < starts.Count - 1 || whole;
                    double size = (n < starts.Count - 1 ? starts[n + 1] : all.Count) - starts[n];
                    if (!complete) size = Math.Max(size, letters[n] * Rate / Pace);
                    // A guess that was too short must not take words back.
                    return told = Math.Max(told, (letters.Take(n).Sum() + Math.Min(1, (now - starts[n]) / size) * letters[n]) / letters.Sum());
                }
            }
        }
    }

    /// <summary>Starts a program that ends with Onyx, also when Onyx crashes or is killed.</summary>
    internal static Process Launch(ProcessStartInfo info)
    {
        var started = Process.Start(info)!;
        if (!AssignProcessToJobObject(Job.Value, started.Handle)) { started.Kill(); throw new InvalidOperationException("Windows did not tie the program to Onyx, error " + Marshal.GetLastPInvokeError()); }
        return started;
    }

    /// <summary>Windows closes it when Onyx ends, however that happens, and ends all that is in it.</summary>
    private static readonly Lazy<nint> Job = new(() =>
    {
        var job = CreateJobObjectW(0, 0);
        // Kill on close.
        var limits = new Limits { Flags = 0x2000 };
        if (job == 0 || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<Limits>())) throw new InvalidOperationException("Windows did not make a job for the program, error " + Marshal.GetLastPInvokeError());
        return job;
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint LeastWorkingSet, MostWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong Io1, Io2, Io3, Io4, Io5, Io6;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateJobObjectW(nint security, nint name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(nint job, int kind, ref Limits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(nint job, nint process);
}
