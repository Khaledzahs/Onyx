using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

/// <summary>A message goes to the person the owner named, and to nobody whose name only sounds like it.</summary>
public class WhoTests
{
    private static string? Other(string words, string open, string[]? before = null, string[]? rows = null) =>
        Asked.Stranger(words.Split(" // "), before ?? Array.Empty<string>(), open, rows);
    private static string? Told(string heard, string open) => Other(heard[0] > '\u0600' ? $"قول ل{heard} اني متأخر" : $"tell {heard} I'm late", open);

    /// <summary>What was heard, and a chat that is this person's.</summary>
    [Theory]
    [InlineData("maze", "Maiz")]
    [InlineData("mays", "Maiz Ahmed")]
    [InlineData("Maiz", "مايز")]
    [InlineData("مايز", "Maiz")]
    [InlineData("Sarah", "Sara")]
    [InlineData("Sara", "سارة")]
    [InlineData("عمر", "Omar")]
    [InlineData("Omar", "Omar Khalid")]
    [InlineData("called", "Khaled")]
    [InlineData("Khalid", "Khaled")]
    [InlineData("Mohamed", "Mohammed Ali")]
    [InlineData("Meshal", "Mishaal Al-Harbi")]
    [InlineData("Faisal", "xFaisalx")]
    [InlineData("Sara", "sara_k99 🌸")]
    [InlineData("Maiz", "maizalotaibi")]
    [InlineData("Abdul Rahman", "عبدالرحمن")]
    [InlineData("Abu Fahad", "بو فهد")]
    [InlineData("Um Ali", "أم علي")]
    [InlineData("Dr. Huda", "Dr. Huda Clinic")]
    [InlineData("my mom", "Mama ❤")]
    [InlineData("my brother Khalid", "Khalid")]
    [InlineData("David", "ديفيد")]
    [InlineData("Shawn", "Sean O'Brien")]
    [InlineData("Lakshmi", "Laxmi Narayan")]
    public void TheNamedOneGetsIt(string heard, string open) => Assert.Null(Told(heard, open));

    /// <summary>What was heard, and a chat of somebody else.</summary>
    [Theory]
    [InlineData("Maiz", "Mazen")]
    [InlineData("مايز", "Mazen")]
    [InlineData("Maiz", "مازن")]
    [InlineData("Lina", "Dina")]
    [InlineData("Omar", "Amr")]
    [InlineData("Amr", "Omar Khalid")]
    [InlineData("Sara", "Samar")]
    [InlineData("Omar", "Omran")]
    [InlineData("Mohammed", "Mahmoud")]
    [InlineData("Dana", "Dina")]
    [InlineData("Lina", "Lena")]
    [InlineData("Karim", "Karam Nassif")]
    [InlineData("Saad", "Saeed")]
    [InlineData("عمر", "عمرو")]
    [InlineData("بدور", "بدر")]
    [InlineData("دانة", "Dina")]
    [InlineData("Angela", "Angelo Reyes")]
    [InlineData("Deepika", "Deepak Shah")]
    [InlineData("Omar Saleh", "Omar Khalid")]
    [InlineData("Abu Fahad", "Fahad")]
    [InlineData("Abu Fahad", "Abu Fares")]
    [InlineData("Um Yousef", "أم علي")]
    [InlineData("Dr. Huda", "Dr. Hadeel Clinic")]
    [InlineData("my mom", "Maiz")]
    [InlineData("the landlord", "Khaled")]
    [InlineData("Maiz", "+965 5555 0101")]
    public void SomebodyElseDoesNot(string heard, string open) => Assert.NotNull(Told(heard, open));

    /// <summary>Whom the words name. "-": nobody, or many.</summary>
    [Theory]
    // Where a person stands, in both languages.
    [InlineData("send the file to Omar", "Omar")]
    [InlineData("send Omar the file", "Omar")]
    [InlineData("say sorry to Maiz as well", "Maiz")]
    [InlineData("let Maiz know I'm stuck", "Maiz")]
    [InlineData("put a birthday text in Mishari's chat", "Mishari")]
    [InlineData("open the chat with Maiz", "Maiz")]
    [InlineData("check with Ghazi if the chairs came", "Ghazi")]
    [InlineData("get Nabil on the phone", "Nabil")]
    [InlineData("reply to the last message from Abu Fahad", "Abu Fahad")]
    [InlineData("answer the customer Omar that we are open", "Omar")]
    [InlineData("tell my wife I'm late", "wife")]
    [InlineData("قول حق لطيفة اني متأخر", "لطيفة")]
    [InlineData("رد على رسالة عمر", "عمر")]
    [InlineData("خل مايز يعرف اني متأخر", "مايز")]
    [InlineData("ارسل الملف حق سارة", "سارة")]
    // Somebody is only talked about, or a part of the text.
    [InlineData("tell Sara that Omar is ill", "Sara")]
    [InlineData("Omar wants to know the price, tell him twenty", "Omar")]
    [InlineData("write a message for Salem and keep it as a draft", "Salem")]
    [InlineData("ping Ola and say hold the order", "Ola")]
    [InlineData("tell Maiz no problem", "Maiz")]
    [InlineData("قول لمايز لا يستناني", "مايز")]
    [InlineData("say Omar is coming tomorrow", "-")]
    [InlineData("write Omar is coming tomorrow", "-")]
    [InlineData("ask Maiz to tell Mazen to come", "Maiz")]
    [InlineData("say the doctor is back on monday", "-")]
    [InlineData("tell him that Omar is ill", "-")]
    [InlineData("reply that I'm on my way to Salmiya", "-")]
    // The owner takes it back, or says more.
    [InlineData("text Khaled no sorry text Fahad", "Fahad")]
    [InlineData("tell Omar, I mean Sara, that I'm late", "Sara")]
    [InlineData("I said Anita not Sunita tell her the cake is ready", "Anita")]
    [InlineData("طرش لعلي لا لا طرش لحسين", "حسين")]
    [InlineData("no, to Sara // tell Omar I'm late", "Sara")]
    [InlineData("urgent // tell Omar I'm late", "Omar")]
    [InlineData("not Mazen // tell Maiz I'm late", "Maiz")]
    [InlineData("not Mazen, Maiz // tell Mazen I'm late", "Maiz")]
    [InlineData("لا مو مازن مايز // قول لمازن اني متأخر", "مايز")]
    // How to answer.
    [InlineData("answer in English", "-")]
    [InlineData("reply politely", "-")]
    [InlineData("answer briefly", "-")]
    [InlineData("reply asap", "-")]
    [InlineData("answer quickly and short", "-")]
    [InlineData("جهز الردود على رسبوند وجاوب بالعربي", "-")]
    [InlineData("رد بالانجليزي", "-")]
    [InlineData("جاوب بسرعة", "-")]
    [InlineData("رد باختصار", "-")]
    [InlineData("جاوب بدر", "بدر")]
    [InlineData("reply", "-")]
    [InlineData("tell him I'm late", "-")]
    [InlineData("قوله اني جاي", "-")]
    [InlineData("send it here", "-")]
    [InlineData("answer the customer", "-")]
    [InlineData("reply to the invite with yes", "-")]
    [InlineData("don't tell Maiz", "-")]
    [InlineData("answer the open chats", "-")]
    [InlineData("answer everybody but Omar", "-")]
    [InlineData("reply to Omar first and then the others", "-")]
    [InlineData("رد على الكل", "-")]
    [InlineData("رد على عمر أول وبعدين الباقي", "-")]
    // Times, months and places stand after "to" as well, and what follows a full stop is the text.
    [InlineData("prepare answers for the open chats on respond. Test Clinic. Open Sat to Thu 9:00 to 21:00, Friday closed.", "-")]
    [InlineData("prepare answers on respond for the open chats we are open Sat to Thu", "-")]
    [InlineData("prepare answers. Open Sat to Thu, closed Fri", "-")]
    [InlineData("draft responses for the patients who wrote today", "-")]
    [InlineData("reply that we are open Mon to Fri", "-")]
    [InlineData("send a message that we are closed Dec to Jan", "-")]
    [InlineData("type we are open from Aug to Nov", "-")]
    [InlineData("write that parking is free from noon to midnight", "-")]
    [InlineData("send the offer. Valid for Ramadan. Flights Muscat to Aqaba.", "-")]
    [InlineData("reply that we deliver to Jahra", "-")]
    [InlineData("write that the shuttle runs Salmiya to Fintas", "-")]
    [InlineData("text Sat works for me", "-")]
    [InlineData("جهز الردود على المحادثات المفتوحة على رسبوند. العيادة تفتح من السبت للخميس من 9 الى 9", "-")]
    [InlineData("جهز الردود على المحادثات المفتوحة الدوام من السبت للخميس", "-")]
    [InlineData("جهز ردود للزباين الدوام من الأحد إلى الخميس", "-")]
    [InlineData("اكتب العرض من يناير لمارس", "-")]
    [InlineData("اكتب الدوام من الصبح للمغرب", "-")]
    [InlineData("اكتب التوصيل من السالمية لحولي", "-")]
    [InlineData("send the report from Sat to Omar", "Omar")]
    [InlineData("send the photos, the ones from Fri, to Omar", "Omar")]
    [InlineData("send the photos. To Omar.", "Omar")]
    [InlineData("prepare a message for Omar. Open Sat to Thu.", "Omar")]
    [InlineData("prepare answers for Omar and Lina", "Omar")]
    [InlineData("send the drafts on the desktop to Omar", "Omar")]
    [InlineData("send the invoice of Jan to Omar", "Omar")]
    [InlineData("send it to Jan", "Jan")]
    [InlineData("text June I'm late", "June")]
    [InlineData("text June works for me", "-")]
    [InlineData("send the 9 a.m. report to Priyanka", "Priyanka")]
    [InlineData("Send the report. The one from yesterday to Omar.", "Omar")]
    [InlineData("send the flights Dubai to Abu Dhabi", "-")]
    [InlineData("move the meeting to Thu and tell Omar", "Omar")]
    [InlineData("ارسل تقرير الخميس لعمر", "عمر")]
    [InlineData("ارسل الملف لخميس", "خميس")]
    [InlineData("ارسل الصورة من الجوال لبدور", "بدور")]
    [InlineData("ارسل عرض دبي لعمر", "عمر")]
    public void WhomTheWordsName(string words, string name) => Assert.Equal(name, Other(words, "Zzyx") ?? "-");

    [Fact]
    public void AnyOfThemWillDo()
    {
        foreach (var s in new[] { "answer Omar and Lina", "tell Omar and Lina we are open", "قول لعمر ولينا ان الموعد تغير" })
            Assert.Equal((s, null, null, true), (s, Other(s, "Omar Ali"), Other(s, "Lina"), Other(s, "Omran") is not null));
    }

    [Fact]
    public void ASecondPersonGetsAMessageOfTheirOwn()
    {
        foreach (var s in new[] { "tell Fahad on WhatsApp the lift works, and Mama that dinner is ready", "tell Fahad the lift works and Mama that dinner is ready", "قول لفهد ان المصعد يشتغل ولامي ان العشا جاهز", "قول حق فهد ان المصعد يشتغل وحق امي ان العشا جاهز" })
            Assert.Equal((s, null, null, true), (s, Other(s, "Fahad"), Other(s, "Mama"), Other(s, "Dina") is not null));
        // She is only talked about.
        foreach (var s in new[] { "tell Fahad I'm at home, and Mama is cooking", "tell Fahad the lift works and Dina can come" }) Assert.NotNull(Other(s, s.Contains("Mama") ? "Mama" : "Dina"));
    }

    [Fact]
    public void ABetterNameOnTheListIsTheOne()
    {
        Assert.Equal((null, "Khalid"), (Other("tell Khalid I'm late", "Khaled"), Other("tell Khalid I'm late", "Khaled", rows: new[] { "Khaled", "Khalid" })));
        Assert.Null(Other("tell Omar I'm late", "Omar Khalid", rows: new[] { "Omar Khalid", "Omar Saleh" }));
        // The language of the sentence says nothing about the letters of the list.
        foreach (var open in new[] { "Sara", "سارة" }) Assert.Null(Other("tell Sarah I'm late", open, rows: new[] { "Sara", "سارة" }));
    }

    [Fact]
    public void TheWordsBeforeCountWhenTheseNameNobody()
    {
        var maiz = new[] { "tell Maiz I'm late" };
        Assert.Equal((null, "Maiz"), (Other("tell him I bring food", "Maiz", maiz), Other("tell him I bring food", "Mazen", maiz)));
        Assert.Equal((null, "Sara"), (Other("also to Sara", "Sara", maiz), Other("also to Sara", "Maiz", maiz)));
        Assert.True(Asked.OfHim("tell him yes") && Asked.OfHim("قولها اني جاي") && Asked.OfHim("ارسل له الملف") && !Asked.OfHim("reply yes") && !Asked.OfHim("tell Omar yes"));
    }

    [Fact]
    public void OnlyAYesToTheQuestionLetsItOut()
    {
        static bool Yes(string answer, string open = "Mazen") => Asked.Agrees(new[] { answer }, open, "I find no Maiz. Mazen?");
        foreach (var s in new[] { "yes", "yes please", "yeah that one", "go ahead", "نعم", "اي", "Mazen", "yes, Mazen" }) Assert.Equal((s, true), (s, Yes(s)));
        foreach (var s in new[] { "no", "no, Maiz", "nope", "not him", "who is Mazen?", "wait", "cancel", "لا", "Sara" }) Assert.Equal((s, false), (s, Yes(s)));
        // The question was not about Dina.
        Assert.False(Yes("yes", "Dina"));
    }

    [Theory]
    [InlineData("tell Sara Saturday is fine too", "Sara", "Sara", "Sara")]
    [InlineData("send Sara the address", "Sara Haddad", "Sara", "Sara")]
    [InlineData("call Sara", "Sara", "Sara Haddad", "Sara")]
    [InlineData("قول حق سارة السبت زين", "سارة", "سارة الرشيد", "سارة")]
    // One of them is named, by the app or by the whole name.
    [InlineData("tell Sara on Discord Saturday is fine too", "Sara", "Sara", null)]
    [InlineData("answer Sara on respond that Saturday is fine too", "Sara", "Sara", null)]
    [InlineData("قول حق سارة على الديسكورد السبت زين", "سارة", "سارة", null)]
    [InlineData("tell Sara Haddad Saturday is fine too", "Sara Haddad", "Sara Kamal", null)]
    // Nobody, somebody else, many, or no message at all.
    [InlineData("tell her Saturday is fine too", "Sara", "Sara", null)]
    [InlineData("tell Omar Saturday is fine too", "Sara", "Sara", null)]
    [InlineData("tell Omar that Sara is ill", "Sara", "Sara", null)]
    [InlineData("answer the open chats", "Sara", "Sara", null)]
    [InlineData("scroll down", "Sara", "Sara", null)]
    [InlineData("tell Sara I'm late", "Sara", "Omar", null)]
    public void TwoPeopleOfOneNameInTwoApps(string words, string here, string there, string? name) =>
        Assert.Equal(name, Asked.Either(words, (here, "discord"), (there, "respond.io")));

    [Theory]
    [InlineData("Maiz see you at seven 12:30", "Maiz")]
    [InlineData("Unread, Omar Khalid, are you there", "Omar Khalid")]
    [InlineData("سارة الرشيد متى توصلين", "سارة الرشيد")]
    // Digits for letters, titles with a dot, initials, and names in small letters.
    [InlineData("7amad see you at seven 12:30", "7amad")]
    [InlineData("Abu 3bdullah see you 12:30", "Abu 3bdullah")]
    [InlineData("Mr. Tamer are you there", "Mr. Tamer")]
    [InlineData("Dr. Hanan Dermatology your results", "Dr. Hanan Dermatology")]
    [InlineData("د. سالم العيادة تمام شكرا", "د. سالم العيادة")]
    [InlineData("O. Saleh see you", "O. Saleh")]
    [InlineData("abu fahad see you", "abu fahad")]
    [InlineData("Reem 5 min ago", "Reem")]
    [InlineData("2 unread messages Reem hello", "Reem")]
    [InlineData("حبيبتي تمام شكرا", "حبيبتي")]
    [InlineData("عبد السلام تمام شكرا", "عبد السلام")]
    public void ARowBeginsWithTheName(string row, string name) => Assert.Equal(name, Asked.NameOf(row));

    [Fact]
    public void AButtonThatCalls()
    {
        static bool Calls(string label, string exe = "Discord.exe", string title = "@Maiz - Discord", string role = "button") => Safety.Calls(new Target(role, label), exe, title);
        foreach (var s in new[] { "Start Voice Call", "Start Video Call", "Voice call", "Video call", "Call", "Audio call", "Call Maiz", "اتصال", "مكالمة صوتية" }) Assert.Equal((s, true), (s, Calls(s)));
        foreach (var s in new[] { "Calls", "Call history", "End call", "Callie", "Send" }) Assert.Equal((s, false), (s, Calls(s)));
        Assert.True(Calls("Video call", "chrome.exe", "WhatsApp - Google Chrome"));
        Assert.False(Calls("Call", "chrome.exe", "Pizza House - Google Chrome") || Calls("Call me", role: "row"));
    }

    [Fact]
    public void AnAppInTheBrowserIsItsSite() =>
        Assert.Equal(("discord", "whatsapp", "respond.io"), (Safety.App("Discord.exe", "@Maiz - Discord"), Safety.App("chrome.exe", "(2) WhatsApp - Google Chrome"), Safety.App("msedge.exe", "Inbox - respond.io")));

    // ---- the last review: ordinary sentences, and the ones that must stay --------------------------------------------

    private static IEnumerable<(string Words, string Open)> Pairs(string all) => all.ReplaceLineEndings("\n").Split('\n').Where(l => l.Contains(" | ")).Select(l => (l.Split(" | ")[0], l.Split(" | ")[1]));

    /// <summary>What was said, and the chat that is open. It is for that chat, so nobody is asked.</summary>
    private const string Ordinary = """
        # Everyday words after "the", "my" and "her", which is "ask her" more often than "her mother".
        ask her for the address | Dina
        thank her for the gift | Dina
        tell her later that I'm coming | Dina
        send the list to Omar | Omar Khalid
        ask her for her number | Reem
        thank her for coming | Reem
        tell her for sure I'm coming | Dina
        tell her never mind | Dina
        tell her better luck next time | Dina
        tell her after lunch is fine | Dina
        tell her either way is fine | Dina
        ask her whether she's coming | Dina
        tell her another time then | Dina
        tell her neither of them works | Dina
        tell her power is back | Dina
        tell her summer camp starts Sunday | Dina
        tell her winter clothes are on sale | Dina
        tell her mom is on her way | Dina
        tell her dad called | Dina
        tell her driver is outside | Dina
        ask her sister's name | Dina
        tell her doctor said it's fine | Dina
        tell her over the phone is fine | Dina
        remind her or she forgets | Dina
        tell her order is ready | Dina
        tell her color is fine | Dina
        send her another one | Dina
        give her another chance | Dina
        send her the voucher | Dina
        send the checklist | Omar
        send the playlist to Omar | Omar
        send the restaurant location | Omar
        send the restaurant location to Omar | Omar
        send the voucher to Omar | Omar
        send the important file | Omar
        send the calculator link | Omar
        send the banner | Omar
        send the German version to Omar | Omar
        send the Uber receipt | Omar
        send the elevator photo to him | Omar
        send my charger photo to Omar | Omar
        share the planner with Sara | Sara
        send the junior team schedule to Sara | Sara
        send the waiver | Sara
        send the transformer specs to Fahad | Fahad
        send the contractor agreement to Fahad | Fahad
        send the doctor's report to Fahad | Fahad
        send the manager report to Fahad | Fahad
        send my father's passport to Fahad | Fahad
        send the visitor pass to Hala | Hala
        text the timer is done | Hala
        reply to the offer | Hala
        reply to the newsletter | Hala
        reply to her offer | Hala
        reply to the banner thing | Hala
        ask the time | Hala
        ask the date of the party | Hala
        ask the reason | Hala
        ask the total | Hala
        ask the opening hours | Hala
        ask the delivery time | Hala
        # Greetings and answers that speech writes with a capital.
        reply Inshallah | Dina
        reply Inshallah tomorrow | Dina
        answer Mashallah | Dina
        reply God bless you | Dina
        reply Allah yisalmak | Dina
        send Shukran | Dina
        send Mabrook | Dina
        send Salam | Dina
        send Jumma Mubarak | Dina
        send Merry Christmas to Sara | Sara
        send Happy Birthday to Sara | Sara
        send Get Well Soon to Sara | Sara
        send Eid Mubarak to Sara | Sara
        send Good Luck to Sara | Sara
        reply Noted | Fahad
        reply Confirmed | Fahad
        answer Confirmed | Fahad
        answer Absolutely | Fahad
        answer Definitely | Fahad
        answer Exactly | Fahad
        reply Agreed | Fahad
        reply Haha | Fahad
        reply LOL | Fahad
        answer LOL | Fahad
        reply Sounds good | Fahad
        answer Sounds good | Fahad
        reply Tamam | Fahad
        reply Zain | Fahad
        reply Khalas it's done | Fahad
        reply Habibi I'm on my way | Fahad
        reply Wallah I forgot | Fahad
        reply Yalla let's go | Fahad
        reply Sir, the report is ready | Fahad
        reply Bro I'm outside | Fahad
        reply Welcome back | Fahad
        reply Alhamdulillah we are fine | Fahad
        reply Ameen | Fahad
        answer Of course | Fahad
        answer Whatever you like | Fahad
        answer Both are fine | Fahad
        reply Same here | Fahad
        reply Cool, see you | Fahad
        reply Interesting | Fahad
        reply Seriously | Fahad
        reply Brilliant | Fahad
        reply Tell Omar I said hi | Fahad
        reply Omar will bring it | Fahad
        reply Fahad is on his way | Hala
        answer Omar is coming | Hala
        send Congratulations | Fahad
        send Heartfelt condolences to Fahad | Fahad
        send Uber receipt | Fahad
        send Toyota invoice to Fahad | Fahad
        send Ramadan Kareem to Fahad | Fahad
        send Salam to Fahad | Fahad
        text Running late | Fahad
        text Omw | Fahad
        text Thank you so much | Fahad
        text Allah yisalmak | Fahad
        text Inshallah tomorrow | Fahad
        text Mabrook on the new house | Fahad
        text Congrats on the new job | Fahad
        message Good morning everyone | Fahad
        # Who gets something in the text is not who gets the text.
        reply that I'll send it to Fahad tomorrow | Dina
        reply that I gave the keys to Fahad | Dina
        reply and tell him to send it to Accounting | Omar
        answer that Omar will bring it to Sara | Dina
        respond that the car goes to Khaled | Dina
        say that I'll give it to Fahad | Dina
        say I'll send it to Fahad tomorrow | Dina
        say I already paid it to Fahad | Dina
        write that I sent the file to Fahad | Dina
        text that I'm bringing it to Omar | Dina
        send a message that I gave the keys to Fahad | Dina
        reply saying I'll talk to Omar | Dina
        reply with I'll talk to Omar about it | Dina
        tell him to send it to Fahad | Omar
        tell her I'll hand it to Omar | Dina
        رد ان شاء الله | نورة
        رد اني برسلها لفهد باجر | نورة
        رد عليها اني بعطيها لفهد | نورة
        اكتب اني برسل الملف لفهد | نورة
        قولها بعطي المفتاح لعمر | نورة
        جاوب ان الموعد حق سارة | نورة
        رد الله يسلمك | نورة
        رد مشكور يالغالي | نورة
        طرش مبروك | نورة
        طرش مبروك لنورة | نورة
        طرش عيدكم مبارك | نورة
        طرش القائمة لعمر | عمر
        طرش جمعة مباركة | نورة
        قوللها حياج الله | نورة
        اسألها عن العنوان | نورة
        اشكرها على الهدية | نورة
        رد هلا والله | نورة
        رد تسلم ايدك | نورة
        رد ابشر | نورة
        رد يعطيك العافية | نورة
        # Greetings to nobody, somebody in the text, and names that are not all of one person.
        Hello Priya, the driver is outside | Priya Menon
        Good morning everyone, the shop is closed | Rosa
        Good morning, the car is ready | Rosa
        Hi there, is it still free | Rosa
        Hello from Salmiya | Rosa
        Good morning Kuwait | Rosa
        Hi dear, how are you | Rosa
        Dear Customer, the shop is closed | Rosa
        Good morning Doctor, I will be late | Nabil
        Hey Onyx, tell Rosa I'm late | Rosa
        Good morning Onyx, reply that I'm late | Rosa
        reply Good morning Priya, we are open | Priya Menon
        هلا والله، وينك | ناصر
        يا هلا، الموعد باجر | ناصر
        يا رب تنجح | ناصر
        صباح النور حبيبي | ناصر
        السلام عليكم، الشقة جاهزة | ناصر
        هلا فهد، وينك | Fahad
        text Noura Al Sabah I'm late | Noura Al Sabah
        tell Omar Al Rashid is closed today | Omar Saleh
        tell Omar Khalid is late | Omar Saleh
        tell her Captain Adel landed | Dina
        tell her uncle Jaber called | Dina
        tell him no, call Omar | Fahad
        send the marketing team the budget | Marketing Team
        send the sales team report to Fahad | Fahad
        tell the second group we start at nine | Rosa
        send the brochure the designer made | Omar
        send the wallpaper the kids like | Omar
        send the poster that we printed | Omar
        open Hassan's chat and say hi, then text Dina the address | Hassan
        open Hassan's chat and tell him I'm late | Hassan
        open the chat with Majed and write that I'm late | Majed
        افتح محادثة ناصر وقوله اني متأخر | ناصر
        افتح محادثة ناصر واكتب اني برسل الملف لهند | ناصر
        in Hassan's chat say hi and tell Dina I'm late | Hassan
        خبر سارة السيارة وصلت | سارة العلي
        خبر سارة الاجتماع في السالمية | سارة العلي
        قول لمحمد جابر وصل | محمد صالح
        قول لمحمد جابر اليوم مريض | محمد صالح
        دز لسارة الملف | سارة العلي
        خبر سارة الأحمد إن الشقة جاهزة | Sara Al Ahmad
        قول لفهد العنزي إن السيارة جاهزة | فهد العنزي
        ارسل لقروب الشباب الموعد | قروب الشباب
        رد هلا | هند
        صباح الخير يا الغالي، الموعد باجر | ناصر
        هلا يا بعدي، وينك | ناصر
        اشكر فهد على العشا | Fahad Salem
        """;
    /// <summary>It names somebody else.</summary>
    private const string Another = """
        tell her mother I'm late | Dina
        tell her mom that the bus is late | Dina
        tell her lawyer I'm late | Dina
        tell his teacher he is sick | Omar
        tell the plumber the pipe leaks | Omar
        send the contract to the lawyer | Omar
        send the photos to the plumber | Omar
        send the address to the electrician | Omar
        send the landlord the receipt | Omar
        reply to the photographer that Friday works | Omar
        forward it to the accountant | Omar
        forward this to my designer | Omar
        write to the barber that I'm late | Omar
        ask the tailor if the suit is ready | Omar
        tell the nanny we are late | Omar
        tell the school he is sick | Omar
        call the clinic | Omar
        let the engineer know we are waiting | Omar
        send Omar's lawyer the papers | Omar
        send Priya the file | Omar
        send Priya my location | Omar
        send Priya photos of the kids | Omar
        send Priya 50 dinars | Omar
        send Rajesh Kumar the invoice | Omar
        send the invoice to Rajesh | Omar
        send Merry Christmas to Priya | Omar
        send Jumma Mubarak to Rajesh | Omar
        answer Rajesh that the driver is coming | Omar
        answer Priya about the price | Omar
        answer Priya | Omar
        reply to Priya | Omar
        reply to Inaya that we are open | Omar
        reply Sara I'm late | Omar
        text Rajesh I'm late | Omar
        text Jocelyn the address | Omar
        message Rajesh I'm late | Omar
        text Mubarak I'm late | Omar
        send Hala the file | Omar
        answer Zain that we are open | Omar
        send Omar the directions to Fahad's house | Fahad
        say I'm sorry to Omar | Dina
        say that I'm late to Omar | Dina
        say thanks to Omar | Dina
        send that to Omar | Dina
        send that file to Omar | Dina
        forward that to Omar | Dina
        send a message that I'm late to Omar | Dina
        send a message to Omar that I gave the keys to Dina | Dina
        طرش القائمة لفهد | عمر
        قول للمحامي اني بتأخر | عمر
        طرش مبروك لفهد | عمر
        قول حق السباك الماي مقطوع | عمر
        رد على فهد اني برسلها لعمر | عمر
        tell Maiz I'm late | Mazen
        قول لمايز اني متأخر | Mazen
        خبر مايز اني بتأخر | مازن
        tell Lina I'm late | Dina
        let Maiz know I'm late | Mazen
        # Whom a greeting names, whole names, groups by their name, and somebody else than "him".
        Hello Priya, the driver is outside | Rosa
        Good evening Talal, did you get the keys | Fahad
        Dear Omar, please find the invoice | Sara
        hey Fahad are you coming | Nasser
        Hi Rajesh your order is ready | Rosa
        reply hi Priya, the driver is outside | Rosa
        مساء النور يا خالد، وصلت الطلبية | سالم
        هلا فهد، وينك | ناصر
        يا منى ممكن تتصلين علي | هدى
        السلام عليكم يا بو محمد، الشقة جاهزة | بو علي
        text Noura Al Sabah I'm late | Noura Al Ali
        send Omar Al Mutairi the location | Omar Al Rashidi
        tell Omar bin Salem the car is ready | Omar bin Nasser
        tell Omar Khalid his car is ready | Omar Saleh
        tell Mona Adel your number | Mona Jaber
        open Hassan's chat and text Dina the address | Hassan
        read Nasser's chat and tell Priya what he wants | Nasser
        look at Omar's conversation, then let Sara know when he comes | Omar
        find Hassan and tell Dina he is here | Hassan
        open the chat with Majed and let Rosa know what he said | Majed
        افتح محادثة ناصر وخبر هند شنو كتب | ناصر
        شوف شات فهد وطرش لدانة اخر رسالة | فهد
        text her... no wait, text Priya that I'm late | Mona
        tell him, actually no, send it to Fahad | Sultan
        قوله، لا، دزها حق سالم | فهد
        ارسل لقروب الشباب الموعد | فهد
        قول لفهد العنزي إن السيارة جاهزة | فهد المطيري
        ارسل لأحمد خالد الصورة | أحمد سالم
        دز حق هلا الصور | هند
        مساء الخير يا راكان، المفتاح عند الحارس | ناصر
        """;

    private static void None(string wrong) => Assert.True(wrong.Length == 0, wrong);

    [Fact]
    public void EverydayWordsAreNobody() => None(string.Join("\n", Pairs(Ordinary).Select(p => (p, Said: Other(p.Words, p.Open))).Where(p => p.Said is not null).Select(p => $"\"{p.p.Words}\" with {p.p.Open} open: the owner said {p.Said}")));

    [Fact]
    public void WhoIsNamedIsStillNamed() => None(string.Join("\n", Pairs(Another).Where(p => Other(p.Words, p.Open) is null).Select(p => $"\"{p.Words}\" goes to {p.Open}")));

    /// <summary>The chat has the whole name that was said. As a later word it may be the father's, so a better one on the list comes first.</summary>
    [Theory]
    [InlineData("tell Omar I'm late", "Ali Omar")]
    [InlineData("send Fahad the file", "Nasser Fahad")]
    [InlineData("call Khaled", "Mona Khalid")]
    [InlineData("قول لعمر اني متأخر", "علي عمر")]
    [InlineData("tell Omar I'm late", "Omar Ali")]
    [InlineData("tell Omar I'm late", "Dr. Omar")]
    [InlineData("tell Hatem I'm late", "Eng Hatem Saleh")]
    [InlineData("tell Adnan I'm late", "Coach Adnan")]
    [InlineData("tell Khaled I'm late", "Mr Khalid")]
    [InlineData("tell Omar I'm late", "Uncle Omar")]
    [InlineData("قول لخالد اني متأخر", "دكتور خالد")]
    [InlineData("قول لحاتم اني متأخر", "م. حاتم")]
    [InlineData("tell Omar Saleh I'm late", "Ali Omar Saleh")]
    public void TheWholeNameInTheChatIsEnough(string words, string open)
    {
        foreach (var searched in new[] { false, true }) Assert.Null(Asked.Stranger(new[] { words }, Array.Empty<string>(), open, searched: searched));
    }

    /// <summary>One is called and somebody else gets a message: each gets only their own.</summary>
    [Theory]
    [InlineData("call Omar and tell Sara I'm late", "Omar", "Sara")]
    [InlineData("text Priya the address and then ring Hassan", "Hassan", "Priya")]
    [InlineData("get Nasser on the phone and message Dina that we start", "Nasser", "Dina")]
    [InlineData("اتصل على عمر وقول لسارة اني متأخر", "عمر", "سارة")]
    [InlineData("طرش لدينا الموعد ودق على حسن", "حسن", "دينا")]
    public void ACallAndAMessageAreForTwoPeople(string words, string rung, string written)
    {
        string? Said(string open, bool? call) => Asked.Stranger(new[] { words }, Array.Empty<string>(), open, call: call);
        Assert.All(new[] { Said(rung, true), Said(written, false), Said(rung, null), Said(written, null) }, Assert.Null);
        Assert.NotNull(Said(rung, false));
        Assert.NotNull(Said(written, true));
    }

    /// <summary>"Him" after a call is the one who was called.</summary>
    [Theory]
    [InlineData("call Omar and tell him I'm late", "Omar")]
    [InlineData("call Omar, if he doesn't answer text him that I'm late", "Omar")]
    [InlineData("اتصل على عمر وقوله اني متأخر", "عمر")]
    public void TheOneWhoIsCalledCanGetTheMessageToo(string words, string open)
    {
        foreach (var call in new[] { true, false }) Assert.Null(Asked.Stranger(new[] { words }, Array.Empty<string>(), open, call: call));
        Assert.NotNull(Asked.Stranger(new[] { words }, Array.Empty<string>(), "Lina", call: false));
    }

    /// <summary>The names people call each other by, and those that only look like it.</summary>
    [Fact]
    public void ShortFormsAreTheSameName()
    {
        string[] same = { "Mohd Mohammed", "Aziz Abdulaziz", "عزوز عبدالعزيز", "Rim Reem", "Yousef Joseph", "Joe Yusuf", "Mike Michael", "Dave David", "Bob Robert", "Rob Robert", "Bill William", "Will William", "Dick Richard", "Ted Edward", "Ted Theodore", "Mick Michael", "Kathy Katherine", "Jenny Jennifer", "Jim James", "Tom Thomas", "Tony Anthony", "Steve Stephen", "Alex Alexandra", "Alex Alexander",
            "Andy Andrew", "Matt Matthew", "Dan Daniel", "Ben Benjamin", "Kate Katherine", "Liz Elizabeth", "Jen Jennifer", "Nick Nicholas", "Chris Christopher", "Chris Christina", "Sam Samuel", "Sam Samantha", "Abood Abdullah", "عبود عبدالرحمن", "Dahoom Abdulrahman", "Jon Jonathan", "Pat Patricia", "Tim Timothy", "Jess Jessica" };
        string[] others = { "Mohd Mahmoud", "Aziz Aziza", "Rim Rima", "Mike Mark", "Dan Dana", "Bob Bill", "Tom Tony", "Samuel Samantha", "Alexander Alexandra", "Christopher Christina", "Abdullah Abdulrahman", "Abdullah Abdulaziz", "Jen Jenna", "Kate Kim", "Joe John", "Tim Tom", "Danny Dina", "Sam Sami", "Nick Nora", "Patrick Patricia", "Will Bill", "Rob Bob", "Rick Dick", "Kate Kathy", "Mike Mick", "Ted Ed", "Jen Jenny" };
        IEnumerable<string> Told(string[] pairs, bool alike) => pairs.Select(p => p.Split(' ')).SelectMany(p => new[] { (A: p[0], B: p[1]), (A: p[1], B: p[0]) }).Where(p => (Other($"tell {p.A} I'm late", p.B + " Haddad") is null) != alike).Select(p => $"{p.A} {(alike ? "is not" : "is")} {p.B}");
        None(string.Join("\n", Told(same, true).Concat(Told(others, false))));
    }

    // ---- the right chat under the name that a real list of contacts shows --------------------------------------------

    /// <summary>What was said, and the chat it is for. Titles, family, jobs, both alphabets, digits for letters, and what people write behind a name.</summary>
    private const string Right = """
        tell Doctor Hanan I'm on the way | Dr. Hanan Dermatology
        tell Dr Yaser the results are ready | د. ياسر
        tell Doctor Mariam I'll be late | Dr Maryam Clinic
        message Engineer Bader about the drawings | Eng. Bader
        tell Captain Fawaz we start at six | Capt Fawaz Football
        tell Mr Thomas the lease is signed | Thomas Landlord
        tell nurse Sunita the bed is free | Sunita Nurse
        tell Nurse Jocelyn the bed is free | Jocelyn
        tell coach Adnan I'm injured | Adnan Gym
        tell teacher Hala my son is sick | Teacher Hala KG2
        tell mama I arrived | Yumma ❤️
        tell mama I arrived | أمي
        tell mom I arrived | Mother
        tell my mother I arrived | يمه
        tell baba to call me | Yuba
        tell my dad to call me | الوالد
        tell the driver I'm ready | Raju Driver
        text the babysitter we are late | Maricel
        send the accountant the invoices | Vivek Accounts
        tell reception I'm here | Front Desk
        tell the pharmacy the order is wrong | صيدلية السلام
        tell HR I'm on leave | Rana HR
        send it to HR | Rana Human Resources
        tell the family group dinner is at eight | العايلة 🏠
        tell the football group I'm in | Thursday Football ⚽
        tell Omar I'm late | Omar 2
        tell Omar I'm late | Omar New Number
        tell Omar I'm late | Work Omar
        tell Omar I'm late | Ali Omar
        tell Omar I'm late | عمر الشغل
        tell Omar I'm late | 3omar
        tell Hamad I'm late | 7amad
        tell Mohammed I'm late | Mo7ammad
        tell Mohammed I'm late | m7md_q8
        tell Khaled I'm late | 5aled
        tell Saad I'm late | Sa3ad
        tell Abdullah I'm late | 3bdullah
        tell Omar I'm late | OMAR AL-SABAH
        tell Omar Saleh I'm late | Omar S.
        tell Omar Saleh I'm late | O. Saleh
        tell Omar Saleh I'm late | Omar
        tell Omar Al Saleh I'm late | Omar AlSaleh
        tell Omar Al Saleh I'm late | عمر الصالح
        tell Abdulrahman I'm late | Abdul Rahman Office
        tell Abdul Aziz I'm late | عبدالعزيز
        tell Aziz I'm late | Abdulaziz Bank
        tell Abu Nasser I'm late | Bu Nasser
        tell Abu Nasser I'm late | بوناصر
        tell Um Khalid I'm late | ام خالد الجيران
        tell Noura I'm late | Nora
        tell Layla I'm late | ليلى
        tell Zainab I'm late | Zaynab
        tell Hussein I'm late | حسين
        tell Priya I'm late | Priya Sharma
        tell Rajesh the pump works | Rajesh AC
        tell Mike I'm late | Michael Scott
        tell Liz I'm late | Elizabeth
        tell Jenny I'm late | Jennifer Lopez Dentist
        tell uncle Salem I'm late | Salem
        tell uncle Salem I'm late | عمي سالم
        tell aunty Mona I'm late | خالتي منى
        tell my friend Yousef I'm late | Joseph Gym
        tell my cousin Talal I'm late | Talal Cousin
        send Sara the address | Sara Haddad
        send the photos to Dalal from the wedding | Dalal
        reply to Hassan that it's fine | Hassan Al Ali
        reply Tamam | Hassan
        reply Sounds good, see you Thursday | Hassan
        answer Yes please | Hassan
        text Inshallah tomorrow | Hassan
        send Happy Birthday | Hassan
        say I'll pick Dana up from school | Hassan
        tell him Khaled has the keys | Hassan
        tell the driver Omar is waiting at gate two | Raju Driver
        tell my wife Sara is coming over | Wife 🌹
        let Nabil know that Tareq cancelled | Nabil Maintenance
        call Salwa | Aunty Salwa
        call the clinic | Al Salam Clinic
        ring my mom | ماما
        قول للدكتور خالد اني بالطريق | د. خالد العيادة
        قول للدكتور خالد اني بالطريق | Dr Khaled
        قولي للدكتورة منى اني بالطريق | Dr. Mona
        قول حق المهندس بدر الشغل خلص | م. بدر
        اكتب حق الاستاذ فهد الدرس باجر | الاستاذ فهد
        قول حق امي وصلت | Yumma
        قول ليمه وصلت | امي
        قول لابوي وصلت | بابا
        قول لابوي وصلت | يبه 💙
        خبر السايق اني جاهزة | Raju Driver
        خبري الدريول اني جاهزة | السايق
        قول حق بو ناصر اني برا | ابو ناصر
        قول حق بو ناصر اني برا | Abu Nasser
        قول لام خالد العشا جاهز | Um Khalid
        قول لعبدالعزيز اني تأخرت | عزوز
        قول لعبدالله اني تأخرت | Abdulla
        قول لحمد اني تأخرت | 7amad
        قول لمحمد جابر اني تأخرت | محمد
        قول لفهد العنزي ان الموعد تغير | فهد العنزي
        دزي لنورة الصور | Nora
        طرش لدلال صور العرس | دلال
        رد على حسن وقوله تمام | Hassan
        قوله خالد عنده المفتاح | حسن
        رد ان شاء الله باجر | حسن
        دق على سلوى | خالتي سلوى
        tell Doctor Hessa the scan is back | Dr. Hissa Al-Otaibi (Radiology)
        message Dr Philip that room four is ready | Dr. Philippe
        tell nurse Mary the drip is done | Sr. Mary
        tell sister Mary the drip is done | Mary ICU
        send Doctor Nasser the file | د ناصر العظام
        let Dr Sami know the patient is here | Sami (Ortho)
        tell Professor Alan I'll submit tonight | Prof. Allan
        tell Sheikh Mishal I'm honored | الشيخ مشعل
        tell Mrs Fernandes the class is moved | Fernandez Teacher
        ask Abu Khalid if the chalet is free | Abo Khaled Chalet
        ask Abu Khalid if the chalet is free | بو خالد شاليه
        tell Um Ahmed the dress is ready | أم أحمد
        tell Um Ahmed the dress is ready | Om Ahmad Tailor
        tell mommy I'm fine | Mama ❤️❤️
        tell mama I'm fine | الغالية
        tell mama I'm fine | Umi
        tell dad I'm fine | Baba 👑
        tell dad I'm fine | الوالد الله يحفظه
        tell my grandma I'm fine | يدتي
        tell my uncle I'm fine | Khalo Adel
        tell uncle Adel I'm fine | Khalo Adel
        tell aunt Salwa I'm fine | Aunty Salwa 🌸
        tell my wife I'm late | My Love ❤️
        tell my wife I'm late | حبيبتي
        tell my wife I'm late | Wifey
        text my boss I'm late | Boss
        text my boss I'm late | المدير
        tell the building guard the gate is stuck | Haris Building
        tell the gym I'm freezing my membership | Oxygen Gym
        tell the school my son is sick | British School KW
        ask the pharmacy if it's in stock | Al Mutawa Pharmacy
        tell customer service the router is dead | Zain Support
        message maintenance that the lift is stuck | Building Maintenance
        tell security the car is mine | Security Gate 2
        tell the guys I'm on my way | Diwaniya 🔥
        tell the girls dinner is on me | Girls Night 💃
        tell the team the build is out | Dev Team
        send the family group the photos | عائلتي
        send the photos to the family | Al Sabah Family
        tell Mohammad I'm late | Mohd Office
        tell Mohammad I'm late | Moh'd Driver
        tell Mohammad I'm late | محمد جديد
        tell Mohammad I'm late | Muhammed Asif
        tell Ahmed I'm late | A7med
        tell Ahmed I'm late | a7mad.kw
        tell Khaled I'm late | 5alid
        tell Khaled I'm late | khaled_1994
        tell Talal I'm late | 6alal
        tell Saleh I'm late | Sale7
        tell Saleh I'm late | 9ale7
        tell Aisha I'm late | 3aisha
        tell Aisha I'm late | Aysha Bakery
        tell Ghadeer I'm late | غدير
        tell Yousef Al Ali I'm late | Yousef AlAli
        tell Yousef Al Ali I'm late | يوسف العلي
        tell Yousef Al Ali I'm late | Yousif
        tell Yousef Al Ali I'm late | Yousef Gym
        tell Bader Al Mutairi I'm late | بدر المطيري
        tell Bader Al Mutairi I'm late | Bader M
        tell Bader Al Mutairi I'm late | Bader Almutairi 🇰🇼
        tell Fatima Zahra I'm late | Fatma Zahraa
        tell Fatima from work I'm late | Fatima Work
        tell Fatima from accounting I'm late | Fatima Accounts
        tell John Smith I'm late | John S
        tell John Smith I'm late | Smith, John
        tell Jonathan I'm late | Jon
        tell Katherine I'm late | Kate Yoga
        tell Bob I'm late | Robert
        tell Alex the gym opens at six | Alexandra PT
        tell Rajesh the AC leaks | Rajesh Technician
        tell Rajesh the AC leaks | راجيش مكيفات
        tell Sunil the car needs a wash | Suneel Driver
        tell Deepa I'm late | Dipa
        tell Maricel to pick up the kids | Marisel Nanny
        tell Maiz I'm late | MAIZ
        tell Maiz I'm late | مايز
        tell Maiz I'm late | maiz.tv
        tell Nunu I'm late | Nunu 💕
        tell Bibi I'm late | Beebee
        tell Abdulwahab I'm late | عبدالوهاب
        tell Abdul Wahab I'm late | Abdulwahab Cars
        tell Abdulmohsen I'm late | Abdul Mohsen
        tell Abdulmohsen I'm late | Mohsen
        tell Saad Al Ajmi I'm late | Saad Ajmi
        call Dr Hanan | Hanan Clinic
        call uncle Faisal | عمي فيصل
        call home | Home
        send Ali the location | علي
        send Ali the location | Ali 🚗
        send Omar and Sara the location | Sara
        answer Priya that we're open | Priya (Patient)
        reply to Mona | Mona 💐
        reply to the last message from Dana | Dana
        قول لدكتور ناصر المريض وصل | Dr Naser
        قول حق الدكتورة هدى المريض وصل | د.هدى
        قول حق الممرضة ماري المريض وصل | Mary Nurse
        قول حق المهندسة نورة المخطط جاهز | نورة المهندسة
        قول حق كابتن فواز التمرين الساعة ست | Fawaz Captain
        قول حق ماما اني بخير | الغالية ❤
        قول حق يمه اني بخير | Mama
        قول حق يبه اني بخير | Baba
        قول حق ابوي اني بخير | الوالد
        قول حق عمي سالم اني بخير | Uncle Salem
        قول حق خالتي منى اني بخير | Mona
        قول حق خالي فهد اني بخير | خالي فهد
        قول حق مرتي اني تأخرت | ام العيال
        قول حق الحارس الباب مسكر | حارس العمارة
        قول حق راعي البقالة الغاز خلص | بقالة النور
        قول حق الشباب اني بالطريق | الديوانية
        قول لربعي اني بالطريق | ديوانية بو سالم
        قول حق عبدالرحمن اني تأخرت | دحوم
        قول حق عبدالرحمن اني تأخرت | Abdulrahman Q8
        قول حق يوسف العلي اني تأخرت | Yousef Al-Ali
        قول حق بدر المطيري اني تأخرت | Bader
        قول حق سعد العجمي اني تأخرت | سعد
        قول حق جاسم اني تأخرت | Jassem
        قول حق راجيش المكيف خربان | Rajesh AC
        قول حق سارة وفهد اني تأخرت | فهد
        قولي حق هند اني تأخرت | Hind 🌷
        قوليله اني تأخرت | طلال
        خبريها اني تأخرت | طلال
        كلم علي وقوله اني تأخرت | علي
        كلم علي وقوله اني تأخرت | Ali
        دز حق علي اللوكيشن | Ali Work
        دز اللوكيشن حق علي | علي
        ارسل لأحمد الصالح الفاتورة | Ahmed Al Saleh
        ارسل لأحمد الصالح الفاتورة | أحمد
        رد على مريم | Mariam
        رد على مريم وقولها تمام | Maryam Dentist
        اتصل على امي | Mama
        اتصل بفهد | Fahad
        tell Fatima I'm late | فطوم
        tell Othman I'm late | Osman Bank
        tell Sara I'm late | Sara Ahmed
        tell Omar Saleh I'm late | Omar Al-Saleh
        tell Omar Saleh I'm late | Omar bin Saleh
        tell Omar Saleh I'm late | Omar Khalid Saleh
        tell Sara Khalid I'm late | Sara Khaled 🌸 Work
        tell Sara Rashid I'm late | Sara Al Rashidi
        tell Fahad Al Mutairi I'm late | فهد المطيري
        tell Sara Mohammed I'm late | Sara Mohd
        قول لسارة خالد اني تأخرت | سارة الخالد
        قول لمحمد جابر اني تأخرت | محمد بن جابر
        tell John Smith I'm late | Smith John
        tell Essa I'm late | Isa
        tell Thuraya I'm late | Soraya
        tell Dawood I'm late | داود
        tell Saad I'm late | Sa'ad Office
        tell Sa'ad I'm late | Saad
        tell Ra'ed we'll be late | رائد
        tell Omar's lawyer I'm late | Omar's Lawyer
        tell Moaaz I'm late | Mo'az
        tell Sheikha Mona I'm honored | Sheikha Mona
        قول لشيخة تكلمني | شيخة العنزي
        قول للدكتور يكلمني | د. خالد
        """;

    /// <summary>A job, a relative or a group, and a chat under a name. Contacts are saved under their own names, so the rule cannot know and says nothing. A better row on the list still counts.</summary>
    private const string Roles = """
        tell my grandma I'm late | Yadda 🤍
        tell mama I'm fine | Umi
        tell mama I'm fine | الغالية
        tell my mom I'm fine | My Love ❤️
        tell my wife I'm late | My Love ❤️
        tell my wife I'm late | حبيبتي
        قول حق مرتي اني تأخرت | ام العيال
        tell my husband I'm late | Hubby ❤
        قول حق عمتي اني تأخرت | عمتو نورة
        tell my aunt I'm late | Khalto Mona
        tell the nurses the shift moved | Nursing Night Shift
        خبري الممرضات ان الدوام تغير | تمريض الطوارئ
        text my boss I'm late | المدير
        reply to the offer | Hala
        reply to the newsletter | Hala
        reply to the banner thing | Hala
        reply to the invite with yes | Hala
        """;

    [Fact]
    public void TheSameOneInOtherWordsIsNotHeld() => None(string.Join("\n", Pairs(Roles).Where(p => Other(p.Words, p.Open) is not null).Select(p => $"\"{p.Words}\" with {p.Open} open is held")));

    /// <summary>A name was said, and the chat shares none with it, whatever title both have.</summary>
    private const string Strict = """
        tell Omar I'm late | Hassan
        tell Marwa I'm late | Marwan
        tell Ali I'm late | Alia
        tell Aziz I'm late | Aziza
        tell Mai I'm late | Maiz
        tell Sara Khalid I'm late | Sara Ahmed
        tell Sara Khalid I'm late | Dr. Sara Ahmed Clinic
        tell Omar Saleh I'm late | Omar Khalid
        tell Khalid Al Fadhli I'm late | Khalid Al Sabah
        tell Mona bint Fahad I'm late | Mona Saleh
        tell Lina Haddad I'm late | Lina Mansour
        tell Fahad Al Enezi I'm late | فهد المطيري
        tell Omar Saleh I'm late | عمر خالد
        قول لفهد العنزي اني تأخرت | فهد المطيري
        قول لمحمد جابر اني تأخرت | محمد صالح
        خبر سارة الأحمد اني تأخرت | سارة العلي
        قول حق خالتي اني تأخرت | عمتي نورة
        قول لعمي اني تأخرت | خالي ناصر
        قول حق بدر اني تأخرت | بدور
        tell Ali Plumber the sink leaks | Omar Plumber
        message Priya the shop is closed | Sunita
        send the file to Rajesh | Suresh
        call Tareq | Fares
        tell Doctor Khalid I'm late | Dr. Salem
        tell Dr Huda I'm late | Dr Hadi
        tell uncle Salem I'm late | Uncle Adel
        tell aunty Mona I'm late | Aunty Salwa
        tell nurse Grace I'm late | Nurse Joy
        tell Abu Nasser I'm late | Abu Salem
        tell Abu Nasser I'm late | Nasser
        tell Um Khalid I'm late | Um Ali
        tell Nasser I'm late | Abu Nasser
        tell my mom I'm late | Dad ❤
        قول حق امي وصلت | يبه
        قول حق خالد وصلت | طلال
        قول للدكتور خالد وصلت | د. سالم
        قول حق خالتي منى وصلت | خالتي سلوى
        قول حق بو ناصر وصلت | بو سالم
        قول حق لطيفة وصلت | لولوة
        دز حق راجيش الصورة | فهد
        خبر مايز وصلت | مازن
        رد على سارة | ريم
        اتصل على طارق | فارس
        كلم طارق وقوله وصلت | فارس
        """;

    /// <summary>An app that shows the name only in its list: the row goes on with the last message.</summary>
    [Fact]
    public void ARowOfTheRightChatIsNotHeld() => None(string.Join("\n", Pairs(Right).Select(p => (p, Row: Asked.NameOf(p.Open + (p.Open[0] > '\u0600' ? " تمام شكرا 12:30" : " see you at seven 12:30")))).Where(p => Asked.Stranger(new[] { p.p.Words }, Array.Empty<string>(), p.Row, searched: true) is not null).Select(p => $"\"{p.p.Words}\" with {p.p.Open} open, read as {p.Row}")));

    [Fact]
    public void ANameThatTheChatDoesNotShareIsHeldEveryTime() => None(string.Join("\n", Pairs(Strict).Where(p => new[] { false, true }.Any(s => Asked.Stranger(new[] { p.Words }, Array.Empty<string>(), p.Open, searched: s) is null)).Select(p => $"\"{p.Words}\" goes to {p.Open}")));

    [Fact]
    public void TheRightChatIsNeverHeld() => None(string.Join("\n", Pairs(Right).SelectMany(p => new[] { false, true }.Select(s => (p, s, Said: Asked.Stranger(new[] { p.Words }, Array.Empty<string>(), p.Open, new[] { "Sultana", p.Open, "Mazen" }, searched: s)))).Where(p => p.Said is not null).Select(p => $"\"{p.p.Words}\" with {p.p.Open} open: the owner said {p.Said} (searched: {p.s})")));

    /// <summary>What was said, the open chat, and a row of the list that is clearly the one who was meant.</summary>
    [Theory]
    [InlineData("tell my mom I'm late", "Maiz", "Mama ❤")]
    [InlineData("tell the plumber the sink leaks", "Omar", "Plumber Hassan")]
    [InlineData("قول لامي اني تأخرت", "سارة", "يمه")]
    [InlineData("tell Dr Yaser I'm late", "Yaser Gym", "Dr. Yasser")]
    [InlineData("tell Omar Saleh I'm late", "Omar", "Omar Saleh")]
    [InlineData("tell Omar I'm late", "Ali Omar", "Omar Khalid")]
    [InlineData("قولي لعمتي اني تأخرت", "خالتي نورة", "عمتي")]
    [InlineData("tell my wife I'm late", "My Love ❤", "Wifey")]
    public void AClearlyBetterOneOnTheListComesFirst(string words, string open, string better)
    {
        Assert.NotNull(Other(words, open, rows: new[] { open, better, "Dana" }));
        Assert.Null(Other(words, better, rows: new[] { open, better, "Dana" }));
    }

    /// <summary>A chat that shares a name with the words, and has another one beside it: one search, and then the AI knows better.</summary>
    [Theory]
    // The other word may be a job, a company or a note.
    [InlineData("tell Omar Saleh I'm late", "Omar Toyota")]
    [InlineData("tell Omar Saleh I'm late", "Omar Garage Hawally")]
    [InlineData("tell Omar Saleh I'm late", "Omar Suzuki")]
    [InlineData("tell Ahmed Radiology I'm late", "Ahmed Khalid")]
    [InlineData("قول لفهد العنزي اني تأخرت", "فهد الكراج")]
    [InlineData("قول لفهد العنزي اني تأخرت", "فهد الكهربائي")]
    // Nearly the same name, or a short form of it.
    [InlineData("tell Fahad Al Enezi I'm late", "Fahad Alanzi")]
    [InlineData("tell Raj I'm late", "Rajesh Kumar")]
    [InlineData("قول لفهد اني تأخرت", "فهودي")]
    public void WhoSharesANameWaitsForOneSearch(string words, string open)
    {
        Assert.Equal((true, false), (Asked.Stranger(new[] { words }, Array.Empty<string>(), open, searched: false) is not null, Asked.Stranger(new[] { words }, Array.Empty<string>(), open, searched: true) is not null));
        // Nobody who shares no name gets it, however often the AI looked.
        Assert.NotNull(Asked.Stranger(new[] { words }, Array.Empty<string>(), "Hassan", searched: true));
    }

    /// <summary>It is an order to send, for a man or a woman, with the one who gets it before or after somebody who does not.</summary>
    private const string Orders = """
        دزيها حق منيرة
        قوله أنا بالسيارة
        قوليلها العشا جاهز
        قوليله يرد علي
        ذكر فيصل بالموعد
        ذكري سعاد بالدوا
        ذكره بالموعد
        ذكريها بالدوا
        عقب ما تخلص خبر فيصل
        بعد ما تخلصين قولي لفيصل اني وصلت
        اكتبي لخالتي مبروك
        اكتب لخالي مبروك
        اكتبله اني وصلت
        اكتبيلها اني وصلت
        خبريه اني تأخرت
        خبري هند اني تأخرت
        بلغيها ان الموعد تغير
        بلغيهم ان الموعد تغير
        اسالي حمد وينه
        اساله وينه
        اساليه وينه
        كلم فيصل وقوله اني تأخرت
        ارسليها لدلال
        ارسليله الصورة
        طرشيه حق بدر
        طرشيلها الصورة
        ابعثيها لدلال
        جاوبيه
        جاوبيها بنعم
        ردي عليها بنعم
        ردي على دلال قولي تمام
        مو له دزها حق بدر
        لا مو لها طرشها حق دلال
        مو حق بدر دزها حق دلال
        مو بدر دزها لدلال
        no not him send it to Dalal
        not her send it to Dalal
        not Bader send it to Dalal
        no not them text Dalal
        after you finish remind Faisal about the gas
        remind Faisal about the gas
        remind her about the medicine
        tell mama I arrived
        write to my aunt happy new year
        ذكر الموظفين بالاجتماع
        ذكر رحمة بموعدها
        ذكري العيال بالواجب
        خبر الكل بالتغيير
        اشكر سعاد على الورد
        اشكريها على الورد
        واشكر بدر على العزيمة
        say to Maricel that dinner is late
        say to my brother that I'm outside
        don't email just text Bader that I'm late
        don't call him just message him that I'm late
        I said Rupa not Nupur tell her the cake is ready
        ممكن تدزينها حق دلال
        تقدرين تقولين لدلال اني تأخرت
        ابيج تدزين لدلال الصورة
        """;
    /// <summary>No order to send: not to, not now, not yet, a draft, a question, or only talk.</summary>
    private const string NoOrders = """
        لا ترسليها
        لا تدزينها حق دلال
        لا تقولين لها
        لا تخبرين فيصل
        مو الحين دزيها بعدين
        that one is for Dalal
        هذي حق دلال
        هالمسج حق دلال
        ذكرني بالموعد
        ذكريني بالموعد
        قولي كم الساعة
        قوليلي شنو كتب
        خبريني اذا كتب
        اكتبي رد حق دلال
        جهزي رد حق دلال
        جهزيلي رد حق دلال
        حضري رسالة لدلال
        اكتبي اني وصلت وخليها
        اذا كتب فيصل ذكره بالموعد
        لما تخلص سارة خبرها
        بمناسبة ذكرى زواجنا
        did you remind Faisal
        do not send it to her
        don't just text him
        never just send it
        don't call or text him
        don't text just prepare it
        not now tell him later
        I'm not going to tell him
        I'm not gonna tell him
        do not tell him
        I said do not tell her
        not yet tell him tomorrow
        say to me what it says
        ذكر الله
        اشكرك
        لا تذكر فيصل بالموعد
        لا تشكر سعاد
        كم مرة ذكر فيصل الموعد
        ذكرى زواجنا باجر
        ذكرى الزواج باجر
        ذكرى زواجنا بالصور
        خبر عاجل بالتلفزيون
        علم الكويت بالصور
        I would not send it
        don't text him
        خليني اشوفها قبل ما تدزينها
        انا بدزها
        افتحي محادثة دلال
        كلمت فيصل
        """;

    [Fact]
    public void APlainOrderSendsAndNothingElseDoes()
    {
        static IEnumerable<string> Lines(string all) => all.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);
        None(string.Join("\n", Lines(Orders).Where(l => !Asked.For(Act.Send, new[] { l })).Select(l => $"held: {l}").Concat(Lines(NoOrders).Where(l => Asked.For(Act.Send, new[] { l })).Select(l => $"sent: {l}"))));
    }
}
