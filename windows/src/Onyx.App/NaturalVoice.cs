using System.Diagnostics;
using System.IO;
using Onyx.Core;
using SherpaOnnx;

namespace Onyx.App;

/// <summary>
/// A smooth British voice, "Emma" of Kokoro (Apache 2.0), through the same library that reads the owner's speech. The words stay on this PC.
/// Its files are put into <see cref="Folder"/> by hand. Without them, and until they are read, a voice of Windows speaks.
/// </summary>
internal sealed class NaturalVoice : IDisposable
{
    /// <summary>"Lewis", a British man like her, lies in the same files.</summary>
    private const int Emma = 7, Lewis = 10, Threads = 4;
    private static readonly string[] Files = { "model.onnx", "voices.bin", "tokens.txt", "lexicon-gb-en.txt" };
    public static string Folder => Path.Combine(SpeechSetup.ModelsFolder, "kokoro-en-v0_19");

    private readonly Task<(OfflineTts Voice, Pronounce Words)?> loading;
    private readonly object gate = new();
    private bool closed;

    public NaturalVoice(string folder) => loading = Task.Run(() => Load(folder));

    /// <summary>It can speak now.</summary>
    public bool Ready => loading is { IsCompletedSuccessfully: true, Result: not null };
    /// <summary>Ends when it can speak, or when it is clear that it can not.</summary>
    public Task Loaded => loading;

    private static (OfflineTts, Pronounce)? Load(string folder)
    {
        string At(string file) => Path.Combine(folder, file);
        if (Files.FirstOrDefault(f => !File.Exists(At(f))) is { } missing) { AppLog.Info("voice", $"no natural voice: {missing} is not there"); return null; }
        try
        {
            var clock = Stopwatch.StartNew();
            var config = new OfflineTtsConfig();
            (config.Model.Kokoro.Model, config.Model.Kokoro.Voices, config.Model.Kokoro.Tokens) = (At("model.onnx"), At("voices.bin"), At("tokens.txt"));
            (config.Model.NumThreads, config.Model.Provider) = (Threads, "cpu");
            var (voice, words) = (new OfflineTts(config), Pronounce.Load(At("lexicon-gb-en.txt")));
            // The first one takes longer than those after it.
            Speak(voice, "ɹˈɛdi.", Emma);
            AppLog.Info("voice", $"natural voice ready in {clock.ElapsedMilliseconds} ms");
            return (voice, words);
        }
        catch (Exception e) { Native.Log("natural voice", e); return null; }
    }

    /// <summary>The text in sentences, as sounds. Each is short enough that the first is heard at once. Empty: it can not say this.</summary>
    public IReadOnlyList<string> Sentences(string text) => Ready ? loading.Result!.Value.Words.Sentences(text) : Array.Empty<string>();

    /// <summary>One of <see cref="Sentences"/> as a WAV with 16 bits and one channel, in memory that does not move.</summary>
    /// <param name="man">Lewis says it.</param>
    public byte[] Make(string sounds, bool man = false) => Make(sounds, man ? Lewis : Emma);
    /// <param name="who">Any of the eleven voices in the files, for the bench that tells voices apart.</param>
    internal byte[] Make(string sounds, int who)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            var voice = loading.Result!.Value.Voice;
            return Wav(Speak(voice, sounds, who), voice.SampleRate);
        }
    }

    private static float[] Speak(OfflineTts voice, string sounds, int who)
    {
        var how = new OfflineTtsGenerationConfig { Sid = who, PhonemeCodepoints = new[] { sounds.EnumerateRunes().Select(r => r.Value).ToArray() } };
        var made = voice.GenerateWithConfig("", how, static (_, _, _, _) => 1);
        try { return Cut(made.Samples, voice.SampleRate); } finally { made.Dispose(); }
    }

    /// <summary>Without the silence that the model leaves before and after the words, so that it is heard sooner.</summary>
    private static float[] Cut(float[] samples, int rate)
    {
        const float Silent = 0.01f;
        var (from, to) = (Array.FindIndex(samples, s => Math.Abs(s) > Silent), Array.FindLastIndex(samples, s => Math.Abs(s) > Silent));
        return from < 0 ? samples : samples[Math.Max(0, from - rate / 50)..Math.Min(samples.Length, to + rate / 10)];
    }

    internal static byte[] Wav(float[] samples, int rate)
    {
        var size = samples.Length * 2;
        var wav = GC.AllocateUninitializedArray<byte>(44 + size, pinned: true);
        using var to = new BinaryWriter(new MemoryStream(wav));
        to.Write("RIFF"u8); to.Write(36 + size); to.Write("WAVEfmt "u8); to.Write(16); to.Write((short)1); to.Write((short)1);
        to.Write(rate); to.Write(rate * 2); to.Write((short)2); to.Write((short)16); to.Write("data"u8); to.Write(size);
        foreach (var s in samples) to.Write((short)(Math.Clamp(s, -1f, 1f) * short.MaxValue));
        return wav;
    }

    public void Dispose()
    {
        lock (gate) closed = true;
        // It may still be read: then it goes as soon as that is done.
        loading.ContinueWith(t => t.Result?.Voice.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
