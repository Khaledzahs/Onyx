using System.Globalization;
using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

public class SeesTests
{
    private static string[] Near(string request, string[] names, params string[] labels) => Sees.Near(request, names, labels).ToArray();
    private static string Mark(string word, string name) => $"Heard \"{word}\"; close to the name \"{name}\"";

    [Theory]
    [InlineData("maze", "Maiz")]
    [InlineData("mays", "Maiz")]
    [InlineData("maize", "Maiz")]
    [InlineData("kalid", "Khaled")]
    [InlineData("called", "Khaled")]
    [InlineData("omer", "Omar")]
    [InlineData("sarah", "Sara")]
    [InlineData("muhammad", "Mohammed")]
    [InlineData("fatma", "Fatima")]
    [InlineData("yusuf", "Yousef")]
    [InlineData("hussain", "Hussein")]
    [InlineData("discard", "Discord")]
    [InlineData("ميز", "Maiz")]
    public void AMisheardNameIsMarked(string heard, string name) => Assert.Equal(new[] { Mark(heard, name) }, Near($"tell {heard} I will be late", new[] { name }));

    [Theory]
    // Heard right, also when the list spells it with other capitals or another alef.
    [InlineData("tell maiz about the maze", "Maiz")]
    [InlineData("قل لاحمد احمد", "أحمد")]
    // Another word, or another person.
    [InlineData("make more music and move the mouse", "Maiz")]
    [InlineData("sure, sorry sir", "Sara")]
    [InlineData("tell hassan to come", "Hussein")]
    [InlineData("i have been there, the same one, some time", "Ben Sam Zoom")]
    [InlineData("close all of it", "Ali Al")]
    public void OtherWordsAreNot(string request, string names) => Assert.Empty(Near(request, names.Split(' ')));

    [Fact]
    public void OnlyOneNameMayBeClose()
    {
        Assert.Equal(new[] { Mark("kalid", "Khaled") }, Near("message kalid", new[] { "Khaled", "Maiz", "khaled" }));
        // Two are a doubt, and the AI hears that: it asks, and nobody is picked.
        Assert.Equal(new[] { "Heard \"kalid\"; may be \"Khaled\" or \"Khalid\"" }, Near("message kalid", new[] { "Khaled", "Khalid" }));
        // One on the list and one on screen are a doubt too.
        Assert.Equal(new[] { "Heard \"kalid\"; may be \"Khaled\" or \"Khalid\"" }, Near("message kalid", new[] { "Khaled" }, "Khalid see you"));
        // Words that end like only one of them are no sign: nobody knows what speech did to the end.
        Assert.Equal(new[] { "Heard \"torvenkuh\"; may be \"Torvenko\" or \"Torvenka\"" }, Near("message torvenkuh", new[] { "Torvenko", "Torvenka" }));
        Assert.Equal(new[] { "Heard \"torvenkuh\"; may be \"Torvenko\" or \"Torvenka\"" }, Near("message torvenkuh", new[] { "Torvenko" }, "Torvenka see you"));
        Assert.Equal(new[] { "Heard \"tor venco\"; close to the name \"Torvenko\"" }, Near("message tor venco", new[] { "Torvenko" }));
        Assert.Equal(new[] { Mark("maze", "Maiz"), Mark("omer", "Omar") }, Near("tell maze and omer, not maze", new[] { "Maiz Ahmed", "Omar" }));
    }

    [Theory]
    [InlineData("tell Khalid I will be late", "Khaled Khalid")]
    [InlineData("tell khaled I will be late", "Khaled Khalid")]
    [InlineData("message Sarah", "Sara Sarah")]
    [InlineData("message Omer", "Omar Omer")]
    [InlineData("message Mohamed", "Mohammed Mohamed")]
    [InlineData("message Dana", "Dana Donna")]
    [InlineData("tell Khalid that kalid is late", "Khaled Khalid")]
    [InlineData("reply to Khalid", "Khaled", "@Khalid - Discord")]
    [InlineData("message Khalid", "Khaled", "Khalid see you at seven 12:30")]
    [InlineData("play Maze Runner", "Maiz", "Maze Runner - Netflix")]
    public void AListedNameWasHeardRight(string request, string names, params string[] labels) => Assert.Empty(Near(request, names.Split(' '), labels));

    [Fact]
    public void OtherWordsAreStillMarkedBesideANameHeardRight()
    {
        Assert.Equal(new[] { Mark("maze", "Maiz") }, Near("tell Khalid that maze is late", new[] { "Khaled", "Khalid", "Maiz" }));
        // One name spelled with two alefs is one person.
        Assert.Equal(new[] { Mark("ابرهيم", "إبراهيم") }, Near("قل ابرهيم", new[] { "إبراهيم" }, "ابراهيم مساء الخير"));
    }

    [Fact]
    public void NamesOnScreenAreAtTheStartOfALabel()
    {
        foreach (var label in new[] { "Maiz see you at seven 12:30", "@maiz - Discord", "Message @Maiz", "(2) Maiz" }) Assert.Single(Near("open the chat with maze", Array.Empty<string>(), label));
        // Ordinary words of a row are not names, and neither is what comes late in it.
        Assert.Empty(Near("open the chat with maze", Array.Empty<string>(), "Sara the maiz is here", "Sara Hello You Are In Maiz"));
        Assert.Equal(new[] { Mark("ميز", "مايز") }, Near("افتح محادثة ميز", Array.Empty<string>(), "مايز مساء الخير"));
    }

    [Fact]
    public void AnythingMayBeALabel()
    {
        Assert.Empty(Near("", new[] { "Maiz", "", "x", "🙂", "\ud83d" }, "", "\udc00 é"));
        // Every chat app shows long lists, and this runs with each turn on the UI thread.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Near(string.Join(" ", Enumerable.Repeat("tell maze that kalid went home", 40)), Enumerable.Range(0, 200).Select(i => "Name" + (char)('a' + i % 26) + (char)('a' + i / 26)).ToArray(), Enumerable.Repeat("Omar Sara Khaled hello", 260).ToArray());
        Assert.True(clock.ElapsedMilliseconds < 200, $"{clock.ElapsedMilliseconds} ms");
    }

    [Theory]
    [InlineData("what does this say")]
    [InlineData("What does it say?")]
    [InlineData("can you read this to me?")]
    [InlineData("um, tell me who sent this")]
    [InlineData("how much is this")]
    [InlineData("summarise this page")]
    [InlineData("write a summary of it")]
    [InlineData("sum it up")]
    [InlineData("can you sum this page up for me")]
    [InlineData("translate this to Arabic")]
    [InlineData("the price?")]
    [InlineData("شو مكتوب هنا")]
    [InlineData("لخّص هذه الصفحة")]
    [InlineData("ترجمها للعربي")]
    [InlineData("متى الموعد؟")]
    public void AQuestionNeedsTheText(string words) => Assert.True(Sees.Reads(words));

    [Theory]
    [InlineData("make it shorter")]
    [InlineData("reply to him, tell him I'm on my way")]
    [InlineData("Can you open Discord?")]
    [InlineData("okay, could you send it to Maiz?")]
    [InlineData("do that again")]
    [InlineData("issue a refund")]
    [InlineData("mark it as unread")]
    [InlineData("افتح ديسكورد")]
    [InlineData("")]
    public void ACommandDoesNot(string words) => Assert.False(Sees.Reads(words));

    [Fact]
    public void TheClockIsInEnglish()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            // Saudi Arabia counts years in another calendar.
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            Assert.Equal("Tuesday 22 December 2026 14:05", Sees.Now(new DateTime(2026, 12, 22, 14, 5, 59)));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }
}
