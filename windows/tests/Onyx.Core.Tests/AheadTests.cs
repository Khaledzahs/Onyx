using Onyx.Core;
using Xunit;

/// <summary>What may run before the owner's last word: a closed list, and nothing of the line that speed does not cross.</summary>
public class AheadTests
{
    private static readonly Safety.Goal Notepad = new("Notepad", "exe", "notepad.exe"), Chrome = new("Google Chrome", "window", "chrome.exe", "News - Google Chrome");
    private static readonly Target Page = new("document", "News"), Box = new("textarea", "Text editor");

    private static bool Ahead(string line, Safety.Goal? to = null, Target? target = null, Target? focus = null, string exe = "notepad.exe", string title = "Untitled - Notepad",
        string heard = "open Notepad and write hello", bool his = true) =>
        Safety.Ahead(Step.Parse(line) ?? throw new ArgumentException(line), target, focus, exe, title, heard, to, his);

    [Fact]
    public void An_ordinary_app_a_window_a_search_with_his_words_and_a_scroll_over_a_page_may_start()
    {
        Assert.True(Ahead("open Notepad", Notepad));
        Assert.True(Ahead("open Word", new("Word", "lnk", "Word.lnk")));
        Assert.True(Ahead("open Photos", new("Photos", "store", "Microsoft.Windows.Photos_8wekyb3d8bbwe!App")));
        Assert.True(Ahead("window 2", Chrome, heard: "switch to Chrome and scroll down"));
        Assert.True(Ahead("back 12", Chrome, heard: "go back to the news and read it"));
        Assert.True(Ahead("web google \"flights to Cairo\"", heard: "search Google for flights to Cairo and"));
        Assert.True(Ahead("web youtube", heard: "go to YouTube and"));
        Assert.True(Ahead("scroll down 9", target: Page, heard: "scroll down and read"));
        Assert.True(Ahead("open Notepad", Notepad, focus: Box));
    }

    [Theory]
    // Everything that is not on the list: it types, presses, clicks, sends, deletes, speaks, shows, plays, keeps or spends.
    [InlineData("key return")]
    [InlineData("key pagedown")]
    [InlineData("key ctrl+tab")]
    [InlineData("key delete")]
    [InlineData("key playpause")]
    [InlineData("click 2 \"Send\"")]
    [InlineData("click 1 \"Search\"")]
    [InlineData("type 2 \"I am late\"")]
    [InlineData("type \"flights\"")]
    [InlineData("say \"Sent.\"")]
    [InlineData("ask \"Which one?\"")]
    [InlineData("snap left")]
    [InlineData("notifications")]
    [InlineData("note \"Maiz is late\"")]
    [InlineData("rule \"always answer in Arabic\"")]
    [InlineData("unrule 1")]
    [InlineData("mega \"build a site\"")]
    [InlineData("talk \"hello\"")]
    [InlineData("picture photo wide \"a cat\"")]
    [InlineData("scroll down end")]
    public void Nothing_else_runs_before_the_last_word(string line) =>
        Assert.False(Ahead(line, Notepad, target: new Target("search", "Search"), heard: line));

    [Fact]
    public void No_step_at_all_parses_into_the_list_but_the_five()
    {
        // Every kind of step that the AI can write, by its record: only these five may ever be answered with yes.
        var kinds = typeof(Step).GetNestedTypes().Where(t => typeof(Step).IsAssignableFrom(t) && !t.IsAbstract).Select(t => t.Name).ToList();
        Assert.Contains("Key", kinds); Assert.Contains("Type", kinds); Assert.Contains("Click", kinds);
        var list = new[] { "Open", "Window", "Back", "Web", "Scroll" };
        foreach (var kind in typeof(Step).GetNestedTypes().Where(t => typeof(Step).IsAssignableFrom(t) && !t.IsAbstract && !list.Contains(t.Name)))
        {
            var made = (Step)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
            Assert.False(Safety.Ahead(made, Page, null, "notepad.exe", "", "open Notepad and", Notepad, true), kind.Name);
        }
    }

    [Theory]
    // Code, passwords, the camera, a recorder, the dialer, a meeting, remote control, a game, an installer, a link, a file and a folder.
    [InlineData("Windows Terminal", "apps", "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App")]
    [InlineData("PowerShell", "exe", "powershell.exe")]
    [InlineData("Visual Studio Code", "lnk", "Code.exe")]
    [InlineData("Bitwarden", "exe", "Bitwarden.exe")]
    [InlineData("Camera", "store", "Microsoft.WindowsCamera_8wekyb3d8bbwe!App")]
    [InlineData("Sound Recorder", "store", "Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe!App")]
    [InlineData("OBS Studio", "lnk", "obs64.exe")]
    [InlineData("Snipping Tool", "store", "Microsoft.ScreenSketch_8wekyb3d8bbwe!App")]
    [InlineData("Phone Link", "store", "Microsoft.YourPhone_8wekyb3d8bbwe!App")]
    [InlineData("Zoom", "lnk", "Zoom.exe")]
    [InlineData("Microsoft Teams", "store", "MSTeams_8wekyb3d8bbwe!MSTeams")]
    [InlineData("AnyDesk", "lnk", "AnyDesk.exe")]
    [InlineData("TeamViewer", "lnk", "TeamViewer.exe")]
    [InlineData("Remote Desktop Connection", "lnk", "mstsc.exe")]
    [InlineData("Quick Assist", "store", "MicrosoftCorporationII.QuickAssist_8wekyb3d8bbwe!App")]
    [InlineData("Steam", "lnk", "steam.exe")]
    [InlineData("Epic Games Launcher", "lnk", "EpicGamesLauncher.exe")]
    [InlineData("Xbox", "store", "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App")]
    [InlineData("Uninstall Paint.NET", "lnk", "unins000.exe")]
    [InlineData("Setup", "exe", "setup.exe")]
    [InlineData("Installer", "lnk", "msiexec.exe")]
    [InlineData("Taiba site", "url", "taiba.url")]
    [InlineData("Report", "lnk", "report.pdf")]
    [InlineData("Read me", "lnk", "readme.txt")]
    [InlineData("Downloads", "folder", "")]
    public void No_such_app_opens_on_a_guess(string name, string kind, string exe) =>
        Assert.False(Ahead("open " + name, new(name, kind, exe), heard: $"open {name} and"), name);

    [Fact]
    public void A_window_of_a_call_of_code_or_of_passwords_does_not_come_up_on_a_guess()
    {
        Assert.False(Ahead("window 2", new("Zoom", "window", "Zoom.exe", "Zoom Meeting"), heard: "switch to Zoom and"));
        Assert.False(Ahead("window 2", new("Google Chrome", "window", "chrome.exe", "Meet - abc-defg-hij - Google Chrome"), heard: "switch to Chrome and"));
        Assert.False(Ahead("window 2", new("Discord", "window", "Discord.exe", "Voice call with Maiz - Discord"), heard: "switch to Discord and"));
        Assert.False(Ahead("back 3", new("Windows Terminal", "window", "WindowsTerminal.exe", "pwsh"), heard: "go back to the terminal and"));
        Assert.False(Ahead("window 2", new("Bitwarden", "window", "Bitwarden.exe", "Vault"), heard: "switch to Bitwarden and"));
        Assert.False(Ahead("window 2", null, heard: "switch to Chrome and"));
    }

    [Theory]
    // Not his words for sure, a question, and words that turn at the end. A call or a sound near no longer counts: the owner asked for that on 26 Dec.
    [InlineData("open Notepad and write hello", false)]
    [InlineData("should I open Notepad and write?", true)]
    [InlineData("open Notepad and no wait", true)]
    [InlineData("don't open Notepad and", true)]
    [InlineData("open Notepad, forget it", true)]
    [InlineData("open Notepad, scratch that", true)]
    [InlineData("open Notepad and, never mind", true)]
    [InlineData("open Notepad, nothing", true)]
    [InlineData("open Notepad later", true)]
    [InlineData("افتح Notepad لا خلاص", true)]
    [InlineData("لا تفتح Notepad", true)]
    [InlineData("ما أبغى تفتح Notepad", true)]
    [InlineData("افتح Notepad بلاش", true)]
    [InlineData("افتح Notepad مش دلوقتي", true)]
    [InlineData("افتح Notepad انسى", true)]
    [InlineData("افتح Notepad لأ", true)]
    [InlineData("افتح Notepad كنسل", true)]
    public void Not_on_words_that_may_not_be_his_or_take_it_back(string heard, bool his) =>
        Assert.False(Ahead("open Notepad", Notepad, heard: heard, his: his), heard);

    [Fact]
    public void Not_while_the_keyboard_is_in_a_message_a_password_or_a_command()
    {
        Assert.False(Ahead("open Notepad", Notepad, focus: new Target("textarea", "Message @Maiz"), exe: "Discord.exe", title: "Discord"));
        Assert.False(Ahead("open Notepad", Notepad, focus: new Target("password", "Password"), exe: "chrome.exe", title: "Sign in"));
        Assert.False(Ahead("open Notepad", Notepad, focus: new Target("textarea", "Terminal input"), exe: "WindowsTerminal.exe", title: "pwsh"));
    }

    [Fact]
    public void A_search_only_on_a_fixed_site_and_only_with_words_that_he_said()
    {
        Assert.False(Ahead("web example.com", heard: "go to example.com and"));
        Assert.False(Ahead("web google \"flights to Cairo 4421 9981 code\"", heard: "search Google for flights to Cairo and"));
        Assert.False(Ahead("web google \"cheap hotels\"", heard: "search Google for flights and"));
    }

    [Theory]
    // A wheel over these changes a value, a choice or a tab.
    [InlineData("slider")]
    [InlineData("spinbutton")]
    [InlineData("combobox")]
    [InlineData("listbox")]
    [InlineData("tab")]
    [InlineData("field")]
    [InlineData("textarea")]
    public void No_scroll_over_a_value(string role) => Assert.False(Ahead("scroll down 9", target: new Target(role, "Volume"), heard: "scroll down and"));

    [Fact]
    public void No_scroll_when_nobody_knows_what_is_under_the_pointer() => Assert.False(Ahead("scroll down 9", heard: "scroll down and"));
}
