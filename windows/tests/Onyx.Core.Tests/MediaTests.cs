using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class MediaTests
{
    private static Step.Media Of(Play what, double amount = 0, string on = "", bool loose = false, bool instead = false) => new(what, amount, on, loose, instead);
    private static string Text(Local? l) => l is null ? "AI" : l is Local.Steps s ? string.Join(" | ", s.Items) : l.ToString();
    private static void Said(string words, Step.Media? last, params Step[] steps) => Assert.Equal((words, Text(new Local.Steps(steps))), (words, Text(Media.Match(words, last))));

    [Fact]
    public void EveryFaultOfTheCallIsKnown()
    {
        var skip = Of(Play.Skip, 30);
        Said("Skip like 30 seconds.", null, skip);
        Said("another 30 seconds", skip, skip with { On = "last" });
        Said("Pause, go back a minute.", null, Of(Play.Pause, loose: true), Of(Play.Skip, -60));
        Said("Go to minute seventy.", null, Of(Play.Seek, 4200));
        Said("Get to minute 52", null, Of(Play.Seek, 3120));
        Said("Go to nine thirty-five.", skip, Of(Play.Seek, 575, loose: true));
        Said("go to 1:02:03", skip, Of(Play.Seek, 3723, loose: true));
        Said("go to nine oh five", skip, Of(Play.Seek, 545, loose: true));
        Said("Make the screen big.", null, Of(Play.Full));
        var louder = Of(Play.VolumeBy, Media.Bit);
        Said("Turn up the volume a little bit.", null, louder);
        var video = louder with { On = "video", Loose = true, Instead = true };
        Said("Volume of the video.", louder, video);
        Said("Like 70%.", video, Of(Play.Volume, 70, "last", true));
        Said("Make it thirty-five.", video, Of(Play.Volume, 35, "last", true));
        Said("Put 20%", video, Of(Play.Volume, 20, "last", true));
        Said("Make the video 10% volume", null, Of(Play.Volume, 10, "video"));
        Said("Pause the video on YouTube.", null, Of(Play.Pause, on: "youtube"));
        Said("Now pause it.", skip, Of(Play.Pause, on: "last", loose: true));
        Said("It's not paused.", skip, Of(Play.Pause, on: "last", loose: true));
        Said("Go to Spotify and play some music.", null, new Step.Open("spotify"), Of(Play.Play, on: "spotify"));
        Assert.Equal(Local.One(new Step.Web("youtube", "")), new Router().Match("أوبن يوتيوب", 0));
        Assert.Equal(new Clip.Open(1, ""), Media.Match("Open the first video.", null, () => "youtube"));
        Assert.Equal(new Clip.Open(0, "lo fi cooking"), Media.Match("open the lo-fi cooking video from the recommendations", null, () => "youtube"));
    }

    [Fact]
    public void OrdersInOtherWords()
    {
        foreach (var (words, step) in new[]
        {
            ("pause the video", Of(Play.Pause, on: "video")), ("okay, can you pause the music please", Of(Play.Pause, on: "music")), ("stop the song", Of(Play.Pause, on: "music")), ("pause Spotify", Of(Play.Pause, on: "spotify")),
            ("resume the video", Of(Play.Play, on: "video")), ("play the music", Of(Play.Play, on: "music")), ("continue the movie", Of(Play.Play, on: "video")), ("play", Of(Play.Play, loose: true)),
            ("next song", Of(Play.Next, on: "music")), ("skip this song", Of(Play.Next, on: "music")), ("previous song on Spotify", Of(Play.Previous, on: "spotify")),
            ("skip ahead two minutes", Of(Play.Skip, 120)), ("skip a minute and a half", Of(Play.Skip, 90)), ("go forward 1 minute 20 seconds", Of(Play.Skip, 80)), ("fast forward the video ten seconds", Of(Play.Skip, 10, "video")),
            ("rewind 15 seconds", Of(Play.Skip, -15)), ("go back half a minute", Of(Play.Skip, -30)), ("skip back twenty five seconds", Of(Play.Skip, -25)), ("skip 30 seconds on YouTube", Of(Play.Skip, 30, "youtube")),
            ("go to 1 hour 10 minutes", Of(Play.Seek, 4200)), ("go to one hour ten", Of(Play.Seek, 4200)), ("jump to minute 9 and 35 seconds", Of(Play.Seek, 575)), ("skip to the 12 minute mark", Of(Play.Seek, 720)),
            ("go to 9:35 in the video", Of(Play.Seek, 575, "video")), ("start the video over", Of(Play.Seek, 0, "video")),
            ("volume 35", Of(Play.Volume, 35, "pc")), ("set the volume to fifty percent", Of(Play.Volume, 50, "pc")), ("set the volume of Spotify to 20", Of(Play.Volume, 20, "spotify")), ("Discord volume 40%", Of(Play.Volume, 40, "discord")),
            ("turn the volume of the video down to 15 percent", Of(Play.Volume, 15, "video")), ("volume to the max", Of(Play.Volume, 100, "pc")),
            ("turn up the volume", Of(Play.VolumeBy, 10)), ("volume down", Of(Play.VolumeBy, -10)), ("a little louder", Of(Play.VolumeBy, 5)), ("turn the volume of the video up", Of(Play.VolumeBy, 10, "video")),
            ("turn down the music a lot", Of(Play.VolumeBy, -25, "music")), ("turn up the volume by 20 percent", Of(Play.VolumeBy, 20, "pc")), ("make the video quieter", Of(Play.VolumeBy, -10, "video")),
            ("mute", Of(Play.Mute)), ("mute the video", Of(Play.Mute, on: "video")), ("unmute the sound", Of(Play.Unmute)),
            ("full screen", Of(Play.Full)), ("make the video full screen", Of(Play.Full)), ("make it full screen", Of(Play.Full)), ("exit full screen", Of(Play.Window)), ("make the screen small again", Of(Play.Window)),
        }) Said(words, null, step);
    }

    [Fact]
    public void OrdersInArabic()
    {
        foreach (var (words, step) in new[]
        {
            ("وقف الفيديو", Of(Play.Pause, on: "video")), ("وقف الفيديو على اليوتيوب", Of(Play.Pause, on: "youtube")), ("بوز", Of(Play.Pause, loose: true)), ("شغل الموسيقى", Of(Play.Play, on: "music")), ("كمل الفيديو", Of(Play.Play, on: "video")),
            ("الأغنية اللي بعدها", Of(Play.Next, on: "music")), ("الأغنية السابقة", Of(Play.Previous, on: "music")),
            ("قدم ٣٠ ثانية", Of(Play.Skip, 30)), ("قدم الفيديو ثلاثين ثانية", Of(Play.Skip, 30, "video")), ("رجع دقيقة", Of(Play.Skip, -60)), ("ارجع نص دقيقة", Of(Play.Skip, -30)), ("رجع دقيقتين", Of(Play.Skip, -120)),
            ("روح للدقيقة ٥٢", Of(Play.Seek, 3120)), ("روح على الدقيقة خمسة وثلاثين", Of(Play.Seek, 2100)),
            ("خلي الصوت ٣٥", Of(Play.Volume, 35, "pc")), ("خلي صوت الفيديو عشرين بالمية", Of(Play.Volume, 20, "video")), ("حط صوت سبوتيفاي على 40", Of(Play.Volume, 40, "spotify")),
            ("علي الصوت شوي", Of(Play.VolumeBy, 5)), ("وطي الصوت", Of(Play.VolumeBy, -10)), ("نزل صوت الفيديو", Of(Play.VolumeBy, -10, "video")), ("اكتم الصوت", Of(Play.Mute)),
            ("كبر الشاشة", Of(Play.Full)), ("صغر الشاشة", Of(Play.Window)),
        }) Said(words, null, step);
        Said("وقف الفيديو ورجع دقيقة", null, Of(Play.Pause, on: "video"), Of(Play.Skip, -60));
        Said("كمان ٣٠ ثانية", Of(Play.Skip, -10), Of(Play.Skip, -30, "last"));
        Said("خليه ٣٥", Of(Play.Volume, 50, "video"), Of(Play.Volume, 35, "last", true));
        Said("روح سبوتيفاي وشغل موسيقى", null, new Step.Open("spotify"), Of(Play.Play, on: "spotify"));
        Assert.Equal(new Clip.Find("عمر خيرت"), Media.Match("شغل عمر خيرت على يوتيوب"));
        Assert.Equal(new Clip.Open(1, ""), Media.Match("افتح أول فيديو", null, () => "youtube"));
        Assert.Equal(Local.One(new Step.Web("youtube", "وصفات رز")), Media.Match("ابحث عن وصفات رز", null, () => "youtube"));
    }

    [Fact]
    public void FollowUpsNeedAnOrderBefore()
    {
        foreach (var words in new[] { "more", "a little more", "another 30 seconds", "like 70%", "make it thirty-five", "put 20%", "volume of the video", "less", "turn it up", "خليه ٣٥", "كمان" })
            Assert.Equal((words, "AI"), (words, Text(Media.Match(words))));
        // And one that they fit.
        foreach (var words in new[] { "like 70%", "make it 35", "volume of the video", "turn it up" }) Assert.Equal((words, "AI"), (words, Text(Media.Match(words, Of(Play.Skip, 30)))));
        Assert.Equal("AI", Text(Media.Match("another 30 seconds", Of(Play.Volume, 30, "video"))));
        var down = Of(Play.VolumeBy, -10, "video");
        Said("a little more", down, Of(Play.VolumeBy, -5, "last", true));
        Said("more", down, down with { On = "last", Loose = true });
        Said("a bit louder", down, Of(Play.VolumeBy, 5, "last"));
        Said("still too loud", Of(Play.Volume, 50, "video"), Of(Play.VolumeBy, -10, "last", true));
        // "The volume" alone is the PC's, whatever was before.
        Said("turn up the volume", down, Of(Play.VolumeBy, 10));
        Said("more", Of(Play.Skip, -30), Of(Play.Skip, -30, "last", true));
    }

    [Fact]
    public void WhatIsNoPlainOrderGoesToTheAi()
    {
        foreach (var words in new[]
        {
            "", "stop", "stop it", "wait", "go back", "go forward", "back", "go to page 5", "go to the top", "go to 9:35 on Tuesday", "meet Omar at nine thirty-five", "set a timer for 30 seconds", "wait 30 seconds", "remind me in a minute",
            "set the timer to 5 minutes", "set it to 5 minutes", "don't pause the video", "why did you pause the video", "pause the video when Omar calls", "play the video that Omar sent", "play his latest video", "play something nice", "play it again Sam on the radio",
            "شغل ديسكورد لو سمحت", "شغل سبوتيفاي", "start Spotify", "start YouTube", "سكر سبوتيفاي", "restart Spotify", "make it bigger", "make the text 35", "make the window big", "type 35", "35", "seventy", "volume 350", "the volume of the box is 35", "unmute", "send the video to Omar", "open the video folder", "turn off the computer", "stop the timer",
            "play the first video", "open the first video", "search for cats", "close the video", "delete the video", "play jazz", "play jazz on Netflix", "put 20% more salt", "لا تشغل الفيديو", "ارسل الفيديو لعمر", "وقف", "رجع الملف", "افتح الفيديو",
            "pause the video and send it to Omar", "skip the meeting", "skip lunch", "next", "one more", "back up my files", "sound of music",
        }) Assert.Equal((words, "AI"), (words, Text(Media.Match(words))));
        // "The second" is a number here and a unit there.
        Assert.Equal("AI", Text(Media.Match("go back a second and close the tab")));
    }

    [Fact]
    public void OnlyWordsThatNameAVideoAreLookedUp()
    {
        Assert.Equal(new Clip.Find("lo-fi beats"), Media.Match("Play lo-fi beats on YouTube."));
        Assert.Equal(new Clip.Find("Hotel California"), Media.Match("can you play Hotel California on you tube"));
        foreach (var words in new[] { "play this on YouTube", "play his latest video on YouTube", "play a video on YouTube", "play music on YouTube", "play the first video on YouTube", "play something on YouTube", "play it on YouTube", "play jazz on TikTok", "play cats and open Discord on YouTube, then click it" })
            Assert.Equal((words, false), (words, Media.Match(words, null, () => "youtube") is Clip.Find));
        Assert.Equal(Local.One(new Step.Web("youtube", "cooking rice")), Media.Match("Search for cooking rice", null, () => "youtube"));
        Assert.Equal(Local.One(new Step.Web("reddit", "mechanical keyboards")), Media.Match("look up mechanical keyboards", null, () => "reddit"));
        foreach (var words in new[] { "search for this", "search for his channel", "find it", "search for the last one" }) Assert.Equal((words, "AI"), (words, Text(Media.Match(words, null, () => "youtube"))));
        foreach (var words in new[] { "open this video", "open the video", "open his video", "open the last video", "open the next video", "open the settings", "open Discord" }) Assert.Equal((words, "AI"), (words, Text(Media.Match(words, null, () => "youtube"))));
    }

    [Fact]
    public void TheSiteIsReadFromTheEndOfTheTitle()
    {
        foreach (var (title, site) in new (string, string?)[]
        {
            ("Quiet film - YouTube - Personal - Microsoft​ Edge", "youtube"), ("(3) Quiet film - YouTube - Comet", "youtube"), ("YouTube - Google Chrome", "youtube"), ("Quiet film - YouTube", "youtube"), ("cats - Google Search - Google Chrome", "google"),
            ("Song | YouTube Music - Comet", "youtube music"), ("How YouTube works - Wikipedia - Google Chrome", "wikipedia"), ("YouTube - a history - Notepad - x - y", null), ("Inbox (3) - Gmail - Comet", null), ("", null),
            ("What is YouTube - Omar's blog - Google Chrome", null),
        }) Assert.Equal((title, site), (title, Media.Site(title)));
    }

    // ---- which player ----

    private static readonly Player Film = new("msedge", "Quiet film", true, 100, 600, true), Song = new("spotify", "A song", true, 10, 200, true, true, true);
    private const string Tube = "Quiet film - YouTube - Personal - Microsoft Edge";
    private static Player? Pick(Step.Media m, IReadOnlyList<Player> all, (string, string)? front = null, string? last = null, params (string, string)[] windows) => Media.Choose(m, all, front ?? ("claude", "Claude"), windows, last);

    [Fact]
    public void TheRightPlayerOrNone()
    {
        var both = new[] { Song, Film };
        (string, string) onFilm = ("msedge", Tube), onMail = ("msedge", "Inbox - Gmail - Personal - Microsoft Edge");
        var pause = Of(Play.Pause, loose: true);
        // The one in the owner's window, also when another one plays.
        Assert.Equal(Film, Pick(pause, both, onFilm));
        Assert.Equal(Song, Pick(pause, both, ("spotify", "A song")));
        // Two play, and neither is in front: a doubt.
        Assert.Null(Pick(pause, both));
        // The browser in front shows another page than the film.
        Assert.Null(Pick(pause, both, onMail));
        Assert.Equal(Film, Pick(pause, new[] { Film }, onMail));
        // The kind that was said.
        Assert.Equal(Song, Pick(Of(Play.Pause, on: "music"), both, onFilm));
        Assert.Equal(Film, Pick(Of(Play.Pause, on: "video"), both, ("spotify", "A song")));
        // The name wins over the window.
        Assert.Equal(Song, Pick(Of(Play.Pause, on: "spotify"), both, onFilm));
        Assert.Equal(Film, Pick(Of(Play.Pause, on: "youtube"), both, ("spotify", "A song"), null, onFilm));
        // Something plays in the browser, and nothing shows that it is YouTube.
        Assert.Null(Pick(Of(Play.Pause, on: "youtube"), both, null, null, onMail));
        Assert.Null(Pick(Of(Play.Pause, on: "youtube"), both, null, null, onMail, ("msedge", "Another film - YouTube - Personal - Microsoft Edge")));
        Assert.Null(Pick(Of(Play.Pause, on: "vlc"), both, onFilm));
        Assert.Null(Pick(pause, Array.Empty<Player>(), onFilm));
        // "It" is the one of the last order.
        Assert.Equal(Song, Pick(pause with { On = "last" }, both, onFilm, "spotify"));
        // The wrong one was paused before: now the one that plays.
        Assert.Equal(Film, Pick(pause with { On = "last" }, new[] { Song with { Playing = false }, Film }, null, "spotify"));
    }

    [Fact]
    public void WhatIsPausedIsNotStartedByAPause()
    {
        var still = Film with { Playing = false };
        // It is found, so the engine sees that nothing is left to do.
        Assert.Equal(still, Pick(Of(Play.Pause, on: "video"), new[] { still, Song }));
        Assert.Equal(still, Pick(Of(Play.Pause, loose: true), new[] { still }));
        // The film in front stands still, and the song plays: "pause" is the song.
        Assert.Equal(Song, Pick(Of(Play.Pause, loose: true), new[] { still, Song }, ("msedge", Tube)));
        // To resume, nothing else may play.
        Assert.Null(Pick(Of(Play.Play, loose: true), new[] { still, Song }));
        Assert.Equal(still, Pick(Of(Play.Play, loose: true), new[] { still, Song }, ("msedge", Tube)));
        Assert.Equal(still, Pick(Of(Play.Play, on: "video"), new[] { still, Song }));
        // "Play some music" does not go on with a film.
        Assert.Null(Pick(Of(Play.Play, on: "music"), new[] { still }));
    }

    [Fact]
    public void ALooseTimeNeedsThePlayerInFrontOrTheOneBefore()
    {
        var time = Of(Play.Seek, 575, loose: true);
        Assert.Null(Pick(time, new[] { Film }));
        Assert.Equal(Film, Pick(time, new[] { Film }, ("msedge", Tube)));
        Assert.Equal(Film, Pick(time, new[] { Film }, null, "msedge"));
        Assert.Equal(Film, Pick(time with { Loose = false }, new[] { Film }));
        // No place to go on: Spotify can skip, the film cannot.
        Assert.Equal(Song, Pick(Of(Play.Next), new[] { Film, Song }, ("msedge", Tube)));
    }

    [Fact]
    public void ProgramsHaveOneName()
    {
        foreach (var (id, app) in new[] { ("MSEdge", "msedge"), ("MSEdge.edge123.Default", "msedge"), ("Comet", "comet"), ("Chrome", "chrome"), ("Spotify.exe", "spotify"), ("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "spotify"),
            ("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "microsoft.media.player"), ("308046B0AF4A39CB", "firefox"), ("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", "applemusic"), ("OperaStable", "opera") })
            Assert.Equal((id, app), (id, Media.Program(id)));
        Assert.Equal("msedge", Media.Stem("MsEdge.exe"));
    }

    [Fact]
    public void AnAppointmentIsNoPlaceInAFilm()
    {
        foreach (var words in new[] { "go to ten thirty", "move it to eleven thirty", "take it to 10:30", "move it back 30 minutes", "move it forward an hour", "خليه على ١٠:٣٠", "قدمه ساعة", "رجعه ساعة" })
        {
            Assert.Equal((words, "AI"), (words, Text(Media.Match(words))));
            Assert.NotEqual((words, "AI"), (words, Text(Media.Match(words, Of(Play.Pause)))));
        }
        Said("move the video to 10:30", null, Of(Play.Seek, 630, "video"));
        Said("move it to 10:30 on YouTube", null, Of(Play.Seek, 630, "youtube"));
        Said("pause, go to 10:30", null, Of(Play.Pause, loose: true), Of(Play.Seek, 630, loose: true));
    }

    [Fact]
    public void BesideASoundOnlyWhatIsCalmRuns()
    {
        foreach (var (words, calm) in new[] { ("pause the video", true), ("skip 30 seconds", true), ("go to minute 52", true), ("volume down", true), ("exit full screen", true), ("next song", true),
            ("volume up", false), ("make the video louder", false), ("play the music", false), ("full screen", false), ("pause", false), ("go to nine thirty-five", false), ("unmute the sound", false) })
            Assert.Equal((words, calm), (words, Media.Match(words) is Local.Steps { Items: [Step.Media m] } && m.Calm));
    }

    // ---- pages ----

    private static Target Link(string label) => new("link", label);

    [Fact]
    public void AVideoIsOpenedByItsPlaceOrAllOfItsWords()
    {
        var page = new[] { Link("Home"), Link("Sponsored Fast cars 30 seconds"), Link("Rice in ten minutes 10 minutes, 4 seconds"), Link("Rice in ten minutes 10 minutes, 4 seconds"), Link("Some channel"), Link("Fried rice at home 1 hour, 2 minutes, 3 seconds"), Link("Old cars 59 seconds"), new Target("button", "Rice 3 minutes") };
        int? Find(int n, string words) => Media.Find(new(n, words), page);
        Assert.Equal((2, 5, 6, null), (Find(1, ""), Find(2, ""), Find(3, ""), Find(4, "")));
        Assert.Equal((5, 6, null, null), (Find(0, "fried rice"), Find(0, "the old cars"), Find(0, "rice"), Find(0, "fast cars")));
    }

    [Fact]
    public void AVideoIsKnownInArabicToo()
    {
        var page = new[] { Link("الرئيسية"), Link("قناة قبل 3 ساعات"), Link("إعلان سيارات 30 ثانية"), Link("وصفة الرز 6 ساعات و10 دقائق"), Link("طبخ سريع ساعة ودقيقة"), Link("سيارات قديمة 4 دقائق، و58 ثانية") };
        Assert.Equal((3, 4, 5, null), (Media.Find(new(1, ""), page), Media.Find(new(2, ""), page), Media.Find(new(0, "سيارات قديمة"), page), Media.Find(new(4, ""), page)));
    }

    [Fact]
    public void TheIdOfAVideoIsOnlyAnId()
    {
        Assert.Equal("dQw4w9WgXcQ", Media.FirstId("x{\"adSlotRenderer\":{\"videoId\":\"aaaaaaaaaaa\"}},{\"videoRenderer\":{\"videoId\":\"dQw4w9WgXcQ\",\"t\":1}},{\"videoRenderer\":{\"videoId\":\"bbbbbbbbbbb\""));
        foreach (var bad in new[] { "", "{\"videoRenderer\":{\"videoId\":\"../../evil&x\"", "{\"videoRenderer\":{\"videoId\":\"dQw4w9WgXcQ&a=1\"", "{\"videoRenderer\":{\"videoId\":\"short\"" }) Assert.Null(Media.FirstId(bad));
    }
}
