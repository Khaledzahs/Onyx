using System.Diagnostics;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>"In two minutes say ...": said by itself, at its time, and not after it was called off. The waits are short here, and real.</summary>
internal sealed class TimedChecks : ICheck
{
    public string Name => "timed";

    private const string Hey = "Hey, where are you?";
    private static Task<Rig> Start(Func<Turn, string> plan) => Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), new ScriptedBrain(plan));
    private static string Plan(Turn t, int seconds, string words = Hey) => t.Request.Contains("say", StringComparison.Ordinal) ? $"later {seconds} \"{words}\"\nsay \"OK, I will.\"\ndone" : "say \"It is late.\"\ndone";
    private static int Times(Rig rig, string text) => rig.Told.Count(t => t.Text == text);
    private static Task Comes(Rig rig, string text = Hey) => rig.Until(_ => Times(rig, text) > 0, $"“{text}” to be said");

    public async Task Run(Headless on, string folder)
    {
        await on.Story("it is said by itself once, on time from the owner's last word, though the AI took a while", async () =>
        {
            var brain = new ScriptedBrain(async t => { await Task.Delay(700); return Plan(t, 2); });
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))), brain);
            var clock = Stopwatch.StartNew();
            await rig.Say("in two seconds exactly, say: Hey, where are you?");
            Expect(Times(rig, "OK, I will.") == 1 && Times(rig, Hey) == 0, "told at once: " + string.Join(" | ", rig.Told));
            Expect(rig.Desk.Did.Count == 0, "it did something: " + string.Join(", ", rig.Desk.Did));
            await Comes(rig);
            Expect(clock.ElapsedMilliseconds is > 1900 and < 2600, $"after {clock.ElapsedMilliseconds} ms");
            await Task.Delay(500);
            Expect(Times(rig, Hey) == 1, "said again");
        });

        await on.Story("stop calls it off and says so", async () =>
        {
            using var rig = await Start(t => Plan(t, 2));
            await rig.Say("in two seconds say hey");
            await rig.Say("stop");
            Expect(rig.Told[^1].Text == "OK, I won't say it.", "told " + rig.Told[^1]);
            await Task.Delay(2500);
            Expect(Times(rig, Hey) == 0, "said all the same");
        });

        await on.Story("the AI knows what waits and can call it off", async () =>
        {
            using var rig = await Start(t => t.Request.Contains("changed my mind", StringComparison.Ordinal) ? "later off\nsay \"Dropped it.\"\ndone" : Plan(t, 2));
            await rig.Say("in two seconds say hey");
            await rig.Say("I changed my mind about that sentence");
            Expect(rig.Brain.Turns[^1].Has("These wait: \"Hey, where are you?\" in "), rig.Brain.Turns[^1].Text);
            await Task.Delay(2500);
            Expect(Times(rig, Hey) == 0, "said all the same");
            await rig.Say("what now");
            Expect(!rig.Brain.Turns[^1].Has("later off"), "still told of it");
        });

        await on.Story("a stop that other people in a call say does not call it off", async () =>
        {
            using var rig = await Start(t => Plan(t, 2));
            await rig.Say("in two seconds say hey");
            await rig.Do(e => (e.Nearby, e.Speakers) = (Nearby.Call, true));
            await rig.Say("stop", openMic: true);
            await Comes(rig);
        });

        await on.Story("it waits while the talk key is down and while a question is open", async () =>
        {
            using var rig = await Start(t => t.Request.Contains("which", StringComparison.Ordinal) ? "ask \"The red or the blue one?\"" : Plan(t, 1));
            await rig.Say("in one second say hey");
            await rig.Say("which one is it");
            await Task.Delay(1500);
            Expect(rig.Asked && Times(rig, Hey) == 0, "said into the question");
            await rig.Say("the red one");
            await Comes(rig);
            await rig.Say("in one second say hey again");
            await rig.Do(e => e.BeginListening());
            await Task.Delay(1500);
            Expect(Times(rig, Hey) == 1, "said while the key was down");
            await rig.Do(e => e.EndListening(null));
            await rig.Until(_ => Times(rig, Hey) == 2, "it to be said after the key");
        });

        await on.Story("a question that nobody answers holds it back only for a while, is asked again after it, and a yes to the reminder is none to the question", async () =>
        {
            const string Which = "The red or the blue one?";
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))),
                new ScriptedBrain(t => t.Request.Contains("which", StringComparison.Ordinal) ? $"ask \"{Which}\"" : Plan(t, 1)), limits: Rig.Small with { AskedMs = 1500 });
            await rig.Say("in one second say hey");
            await rig.Say("which one is it");
            await Task.Delay(1500);
            Expect(rig.Asked && Times(rig, Hey) == 0, "said into the question");
            await rig.Until(_ => Times(rig, Hey) == 1, "the reminder in spite of the question", 5);
            var turns = rig.Brain.Turns.Count;
            await rig.Say("ok");
            Expect(rig.Brain.Turns.Count == turns && await rig.Get(e => e.Question) == Which && rig.Told[^1].Text == Which, "the yes went to the question");
            await Task.Delay(Engine.ReadMs(Hey) + 300);
            Expect(Times(rig, Which) == 2, $"asked {Times(rig, Which)} times: " + string.Join(" | ", rig.Told));
            await rig.Say("ok");
            Expect(rig.Brain.Turns.Count > turns, "the yes to the question was lost");
        });

        await on.Story("after the reminder the open question is told again by itself", async () =>
        {
            const string Which = "The red or the blue one?";
            using var rig = await Rig.Start(new FakeDesk(new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor"))),
                new ScriptedBrain(t => t.Request.Contains("which", StringComparison.Ordinal) ? $"ask \"{Which}\"" : Plan(t, 1)), limits: Rig.Small with { AskedMs = 300 });
            await rig.Say("in one second say hey");
            await rig.Say("which one is it");
            await Comes(rig);
            await rig.Until(_ => rig.Told[^1].Text == Which, "the question again", 6);
        });

        await on.Story("the voice says it though somebody talks on, and a newer answer does not take its place", async () =>
        {
            using var rig = await Start(t => Plan(t, 1));
            var mouth = new NotifyChecks.Mouth(); var talking = false; Voice voice = null!;
            await rig.Do(e => voice = new Voice(e, new Settings(), mouth, () => Volatile.Read(ref talking), _ => { }, mostMs: 400));
            await rig.Say("in one second say hey");
            Volatile.Write(ref talking, true);
            await Comes(rig);
            await rig.Say("what time is it");
            await rig.Until(_ => mouth.Said.Contains(Hey), "the voice to say it, but it said " + string.Join(" | ", mouth.Said));
            await rig.Do(_ => voice.Dispose());
        });

        await on.Story("the voice waits with it for the end of a request that is longer than an answer waits", async () =>
        {
            using var rig = await Start(t => Plan(t, 1));
            var mouth = new NotifyChecks.Mouth(); var talking = false; Voice voice = null!;
            await rig.Do(e => voice = new Voice(e, new Settings(), mouth, () => Volatile.Read(ref talking), _ => { }, mostMs: 300));
            await rig.Say("in one second say hey");
            Volatile.Write(ref talking, true);
            await Comes(rig);
            await Task.Delay(900);
            Expect(!mouth.Said.Contains(Hey), "it was said into the owner's request");
            Volatile.Write(ref talking, false);
            await rig.Until(_ => mouth.Said.Contains(Hey), "the voice to say it after the request");
            await rig.Do(_ => voice.Dispose());
        });

        await on.Story("a reminder for a day or for every day is there after a new start, and a bare stop leaves it alone", async () =>
        {
            var plan = (Turn t) => t.Request.Contains("garage") ? $"later {DateTime.Today.AddDays(1):yyyy-MM-dd} 09:00 \"Call the garage\"\nlater daily 07:30 \"Good morning\"\nsay \"OK.\"\ndone"
                : t.Request.Contains("forget") ? "later off \"call the garage\"\nsay \"Dropped.\"\ndone" : t.Request.Contains("minutes") ? "later 600 \"Tea\"\ndone" : "say \"Fine.\"\ndone";
            static string All(Engine e) => string.Join(" | ", e.Reminders.Select(r => $"{r.Text} {r.Due:HH:mm} {r.Daily}"));
            using (var rig = await Start(plan))
            {
                await rig.Say("remind me tomorrow at nine to call the garage and say good morning every day at half past seven");
                await rig.Say("stop");
                await rig.Say("in ten minutes say tea");
                Expect(await rig.Get(e => e.Reminders.Count) == 3, "before the new start: " + await rig.Get(All));
            }
            using (var rig = await Start(plan))
            {
                await rig.Do(e => e.Recalls());
                var all = await rig.Get(All);
                Expect(all.Contains("Call the garage 09:00 False") && all.Contains("Good morning 07:30 True") && all.Contains("Tea "), "after the new start: " + all);
                await rig.Say("what is planned");
                Expect(rig.Brain.Turns[^1].Has("\"Good morning\" every day at 07:30"), rig.Brain.Turns[^1].Text);
                await rig.Say("forget the one about the car");
                Expect(!(await rig.Get(All)).Contains("garage"), "it is still there: " + await rig.Get(All));
            }
            using (var rig = await Start(plan)) { await rig.Do(e => e.Recalls()); Expect(!(await rig.Get(All)).Contains("garage") && (await rig.Get(All)).Contains("Good morning"), "after the third start: " + await rig.Get(All)); }
        });

        await on.Story("a reminder that came due while Onyx was off is said at the next start, an old one is not, and one for every day waits for its time", async () =>
        {
            var file = System.IO.Path.Combine(Settings.LocalFolder, "memory", "reminders.bin");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            var all = new[] { new Engine.Reminder("Missed", DateTime.Now.AddMinutes(-20), false), new("Too old", DateTime.Now.AddDays(-2), false), new("Each day", DateTime.Now.AddMinutes(-20), true), new("Soon", DateTime.Now.AddSeconds(1.5), false) };
            System.IO.File.WriteAllBytes(file, System.Security.Cryptography.ProtectedData.Protect(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(all), null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
            using var rig = await Start(_ => "done");
            await rig.Do(e => e.Recalls());
            await Comes(rig, "Missed"); await Comes(rig, "Soon");
            Expect(Times(rig, "Too old") == 0 && Times(rig, "Each day") == 0 && Times(rig, "Soon") == 1, string.Join(" | ", rig.Told));
            Expect(await rig.Get(e => e.Reminders is [{ Text: "Each day" } one] && one.Due > DateTime.Now), "what is left is wrong");
        });

        await on.Story("a reminder waits while nobody can hear it, and is still on the disk then", async () =>
        {
            using var rig = await Start(t => Plan(t, 1));
            var away = true;
            await rig.Do(e => e.Nobody = () => Volatile.Read(ref away));
            await rig.Say("in one second say hey");
            await Task.Delay(1800);
            Expect(Times(rig, Hey) == 0 && await rig.Get(e => e.Reminders.Count) == 1, "told to an empty room");
            Volatile.Write(ref away, false);
            await Comes(rig);
            await Task.Delay(400);
            Expect(Times(rig, Hey) == 1, "said again");
        });

        await on.Story("calling off the short one leaves the one for a day, and a daily one is said once", async () =>
        {
            using var rig = await Start(t => t.Request.Contains("tea") ? "later 100 \"Tea\"\ndone" : "later off\ndone");
            await rig.Do(e =>
            {
                var all = (System.Collections.IList)typeof(Engine).GetField("timed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(e)!;
                var day = new Engine.Reminder("Garage", DateTime.Now.AddDays(2), false); var each = new Engine.Reminder("Each day", DateTime.Now.AddMilliseconds(1500), true);
                foreach (var one in new[] { day, each }) { all.Add(one); typeof(Engine).GetMethod("SayInTime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(e, new object[] { one }); }
            });
            await rig.Say("in a hundred seconds say tea");
            await rig.Say("forget that in a minute thing");
            Expect(await rig.Get(e => string.Join(",", e.Reminders.Select(r => r.Text).Order())) == "Each day,Garage", "left: " + await rig.Get(e => string.Join(",", e.Reminders.Select(r => r.Text))));
            await Comes(rig, "Each day");
            await Task.Delay(500);
            Expect(Times(rig, "Each day") == 1 && await rig.Get(e => e.Reminders.Count) == 2, "said " + Times(rig, "Each day") + " times");
        });

        await on.Story("a stop while a reminder waits for its turn to be spoken does not lose it", async () =>
        {
            using var rig = await Start(t => "say \"Fine.\"\ndone");
            var mouth = new NotifyChecks.Mouth(); var talking = true; Voice voice = null!;
            await rig.Do(e => voice = new Voice(e, new Settings(), mouth, () => Volatile.Read(ref talking), _ => { }, mostMs: 3000));
            await rig.Do(e =>
            {
                var one = new Engine.Reminder(Hey, DateTime.Now, false);
                ((System.Collections.IList)typeof(Engine).GetField("timed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(e)!).Add(one);
                typeof(Engine).GetMethod("SayInTime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(e, new object[] { one });
            });
            await Comes(rig);
            await rig.Do(e => e.Stop());
            Volatile.Write(ref talking, false);
            await rig.Until(_ => mouth.Said.Contains(Hey), "the voice to say it after the stop");
            await rig.Do(_ => voice.Dispose());
        });

        await on.Story("the next time of a daily one is today or tomorrow", () =>
        {
            var noon = new DateTime(2026, 12, 31, 12, 0, 0);
            Expect(Engine.Following(new(13, 0, 0), noon) == noon.AddHours(1) && Engine.Following(new(12, 0, 0), noon) == noon.AddDays(1) && Engine.Following(new(7, 30, 0), noon) == new DateTime(2027, 1, 1, 7, 30, 0), "wrong");
            return Task.CompletedTask;
        });
    }
}
