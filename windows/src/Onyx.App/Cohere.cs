using System.IO;
using System.Runtime.InteropServices;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// Cohere Transcribe 2 through transcribe.cpp, on the graphics card: the most accurate engine, and the one that
/// understands Arabic. Where it cannot use a graphics card it refuses to load, and another engine takes over.
/// </summary>
internal sealed class CohereEngine : IRecognizer
{
    public const string Failed = "Cohere speech could not start on this PC's graphics card, so another speech engine is used. Restart Onyx to try it again.";
    /// <summary>The same when there is no other engine.</summary>
    public const string Alone = "Cohere speech does not work on this PC's graphics card right now, and no other speech engine is set up. Close what uses the graphics card and try again, or choose Parakeet.";

    private nint session;
    public SpeechEngine Engine => SpeechEngine.Cohere;

    /// <summary>Where the model runs, as the library names it: "CUDA0" or "Vulkan0".</summary>
    public string Backend { get; } = "";

    public CohereEngine()
    {
        try
        {
            TranscribeCpp.Start(Path.GetDirectoryName(SpeechSetup.PathOf(SpeechModels.CohereRuntime, "transcribe.dll"))!);
            session = TranscribeCpp.Open(SpeechSetup.PathOf(SpeechModels.Cohere, SpeechModels.Cohere.Files[0]));
            Backend = TranscribeCpp.BackendOf(session);
            // A 2B model on the processor alone takes seconds for every request.
            if (!Backend.StartsWith("CUDA", StringComparison.OrdinalIgnoreCase) && !Backend.StartsWith("Vulkan", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"no graphics card backend, only \"{Backend}\"");
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            Native.Trim(self);
        }
        catch (Exception e)
        {
            Native.Log("cohere speech", e);
            Dispose();
            throw new OnyxError(Failed);
        }
    }

    public Task<string?> Transcribe(float[] audio, string prompt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (audio.Length == 0) return Task.FromResult<string?>("");
        // The names in prompt are not used: the library takes a vocabulary but ignores it for this model.
        // One native call that cannot stop halfway, as with Parakeet.
        var text = TranscribeCpp.Run(session, audio, SpeechSetup.Language);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(text);
    }

    public void Dispose()
    {
        if (session == 0) return;
        // First, so a session that fails to close is never used or closed again.
        var old = session;
        session = 0;
        TranscribeCpp.Close(old);
    }
}

/// <summary>The few calls of transcribe.cpp's C API (include/transcribe.h, version 0.6.0) that one transcription needs.</summary>
internal static class TranscribeCpp
{
    private const string Lib = "transcribe";
    private const int AbiLoad = 0, AbiRun = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct LoadParams { public ulong Size; public int Backend; public nint Device; public byte NoMmap, MetadataOnly; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RunParams
    {
        public ulong Size; public int Task, Timestamps, Pnc, Itn, Diarize; public nint Language, TargetLanguage; public byte KeepSpecialTags;
        public nint Family; public int SpecKDrafts; public nint Vocabulary; public int NVocabulary; public nint Prompt, Prefix; public int TranscriptStyle;
    }

    [DllImport(Lib)] private static extern nuint transcribe_abi_struct_size(int which);
    [DllImport(Lib)] private static extern nint transcribe_status_string(int status);
    [DllImport(Lib)] private static extern int transcribe_init_backends([MarshalAs(UnmanagedType.LPUTF8Str)] string dir);
    [DllImport(Lib)] private static extern void transcribe_model_load_params_init(ref LoadParams p);
    [DllImport(Lib)] private static extern void transcribe_run_params_init(ref RunParams p);
    [DllImport(Lib)] private static extern int transcribe_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, in LoadParams load, nint sessionParams, out nint session);
    [DllImport(Lib)] private static extern void transcribe_session_free(nint session);
    [DllImport(Lib)] private static extern nint transcribe_get_model(nint session);
    [DllImport(Lib)] private static extern nint transcribe_model_backend(nint model);
    [DllImport(Lib)] private static extern int transcribe_run(nint session, float[] pcm, int samples, in RunParams p);
    [DllImport(Lib)] private static extern nint transcribe_full_text(nint session);

    private static readonly object gate = new();
    private static nint library;
    private static bool started;
    private static string? failure;

    private static string Text(nint p) => Marshal.PtrToStringUTF8(p) ?? "";

    private static void Check(int status, string what)
    {
        if (status != 0) throw new InvalidOperationException($"transcribe.cpp {what}: {Text(transcribe_status_string(status))}");
    }

    /// <summary>
    /// Loads the library from <paramref name="dir"/> and lets it find the graphics card, once for the process.
    /// A missing library can be tried again; a failed search for backends cannot, so that failure stays.
    /// </summary>
    public static void Start(string dir)
    {
        lock (gate)
        {
            if (started) return;
            if (failure is not null) throw new InvalidOperationException(failure);
            if (library == 0)
            {
                // The CUDA part needs NVIDIA's CUDA 12 libraries, which are not in the download. Beside the library or in
                // Ollama's folder they are loaded first, so Windows finds them by name without a change to PATH that every
                // program started from here would inherit. Without them the library uses Vulkan, whose first run is slow.
                var ollama = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "lib", "ollama", "cuda_v12");
                if (new[] { dir, ollama }.FirstOrDefault(d => File.Exists(Path.Combine(d, "cublas64_12.dll"))) is { } cuda)
                    foreach (var name in new[] { "cudart64_12.dll", "cublasLt64_12.dll", "cublas64_12.dll" })
                        if (!NativeLibrary.TryLoad(Path.Combine(cuda, name), out _)) Native.Log("cohere speech", new FileNotFoundException("CUDA library did not load", name));
                var handle = NativeLibrary.Load(Path.Combine(dir, "transcribe.dll"));
                // Only this assembly's "transcribe" import; every other name keeps the normal search.
                NativeLibrary.SetDllImportResolver(typeof(TranscribeCpp).Assembly, (name, _, _) => name == Lib ? handle : 0);
                library = handle;
            }
            try
            {
                if ((int)transcribe_abi_struct_size(AbiLoad) != Marshal.SizeOf<LoadParams>() || (int)transcribe_abi_struct_size(AbiRun) != Marshal.SizeOf<RunParams>())
                    throw new InvalidOperationException("transcribe.cpp is not the version this binding was written for.");
                Check(transcribe_init_backends(dir), "backends");
                started = true;
            }
            catch (Exception e)
            {
                failure = e.Message;
                throw;
            }
        }
    }

    /// <summary>Opens the model on the best backend the PC has.</summary>
    public static nint Open(string model)
    {
        if (!File.Exists(model)) throw new FileNotFoundException("Cohere model missing", model);
        var p = new LoadParams();
        transcribe_model_load_params_init(ref p);
        Check(transcribe_open(model, in p, 0, out var session), "open");
        return session;
    }

    public static string BackendOf(nint session) => Text(transcribe_model_backend(transcribe_get_model(session)));

    /// <summary>16 kHz mono audio in, words out. <paramref name="language"/> is a code such as "en" or "ar"; "auto" lets the model decide. Null: another engine should read it.</summary>
    public static string? Run(nint session, float[] audio, string language)
    {
        var p = new RunParams();
        transcribe_run_params_init(ref p);
        p.Timestamps = 0;
        // The library copies the string before the call returns.
        p.Language = language == "auto" ? 0 : Marshal.StringToCoTaskMemUTF8(language);
        try
        {
            var status = transcribe_run(session, audio, audio.Length, in p);
            if (OfTheSound(status))
            {
                AppLog.Info("speech", $"no words in {audio.Length / AudioMath.SpeechRate} s of sound: {Text(transcribe_status_string(status))}");
                // The other engines know only English, and would make English words of an Arabic request.
                return status == 21 || Text(transcribe_full_text(session)).Any(c => c is >= '\u0620' and <= '\u064A') ? "" : null;
            }
            Check(status, "run");
            return Text(transcribe_full_text(session));
        }
        finally { Marshal.FreeCoTaskMem(p.Language); }
    }

    /// <summary>
    /// The sound was too long (17) or too short (21), or its words did not end (18) or came again and again (19), as with a song or a laugh.
    /// The library is all right then, and what it wrote is not what anybody said.
    /// </summary>
    internal static bool OfTheSound(int status) => status is 17 or 18 or 19 or 21;

    public static void Close(nint session) => transcribe_session_free(session);
}
