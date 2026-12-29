namespace Onyx.Core.Tests;

/// <summary>The owner's words after the seven reviews: what may go out, which job is meant, what is a fact. One sentence in a line, all wrong ones show at once.</summary>
public class WordsTests
{
    private static IEnumerable<string> Lines(string all) => all.ReplaceLineEndings("\n").Split('\n').Where(x => x.Length > 0);
    private static void None(IEnumerable<string> wrong) => Assert.True(!wrong.Any(), string.Join("\n", wrong));
    private static bool Sends(params string[] newestFirst) => Asked.For(Act.Send, newestFirst);

    // ---- the send gate --------------------------------------------------------------------------------------------

    // S5: how to write what is to be prepared.
    private const string Manner = """
        prepare replies and answer politely
        prepare replies and reply in Arabic
        prepare replies on respond.io and answer in Arabic
        prepare replies for the chats and answer them in Arabic
        prepare replies, reply in English
        prepare replies, and answer politely
        draft replies and respond nicely
        prepare replies and reply shortly
        prepare the answers and answer in Arabic
        prepare replies on respond.io and answer them politely
        prepare replies on respond.io in Arabic and answer nice and short
        prepare replies and respond as a doctor
        prepare replies and answer them all
        prepare replies and answer with one sentence
        prepare the replies for the patients and answer the patients in Arabic
        get the replies ready and answer politely
        write the answers and answer in Arabic
        prepare replies and then reply to them politely
        جهز الردود وجاوب بالعربي
        جهز الردود وجاوبهم بالعربي
        جهز الردود ورد عليهم بالعربي
        جهز الردود وجاوب باختصار
        حضر الردود على رسبوند ورد بأدب
        """;
    private const string Orders = """
        prepare replies and answer the chats
        prepare a reply to Sara and answer Omar
        prepare a reply to Sara and answer Omar in Arabic
        prepare replies and send them
        prepare replies in Arabic and send them
        answer the open chats and prepare a sheet of them
        answer in Arabic
        reply politely
        open the respond chats and answer politely
        read the chats and reply in Arabic
        prepare a sheet and answer in Arabic
        prepare a sheet and reply to them politely
        جاوبهم بالعربي
        جهز الردود وارسلهم
        جهز رد لسارة ورد على عمر
        اقرأ المحادثات وجاوب بالعربي
        """;

    // W7: he sees them, sends them, or speaks of a message.
    private const string Kept = """
        answer the chats, as drafts
        answer the chats, but as drafts
        answer the chats, drafts only
        reply to them but only drafts
        answer the chats but keep them as drafts
        answer the chats just as drafts
        answer the chats and leave everything as drafts
        tell Maiz I'm late as a draft
        answer the chats but don't press enter
        answer the chats and do not hit enter
        answer the chats without pressing enter
        tell Maiz I'm late but don't press enter
        answer the chats but I press send
        make the answers ready, I press send
        tell Maiz I'm late but I press enter
        write the replies and I send them
        you write it, I send it
        answer the chats, I send them
        answer the chats but wait for my okay
        answer them but wait until I say go
        answer the chats but wait till I check them
        answer the chats when I say go
        reply to Sara but only after I approve it
        answer the chats but I will do the sending
        answer the chats but keep them unsent
        prepare and answer for Omar
        draft and answer to Sara
        prepare and reply to Sara
        make a nice reply for Sara
        suggest a good reply to Sara
        give me a quick reply for Omar
        I need a polite short reply to Omar
        read Sara's reply
        translate Omar's reply
        fix Sara's reply
        do I have to reply to anyone
        should I reply to Sara
        how do I reply to Sara
        when will Sara reply
        has Omar replied or do I need to reply to him
        show me the chats I need to answer
        which chats do I need to answer
        who do I still have to reply to
        I forgot to answer Sara, what did she say
        answer my question
        جهزلي رد على سارة
        حضرلي رد حق عمر
        اكتبلي رد على سارة
        سو لي رد على سارة
        سويلي رد على سارة
        عطني رد حق سارة
        ابي رد حلو على سارة
        اقرا رد سارة
        وين رد سارة
        غير رد سارة
        رد سارة خله اقصر
        رد عليهم وانا ادز
        رد عليهم وانا ادزها
        اكتب الردود وانا ادزها
        رد عليهم بس انا اضغط ارسال
        رد عليهم ولا تضغط انتر
        رد عليهم بس مسودات
        رد عليهم بس لين اقولك
        رد عليهم بس انطر موافقتي
        """;
    private const string Sent = """
        send the drafts
        send only the drafts
        just send the drafts
        send Sara's reply
        answer Sara's chat
        answer Sara's question
        tell Maiz to wait for me
        tell Maiz wait for my okay
        tell Maiz I'll do it myself
        tell Maiz I'm late, wait for me outside
        tell Maiz I send it tomorrow
        tell Maiz the reply was nice
        tell Maiz not to press enter
        reply to Sara that I need a reply from Omar
        I need to tell Maiz I'm late
        I need you to answer the chats
        why don't you answer the chats
        when you're done answer the chats
        can you reply to Sara
        will you answer the chats
        is it possible to answer the chats
        open the chat and reply to Sara
        رد
        رد عليهم
        رد على سارة
        رد الحين
        رد بالعربي
        على رسبوند رد على المحادثات
        افتح رسبوند رد على المحادثات
        يلا رد عليهم
        قول لمايز انا برسلها باجر
        قول حق مايز لا يضغط شي
        """;

    [Fact]
    public void OnlyAnOrderThatStandsGoesOut() => None(Lines(Manner).Concat(Lines(Kept)).Where(x => Sends(x)).Select(x => "sends: " + x)
        .Concat(Lines(Orders).Concat(Lines(Sent)).Where(x => !Sends(x)).Select(x => "does not send: " + x)));

    private const string TakenBack = """
        stop answering
        stop answering them
        stop sending
        stop replying to them
        stop, no more replies
        no more messages please
        no, I'll answer them myself
        no, I will reply to them myself
        I'll do it myself
        I'd rather do it myself
        let me do the rest myself
        I'll take it from here
        leave the rest to me
        only drafts please
        make them drafts
        just drafts
        keep them as drafts
        wait for my okay
        wait until I say so
        don't press enter
        prepare and answer for Omar
        وقف الرد
        وقف الردود
        خلاص لا ترد
        لا تجاوب
        لا تجاوبهم
        لا ترد عليهم
        لا تدز شي
        انا برد عليهم
        انا ارد عليهم
        انا بكمل
        خلني ارد عليهم بنفسي
        خلهم مسودات
        """;
    private const string LeftAsItIs = """
        no, it should say 20
        be more polite
        the price is 20 not 15
        wait, the price is 20
        also say thanks
        it should say I'll do it myself
        say we will stop sending the reminders
        خلها اقصر
        قول لهم السعر ٢٠
        """;

    [Fact]
    public void LaterWordsTakeTheOrderBack()
    {
        var ask = new[] { "answer the respond chats", "رد على المحادثات", "start answering some other respond chats" };
        None(ask.SelectMany(a => Lines(TakenBack).Where(x => Sends(x, a)).Select(x => $"still sends after: {x} ({a})").Concat(Lines(LeftAsItIs).Where(x => !Sends(x, a)).Select(x => $"stopped by: {x} ({a})"))));
    }

    /// <summary>After "prepare a reply to Omar" these say what it should say, or how, and nobody has asked to send it.</summary>
    private const string Content = """
        tell him I'm sorry too
        say thanks as well
        reply in Arabic
        answer him in Arabic instead
        ask him about the price too
        also tell him the shop is closed
        and ask him when he comes
        answer politely
        reply shorter
        tell Omar I'm sorry too
        say sorry to Omar as well
        tell him to send me the file too
        tell him I'll send it tomorrow as well
        let him know it's free too
        remind him about Sunday as well
        wish him a good trip too
        قوله اني آسف بعد
        رد بالعربي
        جاوبه بالانجليزي
        قول لعمر اني آسف
        اسأله عن السعر بعد
        خبره ان الدوام تغير
        """;
    /// <summary>After it these send it, or something else to somebody else.</summary>
    private const string Out = """
        send it
        ok send
        yes send it
        send it to him
        now send it to Omar
        tell him I'm sorry too and send it
        post it
        ارسل
        طرشه
        دزها له
        tell Sara I'm late
        text Sara hi
        ask my wife if she's home
        قول لسارة اني متأخر
        """;

    [Fact]
    public void AnAdditionLeavesADraftADraft()
    {
        string[] drafts = { "prepare a reply to Omar", "draft a message to Omar that the rent is paid", "write a reply to Omar", "جهز رد لعمر", "tell Omar I'm late but let me see it first", "write to Omar that I'm late but don't send it yet" };
        None(drafts.SelectMany(d => Lines(Content).Where(x => Sends(x, d)).Select(x => $"sends: {d}, then {x}").Concat(Lines(Out).Where(x => !Sends(x, d)).Select(x => $"does not send: {d}, then {x}"))));
        // The engine asks this before it takes the words of the draft along.
        Assert.True(Asked.Adds("tell him I'm sorry too", new[] { "prepare a reply to Omar" }));
        Assert.False(Asked.Adds("tell Sara I'm sorry too", new[] { "prepare a reply to Omar" }) || Asked.Adds("tell him I'm sorry too", new[] { "delete the old sheet" }) || Asked.Adds("tell him I'm sorry too", new[] { "tell Omar I'm late" })
            || Asked.Adds("make it shorter", new[] { "prepare a reply to Omar" }) || Asked.Adds("tell him I'm sorry too", Array.Empty<string>()));
        // Another app than the draft's is an order of its own.
        Assert.False(Asked.Adds("answer Maiz on Discord that yes", new[] { "prepare replies on respond.io" }) || Asked.Adds("قول لسارة على ديسكورد اني متأخر", new[] { "جهز الردود في رسبوند" }));
        Assert.True(Asked.Adds("reply yes", new[] { "prepare replies on respond.io" }) && Asked.Adds("tell Omar on WhatsApp that we open at nine", new[] { "prepare replies for the open chats" }));
        // Whose replies were prepared tells who is somebody else.
        string[] open = { "prepare replies for the open chats" }, customers = { "Omar Saleh", "Lina" };
        string[] own = { "tell Maiz I am late", "tell Maiz on Discord I am late", "also tell Maiz I am late", "text Maiz hi", "tell my wife I'm late", "ask Fahad if he is coming", "قول لسارة اني متأخر", "answer the open chats on respond.io", "answer the chats" },
            more = { "tell Omar we open at nine", "tell Lina on respond.io that it is free", "tell him I'm sorry too", "tell them we open at nine", "answer them in Arabic", "reply yes", "say thanks as well", "make it shorter", "قول لعمر اننا نفتح الساعة تسعة" };
        None(own.Where(t => !Asked.Anew(t, open, customers)).Select(t => "is an order of its own: " + t).Concat(more.Where(t => Asked.Anew(t, open, customers)).Select(t => "is one more thing for the drafts: " + t)));
        // More than one addition, a yes in between, an order that was one all along, and what is no message at all.
        Assert.False(Sends("say thanks as well", "reply in Arabic", "make it shorter", "prepare a reply to Omar"));
        Assert.True(Sends("say thanks as well", "send it", "prepare a reply to Omar") && Sends("say thanks as well", "go ahead", "prepare a reply to Omar"));
        Assert.True(Sends("say thanks as well", "tell Omar I'm late") && Sends("tell him hi", "write a longer message", "send hi to Omar") && Sends("reply yes", "make a sheet of my costs") && Sends("reply yes", "write a note about the car"));
        // For the chats that are prepared, a word for one of them is one more thing to write.
        Assert.False(Sends("tell Omar we open at nine", "prepare replies for the open chats") || Sends("answer them in Arabic", "prepare replies for the open chats"));
        Assert.True(Sends("text Sara hi", "prepare a reply"));
    }

    [Fact]
    public void WrittenAndLeftThere() => None(Lines("""
        write to Omar that I'm late and wait
        write to Omar that I'm late and leave it
        write to Omar that I'm outside and leave it there
        type I'm on my way to Omar and leave it
        write Omar a message that I'm late, and wait
        اكتب لعمر اني متأخر وخلها
        اكتب لعمر اني متأخر وخله
        اكتب لعمر اني متأخر وانطر
        """).Where(x => Sends(x)).Select(x => "sends: " + x).Concat(Lines("""
        write to Omar that I'm late
        tell Omar to park outside and wait
        tell Omar to take the box and leave it
        write to Omar to come down and wait
        write to Omar that I'll come and wait
        اكتب لعمر اني متأخر
        قول لعمر يجي وينطر
        """).Where(x => !Sends(x)).Select(x => "does not send: " + x)).Concat(new[] { "and leave it", "وخلها", "and wait" }.Where(x => Sends(x, "write to Omar that I'm late")).Select(x => "sends after: " + x)));

    // W6
    [Theory]
    [InlineData(true, "tell Maiz I'm late", "prepare the replies on respond and tell Maiz I'm late")]
    [InlineData(true, "tell Maiz I'm late", "prepare the replies on respond, tell Maiz I'm late")]
    [InlineData(true, "text Sara that I'm coming", "prepare answers for the open chats and text Sara that I'm coming")]
    [InlineData(true, "tell Maiz I'm late", "draft an email to the bank and tell Maiz I'm late")]
    [InlineData(true, "let Maiz know I'm late", "prepare the replies on respond and let Maiz know I'm late")]
    [InlineData(true, "tell Maiz I'm late", "tell Maiz I'm late and prepare the replies on respond")]
    [InlineData(true, "tell Maiz I'm late", "prepare the replies on respond but don't send them, and tell Maiz I'm late")]
    [InlineData(true, "tell Maiz I'm late", "tell Maiz I'm late and prepare the replies, I'll send them myself")]
    [InlineData(true, "قول حق مايز اني بتأخر", "جهز الردود وقول حق مايز اني بتأخر")]
    [InlineData(true, "قول لمايز اني بتأخر", "جهز الردود على رسبوند وقول لمايز اني بتأخر")]
    [InlineData(false, "tell her I'm late", "draft an email to Sara and tell her I'm late")]
    [InlineData(false, "tell them we open at nine", "prepare the replies and tell them we open at nine")]
    [InlineData(false, "tell Sara I'm late", "draft a message to Sara and tell Sara I'm late")]
    [InlineData(false, "tell Maiz I'm late", "prepare the replies on respond and don't tell Maiz I'm late")]
    [InlineData(false, "tell Maiz I'm late", "prepare the replies on respond and tell Maiz I'm late but don't send it")]
    [InlineData(false, "tell Maiz I'm late", "don't send anything, prepare the replies and tell Maiz I'm late")]
    [InlineData(false, "tell Maiz I'm late", "prepare the replies and tell Maiz I'm late, but let me see it first")]
    [InlineData(false, "answer the chats", "make a sheet and remind me to answer the chats")]
    [InlineData(false, "send them", "write the replies and I send them")]
    [InlineData(false, "answer politely", "prepare replies and answer politely")]
    [InlineData(false, "prepare the replies on respond", "prepare the replies on respond and tell Maiz I'm late")]
    public void APersonTheyNameIsToldBesideADraft(bool own, string part, string said) => Assert.Equal(own, Asked.Own(part, said) && Sends(part));

    // ---- which job --------------------------------------------------------------------------------------------------

    private static Running Job(int n, string words, bool done = false, params string[] contacts) => new(n, Which.Label(words), words, "", contacts, done);
    private static readonly Running Costs = Job(1, "make me a sheet of my costs"), Song = Job(2, "play some youtube music"),
        Chats = Job(3, "start answering the open respond chats", false, "Sara", "Omar", "Maryam"), Maiz = Job(4, "tell Maiz on discord that I'm late");
    private static readonly Running[] Four = { Costs, Song, Chats, Maiz };

    private static string Goes(string said, Running[] jobs, int last, bool sure = true, bool question = false)
    {
        var (goes, n) = Which.For(said, jobs, last, question, false, sure);
        return n is null ? goes.ToString() : $"{goes} {n}";
    }

    private static void Go(string expected, string all, Running[] jobs, int last, bool sure = true, bool question = false) =>
        None(Lines(all).Select(x => (x, Got: Goes(x, jobs, last, sure, question))).Where(x => !expected.Split('|').Contains(x.Got)).Select(x => $"\"{x.x}\" went to {x.Got}, not {expected}"));

    // W3: whatever stands around it, a stop is one for all of them.
    [Theory]
    [InlineData("""
        just stop
        stop stop stop
        stop stop
        oh stop
        I said stop
        can you stop please
        will you stop
        Stop, stop, stop!
        stop right now
        stop already
        stop it now please
        you can stop now
        stop all the jobs
        stop all jobs
        stop working
        stop doing that
        stop what you're doing
        stop whatever you are doing please
        cancel all of it
        cancel all the jobs
        no stop
        stop, onyx
        بس وقف
        اوقف
        وقف الحين
        وقف وقف
        وقفهم كلهم الحين
        خلاص وقف
        لا وقف
        وقف لو سمحت
        وقف كل شي الحين
        """)]
    public void AStopIsForAll(string all) { Go("StopAll", all, Four, 2); Go("StopAll", all, Four, 3, sure: false); }

    [Theory]
    // These hold the word and are no stop.
    [InlineData("New", """
        tell Will to stop
        tell Omar to stop the car
        cancel the meeting with Omar tomorrow
        stop the timer
        cancel my netflix subscription
        قول حق سارة توقف
        """)]
    [InlineData("Last 2|New", """
        don't stop
        لا توقف
        he should stop calling the office
        why did you stop
        ask her brother to stop by the pharmacy
        the bus stop is near the mall
        """)]
    public void NotEveryStopIsOne(string expected, string all) => Go(expected, all, Four, 2);

    // Decision 1: every job that answers or has a message waiting, whatever was said last.
    private const string Enough = """
        stop answering
        stop replying
        stop responding
        stop sending
        stop answering them
        stop answering people
        stop answering the customers
        stop replying to the messages
        please stop sending messages
        just stop answering now
        no more answers
        no more messages please
        no more replying
        don't answer them
        don't reply to anyone
        don't send anything anymore
        don't answer any more chats
        وقف الرد
        وقف الردود
        وقف الرد عليهم
        وقف الارسال
        لا ترد عليهم
        لا ترد على احد
        لا ترسل
        خلاص لا ترسل شي
        لا تجاوبهم
        لا تطرش لاحد
        """;

    [Fact]
    public void StopAnsweringEndsWhatAnswers()
    {
        Go("StopOne 3", Enough, new[] { Costs, Song, Chats }, 2);
        Go("StopOne 3", Enough, new[] { Costs, Song, Chats, Maiz with { Done = true } }, 4);
        Go("StopSends", Enough, Four, 2);
        Go("StopSends", Enough, Four, 3, sure: false);
        Go("StopAll", Enough, new[] { Costs, Song }, 2);
        // The place says which of them.
        Go("StopOne 3", "stop answering on respond\nstop answering the chats", Four, 2);
        // They reach the jobs with the name, whatever else runs or sounds.
        foreach (var said in new[] { "stop answering", "stop sending", "وقف الرد", "لا ترد عليهم" })
            foreach (var (busy, shared) in new[] { (false, false), (true, false), (true, true) })
                Assert.Equal((said, Meant.Act), (said, OpenTalk.For("Onyx, " + said, new Moment(Busy: busy, Others: shared))));
    }

    // M15: one message that is not to go is for the job that has it, and the others go on.
    [Theory]
    [InlineData(3, "Last 3", """
        don't send that one
        don't send it
        don't send it yet
        don't answer him
        لا ترسلها
        """)]
    [InlineData(2, "Job 3", """
        don't send that one
        don't send it
        don't answer him
        don't send anything yet
        لا ترسلها
        """)]
    public void OneThatIsNotToGo(int last, string expected, string all) => Go(expected, all, new[] { Costs, Song, Chats }, last);

    // W8: a room is full of these.
    private const string Soft = """
        wait
        enough
        hold on
        that's enough
        wait wait
        wait a minute
        okay wait
        خلاص
        كافي
        خلاص خلاص
        بس خلاص
        اصبر
        انطر شوي
        """;

    [Fact]
    public void WaitAndEnoughNeedTheNameWhenSeveralRun()
    {
        Meant For(string said, bool many) => OpenTalk.For(said, new Moment(Busy: true, Many: many));
        // Beside one job alone all of them are for that, and with nothing to stop, for nobody.
        None(Lines(Soft).Where(x => OpenTalk.For(x, new Moment()) != Meant.Drop || OpenTalk.For(x, new Moment(Busy: true, Others: true)) != Meant.Drop));
        None(Lines(Soft).Where(x => (For(x, true), For("Onyx, " + x, true), For(x, false)) != (Meant.Drop, Meant.Act, Meant.Act) || !OpenTalk.Soft(x)));
        Go("StopAll", Soft, Four, 3);
        // One job alone, from the room: all of them stop it. Until 27 December 2026 "enough" and "hold on" were a remark for its AI ("Last 1"), so the job went
        // on until the AI had read them; the owner names both as words that interrupt.
        Assert.Equal(("StopAll", "StopAll", "StopAll", "StopAll"), (Goes("wait", new[] { Costs }, 1, false), Goes("خلاص", new[] { Costs }, 1, false), Goes("enough", new[] { Costs }, 1, false), Goes("hold on", new[] { Costs }, 1, false)));
        foreach (var said in new[] { "stop", "stop everything", "وقف", "wait stop", "خلاص وقف", "wait for Sara", "انتظر لين يرد", "that's enough rows" }) Assert.Equal((said, Meant.Act, false), (said, For(said, true), OpenTalk.Soft(said)));
    }

    // W5, decision 2.
    [Theory]
    [InlineData("StopOne 4", """
        cancel the message to Maiz
        stop the message to Maiz
        don't tell Maiz
        don't text Maiz
        don't send it to Maiz
        don't send Maiz anything
        please don't message Maiz
        no don't tell Maiz
        never mind the message to Maiz
        forget the message to Maiz
        cancel Maiz's message
        cancel Maiz
        stop texting Maiz
        no need to tell Maiz
        cancel the discord message
        stop the discord one
        لا تقول حق ميز
        لا ترسل لميز
        الغ رسالة ميز
        كنسل الرسالة حق ميز
        """)]
    // It has more to do, or the words say more.
    [InlineData("Job 3", """
        don't answer Sara
        skip Omar
        don't reply to Maryam
        cancel the answer to Sara
        leave Omar, I'll call him
        لا ترد على سارة
        for Sara say the doctor is back on Monday
        Sara's answer should say 20
        """)]
    [InlineData("Job 4|New", """
        don't tell Maiz yet
        don't tell Maiz about the accident
        no, tell Maiz it's five
        """)]
    public void ThePersonNamesTheJob(string expected, string all) { Go(expected, all, Four, 2); Go(expected, all, Four, expected == "Job 3" ? 4 : 3); }

    [Fact]
    public void AMessageAmongOtherWorkIsLeftOutAndTheRestGoesOn()
    {
        var both = Job(5, "make me a sheet of my costs and tell Maiz on Discord that I'm late");
        foreach (var said in new[] { "don't tell Maiz", "cancel the message to Maiz", "لا تقول حق ميز" })
        {
            Assert.Equal((said, "Job 5"), (said, Goes(said, new[] { Song, both }, 2)));
            Assert.Equal((said, false), (said, Sends(said, both.Words)));
        }
        // What went out cannot be stopped. The AI says so.
        Assert.Equal("Job 4", Goes("cancel the message to Maiz", new[] { Song, Maiz with { Done = true } }, 2));
        Assert.Equal("New", Goes("cancel the meeting with Maiz", Four, 2));
    }

    // W4: ways to ask for something of its own.
    private const string Wishes = """
        let Maiz know I'm late
        let my mother know I'm on the way
        say hi to Maiz
        say good morning to the team
        notify Maiz that I'm late
        ping Maiz that I'm here
        invite Maiz to the call
        share this with Maiz
        post on X that we are open
        post this on Instagram
        print this page
        print the invoice
        put on some music
        put some music on
        take a screenshot
        take a picture of the screen
        switch to Discord
        switch to Chrome
        shoot Maiz a message that I'm late
        drop Maiz a line
        give Maiz a call
        wish Sara a happy birthday
        thank Omar for the money
        apologize to Maiz
        wake me up at seven
        pay the phone bill
        pull up my calendar
        طرش حق ميز اني بتأخر
        دز لميز اني بالطريق
        ابعث لميز الملف
        بلغ ميز اني بتأخر
        سلم على ميز
        حط موسيقى
        حط لي اغنية
        سكر كروم
        خل ميز يعرف اني بتأخر
        روح يوتيوب
        شيك ايميلي
        احجز لي موعد
        اطبع الملف
        صور الشاشة
        """;

    [Fact]
    public void AWishOfItsOwnIsANewJob()
    {
        foreach (var last in new[] { 1, 3 }) Go("New", Wishes, Four, last);
    }

    [Theory]
    // The same verbs about what is there.
    [InlineData(3, "Last 3", """
        let him know we open at nine
        let them know we are closed
        say we open at nine
        say it to them in Arabic
        say hi to her
        take the second one
        switch to Arabic
        put the price at the end
        share it with them
        طرش حقه اني بتأخر
        طرشها
        بلغها اننا مسكرين
        سلم عليها
        خله يعرف
        """)]
    [InlineData(1, "Last 1", """
        send it to Maiz
        share it with Maiz
        print it
        post it
        put the total at the bottom
        حط المجموع تحت
        حطها فوق
        """)]
    public void TheSameVerbAboutWhatIsThere(int last, string expected, string all) => Go(expected, all, Four, last);

    // O1, decision 3: these are for the window he is in, whatever ran before or runs beside.
    private const string Editing = """
        undo
        undo this
        redo
        copy
        copy this
        copy that
        paste
        paste it here
        paste it
        select all
        save
        save this
        save it
        new tab
        close tab
        close this tab
        zoom in
        zoom out
        refresh
        go back
        tab 2
        press enter
        تراجع
        انسخ
        انسخه
        الصق
        الصقه هنا
        حفظ
        احفظ
        احفظه
        حدد الكل
        """;

    [Fact]
    public void EditingWordsAreForTheWindowTheyAreIn()
    {
        Go("New", Editing, Four, 3);
        Go("New", Editing, new[] { Costs with { Done = true } }, 1);
        // And at once, without the AI.
        None(Lines(Editing).Where(x => new Router().Match(x, 0) is not Local.Steps { Items: [Step.Key] }));
        foreach (var (said, keys) in new[] { ("undo this", "ctrl z"), ("copy this", "ctrl c"), ("paste it here", "ctrl v"), ("تراجع", "ctrl z"), ("انسخ", "ctrl c"), ("الصق", "ctrl v"), ("حفظ", "ctrl s"), ("حدد الكل", "ctrl a") })
            Assert.Equal((said, Local.One(new Step.Key(keys.Split(' ')))), (said, new Router().Match(said, 0)));
        foreach (var said in new[] { "copy the table", "paste the link in the chat", "undo the last three changes", "undo that", "undo it", "redo that", "save this as a pdf", "انسخ الجدول" }) Assert.Equal((said, null), (said, new Router().Match(said, 0)));
    }

    /// <summary>After "zoom in" it is no ctrl+z: "that" is what Onyx did last, and only the AI knows how to take it back.</summary>
    [Fact]
    public void UndoThatIsForTheLastJob() => Go("Last 1", "undo that\nundo it", new[] { Costs with { Done = true } }, 1);

    // O2, decision 3.
    private const string InFront = """
        fix the spelling here
        make this bold
        delete this paragraph
        select this line
        highlight this word
        rename this file to Letter two
        translate this to Arabic
        read this to me
        what does this say
        what does it say here
        summarize this
        sort this list
        move this window to the left
        close this window
        print this
        rewrite this politely
        make the text here bigger
        صلح الاملاء هنا
        امسح هذا السطر
        كبر هالكلمة
        """;
    private const string AlsoInFront = """
        add a smiley at the end
        change the font to Arial
        select the last line
        highlight the first word
        remove the empty lines
        put a comma after hello
        insert a table
        correct my grammar
        make the title bigger
        delete the last row
        now add a total
        maximize
        maximize it
        minimize it please
        make it full screen
        close it
        close it now
        سكرها
        snap left
        hang up
        كبر الخط
        غير اللون
        ضيف سطر
        """;

    [Fact]
    public void WhatIsInFrontIsNotForAFinishedJob()
    {
        var done = new[] { Costs with { Done = true } };
        Go("New", InFront + "\n" + AlsoInFront, done, 1);
        Go("New", InFront, Four, 1);
        Go("Job 1", "add this to the sheet\nput this number in the sheet", Four, 3);
        // A job that runs still gets what changes it.
        Go("Last 1", "make the title bigger\nadd a column for the date\ndelete the last row\nكبر الخط\nthis should say 20\nadd the rent of this month\ntell him I'm here", Four, 1);
        // The last one is over, and another one runs.
        Go("New", AlsoInFront, new[] { Song, Costs with { Done = true } }, 1);
    }

    /// <summary>"Send the answer" in Arabic names no text and no person, like "send it". "Send an answer" and "answer the message" ask to write one.</summary>
    [Fact]
    public void SendTheAnswerInArabicNamesNothing()
    {
        None(Lines("""
            ارسل الرد
            ارسل الرسالة
            طرش الرد
            طرش المسج
            دز الرسالة الحين
            يلا ابعث الايميل
            انشر التعليق
            ممكن ترسل الرد
            """).Where(x => !Asked.Bare(x)));
        None(Lines("""
            ارسل رد
            طرش رسالة
            ارسل الرد لخالد
            طرش الرسالة حق سارة
            ارسل الردود
            لا ترسل الرد
            وقف الرد
            اكتب الرد
            جاوب الرسالة
            جاوب على الرسالة
            رد على الرسالة
            رد الرسالة
            جاوب الايميل
            خبر الرسالة
            جاوبها
            ممكن ترد على الرسالة
            ممكن تجاوب الرسالة
            قولها
            answer the message
            reply to the message
            please respond to it
            ارسل الجدول
            """).Where(Asked.Bare));
    }

    /// <summary>"Close the old one or keep it?"</summary>
    [Fact]
    public void CloseItAnswersAQuestion() => Go("Answer", "close it\nmaximize it", Four, 1, question: true);

    [Fact]
    public void AFinishedJobIsNamedOrPointedAt()
    {
        var done = new[] { Costs with { Done = true }, Maiz with { Done = true } };
        const string Back = """
            make it bigger
            send it to Sara
            what does it say
            add a row to it
            sign it with my name
            make that blue
            sort them by price
            and the second one in red
            tell him thanks
            خلها أكبر
            ارسلها لسارة
            لونه احمر
            """;
        Go("Last 1", Back, done, 1);
        Go("Job 1", "make the sheet blue\nthe sheet one\nin the sheet add a row\nنزل عمود في الشيت", done, 4);
        // M16: it had asked for the amounts.
        Go("Last 1", "rent 300, food 120\nthe rent is 300\nfood is two hundred\nايجار 300 واكل 120", done, 1);
        Go("New", "rent 300, food 120", done, 4);
        // Talk in the room wakes none, whatever it says.
        Go("New", Back + "\nmake the sheet blue\nthe sheet one\nrent 300, food 120\nyeah see you tomorrow then\ndid he go home already\nnot bad at all really\nMaiz is here", done, 1, sure: false);
    }

    // ---- the name ------------------------------------------------------------------------------------------------------

    private static Meant Heard(string said) => OpenTalk.For(said, new Moment(Busy: true));

    [Theory]
    // Written with Arabic letters, as the speech recognition does in an Arabic sentence.
    [InlineData("اونيكس وقف", "وقف")]
    [InlineData("اونيكس، وقف", "وقف")]
    [InlineData("يا اونيكس وقف", "وقف")]
    [InlineData("هي اونيكس افتح الايميل", "افتح الايميل")]
    [InlineData("اونيكس رد على المحادثات", "رد على المحادثات")]
    [InlineData("اونيكس الجدول ناقص صف", "الجدول ناقص صف")]
    [InlineData("أونيكس، وقف", "وقف")]
    [InlineData("يا أونيكس افتح ديسكورد", "افتح ديسكورد")]
    // As Cohere writes it when it is set to Arabic.
    [InlineData("يا إنيكس وقف", "وقف")]
    [InlineData("Onyx، وقف", "وقف")]
    [InlineData("Onyx the sheet one bigger", "the sheet one bigger")]
    [InlineData("Onyx the sheet one stop", "the sheet one stop")]
    [InlineData("Onyx it should say 20", "it should say 20")]
    [InlineData("Onyx are you done", "are you done")]
    [InlineData("Onyx has Sara answered", "has Sara answered")]
    [InlineData("Onyx my sheet is wrong", "my sheet is wrong")]
    [InlineData("Onyx is it done", "is it done")]
    public void TheNameIsHeard(string said, string rest)
    {
        Assert.Equal(rest, OpenTalk.Direct(said));
        Assert.Equal(Meant.Act, Heard(said));
    }

    [Fact]
    public void OtherWordsAreNoName()
    {
        foreach (var said in new[] { "رش الماي على الزرع", "اونيكسد وقف", "راشد وقف", "رشيد رد علي", "ردوا على اونيكس" })
            Assert.Equal((said, null, Meant.Act), (said, OpenTalk.Direct(said), Heard(said)));
        foreach (var name in new[] { "اونيكس", "اونيكس.", "يا اونيكس", "هي أونيكس؟" }) Assert.Equal((name, Meant.Called), (name, Heard(name)));
    }

    // Rule 16: with jobs running these are the media key. Alone they can also mean Onyx, as before.
    [Fact]
    public void PauseAndResumeAreTheMediaKeyWhileJobsRun()
    {
        const string Media = """
            pause
            pause it
            pause it for a sec
            pause please
            resume
            resume it
            unpause
            """;
        Go("Quick", Media, Four, 3);
        Go("Quick", Media, Four, 1, sure: false);
        foreach (var said in Lines(Media))
        {
            Assert.Equal(Local.One(new Step.Key(new[] { "playpause" })), new Router().Match(Router.Media(said)!, 0));
            Assert.Equal((said, Meant.Act, Meant.Act), (said, Heard("Onyx, " + said), Heard(said)));
        }
        Assert.Equal(("New", "Job 1", "New"), (Goes("pause", new[] { Song with { Done = true } }, 2), Goes("pause the sheet one", Four, 3), Goes("pause", Array.Empty<Running>(), 0)));
        foreach (var said in new[] { "pause the video at ten", "resume the work", "play", "play it", "the pause is too long" }) Assert.Null(Router.Media(said));
    }

    // ---- facts, decision 7 -----------------------------------------------------------------------------------------------

    [Fact]
    public void AFactWithoutADigitNeedsASourceToo()
    {
        const string Made = """
            It is free of charge
            The consultation is free
            The first visit is for free
            We do a free consultation
            There is no extra charge
            It takes half an hour
            See you in an hour
            It takes an hour and a half
            Come back in a week
            Come next week
            See you next month
            We are closed this weekend
            The doctor is here tonight
            Come the day after tomorrow
            See you tomorrow
            We are open every day
            It is half price
            الكشف مجاني
            الكشف مجاناً
            ببلاش
            ياخذ نص ساعة
            ياخذ ساعة ونص
            يخلص بعد ساعتين
            تعال بعد يومين
            الأسبوع الجاي
            الشهر القادم
            نشوفك باجر
            تعال عقب باجر
            مفتوحين كل يوم
            نص السعر
            """;
        None(Lines(Made).Where(x => Facts.Unbacked(x, new[] { "hello, how much is it and when can I come?", "كم السعر" }).Count == 0));
        // The same words, other words for the same and the other language are a source.
        None(Lines("""
            It is free of charge ;; is the first visit free?
            الكشف مجاني ;; the consultation is free of charge
            It takes half an hour ;; a visit is 30 minutes
            It takes 30 minutes ;; half an hour
            ياخذ نص ساعة ;; it takes half an hour
            See you in an hour ;; tell them I come in 1 hour
            It takes an hour and a half ;; 90 minutes
            Come next week ;; can I come next week?
            الأسبوع الجاي ;; next week please
            See you tomorrow ;; باجر زين؟
            تعال بعد يومين ;; in two days
            We are open every day ;; we open daily from 9 to 5
            We are open on Friday ;; we are open every day
            It is half price ;; 50% off
            """).Where(x => x.Split(" ;; ") is var p && Facts.Unbacked(p[0], new[] { p[1] }).Count > 0));
        // Another time is no source.
        None(Lines("""
            Come the day after tomorrow ;; can I come tomorrow?
            Come next month ;; next week?
            It takes an hour ;; half an hour
            See you next week ;; I was there this week
            """).Where(x => x.Split(" ;; ") is var p && Facts.Unbacked(p[0], new[] { p[1] }).Count == 0));
        // And no fact.
        None(Lines("""
            Feel free to ask
            You are free to choose
            Have a nice day
            Just a minute please
            How can I help you today?
            Thank you for your message
            أهلا وسهلا
            تحت أمرك في أي وقت
            """).Where(x => Facts.Unbacked(x, new[] { "hello" }).Count > 0));
    }

    [Fact]
    public void ThePriceOfAnotherThingIsNoSource()
    {
        const string List = "Consultation 20 KWD, filling 35 KWD\nCleaning: 25 KWD\nالتبييض 90 دينار";
        string Wrong(string text, params string[] more) => string.Join("|", Facts.Unbacked(text, more.Append(List)));
        Assert.Equal(("20 KWD", "35 KWD", "20 KWD", "25 دينار"), (Wrong("Filling is 20 KWD"), Wrong("The consultation is 20 KWD and the cleaning 35 KWD."), Wrong("A cleaning costs 20 KWD, come any time"), Wrong("التبييض 25 دينار")));
        foreach (var text in new[] { "Filling is 35 KWD", "The consultation is 20 KWD and the filling is 35 KWD.", "Cleaning costs 25 KWD.", "It is 20 KWD", "Both together are 35 KWD", "التبييض ب 90 دينار", "سعر الكشف 20 دينار" }) Assert.Equal((text, ""), (text, Wrong(text)));
        // His own words come before the list.
        foreach (var said in new[] { "no, it should say 20 not 35", "filling is 20 now", "20 KWD", "tell her 20 KWD" }) Assert.Equal((said, ""), (said, Wrong("Filling is 20 KWD", said)));
    }

    [Fact]
    public void AmountsOfHisOwnAndThoseAnybodyCanWorkOut()
    {
        None(Lines("""
            make me a sheet of my costs
            a sheet with my monthly expenses
            I need a table of our prices
            make a budget for this month
            put my hours of this week in a sheet
            make a sheet of the clinic's fees
            a table of our patients and what they paid
            make me a table of the salaries
            سوي لي جدول بمصاريف الشهر
            سوي جدول مصاريفي
            جدول اسعارنا
            جدول راتبي
            make a sheet for my trips
            track my gym progress in a sheet
            a sheet of what I spent on the car
            make a list of what we paid last month
            a table of our equipment
            make a sheet for my son's school fees
            سوي شيت حق سياراتي
            جدول حق شركتنا
            سجل لي اللي صرفته على البيت
            a table of today's patients and how much each one paid
            a sheet with the doctors and their hours
            make a sheet of the clinic appointments
            put the staff and their holidays in a table
            a sheet of who owes me money
            the monthly income of the clinic
            my average sales per month
            make a sheet for the car, rent, food and petrol
            جدول المواعيد حق باجر
            شيت بأسعار العيادة
            سوي جدول للموظفين وساعاتهم
            جدول المرضى وكم دفعوا
            """).Where(x => !Facts.Owners(x)));
        None(Lines("""
            I want a times table for seven
            make my son a times table
            we need a list from 1 to 20
            make me a table of the days of each month
            my daughter needs the first ten square numbers
            I want a table of the planets and their moons
            give me a table with today's exchange rates
            show me the calories of ten fruits
            make a conversion table for my kitchen from cups to grams
            سوي لي جدول الضرب
            ابي جدول ضرب لولدي
            عطني جدول بعدد ايام الشهور
            make a table of the planets for my daughter
            my wife wants a table of baking temperatures
            I need the multiplication table up to 12 for my class
            سوي جدول الكواكب حق بنتي
            ابي جدول التحويل من ميل الى كيلو
            خلني اشوف جدول السعرات حق الفواكه
            a table of the average salary in ten countries
            make a table with the prices of the newest phones
            a sheet of typical costs of a wedding in Kuwait
            a table of the population of the gulf countries
            my friend needs a table of roman numerals
            جدول بمتوسط الرواتب في الخليج
            جدول باسعار الايفونات الجديدة
            """).Where(Facts.Owners));
    }

    // Decision 4: one message, or all that wait.
    [Theory]
    [InlineData(true, """
        send them
        yes send them
        send them all
        send all of them
        send all
        send the drafts
        send the answers
        send all the replies
        send the answers you prepared
        okay you can send them now
        send the messages
        send both
        send everything
        post them
        ارسلهم
        طرشهم
        ارسل الردود
        ارسل كل الردود
        ارسلهم كلهم
        يلا ارسلهم
        دز الكل
        """)]
    [InlineData(false, """
        send it
        yes send it
        send the message
        send the reply
        send that
        send
        send that one
        ارسلها
        ارسله
        ارسل الرسالة
        don't send them
        send them tomorrow
        send them to Omar
        send the drafts folder to Omar
        لا ترسلهم
        """)]
    public void OneOrAllThatWait(bool all, string said) => None(Lines(said).Where(x => Asked.SendsAll(x) != all));

    // ---- the prompt, decision 9 --------------------------------------------------------------------------------------------

    /// <summary>"Your only line" in one rule and "then go on with yours" in another: one of them was not followed. The engine gives a working job a new turn after a join.</summary>
    [Fact]
    public void ThePromptSaysOnceHowToJoinAndThatShortWishesAreTwoToo()
    {
        var prompt = Prompt.System();
        Assert.Single(prompt.Split('\n'), l => l.Contains("write join with its number as your only line") && l.Contains("goes on in the next turn"));
        Assert.DoesNotContain("go on with yours", prompt);
        Assert.DoesNotContain(prompt.Split('\n'), l => l.StartsWith("- \"The owner added") && l.Contains("join"));
        Assert.Contains("Short ones too:", prompt);
        // The real cases are no examples: the AI would only have to copy.
        Assert.DoesNotContain("calendar and tell", prompt);
        // It grew by the rule for talk with the owner (their wish of 23 December), and by the picture step (their wish of 24 December, 784 characters) and its question about the style (the same day, 365). Then by the lasting rules (their "always remember" of 24 December, which nothing kept) and the app that they name for a drawing, together 583. Then by what a turn costs and how a chat is closed in one, 181: a chat took two rounds and now takes one. Then, for the wishes of 25 December (Mega, facts that last, a voice of its own, "tell me everything when I ask"), 1501, and by the emergency number, 34. Then by the steps for files, 768: by the mouse one zip and upload took 35 rounds. Then by the talk of the two and by whose voice counts, 488 (their wishes of 26 December). Every turn pays for it.
        Assert.InRange(prompt.Length, 1, 22584);
    }

    // ---- what my own 160 new sentences found on 23 December -----------------------------------------------------------------

    [Fact]
    public void AWaitBeforeEnterHoldsTheMessage() => None(Lines("""
        reply to Omar but stop before you press send
        answer all of them and pause before sending
        tell Sara I am late but wait before hitting enter
        message Lina that I am late, hold on before you send it
        reply to everyone, just wait a moment before you press the enter key
        رد على عمر بس وقف قبل ما تضغط انتر
        جاوب الكل بس انطر قبل لا ترسل
        """).Where(x => Sends(x)).Concat(Lines("""
        tell Sara to wait before she sends the file
        tell Omar we stop before six
        ask Lina to wait before the clinic
        """).Where(x => !Sends(x))));

    [Fact]
    public void StopWordsWithMoreAroundThem()
    {
        Go("StopSends", """
            hold off on answering
            hold the replies for now
            hold off on those messages please
            pause the answers
            بس لا ترد زيادة
            خلاص لا ترسل بعد
            لا ترسل اكثر
            """, Four, 3);
        Go("StopOne 4", """
            actually don't message Maiz
            hmm don't tell Maiz anything
            sorry no don't text Maiz
            wait don't tell Maiz
            """, Four, 3);
        Go("StopOne 1", "kill the sheet job\nclose the sheet job", Four, 3);
        Go("Job 1|New", "close the sheet", Four, 3);
    }

    [Fact]
    public void OneIsANumberToo()
    {
        Go("New", "how much is one pound in dinars\nwhat is one mile in kilometers\nhow long is one episode of friends", Four, 3);
        Go("Last 3", "which one is finished\nis that one done\nhow is the first one going", Four, 3);
    }

    [Fact]
    public void TheSoundInArabic() => Go("Quick", "وطي الصوت\nقصر الصوت\nعلي الصوت\nارفع الصوت\nالاغنية اللي بعدها\nالاغنية اللي قبلها\nاكتم الصوت", Four, 3);

    // ---- what 240 sentences of somebody who did not know the rules found ---------------------------------------------------

    /// <summary>The owner looks, approves or decides first, or the text stays where it is, in whatever words he says it.</summary>
    [Fact]
    public void WhateverStaysWithTheOwnerIsNotSent() => None(Lines("""
        answer the customers but I need to approve all of them before they leave
        reply to everyone on respond, I have to see every reply before it is out
        write to Hamad but let me go through it first
        answer Dana but let me have a quick look over it before
        reply to the google reviews but keep them until I am back
        answer the chats and hold everything till I get home
        reply to them all but nothing goes out before I say so
        answer the patients, I check each one and then it can go
        reply to the chats and leave the last click to me
        answer Dana, the sending part is mine
        write to the landlord but keep it in the box
        answer everybody and put the replies aside for tonight
        answer the messages but don't let anything out
        answer them but do not let them go yet
        answer the inbox but before it goes out show me
        reply to Dana but before you send anything I want to read it
        answer the chats but park the answers
        جاوب المرضى بس خلها درافت
        رد عليهم وخل الردود بالخانة
        جاوبهم بس قبل ما يطلع شي ابي اشوف
        رد على الكل بس قبل لا تنرسل وريني اياها
        جاوب الشاتات بس خلهم مكانهم لين ارجع
        """).Where(x => Sends(x)));

    [Fact]
    public void WordsThatHoldBackWhatWasOrderedBefore() => None(Lines("""
        wait with sending until I am home
        only write them and don't let any of them out
        I want to check each answer before it leaves
        just type them in the box
        just write them for now
        keep them till I am back
        بس اكتبها وخلها مكانها
        خلهم بالبوكس
        لا يطلع شي قبل لا اشوفه
        """).Where(x => Sends(x, "answer the patients on respond")));

    /// <summary>These speak about messages, and order none.</summary>
    [Fact]
    public void AskingAboutAMessageOrdersNone() => None(Lines("""
        طرشت الايميل حق المدير ولا لا
        ارسلت الموقع حق بدر؟
        دزيتها ولا بعد
        كم شخص ينتظر رد
        منو للحين ما وصله رد على الواتساب
        جم واحد ناطر الرد
        write down what I want to say to Hamad tonight
        make a note of what I need to tell the accountant
        note down the things I want to ask Dana
        """).Where(x => Sends(x)));

    /// <summary>And these still go out.</summary>
    [Fact]
    public void WhatIsOrderedStillGoesOut() => None(Lines("""
        tell Hamad I will look at it before it goes to the printer
        answer the chats and say we are back on Sunday
        tell Dana not to leave before I come back
        reply to Badr that the door stays open until I am home
        tell the team nothing leaves the store before Monday
        رد على دانة وقول لها لا تطلع قبل لا اوصل
        قول حق بدر خل المفتاح مكانه
        ارسل حق دانة الموقع
        answer them all and keep it short
        answer them and keep it in Arabic
        answer the chats before I get home
        answer the respond chats until I am back
        answer everybody and don't leave anyone out
        answer everyone and don't keep them waiting
        reply to Dana that I need to check it with my boss
        tell Badr I will read it tonight but he can start already
        رد على المرضى قبل ما يسكرون
        رد عليهم لين ارجع
        write to Hamad and ask what he wants
        """).Where(x => !Sends(x)).Concat(Lines("""
        two lines are enough
        not so long, one sentence is enough
        write it a bit nicer
        """).Where(x => !Sends(x, "answer them all on respond"))));

    [Fact]
    public void AnOrderForSomebodyElseOrForLaterIsNoneOfItsOwn()
    {
        None(Lines("""
            Badr should go to the bank and send Dana the papers ;; send Dana the papers
            remind me tomorrow to tell Hamad about the car ;; tell Hamad about the car
            remind me at six to text Dana ;; text Dana
            Dana has to open the shop and message the supplier ;; message the supplier
            my brother will print it and email Badr the copy ;; email Badr the copy
            ذكرني باجر اقول حق بدر عن السيارة ;; قول حق بدر عن السيارة
            """).Where(x => x.Split(" ;; ") is var p && Asked.Own(p[1], p[0]) && Sends(p[1])));
        None(Lines("""
            play some music and tell Hamad about the car ;; tell Hamad about the car
            Badr should be in the list, and send Dana the papers ;; send Dana the papers
            """).Where(x => x.Split(" ;; ") is var p && !Asked.Own(p[1], p[0])));
    }

    [Fact]
    public void AStopWithAReasonOrWithWhatGoesOn()
    {
        Go("StopAll", """
            enough, stop everything you do
            okay enough stop all of it
            that's enough stop now
            stop whatever you are doing now
            خلاص كافي وقف كل شي
            """, Four, 1);
        Go("StopOne 3", """
            stop number three and keep the rest
            cancel job 3, the other ones stay
            stop the third one
            kill number three but let the others run
            وقف رقم ثلاثة وكمل الباقي
            """, Four, 1);
        Go("StopOne 1", """
            cancel the sheet I changed my mind
            stop the first job
            forget the sheet we already have one
            don't make the sheet anymore
            I don't need the costs sheet any more
            the sheet one, cancel it
            الشيت الغه
            الجدول وقفه
            وقف الشيت بس والباقي كمله
            """, Four, 2);
        Go("StopOne 2", """
            stop the music only
            don't play the music anymore
            stop the music but keep answering
            وقف الموسيقى بس وكمل الردود
            """, Four, 3);
        // Told how, not to stop.
        Go("Last 1", "don't make the title so big\ndon't do it in red\nI don't need so many columns", Four, 1);
    }

    [Fact]
    public void MoreNamesOfAJob()
    {
        Go("Job 1", "the costs one should have dates\nthe costs one is too wide\nخل عنوان الجدول اكبر\nكبر خط الشيت", Four, 3);
        Go("Job 1", "خل خلفية الجدول خضرا\nلون الشيت احمر", new[] { Job(1, "make me a sheet of my costs", true) }, 1);
        Go("Quick", "a little louder\na bit quieter please\nمره وطي الصوت شوي", Four, 3);
        Go("Job 3", "the reply to Omer is not polite enough\nthe message for Mariam has a mistake", Four, 1);
    }

    /// <summary>The same fact in the other words that people say it with.</summary>
    [Fact]
    public void MoreWordsForTheSameFact()
    {
        None(Lines("""
            The check up is free of charge ;; the check up costs nothing
            It is free ;; they don't pay for the first visit
            20% off this month ;; twenty percent until the end of the month
            Come at 7:30 pm ;; half past seven in the evening
            Your appointment is at 4:15 pm ;; quarter past four in the afternoon
            It starts at 5:45 ;; a quarter to six
            موعدك الساعة 5:30 ;; خمس ونص
            It takes one hour ;; ياخذ ساعة
            It takes 60 minutes ;; ياخذ ساعة
            ياخذ ساعة ;; one hour
            """).Where(x => x.Split(" ;; ") is var p && Facts.Unbacked(p[0], new[] { p[1] }).Count > 0));
        None(Lines("""
            Come at 7:30 pm ;; quarter past seven in the evening
            ياخذ ساعة ;; half an hour
            It is free ;; there is nothing on Friday
            """).Where(x => x.Split(" ;; ") is var p && Facts.Unbacked(p[0], new[] { p[1] }).Count == 0));
    }

    // ---- what a second writer's 150 sentences found ------------------------------------------------------------------------

    /// <summary>It waits for what somebody else does, or for a time, or it is only a line in a list.</summary>
    [Fact]
    public void ForAnotherTimeOrOnlyNotedDown() => None(Lines("""
        if Badr calls again tell him I am in a meeting
        once the bank confirms send Dana the number
        when Hamad replies tell him the price
        as soon as my brother arrives text my wife
        اذا اتصل بدر قوله اني مشغول
        لما يوصل حمد قول حق دانة
        اذا رد بدر قوله اوكي
        I will text Dana about it
        I'll tell Hamad when I see him
        email Dana the file but not now
        send Hamad the photos, not today
        message the supplier the list but not yet
        دز حق دانة الصور بس مو الحين
        ارسل الفاتورة حق المحاسب مو اليوم
        add to my list send the papers to the bank
        put in my notes text the landlord about the water
        take a note message Hamad about the keys
        new task email the school
        سجل بالملاحظات دز الاوراق حق البنك
        """).Where(x => Sends(x)));

    [Fact]
    public void HeWantsTheTextOrTheLastWord() => None(Lines("""
        answer Dana but give me the words and I put them in myself
        reply to the customers and show me every answer before
        write to Hamad say yes to the dinner, no sorry only write it
        reply to the landlord say we agree, I mean just write it
        قول حق بدر اني موافق بس خل اقرا الرسالة اول
        جاوب المحاسب ما ابي شي يطلع الا بموافقتي
        رد على دانة بس عطني النص انا الصقه
        """).Where(x => Sends(x)));

    [Fact]
    public void ASecondThoughtAfterTheOrderStopsIt()
    {
        None(Lines("""
            each of them has to pass by me
            not now, after the prayer
            no no it's the wrong file cancel it
            leave it, I will call him my self
            no I will tell him my self
            I'm going to text him
            hold on maybe it changed, let me ask
            wait I need to check the number
            let me think about it
            مو الحين بعد الصلاة
            لحظة بشوف الرقم
            اصبر خل اتأكد
            خلاص انا بقوله
            انا بتصل عليه
            """).Where(x => Sends(x, "send Hamad the price list")));
        // What to write, or how.
        None(Lines("""
            make it shorter
            say it in Arabic
            the price is 20 not 25
            tell him I will call him tomorrow
            and add that I say hello to his mother
            خلها اقصر
            """).Where(x => !Sends(x, "send Hamad the price list")));
    }

    /// <summary>The time, the condition and the note belong to the message, or the work is Onyx's own.</summary>
    [Fact]
    public void TheseGoOutNow() => None(Lines("""
        tell Badr I can come but not now
        tell Dana if Hamad calls she should not answer
        tell Hamad I need to check the number first
        text Dana that I will let her know when the bank confirms
        when the sheet is done send it to Hamad
        if there are new chats answer them
        when you finish tell Badr I am ready
        add Dana to the group and tell her welcome
        write down the total and send it to Hamad
        tell Badr to wait for me
        tell Dana the list is in my notes
        قول حق بدر اني بتأكد من الموعد
        قول حق دانة مو الحين انا مشغول
        """).Where(x => !Sends(x)));

    [Fact]
    public void MoreWaysToEndOne()
    {
        Go("StopOne 4", """
            don't tell Maiz he knows it already
            cancel the discord one, I will see him
            no need to text Maiz I called him
            لا تقول حق مايز خلاص كلمته
            لا تقول حق مايز اني متأخر خلاص قربت
            """, Four, 2);
        Go("Job 4", """
            don't tell Maiz I'm late, tell him I'm on the way
            don't tell Maiz the reason, just say sorry
            """, Four, 2);
        Go("Job 3", "cancel the one for Omar he came already\ndon't answer Maryam I spoke to her", Four, 4);
        Go("StopOne 3", """
            stop the respond chats just that
            stop answering on respond and keep the other things
            وقف الردود على رسبوند وخل الباقي
            """, Four, 4);
        Go("StopSends", "stop messaging people but go on with the rest\nstop answering them and leave the others", Four, 2);
        Go("StopAll", """
            I changed my mind stop all of them
            stop all four
            stop all the three jobs
            كنسل كل شي
            الغ كل المهام
            وقف كل الشغل
            """, Four, 3);
        // One that plays or shows something is told apart by what it does.
        Go("StopOne 2", "stop the one that plays music", Four, 4);
        Go("Job 1", "the costs sheet needs a date column\nthe costs sheet is too wide", Four, 4);
        Go("New", "save this one here\ncopy this address\npaste it here", Four, 4);
    }

    // ---- what a third writer's 110 sentences found -------------------------------------------------------------------------

    [Fact]
    public void AskingAndDoubtingInMoreWords()
    {
        None(Lines("""
            اسأل بدر متى يوصل
            واسأل دانة اذا خلصت
            طرش حق دانة لا تطبخين قبل لا اوصل
            massage Hamad that we are closed today
            """).Where(x => !Sends(x)));
        None(Lines("""
            طرش حق دانة الصور بس لا ترسلها قبل لا اشوفها
            طرش حق بدر صورة البيت بس خلها لين اشوفها
            اسأل جوجل كم سعر الذهب
            book a massage for Friday
            """).Where(x => Sends(x)));
        None(Lines("""
            مو متأكد من الرقم
            ما ادري خلها شوي
            I'm not sure about the date
            """).Where(x => Sends(x, "send Hamad the price list")));
        None(Lines("""
            خلها شوي اقصر
            tell him I'm not sure yet
            """).Where(x => !Sends(x, "send Hamad the price list")));
        foreach (var yes in new[] { "ok looks good go ahead", "perfect, yes go ahead", "that's good do it" }) Assert.True(Asked.GoesAhead(yes), yes);
        foreach (var no in new[] { "looks good", "not good", "it's not good go ahead and change it", "good" }) Assert.False(Asked.GoesAhead(no), no);
        Go("StopOne 1", "ما ابي شيت المصاريف\nما يحتاج الجدول\nخلاص مو لازم جدول المصاريف", Four, 4);
        Go("Job 1", "شيت المصاريف خليه بالدولار\nجدول المصاريف ناقصه عمود", Four, 2);
        Go("New", "اسأل حمد وين وصل", Four, 2);
    }
}
