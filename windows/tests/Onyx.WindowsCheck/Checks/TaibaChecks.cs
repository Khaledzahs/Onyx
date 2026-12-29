using System.Diagnostics;
using System.IO;
using Onyx.App;
using Onyx.Checks;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Questions about the hospital, with made-up people and tests: a plain one costs no AI turn, and nothing of it reaches another request.</summary>
internal sealed class TaibaChecks : ICheck
{
    public string Name => "taiba";

    private static FakeDesk Desk() => new(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")));
    private static string Today => DateTime.Now.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A project whose newest documents are only in origin/main, as the owner's are.</summary>
    private static void Project(string folder)
    {
        void Git(params string[] ask)
        {
            var start = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = folder };
            foreach (var a in new[] { "-c", "user.name=Check", "-c", "user.email=check@example.com", "-c", "commit.gpgsign=false", "-c", "core.hooksPath=none" }.Concat(ask)) start.ArgumentList.Add(a);
            using var git = Process.Start(start)!;
            var said = git.StandardOutput.ReadToEndAsync(); var error = git.StandardError.ReadToEnd();
            git.WaitForExit();
            Expect(git.ExitCode == 0, $"git {ask[0]}: {error}");
        }
        Directory.CreateDirectory(folder);
        Git("init", "-q");
        foreach (var (file, text) in TaibaSample.Papers) File.WriteAllText(Path.Combine(folder, file), text);
        Git("add", ".");
        Git("commit", "-q", "-m", "made up");
        Git("update-ref", "refs/remotes/origin/main", "HEAD");
        // Git writes them read-only, and the folder of the checks is deleted at the end.
        foreach (var file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })) File.SetAttributes(file, FileAttributes.Normal);
        File.WriteAllText(Path.Combine(folder, "AGENTS.md"), "## Clinic hours\n\nWhy does a session end early? This is not in origin.\n");
    }

    public async Task Run(Headless on, string folder)
    {
        TaibaSample.Write(Path.Combine(folder, "taiba"), DateTime.Now.Date);
        Project(Path.Combine(folder, "taiba", "Taiba Workspace"));
        async Task<Rig> Start(ScriptedBrain? brain = null, params string[] rules)
        {
            var rig = await Rig.Start(Desk(), brain ?? new ScriptedBrain(_ => "say \"From the AI.\"\ndone"), new Settings { Rules = rules.ToList() });
            await rig.Until(e => e.KnowsTaiba, "the facts to be read");
            return rig;
        }
        // The last row that the log got.
        string Lane() => System.Text.Json.JsonDocument.Parse(File.ReadLines(Path.Combine(AppLog.Folder, "timings.jsonl")).Last()).RootElement.GetProperty("lane").GetString()!;

        await on.Story("the price of a test: no AI turn, and it is told", async () =>
        {
            using var rig = await Start();
            await rig.Say("Onyx, how much is the quorium D test?", openMic: true);
            Expect(rig.Brain.Turns.Count == 0, $"{rig.Brain.Turns.Count} turns");
            Expect(rig.Told is [(Tell.Answer, var said)] && said == $"Quorium D: 12.5 KWD, as of {Today}.", "told: " + string.Join(" / ", rig.Told));
            Expect(Lane() == "instant", "lane " + Lane());
            Expect((await rig.Get(e => e.History)) is [{ Done.Answer: { } kept }] && kept == rig.Told[0].Text, "the history has no answer");
        });

        await on.Story("with the talk key and typed, too: a doctor's fee, and who is in", async () =>
        {
            using var rig = await Start();
            await rig.Say("what is Dr Velda Quillam's fee");
            await rig.Say("who has clinic in cardiology today");
            Expect(rig.Brain.Turns.Count == 0 && rig.Told.Count == 2 && rig.Told[0].Text.Contains("41 KWD", StringComparison.Ordinal) && rig.Told[1].Text.Contains("Velda Norrin Quillam 09:00-13:00", StringComparison.Ordinal), string.Join(" / ", rig.Told));
        });

        await on.Story("hands-free without the name: the same answer at once, also in a call and beside sound", async () =>
        {
            using var rig = await Start();
            foreach (var near in new[] { Nearby.Quiet, Nearby.Call, Nearby.Sound })
            {
                var before = rig.Told.Count;
                await rig.Do(e => e.Nearby = near);
                await rig.Say("how much is the quorium D test?", openMic: true);
                Expect(rig.Brain.Turns.Count == 0 && rig.Told.Skip(before).ToList() is [(Tell.Answer, var said)] && said == $"Quorium D: 12.5 KWD, as of {Today}.", $"{near}: {rig.Brain.Turns.Count} turns, told: " + string.Join(" / ", rig.Told));
            }
        });

        await on.Story("a rule about a word holds for an answer without the AI, too", async () =>
        {
            using var rig = await Start(rules: "Always say KD instead of KWD");
            await rig.Say("how much is the quorium D test?", openMic: true);
            Expect(rig.Brain.Turns.Count == 0 && rig.Told is [(Tell.Answer, var said)] && said == $"Quorium D: 12.5 KD, as of {Today}.", $"{rig.Brain.Turns.Count} turns, told: " + string.Join(" / ", rig.Told));
        });

        await on.Story("a full list without the AI: all of it is shown and kept, and only the beginning is spoken", async () =>
        {
            using var rig = await Start();
            await rig.Say("give me all the doctors in dental surgery, the full list", openMic: true);
            Expect(rig.Brain.Turns.Count == 0, $"{rig.Brain.Turns.Count} turns");
            var shown = await rig.Get(e => e.Status);
            Expect(new[] { "Tobren Mizzle", "Orsina Feltrap", "Wendrick Plomley" }.All(n => shown.Contains(n, StringComparison.Ordinal)), "shown: " + shown);
            Expect(rig.Told is [(Tell.Answer, var said)] && said.Contains('3') && said.Length < shown.Length && !said.Contains('\n'), "told: " + string.Join(" / ", rig.Told));
            Expect((await rig.Get(e => e.History)) is [{ Done.Answer: { } kept }] && kept == shown, "the history has not all of it");
        });

        await on.Story("two doctors fit: it asks, and the answer needs no AI", async () =>
        {
            using var rig = await Start();
            await rig.Say("how much is Dr Tobren");
            Expect(await rig.Get(e => e.Question) is { } q && q.StartsWith("Which one: ", StringComparison.Ordinal), "no question");
            await rig.Say("the one in cardiology", openMic: true);
            Expect(rig.Brain.Turns.Count == 0 && rig.Told[^1].Text.Contains("Tobren Al Haskett, Specialist, Cardiology: 23 KWD", StringComparison.Ordinal), $"{rig.Brain.Turns.Count} turns, " + string.Join(" / ", rig.Told));
            await rig.Say("how much is Dr Tobren");
            await rig.Say("never mind, what time is it in Tokyo");
            Expect(rig.Brain.Turns.Count == 1, "another wish after the question is for the AI");
        });

        await on.Story("what the owner said about a doctor since is newer than the data", async () =>
        {
            using var rig = await Start();
            await rig.Say("what is Dr Velda Quillam's fee");
            await rig.Say("what is Dr Velda Quillam's fee");
            Expect(rig.Brain.Turns.Count == 0, "asking twice is no correction");
            await rig.Say("Dr Velda Quillam takes 50 from now on");
            var before = rig.Brain.Turns.Count;
            await rig.Say("what is Dr Velda Quillam's fee");
            Expect(rig.Brain.Turns.Count == before + 1, "the old fee was told: " + rig.Told[^1].Text);
            // Told on another day, long before the newest requests that the page shows.
            var memory = new Memory();
            await memory.Loaded;
            memory.Add(new Memo(DateTime.Now, "Orsina Feltrap is a consultant now", "Notepad", "done", null, false, Nearby.Quiet));
            for (int n = 0; n < 250; n++) memory.Add(new Memo(DateTime.Now, $"thought number {n}", "Notepad", "done", null, false, Nearby.Quiet));
            using var later = await Start();
            await later.Say("what grade is Dr Orsina Feltrap");
            Expect(later.Brain.Turns.Count == 0, "nothing was said about them yet");
            await later.Do(e => e.Remembers(memory));
            await later.Say("what grade is Dr Orsina Feltrap");
            Expect(later.Brain.Turns.Count == 1, "an old correction was not heard: " + later.Told[^1].Text);
            memory.Clear();
            using var other = await Start(null, "Dr Tobren Mizzle takes 25 now");
            await other.Say("what is Dr Tobren Mizzle's fee");
            Expect(other.Brain.Turns.Count == 1, "a rule was not heard: " + other.Told[^1].Text);
        });

        await on.Story("no plan is begun early for a question that needs no AI", async () =>
        {
            using var rig = await Start();
            await rig.Do(e => { e.BeginListening(); e.Early("how much is the quorium D test"); });
            await Task.Delay(300);
            Expect(rig.Brain.Turns.Count == 0, $"{rig.Brain.Turns.Count} turns");
        });

        await on.Story("a why question gets the right piece of the project with its first turn, as it stands in origin/main", async () =>
        {
            using var rig = await Start();
            await rig.Say("why does a session end early?");
            var turn = rig.Brain.Turns.Single();
            Expect(turn.Has("[AGENTS.md, Clinic hours] The page shows every session as ending a quarter of an hour early") && turn.Request == "why does a session end early?", turn.Text);
            Expect(!turn.Has("not in origin"), "the file of the folder was read");
            await rig.Say("why is quorium D done", openMic: true);
            Expect(rig.Brain.Turns[^1].Has("Fast for 10 hours"), "without the name: " + rig.Brain.Turns[^1].Text);
        });

        await on.Story("the words are remembered, and no answer that has something of the folder: tomorrow it may be wrong", async () =>
        {
            Memory memory = new();
            await memory.Loaded;
            using var rig = await Start();
            await rig.Do(e => e.Remembers(memory));
            await rig.Say("how much is the quorium D test?");
            await rig.Say("why does a session end early?");
            await rig.Say("quorium D price");
            await rig.Say("tell me about quorium D");
            await rig.Say("I like the garden");
            var kept = memory.All.TakeLast(5).ToList();
            Same(new[] { "how much is the quorium D test?", "why does a session end early?", "quorium D price", "tell me about quorium D", "I like the garden" }, kept.Select(k => k.Said).ToArray(), "kept");
            Expect(kept is [{ Answer: null }, { Answer: null }, { Answer: null }, { Answer: null }, { Answer: "From the AI." }], "answers: " + string.Join(" / ", kept.Select(k => k.Answer)));
        });

        await on.Story("a page of the owner's own app: the AI is told what page holds it, and no other request is", async () =>
        {
            using var rig = await Start();
            foreach (var (words, told) in new[] { ("go to Moonlight Shift", true), ("go to Taiba Center", true), ("take a break", false), ("open services", false), ("the moonlight shift was long", false) })
            {
                await rig.Say(words);
                Expect(rig.Brain.Turns[^1].Has("Doctors (one page: All doctors · Moonlight shift)") == told && !rig.Brain.Turns[^1].Has("purple"), words + ": " + rig.Brain.Turns[^1].Text);
            }
        });

        await on.Story("other requests get nothing of it, and a question beside a call gets it", async () =>
        {
            using var rig = await Start();
            foreach (var words in new[] { "find Spotify and make it louder", "tell Maiz that I am late" }) await rig.Say(words);
            await rig.Do(e => e.Nearby = Nearby.Call);
            await rig.Say("why does a session end early at the hospital", openMic: true);
            Expect(rig.Brain.Turns.Count >= 3 && rig.Brain.Turns.SkipLast(1).All(t => !t.Has("Taiba")) && rig.Brain.Turns[^1].Has("Taiba"), string.Join("\n---\n", rig.Brain.Turns.Select(t => t.Text)));
        });

        await MultiChecks.Priced(on);

        await on.Story("a new snapshot is read without a new start, and a broken one changes nothing", async () =>
        {
            using var rig = await Start();
            var file = Path.Combine(folder, "taiba", "reply-assistant", "skill", "data", "services.json");
            var old = File.ReadAllText(file);
            async Task<string> Ask() { await rig.Say("how much is quorium D"); return rig.Told[^1].Text; }
            async Task Put(string text) { File.WriteAllText(file, text); File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5)); await await rig.Get(e => e.TaibaRead); await Ask(); await await rig.Get(e => e.TaibaRead); }
            try
            {
                await Put(old[..200]);
                Expect((await Ask()).Contains(": 12.5 KWD", StringComparison.Ordinal), "a half file: " + rig.Told[^1].Text);
                await Put(old.Replace("12.5", "13.5", StringComparison.Ordinal));
                Expect((await Ask()).Contains(": 13.5 KWD", StringComparison.Ordinal), "the new price: " + rig.Told[^1].Text);
                Expect(rig.Brain.Turns.Count == 0, $"{rig.Brain.Turns.Count} turns");
            }
            finally { File.WriteAllText(file, old); }
        });

        await on.Story("no folder, no harm: the AI answers as before", async () =>
        {
            using var rig = await Rig.Start(Desk(), new ScriptedBrain(_ => "say \"I do not know.\"\ndone"), new Settings { Taiba = Path.Combine(folder, "nowhere") });
            await rig.Say("how much is the quorium D test?");
            Expect(rig.Brain.Turns.Count == 1 && !await rig.Get(e => e.KnowsTaiba), $"{rig.Brain.Turns.Count} turns");
        });
    }
}
