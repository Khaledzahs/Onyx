// WasapiCapture is marked obsolete in NAudio 3.4 in favour of the newer WasapiRecorder. WasapiCapture is the long-tested
// path and does all Onyx needs; moving is a later change once Windows testing has a baseline.
#pragma warning disable CS0618
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Onyx.Core;

namespace Onyx.App;

/// <summary>A recording device as the page Audio lists it.</summary>
internal sealed record MicDevice(string Id, string Name, bool IsDefault);

/// <summary>
/// The microphone through WASAPI shared mode, on the Windows default recording device or a chosen one.
/// Every WASAPI and MMDevice call runs on worker (MTA) threads, never on the WPF (STA) thread: COM objects made in one
/// apartment do not work from the other. Audio arrives in the device's own format (usually 48 kHz float stereo) and is
/// kept as mono at the device rate; <see cref="End"/> turns it into 16 kHz mono for the speech models.
/// </summary>
internal sealed class Mic : IDisposable
{
    /// <summary>Recording goes on at most this long after the key comes up, so the last word is not cut.</summary>
    public const int TailMs = 250;
    /// <summary>
    /// It always goes on this long: buffers arrive every 20 ms, so the newest sound is up to about 40 ms late. After that
    /// the tail ends as soon as the last 150 ms are quiet (<see cref="AudioMath.TailQuiet"/>), which is the usual case when
    /// the owner stopped talking before letting go.
    /// </summary>
    public const int ShortestTailMs = 100;
    /// <summary>With pre-roll on, this much sound from before the key press is kept.</summary>
    public const int PreRollMs = 300;

    private readonly object gate = new();
    private MMDeviceEnumerator? enumerator;
    private MMDeviceNotificationClient? notices;
    private WasapiCapture? capture;
    private MMDevice? device;
    /// <summary>The open device's ID, read once when it opens. Notification callbacks compare against it without COM calls.</summary>
    private volatile string? openId;
    /// <summary>Counts takes, so an End that is still in its tail cannot stop the next take's device.</summary>
    private int takeId;
    private SampleKind kind;
    private int channels, rate;
    private readonly List<float> take = new();
    private readonly Queue<float> ring = new();
    private readonly List<float> scratch = new();
    private float loudest;
    private bool taking, stale;
    private DateTime began;
    private string? deviceId;
    private bool preRoll;
    private volatile bool needed, bluetooth, shut;
    /// <summary>When the open device started, in milliseconds of the PC's clock.</summary>
    private long openedAt;

    /// <summary>What Windows said when it did not open or broke off, in words for the owner (<see cref="MicFault"/>). Null: it is open, or nobody tried.</summary>
    public string? Fault { get; private set; }
    /// <summary>Windows does not let Onyx use it.</summary>
    public bool Denied { get; private set; }
    /// <summary>The name of the microphone that is open.</summary>
    public string? Device { get; private set; }
    /// <summary>It is not the chosen one: that one is not there, so the default stands in for it.</summary>
    public bool Instead { get; private set; }
    /// <summary>The loudness of the last buffer, 0 to 1.</summary>
    public float Level { get; private set; }
    /// <summary>For how many seconds every sample was exactly zero.</summary>
    public double Flat { get; private set; }

    /// <summary>
    /// Muted, locked or asleep: it is closed, nothing opens it, and a buffer that is still under way is thrown away.
    /// </summary>
    public bool Shut
    {
        get => shut;
        set
        {
            if (value == shut) return;
            shut = value;
            if (!value) { Settle(); return; }
            lock (gate) { taking = false; takeId++; take.Clear(); ring.Clear(); spare = null; (Level, Flat) = (0, 0); }
            _ = Task.Run(() => CloseDevice());
        }
    }

    /// <summary>Every buffer while the device is open: mono at its own rate, and when it came (<see cref="System.Diagnostics.Stopwatch"/> ticks). Raised on the capture thread.</summary>
    public event Action<float[], int, long>? Sound;

    public bool Taking { get { lock (gate) return taking; } }

    /// <summary>Null follows the Windows default recording device, also when it changes. Otherwise a device ID from <see cref="Devices"/>.</summary>
    public string? DeviceId
    {
        get => deviceId;
        set { if (value == deviceId) return; deviceId = value; Reopen(); }
    }

    /// <summary>
    /// Off by default. On: the device stays open while idle and the last 300 ms before the key press are kept, so the
    /// first syllable is never lost. Windows then shows the microphone as in use the whole time.
    /// </summary>
    public bool PreRoll
    {
        get => preRoll;
        set
        {
            if (value == preRoll) return;
            preRoll = value;
            Settle();
        }
    }

    /// <summary>
    /// Hands-free listens. Without it a Bluetooth microphone is open only while a key records: an open one keeps the headset in call
    /// quality, so music sounds bad. The first word after the key can then be late, because the headset has to switch first.
    /// </summary>
    public bool Needed
    {
        get => needed;
        set { if (value == needed) return; needed = value; if (bluetooth) Settle(); }
    }

    /// <summary>It is closed because it is Bluetooth and nothing needs it, so no sound is no fault.</summary>
    public bool Resting => openId is null && !Kept(true, needed, bluetooth);

    /// <summary>The device stays open while nothing records.</summary>
    internal static bool Kept(bool preRoll, bool needed, bool bluetooth) => preRoll && (needed || !bluetooth);

    /// <param name="bus">What Windows says the device hangs on: BTHHFENUM or BTHENUM, else USB, HDAUDIO and so on.</param>
    internal static bool Bluetooth(string? bus) => bus?.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) == true;
    private static readonly PropertyKey Bus = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);

    /// <summary>Opens or closes the idle device, as it is wanted now.</summary>
    private void Settle() => _ = Task.Run(() =>
    {
        lock (gate) if (capture is null) { if (preRoll) OpenLocked(); return; }
        CloseDevice(idle: true);
    });

    private MMDeviceEnumerator Enumerator()
    {
        if (enumerator is not null) return enumerator;
        enumerator = new MMDeviceEnumerator();
        try
        {
            // false: events arrive on the audio service's thread. The handler only marks state and hands work to the pool,
            // because it must not call back into the audio stack there.
            notices = enumerator.CreateNotificationClient(false);
            // Handlers never take the gate or touch COM here: the audio service holds its own lock while it calls them.
            notices.DefaultDeviceChanged += (_, e) =>
            {
                // With a chosen one that is there, the default is nobody's business. While another one stands in for it, or none is open, it is.
                if (e.Flow != DataFlow.Capture || e.Role != Role.Console || (deviceId is not null && openId == deviceId)) return;
                _ = Task.Run(Reopen);
            };
            // The open one went away, or the chosen one is back and another one stood in for it.
            notices.DeviceStateChanged += (_, e) => { if (e.DeviceId == openId || e.DeviceId == deviceId) _ = Task.Run(Reopen); };
        }
        catch (Exception e) { Native.Log("mic notices", e); }
        return enumerator;
    }

    /// <summary>The device changed: the next take opens the new one. An idle pre-roll stream moves at once.</summary>
    private void Reopen()
    {
        lock (gate)
        {
            // With pre-roll it should be open: there was no microphone, and now there may be one.
            if (capture is null && !preRoll) return;
            stale = true;
            if (taking) return;
        }
        Close(moved: true);
    }

    /// <summary>Closes the device and, with pre-roll on, opens it again.</summary>
    public void Restart() => Close(moved: false);
    /// <param name="moved">Only because the device changed: a take that began since then has the new one already, or is followed by this again.</param>
    private void Close(bool moved) => _ = Task.Run(() =>
    {
        if (moved) lock (gate) if (!stale || taking) return;
        CloseDevice();
        if (preRoll) lock (gate) if (capture is null) OpenLocked();
    });

    /// <summary>Active recording devices. Runs on a worker thread; call it from any thread.</summary>
    public List<MicDevice> Devices() => Task.Run(() =>
    {
        var list = new List<MicDevice>();
        try
        {
            lock (gate)
            {
                var en = Enumerator();
                string? fallback = null;
                if (en.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out var d)) using (d) fallback = d.ID;
                using var all = en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
                foreach (var m in all) using (m) list.Add(new MicDevice(m.ID, m.FriendlyName, m.ID == fallback));
            }
        }
        catch (Exception e) { Native.Log("mic list", e); }
        return list;
    }).GetAwaiter().GetResult();

    /// <summary>Starts a take. Opens the device unless pre-roll keeps it open. False when there is no device or privacy settings block it.</summary>
    /// <param name="lead">So many seconds from before the key are taken along.</param>
    public bool Begin(double lead = PreRollMs / 1000.0)
    {
        // WASAPI is opened on a worker thread. The WPF thread waits for it: opening takes tens of milliseconds.
        return Task.Run(() =>
        {
            bool moved;
            lock (gate) moved = capture is not null && stale && !preRoll;
            if (moved) CloseDevice();
            lock (gate)
            {
                if (shut || (capture is null && !OpenLocked(take: true))) return false;
                // The key came down again while the last take was in its tail: that one is whole and still belongs to its hold.
                spare = taking ? (takeId, new List<float>(take), rate, loudest) : null;
                take.Clear();
                loudest = 0;
                // It gives back the beginning of the first word, but it does not count as speech: who only spoke before the key went down asked for nothing.
                if (preRoll) take.AddRange(ring.Skip(Math.Max(0, ring.Count - (int)(lead * rate))));
                ring.Clear();
                taking = true;
                takeId++;
                began = DateTime.UtcNow;
                return true;
            }
        }).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Ends the take after the tail and returns its audio as 16 kHz mono, the loudest sample, how long the key was held
    /// and how long the tail ran.
    /// </summary>
    public async Task<(float[] Audio, float Loudest, TimeSpan Held, double TailMs)?> End()
    {
        TimeSpan held; int id; float peak;
        List<float>? early = null; int from = 0; float loud = 0;
        lock (gate)
        {
            if (!taking) return null;
            held = DateTime.UtcNow - began; id = takeId;
            // The spoken peak without the key clicks, read once at key up.
            peak = AudioMath.SpeechPeak(take, rate, take.Count);
        }
        var tail = System.Diagnostics.Stopwatch.StartNew();
        await Task.Delay(ShortestTailMs);
        while (true)
        {
            bool quiet;
            lock (gate)
            {
                if (spare is { } s && s.Id == id) { (early, from, loud) = (s.Audio, s.Rate, s.Loudest); spare = null; break; }
                if (!taking || takeId != id) return null;   // stopped during the tail
                quiet = AudioMath.TailQuiet(take, rate, peak);
            }
            if (quiet || tail.ElapsedMilliseconds >= TailMs) break;
            await Task.Delay(20);
        }
        var tailMs = tail.Elapsed.TotalMilliseconds;
        if (early is not null) return (await Task.Run(() => AudioMath.Resample(early, from)), loud, held, tailMs);
        List<float> audio;
        lock (gate)
        {
            if (!taking || takeId != id) return null;
            taking = false;
            audio = new List<float>(take);
            take.Clear();
            from = rate; loud = loudest;
        }
        // The sound is safe, so nobody waits for the device to close.
        if (stale) Reopen();
        else if (!Kept(preRoll, needed, bluetooth)) _ = Task.Run(() => CloseDevice(idle: true));
        var resampled = from <= 0 ? Array.Empty<float>() : await Task.Run(() => AudioMath.Resample(audio, from));
        return (resampled, loud, held, tailMs);
    }

    /// <summary>Drops the take. The device closes unless it is kept open.</summary>
    /// <param name="only">Only this one: the hold before it is whole, and its request still comes.</param>
    public void Abort(bool only = false)
    {
        lock (gate) { taking = false; takeId++; take.Clear(); if (!only) spare = null; }
        if (stale) Reopen();
        else if (!Kept(preRoll, needed, bluetooth)) Task.Run(() => CloseDevice()).Wait(1000);
    }

    // ---- the device ----------------------------------------------------------------------------------------------

    /// <summary>Only for the checks: stands in for Windows, so that no check ever opens the owner's microphone. It gets the ID of the chosen device, and throws what Windows would.</summary>
    internal Func<string?, (WasapiCapture Stream, string Id, string Name, bool Bluetooth)>? Source;

    /// <summary>Must hold the gate and run on a worker thread.</summary>
    /// <param name="take">For a take, which also opens a device that is not kept open.</param>
    private bool OpenLocked(bool take = false)
    {
        if (shut) return false;
        try
        {
            if (Source is { } source)
            {
                var s = source(deviceId);
                bluetooth = s.Bluetooth;
                if (!take && !taking && !Kept(preRoll, needed, bluetooth)) return false;
                Turns(AudioMath.SpeechRate);
                (capture, openId, stale, openedAt, kind, channels) = (s.Stream, s.Id, false, Environment.TickCount64, SampleKind.Float32, 1);
                (Fault, Denied, Device, Instead, Flat) = (null, false, s.Name, deviceId is not null && s.Id != deviceId, 0);
                if (Trail.On) Trail.Note("microphone opened", new { device = Device, instead = Instead, rate, channels, kind = kind.ToString() });
                return true;
            }
            Hardware.Open("microphone");
            var en = Enumerator();
            MMDevice? d = null;
            if (deviceId is not null)
            {
                try { d = en.GetDevice(deviceId); if (d.State != DeviceState.Active) { d.Dispose(); d = null; } }
                catch (Exception e) { Native.Log("mic chosen", e); d = null; }
            }
            // The chosen device is gone: use the default rather than fail.
            if (d is null && !en.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out d)) { Fault = MicFault.None; return false; }
            bluetooth = Bluetooth(OtherSound.Read(d, Bus) as string);
            if (!take && !taking && !Kept(preRoll, needed, bluetooth)) { d.Dispose(); return false; }
            WasapiCapture? c = null;
            try
            {
                // Event-driven with 20 ms buffers: low delay, and nothing to poll.
                c = new WasapiCapture(d, true, 20);
                var f = c.WaveFormat;
                if (Kind(f) is not { } k) throw new NotSupportedException("Recording format " + f);
                kind = k; channels = f.Channels; Turns(f.SampleRate);
                // Set before StartRecording: the first buffer checks that it comes from the current stream.
                capture = c; device = d; stale = false; openId = d.ID;
                c.DataAvailable += OnData;
                c.RecordingStopped += (s, e) => { if (e.Exception is not null) Broke(s, e.Exception); };
                openedAt = Environment.TickCount64;
                c.StartRecording();
                (Fault, Denied, Device, Instead, Flat) = (null, false, d.FriendlyName, deviceId is not null && d.ID != deviceId, 0);
                AppLog.Info("mic", $"open: {Device}{(Instead ? ", in place of the chosen one" : "")}");
                if (Trail.On) Trail.Note("microphone opened", new { device = Device, instead = Instead, rate, channels, kind = kind.ToString() });
                return true;
            }
            catch
            {
                // Access denied (privacy settings), a device that vanished or an odd format: free it and report no mic.
                capture = null; device = null; openId = null;
                try { c?.Dispose(); } catch (Exception e) { Native.Log("mic dispose", e); }
                d.Dispose();
                throw;
            }
        }
        catch (Exception e) { Failed(e); Native.Log("mic", e); return false; }
    }

    /// <summary>The device has this rate. A take that goes on after the one before it was lost keeps its sound as it was.</summary>
    private void Turns(int hz)
    {
        if (taking && hz != rate && take.Count > 0)
        {
            var same = AudioMath.Resample(take, rate, hz);
            take.Clear(); take.AddRange(same);
        }
        rate = hz;
    }

    private void Failed(Exception e)
    {
        (Fault, Denied) = (e is NotSupportedException ? MicFault.Format : MicFault.Of(e.HResult), unchecked((uint)e.HResult) == 0x80070005);
        if (Trail.On) Trail.Note("microphone failed", new { why = Fault });
    }

    /// <summary>
    /// The open stream ended by itself: unplugged, switched off, or another format was set. It is opened again at once, unless it had
    /// only just begun: then it would go round and round, and the slower tries of <see cref="OpenMic.Tick"/> take over.
    /// </summary>
    private void Broke(object? stream, Exception e)
    {
        Native.Log("mic stopped", e);
        lock (gate) if (!ReferenceEquals(stream, capture)) return;
        Failed(e);
        if (Environment.TickCount64 - openedAt > 2000) Restart(); else _ = Task.Run(() => CloseDevice());
    }

    /// <summary>The take of a hold that ended a moment before the next one began.</summary>
    private (int Id, List<float> Audio, int Rate, float Loudest)? spare;

    /// <summary>Called on the capture thread for every buffer.</summary>
    private void OnData(object? sender, WaveInEventArgs e)
    {
        var at = System.Diagnostics.Stopwatch.GetTimestamp();
        float[]? piece = null; var hz = 0;
        lock (gate)
        {
            if (shut || !ReferenceEquals(sender, capture)) return;
            scratch.Clear();
            var loud = AudioMath.AppendMono(e.Buffer.AsSpan(0, e.BytesRecorded), kind, channels, scratch);
            Level = loud;
            Flat = loud == 0 ? Flat + scratch.Count / (double)rate : 0;
            if (taking)
            {
                take.AddRange(scratch);
                if (loud > loudest) loudest = loud;
            }
            else if (preRoll)
            {
                foreach (var v in scratch) ring.Enqueue(v);
                var keep = rate * PreRollMs / 1000;
                while (ring.Count > keep) ring.Dequeue();
            }
            if (Sound is not null) { piece = scratch.ToArray(); hz = rate; }
        }
        if (piece is not null) Sound?.Invoke(piece, hz, at);
    }

    /// <summary>
    /// Detaches the stream under the gate, then stops and frees it outside the gate: disposing waits for the capture
    /// thread, and that thread may be waiting for the gate in <see cref="OnData"/>.
    /// </summary>
    /// <param name="idle">Only when nothing records and it is not to be kept open.</param>
    private void CloseDevice(bool idle = false)
    {
        WasapiCapture? c; MMDevice? d;
        lock (gate)
        {
            if (idle && (taking || Kept(preRoll, needed, bluetooth))) return;
            c = capture; d = device;
            capture = null; device = null; openId = null;
            (Device, Level) = (null, 0);
            ring.Clear();
        }
        if (c is null) return;
        if (Trail.On) Trail.Note("microphone closed");
        if (Source is not null) return;
        try { c.DataAvailable -= OnData; c.StopRecording(); } catch (Exception e) { Native.Log("mic stop", e); }
        try { c.Dispose(); } catch (Exception e) { Native.Log("mic dispose", e); }
        try { d?.Dispose(); } catch (Exception e) { Native.Log("mic dispose", e); }
    }

    private static readonly Guid FloatFormat = new("00000003-0000-0010-8000-00aa00389b71");
    private static readonly Guid PcmFormat = new("00000001-0000-0010-8000-00aa00389b71");

    private static SampleKind? Kind(WaveFormat f)
    {
        var encoding = f.Encoding;
        if (f is WaveFormatExtensible x) encoding = x.SubFormat == FloatFormat ? WaveFormatEncoding.IeeeFloat : x.SubFormat == PcmFormat ? WaveFormatEncoding.Pcm : encoding;
        return (encoding, f.BitsPerSample) switch
        {
            (WaveFormatEncoding.IeeeFloat, 32) => SampleKind.Float32,
            (WaveFormatEncoding.Pcm, 16) => SampleKind.Int16,
            (WaveFormatEncoding.Pcm, 24) => SampleKind.Int24,
            (WaveFormatEncoding.Pcm, 32) => SampleKind.Int32,
            _ => null,
        };
    }

    public void Dispose()
    {
        Task.Run(() =>
        {
            CloseDevice();
            try { notices?.Dispose(); enumerator?.Dispose(); } catch (Exception e) { Native.Log("mic dispose", e); }
        }).Wait(1500);
    }
}
