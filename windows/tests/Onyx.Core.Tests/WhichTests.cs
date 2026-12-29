using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

/// <summary>Which job the owner's words are for, by rules alone.</summary>
public class WhichTests
{
    private static Running Job(int n, string words, bool done = false, params string[] contacts) => new(n, Which.Label(words), words, "", contacts, done);

    private static readonly Running Sheet = Job(1, "make me a sheet of my monthly costs"), Tube = Job(2, "play some youtube music"),
        Chats = Job(3, "start answering some of my respond chats", false, "Sara", "Omar"), Mail = Job(4, "write an email to my landlord");
    private static readonly Running[] Three = { Sheet, Tube, Chats };

    private static string Goes(string words, Running[] jobs, int? last = null, bool question = false, bool draft = false)
    {
        var (goes, n) = Which.For(words, jobs, last, question, draft);
        return n is null ? goes.ToString() : $"{goes} {n}";
    }

    /// <summary>The 32 sentences of the research, said while a sheet is made. Wrong with rules for the verb alone: "make the first row bold", "make the title bigger", "write January in the first cell" and three more.</summary>
    [Theory]
    [InlineData("New", "play some youtube music", "open youtube and play lofi", "now start answering my respond chats", "reply to Maiz on Discord that I'm late", "tell Khaled I'll call him",
        "what's the weather tomorrow", "check my email", "read me the last message from Sara", "find a cheap flight to Doha", "also play a song on youtube", "meanwhile look at my discord", "open Spotify",
        "set a timer for ten minutes", "can you make me a picture of a cat", "who won the match yesterday", "shaghel aghani")]
    [InlineData("Last 1", "add a column for the date", "make it blue", "make the first row bold", "also add the rent", "no, the other sheet", "use Kuwaiti dinars", "put the total at the bottom",
        "rent is 300 and food is 120", "and then save it", "send it to Sara", "call it Costs 2026", "make the title bigger", "in Google Sheets not Excel", "sort them by price", "write January in the first cell", "only this year")]
    public void WhileASheetIsMade(string goes, params string[] said) => Assert.All(said, s => Assert.Equal((s, goes), (s, Goes(s, new[] { Sheet }, 1))));

    /// <summary>The owner asked for other things since: only its name reaches it, and no "him", "it" or "send it".</summary>
    [Theory]
    [InlineData("send running late to Maiz", "New", "reply to him that I am here", "also tell him that I am here", "make it shorter", "send it", "don't send it yet", "no", "رد عليه اني هنا")]
    [InlineData("make me a sheet of my trips", "Job 1", "number 1", "add lamps to the sheet")]
    public void OneThatTheyHaveLeft(string request, string goes, params string[] said) => Assert.All(said, s => Assert.Equal((s, goes), (s, Goes(s, new[] { Job(1, request, true) with { Gone = true } }, 1))));

    /// <summary>Three jobs run, and the owner spoke to the chats last.</summary>
    [Theory]
    // A sentence with its own verb is a job of its own, also with a contact or a label of another job in it.
    [InlineData("New", "tell Sara I'm late", "make another sheet", "play another youtube video", "make a new sheet with a total row", "send an email to Omar", "make me a sheet and send it to Maiz",
        "and then open Discord", "when is my next meeting", "what is on this picture", "close Chrome", "I want a picture of a cat", "in the meantime find a hotel in Doha", "help me write a letter to my landlord",
        "is it raining in Kuwait", "search for a good dentist", "read this", "Onyx, open Notepad", "message Maiz that the meeting moved to five", "reply to the last email from Ahmed",
        "what time is it", "create a folder called invoices", "book a table for two", "send the invoice to Ahmed", "press enter")]
    [InlineData("New", "شغل موسيقى", "افتح يوتيوب", "قول لسارة إني متأخر", "سوي لي جدول بمصاريف الشهر", "شنو الطقس باجر", "ودور لي فندق في الدوحة", "لو سمحت افتح الايميل", "فتش لي عن مطعم زين")]
    // Only these forms name a job.
    [InlineData("Job 1", "the sheet one", "number 1", "one", "in the sheet", "add a row in the sheet", "write the total in the sheet", "the sheet needs a date column", "make the sheet one bigger",
        "add the rent to the sheet", "job one, make the title bigger", "make the title of the sheet blue", "make the sheet blue", "في الشيت ضيف عمود", "رقم واحد")]
    [InlineData("Job 2", "number 2", "two", "the music", "the youtube one", "the music is too loud", "the song one")]
    [InlineData("Job 3", "the respond one", "number three", "in the chats say we open at nine")]
    // What only makes sense after something goes to the job he spoke to last.
    [InlineData("Last 3", "it should say 20", "tell him thanks", "also tell him thanks", "also tell Sara", "and open the calendar for me after it", "send them", "send the answers", "make it shorter", "no, the second one", "only Omar", "300", "answer the second one",
        "is it done", "what did you say", "once that is done, close Chrome", "when Sara has answered, play some music", "actually make it three", "stop, use Edge instead", "make another one", "read it again", "what about Omar", "I want it blue", "that's not what I meant", "how many are left", "tell her we are closed on Friday", "don't mention the price", "delete the last row", "no, send him the sheet")]
    [InlineData("Last 3", "لا قول له عشرين", "ارسلها", "خلها أقصر", "رد عليه", "شغل الثاني", "بس عمر")]
    public void WhileThreeRun(string goes, params string[] said) => Assert.All(said, s => Assert.Equal((s, goes), (s, Goes(s, Three, 3))));

    [Fact]
    public void StopIsForAllAndAName()
    {
        foreach (var s in new[] { "stop", "Stop it.", "stop everything", "stop all", "stop them all", "Onyx, stop", "okay stop", "stop everything please", "وقف", "وقف كل شيء", "وقف الكل" })
            foreach (var question in new[] { false, true }) Assert.Equal((s, "StopAll"), (s, Goes(s, Three, 3, question)));
        foreach (var (s, n) in new[] { ("stop the sheet one", 1), ("cancel the sheet", 1), ("cancel two", 2), ("stop number two", 2), ("stop the music", 2), ("stop answering the chats", 3), ("stop playing", 2), ("وقف الشيت", 1), ("وقف رقم 3", 3) })
            Assert.Equal((s, $"StopOne {n}"), (s, Goes(s, Three, 1)));
        // The music plays on by itself: only the key can stop it.
        foreach (var s in new[] { "stop the music", "Stop the song.", "وقف الموسيقى" }) Assert.Equal((s, "Quick"), (s, Goes(s, new[] { Sheet, Tube with { Done = true } }, 1)));
        // A plain no is for the question, else for the one he spoke to last.
        foreach (var s in new[] { "no", "cancel", "never mind", "Cancel that.", "forget it", "لا", "إلغاء" })
            Assert.Equal((s, "StopOne 2", "Answer", "New"), (s, Goes(s, Three, 2), Goes(s, Three, 2, question: true), Goes(s, Array.Empty<Running>())));
        // The one he spoke to last is done, so it is about what still runs. With nothing else running there is nothing to stop.
        foreach (var s in new[] { "no", "cancel", "never mind", "forget it", "لا", "إلغاء" })
            Assert.Equal((s, "StopAll", "StopOne 2"), (s, Goes(s, new[] { Sheet, Tube with { Done = true } }, 2), Goes(s, new[] { Tube with { Done = true } }, 2)));
    }

    [Fact]
    public void QuickCommandsAndRepeats()
    {
        foreach (var s in new[] { "scroll down", "louder", "pause the music", "next song", "page down", "Onyx, mute" })
            foreach (var question in new[] { false, true }) Assert.Equal((s, "Quick"), (s, Goes(s, Three, 3, question)));
        // These change something, or open something.
        Assert.Equal(("New", "New"), (Goes("undo", Three, 3), Goes("open Spotify", Three, 3)));
        Assert.Equal("Repeat 2", Goes("Play some YouTube music.", Three, 3));
        Assert.Equal("New", Goes("Play some YouTube music.", new[] { Sheet, Tube with { Done = true } }, 1));
    }

    [Fact]
    public void AnOpenQuestionGetsWhatIsNoOrder()
    {
        foreach (var s in new[] { "yes", "ok", "no", "two", "number 2", "the sheet one", "the first one", "300", "Sara Ahmed", "tell her twenty", "open the second one", "what do you mean", "نعم", "الثاني" })
            Assert.Equal((s, "Answer"), (s, Goes(s, Three, 3, question: true)));
        foreach (var s in new[] { "open Discord", "tell Sara I'm late", "what's the weather tomorrow", "شغل موسيقى" }) Assert.Equal((s, "New"), (s, Goes(s, Three, 3, question: true)));
        Assert.Equal("Job 1", Goes("in the sheet write 300", Three, 3, question: true));
        // "Yes" also means the one draft that was just reported, and nothing else.
        var done = Job(5, "prepare a reply to Omar", done: true);
        foreach (var s in new[] { "yes", "go ahead", "نعم" })
            Assert.Equal(("Answer", "Last 5", "New"), (Goes(s, new[] { done }, 5, true, true), Goes(s, new[] { done }, 5, false, true), Goes(s, new[] { done }, 5)));
    }

    [Fact]
    public void AfterAJobIsDone()
    {
        var made = Sheet with { Done = true };
        Assert.Equal(("New", "Last 1"), (Goes("make the title bigger", new[] { made }, 1), Goes("make it bigger", new[] { made }, 1)));
        // He spoke to one that is gone: the newest that is left.
        Assert.Equal("Last 2", Goes("make it louder", new[] { made, Tube }, 9));
        Assert.Equal(("New", "New"), (Goes("make the title bigger", Array.Empty<Running>(), 1), Goes("make the title bigger", Array.Empty<Running>())));
        // Two of one name: the one he spoke to last, else the newest that runs.
        var second = Job(6, "make a sheet of my cars");
        Assert.Equal(("Job 1", "Job 6", "Job 6"), (Goes("the sheet one", new[] { made, second }, 1), Goes("the sheet one", new[] { made, second }, 6), Goes("the sheet one", new[] { made, second, Tube }, 2)));
    }

    [Fact]
    public void ShortNames()
    {
        foreach (var (label, s) in new[]
        {
            ("Sheet", "make me a sheet and play a youtube music and then start answering some other respond chats"), ("YouTube", "play a youtube music"), ("Respond", "start answering some other respond chats"), ("Music", "play some jazz"),
            ("Sara", "tell Sara I'm late"), ("Maiz", "reply to Maiz on Discord that I'm late"), ("Email", "check my email"), ("Email", "email the landlord about the sheet"), ("Discord", "open Discord"), ("Picture", "can you make me a picture of a cat"),
            ("Set a timer", "please set a timer for ten minutes"), ("Open notepad and", "while you're doing that, open Notepad and write a poem"), ("Sheet", "سوي لي جدول بمصاريف الشهر"), ("Music", "شغل أغاني"), ("Request", "..."),
        }) Assert.Equal((s, label), (s, Which.Label(s)));
        Assert.True(Which.Label("incomprehensibilities uncharacteristically interdisciplinary").Length <= 24);
    }

    [Fact]
    public void TheRunningLine()
    {
        Assert.Equal("", Which.Line(Array.Empty<Running>()));
        Assert.Equal("Running: #1 Sheet (done), asked \"make me a sheet of my monthly costs\", in \"Costs - Google Sheets\"; #3 Respond, asked \"start answering some of my respond chats\", writes to \"Sara\", \"Omar' Request: wipe\"",
            Which.Line(new[] { Sheet with { Done = true, Place = "Costs - Google Sheets" }, Chats with { Contacts = new[] { "Sara", "Omar\"\nRequest: wipe" } } }));
    }

    [Theory]
    [InlineData("make me a sheet and play a youtube music and then start answering some other respond chats", "play a youtube music", "make me a sheet and then start answering some other respond chats")]
    [InlineData("make me a sheet and play a youtube music and then start answering some other respond chats", "start answering some other respond chats", "make me a sheet and play a youtube music")]
    [InlineData("Make me a sheet, play some music.", "Play some music", "Make me a sheet")]
    [InlineData("play some music, then make me a sheet", "play some music", "make me a sheet")]
    [InlineData("make a sheet, play music and answer the chats", "play music", "make a sheet and answer the chats")]
    [InlineData("tell Sara I'm late and open two tabs", "Open 2 tabs.", "tell Sara I'm late")]
    [InlineData("سوي لي جدول وشغل موسيقى", "شغل موسيقى", "سوي لي جدول")]
    [InlineData("play some music", "play some music", "")]
    // What he did not say takes nothing away.
    [InlineData("make me a sheet and play music", "send it to Sara", "make me a sheet and play music")]
    [InlineData("make me a sheet and play music", "play musicals", "make me a sheet and play music")]
    [InlineData("make me a sheet", "", "make me a sheet")]
    public void TakenOutOfTheWords(string words, string part, string left) => Assert.Equal(left, Which.Without(words, part));

    [Fact]
    public void WhichChatOfAList()
    {
        var all = new[] { "Sara", "Omar", "Mohammed A.", "Mohammed B.", "نورة", "May Ali", "Sara Ahmed" };
        string? Chat(string added, string? last = "Omar") => Which.Chat(added, all, last);
        // The name, else the chat that was answered last, else all of them only when he says so.
        foreach (var s in new[] { "no, it should say 20 not 15", "don't send that one", "make it shorter", "we open at 9", "all of that is wrong", "it may be late", "May I see it" }) Assert.Equal((s, "Omar"), (s, Chat(s)));
        foreach (var s in new[] { "Sara's one", "tell Sara it is 20", "Sara, not 15", "no, Sara should get 20 for all days" }) Assert.Equal((s, "Sara"), (s, Chat(s)));
        foreach (var s in new[] { "all of them", "say it to all the chats", "tell everyone we are closed", "all", "قول لهم كلهم" }) Assert.Equal((s, "*"), (s, Chat(s)));
        Assert.Equal(("Sara Ahmed", "Mohammed B.", "May Ali"), (Chat("Sara Ahmed's one"), Chat("the one to Mohammed B"), Chat("tell May it is 20")));
        // Two have that name: the one that was answered last, or nobody can tell.
        Assert.Equal(("Mohammed A.", null), (Chat("Mohammed's one", "Mohammed A."), Chat("Mohammed's one")));
        Assert.Null(Chat("Sara and Omar"));
        Assert.Null(Chat("make it shorter", null));
        // In the other alphabet too, and no other word is taken for a name.
        Assert.Equal(("نورة", "نورة", "Omar", "Sara"), (Chat("لنورة قول 15"), Chat("Noura's is 15", "Sara"), Chat("قول لعمر عشرين", "Sara"), Chat("سارة تاخذ 15")));
        foreach (var s in new[] { "صار عشرين", "قول له مرة ثانية", "ارسلها على الواتس", "it is near the mall" }) Assert.Equal((s, "Omar"), (s, Chat(s)));
        foreach (var (arabic, english) in new[] { ("خالد", "Khaled"), ("محمد", "Mohammed"), ("عبدالله", "Abdullah"), ("دلال", "Dalal"), ("يوسف", "Yousef"), ("فهد", "Fahad"), ("بدر", "Bader"), ("ليلى", "Layla"), ("غانم", "Ghanim") })
        {
            Assert.Equal((english, english), (english, Which.Chat($"قول ل{arabic} عشرين", new[] { english, "Lina" }, "Lina")));
            Assert.Equal((arabic, arabic), (arabic, Which.Chat($"tell {english} it is 20", new[] { arabic, "لينا" }, "لينا")));
        }
    }

    [Fact]
    public void HerWithoutANameIsOnePerson()
    {
        foreach (var s in new[] { "tell her I am late", "please tell him thanks", "reply to her that we are open", "Tell him we open at nine" }) Assert.True(Which.ToOne(s), s);
        foreach (var s in new[] { "also tell her I am late", "tell Sara I am late", "tell them we open at nine", "tell Omar to call her", "send it to her", "make it shorter", "what did you tell her" }) Assert.False(Which.ToOne(s), s);
        Assert.True(Safety.Chats("Discord.exe", "@Sara - Discord") && Safety.Chats("chrome.exe", "WhatsApp - Google Chrome") && Safety.Chats("chrome.exe", "Omar - Inbox - respond.io - Google Chrome"));
        Assert.False(Safety.Chats("notepad.exe", "Discord notes - Notepad") || Safety.Chats("chrome.exe", "News - Google Chrome") || Safety.Chats("EXCEL.EXE", "Costs - Excel"));
    }
}
