using Onyx.Core;
using Xunit;
using Xunit.Abstractions;

namespace Onyx.Core.Tests;

/// <summary>When a request from the microphone begins, joins, ends or acts early. Time is the length of the sound, so no test waits.</summary>
public class ListenerTests(ITestOutputHelper output)
{
    /// <summary>A room with one speaker. The reading of a word is ready <see cref="Decode"/> seconds after it was asked for.</summary>
    private sealed class Room
    {
        public readonly Listener Ear;
        public readonly Quick Quick = new();
        public double Decode = 0.13;
        public readonly List<string> Acts = new();
        /// <summary>When each act came, and how long after the last word.</summary>
        public readonly List<(double At, double After)> When = new();
        public readonly List<(Cue Kind, double At, double Length)> Reads = new();
        public int Missed;
        /// <summary>The level of what the PC plays, under everything else.</summary>
        public Func<double> Video = () => 0;
        private readonly List<(double From, double To, string Word)> said = new();
        private readonly List<(double Due, int Turn, Cue Kind, string Words)> pending = new();

        public Room(params string[] apps)
        {
            Quick.Apps = apps;
            Ear = new Listener(w => Quick.Is(w, Ear!.Now)) { On = true };
            Quiet(1);
        }

        public Room Quiet(double seconds) { Play(seconds, 0.0008f); return this; }

        /// <summary>Words of 0.25 s with 0.04 s between them.</summary>
        public Room Say(string words)
        {
            foreach (var w in words.Split(' '))
            {
                if (said.Count > 0 && Ear.Now - said[^1].To < 0.01) Play(0.04, 0.0008f);
                said.Add((Ear.Now, Ear.Now + 0.25, w));
                Play(0.25, 0.08f);
            }
            return this;
        }

        public Room Noise(double seconds, float level = 0.05f) { Play(seconds, level); return this; }

        private void Play(double seconds, float level)
        {
            for (int i = 0; i < (int)Math.Round(seconds * 100); i++)
            {
                var video = Video();
                Do(Ear.Hear((float)Math.Sqrt(level * level + video * video), 0.01));
                foreach (var p in pending.Where(p => p.Due <= Ear.Now).ToList())
                {
                    pending.Remove(p);
                    if (p.Kind != Cue.Partial) Do(Ear.Got(p.Turn, p.Kind == Cue.Second, p.Words));
                }
            }
        }

        private void Do(Cue cue)
        {
            if (cue is Cue.Partial or Cue.First or Cue.Second)
            {
                // Only what is in the sound it gets, like a real one.
                var words = said.Where(s => s.From >= Ear.From - 0.05 && s.To <= Ear.To + 0.01).Select(s => s.Word);
                Reads.Add((cue, Ear.Now, Ear.To - Ear.From));
                pending.Add((Ear.Now + Decode, Ear.Turn, cue, string.Join(" ", words)));
            }
            if (cue == Cue.Act)
            {
                Acts.Add(Ear.Words!); When.Add((Ear.Now, Ear.Now - said[^1].To));
                Quick.Said(Ear.Words!, Ear.Now);
                Ear.Clear();
            }
            if (cue is Cue.Missed or Cue.Endless) { Missed++; Ear.Clear(); }
        }
    }

    /// <summary>The speech engine reads one sound at a time: a reading that begins in the quiet after the last word would keep the reading of the whole sentence waiting.</summary>
    [Fact]
    public void NoReadingBeginsBetweenTheLastWordAndItsQuietEdge()
    {
        for (var n = 2; n <= 12; n++)
        {
            var room = new Room().Say(string.Join(" ", Enumerable.Repeat("word", n))).Quiet(2);
            var end = room.When[0].At - room.When[0].After;
            Assert.DoesNotContain(room.Reads, r => r.Kind == Cue.Partial && r.At > end + 0.011);
            Assert.InRange(room.Reads.Single(r => r.Kind == Cue.First).At - end, 0.11, 0.14);
        }
    }

    [Fact]
    public void APauseEndsARequestAndShorterGapsJoinIt()
    {
        var room = new Room().Say("what is the weather").Quiet(0.5).Say("in Kuwait").Quiet(2);
        Assert.Equal(new[] { "what is the weather in Kuwait" }, room.Acts);
        Assert.InRange(room.When[0].After, 0.79, 0.83);

        var two = new Room().Say("what is the weather").Quiet(2).Say("and tomorrow").Quiet(3);
        Assert.Equal(new[] { "what is the weather", "and tomorrow" }, two.Acts);

        // "and" is only a breath: 2.2 s.
        var breath = new Room().Say("open Notes and").Quiet(2).Say("write milk").Quiet(2);
        Assert.Equal(new[] { "open Notes and write milk" }, breath.Acts);
    }

    [Fact]
    public void ReadingsComeAtTheQuietEdgeThenAgainAndEveryThirdOfASecondOfSpeech()
    {
        var room = new Room().Say("write a short note about the long meeting today").Quiet(2);
        var end = room.When[0].At - room.When[0].After;
        var partial = room.Reads.Where(r => r.Kind == Cue.Partial).ToList();
        Assert.InRange(partial.Count, 7, 9);
        // The first one after the first word, so what the sentence opens is known while it is still spoken.
        Assert.InRange(partial[0].At - (end - 2.57), 0.29, 0.36);
        for (int i = 1; i < partial.Count; i++) Assert.InRange(partial[i].At - partial[i - 1].At, 0.29, 0.36);
        Assert.InRange(room.Reads.Single(r => r.Kind == Cue.First).At - end, 0.11, 0.14);
        Assert.InRange(room.Reads.Single(r => r.Kind == Cue.Second).At - end, 0.29, 0.32);
        // Half a second from before the first word is in every reading.
        Assert.All(room.Reads, r => Assert.True(r.Length > room.Reads[0].Length - 0.001));
        Assert.InRange(room.Reads[0].Length, 0.75, 0.85);
    }

    [Fact]
    public void NothingHappensBeforeTheSecondPartWhenTheGapIsShort()
    {
        foreach (var gap in new[] { 0.10, 0.22, 0.30 })
            foreach (var (first, second) in new[] { ("Scroll down,", "and click the third result"), ("mute", "the video"), ("open Discord", "in Chrome") })
            {
                var room = new Room("Discord").Say(first).Quiet(gap);
                Assert.Empty(room.Acts);
                room.Say(second).Quiet(2.5);
                Assert.Equal(new[] { $"{first} {second}" }, room.Acts);
            }
    }

    [Fact]
    public void AQuickCommandActsOnceAndLaterSpeechIsSentAlone()
    {
        foreach (var gap in new[] { 0.40, 0.50, 0.60, 0.75 })
        {
            var scroll = new Room().Say("Scroll down").Quiet(gap).Say("and click the third result").Quiet(2.5);
            // At 0.40 s the owner may go on before the second reading is there. Then it is one request, and nothing ran twice.
            if (scroll.Acts.Count == 1) Assert.Equal("Scroll down and click the third result", scroll.Acts[0]);
            else Assert.Equal(new[] { "Scroll down", "and click the third result" }, scroll.Acts);
            if (gap >= 0.5) Assert.Equal(2, scroll.Acts.Count);

            var loud = new Room().Say("mute").Quiet(gap).Say("no").Quiet(gap).Say("louder").Quiet(2.5);
            Assert.Single(loud.Acts, a => a.StartsWith("mute", StringComparison.Ordinal));
            Assert.EndsWith("louder", loud.Acts[^1]);

            // Not an app, an app whose name goes on, and a comma that says there is more.
            foreach (var (apps, words) in new[] { (Array.Empty<string>(), "open Notes"), (new[] { "Notes", "Notes Backup" }, "open Notes"), (new[] { "Notes" }, "open Notes,") })
                Assert.Equal(new[] { words + " in Word" }, new Room(apps).Say(words).Quiet(gap).Say("in Word").Quiet(2.5).Acts);
        }
        // The next request starts after the words that were used, or the end of the last word would be read as a word of it.
        var next = new Room().Say("mute").Quiet(0.5);
        Assert.Equal(new[] { "mute" }, next.Acts);
        var end = next.When[0].At - next.When[0].After;
        next.Say("the");
        Assert.InRange(next.Ear.From, end + 0.05, end + 0.45);
        var alone = new Room().Say("mute").Quiet(3);
        Assert.Equal(new[] { "mute" }, alone.Acts);
        Assert.InRange(alone.When[0].After, 0.40, 0.48);
        Assert.InRange(new Room("Discord").Say("open Discord").Quiet(3).When[0].After, 0.40, 0.48);
        // "Again" and "more" mean the scroll before them, and only then are they commands.
        var again = new Room().Say("scroll down").Quiet(1.5).Say("again").Quiet(2);
        Assert.InRange(again.When[1].After, 0.40, 0.48);
        Assert.True(new Room().Say("again").Quiet(2).When[0].After > 0.7);
    }

    [Fact]
    public void AQuickCommandNeedsTwoEqualReadings()
    {
        var ear = new Listener(_ => true) { On = true };
        Cue Hear(double seconds, float level)
        {
            var last = Cue.None;
            for (int i = 0; i < (int)Math.Round(seconds * 100); i++) if (ear.Hear(level, 0.01) is var c and not Cue.None) last = c;
            return last;
        }
        void Speak() { Hear(0.5, 0.0008f); Hear(0.4, 0.08f); }
        Speak(); Hear(0.31, 0.0008f);
        Assert.Equal(Cue.None, ear.Got(ear.Turn, false, "scroll down"));
        Assert.Equal(Cue.None, ear.Got(ear.Turn, true, "scroll town"));
        ear.Clear();
        Speak(); Hear(0.31, 0.0008f);
        Assert.Equal(Cue.None, ear.Got(ear.Turn, false, null));
        Assert.Equal(Cue.None, ear.Got(ear.Turn, true, "scroll down"));
        ear.Clear();
        Speak(); Hear(0.31, 0.0008f);
        ear.Got(ear.Turn, false, "scroll down,");
        Assert.Equal(Cue.Act, ear.Got(ear.Turn, true, "Scroll down."));
        Assert.False(ear.Same);   // the log counts the words as written
    }

    [Fact]
    public void StopActsOnTheFirstReading()
    {
        foreach (var stop in new[] { "Stop.", "Onyx, stop", "Stop everything.", "توقف" })
        {
            var room = new Room { Ear = { Busy = true } }.Say(stop).Quiet(2);
            Assert.Equal(new[] { stop }, room.Acts);
            Assert.InRange(room.When[0].After, 0.23, 0.29);
        }
        // Not when it is only the start of something else.
        Assert.Equal(new[] { "stop the music" }, new Room { Ear = { Busy = true } }.Say("stop the music").Quiet(2).Acts);
        Assert.Equal(new[] { "cancel the meeting" }, new Room().Say("cancel").Quiet(0.4).Say("the meeting").Quiet(2).Acts);
    }

    [Fact]
    public void ClicksEndlessSoundAndADeadReaderNeverBecomeRequests()
    {
        var clicks = new Room();
        for (int i = 0; i < 20; i++) clicks.Noise(0.08).Quiet(0.7);
        Assert.Empty(clicks.Reads);
        Assert.Equal(0, clicks.Missed);
        // Music for longer than any request, then a request. Its words, if it has any, are the business of OpenMic.
        var music = new Room();
        for (int i = 0; i < 270; i++) music.Noise(0.3).Noise(0.05, 0.02f);
        Assert.False(music.Ear.Open);
        music.Quiet(4).Say("what time is it").Quiet(2);
        Assert.Equal(new[] { "what time is it" }, music.Acts);
        // Speech that no reading finds words in, and a sound too short to be sure.
        Assert.Equal(1, new Room().Noise(0.9).Quiet(2).Missed);
        Assert.Equal(0, new Room().Noise(0.3).Quiet(2).Missed);
    }

    [Fact]
    public void NoRequestIsLostAfterTenMinutesOfSilence()
    {
        var room = new Room().Quiet(600).Say("open the third mail").Quiet(2);
        Assert.Equal(new[] { "open the third mail" }, room.Acts);
    }

    /// <summary>Talk in a video, by its level every 10 ms: syllables of changing loudness, short gaps, and never quiet for long.</summary>
    private static Func<double> Talk(Func<double> loudness)
    {
        var rng = new Rng(7);
        double left = 0, level = 0;
        return () =>
        {
            left -= 0.01;
            if (left <= 0) (left, level) = level > 0 && rng.Next() < 0.4 ? (0.03 + 0.3 * rng.Next(), 0) : (0.08 + 0.2 * rng.Next(), rng.LogNormal(1, 0.3));
            return level * loudness();
        };
    }

    [Fact]
    public void OverAVideoAVoiceIsWhatStandsOutFromIt()
    {
        // The share of the owner's loudness, of talk and of rain.
        foreach (var share in new[] { 0.1, 0.2, 0.3, 0.4 })
        foreach (var rain in new[] { false, true })
        {
            var loudness = 0.08 * share;
            var rng = new Rng(3);
            var room = new Room { Video = rain ? () => rng.LogNormal(1, 0.05) * loudness : Talk(() => loudness) }.Quiet(1.5);
            room.Ear.Playing = true;
            room.Quiet(20).Say("mute").Quiet(1.5).Say("Onyx, tell Maiz on Discord that I will be there at seven and ask him whether he can bring the blue folder").Quiet(6);
            Assert.Equal(new[] { "mute", "Onyx, tell Maiz on Discord that I will be there at seven and ask him whether he can bring the blue folder" }, room.Acts);
            Assert.InRange(room.When[0].After, 0.40, 0.48);
            Assert.InRange(room.When[1].After, 0.79, 0.9);
            // Little more than the word is read, or the words of the video would be in it.
            var end = room.When[0].At - room.When[0].After;
            Assert.All(room.Reads.Where(r => r.At > end && r.At < room.When[0].At), r => Assert.InRange(r.Length, 0.4, 0.25 + 2 * Listener.Beside + 0.05));
            // A video that got much louder is first taken for a voice. The owner is heard again once that is clear, and at once when it was only a little.
            loudness = 0.08 * 0.45;
            room.Quiet(share > 0.3 ? 0.5 : 20).Say("volume down").Quiet(2);
            Assert.Equal("volume down", room.Acts[^1]);
            // The quiet room counts again when it is over.
            loudness = 0; room.Ear.Playing = false;
            room.Quiet(4).Say("next song").Quiet(2);
            Assert.Equal(4, room.Acts.Count);
        }
    }

    [Fact]
    public void AVideoThatStartsInTheMiddleOfASentenceDoesNotCutIt()
    {
        var loudness = 0.0;
        var room = new Room { Video = Talk(() => loudness) }.Say("write a note that says I will be there");
        loudness = 0.08 * 0.05;
        room.Say("at seven or so");
        room.Ear.Playing = true;
        room.Say("and that I will bring the blue folder with me").Quiet(3);
        Assert.Equal(new[] { "write a note that says I will be there at seven or so and that I will bring the blue folder with me" }, room.Acts);
        // From then on the video is what it is.
        loudness = 0.08 * 0.3;
        room.Quiet(20).Say("mute").Quiet(2);
        Assert.Equal("mute", room.Acts[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeldKeyIsReadButOnlyTheKeyEndsIt(bool video)
    {
        var room = new Room();
        room.Ear.On = false; room.Ear.Playing = video;
        room.Say("this is not for you").Quiet(2);
        Assert.Empty(room.Reads);
        room.Ear.Hold(true);
        room.Say("mute").Quiet(3).Say("stop").Quiet(3);
        Assert.Empty(room.Acts);
        Assert.Equal(new[] { Cue.First, Cue.Second, Cue.First, Cue.Second }, room.Reads.Where(r => r.Kind != Cue.Partial).Select(r => r.Kind));
        // From just before the key went down, not from the first word.
        Assert.InRange(room.Reads[^1].Length, 4.0, 4.3);
        Assert.Equal(room.Ear.Now, room.Ear.To);
        room.Ear.Hold(false);
        room.Say("nor is this").Quiet(3);
        Assert.Empty(room.Acts);
    }

    [Fact]
    public void AVeryLongHoldForgetsTheWordsFromBeforeAPauseOnceTheOwnerGoesOn()
    {
        var room = new Room();
        room.Ear.Hold(true);
        room.Say(string.Join(' ', Enumerable.Repeat("more", 305))).Quiet(0.7);
        Assert.InRange(room.Ear.Now, Listener.Longest - 1, Listener.Longest + 1);
        Assert.NotNull(room.Ear.Words);
        var (turn, reads) = (room.Ear.Turn, room.Reads.Count);
        room.Quiet(1.5).Say("but do not send it").Quiet(1);
        Assert.Null(room.Ear.Words);
        Assert.NotEqual(turn, room.Ear.Turn);
        // It is not read early any more: the whole recording is, once the key is up.
        Assert.Equal(reads, room.Reads.Count);
    }

    [Fact]
    public void AHoldTakesNothingOfTheOneBeforeItNorOfTalkThatWasOver()
    {
        var room = new Room();
        room.Ear.On = false;
        // The first syllable came a little early.
        room.Quiet(1);
        Assert.Equal(Listener.BeforeKey, room.Ear.Lead, 2);
        room.Ear.Hold(true);
        room.Say("mute");
        room.Ear.Hold(false);
        // The key comes down again at once: the word before belongs to the hold before.
        Assert.Equal(0, room.Ear.Lead, 2);
        room.Quiet(0.05);
        Assert.InRange(room.Ear.Lead, 0, 0.06);
        room.Ear.Hold(true);
        room.Ear.Hold(false);
        // Talk in the room that ended just before.
        room.Quiet(1).Say("this is not for you").Quiet(0.25);
        Assert.InRange(room.Ear.Lead, 0, 0.2);
        // Muted meanwhile: no time passed, and still nothing from before counts.
        room.Quiet(1);
        room.Ear.Skip(0);
        Assert.Equal(0, room.Ear.Lead, 3);
        room.Ear.Clear();
        Assert.Equal(0, room.Ear.Lead, 3);
    }

    [Fact]
    public void ClearedWordsAreGoneAndTheRestOfThatSentenceToo()
    {
        var room = new Room().Say("delete all the");
        room.Ear.Clear();
        room.Say("files here").Quiet(2);
        Assert.Empty(room.Acts);
        room.Say("open the mail").Quiet(2);
        Assert.Equal(new[] { "open the mail" }, room.Acts);
        // A reading that was asked for before the clear changes nothing.
        var turn = room.Ear.Turn;
        room.Say("one more");
        Assert.Equal(Cue.None, room.Ear.Got(turn, false, "stop"));
    }

    [Fact]
    public void DeafMeansNoWordsButTimeGoesOn()
    {
        var room = new Room().Say("the start of");
        var before = room.Ear.Now;
        for (int i = 0; i < 300; i++) room.Ear.Skip(0.01);
        Assert.Equal(before + 3, room.Ear.Now, 2);
        room.Quiet(2);
        Assert.Empty(room.Acts);
        Assert.Equal(new[] { "open the mail" }, room.Say("open the mail").Quiet(2).Acts);
    }

    // ---- the quick list ----

    /// <summary>The whole list. Nothing may join it unless it can be taken back and needs no more words.</summary>
    private static readonly string[] Frozen = { "pagedown", "pageup", "ctrl+tab", "ctrl+shift+tab", "volumeup", "volumedown", "volumemute", "nexttrack", "previoustrack", "playpause" };

    [Fact]
    public void OnlyTheFrozenListIsQuick()
    {
        var quick = new Quick { Apps = new[] { "Discord", "Notepad", "Find", "Find My Device" } };
        foreach (var words in new[] { "scroll down", "Scroll up.", "scroll down a little", "keep scrolling", "page down", "next tab", "Previous tab.", "mute", "volume up", "louder", "turn the volume down",
            "next song", "previous track", "pause the music", "open Discord", "Please open notepad." })
            Assert.True(quick.Is(words, 0), words);
        foreach (var words in new[] { "close tab", "close the tab", "save", "refresh", "back", "go back", "forward", "copy", "paste", "undo", "select all", "new tab", "zoom in", "press return", "press enter", "press delete",
            "press ctrl+w", "press alt+f4", "press tab", "press escape", "type hello", "click Send", "click here", "right click", "open Find", "open Chess", "open Discord,", "open", "scroll", "search youtube for jazz",
            "open github.com", "unmute", "send it", "stop", "yes", "open notifications", "play", "pause" })
            Assert.False(quick.Is(words, 0), words);
    }

    [Fact]
    public void NoStepThatSendsTypesClicksClosesOrDeletesIsQuick()
    {
        // Every key alone and with every set of modifiers: only the list above.
        var mods = new[] { "", "ctrl+", "alt+", "shift+", "win+", "ctrl+shift+", "ctrl+alt+", "alt+shift+" };
        foreach (var mod in mods)
            foreach (var key in Keys.Names)
            {
                var combo = mod + key;
                Assert.Equal(Frozen.Contains(combo), Quick.Safe(new Step.Key(combo.Split('+')), _ => true));
            }
        // Every other step the AI can write, and an app that is not on the list.
        foreach (var line in new[] { "click 1 \"Send\"", "type 2 \"hello\"", "type \"hello\"", "key return", "key ctrl+w", "web youtube \"jazz\"", "point 5 5 \"Send\"", "window 2", "back 3", "snap left",
            "notifications", "look", "read", "see", "say \"hi\"", "ask \"which one\"", "note \"x\"", "hard" })
            Assert.False(Step.Parse(line) is { } step && Quick.Safe(step, _ => true), line);
        Assert.False(Quick.Safe(new Step.Open("Chess"), _ => false));
        // Whatever new phrase the router learns goes through the same gate.
        var quick = new Quick { Apps = new[] { "Discord" } };
        var router = new Router();
        foreach (var phrase in new[] { "close tab", "close this tab", "save", "save it", "refresh", "reload", "back", "go back", "forward", "tab 3", "delete", "delete it", "send", "send it", "post it", "enter", "reply", "launch Discord", "quit Discord" })
            if (quick.Is(phrase, 0))
                Assert.All(((Local.Steps)router.Peek(phrase, 0)!).Items, s => Assert.True(s is Step.Open or Step.Scroll or Step.Glide || (s is Step.Key k && Frozen.Contains(string.Join("+", k.Keys))), phrase));
    }

    // ---- who the words are for ----

    private static Meant For(string words, bool expecting = false, bool busy = false, bool others = false, bool many = false) => OpenTalk.For(words, new Moment(expecting, busy, others, many));

    /// <summary>The owner, 24 December: "I need it fully open if I activate the handsfree button."</summary>
    [Fact]
    public void NoWishNeedsTheName()
    {
        foreach (var said in new[] { "open the mail", "what is on this picture", "tell him I'm late", "can you open Discord", "mute", "louder", "pause", "send it", "do it", "are you listening", "don't send anything", "stop answering", "stop the music",
                                     "no it should say Tuesday", "thank you for the file now open the mail", "the first one", "شغل موسيقى", "لا ترد عليهم" })
            foreach (var name in new[] { "", "Onyx, " })
                foreach (var (busy, others, many) in new[] { (false, false, false), (true, false, false), (false, true, false), (true, true, true) })
                    Assert.Equal((said, Meant.Act), (said, For(name + said, busy: busy, others: others, many: many)));
        foreach (var name in new[] { "Onyx.", "Hey Onyx", "اونيكس" }) Assert.Equal((name, Meant.Called), (name, For(name, others: true)));
        // A film or a friend does not close the microphone.
        Assert.Equal((Meant.Off, Meant.Drop, Meant.Off), (For("stop listening"), For("stop listening", others: true), For("Onyx, stop listening", others: true)));
        // "Hello" is for Onyx, but in a call for the others.
        foreach (var said in new[] { "Hello.", "hi", "Hey!" }) Assert.Equal((said, Meant.Act, Meant.Drop, Meant.Drop, Meant.Act), (said, For(said), For(said, others: true), For(said, busy: true), For("Onyx, " + said, others: true)));
    }

    /// <summary>The owner, 24 December: "I didn't say anything for it to say thank you."</summary>
    [Fact]
    public void ANoiseIsNeverWords()
    {
        foreach (var noise in new[] { "Thank you.", "thanks", "Thank you very much.", "Thank you so much!", "Thanks for watching!", "Thank you. Thank you.", "Bye.", "Bye-bye.", "Goodbye.", "you", "You.", "The", "I", "Um", "Uhh", "Oh.", "And", "So", "Hmm.", "Mm.", "شكرا", "شكراً لك", "شكرا للمشاهدة" })
            foreach (var name in new[] { "", "Onyx, " })
                foreach (var asked in new[] { false, true })
                    foreach (var others in new[] { false, true })
                        Assert.Equal((noise, true, Meant.Drop), (noise, OpenTalk.Phantom(name + noise), For(name + noise, expecting: asked, busy: asked, others: others)));
        foreach (var said in new[] { "", "yes", "no", "okay", "stop", "hello", "thank Maiz", "say thank you to Maiz", "you can close it", "the first one", "open the mail", "so what now", "شكرا رد عليه" }) Assert.False(OpenTalk.Phantom(said), said);
    }

    [Fact]
    public void YesSaysSomethingOnlyWhenSomethingWasAsked()
    {
        foreach (var said in new[] { "yes", "no", "okay", "Onyx, yes", "never mind", "Onyx, never mind" }) Assert.Equal((said, Meant.Drop, Meant.Act), (said, For(said), For(said, expecting: true)));
        foreach (var said in new[] { "okay okay", "yeah yeah yeah" }) Assert.Equal((said, Meant.Drop, Meant.Act), (said, For(said), For(said, expecting: true)));
        Assert.Equal(Meant.Act, For("no no no"));
        foreach (var said in new[] { "yes", "no", "okay", "Onyx, yes" }) Assert.Equal((said, Meant.Drop), (said, For(said, busy: true, others: true)));
    }

    [Fact]
    public void StopStopsEverythingAlsoWithoutTheName()
    {
        foreach (var said in new[] { "stop", "Stop it.", "stop everything", "stop all", "stop them all", "وقف كل شيء", "إلغاء" })
        {
            // In a call, too: a job that cannot be stopped is worse than one that a friend's "stop" ends.
            foreach (var others in new[] { false, true })
            {
                Assert.Equal((said, Meant.Act, Meant.Act), (said, For(said, busy: true, others: others, many: others), For("Onyx, " + said, busy: true, others: others)));
                // Nothing runs, so there is nothing to stop.
                Assert.Equal((said, Meant.Drop, Meant.Drop), (said, For(said, others: others), For("Onyx, " + said, others: others)));
            }
            Assert.Equal((said, new Local.Stop()), (said, new Router().Match(said, 0)));
        }
        foreach (var other in new[] { "stop the sheet one", "stop the music", "stop all of the emails" }) Assert.Equal((other, OpenTalkKind.Request), (other, OpenTalk.Kind(other)));
        Assert.Equal(Local.One(new Step.Key(new[] { "playpause" })), new Router().Match("Stop the music.", 0));
    }

    [Fact]
    public void ItsOwnVoiceIsNotTheOwner()
    {
        const string question = "Do you mean the meeting notes or the budget file?";
        foreach (var echo in new[] { "Do you mean the meeting notes or the budget file?", "do you mean the meeting notes or", "the meeting notes or the budget file" })
            Assert.True(OpenTalk.Echoes(echo, question), echo);
        foreach (var answer in new[] { "the budget file", "the meeting notes", "I mean the budget file from Monday please", "yes", "" })
            Assert.False(OpenTalk.Echoes(answer, question), answer);
        Assert.True(OpenTalk.Echoes("Which one?", "Which one?"));
        Assert.False(OpenTalk.Echoes("open the mail", ""));
        foreach (var piece in new[] { "open Discord and", "You can op", "tell Maiz." }) Assert.True(OpenTalk.Hers(piece, "You can open Discord, and tell Maiz."), piece);
        foreach (var own in new[] { "open Steam and", "write her that I will come" }) Assert.False(OpenTalk.Hers(own, "You can open Discord, and tell Maiz."), own);
        Assert.False(OpenTalk.Hers("open the mail", ""));
    }

    private const string Advice = "Honestly, I would start with the shorter one. It takes ten minutes, and then the rest of the evening is free.";

    /// <summary>What the Cohere engine really wrote for Emma's voice, softly in the microphone.</summary>
    [Fact]
    public void ItsOwnVoiceIsKnownAlsoWhenItIsMisread()
    {
        foreach (var (read, said) in new[]
        {
            ("Note card.", "Notepad is there."), ("Sent to maize.", "Sent to Maiz."), ("Paused it.", "Paused."), ("The last man.", "The last message from Mohammed says he will be late."),
            ("I turned the volume down to 30%.", "I turned the volume down to thirty percent."), ("The sheet has 12 rows.", "The sheet has twelve rows, and the total in the last column is five thousand five hundred and fifty."),
            ("Hey, I am doing well. What are we wearing?", "Hey, I am doing well. What are we working on tonight?"), ("Honestly, I will start with the shortest.", Advice),
            ("You have four unread messages, two of them from Tiber.", "You have four unread messages, two of them from Taiba."),
        })
        {
            Assert.True(OpenTalk.Hers(read, said), read);
            foreach (var whole in new[] { false, true }) Assert.False(OpenTalk.Interrupts(read, said, whole), read);
        }
        // All of it, or one of its sentences, is no request.
        foreach (var (read, said) in new[] { ("Sent to maize.", "Sent to Maiz."), ("It takes 10 minutes and then the rest of the evening is free.", Advice), ("What are we wearing tonight?", "Hey, I am doing well. What are we working on tonight?") })
            Assert.True(OpenTalk.Echoes(read, said), read);
    }

    [Fact]
    public void TheOwnerTalksOverItsVoice()
    {
        foreach (var said in new[] { "stop", "Honestly, stop.", "no", "wait", "Onyx, open Discord", "open Notepad", "what time is it", "Honestly, no, the other one.", "Honestly, open Notepad", "that is not what I meant" })
            Assert.True(OpenTalk.Interrupts(said, Advice, whole: true), said);
        // They only show that they listen.
        foreach (var said in new[] { "yeah", "okay", "mm-hmm", "right", "" }) Assert.False(OpenTalk.Interrupts(said, Advice, whole: true), said);
        // It says that word itself, and a few letters in the middle of a word are no proof.
        Assert.False(OpenTalk.Interrupts("I can stop", "I can stop the music for you.", whole: false));
        Assert.False(OpenTalk.Interrupts("On", Advice, whole: false));

        foreach (var (heard, rest) in new[] { ("Honestly, open Notepad", "open Notepad"), ("Honestly, I would start with, what time is it?", "what time is it?"), ("open Notepad", "open Notepad"), ("no, the other one", "no, the other one"), ("Honestly, stop.", "stop.") })
            Assert.Equal(rest, OpenTalk.Rest(heard, Advice));
        Assert.Equal("open Notepad", OpenTalk.Rest("open Notepad", ""));
        // They answer before the pause after its question is over.
        Assert.Equal("It was great.", OpenTalk.Rest("How is your day going? It was great.", "I'm doing well, thanks. How is your day going?"));
    }

    /// <summary>Speech recognition leaves a word out that is said over a voice it is reading already, so a much louder one is read alone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALouderVoiceOverItsOwnIsReadAlone(bool speaks)
    {
        var room = new Room();
        room.Ear.Over = speaks;
        room.Noise(2, 0.013f).Say("stop").Quiet(0.6);
        var (_, _, length) = room.Reads[^1];
        Assert.True(speaks ? length < 1.1 : length > 2, $"{length:0.00} s were read");
        Assert.Equal("stop", room.Ear.Words);
    }

    // ---- the Mac's simulation of people talking (EndTalkTests.swift), here through the listener ----

    private sealed class Rng(ulong s)
    {
        public double Next() { s = unchecked(s * 6364136223846793005UL + 1442695040888963407UL); return (s >> 11) / (double)(1UL << 53); }
        private double Normal() => Math.Sqrt(-2 * Math.Log(Math.Max(Next(), 1e-12))) * Math.Cos(2 * Math.PI * Next());
        public double LogNormal(double median, double sigma) => median * Math.Exp(sigma * Normal());
    }

    /// <summary>The gaps are modelled, not recorded from real speech. "|" marks a clause break where people think, and a gap after a trailing "and" or "to" is a hesitation.</summary>
    [Fact]
    public void EndOfTalkSimulation()
    {
        var phrasings = new[]
        {
            "open Notes", "open Safari", "open Mail| and reply to Sam", "open Safari| and go to YouTube", "write some notes| about the meeting", "play some music| by Miles Davis", "play some jazz", "what is the weather", "close this window", "send it", "open Spotify and| play jazz", "open Chrome and| go to Gmail",
            "search YouTube for| jazz piano", "write a note called| groceries", "open Mail and| write to Sam| about the invoice", "set a timer for 5 minutes", "scroll down", "take a screenshot of this",
            "make a new folder| called projects", "turn the volume up", "click the blue button", "type hello world", "open Slack and| tell Sam| I will be late", "find the file| called budget",
            "go to| the second tab", "reply to this email| saying thanks", "summarize this page", "open Calendar", "what is on my screen", "open Notes and| write milk| and eggs",
        };
        var hesitant = new HashSet<string> { "and", "to", "for", "called", "a", "the" };
        // The rule before the pause depended on the sentence: 0.8 s, or 2.2 s after a word that cannot end one.
        static double Old(string text) => OpenTalk.Pause(text) == 2.2 ? 2.2 : 0.8;
        var quick = new Quick { Apps = new[] { "Notes", "Safari", "Mail", "Spotify", "Chrome", "Slack", "Calendar" } };
        var rng = new Rng(42);
        int oldCuts = 0, cuts = 0, wrong = 0;
        double oldWait = 0, wait = 0;
        const int trials = 20_000;
        for (int n = 0; n < trials; n++)
        {
            var parts = phrasings[(int)(rng.Next() * phrasings.Length)].Split(' ');
            var words = parts.Select(p => p.TrimEnd('|')).ToArray();
            var gaps = new double[words.Length];
            var oldCut = false;
            for (int i = 0; i < words.Length - 1; i++)
            {
                var gap = -Math.Log(1 - rng.Next()) * 0.07;
                if (parts[i].EndsWith('|'))
                {
                    gap = rng.LogNormal(0.42, 0.45);
                    var c = rng.Next(); words[i] += c < 0.35 ? "," : c < 0.5 ? "." : "";
                }
                else if (hesitant.Contains(words[i].ToLowerInvariant())) gap = rng.LogNormal(0.6, 0.5);
                else if (rng.Next() < 0.04) gap = rng.LogNormal(0.5, 0.5);
                gaps[i] = gap;
                oldCut |= gap > Old(string.Join(" ", words.Take(i + 1)));
            }
            var whole = string.Join(" ", words);

            // The listener hears words of 0.25 s with these gaps. A reading takes 0.12 s.
            var ear = new Listener(w => quick.Is(w, 0)) { On = true };
            var pending = new List<(double Due, int Turn, bool Second, string Words)>();
            var said = 0; var used = 0;
            double end = 0, last = 0;
            var acts = new List<string>();
            var cut = false;
            void Act()
            {
                acts.Add(ear.Words!); last = ear.Now - end;
                // A quick command in front is done already, and the rest is a request of its own.
                cut |= said < words.Length && !quick.Is(ear.Words!, 0);
                ear.Clear(); used = said;
            }
            void Play(double seconds, float level)
            {
                for (int i = 0; i < (int)Math.Round(seconds * 100); i++)
                {
                    var cue = ear.Hear(level, 0.01);
                    if (cue is Cue.First or Cue.Second) pending.Add((ear.Now + 0.12, ear.Turn, cue == Cue.Second, string.Join(" ", words.Take(said).Skip(used))));
                    if (cue == Cue.Act) Act();
                    if (pending.Count > 0 && pending[0].Due <= ear.Now) { var p = pending[0]; pending.RemoveAt(0); if (ear.Got(p.Turn, p.Second, p.Words) == Cue.Act) Act(); }
                }
            }
            Play(0.3, 0.0008f);
            for (int i = 0; i < words.Length; i++) { Play(0.25, 0.08f); said++; end = ear.Now; Play(gaps[i], 0.0008f); }
            Play(3, 0.0008f);
            // Every word reaches somebody once, whatever was cut.
            if (string.Join(" ", acts) != whole) wrong++;
            if (oldCut) oldCuts++;
            if (cut) cuts++;
            else { wait += last; oldWait += Old(whole); }
        }
        output.WriteLine($"end-of-talk sim, {trials} requests: cut off old {100.0 * oldCuts / trials:0.00} %, new {100.0 * cuts / trials:0.00} %; mean wait old {1000 * oldWait / (trials - cuts):0} ms, new {1000 * wait / (trials - cuts):0} ms");
        Assert.Equal(0, wrong);
        Assert.True(cuts <= oldCuts, $"{cuts} requests were cut off, {oldCuts} with the old rule");
        Assert.True(wait < oldWait, $"mean wait {wait / trials:0.000} s, {oldWait / trials:0.000} s with the old rule");
    }

    /// <summary>What a person says to make it stop: over its voice, at the first reading and at the pause, and while something runs.</summary>
    [Theory]
    [InlineData("stop")] [InlineData("Stop.")] [InlineData("wait")] [InlineData("cancel")] [InlineData("enough")] [InlineData("hold on")]
    [InlineData("stop it")] [InlineData("wait, wait")] [InlineData("wait a second")] [InlineData("hold on a second")] [InlineData("that's enough")] [InlineData("okay, stop")] [InlineData("cancel that")] [InlineData("never mind")]
    [InlineData("وقف")] [InlineData("خلاص")] [InlineData("انتظر")] [InlineData("لحظة")] [InlineData("كافي")] [InlineData("بس")]
    public void WhatStopsIt(string said)
    {
        const string Advice = "There are three things to do first. Call the garage about the car and ask when it is ready.";
        Assert.Equal((true, true, Meant.Act), (OpenTalk.Interrupts(said, Advice, false), OpenTalk.Interrupts(said, Advice, true), OpenTalk.For(said, new Moment(Busy: true))));
        // With the talk key and nothing but the voice to stop, it is no question for the AI either.
        Assert.IsType<Local.Stop>(new Router().Peek(said, 0));
        // Its own voice says it: that is no order.
        Assert.False(OpenTalk.Interrupts(said, $"You could say {said} to them, and then go on.", false));
    }

    /// <summary>
    /// The owner's voice is known, so faint speech counts. What a room sends back of a loud word begins no more sentences than it does for a listener that takes no
    /// faint speech, and faint speech a second and a half later is heard.
    /// </summary>
    [Theory]
    [InlineData(0.06f), InlineData(0.15f), InlineData(0.3f)]
    public void TheEchoOfALoudWordIsNoFaintSentence(float loud)
    {
        (int Echo, int After) Count(bool faint)
        {
            var ear = new RoomEar { Faint = faint };
            var (now, began) = (0.0, 0);
            void Hear(double seconds, Func<double, float> level) { for (var t = 0.0; t < seconds; t += 0.01) if (ear.Hear(level(t), 0.01, now += 0.01) == RoomEar.Edge.Began) began++; }
            Hear(1, _ => 0.0002f);
            Hear(1, _ => loud);
            // It fades by 60 dB in 0.6 seconds, with the unevenness that a real room has.
            Hear(1, t => 0.0002f + (float)(loud * 0.3 * Math.Pow(10, -3 * t / 0.6) * ((int)(t / 0.06) % 3 == 1 ? 0.4 : 1)) + (t is > 0.3 and < 0.42 ? 0.004f : 0));
            var echo = began;
            Hear(1.5, _ => 0.0002f);
            Hear(0.6, _ => 0.004f);
            return (echo, began - echo);
        }
        var (before, now) = (Count(false), Count(true));
        Assert.Equal(before.Echo, now.Echo);
        Assert.Equal((0, 1), (before.After, now.After));
    }
}
