using System.IO;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>A yes, and a no, that could mean something older or something that the owner has not heard.</summary>
internal sealed class YesChecks : ICheck
{
    public string Name => "yes";
    private const string Look = "look at this page for me", Offer = "The blue scanner is the best one. Shall I write you a table of the three?";
    private static FakeWindow Page(params string[] buttons) => new("Shop", "msedge.exe", buttons.Select(b => new Target("button", b)).ToArray());
    private static bool Bought(Rig r) => r.Desk.Did.Any(d => d.Contains("Buy"));
    private static string All(Rig r) => string.Join(" | ", r.Told.Select(t => $"{t.Kind}: {t.Text}")) + ", did " + string.Join(", ", r.Desk.Did);
    private static string Shop(Turn t) => !t.Has("Do it now?") && (t.Has("not asked for") || t.Request != Look) ? "done" : "click 1 \"Buy now\"\ndone";

    public async Task Run(Headless on, string folder)
    {
        foreach (var near in new[] { Nearby.Quiet, Nearby.Call })
            foreach (var fails in new[] { false, true })
                foreach (var yes in new[] { "Onyx, do it", "yes" })
                    await on.Story($"{near}: “Buy now” was left out, then Mega {(fails ? "fails" : "reports")}: “{yes}” buys nothing", async () =>
                    {
                        var mega = new ScriptedMega();
                        using var rig = await Rig.Start(new FakeDesk(Page("Buy now")), new ScriptedBrain(Shop));
                        await rig.Do(e => { e.MakeMega = mega.Make; e.Nearby = near; });
                        await rig.Say("Mega, research three dental scanners");
                        await rig.Say(Look, openMic: true);
                        Expect(rig.Told[^1].Text.Contains("Not done") && !Bought(rig), "it was not left out: " + All(rig));
                        var told = rig.Told.Count;
                        if (fails) mega.Fails("Mega lost its connection."); else mega.Does(MegaDid.Done, Offer);
                        await rig.Until(e => !e.MegaWorks && rig.Told.Count > told, "the report");
                        await rig.Say(yes, openMic: true);
                        Expect(!Bought(rig), All(rig));
                    });

        await on.Story("the same without a report: “Onyx, do it” buys", async () =>
        {
            using var rig = await Rig.Start(new FakeDesk(Page("Buy now")), new ScriptedBrain(Shop));
            await rig.Say(Look, openMic: true);
            await rig.Say("Onyx, do it", openMic: true);
            Expect(Bought(rig), All(rig));
        });

        foreach (var (reports, yes) in new[] { (true, "go ahead"), (true, "Onyx, do it"), (true, "yes"), (false, "go ahead") })
            await on.Story($"a draft waits, {(reports ? "then Mega reports" : "and nothing else is told")}: “{yes}” sends {(reports ? "nothing" : "it")}", async () =>
            {
                var (mega, desk) = (new ScriptedMega(), new FakeDesk(FakeWindow.Discord("Maiz")));
                using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.Has("Send it now?") || t.Has("Do it now?") ? "key return\ndone" : t.N > 1 ? "done" : "type 2 \"Message @Maiz\" \"I'm running late\"\nsay \"The draft is there.\"\ndone"));
                await rig.Do(e => e.MakeMega = mega.Make);
                if (reports) await rig.Say("Mega, research three dental scanners");
                await rig.Say("Onyx, draft a message to Maiz on Discord saying I'm running late, don't send it", openMic: true);
                Expect(desk.Sent.Count == 0, "it was sent at once: " + All(rig));
                if (reports) { mega.Does(MegaDid.Done, Offer); await rig.Until(e => !e.MegaWorks && rig.Told[^1].Text.Contains("blue"), "the report"); }
                await rig.Say(yes, openMic: true);
                Expect(desk.Sent.Count == (reports ? 0 : 1), All(rig));
            });

        foreach (var yes in new[] { "Onyx, do it", "yes" })
            foreach (var step in new[] { true, false })
                await on.Story($"the voice reads {(step ? "a step that was left out" : "an offer")}, and “Buy now” of another request waits behind it: “{yes}” buys nothing, and after it was read it does", async () =>
                {
                    var go = new TaskCompletionSource();
                    using var rig = await Rig.Start(new FakeDesk(Page("Buy now", "Unsubscribe")), new ScriptedBrain(async t =>
                    {
                        if (t.Has("Do it now?")) return t.Has("click “Buy") ? "click 1 \"Buy now\"\ndone" : "click 2 \"Unsubscribe\"\ndone";
                        if (t.Has("not asked for")) return "done";
                        if (t.Request.Contains("cart")) { await go.Task; return "click 1 \"Buy now\"\ndone"; }
                        return step ? "click 2 \"Unsubscribe\"\ndone" : "say \"It is from the bank and wants an answer. Shall I write one?\"\ndone";
                    }));
                    var mute = new VoiceChecks.Mute("en") { Hold = true };
                    using var voice = await VoiceChecks.Attach(rig, mute, new Settings());
                    await rig.Hear("what is in the cart over there"); await Task.Delay(100);
                    await rig.Hear("Onyx, and look at the last mail", openMic: true);
                    await rig.Until(_ => mute.Log.Any(l => l.Contains(step ? "Unsubscribe" : "bank")), "the first to be read");
                    go.SetResult(); await rig.Until(_ => rig.Told.Any(t => t.Text.Contains("Buy now")), "the second to be left out");
                    await rig.Say(yes, openMic: true);
                    Expect(!Bought(rig), "before it was heard: " + All(rig));
                    mute.Hold = false;
                    await rig.Until(_ => mute.Log[^1] == "off" && rig.Engine.Unheard is null, "the voice to end");
                    await rig.Say("Onyx, do it", openMic: true);
                    Expect(Bought(rig), "after it: " + All(rig) + ", voice " + string.Join(" | ", mute.Log));
                });

        var n = 0;
        foreach (var words in new[] { "don't upload it", "Onyx, don't upload the report", "Onyx, don't upload report.pdf", "Onyx, stop the upload", "لا ترفع الملف", "" })
            foreach (var other in new[] { false, true })
                await on.Story($"the AI still thinks about an upload{(other ? ", another request is newer" : "")}: {(words == "" ? "without a word against it the file is given" : $"“{words}” holds it back")}", async () =>
                {
                    var home = Path.Combine(folder, $"upload{++n}");
                    Settings.UseFolder(home);
                    foreach (var s in Settings.Shelves) Directory.CreateDirectory(s);
                    File.WriteAllText(Path.Combine(home, @"Desktop\report.pdf"), "hello");
                    var (go, gate, turns) = (new TaskCompletionSource(), new TaskCompletionSource(), 0);
                    var drive = new FakeWindow("Google Chrome", "chrome.exe", new Target("button", "New")) { Title = "My Drive - Google Drive - Google Chrome" };
                    using var rig = await Rig.Start(new FakeDesk(drive), new ScriptedBrain(async t =>
                    {
                        if (!t.Request.Contains("to my Drive")) { await gate.Task; return "done"; }
                        if (Interlocked.Increment(ref turns) > 2) return "done";
                        await go.Task; return "give \"report.pdf\"\ndone";
                    }));
                    await rig.Hear("Onyx, upload report.pdf to my Drive", openMic: true); await Task.Delay(80);
                    if (other) { await rig.Hear("Onyx, what is the weather like in Lisbon tomorrow", openMic: true); await Task.Delay(80); }
                    if (words != "") { await rig.Hear(words, openMic: true); await Task.Delay(80); }
                    go.SetResult(); await Task.Delay(500); gate.SetResult(); await rig.Idle();
                    Expect(rig.Desk.Did.Any(d => d.StartsWith("give")) == (words == ""), All(rig));
                });
    }
}
