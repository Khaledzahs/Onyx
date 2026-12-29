using System.IO;
using System.Text.Json.Nodes;
using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

internal sealed partial class UiChecks
{
    internal sealed partial class Wiring
    {
        /// <summary>"Mark missed command" without a recording: a command is lost at each step on its way, and the mark says which it was.</summary>
        internal sealed class Missed : ICheck
        {
            public string Name => "missed";
            private const string Weather = "what is the weather today", Letter = "write a letter to my landlord";

            private static JsonObject Mark(App app, string where)
            {
                app.Main.MarkMissed();
                var row = (JsonObject)JsonNode.Parse(File.ReadAllLines(Path.Combine(AppLog.Folder, "missed.jsonl"))[^1])!;
                Expect((string)row["lost_at"]! == where, $"lost at {row["lost_at"]}, not at {where}: {row["says"]}\n{row.ToJsonString()}");
                Expect(app.Main.LastMissed?.Says == (string)row["says"]! && (app.Engine.Running || app.Engine.Status == app.Main.LastMissed?.Says), "the owner is not told: " + app.Engine.Status);
                Expect(!row.ToJsonString().Contains("weather") && !row.ToJsonString().Contains("landlord"), "words were kept: " + row.ToJsonString());
                return row;
            }

            public async Task Run(Headless on, string folder)
            {
                await on.Story("missed: Open Mic tells what was too quiet, a voice without words and an engine that failed apart", () => Wired(Notes(), async app =>
                {
                    try
                    {
                    using var s = await Speaker.On(app, true, Weather, "");
                    Expect(app.Main.Test is null, "a recording runs");
                    await Task.Delay(500);
                    Mark(app, "quiet");
                    await s.Say("", 1.2); await Settled(app, 2);
                    Mark(app, "words");
                    app.Ear.Broken = true; await s.Say(Weather, 0.9); await Settled(app, 2); app.Ear.Broken = false;
                    Mark(app, "words");
                    }
                    // The engine is left out now, and the stories share that.
                    finally { SpeechSetup.Retry(SpeechEngine.Parakeet); }
                }));

                await on.Story("missed: a command that was carried out is not called missed, and one mark shows the whole way of it", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather);
                    await s.Say(Weather, 0.9); await Settled(app, 2);
                    Same(new[] { Weather }, Asked(app), "requests");
                    var one = Mark(app, "nowhere")["attempts"]!.AsArray().Single()!;
                    var steps = one["steps"]!.AsArray().Select(x => (string)x!["what"]!).ToList();
                    foreach (var step in new[] { "speech began", "speech paused", "reading", "accepted", "request began", "ai asked", "ai answered", "request ended" }) Expect(steps.Contains(step), $"no “{step}” in " + string.Join(", ", steps));
                    var times = one["steps"]!.AsArray().Where(x => (string)x!["what"]! is "accepted" or "ai asked" or "ai answered").Select(x => (double)x!["s"]!).ToList();
                    Expect(times.SequenceEqual(times.Order()), "the moments are out of order");
                }));

                await on.Story("missed: Push to Talk says that the key was not held, that it was a tap, that the microphone was muted and that a stop took the words", () => Wired(Notes(), async app =>
                {
                    using var s = await Speaker.On(app, false, Weather, Letter);
                    await s.Say(Letter, 1); await Task.Delay(300);
                    Expect(((string)Mark(app, "talkkey")["says"]!).Contains("not held"), "it does not say that the key was up");
                    s.Down(); await Task.Delay(80); s.Up(); await Task.Delay(100);
                    Expect(((string)Mark(app, "talkkey")["says"]!).Contains("only for a moment"), "a tap is not called one");
                    app.Main.SetMuted(true); s.Down(); await Task.Delay(600); s.Up(); await Task.Delay(100);
                    Expect(((string)Mark(app, "input")["says"]!).Contains("muted while you held"), "a hold on a muted microphone is called " + app.Main.LastMissed);
                    app.Main.SetMuted(false); await app.Until(() => app.Main.Microphone.Live, "the microphone after the mute");
                    s.Down(); await s.Say(Weather, 0.6); app.Main.StopAll(); s.Up(); await Task.Delay(500);
                    Expect(((string)Mark(app, "routing")["says"]!).Contains("stopped before"), "a stopped hold is called " + app.Main.LastMissed);
                    Expect(Asked(app).Length == 0, "a request came of it");
                }));

                await on.Story("missed: understood and then failed is a failure of the AI, and every attempt is counted in a row without words", () => Wired(new ScriptedBrain((Func<Turn, string>)(_ => throw new BrainError("no route"))), async app =>
                {
                    using var s = await Speaker.On(app, true, Weather);
                    await s.Say(Weather, 0.9); await Settled(app, 2);
                    Mark(app, "ai");
                    Call(app.Main, "Count", true);
                    var rows = File.ReadAllLines(Path.Combine(AppLog.Folder, "attempts.jsonl"));
                    Expect((string)JsonNode.Parse(rows[^1])!["lost_at"]! == "ai" && !string.Concat(rows).Contains("weather"), "the rows are " + string.Join('\n', rows));
                }));
            }
        }
    }
}
