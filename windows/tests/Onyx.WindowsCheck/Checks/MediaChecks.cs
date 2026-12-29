using Onyx.App;
using Onyx.Core;
using static Onyx.WindowsCheck.Headless;

namespace Onyx.WindowsCheck;

/// <summary>Video, music and volume without the AI: the right player, never a switch, and how long it takes from the last word to the order.</summary>
internal sealed class MediaChecks : ICheck
{
    public string Name => "media";

    private const string Tube = "Quiet film - YouTube" + Pages.Edge;
    private static FakeWindow Edge(string title, params Target[] shows) => new("Microsoft Edge", "msedge.exe", shows.Prepend(new Target("button", "Reload")).ToArray()) { Title = title };
    private static readonly Player Film = new("msedge", "Quiet film", true, 100, 6000, true), Song = new("spotify", "A song", true, 10, 200, true, true, true);

    /// <summary>A film in the browser in front and a song in Spotify behind it. Both play.</summary>
    private static FakeDesk Desk(string title = Tube) => new(Edge(title), new FakeWindow("Spotify", "Spotify.exe", new Target("button", "Play")), new FakeWindow("Notepad", "notepad.exe", new Target("textarea", "Text editor")))
    {
        Plays = { Song, Film }, Volumes = { ["msedge"] = (80, false), ["spotify"] = (60, false) },
    };

    private static readonly List<int> times = new();

    /// <summary>The owner says these one after the other. Every one runs without a turn of the AI.</summary>
    private static async Task Talk(FakeDesk desk, params (string Words, string[] Did, string Line)[] talk)
    {
        using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "say \"From the AI.\"\ndone"));
        var before = 0;
        foreach (var (words, did, line) in talk)
        {
            var row = await LogRows.Say(rig, words, 0, t => new Times(t, t, t, t, t, true));
            Same(did, desk.Did.Skip(before), $"steps of “{words}”");
            before = desk.Did.Count;
            Expect(rig.Brain.Turns.Count == 0, $"“{words}” went to the AI");
            Expect(row["lane"].GetString() == "instant", $"lane of “{words}”: {row["lane"]}");
            Same(new[] { line }, rig.Shown.TakeLast(1), $"pill of “{words}”");
            if (did.Length > 0) times.Add(row.Number("acted_ms"));
        }
    }

    /// <summary>The AI gets these words, and nothing was touched before.</summary>
    private static async Task Asks(FakeDesk desk, string words, string why, bool openMic = false, Nearby near = Nearby.Quiet)
    {
        using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
        await rig.Do(e => e.Nearby = near);
        await rig.Say(words, openMic);
        Same(Array.Empty<string>(), desk.Did, $"steps of “{words}”");
        Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} turns for “{words}”");
        Same(new[] { why }, new[] { LogRows.All()[^1]["local"].GetString() }, $"why “{words}” went to the AI");
    }

    private static string[] Did(params string[] did) => did;

    public async Task Run(Headless on, string folder)
    {
        await on.Story("skipping, going back and going to a time, each from where the one before ended", () => Talk(Desk(),
            ("Skip like 30 seconds.", Did("Seek msedge 130"), "Edge at 2:10"), ("another 30 seconds", Did("Seek msedge 160"), "Edge at 2:40"), ("more", Did("Seek msedge 190"), "Edge at 3:10"),
            ("Pause, go back a minute.", Did("Pause msedge", "Seek msedge 130"), "Edge at 2:10"), ("Go to minute seventy.", Did("Seek msedge 4200"), "Edge at 1:10:00"), ("Go to nine thirty-five.", Did("Seek msedge 575"), "Edge at 9:35"),
            ("Get to minute 52", Did("Seek msedge 3120"), "Edge at 52:00"), ("رجع دقيقة", Did("Seek msedge 3060"), "Edge at 51:00"), ("روح للدقيقة ٥٢", Did("Seek msedge 3120"), "Edge at 52:00"), ("go to minute 200", Did(), "It is only 1:40:00 long"),
            ("go back 2 hours", Did("Seek msedge 0"), "Edge at 0:00")));

        await on.Story("the volume of the PC, then of the video, then numbers alone", () => Talk(Desk(),
            ("Turn up the volume a little bit.", Did("key volumeup"), "PC volume up"), ("Volume of the video.", Did("volume PC 50", "volume msedge 85"), "Edge volume 85%"), ("Like 70%.", Did("volume msedge 70"), "Edge volume 70%"),
            ("Make it thirty-five.", Did("volume msedge 35"), "Edge volume 35%"), ("Put 20%", Did("volume msedge 20"), "Edge volume 20%"), ("a little more", Did("volume msedge 25"), "Edge volume 25%"),
            ("Make the video 10% volume", Did("volume msedge 10"), "Edge volume 10%"), ("volume of Spotify 40", Did("volume spotify 40"), "Spotify volume 40%"), ("خليه ٣٥", Did("volume spotify 35"), "Spotify volume 35%"),
            ("turn up the volume", Did("key volumeup"), "PC volume up"), ("mute the video", Did("mute msedge"), "Edge muted"), ("volume down", Did("key volumedown"), "PC volume down")));

        await on.Story("a number alone is the PC's volume, and right after one the same one's", () => Talk(Desk(), ("volume 35", Did("volume PC 35"), "PC volume 35%"), ("a bit more", Did("volume PC 40"), "PC volume 40%"), ("turn on the sound", Did("unmute PC"), "PC not muted")));

        await on.Story("pause and play say what they mean: said twice they do nothing the second time", () => Talk(Desk(),
            ("Pause the video on YouTube.", Did("Pause msedge"), "Edge paused"), ("pause the video on YouTube", Did(), "Edge is paused already"), ("pause the video", Did(), "Edge is paused already"), ("resume the video", Did("Play msedge"), "Edge plays"),
            ("play the video", Did(), "Edge is playing already"), ("وقف الفيديو", Did("Pause msedge"), "Edge paused"), ("pause the music", Did("Pause spotify"), "Spotify paused"), ("stop the music", Did(), "Spotify is paused already")));

        await on.Story("the wrong one was paused: “it's not paused” pauses the other one and starts nothing", async () =>
        {
            var desk = Desk();
            desk.Plays[0] = Song with { Playing = false };
            await Talk(desk, ("next song", Did("Next spotify"), "Next"), ("Now pause it.", Did("Pause msedge"), "Edge paused"));
            desk = Desk("Mail" + Pages.Edge);
            await Talk(desk, ("pause Spotify", Did("Pause spotify"), "Spotify paused"), ("It's not paused.", Did("Pause msedge"), "Edge paused"), ("pause it", Did(), "Edge is paused already"));
        });

        await on.Story("two play and nothing tells which one: the AI decides, and nobody was paused", async () =>
        {
            var mail = "Mail" + Pages.Edge;
            await Asks(Desk(mail), "pause", "no_player");
            await Asks(Desk(mail), "skip 30 seconds", "no_player");
            // Something plays in the browser, and no window or tab says that it is YouTube.
            await Asks(Desk(mail), "pause the video on YouTube", "no_player");
            await Asks(Desk("Another film - YouTube" + Pages.Edge), "pause the video on YouTube", "no_player");
            await Asks(Desk(mail), "go to 9:35 on YouTube", "no_player");
            var desk = Desk();
            desk.Plays.Clear();
            await Asks(desk, "pause the music", "no_player");
            // It has no place to go to, such as a live stream.
            desk = Desk();
            desk.Plays[1] = Film with { End = 0, Seeks = false };
            await Asks(desk, "skip 30 seconds", "no_player");
            desk = Desk("Quiet film - Netflix" + Pages.Edge);
            await Asks(desk, "skip 30 seconds", "no_player");
        });

        await on.Story("a video in a tab behind another one is found by the name of its tab", async () =>
        {
            var desk = new FakeDesk(Edge("Mail" + Pages.Edge, new Target("tab", "Mail"), new Target("tab", "Quiet film - YouTube - Audio playing"))) { Plays = { Song, Film } };
            await Talk(desk, ("pause the video on YouTube", Did("Pause msedge"), "Edge paused"));
        });

        await on.Story("a player that takes the order and does nothing: the AI hears of it", async () =>
        {
            var desk = Desk();
            desk.Lazy = true;
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("pause the video");
            Same(Did("Pause msedge"), desk.Did, "steps");
            Expect(rig.Brain.Turns.Count == 1 && rig.Brain.Turns[0].Has("it does not show that it did"), "what the AI reads");
        });

        await on.Story("a film or a call can pause and quieten, and nothing louder without the name", async () =>
        {
            foreach (var near in new[] { Nearby.Sound, Nearby.Call })
            {
                foreach (var (words, did) in new[] { ("pause the video", "Pause msedge"), ("skip 30 seconds", "Seek msedge 130"), ("volume down", "key volumedown"), ("make the video 10% volume", "volume msedge 10"), ("Onyx, turn up the volume", "key volumeup"), ("Onyx, make the video 90% volume", "volume msedge 90") })
                {
                    var desk = Desk();
                    using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
                    await rig.Do(e => e.Nearby = near);
                    await rig.Say(words, true);
                    Same(Did(did), desk.Did, $"steps of “{words}”");
                    Expect(rig.Brain.Turns.Count == 0, $"“{words}” went to the AI");
                }
                foreach (var words in new[] { "turn up the volume", "make the video 90% volume", "make the video louder", "resume the video", "pause", "make the screen big", "play lo-fi beats on YouTube", "search for cats", "open the first video" }) await Asks(Desk(), words, "near", true, near);
            }
        });

        await on.Story("beside a job of the AI a player obeys at once, and the job goes on", async () =>
        {
            var desk = Desk();
            var go = new TaskCompletionSource();
            using var rig = await Rig.Start(desk, new ScriptedBrain(async t => { if (t.N == 1) await go.Task; return t.N == 1 ? "look" : "done"; }));
            await rig.Hear("write a poem about rain");
            await rig.Until(_ => rig.Brain.Turns.Count == 1, "the first turn");
            foreach (var (words, did) in new[] { ("pause the video", "Pause msedge"), ("pause", "Pause spotify"), ("go back a minute", "Seek msedge 40"), ("make the video 30% volume", "volume msedge 30") })
            {
                await rig.Hear(words);
                await rig.Until(_ => desk.Did.Count > 0 && desk.Did[^1] == did, $"“{words}”: {did}, did {string.Join(", ", desk.Did)}");
            }
            go.SetResult();
            await rig.Idle();
            Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has("Edge paused"), $"{rig.Brain.Turns.Count} turns");
        });

        await on.Story("“make the screen big” presses F once, and only where F does that", async () =>
        {
            FakeDesk Filling(string title)
            {
                var desk = Desk(title);
                desk.On = did => { if (did is "key f" or "key escape") desk.Now.Rect = did == "key f" ? new(0, 0, 1920, 1080) : new(0, 0, 1200, 900); };
                return desk;
            }
            await Talk(Filling(Tube), ("Make the screen big.", Did("key f"), "Full screen"), ("full screen", Did(), "It is full screen already"), ("make the screen small", Did("key escape"), "Left full screen"), ("exit full screen", Did(), "It is not full screen"));
            await Asks(Filling("Mail" + Pages.Edge), "make the screen big", "no_player");
            // The keyboard is in the search box: an F would be written there.
            var typing = Filling(Tube);
            typing.Now.Shows.Add(new("search", "Search")); typing.Now.Focus = typing.Now.Shows[^1];
            await Asks(typing, "make the screen big", "no_player");
        });

        await on.Story("“play X on YouTube” opens the first real result, or the results when the page does not come", async () =>
        {
            var desk = Desk();
            desk.Page = "{\"adSlotRenderer\":{}},{\"videoRenderer\":{\"videoId\":\"abcdefghi-_\",\"title\"";
            await Talk(desk, ("Play lo-fi beats on YouTube.", Did("shell https://www.youtube.com/watch?v=abcdefghi-_"), "Playing the first result"));
            Same(new[] { "lo-fi beats" }, desk.Asked, "what was looked up");
            desk = Desk();
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            await rig.Say("Play lo-fi beats on YouTube.");
            Same(Did("shell https://www.youtube.com/results?search_query=lo-fi%20beats"), desk.Did, "steps without the page");
            Expect(rig.Brain.Turns.Count == 1, $"{rig.Brain.Turns.Count} turns");
        });

        await on.Story("“search for X” is the site in front, and “open the first video” its first one that is no advertisement", async () =>
        {
            Target Link(string label) => new("link", label);
            FakeDesk Results(string title) => new(Edge(title, new Target("search", "Search"), Link("Home"), Link("Sponsored Fast cars 30 seconds"), Link("Rice in ten minutes 10 minutes, 4 seconds"), Link("Some channel"), Link("Fried rice at home 1 hour, 2 minutes"))) { Plays = { Film } };
            var page = "rice - YouTube" + Pages.Edge;
            await Talk(Results(page), ("search for old cars", Did("shell https://www.youtube.com/results?search_query=old%20cars"), "Searching youtube"));
            await Talk(Results(page), ("Open the first video.", Did("click Rice in ten minutes 10 minutes, 4 seconds"), "Open the first video."));
            await Talk(Results(page), ("open the fried rice video from the recommendations", Did("click Fried rice at home 1 hour, 2 minutes"), "open the fried rice video from the recommendations"));
            await Talk(Results(page), ("افتح أول فيديو", Did("click Rice in ten minutes 10 minutes, 4 seconds"), "افتح أول فيديو"));
            await Asks(Results(page), "open the rice video", "no_label");
            await Asks(Results(page), "open his latest video", "no_app");
            await Asks(Results("Mail" + Pages.Edge), "search for old cars", "none");
            await Asks(Results("Mail" + Pages.Edge), "open the first video", "no_app");
        });

        await on.Story("“go to Spotify and play some music” opens it and plays, and “أوبن يوتيوب” opens YouTube", async () =>
        {
            FakeDesk Silent() { var d = new FakeDesk(Edge("Mail" + Pages.Edge), new FakeWindow("Spotify", "Spotify.exe", new Target("button", "Play"))) { Plays = { Film with { Playing = false } } }; d.Apps["spotify"] = d.Apps["Spotify"]; return d; }
            var desk = Silent();
            desk.On = did => { if (did.StartsWith("open", StringComparison.Ordinal)) _ = Task.Delay(300).ContinueWith(_ => desk.Change(() => desk.Plays.Add(Song with { Playing = false })), TaskScheduler.Default); };
            await Talk(desk, ("Go to Spotify and play some music.", Did("open Spotify", "Play spotify"), "Spotify plays"));
            times.RemoveAt(times.Count - 1);
            await Talk(Desk(), ("أوبن يوتيوب", Did("shell https://www.youtube.com/"), "Opening youtube"));
            // "Play some music" alone does not go on with a film that somebody paused.
            await Asks(Silent(), "play some music", "no_player");
        });

        await on.Story("after another step “more” and “make it 35” are about that, and no longer about the volume", async () =>
        {
            var desk = Desk();
            using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "done"));
            foreach (var words in new[] { "make the video 30% volume", "scroll down", "more" }) await rig.Say(words);
            Same(Did("volume msedge 30", "scroll 12", "scroll 12"), desk.Did, "steps");
            await rig.Say("make it 35");
            Expect(desk.Did.Count == 3 && rig.Brain.Turns.Count == 1, "“make it 35” is for the AI: " + string.Join(", ", desk.Did));
        });

        await on.Story("a time of day is a place in the film only right after a media order or when the words name the video", async () =>
        {
            await Talk(Desk(), ("go to 10:30 in the video", Did("Seek msedge 630"), "Edge at 10:30"));
            await Talk(Desk(), ("skip 30 seconds", Did("Seek msedge 130"), "Edge at 2:10"), ("skip to 1:20", Did("Seek msedge 80"), "Edge at 1:20"), ("move it to 10:30", Did("Seek msedge 630"), "Edge at 10:30"));
            var found = Desk();
            found.Page = "\"videoRenderer\":{\"videoId\":\"abcdefghi-_\"";
            await Talk(found, ("Play lo-fi beats on YouTube.", Did("shell https://www.youtube.com/watch?v=abcdefghi-_"), "Playing the first result"), ("go to 10:30", Did("Seek msedge 630"), "Edge at 10:30"));
            foreach (var talk in new[]
            {
                new[] { "go to ten thirty" }, new[] { "move the meeting to ten thirty", "move it to eleven thirty" }, new[] { "when is my meeting", "go to ten thirty" },
                new[] { "move the meeting to ten thirty", "move it back 30 minutes" }, new[] { "skip 30 seconds", "when is my meeting", "go to ten thirty" },
            })
            {
                var desk = Desk();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "say \"It is at ten.\"\ndone"));
                foreach (var words in talk) await rig.Say(words);
                var media = talk[0].StartsWith("skip", StringComparison.Ordinal) ? 1 : 0;
                Expect(desk.Did.Count == media && rig.Brain.Turns.Count == talk.Length - media, $"“{string.Join("”, “", talk)}”: did {string.Join(", ", desk.Did)}, {rig.Brain.Turns.Count} AI turns");
            }
        });

        await on.Story("after an answer in words a number is no volume", async () =>
        {
            foreach (var between in new[] { "what's the fee of Dr Sami", "Habibi is Torvenko, always remember that", "remember that my car is parked at gate four", "what are you doing" })
            {
                var desk = Desk();
                using var rig = await Rig.Start(desk, new ScriptedBrain(_ => "say \"It is 15.\"\ndone"));
                foreach (var words in new[] { "volume 50", between, "35" }) await rig.Say(words);
                Same(Did("volume PC 50"), desk.Did, $"steps with “{between}”");
            }
        });

        await on.Story("Windows does not tell its players: the media key or the AI does it, and a key that worked is no failure", async () =>
        {
            var gone = new System.Runtime.InteropServices.COMException("The RPC server is unavailable.");
            foreach (var none in new[] { Task.FromException<IReadOnlyList<Player>>(gone), new TaskCompletionSource<IReadOnlyList<Player>>().Task })
            {
                FakeDesk Down() { var desk = Desk(); desk.NoService = none; return desk; }
                await Asks(Down(), "pause the video", "no_player");
                // Not by Talk: a service that hangs takes its two seconds, and Talk measures orders to one that answers.
                var next = Down();
                using var skips = await Rig.Start(next, new ScriptedBrain(_ => "done"));
                await skips.Say("next song");
                Expect(next.Did is ["key nexttrack"] && skips.Brain.Turns.Count == 0, $"“next song” did {string.Join(", ", next.Did)}, {skips.Brain.Turns.Count} AI turns");
                var keyed = Down();
                using var rig = await Rig.Start(keyed, new ScriptedBrain(t => t.N == 1 ? "key playpause\nlook" : "done"));
                await rig.Say("pause");
                Expect(keyed.Did is ["key playpause"] && rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has("pressed playpause") && !rig.Brain.Turns[1].Has("failed"), $"did {string.Join(", ", keyed.Did)}; {rig.Brain.Turns[^1].Text}");
            }
            foreach (var none in new[] { Task.FromException<bool>(gone), new TaskCompletionSource<bool>().Task })
                foreach (var words in new[] { "pause the video", "next song on Spotify" })
                {
                    var deaf = Desk();
                    deaf.NoAnswer = none;
                    using var told = await Rig.Start(deaf, new ScriptedBrain(_ => "done"));
                    await told.Say(words);
                    Expect(told.Brain.Turns.Count == 1 && told.Brain.Turns[0].Has("it does not show that it did"), $"“{words}”: {told.Brain.Turns.Count} turns");
                }
        });

        await on.Story("when the AI presses the play key it reads what plays now", async () =>
        {
            var desk = Desk("Mail" + Pages.Edge);
            using var rig = await Rig.Start(desk, new ScriptedBrain(t => t.N == 1 ? "key playpause\nlook" : "done"));
            await rig.Say("pause");
            Expect(rig.Brain.Turns.Count == 2 && rig.Brain.Turns[1].Has("Spotify plays, Edge plays"), "the second turn");
        });

        await on.Story("from the last word to the order", () =>
        {
            times.Sort();
            Expect(times.Count > 0, "nothing was measured");
            Expect(times[^1] < 400, $"the slowest order took {times[^1]} ms");
            Console.WriteLine($"MEASURED words to order, stub players: {times.Count} orders, median {times[times.Count / 2]} ms, most {times[^1]} ms");
            return Task.CompletedTask;
        });
    }
}
