using Onyx.Core;
using Xunit;

public class GuessTests
{
    private static readonly string[] Apps =
    {
        "Discord", "Steam", "Word", "Notepad", "Spotify", "Google Chrome", "Visual Studio", "Visual Studio Code", "Find", "Find My Device", "Microsoft Edge", "ديسكورد",
    };

    [Theory]
    [InlineData("Open Discord and", "discord")]
    [InlineData("Onyx, open Discord and tell Maiz", null)]   // the engine takes the name off first
    [InlineData("Please open Discord and tell Maiz", "discord")]
    [InlineData("Can you open Discord and tell Maiz", "discord")]
    [InlineData("Open the Discord app, then tell", "discord")]
    [InlineData("Open Discord, tell Maiz", "discord")]
    [InlineData("Open Spotify and play some music", "spotify")]
    [InlineData("Open Microsoft Edge. Then search", "microsoft edge")]
    [InlineData("Open Discord settings and", "discord settings")]   // no app, so the engine does not find it
    [InlineData("افتح ديسكورد وارسل رسالة", "ديسكورد")]
    [InlineData("افتح Discord ثم اكتب", "discord")]
    public void An_app_opens_once_more_words_follow_its_name(string words, string? app) => Assert.Equal(app, Guess.App(words, Apps));

    [Theory]
    [InlineData("Open Discord")]                              // the name may go on
    [InlineData("Open Discord.")]                             // a full stop in the middle of a sentence is a guess
    [InlineData("Open Discord an")]
    [InlineData("Open Steam, VR and")]                        // a comma in the middle of a sentence is a guess, too
    [InlineData("Open Notepad, in Word")]
    [InlineData("Open Word search and")]
    [InlineData("Don't open Discord and")]
    [InlineData("Do not open Steam, open Discord and")]
    [InlineData("Should I open Discord and")]
    [InlineData("I opened Discord and")]
    [InlineData("Maiz said open Discord and")]
    [InlineData("Open Discord? And then")]
    [InlineData("Open Discord, no")]
    [InlineData("Open Discord, no, open Steam")]
    [InlineData("Open Discord and, no, Steam")]
    [InlineData("Open Discord, actually open Steam")]
    [InlineData("Open Discord, open Steam instead")]
    [InlineData("Open Notepad, I mean, open Word")]
    [InlineData("افتح ديسكورد، لا، ستيم")]
    [InlineData("شغل ديسكورد وارسل")]                         // may mean play
    [InlineData("Open YouTube and search")]                   // a page, in whatever browser
    [InlineData("Close Discord and")]
    [InlineData("Open Discord and forget it")]
    [InlineData("Open Discord and scratch that")]
    [InlineData("Open Discord and nothing")]
    [InlineData("Open Discord and later tell Maiz")]
    [InlineData("افتح ديسكورد و خلاص")]
    [InlineData("افتح ديسكورد وبعدين بلاش")]
    [InlineData("افتح ديسكورد ثم انسى")]
    [InlineData("افتح ديسكورد ثم كنسل")]
    [InlineData("افتح ديسكورد ثم مش دلوقتي")]
    [InlineData("لا تفتح ديسكورد وارسل")]
    [InlineData("ما أبغى تفتح ديسكورد وارسل")]
    [InlineData("No wait, open Discord and tell")]                // the words before the name may take back what was said so far
    public void Nothing_opens_on_anything_less(string words) => Assert.Null(Guess.App(words, Apps));

    [Theory]
    [InlineData("Open Visual Studio and", null)]              // "and" may be the start of a word
    [InlineData("Open Visual Studio, co", null)]
    [InlineData("Open Visual Studio and open", "visual studio")]
    [InlineData("Open Visual Studio Code and", "visual studio code")]
    [InlineData("Open Find and", null)]
    [InlineData("Open Find and then", "find")]
    public void A_name_that_begins_a_longer_one_waits_for_a_whole_word_that_is_not_in_it(string words, string? app) => Assert.Equal(app, Guess.App(words, Apps));

    [Fact]
    public void Only_the_same_words_are_the_same()
    {
        Assert.True(Guess.Same("Tell Maiz I am late.", "Tell Maiz I am late."));
        Assert.True(Guess.Same("افتح الإعدادات", "افتح الاعدادات"));
        Assert.False(Guess.Same("Tell Maiz I am late.", "Tell Maiz I am late, sorry."));
        // A comma can change who is spoken to.
        Assert.False(Guess.Same("Tell Maiz, Omar is late", "Tell Maiz Omar is late"));
        Assert.False(Guess.Same("Send it", "Don't send it"));
    }
}
