using System.Diagnostics;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// The installed speech engines side by side (--bench): the same spoken commands through each, with the word errors and
/// the time per request. The commands are spoken by the Windows voices, clean and made harder, so this ranks engines on
/// one PC; it does not say how well either hears a real person. Nothing is typed, clicked or downloaded.
/// Three more tables answer what hands-free depends on: how much is lost when the audio ends soon after the last word, how long
/// the first request takes after a pause, and whether names come out right with and without <see cref="Hints"/>.
/// </summary>
internal static class Bench
{
    private static readonly string[] Sentences =
    {
        "Open Notepad and type hello world.",
        "Search YouTube for the Fibonacci sequence explained.",
        "Open Chrome and go to my Gmail inbox.",
        "Scroll down and click the third result.",
        "Send an email to Sarah about the quarterly budget review.",
        "Set a timer for forty five minutes.",
        "Open Visual Studio Code and create a new file.",
        "Close this tab and switch to the previous window.",
        "Find all PDF files in the Downloads folder.",
        "Open Excel and sum column B from row two to row ninety.",
        "Turn the volume down to twenty percent.",
        "Play the next song on Spotify.",
        "Open Settings and turn on Bluetooth.",
        "Rename this file to March invoice.",
        "Take a screenshot and save it to the desktop.",
        "Reply to the last message with thanks, I will call you tomorrow.",
        "Open PowerShell and run git status.",
        "Zoom in to one hundred and fifty percent.",
        "Search Wikipedia for photosynthesis.",
        "Copy the second paragraph and paste it into Word.",
        "Open the calculator and multiply three hundred by seventeen.",
        "Uninstall the app called OBS Studio.",
        "Schedule a meeting with Doctor Ahmed on Thursday at three thirty.",
        "Mute the microphone in Microsoft Teams.",
    };

    /// <summary>Names and what the owner may say with them. Each name is one mark.</summary>
    private static readonly (string Text, string[] Names)[] Named =
    {
        ("Send Maiz a message on Discord.", new[] { "Maiz", "Discord" }),
        ("Open Notion and find the notes from Yousef.", new[] { "Notion", "Yousef" }),
        ("Reply to Noura that I am on my way.", new[] { "Noura" }),
        ("Open Figma and share the file with Omar.", new[] { "Figma", "Omar" }),
        ("Open Obsidian.", new[] { "Obsidian" }),
        ("Export the video in CapCut.", new[] { "CapCut" }),
        ("Tell Sara the Valorant match starts at nine.", new[] { "Sara", "Valorant" }),
        ("Open Onyx settings.", new[] { "Onyx" }),
    };

    /// <summary>What matters for starting early, besides <see cref="Sentences"/>: apps with more words after them, changes of mind and whole quick commands.</summary>
    private static readonly string[] Starts =
    {
        "Open Discord and tell Maiz I will be ten minutes late.",
        "Open Steam and check the downloads.",
        "Open Notepad, no, open Word.",
        "Open Visual Studio and open my last project.",
        "Open Microsoft Edge then search for flights to Cairo.",
        "Open the file explorer and find my invoices.",
        "Do not open Steam, open Discord.",
        "Scroll down.",
        "Next tab.",
        "Mute.",
    };

    /// <summary>The apps that count as installed when <see cref="Starts"/> are scored: made up, with the longer names that a short one can grow into.</summary>
    private static readonly string[] Apps =
    {
        "Discord", "Steam", "SteamVR", "Notepad", "Notepad++", "Word", "WordPad", "Excel", "Chrome", "Chrome Remote Desktop", "Visual Studio", "Visual Studio Code", "Visual Studio Installer",
        "Microsoft Edge", "File Explorer", "Settings", "Calculator", "PowerShell", "PowerShell ISE", "Spotify", "OBS Studio", "Microsoft Teams", "Outlook", "Find", "Find My Device",
    };

    /// <summary>The quiet after the last word that hands-free waits for: at the first it reads early, at the second it is sure.</summary>
    private const double Early = Listener.FirstAt, Sure = Listener.SecondAt;

    /// <param name="End">The sample of the last sound of the voice.</param>
    private sealed record Clip(string Condition, string Voice, string Text, float[] Audio, int End);

    private static async Task<(string Text, double Ms)> Read(IRecognizer recognizer, float[] audio, string prompt = "")
    {
        var clock = Stopwatch.StartNew();
        return (Speech.Clean(await recognizer.Transcribe(audio, prompt, default)), clock.Elapsed.TotalMilliseconds);
    }

    public static async Task Run(Report r, string outDir)
    {
        var engines = new[] { SpeechEngine.Parakeet, SpeechEngine.Whisper, SpeechEngine.Cohere }.Where(e => SpeechSetup.Installed(e)).ToList();
        if (engines.Count < 2) { r.Skip("bench", "needs two installed speech engines in " + SpeechSetup.ModelsFolder); return; }
        var clock = Stopwatch.StartNew();
        var (clips, named) = Clips(Sentences);
        var conditions = clips.Select(c => c.Condition).Distinct().ToList();
        r.Note($"{clips.Count} spoken commands made in {clock.ElapsedMilliseconds} ms: {Sentences.Length} sentences, voices {string.Join(" and ", clips.Select(c => c.Voice).Distinct())}");

        var heard = new Dictionary<SpeechEngine, List<(string Text, double Ms)>>();
        var md = new StringBuilder("# Speech engines side by side\n\n");
        var more = new StringBuilder();
        void Row(string row) { more.AppendLine(row); r.Note(row); }
        foreach (var engine in engines)
        {
            clock.Restart();
            using var recognizer = Recognizers.Load(engine, SpeechSetup.WhisperModel);
            var loadMs = clock.ElapsedMilliseconds;
            await recognizer.Transcribe(new float[AudioMath.SpeechRate], "", default);   // the app's warm-up
            var list = new List<(string Text, double Ms)>();
            foreach (var c in clips)
            {
                list.Add(await Read(recognizer, c.Audio));
            }
            heard[engine] = list;

            more.AppendLine($"\n## {engine}: names\n\n| Hints | Names right |\n|---|---|");
            var hints = SpeechModels.Prompt(Hints.List(new[] { "Maiz", "Yousef", "Noura", "Omar", "Sara", "Onyx" }, new[] { "Discord", "Notion", "Figma", "Obsidian", "CapCut", "Valorant", "Google Chrome", "Spotify", "Notepad", "Outlook" }));
            foreach (var (title, prompt) in new[] { ("without", ""), ("with", hints) })
            {
                int right = 0, all = 0;
                foreach (var (text, names, audio) in named)
                {
                    var got = (await Read(recognizer, audio, prompt)).Text;
                    right += names.Count(n => Holds(got, n)); all += names.Length;
                }
                Row($"| {title} | {right} of {all} |");
            }

            // shortcut: no cuts and no cold read for Whisper, the slow fallback; add them if hands-free ever runs on it.
            if (engine == SpeechEngine.Whisper) continue;
            more.AppendLine($"\n## {engine}: the audio ends soon after the last word\n\n| Speech | Commands exactly right, whole | cut at {Sure:0.00} s | Reading at {Early:0.00} s is the same text, commas too |\n|---|---|---|---|");
            var cut = new List<(string Early, string Sure)>();
            foreach (var c in clips) cut.Add(((await Read(recognizer, Cut(c.Audio, c.End, Early))).Text, (await Read(recognizer, Cut(c.Audio, c.End, Sure))).Text));
            foreach (var condition in conditions.Append("all"))
            {
                var at = Enumerable.Range(0, clips.Count).Where(i => condition == "all" || clips[i].Condition == condition).ToList();
                int Right(Func<int, string> text) => at.Count(i => Distance(Words(clips[i].Text), Words(text(i))) == 0);
                Row($"| {condition} | {Right(i => list[i].Text)} of {at.Count} | {Right(i => cut[i].Sure)} of {at.Count} | {at.Count(i => cut[i].Early == cut[i].Sure)} of {at.Count} |");
            }

            var cold = new List<double>();
            for (int i = 0; i < 3; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(60));
                cold.Add((await Read(recognizer, clips[0].Audio)).Ms);
            }
            var warm = (await Read(recognizer, clips[0].Audio)).Ms;
            more.AppendLine();
            Row($"{engine}, the same command after 60 s without work: {string.Join(", ", cold.Select(ms => $"{ms:0}"))} ms; right after that: {warm:0} ms");
            using var me = Process.GetCurrentProcess();
            var line = $"{engine}: loaded in {loadMs} ms {(recognizer is CohereEngine cohere ? "on " + cohere.Backend : "on the processor")}, process memory {me.WorkingSet64 / 1_000_000} MB while loaded";
            r.Note(line); md.AppendLine("- " + line);
        }

        md.AppendLine("\n| Speech | Engine | Word errors | Letter errors | Commands exactly right | Median ms | Slowest 5% ms |\n|---|---|---|---|---|---|---|");
        foreach (var condition in conditions.Append("all"))
            foreach (var engine in engines)
            {
                int words = 0, wordErrors = 0, letters = 0, letterErrors = 0, exact = 0, n = 0;
                var times = new List<double>();
                for (int i = 0; i < clips.Count; i++)
                {
                    if (condition != "all" && clips[i].Condition != condition) continue;
                    var want = Words(clips[i].Text); var got = Words(heard[engine][i].Text);
                    var e = Distance(want, got);
                    words += want.Count; wordErrors += e; exact += e == 0 ? 1 : 0; n++;
                    var a = string.Concat(want); var b = string.Concat(got);
                    letters += a.Length; letterErrors += Distance(a.ToCharArray(), b.ToCharArray());
                    times.Add(heard[engine][i].Ms);
                }
                times.Sort();
                var row = $"| {condition} | {engine} | {100.0 * wordErrors / words:0.0}% ({wordErrors} of {words}) | {100.0 * letterErrors / letters:0.0}% | {exact} of {n} | {times[times.Count / 2]:0} | {times[(int)(times.Count * 0.95)]:0} |";
                md.AppendLine(row); r.Note(row);
            }

        md.Append(more);
        md.AppendLine("\n## Every command an engine got wrong\n");
        for (int i = 0; i < clips.Count; i++)
        {
            var want = Words(clips[i].Text);
            if (engines.All(e => Distance(want, Words(heard[e][i].Text)) == 0)) continue;
            md.AppendLine($"- **{clips[i].Condition}, {clips[i].Voice}:** {clips[i].Text}");
            foreach (var e in engines) md.AppendLine($"  - {e}{(Distance(want, Words(heard[e][i].Text)) == 0 ? " (right)" : "")}: {heard[e][i].Text}");
        }
        var file = Path.Combine(outDir, "bench.md");
        File.WriteAllText(file, md.ToString());
        r.Pass("bench", 0, $"{clips.Count} commands through {string.Join(", ", engines)}; the table and every miss are in {file}");
        await StartEarly(r, outDir);
    }

    // ---- starting early -----------------------------------------------------------------------------

    private sealed record Heard(double At, string Text, double Ms);
    /// <summary>One clip as hands-free reads it.</summary>
    /// <param name="Length">Seconds from the first sound of the voice to the last.</param>
    /// <param name="Partials">Every half second while the voice speaks. <see cref="Heard.At"/> counts from its first sound.</param>
    private sealed record Along(string Condition, string Voice, string Text, double Length, Heard Whole, Heard First, Heard Second, List<Heard> Partials);

    /// <summary>
    /// What may start before a sentence is over: the readings at the two quiet moments and in the middle of the speech, against the final
    /// words. On the speech engine the app uses by default. The readings are kept, so another rule can be scored without the graphics card.
    /// </summary>
    public static async Task StartEarly(Report r, string outDir)
    {
        var file = Path.Combine(outDir, "readings.json");
        if (!File.Exists(file)) File.WriteAllText(file, JsonSerializer.Serialize(await Listen(r)));
        var all = JsonSerializer.Deserialize<List<Along>>(File.ReadAllText(file))!;
        var md = new StringBuilder("# Before the sentence is over\n");
        void Row(string row) { md.AppendLine(row); r.Note(row); }
        string Of(int n, int all) => $"{n} of {all} ({100.0 * n / Math.Max(1, all):0.0}%)";
        // The same clips as --bench, so the totals can be compared.
        var (standard, extra) = (all.Where(a => Sentences.Contains(a.Text)).ToList(), all.Where(a => Starts.Contains(a.Text)).ToList());

        Row($"\n## The two quiet moments\n\n| Speech | Commands exactly right, whole | cut at {Sure:0.00} s | cut at {Early:0.00} s | {Early:0.00} s reads the same as {Sure:0.00} s, commas too | {Early:0.00} s as the whole clip | {Sure:0.00} s as the whole clip |\n|---|---|---|---|---|---|---|");
        foreach (var (name, some) in standard.GroupBy(a => a.Condition).Select(g => (g.Key, g.ToList())).Append(("all", standard)).Append(("the ten extra sentences", extra)))
        {
            string Right(Func<Along, Heard> read) => Of(some.Count(a => Distance(Words(a.Text), Words(read(a).Text)) == 0), some.Count);
            string Same(Func<Along, Heard> one, Func<Along, Heard> two) => Of(some.Count(a => Guess.Same(one(a).Text, two(a).Text)), some.Count);
            Row($"| {name} | {Right(a => a.Whole)} | {Right(a => a.Second)} | {Right(a => a.First)} | {Same(a => a.First, a => a.Second)} | {Same(a => a.First, a => a.Whole)} | {Same(a => a.Second, a => a.Whole)} |");
        }

        Row("\n## Readings while the voice still speaks\n\n| What was read from them | Clips where it was | of these wrong |\n|---|---|---|");
        // The app a sentence really opens first, by its script. None after "Do not", and none when the owner takes it back.
        string? Named(string text) => Regex.Match(text, @"^Open (?:the )?([\w ]+?),? (?:and|then) ") is { Success: true } m ? Router.Key(m.Groups[1].Value) : null;
        var known = Apps.Select(Router.Key).ToHashSet();
        var wrong = new List<string>();
        void Opens(string title, Func<string, string?> rule)
        {
            var ahead = new List<double>(); int bad = 0, could = all.Count(a => Named(a.Text) is { } n && known.Contains(n));
            foreach (var a in all)
            {
                if (a.Partials.Select(p => (App: rule(p.Text) is { } n && known.Contains(Router.Key(n)) ? Router.Key(n) : null, p)).FirstOrDefault(x => x.App is not null) is not { App: { } app, p: var at }) continue;
                ahead.Add(a.Length - at.At - at.Ms / 1000);
                if (app != Named(a.Text)) { bad++; wrong.Add($"{title}: \"{at.Text}\" opens {app}; it was \"{a.Text}\" ({a.Condition}, {a.Voice})"); }
            }
            ahead.Sort();
            Row($"| {title} | {ahead.Count} (of {could} that name one of the apps), {(ahead.Count == 0 ? 0 : ahead[ahead.Count / 2]):0.0} s before the last word ends (median) | {Of(bad, ahead.Count)} |");
        }
        Opens("an app name, whether or not more words follow", t => Live.Opens(t).FirstOrDefault()?.Name);
        Opens("an app name with any word after it", t => Live.Opens(t).FirstOrDefault() is { Closed: true } lead ? lead.Name : null);
        Opens("an app name by the rule of the app (Guess.App)", t => Guess.App(t, Apps));
        void Quicks(string title, Func<Along, IEnumerable<Heard>> reads)
        {
            var quick = new Quick { Apps = Apps };
            var read = all.Select(a => (a, Hit: reads(a).FirstOrDefault(p => quick.Is(p.Text, 0)))).Where(x => x.Hit is not null).ToList();
            var bad = read.Where(x => Distance(Words(x.a.Text), Words(x.Hit!.Text)) != 0).ToList();
            wrong.AddRange(bad.Select(x => $"{title}: \"{x.Hit!.Text}\"; it was \"{x.a.Text}\" ({x.a.Condition}, {x.a.Voice})"));
            Row($"| {title} | {read.Count} | {Of(bad.Count, read.Count)} |");
        }
        Quicks("a whole quick command, in the middle", a => a.Partials);
        Quicks($"a whole quick command, at {Early:0.00} s", a => new[] { a.First });
        Quicks($"a whole quick command, at {Sure:0.00} s", a => new[] { a.Second });
        Row($"\nThe last reading in the middle was already the final text in {Of(all.Count(a => a.Partials.Count > 0 && Guess.Same(a.Partials[^1].Text, a.Second.Text)), all.Count)} of the clips.");
        double Median(IEnumerable<double> times) { var sorted = times.Order().ToList(); return sorted[sorted.Count / 2]; }
        Row($"Median reading: {Median(all.SelectMany(a => a.Partials).Select(p => p.Ms)):0} ms in the middle, {Median(all.Select(a => a.First.Ms)):0} ms at {Early:0.00} s, {Median(all.Select(a => a.Second.Ms)):0} ms at {Sure:0.00} s.");

        md.AppendLine("\n## Every wrong one\n");
        foreach (var line in wrong) md.AppendLine("- " + line);
        md.AppendLine($"\n## Where {Early:0.00} s and {Sure:0.00} s differ\n");
        foreach (var a in all.Where(a => !Guess.Same(a.First.Text, a.Second.Text))) md.AppendLine($"- \"{a.First.Text}\" / \"{a.Second.Text}\" ({a.Condition}, {a.Voice})");
        File.WriteAllText(Path.Combine(outDir, "early.md"), md.ToString());
        r.Pass("bench.early", 0, $"{all.Count} clips; the tables and every miss are in {Path.Combine(outDir, "early.md")}");
    }

    private static async Task<List<Along>> Listen(Report r)
    {
        var clips = Clips(Sentences).Clips.Concat(Clips(Starts).Clips).ToList();
        using var recognizer = Recognizers.Load(SpeechEngine.Cohere, SpeechSetup.WhisperModel);
        await recognizer.Transcribe(new float[AudioMath.SpeechRate], "", default);   // the app's warm-up
        var clock = Stopwatch.StartNew();
        var all = new List<Along>();
        foreach (var c in clips)
        {
            async Task<Heard> At(int samples) { var (text, ms) = await Read(recognizer, c.Audio[..Math.Min(samples, c.Audio.Length)]); return new(samples / (double)AudioMath.SpeechRate, text, ms); }
            int After(double quiet) => c.End + 1 + (int)(quiet * AudioMath.SpeechRate);
            var start = Start(c.Audio, c.End);
            var partials = new List<Heard>();
            for (var at = Listener.PartialEvery; start + (int)(at * AudioMath.SpeechRate) < c.End; at += Listener.PartialEvery)
                partials.Add(await At(start + (int)(at * AudioMath.SpeechRate)) with { At = at });
            all.Add(new(c.Condition, c.Voice, c.Text, (c.End - start) / (double)AudioMath.SpeechRate, await At(c.Audio.Length), await At(After(Early)), await At(After(Sure)), partials));
        }
        r.Note($"{all.Count} clips, {all.Sum(a => a.Partials.Count + 3)} readings in {clock.Elapsed.TotalSeconds:0} s on {((CohereEngine)recognizer).Backend}");
        return all;
    }

    /// <summary>
    /// Each sentence by each English Windows voice: clean, spoken fast, under hiss at two strengths, and with another voice talking.
    /// The sentences with names are apart, so the totals stay comparable with older runs.
    /// </summary>
    private static (List<Clip> Clips, List<(string Text, string[] Names, float[] Audio)> Named) Clips(string[] sentences)
    {
        using var synth = new SpeechSynthesizer();
        float[] Say(string voice, string text, int rate)
        {
            synth.SelectVoice(voice); synth.Rate = rate;
            using var stream = new MemoryStream();
            synth.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(AudioMath.SpeechRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(text);
            synth.SetOutputToNull();
            var bytes = stream.ToArray(); var samples = new float[bytes.Length / 2];
            for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
            return samples;
        }
        var voices = synth.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase)).Select(v => v.VoiceInfo.Name).ToList();
        if (voices.Count == 0) throw new InvalidOperationException("no English Windows voice is installed");
        var clean = voices.ToDictionary(v => v, v => sentences.Select(s => Say(v, s, 0)).ToList());
        var random = new Random(7);   // the same hiss on every run
        var clips = new List<Clip>();
        for (int v = 0; v < voices.Count; v++)
            for (int i = 0; i < sentences.Length; i++)
            {
                var voice = voices[v]; var text = sentences[i]; var audio = clean[voice][i];
                var hiss = new float[audio.Length];
                for (int k = 0; k < hiss.Length; k++) hiss[k] = (float)(random.NextDouble() * 2 - 1);
                // Another voice saying three other commands one after the other, for as long as this one lasts.
                var other = clean[voices[(v + 1) % voices.Count]];
                var talk = Enumerable.Range(1, 3).SelectMany(k => other[(i + 7 * k) % other.Count]).Take(audio.Length).ToArray();
                Array.Resize(ref talk, audio.Length);
                var end = End(audio);
                var fast = Say(voice, text, 4);
                clips.Add(new("clean", voice, text, audio, end));
                clips.Add(new("spoken fast", voice, text, fast, End(fast)));
                clips.Add(new("hiss, 10 dB under the voice", voice, text, Mix(audio, hiss, 10), end));
                clips.Add(new("hiss as loud as the voice", voice, text, Mix(audio, hiss, 0), end));
                clips.Add(new("someone else talking, 5 dB under", voice, text, Mix(audio, talk, 5), end));
            }
        return (clips, voices.SelectMany(v => Named.Select(n => (n.Text, n.Names, Say(v, n.Text, 0)))).ToList());
    }

    /// <summary>The last sample that is not quiet, measured as the talk key's tail is.</summary>
    internal static int End(float[] voice)
    {
        var limit = Math.Max(0.003f, voice.Max(Math.Abs) * AudioMath.QuietShare);
        return Array.FindLastIndex(voice, x => Math.Abs(x) > limit);
    }

    /// <summary>The first sample that is not quiet. Under noise the clip has no quiet start, and the voices begin at once.</summary>
    private static int Start(float[] voice, int end)
    {
        var limit = Math.Max(0.003f, voice.Take(end + 1).Max(Math.Abs) * AudioMath.QuietShare);
        return Math.Max(0, Array.FindIndex(voice, x => Math.Abs(x) > limit));
    }

    /// <summary>The audio up to this many seconds after the last word. The Windows voices leave about half a second, so it is never too short.</summary>
    internal static float[] Cut(float[] audio, int end, double quiet) => audio[..Math.Min(audio.Length, end + 1 + (int)(quiet * AudioMath.SpeechRate))];

    /// <summary>The name was heard, as whole words.</summary>
    internal static bool Holds(string heard, string name) => $" {string.Join(' ', Words(heard))} ".Contains($" {string.Join(' ', Words(name))} ", StringComparison.Ordinal);

    /// <summary>Speech plus noise, with the speech <paramref name="db"/> decibels stronger than the noise.</summary>
    private static float[] Mix(float[] speech, float[] noise, double db)
    {
        double Power(float[] a) => a.Sum(x => (double)x * x) / Math.Max(1, a.Length);
        var gain = Math.Sqrt(Power(speech) / (Math.Max(Power(noise), 1e-12) * Math.Pow(10, db / 10)));
        var mixed = new float[speech.Length];
        for (int i = 0; i < mixed.Length; i++) mixed[i] = Math.Clamp(speech[i] + (float)(gain * noise[i]), -1f, 1f);
        return mixed;
    }

    private static readonly string[] Small = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
    private static readonly string[] Tens = { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
    private static readonly Dictionary<string, string> Same = new() { ["1st"] = "first", ["2nd"] = "second", ["3rd"] = "third", ["dr"] = "doctor", ["ok"] = "okay" };

    /// <summary>
    /// The words to compare: lower case, no punctuation, and numbers as digits, so "forty-five", "forty five" and "45"
    /// count as the same answer, as do "150%" and "one hundred and fifty percent".
    /// </summary>
    internal static List<string> Words(string text)
    {
        var plain = new StringBuilder();
        foreach (var c in text.ToLowerInvariant().Replace("%", " percent ")) { if (char.IsLetterOrDigit(c)) plain.Append(c); else if (c != '\'') plain.Append(' '); }
        var tokens = plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var words = new List<string>();
        int? number = null; var last = "";
        void Flush() { if (number is { } n) words.Add(n.ToString()); number = null; last = ""; }
        int Value(string w) => Array.IndexOf(Small, w) is >= 0 and var s ? s : Array.IndexOf(Tens, w) is >= 0 and var t ? (t + 2) * 10 : -1;
        for (int i = 0; i < tokens.Length; i++)
        {
            var w = Same.GetValueOrDefault(tokens[i], tokens[i]);
            // "Zoom into" for "zoom in to" is the same request, not a mishearing.
            if (w == "into") { Flush(); words.Add("in"); words.Add("to"); continue; }
            var value = Value(w);
            if (value >= 0 && value < 20)
            {
                if (number is null) number = value;
                else if (last == "hundred" || (last == "tens" && value is >= 1 and <= 9)) number += value;
                else { Flush(); number = value; }
                last = "small";
            }
            else if (value >= 20)
            {
                if (number is null) number = value;
                else if (last == "hundred") number += value;
                else { Flush(); number = value; }
                last = "tens";
            }
            else if (w == "hundred" && number is not null && last == "small") { number *= 100; last = "hundred"; }
            else if (w == "and" && last == "hundred" && i + 1 < tokens.Length && Value(tokens[i + 1]) >= 0) { }
            else { Flush(); words.Add(w); }
        }
        Flush();
        return words;
    }

    /// <summary>The fewest changes, insertions and removals that turn one list into the other.</summary>
    internal static int Distance<T>(IReadOnlyList<T> a, IReadOnlyList<T> b) where T : notnull
    {
        var row = Enumerable.Range(0, b.Count + 1).ToArray();
        for (int i = 1; i <= a.Count; i++)
        {
            var diagonal = row[0]; row[0] = i;
            for (int j = 1; j <= b.Count; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1].Equals(b[j - 1]) ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Count];
    }

    /// <summary>The scoring is only worth trusting if these hold.</summary>
    internal static void SelfCheck()
    {
        void Same(string a, string b) { if (Distance(Words(a), Words(b)) != 0) throw new InvalidOperationException($"\"{a}\" and \"{b}\" should score as the same words: {string.Join(' ', Words(a))} / {string.Join(' ', Words(b))}"); }
        Same("Set a timer for forty five minutes.", "set a timer for 45 minutes");
        Same("Zoom in to one hundred and fifty percent.", "Zoom in to 150%.");
        Same("multiply three hundred by seventeen", "Multiply 300 by 17");
        Same("on Thursday at three thirty", "on Thursday at 3:30");
        Same("from row two to row ninety", "from row 2 to row 90");
        Same("with Doctor Ahmed", "with Dr. Ahmed");
        Same("Zoom in to 150%", "Zoom into 150%");
        if (Distance(Words("open notepad"), Words("open note pad now")) != 3) throw new InvalidOperationException("the word distance is wrong");
        // One second of voice, a faint breath, then quiet.
        var voice = Enumerable.Range(0, 2 * AudioMath.SpeechRate).Select(i => i < AudioMath.SpeechRate ? (i % 2 == 0 ? 0.5f : -0.5f) : i < 1.1 * AudioMath.SpeechRate ? 0.01f : 0f).ToArray();
        var (early, sure) = (Cut(voice, End(voice), Early).Length, Cut(voice, End(voice), Sure).Length);
        if ((early, sure) != ((int)(1.12 * AudioMath.SpeechRate), (int)(1.30 * AudioMath.SpeechRate))) throw new InvalidOperationException($"the cuts are at {early} and {sure} samples");
        if (Cut(voice, End(voice), 5).Length != voice.Length) throw new InvalidOperationException("a cut past the end must keep the whole clip");
        if (!Holds("Send Maiz a message, on Discord!", "maiz") || !Holds("open Cap Cut", "Cap Cut") || Holds("send Omari a message", "Omar")) throw new InvalidOperationException("the names are not scored right");
    }
}
