using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Onyx.App;
using Onyx.Core;

namespace Onyx.WindowsCheck;

/// <summary>
/// <c>--talk folder models [scenario,..]</c>: the way from the owner's words to the sound of the answer, many times over, with a scripted AI that always
/// takes the same time, the real voice program and a sound device that plays nothing. All times in milliseconds. It is no check: it compares two builds.
/// </summary>
internal static class TalkBench
{
    private static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;

    public static int Run(string folder, string models, string which)
    {
        Directory.CreateDirectory(folder);
        Settings.UseFolder(Path.Combine(folder, "profile"));
        SpeechSetup.ModelsElsewhere = models;
        var rows = new Dictionary<string, List<double>>();
        try { All(which.Split(','), rows).GetAwaiter().GetResult(); }
        catch (Exception e) { Console.WriteLine(e); return 2; }
        finally
        {
            foreach (var (name, all) in rows)
            {
                var l = all.Order().ToList();
                Console.WriteLine($"{name}: n {l.Count}, median {l[l.Count / 2]:0}, p95 {l[(int)(l.Count * 0.95)]:0}, longest {l[^1]:0}");
            }
            File.WriteAllText(Path.Combine(folder, "talk.json"), JsonSerializer.Serialize(rows));
        }
        return 0;
    }

    /// <summary>Onyx or Mega in a talk: a line a second, always as long.</summary>
    private sealed class Talker(bool mega) : IBrain
    {
        private int n;
        public async IAsyncEnumerable<string> Lines(string turn, Glimpse? picture = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
        {
            await Task.Delay(1000, token);
            yield return mega ? $"I doubt that number {++n} holds, since the last year was quite different." : $"Then let us take number {++n} and try it for one week.";
        }
        public void Warm() { }
        public void Stop() { }
        public void Renew() { }
    }

    private static string Logged() { using var f = new StreamReader(new FileStream(AppLog.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); return f.ReadToEnd(); }

    private static async Task All(string[] which, Dictionary<string, List<double>> rows)
    {
        void Add(string name, double ms) { if (!rows.TryGetValue(name, out var l)) rows[name] = l = new(); l.Add(ms); }
        bool On(string name) => which is ["all"] || which.Contains(name);
        const string Short = "It is a quarter past four.", Long = "There are three things to do first. Call the garage about the car, and ask when it is ready. Then write to the landlord, because the heater is still broken. After that you have the afternoon for yourself.";
        var delay = 300;
        var brain = new ScriptedBrain(async t =>
        {
            await Task.Delay(delay);
            if (t.Request.Contains("broken")) throw new BrainError("The AI did not answer.");
            return $"say \"{(t.Request.Contains("everything") ? Long : Short)}\"\ndone";
        });
        var (settings, players) = (new Settings(), new List<VoiceChecks.Silent>());
        using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), brain, settings, new Limits());
        using var human = new HumanVoice(player: () => { var p = new VoiceChecks.Silent(); lock (players) players.Add(p); return p; });
        var speaker = new WindowsSpeaker { Human = human, On = true, Out = _ => true };
        human.Use(settings.Voice, settings.Second);
        for (var c = Stopwatch.StartNew(); !human.Ready || Logged().Split("human voice ready").Length < 3; await Task.Delay(50)) if (c.Elapsed.TotalSeconds > 90) throw new TimeoutException("the voice program does not come");
        Voice voice = null!;
        await rig.Do(e => { e.WillSay += human.Soon; voice = new Voice(e, settings, speaker, () => false, _ => { }); });
        VoiceChecks.Silent? Heard(long since) { lock (players) return players.Where(p => p.First >= since).MinBy(p => p.First); }
        // The first one of all is colder than the others.
        async Task<(long Asked, VoiceChecks.Silent By)> Ask(string words, string name, bool first)
        {
            var (turns, asked) = (brain.Turns.Count, Stopwatch.GetTimestamp());
            await rig.Hear(words);
            await rig.Until(_ => Heard(asked) is not null, "a sound", 30);
            var by = Heard(asked)!;
            Add(name + (first ? ", the first one (cold)" : ""), Ms(asked, by.First));
            if (!first) Add("AI requests for one " + name.Split(',', ':')[0], brain.Turns.Count - turns);
            return (asked, by);
        }
        async Task Ends(VoiceChecks.Silent by, string name, Action<Engine> end)
        {
            await Task.Delay(400);
            var cut = Stopwatch.GetTimestamp();
            await rig.Do(end);
            await Task.Delay(450);
            if (by.Last - cut > 0.4 * Stopwatch.Frequency) throw new InvalidOperationException("it goes on after " + name);
            Add(name, Math.Max(0, Ms(cut, by.Last)));
            await rig.Idle();
        }
        if (On("short"))
            for (var i = 0; i <= 30; i++)
            {
                var (_, by) = await Ask("what is the time in Lisbon", "short answer, AI 300 ms: first sound", i == 0);
                await Ends(by, "“stop” until it is silent", e => { voice.Cut("the owner's words"); e.Heard("stop"); });
            }
        if (On("long"))
        {
            // As the real one writes: 4 ms for each letter.
            for (var i = 0; i < 6; i++) brain.Quick(i).LetterMs = 4;
            for (var i = 0; i < 30; i++)
            {
                var (_, by) = await Ask("tell me everything that is left to do", "long answer, AI 300 ms and 4 ms a letter: first sound", false);
                await Ends(by, "the owner's voice until it is silent", _ => voice.Cut("the owner's words"));
                await rig.Until(_ => voice.Texts.Count == 0, "the rest to go");
            }
            for (var i = 0; i < 6; i++) brain.Quick(i).LetterMs = 0;
        }
        if (On("memory"))
        {
            var memory = new Memory();
            await memory.Loaded;
            var things = "ladder umbrella passport trumpet lantern carpet compass blender helmet violin tent kettle drill scarf globe candle anchor basket guitar hammer mirror pillow ribbon saddle telescope wallet whistle bucket feather magnet".Split(' ');
            for (var n = 0; n < 1000; n++) memory.Add(new Memo(DateTime.Now.AddHours(-n), n < 30 ? $"remember that the {things[n]} is behind the door of room {n}" : $"remember that Omar moved shelf {n} to floor {n % 9}", "", "done", null, false, Nearby.Quiet));
            await rig.Do(e => e.Remembers(memory));
            for (var i = 0; i < 30; i++)
            {
                var n = brain.Turns.Count;
                var (_, by) = await Ask($"what did I tell you about the {things[i]}", "question that needs the memory, AI 300 ms: first sound", false);
                if (!brain.Turns.Skip(n).Any(t => t.Has("From your memory"))) throw new InvalidOperationException("the memory was not asked");
                await Ends(by, "“stop” until it is silent", e => { voice.Cut("the owner's words"); e.Heard("stop"); });
            }
        }
        if (On("slow"))
        {
            delay = 3000;
            for (var i = 0; i < 6; i++) { var (_, by) = await Ask("what is the time in Lisbon", "slow AI, 3000 ms: first sound", false); await Ends(by, "“stop” until it is silent", e => { voice.Cut("the owner's words"); e.Heard("stop"); }); }
            delay = 300;
            for (var i = 0; i < 10; i++) { var (_, by) = await Ask("is it broken", "failed AI: first sound of the reason", false); await Ends(by, "“stop” until it is silent", e => { voice.Cut("the owner's words"); e.Heard("stop"); }); }
        }
        if (On("duo"))
        {
            await rig.Do(e => { e.TalkLines = 10; e.MakeTalker = mega => new Talker(mega); });
            for (var round = 0; round < 2; round++)
            {
                int had; lock (players) had = players.Count;
                var asked = Stopwatch.GetTimestamp();
                await rig.Hear("you two talk about whether I should buy a boat");
                await rig.Until(e => e.TheyTalk, "the talk to begin");
                await rig.Until(e => !e.TheyTalk && voice.Texts.Count == 0, "the talk to end", 120);
                List<VoiceChecks.Silent> all; lock (players) all = players.Skip(had).Where(p => p.First > 0).OrderBy(p => p.First).ToList();
                Add("Onyx and Mega: first sound", Ms(asked, all[0].First));
                for (var i = 1; i < all.Count; i++) Add("Onyx and Mega: from one line to the next", Ms(all[i - 1].Last, all[i].First));
                Add("Onyx and Mega: lines heard", all.Count);
            }
        }
        await rig.Do(_ => voice.Dispose());
    }
}
