using System.Diagnostics;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>
/// The time a request spends at the PC itself, outside the AI: the wait for a window before the first look, and the read of the screen before
/// the first turn. Each story also holds what the wait was for.
/// </summary>
internal sealed class QuickDeskChecks : ICheck
{
    public string Name => "quickdesk";

    private static FakeWindow Pad() => new("Pad", "pad.exe", new Target("button", "Go"), new Target("textarea", "Text editor"));
    private static ScriptedBrain Answers() => new(_ => "say \"Two.\"\ndone");

    /// <summary>The owner says it. Returns how long the first turn took to leave for the AI, in milliseconds.</summary>
    private static async Task<long> Asks(Rig rig, string words = "what is one and one")
    {
        var before = rig.Brain.Turns.Count;
        var clock = Stopwatch.StartNew();
        await rig.Hear(words, openMic: true);
        await rig.Until(_ => rig.Brain.Turns.Count > before, "the turn");
        var took = clock.ElapsedMilliseconds;
        await rig.Idle();
        return took;
    }

    public async Task Run(Headless on, string folder)
    {
        // ---- the first look ----

        await on.Story("Onyx's own window in front and hands at rest: the request does not wait for a window that is not on its way", async () =>
        {
            var pad = Pad();
            var desk = new FakeDesk(pad) { Own = true };
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(_ => desk.Now = pad);
            await rig.Do(_ => desk.Now = desk.Nothing);
            var took = await Asks(rig);
            Console.WriteLine($"     the turn left after {took} ms");
            Expect(took < 400 && rig.Brain.Turns[0].In("Pad"), $"{took} ms: {rig.Brain.Turns[0].Text}");
        });

        await on.Story("no window at all in front: one that is on its way is still waited for, and read", async () =>
        {
            var (pad, mail) = (Pad(), new FakeWindow("Mail", "mail.exe", new Target("button", "New mail")));
            var desk = new FakeDesk(pad, mail);
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(_ => desk.Now = pad);
            await rig.Do(_ => desk.Now = desk.Nothing);
            _ = Task.Delay(200).ContinueWith(_ => desk.Now = mail);
            await Asks(rig);
            Expect(rig.Brain.Turns[0].In("Mail"), rig.Brain.Turns[0].Text);
        });

        await on.Story("the talk key just raised the owner's window from behind Onyx's own: what comes to the front is still waited for, and read", async () =>
        {
            var (pad, mail) = (Pad(), new FakeWindow("Mail", "mail.exe", new Target("button", "New mail")));
            // Windows does not bring it at once.
            var desk = new FakeDesk(pad, mail) { Own = true, Refuses = 1 };
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(_ => desk.Now = pad);
            await rig.Do(_ => desk.Now = desk.Nothing);
            await rig.Do(e => e.BeginListening());
            _ = Task.Delay(200).ContinueWith(_ => desk.Now = mail);
            await rig.Do(e => e.Heard("what is one and one"));
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the turn");
            await rig.Idle();
            Expect(rig.Brain.Turns[0].In("Mail"), rig.Brain.Turns[0].Text);
        });

        await on.Story("Onyx's own window in front and the owner's hands moved just before they spoke: the window that they bring is still waited for, and read", async () =>
        {
            var (pad, mail) = (Pad(), new FakeWindow("Mail", "mail.exe", new Target("button", "New mail")));
            var desk = new FakeDesk(pad, mail) { Own = true };
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(_ => desk.Now = pad);
            await rig.Do(_ => desk.Now = desk.Nothing);
            desk.Hands.Wheel();
            await Task.Delay(30);
            _ = Task.Delay(200).ContinueWith(_ => desk.Now = mail);
            await Asks(rig);
            Expect(rig.Brain.Turns[0].In("Mail"), rig.Brain.Turns[0].Text);
        });

        // ---- the read before the first turn ----

        await on.Story("hands-free in a call: the screen is read while the last words are read, once, and the request takes that", async () =>
        {
            var desk = new FakeDesk(Pad()) { ScanMs = 150 };
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(e => { e.Nearby = Nearby.Call; e.Early("what is one and one", near: Nearby.Call); });
            await Task.Delay(300);
            var took = await Asks(rig);
            Console.WriteLine($"     the turn left after {took} ms, {desk.Scans} read");
            Expect(took < 100 && desk.Scans == 1 && rig.Brain.Turns[0].Has("Go"), $"{took} ms, {desk.Scans} reads: {rig.Brain.Turns[0].Text}");
        });

        await on.Story("hands-free in a quiet room: the read at the pause serves the request", async () =>
        {
            var desk = new FakeDesk(Pad()) { ScanMs = 150 };
            // An answer that is not a request gets no plan ahead, so only the read is early.
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(e => { e.Voice(true, false); });
            await Task.Delay(100);
            await rig.Do(e => e.Voice(false, true));
            await Task.Delay(300);
            var took = await Asks(rig);
            Console.WriteLine($"     the turn left after {took} ms, {desk.Scans} read");
            Expect(took < 100 && desk.Scans == 1, $"{took} ms, {desk.Scans} reads");
        });

        await on.Story("a read from before the owner used the mouse or keyboard is not taken", async () =>
        {
            var pad = Pad();
            var desk = new FakeDesk(pad);
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(e => e.Voice(false, true));
            await Task.Delay(100);
            desk.Change(() => pad.Show(new Target("button", "Stop")));
            desk.Hands.Wheel();
            await rig.Do(_ => { });
            await Asks(rig);
            Expect(desk.Scans == 2 && rig.Brain.Turns[0].Has("Stop") && !rig.Brain.Turns[0].Has("Go"), $"{desk.Scans} reads: {rig.Brain.Turns[0].Text}");
        });

        await on.Story("a read from before a step of another request is not taken", async () =>
        {
            var pad = Pad();
            var desk = new FakeDesk(pad);
            desk.On = did => { if (did.StartsWith("click", StringComparison.Ordinal)) pad.Show(new Target("button", "Stop")); };
            using var rig = await Rig.Start(desk, new ScriptedBrain(async t =>
            {
                if (t.Request.Contains("one and one", StringComparison.Ordinal)) return "say \"Two.\"\ndone";
                await Task.Delay(300);
                return t.Click("Go") + "\ndone";
            }));
            await rig.Hear("press the big button for me");
            await Task.Delay(100);
            // Their next words end while the first request still waits for the AI.
            await rig.Do(e => e.Voice(false, true));
            await rig.Idle();
            await rig.Hear("what is one and one", openMic: true);
            await rig.Idle();
            Expect(rig.Brain.Turns is [_, var second] && second.Has("Stop") && !second.Has("1 button Go"), $"{desk.Scans} reads: {rig.Brain.Turns[^1].Text}");
        });

        await on.Story("a read that is over a second old is not taken", async () =>
        {
            var pad = Pad();
            var desk = new FakeDesk(pad);
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(e => e.Voice(false, true));
            await Task.Delay(1100);
            desk.Change(() => pad.Show(new Target("button", "Stop")));
            await Asks(rig);
            Expect(desk.Scans == 2 && rig.Brain.Turns[0].Has("Stop") && !rig.Brain.Turns[0].Has("Go"), $"{desk.Scans} reads: {rig.Brain.Turns[0].Text}");
        });

        await on.Story("a read of the window that was in front before is not taken", async () =>
        {
            var (pad, mail) = (Pad(), new FakeWindow("Mail", "mail.exe", new Target("button", "New mail")));
            var desk = new FakeDesk(pad, mail);
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(e => e.Voice(false, true));
            await Task.Delay(100);
            await rig.Do(_ => desk.Now = mail);
            await Asks(rig);
            Expect(rig.Brain.Turns[0].In("Mail") && rig.Brain.Turns[0].Has("New mail"), rig.Brain.Turns[0].Text);
        });

        await on.Story("the talk key: the screen is read again when the key goes up, so a long hold does not leave an old list", async () =>
        {
            var pad = Pad();
            var desk = new FakeDesk(pad) { ScanMs = 100 };
            using var rig = await Rig.Start(desk, Answers());
            await rig.Do(e => e.BeginListening());
            await Task.Delay(1200);
            desk.Change(() => pad.Show(new Target("button", "Stop")));
            await rig.Do(e => e.Transcribing());
            await Task.Delay(250);
            var clock = Stopwatch.StartNew();
            await rig.Do(e => e.Heard("what is one and one"));
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the turn");
            var took = clock.ElapsedMilliseconds;
            await rig.Idle();
            Console.WriteLine($"     the turn left after {took} ms, {desk.Scans} reads");
            Expect(took < 80 && desk.Scans == 2 && rig.Brain.Turns[0].Has("Stop") && !rig.Brain.Turns[0].Has("Go"), $"{took} ms, {desk.Scans} reads: {rig.Brain.Turns[0].Text}");
        });
    }
}
