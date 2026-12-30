using System.IO;
using Onyx.Core;

namespace Onyx.App;

// =====================================================================================================================
// Speech on Windows: public API for Program and the settings window (wire these after the merge).
//
// Engines: NVIDIA Parakeet TDT 0.6B v2 (sherpa-onnx, the default) and Whisper (whisper.net, the fallback). The
// transcription uses SpeechSetup.Status.Active: the preferred engine when installed, else the other one when installed.
//
// Setup (static, any thread; events come on worker threads):
//   SpeechSetup.Status                     -> SpeechStatus snapshot: Preferred, Active (null = nothing installed, Ready
//                                             false), ParakeetInstalled, WhisperInstalled, WhisperModel, Installing
//                                             (SpeechProgress or null), Error (text for the owner or null).
//   SpeechSetup.Changed                    -> event, raised on worker threads; marshal to the UI thread.
//   SpeechSetup.StartInstall(engine, progress, ct) -> Task. Downloads (resumes), checks SHA-256, unpacks, loads.
//                                             Throws OnyxError with owner-facing text; OperationCanceledException on cancel.
//                                             Call it from the settings window only, never from the talk key.
//   SpeechSetup.Cancel()                   -> stops a running install; the .part file stays for resume.
//   SpeechSetup.Preferred                  -> SpeechEngine.Parakeet (default) or SpeechEngine.Whisper. Persist it in
//                                             Settings and set it at start.
//   SpeechSetup.WhisperModel               -> "base.en" or "small.en" (Settings.Speech).
//   SpeechSetup.SizeText(engine)           -> "482 MB" style text for the download button.
//
// Per instance (Program owns one Speech):
//   new Speech()                           -> also loads the active engine in the background and runs a second of
//                                             silence through it (warm-up), so the first request is fast.
//   speech.Vocabulary                      -> the owner's words, then app names (Hints.List). Only Whisper uses them, as its
//                                             prompt. Parakeet takes none, and the library that runs Cohere ignores them.
//   speech.Read(audio, whisperModel, ct)   -> the words of a request; Transcribe gives only the text. Both throw OnyxError("Speech is
//                                             not set up yet...") when no engine is installed, and OnyxError(SpeechSetup.RuntimeMessage)
//                                             when the native library cannot load (Visual C++ Redistributable link).
// =====================================================================================================================

/// <summary>What was heard.</summary>
/// <param name="Other">A second engine's reading of the same audio, when it differs. The AI gets both.</param>
/// <param name="Lost">There was speech, but no word that means anything came out, so the owner should say it again.</param>
/// <param name="Who">Whose voice it is. Null: Onyx has not learned the owner's yet, so nobody asked.</param>
/// <param name="Alike">How alike it was, for the log. Null: nobody asked, or there was too little to compare.</param>
internal sealed record Reading(string Text, string? Other = null, bool Lost = false, Whose? Who = null, string? Alike = null)
{
    /// <summary>Why it was left alone for its voice, for the log. Once for each request, for one is read up to three times.</summary>
    public string NotOwner => (Who == Whose.Unsure ? "too short to know" : "not like the owner's") + (Alike is null ? "" : ", " + Alike);
}

/// <summary>Turns sound into text on this PC (Parakeet, or Whisper as fallback).</summary>
internal sealed class Speech : IDisposable
{
    private readonly SemaphoreSlim busy = new(1, 1), nextBusy = new(1, 1);
    private readonly Func<SpeechEngine, string, IRecognizer> load;
    private IRecognizer? recognizer;
    /// <summary>Reads what <see cref="recognizer"/> cannot. Held by <see cref="nextBusy"/>.</summary>
    private IRecognizer? next;
    private int nexts;
    private string? loadedKey;
    /// <summary>How many readings in a row the loaded engine failed.</summary>
    private int failures;
    private volatile bool disposed;

    /// <summary>Names to expect, the most important first. Only Whisper listens to them.</summary>
    public IReadOnlyList<string> Vocabulary { get; set; } = Array.Empty<string>();

    /// <param name="load">Another way to load an engine, for the checks.</param>
    public Speech(Func<SpeechEngine, string, IRecognizer>? load = null)
    {
        this.load = load ?? Recognizers.Load;
        SpeechSetup.Warmer = WarmUp;
        SpeechSetup.Changed += OnChanged;
        if (SpeechSetup.Status.Ready) _ = Quiet(WarmUp(CancellationToken.None));
    }

    /// <summary>The preferred engine or the Whisper model changed: load the new active engine ahead of use.</summary>
    private void OnChanged()
    {
        if (disposed || SpeechSetup.Status is not { Active: { } engine } s || s.Installing is not null) return;
        if (loadedKey != Key(engine)) _ = Quiet(WarmUp(CancellationToken.None));
    }

    private static async Task Quiet(Task t)
    {
        try { await t; } catch (Exception e) { Native.Log("speech warm-up", e); }
    }

    private static string Key(SpeechEngine e) => e == SpeechEngine.Whisper ? "whisper:" + SpeechSetup.WhisperModel : e.ToString();

    /// <summary>
    /// The words, on a worker thread. The engine stays loaded between requests. Cancelling stops the wait at once;
    /// a decode already inside the native engine finishes in the background and its words are dropped.
    /// </summary>
    /// <param name="model">The Whisper model ("base.en" or "small.en") for the fallback.</param>
    /// <param name="key">The owner held the talk key, so there are words in it: when the active engine finds none, the one after it reads the sound.</param>
    public async Task<string> Transcribe(float[] audio, string model, CancellationToken token, bool key = false)
    {
        SpeechSetup.WhisperModel = model;
        var prompt = SpeechModels.Prompt(Vocabulary);
        var work = Task.Run(async () =>
        {
            await busy.WaitAsync(token);
            try
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var r = Loaded();
                    try
                    {
                        var text = await r.Transcribe(audio, prompt, token);
                        failures = 0;
                        SpeechSetup.Works(r.Engine);
                        if (text is not null) return Clean(text);
                        break;
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        // A graphics card that reset (sleep, a new driver) leaves a dead engine. It is loaded anew at once and reads the same sound: the owner said it already.
                        Native.Log("speech run", e);
                        recognizer = null; loadedKey = null;
                        try { r.Dispose(); } catch (Exception x) { Native.Log("speech free", x); }
                        if (++failures < 2 && !SpeechSetup.Suspect(r.Engine)) continue;
                        // Loading it for every sentence would keep a full card busy for nothing. The next engine reads this sound, so it is not lost.
                        failures = 0;
                        SpeechSetup.MarkBroken(r.Engine, r.Engine == SpeechEngine.Cohere ? CohereEngine.Failed : "The speech model stopped working. Try again, or restart the app.");
                    }
                }
            }
            finally { busy.Release(); }
            // Hands-free hears laughs and hums as well, and of those the next engine makes whole sentences nobody said (19 of 21).
            return key ? await Next(audio, prompt, token) : "";
        }, token);
        _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return await work.WaitAsync(token);
    }

    /// <summary>One sound that the active engine cannot read, from the engine after it. Nothing waits for this but the sound itself.</summary>
    private async Task<string> Next(float[] audio, string prompt, CancellationToken token)
    {
        await nextBusy.WaitAsync(token);
        try
        {
            var status = SpeechSetup.Status;
            if (disposed || new SpeechEngine?[] { SpeechEngine.Parakeet, SpeechEngine.Whisper }.FirstOrDefault(e => e != status.Active && status.Installed(e!.Value)) is not { } engine) return "";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            next ??= load(engine, SpeechSetup.WhisperModel);
            token.ThrowIfCancellationRequested();
            var text = Unlooped(Clean(await next.Transcribe(audio, prompt, token) ?? ""));
            AppLog.Info("speech", $"{next.Engine} read it in {clock.ElapsedMilliseconds} ms: {text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} words");
            return text;
        }
        catch (Exception e) when (e is not OperationCanceledException) { Native.Log("speech next", e); return ""; }
        finally { var mine = ++nexts; nextBusy.Release(); _ = Free(mine); }
    }

    /// <summary>It is rarely needed and takes 700 to 1000 MB, so it goes after a while without use. Loading it again takes two seconds.</summary>
    private async Task Free(int mine)
    {
        await Task.Delay(NextKeep);
        await nextBusy.WaitAsync();
        try { if (mine == nexts) { next?.Dispose(); next = null; } }
        finally { nextBusy.Release(); }
    }
    internal static TimeSpan NextKeep { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The text without words that come ten times or more in a row: a laugh or a song, the usual reason why an engine finds no end.
    /// A phone number has fewer equal digits.
    /// </summary>
    private static string Unlooped(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"(?<!\w)(\w+(?:\W+\w+){0,3}?)(?:\W+\1(?!\w)){9,}\W*", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();

    /// <summary>The words of a request, for the talk key and for hands-free.</summary>
    // shortcut: one engine reads it, so Other is never set; a second reading costs too much time in every request.
    public async Task<Reading> Read(float[] audio, string model, CancellationToken token, bool key = false)
    {
        var text = await Transcribe(audio, model, token, key);
        return new(text, Lost: Hints.Lost(text, audio));
    }

    /// <summary>Loads the active engine and runs one second of silence through it, so the first request does not pay for it.</summary>
    public async Task WarmUp(CancellationToken token)
    {
        await Task.Run(async () =>
        {
            await busy.WaitAsync(token);
            try
            {
                if (disposed || !SpeechSetup.Status.Ready) return;
                var r = Loaded();
                await r.Transcribe(new float[AudioMath.SpeechRate], "", token);
            }
            finally { busy.Release(); }
        }, token);
    }

    /// <summary>The active engine, loaded. Holds <see cref="busy"/>. A model that will not load is marked broken, and the next engine is tried.</summary>
    private IRecognizer Loaded()
    {
        for (int tries = 0; tries < 3; tries++)
        {
            var status = SpeechSetup.Status;
            // With no engine left, the reason the last one failed says more than "not set up".
            var engine = status.Active ?? throw new OnyxError(status.Error ?? "Speech is not set up yet. Open Onyx and set up Parakeet speech.");
            var key = Key(engine);
            if (recognizer is not null && loadedKey == key) return recognizer;
            recognizer?.Dispose();
            recognizer = null; loadedKey = null;
            try
            {
                recognizer = load(engine, SpeechSetup.WhisperModel);
                loadedKey = key;
                return recognizer;
            }
            catch (OnyxError e) when (engine != SpeechEngine.Cohere)
            {
                // The native runtime is missing: the other processor engine would fail the same way.
                SpeechSetup.MarkBroken(engine, e.Message, lasting: true);
                throw;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Cohere comes here too: it needs a graphics card the other engines do not, so they are still worth trying.
                Native.Log("speech load", e);
                SpeechSetup.MarkBroken(engine, (e as OnyxError)?.Message ?? "The speech model could not load. Download it again in Onyx settings.");
            }
        }
        throw new OnyxError("The speech model could not load. Download it again in Onyx settings.");
    }

    /// <summary>Whisper marks silence and noise in brackets, such as [BLANK_AUDIO] or (wind blowing). Those are not words.</summary>
    public static string Clean(string text)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(text, @"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*", " ");
        return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
    }

    public void Dispose()
    {
        disposed = true;
        SpeechSetup.Changed -= OnChanged;
        if (SpeechSetup.Warmer == WarmUp) SpeechSetup.Warmer = null;
        // A decode may still run; free the engine only when it is done.
        if (busy.Wait(2000)) { recognizer?.Dispose(); recognizer = null; busy.Release(); }
        if (nextBusy.Wait(2000)) { next?.Dispose(); next = null; nextBusy.Release(); }
    }
}
