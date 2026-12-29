using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text.Json;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>Made-up names and everyday sentences, said by the Windows voices into memory and read by the real speech engine (--bench --names): what stands there before and after <see cref="Misheard"/>.</summary>
internal static class EarBench
{
    private static readonly string[] Opens = { "open the page of {0}", "find the pictures of {0} from last week", "show me the list for {0} please" }, Tells = { "tell {0} that I am running late" };

    private sealed record Row(string Voice, string Said, string? Name, string Read, string Now, string Hints);

    public static async Task Run(Report r, string outDir, SpeechEngine engine)
    {
        var known = new Known();
        foreach (var n in EarChecks.Names) known.Add(n);
        var ear = new Misheard(known, EarChecks.Apps, Spelling.Ordinary);
        // Capitals inside are how it is written, and no voice says them.
        var names = EarChecks.Names.Where(n => n is not ("BurntPeanut" or "Omar")).ToList();
        var plain = EarSentences.All.Where(s => s.Text.All(c => c < 128)).Where((_, i) => i % 3 == 0).Select(s => s.Text).ToList();
        using var synth = new SpeechSynthesizer();
        float[] Say(string voice, string text)
        {
            synth.SelectVoice(voice);
            using var stream = new MemoryStream();
            synth.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(AudioMath.SpeechRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(text);
            synth.SetOutputToNull();
            var bytes = stream.ToArray();
            return Enumerable.Range(0, bytes.Length / 2).Select(i => BitConverter.ToInt16(bytes, i * 2) / 32768f).ToArray();
        }
        var voices = synth.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase)).Select(v => v.VoiceInfo.Name).ToList();
        using var recognizer = Recognizers.Load(engine, SpeechSetup.WhisperModel);
        await recognizer.Transcribe(new float[AudioMath.SpeechRate], "", default);
        var rows = new List<Row>();
        foreach (var voice in voices)
            foreach (var (said, name) in names.SelectMany(n => Opens.Concat(Tells).Select(f => (string.Format(f, n), (string?)n))).Concat(plain.Select(p => (p, (string?)null))))
            {
                var read = Speech.Clean(await recognizer.Transcribe(Say(voice, said), "", default));
                rows.Add(new(voice, said, name, read, ear.Repair(read, out _), string.Join("; ", Sees.Near(read, known.Names, Array.Empty<string>()))));
            }
        File.WriteAllText(Path.Combine(outDir, "names.json"), JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        static bool Has(string text, string name) => (" " + Router.Key(text) + " ").Contains(" " + Router.Key(name) + " ", StringComparison.Ordinal);
        foreach (var (what, of) in new[] { ("a page of theirs", rows.Where(x => x.Name is not null && !x.Said.StartsWith("tell", StringComparison.Ordinal))), ("a message to them", rows.Where(x => x.Said.StartsWith("tell", StringComparison.Ordinal) && x.Name is not null)) })
        {
            var all = of.ToList();
            bool Other(Row x) => names.Any(n => n != x.Name && Has(x.Now, n) && !Has(x.Read, n));
            r.Note($"{engine}, {what}, {all.Count} takes of {names.Count} names: right as read {all.Count(x => Has(x.Read, x.Name!))}, right after {all.Count(x => Has(x.Now, x.Name!))}, another name put in {all.Count(Other)}; of the rest the AI is told the name {all.Count(x => !Has(x.Now, x.Name!) && x.Hints.Contains($"\"{x.Name}\""))}");
            if (all.Exists(Other)) r.Fail("names", 0, string.Join("; ", all.Where(Other).Select(x => $"{x.Said}: {x.Now}")));
        }
        var everyday = rows.Where(x => x.Name is null).ToList();
        var changed = everyday.Where(x => x.Now != x.Read).ToList();
        r.Note($"{engine}, {everyday.Count} everyday sentences: {changed.Count} changed. " + string.Join("; ", changed.Select(x => $"{x.Said}: {x.Read} -> {x.Now}")));
        r.Pass("names", 0, $"{rows.Count} takes, {voices.Count} voices");
    }
}
