using Onyx.Core;
using Xunit;

namespace Onyx.Core.Tests;

/// <summary>Where "go back to ..." leads. A wrong window is worse than a turn of the AI, so what fits none stays with the AI.</summary>
public class GoingTests
{
    [Theory]
    [InlineData("go back to cloud", "Claude", true)]
    [InlineData("okay let's go back to the Claude app please", "Claude", true)]
    [InlineData("take me to chrome", "Google Chrome", true)]
    [InlineData("ارجع على كروم", "Google Chrome", true)]
    [InlineData("رجعني للواتساب", "WhatsApp", true)]
    [InlineData("bring Discord back up", "Discord", true)]
    // Not the app: something in it, somebody, or a page that other apps have too.
    [InlineData("go back to the Claude design chat", "Claude", false)]
    [InlineData("get back to Claude about it", "Claude", false)]
    [InlineData("go back to settings", "Settings", false)]
    [InlineData("go back", "Claude", false)]
    [InlineData("go back to it", "Italic", false)]
    [InlineData("tell Sara to go back to Claude", "Claude", false)]
    [InlineData("we should all go back to Chrome", "Google Chrome", false)]
    public void ToAnApp(string said, string app, bool fits) => Assert.Equal(fits, Going.Of(said)?.App(app) == true);

    [Theory]
    [InlineData("go back to the spring budget", "Budget for spring 2027 - Google Chrome", true)]
    [InlineData("switch over to budget 2027", "Budget for spring 2027 - Google Chrome", true)]
    [InlineData("ارجع على ميزانية الربيع", "ميزانية الربيع - Google Chrome", true)]
    [InlineData("go back to YouTube", "Lofi beats - YouTube - Google Chrome", true)]
    [InlineData("ارجع على اليوتيوب", "Lofi beats - YouTube - Google Chrome", true)]
    // One word is not enough, a word that is missing neither, and the name of the browser says nothing of the page.
    [InlineData("go back to the budget", "Budget for spring 2027 - Google Chrome", false)]
    [InlineData("go back to the summer budget", "Budget for spring 2027 - Google Chrome", false)]
    [InlineData("go back to google", "Budget for spring 2027 - Google Chrome", false)]
    [InlineData("go back to google chrome", "Budget for spring 2027 - Google Chrome", false)]
    [InlineData("open the spring budget", "Budget for spring 2027 - Google Chrome", false)]
    [InlineData("open a new chat", "New chat - Google Chrome", false)]
    public void ToATitle(string said, string title, bool fits) => Assert.Equal(fits, Going.Of(said)?.Titled(title, "Google Chrome") == true);

    [Theory]
    [InlineData("take me to YouTube", "youtube")]
    [InlineData("open the YouTube", "youtube")]
    [InlineData("اوبين يوتيوب", "youtube")]
    [InlineData("go on YouTube", "youtube")]
    [InlineData("open the new document", null)]
    [InlineData("take me to example.com", null)]
    [InlineData("go back online", null)]
    [InlineData("open YouTube and tell Sara about it", null)]
    public void ToASite(string said, string? site) => Assert.Equal(site, Going.Of(said)?.Site);

    [Theory]
    [InlineData("finish the spring budget with me", "Budget for spring 2027 - Google Chrome", true)]
    [InlineData("go back to the budget", "Budget for spring 2027 - Google Chrome", true)]
    [InlineData("what is my budget", "Budget for spring 2027 - Google Chrome", false)]
    [InlineData("open a new tab in google chrome", "New Tab - Google Chrome", false)]
    public void ATitleGoesWithTheTurnOnlyWhereItIsMeant(string said, string title, bool shown) => Assert.Equal(shown, Going.Touches(said, title, "Google Chrome"));

    [Theory]
    [InlineData("search", "What do you want to play?", "search", true)]
    [InlineData("search box", "Find anything", "search", true)]
    [InlineData("بحث", "Search Amazon", "search", true)]
    [InlineData("Search", "Address and search bar", "field", false)]
    [InlineData("Search", "Message", "field", false)]
    [InlineData("Subject", "What do you want to play?", "search", false)]
    public void ASearchBoxIsFoundByWhatItIs(string name, string label, string role, bool found) =>
        Assert.Equal(found ? 1 : null, Later.Find(name, new[] { new Target("button", "Search"), new Target(role, label) }, typing: true));

    [Fact]
    public void TwoSearchBoxesAreADoubt() => Assert.Null(Later.Find("Search", new[] { new Target("search", "Find a song"), new Target("search", "Find a friend") }, typing: true));

    [Theory]
    [InlineData("click the red button", true)]
    [InlineData("point at the logo", true)]
    [InlineData("اضغط الزر الاحمر", true)]
    [InlineData("tell Sara the red button is broken", false)]
    [InlineData("open the red book", false)]
    [InlineData("go to the big meeting", false)]
    public void WhatOnlyAPictureShows(string said, bool looks) => Assert.Equal(looks, Lanes.Looks(said));
}
