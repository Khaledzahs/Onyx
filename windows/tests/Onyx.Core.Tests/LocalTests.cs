using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

/// <summary>
/// What runs without the AI, sentence by sentence, as Engine.Known asks for it. "AI": the grammar leaves it to the AI. A sentence acted on
/// wrongly is worse than one that takes a turn of the AI, so <see cref="Never"/> counts more than <see cref="Said"/>.
/// </summary>
public class LocalTests
{
    /// <summary>The apps of this PC. The last three are also places inside other apps.</summary>
    private static readonly HashSet<string> Apps = new() { "chrome", "whatsapp", "notepad", "calculator", "notes", "word", "settings", "home", "desktop" };
    private static bool Installed(string app) => Apps.Contains(app.ToLowerInvariant());

    private static string Answer(string said) =>
        (WindowTalk.Match(said) ?? MouseTalk.Match(said, Installed) ?? new Router().Match(said, 100) ?? Router.Alone(said, Installed)) is var hit
        // As Engine.Work: no such app, so the AI gets it.
        && hit is Local.Steps { Exact: true, Items: [Step.Open o] } && !Installed(o.Name) ? "AI" : Tell(hit);

    private static string Tell(Local? hit) => hit switch
    {
        null => "AI",
        Local.Steps s => string.Join(", ", s.Items.Select(One)) + (s.Exact ? " exactly" : ""),
        Local.ClickLabel c => "label " + c.Label,
        Local.ClickPointer { Count: 1, Right: false } => "click",
        Local.ClickPointer p => p.Right ? "right click" : "double click",
        Local.Now n => n.Date ? "the date" : "the time",
        _ => hit.GetType().Name.ToLowerInvariant(),
    };

    private static string One(Step step) => step switch
    {
        Step.Key k => "key " + string.Join("+", k.Keys),
        Step.Scroll s => $"scroll {s.Lines}",
        Step.Glide g => (g.Down ? "glide down" : "glide up") + (g.ToEnd ? " to the end" : ""),
        Step.Open o => "open " + o.Name,
        Step.Web w => $"web {w.Site} {w.Query}".TrimEnd(),
        Step.Snap s => "snap " + s.Where,
        Step.Type t => "type " + t.Text,
        _ => step.GetType().Name.ToLowerInvariant(),
    };

    private static void Holds(string table)
    {
        var wrong = table.Split('\n').Select(l => l.Trim().Split(" = ")).Where(r => r.Length == 2 && Answer(r[0]) != r[1]).Select(r => $"{r[0]} = {Answer(r[0])}, not {r[1]}").ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void EverySentenceGivesItsStep() => Holds(Said);

    [Fact]
    public void TheseAreForTheAi() => Holds(Never);

    [Fact]
    public void ScrollFurtherGoesOnWhereItWent()
    {
        var router = new Router();
        Assert.Null(router.Match("scroll further", 0));
        router.Match("scroll up a bit", 0);
        Assert.Equal(new Step.Scroll(-4), Assert.IsType<Local.Steps>(router.Match("scroll further", 5)).Items.Single());
        Assert.Null(router.Match("scroll further", 60));
    }

    /// <summary>What a film, a call or somebody in the room says as well. <see cref="Router.Match"/> also counts before the pause, between two steps and with sound near.</summary>
    [Fact]
    public void TheseAreOnlyForAWholeSentenceInAQuietRoom()
    {
        var quick = new Quick { Apps = new[] { "Chrome" } };
        foreach (var said in new[] { "close the window", "close this window", "go back to Chrome", "back to Chrome", "what time is it", "what's the date" })
        {
            Assert.Null(new Router().Match(said, 0));
            Assert.False(quick.Is(said, 0), said);
        }
        foreach (var said in new[] { "show the desktop", "go back now" }) Assert.False(quick.Is(said, 0), said);
    }

    /// <summary>Ways to say simple things, and what they give.</summary>
    private const string Said = """
        open Chrome = open Chrome
        open WhatsApp = open WhatsApp
        can you open Chrome = open Chrome
        open the calculator = open calculator
        bring up WhatsApp = AI
        show me WhatsApp = AI
        pull up Spotify = AI
        launch Notepad = open Notepad
        start Notepad = open Notepad exactly
        open Notepad please = open Notepad
        I want to open Chrome = AI
        let's open Chrome = AI
        open File Explorer = open File Explorer
        open my downloads = open downloads
        open settings = open settings
        open the downloads folder = open downloads folder
        افتح كروم = open كروم
        افتح الواتساب = open الواتساب
        شغل سبوتيفاي = web spotify
        افتح لي كروم = open كروم
        switch to Chrome = open Chrome exactly
        go to Chrome = open Chrome exactly
        go to WhatsApp = open WhatsApp exactly
        switch to the other window = AI
        switch windows = AI
        alt tab = AI
        go back to the last window = AI
        go back to the previous app = AI
        show Chrome = AI
        take me to WhatsApp = AI
        روح على كروم = AI
        ارجع للواتساب = AI
        ارجع على كروم = AI
        close this = AI
        close it = AI
        close Chrome = AI
        close WhatsApp = AI
        close this app = AI
        quit Chrome = AI
        exit this = AI
        close this tab = key ctrl+w
        close the tab = key ctrl+w
        close tab = key ctrl+w
        سكر النافذة = AI
        سكر هذا = AI
        اقفل كروم = AI
        سكر التاب = AI
        minimize = snap minimize
        minimize this = snap minimize
        minimize this window = snap minimize
        minimize it = snap minimize
        minimize Chrome = AI
        hide this window = snap minimize
        maximize = snap full
        maximize this = snap full
        make it full screen = AI
        full screen = AI
        make this bigger = AI
        snap left = snap left
        snap this to the left = snap left
        put this on the left = AI
        put this on the left half = snap left
        move this to the right = AI
        put it on the right side = AI
        put this window on the other screen = snap next
        move it to the other monitor = snap next
        minimize everything = AI
        minimize all windows = AI
        restore the window = AI
        bring it back = AI
        صغر النافذة = snap minimize
        كبر النافذة = snap full
        صغرها = AI
        حطها على اليمين = AI
        scroll down = scroll 12
        scroll up = scroll -12
        scroll down a bit = scroll 4
        scroll down a little = scroll 4
        scroll down more = scroll 12
        scroll down a lot = scroll 40
        scroll down please = scroll 12
        scroll = AI
        scroll further = AI
        go down = AI
        go down a bit = AI
        go up = AI
        scroll to the bottom = glide down to the end
        scroll to the top = glide up to the end
        go to the top = glide up to the end
        keep scrolling = glide down
        page down = key pagedown
        next page = AI
        more = AI
        down = AI
        a bit more = AI
        scroll down in this chat = AI
        انزل = AI
        انزل تحت = AI
        اطلع فوق = AI
        مرر لتحت = AI
        سكرول تحت = AI
        انزل شوي = AI
        اطلع = AI
        pause = AI
        play = AI
        pause the music = key playpause
        play the music = AI
        resume = AI
        stop the music = key playpause
        pause the video = key playpause
        play the video = AI
        next song = key nexttrack
        skip = AI
        skip this = AI
        next = AI
        previous song = key previoustrack
        go back a song = AI
        pause it = AI
        وقف الأغنية = key playpause
        شغل الأغنية = AI
        الأغنية الجاية = key nexttrack
        كمل = AI
        volume up = key volumeup
        volume down = key volumedown
        turn it up = AI
        turn it down = AI
        turn the volume up = key volumeup
        louder = key volumeup
        quieter = key volumedown
        mute = key volumemute
        unmute = AI
        turn up the volume a bit = AI
        make it louder = AI
        set the volume to 50 = AI
        volume 30 percent = AI
        turn the sound off = AI
        علي الصوت = key volumeup
        وطي الصوت = key volumedown
        اكتم الصوت = key volumemute
        نزل الصوت شوي = key volumedown
        press enter = key return
        hit enter = label enter
        enter = AI
        press escape = key escape
        escape = AI
        press tab = key tab
        copy = key ctrl+c
        paste = key ctrl+v
        undo = key ctrl+z
        redo = key ctrl+y
        select all = key ctrl+a
        save = key ctrl+s
        press control f = key ctrl+f
        press ctrl+f = key ctrl+f
        new tab = key ctrl+t
        next tab = key ctrl+tab
        previous tab = key ctrl+shift+tab
        refresh = key f5
        go back = key alt+left
        go forward = key alt+right
        zoom in = key ctrl+=
        zoom out = key ctrl+-
        press delete = key delete
        press backspace = key delete
        press space = key space
        press the down arrow = label the down arrow
        reopen the tab = AI
        reopen closed tab = AI
        find on page = AI
        اضغط انتر = AI
        انتر = AI
        ارجع = AI
        تراجع = key ctrl+z
        انسخ = key ctrl+c
        الصق = key ctrl+v
        حدث الصفحة = AI
        تاب جديد = AI
        open notifications = notifications
        show notifications = notifications
        show me my notifications = notifications
        open the notification center = notifications
        check notifications = AI
        what are my notifications = AI
        close notifications = AI
        افتح الاشعارات = open الاشعارات
        وريني الاشعارات = AI
        click Send = label Send
        click on Send = label Send
        click the send button = label the send button
        press OK = label OK
        click OK = label OK
        click cancel = label cancel
        click on the first one = label the first one
        click the first result = label the first result
        click on Settings = label Settings
        tap Next = label Next
        hit Next = label Next
        click it = click
        click = click
        click here = click
        double click = double click
        right click = right click
        select the first one = label the first one
        choose Dark = label Dark
        open the first chat = open first chat
        open the first one = open first one
        open Ahmed's chat = open Ahmed's chat
        click on the search bar = label the search bar
        click search = label search
        اضغط موافق = AI
        اضغط على ارسال = AI
        انقر هنا = AI
        اضغط هنا = AI
        كليك = AI
        open YouTube = web youtube
        go to YouTube = web youtube
        open youtube.com = web youtube
        search for cats on YouTube = web youtube cats
        search YouTube for cats = web youtube cats
        google cats = web google cats
        google the weather in Riyadh = web google the weather in Riyadh
        search for cats = AI
        search cats = AI
        look up cats = AI
        search Google for cats = web google cats
        open Gmail = web gmail
        open my email = open email
        go to github.com = web github
        open a new tab and go to YouTube = AI
        search for cats on Google = web google cats
        افتح يوتيوب = web youtube
        ابحث عن قطط في يوتيوب = AI
        ابحث عن قطط = AI
        روح على يوتيوب = AI
        الساعة كم = AI
        كم الساعة = AI
        ايش التاريخ اليوم = AI
        اليوم ايش = AI
        open up Chrome = open Chrome exactly
        open Chrome for me = open Chrome exactly
        open up the calculator for me = open calculator exactly
        open Notepad real quick = open Notepad exactly
        open YouTube for me = web youtube
        go back to Chrome = open Chrome exactly
        switch back to WhatsApp = open WhatsApp exactly
        back to WhatsApp = open WhatsApp exactly
        go back to the Notes app now = open Notes exactly
        close this window = key alt+f4
        close this window for me = key alt+f4
        close the window = key alt+f4
        close the tab for me = key ctrl+w
        show the desktop = key win+d
        minimize this window for me = snap minimize
        minimize this window right now = snap minimize
        snap this to the left real quick = snap left
        go back now = key alt+left
        scroll further down = scroll 12
        scroll down further = scroll 12
        scroll further up = scroll -12
        scroll back up = scroll -12
        scroll down the page = scroll 12
        scroll up the page = scroll -12
        scroll down a little bit more = scroll 4
        scroll down now = scroll 12
        scroll down for me real quick = scroll 12
        lower the volume = key volumedown
        raise the volume = key volumeup
        raise the volume now = key volumeup
        what time is it = the time
        what time is it now = the time
        what time is it right now = the time
        what's the time = the time
        what is the time = the time
        what's the date = the date
        what is the date today = the date
        what's the date today = the date
        what's today's date = the date
        what day is it = the date
        what day is it today = the date
        """;

    /// <summary>Must stay with the AI, but for a few that are the owner's own hand: "minimize", "press enter", "click send".</summary>
    private const string Never = """
        close it = AI
        pause = AI
        play = AI
        next = AI
        more = AI
        scroll down to the pricing section = AI
        scroll down and click buy = AI
        what time is the meeting = AI
        what time is it in Tokyo = AI
        what day is the appointment = AI
        search for my last order on Amazon = AI
        open the first one and send it = AI
        minimize = snap minimize
        go down to the comments = AI
        turn it up = AI
        unmute = AI
        close everything = AI
        go back to what you were doing = AI
        open it = AI
        show me the invoice = AI
        skip = AI
        enter = AI
        down = AI
        click the first one = label the first one
        open Chrome and go to my email = AI
        switch to the chat with Sara = AI
        play something = AI
        volume = AI
        close this and delete it = AI
        what time did he call = AI
        press delete = key delete
        delete this = AI
        click pay now = label pay now
        click send = label send
        press enter = key return
        restart = AI
        shut down = AI
        tell Sara I'm running late = AI
        delete this file = AI
        shut down the computer = AI
        what is the capital of Peru = AI
        open Discord and tell Omar I'm late = AI
        type hello world = type hello world
        buy it = AI
        yeah I told him that yesterday = AI
        the volume on this TV is broken, he said = AI
        save it and send it to Maiz = AI
        امسح الملف = AI
        قول لأحمد إني بتأخر = AI
        شنو أخبار الطقس اليوم = AI
        طف الكمبيوتر = AI
        هو قال الصوت مو زين = AI
        search for Ahmed Ali = AI
        search for Sara = AI
        show me WhatsApp = AI
        pull up Spotify = AI
        bring up WhatsApp = AI
        close this app = AI
        go up = AI
        go down = AI
        go down a bit = AI
        down a bit = AI
        what's the date on this = AI
        how much is it = AI
        scroll back = AI
        scroll further than that = AI
        scroll down the list = AI
        scroll down the page until you see pricing = AI
        scroll down the page and click buy = AI
        scroll back up to the title = AI
        scroll back to where I was = AI
        scroll further = AI
        click Buy now = label Buy now
        press Pay now = label Pay now
        tap Order now = label Order now
        type I am here now = type I am here now
        type this is for me = AI
        type hello for me = AI
        google restaurants open now = web google restaurants open now
        search YouTube for songs for me = web youtube songs for me
        search YouTube for now = web youtube now
        open GeForce Now = open GeForce Now
        open the file for me = AI
        open it for me = AI
        open this for me = AI
        open settings for me = AI
        open Chrome for my son = AI
        open Chrome for me and go to my email = AI
        open up = open up
        open up to me = AI
        open up the first one and read it = AI
        save this for me = AI
        save it for me = AI
        save it for now = AI
        delete this for me = AI
        send it for me = AI
        send it now = AI
        back now = AI
        I'm back now = AI
        not now = AI
        now = AI
        for me = AI
        do it for me = AI
        play it for me = AI
        copy the first line for me = AI
        pause the music for now = AI
        snap it right now = AI
        move this window to the right now = AI
        minimize this for now = AI
        click it now or later = label it now or later
        close this window and open Chrome = AI
        close this window for good = AI
        close all windows = AI
        close all the windows = AI
        close the other window = AI
        close window two = AI
        close the windows = AI
        close these windows = AI
        don't close this window = AI
        should I close this window = AI
        did you close the window = AI
        can you close the window in the kitchen = AI
        close the window on the left = AI
        close this program = AI
        close this = AI
        close that = AI
        close everything now = AI
        show the desktop folder = AI
        show the desktop icons = AI
        show me the desktop version = AI
        show me the desktop = AI
        show my desktop to Sara = AI
        raise the volume to 50 = AI
        raise the volume on the TV = AI
        lower the volume of Spotify = AI
        lower the volume a lot = AI
        lower your voice = AI
        raise it = AI
        lower it = AI
        what time is it there = AI
        what time is it in London now = AI
        what time is it now in Tokyo = AI
        what time is it for them = AI
        what time is lunch = AI
        what's the time difference = AI
        what's the time in Dubai = AI
        what's the date of the appointment = AI
        what is the date on this invoice = AI
        what's the date today in Japan = AI
        what's the date tomorrow = AI
        what day is it tomorrow = AI
        what day is it on the calendar = AI
        what day is it due = AI
        do you know what time it is = AI
        back to work = AI
        back to you = AI
        back to Maiz = AI
        back to the invoice = AI
        back to home = AI
        go back to settings = AI
        go back to the desktop = AI
        go back to sleep = AI
        go back to it = AI
        go back to that = AI
        go back to the last chat = AI
        go back to the chat with Sara = AI
        go back to Chrome and close it = AI
        go back to Chrome or Edge = AI
        go back two pages = AI
        switch back = AI
        switch back to the other one = AI
        let's go back to Chrome = AI
        get back to Maiz = AI
        get back to Chrome = AI
        welcome back to Chrome = AI
        """;
}
