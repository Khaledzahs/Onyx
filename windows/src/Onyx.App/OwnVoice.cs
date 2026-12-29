using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Onyx.Core;
using SherpaOnnx;

namespace Onyx.App;

/// <summary>Turns speech into numbers that are alike for the same voice, whatever it says and in any language. All of it stays on this PC.</summary>
internal sealed class VoicePrint : IDisposable
{
    /// <summary>WeSpeaker ResNet34-LM. It is put here by hand, as the human voice is.</summary>
    internal static string Model => Path.Combine(HumanVoice.Tools, "models", "voice-id", "wespeaker_en_voxceleb_resnet34_LM.onnx");
    private readonly SpeakerEmbeddingExtractor of;
    private readonly object gate = new();
    private bool closed;

    public VoicePrint(string model) => of = new(new SpeakerEmbeddingExtractorConfig { Model = model, NumThreads = 2, Provider = "cpu" });

    /// <summary>Of length one, so that the product of two tells how alike they are. Null: too short.</summary>
    public float[]? Of(float[] audio)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            using var sound = of.CreateStream();
            sound.AcceptWaveform(AudioMath.SpeechRate, audio);
            sound.InputFinished();
            return of.IsReady(sound) ? Same.Unit(of.Compute(sound)) : null;
        }
    }

    public void Dispose() { lock (gate) { if (!closed) of.Dispose(); closed = true; } }
}

/// <summary>
/// Only the owner's voice counts, once Onyx has learned it: hands-free, the talk key and dictation all read through here. What was learned are numbers,
/// encrypted for the owner's Windows account; no sound is kept.
/// </summary>
internal sealed class OwnVoice : IDisposable
{
    private static string Kept => Path.Combine(Settings.LocalFolder, "voice", "owner.bin");
    private readonly Settings settings;
    private readonly Lazy<Task<VoicePrint?>> loading;
    private volatile bool broken;

    /// <param name="print">For the checks: the numbers for a sound, without the model.</param>
    public OwnVoice(Settings settings, Func<float[], float[]?>? print = null)
    {
        this.settings = settings; this.print = print;
        loading = new(() => Task.Run(Load));
        Key = Open();
        if (On) _ = loading.Value;
    }
    private readonly Func<float[], float[]?>? print;

    /// <summary>What it learned. Null: nothing yet, and then everybody counts, as before.</summary>
    public VoiceKey? Key { get; private set; }
    /// <summary>It can learn a voice here.</summary>
    public bool Can => print is not null || File.Exists(VoicePrint.Model);
    public bool On => settings.OnlyMe && Key is not null;
    /// <summary>Somebody else could be taken for the owner, so hands-free stays shut. The talk key and typing go on.</summary>
    public string? Trouble => On && (broken || !Can) ? "I can't tell voices apart: the voice model is missing" : null;

    private VoicePrint? Load()
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var made = new VoicePrint(VoicePrint.Model);
            made.Of(new float[AudioMath.SpeechRate]);
            AppLog.Info("own voice", $"ready in {clock.ElapsedMilliseconds} ms");
            return made;
        }
        catch (Exception e) { Native.Log("own voice", e); broken = true; return null; }
    }

    private async Task<Func<float[], float[]?>?> Print() => print ?? (Can && await loading.Value is { } p ? p.Of : null);

    /// <summary>
    /// The words of a sound, if they are the owner's. What somebody else said in between is left out. Both are found out at the same time, so nobody waits longer.
    /// </summary>
    /// <param name="read">The speech engine.</param>
    public async Task<Reading> Read(float[] sound, Func<float[], CancellationToken, Task<Reading>> read, CancellationToken token)
    {
        if (!On || Key is not { } key) return await read(sound, token);
        using var all = CancellationTokenSource.CreateLinkedTokenSource(token);
        var words = read(sound, all.Token);
        _ = words.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        var of = await Print();
        // Without the model nobody is known. Hands-free is shut then (Trouble), and a key is in the hand of whoever sits here.
        (double Seconds, double Like)? found = null;
        var (whose, theirs) = of is null ? (Whose.Unsure, sound) : await Task.Run(() => Same.Judge(sound, AudioMath.SpeechRate, of, key, (seconds, like) => found = (seconds, like)), token);
        if (whose != Whose.Owner && found is { } f) AppLog.Info("own voice", $"not the owner's: {f.Seconds:0.0} s, like {f.Like:0.00} of {key.Limit:0.00}");
        if (Trail.On) Trail.Note("owner check", new { who = whose.ToString().ToLowerInvariant(), like = found?.Like, limit = key.Limit, seconds = found?.Seconds });
        if (!ReferenceEquals(theirs, sound)) { all.Cancel(); words = read(theirs, token); }
        return await words with { Who = whose };
    }

    /// <summary>Learns the voice in this sound. Null when it did, else what went wrong.</summary>
    public async Task<string?> Learn(float[] sound)
    {
        try
        {
            if (await Print() is not { } of) return "The voice model does not work.";
            if (await Task.Run(() => Same.Learn(sound, AudioMath.SpeechRate, of, DateTime.Now)) is not { } key) return "I heard more than one voice, or too much noise. Try again when it is quiet.";
            Directory.CreateDirectory(Path.GetDirectoryName(Kept)!);
            File.WriteAllBytes(Kept + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(key), null, DataProtectionScope.CurrentUser));
            File.Move(Kept + ".tmp", Kept, true);
            Key = key;
            AppLog.Info("own voice", $"learned, limit {key.Limit:0.00}");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("own voice", e); return "I could not keep it on the disk. Try again."; }
    }

    private static VoiceKey? Open()
    {
        try { return File.Exists(Kept) && JsonSerializer.Deserialize<VoiceKey>(ProtectedData.Unprotect(File.ReadAllBytes(Kept), null, DataProtectionScope.CurrentUser)) is { Middle.Length: > 0 } key ? key : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { Native.Log("own voice", e); return null; }
    }

    public void Dispose()
    {
        if (loading.IsValueCreated) loading.Value.ContinueWith(t => t.Result?.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
