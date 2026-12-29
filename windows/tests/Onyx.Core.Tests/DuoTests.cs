namespace Onyx.Core.Tests;

public class DuoTests
{
    [Theory]
    [InlineData("talk to each other about the new scanner")] [InlineData("You two discuss whether I should buy it now.")] [InlineData("Onyx and Mega, argue about pineapple on pizza")] [InlineData("let them talk")]
    [InlineData("Onyx, you two talk about my week")] [InlineData("I want you two to have a debate about electric cars")] [InlineData("can you and Mega discuss the price")] [InlineData("Okay, can you two talk about football")]
    [InlineData("talk to Mega about the new clinic")] [InlineData("have a conversation with mega about sleep")] [InlineData("discuss the plan with each other")] [InlineData("debate it with Mega")] [InlineData("both of you, talk it over")]
    [InlineData("Mega and Onyx argue about it")] [InlineData("let you two fight about coffee or tea")] [InlineData("I'd love to hear you two argue about that")] [InlineData("why don't you two talk about it")]
    [InlineData("تكلموا مع بعض عن السيارات الكهربائية")] [InlineData("خلهم يتكلمون")] [InlineData("اونيكس وميغا تناقشوا عن السفر")] [InlineData("سولفوا مع بعض عن القهوة")] [InlineData("ناقش الموضوع مع ميغا")]
    public void ATalkIsWanted(string said) => Assert.Equal(DuoAsk.Start, Duo.For(said));

    [Theory]
    [InlineData("talk to Sara about the invoice")] [InlineData("tell them to talk to each other about it")] [InlineData("they talk to each other all day")] [InlineData("discuss the price with Omar")] [InlineData("write that we should talk to each other")]
    [InlineData("open Discord")] [InlineData("did you two talk")] [InlineData("chat with me about football")] [InlineData("Mega, what do you think of the scanner")] [InlineData("reply to him let's talk about it tomorrow")]
    [InlineData("what did they say about the talk")] [InlineData("let me talk to them")] [InlineData("I talk to them about it tomorrow")] [InlineData("call Omar and talk to him about the car")] [InlineData("تكلم معي عن السفر")]
    public void OtherWordsStartNone(string said) => Assert.NotEqual(DuoAsk.Start, Duo.For(said));

    [Theory]
    [InlineData("can you two talk to each other?")] [InlineData("Can you and Mega talk to each other")] [InlineData("Onyx, could you both talk")]
    public void WhetherTheyCan(string said) => Assert.Equal(DuoAsk.Can, Duo.For(said));

    [Theory]
    [InlineData("what did you two conclude?")] [InlineData("What did you and Mega decide")] [InlineData("what did you two agree on about the scanner")] [InlineData("what was the conclusion of your talk")] [InlineData("did you two agree?")] [InlineData("شنو استنتجتوا")]
    public void WhatTheyCameTo(string said) => Assert.Equal(DuoAsk.Point, Duo.For(said));

    [Theory]
    [InlineData("stop")] [InlineData("enough")] [InlineData("pause")] [InlineData("okay that's enough, thanks")] [InlineData("Onyx, stop")] [InlineData("stop talking")] [InlineData("both of you stop")] [InlineData("Pause the talk.")] [InlineData("خلاص")] [InlineData("بس")] [InlineData("وقفوا")] [InlineData("اسكتوا")]
    public void TheEnd(string said) => Assert.True(Duo.Ends(OpenTalk.Direct(said) ?? said));
    [Theory]
    [InlineData("stop buying cars would be better")] [InlineData("pause the music in Spotify")] [InlineData("enough of the money is there")] [InlineData("what about the price")]
    public void NotTheEnd(string said) => Assert.False(Duo.Ends(said));

    [Theory] [InlineData("go on")] [InlineData("keep talking you two")] [InlineData("okay, continue please")] [InlineData("كملوا")]
    public void More(string said) => Assert.True(Duo.GoesOn(said));
    [Theory] [InlineData("go on YouTube")] [InlineData("continue the letter to Omar")]
    public void NotMore(string said) => Assert.False(Duo.GoesOn(said));

    [Theory]
    [InlineData("what is Mega?")] [InlineData("What can Mega do")] [InlineData("who is mega")] [InlineData("what can I ask Mega?")] [InlineData("what does Mega do for me")] [InlineData("tell me about mega")] [InlineData("how do I use Mega")] [InlineData("شنو ميغا")] [InlineData("شنو يقدر يسوي ميغا")]
    public void WhatMegaIs(string said) => Assert.Contains(said.Any(c => c > 0x600) ? "ميغا" : "second mind", Duo.About(said));
    [Theory] [InlineData("what is mega doing")] [InlineData("what is a mega sale")] [InlineData("what is a megabyte")] [InlineData("what did mega find")] [InlineData("what is the weather")]
    public void NotWhatMegaIs(string said) => Assert.Null(Duo.About(said));
    [Theory]
    [InlineData("only small ones", false), InlineData("the Kuwaiti ones first", false), InlineData("بس الصغار", false)]
    [InlineData("what do you think of gold", true), InlineData("honestly, is it worth it", true), InlineData("gold or silver?", true), InlineData("شنو رايك بالذهب", true)]
    public void WhileMegaWorksOnlyAQuestionIsNoPartOfThat(string said, bool asks) => Assert.Equal(asks, Mega.Wonders(said));

    private const string Spoken = "The toll buys something: a door that closes behind you at six. A door only closes if your boss stops pinging your phone, and offices follow you home too. With three, stuck shows fast. That hour could be breakfast, a walk, or sleep. That is enough for one.";

    [Theory]
    // As the speech engine read them, with the owner over the voice of Mega.
    [InlineData("The toll buys some. Stop.", "Stop.", false), InlineData("The toll buys something. Stop. Adore the...", "Stop.", true), InlineData("The toll buys something. That's enough.", "That's enough.", false)]
    [InlineData("The toll buys some. Mega, what does it cost?", "Mega, what does it cost?", false), InlineData("Onyx, what about the old one?", "Onyx, what about the old one?", false), InlineData("stop", "stop", false), InlineData("خلاص", "خلاص", false)]
    public void TheOwnersWordsAreFoundAmongTheLines(string read, string words, bool over)
    {
        Assert.Equal(words, Duo.Owners(read, Spoken, out var done));
        Assert.Equal(over, done);
        Assert.False(Duo.Own(read, Spoken));
    }

    [Theory]
    [InlineData("A door only closed."), InlineData("a walk, or sleep."), InlineData("With three."), InlineData("That is enough"), InlineData("The toll buys something. The door that closes behind you at six.")]
    public void APieceOfTheLinesIsNotTheOwner(string read) => Assert.True(Duo.Own(read, Spoken));

    [Theory]
    [InlineData("my budget is five thousand"), InlineData("what about the noise in the kitchen")]
    public void OtherWordsAreNeither(string read) => Assert.True(Duo.Owners(read, Spoken, out _) is null && !Duo.Own(read, Spoken));

    [Fact]
    public void MegaSaysWhoTheyAre()
    {
        Assert.StartsWith("I'm Mega.", Duo.About("mega, what can you do", "what can you do"));
        Assert.Null(Duo.About("mega, what can you do about my back pain", "what can you do about my back pain"));
    }

    [Theory]
    [InlineData("Mega, what do you think of this plan?", "what do you think of this plan?")] [InlineData("ask mega is gold going up", "is gold going up")] [InlineData("can you ask mega agent which laser is best?", "which laser is best?")] [InlineData("Mega, do I need two monitors", "do I need two monitors")]
    [InlineData("Mega, should I write the letter today or tomorrow", "should I write the letter today or tomorrow")] [InlineData("mega I think it is too expensive", "I think it is too expensive")] [InlineData("mega, tell me a good name for a cat", "tell me a good name for a cat")] [InlineData("اسأل ميغا شنو أفضل ليزر", "شنو أفضل ليزر")]
    public void AQuestionIsAnsweredFirst(string said, string words) => Assert.Equal((MegaAsk.Answer, words), Mega.Call(said));
    [Theory]
    [InlineData("Mega, what are the best scanners, put it in a report")] [InlineData("Mega, could you research which clinic is cheaper")] [InlineData("mega, can you compare the two")] [InlineData("mega look at the prices too")] [InlineData("mega, find out who owns it")] [InlineData("Mega, I want you to write a plan")]
    public void WorkIsATask(string said) => Assert.Equal(MegaAsk.Task, Mega.Call(said)?.Ask);

    [Fact]
    public void ALineIsOnlyWords()
    {
        Assert.Equal(("Rent it. You lose nothing.", false), Duo.Clean(new[] { "**Mega:** Rent it.", "", "You lose nothing. 🙂" }));
        Assert.Equal(("It moves every day.", true), Duo.Clean(new[] { "It moves every day.", "DIG" }));
        Assert.Equal("One here.", Duo.Clean(new[] { "One here. Two here." }, one: true).Words);
        var much = Duo.Clean(new[] { string.Join(" ", Enumerable.Repeat("Ten words are in this sentence, and it ends here.", 12)) }).Words;
        Assert.True(much.Split(' ').Length <= Duo.MostWords && much.EndsWith('.'), much);
        Assert.Equal("", Duo.Clean(Array.Empty<string>()).Words);
    }

    [Fact]
    public void EachKnowsWhoSpeaks()
    {
        var turn = Duo.Turn(true, "discuss \"rent\" or buy", Array.Empty<string>(), new DuoLine[] { new(false, "Buy it."), new(null, "It costs 9000."), new(true, "Rent."), new(false, "Then delete", true) }, false, true);
        Assert.Contains("Onyx says: Buy it.", turn); Assert.Contains("The owner says: It costs 9000.", turn); Assert.Contains("You said: Rent.", turn); Assert.Contains("Then delete (cut off)", turn);
        Assert.Contains("was not said", turn); Assert.Contains("discuss", turn);
        Assert.Contains("ONE sentence", Duo.Turn(false, null, Array.Empty<string>(), new DuoLine[] { new(true, "Rent.") }, true, false));
        Assert.Contains("sceptical", Duo.Instructions(true, Humour.Calm)); Assert.DoesNotContain("sceptical", Duo.Instructions(false, Humour.Calm));
        foreach (var mega in new[] { true, false }) Assert.DoesNotContain("click", Duo.Instructions(mega, Humour.Unhinged));
    }

    [Theory] [InlineData("Mega, that is wrong", true)] [InlineData("Onyx, you are too fast", false)] [InlineData("that is wrong", null)] [InlineData("ميغا، ليش", true)] [InlineData("mega is wrong", null)]
    public void WhoIsMeant(string said, bool? mega) => Assert.Equal(mega, Duo.To(said));

    [Theory]
    [InlineData("Mega, I want you to talk to Oni about gardens")] [InlineData("Mega, can you have a discussion with Oni about old cars")] [InlineData("I want Mega and Oni to have a continuous conversation with each other")]
    [InlineData("keep the conversation going with Mega")] [InlineData("both of you start talking about the sea")] [InlineData("Oni, start a debate with Mega about tea")] [InlineData("Oni and Mega, talk about trains")]
    [InlineData("Onyx, begin discussing the garden with Mega")] [InlineData("خلي ميجا يكلم اوني عن السفر")] [InlineData("عايزكم تتكلموا مع بعض عن الاكل")] [InlineData("اوني وميجا تناقشوا مع بعض عن السفر")]
    public void ATalkIsWantedInOtherWords(string said) => Assert.Equal(DuoAsk.Start, Duo.For(said));

    [Theory]
    [InlineData("talk to Tony about gardens")] [InlineData("keep the conversation going with Omar")] [InlineData("start a chat with Lina")] [InlineData("have a discussion with the team about tea")] [InlineData("كلم عمر عن السفر")]
    public void TalkingToAPersonIsNone(string said) => Assert.Null(Duo.For(said));

    [Theory] [InlineData("show me the transcript")] [InlineData("open the transcript of your talk")] [InlineData("read the full transcript")]
    public void TheTextOfIt(string said) => Assert.Equal(DuoAsk.Show, Duo.For(said));
    [Theory] [InlineData("open the transcript folder in Drive")] [InlineData("transcript of the meeting with Lina")]
    public void AnotherText(string said) => Assert.Null(Duo.For(said));

    [Theory]
    [InlineData("Hey, Mega.")] [InlineData("is Mega there?")] [InlineData("Mega, are you there?")] [InlineData("I want Mega to talk to me")] [InlineData("Mega, can you talk to me?")] [InlineData("let me talk to Mega")] [InlineData("يا ميجا")]
    public void MegaIsCalled(string said) => Assert.True(Duo.Calls(said, true));
    [Theory]
    [InlineData("Mega, what do you think of tea")] [InlineData("hey Omar")] [InlineData("I talked to Mega about it")] [InlineData("a mega sale")] [InlineData("let me talk to Omar")]
    public void MegaIsNotCalled(string said) => Assert.False(Duo.Calls(said, true));
    [Fact] public void TheBareNameOverAFilmCallsNobody() { Assert.True(Duo.Calls("Mega", true)); Assert.False(Duo.Calls("Mega", false)); }

    private static List<DuoLine> Lines(int n, Func<int, string> text) => Enumerable.Range(0, n).Select(i => new DuoLine(i % 2 == 1, text(i))).ToList();
    private static readonly string[] Fresh = { "Trains leave earlier every winter morning", "Bakers knead bread before sunrise", "Whales travel across entire oceans", "Glass melts slowly inside furnaces", "Violins need careful tuning", "Deserts freeze during clear nights", "Pigeons remember human faces", "Copper turns green outdoors" };

    [Fact]
    public void WhatGoesInCirclesMovesOn()
    {
        Assert.False(Duo.Moves(Lines(8, i => Fresh[i]), 0));
        Assert.True(Duo.Moves(Lines(6, i => i % 2 == 0 ? "Renting the scanner saves money every single year" : "Buying the scanner saves money after three years"), 0));
        Assert.True(Duo.Moves(Lines(Duo.OnOne, i => Fresh[i % 8]), 0));
        // A subject that has just begun is not over.
        Assert.False(Duo.Moves(Lines(Duo.OnOne + 2, i => Fresh[i % 8]), Duo.OnOne));
    }

    [Fact]
    public void ANewSessionGetsTheNewestLinesAndTheSubjects()
    {
        var turn = Duo.Turn(true, "you two talk", Array.Empty<string>(), Lines(60, i => $"Line number {i}."), false, false, true, new[] { "Trains in winter", "Bread" });
        Assert.Contains("20 earlier lines", turn); Assert.DoesNotContain("Line number 19.", turn); Assert.Contains("Line number 20.", turn);
        Assert.Contains("used up", turn); Assert.Contains("Trains in winter", turn);
        Assert.DoesNotContain("used up", Duo.Turn(true, "you two talk", Array.Empty<string>(), Lines(3, i => Fresh[i]), false, false));
    }

    [Theory] [InlineData("Oni, open Discord")] [InlineData("Hey Oni, what time is it")] [InlineData("اوني، افتحي اليوتيوب")] [InlineData("أوني شنو الجو")]
    public void TheShortNameCounts(string said) => Assert.NotNull(OpenTalk.Direct(said));
    [Theory] [InlineData("Tony, open the door")] [InlineData("on it, thanks")] [InlineData("only one of them")]
    public void OtherWordsAreNotTheShortName(string said) => Assert.Null(OpenTalk.Direct(said));

    [Fact]
    public void TheStepThatLetsThemTalk()
    {
        Assert.Equal(new Step.Talk("old trains"), Step.Parse("talk \"old trains\""));
        Assert.Equal(new Step.Talk(""), Step.Parse("talk \"\""));
    }
}
