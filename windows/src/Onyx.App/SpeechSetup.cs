using System.Formats.Tar;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Onyx.Core;
using SharpCompress.Compressors.BZip2;

namespace Onyx.App;

internal enum SpeechStage { Downloading, Checking, Unpacking, Loading, Ready, Failed }

/// <summary>Where an install is. <see cref="Fraction"/> is 0 to 1 within the stage; bytes are for downloads.</summary>
internal sealed record SpeechProgress(SpeechEngine Engine, SpeechStage Stage, double Fraction, long Done = 0, long Total = 0);

/// <summary>A snapshot for the settings window. <see cref="Active"/> is the engine a transcription uses now; null means none is installed.</summary>
internal sealed record SpeechStatus(
    SpeechEngine Preferred,
    SpeechEngine? Active,
    bool ParakeetInstalled,
    bool WhisperInstalled,
    string WhisperModel,
    SpeechProgress? Installing,
    string? Error,
    bool CohereInstalled = false)
{
    public bool Ready => Active is not null;
    /// <summary>Why nothing can be read, short enough for the pill. The settings show <see cref="Error"/>.</summary>
    public string? Trouble => Ready ? null : ParakeetInstalled || WhisperInstalled || CohereInstalled ? "Speech does not work. Open the settings." : "Speech is not set up yet";
    public bool Installed(SpeechEngine e) => e == SpeechEngine.Parakeet ? ParakeetInstalled : e == SpeechEngine.Cohere ? CohereInstalled : WhisperInstalled;
}

/// <summary>
/// Downloads and installs the speech models into %LOCALAPPDATA%\Onyx\models. Downloads resume (HTTP Range on a
/// .part file), are checked against the published size and SHA-256, and Parakeet's .tar.bz2 is unpacked there.
/// Only an explicit <see cref="StartInstall"/> (the settings window) downloads anything; the talk key never does.
/// </summary>
internal static class SpeechSetup
{
    public const string RuntimeText =
        "Speech could not start because a Windows library is missing. Install the Microsoft Visual C++ Redistributable from https://aka.ms/vs/17/release/vc_redist.{0}.exe, then restart Onyx.";

    /// <summary>Raised on a worker thread whenever status changes. UI code must move to its own thread.</summary>
    public static event Action? Changed;

    /// <summary>Parakeet by default. Whisper is used anyway while Parakeet is not installed (or will not load).</summary>
    public static SpeechEngine Preferred { get => preferred; set { preferred = value; Raise(); } }
    private static SpeechEngine preferred = SpeechEngine.Parakeet;

    /// <summary>"base.en" or "small.en", the Whisper model for the fallback.</summary>
    public static string WhisperModel { get => whisperModel; set { var v = value == "small.en" ? "small.en" : "base.en"; if (v == whisperModel) return; whisperModel = v; Raise(); } }
    private static string whisperModel = "base.en";

    /// <summary>"en", "ar" or "auto": the language Cohere is told to expect. It is read for every request, so a change needs no reload.</summary>
    public static string Language { get => language; set => language = SpeechModels.Language(value); }
    private static volatile string language = "en";

    /// <summary>For the benches: models that are read where they are, whatever folder the settings are in.</summary>
    internal static string? ModelsElsewhere;
    public static string ModelsFolder => ModelsElsewhere ?? Path.Combine(Settings.LocalFolder, "models");

    public static string PathOf(SpeechModel m, string file) => Path.Combine(ModelsFolder, SpeechModels.Home(m), file);

    private static readonly object gate = new();
    private static Task? running;
    private static CancellationTokenSource? cancel;
    private static SpeechProgress? progressNow;
    private static string? error;
    /// <summary>Engines that failed, until when they are left out (<see cref="Environment.TickCount64"/>), and how often in a row they were.</summary>
    private static readonly Dictionary<SpeechEngine, (long Until, int Times)> broken = new();
    private static bool Out(SpeechEngine e) => broken.TryGetValue(e, out var b) && Environment.TickCount64 < b.Until;
    /// <summary>
    /// A full graphics card is empty again later, so a failed engine gets another try by itself: soon when no other one can read, since Onyx is deaf
    /// until then, and else rarely, since loading it holds speech up for a moment. Each time it fails again it waits twice as long, up to an hour.
    /// </summary>
    internal static TimeSpan AgainAlone { get; set; } = TimeSpan.FromSeconds(15);
    internal static TimeSpan AgainBeside { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Set by <see cref="Speech"/>: loads the active engine and runs a second of silence through it.</summary>
    internal static Func<CancellationToken, Task>? Warmer;

    private static void Raise()
    {
        try { Changed?.Invoke(); } catch (Exception e) { Native.Log("speech changed", e); }
    }

    /// <summary>Every download the engine needs is there.</summary>
    public static bool Installed(SpeechEngine engine, string? whisper = null) => SpeechModels.Parts(engine, whisper ?? whisperModel).All(Installed);

    private static bool Installed(SpeechModel m) =>
        SpeechModels.Installed(m,
            rel => { var f = new FileInfo(Path.Combine(ModelsFolder, rel)); return f.Exists ? f.Length : null; },
            rel => { try { var p = Path.Combine(ModelsFolder, rel); return File.Exists(p) ? File.ReadAllText(p) : null; } catch (IOException) { return null; } });

    public static SpeechStatus Status
    {
        get
        {
            var status = new SpeechStatus(preferred, null, Installed(SpeechEngine.Parakeet), Installed(SpeechEngine.Whisper), whisperModel, null, null, Installed(SpeechEngine.Cohere));
            lock (gate)
            {
                // The chosen engine, else whichever works: Parakeet before Whisper before Cohere.
                SpeechEngine? active = null;
                foreach (var e in new[] { preferred, SpeechEngine.Parakeet, SpeechEngine.Whisper, SpeechEngine.Cohere })
                    if (status.Installed(e) && !Out(e)) { active = e; break; }
                return status with { Active = active, Installing = running is { IsCompleted: false } ? progressNow : null, Error = active is null && error == CohereEngine.Failed ? CohereEngine.Alone : error };
            }
        }
    }

    /// <summary>The engine does not work. Status skips it for a while, or until it is installed or chosen again.</summary>
    /// <param name="lasting">Another try would fail the same way: a Windows library is missing.</param>
    internal static void MarkBroken(SpeechEngine engine, string message, bool lasting = false)
    {
        TimeSpan wait;
        lock (gate)
        {
            var times = broken.GetValueOrDefault(engine).Times + 1;
            var alone = !new[] { SpeechEngine.Parakeet, SpeechEngine.Whisper, SpeechEngine.Cohere }.Any(e => e != engine && Installed(e) && !Out(e));
            wait = (alone ? AgainAlone : AgainBeside) * Math.Pow(2, Math.Min(times - 1, 12));
            if (wait > TimeSpan.FromHours(1)) wait = TimeSpan.FromHours(1);
            broken[engine] = (lasting ? long.MaxValue : Environment.TickCount64 + (long)wait.TotalMilliseconds, times);
            error = message;
        }
        AppLog.Info("speech", $"{engine} is left out{(lasting ? "" : $" for {wait.TotalSeconds:0} s")}");
        // Whoever listens loads it ahead of the next words (Speech.OnChanged).
        if (!lasting) _ = Task.Delay(wait + TimeSpan.FromMilliseconds(50)).ContinueWith(_ => { if (Suspect(engine)) Raise(); }, TaskScheduler.Default);
        Raise();
    }

    /// <summary>It failed lately and has not read anything since.</summary>
    internal static bool Suspect(SpeechEngine engine) { lock (gate) return broken.ContainsKey(engine); }

    /// <summary>It read real words again, so what went wrong before is over.</summary>
    internal static void Works(SpeechEngine engine)
    {
        lock (gate) { if (!broken.Remove(engine)) return; error = null; }
        AppLog.Info("speech", $"{engine} works again");
        Raise();
    }

    internal static void ClearError() { lock (gate) error = null; Raise(); }

    /// <summary>The owner chose this engine again: forget that it would not load, so it gets one more try.</summary>
    internal static void Retry(SpeechEngine engine)
    {
        lock (gate) { broken.Remove(engine); error = null; }
        Raise();
    }

    public static string SizeText(SpeechEngine engine, string? whisper = null) => $"{SpeechModels.Parts(engine, whisper ?? whisperModel).Sum(m => m.Size) / 1_000_000} MB";

    /// <summary>
    /// Downloads, checks, unpacks and loads the engine's model. Returns the running install if one is already going for
    /// the same engine. Progress is reported on the caller's IProgress (use Progress&lt;T&gt; on the UI thread).
    /// Cancelling keeps the .part file, so the next start resumes.
    /// </summary>
    public static Task StartInstall(SpeechEngine engine, IProgress<SpeechProgress>? progress, CancellationToken token)
    {
        lock (gate)
        {
            if (running is { IsCompleted: false })
            {
                if (progressNow?.Engine == engine) return running;
                throw new OnyxError("Another speech download is running. Wait for it or cancel it first.");
            }
            cancel?.Dispose();
            cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            error = null;
            var parts = SpeechModels.Parts(engine, whisperModel);
            var ct = cancel.Token;
            running = Task.Run(() => Install(engine, parts, progress, ct), ct);
            return running;
        }
    }

    /// <summary>Stops a running install. What was downloaded stays for the next start.</summary>
    public static void Cancel()
    {
        lock (gate) cancel?.Cancel();
    }

    private static readonly HttpClient Http = MakeHttp();

    private static HttpClient MakeHttp()
    {
        var h = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, AutomaticDecompression = DecompressionMethods.None })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Onyx");
        return h;
    }

    private static void Report(IProgress<SpeechProgress>? progress, SpeechProgress p)
    {
        lock (gate) progressNow = p;
        progress?.Report(p);
        Raise();
    }

    private static bool Gzip(SpeechModel m) => m.Url.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);

    private static async Task Install(SpeechEngine engine, IReadOnlyList<SpeechModel> parts, IProgress<SpeechProgress>? progress, CancellationToken token)
    {
        try
        {
            foreach (var m in parts)
            {
                if (Installed(m)) continue;
                Directory.CreateDirectory(ModelsFolder);
                var download = Path.Combine(ModelsFolder, m.Archive ? m.Id + (Gzip(m) ? ".tar.gz" : ".tar.bz2") : m.Files[0]);
                var part = download + ".part";
                var have = File.Exists(part) ? new FileInfo(part).Length : 0;
                if (!File.Exists(download)) CheckSpace(m, have);
                if (!File.Exists(download) || new FileInfo(download).Length != m.Size)
                    await Download(m, part, progress, token);
                else File.Move(download, part, true);   // A finished archive whose unpack stopped: check it again first.
                await Check(m, part, progress, token);
                File.Move(part, download, true);
                if (m.Archive)
                {
                    Unpack(m, download, progress, token);
                    File.Delete(download);
                }
            }
            lock (gate) broken.Remove(engine);
            if (Warmer is { } warm)
            {
                Report(progress, new SpeechProgress(engine, SpeechStage.Loading, 0));
                await warm(token);
            }
            Report(progress, new SpeechProgress(engine, SpeechStage.Ready, 1));
        }
        catch (OperationCanceledException)
        {
            lock (gate) progressNow = null;
            Raise();
            throw;
        }
        catch (Exception e)
        {
            Native.Log("speech install", e);
            var text = Why(e);
            lock (gate) error = text;
            Report(progress, new SpeechProgress(engine, SpeechStage.Failed, 0));
            throw new OnyxError(text);
        }
    }

    /// <summary>What the owner is told about an install that failed.</summary>
    internal static string Why(Exception e) => e switch
    {
        OnyxError d => d.Message,
        _ when Disk.Full(e) => "The disk is full. Free some space and try again; it goes on where it stopped.",
        HttpRequestException or IOException when e is not FileNotFoundException => "Could not download the speech model. Check the internet connection and try again; it goes on where it stopped.",
        _ => "Could not install the speech model. Try again.",
    };

    private static void CheckSpace(SpeechModel m, long have)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(ModelsFolder));
            if (string.IsNullOrEmpty(root)) return;
            var need = SpeechModels.SpaceNeeded(m) - have;
            if (new DriveInfo(root).AvailableFreeSpace < need)
                throw new OnyxError($"Not enough free disk space for the speech model. It needs about {need / 1_000_000} MB on {root}.");
        }
        catch (OnyxError) { throw; }
        catch (Exception e) { Native.Log("disk space", e); }
    }

    /// <summary>Downloads to the .part file, going on from its end when the server allows it.</summary>
    private static async Task Download(SpeechModel m, string part, IProgress<SpeechProgress>? progress, CancellationToken token)
    {
        var have = SpeechModels.ResumeFrom(File.Exists(part) ? new FileInfo(part).Length : 0, m.Size);
        if (have == m.Size) return;
        using var request = new HttpRequestMessage(HttpMethod.Get, m.Url);
        if (have > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        var next = have == 0
            ? response.StatusCode == HttpStatusCode.OK ? SpeechModels.Next.Restart : SpeechModels.Next.Fail
            : SpeechModels.AfterRange((int)response.StatusCode, have, response.Content.Headers.ContentRange?.From, have, m.Size);
        switch (next)
        {
            case SpeechModels.Next.Complete: return;
            case SpeechModels.Next.Fail: throw new HttpRequestException($"Speech model download answered {(int)response.StatusCode}.");
            case SpeechModels.Next.Restart: have = 0; break;
        }
        await using var output = new FileStream(part, have == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.None, 1 << 20, true);
        await using var input = await response.Content.ReadAsStreamAsync(token);
        var buffer = new byte[1 << 20];
        long got = have, lastShown = -1;
        while (true)
        {
            // A stalled connection fails after a minute instead of hanging; the .part file keeps what came.
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(token);
            stall.CancelAfter(TimeSpan.FromSeconds(60));
            int read;
            try { read = await input.ReadAsync(buffer, stall.Token); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new HttpRequestException("The speech model download stalled."); }
            if (read == 0) break;
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            got += read;
            if (got > m.Size) throw new OnyxError("The speech model download is larger than expected. Try again.");
            if (got - lastShown >= m.Size / 400 || got == m.Size)
            {
                lastShown = got;
                Report(progress, new SpeechProgress(m.Engine, SpeechStage.Downloading, (double)got / m.Size, got, m.Size));
            }
        }
    }

    /// <summary>Size and SHA-256 of the whole file against the pinned values. A bad file is deleted, so the next try starts clean.</summary>
    private static async Task Check(SpeechModel m, string part, IProgress<SpeechProgress>? progress, CancellationToken token)
    {
        Report(progress, new SpeechProgress(m.Engine, SpeechStage.Checking, 0));
        string hex; long size;
        await using (var input = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, true))
        {
            size = input.Length;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 20];
            long done = 0; int read, n = 0;
            while ((read = await input.ReadAsync(buffer, token)) > 0)
            {
                sha.AppendData(buffer, 0, read);
                done += read;
                if (++n % 32 == 0) Report(progress, new SpeechProgress(m.Engine, SpeechStage.Checking, (double)done / Math.Max(1, size)));
            }
            hex = Convert.ToHexString(sha.GetHashAndReset());
        }
        if (SpeechModels.Check(m, size, hex) is { } why)
        {
            File.Delete(part);
            throw new OnyxError(why);
        }
    }

    /// <summary>
    /// Unpacks only the expected files of the archive into a temporary folder, then moves the folder into place and
    /// writes the marker last. .NET reads tar itself; bzip2 comes from SharpCompress.
    /// </summary>
    private static void Unpack(SpeechModel m, string archive, IProgress<SpeechProgress>? progress, CancellationToken token)
    {
        var final = Path.Combine(ModelsFolder, SpeechModels.Home(m));
        var temp = final + ".unpack";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        try
        {
            using (var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            // true: archives made by parallel bzip2 tools are several bzip2 streams in a row.
            using (Stream plain = Gzip(m) ? new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress)
                                          : new BZip2Stream(file, SharpCompress.Compressors.CompressionMode.Decompress, true))
            using (var tar = new TarReader(plain))
            {
                var written = new HashSet<string>();
                var buffer = new byte[1 << 20];
                var shown = -1;
                while (tar.GetNextEntry() is { } entry)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null) continue;
                    if (SpeechModels.Entry(m, entry.Name) is not { } name) continue;
                    using (var output = File.Create(Path.Combine(temp, name)))
                    {
                        int read;
                        while ((read = entry.DataStream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, read);
                            var pct = (int)(100 * file.Position / Math.Max(1, file.Length));
                            if (pct != shown) { shown = pct; Report(progress, new SpeechProgress(m.Engine, SpeechStage.Unpacking, pct / 100.0)); }
                        }
                    }
                    written.Add(name);
                }
                if (m.Files.Any(f => !written.Contains(f))) throw new OnyxError("The speech model archive is missing files. Try again.");
            }
            if (Directory.Exists(final)) Directory.Delete(final, true);
            Directory.Move(temp, final);
            File.WriteAllText(Path.Combine(final, SpeechModels.Marker), m.Sha256);
        }
        catch
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception e) { Native.Log("unpack cleanup", e); }
            throw;
        }
    }

    /// <summary><see cref="RuntimeText"/> for this PC's processor (x64 or arm64).</summary>
    public static string RuntimeMessage =>
        string.Format(RuntimeText, RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64");
}
