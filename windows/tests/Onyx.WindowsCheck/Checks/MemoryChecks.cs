using System.Diagnostics;
using System.IO;
using System.Text;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>What the owner said is there again after a restart, sealed, and what must not be kept is not. Every story has a folder of its own.</summary>
internal sealed class MemoryChecks : ICheck
{
    public string Name => "memory";

    private static string File => Path.Combine(Settings.LocalFolder, "memory", "said.bin");
    private static Memo Said(string words, int daysAgo = 3) => new(DateTime.Now.AddDays(-daysAgo), words, "Notepad", "done", "Noted.", false, Nearby.Quiet);
    private static FakeDesk Notepad() => new(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
    private static async Task<Memory> Opened() { var m = new Memory(); await m.Loaded; return m; }
    private static async Task<List<string>> Words() => (await Opened()).All.Select(k => k.Said).ToList();

    /// <summary>An engine as the app starts it, with what lies in the folder.</summary>
    private static async Task<Rig> Start(Func<Turn, string> plan, FakeDesk? desk = null)
    {
        var rig = await Rig.Start(desk ?? Notepad(), new ScriptedBrain(plan));
        var memory = new Memory();
        await rig.Do(e => e.Remembers(memory));
        await memory.Loaded;
        return rig;
    }

    public async Task Run(Headless on, string folder)
    {
        var story = 0;
        Task Story(string name, Func<Task> run) { Settings.UseFolder(Path.Combine(folder, $"{++story}")); return on.Story(name, run); }

        await Story("three are kept, and three are there again", async () =>
        {
            var m = await Opened();
            foreach (var w in new[] { "my manager is Sara", "أحب الردود القصيرة", "the lab moved" }) m.Add(Said(w));
            var again = (await Opened()).All;
            Same(new[] { "my manager is Sara", "أحب الردود القصيرة", "the lab moved" }, again.Select(k => k.Said), "words");
            Same(m.All.Select(k => (k.At, k.App, k.End, k.Answer, k.Unsure, k.Near)), again.Select(k => (k.At, k.App, k.End, k.Answer, k.Unsure, k.Near)), "the rest");
            Expect(again.All(k => k.Id < 0) && again.Select(k => k.Id).Distinct().Count() == 3, "numbers: " + string.Join(", ", again.Select(k => k.Id)));
            // Under the letters of the file, too.
            var raw = System.IO.File.ReadAllText(File).Split('\n', StringSplitOptions.RemoveEmptyEntries).SelectMany(Convert.FromBase64String).ToArray();
            foreach (var plain in new[] { "manager", "Sara", "Notepad", "Noted", "Said" }) Expect(raw.AsSpan().IndexOf(Encoding.UTF8.GetBytes(plain)) < 0, $"“{plain}” stands in the file");
        });

        await Story("a code or an address dictated at a sign-in page is not kept, whatever the owner calls it, and other words are", async () =>
        {
            const string Digits = "four seven one one zero two";
            FakeWindow Page(string title, params string[] boxes) => new("Edge", "msedge.exe", boxes.Select(b => new Target("field", b)).ToArray()) { Title = title };
            foreach (var (page, words, kept) in new[]
            {
                (Page("Shop", "Verification code"), Digits, false), (Page("Shop", "Digit 1", "Digit 2", "Digit 3", "Digit 4"), "type 4711", false), (Page("Sign in - Shop", "Email"), "maiz at example dot com", false),
                (Page("Sign in - Shop", "Email"), "write that into the box", false), (Page("Shop", "Search"), Digits, false), (Page("Shop", "Search"), "look for four lamps and two chairs", true), (Page("Sign in - Shop", "Email"), "is this page safe", true),
            })
            {
                using var rig = await Start(t => t.N == 1 && !words.StartsWith("is ") ? "type 1 \"471102\"\ndone" : "say \"Yes.\"\ndone", new FakeDesk(page));
                await rig.Say(words);
                Expect((await Words()).Contains(words) == kept, $"“{words}” on “{page.Title}”, {page.Shows[0].Label}: {(kept ? "not kept" : "kept")}; {string.Join(", ", rig.Desk.Did)}, {rig.Brain.Turns.Count} rounds, {string.Join(" | ", rig.Told)}");
            }
            // Nor do the numbers of the log say what was typed.
            Expect(!LogRows.All().Any(r => r.Values.Any(v => v.ToString().Contains("471102") || v.ToString().Contains("four seven"))), "the code stands in the log");
        });

        await Story("a line torn by a power cut is left out, and the next one is whole", async () =>
        {
            var m = await Opened();
            foreach (var w in new[] { "one", "two", "three" }) m.Add(Said(w));
            var raw = System.IO.File.ReadAllBytes(File);
            System.IO.File.WriteAllBytes(File, raw[..^40]);
            m = await Opened();
            Same(new[] { "one", "two" }, m.All.Select(k => k.Said), "after the cut");
            m.Add(Said("four"));
            Same(new[] { "one", "two", "four" }, await Words(), "after the next one");
        });

        await Story("one changed letter costs one line and changes no other", async () =>
        {
            var m = await Opened();
            foreach (var w in new[] { "one", "two", "three" }) m.Add(Said(w));
            var lines = System.IO.File.ReadAllText(File).Split('\n');
            var middle = lines[2].ToCharArray();
            middle[200] = middle[200] == 'A' ? 'B' : 'A';
            lines[2] = new string(middle);
            System.IO.File.WriteAllText(File, string.Join('\n', lines));
            Same(new[] { "one", "three" }, await Words(), "left");
        });

        await Story("forget takes one out of the file, clear takes all, also while it is still being read", async () =>
        {
            var m = await Opened();
            foreach (var w in new[] { "one", "two", "three" }) m.Add(Said(w));
            m = await Opened();
            Expect(m.Forget(m.All[1].Id), "not deleted");
            Same(new[] { "one", "three" }, m.All.Select(k => k.Said), "here");
            Same(new[] { "one", "three" }, await Words(), "in the file");
            m = new Memory();
            Expect(m.Clear(), "not cleared");
            await m.Loaded;
            Expect(m.All.Count == 0 && !System.IO.File.Exists(File), "something is left");
            m.Add(Said("new"));
            Same(new[] { "new" }, await Words(), "after it");
        });

        await Story("what was deleted comes back into the file with its date and at its place, one and all, and not without the owner's word", async () =>
        {
            foreach (var m in new[] { await Opened() }) foreach (var (w, ago) in new[] { ("one", 3), ("two", 2), ("three", 1) }) m.Add(Said(w, ago));
            var was = (await Opened()).All.Select(k => (k.At, k.Said, k.Answer)).ToList();
            var settings = new Settings();
            using var rig = await Rig.Start(Notepad(), new ScriptedBrain(_ => "done"), settings);
            var memory = new Memory();
            await rig.Do(e => e.Remembers(memory));
            await memory.Loaded;
            async Task There(string what) => Same(was, (await Opened()).All.Select(k => (k.At, k.Said, k.Answer)), what);
            await rig.Do(e => e.Forget(e.History[1].Done.Id));
            Same(new[] { "one", "three" }, await Words(), "in the file");
            await rig.Do(_ => Expect(settings.Undo() && settings.Gone is null, "it does not come back"));
            await There("one is back");
            await rig.Do(e => e.ClearHistory());
            Expect(!System.IO.File.Exists(File), "the file is still there while Undo is only offered");
            await rig.Do(_ => Expect(settings.Undo(), "they do not come back"));
            await There("all are back");
            Same(was.Select(m => m.Said), (await rig.Get(e => e.History)).Select(h => h.Done.Said), "on the page");
            // The disk refuses: nothing is lost by trying.
            await rig.Do(e => e.ClearHistory());
            Directory.CreateDirectory(File);
            await rig.Do(_ => Expect(!settings.Undo() && settings.Gone is not null, "it says that they are back"));
            Directory.Delete(File);
            await rig.Do(_ => Expect(settings.Undo(), "the second try does nothing"));
            await There("after a refusal");
        });

        await Story("a file that cannot be changed is told, and the line stays on the page", async () =>
        {
            using var rig = await Start(_ => "say \"Good to know.\"\ndone");
            await rig.Say("my manager is Sara");
            using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await rig.Do(e => e.ClearHistory());
                Expect(await rig.Get(e => e.History.Count == 1 && e.Failed && e.Status.StartsWith("That could not be deleted", StringComparison.Ordinal)), "the pill says " + await rig.Get(e => e.Status));
            }
            await rig.Do(e => e.ClearHistory());
            Expect(await rig.Get(e => e.History.Count == 0) && !System.IO.File.Exists(File), "it is still there");
        });

        await Story("after a restart the page shows it, and the recent conversation does not", async () =>
        {
            using (var first = await Start(_ => "say \"Good to know.\"\ndone")) { await first.Say("my manager is Sara"); await first.Say("the lab moved", openMic: true); await first.Say("scroll down"); }
            using var rig = await Start(_ => "say \"Hello.\"\ndone");
            var history = await rig.Get(e => e.History);
            Same(new[] { "my manager is Sara", "the lab moved" }, history.Select(h => h.Done.Said), "page");
            Same(new[] { false, true }, history.Select(h => h.Done.Unsure), "heard without the name");
            Same(new[] { "Good to know.", "Good to know." }, history.Select(h => h.Done.Answer), "answers");
            Expect(history.All(h => (DateTime.Now - h.At).TotalMinutes < 1 && h.Done.Id < 0), "time or number");
            await rig.Say("good evening");
            Expect(!rig.Brain.Turns[^1].Has("Recent conversation"), rig.Brain.Turns[^1].Text);
            Same(new[] { "my manager is Sara", "the lab moved", "good evening" }, (await rig.Get(e => e.History)).Select(h => h.Done.Said), "page with the new one");
            await rig.Do(e => e.Forget(history[0].Done.Id));
            Same(new[] { "the lab moved", "good evening" }, (await rig.Get(e => e.History)).Select(h => h.Done.Said), "page without it");
            Same(new[] { "the lab moved", "good evening" }, await Words(), "file without it");
            await rig.Do(e => e.ClearHistory());
            Expect(await rig.Get(e => e.History.Count == 0) && !System.IO.File.Exists(File), "clear left something");
        });

        await Story("the fifty-first request does not push the first one off the page", async () =>
        {
            using var rig = await Start(_ => "say \"Yes.\"\ndone");
            for (int n = 1; n <= 52; n++) await rig.Say($"thought number {n} about the garden");
            Same(Enumerable.Range(1, 52).Select(n => $"thought number {n} about the garden"), (await rig.Get(e => e.History)).Select(h => h.Done.Said), "page");
        });

        await Story("talk of a call that the AI leaves alone is kept nowhere", async () =>
        {
            using var rig = await Start(t => t.Request.Contains("game", StringComparison.Ordinal) ? "done" : "say \"Hello.\"\ndone");
            await rig.Do(e => e.Nearby = Nearby.Call);
            await rig.Say("did you see the game last night", openMic: true);
            Expect(rig.Brain.Turns.Count == 1 && !System.IO.File.Exists(File), "it is in the file");
            await rig.Say("tell me something nice", openMic: true);
            var all = (await Opened()).All;
            Expect(all is [{ Said: "tell me something nice", Unsure: true, Near: Nearby.Call }], string.Join(", ", all));
        });

        await Story("an answer that may hold text of the screen is not kept", async () =>
        {
            var desk = new FakeDesk(new FakeWindow("Chrome", "chrome.exe", new Target("link", "The party moved to nine")));
            using var rig = await Start(t => t.Request.StartsWith("sum", StringComparison.Ordinal) && t.N == 1 ? "read" : "say \"The party is at nine.\"\ndone", desk);
            await rig.Say("sum it up for me");
            await rig.Say("what does this say");
            // The names of what stands in a browser or a chat go to the AI with every request.
            await rig.Say("I like parties");
            Same(new[] { ("sum it up for me", null), ("what does this say", null), ("I like parties", (string?)null) }, (await Opened()).All.Select(k => (k.Said, k.Answer)), "kept");
        });

        await Story("passwords, codes and cards are not kept", async () =>
        {
            var vault = new FakeWindow("Bitwarden", "Bitwarden.exe", new Target("button", "Lock"));
            var desk = Notepad();
            using var rig = await Start(t => t.Request.StartsWith("log me in", StringComparison.Ordinal) ? "ask \"What is the password?\"" : "say \"All right.\"\ndone", desk);
            await rig.Say("my password is hunter2");
            await rig.Say("log me in");
            await rig.Say("hunter2");
            await rig.Say("pay it with 4111 1111 1111 1111");
            using (var other = await Start(_ => "say \"All right.\"\ndone", new FakeDesk(vault))) await other.Say("this one is for the clinic");
            Same(new[] { "log me in", "pay it with (card number)" }, await Words(), "kept");
        });

        await MultiChecks.Recalled(on, folder);

        await Story("its own log says nothing of it", () =>
        {
            foreach (var log in Directory.GetFiles(folder, "*.log", SearchOption.AllDirectories).Concat(Directory.GetFiles(folder, "*.jsonl", SearchOption.AllDirectories)))
                foreach (var word in new[] { "manager", "Sara", "garden", "hunter2", "4111", "clinic" })
                    Expect(!System.IO.File.ReadAllText(log).Contains(word, StringComparison.OrdinalIgnoreCase), $"{log} holds “{word}”");
            return Task.CompletedTask;
        });

        await Story("a year: how long one line, the start and forgetting take", async () =>
        {
            const int many = 30_000;
            var m = await Opened();
            var one = new List<double>();
            for (int n = 0; n < 300; n++) { var c = Stopwatch.StartNew(); m.Add(Said($"tell Omar that the parcel number {n} came to the wrong house again")); one.Add(c.Elapsed.TotalMilliseconds); }
            var lines = System.IO.File.ReadAllText(File);
            for (int n = 1; n < many / 300; n++) System.IO.File.AppendAllText(File, lines);
            var clock = Stopwatch.StartNew();
            m = new Memory();
            var made = clock.Elapsed.TotalMilliseconds;
            await m.Loaded;
            var loaded = clock.Elapsed.TotalMilliseconds;
            Expect(m.All.Count == many, $"{m.All.Count} lines");
            double Usual(Action act) => Enumerable.Range(0, 31).Select(_ => { var c = Stopwatch.StartNew(); act(); return c.Elapsed.TotalMilliseconds; }).Order().ElementAt(15);
            var (added, found) = (Usual(() => m.Add(Said("the last one"))), Usual(() => Recall.Find(m.All, "what did I tell Omar about the parcel", DateTime.Now)));
            clock.Restart(); Expect(m.Forget(m.All[7].Id), "not deleted"); var gone = clock.Elapsed.TotalMilliseconds;
            one.Sort();
            Timed = $"one line {one[150]:0.00} ms, worst of 300 {one[^1]:0.0} ms; {many} lines, {new FileInfo(File).Length / 1e6:0.0} MB: ready after {made:0.0} ms, read in the background in {loaded:0} ms; then the median of 31: one line {added:0.00} ms, one search {found:0.00} ms; forget {gone:0} ms";
            Expect(made < 50 && one[150] < 5, Timed);
        });
        await on.Story("times: " + Timed, () => Task.CompletedTask);
    }

    private string Timed = "";
}
