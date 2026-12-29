using Onyx.Core;

namespace Onyx.Core.Tests;

public class HearingTests
{
    // ---- names in Arabic letters -----------------------------------------------------------------------------------

    /// <summary>What a PC like the owner's may have installed. Every pair below is looked up among all of these.</summary>
    private static readonly string[] Installed =
    {
        "Discord", "Google Chrome", "chrome", "Microsoft Edge", "edge", "Firefox", "Brave", "Spotify", "WhatsApp", "Telegram Desktop", "Slack", "Zoom Workplace", "Microsoft Teams", "teams",
        "Word", "Excel", "PowerPoint", "Outlook", "OneNote", "OneDrive", "Notepad", "Paint", "Calculator", "Settings", "Terminal", "Command Prompt", "cmd", "Visual Studio Code", "code", "vs code",
        "Visual Studio 2022", "GitHub Desktop", "Docker Desktop", "Notion", "Notion Calendar", "Figma", "Adobe Photoshop 2025", "Adobe Premiere Pro 2025", "Adobe Acrobat", "Illustrator", "Steam", "Epic Games Launcher",
        "Roblox Player", "Minecraft Launcher", "VLC media player", "OBS Studio", "ChatGPT", "Claude", "Cursor", "Netflix", "YouTube", "Gmail", "TikTok", "CapCut", "Canva", "Blender", "Skype", "Signal", "Xbox",
        "NVIDIA App", "Opera", "7-Zip File Manager", "Snipping Tool", "Task Manager", "Obsidian", "Audacity", "Messenger", "Instagram", "Photos", "LinkedIn", "المصحف الشريف",
        // Names that ordinary Arabic words once opened.
        "Crop Images: Adobe Express Photos", "Bongo Cat", "Release Notes", "Visual Studio Installer", "Voice access", "Game Bar", "Party Animals", "Live captions", "Where Winds Meet", "MIO Memories in Orbit",
        "Microsoft Store", "store", "Stremio", "Run", "Camera", "WSL", "Media Player", "EA", "Files", "Movies", "Valorant", "Among Us", "Comet", "Medal", "Ollama",
    };

    private static (string Value, bool Whole)? Hear(string spoken) =>
        Names.Pick(spoken, Installed.Select(n => KeyValuePair.Create(Router.Key(n), n)));

    [Theory]
    [InlineData("ديسكورد", "Discord")]
    [InlineData("دسكورد", "Discord")]
    [InlineData("الديسكورد", "Discord")]
    [InlineData("كروم", "chrome")]
    [InlineData("جوجل كروم", "Google Chrome")]
    [InlineData("قوقل كروم", "Google Chrome")]
    [InlineData("غوغل كروم", "Google Chrome")]
    [InlineData("مايكروسوفت إيدج", "Microsoft Edge")]
    [InlineData("ايدج", "edge")]
    [InlineData("فايرفوكس", "Firefox")]
    [InlineData("بريف", "Brave")]
    [InlineData("سبوتيفاي", "Spotify")]
    [InlineData("اسبوتيفاي", "Spotify")]
    [InlineData("واتساب", "WhatsApp")]
    [InlineData("الواتس اب", "WhatsApp")]
    [InlineData("واتس آب", "WhatsApp")]
    [InlineData("سلاك", "Slack")]
    [InlineData("تيمز", "teams")]
    [InlineData("وورد", "Word")]
    [InlineData("الوورد", "Word")]
    [InlineData("اكسل", "Excel")]
    [InlineData("إكسيل", "Excel")]
    [InlineData("باوربوينت", "PowerPoint")]
    [InlineData("بوربوينت", "PowerPoint")]
    [InlineData("باور بوينت", "PowerPoint")]
    [InlineData("اوتلوك", "Outlook")]
    [InlineData("ون نوت", "OneNote")]
    [InlineData("وان درايف", "OneDrive")]
    [InlineData("نوت باد", "Notepad")]
    [InlineData("كالكوليتر", "Calculator")]
    [InlineData("تيرمنال", "Terminal")]
    [InlineData("فيجوال ستوديو كود", "Visual Studio Code")]
    [InlineData("فيجوال استوديو كود", "Visual Studio Code")]
    [InlineData("في اس كود", "vs code")]
    [InlineData("نوشن", "Notion")]
    [InlineData("فيجما", "Figma")]
    [InlineData("فيقما", "Figma")]
    [InlineData("ستيم", "Steam")]
    [InlineData("اليستريتور", "Illustrator")]
    [InlineData("شات جي بي تي", "ChatGPT")]
    [InlineData("كلود", "Claude")]
    [InlineData("كيرسر", "Cursor")]
    [InlineData("نتفلكس", "Netflix")]
    [InlineData("نتفليكس", "Netflix")]
    [InlineData("يوتيوب", "YouTube")]
    [InlineData("اليوتيوب", "YouTube")]
    [InlineData("جيميل", "Gmail")]
    [InlineData("تيك توك", "TikTok")]
    [InlineData("كاب كات", "CapCut")]
    [InlineData("كانفا", "Canva")]
    [InlineData("بلندر", "Blender")]
    [InlineData("سكايب", "Skype")]
    [InlineData("سيجنال", "Signal")]
    [InlineData("اكس بوكس", "Xbox")]
    [InlineData("اوبرا", "Opera")]
    [InlineData("اوبسيديان", "Obsidian")]
    [InlineData("ماسنجر", "Messenger")]
    [InlineData("مسنجر", "Messenger")]
    [InlineData("انستقرام", "Instagram")]
    [InlineData("إنستغرام", "Instagram")]
    [InlineData("انستجرام", "Instagram")]
    [InlineData("لينكد ان", "LinkedIn")]
    [InlineData("بينت", "Paint")]
    [InlineData("المصحف الشريف", "المصحف الشريف")]
    [InlineData("ستور", "store")]
    [InlineData("مايكروسوفت ستور", "Microsoft Store")]
    [InlineData("ستريميو", "Stremio")]
    [InlineData("كاميرا", "Camera")]
    [InlineData("الكاميرا", "Camera")]
    [InlineData("سي ام دي", "cmd")]
    [InlineData("دبليو اس ال", "WSL")]
    [InlineData("ادوبي اكروبات", "Adobe Acrobat")]
    [InlineData("بونقو كات", "Bongo Cat")]
    [InlineData("قيم بار", "Game Bar")]
    [InlineData("اي ايه", "EA")]
    [InlineData("فايلز", "Files")]
    [InlineData("موفيز", "Movies")]
    [InlineData("فالورانت", "Valorant")]
    [InlineData("امونق اس", "Among Us")]
    [InlineData("كوميت", "Comet")]
    [InlineData("ميدال", "Medal")]
    [InlineData("اولاما", "Ollama")]
    public void ArabicNamesFindTheirApp(string spoken, string app) => Assert.Equal((app, true), Hear(spoken));

    [Theory]
    [InlineData("تيليجرام", "Telegram Desktop")]
    [InlineData("تلقرام", "Telegram Desktop")]
    [InlineData("التليغرام", "Telegram Desktop")]
    [InlineData("زوم", "Zoom Workplace")]
    [InlineData("روبلوكس", "Roblox Player")]
    [InlineData("ماين كرافت", "Minecraft Launcher")]
    [InlineData("ماينكرافت", "Minecraft Launcher")]
    [InlineData("في ال سي", "VLC media player")]
    [InlineData("او بي اس", "OBS Studio")]
    [InlineData("جيت هب", "GitHub Desktop")]
    [InlineData("دوكر", "Docker Desktop")]
    [InlineData("انفيديا", "NVIDIA App")]
    [InlineData("ايبك جيمز", "Epic Games Launcher")]
    [InlineData("ايبك", "Epic Games Launcher")]
    [InlineData("في ال سي ميديا", "VLC media player")]
    public void TheStartOfAnArabicNameIsNotExact(string spoken, string app) => Assert.Equal((app, false), Hear(spoken));

    [Theory]
    // More than one app starts this way.
    [InlineData("فيجوال ستوديو")]
    [InlineData("ادوبي")]
    // The inbox, a bar, a house, a lamb: words that only look a little like Word, Opera, Edge and Chrome.
    [InlineData("الوارد")]
    [InlineData("بار")]
    [InlineData("بيت")]
    [InlineData("كرم")]
    [InlineData("زيم")]
    [InlineData("سلك")]
    [InlineData("كتاب")]
    [InlineData("بنت")]
    [InlineData("ملف التقرير")]
    [InlineData("الصفحة")]
    [InlineData("الرسالة الاخيرة")]
    [InlineData("سماعة")]
    [InlineData("شات")]
    [InlineData("ديسكورد وسلاك")]
    // The group, the bank, Reels, Faisal, Facebook, the game, the party, a live stream, behind, water: the first word of a longer app name.
    [InlineData("القروب")]
    [InlineData("البنك")]
    [InlineData("الريلز")]
    [InlineData("فيصل")]
    [InlineData("الفيس")]
    [InlineData("القيم")]
    [InlineData("البارتي")]
    [InlineData("اللايف")]
    [InlineData("ورا")]
    [InlineData("الماء")]
    [InlineData("الميديا")]
    // The story, the lines, the stream, Rawan, Rayan, Jameel, Jamal, the moon, lunar, the receipt, orbit, "what", the Times: close to Store, Stremio, Run, Gmail, Camera, WSL, VLC, EA and Teams.
    [InlineData("الستوري")]
    [InlineData("السطور")]
    [InlineData("الستريم")]
    [InlineData("روان")]
    [InlineData("ريان")]
    [InlineData("جميل")]
    [InlineData("جمال")]
    [InlineData("القمر")]
    [InlineData("القمري")]
    [InlineData("الوصل")]
    [InlineData("فلك")]
    [InlineData("ايه")]
    [InlineData("التايمز")]
    [InlineData("في")]
    [InlineData("ال")]
    [InlineData("")]
    // Not Arabic letters: the plain lookup already said no.
    [InlineData("discord")]
    // Each app alone, so that two wrong hits do not hide each other.
    public void OtherArabicWordsFindNothing(string spoken) => Assert.All(Installed, n => Assert.Null(Names.Pick(spoken, new[] { KeyValuePair.Create(Router.Key(n), n) })));

    [Theory]
    [InlineData("الإعدادات", "settings")]
    [InlineData("اعدادات", "settings")]
    [InlineData("المتصفح", "browser")]
    [InlineData("الآلة الحاسبة", "calculator")]
    [InlineData("آلة حاسبة", "calculator")]
    [InlineData("الحاسبة", "calculator")]
    [InlineData("مجلد التنزيلات", "downloads")]
    [InlineData("سطح المكتب", "desktop")]
    [InlineData("لوحة التحكم", "control panel")]
    [InlineData("موجه الأوامر", "command prompt")]
    [InlineData("ديسكورد", null)]
    [InlineData("settings", null)]
    public void WindowsOwnNamesInArabic(string spoken, string? english) => Assert.Equal(english, Names.English(spoken));

    [Fact]
    public void TwoAppsWithTheSameArabicNameAreNotGuessed()
    {
        var two = new[] { KeyValuePair.Create("paint", 1), KeyValuePair.Create("point", 2) };
        Assert.Null(Names.Pick("بينت", two));
        Assert.Null(Names.Pick("روبلوكس", new[] { KeyValuePair.Create("roblox player", 1), KeyValuePair.Create("roblox studio", 2) }));
        // Two spoken names of one app are one app.
        Assert.Equal((1, true), Names.Pick("كروم", new[] { KeyValuePair.Create("chrome", 1), KeyValuePair.Create("krome", 1) }));
    }

    // ---- the router ------------------------------------------------------------------------------------------------

    private static Step? One(string said, Router? r = null) => (r ?? new Router()).Match(said, 0) is Local.Steps { Items: [var only] } ? only : null;

    [Theory]
    [InlineData("افتح ديسكورد", "ديسكورد")]
    [InlineData("افتح ديسكورد.", "ديسكورد")]
    [InlineData("إفتح الديسكورد", "الديسكورد")]
    [InlineData("اِفْتَحْ ديسكورد", "ديسكورد")]
    [InlineData("افتحي ديسكورد؟", "ديسكورد")]
    [InlineData("افتح لي ديسكورد", "ديسكورد")]
    [InlineData("افتحلي ديسكورد", "ديسكورد")]
    [InlineData("ممكن تفتح ديسكورد", "ديسكورد")]
    [InlineData("لو سمحت افتح ديسكورد", "ديسكورد")]
    [InlineData("أبي تفتح لي ديسكورد", "ديسكورد")]
    [InlineData("افتح ديسكورد من فضلك", "ديسكورد")]
    [InlineData("طيب، افتح برنامج ديسكورد", "ديسكورد")]
    [InlineData("افتح تطبيق الواتساب", "الواتساب")]
    [InlineData("افتح لعبة ماين كرافت", "ماين كرافت")]
    [InlineData("افتح فيجوال ستوديو كود", "فيجوال ستوديو كود")]
    [InlineData("افتح الإعدادات", "الإعدادات")]
    [InlineData("افتح Discord", "Discord")]
    [InlineData("افتح الDiscord", "Discord")]
    [InlineData("اوبن ديسكورد", "ديسكورد")]
    [InlineData("شغل ديسكورد", "ديسكورد")]
    [InlineData("شغّل لي ديسكورد", "ديسكورد")]
    [InlineData("افتح اه ديسكورد", "ديسكورد")]
    [InlineData("يعني افتح، امم، ديسكورد", "ديسكورد")]
    public void ArabicOpens(string said, string app) => Assert.Equal(new Step.Open(app), One(said));

    [Theory]
    [InlineData("افتح يوتيوب", "youtube")]
    [InlineData("افتح اليوتيوب", "youtube")]
    [InlineData("افتح لي موقع امازون", "amazon")]
    [InlineData("افتح انستقرام", "instagram")]
    [InlineData("شغل سبوتيفاي", "spotify")]
    public void ArabicOpensSites(string said, string site) => Assert.Equal(new Step.Web(site, ""), One(said));

    [Theory]
    [InlineData("افتح")]
    [InlineData("افتح لي")]
    [InlineData("افتح ديسكورد وارسل رسالة لمايز")]
    [InlineData("افتح يوتيوب وابحث عن قطط")]
    [InlineData("افتح ديسكورد على الشاشة الثانية")]
    [InlineData("افتح ديسكورد ثم اكتب مرحبا")]
    [InlineData("لا تفتح ديسكورد")]
    [InlineData("كيف افتح ديسكورد")]
    [InlineData("ديسكورد")]
    // Playing is not opening: these are for the player, not for a folder with that name.
    [InlineData("شغل الموسيقى")]
    [InlineData("شغل الفيديو")]
    // The same said in English words.
    [InlineData("شغل ميوزك")]
    [InlineData("شغل الميوزك")]
    [InlineData("شغل لي ميوزك")]
    [InlineData("شغل فيديوز")]
    [InlineData("شغل الموفيز")]
    // Turning on the camera in a call, the alarm, the internet.
    [InlineData("شغل الكاميرا")]
    [InlineData("شغل المنبه")]
    [InlineData("شغل الإنترنت")]
    [InlineData("شغل")]
    public void OtherArabicGoesToTheAi(string said) => Assert.Null(new Router().Match(said, 0));

    [Fact]
    public void ArabicStopStaysAStop()
    {
        foreach (var said in new[] { "توقف", "خلاص.", "إلغاء", "قف؟" }) Assert.Equal(new Local.Stop(), new Router().Match(said, 0));
    }

    [Theory]
    [InlineData("back", "alt left")]
    [InlineData("Go back.", "alt left")]
    [InlineData("um, go back", "alt left")]
    [InlineData("forward", "alt right")]
    [InlineData("go forward", "alt right")]
    [InlineData("refresh", "f5")]
    [InlineData("refresh the page", "f5")]
    [InlineData("reload this page", "f5")]
    [InlineData("close tab", "ctrl w")]
    [InlineData("close this tab", "ctrl w")]
    [InlineData("Uh, close the tab, please.", "ctrl w")]
    [InlineData("next tab", "ctrl tab")]
    [InlineData("go to the next tab", "ctrl tab")]
    [InlineData("switch to the previous tab", "ctrl shift tab")]
    [InlineData("tab 3", "ctrl 3")]
    [InlineData("tab three", "ctrl 3")]
    [InlineData("go to tab one", "ctrl 1")]
    [InlineData("switch to tab number 8", "ctrl 8")]
    [InlineData("save", "ctrl s")]
    [InlineData("save it", "ctrl s")]
    [InlineData("okay, so, save this", "ctrl s")]
    public void WholeSentenceKeys(string said, string keys) => Assert.Equal(new Step.Key(keys.Split(' ')), One(said));

    [Theory]
    // No key does one of these and only this: play and pause are one switch.
    [InlineData("pause")]
    [InlineData("play")]
    // Ctrl+9 is the last tab, not the ninth.
    [InlineData("tab 9")]
    [InlineData("tab 12")]
    [InlineData("save this as a pdf")]
    [InlineData("go back to the first email")]
    [InlineData("refresh my memory")]
    [InlineData("close the tab with the invoice")]
    [InlineData("um")]
    public void NotKeys(string said) => Assert.Null(new Router().Match(said, 0));

    [Fact]
    public void ScrollingAmountsAndFillers()
    {
        var r = new Router();
        Assert.Equal(new Step.Scroll(4), One("scroll down a little more", r));
        Assert.Equal(new Step.Scroll(-4), One("um, scroll up a bit more", r));
        Assert.Equal(new Step.Scroll(-2), One("a bit more", r));
        Assert.Equal(new Step.Glide(true, false), One("uh, keep scrolling", r));
        // A filler inside what is typed is the owner's word.
        Assert.Equal(new Step.Type(null, "um hello"), One("type um hello", r));
        Assert.Equal(new Step.Open("Notes"), One("um, open Notes", r));
        Assert.Equal(new Step.Open("Notes"), One("open, uh, Notes", r));
        Assert.Equal(new Step.Open("Discord"), One("go to um the Discord app", r));
        Assert.Equal(new Step.Open("Discord"), One("launch Discord, uh", r));
        // "So" is no hesitation here: more follows.
        Assert.Null(r.Match("open Discord so I can talk", 0));
    }

    [Theory]
    [InlineData("launch Discord", "Discord", false)]
    [InlineData("start Discord", "Discord", true)]
    [InlineData("switch to Discord", "Discord", true)]
    [InlineData("go to the Discord app", "Discord", true)]
    [InlineData("شغل ديسكورد", "ديسكورد", true)]
    public void OtherWordsForOpen(string said, string app, bool exact) =>
        Assert.Equal(new Local.Steps(new Step[] { new Step.Open(app) }, exact), new Router().Match(said, 0));

    [Theory]
    // These are also places inside the app in front.
    [InlineData("go to settings")]
    [InlineData("go to downloads")]
    [InlineData("switch to the desktop")]
    [InlineData("start music")]
    [InlineData("go to services")]
    [InlineData("go to documentation")]
    [InlineData("go to release notes")]
    [InlineData("go to the license")]
    [InlineData("go to learn more")]
    [InlineData("go to get help")]
    [InlineData("switch to the terminal")]
    [InlineData("start the camera")]
    [InlineData("go to it")]
    [InlineData("switch to the window with my mail")]
    [InlineData("start a timer for ten minutes")]
    public void PlacesGoToTheAi(string said) => Assert.Null(new Router().Match(said, 0));

    [Theory]
    [InlineData("open downloads", "steamwebhelper.exe", true), InlineData("open downloads", "explorer.exe", false), InlineData("open downloads", "Discord.exe", false), InlineData("open Discord", "steamwebhelper.exe", false), InlineData("open the store", "steam.exe", true)]
    public void SteamHasDownloadsOfItsOwn(string said, string front, bool inside) => Assert.Equal(inside, Router.Inside(new Router().Match(said, 0), front));

    // ---- sites -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("search YouTube for his latest video")]
    [InlineData("search amazon for the cheapest one")]
    [InlineData("google it")]
    [InlineData("google that name")]
    [InlineData("search for this song on Spotify")]
    [InlineData("search instagram for her last post")]
    [InlineData("open youtube and search for my channel")]
    [InlineData("search reddit for their answer")]
    public void WordsThatPointAtSomethingNeedTheAi(string said) => Assert.Null(new Router().Match(said, 0));

    [Fact]
    public void PlainSearchesStayInstant()
    {
        Assert.Equal(new Step.Web("youtube", "history of italy"), One("search YouTube for history of italy"));
        Assert.Equal(new Step.Web("google", "lasting power batteries"), One("google lasting power batteries"));
        Assert.Equal("youtube", Sites.Name("يوتيوب"));
        Assert.Equal("maps", Sites.Name("جوجل مابس"));
        Assert.Equal("gmail", Sites.Name("جي ميل"));
        Assert.Equal("x", Sites.Name("اكس"));
        foreach (var word in new[] { "ملف التقرير", "جميل", "جمال", "كس" }) Assert.Null(Sites.Name(word));
    }

    // ---- live ------------------------------------------------------------------------------------------------------

    [Fact]
    public void LiveOpensArabicNames()
    {
        Assert.Equal(new[] { new Live.Lead("ديسكورد", false) }, Live.Opens("افتح ديسكورد"));
        Assert.Equal(new[] { new Live.Lead("ديسكورد", true) }, Live.Opens("افتح لي تطبيق ديسكورد وارسل رسالة"));
        Assert.Equal(new[] { new Live.Lead("واتساب", false) }, Live.Opens("افتح واتساب"));
        Assert.Equal(new[] { new Live.Lead("ديسكورد", true) }, Live.Opens("ممكن تفتح ديسكورد، بعدين اكتب"));
        Assert.Empty(Live.Opens("لا تفتح ديسكورد"));
        Assert.Empty(Live.Opens("افتح"));
        // "Play the music" is not a name to open.
        Assert.Empty(Live.Opens("شغل الموسيقى"));
    }

    // ---- hints and lost --------------------------------------------------------------------------------------------

    [Fact]
    public void HintsPutTheOwnersWordsFirst()
    {
        Assert.Equal(new[] { "Maiz", "Omar", "Discord", "Notion" }, Hints.List(new[] { "Maiz", "Omar" }, new[] { "Discord", "maiz", "Notion", "discord" }));
        // Cleaned: spaces and line breaks, and the comma that parts the names in a prompt.
        Assert.Equal(new[] { "Maiz Ali", "Sara", "A B" }, Hints.List(new[] { "  Maiz\n Ali ", "Sara,", "", "  " }, new[] { "A, B" }));
        // A list of odd length: the owner's words are never pushed out by app names.
        var many = Hints.List(new[] { "Maiz" }, Enumerable.Range(0, 5000).Select(i => "App " + i).ToList());
        Assert.Equal("Maiz", many[0]);
        Assert.Equal(Hints.Most, many.Count);
        // A sentence is not a name.
        Assert.Equal(new[] { "Discord" }, Hints.List(new[] { new string('x', 61) }, new[] { "Discord" }));
        Assert.StartsWith("Maiz, Discord", SpeechModels.Prompt(Hints.List(new[] { "Maiz" }, new[] { "Discord" })));
    }

    private static float[] Talk(double seconds, double quiet = 0.5, float level = 0.2f) =>
        Enumerable.Range(0, (int)((seconds + quiet) * AudioMath.SpeechRate)).Select(i => i < seconds * AudioMath.SpeechRate ? level * MathF.Sin(i * 0.1f) : 0f).ToArray();

    [Theory]
    [InlineData("", 1.0, true)]
    [InlineData("Um.", 1.5, true)]
    [InlineData("the", 1.5, true)]
    [InlineData("uh, so", 1.5, true)]
    [InlineData("يعني", 1.5, true)]
    // Too short to be a request, so nothing was missed: a cough, a key press, one "um".
    [InlineData("", 0.1, false)]
    [InlineData("Um.", 0.3, false)]
    // These are answers.
    [InlineData("yes", 1.5, false)]
    [InlineData("No.", 1.5, false)]
    [InlineData("ok", 1.5, false)]
    [InlineData("stop", 1.5, false)]
    [InlineData("نعم", 1.5, false)]
    [InlineData("open the door", 1.5, false)]
    [InlineData("7", 1.5, false)]
    public void LostMeansSpeechWithNoWords(string text, double seconds, bool lost) => Assert.Equal(lost, Hints.Lost(text, Talk(seconds)));

    [Fact]
    public void QuietRoomIsNotLost()
    {
        Assert.False(Hints.Lost("", Talk(0, 3)));
        Assert.False(Hints.Lost("", Talk(3, 0, 0.004f)));
        Assert.False(Hints.Lost("", Array.Empty<float>()));
    }
}
